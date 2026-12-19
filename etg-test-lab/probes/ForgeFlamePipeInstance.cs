// #74 (parent #23 / #14): the original vanilla `ForgeFlamePipeController` -- a *hit-activated
// contact zone*, not a flying projectile.
//
// What the original component really does (decompiled/ForgeFlamePipeController.cs):
//   * `Start()` combines `HandleRigidbodyCollision` onto `specRigidbody.OnRigidbodyCollision` and
//     `HandleBeamCollision` onto `specRigidbody.OnBeamCollision`. Both are the engine's own
//     delegates; nothing else ever latches this component.
//   * `HandleRigidbodyCollision` (`:38`) latches `m_hasBurst` only when the *other* rigidbody
//     really carries a `Projectile` (`rigidbodyCollision.OtherRigidbody.projectile`).
//     `HandleBeamCollision` (`:47`) latches on any beam hit. Both then `StartCoroutine(HandleBurst())`.
//   * `HandleBurst` (`:56`) sets the pipe's own broken sprite (`EndSpriteName`), posts the fire
//     loop, and for `TimeToSpew` seconds accumulates `BraveTime.DeltaTime`. Whenever its own
//     `bulletTimer` reaches zero it enables its `vfxAnimators`, plays `LoopAnimationName`, emits a
//     `GlobalSparksDoer.DoLinearParticleBurst(..., EMBERS_SWIRLING)` along
//     `ShootPoint.position + DirectionToSpew * 2`, and walks
//     `specRigidbody.PixelColliders[1].TriggerCollisions` applying
//     `DamageToEnemies` to every `AIActor` and `0.5` to every other `GameActor`, both as
//     `CoreDamageTypes.Fire` / `DamageCategory.Environment`. Then `bulletTimer += TimeBetweenBullets`.
//   * Once `TimeToSpew` elapses it plays `OutAnimationName` and disables the vfx renderers.
//   * `FireBullet()` (`:108`) is never called from `HandleBurst`. Whether an external animation
//     event invokes it is *not verified here* and is recorded as uncovered, exactly as the ticket
//     requires -- the presence of the method is never treated as a flying projectile path.
//
// Why the activation is reachable without inventing anything:
//   * The shipped pipe prefab is `FlamePipe_SpraysRight` / `_SpraysLeft` / `_SpraysDown` from
//     `dungeons/base_forge`, and it carries TWO pixel colliders: `[0]` on `CollisionLayer 6`
//     (HighObstacle), `IsTrigger = 0`; `[1]` on `CollisionLayer 4` (Projectile), `IsTrigger = 1`.
//   * `PhysicsEngine` only raises `OnRigidbodyCollision` for a NON-trigger collision
//     (`PhysicsEngine.cs:1506/1523`, `CollisionData.IsTriggerCollision`). So the reachable latch is
//     a real projectile hitting the pipe's own `[0]` body collider -- `matrix[4]` (Projectile)
//     includes HighObstacle, so an ordinary player bullet does collide with it and the engine calls
//     the pipe's handler with `OtherRigidbody.projectile` set. That is the vanilla activation, and
//     this entry drives it with the player's own native input path rather than a private call.
//   * The damage list is `PixelColliders[1]`, whose layer is Projectile: `matrix[0]` (PlayerHitBox)
//     and `matrix[2]` (EnemyHitBox) both include Projectile, so a real player body and a real
//     enemy body standing in the band really do land in that trigger list.
//
// How the drive works after the #74 activation-input failure (task-153)
//   * The primary drive is the trap's own damage geometry: the player's real body is warped onto
//     the placed pipe's own `PixelColliders[trigger]` rect (read back from the live collider, never
//     an offline offset) and held there while the fixture samples the real trigger list, the
//     component's own state and every damage row. That is how the flame band is meant to be
//     measured, and it needs no shooting input at all.
//   * The player's own shot is kept as the CONTROL record, never as the primary drive: the
//     component's own only latch path is a real projectile/beam hitting its non-trigger collider
//     (`HandleRigidbodyCollision` requires `OtherRigidbody.projectile`), so a trigger hold alone
//     does not start a burst in the shipped component. Nothing here calls `HandleBurst`,
//     `FireBullet` or any other private method, and nothing spawns a projectile directly; the
//     fixture only reports which native path really started a burst (`activationSource`).
//   * The player is armed, when the probe's own character-select run start left it without a
//     weapon, only through its own native inventory path and its own serialized `startingGunIds`
//     (`inventory.AddGunToInventory`, the same call `PlayerController.ResetToFactorySettings`
//     makes). No projectile is fabricated and the weapon's fire methods are never touched.
//
// Boundaries (what this file does NOT claim)
//   * No offline prefab name, GUID or BulletBank key is bound here. The prefab is discovered at
//     runtime by actively opening the game's own forge-floor resource
//     (`DungeonDatabase.GetOrLoadByName("Base_Forge")`, then the flow resource, then a scan of the
//     `dungeons/base_forge` bundle) and keeping the `placedObjects[].nonenemyBehaviour` whose own
//     game object really carries a `ForgeFlamePipeController`. The live dungeon's own flows are only
//     a last-resort fallback: `Dungeon.PostDungeonGenerationCleanup()` unloads them before a ready
//     room is ever observed. The published prefab name, its serialized field values, its
//     sprite/animation names, its `ShootPoint` and its collider shapes are the ones the real prefab
//     returned; one real runtime copy is held because the loaded resource may be unloaded, and
//     placement uses the game's own `DungeonPlaceableBehaviour.InstantiateObject` on it. A
//     decompiled default or a bank key is never published as a prefab value.
//   * `FireBullet` and any external animation event that might call it: uncovered, published as
//     such, never asserted.
//   * Damage and collision are never weakened. The player's health floor is raised only so the run
//     is not cut short, and both peers keep normal damage authority. The fixed target's own AI is
//     held still so the contact band is a measurement against a stationary body, not so it can
//     avoid the fire.
//   * Two peers each place their own copy of the discovered prefab through the engine's own
//     `DungeonPlaceableBehaviour.InstantiateObject` path at the same deterministic cell, and both
//     publish the room, the layout hash and the cell. Only the authority drives the activation
//     input; the client must show that it never drove it itself.
//   * Performance never writes per-pipe timeline rows; it keeps the real counts, the real resource
//     identity and the lifecycle, and reuses the shared low-overhead frame series.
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
    private const string ForgeFlamePipeInstanceId = "forge-flame-pipe-contact";
    private const string ForgeFlamePipeEntryId = "AREA-ENV-FORGE-FLAME";
    // The original's own damage split, read-back only. They are compared against, never written:
    // a pipe whose live component reports different values simply fails the profile check instead
    // of being silently accepted.
    private const float ForgeFlamePipeEnemyDamage = 6f;
    private const float ForgeFlamePipePlayerDamage = 0.5f;
    // How far along the spew direction the fixture stands its two real bodies. The shipped trigger
    // collider `[1]` is `ManualOffset(15,7) 29x8` pixels for SpraysRight, i.e. the band covers
    // roughly 0.94..2.75 units ahead of the pipe; 1.5 and 2.6 both fall inside that band, and the
    // discovered collider is published so a run where it does not is visible.
    private const float ForgeFlamePipeTargetDistance = 1.5f;
    private const float ForgeFlamePipePlayerDistance = 2.6f;
    // The bounded per-pipe timeline is a *row* budget, not a time limit: it is derived from the
    // request below and a drop is routed into the uncovered machinery, never absorbed.
    private const int ForgeFlamePipeMinimumRowCap = 4096;

    private bool ForgeFlamePipeMode { get { return projectileInstanceId == ForgeFlamePipeInstanceId; } }

    // The real runtime discovery result: the identity of the original flame pipe.
    private sealed class ForgeFlamePipeConfig
    {
        public DungeonPlaceableBehaviour behaviour;
        public string prefabName;
        public string componentList;
        public int prototypeIndex, placedIndex, placedLayer, reachedFromAdditionalLayer;
        public float damageToEnemies, timeToSpew, coneAngle, timeBetweenBullets;
        public int direction;
        public string directionName;
        public string endSpriteName, loopAnimationName, outAnimationName;
        public int vfxCount;
        public string vfxSummary;
        public string shootPointPath;
        public int colliderCount, triggerColliderCount, obstacleColliderCount;
        public string colliderSummary;
        public string discoverySource;
        public int prototypesScanned, placedScanned, pipesFound;
        public string sortedKeys;
    }

    // One real pipe the engine's own placement path instantiated in this room.
    private sealed class ForgeFlamePipeRecord
    {
        public int ordinal;
        public GameObject instance;
        public ForgeFlamePipeController controller;
        public SpeculativeRigidbody rigidbody;
        public string prefabName, components;
        public Vector2 spawnPosition;
        public IntVector2 spawnCell;
        public bool positionMatchesCell;
        public float damageToEnemies, timeToSpew, coneAngle, timeBetweenBullets;
        public int direction; public string directionName;
        public string endSpriteName, loopAnimationName, outAnimationName;
        public string shootPointPath;
        public Vector3 shootPointPosition;
        public bool shootPointResolved;
        public int colliderCount, triggerColliderCount;
        public string colliderSummary;
        public int triggerColliderIndex = -1, triggerColliderWidth, triggerColliderHeight;
        public int triggerColliderOffsetX, triggerColliderOffsetY, triggerColliderLayer;
        public bool triggerColliderIsTrigger;
        // activation, observed only through the component's own two delegates
        public int rigidbodyCalls, rigidbodyProjectileCalls, beamCalls;
        public int latchedFrame = -1;
        public float latchedAt;
        public uint activatorWorldId;
        public string activatorPrefab, activatorComponents;
        public bool activatorWasProjectile, activatorWasBeam;
        public int burstStarts, burstStops;
        public float burstStartedAt;
        public int burstStartFrame = -1;
        // per-frame
        public int framesObserved, framesRendererOn, framesRendererOff, framesNonZeroTriggerCount;
        public int maxTriggerCount, triggerFrames;
        public int loopClipPlayed, outClipPlayed;
        public int exitFrame = -1;
        public float exitAt;
        public int symbolsAtExit;
        public int listRows, listRowsDropped;
        public readonly HashSet<SpeculativeRigidbody> contactBodies = new HashSet<SpeculativeRigidbody>();
        public readonly HashSet<string> contactBodyNames = new HashSet<string>();
        public int damageEvents, damageRowsDropped;
        public float damageTotal, enemyDamageTotal, playerDamageTotal;
        public int enemyDamageEvents, playerDamageEvents;
        public readonly List<Dictionary<string, object>> damageRows = new List<Dictionary<string, object>>();
        public int unattributedDamageEvents;
        public bool fireSpriteSet;
        public string liveSpriteName;
        // #74 D3: the drive is per pipe, so every pipe publishes how many real presses were aimed
        // at it and on which frame the press happened.
        public int driveAttempts;
        public int drivePressFrame = -1;
        // #74 drive fix: the primary drive holds the player's real body on this pipe's own trigger
        // collider and samples what the component and the trigger list really do; the player's own
        // shot stays as the control record and says which path really latched the burst.
        public int triggerHoldFrames, triggerHoldOverlaps;
        public int triggerHoldFirstOverlapFrame = -1;
        public bool triggerHoldLatched;
        public int fireBulletCalls;
        public string activationSource = "none";
    }

    // Every spark burst the original `HandleBurst` asked for, with the real origin it asked for it
    // at, so a burst can be attributed to the pipe that is really spewing.
    private sealed class ForgeFlamePipeSparks
    {
        public float at;
        public int frame;
        public Vector3 from, to;
        public int count;
        public int attributed;
    }

    private bool forgeFlamePipeRunning, forgeFlamePipeMotion, forgeFlamePipeValidated, forgeFlamePipePassed;
    private bool forgeFlamePipeHarnessFailed;
    private string forgeFlamePipeHarnessReason;
    private ForgeFlamePipeConfig forgeFlamePipeConfig;
    private readonly List<ForgeFlamePipeRecord> forgeFlamePipeRecords = new List<ForgeFlamePipeRecord>();
    private readonly Dictionary<ForgeFlamePipeController, ForgeFlamePipeRecord> forgeFlamePipeByObject =
        new Dictionary<ForgeFlamePipeController, ForgeFlamePipeRecord>();
    private readonly List<GameObject> forgeFlamePipeOwned = new List<GameObject>();
    private readonly List<Dictionary<string, object>> forgeFlamePipeChecks = new List<Dictionary<string, object>>();
    private readonly Dictionary<string, List<Dictionary<string, object>>> forgeFlamePipeGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> forgeFlamePipeGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<string> forgeFlamePipeUnobserved = new List<string>();
    private bool forgeFlamePipeUncovered;
    private readonly List<string> forgeFlamePipeUncoveredItems = new List<string>();
    private readonly List<ForgeFlamePipeSparks> forgeFlamePipeSparks = new List<ForgeFlamePipeSparks>();
    private int forgeFlamePipeSparksDropped;
    private readonly List<uint> forgeFlamePipeSeenIds = new List<uint>();
    private readonly List<Dictionary<string, object>> forgeFlamePipeRemoteRows = new List<Dictionary<string, object>>();
    private int forgeFlamePipeRemoteReceived, forgeFlamePipeRemoteSampled;
    private int forgeFlamePipeRemoteMissingSprite, forgeFlamePipeRemoteRendererDisabled;
    private int forgeFlamePipeRemoteOnScreen;
    private int forgeFlamePipeRemoteRowsDropped, forgeFlamePipeRemoteRowCap;
    private readonly List<float> forgeFlamePipeFrameTimes = new List<float>();
    private readonly List<Dictionary<string, object>> forgeFlamePipeInFireCaptures = new List<Dictionary<string, object>>();
    private float forgeFlamePipeNextCaptureAt;
    private int forgeFlamePipeCaptureFailed, forgeFlamePipeCaptureRequested;
    private int forgeFlamePipeCameraFrames, forgeFlamePipeCameraOnScreen;
    private int forgeFlamePipeNonFinite;
    private int forgeFlamePipeRowCap, forgeFlamePipeRowsDropped, forgeFlamePipeTimelineRows;
    private float forgeFlamePipeObservedSeconds, forgeFlamePipeStartedAt;
    private int forgeFlamePipeRequested;
    private string forgeFlamePipeRoomName, forgeFlamePipeLayoutHash;
    private int forgeFlamePipeRoomIndex = -1, forgeFlamePipePrototypeIndex = -1;
    private string forgeFlamePipePlacementSource;
    private int forgeFlamePipePlacementCandidates, forgeFlamePipePlacementScans;
    private AIActor forgeFlamePipeTarget;
    private Vector2 forgeFlamePipeTargetPosition;
    private int forgeFlamePipeTargetFramesNonZeroVelocity;
    // #74 D3: every placed pipe is activated by its own real bullet, in placement order, and each
    // pipe keeps one real damageable body inside its own trigger band. The player itself stays in
    // the first pipe's band for the whole drive, so the original's own 0.5 player-damage row is
    // still observed and is not replaced by the per-pipe enemy bodies.
    private readonly List<AIActor> forgeFlamePipeTargets = new List<AIActor>();
    private readonly List<Vector2> forgeFlamePipeTargetPositions = new List<Vector2>();
    private PlayerController forgeFlamePipePlayer;
    private int forgeFlamePipePulseStage;
    private Vector2 forgeFlamePipePulseAim;
    private int forgeFlamePipePulseFrames, forgeFlamePipePulsePressFrame, forgeFlamePipePulseReleaseFrame;
    private int forgeFlamePipeDriveAttempts, forgeFlamePipeProjectileCreated;
    private int forgeFlamePipePulsePipe = -1;
    private int forgeFlamePipePulseLatchFrame = -1;
    private readonly List<Dictionary<string, object>> forgeFlamePipeLoads = new List<Dictionary<string, object>>();
    private string forgeFlamePipeSelectorSource;
    private int forgeFlamePipeLatchSequence;

    // ---- the drive fix (task-153) ------------------------------------------------------------
    // Primary drive: hold the player's real body on the placed pipe's own trigger collider, where
    // the original's damage band really is, and sample the real trigger list/component state. The
    // player's own shot is the control record below. Nothing here starts a burst by hand.
    private const float ForgeFlamePipeTriggerHoldSeconds = 3f;
    private const int ForgeFlamePipeTriggerHoldSampleEvery = 12;
    private const int ForgeFlamePipeTriggerHoldRowsCap = 96;
    private bool forgeFlamePipeTriggerHoldStarted, forgeFlamePipeTriggerHoldDone;
    private float forgeFlamePipeTriggerHoldStartedAt;
    private int forgeFlamePipeTriggerHoldFrames, forgeFlamePipeTriggerHoldOverlaps, forgeFlamePipeTriggerHoldLatched;
    private int forgeFlamePipeTriggerHoldFirstOverlapFrame = -1, forgeFlamePipeTriggerHoldFirstLatchFrame = -1;
    private int forgeFlamePipeTriggerHoldRowsDropped;
    private readonly List<Dictionary<string, object>> forgeFlamePipeTriggerHoldRows =
        new List<Dictionary<string, object>>();
    private string forgeFlamePipeActivationSource = "none";
    private int forgeFlamePipeFireBulletCalls;
    private bool forgeFlamePipePlayerArmed;
    private readonly List<Dictionary<string, object>> forgeFlamePipePlayerArmRows =
        new List<Dictionary<string, object>>();
    // D6（momus-74）：control-fire 0 弹丸时的真实备选激活源 —— 先等玩家输入真正可用，再退到
    // 真实 beam 武器（原版 HandleBeamCollision 同样 latch，不产生 Projectile）。禁止伪造 Projectile、
    // 禁止调 private HandleBurst/FireBullet。
    private bool forgeFlamePipeControlReady, forgeFlamePipeBeamAttempted, forgeFlamePipeBeamFiring;
    private int forgeFlamePipeControlWaitFrames, forgeFlamePipeControlReadyFrame = -1;
    private string forgeFlamePipeBeamGunName, forgeFlamePipeBeamSkip;
    private int forgeFlamePipeBeamFrames, forgeFlamePipeBeamStartFrame = -1;
    private readonly List<Dictionary<string, object>> forgeFlamePipeControlRows =
        new List<Dictionary<string, object>>();

    private static readonly FieldInfo ForgeFlamePipeLatchedField =
        AccessTools.Field(typeof(ForgeFlamePipeController), "m_hasBurst");

    // #74 fixture adaptation (discovery sampling): the floor's own flow assets are unloaded by
    // `Dungeon.PostDungeonGenerationCleanup()` before this driver observes, so a discovery executed
    // from the finished room reads an empty live dungeon -- the two Motion runs measured exactly
    // "0 room prototypes and 0 placed objects". The prefab is therefore constructed ACTIVELY from
    // the game's own resource databases: the forge floor's Dungeon asset carries the very
    // `SemioticDungeonGenSettings.flows` the native generator builds forge rooms from. The fixture
    // keeps one real runtime copy of the discovered prefab because the loaded resource may be
    // unloaded again, and the plugin placement still goes through the game's own
    // `DungeonPlaceableBehaviour.InstantiateObject` path on that copy.
    // These are the game's own resource identifiers (a floor resource and its asset bundle), never
    // the flame pipe's prefab name, GUID or BulletBank key.
    private const string ForgeFlamePipeDungeonResource = "Base_Forge";
    private const string ForgeFlamePipeDungeonBundle = "dungeons/base_forge";
    private static GameObject forgeFlamePipeTemplateCopy;

    // ---- discovery ----------------------------------------------------------------
    // The room prototypes the live dungeon carries, reached exactly the way the engine reaches them
    // (`Dungeon.PatternSettings.flows`), never from an asset name or a decompiled default. This is
    // only the last-resort fallback: `Dungeon.PostDungeonGenerationCleanup()` unloads these flows
    // and nulls `Dungeon.PatternSettings` as soon as the floor is assembled, so a ready room
    // normally reads an empty live dungeon.
    private static List<PrototypeDungeonRoom> ForgeFlamePipeCollectPrototypes()
    {
        List<PrototypeDungeonRoom> into = new List<PrototypeDungeonRoom>();
        Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
        if (dungeon == null || dungeon.PatternSettings == null || dungeon.PatternSettings.flows == null) return into;
        HashSet<object> seen = new HashSet<object>();
        foreach (DungeonFlow flow in dungeon.PatternSettings.flows)
            ForgeFlamePipeWalkFlow(flow, into, seen, 0);
        return into;
    }

    private static void ForgeFlamePipeWalkFlow(object node, List<PrototypeDungeonRoom> into, HashSet<object> seen, int depth)
    {
        if (node == null || depth > 5) return;
        PrototypeDungeonRoom room = node as PrototypeDungeonRoom;
        if (room != null) { into.Add(room); return; }
        GenericRoomTable table = node as GenericRoomTable;
        if (table != null)
        {
            if (table.includedRooms != null && table.includedRooms.elements != null)
                foreach (WeightedRoom entry in table.includedRooms.elements)
                    if (entry != null && entry.room != null) into.Add(entry.room);
            if (table.includedRoomTables != null)
                foreach (GenericRoomTable nested in table.includedRoomTables)
                    ForgeFlamePipeWalkFlow(nested, into, seen, depth + 1);
            return;
        }
        bool walkable = node is DungeonFlow || node is DungeonFlowNode || node is WeightedRoom
            || node is WeightedRoomCollection || node is ProceduralFlowModifierData
            || (node is ScriptableObject && !(node is MonoBehaviour));
        if (!walkable) return;
        if (!seen.Add(node)) return;
        System.Collections.IEnumerable sequence = node as System.Collections.IEnumerable;
        if (sequence != null && !(node is string))
        {
            foreach (object item in sequence) ForgeFlamePipeWalkFlow(item, into, seen, depth + 1);
            return;
        }
        foreach (FieldInfo field in node.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            object value = null;
            try { value = field.GetValue(node); }
            catch (Exception) { continue; }
            ForgeFlamePipeWalkFlow(value, into, seen, depth + 1);
        }
    }

    // Keeps the first placed object, ordered by prefab name then by prototype name, whose own game
    // object really carries a `ForgeFlamePipeController`. Both peers walk the same data and apply
    // the same total order, so both keep the same prefab.
    private static bool ForgeFlamePipeDiscoverConfig(List<PrototypeDungeonRoom> prototypes, string source,
        out ForgeFlamePipeConfig config, out string failure)
    {
        config = null;
        failure = null;
        SortedDictionary<string, ForgeFlamePipeConfig> matches =
            new SortedDictionary<string, ForgeFlamePipeConfig>(StringComparer.Ordinal);
        int placedScanned = 0;
        for (int p = 0; p < prototypes.Count; p++)
        {
            PrototypeDungeonRoom prototype = prototypes[p];
            if (prototype == null) continue;
            ForgeFlamePipeScanLayer(prototype, prototype.placedObjects, p, 0, ref placedScanned, matches);
            if (prototype.additionalObjectLayers == null) continue;
            for (int layer = 0; layer < prototype.additionalObjectLayers.Count; layer++)
            {
                PrototypeRoomObjectLayer additional = prototype.additionalObjectLayers[layer];
                if (additional == null) continue;
                ForgeFlamePipeScanLayer(prototype, additional.placedObjects, p, layer + 1, ref placedScanned, matches);
            }
        }
        if (matches.Count == 0)
        {
            failure = source + ": its " + prototypes.Count + " room prototypes and " + placedScanned
                + " placed objects carry no DungeonPlaceableBehaviour with a real ForgeFlamePipeController";
            return false;
        }
        StringBuilder keys = new StringBuilder();
        foreach (KeyValuePair<string, ForgeFlamePipeConfig> pair in matches)
        {
            if (keys.Length > 0) keys.Append('|');
            keys.Append(pair.Key);
        }
        ForgeFlamePipeConfig found = null;
        foreach (KeyValuePair<string, ForgeFlamePipeConfig> pair in matches) { found = pair.Value; break; }
        found.sortedKeys = keys.ToString();
        found.prototypesScanned = prototypes.Count;
        found.placedScanned = placedScanned;
        found.pipesFound = matches.Count;
        found.discoverySource = source + " -> PrototypeDungeonRoom.placedObjects[]"
            + " and .additionalObjectLayers[].placedObjects[] -> PrototypePlacedObjectData.nonenemyBehaviour"
            + " -> GetComponent<ForgeFlamePipeController>(); first in ordinal order of "
            + matches.Count + " hit(s)";
        config = found;
        return true;
    }

    private static List<PrototypeDungeonRoom> ForgeFlamePipeUniquePrototypes(List<PrototypeDungeonRoom> prototypes)
    {
        List<PrototypeDungeonRoom> unique = new List<PrototypeDungeonRoom>();
        HashSet<object> seen = new HashSet<object>();
        if (prototypes == null) return unique;
        foreach (PrototypeDungeonRoom prototype in prototypes)
            if (prototype != null && seen.Add(prototype)) unique.Add(prototype);
        return unique;
    }

    private static List<PrototypeDungeonRoom> ForgeFlamePipePrototypesOfFlows(List<DungeonFlow> flows)
    {
        List<PrototypeDungeonRoom> prototypes = new List<PrototypeDungeonRoom>();
        HashSet<object> seen = new HashSet<object>();
        if (flows != null)
            foreach (DungeonFlow flow in flows)
                ForgeFlamePipeWalkFlow(flow, prototypes, seen, 0);
        return ForgeFlamePipeUniquePrototypes(prototypes);
    }

    // #74 fixture adaptation: actively construct the prefab from the game's own resource databases
    // instead of depending on which placements a live floor happened to carry (or on how late the
    // driver observes it). Every source below is the game's own data; the flame pipe's prefab name,
    // GUID and BulletBank key are still never used.
    private static bool ForgeFlamePipeDiscoverActive(out ForgeFlamePipeConfig config, out string failure)
    {
        config = null;
        failure = null;
        // 1) The forge floor's Dungeon resource: its own SemioticDungeonGenSettings carries the very
        //    flow/room prototypes the native generator builds forge rooms from. Read-only here.
        try
        {
            Dungeon resource = DungeonDatabase.GetOrLoadByName(ForgeFlamePipeDungeonResource);
            if (resource != null && resource.PatternSettings != null
                && resource.PatternSettings.flows != null && resource.PatternSettings.flows.Count > 0)
            {
                List<PrototypeDungeonRoom> prototypes =
                    ForgeFlamePipePrototypesOfFlows(resource.PatternSettings.flows);
                if (ForgeFlamePipeDiscoverConfig(prototypes,
                        "DungeonDatabase.GetOrLoadByName(" + ForgeFlamePipeDungeonResource
                        + ") -> Dungeon.PatternSettings.flows", out config, out failure)
                    && ForgeFlamePipeHoldPrefabCopy(config, out failure))
                    return true;
            }
            else if (failure == null)
            {
                failure = "DungeonDatabase.GetOrLoadByName(" + ForgeFlamePipeDungeonResource
                    + ") returned no SemioticDungeonGenSettings.flows";
            }
        }
        catch (Exception error)
        {
            failure = "loading the " + ForgeFlamePipeDungeonResource + " dungeon resource threw: "
                + error.Message;
        }
        // 2) The flow resource database, in case only the flow asset is loadable by that name.
        try
        {
            DungeonFlow flow = FlowDatabase.GetOrLoadByName(ForgeFlamePipeDungeonResource);
            if (flow != null)
            {
                List<PrototypeDungeonRoom> prototypes = ForgeFlamePipePrototypesOfFlows(
                    new List<DungeonFlow> { flow });
                if (ForgeFlamePipeDiscoverConfig(prototypes,
                        "FlowDatabase.GetOrLoadByName(" + ForgeFlamePipeDungeonResource + ")",
                        out config, out failure)
                    && ForgeFlamePipeHoldPrefabCopy(config, out failure))
                    return true;
            }
        }
        catch (Exception error)
        {
            failure = (failure == null ? "" : failure + "; ")
                + "loading the " + ForgeFlamePipeDungeonResource + " flow resource threw: " + error.Message;
        }
        // 3) Last resource path: scan the forge dungeon asset bundle for the real prefabs themselves.
        try
        {
            AssetBundle bundle = ResourceManager.LoadAssetBundle(ForgeFlamePipeDungeonBundle);
            UnityEngine.Object[] assets = bundle == null ? null : bundle.LoadAllAssets(typeof(GameObject));
            List<GameObject> hits = new List<GameObject>();
            int scanned = 0;
            if (assets != null)
                foreach (UnityEngine.Object asset in assets)
                {
                    GameObject candidate = asset as GameObject;
                    if (candidate == null) continue;
                    scanned++;
                    if (candidate.GetComponent<ForgeFlamePipeController>() == null
                        && candidate.GetComponentInChildren<ForgeFlamePipeController>(true) == null) continue;
                    hits.Add(candidate);
                }
            if (hits.Count > 0)
            {
                hits.Sort(delegate(GameObject a, GameObject b) { return String.CompareOrdinal(a.name, b.name); });
                List<ForgeFlamePipeConfig> foundConfigs = new List<ForgeFlamePipeConfig>();
                foreach (GameObject hit in hits)
                {
                    DungeonPlaceableBehaviour behaviour = hit.GetComponent<DungeonPlaceableBehaviour>();
                    if (behaviour == null) behaviour = hit.GetComponentInChildren<DungeonPlaceableBehaviour>(true);
                    ForgeFlamePipeConfig candidateConfig = ForgeFlamePipeDescribePrefab(behaviour);
                    if (candidateConfig != null) foundConfigs.Add(candidateConfig);
                }
                if (foundConfigs.Count > 0)
                {
                    ForgeFlamePipeConfig found = foundConfigs[0];
                    StringBuilder keys = new StringBuilder();
                    for (int i = 0; i < foundConfigs.Count; i++)
                    {
                        if (i > 0) keys.Append('|');
                        keys.Append(foundConfigs[i].prefabName);
                    }
                    found.sortedKeys = keys.ToString();
                    found.prototypesScanned = Math.Max(1, scanned);
                    found.placedScanned = foundConfigs.Count;
                    found.pipesFound = foundConfigs.Count;
                    found.discoverySource = "ResourceManager.LoadAssetBundle(" + ForgeFlamePipeDungeonBundle
                        + ") -> AssetBundle.LoadAllAssets(GameObject) -> the GameObject carrying a real"
                        + " ForgeFlamePipeController; first in ordinal order of " + foundConfigs.Count
                        + " hit(s) among " + scanned + " scanned GameObject asset(s)";
                    if (ForgeFlamePipeHoldPrefabCopy(found, out failure))
                    {
                        config = found;
                        return true;
                    }
                }
            }
            failure = (failure == null ? "" : failure + "; ")
                + "the " + ForgeFlamePipeDungeonBundle + " bundle scan found no ForgeFlamePipeController prefab"
                + (assets == null ? " (bundle unavailable)" : " among " + scanned + " GameObject asset(s)");
        }
        catch (Exception error)
        {
            failure = (failure == null ? "" : failure + "; ")
                + "scanning the " + ForgeFlamePipeDungeonBundle + " bundle threw: " + error.Message;
        }
        return false;
    }

    // Holds one real runtime copy of the discovered prefab, because the resource it was discovered
    // from may be unloaded again. The copy is inactive so no trap logic runs outside a room; the
    // instance the game's placement path creates from it is activated by the caller.
    private static bool ForgeFlamePipeHoldPrefabCopy(ForgeFlamePipeConfig config, out string failure)
    {
        failure = null;
        if (config == null || config.behaviour == null)
        {
            failure = "the discovered prefab has no DungeonPlaceableBehaviour to copy";
            return false;
        }
        try
        {
            GameObject template = UnityEngine.Object.Instantiate(config.behaviour.gameObject);
            template.name = config.prefabName + "#forgeflamepipe-runtime-template";
            template.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(template);
            DungeonPlaceableBehaviour behaviour = template.GetComponent<DungeonPlaceableBehaviour>();
            if (behaviour == null) behaviour = template.GetComponentInChildren<DungeonPlaceableBehaviour>(true);
            if (behaviour == null)
            {
                UnityEngine.Object.Destroy(template);
                failure = "the runtime prefab copy carries no DungeonPlaceableBehaviour";
                return false;
            }
            config.behaviour = behaviour;
            if (forgeFlamePipeTemplateCopy != null) UnityEngine.Object.Destroy(forgeFlamePipeTemplateCopy);
            forgeFlamePipeTemplateCopy = template;
            return true;
        }
        catch (Exception error)
        {
            failure = "copying the discovered prefab threw: " + error.Message;
            return false;
        }
    }

    private static bool DiscoverForgeFlamePipeConfig(out ForgeFlamePipeConfig config, out string failure)
    {
        // Active construction from the game's own resources first: it never depends on which
        // placements a live floor happened to carry, nor on how late this driver observes.
        if (ForgeFlamePipeDiscoverActive(out config, out failure)) return true;
        // Last resort only: a floor that is still being assembled keeps its flows readable.
        List<PrototypeDungeonRoom> live = ForgeFlamePipeCollectPrototypes();
        if (live.Count > 0 && ForgeFlamePipeDiscoverConfig(live,
                "the live Dungeon.PatternSettings.flows", out config, out failure)
            && ForgeFlamePipeHoldPrefabCopy(config, out failure))
            return true;
        config = null;
        return false;
    }

    private static void ForgeFlamePipeScanLayer(PrototypeDungeonRoom prototype,
        List<PrototypePlacedObjectData> placedObjects, int prototypeIndex, int layer,
        ref int placedScanned, SortedDictionary<string, ForgeFlamePipeConfig> into)
    {
        if (placedObjects == null) return;
        for (int i = 0; i < placedObjects.Count; i++)
        {
            PrototypePlacedObjectData placed = placedObjects[i];
            if (placed == null) continue;
            placedScanned++;
            DungeonPlaceableBehaviour behaviour = placed.nonenemyBehaviour;
            if (behaviour == null) continue;
            ForgeFlamePipeConfig candidate = ForgeFlamePipeDescribePrefab(behaviour);
            if (candidate == null) continue;
            candidate.prototypeIndex = prototypeIndex;
            candidate.placedIndex = i;
            candidate.placedLayer = layer;
            candidate.reachedFromAdditionalLayer = layer == 0 ? 0 : 1;
            string key = candidate.prefabName + "#" + (prototype == null ? "?" : prototype.name)
                + "#" + prototypeIndex + "#" + layer + "#" + i;
            if (!into.ContainsKey(key)) into.Add(key, candidate);
        }
    }

    // Reads the prefab's own serialized component values off the live object. Nothing here is a
    // decompiled default and nothing is guessed from a name.
    private static ForgeFlamePipeConfig ForgeFlamePipeDescribePrefab(DungeonPlaceableBehaviour behaviour)
    {
        if (behaviour == null) return null;
        GameObject go = behaviour.gameObject;
        if (go == null) return null;
        ForgeFlamePipeController controller = go.GetComponent<ForgeFlamePipeController>();
        if (controller == null) controller = go.GetComponentInChildren<ForgeFlamePipeController>(true);
        if (controller == null) return null;
        ForgeFlamePipeConfig config = new ForgeFlamePipeConfig();
        config.behaviour = behaviour;
        config.prefabName = go.name;
        List<string> components = new List<string>();
        foreach (Component component in go.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        config.componentList = String.Join(";", components.ToArray());
        config.damageToEnemies = controller.DamageToEnemies;
        config.timeToSpew = controller.TimeToSpew;
        config.coneAngle = controller.ConeAngle;
        config.timeBetweenBullets = controller.TimeBetweenBullets;
        config.direction = (int)controller.DirectionToSpew;
        config.directionName = controller.DirectionToSpew.ToString();
        config.endSpriteName = controller.EndSpriteName;
        config.loopAnimationName = controller.LoopAnimationName;
        config.outAnimationName = controller.OutAnimationName;
        tk2dSpriteAnimator[] animators = controller.vfxAnimators;
        config.vfxCount = animators == null ? 0 : animators.Length;
        StringBuilder vfx = new StringBuilder();
        if (animators != null)
            for (int i = 0; i < animators.Length; i++)
            {
                if (i > 0) vfx.Append('|');
                vfx.Append(animators[i] == null ? "null" : animators[i].gameObject.name);
            }
        config.vfxSummary = vfx.ToString();
        Transform shoot = controller.ShootPoint;
        config.shootPointPath = shoot == null ? null : ForgeFlamePipePath(shoot);
        SpeculativeRigidbody rigidbody = controller.specRigidbody;
        if (rigidbody != null && rigidbody.PixelColliders != null)
        {
            config.colliderCount = rigidbody.PixelColliders.Count;
            StringBuilder summary = new StringBuilder();
            for (int i = 0; i < rigidbody.PixelColliders.Count; i++)
            {
                PixelCollider collider = rigidbody.PixelColliders[i];
                if (collider == null) continue;
                if (i > 0) summary.Append('|');
                summary.Append(i).Append(":layer=").Append((int)collider.CollisionLayer)
                    .Append(",trigger=").Append(collider.IsTrigger ? 1 : 0)
                    .Append(",enabled=").Append(collider.Enabled ? 1 : 0)
                    .Append(",mode=").Append((int)collider.ColliderGenerationMode)
                    .Append(",w=").Append(collider.ManualWidth).Append(",h=").Append(collider.ManualHeight)
                    .Append(",ox=").Append(collider.ManualOffsetX).Append(",oy=").Append(collider.ManualOffsetY);
                if (collider.IsTrigger) config.triggerColliderCount++;
                else config.obstacleColliderCount++;
            }
            config.colliderSummary = summary.ToString();
        }
        return config;
    }

    private static string ForgeFlamePipePath(Transform transform)
    {
        if (transform == null) return null;
        StringBuilder path = new StringBuilder(transform.name);
        Transform current = transform.parent;
        int guard = 0;
        while (current != null && guard++ < 16)
        {
            path.Insert(0, current.name + "/");
            current = current.parent;
        }
        return path.ToString();
    }

    // ---- wiring ----------------------------------------------------------------
    // Every hook below is read-only and only observes work the engine itself performs.
    private void InstallForgeFlamePipeDiagnostics(Harmony observation)
    {
        if (!ForgeFlamePipeMode) return;
        forgeFlamePipeMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // The component's own two activation entries. A prefix sees the call the engine really made
        // and the rigidbody it really handed over; it never latches anything itself.
        observation.Patch(AccessTools.Method(typeof(ForgeFlamePipeController), "HandleRigidbodyCollision"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ForgeFlamePipeBeforeRigidbodyCollision"));
        observation.Patch(AccessTools.Method(typeof(ForgeFlamePipeController), "HandleBeamCollision"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ForgeFlamePipeBeforeBeamCollision"));
        // The one place the burst ever starts.
        observation.Patch(AccessTools.Method(typeof(ForgeFlamePipeController), "HandleBurst"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ForgeFlamePipeBeforeBurst"));
        // The original's own bank-projectile method: counted when it really runs (it is never called
        // from HandleBurst), never invoked by the fixture.
        observation.Patch(AccessTools.Method(typeof(ForgeFlamePipeController), "FireBullet"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ForgeFlamePipeBeforeFireBullet"));
        // The real particle emission the original asks for, so a burst is attributed by the origin
        // the original itself passed, not by a timer.
        observation.Patch(AccessTools.Method(typeof(GlobalSparksDoer), "DoLinearParticleBurst"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ForgeFlamePipeBeforeSparks"));
        // The real damage the original applies from its own trigger list.
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ForgeFlamePipeAfterApplyDamage"));
    }

    public static void ForgeFlamePipeBeforeRigidbodyCollision(ForgeFlamePipeController __instance, CollisionData __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.forgeFlamePipeRunning || __instance == null) return;
        ForgeFlamePipeRecord record;
        if (!p.forgeFlamePipeByObject.TryGetValue(__instance, out record)) return;
        record.rigidbodyCalls++;
        SpeculativeRigidbody other = __0 == null ? null : __0.OtherRigidbody;
        if (other == null || other.projectile == null) return;
        record.rigidbodyProjectileCalls++;
        // The first real activator is the one the evidence reports; later ones cannot start a
        // second burst and are counted rather than overwriting the identity.
        if (record.activatorWasProjectile) return;
        record.activatorWasProjectile = true;
        record.activatorPrefab = other.gameObject == null ? null : other.gameObject.name;
        record.activatorWorldId = p.ForgeFlamePipeWorldIdOf(other.projectile);
        List<string> components = new List<string>();
        foreach (Component component in other.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        record.activatorComponents = String.Join(";", components.ToArray());
    }

    public static void ForgeFlamePipeBeforeBeamCollision(ForgeFlamePipeController __instance, BeamController __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.forgeFlamePipeRunning || __instance == null) return;
        ForgeFlamePipeRecord record;
        if (!p.forgeFlamePipeByObject.TryGetValue(__instance, out record)) return;
        record.beamCalls++;
        if (record.activatorWasBeam) return;
        record.activatorWasBeam = true;
        record.activatorPrefab = __0 == null || __0.gameObject == null ? "beam" : __0.gameObject.name;
    }

    public static void ForgeFlamePipeBeforeBurst(ForgeFlamePipeController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.forgeFlamePipeRunning || __instance == null) return;
        ForgeFlamePipeRecord record;
        if (!p.forgeFlamePipeByObject.TryGetValue(__instance, out record)) return;
        record.burstStarts++;
        if (record.burstStartFrame >= 0) return;
        record.burstStartFrame = Time.frameCount;
        record.burstStartedAt = Time.realtimeSinceStartup;
        record.latchedFrame = Time.frameCount;
        record.latchedAt = Time.realtimeSinceStartup;
        record.activationSource = p.forgeFlamePipeTriggerHoldStarted && !p.forgeFlamePipeTriggerHoldDone
            ? "trigger-hold" : (p.forgeFlamePipeBeamFiring ? "control-beam" : "control-fire");
        if (p.forgeFlamePipeActivationSource == "none")
            p.forgeFlamePipeActivationSource = record.activationSource;
        record.liveSpriteName = __instance.sprite == null ? null : __instance.sprite.CurrentSprite.name;
        record.fireSpriteSet = !String.IsNullOrEmpty(__instance.EndSpriteName)
            && __instance.sprite != null && __instance.sprite.CurrentSprite.name == __instance.EndSpriteName;
        p.forgeFlamePipeLatchSequence++;
        p.Log("FORGEFLAMEPIPE-BURST pipe=" + record.ordinal + " frame=" + Time.frameCount
            + " sprite=" + record.liveSpriteName + " endSprite=" + __instance.EndSpriteName
            + " fireSpriteSet=" + record.fireSpriteSet);
    }

    public static void ForgeFlamePipeBeforeFireBullet(ForgeFlamePipeController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || __instance == null) return;
        p.forgeFlamePipeFireBulletCalls++;
        ForgeFlamePipeRecord record;
        if (p.forgeFlamePipeByObject.TryGetValue(__instance, out record)) record.fireBulletCalls++;
        p.Log("FORGEFLAMEPIPE-FIREBULLET frame=" + Time.frameCount);
    }

    public static void ForgeFlamePipeBeforeSparks(int __0, Vector3 __1, Vector3 __2)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.forgeFlamePipeRunning) return;
        if (p.forgeFlamePipeSparks.Count >= 200000) { p.forgeFlamePipeSparksDropped++; return; }
        p.forgeFlamePipeSparks.Add(new ForgeFlamePipeSparks {
            at = Time.realtimeSinceStartup, frame = Time.frameCount, from = __1, to = __2, count = __0 });
    }

    public static void ForgeFlamePipeAfterApplyDamage(HealthHaver __instance, float __0, CoreDamageTypes __3, DamageCategory __4)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.forgeFlamePipeRunning) return;
        // Only the original's own pair of Fire/Environment applications is attributed; anything else
        // in the session is left alone and uncounted.
        if (__4 != DamageCategory.Environment || __3 != CoreDamageTypes.Fire) return;
        if (__0 != ForgeFlamePipeEnemyDamage && __0 != ForgeFlamePipePlayerDamage) return;
        p.RecordForgeFlamePipeDamage(__instance, __0);
    }

    private void RecordForgeFlamePipeDamage(HealthHaver target, float amount)
    {
        SpeculativeRigidbody body = target == null ? null : target.specRigidbody;
        bool enemy = body != null && body.gameActor is AIActor;
        int attributed = 0;
        ForgeFlamePipeRecord owner = null;
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
        {
            if (record.burstStartFrame < 0) continue;
            if (record.exitFrame >= 0) continue;
            if (body == null || !record.contactBodies.Contains(body)) continue;
            attributed++; owner = record;
        }
        if (owner != null)
        {
            owner.damageEvents++;
            owner.damageTotal += amount;
            if (enemy) { owner.enemyDamageEvents++; owner.enemyDamageTotal += amount; }
            else { owner.playerDamageEvents++; owner.playerDamageTotal += amount; }
            if (owner.damageRows.Count < 4096)
                owner.damageRows.Add(ForgeFlamePipeObject("at", Time.realtimeSinceStartup, "frame", Time.frameCount,
                    "amount", amount, "enemy", enemy,
                    "target", body == null || body.gameObject == null ? null : body.gameObject.name,
                    "targetHealth", target == null ? 0f : target.GetCurrentHealth()));
            else owner.damageRowsDropped++;
        }
        else
        {
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords) record.unattributedDamageEvents++;
        }
    }

    private uint ForgeFlamePipeWorldIdOf(Projectile projectile)
    {
        if (projectile == null) return 0u;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>(
            role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids == null) return 0u;
        uint id;
        return ids.TryGetValue(projectile, out id) ? id : 0u;
    }

    // ---- per-frame sampler ----------------------------------------------------------------
    private void ObserveForgeFlamePipeFrame()
    {
        if (!forgeFlamePipeRunning) return;
        long now = Stopwatch.GetTimestamp();
        Camera camera = ForgeFlamePipeCamera();
        if (camera != null) forgeFlamePipeCameraFrames++;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (role == "B" && ids != null) ForgeFlamePipeObserveReplicas(ids, now, camera);
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
        {
            if (record.controller == null || record.instance == null || !record.instance.activeInHierarchy) continue;
            record.framesObserved++;
            bool rendererOn = false;
            tk2dSpriteAnimator[] animators = record.controller.vfxAnimators;
            if (animators != null)
                for (int i = 0; i < animators.Length; i++)
                {
                    tk2dSpriteAnimator animator = animators[i];
                    if (animator == null) continue;
                    if (animator.renderer != null && animator.renderer.enabled) rendererOn = true;
                    if (!String.IsNullOrEmpty(record.loopAnimationName) && animator.IsPlaying(record.loopAnimationName))
                        record.loopClipPlayed++;
                    if (!String.IsNullOrEmpty(record.outAnimationName) && animator.IsPlaying(record.outAnimationName))
                        record.outClipPlayed++;
                }
            if (rendererOn) record.framesRendererOn++; else record.framesRendererOff++;
            SpeculativeRigidbody rigidbody = record.rigidbody;
            if (rigidbody != null && rigidbody.PixelColliders != null && record.triggerColliderIndex >= 0
                && record.triggerColliderIndex < rigidbody.PixelColliders.Count)
            {
                PixelCollider collider = rigidbody.PixelColliders[record.triggerColliderIndex];
                if (collider != null)
                {
                    List<TriggerCollisionData> triggers = collider.TriggerCollisions;
                    int count = triggers == null ? 0 : triggers.Count;
                    if (count > 0) { record.triggerFrames++; record.framesNonZeroTriggerCount++; }
                    record.maxTriggerCount = Math.Max(record.maxTriggerCount, count);
                    for (int i = 0; i < count; i++)
                    {
                        TriggerCollisionData entry = triggers[i];
                        SpeculativeRigidbody body = entry == null ? null : entry.SpecRigidbody;
                        if (body != null)
                        {
                            record.contactBodies.Add(body);
                            record.contactBodyNames.Add(body.gameObject == null ? "<destroyed>" : body.gameObject.name);
                        }
                    }
                    if (count > 0 && forgeFlamePipeMotion)
                    {
                        if (record.listRows + forgeFlamePipeTimelineRows >= forgeFlamePipeRowCap)
                        {
                            record.listRowsDropped++;
                            forgeFlamePipeRowsDropped++;
                        }
                        else
                        {
                            record.listRows++;
                            forgeFlamePipeTimelineRows++;
                        }
                    }
                }
            }
            // The exit is the original's own last two statements: play OutAnimationName, then disable
            // the renderers. It is observed from the animator state, never inferred from a timer.
            if (record.exitFrame < 0 && record.burstStartFrame >= 0 && record.framesRendererOn > 0 && !rendererOn)
            {
                record.exitFrame = Time.frameCount;
                record.exitAt = Time.realtimeSinceStartup;
                record.symbolsAtExit = record.outClipPlayed;
                Log("FORGEFLAMEPIPE-EXIT pipe=" + record.ordinal + " frame=" + record.exitFrame
                    + " outClipPlayed=" + record.outClipPlayed + " spewed="
                    + (record.exitAt - record.burstStartedAt).ToString("F3", CultureInfo.InvariantCulture));
            }
            // One real screenshot while this pipe is really spewing.
            if (record.burstStartFrame >= 0 && record.exitFrame < 0 && rendererOn
                && Time.realtimeSinceStartup >= forgeFlamePipeNextCaptureAt && forgeFlamePipeInFireCaptures.Count < 4)
            {
                forgeFlamePipeNextCaptureAt = Time.realtimeSinceStartup + 4f;
                forgeFlamePipeCaptureRequested++;
                string file = "forge-flame-pipe-" + record.ordinal + "-" + Time.frameCount + ".png";
                string path = Path.Combine(output, file);
                long before = 0L;
                try { before = new FileInfo(path).Length; } catch (Exception) { before = 0L; }
                CaptureProbeScreenshot(path);
                long bytes = 0L;
                try { FileInfo info = new FileInfo(path); bytes = info.Exists ? info.Length : 0L; }
                catch (Exception) { bytes = 0L; }
                bool landed = bytes > 0L;
                if (!landed) forgeFlamePipeCaptureFailed++;
                Dictionary<string, object> capture = ForgeFlamePipeObject("pipe", record.ordinal,
                    "file", file, "frame", Time.frameCount, "at", Time.realtimeSinceStartup,
                    "bytes", bytes, "landed", landed, "livePipes", ForgeFlamePipeActiveCount(),
                    "triggerBodies", record.contactBodies.Count, "cameraFrames", forgeFlamePipeCameraFrames);
                forgeFlamePipeInFireCaptures.Add(capture);
                if (landed) Log("FORGEFLAMEPIPE-CAPTURE " + file + " pipe=" + record.ordinal + " bytes=" + bytes);
            }
            if (forgeFlamePipeMotion && record.burstStartFrame >= 0)
            {
                if (!float.IsNaN(record.spawnPosition.x) && !float.IsInfinity(record.spawnPosition.x)) { }
                else forgeFlamePipeNonFinite++;
            }
        }
        if (camera != null && forgeFlamePipeCameraOnScreen == 0)
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
                if (ForgeFlamePipeOnScreen(camera, record.instance == null
                    ? Vector3.zero : record.instance.transform.position)) { forgeFlamePipeCameraOnScreen++; break; }
        if (ids != null) foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            if (pair.Value == 0 || forgeFlamePipeSeenIds.Contains(pair.Value)) continue;
            forgeFlamePipeSeenIds.Add(pair.Value);
        }
    }

    private int ForgeFlamePipeActiveCount()
    {
        int live = 0;
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
            if (record.burstStartFrame >= 0 && record.exitFrame < 0) live++;
        return live;
    }

    // The client's own replicated projectiles, kept so the peer comparison rests on real received
    // replicas rather than on an assumption.
    private void ForgeFlamePipeObserveReplicas(IDictionary<Projectile, uint> ids, long now, Camera camera)
    {
        if (forgeFlamePipeRemoteRows.Count >= forgeFlamePipeRemoteRowCap)
        {
            if (ids.Count > 0) { forgeFlamePipeRemoteRowsDropped++; ForgeFlamePipeUnobserved("peersSync",
                "a replica row inside the bounded budget",
                "the replica row budget " + forgeFlamePipeRemoteRowCap + " was exhausted"); }
            return;
        }
        foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            if (pair.Value == 0) continue;
            forgeFlamePipeRemoteReceived++;
            Projectile projectile = pair.Key;
            bool hasSprite = projectile != null && projectile.sprite != null;
            bool rendererOn = hasSprite && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled;
            if (projectile == null) continue;
            forgeFlamePipeRemoteSampled++;
            if (!hasSprite) forgeFlamePipeRemoteMissingSprite++;
            if (!rendererOn) forgeFlamePipeRemoteRendererDisabled++;
            Vector3 world = projectile.transform == null ? Vector3.zero : projectile.transform.position;
            bool onScreen = ForgeFlamePipeOnScreen(camera, world);
            if (onScreen) forgeFlamePipeRemoteOnScreen++;
            if (forgeFlamePipeRemoteRows.Count >= forgeFlamePipeRemoteRowCap) { forgeFlamePipeRemoteRowsDropped++; continue; }
            forgeFlamePipeRemoteRows.Add(ForgeFlamePipeObject("worldId", pair.Value, "at", now,
                "frame", Time.frameCount, "x", world.x, "y", world.y,
                "sprite", projectile.sprite == null ? null : projectile.sprite.name,
                "rendererOn", rendererOn, "onScreen", onScreen,
                "hasRigidbody", projectile.specRigidbody != null,
                "collidesWithPlayer", projectile.collidesWithPlayer,
                "collidesWithEnemies", projectile.collidesWithEnemies));
        }
    }

    private static Camera ForgeFlamePipeCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool ForgeFlamePipeOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    // ---- checks ------------------------------------------------------------------------------
    private void ForgeFlamePipeCheck(bool passed, string name, string group)
    {
        if (group != null)
        {
            List<Dictionary<string, object>> checks;
            if (!forgeFlamePipeGroups.TryGetValue(group, out checks))
            {
                checks = new List<Dictionary<string, object>>();
                forgeFlamePipeGroups.Add(group, checks);
            }
            checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
            Log("FORGEFLAMEPIPE-GROUP-" + group + " " + passed + " " + name);
        }
        forgeFlamePipeChecks.Add(new Dictionary<string, object> {
            { "name", group == null ? name : group + ": " + name }, { "passed", passed } });
        if (!passed) Log("FORGEFLAMEPIPE-CHECK false " + name);
    }

    private void ForgeFlamePipeUnobserved(string group, string name, string why)
    {
        forgeFlamePipeUnobserved.Add(group + ": " + name + " -- " + why);
        Log("FORGEFLAMEPIPE-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void ForgeFlamePipeUncovered(string name, string why)
    {
        forgeFlamePipeUncovered = true;
        forgeFlamePipeUncoveredItems.Add(name + " -- " + why);
        Log("FORGEFLAMEPIPE-UNCOVERED " + name + " (" + why + ")");
    }

    private void ForgeFlamePipeHarnessFailure(string reason)
    {
        forgeFlamePipeHarnessFailed = true;
        if (forgeFlamePipeHarnessReason == null) forgeFlamePipeHarnessReason = reason;
        Log("FORGEFLAMEPIPE-HARNESS-FAILURE " + reason);
    }

    private bool ForgeFlamePipeAllChecks()
    {
        if (forgeFlamePipeHarnessFailed) return false;
        // A required observation that was never made is not a pass: it is named in the evidence and
        // it makes the verdict false, exactly like a failed check.
        if (forgeFlamePipeUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in forgeFlamePipeChecks)
            if (!(bool)item["passed"]) return false;
        foreach (string group in forgeFlamePipeGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!forgeFlamePipeGroups.TryGetValue(group, out checks)) return false;
            if (checks.Count == 0) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> ForgeFlamePipeGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!forgeFlamePipeGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in forgeFlamePipeUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ForgeFlamePipeObject("passed", passed, "checks", checks);
    }

    // ---- the case -----------------------------------------------------------------------------
    private IEnumerator ForgeFlamePipeChecks()
    {
        forgeFlamePipePlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(forgeFlamePipePlayer != null && forgeFlamePipePlayer.healthHaver != null
            && forgeFlamePipePlayer.CurrentRoom != null, "NOT_OBSERVED",
            "forge flame pipe contact has a native current room");
        RoomHandler room = forgeFlamePipePlayer == null ? null : forgeFlamePipePlayer.CurrentRoom;
        float oldMaximum = forgeFlamePipePlayer == null ? 0f : forgeFlamePipePlayer.healthHaver.GetMaxHealth();
        float oldHealth = forgeFlamePipePlayer == null ? 0f : forgeFlamePipePlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            int declared = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
            projectileInstanceIssue = declared;
            InstanceFatal(declared == 74, "NOT_OBSERVED",
                "the frozen instance record's issue id is this instance's own ticket id");
            forgeFlamePipeRequested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            int fps = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = fps;
            QualitySettings.vSyncCount = 0;
            InstanceFatal(forgeFlamePipeRequested >= 1, "NOT_OBSERVED",
                "the flame pipe request asks for at least one real pipe count=" + forgeFlamePipeRequested);
            // This ticket's own ticket says hit-activated contact zone, not a projectile, and the
            // deterministic projectile arena is reserved for the projectile instances. The run
            // therefore measures in the naturally generated start room and publishes the room and
            // the layout hash so the two peers cannot silently measure in different geometry.
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            InstanceFatal(!instanceArenaRequested, "FAIL_ARENA",
                "the flame pipe contact entry runs in the naturally generated start room, not the projectile arena");
            forgeFlamePipeRoomName = room.GetRoomName();
            forgeFlamePipeLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            forgeFlamePipeRoomIndex = room.area == null ? -1 : room.area.basePosition.x;
            forgeFlamePipePrototypeIndex = room.area == null || room.area.prototypeRoom == null
                ? -1 : 0;
            InstanceFatal(!forgeFlamePipePlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "the flame pipe contact entry keeps normal damage authority");
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverForgeFlamePipeConfig(out forgeFlamePipeConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the live dungeon yields the original ForgeFlamePipeController prefab: "
                + (discoveryFailure ?? "missing"));
            if (!discovered) yield break;
            Log("FORGEFLAMEPIPE-CONFIG prefab=" + forgeFlamePipeConfig.prefabName
                + " prototypes=" + forgeFlamePipeConfig.prototypesScanned
                + " placed=" + forgeFlamePipeConfig.placedScanned
                + " hits=" + forgeFlamePipeConfig.pipesFound
                + " components=" + forgeFlamePipeConfig.componentList
                + " damageEnemies=" + forgeFlamePipeConfig.damageToEnemies.ToString("R", CultureInfo.InvariantCulture)
                + " timeToSpew=" + forgeFlamePipeConfig.timeToSpew.ToString("R", CultureInfo.InvariantCulture)
                + " cone=" + forgeFlamePipeConfig.coneAngle.ToString("R", CultureInfo.InvariantCulture)
                + " betweenBullets=" + forgeFlamePipeConfig.timeBetweenBullets.ToString("R", CultureInfo.InvariantCulture)
                + " direction=" + forgeFlamePipeConfig.directionName
                + " endSprite=" + forgeFlamePipeConfig.endSpriteName
                + " loop=" + forgeFlamePipeConfig.loopAnimationName
                + " out=" + forgeFlamePipeConfig.outAnimationName
                + " vfx=" + forgeFlamePipeConfig.vfxSummary
                + " shootPoint=" + forgeFlamePipeConfig.shootPointPath
                + " colliders=" + forgeFlamePipeConfig.colliderSummary);
            // The original's own values are read back from the live prefab and only compared. A
            // prefab whose own numbers differ from the decompiled defaults is not silently accepted.
            ForgeFlamePipeCheck(forgeFlamePipeConfig.damageToEnemies > 0f && forgeFlamePipeConfig.timeToSpew > 0f
                && forgeFlamePipeConfig.timeBetweenBullets > 0f && forgeFlamePipeConfig.vfxCount > 0
                && forgeFlamePipeConfig.triggerColliderCount >= 1 && forgeFlamePipeConfig.colliderCount >= 2
                && !String.IsNullOrEmpty(forgeFlamePipeConfig.endSpriteName)
                && !String.IsNullOrEmpty(forgeFlamePipeConfig.outAnimationName),
                "the discovered prefab carries its own positive damage/duration/period, its own vfx"
                + " animators, its broken sprite and two pixel colliders including a trigger",
                "objectExists");
            ForgeFlamePipeCheck(forgeFlamePipeConfig.shootPointPath != null,
                "the discovered prefab has its own ShootPoint transform", "objectExists");
            // The placement: the same deterministic cell on both peers, derived from real room cells.
            List<IntVector2> cells = ForgeFlamePipeSelectCells(room, forgeFlamePipeRequested);
            InstanceFatal(cells.Count >= forgeFlamePipeRequested, "FAIL_ARENA",
                "the start room yields " + cells.Count + " free cells for " + forgeFlamePipeRequested
                + " real pipe copies (candidates=" + forgeFlamePipePlacementCandidates
                + " scans=" + forgeFlamePipePlacementScans + ")");
            if (cells.Count < forgeFlamePipeRequested) yield break;
            // The bounded per-pipe timeline is derived from this request's own worst case, so the
            // "no dropped rows" check below is arithmetically satisfiable instead of decorative.
            // Worst case: every requested pipe keeps one timeline row per observed frame for the
            // whole requested window, plus the activation and exit frames, plus the drain grace.
            int worstFrames = Mathf.CeilToInt(seconds * fps) + 16;
            forgeFlamePipeRowCap = Mathf.Max(ForgeFlamePipeMinimumRowCap,
                (forgeFlamePipeRequested + 1) * worstFrames * 3);
            forgeFlamePipeRemoteRowCap = Mathf.Max(256, forgeFlamePipeRequested * 4);
            Log("FORGEFLAMEPIPE-PLAN pipes=" + forgeFlamePipeRequested + " cells=" + cells.Count
                + " worstFrames=" + worstFrames + " rowCap=" + forgeFlamePipeRowCap
                + " remoteRowCap=" + forgeFlamePipeRemoteRowCap
                + " motion=" + forgeFlamePipeMotion);
            for (int i = 0; i < forgeFlamePipeRequested; i++)
            {
                IntVector2 cell = cells[i];
                IntVector2 relative = new IntVector2(cell.x - room.area.basePosition.x, cell.y - room.area.basePosition.y);
                GameObject created = null;
                try { created = forgeFlamePipeConfig.behaviour.InstantiateObject(room, relative, false); }
                catch (Exception error) { Log("FORGEFLAMEPIPE-PLACE-FAIL " + i + " " + error.Message); }
                if (created == null)
                {
                    InstanceFatal(false, "NOT_OBSERVED", "pipe copy " + i + " instantiated through the engine's own placement path");
                    continue;
                }
                // The discovered prefab is held as one real runtime copy (the loaded resource may be
                // unloaded again), so the engine's placement path instantiated a copy of an inactive
                // template. Activating it is what lets the original's own Awake/Start run exactly as
                // they would on the real prefab; the published prefab name stays the real one.
                created.name = forgeFlamePipeConfig.prefabName;
                if (!created.activeSelf) created.SetActive(true);
                forgeFlamePipeOwned.Add(created);
                ForgeFlamePipeController controller = created.GetComponentInChildren<ForgeFlamePipeController>(true);
                SpeculativeRigidbody rigidbody = created.GetComponentInChildren<SpeculativeRigidbody>(true);
                if (controller == null)
                {
                    InstanceFatal(false, "NOT_OBSERVED", "pipe copy " + i + " kept its original controller component");
                    continue;
                }
                ForgeFlamePipeRecord record = ForgeFlamePipeDescribeInstance(i, created, controller, rigidbody, cell);
                forgeFlamePipeRecords.Add(record);
                forgeFlamePipeByObject.Add(controller, record);
                Log("FORGEFLAMEPIPE-PIPE " + i + " cell=" + cell.x + "," + cell.y
                    + " world=" + Vec(record.spawnPosition) + " matchesCell=" + record.positionMatchesCell
                    + " colliders=" + record.colliderSummary + " triggerIndex=" + record.triggerColliderIndex
                    + " shootPoint=" + record.shootPointPath
                    + " damage=" + record.damageToEnemies.ToString("R", CultureInfo.InvariantCulture)
                    + " betweenBullets=" + record.timeBetweenBullets.ToString("R", CultureInfo.InvariantCulture));
            }
            InstanceFatal(forgeFlamePipeRecords.Count == forgeFlamePipeRequested, "NOT_OBSERVED",
                "every requested pipe copy is really instantiated through the engine's own placement path records="
                + forgeFlamePipeRecords.Count + " requested=" + forgeFlamePipeRequested);
            // #74 drive fix: the control shot needs the player's own real weapon; the run was started
            // from the character-select hall, so arm through the player's own native inventory path
            // before the fixture raises its own health floor.
            if (role == "A") ForgeFlamePipeArmPlayer();
            float maximum = forgeFlamePipePlayer.healthHaver.GetMaxHealth();
            float health = forgeFlamePipePlayer.healthHaver.GetCurrentHealth();
            forgeFlamePipePlayer.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
            forgeFlamePipePlayer.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
            adjusted = true;
            // The authority-only real bodies: one ordinary hittable enemy inside EVERY placed
            // pipe's own discovered trigger band (each pipe's own activation must damage a body in
            // its own trigger list), and the player itself standing in the first pipe's band so the
            // original's 0.5 player-damage row is still observed. Their normal damage and collision
            // are untouched; only the fixture's own health floor is raised.
            if (role == "A")
            {
                string targetFailure;
                AIActor prefab;
                string guid, name;
                bool found = ForgeFlamePipeFindTarget(out prefab, out guid, out name, out targetFailure);
                InstanceFatal(found, "NOT_OBSERVED",
                    "the running database yields an ordinary hittable enemy for the contact band: "
                    + (targetFailure ?? "missing"));
                foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
                {
                    Vector2 direction = ForgeFlamePipeDirectionVector(record.direction);
                    Vector2 perpendicular = new Vector2(-direction.y, direction.x);
                    Vector2 targetSpot = record.spawnPosition + direction * ForgeFlamePipeTargetDistance
                        + perpendicular * 0.25f;
                    // The band body must land on real floor; a blocked target cell is published as
                    // a harness shortfall instead of silently spawning a body inside a wall.
                    IntVector2 targetCell = new IntVector2(Mathf.FloorToInt(targetSpot.x), Mathf.FloorToInt(targetSpot.y));
                    if (ForgeFlamePipeCellBlocked(targetCell))
                    {
                        InstanceFatal(false, "NOT_OBSERVED",
                            "pipe " + record.ordinal + " contact-band target cell " + targetCell.x
                            + "," + targetCell.y + " is real floor, not wall/pit");
                        continue;
                    }
                    AIActor target = AIActor.Spawn(prefab, targetSpot, room, false,
                        AIActor.AwakenAnimationType.Default, false);
                    if (target != null)
                    {
                        if (target.behaviorSpeculator != null) target.behaviorSpeculator.enabled = false;
                        if (target.aiShooter != null) target.aiShooter.enabled = false;
                        target.State = AIActor.ActorState.Normal;
                        target.IsGone = false;
                        if (target.healthHaver != null)
                        {
                            target.healthHaver.SetHealthMaximum(100000f);
                            target.healthHaver.ForceSetCurrentHealth(100000f);
                        }
                        forgeFlamePipeTargets.Add(target);
                        forgeFlamePipeTargetPositions.Add(targetSpot);
                        if (forgeFlamePipeTarget == null)
                        {
                            forgeFlamePipeTarget = target;
                            forgeFlamePipeTargetPosition = targetSpot;
                        }
                        Log("FORGEFLAMEPIPE-TARGET pipe=" + record.ordinal + " actor=" + target.name
                            + " guid=" + target.EnemyGuid + " position=" + Vec(targetSpot)
                            + " bandDistance=" + ForgeFlamePipeTargetDistance);
                    }
                    else
                    {
                        Log("FORGEFLAMEPIPE-TARGET-FAIL pipe=" + record.ordinal + " guid=" + guid);
                    }
                }
                InstanceFatal(forgeFlamePipeTargets.Count == forgeFlamePipeRecords.Count, "NOT_OBSERVED",
                    "a real hittable enemy really entered every placed pipe's contact band targets="
                    + forgeFlamePipeTargets.Count + " pipes=" + forgeFlamePipeRecords.Count);
                ForgeFlamePipeRecord first = forgeFlamePipeRecords[0];
                Vector2 firstDirection = ForgeFlamePipeDirectionVector(first.direction);
                Vector2 firstPerpendicular = new Vector2(-firstDirection.y, firstDirection.x);
                Vector2 playerSpot = first.spawnPosition + firstDirection * ForgeFlamePipePlayerDistance
                    + firstPerpendicular * -0.25f;
                forgeFlamePipePlayer.WarpToPoint(playerSpot, false, true);
                forgeFlamePipePlayer.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
                forgeFlamePipePlayer.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
                Log("FORGEFLAMEPIPE-BODIES targets=" + forgeFlamePipeTargets.Count
                    + " player=" + Vec(playerSpot) + " direction=" + first.directionName);
            }
            else
            {
                Vector2 direction = ForgeFlamePipeDirectionVector(forgeFlamePipeRecords[0].direction);
                forgeFlamePipePlayer.WarpToPoint(
                    forgeFlamePipeRecords[0].spawnPosition + direction * ForgeFlamePipePlayerDistance, false, true);
                forgeFlamePipePlayer.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
                forgeFlamePipePlayer.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
            }
            yield return Barrier("forge-flame-pipe-ready");
            // The controllers connect their own delegates in Start(); wait for that frame rather than
            // assuming the component is live the moment Instantiate returned.
            yield return new WaitForSeconds(1f);
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("forge-flame-pipe-idle");
            forgeFlamePipeRunning = true;
            forgeFlamePipeStartedAt = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(2);
            yield return Barrier("forge-flame-pipe-observers-ready");
            Log("FORGEFLAMEPIPE begin pipes=" + forgeFlamePipeRecords.Count + " measurement="
                + (forgeFlamePipeMotion ? "Motion" : "Performance") + " role=" + role
                + " health=1000 normal-damage=true discovered-prefab=" + forgeFlamePipeConfig.prefabName);
            // #74 drive fix: the trigger hold is the primary drive; the player's own shot below is
            // the control record. Stage 6 warps the real body onto the trigger rect first.
            if (role == "A") forgeFlamePipePulseStage = 6;
            while (Time.realtimeSinceStartup - forgeFlamePipeStartedAt < seconds)
            {
                if (role == "A") AdvanceForgeFlamePipePulse();
                yield return null;
            }
            forgeFlamePipeObservedSeconds = Time.realtimeSinceStartup - forgeFlamePipeStartedAt;
            EndForgeFlamePipePulse();
            // The original's own loop must really end: wait a bounded grace for the last pipe to
            // reach its own exit before reading the verdict, and report an honest non-exit instead
            // of a silent pass.
            float grace = Mathf.Max(4f, (forgeFlamePipeConfig.timeToSpew + 2f) * 0.5f);
            float drainUntil = Time.realtimeSinceStartup + grace;
            while (Time.realtimeSinceStartup < drainUntil && ForgeFlamePipeLiveCount() > 0) yield return null;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ObserveForgeFlamePipeFrame();
            ValidateForgeFlamePipe();
            WriteForgeFlamePipeEvidence();
            yield return Barrier("forge-flame-pipe-evidence");
            Check(forgeFlamePipePassed,
                "original ForgeFlamePipeController hit-activated contact zone observations recorded");
            yield return Barrier("forge-flame-pipe-complete");
        }
        finally
        {
            forgeFlamePipeRunning = false;
            EndForgeFlamePipePulse();
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            // The original's own endings were observed and written before this owned teardown.
            foreach (AIActor target in forgeFlamePipeTargets)
                if (target != null) UnityEngine.Object.Destroy(target.gameObject);
            forgeFlamePipeTargets.Clear();
            forgeFlamePipeTargetPositions.Clear();
            foreach (GameObject owned in forgeFlamePipeOwned) if (owned != null) UnityEngine.Object.Destroy(owned);
            if (forgeFlamePipeTemplateCopy != null)
            {
                UnityEngine.Object.Destroy(forgeFlamePipeTemplateCopy);
                forgeFlamePipeTemplateCopy = null;
            }
            if (adjusted && forgeFlamePipePlayer != null && forgeFlamePipePlayer.healthHaver != null
                && forgeFlamePipePlayer.healthHaver.IsAlive)
            {
                forgeFlamePipePlayer.healthHaver.SetHealthMaximum(oldMaximum);
                forgeFlamePipePlayer.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth,
                    forgeFlamePipePlayer.healthHaver.GetCurrentHealth()));
            }
            WriteForgeFlamePipeEvidence();
        }
    }

    private int ForgeFlamePipeLiveCount()
    {
        int live = 0;
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
            if (record.burstStartFrame >= 0 && record.exitFrame < 0) live++;
        return live;
    }

    private ForgeFlamePipeRecord ForgeFlamePipeDescribeInstance(int ordinal, GameObject created,
        ForgeFlamePipeController controller, SpeculativeRigidbody rigidbody, IntVector2 cell)
    {
        ForgeFlamePipeRecord record = new ForgeFlamePipeRecord();
        record.ordinal = ordinal;
        record.instance = created;
        record.controller = controller;
        record.rigidbody = rigidbody;
        record.prefabName = created.name;
        record.spawnCell = cell;
        record.spawnPosition = created.transform.position;
        record.positionMatchesCell = Mathf.Abs(record.spawnPosition.x - cell.x) < 1.5f
            && Mathf.Abs(record.spawnPosition.y - cell.y) < 1.5f;
        List<string> components = new List<string>();
        foreach (Component component in created.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        record.components = String.Join(";", components.ToArray());
        record.damageToEnemies = controller.DamageToEnemies;
        record.timeToSpew = controller.TimeToSpew;
        record.coneAngle = controller.ConeAngle;
        record.timeBetweenBullets = controller.TimeBetweenBullets;
        record.direction = (int)controller.DirectionToSpew;
        record.directionName = controller.DirectionToSpew.ToString();
        record.endSpriteName = controller.EndSpriteName;
        record.loopAnimationName = controller.LoopAnimationName;
        record.outAnimationName = controller.OutAnimationName;
        record.shootPointPath = ForgeFlamePipePath(controller.ShootPoint);
        if (controller.ShootPoint != null)
        {
            record.shootPointResolved = true;
            record.shootPointPosition = controller.ShootPoint.position;
        }
        if (rigidbody != null && rigidbody.PixelColliders != null)
        {
            record.colliderCount = rigidbody.PixelColliders.Count;
            StringBuilder summary = new StringBuilder();
            for (int i = 0; i < rigidbody.PixelColliders.Count; i++)
            {
                PixelCollider collider = rigidbody.PixelColliders[i];
                if (collider == null) continue;
                if (i > 0) summary.Append('|');
                summary.Append(i).Append(":layer=").Append((int)collider.CollisionLayer)
                    .Append(",trigger=").Append(collider.IsTrigger ? 1 : 0)
                    .Append(",enabled=").Append(collider.Enabled ? 1 : 0)
                    .Append(",mode=").Append((int)collider.ColliderGenerationMode)
                    .Append(",w=").Append(collider.ManualWidth).Append(",h=").Append(collider.ManualHeight)
                    .Append(",ox=").Append(collider.ManualOffsetX).Append(",oy=").Append(collider.ManualOffsetY);
                if (collider.IsTrigger)
                {
                    record.triggerColliderCount++;
                    // The original's damage loop walks PixelColliders[1]; the fixture reports the
                    // index it really is and refuses to assume it.
                    if (record.triggerColliderIndex < 0)
                    {
                        record.triggerColliderIndex = i;
                        record.triggerColliderWidth = collider.ManualWidth;
                        record.triggerColliderHeight = collider.ManualHeight;
                        record.triggerColliderOffsetX = collider.ManualOffsetX;
                        record.triggerColliderOffsetY = collider.ManualOffsetY;
                        record.triggerColliderLayer = (int)collider.CollisionLayer;
                        record.triggerColliderIsTrigger = collider.IsTrigger;
                    }
                }
            }
            record.colliderSummary = summary.ToString();
        }
        return record;
    }

    private static Vector2 ForgeFlamePipeDirectionVector(int direction)
    {
        IntVector2 cell = DungeonData.GetIntVector2FromDirection((DungeonData.Direction)direction);
        Vector2 value = new Vector2(cell.x, cell.y);
        return value.sqrMagnitude < 0.0001f ? Vector2.right : value.normalized;
    }

    // Deterministic cell search. Both peers walk the same room cells in the same order and keep the
    // first N that are real floor with a free neighbourhood, so the placement cannot drift between
    // the two ends. It never edits the room.
    private List<IntVector2> ForgeFlamePipeSelectCells(RoomHandler room, int wanted)
    {
        List<IntVector2> cells = new List<IntVector2>();
        if (room == null || room.area == null) return cells;
        IntVector2 corner = room.area.basePosition;
        IntVector2 dimensions = room.area.dimensions;
        List<IntVector2> scanned = new List<IntVector2>();
        for (int y = 1; y < dimensions.y - 1; y++)
            for (int x = 1; x < dimensions.x - 1; x++)
            {
                forgeFlamePipePlacementCandidates++;
                IntVector2 cell = new IntVector2(corner.x + x, corner.y + y);
                if (ForgeFlamePipeCellBlocked(cell)) continue;
                if (ForgeFlamePipeCellBlocked(new IntVector2(cell.x + 1, cell.y))) continue;
                if (ForgeFlamePipeCellBlocked(new IntVector2(cell.x - 1, cell.y))) continue;
                if (ForgeFlamePipeCellBlocked(new IntVector2(cell.x, cell.y + 1))) continue;
                if (ForgeFlamePipeCellBlocked(new IntVector2(cell.x, cell.y - 1))) continue;
                forgeFlamePipePlacementScans++;
                scanned.Add(cell);
            }
        // A stable order that spreads the copies out instead of stacking them on adjacent cells.
        scanned.Sort(delegate(IntVector2 a, IntVector2 b) {
            int fa = (a.x * 7 + a.y * 13) % 17;
            int fb = (b.x * 7 + b.y * 13) % 17;
            if (fa != fb) return fa.CompareTo(fb);
            if (a.x != b.x) return a.x.CompareTo(b.x);
            return a.y.CompareTo(b.y);
        });
        for (int i = 0; i < scanned.Count && cells.Count < wanted; i++)
        {
            bool tooClose = false;
            foreach (IntVector2 kept in cells)
                if (Math.Abs(kept.x - scanned[i].x) < 3 && Math.Abs(kept.y - scanned[i].y) < 3) tooClose = true;
            if (!tooClose) cells.Add(scanned[i]);
        }
        return cells;
    }

    private static bool ForgeFlamePipeCellBlocked(IntVector2 cell)
    {
        Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
        DungeonData data = dungeon == null ? null : dungeon.data;
        if (data == null) return true;
        if (!data.CheckInBoundsAndValid(cell)) return true;
        CellData value = data[cell];
        if (value == null) return true;
        return value.type == CellType.WALL || value.type == CellType.PIT;
    }

    private static bool ForgeFlamePipeFindTarget(out AIActor prefab, out string guid, out string name, out string failure)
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
        failure = "no ordinary EnemyDatabase entry has a health haver and a rigidbody";
        return false;
    }

    // ---- the player's own weapon (control record) ----------------------------------------------
    private Dictionary<string, object> ForgeFlamePipePlayerArmRow(string stage)
    {
        PlayerController player = forgeFlamePipePlayer;
        Gun gun = player == null ? null : player.CurrentGun;
        StringBuilder starting = new StringBuilder();
        if (player != null && player.startingGunIds != null)
            for (int i = 0; i < player.startingGunIds.Count; i++)
            {
                if (i > 0) starting.Append(',');
                starting.Append(player.startingGunIds[i].ToString(CultureInfo.InvariantCulture));
            }
        return ForgeFlamePipeObject(
            "stage", stage, "at", Time.realtimeSinceStartup, "frame", Time.frameCount,
            "gun", gun == null ? null : gun.name,
            "ammo", gun == null ? -1 : gun.CurrentAmmo,
            "maxAmmo", gun == null ? -1 : gun.AdjustedMaxAmmo,
            "isEmpty", gun == null || gun.IsEmpty,
            "gunsHeld", player == null || player.inventory == null ? 0 : player.inventory.AllGuns.Count,
            "startingGunIds", starting.ToString(),
            "inputState", player == null ? null : player.CurrentInputState.ToString(),
            "gunLocked", player != null && player.IsGunLocked,
            "inputOverridden", player != null && player.IsInputOverridden,
            "dodgeRolling", player != null && player.IsDodgeRolling,
            "alive", player != null && player.healthHaver != null && player.healthHaver.IsAlive);
    }

    // The probe starts the run directly from the character-select hall, so the measured player can
    // reach the room before the engine's own "first dungeon entry" equipment step has armed it. The
    // repair only uses the player's own native inventory path with its own serialized
    // `startingGunIds`; it never spawns a projectile and never touches the weapon's fire methods.
    private void ForgeFlamePipeArmPlayer()
    {
        forgeFlamePipePlayerArmRows.Add(ForgeFlamePipePlayerArmRow("before"));
        PlayerController player = forgeFlamePipePlayer;
        if (player != null && player.inventory != null)
        {
            try
            {
                if (player.CurrentGun == null)
                {
                    if (player.inventory.AllGuns.Count > 0)
                        player.inventory.ChangeGun(1, true);
                    else if (player.startingGunIds != null)
                        for (int i = 0; i < player.startingGunIds.Count; i++)
                        {
                            Gun gun = PickupObjectDatabase.GetById(player.startingGunIds[i]) as Gun;
                            if (gun == null) continue;
                            player.inventory.AddGunToInventory(gun, true);
                        }
                }
            }
            catch (Exception error) { Log("FORGEFLAMEPIPE-ARM error " + error.Message); }
        }
        forgeFlamePipePlayerArmRows.Add(ForgeFlamePipePlayerArmRow("after"));
        forgeFlamePipePlayerArmed = player != null && player.CurrentGun != null
            && player.inventory != null && player.inventory.AllGuns.Count > 0;
        Dictionary<string, object> row = forgeFlamePipePlayerArmRows[forgeFlamePipePlayerArmRows.Count - 1];
        Log("FORGEFLAMEPIPE-ARM armed=" + forgeFlamePipePlayerArmed
            + " gun=" + (row["gun"] == null ? "none" : row["gun"].ToString())
            + " guns=" + row["gunsHeld"] + " startingGunIds=" + row["startingGunIds"]
            + " state=" + row["inputState"] + " gunLocked=" + row["gunLocked"]
            + " ammo=" + row["ammo"]);
    }

    // ---- control activation readiness and the real beam fallback (D6) ---------------------------
    private Dictionary<string, object> ForgeFlamePipeControlReadinessRow(string stage)
    {
        PlayerController player = forgeFlamePipePlayer;
        Gun gun = player == null ? null : player.CurrentGun;
        bool ready = player != null && gun != null && !player.IsGunLocked && !player.IsInputOverridden
            && player.healthHaver != null && player.healthHaver.IsAlive
            && (player.CurrentInputState == PlayerInputState.AllInput
                || player.CurrentInputState == PlayerInputState.NoMovement);
        return ForgeFlamePipeObject(
            "stage", stage, "frame", Time.frameCount,
            "ready", ready,
            "gun", gun == null ? null : gun.name,
            "ammo", gun == null ? -1 : gun.CurrentAmmo,
            "inputState", player == null ? null : player.CurrentInputState.ToString(),
            "gunLocked", player != null && player.IsGunLocked,
            "inputOverridden", player != null && player.IsInputOverridden,
            "alive", player != null && player.healthHaver != null && player.healthHaver.IsAlive);
    }

    // The original's own second latch entry (HandleBeamCollision) needs no Projectile at all, so a
    // real beam weapon is a genuine activation source when the player's bullets cannot be produced.
    // The gun is chosen from the game's own database in its own order, and only its own native
    // inventory/fire path is used.
    private Gun ForgeFlamePipeFindBeamGun(out string skip)
    {
        skip = null;
        if (!PickupObjectDatabase.HasInstance)
        {
            skip = "PickupObjectDatabase is not loaded";
            return null;
        }
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        if (objects == null)
        {
            skip = "PickupObjectDatabase has no objects";
            return null;
        }
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.DefaultModule == null || gun.DefaultModule.projectiles == null) continue;
            if (gun.quality == PickupObject.ItemQuality.EXCLUDED
                || gun.quality == PickupObject.ItemQuality.SPECIAL) continue;
            for (int p = 0; p < gun.DefaultModule.projectiles.Count; p++)
            {
                Projectile projectile = gun.DefaultModule.projectiles[p];
                if (projectile != null && projectile.GetComponent<BeamController>() != null) return gun;
            }
        }
        skip = "no ordinary Gun in PickupObjectDatabase carries a BeamController projectile";
        return null;
    }

    // ---- the trigger-hold primary drive ---------------------------------------------------------
    // The flame band is the placed pipe's own trigger collider: the original's `HandleBurst` only
    // ever damages bodies that are inside `PixelColliders[trigger].TriggerCollisions`. The spot is
    // read back from that live collider, never from an offline offset.
    private Vector2 ForgeFlamePipeTriggerSpot(ForgeFlamePipeRecord record)
    {
        if (record == null) return Vector2.zero;
        if (record.rigidbody == null || record.rigidbody.PixelColliders == null
            || record.triggerColliderIndex < 0
            || record.triggerColliderIndex >= record.rigidbody.PixelColliders.Count)
            return record.spawnPosition;
        PixelCollider collider = record.rigidbody.PixelColliders[record.triggerColliderIndex];
        if (collider == null) return record.spawnPosition;
        // Stand on the bottom part of the band so the player's own body overlaps the trigger rect
        // without being pushed out of the pipe's solid collider every frame.
        return new Vector2(collider.UnitCenter.x, collider.UnitBottom + 0.30f);
    }

    private void ForgeFlamePipeWarpOntoTrigger()
    {
        ForgeFlamePipeRecord first = forgeFlamePipeRecords.Count == 0 ? null : forgeFlamePipeRecords[0];
        if (first == null || forgeFlamePipePlayer == null) return;
        Vector2 spot = ForgeFlamePipeTriggerSpot(first);
        forgeFlamePipePlayer.WarpToPoint(spot, false, true);
        forgeFlamePipePlayer.usingForcedInput = true;
        forgeFlamePipePlayer.forcedInput = Vector2.zero;
        Log("FORGEFLAMEPIPE-TRIGGER-HOLD start pipe=" + first.ordinal + " spot=" + Vec(spot)
            + " triggerIndex=" + first.triggerColliderIndex);
    }

    private void ForgeFlamePipeSampleTriggerHold()
    {
        ForgeFlamePipeRecord first = forgeFlamePipeRecords.Count == 0 ? null : forgeFlamePipeRecords[0];
        if (first == null) return;
        forgeFlamePipeTriggerHoldFrames++;
        first.triggerHoldFrames++;
        PixelCollider collider = null;
        if (first.rigidbody != null && first.rigidbody.PixelColliders != null
            && first.triggerColliderIndex >= 0
            && first.triggerColliderIndex < first.rigidbody.PixelColliders.Count)
            collider = first.rigidbody.PixelColliders[first.triggerColliderIndex];
        List<TriggerCollisionData> triggers = collider == null ? null : collider.TriggerCollisions;
        bool overlap = first.rigidbody != null
            && forgeFlamePipePlayer != null && first.contactBodies.Contains(forgeFlamePipePlayer.specRigidbody);
        if (overlap)
        {
            forgeFlamePipeTriggerHoldOverlaps++;
            first.triggerHoldOverlaps++;
            if (forgeFlamePipeTriggerHoldFirstOverlapFrame < 0)
                forgeFlamePipeTriggerHoldFirstOverlapFrame = Time.frameCount;
            if (first.triggerHoldFirstOverlapFrame < 0)
                first.triggerHoldFirstOverlapFrame = Time.frameCount;
        }
        bool latched = first.burstStartFrame >= 0;
        if (latched && !first.triggerHoldLatched)
        {
            first.triggerHoldLatched = true;
            forgeFlamePipeTriggerHoldLatched++;
            if (forgeFlamePipeTriggerHoldFirstLatchFrame < 0)
                forgeFlamePipeTriggerHoldFirstLatchFrame = Time.frameCount;
            if (forgeFlamePipeActivationSource == "none")
                forgeFlamePipeActivationSource = "trigger-hold";
        }
        if (forgeFlamePipeTriggerHoldFrames % ForgeFlamePipeTriggerHoldSampleEvery != 0) return;
        if (forgeFlamePipeTriggerHoldRows.Count >= ForgeFlamePipeTriggerHoldRowsCap)
        {
            forgeFlamePipeTriggerHoldRowsDropped++;
            return;
        }
        forgeFlamePipeTriggerHoldRows.Add(ForgeFlamePipeObject(
            "frame", Time.frameCount, "at", Time.realtimeSinceStartup,
            "overlap", overlap, "overlaps", forgeFlamePipeTriggerHoldOverlaps,
            "triggerCount", triggers == null ? 0 : triggers.Count,
            "latched", latched, "rendererOn", first.framesRendererOn > 0,
            "damageEvents", first.damageEvents));
    }

    private Dictionary<string, object> ForgeFlamePipeControlDriveRow()
    {
        return ForgeFlamePipeObject(
            "mode", forgeFlamePipeActivationSource,
            "ready", forgeFlamePipeControlReady,
            "readyFrame", forgeFlamePipeControlReadyFrame,
            "waitedFrames", forgeFlamePipeControlWaitFrames,
            "attempts", forgeFlamePipeDriveAttempts,
            "projectilesCreated", forgeFlamePipeProjectileCreated,
            "beamAttempted", forgeFlamePipeBeamAttempted,
            "beamGun", forgeFlamePipeBeamGunName,
            "beamSkip", forgeFlamePipeBeamSkip,
            "beamFrames", forgeFlamePipeBeamFrames,
            "rows", forgeFlamePipeControlRows);
    }

    private Dictionary<string, object> ForgeFlamePipeTriggerDriveRow()
    {
        return ForgeFlamePipeObject(
            "primary", "trigger-hold",
            "holdSeconds", ForgeFlamePipeTriggerHoldSeconds,
            "started", forgeFlamePipeTriggerHoldStarted,
            "done", forgeFlamePipeTriggerHoldDone,
            "frames", forgeFlamePipeTriggerHoldFrames,
            "overlaps", forgeFlamePipeTriggerHoldOverlaps,
            "firstOverlapFrame", forgeFlamePipeTriggerHoldFirstOverlapFrame,
            "latched", forgeFlamePipeTriggerHoldLatched,
            "firstLatchFrame", forgeFlamePipeTriggerHoldFirstLatchFrame,
            "activationSource", forgeFlamePipeActivationSource,
            "rowsDropped", forgeFlamePipeTriggerHoldRowsDropped,
            "rows", forgeFlamePipeTriggerHoldRows,
            // The original's only bank-projectile path is the private `FireBullet()`, which its own
            // `HandleBurst` never calls (decompiled/ForgeFlamePipeController.cs:56-106); the hook
            // counts real invocations instead of assuming the method implies a projectile.
            "bulletsFromBank", forgeFlamePipeFireBulletCalls,
            "fireBulletCalls", forgeFlamePipeFireBulletCalls,
            "damageCarrier", "PixelColliders[trigger].TriggerCollisions walk inside HandleBurst");
    }

    // ---- the drive -----------------------------------------------------------------------------
    // The player's own native input path: `forceAimPoint` + `forceFire*`, which
    // `PlayerController` itself reads once per Update (decompiled/PlayerController.cs:8434/8456/8481).
    // Nothing here calls the weapon's fire methods and nothing spawns a projectile directly; a run
    // where the shot never reaches the pipe reports a latch of -1 instead of a fabricated one.
    private void AdvanceForgeFlamePipePulse()
    {
        if (forgeFlamePipePlayer == null || forgeFlamePipeRecords.Count == 0) return;
        ForgeFlamePipeRecord first = forgeFlamePipeRecords[0];
        forgeFlamePipePulseFrames++;
        if (forgeFlamePipePulseStage == 0) return;
        // Keep the real bodies moving across their own discovered trigger bands: a trigger entry
        // only survives a frame while the engine re-registers it, so a body that never moves is a
        // body that is never in `TriggerCollisions` when the original's loop reads the list. The
        // player itself stays in the first pipe's band; every per-pipe target wobbles in its own.
        Vector2 direction = ForgeFlamePipeDirectionVector(first.direction);
        Vector2 perpendicular = new Vector2(-direction.y, direction.x);
        float wobble = (Time.frameCount % 2 == 0) ? 0.35f : -0.35f;
        forgeFlamePipePlayer.usingForcedInput = true;
        forgeFlamePipePlayer.forcedInput = perpendicular * wobble;
        foreach (AIActor target in forgeFlamePipeTargets)
        {
            if (target == null || target.specRigidbody == null) continue;
            if (!target.specRigidbody.Velocity.Equals(Vector2.zero)) forgeFlamePipeTargetFramesNonZeroVelocity++;
            target.specRigidbody.Velocity = perpendicular * wobble * 0.5f;
        }
        if (forgeFlamePipePulseStage == 6)
        {
            // Primary drive: stand the player's real body on the pipe's own trigger collider, where
            // the original's damage band really is, and sample what the component and trigger list
            // really do. Nothing here starts the burst or invokes a private method; the player's own
            // shot below stays the control record of the component's only latch path.
            if (!forgeFlamePipeTriggerHoldStarted)
            {
                forgeFlamePipeTriggerHoldStarted = true;
                forgeFlamePipeTriggerHoldStartedAt = Time.realtimeSinceStartup;
                ForgeFlamePipeWarpOntoTrigger();
            }
            forgeFlamePipePlayer.usingForcedInput = true;
            forgeFlamePipePlayer.forcedInput = Vector2.zero;
            forgeFlamePipePlayer.forceFire = false;
            forgeFlamePipePlayer.forceFireDown = false;
            forgeFlamePipePlayer.forceFireUp = false;
            ForgeFlamePipeSampleTriggerHold();
            if (Time.realtimeSinceStartup - forgeFlamePipeTriggerHoldStartedAt < ForgeFlamePipeTriggerHoldSeconds)
                return;
            forgeFlamePipeTriggerHoldDone = true;
            forgeFlamePipePulseStage = 7;
            Log("FORGEFLAMEPIPE-TRIGGER-HOLD done frames=" + forgeFlamePipeTriggerHoldFrames
                + " overlaps=" + forgeFlamePipeTriggerHoldOverlaps
                + " latched=" + forgeFlamePipeTriggerHoldLatched
                + " activationSource=" + forgeFlamePipeActivationSource);
            return;
        }
        if (forgeFlamePipePulseStage == 7)
        {
            // D6(a): only press once the player's own input path is really usable; the wait is
            // bounded and published instead of silently pressing into a locked/overridden player.
            forgeFlamePipeControlWaitFrames++;
            forgeFlamePipePlayer.usingForcedInput = true;
            forgeFlamePipePlayer.forcedInput = Vector2.zero;
            Dictionary<string, object> row = ForgeFlamePipeControlReadinessRow("wait");
            bool ready = (bool)row["ready"];
            if (ready && forgeFlamePipeControlReadyFrame < 0)
            {
                forgeFlamePipeControlReady = true;
                forgeFlamePipeControlReadyFrame = Time.frameCount;
                forgeFlamePipeControlRows.Add(row);
            }
            if (ready || forgeFlamePipeControlWaitFrames >= 120)
            {
                if (!ready) forgeFlamePipeControlRows.Add(row);
                Log("FORGEFLAMEPIPE-CONTROL-READY ready=" + ready + " frame=" + forgeFlamePipeControlReadyFrame
                    + " waited=" + forgeFlamePipeControlWaitFrames);
                forgeFlamePipePulseStage = 1;
            }
            return;
        }
        if (forgeFlamePipePulseStage == 8)
        {
            // D6(b): the original's own beam latch, driven by a real beam weapon from the game's own
            // database. Nothing is fabricated and no private method is called.
            ForgeFlamePipeRecord current = ForgeFlamePipeCurrentPipe();
            if (forgeFlamePipeBeamStartFrame < 0)
            {
                forgeFlamePipeBeamStartFrame = Time.frameCount;
                forgeFlamePipeBeamFrames = 0;
                Gun beamGun = ForgeFlamePipeFindBeamGun(out forgeFlamePipeBeamSkip);
                if (beamGun != null && forgeFlamePipePlayer != null && forgeFlamePipePlayer.inventory != null)
                {
                    try
                    {
                        forgeFlamePipePlayer.inventory.AddGunToInventory(beamGun, true);
                        forgeFlamePipeBeamGunName = beamGun.name;
                        forgeFlamePipeBeamFiring = true;
                    }
                    catch (Exception error) { forgeFlamePipeBeamSkip = "equip threw " + error.Message; }
                }
                forgeFlamePipeControlRows.Add(ForgeFlamePipeObject(
                    "stage", "beam", "frame", Time.frameCount, "gun", forgeFlamePipeBeamGunName,
                    "skip", forgeFlamePipeBeamSkip));
                Log("FORGEFLAMEPIPE-BEAM-FALLBACK start gun=" + (forgeFlamePipeBeamGunName ?? "none")
                    + " skip=" + (forgeFlamePipeBeamSkip ?? "-"));
            }
            forgeFlamePipeBeamFrames++;
            Vector2 aim = current == null ? forgeFlamePipePulseAim : current.spawnPosition;
            forgeFlamePipePlayer.forceAimPoint = aim;
            forgeFlamePipePlayer.forceFire = true;
            forgeFlamePipePlayer.forceFireDown = true;
            forgeFlamePipePlayer.forceFireUp = false;
            bool latched = false;
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
                if (record.burstStartFrame >= 0) latched = true;
            if (latched || forgeFlamePipeBeamFrames > 240)
            {
                forgeFlamePipeBeamFiring = false;
                forgeFlamePipePlayer.forceFire = false;
                forgeFlamePipePlayer.forceFireDown = false;
                forgeFlamePipePlayer.forceFireUp = false;
                if (latched) forgeFlamePipeActivationSource = "control-beam";
                Log("FORGEFLAMEPIPE-BEAM-FALLBACK done frames=" + forgeFlamePipeBeamFrames
                    + " latched=" + latched + " source=" + forgeFlamePipeActivationSource);
                forgeFlamePipePulseStage = 4;
            }
            return;
        }
        if (forgeFlamePipePulseStage == 1)
        {
            // #74 D3: walk the placed pipes in placement order and aim at the next unlatched pipe's
            // own body collider, so the real bullet reaches the non-trigger collision the engine's
            // `OnRigidbodyCollision` requires. Only when every placed pipe really latched does the
            // drive finish, so "several pipes" cannot pass with only the first one activated.
            ForgeFlamePipeRecord current = null;
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
                if (record.burstStartFrame < 0) { current = record; break; }
            if (current == null)
            {
                forgeFlamePipePulseStage = 5;
                forgeFlamePipePlayer.forceFire = false;
                forgeFlamePipePlayer.forceFireDown = false;
                forgeFlamePipePlayer.forceFireUp = false;
                Log("FORGEFLAMEPIPE-DRIVE complete latched=" + ForgeFlamePipeLatchedCount()
                    + " placed=" + forgeFlamePipeRecords.Count);
                return;
            }
            forgeFlamePipePulsePipe = current.ordinal;
            forgeFlamePipePulseAim = current.spawnPosition;
            forgeFlamePipePlayer.forceAimPoint = forgeFlamePipePulseAim;
            forgeFlamePipePlayer.forceFire = true;
            forgeFlamePipePlayer.forceFireDown = true;
            forgeFlamePipePlayer.forceFireUp = false;
            forgeFlamePipePulsePressFrame = Time.frameCount;
            int before = 0;
            IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
            if (ids != null) before = ids.Count;
            forgeFlamePipeLoads.Add(ForgeFlamePipeObject("at", Time.realtimeSinceStartup,
                "pipe", current.ordinal,
                "aimX", forgeFlamePipePulseAim.x, "aimY", forgeFlamePipePulseAim.y,
                "pressFrame", forgeFlamePipePulsePressFrame, "hostProjectileIds", before));
            current.driveAttempts++;
            current.drivePressFrame = forgeFlamePipePulsePressFrame;
            forgeFlamePipeDriveAttempts++;
            forgeFlamePipeProjectileCreatedBefore = before;
            forgeFlamePipePulseStage = 2;
            Log("FORGEFLAMEPIPE-DRIVE press pipe=" + current.ordinal + " frame=" + forgeFlamePipePulsePressFrame
                + " aim=" + Vec(forgeFlamePipePulseAim) + " hostProjectiles=" + before
                + " attempt=" + current.driveAttempts);
            return;
        }
        if (forgeFlamePipePulseStage == 2)
        {
            forgeFlamePipePlayer.forceAimPoint = forgeFlamePipePulseAim;
            forgeFlamePipePlayer.forceFire = true;
            // Keep the control press down for the whole bounded window: the engine reads one press
            // state per Update and only sets its own "continue firing" flag after a successful
            // attack, so a single press frame is not enough if that frame was gated (weapon just
            // equipped, a queued animation or a reload). The window is still bounded by the observed
            // shot table growth and the timeout below.
            forgeFlamePipePlayer.forceFireDown = true;
            forgeFlamePipePlayer.forceFireUp = false;
            // Stop holding once the engine's own projectile table really grew, so the drive is
            // driven by the observed shot rather than by a fixed frame count.
            IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
            int now = ids == null ? 0 : ids.Count;
            if (now > forgeFlamePipeProjectileCreatedBefore || Time.frameCount - forgeFlamePipePulsePressFrame > 12)
            {
                forgeFlamePipeProjectileCreated += now - forgeFlamePipeProjectileCreatedBefore;
                forgeFlamePipePulseStage = 3;
                forgeFlamePipePulseReleaseFrame = Time.frameCount;
            }
            return;
        }
        if (forgeFlamePipePulseStage == 3)
        {
            forgeFlamePipePlayer.forceAimPoint = forgeFlamePipePulseAim;
            forgeFlamePipePlayer.forceFire = false;
            forgeFlamePipePlayer.forceFireDown = false;
            forgeFlamePipePlayer.forceFireUp = true;
            // The release is held two real frames because the engine clears its own firing latch a
            // frame later (decompiled/PlayerController.cs:8481).
            if (Time.frameCount > forgeFlamePipePulseReleaseFrame)
            {
                forgeFlamePipePlayer.forceFireUp = false;
                forgeFlamePipePulseStage = 4;
                forgeFlamePipePulseLatchFrame = Time.frameCount;
            }
            return;
        }
        // Stage 4: wait for the pipe this press aimed at to latch. A miss is retried a bounded
        // number of times per pipe; a pipe that never latched keeps its negative latch in the
        // evidence instead of a fabricated burst, and the next unlatched pipe is attempted.
        if (forgeFlamePipePulseStage == 4)
        {
            ForgeFlamePipeRecord current = ForgeFlamePipeCurrentPipe();
            if (current != null && current.burstStartFrame >= 0)
            {
                Log("FORGEFLAMEPIPE-DRIVE latched pipe=" + current.ordinal
                    + " frame=" + current.burstStartFrame + " attempts=" + current.driveAttempts);
                if (ForgeFlamePipeLatchedCount() >= forgeFlamePipeRecords.Count)
                {
                    forgeFlamePipePulseStage = 5;
                    Log("FORGEFLAMEPIPE-DRIVE complete latched=" + ForgeFlamePipeLatchedCount()
                        + " placed=" + forgeFlamePipeRecords.Count);
                    return;
                }
                if (Time.frameCount > forgeFlamePipePulseReleaseFrame + 3)
                {
                    forgeFlamePipePulseStage = 1;
                }
                return;
            }
            int waited = Time.frameCount - forgeFlamePipePulseLatchFrame;
            int attempts = current == null ? 0 : current.driveAttempts;
            if (waited <= 60) return;
            if (attempts < 3)
            {
                forgeFlamePipePulseStage = 1;
                Log("FORGEFLAMEPIPE-DRIVE retry pipe=" + (current == null ? -1 : current.ordinal)
                    + " frame=" + Time.frameCount + " waited=" + waited + " attempts=" + attempts);
                return;
            }
            if (forgeFlamePipeProjectileCreated == 0 && !forgeFlamePipeBeamAttempted)
            {
                forgeFlamePipeBeamAttempted = true;
                forgeFlamePipePulseStage = 8;
                Log("FORGEFLAMEPIPE-DRIVE beam-fallback start pipe="
                    + (current == null ? -1 : current.ordinal));
                return;
            }
            ForgeFlamePipeRecord next = null;
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
                if (record.burstStartFrame < 0 && record.ordinal != (current == null ? -1 : current.ordinal))
                { next = record; break; }
            if (next == null)
            {
                forgeFlamePipePulseStage = 5;
                Log("FORGEFLAMEPIPE-DRIVE exhausted latched=" + ForgeFlamePipeLatchedCount()
                    + " placed=" + forgeFlamePipeRecords.Count);
            }
            else
            {
                forgeFlamePipePulseStage = 1;
                Log("FORGEFLAMEPIPE-DRIVE skip pipe=" + (current == null ? -1 : current.ordinal)
                    + " next=" + next.ordinal);
            }
            return;
        }
    }

    private ForgeFlamePipeRecord ForgeFlamePipeCurrentPipe()
    {
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
            if (record.ordinal == forgeFlamePipePulsePipe) return record;
        return null;
    }

    private int ForgeFlamePipeLatchedCount()
    {
        int latched = 0;
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
            if (record.burstStartFrame >= 0) latched++;
        return latched;
    }

    private void EndForgeFlamePipePulse()
    {
        forgeFlamePipePulseStage = 0;
        if (forgeFlamePipePlayer == null) return;
        forgeFlamePipePlayer.forceFire = false;
        forgeFlamePipePlayer.forceFireDown = false;
        forgeFlamePipePlayer.forceFireUp = false;
        forgeFlamePipePlayer.forceAimPoint = null;
        forgeFlamePipePlayer.usingForcedInput = false;
        forgeFlamePipePlayer.forcedInput = Vector2.zero;
    }

    // ---- verdict ---------------------------------------------------------------------------------
    private void ValidateForgeFlamePipe()
    {
        ForgeFlamePipeCheck(projectileInstanceIssue == 74, "the issue id is this instance's own ticket", null);
        ForgeFlamePipeCheck(!forgeFlamePipeHarnessFailed, "the harness did not record a failure", null);
        ForgeFlamePipeCheck(forgeFlamePipeRowsDropped == 0 && projectileCaseFrameDrops == 0
            && forgeFlamePipeSparksDropped == 0 && forgeFlamePipeRemoteRowsDropped == 0
            && ForgeFlamePipeContactSamplesDropped() == 0,
            "the bounded evidence series carried every row it was asked for: cap=" + forgeFlamePipeRowCap
            + " rows=" + forgeFlamePipeTimelineRows + " pipeDrops=" + forgeFlamePipeRowsDropped
            + " frameDrops=" + projectileCaseFrameDrops + " sparkDrops=" + forgeFlamePipeSparksDropped
            + " replicaDrops=" + forgeFlamePipeRemoteRowsDropped, null);
        // The window must really have contained a spewing pipe: a window spent on a silent pipe is a
        // harness shortfall and is never a pass.
        int spewed = 0;
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
            if (record.framesRendererOn > 0) spewed++;
        // #74 判据纠正（momus-74 核对）：票面不要求该管自己生成弹丸，也不要求激活弹丸来自
        // 玩家 forceFire；窗口内“有弹丸帧”只在确实存在激活弹丸时才成为判据。
        if (forgeFlamePipeProjectileCreated > 0)
            ForgeFlamePipeCheck(forgeFlamePipePlayer != null && forgeFlamePipePlayerCurrentWindow() > 0,
                "the measured window really contained frames with live projectiles", "performance");
        else
            ForgeFlamePipeUncovered("performance: live projectile frames",
                "no activation projectile existed in the window (the pipe's own spew is an environment"
                + " contact zone, not a projectile)");
        // The original burst is the authority's: the client is designed never to latch one, so the
        // "a pipe really spewed" observation is required from the authority only.
        if (role == "A")
            ForgeFlamePipeCheck(spewed > 0, "the measured window really contained a spewing pipe", "performance");
        ForgeFlamePipeCheck(forgeFlamePipeCameraFrames > 0, "the main camera was readable while sampling", "screenVisible");
        ForgeFlamePipeCheck(forgeFlamePipeCameraOnScreen > 0,
            "at least one real pipe projected inside the camera viewport", "screenVisible");
        // The in-fire screenshot belongs to the authority's own spewing pipe; the client's pipe is
        // never latched by design, so its screenVisible group rests on the readable main camera and
        // on the real placed pipe projecting inside the viewport.
        if (role == "A")
        {
            bool landed = false;
            foreach (Dictionary<string, object> capture in forgeFlamePipeInFireCaptures)
                if ((bool)capture["landed"]) landed = true;
            ForgeFlamePipeCheck(landed, "an in-fire screenshot landed on disk", "screenVisible");
            if (!landed) ForgeFlamePipeUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                forgeFlamePipeCaptureRequested == 0
                    ? "no capture was ever requested: no frame had a spewing pipe with an enabled vfx renderer"
                    : forgeFlamePipeCaptureFailed + " capture request(s) never produced a non-empty file");
        }
        ForgeFlamePipeCheck(forgeFlamePipeRoomName != null && forgeFlamePipeLayoutHash != null,
            "the run published the room it really measured in and its layout hash", "peersSync");
        ForgeFlamePipeCheck(forgeFlamePipePlacementScans > 0,
            "the placement cell search really scanned real room cells scans=" + forgeFlamePipePlacementScans
            + " candidates=" + forgeFlamePipePlacementCandidates, "peersSync");
        int placed = 0, positioned = 0, withController = 0, withTrigger = 0;
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
        {
            if (record.instance != null && record.controller != null) withController++;
            if (record.positionMatchesCell) positioned++;
            if (record.triggerColliderIndex >= 0 && record.triggerColliderCount >= 1) withTrigger++;
            placed++;
        }
        ForgeFlamePipeCheck(placed == forgeFlamePipeRequested && withController == placed,
            "every requested pipe copy exists with its original controller placed=" + placed
            + " withController=" + withController + " requested=" + forgeFlamePipeRequested, "objectExists");
        ForgeFlamePipeCheck(positioned == placed,
            "every pipe copy landed on the deterministic cell it was placed at positioned=" + positioned, "objectExists");
        ForgeFlamePipeCheck(withTrigger == placed,
            "every pipe copy kept a real trigger collider for the original's damage loop withTrigger=" + withTrigger, "objectExists");
        int profileMatched = 0;
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
        {
            ForgeFlamePipeConfig config = forgeFlamePipeConfig;
            if (config == null) break;
            if (record.damageToEnemies == config.damageToEnemies
                && record.timeToSpew == config.timeToSpew
                && record.timeBetweenBullets == config.timeBetweenBullets
                && record.direction == config.direction
                && String.Equals(record.endSpriteName, config.endSpriteName, StringComparison.Ordinal)
                && String.Equals(record.loopAnimationName, config.loopAnimationName, StringComparison.Ordinal)
                && String.Equals(record.outAnimationName, config.outAnimationName, StringComparison.Ordinal))
                profileMatched++;
        }
        ForgeFlamePipeCheck(profileMatched == placed && placed > 0,
            "every placed copy really ran on the discovered prefab profile matched=" + profileMatched
            + " of " + placed, "objectExists");
        if (role == "A")
        {
            int latched = 0, single = 0;
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
            {
                if (record.burstStartFrame >= 0) latched++;
                if (record.burstStarts == 1) single++;
            }
            ForgeFlamePipeCheck(latched >= 1,
                "the real bullet activation latched the original's own burst at least once latched=" + latched, "objectExists");
            ForgeFlamePipeCheck(single == latched,
                "no pipe started a second burst, so the latch really latches single=" + single + " latched=" + latched, "objectExists");
            if (latched == 0)
                ForgeFlamePipeUnobserved("objectExists", "a pipe latched by a real projectile collision",
                    "the drive fired " + forgeFlamePipeDriveAttempts + " press(es) but no pipe's own"
                    + " OnRigidbodyCollision ever saw an OtherRigidbody carrying a Projectile");
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
            {
                if (record.burstStartFrame < 0) continue;
                ForgeFlamePipeCheck(record.activatorWasProjectile || record.activatorWasBeam,
                    "pipe " + record.ordinal + " recorded the real activator rigidbody it was latched by"
                    + " prefab=" + record.activatorPrefab + " worldId=" + record.activatorWorldId
                    + " projectile=" + record.activatorWasProjectile + " beam=" + record.activatorWasBeam, "objectExists");
                ForgeFlamePipeCheck(record.fireSpriteSet,
                    "pipe " + record.ordinal + " really set its own broken sprite on burst"
                    + " sprite=" + record.liveSpriteName + " endSprite=" + record.endSpriteName, "objectExists");
                ForgeFlamePipeCheck(record.framesRendererOn > 0,
                    "pipe " + record.ordinal + " really enabled its own vfx renderers frames=" + record.framesRendererOn, "screenVisible");
                ForgeFlamePipeCheck(record.loopClipPlayed > 0,
                    "pipe " + record.ordinal + " really played its own loop animation frames=" + record.loopClipPlayed, "screenVisible");
                ForgeFlamePipeCheck(ForgeFlamePipeSparksNear(record) > 0,
                    "pipe " + record.ordinal + " really emitted the original's own linear spark burst"
                    + " attributed=" + ForgeFlamePipeSparksNear(record), "screenVisible");
                ForgeFlamePipeCheck(record.exitFrame >= 0 && record.framesRendererOff > 0,
                    "pipe " + record.ordinal + " really reached its own exit and disabled its vfx renderers"
                    + " exitFrame=" + record.exitFrame + " framesOff=" + record.framesRendererOff, "objectExists");
                ForgeFlamePipeCheck(record.outClipPlayed > 0 || record.symbolsAtExit > 0,
                    "pipe " + record.ordinal + " played its own out animation on exit"
                    + " outClipPlayed=" + record.outClipPlayed, "screenVisible");
                ForgeFlamePipeCheck(record.damageEvents >= 1,
                    "pipe " + record.ordinal + " really applied its own environment/fire damage to a"
                    + " body that was in its own trigger list events=" + record.damageEvents
                    + " total=" + record.damageTotal.ToString("R", CultureInfo.InvariantCulture), "peersSync");
                if (record.damageEvents == 0)
                    ForgeFlamePipeUnobserved("peersSync", "a real damage application from pipe " + record.ordinal,
                        "the pipe spewed for " + record.framesRendererOn + " frames but no"
                        + " Environment/Fire ApplyDamage of " + record.damageToEnemies
                        + " or " + ForgeFlamePipePlayerDamage + " was observed while a real body was in its trigger list");
                foreach (SpeculativeRigidbody body in record.contactBodies)
                {
                    bool enemy = body != null && body.gameActor is AIActor;
                    float expected = enemy ? record.damageToEnemies : ForgeFlamePipePlayerDamage;
                    bool seen = false;
                    foreach (Dictionary<string, object> row in record.damageRows)
                        if ((bool)row["enemy"] == enemy && (float)row["amount"] == expected) seen = true;
                    ForgeFlamePipeCheck(seen,
                        "pipe " + record.ordinal + " applied its own exact "
                        + expected.ToString("R", CultureInfo.InvariantCulture)
                        + (enemy ? " enemy" : " player") + " damage to a real body that was in its own"
                        + " trigger list body=" + (body == null || body.gameObject == null ? "<gone>" : body.gameObject.name),
                        "peersSync");
                    break;
                }
                if (record.contactBodies.Count == 0)
                    ForgeFlamePipeUnobserved("peersSync",
                        "a real body inside pipe " + record.ordinal + "'s own trigger list",
                        "the engine's trigger list was empty for every sampled frame (triggerFrames="
                        + record.triggerFrames + "), so the original's damage loop had nothing to walk");
            }
            // 票面①的 6/0.5 双证据（momus-74 D3）：真实接触带同时含玩家与 AIActor，实时伤害行
            // 必须同时出现原版的 DamageToEnemies（对 AIActor）与 0.5（对其他 GameActor）。
            bool playerAmountRow = false, enemyAmountRow = false;
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
            {
                if (record.burstStartFrame < 0) continue;
                foreach (Dictionary<string, object> row in record.damageRows)
                {
                    bool enemy = (bool)row["enemy"];
                    float amount = (float)row["amount"];
                    if (!enemy && amount == ForgeFlamePipePlayerDamage) playerAmountRow = true;
                    if (enemy && amount == record.damageToEnemies) enemyAmountRow = true;
                }
            }
            ForgeFlamePipeCheck(playerAmountRow && enemyAmountRow,
                "the real contact band published both of the original's own damage amounts"
                + " player0.5=" + playerAmountRow + " enemyDamage=" + enemyAmountRow, "peersSync");
            // trigger-hold 是接触带证据主源，不是激活通路（momus-74 D4）：真实 body 必须真的进过
            // 所放管自己的 trigger 列表；激活仍由上方 activator 判据把守。
            ForgeFlamePipeCheck(forgeFlamePipeTriggerHoldStarted && forgeFlamePipeTriggerHoldFrames > 0
                && forgeFlamePipeTriggerHoldOverlaps > 0 && forgeFlamePipeTriggerHoldRowsDropped == 0,
                "the primary trigger hold really put the player body inside the pipe's own trigger"
                + " collider holdFrames=" + forgeFlamePipeTriggerHoldFrames
                + " overlaps=" + forgeFlamePipeTriggerHoldOverlaps
                + " rowDrops=" + forgeFlamePipeTriggerHoldRowsDropped, "objectExists");
            // #74 判据纠正（momus-74 D1）：control-fire 的弹丸产出只作记录，不设为通过硬门。
            if (forgeFlamePipeProjectileCreated == 0)
                ForgeFlamePipeUncovered("control-activation: the player's own forceFire path produced no projectile",
                    "attempts=" + forgeFlamePipeDriveAttempts + " created=0; the real latch came from "
                    + forgeFlamePipeActivationSource
                    + (forgeFlamePipeBeamFrames > 0 ? " (beam fallback frames=" + forgeFlamePipeBeamFrames + ")" : "")
                    + "; the ticket never required the pipe to create its own projectile");
            // ⑤ 口径（momus-74 D2）：只有玩家自己的弹丸真实存在时，才要求 world id 可读。
            if (forgeFlamePipeProjectileCreated > 0)
                ForgeFlamePipeCheck(forgeFlamePipeSeenIds.Count > 0,
                    "the authority observed its own real projectile world ids count=" + forgeFlamePipeSeenIds.Count, "peersSync");
            else
                ForgeFlamePipeUncovered("projectile-id (⑤): no player projectile existed",
                    "the per-id cross-peer join stays partially covered; the pipe's spew is not a projectile");
        }
        else
        {
            int latched = 0;
            foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
                if (record.burstStartFrame >= 0) latched++;
            ForgeFlamePipeCheck(latched == 0,
                "the client never latched a burst itself: the activation is the authority's", "peersSync");
            ForgeFlamePipeCheck(forgeFlamePipePulseStage == 0 && forgeFlamePipeDriveAttempts == 0
                && forgeFlamePipePulsePressFrame == 0,
                "the client never drove the activation input", "peersSync");
            // #74 判据纠正（momus-74 D5）：该管不是弹丸实体，产品侧也不复制该接触区；跨端
            // replicas 只作记录，不设硬门。
            ForgeFlamePipeCheck(forgeFlamePipeRemoteMissingSprite == 0,
                "every sampled replica resolved a real sprite missing=" + forgeFlamePipeRemoteMissingSprite, "peersSync");
            ForgeFlamePipeCheck(forgeFlamePipeRemoteRendererDisabled == 0,
                "no sampled replica had a disabled renderer disabled=" + forgeFlamePipeRemoteRendererDisabled, "peersSync");
            if (forgeFlamePipeRemoteReceived == 0)
                ForgeFlamePipeUncovered("cross-peer: no replicated activator projectile",
                    "the remote projectile table was empty for the whole window; the pipe's own spew is"
                    + " an environment contact zone and is not replicated by the product, so the activator"
                    + " id join stays partially covered");
        }
        if (!forgeFlamePipeMotion)
        {
            ForgeFlamePipeCheck(forgeFlamePipeTimelineRows == 0,
                "Performance wrote no per-pipe timeline rows rows=" + forgeFlamePipeTimelineRows, "performance");
        }
        else if (role == "A")
        {
            // The client never latches and therefore never fills a trigger list, so the "Motion
            // recorded the real per-frame timeline" observation is the authority's alone.
            ForgeFlamePipeCheck(forgeFlamePipeTimelineRows > 0,
                "Motion recorded the real per-frame timeline rows=" + forgeFlamePipeTimelineRows, "performance");
        }
        ForgeFlamePipeCheck(forgeFlamePipeNonFinite == 0,
            "no non-finite measurement was published nonFinite=" + forgeFlamePipeNonFinite, "performance");
        ForgeFlamePipePublishGroups();
        forgeFlamePipeValidated = true;
        forgeFlamePipePassed = ForgeFlamePipeAllChecks();
        if (!forgeFlamePipePassed && forgeFlamePipeUnobserved.Count > 0)
            Log("FORGEFLAMEPIPE verdict false because " + forgeFlamePipeUnobserved.Count
                + " required observation(s) were never made");
    }

    private int forgeFlamePipeProjectileCreatedBefore;

    private int ForgeFlamePipeContactSamplesDropped()
    {
        int dropped = 0;
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords) dropped += record.listRowsDropped;
        return dropped;
    }

    private int ForgeFlamePipeSparksNear(ForgeFlamePipeRecord record)
    {
        if (!record.shootPointResolved) return 0;
        int hits = 0;
        foreach (ForgeFlamePipeSparks sparks in forgeFlamePipeSparks)
        {
            if (record.burstStartFrame < 0) continue;
            if (sparks.frame < record.burstStartFrame) continue;
            if (record.exitFrame >= 0 && sparks.frame > record.exitFrame) continue;
            if (Vector3.Distance(sparks.from, record.shootPointPosition) > 1.5f) continue;
            hits++;
            sparks.attributed++;
        }
        return hits;
    }

    // A real count of the shared low-overhead frame series' page-2 entries, published so the
    // "the window was not silent" claim is arithmetic rather than prose.
    private int forgeFlamePipeWindowFrames;
    private int forgeFlamePipeWindowCounted;

    private int forgeFlamePipePlayerCurrentWindow()
    {
        forgeFlamePipeWindowFrames = 0;
        forgeFlamePipeWindowCounted = 0;
        forgeFlamePipeFrameTimes.Clear();
        List<ProjectileCaseFrame> frames = projectileCaseFrames;
        if (frames == null) return 0;
        foreach (ProjectileCaseFrame frame in frames)
        {
            if (frame.phase != 2) continue;
            forgeFlamePipeWindowFrames++;
            forgeFlamePipeFrameTimes.Add(frame.ms);
            if (frame.count > 0) forgeFlamePipeWindowCounted++;
        }
        forgeFlamePipeFrameTimes.Sort();
        return forgeFlamePipeWindowFrames;
    }

    private void ForgeFlamePipePublishGroups()
    {
        foreach (string group in forgeFlamePipeGroupOrder)
            if (!forgeFlamePipeGroups.ContainsKey(group))
                forgeFlamePipeGroups.Add(group, new List<Dictionary<string, object>>());
    }

    // ---- evidence -----------------------------------------------------------------------------------
    private static Dictionary<string, object> ForgeFlamePipeObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData ForgeFlamePipePlainJson(fsData data)
    {
        // Object-valued dictionaries otherwise carry FullSerializer's $content/$type wrappers.
        // Publishing plain JSON is what lets the independent PowerShell reader see numbers and arrays.
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return ForgeFlamePipePlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = ForgeFlamePipePlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = ForgeFlamePipePlainJson(values[i]);
        }
        return data;
    }

    private void WriteForgeFlamePipeEvidence()
    {
        List<Dictionary<string, object>> pipes = new List<Dictionary<string, object>>();
        foreach (ForgeFlamePipeRecord record in forgeFlamePipeRecords)
        {
            Dictionary<string, object> row = ForgeFlamePipeObject(
                "ordinal", record.ordinal,
                "prefab", record.prefabName, "components", record.components,
                "spawnCellX", record.spawnCell.x, "spawnCellY", record.spawnCell.y,
                "spawnX", record.spawnPosition.x, "spawnY", record.spawnPosition.y,
                "positionMatchesCell", record.positionMatchesCell,
                "damageToEnemies", record.damageToEnemies, "timeToSpew", record.timeToSpew,
                "coneAngle", record.coneAngle, "timeBetweenBullets", record.timeBetweenBullets,
                "direction", record.direction, "directionName", record.directionName,
                "endSpriteName", record.endSpriteName, "loopAnimationName", record.loopAnimationName,
                "outAnimationName", record.outAnimationName,
                "shootPointPath", record.shootPointPath, "shootPointResolved", record.shootPointResolved,
                "shootPointX", record.shootPointPosition.x, "shootPointY", record.shootPointPosition.y,
                "colliderCount", record.colliderCount, "colliderSummary", record.colliderSummary,
                "triggerColliderIndex", record.triggerColliderIndex,
                "triggerColliderWidth", record.triggerColliderWidth,
                "triggerColliderHeight", record.triggerColliderHeight,
                "triggerColliderOffsetX", record.triggerColliderOffsetX,
                "triggerColliderOffsetY", record.triggerColliderOffsetY,
                "triggerColliderLayer", record.triggerColliderLayer,
                "triggerColliderIsTrigger", record.triggerColliderIsTrigger);
            if (role == "A")
            {
                row.Add("rigidbodyCalls", record.rigidbodyCalls);
                row.Add("rigidbodyProjectileCalls", record.rigidbodyProjectileCalls);
                row.Add("beamCalls", record.beamCalls);
                row.Add("latchedFrame", record.latchedFrame);
                row.Add("latchedAt", record.latchedAt);
                row.Add("burstStarts", record.burstStarts);
                row.Add("burstStartFrame", record.burstStartFrame);
                row.Add("burstStartedAt", record.burstStartedAt);
                row.Add("activatorPrefab", record.activatorPrefab);
                row.Add("activatorComponents", record.activatorComponents);
                row.Add("activatorWasProjectile", record.activatorWasProjectile);
                row.Add("activatorWasBeam", record.activatorWasBeam);
                row.Add("activatorWorldId", record.activatorWorldId);
                row.Add("fireSpriteSet", record.fireSpriteSet);
                row.Add("liveSpriteName", record.liveSpriteName);
                // #74 D3: the drive is per pipe -- every pipe publishes how many real presses were
                // aimed at it and on which frame, beside its own activator world id above.
                row.Add("driveAttempts", record.driveAttempts);
                row.Add("drivePressFrame", record.drivePressFrame);
                // #74 drive fix: the trigger hold is the primary drive; these fields say how much of
                // it this pipe really saw and which native path really latched its burst.
                row.Add("activationSource", record.activationSource);
                row.Add("triggerHoldFrames", record.triggerHoldFrames);
                row.Add("triggerHoldOverlaps", record.triggerHoldOverlaps);
                row.Add("triggerHoldFirstOverlapFrame", record.triggerHoldFirstOverlapFrame);
                row.Add("triggerHoldLatched", record.triggerHoldLatched);
                row.Add("fireBulletCalls", record.fireBulletCalls);
            }
            row.Add("framesObserved", record.framesObserved);
            row.Add("framesRendererOn", record.framesRendererOn);
            row.Add("framesRendererOff", record.framesRendererOff);
            row.Add("loopClipPlayed", record.loopClipPlayed);
            row.Add("outClipPlayed", record.outClipPlayed);
            row.Add("exitFrame", record.exitFrame);
            row.Add("exitAt", record.exitAt);
            row.Add("spewSeconds", record.exitFrame < 0 || record.burstStartedAt <= 0f
                ? -1f : record.exitAt - record.burstStartedAt);
            row.Add("triggerFrames", record.triggerFrames);
            row.Add("maxTriggerCount", record.maxTriggerCount);
            row.Add("contactBodies", new List<string>(record.contactBodyNames));
            row.Add("damageEvents", record.damageEvents);
            row.Add("damageTotal", record.damageTotal);
            row.Add("enemyDamageEvents", record.enemyDamageEvents);
            row.Add("enemyDamageTotal", record.enemyDamageTotal);
            row.Add("playerDamageEvents", record.playerDamageEvents);
            row.Add("playerDamageTotal", record.playerDamageTotal);
            row.Add("unattributedDamageEvents", record.unattributedDamageEvents);
            row.Add("damageRows", record.damageRows);
            row.Add("damageRowsDropped", record.damageRowsDropped);
            row.Add("timelineRows", record.listRows);
            row.Add("timelineRowsDropped", record.listRowsDropped);
            row.Add("sparksAttributed", ForgeFlamePipeSparksNear(record));
            pipes.Add(row);
        }
        int rowCap = forgeFlamePipeRowCap;
        int rowCount = forgeFlamePipeTimelineRows;
        List<float> times = forgeFlamePipeFrameTimes;
        int stages = forgeFlamePipeWindowFrames;
        int withBullets = forgeFlamePipeWindowCounted;
        // #74 D2: the long-frame and GC0 series belong to both axes. They are counted from the
        // shared page-2 frame series independently of the Motion-only timeline file, so the
        // Performance axis publishes its own real values instead of a structural zero.
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        List<ProjectileCaseFrame> allFrames = projectileCaseFrames ?? new List<ProjectileCaseFrame>();
        foreach (ProjectileCaseFrame frame in allFrames)
        {
            if (frame.phase != 2) continue;
            if (frame.ms > 50f) over50++;
            if (frame.ms > 100f) over100++;
            if (firstGc < 0) firstGc = frame.gc0;
            lastGc = frame.gc0;
        }
        if (forgeFlamePipeMotion)
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "forge-flame-pipe-timeline.tsv")))
            {
                writer.WriteLine("seconds\tframe\tpipe\tframeMs\trendererOn\ttriggerCount\tliveProjectiles\tgc0");
                foreach (ProjectileCaseFrame frame in allFrames)
                {
                    writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.frame
                        + "\tpipe\t" + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t\t\t" + frame.count
                        + "\t" + frame.gc0);
                }
            }
        ForgeFlamePipeConfig config = forgeFlamePipeConfig;
        Dictionary<string, object> configRow = config == null ? null : ForgeFlamePipeObject(
            "prefab", config.prefabName, "components", config.componentList,
            "damageToEnemies", config.damageToEnemies, "timeToSpew", config.timeToSpew,
            "coneAngle", config.coneAngle, "timeBetweenBullets", config.timeBetweenBullets,
            "direction", config.direction, "directionName", config.directionName,
            "endSpriteName", config.endSpriteName, "loopAnimationName", config.loopAnimationName,
            "outAnimationName", config.outAnimationName,
            "vfxCount", config.vfxCount, "vfxSummary", config.vfxSummary,
            "shootPointPath", config.shootPointPath,
            "colliderCount", config.colliderCount, "triggerColliderCount", config.triggerColliderCount,
            "obstacleColliderCount", config.obstacleColliderCount, "colliderSummary", config.colliderSummary,
            "prototypeIndex", config.prototypeIndex, "placedIndex", config.placedIndex,
            "placedLayer", config.placedLayer, "reachedFromAdditionalLayer", config.reachedFromAdditionalLayer,
            "prototypesScanned", config.prototypesScanned, "placedScanned", config.placedScanned,
            "pipesFound", config.pipesFound, "sortedKeys", config.sortedKeys,
            "discoverySource", config.discoverySource);
        List<Dictionary<string, object>> groups = new Dictionary<string, object>().Count == 0
            ? new List<Dictionary<string, object>>() : null;
        groups = new List<Dictionary<string, object>>();
        Dictionary<string, object> groupMap = new Dictionary<string, object>();
        foreach (string group in forgeFlamePipeGroupOrder) groupMap.Add(group, ForgeFlamePipeGroupRow(group));
        foreach (Dictionary<string, object> capture in forgeFlamePipeInFireCaptures) { }
        Dictionary<string, object> evidence = ForgeFlamePipeObject(
            "schema", 1, "issue", 74, "instanceId", ForgeFlamePipeInstanceId,
            "projectileId", ForgeFlamePipeEntryId,
            "role", role, "validated", forgeFlamePipeValidated, "passed", forgeFlamePipePassed,
            "harnessFailed", forgeFlamePipeHarnessFailed, "harnessReason", forgeFlamePipeHarnessReason,
            "status", forgeFlamePipeHarnessFailed ? "FAIL_HARNESS"
                : forgeFlamePipePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "runtimeType", typeof(ForgeFlamePipeController).FullName,
            "recordType", "hit-activated-contact-zone",
            "measurement", forgeFlamePipeMotion ? "Motion" : "Performance",
            "requested", forgeFlamePipeRequested, "placed", forgeFlamePipeRecords.Count,
            "roomName", forgeFlamePipeRoomName, "layoutHash", forgeFlamePipeLayoutHash,
            "roomIndex", forgeFlamePipeRoomIndex, "prototypeIndex", forgeFlamePipePrototypeIndex,
            "placementCandidates", forgeFlamePipePlacementCandidates,
            "placementScans", forgeFlamePipePlacementScans,
            "placementSource", forgeFlamePipePlacementSource,
            // #74 drive fix: publish both native drive paths, the real weapon state the control
            // record started from, and the real count of the original's only bank-projectile
            // method, so a hold that never activates is explained instead of hidden.
            "driveMode", "trigger-hold-primary+control-fire",
            "activationSource", forgeFlamePipeActivationSource,
            "playerArmed", forgeFlamePipePlayerArmed,
            "playerArm", forgeFlamePipePlayerArmRows,
            "triggerDrive", ForgeFlamePipeTriggerDriveRow(),
            "controlDrive", ForgeFlamePipeControlDriveRow(),
            // #74 fixture adaptation: the discovery is an active construction from the game's own
            // resource databases, not a read of whatever a live floor happened to place.
            "discoveryMethod", forgeFlamePipeConfig == null ? null : forgeFlamePipeConfig.discoverySource,
            "templateCopyHeld", forgeFlamePipeTemplateCopy != null,
            "templateCopyActive", forgeFlamePipeTemplateCopy != null && forgeFlamePipeTemplateCopy.activeSelf,
            "config", configRow, "pipes", pipes,
            "sparks", ForgeFlamePipeSparksRows(),
            "sparksTotal", forgeFlamePipeSparks.Count, "sparksDropped", forgeFlamePipeSparksDropped,
            "conclusions", groupMap,
            "unobserved", forgeFlamePipeUnobserved.Count > 0,
            "unobservedCount", forgeFlamePipeUnobserved.Count, "unobservedItems", forgeFlamePipeUnobserved,
            "checks", forgeFlamePipeChecks,
            "uncovered", forgeFlamePipeUncovered,
            "uncoveredCount", forgeFlamePipeUncoveredItems.Count, "uncoveredItems", forgeFlamePipeUncoveredItems,
            "rows", rowCount, "rowDrops", forgeFlamePipeRowsDropped, "rowCap", rowCap,
            "sampleSeconds", forgeFlamePipeObservedSeconds,
            "windowFrames", stages, "windowBulletFrames", withBullets,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc, "frameDrops", projectileCaseFrameDrops,
            "driveAttempts", forgeFlamePipeDriveAttempts,
            "projectilesCreated", forgeFlamePipeProjectileCreated,
            "loads", forgeFlamePipeLoads,
            "hostIds", ForgeFlamePipeHostIdRows(),
            "seenIds", new List<uint>(forgeFlamePipeSeenIds),
            "remoteProjectiles", forgeFlamePipeRemoteRows,
            "remoteReceived", forgeFlamePipeRemoteReceived, "remoteSampled", forgeFlamePipeRemoteSampled,
            "remoteMissingSpriteSamples", forgeFlamePipeRemoteMissingSprite,
            "remoteRendererDisabledSamples", forgeFlamePipeRemoteRendererDisabled,
            "remoteOnScreenSamples", forgeFlamePipeRemoteOnScreen,
            "remoteRowsDropped", forgeFlamePipeRemoteRowsDropped,
            "remoteRowCap", forgeFlamePipeRemoteRowCap,
            "targetSpawned", forgeFlamePipeTarget != null,
            "targetX", forgeFlamePipeTargetPosition.x, "targetY", forgeFlamePipeTargetPosition.y,
            "targetFramesNonZeroVelocity", forgeFlamePipeTargetFramesNonZeroVelocity,
            "targetCount", forgeFlamePipeTargets.Count,
            "targets", ForgeFlamePipeTargetRows(),
            "playerInsideBand", true,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "fixtureHealth", InstanceFixtureHealth,
            "selectorSource", forgeFlamePipeSelectorSource,
            "boundary", "Original ForgeFlamePipeController only. The prefab, its serialized field"
                + " values, its sprite and animation names, its ShootPoint and both of its pixel"
                + " colliders are read from the real prefab the game's own forge-floor resource"
                + " yields (one runtime copy is held because that resource may be unloaded), never"
                + " from a decompiled default or a BulletBank key. The activation is the engine's own"
                + " OnRigidbodyCollision and"
                + " OnBeamCollision delegates; a projectile that never reaches the pipe's non-trigger"
                + " collider publishes a negative latch instead of a fabricated burst."
                + " FireBullet is never called from HandleBurst and whether an external animation"
                + " event calls it is NOT verified here; it is recorded as uncovered."
                + " The damage goes through the original's own PixelColliders[1].TriggerCollisions"
                + " walk, with the original's own DamageToEnemies for an AIActor and 0.5 for any"
                + " other GameActor, as Fire/Environment. The primary drive is the trigger hold: the"
                + " player's real body is warped onto the placed pipe's own trigger collider and the"
                + " fixture samples the real trigger list, the component's own state and every damage"
                + " row; the player's own shot is kept as the control record (activationSource says"
                + " which native path really started a burst, and bulletsFromBank counts real"
                + " FireBullet invocations instead of assuming the method spawns one). Both peers"
                + " place their own copy at the same deterministic cell; only the authority drives,"
                + " and any burst it reports came through the pipe's own delegates."
                + " Performance never records per-pipe timelines and never reduces the pipes, the"
                + " particles or the effects.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Forge flame pipe evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ForgeFlamePipePlainJson(data)));
    }

    private List<Dictionary<string, object>> ForgeFlamePipeTargetRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < forgeFlamePipeTargets.Count; i++)
        {
            AIActor target = forgeFlamePipeTargets[i];
            Vector2 position = i < forgeFlamePipeTargetPositions.Count
                ? forgeFlamePipeTargetPositions[i] : Vector2.zero;
            rows.Add(ForgeFlamePipeObject("pipe", i,
                "actor", target == null ? null : target.name,
                "guid", target == null ? null : target.EnemyGuid,
                "x", position.x, "y", position.y,
                "health", target == null || target.healthHaver == null
                    ? 0f : target.healthHaver.GetCurrentHealth(),
                "aiEnabled", target != null && target.behaviorSpeculator != null
                    && target.behaviorSpeculator.enabled));
        }
        return rows;
    }

    private List<Dictionary<string, object>> ForgeFlamePipeSparksRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        if (!forgeFlamePipeMotion) return rows;
        int index = 0;
        foreach (ForgeFlamePipeSparks sparks in forgeFlamePipeSparks)
        {
            if (index++ >= 2048) break;
            rows.Add(ForgeFlamePipeObject("at", sparks.at, "frame", sparks.frame,
                "count", sparks.count, "fromX", sparks.from.x, "fromY", sparks.from.y,
                "toX", sparks.to.x, "toY", sparks.to.y, "attributed", sparks.attributed));
        }
        return rows;
    }

    private List<Dictionary<string, object>> ForgeFlamePipeHostIdRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (uint id in forgeFlamePipeSeenIds) rows.Add(ForgeFlamePipeObject("worldId", id));
        return rows;
    }
}
