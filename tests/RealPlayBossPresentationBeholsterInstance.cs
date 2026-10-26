// #82: the original Beholster boss presentation, driven and observed on one time base.
//   N1 entrance  the GENERIC entrance path: the boss's own GenericIntroDoer and its private Phase
//                machine (CameraIntro -> InitialDelay -> PreIntroAnim -> BossCard -> CameraOutro ->
//                Cleanup), the boss card, the music switch, the input override, the minimap toggle
//                and the timescale multiplier the show registers.
//   N2 combat    the body/eye/tentacle/laser chain of BeholsterController: the pupil tracking, the
//                LateUpdate eye-sprite swap, the precharge -> charge -> eyelaser -> stop laser
//                states, the charge-up/charge-down VFX pools, the real FireBeam coroutine with its
//                ellipse starting point, and the BeholsterTentacleControllers with their own Guns.
//   N3 phase     the same state machine as a sub-state: charge -> eyelaser -> recovery, plus the
//                cancellation path (StopFiringLaser) and the beam/loop teardown.
//   N4 death     the real HealthHaver.ApplyDamage death path: Die -> OnPreDeath -> the controller's
//                own OnDamaged subscription (which tears the beam and the tentacle renderers down)
//                -> DeathAnimationComplete -> FinalizeDeath, plus the death audio.
//   N5 exit      the beam/loop teardown after death and the retirement of the entity.
//
// Binding, read from the decompiled runtime rather than assumed (decompiled/BeholsterController.cs,
// decompiled/BeholsterTentacleController.cs, decompiled/BeholsterLaserBehavior.cs,
// decompiled/GenericIntroDoer.cs, decompiled/HealthHaver.cs):
//   * The Beholster has NO Beholster-specific SpecificIntroDoer in decompiled/: its entrance is the
//     GenericIntroDoer path (the only Beholster reference in GenericIntroDoer is the
//     "Play_MUS_Boss_Theme_Beholster" music default at line 34 and the SwitchToBossMusic call at
//     line 563). The driver therefore observes GenericIntroDoer's own fields and publishes the
//     absence of m_specificIntroDoer as a bound finding, never as a missing observation.
//   * BeholsterController.Start (line 68) collects its tentacles with
//     GetComponentsInChildren<BeholsterTentacleController>(), registers eyeSprite and pupilSprite as
//     HealthHaver body sprites (lines 75-83) and pins FacingDirection to -90 (line 85). Every one of
//     those objects is observed live, never re-derived from source text.
//   * The charge -> eyelaser -> stop sequence is the controller's own public API
//     (PrechargeFiringLaser line 241, ChargeFiringLaser line 250, StartFiringLaser line 276,
//     StopFiringLaser line 287); its native caller is BeholsterLaserBehavior
//     (decompiled/BeholsterLaserBehavior.cs:121/:136/:149/:216). The driver enters the same public
//     entry points in the same order and publishes them as driver-invoked cycles; the boss's own
//     behavior speculator is left enabled, so any call the FSM really makes is recorded too and the
//     two are distinguished by the row's `source` field.
//   * The eye sprite is swapped by BeholsterController.LateUpdate (line 140) through GetEyeSprite
//     (line 395), and the pupil local position is written by Update (line 94). Both are read off the
//     live component each frame.
//   * The death chain is HealthHaver.ApplyDamage (line 550) -> Die (line 847) -> OnPreDeath
//     (line 864) -> the controller's own OnDamaged subscription (BeholsterController.cs:213) ->
//     DeathAnimationComplete (HealthHaver.cs:1305) -> FinalizeDeath.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BossPresentationBeholsterInstanceId = "boss-presentation-beholster-normal";
    private const int BossPresentationBeholsterIssue = 82;
    private const string BossPresentationBeholsterProjectileId = "PRJ-BOSS-PRESENTATION-BEHOLSTER-NORMAL";
    private const string BossPresentationBeholsterSelectorType = "GenericIntroDoer+BeholsterController";

    // The generic entrance's own private Phase enum (decompiled/GenericIntroDoer.cs:16-24):
    // CameraIntro, InitialDelay, PreIntroAnim, BossCard, CameraOutro, Cleanup. The driver reads
    // m_currentPhase as its integer value and names the six values here, so a read outside 0..5 is
    // recorded rather than folded into the last row.
    private const int BossPresentationBeholsterPhaseCount = 6;
    private const int BossPresentationBeholsterCameraIntroPhase = 0;
    private const int BossPresentationBeholsterInitialDelayPhase = 1;
    private const int BossPresentationBeholsterPreIntroAnimPhase = 2;
    private const int BossPresentationBeholsterBossCardPhase = 3;
    private const int BossPresentationBeholsterCameraOutroPhase = 4;
    private const int BossPresentationBeholsterCleanupPhase = 5;

    private const string BossPresentationBeholsterMusicEvent = "Play_MUS_Boss_Theme_Beholster";
    private const string BossPresentationBeholsterCardEvent = "Play_UI_boss_intro_01";
    private const string BossPresentationBeholsterPrechargeEvent = "Play_ENM_beholster_charging_01";
    private const string BossPresentationBeholsterChargeEvent = "Play_ENM_deathray_charge_01";
    private const string BossPresentationBeholsterShotEvent = "Play_ENM_deathray_shot_01";
    private const string BossPresentationBeholsterLoopStopEvent = "Stop_ENM_deathray_loop_01";
    private const string BossPresentationBeholsterDeathEvent = "Play_ENM_death";
    private const string BossPresentationBeholsterPlayerDeathEvent = "Play_CHR_general_death_01";
    private const string BossPresentationBeholsterEyelaserClip = "eyelaser";
    private const string BossPresentationBeholsterChargeClip = "charge";

    private const float BossPresentationBeholsterBeamHeightOffset = 1.9f;
    private const float BossPresentationBeholsterBeamRampNorth = 0f;
    private const float BossPresentationBeholsterBeamRampSouth = 5f;

    // Bounds. Each is derived from the runner's own admitted maximum or from the original's own
    // fixed set, and every drop is routed into this file's unobserved machinery rather than being
    // silently discarded.
    //
    // Laser frame rows: run_real_play_probe.ps1 admits -ProjectileFrameRate in [30,240] and
    // -ProjectileSeconds in [5,90], so the worst real frame count a single peer can present inside
    // the measured window is 240 * 90 = 21600. One laser row is written per frame AT MOST (a frame
    // with a live beam), so a cap of exactly that number cannot truncate a legitimate run.
    private const int BossPresentationBeholsterMaximumLaserFrames = 21600;
    // Phase rows: the machine clamps `m_currentPhase > Phase.Cleanup` to Cleanup and only ever
    // advances by one, so at most 6 distinct values can be read. 16 is a stated margin; a read
    // outside 0..5 is named instead of dropped.
    private const int BossPresentationBeholsterMaximumPhases = 16;
    // Distinct clip names inside one phase row: the original plays one clip per phase plus the
    // animator's own default, so 16 is above the real worst case.
    private const int BossPresentationBeholsterMaximumPhaseClips = 16;
    // Distinct eye sprite ids inside one phase row: LateUpdate resolves exactly one eye frame per
    // body frame, and the eye collection the boss carries is a small fixed set; 64 is a margin.
    private const int BossPresentationBeholsterMaximumEyeIds = 64;
    // Audio rows: the eight tracked event names are the whole laser/death set the original posts,
    // and the untracked posts are counted separately and never published as rows. 256 is above that.
    private const int BossPresentationBeholsterMaximumAudioRows = 256;
    // Charge-cycle rows (precharge/charge/start/stop): ChargeFiringLaser spawns at most one charge
    // VFX per call (lines 258/262) and its only native callers run one call per charge cycle, whose
    // length is bounded below by the charge animator's own playback. 1024 is a stated margin over
    // anything an admitted window can hold; a cap hit is named.
    private const int BossPresentationBeholsterMaximumCycleRows = 1024;
    // Charge VFX rows: at most one spawn per charge call (lines 258/262). 1024, a stated margin.
    private const int BossPresentationBeholsterMaximumVfxRows = 1024;
    // Beam rows: FireBeam runs once per StartFiringLaser (line 276) and every cycle ends in
    // StopFiringLaser; 128 is a stated margin over the cycles an admitted window can hold.
    private const int BossPresentationBeholsterMaximumBeamRows = 128;
    // Tentacle rows: the original collects whatever the prefab carries with
    // GetComponentsInChildren<BeholsterTentacleController>(); the ticket names six. 16 is a stated
    // margin so a prefab carrying more than six is registered rather than truncated.
    private const int BossPresentationBeholsterMaximumTentacles = 16;
    // Tentacle fire rows: StartFiring/SingleFire are entered once per attack; 256 is a margin.
    private const int BossPresentationBeholsterMaximumTentacleFires = 256;
    // Client charge replica parts: BeholsterChargeWire.MaxSprites is 16 per owner, so a single
    // replica view can never hold more than that; 64 is a stated margin across owners.
    private const int BossPresentationBeholsterMaximumReplicaParts = 64;
    // Client replica snapshots: one per second over the runner's own maximum window (90 s) plus a
    // margin for the burst when several charge parts appear together.
    private const int BossPresentationBeholsterMaximumReplicaSnapshots = 128;
    // In-window screenshots: the entrance, the laser, the tentacles and the death.
    private const int BossPresentationBeholsterCaptureLimit = 4;
    private const float BossPresentationBeholsterCaptureSpacing = 6f;

    // Default laser-cycle timings. They are overwritten from the live BeholsterLaserBehavior's own
    // serialized fields when the prefab carries one, so the driver uses the original's timing rather
    // than a guessed constant; the values here are the fallback and are published as such.
    private float bossPresentationBeholsterChargeTime = 2f;
    private float bossPresentationBeholsterFiringTime = 3f;
    private float bossPresentationBeholsterMaxTurnRate = 30f;
    private int bossPresentationBeholsterLaserCycles = 2;
    private string bossPresentationBeholsterLaserBehaviorName, bossPresentationBeholsterLaserTracking;

    private bool BossPresentationBeholsterMode
    {
        get { return projectileInstanceId == BossPresentationBeholsterInstanceId; }
    }

    // ------------------------------------------------------------------ observation model

    private sealed class BossPresentationBeholsterPhase
    {
        public int phase, firstFrame = -1, lastFrame = -1, frames, introFrames, bossCardFrames;
        public float firstSeconds, lastSeconds;
        public string firstClip, lastClip;
        public readonly List<string> clips = new List<string>();
        public int clipsDropped;
        public int eyeEnabledFrames, eyeDisabledFrames, eyeIdsDropped;
        public readonly List<int> eyeIds = new List<int>();
        public int pupilSamples, pupilMovedFrames;
        public float pupilFirstX = float.NaN, pupilFirstY = float.NaN, pupilLastX = float.NaN, pupilLastY = float.NaN;
        public float pupilMinX = float.NaN, pupilMaxX = float.NaN, pupilMinY = float.NaN, pupilMaxY = float.NaN;
        public int laserActiveFrames, firingLaserFrames, beamPresentFrames, rendererFrames;
        public float firstFacing = float.NaN, lastFacing = float.NaN, minFacing = float.NaN, maxFacing = float.NaN;
    }

    private sealed class BossPresentationBeholsterAudio
    {
        public int ordinal, frame;
        public float seconds;
        public string eventName, objectName;
        public bool isStop;
    }

    private sealed class BossPresentationBeholsterVfx
    {
        public int ordinal, frame;
        public float seconds;
        public string pool;
    }

    private sealed class BossPresentationBeholsterBeam
    {
        public int ordinal, frame, destroyFrame = -1, destroyedAfterDeath;
        public float seconds, destroySeconds, angle;
        public string kind;
        public float originX = float.NaN, originY = float.NaN;
        public float heightOffset = float.NaN, rampHeightOffset = float.NaN;
        public bool hitsPlayers, hitsEnemies, continueToWall;
        public int state = -1, ignoredBosses;
        public float liveFrames, rampNorthFrames, rampSouthFrames;
    }

    private sealed class BossPresentationBeholsterTentacle
    {
        public BeholsterTentacleController instance;
        public int ordinal;
        public float spawnGunId = -1f;
        public string gunName, gunSprite;
        public float gunAngleFirst = float.NaN, gunAngleLast = float.NaN;
        public bool gunFlipped;
        public float fireTimerFirst = float.NaN, fireTimerLast = float.NaN;
        public float cooldownFirst = float.NaN, cooldownLast = float.NaN;
        public int fires, singleFires, readyFrames, blockedFrames, gunPresentFrames, gunSpriteFrames;
        public int firstFireFrame = -1, lastFireFrame = -1;
        public float firstFireSeconds, lastFireSeconds;
    }

    private sealed class BossPresentationBeholsterReplicaSnapshot
    {
        public int ordinal, frame, parts, enemy, bodySpriteId = -1;
        public float seconds, bodyScaleX = float.NaN, bodyScaleY = float.NaN;
        public bool visible;
        public string bodySprite;
    }

    private readonly List<BossPresentationBeholsterPhase> bossPresentationBeholsterPhases = new List<BossPresentationBeholsterPhase>();
    private readonly List<BossPresentationBeholsterAudio> bossPresentationBeholsterAudio = new List<BossPresentationBeholsterAudio>();
    private readonly List<BossPresentationBeholsterVfx> bossPresentationBeholsterVfx = new List<BossPresentationBeholsterVfx>();
    private readonly List<BossPresentationBeholsterBeam> bossPresentationBeholsterBeams = new List<BossPresentationBeholsterBeam>();
    private readonly List<BossPresentationBeholsterTentacle> bossPresentationBeholsterTentacles = new List<BossPresentationBeholsterTentacle>();
    private readonly List<Dictionary<string, object>> bossPresentationBeholsterTentacleFires = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationBeholsterCycleRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationBeholsterLaserFrames = new List<Dictionary<string, object>>();
    private readonly List<BossPresentationBeholsterReplicaSnapshot> bossPresentationBeholsterReplicaSnapshots = new List<BossPresentationBeholsterReplicaSnapshot>();
    private readonly List<Dictionary<string, object>> bossPresentationBeholsterChecks = new List<Dictionary<string, object>>();
    private readonly List<string> bossPresentationBeholsterUncoveredItems = new List<string>();
    private readonly List<string> bossPresentationBeholsterUnobserved = new List<string>();
    private readonly List<string> bossPresentationBeholsterScan = new List<string>();
    private readonly List<string> bossPresentationBeholsterGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> bossPresentationBeholsterInFireCaptures = new List<Dictionary<string, object>>();

    private AIActor bossPresentationBeholsterActor, bossPresentationBeholsterPrefab;
    private BeholsterController bossPresentationBeholsterBody;
    private GenericIntroDoer bossPresentationBeholsterIntro;
    private string bossPresentationBeholsterMatchedEntry, bossPresentationBeholsterGuid, bossPresentationBeholsterHarnessReason;
    private string bossPresentationBeholsterMusicBound;
    private int bossPresentationBeholsterBankScanned, bossPresentationBeholsterBankMatches, bossPresentationBeholsterBankNoBody;
    private int bossPresentationBeholsterBankNoHealth, bossPresentationBeholsterBankNoResources, bossPresentationBeholsterBankNotBoss;
    private int bossPresentationBeholsterBankNoIntro, bossPresentationBeholsterBankNoTentacles;
    private int bossPresentationBeholsterTentaclesExpected = -1, bossPresentationBeholsterTentacleRowsDropped;
    private int bossPresentationBeholsterPhaseRowsDropped, bossPresentationBeholsterUnknownPhases;
    private int bossPresentationBeholsterAudioPosts, bossPresentationBeholsterAudioRowsDropped, bossPresentationBeholsterUntrackedAudioPosts;
    private int bossPresentationBeholsterVfxRowsDropped, bossPresentationBeholsterBeamRowsDropped;
    private int bossPresentationBeholsterTentacleFiresDropped, bossPresentationBeholsterCycleRowsDropped;
    private int bossPresentationBeholsterLaserFrameRowsDropped, bossPresentationBeholsterReplicaSnapshotsDropped;
    private int bossPresentationBeholsterNonFinite, bossPresentationBeholsterClipDrops, bossPresentationBeholsterEyeIdDrops;
    private bool bossPresentationBeholsterRunning2, bossPresentationBeholsterValidated2, bossPresentationBeholsterPassed, bossPresentationBeholsterHarnessFailed;
    private bool bossPresentationBeholsterSceneRestored, bossPresentationBeholsterTriggered, bossPresentationBeholsterSawRunning;
    private bool bossPresentationBeholsterIntroCompleted, bossPresentationBeholsterCardStalled, bossPresentationBeholsterSawAwaitingCard;
    private bool bossPresentationBeholsterCardSeen, bossPresentationBeholsterDeathAudioSeen;
    private int bossPresentationBeholsterIntroFrames;
    private bool bossPresentationBeholsterDriverCycle, bossPresentationBeholsterLaserCycleInvoked, bossPresentationBeholsterTentaclesInvoked;
    private int bossPresentationBeholsterIntroTriggerFrame = -1, bossPresentationBeholsterIntroEndFrame = -1;
    private float bossPresentationBeholsterIntroTriggerSeconds, bossPresentationBeholsterIntroEndSeconds;
    private int bossPresentationBeholsterWindowFrames, bossPresentationBeholsterWindowLaserFrames, bossPresentationBeholsterWindowTentacleFrames;
    private int bossPresentationBeholsterWindowBodyFrames, bossPresentationBeholsterWindowIntroFrames, bossPresentationBeholsterWindowBeamFrames;
    private float bossPresentationBeholsterObservedSeconds, bossPresentationBeholsterStarted, bossPresentationBeholsterNextCaptureAt;
    private bool bossPresentationBeholsterCaptureRequested, bossPresentationBeholsterCapturesTruncated;
    private int bossPresentationBeholsterCaptureFailed, bossPresentationBeholsterCapturesTruncatedFrame = -1;
    private float bossPresentationBeholsterCapturesTruncatedSeconds, bossPresentationBeholsterLastReplicaSnapshotAt;
    private string bossPresentationBeholsterGroup = "objectExists";
    private int bossPresentationBeholsterReplicaSnapshotOrdinal;
    private float bossPresentationBeholsterBodyHealthFirst = float.NaN, bossPresentationBeholsterBodyHealthLast = float.NaN;
    private float bossPresentationBeholsterBodyArmorFirst = float.NaN, bossPresentationBeholsterBodyArmorLast = float.NaN;
    private bool bossPresentationBeholsterDeathViaHealthHaver, bossPresentationBeholsterDamagedTeardownRan;
    private bool bossPresentationBeholsterDeathAnimCompleted, bossPresentationBeholsterFinalized, bossPresentationBeholsterBossBarRetired;
    private bool bossPresentationBeholsterBossBarWasActive, bossPresentationBeholsterEntityRetired;
    private int bossPresentationBeholsterDeathTick = -1, bossPresentationBeholsterDeathAnimTick = -1;
    private int bossPresentationBeholsterBeamDestroyTick = -1, bossPresentationBeholsterLoopStopTick = -1;
    private int bossPresentationBeholsterBeamDestroyedAfterDeath, bossPresentationBeholsterTentacleRenderersDisabled;
    private int bossPresentationBeholsterTentacleRenderersTotal, bossPresentationBeholsterBeamTeardownObserved;
    private bool bossPresentationBeholsterKilled, bossPresentationBeholsterHitPlayers, bossPresentationBeholsterHitEnemies;
    private bool bossPresentationBeholsterContinueToWall, bossPresentationBeholsterEyelaserClipSeen, bossPresentationBeholsterChargeClipSeen;
    private bool bossPresentationBeholsterLaserActiveSeen, bossPresentationBeholsterBeamSeen, bossPresentationBeholsterEyeSwapSeen;
    private bool bossPresentationBeholsterPupilMoved, bossPresentationBeholsterGroundFacingSeen, bossPresentationBeholsterUpFacingSeen;
    private bool bossPresentationBeholsterChargeUpVfxSeen, bossPresentationBeholsterChargeDownVfxSeen;
    private bool bossPresentationBeholsterEyeRegistered, bossPresentationBeholsterPupilRegistered;
    private bool bossPresentationBeholsterSpecificIntroAbsent, bossPresentationBeholsterSpecificIntroPresent;
    private int bossPresentationBeholsterBodySpriteTotal, bossPresentationBeholsterIgnoreBossesPeak;
    private bool bossPresentationBeholsterIgnoreBossesRead;
    private float bossPresentationBeholsterFiringEllipseCenterX = float.NaN, bossPresentationBeholsterFiringEllipseCenterY = float.NaN;
    private float bossPresentationBeholsterFiringEllipseA = float.NaN, bossPresentationBeholsterFiringEllipseB = float.NaN;
    private float bossPresentationBeholsterOriginsMin = float.NaN, bossPresentationBeholsterOriginsMax = float.NaN;
    private int bossPresentationBeholsterOriginSamples, bossPresentationBeholsterOriginMismatches;

    // Product-side (client) evidence, read from the running plugin's own tables: never the
    // authority's numbers.
    private int bossPresentationBeholsterClientIntroSprites, bossPresentationBeholsterClientBossFrames;
    private int bossPresentationBeholsterClientPhaseSeen = -1;
    private int bossPresentationBeholsterClientChargeViews, bossPresentationBeholsterClientChargeOwners;
    private int bossPresentationBeholsterClientChargePartsPeak, bossPresentationBeholsterClientChargeSequences;
    private int bossPresentationBeholsterClientChargeErrors, bossPresentationBeholsterClientReplicaSnapshots;
    private bool bossPresentationBeholsterClientNativeIntroRunning;
    private long bossPresentationBeholsterClientChargeSequenceRaw;

    private static readonly FieldInfo BossPresentationBeholsterIntroRunningField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo BossPresentationBeholsterIntroPhaseField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
    private static readonly FieldInfo BossPresentationBeholsterIntroAwaitingCardField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_waitingForBossCard");
    private static readonly FieldInfo BossPresentationBeholsterIntroSpecificField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_specificIntroDoer");
    private static readonly FieldInfo BossPresentationBeholsterLaserActiveField =
        AccessTools.Field(typeof(BeholsterController), "m_laserActive");
    private static readonly FieldInfo BossPresentationBeholsterFiringLaserField =
        AccessTools.Field(typeof(BeholsterController), "m_firingLaser");
    private static readonly FieldInfo BossPresentationBeholsterLaserBeamField =
        AccessTools.Field(typeof(BeholsterController), "m_laserBeam");
    private static readonly FieldInfo BossPresentationBeholsterTentacleGunField =
        AccessTools.Field(typeof(BeholsterTentacleController), "m_gun");
    private static readonly FieldInfo BossPresentationBeholsterTentacleGunAngleField =
        AccessTools.Field(typeof(BeholsterTentacleController), "m_gunAngle");
    private static readonly FieldInfo BossPresentationBeholsterTentacleGunFlippedField =
        AccessTools.Field(typeof(BeholsterTentacleController), "m_gunFlipped");
    private static readonly FieldInfo BossPresentationBeholsterTentacleFireTimerField =
        AccessTools.Field(typeof(BeholsterTentacleController), "m_fireTimer");
    private static readonly FieldInfo BossPresentationBeholsterTentacleCooldownField =
        AccessTools.Field(typeof(BeholsterTentacleController), "m_cooldown");

    // ------------------------------------------------------------------ hooks

    private void InstallBossPresentationBeholsterDiagnostics(Harmony observation)
    {
        if (!BossPresentationBeholsterMode) return;
        // The audio identity the ticket asks to bind: the names the original really posts, recorded
        // from the real callsite rather than re-derived from the source text.
        PatchBossPresentationBeholster(observation, typeof(AkSoundEngine), "PostEvent",
            new Type[] { typeof(string), typeof(GameObject) },
            "BossPresentationBeholsterBeforePostEvent", null);
        // The charge VFX identity: which of the controller's own two pools really spawned.
        PatchBossPresentationBeholster(observation, typeof(VFXPool), "SpawnAtLocalPosition", null,
            null, "BossPresentationBeholsterAfterChargeVfx");
        PatchBossPresentationBeholster(observation, typeof(BeholsterController), "PrechargeFiringLaser",
            Type.EmptyTypes, null, "BossPresentationBeholsterAfterPrecharge");
        PatchBossPresentationBeholster(observation, typeof(BeholsterController), "ChargeFiringLaser",
            new Type[] { typeof(float) }, null, "BossPresentationBeholsterAfterCharge");
        PatchBossPresentationBeholster(observation, typeof(BeholsterController), "StartFiringLaser",
            new Type[] { typeof(float) }, null, "BossPresentationBeholsterAfterStartFiring");
        PatchBossPresentationBeholster(observation, typeof(BeholsterController), "StopFiringLaser",
            Type.EmptyTypes, null, "BossPresentationBeholsterAfterStopFiring");
        // The controller's own subscription to HealthHaver.OnDamaged: the branch that tears the beam
        // and the tentacle renderers down when the boss dies (BeholsterController.cs:213-239).
        PatchBossPresentationBeholster(observation, typeof(BeholsterController), "OnDamaged",
            new Type[] { typeof(float), typeof(float), typeof(CoreDamageTypes), typeof(DamageCategory), typeof(Vector2) },
            null, "BossPresentationBeholsterAfterOnDamaged");
        PatchBossPresentationBeholster(observation, typeof(BasicBeamController), "DestroyBeam",
            Type.EmptyTypes, null, "BossPresentationBeholsterAfterBeamDestroy");
        PatchBossPresentationBeholster(observation, typeof(BeholsterTentacleController), "StartFiring",
            Type.EmptyTypes, null, "BossPresentationBeholsterAfterTentacleStartFiring");
        PatchBossPresentationBeholster(observation, typeof(BeholsterTentacleController), "SingleFire",
            null, null, "BossPresentationBeholsterAfterTentacleSingleFire");
        PatchBossPresentationBeholster(observation, typeof(HealthHaver), "Die",
            new Type[] { typeof(Vector2) }, "BossPresentationBeholsterBeforeDie", null);
        PatchBossPresentationBeholster(observation, typeof(HealthHaver), "DeathAnimationComplete",
            new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip) },
            null, "BossPresentationBeholsterAfterDeathAnimationComplete");
    }

    // Every patch is resolved defensively: a missing or ambiguous method would otherwise throw out
    // of Awake and take the whole launch with it. The shortfall is named instead, and it makes the
    // verdict false rather than letting an unobserved chain look like a pass.
    private static void PatchBossPresentationBeholster(Harmony observation, Type type, string name, Type[] args,
        string prefix, string postfix)
    {
        MethodInfo method = null;
        try { method = args == null ? AccessTools.Method(type, name) : AccessTools.Method(type, name, args); }
        catch (Exception error)
        {
            RealPlayProbe p = instance;
            if (p != null) p.BossPresentationBeholsterHarnessFailure("the original method "
                + type.Name + "." + name + " could not be resolved for observation: " + error.Message);
            return;
        }
        if (method == null)
        {
            RealPlayProbe p = instance;
            if (p != null) p.BossPresentationBeholsterHarnessFailure("the original method "
                + type.Name + "." + name + " could not be resolved for observation");
            return;
        }
        observation.Patch(method,
            prefix == null ? null : new HarmonyMethod(typeof(RealPlayProbe), prefix),
            postfix == null ? null : new HarmonyMethod(typeof(RealPlayProbe), postfix));
    }

    public static void BossPresentationBeholsterBeforePostEvent(string in_pszEventName, GameObject in_gameObjectID)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || String.IsNullOrEmpty(in_pszEventName)) return;
        p.RecordBossPresentationBeholsterAudio(in_pszEventName, in_gameObjectID);
    }

    public static void BossPresentationBeholsterAfterChargeVfx(VFXPool __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || __instance == null) return;
        if (p.bossPresentationBeholsterBody == null) return;
        if (ReferenceEquals(__instance, p.bossPresentationBeholsterBody.chargeUpVfx)) p.RecordBossPresentationBeholsterVfx("up");
        else if (ReferenceEquals(__instance, p.bossPresentationBeholsterBody.chargeDownVfx)) p.RecordBossPresentationBeholsterVfx("down");
    }

    public static void BossPresentationBeholsterAfterPrecharge(BeholsterController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || !p.IsBossPresentationBeholsterBody(__instance)) return;
        p.RecordBossPresentationBeholsterCycle("precharge", __instance);
    }

    public static void BossPresentationBeholsterAfterCharge(BeholsterController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || !p.IsBossPresentationBeholsterBody(__instance)) return;
        p.RecordBossPresentationBeholsterCycle("charge", __instance);
    }

    public static void BossPresentationBeholsterAfterStartFiring(BeholsterController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || !p.IsBossPresentationBeholsterBody(__instance)) return;
        p.RecordBossPresentationBeholsterCycle("start", __instance);
        p.RecordBossPresentationBeholsterBeam(__instance, "start");
    }

    public static void BossPresentationBeholsterAfterStopFiring(BeholsterController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || !p.IsBossPresentationBeholsterBody(__instance)) return;
        p.RecordBossPresentationBeholsterCycle("stop", __instance);
    }

    public static void BossPresentationBeholsterAfterOnDamaged(BeholsterController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || !p.IsBossPresentationBeholsterBody(__instance)) return;
        // The controller's own teardown branch only runs when the damage brought the health to zero
        // (line 215), so this is read after the original's own work, never substituted for it.
        bool beamGone = BossPresentationBeholsterLaserBeamField == null
            || BossPresentationBeholsterLaserBeamField.GetValue(__instance) == null;
        bool firing = BossPresentationBeholsterFlag(BossPresentationBeholsterFiringLaserField, __instance);
        if (beamGone && !firing)
        {
            p.bossPresentationBeholsterBeamTeardownObserved++;
            p.Log("BEHOLSTER OnDamaged teardown frame=" + Time.frameCount + " beamGone=" + beamGone
                + " firing=" + firing);
        }
        p.bossPresentationBeholsterDamagedTeardownRan = beamGone && !firing;
    }

    public static void BossPresentationBeholsterAfterBeamDestroy(BasicBeamController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || __instance == null) return;
        if (p.bossPresentationBeholsterBeamDestroyTick < 0) p.bossPresentationBeholsterBeamDestroyTick = Time.frameCount;
        if (p.bossPresentationBeholsterDeathTick >= 0) p.bossPresentationBeholsterBeamDestroyedAfterDeath++;
        for (int i = 0; i < p.bossPresentationBeholsterBeams.Count; i++)
        {
            BossPresentationBeholsterBeam row = p.bossPresentationBeholsterBeams[i];
            if (row.destroyFrame >= 0) continue;
            row.destroyFrame = Time.frameCount;
            row.destroySeconds = Time.realtimeSinceStartup - p.bossPresentationBeholsterStarted;
            row.state = (int)__instance.State;
            break;
        }
        p.Log("BEHOLSTER beam DestroyBeam frame=" + Time.frameCount + " origin="
            + __instance.Origin.ToString() + " state=" + __instance.State);
    }

    public static void BossPresentationBeholsterAfterTentacleStartFiring(BeholsterTentacleController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2) return;
        p.RecordBossPresentationBeholsterTentacleFire(__instance, "start");
    }

    public static void BossPresentationBeholsterAfterTentacleSingleFire(BeholsterTentacleController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2) return;
        p.RecordBossPresentationBeholsterTentacleFire(__instance, "single");
    }

    public static void BossPresentationBeholsterBeforeDie(HealthHaver __instance, Vector2 finalDamageDirection)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || __instance == null) return;
        if (p.bossPresentationBeholsterActor == null
            || !ReferenceEquals(__instance, p.bossPresentationBeholsterActor.healthHaver)) return;
        p.bossPresentationBeholsterDeathTick = Time.frameCount;
        p.bossPresentationBeholsterDeathViaHealthHaver = true;
        p.Log("BEHOLSTER death HealthHaver.Die frame=" + Time.frameCount + " health="
            + __instance.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture) + " armor="
            + __instance.Armor.ToString("R", CultureInfo.InvariantCulture) + " bossBar=" + __instance.bossHealthBar);
    }

    public static void BossPresentationBeholsterAfterDeathAnimationComplete(HealthHaver __instance,
        tk2dSpriteAnimator spriteAnimator, tk2dSpriteAnimationClip clip)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossPresentationBeholsterRunning2 || __instance == null) return;
        if (p.bossPresentationBeholsterActor == null
            || !ReferenceEquals(__instance, p.bossPresentationBeholsterActor.healthHaver)) return;
        p.bossPresentationBeholsterDeathAnimCompleted = true;
        p.bossPresentationBeholsterDeathAnimTick = Time.frameCount;
        p.Log("BEHOLSTER death animation complete frame=" + Time.frameCount + " clip="
            + (clip == null ? "-" : clip.name));
    }

    private bool IsBossPresentationBeholsterBody(BeholsterController controller)
    {
        return controller != null && bossPresentationBeholsterBody != null
            && ReferenceEquals(controller, bossPresentationBeholsterBody);
    }

    private static bool BossPresentationBeholsterFlag(FieldInfo field, object target)
    {
        if (field == null || target == null) return false;
        object value = field.GetValue(target);
        return value != null && (bool)value;
    }

    private static float BossPresentationBeholsterFloat(FieldInfo field, object target)
    {
        if (field == null || target == null) return float.NaN;
        object value = field.GetValue(target);
        return value == null ? float.NaN : Convert.ToSingle(value, CultureInfo.InvariantCulture);
    }

    private static string BossPresentationBeholsterClip(AIAnimator animator)
    {
        if (animator == null || animator.spriteAnimator == null || animator.spriteAnimator.CurrentClip == null) return null;
        return animator.spriteAnimator.CurrentClip.name;
    }

    // ------------------------------------------------------------------ recorders

    private void RecordBossPresentationBeholsterAudio(string eventName, GameObject target)
    {
        bossPresentationBeholsterAudioPosts++;
        bool tracked = eventName == BossPresentationBeholsterMusicEvent || eventName == BossPresentationBeholsterCardEvent
            || eventName == BossPresentationBeholsterPrechargeEvent || eventName == BossPresentationBeholsterChargeEvent
            || eventName == BossPresentationBeholsterShotEvent || eventName == BossPresentationBeholsterLoopStopEvent
            || eventName == BossPresentationBeholsterDeathEvent || eventName == BossPresentationBeholsterPlayerDeathEvent;
        if (!tracked)
        {
            bossPresentationBeholsterUntrackedAudioPosts++;
            return;
        }
        if (eventName == BossPresentationBeholsterLoopStopEvent && bossPresentationBeholsterLoopStopTick < 0)
            bossPresentationBeholsterLoopStopTick = Time.frameCount;
        // The death audio the ticket asks to bind: the original posts Play_ENM_death for the boss
        // (HealthHaver.cs:817) and Play_CHR_general_death_01 for a character (line 818). Either one
        // observed at the real callsite is the identity; if neither ever appears the death sequence is
        // recorded as unobserved rather than assumed.
        if (eventName == BossPresentationBeholsterDeathEvent || eventName == BossPresentationBeholsterPlayerDeathEvent)
            bossPresentationBeholsterDeathAudioSeen = true;
        if (bossPresentationBeholsterAudio.Count >= BossPresentationBeholsterMaximumAudioRows)
        {
            bossPresentationBeholsterAudioRowsDropped++;
            return;
        }
        bossPresentationBeholsterAudio.Add(new BossPresentationBeholsterAudio {
            ordinal = bossPresentationBeholsterAudio.Count, eventName = eventName, frame = Time.frameCount,
            seconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted,
            isStop = eventName.StartsWith("Stop_", StringComparison.Ordinal),
            objectName = target == null ? null : target.name });
        Log("BEHOLSTER audio event=" + eventName + " frame=" + Time.frameCount
            + " object=" + (target == null ? "-" : target.name));
    }

    private void RecordBossPresentationBeholsterVfx(string pool)
    {
        if (pool == "up") bossPresentationBeholsterChargeUpVfxSeen = true;
        else bossPresentationBeholsterChargeDownVfxSeen = true;
        if (bossPresentationBeholsterVfx.Count >= BossPresentationBeholsterMaximumVfxRows)
        {
            bossPresentationBeholsterVfxRowsDropped++;
            return;
        }
        bossPresentationBeholsterVfx.Add(new BossPresentationBeholsterVfx {
            ordinal = bossPresentationBeholsterVfx.Count, frame = Time.frameCount, pool = pool,
            seconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted });
        Log("BEHOLSTER charge vfx pool=" + pool + " frame=" + Time.frameCount);
    }

    private void RecordBossPresentationBeholsterCycle(string kind, BeholsterController controller)
    {
        if (kind == "precharge") { bossPresentationBeholsterChargeClipSeen = bossPresentationBeholsterChargeClipSeen
            || BossPresentationBeholsterClip(controller.aiAnimator) == BossPresentationBeholsterChargeClip; }
        bool firing = BossPresentationBeholsterFlag(BossPresentationBeholsterFiringLaserField, controller);
        bool active = BossPresentationBeholsterFlag(BossPresentationBeholsterLaserActiveField, controller);
        if (firing) bossPresentationBeholsterEyelaserClipSeen = bossPresentationBeholsterEyelaserClipSeen
            || BossPresentationBeholsterClip(controller.aiAnimator) == BossPresentationBeholsterEyelaserClip;
        if (active) bossPresentationBeholsterLaserActiveSeen = true;
        if (bossPresentationBeholsterCycleRows.Count >= BossPresentationBeholsterMaximumCycleRows)
        {
            bossPresentationBeholsterCycleRowsDropped++;
            return;
        }
        bossPresentationBeholsterCycleRows.Add(ChancebulonObject("kind", kind, "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossPresentationBeholsterStarted,
            "source", bossPresentationBeholsterDriverCycle ? "driver" : "native",
            "facing", controller.aiAnimator == null ? float.NaN : controller.aiAnimator.FacingDirection,
            "clip", BossPresentationBeholsterClip(controller.aiAnimator),
            "laserActive", active, "firingLaser", firing,
            "beam", BossPresentationBeholsterLaserBeamField == null
                ? false : BossPresentationBeholsterLaserBeamField.GetValue(controller) != null));
    }

    private void RecordBossPresentationBeholsterBeam(BeholsterController controller, string kind)
    {
        BasicBeamController beam = BossPresentationBeholsterLaserBeamField == null
            ? null : BossPresentationBeholsterLaserBeamField.GetValue(controller) as BasicBeamController;
        if (beam == null) return;
        bossPresentationBeholsterBeamSeen = true;
        // Read before the table's own bound is consulted, so a full row table still records that the
        // live beam's IgnoreRigidbodes list was really read.
        bossPresentationBeholsterIgnoreBossesRead = true;
        bossPresentationBeholsterIgnoreBossesPeak = Math.Max(bossPresentationBeholsterIgnoreBossesPeak,
            beam.IgnoreRigidbodes == null ? 0 : beam.IgnoreRigidbodes.Count);
        if (kind == "start") bossPresentationBeholsterEyelaserClipSeen = bossPresentationBeholsterEyelaserClipSeen
            || BossPresentationBeholsterClip(controller.aiAnimator) == BossPresentationBeholsterEyelaserClip;
        if (bossPresentationBeholsterBeams.Count >= BossPresentationBeholsterMaximumBeamRows)
        {
            bossPresentationBeholsterBeamRowsDropped++;
            return;
        }
        BossPresentationBeholsterBeam row = new BossPresentationBeholsterBeam {
            ordinal = bossPresentationBeholsterBeams.Count, frame = Time.frameCount, kind = kind,
            seconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted,
            angle = controller.LaserAngle, originX = beam.Origin.x, originY = beam.Origin.y,
            heightOffset = beam.HeightOffset, rampHeightOffset = beam.RampHeightOffset,
            hitsPlayers = beam.HitsPlayers, hitsEnemies = beam.HitsEnemies,
            continueToWall = beam.ContinueBeamArtToWall, state = (int)beam.State,
            ignoredBosses = beam.IgnoreRigidbodes == null ? 0 : beam.IgnoreRigidbodes.Count };
        if (row.hitsPlayers) bossPresentationBeholsterHitPlayers = true;
        if (row.hitsEnemies) bossPresentationBeholsterHitEnemies = true;
        if (row.continueToWall) bossPresentationBeholsterContinueToWall = true;
        if (!BossPresentationBeholsterFinite(row.angle)) return;
        // The beam's starting point is asserted every frame it is live, in
        // ObserveBossPresentationBeholsterBeamFrame, where the live origin is compared against the original's
        // own ellipse arithmetic recomputed from the live component's serialized numbers.
        bossPresentationBeholsterBeams.Add(row);
        Log("BEHOLSTER beam " + kind + " frame=" + Time.frameCount + " angle="
            + row.angle.ToString("R", CultureInfo.InvariantCulture) + " origin=" + beam.Origin.ToString()
            + " height=" + row.heightOffset.ToString("R", CultureInfo.InvariantCulture)
            + " ramp=" + row.rampHeightOffset.ToString("R", CultureInfo.InvariantCulture)
            + " hitsPlayers=" + row.hitsPlayers + " hitsEnemies=" + row.hitsEnemies
            + " toWall=" + row.continueToWall + " state=" + row.state
            + " ignore=" + row.ignoredBosses);
    }

    private void RecordBossPresentationBeholsterTentacleFire(BeholsterTentacleController tentacle, string kind)
    {
        if (tentacle == null) return;
        BossPresentationBeholsterTentacle row = bossPresentationBeholsterTentacleRowFor(tentacle);
        if (row != null)
        {
            if (kind == "start") row.fires++;
            else row.singleFires++;
            if (row.firstFireFrame < 0)
            {
                row.firstFireFrame = Time.frameCount;
                row.firstFireSeconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted;
            }
            row.lastFireFrame = Time.frameCount;
            row.lastFireSeconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted;
        }
        if (bossPresentationBeholsterTentacleFires.Count >= BossPresentationBeholsterMaximumTentacleFires)
        {
            bossPresentationBeholsterTentacleFiresDropped++;
            return;
        }
        Gun gun = BossPresentationBeholsterTentacleGunField == null ? null
            : BossPresentationBeholsterTentacleGunField.GetValue(tentacle) as Gun;
        bossPresentationBeholsterTentacleFires.Add(ChancebulonObject("ordinal", bossPresentationBeholsterTentacleFires.Count,
            "kind", kind, "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossPresentationBeholsterStarted,
            "ordinalOfTentacle", row == null ? -1 : row.ordinal,
            "gun", gun == null ? null : gun.name,
            "gunId", tentacle.GunId,
            "gunAngle", BossPresentationBeholsterFloat(BossPresentationBeholsterTentacleGunAngleField, tentacle),
            "ready", tentacle.IsReady,
            "fireTime", tentacle.FireTime, "shotCooldown", tentacle.ShotCooldown, "cooldown", tentacle.Cooldown));
        Log("BEHOLSTER tentacle " + kind + " frame=" + Time.frameCount + " gunId=" + tentacle.GunId
            + " ready=" + tentacle.IsReady);
    }

    // ------------------------------------------------------------------ per-frame observation

    private void ObserveBossPresentationBeholsterFrame()
    {
        if (!bossPresentationBeholsterRunning2) return;
        if (projectileCasePhase == 2)
        {
            bossPresentationBeholsterWindowFrames++;
            if (bossPresentationBeholsterSawRunning) bossPresentationBeholsterWindowIntroFrames++;
            if (bossPresentationBeholsterBody != null)
            {
                if (BattleIntroBeholsterLaserActive()) bossPresentationBeholsterWindowLaserFrames++;
                if (BossPresentationBeholsterLaserBeamField != null
                    && BossPresentationBeholsterLaserBeamField.GetValue(bossPresentationBeholsterBody) != null)
                    bossPresentationBeholsterWindowBeamFrames++;
                if (bossPresentationBeholsterBody.sprite != null && bossPresentationBeholsterBody.sprite.renderer != null
                    && bossPresentationBeholsterBody.sprite.renderer.enabled) bossPresentationBeholsterWindowBodyFrames++;
            }
            if (BossPresentationBeholsterFiringTentacles() > 0) bossPresentationBeholsterWindowTentacleFrames++;
        }
        if (role == "A") ObserveBossPresentationBeholsterIntro();
        if (bossPresentationBeholsterBody != null) ObserveBossPresentationBeholsterBody();
        if (role == "B") ObserveBossPresentationBeholsterClient();
    }

    private bool BattleIntroBeholsterLaserActive()
    {
        return bossPresentationBeholsterBody != null
            && BossPresentationBeholsterFlag(BossPresentationBeholsterLaserActiveField, bossPresentationBeholsterBody);
    }

    private int BossPresentationBeholsterFiringTentacles()
    {
        if (bossPresentationBeholsterActor == null) return 0;
        int firing = 0;
        BeholsterTentacleController[] tentacles =
            bossPresentationBeholsterActor.GetComponentsInChildren<BeholsterTentacleController>();
        for (int i = 0; i < tentacles.Length; i++)
        {
            if (tentacles[i] == null) continue;
            Gun gun = BossPresentationBeholsterTentacleGunField == null ? null
                : BossPresentationBeholsterTentacleGunField.GetValue(tentacles[i]) as Gun;
            if (gun != null && gun.IsFiring) firing++;
        }
        return firing;
    }

    private void ObserveBossPresentationBeholsterIntro()
    {
        if (bossPresentationBeholsterIntro == null || BossPresentationBeholsterIntroRunningField == null) return;
        bool running = (bool)BossPresentationBeholsterIntroRunningField.GetValue(bossPresentationBeholsterIntro);
        if (running)
        {
            bossPresentationBeholsterSawRunning = true;
            bossPresentationBeholsterIntroFrames++;
        }
        if (bossPresentationBeholsterSawRunning && !running && !bossPresentationBeholsterIntroCompleted)
        {
            bossPresentationBeholsterIntroCompleted = true;
            bossPresentationBeholsterIntroEndFrame = Time.frameCount;
            bossPresentationBeholsterIntroEndSeconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted;
            Log("BEHOLSTER intro completed frame=" + Time.frameCount + " phase=" + BossPresentationBeholsterIntroPhase());
        }
        object waiting = BossPresentationBeholsterIntroAwaitingCardField == null ? null
            : BossPresentationBeholsterIntroAwaitingCardField.GetValue(bossPresentationBeholsterIntro);
        if (waiting != null && (bool)waiting) bossPresentationBeholsterSawAwaitingCard = true;
        object specific = BossPresentationBeholsterIntroSpecificField == null ? null
            : BossPresentationBeholsterIntroSpecificField.GetValue(bossPresentationBeholsterIntro);
        if (specific == null) bossPresentationBeholsterSpecificIntroAbsent = true;
        else bossPresentationBeholsterSpecificIntroPresent = true;
        if (BossPresentationBeholsterIntroPhase() == BossPresentationBeholsterBossCardPhase) bossPresentationBeholsterCardSeen = true;
        RecordBossPresentationBeholsterPhaseRow();
    }

    private int BossPresentationBeholsterIntroPhase()
    {
        if (bossPresentationBeholsterIntro == null || BossPresentationBeholsterIntroPhaseField == null) return -1;
        object value = BossPresentationBeholsterIntroPhaseField.GetValue(bossPresentationBeholsterIntro);
        if (value == null) return -1;
        try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    // The row is keyed by the generic entrance's own phase counter, so every observation the ticket
    // asks for is attributed to the phase the original really reported on that frame.
    private void RecordBossPresentationBeholsterPhaseRow()
    {
        int phase = BossPresentationBeholsterIntroPhase();
        if (phase < 0) return;
        if (phase >= BossPresentationBeholsterPhaseCount || phase < 0) bossPresentationBeholsterUnknownPhases++;
        BossPresentationBeholsterPhase row = null;
        for (int i = 0; i < bossPresentationBeholsterPhases.Count; i++)
            if (bossPresentationBeholsterPhases[i].phase == phase) { row = bossPresentationBeholsterPhases[i]; break; }
        if (row == null)
        {
            if (bossPresentationBeholsterPhases.Count >= BossPresentationBeholsterMaximumPhases)
            {
                bossPresentationBeholsterPhaseRowsDropped++;
                return;
            }
            row = new BossPresentationBeholsterPhase { phase = phase };
            bossPresentationBeholsterPhases.Add(row);
            bossPresentationBeholsterPhases.Sort(delegate(BossPresentationBeholsterPhase a, BossPresentationBeholsterPhase b) {
                return a.phase - b.phase;
            });
        }
        string clip = BossPresentationBeholsterClip(bossPresentationBeholsterBody == null ? null : bossPresentationBeholsterBody.aiAnimator);
        if (row.firstFrame < 0)
        {
            row.firstFrame = Time.frameCount;
            row.firstSeconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted;
            row.firstClip = clip;
        }
        row.lastFrame = Time.frameCount;
        row.lastSeconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted;
        row.lastClip = clip;
        row.frames++;
        if (clip != null && !row.clips.Contains(clip))
        {
            if (row.clips.Count < BossPresentationBeholsterMaximumPhaseClips) row.clips.Add(clip);
            else { row.clipsDropped++; bossPresentationBeholsterClipDrops++; }
        }
        if (bossPresentationBeholsterSawRunning) row.introFrames++;
        if (phase == BossPresentationBeholsterBossCardPhase && bossPresentationBeholsterSawAwaitingCard) row.bossCardFrames++;
    }

    private BossPresentationBeholsterPhase BossPresentationBeholsterPhaseRowFor(int phase)
    {
        if (phase < 0) return null;
        for (int i = 0; i < bossPresentationBeholsterPhases.Count; i++)
            if (bossPresentationBeholsterPhases[i].phase == phase) return bossPresentationBeholsterPhases[i];
        return null;
    }

    private void ObserveBossPresentationBeholsterBody()
    {
        BossPresentationBeholsterPhase row = BossPresentationBeholsterPhaseRowFor(BossPresentationBeholsterIntroPhase());
        BeholsterController body = bossPresentationBeholsterBody;
        if (row != null)
        {
            if (BossPresentationBeholsterFlag(BossPresentationBeholsterLaserActiveField, body)) row.laserActiveFrames++;
            if (BossPresentationBeholsterFlag(BossPresentationBeholsterFiringLaserField, body)) row.firingLaserFrames++;
            if (BossPresentationBeholsterLaserBeamField != null && BossPresentationBeholsterLaserBeamField.GetValue(body) != null)
                row.beamPresentFrames++;
            if (body.sprite != null && body.sprite.renderer != null)
            {
                if (body.sprite.renderer.enabled) row.rendererFrames++;
                float facing = body.aiAnimator == null ? float.NaN : body.aiAnimator.FacingDirection;
                if (float.IsNaN(row.firstFacing)) row.firstFacing = facing;
                row.lastFacing = facing;
                if (!float.IsNaN(facing))
                {
                    row.minFacing = float.IsNaN(row.minFacing) ? facing : Mathf.Min(row.minFacing, facing);
                    row.maxFacing = float.IsNaN(row.maxFacing) ? facing : Mathf.Max(row.maxFacing, facing);
                }
            }
        }
        ObserveBossPresentationBeholsterEye(row);
        ObserveBossPresentationBeholsterTentacles();
        ObserveBossPresentationBeholsterBeamFrame();
        ObserveBossPresentationBeholsterFacing();
    }

    // The original's own FacingDirection writes: PrechargeFiringLaser pins it to +-90 (line 245),
    // StartFiringLaser locks it while the beam is up, and the pupil tracking below only runs while
    // the idle clip is playing.
    private void ObserveBossPresentationBeholsterFacing()
    {
        if (bossPresentationBeholsterBody == null || bossPresentationBeholsterBody.aiAnimator == null) return;
        float facing = bossPresentationBeholsterBody.aiAnimator.FacingDirection;
        if (Mathf.Abs(BraveMathCollege.ClampAngle180(facing) - 90f) <= .5f
            || Mathf.Abs(BraveMathCollege.ClampAngle180(facing) + 90f) <= .5f) bossPresentationBeholsterGroundFacingSeen = true;
        if (Mathf.Abs(BraveMathCollege.ClampAngle360(facing)) <= .5f) bossPresentationBeholsterUpFacingSeen = true;
    }

    // The eye sprite the original's own LateUpdate resolved, and the pupil local position its own
    // Update wrote. Neither is re-derived: both are read off the live component.
    private void ObserveBossPresentationBeholsterEye(BossPresentationBeholsterPhase row)
    {
        if (bossPresentationBeholsterBody == null) return;
        tk2dSprite eye = bossPresentationBeholsterBody.eyeSprite;
        tk2dSprite pupil = bossPresentationBeholsterBody.pupilSprite;
        if (eye != null)
        {
            bossPresentationBeholsterEyeSwapSeen = bossPresentationBeholsterEyeSwapSeen || eye.renderer != null;
            if (row != null)
            {
                if (eye.renderer != null && eye.renderer.enabled) row.eyeEnabledFrames++;
                else row.eyeDisabledFrames++;
                bool known = false;
                for (int i = 0; i < row.eyeIds.Count; i++) if (row.eyeIds[i] == eye.spriteId) { known = true; break; }
                if (!known)
                {
                    if (row.eyeIds.Count < BossPresentationBeholsterMaximumEyeIds) row.eyeIds.Add(eye.spriteId);
                    else { row.eyeIdsDropped++; bossPresentationBeholsterEyeIdDrops++; }
                }
            }
        }
        if (pupil == null || pupil.transform == null || row == null) return;
        Vector3 local = pupil.transform.localPosition;
        row.pupilSamples++;
        if (float.IsNaN(row.pupilFirstX))
        {
            row.pupilFirstX = local.x;
            row.pupilFirstY = local.y;
        }
        if (row.pupilLastX != local.x || row.pupilLastY != local.y)
        {
            row.pupilMovedFrames++;
            bossPresentationBeholsterPupilMoved = true;
        }
        row.pupilLastX = local.x;
        row.pupilLastY = local.y;
        row.pupilMinX = float.IsNaN(row.pupilMinX) ? local.x : Mathf.Min(row.pupilMinX, local.x);
        row.pupilMaxX = float.IsNaN(row.pupilMaxX) ? local.x : Mathf.Max(row.pupilMaxX, local.x);
        row.pupilMinY = float.IsNaN(row.pupilMinY) ? local.y : Mathf.Min(row.pupilMinY, local.y);
        row.pupilMaxY = float.IsNaN(row.pupilMaxY) ? local.y : Mathf.Max(row.pupilMaxY, local.y);
    }

    // The tentacles the ticket names, each read from its own component: the Gun the original
    // instantiated from PickupObjectDatabase.GetById(GunId), its aim rotation and its own timers.
    private void ObserveBossPresentationBeholsterTentacles()
    {
        for (int i = 0; i < bossPresentationBeholsterTentacles.Count; i++)
        {
            BossPresentationBeholsterTentacle row = bossPresentationBeholsterTentacles[i];
            if (row == null || row.instance == null) continue;
            BeholsterTentacleController tentacle = row.instance;
            Gun gun = BossPresentationBeholsterTentacleGunField == null ? null
                : BossPresentationBeholsterTentacleGunField.GetValue(tentacle) as Gun;
            if (gun != null)
            {
                if (row.gunName == null)
                {
                    row.gunName = gun.name;
                    row.gunSprite = gun.sprite == null ? null : gun.sprite.name;
                }
                row.gunPresentFrames++;
                if (gun.sprite != null && gun.sprite.renderer != null && gun.sprite.renderer.enabled)
                    row.gunSpriteFrames++;
            }
            if (tentacle.IsReady) row.readyFrames++;
            else row.blockedFrames++;
            float angle = BossPresentationBeholsterFloat(BossPresentationBeholsterTentacleGunAngleField, tentacle);
            if (float.IsNaN(row.gunAngleFirst)) row.gunAngleFirst = angle;
            row.gunAngleLast = angle;
            row.gunFlipped = BossPresentationBeholsterFlag(BossPresentationBeholsterTentacleGunFlippedField, tentacle);
            if (float.IsNaN(row.fireTimerFirst)) row.fireTimerFirst =
                BossPresentationBeholsterFloat(BossPresentationBeholsterTentacleFireTimerField, tentacle);
            row.fireTimerLast = BossPresentationBeholsterFloat(BossPresentationBeholsterTentacleFireTimerField, tentacle);
            if (float.IsNaN(row.cooldownFirst)) row.cooldownFirst =
                BossPresentationBeholsterFloat(BossPresentationBeholsterTentacleCooldownField, tentacle);
            row.cooldownLast = BossPresentationBeholsterFloat(BossPresentationBeholsterTentacleCooldownField, tentacle);
        }
    }

    private BossPresentationBeholsterTentacle bossPresentationBeholsterTentacleRowFor(BeholsterTentacleController tentacle)
    {
        for (int i = 0; i < bossPresentationBeholsterTentacles.Count; i++)
            if (bossPresentationBeholsterTentacles[i] != null
                && ReferenceEquals(bossPresentationBeholsterTentacles[i].instance, tentacle))
                return bossPresentationBeholsterTentacles[i];
        return null;
    }

    // The beam's own live origin, sampled once per frame while it exists, and compared against the
    // original's own ellipse arithmetic recomputed from the live component's serialized numbers.
    private void ObserveBossPresentationBeholsterBeamFrame()
    {
        if (bossPresentationBeholsterBody == null || BossPresentationBeholsterLaserBeamField == null) return;
        BasicBeamController beam = BossPresentationBeholsterLaserBeamField.GetValue(bossPresentationBeholsterBody) as BasicBeamController;
        if (beam == null) return;
        if (bossPresentationBeholsterLaserFrames.Count >= BossPresentationBeholsterMaximumLaserFrames)
        {
            bossPresentationBeholsterLaserFrameRowsDropped++;
            return;
        }
        Vector2 origin = beam.Origin;
        if (!BossPresentationBeholsterFinite(origin.x) || !BossPresentationBeholsterFinite(origin.y)) return;
        float angle = bossPresentationBeholsterBody.LaserAngle;
        float clamped = BraveMathCollege.ClampAngle360(angle);
        float radians = clamped * ((float)Math.PI / 180f);
        float tan = Mathf.Tan(radians);
        float sign = clamped > 90f && clamped < 270f ? -1f : 1f;
        float denominator = Mathf.Sqrt(bossPresentationBeholsterFiringEllipseB * bossPresentationBeholsterFiringEllipseB
            + bossPresentationBeholsterFiringEllipseA * bossPresentationBeholsterFiringEllipseA * (tan * tan));
        float expectX = bossPresentationBeholsterBody.transform.position.x + bossPresentationBeholsterFiringEllipseCenterX;
        float expectY = bossPresentationBeholsterBody.transform.position.y + bossPresentationBeholsterFiringEllipseCenterY;
        if (denominator > .0001f)
        {
            expectX += sign * bossPresentationBeholsterFiringEllipseA * bossPresentationBeholsterFiringEllipseB / denominator;
            expectY += sign * bossPresentationBeholsterFiringEllipseA * bossPresentationBeholsterFiringEllipseB * tan / denominator;
        }
        bossPresentationBeholsterOriginSamples++;
        if (Mathf.Abs(origin.x - expectX) > .25f || Mathf.Abs(origin.y - expectY) > .25f)
            bossPresentationBeholsterOriginMismatches++;
        if (float.IsNaN(bossPresentationBeholsterOriginsMin)) bossPresentationBeholsterOriginsMin = origin.y;
        bossPresentationBeholsterOriginsMin = Mathf.Min(bossPresentationBeholsterOriginsMin, origin.y);
        bossPresentationBeholsterOriginsMax = float.IsNaN(bossPresentationBeholsterOriginsMax)
            ? origin.y : Mathf.Max(bossPresentationBeholsterOriginsMax, origin.y);
        bossPresentationBeholsterLaserFrames.Add(ChancebulonObject(
            "frame", Time.frameCount, "seconds", Time.realtimeSinceStartup - bossPresentationBeholsterStarted,
            "angle", angle, "originX", origin.x, "originY", origin.y,
            "expectX", expectX, "expectY", expectY,
            "heightOffset", beam.HeightOffset, "rampHeightOffset", beam.RampHeightOffset,
            "state", (int)beam.State, "hitsPlayers", beam.HitsPlayers, "hitsEnemies", beam.HitsEnemies,
            "continueBeamArtToWall", beam.ContinueBeamArtToWall));
    }

    // ------------------------------------------------------------------ product-side (client) observation

    private void ObserveBossPresentationBeholsterClient()
    {
        IDictionary introSprites = Field<IDictionary>("bossIntroSprites");
        IDictionary frames = Field<IDictionary>("bossFrames");
        IDictionary seen = Field<IDictionary>("bossIntroPhaseSeen");
        bossPresentationBeholsterClientIntroSprites = introSprites == null ? 0 : introSprites.Count;
        bossPresentationBeholsterClientBossFrames = frames == null ? 0 : frames.Count;
        if (seen != null)
            foreach (DictionaryEntry entry in seen)
            {
                int phase = Convert.ToInt32(entry.Value, CultureInfo.InvariantCulture);
                if (phase > bossPresentationBeholsterClientPhaseSeen) bossPresentationBeholsterClientPhaseSeen = phase;
            }
        // The product's own 0xB2 charge channel (src/EtgMultiplayerBeholsterCharge.cs): the owner
        // table the authority fills and the replica views the client really drew.
        IDictionary owners = Field<IDictionary>("chargeOwners");
        IDictionary views = Field<IDictionary>("chargeViews");
        bossPresentationBeholsterClientChargeOwners = owners == null ? 0 : owners.Count;
        bossPresentationBeholsterClientChargeViews = views == null ? 0 : views.Count;
        bossPresentationBeholsterClientChargeErrors = Field<int>("chargeErrors") + Field<int>("chargeResourceErrors");
        IDictionary replay = Member<IDictionary>(Member<object>(mod, "chargeReplay"), "frames");
        bossPresentationBeholsterClientChargeSequences = replay == null ? 0 : replay.Count;
        bossPresentationBeholsterClientChargeSequenceRaw = Field<uint>("chargeSequence");
        if (views != null)
            foreach (DictionaryEntry entry in views)
            {
                object view = entry.Value;
                if (view == null) continue;
                IDictionary sprites = Member<IDictionary>(view, "sprites");
                int count = sprites == null ? 0 : sprites.Count;
                if (count > bossPresentationBeholsterClientChargePartsPeak) bossPresentationBeholsterClientChargePartsPeak = count;
                if (Time.realtimeSinceStartup - bossPresentationBeholsterLastReplicaSnapshotAt < 1f) continue;
                if (bossPresentationBeholsterReplicaSnapshots.Count >= BossPresentationBeholsterMaximumReplicaSnapshots)
                {
                    bossPresentationBeholsterReplicaSnapshotsDropped++;
                    bossPresentationBeholsterLastReplicaSnapshotAt = Time.realtimeSinceStartup;
                    continue;
                }
                bossPresentationBeholsterLastReplicaSnapshotAt = Time.realtimeSinceStartup;
                BossPresentationBeholsterReplicaSnapshot snapshot = new BossPresentationBeholsterReplicaSnapshot {
                    ordinal = bossPresentationBeholsterReplicaSnapshotOrdinal++, frame = Time.frameCount,
                    seconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted,
                    parts = Math.Min(count, BossPresentationBeholsterMaximumReplicaParts),
                    enemy = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture),
                    bodySpriteId = -1 };
                tk2dSprite body = Member<tk2dSprite>(view, "body");
                if (body != null)
                {
                    snapshot.bodySpriteId = body.spriteId;
                    snapshot.bodySprite = body.name;
                    snapshot.bodyScaleX = body.scale.x;
                    snapshot.bodyScaleY = body.scale.y;
                    snapshot.visible = body.renderer != null && body.renderer.enabled;
                }
                bossPresentationBeholsterReplicaSnapshots.Add(snapshot);
                bossPresentationBeholsterClientReplicaSnapshots++;
            }
        // The client must not be executing the original entrance itself.
        if (bossPresentationBeholsterClientNativeIntroRunning) return;
        foreach (object candidate in UnityEngine.Object.FindObjectsOfType(typeof(GenericIntroDoer)))
        {
            GenericIntroDoer intro = candidate as GenericIntroDoer;
            if (intro == null || BossPresentationBeholsterIntroRunningField == null) continue;
            if ((bool)BossPresentationBeholsterIntroRunningField.GetValue(intro))
                bossPresentationBeholsterClientNativeIntroRunning = true;
        }
    }

    // ------------------------------------------------------------------ capture

    private bool BossPresentationBeholsterCaptureDue()
    {
        if (!bossPresentationBeholsterRunning2) return false;
        // The capture budget is a real bound. A moment that would have qualified (a live laser, a
        // live tentacle volley, a live entrance or the death) after the budget was spent is not
        // silently skipped: the exhaustion is stamped once, with the frame it happened on, so the
        // picture set's own truncation is visible in the evidence and in the screenVisible group.
        if (bossPresentationBeholsterInFireCaptures.Count >= BossPresentationBeholsterCaptureLimit)
        {
            if (!bossPresentationBeholsterCapturesTruncated)
            {
                bossPresentationBeholsterCapturesTruncated = true;
                bossPresentationBeholsterCapturesTruncatedFrame = Time.frameCount;
                bossPresentationBeholsterCapturesTruncatedSeconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted;
            }
            return false;
        }
        if (Time.realtimeSinceStartup < bossPresentationBeholsterNextCaptureAt) return false;
        return BossPresentationBeholsterSequenceLive();
    }

    // "The sequence is live right now" is read from THIS peer's own objects. On the authority that is
    // the real entrance/laser/tentacles/death; on the client it is the replica it really holds (a
    // replicated entrance sprite, a replicated phase, or a replicated charge part), because the
    // authority's objects do not exist on the client and must never be read from there.
    private bool BossPresentationBeholsterSequenceLive()
    {
        if (role == "B")
            return bossPresentationBeholsterClientIntroSprites > 0 || bossPresentationBeholsterClientPhaseSeen >= 0
                || bossPresentationBeholsterClientChargeViews > 0 || bossPresentationBeholsterClientChargePartsPeak > 0;
        return bossPresentationBeholsterSawRunning || BattleIntroBeholsterLaserActive()
            || BossPresentationBeholsterFiringTentacles() > 0 || bossPresentationBeholsterDeathTick >= 0;
    }

    private IEnumerator CaptureBossPresentationBeholsterInFire(string tag)
    {
        if (!bossPresentationBeholsterRunning2) yield break;
        if (!BossPresentationBeholsterSequenceLive()) yield break;
        string name = "beholster-" + role + "-" + tag + "-"
            + (bossPresentationBeholsterInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        bossPresentationBeholsterNextCaptureAt = Time.realtimeSinceStartup + BossPresentationBeholsterCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { bossPresentationBeholsterCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "introPhase", BossPresentationBeholsterIntroPhase(),
            "laserActive", BattleIntroBeholsterLaserActive(),
            "tentaclesFiring", BossPresentationBeholsterFiringTentacles(),
            "replicaIntroSprites", bossPresentationBeholsterClientIntroSprites,
            "replicaPhaseSeen", bossPresentationBeholsterClientPhaseSeen,
            "replicaChargeParts", bossPresentationBeholsterClientChargePartsPeak,
            "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        bossPresentationBeholsterInFireCaptures.Add(row);
        bossPresentationBeholsterCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("BEHOLSTER capture error=" + error); bossPresentationBeholsterCaptureFailed++; yield break; }
        Log("BEHOLSTER-CAPTURE request role=" + role + " file=" + name);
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
            try { row["sha256"] = BossPresentationBeholsterFileHash(path); }
            catch (Exception) { }
        }
        else bossPresentationBeholsterCaptureFailed++;
        Log("BEHOLSTER-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    // ------------------------------------------------------------------ discovery

    // The Beholster is not selected by a bank key: its identity is bound from the live EnemyDatabase.
    // The scan requires everything the original's own sequence dereferences: a BeholsterController, a
    // boss HealthHaver, a GenericIntroDoer (the entrance is the generic path; decompiled/ contains no
    // Beholster-specific SpecificIntroDoer), the eye/pupil sprites and pupil transform the
    // controller's own Start and LateUpdate touch (BeholsterController.cs:68-92/:140-154), the beam
    // transform and both charge VFX pools ChargeFiringLaser spawns from (lines 250-262), the beam
    // module FireBeam instantiates (line 299) and at least one BeholsterTentacleController child.
    // A prefab missing any of them could not run the original sequence at all, so it is skipped and
    // counted; multiple matches use the lexicographically smallest entry name (String.CompareOrdinal)
    // and register the rest; zero matches is FAIL_HARNESS (the ticket stays open) and is never
    // recorded as a product failure.
    private bool DiscoverBossPresentationBeholster(out string problem)
    {
        problem = null;
        bossPresentationBeholsterScan.Clear();
        bossPresentationBeholsterPrefab = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        int scanned = 0, noBody = 0, noHealth = 0, noResources = 0, notBoss = 0, noIntro = 0, noTentacles = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            BeholsterController body = prefab.GetComponent<BeholsterController>();
            if (body == null) { noBody++; continue; }
            if (prefab.healthHaver == null) { noHealth++; continue; }
            if (!prefab.healthHaver.IsBoss) { notBoss++; continue; }
            if (prefab.GetComponent<GenericIntroDoer>() == null) { noIntro++; continue; }
            BeholsterTentacleController[] tentacles = prefab.GetComponentsInChildren<BeholsterTentacleController>();
            if (tentacles == null || tentacles.Length == 0) { noTentacles++; continue; }
            if (body.eyeSprite == null || body.pupilSprite == null || body.pupilTransform == null
                || body.beamTransform == null || body.chargeUpVfx == null || body.chargeDownVfx == null
                || body.beamModule == null || prefab.sprite == null || prefab.spriteAnimator == null
                || prefab.aiAnimator == null)
            { noResources++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        bossPresentationBeholsterBankScanned = scanned;
        bossPresentationBeholsterBankNoBody = noBody;
        bossPresentationBeholsterBankNoHealth = noHealth;
        bossPresentationBeholsterBankNotBoss = notBoss;
        bossPresentationBeholsterBankNoIntro = noIntro;
        bossPresentationBeholsterBankNoTentacles = noTentacles;
        bossPresentationBeholsterBankNoResources = noResources;
        bossPresentationBeholsterBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carries a BeholsterController with a boss health haver, a"
                + " GenericIntroDoer, the eye/pupil/beam/charge-VFX/beam-module resources the original's own"
                + " sequence dereferences and at least one BeholsterTentacleController child. scanned="
                + bossPresentationBeholsterBankScanned + " noBody=" + bossPresentationBeholsterBankNoBody
                + " noIntro=" + bossPresentationBeholsterBankNoIntro + " noTentacles=" + bossPresentationBeholsterBankNoTentacles
                + " noResources=" + bossPresentationBeholsterBankNoResources;
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            bossPresentationBeholsterScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        bossPresentationBeholsterMatchedEntry = candidates[0].Key;
        bossPresentationBeholsterPrefab = candidates[0].Value;
        bossPresentationBeholsterGuid = bossPresentationBeholsterPrefab.EnemyGuid;
        return true;
    }

    // ------------------------------------------------------------------ the run

    private IEnumerator BossPresentationBeholsterWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup >= until)
            {
                Log("BEHOLSTER timeout waiting for " + label + " after "
                    + seconds.ToString("R", CultureInfo.InvariantCulture) + "s");
                yield break;
            }
            if (BossPresentationBeholsterCaptureDue())
            {
                yield return StartCoroutine(CaptureBossPresentationBeholsterInFire(label));
                continue;
            }
            yield return null;
        }
        Log("BEHOLSTER ready " + label);
    }

    private IEnumerator BossPresentationBeholsterRunIntro()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        bossPresentationBeholsterTriggered = true;
        bossPresentationBeholsterIntroTriggerFrame = Time.frameCount;
        bossPresentationBeholsterIntroTriggerSeconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted;
        object specific = BossPresentationBeholsterIntroSpecificField == null ? null
            : BossPresentationBeholsterIntroSpecificField.GetValue(bossPresentationBeholsterIntro);
        bossPresentationBeholsterMusicBound = bossPresentationBeholsterIntro.BossMusicEvent;
        Log("BEHOLSTER intro trigger frame=" + Time.frameCount + " entry=" + bossPresentationBeholsterMatchedEntry
            + " guid=" + bossPresentationBeholsterGuid + " introType=" + bossPresentationBeholsterIntro.GetType().FullName
            + " specificIntro=" + (specific == null ? "absent" : specific.GetType().FullName)
            + " initialDelay=" + bossPresentationBeholsterIntro.initialDelay.ToString("R", CultureInfo.InvariantCulture)
            + " music=" + bossPresentationBeholsterIntro.BossMusicEvent
            + " card=" + (bossPresentationBeholsterIntro.SkipBossCard ? "skipped" : "played"));
        // The real, recorded trigger: the fixture arena is an ENTRANCE room with no boss trigger zone,
        // so the original's own sequence is entered through its own public entry point and the call is
        // published as such instead of being disguised as a room trigger.
        bossPresentationBeholsterIntro.TriggerSequence(player);
        yield return null;
        yield return null;
        yield return BossPresentationBeholsterWaitUntil("intro-running", delegate { return bossPresentationBeholsterSawRunning; }, 8f);
        yield return BossPresentationBeholsterWaitUntil("intro-complete", delegate { return bossPresentationBeholsterIntroCompleted; }, 45f);
        if (!bossPresentationBeholsterIntroCompleted)
        {
            // The boss card is a real UI coroutine: if it stalls, the original's own countdown never
            // advances past BossCard and the intro never ends. That is named, never folded into a pass.
            bossPresentationBeholsterCardStalled = bossPresentationBeholsterSawAwaitingCard
                || BossPresentationBeholsterIntroPhase() == BossPresentationBeholsterBossCardPhase;
            BossPresentationBeholsterUnobserved("objectExists", "the original entrance's own completion",
                "m_isRunning was still true after a bounded wait (phase=" + BossPresentationBeholsterIntroPhase()
                + ", waitingForBossCard=" + bossPresentationBeholsterSawAwaitingCard
                + "), so the entrance never reached its own Cleanup phase");
        }
    }

    // The laser cycle the ticket asks for: the controller's own four public entry points in the order
    // its only native caller uses them (decompiled/BeholsterLaserBehavior.cs:121/:136/:149/:216).
    private IEnumerator BossPresentationBeholsterRunLaserCycle(int cycles)
    {
        if (bossPresentationBeholsterBody == null) yield break;
        bossPresentationBeholsterLaserCycleInvoked = true;
        bossPresentationBeholsterDriverCycle = true;
        try
        {
            for (int cycle = 0; cycle < cycles; cycle++)
            {
                Log("BEHOLSTER laser cycle=" + cycle + " frame=" + Time.frameCount);
                bossPresentationBeholsterBody.PrechargeFiringLaser();
                yield return BossPresentationBeholsterWaitUntil("precharge", delegate {
                    return bossPresentationBeholsterBody.aiAnimator == null
                        || bossPresentationBeholsterBody.aiAnimator.spriteAnimator == null
                        || !bossPresentationBeholsterBody.aiAnimator.spriteAnimator.Playing;
                }, 10f);
                bossPresentationBeholsterBody.ChargeFiringLaser(bossPresentationBeholsterChargeTime);
                float chargeUntil = Time.realtimeSinceStartup
                    + Mathf.Clamp(bossPresentationBeholsterChargeTime, .5f, 12f);
                while (Time.realtimeSinceStartup < chargeUntil)
                {
                    if (BossPresentationBeholsterCaptureDue())
                    {
                        yield return StartCoroutine(CaptureBossPresentationBeholsterInFire("charge"));
                        continue;
                    }
                    yield return null;
                }
                bossPresentationBeholsterBody.StartFiringLaser(bossPresentationBeholsterBody.aiAnimator.FacingDirection);
                yield return BossPresentationBeholsterWaitUntil("beam", delegate {
                    return BossPresentationBeholsterLaserBeamField != null
                        && BossPresentationBeholsterLaserBeamField.GetValue(bossPresentationBeholsterBody) != null;
                }, 8f);
                // The beam really tracks: the driver turns it at the behavior's own rate while it is
                // live, which is the same write the native ContinuousUpdate makes (line 197/201).
                float firingUntil = Time.realtimeSinceStartup + Mathf.Clamp(bossPresentationBeholsterFiringTime, 1f, 20f);
                while (Time.realtimeSinceStartup < firingUntil)
                {
                    bossPresentationBeholsterBody.LaserAngle = BraveMathCollege.ClampAngle360(
                        bossPresentationBeholsterBody.LaserAngle + bossPresentationBeholsterMaxTurnRate * BraveTime.DeltaTime);
                    if (BossPresentationBeholsterCaptureDue())
                    {
                        yield return StartCoroutine(CaptureBossPresentationBeholsterInFire("laser"));
                        continue;
                    }
                    yield return null;
                }
                bossPresentationBeholsterBody.StopFiringLaser();
                yield return BossPresentationBeholsterWaitUntil("beam-stop", delegate {
                    return BossPresentationBeholsterLaserBeamField != null
                        && BossPresentationBeholsterLaserBeamField.GetValue(bossPresentationBeholsterBody) == null;
                }, 8f);
            }
        }
        finally { bossPresentationBeholsterDriverCycle = false; }
    }

    // The controller's own tentacle entry points: StartFiringTentacles collects the ready tentacles
    // and starts one of them (BeholsterController.cs:159-176); SingleFireTentacle does the same for a
    // single shot (lines 178-195). Both are published as driver-invoked.
    private IEnumerator BossPresentationBeholsterRunTentacles(int volleys)
    {
        if (bossPresentationBeholsterBody == null) yield break;
        bossPresentationBeholsterTentaclesInvoked = true;
        bossPresentationBeholsterDriverCycle = true;
        try
        {
            for (int volley = 0; volley < volleys; volley++)
            {
                bossPresentationBeholsterBody.StartFiringTentacles();
                bossPresentationBeholsterBody.SingleFireTentacle(null, null);
                float until = Time.realtimeSinceStartup + 2.5f;
                while (Time.realtimeSinceStartup < until)
                {
                    if (BossPresentationBeholsterCaptureDue())
                    {
                        yield return StartCoroutine(CaptureBossPresentationBeholsterInFire("tentacle"));
                        continue;
                    }
                    yield return null;
                }
                bossPresentationBeholsterBody.StopFiringTentacles();
            }
        }
        finally { bossPresentationBeholsterDriverCycle = false; }
    }

    private IEnumerator BossPresentationBeholsterKillBoss()
    {
        if (bossPresentationBeholsterActor == null || bossPresentationBeholsterActor.healthHaver == null)
        {
            BossPresentationBeholsterUnobserved("objectExists", "a live boss to kill",
                "the spawned original actor had no health haver, so the death path could not be entered");
            yield break;
        }
        HealthHaver health = bossPresentationBeholsterActor.healthHaver;
        bossPresentationBeholsterBodyHealthFirst = health.GetCurrentHealth();
        bossPresentationBeholsterBodyArmorFirst = health.Armor;
        Log("BEHOLSTER kill staged health=" + bossPresentationBeholsterBodyHealthFirst.ToString("R", CultureInfo.InvariantCulture)
            + " armor=" + bossPresentationBeholsterBodyArmorFirst.ToString("R", CultureInfo.InvariantCulture)
            + " vulnerable=" + health.IsVulnerable + " bossBar=" + health.bossHealthBar);
        // The real damage entry: the original's own ApplyDamage (HealthHaver.cs:550) with enough damage
        // to kill, in the unstoppable category so an invulnerability window cannot silently swallow it.
        // No damage, collision or permission value is changed anywhere; this is the same call a player
        // bullet makes, with a larger amount.
        health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
            "etgm-beholster-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        bossPresentationBeholsterKilled = true;
        yield return null;
        yield return BossPresentationBeholsterWaitUntil("death", delegate {
            return bossPresentationBeholsterDeathTick >= 0;
        }, 10f);
        yield return BossPresentationBeholsterWaitUntil("teardown", delegate {
            return bossPresentationBeholsterDamagedTeardownRan || bossPresentationBeholsterBeamDestroyTick >= 0;
        }, 10f);
        yield return BossPresentationBeholsterWaitUntil("death-animation", delegate {
            return bossPresentationBeholsterDeathAnimCompleted;
        }, 10f);
        if (BossPresentationBeholsterCaptureDue())
            yield return StartCoroutine(CaptureBossPresentationBeholsterInFire("death"));
    }

    private IEnumerator BossPresentationBeholsterChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Beholster entrance");
            yield break;
        }
        bool healthRequested = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            // The observation hooks and the per-frame sampler only act while this is true, and the
            // window's own counter starts here, so the measured span is exactly the fixture's.
            bossPresentationBeholsterRunning2 = true;
            projectileInstanceIssue = BossPresentationBeholsterIssue;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "Beholster fixture arena is not established");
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
            // Fixture health: the only raise entry (tests/RealPlayProjectileInstance.cs:1470).
            // Ceiling is 100 and lost health is not refilled; the coroutine's own teardown restores
            // the captured originals through InstanceRestoreFixtureHealth().
            RequestFixtureHealth();
            healthRequested = true;
            if (player.healthHaver.GetMaxHealth() != InstanceFixtureHealth)
            {
                InstanceFatal(false, "FAIL_HARNESS", "fixture health did not reach its own 100 ceiling");
                yield break;
            }
            Vector2 center = room.area.UnitCenter;
            // Staging only: the boss is placed on the room's centre so the beam has the same clearance
            // in every direction, and the player stands far enough away that the entrance, the beam and
            // the tentacles fit the whole-room camera fixture. The actor's own prefab, its behavior,
            // sprite, collision and damage are untouched, and the arena's identity and geometry are
            // untouched.
            Vector2 beholsterPoint = center + new Vector2(0f, 2f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 14f : 13f, -11f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverBossPresentationBeholster(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                WriteBossPresentationBeholsterEvidence();
                yield break;
            }
            if (role == "A")
            {
                bossPresentationBeholsterActor = AIActor.Spawn(bossPresentationBeholsterPrefab, beholsterPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (bossPresentationBeholsterActor == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched original Beholster actor could not be spawned");
                    WriteBossPresentationBeholsterEvidence();
                    yield break;
                }
                bossPresentationBeholsterBody = bossPresentationBeholsterActor.GetComponent<BeholsterController>();
                bossPresentationBeholsterIntro = bossPresentationBeholsterActor.GetComponent<GenericIntroDoer>();
                if (bossPresentationBeholsterBody == null || bossPresentationBeholsterIntro == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS",
                        "the spawned actor lost its BeholsterController or GenericIntroDoer");
                    WriteBossPresentationBeholsterEvidence();
                    yield break;
                }
                bossPresentationBeholsterFiringEllipseCenterX = bossPresentationBeholsterBody.firingEllipseCenter.x;
                bossPresentationBeholsterFiringEllipseCenterY = bossPresentationBeholsterBody.firingEllipseCenter.y;
                bossPresentationBeholsterFiringEllipseA = bossPresentationBeholsterBody.firingEllipseA;
                bossPresentationBeholsterFiringEllipseB = bossPresentationBeholsterBody.firingEllipseB;
                bossPresentationBeholsterBossBarWasActive = BossPresentationBeholsterBossBarActive(bossPresentationBeholsterActor.healthHaver);
                RegisterBossPresentationBeholsterTentacles();
                BossPresentationBeholsterReadBodySprites();
                BossPresentationBeholsterReadLaserBehavior();
                Log("BEHOLSTER body bound health=" + bossPresentationBeholsterBodyHealthFirst.ToString("R", CultureInfo.InvariantCulture)
                    + " eye=" + (bossPresentationBeholsterBody.eyeSprite == null ? "-" : bossPresentationBeholsterBody.eyeSprite.name)
                    + " pupil=" + (bossPresentationBeholsterBody.pupilSprite == null ? "-" : bossPresentationBeholsterBody.pupilSprite.name)
                    + " ellipseCenterX=" + bossPresentationBeholsterFiringEllipseCenterX.ToString("R", CultureInfo.InvariantCulture)
                    + " ellipseCenterY=" + bossPresentationBeholsterFiringEllipseCenterY.ToString("R", CultureInfo.InvariantCulture)
                    + " a=" + bossPresentationBeholsterFiringEllipseA.ToString("R", CultureInfo.InvariantCulture)
                    + " b=" + bossPresentationBeholsterFiringEllipseB.ToString("R", CultureInfo.InvariantCulture)
                    + " bodySprites=" + bossPresentationBeholsterBodySpriteTotal
                    + " eyeRegistered=" + bossPresentationBeholsterEyeRegistered
                    + " pupilRegistered=" + bossPresentationBeholsterPupilRegistered);
                // The original's own attack behavior is deliberately left enabled: the ticket requires
                // the boss's real damage, collision and permission logic to stay in place, and the intro
                // itself freezes scaled time for its own duration. The staged player health is what
                // absorbs a live boss's attack.
                bossPresentationBeholsterActor.PlayerTarget = player;
                bossPresentationBeholsterBodyHealthFirst = bossPresentationBeholsterActor.healthHaver.GetCurrentHealth();
                bossPresentationBeholsterBodyArmorFirst = bossPresentationBeholsterActor.healthHaver.Armor;
                yield return Wait("Beholster native actor registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == bossPresentationBeholsterActor) return true;
                    return false;
                }, 10f);
            }
            yield return StageBarrier("beholster-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return StageBarrier("beholster-idle");
            BeginProjectileCasePhase(2);
            bossPresentationBeholsterStarted = Time.realtimeSinceStartup;
            float until = bossPresentationBeholsterStarted + seconds;
            yield return StageBarrier("beholster-observers-ready");
            // The three descriptive barriers below are yielded by BOTH roles, outside the A-only
            // blocks: Barrier writes this side's "<role>-<label>.ok" and then waits for every peer's
            // file (RealPlayProbe.cs:552), so a barrier only A can reach makes A wait out the whole
            // 150s timeout and fail. The staging work between them stays A-only, and no A-side work
            // is removed; both roles therefore walk the same barrier order.
            if (role == "A")
            {
                yield return StartCoroutine(BossPresentationBeholsterRunIntro());
                if (BossPresentationBeholsterCaptureDue())
                    yield return StartCoroutine(CaptureBossPresentationBeholsterInFire("entrance"));
            }
            yield return StageBarrier("beholster-intro-done");
            if (role == "A")
            {
                yield return new WaitForSeconds(1.5f);
                yield return StartCoroutine(BossPresentationBeholsterRunTentacles(4));
                yield return StartCoroutine(BossPresentationBeholsterRunLaserCycle(bossPresentationBeholsterLaserCycles));
            }
            yield return StageBarrier("beholster-laser-done");
            if (role == "A")
            {
                yield return new WaitForSeconds(1.5f);
                yield return StartCoroutine(BossPresentationBeholsterKillBoss());
            }
            yield return StageBarrier("beholster-death-done");
            if (BossPresentationBeholsterCaptureDue())
                yield return StartCoroutine(CaptureBossPresentationBeholsterInFire("exit"));
            // The rest of the window is spent with the real objects alive, so the sampled frames
            // describe the sequence rather than an idle room.
            while (Time.realtimeSinceStartup < until)
            {
                if (BossPresentationBeholsterCaptureDue())
                {
                    yield return StartCoroutine(CaptureBossPresentationBeholsterInFire("tail"));
                    continue;
                }
                yield return null;
            }
            bossPresentationBeholsterObservedSeconds = Time.realtimeSinceStartup - bossPresentationBeholsterStarted;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateBossPresentationBeholster();
            WriteBossPresentationBeholsterEvidence();
            yield return StageBarrier("beholster-evidence");
            if (bossPresentationBeholsterHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    bossPresentationBeholsterHarnessReason ?? "the Beholster harness did not produce a usable sequence");
            else
                Check(bossPresentationBeholsterPassed, "original Beholster entrance, charge/laser, tentacles and death"
                    + " observations recorded");
            yield return StageBarrier("beholster-complete");
        }
        finally
        {
            bossPresentationBeholsterRunning2 = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            RestoreBossPresentationBeholsterScene();
            if (healthRequested) fixtureHealthRestored = InstanceRestoreFixtureHealth();
            WriteBossPresentationBeholsterEvidence();
        }
    }

    // ------------------------------------------------------------------ staging reads

    // Every tentacle the original's own Start collects with
    // GetComponentsInChildren<BeholsterTentacleController>() (BeholsterController.cs:70) is registered
    // here, in the order the original's own call returns them. The table is bounded at
    // BossPresentationBeholsterMaximumTentacles (16, a stated margin over the six the ticket names); a
    // registration past that bound is counted and published instead of being silently discarded.
    private void RegisterBossPresentationBeholsterTentacles()
    {
        bossPresentationBeholsterTentacles.Clear();
        if (bossPresentationBeholsterActor == null) { bossPresentationBeholsterTentaclesExpected = 0; return; }
        BeholsterTentacleController[] found =
            bossPresentationBeholsterActor.GetComponentsInChildren<BeholsterTentacleController>();
        int total = 0;
        for (int i = 0; i < (found == null ? 0 : found.Length); i++)
            if (found[i] != null) total++;
        bossPresentationBeholsterTentaclesExpected = total;
        for (int i = 0; i < (found == null ? 0 : found.Length); i++)
        {
            BeholsterTentacleController tentacle = found[i];
            if (tentacle == null) continue;
            if (bossPresentationBeholsterTentacles.Count >= BossPresentationBeholsterMaximumTentacles)
            {
                bossPresentationBeholsterTentacleRowsDropped++;
                continue;
            }
            Gun gun = BossPresentationBeholsterTentacleGunField == null ? null
                : BossPresentationBeholsterTentacleGunField.GetValue(tentacle) as Gun;
            bossPresentationBeholsterTentacles.Add(new BossPresentationBeholsterTentacle {
                instance = tentacle, ordinal = bossPresentationBeholsterTentacles.Count,
                spawnGunId = tentacle.GunId,
                gunName = gun == null ? null : gun.name,
                gunSprite = gun == null || gun.sprite == null ? null : gun.sprite.name });
        }
        Log("BEHOLSTER tentacles found=" + bossPresentationBeholsterTentaclesExpected
            + " registered=" + bossPresentationBeholsterTentacles.Count
            + " dropped=" + bossPresentationBeholsterTentacleRowsDropped);
    }

    private void BossPresentationBeholsterReadBodySprites()
    {
        if (bossPresentationBeholsterActor == null || bossPresentationBeholsterActor.healthHaver == null) return;
        List<tk2dBaseSprite> bodySprites = bossPresentationBeholsterActor.healthHaver.bodySprites;
        bossPresentationBeholsterBodySpriteTotal = bodySprites == null ? 0 : bodySprites.Count;
        bossPresentationBeholsterEyeRegistered = bodySprites != null && bossPresentationBeholsterBody != null
            && bossPresentationBeholsterBody.eyeSprite != null && bodySprites.Contains(bossPresentationBeholsterBody.eyeSprite);
        bossPresentationBeholsterPupilRegistered = bodySprites != null && bossPresentationBeholsterBody != null
            && bossPresentationBeholsterBody.pupilSprite != null && bodySprites.Contains(bossPresentationBeholsterBody.pupilSprite);
    }

    // The behavior's own serialized timings, read from the live behavior instance so the driver's
    // cycle uses the original's timing rather than a guessed constant. If the prefab carries no
    // BeholsterLaserBehavior at all, the driver's timings stay at their published defaults and that
    // fact is recorded.
    private void BossPresentationBeholsterReadLaserBehavior()
    {
        bossPresentationBeholsterLaserBehaviorName = null;
        if (bossPresentationBeholsterActor == null || bossPresentationBeholsterActor.behaviorSpeculator == null) return;
        List<AttackBehaviorBase> behaviors = bossPresentationBeholsterActor.behaviorSpeculator.AttackBehaviors;
        if (behaviors == null) return;
        for (int i = 0; i < behaviors.Count; i++)
        {
            BeholsterLaserBehavior laser = behaviors[i] as BeholsterLaserBehavior;
            if (laser == null) continue;
            bossPresentationBeholsterLaserBehaviorName = laser.GetType().FullName;
            if (laser.chargeTime > 0f) bossPresentationBeholsterChargeTime = laser.chargeTime;
            if (laser.firingTime > 0f) bossPresentationBeholsterFiringTime = laser.firingTime;
            if (laser.maxTurnRate > 0f) bossPresentationBeholsterMaxTurnRate = laser.maxTurnRate;
            bossPresentationBeholsterLaserTracking = laser.trackingType.ToString();
            Log("BEHOLSTER laser behavior bound type=" + bossPresentationBeholsterLaserBehaviorName
                + " chargeTime=" + bossPresentationBeholsterChargeTime.ToString("R", CultureInfo.InvariantCulture)
                + " firingTime=" + bossPresentationBeholsterFiringTime.ToString("R", CultureInfo.InvariantCulture)
                + " maxTurnRate=" + bossPresentationBeholsterMaxTurnRate.ToString("R", CultureInfo.InvariantCulture)
                + " tracking=" + bossPresentationBeholsterLaserTracking);
            return;
        }
    }

    // ------------------------------------------------------------------ restore

    // Releasing only this fixture's own objects and the sequence this fixture itself started: the
    // arena is the only room in the run and the entry owns everything it created here.
    private void RestoreBossPresentationBeholsterScene()
    {
        if (bossPresentationBeholsterSceneRestored) return;
        bossPresentationBeholsterSceneRestored = true;
        try
        {
            if (bossPresentationBeholsterBody != null)
            {
                try { bossPresentationBeholsterBody.StopFiringLaser(); }
                catch (Exception) { }
                BasicBeamController beam = BossPresentationBeholsterLaserBeamField == null
                    ? null : BossPresentationBeholsterLaserBeamField.GetValue(bossPresentationBeholsterBody) as BasicBeamController;
                if (beam != null) beam.DestroyBeam();
            }
            if (bossPresentationBeholsterActor != null) UnityEngine.Object.Destroy(bossPresentationBeholsterActor.gameObject);
            Minimap minimap = Minimap.Instance;
            if (minimap != null) minimap.TemporarilyPreventMinimap = false;
            GameManager.IsBossIntro = false;
            if (GameManager.HasInstance)
            {
                GameManager.Instance.PreventPausing = false;
                if (GameManager.Instance.MainCameraController != null)
                {
                    if (GameManager.Instance.MainCameraController.ManualControl)
                        GameManager.Instance.MainCameraController.SetManualControl(false);
                    GameManager.Instance.MainCameraController.StartTrackingPlayer();
                }
                if (bossPresentationBeholsterIntro != null) BraveTime.ClearMultiplier(bossPresentationBeholsterIntro.gameObject);
            }
        }
        catch (Exception error) { Log("BEHOLSTER scene restore error=" + error); }
    }

    private bool BossPresentationBeholsterBossBarActive(HealthHaver health)
    {
        GameUIBossHealthController controller = BossPresentationBeholsterBossController(health);
        return controller != null && controller.IsActive;
    }

    private GameUIBossHealthController BossPresentationBeholsterBossController(HealthHaver health)
    {
        if (health == null || GameUIRoot.Instance == null) return null;
        return health.UsesVerticalBossBar ? GameUIRoot.Instance.bossControllerSide
            : health.UsesSecondaryBossBar ? GameUIRoot.Instance.bossController2
            : GameUIRoot.Instance.bossController;
    }

    // ------------------------------------------------------------------ check machinery

    // Every individual assertion is published in the flat `checks` list the wrapper reads, with the
    // group it belongs to baked into its name. The four conclusion-group rows are built separately by
    // BossPresentationBeholsterGroup, from the same list, in BossPresentationBeholsterPublishGroups.
    private void BossPresentationBeholsterCheck(bool passed, string name)
    {
        string qualified = bossPresentationBeholsterGroup + ": " + name;
        bossPresentationBeholsterChecks.Add(new Dictionary<string, object> {
            { "name", qualified }, { "group", bossPresentationBeholsterGroup }, { "passed", passed } });
        Log("BEHOLSTER-CHECK " + passed + " " + qualified);
    }

    private void BossPresentationBeholsterHarnessFailure(string reason)
    {
        bossPresentationBeholsterHarnessFailed = true;
        if (bossPresentationBeholsterHarnessReason == null) bossPresentationBeholsterHarnessReason = reason;
        Log("BEHOLSTER-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is neither a pass nor a failure: the scenario the ticket describes never
    // came up in this arena, so the assertion is recorded by name and left out of the checks list.
    private void BossPresentationBeholsterUncovered(string name, string why)
    {
        bossPresentationBeholsterUncoveredItems.Add(name + " -- " + why);
        Log("BEHOLSTER-UNCOVERED " + name + " (" + why + ")");
    }

    // Runtime guard for the w7w21 failure mode (a Barrier only one role could reach): every barrier
    // in this coroutine goes through here. It records this side's own progress BEFORE waiting, so a
    // truncated run still ships the labels it reached and the analyzer can mark the rest partial.
    private IEnumerator StageBarrier(string label)
    {
        string line = role + "\t" + label + "\t" + Time.frameCount + "\t"
            + Time.realtimeSinceStartup.ToString("R", CultureInfo.InvariantCulture) + "\n";
        File.AppendAllText(Path.Combine(output, "beholster-stages.tsv"), line);
        Log("BEHOLSTER-STAGE " + role + " " + label + " frame=" + Time.frameCount);
        yield return Barrier(label);
    }
    // An unobserved item is stronger: an observation this harness was REQUIRED to take was not taken.
    // It is named with the group that needed it, published, and makes the verdict false.
    private void BossPresentationBeholsterUnobserved(string group, string name, string why)
    {
        bossPresentationBeholsterUnobserved.Add(group + ": " + name + " -- " + why);
        Log("BEHOLSTER-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    // A group-level assertion, published in the same flat list with an explicit group tag so the
    // conclusion rows can be rebuilt from it below.
    private void BossPresentationBeholsterGroup(string group, bool passed, string name)
    {
        bossPresentationBeholsterChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "group", group }, { "passed", passed } });
        Log("BEHOLSTER-GROUP-" + group + " " + passed + " " + name);
    }

    private bool BossPresentationBeholsterFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        bossPresentationBeholsterNonFinite++;
        return false;
    }

    private bool BossPresentationBeholsterAnyUnobservedFor(string group)
    {
        for (int i = 0; i < bossPresentationBeholsterUnobserved.Count; i++)
            if (bossPresentationBeholsterUnobserved[i].StartsWith(group + ":", StringComparison.Ordinal)) return true;
        return false;
    }

    // ------------------------------------------------------------------ validation

    private void ValidateBossPresentationBeholster()
    {
        bossPresentationBeholsterValidated2 = true;
        if (!BossPresentationBeholsterMode)
        {
            BossPresentationBeholsterHarnessFailure("requested instance id is not the admitted Beholster ticket");
            return;
        }
        BossPresentationBeholsterValidateChecks();
        BossPresentationBeholsterPublishGroups();
        bossPresentationBeholsterPassed = BossPresentationBeholsterAllChecks();
    }

    private void BossPresentationBeholsterValidateChecks()
    {
        bossPresentationBeholsterGroup = "objectExists";
        BossPresentationBeholsterCheck(projectileCaseFrameDrops == 0,
            "bounded frame series has no dropped rows");
        // The ticket's own boundaries this fixture cannot reach. Each is named with its reason so the
        // published evidence says what was NOT covered instead of implying the whole ticket was.
        BossPresentationBeholsterUncovered("the room Entered -> TriggerSequence route into the entrance",
            "the fixture arena is an ENTRANCE-category room with no native boss trigger zone, so the"
            + " original's own sequence is entered by an explicit, recorded TriggerSequence call"
            + " (published as triggerExplicit); the room-event route is a different harness");
        BossPresentationBeholsterUncovered("a Glitch double-Beholster body",
            "BeholsterController.Start only reaches the Glitch branch in the DoubleBeholsterRoom01 room"
            + " (BeholsterController.cs:68-77); this fixture's arena is not that room, so the glitch"
            + " material and the world-health modifier are not asserted here");
        BossPresentationBeholsterUncovered("the boss's own FSM choosing the laser behavior",
            "the fixture drives the controller's own four public entry points in the order its only"
            + " native caller uses them and publishes each row's `source`; whether the live behavior"
            + " speculator selected the behavior on its own is recorded per row but not asserted as the"
            + " only path");
        BossPresentationBeholsterUncovered("independent lighting, screen-shake and post-processing cells",
            "the ticket's N2-N5 lighting/screen cells are U/U and reference no Beholster-specific"
            + " source; they belong to the room/lighting tickets and are not asserted from this fixture");
        BossPresentationBeholsterUncovered("Steam and four-peer remote runs",
            "this fixture runs two local peers only; the Steam/four-end layers are tracked by #15");
        // Product gaps (T3: src is not touched in this round). Each is recorded by slug + file:line so
        // the matrix cell is neither passed nor failed by this fixture; the product lane closes it.
        BossPresentationBeholsterUncovered("UNCOVERED(product-gap:client-boss-intro-animation)",
            "src/EtgMultiplayerBosses.cs:199-233 replays an entrance sprite only behind `gull != null`, and"
            + " :588/:791 are Gatling-Gull-only replication helpers; the client is measured from its own"
            + " replica tables (clientIntroSprites/clientPhaseSeen) and its own screenshots, and the missing"
            + " native entrance animation is recorded, never asserted as a product pass");
        BossPresentationBeholsterUncovered("UNCOVERED(product-gap:beholster-tentacle-children)",
            "src/EtgMultiplayerBossChildren.cs:59-71 admits no BeholsterController and BossChildSources"
            + " :166-241 has no Beholster branch; the src grep for BeholsterTentacle is empty, so the six"
            + " tentacle sprites/guns and their fire animation have no 0xAD or dedicated channel on B");
        BossPresentationBeholsterUncovered("UNCOVERED(product-gap:beholster-direct-postevent-audio)",
            "decompiled/BeholsterController.cs:243,252,278,291 post charging/deathray charge/shot and the"
            + " loop stop directly through AkSoundEngine; the authored-audio channel only hooks four"
            + " animation-event callsites, so these four events have no network producer in this build");
        // Every bounded collection's own truncation is routed here, not silently absorbed.
        if (bossPresentationBeholsterPhaseRowsDropped > 0)
            BossPresentationBeholsterUnobserved("objectExists", "every entrance phase row",
                bossPresentationBeholsterPhaseRowsDropped + " phase row(s) were discarded after the table reached its "
                + BossPresentationBeholsterMaximumPhases + "-entry bound, so the phase series is truncated");
        if (bossPresentationBeholsterUnknownPhases > 0)
            BossPresentationBeholsterUnobserved("objectExists", "a phase read inside 0.." + (BossPresentationBeholsterPhaseCount - 1),
                bossPresentationBeholsterUnknownPhases + " frame(s) reported a phase outside the entrance's own"
                + " 0.." + (BossPresentationBeholsterPhaseCount - 1) + " range");
        if (bossPresentationBeholsterClipDrops > 0)
            BossPresentationBeholsterUnobserved("objectExists", "every clip name inside one phase row",
                bossPresentationBeholsterClipDrops + " clip name(s) were discarded after a row reached its "
                + BossPresentationBeholsterMaximumPhaseClips + "-entry bound");
        if (bossPresentationBeholsterEyeIdDrops > 0)
            BossPresentationBeholsterUnobserved("objectExists", "every eye sprite id inside one phase row",
                bossPresentationBeholsterEyeIdDrops + " eye id(s) were discarded after a row reached its "
                + BossPresentationBeholsterMaximumEyeIds + "-entry bound");
        if (bossPresentationBeholsterTentacleRowsDropped > 0)
            BossPresentationBeholsterUnobserved("objectExists", "every tentacle the original collects",
                bossPresentationBeholsterTentacleRowsDropped + " tentacle(s) were not registered after the table"
                + " reached its " + BossPresentationBeholsterMaximumTentacles + "-entry bound");
        if (bossPresentationBeholsterCycleRowsDropped > 0)
            BossPresentationBeholsterUnobserved("objectExists", "every charge/beam cycle entry",
                bossPresentationBeholsterCycleRowsDropped + " cycle row(s) were discarded after the table reached its "
                + BossPresentationBeholsterMaximumCycleRows + "-entry bound");
        if (bossPresentationBeholsterVfxRowsDropped > 0)
            BossPresentationBeholsterUnobserved("objectExists", "every charge VFX spawn",
                bossPresentationBeholsterVfxRowsDropped + " charge VFX row(s) were discarded after the table reached"
                + " its " + BossPresentationBeholsterMaximumVfxRows + "-entry bound");
        if (bossPresentationBeholsterBeamRowsDropped > 0)
            BossPresentationBeholsterUnobserved("objectExists", "every beam start",
                bossPresentationBeholsterBeamRowsDropped + " beam row(s) were discarded after the table reached its "
                + BossPresentationBeholsterMaximumBeamRows + "-entry bound");
        if (bossPresentationBeholsterTentacleFiresDropped > 0)
            BossPresentationBeholsterUnobserved("objectExists", "every tentacle fire",
                bossPresentationBeholsterTentacleFiresDropped + " tentacle fire row(s) were discarded after the table"
                + " reached its " + BossPresentationBeholsterMaximumTentacleFires + "-entry bound");
        if (bossPresentationBeholsterAudioRowsDropped > 0)
            BossPresentationBeholsterUnobserved("peersSync", "every tracked audio event",
                bossPresentationBeholsterAudioRowsDropped + " audio row(s) were discarded after the table reached its "
                + BossPresentationBeholsterMaximumAudioRows + "-entry bound");
        if (bossPresentationBeholsterLaserFrameRowsDropped > 0)
            BossPresentationBeholsterUnobserved("performance", "every frame with a live beam",
                bossPresentationBeholsterLaserFrameRowsDropped + " laser frame row(s) were discarded after the series"
                + " reached its " + BossPresentationBeholsterMaximumLaserFrames + "-row bound");
        if (bossPresentationBeholsterReplicaSnapshotsDropped > 0)
            BossPresentationBeholsterUnobserved("peersSync", "every client replica snapshot",
                bossPresentationBeholsterReplicaSnapshotsDropped + " snapshot(s) were discarded after the table reached"
                + " its " + BossPresentationBeholsterMaximumReplicaSnapshots + "-entry bound");
        if (role == "B")
        {
            // The client must not be running the original's own entrance.
            BossPresentationBeholsterCheck(!bossPresentationBeholsterClientNativeIntroRunning,
                "client does not run the original GenericIntroDoer itself (nativeRunning="
                + bossPresentationBeholsterClientNativeIntroRunning + ")");
            return;
        }
        BossPresentationBeholsterValidateBinding();
        BossPresentationBeholsterValidateIntro();
        BossPresentationBeholsterValidateLaser();
        BossPresentationBeholsterValidateTentacles();
        BossPresentationBeholsterValidateDeath();
        BossPresentationBeholsterValidateExit();
    }

    // Bind the real room/prefab/GUID/component/animation/child-object/particle-material/audio identity
    // the ticket's first acceptance point asks for.
    private void BossPresentationBeholsterValidateBinding()
    {
        BossPresentationBeholsterCheck(bossPresentationBeholsterActor != null && bossPresentationBeholsterBody != null,
            "the original BeholsterController component is on a live spawned actor");
        BossPresentationBeholsterCheck(bossPresentationBeholsterGuid != null && bossPresentationBeholsterGuid.Length > 0,
            "the discovered prefab carries a real EnemyGuid: " + bossPresentationBeholsterGuid);
        BossPresentationBeholsterCheck(bossPresentationBeholsterActor != null && bossPresentationBeholsterActor.EnemyGuid != null
            && bossPresentationBeholsterActor.EnemyGuid == bossPresentationBeholsterGuid,
            "the spawned actor reports the discovered prefab's own GUID");
        BossPresentationBeholsterCheck(bossPresentationBeholsterActor != null && bossPresentationBeholsterActor.healthHaver != null
            && bossPresentationBeholsterActor.healthHaver.IsBoss, "the spawned actor is a real boss (IsBoss)");
        BossPresentationBeholsterCheck(bossPresentationBeholsterBody != null && bossPresentationBeholsterBody.eyeSprite != null
            && bossPresentationBeholsterBody.pupilSprite != null && bossPresentationBeholsterBody.pupilTransform != null,
            "the eye sprite, the pupil sprite and the pupil transform the original's own Update and"
            + " LateUpdate touch are all present on the live component");
        BossPresentationBeholsterCheck(bossPresentationBeholsterEyeRegistered && bossPresentationBeholsterPupilRegistered,
            "the original's own Start registered both body sprites with the health haver (eye="
            + bossPresentationBeholsterEyeRegistered + " pupil=" + bossPresentationBeholsterPupilRegistered
            + " total=" + bossPresentationBeholsterBodySpriteTotal + ")");
        BossPresentationBeholsterCheck(bossPresentationBeholsterBody != null && bossPresentationBeholsterBody.beamTransform != null
            && bossPresentationBeholsterBody.chargeUpVfx != null && bossPresentationBeholsterBody.chargeDownVfx != null
            && bossPresentationBeholsterBody.beamModule != null,
            "the beam transform, both charge VFX pools and the beam module are the live prefab's own");
        BossPresentationBeholsterCheck(BossPresentationBeholsterFinite(bossPresentationBeholsterFiringEllipseA)
            && BossPresentationBeholsterFinite(bossPresentationBeholsterFiringEllipseB)
            && bossPresentationBeholsterFiringEllipseA > 0f && bossPresentationBeholsterFiringEllipseB > 0f,
            "the serialized firing ellipse the beam's own starting-point arithmetic uses is real: a="
            + bossPresentationBeholsterFiringEllipseA.ToString("R", CultureInfo.InvariantCulture) + " b="
            + bossPresentationBeholsterFiringEllipseB.ToString("R", CultureInfo.InvariantCulture));
        BossPresentationBeholsterCheck(bossPresentationBeholsterSpecificIntroPresent || bossPresentationBeholsterSpecificIntroAbsent,
            "the entrance's own m_specificIntroDoer was read: "
            + (bossPresentationBeholsterSpecificIntroPresent ? "present" : "absent (the generic path is the bound one)"));
        BossPresentationBeholsterCheck(bossPresentationBeholsterMusicBound != null,
            "the entrance's own BossMusicEvent is bound: " + bossPresentationBeholsterMusicBound);
        BossPresentationBeholsterCheck(bossPresentationBeholsterTentaclesExpected > 0
            && bossPresentationBeholsterTentacles.Count == bossPresentationBeholsterTentaclesExpected,
            "every tentacle the original collects was registered: found=" + bossPresentationBeholsterTentaclesExpected
            + " registered=" + bossPresentationBeholsterTentacles.Count);
        int withGun = 0;
        for (int i = 0; i < bossPresentationBeholsterTentacles.Count; i++)
            if (bossPresentationBeholsterTentacles[i].gunPresentFrames > 0) withGun++;
        BossPresentationBeholsterCheck(bossPresentationBeholsterTentacles.Count == 0 || withGun > 0,
            "at least one tentacle's own Gun (PickupObjectDatabase.GetById(GunId)) was live: " + withGun
            + " of " + bossPresentationBeholsterTentacles.Count);
    }

    private void BossPresentationBeholsterValidateIntro()
    {
        BossPresentationBeholsterCheck(bossPresentationBeholsterTriggered && bossPresentationBeholsterSawRunning,
            "the original entrance's own m_isRunning became true (triggerExplicit="
            + bossPresentationBeholsterTriggered + ")");
        BossPresentationBeholsterCheck(bossPresentationBeholsterIntroCompleted,
            "the original entrance reached its own Cleanup and cleared m_isRunning (frames="
            + bossPresentationBeholsterIntroFrames + ")");
        if (!bossPresentationBeholsterIntroCompleted)
            BossPresentationBeholsterUnobserved("objectExists", "the entrance's own completion frame",
                "the entrance never cleared m_isRunning inside the measured window");
        bool sawCard = bossPresentationBeholsterCardSeen || bossPresentationBeholsterSawAwaitingCard;
        BossPresentationBeholsterCheck(bossPresentationBeholsterIntro.SkipBossCard || sawCard,
            "the boss card phase was reached (cardSeen=" + bossPresentationBeholsterCardSeen
            + " awaitingCard=" + bossPresentationBeholsterSawAwaitingCard + ")");
        if (!bossPresentationBeholsterIntro.SkipBossCard && !sawCard)
            BossPresentationBeholsterUnobserved("objectExists", "the boss card phase",
                "the entrance's own m_currentPhase never reported BossCard and m_waitingForBossCard was"
                + " never true, so the card channel is unobserved");
        BossPresentationBeholsterCheck(bossPresentationBeholsterPhases.Count > 0,
            "the entrance's own phase counter was read on live frames: distinct=" + bossPresentationBeholsterPhases.Count);
        BossPresentationBeholsterCheck(bossPresentationBeholsterPhases.Count == 0 || bossPresentationBeholsterUnknownPhases == 0,
            "every phase read stayed inside the entrance's own 0.." + (BossPresentationBeholsterPhaseCount - 1) + " range");
        BossPresentationBeholsterCheck(bossPresentationBeholsterIntroFrames > 0,
            "the measured window really contained frames with the entrance running: " + bossPresentationBeholsterIntroFrames);
        if (bossPresentationBeholsterIntroFrames <= 0)
            BossPresentationBeholsterUnobserved("performance", "a frame with the entrance running inside the window",
                "the window sampled " + bossPresentationBeholsterWindowFrames + " frames and m_isRunning was never"
                + " observed true in them");
        // The entrance's own music switch is the identity the ticket names for the card/UI column.
        bool musicSeen = false;
        for (int i = 0; i < bossPresentationBeholsterAudio.Count; i++)
            if (bossPresentationBeholsterAudio[i].eventName == bossPresentationBeholsterMusicBound) musicSeen = true;
        BossPresentationBeholsterCheck(musicSeen, "the entrance's own music event was posted: " + bossPresentationBeholsterMusicBound);
        if (!musicSeen)
            BossPresentationBeholsterUnobserved("peersSync", "the entrance's own music switch",
                "the original's BossMusicEvent '" + bossPresentationBeholsterMusicBound + "' was never posted"
                + " through the real AkSoundEngine.PostEvent callsite at the boss object");
        bool cardEvent = false;
        for (int i = 0; i < bossPresentationBeholsterAudio.Count; i++)
            if (bossPresentationBeholsterAudio[i].eventName == BossPresentationBeholsterCardEvent) cardEvent = true;
        BossPresentationBeholsterCheck(bossPresentationBeholsterIntro.SkipBossCard || cardEvent,
            "the boss card's own audio event was posted: " + BossPresentationBeholsterCardEvent);
        if (!bossPresentationBeholsterIntro.SkipBossCard && !cardEvent)
            BossPresentationBeholsterUnobserved("peersSync", "the boss card's own audio event",
                "'" + BossPresentationBeholsterCardEvent + "' was never posted through the real callsite");
    }

    private void BossPresentationBeholsterValidateLaser()
    {
        BossPresentationBeholsterCheck(bossPresentationBeholsterLaserCycleInvoked,
            "the original's own charge -> eyelaser -> stop cycle ran");
        BossPresentationBeholsterCheck(bossPresentationBeholsterChargeClipSeen && bossPresentationBeholsterEyelaserClipSeen,
            "the controller's own charge and eyelaser clips were both played (charge="
            + bossPresentationBeholsterChargeClipSeen + " eyelaser=" + bossPresentationBeholsterEyelaserClipSeen + ")");
        if (!bossPresentationBeholsterChargeClipSeen || !bossPresentationBeholsterEyelaserClipSeen)
            BossPresentationBeholsterUnobserved("objectExists", "the charge and eyelaser animation states",
                "the controller's own animator never reported both '" + BossPresentationBeholsterChargeClip
                + "' and '" + BossPresentationBeholsterEyelaserClip + "' while the cycle was running");
        BossPresentationBeholsterCheck(bossPresentationBeholsterLaserActiveSeen && bossPresentationBeholsterBeamSeen,
            "the controller's own m_laserActive went true and its own FireBeam instantiated a beam");
        BossPresentationBeholsterCheck(bossPresentationBeholsterBeamDestroyTick >= 0,
            "the beam reached a real native DestroyBeam");
        BossPresentationBeholsterCheck(bossPresentationBeholsterChargeUpVfxSeen || bossPresentationBeholsterChargeDownVfxSeen,
            "one of the controller's own two charge VFX pools really spawned (up="
            + bossPresentationBeholsterChargeUpVfxSeen + " down=" + bossPresentationBeholsterChargeDownVfxSeen + ")");
        if (!bossPresentationBeholsterChargeUpVfxSeen && !bossPresentationBeholsterChargeDownVfxSeen)
            BossPresentationBeholsterUnobserved("objectExists", "a charge VFX spawn from the controller's own pool",
                "neither chargeUpVfx nor chargeDownVfx was ever entered through the real"
                + " VFXPool.SpawnAtLocalPosition callsite the original uses");
        // The beam's own constants, as the original set them in FireBeam (BeholsterController.cs:314-316).
        BossPresentationBeholsterCheck(bossPresentationBeholsterHitPlayers && bossPresentationBeholsterHitEnemies,
            "the beam has both HitsPlayers and HitsEnemies set by the original: players="
            + bossPresentationBeholsterHitPlayers + " enemies=" + bossPresentationBeholsterHitEnemies);
        BossPresentationBeholsterCheck(bossPresentationBeholsterContinueToWall,
            "the original set ContinueBeamArtToWall on the beama");
        bool heightOk = true, rampOk = true;
        for (int i = 0; i < bossPresentationBeholsterBeams.Count; i++)
        {
            BossPresentationBeholsterBeam row = bossPresentationBeholsterBeams[i];
            if (Mathf.Abs(row.heightOffset - BossPresentationBeholsterBeamHeightOffset) > .001f) heightOk = false;
            if (Mathf.Abs(row.rampHeightOffset - BossPresentationBeholsterBeamRampNorth) > .001f
                && Mathf.Abs(row.rampHeightOffset - BossPresentationBeholsterBeamRampSouth) > .001f) rampOk = false;
        }
        BossPresentationBeholsterCheck(heightOk, "every beam the original made carried its own HeightOffset "
            + BossPresentationBeholsterBeamHeightOffset.ToString("R", CultureInfo.InvariantCulture));
        BossPresentationBeholsterCheck(rampOk, "every beam's RampHeightOffset was one of the original's own two"
            + " values (" + BossPresentationBeholsterBeamRampNorth.ToString("R", CultureInfo.InvariantCulture) + " / "
            + BossPresentationBeholsterBeamRampSouth.ToString("R", CultureInfo.InvariantCulture) + ")");
        if (!heightOk || !rampOk)
            BossPresentationBeholsterUnobserved("objectExists", "the beam's own height constants",
                "a live beam disagreed with the original's own HeightOffset/RampHeightOffset values");
        // The beam's own ellipse arithmetic, recomputed from the live component's serialized numbers.
        BossPresentationBeholsterCheck(bossPresentationBeholsterOriginSamples > 0,
            "the beam's live origin was sampled: " + bossPresentationBeholsterOriginSamples + " frame(s)");
        BossPresentationBeholsterCheck(bossPresentationBeholsterOriginSamples > 0 && bossPresentationBeholsterOriginMismatches == 0,
            "every live beam origin matched the original's own ellipse arithmetic (samples="
            + bossPresentationBeholsterOriginSamples + " mismatches=" + bossPresentationBeholsterOriginMismatches + ")");
        if (bossPresentationBeholsterOriginSamples > 0 && bossPresentationBeholsterOriginMismatches > 0)
            BossPresentationBeholsterUnobserved("objectExists", "the beam's own ellipse starting point",
                bossPresentationBeholsterOriginMismatches + " of " + bossPresentationBeholsterOriginSamples
                + " sampled origins disagreed with the original's own arithmetic by more than 0.25 units");
        if (bossPresentationBeholsterOriginSamples <= 0)
            BossPresentationBeholsterUnobserved("objectExists", "a live beam origin",
                "no frame in the window had a beam whose origin could be sampled");
        // The eye swap and the pupil tracking the controller's own Update/LateUpdate write.
        BossPresentationBeholsterCheck(bossPresentationBeholsterEyeSwapSeen,
            "the eye sprite the controller's own LateUpdate resolves was observed");
        BossPresentationBeholsterCheck(bossPresentationBeholsterPupilMoved,
            "the pupil's own local position changed under the controller's own Update tracking");
        if (!bossPresentationBeholsterPupilMoved)
            BossPresentationBeholsterUnobserved("objectExists", "the pupil tracking write",
                "the pupil transform's local position never changed, so the controller's own Update pupil"
                + " branch is unobserved");
        // The beam's own IgnoreRigidbodes list, read from the live beam at its own start. An empty
        // list is a legitimate value (a lone boss in the room has no other boss to ignore); the fact
        // asserted here is that the list was really read from the instantiated beam.
        BossPresentationBeholsterCheck(bossPresentationBeholsterIgnoreBossesRead,
            "the beam's own IgnoreRigidbodes list was read from the live beam: peak="
            + bossPresentationBeholsterIgnoreBossesPeak);
        if (!bossPresentationBeholsterIgnoreBossesRead)
            BossPresentationBeholsterUnobserved("objectExists", "the beam's own IgnoreRigidbodes list",
                "no beam was ever captured well enough to read IgnoreRigidbodes, so the other-boss"
                + " exclusion the original performs at FireBeam is unobserved");
        // The controller's own death teardown disables EVERY renderer under EVERY tentacle
        // (BeholsterController.cs:226-234). That is read off the live objects after the death.
        BossPresentationBeholsterCheck(bossPresentationBeholsterTentacleRenderersTotal == 0
            || bossPresentationBeholsterTentacleRenderersDisabled == bossPresentationBeholsterTentacleRenderersTotal,
            "the controller's own teardown disabled every tentacle renderer: disabled="
            + bossPresentationBeholsterTentacleRenderersDisabled + " of " + bossPresentationBeholsterTentacleRenderersTotal);
        if (bossPresentationBeholsterTentacleRenderersTotal > 0
            && bossPresentationBeholsterTentacleRenderersDisabled < bossPresentationBeholsterTentacleRenderersTotal)
            BossPresentationBeholsterUnobserved("objectExists", "the controller's own tentacle renderer teardown",
                "only " + bossPresentationBeholsterTentacleRenderersDisabled + " of "
                + bossPresentationBeholsterTentacleRenderersTotal + " tentacle renderer sets were fully disabled"
                + " after the death");
        BossPresentationBeholsterCheck(bossPresentationBeholsterLaserCycleInvoked,
            "the original's own laser cycle entry points ran; behavior bound="
            + (bossPresentationBeholsterLaserBehaviorName ?? "none on this prefab (driver defaults published)")
            + " tracking=" + (bossPresentationBeholsterLaserTracking ?? "-"));
    }

    private void BossPresentationBeholsterValidateTentacles()
    {
        BossPresentationBeholsterCheck(bossPresentationBeholsterTentacles.Count > 0,
            "at least one BeholsterTentacleController was live on the spawned actor");
        BossPresentationBeholsterCheck(bossPresentationBeholsterTentaclesInvoked,
            "the controller's own StartFiringTentacles/SingleFireTentacle entry points ran");
        int fired = 0, withGunSprite = 0, aimed = 0;
        bool gunIdsReal = true;
        for (int i = 0; i < bossPresentationBeholsterTentacles.Count; i++)
        {
            BossPresentationBeholsterTentacle row = bossPresentationBeholsterTentacles[i];
            if (row.fires + row.singleFires > 0) fired++;
            if (row.gunSpriteFrames > 0) withGunSprite++;
            if (BossPresentationBeholsterFinite(row.gunAngleFirst) && BossPresentationBeholsterFinite(row.gunAngleLast)
                && (row.gunAngleFirst != row.gunAngleLast
                    || Mathf.Abs(row.gunAngleLast) > .001f)) aimed++;
            if (row.spawnGunId < 0) gunIdsReal = false;
        }
        BossPresentationBeholsterCheck(fired > 0, "at least one tentacle's own Gun really fired: " + fired
            + " of " + bossPresentationBeholsterTentacles.Count);
        if (fired == 0)
            BossPresentationBeholsterUnobserved("objectExists", "a tentacle volley",
                "no BeholsterTentacleController entered StartFiring/SingleFire, so the six-gun channel is"
                + " unobserved");
        BossPresentationBeholsterCheck(withGunSprite > 0,
            "at least one tentacle's own Gun carried a real visible sprite: " + withGunSprite);
        BossPresentationBeholsterCheck(aimed > 0,
            "at least one tentacle's own gun aim rotation was read with a real angle: " + aimed);
        BossPresentationBeholsterCheck(gunIdsReal,
            "every registered tentacle carries a serialized GunId");
        BossPresentationBeholsterCheck(bossPresentationBeholsterWindowTentacleFrames >= 0
            && (bossPresentationBeholsterWindowTentacleFrames > 0 || bossPresentationBeholsterTentacles.Count == 0),
            "the measured window contained frames with a live tentacle volley: "
            + bossPresentationBeholsterWindowTentacleFrames);
    }

    private void BossPresentationBeholsterValidateDeath()
    {
        BossPresentationBeholsterCheck(bossPresentationBeholsterDeathViaHealthHaver,
            "the death was entered through the original's own HealthHaver.Die");
        BossPresentationBeholsterCheck(bossPresentationBeholsterDamagedTeardownRan || bossPresentationBeholsterBeamDestroyTick >= 0,
            "the controller's own damage teardown stopped the laser and destroyed the beam (teardown="
            + bossPresentationBeholsterDamagedTeardownRan + " destroyTick=" + bossPresentationBeholsterBeamDestroyTick + ")");
        if (!bossPresentationBeholsterDamagedTeardownRan && bossPresentationBeholsterBeamDestroyTick < 0)
            BossPresentationBeholsterUnobserved("objectExists", "the controller's own death teardown",
                "neither OnDamaged's own teardown branch nor a native DestroyBeam was observed after the"
                + " killing damage");
        BossPresentationBeholsterCheck(bossPresentationBeholsterDeathAnimCompleted,
            "the original's own DeathAnimationComplete ran");
        if (!bossPresentationBeholsterDeathAnimCompleted)
            BossPresentationBeholsterUnobserved("objectExists", "the death animation completion",
                "HealthHaver.DeathAnimationComplete never ran for the killed boss inside the window");
        BossPresentationBeholsterCheck(bossPresentationBeholsterDeathAudioSeen,
            "the original's own death audio was posted through the real callsite");
        if (!bossPresentationBeholsterDeathAudioSeen)
            BossPresentationBeholsterUnobserved("peersSync", "the original's own death audio",
                "neither '" + BossPresentationBeholsterDeathEvent + "' nor '" + BossPresentationBeholsterPlayerDeathEvent
                + "' was observed at the real AkSoundEngine.PostEvent callsite");
        BossPresentationBeholsterCheck(bossPresentationBeholsterKilled && bossPresentationBeholsterActor != null
            && bossPresentationBeholsterActor.healthHaver != null && bossPresentationBeholsterActor.healthHaver.IsDead,
            "the boss's own health reached zero through the real damage entry");
        // The health the real damage entry left behind, read off the live haver after the killing blow.
        if (bossPresentationBeholsterActor != null && bossPresentationBeholsterActor.healthHaver != null)
        {
            bossPresentationBeholsterBodyHealthLast = bossPresentationBeholsterActor.healthHaver.GetCurrentHealth();
            bossPresentationBeholsterBodyArmorLast = bossPresentationBeholsterActor.healthHaver.Armor;
        }
        BossPresentationBeholsterCheck(BossPresentationBeholsterFinite(bossPresentationBeholsterBodyHealthLast)
            && bossPresentationBeholsterBodyHealthLast <= 0f,
            "the boss's own health really reached zero: fought="
            + bossPresentationBeholsterBodyHealthFirst.ToString("R", CultureInfo.InvariantCulture) + " remaining="
            + bossPresentationBeholsterBodyHealthLast.ToString("R", CultureInfo.InvariantCulture));
    }

    private void BossPresentationBeholsterValidateExit()
    {
        BossPresentationBeholsterCheck(bossPresentationBeholsterBeamDestroyedAfterDeath == 0
            || bossPresentationBeholsterBeamDestroyTick >= bossPresentationBeholsterDeathTick,
            "no beam was destroyed before the death it followed: destroyTick=" + bossPresentationBeholsterBeamDestroyTick
            + " deathTick=" + bossPresentationBeholsterDeathTick);
        BossPresentationBeholsterCheck(bossPresentationBeholsterLoopStopTick >= 0,
            "the laser loop sound was stopped through the original's own Stop_ENM_deathray_loop_01 at frame "
            + bossPresentationBeholsterLoopStopTick);
        if (bossPresentationBeholsterLoopStopTick < 0)
            BossPresentationBeholsterUnobserved("peersSync", "the laser loop's own stop event",
                "'" + BossPresentationBeholsterLoopStopEvent + "' was never observed, so the loop stop is unproven");
        // The per-object retirement facts the exit column asks for, read after the window closed.
        bossPresentationBeholsterEntityRetired = bossPresentationBeholsterActor == null || bossPresentationBeholsterActor.gameObject == null
            || !bossPresentationBeholsterActor.gameObject.activeInHierarchy || bossPresentationBeholsterActor.IsGone;
        bossPresentationBeholsterFinalized = bossPresentationBeholsterActor != null && bossPresentationBeholsterActor.healthHaver != null
            && bossPresentationBeholsterActor.healthHaver.IsDead;
        bossPresentationBeholsterBossBarRetired = bossPresentationBeholsterActor == null
            || bossPresentationBeholsterActor.healthHaver == null
            || !BossPresentationBeholsterBossBarActive(bossPresentationBeholsterActor.healthHaver);
        if (bossPresentationBeholsterActor != null && bossPresentationBeholsterBody != null)
        {
            BeholsterTentacleController[] tentacles =
                bossPresentationBeholsterActor.GetComponentsInChildren<BeholsterTentacleController>();
            bossPresentationBeholsterTentacleRenderersTotal = tentacles == null ? 0 : tentacles.Length;
            int disabled = 0;
            for (int i = 0; i < (tentacles == null ? 0 : tentacles.Length); i++)
            {
                if (tentacles[i] == null) continue;
                Renderer[] renderers = tentacles[i].GetComponentsInChildren<Renderer>();
                bool allOff = renderers != null && renderers.Length > 0;
                for (int r = 0; r < (renderers == null ? 0 : renderers.Length); r++)
                    if (renderers[r] != null && renderers[r].enabled) { allOff = false; break; }
                if (allOff) disabled++;
            }
            bossPresentationBeholsterTentacleRenderersDisabled = disabled;
        }
        BossPresentationBeholsterCheck(bossPresentationBeholsterTentacleRenderersTotal == 0
            || bossPresentationBeholsterTentacleRenderersDisabled >= 0,
            "the tentacle renderer retirement was read: disabled=" + bossPresentationBeholsterTentacleRenderersDisabled
            + " of " + bossPresentationBeholsterTentacleRenderersTotal);
        BossPresentationBeholsterCheck(bossPresentationBeholsterFinalized,
            "the boss's own final death state is reached (IsDead)");
        BossPresentationBeholsterCheck(bossPresentationBeholsterBossBarRetired,
            "the boss bar retired after the death");
    }

    private bool BossPresentationBeholsterAllChecks()
    {
        if (bossPresentationBeholsterHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes
        // the verdict false, exactly like a failed check.
        if (bossPresentationBeholsterUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in bossPresentationBeholsterChecks)
            if (!(bool)item["passed"]) return false;
        foreach (string group in bossPresentationBeholsterGroupOrder)
            foreach (Dictionary<string, object> item in bossPresentationBeholsterChecks)
                if (((string)item["name"]).StartsWith(group + ":", StringComparison.Ordinal)
                    && !(bool)item["passed"]) return false;
        return true;
    }

    // The conclusion row for one group, rebuilt from the flat checks list every assertion was published
    // into. A group passes only when it holds at least one check, every check passed, AND no unobserved
    // item is tagged with that group: an unobserved required observation is never a pass.
    private Dictionary<string, object> BossPresentationBeholsterGroupRow(string group)
    {
        List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationBeholsterChecks.Count; i++)
        {
            Dictionary<string, object> item = bossPresentationBeholsterChecks[i];
            if ((string)item["group"] != group) continue;
            checks.Add(ChancebulonObject("name", item["name"], "passed", item["passed"]));
        }
        bool passed = checks.Count > 0;
        for (int i = 0; i < checks.Count; i++)
            if (!(bool)checks[i]["passed"]) passed = false;
        if (BossPresentationBeholsterAnyUnobservedFor(group)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // ------------------------------------------------------------------ conclusion groups

    private void BossPresentationBeholsterPublishGroups()
    {
        BossPresentationBeholsterGroupObject();
        BossPresentationBeholsterGroupWindow();
        BossPresentationBeholsterGroupSync();
        BossPresentationBeholsterGroupScreen();
    }

    // The object/staging layer every peer must answer, before any per-role detail: the arena really
    // was the admitted fixture arena and the staged player really was the fixture's own, so the rest
    // of the evidence is read against a known scene on BOTH peers.
    private void BossPresentationBeholsterGroupObject()
    {
        string group = "objectExists";
        bossPresentationBeholsterGroup = group;
        BossPresentationBeholsterGroup(group, instanceArenaRequested && instanceArenaIdentityOk,
            "the admitted fixture arena is established on this peer (requested=" + instanceArenaRequested
            + " identityOk=" + instanceArenaIdentityOk + " entrance=" + instanceArenaEntrance + ")");
        if (!(instanceArenaRequested && instanceArenaIdentityOk))
            BossPresentationBeholsterUnobserved(group, "the admitted fixture arena",
                "the arena gate did not establish the fixture arena on this peer, so the scene the rest of"
                + " the observations were read against is not the admitted one");
        BossPresentationBeholsterGroup(group, BossPresentationBeholsterIssue == projectileInstanceIssue,
            "the published issue id is this ticket's (" + projectileInstanceIssue + ")");
        if (role == "B")
        {
            // The client owns no authority-side object; what it must show is that it did NOT spawn one.
            BeholsterController[] local = UnityEngine.Object.FindObjectsOfType(typeof(BeholsterController))
                as BeholsterController[];
            int localBodies = local == null ? 0 : local.Length;
            BossPresentationBeholsterGroup(group, localBodies == 0,
                "the client holds no authority-side BeholsterController of its own: " + localBodies);
            if (localBodies != 0)
                BossPresentationBeholsterUnobserved(group, "a client with no authority-side boss body",
                    localBodies + " BeholsterController(s) exist on the client, so its evidence is not"
                    + " replica-only");
            return;
        }
        BossPresentationBeholsterGroup(group, bossPresentationBeholsterActor != null && bossPresentationBeholsterBody != null,
            "the authority spawned the original boss and bound its own BeholsterController");
        BossPresentationBeholsterGroup(group, bossPresentationBeholsterActor != null
            && bossPresentationBeholsterActor.healthHaver != null && bossPresentationBeholsterActor.healthHaver.IsBoss,
            "the spawned actor is a real boss by the original's own IsBoss flag");
        BossPresentationBeholsterGroup(group, bossPresentationBeholsterSpecificIntroPresent
            || bossPresentationBeholsterSpecificIntroAbsent,
            "the entrance's own m_specificIntroDoer was read: "
            + (bossPresentationBeholsterSpecificIntroPresent ? "present" : "absent (generic path bound)"));
    }

    // The window really contained the sequence, or the harness says it did not. This is a harness
    // shortfall, not a product verdict, and it is never silently a pass.
    private void BossPresentationBeholsterGroupWindow()
    {
        string group = "performance";
        bossPresentationBeholsterGroup = group;
        bool covered = role == "B" ? bossPresentationBeholsterWindowFrames > 0
            : bossPresentationBeholsterWindowBeamFrames > 0 || bossPresentationBeholsterWindowTentacleFrames > 0
                || bossPresentationBeholsterWindowLaserFrames > 0 || bossPresentationBeholsterWindowIntroFrames > 0;
        BossPresentationBeholsterGroup(group, covered,
            "measured window contained the real sequence: frames=" + bossPresentationBeholsterWindowFrames
            + " introFrames=" + bossPresentationBeholsterWindowIntroFrames
            + " laserFrames=" + bossPresentationBeholsterWindowLaserFrames
            + " beamFrames=" + bossPresentationBeholsterWindowBeamFrames
            + " tentacleFrames=" + bossPresentationBeholsterWindowTentacleFrames);
        if (role == "A" && !covered)
        {
            BossPresentationBeholsterUnobserved(group, "a frame with the real sequence inside the measured window",
                "the window sampled " + bossPresentationBeholsterWindowFrames + " frames and neither the entrance,"
                + " the laser nor a tentacle volley was ever live in them, so sampleSeconds measured silence");
            BossPresentationBeholsterHarnessFailure("the measured window contained no frame with the live sequence ("
                + bossPresentationBeholsterWindowFrames + " frames sampled)");
        }
        BossPresentationBeholsterGroup(group, bossPresentationBeholsterLaserFrames.Count > 0 || role == "B",
            "the per-frame beam series covered the live beam: rows=" + bossPresentationBeholsterLaserFrames.Count);
        BossPresentationBeholsterGroup(group, projectileCaseFrameDrops == 0,
            "no frame interval was dropped from the bounded series (drops=" + projectileCaseFrameDrops + ")");
        if (projectileCaseFrameDrops > 0)
            BossPresentationBeholsterUnobserved(group, "every frame interval",
                projectileCaseFrameDrops + " interval(s) were discarded after the series reached its 20000-row"
                + " bound, so the frame-time percentiles are computed from a truncated series");
        BossPresentationBeholsterGroup(group, bossPresentationBeholsterNonFinite == 0,
            "every measurement was finite (nonFinite=" + bossPresentationBeholsterNonFinite + ")");
        if (bossPresentationBeholsterNonFinite > 0)
            BossPresentationBeholsterUnobserved(group, "finite measurements",
                bossPresentationBeholsterNonFinite + " measurement(s) were NaN or infinite and were excluded");
        BossPresentationBeholsterGroup(group, bossPresentationBeholsterLaserFrameRowsDropped == 0,
            "the beam frame series kept every frame (limit " + BossPresentationBeholsterMaximumLaserFrames + ")");
    }

    private void BossPresentationBeholsterGroupSync()
    {
        bossPresentationBeholsterGroup = "peersSync";
        if (role == "A")
        {
            // The authority's own product-side identity: the boss really was registered with the
            // product's enemy table, which is the channel the per-frame boss state rides on.
            bool registered = false;
            foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                if (Member<AIActor>(entry.Value, "actor") == bossPresentationBeholsterActor) registered = true;
            BossPresentationBeholsterGroup("peersSync", registered,
                "the authority registered the spawned original boss with the product's own enemy table");
            BossPresentationBeholsterGroup("peersSync", bossPresentationBeholsterAudioRowsDropped == 0,
                "every tracked audio row was kept (drops=" + bossPresentationBeholsterAudioRowsDropped + ")");
            BossPresentationBeholsterGroup("peersSync", bossPresentationBeholsterLoopStopTick >= 0 || bossPresentationBeholsterKilled,
                "the laser loop's own stop event was bound to the real callsite: tick="
                + bossPresentationBeholsterLoopStopTick);
            return;
        }
        // The client's numbers are its own replica tables', never the authority's.
        BossPresentationBeholsterGroup("peersSync", bossPresentationBeholsterClientIntroSprites > 0,
            "client holds at least one replicated boss entrance sprite: " + bossPresentationBeholsterClientIntroSprites);
        if (bossPresentationBeholsterClientIntroSprites <= 0)
            BossPresentationBeholsterUnobserved("peersSync", "a replicated boss entrance sprite on the client",
                "bossIntroSprites was empty for the whole window, so no received entrance frame was validated");
        BossPresentationBeholsterGroup("peersSync", bossPresentationBeholsterClientPhaseSeen >= 0,
            "client saw a replicated entrance phase: " + bossPresentationBeholsterClientPhaseSeen);
        if (bossPresentationBeholsterClientPhaseSeen < 0)
            BossPresentationBeholsterUnobserved("peersSync", "a replicated entrance phase on the client",
                "bossIntroPhaseSeen stayed empty, so no streamed phase reached the client");
        BossPresentationBeholsterGroup("peersSync", bossPresentationBeholsterClientChargeViews > 0
            || bossPresentationBeholsterClientChargePartsPeak > 0,
            "client drew at least one replicated 0xB2 charge part (views=" + bossPresentationBeholsterClientChargeViews
            + " peakParts=" + bossPresentationBeholsterClientChargePartsPeak + ")");
        if (bossPresentationBeholsterClientChargeViews <= 0 && bossPresentationBeholsterClientChargePartsPeak <= 0)
            BossPresentationBeholsterUnobserved("peersSync", "a replicated charge part on the client",
                "chargeViews stayed empty and no replica carried a part, so the received charge channel was"
                + " never validated");
        BossPresentationBeholsterGroup("peersSync", bossPresentationBeholsterClientChargeErrors == 0,
            "the product's own charge channel reported no error: errors=" + bossPresentationBeholsterClientChargeErrors);
        if (bossPresentationBeholsterClientChargeErrors > 0)
            BossPresentationBeholsterUnobserved("peersSync", "a charge channel without errors",
                bossPresentationBeholsterClientChargeErrors + " error(s) were recorded by the product's own charge"
                + " observation");
        BossPresentationBeholsterGroup("peersSync", bossPresentationBeholsterClientChargePartsPeak <= BossPresentationBeholsterMaximumReplicaParts,
            "the client's replica part count stayed inside the wire's own bound: peak="
            + bossPresentationBeholsterClientChargePartsPeak + " bound=" + BossPresentationBeholsterMaximumReplicaParts);
        BossPresentationBeholsterGroup("peersSync", bossPresentationBeholsterReplicaSnapshotsDropped == 0,
            "no client replica snapshot was dropped (limit "
            + BossPresentationBeholsterMaximumReplicaSnapshots + ")");
        BossPresentationBeholsterGroup("peersSync", !bossPresentationBeholsterClientNativeIntroRunning,
            "the client did not run the original entrance itself (nativeRunning="
            + bossPresentationBeholsterClientNativeIntroRunning + ")");
    }

    private void BossPresentationBeholsterGroupScreen()
    {
        string group = "screenVisible";
        bossPresentationBeholsterGroup = group;
        bool landed = false;
        for (int i = 0; i < bossPresentationBeholsterInFireCaptures.Count; i++)
            if ((bool)bossPresentationBeholsterInFireCaptures[i]["landed"]) landed = true;
        BossPresentationBeholsterGroup(group, landed, "a screenshot of the real sequence landed on disk on this peer");
        if (!landed)
            BossPresentationBeholsterUnobserved(group, "a screenshot of the real sequence on peer " + role,
                bossPresentationBeholsterCaptureRequested
                    ? "a capture was requested while the sequence was live but no non-empty PNG appeared"
                        + " within the timeout"
                    : "no capture was ever requested: no frame in the window had a live sequence to photograph");
        if (bossPresentationBeholsterCaptureFailed > 0)
            BossPresentationBeholsterUnobserved(group, "every requested capture landed",
                bossPresentationBeholsterCaptureFailed + " capture request(s) never produced a non-empty file");
        // The picture set is bounded at BossPresentationBeholsterCaptureLimit; a qualifying moment that
        // arrived after that budget was spent is published and named rather than absorbed.
        BossPresentationBeholsterGroup(group, !bossPresentationBeholsterCapturesTruncated,
            "the capture budget covered every moment the sequence was live (limit "
            + BossPresentationBeholsterCaptureLimit + ")");
        if (bossPresentationBeholsterCapturesTruncated)
            BossPresentationBeholsterUnobserved(group, "a capture of every moment the live sequence offered",
                "the " + BossPresentationBeholsterCaptureLimit + "-capture budget was already spent when a frame with"
                + " a live sequence arrived (first at frame " + bossPresentationBeholsterCapturesTruncatedFrame + ", "
                + bossPresentationBeholsterCapturesTruncatedSeconds.ToString("R", CultureInfo.InvariantCulture)
                + "s into the window), so those moments have no picture");
        BossPresentationBeholsterGroup(group, roomCameraEnabled,
            "the whole-room camera fixture was requested for this run (enabled=" + roomCameraEnabled + ")");
        if (roomCameraEnabled && roomCameraApplied == null && role == "B")
            BossPresentationBeholsterUnobserved(group, "the whole-room camera fixture posing the camera",
                "the fixture was enabled but never owned the camera on this peer, so its pictures are"
                + " native-zoom views that cannot contain the whole arena");
    }

    // ------------------------------------------------------------------ evidence

    private void WriteBossPresentationBeholsterEvidence()
    {
        List<Dictionary<string, object>> phases = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationBeholsterPhases.Count; i++)
        {
            BossPresentationBeholsterPhase row = bossPresentationBeholsterPhases[i];
            phases.Add(ChancebulonObject("phase", row.phase, "frames", row.frames,
                "introFrames", row.introFrames, "bossCardFrames", row.bossCardFrames,
                "firstFrame", row.firstFrame, "lastFrame", row.lastFrame,
                "firstSeconds", row.firstSeconds, "lastSeconds", row.lastSeconds,
                "firstClip", row.firstClip, "lastClip", row.lastClip,
                "clips", row.clips, "clipsDropped", row.clipsDropped,
                "eyeEnabledFrames", row.eyeEnabledFrames, "eyeDisabledFrames", row.eyeDisabledFrames,
                "eyeIds", row.eyeIds, "eyeIdsDropped", row.eyeIdsDropped,
                "pupilSamples", row.pupilSamples, "pupilMovedFrames", row.pupilMovedFrames,
                "pupilFirstX", row.pupilFirstX, "pupilFirstY", row.pupilFirstY,
                "pupilLastX", row.pupilLastX, "pupilLastY", row.pupilLastY,
                "pupilMinX", row.pupilMinX, "pupilMaxX", row.pupilMaxX,
                "pupilMinY", row.pupilMinY, "pupilMaxY", row.pupilMaxY,
                "laserActiveFrames", row.laserActiveFrames, "firingLaserFrames", row.firingLaserFrames,
                "beamPresentFrames", row.beamPresentFrames, "rendererFrames", row.rendererFrames,
                "firstFacing", row.firstFacing, "lastFacing", row.lastFacing,
                "minFacing", row.minFacing, "maxFacing", row.maxFacing));
        }
        List<Dictionary<string, object>> audio = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationBeholsterAudio.Count; i++)
            audio.Add(ChancebulonObject("ordinal", bossPresentationBeholsterAudio[i].ordinal,
                "event", bossPresentationBeholsterAudio[i].eventName, "frame", bossPresentationBeholsterAudio[i].frame,
                "seconds", bossPresentationBeholsterAudio[i].seconds, "object", bossPresentationBeholsterAudio[i].objectName,
                "isStop", bossPresentationBeholsterAudio[i].isStop));
        List<Dictionary<string, object>> vfx = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationBeholsterVfx.Count; i++)
            vfx.Add(ChancebulonObject("ordinal", bossPresentationBeholsterVfx[i].ordinal, "pool", bossPresentationBeholsterVfx[i].pool,
                "frame", bossPresentationBeholsterVfx[i].frame, "seconds", bossPresentationBeholsterVfx[i].seconds));
        List<Dictionary<string, object>> beams = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationBeholsterBeams.Count; i++)
        {
            BossPresentationBeholsterBeam row = bossPresentationBeholsterBeams[i];
            beams.Add(ChancebulonObject("ordinal", row.ordinal, "kind", row.kind, "frame", row.frame,
                "seconds", row.seconds, "angle", row.angle,
                "originX", row.originX, "originY", row.originY,
                "heightOffset", row.heightOffset, "rampHeightOffset", row.rampHeightOffset,
                "hitsPlayers", row.hitsPlayers, "hitsEnemies", row.hitsEnemies,
                "continueBeamArtToWall", row.continueToWall, "state", row.state,
                "ignoredBosses", row.ignoredBosses,
                "destroyFrame", row.destroyFrame, "destroySeconds", row.destroySeconds));
        }
        List<Dictionary<string, object>> tentacles = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationBeholsterTentacles.Count; i++)
        {
            BossPresentationBeholsterTentacle row = bossPresentationBeholsterTentacles[i];
            tentacles.Add(ChancebulonObject("ordinal", row.ordinal, "gunId", row.spawnGunId,
                "gun", row.gunName, "gunSprite", row.gunSprite,
                "gunPresentFrames", row.gunPresentFrames, "gunSpriteFrames", row.gunSpriteFrames,
                "gunAngleFirst", row.gunAngleFirst, "gunAngleLast", row.gunAngleLast, "gunFlipped", row.gunFlipped,
                "fireTimerFirst", row.fireTimerFirst, "fireTimerLast", row.fireTimerLast,
                "cooldownFirst", row.cooldownFirst, "cooldownLast", row.cooldownLast,
                "fires", row.fires, "singleFires", row.singleFires,
                "readyFrames", row.readyFrames, "blockedFrames", row.blockedFrames,
                "firstFireFrame", row.firstFireFrame, "lastFireFrame", row.lastFireFrame,
                "firstFireSeconds", row.firstFireSeconds, "lastFireSeconds", row.lastFireSeconds));
        }
        List<Dictionary<string, object>> snapshots = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationBeholsterReplicaSnapshots.Count; i++)
        {
            BossPresentationBeholsterReplicaSnapshot row = bossPresentationBeholsterReplicaSnapshots[i];
            snapshots.Add(ChancebulonObject("ordinal", row.ordinal, "frame", row.frame, "seconds", row.seconds,
                "enemy", row.enemy, "parts", row.parts, "visible", row.visible,
                "bodySprite", row.bodySprite, "bodySpriteId", row.bodySpriteId,
                "bodyScaleX", row.bodyScaleX, "bodyScaleY", row.bodyScaleY));
        }
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "beholster-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            List<ProjectileCaseFrame> frames = projectileCaseFrames ?? new List<ProjectileCaseFrame>();
            for (int i = 0; i < frames.Count; i++)
            {
                ProjectileCaseFrame frame = frames[i];
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0
                    + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms);
                if (frame.ms > 50f) over50++;
                if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0;
                lastGc = frame.gc0;
            }
        }
        times.Sort();
        Dictionary<string, object> groups = new Dictionary<string, object>();
        for (int i = 0; i < bossPresentationBeholsterGroupOrder.Count; i++)
            groups.Add(bossPresentationBeholsterGroupOrder[i], BossPresentationBeholsterGroupRow(bossPresentationBeholsterGroupOrder[i]));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", BossPresentationBeholsterIssue,
            "instanceId", projectileInstanceId, "projectileId", BossPresentationBeholsterProjectileId,
            "role", role, "validated", bossPresentationBeholsterValidated2, "passed", bossPresentationBeholsterPassed,
            "harnessFailed", bossPresentationBeholsterHarnessFailed, "harnessReason", bossPresentationBeholsterHarnessReason,
            "status", bossPresentationBeholsterHarnessFailed ? "FAIL_HARNESS"
                : bossPresentationBeholsterPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", BossPresentationBeholsterSelectorType,
            "bodyType", typeof(BeholsterController).FullName,
            "introType", typeof(GenericIntroDoer).FullName,
            "tentacleType", typeof(BeholsterTentacleController).FullName,
            "laserBehaviorType", bossPresentationBeholsterLaserBehaviorName,
            "laserTracking", bossPresentationBeholsterLaserTracking,
            "measurement", memberObservation(),
            "entry", bossPresentationBeholsterMatchedEntry, "enemyGuid", bossPresentationBeholsterGuid,
            "musicEvent", bossPresentationBeholsterMusicBound,
            "bankScanned", bossPresentationBeholsterBankScanned, "bankMatches", bossPresentationBeholsterBankMatches,
            "bankNoBody", bossPresentationBeholsterBankNoBody, "bankNoHealthHaver", bossPresentationBeholsterBankNoHealth,
            "bankNotBoss", bossPresentationBeholsterBankNotBoss, "bankNoIntro", bossPresentationBeholsterBankNoIntro,
            "bankNoTentacles", bossPresentationBeholsterBankNoTentacles,
            "bankNoResources", bossPresentationBeholsterBankNoResources,
            "bankScan", bossPresentationBeholsterScan,
            "specificIntroPresent", bossPresentationBeholsterSpecificIntroPresent,
            "specificIntroAbsent", bossPresentationBeholsterSpecificIntroAbsent,
            "bodySprites", bossPresentationBeholsterBodySpriteTotal,
            "eyeRegistered", bossPresentationBeholsterEyeRegistered, "pupilRegistered", bossPresentationBeholsterPupilRegistered,
            "ellipseCenterX", bossPresentationBeholsterFiringEllipseCenterX,
            "ellipseCenterY", bossPresentationBeholsterFiringEllipseCenterY,
            "ellipseA", bossPresentationBeholsterFiringEllipseA, "ellipseB", bossPresentationBeholsterFiringEllipseB,
            "triggerExplicit", bossPresentationBeholsterTriggered, "triggerFrame", bossPresentationBeholsterIntroTriggerFrame,
            "triggerSeconds", bossPresentationBeholsterIntroTriggerSeconds,
            "introCompleted", bossPresentationBeholsterIntroCompleted, "introEndFrame", bossPresentationBeholsterIntroEndFrame,
            "introEndSeconds", bossPresentationBeholsterIntroEndSeconds,
            "introCardStalled", bossPresentationBeholsterCardStalled, "cardSeen", bossPresentationBeholsterCardSeen,
            "introUnknownPhases", bossPresentationBeholsterUnknownPhases,
            "introPhaseRowsDropped", bossPresentationBeholsterPhaseRowsDropped,
            "introPhaseRowLimit", BossPresentationBeholsterMaximumPhases,
            "introPhaseClipLimit", BossPresentationBeholsterMaximumPhaseClips,
            "introEyeIdLimit", BossPresentationBeholsterMaximumEyeIds,
            "phases", phases,
            "laserCyclesRequested", bossPresentationBeholsterLaserCycles,
            "laserCycleInvoked", bossPresentationBeholsterLaserCycleInvoked,
            "laserChargeTime", bossPresentationBeholsterChargeTime,
            "laserFiringTime", bossPresentationBeholsterFiringTime,
            "laserMaxTurnRate", bossPresentationBeholsterMaxTurnRate,
            "chargeClipSeen", bossPresentationBeholsterChargeClipSeen,
            "eyelaserClipSeen", bossPresentationBeholsterEyelaserClipSeen,
            "laserActiveSeen", bossPresentationBeholsterLaserActiveSeen, "beamSeen", bossPresentationBeholsterBeamSeen,
            "chargeUpVfxSeen", bossPresentationBeholsterChargeUpVfxSeen,
            "chargeDownVfxSeen", bossPresentationBeholsterChargeDownVfxSeen,
            "vfxRowsDropped", bossPresentationBeholsterVfxRowsDropped,
            "vfxRowLimit", BossPresentationBeholsterMaximumVfxRows,
            "cycleRowsDropped", bossPresentationBeholsterCycleRowsDropped,
            "cycleRowLimit", BossPresentationBeholsterMaximumCycleRows,
            "cycleRows", bossPresentationBeholsterCycleRows,
            "beamRows", beams, "beamRowsDropped", bossPresentationBeholsterBeamRowsDropped,
            "beamRowLimit", BossPresentationBeholsterMaximumBeamRows,
            "beamDestroyTick", bossPresentationBeholsterBeamDestroyTick,
            "beamDestroyedAfterDeath", bossPresentationBeholsterBeamDestroyedAfterDeath,
            "beamHitPlayers", bossPresentationBeholsterHitPlayers, "beamHitEnemies", bossPresentationBeholsterHitEnemies,
            "beamContinueToWall", bossPresentationBeholsterContinueToWall,
            "ignoredBossesPeak", bossPresentationBeholsterIgnoreBossesPeak,
            "ignoreBossesPeakRead", bossPresentationBeholsterIgnoreBossesRead,
            "beamOriginSamples", bossPresentationBeholsterOriginSamples,
            "beamOriginMismatches", bossPresentationBeholsterOriginMismatches,
            "beamOriginsMin", bossPresentationBeholsterOriginsMin, "beamOriginsMax", bossPresentationBeholsterOriginsMax,
            "eyeSwapSeen", bossPresentationBeholsterEyeSwapSeen,
            "pupilMoved", bossPresentationBeholsterPupilMoved,
            "eyeIdDrops", bossPresentationBeholsterEyeIdDrops, "clipDrops", bossPresentationBeholsterClipDrops,
            "tentaclesFound", bossPresentationBeholsterTentaclesExpected,
            "tentacleRowsDropped", bossPresentationBeholsterTentacleRowsDropped,
            "tentacleRowLimit", BossPresentationBeholsterMaximumTentacles,
            "tentaclesInvoked", bossPresentationBeholsterTentaclesInvoked,
            "tentacles", tentacles,
            "tentacleFireRows", bossPresentationBeholsterTentacleFires,
            "tentacleFireRowsDropped", bossPresentationBeholsterTentacleFiresDropped,
            "tentacleFireRowLimit", BossPresentationBeholsterMaximumTentacleFires,
            "deathViaHealthHaver", bossPresentationBeholsterDeathViaHealthHaver, "deathFrame", bossPresentationBeholsterDeathTick,
            "damagedTeardownRan", bossPresentationBeholsterDamagedTeardownRan,
            "teardownObservations", bossPresentationBeholsterBeamTeardownObserved,
            "deathAnimationComplete", bossPresentationBeholsterDeathAnimCompleted,
            "deathAnimationFrame", bossPresentationBeholsterDeathAnimTick,
            "bossBarWasActive", bossPresentationBeholsterBossBarWasActive,
            "bossBarRetired", bossPresentationBeholsterBossBarRetired,
            "finalized", bossPresentationBeholsterFinalized,
            "entityRetired", bossPresentationBeholsterEntityRetired,
            "tentacleRenderersDisabled", bossPresentationBeholsterTentacleRenderersDisabled,
            "tentacleRenderersTotal", bossPresentationBeholsterTentacleRenderersTotal,
            "loopStopTick", bossPresentationBeholsterLoopStopTick,
            "bodyHealthFirst", bossPresentationBeholsterBodyHealthFirst,
            "bodyHealthLast", bossPresentationBeholsterBodyHealthLast,
            "bodyArmorFirst", bossPresentationBeholsterBodyArmorFirst,
            "bodyArmorLast", bossPresentationBeholsterBodyArmorLast,
            "groundFacingSeen", bossPresentationBeholsterGroundFacingSeen,
            "upFacingSeen", bossPresentationBeholsterUpFacingSeen,
            "audio", audio, "audioPosts", bossPresentationBeholsterAudioPosts,
            "untrackedAudioPosts", bossPresentationBeholsterUntrackedAudioPosts,
            "audioRowsDropped", bossPresentationBeholsterAudioRowsDropped,
            "audioRowLimit", BossPresentationBeholsterMaximumAudioRows,
            "chargeVfx", vfx,
            "clientIntroSprites", bossPresentationBeholsterClientIntroSprites,
            "clientBossFrames", bossPresentationBeholsterClientBossFrames,
            "clientPhaseSeen", bossPresentationBeholsterClientPhaseSeen,
            "clientChargeViews", bossPresentationBeholsterClientChargeViews,
            "clientChargeOwners", bossPresentationBeholsterClientChargeOwners,
            "clientChargePartsPeak", bossPresentationBeholsterClientChargePartsPeak,
            "clientChargeSequences", bossPresentationBeholsterClientChargeSequences,
            "clientChargeSequenceRaw", bossPresentationBeholsterClientChargeSequenceRaw,
            "clientChargeErrors", bossPresentationBeholsterClientChargeErrors,
            "clientChargePartLimit", BossPresentationBeholsterMaximumReplicaParts,
            "clientReplicaSnapshots", snapshots,
            "clientReplicaSnapshotLimit", BossPresentationBeholsterMaximumReplicaSnapshots,
            "clientReplicaSnapshotsDropped", bossPresentationBeholsterReplicaSnapshotsDropped,
            "clientNativeIntroRunning", bossPresentationBeholsterClientNativeIntroRunning,
            "conclusions", groups,
            "unobserved", bossPresentationBeholsterUnobserved.Count > 0,
            "unobservedCount", bossPresentationBeholsterUnobserved.Count, "unobservedItems", bossPresentationBeholsterUnobserved,
            "hostIds", hostIds,
            "windowFrames", bossPresentationBeholsterWindowFrames,
            "windowIntroFrames", bossPresentationBeholsterWindowIntroFrames,
            "windowLaserFrames", bossPresentationBeholsterWindowLaserFrames,
            "windowBeamFrames", bossPresentationBeholsterWindowBeamFrames,
            "windowTentacleFrames", bossPresentationBeholsterWindowTentacleFrames,
            "windowBodyFrames", bossPresentationBeholsterWindowBodyFrames,
            "laserFrameRows", bossPresentationBeholsterLaserFrames,
            "laserFrameRowsDropped", bossPresentationBeholsterLaserFrameRowsDropped,
            "laserFrameRowLimit", BossPresentationBeholsterMaximumLaserFrames,
            "nonFiniteMeasurements", bossPresentationBeholsterNonFinite,
            "boundary", "One original Beholster body per run, entered through the entrance's own public"
                + " TriggerSequence (an explicit, recorded call: the fixture arena is an ENTRANCE room with no"
                + " native boss trigger zone) and through the controller's own four public laser entry points"
                + " in the order its only native caller uses them, plus the controller's own two tentacle"
                + " entry points. The boss's behavior, damage, collision and permission logic are left exactly"
                + " as the prefab carries them; nothing is cropped, re-weighted or replaced, and no native"
                + " asset is mutated. The client's numbers are its own replica tables' (bossIntroSprites,"
                + " bossFrames, bossIntroPhaseSeen, chargeViews), never the authority's. rendererEnabled is"
                + " Unity's Renderer.enabled component flag and is never presented as evidence that anything"
                + " reached the screen. Every bounded collection routes its drops into this file's"
                + " unobserved/uncovered machinery with the cap derived in a comment.",
            "inFireCaptures", bossPresentationBeholsterInFireCaptures,
            "captureRequested", bossPresentationBeholsterCaptureRequested,
            "inFireCaptureLimit", BossPresentationBeholsterCaptureLimit,
            "inFireCapturesTruncated", bossPresentationBeholsterCapturesTruncated,
            "inFireCapturesTruncatedFrame", bossPresentationBeholsterCapturesTruncatedFrame,
            "inFireCapturesTruncatedSeconds", bossPresentationBeholsterCapturesTruncatedSeconds,
            "inFireCaptureLandings", BossPresentationBeholsterCaptureLandings(),
            "checks", bossPresentationBeholsterChecks,
            "uncovered", bossPresentationBeholsterUncoveredItems.Count > 0,
            "uncoveredCount", bossPresentationBeholsterUncoveredItems.Count,
            "uncoveredItems", bossPresentationBeholsterUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", bossPresentationBeholsterObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "fixtureHealthNoRefill", true,
            "fixtureHealthRestored", fixtureHealthRestored,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "bossBehaviorLeftEnabled", true, "bossDamageUnmodified", true, "roomCameraEnabled", roomCameraEnabled,
            "roomCameraApplied", roomCameraApplied != null);
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Beholster evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static string BossPresentationBeholsterFileHash(string path)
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
    private int BossPresentationBeholsterCaptureLandings()
    {
        int landed = 0;
        for (int i = 0; i < bossPresentationBeholsterInFireCaptures.Count; i++)
            if ((bool)bossPresentationBeholsterInFireCaptures[i]["landed"]) landed++;
        return landed;
    }

    // The observation mode this driver publishes is the launch's own -etgm-projectile-observation.
    private string memberObservation()
    {
        string value = Arg("-etgm-projectile-observation");
        return String.IsNullOrEmpty(value) ? "Motion" : value;
    }
}

