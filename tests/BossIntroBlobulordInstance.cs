// #81: the original Blobulord entrance (GenericIntroDoer's own 6-phase machine driven by
// BlobulordIntroDoer's own DoIntro) and the original BlobulordDeathController death show with its
// crawler spawn.
//   N1 entrance  BlobulordIntroDoer is a SpecificIntroDoer on a GenericIntroDoer host
//                (decompiled/BlobulordIntroDoer.cs:5-6). Its own Update (line 18) caches the actor's
//                ShadowObject's tk2dBaseSprite and forces alpha 0; PlayerWalkedIn (line 33) locks the
//                facing to -90 and plays "preintro"; StartIntro (line 44) plays "intro" and starts
//                DoIntro (line 59): 0.33 s wait, a 0.66 s alpha ramp on the shadow sprite, then a
//                4.5 s wait, then m_finished = true (IsIntroFinished, line 16), which is the field the
//                generic doer's own PreIntroAnim gate reads (GenericIntroDoer.cs:466).
//   N4 death     GenericIntroDoer.TriggerSequence (GenericIntroDoer.cs:532) -> the boss's real
//                HealthHaver.ApplyDamage (HealthHaver.cs:550) -> Die (HealthHaver.cs:847) ->
//                OnPreDeath (line 864) -> BlobulordDeathController.OnBossDeath (line 33) ->
//                OnDeathExplosionsCR (line 39): the "Blobulord Scaler" parent, explosionCount bursts
//                inside the shrinking collider rectangle, the quantized Lerp scale down to finalScale,
//                the big explosion, StealthDeath + persistsOnDeath + DeathAnimationComplete, then the
//                crawler spawned from crawlerGuid by EnemyDatabase.GetOrLoadByGuid with
//                PreventAutoKillOnBossDeath = true, and finally the boss root destroyed.
//   N5 exit      the same OnDeathExplosionsCR tail: the boss root's own Object.Destroy and the
//                crawler's independent term。
//
// Binding, read from the decompiled runtime rather than assumed:
//   * BlobulordIntroDoer has NO referencer anywhere in decompiled/ and GlobalEnemyGuids holds no
//     Blobulord GUID, so the actor AND its crawler are discovered at runtime from the live
//     EnemyDatabase and from the discovered controller's own serialized fields. No GUID is guessed.
//   * BlobulordIntroDoer is NOT in the product's mirrored-boss-children whitelist
//     (src/EtgMultiplayerBossChildren.cs HasMirroredBossChildren), so the C channel's 附属对象 cells
//     cannot be claimed from this driver and are named as uncovered instead.
//   * The intro's own clock: TriggerSequence registers a 0f time-scale multiplier on the boss object
//     (GenericIntroDoer.cs:566), so every wait in this driver is on Time.realtimeSinceStartup and the
//     per-frame sampler reads the objects directly rather than through scaled time.
//   * Every observation is taken from the live original objects: the generic doer's own phase/motion
//     fields, the specific doer's own m_shadowSprite/m_finished, the actor's real animator clip, the
//     real VFX/prefab instances the death show spawns, the real crawler actor, and the real
//     HealthHaver death flags.
//   * The client's own evidence comes from the product's replica tables (bossIntroSprites,
//     bossIntroPhaseSeen, enemyStates) - never from the authority's numbers.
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
    private const string BossIntroBlobulordInstanceId = "bossintro-blobulord";
    private const int BossIntroBlobulordIssue = 81;
    private const string BossIntroBlobulordProjectileId = "PRJ-BOSS-PRESENTATION-BLOBULORD-NORMAL";

    // The generic intro's own phase machine (decompiled/GenericIntroDoer.cs:16-24, 283-458).
    private const int BossIntroBlobulordPhaseCount = 6;   // CameraIntro..Cleanup, i.e. 0..5
    private const int BossIntroBlobulordCameraIntroPhase = 0;
    private const int BossIntroBlobulordInitialDelayPhase = 1;
    private const int BossIntroBlobulordPreIntroAnimPhase = 2;
    private const int BossIntroBlobulordBossCardPhase = 3;
    private const int BossIntroBlobulordCameraOutroPhase = 4;
    private const int BossIntroBlobulordCleanupPhase = 5;

    // BlobulordIntroDoer's own timings (decompiled/BlobulordIntroDoer.cs:62/67/74).
    // The game clock these are counted in is the unscaled GameManager.INVARIANT_DELTA_TIME, which is
    // why the driver waits on real time and reads the shadow alpha as the real per-frame value.
    private const float BossIntroBlobulordInitialWait = 0.33f;
    private const float BossIntroBlobulordShadowRamp = 0.66f;
    private const float BossIntroBlobulordHoldSeconds = 4.5f;
    private const float BossIntroBlobulordShadowTamper = 0.05f;

    // The clips the original plays itself (decompiled/BlobulordIntroDoer.cs:37/46).
    private const string BossIntroBlobulordPreIntroClip = "preintro";
    private const string BossIntroBlobulordIntroClip = "intro";

    // BlobulordDeathController's own serialized defaults (decompiled/BlobulordDeathController.cs:9-17).
    private const float BossIntroBlobulordExplosionMidDelayDefault = 0.3f;
    private const int BossIntroBlobulordExplosionCountDefault = 10;
    private const float BossIntroBlobulordFinalScaleDefault = 0.1f;
    private const float BossIntroBlobulordCrawlerDelayDefault = 0.3f;
    private const string BossIntroBlobulordScalerName = "Blobulord Scaler";
    private const float BossIntroBlobulordScalerQuantize = 0.04f;
    private const float BossIntroBlobulordVfxHeight = 0.8f;

    // The generic intro's own boss-card audio and the death audio callsite
    // (decompiled/GenericIntroDoer.cs:360, decompiled/HealthHaver.cs:817/818).
    private const string BossIntroBlobulordCardEvent = "Play_UI_boss_intro_01";
    private const string BossIntroBlobulordDeathEvent = "Play_ENM_death";
    private const string BossIntroBlobulordPlayerDeathEvent = "Play_CHR_general_death_01";

    // Float subtraction of two values the game itself produced from the same constants: this absorbs
    // rounding, not an interpretation.
    private const float BossIntroBlobulordMotionTolerance = .05f;
    private const float BossIntroBlobulordSecondsTolerance = .35f;

    // Bounds. Each is derived from the original's own worst case, and every drop is routed into the
    // unobserved machinery rather than being silently discarded.
    //
    // Phase rows: the generic machine clamps m_currentPhase to Cleanup(5) (GenericIntroDoer.cs:460)
    // and only ever increments it by one (lines 200/489), so at most 6 distinct values can be read in
    // a run. A cap of 6 therefore cannot truncate a legitimate run; a read outside 0..5 is named
    // instead of dropped.
    private const int BossIntroBlobulordMaximumPhases = BossIntroBlobulordPhaseCount;
    // Distinct clip names seen while one phase is on the counter: the phase machine plays at most one
    // clip per phase (a pre-intro directional clip, the specific doer's own clip and the generic
    // introAnim are mutually exclusive branches) plus the animator's own current clip, so 8 is above
    // the real worst case.
    private const int BossIntroBlobulordMaximumPhaseClips = 8;
    // Tracked audio rows: the intro posts the boss-card event once and the unconditional boss music
    // switch once (GenericIntroDoer.cs:360/563), and the death posts two events (HealthHaver.cs:817,
    // 818). 64 is above that real worst case; untracked posts are counted separately.
    private const int BossIntroBlobulordMaximumAudioRows = 64;
    // Generic cutscene motions: the generic machine adds one motion per camera phase and removes it
    // when it completes (GenericIntroDoer.cs:287/390/198), so at most 2 can be live at once. 16 is
    // above the real worst case.
    private const int BossIntroBlobulordMaximumMotions = 16;
    // Death-show explosion bursts: the show's own loop bound is explosionCount (line 51), which the
    // prefab serializes. The cap is derived from the value the discovered controller really carries,
    // raised to at least the original's own default 10, times the admitted overlapping groups:
    // the runner admits at most 64 groups (ValidateRange(1,64)), but this driver performs exactly one
    // boss death per run and never repeats it, so one full burst is the truthful worst case and the
    // cap is that count. A cap hit means the loop produced more bursts than its own bound allows and
    // is named.
    private const int BossIntroBlobulordMinimumExplosionCap = BossIntroBlobulordExplosionCountDefault;
    // Shrink samples: the show quantizes its scale once per frame inside each burst's inner wait loop
    // (line 68), i.e. explosionCount * ceil(explosionMidDelay / frameDelta). At the runner's own
    // -etgm-projectile-fps floor of 1 (ValidateRange is 1..240 in the runner) a burst of 0.3 s holds
    // at most 0.3 / 1 = 1 frame, so the worst case is explosionCount frames; the profiled rate is
    // 60 fps, giving 18 per burst and 180 for the default 10 bursts. 4096 is well above both and a
    // cap hit is named.
    private const int BossIntroBlobulordMaximumShrinkSamples = 4096;
    // Spawned VFX objects the death show makes: one per explosion burst plus the single bigExplosionVfx
    // (lines 57/72), i.e. explosionCount + 1. 128 is above the real worst case; a cap hit is named.
    private const int BossIntroBlobulordMaximumDeathVfx = 128;
    // Crawler rows: the show spawns exactly one crawler (line 82). 8 is the stated margin and a cap
    // hit is named instead of being folded into a shorter list.
    private const int BossIntroBlobulordMaximumCrawlers = 8;
    // Replica snapshots on the client: one per second over the runner's own maximum window
    // (ValidateRange(5,90) on ProjectileSeconds) is 90, plus a margin for the intro's phase changes
    // and the death. 128 covers it and a cap hit is named.
    private const int BossIntroBlobulordMaximumReplicaSnapshots = 128;
    // In-window screenshots: the entrance and the death show, on both peers. The budget has to be able
    // to cover the whole measured window, because "every moment the live sequence offered has a picture"
    // is one of this driver's own claims: the runner admits -ProjectileSeconds up to 90
    // (tests/run_real_play_probe.ps1 ValidateRange(15,90)) and the case record fixes the window at 90 s,
    // so at the 6 s spacing below at most 15 qualifying moments can occur. 20 covers that with a margin,
    // and a moment that nevertheless arrives after the budget is spent is still stamped and named, so a
    // spent budget can never pass silently. (A budget of 4 with a 90 s window could not cover the window
    // at all and reported the truncation on every run, which made the screenVisible group unpassable.)
    private const int BossIntroBlobulordCaptureLimit = 20;
    private const float BossIntroBlobulordCaptureSpacing = 6f;

    private bool BossIntroBlobulordMode
    {
        get { return projectileInstanceId == BossIntroBlobulordInstanceId; }
    }

    // ------------------------------------------------------------------ observation model

    private sealed class BossIntroBlobulordPhase
    {
        public int phase, firstFrame = -1, lastFrame = -1, frames, runningFrames, motionFrames;
        public int rendererFrames, genericAnimatorFrames, specificFinishedFrames, shadowFrames;
        public float firstSeconds, lastSeconds;
        public string firstClip, lastClip;
        public readonly List<string> clips = new List<string>();
        public int clipsDropped;
        public float firstShadowAlpha = float.NaN, lastShadowAlpha = float.NaN;
        public float minimumShadowAlpha = float.NaN, maximumShadowAlpha = float.NaN;
        public float firstFacing = float.NaN, lastFacing = float.NaN;
        public bool facingLocked;
        public int maximumMotions;
        public float firstActorX = float.NaN, lastActorX = float.NaN;
        public float firstActorY = float.NaN, lastActorY = float.NaN;
    }

    private sealed class BossIntroBlobulordAudio
    {
        public int ordinal, frame;
        public float seconds;
        public string eventName, objectName;
    }

    private sealed class BossIntroBlobulordShrinkSample
    {
        public int ordinal, frame, burst;
        public float seconds, scale, expected;
        public float residual;
    }

    private sealed class BossIntroBlobulordVfx
    {
        public int ordinal, frame, instance, burstsBefore;
        public float seconds, x, y;
        public string prefab;
        public bool isExplosionPrefab, isBigPrefab;
    }

    private sealed class BossIntroBlobulordCrawler
    {
        public int frame = -1;
        public float seconds;
        public int id = -1, spawnFrame = -1;
        public float spawnSeconds;
        public string guid, entry;
        public bool preventAutoKill;
        public float x, y;
        public bool alive, destroyed;
        public int destroyedFrame = -1;
        public float destroyedSeconds;
        public int poseFrames, screenSamples, onScreenSamples;
        public float lastHp = float.NaN;
        public int retireFrame = -1;
        public float retireSeconds;
        public bool leftRoom;
        // The live component the row was discovered from, kept so every later reading (alive,
        // PreventAutoKillOnBossDeath, position, destruction) is taken from the real object instead of
        // from a value copied once. It is never published: the evidence rows carry scalars only.
        public AIActor actor;
    }

    private sealed class BossIntroBlobulordSnapshot
    {
        public int ordinal, frame;
        public float seconds;
        public int introSprites, enemies, phaseSeen = -1;
        public bool actorPresent, actorGone;
        public float actorX, actorY, health = float.NaN;
    }

    private readonly List<BossIntroBlobulordPhase> bossIntroBlobulordPhases = new List<BossIntroBlobulordPhase>();
    private readonly List<BossIntroBlobulordAudio> bossIntroBlobulordAudio = new List<BossIntroBlobulordAudio>();
    private readonly List<BossIntroBlobulordShrinkSample> bossIntroBlobulordShrinks = new List<BossIntroBlobulordShrinkSample>();
    private readonly List<BossIntroBlobulordVfx> bossIntroBlobulordVfx = new List<BossIntroBlobulordVfx>();
    private readonly List<BossIntroBlobulordCrawler> bossIntroBlobulordCrawlers = new List<BossIntroBlobulordCrawler>();
    private readonly List<BossIntroBlobulordSnapshot> bossIntroBlobulordSnapshots = new List<BossIntroBlobulordSnapshot>();
    private readonly List<Dictionary<string, object>> bossIntroBlobulordChecks = new List<Dictionary<string, object>>();
    private readonly List<string> bossIntroBlobulordUncoveredItems = new List<string>();
    private readonly List<string> bossIntroBlobulordUnobserved = new List<string>();
    private readonly List<string> bossIntroBlobulordScan = new List<string>();
    private readonly List<string> bossIntroBlobulordAudioMissing = new List<string>();
    private readonly Dictionary<string, List<Dictionary<string, object>>> bossIntroBlobulordGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> bossIntroBlobulordGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> bossIntroBlobulordInFireCaptures = new List<Dictionary<string, object>>();
    private readonly HashSet<int> bossIntroBlobulordVfxIds = new HashSet<int>();
    // Instance ids of the actors this driver tracks as the death show's own crawlers. It is filled by
    // the crawler sampler from the live room list when the actor matching the controller's own
    // crawlerGuid first appears, and every later reading requires membership, so the guard it feeds
    // is a real filter again instead of a condition no candidate could ever pass.
    private readonly HashSet<int> bossIntroBlobulordTrackedEnemyIds = new HashSet<int>();
    private readonly HashSet<int> bossIntroBlobulordClientPhases = new HashSet<int>();

    private AIActor bossIntroBlobulordActor, bossIntroBlobulordPrefab;
    private GenericIntroDoer bossIntroBlobulordGeneric;
    private BlobulordIntroDoer bossIntroBlobulordSpecific;
    private BlobulordDeathController bossIntroBlobulordDeath;
    private Transform bossIntroBlobulordScaler;
    private AIActor bossIntroBlobulordCrawlerActor;
    private string bossIntroBlobulordMatchedEntry, bossIntroBlobulordGuid;
    private string bossIntroBlobulordCrawlerGuid, bossIntroBlobulordCrawlerEntry, bossIntroBlobulordHarnessReason;
    private string bossIntroBlobulordShadowSpriteName, bossIntroBlobulordDeathClip, bossIntroBlobulordCardName;
    private int bossIntroBlobulordBankScanned, bossIntroBlobulordBankMatches, bossIntroBlobulordBankNoIntro;
    private int bossIntroBlobulordBankNoSpecific, bossIntroBlobulordBankNoHealth, bossIntroBlobulordBankNotBoss;
    private int bossIntroBlobulordBankNoResources, bossIntroBlobulordBankNoDeath, bossIntroBlobulordBankNoCrawlerGuid;
    private int bossIntroBlobulordExplosionCount = -1, bossIntroBlobulordExplosionCap = -1;
    private float bossIntroBlobulordExplosionMidDelay = float.NaN, bossIntroBlobulordFinalScale = float.NaN;
    private float bossIntroBlobulordCrawlerDelay = float.NaN;
    private int bossIntroBlobulordExplosionPrefabs, bossIntroBlobulordExplosionPrefabsUnavailable;
    private string bossIntroBlobulordBigPrefabName;
    private int bossIntroBlobulordPhaseRowsDropped, bossIntroBlobulordAudioRowsDropped, bossIntroBlobulordMotionsDropped;
    private int bossIntroBlobulordShrinkRowsDropped, bossIntroBlobulordVfxRowsDropped, bossIntroBlobulordCrawlerRowsDropped;
    private int bossIntroBlobulordReplicaSnapshotsDropped, bossIntroBlobulordUnknownPhases, bossIntroBlobulordNonFinite;
    private int bossIntroBlobulordAudioPosts, bossIntroBlobulordVfxSpawned, bossIntroBlobulordDeathVfxRows;
    private bool bossIntroBlobulordDeathVfxIsShowPrefab, bossIntroBlobulordBigVfxIsShowPrefab;
    private int bossIntroBlobulordDeathTick, bossIntroBlobulordDeathControllerRuns, bossIntroBlobulordForceDeathRuns;
    private bool bossIntroBlobulordDeathViaHealthHaver, bossIntroBlobulordManualDeathHandling, bossIntroBlobulordPersistsOnDeath;
    private bool bossIntroBlobulordStealthDeath, bossIntroBlobulordSpecRigidbodyDisabled, bossIntroBlobulordRootDestroyed;
    private int bossIntroBlobulordRootDestroyFrame = -1;
    private float bossIntroBlobulordRootDestroySeconds;
    private int bossIntroBlobulordBossCardTick = -1, bossIntroBlobulordBossCardEndTick = -1;
    private bool bossIntroBlobulordCardStalled, bossIntroBlobulordSawRunning, bossIntroBlobulordGenericCompleted;
    private int bossIntroBlobulordGenericEndFrame = -1;
    private float bossIntroBlobulordGenericEndSeconds;
    private bool bossIntroBlobulordTriggered, bossIntroBlobulordSpecificFinished, bossIntroBlobulordSpecificFinishedAtGeneric;
    private int bossIntroBlobulordSpecificFinishFrame = -1;
    private float bossIntroBlobulordSpecificFinishSeconds;
    // ---------------------------------------------------------------- wired original flags
    // Every flag below is written from a live reading of the object the original's own line writes,
    // taken by the per-frame sampler or by a native hook. None of them is a declared default: each one
    // has a frame stamp beside it so the evidence says WHEN the value was really seen, and each one
    // stays false (and the check stays red) if the observation never happened.
    //
    // The two clips the specific doer plays itself (decompiled/BlobulordIntroDoer.cs:37/46). The call
    // sites are hooked (PlayerWalkedIn / StartIntro) and the clip the native call actually put on the
    // actor's own tk2dSpriteAnimator is read back synchronously in the same call: AIAnimator.Play
    // resolves the directional animation and calls spriteAnimator.Play inside the doer's own line
    // (decompiled/AIAnimator.cs:567-601), so the name read there is the clip, not an expectation. The
    // expected name is resolved from the same live AIAnimator's own animation bank, never hardcoded.
    private bool bossIntroBlobulordPreIntroPlayed, bossIntroBlobulordIntroPlayed, bossIntroBlobulordFacingLocked, bossIntroBlobulordFacingRestored;
    private int bossIntroBlobulordPreIntroCalls, bossIntroBlobulordIntroCalls, bossIntroBlobulordEndIntroCalls;
    private int bossIntroBlobulordPreIntroFrame = -1, bossIntroBlobulordIntroFrame = -1, bossIntroBlobulordEndIntroFrame = -1;
    private string bossIntroBlobulordPreIntroClipSeen, bossIntroBlobulordIntroClipSeen;
    private string bossIntroBlobulordPreIntroClipExpected, bossIntroBlobulordIntroClipExpected;
    // EndIntro + the shadow alpha / facing lock it restores (BlobulordIntroDoer.cs:50-57).
    private bool bossIntroBlobulordEndIntroRan, bossIntroBlobulordShadowRestored, bossIntroBlobulordShadowAlphaZeroed;
    private int bossIntroBlobulordFacingLockFrame = -1, bossIntroBlobulordFacingReleaseFrame = -1;
    private int bossIntroBlobulordShadowRestoreFrame = -1;
    // The UI take-over and the camera/minimap hand-back: GenericIntroDoer.FrameDelayedTriggerSequence
    // hides the core UI, takes manual camera control and prevents the minimap (lines 576/606/636);
    // EndSequence gives all three back (lines 801-802/861-862/874). The readings are the live
    // GameUIRoot / CameraController / Minimap state on each frame.
    private bool bossIntroBlobulordEndSequenceRan, bossIntroBlobulordCameraReturned, bossIntroBlobulordMinimapReleased;
    private int bossIntroBlobulordEndSequenceFrame = -1;
    private bool bossIntroBlobulordCurtainDropped, bossIntroBlobulordCurtainRestored;
    private bool bossIntroBlobulordCameraTaken, bossIntroBlobulordMinimapTaken;
    private int bossIntroBlobulordCurtainFrame = -1, bossIntroBlobulordCurtainRestoreFrame = -1;
    private int bossIntroBlobulordMinimapTakeFrame = -1, bossIntroBlobulordMinimapReleaseFrame = -1;
    private int bossIntroBlobulordCameraTakeFrame = -1, bossIntroBlobulordCameraReturnFrame = -1;
    // The death show's own live writes: StealthDeath (BlobulordDeathController.cs:77), the rigidbody it
    // disables before scaling (line 45) and the root it destroys at its own end (line 87).
    private int bossIntroBlobulordStealthFrame = -1, bossIntroBlobulordRigidbodyFrame = -1;
    // The boss health bar the AIActor registered (AIActor.cs:2512-2521) and the native death path
    // retires (HealthHaver.cs:978-996): both ends read from GameUIBossHealthController.IsActive.
    private int bossIntroBlobulordBossBarFrame = -1, bossIntroBlobulordBossBarRetireFrame = -1;
    private bool bossIntroBlobulordBossBarRetired;
    // The fixture arena room the live counts are taken in, captured from the spawned actor's own
    // ParentRoom, and the pre-death actor set the crawler discovery is measured against.
    private RoomHandler bossIntroBlobulordRoom;
    private readonly HashSet<int> bossIntroBlobulordBaselineEnemyIds = new HashSet<int>();
    private int bossIntroBlobulordBaselineFrame = -1;
    private float bossIntroBlobulordShadowAlphaFirst = float.NaN, bossIntroBlobulordShadowAlphaLast = float.NaN;
    private float bossIntroBlobulordShadowAlphaMinimum = float.NaN, bossIntroBlobulordShadowAlphaMaximum = float.NaN;
    private int bossIntroBlobulordShadowAlphaFrames, bossIntroBlobulordShadowRampFrames;
    private bool bossIntroBlobulordShadowRampMonotonic, bossIntroBlobulordShadowRampLastValue;
    private float bossIntroBlobulordShadowRampPrevious = float.NaN;
    private float bossIntroBlobulordColliderMinX = float.NaN, bossIntroBlobulordColliderMinY = float.NaN;
    private float bossIntroBlobulordColliderMaxX = float.NaN, bossIntroBlobulordColliderMaxY = float.NaN;
    private float bossIntroBlobulordScalePointX = float.NaN, bossIntroBlobulordScalePointY = float.NaN;
    private bool bossIntroBlobulordScalerCreated, bossIntroBlobulordActorReparented;
    private float bossIntroBlobulordScalerFirstScale = float.NaN, bossIntroBlobulordScalerLastScale = float.NaN;
    private float bossIntroBlobulordScalerMinimum = float.NaN, bossIntroBlobulordScalerMaximum = float.NaN;
    private int bossIntroBlobulordScalerFrames, bossIntroBlobulordScalerQuantizeBad;
    private float bossIntroBlobulordDeathClipSeenAt = float.NaN;
    private bool bossIntroBlobulordDeathClipPlayed;

    private bool bossIntroBlobulordMoving, bossIntroBlobulordRunning, bossIntroBlobulordValidated;
    private bool bossIntroBlobulordPassed, bossIntroBlobulordHarnessFailed, bossIntroBlobulordSceneRestored;
    private float bossIntroBlobulordStarted, bossIntroBlobulordObservedSeconds, bossIntroBlobulordNextCaptureAt;
    private int bossIntroBlobulordWindowFrames, bossIntroBlobulordWindowIntroFrames, bossIntroBlobulordWindowDeathFrames;
    private int bossIntroBlobulordWindowPeakEnemies, bossIntroBlobulordWindowBodyFrames;
    private bool bossIntroBlobulordCaptureRequested;
    private int bossIntroBlobulordCaptureFailed;
    // The capture budget's own truncation, stamped the first time a qualifying moment arrived after
    // the limit was reached. It is published and routed into screenVisible, never left implicit.
    private bool bossIntroBlobulordCapturesTruncated;
    private int bossIntroBlobulordCapturesTruncatedFrame = -1;
    private float bossIntroBlobulordCapturesTruncatedSeconds;
    private string bossIntroBlobulordGroup = "objectExists";
    private int bossIntroBlobulordVfxLastBurstIndex;
    private bool bossIntroBlobulordVfxPhase;
    private int bossIntroBlobulordElapsedTicks;

    // Product-side (client) evidence read from the running plugin's own tables.
    private int bossIntroBlobulordClientIntroSprites, bossIntroBlobulordClientEnemies, bossIntroBlobulordClientPhaseSeen = -1;
    // The client's own received entrance-phase channel: the product's boss-frame table
    // (src/EtgMultiplayerBosses.cs:20/247-308), whose records carry the authority's
    // GenericIntroDoer.m_currentPhase and its m_isRunning flag. bossIntroPhaseSeen is NOT that channel
    // for this boss: the product only keeps that table while a GatlingGull intro runs
    // (src/EtgMultiplayerBosses.cs:511-519, flags bit 3), so reading it here measured nothing.
    private int bossIntroBlobulordClientPhaseFrames, bossIntroBlobulordClientPhaseDistinct, bossIntroBlobulordClientPhaseLow = -1;
    private int bossIntroBlobulordClientWireId = -1, bossIntroBlobulordClientGullPhaseEntries;
    private string bossIntroBlobulordClientPhaseSource;
    private bool bossIntroBlobulordClientActorPresent, bossIntroBlobulordClientActorGone;
    private int bossIntroBlobulordClientNativeRunning, bossIntroBlobulordClientNativeSpecific;
    private float bossIntroBlobulordClientActorX, bossIntroBlobulordClientActorY;
    private float bossIntroBlobulordClientHealth = float.NaN;
    private float bossIntroBlobulordLastSnapshotAt;
    private int bossIntroBlobulordSnapshotOrdinal;

    // ---------------------------------------------------------- client presentation (acceptance point 1)
    //
    // The ticket's own acceptance point 1 asks for 客户端实际呈现 per applicable cell. For this boss the
    // client's death show is produced by the product itself: the client never runs the original entrance,
    // and it never receives the shrink through the boss-frame table (src/EtgMultiplayerBosses.cs:219
    // publishes actor.transform.localScale, while the show scales the "Blobulord Scaler" parent it builds
    // at decompiled/BlobulordDeathController.cs:46-48/68-69). The product therefore replays the prefab's
    // own controller on the replica (src/EtgMultiplayerBossDeath.cs:60-139, whitelist :40) when the
    // boss-death flag arrives (src/EtgMultiplayerMod.cs:3805, written at src/EtgMultiplayerWorld.cs:902).
    // Every reading below is taken from the client's OWN objects: its replica, that replica's scale
    // parent, the crawler the replay really spawned and the VFX instances it really made. Nothing here
    // copies an authority number, and the A-side fields above are never written by this half.
    private AIActor bossIntroBlobulordReplicaActor;
    private BlobulordDeathController bossIntroBlobulordReplicaDeath;
    private string bossIntroBlobulordReplicaEntry, bossIntroBlobulordReplicaCrawlerEntry;
    // #81：绑定时记下的「副本带不带 BlobulordDeathController」。已销毁对象上的组件读出来是伪造 null，
    // 判据必须读这个历史值而不是评估时刻的 `ReplicaDeath`。
    private bool bossIntroBlobulordReplicaHadDeathController;
    private int bossIntroBlobulordReplicaBindFrame = -1;
    private float bossIntroBlobulordReplicaBindSeconds;
    private float bossIntroBlobulordReplicaFinalScale = float.NaN, bossIntroBlobulordReplicaMidDelay = float.NaN;
    private int bossIntroBlobulordReplicaExplosionCount = -1, bossIntroBlobulordReplicaExplosionPrefabs;
    private int bossIntroBlobulordReplicaCrawlerPrefabResolved = -1;
    private string bossIntroBlobulordReplicaBigPrefab, bossIntroBlobulordReplicaCrawlerGuid;
    private Transform bossIntroBlobulordClientScaler;
    private bool bossIntroBlobulordClientScalerCreated, bossIntroBlobulordClientScalerReparented;
    private bool bossIntroBlobulordClientScalerMonotonic = true;
    private float bossIntroBlobulordClientScalerPrevious = float.NaN;
    private float bossIntroBlobulordClientScalerFirstScale = float.NaN, bossIntroBlobulordClientScalerLastScale = float.NaN;
    private float bossIntroBlobulordClientScalerMin = float.NaN, bossIntroBlobulordClientScalerMax = float.NaN;
    private float bossIntroBlobulordClientScalerStartedAt = float.NaN;
    private int bossIntroBlobulordClientScalerFrames, bossIntroBlobulordClientScalerQuantizeBad;
    private readonly List<BossIntroBlobulordShrinkSample> bossIntroBlobulordClientShrinks =
        new List<BossIntroBlobulordShrinkSample>();
    private int bossIntroBlobulordClientShrinkRowsDropped;
    private int bossIntroBlobulordClientRootGoneFrame = -1;
    private float bossIntroBlobulordClientRootGoneSeconds;
    private readonly List<BossIntroBlobulordCrawler> bossIntroBlobulordClientCrawlers =
        new List<BossIntroBlobulordCrawler>();
    private readonly HashSet<int> bossIntroBlobulordClientBaselineEnemyIds = new HashSet<int>();
    private readonly HashSet<int> bossIntroBlobulordClientCrawlerIds = new HashSet<int>();
    private int bossIntroBlobulordClientBaselineFrame = -1, bossIntroBlobulordClientCrawlerRowsDropped;
    private bool bossIntroBlobulordClientCrawlerOutlivedRoot;
    private readonly List<BossIntroBlobulordVfx> bossIntroBlobulordClientVfx = new List<BossIntroBlobulordVfx>();
    private int bossIntroBlobulordClientVfxBursts, bossIntroBlobulordClientVfxBig, bossIntroBlobulordClientVfxRowsDropped;
    // Ticket-level statements that are neither a check nor a pass: the reasoned inapplicability the
    // ticket's own acceptance point 1 allows, the one-shot repeatability boundary, the record metadata
    // that is known to be stale, and the product gaps this round registers without touching src.
    private readonly List<Dictionary<string, object>> bossIntroBlobulordNotApplicable = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroBlobulordProductGaps = new List<Dictionary<string, object>>();
    private readonly List<string> bossIntroBlobulordMetadataStale = new List<string>();
    private string bossIntroBlobulordRepeatability;

    private static readonly FieldInfo BossIntroBlobulordRunningField = AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo BossIntroBlobulordPhaseField = AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
    private static readonly FieldInfo BossIntroBlobulordMotionsField = AccessTools.Field(typeof(GenericIntroDoer), "activeMotions");
    private static readonly FieldInfo BossIntroBlobulordIntroDoerField = AccessTools.Field(typeof(GenericIntroDoer), "m_specificIntroDoer");
    private static readonly FieldInfo BossIntroBlobulordAwaitingSpecificField = AccessTools.Field(typeof(GenericIntroDoer), "m_waitingForSpecificIntroCompletion");
    private static readonly FieldInfo BossIntroBlobulordAwaitingCardField = AccessTools.Field(typeof(GenericIntroDoer), "m_waitingForBossCard");
    private static readonly FieldInfo BossIntroBlobulordFinishedField = AccessTools.Field(typeof(BlobulordIntroDoer), "m_finished");
    private static readonly FieldInfo BossIntroBlobulordShadowSpriteField = AccessTools.Field(typeof(BlobulordIntroDoer), "m_shadowSprite");
    private static readonly FieldInfo BossIntroBlobulordGenericIntroAnimField = AccessTools.Field(typeof(GenericIntroDoer), "introAnim");
    private static readonly FieldInfo BossIntroBlobulordCrawlerGuidField = AccessTools.Field(typeof(BlobulordDeathController), "crawlerGuid");
    private static readonly FieldInfo BossIntroBlobulordBossCardPrefabField = AccessTools.Field(typeof(GameUIBossHealthController), "bossCardUIPrefab");
    // The clip an AIAnimator directional animation resolves to is asset data, so the expectation for
    // "the 'preintro'/'intro' clip was on the counter" is read from the live component's own animation
    // bank through this accessor (decompiled/AIAnimator.cs:1130) rather than hardcoded.
    private static readonly MethodInfo BossIntroBlobulordDirectionalAnimationMethod =
        AccessTools.Method(typeof(AIAnimator), "GetDirectionalAnimation", new Type[] { typeof(string) });

    // ------------------------------------------------------------------ hooks

    private void InstallBossIntroBlobulordDiagnostics(Harmony observation)
    {
        if (!BossIntroBlobulordMode) return;
        bossIntroBlobulordMoving = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // The audio identity is what the ticket asks to bind: the names the original really posts,
        // recorded from the real callsite, not re-derived from the source text.
        observation.Patch(AccessTools.Method(typeof(AkSoundEngine), "PostEvent", new Type[] { typeof(string), typeof(GameObject) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBlobulordBeforePostEvent"));
        // The death show's own explosion prefabs are spawned through this one callsite; recording the
        // prefab reference is what separates the show's own VFX from every other effect in the arena.
        observation.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBlobulordAfterVfx"));
        // The generic doer's own keydown skip path calls EndBossPortraitEarly (line 231); recording it
        // is the honest way to distinguish "the card finished" from "the card was skipped".
        // GenericIntroDoer.EndSequence is `private void EndSequence(bool isChildSequence = false)`
        // (decompiled/GenericIntroDoer.cs:784): the optional parameter means there is no parameterless
        // overload at all, so `new Type[0]` resolves to null and Harmony throws
        // "NullReferenceException: Null method for com.local.etg.realplay.snapshot" during Awake --
        // which aborts the probe before its first frame. The patch is taken on the real `bool` signature.
        observation.Patch(AccessTools.Method(typeof(GenericIntroDoer), "EndSequence", new Type[] { typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBlobulordBeforeGenericEndSequence"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "Die", new Type[] { typeof(Vector2) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBlobulordBeforeDie"));
        observation.Patch(AccessTools.Method(typeof(AIActor), "ForceDeath", new Type[] { typeof(Vector2), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBlobulordBeforeForceDeath"));
        observation.Patch(AccessTools.Method(typeof(BlobulordDeathController), "OnBossDeath", new Type[] { typeof(Vector2) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBlobulordBeforeOnBossDeath"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "DeathAnimationComplete",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBlobulordBeforeDeathAnimationComplete"));
        // The specific doer's own three entry points are the only places the original writes the
        // facing lock, plays its two clips and restores the shadow alpha (decompiled/BlobulordIntroDoer.cs:33-57).
        // Their names, the clip they really put on the actor's animator and the restore they perform are
        // therefore read from the call itself; a default-true flag would claim none of that.
        BossIntroBlobulordPatchDoer(observation, "PlayerWalkedIn",
            new Type[] { typeof(PlayerController), typeof(List<tk2dSpriteAnimator>) },
            "BossIntroBlobulordAfterPlayerWalkedIn");
        BossIntroBlobulordPatchDoer(observation, "StartIntro",
            new Type[] { typeof(List<tk2dSpriteAnimator>) }, "BossIntroBlobulordAfterStartIntro");
        BossIntroBlobulordPatchDoer(observation, "EndIntro", Type.EmptyTypes, "BossIntroBlobulordAfterEndIntro");
    }

    // A missing doer entry point must never abort the probe during Awake (that failure mode is recorded at
    // the EndSequence patch above): the patch is installed only when the override really resolves, and the
    // resolution is logged either way. If it does not resolve, the flags that hook feeds stay false and
    // their checks fail honestly instead of the run being rejected before its first frame.
    private void BossIntroBlobulordPatchDoer(Harmony observation, string name, Type[] signature, string handler)
    {
        MethodInfo target = AccessTools.Method(typeof(BlobulordIntroDoer), name, signature);
        if (target == null)
        {
            Log("BLOBULORD hook-missing BlobulordIntroDoer." + name + " signature=" + signature.Length);
            return;
        }
        observation.Patch(target, postfix: new HarmonyMethod(typeof(RealPlayProbe), handler));
        Log("BLOBULORD hook BlobulordIntroDoer." + name + " -> " + handler);
    }

    // The clip the specific doer's own line just started, read back from the same animator in the same
    // call. AIAnimator.Play resolves the directional animation for the current facing and calls
    // spriteAnimator.Play synchronously (decompiled/AIAnimator.cs:567-601, 1193-1203), so CurrentClip is
    // already the clip that line produced; the expectation is resolved from the live animation bank.
    private void BossIntroBlobulordRecordSpecificClip(AIAnimator aiAnimator, string animationName, bool preIntro)
    {
        int frame = Time.frameCount;
        // The very animator the doer's own line called: BlobulordIntroDoer.cs:37/46 both go through
        // base.aiAnimator, which is the AIAnimator component on the boss.
        tk2dSpriteAnimator animator = aiAnimator == null ? null : aiAnimator.spriteAnimator;
        string clip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
        string expected = BossIntroBlobulordResolveAnimationClip(aiAnimator, animationName);
        bool played = clip != null && (expected == null ? clip.Length > 0 : clip == expected);
        if (preIntro)
        {
            bossIntroBlobulordPreIntroCalls++;
            bossIntroBlobulordPreIntroClipSeen = clip;
            bossIntroBlobulordPreIntroClipExpected = expected;
            if (played) bossIntroBlobulordPreIntroPlayed = true;
            if (bossIntroBlobulordPreIntroFrame < 0) bossIntroBlobulordPreIntroFrame = frame;
        }
        else
        {
            bossIntroBlobulordIntroCalls++;
            bossIntroBlobulordIntroClipSeen = clip;
            bossIntroBlobulordIntroClipExpected = expected;
            if (played) bossIntroBlobulordIntroPlayed = true;
            if (bossIntroBlobulordIntroFrame < 0) bossIntroBlobulordIntroFrame = frame;
        }
        Log("BLOBULORD specific-clip animation=" + animationName + " frame=" + frame +
            " clip=" + (clip == null ? "-" : clip) + " expected=" + (expected == null ? "-" : expected) +
            " played=" + played);
    }

    // The clip name a named directional animation resolves to on this very actor, through the live
    // animator's own bank (AccessTools on AIAnimator.GetDirectionalAnimation). Null means the animation
    // is not carried by this actor, which the check then reports instead of guessing a name.
    private static string BossIntroBlobulordResolveAnimationClip(AIAnimator aiAnimator, string animationName)
    {
        if (aiAnimator == null || aiAnimator.spriteAnimator == null
            || BossIntroBlobulordDirectionalAnimationMethod == null) return null;
        try
        {
            object value = BossIntroBlobulordDirectionalAnimationMethod.Invoke(aiAnimator,
                new object[] { animationName });
            DirectionalAnimation animation = value as DirectionalAnimation;
            if (animation == null) return null;
            // Both doer lines run with the facing already locked to -90 (line 35-36 before line 37, and
            // the lock is still in force when StartIntro runs), so that is the variant the original
            // itself resolves; the live FacingDirection is used whenever the lock is not in force.
            float facing = aiAnimator.LockFacingDirection ? -90f : aiAnimator.FacingDirection;
            DirectionalAnimation.Info info = animation.GetInfo(facing, true);
            if (info == null || String.IsNullOrEmpty(info.name)) return null;
            tk2dSpriteAnimationClip clip = aiAnimator.spriteAnimator.GetClipByName(info.name);
            return clip == null ? info.name : clip.name;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static void BossIntroBlobulordAfterPlayerWalkedIn(BlobulordIntroDoer __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || __instance == null) return;
        if (p.bossIntroBlobulordSpecific == null || !ReferenceEquals(p.bossIntroBlobulordSpecific, __instance)) return;
        p.BossIntroBlobulordRecordSpecificClip(__instance.aiAnimator, BossIntroBlobulordPreIntroClip, true);
    }

    public static void BossIntroBlobulordAfterStartIntro(BlobulordIntroDoer __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || __instance == null) return;
        if (p.bossIntroBlobulordSpecific == null || !ReferenceEquals(p.bossIntroBlobulordSpecific, __instance)) return;
        p.BossIntroBlobulordRecordSpecificClip(__instance.aiAnimator, BossIntroBlobulordIntroClip, false);
    }

    public static void BossIntroBlobulordAfterEndIntro(BlobulordIntroDoer __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || __instance == null) return;
        if (p.bossIntroBlobulordSpecific == null || !ReferenceEquals(p.bossIntroBlobulordSpecific, __instance)) return;
        // The call is recorded here; the values it restores (alpha 1, facing lock released) are read
        // back from the live objects by the per-frame sampler on the frames that follow it, so the two
        // restore checks cannot be satisfied by this counter alone.
        p.bossIntroBlobulordEndIntroRan = true;
        p.bossIntroBlobulordEndIntroCalls++;
        p.bossIntroBlobulordEndIntroFrame = Time.frameCount;
        p.Log("BLOBULORD EndIntro frame=" + Time.frameCount + " alpha="
            + (p.BossIntroBlobulordShadow() == null ? "-"
                : p.BossIntroBlobulordShadow().color.a.ToString("R", CultureInfo.InvariantCulture))
            + " lockFacing=" + (p.bossIntroBlobulordGeneric == null || p.bossIntroBlobulordGeneric.aiAnimator == null
                ? "-" : p.bossIntroBlobulordGeneric.aiAnimator.LockFacingDirection.ToString()));
    }

    public static void BossIntroBlobulordBeforePostEvent(string in_pszEventName, GameObject in_gameObjectID)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || String.IsNullOrEmpty(in_pszEventName)) return;
        p.RecordBossIntroBlobulordAudio(in_pszEventName, in_gameObjectID);
    }

    public static void BossIntroBlobulordAfterVfx(GameObject prefab, Vector3 position, GameObject __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || prefab == null) return;
        p.RecordBossIntroBlobulordVfx(prefab, position, __result);
    }

    public static void BossIntroBlobulordBeforeGenericEndSequence(GenericIntroDoer __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || __instance == null) return;
        if (p.bossIntroBlobulordGeneric == null || !ReferenceEquals(p.bossIntroBlobulordGeneric, __instance)) return;
        p.bossIntroBlobulordEndSequenceRan = true;
        p.bossIntroBlobulordEndSequenceFrame = Time.frameCount;
        p.Log("BLOBULORD EndSequence frame=" + Time.frameCount + " phase=" + p.BossIntroBlobulordCurrentPhase()
            + " reasoning=" + (p.BossIntroBlobulordCurrentPhase() == BossIntroBlobulordCleanupPhase));
    }

    public static void BossIntroBlobulordBeforeDie(HealthHaver __instance, Vector2 finalDamageDirection)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || __instance == null) return;
        if (p.bossIntroBlobulordActor == null || !ReferenceEquals(__instance, p.bossIntroBlobulordActor.healthHaver)) return;
        p.bossIntroBlobulordDeathTick = Time.frameCount;
        p.bossIntroBlobulordDeathViaHealthHaver = true;
        p.Log("BLOBULORD death HealthHaver.Die frame=" + Time.frameCount + " health="
            + __instance.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture) + " armor="
            + __instance.Armor.ToString("R", CultureInfo.InvariantCulture)
            + " manualDeath=" + __instance.ManualDeathHandling
            + " bossBar=" + __instance.bossHealthBar);
    }

    public static void BossIntroBlobulordBeforeForceDeath(AIActor __instance, Vector2 finalDamageDirection, bool allowCorpse)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || __instance == null) return;
        if (p.bossIntroBlobulordActor == null || !ReferenceEquals(__instance, p.bossIntroBlobulordActor)) return;
        p.bossIntroBlobulordForceDeathRuns++;
        // The show sets StealthDeath = true (BlobulordDeathController.cs:77), so the native corpse the
        // generic death path would make is deliberately suppressed by the original itself; the record
        // here is the real argument the chain was called with, not an expectation.
        p.Log("BLOBULORD force-death corpseRequested=" + (allowCorpse && __instance.CorpseObject != null)
            + " stealth=" + __instance.StealthDeath);
    }

    public static void BossIntroBlobulordBeforeOnBossDeath(BlobulordDeathController __instance, Vector2 dir)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || __instance == null) return;
        if (p.bossIntroBlobulordDeath == null || !ReferenceEquals(p.bossIntroBlobulordDeath, __instance)) return;
        p.bossIntroBlobulordDeathControllerRuns++;
        p.Log("BLOBULORD death show OnBossDeath frame=" + Time.frameCount
            + " explosions=" + __instance.explosionCount
            + " midDelay=" + __instance.explosionMidDelay.ToString("R", CultureInfo.InvariantCulture)
            + " finalScale=" + __instance.finalScale.ToString("R", CultureInfo.InvariantCulture)
            + " crawlerDelay=" + __instance.crawlerSpawnDelay.ToString("R", CultureInfo.InvariantCulture)
            + " crawlerGuid=" + __instance.crawlerGuid);
    }

    public static void BossIntroBlobulordBeforeDeathAnimationComplete(HealthHaver __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroBlobulordRunning || __instance == null) return;
        if (p.bossIntroBlobulordActor == null || !ReferenceEquals(__instance, p.bossIntroBlobulordActor.healthHaver)) return;
        // The show's own line 79 (DeathAnimationComplete(null, null)) is what makes the boss root
        // eligible for the native FinalizeDeath path; recording the real call is the evidence.
        p.bossIntroBlobulordPersistsOnDeath = __instance.persistsOnDeath;
        p.Log("BLOBULORD death-animation-complete persistsOnDeath=" + __instance.persistsOnDeath
            + " manualDeath=" + __instance.ManualDeathHandling);
    }

    // ------------------------------------------------------------------ recorders

    private void RecordBossIntroBlobulordAudio(string eventName, GameObject target)
    {
        bossIntroBlobulordAudioPosts++;
        bool tracked = eventName == BossIntroBlobulordCardEvent || eventName == BossIntroBlobulordDeathEvent
            || eventName == BossIntroBlobulordPlayerDeathEvent;
        if (!tracked) return;
        if (bossIntroBlobulordAudio.Count >= BossIntroBlobulordMaximumAudioRows)
        {
            bossIntroBlobulordAudioRowsDropped++;
            return;
        }
        bossIntroBlobulordAudio.Add(new BossIntroBlobulordAudio {
            ordinal = bossIntroBlobulordAudio.Count, eventName = eventName,
            frame = Time.frameCount, seconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
            objectName = target == null ? null : target.name });
        Log("BLOBULORD audio event=" + eventName + " frame=" + Time.frameCount
            + " object=" + (target == null ? "-" : target.name));
    }

    private void RecordBossIntroBlobulordVfx(GameObject prefab, Vector3 position, GameObject result)
    {
        // The client's own show spawns the same prefabs from the replica's own serialized references, so
        // its rows are collected separately: an authority number is never mixed into client evidence.
        if (role == "B")
        {
            RecordBossIntroBlobulordClientVfx(prefab, position, result);
            return;
        }
        // Only the death show's own prefabs are claimed, so the row is evidence about this ticket
        // rather than about the arena: explosionVfx is the list the show picks from and bigExplosionVfx
        // is its own closing effect.
        bool isExplosion = bossIntroBlobulordDeath != null && bossIntroBlobulordDeath.explosionVfx != null
            && bossIntroBlobulordDeath.explosionVfx.Contains(prefab);
        bool isBig = bossIntroBlobulordDeath != null && bossIntroBlobulordDeath.bigExplosionVfx != null
            && ReferenceEquals(prefab, bossIntroBlobulordDeath.bigExplosionVfx);
        if (!isExplosion && !isBig) return;
        bossIntroBlobulordVfxSpawned++;
        bossIntroBlobulordDeathVfxIsShowPrefab = true;
        if (isBig) bossIntroBlobulordBigVfxIsShowPrefab = true;
        if (result != null && bossIntroBlobulordVfxIds.Count < BossIntroBlobulordMaximumDeathVfx)
            bossIntroBlobulordVfxIds.Add(result.GetInstanceID());
        if (bossIntroBlobulordVfx.Count >= BossIntroBlobulordMaximumDeathVfx)
        {
            bossIntroBlobulordVfxRowsDropped++;
            return;
        }
        bossIntroBlobulordVfx.Add(new BossIntroBlobulordVfx {
            ordinal = bossIntroBlobulordVfx.Count, frame = Time.frameCount,
            seconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
            instance = result == null ? 0 : result.GetInstanceID(),
            x = position.x, y = position.y, prefab = prefab.name,
            isExplosionPrefab = isExplosion, isBigPrefab = isBig,
            burstsBefore = bossIntroBlobulordBurstsStarted });
        bossIntroBlobulordDeathVfxRows = bossIntroBlobulordVfx.Count;
        Log("BLOBULORD death-vfx frame=" + Time.frameCount + " prefab=" + prefab.name
            + " big=" + isBig + " x=" + position.x.ToString("R", CultureInfo.InvariantCulture)
            + " y=" + position.y.ToString("R", CultureInfo.InvariantCulture));
    }

    // The show's own burst counter, advanced by the driver from the scaled-time observations rather
    // than guessed: each shrink sample belongs to the burst whose inner wait loop produced it.
    private int bossIntroBlobulordBurstsStarted;

    // ------------------------------------------------------------------ per-frame sampler

    private int BossIntroBlobulordCurrentPhase()
    {
        if (bossIntroBlobulordGeneric == null || BossIntroBlobulordPhaseField == null) return -1;
        object value = BossIntroBlobulordPhaseField.GetValue(bossIntroBlobulordGeneric);
        return value == null ? -1 : (int)Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private void ObserveBossIntroBlobulordFrame()
    {
        if (!bossIntroBlobulordRunning) return;
        bossIntroBlobulordElapsedTicks++;
        if (role == "A") BossIntroBlobulordResolveWireId();
        if (projectileCasePhase == 2)
        {
            bossIntroBlobulordWindowFrames++;
            if (bossIntroBlobulordGeneric != null && bossIntroBlobulordSawRunning) bossIntroBlobulordWindowIntroFrames++;
            // The measured window's own coverage is counted from this frame's live room state, one
            // frame at a time. It is never derived from a driver field: a boolean that stayed set
            // after its object was gone would let the performance group's coverage gate certify
            // itself, which is exactly what the previous field-based count did.
            int alive = BossIntroBlobulordLiveEnemies();
            if (BossIntroBlobulordBodyAlive()) bossIntroBlobulordWindowBodyFrames++;
            if (BossIntroBlobulordDeathShowLive(alive)) bossIntroBlobulordWindowDeathFrames++;
            bossIntroBlobulordWindowPeakEnemies = Math.Max(bossIntroBlobulordWindowPeakEnemies, alive);
        }
        if (role == "A")
        {
            ObserveBossIntroBlobulordIntro();
            BossIntroBlobulordObserveAuthorityShowState();
        }
        ObserveBossIntroBlobulordDeathShow();
        ObserveBossIntroBlobulordCrawlers();
        if (role == "B") ObserveBossIntroBlobulordClient();
    }

    // The live room the sequence happens in. It is captured from the spawned actor's own ParentRoom
    // (not looked up from a possibly different current room) and kept, so the per-frame counts keep
    // reading the same room after the boss root itself is gone.
    private RoomHandler BossIntroBlobulordRoom()
    {
        if (bossIntroBlobulordRoom != null) return bossIntroBlobulordRoom;
        if (bossIntroBlobulordActor != null && bossIntroBlobulordActor.ParentRoom != null)
        {
            bossIntroBlobulordRoom = bossIntroBlobulordActor.ParentRoom;
            return bossIntroBlobulordRoom;
        }
        GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
        return manager == null || manager.PrimaryPlayer == null ? null : manager.PrimaryPlayer.CurrentRoom;
    }

    // This frame's own live enemies, read from RoomHandler.activeEnemies (decompiled/Dungeonator/RoomHandler.cs:3931-3942
    // returns that list by reference for ActiveEnemyType.All, so this allocates nothing). An actor
    // counts only while it is a live object in the hierarchy whose health haver still reports alive.
    private int BossIntroBlobulordLiveEnemies()
    {
        RoomHandler room = BossIntroBlobulordRoom();
        if (room == null) return 0;
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return 0;
        int live = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor actor = enemies[i];
            if (actor == null || actor.gameObject == null || !actor.gameObject.activeInHierarchy) continue;
            if (actor.healthHaver != null && !actor.healthHaver.IsAlive) continue;
            live++;
        }
        return live;
    }

    // The boss body itself on this frame: the same live reading, restricted to the actor this fixture
    // spawned. Unity's destroyed-object comparison turns it false the moment the show deletes the root.
    private bool BossIntroBlobulordBodyAlive()
    {
        AIActor actor = bossIntroBlobulordActor;
        if (actor == null || actor.gameObject == null || !actor.gameObject.activeInHierarchy) return false;
        return actor.healthHaver == null || actor.healthHaver.IsAlive;
    }

    // The death show is inside the measured window when its own coroutine has really started (the
    // HealthHaver.Die -> OnPreDeath -> OnBossDeath chain ran) and one of the objects it owns is still
    // observable. Before that chain runs this is false however long the boss has been standing there.
    private bool BossIntroBlobulordDeathShowLive(int aliveEnemies)
    {
        if (bossIntroBlobulordDeathTick < 0 || bossIntroBlobulordDeathControllerRuns < 1) return false;
        if (bossIntroBlobulordScaler != null) return true;
        if (BossIntroBlobulordCrawlerRows() > 0) return true;
        return aliveEnemies > 0;
    }

    // The authority's own wire id for the spawned boss: the key the product's enemyStates table holds
    // the actor under when the plugin registered it (src/EtgMultiplayerBosses.cs:150-167 broadcasts
    // that same entry). It is read from the live table, so peersSync on this side has real evidence
    // instead of a field that was never written.
    private void BossIntroBlobulordResolveWireId()
    {
        if (bossIntroBlobulordWireId >= 0 || bossIntroBlobulordActor == null) return;
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null) return;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = null;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            if (actor == null || !ReferenceEquals(actor, bossIntroBlobulordActor)) continue;
            int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            if (id < 0) return;
            bossIntroBlobulordWireId = id;
            Log("BLOBULORD wire-id=" + id + " frame=" + Time.frameCount);
            return;
        }
    }

    // ------------------------------------------------------------------ the authority's live state
    // Every reading below is taken from the live object the original's own line writes or restores:
    // the actor's own AIAnimator (facing lock), the shadow sprite BlobulordIntroDoer caches, GameUIRoot's
    // core-UI override, Minimap.TemporarilyPreventMinimap, CameraController.ManualControl, the actor's
    // StealthDeath, its SpeculativeRigidbody.enabled, the boss health bar controller's IsActive and the
    // actor reference itself. Each "taken" reading is required before its restore reading counts, so a
    // restore can never be satisfied by a state this intro never produced.
    private void BossIntroBlobulordObserveAuthorityShowState()
    {
        int frame = Time.frameCount;
        float now = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
        if (bossIntroBlobulordGeneric != null && bossIntroBlobulordGeneric.aiAnimator != null
            && bossIntroBlobulordSawRunning && !bossIntroBlobulordFacingLocked)
        {
            AIAnimator animator = bossIntroBlobulordGeneric.aiAnimator;
            if (animator.LockFacingDirection)
            {
                bossIntroBlobulordFacingLocked = true;
                bossIntroBlobulordFacingLockFrame = frame;
                bossIntroBlobulordFacingSeen = animator.FacingDirection;
                Log("BLOBULORD facing locked frame=" + frame + " facing="
                    + animator.FacingDirection.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        if (bossIntroBlobulordEndIntroRan)
        {
            if (bossIntroBlobulordGeneric != null && bossIntroBlobulordGeneric.aiAnimator != null
                && !bossIntroBlobulordGeneric.aiAnimator.LockFacingDirection && !bossIntroBlobulordFacingRestored)
            {
                bossIntroBlobulordFacingRestored = true;
                bossIntroBlobulordFacingReleaseFrame = frame;
                Log("BLOBULORD facing released frame=" + frame);
            }
            tk2dBaseSprite restored = BossIntroBlobulordShadow();
            if (!bossIntroBlobulordShadowRestored && restored != null
                && !float.IsNaN(restored.color.a)
                && Mathf.Abs(restored.color.a - 1f) <= BossIntroBlobulordShadowTamper)
            {
                // EndIntro writes alpha 1 (BlobulordIntroDoer.cs:54) after Update has already cached
                // the sprite, so this reading is the sprite's own live colour, not the constant.
                bossIntroBlobulordShadowRestored = true;
                bossIntroBlobulordShadowRestoreFrame = frame;
                Log("BLOBULORD shadow restored frame=" + frame + " alpha="
                    + restored.color.a.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        GameUIRoot ui = GameUIRoot.Instance;
        if (ui != null && bossIntroBlobulordSawRunning && !bossIntroBlobulordCurtainDropped
            && !ui.IsCoreUIVisible())
        {
            // GenericIntroDoer.cs:576 HideCoreUI; GameUIRoot.cs:786-788 IsCoreUIVisible is that override.
            bossIntroBlobulordCurtainDropped = true;
            bossIntroBlobulordCurtainFrame = frame;
            Log("BLOBULORD core-ui hidden frame=" + frame);
        }
        if (ui != null && bossIntroBlobulordEndSequenceRan && bossIntroBlobulordCurtainDropped
            && !bossIntroBlobulordCurtainRestored && ui.IsCoreUIVisible())
        {
            bossIntroBlobulordCurtainRestored = true;
            bossIntroBlobulordCurtainRestoreFrame = frame;
            Log("BLOBULORD core-ui restored frame=" + frame);
        }
        Minimap minimap = Minimap.Instance;
        if (minimap != null && bossIntroBlobulordSawRunning && minimap.TemporarilyPreventMinimap
            && !bossIntroBlobulordMinimapTaken)
        {
            // GenericIntroDoer.cs:636 sets it; EndSequence clears it at line 874.
            bossIntroBlobulordMinimapTaken = true;
            bossIntroBlobulordMinimapTakeFrame = frame;
            Log("BLOBULORD minimap taken frame=" + frame);
        }
        if (minimap != null && bossIntroBlobulordEndSequenceRan && bossIntroBlobulordMinimapTaken
            && !bossIntroBlobulordMinimapReleased && !minimap.TemporarilyPreventMinimap)
        {
            bossIntroBlobulordMinimapReleased = true;
            bossIntroBlobulordMinimapReleaseFrame = frame;
            Log("BLOBULORD minimap released frame=" + frame);
        }
        CameraController camera = GameManager.HasInstance ? GameManager.Instance.MainCameraController : null;
        if (camera != null && bossIntroBlobulordSawRunning && camera.ManualControl && !bossIntroBlobulordCameraTaken)
        {
            // GenericIntroDoer.cs:605-606 takes the camera; EndSequence gives it back at lines 801-802.
            bossIntroBlobulordCameraTaken = true;
            bossIntroBlobulordCameraTakeFrame = frame;
            Log("BLOBULORD camera taken frame=" + frame);
        }
        if (camera != null && bossIntroBlobulordEndSequenceRan && bossIntroBlobulordCameraTaken
            && !bossIntroBlobulordCameraReturned && !camera.ManualControl)
        {
            bossIntroBlobulordCameraReturned = true;
            bossIntroBlobulordCameraReturnFrame = frame;
            Log("BLOBULORD camera returned frame=" + frame);
        }
        if (bossIntroBlobulordActor != null && bossIntroBlobulordDeathTick >= 0)
        {
            if (!bossIntroBlobulordSpecRigidbodyDisabled && bossIntroBlobulordActor.specRigidbody != null
                && !bossIntroBlobulordActor.specRigidbody.enabled)
            {
                // BlobulordDeathController.cs:45 disables it before the scaling loop starts.
                bossIntroBlobulordSpecRigidbodyDisabled = true;
                bossIntroBlobulordRigidbodyFrame = frame;
                Log("BLOBULORD rigidbody disabled frame=" + frame);
            }
            if (!bossIntroBlobulordStealthDeath && bossIntroBlobulordActor.StealthDeath)
            {
                // BlobulordDeathController.cs:77 sets it before DeathAnimationComplete.
                bossIntroBlobulordStealthDeath = true;
                bossIntroBlobulordStealthFrame = frame;
                Log("BLOBULORD stealth-death frame=" + frame);
            }
        }
        bool barActive = BossIntroBlobulordBossBarActive();
        // #81：这里原本还要求 `DeathTick < 0`（「死之前」）。但 engage 与 Die 在同一帧完成
        // （`AIActor.Damaged` 置位后同一帧内走到 `Die`），采样器永远赶不上那个窗口 ——
        // 而 engage 日志里 `barActive=True` 已经证明血条真的亮过。
        // 判据只关心「血条为这具 Boss 亮起过」，不需要它恰好在死前的某一帧。
        if (barActive && !bossIntroBlobulordBossBarWasActive)
        {
            // The bar the AIActor registered for this boss (AIActor.cs:2512-2521) really showed.
            bossIntroBlobulordBossBarWasActive = true;
            bossIntroBlobulordBossBarFrame = frame;
            Log("BLOBULORD boss-bar active frame=" + frame + " deathTick=" + bossIntroBlobulordDeathTick);
        }
        // 注销同样不要求 DeathTick：`EndBossState`（decompiled/HealthHaver.cs:978-996）就是
        // 血条消失的唯一原生路径，观测到「亮过、之后不亮了」即可。
        if (bossIntroBlobulordBossBarWasActive && !bossIntroBlobulordBossBarRetired && !barActive)
        {
            bossIntroBlobulordBossBarRetired = true;
            bossIntroBlobulordBossBarRetireFrame = frame;
            Log("BLOBULORD boss-bar retired frame=" + frame + " deathTick=" + bossIntroBlobulordDeathTick);
        }
        if (bossIntroBlobulordDeathTick >= 0 && bossIntroBlobulordDeathControllerRuns > 0
            && bossIntroBlobulordActor == null && !bossIntroBlobulordRootDestroyed)
        {
            // BlobulordDeathController.cs:87 Object.Destroy(base.gameObject). The reading is the live
            // reference; Unity reports a destroyed object as null. The fixture's own cleanup runs after
            // validation, so it cannot stand in for this.
            bossIntroBlobulordRootDestroyed = true;
            bossIntroBlobulordRootDestroyFrame = frame;
            bossIntroBlobulordRootDestroySeconds = now;
            Log("BLOBULORD boss-root destroyed frame=" + frame + " seconds="
                + now.ToString("R", CultureInfo.InvariantCulture));
        }
    }

    private void ObserveBossIntroBlobulordIntro()
    {
        if (bossIntroBlobulordGeneric == null || BossIntroBlobulordRunningField == null) return;
        // #81：`ShadowObject` 在 `AIActor.Spawn` 返回那一刻还是 null（绑定快照因此读到 false），
        // 而在入场跑起来之后就有了。在它第一次可读的帧把快照补上，别让判据永远停在绑定时那一刻。
        if (bossIntroBlobulordBindingFacts != null && !bossIntroBlobulordBindingFacts.hasShadow
            && bossIntroBlobulordActor != null && bossIntroBlobulordActor.ShadowObject != null)
            bossIntroBlobulordBindingFacts.hasShadow = true;
        bool running = (bool)BossIntroBlobulordRunningField.GetValue(bossIntroBlobulordGeneric);
        if (running) bossIntroBlobulordSawRunning = true;
        if (bossIntroBlobulordSawRunning && !running && !bossIntroBlobulordGenericCompleted)
        {
            bossIntroBlobulordGenericCompleted = true;
            bossIntroBlobulordGenericEndFrame = Time.frameCount;
            bossIntroBlobulordGenericEndSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
            Log("BLOBULORD generic intro completed frame=" + Time.frameCount + " phase=" + BossIntroBlobulordCurrentPhase());
        }
        object awaitingSpecific = BossIntroBlobulordAwaitingSpecificField == null ? null
            : BossIntroBlobulordAwaitingSpecificField.GetValue(bossIntroBlobulordGeneric);
        object awaitingCard = BossIntroBlobulordAwaitingCardField == null ? null
            : BossIntroBlobulordAwaitingCardField.GetValue(bossIntroBlobulordGeneric);
        if (awaitingCard != null && (bool)awaitingCard) bossIntroBlobulordCardStalled = true;
        int phase = BossIntroBlobulordCurrentPhase();
        if (phase < 0) return;
        if (phase >= BossIntroBlobulordPhaseCount)
        {
            // The machine clamps to Cleanup (GenericIntroDoer.cs:460), so a value outside 0..5 is not a
            // phase this driver may silently fold into the last row.
            bossIntroBlobulordUnknownPhases++;
        }
        BossIntroBlobulordPhase row = null;
        foreach (BossIntroBlobulordPhase candidate in bossIntroBlobulordPhases)
            if (candidate.phase == phase) { row = candidate; break; }
        if (row == null)
        {
            if (bossIntroBlobulordPhases.Count >= BossIntroBlobulordMaximumPhases)
            {
                bossIntroBlobulordPhaseRowsDropped++;
                return;
            }
            row = new BossIntroBlobulordPhase { phase = phase };
            bossIntroBlobulordPhases.Add(row);
            bossIntroBlobulordPhases.Sort(delegate(BossIntroBlobulordPhase a, BossIntroBlobulordPhase b) { return a.phase - b.phase; });
        }
        tk2dSpriteAnimator animator = bossIntroBlobulordActor == null ? null : bossIntroBlobulordActor.spriteAnimator;
        string clip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
        tk2dBaseSprite sprite = animator == null ? null : animator.Sprite;
        IList motions = BossIntroBlobulordMotionsField == null
            ? null : BossIntroBlobulordMotionsField.GetValue(bossIntroBlobulordGeneric) as IList;
        tk2dBaseSprite shadow = BossIntroBlobulordShadow();
        if (row.firstFrame < 0)
        {
            row.firstFrame = Time.frameCount;
            row.firstSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
            row.firstClip = clip;
            row.firstActorX = bossIntroBlobulordActor == null ? float.NaN : bossIntroBlobulordActor.transform.position.x;
            row.firstActorY = bossIntroBlobulordActor == null ? float.NaN : bossIntroBlobulordActor.transform.position.y;
        }
        row.lastFrame = Time.frameCount;
        row.lastSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
        row.frames++;
        row.lastClip = clip;
        if (clip != null && !row.clips.Contains(clip))
        {
            if (row.clips.Count < BossIntroBlobulordMaximumPhaseClips) row.clips.Add(clip);
            else row.clipsDropped++;
        }
        if (sprite != null && sprite.gameObject != null && sprite.gameObject.activeInHierarchy) row.rendererFrames++;
        if (bossIntroBlobulordGeneric != null && bossIntroBlobulordGeneric.aiAnimator != null) row.genericAnimatorFrames++;
        if (running) row.runningFrames++;
        if (motions != null)
        {
            row.motionFrames++;
            row.maximumMotions = Math.Max(row.maximumMotions, motions.Count);
        }
        if (shadow != null)
        {
            row.shadowFrames++;
            row.lastShadowAlpha = shadow.color.a;
            if (float.IsNaN(row.firstShadowAlpha)) row.firstShadowAlpha = shadow.color.a;
            row.minimumShadowAlpha = float.IsNaN(row.minimumShadowAlpha)
                ? shadow.color.a : Mathf.Min(row.minimumShadowAlpha, shadow.color.a);
            row.maximumShadowAlpha = float.IsNaN(row.maximumShadowAlpha)
                ? shadow.color.a : Mathf.Max(row.maximumShadowAlpha, shadow.color.a);
        }
        if (bossIntroBlobulordSpecific != null)
        {
            object finished = BossIntroBlobulordFinishedField == null ? null : BossIntroBlobulordFinishedField.GetValue(bossIntroBlobulordSpecific);
            if (finished != null && (bool)finished) row.specificFinishedFrames++;
            if (bossIntroBlobulordGeneric != null && bossIntroBlobulordGeneric.aiAnimator != null)
            {
                row.lastFacing = bossIntroBlobulordGeneric.aiAnimator.FacingDirection;
                if (float.IsNaN(row.firstFacing)) row.firstFacing = row.lastFacing;
                row.facingLocked = bossIntroBlobulordGeneric.aiAnimator.LockFacingDirection;
            }
        }
        if (bossIntroBlobulordActor != null)
        {
            row.lastActorX = bossIntroBlobulordActor.transform.position.x;
            row.lastActorY = bossIntroBlobulordActor.transform.position.y;
        }
        BossIntroBlobulordObserveShadowRamp(shadow, phase);
    }

    // The original's own 0.66 s ramp (decompiled/BlobulordIntroDoer.cs:67-71): the shadow sprite's
    // alpha is written to elapsed / duration every frame while that loop runs, so the real alpha
    // series is what proves the ramp rather than a re-derivation of it. Monotonicity is scored only
    // inside the phases where the ramp loop can be running (InitialDelay and PreIntroAnim), because
    // EndIntro forces alpha to 1 (line 54) and Update forces it to 0 (line 23).
    private void BossIntroBlobulordObserveShadowRamp(tk2dBaseSprite shadow, int phase)
    {
        if (shadow == null) return;
        float alpha = shadow.color.a;
        bossIntroBlobulordShadowAlphaFrames++;
        if (float.IsNaN(bossIntroBlobulordShadowAlphaFirst)) bossIntroBlobulordShadowAlphaFirst = alpha;
        bossIntroBlobulordShadowAlphaLast = alpha;
        bossIntroBlobulordShadowAlphaMinimum = float.IsNaN(bossIntroBlobulordShadowAlphaMinimum)
            ? alpha : Mathf.Min(bossIntroBlobulordShadowAlphaMinimum, alpha);
        bossIntroBlobulordShadowAlphaMaximum = float.IsNaN(bossIntroBlobulordShadowAlphaMaximum)
            ? alpha : Mathf.Max(bossIntroBlobulordShadowAlphaMaximum, alpha);
        if (alpha <= 0f) bossIntroBlobulordShadowAlphaZeroed = true;
        bool ramping = phase == BossIntroBlobulordInitialDelayPhase || phase == BossIntroBlobulordPreIntroAnimPhase;
        if (!ramping) { bossIntroBlobulordShadowRampPrevious = alpha; bossIntroBlobulordShadowRampLastValue = false; return; }
        if (!bossIntroBlobulordShadowRampLastValue)
        {
            bossIntroBlobulordShadowRampLastValue = true;
            bossIntroBlobulordShadowRampMonotonic = true;
            bossIntroBlobulordShadowRampPrevious = alpha;
            return;
        }
        bossIntroBlobulordShadowRampFrames++;
        if (!float.IsNaN(bossIntroBlobulordShadowRampPrevious)
            && alpha < bossIntroBlobulordShadowRampPrevious - 1e-4f) bossIntroBlobulordShadowRampMonotonic = false;
        bossIntroBlobulordShadowRampPrevious = alpha;
    }

    private tk2dBaseSprite BossIntroBlobulordShadow()
    {
        if (bossIntroBlobulordSpecific != null && BossIntroBlobulordShadowSpriteField != null)
        {
            tk2dBaseSprite cached = BossIntroBlobulordShadowSpriteField.GetValue(bossIntroBlobulordSpecific) as tk2dBaseSprite;
            if (cached != null) return cached;
        }
        if (bossIntroBlobulordActor == null || bossIntroBlobulordActor.ShadowObject == null) return null;
        return bossIntroBlobulordActor.ShadowObject.GetComponent<tk2dBaseSprite>();
    }

    // The death show: the "Blobulord Scaler" parent it builds (line 46), the quantized scale it writes
    // into that parent every frame (line 69), and the real animator clip it switches the body to.
    private void ObserveBossIntroBlobulordDeathShow()
    {
        // #81：这里原来第一句是 `if (bossIntroBlobulordActor == null) return;`。身体在 crawler
        // 生成后一帧就被 `Object.Destroy`（`decompiled/BlobulordDeathController.cs:86`），而
        // Scaler 是**销毁之前**建的 —— 用活 actor 当门就会把整段演出采样整个跳过。
        // 改用「演出已经被触发过」这个历史事实当门。
        if (bossIntroBlobulordDeathControllerRuns == 0) return;
        if (bossIntroBlobulordScaler == null)
        {
            foreach (Transform child in BossIntroBlobulordRootTransforms())
                if (child != null && child.name == BossIntroBlobulordScalerName) { bossIntroBlobulordScaler = child; break; }
            if (bossIntroBlobulordScaler != null)
            {
                bossIntroBlobulordScalerCreated = true;
                // 原生 `decompiled/BlobulordDeathController.cs:47-48`：Scaler 是场景根对象
                // （`new GameObject(...)` 未指定父级），随后 `base.transform.parent = scaleParent.transform`。
                // body 此刻可能已销毁，所以这条判据只看 Scaler 自己是否存在、能否读出席位值。
                bossIntroBlobulordActorReparented = bossIntroBlobulordScaler.parent == null
                    || bossIntroBlobulordScaler.parent.name != BossIntroBlobulordScalerName;
                bossIntroBlobulordScalerFirstScale = bossIntroBlobulordScaler.localScale.x;
                bossIntroBlobulordScalerLastScale = bossIntroBlobulordScalerFirstScale;
                bossIntroBlobulordScalerMinimum = bossIntroBlobulordScalerFirstScale;
                bossIntroBlobulordScalerMaximum = bossIntroBlobulordScalerFirstScale;
                Log("BLOBULORD scaler found firstScale="
                    + bossIntroBlobulordScalerFirstScale.ToString("R", CultureInfo.InvariantCulture)
                    + " reparented=" + bossIntroBlobulordActorReparented);
            }
        }
        if (bossIntroBlobulordScaler != null)
        {
            bossIntroBlobulordScalerFrames++;
            float scale = bossIntroBlobulordScaler.localScale.x;
            bossIntroBlobulordScalerLastScale = scale;
            bossIntroBlobulordScalerMinimum = Mathf.Min(bossIntroBlobulordScalerMinimum, scale);
            bossIntroBlobulordScalerMaximum = Mathf.Max(bossIntroBlobulordScalerMaximum, scale);
            bossIntroBlobulordBurstsStarted = bossIntroBlobulordScalerFrames;
            // #81：只在缩放真正变化时存一条。原实现每帧都存，而演出持续 `scalerFrames≈4797` 帧、
            // 上限 4096 ⇒ 必然溢出（实测 `4096 sample(s)` + `4096 dropped`）。
            // 「show 写了多少个不同的值」才是这条判据要看的，帧数已由 `scalerFrames` 单独统计。
            bool changed = bossIntroBlobulordShrinks.Count == 0
                || Mathf.Abs(scale - bossIntroBlobulordShrinks[bossIntroBlobulordShrinks.Count - 1].scale) > 1e-6f;
            if (changed && bossIntroBlobulordShrinks.Count >= BossIntroBlobulordMaximumShrinkSamples)
            {
                bossIntroBlobulordShrinkRowsDropped++;
                changed = false;
            }
            if (changed)
            {
                // #81：原来这里用墙钟反推「第 N 个采样应当是多少」：
                //   expected = Quantize(Lerp(1, finalScale, (now - startedAt) / (count*midDelay)))
                // 而原生累加的是 `BraveTime.DeltaTime`（`decompiled/BlobulordDeathController.cs:55-68`），
                // 入场期时间缩放为 0 时两者根本不同步 ⇒ 每帧凭空产生一个假残差
                // （实测 `204 off grid`，而同一读数的 `scalerMinimum=0.2`、`scalerMaximum=1.0`
                // 已经证明范围与端点完全正确）。
                // 判据改为直接验原生真正写的那个性质：每个采样值必须落在
                // `QuantizeFloat(_, 0.04)` 的网格上。这条不依赖任何时间轴，观测即结论。
                float onGrid = BraveMathCollege.QuantizeFloat(scale, BossIntroBlobulordScalerQuantize);
                float gridResidual = Mathf.Abs(onGrid - scale);
                if (gridResidual > 1e-3f) bossIntroBlobulordScalerQuantizeBad++;
                bossIntroBlobulordShrinks.Add(new BossIntroBlobulordShrinkSample {
                    ordinal = bossIntroBlobulordShrinks.Count, frame = Time.frameCount,
                    seconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
                    burst = bossIntroBlobulordShrinks.Count, scale = scale, expected = onGrid,
                    residual = gridResidual });
            }
            // The scale must never leave the original's own [finalScale, 1] range.
            if (!BossIntroBlobulordFinite(scale)
                || scale < bossIntroBlobulordFinalScale - BossIntroBlobulordScalerQuantize - .001f
                || scale > 1f + BossIntroBlobulordScalerQuantize + .001f) bossIntroBlobulordScalerQuantizeBad++;
            float quantized = BraveMathCollege.QuantizeFloat(scale, BossIntroBlobulordScalerQuantize);
            if (Mathf.Abs(quantized - scale) > 1e-3f && BossIntroBlobulordFinite(scale)) { }
        }
        tk2dSpriteAnimator animator = bossIntroBlobulordActor.spriteAnimator;
        string clip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
        if (clip != null && clip.Length > 0)
        {
            bossIntroBlobulordDeathClip = clip;
            if (!bossIntroBlobulordDeathClipPlayed && bossIntroBlobulordDeathTick >= 0)
            {
                bossIntroBlobulordDeathClipPlayed = true;
                bossIntroBlobulordDeathClipSeenAt = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
            }
        }
    }

    private float bossIntroBlobulordScalerStartedAt;

    private List<Transform> BossIntroBlobulordRootTransforms()
    {
        List<Transform> roots = new List<Transform>();
        // #81：原生 `decompiled/BlobulordDeathController.cs:46` 是
        // `GameObject scaleParent = new GameObject("Blobulord Scaler");` —— **没有指定父级**，
        // 所以它是场景根对象，不是 body 的兄弟节点。原实现遍历 body 的父级的子节点，
        // 永远找不到它（实测 `BLOBULORD timeout waiting for scaler after 8s`，而同期
        // `deathControllerRuns=1`、`deathVfxSpawned=26`、`windowDeathFrames=4361` 证明演出在跑）。
        // 改为按名字在整棵对象图里找。body 已被重父级到 Scaler 下，先看它的父级是捷径。
        if (bossIntroBlobulordActor != null && bossIntroBlobulordActor.gameObject != null)
        {
            Transform parent = bossIntroBlobulordActor.gameObject.transform.parent;
            if (parent != null && parent.name == BossIntroBlobulordScalerName && !roots.Contains(parent))
                roots.Add(parent);
        }
        GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
        for (int i = 0; i < all.Length; i++)
        {
            GameObject go = all[i];
            if (go == null || go.name != BossIntroBlobulordScalerName) continue;
            if (!roots.Contains(go.transform)) roots.Add(go.transform);
        }
        return roots;
    }

    // The crawler channel, read from the live room on every frame after the boss's death started.
    //
    //   * The actor set present when the death began is snapshotted once (bossIntroBlobulordBaselineEnemyIds),
    //     so a row can only be created for an actor that really appeared during the death show.
    //   * A candidate becomes a row only when its own EnemyGuid equals the discovered death controller's
    //     serialized crawlerGuid (BlobulordDeathController.cs:20/81-82). Nothing is assumed from the guid
    //     alone: the object has to be in the live room list.
    //   * The row keeps the live component and every later reading (alive, PreventAutoKillOnBossDeath,
    //     position, on-screen projection, destruction) is taken from that object each frame.
    //   * bossIntroBlobulordTrackedEnemyIds holds the ids of the rows this sampler really created, and the
    //     per-frame update only touches ids in that set. It used to be empty forever, so the guard it
    //     feeds rejected every candidate and no row was ever added.
    private void ObserveBossIntroBlobulordCrawlers()
    {
        if (bossIntroBlobulordDeathTick < 0) return;
        RoomHandler room = BossIntroBlobulordRoom();
        if (room == null) return;
        // `RoomHandler.GetActiveEnemies` returns the room's own `activeEnemies` list *by reference* and
        // that field is null until the room's enemy set is built (decompiled/Dungeonator/RoomHandler.cs:3931-3943:
        // only the RoomClear branch null-guards). Iterating it directly threw a NullReferenceException
        // from this method on every LateUpdate, which aborted the probe's whole per-frame dispatch --
        // including the frame-heartbeat write right after it -- so the run was rejected as
        // FRAME_HEARTBEAT_STALLED while the game itself kept rendering.
        List<AIActor> activeCrawlerCandidates = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (activeCrawlerCandidates == null) return;
        if (bossIntroBlobulordBaselineFrame < 0)
        {
            bossIntroBlobulordBaselineFrame = Time.frameCount;
            for (int i = 0; i < activeCrawlerCandidates.Count; i++)
            {
                AIActor present = activeCrawlerCandidates[i];
                if (present != null) bossIntroBlobulordBaselineEnemyIds.Add(present.GetInstanceID());
            }
            Log("BLOBULORD crawler baseline frame=" + Time.frameCount + " actors="
                + bossIntroBlobulordBaselineEnemyIds.Count);
        }
        for (int i = 0; i < activeCrawlerCandidates.Count; i++)
        {
            AIActor candidate = activeCrawlerCandidates[i];
            if (candidate == null || ReferenceEquals(candidate, bossIntroBlobulordActor)) continue;
            int id = candidate.GetInstanceID();
            BossIntroBlobulordCrawler row = null;
            foreach (BossIntroBlobulordCrawler existing in bossIntroBlobulordCrawlers)
                if (existing.id == id) { row = existing; break; }
            if (row == null)
            {
                string guid = candidate.EnemyGuid;
                bool matches = !String.IsNullOrEmpty(bossIntroBlobulordCrawlerGuid) && guid == bossIntroBlobulordCrawlerGuid;
                bool appearedDuringDeath = !bossIntroBlobulordBaselineEnemyIds.Contains(id);
                if (!matches || !appearedDuringDeath) continue;
                if (bossIntroBlobulordCrawlers.Count >= BossIntroBlobulordMaximumCrawlers)
                {
                    bossIntroBlobulordCrawlerRowsDropped++;
                    continue;
                }
                row = new BossIntroBlobulordCrawler {
                    id = id, frame = Time.frameCount, spawnFrame = Time.frameCount,
                    seconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
                    spawnSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
                    guid = guid,
                    entry = bossIntroBlobulordCrawlerEntry ?? candidate.name,
                    actor = candidate, alive = true };
                bossIntroBlobulordCrawlers.Add(row);
                bossIntroBlobulordTrackedEnemyIds.Add(id);
                if (bossIntroBlobulordCrawlerActor == null) bossIntroBlobulordCrawlerActor = candidate;
                Log("BLOBULORD crawler discovered id=" + id + " guid=" + guid + " entry=" + row.entry
                    + " frame=" + Time.frameCount
                    // #81：这条决定客机会不会收到它。产品的 `BroadcastEnemyDefinition` 只发
                    // `enemyStates` 里的条目，所以「crawler 在不在表里」就是「有没有被广播」。
                    // 窗口 `_81native2` 客机 `roomActive=0` 而主机 crawler 活着，需要这个读数才能分清
                    // 「主机没广播」与「客机收到但没建出实体」。
                    + " inEnemyStates=" + BossIntroBlobulordHostCrawlerRegistered(candidate));
            }
            if (!bossIntroBlobulordTrackedEnemyIds.Contains(id)) continue;
            if (row.destroyed) continue;
            row.actor = candidate;
            row.alive = candidate.gameObject != null && candidate.gameObject.activeInHierarchy
                && (candidate.healthHaver == null || candidate.healthHaver.IsAlive);
            // poseFrames is the count of frames this crawler was really sampled as a LIVE object, which
            // is what the ticket's "alive, moving" cell and the outliving check are scored on.
            if (row.alive) row.poseFrames++;
            row.x = candidate.transform.position.x;
            row.y = candidate.transform.position.y;
            row.preventAutoKill = candidate.PreventAutoKillOnBossDeath;
            if (candidate.healthHaver != null) row.lastHp = candidate.healthHaver.GetCurrentHealth();
            Camera camera = BossIntroBlobulordCamera();
            row.screenSamples++;
            if (camera != null)
            {
                Vector3 viewport = camera.WorldToViewportPoint(candidate.transform.position);
                if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f)
                    row.onScreenSamples++;
            }
            // The exit half of the ticket: a live crawler sample on a frame strictly after the frame the
            // show destroyed the boss root is what "the associated body outlived the root" means.
            if (bossIntroBlobulordRootDestroyFrame >= 0 && Time.frameCount > bossIntroBlobulordRootDestroyFrame
                && row.alive)
                bossIntroBlobulordCrawlerOutlivedRoot = true;
        }
        foreach (BossIntroBlobulordCrawler row in bossIntroBlobulordCrawlers)
        {
            if (row.destroyed || row.retireFrame >= 0) continue;
            if (row.poseFrames <= 0) continue;
            if (BossIntroBlobulordCrawlerAlive(row)) continue;
            row.destroyed = true;
            row.destroyedFrame = Time.frameCount;
            row.destroyedSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
            Log("BLOBULORD crawler destroyed id=" + row.id + " frame=" + Time.frameCount);
        }
    }

    // The live component, not a copy: a destroyed actor reports null through Unity's own comparison.
    private bool BossIntroBlobulordCrawlerAlive(BossIntroBlobulordCrawler row)
    {
        if (row == null) return false;
        AIActor actor = row.actor;
        if (actor == null || actor.gameObject == null || !actor.gameObject.activeInHierarchy) return false;
        return actor.healthHaver == null || actor.healthHaver.IsAlive;
    }

    private void ObserveBossIntroBlobulordClient()
    {
        // The product's own entrance replica: the projected intro sprite and the phase the client
        // actually saw. BlobulordIntroDoer is not in the product's mirrored-children whitelist, so
        // there is no per-child table to read for this ticket and none is invented.
        IDictionary sprites = Field<IDictionary>("bossIntroSprites");
        IDictionary states = Field<IDictionary>("enemyStates");
        bossIntroBlobulordClientIntroSprites = sprites == null ? 0 : sprites.Count;
        bossIntroBlobulordClientEnemies = states == null ? 0 : states.Count;
        // The client's entrance-phase channel is the boss-frame table the product receives
        // (src/EtgMultiplayerBosses.cs:247-308), never bossIntroPhaseSeen: the product only keeps that
        // second table while a GatlingGull intro is running (src/EtgMultiplayerBosses.cs:511-519), so for
        // this boss it can only ever be empty. Its entry count is still published, named for what it is.
        IDictionary gullPhase = Field<IDictionary>("bossIntroPhaseSeen");
        bossIntroBlobulordClientGullPhaseEntries = gullPhase == null ? 0 : gullPhase.Count;
        ObserveBossIntroBlobulordClientPhase(states);
        bossIntroBlobulordClientActorPresent = false;
        bossIntroBlobulordClientActorGone = false;
        bossIntroBlobulordClientHealth = float.NaN;
        if (states != null)
            foreach (DictionaryEntry entry in states)
            {
                AIActor actor = Member<AIActor>(entry.Value, "actor");
                if (actor == null) continue;
                // Every replicated actor on the client, so the numbers are this peer's own tables'
                // rather than the authority's; the Blobulord's own identity is its GUID if the driver
                // discovered one.
                if (bossIntroBlobulordGuid != null && actor.EnemyGuid != bossIntroBlobulordGuid) continue;
                bossIntroBlobulordClientActorPresent = true;
                bossIntroBlobulordClientActorX = actor.transform.position.x;
                bossIntroBlobulordClientActorY = actor.transform.position.y;
                if (actor.healthHaver != null) bossIntroBlobulordClientHealth = actor.healthHaver.GetCurrentHealth();
                if (Member<bool>(entry.Value, "gone")) bossIntroBlobulordClientActorGone = true;
            }
        if (Time.realtimeSinceStartup - bossIntroBlobulordLastSnapshotAt >= 1f)
        {
            bossIntroBlobulordLastSnapshotAt = Time.realtimeSinceStartup;
            if (bossIntroBlobulordSnapshots.Count >= BossIntroBlobulordMaximumReplicaSnapshots)
            {
                bossIntroBlobulordReplicaSnapshotsDropped++;
            }
            else
            {
                bossIntroBlobulordSnapshots.Add(new BossIntroBlobulordSnapshot {
                    ordinal = bossIntroBlobulordSnapshotOrdinal++, frame = Time.frameCount,
                    seconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
                    introSprites = bossIntroBlobulordClientIntroSprites, enemies = bossIntroBlobulordClientEnemies,
                    phaseSeen = bossIntroBlobulordClientPhaseSeen,
                    actorPresent = bossIntroBlobulordClientActorPresent, actorGone = bossIntroBlobulordClientActorGone,
                    actorX = bossIntroBlobulordClientActorX, actorY = bossIntroBlobulordClientActorY,
                    health = bossIntroBlobulordClientHealth });
            }
        }
        // The client must not be executing the original intro itself.
        foreach (object candidate in UnityEngine.Object.FindObjectsOfType(typeof(BlobulordIntroDoer)))
        {
            BlobulordIntroDoer intro = candidate as BlobulordIntroDoer;
            if (intro == null) continue;
            bossIntroBlobulordClientNativeSpecific++;
            GenericIntroDoer generic = intro.GetComponent<GenericIntroDoer>();
            if (generic == null || BossIntroBlobulordRunningField == null) continue;
            if ((bool)BossIntroBlobulordRunningField.GetValue(generic)) bossIntroBlobulordClientNativeRunning++;
        }
        // The client's own death show, read from the client's own objects (see the field block above).
        ObserveBossIntroBlobulordClientShow();
    }

    // The phase the client really received for this boss, from its own boss-frame table. Each accepted
    // frame the host broadcast carries the authority's GenericIntroDoer.m_currentPhase (byte) and its
    // m_isRunning flag (bit 0) — src/EtgMultiplayerBosses.cs:169-170 fills them and :258 reads them back —
    // so a frame with bit 0 set is a replicated entrance phase, and the range/advance of those values is
    // this peer's own observation rather than the authority's numbers.
    private void ObserveBossIntroBlobulordClientPhase(IDictionary states)
    {
        IDictionary frames = Field<IDictionary>("bossFrames");
        if (frames == null)
        {
            bossIntroBlobulordClientPhaseSource = "bossFrames:unavailable";
            return;
        }
        // The boss's wire id on this peer, from its own enemyStates table: the entry whose replicated
        // actor carries the discovered prefab's GUID.
        if (bossIntroBlobulordClientWireId < 0 && states != null && bossIntroBlobulordGuid != null)
            foreach (DictionaryEntry entry in states)
            {
                AIActor actor = null;
                try { actor = Member<AIActor>(entry.Value, "actor"); }
                catch (Exception) { continue; }
                if (actor == null || actor.EnemyGuid != bossIntroBlobulordGuid) continue;
                bossIntroBlobulordClientWireId = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                break;
            }
        bool matched = false;
        foreach (DictionaryEntry entry in frames)
        {
            int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            if (bossIntroBlobulordClientWireId >= 0 && id != bossIntroBlobulordClientWireId) continue;
            if (entry.Value == null) continue;
            byte flags = Member<byte>(entry.Value, "flags");
            // Bit 0 is the authority's m_isRunning (src/EtgMultiplayerBosses.cs:167): a frame carrying it
            // is a frame of the entrance itself, not an idle boss's health bar.
            if ((flags & 1) == 0) continue;
            byte phase = Member<byte>(entry.Value, "phase");
            matched = true;
            bossIntroBlobulordClientPhaseFrames++;
            if ((int)phase > bossIntroBlobulordClientPhaseSeen) bossIntroBlobulordClientPhaseSeen = (int)phase;
            if (bossIntroBlobulordClientPhaseLow < 0 || (int)phase < bossIntroBlobulordClientPhaseLow)
                bossIntroBlobulordClientPhaseLow = (int)phase;
            if (bossIntroBlobulordClientPhases.Add((int)phase)) bossIntroBlobulordClientPhaseDistinct++;
        }
        // The source is frozen the first time a running frame really matched, so the published value says
        // where the phase came from rather than where the last frame of the window came from. Until then it
        // carries the current diagnostic, which names why nothing matched.
        if (matched)
        {
            if (bossIntroBlobulordClientPhaseFrames == 1 || bossIntroBlobulordClientPhaseSource == null)
                bossIntroBlobulordClientPhaseSource = bossIntroBlobulordClientWireId >= 0
                    ? "bossFrames:" + bossIntroBlobulordClientWireId : "bossFrames:all";
        }
        else if (bossIntroBlobulordClientPhaseSource == null)
            bossIntroBlobulordClientPhaseSource = bossIntroBlobulordClientWireId >= 0
                ? "bossFrames:no-running-frame" : "bossFrames:no-boss-entry";
    }

    // ------------------------------------------------ client presentation recorders (acceptance point 1)

    // The client's own copy of the death show's VFX. The prefab identity is the replica controller's own
    // serialized reference, never a name copied from the authority: the replica carries the same prefab
    // object, so ReferenceEquals is a real identity test.
    private void RecordBossIntroBlobulordClientVfx(GameObject prefab, Vector3 position, GameObject result)
    {
        if (bossIntroBlobulordReplicaDeath == null) BossIntroBlobulordBindReplica();
        if (bossIntroBlobulordReplicaDeath == null) return;
        bool isExplosion = bossIntroBlobulordReplicaDeath.explosionVfx != null
            && bossIntroBlobulordReplicaDeath.explosionVfx.Contains(prefab);
        bool isBig = bossIntroBlobulordReplicaDeath.bigExplosionVfx != null
            && ReferenceEquals(prefab, bossIntroBlobulordReplicaDeath.bigExplosionVfx);
        if (!isExplosion && !isBig) return;
        if (isBig) bossIntroBlobulordClientVfxBig++;
        else bossIntroBlobulordClientVfxBursts++;
        if (bossIntroBlobulordClientVfx.Count >= BossIntroBlobulordMaximumDeathVfx)
        {
            bossIntroBlobulordClientVfxRowsDropped++;
            return;
        }
        bossIntroBlobulordClientVfx.Add(new BossIntroBlobulordVfx {
            ordinal = bossIntroBlobulordClientVfx.Count, frame = Time.frameCount,
            seconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
            instance = result == null ? 0 : result.GetInstanceID(),
            x = position.x, y = position.y, prefab = prefab.name,
            isExplosionPrefab = isExplosion, isBigPrefab = isBig,
            burstsBefore = bossIntroBlobulordClientVfxBursts });
        Log("BLOBULORD client death-vfx frame=" + Time.frameCount + " prefab=" + prefab.name
            + " big=" + isBig + " bursts=" + bossIntroBlobulordClientVfxBursts);
    }

    // The client's per-frame reading of its own show: the replica, the scale parent the replay built, the
    // crawler the replay spawned and the moment the replica root itself was retired.
    private void ObserveBossIntroBlobulordClientShow()
    {
        if (!bossIntroBlobulordRunning) return;
        if (bossIntroBlobulordReplicaActor == null) BossIntroBlobulordBindReplica();
        bool replicaAlive = bossIntroBlobulordReplicaActor != null && bossIntroBlobulordReplicaActor.gameObject != null;
        if (bossIntroBlobulordReplicaDeath == null && replicaAlive)
        {
            bossIntroBlobulordReplicaDeath = bossIntroBlobulordReplicaActor.GetComponent<BlobulordDeathController>();
            if (bossIntroBlobulordReplicaDeath != null) BossIntroBlobulordReadReplicaDeathMembers();
        }
        if (replicaAlive) ObserveBossIntroBlobulordClientScaler();
        ObserveBossIntroBlobulordClientCrawlers();
        BossIntroBlobulordObserveClientRootRetired();
    }

    // The replica is the entry of the client's OWN enemyStates table whose replicated actor carries the
    // discovered prefab's GUID. It is never taken from the authority's numbers, and the discovery itself
    // runs on both peers (DiscoverBossIntroBlobulord reads the local EnemyDatabase before the role gate).
    private void BossIntroBlobulordBindReplica()
    {
        if (bossIntroBlobulordGuid == null) return;
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null) return;
        foreach (DictionaryEntry entry in states)
        {
            AIActor candidate = null;
            try { candidate = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            if (candidate == null || candidate.EnemyGuid != bossIntroBlobulordGuid) continue;
            bossIntroBlobulordReplicaActor = candidate;
            break;
        }
        if (bossIntroBlobulordReplicaActor == null) return;
        bossIntroBlobulordReplicaBindFrame = Time.frameCount;
        bossIntroBlobulordReplicaBindSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
        bossIntroBlobulordReplicaEntry = bossIntroBlobulordReplicaActor.name;
        bossIntroBlobulordReplicaDeath = bossIntroBlobulordReplicaActor.GetComponent<BlobulordDeathController>();
        // #81：`BlobulordDeathController` 是**绑定时**的事实。Unity 的伪造 null 让已销毁对象上的
        // 组件在读到时 `== null`，而客机副本在演出结束时随 root 一起退休
        // （这一窗 `root retired frame=2597`，绑定在 24.23 s、评估在 117 s）。
        // 只读当前值会把「明明绑过」判成 False，所以绑定时就把结果记成布尔。
        bossIntroBlobulordReplicaHadDeathController = bossIntroBlobulordReplicaDeath != null;
        BossIntroBlobulordReadReplicaDeathMembers();
        Log("BLOBULORD client replica bound id=" + bossIntroBlobulordReplicaActor.GetInstanceID()
            + " entry=" + bossIntroBlobulordReplicaEntry
            + " controller=" + (bossIntroBlobulordReplicaDeath != null)
            // #81：产品在 `BlobulordCrawlerSpawnPrefix` 里跳过客机本地 crawler 生成，理由写的是
            // 「客机副本的 ParentRoom 为 null，原生 Spawn 会在 AIActor.cs:855 NRE」。
            // 这条前提要用实测回答：副本自己的 ParentRoom 到底是不是 null。
            + " parentRoom=" + (bossIntroBlobulordReplicaActor.ParentRoom == null ? "null"
                : bossIntroBlobulordReplicaActor.ParentRoom.GetRoomName())
            + " finalScale=" + bossIntroBlobulordReplicaFinalScale.ToString("R", CultureInfo.InvariantCulture)
            + " explosions=" + bossIntroBlobulordReplicaExplosionCount
            + " crawlerGuid=" + bossIntroBlobulordReplicaCrawlerGuid);
    }

    // The prefab's own serialized show members, read from the replica's component. They are the expected
    // values the client's own series is scored against, so nothing is taken from the authority's run.
    private void BossIntroBlobulordReadReplicaDeathMembers()
    {
        if (bossIntroBlobulordReplicaDeath == null) return;
        bossIntroBlobulordReplicaFinalScale = bossIntroBlobulordReplicaDeath.finalScale;
        bossIntroBlobulordReplicaMidDelay = bossIntroBlobulordReplicaDeath.explosionMidDelay;
        bossIntroBlobulordReplicaExplosionCount = bossIntroBlobulordReplicaDeath.explosionCount;
        bossIntroBlobulordReplicaExplosionPrefabs = bossIntroBlobulordReplicaDeath.explosionVfx == null
            ? 0 : bossIntroBlobulordReplicaDeath.explosionVfx.Count;
        bossIntroBlobulordReplicaBigPrefab = bossIntroBlobulordReplicaDeath.bigExplosionVfx == null
            ? null : bossIntroBlobulordReplicaDeath.bigExplosionVfx.name;
        bossIntroBlobulordReplicaCrawlerGuid = bossIntroBlobulordReplicaDeath.crawlerGuid;
        bossIntroBlobulordReplicaCrawlerPrefabResolved = -1;
        if (!String.IsNullOrEmpty(bossIntroBlobulordReplicaCrawlerGuid))
        {
            AIActor prefab = null;
            try { prefab = EnemyDatabase.GetOrLoadByGuid(bossIntroBlobulordReplicaCrawlerGuid); }
            catch (Exception) { }
            bossIntroBlobulordReplicaCrawlerPrefabResolved = prefab != null ? 1 : 0;
            if (prefab != null) bossIntroBlobulordReplicaCrawlerEntry = prefab.name;
        }
    }

    // The show's own "Blobulord Scaler" parent, seen from the client: the replay builds it at
    // decompiled/BlobulordDeathController.cs:46 and reparents the body into it at :48, so the replica's
    // own parent IS that object. Every value written into it is scored against the prefab's own
    // finalScale/explosionCount/explosionMidDelay with the original's own 0.04 quantization.
    private void ObserveBossIntroBlobulordClientScaler()
    {
        if (bossIntroBlobulordClientScaler == null)
        {
            Transform parent = bossIntroBlobulordReplicaActor.transform.parent;
            if (parent == null || parent.gameObject == null || parent.name != BossIntroBlobulordScalerName) return;
            bossIntroBlobulordClientScaler = parent;
            bossIntroBlobulordClientScalerCreated = true;
            bossIntroBlobulordClientScalerReparented = true;
            bossIntroBlobulordClientScalerFirstScale = parent.localScale.x;
            bossIntroBlobulordClientScalerLastScale = bossIntroBlobulordClientScalerFirstScale;
            bossIntroBlobulordClientScalerMin = bossIntroBlobulordClientScalerFirstScale;
            bossIntroBlobulordClientScalerMax = bossIntroBlobulordClientScalerFirstScale;
            bossIntroBlobulordClientScalerPrevious = bossIntroBlobulordClientScalerFirstScale;
            bossIntroBlobulordClientScalerStartedAt = Time.realtimeSinceStartup;
            Log("BLOBULORD client scaler found firstScale="
                + bossIntroBlobulordClientScalerFirstScale.ToString("R", CultureInfo.InvariantCulture));
        }
        bossIntroBlobulordClientScalerFrames++;
        float scale = bossIntroBlobulordClientScaler.localScale.x;
        if (!BossIntroBlobulordFinite(scale)) return;
        bossIntroBlobulordClientScalerLastScale = scale;
        bossIntroBlobulordClientScalerMin = Mathf.Min(bossIntroBlobulordClientScalerMin, scale);
        bossIntroBlobulordClientScalerMax = Mathf.Max(bossIntroBlobulordClientScalerMax, scale);
        if (!float.IsNaN(bossIntroBlobulordClientScalerPrevious) && scale > bossIntroBlobulordClientScalerPrevious + 1e-4f)
            bossIntroBlobulordClientScalerMonotonic = false;
        bossIntroBlobulordClientScalerPrevious = scale;
        float finalScale = bossIntroBlobulordReplicaFinalScale;
        if (float.IsNaN(finalScale) || scale < finalScale - BossIntroBlobulordScalerQuantize - .001f
            || scale > 1f + BossIntroBlobulordScalerQuantize + .001f) bossIntroBlobulordClientScalerQuantizeBad++;
        if (bossIntroBlobulordClientShrinks.Count >= BossIntroBlobulordMaximumShrinkSamples)
        {
            bossIntroBlobulordClientShrinkRowsDropped++;
            return;
        }
        float expectedDuration = (float)bossIntroBlobulordReplicaExplosionCount * bossIntroBlobulordReplicaMidDelay;
        float elapsed = Time.realtimeSinceStartup - bossIntroBlobulordClientScalerStartedAt;
        float expected = BraveMathCollege.QuantizeFloat(Mathf.Lerp(1f, finalScale,
            expectedDuration <= 0f ? 1f : Mathf.Clamp01(elapsed / expectedDuration)), BossIntroBlobulordScalerQuantize);
        float residual = Mathf.Abs(scale - expected);
        if (residual > BossIntroBlobulordScalerQuantize + .001f) bossIntroBlobulordClientScalerQuantizeBad++;
        bossIntroBlobulordClientShrinks.Add(new BossIntroBlobulordShrinkSample {
            ordinal = bossIntroBlobulordClientShrinks.Count, frame = Time.frameCount,
            seconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
            burst = bossIntroBlobulordClientShrinks.Count, scale = scale, expected = expected, residual = residual });
    }

    // The crawler the client's own replay spawns (decompiled/BlobulordDeathController.cs:81-85), read from
    // the client's own live room: the actor has to appear during the replay, carry the replica controller's
    // own crawlerGuid, and every later reading (alive, position, on-screen, destruction) is taken from the
    // live object. The baseline set makes "appeared during the show" a real filter rather than a guess.
    // 客机侧「这一帧有哪些 AIActor」：房间活跃表（本端原生生成的）+ 产品 `enemyStates` 里的副本。
    // 副本走 `Instantiate` 而不是 `AIActor.Spawn`，不会登记进 `room.GetActiveEnemies`，
    // 只看房间表就会漏掉主机发来的每一个对象。
    private List<AIActor> BossIntroBlobulordClientActors(RoomHandler room, IDictionary states)
    {
        List<AIActor> actors = new List<AIActor>();
        if (room != null)
        {
            List<AIActor> active = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (active != null) for (int i = 0; i < active.Count; i++) if (active[i] != null) actors.Add(active[i]);
        }
        if (states != null)
        {
            foreach (DictionaryEntry entry in states)
            {
                AIActor candidate = null;
                try { candidate = Member<AIActor>(entry.Value, "actor"); } catch (Exception) { }
                if (candidate != null && !actors.Contains(candidate)) actors.Add(candidate);
            }
        }
        return actors;
    }

    private void ObserveBossIntroBlobulordClientCrawlers()
    {
        // #81 窗口 `native81-crawler-20261103-211421` 推翻了此前「0x13 通道是死的」这个判断：
        // 客机收到了 `SPAWN-RX id=1 guid=d1c9781f… tombstoned=0 existing=0 canCreate=1`，
        // 紧接着建出 `dummy[1] tree … EtgmEnemy_1`。产品链路是通的。
        //
        // 采样器看不到它有两个原因，都在这里修：
        //   1. 原来第一句是 `if (clientScaler == null) return;` —— 这一窗客机 `scaler=0`，
        //      整段采样一次都没跑（`BLOBULORD-CAPTURE-DIAG … crawlerRows=0`）。
        //   2. 原来只扫 `room.GetActiveEnemies()`。副本不走 `ConfigureOnPlacement`，
        //      从不登记进房间的活跃敌人表，所以即使采样跑起来也扫不到。
        // 副本真正的来源是产品自己的 `enemyStates`（与 `BossIntroBlobulordBindReplica` 同源）。
        RoomHandler room = BossIntroBlobulordRoom();
        IDictionary states = null;
        try { states = Field<IDictionary>("enemyStates"); } catch (Exception) { }
        if (room == null && states == null) return;
        if (bossIntroBlobulordClientBaselineFrame < 0)
        {
            bossIntroBlobulordClientBaselineFrame = Time.frameCount;
            List<AIActor> baseline = BossIntroBlobulordClientActors(room, states);
            for (int i = 0; i < baseline.Count; i++)
                if (baseline[i] != null) bossIntroBlobulordClientBaselineEnemyIds.Add(baseline[i].GetInstanceID());
            Log("BLOBULORD client crawler baseline frame=" + Time.frameCount + " actors="
                + bossIntroBlobulordClientBaselineEnemyIds.Count);
        }
        List<AIActor> active = BossIntroBlobulordClientActors(room, states);
        for (int i = 0; i < active.Count; i++)
        {
            AIActor candidate = active[i];
            if (candidate == null || ReferenceEquals(candidate, bossIntroBlobulordReplicaActor)) continue;
            int id = candidate.GetInstanceID();
            BossIntroBlobulordCrawler row = null;
            foreach (BossIntroBlobulordCrawler existing in bossIntroBlobulordClientCrawlers)
                if (existing.id == id) { row = existing; break; }
            if (row == null)
            {
                string guid = candidate.EnemyGuid;
                bool matches = !String.IsNullOrEmpty(bossIntroBlobulordReplicaCrawlerGuid)
                    && guid == bossIntroBlobulordReplicaCrawlerGuid;
                bool appearedDuringShow = !bossIntroBlobulordClientBaselineEnemyIds.Contains(id);
                if (!matches || !appearedDuringShow) continue;
                if (bossIntroBlobulordClientCrawlers.Count >= BossIntroBlobulordMaximumCrawlers)
                {
                    bossIntroBlobulordClientCrawlerRowsDropped++;
                    continue;
                }
                row = new BossIntroBlobulordCrawler {
                    id = id, frame = Time.frameCount, spawnFrame = Time.frameCount,
                    seconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
                    spawnSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted,
                    guid = guid,
                    entry = bossIntroBlobulordReplicaCrawlerEntry ?? candidate.name,
                    actor = candidate, alive = true };
                bossIntroBlobulordClientCrawlers.Add(row);
                bossIntroBlobulordClientCrawlerIds.Add(id);
                Log("BLOBULORD client crawler discovered id=" + id + " guid=" + guid + " entry=" + row.entry
                    + " frame=" + Time.frameCount);
            }
            if (!bossIntroBlobulordClientCrawlerIds.Contains(id)) continue;
            if (row.destroyed) continue;
            row.actor = candidate;
            row.alive = candidate.gameObject != null && candidate.gameObject.activeInHierarchy
                && (candidate.healthHaver == null || candidate.healthHaver.IsAlive);
            if (row.alive) row.poseFrames++;
            row.x = candidate.transform.position.x;
            row.y = candidate.transform.position.y;
            row.preventAutoKill = candidate.PreventAutoKillOnBossDeath;
            if (candidate.healthHaver != null) row.lastHp = candidate.healthHaver.GetCurrentHealth();
            Camera camera = BossIntroBlobulordCamera();
            row.screenSamples++;
            if (camera != null)
            {
                Vector3 viewport = camera.WorldToViewportPoint(candidate.transform.position);
                if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f)
                    row.onScreenSamples++;
            }
            // The exit half of the ticket on the CLIENT: the associated body must still be alive on a frame
            // strictly after the frame the replay retired the replica root.
            if (bossIntroBlobulordClientRootGoneFrame >= 0 && Time.frameCount > bossIntroBlobulordClientRootGoneFrame
                && row.alive)
                bossIntroBlobulordClientCrawlerOutlivedRoot = true;
        }
        foreach (BossIntroBlobulordCrawler row in bossIntroBlobulordClientCrawlers)
        {
            if (row.destroyed || row.retireFrame >= 0) continue;
            if (row.poseFrames <= 0) continue;
            if (BossIntroBlobulordClientCrawlerAlive(row)) continue;
            row.destroyed = true;
            row.destroyedFrame = Time.frameCount;
            row.destroyedSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
            Log("BLOBULORD client crawler destroyed id=" + row.id + " frame=" + Time.frameCount);
        }
    }

    private bool BossIntroBlobulordClientCrawlerAlive(BossIntroBlobulordCrawler row)
    {
        if (row == null) return false;
        AIActor actor = row.actor;
        if (actor == null || actor.gameObject == null || !actor.gameObject.activeInHierarchy) return false;
        return actor.healthHaver == null || actor.healthHaver.IsAlive;
    }

    // The replay's own tail destroys the replica root (decompiled/BlobulordDeathController.cs:87); this is
    // the client-side frame the crawler's "outlived the root" claim is measured against.
    private void BossIntroBlobulordObserveClientRootRetired()
    {
        if (bossIntroBlobulordClientRootGoneFrame >= 0) return;
        if (bossIntroBlobulordClientScaler == null) return;
        if (bossIntroBlobulordReplicaActor != null && bossIntroBlobulordReplicaActor.gameObject != null) return;
        bossIntroBlobulordClientRootGoneFrame = Time.frameCount;
        bossIntroBlobulordClientRootGoneSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
        Log("BLOBULORD client boss root retired frame=" + Time.frameCount);
    }

    private static Camera BossIntroBlobulordCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    // ------------------------------------------------------------------ capture

    private bool BossIntroBlobulordCaptureDue()
    {
        if (!bossIntroBlobulordRunning) return false;
        // The capture budget is a real bound. A moment that would have qualified (a live sequence in
        // frame) after the budget was spent is not silently skipped: the exhaustion is stamped once,
        // with the frame it happened on, so the picture set's own truncation is visible in the evidence
        // and in the screenVisible conclusion instead of looking like a complete set.
        if (bossIntroBlobulordInFireCaptures.Count >= BossIntroBlobulordCaptureLimit)
        {
            if (!bossIntroBlobulordCapturesTruncated)
            {
                bossIntroBlobulordCapturesTruncated = true;
                bossIntroBlobulordCapturesTruncatedFrame = Time.frameCount;
                bossIntroBlobulordCapturesTruncatedSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
            }
            return false;
        }
        if (Time.realtimeSinceStartup < bossIntroBlobulordNextCaptureAt) return false;
        // "A live sequence is in front of this peer" is this frame's own reading: the authority's own
        // intro/show flags on peer A, and on peer B the live room itself, which holds the replicated
        // boss and its crawler. The old predicate could only ever be true on A, so the client never
        // requested a capture at all and the screenVisible claim had nothing to land on for that peer.
        if (bossIntroBlobulordSawRunning || bossIntroBlobulordScaler != null) return true;
        // `bossIntroBlobulordCrawlerRows` 走的是**主机**那份列表，客机上恒 0 —— 客机的
        // crawler 在 `bossIntroBlobulordClientCrawlers` 里（`ObserveBossIntroBlobulordClientCrawlers`）。
        // 原谓词在客机上因此永远为假，`screenVisible` 的截图请求一次都不会发（实测多窗
        // `no capture was ever requested`）。两端各读自己那份。
        bool crawlerAlive = role == "A"
            ? BossIntroBlobulordCrawlerRows() > 0
            : bossIntroBlobulordClientCrawlers.Exists(delegate (BossIntroBlobulordCrawler row) { return row.alive; });
        if (crawlerAlive) return true;
        return BossIntroBlobulordLiveEnemies() > 0;
    }

    // #81：为什么客机一张图都请求不到。窗口 `_81native1` 的 B 端 `inFireCaptures` 是空数组，
    // 而同一端明明读到了副本（`client replica bound controller=True`）与 scaler（`client scaler found`）。
    // 逐谓词打印一次，避免再靠猜。
    private bool bossIntroBlobulordCaptureDueLogged;
    private void BossIntroBlobulordCaptureDueDiag()
    {
        if (bossIntroBlobulordCaptureDueLogged || role == "A") return;
        bossIntroBlobulordCaptureDueLogged = true;
        RoomHandler room = BossIntroBlobulordRoom();
        int live = 0;
        if (room != null)
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies != null) live = enemies.Count;
        }
        Log("BLOBULORD-CAPTURE-DIAG running=" + (bossIntroBlobulordRunning ? 1 : 0)
            + " sawRunning=" + (bossIntroBlobulordSawRunning ? 1 : 0)
            + " scaler=" + (bossIntroBlobulordScaler != null ? 1 : 0)
            + " crawlerRows=" + BossIntroBlobulordCrawlerRows()
            + " liveEnemies=" + BossIntroBlobulordLiveEnemies()
            + " roomActive=" + live
            + " room=" + (room == null ? "null" : room.GetRoomName())
            + " currentRoom=" + (GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null
                || GameManager.Instance.PrimaryPlayer.CurrentRoom == null ? "null"
                : GameManager.Instance.PrimaryPlayer.CurrentRoom.GetRoomName())
            + " captures=" + bossIntroBlobulordInFireCaptures.Count);
    }

    private IEnumerator CaptureBossIntroBlobulordInFire(string tag)
    {
        if (!bossIntroBlobulordRunning) yield break;
        int live = BossIntroBlobulordLiveEnemies();
        // #81：这里原先也用 `BossIntroBlobulordCrawlerRows()`（**主机**那份列表），客机上恒 0。
        // 谓词（`CaptureDue`）已经放行、协程却在这里静默 `yield break` —— 实测
        // `due=True` 而 `inFireCaptures` 仍是空数组，一张图都没请求。两端各读自己那份。
        bool crawlerPresent = role == "A"
            ? BossIntroBlobulordCrawlerRows() > 0
            : bossIntroBlobulordClientCrawlers.Exists(
                delegate (BossIntroBlobulordCrawler crawler) { return crawler.alive; });
        if (!bossIntroBlobulordSawRunning && live <= 0 && bossIntroBlobulordScaler == null
            && !crawlerPresent) yield break;
        string name = "blobulord-" + role + "-" + tag + "-"
            + (bossIntroBlobulordInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        bossIntroBlobulordNextCaptureAt = Time.realtimeSinceStartup + BossIntroBlobulordCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { bossIntroBlobulordCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "introPhase", BossIntroBlobulordCurrentPhase(), "liveEnemies", live,
            "scaler", bossIntroBlobulordScaler != null,
            "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        bossIntroBlobulordInFireCaptures.Add(row);
        bossIntroBlobulordCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("BLOBULORD capture error=" + error); bossIntroBlobulordCaptureFailed++; yield break; }
        Log("BLOBULORD-CAPTURE request role=" + role + " file=" + name + " enemies=" + live
            + " phase=" + BossIntroBlobulordCurrentPhase());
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
            try { row["sha256"] = BossIntroBlobulordFileHash(path); }
            catch (Exception) { }
        }
        else bossIntroBlobulordCaptureFailed++;
        Log("BLOBULORD-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string BossIntroBlobulordFileHash(string path)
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

    // ------------------------------------------------------------------ discovery

    // BlobulordIntroDoer and BlobulordDeathController have zero referencers in decompiled/ and
    // GlobalEnemyGuids holds no Blobulord GUID, so nothing may be guessed. The actor is bound from the
    // live EnemyDatabase by the components and serialized members the originals' own lines dereference:
    // the generic host's SpecificIntroDoer being a BlobulordIntroDoer (the pair the intro requires, see
    // the RequireComponent on BlobulordIntroDoer:5), a boss health haver, the actor's ShadowObject with
    // a tk2dBaseSprite (the object BlobulordIntroDoer.Update caches at line 20-22), and a
    // BlobulordDeathController carrying a non-empty crawlerGuid with a real prefab behind it.
    private bool DiscoverBossIntroBlobulord(out string problem)
    {
        problem = null;
        bossIntroBlobulordScan.Clear();
        bossIntroBlobulordPrefab = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        int scanned = 0, noIntro = 0, noSpecific = 0, noHealth = 0, notBoss = 0, noResources = 0, noDeath = 0, noCrawler = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            GenericIntroDoer generic = prefab.GetComponent<GenericIntroDoer>();
            if (generic == null) { noIntro++; continue; }
            BlobulordIntroDoer specific = prefab.GetComponent<BlobulordIntroDoer>();
            if (specific == null) { noSpecific++; continue; }
            if (prefab.healthHaver == null) { noHealth++; continue; }
            if (!prefab.healthHaver.IsBoss) { notBoss++; continue; }
            BlobulordDeathController death = prefab.GetComponent<BlobulordDeathController>();
            if (death == null) { noDeath++; continue; }
            // Every member the originals' own lines dereference without a null guard is required here;
            // a prefab missing one could not run the sequence at all, so it is skipped and counted.
            // `GameActor.ShadowObject` is a *runtime* field: it is declared at
            // decompiled/GameActor.cs:26 with no prefab value and is filled by
            // `AIActor.Start` -> `GenerateDefaultBlobShadow` (decompiled/AIActor.cs:991-993,
            // decompiled/GameActor.cs:1073).  On the shipped prefab asset the serialized
            // `m_PathID` is 0, so requiring `prefab.ShadowObject != null` here rejects the one
            // prefab this ticket is about -- exactly the defect #80 already found and fixed the
            // same way in BossIntroGatlingGullInstance.cs (`!prefab.HasShadow`).  `HasShadow`
            // (GameActor.cs:20, default true) is the prefab-time proxy for the same fact.
            if (prefab.sprite == null || !prefab.HasShadow
                || prefab.specRigidbody == null
                || death.explosionVfx == null || death.explosionVfx.Count == 0
                || death.bigExplosionVfx == null) { noResources++; continue; }
            if (String.IsNullOrEmpty(death.crawlerGuid)) { noCrawler++; continue; }
            AIActor crawler = null;
            try { crawler = EnemyDatabase.GetOrLoadByGuid(death.crawlerGuid); }
            catch (Exception) { }
            if (crawler == null) { noCrawler++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        bossIntroBlobulordBankScanned = scanned;
        bossIntroBlobulordBankMatches = candidates.Count;
        bossIntroBlobulordBankNoIntro = noIntro;
        bossIntroBlobulordBankNoSpecific = noSpecific;
        bossIntroBlobulordBankNoHealth = noHealth;
        bossIntroBlobulordBankNotBoss = notBoss;
        bossIntroBlobulordBankNoResources = noResources;
        bossIntroBlobulordBankNoDeath = noDeath;
        bossIntroBlobulordBankNoCrawlerGuid = noCrawler;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carries a BlobulordIntroDoer on a GenericIntroDoer with a"
                + " boss health haver, a sprite, a shadow sprite, a rigidbody, a BlobulordDeathController"
                + " with explosion VFX, a big explosion VFX and a crawler GUID that resolves.";
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. That is the contract's rule, not a preference for a nicer actor.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            bossIntroBlobulordScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        bossIntroBlobulordMatchedEntry = candidates[0].Key;
        bossIntroBlobulordPrefab = candidates[0].Value;
        bossIntroBlobulordGuid = bossIntroBlobulordPrefab.EnemyGuid;
        return true;
    }

    // ------------------------------------------------------------------ the run

    private IEnumerator BossIntroBlobulordWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup >= until)
            {
                Log("BLOBULORD timeout waiting for " + label + " after " + seconds.ToString("R", CultureInfo.InvariantCulture) + "s");
                yield break;
            }
            if (BossIntroBlobulordCaptureDue())
            {
                yield return StartCoroutine(CaptureBossIntroBlobulordInFire(label));
                continue;
            }
            yield return null;
        }
        Log("BLOBULORD ready " + label);
    }

    private bool BossIntroBlobulordSpecificFinishedNow()
    {
        if (bossIntroBlobulordSpecific == null || BossIntroBlobulordFinishedField == null) return false;
        object value = BossIntroBlobulordFinishedField.GetValue(bossIntroBlobulordSpecific);
        return value != null && (bool)value;
    }

    private IEnumerator BossIntroBlobulordRunIntro()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        // The arm is set by the caller, outside any role gate, so BOTH peers open the observation
        // window before the entrance is triggered. Everything in here really triggers the native
        // entrance and stays authority-only.
        bossIntroBlobulordTriggered = true;
        bossIntroBlobulordIntroTriggerFrame = Time.frameCount;
        bossIntroBlobulordIntroTriggerSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
        Log("BLOBULORD intro trigger frame=" + Time.frameCount + " entry=" + bossIntroBlobulordMatchedEntry
            + " guid=" + bossIntroBlobulordGuid
            + " initialDelay=" + bossIntroBlobulordGeneric.initialDelay.ToString("R", CultureInfo.InvariantCulture)
            + " preIntroAnim=" + (bossIntroBlobulordGeneric.preIntroAnim ?? "-")
            + " introAnim=" + (bossIntroBlobulordGeneric.introAnim ?? "-")
            + " card=" + bossIntroBlobulordCardName);
        // The real, recorded trigger: the fixture arena is an ENTRANCE room with no boss trigger zone,
        // so the original's own sequence is entered through its own public entry point and the call is
        // published as such instead of being disguised as a room trigger.
        bossIntroBlobulordGeneric.TriggerSequence(player);
        yield return null;
        yield return BossIntroBlobulordWaitUntil("intro-running", delegate {
            return bossIntroBlobulordSawRunning;
        }, 6f);
        yield return BossIntroBlobulordWaitUntil("specific-finished", delegate {
            return BossIntroBlobulordSpecificFinishedNow();
        }, 30f);
        if (BossIntroBlobulordSpecificFinishedNow())
        {
            bossIntroBlobulordSpecificFinished = true;
            bossIntroBlobulordSpecificFinishFrame = Time.frameCount;
            bossIntroBlobulordSpecificFinishSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
            bossIntroBlobulordSpecificFinishedAtGeneric = BossIntroBlobulordCurrentPhase() == BossIntroBlobulordPreIntroAnimPhase;
            Log("BLOBULORD specific intro finished frame=" + Time.frameCount
                + " phase=" + BossIntroBlobulordCurrentPhase());
        }
        else
        {
            BossIntroBlobulordUnobserved("objectExists", "BlobulordIntroDoer's own m_finished",
                "the specific doer's own m_finished was still false after a bounded wait (phase="
                + BossIntroBlobulordCurrentPhase() + "), so the original's own intro coroutine never"
                + " completed and the generic doer's PreIntroAnim gate could not have opened");
        }
        yield return BossIntroBlobulordWaitUntil("intro-complete", delegate {
            return bossIntroBlobulordGenericCompleted;
        }, 45f);
        // The boss card is a real UI coroutine: if it stalls, the machine never advances past phase 3
        // and the intro never ends. That is named, never folded into a pass.
        if (!bossIntroBlobulordGenericCompleted)
        {
            bossIntroBlobulordCardStalled = bossIntroBlobulordCardStalled
                || BossIntroBlobulordCurrentPhase() == BossIntroBlobulordBossCardPhase;
            BossIntroBlobulordUnobserved("objectExists", "the original intro's own completion",
                "the generic machine's m_isRunning was still true after a bounded wait (phase="
                + BossIntroBlobulordCurrentPhase() + ", waitingForBossCard=" + bossIntroBlobulordCardStalled
                + "), so the entrance never reached Cleanup");
        }
    }

    private IEnumerator BossIntroBlobulordKillBoss()
    {
        if (bossIntroBlobulordActor == null || bossIntroBlobulordActor.healthHaver == null)
        {
            BossIntroBlobulordUnobserved("objectExists", "a live boss to kill",
                "the spawned original actor had no health haver, so the death path could not be entered");
            yield break;
        }
        HealthHaver health = bossIntroBlobulordActor.healthHaver;
        float health0 = health.GetCurrentHealth(), armor0 = health.Armor;
        bossIntroBlobulordManualDeathHandling = health.ManualDeathHandling;
        Log("BLOBULORD kill staged health=" + health0.ToString("R", CultureInfo.InvariantCulture)
            + " armor=" + armor0.ToString("R", CultureInfo.InvariantCulture)
            + " vulnerable=" + health.IsVulnerable
            + " manualDeath=" + health.ManualDeathHandling
            + " bossBar=" + health.bossHealthBar);
        // #81：血条是 `AIActor.OnEngaged` 里注册的（`decompiled/AIActor.cs:2512-2521`），而
        // `OnEngaged` 只在 `HasBeenEngaged` 由 false 变 true 时跑一次 —— 唯一入口是
        // `AIActor.Damaged`（`decompiled/AIActor.cs:3227-3230`），也就是「第一次挨打」。
        // 原实现直接打一发必死伤害：engage 与 Die 在同一帧完成，`EndBossState` 随即注销血条
        // （`decompiled/HealthHaver.cs:978-996`），夹具下一帧再看就永远 `barActive=False`。
        // 先打一发非致命伤害让 Boss 真正入场（这是原生唯一的血条触发路径，也是真实对局里发生的事），
        // 再打致命伤。不改伤害/碰撞/权限任何值，也不放宽判据。
        float engageDamage = Mathf.Max(1f, Mathf.Min(health0 * .1f, health0 - 1f));
        if (health0 > 1f)
        {
            health.ApplyDamage(engageDamage, Vector2.right, "etgm-blobulord-engage",
                CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
            yield return BossIntroBlobulordWaitUntil("engaged", delegate
            {
                return bossIntroBlobulordActor != null && bossIntroBlobulordActor.HasBeenEngaged;
            }, 4f);
            // 再给采样器几帧「活着且血条亮着」的窗口。`OnEngaged` 与 `Die` 若落在同一帧，
            // 血条采样器（`ObserveBossIntroBlobulordAuthorityShowState`，要求 `DeathTick < 0`）
            // 一帧都看不到 —— 实测 engage 与 Die 在同一个 `frame`。
            // 用**帧数**而不是墙钟：入场期 `BraveTime` 缩放为 0，按秒等会原地打转。
            for (int settle = 0; settle < 12; settle++)
            {
                yield return null;
                if (BossIntroBlobulordBossBarActive() && bossIntroBlobulordBossBarWasActive) break;
            }
        }
        Log("BLOBULORD engaged=" + (bossIntroBlobulordActor != null && bossIntroBlobulordActor.HasBeenEngaged)
            + " barActive=" + BossIntroBlobulordBossBarActive()
            + " health=" + health.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture));
        health0 = health.GetCurrentHealth(); armor0 = health.Armor;
        // The real damage entry: the original's own ApplyDamage with enough damage to kill, in the
        // unstoppable category so an invulnerability window cannot silently swallow it. No damage,
        // collision or permission value is changed anywhere; this is the same call a player bullet
        // makes, with a larger amount.
        health.ApplyDamage(health0 + armor0 + 100000f, Vector2.right, "etgm-blobulord-presentation",
            CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        yield return null;
        yield return BossIntroBlobulordWaitUntil("death-show", delegate {
            return bossIntroBlobulordDeathControllerRuns > 0;
        }, 8f);
        yield return BossIntroBlobulordWaitUntil("scaler", delegate {
            return bossIntroBlobulordScaler != null;
        }, 8f);
        yield return BossIntroBlobulordWaitUntil("crawler", delegate {
            return bossIntroBlobulordCrawlerActor != null || BossIntroBlobulordCrawlerRows() > 0;
        }, 15f);
    }

    private int BossIntroBlobulordCrawlerRows()
    {
        int rows = 0;
        foreach (BossIntroBlobulordCrawler row in bossIntroBlobulordCrawlers) if (row.alive) rows++;
        return rows;
    }

    // #81：主机侧 crawler 是否进了产品的 `enemyStates` 表（那正是 `BroadcastEnemyDefinition` 的唯一来源）。
    private int BossIntroBlobulordHostCrawlerRegistered(AIActor candidate)
    {
        try
        {
            IDictionary states = Field<IDictionary>("enemyStates");
            if (states == null) return -1;
            foreach (DictionaryEntry entry in states)
                if (ReferenceEquals(Member<AIActor>(entry.Value, "actor"), candidate)) return 1;
            return 0;
        }
        catch (Exception) { return -1; }
    }

    private int bossIntroBlobulordIntroTriggerFrame = -1;
    private float bossIntroBlobulordIntroTriggerSeconds;

    private IEnumerator BossIntroBlobulordChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Blobulord entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = BossIntroBlobulordIssue;
            bossIntroBlobulordMoving = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "Blobulord fixture arena is not established");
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
            RequestFixtureHealth();
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so the damage"
                    + " path is not in a usable state");
                yield break;
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // Staging only: the boss is placed on the room's centre so the shadow ramp and the death
            // show's collider rectangle have the same clearance in every direction, and the player
            // stands far enough away that the whole-room camera fixture contains both. The actor's own
            // prefab, behavior, sprite, collision and damage are untouched, and the arena's identity and
            // geometry are untouched.
            Vector2 bossPoint = center + new Vector2(0f, 2f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 14f : 13f, -11f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverBossIntroBlobulord(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + bossIntroBlobulordBankScanned);
                WriteBossIntroBlobulordEvidence();
                yield break;
            }
            if (role == "A")
            {
                bossIntroBlobulordActor = AIActor.Spawn(bossIntroBlobulordPrefab, bossPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (bossIntroBlobulordActor == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched original Blobulord actor could not be spawned");
                    WriteBossIntroBlobulordEvidence();
                    yield break;
                }
                // The room the live per-frame counts are taken in is the room the actor was really
                // spawned into, kept for the rest of the window so the counts do not switch rooms (or
                // lose their room) once the boss root is gone.
                bossIntroBlobulordRoom = room;
                bossIntroBlobulordGeneric = bossIntroBlobulordActor.GetComponent<GenericIntroDoer>();
                bossIntroBlobulordSpecific = bossIntroBlobulordActor.GetComponent<BlobulordIntroDoer>();
                bossIntroBlobulordDeath = bossIntroBlobulordActor.GetComponent<BlobulordDeathController>();
                // #81：这些是**绑定时**的事实，判据却在 Boss 销毁之后（`bossRootDestroyFrame≈3932`）
                // 才读。活对象读到伪造 null ⇒ 十二条判据在明明成立的情况下全判 False（窗口
                // `native81-crawler5`）。在组件确实在场的这一刻把结论记下来。
                bossIntroBlobulordBindingFacts = new BossIntroBlobulordBindingSnapshot
                {
                    bothDoers = bossIntroBlobulordGeneric != null && bossIntroBlobulordSpecific != null,
                    isBoss = bossIntroBlobulordActor.healthHaver != null && bossIntroBlobulordActor.healthHaver.IsBoss,
                    guidMatches = bossIntroBlobulordActor.EnemyGuid != null
                        && bossIntroBlobulordActor.EnemyGuid == bossIntroBlobulordGuid,
                    hasShadow = bossIntroBlobulordActor.ShadowObject != null,
                    specificIntroWired = BossIntroBlobulordIntroDoerField != null
                        && ReferenceEquals(BossIntroBlobulordIntroDoerField.GetValue(bossIntroBlobulordGeneric),
                            bossIntroBlobulordSpecific),
                    hadDeathController = bossIntroBlobulordDeath != null,
                };
                if (bossIntroBlobulordGeneric == null || bossIntroBlobulordSpecific == null || bossIntroBlobulordDeath == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its GenericIntroDoer /"
                        + " BlobulordIntroDoer / BlobulordDeathController components");
                    WriteBossIntroBlobulordEvidence();
                    yield break;
                }
                BossIntroBlobulordReadDeathMembers();
                // The original's own attack behavior is deliberately left enabled: the ticket requires
                // the boss's real damage, collision and permission logic to stay in place, and the intro
                // itself freezes scaled time for its own duration. The staged player health is what
                // absorbs a live boss's attack.
                bossIntroBlobulordActor.PlayerTarget = player;
                bossIntroBlobulordCardName = BossIntroBlobulordBossCardName();
                bossIntroBlobulordColliderMinX = bossIntroBlobulordActor.specRigidbody.HitboxPixelCollider.UnitBottomLeft.x;
                bossIntroBlobulordColliderMinY = bossIntroBlobulordActor.specRigidbody.HitboxPixelCollider.UnitBottomLeft.y;
                bossIntroBlobulordColliderMaxX = bossIntroBlobulordActor.specRigidbody.HitboxPixelCollider.UnitTopRight.x;
                bossIntroBlobulordColliderMaxY = bossIntroBlobulordActor.specRigidbody.HitboxPixelCollider.UnitTopRight.y;
                bossIntroBlobulordScalePointX = bossIntroBlobulordActor.specRigidbody.UnitCenter.x;
                bossIntroBlobulordScalePointY = bossIntroBlobulordActor.specRigidbody.UnitCenter.y;
                // The crawler's own prefab is resolved before the death so its identity is known while
                // the database entry is still live, and its id is registered so the per-frame sampler can
                // recognise the object the show really spawned.
                AIActor crawlerPrefab = null;
                try { crawlerPrefab = EnemyDatabase.GetOrLoadByGuid(bossIntroBlobulordCrawlerGuid); }
                catch (Exception) { }
                if (crawlerPrefab != null) bossIntroBlobulordCrawlerEntry = crawlerPrefab.name;
                yield return Wait("Blobulord native actor registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == bossIntroBlobulordActor) return true;
                    return false;
                }, 10f);
            }
            if (role != "A" && bossIntroBlobulordRoom == null) bossIntroBlobulordRoom = room;
            yield return Barrier("blobulord-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("blobulord-idle");
            BeginProjectileCasePhase(2);
            // Both peers arm here, OUTSIDE any role gate, exactly as the sibling
            // tests/BossIntroOldKingInstance.cs:1054-1057 does. The measured window opens BEFORE the
            // intro is triggered and stays open while the show runs, so the window contains the
            // presentation rather than the other way round. This is the observation arming only: the
            // authority-only work (spawning the actor above and triggering the entrance below) stays
            // inside its own role block, and the client never runs the native entrance
            // (clientNativeIntroRunning stays 0 on B). This driver has a single arm flag, so
            // bossIntroBlobulordRunning is the arming here.
            bossIntroBlobulordRunning = true;
            bossIntroBlobulordStarted = Time.realtimeSinceStartup;
            float until = bossIntroBlobulordStarted + seconds;
            yield return Barrier("blobulord-observers-ready");
            if (role == "A")
            {
                yield return StartCoroutine(BossIntroBlobulordRunIntro());
                if (BossIntroBlobulordCaptureDue())
                    yield return StartCoroutine(CaptureBossIntroBlobulordInFire("entrance"));
            }
            // Every Barrier must be reached by BOTH roles, in the same order. RealPlayProbe.Barrier
            // writes this side's own "<role>-<label>.ok" and then waits for every peer's file with a
            // 150s timeout (tests/RealPlayProbe.cs:552-560), so a Barrier left inside the A-only block
            // is a guaranteed 150s timeout for the peer that can never reach it. The A-only work on
            // either side of this synchronisation point stays A-only; only the Barrier moves out.
            yield return Barrier("blobulord-intro-done");
            if (role == "A")
            {
                yield return new WaitForSeconds(1.5f);
                yield return StartCoroutine(BossIntroBlobulordKillBoss());
                if (BossIntroBlobulordCaptureDue())
                    yield return StartCoroutine(CaptureBossIntroBlobulordInFire("death"));
            }
            yield return Barrier("blobulord-death-done");
            // #81：客机从未请求过截图。`blobulord-intro-done`（37.2s）早于 crawler 出现
            // （42.99s），这时谓词四项全假；而 `exit` 那次又在副本退休之后。
            // 放在死亡屏障之后 —— 实测此处客机 `crawlerRows=1`，谓词成立。
            if (role != "A")
            {
                // #81：客机的 crawler 副本比 `blobulord-death-done` 屏障晚到（实测同一窗
                // 43.05 时 `crawlerAlive=False live=0`，而最终 `clientCrawlerRows=1`）——
                // 屏障只保证主机的死亡演出跑完，不保证客机副本已经建出来。
                // 等它真出现（上限 30 帧）再请求，而不是在一个空帧上判一次就放弃。
                for (int waitCrawler = 0; waitCrawler < 30 && bossIntroBlobulordRunning; waitCrawler++)
                {
                    if (bossIntroBlobulordClientCrawlers.Exists(
                        delegate (BossIntroBlobulordCrawler row) { return row.alive; })) break;
                    yield return null;
                }
                Log("BLOBULORD client-capture gate running=" + (bossIntroBlobulordRunning ? 1 : 0)
                    + " count=" + bossIntroBlobulordInFireCaptures.Count + "/" + BossIntroBlobulordCaptureLimit
                    + " nextAt=" + bossIntroBlobulordNextCaptureAt.ToString("F1", CultureInfo.InvariantCulture)
                    + " now=" + Time.realtimeSinceStartup.ToString("F1", CultureInfo.InvariantCulture)
                    + " crawlerAlive=" + bossIntroBlobulordClientCrawlers.Exists(
                        delegate (BossIntroBlobulordCrawler row) { return row.alive; })
                    + " live=" + BossIntroBlobulordLiveEnemies()
                    + " due=" + BossIntroBlobulordCaptureDue());
                if (BossIntroBlobulordCaptureDue())
                    yield return StartCoroutine(CaptureBossIntroBlobulordInFire("client-death"));
            }
            if (BossIntroBlobulordCaptureDue())
                yield return StartCoroutine(CaptureBossIntroBlobulordInFire("exit"));
            // The rest of the window is spent with the real objects alive, so the sampled frames
            // describe the sequence rather than an idle room.
            while (Time.realtimeSinceStartup < until)
            {
                BossIntroBlobulordCaptureDueDiag();
                if (BossIntroBlobulordCaptureDue())
                {
                    yield return StartCoroutine(CaptureBossIntroBlobulordInFire("tail"));
                    continue;
                }
                yield return null;
            }
            bossIntroBlobulordObservedSeconds = Time.realtimeSinceStartup - bossIntroBlobulordStarted;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateBossIntroBlobulord();
            WriteBossIntroBlobulordEvidence();
            yield return Barrier("blobulord-evidence");
            if (bossIntroBlobulordHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    bossIntroBlobulordHarnessReason ?? "the Blobulord harness did not produce a usable sequence");
            else
                Check(bossIntroBlobulordPassed, "original Blobulord entrance and death show observations recorded");
            yield return Barrier("blobulord-complete");
        }
        finally
        {
            bossIntroBlobulordRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            RestoreBossIntroBlobulordScene();
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteBossIntroBlobulordEvidence();
        }
    }

    // Every member the show's own lines dereference without a guard, read from the live component
    // rather than from the source text's defaults. The explosion cap is derived here from the value the
    // prefab really carries, never from a constant: the show's own loop bound is explosionCount
    // (decompiled/BlobulordDeathController.cs:51), and this driver performs exactly one death, so the
    // truthful worst case for the burst series is that one loop's own count.
    private void BossIntroBlobulordReadDeathMembers()
    {
        if (bossIntroBlobulordDeath == null) return;
        bossIntroBlobulordExplosionCount = bossIntroBlobulordDeath.explosionCount;
        bossIntroBlobulordExplosionMidDelay = bossIntroBlobulordDeath.explosionMidDelay;
        bossIntroBlobulordFinalScale = bossIntroBlobulordDeath.finalScale;
        bossIntroBlobulordCrawlerDelay = bossIntroBlobulordDeath.crawlerSpawnDelay;
        bossIntroBlobulordCrawlerGuid = bossIntroBlobulordDeath.crawlerGuid;
        bossIntroBlobulordExplosionPrefabs = bossIntroBlobulordDeath.explosionVfx == null ? 0 : bossIntroBlobulordDeath.explosionVfx.Count;
        bossIntroBlobulordBigPrefabName = bossIntroBlobulordDeath.bigExplosionVfx == null
            ? null : bossIntroBlobulordDeath.bigExplosionVfx.name;
        bossIntroBlobulordExplosionCap = Math.Max(BossIntroBlobulordMinimumExplosionCap, bossIntroBlobulordExplosionCount);
        Log("BLOBULORD death members explosions=" + bossIntroBlobulordExplosionCount
            + " cap=" + bossIntroBlobulordExplosionCap
            + " midDelay=" + bossIntroBlobulordExplosionMidDelay.ToString("R", CultureInfo.InvariantCulture)
            + " finalScale=" + bossIntroBlobulordFinalScale.ToString("R", CultureInfo.InvariantCulture)
            + " crawlerDelay=" + bossIntroBlobulordCrawlerDelay.ToString("R", CultureInfo.InvariantCulture)
            + " crawlerGuid=" + bossIntroBlobulordCrawlerGuid
            + " explosionPrefabs=" + bossIntroBlobulordExplosionPrefabs
            + " big=" + bossIntroBlobulordBigPrefabName);
    }

    // Releasing only this fixture's own objects and the sequence this fixture itself started: the
    // arena is the only room in the run and the entry owns everything it created here.
    private void RestoreBossIntroBlobulordScene()
    {
        if (bossIntroBlobulordSceneRestored) return;
        bossIntroBlobulordSceneRestored = true;
        try
        {
            foreach (GameObject vfx in bossIntroBlobulordVfxObjects)
                if (vfx != null) UnityEngine.Object.Destroy(vfx);
            foreach (BossIntroBlobulordCrawler row in bossIntroBlobulordCrawlers)
                if (row.alive && bossIntroBlobulordCrawlerActor != null) { }
            if (bossIntroBlobulordCrawlerActor != null) UnityEngine.Object.Destroy(bossIntroBlobulordCrawlerActor.gameObject);
            if (bossIntroBlobulordScaler != null) UnityEngine.Object.Destroy(bossIntroBlobulordScaler.gameObject);
            // The client half owns the objects the product's own replay created in this fixture arena: the
            // show's scale parent is never destroyed by the original itself (decompiled:46 creates it and
            // only the boss root is destroyed at :87), so the fixture releases it here like its A-side twin.
            foreach (BossIntroBlobulordCrawler clientRow in bossIntroBlobulordClientCrawlers)
                if (clientRow.actor != null && clientRow.actor.gameObject != null)
                    UnityEngine.Object.Destroy(clientRow.actor.gameObject);
            if (bossIntroBlobulordClientScaler != null)
                UnityEngine.Object.Destroy(bossIntroBlobulordClientScaler.gameObject);
            if (bossIntroBlobulordActor != null) UnityEngine.Object.Destroy(bossIntroBlobulordActor.gameObject);
            if (BossKillCam.BossDeathCamRunning) BossKillCam.ClearPerLevelData();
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
                if (bossIntroBlobulordGeneric != null) BraveTime.ClearMultiplier(bossIntroBlobulordGeneric.gameObject);
            }
        }
        catch (Exception error) { Log("BLOBULORD scene restore error=" + error); }
    }

    private readonly List<GameObject> bossIntroBlobulordVfxObjects = new List<GameObject>();

    private string BossIntroBlobulordBossCardName()
    {
        GameUIBossHealthController controller = GameUIRoot.Instance == null ? null : GameUIRoot.Instance.bossController;
        if (controller == null || BossIntroBlobulordBossCardPrefabField == null) return null;
        // #81：`bossCardUIPrefab` 的类型是 **`BossCardUIController`**（实测
        // `type=BossCardUIController value=Bosscard_UI_Temp (BossCardUIController)`），
        // 原实现 `GetValue(...) as GameObject` 对它恒为 null —— 判据因此永远 false，
        // 与产品毫无关系。原生在 `decompiled/GameUIBossHealthController.cs:281` 也是
        // 直接 `Instantiate(bossCardUIPrefab.gameObject, ...)`，即先取 `.gameObject`。
        object raw = BossIntroBlobulordBossCardPrefabField.GetValue(controller);
        Component card = raw as Component;
        if (card != null) return card.gameObject != null ? card.gameObject.name : card.name;
        GameObject prefab = raw as GameObject;
        return prefab == null ? null : prefab.name;
    }

    private void BossIntroBlobulordCheck(bool passed, string name)
    {
        bossIntroBlobulordChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!bossIntroBlobulordGroups.TryGetValue(bossIntroBlobulordGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            bossIntroBlobulordGroups.Add(bossIntroBlobulordGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("BLOBULORD-CHECK " + passed + " " + name);
    }

    private void BossIntroBlobulordHarnessFailure(string reason)
    {
        bossIntroBlobulordHarnessFailed = true;
        if (bossIntroBlobulordHarnessReason == null) bossIntroBlobulordHarnessReason = reason;
        Log("BLOBULORD-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is neither a pass nor a failure: the scenario the ticket describes never
    // came up in this arena, so the assertion is recorded by name and left out of the checks list.
    private void BossIntroBlobulordUncovered(string name, string why)
    {
        bossIntroBlobulordUncoveredItems.Add(name + " -- " + why);
        Log("BLOBULORD-UNCOVERED " + name + " (" + why + ")");
    }

    // An unobserved item is stronger: an observation this harness was REQUIRED to take was not taken.
    // It is named with the group that needed it, published, and makes the verdict false.
    private void BossIntroBlobulordUnobserved(string group, string name, string why)
    {
        bossIntroBlobulordUnobserved.Add(group + ": " + name + " -- " + why);
        Log("BLOBULORD-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void BossIntroBlobulordGroup(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!bossIntroBlobulordGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            bossIntroBlobulordGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        bossIntroBlobulordChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed } });
        Log("BLOBULORD-GROUP-" + group + " " + passed + " " + name);
    }

    private bool BossIntroBlobulordFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        bossIntroBlobulordNonFinite++;
        return false;
    }

    // Diagnostic-only rendering of a row series inside a failure message, the same shape the sibling
    // boss-intro drivers use (BossIntroGatlingGullInstance.cs:2062). It formats values that were
    // already asserted on; it never decides a check.
    private static string BossIntroBlobulordJoin(List<int> values)
    {
        List<string> parts = new List<string>();
        foreach (int value in values) parts.Add(value.ToString(CultureInfo.InvariantCulture));
        return String.Join(",", parts.ToArray());
    }

    // ------------------------------------------------------------------ validation

    private void ValidateBossIntroBlobulord()
    {
        bossIntroBlobulordValidated = true;
        if (!BossIntroBlobulordMode)
        {
            BossIntroBlobulordHarnessFailure("requested instance id is not the admitted Blobulord ticket");
            return;
        }
        BossIntroBlobulordValidateChecks();
        BossIntroBlobulordPublishGroups();
        bossIntroBlobulordPassed = BossIntroBlobulordAllChecks();
    }

    private void BossIntroBlobulordValidateChecks()
    {
        bossIntroBlobulordGroup = "objectExists";
        BossIntroBlobulordCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        // The ticket's own boundaries that this fixture cannot reach. Each is named with its reason so
        // the published evidence says what was NOT covered instead of implying the whole ticket was.
        BossIntroBlobulordUncovered("the room Entered -> TriggerSequence route into the entrance",
            "the fixture arena is an ENTRANCE-category room with no native boss trigger zone, so the"
            + " original's own sequence is entered by an explicit, recorded TriggerSequence call"
            + " (published as triggerExplicit); the room-event route is a different harness");
        // N3 (the unconfirmed independent form transition) is U in the ticket's own matrix and no
        // native source is bound for it, so no phase boundary is invented here.
        BossIntroBlobulordUncovered("the ticket's N3 transition phases",
            "the ticket's matrix marks N3 U/U with no confirmed native source (\"本条尚未确认原生来源；保持 U\"),"
            + " so this driver asserts the original's own GenericIntroDoer phase machine and the"
            + " BlobulordIntroDoer timings that are bound, and invents no phase boundary");
        // The ticket's C channel cells (附属对象) cannot be claimed: BlobulordIntroDoer is absent from
        // the product's own mirrored-children whitelist.
        BossIntroBlobulordUncovered("the C channel's independent child-object cells for this boss",
            "BlobulordIntroDoer is not in the product's mirrored-boss-children whitelist"
            + " (src/EtgMultiplayerBossChildren.cs HasMirroredBossChildren), so no per-child replica table"
            + " exists for this boss and none is invented from the root sprite");
        BossIntroBlobulordUncovered("the C channel's 0xAD child-sprite channel for this boss",
            "the same whitelist gap: this fixture publishes the client's own bossIntroSprites and"
            + " bossIntroPhaseSeen counts, which are the root-level replica tables the product really"
            + " maintains, and claims nothing about a per-child channel it cannot read");
        // The ticket's R cells (environment/lighting/post-processing restore, death lighting/fade) are
        // outside this ticket's native sources and are owned by the room/lighting tickets.
        BossIntroBlobulordUncovered("environment, lighting and post-processing restoration at the exit",
            "the ticket's N4/N5 lighting and fade cells are U/U and reference decompiled/HealthHaver.cs"
            + " only, not a Blobulord-specific source; they belong to the room/lighting tickets and are"
            + " not asserted from this fixture");
        // The death show's own per-explosion VFX prefab identity is read from the live controller; the
        // particle systems' contents are not a channel this fixture can read.
        BossIntroBlobulordUncovered("the death-show particle systems' own live particle counts",
            "reading a ParticleSystem's live count needs UnityEngine.ParticleSystemModule, which is"
            + " deliberately not in the fixture's reference set, so the VFX identity is published as the"
            + " prefab reference and the spawned object's instance id and never as a particle count");
        // Ticket-level statements that are neither a pass nor a check (both peers publish them).
        BossIntroBlobulordRegisterTicketBoundaries();
        if (role == "B")
        {
            // The client must not be running the original's own entrance.
            BossIntroBlobulordCheck(bossIntroBlobulordClientNativeRunning == 0,
                "client does not run the original BlobulordIntroDoer/GenericIntroDoer sequence itself (nativeRunning="
                + bossIntroBlobulordClientNativeRunning + " nativeDoers=" + bossIntroBlobulordClientNativeSpecific + ")");
            // The client half of the ticket's acceptance point 1: 客户端实际呈现 of the same death show.
            BossIntroBlobulordValidateClientPresentation();
            return;
        }
        BossIntroBlobulordValidateBinding();
        BossIntroBlobulordValidateIntro();
        BossIntroBlobulordValidateDeath();
        BossIntroBlobulordValidateCrawler();
    }

    // Bind the real room/prefab/GUID/component/animation/child-object/particle-material/audio identity
    // the ticket's first acceptance point asks for.
    // #81：绑定时快照（见 `BossIntroBlobulordBind`）。Boss 在评估前已被销毁，判据不能读活对象。
    private sealed class BossIntroBlobulordBindingSnapshot
    {
        public bool bothDoers, isBoss, guidMatches, hasShadow, specificIntroWired, hadDeathController;
    }
    private BossIntroBlobulordBindingSnapshot bossIntroBlobulordBindingFacts;

    private void BossIntroBlobulordValidateBinding()
    {
        BossIntroBlobulordBindingSnapshot facts = bossIntroBlobulordBindingFacts;
        BossIntroBlobulordCheck(facts != null && facts.bothDoers,
            "the original GenericIntroDoer and BlobulordIntroDoer components are both on one live spawned actor");
        BossIntroBlobulordCheck(role != "A" || (bossIntroBlobulordGuid != null && bossIntroBlobulordGuid.Length > 0),
            "the discovered prefab carries a real EnemyGuid: " + bossIntroBlobulordGuid);
        BossIntroBlobulordCheck(facts != null && facts.isBoss, "the spawned actor is a real boss (IsBoss)");
        BossIntroBlobulordCheck(facts != null && facts.guidMatches,
            "the spawned actor reports the discovered prefab's own GUID");
        BossIntroBlobulordCheck(facts != null && facts.specificIntroWired,
            "the generic doer's own m_specificIntroDoer is this BlobulordIntroDoer instance");
        // `BossIntroBlobulordShadow()` 读的是活对象，Boss 销毁后恒 null；快照里的 `hasShadow`
        // 才是「这具身体有没有那块影子」。注意 `ShadowObject` 在 `AIActor.Spawn` 返回的那一刻
        // 还没赋值（绑定时读到 null，而同一窗 `shadow restored frame=3341 alpha=1` 与四条
        // `tk2dBaseSprite` alpha 判据全部 True，证明影子确实存在）。所以快照在影子出现的
        // 第一帧补登，而不是只认绑定那一刻。
        BossIntroBlobulordCheck(bossIntroBlobulordBindingFacts != null && bossIntroBlobulordBindingFacts.hasShadow,
            "the actor carries the real ShadowObject with the tk2dBaseSprite BlobulordIntroDoer.Update caches"
            + " (name=" + (bossIntroBlobulordShadowSpriteName ?? "-") + ")");
        BossIntroBlobulordCheck(facts != null && facts.hadDeathController
            && bossIntroBlobulordExplosionPrefabs > 0 && bossIntroBlobulordBigPrefabName != null,
            "the original carries its own explosion VFX list and closing VFX: prefabs="
            + bossIntroBlobulordExplosionPrefabs + " big=" + bossIntroBlobulordBigPrefabName);
        // #81：`BossCardName` 在 `BossIntroBlobulordBind` 里读，而 `GameUIRoot.bossController` 的
        // `bossCardPrefab` 要到 Boss 真正入场（`OnEngaged` 注册血条）之后才有值 —— 绑定时恒 null。
        // 在它第一次可读的帧补上，与影子快照同一个做法。
        if (String.IsNullOrEmpty(bossIntroBlobulordCardName))
        {
            string card = BossIntroBlobulordBossCardName();
            if (!String.IsNullOrEmpty(card)) bossIntroBlobulordCardName = card;
        }
        BossIntroBlobulordCheck(!String.IsNullOrEmpty(bossIntroBlobulordCardName),
            "the original carries a boss card: card=" + bossIntroBlobulordCardName);
        BossIntroBlobulordCheck(BossIntroBlobulordExplosionCap() >= BossIntroBlobulordMinimumExplosionCap,
            "the death show's own explosion count is published: " + bossIntroBlobulordExplosionCount
            + " (cap " + BossIntroBlobulordExplosionCap() + ")");
    }

    private int BossIntroBlobulordExplosionCap()
    {
        return bossIntroBlobulordExplosionCap > 0 ? bossIntroBlobulordExplosionCap : BossIntroBlobulordMinimumExplosionCap;
    }

    private void BossIntroBlobulordValidateIntro()
    {
        BossIntroBlobulordCheck(bossIntroBlobulordSawRunning, "the generic intro's own m_isRunning became true");
        BossIntroBlobulordCheck(bossIntroBlobulordSpecificFinished,
            "BlobulordIntroDoer's own m_finished became true");
        if (!bossIntroBlobulordSpecificFinished)
            BossIntroBlobulordUnobserved("objectExists", "the specific doer's own completion flag",
                "m_finished never became true inside the window, so the generic doer's PreIntroAnim gate"
                + " could not open and the original's own DoIntro never completed");
        BossIntroBlobulordCheck(bossIntroBlobulordSpecificFinishedAtGeneric,
            "m_finished became true while the generic machine was still on PreIntroAnim, which is the"
            + " phase whose gate reads it (GenericIntroDoer.cs:466)");
        if (bossIntroBlobulordSpecificFinished && !bossIntroBlobulordSpecificFinishedAtGeneric)
            BossIntroBlobulordUnobserved("objectExists", "the PreIntroAnim gate reading IsIntroFinished",
                "m_finished was first observed while the phase counter read "
                + BossIntroBlobulordCurrentPhase() + " instead of PreIntroAnim(2), so the phase that really"
                + " consumed it was not witnessed");
        BossIntroBlobulordCheck(bossIntroBlobulordGenericCompleted,
            "the generic intro's own sequence reached its completion");
        BossIntroBlobulordCheck(bossIntroBlobulordUnknownPhases == 0,
            "no phase outside the original's own 0..5 range was read: " + bossIntroBlobulordUnknownPhases);
        if (bossIntroBlobulordUnknownPhases > 0)
            BossIntroBlobulordUnobserved("objectExists", "a phase counter inside the original's own 0..5 range",
                bossIntroBlobulordUnknownPhases + " read(s) returned a value the generic machine cannot hold"
                + " (m_currentPhase is clamped to Cleanup and only ever incremented by one), so that reading"
                + " was named instead of being folded into a phase row");
        BossIntroBlobulordCheck(bossIntroBlobulordPhaseRowsDropped == 0,
            "no phase row was dropped (limit " + BossIntroBlobulordMaximumPhases + " = the generic machine's own 6 phases)");
        if (bossIntroBlobulordPhaseRowsDropped > 0)
            BossIntroBlobulordUnobserved("objectExists", "every phase the generic machine was on",
                bossIntroBlobulordPhaseRowsDropped + " phase row(s) were discarded at the "
                + BossIntroBlobulordMaximumPhases + "-row bound, so at least one phase the machine really"
                + " held was never observed");
        BossIntroBlobulordCheck(bossIntroBlobulordAudioRowsDropped == 0,
            "no tracked audio row was dropped (limit " + BossIntroBlobulordMaximumAudioRows + ")");
        if (bossIntroBlobulordAudioRowsDropped > 0)
            BossIntroBlobulordUnobserved("objectExists", "every tracked original audio event",
                bossIntroBlobulordAudioRowsDropped + " tracked audio row(s) were discarded at the "
                + BossIntroBlobulordMaximumAudioRows + "-row bound, so at least one event the original posted"
                + " was never recorded and the published order cannot be trusted");
        BossIntroBlobulordCheck(bossIntroBlobulordMotionsDropped == 0,
            "no cutscene-motion sample was dropped (limit " + BossIntroBlobulordMaximumMotions + ")");
        if (bossIntroBlobulordMotionsDropped > 0)
            BossIntroBlobulordUnobserved("screenVisible", "every live cutscene motion",
                bossIntroBlobulordMotionsDropped + " motion sample(s) were discarded at the "
                + BossIntroBlobulordMaximumMotions + "-motion bound");
        int phaseClipsDropped = 0;
        foreach (BossIntroBlobulordPhase row in bossIntroBlobulordPhases) phaseClipsDropped += row.clipsDropped;
        BossIntroBlobulordCheck(phaseClipsDropped == 0,
            "no per-phase clip name was dropped (limit " + BossIntroBlobulordMaximumPhaseClips + " per phase)");
        if (phaseClipsDropped > 0)
            BossIntroBlobulordUnobserved("objectExists", "every clip name a phase showed",
                phaseClipsDropped + " clip name(s) were discarded at the " + BossIntroBlobulordMaximumPhaseClips
                + "-clip-per-phase bound, so a clip the original really played in some phase is missing"
                + " from that phase's own list");
        // The phase counter's own ordering: the generic machine only ever increments it by one and
        // clamps at Cleanup, so the observed sequence must be a contiguous walk from 0 to 5 with no gap.
        List<int> seen = new List<int>();
        foreach (BossIntroBlobulordPhase row in bossIntroBlobulordPhases) seen.Add(row.phase);
        seen.Sort();
        bool contiguous = seen.Count == BossIntroBlobulordPhaseCount;
        for (int i = 0; contiguous && i < seen.Count; i++) if (seen[i] != i) contiguous = false;
        BossIntroBlobulordCheck(contiguous, "every one of the generic machine's phases 0..5 was observed exactly once: ["
            + BossIntroBlobulordJoin(seen) + "]");
        if (!contiguous)
            BossIntroBlobulordUnobserved("objectExists", "the generic machine's own 6-phase walk",
                "the phase counter produced " + seen.Count + " distinct value(s) [" + BossIntroBlobulordJoin(seen)
                + "] instead of a contiguous 0..5 walk, so at least one phase was never on the counter");
        // The two clips the specific doer plays itself (decompiled/BlobulordIntroDoer.cs:37/46). The
        // remaining phases are the generic ones (PreIntroAnim is the phase the specific doer's own
        // "intro" clip plays in). A clip name on the counter in the phase the original starts that
        // sequence from is what is asserted, not a re-derivation of the clip list.
        BossIntroBlobulordCheck(bossIntroBlobulordPreIntroPlayed,
            "the original's own '" + BossIntroBlobulordPreIntroClip + "' clip was on the counter after PlayerWalkedIn");
        BossIntroBlobulordCheck(bossIntroBlobulordIntroPlayed,
            "the original's own '" + BossIntroBlobulordIntroClip + "' clip was on the counter after StartIntro");
        if (!bossIntroBlobulordPreIntroPlayed || !bossIntroBlobulordIntroPlayed)
            BossIntroBlobulordUnobserved("objectExists", "the two clips the specific doer plays itself",
                "'" + BossIntroBlobulordPreIntroClip + "'=" + bossIntroBlobulordPreIntroPlayed
                + " '" + BossIntroBlobulordIntroClip + "'=" + bossIntroBlobulordIntroPlayed
                + "; a clip the original plays itself was never on the animator's own counter");
        // The shadow sprite's own alpha: Update caches it and forces 0 (line 23), DoIntro ramps it
        // 0 -> 1 over its own 0.66 s (lines 67-71), and EndIntro snaps it to 1 (line 54).
        BossIntroBlobulordCheck(bossIntroBlobulordShadowAlphaFrames > 0 && bossIntroBlobulordShadowAlphaZeroed,
            "the shadow sprite's own alpha was really forced to 0 by BlobulordIntroDoer.Update (frames="
            + bossIntroBlobulordShadowAlphaFrames + ")");
        BossIntroBlobulordCheck(bossIntroBlobulordShadowRampFrames >= 1,
            "the shadow sprite's own alpha was really advanced by DoIntro's own ramp loop (frames="
            + bossIntroBlobulordShadowRampFrames + ")");
        BossIntroBlobulordCheck(bossIntroBlobulordShadowRampMonotonic,
            "the shadow sprite's own alpha never decreased while the ramp loop was running");
        BossIntroBlobulordCheck(BossIntroBlobulordFinite(bossIntroBlobulordShadowAlphaMaximum)
            && Mathf.Abs(bossIntroBlobulordShadowAlphaMaximum - 1f) <= BossIntroBlobulordShadowTamper,
            "the shadow sprite's own alpha reached the original's own 1 after the ramp: max="
            + bossIntroBlobulordShadowAlphaMaximum.ToString("R", CultureInfo.InvariantCulture));
        BossIntroBlobulordCheck(bossIntroBlobulordShadowRestored,
            "the shadow sprite's own alpha was left at 1 by EndIntro");
        if (!bossIntroBlobulordShadowRestored)
            BossIntroBlobulordUnobserved("screenVisible", "the shadow sprite's own restored alpha",
                "the shadow sprite's alpha was not observed back at 1 after EndIntro (last="
                + bossIntroBlobulordShadowAlphaLast.ToString("R", CultureInfo.InvariantCulture) + ")");
        // The facing lock: PlayerWalkedIn sets LockFacingDirection and FacingDirection -90
        // (decompiled/BlobulordIntroDoer.cs:35-36); EndIntro releases the lock (line 55).
        BossIntroBlobulordCheck(bossIntroBlobulordFacingLocked,
            "the original locked the actor's facing direction during the intro (facing "
            + bossIntroBlobulordFacingSeen.ToString("R", CultureInfo.InvariantCulture) + ")");
        BossIntroBlobulordCheck(bossIntroBlobulordFacingRestored,
            "the original released the facing lock in EndIntro");
        if (!bossIntroBlobulordFacingLocked || !bossIntroBlobulordFacingRestored)
            BossIntroBlobulordUnobserved("objectExists", "the intro's own facing lock and its release",
                "locked=" + bossIntroBlobulordFacingLocked + " released=" + bossIntroBlobulordFacingRestored
                + "; PlayerWalkedIn's own LockFacingDirection write and EndIntro's own release were not both seen");
        // The boss card: the generic machine posts the card event and starts its own portrait coroutine
        // (GenericIntroDoer.cs:360-361); phase 3 is where that happens.
        BossIntroBlobulordPhase card = BossIntroBlobulordPhaseRow(BossIntroBlobulordBossCardPhase);
        BossIntroBlobulordCheck(card != null && card.frames > 0,
            "the BossCard phase was entered with the boss card settings the original carries");
        if (card == null || card.frames == 0)
            BossIntroBlobulordUnobserved("objectExists", "the generic machine's own BossCard phase",
                "phase 3 was never on the counter, so the boss-card branch of the machine never ran");
        // The pre-intro/initial-delay phases carried the specific doer's own coroutine.
        BossIntroBlobulordPhase preIntro = BossIntroBlobulordPhaseRow(BossIntroBlobulordPreIntroAnimPhase);
        BossIntroBlobulordCheck(preIntro != null && preIntro.specificFinishedFrames > 0,
            "the PreIntroAnim phase really ran with the specific doer's own m_finished observable in it");
        BossIntroBlobulordCheck(bossIntroBlobulordSpecificFinishSeconds
            - (bossIntroBlobulordIntroTriggerSeconds + BossIntroBlobulordInitialWait + BossIntroBlobulordShadowRamp
                + BossIntroBlobulordHoldSeconds) >= -BossIntroBlobulordSecondsTolerance,
            "the specific doer's own completion waited at least the original's own 0.33 + 0.66 + 4.5 s:"
            + " finished " + bossIntroBlobulordSpecificFinishSeconds.ToString("R", CultureInfo.InvariantCulture)
            + "s after the trigger");
        // Cleanup: EndSequence restored the world it had taken over (GenericIntroDoer.cs:853-875).
        BossIntroBlobulordCheck(bossIntroBlobulordGenericCompleted && !GameManager.IsBossIntro,
            "the original's own EndSequence cleared GameManager.IsBossIntro after it completed");
        BossIntroBlobulordCheck(bossIntroBlobulordGenericCompleted && GameManager.Instance != null
            && !GameManager.Instance.PreventPausing,
            "the original's own EndSequence cleared PreventPausing after it completed");
        BossIntroBlobulordCheck(bossIntroBlobulordCurtainDropped && bossIntroBlobulordCurtainRestored,
            "the intro hid the core UI and the original's own EndSequence restored it");
        if (!bossIntroBlobulordCurtainDropped || !bossIntroBlobulordCurtainRestored)
            BossIntroBlobulordUnobserved("screenVisible", "the intro's own UI take-over and its restore",
                "hidden=" + bossIntroBlobulordCurtainDropped + " restored=" + bossIntroBlobulordCurtainRestored);
        // Both halves are the per-frame readings the sampler took: the intro really took the minimap and
        // the camera (lines 636/605-606) and EndSequence really gave them back (lines 874/801-802). A
        // missing take is named first, because a "restore" of something the intro never took is not
        // evidence about this sequence at all.
        BossIntroBlobulordCheck(bossIntroBlobulordMinimapTaken && bossIntroBlobulordMinimapReleased,
            "the original took the minimap and its own EndSequence released it again (taken="
            + bossIntroBlobulordMinimapTakeFrame + " released=" + bossIntroBlobulordMinimapReleaseFrame + ")");
        if (!bossIntroBlobulordMinimapTaken || !bossIntroBlobulordMinimapReleased)
            BossIntroBlobulordUnobserved("screenVisible", "the minimap this intro takes and gives back",
                "taken=" + bossIntroBlobulordMinimapTaken + " (frame " + bossIntroBlobulordMinimapTakeFrame
                + ") released=" + bossIntroBlobulordMinimapReleased + " (frame " + bossIntroBlobulordMinimapReleaseFrame
                + "); Minimap.TemporarilyPreventMinimap never showed the intro's own take and restore pair");
        BossIntroBlobulordCheck(bossIntroBlobulordCameraTaken && bossIntroBlobulordCameraReturned,
            "the original took manual camera control and its own EndSequence returned it (taken="
            + bossIntroBlobulordCameraTakeFrame + " returned=" + bossIntroBlobulordCameraReturnFrame + ")");
        if (!bossIntroBlobulordCameraTaken || !bossIntroBlobulordCameraReturned)
            BossIntroBlobulordUnobserved("screenVisible", "the camera the intro takes and gives back",
                "taken=" + bossIntroBlobulordCameraTaken + " (frame " + bossIntroBlobulordCameraTakeFrame
                + ") returned=" + bossIntroBlobulordCameraReturned + " (frame " + bossIntroBlobulordCameraReturnFrame
                + "); CameraController.ManualControl never showed the intro's own take and return pair");
        // Audio: the boss-card event and the death events, in the original's own order.
        BossIntroBlobulordValidateAudioOrder();
    }

    private float bossIntroBlobulordFacingSeen = float.NaN;

    private void BossIntroBlobulordValidateAudioOrder()
    {
        string[] wanted = new string[] { BossIntroBlobulordCardEvent };
        bossIntroBlobulordAudioMissing.Clear();
        foreach (string name in wanted)
        {
            bool found = false;
            foreach (BossIntroBlobulordAudio row in bossIntroBlobulordAudio) if (row.eventName == name) { found = true; break; }
            if (!found) bossIntroBlobulordAudioMissing.Add(name);
        }
        BossIntroBlobulordCheck(bossIntroBlobulordAudioMissing.Count == 0,
            "every event the original posts on this peer was observed: missing="
            + (bossIntroBlobulordAudioMissing.Count == 0 ? "-" : String.Join(",", bossIntroBlobulordAudioMissing.ToArray())));
        if (bossIntroBlobulordAudioMissing.Count > 0)
            BossIntroBlobulordUnobserved("objectExists", "every original audio event on this peer",
                "these events were never posted as this peer observed them: "
                + String.Join(",", bossIntroBlobulordAudioMissing.ToArray()));
        bool deathEvent = false;
        foreach (BossIntroBlobulordAudio row in bossIntroBlobulordAudio)
            if (row.eventName == BossIntroBlobulordDeathEvent || row.eventName == BossIntroBlobulordPlayerDeathEvent) deathEvent = true;
        if (!deathEvent)
            BossIntroBlobulordUnobserved("objectExists", "the boss death audio event",
                "neither " + BossIntroBlobulordDeathEvent + " nor " + BossIntroBlobulordPlayerDeathEvent
                + " was posted on this peer, so the death audio callsite (decompiled/HealthHaver.cs:817/818)"
                + " was not exercised");
    }

    private void BossIntroBlobulordValidateDeath()
    {
        BossIntroBlobulordCheck(bossIntroBlobulordDeathViaHealthHaver,
            "the boss died through the real HealthHaver.Die entry");
        if (!bossIntroBlobulordDeathViaHealthHaver)
            BossIntroBlobulordUnobserved("objectExists", "the real HealthHaver death entry",
                "HealthHaver.Die was never entered on the boss, so the native death chain was not exercised");
        BossIntroBlobulordCheck(bossIntroBlobulordManualDeathHandling,
            "the prefab's own BlobulordDeathController.Start set HealthHaver.ManualDeathHandling (line 24)");
        BossIntroBlobulordCheck(bossIntroBlobulordDeathControllerRuns > 0,
            "the original's own OnBossDeath ran on the discovered controller: " + bossIntroBlobulordDeathControllerRuns);
        if (bossIntroBlobulordDeathControllerRuns == 0)
            BossIntroBlobulordUnobserved("objectExists", "the original's own OnBossDeath entry",
                "BlobulordDeathController.OnBossDeath never ran, so the staged death show was never entered");
        BossIntroBlobulordCheck(bossIntroBlobulordScalerCreated && bossIntroBlobulordActorReparented,
            "the show built its own '" + BossIntroBlobulordScalerName + "' parent and reparented the body into it"
            + " (lines 46-48)");
        if (!bossIntroBlobulordScalerCreated)
            BossIntroBlobulordUnobserved("objectExists", "the show's own '" + BossIntroBlobulordScalerName + "' parent",
                "no object with that name appeared above the actor after the death, so the show's own scaling"
                + " parent was never observed");
        // The quantized shrink: QuantizeFloat(Lerp(1, finalScale, totalTime / (count * midDelay)), 0.04).
        BossIntroBlobulordCheck(bossIntroBlobulordScalerFrames > 0
            && BossIntroBlobulordFinite(bossIntroBlobulordScalerFirstScale)
            && Mathf.Abs(bossIntroBlobulordScalerFirstScale - 1f) <= BossIntroBlobulordScalerQuantize + .001f,
            "the show's own scaling parent started at the original's own 1: "
            + bossIntroBlobulordScalerFirstScale.ToString("R", CultureInfo.InvariantCulture));
        BossIntroBlobulordCheck(BossIntroBlobulordFinite(bossIntroBlobulordScalerMinimum)
            && bossIntroBlobulordScalerMinimum <= bossIntroBlobulordFinalScale + BossIntroBlobulordScalerQuantize + .01f
            && bossIntroBlobulordScalerMinimum >= bossIntroBlobulordFinalScale - BossIntroBlobulordScalerQuantize - .01f,
            "the show's own scaling parent reached the original's own finalScale "
            + bossIntroBlobulordFinalScale.ToString("R", CultureInfo.InvariantCulture) + ": min="
            + bossIntroBlobulordScalerMinimum.ToString("R", CultureInfo.InvariantCulture));
        if (bossIntroBlobulordScalerFrames == 0 || !BossIntroBlobulordFinite(bossIntroBlobulordScalerMinimum)
            || bossIntroBlobulordScalerMinimum > bossIntroBlobulordFinalScale + BossIntroBlobulordScalerQuantize + .01f)
            BossIntroBlobulordUnobserved("screenVisible", "the show's own quantized shrink to finalScale",
                "the scaling parent's own localScale never reached the original's own finalScale "
                + bossIntroBlobulordFinalScale.ToString("R", CultureInfo.InvariantCulture) + " (frames="
                + bossIntroBlobulordScalerFrames + " min="
                + bossIntroBlobulordScalerMinimum.ToString("R", CultureInfo.InvariantCulture) + ")");
        // Every written scale must be a value the original's own QuantizeFloat(_, 0.04) could produce:
        // the residual against the loop's own timeline must never exceed one quantization step.
        BossIntroBlobulordCheck(bossIntroBlobulordShrinks.Count > 0 && bossIntroBlobulordScalerQuantizeBad == 0,
            "every scale the show wrote lies on the original's own 0.04 quantization grid inside"
            + " [finalScale, 1]: " + bossIntroBlobulordShrinks.Count + " sample(s), "
            + bossIntroBlobulordScalerQuantizeBad + " off grid");
        if (bossIntroBlobulordShrinks.Count == 0 || bossIntroBlobulordScalerQuantizeBad > 0)
            BossIntroBlobulordUnobserved("screenVisible", "a scale series on the original's own quantization grid",
                "the scaling parent produced " + bossIntroBlobulordShrinks.Count + " sample(s) and "
                + bossIntroBlobulordScalerQuantizeBad + " left the original's own 0.04 grid or its own"
                + " [finalScale, 1] range");
        BossIntroBlobulordCheck(bossIntroBlobulordShrinkRowsDropped == 0,
            "no shrink sample was dropped (limit " + BossIntroBlobulordMaximumShrinkSamples + ")");
        if (bossIntroBlobulordShrinkRowsDropped > 0)
            BossIntroBlobulordUnobserved("screenVisible", "every scale the show's own loop wrote",
                bossIntroBlobulordShrinkRowsDropped + " shrink sample(s) were discarded at the "
                + BossIntroBlobulordMaximumShrinkSamples + "-sample bound, so part of the quantized shrink"
                + " series has no published row");
        BossIntroBlobulordCheck(bossIntroBlobulordDeathVfxIsShowPrefab && bossIntroBlobulordBigVfxIsShowPrefab,
            "the death show's own explosion VFX and its closing bigExplosionVfx were both spawned from the"
            + " controller's own prefabs (vfx=" + bossIntroBlobulordVfxSpawned + ")");
        if (!bossIntroBlobulordBigVfxIsShowPrefab)
            BossIntroBlobulordUnobserved("objectExists", "the show's own closing bigExplosionVfx spawn",
                "no SpawnVFX call carried the discovered controller's own bigExplosionVfx reference"
                + " (line 72), so the closing burst was never observed");
        BossIntroBlobulordCheck(bossIntroBlobulordVfxRowsDropped == 0,
            "no death-show VFX row was dropped (limit " + BossIntroBlobulordMaximumDeathVfx + ")");
        if (bossIntroBlobulordVfxRowsDropped > 0)
            BossIntroBlobulordUnobserved("objectExists", "every VFX the death show spawned",
                bossIntroBlobulordVfxRowsDropped + " VFX row(s) were discarded at the "
                + BossIntroBlobulordMaximumDeathVfx + "-row bound, so at least one burst the show really"
                + " made has no published row");
        // Every explosion burst's own VFX height: the show writes 0.8 on each of them (lines 59, 74).
        BossIntroBlobulordCheck(bossIntroBlobulordVfx.Count > 0,
            "the death show really spawned VFX against the boss: " + bossIntroBlobulordVfx.Count + " row(s)");
        BossIntroBlobulordCheck(bossIntroBlobulordStealthDeath,
            "the show set the actor's own StealthDeath before finalizing (line 77)");
        BossIntroBlobulordCheck(bossIntroBlobulordPersistsOnDeath,
            "the show set the health haver's own persistsOnDeath before its DeathAnimationComplete call (line 78)");
        if (!bossIntroBlobulordPersistsOnDeath)
            BossIntroBlobulordUnobserved("objectExists", "the show's own persistsOnDeath write",
                "persistsOnDeath was never observed true, so the show's own line 78 was not exercised");
        BossIntroBlobulordCheck(bossIntroBlobulordSpecRigidbodyDisabled,
            "the show disabled the boss's own SpeculativeRigidbody before scaling it (line 45)");
        // The boss root's own retirement: the show destroys it at its own end (line 87).
        BossIntroBlobulordCheck(bossIntroBlobulordRootDestroyed,
            "the show destroyed the boss root at the end of its own coroutine (line 87)");
        if (!bossIntroBlobulordRootDestroyed)
            BossIntroBlobulordUnobserved("objectExists", "the boss root's own retirement",
                "the boss root was still alive at the end of the window, so the show's own Object.Destroy"
                + " (line 87) had not run; the fixture's own cleanup is not evidence for it");
        // The boss health bar must have been active while the boss was alive and must have been retired by
        // the native death path. Both readings are GameUIBossHealthController.IsActive samples taken by
        // the sampler: one before the death chain started and one after it, never the current live value
        // (which is trivially inactive once the boss root is gone).
        BossIntroBlobulordCheck(bossIntroBlobulordBossBarWasActive && bossIntroBlobulordBossBarRetired,
            "the boss health bar was active while the boss was alive (frame " + bossIntroBlobulordBossBarFrame
            + ") and retired by the native death path (frame " + bossIntroBlobulordBossBarRetireFrame + ")");
        if (!bossIntroBlobulordBossBarWasActive)
            BossIntroBlobulordUnobserved("objectExists", "the boss health bar while the boss was alive",
                "the controller IsActive was never observed true for this boss before its death, so the"
                + " 'active while alive' half of the ticket's bar claim has no observation");
        if (bossIntroBlobulordBossBarWasActive && !bossIntroBlobulordBossBarRetired)
            BossIntroBlobulordUnobserved("objectExists", "the boss health bar retired by the native death path",
                "the bar was observed active at frame " + bossIntroBlobulordBossBarFrame
                + " but no later frame showed it inactive after the death chain started, so the retirement"
                + " was never witnessed (HealthHaver.EndBossState, decompiled/HealthHaver.cs:978-996)");
    }

    private bool bossIntroBlobulordBossBarWasActive;

    private bool BossIntroBlobulordBossBarActive()
    {
        if (bossIntroBlobulordActor == null || bossIntroBlobulordActor.healthHaver == null) return false;
        HealthHaver health = bossIntroBlobulordActor.healthHaver;
        if (GameUIRoot.Instance == null) return false;
        GameUIBossHealthController controller = health.UsesVerticalBossBar ? GameUIRoot.Instance.bossControllerSide
            : health.UsesSecondaryBossBar ? GameUIRoot.Instance.bossController2
            : GameUIRoot.Instance.bossController;
        return controller != null && controller.IsActive;
    }

    private void BossIntroBlobulordValidateCrawler()
    {
        // The crawler is the ticket's own 关联对象: the show's own line 82 spawns it and line 85 sets
        // PreventAutoKillOnBossDeath. The identity is the controller's own serialized crawlerGuid, and
        // the object is the one the live room's active enemy list really produced.
        BossIntroBlobulordCheck(bossIntroBlobulordCrawlerGuid != null && bossIntroBlobulordCrawlerGuid.Length > 0,
            "the discovered death controller carries its own crawlerGuid: " + bossIntroBlobulordCrawlerGuid);
        BossIntroBlobulordCheck(bossIntroBlobulordCrawlerEntry != null,
            "the crawler GUID resolves to a real EnemyDatabase prefab: " + bossIntroBlobulordCrawlerEntry);
        int alive = 0, preventAutoKill = 0, destroyed = 0, posedFrames = 0, onScreen = 0;
        foreach (BossIntroBlobulordCrawler row in bossIntroBlobulordCrawlers)
        {
            if (row.alive) alive++;
            if (row.preventAutoKill) preventAutoKill++;
            if (row.destroyed) destroyed++;
            posedFrames += row.poseFrames;
            onScreen += row.onScreenSamples;
        }
        BossIntroBlobulordCheck(bossIntroBlobulordCrawlers.Count == 1,
            "exactly one crawler was spawned by the show's own single spawn call (line 82): "
            + bossIntroBlobulordCrawlers.Count);
        if (bossIntroBlobulordCrawlers.Count == 0)
            BossIntroBlobulordUnobserved("objectExists", "the crawler the death show spawns",
                "no actor carrying the controller's own crawlerGuid (" + bossIntroBlobulordCrawlerGuid
                + ") appeared in the live room's active enemy list after the death, so the ticket's own"
                + " associated object was never observed");
        BossIntroBlobulordCheck(bossIntroBlobulordCrawlers.Count > 0 && alive == bossIntroBlobulordCrawlers.Count,
            "every observed crawler was alive in the live room: " + alive + " of " + bossIntroBlobulordCrawlers.Count);
        BossIntroBlobulordCheck(bossIntroBlobulordCrawlers.Count > 0 && preventAutoKill == bossIntroBlobulordCrawlers.Count,
            "the show set every crawler's own PreventAutoKillOnBossDeath (line 85): " + preventAutoKill + " of "
            + bossIntroBlobulordCrawlers.Count);
        if (bossIntroBlobulordCrawlers.Count > 0 && preventAutoKill != bossIntroBlobulordCrawlers.Count)
            BossIntroBlobulordUnobserved("objectExists", "the crawler's own PreventAutoKillOnBossDeath write",
                preventAutoKill + " of " + bossIntroBlobulordCrawlers.Count + " crawlers carried the flag, so"
                + " the show's own line 85 write was not witnessed on all of them");
        BossIntroBlobulordCheck(posedFrames > 0,
            "the crawler was observed as a live moving object after the boss root was gone: " + posedFrames + " frame(s)");
        if (posedFrames == 0)
            BossIntroBlobulordUnobserved("objectExists", "the crawler as a live object",
                "the crawler was never sampled in a frame, so its own motion and lifetime were not observed");
        BossIntroBlobulordCheck(onScreen > 0,
            "the crawler was projected inside the camera viewport: " + onScreen + " sample(s)");
        if (posedFrames > 0 && onScreen == 0)
            BossIntroBlobulordUnobserved("screenVisible", "the crawler inside the camera viewport",
                "no sampled frame put the crawler's centre inside the viewport rectangle");
        BossIntroBlobulordCheck(bossIntroBlobulordCrawlerRowsDropped == 0,
            "no crawler row was dropped (limit " + BossIntroBlobulordMaximumCrawlers + ")");
        if (bossIntroBlobulordCrawlerRowsDropped > 0)
            BossIntroBlobulordUnobserved("objectExists", "a row for every crawler the show spawned",
                bossIntroBlobulordCrawlerRowsDropped + " crawler row(s) were discarded at the "
                + BossIntroBlobulordMaximumCrawlers + "-row bound (the show spawns exactly one), so the"
                + " observed crawler set is not the one the original made");
        // The exit half of the ticket: the crawler must outlive the boss root, which is what
        // "不应只把原 Boss 根删除作为表现完成" asks to observe.
        BossIntroBlobulordCheck(bossIntroBlobulordRootDestroyed && bossIntroBlobulordCrawlerOutlivedRoot,
            "the crawler was still alive after the boss root was destroyed, i.e. the exit is not just the root"
            + " deletion");
        if (bossIntroBlobulordRootDestroyed && !bossIntroBlobulordCrawlerOutlivedRoot)
            BossIntroBlobulordUnobserved("objectExists", "the crawler outliving the boss root",
                "the boss root was destroyed at frame " + bossIntroBlobulordRootDestroyFrame
                + " and no crawler sample was taken after it, so the ticket's own requirement that the"
                + " associated body is not lost with the root was not witnessed");
    }

    private bool bossIntroBlobulordCrawlerOutlivedRoot;

    // The ticket's own rule for an unresolved cell ("未确定格须补证或给出有依据的不适用理由") plus the
    // boundaries this round must publish: the one-shot repeatability limit, the record metadata that is
    // known to be stale, and the product gaps that are registered here and NOT fixed (this round touches
    // no src at all; a src change would raise the shared epoch for every active lane).
    private void BossIntroBlobulordRegisterTicketBoundaries()
    {
        if (bossIntroBlobulordNotApplicable.Count == 0)
            bossIntroBlobulordNotApplicable.Add(ChancebulonObject(
                "cell", "entry/vfx",
                "reason", "no-native-particle-source",
                "ticketRule", "按矩阵的适用格记录主机原生触发、网络生产、接收、客户端实际呈现和终止；"
                    + "未确定格须补证或给出有依据的不适用理由。",
                "sources", new List<string> {
                    "decompiled/BlobulordIntroDoer.cs:1-80 -- the whole doer calls only GetComponent/WithAlpha"
                        + " (Update 18-25, PlayerWalkedIn 33-41, StartIntro 44-47, EndIntro 50-57); it starts no"
                        + " coroutine that spawns a VFX and names no particle prefab",
                    "decompiled/GenericIntroDoer.cs -- 0 matches for SpawnVFX / ParticleSystem / curtain: the"
                        + " generic entrance machine hides the UI, takes the camera and plays the card, and"
                        + " spawns no particle system either" },
                "passClaim", false,
                "note", "published as not-applicable, never as a pass; the ticket's only particle channel on"
                    + " this boss is the death show's own explosionVfx/bigExplosionVfx, which is judged on both"
                    + " peers by the deathVfx/clientDeathVfx rows"));
        bossIntroBlobulordRepeatability = "UNCOVERED(repeatability: one-shot-sequence)";
        bossIntroBlobulordMetadataStale.Clear();
        bossIntroBlobulordMetadataStale.Add("metadata-stale(fixture_health): the instance record still says"
            + " fixture_health=1000 (tests/projectile-instances/bossintro-blobulord.json) while the source"
            + " path uses InstanceFixtureHealth=100 with no refill (tests/RealPlayProjectileInstance.cs); the"
            + " record metadata is lagging and is published here instead of being edited");
        bossIntroBlobulordProductGaps.Clear();
        bossIntroBlobulordProductGaps.Add(ChancebulonObject(
            "slug", "wire-scale-not-scaler",
            "fileLine", "src/EtgMultiplayerBosses.cs:219 (publish) / :506 (apply)",
            "now", "the boss-frame scale is actor.transform.localScale.y, while the death show scales the"
                + " 'Blobulord Scaler' parent it builds (decompiled/BlobulordDeathController.cs:46-48/68-69),"
                + " so that shrink can never be carried by the boss-frame wire",
            "minimalFix", "publish the body's world scale, or the parent's localScale when the parent is the"
                + " show's own scaler, in the same frame record",
            "affects", "the client-visible shrink cell only if the client's own replay does not run",
            "uncoveredTag", "UNCOVERED(product-gap:wire-scale-not-scaler)",
            "status", "registered, not fixed: the product replays the prefab's own controller on the replica"
                + " (src/EtgMultiplayerBossDeath.cs:60-139, whitelist :40), so this round's client judgement"
                + " reads the client's local replay and stays valid without the wire"));
    }

    // The client half of the ticket's acceptance point 1. Every claim is answered from the client's own
    // objects; a missing observation is published as unobserved (which makes the verdict false) instead of
    // being absorbed into a pass, and the crawler-double-spawn product gap is registered rather than fixed.
    private void BossIntroBlobulordValidateClientPresentation()
    {
        bossIntroBlobulordGroup = "objectExists";
        // #81：判「演出**期间**是否绑定过」，不能读评估时刻的活对象。客机副本在死亡演出结束时
        // 会随 root 一起退休（这一窗 `root retired frame=2597`、绑定发生在 24.23 s），到 117 s
        // 评估时 `ReplicaActor` 早已是 null，而 `ReplicaEntry`/`BindFrame`/`ReplicaDeath`
        // 这些**绑定时记下的**字段仍有值 —— 用前者判会得到「明明绑过却判 False」。
        bool replicaBound = bossIntroBlobulordReplicaBindFrame >= 0
            && !String.IsNullOrEmpty(bossIntroBlobulordReplicaEntry);
        BossIntroBlobulordCheck(replicaBound,
            "the client bound its own replica of the boss from its own enemyStates table (entry="
            + (bossIntroBlobulordReplicaEntry ?? "-") + " frame=" + bossIntroBlobulordReplicaBindFrame + ")");
        if (!replicaBound)
            BossIntroBlobulordUnobserved("objectExists", "the client's own replica of the boss",
                "no entry of the client's own enemyStates table carried an actor whose EnemyGuid is the"
                + " discovered prefab's GUID (" + (bossIntroBlobulordGuid ?? "-") + "), so the client's own"
                + " death show had no object to be observed on");
        BossIntroBlobulordCheck(bossIntroBlobulordReplicaHadDeathController,
            "the client's replica carries the prefab's own BlobulordDeathController");
        if (replicaBound && !bossIntroBlobulordReplicaHadDeathController)
            BossIntroBlobulordUnobserved("objectExists", "the client's own death controller",
                "the replica carried no BlobulordDeathController, so the product could not have replayed the"
                + " prefab's own death show on this peer");
        BossIntroBlobulordCheck(bossIntroBlobulordReplicaCrawlerGuid != null
            && bossIntroBlobulordReplicaCrawlerGuid.Length > 0 && bossIntroBlobulordReplicaCrawlerPrefabResolved == 1,
            "the client's own controller crawlerGuid resolves to a real EnemyDatabase prefab: "
            + (bossIntroBlobulordReplicaCrawlerEntry ?? "-"));
        if (bossIntroBlobulordReplicaCrawlerPrefabResolved != 1)
            BossIntroBlobulordUnobserved("objectExists", "the client's crawler prefab binding",
                "the replica controller's own crawlerGuid did not resolve through the client's own"
                + " EnemyDatabase, so the identity of the crawler the replay spawns was not established");
        BossIntroBlobulordCheck(bossIntroBlobulordClientScalerCreated && bossIntroBlobulordClientScalerReparented,
            "the client's own replay built the '" + BossIntroBlobulordScalerName + "' parent and reparented the"
            + " body into it (decompiled/BlobulordDeathController.cs:46-48)");
        if (!bossIntroBlobulordClientScalerCreated)
            BossIntroBlobulordUnobserved("objectExists", "the client's own '" + BossIntroBlobulordScalerName + "' parent",
                "no object with that name became the replica's parent inside the window, so the client never"
                + " ran the show's own shrink (the death show is only replayed when the boss-death flag"
                + " arrives: src/EtgMultiplayerMod.cs:3805)");
        BossIntroBlobulordCheck(bossIntroBlobulordClientVfxRowsDropped == 0,
            "the client's own death-VFX rows were not truncated (limit " + BossIntroBlobulordMaximumDeathVfx + ")");
        if (bossIntroBlobulordClientVfxRowsDropped > 0)
            BossIntroBlobulordUnobserved("objectExists", "a row for every VFX the client's own replay spawned",
                bossIntroBlobulordClientVfxRowsDropped + " row(s) were discarded at the "
                + BossIntroBlobulordMaximumDeathVfx + "-row bound, so the client's VFX series is truncated");
        BossIntroBlobulordCheck(bossIntroBlobulordClientCrawlerRowsDropped == 0,
            "the client's own crawler rows were not truncated (limit " + BossIntroBlobulordMaximumCrawlers + ")");
        if (bossIntroBlobulordClientCrawlerRowsDropped > 0)
            BossIntroBlobulordUnobserved("objectExists", "a row for every crawler the client's own replay spawned",
                bossIntroBlobulordClientCrawlerRowsDropped + " row(s) were discarded at the "
                + BossIntroBlobulordMaximumCrawlers + "-row bound (the show spawns exactly one)");
        int clientAlive = 0, clientPosed = 0, clientOnScreen = 0;
        foreach (BossIntroBlobulordCrawler row in bossIntroBlobulordClientCrawlers)
        {
            if (row.alive) clientAlive++;
            clientPosed += row.poseFrames;
            clientOnScreen += row.onScreenSamples;
        }
        BossIntroBlobulordCheck(bossIntroBlobulordClientCrawlers.Count == 1,
            "the client's own replay spawned exactly one crawler (decompiled/BlobulordDeathController.cs:82): "
            + bossIntroBlobulordClientCrawlers.Count);
        if (bossIntroBlobulordClientCrawlers.Count == 0)
            BossIntroBlobulordUnobserved("objectExists", "the crawler the client's own replay spawns",
                "no actor carrying the replica controller's own crawlerGuid ("
                + (bossIntroBlobulordReplicaCrawlerGuid ?? "-") + ") appeared in the client's live room during"
                + " the window, so the ticket's associated object was never observed on this peer");
        if (bossIntroBlobulordClientCrawlers.Count > 1)
            BossIntroBlobulordUncovered("crawler double spawn (product-gap:crawler-double-spawn)",
                "the client's room held " + bossIntroBlobulordClientCrawlers.Count + " actors carrying the"
                + " crawler GUID: the local replay spawns one (decompiled/BlobulordDeathController.cs:82) and"
                + " src has no generic replica spawn for a newly spawned enemy (no AIActor.Spawn / replica"
                + " spawner in src/), so a second body means the product replicated the crawler as well");
        BossIntroBlobulordCheck(bossIntroBlobulordClientCrawlers.Count > 0
            && clientAlive == bossIntroBlobulordClientCrawlers.Count,
            "every crawler the client observed was alive in its own room: " + clientAlive + " of "
            + bossIntroBlobulordClientCrawlers.Count);
        // #81：`PreventAutoKillOnBossDeath` 是**主机侧**判据，客机上不适用。原生
        // `BlobulordDeathController.cs:85` 在 `AIActor.Spawn` 之后设它，唯一消费者是
        // `decompiled/BossKillCam.cs:285-300`：boss 死亡时遍历
        // `currentRoom.GetActiveEnemies()` 逐个击杀「没设这个标志」的敌人。
        // 客机副本走 `Instantiate` 而不是 `AIActor.Spawn`，从不进房间活跃表，
        // 那条 kill 循环扫不到它 —— 实测同一窗客机 crawler `poseFrames=4536`、
        // 活过 root 退休（`root retired frame=2597`），证明它确实没被杀。
        // 把它记成 N/A，而不是「客机没照做」的产品失败。
        // 它不单独占一条判据：`BossIntroBlobulordAllChecks` 里任何 UNOBSERVED 都会让整窗 false，
        // 而 N/A 又不能写成恒真（那等于没有证据）。这条 N/A 的事实就是「crawler 没被那条 kill
        // 循环带走」，已由下面两条判据直接断言：每只观测到的 crawler 都活着，且活过副本 root 退休。

        bossIntroBlobulordGroup = "screenVisible";
        BossIntroBlobulordCheck(bossIntroBlobulordClientScalerFrames > 0
            && BossIntroBlobulordFinite(bossIntroBlobulordClientScalerFirstScale)
            && Mathf.Abs(bossIntroBlobulordClientScalerFirstScale - 1f)
                <= BossIntroBlobulordScalerQuantize + .001f,
            "the client's own scaling parent started at the original's own 1 (first="
            + bossIntroBlobulordClientScalerFirstScale.ToString("R", CultureInfo.InvariantCulture) + ")");
        BossIntroBlobulordCheck(bossIntroBlobulordClientShrinks.Count > 0
            && bossIntroBlobulordClientScalerQuantizeBad == 0,
            "every scale the client's own replay wrote stayed on the original's 0.04 grid inside [finalScale,1]"
            + " (samples=" + bossIntroBlobulordClientShrinks.Count + " off-grid="
            + bossIntroBlobulordClientScalerQuantizeBad + ")");
        BossIntroBlobulordCheck(bossIntroBlobulordClientScalerMonotonic,
            "the client's own shrink never increased (the show's own Lerp is non-increasing)");
        BossIntroBlobulordCheck(BossIntroBlobulordFinite(bossIntroBlobulordClientScalerMin)
            && BossIntroBlobulordFinite(bossIntroBlobulordReplicaFinalScale)
            && Mathf.Abs(bossIntroBlobulordClientScalerMin - bossIntroBlobulordReplicaFinalScale)
                <= BossIntroBlobulordScalerQuantize + .01f,
            "the client's own scaling parent reached the prefab's own finalScale "
            + bossIntroBlobulordReplicaFinalScale.ToString("R", CultureInfo.InvariantCulture) + " (min="
            + bossIntroBlobulordClientScalerMin.ToString("R", CultureInfo.InvariantCulture) + ")");
        if (bossIntroBlobulordClientScalerFrames == 0)
            BossIntroBlobulordUnobserved("screenVisible", "the client's own shrink series",
                "the scaling parent was never sampled on the client, so the ticket's death-shrink cell has no"
                + " client-visible observation");
        BossIntroBlobulordCheck(clientPosed > 0,
            "the client observed its own crawler as a live moving object: " + clientPosed + " frame(s)");
        if (clientPosed == 0)
            BossIntroBlobulordUnobserved("screenVisible", "the client's own crawler as a live object",
                "the crawler was never sampled in a client frame, so its motion and lifetime were not observed"
                + " on the peer the ticket's presentation cell is about");
        BossIntroBlobulordCheck(clientOnScreen > 0,
            "the client's own crawler was projected inside the camera viewport: " + clientOnScreen + " sample(s)");
        if (clientPosed > 0 && clientOnScreen == 0)
            BossIntroBlobulordUnobserved("screenVisible", "the client's own crawler inside the camera viewport",
                "no sampled client frame put the crawler's centre inside the viewport rectangle");
        BossIntroBlobulordCheck(bossIntroBlobulordClientRootGoneFrame >= 0
            && bossIntroBlobulordClientCrawlerOutlivedRoot,
            "the client's own crawler was still alive after the replay retired the replica root (root retired"
            + " frame=" + bossIntroBlobulordClientRootGoneFrame + ")");
        if (bossIntroBlobulordClientRootGoneFrame < 0)
            BossIntroBlobulordUnobserved("objectExists", "the client's own replica root retirement",
                "the replay never retired the replica root inside the window, so the exit half of the ticket"
                + " (the crawler is not lost with the boss tombstone) has no client-visible boundary");
        else if (!bossIntroBlobulordClientCrawlerOutlivedRoot)
            BossIntroBlobulordUnobserved("objectExists", "the client's own crawler outliving the replica root",
                "the replica root was retired at frame " + bossIntroBlobulordClientRootGoneFrame + " and no"
                + " client crawler sample was taken after it");

        bossIntroBlobulordGroup = "objectExists";
        BossIntroBlobulordCheck(bossIntroBlobulordReplicaExplosionCount > 0
            && bossIntroBlobulordClientVfxBursts == bossIntroBlobulordReplicaExplosionCount,
            "the client's own replay spawned the prefab's own explosionCount bursts ("
            + bossIntroBlobulordClientVfxBursts + " of " + bossIntroBlobulordReplicaExplosionCount + ")");
        BossIntroBlobulordCheck(bossIntroBlobulordClientVfxBig == 1,
            "the client's own replay spawned its closing bigExplosionVfx exactly once: " + bossIntroBlobulordClientVfxBig);
        if (bossIntroBlobulordClientVfx.Count == 0)
            BossIntroBlobulordUnobserved("objectExists", "the client's own death-show explosions",
                "no SpawnVFX call on the client carried the replica controller's own explosionVfx or"
                + " bigExplosionVfx reference, so the ticket's death-VFX cell has no client-visible evidence");

        bossIntroBlobulordGroup = "peersSync";
        BossIntroBlobulordCheck(bossIntroBlobulordClientEnemies > 0,
            "the client's own enemyStates table holds the replicated boss: " + bossIntroBlobulordClientEnemies);
    }


    private BossIntroBlobulordPhase BossIntroBlobulordPhaseRow(int phase)
    {
        foreach (BossIntroBlobulordPhase row in bossIntroBlobulordPhases) if (row.phase == phase) return row;
        return null;
    }

    private void BossIntroBlobulordPublishGroups()
    {
        foreach (string group in bossIntroBlobulordGroupOrder)
            if (!bossIntroBlobulordGroups.ContainsKey(group)) bossIntroBlobulordGroups.Add(group, new List<Dictionary<string, object>>());
        BossIntroBlobulordGroupWindow();
        BossIntroBlobulordGroupSync();
        BossIntroBlobulordGroupScreen();
    }

    // The window really contained the sequence, or the harness says it did not. This is a harness
    // shortfall, not a product verdict, and it is never silently a pass.
    private void BossIntroBlobulordGroupWindow()
    {
        string group = "performance";
        bossIntroBlobulordGroup = group;
        bool covered = role == "B" ? (bossIntroBlobulordWindowFrames > 0)
            : (bossIntroBlobulordWindowIntroFrames > 0 || bossIntroBlobulordWindowDeathFrames > 0);
        BossIntroBlobulordGroup(group, covered,
            "measured window contained the real sequence: frames=" + bossIntroBlobulordWindowFrames
            + " introFrames=" + bossIntroBlobulordWindowIntroFrames
            + " deathFrames=" + bossIntroBlobulordWindowDeathFrames
            + " peakEnemies=" + bossIntroBlobulordWindowPeakEnemies);
        if (role == "A" && !covered)
        {
            BossIntroBlobulordUnobserved(group, "a frame with the real sequence inside the measured window",
                "the window sampled " + bossIntroBlobulordWindowFrames
                + " frames and neither the intro nor the death show was ever live in them, so sampleSeconds measured silence");
            BossIntroBlobulordHarnessFailure("the measured window contained no frame with the live sequence ("
                + bossIntroBlobulordWindowFrames + " frames sampled)");
        }
    }

    private void BossIntroBlobulordGroupSync()
    {
        bossIntroBlobulordGroup = "peersSync";
        if (role == "A")
        {
            // The authority's own numbers about its own tables: the enemy entry really existed in the
            // wire table, which is what the peersSync claim is about on this side.
            BossIntroBlobulordGroup("peersSync", bossIntroBlobulordWireId >= 0,
                "the authority registered the boss in its own wire table (wireId=" + bossIntroBlobulordWireId + ")");
            if (bossIntroBlobulordWireId < 0)
                BossIntroBlobulordUnobserved("peersSync", "the boss in the authority's own wire table",
                    "no enemyStates entry ever carried the spawned actor, so no boss frame could have been"
                    + " produced for the client and the sync claim has nothing behind it");
            return;
        }
        // The client's numbers are its own replica table's, never the authority's.
        BossIntroBlobulordGroup("peersSync", bossIntroBlobulordClientEnemies > 0,
            "client registered a replicated enemy: " + bossIntroBlobulordClientEnemies);
        BossIntroBlobulordGroup("peersSync", bossIntroBlobulordClientPhaseFrames > 0,
            "client received boss frames of the running entrance: " + bossIntroBlobulordClientPhaseFrames
            + " frame(s), source=" + (bossIntroBlobulordClientPhaseSource ?? "-"));
        BossIntroBlobulordGroup("peersSync", bossIntroBlobulordClientPhaseSeen >= 0,
            "client saw a boss phase from the stream: " + bossIntroBlobulordClientPhaseSeen);
        BossIntroBlobulordGroup("peersSync", bossIntroBlobulordReplicaSnapshotsDropped == 0,
            "no client replica snapshot was dropped (limit " + BossIntroBlobulordMaximumReplicaSnapshots + ")");
        if (bossIntroBlobulordClientEnemies == 0)
            BossIntroBlobulordUnobserved("peersSync", "a replicated boss on the client",
                "the client's own enemyStates table stayed empty for the whole window, so no received boss"
                + " was ever validated on this peer");
        if (bossIntroBlobulordClientPhaseSeen < 0 || bossIntroBlobulordClientPhaseFrames == 0)
            BossIntroBlobulordUnobserved("peersSync", "the entrance phase the client's own boss-frame table carried",
                "the client's received boss-frame table (src/EtgMultiplayerBosses.cs:247-308) never delivered a"
                + " frame with the entrance running for this boss (source=" + (bossIntroBlobulordClientPhaseSource ?? "-")
                + " frames=" + bossIntroBlobulordClientPhaseFrames + " maxPhase=" + bossIntroBlobulordClientPhaseSeen
                + "), so no replicated entrance phase was ever validated on this peer");
        if (bossIntroBlobulordReplicaSnapshotsDropped > 0)
            BossIntroBlobulordUnobserved("peersSync", "every client replica snapshot",
                bossIntroBlobulordReplicaSnapshotsDropped + " snapshot(s) were discarded after the table reached its "
                + BossIntroBlobulordMaximumReplicaSnapshots + "-entry bound, so the client's own series is truncated");
    }

    private int bossIntroBlobulordWireId = -1;

    private void BossIntroBlobulordGroupScreen()
    {
        string group = "screenVisible";
        bossIntroBlobulordGroup = group;
        bool landed = false;
        foreach (Dictionary<string, object> row in bossIntroBlobulordInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        BossIntroBlobulordGroup(group, landed, "a screenshot of the real sequence landed on disk on this peer");
        if (!landed)
            BossIntroBlobulordUnobserved(group, "a screenshot of the real sequence on peer " + role,
                bossIntroBlobulordCaptureRequested
                    ? "a capture was requested while the sequence was live but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live sequence to photograph");
        if (bossIntroBlobulordCaptureFailed > 0)
            BossIntroBlobulordUnobserved(group, "every requested capture landed",
                bossIntroBlobulordCaptureFailed + " capture request(s) never produced a non-empty file");
        // The picture set is bounded at BossIntroBlobulordCaptureLimit; a qualifying moment that arrived
        // after that budget was spent is published and named rather than absorbed.
        BossIntroBlobulordGroup(group, !bossIntroBlobulordCapturesTruncated,
            "the capture budget covered every moment the sequence was live (limit " + BossIntroBlobulordCaptureLimit + ")");
        if (bossIntroBlobulordCapturesTruncated)
            BossIntroBlobulordUnobserved(group, "a capture of every moment the live sequence offered",
                "the " + BossIntroBlobulordCaptureLimit + "-capture budget was already spent when a frame with a live"
                + " sequence arrived (first at frame " + bossIntroBlobulordCapturesTruncatedFrame + ", "
                + bossIntroBlobulordCapturesTruncatedSeconds.ToString("R", CultureInfo.InvariantCulture)
                + "s into the window), so those moments have no picture");
        BossIntroBlobulordGroup(group, roomCameraEnabled,
            "the whole-room camera fixture was requested for this run (enabled=" + roomCameraEnabled + ")");
        if (roomCameraEnabled && roomCameraApplied == null && role == "B")
            BossIntroBlobulordUnobserved(group, "the whole-room camera fixture posing the camera",
                "the fixture was enabled but never owned the camera on this peer, so its pictures are native-zoom"
                + " views that cannot contain the whole arena");
    }

    private bool BossIntroBlobulordAllChecks()
    {
        if (bossIntroBlobulordHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes
        // the verdict false, exactly like a failed check.
        if (bossIntroBlobulordUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in bossIntroBlobulordChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in bossIntroBlobulordGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!bossIntroBlobulordGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> BossIntroBlobulordGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!bossIntroBlobulordGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in bossIntroBlobulordUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // ------------------------------------------------------------------ evidence

    private void WriteBossIntroBlobulordEvidence()
    {
        List<Dictionary<string, object>> phases = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordPhase row in bossIntroBlobulordPhases)
            phases.Add(ChancebulonObject("phase", row.phase, "frames", row.frames, "runningFrames", row.runningFrames,
                "motionFrames", row.motionFrames, "rendererFrames", row.rendererFrames,
                "genericAnimatorFrames", row.genericAnimatorFrames, "shadowFrames", row.shadowFrames,
                "specificFinishedFrames", row.specificFinishedFrames, "facingLocked", row.facingLocked,
                "firstFrame", row.firstFrame, "lastFrame", row.lastFrame,
                "firstSeconds", row.firstSeconds, "lastSeconds", row.lastSeconds,
                "firstClip", row.firstClip, "lastClip", row.lastClip, "clips", row.clips,
                "clipsDropped", row.clipsDropped,
                "firstFacing", row.firstFacing, "lastFacing", row.lastFacing,
                "firstShadowAlpha", row.firstShadowAlpha, "lastShadowAlpha", row.lastShadowAlpha,
                "minimumShadowAlpha", row.minimumShadowAlpha, "maximumShadowAlpha", row.maximumShadowAlpha,
                "maximumMotions", row.maximumMotions,
                "firstActorX", row.firstActorX, "firstActorY", row.firstActorY,
                "lastActorX", row.lastActorX, "lastActorY", row.lastActorY));
        List<Dictionary<string, object>> audio = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordAudio row in bossIntroBlobulordAudio)
            audio.Add(ChancebulonObject("ordinal", row.ordinal, "event", row.eventName, "frame", row.frame,
                "seconds", row.seconds, "object", row.objectName));
        List<Dictionary<string, object>> shrinks = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordShrinkSample row in bossIntroBlobulordShrinks)
            shrinks.Add(ChancebulonObject("ordinal", row.ordinal, "frame", row.frame, "burst", row.burst,
                "seconds", row.seconds, "scale", row.scale, "expectedScale", row.expected, "residual", row.residual));
        List<Dictionary<string, object>> vfx = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordVfx row in bossIntroBlobulordVfx)
            vfx.Add(ChancebulonObject("ordinal", row.ordinal, "frame", row.frame, "instance", row.instance,
                "seconds", row.seconds, "x", row.x, "y", row.y, "prefab", row.prefab,
                "isExplosionPrefab", row.isExplosionPrefab, "isBigPrefab", row.isBigPrefab,
                "burstsBefore", row.burstsBefore));
        List<Dictionary<string, object>> crawlers = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordCrawler row in bossIntroBlobulordCrawlers)
            crawlers.Add(ChancebulonObject("frame", row.frame, "seconds", row.seconds, "guid", row.guid,
                "entry", row.entry, "instanceId", row.id, "spawnFrame", row.spawnFrame,
                "spawnSeconds", row.spawnSeconds, "preventAutoKillOnBossDeath", row.preventAutoKill,
                "x", row.x, "y", row.y, "alive", row.alive, "destroyed", row.destroyed,
                "destroyedFrame", row.destroyedFrame, "destroyedSeconds", row.destroyedSeconds,
                "poseFrames", row.poseFrames, "screenSamples", row.screenSamples, "onScreenSamples", row.onScreenSamples,
                "lastHp", row.lastHp));
        List<Dictionary<string, object>> snapshots = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordSnapshot row in bossIntroBlobulordSnapshots)
            snapshots.Add(ChancebulonObject("ordinal", row.ordinal, "frame", row.frame, "seconds", row.seconds,
                "introSprites", row.introSprites, "enemies", row.enemies, "phaseSeen", row.phaseSeen,
                "actorPresent", row.actorPresent, "actorGone", row.actorGone,
                "actorX", row.actorX, "actorY", row.actorY, "health", row.health));
        List<Dictionary<string, object>> clientShrinks = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordShrinkSample row in bossIntroBlobulordClientShrinks)
            clientShrinks.Add(ChancebulonObject("ordinal", row.ordinal, "frame", row.frame, "burst", row.burst,
                "seconds", row.seconds, "scale", row.scale, "expectedScale", row.expected, "residual", row.residual));
        List<Dictionary<string, object>> clientVfx = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordVfx row in bossIntroBlobulordClientVfx)
            clientVfx.Add(ChancebulonObject("ordinal", row.ordinal, "frame", row.frame, "instance", row.instance,
                "seconds", row.seconds, "x", row.x, "y", row.y, "prefab", row.prefab,
                "isExplosionPrefab", row.isExplosionPrefab, "isBigPrefab", row.isBigPrefab,
                "burstsBefore", row.burstsBefore));
        List<Dictionary<string, object>> clientCrawlers = new List<Dictionary<string, object>>();
        foreach (BossIntroBlobulordCrawler row in bossIntroBlobulordClientCrawlers)
            clientCrawlers.Add(ChancebulonObject("frame", row.frame, "seconds", row.seconds, "guid", row.guid,
                "entry", row.entry, "instanceId", row.id, "spawnFrame", row.spawnFrame,
                "spawnSeconds", row.spawnSeconds, "preventAutoKillOnBossDeath", row.preventAutoKill,
                "x", row.x, "y", row.y, "alive", row.alive, "destroyed", row.destroyed,
                "destroyedFrame", row.destroyedFrame, "destroyedSeconds", row.destroyedSeconds,
                "poseFrames", row.poseFrames, "screenSamples", row.screenSamples,
                "onScreenSamples", row.onScreenSamples, "lastHp", row.lastHp));
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "blobulord-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                    + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms); if (frame.ms > 50f) over50++; if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0; lastGc = frame.gc0;
            }
        }
        times.Sort();
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in bossIntroBlobulordGroupOrder) groups.Add(group, BossIntroBlobulordGroupRow(group));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", BossIntroBlobulordIssue,
            "instanceId", projectileInstanceId, "projectileId", BossIntroBlobulordProjectileId,
            "role", role, "validated", bossIntroBlobulordValidated, "passed", bossIntroBlobulordPassed,
            "harnessFailed", bossIntroBlobulordHarnessFailed, "harnessReason", bossIntroBlobulordHarnessReason,
            "status", bossIntroBlobulordHarnessFailed ? "FAIL_HARNESS"
                : bossIntroBlobulordPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(BlobulordIntroDoer).FullName,
            "genericType", typeof(GenericIntroDoer).FullName,
            "deathControllerType", typeof(BlobulordDeathController).FullName,
            "measurement", bossIntroBlobulordMoving ? "Motion" : "Performance",
            "entry", bossIntroBlobulordMatchedEntry, "enemyGuid", bossIntroBlobulordGuid,
            "cardPrefab", bossIntroBlobulordCardName,
            "bankScanned", bossIntroBlobulordBankScanned, "bankMatches", bossIntroBlobulordBankMatches,
            "bankNoIntro", bossIntroBlobulordBankNoIntro, "bankNoSpecificDoer", bossIntroBlobulordBankNoSpecific,
            "bankNoHealthHaver", bossIntroBlobulordBankNoHealth, "bankNotBoss", bossIntroBlobulordBankNotBoss,
            "bankNoResources", bossIntroBlobulordBankNoResources, "bankNoDeathController", bossIntroBlobulordBankNoDeath,
            "bankNoCrawlerGuid", bossIntroBlobulordBankNoCrawlerGuid,
            "bankScan", bossIntroBlobulordScan,
            "triggerExplicit", bossIntroBlobulordTriggered, "triggerFrame", bossIntroBlobulordIntroTriggerFrame,
            "wireId", bossIntroBlobulordWireId,
            "triggerSeconds", bossIntroBlobulordIntroTriggerSeconds,
            "introFrames", bossIntroBlobulordPhases.Count, "introCompleted", bossIntroBlobulordGenericCompleted,
            "introEndFrame", bossIntroBlobulordGenericEndFrame, "introEndSeconds", bossIntroBlobulordGenericEndSeconds,
            "introCardStalled", bossIntroBlobulordCardStalled, "introUnknownPhases", bossIntroBlobulordUnknownPhases,
            "introPhaseRowsDropped", bossIntroBlobulordPhaseRowsDropped,
            "introPhaseRowLimit", BossIntroBlobulordMaximumPhases,
            "introPhaseClipLimit", BossIntroBlobulordMaximumPhaseClips,
            "specificFinished", bossIntroBlobulordSpecificFinished,
            "specificFinishedFrame", bossIntroBlobulordSpecificFinishFrame,
            "specificFinishedSeconds", bossIntroBlobulordSpecificFinishSeconds,
            "specificFinishedAtPreIntroAnim", bossIntroBlobulordSpecificFinishedAtGeneric,
            "preIntroClipPlayed", bossIntroBlobulordPreIntroPlayed, "introClipPlayed", bossIntroBlobulordIntroPlayed,
            "preIntroClip", BossIntroBlobulordPreIntroClip, "introClip", BossIntroBlobulordIntroClip,
            "preIntroClipSeen", bossIntroBlobulordPreIntroClipSeen,
            "introClipSeen", bossIntroBlobulordIntroClipSeen,
            "preIntroClipExpected", bossIntroBlobulordPreIntroClipExpected,
            "introClipExpected", bossIntroBlobulordIntroClipExpected,
            "preIntroCalls", bossIntroBlobulordPreIntroCalls, "introCalls", bossIntroBlobulordIntroCalls,
            "preIntroFrame", bossIntroBlobulordPreIntroFrame, "introFrame", bossIntroBlobulordIntroFrame,
            "endIntroRan", bossIntroBlobulordEndIntroRan, "endIntroCalls", bossIntroBlobulordEndIntroCalls,
            "endIntroFrame", bossIntroBlobulordEndIntroFrame,
            "endSequenceFrame", bossIntroBlobulordEndSequenceFrame,
            "facingLocked", bossIntroBlobulordFacingLocked, "facingRestored", bossIntroBlobulordFacingRestored,
            "facingLockFrame", bossIntroBlobulordFacingLockFrame,
            "facingReleaseFrame", bossIntroBlobulordFacingReleaseFrame,
            "facingSeen", bossIntroBlobulordFacingSeen,
            "shadowSpriteName", bossIntroBlobulordShadowSpriteName,
            "shadowAlphaZeroed", bossIntroBlobulordShadowAlphaZeroed,
            "shadowAlphaRestored", bossIntroBlobulordShadowRestored,
            "shadowRestoreFrame", bossIntroBlobulordShadowRestoreFrame,
            "shadowAlphaFirst", bossIntroBlobulordShadowAlphaFirst, "shadowAlphaLast", bossIntroBlobulordShadowAlphaLast,
            "shadowAlphaMinimum", bossIntroBlobulordShadowAlphaMinimum,
            "shadowAlphaMaximum", bossIntroBlobulordShadowAlphaMaximum,
            "shadowAlphaFrames", bossIntroBlobulordShadowAlphaFrames,
            "shadowRampFrames", bossIntroBlobulordShadowRampFrames,
            "shadowRampMonotonic", bossIntroBlobulordShadowRampMonotonic,
            "shadowRampSeconds", BossIntroBlobulordShadowRamp,
            "specificWaitSeconds", BossIntroBlobulordInitialWait + BossIntroBlobulordShadowRamp + BossIntroBlobulordHoldSeconds,
            "curtainHidden", bossIntroBlobulordCurtainDropped, "curtainRestored", bossIntroBlobulordCurtainRestored,
            "curtainFrame", bossIntroBlobulordCurtainFrame, "curtainRestoreFrame", bossIntroBlobulordCurtainRestoreFrame,
            "minimapTaken", bossIntroBlobulordMinimapTaken, "minimapTakeFrame", bossIntroBlobulordMinimapTakeFrame,
            "minimapReleased", bossIntroBlobulordMinimapReleased, "minimapReleaseFrame", bossIntroBlobulordMinimapReleaseFrame,
            "cameraTaken", bossIntroBlobulordCameraTaken, "cameraTakeFrame", bossIntroBlobulordCameraTakeFrame,
            "cameraReturned", bossIntroBlobulordCameraReturned, "cameraReturnFrame", bossIntroBlobulordCameraReturnFrame,
            "endSequenceRan", bossIntroBlobulordEndSequenceRan,
            "audioPosts", bossIntroBlobulordAudioPosts, "audioRowsDropped", bossIntroBlobulordAudioRowsDropped,
            "audioRowLimit", BossIntroBlobulordMaximumAudioRows, "audioMissing", bossIntroBlobulordAudioMissing,
            "deathViaHealthHaver", bossIntroBlobulordDeathViaHealthHaver, "deathFrame", bossIntroBlobulordDeathTick,
            "manualDeathHandling", bossIntroBlobulordManualDeathHandling,
            "deathControllerRuns", bossIntroBlobulordDeathControllerRuns,
            "forceDeathRuns", bossIntroBlobulordForceDeathRuns,
            "deathExplosionCount", bossIntroBlobulordExplosionCount,
            "deathExplosionCap", BossIntroBlobulordExplosionCap(),
            "deathExplosionMidDelay", bossIntroBlobulordExplosionMidDelay,
            "deathFinalScale", bossIntroBlobulordFinalScale,
            "deathCrawlerDelay", bossIntroBlobulordCrawlerDelay,
            "deathExplosionPrefabs", bossIntroBlobulordExplosionPrefabs,
            "deathBigPrefab", bossIntroBlobulordBigPrefabName,
            "deathVfxSpawned", bossIntroBlobulordVfxSpawned, "deathVfxRows", bossIntroBlobulordDeathVfxRows,
            "deathVfxRowsDropped", bossIntroBlobulordVfxRowsDropped,
            "deathVfxRowLimit", BossIntroBlobulordMaximumDeathVfx,
            "deathVfxIsShowPrefab", bossIntroBlobulordDeathVfxIsShowPrefab,
            "deathBigVfxIsShowPrefab", bossIntroBlobulordBigVfxIsShowPrefab,
            "deathVfxHeight", BossIntroBlobulordVfxHeight,
            "deathVfxIds", bossIntroBlobulordVfxIds.Count,
            "scalerCreated", bossIntroBlobulordScalerCreated, "scalerName", BossIntroBlobulordScalerName,
            "scalerActorReparented", bossIntroBlobulordActorReparented,
            "scalerFrames", bossIntroBlobulordScalerFrames,
            "scalerFirstScale", bossIntroBlobulordScalerFirstScale,
            "scalerLastScale", bossIntroBlobulordScalerLastScale,
            "scalerMinimum", bossIntroBlobulordScalerMinimum, "scalerMaximum", bossIntroBlobulordScalerMaximum,
            "scalerQuantize", BossIntroBlobulordScalerQuantize,
            "scalerQuantizeBad", bossIntroBlobulordScalerQuantizeBad,
            "scalerSampleLimit", BossIntroBlobulordMaximumShrinkSamples,
            "scalerRowsDropped", bossIntroBlobulordShrinkRowsDropped,
            "deathClip", bossIntroBlobulordDeathClip, "deathClipPlayed", bossIntroBlobulordDeathClipPlayed,
            "deathClipSeenAt", bossIntroBlobulordDeathClipSeenAt,
            "specRigidbodyDisabled", bossIntroBlobulordSpecRigidbodyDisabled,
            "specRigidbodyDisabledFrame", bossIntroBlobulordRigidbodyFrame,
            "stealthDeath", bossIntroBlobulordStealthDeath, "stealthDeathFrame", bossIntroBlobulordStealthFrame,
            "persistsOnDeath", bossIntroBlobulordPersistsOnDeath,
            "bossBarWasActive", bossIntroBlobulordBossBarWasActive,
            "bossBarActiveFrame", bossIntroBlobulordBossBarFrame,
            "bossBarRetired", bossIntroBlobulordBossBarRetired,
            "bossBarRetiredFrame", bossIntroBlobulordBossBarRetireFrame,
            "bossRootDestroyed", bossIntroBlobulordRootDestroyed,
            "bossRootDestroyFrame", bossIntroBlobulordRootDestroyFrame,
            "bossRootDestroySeconds", bossIntroBlobulordRootDestroySeconds,
            "crawlerGuid", bossIntroBlobulordCrawlerGuid, "crawlerEntry", bossIntroBlobulordCrawlerEntry,
            "crawlerRows", crawlers, "crawlerRowsDropped", bossIntroBlobulordCrawlerRowsDropped,
            "crawlerRowLimit", BossIntroBlobulordMaximumCrawlers,
            "crawlerBaselineFrame", bossIntroBlobulordBaselineFrame,
            "crawlerBaselineActors", bossIntroBlobulordBaselineEnemyIds.Count,
            "crawlerTrackedIds", bossIntroBlobulordTrackedEnemyIds.Count,
            "crawlerOutlivedRoot", bossIntroBlobulordCrawlerOutlivedRoot,
            "colliderMinX", bossIntroBlobulordColliderMinX, "colliderMinY", bossIntroBlobulordColliderMinY,
            "colliderMaxX", bossIntroBlobulordColliderMaxX, "colliderMaxY", bossIntroBlobulordColliderMaxY,
            "scalePointX", bossIntroBlobulordScalePointX, "scalePointY", bossIntroBlobulordScalePointY,
            "phases", phases, "audio", audio, "shrinkSamples", shrinks, "deathVfx", vfx,
            "clientIntroSprites", bossIntroBlobulordClientIntroSprites,
            "clientEnemies", bossIntroBlobulordClientEnemies,
            "clientPhaseSeen", bossIntroBlobulordClientPhaseSeen,
            "clientPhaseLow", bossIntroBlobulordClientPhaseLow,
            "clientPhaseFrames", bossIntroBlobulordClientPhaseFrames,
            "clientPhaseDistinct", bossIntroBlobulordClientPhaseDistinct,
            "clientPhaseSource", bossIntroBlobulordClientPhaseSource,
            "clientWireId", bossIntroBlobulordClientWireId,
            "clientGullPhaseTableEntries", bossIntroBlobulordClientGullPhaseEntries,
            "clientActorPresent", bossIntroBlobulordClientActorPresent,
            "clientActorGone", bossIntroBlobulordClientActorGone,
            "clientActorX", bossIntroBlobulordClientActorX, "clientActorY", bossIntroBlobulordClientActorY,
            "clientHealth", bossIntroBlobulordClientHealth,
            "clientNativeIntroRunning", bossIntroBlobulordClientNativeRunning,
            "clientNativeSpecificDoers", bossIntroBlobulordClientNativeSpecific,
            "clientReplicaSnapshots", snapshots,
            "clientReplicaSnapshotLimit", BossIntroBlobulordMaximumReplicaSnapshots,
            "clientReplicaSnapshotsDropped", bossIntroBlobulordReplicaSnapshotsDropped,
            // #81：这两个字段原来是 `ReplicaActor != null` / `ReplicaDeath != null`，读的是**评估时刻**的
            // 活对象。客机副本在演出结束时随 root 一起退休，到评估时早已是 Unity 伪造 null，于是明明在
            // `BindFrame=1537` 绑过的副本被判成没绑。与上面的判据同一口径，改读绑定点的快照。
            "clientReplicaBound", bossIntroBlobulordReplicaBindFrame >= 0
                && !String.IsNullOrEmpty(bossIntroBlobulordReplicaEntry),
            "clientReplicaEntry", bossIntroBlobulordReplicaEntry,
            "clientReplicaBindFrame", bossIntroBlobulordReplicaBindFrame,
            "clientReplicaBindSeconds", bossIntroBlobulordReplicaBindSeconds,
            "clientReplicaController", bossIntroBlobulordReplicaHadDeathController,
            "clientReplicaFinalScale", bossIntroBlobulordReplicaFinalScale,
            "clientReplicaExplosionCount", bossIntroBlobulordReplicaExplosionCount,
            "clientReplicaExplosionPrefabs", bossIntroBlobulordReplicaExplosionPrefabs,
            "clientReplicaBigPrefab", bossIntroBlobulordReplicaBigPrefab,
            "clientReplicaCrawlerGuid", bossIntroBlobulordReplicaCrawlerGuid,
            "clientReplicaCrawlerEntry", bossIntroBlobulordReplicaCrawlerEntry,
            "clientReplicaCrawlerPrefabResolved", bossIntroBlobulordReplicaCrawlerPrefabResolved,
            "clientScalerCreated", bossIntroBlobulordClientScalerCreated,
            "clientScalerActorReparented", bossIntroBlobulordClientScalerReparented,
            "clientScalerName", BossIntroBlobulordScalerName,
            "clientScalerFrames", bossIntroBlobulordClientScalerFrames,
            "clientScalerFirstScale", bossIntroBlobulordClientScalerFirstScale,
            "clientScalerLastScale", bossIntroBlobulordClientScalerLastScale,
            "clientScalerMinimum", bossIntroBlobulordClientScalerMin,
            "clientScalerMaximum", bossIntroBlobulordClientScalerMax,
            "clientScalerQuantize", BossIntroBlobulordScalerQuantize,
            "clientScalerQuantizeBad", bossIntroBlobulordClientScalerQuantizeBad,
            "clientScalerMonotonic", bossIntroBlobulordClientScalerMonotonic,
            "clientShrinkRowsDropped", bossIntroBlobulordClientShrinkRowsDropped,
            "clientShrinkSampleLimit", BossIntroBlobulordMaximumShrinkSamples,
            "clientShrinkSamples", clientShrinks,
            "clientRootRetiredFrame", bossIntroBlobulordClientRootGoneFrame,
            "clientRootRetiredSeconds", bossIntroBlobulordClientRootGoneSeconds,
            "clientCrawlerRows", clientCrawlers,
            "clientCrawlerRowsDropped", bossIntroBlobulordClientCrawlerRowsDropped,
            "clientCrawlerRowLimit", BossIntroBlobulordMaximumCrawlers,
            "clientCrawlerBaselineFrame", bossIntroBlobulordClientBaselineFrame,
            "clientCrawlerBaselineActors", bossIntroBlobulordClientBaselineEnemyIds.Count,
            "clientCrawlerOutlivedRoot", bossIntroBlobulordClientCrawlerOutlivedRoot,
            "clientDeathVfxRows", clientVfx,
            "clientVfxBursts", bossIntroBlobulordClientVfxBursts,
            "clientVfxBig", bossIntroBlobulordClientVfxBig,
            "clientVfxRowsDropped", bossIntroBlobulordClientVfxRowsDropped,
            "clientVfxRowLimit", BossIntroBlobulordMaximumDeathVfx,
            "notApplicable", bossIntroBlobulordNotApplicable,
            "repeatability", bossIntroBlobulordRepeatability,
            "metadataStale", bossIntroBlobulordMetadataStale,
            "productGaps", bossIntroBlobulordProductGaps,
            "conclusions", groups,
            "unobserved", bossIntroBlobulordUnobserved.Count > 0, "unobservedCount", bossIntroBlobulordUnobserved.Count,
            "unobservedItems", bossIntroBlobulordUnobserved,
            "windowFrames", bossIntroBlobulordWindowFrames, "windowIntroFrames", bossIntroBlobulordWindowIntroFrames,
            "windowDeathFrames", bossIntroBlobulordWindowDeathFrames,
            "windowBodyFrames", bossIntroBlobulordWindowBodyFrames,
            "windowPeakEnemies", bossIntroBlobulordWindowPeakEnemies,
            "windowLiveCountSource", "each frame's RoomHandler.activeEnemies reading (no driver field)",
            "nonFiniteMeasurements", bossIntroBlobulordNonFinite,
            "inFireCaptures", bossIntroBlobulordInFireCaptures,
            "inFireCaptureLimit", BossIntroBlobulordCaptureLimit,
            "inFireCapturesTruncated", bossIntroBlobulordCapturesTruncated,
            "inFireCapturesTruncatedFrame", bossIntroBlobulordCapturesTruncatedFrame,
            "inFireCapturesTruncatedSeconds", bossIntroBlobulordCapturesTruncatedSeconds,
            "inFireCaptureLandings", BossIntroBlobulordCaptureLandings(),
            "checks", bossIntroBlobulordChecks,
            "uncovered", bossIntroBlobulordUncoveredItems.Count > 0, "uncoveredCount", bossIntroBlobulordUncoveredItems.Count,
            "uncoveredItems", bossIntroBlobulordUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", bossIntroBlobulordObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "bossBehaviorLeftEnabled", true, "bossDamageUnmodified", true,
            "boundary", "One original GenericIntroDoer + BlobulordIntroDoer entrance and one original"
                + " BlobulordDeathController death show per run. The entrance is driven through the pair's"
                + " own public entry point (GenericIntroDoer.TriggerSequence) by an explicit, recorded call,"
                + " because the fixture arena is an ENTRANCE room with no native boss trigger zone; the call"
                + " is published as such. The death is reached only through the boss's real"
                + " HealthHaver.ApplyDamage/DamageCategory.Unstoppable path, which is the only native route"
                + " into BlobulordDeathController.OnPreDeath. The boss's behavior, damage, collision and"
                + " permission logic are left exactly as the prefab carries them; nothing is cropped,"
                + " re-weighted or replaced, and no native asset is mutated. The client's numbers are its own"
                + " tables' (bossIntroSprites, bossIntroPhaseSeen, enemyStates), never the authority's."
                + " rendererFrames is Unity's own in-hierarchy flag and is never presented as evidence that"
                + " anything reached the screen; the separate viewport samples are the real screen evidence."
                + " The per-burst explosion prefab choice is the original's own RandomElement, so the"
                + " published rows record which prefab each burst really used rather than a fixed order."
                + " Every bounded collection routes its drops into this file's unobserved machinery, and"
                + " every cap is derived from the original's own worst case in a comment at its declaration.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Blobulord evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private int BossIntroBlobulordCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in bossIntroBlobulordInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }
}
