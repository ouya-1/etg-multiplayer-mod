// g168 (issue #36, parent #23): the independent native entry for one original red shotgun man
// attack. The enemy prefab, its default BulletBank, the real `BulletShotgunManRedBasicAttack1`
// selector and the projectile objects are the originals; nothing here re-implements the five-shot
// spread or the bank. The fixture only stops its own source actor controllers and its own
// BulletScriptSource. Bullet damage, collision and rendering stay untouched.
//
// Measured original (Assembly-CSharp.dll, `BulletShotgunManRedBasicAttack1.Top`):
//   for (int i = -2; i <= 2; i++) Fire(new Direction(i * 6, DirectionType.Aim), new Speed(5f));
// i.e. one aimed volley of five bullets at -12/-6/0/+6/+12 degrees relative to the aim angle at
// fire time, each at absolute speed 5. The dry run below re-runs exactly that original class to
// measure the five relative directions and the speed instead of restating them from the issue.
//
// Two entry shapes share this file:
//   * single wave (default): one real volley, both peers compare the same volley by real world ID.
//   * multi wave (optional, `-etgm-projectile-wave-mode script-overlap`): many real volleys
//     scheduled on a native BulletScript tick clock, for the frame-cost pressure observation.
//
// NOT claimed here: that the run is smooth, that #36 is passed, or that offline/compiled equals a
// native result. This file only makes the native entry runnable; physical execution is the
// coordinator's.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string RedShotgunInstanceId = "red-shotgun-spread";
    private const string RedShotgunScriptType = "BulletShotgunManRedBasicAttack1";
    // The verified source identity, read from the shipped EnemyDatabase asset
    // (EtG_Data/StreamingAssets/Assets/enemies_base_001): the normal (red) shotgun man entry is
    // named `BulletShotgunMan` (path Assets/Data/Enemies/BulletShotgunMan.prefab) and carries the
    // enemy GUID 128db2f0781141bcb505d8f00f9e4d47. `BulletShotgunMan_Pirate` and `BulletmanTitan`
    // configure the same original script and are not this instance's source, so the lookup binds
    // this verified name+GUID pair instead of accepting any prefab that resolves the script.
    private const string RedShotgunPrefabName = "BulletShotgunMan";
    private const string RedShotgunEnemyGuid = "128db2f0781141bcb505d8f00f9e4d47";
    // The original fires exactly five bullets (i = -2..2). A different count means the configured
    // selector is not the class this entry is bound to, and the run fails instead of being adapted.
    private const int RedShotgunVolley = 5;
    private const float RedShotgunSpeed = 5f;
    private const float RedShotgunAngleStep = 6f;
    private const float RedShotgunSafetyMargin = 0.5f;
    private const int RedShotgunMaximumRows = 60000;
    private const int RedShotgunMaximumDryTicks = 2400;
    // The volley's own flight is straight, so the arena bound is the measured reach (speed *
    // lifetime) plus a margin; straight flight still needs the lane to be long enough to observe.
    private const float RedShotgunMinimumReach = 12f;

    private bool RedShotgunMode { get { return projectileInstanceId == RedShotgunInstanceId; } }

    // Red shotgun state. It reuses the shared instance fields the evidence writer already publishes
    // (instanceBullets/instanceProjectiles/instanceWorldIds/instanceEnds/... ) and adds only what is
    // specific to this entry: the selected original script, the volley records, the native schedule
    // clock and the replica direction table the client needs to check the spread without re-aiming.
    private BulletScriptSelector redShotgunSelector;
    // The real enemy GUID and name discovered at runtime, published in the evidence instead of the
    // hardcoded Bashellisk guid. Both stay null until discovery succeeds.
    private string instanceEnemyGuid;
    private float[] redShotgunDryDirections;
    private float[] redShotgunDrySpeeds;
    private string redShotgunWaveMode;
    private bool redShotgunMotion;
    private int redShotgunAuthorityVolleys, redShotgunPeakAlive, redShotgunOverlapTransitions;
    // g201 (#36): whether this peer really read the authority's volley count back. Without it a
    // client has NO number of volleys and must say so instead of publishing a fabricated 0.
    private bool redShotgunAuthorityVolleysKnown;
    // How long the observing peer really waited for its own replicas to drain before writing its
    // completion receipt (bounded; published so the wait is visible rather than invisible).
    private float redShotgunReplicaDrainSeconds;
    // #36 diagnosis (approved): how many projectiles this fixture's own drive really made the
    // engine create. It is counted at the one place the fixture's own source object produces a
    // projectile -- the native bank callback below -- before the observation gate, so a bullet
    // that was really generated but not captured can never be read as "never generated". It is a
    // diagnostic published beside the network-side count only: no Check consumes it, so it is
    // never a pass condition and never a fail condition.
    private int instanceSelfSpawned;
    private readonly Dictionary<Transform, RedShotgunVolleyRecord> redShotgunSources = new Dictionary<Transform, RedShotgunVolleyRecord>();
    private readonly List<GameObject> redShotgunSourceObjects = new List<GameObject>();
    private RedShotgunWavePlan redShotgunPlan;
    private List<RedShotgunVolleyRecord> redShotgunVolleys;
    private RedShotgunScriptClock redShotgunClock;
    private string redShotgunClockType;
    private int redShotgunFinalTick, redShotgunScriptTicksAtEnd;
    private bool redShotgunTicksCoverLifetime, redShotgunScheduleInterrupted, redShotgunLoadDrained;
    // g170: whether the two-peer completion exchange really closed on this peer's real read-back.
    private bool redShotgunLoadCompleteObserved;
    private float redShotgunLoadSeconds;
    private string redShotgunLoadFailure;
    private int redShotgunLoadFirstFrame, redShotgunLoadLastFrame;
    private readonly List<uint> redShotgunReplicaIds = new List<uint>();
    private readonly Dictionary<uint, float> redShotgunReplicaDirection = new Dictionary<uint, float>();
    // g202 (#36): the client's own continuity of the shown direction: the largest change between two
    // consecutive observations of the same replica, so "the client kept the direction it was given" and
    // "the client re-aimed it" are two different published numbers instead of one overwritten value.
    private readonly Dictionary<uint, float> redShotgunReplicaDrift = new Dictionary<uint, float>();
    // g202 (#36): the load-window frame distribution of the shared per-frame probe series, published
    // through the same evidence fields the pressure entry already uses (loadFrames / loadP50 / p95 / p99 /
    // max / over50 / over100). These stayed 0 for this entry, so the Performance axis published
    // `loadFrames=0` and no percentiles even though the series had thousands of real intervals.
    private int redShotgunLoadFrames, redShotgunLoadOver50, redShotgunLoadOver100, redShotgunLoadPeakAlive;
    private float redShotgunLoadP50, redShotgunLoadP95, redShotgunLoadP99, redShotgunLoadMaximum;
    // Per-bullet lane length measured with the fixture's own projectile-layer raycast, aligned with
    // instanceBullets. See RedShotgunLaneWallDistance for why the shared model clearance is not the lane.
    // The lane only depends on the fire point and the shot's direction, and the Performance axis measures
    // its frame cost inside the dispatch window, so the raycasts are cached per direction instead of being
    // repeated for every one of the 320 bullets.
    private readonly List<float> redShotgunLaneWalls = new List<float>();
    private readonly Dictionary<int, float> redShotgunLaneWallCache = new Dictionary<int, float>();
    // g203 (#36): the judged lane is the arena envelope, i.e. the fixture's own 40x30 floor plus the
    // one-cell wall ring the native builder puts around it. It depends only on the fire point and the
    // shot direction, so it is cached per direction exactly like the raycast reading beside it.
    private readonly List<float> redShotgunArenaLanes = new List<float>();
    private readonly Dictionary<int, float> redShotgunArenaLaneCache = new Dictionary<int, float>();
    // The client spread judgement, produced once from the measured replica directions so both the check
    // and the evidence read the same numbers.
    private RedShotgunReplicaSpread redShotgunSpread;
    // g170: the two-peer release.  Role A owns the actor and fires; it must not fire before role B
    // has really entered phase 2 and started observing, or B misses the first volley's creation
    // exactly as the case driver did.  The release is the real phase-2-ready barrier taken after
    // phase 2 is entered on each peer; both peers publish and wait on the same stage file.
    // The receipt exchange sub-root.  It is a distinct directory under the shared run root so a
    // red shotgun run and a projectile case run can never read each other's load-complete files;
    // both use the one real ProjectileCaseReceiptExchange implementation.
    private const string RedShotgunReceiptFolder = "red-shotgun-load-complete";
    // g201 (#36): the observing peer's receipt wait is the authority's own bounded schedule
    // (requested window + drain grace) plus this margin, never a bare fixed number that can be
    // shorter than the authority is allowed to take.  Bounded, not a second lifetime.
    private const float RedShotgunReceiptMarginSeconds = 10f;
    // Only volley boundaries are logged for the pressure schedule; a single volley is logged at
    // dispatch anyway, so this keeps the per-wave line bounded without hiding any volley.
    private bool planVolleys { get { return redShotgunPlan != null && redShotgunPlan.Overlaps; } }

    private string RedShotgunExchangeRoot()
    {
        return Path.Combine(root, RedShotgunReceiptFolder);
    }

    // Real runtime discovery: the source is the EnemyDatabase entry that carries the verified red
    // shotgun man identity (name + GUID above), not any prefab that happens to resolve the same
    // script. The variants that share the script are therefore never mistaken for this instance.
    // The entry's real GUID and name are returned and published; neither is guessed.
    private static bool FindRedShotgunSource(out AIActor prefab, out string guid, out string name,
        out BulletScriptSelector selector, out string source, out int candidates, out string failure)
    {
        prefab = null;
        guid = null;
        name = null;
        selector = null;
        source = null;
        candidates = 0;
        failure = null;
        if (!EnemyDatabase.HasInstance)
        {
            failure = "EnemyDatabase is not loaded yet";
            return false;
        }
        List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
        if (entries == null)
        {
            failure = "EnemyDatabase has no entries";
            return false;
        }
        int named = 0;
        int identity = 0;
        string guidMismatch = null;
        for (int i = 0; i < entries.Count; i++)
        {
            EnemyDatabaseEntry entry = entries[i];
            if (entry == null || entry.name == null || entry.name != RedShotgunPrefabName) continue;
            named++;
            if (entry.myGuid != RedShotgunEnemyGuid)
            {
                guidMismatch = entry.name + " guid=" + entry.myGuid;
                continue;
            }
            identity++;
            AIActor candidate;
            try { candidate = entry.GetPrefab<AIActor>(); }
            catch (Exception) { candidate = null; }
            if (candidate == null)
            {
                failure = "the verified red shotgun man entry " + entry.name + " has no AIActor prefab";
                return false;
            }
            BulletScriptSelector found;
            string where;
            int matches;
            if (!FindRedShotgunSelector(candidate, out found, out where, out matches))
            {
                failure = "the verified red shotgun man prefab " + entry.name
                    + " configures no original " + RedShotgunScriptType + " selector";
                return false;
            }
            if (matches != 1)
            {
                failure = "the verified red shotgun man prefab " + entry.name
                    + " configures the original selector " + matches + " times";
                return false;
            }
            prefab = candidate;
            guid = entry.myGuid;
            name = entry.name;
            selector = found;
            source = where;
            // The published count keeps the sibling entry's meaning: how many original selectors the
            // source prefab configures, which the unique-configured-instance rule pins to one.
            candidates = matches;
        }
        if (identity == 0)
        {
            failure = "no EnemyDatabase entry matches the verified red shotgun man identity "
                + RedShotgunPrefabName + "/" + RedShotgunEnemyGuid
                + (named == 0 ? " (no entry is named " + RedShotgunPrefabName + ")"
                    : " (the named entry is " + guidMismatch + ")");
            return false;
        }
        if (identity > 1)
        {
            failure = "ambiguous: " + identity
                + " EnemyDatabase entries match the verified red shotgun man identity";
            return false;
        }
        return true;
    }

    // Walks one actor's configured AttackBehaviors for the original selector. The shipped
    // BulletShotgunMan prefab carries it directly on a top-level ShootGunBehavior; the grouped
    // shape that nests the same kind of behavior one level deep in an AttackBehaviorGroup is
    // walked as before. Only the unique configured instance counts; the resolved script type must
    // be the original class.
    private static bool FindRedShotgunSelector(AIActor actor, out BulletScriptSelector selector,
        out string source, out int matches)
    {
        selector = null;
        source = null;
        matches = 0;
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null)
            return false;
        List<AttackBehaviorBase> list = actor.behaviorSpeculator.AttackBehaviors;
        for (int i = 0; i < list.Count; i++)
        {
            AttackBehaviorBase behavior = list[i];
            // The directly configured shape: the selector sits on the top-level behavior itself.
            BulletScriptSelector direct = ConfiguredSelector(behavior);
            if (direct != null && IsRedShotgunScript(direct))
            {
                matches++;
                selector = direct;
                source = "AttackBehaviors[" + i + "].BulletScript";
            }
            // The grouped shape, unchanged: one level of AttackBehaviorGroup items.
            AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
            if (group == null || group.AttackBehaviors == null) continue;
            for (int j = 0; j < group.AttackBehaviors.Count; j++)
            {
                AttackBehaviorGroup.AttackGroupItem item = group.AttackBehaviors[j];
                BulletScriptSelector nested = ConfiguredSelector(item == null ? null : item.Behavior);
                if (nested == null || !IsRedShotgunScript(nested)) continue;
                matches++;
                selector = nested;
                source = "AttackBehaviors[" + i + "].AttackBehaviors[" + j + "].Behavior.BulletScript";
            }
        }
        return matches > 0;
    }

    // The selector one configured attack behavior carries. The shipped red shotgun man prefab uses
    // ShootGunBehavior (WeaponType = BulletScript); ShootBehavior is the sibling class the grouped
    // shape uses. Both declare the same BulletScript field; no other type is consulted and no
    // selector is synthesized here.
    private static BulletScriptSelector ConfiguredSelector(AttackBehaviorBase behavior)
    {
        ShootBehavior shoot = behavior as ShootBehavior;
        if (shoot != null) return shoot.BulletScript;
        ShootGunBehavior shootGun = behavior as ShootGunBehavior;
        return shootGun == null ? null : shootGun.BulletScript;
    }

    private static bool IsRedShotgunScript(BulletScriptSelector selector)
    {
        if (selector == null || selector.IsNull) return false;
        Script resolved = selector.CreateInstance() as Script;
        Type type = resolved == null ? null : resolved.GetType();
        return type != null && type.Name == RedShotgunScriptType;
    }

    // The original class fires the engine default bullet: `Top` calls
    // `Fire(new Direction(i * 6, Aim), new Speed(5f))` without a bullet type, and `Bullet.Fire`
    // then creates `new Bullet()` itself (measured in Assembly-CSharp.dll, `Brave.BulletScript.Bullet`).
    // That class is namespace-level, so a fired bullet's own type is exactly `Brave.BulletScript.Bullet`
    // rather than a nested class declared inside the script. The dry run and the native collection
    // check share this one judgment; a different bullet type is still refused.
    private static bool IsOriginalRedShotgunBullet(Bullet bullet)
    {
        return bullet != null && bullet.GetType() == typeof(Bullet);
    }

    // Non-spawning sandbox manager: the original script runs unchanged but nothing is created in
    // the world. Measures the five relative directions and the speed from the original class.
    private sealed class RedShotgunDryManager : IBulletManager
    {
        public readonly List<Bullet> Spawned = new List<Bullet>();
        public float TimeScale { get; set; }
        public Vector2 PlayerPosition() { return Vector2.zero; }
        public Vector2 PlayerVelocity() { return Vector2.zero; }
        public void BulletSpawnedHandler(Bullet bullet) { bullet.Initialize(); Spawned.Add(bullet); }
        public void RemoveBullet(Bullet bullet) { }
        public void DestroyBullet(Bullet deadBullet, bool suppressInAirEffects) { }
        public Vector2 TransformOffset(Vector2 parentPos, string transform) { return parentPos; }
        public float GetTransformRotation(string transform) { return 0f; }
        public Animation GetUnityAnimation() { return null; }
    }

    // Runs the configured original script instance once in this build and records the five
    // relative directions and speeds. A count other than five, a wrong nested type, or a speed
    // other than the original 5 is a loud failure rather than a silent adaptation.
    private bool DryRunRedShotgun(BulletScriptSelector selector, out string failure)
    {
        failure = null;
        Script script = selector.CreateInstance() as Script;
        if (script == null) { failure = "selector did not create the original script class"; return false; }
        RedShotgunDryManager manager = new RedShotgunDryManager();
        manager.TimeScale = 1f;
        script.BulletManager = manager;
        script.Position = Vector2.zero;
        script.Direction = 0f;
        script.Initialize();
        if (manager.Spawned.Count != RedShotgunVolley)
        {
            failure = "original script fired " + manager.Spawned.Count + " bullets, expected " + RedShotgunVolley;
            return false;
        }
        float[] directions = new float[manager.Spawned.Count];
        float[] speeds = new float[manager.Spawned.Count];
        for (int i = 0; i < manager.Spawned.Count; i++)
        {
            Bullet bullet = manager.Spawned[i];
            if (!IsOriginalRedShotgunBullet(bullet))
            { failure = "script bullet is not the original default " + typeof(Bullet).FullName; return false; }
            directions[i] = bullet.Direction;
            speeds[i] = bullet.Speed;
            if (Mathf.Abs(speeds[i] - RedShotgunSpeed) > 0.0001f)
            { failure = "original speed " + speeds[i].ToString("F5", CultureInfo.InvariantCulture) + " != " + RedShotgunSpeed; return false; }
        }
        // The relative spread is the difference against the middle bullet: the original aims the
        // whole volley and offsets each shot by i*6 degrees.
        float middle = directions[RedShotgunVolley / 2];
        for (int i = 0; i < directions.Length; i++)
        {
            float expected = (i - RedShotgunVolley / 2) * RedShotgunAngleStep;
            float actual = Mathf.DeltaAngle(middle, directions[i]);
            if (Mathf.Abs(Mathf.DeltaAngle(actual, expected)) > 0.001f)
            { failure = "original bullet " + i + " relative angle " + actual.ToString("F5", CultureInfo.InvariantCulture)
                + " != " + expected.ToString("F5", CultureInfo.InvariantCulture); return false; }
        }
        redShotgunDryDirections = directions;
        redShotgunDrySpeeds = speeds;
        return true;
    }

    private IEnumerator RedShotgunInstanceChecks()
    {
        PlayerController player = null;
        float oldMaximum = 0f, oldHealth = 0f;
        bool healthAdjusted = false;
        try
        {
            int issue = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            projectileInstanceIssue = issue;
            redShotgunWaveMode = ProjectileCaseWavePlan.ParseMode(Arg("-etgm-projectile-wave-mode"));
            redShotgunMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            instanceDryMaximumSpeed = RedShotgunSpeed;
            instanceDrySpeeds = new float[RedShotgunMaximumDryTicks];
            for (int i = 0; i < instanceDrySpeeds.Length; i++) instanceDrySpeeds[i] = RedShotgunSpeed;
            player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            InstanceFatal(player != null && player.healthHaver != null && player.CurrentRoom != null
                && player.CurrentRoom.area != null, "NOT_OBSERVED", "red shotgun instance has a native current room");
            RoomHandler room = player.CurrentRoom;
            instanceRoomName = room.GetRoomName();
            if (ProjectileInstanceArena.Enabled)
            {
                instanceArenaRequested = true;
                string arenaProblem;
                instanceArenaIdentityOk = ProjectileInstanceArena.Validate(room, out arenaProblem,
                    out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
                instanceArenaProblem = arenaProblem;
                instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
                ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells, out instanceArenaTotalCells);
                instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
                instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
                Log("PROJECTILE-INSTANCE-ARENA room=" + instanceRoomName + " " + instanceArenaIdentity
                    + " roomIndex=" + instanceArenaRoomIndex.ToString(CultureInfo.InvariantCulture)
                    + " prototypeIndex=" + instanceArenaPrototypeIndex.ToString(CultureInfo.InvariantCulture)
                    + " entrance=" + (instanceArenaEntrance ? 1 : 0)
                    + " openCells=" + instanceArenaOpenCells.ToString(CultureInfo.InvariantCulture)
                    + "/" + instanceArenaTotalCells.ToString(CultureInfo.InvariantCulture)
                    + " layout=" + instanceArenaLayoutHash
                    + " identity=" + (instanceArenaIdentityOk ? 1 : 0)
                    + (instanceArenaIdentityOk ? "" : " problem=" + instanceArenaProblem));
                InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                    "red shotgun instance runs in the generated fixture arena: " + (instanceArenaProblem ?? "identity verified"));
                InstanceFatal(instanceArenaEntrance, "FAIL_ARENA",
                    "red shotgun instance arena is the generated entrance room room=" + instanceRoomName);
            }
            InstanceFatal(!player.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "red shotgun instance keeps normal damage authority");
            Vector2 center = room.area.UnitCenter;
            instanceAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            instancePerpendicular = new Vector2(-instanceAxis.y, instanceAxis.x);
            instanceFirePoint = center;
            oldMaximum = player.healthHaver.GetMaxHealth();
            oldHealth = player.healthHaver.GetCurrentHealth();
            AIActor prefab = null;
            string guid = null, prefabName = null, selectorSource = null, failure = null;
            BulletScriptSelector selector = null;
            int candidates = 0;
            bool found = false, dry = false;
            try
            {
                found = FindRedShotgunSource(out prefab, out guid, out prefabName, out selector,
                    out selectorSource, out candidates, out failure);
                instanceSelectorName = found ? selector.scriptTypeName : null;
                instanceSelectorSource = selectorSource;
                instanceAttackBehaviors = candidates;
                if (found) dry = DryRunRedShotgun(selector, out failure);
            }
            catch (Exception setupError)
            {
                failure = setupError.ToString();
            }
            instanceEnemyGuid = guid;
            instanceBankName = prefabName;
            if (found && dry) redShotgunSelector = selector;
            InstanceFatal(found && dry, "NOT_OBSERVED", "original " + RedShotgunScriptType
                + " selector/dry run unavailable: " + (failure ?? "missing or ambiguous selector"));
            // g202 (#36): the client spread judgement is proved able to go red on every run, with the same
            // class the client check uses, before either peer observes anything.
            InstanceFatal(RedShotgunProveSpreadJudgeRejectsReaim(), "NOT_OBSERVED",
                "the client spread judgement rejects a re-aimed replica set (negative control)");
            // g203 (#36): the arena lane judgement is proved able to go red on every run, with the same
            // function the per-bullet check uses, before either peer observes anything.
            InstanceFatal(RedShotgunProveLaneJudgeRejectsEscape(), "NOT_OBSERVED",
                "the arena lane judgement rejects an escaping bullet and a missing lane (negative control)");
            // Straight flight: the volley needs a lane long enough to observe the spread separate
            // (the five shots fan at 6-degree steps) and to reach a real end. The bound is the
            // measured minimum reach plus a margin, NOT speed*seconds: a straight bullet that hits
            // the room wall is a real collision end the entry records, and demanding the whole
            // wall-clock flight as clearance would wrongly reject the frozen arena. The arena
            // clearance check is the real geometry proof; no random retry and no obstacle movement.
            instanceRequiredClearance = RedShotgunMinimumReach + RedShotgunSafetyMargin;
            instanceArenaValidated = SelectInstanceLane(room);
            instancePerpendicular = new Vector2(-instanceAxis.y, instanceAxis.x);
            float perpendicularClearance = instanceObserverClearance;
            float playerOffset = Mathf.Clamp(perpendicularClearance * 0.5f, 1.5f, 5f);
            Vector2 observer = instanceFirePoint + instancePerpendicular * (role == "A" ? playerOffset : -playerOffset);
            Log("PROJECTILE-INSTANCE red-shotgun arena room=" + instanceRoomName
                + " dimensions=" + room.area.dimensions.x + "x" + room.area.dimensions.y
                + " origin=" + Vec(instanceFirePoint) + " candidate=" + instanceLaneCandidate
                + " candidates=" + instanceLaneCandidates + " scans=" + instanceLaneScans
                + " axis=" + Vec(instanceAxis)
                + " positive=" + instancePositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + instanceNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + instanceRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " selector=" + instanceSelectorName + " source=" + instanceSelectorSource
                + " prefab=" + instanceBankName + " guid=" + instanceEnemyGuid
                + " behaviors=" + instanceAttackBehaviors
                + " observerOffset=" + playerOffset.ToString("F3", CultureInfo.InvariantCulture));
            InstanceFatal(instanceArenaValidated && perpendicularClearance >= 2f, "FAIL_ARENA",
                "red shotgun fixed lane search has sufficient flight and observer clearance");
            healthAdjusted = true;
            RequestFixtureHealth();
            player.WarpToPoint(observer, false, true);
            if (role == "A")
            {
                try
                {
                    instanceActor = AIActor.Spawn(prefab, instanceFirePoint - instanceAxis * 1.5f, room, false,
                        AIActor.AwakenAnimationType.Default, false);
                }
                catch (Exception spawnError)
                {
                    instanceStatus = "NOT_OBSERVED";
                    Log("PROJECTILE-INSTANCE spawn-error " + spawnError);
                }
                InstanceFatal(instanceActor != null, "NOT_OBSERVED", "red shotgun native bank actor spawned");
                InstanceFatal(instanceActor != null && instanceActor.bulletBank != null, "NOT_OBSERVED",
                    "red shotgun native default bullet bank");
                if (instanceActor.behaviorSpeculator != null) instanceActor.behaviorSpeculator.enabled = false;
                if (instanceActor.aiShooter != null) instanceActor.aiShooter.enabled = false;
                instanceActor.State = AIActor.ActorState.Normal;
                instanceActor.IsGone = false;
                instanceActorName = instanceActor.name;
                instanceBankName = instanceActor.bulletBank.name;
                BindRedShotgunBank(instanceActor.bulletBank);
                Log("PROJECTILE-INSTANCE source prefab=" + instanceActorName + " bank=" + instanceBankName
                    + " guid=" + instanceActor.EnemyGuid
                    + " disabled=behaviorSpeculator,aiShooter");
            }
            if (role == "A")
            {
                WriteProjectileInstanceEvidence(null);
                yield return Wait("red shotgun source registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == instanceActor)
                        { instanceActorNetworkId = Convert.ToInt32(entry.Key); return true; }
                    return false;
                }, 10f);
            }
            WriteProjectileInstanceEvidence("PENDING_OBSERVATION");
            yield return Barrier("projectile-instance-ready");
            yield return Barrier("projectile-instance-lane-" + instanceLaneCandidate.ToString(CultureInfo.InvariantCulture));
            instanceChecks.Clear();
            instanceEventRows.Clear();
            instanceFrameRows.Clear();
            instanceRows = 0;
            instanceDrops = 0;
            instancePhase = 1;
            instanceStarted = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(2f);
            yield return Barrier("projectile-instance-idle");
            instancePositiveClearance = InstanceClearance(room, instanceFirePoint, instanceAxis);
            instanceNegativeClearance = InstanceClearance(room, instanceFirePoint, -instanceAxis);
            instanceArenaValidated = instancePositiveClearance >= instanceRequiredClearance
                && instanceNegativeClearance >= instanceRequiredClearance;
            InstanceFatal(instanceArenaValidated, "FAIL_ARENA", "red shotgun final arena clearance positive="
                + instancePositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " negative="
                + instanceNegativeClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + instanceRequiredClearance.ToString("F3", CultureInfo.InvariantCulture) + " room=" + instanceRoomName);
            instancePhase = 2;
            instanceStarted = Time.realtimeSinceStartup;
            instanceObservationStartedTick = Stopwatch.GetTimestamp();
            // The observation series the frame helper keeps is opened through the one shared phase
            // entry point the case driver also uses, so a slow phase transition is recorded once.
            BeginProjectileCasePhase(2);
            RedShotgunWavePlan plan = RedShotgunWavePlan.Create(redShotgunWaveMode, seconds);
            redShotgunPlan = plan;
            // g170: both peers take part in the phase-2 release.  Role A fires only after role B has
            // really entered phase 2 and started observing, so the first volley's creation is never
            // missed; role B waits for role A's real completion receipt below instead of counting
            // its own volleys (which it never fires) or treating the schedule as locally finished.
            if (!Directory.Exists(RedShotgunExchangeRoot())) Directory.CreateDirectory(RedShotgunExchangeRoot());
            Log("PROJECTILE-INSTANCE red-shotgun begin id=" + projectileInstanceId + " issue=" + issue
                + " seconds=" + seconds + " wave-mode=" + plan.mode + " waves=" + plan.waves
                + " spacing-ticks=" + plan.spacingTicks + " lifetime-ticks=" + plan.lifetimeTicks
                + " volley=" + RedShotgunVolley + " speed=" + RedShotgunSpeed
                + " angles=-12,-6,0,6,12 normal-damage=true");
            yield return Barrier(ProjectileCaseHandshake.StagePhase2Ready);
            yield return RunRedShotgunVolleys(plan, seconds);
            yield return ExchangeRedShotgunCompletion(plan);
            instancePhase = 3;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            RedShotgunCollectChecks();
            WriteRedShotgunFrameTiming();
            WriteProjectileInstanceEvidence(instanceFailures == 0 ? "OBSERVED_PENDING_CHECKS" : instanceStatus);
            yield return Barrier("projectile-instance-evidence");
            instanceStatus = instanceFailures == 0 ? "OBSERVED_REVIEW_REQUIRED" : instanceStatus;
            WriteProjectileInstanceEvidence(instanceStatus);
            Check(instanceFailures == 0, "red shotgun native observation checks "
                + (instanceFirstFailure == null ? string.Empty : instanceFirstFailure));
            instancePhase = 0;
            yield return Barrier("projectile-instance-complete");
        }
        finally
        {
            BeginProjectileCasePhase(0);
            instancePhase = 0;
            if (redShotgunClock != null) { redShotgunClock.Stop(); redShotgunClock = null; }
            if (instanceStatus == null) instanceStatus = instanceObservationStartedTick == 0
                ? "NOT_OBSERVED" : "FAIL_OR_INTERRUPTED";
            try
            {
                if (instanceActor != null && instanceActor.bulletBank != null)
                    UnbindRedShotgunBank(instanceActor.bulletBank);
                instanceCaptureArmed = false;
                foreach (GameObject sourceObject in redShotgunSourceObjects)
                    if (sourceObject != null) UnityEngine.Object.Destroy(sourceObject);
                redShotgunSourceObjects.Clear();
                redShotgunSources.Clear();
                instanceSourceObject = null;
                instanceSource = null;
                if (instanceActor != null) UnityEngine.Object.Destroy(instanceActor.gameObject);
                instanceActor = null;
                instanceClearanceTargets = null;
                if (healthAdjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
                {
                    player.healthHaver.SetHealthMaximum(oldMaximum);
                    player.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, player.healthHaver.GetCurrentHealth()));
                }
            }
            finally
            {
                WriteProjectileInstanceEvidence(instanceStatus);
            }
        }
    }

    // One real volley through the same native bank entry the product observes: a real
    // BulletScriptSource whose BulletScript is the original selector, created exactly like the
    // Bashellisk entry. The five bullets, their aim-relative angles and the bank are the originals.
    private void BindRedShotgunBank(AIBulletBank bank)
    {
        bank.OnBulletSpawned += OnRedShotgunBulletSpawned;
    }

    private void UnbindRedShotgunBank(AIBulletBank bank)
    {
        bank.OnBulletSpawned -= OnRedShotgunBulletSpawned;
    }

    private void FireRedShotgunVolley(BulletScriptSelector selector, int wave)
    {
        instanceSourceObject = new GameObject("etgm-red-shotgun-source");
        instanceSourceObject.transform.position = new Vector3(instanceFirePoint.x, instanceFirePoint.y, 0f);
        instanceSourceObject.transform.rotation = Quaternion.Euler(0f, 0f,
            Mathf.Atan2(instanceAxis.y, instanceAxis.x) * Mathf.Rad2Deg + 90f);
        instanceSource = instanceSourceObject.AddComponent<BulletScriptSource>();
        instanceSource.BulletManager = instanceActor.bulletBank;
        instanceSource.BulletScript = selector;
        // Real overlap at dispatch: this volley only overlaps the previous one if a bullet of a
        // previously fired volley is still alive in this peer's own census right now.
        if (InstanceRedShotgunLiveCount() > 0) redShotgunOverlapTransitions++;
        RedShotgunVolleyRecord record = new RedShotgunVolleyRecord { wave = wave, first = -1,
            qpc = Stopwatch.GetTimestamp(), frame = Time.frameCount,
            seconds = Time.realtimeSinceStartup - instanceStarted };
        redShotgunVolleys.Add(record);
        redShotgunSources.Add(instanceSourceObject.transform, record);
        redShotgunSourceObjects.Add(instanceSourceObject);
        // Initialize may execute Top immediately or on the next native Update. Bind the source
        // before either path; the bank callback below stays installed for the whole load window.
        instanceSource.Initialize();
        instanceRootEndedImmediately = instanceSource.IsEnded;
        InstanceRefreshWorldIds();
        if (planVolleys) Log("PROJECTILE-INSTANCE red-shotgun volley=" + wave + " native-created=" + record.count
            + " frame=" + Time.frameCount);
    }

    private void OnRedShotgunBulletSpawned(Bullet bullet, Projectile projectile)
    {
        RedShotgunVolleyRecord record;
        if (bullet == null || projectile == null || bullet.RootTransform == null
            || !redShotgunSources.TryGetValue(bullet.RootTransform, out record)) return;
        // #36 diagnosis: the fixture's own real generation point. The engine has just created a
        // projectile for a root transform that is one of THIS fixture's own source objects, so this
        // is the fixture's self-spawn census -- read from the native creation callback, never
        // inferred from the network side or from what the observation gate happened to capture.
        // It is taken before the observation/capture gate and before the phase filter, so a run
        // where the fixture really fired nothing (0) and a run where it fired into a broken capture
        // (>0 with total=0) are distinguishable. It is published as a diagnostic only: no Check
        // reads it, so it is neither a pass condition nor a fail condition.
        instanceSelfSpawned++;
        if (instancePhase != 2) return;
        int index = instanceBullets.Count;
        instanceCaptureArmed = true;
        try { OnInstanceBulletSpawned(bullet, projectile); }
        finally { instanceCaptureArmed = false; }
        if (instanceBullets.Count != index + 1) return;
        if (record.first < 0) record.first = index;
        record.count++;
        RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
        instanceClearances[index] = InstanceClearance(room, instanceFirePoint, instanceFlights[index]);
        // g202 (#36): the lane the bullet really flies, measured with the fixture's own native raycast.
        // `InstanceClearance` answers a different question: it stops `InstanceWallInset` (1 unit) inside
        // the room rectangle, because that is where the observer and the lane search are placed. For a
        // flight that is not parallel to a wall, that inset shortens the lane by (wall line - inset) /
        // sin(angle), so the model value can never be the length of the lane the bullet used. Measured on
        // this arena (40x30, centre 31,46): the four outer shots all end on the same wall line y=61.8125
        // (HitTile) while the model clearance ends on the inset line y=60.0, i.e. 1.86/1.90/2.10/2.26
        // units short. The raycast below is the same call InstanceObstacleBlocked already makes
        // (projectile source layer, actors and this run's own projectiles excluded), cast across the
        // bullet's own width to the first real collider, and it reports 0 when it finds none so the check
        // fails loudly instead of passing vacuously.
        while (redShotgunLaneWalls.Count <= index) redShotgunLaneWalls.Add(0f);
        redShotgunLaneWalls[index] = RedShotgunCachedLaneWall(room, instanceFirePoint, instanceFlights[index]);
        // g203 (#36): the judged lane is the arena envelope; the raycast above stays published as
        // the rayLane diagnostic so the old and the new reading can be compared per bullet.
        while (redShotgunArenaLanes.Count <= index) redShotgunArenaLanes.Add(0f);
        redShotgunArenaLanes[index] = RedShotgunCachedArenaLane(room, instanceFirePoint, instanceFlights[index]);
        if (planVolleys && record.count == RedShotgunVolley)
            Log("PROJECTILE-INSTANCE red-shotgun captured-volley=" + record.wave + " native-created=" + record.count);
    }

    private float RedShotgunCachedLaneWall(RoomHandler room, Vector2 origin, Vector2 direction)
    {
        int key = Mathf.RoundToInt(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg * 100f);
        float cached;
        if (redShotgunLaneWallCache.TryGetValue(key, out cached)) return cached;
        float lane = RedShotgunLaneWallDistance(room, origin, direction);
        redShotgunLaneWallCache[key] = lane;
        return lane;
    }

    private static float RedShotgunLaneWallDistance(RoomHandler room, Vector2 origin, Vector2 direction)
    {
        if (room == null || PhysicsEngine.Instance == null || direction.sqrMagnitude < 0.000001f) return 0f;
        Vector2 lane = direction.normalized;
        Vector2 across = new Vector2(-lane.y, lane.x);
        float limit = InstanceMaximumScanDistance;
        bool hitAny = false;
        for (float offset = -InstanceBulletRadius; offset <= InstanceBulletRadius;
            offset += PhysicsEngine.Instance.PixelUnitWidth)
        {
            RaycastResult hit = null;
            try
            {
                if (PhysicsEngine.Instance.Raycast(origin + across * offset, lane, InstanceMaximumScanDistance,
                    out hit, true, true, int.MaxValue, CollisionLayer.Projectile, false,
                    InstanceExcludeDynamicBody, null))
                {
                    hitAny = true;
                    limit = Mathf.Min(limit, hit.Distance);
                }
            }
            finally
            {
                if (hit != null) RaycastResult.Pool.Free(ref hit);
            }
        }
        return hitAny ? Mathf.Clamp(limit, 0f, InstanceMaximumScanDistance) : 0f;
    }

    // g203 (#36): arena-envelope lane. The fixture builds an all-floor prototype and the native builder
    // wraps it in a one-cell wall ring, so a projectile centre can reach the room rectangle expanded by
    // one cell on every side. That is the container the run really built; it does not depend on which
    // collider the projectile layer reports. It reuses the same four-plane form as the shared model
    // clearance (etg-test-lab/offline/Gameplay/RealPlayProjectileInstance.cs:374-386), with the inset replaced by the expansion.
    private static float RedShotgunArenaLane(RoomHandler room, Vector2 origin, Vector2 direction)
    {
        if (room == null || direction.sqrMagnitude < 0.000001f) return 0f;
        Vector2 lane = direction.normalized;
        Vector2 minimum = room.area.UnitBottomLeft - new Vector2(1f, 1f);
        Vector2 maximum = room.area.UnitTopRight + new Vector2(1f, 1f);
        float distance = float.MaxValue;
        if (lane.x > 0.0001f) distance = Mathf.Min(distance, (maximum.x - origin.x) / lane.x);
        if (lane.x < -0.0001f) distance = Mathf.Min(distance, (minimum.x - origin.x) / lane.x);
        if (lane.y > 0.0001f) distance = Mathf.Min(distance, (maximum.y - origin.y) / lane.y);
        if (lane.y < -0.0001f) distance = Mathf.Min(distance, (minimum.y - origin.y) / lane.y);
        return Mathf.Clamp(distance, 0f, InstanceMaximumScanDistance);
    }

    private float RedShotgunCachedArenaLane(RoomHandler room, Vector2 origin, Vector2 direction)
    {
        int key = Mathf.RoundToInt(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg * 100f);
        float cached;
        if (redShotgunArenaLaneCache.TryGetValue(key, out cached)) return cached;
        float lane = RedShotgunArenaLane(room, origin, direction);
        redShotgunArenaLaneCache[key] = lane;
        return lane;
    }

    // g202 (#36): the spread judgement must be able to go red, and it is proved so on every run with the
    // same class the client check uses. Three synthetic replica sets are judged:
    //   green                 : three volleys that really carry -12/-6/0/+6/+12 around their own centre,
    //   re-aimed at one point : one volley whose five replicas all point at the same spot (the spacing a
    //                           client-side re-aim collapses to),
    //   re-aimed in flight    : the green set with one replica whose shown direction changes while it flies.
    // The first must pass and the other two must fail. A judge that accepts a re-aimed set fails the run
    // here instead of reporting a green check that could never have turned red.
    private bool RedShotgunProveSpreadJudgeRejectsReaim()
    {
        List<uint> ids = new List<uint>();
        Dictionary<uint, float> directions = new Dictionary<uint, float>();
        Dictionary<uint, float> drift = new Dictionary<uint, float>();
        float[] centres = new float[] { 115.31f, 116.30f, 114.17f };
        for (int v = 0; v < centres.Length; v++)
        {
            for (int i = 0; i < RedShotgunVolley; i++)
            {
                uint id = (uint)(v * RedShotgunVolley + i + 1);
                ids.Add(id);
                directions[id] = centres[v] + (i - RedShotgunVolley / 2) * RedShotgunAngleStep;
                drift[id] = 0f;
            }
        }
        bool control = RedShotgunReplicaSpread.Judge(ids, directions, drift, RedShotgunVolley).passed;
        Dictionary<uint, float> reaimed = new Dictionary<uint, float>(directions);
        for (int i = 0; i < RedShotgunVolley; i++)
            reaimed[(uint)(RedShotgunVolley + i + 1)] = centres[1];
        bool reaimedAtPoint = RedShotgunReplicaSpread.Judge(ids, reaimed, drift, RedShotgunVolley).passed;
        Dictionary<uint, float> turned = new Dictionary<uint, float>(drift);
        turned[3u] = RedShotgunReplicaSpread.AngleTolerance + 2f;
        bool reaimedInFlight = RedShotgunReplicaSpread.Judge(ids, directions, turned, RedShotgunVolley).passed;
        Log("PROJECTILE-INSTANCE red-shotgun spread-judge-control green=" + control
            + " reaimed-at-one-point=" + reaimedAtPoint + " reaimed-in-flight=" + reaimedInFlight);
        return control && !reaimedAtPoint && !reaimedInFlight;
    }

    // g203 (#36): the arena lane judgement, kept as one pure function so the run can prove it rejects an
    // escaping bullet and a missing measurement with the same code the per-bullet check uses.
    private static bool RedShotgunLaneKept(float excursion, float lane, float tickBound)
    {
        // A lane that could not be measured never passes: a missing bound is not a green bound.
        if (lane <= 0f) return false;
        // The observer samples once per frame while the native tick can advance inside that frame, so a
        // real bullet can progress by at most one tick of its own dry speed past the sampled envelope.
        return excursion <= lane + tickBound;
    }

    private bool RedShotgunProveLaneJudgeRejectsEscape()
    {
        float tickBound = instanceDryMaximumSpeed / 60f;
        float lane = 10f;
        bool inside = RedShotgunLaneKept(lane, lane, tickBound);
        bool escape = RedShotgunLaneKept(lane + tickBound + 1f, lane, tickBound);
        bool missing = RedShotgunLaneKept(0f, 0f, tickBound);
        Log("PROJECTILE-INSTANCE red-shotgun lane-judge-control inside=" + inside + " escape=" + escape
            + " missing-lane=" + missing + " tickBound="
            + tickBound.ToString("F5", CultureInfo.InvariantCulture));
        return inside && !escape && !missing;
    }

    private bool RedShotgunRootsEnded()
    {
        foreach (GameObject sourceObject in redShotgunSourceObjects)
        {
            if (sourceObject == null) continue;
            BulletScriptSource source = sourceObject.GetComponent<BulletScriptSource>();
            if (source != null && !source.IsEnded) return false;
        }
        return true;
    }

    // The dispatch loop. `legacy` (the default) fires one volley and observes it; `script-overlap`
    // fires many volleys on a native BulletScript tick clock. Only role A owns the actor, the bank
    // and the schedule, so only role A creates the clock and fires; role B has no actor (the enemy
    // exists only on the host) and therefore no bank, and must never read `instanceActor.bulletBank`
    // or wait on a volley count it never grows. B stays in phase 2 observing the replicas and leaves
    // only when it has really read role A's completion receipt (see ExchangeRedShotgunCompletion),
    // so both peers end on their own bounded terms.
    private IEnumerator RunRedShotgunVolleys(RedShotgunWavePlan plan, int seconds)
    {
        float started = Time.realtimeSinceStartup;
        redShotgunVolleys = new List<RedShotgunVolleyRecord>();
        redShotgunLoadFirstFrame = Time.frameCount;
        redShotgunLoadLastFrame = Time.frameCount;
        if (role != "A")
        {
            // Role B: no actor, no clock, no dispatch.  The loop below is skipped; B waits for the
            // authority's real receipt instead.
            redShotgunClock = null;
            redShotgunClockType = null;
            redShotgunLoadSeconds = Time.realtimeSinceStartup - started;
            Log("PROJECTILE-INSTANCE red-shotgun schedule-observer role=" + role + " mode=" + plan.mode
                + " volleys=0 actor=null");
            yield break;
        }
        if (plan.Overlaps)
        {
            redShotgunClock = RedShotgunScriptClock.Create(instanceActor.bulletBank, instanceFirePoint);
            if (!redShotgunClock.Ready)
                throw new InvalidOperationException("Native script clock unavailable: " + redShotgunClock.Error);
            redShotgunClockType = redShotgunClock.ScriptTypeName;
            Log("PROJECTILE-INSTANCE red-shotgun schedule-clock script=" + redShotgunClockType);
        }
        int lastTick = plan.Overlaps ? plan.FinalLifecycleTick : -1;
        // The drain bound stays "the requested observation window plus the drain grace": the plan's
        // 64 volleys are all out by ~FinalLifecycleTick ticks (6.4 s at 60 fps) and their 180-tick
        // lifetime ends well inside the window, so what used to consume this whole bound was the
        // unbounded dispatch (606 volleys kept a rolling 175-bullet flight alive past the deadline),
        // not the grace itself. Nothing here is lengthened; the failure still fires at the same time.
        float drainDeadline = started + seconds + DrainGraceSeconds;
        while (true)
        {
            float elapsed = Time.realtimeSinceStartup - started;
            int tick = plan.Overlaps ? redShotgunClock.Ticks : -1;
            redShotgunLoadLastFrame = Time.frameCount;
            // "All planned volleys are out" and "the whole requested window was observed" are two
            // separate facts: the plan caps dispatch, the window keeps the frame series long enough.
            bool allPlannedVolleysFired = redShotgunVolleys.Count >= plan.RequestedVolleys;
            bool sawAllWaves = allPlannedVolleysFired && elapsed >= plan.minimumSeconds;
            bool lifetimeDone = !plan.Overlaps || tick >= lastTick;
            bool drainDone = InstanceAllRedShotgunDrained();
            // >= (not ==): a capture that overshoots the plan must not wedge this loop forever
            // waiting for a count it already passed. The exact equality is still enforced by the
            // per-bullet checks (see RedShotgunCollectChecks), so nothing is relaxed here.
            bool emitted = instanceBullets.Count >= plan.RequestedTotal && RedShotgunRootsEnded();
            bool scheduleDone = sawAllWaves && lifetimeDone && emitted && drainDone;
            redShotgunPeakAlive = Mathf.Max(redShotgunPeakAlive, InstanceRedShotgunLiveCount());
            if (!scheduleDone && Time.realtimeSinceStartup >= drainDeadline)
            {
                redShotgunScheduleInterrupted = true;
                redShotgunLoadFailure = "native emission/end/drain incomplete after observation plus " + DrainGraceSeconds
                    + "s; volleys=" + redShotgunVolleys.Count + "/" + plan.RequestedVolleys
                    + " captured=" + instanceBullets.Count + "/" + plan.RequestedTotal
                    + " still alive=" + InstanceRedShotgunLiveCount();
                Log("PROJECTILE-INSTANCE red-shotgun drain-timeout alive=" + InstanceRedShotgunLiveCount() + " tick=" + tick);
                break;
            }
            if (scheduleDone) break;
            if (role == "A" && !allPlannedVolleysFired)
            {
                bool due = plan.Overlaps ? plan.WaveDue(redShotgunVolleys.Count, tick) : redShotgunVolleys.Count == 0;
                if (due) FireRedShotgunVolley(redShotgunSelector, redShotgunVolleys.Count);
            }
            yield return null;
        }
        redShotgunScriptTicksAtEnd = plan.Overlaps ? redShotgunClock.Ticks : 0;
        redShotgunFinalTick = plan.Overlaps ? lastTick : 0;
        redShotgunTicksCoverLifetime = !plan.Overlaps || redShotgunScriptTicksAtEnd >= lastTick;
        redShotgunLoadDrained = InstanceAllRedShotgunDrained();
        redShotgunLoadSeconds = Time.realtimeSinceStartup - started;
        if (role == "A") InstanceRefreshWorldIds();
        Log("PROJECTILE-INSTANCE red-shotgun schedule-end mode=" + plan.mode
            + " volleys=" + redShotgunVolleys.Count + "/" + plan.RequestedVolleys
            + " bullets=" + instanceBullets.Count + "/" + plan.RequestedTotal + " observed-seconds="
            + redShotgunLoadSeconds.ToString("F3", CultureInfo.InvariantCulture)
            + " script-ticks=" + (plan.Overlaps ? redShotgunScriptTicksAtEnd.ToString(CultureInfo.InvariantCulture) : "na")
            + " final-tick=" + (plan.Overlaps ? redShotgunFinalTick.ToString(CultureInfo.InvariantCulture) : "na")
            + " ticks-cover-lifetime=" + redShotgunTicksCoverLifetime
            + " drained=" + redShotgunLoadDrained + " live=" + RedShotgunLiveBulletCount()
            + " instanceSelfSpawned=" + instanceSelfSpawned
            + " total=" + instanceBullets.Count);
    }

    // g170: the real two-peer completion.  Role A publishes the completion it really produced (its
    // volley count, whether the last volley's lifetime elapsed and whether the world drained) into
    // the shared run root; role B has no volleys of its own, so it waits -- bounded -- for role A's
    // real file, reads it back through the same exchange entry, confirms its own replica world
    // drained, and writes its own observer receipt.  Both peers then read every peer's real file
    // before the completion check, so neither side's local idea of "the schedule is over" can
    // complete the run.  Nothing is written into another peer's in-process state directly.
    private IEnumerator ExchangeRedShotgunCompletion(RedShotgunWavePlan plan)
    {
        string exchangeRoot = RedShotgunExchangeRoot();
        if (role == "A")
        {
            ProjectileCaseLoadComplete.Receipt receipt = new ProjectileCaseLoadComplete.Receipt {
                role = role,
                waves = redShotgunVolleys == null ? 0 : redShotgunVolleys.Count,
                expectedWaves = plan.waves,
                dispatched = redShotgunVolleys == null ? 0 : redShotgunVolleys.Count * RedShotgunVolley,
                peakAlive = redShotgunPeakAlive,
                staticAlive = RedShotgunLiveBulletCount(),
                wavesDispatched = redShotgunVolleys != null && redShotgunVolleys.Count >= plan.RequestedVolleys,
                lifetimeElapsed = redShotgunTicksCoverLifetime,
                drained = redShotgunLoadDrained,
                qpc = Stopwatch.GetTimestamp()
            };
            ProjectileCaseReceiptExchange.Write(exchangeRoot, receipt, true);
            Log("PROJECTILE-INSTANCE red-shotgun load-complete-sent volleys=" + receipt.waves
                + "/" + receipt.expectedWaves + " lifetime=" + receipt.lifetimeElapsed
                + " drained=" + receipt.drained + " qpc=" + receipt.qpc);
        }
        else
        {
            ProjectileCaseLoadComplete.Receipt authority;
            string readFailure;
            // g201 (#36): the observer's bound has to OUTLAST the authority's own bounded schedule,
            // otherwise a healthy run is reported as a timeout. The authority may legally take its
            // whole requested window plus the drain grace (measured: 45 s + 20 s = 65 s) and this
            // peer starts waiting at the phase-2 release, i.e. BEFORE the authority even fires, so a
            // fixed 60 s here could never cover it. Derived from the same two numbers now.
            float readBoundSeconds = plan.minimumSeconds + DrainGraceSeconds + RedShotgunReceiptMarginSeconds;
            float readDeadline = Time.realtimeSinceStartup + readBoundSeconds;
            while (!ProjectileCaseReceiptExchange.TryRead(exchangeRoot, "A", out authority, out readFailure))
            {
                redShotgunLoadLastFrame = Time.frameCount;
                if (!(readFailure == null || readFailure.StartsWith("no receipt file", StringComparison.Ordinal)))
                {
                    redShotgunLoadFailure = "authority receipt unreadable: " + readFailure;
                    Log("PROJECTILE-INSTANCE red-shotgun load-complete-read-failed " + readFailure);
                    break;
                }
                if (Time.realtimeSinceStartup >= readDeadline)
                {
                    redShotgunLoadFailure = "authority receipt not received within "
                        + readBoundSeconds.ToString("F0", CultureInfo.InvariantCulture) + "s";
                    Log("PROJECTILE-INSTANCE red-shotgun load-complete-timeout waiting for A receipt");
                    break;
                }
                yield return null;
            }
            if (redShotgunLoadFailure == null)
            {
                // B keeps its own seen-ID/end counters; the authority's receipt supplies the
                // number of volleys B never fires, not a fabricated local volley list.
                redShotgunAuthorityVolleys = authority.waves;
                redShotgunAuthorityVolleysKnown = true;
                // The authority drained its own world when it wrote the receipt; this peer's replicas
                // arrive over the link and can still be in flight for a moment. Wait -- bounded -- for
                // this peer's own replica world to drain before declaring it, so the observer receipt
                // states a real reading instead of a race. A replica that never drains still fails.
                float replicaStarted = Time.realtimeSinceStartup;
                float replicaDeadline = replicaStarted + DrainGraceSeconds;
                while (RedShotgunLiveBulletCount() > 0 && Time.realtimeSinceStartup < replicaDeadline)
                {
                    redShotgunLoadLastFrame = Time.frameCount;
                    yield return null;
                }
                redShotgunReplicaDrainSeconds = Time.realtimeSinceStartup - replicaStarted;
                bool replicaDrained = RedShotgunLiveBulletCount() == 0;
                redShotgunTicksCoverLifetime = authority.lifetimeElapsed;
                redShotgunLoadDrained = authority.drained && replicaDrained;
                ProjectileCaseLoadComplete.Receipt observer = new ProjectileCaseLoadComplete.Receipt {
                    role = role,
                    waves = authority.waves,
                    expectedWaves = authority.expectedWaves,
                    dispatched = authority.dispatched,
                    peakAlive = authority.peakAlive,
                    staticAlive = RedShotgunLiveBulletCount(),
                    wavesDispatched = authority.wavesDispatched,
                    lifetimeElapsed = authority.lifetimeElapsed,
                    drained = redShotgunLoadDrained,
                    qpc = Stopwatch.GetTimestamp()
                };
                ProjectileCaseReceiptExchange.Write(exchangeRoot, observer, false);
                Log("PROJECTILE-INSTANCE red-shotgun load-complete-observed volleys=" + observer.waves
                    + "/" + observer.expectedWaves + " lifetime=" + observer.lifetimeElapsed
                    + " replica-drained=" + replicaDrained + " qpc=" + observer.qpc);
            }
        }
        yield return Barrier("projectile-instance-load-complete");
        // Both peers have written their real files by now; read every peer's file back through the
        // one exchange entry and settle the in-process exchange on that real read-back only.
        ProjectileCaseLoadComplete completed = new ProjectileCaseLoadComplete(roles);
        string readAllFailure;
        bool settled = ProjectileCaseReceiptExchange.TryReadAll(exchangeRoot, completed, roles, out readAllFailure);
        redShotgunLoadCompleteObserved = settled && completed.Complete;
        if (redShotgunLoadFailure == null) redShotgunLoadFailure = readAllFailure;
        if (!redShotgunLoadCompleteObserved && redShotgunLoadFailure == null)
            redShotgunLoadFailure = "load-complete not established: " + completed.DescribePending();
        Log("PROJECTILE-INSTANCE red-shotgun load-complete-exchange observed=" + redShotgunLoadCompleteObserved
            + (redShotgunLoadFailure == null ? "" : " failure=" + redShotgunLoadFailure));
    }

    private bool InstanceAllRedShotgunDrained()
    {
        return InstanceRedShotgunLiveCount() == 0;
    }

    // This peer's own bullet census: how many of the bullets this run really captured have not yet
    // received a real end event. Read from the capture + end arrays only, never from a schedule
    // extrapolation, so "0 alive" and "0 ended" cannot be confused.
    private int InstanceRedShotgunLiveCount()
    {
        int alive = 0;
        for (int i = 0; i < instanceBullets.Count; i++)
            if (instanceBullets[i] != null && !instanceEnded[i]) alive++;
        return alive;
    }

    private int RedShotgunLiveBulletCount()
    {
        IDictionary ids = Field<IDictionary>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids == null) return 0;
        int live = 0;
        foreach (DictionaryEntry entry in ids)
        {
            Projectile projectile = entry.Key as Projectile;
            if (projectile == null) continue;
            if (projectile.gameObject == null || !projectile.gameObject.activeInHierarchy) continue;
            if (projectile.specRigidbody == null) continue;
            live++;
        }
        return live;
    }

    // Per-frame specimen timing for this entry. `frameMs` is the Stopwatch interval between two
    // consecutive probe LateUpdate samples (startTick to endTick), not the labelled Update duration;
    // `worldProjectiles` is the product's own live count at the closing sample and `gc0` the GC
    // generation-0 count it closed with. The rows cover the whole phase-2 window, and the load
    // window is delimited by the frame numbers the volley driver recorded so a slow phase
    // transition is not read as load cost. This is a timing record, not a performance verdict.
    private void WriteRedShotgunFrameTiming()
    {
        if (projectileCaseFrames == null) return;
        List<float> measured = new List<float>();
        int over50 = 0, over100 = 0, peak = 0;
        long first = 0, last = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "red-shotgun-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick"
                + "\tinLoadWindow\tstartPhase\tendPhase\tstartGc0");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames)
            {
                bool inLoad = frame.phase == 2 && frame.frame >= redShotgunLoadFirstFrame
                    && frame.frame <= redShotgunLoadLastFrame;
                if (inLoad)
                {
                    measured.Add(frame.ms);
                    if (frame.ms > 50f) over50++;
                    if (frame.ms > 100f) over100++;
                    peak = Math.Max(peak, frame.count);
                    if (first == 0 || frame.startTick < first) first = frame.startTick;
                    last = Math.Max(last, frame.endTick);
                }
                writer.WriteLine(frame.seconds.ToString("F4", CultureInfo.InvariantCulture) + "\t" + frame.phase
                    + "\t" + frame.ms.ToString("F4", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0
                    + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick
                    + "\t" + (inLoad ? "1" : "0")
                    + "\t" + frame.startPhase + "\t" + frame.endPhase + "\t" + frame.startGc0);
            }
        }
        measured.Sort();
        // g202 (#36): the load-window distribution of the shared per-frame probe series, in the same
        // fields the pressure entry publishes and the Performance axis reads (loadFrames / loadP50 /
        // loadP95 / loadP99 / loadMaximum / loadOver50 / loadOver100). Before this the entry only wrote
        // them into red-shotgun-summary.json as frames/p50Ms/..., and the shared evidence that a reader
        // actually consumes reported loadFrames=0 with every percentile 0 on both axes.
        redShotgunLoadFrames = measured.Count;
        redShotgunLoadP50 = ProjectileCasePercentile(measured, .5f);
        redShotgunLoadP95 = ProjectileCasePercentile(measured, .95f);
        redShotgunLoadP99 = ProjectileCasePercentile(measured, .99f);
        redShotgunLoadMaximum = measured.Count == 0 ? 0f : measured[measured.Count - 1];
        redShotgunLoadOver50 = over50;
        redShotgunLoadOver100 = over100;
        redShotgunLoadPeakAlive = peak;
        // g202 (#36): a strongly typed summary, not a Dictionary<string, object>. FullSerializer wraps
        // every object-typed dictionary value in {"$content": ..., "$type": ...}; the native wrapper reads
        // this file as plain JSON ([int]$summary.requestedVolleys), so a green run would have thrown while
        // reading it and no reader could reach the load distribution at all. Strongly typed fields are
        // written as plain values, exactly like projectile-instance.json already is.
        RedShotgunSummary summary = new RedShotgunSummary();
        summary.issue = 36;
        summary.instanceId = RedShotgunInstanceId;
        summary.role = role;
        summary.measurement = redShotgunMotion ? "Motion" : "Performance";
        // g201 (#36): all three counts are published side by side, so "planned == requested ==
        // dispatched" is readable from the run instead of being inferred.
        //   requestedVolleys / requestedCount = the plan (what this run asked for),
        //   volleysDispatched / capturedCount = what was really dispatched / captured,
        //   volleyCount                        = the authority's volley count (role B: read back).
        summary.requestedVolleys = redShotgunPlan == null ? 0 : redShotgunPlan.RequestedVolleys;
        summary.volleysDispatched = role == "A"
            ? (redShotgunVolleys == null ? 0 : redShotgunVolleys.Count) : redShotgunAuthorityVolleys;
        summary.volleyCount = summary.volleysDispatched;
        summary.authorityVolleysKnown = redShotgunAuthorityVolleysKnown;
        summary.plannedVolleySize = RedShotgunVolley;
        summary.requestedCount = redShotgunPlan == null ? 0 : redShotgunPlan.RequestedTotal;
        summary.capturedCount = role == "A" ? instanceBullets.Count : redShotgunReplicaIds.Count;
        // #36 diagnosis: the fixture's own real generation census, published beside the network-side count
        // so a 0/5 run can be told apart as FAIL_HARNESS (selfSpawned=0: the fixture never fired) or a
        // product question (selfSpawned>0 while the network side stayed 0). Diagnostic only.
        summary.instanceSelfSpawned = instanceSelfSpawned;
        summary.trajectoryRows = instanceRows;
        // g201 (#36): peakAlive was always 0 for this entry because only the frame-window peak was
        // published and that window can start after the peak. Both are published now.
        summary.peakAlive = Math.Max(peak, redShotgunPeakAlive);
        summary.peakAliveInFrameWindow = peak;
        summary.overlapTransitions = redShotgunOverlapTransitions;
        summary.remainingWorld = RedShotgunLiveBulletCount();
        summary.missingCount = (redShotgunPlan == null ? 0 : redShotgunPlan.RequestedTotal) - summary.capturedCount;
        summary.frames = measured.Count;
        summary.sampleSeconds = first == 0 ? 0d : (last - first) / (double)Stopwatch.Frequency;
        summary.p50Ms = ProjectileCasePercentile(measured, .5f);
        summary.p95Ms = ProjectileCasePercentile(measured, .95f);
        summary.p99Ms = ProjectileCasePercentile(measured, .99f);
        summary.maximumMs = measured.Count == 0 ? 0f : measured[measured.Count - 1];
        summary.framesOver50 = over50;
        summary.framesOver100 = over100;
        // g202 (#36): the same load-window numbers under the names the shared evidence and the Performance
        // axis use, plus the peak live projectile count inside that same window.
        summary.loadFrames = redShotgunLoadFrames;
        summary.loadFramesOver50 = redShotgunLoadOver50;
        summary.loadFramesOver100 = redShotgunLoadOver100;
        summary.loadP50Ms = redShotgunLoadP50;
        summary.loadP95Ms = redShotgunLoadP95;
        summary.loadP99Ms = redShotgunLoadP99;
        summary.loadMaximumMs = redShotgunLoadMaximum;
        summary.loadPeakAlive = redShotgunLoadPeakAlive;
        // g202 (#36): teleports/stalls/maximumStep and the two lane readings per bullet, so the two
        // hypotheses behind a continuity or lane failure are both readable from this run.
        summary.bullets = RedShotgunBulletRecords();
        summary.gc0 = GC.CollectionCount(0);
        // The raise lives in the shared fixture-health path (InstanceFixtureHealth); the published number is
        // that constant, not a copy of it.
        summary.healthMaximum = InstanceFixtureHealth;
        summary.healthScope = "every player this peer owns; per-player originals captured before the shared raise and restored at teardown";
        summary.volleys = redShotgunVolleys == null ? new RedShotgunVolleyRecord[0] : redShotgunVolleys.ToArray();
        // The judgement object itself (its numbers and its verdict) is published only by the peer that
        // really ran it, so the authority never publishes an invented "not judged" placeholder.
        summary.replicaSpread = redShotgunSpread;
        fsData serialized;
        new fsSerializer().TrySerialize(summary, out serialized).AssertSuccess();
        File.WriteAllText(Path.Combine(output, "red-shotgun-summary.json"), fsJsonPrinter.PrettyJson(serialized));
    }

    // g202 (#36): per-bullet continuity and lane record. Only the authority fires bullets, so the
    // observer publishes an empty array rather than a table of zeros that would read like data.
    private RedShotgunBulletRecord[] RedShotgunBulletRecords()
    {
        List<RedShotgunBulletRecord> records = new List<RedShotgunBulletRecord>();
        if (role != "A" || instanceBullets == null) return records.ToArray();
        for (int i = 0; i < instanceBullets.Count; i++)
        {
            RedShotgunBulletRecord record = new RedShotgunBulletRecord();
            record.ordinal = i;
            record.teleports = instanceTeleports[i];
            record.stalls = i < instanceStallFrames.Count ? instanceStallFrames[i] : 0;
            record.maximumStep = i < instanceMaximumStep.Count ? instanceMaximumStep[i] : 0f;
            record.excursion = instanceExcursion[i];
            record.clearance = instanceClearances[i];
            record.lane = i < redShotgunArenaLanes.Count ? redShotgunArenaLanes[i] : 0f;
            record.rayLane = i < redShotgunLaneWalls.Count ? redShotgunLaneWalls[i] : 0f;
            record.end = instanceEnds[i];
            records.Add(record);
        }
        return records.ToArray();
    }

    private void RedShotgunCollectChecks()
    {
        int ended = 0, vanished = 0, collided = 0;
        for (int i = 0; i < instanceBullets.Count; i++)
        {
            if (!instanceEnded[i]) continue;
            ended++;
            if (instanceEnds[i] == "script_vanish") vanished++;
            else if (instanceEnds[i].Contains("HitRigidbody") || instanceEnds[i].Contains("HitTile")) collided++;
        }
        int volleys = role == "A" ? (redShotgunVolleys == null ? 0 : redShotgunVolleys.Count) : redShotgunAuthorityVolleys;
        int expected = volleys * RedShotgunVolley;
        if (role == "A")
        {
            InstanceCheck(volleys >= 1, "red shotgun fired at least one native volley volleys=" + volleys, "NOT_OBSERVED");
            // g201 (#36): the three numbers that used to disagree now have to agree. The plan is the
            // request, this list is what was really dispatched, and every one of those volleys has to
            // have produced its five bullets (checked next). A run that fires more or fewer volleys
            // than it planned fails here instead of quietly resizing its own expectation.
            int planned = redShotgunPlan == null ? 0 : redShotgunPlan.RequestedVolleys;
            InstanceCheck(planned > 0 && volleys == planned,
                "the script-overlap schedule dispatched exactly its planned volleys planned=" + planned
                + " dispatched=" + volleys + " requested=" + planned + " volleySize=" + RedShotgunVolley,
                "NOT_OBSERVED");
            InstanceCheck(instanceBullets.Count == expected,
                "every volley produced exactly " + RedShotgunVolley + " native bullets total=" + instanceBullets.Count
                + " expected=" + expected, "NOT_OBSERVED");
            bool types = instanceBullets.Count > 0;
            for (int i = 0; i < instanceBullets.Count && types; i++)
                types = IsOriginalRedShotgunBullet(instanceBullets[i]);
            InstanceCheck(types, "every native bullet is the original default " + typeof(Bullet).FullName,
                "NOT_OBSERVED");
            bool ids = instanceBullets.Count > 0;
            for (int i = 0; i < instanceWorldIds.Count && ids; i++) ids = instanceWorldIds[i] != 0u;
            InstanceCheck(ids, "every native bullet has a real host world ID", "NOT_OBSERVED");
            // The volley keeps the original aim-relative spread: the fired directions must match the
            // dry-run relative angles against the volley's own centre bullet.
            InstanceCheck(InstanceRedShotgunSpreadMatches(), "every volley keeps the original -12/-6/0/6/12 spread",
                "FAIL_SCRIPT_PROFILE");
            InstanceCheck(InstanceRedShotgunSpeedsMatch(), "every bullet keeps the original absolute speed 5",
                "FAIL_SCRIPT_PROFILE");
            InstanceCheck(ended == expected && expected > 0,
                "every native bullet reached a real end event ended=" + ended + " expected=" + expected, "NOT_OBSERVED");
            InstanceCheck(vanished + collided == ended,
                "every end is a real script Vanish or a real collision vanished=" + vanished
                + " collided=" + collided, "NOT_OBSERVED");
            // g202 (#36): a jump and a paused frame are two different observations and are published as
            // two different numbers. `teleports` counts only samples that really moved, `stalls` counts
            // the samples in which the tick, the script position and the visible rigidbody were all
            // unchanged, and `maximumStep` is the largest displacement that was really seen. A product
            // jump still fails here, with a maximumStep far past the per-tick bound.
            for (int i = 0; i < instanceBullets.Count; i++)
                InstanceCheck(instanceTeleports[i] == 0, "bullet " + i
                    + " keeps continuous straight motion teleports=" + instanceTeleports[i]
                    + " stalls=" + (i < instanceStallFrames.Count ? instanceStallFrames[i] : 0)
                    + " maximumStep=" + (i < instanceMaximumStep.Count
                        ? instanceMaximumStep[i].ToString("F4", CultureInfo.InvariantCulture) : "-"),
                    "FAIL_SCRIPT_PROFILE");
            for (int i = 0; i < instanceBullets.Count; i++)
            {
                // g203 (#36): the judged lane is the arena envelope the native builder really created
                // (room rectangle expanded by its one-cell wall ring). The projectile-layer raycast is
                // kept beside it as rayLane, because it measures the wall's inner face rather than the
                // surface the projectile centre can reach; the old 0.5 margin made that rule impossible
                // to satisfy on this arena. Both readings stay published so they can be compared. The
                // per-frame observer may sample across one native tick, so the bullet's own progress
                // can exceed the sampled envelope by at most one tick of its dry speed. A lane that
                // could not be measured reports 0 and always fails instead of passing vacuously.
                float lane = i < redShotgunArenaLanes.Count ? redShotgunArenaLanes[i] : 0f;
                float rayLane = i < redShotgunLaneWalls.Count ? redShotgunLaneWalls[i] : 0f;
                float tickBound = instanceDryMaximumSpeed / 60f;
                InstanceCheck(RedShotgunLaneKept(instanceExcursion[i], lane, tickBound),
                    "bullet " + i + " stayed inside its measured arena lane excursion="
                    + instanceExcursion[i].ToString("F3", CultureInfo.InvariantCulture) + " lane="
                    + lane.ToString("F3", CultureInfo.InvariantCulture) + " rayLane="
                    + rayLane.ToString("F3", CultureInfo.InvariantCulture) + " clearance="
                    + instanceClearances[i].ToString("F3", CultureInfo.InvariantCulture) + " tickBound="
                    + tickBound.ToString("F5", CultureInfo.InvariantCulture) + " end=" + instanceEnds[i],
                    "FAIL_ARENA");
            }
        }
        else
        {
            // g201 (#36): this check used to print "client observed exactly 0 replica world IDs
            // got=3030" -- a contradiction, because `expected` was derived from an authority volley
            // count this peer never received (0) while it had really observed 3030 replicas. What the
            // entry wants to judge is that the CLIENT really observed the authority's replicas, one
            // per bullet the authority really fired. So: with the authority's number, require that
            // exact count; without it, say so -- never invent a 0 and never treat 3030 observed
            // replicas as "0 observed". Both outcomes still fail when the count does not match.
            InstanceCheck(redShotgunAuthorityVolleysKnown && expected > 0 && redShotgunReplicaIds.Count == expected,
                redShotgunAuthorityVolleysKnown
                    ? "client observed exactly " + expected + " replica world IDs (authority volleys="
                        + redShotgunAuthorityVolleys + ") got=" + redShotgunReplicaIds.Count
                    : "client observed the authority's replica world IDs but no authority volley count was"
                        + " received, so the expected count is unknown; observed=" + redShotgunReplicaIds.Count,
                "NOT_OBSERVED");
            int drained = 0;
            for (int i = 0; i < redShotgunReplicaIds.Count; i++)
                if (instanceReplicaRemoved.Contains(redShotgunReplicaIds[i])) drained++;
            InstanceCheck(drained == redShotgunReplicaIds.Count,
                "client replicas drained after the source ended drained=" + drained + "/" + redShotgunReplicaIds.Count
                + " waited=" + redShotgunReplicaDrainSeconds.ToString("F3", CultureInfo.InvariantCulture) + "s",
                "NOT_OBSERVED");
            // g202 (#36): the judgement and the numbers behind it are produced once, so the check message
            // and the published evidence read the same measurement. The grouping basis and the two judged
            // properties are documented on RedShotgunReplicaSpread.
            // The judged direction per replica is the direction the client shows at the end of its flight
            // (the steady state, not a spawn-frame velocity ramp), and the drift column is what catches a
            // replica the client turned after it was fired.
            redShotgunSpread = RedShotgunReplicaSpread.Judge(redShotgunReplicaIds,
                redShotgunReplicaDirection, redShotgunReplicaDrift, RedShotgunVolley);
            InstanceCheck(redShotgunSpread.passed,
                "client keeps the same per-volley 6-degree spacing without re-aiming "
                + redShotgunSpread.Describe(), "FAIL_SCRIPT_PROFILE");
        }
        InstanceCheck(instanceDrops == 0, "bounded observation rows have no overflow drops=" + instanceDrops, "NOT_OBSERVED");
        InstanceCheck(!redShotgunScheduleInterrupted, "the volley schedule drained inside its grace window"
            + (redShotgunScheduleInterrupted ? ": " + redShotgunLoadFailure : string.Empty), "NOT_OBSERVED");
        // g170: the two-peer completion must have closed on the real read-back.  A failed or
        // unreadable exchange is a loud failure here instead of a silent pass.
        InstanceCheck(redShotgunLoadCompleteObserved,
            "both peers' load-complete receipts were read back from the shared directory"
            + (redShotgunLoadFailure == null ? string.Empty : ": " + redShotgunLoadFailure), "NOT_OBSERVED");
    }

    // Source-side spread: within each volley the five fired directions must be the original
    // relative angles, measured against the volley's own centre bullet.
    private bool InstanceRedShotgunSpreadMatches()
    {
        if (redShotgunDryDirections == null || redShotgunVolleys == null) return false;
        for (int v = 0; v < redShotgunVolleys.Count; v++)
        {
            RedShotgunVolleyRecord volley = redShotgunVolleys[v];
            if (volley.count != RedShotgunVolley) return false;
            float middle = 0f;
            for (int i = 0; i < volley.count; i++)
                if (i == RedShotgunVolley / 2) middle = instanceInitialDirection[volley.first + i];
            for (int i = 0; i < volley.count; i++)
            {
                float expected = (i - RedShotgunVolley / 2) * RedShotgunAngleStep;
                float actual = Mathf.DeltaAngle(middle, instanceInitialDirection[volley.first + i]);
                if (Mathf.Abs(Mathf.DeltaAngle(actual, expected)) > 0.01f) return false;
            }
        }
        return redShotgunVolleys.Count > 0;
    }

    private bool InstanceRedShotgunSpeedsMatch()
    {
        for (int i = 0; i < instanceBullets.Count; i++)
            if (Mathf.Abs(instanceInitialSpeed[i] - RedShotgunSpeed) > 0.0001f) return false;
        return instanceBullets.Count > 0;
    }

    // g202 (#36): what the client's own spread judgement needs from this fixture: every replica world ID
    // the client ever saw (the grouping has to be over the complete set, never over whatever happened to
    // have a measured direction), the direction it shows, and the largest direction change it showed while
    // alive. `RedShotgunReplicaSpread` owns the grouping and the judgement, and is a plain managed class
    // so the same code can be compiled and run offline against a re-aimed control.

    // Source-side frame observation: one row per live native bullet per frame, with the per-volley
    // intra-volley separation so the five-shot spacing can be read from the trajectory itself. The
    // per-tick continuity check reuses the shared `InstanceObserveBulletTick`.
    private void ObserveRedShotgunBullets()
    {
        if (instanceBullets.Count == 0) return;
        InstanceRefreshWorldIds();
        if (!redShotgunMotion) return;
        float seconds = Time.realtimeSinceStartup - instanceStarted;
        for (int i = 0; i < instanceBullets.Count; i++)
        {
            Bullet bullet = instanceBullets[i];
            if (bullet == null || instanceEnded[i]) continue;
            Projectile projectile = i < instanceProjectiles.Count ? instanceProjectiles[i] : null;
            int tickValue = bullet.Tick;
            float axis = Vector2.Dot(bullet.Position - instanceFirePoint, instanceAxis);
            // The volley this bullet belongs to and its offset inside it (the entry fires five at a
            // time, in order), so the intra-volley separation is between the first and last shot.
            int first = i - (i % RedShotgunVolley);
            string separation = "-";
            int last = Math.Min(first + RedShotgunVolley - 1, instanceBullets.Count - 1);
            if (last > first && instanceBullets[first] != null && instanceBullets[last] != null)
                separation = Vector2.Distance(instanceBullets[first].Position, instanceBullets[last].Position)
                    .ToString("F5", CultureInfo.InvariantCulture);
            bool alive = projectile != null;
            string rigidX = "-", rigidY = "-", rigidVX = "-", rigidVY = "-";
            string spriteX = "-", spriteY = "-", renderEnabled = "-";
            Vector2 rigid = Vector2.zero;
            if (alive)
            {
                rigid = projectile.specRigidbody.UnitCenter;
                rigidX = rigid.x.ToString("F5", CultureInfo.InvariantCulture);
                rigidY = rigid.y.ToString("F5", CultureInfo.InvariantCulture);
                rigidVX = projectile.specRigidbody.Velocity.x.ToString("F5", CultureInfo.InvariantCulture);
                rigidVY = projectile.specRigidbody.Velocity.y.ToString("F5", CultureInfo.InvariantCulture);
                Vector3 render = projectile.sprite != null ? projectile.sprite.transform.position : projectile.transform.position;
                spriteX = render.x.ToString("F5", CultureInfo.InvariantCulture);
                spriteY = render.y.ToString("F5", CultureInfo.InvariantCulture);
                renderEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                    && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy ? "1" : "0";
            }
            if (instanceFrameRows.Count >= RedShotgunMaximumRows) { instanceDrops++; return; }
            instanceRows++;
            instanceFrameRows.Add(role + "\tnative\t" + Time.frameCount + "\t"
                + seconds.ToString("F4", CultureInfo.InvariantCulture)
                + "\t" + instancePhase + "\t" + (redShotgunDryDirections == null ? "-" : "volley")
                + "\t" + i + "\t" + instanceWorldIds[i].ToString(CultureInfo.InvariantCulture)
                + "\t" + tickValue + "\t" + bullet.Speed.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + bullet.Direction.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + axis.ToString("F5", CultureInfo.InvariantCulture) + "\t" + separation
                + "\t" + bullet.Position.x.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + bullet.Position.y.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + bullet.PredictedPosition.x.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + bullet.PredictedPosition.y.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + rigidX + "\t" + rigidY + "\t" + rigidVX + "\t" + rigidVY
                + "\t" + spriteX + "\t" + spriteY + "\t" + renderEnabled
                + "\t" + (bullet.Destroyed ? "1" : "0")
                + "\t" + instanceWatchTicks.ToString(CultureInfo.InvariantCulture));
            InstanceObserveBulletTick(i, bullet, tickValue, bullet.Position, alive, rigid);
        }
    }

    // Client-side frame observation: reads the stop-mod product's own `remoteProjectileIds` and
    // records the replica direction (the spread the client actually shows) in addition to the
    // shared position tracking. The client is never re-aimed here; only observed.
    private void ObserveRedShotgunReplicas()
    {
        IDictionary ids = Field<IDictionary>("remoteProjectileIds");
        if (ids == null) return;
        foreach (DictionaryEntry entry in ids)
        {
            Projectile projectile = entry.Key as Projectile;
            if (projectile == null || projectile.specRigidbody == null) continue;
            uint id = Convert.ToUInt32(entry.Value);
            if (!redShotgunReplicaIds.Contains(id)) redShotgunReplicaIds.Add(id);
            if (!redShotgunMotion)
            {
                if (!instanceReplicaFirstFrame.ContainsKey(id))
                {
                    instanceReplicaOrder.Add(id);
                    instanceReplicaFirstFrame[id] = Time.frameCount;
                    instanceReplicaRows[id] = 0;
                    instanceReplicaReversals[id] = 0;
                    instanceReplicaPreviousAxis[id] = 0f;
                    instanceReplicaDirection[id] = 0;
                    instanceReplicaMinimumAxis[id] = 0f;
                    instanceReplicaMaximumAxis[id] = 0f;
                }
                instanceReplicaLastFrame[id] = Time.frameCount;
                instanceReplicaLastPosition[id] = projectile.specRigidbody.UnitCenter;
            }
            // The replica's own shown direction, read from the live rigidbody velocity so the
            // check reflects what the client renders rather than a value it was told to store.
            Vector2 velocity = projectile.specRigidbody.Velocity;
            if (velocity.sqrMagnitude > 0.000001f)
            {
                float shown = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
                float previousDirection;
                if (redShotgunReplicaDirection.TryGetValue(id, out previousDirection))
                {
                    // g202 (#36): how far the shown direction moved between two observations of the SAME
                    // replica. This is the "re-aimed during flight" observation; a replica that keeps the
                    // direction it was created with reports 0 here.
                    float changed = Mathf.Abs(Mathf.DeltaAngle(previousDirection, shown));
                    float worst;
                    redShotgunReplicaDrift.TryGetValue(id, out worst);
                    if (changed > worst) redShotgunReplicaDrift[id] = changed;
                }
                redShotgunReplicaDirection[id] = shown;
            }
        }
        if (!redShotgunMotion)
            foreach (uint id in instanceReplicaOrder)
                if (instanceReplicaLastFrame[id] != Time.frameCount) instanceReplicaRemoved.Add(id);
    }
}