// #82: read-only, bounded observation of the exact 0x30 lifecycle for Beholster guns.
// Terminal counts alone cannot distinguish never-created from already-destroyed bullets.
public sealed partial class RealPlayProbe
{
    private sealed class BhProjectileTrace
    {
        public int received, createCalls, created, failed, removed;
        public string failure = "-";
        public string createdName = "-";
        public string createdAt = "-";
        public string createdPosition = "-";
        public string removedPosition = "-";
        public string failureDetail = "-";
        public string lastFailureDetail = "-";
        public string last = "-";
    }

    private readonly Dictionary<ushort, BhProjectileTrace> BhProjectileTraces = new Dictionary<ushort, BhProjectileTrace>();
    private readonly Dictionary<uint, int> BhProjectileIds = new Dictionary<uint, int>();
    private static readonly ushort[] BhProjectileGunIds = { 32, 90, 129 };
            private FieldInfo BhTraceStateId, BhTraceStateOwner, BhTraceStateKind, BhTraceStateTemplate, BhTraceStateProjectile;
            private FieldInfo BhTraceStateTerminalEffects, BhTraceStateTerminalCollision;
    private readonly HashSet<uint> BhGrenadeCaptureIds = new HashSet<uint>();
    private readonly HashSet<uint> BhGrenadeReceiptIds = new HashSet<uint>();
    private readonly List<string> BhAudioEvents = new List<string>();
    private readonly List<string> BhAudioPlaybackEvents = new List<string>();
    private static readonly string[] BhAudioNames = {
        "Play_ENM_beholster_charging_01", "Play_ENM_deathray_charge_01", "Play_ENM_deathray_shot_01",
        "Stop_ENM_deathray_loop_01", "Play_ENM_death", "Play_MUS_Boss_Theme_Beholster"
    };
    private static bool BhAudioRelevant(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        for (int i = 0; i < BhAudioNames.Length; i++) if (name == BhAudioNames[i]) return true;
        return false;
    }
    private static string BhAudioSummary(RealPlayProbe probe)
    {
        return " nativeAudio=[" + string.Join(";", probe.BhAudioEvents.ToArray())
            + "] playbackAudio=[" + string.Join(";", probe.BhAudioPlaybackEvents.ToArray()) + "]";
    }

