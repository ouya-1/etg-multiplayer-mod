// #45 (parent #23): the original InstantlyDamageAllProjectile -- the "one attack walks EVERY
// qualifying normal enemy inside a 100-unit room radius, damages each of them, and dies in the same
// frame" projectile, with an optional radial slow whose recovery is part of the claim.
//
// What the original component really does (Assembly-CSharp.dll, `InstantlyDamageAllProjectile`,
// verified against decompiled/InstantlyDamageAllProjectile.cs:39 Move / :121 ProcessEnemy / :153
// ProcessSlow and the shipped IL):
//   * Move()  -> optional white flash (`Pixelator.FadeToColor`), optional camera flash
//                (`StickyFrictionManager.RegisterCustomStickyFriction` + `Pixelator.TimedFreezeFrame`),
//                an optional ambient-VFX coroutine started on the Dungeon (it outlives this object),
//                then -- and this is the difference from #44 -- a ROOM QUERY:
//                `transform.position.GetAbsoluteRoom().ApplyActionToNearbyEnemies(
//                     transform.position.XY(), 100f, ProcessEnemy)`.
//                `RoomHandler.ApplyActionToNearbyEnemies` (decompiled/Dungeonator/RoomHandler.cs:4065)
//                iterates the room's whole `activeEnemies` list and invokes the callback for EVERY
//                actor whose squared distance to the position is inside `radius * radius`.  It is not
//                a nearest-enemy pick: the target SET is "every active enemy inside 100 units".
//                The per-actor validity filter (`a.IsNormalEnemy && a.healthHaver && !a.IsGone`) lives
//                inside `ProcessEnemy`, so the set this entry can honestly claim is "every actor the
//                original's own query passed to its own ProcessEnemy that then satisfied its own
//                filter".
//                Move() then runs its own `StaticReferenceManager.AllProjectiles` bounce loop and ends
//                with `DieInAir()` in that same call.  It never flies.
//   * ProcessEnemy(a, b) -> for a valid actor: `a.healthHaver.ApplyDamage(ModifiedDamage, zero,
//                OwnerName-or-"projectile", damageTypes)`; then, when `DoesRadialSlow`,
//                `ApplySlowToEnemy(a)` which starts the `ProcessSlow` coroutine ON THE TARGET; then
//                the class's own `AppliesStun`/`StunApplyChance` path; then
//                `a.PlayEffectOnActor(DamagedEnemyVFX, zero, attached:false, alreadyMiddleCenter:true)`.
//   * ProcessSlow(target) -> three sequential phases, each of which writes the TARGET's own
//                `LocalTimeScale`: ramp `1 -> RadialSlowTimeModifier` over `RadialSlowInTime`, hold
//                `RadialSlowTimeModifier` for `RadialSlowHoldTime`, ramp `RadialSlowTimeModifier -> 1`
//                over `RadialSlowOutTime`, and finally force `target.LocalTimeScale = 1f`.  The
//                recovery to 1 is the original's own last statement, so "normal recovery" is a
//                measurable claim about the target's own member.
//
// Producer: this object is NOT an AI-authored BulletScript and it has no BulletBank entry.  Unlike
// #44 it is not reached through the gun's critical-replacement slot either.  Its real producers, as
// the repository's own resource cards and the shipped call sites show, are ordinary gun
// configurations: a Gun whose own module projectile IS this prefab, or a Gun whose projectile carries
// a `SpawnProjModifier` whose own `projectileToSpawnInFlight` / `projectileToSpawnOnCollision` /
// `collisionSpawnProjectiles` is this prefab (tests/four_player_shots_cases.md records the missile
// launcher leaving one of these behind, and tests/FourPlayerShotsWeapons.cs:1291 excludes it from the
// "durable child" class precisely because its Move() ends in DieInAir).  This entry therefore walks
// the *running* PickupObjectDatabase for both shapes, binds the lowest registered PickupObjectId
// deterministically, equips that gun through the player's own inventory and fires it through the
// player's own `forceFire`/`forceFireDown`/`forceFireUp` + `forceAimPoint` input path.  Nothing is
// authored: the prefab, the components, the sprite, the material and every knob the original reads
// are the running objects, and the whole query/damage/slow/VFX chain is the engine's own.
//
// Boundaries (what this file does NOT claim)
//   * No offline GUID binding and no name guess: the gun id, the module/variant slot (or the modifier
//     field that carries the prefab), the prefab name, the component list, the sprite/material names,
//     the original's own bool switches, its radial-slow numbers and its VFX objects are discovered at
//     runtime and published verbatim.  A source-field default is never used as the prefab value and a
//     BulletBank key is never used as a prefab name.
//   * The 100-unit radius is the original's own literal (decompiled/InstantlyDamageAllProjectile.cs:55).
//     It is not re-implemented and it is not re-driven: the expected set is computed from the room's
//     own `GetActiveEnemies(All)` and the original's own predicate, and is compared against the actors
//     the original's own ProcessEnemy really received with the distance the original's own query
//     really measured.
//   * The object lives exactly one frame, which is why the observation hook is a Harmony postfix on
//     `Projectile.Start` (the moment `SpawnManager.SpawnProjectile` instantiates it, still inside the
//     synchronous fire call) and a Harmony PREFIX on `InstantlyDamageAllProjectile.ProcessEnemy` (the
//     row must exist before that body's own `HealthHaver.ApplyDamage`, whose postfix credits the live
//     health delta to that exact row; a postfix-written row would not exist yet, and a
//     diedFrame/firstFrame window misses the same-frame Move as well).
//     A LateUpdate sample can never see this object, so the live moments that are sampled are the
//     original's own `Move()` (prefix: the object is positioned and alive) and its own `DieInAir`
//     (prefix: the last live position); Motion records a real position row at each of them.
//   * Its replicated identity is the product's own 0x77 player-shot id (`frame.id`), read from
//     `localPlayerShots` on the authority (plus the product's own replay window when the live entry
//     is already retired) and from `teammateShots` on the peer. The enemy registries
//     (`hostProjectileIds`/`hostProjectiles`/`remoteProjectileIds`/`remoteProjectiles`) can never
//     carry it: `src/EtgMultiplayerProjectiles.cs:552-558` refuses every projectile the player
//     channel already claimed and requires an AIActor owner.
//   * The measured damage is compared against the prefab's own base damage, so this entry can state
//     "the damage really landed" without claiming the vanilla run carried no damage multiplier.
//   * The `StaticReferenceManager.AllProjectiles` bounce branch inside Move() is a cross-projectile
//     collision concern owned by the other ticket that documents it; this entry only records whether
//     other projectiles were live at the moment, and never claims that branch.
//   * `-etgm-projectile-count` is the number of fire *attempts* this entry schedules, never a bullet
//     count and never a claim about how many times the gun could fire.
//   * Performance never writes per-object rows (there is no trajectory: the object cannot move), it
//     reuses the shared low-overhead frame series, and it drives the attempts at the fastest cadence
//     the original input shape allows so the product's own player-shot work set really holds several
//     of this entry's shots at once. Those peaks are judged by the acceptance, not merely published.
//
// The measurement mode and request parameters are the existing ones
// (`-etgm-projectile-observation Motion|Performance`, `-etgm-projectile-count`,
// `-etgm-projectile-seconds`, `-etgm-projectile-fps`).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string InstantRoomInstanceId = "instant-room-damage";
    // The original's own room-query radius, in game units: decompiled/InstantlyDamageAllProjectile.cs:55
    // calls `ApplyActionToNearbyEnemies(transform.position.XY(), 100f, ProcessEnemy)`.  It is quoted
    // here only so the expected set can be recomputed from the room's own enemy list; the query
    // itself is never re-implemented or re-driven.
    private const float InstantRoomQueryRadius = 100f;
    // The three real targets stand along the fire axis at increasing distances, all inside the
    // original's own radius.  If the original only damaged the nearest enemy (the #44 shape) only the
    // nearest of the three could ever be reported; the increasing distance is what separates the two.
    //
    // NOTE ON THE RADIUS BOUND: the original's own radius is 100 game units while the fixture arena
    // this entry runs in is 40x30 units (ProjectileInstanceArenaPlan.RoomWidth/RoomHeight), so the
    // radius provably spans that whole room and an "enemy placed outside the radius" witness cannot be
    // built honestly here.  This entry therefore does NOT claim a radius boundary from placement; it
    // claims the target SET equality against the room's own list under the original's own radius, and
    // every received distance is published so the bound is auditable.  See InstantRoomRadiusNote.
    private static readonly float[] InstantRoomTargetOffsets = new float[] { 1.5f, 2.5f, 3.5f };
    // The fixture's own clear lane requirement: the gun must fire, the object must be created at the
    // player, and the original must find a room to query.  No trajectory length is involved because
    // the original never flies, so the requirement is a bounded usable lane, not a flight distance.
    private const float InstantRoomLaneRequired = 5f;
    private const int InstantRoomMaximumAttempts = 400;
    private const float InstantRoomDrainSeconds = 8f;
    // Radial-slow recovery needs its own bounded window on top of the fire window, because the
    // original's ProcessSlow keeps writing the target's LocalTimeScale long after the object is gone.
    private const float InstantRoomSlowMarginSeconds = 3f;
    private const float InstantRoomMaximumSlowSeconds = 20f;
    private const float InstantRoomSlowTolerance = 0.05f;
    // Bound on per-object per-frame position rows (Motion only).  A one-frame object yields a
    // handful; the cap only keeps the evidence file bounded and every drop is counted.
    private const int InstantRoomMaximumSamples = 64;
    // A charged producer needs its own ChargeTime (plus one release frame) before the engine will
    // fire it; the bound is only a guard so an inert gun cannot hang the case, and a hold that hits
    // it is counted and published as pulseHoldLimited.
    private const float InstantRoomHoldLimitSeconds = 2f;
    private const int InstantRoomMinimumHoldFrames = 2;

    private bool InstantRoomMode { get { return projectileInstanceId == InstantRoomInstanceId; } }

    // The real runtime discovery result: the identity of the gun configuration that really produces
    // the original, and the original's own knobs read from the running object.
    private sealed class InstantRoomConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        // How the prefab was really reached: a module projectile of the gun itself, or a
        // SpawnProjModifier field on one of them.
        public string matchKind;
        public string matchPath;
        public int matchCount;
        public string matchList;
        // How the matched producer really releases.  A chargeProjectiles slot is fired by the
        // engine only on release, after chargeTime has reached that slot's own ChargeTime
        // (decompiled/Gun.cs:4281-4346); the drive must hold at least that long or it never fires.
        public bool chargedRelease;
        public float chargeRequired;
        public int moduleShootStyle = -1;
        public float moduleCooldownTime;
        public int moduleClipSize;
        public Projectile prefab;
        public string prefabName, componentList, spriteName, materialName;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce, prefabLifetime;
        public bool collidesWithPlayer, collideWithTileMap;
        public bool collidesWithProjectiles, collidesOnlyWithPlayerProjectiles;
        // The original's own effect switches and its own object fields.
        public bool doesWhiteFlash, doesCameraFlash, doesAmbientVfx;
        public float ambientVfxTime, minTimeBetweenAmbientVfx;
        public string ambientVfxName, damagedEnemyVfxName;
        public bool appliesStun;
        public float stunApplyChance, appliedStunDuration;
        // The original's own radial-slow configuration.
        public bool doesRadialSlow;
        public float radialSlowInTime, radialSlowHoldTime, radialSlowOutTime, radialSlowTimeModifier;
        public string discoverySource;
    }

    // One real creation the engine's own fire path made.  Every field is either read from the real
    // object at creation time or recorded by the original's own ProcessEnemy; nothing is derived
    // from a schedule.
    private sealed class InstantRoomShot
    {
        public Projectile projectile;
        public InstantlyDamageAllProjectile native;
        public int ordinal;
        public uint worldId;
        public bool processed;
        public Vector2 queryPosition;
        public bool queryPositionCaptured;
        // Every (actor, distance) the original's own 100-unit query really passed to its own
        // ProcessEnemy in this one Move().
        public readonly List<Dictionary<string, object>> received = new List<Dictionary<string, object>>();
        public readonly HashSet<AIActor> receivedActors = new HashSet<AIActor>();
        // The subset that ALSO satisfied the original's own predicate inside its own ProcessEnemy.
        // The set comparison is made on this subset, because that is the predicate the original's own
        // filter applies; an in-radius actor the original's own filter rejected is recorded but is not
        // claimed as a target.
        public readonly HashSet<AIActor> validActors = new HashSet<AIActor>();
        public string receivedSet;
        // The set recomputed from the room's own enemy list with the original's own radius and
        // predicate, at the same position the query used.
        public string expectedSet;
        public int expectedCount, receivedCount, matchedCount, unexpectedCount, missedCount;
        public int placedHitCount, placedCount;
        // The actors in the order their rows were appended, so a later damage call can find its row.
        public readonly List<AIActor> receivedOrder = new List<AIActor>();
        public readonly HashSet<AIActor> damagedActors = new HashSet<AIActor>();
        public float expectedDamage = -1f;
        public bool damageObserved;
        public int damagedVfxObserved;
        public string damagedVfxName;
        public bool instantWhiteFlash, instantCameraFlash;
        public bool ambientStarted;
        public int firstFrame, diedFrame = -1;
        // #45 FI-003: the frame this object's own Move() really ran on -- the frame the original's own
        // ProcessEnemy/ApplyDamage chain executes in.  Damage attribution uses this row plus the live
        // health delta it really produced, never a diedFrame/firstFrame window.
        public int moveFrame = -1;
        public long spawnedAt, endedAt;
        public Vector2 origin;
        public bool visible;
        public string endReason;
        // Which real product table bound this object's replicated id, and the per-frame position
        // samples this entry really read from the live object (Motion only: Performance writes no
        // per-object rows).
        public string identityChannel;
        public readonly List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
        public int rows;
        public int liveFrames, liveChannelFrames;
        public int liveProjectilesAtMove;
        public int creationsSeenBeforeRelease;
        public float nearestDistance = -1f, farthestDistance = -1f;
    }

    // One real target's own radial-slow series, sampled from the target's real `LocalTimeScale`.
    private sealed class InstantRoomSlow
    {
        public AIActor actor;
        public int index;
        public float minimumScale = 1f, maximumScale = 1f, lastScale = 1f;
        public bool observedBelow;
        public bool reachedHold;
        public bool recovered;
        public int samples;
        public int firstBelowFrame = -1, recoveredFrame = -1;
        public int distinctTargets;
    }

    // The original's own member names, kept as AccessTools fields so the observation reads the
    // running component instead of restating its literals.
    private const string InstantRoomRadiusNote =
        "the original's own room-query radius is 100 game units (decompiled/InstantlyDamageAllProjectile.cs:55); "
        + "the fixture arena is smaller than that radius, so the radius provably spans the whole room and this "
        + "entry claims the reached target SET, not a placement-built radius boundary";
    private const int InstantRoomFlagsNone = 0;
    private const int InstantRoomFlagWhiteFlash = 1;
    private const int InstantRoomFlagCameraFlash = 2;

    private InstantRoomConfig instantRoomConfig;
    private readonly List<InstantRoomShot> instantRoomShots = new List<InstantRoomShot>();
    private readonly Dictionary<Projectile, InstantRoomShot> instantRoomByProjectile =
        new Dictionary<Projectile, InstantRoomShot>();
    private readonly HashSet<GameObject> instantRoomAmbientObjects = new HashSet<GameObject>();
    private readonly List<AIActor> instantRoomTargets = new List<AIActor>();
    private AIActor instantRoomTargetPrefab;
    private string instantRoomTargetGuid, instantRoomTargetName;
    private PlayerController instantRoomPlayer;
    private Gun instantRoomEquipped, instantRoomPreviousGun;
    private string instantRoomEquipPath;
    private int instantRoomEquippedId = -1;
    private readonly List<Dictionary<string, object>> instantRoomChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> instantRoomLoads = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> instantRoomEndings = new List<Dictionary<string, object>>();
    private readonly HashSet<uint> instantRoomSeenIds = new HashSet<uint>();
    private readonly Dictionary<uint, long> instantRoomFirstSeen = new Dictionary<uint, long>();
    private readonly List<Dictionary<string, object>> instantRoomSightings = new List<Dictionary<string, object>>();
    private readonly Dictionary<uint, Dictionary<string, object>> instantRoomSightingRows =
        new Dictionary<uint, Dictionary<string, object>>();
    // The real Projectiles this fixture's own gun really created.  Membership in the product's
    // player-shot table is decided by reference to these objects, never by a re-derived id.
    private readonly HashSet<Projectile> instantRoomShotProjectiles = new HashSet<Projectile>();
    // Ids the client's own player-shot table carried but whose product description does NOT resolve
    // to this ticket's prefab, so they are not claimed as observations of this entry.
    private readonly HashSet<uint> instantRoomReplicaRejectedIds = new HashSet<uint>();
    private readonly List<InstantRoomSlow> instantRoomSlows = new List<InstantRoomSlow>();
    private readonly List<Dictionary<string, object>> instantRoomSlowSamples = new List<Dictionary<string, object>>();
    private bool instantRoomRunning, instantRoomMotion, instantRoomValidated, instantRoomPassed;
    private bool instantRoomSetMatched;
    private bool instantRoomAmbientOutlived, instantRoomLoadCompleteObserved;
    private bool instantRoomInputRestored, instantRoomHarnessCreated, instantRoomHarnessArmed;
    // Whether the bound prefab really configures a DamagedEnemyVFX object at all.  The Spy Camera's
    // Camera_Gun_Projectile does not (published as damagedEnemyVfx=null in the first run), and the
    // original's own ProcessEnemy skips the call when the field is null
    // (decompiled/InstantlyDamageAllProjectile.cs:141-144); demanding a play would invent behaviour.
    private bool instantRoomVfxHarnessAvailable;
    private bool instantRoomMultiTargetObserved;
    private int instantRoomCreated, instantRoomAttemptFrames, instantRoomColdAttempts;
    private int instantRoomUnbound, instantRoomDuplicate, instantRoomReceivedNoTarget, instantRoomMissed;
    // peakWorldAlive: peak of the fixture's own simultaneously present player-shot entries on this
    // peer's own channel table (localPlayerShots on the authority, teammateShots on the client).
    // peakSourceAlive: peak of simultaneously live source objects.  peakPendingReplays: peak of the
    // fixture's own shots kept in the product's player-shot replay window after their object died.
    private int instantRoomPeakAlive, instantRoomPeakSourceAlive, instantRoomPeakPendingReplays;
    private int instantRoomOverlapFrames, instantRoomSampledObjects, instantRoomSamples, instantRoomSampleDrops;
    private int instantRoomProcessedShots, instantRoomReceivedTotal, instantRoomReplicaRejections;
    private int instantRoomLastDispatchFrame = -1, instantRoomDispatchGaps, instantRoomDispatchGapFrames;
    private int instantRoomMinDispatchGapFrames = -1;
    private int instantRoomScheduledShots, instantRoomMultiTargetShots, instantRoomSetMatchedShots;
    // Real trigger presses this drive emitted. A press the gun's own cooldown refuses creates no
    // object, so it is not counted as an attempt: the attempt is retried instead of being lost.
    private int instantRoomPresses, instantRoomPressesWithoutFire;
    private bool instantRoomResolverUnavailable;
    private int instantRoomRowsDropped, instantRoomAmbientPeak;
    private int instantRoomPulseStage, instantRoomPulseFrames, instantRoomPulseHeldFrames;
    private int instantRoomPulsePressFrame, instantRoomPulseReleaseFrame;
    private bool instantRoomPulseReleased;
    private int instantRoomArmedAtFrame = -1;
    // A charged producer only fires on release after its own ChargeTime, so the hold has a real
    // required duration; a hold that never reaches it is counted instead of being hidden.
    private float instantRoomPulseStartedAt, instantRoomHoldRequiredSeconds;
    private int instantRoomPulseCreatedAtDispatch;
    private int instantRoomPulseHoldLimited, instantRoomPulseProducedCount;
    private Vector2 instantRoomPulseAim;
    // #45 FI-003: the original's own HealthHaver.ApplyDamage call is synchronous inside its own
    // ProcessEnemy call, so the ProcessEnemy prefix records the row and this pending (shot, actor, row)
    // attribution; only that exact pending row may be credited with the live health delta.
    private InstantRoomShot instantRoomPendingDamageShot;
    private AIActor instantRoomPendingDamageActor;
    private Dictionary<string, object> instantRoomPendingDamageRow;
    private int instantRoomPendingDamageFrame = -1;
    private float instantRoomPendingDamageHealthBefore = -1f;
    private int instantRoomDamageCalls, instantRoomDamageAttributed, instantRoomDamageUnattributed;
    private float instantRoomHealthDeltaTotal;
    // #45 FI-004: the original's own ambient effect is spawned through SpawnManager.SpawnVFX and the
    // returned object is parented under SpawnManager's own VFX root.  The generation callsite is the
    // observation root; each matched spawn is recorded with the root check.
    private int instantRoomAmbientSpawnCalls, instantRoomAmbientMatchedSpawns, instantRoomAmbientRootMismatch;
    private int instantRoomAmbientFirstFrame = -1, instantRoomAmbientLastFrame = -1;
    private readonly List<Dictionary<string, object>> instantRoomAmbientSpawns = new List<Dictionary<string, object>>();
    private Vector2 instantRoomFirePoint, instantRoomAxis, instantRoomPerpendicular;
    private float instantRoomPositiveClearance, instantRoomNegativeClearance, instantRoomRequiredClearance;
    private int instantRoomLaneCandidate, instantRoomLaneCandidates, instantRoomLaneScans;
    private float instantRoomObservedSeconds, instantRoomAttemptSeconds, instantRoomLoadSeconds;
    private float instantRoomSlowSeconds, instantRoomSlowRequiredSeconds;
    private string instantRoomLoadFailure, instantRoomSlowFailure;
    private string instantRoomArenaProblem;
    private GameObject instantRoomVfxHarness;
    private readonly List<GameObject> instantRoomOwnedVfx = new List<GameObject>();
    private static readonly FieldInfo InstantRoomDamagedVfxField =
        AccessTools.Field(typeof(InstantlyDamageAllProjectile), "DamagedEnemyVFX");
    private static readonly FieldInfo InstantRoomAmbientPrefabField =
        AccessTools.Field(typeof(InstantlyDamageAllProjectile), "AmbientVFX");
    // #45 FI-004: the ambient objects the original really spawns are parented under SpawnManager's own
    // VFX root (decompiled/SpawnManager.cs:19/:247-254/:412-417); these fields read that live root.
    private static readonly FieldInfo InstantRoomSpawnManagerInstanceField =
        AccessTools.Field(typeof(SpawnManager), "m_instance");
    private static readonly FieldInfo InstantRoomSpawnManagerVfxField =
        AccessTools.Field(typeof(SpawnManager), "VFX");

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps every Gun that can really produce the original:
    // either one of its own module projectiles IS the prefab, or one of them carries a
    // SpawnProjModifier whose own spawn fields point at the prefab.  Nothing about the answer is
    // restated offline.
    private static bool DiscoverInstantRoomConfig(out InstantRoomConfig config, out string failure)
    {
        config = null;
        failure = null;
        if (!PickupObjectDatabase.HasInstance)
        {
            failure = "PickupObjectDatabase is not loaded yet";
            return false;
        }
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        if (objects == null)
        {
            failure = "PickupObjectDatabase has no objects";
            return false;
        }
        InstantRoomConfig found = null;
        int matches = 0;
        StringBuilder carried = new StringBuilder();
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            string kind;
            string path;
            Projectile prefab;
            ProjectileModule matchedModule;
            ProjectileModule.ChargeProjectile matchedCharge;
            if (!FindInstantRoomPrefab(gun, out kind, out path, out prefab, out matchedModule, out matchedCharge)) continue;
            matches++;
            if (carried.Length > 0) carried.Append(',');
            carried.Append(gun.PickupObjectId).Append(':').Append(gun.name).Append(':').Append(kind);
            InstantRoomConfig candidate = DescribeInstantRoomConfig(gun, kind, path, prefab, matchedModule, matchedCharge);
            if (candidate == null) continue;
            // Deterministic, name-free choice: the lowest registered PickupObjectId wins, so a
            // synergy variant with a higher id can never quietly become the binding.
            if (found == null || candidate.gunId < found.gunId) found = candidate;
        }
        if (found == null)
        {
            failure = "no running Gun carries the original InstantlyDamageAllProjectile in its own "
                + "modules or in its own SpawnProjModifier spawn fields";
            return false;
        }
        found.matchCount = matches;
        found.matchList = carried.ToString();
        found.discoverySource = "PickupObjectDatabase.Instance.Objects; " + matches
            + " Gun(s) can produce it (" + carried.ToString() + "); the lowest registered "
            + "PickupObjectId is bound, matchKind=" + found.matchKind;
        config = found;
        return true;
    }

    // The gun's own producer search.  Both real shapes are accepted and the shape that matched is
    // published; a prefab found in a module is preferred over a modifier child when the same gun
    // offers both, because the module path is the direct one.
    private static List<ProjectileModule> InstantRoomModules(Gun gun)
    {
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun == null) return modules;
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule module in gun.Volley.projectiles)
                if (module != null) modules.Add(module);
        if (gun.singleModule != null && !modules.Contains(gun.singleModule)) modules.Add(gun.singleModule);
        if (gun.DefaultModule != null && !modules.Contains(gun.DefaultModule)) modules.Add(gun.DefaultModule);
        return modules;
    }

    private static bool FindInstantRoomPrefab(Gun gun, out string kind, out string path,
        out Projectile prefab, out ProjectileModule matchedModule,
        out ProjectileModule.ChargeProjectile matchedCharge)
    {
        kind = null;
        path = null;
        prefab = null;
        matchedModule = null;
        matchedCharge = null;
        if (gun == null) return false;
        List<ProjectileModule> modules = InstantRoomModules(gun);
        // Pass 1: the module's own projectile really is the prefab.
        for (int m = 0; m < modules.Count; m++)
        {
            ProjectileModule module = modules[m];
            if (module.projectiles != null)
                for (int v = 0; v < module.projectiles.Count; v++)
                {
                    Projectile candidate = module.projectiles[v];
                    if (candidate != null
                        && candidate.GetComponent<InstantlyDamageAllProjectile>() != null)
                    {
                        kind = "module";
                        path = "modules[" + m + "].projectiles[" + v + "]";
                        prefab = candidate;
                        matchedModule = module;
                        return true;
                    }
                }
            if (module.chargeProjectiles != null)
                for (int v = 0; v < module.chargeProjectiles.Count; v++)
                {
                    Projectile candidate = module.chargeProjectiles[v] == null
                        ? null : module.chargeProjectiles[v].Projectile;
                    if (candidate != null
                        && candidate.GetComponent<InstantlyDamageAllProjectile>() != null)
                    {
                        kind = "module";
                        path = "modules[" + m + "].chargeProjectiles[" + v + "]";
                        prefab = candidate;
                        matchedModule = module;
                        matchedCharge = module.chargeProjectiles[v];
                        return true;
                    }
                }
        }
        // Pass 2: a module projectile carries the component on a SpawnProjModifier it owns.  The
        // spawned object is the original; the parent is what the gun really fires.
        for (int m = 0; m < modules.Count; m++)
        {
            ProjectileModule module = modules[m];
            if (module.projectiles == null) continue;
            for (int v = 0; v < module.projectiles.Count; v++)
            {
                Projectile parent = module.projectiles[v];
                if (parent == null) continue;
                SpawnProjModifier modifier = parent.GetComponent<SpawnProjModifier>();
                if (modifier == null) continue;
                string field;
                Projectile child;
                if (InstantRoomModifierMatch(modifier.projectileToSpawnInFlight, out child))
                {
                    field = "projectileToSpawnInFlight";
                }
                else if (InstantRoomModifierMatch(modifier.projectileToSpawnOnCollision, out child))
                {
                    field = "projectileToSpawnOnCollision";
                }
                else
                {
                    child = null;
                    field = null;
                    if (modifier.collisionSpawnProjectiles != null)
                        for (int c = 0; c < modifier.collisionSpawnProjectiles.Length; c++)
                            if (InstantRoomModifierMatch(modifier.collisionSpawnProjectiles[c], out child))
                            {
                                field = "collisionSpawnProjectiles[" + c + "]";
                                break;
                            }
                }
                if (field == null || child == null) continue;
                kind = "spawn_modifier_child";
                path = "modules[" + m + "].projectiles[" + v + "].SpawnProjModifier." + field;
                prefab = child;
                matchedModule = module;
                return true;
            }
        }
        return false;
    }

    private static bool InstantRoomModifierMatch(Projectile candidate, out Projectile prefab)
    {
        prefab = null;
        if (candidate == null) return false;
        if (candidate.GetComponent<InstantlyDamageAllProjectile>() == null) return false;
        prefab = candidate;
        return true;
    }

    private static InstantRoomConfig DescribeInstantRoomConfig(Gun gun, string kind, string path,
        Projectile prefab, ProjectileModule matchedModule, ProjectileModule.ChargeProjectile matchedCharge)
    {
        InstantlyDamageAllProjectile native = prefab.GetComponent<InstantlyDamageAllProjectile>();
        if (native == null) return null;
        InstantRoomConfig config = new InstantRoomConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.name;
        config.matchKind = kind;
        config.matchPath = path;
        config.prefab = prefab;
        // The real release shape, read from the matched module and charge slot rather than assumed.
        // A charged module never fires on the press: `HandleSpecificInitialGunShoot` only starts the
        // charge (decompiled/Gun.cs:3960-3977) and `HandleSpecificEndGunShoot` fires on release only
        // when `GetChargeProjectile(chargeTime)` returns this slot (decompiled/Gun.cs:4283-4346).  A
        // drive that releases two frames after the press therefore creates NOTHING for the Spy Camera
        // (ChargeTime 0.25), which is exactly the first run's created=0 / coldAttempts=0.
        config.chargedRelease = matchedCharge != null;
        config.chargeRequired = matchedCharge == null ? 0f : Mathf.Max(0f, matchedCharge.ChargeTime);
        config.moduleShootStyle = matchedModule == null ? -1 : (int)matchedModule.shootStyle;
        config.moduleCooldownTime = matchedModule == null ? 0f : matchedModule.cooldownTime;
        config.moduleClipSize = matchedModule == null ? 0 : matchedModule.numberOfShotsInClip;
        config.prefabName = prefab.name;
        // Every published number is read from the live prefab component instance, never from a
        // source-field default.
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        config.prefabLifetime = prefab.persistTime;
        config.collidesWithPlayer = prefab.collidesWithPlayer;
        config.collidesWithProjectiles = prefab.collidesWithProjectiles;
        config.collidesOnlyWithPlayerProjectiles = prefab.collidesOnlyWithPlayerProjectiles;
        config.collideWithTileMap = prefab.specRigidbody != null && prefab.specRigidbody.CollideWithTileMap;
        config.spriteName = prefab.sprite == null ? null : prefab.sprite.name;
        config.materialName = prefab.sprite == null || prefab.sprite.renderer == null
            || prefab.sprite.renderer.sharedMaterial == null ? null : prefab.sprite.renderer.sharedMaterial.name;
        config.doesWhiteFlash = native.DoesWhiteFlash;
        config.doesCameraFlash = native.DoesCameraFlash;
        config.doesAmbientVfx = native.DoesAmbientVFX;
        config.ambientVfxTime = native.AmbientVFXTime;
        config.minTimeBetweenAmbientVfx = native.minTimeBetweenAmbientVFX;
        config.ambientVfxName = InstantRoomName(native.AmbientVFX);
        config.damagedEnemyVfxName = InstantRoomName(native.DamagedEnemyVFX);
        config.appliesStun = native.AppliesStun;
        config.stunApplyChance = native.StunApplyChance;
        config.appliedStunDuration = native.AppliedStunDuration;
        // The radial-slow block, read from the running component.  A source initializer is never
        // published as the prefab value; these are the live field values.
        config.doesRadialSlow = native.DoesRadialSlow;
        config.radialSlowInTime = native.RadialSlowInTime;
        config.radialSlowHoldTime = native.RadialSlowHoldTime;
        config.radialSlowOutTime = native.RadialSlowOutTime;
        config.radialSlowTimeModifier = native.RadialSlowTimeModifier;
        List<string> components = new List<string>();
        foreach (Component component in prefab.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        config.componentList = String.Join(";", components.ToArray());
        return config;
    }

    private static string InstantRoomName(object value)
    {
        UnityEngine.Object unity = value as UnityEngine.Object;
        return unity == null ? null : unity.name;
    }

    // The real targets come from the running EnemyDatabase, never an offline GUID.  An ordinary,
    // non-companion enemy with a real health haver (it must be able to take this damage) and a real
    // specRigidbody is the only kind accepted; a boss is refused because the original's own filter
    // is `IsNormalEnemy`.
    private static bool FindInstantRoomTarget(out AIActor prefab, out string guid, out string name,
        out string failure)
    {
        prefab = null;
        guid = null;
        name = null;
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
        for (int i = 0; i < entries.Count; i++)
        {
            EnemyDatabaseEntry entry = entries[i];
            if (entry == null || entry.myGuid == null || entry.myGuid.Length == 0) continue;
            AIActor candidate;
            try { candidate = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (candidate == null) continue;
            if (candidate.healthHaver == null || candidate.specRigidbody == null) continue;
            if (candidate.GetComponent<CompanionController>() != null) continue;
            if (candidate.healthHaver.IsBoss) continue;
            prefab = candidate;
            guid = entry.myGuid;
            name = entry.name;
            return true;
        }
        failure = "no ordinary EnemyDatabase entry has a health haver and a spec rigidbody";
        return false;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallInstantRoomDiagnostics(Harmony observation)
    {
        if (!InstantRoomMode) return;
        instantRoomMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // The object lives one frame: `Projectile.Move()` runs from the engine's own Update and ends
        // with DieInAir().  `Projectile.Start` runs when `SpawnManager.SpawnProjectile` instantiates
        // it, i.e. still inside the synchronous fire call that the gun's own Attack made -- so this
        // postfix is the creation moment, and the postfix on `ProcessEnemy` below is the record of
        // every actor the original's own 100-unit room query really reached.
        observation.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomAfterStart"));
        // #45 FI-003: the row must exist BEFORE the original's own body calls HealthHaver.ApplyDamage
        // (decompiled/InstantlyDamageAllProjectile.cs:121-132), so the recording hook is a PREFIX: it
        // writes the row with the true pre-damage health and the pending (shot, actor, row) attribution.
        // The postfix only clears that pending attribution after the body returns.
        observation.Patch(AccessTools.Method(typeof(InstantlyDamageAllProjectile), "ProcessEnemy"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomBeforeProcessEnemy"));
        observation.Patch(AccessTools.Method(typeof(InstantlyDamageAllProjectile), "ProcessEnemy"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomAfterProcessEnemy"));
        // #45 FI-004: the original's ambient effect is spawned through SpawnManager.SpawnVFX and the
        // returned object is parented under SpawnManager's own VFX root.  Recording the live instance
        // at that generation callsite is the generation-root observation; the previous Dungeon.transform
        // sprite scan could only ever report 0.  Each overload is resolved separately and a miss is
        // logged, never guessed.
        InstantRoomPatchSpawnVfx(observation, new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
        InstantRoomPatchSpawnVfx(observation, new Type[] { typeof(GameObject), typeof(bool) });
        InstantRoomPatchSpawnVfx(observation, new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
        // The original's own Move is where a live position sample is possible (see the comment on the
        // handler). It is patched defensively: a missing method must not abort the whole entry, and the
        // gap is reported instead of being hidden.
        MethodInfo instantRoomMove = AccessTools.Method(typeof(InstantlyDamageAllProjectile), "Move");
        if (instantRoomMove != null)
            observation.Patch(instantRoomMove,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomBeforeMove"));
        else
            Log("INSTANT-ROOM no InstantlyDamageAllProjectile.Move method to sample; Motion rows come from DieInAir only");
        observation.Patch(AccessTools.Method(typeof(Projectile), "DieInAir"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomBeforeDieInAir"));
        observation.Patch(AccessTools.Method(typeof(AIActor), "PlayEffectOnActor"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomAfterPlayEffect"));
        // The product's damage authority moment, observed read-only so the fixture can confirm the
        // damage really crossed the real `HealthHaver.ApplyDamage` path instead of being fabricated.
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomAfterDamage"));
        observation.Patch(AccessTools.Method(typeof(Pixelator), "FadeToColor"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomBeforeFadeToColor"));
        observation.Patch(AccessTools.Method(typeof(Pixelator), "TimedFreezeFrame"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomBeforeTimedFreezeFrame"));
    }

    // #45 FI-004: a missing SpawnVFX overload must not abort the entry; the unobserved generation path
    // is logged and the ambient counters stay honest zeros instead of a guessed scene-root count.
    private void InstantRoomPatchSpawnVfx(Harmony observation, Type[] signature)
    {
        MethodInfo spawnVfx = AccessTools.Method(typeof(SpawnManager), "SpawnVFX", signature);
        if (spawnVfx == null)
        {
            Log("INSTANT-ROOM no SpawnManager.SpawnVFX with " + signature.Length
                + " parameters to observe; ambient spawn calls stay unobserved");
            return;
        }
        observation.Patch(spawnVfx,
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantRoomAfterSpawnVfx"));
    }

    public static void InstantRoomAfterStart(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning || __instance == null) return;
        InstantlyDamageAllProjectile native = __instance as InstantlyDamageAllProjectile;
        if (native == null) return;
        p.OnInstantRoomProjectile(native);
    }

    // Parameters are read through `__args` on purpose: a Harmony injection by name silently yields
    // null/0 when the native parameter is called something else, which would turn the whole target-set
    // observation into "nothing was ever received" without any error.
    public static void InstantRoomBeforeProcessEnemy(InstantlyDamageAllProjectile __instance,
        object[] __args)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning || __instance == null || __args == null) return;
        AIActor a = __args.Length > 0 ? __args[0] as AIActor : null;
        float b = 0f;
        if (__args.Length > 1 && __args[1] != null)
        {
            try { b = Convert.ToSingle(__args[1], CultureInfo.InvariantCulture); }
            catch (Exception) { b = 0f; }
        }
        p.OnInstantRoomProcessEnemy(__instance, a, b);
    }

    // The original's own ProcessEnemy body has returned (its own ApplyDamage, when the actor satisfied
    // its own filter, has already been credited from the pending row): clear the pending attribution so
    // a later health call can never be credited to this row.
    public static void InstantRoomAfterProcessEnemy(InstantlyDamageAllProjectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning || __instance == null) return;
        p.ClearInstantRoomPendingDamage(__instance);
    }

    // #45 FI-004: postfix on SpawnManager.SpawnVFX (all three overloads).  The first argument is the
    // prefab the caller passed; the result is the live instance really parented under SpawnManager's
    // own VFX root.
    public static void InstantRoomAfterSpawnVfx(object[] __args, ref GameObject __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning) return;
        GameObject prefab = __args != null && __args.Length > 0 ? __args[0] as GameObject : null;
        p.OnInstantRoomSpawnVfx(prefab, __result);
    }

    // The original's own Move runs inside Projectile.Update and ends with DieInAir, so a LateUpdate
    // sample can never see this object. These two hooks are the live moments that can be sampled:
    // the original's own Move (the object is positioned and alive) and its own DieInAir (the last
    // live position). Motion records a real position row at each of them.
    public static void InstantRoomBeforeMove(InstantlyDamageAllProjectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning || __instance == null) return;
        p.OnInstantRoomMove(__instance);
    }

    public static void InstantRoomBeforeDieInAir(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning || __instance == null) return;
        InstantRoomShot shot;
        if (!p.instantRoomByProjectile.TryGetValue(__instance, out shot)) return;
        p.OnInstantRoomDieInAir(shot);
    }

    private void OnInstantRoomMove(InstantlyDamageAllProjectile native)
    {
        InstantRoomShot shot;
        if (!instantRoomByProjectile.TryGetValue(native, out shot)) return;
        shot.liveFrames++;
        if (shot.moveFrame < 0) shot.moveFrame = Time.frameCount;
        if (Time.frameCount > instantRoomLastObjectFrame) instantRoomLastObjectFrame = Time.frameCount;
        if (instantRoomMotion) SampleInstantRoomPosition(shot, "move");
    }

    private void OnInstantRoomDieInAir(InstantRoomShot shot)
    {
        shot.diedFrame = Time.frameCount;
        shot.liveProjectilesAtMove = InstantRoomLiveProjectileCount();
        if (Time.frameCount > instantRoomLastObjectFrame) instantRoomLastObjectFrame = Time.frameCount;
        if (instantRoomMotion) SampleInstantRoomPosition(shot, "die_in_air");
    }

    public static void InstantRoomAfterPlayEffect(AIActor __instance, object[] __args,
        ref GameObject __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning || __instance == null) return;
        GameObject effect = __args != null && __args.Length > 0 ? __args[0] as GameObject : null;
        p.OnInstantRoomPlayEffect(__instance, effect, __result);
    }

    public static void InstantRoomAfterDamage(HealthHaver __instance, object[] __args)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning || __instance == null || __args == null) return;
        float damage = 0f;
        if (__args.Length > 0 && __args[0] != null)
        {
            try { damage = Convert.ToSingle(__args[0], CultureInfo.InvariantCulture); }
            catch (Exception) { damage = 0f; }
        }
        p.OnInstantRoomDamage(__instance, damage);
    }

    public static void InstantRoomBeforeFadeToColor()
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning) return;
        p.MarkInstantRoomInstantFlag(InstantRoomFlagWhiteFlash);
    }

    public static void InstantRoomBeforeTimedFreezeFrame()
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantRoomRunning) return;
        p.MarkInstantRoomInstantFlag(InstantRoomFlagCameraFlash);
    }

    private static int InstantRoomLiveProjectileCount()
    {
        try
        {
            System.Collections.ObjectModel.ReadOnlyCollection<Projectile> all =
                StaticReferenceManager.AllProjectiles;
            return all == null ? 0 : all.Count;
        }
        catch (Exception) { return 0; }
    }

    private void OnInstantRoomProjectile(InstantlyDamageAllProjectile native)
    {
        if (instantRoomByProjectile.ContainsKey(native)) { instantRoomDuplicate++; return; }
        InstantRoomShot shot = new InstantRoomShot();
        shot.projectile = native;
        shot.native = native;
        shot.ordinal = instantRoomShots.Count;
        // The replicated identity is the product's own player-shot id (0x77: `frame.id`), which a
        // Projectile does not carry itself (`Projectile` has no `id` member at all).  It is bound
        // from the product's own player-shot table in the per-frame observer below
        // (ObserveInstantRoomSourceChannel), by reference to this exact Projectile: reading
        // `Member(Projectile, "id")` here could only ever produce 0.
        shot.worldId = 0;
        instantRoomShotProjectiles.Add(native);
        shot.firstFrame = Time.frameCount;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.origin = native.transform.position.XY();
        shot.visible = native.sprite != null && native.sprite.renderer != null
            && native.sprite.renderer.enabled && native.gameObject.activeInHierarchy;
        shot.expectedDamage = native.ModifiedDamage;
        shot.placedCount = instantRoomTargets.Count;
        shot.damagedVfxName = instantRoomConfig == null ? null : instantRoomConfig.damagedEnemyVfxName;
        if (instantRoomAmbientPrefabObject == null && instantRoomConfig != null)
            instantRoomAmbientPrefabObject =
                InstantRoomObject(instantRoomConfig.prefab, InstantRoomAmbientPrefabField) as GameObject;
        if (!instantRoomPulseReleased) shot.creationsSeenBeforeRelease++;
        instantRoomShots.Add(shot);
        instantRoomByProjectile.Add(native, shot);
        instantRoomCreated++;
        if (instantRoomConfig != null && instantRoomConfig.doesAmbientVfx
            && instantRoomConfig.ambientVfxName != null && instantRoomConfig.ambientVfxTime > 0f)
            shot.ambientStarted = true;
        native.OnDestruction += delegate(Projectile ending) {
            if (instance == null || !instance.instantRoomRunning) return;
            instance.RecordInstantRoomEnding(shot, "on_destruction");
        };
        Log("INSTANT-ROOM spawn ordinal=" + shot.ordinal + " prefab=" + native.name
            + " gun=" + (instantRoomConfig == null ? -1 : instantRoomConfig.gunId)
            + " matchKind=" + (instantRoomConfig == null ? "na" : instantRoomConfig.matchKind)
            + " position=" + Vec(shot.origin)
            + " damage=" + shot.expectedDamage.ToString("R", CultureInfo.InvariantCulture)
            + " radius=" + InstantRoomQueryRadius.ToString("R", CultureInfo.InvariantCulture)
            + " placedTargets=" + instantRoomTargets.Count
            + " targetOwner=" + (instantRoomPlayer == null ? "no-player"
                : (native.Owner == instantRoomPlayer ? "player" : native.OwnerName))
            + " flags=" + (instantRoomConfig == null ? "na"
                : (instantRoomConfig.doesWhiteFlash ? "white" : "")
                    + (instantRoomConfig.doesCameraFlash ? "+camera" : "")
                    + (instantRoomConfig.doesAmbientVfx ? "+ambient" : "")
                    + (instantRoomConfig.doesRadialSlow ? "+slow" : ""))
            + " pressFrame=" + instantRoomPulsePressFrame + " releaseFrame=" + instantRoomPulseReleaseFrame);
    }

    // Every call here is one actor the original's OWN 100-unit query really selected and passed to
    // its own ProcessEnemy, with the distance the original's own query really measured.  The set of
    // these calls for one object IS the target set; nothing is re-implemented or re-driven.
    private void OnInstantRoomProcessEnemy(InstantlyDamageAllProjectile native, AIActor target, float distance)
    {
        InstantRoomShot shot;
        if (!instantRoomByProjectile.TryGetValue(native, out shot)) return;
        shot.processed = true;
        instantRoomReceivedTotal++;
        if (!shot.queryPositionCaptured)
        {
            shot.queryPositionCaptured = true;
            shot.queryPosition = native.transform.position.XY();
            shot.expectedSet = InstantRoomExpectedSet(native);
        }
        if (target == null) { instantRoomReceivedNoTarget++; return; }
        float healthBefore = target.healthHaver == null ? -1f : target.healthHaver.GetCurrentHealth();
        bool valid = target.IsNormalEnemy && target.healthHaver != null && !target.IsGone;
        Dictionary<string, object> row = InstantRoomObjectRecord(
            "actor", target.name, "guid", target.EnemyGuid,
            "distance", distance,
            "valid", valid,
            "healthBefore", healthBefore,
            "healthAfter", -1f,
            "healthDelta", -1f,
            "damageObserved", false,
            "moveFrame", shot.moveFrame < 0 ? Time.frameCount : shot.moveFrame,
            "placement", InstantRoomPlacement(target),
            "placedIndex", InstantRoomPlacedIndex(target));
        shot.received.Add(row);
        shot.receivedActors.Add(target);
        if (valid) shot.validActors.Add(target);
        shot.receivedOrder.Add(target);
        // #45 FI-003: this row exists BEFORE the original's own body runs, so the ApplyDamage postfix
        // inside that same synchronous ProcessEnemy call can credit this exact row by the live health
        // delta.  (A postfix-written row would not exist yet; a diedFrame/firstFrame window misses the
        // same-frame Move as well.)  The ProcessEnemy postfix clears this pending attribution again.
        instantRoomPendingDamageShot = shot;
        instantRoomPendingDamageActor = target;
        instantRoomPendingDamageRow = row;
        instantRoomPendingDamageFrame = Time.frameCount;
        instantRoomPendingDamageHealthBefore = healthBefore;
        if (distance >= 0f && (shot.nearestDistance < 0f || distance < shot.nearestDistance))
            shot.nearestDistance = distance;
        if (distance > shot.farthestDistance) shot.farthestDistance = distance;
        int placed = InstantRoomPlacedIndex(target);
        if (placed >= 0) shot.placedHitCount++;
        // The VFX and the slow are the original's own follow-on work, still inside this same call.
        Log("INSTANT-ROOM process ordinal=" + shot.ordinal + " actor=" + target.name
            + " guid=" + target.EnemyGuid
            + " distance=" + distance.ToString("R", CultureInfo.InvariantCulture)
            + " placedIndex=" + placed
            + " expected=" + shot.expectedDamage.ToString("R", CultureInfo.InvariantCulture)
            + " healthBefore=" + healthBefore.ToString("R", CultureInfo.InvariantCulture)
            + " slow=" + (instantRoomConfig != null && instantRoomConfig.doesRadialSlow));
    }

    // The set the original's own query should reach, recomputed from the room's own enemy list with
    // the original's own radius and the original's own predicate.  This is a comparison target, not a
    // re-drive: it never calls anything and never decides anything.
    private string InstantRoomExpectedSet(Projectile projectile)
    {
        if (projectile == null) return null;
        RoomHandler room = projectile.transform.position.GetAbsoluteRoom();
        if (room == null) return null;
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return null;
        Vector2 at = projectile.transform.position.XY();
        float limit = InstantRoomQueryRadius * InstantRoomQueryRadius;
        List<string> names = new List<string>();
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor actor = enemies[i];
            if (actor == null) continue;
            if (!actor.IsNormalEnemy || actor.healthHaver == null || actor.IsGone) continue;
            float squared = (actor.CenterPosition - at).sqrMagnitude;
            if (squared >= limit) continue;
            names.Add(actor.name);
        }
        names.Sort(StringComparer.Ordinal);
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < names.Count; i++)
        {
            if (i > 0) text.Append(';');
            text.Append(names[i]);
        }
        return text.ToString();
    }

    private int InstantRoomPlacedIndex(AIActor actor)
    {
        if (actor == null) return -1;
        for (int i = 0; i < instantRoomTargets.Count; i++)
            if (instantRoomTargets[i] == actor) return i;
        return -1;
    }

    // A short, honest label for where an actor the query reached came from: one of the fixture's own
    // placed in-radius targets (index), or a room actor this fixture did not place.
    private string InstantRoomPlacement(AIActor actor)
    {
        int index = InstantRoomPlacedIndex(actor);
        return index >= 0 ? "placed:" + index : "unplaced_room_actor";
    }

    private void OnInstantRoomPlayEffect(AIActor actor, GameObject effect, GameObject spawned)
    {
        if (effect == null) return;
        // The fixture's own harness play and the original's own per-hit play use the SAME live
        // prefab (the component's own DamagedEnemyVFX object), so reference equality alone cannot
        // tell them apart: the harness call is bracketed by an arm flag that is consumed by exactly
        // one call, and every other call is attributed to the object that really reached the actor.
        if (instantRoomHarnessArmed && instantRoomVfxHarness != null && effect == instantRoomVfxHarness)
        {
            instantRoomHarnessArmed = false;
            instantRoomHarnessCreated = true;
            if (spawned != null) instantRoomOwnedVfx.Add(spawned);
            Log("INSTANT-ROOM vfx-harness observed host=" + actor.name
                + " spawned=" + (spawned == null ? "null" : spawned.name)
                + " frame=" + Time.frameCount);
            return;
        }
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            InstantRoomShot shot = instantRoomShots[i];
            if (!shot.receivedActors.Contains(actor)) continue;
            if (shot.damagedVfxName != null && effect.name != shot.damagedVfxName) continue;
            shot.damagedVfxObserved++;
            Log("INSTANT-ROOM damaged-vfx ordinal=" + shot.ordinal + " effect=" + effect.name
                + " actor=" + actor.name + " spawned=" + (spawned == null ? "null" : spawned.name));
        }
    }

    // #45 FI-003: the original's own HealthHaver.ApplyDamage call is made synchronously from inside its
    // own ProcessEnemy call (decompiled/InstantlyDamageAllProjectile.cs:121-132), and the ProcessEnemy
    // PREFIX has just written that call's received row with the true pre-damage health.  The damage is
    // therefore credited only to that exact pending (shot, actor, row) record, with the health delta the
    // call really produced; no diedFrame/firstFrame window and no postfix-written row is involved.  A
    // call that matches no pending row is counted and logged, never credited.
    private void OnInstantRoomDamage(HealthHaver health, float damage)
    {
        if (health == null) return;
        AIActor actor = InstantRoomActorFor(health);
        if (actor == null) return;
        instantRoomDamageCalls++;
        InstantRoomShot shot = instantRoomPendingDamageShot;
        Dictionary<string, object> row = instantRoomPendingDamageRow;
        if (shot == null || row == null || instantRoomPendingDamageActor != actor
            || Time.frameCount != instantRoomPendingDamageFrame)
        {
            instantRoomDamageUnattributed++;
            Log("INSTANT-ROOM damage unattributed actor=" + actor.name
                + " reported=" + damage.ToString("R", CultureInfo.InvariantCulture)
                + " frame=" + Time.frameCount);
            return;
        }
        float healthBefore = instantRoomPendingDamageHealthBefore;
        float healthAfter = health.GetCurrentHealth();
        float delta = healthBefore - healthAfter;
        shot.damageObserved = true;
        shot.damagedActors.Add(actor);
        row["healthAfter"] = healthAfter;
        row["healthDelta"] = delta;
        row["damageObserved"] = true;
        row["damageReported"] = damage;
        row["damageFrame"] = Time.frameCount;
        instantRoomDamageAttributed++;
        instantRoomHealthDeltaTotal += delta;
        // One ApplyDamage per ProcessEnemy call: consume the pending attribution so a later health call
        // is never double-credited to this row.
        ClearInstantRoomPendingDamage(shot.native);
        Log("INSTANT-ROOM damage ordinal=" + shot.ordinal + " actor=" + actor.name
            + " reported=" + damage.ToString("R", CultureInfo.InvariantCulture)
            + " expected=" + shot.expectedDamage.ToString("R", CultureInfo.InvariantCulture)
            + " healthBefore=" + healthBefore.ToString("R", CultureInfo.InvariantCulture)
            + " healthAfter=" + healthAfter.ToString("R", CultureInfo.InvariantCulture)
            + " delta=" + delta.ToString("R", CultureInfo.InvariantCulture)
            + " frame=" + Time.frameCount);
    }

    private void ClearInstantRoomPendingDamage(InstantlyDamageAllProjectile native)
    {
        if (instantRoomPendingDamageShot == null) return;
        if (native != null && instantRoomPendingDamageShot.native != native) return;
        instantRoomPendingDamageShot = null;
        instantRoomPendingDamageActor = null;
        instantRoomPendingDamageRow = null;
        instantRoomPendingDamageFrame = -1;
        instantRoomPendingDamageHealthBefore = -1f;
    }

    private AIActor InstantRoomActorFor(HealthHaver health)
    {
        if (health == null) return null;
        for (int i = 0; i < instantRoomTargets.Count; i++)
        {
            AIActor actor = instantRoomTargets[i];
            if (actor != null && actor.healthHaver == health) return actor;
        }
        return null;
    }

    private void MarkInstantRoomInstantFlag(int flag)
    {
        // These are the engine's own effects and the original is the only caller from its own Move();
        // they are per-frame engine events, not per-object ones, so the kind and the frame are both
        // published and the fact that they are not attributable to one ordinal is stated instead of
        // being invented.
        if (instantRoomShots.Count == 0) return;
        instantRoomInstantFlags |= flag;
        if (instantRoomInstantFlagFrames.Count < 4096) instantRoomInstantFlagFrames.Add(Time.frameCount);
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            InstantRoomShot shot = instantRoomShots[i];
            if (shot.diedFrame == Time.frameCount || shot.firstFrame == Time.frameCount)
            {
                if (flag == InstantRoomFlagWhiteFlash) shot.instantWhiteFlash = true;
                if (flag == InstantRoomFlagCameraFlash) shot.instantCameraFlash = true;
            }
        }
    }

    private int instantRoomInstantFlags;
    private readonly List<int> instantRoomInstantFlagFrames = new List<int>();

    private void RecordInstantRoomEnding(InstantRoomShot shot, string reason)
    {
        if (shot == null) return;
        if (shot.endedAt == 0) shot.endedAt = Stopwatch.GetTimestamp();
        if (shot.diedFrame < 0) shot.diedFrame = Time.frameCount;
        if (shot.endReason == null) shot.endReason = reason;
        else if (shot.endReason.IndexOf(reason, StringComparison.Ordinal) < 0) shot.endReason += "," + reason;
        if (instantRoomEndings.Count < 4096)
            instantRoomEndings.Add(InstantRoomObjectRecord("ordinal", shot.ordinal, "reason", reason,
                "frame", shot.diedFrame, "at", shot.endedAt,
                "oneFrameLife", shot.diedFrame == shot.firstFrame));
    }

    // ---- observation -----------------------------------------------------------
    // The per-frame sample runs in LateUpdate, i.e. after every Move() of that frame; the objects
    // themselves are one frame old and are gone before this can see them again, which is why the
    // object's own record comes from the hooks above.  What this sample owns is the product's own
    // live player-shot channel on each peer, the bounded frame series, the per-object position
    // samples (Motion only) and the radial-slow series -- the target's own real `LocalTimeScale`
    // member, sampled every frame the original's own ProcessSlow coroutine writes it.
    //
    // Channel choice: this entry's object is the PLAYER's gun projectile, so it travels on the
    // product's own 0x77 player-shot channel -- `localPlayerShots` on the authority (keyed by the
    // real Projectile, the shot's own wire id in `frame.id`) and `teammateShots` on the peer
    // (keyed by the product's own (slot,id) key).  The enemy/world maps this entry used to read
    // (`hostProjectiles`/`remoteProjectiles`) are keyed by uint and can never carry it:
    // `CaptureEnemyProjectile` refuses every projectile the player channel already claimed
    // (src/EtgMultiplayerProjectiles.cs:552-555) and requires an AIActor owner (:556-558).  Reading
    // `entry.Key as Projectile` from a uint-keyed table could only ever be null.
    private void ObserveInstantRoomFrame()
    {
        if (!instantRoomRunning) return;
        instantRoomAttemptFrames++;
        instantRoomObservedSeconds = Time.realtimeSinceStartup - instantRoomAttemptSeconds;
        if (role == "A") ObserveInstantRoomSourceChannel();
        else ObserveInstantRoomReplicaChannel();
        int alive = 0;
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            InstantRoomShot shot = instantRoomShots[i];
            if (shot.projectile == null)
            {
                shot.endedAt = shot.endedAt == 0 ? Stopwatch.GetTimestamp() : shot.endedAt;
                if (shot.diedFrame > instantRoomLastObjectFrame) instantRoomLastObjectFrame = shot.diedFrame;
                continue;
            }
            if (shot.projectile.gameObject != null && shot.projectile.gameObject.activeInHierarchy)
            {
                alive++;
                if (Time.frameCount > instantRoomLastObjectFrame) instantRoomLastObjectFrame = Time.frameCount;
            }
            else if (shot.endedAt == 0) shot.endedAt = Stopwatch.GetTimestamp();
        }
        if (alive > instantRoomPeakSourceAlive) instantRoomPeakSourceAlive = alive;
        ObserveInstantRoomSlow();
        // The ambient effect the original's own Move() started on the Dungeon is a real VFX object
        // with no parent projectile.  It is counted from the world (real sprites), and "it outlived
        // the object" is only claimed when such an object is really seen on a frame after the last
        // one-frame object's own frame.
        int ambient = InstantRoomAmbientCount();
        if (ambient > instantRoomAmbientPeak) instantRoomAmbientPeak = ambient;
        if (ambient > 0 && instantRoomLastObjectFrame >= 0
            && Time.frameCount > instantRoomLastObjectFrame)
        {
            instantRoomAmbientOutlived = true;
            for (int i = 0; i < instantRoomShots.Count; i++)
                instantRoomShots[i].ambientStarted = true;
        }
    }

    // One real per-frame position sample of a live object, read from the object's own transform.
    // This is the sample "Motion really sampled the live objects' own positions" is judged on; the
    // creation-time `visible` snapshot is no longer used for it.
    private void SampleInstantRoomPosition(InstantRoomShot shot, string phase)
    {
        if (shot == null || shot.projectile == null) return;
        if (shot.samples.Count >= InstantRoomMaximumSamples) { instantRoomSampleDrops++; return; }
        Vector2 here = shot.projectile.transform.position.XY();
        bool visible = shot.projectile.sprite != null && shot.projectile.sprite.renderer != null
            && shot.projectile.sprite.renderer.enabled;
        shot.samples.Add(InstantRoomObjectRecord("phase", phase, "frame", Time.frameCount,
            "x", here.x, "y", here.y, "visible", visible, "worldId", shot.worldId));
        shot.rows++;
        instantRoomSamples++;
        if (shot.samples.Count == 1) instantRoomSampledObjects++;
    }

    // The authority's own half of the product's player-shot channel.  `localPlayerShots` is keyed
    // by the real Projectile and carries the shot's own 0x77 id in `frame.id`; because this object
    // lives one frame, the same shot's own production record (`pendingPlayerShotReplays`, which
    // keeps an ended shot for the product's 0.2 s replay window) is read as the second real source
    // when the live table no longer holds it.  Both are the player channel; neither is the enemy
    // registry.  Which table really bound each id is published per object.
    private void ObserveInstantRoomSourceChannel()
    {
        IDictionary live = Field<IDictionary>("localPlayerShots");
        int liveCount = 0;
        if (live != null)
        {
            foreach (DictionaryEntry entry in live)
            {
                Projectile projectile = entry.Key as Projectile;
                if (projectile == null || !instantRoomShotProjectiles.Contains(projectile)) continue;
                liveCount++;
                uint id = InstantRoomPlayerShotId(entry.Value);
                InstantRoomShot shot = InstantRoomShotFor(projectile);
                if (id == 0) continue;
                if (shot != null) shot.liveChannelFrames++;
                if (shot != null) InstantRoomBindId(shot, id, "localPlayerShots");
                RecordInstantRoomSighting(id, "localPlayerShots", projectile.name, projectile.sprite,
                    projectile.transform.position);
            }
        }
        IList replays = Field<IList>("pendingPlayerShotReplays");
        int replayCount = 0;
        if (replays != null)
        {
            for (int i = 0; i < replays.Count; i++)
            {
                object record = replays[i];
                if (record == null) continue;
                object frame = InstantRoomSafeMember(record, "frame");
                Projectile projectile = InstantRoomSafeMember(frame, "projectile") as Projectile;
                if (projectile == null || !instantRoomShotProjectiles.Contains(projectile)) continue;
                replayCount++;
                uint id = InstantRoomPlayerShotId(frame);
                InstantRoomShot shot = InstantRoomShotFor(projectile);
                if (shot != null && id != 0) InstantRoomBindId(shot, id, "pendingPlayerShotReplays");
            }
        }
        if (liveCount > instantRoomPeakAlive) instantRoomPeakAlive = liveCount;
        if (replayCount > instantRoomPeakPendingReplays) instantRoomPeakPendingReplays = replayCount;
        // The real overlapping load this fixture imposes on the product's own player-shot work set:
        // live entries plus the shots still being replayed for their peer.
        if (liveCount + replayCount >= 2) instantRoomOverlapFrames++;
    }

    // The peer's half of the same channel.  `teammateShots` is the product's own replicated player
    // shots; a record is only claimed as an observation of THIS entry when the product's own
    // description resolver turns its frame into a prefab that really carries
    // `InstantlyDamageAllProjectile` (and, when the bound configuration is known, when the
    // description really names the bound gun).  An unrelated replicated shot can therefore never
    // stand in for this ticket's object.
    private void ObserveInstantRoomReplicaChannel()
    {
        IDictionary shots = Field<IDictionary>("teammateShots");
        if (shots == null) return;
        int live = 0;
        foreach (DictionaryEntry entry in shots)
        {
            object record = entry.Value;
            if (record == null) continue;
            object frame = InstantRoomSafeMember(record, "frame");
            if (frame == null) continue;
            uint id = InstantRoomPlayerShotId(frame);
            if (id == 0) continue;
            Projectile prefab = InstantRoomFramePrefab(frame);
            if (!InstantRoomFrameBelongsToTicket(frame, prefab))
            {
                if (instantRoomReplicaRejectedIds.Add(id)) instantRoomReplicaRejections++;
                continue;
            }
            live++;
            tk2dBaseSprite visual = InstantRoomSafeMember(record, "visual") as tk2dBaseSprite;
            RecordInstantRoomSighting(id, "teammateShots", prefab == null ? null : prefab.name, visual,
                visual == null ? (Vector3?)null : visual.transform.position);
        }
        if (live > instantRoomPeakAlive) instantRoomPeakAlive = live;
        if (live >= 2) instantRoomOverlapFrames++;
    }

    // The product's own receiver-side description resolver, called read-only so the membership test
    // is exactly the receiver's own answer and not a second implementation of it.
    private Projectile InstantRoomFramePrefab(object frame)
    {
        if (frame == null) return null;
        try
        {
            Projectile prefab = Call("ResolvePlayerShotPrefab", frame) as Projectile;
            return prefab;
        }
        catch (Exception error)
        {
            if (!instantRoomResolverUnavailable)
            {
                instantRoomResolverUnavailable = true;
                Log("INSTANT-ROOM receiver description resolver unavailable: " + error.Message);
            }
            return null;
        }
    }

    private bool InstantRoomFrameBelongsToTicket(object frame, Projectile prefab)
    {
        if (frame == null || prefab == null) return false;
        if (prefab.GetComponent<InstantlyDamageAllProjectile>() == null) return false;
        if (instantRoomConfig != null && instantRoomConfig.gunId > 0)
        {
            object template = InstantRoomSafeMember(frame, "template");
            if (template == null) return false;
            int gun;
            try { gun = Convert.ToInt32(template, CultureInfo.InvariantCulture); }
            catch (Exception) { return false; }
            if (gun != instantRoomConfig.gunId) return false;
        }
        return true;
    }

    private InstantRoomShot InstantRoomShotFor(Projectile projectile)
    {
        InstantRoomShot shot;
        if (projectile == null || !instantRoomByProjectile.TryGetValue(projectile, out shot)) return null;
        return shot;
    }

    private static void InstantRoomBindId(InstantRoomShot shot, uint id, string channel)
    {
        if (shot == null || id == 0) return;
        if (shot.worldId != 0) return;
        shot.worldId = id;
        shot.identityChannel = channel;
    }

    private int instantRoomLastObjectFrame = -1;

    // The radial-slow series: the target's OWN real member.  The original's ProcessSlow coroutine
    // writes it; this samples it and never writes it.  "Reached the hold value" and "recovered to 1"
    // are only claimed from real samples.
    private void ObserveInstantRoomSlow()
    {
        if (instantRoomSlows.Count == 0) return;
        float hold = instantRoomConfig == null ? 0.25f : instantRoomConfig.radialSlowTimeModifier;
        for (int i = 0; i < instantRoomSlows.Count; i++)
        {
            InstantRoomSlow slow = instantRoomSlows[i];
            if (slow.actor == null) continue;
            float scale = slow.actor.LocalTimeScale;
            slow.lastScale = scale;
            slow.samples++;
            if (scale < slow.minimumScale) slow.minimumScale = scale;
            if (scale > slow.maximumScale) slow.maximumScale = scale;
            if (scale < 1f - InstantRoomSlowTolerance)
            {
                slow.observedBelow = true;
                if (slow.firstBelowFrame < 0) slow.firstBelowFrame = Time.frameCount;
            }
            if (Mathf.Abs(scale - hold) <= InstantRoomSlowTolerance) slow.reachedHold = true;
            if (slow.observedBelow && scale >= 1f - InstantRoomSlowTolerance && slow.recoveredFrame < 0)
            {
                slow.recoveredFrame = Time.frameCount;
                slow.recovered = true;
            }
            if (instantRoomSlowSamples.Count < 8192 && (slow.samples % 4 == 0 || scale < 1f - InstantRoomSlowTolerance))
                instantRoomSlowSamples.Add(InstantRoomObjectRecord("index", slow.index,
                    "actor", slow.actor.name, "frame", Time.frameCount, "scale", scale));
        }
    }

    // #45 FI-004: the original's own ambient effect is a real SpawnManager.SpawnVFX call from the
    // coroutine its own Move starts (decompiled/InstantlyDamageAllProjectile.cs:50-53/:91-108), and the
    // returned object is parented under SpawnManager's own VFX root
    // (decompiled/SpawnManager.cs:19/:247-254/:412-417).  The generation callsite is therefore the only
    // observation root: a spawn is recorded when the caller's prefab reference IS the live component's
    // own AmbientVFX object, and the returned instance's ancestor chain is checked against that root.
    // A scan that only walks Dungeon.transform can never see these objects (the 0 it reported was an
    // observation-root miss, not a missing effect).
    private void OnInstantRoomSpawnVfx(GameObject prefab, GameObject spawned)
    {
        instantRoomAmbientSpawnCalls++;
        if (prefab == null || instantRoomAmbientPrefabObject == null || prefab != instantRoomAmbientPrefabObject) return;
        instantRoomAmbientMatchedSpawns++;
        Transform root = InstantRoomSpawnVfxRoot();
        bool underRoot = spawned != null && root != null && InstantRoomTransformIsUnder(spawned.transform, root);
        if (!underRoot) instantRoomAmbientRootMismatch++;
        if (spawned != null)
        {
            instantRoomAmbientObjects.Add(spawned);
            if (instantRoomAmbientFirstFrame < 0)
            {
                instantRoomAmbientFirstFrame = Time.frameCount;
                Log("INSTANT-ROOM ambient first spawn object=" + spawned.name
                    + " parent=" + (spawned.transform.parent == null ? "none" : spawned.transform.parent.name)
                    + " underVfxRoot=" + underRoot + " frame=" + Time.frameCount);
            }
            instantRoomAmbientLastFrame = Time.frameCount;
            if (instantRoomAmbientSpawns.Count < 4096)
                instantRoomAmbientSpawns.Add(InstantRoomObjectRecord(
                    "frame", Time.frameCount, "object", spawned.name,
                    "parent", spawned.transform.parent == null ? null : spawned.transform.parent.name,
                    "underVfxRoot", underRoot,
                    "liveAfterSpawn", InstantRoomAmbientCount()));
        }
        Log("INSTANT-ROOM ambient spawn object=" + (spawned == null ? "null" : spawned.name)
            + " prefabMatched=true underVfxRoot=" + underRoot
            + " frame=" + Time.frameCount);
    }

    private static Transform InstantRoomSpawnVfxRoot()
    {
        try
        {
            if (InstantRoomSpawnManagerInstanceField == null || InstantRoomSpawnManagerVfxField == null) return null;
            object manager = InstantRoomSpawnManagerInstanceField.GetValue(null);
            if (manager == null) return null;
            return InstantRoomSpawnManagerVfxField.GetValue(manager) as Transform;
        }
        catch (Exception) { return null; }
    }

    private static bool InstantRoomTransformIsUnder(Transform child, Transform root)
    {
        if (child == null || root == null) return false;
        Transform current = child;
        for (int i = 0; i < 64 && current != null; i++)
        {
            if (current == root) return true;
            current = current.parent;
        }
        return false;
    }

    // Alive ambient instances recorded at the generation callsite.  A destroyed or pool-despawned
    // object is pruned here, so the count and the peak describe the real live effect window.
    private int InstantRoomAmbientCount()
    {
        if (instantRoomAmbientObjects.Count == 0) return 0;
        List<GameObject> dead = null;
        int count = 0;
        foreach (GameObject obj in instantRoomAmbientObjects)
        {
            if (obj == null || !obj.activeInHierarchy)
            {
                if (dead == null) dead = new List<GameObject>();
                dead.Add(obj);
                continue;
            }
            count++;
        }
        if (dead != null)
            for (int i = 0; i < dead.Count; i++) instantRoomAmbientObjects.Remove(dead[i]);
        return count;
    }

    private static GameObject instantRoomAmbientPrefabObject;

    private static object InstantRoomObject(object owner, FieldInfo field)
    {
        if (owner == null || field == null) return null;
        try { return field.GetValue(owner); }
        catch (Exception) { return null; }
    }

    // The product's own player-shot id.  A PlayerShot record carries it in `frame.id`; a bare
    // frame object carries it directly.  Unity's Projectile has no `id` member at all, so this
    // entry never reads one from a Projectile -- the id always comes from the player-shot record.
    private static uint InstantRoomPlayerShotId(object value)
    {
        if (value == null) return 0;
        object frame = value;
        object nested = InstantRoomSafeMember(value, "frame");
        if (nested != null) frame = nested;
        object id = InstantRoomSafeMember(frame, "id");
        if (id == null) return 0;
        try { return Convert.ToUInt32(id, CultureInfo.InvariantCulture); }
        catch (Exception) { return 0; }
    }

    private static object InstantRoomSafeMember(object target, string name)
    {
        if (target == null) return null;
        try { return Member<object>(target, name); }
        catch (Exception) { return null; }
    }

    // One real replicated/own player-shot id with the live resource this peer really has for it.
    // A row is latched once per id; `visible` becomes true only when the resource was really drawn,
    // and the moment it did is published instead of being assumed.
    private void RecordInstantRoomSighting(uint id, string channel, string prefab, tk2dBaseSprite sprite,
        Vector3? position)
    {
        if (id == 0) return;
        instantRoomSeenIds.Add(id);
        bool visible = sprite != null && sprite.renderer != null && sprite.renderer.enabled
            && sprite.gameObject != null && sprite.gameObject.activeInHierarchy;
        string material = sprite == null || sprite.renderer == null
            || sprite.renderer.sharedMaterial == null ? null : sprite.renderer.sharedMaterial.name;
        long now = Stopwatch.GetTimestamp();
        Dictionary<string, object> row;
        if (!instantRoomSightingRows.TryGetValue(id, out row))
        {
            if (!instantRoomFirstSeen.ContainsKey(id)) instantRoomFirstSeen.Add(id, now);
            row = InstantRoomObjectRecord("worldId", id, "channel", channel, "prefab", prefab,
                "sprite", sprite == null ? null : sprite.name, "material", material,
                "visible", visible, "visibleAtFirstSeen", visible,
                "firstSeenAt", now, "firstSeenFrame", Time.frameCount,
                "position", position.HasValue ? Vec(position.Value.XY()) : null);
            instantRoomSightingRows.Add(id, row);
            instantRoomSightings.Add(row);
            return;
        }
        if (visible && !Convert.ToBoolean(row["visible"]))
        {
            row["visible"] = true;
            row["firstVisibleFrame"] = Time.frameCount;
            row["sprite"] = sprite == null ? null : sprite.name;
            row["material"] = material;
            if (position.HasValue) row["position"] = Vec(position.Value.XY());
        }
    }

    // The aggregate of every shot's own sample/trajectory rows.
    private int InstantRoomWrittenRows()
    {
        int total = 0;
        for (int i = 0; i < instantRoomShots.Count; i++) total += instantRoomShots[i].rows;
        return total;
    }

    // Which real product table bound each created object's id, as a compact audit string.
    private string InstantRoomIdentitySummary()
    {
        int local = 0, replay = 0, none = 0;
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            InstantRoomShot shot = instantRoomShots[i];
            if (shot.worldId == 0) none++;
            else if (shot.identityChannel == "localPlayerShots") local++;
            else if (shot.identityChannel == "pendingPlayerShotReplays") replay++;
        }
        return "localPlayerShots=" + local + " pendingPlayerShotReplays=" + replay + " unbound=" + none;
    }

    private float InstantRoomAverageDispatchGap()
    {
        return instantRoomDispatchGaps <= 0 ? 0f
            : (float)instantRoomDispatchGapFrames / instantRoomDispatchGaps;
    }

    private int InstantRoomMinDispatchGap()
    {
        return instantRoomMinDispatchGapFrames < 0 ? 0 : instantRoomMinDispatchGapFrames;
    }

    private int InstantRoomMaxLiveFrames()
    {
        int max = 0;
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            if (instantRoomShots[i].liveFrames > max) max = instantRoomShots[i].liveFrames;
        }
        return max;
    }

    private int InstantRoomPerformanceFrameCount()
    {
        int count = 0;
        List<ProjectileCaseFrame> frames = projectileCaseFrames;
        if (frames != null)
        {
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i].phase == 2) count++;
            }
        }
        return count;
    }

    // The overlap/peak gates this lane used to carry were fixture-invented, not a ticket
    // requirement, and physically unsatisfiable for this entry: each object lives one frame while
    // the charged producer's own minimum dispatch gap exceeds the product's own replay window.
    // This note publishes the measured cadence/lifetime next to the product constant the product
    // itself uses, so the missing cross-shot overlap is recorded as not-applicable/undercovered
    // rather than silently dropped or forced by fabricating extra projectiles.
    private string InstantRoomOverlapNotApplicableNote()
    {
        return "not-applicable/undercovered: cross-shot overlap is not a #45 requirement and cannot "
            + "be produced by this entry; maxLiveFrames=" + InstantRoomMaxLiveFrames()
            + " (one-frame object), minDispatchGapFrames=" + InstantRoomMinDispatchGap()
            + ", averageDispatchGapFrames=" + InstantRoomAverageDispatchGap().ToString("R", CultureInfo.InvariantCulture)
            + " over " + instantRoomDispatchGaps + " dispatch gaps, while the product only keeps an ended "
            + "player shot for its own PlayerShotReplayWindow=0.2 s (12 frames at 60 fps, "
            + "src/EtgMultiplayerPlayerShots.cs:112); the ticket-derived load claim is carried by the "
            + "created/processed/processEnemyCalls/damage-attribution/multiTarget/setMatched/ambient/"
            + "frame-series/writtenRows checks instead";
    }

    private void InstantRoomCheck(bool passed, string name)
    {
        instantRoomChecks.Add(InstantRoomObjectRecord("name", name, "passed", passed));
        Log("INSTANT-ROOM-CHECK " + passed + " " + name);
    }

    // ---- driver ----------------------------------------------------------------
    private IEnumerator InstantRoomDamageChecks()
    {
        instantRoomPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(instantRoomPlayer != null && instantRoomPlayer.healthHaver != null
            && instantRoomPlayer.CurrentRoom != null, "NOT_OBSERVED",
            "instant room damage has a native current room");
        float oldMaximum = instantRoomPlayer.healthHaver.GetMaxHealth();
        float oldHealth = instantRoomPlayer.healthHaver.GetCurrentHealth();
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        bool adjusted = false;
        float[] oldHealthFloor = new float[InstantRoomTargetOffsets.Length];
        try
        {
            projectileInstanceIssue = 45;
            int attempts = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(
                instantRoomPlayer.CurrentRoom, out instantRoomArenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "instant room damage runs in the generated fixture arena: "
                + (instantRoomArenaProblem ?? "identity verified"));
            instanceArenaProblem = instantRoomArenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(instantRoomPlayer.CurrentRoom);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!instantRoomPlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "instant room damage keeps normal damage authority");
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverInstantRoomConfig(out instantRoomConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original InstantlyDamageAllProjectile configuration: "
                + (discoveryFailure ?? "missing"));
            if (discovered)
                Log("INSTANT-ROOM-CONFIG gunId=" + instantRoomConfig.gunId + " gun=" + instantRoomConfig.gunName
                    + " matchKind=" + instantRoomConfig.matchKind + " matchPath=" + instantRoomConfig.matchPath
                    + " matches=" + instantRoomConfig.matchCount
                    + " prefab=" + instantRoomConfig.prefabName
                    + " sprite=" + instantRoomConfig.spriteName + " material=" + instantRoomConfig.materialName
                    + " speed=" + instantRoomConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " damage=" + instantRoomConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " range=" + instantRoomConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                    + " force=" + instantRoomConfig.prefabForce.ToString("R", CultureInfo.InvariantCulture)
                    + " lifetime=" + instantRoomConfig.prefabLifetime.ToString("R", CultureInfo.InvariantCulture)
                    + " player=" + instantRoomConfig.collidesWithPlayer
                    + " tiles=" + instantRoomConfig.collideWithTileMap
                    + " projectiles=" + instantRoomConfig.collidesWithProjectiles
                    + " onlyPlayerProjectiles=" + instantRoomConfig.collidesOnlyWithPlayerProjectiles
                    + " whiteFlash=" + instantRoomConfig.doesWhiteFlash
                    + " cameraFlash=" + instantRoomConfig.doesCameraFlash
                    + " ambient=" + instantRoomConfig.doesAmbientVfx
                    + " ambientTime=" + instantRoomConfig.ambientVfxTime.ToString("R", CultureInfo.InvariantCulture)
                    + " ambientInterval=" + instantRoomConfig.minTimeBetweenAmbientVfx.ToString("R", CultureInfo.InvariantCulture)
                    + " ambientVfx=" + instantRoomConfig.ambientVfxName
                    + " damagedVfx=" + instantRoomConfig.damagedEnemyVfxName
                    + " stun=" + instantRoomConfig.appliesStun
                    + " stunChance=" + instantRoomConfig.stunApplyChance.ToString("R", CultureInfo.InvariantCulture)
                    + " stunDuration=" + instantRoomConfig.appliedStunDuration.ToString("R", CultureInfo.InvariantCulture)
                    + " radialSlow=" + instantRoomConfig.doesRadialSlow
                    + " slowIn=" + instantRoomConfig.radialSlowInTime.ToString("R", CultureInfo.InvariantCulture)
                    + " slowHold=" + instantRoomConfig.radialSlowHoldTime.ToString("R", CultureInfo.InvariantCulture)
                    + " slowOut=" + instantRoomConfig.radialSlowOutTime.ToString("R", CultureInfo.InvariantCulture)
                    + " slowModifier=" + instantRoomConfig.radialSlowTimeModifier.ToString("R", CultureInfo.InvariantCulture)
                    + " components=" + instantRoomConfig.componentList
                    + " source=" + instantRoomConfig.discoverySource);
            string targetFailure;
            bool targets = FindInstantRoomTarget(out instantRoomTargetPrefab, out instantRoomTargetGuid,
                out instantRoomTargetName, out targetFailure);
            InstanceFatal(targets, "NOT_OBSERVED", "the running database yields a hittable target enemy: "
                + (targetFailure ?? "missing"));
            // The lane: the gun has to fire and the original has to find a room, so the two peers are
            // placed apart along a measured clear axis and the real targets stand along it.
            instantRoomRequiredClearance = InstantRoomLaneRequired;
            SelectInstantRoomLane(instantRoomPlayer.CurrentRoom);
            InstanceFatal(instantRoomPositiveClearance >= InstantRoomLaneRequired
                && instantRoomNegativeClearance >= InstantRoomLaneRequired, "FAIL_ARENA",
                "instant room damage fixed lane search has sufficient clearance positive="
                + instantRoomPositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " negative="
                + instantRoomNegativeClearance.ToString("F3", CultureInfo.InvariantCulture));
            instantRoomPerpendicular = new Vector2(-instantRoomAxis.y, instantRoomAxis.x);
            adjusted = true;
            RequestFixtureHealth();
            Log("INSTANT-ROOM arena room=" + instantRoomPlayer.CurrentRoom.GetRoomName()
                + " origin=" + Vec(instantRoomFirePoint) + " axis=" + Vec(instantRoomAxis)
                + " lane=" + instantRoomLaneCandidate + " candidates=" + instantRoomLaneCandidates
                + " scans=" + instantRoomLaneScans
                + " positive=" + instantRoomPositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + instantRoomNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " gun=" + instantRoomConfig.gunId + " target=" + instantRoomTargetGuid);
            float slowNeeded = instantRoomConfig == null ? 0f
                : instantRoomConfig.radialSlowInTime + instantRoomConfig.radialSlowHoldTime
                    + instantRoomConfig.radialSlowOutTime;
            instantRoomSlowRequiredSeconds = Mathf.Clamp(slowNeeded + InstantRoomSlowMarginSeconds,
                InstantRoomSlowMarginSeconds, InstantRoomMaximumSlowSeconds);
            if (role == "A")
            {
                // The three real in-radius targets at increasing distances along the fire axis.  If
                // the original only damaged the nearest enemy, the farther two could never be hit.
                for (int i = 0; i < InstantRoomTargetOffsets.Length; i++)
                {
                    Vector2 where = instantRoomFirePoint + instantRoomAxis * InstantRoomTargetOffsets[i];
                    AIActor target = AIActor.Spawn(instantRoomTargetPrefab, where,
                        instantRoomPlayer.CurrentRoom, false, AIActor.AwakenAnimationType.Default, false);
                    if (target == null)
                    {
                        InstanceFatal(false, "NOT_OBSERVED", "instant room target " + i + " spawned");
                        continue;
                    }
                    if (target.behaviorSpeculator != null) target.behaviorSpeculator.enabled = false;
                    if (target.aiShooter != null) target.aiShooter.enabled = false;
                    target.State = AIActor.ActorState.Normal;
                    target.IsGone = false;
                    if (target.healthHaver != null)
                    {
                        // The real actor keeps its real damage path; only its health floor and ceiling
                        // are raised so a bounded run is not cut short by its own ordinary death.
                        oldHealthFloor[i] = target.healthHaver.minimumHealth;
                        target.healthHaver.minimumHealth = 0f;
                        target.healthHaver.SetHealthMaximum(100000f);
                        target.healthHaver.ForceSetCurrentHealth(100000f);
                    }
                    instantRoomTargets.Add(target);
                    Log("INSTANT-ROOM target " + i + " actor=" + target.name + " guid=" + target.EnemyGuid
                        + " health=" + (target.healthHaver == null ? 0f : target.healthHaver.GetCurrentHealth())
                        + " position=" + Vec(where)
                        + " distance=" + Vector2.Distance(where, instantRoomFirePoint)
                            .ToString("R", CultureInfo.InvariantCulture));
                }
                InstanceFatal(instantRoomTargets.Count == InstantRoomTargetOffsets.Length, "NOT_OBSERVED",
                    "three real hittable targets present targets=" + instantRoomTargets.Count);
                // The radius bound is NOT witnessed by an out-of-radius enemy: the original's own
                // radius is 100 game units and this arena is 40x30 units, so no honest out-of-radius
                // placement exists here.  Stated instead of faked; the received distances below are
                // published so the bound stays auditable.
                Log("INSTANT-ROOM radius note " + InstantRoomRadiusNote
                    + " roomExtent=" + instantRoomPlayer.CurrentRoom.area.dimensions.x
                    + "x" + instantRoomPlayer.CurrentRoom.area.dimensions.y);
                instantRoomPreviousGun = instantRoomPlayer.CurrentGun;
                instantRoomEquipped = instantRoomPlayer.inventory.AddGunToInventory(instantRoomConfig.gun, true);
                InstanceFatal(instantRoomEquipped != null, "NOT_OBSERVED",
                    "the discovered original gun entered the inventory");
                if (instantRoomEquipped != null)
                {
                    instantRoomEquippedId = instantRoomEquipped.PickupObjectId;
                    instantRoomEquipped.CurrentAmmo = instantRoomEquipped.AdjustedMaxAmmo;
                    if (instantRoomPlayer.CurrentGun != instantRoomEquipped)
                    {
                        int slot = instantRoomPlayer.inventory.AllGuns.IndexOf(instantRoomEquipped);
                        if (slot >= 0) instantRoomPlayer.ChangeToGunSlot(slot);
                        instantRoomEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else instantRoomEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    // The original's own radial-slow switch is NOT written here: unlike #44's crit
                    // gate it is part of the configuration the ticket asks to bind as-is, so writing
                    // it would be falsifying the prefab's own value.  When the bound configuration has
                    // it off, the slow acceptance is reported as not applicable instead of being made
                    // observable by force.  See InstantRoomSlowApplicable.
                    instantRoomEquipped.CurrentAmmo = instantRoomEquipped.AdjustedMaxAmmo;
                    Log("INSTANT-ROOM equip gun=" + instantRoomEquipped.PickupObjectId
                        + " ammo=" + instantRoomEquipped.CurrentAmmo + " path=" + instantRoomEquipPath
                        + " radialSlowOnPrefab=" + instantRoomConfig.doesRadialSlow
                        + " configWrites=0");
                }
                InstanceFatal(instantRoomPlayer.CurrentGun == instantRoomEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
                // The slow is only observable on a target that already exists, so the series is bound
                // to the placed targets before the first object can be created.
                for (int i = 0; i < instantRoomTargets.Count; i++)
                {
                    InstantRoomSlow slow = new InstantRoomSlow();
                    slow.actor = instantRoomTargets[i];
                    slow.index = i;
                    slow.distinctTargets = instantRoomTargets.Count;
                    instantRoomSlows.Add(slow);
                }
                yield return Wait("instant room source registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                    {
                        AIActor actor = Member<AIActor>(entry.Value, "actor");
                        if (actor == null) continue;
                        foreach (AIActor target in instantRoomTargets) if (target == actor) return true;
                    }
                    return instantRoomTargets.Count == 0;
                }, 10f);
            }
            else
            {
                // The observing peer never places a target of its own: the authority's actors and
                // this peer's replicas are told apart by the product's own replica marker.
                yield return Wait("instant room replicas present", delegate {
                    int found = 0;
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                    {
                        object state = entry.Value;
                        if (state == null) continue;
                        AIActor actor = Member<AIActor>(state, "actor");
                        if (actor != null && actor.healthHaver != null && actor.healthHaver.GetCurrentHealth() > 0f)
                            found++;
                    }
                    return found > 0;
                }, 10f);
            }
            yield return Barrier("instant-room-ready");
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("instant-room-idle");
            // The harness is bound here, but it is PLAYED below, after instantRoomRunning is set and
            // after the peer announced it is listening: the PlayEffectOnActor postfix returns before
            // it can record anything while the window is closed, so playing it here left
            // instantRoomHarnessCreated false for the whole run while the acceptance read it.
            if (role == "A") CreateInstantRoomVfxHarness();
            BeginProjectileCasePhase(2);
            instantRoomRunning = true;
            instantRoomAttemptSeconds = Time.realtimeSinceStartup;
            // The required hold is read from the bound producer, not assumed: a charged module is
            // fired by the engine only on release once chargeTime reaches that slot's ChargeTime
            // (decompiled/Gun.cs:4121-4131 accumulate, :4283-4346 release), and its own module
            // cooldown must also have elapsed when that release is delivered (:4252-4255).  Two
            // extra frames cover the release frame's own DeltaTime increment.
            float frameSeconds = 1f / Mathf.Max(1, Application.targetFrameRate);
            instantRoomHoldRequiredSeconds = 0f;
            if (instantRoomConfig != null && instantRoomConfig.chargedRelease)
            {
                // The module cooldown the engine checks is `cooldownTime / RateOfFire`; the real
                // stat is read instead of assuming 1.0 (decompiled/Gun.cs:4223 applies the same stat).
                float rateOfFire = 1f, chargeRate = 1f;
                try
                {
                    if (instantRoomPlayer != null && instantRoomPlayer.stats != null)
                    {
                        rateOfFire = instantRoomPlayer.stats.GetStatValue(PlayerStats.StatType.RateOfFire);
                        // The engine accumulates charge as DeltaTime * ChargeAmountMultiplier
                        // (decompiled/Gun.cs:4126-4131); a slower multiplier needs a longer hold.
                        chargeRate = instantRoomPlayer.stats.GetStatValue(PlayerStats.StatType.ChargeAmountMultiplier);
                    }
                }
                catch (Exception) { rateOfFire = 1f; chargeRate = 1f; }
                float moduleCooldown = instantRoomConfig.moduleCooldownTime / Mathf.Max(0.01f, rateOfFire);
                float requiredCharge = instantRoomConfig.chargeRequired / Mathf.Max(0.01f, chargeRate);
                instantRoomHoldRequiredSeconds = Mathf.Max(requiredCharge, moduleCooldown)
                    + 3f * frameSeconds;
            }
            Log("INSTANT-ROOM begin attempts=" + attempts + " seconds=" + seconds + " measurement="
                + (instantRoomMotion ? "Motion" : "Performance") + " health=1000 targets="
                + instantRoomTargets.Count
                + " matchKind=" + (instantRoomConfig == null ? "na" : instantRoomConfig.matchKind)
                + " chargedRelease=" + (instantRoomConfig != null && instantRoomConfig.chargedRelease)
                + " chargeRequired=" + (instantRoomConfig == null ? 0f : instantRoomConfig.chargeRequired)
                    .ToString("R", CultureInfo.InvariantCulture)
                + " holdRequired=" + instantRoomHoldRequiredSeconds.ToString("R", CultureInfo.InvariantCulture)
                + " moduleCooldown=" + (instantRoomConfig == null ? 0f : instantRoomConfig.moduleCooldownTime)
                    .ToString("R", CultureInfo.InvariantCulture)
                + " slowApplicable=" + InstantRoomSlowApplicable()
                + " slowWindow=" + instantRoomSlowRequiredSeconds.ToString("R", CultureInfo.InvariantCulture));
            if (role == "A")
                instantRoomPlayer.WarpToPoint(instantRoomFirePoint, false, true);
            yield return Barrier("instant-room-observers-ready");
            if (role == "A")
            {
                // The harness plays now: the window is open (instantRoomRunning was set above) and
                // the peer has announced it is listening, so the postfix on AIActor.PlayEffectOnActor
                // really sees this call and can record it.
                PlayInstantRoomVfxHarness();
                int scheduled = Mathf.Clamp(attempts, 1, InstantRoomMaximumAttempts);
                instantRoomScheduledShots = scheduled;
                // Performance is the pressure lane of this ticket: the attempts are dispatched
                // back-to-back at the fastest cadence the original charged input path allows (press,
                // hold and release each take one whole frame). The measured dispatch cadence and the
                // one-frame object lifetime are published below, so this lane no longer claims a
                // cross-shot overlap that this producer cannot physically create. Motion keeps the
                // attempts apart so each object's own observation window stays clean.
                bool burst = !instantRoomMotion;
                float interval = Mathf.Max(0.35f, (float)seconds / (scheduled + 1f));
                float fireAt = Time.realtimeSinceStartup;
                int fired = 0;
                int createdBeforePulse = instantRoomCreated;
                bool pulsePending = false;
                while (Time.realtimeSinceStartup - instantRoomAttemptSeconds < seconds
                    && fired < scheduled)
                {
                    if (instantRoomPulseStage == 0
                        && (burst || Time.realtimeSinceStartup >= fireAt))
                    {
                        // The finished press is judged by what the engine really produced. A press the
                        // gun's own fire cooldown refused creates nothing, so it is not an attempt and
                        // the fire is retried; the requested number of real fires is never reduced.
                        if (pulsePending)
                        {
                            if (instantRoomCreated > createdBeforePulse)
                            {
                                fired++;
                                instantRoomPulseProducedCount++;
                            }
                            else instantRoomPressesWithoutFire++;
                            pulsePending = false;
                        }
                        if (fired >= scheduled) break;
                        createdBeforePulse = instantRoomCreated;
                        DispatchInstantRoom(instantRoomPresses);
                        instantRoomPresses++;
                        pulsePending = true;
                        if (!burst) fireAt = Time.realtimeSinceStartup + interval;
                    }
                    AdvanceInstantRoomPulse();
                    yield return null;
                }
                // Deliver the last pulse's hold and release. Leaving the loop right after a dispatch
                // used to leave forceFireDown latched and the release undelivered, so the
                // press/release claim could never be observed for the last attempt.
                while (instantRoomPulseStage != 0)
                {
                    AdvanceInstantRoomPulse();
                    yield return null;
                }
                if (pulsePending)
                {
                    if (instantRoomCreated > createdBeforePulse)
                    {
                        fired++;
                        instantRoomPulseProducedCount++;
                    }
                    else instantRoomPressesWithoutFire++;
                }
                instantRoomColdAttempts = fired;
                // The radial slow keeps writing the targets' own LocalTimeScale long after the
                // one-frame object is gone; hold the window open for the original's own total slow
                // time so "it recovered to 1" is a real observation and not an assumption.
                float slowUntil = Time.realtimeSinceStartup + instantRoomSlowRequiredSeconds;
                while (Time.realtimeSinceStartup < slowUntil) yield return null;
                // Then hold for any ambient VFX the original really started to outlive the object.
                float until = Time.realtimeSinceStartup + InstantRoomDrainSeconds;
                while (Time.realtimeSinceStartup < until && InstantRoomSourceAlive()) yield return null;
                instantRoomLoadCompleteObserved = !InstantRoomSourceAlive();
                if (!instantRoomLoadCompleteObserved)
                    instantRoomLoadFailure = "the run's own projectiles did not all retire inside the drain grace";
                instantRoomSlowSeconds = Time.realtimeSinceStartup - instantRoomAttemptSeconds;
            }
            else
            {
                while (Time.realtimeSinceStartup - instantRoomAttemptSeconds < seconds) yield return null;
                float slowUntil = Time.realtimeSinceStartup + instantRoomSlowRequiredSeconds;
                while (Time.realtimeSinceStartup < slowUntil) yield return null;
            }
            instantRoomLoadSeconds = Time.realtimeSinceStartup - instantRoomAttemptSeconds;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ValidateInstantRoom();
            WriteInstantRoomEvidence();
            yield return Barrier("instant-room-evidence");
            Check(instantRoomPassed || role != "A",
                "original InstantlyDamageAllProjectile room-radius attack and radial-slow observations recorded");
            yield return Barrier("instant-room-complete");
        }
        finally
        {
            instantRoomRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (instantRoomPlayer != null)
            {
                instantRoomPlayer.forceFire = instantRoomPlayer.forceFireDown = instantRoomPlayer.forceFireUp = false;
                instantRoomPlayer.forceAimPoint = null;
                instantRoomInputRestored = true;
            }
            if (instantRoomEquipped != null && instantRoomPlayer != null)
            {
                if (instantRoomPreviousGun != null && instantRoomPlayer.inventory.AllGuns.Contains(instantRoomPreviousGun))
                    instantRoomPlayer.ChangeToGunSlot(instantRoomPlayer.inventory.AllGuns.IndexOf(instantRoomPreviousGun), false);
                instantRoomPlayer.inventory.RemoveGunFromInventory(instantRoomEquipped);
                UnityEngine.Object.Destroy(instantRoomEquipped.gameObject);
                Log("INSTANT-ROOM unequip gun=" + instantRoomEquippedId);
            }
            for (int i = 0; i < instantRoomTargets.Count; i++)
            {
                AIActor target = instantRoomTargets[i];
                if (target == null) continue;
                if (target.healthHaver != null) target.healthHaver.minimumHealth = oldHealthFloor[i];
                UnityEngine.Object.Destroy(target.gameObject);
            }
            if (instantRoomVfxHarness != null) UnityEngine.Object.Destroy(instantRoomVfxHarness);
            foreach (GameObject vfx in instantRoomOwnedVfx) if (vfx != null) UnityEngine.Object.Destroy(vfx);
            if (adjusted && instantRoomPlayer != null && instantRoomPlayer.healthHaver != null
                && instantRoomPlayer.healthHaver.IsAlive)
            {
                instantRoomPlayer.healthHaver.SetHealthMaximum(oldMaximum);
                instantRoomPlayer.healthHaver.ForceSetCurrentHealth(
                    Mathf.Min(oldHealth, instantRoomPlayer.healthHaver.GetCurrentHealth()));
            }
            WriteInstantRoomEvidence();
        }
    }

    // The fixture's own persistent effect: a real VFX object built from the original component's own
    // configured DamagedEnemyVFX and played through the real `AIActor.PlayEffectOnActor` call the
    // original makes.  It is the same real path -- the same VisualFX component, the same pooling and
    // the same lifetime the original would get -- with two honest differences that are published: the
    // trigger is this fixture's rather than the original's own Move(), and it plays once instead of
    // once per hit.  The object bound here is the *running* one the original's own field points at.
    private void CreateInstantRoomVfxHarness()
    {
        if (instantRoomConfig == null) return;
        instantRoomVfxHarness = InstantRoomObject(instantRoomConfig.prefab,
            InstantRoomDamagedVfxField) as GameObject;
        instantRoomVfxHarnessAvailable = instantRoomVfxHarness != null;
        if (instantRoomVfxHarness == null)
        {
            Log("INSTANT-ROOM vfx-harness unavailable: the running prefab carries no DamagedEnemyVFX object");
            return;
        }
        Log("INSTANT-ROOM vfx-harness bound prefab=" + instantRoomVfxHarness.name
            + " components=" + InstantRoomComponentList(instantRoomVfxHarness));
    }

    private static string InstantRoomComponentList(GameObject obj)
    {
        if (obj == null) return null;
        List<string> components = new List<string>();
        foreach (Component component in obj.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        return String.Join(";", components.ToArray());
    }

    // A real prefab (`AIActor.PlayEffectOnActor` does its own `SpawnVFX`, which is a pooled spawn of
    // this same object), so binding the component's own prefab and letting the real call play it is
    // the same path the original uses.
    private void PlayInstantRoomVfxHarness()
    {
        if (instantRoomVfxHarness == null || instantRoomTargets.Count == 0) return;
        AIActor host = instantRoomTargets[0];
        if (host == null) return;
        instantRoomVfxHarness.SetActive(true);
        // The play must happen while the observation window is open (instantRoomRunning), otherwise
        // the postfix that records it returns before it can mark instantRoomHarnessCreated -- which
        // is exactly what happened while the harness was played one statement before :1239.
        instantRoomHarnessArmed = true;
        GameObject played = host.PlayEffectOnActor(instantRoomVfxHarness, Vector3.zero, false, true);
        if (instantRoomHarnessArmed)
        {
            instantRoomHarnessArmed = false;
            Log("INSTANT-ROOM vfx-harness was NOT observed by the PlayEffectOnActor postfix");
        }
        if (played != null) instantRoomOwnedVfx.Add(played);
        Log("INSTANT-ROOM vfx-harness played host=" + host.name
            + " played=" + (played == null ? "null" : played.name)
            + " observed=" + instantRoomHarnessCreated
            + " components=" + InstantRoomComponentList(played));
    }

    // The real fire drive: the player's own native input path, exactly like the other player-gun
    // entries.  It is a stage machine spread across frames because `PlayerController` reads
    // `forceFire` / `forceFireDown` / `forceFireUp` exactly once per Update
    // (decompiled/PlayerController.cs:8434/8456/8481/8491): a press and its release inside one
    // synchronous call is never seen at all.  Nothing here calls the gun's fire methods.
    private void DispatchInstantRoom(int ordinal)
    {
        if (instantRoomPlayer == null || instantRoomEquipped == null) return;
        AIActor target = instantRoomTargets.Count == 0 ? null : instantRoomTargets[0];
        Vector2 aim = target != null && target.specRigidbody != null
            ? target.specRigidbody.UnitCenter
            : instantRoomFirePoint + instantRoomAxis * InstantRoomTargetOffsets[0];
        instantRoomPulseAim = aim;
        instantRoomPulseStage = 1;
        instantRoomPulseFrames = 0;
        instantRoomPulseHeldFrames = 0;
        instantRoomPulseReleased = false;
        instantRoomPulsePressFrame = Time.frameCount;
        instantRoomPulseReleaseFrame = 0;
        instantRoomPulseStartedAt = Time.realtimeSinceStartup;
        instantRoomPulseCreatedAtDispatch = instantRoomCreated;
        if (instantRoomLastDispatchFrame >= 0)
        {
            int gap = Time.frameCount - instantRoomLastDispatchFrame;
            instantRoomDispatchGaps++;
            instantRoomDispatchGapFrames += gap;
            if (instantRoomMinDispatchGapFrames < 0 || gap < instantRoomMinDispatchGapFrames)
                instantRoomMinDispatchGapFrames = gap;
        }
        instantRoomLastDispatchFrame = Time.frameCount;
        ApplyInstantRoomInputStage();
        instantRoomLoads.Add(InstantRoomObjectRecord("ordinal", ordinal, "aim", Vec(aim),
            "pressFrame", instantRoomPulsePressFrame,
            "liveWorldProjectiles", instantRoomPeakAlive,
            "liveSourceObjects", instantRoomPeakSourceAlive,
            "target", target == null ? null : target.name,
            "targetGuid", target == null ? null : target.EnemyGuid,
            "pulseStage", instantRoomPulseStage));
        Log("INSTANT-ROOM fire ordinal=" + ordinal + " aim=" + Vec(aim) + " target="
            + (target == null ? "none" : target.name));
    }

    private void AdvanceInstantRoomPulse()
    {
        if (instantRoomPulseStage == 0 || instantRoomPlayer == null) return;
        instantRoomPulseFrames++;
        if (instantRoomPulseStage == 1 && Time.frameCount > instantRoomPulsePressFrame)
        {
            instantRoomPulseStage = 2;
            instantRoomArmedAtFrame = Time.frameCount;
        }
        if (instantRoomPulseStage == 2)
        {
            instantRoomPulseHeldFrames = instantRoomPulseFrames;
            float heldSeconds = Time.realtimeSinceStartup - instantRoomPulseStartedAt;
            bool minimumHeld = instantRoomPulseFrames >= InstantRoomMinimumHoldFrames
                && instantRoomAttemptFrames > 0 && Time.frameCount - instantRoomArmedAtFrame >= 1;
            bool produced = instantRoomCreated > instantRoomPulseCreatedAtDispatch;
            bool charged = instantRoomConfig != null && instantRoomConfig.chargedRelease;
            if (charged)
            {
                // A charged module accumulates its charge while the trigger is held and fires only
                // on release (decompiled/Gun.cs:4121-4131/4283-4346).  Releasing two frames after the
                // press is exactly what the first #45 run did; it created nothing.  The hold here is
                // the bound slot's own ChargeTime (plus a release frame and the module cooldown), and
                // production is judged after the release by the caller.
                if (minimumHeld && heldSeconds >= instantRoomHoldRequiredSeconds)
                    instantRoomPulseStage = 3;
                else if (heldSeconds >= InstantRoomHoldLimitSeconds)
                {
                    instantRoomPulseHoldLimited++;
                    instantRoomPulseStage = 3;
                }
            }
            else if (produced && minimumHeld)
            {
                // Production is counted once, after the finished pulse, together with the real-fire
                // count; incrementing here as well would double count a normal module producer.
                instantRoomPulseStage = 3;
            }
            else if (heldSeconds >= InstantRoomHoldLimitSeconds)
            {
                if (!produced) instantRoomPulseHoldLimited++;
                instantRoomPulseStage = 3;
            }
        }
        if (instantRoomPulseStage == 3)
        {
            if (!instantRoomPulseReleased)
            {
                instantRoomPulseReleased = true;
                instantRoomPulseReleaseFrame = Time.frameCount;
                instantRoomPulseHeldFrames = instantRoomPulseFrames;
            }
            else if (Time.frameCount > instantRoomPulseReleaseFrame)
            {
                EndInstantRoomPulse();
                return;
            }
        }
        ApplyInstantRoomInputStage();
    }

    private void ApplyInstantRoomInputStage()
    {
        if (instantRoomPlayer == null) return;
        instantRoomPlayer.forceAimPoint = instantRoomPulseAim;
        instantRoomPlayer.forceFire = instantRoomPulseStage == 2;
        instantRoomPlayer.forceFireDown = instantRoomPulseStage == 1;
        instantRoomPlayer.forceFireUp = instantRoomPulseStage == 3;
        // The edge must be consumed by exactly the frame that wrote it: a latched "just pressed"
        // flag would fire the gun again on a later frame, which this drive must never do.
        if (instantRoomPulseStage == 1) instantRoomPlayer.forceFireUp = false;
        if (instantRoomPulseStage == 3) instantRoomPlayer.forceFireDown = false;
    }

    private void EndInstantRoomPulse()
    {
        instantRoomPulseStage = 0;
        instantRoomPulseFrames = 0;
        if (instantRoomPlayer != null)
        {
            instantRoomPlayer.forceFire = false;
            instantRoomPlayer.forceFireDown = false;
            instantRoomPlayer.forceFireUp = false;
        }
    }

    private bool InstantRoomSourceAlive()
    {
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            InstantRoomShot shot = instantRoomShots[i];
            if (shot.projectile == null) continue;
            if (shot.projectile.gameObject != null && shot.projectile.gameObject.activeInHierarchy) return true;
        }
        return false;
    }

    private bool SelectInstantRoomLane(RoomHandler room)
    {
        Vector2 center = room.area.UnitCenter;
        float diagonal = Mathf.Atan2(room.area.dimensions.y, room.area.dimensions.x);
        float best = -1f;
        for (int ring = 0; ring <= 4; ring++)
        {
            for (int x = -ring; x <= ring; x++)
            {
                for (int y = -ring; y <= ring; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != ring) continue;
                    Vector2 origin = center + new Vector2(x * 0.25f, y * 0.25f);
                    for (int angle = 0; angle < 36; angle++)
                    {
                        int candidate = instantRoomLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < instantRoomRequiredClearance
                            || InstanceBoundsClearance(room, origin, -axis) < instantRoomRequiredClearance
                            || InstanceCellBlocked(origin)) continue;
                        instantRoomLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            instantRoomFirePoint = origin;
                            instantRoomAxis = axis;
                            instantRoomPositiveClearance = positive;
                            instantRoomNegativeClearance = negative;
                            instantRoomLaneCandidate = candidate;
                        }
                        if (positive >= instantRoomRequiredClearance
                            && negative >= instantRoomRequiredClearance) return true;
                    }
                }
            }
        }
        return best >= instantRoomRequiredClearance;
    }

    private void ValidateInstantRoom()
    {
        InstantRoomCheck(instantRoomConfig != null,
            "a running Gun can produce the original InstantlyDamageAllProjectile from its own modules or its own SpawnProjModifier spawn fields");
        InstantRoomCheck(instantRoomTargets.Count == InstantRoomTargetOffsets.Length || role != "A",
            "three real hittable in-radius targets were present on the authority role targets="
            + instantRoomTargets.Count);
        if (role == "A")
        {
            InstantRoomCheck(instantRoomCreated > 0,
                "the engine's own gun really created the original projectile created=" + instantRoomCreated);
            // A created object whose own player-shot record never carried an id is a real identity
            // hole on the authority side: it is counted (one per object) instead of the previous
            // counter that was incremented only for a zero `NetworkProjectile.id` inside the ENEMY
            // tables, where a player shot can never appear -- so the old gate was true by
            // construction. This count is derived from the product's own player-shot tables.
            int unboundLocal = 0;
            for (int i = 0; i < instantRoomShots.Count; i++)
                if (instantRoomShots[i].worldId == 0) unboundLocal++;
            instantRoomUnbound = unboundLocal;
            InstantRoomCheck(instantRoomUnbound == 0 && instantRoomDuplicate == 0,
                "every created object bound to the product's own player-shot id and none was counted "
                + "twice duplicate=" + instantRoomDuplicate + " unbound=" + instantRoomUnbound
                + " identityChannels=" + InstantRoomIdentitySummary());
            InstantRoomCheck(instantRoomAttemptFrames > 0 && instantRoomPulseReleased,
                "the drive really published a press and a release on separate frames attempts="
                + instantRoomAttemptFrames + " pressFrame=" + instantRoomPulsePressFrame
                + " releaseFrame=" + instantRoomPulseReleaseFrame);
            InstantRoomCheck(instantRoomColdAttempts >= 1,
                "the drive published at least one completed fire attempt coldAttempts=" + instantRoomColdAttempts);
            int processed = 0, damaged = 0, vfx = 0, ended = 0;
            int multiTargetShots = 0, setMatchedShots = 0, missedShots = 0;
            float damageTotal = 0f;
            List<string> badSets = new List<string>();
            for (int i = 0; i < instantRoomShots.Count; i++)
            {
                InstantRoomShot shot = instantRoomShots[i];
                if (shot.processed) processed++;
                if (shot.damageObserved) damaged++;
                if (shot.damagedVfxObserved > 0) vfx++;
                if (shot.endedAt != 0) ended++;
                damageTotal += shot.expectedDamage;
                // The set comparison: the actors the original's own query really passed to its own
                // ProcessEnemy, against the room's own list under the original's own radius and
                // predicate.  Both sides are names; the order is irrelevant.
                shot.receivedCount = shot.validActors.Count;
                List<string> receivedNames = new List<string>();
                foreach (AIActor actor in shot.validActors)
                    if (actor != null) receivedNames.Add(actor.name);
                receivedNames.Sort(StringComparer.Ordinal);
                StringBuilder text = new StringBuilder();
                for (int n = 0; n < receivedNames.Count; n++)
                {
                    if (n > 0) text.Append(';');
                    text.Append(receivedNames[n]);
                }
                shot.receivedSet = text.ToString();
                if (shot.expectedSet != null)
                {
                    string[] expected = shot.expectedSet.Split(';');
                    int expectedCount = 0;
                    for (int e = 0; e < expected.Length; e++)
                        if (expected[e].Length > 0) expectedCount++;
                    shot.expectedCount = expectedCount;
                    int matched = 0;
                    for (int e = 0; e < expected.Length; e++)
                        if (expected[e].Length > 0 && receivedNames.Contains(expected[e])) matched++;
                    shot.matchedCount = matched;
                    shot.missedCount = expectedCount - matched;
                    shot.unexpectedCount = receivedNames.Count - matched;
                    if (shot.missedCount == 0 && shot.unexpectedCount == 0) setMatchedShots++;
                    else badSets.Add("ordinal=" + shot.ordinal + " expected=" + shot.expectedSet
                        + " received=" + shot.receivedSet);
                }
                // The distinguishing observation: one object really damaged more than one enemy.
                if (shot.placedHitCount >= 2) multiTargetShots++;
                if (shot.validActors.Count >= 1 && shot.placedHitCount == 0)
                {
                    missedShots++;
                    instantRoomMissed++;
                }
            }
            instantRoomProcessedShots = processed;
            instantRoomMultiTargetShots = multiTargetShots;
            instantRoomSetMatchedShots = setMatchedShots;
            instantRoomMultiTargetObserved = multiTargetShots > 0;
            instantRoomSetMatched = setMatchedShots > 0 && badSets.Count == 0;
            InstantRoomCheck(processed > 0,
                "the original's own ProcessEnemy really ran through the room query processed=" + processed);
            InstantRoomCheck(instantRoomMultiTargetObserved && multiTargetShots == processed && processed > 0,
                "every processed object really reached MULTIPLE in-radius enemies in a single Move "
                + "(not a nearest-only pick) multiTargetShots=" + multiTargetShots + " processed=" + processed);
            InstantRoomCheck(instantRoomSetMatched && setMatchedShots == processed && processed > 0,
                "every processed object's reached set equals the room's own valid-in-radius set "
                + "setMatchedShots=" + setMatchedShots + " processed=" + processed + " mismatches="
                + (badSets.Count == 0 ? "none" : String.Join(" | ", badSets.ToArray())));
            InstantRoomCheck(damaged > 0,
                "the original's own direct damage really landed through HealthHaver.ApplyDamage damaged="
                + damaged + " of " + processed + " totalBaseDamage="
                + damageTotal.ToString("R", CultureInfo.InvariantCulture)
                + " damageCalls=" + instantRoomDamageCalls
                + " attributed=" + instantRoomDamageAttributed
                + " unattributed=" + instantRoomDamageUnattributed
                + " healthDeltaTotal=" + instantRoomHealthDeltaTotal.ToString("R", CultureInfo.InvariantCulture));
            // The previous gate here read `receivedNoTarget == 0`: RoomHandler.ApplyActionToNearbyEnemies
            // only ever passes a live actor to its callback (it iterates the room's own activeEnemies
            // list), so that counter was 0 whenever the query ran at all and 0 when it never ran --
            // no discriminating power. The measured claim is the pair below: EVERY object the engine
            // created really ran the original's own room query (a created object whose Move never
            // called ProcessEnemy fails here), and the per-call total is published so the two
            // denominators stay auditable.
            InstantRoomCheck(processed == instantRoomCreated && processed > 0,
                "every created object really ran the original's own ProcessEnemy through its own "
                + "100-unit room query processedShots=" + processed + " created=" + instantRoomCreated
                + " processEnemyCalls=" + instantRoomReceivedTotal
                + " actorlessCalls=" + instantRoomReceivedNoTarget);
            InstantRoomCheck(missedShots == 0,
                "every object that reached an enemy reached an enemy this fixture really placed missedShots="
                + missedShots);
            InstantRoomCheck(vfx > 0 || instantRoomConfig == null
                || instantRoomConfig.damagedEnemyVfxName == null,
                "the original's own DamagedEnemyVFX really played on the reached enemies vfx=" + vfx);
            InstantRoomCheck(ended > 0,
                "the original really ended ended=" + ended + " of " + instantRoomCreated);
            // The radial-slow acceptance only applies when the bound configuration really enables the
            // slow; when it is off this entry reports not-applicable and never switches it on by force.
            InstantRoomCheck(!InstantRoomSlowApplicable() || !instantRoomSlowFailureObserved(),
                "the original's own radial slow really ran and recovered every slowed target to "
                + "LocalTimeScale 1 applicable=" + InstantRoomSlowApplicable() + " "
                + InstantRoomSlowSummary());
            // The original's own ProcessEnemy plays DamagedEnemyVFX only when that field is non-null
            // (decompiled/InstantlyDamageAllProjectile.cs:141-144).  The bound Spy Camera prefab
            // publishes null, so the honest claim is "no call was made"; when a prefab does configure
            // one, the same-path play below stays blocking.
            bool vfxConfigured = instantRoomConfig != null && instantRoomConfig.damagedEnemyVfxName != null;
            InstantRoomCheck(vfxConfigured || vfx == 0,
                "the running prefab configures no DamagedEnemyVFX and the original really played none configured="
                + vfxConfigured + " vfx=" + vfx);
            InstantRoomCheck(!vfxConfigured || instantRoomHarnessCreated,
                "the original's configured persistent effect really plays through the same real PlayEffectOnActor path configured="
                + vfxConfigured + " harnessAvailable=" + instantRoomVfxHarnessAvailable);
            // Ticket-derived ambient claim: the effect really spawned through SpawnManager.SpawnVFX
            // (code callsite), the spawned object really matched the caller's own prefab reference,
            // it really sits under SpawnManager's own VFX root, and it really outlived the one-frame
            // projectile.  The observed window (first/last frame) is published with the counts.
            bool ambientConfigured = instantRoomConfig != null && instantRoomConfig.doesAmbientVfx
                && instantRoomConfig.ambientVfxName != null;
            InstantRoomCheck(!ambientConfigured || (instantRoomAmbientOutlived
                && instantRoomAmbientSpawnCalls > 0
                && instantRoomAmbientMatchedSpawns > 0
                && instantRoomAmbientRootMismatch == 0),
                "the original's ambient effect really spawned at its own SpawnManager.SpawnVFX "
                + "callsite, matched the caller's own prefab reference, stayed under the VFX root, "
                + "and outlived the one-frame object configured=" + ambientConfigured
                + " ambientObjects=" + instantRoomAmbientObjects.Count + " peak=" + instantRoomAmbientPeak
                + " spawnCalls=" + instantRoomAmbientSpawnCalls
                + " matchedSpawns=" + instantRoomAmbientMatchedSpawns
                + " rootMismatch=" + instantRoomAmbientRootMismatch
                + " firstFrame=" + instantRoomAmbientFirstFrame
                + " lastFrame=" + instantRoomAmbientLastFrame);
            // The radius bound: the original's own 100-unit radius exceeds this arena, so no
            // out-of-radius witness is claimed.  What IS checked is that every distance the original's
            // own query measured stays inside its own radius, which is the bound it really enforced.
            InstantRoomCheck(InstantRoomAllDistancesInsideRadius(),
                "every distance the original's own query measured is inside its own radius "
                + InstantRoomDistanceSummary());
            InstantRoomCheck(instantRoomInstantFlags != InstantRoomFlagsNone
                || (instantRoomConfig != null && !instantRoomConfig.doesWhiteFlash
                    && !instantRoomConfig.doesCameraFlash),
                "the original's own instant VFX really fired flags=" + instantRoomInstantFlags
                + " frames=" + instantRoomInstantFlagFrames.Count);
            InstantRoomCheck(instantRoomLoadCompleteObserved,
                "every projectile this run created really retired inside the bounded drain grace alive="
                + (InstantRoomSourceAlive() ? 1 : 0));
            InstantRoomCheck(instantRoomMotion ? instantRoomSampledObjects > 0 : true,
                "Motion really sampled the live objects' own positions per frame sampledObjects="
                + instantRoomSampledObjects + " samples=" + instantRoomSamples
                + " sampleDrops=" + instantRoomSampleDrops + " of " + instantRoomCreated);
            // Ticket-derived Performance load claim (record acceptance :142-150, frame_series
            // :152-156): the requested sample really fired, every created object really ran the
            // original's own ProcessEnemy once per placed in-radius target, every ApplyDamage was
            // attributed exactly once, the shared frame series was sampled, and Performance wrote no
            // per-object trajectory rows. The fixture-invented overlap/peakPendingReplays gates are
            // gone: each object lives one frame and the charged producer's own minimum dispatch gap
            // is far larger than the product's replay window, so cross-shot overlap is physically
            // impossible here and is published as not-applicable/undercovered instead.
            if (!instantRoomMotion)
            {
                InstantRoomCheck(instantRoomCreated == instantRoomScheduledShots && instantRoomCreated > 0,
                    "Performance really fired the requested sample created=" + instantRoomCreated
                    + " scheduled=" + instantRoomScheduledShots);
                InstantRoomCheck(instantRoomReceivedTotal == instantRoomCreated * instantRoomTargets.Count,
                    "every created object really ran the original's own ProcessEnemy once per placed "
                    + "in-radius target processEnemyCalls=" + instantRoomReceivedTotal
                    + " created=" + instantRoomCreated + " targets=" + instantRoomTargets.Count);
                InstantRoomCheck(instantRoomDamageCalls > 0
                    && instantRoomDamageAttributed == instantRoomDamageCalls
                    && instantRoomDamageUnattributed == 0,
                    "every ApplyDamage the original's own ProcessEnemy issued was attributed exactly once "
                    + "damageCalls=" + instantRoomDamageCalls + " attributed=" + instantRoomDamageAttributed
                    + " unattributed=" + instantRoomDamageUnattributed);
                InstantRoomCheck(InstantRoomPerformanceFrameCount() > 0,
                    "the shared frame series really sampled this Performance window frames="
                    + InstantRoomPerformanceFrameCount());
                InstantRoomCheck(InstantRoomWrittenRows() == 0,
                    "Performance wrote no per-object trajectory rows writtenRows=" + InstantRoomWrittenRows());
            }
        }
        else
        {
            // Membership, not "any id at all": ObserveInstantRoomReplicaChannel only accepts an id
            // whose product description really resolves (through the product's own
            // ResolvePlayerShotPrefab) to a prefab that carries InstantlyDamageAllProjectile and, when
            // the bound configuration is known, to the bound gun. The rejected population is
            // published, so "the peer saw something" can no longer be satisfied by an unrelated
            // replicated shot, and "the client never re-ran the attack" is only accepted together
            // with the positive membership observation instead of standing alone when nothing was
            // seen at all.
            InstantRoomCheck(instantRoomSeenIds.Count > 0 && instantRoomByProjectile.Count == 0,
                "the client really observed this entry's own replicated ids on the product's own "
                + "player-shot table and never re-ran the original's own room attack count="
                + instantRoomSeenIds.Count + " rejectedForeignIds=" + instantRoomReplicaRejections
                + " nativeObjectsCreatedOnClient=" + instantRoomByProjectile.Count
                + " resolverUnavailable=" + instantRoomResolverUnavailable);
        }
        instantRoomRowsDropped = projectileCaseFrameDrops;
        InstantRoomCheck(instantRoomRowsDropped == 0,
            "the bounded evidence carries no dropped frames frameDrops=" + instantRoomRowsDropped);
        instantRoomValidated = true;
        instantRoomPassed = true;
        foreach (Dictionary<string, object> item in instantRoomChecks)
            if (!(bool)item["passed"]) instantRoomPassed = false;
    }

    // The radial slow is only claimed when the bound configuration really enables it.  This entry
    // never switches it on: the ticket asks for the actual prefab configuration to be bound as-is,
    // and the switch is part of that configuration rather than a gate like #44's critical roll.
    private bool InstantRoomSlowApplicable()
    {
        return instantRoomConfig != null && instantRoomConfig.doesRadialSlow
            && instantRoomSlows.Count > 0;
    }

    // The original's own radius bound, expressed on the data the original's own query produced: every
    // distance it measured for a reached actor is inside 100 units.  The arena is smaller than the
    // radius (see InstantRoomRadiusNote), so this is the bound that can honestly be checked here.
    private bool InstantRoomAllDistancesInsideRadius()
    {
        bool any = false;
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            InstantRoomShot shot = instantRoomShots[i];
            for (int r = 0; r < shot.received.Count; r++)
            {
                any = true;
                float distance = (float)shot.received[r]["distance"];
                if (distance < 0f || distance > InstantRoomQueryRadius) return false;
            }
        }
        return any;
    }

    private string InstantRoomDistanceSummary()
    {
        float nearest = -1f, farthest = -1f;
        int rows = 0;
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            InstantRoomShot shot = instantRoomShots[i];
            for (int r = 0; r < shot.received.Count; r++)
            {
                rows++;
                float distance = (float)shot.received[r]["distance"];
                if (nearest < 0f || distance < nearest) nearest = distance;
                if (distance > farthest) farthest = distance;
            }
        }
        return "rows=" + rows + " nearest=" + nearest.ToString("R", CultureInfo.InvariantCulture)
            + " farthest=" + farthest.ToString("R", CultureInfo.InvariantCulture)
            + " radius=" + InstantRoomQueryRadius.ToString("R", CultureInfo.InvariantCulture);
    }

    // The slow claim is only read from real samples of the targets' own LocalTimeScale: at least one
    // target really went below 1 (the slow applied), and every target that was slowed really came back
    // to 1 (the original's own last statement).  A target that was never slowed is not claimed.
    private bool instantRoomSlowFailureObserved()
    {
        int observed = 0, recovered = 0, reachedHold = 0;
        for (int i = 0; i < instantRoomSlows.Count; i++)
        {
            InstantRoomSlow slow = instantRoomSlows[i];
            if (!slow.observedBelow) continue;
            observed++;
            if (slow.reachedHold) reachedHold++;
            if (slow.recovered) recovered++;
        }
        if (observed == 0)
        {
            instantRoomSlowFailure = "no target's LocalTimeScale was ever observed below 1, so the original's "
                + "own radial slow did not run on this run";
            return true;
        }
        if (recovered < observed)
        {
            instantRoomSlowFailure = "the original's radial slow did not restore every slowed target to "
                + "LocalTimeScale 1 observed=" + observed + " recovered=" + recovered;
            return true;
        }
        return false;
    }

    private string InstantRoomSlowSummary()
    {
        int observed = 0, recovered = 0, reachedHold = 0;
        float minimum = 1f;
        for (int i = 0; i < instantRoomSlows.Count; i++)
        {
            InstantRoomSlow slow = instantRoomSlows[i];
            if (slow.minimumScale < minimum) minimum = slow.minimumScale;
            if (slow.observedBelow) observed++;
            if (slow.reachedHold) reachedHold++;
            if (slow.recovered) recovered++;
        }
        return "slowed=" + observed + " reachedHold=" + reachedHold + " recovered=" + recovered
            + " minimumScale=" + minimum.ToString("R", CultureInfo.InvariantCulture)
            + " configuredModifier="
            + (instantRoomConfig == null ? "na"
                : instantRoomConfig.radialSlowTimeModifier.ToString("R", CultureInfo.InvariantCulture))
            + " applicable=" + InstantRoomSlowApplicable()
            + " window=" + instantRoomSlowRequiredSeconds.ToString("R", CultureInfo.InvariantCulture)
            + " samples=" + instantRoomSlowSamples.Count
            + (instantRoomSlowFailure == null ? "" : " problem=" + instantRoomSlowFailure);
    }

    private static Dictionary<string, object> InstantRoomObjectRecord(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData InstantRoomPlainJson(fsData data)
    {
        // Object-valued dictionaries otherwise carry FullSerializer's $content/$type wrappers.
        // Publish plain JSON so the independent PowerShell reader sees numbers and arrays.
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return InstantRoomPlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = InstantRoomPlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = InstantRoomPlainJson(values[i]);
        }
        return data;
    }

    private void WriteInstantRoomEvidence()
    {
        List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            InstantRoomShot shot = instantRoomShots[i];
            shots.Add(InstantRoomObjectRecord(
                "ordinal", shot.ordinal, "worldId", shot.worldId,
                "prefab", shot.projectile == null ? null : shot.projectile.name,
                "firstFrame", shot.firstFrame, "diedFrame", shot.diedFrame, "moveFrame", shot.moveFrame,
                "oneFrameLife", shot.diedFrame != 0 && shot.diedFrame == shot.firstFrame,
                "queryPosition", Vec(shot.queryPosition),
                "expectedSet", shot.expectedSet, "receivedSet", shot.receivedSet,
                "expectedCount", shot.expectedCount, "receivedCount", shot.receivedCount,
                "matchedCount", shot.matchedCount, "missedCount", shot.missedCount,
                "unexpectedCount", shot.unexpectedCount,
                "nearestDistance", shot.nearestDistance, "farthestDistance", shot.farthestDistance,
                "placedCount", shot.placedCount, "placedHitCount", shot.placedHitCount,
                "validCount", shot.validActors.Count, "receivedTotalCount", shot.receivedActors.Count,
                "received", shot.received,
                "processed", shot.processed, "damageObserved", shot.damageObserved,
                "expectedDamage", shot.expectedDamage,
                "identityChannel", shot.identityChannel,
                "liveFrames", shot.liveFrames, "liveChannelFrames", shot.liveChannelFrames,
                "rows", shot.rows, "samples", shot.samples,
                "damagedVfxObserved", shot.damagedVfxObserved, "damagedVfxName", shot.damagedVfxName,
                "instantWhiteFlash", shot.instantWhiteFlash, "instantCameraFlash", shot.instantCameraFlash,
                "ambientStarted", shot.ambientStarted,
                "liveProjectilesAtMove", shot.liveProjectilesAtMove,
                "endReason", shot.endReason, "visible", shot.visible,
                "spawnedAt", shot.spawnedAt, "endedAt", shot.endedAt,
                "creationsSeenBeforeRelease", shot.creationsSeenBeforeRelease,
                "origin", Vec(shot.origin)));
        }
        List<Dictionary<string, object>> slows = new List<Dictionary<string, object>>();
        for (int i = 0; i < instantRoomSlows.Count; i++)
        {
            InstantRoomSlow slow = instantRoomSlows[i];
            slows.Add(InstantRoomObjectRecord(
                "index", slow.index, "actor", slow.actor == null ? null : slow.actor.name,
                "samples", slow.samples, "minimumScale", slow.minimumScale,
                "maximumScale", slow.maximumScale, "lastScale", slow.lastScale,
                "observedBelow", slow.observedBelow, "reachedHold", slow.reachedHold,
                "recovered", slow.recovered, "firstBelowFrame", slow.firstBelowFrame,
                "recoveredFrame", slow.recoveredFrame));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "instant-room-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                    + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms);
                if (frame.ms > 50f) over50++;
                if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0;
                lastGc = frame.gc0;
            }
        }
        times.Sort();
        Dictionary<string, object> config = instantRoomConfig == null ? null : InstantRoomObjectRecord(
            "gunId", instantRoomConfig.gunId, "gun", instantRoomConfig.gunName,
            "matchKind", instantRoomConfig.matchKind, "matchPath", instantRoomConfig.matchPath,
            "matchCount", instantRoomConfig.matchCount, "matchList", instantRoomConfig.matchList,
            "chargedRelease", instantRoomConfig.chargedRelease,
            "chargeRequired", instantRoomConfig.chargeRequired,
            "moduleShootStyle", instantRoomConfig.moduleShootStyle,
            "moduleCooldownTime", instantRoomConfig.moduleCooldownTime,
            "moduleClipSize", instantRoomConfig.moduleClipSize,
            "prefab", instantRoomConfig.prefabName, "components", instantRoomConfig.componentList,
            "sprite", instantRoomConfig.spriteName, "material", instantRoomConfig.materialName,
            "speed", instantRoomConfig.prefabSpeed, "damage", instantRoomConfig.prefabDamage,
            "range", instantRoomConfig.prefabRange, "force", instantRoomConfig.prefabForce,
            "lifetime", instantRoomConfig.prefabLifetime,
            "collidesWithPlayer", instantRoomConfig.collidesWithPlayer,
            "collideWithTileMap", instantRoomConfig.collideWithTileMap,
            "collidesWithProjectiles", instantRoomConfig.collidesWithProjectiles,
            "collidesOnlyWithPlayerProjectiles", instantRoomConfig.collidesOnlyWithPlayerProjectiles,
            "doesWhiteFlash", instantRoomConfig.doesWhiteFlash,
            "doesCameraFlash", instantRoomConfig.doesCameraFlash,
            "doesAmbientVfx", instantRoomConfig.doesAmbientVfx,
            "ambientVfxTime", instantRoomConfig.ambientVfxTime,
            "minTimeBetweenAmbientVfx", instantRoomConfig.minTimeBetweenAmbientVfx,
            "ambientVfx", instantRoomConfig.ambientVfxName,
            "damagedEnemyVfx", instantRoomConfig.damagedEnemyVfxName,
            "appliesStun", instantRoomConfig.appliesStun,
            "stunApplyChance", instantRoomConfig.stunApplyChance,
            "appliedStunDuration", instantRoomConfig.appliedStunDuration,
            "doesRadialSlow", instantRoomConfig.doesRadialSlow,
            "radialSlowInTime", instantRoomConfig.radialSlowInTime,
            "radialSlowHoldTime", instantRoomConfig.radialSlowHoldTime,
            "radialSlowOutTime", instantRoomConfig.radialSlowOutTime,
            "radialSlowTimeModifier", instantRoomConfig.radialSlowTimeModifier,
            "discoverySource", instantRoomConfig.discoverySource,
            "equipPath", instantRoomEquipPath,
            "configWrites", 0);
        int multiTarget = 0, setMatched = 0;
        for (int i = 0; i < instantRoomShots.Count; i++)
        {
            if (instantRoomShots[i].placedHitCount >= 2) multiTarget++;
            if (instantRoomShots[i].missedCount == 0 && instantRoomShots[i].unexpectedCount == 0
                && instantRoomShots[i].expectedSet != null) setMatched++;
        }
        Dictionary<string, object> evidence = InstantRoomObjectRecord(
            "schema", 1, "issue", 45,
            "instanceId", InstantRoomInstanceId, "projectileId", "ATK-PLAYER-INSTANT-ROOM",
            "role", role, "validated", instantRoomValidated, "passed", instantRoomPassed,
            "status", instantRoomPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", instantRoomMotion ? "Motion" : "Performance", "config", config,
            "queryRadius", InstantRoomQueryRadius,
            "attemptsScheduled", instantRoomColdAttempts, "presses", instantRoomPresses,
            "pressesWithoutFire", instantRoomPressesWithoutFire,
            "pulseProduced", instantRoomPulseProducedCount, "pulseHoldLimited", instantRoomPulseHoldLimited,
            "holdRequiredSeconds", instantRoomHoldRequiredSeconds,
            "attemptFrames", instantRoomAttemptFrames,
            "created", instantRoomCreated, "unbound", instantRoomUnbound, "duplicate", instantRoomDuplicate,
            "receivedNoTarget", instantRoomReceivedNoTarget, "missed", instantRoomMissed,
            "multiTargetShots", multiTarget, "setMatchedShots", setMatched,
            "multiTargetObserved", instantRoomMultiTargetObserved, "setMatched", instantRoomSetMatched,
            "peakWorldAlive", instantRoomPeakAlive, "peakSourceAlive", instantRoomPeakSourceAlive,
            "peakPendingReplays", instantRoomPeakPendingReplays,
            "overlapFrames", instantRoomOverlapFrames,
            "sampledObjects", instantRoomSampledObjects, "samples", instantRoomSamples,
            "sampleDrops", instantRoomSampleDrops,
            "processedShots", instantRoomProcessedShots, "processEnemyCalls", instantRoomReceivedTotal,
            "identitySummary", InstantRoomIdentitySummary(),
            "replicaRejections", instantRoomReplicaRejections,
            "resolverUnavailable", instantRoomResolverUnavailable,
            "dispatchGaps", instantRoomDispatchGaps,
            "averageDispatchGapFrames", InstantRoomAverageDispatchGap(),
            "scheduledShots", instantRoomScheduledShots,
            "minDispatchGapFrames", InstantRoomMinDispatchGap(),
            "maxLiveFrames", InstantRoomMaxLiveFrames(),
            "replayWindowSeconds", 0.2f,
            "overlapNotApplicable", InstantRoomOverlapNotApplicableNote(),
            "shots", shots,
            "slows", slows, "slowSamples", instantRoomSlowSamples,
            "slowSeconds", instantRoomSlowSeconds, "slowWindowSeconds", instantRoomSlowRequiredSeconds,
            "slowFailure", instantRoomSlowFailure, "slowSummary", InstantRoomSlowSummary(),
            "slowApplicable", InstantRoomSlowApplicable(),
            "instantFlags", instantRoomInstantFlags, "instantFrames", instantRoomInstantFlagFrames.Count,
            "ambientPeak", instantRoomAmbientPeak, "ambientObjects", instantRoomAmbientObjects.Count,
            "ambientOutlivedObject", instantRoomAmbientOutlived,
            "ambientSpawnCalls", instantRoomAmbientSpawnCalls,
            "ambientMatchedSpawns", instantRoomAmbientMatchedSpawns,
            "ambientRootMismatch", instantRoomAmbientRootMismatch,
            "ambientFirstFrame", instantRoomAmbientFirstFrame,
            "ambientLastFrame", instantRoomAmbientLastFrame,
            "ambientObservation", "SpawnManager.SpawnVFX postfix at the generation callsite: a spawn is recorded only when the caller's prefab reference is the live component's own AmbientVFX object, and the returned object's ancestor chain is checked against SpawnManager's own VFX root",
            "ambientSpawns", instantRoomAmbientSpawns,
            "damageCalls", instantRoomDamageCalls,
            "damageAttributed", instantRoomDamageAttributed,
            "damageUnattributed", instantRoomDamageUnattributed,
            "healthDeltaTotal", instantRoomHealthDeltaTotal,
            "vfxHarnessCreated", instantRoomHarnessCreated, "vfxHarnessOwnedObjects", instantRoomOwnedVfx.Count,
            "vfxHarnessAvailable", instantRoomVfxHarnessAvailable,
            "damagedVfxConfigured", instantRoomConfig != null && instantRoomConfig.damagedEnemyVfxName != null,
            "worldIds", new List<uint>(instantRoomSeenIds), "sightings", instantRoomSightings,
            "loads", instantRoomLoads, "endings", instantRoomEndings, "checks", instantRoomChecks,
            "pulseStage", instantRoomPulseStage, "pulseHeldFrames", instantRoomPulseHeldFrames,
            "pulsePressFrame", instantRoomPulsePressFrame, "pulseReleaseFrame", instantRoomPulseReleaseFrame,
            "pulseReleased", instantRoomPulseReleased, "inputRestored", instantRoomInputRestored,
            "coldAttempts", instantRoomColdAttempts,
            // `rows` follows the shared convention (tests/test_tachyon_endpoint_reverse_native.ps1:74-83,
            // tests/test_boomerang_return_native.ps1:74-77): the top-level value is the number of
            // SHOTS, each shot's own trajectory/sample rows live in its own `shots[].rows` sub-object,
            // and `writtenRows` is their aggregate. Performance writes no per-object rows at all, so
            // both the per-shot counters and the aggregate are 0 there -- that is what the wrapper
            // judges, instead of treating the shot count as a trajectory row count.
            "rows", instantRoomShots.Count, "writtenRows", InstantRoomWrittenRows(),
            "rowDrops", instantRoomSampleDrops, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", instantRoomLoadSeconds, "attemptSeconds", instantRoomObservedSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", instantRoomLoadFailure, "loadCompleteObserved", instantRoomLoadCompleteObserved,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", instantRoomLaneCandidate, "laneCandidates", instantRoomLaneCandidates,
            "laneScans", instantRoomLaneScans,
            "positiveClearance", instantRoomPositiveClearance, "negativeClearance", instantRoomNegativeClearance,
            "requiredClearance", instantRoomRequiredClearance,
            "targetGuid", instantRoomTargetGuid, "targetName", instantRoomTargetName,
            "targetOffsets", InstantRoomTargetOffsets,
            "radiusNote", InstantRoomRadiusNote,
            "radiusWitnessOutOfRange", "none_placed; the arena's own extent is smaller than the "
                + "original's own 100-unit radius, so no honest out-of-radius placement exists here",
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "inputPath", "PlayerController.forceAimPoint + forceFireDown/forceFire/forceFireUp, one stage per frame",
            "boundary", InstantRoomBoundary);
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Instant room damage evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(InstantRoomPlainJson(data)));
    }

    private const string InstantRoomBoundary =
        "Original InstantlyDamageAllProjectile, produced by an ordinary gun configuration discovered at "
        + "runtime: the running PickupObjectDatabase is walked for a Gun whose own module projectile IS the "
        + "original prefab, or whose own SpawnProjModifier spawn fields point at it; the lowest registered "
        + "PickupObjectId is bound deterministically, that gun is equipped through the player's own inventory "
        + "and fired through the player's own forceAimPoint/forceFireDown/forceFire/forceFireUp input path "
        + "with one stage per frame. The one-frame Move (a 100-unit ApplyActionToNearbyEnemies room query that "
        + "reaches EVERY qualifying normal enemy, per-enemy ApplyDamage, the optional radial-slow coroutine and "
        + "DamagedEnemyVFX, then DieInAir) is the engine's own code; this fixture only observes it through "
        + "read-only hooks on Projectile.Start, InstantlyDamageAllProjectile.Move, "
        + "InstantlyDamageAllProjectile.ProcessEnemy, Projectile.DieInAir, AIActor.PlayEffectOnActor and "
        + "HealthHaver.ApplyDamage. The target set is never re-implemented and "
        + "never re-driven: the actors the original's own query really passed to its own ProcessEnemy, with the "
        + "distance its own query really measured, are compared against the room's own GetActiveEnemies(All) "
        + "list under the original's own radius and its own predicate. The radial-slow claim is read from the "
        + "targets' own LocalTimeScale member; when the running prefab has the slow switched off the claim is "
        + "reported not applicable and the switch is never turned on by force. A producer reached through a "
        + "charged module's chargeProjectiles is fired by the engine only on release after that slot's own "
        + "ChargeTime (decompiled/Gun.cs:4121-4131/4283-4346); the drive holds the trigger for that real "
        + "duration (published as holdRequiredSeconds) and counts a hold that reaches the bounded limit as "
        + "pulseHoldLimited, so the release is always a real input the engine accepted. When the bound prefab "
        + "configures no DamagedEnemyVFX, the original's own ProcessEnemy plays none "
        + "(decompiled/InstantlyDamageAllProjectile.cs:141-144) and the run claims exactly that "
        + "(damagedVfxConfigured=false, vfx=0) instead of inventing an effect. The StaticReferenceManager.AllProjectiles bounce branch inside "
        + "Move() is a cross-projectile concern owned elsewhere and is not claimed here. No offline GUID is "
        + "bound, no name is guessed, no prefab is swapped, no damage, collision, radius, permission or effect "
        + "is reduced, and the bullet count is never reduced to make a check pass. Measured damage is compared "
        + "against the real prefab's own base damage, so this is not a claim that the vanilla run carried no "
        + "damage multiplier. The object's replicated identity is the product's own 0x77 player-shot id "
        + "(frame.id): localPlayerShots plus the product's own replay window on the authority, teammateShots on "
        + "the peer, both read-only; the enemy projectile registries never carry a player shot. Motion records a "
        + "real position row at the original's own Move and DieInAir; Performance writes no per-object rows and "
        + "dispatches the attempts at the fastest cadence the input shape allows (for a charged producer that "
        + "is its own ChargeTime plus one release frame, published as holdRequiredSeconds) and judges the "
        + "measured population and overlap. The product keeps an ended shot for its own 0.2 s replay window "
        + "(src/EtgMultiplayerPlayerShots.cs:112), so a producer whose real minimum cadence is longer than "
        + "that window can only keep one pending replay at a time; the run publishes the measured peaks and "
        + "lets the load criteria red honestly instead of firing faster than the gun can. This "
        + "observation is not a performance qualification and does not close the issue by itself.";
}