// A source-root clock is engine-ticked but never emits a combat projectile or a world ID.
public sealed class RedShotgunClockScript : Script
{
    protected override IEnumerator Top()
    {
        while (true) yield return Wait(1);
    }
}

public sealed class RedShotgunScriptClock
{
    private GameObject sourceObject;
    private BulletScriptSource source;
    public bool Ready { get { return source != null && source.RootBullet != null; } }
    public string Error { get; private set; }
    public string ScriptTypeName { get { return typeof(RedShotgunClockScript).FullName; } }
    public int Ticks { get { return Ready ? source.RootBullet.Tick : 0; } }

    public static RedShotgunScriptClock Create(AIBulletBank bank, Vector2 position)
    {
        RedShotgunScriptClock clock = new RedShotgunScriptClock();
        try
        {
            clock.sourceObject = new GameObject("etgm-red-shotgun-clock");
            clock.sourceObject.transform.position = new Vector3(position.x, position.y, 0f);
            clock.source = clock.sourceObject.AddComponent<BulletScriptSource>();
            clock.source.BulletManager = bank;
            clock.source.BulletScript = new BulletScriptSelector { scriptTypeName = typeof(RedShotgunClockScript).AssemblyQualifiedName };
            clock.source.Initialize();
        }
        catch (Exception error) { clock.Error = error.ToString(); }
        return clock;
    }