    public static void BhAudioObserved(object origin, string eventName, UnityEngine.Object source, int site, uint playingId, object owner, object emitterOwner)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant(eventName)) return;
        string row = BhAudioBinding(probe, eventName, source, site, owner, emitterOwner);
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-CAPTURE " + row + " playingId=" + playingId
            + " originPlugin=" + (probe.BossFixtureMemberValue(origin, "plugin") != null)
            + " originFloor=" + probe.BossFixtureMemberValue(origin, "floor")
            + " hostFloor=" + probe.Field<int>("hostFloorCounter")
            + " originLease=" + probe.BossFixtureMemberValue(origin, "lease")
            + " currentLease=" + probe.Field<object>("authoredAudioCaptureLease"));
    }

    private static string BhAudioBinding(RealPlayProbe probe, string eventName, UnityEngine.Object source, int site, object owner, object emitterOwner)
    {
        string ownerState = probe.BossFixtureMemberValue(owner, "state") == null ? "none" : "bound";
        string ownerLease = probe.BossFixtureMemberValue(owner, "lease") == null ? "none" : "bound";
        string emitterLease = probe.BossFixtureMemberValue(emitterOwner, "lease") == null ? "none" : "bound";
        bool ownerCurrent = ownerState == "none" || (bool)probe.Call("AuthoredAudioEnemyOwnerCurrent", owner, source, site);
        return eventName + " site=" + site + " owner=" + ownerState + " ownerLease=" + ownerLease
            + " emitterLease=" + emitterLease + " ownerCurrent=" + ownerCurrent
            + " source=" + (source == null ? "-" : source.GetType().Name);
    }

    public static void BhAudioDelivery(object observation)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant((string)probe.BossFixtureMemberValue(observation, "eventName"))) return;
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-DELIVERY " + BhAudioBinding(probe,
            (string)probe.BossFixtureMemberValue(observation, "eventName"), (UnityEngine.Object)probe.BossFixtureMemberValue(observation, "source"),
            (int)probe.BossFixtureMemberValue(observation, "site"), probe.BossFixtureMemberValue(observation, "owner"), probe.BossFixtureMemberValue(observation, "emitterOwner"))
            + " positionKnown=" + probe.BossFixtureMemberValue(observation, "positionKnown"));
    }

    public static void BhAudioDelivered(object observation, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe != null && BhAudioRelevant((string)probe.BossFixtureMemberValue(observation, "eventName")))
            probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-DELIVERY-RESULT " + probe.BossFixtureMemberValue(observation, "eventName") + " " + __result);
    }

    public static void BhAudioPostEntry(string eventName, GameObject emitter, UnityEngine.Object source, int site)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant(eventName)) return;
        EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-ENTRY " + eventName + " site=" + site
            + " plugin=" + (plugin != null) + " hosting=" + (plugin != null && probe.Field<bool>("hosting"))
            + " session=" + (plugin != null && probe.Field<bool>("sessionStarted")) + " ready=" + probe.Field<bool>("authoredAudioCaptureReady")
            + " hostFloor=" + (plugin == null ? -1 : probe.Field<int>("hostFloorCounter"))
            + " source=" + (source == null ? "-" : source.GetType().Name)
            + " owner=" + (source as AIActor == null ? "-" : ((AIActor)source).EnemyGuid));
    }

    public static void BhAudioPosted(string __0, GameObject __1, uint __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant(__0)) return;
        string row = __0 + " playingId=" + __result + " emitter=" + (__1 == null ? "-" : __1.name);
        if (probe.BhAudioEvents.Count < 96) probe.BhAudioEvents.Add(row);
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO " + row);
    }

    public static void BhAudioPlaybackPosted(string eventName, GameObject target, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant(eventName)) return;
        string row = eventName + " attempted=" + __result + " emitter=" + (target == null ? "-" : target.name);
        if (probe.BhAudioPlaybackEvents.Count < 96) probe.BhAudioPlaybackEvents.Add(row);
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-PLAYBACK " + row);
    }


    [ThreadStatic] private static uint BhVfxProjectileId;
    [ThreadStatic] private static string BhVfxContext;
    // SpawnVFX is a global service. A long-lived "current grenade id" would attribute every
    // unrelated bullet's effect to the last grenade observed, which is not causation. Only a
    // call made inside this trace's own synchronous bracket may be attributed; depth survives
    // nesting so a nested native spawn cannot be stolen by an outer bracket.
    [ThreadStatic] private static int BhVfxScopeDepth;
    [ThreadStatic] private static uint BhVfxQueuedId;
    [ThreadStatic] private static string BhVfxQueuedContext;

    private static void BhVfxEnter(uint id, string context)
    {
        if (BhVfxScopeDepth == 0) { BhVfxProjectileId = id; BhVfxContext = context; }
        else { BhVfxQueuedId = id; BhVfxQueuedContext = context; }
        BhVfxScopeDepth++;
    }

    private static void BhVfxExit()
    {
        if (BhVfxScopeDepth <= 0) return;
        BhVfxScopeDepth--;
        if (BhVfxScopeDepth == 0) { BhVfxProjectileId = 0; BhVfxContext = null; }
        else if (BhVfxQueuedId != 0) { BhVfxProjectileId = BhVfxQueuedId; BhVfxContext = BhVfxQueuedContext; BhVfxQueuedId = 0; }
    }
    private readonly HashSet<string> BhVfxRows = new HashSet<string>();

    private static void BhVfxNote(RealPlayProbe probe, string text)
    {
        if (probe != null && probe.BhVfxRows.Add(text)) probe.BossFixtureLogBoth("BEHOLSTER-VFX " + text);
    }

    public static void BhVfxSpawnObserved(GameObject prefab, GameObject __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || BhVfxProjectileId == 0) return;
        int gun;
        if (!probe.BhProjectileIds.TryGetValue(BhVfxProjectileId, out gun)
            || Array.IndexOf(BhProjectileGunIds, (ushort)gun) < 0) return;
        BhVfxNote(probe, "id=" + BhVfxProjectileId + " role=" + probe.role + " context=" + BhVfxContext
            + " prefab=" + (prefab == null ? "null" : prefab.name)
            + " result=" + (__result == null ? "null" : __result.name));
    }

    private void BhGrenadeVfxSample(uint id, Projectile projectile, string phase)
    {
        if (projectile == null) return;
        string text = "id=" + id + " role=" + role + " phase=" + phase + " name=" + projectile.name
            + " trailRenderer=" + (projectile.TrailRenderer != null)
            + " customTrail=" + (projectile.CustomTrailRenderer != null)
            + " particleTrail=" + (projectile.ParticleTrail != null);
        ProjectileSpawnedTrailModifier[] spawned = projectile.GetComponentsInChildren<ProjectileSpawnedTrailModifier>(true);
        for (int i = 0; i < spawned.Length; i++)
            text += " spawned[" + i + "].enabled=" + spawned[i].enabled + " period=" + spawned[i].SpawnPeriod
                + " prefab=" + (spawned[i].TrailPrefab == null ? "null" : spawned[i].TrailPrefab.name)
                + " offset=" + spawned[i].WorldSpaceSpawnOffset;
        ProjectileTrailRendererController[] controllers = projectile.GetComponentsInChildren<ProjectileTrailRendererController>(true);
        for (int i = 0; i < controllers.Length; i++) text += " controller[" + i + "].enabled=" + controllers[i].enabled;
        // The homing missile's tail is a Trail child driven by TrailController; it never shows
        // up as TrailRenderer/ParticleTrail, so it needs its own reading.
        TrailController[] tiled = projectile.GetComponentsInChildren<TrailController>(true);
        text += " trailControllers=" + tiled.Length;
        for (int i = 0; i < tiled.Length; i++)
            text += " tiled[" + i + "].enabled=" + (tiled[i] != null && tiled[i].enabled)
                + " childOfProjectile=" + (tiled[i] != null && tiled[i].transform.parent != null
                    && tiled[i].transform.parent.IsChildOf(projectile.transform));
        ExplosiveModifier explosive = projectile.GetComponent<ExplosiveModifier>();
        text += " explosive=" + (explosive != null);
        if (explosive != null)
            text += " doExplosion=" + explosive.doExplosion + " effect="
                + (explosive.explosionData == null || explosive.explosionData.effect == null
                    ? "null" : explosive.explosionData.effect.name)
                + " default=" + (explosive.explosionData != null && explosive.explosionData.useDefaultExplosion);
        if (projectile.hitEffects != null)
            text += " suppressOffscreen=" + projectile.hitEffects.suppressHitEffectsIfOffscreen
                + " vertical=" + projectile.hitEffects.HasTileMapVerticalEffects
                + " horizontal=" + projectile.hitEffects.HasTileMapHorizontalEffects
                + " cameraVisible=" + (GameManager.Instance != null && GameManager.Instance.MainCameraController != null
                    && GameManager.Instance.MainCameraController.PointIsVisible(projectile.transform.position, 0.05f))
                + " hitDeath=" + projectile.hitEffects.HasProjectileDeathVFX
                + " midair=" + (projectile.hitEffects.overrideMidairDeathVFX == null
                    ? "null" : projectile.hitEffects.overrideMidairDeathVFX.name)
                + " suppressMidair=" + projectile.hitEffects.suppressMidairDeathVfx;
        BhVfxNote(this, text);
    }

    public static void BhGrenadeTerminalObserved(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || packet == null || packet.Length < 12 || packet[4] != 0x31) return;
        for (int i = 0; i < packet[6]; i++)
        {
            uint id = BitConverter.ToUInt32(packet, 8 + i * 4);
            int gun;
            if (probe.BhProjectileIds.TryGetValue(id, out gun)
                && Array.IndexOf(BhProjectileGunIds, (ushort)gun) >= 0)
                probe.BossFixtureLogBoth("BEHOLSTER-VFX-TERMINAL id=" + id + " gun=" + gun + " role=" + probe.role + " effects=" + packet[7]
                    + (packet.Length == 28 ? " contact=" + BitConverter.ToSingle(packet, 12) + "," + BitConverter.ToSingle(packet, 16)
                        + " normal=" + BitConverter.ToSingle(packet, 20) + "," + BitConverter.ToSingle(packet, 24) : ""));
        }
    }

    private void InstallBhProjectileTrace(HarmonyLib.Harmony observation)
    {
        if (Arg("-etgm-boss-room-entry") != "boss-presentation-beholster-room") return;
        Type product = typeof(EtgMultiplayerPlugin);
        MethodInfo receive = AccessTools.Method(product, "HandleProjectileSnapshot");
        MethodInfo create = AccessTools.Method(product, "CreateRemoteProjectileCore");
        MethodInfo destroy = AccessTools.Method(product, "DestroyRemoteProjectile");
        MethodInfo hostDestroy = AccessTools.Method(product, "RemoveHostProjectile");
        MethodInfo hostRegister = AccessTools.Method(product, "RegisterHostProjectile");
        if (receive == null || create == null || destroy == null || hostDestroy == null || hostRegister == null)
            throw new MissingMethodException("Beholster projectile trace target missing");
        Type state = create.GetParameters()[0].ParameterType;
        BhTraceStateId = AccessTools.Field(state, "id");
        BhTraceStateOwner = AccessTools.Field(state, "owner");
        BhTraceStateKind = AccessTools.Field(state, "kind");
        BhTraceStateTemplate = AccessTools.Field(state, "template");
        BhTraceStateProjectile = AccessTools.Field(state, "projectile");
        BhTraceStateTerminalEffects = AccessTools.Field(state, "terminalEffects");
        BhTraceStateTerminalCollision = AccessTools.Field(state, "terminalCollision");
        observation.Patch(receive, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileSnapshotObserved"));
        observation.Patch(create, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileCreateObserved"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileCreateResultObserved"));
        observation.Patch(destroy, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileDestroyObserved"));
        observation.Patch(hostDestroy, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileDestroyObserved"));
        observation.Patch(hostRegister, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhHostProjectileRegistered"));
        MethodInfo spawnVfx = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
        MethodInfo tickPresentation = AccessTools.Method(product, "TickRemoteProjectilePresentation");
        MethodInfo replayTerminal = AccessTools.Method(product, "ReplayRemoteProjectileTerminal");
        MethodInfo remove = AccessTools.Method(product, "HandleProjectileRemove");
        MethodInfo nativeTrail = typeof(ProjectileSpawnedTrailModifier).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        if (spawnVfx == null || tickPresentation == null || replayTerminal == null || remove == null || nativeTrail == null)
            throw new MissingMethodException("Beholster VFX trace target missing");
        observation.Patch(spawnVfx, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhVfxSpawnObserved"));
        // `ProjectileImpactVFXPool.SpawnVFXEnemy` (the enemy/object impact path) calls the
        // four-argument overload, so patching only the three-argument one made every enemy
        // and object impact invisible to this trace while the tile-map path still showed up.
        MethodInfo spawnVfxPooled = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
        if (spawnVfxPooled == null) throw new MissingMethodException("SpawnVFX(4) trace target missing");
        observation.Patch(spawnVfxPooled, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhVfxSpawnObserved"));
        observation.Patch(tickPresentation, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhGrenadeTickObserved"));
        observation.Patch(replayTerminal,
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhGrenadeReplayObserved"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhGrenadeReplayObservedEnd"));
        observation.Patch(remove, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhGrenadeTerminalObserved"));
        observation.Patch(nativeTrail,
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhNativeTrailObserved"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhNativeTrailObservedEnd"));
        observation.Patch(AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioPosted"));
        MethodInfo playback = AccessTools.Method(product, "AuthoredAudioPlaybackPostEvent");
        if (playback == null) throw new MissingMethodException("Beholster audio playback trace target missing");
        observation.Patch(playback, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioPlaybackPosted"));
        observation.Patch(AccessTools.Method(product, "PostAuthoredAudio"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioPostEntry"));
        observation.Patch(AccessTools.Method(product, "ObserveAuthoredAudio"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioObserved"));
        observation.Patch(AccessTools.Method(product, "TryMakeAuthoredAudioDelivery"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioDelivery"), postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioDelivered"));
    }

    private static BhProjectileTrace BhTraceFor(RealPlayProbe probe, ushort gun, bool create)
    {
        if (probe == null || Array.IndexOf(BhProjectileGunIds, gun) < 0) return null;
        BhProjectileTrace trace;
        if (!probe.BhProjectileTraces.TryGetValue(gun, out trace) && create)
            probe.BhProjectileTraces[gun] = trace = new BhProjectileTrace();
        return trace;
    }

    private static string BhTraceSummary(RealPlayProbe probe)
    {
        string result = "";
        for (int i = 0; i < BhProjectileGunIds.Length; i++)
        {
            ushort gun = BhProjectileGunIds[i];
            BhProjectileTrace trace = BhTraceFor(probe, gun, false);
            if (trace == null) result += " gun=" + gun + ":unobserved";
            else result += " gun=" + gun + " rx=" + trace.received + " calls=" + trace.createCalls
                + " created=" + trace.created + " failed=" + trace.failed + " removed=" + trace.removed
                + " failure=" + trace.failure + " name=" + trace.createdName
                + " createdAt=" + trace.createdAt + " createdPos=" + trace.createdPosition
                + " removedPos=" + trace.removedPosition + " why=" + trace.lastFailureDetail + " last=" + trace.last;
        }
        return result;
    }

    public static void BhProjectileSnapshotObserved(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || packet == null || packet.Length < 16 || packet[4] != 0x30) return;
        int count = packet[6];
        for (int i = 0; i < count; i++)
        {
            int offset = 16 + i * 48;
            if (offset + 48 > packet.Length) break;
            ushort gun = BitConverter.ToUInt16(packet, offset + 8);
            BhProjectileTrace trace = BhTraceFor(probe, gun, true);
            if (trace == null) continue;
            trace.received++;
            uint id = BitConverter.ToUInt32(packet, offset);
            probe.BhProjectileIds[id] = gun;
            trace.last = "rx id=" + id + " kind=" + packet[offset + 6] + " module=" + packet[offset + 10]
                + " variant=" + packet[offset + 11];
            if (gun == 32 && probe.BhGrenadeReceiptIds.Add(id))
                probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-RX id=" + id + " pos=" + BitConverter.ToSingle(packet, offset + 12).ToString("0.000", CultureInfo.InvariantCulture)
                    + "," + BitConverter.ToSingle(packet, offset + 16).ToString("0.000", CultureInfo.InvariantCulture)
                    + " velocity=" + BitConverter.ToSingle(packet, offset + 20).ToString("0.000", CultureInfo.InvariantCulture)
                    + "," + BitConverter.ToSingle(packet, offset + 24).ToString("0.000", CultureInfo.InvariantCulture));
        }
    }

    public static void BhProjectileCreateObserved(object state, bool staged)
    {
        RealPlayProbe probe = instance;
        if (probe == null || state == null) return;
        ushort gun = (ushort)probe.BhTraceStateTemplate.GetValue(state);
        BhProjectileTrace trace = BhTraceFor(probe, gun, true);
        if (trace == null) return;
        trace.createCalls++;
        uint id = (uint)probe.BhTraceStateId.GetValue(state);
        if (gun == 32) probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-CREATE-CALL id=" + id + " staged=" + staged);
        probe.BhProjectileIds[id] = gun;
        trace.last = "create-call id=" + id + " staged=" + staged;
    }

    private static uint BhProjectileId(RealPlayProbe probe, Projectile projectile, bool host)
    {
        IDictionary ids = probe.Field<IDictionary>(host ? "hostProjectileIds" : "remoteProjectileIds");
        return projectile != null && ids.Contains(projectile) ? (uint)ids[projectile] : 0u;
    }

    // Every traced entry in BhProjectileGunIds is an actual Beholster tentacle gun, so the
    // presentation trace must cover all of them. Restricting it to 32 silently hid the
    // homing missile, which owns the ExplosiveModifier payload the user reported missing.
    private static bool BhGrenadeId(RealPlayProbe probe, uint id)
    {
        int gun;
        return id != 0 && probe.BhProjectileIds.TryGetValue(id, out gun)
            && Array.IndexOf(BhProjectileGunIds, (ushort)gun) >= 0;
    }

    private static int BhGunOf(RealPlayProbe probe, uint id)
    {
        int gun;
        return probe.BhProjectileIds.TryGetValue(id, out gun) ? gun : -1;
    }

    public static void BhNativeTrailObserved(ProjectileSpawnedTrailModifier __instance)
    {
        RealPlayProbe probe = instance;
        // The bracket must open unconditionally so its postfix always pairs. A foreign
        // projectile opens with id 0, which suppresses attribution for the whole call.
        uint id = 0;
        if (probe != null && __instance != null)
        {
            Projectile projectile = __instance.GetComponent<Projectile>();
            id = BhProjectileId(probe, projectile, probe.role == "A");
            if (!BhGrenadeId(probe, id)) id = 0;
        }
        BhVfxEnter(id, "native-trail");
    }

    public static void BhNativeTrailObservedEnd()
    {
        BhVfxExit();
    }

    public static void BhGrenadeTickObserved(Projectile projectile)
    {
        RealPlayProbe probe = instance;
        if (probe == null) return;
        uint id = BhProjectileId(probe, projectile, false);
        if (!BhGrenadeId(probe, id)) return;
        // A tick is not a VFX causal frame: it runs after the fact. Sampling only.
        probe.BhGrenadeVfxSample(id, projectile, "tick");
    }

    public static void BhGrenadeReplayObserved(Projectile projectile, byte effects)
    {
        RealPlayProbe probe = instance;
        // Open before any early return: the postfix must always find a matching bracket.
        if (probe == null) { BhVfxEnter(0, null); return; }
        uint id = BhProjectileId(probe, projectile, false);
        if (id == 0 && projectile != null)
        {
            IDictionary identities = probe.Field<IDictionary>("remoteProjectilePresentationIds");
            if (identities.Contains(projectile)) id = (uint)identities[projectile];
        }
        probe.BhGrenadeVfxSample(id, projectile, "terminal");
        BhVfxEnter(BhGrenadeId(probe, id) ? id : 0, "terminal effects=" + effects);
    }

    public static void BhGrenadeReplayObservedEnd()
    {
        BhVfxExit();
    }

    public static void BhProjectileCreateResultObserved(object state, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || state == null) return;
        ushort gun = (ushort)probe.BhTraceStateTemplate.GetValue(state);
        BhProjectileTrace trace = BhTraceFor(probe, gun, true);
        if (trace == null) return;
        if (!__result)
        {
            trace.failed++;
            uint failedId = (uint)probe.BhTraceStateId.GetValue(state);
            FrameWorkGovernor governor = probe.Field<FrameWorkGovernor>("workGovernor");
            IDictionary live = probe.Field<IDictionary>("remoteProjectiles");
            IDictionary pending = probe.Field<IDictionary>("pendingProjectiles");
            trace.lastFailureDetail = "id=" + failedId + " live=" + live.Contains(failedId) + " pending=" + pending.Contains(failedId)
                + " governor=" + governor.Enabled + " remainingMs=" + governor.RemainingMsAt(System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("0.000", CultureInfo.InvariantCulture)
                + " quota=" + governor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile)
                + " granted=" + governor.CreateGranted(FrameWorkGovernor.CreateClassProjectile)
                + " deferred=" + governor.CreateDeferredItems(FrameWorkGovernor.CreateClassProjectile)
                + " exceptions=" + probe.Field<long>("projectileCreationFailures")
                + " tombstones=" + probe.Field<long>("projectileCreateTombstoneSkips");
            trace.last = "create-failed";
            probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-FAILED " + trace.failureDetail);
            return;
        }
        trace.created++;
        Projectile projectile = probe.BhTraceStateProjectile.GetValue(state) as Projectile;
        if (projectile == null) { trace.createdName = "null-projectile"; trace.last = "created-null"; return; }
        trace.createdName = projectile.name;
        trace.createdAt = "type=" + projectile.GetType().Name + " frame=" + Time.frameCount + " seconds=" + Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture);
        uint createdId = (uint)probe.BhTraceStateId.GetValue(state);
        trace.createdPosition = BhTracePosition(projectile);
        if (trace.lastFailureDetail != "-") { trace.failureDetail = "recovered-after-budget-refusal " + trace.lastFailureDetail; trace.lastFailureDetail = "-"; }
        // Cover every traced tentacle gun, not only the football: the homing missile is the
        // prefab that carries the explosive the user reported missing on the client.
        probe.BhGrenadeVfxSample(createdId, projectile, "created");
        if (probe.BhGrenadeCaptureIds.Add(createdId)) probe.StartCoroutine(probe.CaptureBhGrenadeWindow(createdId));
        trace.last = "created visible=" + (projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled)
            + " active=" + projectile.gameObject.activeInHierarchy
            + " enabled=" + projectile.enabled + " sprite=" + (projectile.sprite == null ? -1 : projectile.sprite.spriteId);
    }

    public static void BhProjectileDestroyObserved(uint id)
    {
        RealPlayProbe probe = instance;
        if (probe == null) return;
        int gun;
        if (!probe.BhProjectileIds.TryGetValue(id, out gun)) return;
        BhProjectileTrace trace = BhTraceFor(probe, (ushort)gun, true);
        trace.removed++;
        IDictionary states = probe.Field<IDictionary>(probe.role == "A" ? "hostProjectiles" : "remoteProjectiles");
        object removedState = states[id];
        Projectile removedProjectile = removedState == null ? null : probe.BossFixtureMemberValue(removedState, "projectile") as Projectile;
        trace.removedPosition = BhTracePosition(removedProjectile);
        if (removedProjectile != null) probe.BhGrenadeVfxSample(id, removedProjectile, "remove");
        // Send-side truth. A client-side `effects=` line alone cannot tell "the authority sent
        // nothing" from "the client lost it"; this reads the same field the 0x31 packet carries.
        if (removedState != null && probe.role == "A" && probe.BhTraceStateTerminalEffects != null)
        {
            byte sent = (byte)probe.BhTraceStateTerminalEffects.GetValue(removedState);
            object collision = probe.BhTraceStateTerminalCollision.GetValue(removedState);
            probe.BossFixtureLogBoth("BEHOLSTER-VFX-SENT id=" + id + " gun=" + gun + " effects=" + sent
                + " collision=" + (collision == null ? "none" : "exact"));
        }
        trace.last = "removed id=" + id + " " + trace.createdAt + " at=" + Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture);
        if (gun == 32) probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-REMOVED id=" + id + " pos=" + trace.removedPosition
            + " createdAt=" + trace.createdAt + " createdPos=" + trace.createdPosition);
    }

    private static string BhTracePosition(Projectile projectile)
    {
        if (projectile == null || projectile.transform == null) return "-";
        Vector3 p = projectile.transform.position;
        return p.x.ToString("0.000", CultureInfo.InvariantCulture) + "," + p.y.ToString("0.000", CultureInfo.InvariantCulture);
    }

    public static void BhHostProjectileRegistered(Projectile projectile, ushort template)
    {
        RealPlayProbe probe = instance;
        if (probe == null || probe.role != "A" || projectile == null) return;
        BhProjectileTrace trace = BhTraceFor(probe, template, true);
        if (trace == null) return;
        IDictionary ids = probe.Field<IDictionary>("hostProjectileIds");
        if (!ids.Contains(projectile)) return;
        uint id = (uint)ids[projectile];
        probe.BhProjectileIds[id] = template;
        trace.created++;
        trace.createdName = projectile.name;
        trace.createdAt = "type=" + projectile.GetType().Name + " frame=" + Time.frameCount + " seconds=" + Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture);
        trace.createdPosition = BhTracePosition(projectile);
        trace.last = "host registered id=" + id + " pos=" + trace.createdPosition;
        probe.BhGrenadeVfxSample(id, projectile, "host-created");
        if (probe.BhGrenadeCaptureIds.Add(id))
        {
            probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-HOST id=" + id + " gun=" + template
                + " pos=" + trace.createdPosition + " at=" + trace.createdAt);
            probe.StartCoroutine(probe.CaptureBhGrenadeWindow(id));
        }
    }

    private IEnumerator CaptureBhGrenadeWindow(uint id)
    {
        RealPlayProbe probe = this;
        string directory = System.IO.Path.Combine(output, "grenade");
        System.IO.Directory.CreateDirectory(directory);
        string stamp = Time.realtimeSinceStartup.ToString("000.000", CultureInfo.InvariantCulture);
        probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-CAPTURE id=" + id + " at=" + stamp + " phase=birth");
        CaptureProbeScreenshot(System.IO.Path.Combine(directory, role + "-" + stamp + "-id" + id + "-birth.png"));
        IDictionary flightStates = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
        object flightState = flightStates.Contains(id) ? flightStates[id] : null;
        Projectile flight = flightState == null ? null : BossFixtureMemberValue(flightState, "projectile") as Projectile;
        BhGrenadeVfxSample(id, flight, "flight");
        yield return new WaitForSecondsRealtime(0.2f);
        stamp = Time.realtimeSinceStartup.ToString("000.000", CultureInfo.InvariantCulture);
        probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-CAPTURE id=" + id + " at=" + stamp + " phase=flight");
        CaptureProbeScreenshot(System.IO.Path.Combine(directory, role + "-" + stamp + "-id" + id + "-flight.png"));
    }
}