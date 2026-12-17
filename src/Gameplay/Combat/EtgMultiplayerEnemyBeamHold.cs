using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace EtgMultiplayer
{
    // #281: client-side local rebuild of the MetalGearRat multi-beam hold.
    //
    // The root snapshot's activity bit extends the hold while the host is still firing.
    // Creation and aiming use the already replicated endpoint bullet (0x30 projectile
    // snapshot): the native script fires one
    // LaserBullet at the real end of a real beam every 25 root ticks, so a remote
    // projectile whose owner is the MetalGearRat replica and whose template is the bank's
    // "default" entry carries the authority's beam tip position.
    //
    // The client rebuilds the AUTHORED prefab (MetalGearRat_Beam) with a bare Instantiate
    // exactly like AIBeamShooter.FireBeam does, then drives the four clones locally with
    // the native equivalent of FireBeam + LateUpdate. Damage/collision stay host
    // authoritative: Owner=null and HitsPlayers/HitsEnemies=false on every clone.
    public partial class EtgMultiplayerPlugin
    {
        private const string EnemyBeamHoldGuid = "4d164ba3f62648809a4a82c90fc22cae";
        private const int EnemyBeamHoldMaxViews = 4;
        private const int EnemyBeamHoldAimLogsPerRound = 8;
        private const int EnemyBeamHoldSkipLogsPerRound = 8;
        private const int EnemyBeamHoldRejectLogsPerRound = 8;
        private const int EnemyBeamHoldLogLineCap = 240; // #281b: 8 rounds x (arm+8 aim+end) + bounded rejects stay under
        private const float EnemyBeamHoldTipLeadSeconds = 25f / 60f;
        private const long EnemyBeamHoldTipLeadTicks = 4166667L;
        private const long EnemyBeamHoldHardCapTicks = 10000000L;   // #286 r4: 1.0 s hard cap in ticks

        // [BEAMHOLD-TAILPAD-BEGIN]
        // #286 r4 W1: TailPad = firingTime - floor(firingTime / lead) * lead.  The host fires one
        // tip every lead (25 root ticks) and stops the beam at firingTime (360 ticks), so after the
        // last spawn (tick 350) the host beam still burns for the cadence remainder 10/60 s.  No new
        // empirical constant: 6.0 and 25/60 are both frozen.  Double precision + 1e-4 epsilon so a
        // firingTime that is an exact multiple of lead (5.833333 / 6.25) yields 0, never -1.79e-7 or
        // a whole extra interval (metis VERIFY-286 R3).  Self-contained: the offline gate extracts
        // this method verbatim and compiles it alone.
        internal static float EnemyBeamHoldTailPadSeconds(float firingTime)
        {
            if (float.IsNaN(firingTime) || float.IsInfinity(firingTime)) return 0f;
            int intervals = (int)Math.Floor((double)firingTime / EnemyBeamHoldTipLeadSeconds + 1e-4);
            if (intervals < 0) intervals = 0;
            double pad = (double)firingTime - intervals * (double)EnemyBeamHoldTipLeadSeconds;
            return (float)Math.Max(0.0, pad);
        }
        // [BEAMHOLD-TAILPAD-END]
        private const float EnemyBeamHoldEnrollSeconds = 0.5f;

        // Fail-closed escape hatch: unset (default) = module on; "1" = module off.
        private static readonly bool EnemyBeamHoldDisabled =
            Environment.GetEnvironmentVariable("ETGM_ENEMY_BEAM_HOLD_OFF") == "1";

        private sealed class EnemyBeamSlot
        {
            public bool hasTip;
            public Vector2 tip;
            public float angle;
            public uint tipId;
            public GameObject go;
            public BasicBeamController beam;
            public int createdFrame = -1;
        }

        private sealed class EnemyBeamHold
        {
            public int enemyId;
            public AIActor actor;
            public AIBeamShooter[] shooters = new AIBeamShooter[EnemyBeamHoldMaxViews];
            public EnemyBeamSlot[] slots = new EnemyBeamSlot[EnemyBeamHoldMaxViews];
            public Projectile beamPrefab;
            public float firingTime;
            public long firingTimeTicks;     // #286 r4 R2/R9: one conversion at arm, ticks everywhere
            public float tailPadSeconds;
            public long tailPadTicks;
            public int defaultTemplate;
            public List<int> acceptedTemplates = new List<int>();
            public int epoch;
            public bool armed;
            public bool authorityObserved;
            // #286 r4 W0: every F4 window endpoint lives in the UTC wall-clock domain
            // (DateTime.UtcNow.Ticks), the same clock as A's holdFirstUtcTicks and the
            // [beamhold] utc= tokens.  The r3 float fields were BraveTime scaled seconds.
            public long armUtc;
            public float scaledAtArm;
            public float realtimeAtArm;      // #286 r4 R12: monotonic step check cross-reference
            public long windowStartUtc;
            public long windowEndUtc;
            public long hardEndUtc;
            public bool hasLastTip;
            public long lastTipUtc;
            public bool lastTipSeen;
            public long lastEndUtc;          // #286 r4 R24: set on every End path (0 = never)
            public int tips;
            public int assigns;
            public int created;
            public int createdSlots;
            public int ceased;
            public int forced;
            public int live;
            public int maxLive;
            public int litFrames;
            public int aimLogs;
            public int skipLogs;
            public int rejectLogs;
            public int slotCoverage;
            public bool[] slotEverUsed = new bool[EnemyBeamHoldMaxViews];
            public int rejOwner;
            public int rejKind;
            public int rejTemplate;
            public int rejVelocity;
            public int rejDistance;
        }

        private readonly Dictionary<int, EnemyBeamHold> enemyBeamHolds = new Dictionary<int, EnemyBeamHold>();

        private sealed class EnemyBeamHoldTailState
        {
            internal readonly List<int> enemyBeamHoldExpired = new List<int>();
            internal float enemyBeamHoldEnrollTimer;
            internal int enemyBeamHoldLogLines;
            internal bool enemyBeamHoldLogTruncated;
            internal int enemyBeamHoldInstantiateFail;
            internal int enemyBeamHoldSkipTotal;
        }

        private readonly EnemyBeamHoldTailState enemyBeamHoldTailState = new EnemyBeamHoldTailState();

        // ---------------------------------------------------------------- entry points

        private static bool SampleEnemyBeamHoldActive(EnemyState state)
        {
            if (!string.Equals(state.guid, EnemyBeamHoldGuid, StringComparison.Ordinal)) return false;
            if (state.hostBeamHoldShooters == null)
            {
                MetalGearRatBeamsBehavior behavior = FindEnemyBeamHoldBehavior(state.actor);
                if (behavior == null) return false;
                state.hostBeamHoldShooters = behavior.specificBeamShooters.ToArray();
            }
            for (int slotIndex = 0; slotIndex < state.hostBeamHoldShooters.Length; slotIndex++)
            {
                AIBeamShooter shooter = state.hostBeamHoldShooters[slotIndex];
                if (shooter != null && shooter.IsFiringLaser) return true;
            }
            return false;
        }

        private void TickEnemyBeamHolds(float dt)
        {
            if (!IsClient) return;
            if (EnemyBeamHoldDisabled) return;

            if (enemyBeamHolds.Count > 0)
            {
                enemyBeamHoldTailState.enemyBeamHoldExpired.Clear();
                foreach (KeyValuePair<int, EnemyBeamHold> pair in enemyBeamHolds)
                {
                    EnemyBeamHold hold = pair.Value;
                    AIActor actor = hold.actor;
                    bool gone = !enemyStates.ContainsKey(pair.Key) || actor == null
                        || actor.healthHaver == null || actor.healthHaver.IsDead;
                    if (gone) enemyBeamHoldTailState.enemyBeamHoldExpired.Add(pair.Key);
                }
                for (int i = 0; i < enemyBeamHoldTailState.enemyBeamHoldExpired.Count; i++)
                {
                    int id = enemyBeamHoldTailState.enemyBeamHoldExpired[i];
                    EnemyBeamHold expired;
                    if (!enemyBeamHolds.TryGetValue(id, out expired)) continue;
                    EndEnemyBeamHold(expired, "gone", false);
                    enemyBeamHolds.Remove(id);
                }

                foreach (KeyValuePair<int, EnemyBeamHold> pair in enemyBeamHolds)
                    AdvanceEnemyBeamHold(pair.Value);
            }

            enemyBeamHoldTailState.enemyBeamHoldEnrollTimer += dt;
            if (enemyBeamHoldTailState.enemyBeamHoldEnrollTimer < EnemyBeamHoldEnrollSeconds) return;
            enemyBeamHoldTailState.enemyBeamHoldEnrollTimer = 0f;
            TryEnrollEnemyBeamHolds();
        }

        // Called from RememberBulletTemplate (create path) once per successfully created
        // remote projectile on this client. Only the MetalGearRat endpoint bullets pass
        // the owner/template/velocity checks; everything else returns immediately.
        private void NoteRemoteProjectile(NetworkProjectile state, Projectile prefab)
        {
            if (!IsClient) return;
            if (EnemyBeamHoldDisabled) return;
            if (enemyBeamHolds.Count == 0) return;
            if (prefab == null || state == null) return;

            float velocity = state.velocity.magnitude;
            float recent = state.motion.RecentSpeed();

            EnemyBeamHold hold;
            if (!enemyBeamHolds.TryGetValue(state.owner, out hold))
            {
                // A tip-shaped bullet owned by someone else: bounded owner diagnostic.  Ordinary
                // bullets from other enemies return without consuming the eight reject lines.
                if (enemyBeamHolds.Count == 1 && state.kind == 0)
                {
                    foreach (KeyValuePair<int, EnemyBeamHold> pair in enemyBeamHolds)
                    {
                        EnemyBeamHold candidate = pair.Value;
                        if (!candidate.acceptedTemplates.Contains(state.template)) continue;
                        if (velocity < 1f && recent < 2f)
                            RejectEnemyBeamHold(candidate, "owner", state, velocity, recent, 0f);
                        break;
                    }
                }
                return;
            }
            if (state.kind != 0)
            {
                RejectEnemyBeamHold(hold, "kind", state, velocity, recent, 0f);
                return;
            }
            if (!hold.acceptedTemplates.Contains(state.template))
            {
                RejectEnemyBeamHold(hold, "template", state, velocity, recent, 0f);
                return;
            }
            // F3' (#281b): the 0x30 create capture reads the projectile's rigidbody in the same
            // frame the host creates it (src/EtgMultiplayerProjectiles.cs:240-242, :969), so the
            // endpoint bullet carries the prefab-authored speed (r2: 7.000 on 12/14 tips, 0.000 on
            // 2/14) instead of the 60-tick dwell 0; only after the dwell does the tip turn and ramp
            // to 11 (decompiled/MetalGearRatLaserBullets1.cs:11-17).  7.5 therefore separates the
            // capture signature from a replica created after the tip left its beam end.  distance
            // is the same tip-position feature the r2 floor already used (A-side tip boss-center
            // distance 1.772..22.780, 112 nodes; #281b explore actor-point reconstruction).
            Vector2 tip = new Vector2(state.position.x, state.position.y);
            Vector2 center = EnemyBeamHoldBossCenter(hold);
            float distance = (tip - center).magnitude;
            string tipReject = EnemyBeamHoldTipSignature(velocity, recent, distance, state.velocity.x, state.velocity.y);
            if (tipReject != null)
            {
                RejectEnemyBeamHold(hold, tipReject, state, velocity, recent, distance);
                return;
            }

            long utcTicks = DateTime.UtcNow.Ticks;
            if (!hold.armed)
            {
                // #286 r4 W4b: a tip arriving shortly after End must not re-arm a second epoch
                // (the r3 path armed unconditionally).  Reuse the frozen 1.0 s hard cap as the
                // silent window and log the existing skip token with reason=late.
                if (hold.lastEndUtc != 0L && utcTicks >= hold.lastEndUtc
                    && utcTicks - hold.lastEndUtc <= EnemyBeamHoldHardCapTicks)
                {
                    LogEnemyBeamHoldSkip("late", hold.enemyId);
                    return;
                }
                ArmEnemyBeamHold(hold, utcTicks);
                if (!hold.armed) return;
            }
            AssignEnemyBeamTip(hold, tip, utcTicks, state.id);
        }

        // [BEAMHOLD-WINDOW-BEGIN]
        // #286 r4 W5 / E2b': end = max(windowStart + firingTime + TailPad, lastTip + TailPad)
        // = TailPad + max(windowStart + firingTime, lastTip).  Pure, integer-ticks only (R9) so the
        // offline gate can extract it verbatim and prove the floor/tip branches, the no-tip fallback
        // and the "a tip at nominal + 0.13 s must not be cut" vector without Unity.
        internal static long EnemyBeamHoldWindowEndUtcTicks(long startUtcTicks, long firingTimeTicks, long lastTipUtcTicks, long tailPadTicks)
        {
            if (tailPadTicks < 0L) tailPadTicks = 0L;
            long nominal = startUtcTicks + firingTimeTicks;
            long last = lastTipUtcTicks > 0L ? lastTipUtcTicks : nominal;
            long floorEnd = nominal + tailPadTicks;
            long tipEnd = last + tailPadTicks;
            return floorEnd > tipEnd ? floorEnd : tipEnd;
        }
        // [BEAMHOLD-WINDOW-END]

        // [BEAMHOLD-TIP-SIGNATURE-BEGIN]
        // F3' (#281b) + F1' (#285): pure acceptance signature for the authority's MetalGearRat
        // endpoint bullet.  The create capture samples the projectile's initial rigidbody velocity,
        // which is the prefab-authored speed along +x (decompiled/Projectile.cs:823-824, :1411); the
        // wire value in r2 was 7.000 on 12/14 tips and 0.000 on 2/14, and only after the 60-tick
        // dwell does the tip turn and ramp to 11 (decompiled/MetalGearRatLaserBullets1.cs:11-17).
        // 7.5 therefore separates the capture signature from a replica created after the tip left
        // its beam end.  distance is the tip position relative to the boss center; the A-side tip
        // evidence is boss-center distance 1.772..22.780 (112 nodes, #68 R1, explore actor-point
        // reconstruction).
        // #285 F1': every other entry-0 MGR attack passes an explicit Fire Direction (Missiles
        // death burst, IconStomp aim, Tailgun radial wave, Spinners timed vector), so its create
        // sample velocity points away from +x; the endpoint bullet is the only entry-0 Fire with no
        // Direction (decompiled/Brave.BulletScript/Bullet.cs:417 -> MetalGearRatLaserBullets1.cs:36).
        // The shared BulletObject has Projectile.shouldRotate=0, so the wire angle is always 0 and
        // cannot be used; the decoded velocity vector is the only zero-wire discriminator.  A zero
        // first-seen sample is a late snapshot and carries no orientation (r2: 2/14 real tips were
        // velocity=0.000); rejecting it would drop C2 tips below 13.  Self-contained: the offline
        // gate extracts this method verbatim from the real source and compiles it alone.
        // Returns the [beamhold] reject reason, or null to accept.
        internal static string EnemyBeamHoldTipSignature(float speed, float recent, float distance, float velocityX, float velocityY)
        {
            const float MaxTipSpeed = 7.5f;        // 7.000 capture signature + 0.5; 11 = ramp cruise
            const float MaxTipRecentSpeed = 2.0f;  // ProjectileMotionHistory.RecentSpeed of a moved replica
            const float MinTipDistance = 1.0f;     // r2 floor; A-side tip minimum 1.772
            const float MaxTipDistance = 40.0f;    // A-side tip maximum 22.780 + center-offset slack
            const float MaxTipDirectionSlope = 1e-4f; // |vy| <= |vx| * 1e-4 (~0.00573 deg)
            if (float.IsNaN(speed) || float.IsInfinity(speed)
                || float.IsNaN(recent) || float.IsInfinity(recent)
                || float.IsNaN(velocityX) || float.IsInfinity(velocityX)
                || float.IsNaN(velocityY) || float.IsInfinity(velocityY)) return "velocity";
            if (speed > MaxTipSpeed || recent >= MaxTipRecentSpeed) return "velocity";
            if (speed > 0f)
            {
                if (velocityX <= 0f) return "velocity";
                float lateral = velocityX * MaxTipDirectionSlope;
                if (velocityY > lateral || velocityY < -lateral) return "velocity";
            }
            if (float.IsNaN(distance) || float.IsInfinity(distance)) return "distance";
            if (distance < MinTipDistance || distance > MaxTipDistance) return "distance";
            return null;
        }
                // [BEAMHOLD-TIP-SIGNATURE-END]

        private void ClearEnemyBeamHolds()
        {
            if (enemyBeamHolds.Count == 0) return;
            int liveBefore = 0;
            int forcedBefore = 0;
            foreach (KeyValuePair<int, EnemyBeamHold> pair in enemyBeamHolds)
            {
                liveBefore += CountEnemyBeamHoldLive(pair.Value);
                forcedBefore += pair.Value.forced;
            }

            enemyBeamHoldTailState.enemyBeamHoldExpired.Clear();
            foreach (KeyValuePair<int, EnemyBeamHold> pair in enemyBeamHolds)
                enemyBeamHoldTailState.enemyBeamHoldExpired.Add(pair.Key);
            for (int i = 0; i < enemyBeamHoldTailState.enemyBeamHoldExpired.Count; i++)
            {
                EnemyBeamHold hold;
                if (!enemyBeamHolds.TryGetValue(enemyBeamHoldTailState.enemyBeamHoldExpired[i], out hold)) continue;
                EndEnemyBeamHold(hold, "clear", false);
            }
            enemyBeamHolds.Clear();
            enemyBeamHoldTailState.enemyBeamHoldExpired.Clear();
            enemyBeamHoldTailState.enemyBeamHoldEnrollTimer = 0f;

            if (liveBefore > 0)
                LogEnemyBeamHold("clear frame=" + Time.frameCount + " utc=" + DateTime.UtcNow.Ticks
                    + " live=" + liveBefore + " forced=" + forcedBefore);
        }

        // --------------------------------------------------------------- enrollment

        private void TryEnrollEnemyBeamHolds()
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (state == null || state.actor == null) continue;
                if (!string.Equals(state.guid, EnemyBeamHoldGuid, StringComparison.Ordinal)) continue;
                if (enemyBeamHolds.ContainsKey(pair.Key)) continue;
                TryEnrollEnemyBeamHold(pair.Key, state);
            }
        }

        private void TryEnrollEnemyBeamHold(int id, EnemyState state)
        {
            AIActor actor = state.actor;
            if (actor == null || actor.bulletBank == null)
            {
                LogEnemyBeamHoldSkip("map", id);
                return;
            }
            AIBeamShooter[] shooters = actor.bulletBank.GetComponents<AIBeamShooter>();
            if (shooters == null || shooters.Length < EnemyBeamHoldMaxViews + 1)
            {
                LogEnemyBeamHoldSkip("shape", id);
                return;
            }

            // The four authored beams share ONE beamModule.projectiles[0] reference; the
            // fifth (MetalGearRat_FastBeam) uses another. Select by reference clusters, never
            // by beamProjectile (all five are null on the prefab, m omus raw: mgr-shooters.json).
            Projectile clusterPrefab = null;
            int clusterCount = 0;
            for (int i = 0; i < shooters.Length; i++)
            {
                Projectile candidate = EnemyBeamHoldShooterPrefab(shooters[i]);
                if (candidate == null) continue;
                int count = 0;
                for (int j = 0; j < shooters.Length; j++)
                    if (ReferenceEquals(EnemyBeamHoldShooterPrefab(shooters[j]), candidate)) count++;
                if (count > clusterCount)
                {
                    clusterCount = count;
                    clusterPrefab = candidate;
                }
            }
            if (clusterPrefab == null || clusterCount != EnemyBeamHoldMaxViews)
            {
                LogEnemyBeamHoldSkip("shape", id);
                return;
            }

            int[] indices = new int[EnemyBeamHoldMaxViews];
            int found = 0;
            for (int i = 0; i < shooters.Length; i++)
            {
                if (!ReferenceEquals(EnemyBeamHoldShooterPrefab(shooters[i]), clusterPrefab)) continue;
                if (found < EnemyBeamHoldMaxViews) indices[found] = i;
                found++;
            }
            // Prefab component order: [0] = MetalGearRat_FastBeam, [1..4] = MetalGearRat_Beam.
            if (found != EnemyBeamHoldMaxViews
                || indices[0] != 1 || indices[1] != 2 || indices[2] != 3 || indices[3] != 4)
            {
                LogEnemyBeamHoldSkip("shape", id);
                return;
            }

            MetalGearRatBeamsBehavior behavior = FindEnemyBeamHoldBehavior(actor);
            if (behavior == null)
                behavior = FindEnemyBeamHoldBehavior(EnemyDatabase.GetOrLoadByGuid(EnemyBeamHoldGuid));
            // #286 r4 R4: NaN/Infinity pass the plain "firingTime <= 0f" test; reject them at the
            // entry gate too (TailPad clamps them to 0 as a second line of defence).
            if (behavior == null || !(behavior.firingTime > 0f) || float.IsInfinity(behavior.firingTime))
            {
                LogEnemyBeamHoldSkip("prefab", id);
                return;
            }

            int defaultTemplate = EnemyBeamHoldDefaultBulletIndex(actor.bulletBank);
            if (defaultTemplate < 0)
            {
                LogEnemyBeamHoldSkip("prefab", id);
                return;
            }
            List<int> acceptedTemplates = EnemyBeamHoldAcceptedTemplates(actor.bulletBank, defaultTemplate);
            if (acceptedTemplates.Count == 0)
            {
                LogEnemyBeamHoldSkip("prefab", id);
                return;
            }

            EnemyBeamHold hold = new EnemyBeamHold();
            hold.enemyId = id;
            hold.actor = actor;
            hold.beamPrefab = clusterPrefab;
            hold.firingTime = behavior.firingTime;
            hold.defaultTemplate = defaultTemplate;
            hold.acceptedTemplates = acceptedTemplates;
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
            {
                hold.shooters[i] = shooters[indices[i]];
                hold.slots[i] = new EnemyBeamSlot();
            }
            enemyBeamHolds[id] = hold;
        }

        private static Projectile EnemyBeamHoldShooterPrefab(AIBeamShooter shooter)
        {
            if (shooter == null || shooter.beamModule == null) return null;
            List<Projectile> projectiles = shooter.beamModule.projectiles;
            if (projectiles == null || projectiles.Count == 0) return null;
            return projectiles[0];
        }

        private static int EnemyBeamHoldDefaultBulletIndex(AIBulletBank bank)
        {
            if (bank == null || bank.Bullets == null) return -1;
            for (int i = 0; i < bank.Bullets.Count; i++)
            {
                AIBulletBank.Entry entry = bank.Bullets[i];
                if (entry != null && string.Equals(entry.Name, "default", StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private static List<int> EnemyBeamHoldAcceptedTemplates(AIBulletBank bank, int defaultIndex)
        {
            List<int> accepted = new List<int>();
            if (bank == null || bank.Bullets == null) return accepted;
            if (defaultIndex < 0 || defaultIndex >= bank.Bullets.Count) return accepted;
            // F2' (#281b r3, sisyphus ruling): accept only the literal "default" bank index.
            // A-side 112/112 tips and r2's 14/14 tips carried template=0; bank entries 0/1/4 share
            // one BulletObject, and the reference-set form also accepted JumpPound (entry 1) and
            // Tailgun TargetBullet (entry 4) as tips (explore/EXPLORE-281b-a1.md section 6).
            // Residual entry-0 attacks (Missiles / IconStomp / Tailgun SpeedChangingBullet) stay a
            // known limitation, tracked by #285.
            accepted.Add(defaultIndex);
            return accepted;
        }

        private static MetalGearRatBeamsBehavior FindEnemyBeamHoldBehavior(AIActor actor)
        {
            if (actor == null || actor.behaviorSpeculator == null) return null;
            return FindEnemyBeamHoldBehavior(actor.behaviorSpeculator.AttackBehaviors);
        }

        private static MetalGearRatBeamsBehavior FindEnemyBeamHoldBehavior(List<AttackBehaviorBase> behaviors)
        {
            if (behaviors == null) return null;
            for (int i = 0; i < behaviors.Count; i++)
            {
                MetalGearRatBeamsBehavior direct = behaviors[i] as MetalGearRatBeamsBehavior;
                if (direct != null) return direct;
                AttackBehaviorGroup group = behaviors[i] as AttackBehaviorGroup;
                if (group == null || group.AttackBehaviors == null) continue;
                for (int j = 0; j < group.AttackBehaviors.Count; j++)
                {
                    AttackBehaviorGroup.AttackGroupItem item = group.AttackBehaviors[j];
                    if (item == null) continue;
                    MetalGearRatBeamsBehavior nested = item.Behavior as MetalGearRatBeamsBehavior;
                    if (nested != null) return nested;
                }
            }
            return null;
        }

        // ------------------------------------------------------------- round lifecycle

        private void ArmEnemyBeamHold(EnemyBeamHold hold, long utcTicks)
        {
            hold.epoch++;
            hold.armed = true;
            hold.authorityObserved = false;
            hold.hasLastTip = false;
            hold.tips = 0;
            hold.assigns = 0;
            hold.created = 0;
            hold.createdSlots = 0;
            hold.ceased = 0;
            hold.forced = 0;
            hold.live = 0;
            hold.maxLive = 0;
            hold.litFrames = 0;
            hold.aimLogs = 0;
            hold.skipLogs = 0;
            hold.rejectLogs = 0;
            hold.rejOwner = 0;
            hold.rejKind = 0;
            hold.rejTemplate = 0;
            hold.rejVelocity = 0;
            hold.rejDistance = 0;
            // #286 r4 W2: window endpoints are UTC ticks.  utcTicks is already
            // DateTime.UtcNow.Ticks from NoteRemoteProjectile (:191) - do not take a second clock
            // reading here, the arm line logs this exact value as utc=.
            hold.armUtc = utcTicks;
            hold.scaledAtArm = BraveTime.ScaledTimeSinceStartup;     // diagnostic only (W6)
            hold.realtimeAtArm = Time.realtimeSinceStartup;          // diagnostic only (R12)
            hold.firingTimeTicks = (long)Math.Round((double)hold.firingTime * 10000000.0, MidpointRounding.AwayFromZero);
            hold.tailPadSeconds = EnemyBeamHoldTailPadSeconds(hold.firingTime);
            hold.tailPadTicks = (long)Math.Round((double)hold.tailPadSeconds * 10000000.0, MidpointRounding.AwayFromZero);
            hold.windowStartUtc = utcTicks - EnemyBeamHoldTipLeadTicks;
            // DESIGN-286 W2 (momus note 2): the floor already carries TailPad, so the first-ever
            // window end does not depend on a later W4 call to become E2b'-correct.
            hold.windowEndUtc = hold.windowStartUtc + hold.firingTimeTicks + hold.tailPadTicks;
            hold.hardEndUtc = hold.windowEndUtc + EnemyBeamHoldHardCapTicks;

            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
            {
                EnemyBeamSlot slot = hold.slots[i];
                slot.hasTip = false;
                slot.tip = Vector2.zero;
                slot.angle = 0f;
                slot.tipId = 0u;
                slot.go = null;
                slot.beam = null;
                slot.createdFrame = -1;
            }
            hold.slotCoverage = 0;
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++) hold.slotEverUsed[i] = false;

            bool allCreated = true;
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
                if (!CreateEnemyBeamView(hold, i)) { allCreated = false; break; }
            if (!allCreated)
            {
                EndEnemyBeamHold(hold, "deadline", true);
                return;
            }

            LogEnemyBeamHold("arm epoch=" + hold.epoch + " enemy=" + hold.enemyId
                + " frame=" + Time.frameCount + " utc=" + utcTicks
                + " shooters=" + EnemyBeamHoldMaxViews + " created=" + hold.created
                + " slots=0,1,2,3 renderers=" + CountEnemyBeamHoldRenderers(hold)
                + " firingTime=" + FormatEnemyBeamHoldFloat(hold.firingTime)
                + " lead=" + FormatEnemyBeamHoldFloat(EnemyBeamHoldTipLeadSeconds)
                + " startUtc=" + hold.windowStartUtc + " endUtc=" + hold.windowEndUtc
                + " tailPad=" + FormatEnemyBeamHoldFloat(hold.tailPadSeconds));
        }

        private bool CreateEnemyBeamView(EnemyBeamHold hold, int slotIndex)
        {
            GameObject go = null;
            try
            {
                // Native FireBeam:172 uses a bare Instantiate, not the SpawnManager pool.
                go = UnityEngine.Object.Instantiate(hold.beamPrefab.gameObject);
            }
            catch (Exception)
            {
                go = null;
            }
            if (go == null)
            {
                enemyBeamHoldTailState.enemyBeamHoldInstantiateFail++;
                LogEnemyBeamHoldSkip("instantiate", hold.enemyId);
                return false;
            }
            BasicBeamController beam = go.GetComponent<BasicBeamController>();
            if (beam == null)
            {
                UnityEngine.Object.Destroy(go);
                enemyBeamHoldTailState.enemyBeamHoldInstantiateFail++;
                LogEnemyBeamHoldSkip("instantiate", hold.enemyId);
                return false;
            }

            AIBeamShooter shooter = hold.shooters[slotIndex];
            try
            {
                // Only deviation from the native FireBeam:172-180 block is Owner=null, so a
                // client local beam can never damage, knock back or enter a player-owner branch.
                beam.Owner = null;
                beam.HitsPlayers = false;
                beam.HitsEnemies = false;
                beam.DamageModifier = 0f;
                beam.HeightOffset = shooter.heightOffset;
                beam.RampHeightOffset = shooter.otherRampHeight;
                beam.ContinueBeamArtToWall = !shooter.PreventBeamContinuation;
                beam.SkipPostProcessing = true;
                beam.doesScreenDistortion = false;
                beam.startAudioEvent = string.Empty;
                beam.endAudioEvent = string.Empty;
                if (beam.projectile != null)
                {
                    beam.projectile.additionalStartEventName = string.Empty;
                    if (beam.projectile.baseData != null) beam.projectile.baseData.range = 0f;
                }
                GoopModifier goop = go.GetComponent<GoopModifier>();
                if (goop != null)
                {
                    goop.enabled = false;
                    goop.SpawnGoopInFlight = false;
                    goop.SpawnGoopOnCollision = false;
                    goop.SpawnAtBeamEnd = false;
                }
                beam.ShowImpactOnMaxDistanceEnd = true;
                beam.SelfUpdate = false;
            }
            catch (Exception)
            {
                // A prefab that cannot be neutralised is discarded instead of left live.
            }

            EnemyBeamSlot slot = hold.slots[slotIndex];
            slot.go = go;
            slot.beam = beam;
            slot.createdFrame = Time.frameCount;
            slot.hasTip = false;
            slot.tip = Vector2.zero;
            slot.angle = 0f;
            slot.tipId = 0u;
            hold.created++;
            hold.createdSlots++;
            return true;
        }

        private void AdvanceEnemyBeamHold(EnemyBeamHold hold)
        {
            if (!hold.armed) return;
            EnemyState state;
            if (enemyStates.TryGetValue(hold.enemyId, out state) && state.beamHoldActive
                && Time.unscaledTime - state.lastPacket < EnemySnapshotTimeout)
            {
                hold.authorityObserved = true;
                DriveEnemyBeamHold(hold);
                return;
            }
            // F4 (#286 r4 W3): absolute UTC wall clock.  The r3 form compared BraveTime
            // .ScaledTimeSinceStartup against a scaled window; the client's local scaled clock runs
            // at its own frame rate/timeScale (r3: rate 0.90-0.97), so a 6.0 s window lasted
            // 5.95-6.19 s of wall time and the beam outlived the host hold by 0.38-0.50 s.
            long now = DateTime.UtcNow.Ticks;
            bool hard = now >= hold.hardEndUtc;
            if (now >= hold.windowEndUtc || hard)
            {
                // R5: the decision clock is handed to End so the end line's utc= is exactly the
                // value C3 compares against A's holdLast (no second reading inside End).
                EndEnemyBeamHold(hold, "deadline", hard, now);
                return;
            }
            DriveEnemyBeamHold(hold);
        }

        private void DriveEnemyBeamHold(EnemyBeamHold hold)
        {
            int live = 0;
            bool lit = false;
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
            {
                EnemyBeamSlot slot = hold.slots[i];
                if (slot == null || slot.beam == null) continue;
                // momus hard item 1: BasicBeamController.Start has not run on the creation
                // frame, so LateUpdatePosition on that frame would NRE. Native FireBeam also
                // yields one frame before its first FrameUpdate.
                if (slot.createdFrame == Time.frameCount) continue;

                AIBeamShooter shooter = hold.shooters[i];
                Vector2 baseCenter = shooter.LaserFiringCenter;
                float angle = slot.hasTip ? (slot.tip - baseCenter).ToAngle() : slot.angle;
                Vector3 origin = EnemyBeamHoldTrueLaserOrigin(shooter, angle);
                slot.angle = angle;

                float range = 0f;
                if (slot.hasTip) range = (slot.tip - new Vector2(origin.x, origin.y)).magnitude;
                if (slot.beam.projectile != null && slot.beam.projectile.baseData != null)
                    slot.beam.projectile.baseData.range = range;
                slot.beam.Origin = new Vector2(origin.x, origin.y);
                slot.beam.Direction = BraveMathCollege.DegreesToVector(BraveMathCollege.ClampAngle360(angle), 10f);
                slot.beam.RampHeightOffset = IsEnemyBeamHoldFacingNorth(angle, shooter.northAngleTolerance)
                    ? shooter.northRampHeight : shooter.otherRampHeight;
                slot.beam.LateUpdatePosition(origin);
                live++;
                if (range > 1f) lit = true;
            }
            hold.live = live;
            if (live > hold.maxLive) hold.maxLive = live;
            if (lit) hold.litFrames++;
        }

        private void AssignEnemyBeamTip(EnemyBeamHold hold, Vector2 tip, long utcTicks, uint tipId)
        {
            int slotIndex = -1;
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
            {
                EnemyBeamSlot existing = hold.slots[i];
                if (existing != null && existing.hasTip && existing.tipId == tipId)
                {
                    existing.tip = tip;
                    hold.tips++;
                    return;
                }
            }
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
            {
                EnemyBeamSlot empty = hold.slots[i];
                if (empty != null && !empty.hasTip) { slotIndex = i; break; }
            }
            bool isNew = slotIndex >= 0;
            if (!isNew)
            {
                float best = float.MaxValue;
                for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
                {
                    EnemyBeamSlot candidate = hold.slots[i];
                    if (candidate == null) continue;
                    float candidateAngle = (tip - hold.shooters[i].LaserFiringCenter).ToAngle();
                    float delta = BraveMathCollege.AbsAngleBetween(candidate.angle, candidateAngle);
                    if (delta < best) { best = delta; slotIndex = i; }
                }
            }
            if (slotIndex < 0) return;

            EnemyBeamSlot slot = hold.slots[slotIndex];
            AIBeamShooter shooter = hold.shooters[slotIndex];
            Vector2 center = shooter.LaserFiringCenter;
            Vector2 deltaVec = tip - center;
            slot.hasTip = true;
            slot.tip = tip;
            slot.tipId = tipId;
            slot.angle = deltaVec.ToAngle();
            if (!hold.slotEverUsed[slotIndex])
            {
                hold.slotEverUsed[slotIndex] = true;
                hold.slotCoverage++;
            }
            hold.tips++;
            hold.assigns++;
            hold.hasLastTip = true;
            hold.lastTipUtc = utcTicks;
            hold.lastTipSeen = true;
            // #286 r4 W4 / E2b': end = max(windowStart + firingTime + TailPad, last tip + TailPad).
            // The pad is added to BOTH branches: the floor branch keeps the window alive until after
            // the 14th host spawn (r3 round1-4 last tips land up to +0.126 s after the unpadded
            // nominal, which used to end the window and re-arm a second epoch), and the tip branch
            // keeps the "host beam still burns 10/60 s after the last spawn" shape.
            long windowEnd = EnemyBeamHoldWindowEndUtcTicks(hold.windowStartUtc, hold.firingTimeTicks,
                hold.lastTipUtc, hold.tailPadTicks);
            if (windowEnd > hold.windowEndUtc)
            {
                hold.windowEndUtc = windowEnd;
                hold.hardEndUtc = windowEnd + EnemyBeamHoldHardCapTicks;
            }

            if (hold.aimLogs < EnemyBeamHoldAimLogsPerRound)
            {
                hold.aimLogs++;
                Vector2 dir = deltaVec.sqrMagnitude > 0.0001f ? deltaVec.normalized : Vector2.zero;
                LogEnemyBeamHold("aim epoch=" + hold.epoch + " tip=" + tipId + " slot=" + slotIndex
                    + " frame=" + Time.frameCount + " new=" + (isNew ? "1" : "0")
                    + " range=" + FormatEnemyBeamHoldFloat(deltaVec.magnitude)
                    + " dir=" + FormatEnemyBeamHoldFloat(dir.x) + "," + FormatEnemyBeamHoldFloat(dir.y));
            }
        }

        private void EndEnemyBeamHold(EnemyBeamHold hold, string reason, bool force, long nowUtcTicks = 0L)
        {
            if (hold == null) return;
            if (!hold.armed && hold.created == 0) return;
            // R6: the deadline path hands in the decision clock (R5); every other path (gone /
            // clear / arm failure) samples exactly once here so the end line never mixes clocks.
            long endUtc = nowUtcTicks != 0L ? nowUtcTicks : DateTime.UtcNow.Ticks;

            int ceased = 0;
            int forced = 0;
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
            {
                EnemyBeamSlot slot = hold.slots[i];
                if (slot == null || slot.beam == null)
                {
                    if (slot != null) { slot.go = null; slot.beam = null; slot.hasTip = false; }
                    continue;
                }
                try { slot.beam.CeaseAttack(); }
                catch (Exception) { }
                // endType=Vanish: CeaseAttack -> DestroyBeam -> Destroy(gameObject) is
                // scheduled immediately. A forced hard-cap end destroys a clone the native
                // call could not retire; normal rounds never take this branch.
                if (force)
                {
                    try { UnityEngine.Object.Destroy(slot.beam.gameObject); }
                    catch (Exception) { }
                    forced++;
                }
                else
                {
                    ceased++;
                }
                slot.go = null;
                slot.beam = null;
                slot.hasTip = false;
            }
            hold.ceased += ceased;
            hold.forced += forced;
            hold.live = 0;
            bool hadRound = hold.armed;
            hold.armed = false;
            // R24: set before the log so even a truncated end line has the guard state.
            hold.lastEndUtc = endUtc;

            if (hadRound)
            {
                // #286 r4 P1 (momus REVIEW-R2 6.4): keep the two floors separate.  nominalEndUtc
                // is the unpadded start+firingTime (lastTipExtend semantics, unchanged); floorEndUtc
                // adds TailPad and is what "extended" must compare against, otherwise the comparison
                // is true from arm time and extended=0 is unreachable.
                long nominalEndUtc = hold.windowStartUtc + hold.firingTimeTicks;
                long floorEndUtc = nominalEndUtc + hold.tailPadTicks;
                LogEnemyBeamHold("end epoch=" + hold.epoch + " frame=" + Time.frameCount
                    + " utc=" + endUtc + " created=" + hold.created
                    + " slots=" + hold.createdSlots + " ceased=" + ceased + " forced=" + forced
                    + " live=0 maxLive=" + hold.maxLive + " litFrames=" + hold.litFrames
                    + " tips=" + hold.tips + " assigns=" + hold.assigns
                    + " rejOwner=" + hold.rejOwner + " rejKind=" + hold.rejKind
                    + " rejTemplate=" + hold.rejTemplate + " rejVelocity=" + hold.rejVelocity
                    + " rejDistance=" + hold.rejDistance
                    + " slotCoverage=" + hold.slotCoverage
                    + " lastTipExtend=" + FormatEnemyBeamHoldFloat((float)Math.Max(0L, hold.windowEndUtc - nominalEndUtc) / 10000000f)
                    + " startUtc=" + hold.windowStartUtc + " endUtc=" + hold.windowEndUtc
                    + " lastTipUtc=" + hold.lastTipUtc
                    + " scaledDelta=" + FormatEnemyBeamHoldFloat(BraveTime.ScaledTimeSinceStartup - hold.scaledAtArm)
                    + " realtimeDelta=" + FormatEnemyBeamHoldFloat(Time.realtimeSinceStartup - hold.realtimeAtArm)
                    + " wallDelta=" + FormatEnemyBeamHoldFloat((float)((double)(endUtc - hold.armUtc) / 10000000.0))
                    + " extended=" + (hold.windowEndUtc > floorEndUtc ? "1" : "0")
                    + " authorityObserved=" + (hold.authorityObserved ? "1" : "0")
                    + " reason=" + reason);
            }
        }

        // ------------------------------------------------------------------- geometry

        private static Vector3 EnemyBeamHoldTrueLaserOrigin(AIBeamShooter shooter, float angle)
        {
            Vector2 center = shooter.LaserFiringCenter;
            if (shooter.firingEllipseA != 0f && shooter.firingEllipseB != 0f)
            {
                float fudge = Mathf.Lerp(shooter.eyeballFudgeAngle, 0f,
                    BraveMathCollege.AbsAngleBetween(90f, Mathf.Abs(BraveMathCollege.ClampAngle180(angle))) / 90f);
                center = BraveMathCollege.GetEllipsePoint(center, shooter.firingEllipseA,
                    shooter.firingEllipseB, angle + fudge);
            }
            return new Vector3(center.x, center.y, 0f);
        }

        private static bool IsEnemyBeamHoldFacingNorth(float angle, float tolerance)
        {
            return BraveMathCollege.AbsAngleBetween(angle, 90f) < tolerance;
        }

        private static Vector2 EnemyBeamHoldBossCenter(EnemyBeamHold hold)
        {
            Vector3 position = hold.actor.transform.position;
            return new Vector2(position.x, position.y);
        }

        // -------------------------------------------------------------------- logging

        private void LogEnemyBeamHoldSkip(string reason, int enemyId)
        {
            if (!IsClient) return;
            // Bounded: at most 8 skip lines per module lifetime plus the per-round cap below.
            if (enemyBeamHoldTailState.enemyBeamHoldSkipTotal >= EnemyBeamHoldSkipLogsPerRound) return;
            enemyBeamHoldTailState.enemyBeamHoldSkipTotal++;
            LogEnemyBeamHold("skip reason=" + reason + " enemy=" + enemyId);
        }

        private void RejectEnemyBeamHold(EnemyBeamHold hold, string reason, NetworkProjectile state,
            float velocity, float recent, float distance)
        {
            if (hold == null || state == null) return;
            if (string.Equals(reason, "owner", StringComparison.Ordinal)) hold.rejOwner++;
            else if (string.Equals(reason, "kind", StringComparison.Ordinal)) hold.rejKind++;
            else if (string.Equals(reason, "template", StringComparison.Ordinal)) hold.rejTemplate++;
            else if (string.Equals(reason, "velocity", StringComparison.Ordinal)) hold.rejVelocity++;
            else if (string.Equals(reason, "distance", StringComparison.Ordinal)) hold.rejDistance++;
            else return;

            // F1: bounded diagnostics.  The counters always move, the lines obey the same global
            // 120-line cap as every other [beamhold] record.
            if (hold.rejectLogs >= EnemyBeamHoldRejectLogsPerRound) return;
            hold.rejectLogs++;
            LogEnemyBeamHold("reject reason=" + reason + " kind=" + state.kind
                + " template=" + state.template
                + " velocity=" + FormatEnemyBeamHoldFloat(velocity)
                + " recent=" + FormatEnemyBeamHoldFloat(recent)
                + " dist=" + FormatEnemyBeamHoldFloat(distance)
                + " owner=" + state.owner);
        }

        private void LogEnemyBeamHold(string line)
        {
            if (!IsClient) return;
            if (enemyBeamHoldTailState.enemyBeamHoldLogTruncated) return;
            if (enemyBeamHoldTailState.enemyBeamHoldLogLines >= EnemyBeamHoldLogLineCap)
            {
                enemyBeamHoldTailState.enemyBeamHoldLogTruncated = true;
                LogBoth("[beamhold] truncated=1");
                return;
            }
            enemyBeamHoldTailState.enemyBeamHoldLogLines++;
            LogBoth("[beamhold] " + line);
        }

        private static string FormatEnemyBeamHoldFloat(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return "0.000";
            return value.ToString("F3", CultureInfo.InvariantCulture);
        }

        private static int CountEnemyBeamHoldRenderers(EnemyBeamHold hold)
        {
            // C2 "renderers" = how many of our four clones currently own at least one enabled
            // Renderer (the authored beam mesh may sit on a child, not on the controller object).
            int count = 0;
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
            {
                EnemyBeamSlot slot = hold.slots[i];
                if (slot == null || slot.go == null) continue;
                Renderer[] renderers = slot.go.GetComponentsInChildren<Renderer>(true);
                if (renderers == null) continue;
                for (int j = 0; j < renderers.Length; j++)
                {
                    if (renderers[j] != null && renderers[j].enabled) { count++; break; }
                }
            }
            return count;
        }

        private static int CountEnemyBeamHoldLive(EnemyBeamHold hold)
        {
            int count = 0;
            for (int i = 0; i < EnemyBeamHoldMaxViews; i++)
            {
                EnemyBeamSlot slot = hold.slots[i];
                if (slot != null && slot.beam != null) count++;
            }
            return count;
        }
    }
}