    public void Stop()
    {
        if (source != null) source.ForceStop();
        if (sourceObject != null) UnityEngine.Object.Destroy(sourceObject);
        source = null;
        sourceObject = null;
    }
}

// The volley schedule. `legacy` is a single volley; `script-overlap` is many volleys on a native
// BulletScript tick clock for the frame-cost pressure observation. The tick clock, not a coroutine
// frame, decides when the next volley is due.
public sealed class RedShotgunWavePlan
{
    public const string ModeLegacy = "legacy";
    public const string ModeScriptOverlap = "script-overlap";
    public const int OverlapWaves = 64;
    public const int OverlapSpacingTicks = 6;
    public const int OverlapLifetimeTicks = 180;

    public readonly string mode;
    public readonly int waves;
    public readonly int spacingTicks;
    public readonly int lifetimeTicks;
    public readonly float minimumSeconds;

    public bool Overlaps { get { return mode == ModeScriptOverlap; } }
    public int RequestedTotal { get { return RedShotgunWavePlanVolley * waves; } }
    // g201 (#36): the plan is the authority for how many volleys this run may fire. It is the
    // "requested" number the evidence publishes beside the number really dispatched, so
    // "planned == requested == dispatched" can be read from the run instead of assumed.
    public int RequestedVolleys { get { return waves; } }
    private const int RedShotgunWavePlanVolley = 5;

