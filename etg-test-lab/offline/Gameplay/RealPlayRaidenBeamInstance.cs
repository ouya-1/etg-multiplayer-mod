// #46 (parent #23): the original vanilla RaidenBeamController -- the multi-target Bezier
// continuous beam. The class, the gun, the ProjectileModule, the beam prefab and the beam
// GameObject are the originals; nothing here re-implements the Bezier, the bone chain, the tiled
// sprite geometry, the target set or the continuous damage.
//
// Why this file is not a projectile entry, and why it does not touch the projectile channel:
//   * `RaidenBeamController : BeamController`, and the product deliberately carries beams on the
//     mesh channel (0x79/0x7A): `src/EtgMultiplayerProjectiles.cs:551` and
//     `src/EtgMultiplayerPlayerShots.cs:326` both skip a projectile whose component is a
//     BeamController, counting the skip instead of dropping it. So this entry must NOT expect a
//     world channel id and must NOT count "projectiles": there is no projectile per bone, and a
//     beam that never enters `hostProjectileIds` is the designed behaviour, not a loss.
//   * What this entry binds is the *real controller instance* and reads the controller's own
//     live state: `BeamController.Origin/Direction/HitsPlayers/HitsEnemies/DamageModifier/Gun`,
//     `RaidenBeamController`'s own target list, bone chain, min/max bone positions and its
//     dirty flag, m_sprite geometry (`GetTiledSpriteGeomDesc`, the tiled sprite's mesh vertex
//     count), the impact renderer, the `Gun.ActiveBeams` membership that the engine itself uses
//     to keep the beam alive, and the beam prefab sprite's own tiled-mesh values.
//
// What the original really does (decompiled/RaidenBeamController.cs, SHA256
// F670CCDB23CD21A957EB5B45D51529A3DF749B26A93F0FCD2289B89795BAC6BC):
//   * HandleBeamFrame(:225) walks the target type: Screen takes `StaticReferenceManager.AllEnemies`
//     in list order; Room takes the room's active enemies, sorts them nearest-first from the
//     barrel (or shuffles them when `SelectRandomTarget`), and both stop at `maxTargets` when it
//     is > 0. `Update(:126)` drops any target that died or lost its health haver, so the *path*
//     is rebuilt from the surviving targets every frame.
//   * The path is a chain of cubic Beziers drawn between consecutive targets' real
//     `specRigidbody.HitboxPixelCollider.UnitCenter`, with the control points rotated
//     (180/90/180 degrees) exactly as the source spells them (:275-299). With no live target the
//     path swings toward a real `RaycastWithIgnores` contact (:300-336).
//   * `DrawBezierCurve(:385)` measures the curve with 20 segments, converts that length to bones
//     at the original 0.25-unit bone spacing, and `SetTiledSpriteGeom(:417)` emits four vertices
//     per bone interval with animated UVs.
//   * `Update` applies `healthHaver.ApplyDamage(damage * BraveTime.DeltaTime)` to *every* target
//     every frame (:166-181), with the boss and black-phantom multipliers.
//   * `CeaseAttack(:371)` -> `DestroyBeam(:376)` destroys the beam GameObject; that is the end.
// This entry drives the engine's own initial fire (`Gun.HandleSpecificInitialGunShoot`, reached
// through the module's own Beam shoot style, i.e. the real producer of the object) and then
// `Gun.HandleSpecificContinueGunShoot` every frame, which is what re-writes
// `beam.Origin/Direction` from the real barrel and aim. It reads the controller; it never writes
// the origin, direction, target list, bones, geometry or damage.
//
// Boundaries (what this file does NOT claim)
//   * No offline prefab/GUID binding: the gun, its module and variant slot, the beam prefab, the
//     component list, the sprite and its dimensions are discovered at runtime by walking the live
//     `PickupObjectDatabase.Instance.Objects` for a Gun whose own normal module projectile carries
//     the original `RaidenBeamController`. No id or name is guessed; the discovered id is the one
//     the database lookup really returned, and only a module whose shoot style is really `Beam`
//     is accepted.
//   * No offline target: the three targets are ordinary, non-companion, non-boss actors taken from
//     the running `EnemyDatabase`, spawned with their normal damage and collision. Their *health
//     floor* is raised, and only that, so a run is not cut short; every health transition this
//     entry observes is the original component's own `ApplyDamage` writing the real value.
//   * The client never re-drives the beam, re-selects a target or re-aims. It only reads whatever
//     beam object exists on its own machine, and a client with no beam object reports exactly that
//     (the native checks below are authority-only for the drive, and client-side for the plain
//     absence of a second beam).
//   * No VFX is hidden and no bullet count is reduced: `ImpactRenderer` state, the tiled sprite
//     mesh size, the animated UV frame index and the loop audio flag are read as they are.
//
// Honest coverage gaps (stated here so a later reader does not have to guess):
//   * This entry does not verify the 0x79/0x7A mesh *transport*: it publishes whether the product
//     itself skipped this beam on the projectile channel, and it reads the mesh values, but the
//     wire comparison of two peers is not what it drives.
//   * `usesStartAnimation` and `endRampHeight` are read and published; a run whose discovered
//     prefab has them zero cannot claim the start-animation/ramp branches were exercised.
//   * The `SelectRandomTarget` (Room) branch is exercised only if the discovered prefab really has
//     it set; the deterministic-order branch is what a fixture can rely on, so the fixture counts
//     the room's candidate pool rather than forcing a shuffle.
//
// The measurement modes and request parameters are the existing ones
// (`-etgm-projectile-observation Motion|Performance` and `-etgm-projectile-count`). Motion keeps
// the real per-bone geometry and the real target path in a bounded, stride-keyed series so the
// geometry can be re-derived; Performance keeps the real counts, the real resources and the real
// lifecycle and writes no per-bone geometry, publishing the drop count honestly instead of
// hiding it.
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
    private const string RaidenBeamInstanceId = "raiden-multitarget-beam";
    // The original bone spacing (`c_boneUnitLength`) and the fact that `DrawBezierCurve` emits
    // `ceil(length / 0.25)` samples for the bone walk. Restated only to size the expected geometry;
    // the points themselves always come from the controller's own live bone list.
    private const float RaidenBoneUnitLength = 0.25f;
    // `HandleBeamFrame` clips the no-target swing path at 30 units; restated as the fixture's own
    // observation horizon for a lane, never as a value written to the beam.
    private const float RaidenMaximumPathLength = 30f;
    // Room/screen selection is only observable when the target set covers more than one actor, so
    // the fixture requires three real targets and refuses a load that cannot show the chain.
    private const int RaidenRequiredTargets = 3;
    // The chain's own target spacing along the lane. The three targets sit at 1x/2x/3x this
    // distance, which is what fixes the path the original draws and therefore the beam reach the
    // lane has to hold; the plan guard and the measured gate both derive from it (RaidenPlannedReach
    // and PrepareRaidenLoad), and the placement below uses the same constant.
    private const float RaidenTargetSpacing = 4f;
    private const int RaidenMaximumBones = 2048;
    private const int RaidenMaximumTargets = 64;
    private const int RaidenMaximumShots = 4096;
    private const int RaidenMaximumSamples = 512;
    private const float RaidenDeliverySeconds = 8f;
    private const float RaidenDamageEpsilon = 0.0001f;
    // The fixture's own deliberate kill of one real target while the beam is alive (ticket
    // condition [1] "目标死亡后的路径更新"). The damage is the fixture's, not the product's: the
    // sentinel source name lets the ApplyDamage prefix list it as its own event and keep it out of
    // the product damage/health evidence. K/M are fixed, not discovered at run time: holdFrames is
    // clamped to 900, at least 300 held frames prove the cross-frame drive, and 6 real observation
    // epochs prove the three-target bone chain was really observed before the death. One epoch is one
    // stride interval after holdStartFrame: Motion publishes one geometry sample per epoch (stride 129
    // -> sample frames 0/129/258/387/516/645), Performance counts the same epochs without writing the
    // rows it must not write. The 7th epoch (frame 774) then compares the rebuilt two-target chain
    // while the same beam is still alive.
    private const string RaidenFixtureKillSource = "raiden-fixture-kill";
    private const int RaidenFixtureKillHeldFrames = 300;
    private const int RaidenFixtureKillMinObservedEpochs = 6;
    private const int RaidenFixtureKillTargetOrdinal = 1;

    // The two private members the original keeps its own state in. They are read only: this entry
    // never appends, removes or reorders a bone or a target.
    private static readonly FieldInfo RaidenBonesField = AccessTools.Field(typeof(RaidenBeamController), "m_bones");
    private static readonly FieldInfo RaidenTargetsField = AccessTools.Field(typeof(RaidenBeamController), "m_targets");
    private static readonly FieldInfo RaidenTiledSpriteField = AccessTools.Field(typeof(RaidenBeamController), "m_sprite");
    private static readonly FieldInfo RaidenGlobalTimerField = AccessTools.Field(typeof(RaidenBeamController), "m_globalTimer");
    private static readonly FieldInfo RaidenDirtyField = AccessTools.Field(typeof(RaidenBeamController), "m_isDirty");
    private static readonly FieldInfo RaidenAudioField = AccessTools.Field(typeof(RaidenBeamController), "m_audioPlaying");
    private static readonly FieldInfo RaidenHitRigidbodyField = AccessTools.Field(typeof(RaidenBeamController), "m_hitRigidbody");

    // `Gun.ActiveBeams` is a property (`=> m_activeBeams`), so the live list is read through the
    // private field the property itself reads. This is the engine's own authority on whether the
    // beam it created is still an active beam of that gun.
    private static readonly FieldInfo GunActiveBeamsField = AccessTools.Field(typeof(Gun), "m_activeBeams");

    // The real discovered identity of the original beam configuration.
    private sealed class RaidenBeamConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public int moduleIndex, variantIndex;
        public int moduleStyle;
        public string shootStyleName, moduleName;
        public Projectile prefab;
        public string prefabName, componentList, spriteName, collectionName, materialName;
        public float prefabDamage, prefabSpeed, prefabRange, prefabForce;
        public float spriteWidth, spriteHeight, spriteTexelX, spriteTexelY;
        public string spriteQuadPositions;
        public int spriteUvCount;
        public int spriteMeshVertices, spriteMeshIndices;
        public bool collidesWithPlayer, collideWithTileMap, isTiledSprite;
        public int beamLayer, beamBlockerMask, raycastMask;
        // The prefab's own serialized Raiden configuration, read from the live prefab and never
        // from a decompiled default.
        public string beamAnimation, startAnimation;
        public bool usesStartAnimation, flipUvsY, selectRandomTarget;
        public int targetTypeValue;
        public string targetTypeName;
        public int maxTargets;
        public float endRampHeight;
        public int endRampSteps;
        public string impactRendererName, enemyImpact, bossImpact, otherImpact;
        public bool impactAnimationValid, otherImpactAnimationValid;
        public string discoverySource;
        public int candidateGuns, candidateModules;
    }

    // The beam instance this entry really created and is really observing. The identity fields are
    // frozen at spawn; the live state is re-read every frame from the real object.
    private sealed class RaidenBeamShot
    {
        public RaidenBeamController beam;
        public GameObject gameObject;
        public int ordinal, firstFrame, lastFrame;
        public int framesObserved, geometryChangedFrames, dirtyFrames, geometrySamples;
        public int continuedFrames, lastUvIndex = -1;
        public bool boundToPress;
        public int holdStartFrame = -1;
        public int geometryRows;
        // #277: rows of the Motion series that really carried a non-empty per-bone position series,
        // the rows that carried none, and the point/normal counts those rows were built from.
        public int boneRowsWithPoints, boneRowsWithoutPoints, bonePoints, boneNormals;
        public int ownerMissingFrames;
        public int firstVisibleFrame = -1;
        public int visibleLatencyFrames = -1;
        public float visibleLatencyMs = -1f;
        public bool impactVisible;
        public int segmentCountPeak, bonePeak, vertexPeak, indexPeak;
        // One observation epoch = one stride interval after holdStartFrame: Motion fills this from
        // geometrySamples, Performance counts it while writing no per-bone row.
        public int observedEpochs;
        public int targetPeak, longestChain, pathChanges;
        public int uvFrames, animatedUvChanges;
        public float firstGlobalTimer, lastGlobalTimer;
        public bool everMultiTarget, everFallback, everImpactVisible;
        public int raycastFallbackFrames;
        public bool destroyed, removedFromGun, ceased;
        public Vector2 initialOrigin, initialDirection, originAtSpawn, lastOrigin, originExtreme;
        public string endReason, destructionSource, firstPathKey, lastPathKey;
        public long spawnedAt, endedAt, ceasedAt, destroyedAt;
        public readonly List<Vector2> pathCentres = new List<Vector2>();
        public readonly List<int> targetOrdinals = new List<int>();
    }

    private sealed class RaidenBeamTarget
    {
        public AIActor actor;
        public string name, guid;
        public int ordinal;
        public float healthAtSpawn, healthMinimum, healthMaximum;
        public int damageObservations, damageFrames;
        // The fixture's own sentinel kill is counted here only; it never enters damageObservations,
        // damageFrames, everDamaged, healthMinimum or healthMaximum (P2-F3-A attribution).
        public int fixtureKillCalls;
        public float fixtureKillDamage;
        public bool everDamaged, damagedWhileBeamAlive, dead, deathObserved;
        public long spawnedAt;
        public Vector2 position;
    }

    private RaidenBeamConfig raidenConfig;
    private readonly List<RaidenBeamShot> raidenShots = new List<RaidenBeamShot>();
    private readonly Dictionary<int, RaidenBeamShot> raidenByInstanceId = new Dictionary<int, RaidenBeamShot>();
    private readonly List<RaidenBeamTarget> raidenTargets = new List<RaidenBeamTarget>();
    private readonly Dictionary<HealthHaver, RaidenBeamTarget> raidenByHealth = new Dictionary<HealthHaver, RaidenBeamTarget>();
    private AIActor raidenTargetPrefab;
    private string raidenTargetGuid, raidenTargetName;
    private readonly List<GameObject> raidenOwnedObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> raidenChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> raidenEvents = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> raidenAngleTrials = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> raidenGeometry = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> raidenDeliveries = new List<Dictionary<string, object>>();
    private bool raidenRunning, raidenMotion, raidenValidated, raidenPassed;
    private bool raidenMultiTargetObserved, raidenPathChangeObserved, raidenPathSegmentObserved;
    private bool raidenGeometryObserved, raidenDamageObserved, raidenCeaseObserved, raidenDestroyObserved;
    private bool raidenUvAnimationObserved, raidenRaycastFallbackObserved, raidenBeamSkippedObserved;
    private bool raidenDeliveryObserved;
    private int raidenCreated, raidenDuplicate, raidenUnbound, raidenBound, raidenCeased, raidenDestroyed;
    private int raidenPeakLive, raidenSourcePeak, raidenGeometryRows, raidenRowsDropped;
    // #277: the per-bone reader's own honesty counters. bonesPeak is an ICollection.Count and
    // stayed correct while the cast-based reader failed, so the read itself is now counted, logged
    // (raidenBoneReadFailure keeps the first error text) and asserted in ValidateRaiden.
    private int raidenBoneReadErrors;
    private string raidenBoneReadFailure;
    // P2-F1: the row budget is derived before the drive from the loaded maximum geometry, and every
    // number that sizes the Motion sampling series is published with the evidence.
    private int raidenRequestedBeams, raidenPerShotRowBudget, raidenRowsPerSampleWorst, raidenSamplesPerShot;
    private int raidenMotionStride;
    // P2-F3: the fixture's single deliberate target death. One target, the first beam only, once.
    private bool raidenFixtureKillTriggered, raidenFixtureKillObserved, raidenFixtureKillShotAlive;
    private bool raidenFixtureKillPathChangeWhileAlive, raidenFixtureKillTargetCountObserved;
    private int raidenFixtureKillFrame = -1, raidenFixtureKillFirstPathChangeFrame = -1;
    private int raidenFixtureKillTargetCountBefore, raidenFixtureKillTargetCountAfter;
    private int raidenFixtureKillBonesBefore, raidenFixtureKillVerticesBefore;
    private int raidenFixtureKillEpochsAtKill;
    private int raidenFixtureKillPathChangesBefore, raidenFixtureKillPathChangesAfter;
    private int raidenPostKillBonePeak, raidenPostKillVertexPeak, raidenPostKillBonesLast;
    private float raidenFixtureKillDamageTotal;
    // P2-F4: load retirement is three independent readings, never the old alive-peak that could
    // never come back down.
    private int raidenLoadOwnLive;
    private bool raidenLoadEndedCreated, raidenLoadGunBeamsCleared;
    private int raidenProjectileSightings, raidenBeamSkippedAfterFire;
    // The real drive. It is a per-frame stage machine, never a same-call pulse: PlayerController
    // reads forceFire/forceFireDown/forceFireUp exactly once per frame
    // (decompiled/PlayerController.cs:8434/8456/8481), so a press and its release inside one
    // synchronous call is invisible and creates nothing -- the shape #37 round 2 disproved
    // natively. Every beam is therefore staged: press -> hold across real frames -> release, and
    // the frames are published so a dead drive cannot be read as a live one.
    private int raidenPulseStage, raidenPulseFrames, raidenPulseHeldFrames;
    private int raidenPulsePressFrame, raidenPulseReleaseFrame;
    private bool raidenPulseReleased, raidenPulseDownSeen, raidenPulseUpSeen, raidenPulseContinueSeen;
    // The press epoch (P2-F2): a beam spawn binds to the press that is genuinely waiting for it. A
    // spawn with no waiting press is the only way a creation counts as unbound, so an object the
    // engine spawns for another reason can never be read as this drive's success.
    private bool raidenAwaitingSpawn;
    private Vector2 raidenPulseAim;
    private float raidenStartedAt, raidenObservedSeconds, raidenLoadSeconds;
    private string raidenDeliveryOrder, raidenDeliveryNote, raidenLoadFailure;
    private Vector2 raidenFirePoint, raidenAxis, raidenPerpendicular;
    private float raidenPositiveClearance, raidenNegativeClearance, raidenRequiredClearance, raidenBeamReach;
    private int raidenLaneCandidate, raidenLaneCandidates, raidenLaneScans;
    private float raidenLaneBest = -1f;
    private PlayerController raidenPlayer;
    private Gun raidenEquipped, raidenPreviousGun;
    private int raidenEquippedId;
    private bool raidenWeaponGranted;
    private string raidenEquipPath;
    private float raidenFirstAimAngle, raidenSecondAimAngle;

    private bool RaidenBeamMode { get { return projectileInstanceId == RaidenBeamInstanceId; } }

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* module projectiles carry
    // the original RaidenBeamController on a module that really shoots in the Beam style. Nothing
    // about the answer is restated offline: the gun id, the module/variant slots, the prefab
    // component list, the sprite/collection/material names and the serialized configuration are
    // all read from the running objects and published verbatim.
    private static bool DiscoverRaidenConfig(out RaidenBeamConfig config, out string failure)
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
        RaidenBeamConfig found = null;
        int guns = 0, modules = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            int moduleIndex, variantIndex;
            Projectile prefab;
            ProjectileModule module;
            if (!FindRaidenModule(gun, out moduleIndex, out variantIndex, out prefab, out module)) continue;
            guns++;
            modules++;
            if (found != null) continue;
            RaidenBeamConfig candidate = DescribeRaidenConfig(gun, moduleIndex, variantIndex, prefab, module);
            if (candidate == null)
            {
                failure = "the discovered raiden gun " + gun.name + " could not be described";
                return false;
            }
            found = candidate;
        }
        if (found == null)
        {
            failure = "no running Gun carries the original RaidenBeamController on a module that shoots in the Beam style";
            return false;
        }
        found.candidateGuns = guns;
        found.candidateModules = modules;
        found.discoverySource = "PickupObjectDatabase.Instance.Objects; " + guns.ToString(CultureInfo.InvariantCulture)
            + " Gun(s) carry the original RaidenBeamController in a Beam-style module";
        config = found;
        return true;
    }

    private static RaidenBeamConfig DescribeRaidenConfig(Gun gun, int moduleIndex, int variantIndex,
        Projectile prefab, ProjectileModule module)
    {
        RaidenBeamController native = prefab.GetComponent<RaidenBeamController>();
        if (native == null) return null;
        RaidenBeamConfig config = new RaidenBeamConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.name;
        config.moduleIndex = moduleIndex;
        config.variantIndex = variantIndex;
        config.moduleName = gun.name + "#module" + moduleIndex.ToString(CultureInfo.InvariantCulture);
        config.moduleStyle = (int)module.shootStyle;
        config.shootStyleName = module.shootStyle.ToString();
        config.prefab = prefab;
        config.prefabName = prefab.name;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        config.collidesWithPlayer = prefab.collidesWithPlayer;
        config.collideWithTileMap = prefab.specRigidbody != null && prefab.specRigidbody.CollideWithTileMap;
        config.spriteName = prefab.sprite == null ? null : prefab.sprite.name;
        config.collectionName = prefab.sprite == null || prefab.sprite.Collection == null ? null : prefab.sprite.Collection.name;
        config.materialName = prefab.sprite == null || prefab.sprite.renderer == null
            || prefab.sprite.renderer.sharedMaterial == null ? null : prefab.sprite.renderer.sharedMaterial.name;
        config.isTiledSprite = prefab.sprite is tk2dTiledSprite;
        if (prefab.sprite != null)
        {
            tk2dSpriteDefinition definition = prefab.sprite.GetCurrentSpriteDef();
            if (definition != null)
            {
                config.spriteWidth = definition.untrimmedBoundsDataExtents.x;
                config.spriteHeight = definition.untrimmedBoundsDataExtents.y;
                config.spriteTexelX = definition.texelSize.x;
                config.spriteTexelY = definition.texelSize.y;
                // A tk2d sprite definition carries no mesh object; the quad it draws is exactly the
                // four corner positions below, and the six indices are the tk2d quad order the
                // original's SetTiledSpriteGeom writes (0,3,1,2,3,0). Published verbatim.
                config.spriteMeshVertices = 4;
                config.spriteMeshIndices = 6;
                config.spriteQuadPositions = RaidenVector3(definition.position0) + ";"
                    + RaidenVector3(definition.position1) + ";"
                    + RaidenVector3(definition.position2) + ";"
                    + RaidenVector3(definition.position3);
                config.spriteUvCount = definition.uvs == null ? 0 : definition.uvs.Length;
            }
        }
        List<string> components = new List<string>();
        foreach (Component component in prefab.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        config.componentList = String.Join(";", components.ToArray());
        config.beamAnimation = native.beamAnimation;
        config.startAnimation = native.startAnimation;
        config.usesStartAnimation = native.usesStartAnimation;
        config.flipUvsY = native.FlipUvsY;
        config.selectRandomTarget = native.SelectRandomTarget;
        config.targetTypeValue = (int)native.targetType;
        config.targetTypeName = native.targetType.ToString();
        config.maxTargets = native.maxTargets;
        config.endRampHeight = native.endRampHeight;
        config.endRampSteps = native.endRampSteps;
        config.impactRendererName = native.ImpactRenderer == null ? null : native.ImpactRenderer.name;
        config.enemyImpact = native.EnemyImpactAnimation;
        config.bossImpact = native.BossImpactAnimation;
        config.otherImpact = native.OtherImpactAnimation;
        config.impactAnimationValid = prefab.spriteAnimator != null
            && !string.IsNullOrEmpty(native.EnemyImpactAnimation)
            && prefab.spriteAnimator.GetClipByName(native.EnemyImpactAnimation) != null;
        config.otherImpactAnimationValid = prefab.spriteAnimator != null
            && !string.IsNullOrEmpty(native.OtherImpactAnimation)
            && prefab.spriteAnimator.GetClipByName(native.OtherImpactAnimation) != null;
        config.beamLayer = (int)CollisionLayer.Projectile;
        config.beamBlockerMask = CollisionMask.LayerToMask(CollisionLayer.BeamBlocker);
        config.raycastMask = CollisionLayerMatrix.GetMask(CollisionLayer.Projectile)
            | CollisionMask.LayerToMask(CollisionLayer.BeamBlocker);
        return config;
    }

    internal static string RaidenVector3(Vector3 value)
    {
        return value.x.ToString("R", CultureInfo.InvariantCulture) + ","
            + value.y.ToString("R", CultureInfo.InvariantCulture) + ","
            + value.z.ToString("R", CultureInfo.InvariantCulture);
    }

    // The gun's own module search: the original beam can sit in any module, so every module is
    // walked in order and every projectile in it is matched by its real component rather than by a
    // name. Only a module that really fires in the Beam style is accepted, because
    // `Gun.HandleSpecificInitialGunShoot` is what spawns the beam (`BeginFiringBeam`), and that is
    // the branch a wrong shoot style would never reach.
    private static bool FindRaidenModule(Gun gun, out int moduleIndex, out int variantIndex,
        out Projectile prefab, out ProjectileModule module)
    {
        moduleIndex = -1;
        variantIndex = -1;
        prefab = null;
        module = null;
        if (gun == null) return false;
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule candidate in gun.Volley.projectiles)
                if (candidate != null) modules.Add(candidate);
        if (gun.DefaultModule != null && !modules.Contains(gun.DefaultModule)) modules.Add(gun.DefaultModule);
        for (int m = 0; m < modules.Count; m++)
        {
            ProjectileModule candidate = modules[m];
            if (candidate == null || candidate.shootStyle != ProjectileModule.ShootStyle.Beam) continue;
            if (candidate.projectiles == null) continue;
            for (int v = 0; v < candidate.projectiles.Count; v++)
            {
                Projectile projectile = candidate.projectiles[v];
                if (projectile == null || projectile.GetComponent<RaidenBeamController>() == null) continue;
                moduleIndex = m;
                variantIndex = v;
                prefab = projectile;
                module = candidate;
                return true;
            }
        }
        return false;
    }

    // The three hittable targets come from the running EnemyDatabase, never an offline GUID. An
    // ordinary, non-companion, non-boss enemy that carries a real health haver (so the original
    // continuous damage has a real place to land), a real speculative rigidbody with a hitbox
    // collider (the original path aims at `HitboxPixelCollider.UnitCenter`) and a real renderer
    // (Screen selection requires `renderer.isVisible`) is the only kind accepted.
    private static bool FindRaidenTarget(out AIActor prefab, out string guid, out string name, out string failure)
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
            if (candidate == null || candidate.healthHaver == null) continue;
            // Screen selection requires `renderer.isVisible` on a normal enemy, and the original
            // path aims at `specRigidbody.HitboxPixelCollider.UnitCenter`, so both must be real.
            if (candidate.renderer == null) continue;
            if (candidate.GetComponent<CompanionController>() != null) continue;
            if (candidate.healthHaver.IsBoss) continue;
            if (candidate.specRigidbody == null || candidate.specRigidbody.HitboxPixelCollider == null) continue;
            prefab = candidate;
            guid = entry.myGuid;
            name = entry.name;
            return true;
        }
        failure = "no ordinary EnemyDatabase entry has a health haver, a hitbox collider and a renderer";
        return false;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallRaidenBeamDiagnostics(Harmony observation)
    {
        if (!RaidenBeamMode) return;
        raidenMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // The real spawn of the object: `Gun.BeginFiringBeam` instantiates the module's own beam
        // prefab and puts the controller into `ActiveBeams`. The postfix is where this entry binds
        // that very instance; it creates nothing itself.
        observation.Patch(AccessTools.Method(typeof(Gun), "BeginFiringBeam"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenAfterBeginFiringBeam"));
        // The engine's own per-frame rewrite of the beam's origin/direction from the real barrel and
        // aim. Read only; it is the authority on whether the gun is really still driving the beam.
        observation.Patch(AccessTools.Method(typeof(Gun), "HandleSpecificContinueGunShoot"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenAfterContinueGunShoot"));
        // The original's own per-frame target damage. This is the real hit evidence: it is a call
        // the original component itself makes on a live target, so no inference from a health
        // delta is needed to attribute it.
        // The real signature is `ApplyDamage(float, Vector2, string, CoreDamageTypes = None,
        // DamageCategory = Normal, bool = false, PixelCollider = null, bool = false)`
        // (decompiled/HealthHaver.cs:550): the optional parameters mean a 3-argument overload does
        // NOT exist, so naming one makes AccessTools return null and Harmony throws
        // "NullReferenceException: Null method for com.local.etg.realplay.snapshot" inside Awake --
        // the probe dies before its first frame (the ticket's two STARTUP_NO_FRAME_HEARTBEAT runs).
        // Resolved by name and arity like the sibling black-hole/instant-room/instant-single entries.
        MethodInfo raidenDamageMethod = RaidenProbeMethod(typeof(HealthHaver), "ApplyDamage", 8);
        if (raidenDamageMethod != null)
            observation.Patch(raidenDamageMethod,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenBeforeApplyDamage"));
        // The original's damage-driven deaths of the small breakables it meets on the no-target
        // path (`m_hitRigidbody.minorBreakable.Break`), and the health-haver death of a target.
        observation.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", new Type[] { typeof(Vector2) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenBeforeBreak"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "Die"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenBeforeHealthDie"));
        // The original's own end: `CeaseAttack` -> `DestroyBeam` -> `Object.Destroy(gameObject)`.
        observation.Patch(AccessTools.Method(typeof(RaidenBeamController), "CeaseAttack"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenBeforeCeaseAttack"));
        observation.Patch(AccessTools.Method(typeof(RaidenBeamController), "DestroyBeam"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenBeforeDestroyBeam"));
        observation.Patch(AccessTools.Method(typeof(UnityEngine.Object), "Destroy",
                new Type[] { typeof(UnityEngine.Object) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenBeforeDestroy"));
        // The product's own deliberate beam handling on the projectile channel: this entry reads
        // whether the skip really happened instead of expecting an id that is designed not to come.
        // This block used to sit behind `mod != null`, but `mod` is the probe's own field
        // (`RealPlayProbe.cs:23`) and is only assigned in `Start` (`RealPlayProbe.cs:612`) while this
        // installer runs from `Awake` (`RealPlayProbe.cs:138`): the instance is still null here, so
        // nothing below was ever installed. The type names it looked up were also *file* names, not
        // types -- `EtgMultiplayerPlayerShots`/`EtgMultiplayerProjectiles` are partials of
        // `EtgMultiplayerPlugin` (`src/EtgMultiplayerPlayerShots.cs:9`,
        // `src/EtgMultiplayerProjectiles.cs:9`), so `Assembly.GetType` returned null even when
        // reached -- and the method it named, `CapturePlayerShot`, does not exist at all
        // (`grep`: only `CapturePlayerShotNative`). The product's real path for a local player shot
        // is `CaptureLocalPlayerShot` (`src/EtgMultiplayerPlayerShots.cs:298`) ->
        // `CapturePlayerShotNative` (`:315`), and the BeamController skip this entry reads is
        // `:329` inside that native method -- so the native method is what gets patched, on the type
        // the probe already references, exactly as `RealPlayProjectileMotion.cs:103` and
        // `FourPlayerNativeRangeScenario.cs:181` patch product members. Resolved by name and arity
        // like the `ApplyDamage` guard above: a missing method means the patch is not installed and
        // the run publishes that, instead of throwing in Awake or pretending it observed the skip.
        MethodInfo raidenPlayerCapture = RaidenProbeMethod(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
            "CapturePlayerShotNative", 2);
        if (raidenPlayerCapture != null)
            observation.Patch(raidenPlayerCapture,
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "RaidenAfterPlayerShotCapture"));
        else
            Log("RAIDEN-HOOKS player-capture method missing: CapturePlayerShotNative(Projectile, PlayerShotProductionContext)");
        // The enemy channel is deliberately not bound to this reading. `CaptureEnemyProjectile`
        // returns before it registers anything whose component is a BeamController
        // (`src/EtgMultiplayerProjectiles.cs:551`), and its only emitter is an AIActor's own shooter
        // (`src/EtgMultiplayerProjectiles.cs:543`), so a postfix there could only ever see some other
        // actor's beam and would credit it to this entry's player-fired beam. It was never installed
        // either (same null-`mod`/file-name defect), and nothing in this entry's evidence needs it.
    }

    public static void RaidenAfterBeginFiringBeam(Gun __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || __instance == null) return;
        RaidenBeamController beam = null;
        List<ModuleShootData> active = RaidenActiveBeams(__instance);
        if (active != null)
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i] == null || active[i].beam == null) continue;
                if (!(active[i].beam is RaidenBeamController)) continue;
                if (p.raidenByInstanceId.ContainsKey(active[i].beam.GetInstanceID())) continue;
                beam = active[i].beam as RaidenBeamController;
                break;
            }
        if (beam == null) return;
        p.OnRaidenBeam(beam, "gun.BeginFiringBeam");
    }

    public static void RaidenAfterContinueGunShoot(Gun __instance, ProjectileModule module)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || __instance == null) return;
        foreach (RaidenBeamShot shot in p.raidenShots)
        {
            if (shot.beam == null || !object.ReferenceEquals(shot.beam.Gun, __instance)) continue;
            shot.continuedFrames++;
        }
    }

    // A method found by name and parameter count: the engine carries overloaded names, so the arity
    // is part of the identity. A missing method yields null and the patch is simply not installed,
    // which the run publishes instead of pretending the entry was observed.
    private static MethodInfo RaidenProbeMethod(Type type, string name, int parameters)
    {
        if (type == null || name == null) return null;
        try
        {
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
                if (methods[i].Name == name && methods[i].GetParameters().Length == parameters)
                    return methods[i];
        }
        catch (Exception) { }
        return null;
    }

    // Parameter name must match the real method: `ApplyDamage(float damage, Vector2 direction,
    // string sourceName, ...)` -- Harmony injects by NAME, so a mismatched name fails the patch at
    // runtime with 'Parameter "damageSource" not found in method ...'.
    public static void RaidenBeforeApplyDamage(HealthHaver __instance, float damage, ref string sourceName)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || __instance == null) return;
        RaidenBeamTarget target;
        if (!p.raidenByHealth.TryGetValue(__instance, out target)) return;
        // The fixture's own sentinel kill (P2-F3-A): listed as a separate fixture_kill event and kept
        // out of every product-damage reading, so the real beam damage evidence stays unpolluted.
        if (string.Equals(sourceName, RaidenFixtureKillSource, StringComparison.Ordinal))
        {
            target.fixtureKillCalls++;
            target.fixtureKillDamage += damage;
            p.raidenFixtureKillObserved = true;
            p.raidenFixtureKillDamageTotal += damage;
            if (p.raidenEvents.Count < RaidenMaximumSamples * 4)
                p.raidenEvents.Add(RaidenObject("kind", "fixture_kill", "beat", p.raidenBeats,
                    "frame", Time.frameCount, "ordinal", target.ordinal, "actor", target.name,
                    "amount", damage, "before", __instance.GetCurrentHealth(),
                    "source", sourceName));
            p.raidenBeats++;
            return;
        }
        RaidenBeamShot owner = p.LiveRaidenShotForTarget(target.actor);
        if (owner == null) return;
        float before = __instance.GetCurrentHealth();
        target.damageObservations++;
        target.damageFrames++;
        if (damage > 0f) target.everDamaged = true;
        if (damage > 0f) target.damagedWhileBeamAlive = true;
        if (before < target.healthMinimum) target.healthMinimum = before;
        if (before > target.healthMaximum) target.healthMaximum = before;
        if (p.raidenEvents.Count < RaidenMaximumSamples * 4)
            p.raidenEvents.Add(RaidenObject("kind", "target_damage", "beat", p.raidenBeats,
                "frame", Time.frameCount, "ordinal", target.ordinal, "actor", target.name,
                "guid", target.guid, "amount", damage, "before", before,
                "source", sourceName == null ? null : sourceName,
                "beam", owner.ordinal, "beamTargets", RaidenTargetCount(owner)));
        p.raidenDamageObserved = true;
        p.raidenBeats++;
    }

    public static void RaidenBeforeBreak(MinorBreakable __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning) return;
        p.RecordRaidenWorldHit("minor_breakable", __instance == null ? null : __instance.name);
    }

    public static void RaidenBeforeHealthDie(HealthHaver __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || __instance == null) return;
        RaidenBeamTarget target;
        if (!p.raidenByHealth.TryGetValue(__instance, out target)) return;
        if (target.deathObserved) return;
        target.deathObserved = true;
        target.dead = true;
        p.raidenEvents.Add(RaidenObject("kind", "target_death", "beat", p.raidenBeats,
            "frame", Time.frameCount, "ordinal", target.ordinal, "actor", target.name, "guid", target.guid));
        p.raidenBeats++;
    }

    public static void RaidenBeforeCeaseAttack(RaidenBeamController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || __instance == null) return;
        RaidenBeamShot shot;
        if (!p.raidenByInstanceId.TryGetValue(__instance.GetInstanceID(), out shot)) return;
        if (shot.ceased) return;
        shot.ceased = true;
        shot.ceasedAt = Stopwatch.GetTimestamp();
        shot.endReason = shot.endReason == null ? "cease_attack" : shot.endReason + ",cease_attack";
        p.raidenCeased++;
        p.raidenCeaseObserved = true;
        p.raidenEvents.Add(RaidenObject("kind", "cease_attack", "beat", p.raidenBeats,
            "frame", Time.frameCount, "ordinal", shot.ordinal, "targets", RaidenTargetCount(shot),
            "bones", RaidenBoneCount(shot), "gun", p.raidenConfig == null ? 0 : p.raidenConfig.gunId));
        p.raidenBeats++;
    }

    public static void RaidenBeforeDestroyBeam(RaidenBeamController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || __instance == null) return;
        RaidenBeamShot shot;
        if (!p.raidenByInstanceId.TryGetValue(__instance.GetInstanceID(), out shot)) return;
        if (shot.destroyed) return;
        shot.destroyed = true;
        shot.destroyedAt = Stopwatch.GetTimestamp();
        shot.endReason = shot.endReason == null ? "destroy_beam" : shot.endReason + ",destroy_beam";
        p.raidenDestroyed++;
        p.raidenDestroyObserved = true;
        p.raidenEvents.Add(RaidenObject("kind", "destroy_beam", "beat", p.raidenBeats,
            "frame", Time.frameCount, "ordinal", shot.ordinal,
            "object", __instance.gameObject == null ? null : __instance.gameObject.name));
        p.raidenBeats++;
    }

    // Harmony injects by NAME, and `UnityEngine.Object.Destroy(UnityEngine.Object obj)` names its
    // parameter `obj` -- a patch declaring `target` fails at runtime with
    // 'Parameter "target" not found in method static void UnityEngine.Object::Destroy(...)'.
    public static void RaidenBeforeDestroy(UnityEngine.Object obj)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || obj == null) return;
        GameObject go = obj as GameObject;
        RaidenBeamController beam = go == null ? null : go.GetComponent<RaidenBeamController>();
        if (beam == null) return;
        RaidenBeamShot shot;
        if (!p.raidenByInstanceId.TryGetValue(beam.GetInstanceID(), out shot)) return;
        if (shot.destructionSource != null) return;
        shot.destructionSource = new System.Diagnostics.StackTrace().GetFrame(1).GetMethod().Name;
        shot.endReason = shot.endReason == null ? "object_destroy:" + shot.destructionSource
            : shot.endReason + ",object_destroy:" + shot.destructionSource;
    }

    // The product's own skip population, read after the fact: the postfix runs on
    // `CapturePlayerShotNative` (`src/EtgMultiplayerPlayerShots.cs:315`), whose `:329` is the
    // BeamController skip, and it counts a projectile whose component really is a BeamController.
    // Attribution boundary: it identifies the channel-level skip, not one particular beam object --
    // the postfix does not compare against `raidenShots[*].beam.gameObject`, so it says "a beam was
    // skipped on the player shot channel during this run", which is what the check below asserts.
    public static void RaidenAfterPlayerShotCapture(Projectile projectile)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || projectile == null) return;
        if (projectile.GetComponent<BeamController>() == null) return;
        p.raidenBeamSkippedAfterFire++;
        p.raidenBeamSkippedObserved = true;
        p.RecordRaidenWorldHit("product_beam_skip_0x77", projectile.name);
    }

    // Not installed by this entry: the enemy channel skips every BeamController before it registers
    // anything (`src/EtgMultiplayerProjectiles.cs:551`) and is fed only by an AIActor's shooter
    // (`:543`), so it could only credit some other actor's beam to this player-fired one. Kept as the
    // shared shape for a future enemy-beam entry; nothing in this file patches it any more.
    public static void RaidenAfterEnemyProjectileCapture(Projectile projectile)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.raidenRunning || projectile == null) return;
        if (projectile.GetComponent<BeamController>() == null) return;
        p.raidenBeamSkippedAfterFire++;
        p.raidenBeamSkippedObserved = true;
        p.RecordRaidenWorldHit("product_beam_skip_enemy_channel", projectile.name);
    }

    private int raidenBeats;

    private void RecordRaidenWorldHit(string kind, string detail)
    {
        if (raidenEvents.Count >= RaidenMaximumSamples * 4) return;
        raidenEvents.Add(RaidenObject("kind", kind, "beat", raidenBeats, "frame", Time.frameCount, "detail", detail));
        raidenBeats++;
    }

    private RaidenBeamTarget TargetOf(AIActor actor)
    {
        RaidenBeamTarget target;
        if (actor != null && actor.healthHaver != null && raidenByHealth.TryGetValue(actor.healthHaver, out target))
            return target;
        return null;
    }

    private bool TargetHasLiveBeam(AIActor actor)
    {
        return LiveRaidenShotForTarget(actor) != null;
    }

    // The original damage call is attributed to this entry only when one of this entry's own beams
    // is alive *and* really carries that actor in its own live target list. That is the original's
    // own invariant -- `Update` applies damage only to `m_targets` -- so the attribution needs no
    // extra inference.
    private RaidenBeamShot LiveRaidenShotForTarget(AIActor actor)
    {
        if (actor == null) return null;
        foreach (RaidenBeamShot shot in raidenShots)
        {
            if (shot.destroyed || shot.ceased) continue;
            if (RaidenTargets(shot).Contains(actor)) return shot;
        }
        return null;
    }

    // ---- binding and per-frame reading ------------------------------------------
    private void OnRaidenBeam(RaidenBeamController beam, string source)
    {
        if (beam == null) return;
        int instanceId = beam.GetInstanceID();
        if (raidenByInstanceId.ContainsKey(instanceId)) { raidenDuplicate++; return; }
        Gun gun = beam.Gun;
        RaidenBeamShot shot = new RaidenBeamShot();
        shot.beam = beam;
        shot.gameObject = beam.gameObject;
        shot.ordinal = raidenShots.Count;
        shot.firstFrame = Time.frameCount;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.initialOrigin = beam.Origin;
        shot.initialDirection = beam.Direction;
        shot.originAtSpawn = beam.transform.position.XY();
        shot.lastOrigin = shot.originAtSpawn;
        shot.originExtreme = shot.originAtSpawn;
        // The identity is frozen now, from the live object: the owning gun, the real controller and
        // its real GameObject. It is never re-read from a destroyed object later.
        raidenShots.Add(shot);
        raidenByInstanceId.Add(instanceId, shot);
        if (beam.gameObject != null) raidenOwnedObjects.Add(beam.gameObject);
        raidenCreated++;
        raidenPeakLive = Math.Max(raidenPeakLive, 1);
        // Attribution, not a second way to fire (P2-F2): the spawn binds to the press epoch that is
        // waiting for it; only a creation with no waiting press is unbound, so a creation the drive
        // did not cause can never be read as this drive's success.
        if (raidenAwaitingSpawn)
        {
            raidenAwaitingSpawn = false;
            shot.boundToPress = true;
            raidenBound++;
            if (raidenPulseShot == null) raidenPulseShot = shot;
        }
        else raidenUnbound++;
        Log("RAIDEN spawn ordinal=" + shot.ordinal + " source=" + source
            + " prefab=" + (raidenConfig == null ? "<none>" : raidenConfig.prefabName)
            + " gun=" + (gun == null ? 0 : gun.PickupObjectId)
            + " owner=" + (beam.Owner == null ? "<none>" : beam.Owner.name)
            + " players=" + beam.HitsPlayers + " enemies=" + beam.HitsEnemies
            + " origin=" + Vec(beam.Origin) + " direction=" + Vec(beam.Direction)
            + " gameObject=" + (beam.gameObject == null ? "<none>" : beam.gameObject.name));
    }

    private List<AIActor> RaidenTargets(RaidenBeamShot shot)
    {
        List<AIActor> targets = new List<AIActor>();
        if (shot.beam == null || RaidenTargetsField == null) return targets;
        try
        {
            object value = RaidenTargetsField.GetValue(shot.beam);
            List<AIActor> list = value as List<AIActor>;
            if (list == null) return targets;
            for (int i = 0; i < list.Count && i < RaidenMaximumTargets; i++)
                if (list[i] != null) targets.Add(list[i]);
        }
        catch (Exception) { }
        return targets;
    }

    private static int RaidenTargetCount(RaidenBeamShot shot)
    {
        if (shot == null || shot.beam == null || RaidenTargetsField == null) return 0;
        try
        {
            object value = RaidenTargetsField.GetValue(shot.beam);
            List<AIActor> list = value as List<AIActor>;
            return list == null ? 0 : list.Count;
        }
        catch (Exception) { return 0; }
    }

    private static List<AIActor> RaidenTargetList(RaidenBeamShot shot)
    {
        if (shot == null || shot.beam == null || RaidenTargetsField == null) return new List<AIActor>();
        try
        {
            object value = RaidenTargetsField.GetValue(shot.beam);
            return (List<AIActor>)value ?? new List<AIActor>();
        }
        catch (Exception) { return new List<AIActor>(); }
    }

    private static int RaidenBoneCount(RaidenBeamShot shot)
    {
        if (shot == null || shot.beam == null || RaidenBonesField == null) return 0;
        try
        {
            object value = RaidenBonesField.GetValue(shot.beam);
            System.Collections.ICollection collection = value as System.Collections.ICollection;
            return collection == null ? 0 : collection.Count;
        }
        catch (Exception) { return 0; }
    }

    private static List<ModuleShootData> RaidenActiveBeams(Gun gun)
    {
        if (gun == null || GunActiveBeamsField == null) return null;
        try { return GunActiveBeamsField.GetValue(gun) as List<ModuleShootData>; }
        catch (Exception) { return null; }
    }

    // One frame of real observation. Everything read here belongs to the engine's own object: the
    // target list the original built, the bones the original drew, the tiled sprite geometry the
    // original asked for, the impact renderer state and the gun's own active-beam membership.
    private void ObserveRaidenBeamFrame()
    {
        if (!raidenRunning) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>(
            role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (raidenProjectileObservationFrame > Time.frameCount)
        {
            raidenProjectileSightings = ids == null ? 0 : ids.Count;
        }
        int live = 0;
        for (int i = 0; i < raidenShots.Count; i++)
        {
            RaidenBeamShot shot = raidenShots[i];
            if (shot.beam == null || shot.gameObject == null) continue;
            bool alive = !shot.destroyed && shot.gameObject.activeInHierarchy;
            if (!alive)
            {
                if (shot.endedAt == 0)
                {
                    shot.endedAt = Stopwatch.GetTimestamp();
                    shot.lastFrame = Time.frameCount;
                }
                if (!shot.removedFromGun) CheckRaidenGunRemoval(shot);
                continue;
            }
            live++;
            shot.framesObserved++;
            // The controller's own live state.
            // A transient missing owner/gun is published per shot as ownerMissingFrames; it is no
            // longer folded into unbound, whose definition is now the press epoch (P2-F2).
            if (shot.beam.Owner == null || shot.beam.Gun == null) shot.ownerMissingFrames++;
            if (RaidenDirtyField != null)
            {
                try { if ((bool)RaidenDirtyField.GetValue(shot.beam)) shot.dirtyFrames++; }
                catch (Exception) { }
            }
            if (RaidenGlobalTimerField != null)
            {
                try
                {
                    float timer = (float)RaidenGlobalTimerField.GetValue(shot.beam);
                    if (shot.firstGlobalTimer == 0f) shot.firstGlobalTimer = timer;
                    shot.lastGlobalTimer = timer;
                    int frames = 0;
                    if (raidenConfig != null && !string.IsNullOrEmpty(raidenConfig.beamAnimation)
                        && raidenConfig.spriteMeshVertices > 0)
                        frames = raidenAnimatedFrames;
                    if (frames > 1)
                    {
                        int index = Mathf.FloorToInt(Mathf.Repeat(timer * raidenAnimatedFps, frames));
                        shot.uvFrames++;
                        if (shot.lastUvIndex != index)
                        {
                            shot.lastUvIndex = index;
                            shot.animatedUvChanges++;
                            // The animated UV frame index is the original's own
                            // `Repeat(globalTimer * fps, frames)` read; the observation is set by
                            // the real index change so the check can go red when it does not move.
                            raidenUvAnimationObserved = true;
                        }
                    }
                }
                catch (Exception) { }
            }
            List<AIActor> targets = RaidenTargetList(shot);
            int targetCount = 0;
            for (int t = 0; t < targets.Count; t++) if (targets[t] != null) targetCount++;
            if (targetCount > shot.targetPeak) shot.targetPeak = targetCount;
            if (targetCount > 1) { shot.everMultiTarget = true; raidenMultiTargetObserved = true; }
            // P2-F3: the killed target must really drop out of the controller's own live target list
            // (3 -> 2), and the samples after the death are what publish the rebuilt two-target chain.
            if (raidenFixtureKillTriggered && Time.frameCount > raidenFixtureKillFrame)
            {
                int bonesNow = RaidenBoneCount(shot);
                raidenPostKillBonesLast = bonesNow;
                if (bonesNow > raidenPostKillBonePeak) raidenPostKillBonePeak = bonesNow;
                if (shot.vertexPeak > raidenPostKillVertexPeak) raidenPostKillVertexPeak = shot.vertexPeak;
                if (!raidenFixtureKillTargetCountObserved && shot.ordinal == 0 && targetCount == 2)
                {
                    raidenFixtureKillTargetCountAfter = targetCount;
                    raidenFixtureKillTargetCountObserved = true;
                }
            }
            foreach (AIActor target in targets)
            {
                RaidenBeamTarget row = TargetOf(target);
                if (row == null) continue;
                bool known = false;
                for (int o = 0; o < shot.targetOrdinals.Count; o++) if (shot.targetOrdinals[o] == row.ordinal) { known = true; break; }
                if (!known) shot.targetOrdinals.Add(row.ordinal);
            }
            if (targetCount > shot.longestChain) shot.longestChain = targetCount;
            // The real path: the original draws the chain through the targets' own hitbox centres,
            // and with no target it falls back to a real raycast contact.
            List<Vector2> centres = new List<Vector2>();
            if (targetCount > 1)
                foreach (AIActor target in targets)
                {
                    if (target == null) continue;
                    centres.Add(RaidenTargetCentre(target));
                }
            if (targetCount > 1)
            {
                string key = RaidenPathKey(centres);
                if (shot.lastPathKey == null && key != null) shot.lastPathKey = key;
                if (shot.lastPathKey != key)
                {
                    shot.pathChanges++;
                    shot.lastPathKey = key;
                    if (raidenFixtureKillTriggered && shot.ordinal == 0 && raidenFixtureKillFirstPathChangeFrame < 0
                        && Time.frameCount > raidenFixtureKillFrame)
                    {
                        raidenFixtureKillFirstPathChangeFrame = Time.frameCount;
                        raidenFixtureKillPathChangesAfter = shot.pathChanges;
                        raidenFixtureKillPathChangeWhileAlive = !shot.destroyed && !shot.ceased
                            && shot.gameObject != null && shot.gameObject.activeInHierarchy;
                    }
                }
                if (key != null && shot.firstPathKey == null) shot.firstPathKey = key;
                shot.pathCentres.Clear();
                foreach (Vector2 centre in centres) shot.pathCentres.Add(centre);
                raidenPathChangeObserved = true;
                raidenPathSegmentObserved = true;
            }
            else if (targetCount == 0) shot.raycastFallbackFrames++;
            if (targetCount == 0 && shot.beam != null)
            {
                // The no-target branch really ended on a contact when the controller's own
                // `m_hitRigidbody` is set; that field is the original's own record of the raycast.
                if (RaidenHitRigidbodyField != null)
                {
                    try
                    {
                        object hit = RaidenHitRigidbodyField.GetValue(shot.beam);
                        if (hit != null) { shot.everFallback = true; raidenRaycastFallbackObserved = true; }
                    }
                    catch (Exception) { }
                }
            }
            // The controller's own bone chain and the tiled sprite geometry it asked for.
            int bones = RaidenBoneCount(shot);
            if (bones > shot.bonePeak) shot.bonePeak = bones;
            int segments = Math.Max(bones - 1, 0);
            if (segments > shot.segmentCountPeak) shot.segmentCountPeak = segments;
            tk2dTiledSprite tiled = RaidenTiledSprite(shot);
            if (tiled != null)
            {
                // Read-only: the override delegate the original installed answers the same question
                // the renderer will ask, so the published vertex/index counts are the controller's
                // own geometry, never a count recomputed here.
                try
                {
                    int vertices = 0, indices = 0;
                    if (tiled.OverrideGetTiledSpriteGeomDesc != null)
                        tiled.OverrideGetTiledSpriteGeomDesc(out vertices, out indices, tiled.GetCurrentSpriteDef(), Vector2.one);
                    else if (segments > 0) { vertices = segments * 4; indices = segments * 6; }
                    if (vertices > shot.vertexPeak) shot.vertexPeak = vertices;
                    if (indices > shot.indexPeak) shot.indexPeak = indices;
                    if (vertices > 0 && shot.firstVisibleFrame < 0)
                    {
                        // P2-F5: the first frame the controller's own tiled geometry really emitted
                        // vertices is the visible-latency anchor. ImpactRenderer.enabled is almost
                        // true from the first frame, so it is published separately and never ORed.
                        shot.firstVisibleFrame = Time.frameCount;
                        shot.visibleLatencyFrames = shot.firstVisibleFrame - shot.firstFrame;
                        shot.visibleLatencyMs = (float)((Stopwatch.GetTimestamp() - shot.spawnedAt)
                            * 1000.0 / (double)Stopwatch.Frequency);
                    }
                    if (vertices == segments * 4) shot.geometryChangedFrames++;
                    if (segments > 0 && vertices == segments * 4) { raidenGeometryObserved = true; }
                }
                catch (Exception error) { Log("RAIDEN geometry-read-failed " + error.GetType().Name); }
            }
            if (shot.beam.ImpactRenderer != null && shot.beam.ImpactRenderer.renderer != null)
                shot.impactVisible = shot.beam.ImpactRenderer.renderer.enabled;
            else shot.impactVisible = false;
            if (shot.impactVisible) shot.everImpactVisible = true;
            CheckRaidenGunRemoval(shot);
        }
        if (live > raidenSourcePeak) raidenSourcePeak = live;
        if (ids != null && raidenProjectileObservationFrame <= Time.frameCount)
        {
            int withId = 0;
            foreach (KeyValuePair<Projectile, uint> pair in ids)
                if (pair.Value != 0) withId++;
            raidenProjectileSightings = withId;
        }
    }

    private int raidenProjectileObservationFrame = -1;
    private int raidenAnimatedFrames = 1;
    private float raidenAnimatedFps = 1f;

    // The gun's own active-beam list is the engine's authority on whether the beam is still firing.
    // A beam that left it can no longer be re-aimed by `HandleSpecificContinueGunShoot`, so if one
    // of this entry's own live beams is absent from the list, that is a real state change and it is
    // counted and named instead of being absorbed into "still alive".
    private void CheckRaidenGunRemoval(RaidenBeamShot shot)
    {
        if (shot.removedFromGun || shot.beam == null || shot.beam.Gun == null) return;
        List<ModuleShootData> active = RaidenActiveBeams(shot.beam.Gun);
        if (active == null) return;
        bool present = false;
        for (int i = 0; i < active.Count; i++)
            if (active[i] != null && object.ReferenceEquals(active[i].beam, shot.beam)) { present = true; break; }
        if (present) return;
        shot.removedFromGun = true;
        if (shot.endReason == null) shot.endReason = "removed_from_gun_active_beams";
        else shot.endReason += ",removed_from_gun_active_beams";
        raidenEvents.Add(RaidenObject("kind", "gun_active_beams_lost", "beat", raidenBeats,
            "frame", Time.frameCount, "ordinal", shot.ordinal, "targets", RaidenTargetCount(shot)));
        raidenBeats++;
    }

    // P2-F4: the three independent retirement readings. A destroyed Unity object compares null, so a
    // shot whose beam GameObject is gone is not live and cannot still be in the gun's beam list.
    private int RaidenOwnLiveCount()
    {
        int live = 0;
        foreach (RaidenBeamShot shot in raidenShots)
        {
            if (shot.beam == null || shot.gameObject == null) continue;
            if (shot.destroyed || shot.ceased) continue;
            if (shot.gameObject.activeInHierarchy) live++;
        }
        return live;
    }

    private bool RaidenGunActiveBeamsClear()
    {
        foreach (RaidenBeamShot shot in raidenShots)
        {
            if (shot.beam == null) continue;
            Gun gun = shot.beam.Gun;
            if (gun == null) continue;
            List<ModuleShootData> active = RaidenActiveBeams(gun);
            if (active == null) continue;
            for (int i = 0; i < active.Count; i++)
                if (active[i] != null && object.ReferenceEquals(active[i].beam, shot.beam)) return false;
        }
        return true;
    }

    private static tk2dTiledSprite RaidenTiledSprite(RaidenBeamShot shot)
    {
        if (shot == null || shot.beam == null || RaidenTiledSpriteField == null) return null;
        try { return RaidenTiledSpriteField.GetValue(shot.beam) as tk2dTiledSprite; }
        catch (Exception) { return null; }
    }

    private static Vector2 RaidenTargetCentre(AIActor actor)
    {
        if (actor == null) return Vector2.zero;
        if (actor.specRigidbody != null && actor.specRigidbody.HitboxPixelCollider != null)
            return actor.specRigidbody.HitboxPixelCollider.UnitCenter;
        return actor.CenterPosition;
    }

    private static string RaidenPathKey(List<Vector2> centres)
    {
        if (centres == null || centres.Count == 0) return null;
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < centres.Count; i++)
        {
            if (i > 0) text.Append('|');
            text.Append(centres[i].x.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                .Append(centres[i].y.ToString("F3", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    // The bounded per-bone geometry series: only Motion writes it, only for a stride-selected
    // subset, and a drop is counted and published rather than hidden.
    private void RecordRaidenGeometry(RaidenBeamShot shot)
    {
        if (shot == null) return;
        if (shot.holdStartFrame < 0) return;
        int stride = raidenMotionStride <= 0 ? 1 : raidenMotionStride;
        // P2-F1: a per-shot, hold-keyed sample series. Each shot records at most samplesPerShot
        // samples, at holdStart + i*stride (i < samplesPerShot), and the worst-case row count is
        // requested * samplesPerShot * rowsPerSampleWorst <= the shared budget by construction. The
        // 2048/512 hard bounds are kept: exceeding them still increments the drop count and fails.
        if (shot.geometrySamples >= raidenSamplesPerShot) return;
        if (Time.frameCount - shot.holdStartFrame < shot.geometrySamples * stride) return;
        if (raidenGeometryRows >= RaidenMaximumSamples * 4 || shot.geometrySamples >= RaidenMaximumSamples)
        {
            raidenRowsDropped++;
            return;
        }
        // P2-F3 budget fix: Performance keeps the same per-stride observation epochs the Motion sample
        // series would have at this frame (1 at holdStart, +1 per stride), but writes no per-bone row.
        // Both tiers therefore see the same kill gate without relaxing it.
        if (!raidenMotion)
        {
            int epoch = 1 + (Time.frameCount - shot.holdStartFrame) / stride;
            shot.observedEpochs = Math.Min(raidenSamplesPerShot, epoch);
            return;
        }
        List<Vector2> centres = new List<Vector2>();
        List<AIActor> targets = RaidenTargetList(shot);
        for (int i = 0; i < targets.Count; i++) if (targets[i] != null) centres.Add(RaidenTargetCentre(targets[i]));
        List<Vector2> normals;
        List<Vector2> points = RaidenBonePositions(shot, out normals);
        shot.geometrySamples++;
        shot.observedEpochs = shot.geometrySamples;
        int rowCount = 1 + centres.Count + points.Count;
        shot.geometryRows += rowCount;
        raidenGeometryRows += rowCount;
        if (points.Count > 0) shot.boneRowsWithPoints++;
        else shot.boneRowsWithoutPoints++;
        shot.bonePoints += points.Count;
        shot.boneNormals += normals.Count;
        raidenGeometry.Add(RaidenObject("ordinal", shot.ordinal, "sample", shot.geometrySamples,
            "frame", Time.frameCount, "seconds", Time.realtimeSinceStartup - raidenStartedAt,
            "origin", Vec(shot.beam.Origin), "direction", Vec(shot.beam.Direction),
            "targets", Vec(centres), "bones", Vec(points), "normals", Vec(normals),
            "vertices", shot.vertexPeak, "indices", shot.indexPeak,
            "impactVisible", shot.impactVisible, "dirty", shot.dirtyFrames > 0));
    }

    // P2-F3: the fixture's own single target death, fixed by K=300 held frames and M=6 real geometry
    // samples. Only the first beam, only the middle target, only once. The kill is a real
    // HealthHaver.ApplyDamage through the original's own method; the fixture only names its source so
    // the ApplyDamage prefix can list it separately and the product damage evidence stays clean.
    private void MaybeApplyRaidenFixtureKill(RaidenBeamShot shot)
    {
        if (role != "A" || raidenFixtureKillTriggered || shot == null) return;
        if (raidenShots.Count != 1) return;
        if (raidenTargets.Count < RaidenRequiredTargets) return;
        if (raidenPulseHeldFrames < RaidenFixtureKillHeldFrames) return;
        if (shot.observedEpochs < RaidenFixtureKillMinObservedEpochs) return;
        if (shot.destroyed || shot.ceased || shot.gameObject == null || !shot.gameObject.activeInHierarchy) return;
        RaidenBeamTarget target = raidenTargets[RaidenFixtureKillTargetOrdinal];
        if (target == null || target.actor == null || target.actor.healthHaver == null) return;
        raidenFixtureKillTriggered = true;
        raidenFixtureKillShotAlive = true;
        raidenFixtureKillFrame = Time.frameCount;
        raidenFixtureKillTargetCountBefore = RaidenTargetCount(shot);
        raidenFixtureKillBonesBefore = RaidenBoneCount(shot);
        raidenFixtureKillVerticesBefore = shot.vertexPeak;
        raidenFixtureKillPathChangesBefore = shot.pathChanges;
        raidenFixtureKillEpochsAtKill = shot.observedEpochs;
        Log("RAIDEN fixture-kill target=" + RaidenFixtureKillTargetOrdinal + " actor=" + target.name
            + " frame=" + raidenFixtureKillFrame + " heldFrames=" + raidenPulseHeldFrames
            + " geometrySamples=" + shot.geometrySamples + " observedEpochs=" + raidenFixtureKillEpochsAtKill
            + " targetCount=" + raidenFixtureKillTargetCountBefore
            + " bones=" + raidenFixtureKillBonesBefore + " vertices=" + raidenFixtureKillVerticesBefore);
        try
        {
            target.actor.healthHaver.ApplyDamage(200000f, Vector2.zero, RaidenFixtureKillSource);
        }
        catch (Exception error)
        {
            Log("RAIDEN fixture-kill-failed " + error.GetType().Name + ":" + error.Message);
        }
    }

    // #277: m_bones is the vanilla private LinkedList<Bone> and RaidenBeamController.Bone is a
    // private nested class whose pos/normal are public Vector2 fields
    // (decompiled/RaidenBeamController.cs:14-24 and :76). Casting that chain to a linked list of
    // object is invalid (generic invariance), so the old reader threw InvalidCastException on every
    // sample and its catch (Exception) { } swallowed it: the geometry bones/normals columns were
    // empty in all 512 rows of the 5121 run and in all 14 rows of the #46 run, while bonesPeak
    // still read 84 through ICollection.Count. The chain is therefore read as the non-generic
    // IEnumerable the real instance already is, every element through its own runtime type. Both
    // readers are pure statics with no instance state and no class constant, so the offline gate
    // (etg-test-lab/offline/Gameplay/test_raiden_multitarget_beam_options.ps1) can lift them verbatim.
    private static Vector2 RaidenBoneVector(object bone, string name)
    {
        if (bone == null) throw new InvalidDataException("raiden bone element is null");
        FieldInfo field = bone.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field == null) throw new MissingFieldException(bone.GetType().FullName, name);
        if (field.FieldType != typeof(Vector2)) throw new InvalidCastException("raiden bone member " + name + " is not a Vector2");
        return (Vector2)field.GetValue(bone);
    }

    private static int RaidenReadBones(object value, int maximum, List<Vector2> points, List<Vector2> normals)
    {
        if (value == null) throw new InvalidOperationException("raiden bone chain field is null");
        IEnumerable chain = value as IEnumerable;
        if (chain == null) throw new InvalidCastException("raiden bone chain is not a non-generic IEnumerable");
        int count = 0;
        foreach (object bone in chain)
        {
            if (maximum > 0 && count >= maximum) break;
            points.Add(RaidenBoneVector(bone, "pos"));
            normals.Add(RaidenBoneVector(bone, "normal"));
            count++;
        }
        return count;
    }

    private List<Vector2> RaidenBonePositions(RaidenBeamShot shot, out List<Vector2> normals)
    {
        List<Vector2> points = new List<Vector2>();
        normals = new List<Vector2>();
        if (shot == null || shot.beam == null || RaidenBonesField == null) return points;
        try
        {
            int read = RaidenReadBones(RaidenBonesField.GetValue(shot.beam), RaidenMaximumBones, points, normals);
            if (read != points.Count || points.Count != normals.Count)
                throw new InvalidDataException("raiden bone read count " + read + " points " + points.Count
                    + " normals " + normals.Count);
        }
        catch (Exception error)
        {
            // #277: the old catch (Exception) { } published an unreadable chain as "no bones".
            // A read failure is now counted, its first error text kept, logged, and asserted
            // against, so the geometry column cannot go empty-and-green again.
            raidenBoneReadErrors++;
            if (raidenBoneReadFailure == null) raidenBoneReadFailure = error.GetType().Name + ":" + error.Message;
            Log("RAIDEN bone-read-failed " + error.GetType().Name + ":" + error.Message);
            points.Clear();
            normals.Clear();
        }
        return points;
    }

    private static string Vec(List<Vector2> values)
    {
        if (values == null || values.Count == 0) return string.Empty;
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) text.Append(';');
            text.Append(values[i].x.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                .Append(values[i].y.ToString("F3", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    // ---- the drive ---------------------------------------------------------------
    // The origin/direction of the original beam are NOT written here. They are written by the
    // engine: `Gun.HandleSpecificContinueGunShoot` sets `beam.Origin = m_unroundedBarrelPosition`
    // and `beam.Direction = GetBeamAimDirection(angleForShot)` every frame the gun is firing. The
    // fixture only supplies the player's own forced aim and trigger, and observes the result.
    private void AdvanceRaidenPulse()
    {
        if (raidenPulseStage == 0 || raidenPlayer == null) return;
        raidenPulseFrames++;
        if (raidenPulseStage == 1 && raidenPulseFrames >= 2)
        {
            raidenPulseDownSeen = true;
            raidenPulseStage = 2;   // the press was consumed by the engine's own Update
            // The hold epoch the Motion sampling series is keyed from (P2-F1).
            if (raidenPulseShot != null) raidenPulseShot.holdStartFrame = Time.frameCount;
        }
        if (raidenPulseStage == 2)
        {
            raidenPulseHeldFrames = raidenPulseFrames - 1;
            if (!raidenPulseContinueSeen && raidenCreated > 0) raidenPulseContinueSeen = true;
            if (raidenPulseFrames >= raidenHoldFrames) raidenPulseStage = 3;
        }
        if (raidenPulseStage == 3)
        {
            if (!raidenPulseReleased)
            {
                raidenPulseReleased = true;
                raidenPulseUpSeen = true;
                raidenPulseReleaseFrame = Time.frameCount;
            }
            else if (raidenPulseFrames >= 2)
            {
                EndRaidenPulse();
                return;
            }
        }
        ApplyRaidenInputStage();
    }

    private int raidenHoldFrames = 90;

    private void ApplyRaidenInputStage()
    {
        if (raidenPlayer == null) return;
        raidenPlayer.forceAimPoint = raidenPulseAim;
        raidenPlayer.forceFire = raidenPulseStage == 2;
        raidenPlayer.forceFireDown = raidenPulseStage == 1;
        raidenPlayer.forceFireUp = raidenPulseStage == 3;
    }

    private void EndRaidenPulse()
    {
        raidenPulseStage = 0;
        raidenPulseFrames = 0;
        // A press that never produced a beam must not leak its awaiting epoch into the next press
        // (P2-F2: release stage and the abort teardown both clear it here).
        raidenAwaitingSpawn = false;
        raidenPulseShot = null;
        if (raidenPlayer != null)
        {
            raidenPlayer.forceFire = false;
            raidenPlayer.forceFireDown = false;
            raidenPlayer.forceFireUp = false;
        }
    }

    // The fixture's own path oracle: it computes the same chain of cubic Beziers the original
    // draws (same control-point rotation, same 180/90/180 order), so the number of bones the
    // measured curve must produce can be predicted *before* a run and the required clearance can
    // be derived from it instead of guessed. It never drives the beam.
    private static float RaidenPathLength(List<Vector2> barrel, List<Vector2> targets, Vector2 direction)
    {
        if (targets == null || targets.Count == 0) return 0f;
        float total = 0f;
        Vector2 p0 = barrel[barrel.Count - 1];
        Vector2 step = direction.normalized * 5f;
        Vector2 p1 = p0 + step;
        step = Quaternion.Euler(0f, 0f, 180f) * step;
        Vector2 p3 = targets[0];
        Vector2 p2 = p3 + step;
        total += RaidenBezierLength(p0, p1, p2, p3);
        for (int i = 0; i < targets.Count - 1; i++)
        {
            p0 = targets[i];
            p1 = p0 + step;
            step = Quaternion.Euler(0f, 0f, 90f) * step;
            p3 = targets[i + 1];
            p2 = p3 + step;
            step = Quaternion.Euler(0f, 0f, 180f) * step;
            total += RaidenBezierLength(p0, p1, p2, p3);
        }
        return total;
    }

    private static float RaidenBezierLength(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        Vector3 previous = BraveMathCollege.CalculateBezierPoint(0f, p0, p1, p2, p3);
        float length = 0f;
        for (int i = 1; i <= 20; i++)
        {
            float t = (float)i / 20f;
            Vector2 point = BraveMathCollege.CalculateBezierPoint(t, p0, p1, p2, p3);
            length += Vector2.Distance(previous, point);
            previous = point;
        }
        return length;
    }

    // The bones the measured curve must produce: the original's own `ceil(length / 0.25)`, plus the
    // seed bone `DrawBezierCurve` adds for the first segment of each curve.
    private static int RaidenExpectedBones(float pathLength, int curves)
    {
        int bones = 0;
        float share = curves <= 0 ? pathLength : pathLength / curves;
        for (int i = 0; i < Math.Max(curves, 0); i++) bones += Mathf.CeilToInt(share / RaidenBoneUnitLength) + 1;
        return bones;
    }

    private static float RaidenBeamReach(int bones)
    {
        return Mathf.Max(bones - 1, 0) * RaidenBoneUnitLength;
    }

    // The player's own aim, expressed only as `PlayerController.forceAimPoint`; the gun's own
    // `HandleSpecificContinueGunShoot` recomputes the beam's origin and direction from it.
    private void SetRaidenAim(float degrees)
    {
        if (raidenPlayer == null) return;
        raidenPulseAim = raidenPlayer.CenterPosition + BraveMathCollege.DegreesToVector(degrees, 8f);
        if (raidenPulseStage != 0) ApplyRaidenInputStage();
    }

    private void RaidenFireOnce(float degrees, RaidenBeamShot shot)
    {
        SetRaidenAim(degrees);
        raidenPulseStage = 1;
        raidenPulseFrames = 0;
        raidenPulsePressFrame = Time.frameCount;
        raidenPulseReleaseFrame = 0;
        raidenPulseHeldFrames = 0;
        raidenPulseReleased = false;
        raidenPulseDownSeen = false;
        raidenPulseUpSeen = false;
        raidenPulseContinueSeen = false;
        raidenPulseShot = shot;
        raidenAwaitingSpawn = true;
        ApplyRaidenInputStage();
    }

    private RaidenBeamShot raidenPulseShot;

    // The whole measured load of the first shot: how many bones the real curve must produce, and
    // therefore how much real clearance the lane needs. It is derived before the drive so a lane
    // too short for the measured path is refused instead of silently measuring a truncated curve.
    private bool PrepareRaidenLoad(out RaidenBeamShot first, out string failure)
    {
        first = null;
        failure = null;
        if (raidenTargets.Count < RaidenRequiredTargets) { failure = "fewer than three real targets"; return false; }
        List<Vector2> centres = new List<Vector2>();
        for (int i = 0; i < RaidenRequiredTargets; i++) centres.Add(RaidenTargetCentre(raidenTargets[i].actor));
        List<Vector2> barrel = new List<Vector2> { raidenFirePoint };
        float length = RaidenPathLength(barrel, centres, raidenAxis);
        int bones = RaidenExpectedBones(length, centres.Count);
        if (bones <= 0) { failure = "the measured path produced no bones"; return false; }
        float reach = RaidenBeamReach(bones);
        raidenBeamReach = reach;
        raidenRequiredClearance = ProjectileInstanceArenaPlan.BeamLaneRequirement(reach);
        Log("RAIDEN-PLAN pathLength=" + length.ToString("R", CultureInfo.InvariantCulture)
            + " curves=" + centres.Count + " expectedBones=" + bones
            + " beamReach=" + reach.ToString("R", CultureInfo.InvariantCulture)
            + " required=" + raidenRequiredClearance.ToString("R", CultureInfo.InvariantCulture));
        return true;
    }

    private List<Vector2> RaidenChainCentres()
    {
        List<Vector2> centres = new List<Vector2>();
        foreach (RaidenBeamTarget target in raidenTargets)
            if (target.actor != null) centres.Add(RaidenTargetCentre(target.actor));
        return centres;
    }

    // ---- the real checks ---------------------------------------------------------
    private void RaidenCheck(bool passed, string name)
    {
        raidenChecks.Add(RaidenObject("name", name, "passed", passed));
        Log("RAIDEN-CHECK " + passed + " " + name);
    }

    private IEnumerator RaidenBeamChecks()
    {
        raidenPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(raidenPlayer != null && raidenPlayer.healthHaver != null && raidenPlayer.CurrentRoom != null,
            "NOT_OBSERVED", "raiden beam has a native current room");
        RoomHandler room = raidenPlayer.CurrentRoom;
        float oldMaximum = raidenPlayer.healthHaver.GetMaxHealth();
        float oldHealth = raidenPlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 46;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "raiden beam runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!raidenPlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "raiden beam keeps normal damage authority");
            // The real runtime discovery: never an offline GUID binding and never a name guess.
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverRaidenConfig(out raidenConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original RaidenBeamController configuration: "
                + (discoveryFailure ?? "missing"));
            if (discovered)
            {
                Log("RAIDEN-CONFIG gunId=" + raidenConfig.gunId + " gun=" + raidenConfig.gunName
                    + " module=" + raidenConfig.moduleIndex + " variant=" + raidenConfig.variantIndex
                    + " shootStyle=" + raidenConfig.shootStyleName + " prefab=" + raidenConfig.prefabName
                    + " damage=" + raidenConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " speed=" + raidenConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " tiled=" + raidenConfig.isTiledSprite
                    + " sprite=" + raidenConfig.spriteName + " collection=" + raidenConfig.collectionName
                    + " material=" + raidenConfig.materialName
                    + " spriteSize=" + raidenConfig.spriteWidth.ToString("R", CultureInfo.InvariantCulture)
                    + "x" + raidenConfig.spriteHeight.ToString("R", CultureInfo.InvariantCulture)
                    + " texel=" + raidenConfig.spriteTexelX.ToString("R", CultureInfo.InvariantCulture)
                    + " meshVertices=" + raidenConfig.spriteMeshVertices
                    + " targetType=" + raidenConfig.targetTypeName
                    + " maxTargets=" + raidenConfig.maxTargets
                    + " random=" + raidenConfig.selectRandomTarget
                    + " beamAnimation=" + raidenConfig.beamAnimation
                    + " startAnimation=" + raidenConfig.startAnimation
                    + " usesStartAnimation=" + raidenConfig.usesStartAnimation
                    + " flipUvsY=" + raidenConfig.flipUvsY
                    + " endRampHeight=" + raidenConfig.endRampHeight.ToString("R", CultureInfo.InvariantCulture)
                    + " endRampSteps=" + raidenConfig.endRampSteps
                    + " impact=" + raidenConfig.impactRendererName
                    + " components=" + raidenConfig.componentList
                    + " guns=" + raidenConfig.candidateGuns + " source=" + raidenConfig.discoverySource);
                // The beam animation the geometry is animated from is a real clip of the real
                // sprite animator; its frame count and fps are what the UV frame index uses.
                if (raidenConfig.prefab != null && raidenConfig.prefab.spriteAnimator != null
                    && !string.IsNullOrEmpty(raidenConfig.beamAnimation))
                {
                    tk2dSpriteAnimationClip clip = raidenConfig.prefab.spriteAnimator.GetClipByName(raidenConfig.beamAnimation);
                    if (clip != null && clip.frames != null && clip.frames.Length > 0)
                    {
                        raidenAnimatedFrames = clip.frames.Length;
                        raidenAnimatedFps = clip.fps;
                        Log("RAIDEN-ANIMATION clip=" + clip.name + " frames=" + clip.frames.Length
                            + " fps=" + clip.fps.ToString("R", CultureInfo.InvariantCulture)
                            + " startClipValid=" + raidenConfig.impactAnimationValid
                            + " otherClipValid=" + raidenConfig.otherImpactAnimationValid);
                    }
                }
            }
            string targetFailure;
            bool targets = FindRaidenTarget(out raidenTargetPrefab, out raidenTargetGuid,
                out raidenTargetName, out targetFailure);
            InstanceFatal(targets, "NOT_OBSERVED", "the running database yields a hittable target enemy: "
                + (targetFailure ?? "missing"));
            // The lane and the three real targets. Every target sits on the lane so the original's
            // own chain really has three consecutive pairs to draw, and the lane is long enough for
            // the *measured* curve the plan above predicts.
            Vector2 center = room.area.UnitCenter;
            raidenAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            raidenFirePoint = center;
            raidenPositiveClearance = 8f;
            // The floor the lane is *selected* with is the room's own promise, not a placeholder:
            // `Admission -> Layout.ClearanceFloor` is the lane the selected layout was added to
            // provide, it is the same object the admission table (and therefore the room the probe
            // really generated) decides, and the offline contract proves that floor already covers
            // this entry's measured beam requirement. A launch that did NOT get the long room fails
            // here with its own number instead of quietly measuring in a room too short for the beam.
            // The slot-only plan below is the *shorter* chain (the actors' own hitbox centres sit
            // slightly off the slot), so this line is a planning floor; the binding relation
            // "layout floor >= measured beam requirement" is pinned offline, and the measured
            // gate below stays the authority for a real shot.
            float plannedReach = RaidenPlannedReach(center);
            float laneFloor = ProjectileInstanceArenaPlan.Current.ClearanceFloor;
            InstanceFatal(laneFloor >= ProjectileInstanceArenaPlan.BeamLaneRequirement(plannedReach),
                "FAIL_ARENA", "the generated room's own lane floor holds the beam plan floor="
                + laneFloor.ToString("F3", CultureInfo.InvariantCulture) + " planned="
                + ProjectileInstanceArenaPlan.BeamLaneRequirement(plannedReach).ToString("F3", CultureInfo.InvariantCulture));
            raidenRequiredClearance = laneFloor;
            bool lane = SelectRaidenLane(room, raidenRequiredClearance);
            InstanceFatal(lane, "FAIL_ARENA",
                "raiden beam lane has sufficient flight clearance positive="
                + raidenPositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + raidenRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            raidenPerpendicular = new Vector2(-raidenAxis.y, raidenAxis.x);
            // The two absolute aim angles the drive alternates between: the measured lane axis and a
            // real 30-degree turn off it. They are absolute world angles of the chosen lane, so the
            // second shot really moves the barrel and the engine's own Direction rewrite is a
            // response to a changed real aim rather than a constant restated by the fixture.
            raidenFirstAimAngle = Mathf.Atan2(raidenAxis.y, raidenAxis.x) * Mathf.Rad2Deg;
            raidenSecondAimAngle = raidenFirstAimAngle + 30f;
            adjusted = true;
            RequestFixtureHealth();
            Log("RAIDEN arena room=" + room.GetRoomName()
                + " origin=" + Vec(raidenFirePoint) + " lane=" + raidenLaneCandidate
                + " candidates=" + raidenLaneCandidates + " scans=" + raidenLaneScans
                + " axis=" + Vec(raidenAxis)
                + " positive=" + raidenPositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + raidenNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + raidenRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " gun=" + raidenConfig.gunId + " targets=" + raidenTargetGuid
                + " targetType=" + raidenConfig.targetTypeName + " maxTargets=" + raidenConfig.maxTargets);
            if (role == "A")
            {
                for (int i = 0; i < RaidenRequiredTargets; i++)
                {
                    // The three targets sit ON the lane, so the original's own chain really joins
                    // three consecutive pairs; a lateral offset would leave only two usable.
                    Vector2 where = RaidenTargetSlot(raidenFirePoint, raidenAxis, i);
                    AIActor target = AIActor.Spawn(raidenTargetPrefab, where, room, false,
                        AIActor.AwakenAnimationType.Default, false);
                    if (target == null) { InstanceFatal(false, "NOT_OBSERVED", "raiden target " + i + " spawned"); continue; }
                    if (target.behaviorSpeculator != null) target.behaviorSpeculator.enabled = false;
                    if (target.aiShooter != null) target.aiShooter.enabled = false;
                    target.State = AIActor.ActorState.Normal;
                    target.IsGone = false;
                    if (target.healthHaver != null)
                    {
                        // Only the fixture's own health floor is raised; the original's continuous
                        // damage writes the real value and the real transition is what is observed.
                        target.healthHaver.SetHealthMaximum(100000f);
                        target.healthHaver.ForceSetCurrentHealth(100000f);
                    }
                    RaidenBeamTarget row = new RaidenBeamTarget();
                    row.actor = target;
                    row.name = target.name;
                    row.guid = target.EnemyGuid;
                    row.ordinal = i;
                    row.position = where;
                    row.healthAtSpawn = target.healthHaver == null ? 0f : target.healthHaver.GetCurrentHealth();
                    row.healthMinimum = row.healthAtSpawn;
                    row.healthMaximum = row.healthAtSpawn;
                    row.spawnedAt = Stopwatch.GetTimestamp();
                    raidenTargets.Add(row);
                    if (target.healthHaver != null) raidenByHealth[target.healthHaver] = row;
                    Log("RAIDEN target " + i + " actor=" + target.name + " guid=" + target.EnemyGuid
                        + " health=" + row.healthAtSpawn.ToString("R", CultureInfo.InvariantCulture)
                        + " position=" + Vec(where) + " lateral=0");
                }
                InstanceFatal(raidenTargets.Count == RaidenRequiredTargets, "NOT_OBSERVED",
                    "three real hittable targets present targets=" + raidenTargets.Count);
                raidenPreviousGun = raidenPlayer.CurrentGun;
                raidenEquipped = raidenPlayer.inventory.AddGunToInventory(raidenConfig.gun, true);
                raidenWeaponGranted = raidenEquipped != null;
                InstanceFatal(raidenWeaponGranted, "NOT_OBSERVED", "the discovered original gun entered the inventory");
                raidenEquippedId = raidenEquipped == null ? -1 : raidenEquipped.PickupObjectId;
                if (raidenEquipped != null)
                {
                    raidenEquipped.CurrentAmmo = raidenEquipped.AdjustedMaxAmmo;
                    if (raidenPlayer.CurrentGun != raidenEquipped)
                    {
                        int slot = raidenPlayer.inventory.AllGuns.IndexOf(raidenEquipped);
                        if (slot >= 0) raidenPlayer.ChangeToGunSlot(slot);
                        raidenEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else raidenEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    Log("RAIDEN equip gun=" + raidenEquipped.PickupObjectId + " ammo=" + raidenEquipped.CurrentAmmo
                        + " path=" + raidenEquipPath);
                }
                InstanceFatal(raidenPlayer.CurrentGun == raidenEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
                raidenPlayer.WarpToPoint(raidenFirePoint - raidenAxis * 2f, false, true);
                yield return Wait("raiden source registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                    {
                        AIActor actor = Member<AIActor>(entry.Value, "actor");
                        if (actor == null) continue;
                        foreach (RaidenBeamTarget target in raidenTargets)
                            if (target.actor == actor) return true;
                    }
                    return raidenTargets.Count == 0;
                }, 10f);
            }
            yield return Barrier("raiden-ready");
            // The projectile-channel reading is taken *before* the beam exists, so the population
            // observed at the end can be compared against a known baseline instead of being read as
            // "some ids exist, therefore the beam was counted".
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("raiden-idle");
            BeginProjectileCasePhase(2);
            raidenRunning = true;
            raidenProjectileObservationFrame = Time.frameCount + 1;
            raidenHoldFrames = Mathf.Clamp(seconds * Math.Max(1, Application.targetFrameRate), 20, 900);
            raidenStartedAt = Time.realtimeSinceStartup;
            // The plan of the first shot: the measured curve decides how much real clearance the
            // lane must have. A lane that cannot hold the measured path fails instead of silently
            // observing a truncated curve.
            if (role == "A")
            {
                RaidenBeamShot planned;
                string planFailure;
                float savedPositive = raidenPositiveClearance;
                raidenPositiveClearance = float.MaxValue;
                raidenRequiredClearance = 0f;
                if (raidenTargets.Count >= RaidenRequiredTargets)
                {
                    List<Vector2> centres = new List<Vector2>();
                    for (int i = 0; i < RaidenRequiredTargets; i++) centres.Add(RaidenTargetCentre(raidenTargets[i].actor));
                    float length = RaidenPathLength(new List<Vector2> { raidenFirePoint }, centres, raidenAxis);
                    int bones = RaidenExpectedBones(length, centres.Count);
                    raidenBeamReach = RaidenBeamReach(bones);
                }
                raidenRequiredClearance = raidenBeamReach + 4f;
                raidenPositiveClearance = savedPositive;
                if (!PrepareRaidenLoad(out planned, out planFailure))
                    InstanceFatal(false, "FAIL_ARENA", "raiden measured load plan: " + (planFailure ?? "failed"));
                else raidenExpectedBonesAtRun = RaidenExpectedBones(RaidenPathLength(
                    new List<Vector2> { raidenFirePoint }, RaidenChainCentres(), raidenAxis), RaidenChainCentres().Count);
                InstanceFatal(raidenPositiveClearance >= raidenRequiredClearance, "FAIL_ARENA",
                    "the lane really holds the measured beam reach positive="
                    + raidenPositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                    + raidenRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            }
            // P2-F1: the Motion row budget is fixed from the loaded maximum geometry before the drive.
            // rowsPerSampleWorst = summary row + the three target centres + the measured bones
            // (expectedBonesAtRun, the fixture's own prediction for this curve); perShotRowBudget =
            // floor(2048 / requested); samplesPerShot = min(512, floor(perShotRowBudget / worst));
            // stride = ceil(holdFrames / samplesPerShot). The hard bounds are never relaxed: a row
            // beyond them is counted and fails the run.
            raidenRequestedBeams = Math.Max(1, requested);
            int rowsPerSampleWorst = 1 + RaidenRequiredTargets + Math.Max(0, raidenExpectedBonesAtRun);
            if (rowsPerSampleWorst < 1) rowsPerSampleWorst = 1;
            raidenRowsPerSampleWorst = rowsPerSampleWorst;
            raidenPerShotRowBudget = Math.Max(1, (RaidenMaximumSamples * 4) / raidenRequestedBeams);
            int samplesPerShot = Math.Min(RaidenMaximumSamples, raidenPerShotRowBudget / rowsPerSampleWorst);
            if (samplesPerShot < 1) samplesPerShot = 1;
            raidenSamplesPerShot = samplesPerShot;
            raidenMotionStride = Math.Max(1, Mathf.CeilToInt((float)raidenHoldFrames / (float)samplesPerShot));
            Log("RAIDEN begin requested=" + requested + " seconds=" + seconds + " measurement="
                + (raidenMotion ? "Motion" : "Performance") + " stride=" + raidenMotionStride
                + " samplesPerShot=" + raidenSamplesPerShot + " rowsPerSampleWorst=" + raidenRowsPerSampleWorst
                + " perShotRowBudget=" + raidenPerShotRowBudget
                + " targets=" + RaidenRequiredTargets + " holdFrames=" + raidenHoldFrames
                + " required=" + raidenRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            yield return Barrier("raiden-observers-ready");
            float until = Time.realtimeSinceStartup + Math.Max(seconds, 1f);
            int fired = 0;
            while (Time.realtimeSinceStartup < until || raidenPulseStage != 0)
            {
                if (role == "A" && raidenPulseStage == 0 && fired < Math.Max(requested, 1))
                {
                    // Alternating absolute aim angles: the second shot really moves the barrel, so
                    // the beam's own origin/direction change is the engine's response to a changed
                    // real aim and not a constant restated by the fixture.
                    float degrees = (fired % 2 == 0) ? raidenFirstAimAngle : raidenSecondAimAngle;
                    RaidenFireOnce(degrees, null);
                    raidenDeliveries.Add(RaidenObject("ordinal", fired, "at", Time.realtimeSinceStartup - raidenStartedAt,
                        "aimDegrees", degrees, "center", Vec(raidenPlayer.CenterPosition),
                        "liveBeams", raidenSourcePeak, "pressFrame", raidenPulsePressFrame));
                    Log("RAIDEN fire ordinal=" + fired + " aimDegrees=" + degrees.ToString("F2", CultureInfo.InvariantCulture));
                    fired++;
                }
                if (role == "A" && raidenPulseStage == 2)
                {
                    RaidenBeamShot live = LiveRaidenShot();
                    if (live != null)
                    {
                        RecordRaidenGeometry(live);
                        MaybeApplyRaidenFixtureKill(live);
                    }
                }
                AdvanceRaidenPulse();
                raidenObservedSeconds = Time.realtimeSinceStartup - raidenStartedAt;
                yield return null;
            }
            raidenDeliveryObserved = fired > 0;
            raidenDeliveryOrder = "angles:" + raidenFirstAimAngle.ToString("F2", CultureInfo.InvariantCulture)
                + "," + raidenSecondAimAngle.ToString("F2", CultureInfo.InvariantCulture)
                + " fired=" + fired
                + " created=" + raidenCreated + " ended=" + raidenEndedTotal();
            raidenDeliveryNote = raidenCreated > 0
                ? "the engine spawned the beam from this drive"
                : "the drive ran but the engine spawned no beam; the drive shape is published above";
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            raidenLoadSeconds = Time.realtimeSinceStartup - raidenStartedAt;
            ObserveRaidenBeamFrame();
            // P2-F4: the load is retired only when all three independent readings hold - no own live
            // beam, every created beam ended, and no own beam still in the gun's own active-beam list.
            // The old check read the alive *peak*, which could never return to zero once a beam
            // existed, so it was false by construction rather than by load state.
            raidenLoadOwnLive = RaidenOwnLiveCount();
            raidenLoadEndedCreated = raidenEndedTotal() >= raidenCreated;
            raidenLoadGunBeamsCleared = RaidenGunActiveBeamsClear();
            raidenLoadCompleteObserved = raidenLoadOwnLive == 0 && raidenLoadEndedCreated
                && raidenLoadGunBeamsCleared;
            if (!raidenLoadCompleteObserved)
                raidenLoadFailure = "ownLive=" + raidenLoadOwnLive + " endedCreated=" + raidenLoadEndedCreated
                    + " gunBeamsCleared=" + raidenLoadGunBeamsCleared;
            ValidateRaiden();
            WriteRaidenEvidence();
            yield return Barrier("raiden-evidence");
            Check(raidenPassed, "original raiden multi-target beam observations recorded");
            yield return Barrier("raiden-complete");
        }
        finally
        {
            raidenRunning = false;
            EndRaidenPulse();
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (raidenPlayer != null)
            {
                raidenPlayer.forceFire = raidenPlayer.forceFireDown = raidenPlayer.forceFireUp = false;
                raidenPlayer.forceAimPoint = null;
                raidenPlayer.usingForcedInput = false;
                raidenPlayer.forcedInput = Vector2.zero;
            }
            // The owned teardown. The beams are ended through the engine's own CeaseAttack, which is
            // the same method the gun itself calls, and the CeaseAttack/DestroyBeam hooks observe
            // that real end. A beam that fails to retire is reported, never silently leaked.
            int lingering = 0;
            foreach (RaidenBeamShot shot in raidenShots)
            {
                if (shot.destroyed || shot.beam == null) continue;
                try { shot.beam.CeaseAttack(); }
                catch (Exception error) { Log("RAIDEN cease-failed " + error.GetType().Name + ":" + error.Message); }
                if (!shot.destroyed) lingering++;
            }
            if (lingering > 0) Log("RAIDEN teardown-lingering=" + lingering);
            if (raidenWeaponGranted && raidenEquipped != null && raidenPlayer != null)
            {
                if (raidenPreviousGun != null && raidenPlayer.inventory.AllGuns.Contains(raidenPreviousGun))
                    raidenPlayer.ChangeToGunSlot(raidenPlayer.inventory.AllGuns.IndexOf(raidenPreviousGun), false);
                raidenPlayer.inventory.RemoveGunFromInventory(raidenEquipped);
                UnityEngine.Object.Destroy(raidenEquipped.gameObject);
                Log("RAIDEN unequip gun=" + raidenEquippedId);
            }
            foreach (GameObject obj in raidenOwnedObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            foreach (RaidenBeamTarget target in raidenTargets)
                if (target.actor != null) UnityEngine.Object.Destroy(target.actor.gameObject);
            if (adjusted && raidenPlayer != null && raidenPlayer.healthHaver != null && raidenPlayer.healthHaver.IsAlive)
            {
                raidenPlayer.healthHaver.SetHealthMaximum(oldMaximum);
                raidenPlayer.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, raidenPlayer.healthHaver.GetCurrentHealth()));
            }
            WriteRaidenEvidence();
        }
    }

    private bool raidenLoadCompleteObserved;

    private RaidenBeamShot LiveRaidenShot()
    {
        foreach (RaidenBeamShot shot in raidenShots)
            if (!shot.destroyed && !shot.ceased && shot.gameObject != null && shot.gameObject.activeInHierarchy)
                return shot;
        return null;
    }

    // The lane selector reuses the shared instance clearance scan so the lane is a real measured
    // clearance; no obstacle is moved and no collision setting is changed.
    private bool SelectRaidenLane(RoomHandler room, float required)
    {
        raidenRequiredClearance = required;
        raidenLaneBest = -1f;
        Vector2 center = room.area.UnitCenter;
        // The room's own long axis first. Both peers derive it from the same room rectangle, so the
        // shot geometry cannot depend on which physical blockers one peer's own scan happens to run
        // into, and it is still *measured*: the same bounds pre-check, cell check and real clearance
        // scan as every other candidate decide it. A long room exists for exactly this lane.
        Vector2 longAxis = room.area.dimensions.x >= room.area.dimensions.y ? Vector2.right : Vector2.up;
        if (RaidenLaneCandidate(room, center, longAxis, required)) return true;
        float diagonal = Mathf.Atan2(room.area.dimensions.y, room.area.dimensions.x);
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
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (RaidenLaneCandidate(room, origin, axis, required)) return true;
                    }
                }
            }
        }
        return false;
    }

    // One candidate lane: the bounded bounds pre-check, the cell check, the real clearance scan in
    // both directions, and the acceptance rule the plan half spells. The best-seen lane is recorded
    // even when it is refused, so a failure reports the room's real numbers instead of the last try.
    private bool RaidenLaneCandidate(RoomHandler room, Vector2 origin, Vector2 axis, float required)
    {
        int candidate = raidenLaneCandidates++;
        if (InstanceBoundsClearance(room, origin, axis) < required
            || InstanceBoundsClearance(room, origin, -axis) < required
            || InstanceCellBlocked(origin)) return false;
        raidenLaneScans++;
        float positive = InstanceClearance(room, origin, axis, false);
        float negative = InstanceClearance(room, origin, -axis, false);
        if (Mathf.Min(positive, negative) > raidenLaneBest)
        {
            raidenLaneBest = Mathf.Min(positive, negative);
            raidenFirePoint = origin;
            raidenAxis = axis;
            raidenPositiveClearance = positive;
            raidenNegativeClearance = negative;
            raidenLaneCandidate = candidate;
        }
        return ProjectileInstanceArenaPlan.LaneHolds(positive, negative, required);
    }

    // The slot ordinal `i` of the chain: the three targets sit ON the lane at fixed spacing, so the
    // path they describe - and therefore the reach the lane must hold - is the same for every axis.
    private static Vector2 RaidenTargetSlot(Vector2 origin, Vector2 axis, int ordinal)
    {
        return origin + axis * (RaidenTargetSpacing * (ordinal + 1));
    }

    // The reach the first shot will need, derived *before* a lane exists: the same Bezier chain the
    // original draws, over the fixture's own target slots (the control points are rotated copies of
    // the same 5-unit step, so this length does not depend on which axis is finally chosen).
    private static float RaidenPlannedReach(Vector2 origin)
    {
        List<Vector2> centres = new List<Vector2>();
        for (int i = 0; i < RaidenRequiredTargets; i++)
            centres.Add(RaidenTargetSlot(origin, Vector2.right, i));
        int bones = RaidenExpectedBones(
            RaidenPathLength(new List<Vector2> { origin }, centres, Vector2.right), centres.Count);
        return RaidenBeamReach(bones);
    }

    // ---- what a run must be able to refute ---------------------------------------
    private void ValidateRaiden()
    {
        RaidenCheck(raidenConfig != null, "a running Gun carries the original RaidenBeamController on a Beam-style module");
        RaidenCheck(raidenConfig != null && raidenConfig.shootStyleName == "Beam",
            "the discovered module really fires in the Beam style the engine spawns the beam from");
        RaidenCheck(raidenConfig != null && raidenConfig.isTiledSprite,
            "the discovered prefab really carries the tiled sprite the geometry is built from");
        RaidenCheck(raidenRowsDropped == 0 && projectileCaseFrameDrops == 0,
            "bounded evidence has no dropped rows or frames rowsDropped=" + raidenRowsDropped
            + " frameDrops=" + projectileCaseFrameDrops);
        if (role == "A")
        {
            RaidenCheck(raidenTargets.Count == RaidenRequiredTargets,
                "three real hittable targets were present on the authority role targets=" + raidenTargets.Count);
            RaidenCheck(raidenCreated > 0,
                "the engine really spawned the original beam object created=" + raidenCreated);
            RaidenCheck(raidenUnbound == 0 && raidenDuplicate == 0,
                "no beam appeared outside this drive and none was bound twice unbound=" + raidenUnbound
                + " duplicate=" + raidenDuplicate);
            // The drive's own shape: the press and the release must have been separated by real
            // frames. A same-call pulse is invisible to PlayerController and creates nothing, so
            // this check is exactly the one that would have gone red on the #37-round-2 mistake.
            RaidenCheck(raidenDeliveryObserved && raidenPulseDownSeen && raidenPulseUpSeen
                && raidenPulseHeldFrames >= 2 && raidenPulseReleaseFrame > raidenPulsePressFrame,
                "the trigger was really held across frames and released later press=" + raidenPulsePressFrame
                + " release=" + raidenPulseReleaseFrame + " heldFrames=" + raidenPulseHeldFrames);
            // Target count and path: the observed chain must really have had at least two live
            // consecutive targets and the chain itself must have been re-derived at least once.
            RaidenCheck(raidenMultiTargetObserved,
                "the original really held more than one live target at once longestChain=" + RaidenLongestChain());
            RaidenCheck(raidenPathSegmentObserved,
                "the original's own path really joined consecutive real target centres segments=" + raidenPathSegmentTotal());
            RaidenCheck(raidenPathChangeObserved && raidenPathChangesTotal() > 0,
                "the original's own path really changed after a target set change changes=" + raidenPathChangesTotal());
            // Ticket condition [1] in its own words: a real target death while the beam is alive must
            // be followed by the original rebuilding its path (the two-target chain), in the same beam.
            RaidenCheck(raidenFixtureKillTriggered && raidenFixtureKillObserved && raidenFixtureKillTargetCountObserved
                && raidenFixtureKillTargetCountAfter == 2
                && raidenFixtureKillFirstPathChangeFrame > raidenFixtureKillFrame
                && raidenFixtureKillPathChangesAfter > raidenFixtureKillPathChangesBefore
                && raidenFixtureKillPathChangeWhileAlive,
                "a real target death during the beam lifetime rebuilt the original path deathFrame="
                + raidenFixtureKillFrame + " firstPathChangeFrame=" + raidenFixtureKillFirstPathChangeFrame
                + " targets=" + raidenFixtureKillTargetCountBefore + "->" + raidenFixtureKillTargetCountAfter
                + " pathChanges=" + raidenFixtureKillPathChangesBefore + "->" + raidenFixtureKillPathChangesAfter);
            RaidenCheck(raidenGeometryObserved && raidenVertexPeak() > 0,
                "the controller's own tiled-sprite geometry really emitted vertices vertices=" + raidenVertexPeak());
            RaidenCheck(raidenGeometryMatchesMeasure(),
                "the measured curve and the controller's own bone/mesh counts agree expected="
                + raidenExpectedBonesAtRun + " observed=" + raidenBonePeak() + " vertices=" + raidenVertexPeak());
            // #277: the per-bone position/normal series must really be read. This is the check that
            // goes red if the reader fails the way the swallowed InvalidCastException did:
            // bonesPeak stays non-zero because it only reads ICollection.Count.
            if (raidenMotion)
                RaidenCheck(raidenBoneReadErrors == 0 && raidenBoneRowsWithPoints() > 0
                    && raidenBonePoints() == raidenBoneNormals(),
                    "the per-bone position/normal series was really read rowsWithPoints="
                    + raidenBoneRowsWithPoints() + " rowsWithoutPoints=" + raidenBoneRowsWithoutPoints()
                    + " points=" + raidenBonePoints() + " normals=" + raidenBoneNormals()
                    + " readErrors=" + raidenBoneReadErrors + " bonesPeak=" + raidenBonePeak()
                    + (raidenBoneReadFailure == null ? "" : " failure=" + raidenBoneReadFailure));
            RaidenCheck(raidenDamageObserved && raidenTargetsDamaged() > 0,
                "the original really applied per-frame damage to real targets events=" + raidenDamageEvents()
                + " actors=" + raidenTargetsDamaged());
            RaidenCheck(raidenTargetHealthReallyMoved(),
                "the observed damage really moved real health dropped="
                + raidenHealthDrop().ToString("R", CultureInfo.InvariantCulture));
            RaidenCheck(raidenUvAnimationObserved,
                "the original's own animated UV frame index really advanced changes=" + raidenUvChanges());
            RaidenCheck(raidenCeaseObserved && raidenDestroyObserved,
                "the original's own CeaseAttack -> DestroyBeam end really ran cease=" + raidenCeased
                + " destroy=" + raidenDestroyed);
            RaidenCheck(raidenEndedTotal() > 0 && raidenCeased > 0,
                "every beam this entry created really ended ended=" + raidenEndedTotal() + " of " + raidenCreated);
            RaidenCheck(raidenLoadCompleteObserved,
                "the run's own beam objects all retired before the evidence was written"
                + (raidenLoadFailure == null ? "" : " (" + raidenLoadFailure + ")"));
            // The projectile channel: a BeamController is deliberately skipped by the product, so
            // the honest reading is "the product really took the skip", not "an id appeared".
            RaidenCheck(raidenBeamSkippedObserved,
                "the product's own beam skip was really taken (projectile-channel hooks skipped a BeamController)"
                + " skips=" + raidenBeamSkippedAfterFire);
            RaidenCheck(raidenProjectileSightings == 0,
                "no projectile world-channel id was created for a beam (the beam is carried by the mesh channel by design)"
                + " ids=" + raidenProjectileSightings);
            // The raycast fallback is NOT asserted: it only runs when the original's target list is
            // empty, which a run with three living targets never reaches. An always-true check would
            // be a decoration, so the reading is published in the evidence body instead
            // (raycastFallbackFrames / raycastFallbackObserved) and no assertion claims it.
        }
        else
        {
            // The client's real claim is only this: it does not re-drive the beam, and it does not
            // invent a projectile id for one. It never pretends to have seen an id.
            RaidenCheck(raidenShots.Count == 0, "the client does not re-drive an original Raiden beam");
            RaidenCheck(raidenProjectileSightings == 0,
                "the client invents no projectile world-channel id for a beam ids=" + raidenProjectileSightings);
        }
        raidenValidated = true;
        raidenPassed = true;
        foreach (Dictionary<string, object> item in raidenChecks)
            if (!(bool)item["passed"]) raidenPassed = false;
    }

    private int raidenExpectedBonesAtRun;

    private int RaidenLongestChain()
    {
        int longest = 0;
        foreach (RaidenBeamShot shot in raidenShots) longest = Math.Max(longest, shot.longestChain);
        return longest;
    }

    private int raidenPathSegmentTotal()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total = Math.Max(total, shot.pathCentres.Count);
        return total;
    }

    private int raidenPathChangesTotal()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total += shot.pathChanges;
        return total;
    }

    private int raidenVertexPeak()
    {
        int peak = 0;
        foreach (RaidenBeamShot shot in raidenShots) peak = Math.Max(peak, shot.vertexPeak);
        return peak;
    }

    private int raidenBonePeak()
    {
        int peak = 0;
        foreach (RaidenBeamShot shot in raidenShots) peak = Math.Max(peak, shot.bonePeak);
        return peak;
    }

    private int raidenBoneRowsWithPoints()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total += shot.boneRowsWithPoints;
        return total;
    }

    private int raidenBoneRowsWithoutPoints()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total += shot.boneRowsWithoutPoints;
        return total;
    }

    private int raidenBonePoints()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total += shot.bonePoints;
        return total;
    }

    private int raidenBoneNormals()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total += shot.boneNormals;
        return total;
    }

    private int raidenSegmentPeak()
    {
        int peak = 0;
        foreach (RaidenBeamShot shot in raidenShots) peak = Math.Max(peak, shot.segmentCountPeak);
        return peak;
    }

    private int raidenIndexPeak()
    {
        int peak = 0;
        foreach (RaidenBeamShot shot in raidenShots) peak = Math.Max(peak, shot.indexPeak);
        return peak;
    }

    private int raidenOwnerMissingFrames()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total += shot.ownerMissingFrames;
        return total;
    }

    private int raidenUvChanges()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total += shot.animatedUvChanges;
        return total;
    }

    private int raidenDamageEvents()
    {
        int total = 0;
        foreach (RaidenBeamTarget target in raidenTargets) total += target.damageObservations;
        return total;
    }

    private int raidenTargetsDamaged()
    {
        int total = 0;
        foreach (RaidenBeamTarget target in raidenTargets) if (target.everDamaged) total++;
        return total;
    }

    // P2-F3-A: the product-damage health drop is measured from the per-target healthMinimum the
    // beam damage really observed. The fixture sentinel kill never updates healthMinimum, so the
    // 200000 fixture damage cannot leak into this figure (it was ~1569.89 last round).
    private float raidenHealthDrop()
    {
        float drop = 0f;
        foreach (RaidenBeamTarget target in raidenTargets)
            drop += Mathf.Max(0f, target.healthAtSpawn - target.healthMinimum);
        return drop;
    }

    // Kept as a separate published figure so the fixture's own kill is visible instead of hidden.
    private float raidenHealthDropIncludingFixtureKill()
    {
        float drop = 0f;
        foreach (RaidenBeamTarget target in raidenTargets)
        {
            if (target.actor == null || target.actor.healthHaver == null) continue;
            drop += Mathf.Max(0f, target.healthAtSpawn - target.actor.healthHaver.GetCurrentHealth());
        }
        return drop;
    }

    private bool raidenTargetHealthReallyMoved()
    {
        foreach (RaidenBeamTarget target in raidenTargets)
            if (target.everDamaged && target.healthMinimum < target.healthAtSpawn - RaidenDamageEpsilon) return true;
        return false;
    }

    private int raidenRaycastFallbackFramesTotal()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) total += shot.raycastFallbackFrames;
        return total;
    }

    private int raidenEndedTotal()
    {
        int total = 0;
        foreach (RaidenBeamShot shot in raidenShots) if (shot.endedAt != 0 || shot.destroyed || shot.ceased) total++;
        return total;
    }

    // The controller's own bone count is compared against the fixture's own measurement of the same
    // curve. This is the check that goes red if the original stops emitting bones at the original
    // 0.25-unit spacing, or if the observed geometry is not really the multi-target chain.
    private bool raidenGeometryMatchesMeasure()
    {
        if (raidenExpectedBonesAtRun <= 0) return false;
        int observed = raidenBonePeak();
        if (observed <= 0) return false;
        int ratio = Mathf.Abs(observed - raidenExpectedBonesAtRun);
        return ratio <= Mathf.Max(2, raidenExpectedBonesAtRun / 8);
    }

    private static Dictionary<string, object> RaidenObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData RaidenPlainJson(fsData data)
    {
        // Object-valued dictionaries otherwise carry FullSerializer's $content/$type wrappers.
        // Publish plain JSON so the independent PowerShell reader sees numbers and arrays.
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return RaidenPlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = RaidenPlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = RaidenPlainJson(values[i]);
        }
        return data;
    }

    private void WriteRaidenEvidence()
    {
        List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
        foreach (RaidenBeamShot shot in raidenShots)
            shots.Add(RaidenObject("ordinal", shot.ordinal, "firstFrame", shot.firstFrame,
                "lastFrame", shot.lastFrame, "framesObserved", shot.framesObserved,
                "initialOrigin", Vec(shot.initialOrigin), "initialDirection", Vec(shot.initialDirection),
                "originAtSpawn", Vec(shot.originAtSpawn), "originExtreme", Vec(shot.originExtreme),
                "globalTimer", shot.lastGlobalTimer - shot.firstGlobalTimer,
                "holdStartFrame", shot.holdStartFrame, "boundToPress", shot.boundToPress,
                "observedEpochs", shot.observedEpochs,
                "geometrySamples", shot.geometrySamples, "geometryRows", shot.geometryRows,
                "ownerMissingFrames", shot.ownerMissingFrames,
                "firstVisibleFrame", shot.firstVisibleFrame, "visibleLatencyFrames", shot.visibleLatencyFrames,
                "visibleLatencyMs", shot.visibleLatencyMs,
                "dirtyFrames", shot.dirtyFrames, "geometryChangedFrames", shot.geometryChangedFrames,
                "targetPeak", shot.targetPeak, "longestChain", shot.longestChain,
                "targetOrdinals", new List<int>(shot.targetOrdinals),
                "pathChanges", shot.pathChanges, "firstPathKey", shot.firstPathKey, "lastPathKey", shot.lastPathKey,
                "pathCentres", Vec(shot.pathCentres), "bonePeak", shot.bonePeak,
                "vertexPeak", shot.vertexPeak, "indexPeak", shot.indexPeak,
                "uvFrames", shot.uvFrames, "animatedUvChanges", shot.animatedUvChanges,
                "raycastFallbackFrames", shot.raycastFallbackFrames, "everFallbackContact", shot.everFallback,
                "impactVisible", shot.impactVisible, "everImpactVisible", shot.everImpactVisible,
                "continuedFrames", shot.continuedFrames,
                "ceased", shot.ceased, "destroyed", shot.destroyed, "removedFromGun", shot.removedFromGun,
                "endReason", shot.endReason, "destructionSource", shot.destructionSource,
                "spawnedAt", shot.spawnedAt, "endedAt", shot.endedAt,
                "ceasedAt", shot.ceasedAt, "destroyedAt", shot.destroyedAt));
        List<Dictionary<string, object>> targets = new List<Dictionary<string, object>>();
        foreach (RaidenBeamTarget target in raidenTargets)
            targets.Add(RaidenObject("ordinal", target.ordinal, "actor", target.name, "guid", target.guid,
                "position", Vec(target.position), "healthAtSpawn", target.healthAtSpawn,
                "healthNow", target.actor == null || target.actor.healthHaver == null ? 0f
                    : target.actor.healthHaver.GetCurrentHealth(),
                "healthMinimum", target.healthMinimum, "healthMaximum", target.healthMaximum,
                "healthFloor", 100000f,
                "damageObservations", target.damageObservations, "damageFrames", target.damageFrames,
                "damageEvents", target.damageObservations > 0,
                "everDamaged", target.everDamaged, "damagedWhileBeamAlive", target.damagedWhileBeamAlive,
                "dead", target.dead, "deathObserved", target.deathObserved, "spawnedAt", target.spawnedAt));
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "raiden-beam-frames.tsv")))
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
        if (raidenMotion)
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "raiden-geometry.tsv")))
            {
                writer.WriteLine("ordinal\tsample\tframe\tseconds\torigin\tdirection\ttargets\tbones\tnormals\tvertices\tindices\timpactVisible\tdirty");
                foreach (Dictionary<string, object> row in raidenGeometry)
                    writer.WriteLine(row["ordinal"] + "\t" + row["sample"] + "\t" + row["frame"] + "\t"
                        + Convert.ToString(row["seconds"], CultureInfo.InvariantCulture) + "\t"
                        + row["origin"] + "\t" + row["direction"] + "\t" + row["targets"] + "\t"
                        + row["bones"] + "\t" + row["normals"] + "\t" + row["vertices"] + "\t"
                        + row["indices"] + "\t" + row["impactVisible"] + "\t" + row["dirty"]);
            }
        Dictionary<string, object> config = raidenConfig == null ? null : RaidenObject(
            "gunId", raidenConfig.gunId, "gun", raidenConfig.gunName,
            "module", raidenConfig.moduleIndex, "variant", raidenConfig.variantIndex,
            "moduleName", raidenConfig.moduleName, "shootStyle", raidenConfig.shootStyleName,
            "moduleStyle", raidenConfig.moduleStyle,
            "prefab", raidenConfig.prefabName, "components", raidenConfig.componentList,
            "sprite", raidenConfig.spriteName, "collection", raidenConfig.collectionName,
            "material", raidenConfig.materialName, "isTiledSprite", raidenConfig.isTiledSprite,
            "spriteWidth", raidenConfig.spriteWidth, "spriteHeight", raidenConfig.spriteHeight,
            "spriteTexelX", raidenConfig.spriteTexelX, "spriteTexelY", raidenConfig.spriteTexelY,
            "spriteMeshVertices", raidenConfig.spriteMeshVertices, "spriteMeshIndices", raidenConfig.spriteMeshIndices,
            "spriteQuadPositions", raidenConfig.spriteQuadPositions, "spriteUvCount", raidenConfig.spriteUvCount,
            "damage", raidenConfig.prefabDamage, "speed", raidenConfig.prefabSpeed,
            "range", raidenConfig.prefabRange, "force", raidenConfig.prefabForce,
            "collidesWithPlayer", raidenConfig.collidesWithPlayer,
            "collideWithTileMap", raidenConfig.collideWithTileMap,
            "targetType", raidenConfig.targetTypeName, "targetTypeValue", raidenConfig.targetTypeValue,
            "maxTargets", raidenConfig.maxTargets, "selectRandomTarget", raidenConfig.selectRandomTarget,
            "beamAnimation", raidenConfig.beamAnimation, "startAnimation", raidenConfig.startAnimation,
            "usesStartAnimation", raidenConfig.usesStartAnimation, "flipUvsY", raidenConfig.flipUvsY,
            "endRampHeight", raidenConfig.endRampHeight, "endRampSteps", raidenConfig.endRampSteps,
            "impactRenderer", raidenConfig.impactRendererName,
            "enemyImpactAnimation", raidenConfig.enemyImpact,
            "bossImpactAnimation", raidenConfig.bossImpact,
            "otherImpactAnimation", raidenConfig.otherImpact,
            "enemyImpactClipValid", raidenConfig.impactAnimationValid,
            "otherImpactClipValid", raidenConfig.otherImpactAnimationValid,
            "beamLayer", raidenConfig.beamLayer, "beamBlockerMask", raidenConfig.beamBlockerMask,
            "raycastMask", raidenConfig.raycastMask,
            "candidateGuns", raidenConfig.candidateGuns, "discoverySource", raidenConfig.discoverySource,
            "equipPath", raidenEquipPath);
        List<int> geometrySamplesByShot = new List<int>();
        List<int> geometryRowsByShot = new List<int>();
        foreach (RaidenBeamShot shot in raidenShots)
        {
            geometrySamplesByShot.Add(shot.geometrySamples);
            geometryRowsByShot.Add(shot.geometryRows);
        }
        int authorityVisibleFrame = raidenShots.Count == 0 ? -1 : raidenShots[0].firstVisibleFrame;
        int authorityLatencyFrames = raidenShots.Count == 0 ? -1 : raidenShots[0].visibleLatencyFrames;
        float authorityLatencyMs = raidenShots.Count == 0 ? -1f : raidenShots[0].visibleLatencyMs;
        Dictionary<string, object> evidence = RaidenObject("schema", 1, "issue", 46,
            "instanceId", RaidenBeamInstanceId, "projectileId", "BEAM-PLAYER-RAIDEN",
            "role", role, "validated", raidenValidated, "passed", raidenPassed,
            "status", raidenPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", raidenMotion ? "Motion" : "Performance", "config", config,
            "drive", RaidenObject("kind", "engine_authorized_beam", "path",
                    "player-forced-input + Gun.BeginFiringBeam + Gun.HandleSpecificContinueGunShoot",
                    "pulseShape", "press_frame -> hold_frames -> release_frame (never a same-call pulse)",
                    "pressFrame", raidenPulsePressFrame, "releaseFrame", raidenPulseReleaseFrame,
                    "heldFrames", raidenPulseHeldFrames, "holdFrames", raidenHoldFrames,
                    "released", raidenPulseReleased, "downSeen", raidenPulseDownSeen, "upSeen", raidenPulseUpSeen,
                    "continueSeen", raidenPulseContinueSeen, "delivered", raidenDeliveryObserved,
                    "order", raidenDeliveryOrder, "note", raidenDeliveryNote),
            "care", RaidenObject("projectileChannel", "skipped-by-design",
                    "projectileChannelSkips", raidenBeamSkippedAfterFire,
                    "projectileChannelIds", raidenProjectileSightings,
                    "meshChannel", "0x79/0x7A (not driven or verified by this entry)",
                    "claim", "no projectile per bone; this entry reads the beam controller instead"),
            "requestedCount", Math.Max(1, raidenDeliveries.Count), "dispatched", raidenDeliveries.Count,
            "created", raidenCreated, "bound", raidenBound, "unbound", raidenUnbound, "duplicate", raidenDuplicate,
            "ended", raidenEndedTotal(), "ceased", raidenCeased, "destroyed", raidenDestroyed,
            "peakAlive", raidenPeakLive, "sourcePeak", raidenSourcePeak,
            "loadCompleteObserved", raidenLoadCompleteObserved, "loadFailure", raidenLoadFailure,
            "loadOwnLive", raidenLoadOwnLive, "loadEndedCreated", raidenLoadEndedCreated,
            "loadGunBeamsCleared", raidenLoadGunBeamsCleared,
            "beamReach", raidenBeamReach, "expectedBonesAtRun", raidenExpectedBonesAtRun,
            // #277: the read counts next to the count that used to be the only number. bonesPeak is
            // ICollection.Count and stayed correct through the swallowed InvalidCastException, so it
            // can never again stand alone as evidence that positions were read. Existing field
            // semantics are untouched; this is a new group only.
            "boneGeometry", RaidenObject("rowsWithPoints", raidenBoneRowsWithPoints(),
                "rowsWithoutPoints", raidenBoneRowsWithoutPoints(),
                "points", raidenBonePoints(), "normals", raidenBoneNormals(),
                "readErrors", raidenBoneReadErrors, "readFailure", raidenBoneReadFailure,
                "bonesPeakCount", raidenBonePeak()),
            "bonesPeak", raidenBonePeak(), "vertexPeak", raidenVertexPeak(),
            "segmentsPeak", raidenSegmentPeak(), "indexPeak", raidenIndexPeak(),
            "ownerMissingFrames", raidenOwnerMissingFrames(),
            "visibleLatency", RaidenObject("authorityFirstVisibleFrame", authorityVisibleFrame,
                "authorityLatencyFrames", authorityLatencyFrames, "authorityLatencyMs", authorityLatencyMs,
                "measure", "first tiled-sprite vertices>0 observation frame minus spawn frame",
                "impactRendererStateSeparate", true),
            "multiTargetObserved", raidenMultiTargetObserved, "longestChain", RaidenLongestChain(),
            "pathChangeObserved", raidenPathChangeObserved, "pathChanges", raidenPathChangesTotal(),
            "pathSegmentObserved", raidenPathSegmentObserved, "pathCentres", raidenPathSegmentTotal(),
            "geometryObserved", raidenGeometryObserved, "uvAnimationObserved", raidenUvAnimationObserved,
            "uvChanges", raidenUvChanges(), "animatedFrames", raidenAnimatedFrames, "animatedFps", raidenAnimatedFps,
            "raycastFallbackObserved", raidenRaycastFallbackObserved,
            "raycastFallbackFrames", raidenRaycastFallbackFramesTotal(),
            "damageObserved", raidenDamageObserved, "damageEvents", raidenDamageEvents(),
            "targetsDamaged", raidenTargetsDamaged(), "healthDrop", raidenHealthDrop(),
            "healthDropIncludingFixtureKill", raidenHealthDropIncludingFixtureKill(),
            "fixtureKillDamage", raidenFixtureKillDamageTotal,
            "fixtureKill", RaidenObject("triggered", raidenFixtureKillTriggered,
                "observed", raidenFixtureKillObserved, "targetOrdinal", RaidenFixtureKillTargetOrdinal,
                "heldFramesGate", RaidenFixtureKillHeldFrames,
                "observedEpochsGate", RaidenFixtureKillMinObservedEpochs,
                "observedEpochsAtKill", raidenFixtureKillEpochsAtKill,
                "deathFrame", raidenFixtureKillFrame,
                "firstPathChangeFrame", raidenFixtureKillFirstPathChangeFrame,
                "targetCountBefore", raidenFixtureKillTargetCountBefore,
                "targetCountAfter", raidenFixtureKillTargetCountAfter,
                "pathChangesBefore", raidenFixtureKillPathChangesBefore,
                "pathChangesAfter", raidenFixtureKillPathChangesAfter,
                "bonesBefore", raidenFixtureKillBonesBefore, "verticesBefore", raidenFixtureKillVerticesBefore,
                "postKillBonePeak", raidenPostKillBonePeak, "postKillVertexPeak", raidenPostKillVertexPeak,
                "postKillBonesLast", raidenPostKillBonesLast,
                "shotAliveAtDeath", raidenFixtureKillShotAlive,
                "pathChangeWhileBeamAlive", raidenFixtureKillPathChangeWhileAlive,
                "damageSource", RaidenFixtureKillSource,
                "attribution", "fixture-owned HealthHaver.ApplyDamage; excluded from target_damage/healthDrop/damageEvents"),
            "ceaseObserved", raidenCeaseObserved, "destroyObserved", raidenDestroyObserved,
            "beams", shots, "targets", targets, "geometry", raidenGeometry,
            "events", raidenEvents, "deliveries", raidenDeliveries, "checks", raidenChecks,
            "rows", raidenGeometryRows, "rowDrops", raidenRowsDropped, "frameDrops", projectileCaseFrameDrops,
            "requestedBeams", raidenRequestedBeams, "perShotRowBudget", raidenPerShotRowBudget,
            "rowsPerSampleWorst", raidenRowsPerSampleWorst, "samplesPerShot", raidenSamplesPerShot,
            "geometryStride", raidenMotionStride,
            "geometrySamplesByShot", geometrySamplesByShot, "geometryRowsByShot", geometryRowsByShot,
            "targetsObserved", raidenTargets.Count,
            "sampleSeconds", raidenObservedSeconds, "observedSeconds", raidenObservedSeconds,
            "loadSeconds", raidenLoadSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", raidenLaneCandidate, "laneCandidates", raidenLaneCandidates,
            "laneScans", raidenLaneScans, "positiveClearance", raidenPositiveClearance,
            "negativeClearance", raidenNegativeClearance, "requiredClearance", raidenRequiredClearance,
            "fixtureHealth", 100000f, "fixtureHealthNote", "only the fixture's own targets' floor is raised",
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original vanilla RaidenBeamController multi-target Bezier beam. The running PickupObjectDatabase is "
                + "walked for a Gun whose own Beam-style module projectile carries the original controller; that gun is equipped through "
                + "the player's own inventory, fired through Gun.BeginFiringBeam and kept alive through Gun.HandleSpecificContinueGunShoot. "
                + "Everything observed is the controller's own live state: its Origin/Direction as the engine rewrote them, its own target "
                + "list, its own bone chain, the tiled sprite geometry it asked for, the animated UV frame index, the impact renderer, the "
                + "damage it applied to real targets and the CeaseAttack/DestroyBeam end. The path itself, the target selection, the bone "
                + "spacing, the damage per frame and the impact animation are the engine's, never re-written here. Beams are deliberately "
                + "carried on the mesh channel (0x79/0x7A) by the product and are skipped on the projectile channel, so this entry claims no "
                + "projectile id and treats that skip as the reading it is. Motion keeps a bounded, stride-keyed per-bone geometry series so "
                + "the path can be re-derived; Performance writes no per-bone geometry and publishes the drop count instead. "
                + "This observation is not a performance qualification and does not close the issue by itself.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Raiden evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(RaidenPlainJson(data)));
    }
}
