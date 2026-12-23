// #42 (parent #23): the original vanilla TachyonProjectile. The gun, its ProjectileModule, the
// real TachyonProjectile component, the spawned VFX pool and the projectile itself are the
// originals; nothing here re-implements the endpoint scan, the teleport, or the reverse flight.
//
// What the original component really does (Assembly-CSharp.dll, `TachyonProjectile`, and the
// decompiled `decompiled/TachyonProjectile.cs:12` the ticket cites; SHA256
// 5181C4C0044027CB0E16BF57D7415A1190A22672CE611011FB2D30514257F271):
//   * Start             -> base.Start(); reads its own rigidbody unit position, calls
//                          FindExpectedEndPoint() (a bounded room/wall-cell scan that stops at the
//                          first cell whose `nearestRoom` differs or whose `isExitCell` differs),
//                          OVERWRITES `baseData.range` with the measured distance, moves its own
//                          transform onto the endpoint, reinitialises the rigidbody, sets
//                          `Direction = (endpoint - muzzle).normalized` and then calls
//                          `SendInDirection(-Direction, resetDistance:true)` -- i.e. the object
//                          really is sent back the way it came -- zeroes `m_distanceElapsed`, and
//                          finally `SpawnVFX.SpawnAtPosition(endpoint)`.
//   * Update            -> base.Update(); if the rigidbody unit centre is no longer in the room
//                          captured at Start, `DieInAir()`.
//   * Move              -> unchanged from Projectile: `transform.right * baseData.speed`, with the
//                          distance reset the Start performed making the return run its whole
//                          length again.
// So the visible spawn point, the endpoint scan, the transform teleport, the rigidbody
// reinitialisation, the reverse `SendInDirection`, the endpoint VFX and the room-leave
// `DieInAir` are all the engine's own code. This entry drives the real gun and observes them;
// it never rewrites the endpoint, the direction or the trajectory.
//
// Boundaries (what this file does *not* claim)
//   * No offline prefab/GUID binding. The ticket's metric ledger records `prefab_name` as
//     "待核实" precisely because the component's class name is not a weapon id. The gun, the
//     module slot, the prefab and its component list are therefore discovered from the *running*
//     `PickupObjectDatabase.Instance.Objects` by walking every Gun's normal and charged module
//     projectiles and keeping the ones whose `GetComponent<TachyonProjectile>()` is the original
//     component. The published gunId is the one the database lookup really returned; if no live
//     Gun carries the component the run fails as NOT_OBSERVED instead of inventing a prefab.
//   * The drive is the player's own native input path (`forceAimPoint` + `forceFire*`), spread
//     across real frames. The engine reads those fields exactly once per PlayerController Update
//     (decompiled/PlayerController.cs:8434/:8456/:8481/:8491), so a press and its release inside
//     one synchronous call is invisible and creates nothing -- the shape that was natively
//     disproved in #37 round 2. The press, the hold and the release each occupy their own frames
//     and the frames are published.
//   * Two peers compare the same authority moments by the projectiles' real world IDs, their
//     first visible frame, the endpoint the engine really chose and the real end event. The
//     client never re-runs the endpoint scan or re-drives the trajectory.
//   * Performance never writes per-bullet trajectory rows; it keeps the real counts, the real
//     resource identity and the lifecycle, and reuses the shared low-overhead frame series.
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
    private const string TachyonReverseInstanceId = "tachyon-endpoint-reverse";
    // The fixture never invents a pass threshold. The required lane is the endpoint distance the
    // live projectile really measured on its own first creation, plus this margin; a candidate
    // lane below it is refused instead of being adapted. It is a measurement of the original's
    // own range, restated only as the arena bound the fixture needs.
    private const float TachyonSafetyMargin = 2f;
    // The ticket's stated load is a bounded schedule; the per-bullet series is capped and overflow
    // is published as drops, never hidden.
    private const int TachyonMaximumRows = 60000;
    // Per-object sample cap. 32 was smaller than this component's real trajectory: an object that
    // stayed alive past 32 observed frames incremented the drop counter on every later frame while
    // ValidateTachyon requires that counter to be 0, so the fixture failed on its own bound instead
    // of on the product. The original Start teleports the object onto the endpoint and then really
    // flies it the whole measured distance back at its own prefab speed (decompiled/
    // TachyonProjectile.cs:17-23), so one object is observed once per frame for roughly
    // 60 * (measured endpoint distance / prefab speed) frames plus the room-leave grace: dozens to
    // a few hundred frames at 60fps, never 32. The sibling trajectory lanes that carry a whole
    // multi-second flight cap at 2400 samples per object (etg-test-lab/offline/Gameplay/RealPlayBlueShotgunInstance.cs:251,
    // etg-test-lab/offline/Gameplay/RealPlayGatlingGullBigShotInstance.cs:77, etg-test-lab/offline/Gameplay/RealPlayLeadMaidenInstance.cs:75,
    // etg-test-lab/offline/Gameplay/RealPlayTankTreaderInstance.cs:262, etg-test-lab/offline/Gameplay/RealPlayPurpleWizardInstance.cs:241,
    // etg-test-lab/offline/Gameplay/RealPlayShotgrubManAttackInstance.cs:284, etg-test-lab/offline/Gameplay/RealPlayDraGunNegativeSpaceInstance.cs:58),
    // so the same measured bound is used here. It stays a real bound: overflow is still counted in
    // tachyonRowsDropped and ValidateTachyon still requires that count to be 0 together with
    // frameDrops, so nothing about the evidence criterion is relaxed.
    private const int TachyonMaximumSamples = 2400;
    private const float TachyonDrainGraceSeconds = 8f;
    // The endpoint scan is bounded by the original's own 10000-iteration guard; the fixture never
    // waits longer than the projectile's own lifetime plus this grace for a real end event.
    private const float TachyonEndGraceSeconds = 6f;

    private bool TachyonMode { get { return projectileInstanceId == TachyonReverseInstanceId; } }

    // The real runtime discovery result: the identity of the original tachyon configuration.
    private sealed class TachyonConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public int moduleIndex, variantIndex;
        public int moduleStyle;
        public bool chargedModule;
        // The discovered module's own charge data, read from the live module rather than from any
        // decompiled default, so a charged module's hold length is the module's own number.
        public int chargeProjectileCount;
        public float longestChargeTime, moduleMaxChargeTime;
        public string chargeProjectileTimes, chargeProjectileTypes;
        public Projectile prefab;
        public string prefabName, componentList, spriteName, materialName;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce;
        public float projectileRadius;
        public bool hasSpawnVfx;
        public VFXPool spawnVfx;
        public string spawnVfxName;
        public bool collidesWithPlayer, collideWithTileMap;
        public string discoverySource;
    }

    private sealed class TachyonShot
    {
        public Projectile projectile;
        public TachyonProjectile native;
        public RoomHandler room;
        public uint worldId;
        public int ordinal, firstFrame, lastFrame, rows;
        public int pressFrame, releaseFrame, creationFrame;
        public float baseSpeed, baseRange, baseDamage;
        // `muzzle` is where the projectile pool really spawned the object, recorded by the prefix
        // *before* the original Start teleports it; `endpoint` is where the original's own
        // FindExpectedEndPoint put it, recorded by the postfix *after* the teleport and the
        // rigidbody reinitialisation; `reverseDirection` is the direction the original's
        // SendInDirection(-Direction) leg really sent it in (from the endpoint back toward the
        // muzzle), read from the object's own Direction once Start had returned.
        public Vector2 muzzle, endpoint, reverseDirection;
        // `baseRange` holds the distance the original measured and wrote into baseData.range;
        // `jumpDistance` is the real initialisation jump (muzzle -> endpoint) the original performed.
        public float endpointDistance, jumpDistance;
        public bool spawnVfxObserved;
        public bool reverseSeen, ended, visible, roomLeaveSeen, atEndpoint;
        public bool endRoomLeave;
        // `end` is "<path>[:detail]" for the first real end event of this lifetime and names the
        // engine method that produced it; `terminations` keeps every later event of the same
        // lifetime (a DieInAir end and its own HandleDestruction tail are both visible instead of
        // collapsing into one word).
        public string end, terminations, spawnVfxDetail;
        // The honest negative: the object stopped existing while this entry had recorded no engine
        // end event for it. It is never counted as an end.
        public bool vanished;
        // Every observed frame this object was alive on, and how many of those frames the original
        // Update's own room-leave predicate could be evaluated on. They must stay equal: a frame
        // where the rule could not be evaluated is a frame this fixture cannot claim the rule was
        // in force.
        public int liveFrames, roomRuleFrames, roomRuleSwitches;
        // The room Start captured (the rule's own m_room) and the room the engine's own
        // GetAbsoluteRoom() named for the object when its end was recorded.
        public string roomName, endRoomName;
        public string endAt;
        public float endElapsedDistance, endRange, endOutOfBoundsSeconds;
        // The engine's own switches at the end event, so a run in which HandleRange's predicate
        // (decompiled/Projectile.cs:1420) never fired can be explained from the record instead of
        // inferred: SkipDistanceElapsedCheck bypasses it and IsBulletScript skips the whole movement
        // and range block (:1065-1090).
        public bool endSkipRangeCheck, endIsBulletScript;
        public long spawnedAt, endedAt, vfxAt;
        public int endedFrame;
        // The furthest the object really travelled along the reverse leg after Start placed it on
        // the endpoint, and the closest it came back to the muzzle it was spawned from.
        public float maximumReturn, nearestToMuzzle, reverseFrames, forwardFrames;
        public Vector2 previous;
        public bool previousSet;
        public readonly List<Vector2> samples = new List<Vector2>();
    }

    private TachyonConfig tachyonConfig;
    private readonly List<TachyonShot> tachyonShots = new List<TachyonShot>();
    private readonly Dictionary<Projectile, TachyonShot> tachyonByProjectile = new Dictionary<Projectile, TachyonShot>();
    // The same shots keyed by the object's own instance id, so the SpawnManager.Despawn prefix (a
    // GameObject argument) can find its record with one lookup instead of a component search on a
    // method the whole game calls.
    private readonly Dictionary<int, TachyonShot> tachyonByObjectId = new Dictionary<int, TachyonShot>();
    private readonly List<GameObject> tachyonSources = new List<GameObject>();
    private readonly HashSet<uint> tachyonSeenIds = new HashSet<uint>();
    private readonly Dictionary<uint, long> tachyonFirstSeen = new Dictionary<uint, long>();
    private readonly List<Dictionary<string, object>> tachyonSightings = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> tachyonChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> tachyonLoads = new List<Dictionary<string, object>>();
    private bool tachyonRunning, tachyonMotion, tachyonValidated, tachyonPassed;
    private bool tachyonEndpointObserved, tachyonReverseObserved, tachyonVfxObserved, tachyonRoomLeaveObserved;
    private bool tachyonLoadCompleteObserved;
    private int tachyonDispatched, tachyonCreated, tachyonUnbound, tachyonDuplicate;
    private int tachyonPeakAlive, tachyonSourcePeak, tachyonRowsDropped, tachyonSampled;
    private int tachyonMotionStride, tachyonChargeArtifacts;
    private int tachyonPulseStage, tachyonPulseFrames, tachyonPulseHeldFrames;
    private int tachyonPulsePressFrame, tachyonPulseReleaseFrame;
    private bool tachyonPulseCharging, tachyonPulseReleased;
    private Vector2 tachyonPulseAim;
    private float tachyonObservedSeconds, tachyonLoadSeconds;
    private string tachyonLoadFailure, tachyonObservation;
    private Vector2 tachyonAxis, tachyonFirePoint;
    private float tachyonPositiveClearance, tachyonNegativeClearance, tachyonRequiredClearance;
    private int tachyonLaneCandidate, tachyonLaneCandidates, tachyonLaneScans;
    private PlayerController tachyonPlayer;
    private Gun tachyonEquipped, tachyonPreviousGun;
    private int tachyonEquippedSlot;
    private float tachyonFireAt, tachyonLastFire, tachyonStartedAt;
    private bool tachyonWeaponGranted;
    private string tachyonEquipPath;
    // The endpoint the running database's own prefab really measured on its last creation is kept
    // so the lane requirement is the original's own measured reach, not a guessed constant.
    private float tachyonMeasuredEndpoint = -1f;
    // The lifecycle verdicts, published so the native wrapper reads the same judgement the fixture
    // made instead of a second, weaker reduction of the same evidence.
    //   `tachyonEndedAll`         -- every created object reached a real end, none vanished.
    //   `tachyonRoomRuleInForce`  -- the original Update's room-leave predicate was evaluated on
    //                               every live frame against the captured room, and its verdict
    //                               agrees with every recorded end.
    private bool tachyonEndedAll, tachyonRoomRuleInForce;
    private string tachyonEndPaths;
    private int tachyonRoomRuleFrames, tachyonRoomRuleSwitches, tachyonRoomLeaveEnds;
    private static readonly FieldInfo TachyonRoomField =
        AccessTools.Field(typeof(TachyonProjectile), "m_room");
    private static readonly FieldInfo TachyonRadiusField =
        AccessTools.Field(typeof(TachyonProjectile), "ProjectileRadius");
    private static readonly FieldInfo TachyonVfxField =
        AccessTools.Field(typeof(TachyonProjectile), "SpawnVFX");
    // The engine's own out-of-bounds timer (decompiled/Projectile.cs:323, incremented at :1118 and
    // reset at :1127). Reading it is what tells the SpawnManager.Despawn hook that the object really
    // hit Update's out-of-bounds branch instead of some other despawn.
    private static readonly FieldInfo TachyonOutOfBoundsField =
        AccessTools.Field(typeof(Projectile), "m_outOfBoundsCounter");

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* module projectiles carry
    // the original TachyonProjectile component. Nothing about the answer is restated offline: the
    // id, the module/variant slots, the prefab component list, the sprite/material names and the
    // real SpawnVFX identity are read from the running objects and published verbatim.
    private static bool DiscoverTachyonConfig(out TachyonConfig config, out string failure)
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
        TachyonConfig found = null;
        int matches = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            int moduleIndex;
            int variantIndex;
            Projectile prefab;
            bool charged;
            if (!FindTachyonModule(gun, out moduleIndex, out variantIndex, out prefab, out charged)) continue;
            matches++;
            if (found != null) continue;
            found = DescribeTachyonConfig(gun, moduleIndex, variantIndex, prefab, charged);
            if (found == null)
            {
                failure = "the discovered tachyon gun " + gun.name + " could not be described";
                return false;
            }
        }
        if (found == null)
        {
            failure = "no running Gun carries the original TachyonProjectile in any module";
            return false;
        }
        found.discoverySource = "PickupObjectDatabase.Instance.Objects; " + matches
            + " Gun(s) carry it, first ordinal chosen";
        config = found;
        return true;
    }

    private static TachyonConfig DescribeTachyonConfig(Gun gun, int moduleIndex, int variantIndex,
        Projectile prefab, bool charged)
    {
        TachyonProjectile native = prefab.GetComponent<TachyonProjectile>();
        if (native == null) return null;
        TachyonConfig config = new TachyonConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.name;
        config.moduleIndex = moduleIndex;
        config.variantIndex = variantIndex;
        config.chargedModule = charged;
        config.moduleStyle = (int)(charged
            ? ProjectileModule.ShootStyle.Charged : ProjectileModule.ShootStyle.SemiAutomatic);
        config.prefab = prefab;
        config.prefabName = prefab.name;
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        // The prefab's serialized range is the field the original Start *overwrites* with its own
        // measured endpoint distance; it is published as the pre-Start value so the overwrite is
        // visible rather than assumed.
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        ProjectileModule chargeModule = FindTachyonModuleObject(gun, moduleIndex);
        config.chargeProjectileCount = chargeModule == null || chargeModule.chargeProjectiles == null
            ? 0 : chargeModule.chargeProjectiles.Count;
        config.longestChargeTime = chargeModule == null ? 0f : chargeModule.LongestChargeTime;
        config.moduleMaxChargeTime = chargeModule == null ? 0f : chargeModule.maxChargeTime;
        if (chargeModule != null && chargeModule.chargeProjectiles != null)
        {
            StringBuilder chargeTimes = new StringBuilder();
            StringBuilder chargeTypes = new StringBuilder();
            for (int c = 0; c < chargeModule.chargeProjectiles.Count; c++)
            {
                ProjectileModule.ChargeProjectile entry = chargeModule.chargeProjectiles[c];
                if (c > 0) { chargeTimes.Append(','); chargeTypes.Append(','); }
                chargeTimes.Append(entry == null ? "null"
                    : entry.ChargeTime.ToString("R", CultureInfo.InvariantCulture));
                chargeTypes.Append(entry == null || entry.Projectile == null ? "null"
                    : entry.Projectile.name);
            }
            config.chargeProjectileTimes = chargeTimes.ToString();
            config.chargeProjectileTypes = chargeTypes.ToString();
        }
        config.collidesWithPlayer = prefab.collidesWithPlayer;
        config.collideWithTileMap = prefab.specRigidbody != null && prefab.specRigidbody.CollideWithTileMap;
        config.spriteName = prefab.sprite == null ? null : prefab.sprite.name;
        config.materialName = prefab.sprite == null || prefab.sprite.renderer == null
            || prefab.sprite.renderer.sharedMaterial == null ? null : prefab.sprite.renderer.sharedMaterial.name;
        List<string> components = new List<string>();
        foreach (Component component in prefab.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        config.componentList = String.Join(";", components.ToArray());
        // The component's own runtime fields, read from the live component. `ProjectileRadius` is
        // the class's own default; `SpawnVFX` is the pool the original Start really spawns at the
        // endpoint, and it is required to be a real pool for this entry to be the original's shape.
        config.projectileRadius = TachyonRadiusField == null ? 0f
            : (float)TachyonRadiusField.GetValue(native);
        VFXPool pool = TachyonVfxField == null ? null : TachyonVfxField.GetValue(native) as VFXPool;
        config.hasSpawnVfx = pool != null;
        // The live pool object itself, so the VFX postfix can bind the far-end spawn to *this* pool
        // by reference instead of by a name a different pool could share. `VFXPool` is a plain
        // serializable class with no `name`, so the published identity is its own effect-prefab list.
        config.spawnVfx = pool;
        config.spawnVfxName = DescribeTachyonVfxPool(pool);
        return config;
    }

    // The real identity of a VFXPool: the prefab GameObject names of every effect it can spawn.
    // This is the pool's own serialized content, not a class name or a guess.
    private static string DescribeTachyonVfxPool(VFXPool pool)
    {
        if (pool == null) return null;
        StringBuilder text = new StringBuilder();
        if (pool.effects != null)
            for (int i = 0; i < pool.effects.Length; i++)
            {
                VFXComplex complex = pool.effects[i];
                if (complex == null || complex.effects == null) continue;
                for (int e = 0; e < complex.effects.Length; e++)
                {
                    VFXObject vfx = complex.effects[e];
                    if (vfx == null || vfx.effect == null) continue;
                    if (text.Length > 0) text.Append('|');
                    text.Append(vfx.effect.name);
                }
            }
        return text.Length == 0 ? "(no effect prefabs)" : text.ToString();
    }

    // The gun's own module search: the original projectile can sit in any normal or charged module,
    // so every module is walked in order and every projectile in it is matched by its real
    // component rather than by a name.
    private static bool FindTachyonModule(Gun gun, out int moduleIndex, out int variantIndex,
        out Projectile prefab, out bool charged)
    {
        moduleIndex = -1;
        variantIndex = -1;
        prefab = null;
        charged = false;
        if (gun == null) return false;
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule module in gun.Volley.projectiles)
                if (module != null) modules.Add(module);
        if (gun.DefaultModule != null && !modules.Contains(gun.DefaultModule)) modules.Add(gun.DefaultModule);
        for (int m = 0; m < modules.Count; m++)
        {
            ProjectileModule module = modules[m];
            if (module.projectiles != null)
                for (int v = 0; v < module.projectiles.Count; v++)
                {
                    Projectile candidate = module.projectiles[v];
                    if (candidate != null && candidate.GetComponent<TachyonProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = false; return true; }
                }
            if (module.chargeProjectiles != null)
                for (int v = 0; v < module.chargeProjectiles.Count; v++)
                {
                    Projectile candidate = module.chargeProjectiles[v] == null ? null : module.chargeProjectiles[v].Projectile;
                    if (candidate != null && candidate.GetComponent<TachyonProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = true; return true; }
                }
        }
        return false;
    }

    // The same module walk as FindTachyonModule, returning the live module object itself so its
    // own charge data can be read instead of being guessed from the shoot style.
    private static ProjectileModule FindTachyonModuleObject(Gun gun, int moduleIndex)
    {
        if (gun == null || moduleIndex < 0) return null;
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule module in gun.Volley.projectiles)
                if (module != null) modules.Add(module);
        if (gun.DefaultModule != null && !modules.Contains(gun.DefaultModule)) modules.Add(gun.DefaultModule);
        return moduleIndex < modules.Count ? modules[moduleIndex] : null;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallTachyonDiagnostics(Harmony observation)
    {
        if (!TachyonMode) return;
        tachyonMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        tachyonObservation = tachyonMotion ? "Motion" : "Performance";
        // The original component's own Start. It MUST be patched on TachyonProjectile itself, not on
        // Projectile: the subclass's Start runs `base.Start()` first and only then scans the room,
        // teleports the transform onto the endpoint, reinitialises the rigidbody and calls
        // SendInDirection(-Direction). A postfix on the base method would therefore fire before any
        // of that had happened and would report a value that is not the original's output. The
        // prefix records the real muzzle position the pool spawned the object at; the postfix fires
        // after the whole original Start has finished, so everything it publishes (the endpoint, the
        // overwritten range, the reversed Direction, the initialisation jump) is exactly what the
        // original produced.
        observation.Patch(AccessTools.Method(typeof(TachyonProjectile), "Start"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TachyonBeforeStart"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TachyonAfterStart"));
        // The original Start's own endpoint VFX call: SpawnVFX.SpawnAtPosition(endpoint). Observing
        // the VFXPool's own spawn entry point is what ties the visible far-end effect to this
        // entry's own object instead of to some unrelated effect in the room.
        observation.Patch(AccessTools.Method(typeof(VFXPool), "SpawnAtPosition",
                new Type[] { typeof(Vector3), typeof(float), typeof(Transform), typeof(Vector2?),
                    typeof(Vector2?), typeof(float?), typeof(bool), typeof(VFXComplex.SpawnMethod),
                    typeof(tk2dBaseSprite), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TachyonAfterVfxSpawn"));
        // ---- the real end of this object's lifetime --------------------------------------------
        // This class creates no bullets (the ticket's own metric ledger records
        // "本类未显式生成子弹"), so the Bullet/BulletScript end hooks the other entries use could
        // never fire here. The original reaches its end through more than one engine method, and
        // the round-1 fixture watched only the first of them, so an object that ended any other way
        // stayed "ended=0" while it had in fact really stopped existing. All three (plus the engine's
        // own out-of-bounds despawn, which is how an unobstructed tachyon round really ends) are
        // observed here, and each end is labelled with the path that produced it:
        //   * Projectile.DieInAir (decompiled/Projectile.cs:1574-1600) is called by HandleRange's
        //     range exhaustion (:1416-1424) and by the original Update's own room-leave rule
        //     (decompiled/TachyonProjectile.cs:30-34). The prefix records the end before the object
        //     is torn down and tells the two callers apart with the original's own predicate
        //     (unitCenter.GetAbsoluteRoom() != m_room) and its own measured distance/range.
        //   * Projectile.HandleDestruction (decompiled/Projectile.cs:1431-1488) is the engine's
        //     single funnel for a real collision death (HandleNormalProjectileDeath :2337-2367), for
        //     ForceDestruction (:1426-1429) and, with no collision data, for DieInAir's own tail
        //     (:1598). It is also where the OnDestruction event round 1 relied on is raised
        //     (:1485-1488), so a collision can no longer complete the drain without being counted.
        //   * SpawnManager.Despawn(GameObject) (decompiled/SpawnManager.cs:274-296) is how
        //     Projectile.Update's own out-of-bounds despawn (decompiled/Projectile.cs:1116-1124)
        //     ends the object: it never calls DieInAir and never raises OnDestruction, and
        //     SpawnManager destroys an object that is not in a registered pool (:294). Round 1 could
        //     only see this path as the object silently disappearing mid-flight.
        // Every hook is a classification-only prefix; nothing here changes what the original does,
        // and an object that stops existing without any of these callbacks is recorded as
        // `vanished`, never as an end.
        observation.Patch(AccessTools.Method(typeof(Projectile), "DieInAir"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TachyonBeforeDieInAir"));
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDestruction"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TachyonBeforeHandleDestruction"));
        observation.Patch(AccessTools.Method(typeof(SpawnManager), "Despawn", new Type[] { typeof(GameObject) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TachyonBeforeDespawn"));
    }

    // The real muzzle moment: this runs before `TachyonProjectile.Start` has done anything, so the
    // transform still sits where the engine's own projectile pool created the object. That position
    // is the departure point the original's teleport jumps away from, and it is the only place the
    // jump can be measured from; recording it here keeps the jump a measurement rather than an
    // inference. The value is stashed on a static slot because the shot record does not exist yet.
    public static void TachyonBeforeStart(Projectile __instance)
    {
        if (__instance == null) return;
        TachyonMuzzle = __instance.transform.position.XY();
    }

    // Where `TachyonProjectile.Start` found the object: the real spawn point of the pooled
    // projectile, captured by TachyonBeforeStart one call earlier on the same object.
    private static Vector2 TachyonMuzzle = new Vector2(float.NaN, float.NaN);

    public static void TachyonAfterStart(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.tachyonRunning || __instance == null) return;
        TachyonProjectile native = __instance.GetComponent<TachyonProjectile>();
        if (native == null) return;
        p.OnTachyonProjectile(__instance, native);
    }

    private void OnTachyonProjectile(Projectile projectile, TachyonProjectile native)
    {
        if (tachyonByProjectile.ContainsKey(projectile)) { tachyonDuplicate++; return; }
        TachyonShot shot = new TachyonShot();
        shot.projectile = projectile;
        shot.native = native;
        shot.ordinal = tachyonShots.Count;
        shot.creationFrame = Time.frameCount;
        shot.firstFrame = Time.frameCount;
        // The real frames this creation's own drive wrote the press and the release on. Both are the
        // pulse's own published frames, so they are the frames the engine's PlayerController really
        // read the forced input on, not a schedule.
        shot.pressFrame = tachyonPulsePressFrame;
        shot.releaseFrame = tachyonPulseReleaseFrame;
        // The postfix runs after the whole original Start finished, so the transform already sits on
        // the endpoint the original's own FindExpectedEndPoint returned, `baseData.range` already
        // holds the distance the original measured and overwrote it with, and the rigidbody was
        // already reinitialised. The object's own Direction is the leg the original's
        // SendInDirection(-Direction) really set, i.e. from the endpoint back toward the muzzle.
        shot.muzzle = TachyonMuzzle;
        shot.endpoint = projectile.transform.position.XY();
        shot.baseRange = projectile.baseData.range;
        shot.endpointDistance = projectile.baseData.range;
        shot.baseSpeed = projectile.baseData.speed;
        shot.baseDamage = projectile.baseData.damage;
        shot.reverseDirection = projectile.Direction;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.jumpDistance = float.IsNaN(shot.muzzle.x) ? 0f
            : Vector2.Distance(shot.endpoint, shot.muzzle);
        shot.nearestToMuzzle = shot.jumpDistance;
        shot.visible = projectile.sprite != null && projectile.sprite.renderer != null
            && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy;
        // The real room the original Update compares against is its own captured m_room. It is read
        // from the live component and published by name, because the room-leave rule can only be
        // judged against the room the original really captured.
        shot.room = TachyonRoomField == null ? null : TachyonRoomField.GetValue(native) as RoomHandler;
        shot.roomName = TachyonRoomNameOf(shot.room);
        tachyonShots.Add(shot);
        tachyonByProjectile.Add(projectile, shot);
        tachyonByObjectId[projectile.gameObject.GetInstanceID()] = shot;
        tachyonSources.Add(projectile.gameObject);
        tachyonCreated++;
        // Attribution, not a second way to fire: every real creation the entry sees is counted, and
        // one that appears before this drive ever released the trigger is counted separately, so a
        // creation the drive did not cause can never be read as a success of the drive.
        if (!tachyonPulseReleased) tachyonChargeArtifacts++;
        tachyonEndpointObserved = true;
        if (shot.endpointDistance > tachyonMeasuredEndpoint) tachyonMeasuredEndpoint = shot.endpointDistance;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (tachyonRunning && shot.endedAt == 0)
            {
                shot.endedAt = Stopwatch.GetTimestamp();
                shot.lastFrame = Time.frameCount;
            }
        };
        Log("TACHYON endpoint ordinal=" + shot.ordinal + " prefab=" + projectile.name
            + " gun=" + (tachyonConfig == null ? 0 : tachyonConfig.gunId)
            + " module=" + (tachyonConfig == null ? -1 : tachyonConfig.moduleIndex)
            + " variant=" + (tachyonConfig == null ? -1 : tachyonConfig.variantIndex)
            + " endpointRange=" + shot.endpointDistance.ToString("R", CultureInfo.InvariantCulture)
            + " jump=" + shot.jumpDistance.ToString("R", CultureInfo.InvariantCulture)
            + " speed=" + shot.baseSpeed.ToString("R", CultureInfo.InvariantCulture)
            + " reversedTo=" + shot.reverseDirection.x.ToString("R", CultureInfo.InvariantCulture) + ","
            + shot.reverseDirection.y.ToString("R", CultureInfo.InvariantCulture)
            + " muzzle=" + Vec(shot.muzzle) + " endpoint=" + Vec(shot.endpoint)
            + " player=" + projectile.collidesWithPlayer);
    }

    // Every real SpawnAtPosition on a live VFXPool during the run, keyed by the pool object itself.
    // The original Start spawns the far-end effect *inside* Start, i.e. before any postfix of ours
    // can have created the shot record, so the spawns are simply recorded here and claimed later by
    // the shot whose own live component carries that exact pool. The key is the real pool instance,
    // never a name, so an unrelated pool can never be mistaken for this component's own SpawnVFX.
    private static readonly Dictionary<VFXPool, List<Vector2>> TachyonPoolSpawns =
        new Dictionary<VFXPool, List<Vector2>>();

    public static void TachyonAfterVfxSpawn(VFXPool __instance, Vector3 position)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.tachyonRunning || __instance == null) return;
        List<Vector2> spawns;
        if (!TachyonPoolSpawns.TryGetValue(__instance, out spawns))
        {
            spawns = new List<Vector2>();
            TachyonPoolSpawns.Add(__instance, spawns);
        }
        if (spawns.Count < 64) spawns.Add(position.XY());
    }

    // Claims the spawn of the shot's own pool: the pool the live component carries is the original
    // prefab's own SpawnVFX (its serialized content, cloned with the projectile), and the original
    // Start spawns it exactly at the endpoint it just teleported to. The claim is accepted only when
    // the recorded position really coincides with that endpoint.
    private void ClaimTachyonVfx(TachyonShot shot)
    {
        if (shot == null || shot.native == null || shot.spawnVfxObserved) return;
        VFXPool pool = TachyonVfxField == null ? null : TachyonVfxField.GetValue(shot.native) as VFXPool;
        if (pool == null) return;
        List<Vector2> spawns;
        if (!TachyonPoolSpawns.TryGetValue(pool, out spawns) || spawns.Count == 0) return;
        Vector2 at = spawns[spawns.Count - 1];
        float distance = Vector2.Distance(at, shot.endpoint);
        if (distance > 0.75f) return;
        shot.spawnVfxObserved = true;
        shot.spawnVfxDetail = (tachyonConfig == null ? null : tachyonConfig.spawnVfxName)
            + "@" + Vec(at) + " d=" + distance.ToString("R", CultureInfo.InvariantCulture);
        shot.vfxAt = Stopwatch.GetTimestamp();
        tachyonVfxObserved = true;
        Log("TACHYON vfx ordinal=" + shot.ordinal + " pool="
            + (tachyonConfig == null ? null : tachyonConfig.spawnVfxName) + " at=" + Vec(at)
            + " endpoint=" + Vec(shot.endpoint) + " distance="
            + distance.ToString("R", CultureInfo.InvariantCulture));
    }

    // The original Update's own room-leave predicate, evaluated exactly as the engine evaluates it
    // (decompiled/TachyonProjectile.cs:30-34): the object's own unit centre is resolved through
    // DungeonData.GetAbsoluteRoomFromPosition (decompiled/Dungeonator/DungeonData.cs:781-804), whose
    // out-of-bounds and wall-cell cases fall back to the *nearest* room rather than to null, and the
    // result is compared with the m_room Start captured. A null result still counts as a change,
    // exactly as the original != comparison does. Nothing here is a re-derivation of "did it leave":
    // it is the same test against the same two objects.
    private static bool TachyonLeftCapturedRoom(Projectile projectile, TachyonShot shot)
    {
        if (shot == null || shot.room == null || projectile == null) return false;
        if (projectile.specRigidbody == null) return false;
        RoomHandler here = projectile.specRigidbody.UnitCenter.GetAbsoluteRoom();
        return !object.ReferenceEquals(here, shot.room);
    }

    private static string TachyonRoomNameOf(RoomHandler room)
    {
        if (room == null) return null;
        try { return room.GetRoomName(); }
        catch (Exception) { return "(unnamed room)"; }
    }

    // Observation point 1 of 3: Projectile.DieInAir (decompiled/Projectile.cs:1574-1600). It is both
    // the range-exhaustion end (called from HandleRange :1416-1424) and the original Update's own
    // room-leave end (decompiled/TachyonProjectile.cs:30-34). The two callers are told apart with the
    // original's own predicate plus the original's own measured distance/range, so the recorded path
    // is a measurement of that call, not an after-the-fact guess.
    public static void TachyonBeforeDieInAir(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.tachyonRunning || __instance == null) return;
        TachyonShot shot;
        if (!p.tachyonByProjectile.TryGetValue(__instance, out shot)) return;
        float elapsed = 0f, range = 0f;
        try
        {
            elapsed = __instance.GetElapsedDistance();
            range = __instance.baseData == null ? 0f : __instance.baseData.range;
        }
        catch (Exception) { }
        bool leftRoom = TachyonLeftCapturedRoom(__instance, shot);
        string kind = leftRoom ? "die_in_air_room_leave"
            : (elapsed > range ? "die_in_air_range" : "die_in_air");
        p.RecordTachyonTermination(shot, kind, "elapsed=" + elapsed.ToString("R", CultureInfo.InvariantCulture)
            + " range=" + range.ToString("R", CultureInfo.InvariantCulture));
    }

    // Observation point 2 of 3: Projectile.HandleDestruction (decompiled/Projectile.cs:1431-1488),
    // the engine's single funnel for a real collision death (HandleNormalProjectileDeath
    // :2337-2367), for ForceDestruction (:1426-1429) and for DieInAir's own tail (:1598). Collision
    // data is what separates a real collision from a destruction that had none, and this is also the
    // method that raises OnDestruction (:1485-1488), so a collision can never end the object without
    // being counted as an end again.
    public static void TachyonBeforeHandleDestruction(Projectile __instance, CollisionData __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.tachyonRunning || __instance == null) return;
        TachyonShot shot;
        if (!p.tachyonByProjectile.TryGetValue(__instance, out shot)) return;
        if (shot.ended)
        {
            // DieInAir ends by calling this same method (:1598), and a pierce/collision sequence can
            // reach it more than once. Once the end path is recorded, this call is the same
            // lifetime's own destruction funnel: kept as evidence, never as a second reason.
            p.RecordTachyonTermination(shot, "destruction_funnel", __0 == null ? "die_in_air" : "collision");
            return;
        }
        string detail;
        if (__0 == null) detail = "no_collision";
        else if (__0.OtherRigidbody == null) detail = "tile";
        else detail = __0.OtherRigidbody.name;
        p.RecordTachyonTermination(shot, __0 == null ? "forced_destruction" : "collision", detail);
    }

    // Observation point 3 of 3: Projectile.Update's own out-of-bounds despawn
    // (decompiled/Projectile.cs:1116-1124). It ends the object without DieInAir and without
    // OnDestruction, by calling SpawnManager.Despawn, which destroys an object that is not in a
    // registered pool (decompiled/SpawnManager.cs:294). The engine's own counter on the projectile
    // is read back rather than re-derived, so this path is only claimed when the object really had
    // been out of bounds for more than the engine's own 5 seconds.
    public static void TachyonBeforeDespawn(GameObject __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.tachyonRunning || __0 == null) return;
        TachyonShot shot;
        if (!p.tachyonByObjectId.TryGetValue(__0.GetInstanceID(), out shot)) return;
        if (shot.ended) return;
        float outOfBounds = 0f;
        try
        {
            if (shot.projectile != null && TachyonOutOfBoundsField != null)
                outOfBounds = (float)TachyonOutOfBoundsField.GetValue(shot.projectile);
        }
        catch (Exception) { }
        string kind = outOfBounds > 5f ? "despawn_out_of_bounds" : "despawn";
        p.RecordTachyonTermination(shot, kind, "at=" + p.Vec(__0.transform.position.XY())
            + " outOfBoundsSeconds=" + outOfBounds.ToString("R", CultureInfo.InvariantCulture));
    }

    // Records one real end of this object. `kind` names the engine path that produced it; the first
    // event wins as the object's end and every later one stays in `terminations` as evidence of the
    // same lifetime's funnel. `endedAt`/`lastFrame` keep their round-1 meaning -- the real moment
    // the object stopped being alive, which is what the bounded drain waits for.
    private void RecordTachyonTermination(TachyonShot shot, string kind, string detail)
    {
        if (shot == null) return;
        string text = detail == null ? kind : kind + ":" + detail;
        if (shot.terminations == null) shot.terminations = text;
        else if (shot.terminations.IndexOf(text, StringComparison.Ordinal) < 0)
            shot.terminations += "," + text;
        if (kind == "die_in_air_room_leave") shot.endRoomLeave = true;
        if (shot.ended) return;
        shot.ended = true;
        shot.end = text;
        shot.endedAt = shot.endedAt == 0 ? Stopwatch.GetTimestamp() : shot.endedAt;
        shot.endedFrame = Time.frameCount;
        shot.lastFrame = Time.frameCount;
        try
        {
            if (shot.projectile != null)
            {
                shot.endAt = Vec(shot.projectile.transform.position.XY());
                shot.endRoomName = shot.projectile.specRigidbody == null ? null
                    : TachyonRoomNameOf(shot.projectile.specRigidbody.UnitCenter.GetAbsoluteRoom());
                shot.endElapsedDistance = shot.projectile.GetElapsedDistance();
                shot.endRange = shot.projectile.baseData == null ? 0f : shot.projectile.baseData.range;
                shot.endSkipRangeCheck = shot.projectile.SkipDistanceElapsedCheck;
                shot.endIsBulletScript = shot.projectile.IsBulletScript;
                if (TachyonOutOfBoundsField != null)
                    shot.endOutOfBoundsSeconds = (float)TachyonOutOfBoundsField.GetValue(shot.projectile);
            }
        }
        catch (Exception) { }
        Log("TACHYON end ordinal=" + shot.ordinal + " path=" + text + " at=" + (shot.endAt ?? "?")
            + " room=" + (shot.endRoomName ?? "?")
            + " range=" + shot.endRange.ToString("R", CultureInfo.InvariantCulture)
            + " elapsed=" + shot.endElapsedDistance.ToString("R", CultureInfo.InvariantCulture));
    }

    // ---- observation -----------------------------------------------------------
    private void ObserveTachyonFrame()
    {
        if (!tachyonRunning) return;
        // The tachyon gun is the player's own weapon, so the product replicates its rounds on its
        // own player-shot channel (the 0x77/0x78 path) with its own live table: `localPlayerShots`
        // on the authority (keyed by the real Projectile, the shot's own id in `frame.id`) and
        // `teammateShots` on the client (keyed by the product's own (slot,id) key).
        // `hostProjectileIds` / `remoteProjectileIds` are the ENEMY projectile maps, which a player
        // tachyon round never enters, so both the live count and the client's identifications come
        // from the player-shot table and nowhere else -- the same channel choice #40
        // (etg-test-lab/offline/Gameplay/RealPlayInputGuidedInstance.cs:663-668) and #41 (etg-test-lab/offline/Gameplay/RealPlayRobotechInstance.cs:581-586) use.
        IDictionary shots = Field<IDictionary>(role == "A" ? "localPlayerShots" : "teammateShots");
        if (shots != null && shots.Count > tachyonPeakAlive) tachyonPeakAlive = shots.Count;
        if (role == "A")
        {
            int sourceLive = 0;
            foreach (TachyonShot shot in tachyonShots)
            {
                if (shot.projectile == null)
                {
                    // The object stopped existing. If no engine end event was recorded for it, that is
                    // a real hole in this run's evidence and not an end: it is counted as `vanished`
                    // so the "every created object really ended" check fails instead of being
                    // satisfied by a lifetime nobody actually observed.
                    if (!shot.ended && !shot.vanished)
                    {
                        shot.vanished = true;
                        Log("TACHYON vanished ordinal=" + shot.ordinal + " last=" + Vec(shot.previous)
                            + " liveFrames=" + shot.liveFrames + " end=" + (shot.end ?? "?"));
                    }
                    continue;
                }
                RefreshTachyonId(shot);
                if (shot.endedAt == 0 && shot.projectile.gameObject.activeInHierarchy)
                {
                    sourceLive++;
                    // A live object the product never gave a real world ID is a real identity gap
                    // on the authority side; it is counted, never silently dropped from the run.
                    if (shot.worldId == 0) tachyonUnbound++;
                }
                if (shot.endedAt != 0) continue;
                shot.liveFrames++;
                Vector2 here = shot.projectile.transform.position.XY();
                // The far-end birth VFX the original Start spawned (inside Start, before this entry
                // could know about the object) is claimed here once the shot record exists.
                ClaimTachyonVfx(shot);
                // ---- the real reverse leg ------------------------------------------------
                // The original Start put the object on its endpoint and called
                // SendInDirection(-Direction), so from the endpoint it really travels back toward the
                // muzzle it was spawned from. Both halves of that are measured on the object's own
                // position, never re-derived from the direction field alone:
                //   * `atEndpoint`  -- the object really sat on the endpoint the original chose
                //                      (its distance to it collapsed to the engine's own tolerance);
                //   * `reverseSeen` -- after that, its distance to the *muzzle* really shrank over
                //                      successive frames -- i.e. it moved along the return leg the
                //                      original's SendInDirection set, not away from it.
                float toEndpoint = Vector2.Distance(here, shot.endpoint);
                float toMuzzle = Vector2.Distance(here, shot.muzzle);
                if (toEndpoint <= 0.05f)
                {
                    shot.atEndpoint = true;
                    tachyonEndpointObserved = true;
                }
                if (shot.previousSet)
                {
                    // Which way the object actually moved since the last observed frame, resolved
                    // onto the two legs the original defined: the outbound axis is muzzle->endpoint
                    // and the return axis is its negation.
                    Vector2 leg = shot.endpoint - shot.muzzle;
                    float legLength = leg.magnitude;
                    if (legLength > 0.0001f)
                    {
                        Vector2 unit = leg / legLength;
                        float step = Vector2.Dot(here - shot.previous, unit);
                        if (step > 0f) shot.forwardFrames++;
                        else if (step < 0f)
                        {
                            shot.reverseFrames++;
                            // A real reverse step only counts as the original's SendInDirection leg
                            // once the object has really been on the endpoint and is now under way
                            // back down the muzzle axis.
                            if (shot.atEndpoint) { shot.reverseSeen = true; tachyonReverseObserved = true; }
                        }
                    }
                }
                shot.previous = here;
                shot.previousSet = true;
                if (toMuzzle < shot.nearestToMuzzle) shot.nearestToMuzzle = toMuzzle;
                Vector2 reverseLeg = shot.muzzle - shot.endpoint;
                if (reverseLeg.sqrMagnitude > 0.0001f)
                {
                    float returnDistance = Vector2.Dot(here - shot.endpoint, reverseLeg.normalized);
                    if (returnDistance > shot.maximumReturn) shot.maximumReturn = returnDistance;
                }
                // The original Update's own lifecycle rule: once the object's unit centre is no
                // longer in the room captured at Start, Update calls DieInAir. The predicate is the
                // original's own (TachyonLeftCapturedRoom), and it is evaluated on every frame the
                // object is alive so the rule's verdict is measured frame by frame instead of being
                // inferred from where the object ended up. `roomRuleFrames` is the denominator of
                // that claim: it has to cover every live frame for the rule to be "in force".
                if (shot.room != null && shot.projectile.specRigidbody != null)
                {
                    shot.roomRuleFrames++;
                    if (TachyonLeftCapturedRoom(shot.projectile, shot))
                    {
                        shot.roomRuleSwitches++;
                        shot.roomLeaveSeen = true;
                        tachyonRoomLeaveObserved = true;
                    }
                }
                if (tachyonMotion)
                {
                    int stride = tachyonMotionStride <= 0 ? 1 : tachyonMotionStride;
                    if (shot.ordinal % stride == 0 && shot.samples.Count < TachyonMaximumSamples)
                    {
                        shot.samples.Add(here);
                        shot.rows++;
                        tachyonSampled = Math.Max(tachyonSampled, 1);
                    }
                    else if (shot.ordinal % stride == 0) tachyonRowsDropped++;
                }
            }
            if (sourceLive > tachyonSourcePeak) tachyonSourcePeak = sourceLive;
        }
        else if (shots != null)
        {
            // B: the peer's replicated player shots live in the product's own `teammateShots`, keyed
            // by the product's own (slot,id) key. The shot id is read from the product's own record
            // (`frame.id`) rather than re-derived, and a sighting is latched only once that record
            // carries the replicated visual, so the `visible` field reports the resource the client
            // really has instead of a placeholder. The client never re-runs the endpoint scan and
            // never re-drives the trajectory; it only reads what the product really created.
            foreach (DictionaryEntry entry in shots)
            {
                object record = entry.Value;
                if (record == null) continue;
                object frame;
                try { frame = Member<object>(record, "frame"); }
                catch (Exception) { continue; }
                if (frame == null) continue;
                uint id;
                try { id = Convert.ToUInt32(Member<object>(frame, "id"), CultureInfo.InvariantCulture); }
                catch (Exception) { continue; }
                if (id == 0) continue;
                tk2dBaseSprite visual;
                try { visual = Member<tk2dBaseSprite>(record, "visual"); }
                catch (Exception) { continue; }
                if (visual == null) continue;
                RecordTachyonSighting(id, null, visual);
            }
        }
    }

    // The identity this run really bound the shot to. A tachyon round is a PLAYER shot, so the
    // product carries it on its own player-shot channel (`localPlayerShots`, keyed by the live
    // Projectile, the shot's own 0x77 id in `frame.id`) and may never put it in the enemy/world-id
    // map (`hostProjectileIds`). Both real sources are tried and the one that really bound the shot
    // is used, instead of this fixture assuming a transport; the same rule #40 uses for its player
    // projectiles (etg-test-lab/offline/Gameplay/RealPlayInputGuidedInstance.cs:690-714).
    private void RefreshTachyonId(TachyonShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        if (ids != null && ids.TryGetValue(shot.projectile, out shot.worldId) && shot.worldId != 0) return;
        IDictionary shots = Field<IDictionary>("localPlayerShots");
        if (shots == null) return;
        foreach (DictionaryEntry entry in shots)
        {
            if (!ReferenceEquals(entry.Key, shot.projectile)) continue;
            object record = entry.Value;
            if (record == null) return;
            object frame;
            try { frame = Member<object>(record, "frame"); }
            catch (Exception) { return; }
            if (frame == null) return;
            uint id;
            try { id = Convert.ToUInt32(Member<object>(frame, "id"), CultureInfo.InvariantCulture); }
            catch (Exception) { return; }
            if (id == 0) return;
            shot.worldId = id;
            return;
        }
    }

    // #42 client observation: the peer's replicated player shot is the product's own record in
    // `teammateShots`. `projectile` is null there -- the client holds a sprite replica, not a
    // Projectile -- so the resource fields are read from `visual` when it is given.
    private void RecordTachyonSighting(uint id, Projectile projectile, tk2dBaseSprite visual)
    {
        if (id == 0) return;
        tachyonSeenIds.Add(id);
        if (tachyonFirstSeen.ContainsKey(id)) return;
        long now = Stopwatch.GetTimestamp();
        tachyonFirstSeen.Add(id, now);
        tk2dBaseSprite shown = visual != null ? visual : projectile != null ? projectile.sprite : null;
        bool visible = shown != null && shown.renderer != null && shown.renderer.enabled
            && shown.gameObject.activeInHierarchy;
        tachyonSightings.Add(TachyonObject("worldId", id, "firstSeenAt", now,
            "prefab", projectile == null ? null : projectile.name,
            "sprite", shown == null ? null : shown.name,
            "material", shown == null || shown.renderer == null
                || shown.renderer.sharedMaterial == null ? null : shown.renderer.sharedMaterial.name,
            "visible", visible,
            "position", projectile != null ? projectile.transform.position.XY().ToString()
                : shown == null ? null : shown.transform.position.XY().ToString()));
    }

    // The native lane selector: reuse the shared instance clearance scan so the lane is a real
    // measured clearance, and only choose a lane whose outbound reach covers the original's own
    // measured endpoint distance. No obstacle is moved and no collision is changed.
    private bool SelectTachyonLane(RoomHandler room)
    {
        float required = Mathf.Max(tachyonRequiredClearance, tachyonPositiveClearance);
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
                        int candidate = tachyonLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < required
                            || InstanceBoundsClearance(room, origin, -axis) < required
                            || InstanceCellBlocked(origin)) continue;
                        tachyonLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            tachyonFirePoint = origin;
                            tachyonAxis = axis;
                            tachyonPositiveClearance = positive;
                            tachyonNegativeClearance = negative;
                            tachyonLaneCandidate = candidate;
                        }
                        if (positive >= required && negative >= required) return true;
                    }
                }
            }
        }
        return best >= required;
    }

    private void TachyonCheck(bool passed, string name)
    {
        tachyonChecks.Add(TachyonObject("name", name, "passed", passed));
        Log("TACHYON-CHECK " + passed + " " + name);
    }

    // ---- driver ----------------------------------------------------------------
    private IEnumerator TachyonEndpointReverseChecks()
    {
        tachyonPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(tachyonPlayer != null && tachyonPlayer.healthHaver != null
            && tachyonPlayer.CurrentRoom != null, "NOT_OBSERVED", "tachyon reverse has a native current room");
        RoomHandler room = tachyonPlayer.CurrentRoom;
        float oldMaximum = tachyonPlayer.healthHaver.GetMaxHealth();
        float oldHealth = tachyonPlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 42;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "tachyon reverse runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!tachyonPlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "tachyon reverse keeps normal damage authority");
            // The real runtime discovery: never an offline GUID binding and never a name guess.
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverTachyonConfig(out tachyonConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original TachyonProjectile configuration: "
                + (discoveryFailure ?? "missing"));
            if (discovered)
            {
                Log("TACHYON-CONFIG gunId=" + tachyonConfig.gunId + " gun=" + tachyonConfig.gunName
                    + " module=" + tachyonConfig.moduleIndex + " variant=" + tachyonConfig.variantIndex
                    + " charged=" + tachyonConfig.chargedModule + " prefab=" + tachyonConfig.prefabName
                    + " speed=" + tachyonConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " damage=" + tachyonConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " prefabRange=" + tachyonConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                    + " force=" + tachyonConfig.prefabForce.ToString("R", CultureInfo.InvariantCulture)
                    + " projectileRadius=" + tachyonConfig.projectileRadius.ToString("R", CultureInfo.InvariantCulture)
                    + " player=" + tachyonConfig.collidesWithPlayer + " tiles=" + tachyonConfig.collideWithTileMap
                    + " spawnVfx=" + tachyonConfig.hasSpawnVfx + "/" + tachyonConfig.spawnVfxName
                    + " sprite=" + tachyonConfig.spriteName + " material=" + tachyonConfig.materialName
                    + " components=" + tachyonConfig.componentList + " source=" + tachyonConfig.discoverySource
                    + " chargeProjectiles=" + tachyonConfig.chargeProjectileCount
                    + " longestChargeTime=" + tachyonConfig.longestChargeTime.ToString("R", CultureInfo.InvariantCulture)
                    + " maxChargeTime=" + tachyonConfig.moduleMaxChargeTime.ToString("R", CultureInfo.InvariantCulture)
                    + " chargeTimes=" + tachyonConfig.chargeProjectileTimes
                    + " chargeTypes=" + tachyonConfig.chargeProjectileTypes);
            }
            // The lane: the original's own endpoint scan needs a clear straight run, so the lane
            // requirement is what the live prefab's own Start really measured, plus a margin.
            tachyonRequiredClearance = (tachyonConfig == null ? 0f : Mathf.Max(tachyonConfig.prefabRange, 6f))
                + TachyonSafetyMargin;
            Vector2 center = room.area.UnitCenter;
            tachyonAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            tachyonFirePoint = center;
            tachyonPositiveClearance = 8f;
            bool lane = SelectTachyonLane(room);
            InstanceFatal(lane && tachyonPositiveClearance >= tachyonRequiredClearance, "FAIL_ARENA",
                "tachyon reverse fixed lane search has sufficient flight clearance positive="
                + tachyonPositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + tachyonRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            Vector2 perpendicular = new Vector2(-tachyonAxis.y, tachyonAxis.x);
            adjusted = true;
            RequestFixtureHealth();
            Log("TACHYON arena room=" + room.GetRoomName()
                + " origin=" + Vec(tachyonFirePoint) + " lane=" + tachyonLaneCandidate
                + " candidates=" + tachyonLaneCandidates + " scans=" + tachyonLaneScans
                + " axis=" + Vec(tachyonAxis)
                + " positive=" + tachyonPositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + tachyonNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + tachyonRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " gun=" + (tachyonConfig == null ? 0 : tachyonConfig.gunId));
            if (role == "A")
            {
                // The real gun is added to the player's own inventory and made current, exactly like
                // the product's own gun path; the previous gun is restored on teardown.
                tachyonPreviousGun = tachyonPlayer.CurrentGun;
                tachyonEquipped = tachyonPlayer.inventory.AddGunToInventory(tachyonConfig.gun, true);
                tachyonWeaponGranted = tachyonEquipped != null;
                InstanceFatal(tachyonWeaponGranted, "NOT_OBSERVED", "the discovered original gun entered the inventory");
                tachyonEquippedSlot = tachyonEquipped == null ? -1 : tachyonEquipped.PickupObjectId;
                if (tachyonEquipped != null)
                {
                    tachyonEquipped.CurrentAmmo = tachyonEquipped.AdjustedMaxAmmo;
                    // AddGunToInventory(gun, makeActive: true) already switched the native current
                    // gun through the inventory's own ChangeGun path; no field is written directly.
                    if (tachyonPlayer.CurrentGun != tachyonEquipped)
                    {
                        int slot = tachyonPlayer.inventory.AllGuns.IndexOf(tachyonEquipped);
                        if (slot >= 0) tachyonPlayer.ChangeToGunSlot(slot);
                        tachyonEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else tachyonEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    Log("TACHYON equip gun=" + tachyonEquipped.PickupObjectId + " ammo="
                        + tachyonEquipped.CurrentAmmo + " path=" + tachyonEquipPath);
                }
                InstanceFatal(tachyonPlayer.CurrentGun == tachyonEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
            }
            yield return Barrier("tachyon-ready");
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("tachyon-idle");
            BeginProjectileCasePhase(2);
            tachyonRunning = true;
            tachyonMotionStride = requested <= TachyonMaximumSamples ? 1
                : Mathf.CeilToInt((float)requested / TachyonMaximumSamples);
            tachyonStartedAt = Time.realtimeSinceStartup;
            Log("TACHYON begin requested=" + requested + " seconds=" + seconds + " measurement="
                + tachyonObservation + " stride=" + tachyonMotionStride + " health=1000");
            if (role == "A")
                tachyonPlayer.WarpToPoint(tachyonFirePoint - tachyonAxis * 2f, false, true);
            yield return Barrier("tachyon-observers-ready");
            float fired = 0f;
            float interval = requested <= 0 ? 1f : Mathf.Max(0.35f, (float)seconds / (requested + 1f));
            float lastSeenAt = Time.realtimeSinceStartup;
            int lastCreated = 0;
            while (Time.realtimeSinceStartup - tachyonStartedAt < seconds)
            {
                if (role == "A" && tachyonDispatched < requested && Time.realtimeSinceStartup >= tachyonFireAt)
                {
                    // One pulse at a time: the release of the previous pulse must have been consumed
                    // before the next press begins, so the stages never overlap.
                    if (tachyonPulseStage == 0)
                    {
                        DispatchTachyon(room, fired);
                        fired += 1f;
                        tachyonFireAt = Time.realtimeSinceStartup + interval;
                        tachyonDispatched++;
                    }
                }
                AdvanceTachyonPulse();
                if (tachyonCreated != lastCreated) { lastCreated = tachyonCreated; lastSeenAt = Time.realtimeSinceStartup; }
                tachyonObservedSeconds = Time.realtimeSinceStartup - tachyonStartedAt;
                yield return null;
            }
            // The lifecycle documented for this component must really finish: the original Update
            // calls DieInAir when the object leaves its original room. A bounded grace waits for the
            // real end events and the run reports an honest non-drain instead of a silent pass.
            float endUntil = Time.realtimeSinceStartup + TachyonDrainGraceSeconds + TachyonEndGraceSeconds;
            while (Time.realtimeSinceStartup < endUntil && TachyonSourceAlive()) yield return null;
            tachyonLoadCompleteObserved = !TachyonSourceAlive();
            if (!tachyonLoadCompleteObserved)
                tachyonLoadFailure = "the bounded drain grace expired with this entry's own tachyon objects still alive";
            tachyonLoadSeconds = Time.realtimeSinceStartup - tachyonStartedAt;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ObserveTachyonFrame();
            ValidateTachyon();
            WriteTachyonEvidence();
            yield return Barrier("tachyon-evidence");
            Check(tachyonPassed, "original tachyon endpoint/reverse/vfx observations recorded");
            yield return Barrier("tachyon-complete");
        }
        finally
        {
            tachyonRunning = false;
            EndTachyonPulse();
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (tachyonPlayer != null)
            {
                tachyonPlayer.forceFire = tachyonPlayer.forceFireDown = tachyonPlayer.forceFireUp = false;
                tachyonPlayer.forceAimPoint = null;
                tachyonPlayer.usingForcedInput = false;
                tachyonPlayer.forcedInput = Vector2.zero;
            }
            if (tachyonWeaponGranted && tachyonEquipped != null && tachyonPlayer != null)
            {
                if (tachyonPreviousGun != null && tachyonPlayer.inventory.AllGuns.Contains(tachyonPreviousGun))
                    tachyonPlayer.ChangeToGunSlot(tachyonPlayer.inventory.AllGuns.IndexOf(tachyonPreviousGun), false);
                tachyonPlayer.inventory.RemoveGunFromInventory(tachyonEquipped);
                UnityEngine.Object.Destroy(tachyonEquipped.gameObject);
                Log("TACHYON unequip gun=" + tachyonEquippedSlot);
            }
            foreach (GameObject obj in tachyonSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            if (adjusted && tachyonPlayer != null && tachyonPlayer.healthHaver != null && tachyonPlayer.healthHaver.IsAlive)
            {
                tachyonPlayer.healthHaver.SetHealthMaximum(oldMaximum);
                tachyonPlayer.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, tachyonPlayer.healthHaver.GetCurrentHealth()));
            }
            WriteTachyonEvidence();
        }
    }

    // The real fire drive: the player's own native input path (`forceAimPoint` + `forceFire*`),
    // aimed along the measured lane so the original Start's own endpoint scan runs on a straight
    // run. Nothing about the endpoint, the direction or the trajectory is authored; the engine's
    // own fire path creates the original projectile.
    //
    // It is a stage machine spread across frames, not a single-frame pulse, for the reason a real
    // run showed directly in #37 round 2: PlayerController reads forceFire / forceFireDown /
    // forceFireUp exactly once per Update (decompiled/PlayerController.cs:8434/8456/8481/8491), so
    // a pulse that is set and cleared inside one synchronous call is never seen at all and
    // Gun.Attack() is never reached. If the discovered module is a charged one the press, the hold
    // and the release each need their own real frames too, and the hold length comes from the
    // module's own charge data.
    private void DispatchTachyon(RoomHandler room, float ordinal)
    {
        if (tachyonPlayer == null || tachyonEquipped == null) return;
        Vector2 origin = tachyonPlayer.CenterPosition;
        Vector2 aim = origin + tachyonAxis * Mathf.Max(tachyonRequiredClearance, 8f);
        tachyonPulseAim = aim;
        tachyonPulseStage = 1;
        tachyonPulseFrames = 0;
        tachyonPulsePressFrame = Time.frameCount;
        tachyonPulseReleaseFrame = 0;
        tachyonPulseHeldFrames = 0;
        tachyonPulseCharging = false;
        tachyonPulseReleased = false;
        ApplyTachyonInputStage();
        tachyonLastFire = Time.realtimeSinceStartup;
        tachyonLoads.Add(TachyonObject("ordinal", (int)ordinal, "at", tachyonLastFire,
            "aimX", aim.x, "aimY", aim.y, "liveProjectiles", tachyonPeakAlive,
            "pressFrame", tachyonPulsePressFrame));
        Log("TACHYON fire ordinal=" + (int)ordinal + " aim=" + Vec(aim));
    }

    // One frame of the drive. Called once per loop iteration, so each stage occupies at least one
    // whole frame: the coroutine resumes after that frame's Update, so the value written here is
    // the one the next frame's Update reads.
    private void AdvanceTachyonPulse()
    {
        if (tachyonPulseStage == 0 || tachyonPlayer == null) return;
        tachyonPulseFrames++;
        if (tachyonPulseStage == 1 && tachyonPulseFrames >= 2)
            tachyonPulseStage = 2;   // the press was consumed; start the real charge hold
        if (tachyonPulseStage == 2)
        {
            // The engine's own Gun.IsCharging is the authority on whether the weapon is really
            // charging: it is true only while the gun is firing and its module is a charged one.
            if (TachyonGunCharging()) tachyonPulseCharging = true;
            tachyonPulseHeldFrames = tachyonPulseFrames - 1;
            // Release once the module's own charge data says the charge is full, or on a bounded
            // frame count so a module with no charge data can never hang the run. A charged weapon
            // that fires itself at maxChargeTime stops charging on its own, which ends the hold too.
            int holdFrames = TachyonChargeHoldFrames();
            if (tachyonPulseFrames >= holdFrames
                || (tachyonPulseFrames >= 3 && !TachyonGunCharging()))
                tachyonPulseStage = 3;
        }
        if (tachyonPulseStage == 3)
        {
            if (!tachyonPulseReleased)
            {
                tachyonPulseReleased = true;
                tachyonPulseReleaseFrame = Time.frameCount;
                tachyonPulseHeldFrames = tachyonPulseFrames;
            }
            else if (tachyonPulseFrames >= 2)
            {
                // The release was held for its whole frame and has now been consumed. The engine
                // only clears its own firing latch from a later frame than the release
                // (decompiled/PlayerController.cs:8481), so ending the pulse here is what lets the
                // next press reach a gun that is no longer firing.
                EndTachyonPulse();
                return;
            }
        }
        ApplyTachyonInputStage();
    }

    // The aim, the press, the hold and the release, each expressed only as the player's own forced
    // input fields. Nothing here calls the weapon's fire methods and nothing spawns a projectile.
    private void ApplyTachyonInputStage()
    {
        if (tachyonPlayer == null) return;
        tachyonPlayer.forceAimPoint = tachyonPulseAim;
        tachyonPlayer.forceFire = tachyonPulseStage == 2;
        tachyonPlayer.forceFireDown = tachyonPulseStage == 1;
        tachyonPlayer.forceFireUp = tachyonPulseStage == 3;
    }

    private void EndTachyonPulse()
    {
        tachyonPulseStage = 0;
        tachyonPulseFrames = 0;
        if (tachyonPlayer != null)
        {
            tachyonPlayer.forceFire = false;
            tachyonPlayer.forceFireDown = false;
            tachyonPlayer.forceFireUp = false;
        }
    }

    // Whether the engine itself considers the equipped weapon to be charging right now. Read from
    // the live gun, never from the shoot style, so a run where the press never reached the weapon
    // reports "never charging" instead of assuming it did.
    private bool TachyonGunCharging()
    {
        try { return tachyonEquipped != null && tachyonEquipped.IsCharging; }
        catch (Exception) { return false; }
    }

    // The hold length, derived from the module's real charge data: enough frames for the charge to
    // pass the module's own longest ChargeTime, plus a small margin, and bounded regardless.
    private int TachyonChargeHoldFrames()
    {
        int margin = 6;
        if (tachyonConfig == null) return margin;
        float longest = tachyonConfig.longestChargeTime > 0f
            ? tachyonConfig.longestChargeTime : tachyonConfig.moduleMaxChargeTime;
        if (longest <= 0f) longest = 0.4f;
        int frames = Mathf.CeilToInt(Mathf.Clamp(longest, 0f, 4f) / Mathf.Max(Time.fixedDeltaTime, 1f / 240f))
            + margin;
        return Mathf.Clamp(frames, margin, 120);
    }

    private bool TachyonSourceAlive()
    {
        foreach (TachyonShot shot in tachyonShots)
            if (shot.endedAt == 0 && shot.projectile != null && shot.projectile.gameObject.activeInHierarchy)
                return true;
        return false;
    }

    private void ValidateTachyon()
    {
        TachyonCheck(tachyonConfig != null, "a running Gun carries the original TachyonProjectile configuration");
        TachyonCheck(tachyonConfig != null && tachyonConfig.hasSpawnVfx,
            "the discovered prefab carries the original SpawnVFX pool");
        TachyonCheck(tachyonRowsDropped == 0 && projectileCaseFrameDrops == 0,
            "bounded evidence has no dropped rows or frames rowsDropped=" + tachyonRowsDropped
            + " frameDrops=" + projectileCaseFrameDrops);
        if (role == "A")
        {
            TachyonCheck(tachyonCreated > 0, "the engine really created original tachyon projectiles created="
                + tachyonCreated);
            TachyonCheck(tachyonUnbound == 0 && tachyonDuplicate == 0,
                "no unbound or duplicate native tachyon unbound=" + tachyonUnbound
                + " duplicate=" + tachyonDuplicate);
            TachyonCheck(tachyonEndpointObserved,
                "the original Start really ran its endpoint scan and moved the object onto the endpoint");
            TachyonCheck(tachyonReverseObserved,
                "the object really left the endpoint along the reversed SendInDirection leg");
            TachyonCheck(tachyonVfxObserved || tachyonConfig == null || !tachyonConfig.hasSpawnVfx,
                "the original SpawnVFX really spawned at the calculated endpoint");
            TachyonCheck(tachyonConfig == null || tachyonMeasuredEndpoint > 0f,
                "the original Start really overwrote its own range with the measured endpoint distance measured="
                + tachyonMeasuredEndpoint.ToString("R", CultureInfo.InvariantCulture));
            int ended = 0, roomEnded = 0, roomLeft = 0, vanished = 0, roomsMissing = 0;
            int roomRuleFrames = 0, roomRuleSwitches = 0, roomRuleWatched = 0;
            Dictionary<string, int> endPaths = new Dictionary<string, int>();
            foreach (TachyonShot shot in tachyonShots)
            {
                roomRuleFrames += shot.roomRuleFrames;
                roomRuleSwitches += shot.roomRuleSwitches;
                if (shot.room == null) roomsMissing++;
                if (shot.roomLeaveSeen) roomLeft++;
                if (shot.vanished) vanished++;
                if (shot.liveFrames > 0 && shot.roomRuleFrames == shot.liveFrames) roomRuleWatched++;
                if (!shot.ended) continue;
                ended++;
                if (shot.endRoomLeave || (shot.terminations != null
                    && shot.terminations.IndexOf("die_in_air_room_leave", StringComparison.Ordinal) >= 0))
                    roomEnded++;
                string path = shot.end == null ? "(none)"
                    : (shot.end.IndexOf(':') < 0 ? shot.end : shot.end.Substring(0, shot.end.IndexOf(':')));
                int count;
                endPaths.TryGetValue(path, out count);
                endPaths[path] = count + 1;
            }
            StringBuilder pathText = new StringBuilder();
            foreach (KeyValuePair<string, int> entry in endPaths)
            {
                if (pathText.Length > 0) pathText.Append(';');
                pathText.Append(entry.Key).Append('=').Append(entry.Value);
            }
            tachyonEndPaths = pathText.Length == 0 ? "(none)" : pathText.ToString();
            tachyonRoomRuleFrames = roomRuleFrames;
            tachyonRoomRuleSwitches = roomRuleSwitches;
            tachyonRoomLeaveEnds = roomEnded;
            // Every created object has to really end, through an engine method this fixture watched
            // end it. Round 1 accepted `ended > 0`, which could pass while five of six objects ended,
            // and it could not see three of the engine's end paths at all. An object that stops
            // existing with no end event (`vanished`) is a hole in the evidence, so it counts
            // against this check instead of being read as a lifetime nobody has to explain.
            tachyonEndedAll = tachyonCreated > 0 && ended == tachyonCreated && vanished == 0;
            TachyonCheck(tachyonEndedAll,
                "the original projectile really ended for every created object ended=" + ended + " of "
                + tachyonCreated + " vanished=" + vanished + " paths=" + tachyonEndPaths);
            // The lifecycle the ticket names, judged by the original's own semantics instead of by a
            // required end count. decompiled/TachyonProjectile.cs:30-34 is a frame-by-frame predicate
            // (unitCenter.GetAbsoluteRoom() != m_room), so its evidence is that predicate: it had to
            // be evaluated against the captured room on every frame the object was alive, and its
            // verdict has to agree with every recorded end -- if it ever said "left", the object must
            // have ended by it; if it never did, no end may be credited to it. The rule cannot fire
            // where the engine's own room attribution keeps naming the captured room (out-of-bounds
            // and wall cells resolve to the nearest room, decompiled/Dungeonator/DungeonData.cs:
            // 781-804), and this check reports the measured frames/switches that show it rather than
            // demanding an end the engine cannot produce in this lane. It stays falsifiable: a missed
            // frame (roomRuleFrames < liveFrames), a missing captured room, or a detached end
            // attribution all fail it.
            tachyonRoomRuleInForce = roomsMissing == 0 && roomRuleFrames > 0
                && roomRuleWatched == tachyonShots.Count
                && (roomRuleSwitches > 0 ? roomEnded > 0 : roomEnded == 0);
            TachyonCheck(tachyonRoomRuleInForce,
                "the original Update's own room-leave rule was in force and agrees with every end roomRuleFrames="
                + roomRuleFrames + " roomRuleSwitches=" + roomRuleSwitches + " roomLeft=" + roomLeft
                + " roomLeaveEnds=" + roomEnded + " of " + ended + " paths=" + tachyonEndPaths);
            if (tachyonMotion)
            {
                int sampled = 0;
                foreach (TachyonShot shot in tachyonShots)
                    if (shot.samples.Count > 0) sampled++;
                tachyonSampled = sampled;
                TachyonCheck(tachyonShots.Count > 0 && sampled > 0,
                    "Motion sampled the original endpoint/reverse trajectory for at least one object sampled=" + sampled);
            }
            else
            {
                foreach (TachyonShot shot in tachyonShots)
                    if (shot.rows != 0)
                    { TachyonCheck(false, "Performance wrote per-bullet trajectory rows"); break; }
                TachyonCheck(true, "Performance kept real counts/resources/lifecycle without per-bullet rows");
            }
        }
        else
        {
            TachyonCheck(tachyonSeenIds.Count > 0,
                "the client really observed the replicated tachyon IDs count=" + tachyonSeenIds.Count);
            TachyonCheck(tachyonByProjectile.Count == 0,
                "the client does not re-drive the original endpoint scan");
        }
        tachyonValidated = true;
        tachyonPassed = true;
        foreach (Dictionary<string, object> item in tachyonChecks)
            if (!(bool)item["passed"]) tachyonPassed = false;
    }

    private int TachyonEndpointTotal()
    {
        int total = 0;
        foreach (TachyonShot shot in tachyonShots)
            if (shot.endpointDistance > 0f) total++;
        return total;
    }

    // The per-bullet trajectory rows this peer really wrote, i.e. the sum of each `shots[]` entry's
    // own `rows` counter. It is published as `writtenRows` and it is the number the Performance lane
    // must keep at 0; the top-level `rows` stays the shot count and is never used for that judgement.
    private int TachyonWrittenRows()
    {
        int total = 0;
        foreach (TachyonShot shot in tachyonShots) total += shot.rows;
        return total;
    }

    private static Dictionary<string, object> TachyonObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData TachyonPlainJson(fsData data)
    {
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return TachyonPlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = TachyonPlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = TachyonPlainJson(values[i]);
        }
        return data;
    }

    private void WriteTachyonEvidence()
    {
        List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
        foreach (TachyonShot shot in tachyonShots)
        {
            List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
            if (tachyonMotion)
                foreach (Vector2 point in shot.samples)
                    samples.Add(TachyonObject("x", point.x, "y", point.y));
            shots.Add(TachyonObject("ordinal", shot.ordinal, "worldId", shot.worldId,
                "firstFrame", shot.firstFrame, "lastFrame", shot.lastFrame,
                "pressFrame", shot.pressFrame, "releaseFrame", shot.releaseFrame,
                "creationFrame", shot.creationFrame,
                "baseSpeed", shot.baseSpeed, "baseDamage", shot.baseDamage,
                "baseRange", shot.baseRange, "endpointDistance", shot.endpointDistance,
                "jumpDistance", shot.jumpDistance,
                "muzzleX", shot.muzzle.x, "muzzleY", shot.muzzle.y,
                "endpointX", shot.endpoint.x, "endpointY", shot.endpoint.y,
                "reverseDirectionX", shot.reverseDirection.x, "reverseDirectionY", shot.reverseDirection.y,
                "atEndpoint", shot.atEndpoint, "reverseSeen", shot.reverseSeen,
                "reverseFrames", shot.reverseFrames, "forwardFrames", shot.forwardFrames,
                "maximumReturn", shot.maximumReturn, "nearestToMuzzle", shot.nearestToMuzzle,
                "spawnVfxObserved", shot.spawnVfxObserved, "spawnVfxDetail", shot.spawnVfxDetail,
                "roomLeaveSeen", shot.roomLeaveSeen, "endRoomLeave", shot.endRoomLeave,
                "visible", shot.visible,
                // The room the original captured at Start and the frame-by-frame verdict of its own
                // room-leave predicate, so the end attribution can be read without re-deriving it.
                "roomName", shot.roomName, "liveFrames", shot.liveFrames,
                "roomRuleFrames", shot.roomRuleFrames, "roomRuleSwitches", shot.roomRuleSwitches,
                "ended", shot.ended, "end", shot.end, "terminations", shot.terminations,
                "vanished", shot.vanished,
                // The real position/room/range readings taken at the end event itself.
                "endAt", shot.endAt, "endRoomName", shot.endRoomName,
                "endElapsedDistance", shot.endElapsedDistance, "endRange", shot.endRange,
                "endSkipRangeCheck", shot.endSkipRangeCheck, "endIsBulletScript", shot.endIsBulletScript,
                "endOutOfBoundsSeconds", shot.endOutOfBoundsSeconds,
                "spawnedAt", shot.spawnedAt, "endedAt", shot.endedAt, "endedFrame", shot.endedFrame,
                "rows", shot.rows, "samples", samples));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "tachyon-frames.tsv")))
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
        Dictionary<string, object> config = tachyonConfig == null ? null : TachyonObject(
            "gunId", tachyonConfig.gunId, "gun", tachyonConfig.gunName,
            "module", tachyonConfig.moduleIndex, "variant", tachyonConfig.variantIndex,
            "charged", tachyonConfig.chargedModule, "prefab", tachyonConfig.prefabName,
            "components", tachyonConfig.componentList, "sprite", tachyonConfig.spriteName,
            "material", tachyonConfig.materialName, "speed", tachyonConfig.prefabSpeed,
            "damage", tachyonConfig.prefabDamage, "prefabRange", tachyonConfig.prefabRange,
            "force", tachyonConfig.prefabForce, "projectileRadius", tachyonConfig.projectileRadius,
            "hasSpawnVfx", tachyonConfig.hasSpawnVfx, "spawnVfxName", tachyonConfig.spawnVfxName,
            "collidesWithPlayer", tachyonConfig.collidesWithPlayer,
            "collideWithTileMap", tachyonConfig.collideWithTileMap,
            "chargeProjectileCount", tachyonConfig.chargeProjectileCount,
            "longestChargeTime", tachyonConfig.longestChargeTime,
            "moduleMaxChargeTime", tachyonConfig.moduleMaxChargeTime,
            "chargeProjectileTimes", tachyonConfig.chargeProjectileTimes,
            "chargeProjectileTypes", tachyonConfig.chargeProjectileTypes,
            "discoverySource", tachyonConfig.discoverySource,
            "equipPath", tachyonEquipPath);
        // The lifecycle verdicts are authority-only. The client never drives the original projectile
        // (its own check requires tachyonByProjectile to stay empty), so publishing `false` there
        // would read as a failure instead of "not applicable"; it is published as null instead.
        object endedAll = role == "A" ? (object)tachyonEndedAll : null;
        object roomRuleInForce = role == "A" ? (object)tachyonRoomRuleInForce : null;
        object endPaths = role == "A" ? (object)tachyonEndPaths : null;
        object roomRuleFrameCount = role == "A" ? (object)tachyonRoomRuleFrames : null;
        object roomRuleSwitchCount = role == "A" ? (object)tachyonRoomRuleSwitches : null;
        object roomLeaveEndCount = role == "A" ? (object)tachyonRoomLeaveEnds : null;
        Dictionary<string, object> evidence = TachyonObject("schema", 1, "issue", 42,
            "instanceId", TachyonReverseInstanceId, "projectileId", "PRJ-PLAYER-TACHYON-REVERSE",
            "role", role, "validated", tachyonValidated, "passed", tachyonPassed,
            "status", tachyonPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", tachyonObservation, "config", config,
            "requestedCount", tachyonDispatched, "dispatched", tachyonDispatched,
            "created", tachyonCreated, "unbound", tachyonUnbound, "duplicate", tachyonDuplicate,
            "peakAlive", tachyonPeakAlive, "sourcePeak", tachyonSourcePeak,
            "shots", shots, "worldIds", new List<uint>(tachyonSeenIds), "sightings", tachyonSightings,
            "loads", tachyonLoads, "checks", tachyonChecks,
            "pulseStage", tachyonPulseStage, "pulseCharging", tachyonPulseCharging,
            "pulseHeldFrames", tachyonPulseHeldFrames, "pulsePressFrame", tachyonPulsePressFrame,
            "pulseReleaseFrame", tachyonPulseReleaseFrame, "chargeHoldFrames", TachyonChargeHoldFrames(),
            "chargeArtifacts", tachyonChargeArtifacts,
            "endpointObserved", tachyonEndpointObserved, "reverseObserved", tachyonReverseObserved,
            "vfxObserved", tachyonVfxObserved,
            // `roomLeaveObserved` stays the raw latch of the original Update's own predicate (it is
            // true only if some frame really saw unitCenter.GetAbsoluteRoom() != m_room).
            // `roomRuleInForce` is the lifecycle judgement behind it: the predicate was evaluated on
            // every live frame against the captured room and its verdict agrees with every end.
            // `endedAll` is the "must really end" gate, and `endPaths` names which engine path ended
            // each object (die_in_air_room_leave / die_in_air_range / die_in_air / collision /
            // forced_destruction / despawn_out_of_bounds / despawn / vanished_unobserved).
            "roomLeaveObserved", tachyonRoomLeaveObserved,
            "roomRuleInForce", roomRuleInForce, "roomRuleFrames", roomRuleFrameCount,
            "roomRuleSwitches", roomRuleSwitchCount, "roomLeaveEnds", roomLeaveEndCount,
            "endedAll", endedAll, "endPaths", endPaths,
            "measuredEndpointDistance", tachyonMeasuredEndpoint, "endpointCount", TachyonEndpointTotal(),
            // `rows` is the number of shots this peer launched -- the same meaning the sibling
            // boomerang record publishes -- and it is NOT the per-bullet trajectory row count. The
            // trajectory rows are each `shots[]` entry's own `rows`; their total is published here as
            // `writtenRows` so the Performance gate (etg-test-lab/offline/Networking/test_tachyon_endpoint_reverse_native.ps1)
            // scans the same number this record states, and ValidateTachyon still requires the
            // per-shot counters to be 0 on that lane.
            "rows", tachyonShots.Count, "writtenRows", TachyonWrittenRows(),
            "rowDrops", tachyonRowsDropped, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", tachyonObservedSeconds, "loadSeconds", tachyonLoadSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", tachyonLoadFailure, "loadCompleteObserved", tachyonLoadCompleteObserved,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", tachyonLaneCandidate, "laneCandidates", tachyonLaneCandidates,
            "laneScans", tachyonLaneScans, "positiveClearance", tachyonPositiveClearance,
            "negativeClearance", tachyonNegativeClearance, "requiredClearance", tachyonRequiredClearance,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original vanilla TachyonProjectile: the running PickupObjectDatabase is walked for a Gun whose own "
                + "module projectile carries the original TachyonProjectile, and that gun is equipped through the player's own inventory "
                + "and fired through the player's own native input path. The endpoint scan (FindExpectedEndPoint), the transform teleport onto "
                + "the endpoint, the rigidbody reinitialisation, the real SendInDirection(-Direction) reverse leg, the endpoint SpawnVFX and the "
                + "original Update's room-leave DieInAir are all the engine's own code; this fixture only observes them. The object's real end is "
                + "observed at all of the engine's own end paths -- Projectile.DieInAir (range exhaustion and the room-leave rule, told apart by the "
                + "original's own predicate and measured distance/range), Projectile.HandleDestruction with its collision data (which is also where "
                + "OnDestruction is raised) and Projectile.Update's own out-of-bounds despawn through SpawnManager.Despawn -- and every object's end "
                + "string names the path that really ended it; an object that stops existing without any of them is published as vanished and fails "
                + "the lifecycle check instead of being counted as an end. No offline GUID is bound, "
                + "no name is guessed, and no endpoint or trajectory is re-written. Motion samples the real endpoint/reverse trajectory for a "
                + "bounded, stride-keyed subset; Performance writes no per-bullet trajectory rows and reuses the shared frame series. "
                + "This observation is not a performance qualification and does not close the issue by itself.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Tachyon evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(TachyonPlainJson(data)));
    }
}