    private RedShotgunWavePlan(string mode, int waves, int spacingTicks, int lifetimeTicks, float minimumSeconds)
    {
        this.mode = mode;
        this.waves = waves;
        this.spacingTicks = spacingTicks;
        this.lifetimeTicks = lifetimeTicks;
        this.minimumSeconds = minimumSeconds;
    }

    public static string ParseMode(string requested)
    {
        if (requested == ModeScriptOverlap) return ModeScriptOverlap;
        if (String.IsNullOrEmpty(requested) || requested == ModeLegacy) return ModeLegacy;
        throw new InvalidOperationException("Unknown red shotgun wave mode '" + requested
            + "'; use 'legacy' or '" + ModeScriptOverlap + "'.");
    }

    public static RedShotgunWavePlan Create(string requestedMode, float seconds)
    {
        string mode = ParseMode(requestedMode);
        if (mode == ModeScriptOverlap)
            return new RedShotgunWavePlan(mode, OverlapWaves, OverlapSpacingTicks, OverlapLifetimeTicks, seconds);
        return new RedShotgunWavePlan(ModeLegacy, 1, 0, 0, seconds);
    }

    // g201 (#36): the tick clock only decides WHEN the next volley may go out; the plan decides
    // WHETHER there is a next volley. Before the bound, a script-overlap run fired wave 64, 65, ...
    // forever (the tick kept satisfying `tick >= nextWave * spacingTicks`), so the run went far past
    // its own 64-volley/320-bullet plan (measured: 606 volleys / 3030 bullets) and could never
    // satisfy "every planned bullet was captured and ended" -- the schedule could not drain.
    public bool WaveDue(int nextWave, int tick)
    {
        if (nextWave < 0 || nextWave >= waves) return false;
        if (!Overlaps) return nextWave == 0;
        return tick >= nextWave * spacingTicks;
    }

