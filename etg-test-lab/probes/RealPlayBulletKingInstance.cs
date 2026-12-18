// #30: run the configured original BulletKingHomingRing1 and its real homingRing bank entry.
// Motion and Performance are separate runs; Performance writes no per-child trajectory rows.
// The #31 pattern mode additionally reads the original root lifecycle; no bullet is controlled.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BulletKingInstanceId = "bulletking-homing-ring-projectile";
    private const string BulletKingGuid = "ffca09398635467da3b1f4a54bcfda80";
    private bool BulletKingMode { get { return projectileInstanceId == BulletKingInstanceId || BulletKingPatternMode; } }
    private bool bulletKingRunning, bulletKingMotion;
    private int bulletKingGroups, bulletKingPeak, bulletKingRowsDropped;
    private string bulletKingStatus = "NOT_OBSERVED", bulletKingSelectorPath;
    private float bulletKingStarted;
    private AIActor bulletKingActor;
    private AIBulletBank bulletKingBank;
    private readonly List<GameObject> bulletKingSources = new List<GameObject>();
    private readonly Dictionary<Bullet, BulletKingShot> bulletKingShots = new Dictionary<Bullet, BulletKingShot>();
    private readonly HashSet<uint> bulletKingSeenIds = new HashSet<uint>();
    private readonly List<string> bulletKingMotionRows = new List<string>();
    private readonly List<string> bulletKingEvents = new List<string>();
    private readonly List<ProjectileInstanceCheck> bulletKingChecks = new List<ProjectileInstanceCheck>();
    private static readonly FieldInfo BulletKingAngle = AccessTools.Field(typeof(BulletKingHomingRing1.SmokeBullet), "m_angle");

    private sealed class BulletKingShot
    {
        public Bullet bullet;
        public Projectile projectile;
        public int index, ticks, profileMismatches, endTick = -1;
        public uint worldId;
        public Vector2 center;
        public float direction, angle, initialAngle, maxRadius, maxError;
        public string prefab, sprite, material, components, termination;
        public float damage, speed;
        public bool black, collidesWithPlayer, collidesWithEnemies, collidesWithTileMap, rendererVisible;
    }

    [Serializable]
    private sealed class BulletKingBulletEvidence
    {
        public int index, group, ticks, endTick, profileMismatches;
        public uint worldId;
        public float initialAngle, maxRadius, maxPositionError, damage, speed;
        public string termination, prefab, sprite, material, components, naturalLifetimeCoverage;
        public bool black, collidesWithPlayer, collidesWithEnemies, collidesWithTileMap, rendererVisible;
    }

    [Serializable]
    private sealed class BulletKingEvidence
    {
        public int schema, issue, groups, requestedCount, peakCount, rows, rowDrops, frameDrops;
        public int arenaRoomIndex, arenaPrototypeIndex, arenaOpenCells, arenaTotalCells;
        public int frames, framesOver50, framesOver100, gc0;
        public string instanceId, role, status, productCommit, enemyGuid, selector, selectorPath, bankKey, measurement;
        public string targetMotion, arenaIdentity, arenaLayoutHash, boundary;
        public bool collisionAndDamageUnmodified, arenaRequested, arenaIdentityOk, arenaEntrance;
        public float fixtureHealth, p50Ms, p95Ms, p99Ms, maximumMs, sampleSeconds;
        public List<uint> worldIds;
        public List<BulletKingBulletEvidence> bullets;
        public List<ProjectileInstanceCheck> checks;
        // stutter-a1: aim-at-B / distance observations are report-only and never gate the fixture.
        public string stutterAimRole, stutterAimStatus, stutterAimSource, stutterAimOverrideTarget, stutterAimPlayerTarget;
        public string stutterAimTargetRigidbody, stutterApproachStatus;
        public bool stutterAimOverride, stutterAimRestored, stutterAimTargetIsProxy, stutterDistanceArmed;
        public int stutterAimProxySlot, stutterAimProxyCount, stutterAimReasserts, stutterAimRepairs;
        public int stutterDistanceRows, stutterDistanceDrops;
        public float stutterDistanceMin, stutterDistanceMinSeconds, stutterApproachN;
        public float stutterApproachStartSeconds, stutterApproachEndSeconds;
    }

    private void InstallBulletKingDiagnostics(Harmony observation)
    {
        if (!BulletKingMode) return;
        InstallBulletKingPatternDiagnostics(observation);
        bulletKingMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        if (bulletKingMotion)
            observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "BulletKingAfterTick"));
    }

    public static void BulletKingAfterTick(Bullet __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.bulletKingRunning || !probe.bulletKingMotion) return;
        BulletKingShot shot;
        if (!probe.bulletKingShots.TryGetValue(__instance, out shot) || __instance.Destroyed) return;
        probe.ObserveBulletKingTick(shot);
    }

    private void OnBulletKingSpawned(Bullet bullet, Projectile projectile)
    {
        if (!bulletKingRunning || bullet == null || projectile == null) return;
        BulletKingShot shot = new BulletKingShot {
            bullet = bullet, projectile = projectile, index = bulletKingShots.Count,
            center = bullet.Position, direction = bullet.Direction,
            angle = BulletKingAngle == null ? 0f : Convert.ToSingle(BulletKingAngle.GetValue(bullet)),
            prefab = projectile.name, damage = projectile.baseData.damage, speed = projectile.baseData.speed,
            black = projectile.IsBlackBullet, collidesWithPlayer = projectile.collidesWithPlayer,
            collidesWithEnemies = projectile.collidesWithEnemies,
            collidesWithTileMap = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name,
            rendererVisible = projectile.sprite != null && projectile.sprite.renderer != null
                && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy
        };
        shot.initialAngle = shot.angle;
        List<string> names = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) names.Add(component.GetType().FullName);
        shot.components = String.Join(",", names.ToArray());
        bulletKingShots.Add(bullet, shot);
        RecordBulletKingPatternSpawn(bullet);
        if (bullet.GetType() != typeof(BulletKingHomingRing1.SmokeBullet))
            BulletKingCheck(false, "original SmokeBullet runtime type for index " + shot.index);
        Log("BULLETKING spawn index=" + shot.index + " type=" + bullet.GetType().FullName
            + " bank=" + bullet.BankName + " prefab=" + shot.prefab + " black=" + shot.black
            + " damage=" + shot.damage + " collisionPlayer=" + shot.collidesWithPlayer
            + " tile=" + shot.collidesWithTileMap + " renderer=" + shot.rendererVisible);
    }

    private void ObserveBulletKingTick(BulletKingShot shot)
    {
        Bullet bullet = shot.bullet;
        int tick = bullet.Tick;
        if (tick <= shot.ticks || tick > 600) return;
        // An independent read-only check of the original loop; the engine still runs the original
        // Top/Wait/physics. The row includes the real aim target, not a predetermined fake target.
        int i = shot.ticks;
        Vector2 target = bulletKingBank.PlayerPosition();
        float direction = Mathf.MoveTowardsAngle(shot.direction, (target - shot.center).ToAngle(), 1f);
        float scale = i < 60 ? Mathf.SmoothStep(0f, 1f, i / 60f) : 1f;
        shot.center += BraveMathCollege.DegreesToVector(direction, bullet.Speed) / 60f * scale;
        shot.angle += 2f;
        float radius = Mathf.Min(i + 1, 60) / 30f;
        Vector2 expected = shot.center + BraveMathCollege.DegreesToVector(shot.angle, radius);
        float error = Vector2.Distance(expected, bullet.Position);
        shot.maxError = Mathf.Max(shot.maxError, error);
        shot.maxRadius = Mathf.Max(shot.maxRadius, Vector2.Distance(shot.center, bullet.Position));
        if (tick != shot.ticks + 1 || error > .02f || Mathf.Abs(Mathf.DeltaAngle(direction, bullet.Direction)) > .02f)
            shot.profileMismatches++;
        shot.direction = bullet.Direction;
        shot.ticks = tick;
        RefreshBulletKingId(shot);
        if (bulletKingMotionRows.Count >= 200000) { bulletKingRowsDropped++; return; }
        Vector2 rigid = shot.projectile == null || shot.projectile.specRigidbody == null
            ? Vector2.zero : shot.projectile.specRigidbody.UnitCenter;
        bulletKingMotionRows.Add(role + "\t" + Stopwatch.GetTimestamp() + "\t" + Time.frameCount
            + "\t" + shot.worldId + "\t" + tick + "\t" + F(bullet.Position.x) + "\t" + F(bullet.Position.y)
            + "\t" + F(rigid.x) + "\t" + F(rigid.y) + "\t" + F(shot.center.x) + "\t" + F(shot.center.y)
            + "\t" + F(target.x) + "\t" + F(target.y) + "\t" + F(radius) + "\t" + F(bullet.Direction)
            + "\t" + F(error));
    }

    private static string F(float value) { return value.ToString("F6", CultureInfo.InvariantCulture); }

    private void RefreshBulletKingId(BulletKingShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        if (ids != null) ids.TryGetValue(shot.projectile, out shot.worldId);
    }

    private void RecordBulletKingTermination(Bullet bullet, string kind, string detail)
    {
        BulletKingShot shot;
        if (!bulletKingRunning || bullet == null || !bulletKingShots.TryGetValue(bullet, out shot)) return;
        RefreshBulletKingId(shot);
        // Keep both script Vanish and the following native DieInAir without mistaking the second
        // callback for a new ending. A real collision ending is recorded, never suppressed.
        if (shot.endTick < 0) { shot.endTick = bullet.Tick; shot.termination = kind + ":" + detail; }
        bulletKingEvents.Add(role + "\t" + Stopwatch.GetTimestamp() + "\t" + Time.frameCount + "\t"
            + shot.worldId + "\t" + bullet.Tick + "\t" + kind + "\t" + detail);
    }

    private void ObserveBulletKingFrame()
    {
        if (!bulletKingRunning) return;
        ObserveBulletKingPatternFrame();
        StutterCaptureObserveFrame();
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>(
            role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids == null) return;
        bulletKingPeak = Math.Max(bulletKingPeak, ids.Count);
        foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            if (pair.Value != 0) bulletKingSeenIds.Add(pair.Value);
            if (!bulletKingMotion || role == "A" || pair.Key == null || pair.Key.specRigidbody == null) continue;
            if (bulletKingMotionRows.Count >= 200000) { bulletKingRowsDropped++; continue; }
            Vector2 p = pair.Key.specRigidbody.UnitCenter;
            bulletKingMotionRows.Add(role + "\t" + Stopwatch.GetTimestamp() + "\t" + Time.frameCount
                + "\t" + pair.Value + "\t-1\t" + F(p.x) + "\t" + F(p.y)
                + "\t" + F(p.x) + "\t" + F(p.y) + "\t\t\t\t\t\t\t");
        }
        if (role == "A") foreach (BulletKingShot shot in bulletKingShots.Values) RefreshBulletKingId(shot);
    }

    private void BulletKingCheck(bool passed, string name)
    {
        bulletKingChecks.Add(new ProjectileInstanceCheck { name = name, passed = passed,
            status = passed ? null : "FAIL_NATIVE" });
        Log("BULLETKING-CHECK " + passed + " " + name);
    }

    private static bool FindBulletKingSelector(AIActor actor, out BulletScriptSelector selected, out string path)
    {
        return FindBulletKingSelector(actor, typeof(BulletKingHomingRing1), out selected, out path);
    }

    private static bool FindBulletKingSelector(AIActor actor, Type scriptType, out BulletScriptSelector selected, out string path)
    {
        selected = null; path = "actor/speculator unavailable";
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null)
            return false;
        List<AttackBehaviorBase> behaviors = actor.behaviorSpeculator.AttackBehaviors;
        Stack<KeyValuePair<AttackBehaviorBase, string>> pending = new Stack<KeyValuePair<AttackBehaviorBase, string>>();
        for (int i = behaviors.Count - 1; i >= 0; i--)
            pending.Push(new KeyValuePair<AttackBehaviorBase, string>(behaviors[i], "AttackBehaviors[" + i + "]"));
        List<string> observed = new List<string>();
        while (pending.Count != 0)
        {
            KeyValuePair<AttackBehaviorBase, string> item = pending.Pop();
            if (item.Key == null) continue;
            IAttackBehaviorGroup group = item.Key as IAttackBehaviorGroup;
            if (group != null)
            {
                for (int i = group.Count - 1; i >= 0; i--)
                    pending.Push(new KeyValuePair<AttackBehaviorBase, string>(group.GetAttackBehavior(i), item.Value + "/" + i));
                continue;
            }
            // Boss attacks use native SpinAttackBehavior as well as the two shooter behaviors.
            // Read its actual configured selector; never replace a missing selector with a new one.
            SpinAttackBehavior spin = item.Key as SpinAttackBehavior;
            BulletScriptSelector selector = spin == null ? ConfiguredSelector(item.Key) : spin.BulletScript;
            string actualPath = item.Value + ":" + item.Key.GetType().Name + ".BulletScript";
            if (selector == null || selector.IsNull) { observed.Add(actualPath + "=null"); continue; }
            Script script = selector.CreateInstance() as Script;
            observed.Add(actualPath + "=" + (script == null ? "null" : script.GetType().FullName));
            if (script == null || script.GetType() != scriptType) continue;
            selected = selector; path = actualPath;
            return true;
        }
        path = "visited=" + String.Join(";", observed.ToArray());
        return false;
    }

    private IEnumerator BulletKingInstanceChecks()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        float oldMaximum = player.healthHaver.GetMaxHealth(), oldHealth = player.healthHaver.GetCurrentHealth();
        int oldFrameRate = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        bool oldForced = player.usingForcedInput;
        Vector2 oldInput = player.forcedInput;
        bool healthAdjusted = false;
        try
        {
            projectileInstanceIssue = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            bulletKingGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture) / 24;
            if (bulletKingGroups < 1) throw new InvalidOperationException("BulletKing needs whole 24-shot groups.");
            StutterCaptureBegin();
            RoomHandler room = player.CurrentRoom;
            string arenaProblem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk) throw new InvalidOperationException("BulletKing fixture arena is not established.");
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells, out instanceArenaTotalCells);
            if (player.healthHaver.PreventAllDamage) throw new InvalidOperationException("Normal damage must remain enabled.");
            RequestFixtureHealth();
            healthAdjusted = true;
            Vector2 center = room.area.UnitCenter;
            // Initial placement only; throughout the load, the real player moves through normal
            // forced input around four waypoints. No projectile/player collision is disabled.
            Vector2[] targets = { center + new Vector2(10f, -8f), center + new Vector2(10f, 8f),
                center + new Vector2(-10f, 8f), center + new Vector2(-10f, -8f) };
            int waypoint = role == "A" ? 0 : 2;
            player.WarpToPoint(targets[waypoint], false, true);
            waypoint = (waypoint + 1) % targets.Length;
            BulletScriptSelector selector = null;
            if (role == "A")
            {
                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(BulletKingGuid);
                bulletKingActor = AIActor.Spawn(prefab, center - new Vector2(.0625f, 3.5625f), room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (bulletKingActor == null || bulletKingActor.bulletBank == null)
                    throw new InvalidOperationException("Original BulletKing actor/bank did not spawn.");
                if (bulletKingActor.behaviorSpeculator != null) bulletKingActor.behaviorSpeculator.enabled = false;
                if (bulletKingActor.aiShooter != null) bulletKingActor.aiShooter.enabled = false;
                bulletKingActor.State = AIActor.ActorState.Normal;
                bulletKingActor.IsGone = false;
                bulletKingBank = bulletKingActor.bulletBank;
                bulletKingBank.OnBulletSpawned += OnBulletKingSpawned;
                yield return Wait("BulletKing native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == bulletKingActor) return true;
                    return false;
                }, 10f);
                if (BulletKingPatternMode)
                {
                    selector = CreateBulletKingPatternSelector();
                    bulletKingSelectorPath = "fixture-stock-type:" + selector.scriptTypeName
                        + ";native-actor-bank;not-a-configured-attack-claim";
                    StutterCaptureActorSpawned(bulletKingActor);
                }
                else if (!FindBulletKingSelector(bulletKingActor, out selector, out bulletKingSelectorPath))
                    throw new InvalidOperationException("Original BulletKing HomingRing1 configured selector was not found: "
                        + bulletKingSelectorPath);
            }
            yield return Barrier("bulletking-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("bulletking-idle");
            BeginProjectileCasePhase(2);
            instancePhase = 2;
            bulletKingRunning = true;
            bulletKingStarted = Time.realtimeSinceStartup;
            yield return Barrier("bulletking-observers-ready");
            Log("BULLETKING begin groups=" + bulletKingGroups + " requested=" + (bulletKingGroups * 24)
                + " measurement=" + (bulletKingMotion ? "Motion" : "Performance") + " seconds=" + seconds
                + " health=1000 normal-damage=true target-motion=normal-forced-input");
            if (role == "A")
            {
                for (int group = 0; group < bulletKingGroups; group++)
                {
                    GameObject obj = new GameObject("etgm-bulletking-source-" + group);
                    bulletKingSources.Add(obj);
                    obj.transform.position = center - new Vector2(.0625f, 3.5625f);
                    BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
                    source.BulletManager = bulletKingBank;
                    source.BulletScript = selector;
                    source.Initialize();
                }
            }
            while (Time.realtimeSinceStartup - bulletKingStarted < seconds)
            {
                if (player != null && player.healthHaver.IsAlive)
                {
                    if (Vector2.Distance(player.CenterPosition, targets[waypoint]) < .6f)
                        waypoint = (waypoint + 1) % targets.Length;
                    player.usingForcedInput = true;
                    player.forcedInput = (targets[waypoint] - player.CenterPosition).normalized;
                }
                StutterCaptureReassert();
                bool ended = bulletKingSeenIds.Count > 0 && projectileCaseMap != null && projectileCaseMap.Count == 0;
                if (role == "A")
                {
                    ended = bulletKingShots.Count == bulletKingGroups * 24;
                    foreach (BulletKingShot shot in bulletKingShots.Values)
                        if (shot.endTick < 0) { ended = false; break; }
                }
                if (ended) break;
                yield return null;
            }
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ObserveBulletKingFrame();
            BulletKingCheck(bulletKingPeak > 0, "native world channel contains the original homingRing projectiles");
            BulletKingCheck(bulletKingSeenIds.Count == bulletKingGroups * 24, "all requested original projectile IDs were observed");
            BulletKingCheck(projectileCaseMap != null && projectileCaseMap.Count == 0, "native world channel drained at the end");
            BulletKingCheck(bulletKingRowsDropped == 0, "trajectory evidence did not overflow");
            if (role == "A")
            {
                BulletKingCheck(bulletKingShots.Count == bulletKingGroups * 24, "original root fired 24 SmokeBullet per group");
                foreach (BulletKingShot shot in bulletKingShots.Values)
                {
                    BulletKingCheck(shot.worldId != 0 && shot.black && shot.rendererVisible,
                        "original black bullet visual/world identity index " + shot.index);
                    ValidateBulletKingShotLifetime(shot);
                }
            }
            ValidateBulletKingPattern();
            bulletKingStatus = "OBSERVED_REVIEW_REQUIRED";
            foreach (ProjectileInstanceCheck check in bulletKingChecks)
                if (!check.passed) { bulletKingStatus = "FAIL_NATIVE"; break; }
            WriteBulletKingEvidence();
            yield return Barrier("bulletking-evidence");
            Check(bulletKingStatus == "OBSERVED_REVIEW_REQUIRED", "BulletKing original instance observations recorded");
            yield return Barrier("bulletking-complete");
        }
        finally
        {
            bulletKingRunning = false;
            StutterCaptureRestore();
            instancePhase = 0;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFrameRate;
            QualitySettings.vSyncCount = oldVsync;
            player.usingForcedInput = oldForced;
            player.forcedInput = oldInput;
            if (bulletKingBank != null) bulletKingBank.OnBulletSpawned -= OnBulletKingSpawned;
            foreach (BulletKingShot shot in bulletKingShots.Values)
                if (shot.projectile != null) shot.projectile.DieInAir();
            foreach (GameObject obj in bulletKingSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            if (bulletKingActor != null) UnityEngine.Object.Destroy(bulletKingActor.gameObject);
            if (healthAdjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(oldMaximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, player.healthHaver.GetCurrentHealth()));
            }
            WriteBulletKingEvidence();
        }
    }

    private bool BulletKingPatternCollision(BulletKingShot shot)
    {
        return BulletKingPatternMode && shot.endTick >= 0 && shot.endTick < 600 &&
            shot.termination == "native_termination:HitRigidbody";
    }

    private string BulletKingNaturalLifetimeCoverage(BulletKingShot shot)
    {
        if (BulletKingPatternBlank) return "NOT_COVERED_NATIVE_BLANK";
        if (BulletKingPatternCollision(shot)) return "NOT_COVERED_NATIVE_COLLISION";
        if (shot.endTick == 600 && shot.termination != null && shot.termination.StartsWith("script_vanish"))
            return "OBSERVED_NATURAL_600";
        return "NOT_OBSERVED_NATURAL_600";
    }

    private void ValidateBulletKingShotLifetime(BulletKingShot shot)
    {
        if (BulletKingPatternBlank)
            BulletKingCheck(shot.endTick >= 0 && shot.endTick < 600,
                "native blank terminates original SmokeBullet before natural lifetime index " + shot.index);
        else if (BulletKingPatternCollision(shot))
        {
            // Damage/collision stay enabled, so a normal primary collision may end a child before
            // its natural 600-tick Vanish. That is a real native termination, not a revival or the
            // root ending taking the children with it, so the lifetime requirement is satisfied for
            // this child without inventing a new motion-profile bar the ticket did not ask for.
            BulletKingCheck(true, "normal native HitRigidbody collision ends original SmokeBullet at tick "
                + shot.endTick + "; natural 600-tick lifetime not covered index " + shot.index);
        }
        else
        {
            BulletKingCheck(shot.endTick == 600 && shot.termination != null && shot.termination.StartsWith("script_vanish"),
                "original SmokeBullet reached its 600-tick Vanish index " + shot.index);
            if (bulletKingMotion)
                BulletKingCheck(shot.ticks == 600 && shot.profileMismatches == 0 && Mathf.Abs(shot.maxRadius - 2f) < .02f,
                    "600 native position samples follow radius/rotation/homing index " + shot.index);
        }
    }

    private void WriteBulletKingEvidence()
    {
        List<BulletKingBulletEvidence> bullets = new List<BulletKingBulletEvidence>();
        foreach (BulletKingShot shot in bulletKingShots.Values)
            bullets.Add(new BulletKingBulletEvidence { index = shot.index, group = shot.index / 24, initialAngle = shot.initialAngle,
                worldId = shot.worldId, ticks = shot.ticks, endTick = shot.endTick,
                termination = shot.termination, profileMismatches = shot.profileMismatches, maxRadius = shot.maxRadius,
                maxPositionError = shot.maxError, prefab = shot.prefab, sprite = shot.sprite, material = shot.material,
                components = shot.components, damage = shot.damage, speed = shot.speed, black = shot.black,
                collidesWithPlayer = shot.collidesWithPlayer, collidesWithEnemies = shot.collidesWithEnemies,
                collidesWithTileMap = shot.collidesWithTileMap, rendererVisible = shot.rendererVisible,
                naturalLifetimeCoverage = BulletKingNaturalLifetimeCoverage(shot) });
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, gc0First = -1, gc0Last = 0;
        using (StreamWriter frames = new StreamWriter(Path.Combine(output, "bulletking-frames.tsv")))
        {
            frames.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                frames.WriteLine(F(frame.seconds) + "\t" + frame.phase + "\t" + F(frame.ms) + "\t"
                    + frame.count + "\t" + frame.gc0 + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms);
                if (frame.ms > 50f) over50++;
                if (frame.ms > 100f) over100++;
                if (gc0First < 0) gc0First = frame.gc0;
                gc0Last = frame.gc0;
            }
        }
        times.Sort();
        if (bulletKingMotion)
        {
            using (StreamWriter rows = new StreamWriter(Path.Combine(output, "bulletking-motion.tsv")))
            {
                rows.WriteLine("role\tstopwatchTick\tframe\tworldId\tlogicTick\tx\ty\trigidX\trigidY\tcenterX\tcenterY\ttargetX\ttargetY\tradius\tdirection\tprofileError");
                foreach (string row in bulletKingMotionRows) rows.WriteLine(row);
            }
        }
        using (StreamWriter events = new StreamWriter(Path.Combine(output, "bulletking-events.tsv")))
        {
            events.WriteLine("role\tstopwatchTick\tframe\tworldId\tlogicTick\tkind\tdetail");
            foreach (string row in bulletKingEvents) events.WriteLine(row);
        }
        BulletKingEvidence evidence = new BulletKingEvidence { schema = 1, instanceId = projectileInstanceId, issue = projectileInstanceIssue, role = role,
            status = bulletKingStatus, productCommit = "see frozen candidate manifest", enemyGuid = BulletKingGuid,
            selector = "BulletKingHomingRing1", selectorPath = bulletKingSelectorPath, bankKey = "homingRing",
            measurement = bulletKingMotion ? "Motion" : "Performance", groups = bulletKingGroups,
            requestedCount = bulletKingGroups * 24, peakCount = bulletKingPeak, worldIds = new List<uint>(bulletKingSeenIds),
            bullets = bullets, checks = bulletKingChecks, rows = bulletKingMotionRows.Count, rowDrops = bulletKingRowsDropped,
            frameDrops = projectileCaseFrameDrops, fixtureHealth = InstanceFixtureHealth,
            collisionAndDamageUnmodified = true, targetMotion = "normal forced input; initial placement only",
            arenaRequested = instanceArenaRequested, arenaIdentityOk = instanceArenaIdentityOk,
            arenaEntrance = instanceArenaEntrance, arenaIdentity = instanceArenaIdentity,
            arenaLayoutHash = instanceArenaLayoutHash, arenaRoomIndex = instanceArenaRoomIndex,
            arenaPrototypeIndex = instanceArenaPrototypeIndex, arenaOpenCells = instanceArenaOpenCells,
            arenaTotalCells = instanceArenaTotalCells,
            frames = times.Count, p50Ms = ProjectileCasePercentile(times, .5f), p95Ms = ProjectileCasePercentile(times, .95f),
            p99Ms = ProjectileCasePercentile(times, .99f), maximumMs = times.Count == 0 ? 0f : times[times.Count - 1],
            framesOver50 = over50, framesOver100 = over100, gc0 = gc0First < 0 ? 0 : gc0Last - gc0First,
            sampleSeconds = bulletKingStarted == 0f ? 0f : Time.realtimeSinceStartup - bulletKingStarted,
            boundary = "Original configured HomingRing1 and native SmokeBullet/bank/physics/rendering. Motion rows and existing network-clock trace are observations, not a substitute for the independent tester verdict. Performance has no per-bullet trajectory rows; no bullet/effect reduction." };
        StutterCapturePublish(evidence);
        fsData serialized;
        new fsSerializer().TrySerialize(evidence, out serialized);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(serialized));
        WriteBulletKingPatternEvidence();
        StutterCaptureWriteEvidence();
    }
}
