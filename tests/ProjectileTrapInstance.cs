// #73: ProjectileTrapController -- the wall-mounted trap that builds its bullet straight from its
// own ProjectileModule. One ticket, one instance id ("projectiletrap-aimed-volley"), one subject.
//
// Ticket: docs/current/w1-tickets-20261017/issue-73.md, test id projectile-trap-module-shot,
// entry id ATK-ENV-PROJECTILE-TRAP.
//
// THE SPAWN POINT, VERIFIED BEFORE WRITING (the ticket is explicit that this is a TRAP and not an
// enemy, and that the source default must never stand in for the prefab):
//
//   decompiled/ProjectileTrapController.cs:4    `class ProjectileTrapController : BasicTrapController`
//                                              -- a `DungeonPlaceableBehaviour`/`TrapController`, no
//                                              AIActor anywhere in the chain
//   decompiled/TrapController.cs:4             `class TrapController : DungeonPlaceableBehaviour`
//   decompiled/PrototypeDungeonRoom.cs:316     `GetComponentInChildren<ProjectileTrapController>()`
//                                              -- the controller sits on a CHILD of the placed root
//   decompiled/StaticReferenceManager.cs:18    `public static List<ProjectileTrapController> AllProjectileTraps`
//   decompiled/RobotDave.cs:50-185             the whole trap getter family -- and there is NO
//                                              ProjectileTrap getter in it, so this trap has no
//                                              `BraveResources` name to load by
//
//   The prefab was located in the shipped bundles, not inferred. `shared_auto_002` carries
//   `assets/data/prefabs/traps/forge_face_shoots{east,south,west}.prefab`; the GameObject that
//   carries `ProjectileTrapController` is a CHILD of a root that carries `DungeonPlaceableBehaviour`
//   + `PlacedWallDecorator`, which is exactly the shape PrototypeDungeonRoom.cs:316 looks through.
//   The child also carries the tk2dSprite/tk2dSpriteAnimator and a child named `shootopoint`, and it
//   carries NO SpeculativeRigidbody -- so `component.Shooter = base.specRigidbody` in the original
//   assigns null, which this driver measures rather than assumes.
//
//   This driver does NOT hard-code that path as a lookup. It scans the bundles' asset names, loads
//   the candidates and keeps the ones that really carry a ProjectileTrapController, and it publishes
//   what it scanned and what each candidate proved. A build with a different resource set is
//   discovered, not mistaken for a failure.
//
// WHY THIS TICKET IS AN INDEPENDENT GAP (measured by this driver, never assumed from a class name):
//   * `BasicTrapController.Trigger()` is what the product patches
//     (src/EtgMultiplayerEnvironment.cs:684-688, TrapTriggerPrefix/TrapTriggerPostfix). The prefab's
//     own serialized `triggerMethod` is Timer (2), and `BasicTrapController.Update` calls
//     `TriggerTrap(null)` DIRECTLY (decompiled/BasicTrapController.cs:197-200) -- it never goes
//     through `Trigger()`. So a timer-driven trap fire is invisible to the product's trap channel.
//   * A ProjectileTrapController has NO AIBulletBank, so `EnemyBankProjectileCreated`
//     (src/EtgMultiplayerProjectiles.cs:135) is never reached for its bullet at all; and
//     `HandleTrapBankProjectile` (:185) would refuse it anyway, because it requires a
//     CartTurretController/SimpleTurretController parent.
//   * `CaptureEnemyProjectile` (src/EtgMultiplayerProjectiles.cs:548-558) requires
//     `projectile.Owner as AIActor` to be non-null. The original never sets `Owner` -- it sets
//     `Shooter = base.specRigidbody` and `TrapOwner = this` (decompiled/ProjectileTrapController.cs:56-57).
//
//   The driver therefore MEASURES whether the trap's bullet acquires a network id and whether the
//   client receives a replica. If the channel does not carry it, the peersSync group fails with the
//   real numbers instead of the ticket being scored from an assumption.
//
// HOW THIS DRIVER DRIVES IT -- the game's own paths, nothing synthesized:
//   * The prefab is placed with the real placement verb,
//     `DungeonPlaceableBehaviour.InstantiateObject(room, loc, deferConfiguration)` ->
//     `DungeonPlaceableUtility.InstantiateDungeonPlaceable`
//     (decompiled/DungeonPlaceableBehaviour.cs:34-37, DungeonPlaceableUtility.cs:6-70). Both
//     `BasicTrapController.ConfigureOnPlacement` and `PlacedWallDecorator.ConfigureOnPlacement` run
//     exactly as they do in a generated room.
//   * The trap is then left completely alone. Its own `Update` counts down its own serialized
//     `triggerTimerDelay`/`triggerTimerDelay1` and its own `TriggerTrap` builds the bullet through
//     `SpawnManager.SpawnProjectile` with `projectileModule.GetCurrentProjectile()`, applies
//     `overrideProjectileData` via `baseData.SetAll`, and spawns `shootVfx` at `shootPoint`. No
//     cadence, no direction, no speed, no range, no damage and no effect is re-implemented here.
//   * The client-request scenario calls the public `BasicTrapController.Trigger()`
//     (decompiled/BasicTrapController.cs:236-239) -- the same entry the game's own callers use
//     (decompiled/Exploder.cs:419, SilencerInstance.cs:314, BossFinalBulletGunonSlamBehavior.cs:94,
//     RobotPastController.cs:118 and four more). That is the native entry the product patches, so
//     the request/ack/replay chain is exercised through its real hinge.
//
// WHAT IS MEASURED, per the ticket's acceptance checklist:
//   * the prefab's own bindings, read off the live component (triggerMethod, the delay pair, the
//     reset/active/trigger times, the damage/damageMethod, the placeable size, shootDirection, the
//     module's shootStyle/sequenceStyle/projectile count, the module projectile's real prefab + sprite
//     + baseData, the overrideProjectileData, shootVfx, shootPoint, and whether the child carries a
//     SpeculativeRigidbody), published side by side with the C# field defaults that provably differ
//     (decompiled/ProjectileData.cs:11-17 writes damage 2.5 / speed 10 / range 10 / force 10), so no
//     source default is presented as a prefab value. `bankKey` is published as null with
//     `bankKeyUsedAsPrefabName = false`: this prefab has no bank, and its asset name is never used as
//     a bank key or vice versa.
//   * one trigger result per `TriggerTrap` call: the original rejects only `ShootStyle.Beam`
//     (decompiled/ProjectileTrapController.cs:36-40); the non-Beam branch spawns exactly one bullet
//     and then exactly one muzzle VFX at `shootPoint` with the direction's own angle.
//   * the override really overwrote: the live `baseData` after `SetAll` is compared field by field
//     with `overrideProjectileData`, and the prefab's own module projectile values are published
//     alongside so the difference (speed 7 -> 6) is visible as a measurement.
//   * a real damage collision: `Projectile.HandleDamage` is observed on the spawned bullet and the
//     `HealthHaver.ApplyDamage` it causes is observed on the live player in the same call, so the
//     health change is attributed to that bullet rather than inferred.
//   * a real native termination, and the player's own health series.
//   * per-id authority/client comparison: the authority's own bullet ids against the client's
//     `remoteProjectiles` replicas, plus the client's own locally spawned trap bullets published
//     separately (they are a real observation, not noise to be hidden).
//   * Motion vs Performance frame percentiles over a window that really held live bullets, with GC,
//     drops and an explicit uncovered list.
//
// INTEGRATOR: this file supplies exactly three call sites and the three shared registration files are
// untouched. The sites to wire are
//   (1) tests/RealPlayProbe.cs, the Awake() diagnostic-install chain:
//           InstallProjectileTrapDiagnostics(observation);
//   (2) tests/RealPlayProbe.cs, the LateUpdate() observation block:
//           if (ProjectileTrapMode) ObserveProjectileTrapFrame();
//   (3) tests/RealPlayProjectileInstance.cs, the ProjectileInstanceChecks() dispatch head:
//           if (ProjectileTrapMode) { yield return ProjectileTrapChecks(); yield break; }
//   (4) tests/run_real_play_probe.ps1, BOTH the copied-source name list and the csc source list:
//           'ProjectileTrapInstance.cs'
//   (5) tests/run_real_play_probe.ps1, the argument block that is admitted only for an enumerated id
//       list (~line 669): `-etgm-projectile-count` and `-etgm-projectile-observation` are carried for
//       that list alone, so 'projectiletrap-aimed-volley' must be added there or this driver will run
//       on its own published defaults. The driver reads those two arguments defensively and publishes
//       whether each one was really on the argv, so the missing registration is visible rather than
//       silently absorbed.
//   Also required by the shared arena: 'projectiletrap-aimed-volley' must be registered in
//   tests/RealPlayProjectileInstanceArena.cs's own instance-id constants (outside this file's scope),
//   otherwise ProjectileInstanceArena.Enabled is false and this driver stops with FAIL_ARENA.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    // This ticket's own instance id. Every other id is refused by the shared arena admission and by
    // this driver's own Mode gate, so no neighbour's run can answer this ticket.
    private const string ProjectileTrapInstanceId = "projectiletrap-aimed-volley";
    private const int ProjectileTrapIssue = 73;
    private const string ProjectileTrapEntryId = "ATK-ENV-PROJECTILE-TRAP";
    private const string ProjectileTrapTestId = "projectile-trap-module-shot";

    // ---------------------------------------------------------------- bounds
    //
    // Every bound below is derived from the real worst case in a comment, and every bound that is
    // ACTUALLY HIT is counted and routed into this file's own uncovered/unobserved machinery. Merely
    // raising a number would not be a fix; a truncated collection must never be readable as complete.
    //
    // CAP A -- real traps placed in one run. The ticket's pressure axis asks for several real traps on
    // the original cadence and nothing here wants a specific total: the layout below packs traps on a
    // 2-column grid of the frozen arena (ProjectileInstanceArenaPlan.RoomWidth 40 x RoomHeight 30), and
    // a fire lane must run to the room edge for the bullet's own 1000-unit range to be exercised.
    // 2 columns x 8 rows = 16 lanes of >= 20 open cells each, which is the most this arena can hold
    // without two lanes sharing a row; a request above that is truncated and named.
    private const int ProjectileTrapMaximumTraps = 16;
    // CAP B -- recorded volleys across the whole run. Worst case: 16 traps, the runner's own longest
    // admitted window is 90s (run_real_play_probe.ps1 ValidateRange(5,90) on -ProjectileSeconds), and
    // the prefab's cadence is the mean of its two non-zero delays (decompiled/BasicTrapController.cs:162-178
    // builds the delay list from triggerTimerDelay/triggerTimerDelay1). 16 x 90 / 1.0s = 1440, so 2048
    // is 1.42x the worst case. A cap hit is counted and named.
    private const int ProjectileTrapMaximumVolleys = 2048;
    // CAP C -- per-volley per-tick sample series. The bullet cannot reach its own range end (range
    // 1000 at the overridden 6 u/s = 10000 ticks) and ends on a real collision; the longest straight
    // lane inside this arena is 40 units, i.e. 40 / (6/60) = 400 ticks. 600 is 1.5x that, so a series
    // is only ever truncated by a bullet that outlives its own arena, and the truncation is counted.
    private const int ProjectileTrapMaximumSamples = 600;
    // CAP D -- the client's replica table. Worst case: one replica per recorded volley, 2048; a pool
    // reuse can re-register an id, so 4x the volley bound (8192) is the honest headroom.
    private const int ProjectileTrapRemoteMaximumIds = 8192;
    // CAP E -- the replica position series. The replica is sampled once per frame; the shortest honest
    // window the runner admits is 5s at up to 240fps = 1200 frames, so 2400 is 2x that.
    private const int ProjectileTrapRemoteMaximumSamples = 2400;
    // CAP F -- the bundle scan. This build ships 12 bundles under StreamingAssets/Assets; 512 is 42x
    // that, so a truncated scan cannot happen on this build and a build that exceeded it would be
    // named through uncovered rather than silently reported as a complete scan.
    private const int ProjectileTrapBundleScanMaximum = 512;
    private const int ProjectileTrapInFireCaptureLimit = 3;
    private const float ProjectileTrapInFireCaptureSpacing = 12f;
    // The trap count used when the runner does not carry -etgm-projectile-count for this id. The value
    // and the fact that the argument was absent are both published; it is never presented as a request.
    private const int ProjectileTrapDefaultTraps = 1;
    private const int ProjectileTrapPerformanceTraps = 8;
    // The staged health of the damage observer. The prefab's own override damage is 0.5, so this is a
    // device margin and not a claim about the original; the per-hit DELTA is what is scored.
    private const float ProjectileTrapPlayerHealthStaged = 1000f;
    private const float ProjectileTrapBuddyHealthStaged = 1000f;
    // Re-top floor for the staged observer. The prefab's own override damage is 0.5, so this floor only
    // keeps the observation device alive; the per-hit delta is what the evidence scores.
    private const float ProjectileTrapPlayerHealthFloor = 200f;
    // r2d (lead ruling 2026-10-20): both termination drains are bounded at 15s; the request drain runs
    // on a closed set (the trap is quiesced first), so a longer bound can actually reach zero alive.
    private const float ProjectileTrapDrainSeconds = 15f;
    // The original's own asset-name scan token. It is a scan token only: the asset that really carries
    // the component is what gets loaded, and its full path is published.
    private const string ProjectileTrapAssetToken = "face_shoots";
    // Published for comparison only. decompiled/ProjectileData.cs:11-17 defines these defaults, so a
    // live value equal to one of them could be the default rather than a prefab value; the driver
    // publishes both sides so the reader can see which of the live values are provably not defaults.
    private const float ProjectileTrapSourceDefaultDamage = 2.5f;
    private const float ProjectileTrapSourceDefaultSpeed = 10f;
    private const float ProjectileTrapSourceDefaultRange = 10f;
    private const float ProjectileTrapSourceDefaultForce = 10f;

    private bool ProjectileTrapMode
    {
        get { return String.Equals(projectileInstanceId, ProjectileTrapInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- recorded objects

    private sealed class ProjectileTrapNode
    {
        public int index;
        public string bundle, asset, prefabName;
        public Vector2 baseCell;
        public GameObject root;
        public ProjectileTrapController controller;
        public string components;
        public string parentComponents;
        // prefab values, all read off the live component
        public int triggerMethod, damageMethod, shootDirection, placeableWidth, placeableHeight;
        public bool isPassable, animateChildren, triggerOnBlank, triggerOnExplosion;
        public float triggerTimerDelay, triggerTimerDelay1, triggerTimerOffset;
        public float resetDelay, activeTime, triggerDelay, damage;
        public string trapSwitchState;
        public int shootStyle, sequenceStyle, moduleProjectileCount, burstShotCount;
        public float moduleCooldown, moduleAngleVariance, modulePositionOffsetX, modulePositionOffsetY;
        public bool usesOptionalFinalProjectile;
        public string moduleProjectilePrefab, moduleProjectileSprite, moduleProjectileSpriteCollection;
        public int moduleProjectileSpriteId;
        // Live facts measured on the fired bullets (the serialized template carries no sprite before
        // Projectile.Start; the clone's real sprite/renderer/bounds are read from the bullets the trap
        // itself fired, and are published beside the template value instead of replacing it).
        public string liveProjectileSprite, liveProjectileSpriteCollection;
        public int liveProjectileSpriteId = -1;
        public float liveProjectileWidth, liveProjectileHeight;
        public bool liveProjectileRendererEnabled;
        public int liveProjectileSamples;
        public float moduleProjectileDamage, moduleProjectileSpeed, moduleProjectileRange, moduleProjectileForce, moduleProjectileDamping;
        public bool moduleProjectileCollidesWithPlayer, moduleProjectileCollidesWithEnemies;
        public bool moduleProjectileCollidesWithTiles;
        public string moduleProjectileComponents;
        public bool hasOverride;
        public float overrideDamage, overrideSpeed, overrideRange, overrideForce, overrideDamping;
        public bool hasShootVfx, hasShootPoint, hasSpecRigidbody, hasAnimator, hasSprite;
        public int shootVfxType, shootVfxEffectCount;
        public string shootVfxEffectObject;
        public Vector3 shootPointLocal;
        public Vector2 shootPointWorld;
        public int environmentId;
        public int triggersSeen, triggerCalls, replayTriggers, triggerTrapCalls, beamRefusals;
        public int notes;
    }

    private sealed class ProjectileTrapVolley
    {
        public ProjectileTrapNode trap;
        public int ordinal, triggerOrdinal;
        public string triggerSource;
        public GameObject spawned;
        public Projectile projectile;
        public uint worldId;
        public int spawnFrame;
        public Vector2 spawnPoint;
        public Vector2 direction;
        public float directionDegrees;
        public float speed, damage, range, force, damping;
        public bool overrideMatched, ownerIsNull, shooterBound, trapOwnerBound;
        public bool collidesWithPlayer, collidesWithTiles;
        public string prefab, sprite, material, spriteCollection;
        public int spriteId = -1;
        public float width, height;
        public bool rendererEnabled;
        public string components;
        public bool muzzleObserved;
        public int muzzleFrame;
        public float muzzleAngle;
        public bool muzzleAtShootPoint;
        public int endFrame = -1;
        public string termination;
        // r2d validation-time classification of a volley that is still alive: whether it really left the
        // arena room (recorded as a boundary/uncovered case, never as native-termination evidence) and
        // its last observed coordinates.
        public bool exitRoomAlive;
        public float lastX, lastY, lastInRoomX, lastInRoomY;
        public int lastFrame = -1, exitRoomFrame = -1;
        public bool damageVerdict;
        public int damageFrame = -1;
        public float damageBefore = -1f, damageAfter = -1f, damageApplied;
        public int damageTargetInstance;
        public string damageSourceName;
        public string damageCorrelation;
        public int screenSamples, onScreenSamples, firstOnScreenFrame = -1, lastOnScreenFrame = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public bool sampled;
        public int sampledTicks;
        // Fixture staging: warm-up bullets exist only to calibrate the player hitbox onto the real
        // bullet line; they are published separately and never judged.
        public bool warmup;
        public string projectileRuntimeType;
        public float minPlayerDistance = Single.MaxValue;
        // 采样时机（metis-73 裁定 task-127）：SpawnProjectile 返回时 overrideProjectileData 尚未
        // SetAll、Projectile.Start 尚未执行，所以 spawn 时刻只登记对象身份；override/damage 等由
        // TriggerTrap 返回后的 postfix 回填，speed/direction 由 Start 后的首帧（或 DieInAir 兜底）回填。
        public bool finalized;
        public string finalizeSource;
        public int finalizeFrame = -1;
        public readonly List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
    }

    private readonly List<ProjectileTrapNode> projectileTrapNodes = new List<ProjectileTrapNode>();
    private readonly List<ProjectileTrapVolley> projectileTrapVolleys = new List<ProjectileTrapVolley>();
    private readonly Dictionary<GameObject, ProjectileTrapVolley> projectileTrapVolleyByObject =
        new Dictionary<GameObject, ProjectileTrapVolley>();
    private readonly Dictionary<Projectile, ProjectileTrapVolley> projectileTrapVolleyByProjectile =
        new Dictionary<Projectile, ProjectileTrapVolley>();
    private readonly List<GameObject> projectileTrapOwnedObjects = new List<GameObject>();
    private readonly Dictionary<string, List<Dictionary<string, object>>> projectileTrapGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> projectileTrapGroupOrder = new List<string>(
        new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> projectileTrapChecks = new List<Dictionary<string, object>>();
    private readonly List<string> projectileTrapUncoveredItems = new List<string>();
    private readonly List<string> projectileTrapUnobserved = new List<string>();
    private readonly List<uint> projectileTrapHostIds = new List<uint>();
    private readonly List<Dictionary<string, object>> projectileTrapReplicaRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> projectileTrapInFireCaptures = new List<Dictionary<string, object>>();
    private readonly List<string> projectileTrapScanLines = new List<string>();
    private readonly List<Dictionary<string, object>> projectileTrapCandidates = new List<Dictionary<string, object>>();

    private ProjectileTrapNode projectileTrapCurrent;
    private ProjectileTrapVolley projectileTrapCurrentVolley;
    private bool projectileTrapInTriggerTrap;
    private bool projectileTrapInTriggerCall;
    private bool projectileTrapReplaying;
    private string projectileTrapTriggerSource;
    private float projectileTrapPendingDamageBefore = -1f;
    private HealthHaver projectileTrapPendingDamageHaver;
    private int projectileTrapPendingDamageFrame = -1;
    private string projectileTrapPendingDamageSource;
    private float projectileTrapPendingDamageAmount;
    private Vector2 projectileTrapPendingDamageDirection;
    private bool projectileTrapRunning, projectileTrapMotion, projectileTrapValidated, projectileTrapPassed;
    private bool projectileTrapHarnessFailed, projectileTrapUncovered;
    private string projectileTrapHarnessReason;
    private float projectileTrapStarted, projectileTrapObservedSeconds;
    // Fixture staging / measured window (momus-73 ruling 2026-10-20): warm-up calibrates the player
    // hitbox onto the real bullet line; the measured window is the cadence window only, and the
    // termination drain is published separately so it can never stretch the window.
    private bool projectileTrapWarmup = true, projectileTrapAligned, projectileTrapWindowOpen;
    private PlayerController projectileTrapLanePlayer;
    private Vector2 projectileTrapLaneAnchor, projectileTrapLaneDesiredCenter;
    private float projectileTrapLaneOffsetX, projectileTrapLaneOffsetY, projectileTrapLaneResidual;
    private float projectileTrapWorstLaneResidual;
    private int projectileTrapLaneMisses;
    private float projectileTrapClosestHitboxDistance = -1f;
    private float projectileTrapWindowSeconds, projectileTrapDrainSeconds, projectileTrapWindowStartSeconds;
    private int projectileTrapWarmupVolleys, projectileTrapAliveAtWindowClose, projectileTrapTerminatedAfterWindow;
    private int projectileTrapWindowEndFrame = -1;
    private int projectileTrapDisposalFallbacks;
    // The projectile whose HandleDamage is open, so a real collision's ApplyDamage can be attributed
    // to the bullet even when no TriggerTrap is open (the trap's own bullets hit long after it).
    private Projectile projectileTrapHandlingProjectile;
    private int projectileTrapRequestedTraps, projectileTrapPlacedTraps;
    private bool projectileTrapCountArgPresent, projectileTrapObservationArgPresent;
    private int projectileTrapVolleysDropped, projectileTrapSamplesDropped, projectileTrapTrapsDropped;
    private int projectileTrapReplicaReceived, projectileTrapReplicaSampled, projectileTrapReplicaOnScreen;
    private int projectileTrapReplicaMissingProjectile, projectileTrapReplicaMissingSprite;
    private int projectileTrapReplicaRendererDisabled, projectileTrapReplicaIdsDropped;
    private int projectileTrapReplicaSamplesDropped, projectileTrapLocalBulletsOnClient;
    private int projectileTrapMuzzleObservations, projectileTrapForeignMuzzles;
    private int projectileTrapBoundsDropped, projectileTrapBundleTruncated, projectileTrapNonFinite;
    private int projectileTrapDuplicates, projectileTrapUnbound, projectileTrapBeamRefusals;
    private int projectileTrapWindowFrames, projectileTrapWindowBulletFrames, projectileTrapWindowPeakBullets;
    private bool projectileTrapWindowCovered;
    private float projectileTrapNextCaptureAt;
    private bool projectileTrapCaptureRequested, projectileTrapSawRoomCameraCertificate;
    private int projectileTrapCameraFixtureFrames, projectileTrapCameraNativeFrames, projectileTrapCaptureFailed;
    private int projectileTrapRequestSent, projectileTrapRequestAcked, projectileTrapReplayTriggers;
    private int projectileTrapHostEnvironmentEntries;
    private int projectileTrapWorstSpawnResidualX1000 = -1;
    private int projectileTrapDamageEvents, projectileTrapDamageRejected, projectileTrapDamageUnattributed;
    private int projectileTrapPlayerHealthRetops;
    // Fixture health hold (2026-10-20 r2b evidence recheck): the staged 1000 health is not durable by
    // itself. PlayerStats.RecalculateStats resets a player's maximum health from its own stats
    // (decompiled/PlayerStats.cs:508-510), and the client recovery restore runs exactly that
    // (src/EtgMultiplayerRecoveryState.cs:442) before applying its saved health (:457); in r2b that put
    // the client back to 3 max health, the client player died mid-window, and the product's post-death
    // update/session path stopped replica materialization (misread as a product path). The hold below
    // re-asserts only this fixture's own staged maximum/current health; damage, collision, permissions
    // and invulnerability frames are never touched, and damage events are still recorded as usual.
    private bool projectileTrapHealthStaged, projectileTrapHealthPlayerAlive = true;
    private bool projectileTrapHealthAliveAtRequest, projectileTrapHealthAliveAtValidation;
    private float projectileTrapHealthMaxObserved, projectileTrapHealthMinObserved = Single.MaxValue;
    private float projectileTrapRequestDrainSeconds;
    private int projectileTrapAliveAfterRequestDrain;
    // r2d: the request drain runs on a closed set (trap quiesced first) and every still-alive judged
    // volley is classified once at validation. exitRoomAlive = really outside the arena room bounds and
    // only a boundary/uncovered record; windowEndAlive = still inside the room, an observation shortfall
    // that must stay red. The check, unobserved list and published table all read these same fields.
    private bool projectileTrapRoomCaptured, projectileTrapRequestDrainQuiesced, projectileTrapRequestDrainClosed;
    private float projectileTrapRoomLeft, projectileTrapRoomRight, projectileTrapRoomBottom, projectileTrapRoomTop;
    private readonly List<Dictionary<string, object>> projectileTrapUnterminatedVolleys =
        new List<Dictionary<string, object>>();
    private int projectileTrapNativeTerminated, projectileTrapExitRoomAlive, projectileTrapWindowEndAlive;
    private int projectileTrapRequestDrainJudgedBefore, projectileTrapRequestDrainJudgedAfter;
    private int projectileTrapRequestDrainCallsBefore, projectileTrapRequestDrainCallsAfter;
    private float projectileTrapRequestDrainQuiesceSeconds;
    private string projectileTrapLayout;
    private string projectileTrapGroup = "objectExists";
    private BasicTrapController projectileTrapTriggerTarget;

    // ---------------------------------------------------------------- diagnostics

    private void InstallProjectileTrapDiagnostics(Harmony observation)
    {
        if (!ProjectileTrapMode) return;
        // (1) The product's own hinge: the exact method src/EtgMultiplayerEnvironment.cs:684 patches.
        // Its prefix sends the upstream request on a client and its postfix publishes on the host, so
        // this bracket observes both the request decision and the publish decision.
        MethodInfo trapTrigger = AccessTools.Method(typeof(BasicTrapController), "Trigger", Type.EmptyTypes);
        if (trapTrigger != null)
            observation.Patch(trapTrigger,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapBeforeTrigger"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapAfterTrigger"));
        // (2) The original's own fire. `ProjectileTrapController.TriggerTrap` is the only method that
        // builds this trap's bullet, and its base call is where the Ready guard lives, so one call is
        // one trigger result and the bracket measures exactly that.
        MethodInfo fire = AccessTools.Method(typeof(ProjectileTrapController), "TriggerTrap",
            new Type[] { typeof(SpeculativeRigidbody) });
        if (fire != null)
            observation.Patch(fire,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapBeforeTrapFire"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapAfterTrapFire"));
        // (3) The bullet's own creation verb, the same overload decompiled/ProjectileTrapController.cs:50
        // calls. Attributed to the trap whose TriggerTrap is open, then positively confirmed at (2)'s
        // postfix by the TrapOwner/Shooter the original writes AFTER this returns.
        MethodInfo spawn = AccessTools.Method(typeof(SpawnManager), "SpawnProjectile",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
        if (spawn != null)
            observation.Patch(spawn, postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapAfterSpawnProjectile"));
        // (4) The muzzle, at the exact call decompiled/ProjectileTrapController.cs:43 makes.
        MethodInfo muzzle = AccessTools.Method(typeof(VFXPool), "SpawnAtLocalPosition");
        if (muzzle != null)
            observation.Patch(muzzle, postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapAfterMuzzleVfx"));
        // (5) The real damage verdict on the bullet, and (6) the health change it caused. The prefix
        // only records which projectile is being handled, so a collision long after any TriggerTrap
        // bracket can still attribute the ApplyDamage it causes to that bullet.
        MethodInfo handleDamage = AccessTools.Method(typeof(Projectile), "HandleDamage");
        if (handleDamage != null)
            observation.Patch(handleDamage,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapBeforeHandleDamage"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapAfterHandleDamage"));
        MethodInfo applyDamage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage");
        if (applyDamage != null)
            observation.Patch(applyDamage,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapBeforeApplyDamage"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapAfterApplyDamage"));
        // (7) The native termination of every spawned bullet. DieInAir marks the range/beam path
        // first (its own body calls HandleDestruction at decompiled/Projectile.cs:1598); every other
        // native death (tile collision :2295, actor/rigidbody collision :2367) funnels through
        // HandleDestruction (:1428-1431). Both observers only read; endFrame is written once by
        // whichever fires first. The prefab bullet is the base Projectile component (published as
        // projectileRuntimeType), so no subclass override can route around this method.
        MethodInfo dieInAir = AccessTools.Method(typeof(Projectile), "DieInAir");
        if (dieInAir != null)
            observation.Patch(dieInAir, prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapBeforeDieInAir"));
        MethodInfo destruction = AccessTools.Method(typeof(Projectile), "HandleDestruction");
        if (destruction != null)
            observation.Patch(destruction, prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapBeforeDestruction"));
        // (8) Pooled bullets return through Projectile.OnDespawned. This is only a fallback for a
        // disposal that never reached HandleDestruction, and it is published under its own class so
        // the two paths can never be read as the same evidence.
        MethodInfo despawned = AccessTools.Method(typeof(Projectile), "OnDespawned");
        if (despawned != null)
            observation.Patch(despawned, prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProjectileTrapBeforeDespawned"));
    }

    public static void ProjectileTrapBeforeTrigger(BasicTrapController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        ProjectileTrapNode node = p.ProjectileTrapNodeFor(__instance);
        if (node == null) return;
        p.projectileTrapInTriggerCall = true;
        p.projectileTrapReplaying = p.Field<bool>("replayingTrap");
        p.projectileTrapTriggerTarget = __instance;
        // The product's own decision is read from the live plugin field, not from the prefix's return
        // value: whether this peer is a client is what the request branch turns on.
        bool client = false;
        try { client = !String.Equals(p.role, "A", StringComparison.Ordinal); } catch (Exception) { client = false; }
        if (client) p.projectileTrapRequestSent++;
        p.Log("PROJECTILETRAP trigger-call trap=" + node.index + " replaying=" + p.projectileTrapReplaying
            + " client=" + client);
    }

    public static void ProjectileTrapAfterTrigger(BasicTrapController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        ProjectileTrapNode node = p.ProjectileTrapNodeFor(__instance);
        if (p.projectileTrapInTriggerCall)
        {
            p.projectileTrapInTriggerCall = false;
            if (node != null)
            {
                node.triggerCalls++;
                if (p.projectileTrapReplaying) p.projectileTrapReplayTriggers++;
            }
        }
        p.projectileTrapTriggerTarget = null;
    }

    private ProjectileTrapNode ProjectileTrapNodeFor(BasicTrapController trap)
    {
        if (trap == null) return null;
        for (int i = 0; i < projectileTrapNodes.Count; i++)
            if (ReferenceEquals(projectileTrapNodes[i].controller, trap)) return projectileTrapNodes[i];
        return null;
    }

    public static void ProjectileTrapBeforeTrapFire(ProjectileTrapController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        ProjectileTrapNode node = p.ProjectileTrapNodeFor(__instance);
        if (node == null) return;
        p.projectileTrapInTriggerTrap = true;
        p.projectileTrapCurrent = node;
        p.projectileTrapCurrentVolley = null;
        node.triggerTrapCalls++;
    }

    public static void ProjectileTrapAfterTrapFire(ProjectileTrapController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        ProjectileTrapNode node = p.ProjectileTrapNodeFor(__instance);
        if (node == null) return;
        if (__instance.projectileModule != null
            && (int)__instance.projectileModule.shootStyle == 2)
        {
            node.beamRefusals++;
            p.projectileTrapBeamRefusals++;
        }
        ProjectileTrapVolley volley = p.projectileTrapCurrentVolley;
        if (volley != null)
        {
            // The positive confirmation, read from the bullet the original finished wiring: the
            // original sets TrapOwner = this and Shooter = base.specRigidbody AFTER the spawn
            // (decompiled/ProjectileTrapController.cs:52-57), so both are available here and are
            // never assumed.
            volley.trapOwnerBound = volley.projectile != null && ReferenceEquals(volley.projectile.TrapOwner, __instance);
            volley.shooterBound = volley.projectile != null && ReferenceEquals(volley.projectile.Shooter, __instance.specRigidbody);
            volley.ownerIsNull = volley.projectile == null || volley.projectile.Owner == null;
            volley.muzzleObserved = volley.muzzleFrame >= 0;
            // 采样时机（metis-73 裁定 task-127）：TriggerTrap 返回时 overrideProjectileData 已 SetAll
            // （decompiled/ProjectileTrapController.cs:50-55）、Shooter/TrapOwner 已写（:56-57），所以这些
            // 读数在这里回填，而不是在 spawn postfix 里读 prefab 序列化默认值。
            ProjectileData trapData = volley.projectile == null ? null : volley.projectile.baseData;
            if (trapData != null)
            {
                volley.damage = trapData.damage;
                volley.range = trapData.range;
                volley.force = trapData.force;
                volley.damping = trapData.damping;
                volley.overrideMatched = ProjectileTrapOverrideMatched(node, volley.projectile);
                if (!volley.finalized && volley.projectile.Speed > 0f)
                    p.ProjectileTrapFinalizeMotion(volley, "afterTrapFire");
            }
            p.ProjectileTrapSampleVolley(volley, 0);
        }
        p.projectileTrapInTriggerTrap = false;
        p.projectileTrapCurrent = null;
        p.projectileTrapCurrentVolley = null;
    }

    public static void ProjectileTrapAfterSpawnProjectile(GameObject __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __result == null) return;
        ProjectileTrapNode node = p.projectileTrapCurrent;
        if (!p.projectileTrapInTriggerTrap || node == null) return;
        if (p.projectileTrapVolleysDropped + p.projectileTrapVolleys.Count >= ProjectileTrapMaximumVolleys)
        {
            // CAP B: never a silent drop. The truncated volley is not recorded and the truncation is
            // named through the uncovered machinery during validation.
            p.projectileTrapVolleysDropped++;
            return;
        }
        Projectile projectile = __result.GetComponent<Projectile>();
        if (projectile == null) { p.projectileTrapUnbound++; return; }
        if (p.projectileTrapVolleyByObject.ContainsKey(__result)) { p.projectileTrapDuplicates++; return; }
        ProjectileTrapVolley volley = new ProjectileTrapVolley();
        volley.trap = node;
        volley.ordinal = p.projectileTrapVolleys.Count;
        volley.triggerOrdinal = node.triggerTrapCalls;
        volley.triggerSource = p.projectileTrapTriggerSource;
        volley.spawned = __result;
        volley.projectile = projectile;
        volley.projectileRuntimeType = projectile.GetType().FullName;
        volley.spawnFrame = Time.frameCount;
        volley.spawnPoint = __result.transform.position;
        volley.warmup = p.projectileTrapWarmup;
        if (volley.warmup) p.projectileTrapWarmupVolleys++;
        // 采样时机（metis-73 裁定 task-127）：这个 postfix 在 SpawnProjectile 返回处执行，此时原生
        // overrideProjectileData 还没有 SetAll（decompiled/ProjectileTrapController.cs:50-55），
        // Projectile.Start 也还没跑（Speed/Direction 仍是 0）。所以这里只登记 spawn 时刻
        // 就有效的对象身份字段；override/damage/range/force/damping 由
        // ProjectileTrapAfterTrapFire 回填，speed/direction 由 Start 后的首帧（ObserveProjectileTrapFrame）
        // 或 DieInAir 兜底回填。
        volley.prefab = __result.name;
        volley.sprite = projectile.sprite == null ? null : projectile.sprite.name;
        volley.spriteId = projectile.sprite == null ? -1 : projectile.sprite.spriteId;
        volley.spriteCollection = projectile.sprite == null || projectile.sprite.Collection == null
            ? null : projectile.sprite.Collection.name;
        volley.material = projectile.sprite == null || projectile.sprite.renderer == null
            || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name;
        volley.width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x;
        volley.height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y;
        volley.rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null
            && projectile.sprite.renderer.enabled;
        volley.collidesWithPlayer = projectile.collidesWithPlayer;
        volley.collidesWithTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap;
        List<string> components = new List<string>();
        foreach (Component component in __result.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        volley.components = String.Join(";", components.ToArray());
        p.projectileTrapVolleys.Add(volley);
        p.projectileTrapVolleyByObject.Add(__result, volley);
        p.projectileTrapVolleyByProjectile.Add(projectile, volley);
        p.projectileTrapCurrentVolley = volley;
        p.ProjectileTrapRecordSpawnResidual(node, volley);
        // 防御：池复用等特殊情形下这一刻 Speed 已经是活值时直接 finalize；正常路径不会走这里。
        if (projectile.Speed > 0f) p.ProjectileTrapFinalizeMotion(volley, "spawn");
        p.Log("PROJECTILETRAP volley ord=" + volley.ordinal + " trap=" + node.index
            + " trigger=" + volley.triggerOrdinal + " source=" + (volley.triggerSource ?? "none")
            + " prefab=" + volley.prefab + " sprite=" + volley.sprite
            + " collidesWithPlayer=" + volley.collidesWithPlayer
            + " at=" + volley.spawnPoint.x + "," + volley.spawnPoint.y
            + (volley.warmup ? " warmup=true" : "")
            + " nativeReadings=deferred(native initialization runs after SpawnProjectile returns)");
    }

    private static bool ProjectileTrapOverrideMatched(ProjectileTrapNode node, Projectile projectile)
    {
        if (!node.hasOverride || projectile == null) return false;
        ProjectileData data = projectile.baseData;
        return data.damage == node.overrideDamage && data.speed == node.overrideSpeed
            && data.range == node.overrideRange && data.force == node.overrideForce
            && data.damping == node.overrideDamping;
    }

    private void ProjectileTrapRecordSpawnResidual(ProjectileTrapNode node, ProjectileTrapVolley volley)
    {
        // The muzzle assertion, published as a residual as well as a check: the pool the spawn goes
        // through may quantize the position, so the measured distance is the evidence and a hard
        // equality would be a claim about the pool rather than about the trap.
        float residual = Vector2.Distance(node.shootPointWorld, volley.spawnPoint);
        int thousandths = Mathf.RoundToInt(residual * 1000f);
        if (thousandths > projectileTrapWorstSpawnResidualX1000) projectileTrapWorstSpawnResidualX1000 = thousandths;
    }

    public static void ProjectileTrapAfterMuzzleVfx(VFXPool __instance, Vector3 localPosition, float zRotation, Transform parent)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning) return;
        ProjectileTrapVolley volley = p.projectileTrapCurrentVolley;
        ProjectileTrapNode node = p.projectileTrapCurrent;
        if (!p.projectileTrapInTriggerTrap || node == null || volley == null) return;
        // Only the live trap's own pool counts: many systems share this overload, and attributing a
        // foreign effect to this trigger would invent an ordering that never happened.
        if (!ReferenceEquals(__instance, node.controller.shootVfx)) { p.projectileTrapForeignMuzzles++; return; }
        p.projectileTrapMuzzleObservations++;
        volley.muzzleFrame = Time.frameCount;
        volley.muzzleAngle = zRotation;
        volley.muzzleAtShootPoint = node.controller.shootPoint != null && ReferenceEquals(parent, node.controller.shootPoint);
        p.Log("PROJECTILETRAP muzzle trap=" + node.index + " frame=" + volley.muzzleFrame
            + " angle=" + zRotation + " atShootPoint=" + volley.muzzleAtShootPoint);
    }

    public static void ProjectileTrapBeforeApplyDamage(HealthHaver __instance, float damage, Vector2 direction, string sourceName)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        if (!p.ProjectileTrapIsObservedPlayer(__instance)) return;
        p.projectileTrapPendingDamageHaver = __instance;
        p.projectileTrapPendingDamageBefore = __instance.GetCurrentHealth();
        p.projectileTrapPendingDamageFrame = Time.frameCount;
        p.projectileTrapPendingDamageAmount = damage;
        p.projectileTrapPendingDamageDirection = direction;
        p.projectileTrapPendingDamageSource = sourceName;
    }

    public static void ProjectileTrapAfterApplyDamage(HealthHaver __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        if (!ReferenceEquals(__instance, p.projectileTrapPendingDamageHaver)) return;
        float after = __instance.GetCurrentHealth();
        ProjectileTrapVolley volley = p.projectileTrapCurrentVolley;
        if (volley == null && p.projectileTrapHandlingProjectile != null)
        {
            // A real collision: no TriggerTrap bracket is open, so attribute the health change
            // through the projectile whose HandleDamage is executing right now.
            ProjectileTrapVolley handled;
            if (p.projectileTrapVolleyByProjectile.TryGetValue(p.projectileTrapHandlingProjectile, out handled))
                volley = handled;
        }
        if (volley != null)
        {
            volley.damageFrame = p.projectileTrapPendingDamageFrame;
            volley.damageBefore = p.projectileTrapPendingDamageBefore;
            volley.damageAfter = after;
            volley.damageApplied = p.projectileTrapPendingDamageBefore - after;
            volley.damageTargetInstance = __instance.GetInstanceID();
            volley.damageSourceName = p.projectileTrapPendingDamageSource;
            volley.damageCorrelation = "HandleDamage bracketed this ApplyDamage in the same call";
        }
        p.projectileTrapDamageEvents++;
        if (after >= p.projectileTrapPendingDamageBefore - .0001f) p.projectileTrapDamageRejected++;
        p.projectileTrapPendingDamageHaver = null;
        p.projectileTrapPendingDamageBefore = -1f;
    }

    public static void ProjectileTrapAfterHandleDamage(Projectile __instance, SpeculativeRigidbody rigidbody)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        ProjectileTrapVolley volley;
        if (!p.projectileTrapVolleyByProjectile.TryGetValue(__instance, out volley)) return;
        if (p.projectileTrapPendingDamageHaver != null)
        {
            // The ApplyDamage bracket did not close inside this call: an honest unattributed event.
            p.projectileTrapDamageUnattributed++;
            return;
        }
        if (volley.damageFrame < 0)
        {
            // The verdict fired but no health changed on an observed player: recorded as the real
            // outcome (invulnerability frames, a shield, or a non-player target).
            volley.damageVerdict = true;
            volley.damageCorrelation = "HandleDamage fired for this bullet; no observed-player health change in the same call";
            if (rigidbody != null) volley.damageTargetInstance = rigidbody.GetInstanceID();
            p.projectileTrapDamageUnattributed++;
            return;
        }
        volley.damageVerdict = true;
        p.Log("PROJECTILETRAP damage ord=" + volley.ordinal + " frame=" + volley.damageFrame
            + " before=" + volley.damageBefore + " after=" + volley.damageAfter
            + " applied=" + volley.damageApplied + " source=" + (volley.damageSourceName ?? "null"));
        if (ReferenceEquals(p.projectileTrapHandlingProjectile, __instance))
            p.projectileTrapHandlingProjectile = null;
    }

    public static void ProjectileTrapBeforeDieInAir(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        ProjectileTrapVolley volley;
        if (!p.projectileTrapVolleyByProjectile.TryGetValue(__instance, out volley)) return;
        if (volley.endFrame >= 0) return;
        // 兜底：首帧采样窗口错过时（例如在测量窗口最后一帧才生成），终止前用当时的活值
        // finalize；终止前原生 Start 必已执行。
        if (!volley.finalized && volley.projectile != null)
            p.ProjectileTrapFinalizeMotion(volley, "dieInAir");
        volley.endFrame = Time.frameCount;
        volley.termination = "native:DieInAir";
    }

    public static void ProjectileTrapBeforeDestruction(Projectile __instance, CollisionData lcr)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        ProjectileTrapVolley volley;
        if (!p.projectileTrapVolleyByProjectile.TryGetValue(__instance, out volley)) return;
        // First observer wins: the DieInAir prefix marks its path before its own body reaches
        // HandleDestruction, so this never overwrites an earlier termination.
        if (volley.endFrame >= 0) return;
        if (!volley.finalized) p.ProjectileTrapFinalizeMotion(volley, "destruction");
        volley.endFrame = Time.frameCount;
        volley.termination = ProjectileTrapTerminationLabel(lcr);
        p.Log("PROJECTILETRAP termination ord=" + volley.ordinal + " frame=" + volley.endFrame
            + " kind=" + volley.termination);
    }

    // The native death class, read from the CollisionData the game itself passed in. lcr == null is
    // NOT labelled as range: the game also reaches that form through beam removal and an explicit
    // ForceDestruction, so it stays its own class instead of an invented cause.
    private static string ProjectileTrapTerminationLabel(CollisionData lcr)
    {
        if (lcr == null) return "native:destruction(null)";
        SpeculativeRigidbody other = lcr.OtherRigidbody;
        if (other == null) return "native:collision(tile)";
        if (other.healthHaver != null && instance != null && instance.ProjectileTrapIsObservedPlayer(other.healthHaver))
            return "native:collision(player)";
        return "native:collision(rigidbody)";
    }

    public static void ProjectileTrapBeforeDespawned(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        ProjectileTrapVolley volley;
        if (!p.projectileTrapVolleyByProjectile.TryGetValue(__instance, out volley)) return;
        if (volley.endFrame >= 0) return;
        if (!volley.finalized) p.ProjectileTrapFinalizeMotion(volley, "despawn");
        volley.endFrame = Time.frameCount;
        volley.termination = "native:disposal(OnDespawned)";
        p.projectileTrapDisposalFallbacks++;
        p.Log("PROJECTILETRAP termination ord=" + volley.ordinal + " frame=" + volley.endFrame
            + " kind=" + volley.termination + " (disposal fallback)");
    }

    public static void ProjectileTrapBeforeHandleDamage(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.projectileTrapRunning || __instance == null) return;
        p.projectileTrapHandlingProjectile = __instance;
    }

    // ---------------------------------------------------------------- small helpers

    private bool ProjectileTrapIsObservedPlayer(HealthHaver haver)
    {
        if (haver == null || !GameManager.HasInstance) return false;
        PlayerController[] players = GameManager.Instance.AllPlayers;
        if (players == null) return false;
        for (int i = 0; i < players.Length; i++)
            if (players[i] != null && ReferenceEquals(players[i].healthHaver, haver)) return true;
        return false;
    }

    private bool ProjectileTrapFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        projectileTrapNonFinite++;
        return false;
    }

    private void ProjectileTrapCheck(bool passed, string name)
    {
        projectileTrapChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!projectileTrapGroups.TryGetValue(projectileTrapGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            projectileTrapGroups.Add(projectileTrapGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("PROJECTILETRAP-CHECK " + passed + " " + name);
    }

    private void ProjectileTrapGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!projectileTrapGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            projectileTrapGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        projectileTrapChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed } });
        Log("PROJECTILETRAP-GROUP-" + group + " " + passed + " " + name);
    }

    private void ProjectileTrapHarnessFailure(string reason)
    {
        projectileTrapHarnessFailed = true;
        if (projectileTrapHarnessReason == null) projectileTrapHarnessReason = reason;
        Log("PROJECTILETRAP-HARNESS-FAILURE " + reason);
    }

    private void ProjectileTrapUncovered(string name, string why)
    {
        projectileTrapUncovered = true;
        projectileTrapUncoveredItems.Add(name + " -- " + why);
        Log("PROJECTILETRAP-UNCOVERED " + name + " (" + why + ")");
    }

    private void ProjectileTrapUnobserved(string group, string name, string why)
    {
        projectileTrapUnobserved.Add(group + ": " + name + " -- " + why);
        Log("PROJECTILETRAP-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private static string ProjectileTrapArgOr(string name, string fallback, out bool present)
    {
        RealPlayProbe p = instance;
        string value = p == null ? null : p.Arg(name);
        present = !String.IsNullOrEmpty(value);
        return present ? value : fallback;
    }

    // ---------------------------------------------------------------- discovery

    // The prefab is found by what really carries the component, and everything the scan read is
    // published. `RobotDave` has no ProjectileTrap getter (decompiled/RobotDave.cs:50-185) and
    // `StaticReferenceManager.AllProjectileTraps` is empty at this point in a fresh arena
    // (decompiled/ProjectileTrapController.cs:19 only fills it in Start), so the shipped bundles are
    // the only honest source for the prefab itself.
    private bool DiscoverProjectileTrapPrefab(out GameObject prefab, out string problem)
    {
        prefab = null;
        problem = null;
        projectileTrapScanLines.Clear();
        projectileTrapCandidates.Clear();
        string root = Path.Combine(Application.streamingAssetsPath, "Assets");
        if (!Directory.Exists(root))
        {
            problem = "The shipped asset bundle root is not readable: " + root;
            return false;
        }
        List<string> bundles = new List<string>();
        try
        {
            string[] files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string relative = files[i].Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (relative.Length == 0) continue;
                if (relative.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                bundles.Add(relative);
            }
        }
        catch (Exception error) { problem = "Bundle enumeration failed: " + error.Message; return false; }
        bundles.Sort(StringComparer.Ordinal);
        // CAP F: the scan is bounded and a truncation is named through uncovered, never absorbed.
        if (bundles.Count > ProjectileTrapBundleScanMaximum)
        {
            projectileTrapBundleTruncated = bundles.Count - ProjectileTrapBundleScanMaximum;
            bundles.RemoveRange(ProjectileTrapBundleScanMaximum, bundles.Count - ProjectileTrapBundleScanMaximum);
        }
        int assets = 0, candidates = 0;
        for (int b = 0; b < bundles.Count; b++)
        {
            AssetBundle bundle;
            try { bundle = ResourceManager.LoadAssetBundle(bundles[b]); }
            catch (Exception) { continue; }
            if (bundle == null) continue;
            string[] names;
            try { names = bundle.GetAllAssetNames(); }
            catch (Exception) { continue; }
            if (names == null) continue;
            assets += names.Length;
            for (int n = 0; n < names.Length; n++)
            {
                string name = names[n];
                if (name == null) continue;
                if (name.IndexOf(ProjectileTrapAssetToken, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!name.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;
                candidates++;
                GameObject loaded = null;
                try { loaded = bundle.LoadAsset<GameObject>(name); }
                catch (Exception) { loaded = null; }
                ProjectileTrapController controller = loaded == null ? null
                    : loaded.GetComponentInChildren<ProjectileTrapController>(true);
                projectileTrapCandidates.Add(ChancebulonObject("bundle", bundles[b], "asset", name,
                    "loaded", loaded != null, "carriesProjectileTrap", controller != null,
                    "children", loaded == null ? 0 : loaded.transform.childCount));
                if (loaded == null || controller == null) continue;
                if (prefab == null)
                {
                    prefab = loaded;
                    projectileTrapScanLines.Add("used " + bundles[b] + "|" + name);
                }
                else projectileTrapScanLines.Add("registered, not used " + bundles[b] + "|" + name);
            }
        }
        projectileTrapScanLines.Insert(0, "bundles=" + bundles.Count + " assets=" + assets
            + " tokenCandidates=" + candidates);
        if (prefab == null)
        {
            problem = "No shipped prefab carries a ProjectileTrapController (bundles=" + bundles.Count
                + " assets=" + assets + " token candidates=" + candidates + ").";
            return false;
        }
        return true;
    }

    // The prefab's own serialized values, read off the live component. Nothing here is written back,
    // and the C# field defaults that provably differ are published alongside.
    private void ProjectileTrapReadPrefabValues(ProjectileTrapNode node)
    {
        ProjectileTrapController trap = node.controller;
        node.components = ProjectileTrapComponentNames(trap.gameObject);
        node.parentComponents = trap.transform.parent == null ? null
            : ProjectileTrapComponentNames(trap.transform.parent.gameObject);
        node.triggerMethod = (int)trap.triggerMethod;
        node.damageMethod = (int)trap.damageMethod;
        node.shootDirection = (int)trap.shootDirection;
        node.placeableWidth = trap.placeableWidth;
        node.placeableHeight = trap.placeableHeight;
        node.isPassable = trap.isPassable;
        node.animateChildren = trap.animateChildren;
        node.triggerOnBlank = trap.triggerOnBlank;
        node.triggerOnExplosion = trap.triggerOnExplosion;
        node.triggerTimerDelay = trap.triggerTimerDelay;
        node.triggerTimerDelay1 = trap.triggerTimerDelay1;
        node.triggerTimerOffset = trap.triggerTimerOffset;
        node.resetDelay = trap.resetDelay;
        node.activeTime = trap.activeTime;
        node.triggerDelay = trap.triggerDelay;
        node.damage = trap.damage;
        node.trapSwitchState = trap.TrapSwitchState;
        node.hasSpecRigidbody = trap.specRigidbody != null;
        node.hasSprite = trap.sprite != null;
        node.hasAnimator = trap.spriteAnimator != null;
        ProjectileModule module = trap.projectileModule;
        if (module != null)
        {
            node.shootStyle = (int)module.shootStyle;
            node.sequenceStyle = (int)module.sequenceStyle;
            node.moduleProjectileCount = module.projectiles == null ? 0 : module.projectiles.Count;
            node.burstShotCount = module.burstShotCount;
            node.moduleCooldown = module.cooldownTime;
            node.moduleAngleVariance = module.angleVariance;
            if (module.positionOffset != null)
            {
                node.modulePositionOffsetX = module.positionOffset.x;
                node.modulePositionOffsetY = module.positionOffset.y;
            }
            node.usesOptionalFinalProjectile = module.usesOptionalFinalProjectile;
            if (module.projectiles != null && module.projectiles.Count > 0)
            {
                Projectile template = module.projectiles[0];
                if (template != null)
                {
                    node.moduleProjectilePrefab = template.gameObject.name;
                    node.moduleProjectileComponents = ProjectileTrapComponentNames(template.gameObject);
                    node.moduleProjectileDamage = template.baseData.damage;
                    node.moduleProjectileSpeed = template.baseData.speed;
                    node.moduleProjectileRange = template.baseData.range;
                    node.moduleProjectileForce = template.baseData.force;
                    node.moduleProjectileDamping = template.baseData.damping;
                    node.moduleProjectileCollidesWithPlayer = template.collidesWithPlayer;
                    node.moduleProjectileCollidesWithEnemies = template.collidesWithEnemies;
                    node.moduleProjectileCollidesWithTiles = template.specRigidbody != null
                        && template.specRigidbody.CollideWithTileMap;
                    if (template.sprite != null)
                    {
                        node.moduleProjectileSprite = template.sprite.name;
                        node.moduleProjectileSpriteId = template.sprite.spriteId;
                        node.moduleProjectileSpriteCollection = template.sprite.Collection == null
                            ? null : template.sprite.Collection.name;
                    }
                }
            }
        }
        ProjectileData overrideData = trap.overrideProjectileData;
        node.hasOverride = overrideData != null;
        if (overrideData != null)
        {
            node.overrideDamage = overrideData.damage;
            node.overrideSpeed = overrideData.speed;
            node.overrideRange = overrideData.range;
            node.overrideForce = overrideData.force;
            node.overrideDamping = overrideData.damping;
        }
        node.hasShootVfx = trap.shootVfx != null;
        if (node.hasShootVfx)
        {
            node.shootVfxType = (int)trap.shootVfx.type;
            // VFXPool.effects is VFXComplex[]; each VFXComplex.effects is VFXObject[], and each
            // VFXObject.effect is the GameObject that SpawnAtLocalPosition really instantiates.
            VFXComplex[] pools = trap.shootVfx.effects;
            node.shootVfxEffectCount = pools == null ? 0 : pools.Length;
            for (int i = 0; i < (pools == null ? 0 : pools.Length) && node.shootVfxEffectObject == null; i++)
            {
                VFXObject[] objects = pools[i] == null ? null : pools[i].effects;
                for (int j = 0; j < (objects == null ? 0 : objects.Length); j++)
                {
                    if (objects[j] == null || objects[j].effect == null) continue;
                    node.shootVfxEffectObject = objects[j].effect.name;
                    break;
                }
            }
        }
        node.hasShootPoint = trap.shootPoint != null;
        if (node.hasShootPoint)
        {
            node.shootPointLocal = trap.shootPoint.localPosition;
            node.shootPointWorld = trap.shootPoint.position;
        }
    }

    private static string ProjectileTrapComponentNames(GameObject obj)
    {
        if (obj == null) return null;
        List<string> names = new List<string>();
        foreach (Component component in obj.GetComponents<Component>())
            if (component != null) names.Add(component.GetType().FullName);
        return String.Join(";", names.ToArray());
    }

    // ---------------------------------------------------------------- placement

    // The real placement verb: decompiled/DungeonPlaceableBehaviour.cs:34-37 forwards to
    // DungeonPlaceableUtility.InstantiateDungeonPlaceable, which instantiates the prefab at
    // location + room.area.basePosition and then runs ConfigureOnPlacement on every IPlaceConfigurable
    // in the clone -- BasicTrapController's and PlacedWallDecorator's, both unchanged. The layout is a
    // deterministic function of the arena's own dimensions so both peers place at the same cells.
    private bool PlaceProjectileTrap(GameObject prefab, RoomHandler room, int index, out ProjectileTrapNode node, out string problem)
    {
        node = null;
        problem = null;
        DungeonPlaceableBehaviour behaviour = prefab.GetComponent<DungeonPlaceableBehaviour>();
        if (behaviour == null)
        {
            problem = "The discovered prefab carries no DungeonPlaceableBehaviour, so the game's own"
                + " InstantiateObject/ConfigureOnPlacement chain cannot run for it.";
            return false;
        }
        int column = index / 8, row = index % 8;
        IntVector2 loc = new IntVector2(6 + column * 7, 6 + row * 2);
        if (loc.x + behaviour.placeableWidth >= ProjectileInstanceArenaPlan.RoomWidth
            || loc.y + behaviour.placeableHeight >= ProjectileInstanceArenaPlan.RoomHeight)
        {
            problem = "The layout cell " + loc.x + "," + loc.y + " would place trap " + index
                + " outside the frozen arena (" + ProjectileInstanceArenaPlan.RoomWidth + "x"
                + ProjectileInstanceArenaPlan.RoomHeight + ").";
            return false;
        }
        GameObject placed = null;
        try { placed = behaviour.InstantiateObject(room, loc, false); }
        catch (Exception error)
        {
            problem = "The game's own InstantiateObject threw for trap " + index + " at " + loc.x + "," + loc.y
                + ": " + error.Message;
            return false;
        }
        if (placed == null)
        {
            problem = "The game's own InstantiateObject returned null for trap " + index + ".";
            return false;
        }
        ProjectileTrapController controller = placed.GetComponentInChildren<ProjectileTrapController>(true);
        if (controller == null)
        {
            UnityEngine.Object.Destroy(placed);
            problem = "The placed object carries no ProjectileTrapController, so the prefab that was"
                + " loaded is not the trap this ticket names.";
            return false;
        }
        node = new ProjectileTrapNode();
        node.index = index;
        node.baseCell = loc.ToVector2();
        node.root = placed;
        node.controller = controller;
        projectileTrapOwnedObjects.Add(placed);
        projectileTrapNodes.Add(node);
        return true;
    }

    // ---------------------------------------------------------------- per-frame sampler

    private void ObserveProjectileTrapFrame()
    {
        // Active from staging onwards, not only while the measured window is open: the client recovery
        // restore that reset the staged health in r2b runs before the window starts.
        if (projectileTrapHealthStaged) ProjectileTrapKeepPlayerAlive();
        if (!projectileTrapRunning) return;
        if (projectileCasePhase == 2 && projectileTrapWindowOpen)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            projectileTrapWindowFrames++;
            projectileTrapWindowPeakBullets = Math.Max(projectileTrapWindowPeakBullets, alive);
            if (alive > 0) projectileTrapWindowBulletFrames++;
        }
        if (roomCameraEnabled)
        {
            projectileTrapSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) projectileTrapCameraFixtureFrames++;
            else projectileTrapCameraNativeFrames++;
        }
        Camera camera = ProjectileTrapCamera();
        float size = camera == null ? 0f : camera.orthographicSize;
        float aspect = camera == null ? 0f : camera.aspect;
        Vector3 position = camera == null ? Vector3.zero : camera.transform.position;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            // 采样时机（metis-73 裁定 task-127）：Speed/Direction 只有在原生 Start（decompiled/
            // Projectile.cs:823-824）之后才是活值。每帧都给还没 finalize 的 volley 一次采样机会；
            // 不受 projectileTrapMotion 开关限制，Performance 轴同样生效。
            if (!volley.finalized) ProjectileTrapFinalizeMotion(volley, "firstFrame");
            if (volley.projectile == null || volley.endFrame >= 0) continue;
            // 逐 tick 采样（momus-73 裁定 2026-10-20）：Motion 要求每发弹的完整逐帧位置序列，而不是
            // 只在生成/触发返回时采一次。600/发上限不变。
            ProjectileTrapSampleVolley(volley, volley.samples.Count);
            // Diagnostic only (never a pass criterion): closest approach between the bullet's own
            // hitbox centre and the staged player's hitbox centre.
            if (projectileTrapLanePlayer != null && projectileTrapLanePlayer.specRigidbody != null
                && volley.projectile.specRigidbody != null)
            {
                float laneDistance = Vector2.Distance(volley.projectile.specRigidbody.UnitCenter,
                    projectileTrapLanePlayer.specRigidbody.UnitCenter);
                if (laneDistance < volley.minPlayerDistance) volley.minPlayerDistance = laneDistance;
            }
            volley.screenSamples++;
            if (!volley.cameraSampled)
            {
                volley.cameraSampled = true;
                volley.cameraAvailable = camera != null;
                volley.cameraOrthographicSize = size;
                volley.cameraAspect = aspect;
                volley.cameraPosition = position;
            }
            if (ProjectileTrapOnScreen(camera, volley.projectile.transform.position))
            {
                volley.onScreenSamples++;
                if (volley.firstOnScreenFrame < 0) volley.firstOnScreenFrame = Time.frameCount;
                volley.lastOnScreenFrame = Time.frameCount;
            }
        }
        if (projectileTrapRunning && projectileTrapAligned) ProjectileTrapHoldLane();
        if (role == "B") ObserveProjectileTrapReplicas(camera);
    }

    // Fixture staging: WarpToPoint sets the feet position, so the player's hitbox centre sits above
    // it. Align the hitbox centre to the real bullet line (calibrated from a live warm-up bullet
    // when one exists) and publish the measured offset and residual. Only positions change; damage,
    // collision, permissions and invulnerability frames are untouched.
    private void ProjectileTrapAlignPlayer(PlayerController player, ProjectileTrapVolley lineVolley)
    {
        if (player == null || player.specRigidbody == null) return;
        projectileTrapLanePlayer = player;
        Vector2 linePoint;
        if (lineVolley != null && lineVolley.projectile != null)
        {
            linePoint = lineVolley.projectile.specRigidbody == null
                ? (Vector2)lineVolley.projectile.transform.position
                : lineVolley.projectile.specRigidbody.UnitCenter;
            projectileTrapLaneDesiredCenter = new Vector2(linePoint.x + 6f, linePoint.y);
        }
        else
        {
            ProjectileTrapNode first = projectileTrapNodes[0];
            projectileTrapLaneDesiredCenter = new Vector2(first.shootPointWorld.x + 6f, first.shootPointWorld.y);
        }
        player.WarpToPoint(projectileTrapLaneDesiredCenter, false, false);
        Vector2 offset = player.specRigidbody.UnitCenter - projectileTrapLaneDesiredCenter;
        projectileTrapLaneOffsetX = offset.x;
        projectileTrapLaneOffsetY = offset.y;
        projectileTrapLaneAnchor = projectileTrapLaneDesiredCenter - offset;
        player.WarpToPoint(projectileTrapLaneAnchor, false, false);
        projectileTrapLaneResidual = Vector2.Distance(player.specRigidbody.UnitCenter, projectileTrapLaneDesiredCenter);
        if (projectileTrapLaneResidual > projectileTrapWorstLaneResidual)
            projectileTrapWorstLaneResidual = projectileTrapLaneResidual;
        Log("PROJECTILETRAP lane role=" + role
            + " desired=" + projectileTrapLaneDesiredCenter.x.ToString("F3", CultureInfo.InvariantCulture)
            + "," + projectileTrapLaneDesiredCenter.y.ToString("F3", CultureInfo.InvariantCulture)
            + " hitboxOffset=" + offset.x.ToString("F3", CultureInfo.InvariantCulture)
            + "," + offset.y.ToString("F3", CultureInfo.InvariantCulture)
            + " anchor=" + projectileTrapLaneAnchor.x.ToString("F3", CultureInfo.InvariantCulture)
            + "," + projectileTrapLaneAnchor.y.ToString("F3", CultureInfo.InvariantCulture)
            + " residual=" + projectileTrapLaneResidual.ToString("F3", CultureInfo.InvariantCulture)
            + " warmupVolleys=" + projectileTrapWarmupVolleys);
    }

    private void ProjectileTrapHoldLane()
    {
        if (projectileTrapLanePlayer == null || projectileTrapLanePlayer.specRigidbody == null) return;
        Vector2 centre = projectileTrapLanePlayer.specRigidbody.UnitCenter;
        // Only compensate real drift (damage knockback, physics or a peer's correction); a small
        // float-level difference is left alone so the player is not warped every single frame.
        if (Mathf.Abs(centre.y - projectileTrapLaneDesiredCenter.y) <= 0.15f
            && Mathf.Abs(centre.x - projectileTrapLaneDesiredCenter.x) <= 0.75f) return;
        projectileTrapLanePlayer.WarpToPoint(projectileTrapLaneAnchor, false, false);
        projectileTrapLaneResidual = Vector2.Distance(projectileTrapLanePlayer.specRigidbody.UnitCenter,
            projectileTrapLaneDesiredCenter);
        if (projectileTrapLaneResidual > projectileTrapWorstLaneResidual)
            projectileTrapWorstLaneResidual = projectileTrapLaneResidual;
        if (projectileTrapLaneResidual > 0.25f) projectileTrapLaneMisses++;
    }

    // Keep the observation device alive without touching the damage path. The pattern mirrors
    // tests/CircleBurstChallengeInstance.cs:674-681: re-top only this fixture's own staged maximum and
    // current health, count every re-top and publish it. A re-top can only happen after a stat
    // recalculation or accumulated damage; the per-hit delta the evidence scores is unaffected.
    private void ProjectileTrapKeepPlayerAlive()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null) return;
        HealthHaver health = player.healthHaver;
        if (!health.IsAlive)
        {
            projectileTrapHealthPlayerAlive = false;
            return;
        }
        bool retopped = false;
        if (health.GetMaxHealth() < ProjectileTrapPlayerHealthStaged - 0.001f)
        {
            health.SetHealthMaximum(ProjectileTrapPlayerHealthStaged);
            retopped = true;
        }
        if (health.GetCurrentHealth() < ProjectileTrapPlayerHealthFloor)
        {
            health.ForceSetCurrentHealth(ProjectileTrapPlayerHealthStaged);
            retopped = true;
        }
        if (retopped) projectileTrapPlayerHealthRetops++;
        float maximum = health.GetMaxHealth(), current = health.GetCurrentHealth();
        if (maximum > projectileTrapHealthMaxObserved) projectileTrapHealthMaxObserved = maximum;
        if (current < projectileTrapHealthMinObserved) projectileTrapHealthMinObserved = current;
    }

    private int ProjectileTrapTriggerCallsTotal()
    {
        int total = 0;
        for (int i = 0; i < projectileTrapNodes.Count; i++) total += projectileTrapNodes[i].triggerCalls;
        return total;
    }

    private int ProjectileTrapJudgedVolleyCount()
    {
        int count = 0;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
            if (!projectileTrapVolleys[i].warmup) count++;
        return count;
    }

    private int ProjectileTrapAliveJudgedCount()
    {
        int count = 0;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
            if (!projectileTrapVolleys[i].warmup && projectileTrapVolleys[i].endFrame < 0) count++;
        return count;
    }

    private int ProjectileTrapTerminatedJudgedCount()
    {
        int count = 0;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
            if (!projectileTrapVolleys[i].warmup && projectileTrapVolleys[i].endFrame >= 0) count++;
        return count;
    }

    private int ProjectileTrapTerminatedAfterWindowCount()
    {
        int count = 0;
        if (projectileTrapWindowEndFrame < 0) return 0;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            if (!volley.warmup && volley.endFrame > projectileTrapWindowEndFrame) count++;
        }
        return count;
    }

    private void ObserveProjectileTrapReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                for (int i = 0; i < projectileTrapReplicaRows.Count; i++)
                    if ((uint)projectileTrapReplicaRows[i]["id"] == id) { row = projectileTrapReplicaRows[i]; break; }
                if (row == null)
                {
                    // CAP D: a truncated replica table can never be read as a sync gap; the drop is
                    // counted and named through the unobserved machinery during validation.
                    if (projectileTrapReplicaRows.Count >= ProjectileTrapRemoteMaximumIds)
                    {
                        projectileTrapReplicaIdsDropped++;
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null,
                        "collection", null, "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    projectileTrapReplicaRows.Add(row);
                    projectileTrapReplicaReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    projectileTrapReplicaMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    projectileTrapReplicaMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) projectileTrapReplicaRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                projectileTrapReplicaSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                // CAP E: the position series is bounded; the drop is counted and named.
                if (positions.Count < ProjectileTrapRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount, "x", world.x, "y", world.y,
                        "onScreen", ProjectileTrapOnScreen(camera, world)));
                else projectileTrapReplicaSamplesDropped++;
                if (ProjectileTrapOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    projectileTrapReplicaOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("PROJECTILETRAP replica observation error=" + error); }
    }

    private Camera ProjectileTrapCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool ProjectileTrapOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    // 原生活值采样（metis-73 裁定 task-127）：Projectile.Speed 返回 m_currentSpeed、Direction 返回
    // m_currentDirection，两者只在原生 Start（decompiled/Projectile.cs:823-824）之后有效，所以
    // spawn postfix 不读它们；这里用活值回填并记录采样来源（wrapper 不消费该字段）。
    private void ProjectileTrapFinalizeMotion(ProjectileTrapVolley volley, string source)
    {
        if (volley == null || volley.finalized || volley.projectile == null) return;
        // dieInAir 是终止前的最后兜底（此时 Start 必已执行）；其余来源要等 Speed 真正就绪。
        if (!String.Equals(source, "dieInAir", StringComparison.Ordinal) && volley.projectile.Speed <= 0f) return;
        volley.speed = volley.projectile.Speed;
        volley.direction = volley.projectile.Direction;
        volley.directionDegrees = BraveMathCollege.Atan2Degrees(volley.projectile.Direction);
        volley.finalized = true;
        volley.finalizeSource = source;
        volley.finalizeFrame = Time.frameCount;
        Log("PROJECTILETRAP finalize ord=" + volley.ordinal + " source=" + source
            + " frame=" + volley.finalizeFrame + " speed=" + volley.speed
            + " dir=" + volley.directionDegrees + " damage=" + volley.damage
            + " range=" + volley.range + " force=" + volley.force
            + " damping=" + volley.damping + " override=" + volley.overrideMatched);
    }

    // CAP C: the per-volley tick series. The bound and its arithmetic are published with the drops.
    private void ProjectileTrapSampleVolley(ProjectileTrapVolley volley, int tick)
    {
        if (!projectileTrapMotion || volley == null || volley.projectile == null) return;
        if (!volley.sampled) { volley.sampled = true; volley.sampledTicks = -1; }
        if (tick <= volley.sampledTicks) return;
        if (volley.samples.Count >= ProjectileTrapMaximumSamples)
        {
            projectileTrapSamplesDropped++;
            return;
        }
        Vector3 world = volley.projectile.transform.position;
        volley.samples.Add(ChancebulonObject("frame", Time.frameCount, "tick", tick,
            "x", world.x, "y", world.y, "direction", volley.projectile.Direction,
            "speed", volley.projectile.Speed, "distance", volley.projectile.GetElapsedDistance()));
        volley.sampledTicks = tick;
    }

    // ---------------------------------------------------------------- in-fire capture

    private bool ProjectileTrapCaptureDue()
    {
        if (!projectileTrapRunning || projectileTrapInFireCaptures.Count >= ProjectileTrapInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < projectileTrapNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureProjectileTrapInFire(string tag)
    {
        if (!projectileTrapRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = ProjectileTrapAliveIds();
        string name = "projectiletrap-fire-" + role + "-" + tag + "-"
            + (projectileTrapInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        projectileTrapNextCaptureAt = Time.realtimeSinceStartup + ProjectileTrapInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { projectileTrapCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        projectileTrapInFireCaptures.Add(row);
        projectileTrapCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("PROJECTILETRAP capture error=" + error); projectileTrapCaptureFailed++; yield break; }
        Log("PROJECTILETRAP-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
        float until = Time.realtimeSinceStartup + 10f;
        long last = -1;
        while (Time.realtimeSinceStartup < until)
        {
            long bytes = -1;
            try { if (File.Exists(path)) bytes = new FileInfo(path).Length; }
            catch (Exception) { }
            if (bytes > 0 && bytes == last) break;
            last = bytes;
            yield return null;
        }
        long landed = -1;
        try { if (File.Exists(path)) landed = new FileInfo(path).Length; }
        catch (Exception) { }
        row["bytes"] = landed;
        row["landed"] = landed > 0;
        if (landed > 0)
        {
            try { row["sha256"] = ProjectileTrapFileHash(path); }
            catch (Exception) { }
        }
        else projectileTrapCaptureFailed++;
        Log("PROJECTILETRAP-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string ProjectileTrapFileHash(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            System.Text.StringBuilder text = new System.Text.StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    private List<uint> ProjectileTrapAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            for (int i = 0; i < projectileTrapVolleys.Count; i++)
                if (!projectileTrapVolleys[i].warmup && projectileTrapVolleys[i].worldId != 0
                    && projectileTrapVolleys[i].endFrame < 0
                    && !ids.Contains(projectileTrapVolleys[i].worldId)) ids.Add(projectileTrapVolleys[i].worldId);
            return ids;
        }
        for (int i = 0; i < projectileTrapReplicaRows.Count; i++) ids.Add((uint)projectileTrapReplicaRows[i]["id"]);
        return ids;
    }

    private void RefreshProjectileTrapIds()
    {
        // The authority's id comes from the product's own map, so an unregistered bullet publishes
        // worldId 0 rather than a fabricated id. That is what makes the peersSync gap measurable.
        IDictionary ids = Field<IDictionary>("hostProjectileIds");
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            if (volley.worldId != 0 || volley.projectile == null) continue;
            object key = volley.projectile;
            if (ids != null && ids.Contains(key))
            {
                object value = ids[key];
                if (value != null) volley.worldId = Convert.ToUInt32(value, CultureInfo.InvariantCulture);
            }
            if (volley.worldId != 0 && !projectileTrapHostIds.Contains(volley.worldId))
                projectileTrapHostIds.Add(volley.worldId);
        }
    }

    // ---------------------------------------------------------------- the driven run

    private IEnumerator ProjectileTrapChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the projectile trap entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = ProjectileTrapIssue;
            bool countPresent, observationPresent;
            string countText = ProjectileTrapArgOr("-etgm-projectile-count",
                ProjectileTrapDefaultTraps.ToString(CultureInfo.InvariantCulture), out countPresent);
            string observationText = ProjectileTrapArgOr("-etgm-projectile-observation", "Motion", out observationPresent);
            projectileTrapCountArgPresent = countPresent;
            projectileTrapObservationArgPresent = observationPresent;
            int requested = Int32.Parse(countText, CultureInfo.InvariantCulture);
            // The argument is only on the argv for an id the runner enumerates. When it is absent the
            // driver falls back per mode and publishes BOTH the absence and the fallback, so a missing
            // registration can never be read as a one-trap request from the caller.
            if (!countPresent && !projectileTrapMotion) requested = ProjectileTrapPerformanceTraps;
            requested = Math.Max(1, requested);
            projectileTrapMotion = !String.Equals(observationText, "Performance", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = Int32.Parse(ProjectileTrapArgOr("-etgm-projectile-fps", "60", out observationPresent),
                CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            int seconds = Int32.Parse(ProjectileTrapArgOr("-etgm-projectile-seconds", "15", out observationPresent),
                CultureInfo.InvariantCulture);
            RoomHandler room = player.CurrentRoom;
            if (room != null && room.area != null)
            {
                // World-unit arena bounds: 1 cell = 1 world unit (RoomHandler.area is a CellArea;
                // its UnitLeft/UnitRight/UnitBottom/UnitTop are the same world frame the bullets use).
                projectileTrapRoomLeft = room.area.UnitLeft;
                projectileTrapRoomRight = room.area.UnitRight;
                projectileTrapRoomBottom = room.area.UnitBottom;
                projectileTrapRoomTop = room.area.UnitTop;
                projectileTrapRoomCaptured = true;
            }
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "projectile trap fixture arena is not established");
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            player.healthHaver.SetHealthMaximum(ProjectileTrapPlayerHealthStaged);
            player.healthHaver.ForceSetCurrentHealth(ProjectileTrapPlayerHealthStaged);
            projectileTrapHealthStaged = true;
            projectileTrapHealthMaxObserved = player.healthHaver.GetMaxHealth();
            projectileTrapHealthMinObserved = player.healthHaver.GetCurrentHealth();
            adjusted = true;
            // CAP A: the request is clamped to the arena's own capacity and a clamp is named.
            if (requested > ProjectileTrapMaximumTraps)
            {
                projectileTrapTrapsDropped = requested - ProjectileTrapMaximumTraps;
                requested = ProjectileTrapMaximumTraps;
            }
            projectileTrapRequestedTraps = requested;
            GameObject prefab;
            if (!DiscoverProjectileTrapPrefab(out prefab, out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                WriteProjectileTrapEvidence();
                yield break;
            }
            int wanted = projectileTrapMotion ? 1 : Math.Max(1, requested);
            for (int i = 0; i < wanted; i++)
            {
                ProjectileTrapNode placed;
                if (!PlaceProjectileTrap(prefab, room, i, out placed, out problem))
                {
                    if (i == 0)
                    {
                        InstanceFatal(false, "FAIL_HARNESS", problem);
                        WriteProjectileTrapEvidence();
                        yield break;
                    }
                    // A non-first placement failure is a layout limit, not a harness fault: the count
                    // actually placed is published and the shortfall is named through uncovered.
                    Log("PROJECTILETRAP placement stopped at " + i + ": " + problem);
                    break;
                }
                placed.bundle = projectileTrapScanLines.Count > 0 ? projectileTrapScanLines[0] : null;
                ProjectileTrapReadPrefabValues(placed);
                Log("PROJECTILETRAP trap=" + placed.index + " triggerMethod=" + placed.triggerMethod
                    + " delays=" + placed.triggerTimerDelay + "/" + placed.triggerTimerDelay1
                    + " offset=" + placed.triggerTimerOffset + " reset=" + placed.resetDelay
                    + " active=" + placed.activeTime + " triggerDelay=" + placed.triggerDelay
                    + " damage=" + placed.damage + " damageMethod=" + placed.damageMethod
                    + " dir=" + placed.shootDirection + " shootStyle=" + placed.shootStyle
                    + " moduleProjectiles=" + placed.moduleProjectileCount
                    + " modulePrefab=" + placed.moduleProjectilePrefab
                    + " moduleDamage=" + placed.moduleProjectileDamage + " moduleSpeed=" + placed.moduleProjectileSpeed
                    + " override=" + placed.hasOverride + " overrideDamage=" + placed.overrideDamage
                    + " overrideSpeed=" + placed.overrideSpeed + " vfx=" + placed.hasShootVfx
                    + " vfxEffect=" + placed.shootVfxEffectObject + " shootPoint=" + placed.shootPointLocal
                    + " rigidbody=" + placed.hasSpecRigidbody
                    + " components=" + placed.components + " parentComponents=" + placed.parentComponents);
            }
            projectileTrapPlacedTraps = projectileTrapNodes.Count;
            if (projectileTrapPlacedTraps == 0)
            {
                InstanceFatal(false, "FAIL_HARNESS", "no real ProjectileTrapController could be placed in the arena");
                WriteProjectileTrapEvidence();
                yield break;
            }
            // Staging. Only positions change: both peers stand their own player on the first trap's
            // own fire lane and place the player's hitbox centre on the real bullet line (measured
            // after WarpToPoint; the feet position sits below the hitbox). The trap, its prefab
            // values, its bullet, its damage, its collision and its permissions are untouched.
            ProjectileTrapNode laneTrap = projectileTrapNodes[0];
            ProjectileTrapAlignPlayer(player, null);
            projectileTrapLayout = "column spacing 7 cells, row spacing 2 cells, first cell 6,6,"
                + " both peers station their own player on trap 0's own fire lane (shootPoint +6 units"
                + " east), hitbox UnitCenter aligned to the real bullet line by the measured collider"
                + " offset; warm-up bullets are not judged"
                + " (arena " + ProjectileInstanceArenaPlan.RoomWidth + "x" + ProjectileInstanceArenaPlan.RoomHeight + ")";
            yield return Barrier("projectiletrap-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("projectiletrap-idle");
            BeginProjectileCasePhase(2);
            projectileTrapRunning = true;
            projectileTrapStarted = Time.realtimeSinceStartup;
            projectileTrapGroup = "objectExists";
            yield return Barrier("projectiletrap-observers-ready");
            // Warm-up: the trap's own timer fires its own bullets while the hooks record them, but a
            // warm-up bullet exists only to measure the real bullet's hitbox centre and calibrate the
            // player onto that line; it is published separately and never judged.
            projectileTrapWarmup = true;
            float warmupUntil = Time.realtimeSinceStartup + 6f;
            ProjectileTrapVolley warmupLine = null;
            while (Time.realtimeSinceStartup < warmupUntil && warmupLine == null)
            {
                RefreshProjectileTrapIds();
                for (int i = 0; i < projectileTrapVolleys.Count; i++)
                {
                    ProjectileTrapVolley candidate = projectileTrapVolleys[i];
                    if (!candidate.warmup || !candidate.finalized || candidate.projectile == null) continue;
                    warmupLine = candidate;
                    break;
                }
                if (warmupLine != null) break;
                yield return null;
            }
            ProjectileTrapAlignPlayer(player, warmupLine);
            projectileTrapWarmup = false;
            projectileTrapAligned = true;
            // The native cadence window. The traps are never touched here: their own Timer drives them.
            projectileTrapTriggerSource = "native-cadence";
            float windowStart = Time.realtimeSinceStartup;
            projectileTrapStarted = windowStart;
            projectileTrapWindowStartSeconds = windowStart - projectileCaseStarted;
            projectileTrapWindowOpen = true;
            float until = windowStart + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                RefreshProjectileTrapIds();
                if (ProjectileTrapCaptureDue())
                {
                    yield return StartCoroutine(CaptureProjectileTrapInFire("cadence"));
                    continue;
                }
                yield return null;
            }
            projectileTrapWindowOpen = false;
            projectileTrapWindowSeconds = Time.realtimeSinceStartup - windowStart;
            // The measured window is the cadence window itself; sampleSeconds is never stretched by
            // the client-request window or by this drain.
            projectileTrapObservedSeconds = projectileTrapWindowSeconds;
            projectileTrapWindowEndFrame = Time.frameCount;
            projectileTrapAliveAtWindowClose = ProjectileTrapAliveJudgedCount();
            RefreshProjectileTrapIds();
            // Drain: keep observing after the measured window until every judged bullet reached its
            // own native termination (8s bound; a longer tail is published, never folded into the
            // window or the frame percentiles).
            float drainStart = Time.realtimeSinceStartup;
            float drainUntil = drainStart + ProjectileTrapDrainSeconds;
            while (Time.realtimeSinceStartup < drainUntil && ProjectileTrapAliveJudgedCount() > 0)
            {
                RefreshProjectileTrapIds();
                yield return null;
            }
            projectileTrapDrainSeconds = Time.realtimeSinceStartup - drainStart;
            RefreshProjectileTrapIds();
            projectileTrapTerminatedAfterWindow = ProjectileTrapTerminatedAfterWindowCount();
            // The client-request scenario: the native public entry the product patches, called the way
            // the game's own callers call it. Both peers keep the window open across the round trip.
            if (role == "B")
            {
                ProjectileTrapController trap = projectileTrapNodes[0].controller;
                projectileTrapTriggerSource = "client-request";
                Log("PROJECTILETRAP client request trap=0 id=" + ProjectileTrapEnvironmentId(trap));
                trap.Trigger();
                projectileTrapRequestSent++;
            }
            yield return Barrier("projectiletrap-request");
            projectileTrapHealthAliveAtRequest = player != null && player.healthHaver != null
                && player.healthHaver.IsAlive;
            float requestWindow = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < requestWindow)
            {
                RefreshProjectileTrapIds();
                if (ProjectileTrapCaptureDue())
                {
                    yield return StartCoroutine(CaptureProjectileTrapInFire("request"));
                    continue;
                }
                yield return null;
            }
            // Closed-set drain (momus-73 2026-10-20): the native cadence fires the trap's own bullets only
            // from BasicTrapController.Update (decompiled/BasicTrapController.cs:190-201), so disabling the
            // live controller component before the drain stops new judged volleys without touching any
            // spawned bullet. The action and its basis are published, and the judged-volley / Trigger-call
            // counts before and after prove the drain set was really closed.
            projectileTrapRequestDrainJudgedBefore = ProjectileTrapJudgedVolleyCount();
            projectileTrapRequestDrainCallsBefore = ProjectileTrapTriggerCallsTotal();
            for (int i = 0; i < projectileTrapNodes.Count; i++)
                if (projectileTrapNodes[i].controller != null) projectileTrapNodes[i].controller.enabled = false;
            projectileTrapRequestDrainQuiesced = true;
            float quiesceStart = Time.realtimeSinceStartup;
            Log("PROJECTILETRAP request-drain quiesce: disabled " + projectileTrapNodes.Count
                + " live BasicTrapController component(s); basis=decompiled/BasicTrapController.cs:190-201"
                + " (native cadence fires from Update only); no bullet deleted or hidden");
            // One settle step so a spawn already triggered in this frame is judged inside the set.
            yield return new WaitForSeconds(0.5f);
            projectileTrapRequestDrainQuiesceSeconds = Time.realtimeSinceStartup - quiesceStart;
            projectileTrapRequestDrainJudgedBefore = ProjectileTrapJudgedVolleyCount();
            float requestDrainStart = Time.realtimeSinceStartup;
            float requestDrainUntil = requestDrainStart + ProjectileTrapDrainSeconds;
            while (Time.realtimeSinceStartup < requestDrainUntil && ProjectileTrapAliveJudgedCount() > 0)
            {
                RefreshProjectileTrapIds();
                yield return null;
            }
            projectileTrapRequestDrainSeconds = Time.realtimeSinceStartup - requestDrainStart;
            RefreshProjectileTrapIds();
            projectileTrapRequestDrainJudgedAfter = ProjectileTrapJudgedVolleyCount();
            projectileTrapRequestDrainCallsAfter = ProjectileTrapTriggerCallsTotal();
            projectileTrapRequestDrainClosed = projectileTrapRequestDrainJudgedAfter == projectileTrapRequestDrainJudgedBefore;
            projectileTrapAliveAfterRequestDrain = ProjectileTrapAliveJudgedCount();
            projectileTrapTerminatedAfterWindow = ProjectileTrapTerminatedAfterWindowCount();
            Log("PROJECTILETRAP request-drain closed=" + projectileTrapRequestDrainClosed
                + " judgedBefore=" + projectileTrapRequestDrainJudgedBefore
                + " judgedAfter=" + projectileTrapRequestDrainJudgedAfter
                + " aliveAfter=" + projectileTrapAliveAfterRequestDrain
                + " drain=" + projectileTrapRequestDrainSeconds);
            // The host's own view of the request: the environment-state entry it wrote for this trap.
            if (role == "A")
            {
                IDictionary states = Field<IDictionary>("environmentStates");
                if (states != null)
                {
                    foreach (DictionaryEntry entry in states)
                    {
                        object state = entry.Value;
                        if (state == null) continue;
                        object kind = Member<object>(state, "kind");
                        if (kind == null || Convert.ToByte(kind, CultureInfo.InvariantCulture) != 6) continue;
                        projectileTrapHostEnvironmentEntries++;
                    }
                }
            }
            projectileTrapWindowCovered = projectileTrapWindowBulletFrames > 0;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ProjectileTrapValidate();
            WriteProjectileTrapEvidence();
            yield return Barrier("projectiletrap-evidence");
            if (projectileTrapHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    projectileTrapHarnessReason ?? "the projectile trap harness produced no usable volley");
            else
                Check(projectileTrapPassed, "original ProjectileTrapController " + role + " observations recorded");
            yield return Barrier("projectiletrap-complete");
        }
        finally
        {
            projectileTrapRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            for (int i = 0; i < projectileTrapVolleys.Count; i++)
                if (projectileTrapVolleys[i].projectile != null) projectileTrapVolleys[i].projectile.DieInAir();
            for (int i = 0; i < projectileTrapOwnedObjects.Count; i++)
                if (projectileTrapOwnedObjects[i] != null) UnityEngine.Object.Destroy(projectileTrapOwnedObjects[i]);
            projectileTrapHealthStaged = false;
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteProjectileTrapEvidence();
        }
    }

    private static int ProjectileTrapEnvironmentId(BasicTrapController trap)
    {
        if (trap == null || !GameManager.HasInstance) return 0;
        RoomHandler room = trap.transform.position.GetAbsoluteRoom();
        IntVector2 origin = room != null ? room.area.basePosition : IntVector2.Zero;
        // Read-only mirror of src/EtgMultiplayerEnvironment.cs:876-897 (kind byte 6, precision 2) used
        // ONLY to print which id the request names; it never sends, applies or replays anything.
        float precision = 2f;
        int x = Mathf.RoundToInt(trap.transform.position.x * precision);
        int y = Mathf.RoundToInt(trap.transform.position.y * precision);
        unchecked
        {
            uint hash = 2166136261u;
            hash = (hash ^ 6u) * 16777619u;
            hash = (hash ^ (uint)origin.x) * 16777619u;
            hash = (hash ^ (uint)origin.y) * 16777619u;
            hash = (hash ^ (uint)x) * 16777619u;
            hash = (hash ^ (uint)y) * 16777619u;
            return (int)(hash & 0x7fffffff);
        }
    }

    // ---------------------------------------------------------------- validation

    private void ProjectileTrapValidate()
    {
        projectileTrapValidated = true;
        projectileTrapGroup = "objectExists";
        ProjectileTrapClassifyUnterminated();
        ProjectileTrapCheck(projectileTrapTrapFieldDefaultsDiffer(),
            "at least one live prefab value provably differs from the C# field default, so the published"
            + " values are prefab values and not defaults");
        ProjectileTrapCheck(projectileTrapPlacedTraps > 0,
            "a real ProjectileTrapController was placed through the game's own InstantiateObject: "
            + projectileTrapPlacedTraps);
        ProjectileTrapCheck(projectileTrapPlacedTraps >= projectileTrapRequestedTraps,
            "every requested real trap was placed: placed=" + projectileTrapPlacedTraps
            + " requested=" + projectileTrapRequestedTraps);
        if (projectileTrapPlacedTraps < projectileTrapRequestedTraps)
            ProjectileTrapUncovered("the requested trap count",
                projectileTrapRequestedTraps + " traps were requested and " + projectileTrapPlacedTraps
                + " were placed; the arena holds at most " + ProjectileTrapMaximumTraps
                + " lanes and a refused placement is reported with its own reason in the log");
        ProjectileTrapCheck(projectileTrapBundleTruncated == 0,
            "the bundle scan was not truncated at its " + ProjectileTrapBundleScanMaximum + "-bundle bound"
            + " (truncated: " + projectileTrapBundleTruncated + ")");
        if (projectileTrapBundleTruncated > 0)
            ProjectileTrapUncovered("the shipped-bundle scan",
                projectileTrapBundleTruncated + " bundle(s) were never read because the scan bound is "
                + ProjectileTrapBundleScanMaximum + ", so a prefab in those bundles could not be found");
        ProjectileTrapCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        ProjectileTrapCheck(projectileTrapDuplicates == 0, "no spawned bullet was recorded twice");
        ProjectileTrapCheck(projectileTrapVolleysDropped == 0,
            "no volley exceeded the " + ProjectileTrapMaximumVolleys + "-volley bound (dropped: "
            + projectileTrapVolleysDropped + ")");
        ProjectileTrapCheck(projectileTrapSamplesDropped == 0,
            "no per-volley series exceeded its " + ProjectileTrapMaximumSamples + "-sample bound (dropped: "
            + projectileTrapSamplesDropped + ")");
        ProjectileTrapCheck(projectileTrapTrapsDropped == 0,
            "no launch requested more real traps than the " + ProjectileTrapMaximumTraps + "-trap bound"
            + " (dropped: " + projectileTrapTrapsDropped + ")");
        // The cap arithmetic is published with the counts so a truncated collection is never read as a
        // complete one, whatever the cause.
        if (projectileTrapVolleysDropped > 0)
            ProjectileTrapUncovered("every volley of every trap",
                projectileTrapVolleysDropped + " volley(s) exceeded the " + ProjectileTrapMaximumVolleys
                + "-volley bound (16 traps x 90s at the prefab's own 1.0s cadence = 1440 worst case), so"
                + " the volley table is truncated and cannot answer the total-load question in full");
        if (projectileTrapSamplesDropped > 0)
            ProjectileTrapUncovered("every per-volley tick series",
                projectileTrapSamplesDropped + " sample(s) were discarded after a series reached its "
                + ProjectileTrapMaximumSamples + "-sample bound (400 ticks is the longest in-arena lane),"
                + " so the published series are truncated");
        if (projectileTrapTrapsDropped > 0)
            ProjectileTrapUncovered("the requested trap count",
                projectileTrapTrapsDropped + " trap(s) were dropped because this arena holds at most "
                + ProjectileTrapMaximumTraps + " fire lanes");
        if (projectileTrapUnbound > 0)
            ProjectileTrapUncovered("every bullet the trap spawned",
                projectileTrapUnbound + " spawned object(s) carried no Projectile component, so they could"
                + " not be recorded");
        if (projectileTrapMotion)
        {
            bool anySampled = false;
            for (int i = 0; i < projectileTrapVolleys.Count; i++)
                if (!projectileTrapVolleys[i].warmup && projectileTrapVolleys[i].sampled) anySampled = true;
            if (!anySampled)
                ProjectileTrapUncovered("the per-tick per-volley series",
                    "Motion mode records one series per volley but no volley existed to sample");
        }
        if (role == "B")
        {
            // The client's own locally spawned trap bullets are the same list it recorded from its own
            // traps' native fires; they are published beside the received replicas and are never folded
            // into them, because a locally fired bullet is not evidence of replication.
            projectileTrapLocalBulletsOnClient = ProjectileTrapJudgedVolleyCount();
            ProjectileTrapCheck(true, "the client's own locally spawned trap bullets are published"
                + " separately from its replicas: " + projectileTrapLocalBulletsOnClient);
        }
        if (ProjectileTrapJudgedVolleyCount() == 0)
        {
            ProjectileTrapHarnessFailure("no bullet was produced by " + projectileTrapPlacedTraps
                + " real trap(s) inside the window on peer " + role + ": seconds="
                + projectileTrapObservedSeconds.ToString("F1", CultureInfo.InvariantCulture)
                + " triggerMethod=" + projectileTrapNodes[0].triggerMethod
                + " delays=" + projectileTrapNodes[0].triggerTimerDelay + "/" + projectileTrapNodes[0].triggerTimerDelay1
                + " triggerTrapCalls=" + projectileTrapNodes[0].triggerTrapCalls
                + " volleyDrops=" + projectileTrapVolleysDropped
                + " replicasReceived=" + projectileTrapReplicaReceived);
            ProjectileTrapPublishGroups();
            return;
        }
        for (int i = 0; i < projectileTrapNodes.Count; i++) ProjectileTrapValidateTrap(projectileTrapNodes[i]);
        ProjectileTrapValidateFixtureFacts();
        ProjectileTrapPublishGroups();
        projectileTrapPassed = ProjectileTrapAllChecks();
    }

    private bool projectileTrapTrapFieldDefaultsDiffer()
    {
        for (int i = 0; i < projectileTrapNodes.Count; i++)
        {
            ProjectileTrapNode node = projectileTrapNodes[i];
            if (node.moduleProjectileDamage != ProjectileTrapSourceDefaultDamage
                || node.moduleProjectileSpeed != ProjectileTrapSourceDefaultSpeed
                || node.moduleProjectileRange != ProjectileTrapSourceDefaultRange
                || node.moduleProjectileForce != ProjectileTrapSourceDefaultForce) return true;
        }
        return false;
    }

    private void ProjectileTrapValidateTrap(ProjectileTrapNode node)
    {
        string tag = " (trap " + node.index + ")";
        // The serialized module template carries sprite=null before Start; the real sprite and bounds
        // are measured on the bullets this trap actually fired, and published beside the template.
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            if (volley.warmup || !ReferenceEquals(volley.trap, node)) continue;
            if (String.IsNullOrEmpty(volley.sprite)) continue;
            if (String.IsNullOrEmpty(node.liveProjectileSprite))
            {
                node.liveProjectileSprite = volley.sprite;
                node.liveProjectileSpriteCollection = volley.spriteCollection;
                node.liveProjectileSpriteId = volley.spriteId;
            }
            node.liveProjectileWidth = volley.width;
            node.liveProjectileHeight = volley.height;
            node.liveProjectileRendererEnabled = node.liveProjectileRendererEnabled || volley.rendererEnabled;
            node.liveProjectileSamples++;
        }
        ProjectileTrapCheck(node.hasShootPoint, "the live trap's own shootPoint is bound, so the muzzle can exist" + tag);
        ProjectileTrapCheck(node.hasShootVfx,
            "the live trap's own shootVfx is bound (" + node.shootVfxType + ", effects=" + node.shootVfxEffectCount
            + ", object=" + (node.shootVfxEffectObject ?? "none") + ")" + tag);
        if (!node.hasShootVfx)
            ProjectileTrapUncovered("the prefab's shootVfx" + tag,
                "the live trap's shootVfx is null, so decompiled/ProjectileTrapController.cs:43 would throw"
                + " a null reference on the first trigger and no muzzle argument can be measured");
        ProjectileTrapCheck(node.moduleProjectileCount == 1,
            "the live module carries exactly one projectile, so one trigger result is one bullet (count="
            + node.moduleProjectileCount + ")" + tag);
        ProjectileTrapCheck(node.shootStyle != 2,
            "the live module's shootStyle is not Beam(" + node.shootStyle + "), the one value the original"
            + " rejects (decompiled/ProjectileTrapController.cs:36-40)" + tag);
        // The prefab value that cannot be distinguished from a default is published as such instead of
        // being presented as a measured prefab fact.
        ProjectileTrapUncovered("the prefab's own shootStyle and sequenceStyle as authored values" + tag,
            "shootStyle=" + node.shootStyle + " and sequenceStyle=" + node.sequenceStyle
            + " are also the C# default values of those enum fields, so the serialized value cannot be"
            + " distinguished from an unset default; what is measured is only that shootStyle is not Beam");
        ProjectileTrapCheck(node.hasOverride,
            "the live trap's overrideProjectileData is bound (" + node.overrideDamage + "/" + node.overrideSpeed
            + "/" + node.overrideRange + "/" + node.overrideForce + "/" + node.overrideDamping + ")" + tag);
        ProjectileTrapCheck(node.moduleProjectilePrefab != null
            && (node.moduleProjectileSprite != null || node.liveProjectileSprite != null),
            "the module's projectile has a real prefab and a real sprite (prefab=" + node.moduleProjectilePrefab
            + ", template=" + (node.moduleProjectileSprite ?? "null")
            + ", live=" + (node.liveProjectileSprite ?? "null") + ")" + tag);
        ProjectileTrapCheck(node.liveProjectileSamples > 0 && node.liveProjectileRendererEnabled
            && node.liveProjectileWidth > 0f && node.liveProjectileHeight > 0f,
            "a fired bullet exposed its real sprite, collection, enabled renderer and real bounds (live="
            + (node.liveProjectileSprite ?? "null") + " / " + (node.liveProjectileSpriteCollection ?? "null")
            + " id=" + node.liveProjectileSpriteId + " " + node.liveProjectileWidth + "x" + node.liveProjectileHeight
            + " renderer=" + node.liveProjectileRendererEnabled + ", samples=" + node.liveProjectileSamples + ")" + tag);
        if (node.moduleProjectileSprite == null && node.liveProjectileSprite != null)
            ProjectileTrapUncovered("the module template projectile's own sprite" + tag,
                "the serialized module template carries sprite=null before Projectile.Start, so the authoring"
                + " sprite value cannot be read from it; the sprite/collection/spriteId/bounds are measured on"
                + " the fired bullets instead (live=" + node.liveProjectileSprite + ")");
        ProjectileTrapCheck(node.moduleProjectileCollidesWithPlayer,
            "the module's projectile really collides with players, so a damage collision is possible" + tag);
        ProjectileTrapCheck(!node.moduleProjectileCollidesWithEnemies,
            "the module's projectile does not collide with enemies, which is the measured reason this"
            + " trap's bullet can only ever damage a player" + tag);
        // CAP A reachability: the trap must have fired at least one volley inside the window.
        int volleys = 0;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
            if (!projectileTrapVolleys[i].warmup && ReferenceEquals(projectileTrapVolleys[i].trap, node)) volleys++;
        ProjectileTrapCheck(volleys > 0,
            "the trap's own native cadence produced at least one bullet inside the window" + tag);
        if (volleys == 0)
            ProjectileTrapUncovered("the trap's own trigger result" + tag,
                "triggerTrapCalls=" + node.triggerTrapCalls + " and no bullet was recorded for this trap; a"
                + " trap outside GameManager.PlayerIsNearRoom never ticks (decompiled/BasicTrapController.cs:192)");
    }

    private void ProjectileTrapValidateFixtureFacts()
    {
        int judged = 0, baseProjectile = 0, seriesOk = 0;
        float closest = Single.MaxValue;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            if (volley.warmup) continue;
            judged++;
            if (String.Equals(volley.projectileRuntimeType, typeof(Projectile).FullName, StringComparison.Ordinal))
                baseProjectile++;
            if (ProjectileTrapSeriesMonotonic(volley)) seriesOk++;
            if (volley.minPlayerDistance < closest) closest = volley.minPlayerDistance;
        }
        // The prefab bullet is the base Projectile component (published runtime type), so no subclass
        // override can bypass the HandleDestruction observer the termination evidence rests on.
        ProjectileTrapCheck(judged == 0 || baseProjectile == judged,
            "every judged bullet is the base Projectile component, so no subclass can route around the"
            + " observed HandleDestruction: " + baseProjectile + " of " + judged);
        // The fixture staging is itself evidenced: the player's hitbox centre must really be held on
        // the bullet line, otherwise the damage gap would be read as a product result.
        ProjectileTrapCheck(projectileTrapAligned && projectileTrapWorstLaneResidual <= 0.25f,
            "the player's hitbox centre was held on the real bullet line (worst residual="
            + projectileTrapWorstLaneResidual.ToString("F3", CultureInfo.InvariantCulture)
            + "u, holds=" + projectileTrapLaneMisses + ")");
        // The observation device's own survival is fixture evidence (momus-73 2026-10-20): the staged
        // maximum health must really have been in effect and both peers must still be alive at the
        // request and at validation, otherwise a missing replica would be read as a product result.
        PlayerController healthPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        projectileTrapHealthAliveAtValidation = healthPlayer != null && healthPlayer.healthHaver != null
            && healthPlayer.healthHaver.IsAlive;
        ProjectileTrapCheck(projectileTrapHealthPlayerAlive && projectileTrapHealthAliveAtValidation
            && projectileTrapHealthAliveAtRequest
            && projectileTrapHealthMaxObserved >= ProjectileTrapPlayerHealthStaged - 0.001f,
            "the staged observer player stayed alive with the staged maximum health through the window,"
            + " the request and validation (retops=" + projectileTrapPlayerHealthRetops
            + ", observedMax=" + projectileTrapHealthMaxObserved.ToString("F1", CultureInfo.InvariantCulture)
            + ", observedMin=" + (projectileTrapHealthMinObserved == Single.MaxValue ? -1f : projectileTrapHealthMinObserved).ToString("F1", CultureInfo.InvariantCulture)
            + ")");
        if (projectileTrapMotion)
            ProjectileTrapCheck(judged == 0 || seriesOk == judged,
                "Motion: every judged bullet published its own per-tick position series (>=2 strictly"
                + " increasing ticks): " + seriesOk + " of " + judged);
        if (closest != Single.MaxValue) projectileTrapClosestHitboxDistance = closest;
    }

    private bool ProjectileTrapSeriesMonotonic(ProjectileTrapVolley volley)
    {
        if (volley.samples.Count < 2) return false;
        int previous = Convert.ToInt32(volley.samples[0]["tick"], CultureInfo.InvariantCulture);
        for (int i = 1; i < volley.samples.Count; i++)
        {
            int current = Convert.ToInt32(volley.samples[i]["tick"], CultureInfo.InvariantCulture);
            if (current <= previous) return false;
            previous = current;
        }
        return true;
    }

    // r2d: one validation-time snapshot of every judged volley still alive (endFrame < 0). This single
    // pass feeds the check, the unobserved list and the published table, so their counts cannot disagree.
    // exitRoomAlive needs a real exit from the arena room bounds and is only a boundary/uncovered record;
    // windowEndAlive (still inside the room) stays an observation shortfall and keeps the check red.
    private void ProjectileTrapClassifyUnterminated()
    {
        projectileTrapUnterminatedVolleys.Clear();
        projectileTrapNativeTerminated = 0;
        projectileTrapExitRoomAlive = 0;
        projectileTrapWindowEndAlive = 0;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            if (volley.warmup) continue;
            if (volley.endFrame >= 0) { projectileTrapNativeTerminated++; continue; }
            float lastX = volley.spawnPoint.x, lastY = volley.spawnPoint.y;
            float lastInRoomX = lastX, lastInRoomY = lastY;
            int lastFrame = volley.spawnFrame, exitRoomFrame = -1;
            for (int s = 0; s < volley.samples.Count; s++)
            {
                Dictionary<string, object> sample = volley.samples[s];
                float x = Convert.ToSingle(sample["x"], CultureInfo.InvariantCulture);
                float y = Convert.ToSingle(sample["y"], CultureInfo.InvariantCulture);
                lastX = x; lastY = y;
                lastFrame = Convert.ToInt32(sample["frame"], CultureInfo.InvariantCulture);
                bool inRoom = !projectileTrapRoomCaptured
                    || (x >= projectileTrapRoomLeft && x <= projectileTrapRoomRight
                        && y >= projectileTrapRoomBottom && y <= projectileTrapRoomTop);
                if (inRoom) { lastInRoomX = x; lastInRoomY = y; }
                else if (exitRoomFrame < 0) exitRoomFrame = Convert.ToInt32(sample["frame"], CultureInfo.InvariantCulture);
            }
            bool lastOutside = projectileTrapRoomCaptured
                && (lastX < projectileTrapRoomLeft || lastX > projectileTrapRoomRight
                    || lastY < projectileTrapRoomBottom || lastY > projectileTrapRoomTop);
            bool exitRoom = exitRoomFrame >= 0 && lastOutside;
            volley.exitRoomAlive = exitRoom;
            volley.lastX = lastX; volley.lastY = lastY;
            volley.lastInRoomX = lastInRoomX; volley.lastInRoomY = lastInRoomY;
            volley.lastFrame = lastFrame;
            volley.exitRoomFrame = exitRoom ? exitRoomFrame : -1;
            if (exitRoom) projectileTrapExitRoomAlive++;
            else projectileTrapWindowEndAlive++;
            projectileTrapUnterminatedVolleys.Add(ChancebulonObject(
                "ordinal", volley.ordinal, "worldId", volley.worldId, "phase", volley.triggerSource,
                "class", exitRoom ? "exitRoomAlive" : "windowEndAlive",
                "lastX", lastX, "lastY", lastY,
                "lastInRoomX", lastInRoomX, "lastInRoomY", lastInRoomY,
                "exitFrame", volley.exitRoomFrame, "lastFrame", lastFrame,
                "aliveFrames", lastFrame - volley.spawnFrame + 1, "samples", volley.samples.Count,
                "roomLeft", projectileTrapRoomLeft, "roomRight", projectileTrapRoomRight,
                "roomBottom", projectileTrapRoomBottom, "roomTop", projectileTrapRoomTop,
                "note", exitRoom
                    ? "left the arena room while alive; recorded as a boundary/uncovered case, never as native-termination evidence"
                    : "still inside the arena room at validation; an observation shortfall, not a termination"));
        }
    }

    private string ProjectileTrapUnterminatedSummary()
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        for (int i = 0; i < projectileTrapUnterminatedVolleys.Count; i++)
        {
            Dictionary<string, object> row = projectileTrapUnterminatedVolleys[i];
            if (i > 0) text.Append(", ");
            text.Append("ord").Append(Convert.ToInt32(row["ordinal"], CultureInfo.InvariantCulture));
            text.Append("/id").Append(Convert.ToUInt32(row["worldId"], CultureInfo.InvariantCulture));
            text.Append("(").Append((string)row["class"]).Append(")");
        }
        return text.ToString();
    }

    private void ProjectileTrapPublishGroups()
    {
        for (int i = 0; i < projectileTrapGroupOrder.Count; i++)
            if (!projectileTrapGroups.ContainsKey(projectileTrapGroupOrder[i]))
                projectileTrapGroups.Add(projectileTrapGroupOrder[i], new List<Dictionary<string, object>>());
        ProjectileTrapGroupObject();
        ProjectileTrapGroupPerformance();
        ProjectileTrapGroupSync();
        ProjectileTrapGroupScreen();
    }

    private void ProjectileTrapGroupObject()
    {
        const string group = "objectExists";
        int volleys = 0;
        int overridden = 0, atShootPoint = 0, muzzleOk = 0, trapOwnerOk = 0, damageOk = 0;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            if (volley.warmup) continue;
            volleys++;
            if (volley.overrideMatched) overridden++;
            if (projectileTrapWorstSpawnResidualX1000 >= 0 && projectileTrapWorstSpawnResidualX1000 <= 250) atShootPoint++;
            if (volley.muzzleFrame >= 0 && volley.muzzleAtShootPoint) muzzleOk++;
            if (volley.trapOwnerBound) trapOwnerOk++;
            // Native/exitRoomAlive/windowEndAlive is classified once at validation in
            // ProjectileTrapClassifyUnterminated; that same snapshot feeds the check below.
            if (volley.damageApplied > 0f) damageOk++;
        }
        ProjectileTrapGroupCheck(group, volleys > 0,
            "real bullets were produced by the real traps: " + volleys);
        ProjectileTrapGroupCheck(group, volleys == 0 || overridden == volleys,
            "every bullet carries the prefab's own overrideProjectileData after baseData.SetAll: "
            + overridden + " of " + volleys);
        ProjectileTrapGroupCheck(group, volleys == 0 || muzzleOk == volleys,
            "every bullet got exactly one muzzle effect at the trap's own shootPoint: " + muzzleOk + " of " + volleys);
        ProjectileTrapGroupCheck(group, volleys == 0 || trapOwnerOk == volleys,
            "every bullet carries the original's own TrapOwner: " + trapOwnerOk + " of " + volleys);
        // r2d termination criterion (lead ruling): each judged bullet either reached a native termination
        // or is published as a documented boundary case. exitRoomAlive only counts for a bullet that really
        // left the arena room bounds (and is recorded as uncovered, never as native-termination evidence);
        // a bullet still inside the room at validation (windowEndAlive) is an observation shortfall and
        // keeps this check red. The counts come from the same validation-time snapshot as the table below.
        ProjectileTrapGroupCheck(group, volleys == 0 || projectileTrapWindowEndAlive == 0,
            "every judged bullet either reached a native termination or left the arena room while alive:"
            + " native=" + projectileTrapNativeTerminated + " of " + volleys
            + ", exitRoomAlive=" + projectileTrapExitRoomAlive
            + ", windowEndAlive=" + projectileTrapWindowEndAlive
            + (projectileTrapUnterminatedVolleys.Count > 0
                ? " (unterminated: " + ProjectileTrapUnterminatedSummary() + ")" : ""));
        ProjectileTrapGroupCheck(group, projectileTrapRequestDrainClosed,
            "the request termination drain ran on a closed set: judged=" + projectileTrapRequestDrainJudgedBefore
            + "->" + projectileTrapRequestDrainJudgedAfter + ", Trigger calls=" + projectileTrapRequestDrainCallsBefore
            + "->" + projectileTrapRequestDrainCallsAfter + ", quiesce="
            + (projectileTrapRequestDrainQuiesced ? "disabled the live BasicTrapController components" : "none")
            + " (basis decompiled/BasicTrapController.cs:190-201)");
        if (projectileTrapExitRoomAlive > 0)
            // Disclosure only: a real exit-room is a boundary case the report must show, but it is not a
            // failed observation (unobserved would force the wrapper red), and it is still never counted
            // as native-termination evidence (the counters above keep that split visible).
            ProjectileTrapUncovered("the native termination of every judged bullet (boundary case: left the arena room while alive)",
                projectileTrapExitRoomAlive + " bullet(s) left the arena room while alive; each one is published"
                + " with id/last coordinate/last in-room coordinate/exit frame/alive frames as a boundary case,"
                + " and leaving the room is never counted as native-termination evidence");
        if (projectileTrapWindowEndAlive > 0)
            ProjectileTrapUnobserved(group, "a native termination for every bullet still inside the room",
                projectileTrapWindowEndAlive + " bullet(s) were still alive inside the arena room at validation"
                + " (windowEndAlive), so their own native end was not observed");
        if (volleys > 0 && muzzleOk < volleys)
            ProjectileTrapUnobserved(group, "one muzzle effect per bullet at the trap's own shootPoint",
                (volleys - muzzleOk) + " bullet(s) had no muzzle observation at the trap's own VFXPool and"
                + " shootPoint, so decompiled/ProjectileTrapController.cs:43 was not confirmed for them");
        // The damage collision is only possible on a peer whose own player stands on a lane, so its
        // absence is published with the geometry instead of being hidden inside a pass.
        if (damageOk == 0)
            ProjectileTrapUnobserved(group, "a bullet whose real collision removed health",
                "no bullet removed health from an observed player: the lane, the collidesWithPlayer flag"
                + " (" + (volleys > 0 ? "see per-volley collidesWithPlayer" : "n/a")
                + "), the player's invulnerability frames and the real collision path are all published,"
                + " and a rejected ApplyDamage is counted as rejectedTargets=" + projectileTrapDamageRejected);
    }

    private void ProjectileTrapGroupPerformance()
    {
        const string group = "performance";
        ProjectileTrapGroupCheck(group, projectileTrapWindowBulletFrames > 0,
            "the measured window contained frames with live projectiles: " + projectileTrapWindowBulletFrames
            + " of " + projectileTrapWindowFrames + " frames, peak " + projectileTrapWindowPeakBullets);
        if (projectileTrapWindowBulletFrames == 0)
        {
            ProjectileTrapUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + projectileTrapWindowFrames + " frames and none of them held a"
                + " projectile, so sampleSeconds measured silence");
            ProjectileTrapHarnessFailure("the measured window contained no frame with live bullets ("
                + projectileTrapWindowFrames + " frames sampled)");
        }
        ProjectileTrapGroupCheck(group, projectileTrapVolleysDropped == 0,
            "no volley exceeded the " + ProjectileTrapMaximumVolleys + "-volley bound (dropped: "
            + projectileTrapVolleysDropped + ")");
        if (projectileTrapVolleysDropped > 0)
            ProjectileTrapUnobserved(group, "every volley the traps produced",
                projectileTrapVolleysDropped + " volley(s) were discarded after the volley table reached"
                + " its " + ProjectileTrapMaximumVolleys + "-entry bound, so the load series is truncated");
        ProjectileTrapGroupCheck(group, projectileTrapSamplesDropped == 0,
            "no per-volley series exceeded its " + ProjectileTrapMaximumSamples + "-sample bound (dropped: "
            + projectileTrapSamplesDropped + ")");
        if (projectileTrapSamplesDropped > 0)
            ProjectileTrapUnobserved(group, "every per-volley tick series",
                projectileTrapSamplesDropped + " sample(s) were discarded after a series reached its "
                + ProjectileTrapMaximumSamples + "-sample bound, so the published series are truncated");
        ProjectileTrapGroupCheck(group, projectileCaseFrameDrops == 0,
            "the frame series was not truncated (drops: " + projectileCaseFrameDrops + ")");
        if (projectileCaseFrameDrops > 0)
            ProjectileTrapUnobserved(group, "every measured frame",
                projectileCaseFrameDrops + " frame interval(s) were discarded after the buffer filled, so"
                + " the percentiles are computed over a truncated series");
    }

    private void ProjectileTrapGroupSync()
    {
        const string group = "peersSync";
        if (role == "A")
        {
            ProjectileTrapGroupCheck(group, projectileTrapHostIds.Count > 0,
                "the authority published the trap bullets' own network ids: " + projectileTrapHostIds.Count
                + " of " + ProjectileTrapJudgedVolleyCount());
            if (projectileTrapHostIds.Count == 0 && ProjectileTrapJudgedVolleyCount() > 0)
                ProjectileTrapUnobserved(group, "a network id for the authority's trap bullet",
                    ProjectileTrapJudgedVolleyCount() + " real bullets were produced by the real trap and the"
                    + " product's own hostProjectileIds map holds none of them: the trap's bullet has"
                    + " Owner == null and no AIBulletBank, so CaptureEnemyProjectile"
                    + " (src/EtgMultiplayerProjectiles.cs:556) and HandleTrapBankProjectile"
                    + " (:185-215) both refuse it. The per-id comparison therefore has no authority side,"
                    + " and this is reported as an unobserved required observation rather than a pass");
            return;
        }
        ProjectileTrapGroupCheck(group, projectileTrapReplicaReceived > 0,
            "the client received replicated projectiles in remoteProjectiles: " + projectileTrapReplicaReceived);
        ProjectileTrapGroupCheck(group, projectileTrapReplicaSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + projectileTrapReplicaSampled);
        ProjectileTrapGroupCheck(group, projectileTrapReplicaSampled > projectileTrapReplicaMissingSprite,
            "at least one sampled replica resolved a real sprite (samples without a sprite: "
            + projectileTrapReplicaMissingSprite + ")");
        ProjectileTrapGroupCheck(group, projectileTrapReplicaRendererDisabled == 0,
            "no sampled replica had a disabled renderer: " + projectileTrapReplicaRendererDisabled);
        ProjectileTrapGroupCheck(group, projectileTrapReplicaOnScreen > 0,
            "at least one replica projected inside the camera viewport: " + projectileTrapReplicaOnScreen);
        bool series = false;
        for (int i = 0; i < projectileTrapReplicaRows.Count; i++)
            if (((List<Dictionary<string, object>>)projectileTrapReplicaRows[i]["positions"]).Count > 1) series = true;
        ProjectileTrapGroupCheck(group, series,
            "at least one replica has a per-frame trajectory series longer than one sample");
        if (projectileTrapReplicaReceived == 0)
            ProjectileTrapUnobserved(group, "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window. The client's own trap bullets are"
                + " published separately (clientLocalBullets=" + projectileTrapLocalBulletsOnClient
                + "); a replica can only exist if the authority registered the bullet in the first place");
        if (projectileTrapReplicaSampled == 0)
            ProjectileTrapUnobserved(group, "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (projectileTrapReplicaOnScreen == 0)
            ProjectileTrapUnobserved(group, "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        ProjectileTrapGroupCheck(group, projectileTrapReplicaIdsDropped == 0,
            "no replica id was dropped at the " + ProjectileTrapRemoteMaximumIds + "-entry bound (dropped: "
            + projectileTrapReplicaIdsDropped + ")");
        if (projectileTrapReplicaIdsDropped > 0)
            ProjectileTrapUnobserved(group, "every replicated projectile id",
                projectileTrapReplicaIdsDropped + " id(s) were discarded after the replica table reached"
                + " its " + ProjectileTrapRemoteMaximumIds + "-entry bound (one replica per volley, 4x the "
                + ProjectileTrapMaximumVolleys + "-volley worst case), so the received id set is truncated");
        ProjectileTrapGroupCheck(group, projectileTrapReplicaSamplesDropped == 0,
            "no replica position series was truncated at its " + ProjectileTrapRemoteMaximumSamples
            + "-sample bound (dropped: " + projectileTrapReplicaSamplesDropped + ")");
        if (projectileTrapReplicaSamplesDropped > 0)
            ProjectileTrapUnobserved(group, "every replica trajectory series",
                projectileTrapReplicaSamplesDropped + " sample(s) were discarded after a series reached its "
                + ProjectileTrapRemoteMaximumSamples + "-sample bound");
    }

    private void ProjectileTrapGroupScreen()
    {
        const string group = "screenVisible";
        bool volleyOnScreen = false, cameraRead = false;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            if (projectileTrapVolleys[i].warmup) continue;
            if (projectileTrapVolleys[i].cameraSampled) cameraRead = true;
            if (projectileTrapVolleys[i].onScreenSamples > 0) volleyOnScreen = true;
        }
        if (role == "A")
        {
            ProjectileTrapGroupCheck(group, volleyOnScreen,
                "at least one trap bullet projected inside the camera rectangle on a sampled frame");
            if (!volleyOnScreen)
                ProjectileTrapUnobserved(group, "a trap bullet inside the camera viewport",
                    "no sampled frame put a bullet's centre inside the viewport rectangle, so this run"
                    + " cannot claim the bullet was ever on screen; the layout and the camera geometry are"
                    + " both published");
            ProjectileTrapGroupCheck(group, cameraRead, "the main camera was readable while sampling");
            if (!cameraRead)
                ProjectileTrapUnobserved(group, "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        for (int i = 0; i < projectileTrapInFireCaptures.Count; i++)
            if ((bool)projectileTrapInFireCaptures[i]["landed"]) landed = true;
        ProjectileTrapGroupCheck(group, landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            ProjectileTrapUnobserved(group, "an in-fire screenshot on peer " + role,
                projectileTrapCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within"
                        + " the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (projectileTrapCaptureFailed > 0)
            ProjectileTrapUnobserved(group, "every requested capture landed",
                projectileTrapCaptureFailed + " capture request(s) never produced a non-empty file");
        if (projectileTrapSawRoomCameraCertificate)
            ProjectileTrapGroupCheck(group, projectileTrapCameraFixtureFrames > 0,
                "the whole-room camera fixture owned the camera while the traps ran: fixtureFrames="
                + projectileTrapCameraFixtureFrames + " nativeFrames=" + projectileTrapCameraNativeFrames);
        if (projectileTrapSawRoomCameraCertificate && projectileTrapCameraFixtureFrames == 0)
            ProjectileTrapUnobserved(group, "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + projectileTrapCameraNativeFrames + " frames stayed native), so the picture is a"
                + " native-zoom view that cannot contain the whole lane");
    }

    private bool ProjectileTrapAllChecks()
    {
        if (projectileTrapHarnessFailed) return false;
        // An unobserved required observation is not a pass: it is named in the evidence and it makes
        // the verdict false, exactly like a failed check, so a run that never looked cannot pass.
        if (projectileTrapUnobserved.Count > 0) return false;
        for (int i = 0; i < projectileTrapChecks.Count; i++)
            if (!(bool)projectileTrapChecks[i]["passed"]) return false;
        for (int g = 0; g < projectileTrapGroupOrder.Count; g++)
        {
            List<Dictionary<string, object>> checks;
            if (!projectileTrapGroups.TryGetValue(projectileTrapGroupOrder[g], out checks)) return false;
            if (checks.Count == 0) return false;
            for (int i = 0; i < checks.Count; i++) if (!(bool)checks[i]["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> ProjectileTrapGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!projectileTrapGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        for (int i = 0; i < checks.Count; i++) if (!(bool)checks[i]["passed"]) passed = false;
        // A group whose every required observation was merely absent is not true either.
        for (int i = 0; i < projectileTrapUnobserved.Count; i++)
            if (projectileTrapUnobserved[i].StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // ---------------------------------------------------------------- evidence

    private void WriteProjectileTrapEvidence()
    {
        List<Dictionary<string, object>> traps = new List<Dictionary<string, object>>();
        for (int i = 0; i < projectileTrapNodes.Count; i++)
        {
            ProjectileTrapNode node = projectileTrapNodes[i];
            traps.Add(ChancebulonObject(
                "index", node.index, "bundle", node.bundle, "prefabName", node.prefabName,
                "baseCellX", node.baseCell.x, "baseCellY", node.baseCell.y,
                "components", node.components, "parentComponents", node.parentComponents,
                "triggerMethod", node.triggerMethod, "damageMethod", node.damageMethod,
                "triggerTimerDelay", node.triggerTimerDelay, "triggerTimerDelay1", node.triggerTimerDelay1,
                "triggerTimerOffset", node.triggerTimerOffset, "resetDelay", node.resetDelay,
                "activeTime", node.activeTime, "triggerDelay", node.triggerDelay, "damage", node.damage,
                "trapSwitchState", node.trapSwitchState, "placeableWidth", node.placeableWidth,
                "placeableHeight", node.placeableHeight, "isPassable", node.isPassable,
                "animateChildren", node.animateChildren, "triggerOnBlank", node.triggerOnBlank,
                "triggerOnExplosion", node.triggerOnExplosion,
                "shootDirection", node.shootDirection,
                "shootDirectionUnitX", ProjectileTrapDirectionMirror(node.shootDirection).x,
                "shootDirectionUnitY", ProjectileTrapDirectionMirror(node.shootDirection).y,
                "shootStyle", node.shootStyle, "sequenceStyle", node.sequenceStyle,
                "moduleProjectileCount", node.moduleProjectileCount, "moduleBurstShotCount", node.burstShotCount,
                "moduleCooldown", node.moduleCooldown, "moduleAngleVariance", node.moduleAngleVariance,
                "modulePositionOffsetX", node.modulePositionOffsetX, "modulePositionOffsetY", node.modulePositionOffsetY,
                "usesOptionalFinalProjectile", node.usesOptionalFinalProjectile,
                "moduleProjectilePrefab", node.moduleProjectilePrefab,
                "moduleProjectileSprite", node.moduleProjectileSprite,
                "moduleProjectileSpriteId", node.moduleProjectileSpriteId,
                "moduleProjectileSpriteCollection", node.moduleProjectileSpriteCollection,
                "liveProjectileSprite", node.liveProjectileSprite,
                "liveProjectileSpriteId", node.liveProjectileSpriteId,
                "liveProjectileSpriteCollection", node.liveProjectileSpriteCollection,
                "liveProjectileWidth", node.liveProjectileWidth,
                "liveProjectileHeight", node.liveProjectileHeight,
                "liveProjectileRendererEnabled", node.liveProjectileRendererEnabled,
                "liveProjectileSamples", node.liveProjectileSamples,
                "moduleProjectileComponents", node.moduleProjectileComponents,
                "moduleProjectileDamage", node.moduleProjectileDamage,
                "moduleProjectileSpeed", node.moduleProjectileSpeed,
                "moduleProjectileRange", node.moduleProjectileRange,
                "moduleProjectileForce", node.moduleProjectileForce,
                "moduleProjectileDamping", node.moduleProjectileDamping,
                "moduleProjectileCollidesWithPlayer", node.moduleProjectileCollidesWithPlayer,
                "moduleProjectileCollidesWithEnemies", node.moduleProjectileCollidesWithEnemies,
                "moduleProjectileCollidesWithTiles", node.moduleProjectileCollidesWithTiles,
                "hasOverride", node.hasOverride, "overrideDamage", node.overrideDamage,
                "overrideSpeed", node.overrideSpeed, "overrideRange", node.overrideRange,
                "overrideForce", node.overrideForce, "overrideDamping", node.overrideDamping,
                "hasShootVfx", node.hasShootVfx, "shootVfxType", node.shootVfxType,
                "shootVfxEffectCount", node.shootVfxEffectCount, "shootVfxEffectObject", node.shootVfxEffectObject,
                "hasShootPoint", node.hasShootPoint,
                "shootPointLocalX", node.shootPointLocal.x, "shootPointLocalY", node.shootPointLocal.y,
                "shootPointLocalZ", node.shootPointLocal.z,
                "shootPointWorldX", node.shootPointWorld.x, "shootPointWorldY", node.shootPointWorld.y,
                "hasSpecRigidbody", node.hasSpecRigidbody, "hasSprite", node.hasSprite,
                "hasAnimator", node.hasAnimator, "environmentId", node.environmentId,
                "triggerCalls", node.triggerCalls, "triggerTrapCalls", node.triggerTrapCalls,
                "beamRefusals", node.beamRefusals,
                "bankKey", null, "bankKeyUsedAsPrefabName", false,
                "prefabNameUsedAsBankKey", false));
        }
        List<Dictionary<string, object>> volleys = new List<Dictionary<string, object>>();
        List<Dictionary<string, object>> warmupVolleys = new List<Dictionary<string, object>>();
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            if (volley.warmup)
            {
                warmupVolleys.Add(ChancebulonObject(
                    "ordinal", volley.ordinal, "trap", volley.trap == null ? -1 : volley.trap.index,
                    "spawnFrame", volley.spawnFrame, "finalized", volley.finalized,
                    "speed", volley.speed, "samples", volley.samples.Count,
                    "endFrame", volley.endFrame, "termination", volley.termination,
                    "note", "warm-up bullet used only to calibrate the player hitbox onto the real bullet"
                        + " line; published separately and never judged"));
                continue;
            }
            volleys.Add(ChancebulonObject(
                "ordinal", volley.ordinal, "trap", volley.trap == null ? -1 : volley.trap.index,
                "triggerOrdinal", volley.triggerOrdinal, "triggerSource", volley.triggerSource,
                "worldId", volley.worldId, "spawnFrame", volley.spawnFrame,
                "spawnX", volley.spawnPoint.x, "spawnY", volley.spawnPoint.y,
                "directionX", volley.direction.x, "directionY", volley.direction.y,
                "directionDegrees", volley.directionDegrees,
                "speed", volley.speed, "damage", volley.damage, "range", volley.range,
                "force", volley.force, "damping", volley.damping,
                "overrideMatched", volley.overrideMatched, "ownerIsNull", volley.ownerIsNull,
                "shooterBound", volley.shooterBound, "trapOwnerBound", volley.trapOwnerBound,
                "collidesWithPlayer", volley.collidesWithPlayer, "collidesWithTiles", volley.collidesWithTiles,
                "prefab", volley.prefab, "sprite", volley.sprite, "material", volley.material,
                "width", volley.width, "height", volley.height, "rendererEnabled", volley.rendererEnabled,
                "components", volley.components,
                "muzzleObserved", volley.muzzleObserved, "muzzleFrame", volley.muzzleFrame,
                "muzzleAngle", volley.muzzleAngle, "muzzleAtShootPoint", volley.muzzleAtShootPoint,
                "endFrame", volley.endFrame, "termination", volley.termination,
                "finalized", volley.finalized, "finalizeSource", volley.finalizeSource,
                "finalizeFrame", volley.finalizeFrame,
                "damageVerdict", volley.damageVerdict, "damageFrame", volley.damageFrame,
                "damageBefore", volley.damageBefore, "damageAfter", volley.damageAfter,
                "damageApplied", volley.damageApplied, "damageTargetInstance", volley.damageTargetInstance,
                "damageSourceName", volley.damageSourceName, "damageCorrelation", volley.damageCorrelation,
                "onScreenSamples", volley.onScreenSamples, "screenSamples", volley.screenSamples,
                "firstOnScreenFrame", volley.firstOnScreenFrame, "lastOnScreenFrame", volley.lastOnScreenFrame,
                "cameraSampled", volley.cameraSampled, "cameraAvailable", volley.cameraAvailable,
                "cameraOrthographicSize", volley.cameraOrthographicSize, "cameraAspect", volley.cameraAspect,
                "warmup", volley.warmup, "projectileRuntimeType", volley.projectileRuntimeType,
                "minPlayerDistance", volley.minPlayerDistance == Single.MaxValue ? -1f : volley.minPlayerDistance,
                "exitRoomAlive", volley.exitRoomAlive, "lastX", volley.lastX, "lastY", volley.lastY,
                "lastInRoomX", volley.lastInRoomX, "lastInRoomY", volley.lastInRoomY,
                "lastFrame", volley.lastFrame, "exitRoomFrame", volley.exitRoomFrame,
                "samples", volley.samples));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "projectiletrap-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            List<ProjectileCaseFrame> frames = projectileCaseFrames ?? new List<ProjectileCaseFrame>();
            for (int i = 0; i < frames.Count; i++)
            {
                ProjectileCaseFrame frame = frames[i];
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                    + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                // Percentiles are computed over the measured cadence window only; the client-request
                // window and the termination drain are published separately and never stretch it.
                if (frame.seconds < projectileTrapWindowStartSeconds
                    || frame.seconds > projectileTrapWindowStartSeconds + projectileTrapWindowSeconds) continue;
                times.Add(frame.ms); if (frame.ms > 50f) over50++; if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0; lastGc = frame.gc0;
            }
        }
        List<float> sorted = new List<float>(times);
        sorted.Sort();
        Dictionary<string, object> groups = new Dictionary<string, object>();
        for (int i = 0; i < projectileTrapGroupOrder.Count; i++)
            groups.Add(projectileTrapGroupOrder[i], ProjectileTrapGroupRow(projectileTrapGroupOrder[i]));
        int landed = 0;
        for (int i = 0; i < projectileTrapInFireCaptures.Count; i++)
            if ((bool)projectileTrapInFireCaptures[i]["landed"]) landed++;
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        for (int i = 0; i < projectileTrapHostIds.Count; i++)
            hostIds.Add(ChancebulonObject("worldId", projectileTrapHostIds[i]));
        Dictionary<string, object> terminationCounts = new Dictionary<string, object>();
        int judgedVolleys = 0;
        for (int i = 0; i < projectileTrapVolleys.Count; i++)
        {
            ProjectileTrapVolley volley = projectileTrapVolleys[i];
            if (volley.warmup) continue;
            judgedVolleys++;
            string kind = volley.termination == null ? "alive-at-validation" : volley.termination;
            object current;
            terminationCounts.TryGetValue(kind, out current);
            terminationCounts[kind] = (current == null ? 0 : Convert.ToInt32(current, CultureInfo.InvariantCulture)) + 1;
        }
        Dictionary<string, object> laneFacts = ChancebulonObject(
            "player", projectileTrapLanePlayer == null ? null : projectileTrapLanePlayer.name,
            "desiredCenterX", projectileTrapLaneDesiredCenter.x, "desiredCenterY", projectileTrapLaneDesiredCenter.y,
            "anchorX", projectileTrapLaneAnchor.x, "anchorY", projectileTrapLaneAnchor.y,
            "hitboxOffsetX", projectileTrapLaneOffsetX, "hitboxOffsetY", projectileTrapLaneOffsetY,
            "residual", projectileTrapLaneResidual, "worstResidual", projectileTrapWorstLaneResidual,
            "holds", projectileTrapLaneMisses, "warmupVolleys", projectileTrapWarmupVolleys,
            "closestHitboxDistance", projectileTrapClosestHitboxDistance,
            "note", "fixture staging only: both peers station their own player so the player hitbox"
                + " UnitCenter sits on the real bullet line; the measured offset is WarpToPoint's feet"
                + " position below the hitbox. Damage, collision, permissions and invulnerability frames"
                + " are never touched.");
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1, "issue", ProjectileTrapIssue, "instanceId", projectileInstanceId,
            "entryId", ProjectileTrapEntryId, "testId", ProjectileTrapTestId,
            "role", role, "validated", projectileTrapValidated, "passed", projectileTrapPassed,
            "harnessFailed", projectileTrapHarnessFailed, "harnessReason", projectileTrapHarnessReason,
            "status", projectileTrapHarnessFailed ? "FAIL_HARNESS"
                : projectileTrapPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "runtimeType", typeof(ProjectileTrapController).FullName,
            "baseType", typeof(BasicTrapController).FullName,
            "measurement", projectileTrapMotion ? "Motion" : "Performance",
            "countArgPresent", projectileTrapCountArgPresent,
            "observationArgPresent", projectileTrapObservationArgPresent,
            "countFallback", projectileTrapCountArgPresent ? (object)null
                : (projectileTrapMotion ? ProjectileTrapDefaultTraps : ProjectileTrapPerformanceTraps),
            "countFallbackNote", projectileTrapCountArgPresent ? null
                : "the runner carried no -etgm-projectile-count for this id, so this driver used its own"
                    + " published fallback for the mode instead of reading a request that was never sent;"
                    + " the integrator must add 'projectiletrap-aimed-volley' to the runner's enumerated"
                    + " argument list for a real caller count to arrive",
            "requestedTraps", projectileTrapRequestedTraps, "placedTraps", projectileTrapPlacedTraps,
            "trapsDropped", projectileTrapTrapsDropped, "trapLimit", ProjectileTrapMaximumTraps,
            "layout", projectileTrapLayout,
            "scan", projectileTrapScanLines, "bundleCandidates", projectileTrapCandidates,
            "bundleScanTruncated", projectileTrapBundleTruncated, "bundleScanLimit", ProjectileTrapBundleScanMaximum,
            "scanToken", ProjectileTrapAssetToken,
            "traps", traps, "volleys", volleys, "volleyCount", volleys.Count,
            "judgedVolleys", judgedVolleys, "warmupVolleys", warmupVolleys.Count,
            "warmupVolleyRows", warmupVolleys,
            "windowSeconds", projectileTrapWindowSeconds, "drainSeconds", projectileTrapDrainSeconds,
            "windowStartSeconds", projectileTrapWindowStartSeconds,
            "aliveAtWindowClose", projectileTrapAliveAtWindowClose,
            "terminatedAfterWindow", projectileTrapTerminatedAfterWindow,
            "terminationCounts", terminationCounts, "disposalFallbacks", projectileTrapDisposalFallbacks,
            "lane", laneFacts,
            "volleysDropped", projectileTrapVolleysDropped, "volleyLimit", ProjectileTrapMaximumVolleys,
            "samplesDropped", projectileTrapSamplesDropped,
            "sampleLimit", ProjectileTrapMaximumSamples,
            "sourceDefaults", ChancebulonObject(
                "damage", ProjectileTrapSourceDefaultDamage, "speed", ProjectileTrapSourceDefaultSpeed,
                "range", ProjectileTrapSourceDefaultRange, "force", ProjectileTrapSourceDefaultForce,
                "source", "decompiled/ProjectileData.cs:11-17",
                "note", "published for comparison only; the prefab's own values are read off the live"
                    + " component and never taken from these"),
            "worstSpawnResidual", projectileTrapWorstSpawnResidualX1000 / 1000f,
            "muzzleObservations", projectileTrapMuzzleObservations, "foreignMuzzles", projectileTrapForeignMuzzles,
            "beamRefusals", projectileTrapBeamRefusals,
            "duplicates", projectileTrapDuplicates, "unbound", projectileTrapUnbound,
            "nonFiniteMeasurements", projectileTrapNonFinite,
            "damageEvents", projectileTrapDamageEvents, "damageRejected", projectileTrapDamageRejected,
            "damageUnattributed", projectileTrapDamageUnattributed,
            "playerHealthRetops", projectileTrapPlayerHealthRetops,
            "fixtureHealthMaxObserved", projectileTrapHealthMaxObserved,
            "fixtureHealthMinObserved", projectileTrapHealthMinObserved == Single.MaxValue ? -1f : projectileTrapHealthMinObserved,
            "fixtureHealthPlayerAlive", projectileTrapHealthPlayerAlive,
            "fixtureHealthAliveAtRequest", projectileTrapHealthAliveAtRequest,
            "fixtureHealthAliveAtValidation", projectileTrapHealthAliveAtValidation,
            "requestDrainSeconds", projectileTrapRequestDrainSeconds,
            "aliveAfterRequestDrain", projectileTrapAliveAfterRequestDrain,
            "requestDrainQuiesce", ChancebulonObject(
                "action", "disabled the live BasicTrapController components before the request termination drain",
                "basis", "decompiled/BasicTrapController.cs:190-201 (the native cadence fires from Update only)",
                "quiesced", projectileTrapRequestDrainQuiesced,
                "quiesceSeconds", projectileTrapRequestDrainQuiesceSeconds,
                "judgedBefore", projectileTrapRequestDrainJudgedBefore,
                "judgedAfter", projectileTrapRequestDrainJudgedAfter,
                "triggerCallsBefore", projectileTrapRequestDrainCallsBefore,
                "triggerCallsAfter", projectileTrapRequestDrainCallsAfter,
                "closed", projectileTrapRequestDrainClosed,
                "note", "the components stay intact and are disabled only for the drain; no bullet is deleted,"
                    + " hidden or given a fabricated termination"),
            "nativeTerminated", projectileTrapNativeTerminated,
            "exitRoomAlive", projectileTrapExitRoomAlive, "windowEndAlive", projectileTrapWindowEndAlive,
            "unterminatedVolleys", projectileTrapUnterminatedVolleys,
            "triggerRequestSent", projectileTrapRequestSent, "triggerReplayTriggers", projectileTrapReplayTriggers,
            "hostEnvironmentEntries", projectileTrapHostEnvironmentEntries,
            "conclusions", groups,
            "unobserved", projectileTrapUnobserved.Count > 0, "unobservedCount", projectileTrapUnobserved.Count,
            "unobservedItems", projectileTrapUnobserved,
            "hostIds", hostIds,
            "remoteProjectiles", projectileTrapReplicaRows,
            "remoteReceived", projectileTrapReplicaReceived, "remoteSampled", projectileTrapReplicaSampled,
            "remoteOnScreenSamples", projectileTrapReplicaOnScreen,
            "remoteMissingProjectileSamples", projectileTrapReplicaMissingProjectile,
            "remoteMissingSpriteSamples", projectileTrapReplicaMissingSprite,
            "remoteRendererDisabledSamples", projectileTrapReplicaRendererDisabled,
            "remoteIdsDropped", projectileTrapReplicaIdsDropped, "remoteIdLimit", ProjectileTrapRemoteMaximumIds,
            "remoteSamplesDropped", projectileTrapReplicaSamplesDropped,
            "remoteSampleLimit", ProjectileTrapRemoteMaximumSamples,
            "clientLocalBullets", projectileTrapLocalBulletsOnClient,
            "windowFrames", projectileTrapWindowFrames, "windowBulletFrames", projectileTrapWindowBulletFrames,
            "windowPeakBullets", projectileTrapWindowPeakBullets,
            "windowCoveredVolley", projectileTrapWindowCovered,
            "roomCameraCertificateRead", projectileTrapSawRoomCameraCertificate,
            "cameraFixtureFrames", projectileTrapCameraFixtureFrames,
            "cameraNativeFrames", projectileTrapCameraNativeFrames,
            "inFireCaptures", projectileTrapInFireCaptures, "inFireCaptureLandings", landed,
            "checks", projectileTrapChecks,
            "uncovered", projectileTrapUncovered, "uncoveredCount", projectileTrapUncoveredItems.Count,
            "uncoveredItems", projectileTrapUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", projectileTrapObservedSeconds, "frames", sorted.Count,
            "p50Ms", ProjectileCasePercentile(sorted, .5f), "p95Ms", ProjectileCasePercentile(sorted, .95f),
            "p99Ms", ProjectileCasePercentile(sorted, .99f),
            "maximumMs", sorted.Count == 0 ? 0f : sorted[sorted.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", ProjectileTrapPlayerHealthStaged,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "cleanupScope", "the traps placed through InstantiateObject are destroyed and every recorded"
                + " bullet is DieInAir'd in the finally block; the arena's own identity is never modified",
            "boundary", "Every value this record scores is either read off a live object the original built"
                + " or is a read-only re-implementation of a formula in decompiled/*.cs that is only ever"
                + " compared. The trap is placed with the game's own DungeonPlaceableBehaviour.InstantiateObject"
                + " and is then never touched: its own Update and its own serialized trigger timers produce"
                + " every bullet, and its own TriggerTrap builds it through SpawnManager.SpawnProjectile with"
                + " the module's own current projectile, its own overrideProjectileData and its own shootVfx."
                + " Nothing about the bullet's direction, speed, range, damage, effect or cadence is"
                + " synthesized, and no bullet is deleted and no effect hidden to improve a number. The"
                + " prefab's find is a bundle scan whose every candidate and its verdict are published; the"
                + " bank is published as absent (null) and the asset name is never used as a bank key."
                + " rendererEnabled is Unity's Renderer.enabled flag and is never presented as proof a bullet"
                + " reached the screen; onScreenSamples is the separate real viewport evidence. The in-fire"
                + " PNGs are the human-checkable artifact, and their rows carry the request frame. The"
                + " client's own locally spawned trap bullets are published beside its received replicas"
                + " instead of being excluded. Every reading that depends on native initialization is"
                + " sampled after it: overrideProjectileData/baseData and Shooter/TrapOwner when TriggerTrap"
                + " has returned (the original applies them only after SpawnProjectile returns), speed and"
                + " direction on the first observed frame after the native Start, with DieInAir as the"
                + " last-resort finalisation; each volley publishes finalized/finalizeSource/finalizeFrame,"
                + " and an unfinalised volley is never scored as a pass. NOT covered: the prefab variant family of other dungeon"
                + " regions (the scan register them but only one is used), the trap's behaviour outside"
                + " PlayerIsNearRoom, a real in-run trigger caused by a player's own body, and everything"
                + " the product would need to replicate this path, which is what the peersSync group reports"
                + " as unobserved when it cannot compare.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Projectile trap evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    // Read-only mirror of decompiled/Dungeonator/DungeonData.cs:227-241 used ONLY to publish the unit
    // vector the original would compute for this direction; it never places or fires anything.
    private static Vector2 ProjectileTrapDirectionMirror(int direction)
    {
        switch (direction)
        {
            case 0: return new Vector2(0f, 1f);
            case 1: return new Vector2(1f, 1f);
            case 2: return new Vector2(1f, 0f);
            case 3: return new Vector2(1f, -1f);
            case 4: return new Vector2(0f, -1f);
            case 5: return new Vector2(-1f, -1f);
            case 6: return new Vector2(-1f, 0f);
            case 7: return new Vector2(-1f, 1f);
            default: return Vector2.zero;
        }
    }
}