    public int FinalLifecycleTick { get { return (waves - 1) * spacingTicks + lifetimeTicks; } }
}

// The recorded per-volley dispatch of the red shotgun entry (QPC + frame + native created count),
// published so the frame window for the pressure observation is a real measured span.
public sealed class RedShotgunVolleyRecord
{
    public int wave, first, count, frame;
    public long qpc;
    public float seconds;
}

// g202 (#36): one bullet's continuity and lane record. A "teleport" and an "outside the lane" reading can
// each come from two very different things, so both are published for every bullet:
//   teleports   = samples that really moved further than the per-tick bound (a product jump),
//   stalls      = samples in which the script tick, the script position and the visible rigidbody were
//                 all unchanged (the engine's own hit pause), and maximumStep the largest real step,
//   excursion   = the furthest the bullet's own flight got along its lane,
//   lane        = the arena envelope the native builder really created (room rectangle + one-cell wall ring),
//   rayLane     = the fixture's projectile-layer raycast reading, kept beside the judged lane as a diagnostic,
//   clearance   = the shared model clearance, which stops InstanceWallInset inside the room rectangle.
[Serializable]
public sealed class RedShotgunBulletRecord
{
    public int ordinal, teleports, stalls;
    public float maximumStep, excursion, clearance, lane, rayLane;
    public string end;
}

