using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using HarmonyLib;
using InControl;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool combatResponseMode;
    private bool CombatResponseMode { get { return combatResponseMode; } }
    private readonly HashSet<int> combatResponseFloors = new HashSet<int>();
    private StreamWriter combatResponseEvents, combatResponseFrames, combatResponseRollMotion;
    private bool combatResponseActive;
    private string combatResponseKind = "idle", combatResponseFailure;
    private int combatResponseFloor, combatResponseTrial, combatResponseCompleted, combatResponseRows;
    private long combatResponseRequest, combatResponseSample, combatResponseEffect;
    private int combatResponseRequestFrame, combatResponseSampleFrame, combatResponseRequestEnemies;
    private int combatResponseShotsAtStart;
    private Vector2 combatResponseOrigin, combatResponseDirection;
    private float combatResponseStartAngle;
    private bool combatResponseTravelAllowed;
    private float combatResponseTravelAt;
    private Vector2 combatResponseTravelDirection;
    private bool combatResponseRollTracing;
    private bool combatResponseSeekingRoll;
    private float combatResponseCorridorLogAt;

    private void TraceCombatResponseRoll(string stage)
    {
        if (!combatResponseRollTracing || combatResponseRollMotion == null || combatPlayer == null) return;
        string prefix = Time.frameCount + "\t" + Stopwatch.GetTimestamp() + "\t" + Stopwatch.Frequency
            + "\t" + ResponseNumber(Time.realtimeSinceStartup) + "\t" + combatResponseFloor
            + "\t" + combatResponseTrial + "\t" + stage + "\t" + combatResponseKind
            + "\t" + ResponseNumber(Time.timeScale) + "\t" + (combatPlayer.IsDodgeRolling ? "1" : "0")
            + "\t" + ResponseNumber(combatResponseDirection.x) + "\t" + ResponseNumber(combatResponseDirection.y);
        Action<string, int, SpeculativeRigidbody> record = delegate(string entity, int id, SpeculativeRigidbody body) {
            if (body == null) return;
            combatResponseRollMotion.WriteLine(prefix + "\t" + entity + "\t" + id
                + "\t" + ResponseNumber(body.UnitCenter.x) + "\t" + ResponseNumber(body.UnitCenter.y)
                + "\t" + ResponseNumber(body.Velocity.x) + "\t" + ResponseNumber(body.Velocity.y));
        };
        record("player", combatPlayer.GetInstanceID(), combatPlayer.specRigidbody);
        foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
            if (projectile != null && projectile.gameObject.activeInHierarchy
                && projectile.collidesWithPlayer && projectile.Owner != combatPlayer)
                record("projectile", projectile.GetInstanceID(), projectile.specRigidbody);
        combatResponseRollMotion.Flush();
    }

    private void ReleaseCombatResponse()
    {
        foreach (ResponseBinding binding in fullRunBindings.Values)
        {
            binding.value = 0f;
            binding.sampled = null;
        }
        combatResponseKind = "idle";
    }

    private bool CombatResponseInputReady()
    {
        PlayerController player = combatPlayer;
        return player != null && !player.healthHaver.IsDead && !player.healthHaver.PreventAllDamage
            && !Field<bool>("localDowned") && !player.IsInputOverridden && !GameManager.IsBossIntro
            && player.CurrentInputState == PlayerInputState.AllInput && Time.timeScale == 1f
            && !player.usingForcedInput && !player.forceAimPoint.HasValue
            && !player.forceFire && !player.forceFireDown && !player.forceFireUp;
    }

    private bool CombatResponseMotionSettled()
    {
        return combatPlayer != null && !combatPlayer.IsDodgeRolling
            && combatPlayer.knockbackComponent.sqrMagnitude
                + combatPlayer.immutableKnockbackComponent.sqrMagnitude == 0f;
    }

    private bool CombatResponseCanTravel()
    {
        return combatResponseActive && combatResponseTravelAllowed
            && (combatResponseKind == "idle" || combatResponseKind == "aim" || combatResponseKind == "fire")
            && CombatResponseInputReady() && CombatResponseMotionSettled();
    }

    private bool CombatResponseTravelEstablished(Vector2 origin)
    {
        return CombatResponseCanTravel()
            && Vector2.Dot(fullRunActions.Move.Vector, combatResponseTravelDirection) > .9f
            && Vector2.Dot(combatPlayer.LastCommandedDirection, combatResponseTravelDirection) > .9f
            && Vector2.Dot(combatPlayer.specRigidbody.UnitCenter - origin, combatResponseTravelDirection) > .1f;
    }

    private static float CombatResponseClosestApproach(Vector2 offset, Vector2 relativeVelocity, float seconds)
    {
        float speedSquared = relativeVelocity.sqrMagnitude;
        float time = speedSquared > 0f ? -Vector2.Dot(offset, relativeVelocity) / speedSquared : 0f;
        time = Math.Max(0f, Math.Min(seconds, time));
        return (offset + relativeVelocity * time).sqrMagnitude;
    }

    private float CombatResponseRollTravel(float elapsed)
    {
        DodgeRollStats stats = combatPlayer.rollStats;
        float duration = stats.GetModifiedTime(combatPlayer);
        if (!(duration > 0f) || float.IsInfinity(duration) || stats.speed == null)
            throw new InvalidOperationException("Combat response invalid native roll curve");
        float delay = stats.hasPreDodgeDelay ? stats.preDodgeDelay : 0f;
        float rolling = Math.Max(0f, elapsed - .1f - delay);
        // GetDodgeRollSpeed uses differences of this native cumulative curve.
        float fraction = Mathf.Clamp01(stats.speed.Evaluate(Mathf.Clamp01(rolling / duration)))
            - Mathf.Clamp01(stats.speed.Evaluate(0f));
        return combatPlayer.stats.MovementSpeed * Math.Min(.1f, elapsed)
            + stats.GetModifiedDistance(combatPlayer) * fraction;
    }

    private static float CombatResponseTrajectoryClearance(Vector2 offset, Vector2 projectileVelocity,
        Vector2 direction, float[] travel, float step)
    {
        float score = float.PositiveInfinity;
        for (int i = 1; i < travel.Length; i++)
        {
            Vector2 relative = offset + projectileVelocity * ((i - 1) * step) - direction * travel[i - 1];
            Vector2 velocity = projectileVelocity - direction * ((travel[i] - travel[i - 1]) / step);
            score = Math.Min(score, CombatResponseClosestApproach(relative, velocity, step));
        }
        return score;
    }

    private void ReleaseCombatResponseMovement()
    {
        fullRunBindings[fullRunActions.Right].value = fullRunBindings[fullRunActions.Left].value = 0f;
        fullRunBindings[fullRunActions.Up].value = fullRunBindings[fullRunActions.Down].value = 0f;
    }

    private void DriveCombatResponseTravel()
    {
        if (!CombatResponseCanTravel()) return;
        if (Time.realtimeSinceStartup >= combatResponseTravelAt)
        {
            combatResponseTravelAt = Time.realtimeSinceStartup + .15f;
            if (!TryCombatResponseDirection(1.5f, false, out combatResponseTravelDirection))
            {
                ReleaseCombatResponseMovement();
                return;
            }
        }
        if (combatResponseTravelDirection.sqrMagnitude == 0f) return;
        ReleaseCombatResponseMovement();
        fullRunBindings[CombatResponseMoveAction(combatResponseTravelDirection)].value = 1f;
    }

    private IEnumerator PrepareCombatResponseMove()
    {
        combatResponseTravelAllowed = false;
        ReleaseCombatResponseMovement();
        yield return WaitCombatResponseMotion();
        yield return WaitCombatResponse("native move corridor", delegate {
            return TryCombatResponseDirection(1.5f, false, out combatResponseDirection);
        }, 2f);
    }

    private IEnumerator PrepareCombatResponseRoll()
    {
        float until = Time.realtimeSinceStartup + 8f;
        combatResponseSeekingRoll = true;
        combatResponseTravelAllowed = false;
        ReleaseCombatResponseMovement();
        try
        {
            while (true)
            {
                AssertCombatResponseState();
                yield return WaitCombatResponseMotion();
                Vector2 direction;
                if (TryCombatResponseDirection(
                    combatPlayer.rollStats.GetModifiedDistance(combatPlayer) + 1f, true, out direction))
                {
                    combatResponseTravelAllowed = false;
                    ReleaseCombatResponseMovement();
                    combatResponseDirection = direction;
                    yield break;
                }
                if (Time.realtimeSinceStartup >= until)
                    throw new TimeoutException("Combat response native roll corridor reposition");
                // Only idle native movement may reposition the player. It is not a measured action.
                combatResponseTravelAllowed = true;
                combatResponseTravelAt = 0f;
                yield return new WaitForSeconds(.15f);
                combatResponseTravelAllowed = false;
                ReleaseCombatResponseMovement();
            }
        }
        finally
        {
            combatResponseSeekingRoll = false;
            combatResponseTravelAllowed = false;
            ReleaseCombatResponseMovement();
        }
    }

    private IEnumerator WaitCombatResponseMotion()
    {
        bool waiting = !CombatResponseMotionSettled();
        if (waiting) Log("COMBAT-RESPONSE waiting native motion before request");
        yield return WaitCombatResponse("native motion settled before request", CombatResponseMotionSettled, 5f);
        if (waiting) Log("COMBAT-RESPONSE native motion settled before request");
    }

    private void AssertCombatResponseState()
    {
        if (combatResponseFailure != null) throw new InvalidOperationException(combatResponseFailure);
        AssertFullRunBindings(combatPlayer);
        if (!CombatResponseInputReady())
        {
            TraceCombatResponseRoll("rejected");
            PlayerController player = combatPlayer;
            string state = player == null ? "player=null" :
                "dead=" + player.healthHaver.IsDead + " protected=" + player.healthHaver.PreventAllDamage
                + " downed=" + Field<bool>("localDowned") + " override=" + player.IsInputOverridden
                + " bossIntro=" + GameManager.IsBossIntro + " input=" + player.CurrentInputState
                + " timeScale=" + ResponseNumber(Time.timeScale) + " forced=" + player.usingForcedInput
                + " forceAim=" + player.forceAimPoint.HasValue + " fire=" + player.forceFire
                + "/" + player.forceFireDown + "/" + player.forceFireUp;
            throw new InvalidOperationException("Combat response requires live, unforced native input: "
                + state + " kind=" + combatResponseKind + " trial=" + combatResponseTrial
                + " timeOwners=" + CombatResponseTimeOwners());
        }
        if (CombatEnemies(combatPlayer.CurrentRoom).Count == 0)
            throw new InvalidOperationException("Combat response lost live enemies");
    }

    private string CombatResponseTimeOwners()
    {
        try
        {
            IList sources = AccessTools.Field(typeof(BraveTime), "m_sources").GetValue(null) as IList;
            IList multipliers = AccessTools.Field(typeof(BraveTime), "m_multipliers").GetValue(null) as IList;
            if (sources == null || multipliers == null) return "unavailable";
            List<string> entries = new List<string>();
            for (int i = 0; i < sources.Count && i < multipliers.Count; i++)
            {
                GameObject source = sources[i] as GameObject;
                entries.Add((source == null ? "null" : source.name + "#" + source.GetInstanceID())
                    + ":" + Convert.ToString(multipliers[i], System.Globalization.CultureInfo.InvariantCulture));
            }
            return "[" + string.Join(",", entries.ToArray()) + "]";
        }
        catch (Exception ex) { return "unavailable:" + ex.GetType().Name; }
    }

    private IEnumerator WaitCombatResponse(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            AssertCombatResponseState();
            if (Time.realtimeSinceStartup > until)
            {
                Log("COMBAT-RESPONSE timeout label=" + label + " kind=" + combatResponseKind
                    + " requestFrame=" + combatResponseRequestFrame + " sampleTick=" + combatResponseSample
                    + " sampleFrame=" + combatResponseSampleFrame + " direction=" + combatResponseDirection
                    + " moveInput=" + fullRunActions.Move.Vector
                    + " commanded=" + combatPlayer.LastCommandedDirection
                    + " origin=" + combatResponseOrigin + " position=" + combatPlayer.transform.position);
                throw new TimeoutException("Combat response " + label);
            }
            yield return null;
        }
        AssertCombatResponseState();
    }

    private void BeginCombatResponse(string kind, PlayerAction action)
    {
        AssertCombatResponseState();
        combatResponseKind = kind;
        combatResponseOrigin = combatPlayer.transform.position;
        combatResponseStartAngle = combatPlayer.CurrentGun.CurrentAngle;
        combatResponseRequestEnemies = CombatEnemies(combatPlayer.CurrentRoom).Count;
        combatResponseSample = combatResponseEffect = 0;
        combatResponseSampleFrame = 0;
        combatResponseRequestFrame = Time.frameCount;
        combatResponseRequest = Stopwatch.GetTimestamp();
        fullRunBindings[action].sampled = delegate {
            if (combatResponseSample != 0) return;
            combatResponseSample = Stopwatch.GetTimestamp();
            combatResponseSampleFrame = Time.frameCount;
        };
        fullRunBindings[action].value = 1f;
        Log("COMBAT-RESPONSE request floor=" + combatResponseFloor + " trial=" + combatResponseTrial
            + " kind=" + kind + " enemies=" + combatResponseRequestEnemies);
    }

    private void CompleteCombatResponse()
    {
        if (!combatResponseActive || combatResponseSample == 0 || combatResponseEffect != 0) return;
        AssertCombatResponseState();
        if (combatPlayer.knockbackComponent.sqrMagnitude + combatPlayer.immutableKnockbackComponent.sqrMagnitude != 0f)
            throw new InvalidOperationException("Combat response effect confounded by knockback");
        combatResponseEffect = Stopwatch.GetTimestamp();
        combatResponseCompleted++;
        combatResponseEvents.WriteLine(combatResponseFloor + "\t" + combatResponseTrial + "\t" + combatResponseKind
            + "\t" + combatResponseRequest + "\t" + combatResponseSample + "\t" + combatResponseEffect
            + "\t" + combatResponseRequestFrame + "\t" + combatResponseSampleFrame + "\t" + Time.frameCount
            + "\t" + Stopwatch.Frequency + "\t" + combatResponseRequestEnemies
            + "\t" + CombatEnemies(combatPlayer.CurrentRoom).Count);
    }

    private void CombatResponseProjectile(Projectile shot, float chance)
    {
        if (combatResponseKind == "fire" && shot != null && shot.Owner == combatPlayer)
            TryCompleteCombatResponse();
    }

    private void CombatResponseRoll(PlayerController player, Vector2 direction)
    {
        if (combatResponseKind == "roll" && player == combatPlayer
            && Vector2.Dot(direction.normalized, combatResponseDirection) > .9f)
            TryCompleteCombatResponse();
    }

    private void TryCompleteCombatResponse()
    {
        try { CompleteCombatResponse(); }
        catch (Exception ex) { combatResponseFailure = ex.Message; }
    }

    public static void ObserveCombatResponseAim(Gun __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.combatResponseActive || p.combatResponseKind != "aim"
            || p.combatPlayer == null || __instance != p.combatPlayer.CurrentGun) return;
        // The native method has applied any aim assist. Observe its actual rotation,
        // with the requested stick vector present; do not disable or emulate aim assist.
        if (Vector2.Dot(p.fullRunActions.Aim.Vector.normalized, p.combatResponseDirection) > .9f
            && Mathf.Abs(Mathf.DeltaAngle(__instance.CurrentAngle, p.combatResponseStartAngle)) > 1f)
            p.TryCompleteCombatResponse();
    }

    private int CombatResponseProjectileCount()
    {
        int count = 0;
        foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
            if (projectile != null && projectile.Owner != combatPlayer && projectile.gameObject.activeInHierarchy)
                count++;
        return count;
    }

    private void ObserveCombatResponseFrame()
    {
        if (!combatResponseActive || combatResponseFailure != null) return;
        try
        {
            TraceCombatResponseRoll("frame");
            AssertCombatResponseState();
            DriveCombatResponseTravel();
            float knockbackSquared = combatPlayer.knockbackComponent.sqrMagnitude
                + combatPlayer.immutableKnockbackComponent.sqrMagnitude;
            if (combatResponseKind != "idle" && combatResponseEffect == 0 && knockbackSquared != 0f)
                throw new InvalidOperationException("Combat response pending sample confounded by knockback");
            if (combatResponseKind == "move"
                && Vector2.Dot(combatPlayer.LastCommandedDirection, combatResponseDirection) > .9f
                && Vector2.Dot((Vector2)combatPlayer.transform.position - combatResponseOrigin, combatResponseDirection) > .01f)
                CompleteCombatResponse();
            int projectiles = CombatResponseProjectileCount();
            if (++combatResponseRows > 12000) throw new InvalidOperationException("Combat response row cap exceeded");
            combatResponseFrames.WriteLine(Stopwatch.GetTimestamp() + "\t" + Stopwatch.Frequency + "\t"
                + Time.frameCount + "\t" + combatResponseFloor + "\t" + combatResponseTrial + "\t" + combatResponseKind
                + "\t" + CombatEnemies(combatPlayer.CurrentRoom).Count + "\t" + projectiles
                + "\t" + combatEnemyShots + "\t" + ResponseNumber(knockbackSquared)
                + "\t" + ResponseNumber(combatPlayer.healthHaver.GetCurrentHealth())
                + "\t" + (combatResponseKind != "idle" && combatResponseEffect == 0 ? "1" : "0")
                + "\t" + (combatResponseTravelAllowed ? "1" : "0")
                + "\t" + ResponseNumber(fullRunActions.Move.Vector.x)
                + "\t" + ResponseNumber(fullRunActions.Move.Vector.y));
        }
        catch (Exception ex)
        {
            combatResponseFailure = ex.Message;
            Log("COMBAT-RESPONSE observation failed " + combatResponseFailure);
        }
    }

    private bool CombatResponseCorridorClear(Vector2 direction, float distance)
    {
        CollisionData collision = null;
        try
        {
            return !PhysicsEngine.Instance.RigidbodyCast(combatPlayer.specRigidbody,
                PhysicsEngine.UnitToPixel(direction * distance), out collision,
                collideWithTiles: true, collideWithRigidbodies: true);
        }
        finally { CollisionData.Pool.Free(ref collision); }
    }

    private Vector2 CombatResponseDirection(float distance, bool roll = false)
    {
        Vector2 direction;
        if (TryCombatResponseDirection(distance, roll, out direction)) return direction;
        throw new InvalidOperationException("Combat response has no native floor corridor");
    }

    private bool TryCombatResponseDirection(float distance, bool roll, out Vector2 best)
    {
        IntVector2 prior = combatPathStart;
        // Obstacle escape tests must use this query's origin, not the last forced walk.
        combatPathStart = combatPlayer.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor);
        try { return SelectCombatResponseDirection(distance, roll, out best); }
        finally { combatPathStart = prior; }
    }

    private bool SelectCombatResponseDirection(float distance, bool roll, out Vector2 best)
    {
        Vector2 here = combatPlayer.specRigidbody.UnitCenter;
        Vector2[] choices = { Vector2.right, Vector2.left, Vector2.up, Vector2.down };
        best = Vector2.zero;
        float bestScore = float.NegativeInfinity;
        bool trace = Time.realtimeSinceStartup >= combatResponseCorridorLogAt;
        string rejected = "";
        float[] travel = null;
        float step = 0f;
        if (roll)
        {
            float duration = combatPlayer.rollStats.GetModifiedTime(combatPlayer);
            float delay = combatPlayer.rollStats.hasPreDodgeDelay ? combatPlayer.rollStats.preDodgeDelay : 0f;
            step = (.1f + delay + duration + .2f) / 32f;
            travel = new float[33];
            for (int i = 0; i < travel.Length; i++) travel[i] = CombatResponseRollTravel(i * step);
        }
        for (int i = 0; i < choices.Length; i++)
        {
            Vector2 direction = choices[(i + combatResponseTrial) % choices.Length];
            bool ground = CombatClearLine(here, here + direction * distance);
            bool body = ground && CombatResponseCorridorClear(direction, distance);
            bool platform = body && FullRunRollPlatformsClear(here, here + direction * distance);
            if (ground && body && platform)
            {
                // This ranks normal input choices, not authoritative projectile motion.
                float score = 100f;
                Vector2 velocity = direction * combatPlayer.stats.MovementSpeed;
                foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
                {
                    if (projectile == null || !projectile.gameObject.activeInHierarchy
                        || !projectile.collidesWithPlayer || projectile.Owner == combatPlayer
                        || projectile.specRigidbody == null) continue;
                    Vector2 offset = projectile.specRigidbody.UnitCenter - here;
                    score = Math.Min(score, roll
                        ? CombatResponseTrajectoryClearance(offset, projectile.specRigidbody.Velocity,
                            direction, travel, step)
                        : CombatResponseClosestApproach(offset, projectile.specRigidbody.Velocity - velocity, .35f));
                }
                score += Vector2.Dot(direction, combatResponseTravelDirection) * .01f;
                if (!roll && combatResponseSeekingRoll && combatPlayer.CurrentRoom != null)
                {
                    Vector2 towardCenter = combatPlayer.CurrentRoom.area.UnitCenter - here;
                    // Prefer ordinary walking toward open room space when projectile clearance ties.
                    score += Vector2.Dot(direction, towardCenter.normalized) * .02f;
                }
                if (score > bestScore) { bestScore = score; best = direction; }
            }
            else if (trace) rejected += " direction=" + direction + " ground=" + ground
                + " body=" + body + " platform=" + platform;
        }
        if (best.sqrMagnitude > 0f)
        {
            if (roll) Log("COMBAT-RESPONSE roll direction=" + best + " clearanceSquared="
                + ResponseNumber(bestScore) + " horizon=" + ResponseNumber(step * 32f)
                + " nativeTravel=" + string.Join(",", Array.ConvertAll(travel,
                    delegate(float value) { return ResponseNumber(value); })));
            return true;
        }
        if (trace)
        {
            combatResponseCorridorLogAt = Time.realtimeSinceStartup + .5f;
            Log("COMBAT-RESPONSE corridor blocked origin=" + here + " distance="
                + ResponseNumber(distance) + " roll=" + roll + rejected);
        }
        return false;
    }

    private PlayerAction CombatResponseMoveAction(Vector2 direction)
    {
        return direction.x > .5f ? fullRunActions.Right : direction.x < -.5f ? fullRunActions.Left
            : direction.y > .5f ? fullRunActions.Up : fullRunActions.Down;
    }

    private IEnumerator RunCombatResponse(int floor)
    {
        Check(FullRunMode && CombatResponseMode && floor <= 2 && combatResponseFloors.Add(floor),
            "COMBAT-RESPONSE distinct first-two-boss native binding block");
        EnsureFullRunBindings(combatPlayer, "response-" + floor);
        if (combatResponseEvents == null)
        {
            new Harmony("com.local.etg.realplay.combatresponse").Patch(
                AccessTools.Method(typeof(Gun), "HandleAimRotation"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveCombatResponseAim"));
            combatResponseEvents = new StreamWriter(Path.Combine(output, "combat-response-events.tsv"));
            combatResponseEvents.AutoFlush = true;
            combatResponseEvents.WriteLine("floor\ttrial\tkind\trequestTick\tsampleTick\teffectTick\trequestFrame\tsampleFrame\teffectFrame\tfrequency\trequestEnemies\teffectEnemies");
            combatResponseFrames = new StreamWriter(Path.Combine(output, "combat-response-frames.tsv"));
            combatResponseFrames.AutoFlush = true;
            combatResponseFrames.WriteLine("tick\tfrequency\tframe\tfloor\ttrial\tkind\tenemies\tnonLocalProjectiles\tenemyShots\tknockbackSquared\thealth\tpending\ttravelAllowed\tmoveX\tmoveY");
            combatResponseRollMotion = new StreamWriter(Path.Combine(output, "combat-response-roll-motion.tsv"));
            combatResponseRollMotion.WriteLine("frame\ttick\tfrequency\tseconds\tfloor\ttrial\tstage\tkind\ttimeScale\trolling\tdirectionX\tdirectionY\tentity\tid\tx\ty\tvelocityX\tvelocityY");
        }
        CombatTrigger(false);
        combatPlayer.forceFire = combatPlayer.forceFireDown = combatPlayer.forceFireUp = false;
        combatPlayer.usingForcedInput = false;
        combatPlayer.forcedInput = Vector2.zero;
        combatPlayer.forceAimPoint = null;
        ReleaseCombatResponse();
        yield return Wait("COMBAT-RESPONSE roll settled", delegate { return !combatPlayer.IsDodgeRolling; }, 3f);
        yield return Barrier("combat-response-start" + floor);
        // Peer arrival does not mean the native intro/assembly input lock has cleared.
        yield return Wait("COMBAT-RESPONSE native input unlocked", delegate {
            ObserveFullRunControl(combatPlayer, CombatEnemies(combatPlayer.CurrentRoom).Count);
            return CombatResponseInputReady() && CombatEnemies(combatPlayer.CurrentRoom).Count > 0;
        }, 10f);
        yield return Barrier("combat-response-ready" + floor);
        AssertCombatResponseState();
        combatResponseFloor = floor;
        combatResponseShotsAtStart = combatEnemyShots;
        combatPlayer.PostProcessProjectile += CombatResponseProjectile;
        combatPlayer.OnRollStarted += CombatResponseRoll;
        combatResponseTravelAllowed = true;
        combatResponseTravelAt = 0f;
        combatResponseTravelDirection = Vector2.zero;
        combatResponseTrial = 0;
        combatResponseActive = true;
        try
        {
            Vector2 travelOrigin = combatPlayer.specRigidbody.UnitCenter;
            // A written binding is not yet a native movement sample.
            yield return WaitCombatResponse("native travel established", delegate {
                return CombatResponseTravelEstablished(travelOrigin);
            }, 2f);
            for (combatResponseTrial = 0; combatResponseTrial < 4; combatResponseTrial++)
            {
                combatResponseTravelAllowed = false;
                ReleaseCombatResponseMovement();
                yield return null;
                yield return PrepareCombatResponseMove();
                BeginCombatResponse("move", CombatResponseMoveAction(combatResponseDirection));
                yield return WaitCombatResponse("move", delegate { return combatResponseEffect != 0; }, 2f);
                yield return new WaitForSeconds(.1f);
                ReleaseCombatResponse();
                combatResponseTravelAllowed = true;
                combatResponseTravelAt = 0f;
                yield return new WaitForSeconds(.15f);

                // A large direction change permits assisted rotation to be observed too.
                yield return WaitCombatResponseMotion();
                float angle = combatPlayer.CurrentGun.CurrentAngle;
                combatResponseDirection = Mathf.Sin(angle * Mathf.Deg2Rad) >= 0 ? Vector2.down : Vector2.up;
                BeginCombatResponse("aim", combatResponseDirection.y > 0 ? fullRunActions.AimUp : fullRunActions.AimDown);
                yield return WaitCombatResponse("aim", delegate { return combatResponseEffect != 0; }, 2f);
                ReleaseCombatResponse();
                if (combatPlayer.CurrentGun.ClipShotsRemaining == 0)
                {
                    fullRunBindings[fullRunActions.ReloadAction].value = 1f;
                    yield return new WaitForSeconds(.1f);
                    ReleaseCombatResponse();
                }
                yield return WaitCombatResponse("weapon ready", delegate {
                    return !combatPlayer.CurrentGun.IsReloading && !combatPlayer.CurrentGun.IsFiring;
                }, 5f);
                yield return new WaitForSeconds(.25f);
                yield return WaitCombatResponseMotion();
                BeginCombatResponse("fire", fullRunActions.ShootAction);
                yield return WaitCombatResponse("projectile", delegate { return combatResponseEffect != 0; }, 2f);
                ReleaseCombatResponse();
                yield return new WaitForSeconds(.25f);

                yield return WaitCombatResponseMotion();
                yield return PrepareCombatResponseRoll();
                combatResponseRollTracing = true;
                TraceCombatResponseRoll("selected");
                fullRunBindings[CombatResponseMoveAction(combatResponseDirection)].value = 1f;
                yield return new WaitForSeconds(.1f);
                BeginCombatResponse("roll", fullRunActions.DodgeRollAction);
                TraceCombatResponseRoll("requested");
                yield return WaitCombatResponse("roll", delegate { return combatResponseEffect != 0; }, 2f);
                ReleaseCombatResponse();
                yield return WaitCombatResponse("roll ended", delegate { return !combatPlayer.IsDodgeRolling; }, 3f);
                TraceCombatResponseRoll("ended");
                combatResponseRollTracing = false;
                combatResponseTravelAllowed = true;
                combatResponseTravelAt = 0f;
                yield return new WaitForSeconds(.2f);
            }
            AssertCombatResponseState();
            if (role == "A") Check(combatEnemyShots > combatResponseShotsAtStart,
                "COMBAT-RESPONSE native enemies attacked during block");
            Check(combatResponseCompleted == floor * 16, "COMBAT-RESPONSE all native effects observed");
        }
        finally
        {
            combatResponseActive = false;
            combatResponseTravelAllowed = false;
            combatResponseRollTracing = false;
            ReleaseCombatResponse();
            combatPlayer.PostProcessProjectile -= CombatResponseProjectile;
            combatPlayer.OnRollStarted -= CombatResponseRoll;
        }
        yield return Barrier("combat-response-done" + floor);
    }

    private string RecordCombatResponseEvidence(string result)
    {
        if (!CombatResponseMode) return result;
        combatResponseActive = false;
        ReleaseCombatResponse();
        if (combatResponseEvents != null) combatResponseEvents.Dispose();
        if (combatResponseFrames != null) combatResponseFrames.Dispose();
        if (combatResponseRollMotion != null) combatResponseRollMotion.Dispose();
        bool pass = combatResponseFailure == null && combatResponseCompleted == 32
            && combatResponseFloors.SetEquals(new int[] { 1, 2 }) && combatResponseRows > 0;
        File.WriteAllText(Path.Combine(output, "combat-response-result.json"), "{\"schema\":1,\"passed\":"
            + (pass ? "true" : "false") + ",\"completed\":" + combatResponseCompleted
            + ",\"expected\":32,\"rows\":" + combatResponseRows
            + ",\"travelMode\":\"native-bindings\""
            + ",\"inputSource\":\"InControl.DeviceBindingSource\",\"hardwareLatencyMeasured\":false}");
        return pass ? result : "FAIL combat response incomplete; " + result;
    }
}