// g202 (#36): the summary this entry writes, as a strongly typed class so every number is plain JSON.
// A Dictionary<string, object> made FullSerializer wrap each value in {"$content": ..., "$type": ...},
// which the native wrapper does not read (it treats requestedVolleys as an int) and which no reader of
// the load distribution could use without knowing the wrapper.
[Serializable]
public sealed class RedShotgunSummary
{
    public int issue;
    public string instanceId, role, measurement, healthScope;
    public int requestedVolleys, volleysDispatched, volleyCount, plannedVolleySize, requestedCount, capturedCount;
    public bool authorityVolleysKnown;
    public int instanceSelfSpawned, trajectoryRows, peakAlive, peakAliveInFrameWindow, overlapTransitions;
    public int remainingWorld, missingCount, frames, gc0;
    public double sampleSeconds;
    public float p50Ms, p95Ms, p99Ms, maximumMs;
    public int framesOver50, framesOver100;
    public int loadFrames, loadFramesOver50, loadFramesOver100, loadPeakAlive;
    public float loadP50Ms, loadP95Ms, loadP99Ms, loadMaximumMs;
    public float healthMaximum;
    public RedShotgunBulletRecord[] bullets;
    public RedShotgunVolleyRecord[] volleys;
    public RedShotgunReplicaSpread replicaSpread;
}

// g202 (#36): the client's spread judgement, as a plain managed class with no Unity type so the very same
// code can be compiled and executed offline against a re-aimed control.
//
// Grouping basis: the VOLLEY, reconstructed from the host's own world-ID creation order. The original
// script fires the five shots of one volley in order, so sorting the replicas by their real world ID and
// taking blocks of five reproduces exactly the grouping the source-side check uses (volley.first + i).
// A global direction cluster is NOT a valid grouping here: the source's aim is re-evaluated when each
// volley is fired and really does jitter between volleys (measured on the host: 9 distinct centre
// directions over 64 volleys, 114.174..117.988 degrees), so the 320 replicas genuinely do not fall into
// five shared directions and a global five-cluster rule reports a failure that never happened.
//
// The two judged properties:
//   spacing     - inside every volley the five replica directions are -12/-6/0/+6/+12 degrees around that
//                 volley's own centre (a collapsed or re-spread volley changes the steps and fails),
//   no re-aiming- no single replica's shown direction ever changes by more than the tolerance during its
//                 own flight (a client that turns replicas after they were fired fails).
// A whole volley rotated by one constant angle is not detectable from the client's own observation and is
// not claimed here; that limit is stated in the published evidence instead of being implied away.
[Serializable]
public sealed class RedShotgunReplicaSpread
{
    public const float AngleStep = 6f;
    public const float AngleTolerance = 1f;

    public bool passed;
    public int replicas, volleys, measuredVolleys, unmeasuredVolleys;
    public float maximumStepError, maximumDrift, minimumCentre, maximumCentre;
    public float[] centres;
    public string failure;

    // Same semantics as Mathf.DeltaAngle (shortest signed difference in degrees) without depending on it.
    public static float Delta(float a, float b)
    {
        float difference = a - b;
        while (difference > 180f) difference -= 360f;
        while (difference < -180f) difference += 360f;
        return difference;
    }

    public static RedShotgunReplicaSpread Judge(IList<uint> worldIds, IDictionary<uint, float> directions,
        IDictionary<uint, float> drift, int volleySize)
    {
        RedShotgunReplicaSpread result = new RedShotgunReplicaSpread();
        if (worldIds == null || directions == null || volleySize < 3 || worldIds.Count < volleySize)
        {
            result.failure = "no complete volley to group replicas="
                + (worldIds == null ? 0 : worldIds.Count) + " volleySize=" + volleySize;
            return result;
        }
        result.replicas = worldIds.Count;
        List<uint> sorted = new List<uint>(worldIds);
        sorted.Sort();
        result.volleys = sorted.Count / volleySize;
        List<float> centres = new List<float>();
        int middle = volleySize / 2;
        for (int v = 0; v + volleySize <= sorted.Count; v += volleySize)
        {
            bool complete = true;
            for (int i = 0; i < volleySize && complete; i++)
                if (!directions.ContainsKey(sorted[v + i])) complete = false;
            if (!complete) { result.unmeasuredVolleys++; continue; }
            float centre = directions[sorted[v + middle]];
            for (int i = 0; i < volleySize; i++)
            {
                float expected = (i - middle) * AngleStep;
                float actual = Delta(directions[sorted[v + i]], centre);
                float error = Math.Abs(Delta(actual, expected));
                if (error > result.maximumStepError) result.maximumStepError = error;
            }
            centres.Add(centre);
            result.measuredVolleys++;
        }
        if (drift != null)
            foreach (float value in drift.Values)
                if (value > result.maximumDrift) result.maximumDrift = value;
        result.centres = centres.ToArray();
        if (centres.Count > 0)
        {
            float low = centres[0], high = centres[0];
            for (int i = 1; i < centres.Count; i++)
            {
                if (centres[i] < low) low = centres[i];
                if (centres[i] > high) high = centres[i];
            }
            result.minimumCentre = low;
            result.maximumCentre = high;
        }
        result.passed = result.volleys > 0 && result.unmeasuredVolleys == 0
            && result.measuredVolleys == result.volleys
            && result.maximumStepError <= AngleTolerance && result.maximumDrift <= AngleTolerance;
        if (!result.passed)
            result.failure = result.unmeasuredVolleys == 0
                ? "step or drift outside the " + AngleTolerance.ToString("F1", CultureInfo.InvariantCulture)
                    + "-degree tolerance"
                : result.unmeasuredVolleys + " volleys without a measured direction for all their replicas";
        return result;
    }

    public string Describe()
    {
        return "volleys=" + measuredVolleys + "/" + volleys + " replicas=" + replicas
            + " maxStepError=" + maximumStepError.ToString("F3", CultureInfo.InvariantCulture)
            + " maxDrift=" + maximumDrift.ToString("F3", CultureInfo.InvariantCulture)
            + " centres=" + measuredVolleys + "(" + minimumCentre.ToString("F3", CultureInfo.InvariantCulture)
            + ".." + maximumCentre.ToString("F3", CultureInfo.InvariantCulture) + ")"
            + (failure == null ? "" : " failure=" + failure);
    }
}
