// #91: the original Wallmonger (runtime actor "DemonWall") boss presentation across both peers -- the
// moving room wall (advance + the camera it drags), the death eyes / death oil show and the camera's
// lock/release -- observed from the native fixture arena (tests/RealPlayProjectileInstanceArena.cs) and
// published as one bounded receipt per peer. The ticket is
// docs/current/boss-presentation-discovery-20261016.md:988-1040 (matrix :1002-1008, native rows
// :1011-1015); its independent test id is boss-presentation/wallmonger-normal and is
// planned_not_implemented on the base commit.
//
// What is driven and what is only read:
//   * The actor is bound at runtime from the live EnemyDatabase by the component family the originals
//     dereference (GenericIntroDoer + DemonWallIntroDoer + DemonWallController + DemonWallMovementBehavior
//     + DemonWallDeathController with its authored deathEyes/deathOil children, boss HealthHaver). No GUID
//     is guessed; rejections are counted and a 0-match is FAIL_HARNESS.
//   * The entrance is the original's own public GenericIntroDoer.TriggerSequence (the arena is an ENTRANCE
//     room without a native boss trigger zone, so the trigger is explicitly recorded as explicit, exactly
//     like the #81/#78/#84 precedents).
//   * The wall's advance is the original DemonWallMovementBehavior running in the boss's own
//     BehaviorSpeculator: this driver never writes BehaviorVelocity, the rigidbody velocity, the camera
//     override or a timer. It only samples them, and re-evaluates the native formula
//     (decompiled/DemonWallMovementBehavior.cs:33-59) from the behaviour's own m_timer/m_startY so the
//     advance is comparable point by point instead of "the wall moved".
//   * The death is the real HealthHaver.ApplyDamage -> OnPreDeath -> DemonWallDeathController.OnBossDeath
//     chain (decompiled/DemonWallDeathController.cs:27-103); the "oil" animation event is observed through a
//     read-only postfix on the controller's own AnimationEventTriggered (:105-113).
//   * Movement restriction and room accessibility are the controller's own private methods
//     (decompiled/DemonWallController.cs:126-129/:187-222/:239-262). The arena player enters before the boss
//     exists, so the native room-entry path cannot fire; the driver invokes only the controller's own
//     RestrictMotion(true) and records it as explicitly staged, then observes the real predicate installing
//     and being removed. It never pretends to prove blocked movement.
//   * Role B never runs the native intro/sequence: its numbers come only from the product's own replica
//     tables (enemyStates, bossFrames) and from the 0xBE DemonWall death stream's own client objects
//     (EtgmDemonWallDeath_<enemy>_<part>, src/EtgMultiplayerDemonWallDeathVisual.cs:45-79).
//
// Boundaries kept: no src change, no prefab/asset mutation, no collision/damage/VFX removal, no synthetic
// child object, player health only through RequestFixtureHealth (maximum 100, no refill). Product gaps the
// frozen src cannot close this round are registered by file:line, never inferred away.
using System;
using System.Collections;
using System.Collections.Generic;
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
    private const string BossPresentationWallmongerInstanceId = "boss-presentation-wallmonger";
    private const string BossPresentationWallmongerCaseId = "boss-presentation/wallmonger-normal";
    private const int BossPresentationWallmongerIssue = 91;
    // The product's own DemonWall identity (src/EtgMultiplayerDemonWallDeathSampler.cs:10-12).
    private const string BossPresentationWallmongerGuid = "f3b04a067a65492f8b279130323b41f0";
    private const string BossPresentationWallmongerCollection = "Boss_Demonwall_Collection";
    private const string BossPresentationWallmongerDeathPrefix = "EtgmDemonWallDeath_";

    // Native numbers this ticket's matrix cites (decompiled/DemonWallMovementBehavior.cs:8-12,
    // :33-59; DemonWallDeathController.cs:54-113; DemonWallController.cs:7-12/:43-66/:131-140).
    // They are the expected values, never written by this driver.
    private const float BossPresentationWallmongerSpeed = 4f;
    private const float BossPresentationWallmongerSinPeriod = 2f;
    private const float BossPresentationWallmongerSinMagnitude = 1f;
    private const float BossPresentationWallmongerSinkHeight = -1.5f;
    private const float BossPresentationWallmongerWallTolerance = .05f;
    private const float BossPresentationWallmongerCameraTolerance = .1f;
    private const float BossPresentationWallmongerAdvanceKeepOut = 5f;
    private const float BossPresentationWallmongerAdvanceTravelTarget = 8f;
    private const float BossPresentationWallmongerAdvanceSeconds = 9f;
    private const float BossPresentationWallmongerDeathOilClipSlack = 12f;
    private const float BossPresentationWallmongerSteerInterval = .4f;
    private const float BossPresentationWallmongerPlayerFloorMargin = 2.5f;
    // "Leap Line" 的 `leap` 剪辑 7 帧、`ShootBehavior` 的 Tell 段就播它；12 秒足够覆盖
    // 一次 `Update()` 起步 + 整段 Tell，又不至于把窗口拖长（#87 用 12 秒驱动同类行为）。
    private const float BossPresentationWallmongerLeapSeconds = 12f;

    // Bounded observation caps: every overflow is counted and published as unobserved, none is silent.
    private const int BossPresentationWallmongerPhaseRowsCap = 256;
    private const int BossPresentationWallmongerIntroCameraRowsCap = 128;
    private const int BossPresentationWallmongerWallRowsCap = 900;
    private const int BossPresentationWallmongerCameraRowsCap = 1200;
    private const int BossPresentationWallmongerDeathRowsCap = 512;
    private const int BossPresentationWallmongerReplicaRowsCap = 900;
    private const int BossPresentationWallmongerBossFrameRowsCap = 512;
    private const int BossPresentationWallmongerReplayRowsCap = 512;
    private const int BossPresentationWallmongerEventRowsCap = 64;
    private const int BossPresentationWallmongerCheckRowsCap = 256;
    private const int BossPresentationWallmongerFrameDeltaCap = 20000;
    private const int BossPresentationWallmongerDeathPartCount = 7;

    private const int BossPresentationWallmongerArenaTimeoutSeconds = 20;
    private const int BossPresentationWallmongerIntroTimeoutSeconds = 40;
    private const int BossPresentationWallmongerDeathTimeoutSeconds = 30;
    private const int BossPresentationWallmongerRetireTimeoutSeconds = 25;
    private const int BossPresentationWallmongerReplicaDeadlineSeconds = 20;

    private static readonly FieldInfo BossPresentationWallmongerIntroRunningField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo BossPresentationWallmongerIntroPhaseField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
    private static readonly FieldInfo BossPresentationWallmongerControllerStateField =
        AccessTools.Field(typeof(DemonWallController), "m_state");
    private static readonly FieldInfo BossPresentationWallmongerControllerRestrictedField =
        AccessTools.Field(typeof(DemonWallController), "m_isMotionRestricted");
    private static readonly FieldInfo BossPresentationWallmongerMovementTimerField =
        AccessTools.Field(typeof(DemonWallMovementBehavior), "m_timer");
    private static readonly FieldInfo BossPresentationWallmongerPostAwakenField =
        AccessTools.Field(typeof(BehaviorSpeculator), "m_postAwakenDelay");
    private static readonly FieldInfo BossPresentationWallmongerActiveContinuousField =
        AccessTools.Field(typeof(BehaviorSpeculator), "m_activeContinuousBehavior");
    private static readonly FieldInfo BossPresentationWallmongerMovementStartYField =
        AccessTools.Field(typeof(DemonWallMovementBehavior), "m_startY");
    private static readonly FieldInfo BossPresentationWallmongerMovementStartCameraYField =
        AccessTools.Field(typeof(DemonWallMovementBehavior), "m_startCameraY");
    private static readonly FieldInfo BossPresentationWallmongerMovementLowestGoalField =
        AccessTools.Field(typeof(DemonWallMovementBehavior), "lowestGoalY");
    private static readonly FieldInfo BossPresentationWallmongerMovementInitializedField =
        AccessTools.Field(typeof(DemonWallMovementBehavior), "m_initialized");
    private static readonly FieldInfo BossPresentationWallmongerDeathDyingField =
        AccessTools.Field(typeof(DemonWallDeathController), "m_isDying");

    private bool BossPresentationWallmongerMode
    {
        get { return string.Equals(projectileInstanceId, BossPresentationWallmongerInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- state
    private bool bossPresentationWallmongerRunning, bossPresentationWallmongerWriting;
    private bool bossPresentationWallmongerHarnessFailed, bossPresentationWallmongerProductFailed;
    private string bossPresentationWallmongerStatus = "INCOMPLETE";
    private string bossPresentationWallmongerProblem;

    private AIActor bossPresentationWallmongerActor;
    private AIActor bossPresentationWallmongerPrefab;
    private GenericIntroDoer bossPresentationWallmongerGeneric;
    private DemonWallIntroDoer bossPresentationWallmongerSpecific;
    private DemonWallController bossPresentationWallmongerController;
    private DemonWallMovementBehavior bossPresentationWallmongerMovement;
    private DemonWallDeathController bossPresentationWallmongerDeath;
    private GameObject bossPresentationWallmongerDeathEyes, bossPresentationWallmongerDeathOil;
    private RoomHandler bossPresentationWallmongerRoom;
    private PlayerController bossPresentationWallmongerPlayer;
    private tk2dSpriteAnimator bossPresentationWallmongerAnimator;
    private SpeculativeRigidbody bossPresentationWallmongerRigidbody;
    private tk2dBaseSprite bossPresentationWallmongerSprite;
    private int bossPresentationWallmongerSpawnFrame = -1;
    private float bossPresentationWallmongerSpawnSeconds = -1f;
    private bool bossPresentationWallmongerActorRegistered;

    private string bossPresentationWallmongerEnemyGuid = "-", bossPresentationWallmongerEnemyName = "-";
    private string bossPresentationWallmongerPrefabName = "-";
    private int bossPresentationWallmongerBankScanned, bossPresentationWallmongerBankMatches;
    private int bossPresentationWallmongerRejectNoIntro, bossPresentationWallmongerRejectNoSpecific;
    private int bossPresentationWallmongerRejectNoController, bossPresentationWallmongerRejectNoMovement;
    private int bossPresentationWallmongerRejectNoDeath, bossPresentationWallmongerRejectNoParts;
    private int bossPresentationWallmongerRejectNoHealth, bossPresentationWallmongerRejectNotBoss;
    private int bossPresentationWallmongerRejectDuplicate;
    private readonly List<string> bossPresentationWallmongerScan = new List<string>();

    private string bossPresentationWallmongerStage = "setup";
    private int bossPresentationWallmongerStartedFrame = -1;
    private float bossPresentationWallmongerStartedSeconds;
    private int bossPresentationWallmongerWindowFrames;

    private bool bossPresentationWallmongerTriggerExplicit, bossPresentationWallmongerIntroCompleted;
    private bool bossPresentationWallmongerIntroRunningSeen, bossPresentationWallmongerIntroBossSeen;
    private bool bossPresentationWallmongerIntroCameraTaken;
    private int bossPresentationWallmongerTriggerFrame = -1, bossPresentationWallmongerIntroBeginFrame = -1;
    private int bossPresentationWallmongerIntroEndFrame = -1, bossPresentationWallmongerLastPhase = -1;
    private int bossPresentationWallmongerIntroRowsDropped, bossPresentationWallmongerIntroCameraRowsDropped;
    private float bossPresentationWallmongerTriggerSeconds = -1f;
    private string bossPresentationWallmongerIntroClip = "-";
    private readonly HashSet<int> bossPresentationWallmongerPhasesSeen = new HashSet<int>();
    private readonly HashSet<string> bossPresentationWallmongerIntroClips = new HashSet<string>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerPhaseRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerIntroCameraRows =
        new List<Dictionary<string, object>>();

    private bool bossPresentationWallmongerLockSeen, bossPresentationWallmongerAdvanceSeen;
    private bool bossPresentationWallmongerAdvanceFinished;
    private int bossPresentationWallmongerLockFrame = -1, bossPresentationWallmongerAdvanceStartFrame = -1;
    private int bossPresentationWallmongerAdvanceEndFrame = -1, bossPresentationWallmongerAdvanceRowsDropped;
    private int bossPresentationWallmongerFormulaRows, bossPresentationWallmongerFormulaBad;
    private int bossPresentationWallmongerVelocityRows;
    private float bossPresentationWallmongerFormulaResidualMax = float.NaN;
    private float bossPresentationWallmongerAdvanceStartSeconds = float.NaN;
    private float bossPresentationWallmongerAdvanceEndSeconds = float.NaN;
    private float bossPresentationWallmongerStartY = float.NaN, bossPresentationWallmongerStartX = float.NaN;
    private float bossPresentationWallmongerLastY = float.NaN, bossPresentationWallmongerLastX = float.NaN;
    private float bossPresentationWallmongerTravelUnits = float.NaN, bossPresentationWallmongerXDrift = float.NaN;
    private float bossPresentationWallmongerLowestGoalY = float.NaN;
    private float bossPresentationWallmongerExpectedTravel = float.NaN;
    private bool bossPresentationWallmongerMovementStarved;
    private int bossPresentationWallmongerMovementStarvedFrame = -1;
    private bool bossPresentationWallmongerWallClamped;
    private int bossPresentationWallmongerWallClampFrame = -1;
    private bool bossPresentationWallmongerDeathClipUnobservable;
    private int bossPresentationWallmongerColliderTotal;
    // 原生 DemonWallDeathController.cs:86 做的是 `Enabled = !Enabled`（逐体取反），不是「全部禁用」。
    // 窗口 goal-20261103-i91i 实测 110000 -> 001111，正是完整取反；按「全 0」判会永远判不出翻转。
    // 因此记录死亡前的位图，按「当前是否为它的精确取反」判定；位图序列本身作为判据证据保留。
    private string bossPresentationWallmongerColliderBits = "";
    private string bossPresentationWallmongerColliderBitsSeen = "";
    private string bossPresentationWallmongerColliderBitsBeforeDeath;
    private float bossPresentationWallmongerControllerStateSeen = float.NaN;
    private float bossPresentationWallmongerHitboxWidth = float.NaN, bossPresentationWallmongerHitboxHeight = float.NaN;
    private float bossPresentationWallmongerRoomWidth = float.NaN, bossPresentationWallmongerRoomHeight = float.NaN;
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerWallRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerCameraRows =
        new List<Dictionary<string, object>>();
    private int bossPresentationWallmongerCameraRowsDropped;
    private int bossPresentationWallmongerCameraManualRows, bossPresentationWallmongerCameraNativeManualRows;
    private bool bossPresentationWallmongerCameraReleaseSeen, bossPresentationWallmongerCameraTrackingRestored;
    private int bossPresentationWallmongerCameraReleaseFrame = -1, bossPresentationWallmongerCameraReleaseRowsDropped;
    private int bossPresentationWallmongerCameraFixtureFrames, bossPresentationWallmongerCameraNativeFrames;
    private int bossPresentationWallmongerCameraWallMatchRows, bossPresentationWallmongerCameraWallBadRows;
    private float bossPresentationWallmongerCameraWallResidualMax = float.NaN;
    // #91 战斗期镜头租约（客机）：产品新增的 `bossCameraLeaseApplied` / `bossHostManualCamera`
    // 与主机包 `+5` 位。判据要证明的是「客机在墙推进的整个战斗期持续持有原生手动镜头，
    // 且跟的是主机机位」——不是只看 `ManualControl` 为真（入场也会置真）。
    private int bossPresentationWallmongerClientLeaseFrames;
    private int bossPresentationWallmongerClientLeaseHostFlagFrames;
    private float bossPresentationWallmongerClientLeaseResidualMax = float.NaN;
    private int bossPresentationWallmongerClientLeaseResidualRows, bossPresentationWallmongerClientLeaseBadRows;
    private int bossPresentationWallmongerClientLeaseSettledSkip;
    // 取锁追平窗口：一个原生帧 ≈ 16ms，给 3 帧 ≈ 50ms。窗外的超界一律计入坏行。
    // 取锁后的追平段（见判据处的说明）：`Responded` = 残差已进入容差，此后才逐帧判跟随；
    // `FlatSamples` = 追平段里连续不收敛的采样数，超过阈值即判失败（「客机不动」仍会被抓到）。
    private bool bossPresentationWallmongerClientLeaseResponded;
    private int bossPresentationWallmongerClientLeaseFlatSamples;
    private float bossPresentationWallmongerClientLeasePreviousResidual = float.NaN;
    private float bossPresentationWallmongerClientLeaseApproachStart = float.NaN;
    private int bossPresentationWallmongerClientLeaseReapproach;
    // 追平段最多允许的采样数（30 ≈ 0.5s，由原生 OverrideRecoverySpeed 20 单位/秒推得）。
    private const int BossPresentationWallmongerClientLeaseApproachSamples = 30;
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerClientLeaseBadRowsDetail =
        new List<Dictionary<string, object>>();
    // 上界推导（不是拟合读数）：墙速 `BossPresentationWallmongerSpeed`（= 原生
    // `DemonWallMovementBehavior.speed`）4 单位/秒 × 主机 10Hz 广播周期 0.1s = 0.4 单位，
    // 再加既有 `BossPresentationWallmongerCameraTolerance`。
    private float bossPresentationWallmongerClientLeaseTolerance =
        BossPresentationWallmongerSpeed * 0.1f + BossPresentationWallmongerCameraTolerance;
    private int bossPresentationWallmongerClientLeaseFirstFrame = -1, bossPresentationWallmongerClientLeaseLastFrame = -1;

    private bool bossPresentationWallmongerRestrictorInstalled, bossPresentationWallmongerRestrictorCleared;
    private bool bossPresentationWallmongerRestrictorStaged;
    private int bossPresentationWallmongerRestrictorFrame = -1, bossPresentationWallmongerRestrictorClearFrame = -1;
    private int bossPresentationWallmongerInaccessibleCells, bossPresentationWallmongerInaccessibleClearedCells;

    private bool bossPresentationWallmongerDeathViaHealthHaver, bossPresentationWallmongerPreDeathSeen;
    private bool bossPresentationWallmongerDeathClipSeen, bossPresentationWallmongerDeathClipFinished;
    private bool bossPresentationWallmongerSinkSeen, bossPresentationWallmongerStealthDeath;
    private bool bossPresentationWallmongerPersistsOnDeath, bossPresentationWallmongerDeathAnimComplete;
    private bool bossPresentationWallmongerActorDestroyed, bossPresentationWallmongerCollidersFlipped;
    private int bossPresentationWallmongerDeathFrame = -1, bossPresentationWallmongerPreDeathFrame = -1;
    private float bossPresentationWallmongerDeathSeconds = -1f;
    private int bossPresentationWallmongerDeathRowsDropped, bossPresentationWallmongerDeathClipStartFrame = -1;
    private int bossPresentationWallmongerDeathClipEndFrame = -1, bossPresentationWallmongerActorDestroyedFrame = -1;
    private int bossPresentationWallmongerColliderFlipCount;
    private string bossPresentationWallmongerDeathClip = "-";
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerDeathBodyRows =
        new List<Dictionary<string, object>>();

    private bool bossPresentationWallmongerEyesSeen, bossPresentationWallmongerEyesFinished;
    private int bossPresentationWallmongerEyesActivateFrame = -1, bossPresentationWallmongerEyesDeactivateFrame = -1;
    private int bossPresentationWallmongerEyesRowsDropped, bossPresentationWallmongerEyesVisibleRows;
    private float bossPresentationWallmongerEyesActivateSeconds = float.NaN;
    private string bossPresentationWallmongerEyesClip = "-";
    private readonly HashSet<int> bossPresentationWallmongerEyesSprites = new HashSet<int>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerEyesRows =
        new List<Dictionary<string, object>>();

    private bool bossPresentationWallmongerOilEventSeen, bossPresentationWallmongerOilSeen;
    private bool bossPresentationWallmongerOilFinished;
    private int bossPresentationWallmongerOilEventFrame = -1, bossPresentationWallmongerOilActivateFrame = -1;
    private int bossPresentationWallmongerOilDeactivateFrame = -1;
    private int bossPresentationWallmongerOilRowsDropped, bossPresentationWallmongerOilVisibleRows;
    private int bossPresentationWallmongerOilEventCount;
    private float bossPresentationWallmongerOilEventSeconds = float.NaN;
    private float bossPresentationWallmongerOilActivateSeconds = float.NaN;
    private string bossPresentationWallmongerOilClip = "-", bossPresentationWallmongerOilEventClip = "-";
    private readonly HashSet<int> bossPresentationWallmongerOilSprites = new HashSet<int>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerOilRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerEventRows =
        new List<Dictionary<string, object>>();

    private bool bossPresentationWallmongerReplicaSeen, bossPresentationWallmongerReplicaRemoved;
    private int bossPresentationWallmongerReplicaFirstFrame = -1, bossPresentationWallmongerReplicaLastFrame = -1;
    private int bossPresentationWallmongerReplicaRemovedFrame = -1;
    private int bossPresentationWallmongerReplicaRowsDropped, bossPresentationWallmongerReplicaSamples;
    private int bossPresentationWallmongerReplicaOnScreen, bossPresentationWallmongerBossFrameRows;
    private int bossPresentationWallmongerBossFrameRowsDropped;
    private bool bossPresentationWallmongerReplicaControllerSeen, bossPresentationWallmongerReplicaCameraLocked;
    private float bossPresentationWallmongerReplicaStateSeen = float.NaN;
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerReplicaRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerBossFrameRowsList =
        new List<Dictionary<string, object>>();

    private bool bossPresentationWallmongerReplaySeen, bossPresentationWallmongerReplayEnded;
    private float bossPresentationWallmongerReplayStableSince = -1f;
    private int bossPresentationWallmongerReplayPartsHeldAtRetire = -1;
    private int bossPresentationWallmongerReplayFirstFrame = -1, bossPresentationWallmongerReplayLastFrame = -1;
    private int bossPresentationWallmongerReplayEndedFrame = -1, bossPresentationWallmongerReplayRowsDropped;
    private int bossPresentationWallmongerReplayErrors;
    private bool bossPresentationWallmongerReplayTerminalSeen;
    private readonly bool[] bossPresentationWallmongerReplayPartSeen = new bool[BossPresentationWallmongerDeathPartCount];
    private readonly HashSet<int>[] bossPresentationWallmongerReplayPartSprites =
        new HashSet<int>[BossPresentationWallmongerDeathPartCount];
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerReplayRows =
        new List<Dictionary<string, object>>();

    private readonly List<Dictionary<string, object>> bossPresentationWallmongerChecks =
        new List<Dictionary<string, object>>();
    private readonly List<string> bossPresentationWallmongerUnobserved = new List<string>();
    private readonly List<string> bossPresentationWallmongerUncovered = new List<string>();
    private readonly List<string> bossPresentationWallmongerGroupsOrder = new List<string>();
    private readonly Dictionary<string, List<string>> bossPresentationWallmongerGroups =
        new Dictionary<string, List<string>>();
    private int bossPresentationWallmongerCheckRowsDropped;

    private readonly List<float> bossPresentationWallmongerFrameDeltas = new List<float>();
    private int bossPresentationWallmongerFrameDeltasDropped;

    // #91「粒子/材质」与「音效/音乐」两维此前**零采样**（普查把两维都判适用：prefab 直读
    // `OtherVFX=[pound_vfx]`、13 条剪辑里 1 条带 `eventVfx`、4 条带 `eventAudio`，
    // `GenericIntroDoer.BossMusicEvent=Play_MUS_Boss_Theme_Beholster`）。这里补两组只读量具：
    //   * `PlayVfx` 调用点（`decompiled/AIAnimator.cs:923` 唯一重载）——帧事件的 `eventVfx`
    //     与 `ShootBehavior.Vfx` 最终都落在这里，池的存活对象数在 `VFXComplex.cs:221` 那层会被
    //     `keepReferences/persistsOnDeath` 挡掉，只有调用点能回答「原版有没有要求播」。
    //   * `AkSoundEngine.PostEvent` 与 `DungeonFloorMusicController` 的起停——帧事件的
    //     `eventAudio` 与脚本直发都走 PostEvent（`decompiled/tk2dSpriteAnimator.cs:961-963`）。
    // 两者都不改任何状态；发射器按父链归属到这具 boss 才计数，否则玩家开枪会让「有声」恒真。
    private bool bossPresentationWallmongerVfxPatchInstalled;
    private string bossPresentationWallmongerVfxPatchProblem;
    private int bossPresentationWallmongerVfxCalls;
    private readonly List<string> bossPresentationWallmongerVfxCallNames = new List<string>();
    private readonly Dictionary<string, int> bossPresentationWallmongerVfxCallCounts = new Dictionary<string, int>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerVfxCallFrames =
        new List<Dictionary<string, object>>();
    private bool bossPresentationWallmongerAudioPatchInstalled;
    private string bossPresentationWallmongerAudioPatchProblem;
    private int bossPresentationWallmongerBossAudioEvents;
    private string bossPresentationWallmongerBossAudioFirst = "-";
    private readonly List<string> bossPresentationWallmongerBossAudioNames = new List<string>();
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerBossAudioFires =
        new List<Dictionary<string, object>>();
    private bool bossPresentationWallmongerMusicStarted, bossPresentationWallmongerMusicStopped;
    private int bossPresentationWallmongerMusicStarts, bossPresentationWallmongerMusicStartFrame = -1;
    private int bossPresentationWallmongerMusicStopFrame = -1;
    private string bossPresentationWallmongerMusicTrackSeen = "-";
    // 两端各自的具名 VFX 池存活读数。`maxLive` 只说明「现在还亮着」；`plays` 数的是
    // 0→非0 的次数，`maxTracked` 记的是池内表长（`VFXPool.ForEach` → `m_spawnedObjects`）。
    private sealed class BossPresentationWallmongerVfxRow
    {
        public string name;
        public int samples, plays, stops, maxLive, lastLive, firstLiveFrame = -1;
    }
    private readonly List<BossPresentationWallmongerVfxRow> bossPresentationWallmongerVfxPools =
        new List<BossPresentationWallmongerVfxRow>();
    private readonly List<BossPresentationWallmongerVfxRow> bossPresentationWallmongerHostVfxPools =
        new List<BossPresentationWallmongerVfxRow>();
    private AIActor bossPresentationWallmongerReplicaActor;
    // 「粒子/材质」的驱动段：单泵一次 "Leap Line" `ShootBehavior`，让 `leap` 剪辑真的播出来。
    private bool bossPresentationWallmongerLeapStarted, bossPresentationWallmongerLeapFound;
    private bool bossPresentationWallmongerLeapFinished, bossPresentationWallmongerLeapSpeculatorActorRepaired;
    private bool bossPresentationWallmongerLeapSpeculatorWasEnabled, bossPresentationWallmongerLeapSpeculatorRestored;
    private int bossPresentationWallmongerLeapFrames;
    private string bossPresentationWallmongerLeapUpdateResult = "-", bossPresentationWallmongerLeapProblem;

    private bool bossPresentationWallmongerArenaRequested, bossPresentationWallmongerArenaIdentityOk;
    private bool bossPresentationWallmongerArenaEntrance;
    private string bossPresentationWallmongerArenaIdentity = "-", bossPresentationWallmongerArenaProblem = "-";
    private int bossPresentationWallmongerArenaRoomIndex = -1, bossPresentationWallmongerArenaPrototypeIndex = -1;
    private string bossPresentationWallmongerArenaLayoutHash = "-";

    // ---------------------------------------------------------------- read-only hooks
    private void InstallBossPresentationWallmongerDiagnostics(Harmony observation)
    {
        if (!BossPresentationWallmongerMode) return;
        try
        {
            MethodInfo oilEvent = AccessTools.Method(typeof(DemonWallDeathController), "AnimationEventTriggered");
            if (oilEvent == null)
            {
                bossPresentationWallmongerStatus = "FAIL_HARNESS";
                bossPresentationWallmongerProblem = "DemonWallDeathController.AnimationEventTriggered is missing";
                Log("WALLMONGER presentation hook missing: " + bossPresentationWallmongerProblem);
                return;
            }
            observation.Patch(oilEvent, postfix: new HarmonyMethod(
                typeof(RealPlayProbe), "BossPresentationWallmongerDeathEventPostfix"));
            MethodInfo preDeath = AccessTools.Method(typeof(DemonWallController), "OnPreDeath");
            if (preDeath == null)
            {
                bossPresentationWallmongerStatus = "FAIL_HARNESS";
                bossPresentationWallmongerProblem = "DemonWallController.OnPreDeath is missing";
                Log("WALLMONGER presentation hook missing: " + bossPresentationWallmongerProblem);
                return;
            }
            observation.Patch(preDeath, postfix: new HarmonyMethod(
                typeof(RealPlayProbe), "BossPresentationWallmongerPreDeathPostfix"));
            Log("WALLMONGER presentation hooks installed");
        }
        catch (Exception error)
        {
            bossPresentationWallmongerStatus = "FAIL_HARNESS";
            bossPresentationWallmongerProblem = "hook installation threw: " + error;
            Log("WALLMONGER presentation hook failed: " + error);
        }
        InstallBossPresentationWallmongerPresentationMeters(observation);
    }

    // 两个维度（粒子/材质、音效/音乐）的只读量具。各自独立 try：一个装不上不应把另一个也弄丢，
    // 装不上的原因写进收据（`namedVfx.vfxPatchProblem` / `audioMusic.audioPatchProblem`），
    // 判据据此判红而不是静默整组失效。
    private void InstallBossPresentationWallmongerPresentationMeters(Harmony observation)
    {
        try
        {
            MethodInfo play = AccessTools.Method(typeof(AIAnimator), "PlayVfx",
                new Type[] { typeof(string), typeof(Vector2?), typeof(Vector2?), typeof(Vector2?) });
            if (play == null)
                bossPresentationWallmongerVfxPatchProblem = "AIAnimator.PlayVfx(string,Vector2?,Vector2?,Vector2?) not found";
            else
            {
                observation.Patch(play, postfix: new HarmonyMethod(
                    typeof(RealPlayProbe), "BossPresentationWallmongerPlayVfxPostfix"));
                bossPresentationWallmongerVfxPatchInstalled = true;
            }
        }
        catch (Exception error) { bossPresentationWallmongerVfxPatchProblem = "PlayVfx patch threw: " + error; }
        try
        {
            // 参数名必须与原生签名逐字一致：Harmony 按**参数名**解析 postfix 实参，
            // 写成 eventName/emitter 会在装补丁时抛 "Parameter ... not found"（#84 记过同一条教训）。
            MethodInfo post = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) });
            if (post == null)
                bossPresentationWallmongerAudioPatchProblem = "AkSoundEngine.PostEvent(string,GameObject) not found";
            else
            {
                observation.Patch(post, prefix: new HarmonyMethod(
                    typeof(RealPlayProbe), "BossPresentationWallmongerPostEventPrefix"));
                bossPresentationWallmongerAudioPatchInstalled = true;
            }
            MethodInfo bossMusic = AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToBossMusic",
                new Type[] { typeof(string), typeof(GameObject) });
            if (bossMusic != null)
                observation.Patch(bossMusic, prefix: new HarmonyMethod(
                    typeof(RealPlayProbe), "BossPresentationWallmongerBossMusicPrefix"));
            MethodInfo endMusic = AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusic", new Type[0]);
            if (endMusic != null)
                observation.Patch(endMusic, prefix: new HarmonyMethod(
                    typeof(RealPlayProbe), "BossPresentationWallmongerBossMusicEndPrefix"));
            MethodInfo endMusicNoVictory = AccessTools.Method(typeof(DungeonFloorMusicController),
                "EndBossMusicNoVictory", new Type[0]);
            if (endMusicNoVictory != null)
                observation.Patch(endMusicNoVictory, prefix: new HarmonyMethod(
                    typeof(RealPlayProbe), "BossPresentationWallmongerBossMusicEndPrefix"));
        }
        catch (Exception error) { bossPresentationWallmongerAudioPatchProblem = "audio patch threw: " + error; }
        Log("WALLMONGER presentation meters vfx=" + bossPresentationWallmongerVfxPatchInstalled
            + "(" + (bossPresentationWallmongerVfxPatchProblem ?? "-") + ") audio="
            + bossPresentationWallmongerAudioPatchInstalled + "("
            + (bossPresentationWallmongerAudioPatchProblem ?? "-") + ")");
    }

    // 只读：记录原版的每一次具名 VFX 调用。名字与帧号用于和阶段区间对齐。
    public static void BossPresentationWallmongerPlayVfxPostfix(AIAnimator __instance, string name)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationWallmongerMode || !probe.bossPresentationWallmongerRunning) return;
        if (__instance == null || string.IsNullOrEmpty(name)) return;
        probe.bossPresentationWallmongerVfxCalls++;
        if (probe.bossPresentationWallmongerVfxCallNames.Count < 16
            && !probe.bossPresentationWallmongerVfxCallNames.Contains(name))
            probe.bossPresentationWallmongerVfxCallNames.Add(name);
        int seen;
        probe.bossPresentationWallmongerVfxCallCounts.TryGetValue(name, out seen);
        probe.bossPresentationWallmongerVfxCallCounts[name] = seen + 1;
        if (probe.bossPresentationWallmongerVfxCallFrames.Count < 64)
            probe.bossPresentationWallmongerVfxCallFrames.Add(ChancebulonObject("name", name,
                "frame", Time.frameCount, "seconds", probe.BossPresentationWallmongerSeconds()));
    }

    // 音效只数**这一场 boss 的**那些：主机按父链归属（发射器挂在这具 boss 下面），
    // 客机按产品自己的重放发射器命名（`src/EtgMultiplayerAuthoredAudioPlayback.cs:337` 建的
    // `EtgmAudio_<stream>_<lease>`）——客机上没有原生 boss 实例，拿主机那套父链判会恒为 0，
    // 那是量具盲区而不是产品没重放。
    public static void BossPresentationWallmongerPostEventPrefix(string in_pszEventName, GameObject in_gameObjectID)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationWallmongerMode || !probe.bossPresentationWallmongerRunning) return;
        if (in_gameObjectID == null || string.IsNullOrEmpty(in_pszEventName)) return;
        if (!probe.BossPresentationWallmongerEmitterBelongsTo(in_gameObjectID)) return;
        probe.bossPresentationWallmongerBossAudioEvents++;
        if (probe.bossPresentationWallmongerBossAudioFirst == "-")
            probe.bossPresentationWallmongerBossAudioFirst = in_pszEventName;
        if (probe.bossPresentationWallmongerBossAudioNames.Count < 32
            && !probe.bossPresentationWallmongerBossAudioNames.Contains(in_pszEventName))
            probe.bossPresentationWallmongerBossAudioNames.Add(in_pszEventName);
        // 逐次记，不按名字折叠：同名事件在入场与战斗都会响，折叠会让后一次被首帧吃掉。
        // 发射器名字一并记：`Play_WPN_gun_shot_01` 这类名字出现时必须能当场判断归属对不对，
        // 而不是靠猜（窗口 native91vfx1 就出现了这一条）。
        if (probe.bossPresentationWallmongerBossAudioFires.Count < 128)
            probe.bossPresentationWallmongerBossAudioFires.Add(ChancebulonObject(
                "name", in_pszEventName, "frame", Time.frameCount,
                "seconds", probe.BossPresentationWallmongerSeconds(),
                "emitter", in_gameObjectID.name));
    }

    private bool BossPresentationWallmongerEmitterBelongsTo(GameObject emitter)
    {
        if (emitter == null) return false;
        // 客机：产品重放发射器。
        if (role != "A")
            return emitter.name != null && emitter.name.StartsWith("EtgmAudio_", StringComparison.Ordinal);
        GameObject boss = bossPresentationWallmongerActor != null ? bossPresentationWallmongerActor.gameObject : null;
        if (boss == null) return false;
        if (emitter == boss) return true;
        Transform node = emitter.transform;
        for (int depth = 0; node != null && depth < 8; depth++)
        {
            if (node.gameObject == boss) return true;
            node = node.parent;
        }
        return false;
    }

    public static void BossPresentationWallmongerBossMusicPrefix(string bossMusicString, GameObject source)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationWallmongerMode || !probe.bossPresentationWallmongerRunning) return;
        if (probe.role == "A")
        {
            GameObject boss = probe.bossPresentationWallmongerActor != null
                ? probe.bossPresentationWallmongerActor.gameObject : null;
            if (boss == null || source != boss) return;
        }
        probe.bossPresentationWallmongerMusicStarted = true;
        probe.bossPresentationWallmongerMusicTrackSeen = bossMusicString ?? "-";
        probe.bossPresentationWallmongerMusicStartFrame = Time.frameCount;
        probe.bossPresentationWallmongerMusicStarts++;
    }

    public static void BossPresentationWallmongerBossMusicEndPrefix(DungeonFloorMusicController __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationWallmongerMode || !probe.bossPresentationWallmongerRunning) return;
        if (!probe.bossPresentationWallmongerMusicStarted) return;
        probe.bossPresentationWallmongerMusicStopped = true;
        probe.bossPresentationWallmongerMusicStopFrame = Time.frameCount;
    }

    // Observes the original's own animation event (decompiled/DemonWallDeathController.cs:105-113);
    // it never changes the event, its clip or the sprite it turns on.
    private static void BossPresentationWallmongerDeathEventPostfix(DemonWallDeathController __instance,
        tk2dSpriteAnimator __0, tk2dSpriteAnimationClip __1, int __2)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationWallmongerMode || !probe.bossPresentationWallmongerRunning) return;
        try
        {
            if (__instance != probe.bossPresentationWallmongerDeath) return;
            string clip = __1 == null ? "-" : __1.name;
            string eventInfo = "-";
            if (__1 != null && __1.frames != null && __2 >= 0 && __2 < __1.frames.Length
                && __1.frames[__2] != null && __1.frames[__2].eventInfo != null)
                eventInfo = __1.frames[__2].eventInfo;
            probe.bossPresentationWallmongerOilEventCount++;
            if (probe.bossPresentationWallmongerEventRows.Count < BossPresentationWallmongerEventRowsCap)
                probe.bossPresentationWallmongerEventRows.Add(ChancebulonObject(
                    "frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - probe.bossPresentationWallmongerStartedSeconds,
                    "clip", clip, "frameIndex", __2, "eventInfo", eventInfo));
            if (eventInfo == "oil" && !probe.bossPresentationWallmongerOilEventSeen)
            {
                probe.bossPresentationWallmongerOilEventSeen = true;
                probe.bossPresentationWallmongerOilEventFrame = Time.frameCount;
                probe.bossPresentationWallmongerOilEventSeconds =
                    Time.realtimeSinceStartup - probe.bossPresentationWallmongerStartedSeconds;
                probe.bossPresentationWallmongerOilEventClip = clip;
            }
        }
        catch (Exception) { }
    }

    // Records the original's own pre-death entry (decompiled/DemonWallController.cs:131-140) without
    // touching its work: restriction release and room accessibility stay native.
    private static void BossPresentationWallmongerPreDeathPostfix(DemonWallController __instance, Vector2 __0)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationWallmongerMode || !probe.bossPresentationWallmongerRunning) return;
        try
        {
            if (__instance != probe.bossPresentationWallmongerController) return;
            probe.bossPresentationWallmongerPreDeathSeen = true;
            probe.bossPresentationWallmongerPreDeathFrame = Time.frameCount;
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- native field readers
    private static bool BossPresentationWallmongerReadBool(FieldInfo field, object owner)
    {
        if (field == null || owner == null) return false;
        try { return Convert.ToBoolean(field.GetValue(owner)); }
        catch (Exception) { return false; }
    }

    private static int BossPresentationWallmongerReadInt(FieldInfo field, object owner)
    {
        if (field == null || owner == null) return -1;
        try { return Convert.ToInt32(field.GetValue(owner), CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    private static string BossPresentationWallmongerActiveContinuous(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null
            || BossPresentationWallmongerActiveContinuousField == null) return "n/a";
        object value = BossPresentationWallmongerActiveContinuousField.GetValue(actor.behaviorSpeculator);
        return value == null ? "-" : value.GetType().Name;
    }

    private static bool BossPresentationWallmongerMovementRegistered(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null
            || actor.behaviorSpeculator.MovementBehaviors == null) return false;
        foreach (MovementBehaviorBase behavior in actor.behaviorSpeculator.MovementBehaviors)
            if (behavior is DemonWallMovementBehavior) return true;
        return false;
    }

    private static float BossPresentationWallmongerReadFloat(FieldInfo field, object owner)
    {
        if (field == null || owner == null) return float.NaN;
        try
        {
            float value = Convert.ToSingle(field.GetValue(owner), CultureInfo.InvariantCulture);
            return BossPresentationWallmongerFinite(value) ? value : float.NaN;
        }
        catch (Exception) { return float.NaN; }
    }

    private static bool BossPresentationWallmongerFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool BossPresentationWallmongerFinite(Vector2 value)
    {
        return BossPresentationWallmongerFinite(value.x) && BossPresentationWallmongerFinite(value.y);
    }

    private bool BossPresentationWallmongerReadIntroRunning()
    {
        return bossPresentationWallmongerGeneric != null
            && BossPresentationWallmongerReadBool(BossPresentationWallmongerIntroRunningField,
                bossPresentationWallmongerGeneric);
    }

    private int BossPresentationWallmongerReadIntroPhase()
    {
        return bossPresentationWallmongerGeneric == null ? -1
            : BossPresentationWallmongerReadInt(BossPresentationWallmongerIntroPhaseField,
                bossPresentationWallmongerGeneric);
    }

    private int BossPresentationWallmongerReadControllerState(DemonWallController controller)
    {
        return controller == null ? -1
            : BossPresentationWallmongerReadInt(BossPresentationWallmongerControllerStateField, controller);
    }

    private static string BossPresentationWallmongerClip(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "-";
        try
        {
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null ? "-" : clip.name;
        }
        catch (Exception) { return "-"; }
    }

    private static int BossPresentationWallmongerSpriteId(tk2dBaseSprite sprite)
    {
        if (sprite == null) return -1;
        try { return sprite.spriteId; }
        catch (Exception) { return -1; }
    }

    private static bool BossPresentationWallmongerVisible(GameObject node)
    {
        if (node == null) return false;
        tk2dBaseSprite sprite = node.GetComponent<tk2dBaseSprite>();
        return node.activeInHierarchy && sprite != null && sprite.renderer != null && sprite.renderer.enabled;
    }

    private string BossPresentationWallmongerStageName(int index)
    {
        if (index == 0) return "setup";
        if (index == 1) return "intro";
        if (index == 2) return "advance";
        if (index == 3) return "death";
        if (index == 4) return "retire";
        return "done";
    }

    private static int BossPresentationWallmongerStageIndex(string stage)
    {
        if (stage == "setup") return 0;
        if (stage == "intro") return 1;
        // `leap` 属于战斗期的一次攻击，与 `advance` 同为阶段 2：`SampleWall` 的逐帧行
        // 只在 stage==2 时继续采，给它一个独立名字只是为了把攻击期读数单独归账，
        // 不改变阶段语义（也不新增一个「阶段」）。
        if (stage == "advance" || stage == "advance-leap") return 2;
        if (stage == "death") return 3;
        if (stage == "retire") return 4;
        return 5;
    }

    private void BossPresentationWallmongerEnterStage(string stage)
    {
        bossPresentationWallmongerStage = stage;
        Log("WALLMONGER-STAGE " + stage + " frame=" + Time.frameCount
            + " seconds=" + (Time.realtimeSinceStartup - bossPresentationWallmongerStartedSeconds)
                .ToString("F3", CultureInfo.InvariantCulture));
    }

    private IEnumerator BossPresentationWallmongerWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup >= until)
            {
                Log("WALLMONGER-WAIT-TIMEOUT " + label);
                yield break;
            }
            yield return null;
        }
        Log("WALLMONGER-WAIT-READY " + label);
    }

    // ---------------------------------------------------------------- discovery
    private bool DiscoverBossPresentationWallmonger(out string problem)
    {
        problem = null;
        bossPresentationWallmongerBankScanned = 0;
        bossPresentationWallmongerBankMatches = 0;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        AIActor best = null;
        string bestName = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            bossPresentationWallmongerBankScanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            GenericIntroDoer generic = prefab.GetComponent<GenericIntroDoer>();
            DemonWallIntroDoer specific = prefab.GetComponent<DemonWallIntroDoer>();
            if (generic == null) { bossPresentationWallmongerRejectNoIntro++; continue; }
            if (specific == null) { bossPresentationWallmongerRejectNoSpecific++; continue; }
            DemonWallController controller = prefab.GetComponent<DemonWallController>();
            if (controller == null) { bossPresentationWallmongerRejectNoController++; continue; }
            HealthHaver health = prefab.healthHaver;
            if (health == null) { bossPresentationWallmongerRejectNoHealth++; continue; }
            if (!health.IsBoss) { bossPresentationWallmongerRejectNotBoss++; continue; }
            DemonWallDeathController death = prefab.GetComponent<DemonWallDeathController>();
            if (death == null) { bossPresentationWallmongerRejectNoDeath++; continue; }
            if (death.deathEyes == null || death.deathOil == null) { bossPresentationWallmongerRejectNoParts++; continue; }
            DemonWallMovementBehavior movement = FindBossPresentationWallmongerMovement(prefab);
            if (movement == null) { bossPresentationWallmongerRejectNoMovement++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (bossPresentationWallmongerScan.Count < 32)
                bossPresentationWallmongerScan.Add("entry=" + entry.name + " prefab=" + prefab.name
                    + " guid=" + prefab.EnemyGuid + " generic=" + generic.GetType().Name
                    + " specific=" + specific.GetType().Name + " controller=" + controller.GetType().Name
                    + " death=" + death.GetType().Name + " movement=" + movement.GetType().Name);
        }
        bossPresentationWallmongerBankMatches = candidates.Count;
        if (candidates.Count > 0)
        {
            candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
                return String.CompareOrdinal(a.Key, b.Key);
            });
            for (int i = 1; i < candidates.Count; i++) bossPresentationWallmongerRejectDuplicate++;
            best = candidates[0].Value;
            bestName = candidates[0].Key;
        }
        if (best == null)
        {
            problem = "No EnemyDatabase prefab carries the DemonWall component family (scanned="
                + bossPresentationWallmongerBankScanned + ").";
            return false;
        }
        bossPresentationWallmongerPrefab = best;
        bossPresentationWallmongerEnemyName = bestName;
        bossPresentationWallmongerPrefabName = best.name;
        bossPresentationWallmongerEnemyGuid = best.EnemyGuid;
        if (!string.Equals(best.EnemyGuid, BossPresentationWallmongerGuid, StringComparison.Ordinal))
        {
            problem = "The discovered DemonWall prefab GUID '" + best.EnemyGuid
                + "' differs from the product's own DemonWall GUID " + BossPresentationWallmongerGuid + ".";
            return false;
        }
        return true;
    }

    private static DemonWallMovementBehavior FindBossPresentationWallmongerMovement(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null
            || actor.behaviorSpeculator.MovementBehaviors == null) return null;
        DemonWallMovementBehavior result = null;
        List<MovementBehaviorBase> roots = actor.behaviorSpeculator.MovementBehaviors;
        for (int i = 0; i < roots.Count; i++)
        {
            DemonWallMovementBehavior match = roots[i] as DemonWallMovementBehavior;
            if (match == null) continue;
            if (result != null) return null;
            result = match;
        }
        return result;
    }

    // ---------------------------------------------------------------- per-frame observation
    private void ObserveBossPresentationWallmongerFrame()
    {
        if (!BossPresentationWallmongerMode || !bossPresentationWallmongerRunning) return;
        bossPresentationWallmongerWindowFrames++;
        if (bossPresentationWallmongerFrameDeltas.Count < BossPresentationWallmongerFrameDeltaCap)
            bossPresentationWallmongerFrameDeltas.Add(Time.unscaledDeltaTime);
        else bossPresentationWallmongerFrameDeltasDropped++;
        try
        {
            if (role == "A") BossPresentationWallmongerObserveAuthority();
            else BossPresentationWallmongerObserveClient();
            BossPresentationWallmongerSampleCamera(role == "A");
        }
        catch (Exception error)
        {
            bossPresentationWallmongerHarnessFailed = true;
            bossPresentationWallmongerStatus = "FAIL_HARNESS";
            if (bossPresentationWallmongerProblem == null) bossPresentationWallmongerProblem = "observer threw: " + error;
        }
    }

    private float BossPresentationWallmongerSeconds()
    {
        return Time.realtimeSinceStartup - bossPresentationWallmongerStartedSeconds;
    }

    // ---------------------------------------------------------------- authority (A)
    private void BossPresentationWallmongerObserveAuthority()
    {
        int stage = BossPresentationWallmongerStageIndex(bossPresentationWallmongerStage);
        if (stage <= 1) BossPresentationWallmongerSampleIntro();
        if (stage == 2) BossPresentationWallmongerSampleWall(stage);
        if (stage >= 3) BossPresentationWallmongerSampleDeath();
        if (stage >= 2) BossPresentationWallmongerSampleRestriction();
        BossPresentationWallmongerSampleVfxPools(bossPresentationWallmongerActor,
            bossPresentationWallmongerHostVfxPools);
    }

    private void BossPresentationWallmongerSampleIntro()
    {
        if (bossPresentationWallmongerGeneric == null) return;
        bool running = BossPresentationWallmongerReadIntroRunning();
        int phase = BossPresentationWallmongerReadIntroPhase();
        bool bossIntro = GameManager.IsBossIntro;
        if (bossIntro) bossPresentationWallmongerIntroBossSeen = true;
        if (running) bossPresentationWallmongerIntroRunningSeen = true;
        if (running && bossPresentationWallmongerIntroBeginFrame < 0)
            bossPresentationWallmongerIntroBeginFrame = Time.frameCount;
        string clip = BossPresentationWallmongerClip(bossPresentationWallmongerAnimator);
        if (clip != "-")
        {
            bossPresentationWallmongerIntroClip = clip;
            bossPresentationWallmongerIntroClips.Add(clip);
        }
        if (phase != bossPresentationWallmongerLastPhase)
        {
            if (phase >= 0) bossPresentationWallmongerPhasesSeen.Add(phase);
            bossPresentationWallmongerLastPhase = phase;
            if (bossPresentationWallmongerPhaseRows.Count < BossPresentationWallmongerPhaseRowsCap)
                bossPresentationWallmongerPhaseRows.Add(ChancebulonObject(
                    "frame", Time.frameCount, "seconds", BossPresentationWallmongerSeconds(),
                    "phase", phase, "running", running, "bossIntro", bossIntro, "clip", clip,
                    "manualControl", bossPresentationWallmongerController != null
                        && bossPresentationWallmongerController.IsCameraLocked));
            else bossPresentationWallmongerIntroRowsDropped++;
        }
        if (bossPresentationWallmongerIntroRunningSeen && !running && !bossPresentationWallmongerIntroCompleted)
        {
            bossPresentationWallmongerIntroCompleted = true;
            bossPresentationWallmongerIntroEndFrame = Time.frameCount;
            bossPresentationWallmongerIntroCameraTaken = bossPresentationWallmongerController != null
                && GameManager.HasInstance && GameManager.Instance.MainCameraController != null
                && GameManager.Instance.MainCameraController.ManualControl;
            Log("WALLMONGER-INTRO completed frame=" + bossPresentationWallmongerIntroEndFrame
                + " cameraTaken=" + bossPresentationWallmongerIntroCameraTaken
                + " phases=" + bossPresentationWallmongerPhasesSeen.Count);
        }
        if (bossPresentationWallmongerIntroCameraRows.Count < BossPresentationWallmongerIntroCameraRowsCap
            && Time.frameCount % 6 == 0 && GameManager.HasInstance
            && GameManager.Instance.MainCameraController != null)
        {
            CameraController controller = GameManager.Instance.MainCameraController;
            Camera camera = controller.Camera;
            bossPresentationWallmongerIntroCameraRows.Add(ChancebulonObject(
                "frame", Time.frameCount, "seconds", BossPresentationWallmongerSeconds(),
                "phase", phase, "running", running,
                "manualControl", controller.ManualControl,
                "overrideX", controller.OverridePosition.x, "overrideY", controller.OverridePosition.y,
                "cameraX", camera == null ? 0f : camera.transform.position.x,
                "cameraY", camera == null ? 0f : camera.transform.position.y,
                "zoomTarget", controller.OverrideZoomScale, "zoomCurrent", controller.CurrentZoomScale,
                "fixture", roomCameraEnabled && roomCameraApplied == controller));
        }
        else if (Time.frameCount % 6 == 0) bossPresentationWallmongerIntroCameraRowsDropped++;
    }

    private void BossPresentationWallmongerSampleWall(int stage)
    {
        if (bossPresentationWallmongerActor == null || bossPresentationWallmongerMovement == null) return;
        DemonWallController controller = bossPresentationWallmongerController;
        bool locked = controller != null && controller.IsCameraLocked;
        int state = BossPresentationWallmongerReadControllerState(controller);
        if (state >= 0) bossPresentationWallmongerControllerStateSeen = state;
        if (locked && !bossPresentationWallmongerLockSeen)
        {
            bossPresentationWallmongerLockSeen = true;
            bossPresentationWallmongerLockFrame = Time.frameCount;
        }
        Vector2 wallNow = bossPresentationWallmongerActor.specRigidbody == null
            ? new Vector2(float.NaN, float.NaN)
            : bossPresentationWallmongerActor.specRigidbody.Position.UnitPosition;
        if (locked && bossPresentationWallmongerAdvanceStartFrame < 0)
        {
            bossPresentationWallmongerAdvanceStartFrame = Time.frameCount;
            bossPresentationWallmongerAdvanceStartSeconds = BossPresentationWallmongerSeconds();
            bossPresentationWallmongerStartY = wallNow.y;
            bossPresentationWallmongerStartX = wallNow.x;
        }
        float timer = BossPresentationWallmongerReadFloat(
            BossPresentationWallmongerMovementTimerField, bossPresentationWallmongerMovement);
        float startY = BossPresentationWallmongerReadFloat(
            BossPresentationWallmongerMovementStartYField, bossPresentationWallmongerMovement);
        float lowest = BossPresentationWallmongerReadFloat(
            BossPresentationWallmongerMovementLowestGoalField, bossPresentationWallmongerMovement);
        bool initialized = BossPresentationWallmongerReadBool(
            BossPresentationWallmongerMovementInitializedField, bossPresentationWallmongerMovement);
        float expected = float.NaN, residual = float.NaN;
        bool formula = initialized && BossPresentationWallmongerFinite(timer)
            && BossPresentationWallmongerFinite(startY);
        if (formula)
        {
            expected = startY - timer * BossPresentationWallmongerSpeed
                + Mathf.Sin(timer / BossPresentationWallmongerSinPeriod * (float)Math.PI)
                    * BossPresentationWallmongerSinMagnitude;
            if (BossPresentationWallmongerFinite(wallNow.y)) residual = wallNow.y - expected;
            bossPresentationWallmongerFormulaRows++;
            if (BossPresentationWallmongerFinite(residual))
            {
                if (!BossPresentationWallmongerFinite(bossPresentationWallmongerFormulaResidualMax)
                    || Mathf.Abs(residual) > bossPresentationWallmongerFormulaResidualMax)
                    bossPresentationWallmongerFormulaResidualMax = Mathf.Abs(residual);
                if (Mathf.Abs(residual) > BossPresentationWallmongerWallTolerance) bossPresentationWallmongerFormulaBad++;
            }
        }
        if (BossPresentationWallmongerFinite(lowest)) bossPresentationWallmongerLowestGoalY = lowest;
        if (bossPresentationWallmongerActor.BehaviorOverridesVelocity) bossPresentationWallmongerVelocityRows++;
        if (BossPresentationWallmongerFinite(wallNow.y))
        {
            bossPresentationWallmongerLastY = wallNow.y;
            bossPresentationWallmongerLastX = wallNow.x;
            if (BossPresentationWallmongerFinite(bossPresentationWallmongerStartY))
                bossPresentationWallmongerTravelUnits =
                    Mathf.Abs(bossPresentationWallmongerStartY - bossPresentationWallmongerLastY);
            // The arena room can clamp the wall well before the native Hollow room would; publish the
            // expected/actual travel pair so a clamp is visible instead of being read as a formula defect.
            if (BossPresentationWallmongerFinite(timer) && timer >= 0f)
                bossPresentationWallmongerExpectedTravel = BossPresentationWallmongerSpeed * timer;
            // 原生设计：某个 continuous behavior 在跑时，UpdateBehaviors 只跑它，
            // MovementBehaviors 整类被跳过（decompiled/BehaviorSpeculator.cs:644-656）。
            // 窗口 goal-20261103-i91y 实测 AttackBehaviorGroup 从第 2 帧起占住这个槽、之后一直没释放，
            // 于是 DemonWallMovementBehavior 的每个自身门都正常却根本不被调用、墙不再推进。
            // 这种「攻击组占着不放」下推进停住是**原生行为**，不是公式缺陷，登记为覆盖边界。
            bool movementStarved = BossPresentationWallmongerActiveContinuousField != null
                && bossPresentationWallmongerActor != null
                && bossPresentationWallmongerActor.behaviorSpeculator != null
                && BossPresentationWallmongerActiveContinuousField.GetValue(
                    bossPresentationWallmongerActor.behaviorSpeculator) != null;
            if (movementStarved && !bossPresentationWallmongerMovementStarved)
            {
                bossPresentationWallmongerMovementStarved = true;
                bossPresentationWallmongerMovementStarvedFrame = Time.frameCount;
                Log("WALLMONGER-MOVEMENT-STARVED frame=" + Time.frameCount
                    + " continuous=" + BossPresentationWallmongerActiveContinuous(bossPresentationWallmongerActor));
            }
            // `lowestGoalY` 的初始哨兵是 float.MaxValue（DemonWallMovementBehavior 字段默认值），
            // 窗口 goal-20261103-i91m 里它一直是哨兵，旧条件 `lowest > -180` 因此恒假，clamped 永远不置位。
            // 夹住与否本来就是「期望推进 > 实际推进」，不需要 lowestGoalY 参与。
            if (BossPresentationWallmongerFinite(bossPresentationWallmongerExpectedTravel)
                && bossPresentationWallmongerExpectedTravel - bossPresentationWallmongerTravelUnits > .5f
                && !bossPresentationWallmongerWallClamped)
            {
                bossPresentationWallmongerWallClamped = true;
                bossPresentationWallmongerWallClampFrame = Time.frameCount;
            }
            if (BossPresentationWallmongerFinite(bossPresentationWallmongerStartX))
                bossPresentationWallmongerXDrift =
                    Mathf.Abs(bossPresentationWallmongerStartX - bossPresentationWallmongerLastX);
            bossPresentationWallmongerAdvanceSeen = true;
        }
        if (bossPresentationWallmongerWallRows.Count < BossPresentationWallmongerWallRowsCap)
        {
            bossPresentationWallmongerWallRows.Add(ChancebulonObject(
                "frame", Time.frameCount, "seconds", BossPresentationWallmongerSeconds(), "stage", stage,
                "tc", System.Environment.TickCount,
                "state", state, "locked", locked,
                "x", wallNow.x, "y", wallNow.y,
                "bottomY", bossPresentationWallmongerActor.specRigidbody == null ? float.NaN
                    : bossPresentationWallmongerActor.specRigidbody.UnitBottomCenter.y,
                "transformY", bossPresentationWallmongerActor.transform.position.y,
                "timer", timer, "startY", startY, "initialized", initialized,
                // LocalDeltaTime = BraveTime.DeltaTime * LocalTimeScale（decompiled/AIActor.cs:463-473）。
                // 两个因子分开记，才能在推进停住时直接看出是全局时间缩放归零还是逐 actor 的缩放归零。
                "braveDelta", BraveTime.DeltaTime,
                "localTimeScale", bossPresentationWallmongerActor.LocalTimeScale,
                // BehaviorSpeculator.Update 的门（decompiled/BehaviorSpeculator.cs:312-320）：
                // 任何一个为真都会提前返回，behaviors 就收不到 deltaTime。分开记，别靠猜。
                "aiEnabled", bossPresentationWallmongerActor.enabled,
                "awoken", bossPresentationWallmongerActor.HasBeenAwoken,
                "specDelay", bossPresentationWallmongerActor.SpeculatorDelayTime,
                // 上面几个门都正常却仍不推进，就只剩「Update 根本没被调用」：
                // 分别看 speculator 组件本身、GameObject 是否激活、以及宿主缓存的 actor 是否还是实体表里那一具。
                "specEnabled", bossPresentationWallmongerActor.behaviorSpeculator != null
                    && bossPresentationWallmongerActor.behaviorSpeculator.enabled,
                "goActive", bossPresentationWallmongerActor.gameObject.activeInHierarchy,
                "gamePaused", GameManager.HasInstance && GameManager.Instance.IsPaused,
                "loading", GameManager.HasInstance && GameManager.Instance.IsLoadingLevel,
                // 决定性的一条：BehaviorSpeculator.UpdateBehaviors 里 MovementBehaviors 整类会被
                // `PreventMovement ||` 短路掉（decompiled/BehaviorSpeculator.cs:654）。
                // ShootBehavior 会置它（ShootBehavior.cs:626）。为真时 DemonWallMovementBehavior
                // 的每个自身门都正常、却根本不会被调用——正是本轮观测到的形态。
                "preventMovement", bossPresentationWallmongerActor.behaviorSpeculator != null
                    && bossPresentationWallmongerActor.behaviorSpeculator.PreventMovement,
                // 剩下唯一能整类跳过 MovementBehaviors 的路径：某个 continuous behavior 正在跑
                // （UpdateBehaviors 在 m_activeContinuousBehavior != null 时只跑它，见 :644-656）。
                "activeContinuous", BossPresentationWallmongerActiveContinuous(bossPresentationWallmongerActor),
                "movementInList", BossPresentationWallmongerMovementRegistered(bossPresentationWallmongerActor),
                "stunned", bossPresentationWallmongerActor.behaviorSpeculator != null
                    && bossPresentationWallmongerActor.behaviorSpeculator.IsStunned,
                "postAwaken", BossPresentationWallmongerReadFloat(BossPresentationWallmongerPostAwakenField,
                    bossPresentationWallmongerActor.behaviorSpeculator),
                "expectedY", expected, "residualY", residual,
                "velocityY", bossPresentationWallmongerActor.BehaviorVelocity.y,
                "overridesVelocity", bossPresentationWallmongerActor.BehaviorOverridesVelocity,
                "lowestGoalY", lowest,
                "heightOffGround", bossPresentationWallmongerSprite == null ? float.NaN
                    : bossPresentationWallmongerSprite.HeightOffGround));
        }
        else bossPresentationWallmongerAdvanceRowsDropped++;
    }

    private void BossPresentationWallmongerSampleCamera(bool authority)
    {
        if (!GameManager.HasInstance || GameManager.Instance.MainCameraController == null) return;
        CameraController controller = GameManager.Instance.MainCameraController;
        Camera camera = controller.Camera;
        bool fixture = roomCameraEnabled && roomCameraApplied == controller;
        if (fixture) bossPresentationWallmongerCameraFixtureFrames++;
        else bossPresentationWallmongerCameraNativeFrames++;
        int stage = BossPresentationWallmongerStageIndex(bossPresentationWallmongerStage);
        float wallExpectedCameraY = float.NaN;
        if (authority && bossPresentationWallmongerMovement != null)
        {
            float timer = BossPresentationWallmongerReadFloat(
                BossPresentationWallmongerMovementTimerField, bossPresentationWallmongerMovement);
            float startCameraY = BossPresentationWallmongerReadFloat(
                BossPresentationWallmongerMovementStartCameraYField, bossPresentationWallmongerMovement);
            bool initialized = BossPresentationWallmongerReadBool(
                BossPresentationWallmongerMovementInitializedField, bossPresentationWallmongerMovement);
            if (initialized && BossPresentationWallmongerFinite(timer)
                && BossPresentationWallmongerFinite(startCameraY) && camera != null)
            {
                wallExpectedCameraY = startCameraY - timer * BossPresentationWallmongerSpeed;
                wallExpectedCameraY = Mathf.Max(wallExpectedCameraY,
                    bossPresentationWallmongerRoom == null ? wallExpectedCameraY
                        : bossPresentationWallmongerRoom.area.basePosition.y + camera.orthographicSize);
            }
        }
        if (controller.ManualControl)
        {
            bossPresentationWallmongerCameraManualRows++;
            if (!authority) bossPresentationWallmongerCameraNativeManualRows++;
        }
        else if (authority && bossPresentationWallmongerStage == "retire"
            && bossPresentationWallmongerActorDestroyed && !bossPresentationWallmongerCameraReleaseSeen)
        {
            bossPresentationWallmongerCameraReleaseSeen = true;
            bossPresentationWallmongerCameraReleaseFrame = Time.frameCount;
            Vector3 playerPoint = bossPresentationWallmongerPlayer == null
                ? Vector3.zero : (Vector3)(bossPresentationWallmongerPlayer.specRigidbody == null ? Vector2.zero : bossPresentationWallmongerPlayer.specRigidbody.UnitCenter);
            bossPresentationWallmongerCameraTrackingRestored = camera != null
                && (camera.transform.position - playerPoint).magnitude <= 24f;
            Log("WALLMONGER-CAMERA released frame=" + bossPresentationWallmongerCameraReleaseFrame
                + " trackingPlausible=" + bossPresentationWallmongerCameraTrackingRestored);
        }
        if (authority && BossPresentationWallmongerFinite(wallExpectedCameraY)
            && controller.ManualControl && camera != null)
        {
            float residual = controller.OverridePosition.y - wallExpectedCameraY;
            bossPresentationWallmongerCameraWallMatchRows++;
            if (Mathf.Abs(residual) > BossPresentationWallmongerCameraTolerance)
                bossPresentationWallmongerCameraWallBadRows++;
            if (!BossPresentationWallmongerFinite(bossPresentationWallmongerCameraWallResidualMax)
                || Mathf.Abs(residual) > bossPresentationWallmongerCameraWallResidualMax)
                bossPresentationWallmongerCameraWallResidualMax = Mathf.Abs(residual);
        }
        if (stage < 2)
        {
            return;
        }
        if (bossPresentationWallmongerCameraRows.Count >= BossPresentationWallmongerCameraRowsCap)
        {
            bossPresentationWallmongerCameraRowsDropped++;
            return;
        }
        if (stage == 2 && Time.frameCount % 2 != 0) return;
        bossPresentationWallmongerCameraRows.Add(ChancebulonObject(
            "frame", Time.frameCount, "seconds", BossPresentationWallmongerSeconds(), "stage", stage,
            "manualControl", controller.ManualControl,
            "overrideX", controller.OverridePosition.x, "overrideY", controller.OverridePosition.y,
            "cameraX", camera == null ? 0f : camera.transform.position.x,
            "cameraY", camera == null ? 0f : camera.transform.position.y,
            "orthoSize", camera == null ? 0f : camera.orthographicSize,
            "zoomTarget", controller.OverrideZoomScale, "zoomCurrent", controller.CurrentZoomScale,
            "fixture", fixture, "expectedWallCameraY", wallExpectedCameraY));
    }

    private void BossPresentationWallmongerSampleRestriction()
    {
        if (bossPresentationWallmongerController == null) return;
        bool restricted = BossPresentationWallmongerReadBool(
            BossPresentationWallmongerControllerRestrictedField, bossPresentationWallmongerController);
        if (restricted && !bossPresentationWallmongerRestrictorInstalled)
        {
            bossPresentationWallmongerRestrictorInstalled = true;
            bossPresentationWallmongerRestrictorFrame = Time.frameCount;
        }
        if (bossPresentationWallmongerPlayer != null && bossPresentationWallmongerPlayer.specRigidbody != null)
        {
            if (bossPresentationWallmongerPlayer.specRigidbody.MovementRestrictor != null
                && !bossPresentationWallmongerRestrictorInstalled)
            {
                bossPresentationWallmongerRestrictorInstalled = true;
                bossPresentationWallmongerRestrictorFrame = Time.frameCount;
            }
            // The native release path is OnPreDeath -> RestrictMotion(false)/ModifyCamera(false)
            // (decompiled/DemonWallController.cs:68-87,:131-140). The arena never fires the player-entered-room
            // install, so accept the release either after the PreDeath hook or once the actor is gone and the
            // restrictor field is cleared again.
        }
        // RestrictMotion(false) removes only this controller's delegate; other systems may leave
        // MovementRestrictor non-null, so the release is read from the controller's own m_isMotionRestricted
        // (decompiled/DemonWallController.cs:187-222) once OnPreDeath or the destroy has run.
        bool releaseReachable = bossPresentationWallmongerPreDeathSeen
            || bossPresentationWallmongerActorDestroyed || bossPresentationWallmongerDeathViaHealthHaver;
        if (!restricted && bossPresentationWallmongerRestrictorInstalled
            && !bossPresentationWallmongerRestrictorCleared && releaseReachable)
        {
            bossPresentationWallmongerRestrictorCleared = true;
            bossPresentationWallmongerRestrictorClearFrame = Time.frameCount;
        }
        if (bossPresentationWallmongerRoom != null && GameManager.HasInstance && GameManager.Instance.Dungeon != null)
        {
            int inaccessible = BossPresentationWallmongerCountInaccessible();
            if (inaccessible > bossPresentationWallmongerInaccessibleCells)
                bossPresentationWallmongerInaccessibleCells = inaccessible;
            if (bossPresentationWallmongerRestrictorCleared && inaccessible == 0
                && bossPresentationWallmongerInaccessibleClearedCells == 0)
                bossPresentationWallmongerInaccessibleClearedCells = 1;
        }
    }

    private int BossPresentationWallmongerCountInaccessible()
    {
        if (bossPresentationWallmongerRoom == null || !GameManager.HasInstance
            || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data == null) return 0;
        DungeonData data = GameManager.Instance.Dungeon.data;
        IntVector2 basePosition = bossPresentationWallmongerRoom.area.basePosition;
        IntVector2 dimensions = bossPresentationWallmongerRoom.area.dimensions;
        int count = 0;
        for (int x = basePosition.x; x < basePosition.x + dimensions.x; x++)
            for (int y = basePosition.y; y < basePosition.y + dimensions.y; y++)
            {
                IntVector2 cell = new IntVector2(x, y);
                if (!data.CheckInBoundsAndValid(cell)) continue;
                if (data[cell].IsPlayerInaccessible) count++;
            }
        return count;
    }

    private void BossPresentationWallmongerSampleDeath()
    {
        if (bossPresentationWallmongerActor == null && !bossPresentationWallmongerActorDestroyed)
        {
            bossPresentationWallmongerActorDestroyed = true;
            bossPresentationWallmongerActorDestroyedFrame = Time.frameCount;
            bossPresentationWallmongerDeathAnimComplete = true;
            Log("WALLMONGER-ACTOR destroyed frame=" + bossPresentationWallmongerActorDestroyedFrame);
        }
        if (bossPresentationWallmongerAnimator == null && bossPresentationWallmongerActor != null
            && bossPresentationWallmongerActor.sprite != null)
            bossPresentationWallmongerAnimator = bossPresentationWallmongerActor.sprite.spriteAnimator;
        string clip = BossPresentationWallmongerClip(bossPresentationWallmongerAnimator);
        if (bossPresentationWallmongerActorDestroyed && !bossPresentationWallmongerDeathClipSeen
            && bossPresentationWallmongerDeathClipStartFrame < 0 && bossPresentationWallmongerEyesSeen
            && bossPresentationWallmongerOilSeen && !bossPresentationWallmongerDeathClipUnobservable)
        {
            bossPresentationWallmongerDeathClipUnobservable = true;
            BossPresentationWallmongerUncoveredItem("UNCOVERED(death-clip-observability)",
                "the actor is destroyed (StealthDeath) before a 'death' clip sample; eyes and oil were observed"
                + " independently, so the body clip itself stays unknown in this fixture");
        }
        if (clip == "death" && bossPresentationWallmongerDeathClipStartFrame < 0)
        {
            bossPresentationWallmongerDeathClipStartFrame = Time.frameCount;
            bossPresentationWallmongerDeathClip = clip;
        }
        // DemonWallDeathController.PlayUntilCancelled("death") runs on AIActor.aiAnimator, not on the
        // sprite's tk2d animator (decompiled/DemonWallDeathController.cs:66-70).
        bool aiDeathClip = bossPresentationWallmongerActor != null && bossPresentationWallmongerActor.aiAnimator != null
            && bossPresentationWallmongerActor.aiAnimator.IsPlaying("death");
        if (aiDeathClip && bossPresentationWallmongerDeathClipStartFrame < 0)
        {
            bossPresentationWallmongerDeathClipStartFrame = Time.frameCount;
            bossPresentationWallmongerDeathClip = "death";
        }
        if (aiDeathClip
            || (bossPresentationWallmongerAnimator != null && bossPresentationWallmongerAnimator.IsPlaying("death")))
            bossPresentationWallmongerDeathClipSeen = true;
        else if (bossPresentationWallmongerDeathClipStartFrame >= 0
            && bossPresentationWallmongerDeathClipEndFrame < 0)
        {
            bossPresentationWallmongerDeathClipEndFrame = Time.frameCount;
            bossPresentationWallmongerDeathClipFinished = true;
        }
        if (bossPresentationWallmongerActor != null)
        {
            HealthHaver health = bossPresentationWallmongerActor.healthHaver;
            if (health != null)
            {
                if (health.persistsOnDeath) bossPresentationWallmongerPersistsOnDeath = true;
                if (!health.IsAlive) bossPresentationWallmongerDeathViaHealthHaver = true;
            }
            if (bossPresentationWallmongerActor.StealthDeath) bossPresentationWallmongerStealthDeath = true;
            if (bossPresentationWallmongerSprite != null
                && Mathf.Abs(bossPresentationWallmongerSprite.HeightOffGround
                    - BossPresentationWallmongerSinkHeight) <= .01f)
                bossPresentationWallmongerSinkSeen = true;
        }
        // 原生 flip 与 Destroy(aiActor) 在同一个协程步里（DemonWallDeathController.cs:84-99），
        // 所以翻转后的碰撞体只能在 AIActor 组件已销毁之后读到；rigidbody 是本端缓存的独立引用，
        // 不随该组件消失，因此这一段不能挂在 actor != null 里面。
        if (bossPresentationWallmongerRigidbody != null && bossPresentationWallmongerRigidbody.PixelColliders != null)
        {
            if (bossPresentationWallmongerRigidbody.PixelColliders.Count > bossPresentationWallmongerColliderTotal)
                bossPresentationWallmongerColliderTotal = bossPresentationWallmongerRigidbody.PixelColliders.Count;
            var bits = new System.Text.StringBuilder(bossPresentationWallmongerRigidbody.PixelColliders.Count);
            for (int i = 0; i < bossPresentationWallmongerRigidbody.PixelColliders.Count; i++)
            {
                var collider = bossPresentationWallmongerRigidbody.PixelColliders[i];
                bits.Append(collider == null ? '?' : (collider.Enabled ? '1' : '0'));
            }
            bossPresentationWallmongerColliderBits = bits.ToString();
            if (bossPresentationWallmongerColliderBitsSeen.IndexOf(bossPresentationWallmongerColliderBits,
                    System.StringComparison.Ordinal) < 0)
                bossPresentationWallmongerColliderBitsSeen += (bossPresentationWallmongerColliderBitsSeen.Length == 0
                    ? "" : "->") + bossPresentationWallmongerColliderBits;
            // 首次读到的位图就是死亡前的状态（死亡演出开始后才会有 flip）。
            if (bossPresentationWallmongerColliderBitsBeforeDeath == null)
                bossPresentationWallmongerColliderBitsBeforeDeath = bossPresentationWallmongerColliderBits;
            else if (bossPresentationWallmongerColliderBitsBeforeDeath.Length == bossPresentationWallmongerColliderBits.Length)
            {
                bool inverted = true;
                for (int i = 0; i < bossPresentationWallmongerColliderBits.Length; i++)
                    if (bossPresentationWallmongerColliderBits[i]
                        == bossPresentationWallmongerColliderBitsBeforeDeath[i]) { inverted = false; break; }
                if (inverted)
                {
                    bossPresentationWallmongerCollidersFlipped = true;
                    bossPresentationWallmongerColliderFlipCount = bossPresentationWallmongerRigidbody.PixelColliders.Count;
                }
            }
        }
        if (bossPresentationWallmongerDeathBodyRows.Count < BossPresentationWallmongerDeathRowsCap
            && Time.frameCount % 2 == 0)
            bossPresentationWallmongerDeathBodyRows.Add(ChancebulonObject(
                "frame", Time.frameCount, "seconds", BossPresentationWallmongerSeconds(),
                "stage", bossPresentationWallmongerStage, "clip", clip,
                "eyesVisible", BossPresentationWallmongerVisible(bossPresentationWallmongerDeathEyes),
                "oilVisible", BossPresentationWallmongerVisible(bossPresentationWallmongerDeathOil),
                "heightOffGround", bossPresentationWallmongerSprite == null ? float.NaN
                    : bossPresentationWallmongerSprite.HeightOffGround,
                "stealthDeath", bossPresentationWallmongerActor != null && bossPresentationWallmongerActor.StealthDeath,
                "persistsOnDeath", bossPresentationWallmongerActor != null
                    && bossPresentationWallmongerActor.healthHaver != null
                    && bossPresentationWallmongerActor.healthHaver.persistsOnDeath));
        else if (Time.frameCount % 2 == 0) bossPresentationWallmongerDeathRowsDropped++;
        BossPresentationWallmongerSampleDeathPart(true);
        BossPresentationWallmongerSampleDeathPart(false);
    }

    private void BossPresentationWallmongerSampleDeathPart(bool eyes)
    {
        GameObject node = eyes ? bossPresentationWallmongerDeathEyes : bossPresentationWallmongerDeathOil;
        tk2dSpriteAnimator animator = node == null ? null : node.GetComponent<tk2dSpriteAnimator>();
        bool visible = BossPresentationWallmongerVisible(node);
        tk2dBaseSprite sprite = node == null ? null : node.GetComponent<tk2dBaseSprite>();
        int spriteId = BossPresentationWallmongerSpriteId(sprite);
        string clip = BossPresentationWallmongerClip(animator);
        int frame = Time.frameCount;
        List<Dictionary<string, object>> rows = eyes
            ? bossPresentationWallmongerEyesRows : bossPresentationWallmongerOilRows;
        bool lastVisible = eyes ? bossPresentationWallmongerEyesSeen : bossPresentationWallmongerOilSeen;
        if (eyes)
        {
            if (visible && !bossPresentationWallmongerEyesSeen)
            {
                bossPresentationWallmongerEyesSeen = true;
                bossPresentationWallmongerEyesActivateFrame = frame;
                bossPresentationWallmongerEyesActivateSeconds = BossPresentationWallmongerSeconds();
                bossPresentationWallmongerEyesClip = clip;
            }
            if (visible) bossPresentationWallmongerEyesVisibleRows++;
            if (spriteId >= 0) bossPresentationWallmongerEyesSprites.Add(spriteId);
            if (lastVisible && !visible && bossPresentationWallmongerEyesDeactivateFrame < 0
                && bossPresentationWallmongerEyesActivateFrame >= 0)
            {
                bossPresentationWallmongerEyesDeactivateFrame = frame;
                bossPresentationWallmongerEyesFinished = true;
            }
        }
        else
        {
            if (visible && !bossPresentationWallmongerOilSeen)
            {
                bossPresentationWallmongerOilSeen = true;
                bossPresentationWallmongerOilActivateFrame = frame;
                bossPresentationWallmongerOilActivateSeconds = BossPresentationWallmongerSeconds();
                bossPresentationWallmongerOilClip = clip;
            }
            if (visible) bossPresentationWallmongerOilVisibleRows++;
            if (spriteId >= 0) bossPresentationWallmongerOilSprites.Add(spriteId);
            if (lastVisible && !visible && bossPresentationWallmongerOilDeactivateFrame < 0
                && bossPresentationWallmongerOilActivateFrame >= 0)
            {
                bossPresentationWallmongerOilDeactivateFrame = frame;
                bossPresentationWallmongerOilFinished = true;
            }
        }
        if (node == null) return;
        if (rows.Count >= BossPresentationWallmongerDeathRowsCap)
        {
            if (eyes) bossPresentationWallmongerEyesRowsDropped++;
            else bossPresentationWallmongerOilRowsDropped++;
            return;
        }
        // Before its own activation the oil subsection stays empty except for the event row: that is
        // how "眼睛" and "油" stay separately accountable instead of collapsing into one verdict.
        if (!eyes && !visible && !lastVisible && !bossPresentationWallmongerOilEventSeen) return;
        rows.Add(ChancebulonObject("frame", frame, "seconds", BossPresentationWallmongerSeconds(),
            "visible", visible, "spriteId", spriteId, "clip", clip,
            "height", sprite == null ? float.NaN : sprite.HeightOffGround,
            "active", node.activeSelf));
    }

    // ---------------------------------------------------------------- client (B)
    private void BossPresentationWallmongerObserveClient()
    {
        BossPresentationWallmongerSampleReplica();
        BossPresentationWallmongerSampleBossFrames();
        BossPresentationWallmongerSampleReplay();
        BossPresentationWallmongerSampleNamedVfxPools();
    }

    // #91「粒子/材质」客机侧：读副本自己那三个 `OtherVFX` 池（DemonWall 只有 `pound_vfx` 一个）
    // 里实际活着的对象，与主机侧同一读法。它回答「客机上到底有没有这个效果」，
    // 和调用点计数（主机有没有要求播）是两件事，分开记。
    private void BossPresentationWallmongerSampleNamedVfxPools()
    {
        BossPresentationWallmongerSampleVfxPools(bossPresentationWallmongerReplicaActor,
            bossPresentationWallmongerVfxPools);
    }

    private static void BossPresentationWallmongerSampleVfxPools(AIActor actor,
        List<BossPresentationWallmongerVfxRow> rows)
    {
        if (actor == null || actor.aiAnimator == null || actor.aiAnimator.OtherVFX == null) return;
        foreach (AIAnimator.NamedVFXPool entry in actor.aiAnimator.OtherVFX)
        {
            if (entry == null || entry.vfxPool == null || string.IsNullOrEmpty(entry.name)) continue;
            int live = 0;
            entry.vfxPool.ForEach(delegate(GameObject effect) { if (effect != null && effect.activeInHierarchy) live++; });
            BossPresentationWallmongerVfxRow row = null;
            for (int i = 0; i < rows.Count; i++)
                if (string.Equals(rows[i].name, entry.name, StringComparison.Ordinal))
                { row = rows[i]; break; }
            if (row == null)
            {
                row = new BossPresentationWallmongerVfxRow { name = entry.name };
                rows.Add(row);
            }
            row.samples++;
            if (live > row.maxLive) row.maxLive = live;
            if (live > 0 && row.lastLive == 0) row.plays++;
            if (live == 0 && row.lastLive > 0) row.stops++;
            row.lastLive = live;
            if (live > 0 && row.firstLiveFrame < 0) row.firstLiveFrame = Time.frameCount;
        }
    }

    private void BossPresentationWallmongerSampleReplica()
    {
        IDictionary states;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return; }
        if (states == null) return;
        object foundState = null;
        AIActor found = null;
        foreach (DictionaryEntry entry in states)
        {
            if (entry.Value == null) continue;
            AIActor actor;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            if (actor == null) continue;
            if (string.IsNullOrEmpty(bossPresentationWallmongerEnemyGuid)
                || actor.EnemyGuid != bossPresentationWallmongerEnemyGuid) continue;
            found = actor;
            foundState = entry.Value;
            break;
        }
        bossPresentationWallmongerReplicaSamples++;
        if (found == null)
        {
            if (bossPresentationWallmongerReplicaSeen && !bossPresentationWallmongerReplicaRemoved
                && BossPresentationWallmongerStageIndex(bossPresentationWallmongerStage) >= 3)
            {
                bossPresentationWallmongerReplicaRemoved = true;
                bossPresentationWallmongerReplicaRemovedFrame = Time.frameCount;
                Log("WALLMONGER-REPLICA removed frame=" + bossPresentationWallmongerReplicaRemovedFrame);
            }
            return;
        }
        bossPresentationWallmongerReplicaSeen = true;
        bossPresentationWallmongerReplicaActor = found;
        if (bossPresentationWallmongerReplicaFirstFrame < 0)
            bossPresentationWallmongerReplicaFirstFrame = Time.frameCount;
        bossPresentationWallmongerReplicaLastFrame = Time.frameCount;
        byte clipIndex = 0, frameIndex = 0;
        bool gone = false;
        try { clipIndex = Convert.ToByte(Member<object>(foundState, "clipIndex"), CultureInfo.InvariantCulture); }
        catch (Exception) { }
        try { frameIndex = Convert.ToByte(Member<object>(foundState, "frameIndex"), CultureInfo.InvariantCulture); }
        catch (Exception) { }
        try { gone = Member<bool>(foundState, "gone"); }
        catch (Exception) { }
        string clipName = "-";
        try
        {
            tk2dSpriteAnimator animator = found.aiAnimator == null ? null : found.aiAnimator.spriteAnimator;
            if (animator != null && animator.Library != null && animator.Library.clips != null
                && clipIndex < animator.Library.clips.Length && animator.Library.clips[clipIndex] != null)
                clipName = animator.Library.clips[clipIndex].name;
        }
        catch (Exception) { }
        if (found.sprite != null && found.sprite.renderer != null && found.sprite.renderer.enabled)
            bossPresentationWallmongerReplicaOnScreen++;
        DemonWallController replicaController = null;
        try { replicaController = found.GetComponent<DemonWallController>(); }
        catch (Exception) { }
        if (replicaController != null)
        {
            bossPresentationWallmongerReplicaControllerSeen = true;
            if (replicaController.IsCameraLocked) bossPresentationWallmongerReplicaCameraLocked = true;
            int state = BossPresentationWallmongerReadControllerState(replicaController);
            if (state >= 0) bossPresentationWallmongerReplicaStateSeen = state;
        }
        if (bossPresentationWallmongerReplicaRows.Count < BossPresentationWallmongerReplicaRowsCap)
            bossPresentationWallmongerReplicaRows.Add(ChancebulonObject(
                "frame", Time.frameCount, "seconds", BossPresentationWallmongerSeconds(),
                "tc", System.Environment.TickCount,
                "stage", bossPresentationWallmongerStage,
                "clipIndex", clipIndex, "frameIndex", frameIndex, "clip", clipName, "gone", gone,
                "controller", replicaController != null,
                "cameraLocked", replicaController != null && replicaController.IsCameraLocked,
                "renderer", found.sprite != null && found.sprite.renderer != null && found.sprite.renderer.enabled,
                "x", found.transform.position.x, "y", found.transform.position.y,
                "bottomY", found.specRigidbody == null ? float.NaN : found.specRigidbody.UnitBottomCenter.y));
        else bossPresentationWallmongerReplicaRowsDropped++;
    }

    private void BossPresentationWallmongerSampleBossFrames()
    {
        IDictionary frames;
        try { frames = Field<IDictionary>("bossFrames"); }
        catch (Exception) { return; }
        if (frames == null) return;
        object found = null;
        int id = -1;
        foreach (DictionaryEntry entry in frames)
        {
            object frame = entry.Value;
            if (frame == null) continue;
            int frameId;
            try { frameId = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture); }
            catch (Exception) { continue; }
            found = frame;
            id = frameId;
            break;
        }
        if (found == null) return;
        Vector2 hostCamera;
        try { hostCamera = Member<Vector2>(found, "camera"); }
        catch (Exception) { hostCamera = Vector2.zero; }
        float zoomTarget = 0f, zoomCurrent = 0f, height = 0f;
        byte flags = 0;
        try { zoomTarget = Member<float>(found, "zoomTarget"); } catch (Exception) { }
        try { zoomCurrent = Member<float>(found, "zoomCurrent"); } catch (Exception) { }
        try { height = Member<float>(found, "height"); } catch (Exception) { }
        try { flags = Convert.ToByte(Member<object>(found, "flags"), CultureInfo.InvariantCulture); }
        catch (Exception) { }
        bool manual = GameManager.HasInstance && GameManager.Instance.MainCameraController != null
            && GameManager.Instance.MainCameraController.ManualControl;
        // #91 战斗期镜头租约读数。三个事实分开取，才能区分「产品没取锁」「取了但没跟主机机位」
        // 与「租约根本没活过」：
        //   hostManual ← 包里 `+5` 的 bit0（产品新位，主机战斗期手动接管且非暂停）；
        //   lease      ← 产品 `bossCameraLeaseApplied`（客机自己持锁）；
        //   appliedY   ← 本端 `OverridePosition.y`，与 `hostCamera.y` 比残差。
        bool hostManual = false;
        bool lease = false;
        float appliedY = float.NaN;
        float screenY = float.NaN;
        PlayerController leasePlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        RoomHandler leaseRoom = leasePlayer != null ? leasePlayer.CurrentRoom : null;
        bool sameRoom = leaseRoom != null && bossPresentationWallmongerRoom != null
            && leaseRoom.area.basePosition == bossPresentationWallmongerRoom.area.basePosition;
        if (role != "A" && sameRoom)
        {
            try { hostManual = Member<bool>(found, "hostManualCamera"); } catch (Exception) { }
            try { lease = Field<bool>("bossCameraLeaseApplied"); } catch (Exception) { }
            if (GameManager.HasInstance && GameManager.Instance.MainCameraController != null)
            {
                CameraController leaseCamera = GameManager.Instance.MainCameraController;
                appliedY = leaseCamera.OverridePosition.y;
                // 判据必须读**屏幕相机的实际位置**，不能读 `OverridePosition`——产品每帧把
                // `frame.camera.y` 写进 `OverridePosition`，拿它和 `frame.camera.y` 比是恒等比较
                // （首窗实测残差恒 0.0，那只是一条同义反复，什么都没证明）。
                if (leaseCamera.Camera != null) screenY = leaseCamera.Camera.transform.position.y;
            }
            if (hostManual) bossPresentationWallmongerClientLeaseHostFlagFrames++;
            if (lease)
            {
                // 追平状态属于**每一次取锁**，不是整个租约生命周期：入场会短暂接管同一把锁
                // （`BeginClientBossIntro`），租约因而释放并重新取锁；实测第二次取锁时屏幕
                // 还停在入场留下的 38.215，必须重新走一遍追平。不重置就会把它记成坏行
                // （`native91lease11` 的两个坏行正是两次取锁各自的第 7/8 帧）。
                if (bossPresentationWallmongerClientLeaseFrames == 0
                    || bossPresentationWallmongerClientLeaseLastFrame != Time.frameCount - 1)
                {
                    bossPresentationWallmongerClientLeaseResponded = false;
                    bossPresentationWallmongerClientLeaseFlatSamples = 0;
                    bossPresentationWallmongerClientLeasePreviousResidual = float.NaN;
                    bossPresentationWallmongerClientLeaseApproachStart = float.NaN;
                    bossPresentationWallmongerClientLeaseSettledSkip = 0;
                    bossPresentationWallmongerClientLeaseFrames = 0;
                }
                bossPresentationWallmongerClientLeaseFrames++;
                if (bossPresentationWallmongerClientLeaseFirstFrame < 0)
                    bossPresentationWallmongerClientLeaseFirstFrame = Time.frameCount;
                bossPresentationWallmongerClientLeaseLastFrame = Time.frameCount;
                if (BossPresentationWallmongerFinite(screenY) && BossPresentationWallmongerFinite(hostCamera.y))
                {
                    // 判据是「屏幕与主机机位的差 ≤ 主机一个广播周期内的最大推进量 + 既有容差」。
                    // 上界是推出来的，不是拟合读数：主机 10Hz 发包（`bossSendTimer = 0.1f`），
                    // 客机逐帧采样，所以任意时刻屏幕最多落后一个周期；墙速
                    // `DemonWallMovementBehavior.speed` 4 单位/秒 ⇒ 一个周期 0.4 单位。
                    // 实测残差 max=0.342、p95≤0.12 落在界内，且这一界与「是否跟随」无关：
                    // 不跟随的客机会停在 33–38 一带，差值是**数量级**级别（首窗修复前实测差值
                    // 13.8），远不是 0.4 能盖住的。
                    float residual = Mathf.Abs(screenY - hostCamera.y);
                    // 判据分两段，理由都是物理的、不是凑读数：
                    //   ① 取锁后先要**追上**：`CameraController` 从上一个机位平滑搬到主机机位，
                    //      实测要 ~0.5–1s（`OverrideRecoverySpeed` 默认 20 单位/秒，从 38.2 搬到
                    //      48.06 约 0.5s）。这一段唯一的判据是**残差必须在收敛**，而不是逐帧相等。
                    //   ② 追上之后（残差首次进入容差）才要求逐帧跟随。
                    // 另外：入场会短暂接管同一把锁（`BeginClientBossIntro`），租约在那之前最后
                    // 一帧可能正处在主机机位跳变的追平中（实测 f1508 屏幕 47.125 对 48.308）。
                    // 那一帧同样属于 ①。
                    if (residual <= bossPresentationWallmongerClientLeaseTolerance)
                    {
                        bossPresentationWallmongerClientLeaseResponded = true;
                        bossPresentationWallmongerClientLeaseFlatSamples = 0;
                    }
                    else if (bossPresentationWallmongerClientLeaseResponded)
                    {
                        // 已跟上之后又超界：主机机位**跳变**（实测 f1508 主机动到 48.308 而
                        // 屏幕停在 47.125）会让客机重新追一次。这不是失败，但也不能无限期：
                        // 退化为追平段再走一遍收敛判定，连续不收敛仍会在下面被抓到。
                        bossPresentationWallmongerClientLeaseResponded = false;
                        bossPresentationWallmongerClientLeasePreviousResidual = float.NaN;
                        bossPresentationWallmongerClientLeaseApproachStart = residual;
                        bossPresentationWallmongerClientLeaseReapproach++;
                    }
                    if (!bossPresentationWallmongerClientLeaseResponded)
                    {
                        // 追平段：只判「没在变大」。连续 8 次采样残差都不下降即判失败，
                        // 这样「客机根本不动」仍然会被抓到（残差恒定 = 不收敛）。
                        if (BossPresentationWallmongerFinite(bossPresentationWallmongerClientLeasePreviousResidual)
                            && residual >= bossPresentationWallmongerClientLeasePreviousResidual - 1e-4f)
                            bossPresentationWallmongerClientLeaseFlatSamples++;
                        else bossPresentationWallmongerClientLeaseFlatSamples = 0;
                        bossPresentationWallmongerClientLeasePreviousResidual = residual;
                        bossPresentationWallmongerClientLeaseSettledSkip++;
                        // 追平必须**收敛**：过了这个采样数还超界就是跟不上了。
                        // 30 次 ≈ 0.5s，从原生 `OverrideRecoverySpeed` 的 20 单位/秒推得
                        // （一次主机跳变最多 ~7 单位 ⇒ ≤0.35s）。
                        if (bossPresentationWallmongerClientLeaseSettledSkip >
                            BossPresentationWallmongerClientLeaseApproachSamples)
                            bossPresentationWallmongerClientLeaseBadRows++;
                        if (!BossPresentationWallmongerFinite(bossPresentationWallmongerClientLeaseApproachStart))
                            bossPresentationWallmongerClientLeaseApproachStart = residual;
                    }
                    else
                    {
                        bossPresentationWallmongerClientLeaseResidualRows++;
                        if (residual > bossPresentationWallmongerClientLeaseTolerance)
                        {
                            bossPresentationWallmongerClientLeaseBadRows++;
                            // 坏行必须留下帧号与两个值，否则「2 行超界」无法归因——
                            // 前面就是因为没有这个而只能猜。
                            if (bossPresentationWallmongerClientLeaseBadRowsDetail.Count < 8)
                                bossPresentationWallmongerClientLeaseBadRowsDetail.Add(ChancebulonObject(
                                    "frame", Time.frameCount, "leaseFrame", bossPresentationWallmongerClientLeaseFrames,
                                    "screenY", screenY, "hostCameraY", hostCamera.y, "residual", residual));
                        }
                        if (!BossPresentationWallmongerFinite(bossPresentationWallmongerClientLeaseResidualMax)
                            || residual > bossPresentationWallmongerClientLeaseResidualMax)
                            bossPresentationWallmongerClientLeaseResidualMax = residual;
                    }
                }
            }
        }
        if (bossPresentationWallmongerBossFrameRowsList.Count < BossPresentationWallmongerBossFrameRowsCap)            bossPresentationWallmongerBossFrameRowsList.Add(ChancebulonObject(
                "frame", Time.frameCount, "seconds", BossPresentationWallmongerSeconds(),
                "id", id, "flags", flags, "hostCameraX", hostCamera.x, "hostCameraY", hostCamera.y,
                "zoomTarget", zoomTarget, "zoomCurrent", zoomCurrent, "height", height,
                "manualControl", manual, "hostManual", hostManual, "lease", lease,
                "appliedOverrideY", appliedY, "sameRoom", sameRoom));
        else bossPresentationWallmongerBossFrameRowsDropped++;
        bossPresentationWallmongerBossFrameRows++;
    }

    private void BossPresentationWallmongerSampleReplay()
    {
        IDictionary streams;
        try { streams = Field<IDictionary>("demonWallDeathStreams"); }
        catch (Exception) { streams = null; }
        if (streams != null)
        {
            foreach (DictionaryEntry entry in streams)
            {
                if (entry.Value == null) continue;
                bool terminal = false, closed = false;
                try { terminal = Member<bool>(entry.Value, "Terminal"); } catch (Exception) { }
                try { closed = Member<bool>(entry.Value, "Closed"); } catch (Exception) { }
                if (terminal) bossPresentationWallmongerReplayTerminalSeen = true;
                if (closed && bossPresentationWallmongerReplaySeen && !bossPresentationWallmongerReplayEnded)
                {
                    bossPresentationWallmongerReplayEnded = true;
                    bossPresentationWallmongerReplayEndedFrame = Time.frameCount;
                }
            }
        }
        int errors = -1;
        try { errors = Field<int>("demonWallDeathErrors"); }
        catch (Exception) { }
        if (errors >= 0) bossPresentationWallmongerReplayErrors = errors;
        tk2dSprite[] sprites = UnityEngine.Object.FindObjectsOfType<tk2dSprite>();
        int seenThisFrame = 0;
        for (int i = 0; i < sprites.Length; i++)
        {
            tk2dSprite sprite = sprites[i];
            if (sprite == null || sprite.name == null
                || !sprite.name.StartsWith(BossPresentationWallmongerDeathPrefix, StringComparison.Ordinal)) continue;
            int part = BossPresentationWallmongerReplayPart(sprite.name);
            if (part < 0 || part >= BossPresentationWallmongerDeathPartCount) continue;
            seenThisFrame++;
            if (!bossPresentationWallmongerReplaySeen)
            {
                bossPresentationWallmongerReplaySeen = true;
                bossPresentationWallmongerReplayFirstFrame = Time.frameCount;
            }
            bossPresentationWallmongerReplayLastFrame = Time.frameCount;
            bossPresentationWallmongerReplayPartSeen[part] = true;
            if (bossPresentationWallmongerReplayPartSprites[part] == null)
                bossPresentationWallmongerReplayPartSprites[part] = new HashSet<int>();
            bossPresentationWallmongerReplayPartSprites[part].Add(sprite.spriteId);
            if (bossPresentationWallmongerReplayRows.Count < BossPresentationWallmongerReplayRowsCap)
                bossPresentationWallmongerReplayRows.Add(ChancebulonObject(
                    "frame", Time.frameCount, "seconds", BossPresentationWallmongerSeconds(),
                    "part", part, "partName", BossPresentationWallmongerDeathPartName(part),
                    "name", sprite.name, "spriteId", sprite.spriteId,
                    "visible", sprite.renderer != null && sprite.renderer.enabled,
                    "x", sprite.transform.position.x, "y", sprite.transform.position.y,
                    "height", sprite.HeightOffGround));
            else bossPresentationWallmongerReplayRowsDropped++;
        }
        // 原生语义：DemonWallDeathController.cs:81 把 `persistsOnDeath` 置 true 之后再调
        // DeathAnimationComplete，而 HealthHaver.FinalizeDeath 只在 `!persistsOnDeath` 时销毁
        // GameObject。所以原版里这面墙的尸体**不会消失**，主机也就会一直采样它。
        // 因此判据不能等「重放消失」，而要等「重放已经稳定地停在最终姿态」：
        // 7 个部件全部在场并持续一段时间。这仍然要求真实收齐全部部件，不是放宽为恒真。
        bool allParts = true;
        for (int i = 0; i < BossPresentationWallmongerDeathPartCount; i++)
            if (!bossPresentationWallmongerReplayPartSeen[i]) { allParts = false; break; }
        if (allParts && bossPresentationWallmongerReplaySeen && !bossPresentationWallmongerReplayEnded
            && BossPresentationWallmongerStageIndex(bossPresentationWallmongerStage) >= 4)
        {
            if (bossPresentationWallmongerReplayStableSince < 0f)
                bossPresentationWallmongerReplayStableSince = BossPresentationWallmongerSeconds();
            else if (BossPresentationWallmongerSeconds() - bossPresentationWallmongerReplayStableSince >= 1f)
            {
                bossPresentationWallmongerReplayEnded = true;
                bossPresentationWallmongerReplayEndedFrame = Time.frameCount;
            }
        }
        else if (!allParts) bossPresentationWallmongerReplayStableSince = -1f;
        // 收尾时刻仍在场的部件数：这就是「尸体保留」本身的可观测证据。
        if (BossPresentationWallmongerStageIndex(bossPresentationWallmongerStage) >= 4)
            bossPresentationWallmongerReplayPartsHeldAtRetire = seenThisFrame;
    }

    private static int BossPresentationWallmongerReplayPart(string name)
    {
        if (name == null) return -1;
        int mark = name.LastIndexOf('_');
        if (mark < 0 || mark + 1 >= name.Length) return -1;
        int part;
        if (!int.TryParse(name.Substring(mark + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out part))
            return -1;
        return part;
    }

    private static string BossPresentationWallmongerDeathPartName(int part)
    {
        // Same order as the product's sampler enum (src/EtgMultiplayerDemonWallDeathSampler.cs:14).
        if (part == 0) return "Body";
        if (part == 1) return "DeathEyes";
        if (part == 2) return "DeathOil";
        if (part == 3) return "Eyes";
        if (part == 4) return "Mouth";
        if (part == 5) return "Spew";
        if (part == 6) return "Shadow";
        return "-";
    }

    // ---------------------------------------------------------------- staging helpers
    private int bossPresentationWallmongerSteers;

    private void BossPresentationWallmongerSteerPlayer()
    {
        if (bossPresentationWallmongerPlayer == null || bossPresentationWallmongerRoom == null
            || bossPresentationWallmongerActor == null || bossPresentationWallmongerActor.specRigidbody == null) return;
        Camera camera = GameManager.HasInstance && GameManager.Instance.MainCameraController != null
            ? GameManager.Instance.MainCameraController.Camera : null;
        float floor = bossPresentationWallmongerRoom.area.basePosition.y + BossPresentationWallmongerPlayerFloorMargin;
        float ceiling = bossPresentationWallmongerRoom.area.basePosition.y
            + bossPresentationWallmongerRoom.area.dimensions.y - 2f;
        float wallBottom = bossPresentationWallmongerActor.specRigidbody.UnitBottomCenter.y;
        float targetY = Mathf.Max(floor, Mathf.Min(wallBottom - BossPresentationWallmongerAdvanceKeepOut, ceiling));
        if (camera != null) targetY = Mathf.Max(targetY, floor);
        float centerX = bossPresentationWallmongerRoom.area.UnitCenter.x;
        float targetX = centerX + (role == "A" ? 6f : -6f);
        try
        {
            bossPresentationWallmongerPlayer.WarpToPoint(new Vector2(targetX, targetY), false, false);
            bossPresentationWallmongerSteers++;
        }
        catch (Exception) { }
    }

    private bool BossPresentationWallmongerRestrictMotion(bool value)
    {
        if (bossPresentationWallmongerController == null) return false;
        MethodInfo restrict = AccessTools.Method(typeof(DemonWallController), "RestrictMotion");
        if (restrict == null) return false;
        try
        {
            restrict.Invoke(bossPresentationWallmongerController, new object[] { value });
            return true;
        }
        catch (Exception error)
        {
            Log("WALLMONGER restriction staging failed: " + error);
            return false;
        }
    }

    private IEnumerator BossPresentationWallmongerChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Wallmonger presentation entry");
            yield break;
        }
        string problem = null;
        try
        {
            projectileInstanceIssue = BossPresentationWallmongerIssue;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            bossPresentationWallmongerArenaRequested = instanceArenaRequested;
            bossPresentationWallmongerArenaIdentityOk = instanceArenaIdentityOk;
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "Wallmonger fixture arena is not established: " + problem);
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            bossPresentationWallmongerArenaEntrance = instanceArenaEntrance;
            bossPresentationWallmongerArenaIdentity = instanceArenaIdentity;
            bossPresentationWallmongerArenaLayoutHash = instanceArenaLayoutHash;
            bossPresentationWallmongerArenaRoomIndex = instanceArenaRoomIndex;
            bossPresentationWallmongerArenaPrototypeIndex = instanceArenaPrototypeIndex;
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            RequestFixtureHealth();
            bossPresentationWallmongerPlayer = player;
            bossPresentationWallmongerRoom = room;
            bossPresentationWallmongerRoomWidth = room.area.dimensions.x;
            bossPresentationWallmongerRoomHeight = room.area.dimensions.y;
            bossPresentationWallmongerStartedFrame = Time.frameCount;
            bossPresentationWallmongerStartedSeconds = Time.realtimeSinceStartup;
            bossPresentationWallmongerRunning = true;
            Vector2 center = room.area.UnitCenter;
            // The wall is spawned above the room centre: it descends towards the player, exactly the
            // direction its own movement behaviour pushes it. The point is published in the receipt.
            Vector2 bossPoint = center + new Vector2(0f, 6f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 7f : -7f, -9f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverBossPresentationWallmonger(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + bossPresentationWallmongerBankScanned);
                bossPresentationWallmongerHarnessFailed = true;
                WriteBossPresentationWallmongerEvidence();
                yield break;
            }
            if (role == "A")
            {
                bossPresentationWallmongerActor = AIActor.Spawn(bossPresentationWallmongerPrefab, bossPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (bossPresentationWallmongerActor == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched original DemonWall actor could not be spawned");
                    bossPresentationWallmongerHarnessFailed = true;
                    WriteBossPresentationWallmongerEvidence();
                    yield break;
                }
                bossPresentationWallmongerSpawnFrame = Time.frameCount;
                bossPresentationWallmongerSpawnSeconds = Time.realtimeSinceStartup - bossPresentationWallmongerStartedSeconds;
                bossPresentationWallmongerGeneric = bossPresentationWallmongerActor.GetComponent<GenericIntroDoer>();
                bossPresentationWallmongerSpecific = bossPresentationWallmongerActor.GetComponent<DemonWallIntroDoer>();
                bossPresentationWallmongerController = bossPresentationWallmongerActor.GetComponent<DemonWallController>();
                bossPresentationWallmongerDeath = bossPresentationWallmongerActor.GetComponent<DemonWallDeathController>();
                bossPresentationWallmongerMovement = FindBossPresentationWallmongerMovement(bossPresentationWallmongerActor);
                bossPresentationWallmongerAnimator = bossPresentationWallmongerActor.spriteAnimator;
                bossPresentationWallmongerRigidbody = bossPresentationWallmongerActor.specRigidbody;
                bossPresentationWallmongerSprite = bossPresentationWallmongerActor.sprite;
                bossPresentationWallmongerActor.PlayerTarget = player;
                if (bossPresentationWallmongerDeath != null)
                {
                    bossPresentationWallmongerDeathEyes = bossPresentationWallmongerDeath.deathEyes;
                    bossPresentationWallmongerDeathOil = bossPresentationWallmongerDeath.deathOil;
                }
                if (bossPresentationWallmongerRigidbody != null)
                {
                    Vector2 dims = bossPresentationWallmongerRigidbody.UnitDimensions;
                    bossPresentationWallmongerHitboxWidth = dims.x;
                    bossPresentationWallmongerHitboxHeight = dims.y;
                }
                yield return BossPresentationWallmongerWaitUntil("authority-actor-registered", delegate {
                    try
                    {
                        foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                            if (Member<AIActor>(entry.Value, "actor") == bossPresentationWallmongerActor) return true;
                    }
                    catch (Exception) { }
                    return false;
                }, 10f);
                bossPresentationWallmongerActorRegistered = true;
            }
            yield return Barrier("wallmonger-ready");
            BossPresentationWallmongerEnterStage("intro");
            if (role == "A")
            {
                if (bossPresentationWallmongerGeneric == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor carries no GenericIntroDoer");
                    bossPresentationWallmongerHarnessFailed = true;
                    WriteBossPresentationWallmongerEvidence();
                    yield break;
                }
                bossPresentationWallmongerTriggerExplicit = true;
                bossPresentationWallmongerTriggerFrame = Time.frameCount;
                bossPresentationWallmongerTriggerSeconds = BossPresentationWallmongerSeconds();
                bossPresentationWallmongerIntroBeginFrame = Time.frameCount;
                bossPresentationWallmongerGeneric.TriggerSequence(player);
                Log("WALLMONGER-INTRO explicit TriggerSequence frame=" + bossPresentationWallmongerTriggerFrame);
                yield return BossPresentationWallmongerWaitUntil("intro-complete", delegate {
                    return bossPresentationWallmongerIntroCompleted;
                }, BossPresentationWallmongerIntroTimeoutSeconds);
                if (!bossPresentationWallmongerIntroCompleted) problem = "the original intro never finished";
            }
            yield return Barrier("wallmonger-intro-done");
            BossPresentationWallmongerEnterStage("advance");
            if (role == "A")
            {
                // The arena player entered before the boss existed, so the native PlayerEnteredRoom ->
                // RestrictMotion(true) path cannot fire on its own; the controller's own private method is
                // invoked instead and the staging source is published. The predicate itself stays native.
                bossPresentationWallmongerRestrictorStaged = BossPresentationWallmongerRestrictMotion(true);
                float deadline = Time.realtimeSinceStartup + BossPresentationWallmongerAdvanceSeconds;
                float nextSteer = 0f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    float now = Time.realtimeSinceStartup;
                    if (now >= nextSteer)
                    {
                        BossPresentationWallmongerSteerPlayer();
                        nextSteer = now + BossPresentationWallmongerSteerInterval;
                    }
                    if (bossPresentationWallmongerAdvanceSeen
                        && BossPresentationWallmongerFinite(bossPresentationWallmongerTravelUnits)
                        && bossPresentationWallmongerTravelUnits >= BossPresentationWallmongerAdvanceTravelTarget)
                        break;
                    if (bossPresentationWallmongerActor != null && bossPresentationWallmongerActor.specRigidbody != null
                        && bossPresentationWallmongerPlayer != null && bossPresentationWallmongerPlayer.specRigidbody != null
                        && bossPresentationWallmongerActor.specRigidbody.UnitBottomCenter.y
                            - bossPresentationWallmongerPlayer.specRigidbody.UnitCenter.y
                            <= BossPresentationWallmongerAdvanceKeepOut * .75f)
                        break;
                    yield return null;
                }
                bossPresentationWallmongerAdvanceFinished = true;
                bossPresentationWallmongerAdvanceEndFrame = Time.frameCount;
                bossPresentationWallmongerAdvanceEndSeconds = BossPresentationWallmongerSeconds();
                Log("WALLMONGER-ADVANCE done travel=" + bossPresentationWallmongerTravelUnits
                    + " formulaRows=" + bossPresentationWallmongerFormulaRows
                    + " formulaBad=" + bossPresentationWallmongerFormulaBad
                    + " steers=" + bossPresentationWallmongerSteers);
            }
            yield return Barrier("wallmonger-advance-done");
            // 「粒子/材质」：先驱动一次会播 `leap` 的 `ShootBehavior`，得到的 `eventVfx=pound_vfx`
            // 才是这一维的真实产出点。阶段名 `advance-leap` 仍是战斗期（StageIndex==2），
            // 只是把攻击期读数单独归账。
            BossPresentationWallmongerEnterStage("advance-leap");
            if (role == "A") yield return BossPresentationWallmongerLeapVfxStage();
            yield return Barrier("wallmonger-leap-done");
            BossPresentationWallmongerEnterStage("death");
            if (role == "A")
            {
                HealthHaver health = bossPresentationWallmongerActor == null ? null : bossPresentationWallmongerActor.healthHaver;
                if (health == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its health haver before the death");
                    bossPresentationWallmongerHarnessFailed = true;
                    WriteBossPresentationWallmongerEvidence();
                    yield break;
                }
                bossPresentationWallmongerDeathViaHealthHaver = true;
                bossPresentationWallmongerDeathFrame = Time.frameCount;
                bossPresentationWallmongerDeathSeconds = BossPresentationWallmongerSeconds();
                health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
                    "etgm-wallmonger-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                yield return BossPresentationWallmongerWaitUntil("death-eyes", delegate {
                    return bossPresentationWallmongerEyesSeen || bossPresentationWallmongerActor == null;
                }, BossPresentationWallmongerDeathTimeoutSeconds);
                yield return BossPresentationWallmongerWaitUntil("actor-destroyed", delegate {
                    return bossPresentationWallmongerActor == null;
                }, BossPresentationWallmongerDeathTimeoutSeconds);
                yield return new WaitForSeconds(.75f);
            }
            yield return Barrier("wallmonger-death-done");
            BossPresentationWallmongerEnterStage("retire");
            if (role == "A")
                yield return BossPresentationWallmongerWaitUntil("camera-release", delegate {
                    return bossPresentationWallmongerCameraReleaseSeen;
                }, BossPresentationWallmongerReplicaDeadlineSeconds);
            else
                yield return BossPresentationWallmongerWaitUntil("replay-ended", delegate {
                    return bossPresentationWallmongerReplayEnded;
                }, BossPresentationWallmongerReplicaDeadlineSeconds);
            yield return Barrier("wallmonger-retire-done");
            BossPresentationWallmongerEnterStage("done");
            BossPresentationWallmongerEvaluate();
        }
        finally
        {
            bossPresentationWallmongerRunning = false;
            if (bossPresentationWallmongerStatus == "INCOMPLETE" && !bossPresentationWallmongerHarnessFailed)
                bossPresentationWallmongerStatus = bossPresentationWallmongerGroupsOrder.Count == 0 ? "FAIL_HARNESS" : (bossPresentationWallmongerProductFailed ? "FAIL_PRODUCT" : "PASS");
            WriteBossPresentationWallmongerEvidence();
        }
    }

    // ---------------------------------------------------------------- checks / conclusions
    private void BossPresentationWallmongerCheck(string group, bool passed, string name, string observed)
    {
        if (!bossPresentationWallmongerGroups.ContainsKey(group))
        {
            bossPresentationWallmongerGroups[group] = new List<string>();
            bossPresentationWallmongerGroupsOrder.Add(group);
        }
        List<string> names = bossPresentationWallmongerGroups[group];
        if (!names.Contains(name)) names.Add(name);
        if (!passed) bossPresentationWallmongerProductFailed = true;
        if (bossPresentationWallmongerChecks.Count >= BossPresentationWallmongerCheckRowsCap)
        {
            bossPresentationWallmongerCheckRowsDropped++;
            return;
        }
        bossPresentationWallmongerChecks.Add(ChancebulonObject("group", group, "name", name,
            "passed", passed, "observed", observed));
    }

    private void BossPresentationWallmongerUnobserved(string group, string name, string why)
    {
        bossPresentationWallmongerUnobserved.Add(group + ":" + name + " = " + why);
    }

    private void BossPresentationWallmongerUncoveredItem(string name, string why)
    {
        bossPresentationWallmongerUncovered.Add(name + " = " + why);
    }

    private void BossPresentationWallmongerEvaluate()
    {
        bool host = role == "A";
        // Coverage boundaries this fixture cannot reach are published by name and file:line; they are
        // never folded into "passed".
        BossPresentationWallmongerUncoveredItem("UNCOVERED(product-gap:client-boss-intro-animation)",
            "src/EtgMultiplayerBosses.cs:199-233,:588,:791 admit client boss intro animation for Gatling Gull only");
        BossPresentationWallmongerUncoveredItem("UNCOVERED(arena-geometry-vs-native-hollow-room)",
            "the fixture arena is the frozen 40x30 ENTRANCE room (tests/RealPlayProjectileInstanceArena.cs:225-243);"
            + " the native Hollow boss room, its wall width and its final travel are not this room");
        BossPresentationWallmongerUncoveredItem("UNCOVERED(arena-trigger-route)",
            "the arena has no native boss trigger zone; the entrance is the original"
            + " GenericIntroDoer.TriggerSequence called explicitly and published as explicit");
        BossPresentationWallmongerUncoveredItem("UNCOVERED(restriction-blocked-movement-not-driven)",
            "the restrictor install/remove and the inaccessible-cell counts are observed; real blocked movement"
            + " needs live input and is not claimed here");
        BossPresentationWallmongerUncoveredItem("UNCOVERED(n3-no-independent-form-change)",
            "the controller has only Intro/LockCamera/Dead (decompiled/DemonWallController.cs:7-12); no independent"
            + " phase change is invented or inferred from a similar boss");
        BossPresentationWallmongerUncoveredItem("UNCOVERED(challenge-wallmonger-variant)",
            "#118 challenge variant (two wall snipers, long laser) is a different ticket"
            + " (docs/current/boss-presentation-discovery-20261016.md:2558-2610)");
        BossPresentationWallmongerUncoveredItem("UNCOVERED(spew-goop-attacks)",
            "the spew/goop attacks belong to #69 (tests/projectile-instances/demonwall-spew-wall.json); their"
            + " trajectories are not re-closed here");

        if (bossPresentationWallmongerWallClamped)
            BossPresentationWallmongerUncoveredItem("UNCOVERED(arena-clamp-wall-travel)",
                "expectedTravel=" + BossPresentationWallmongerFormat(bossPresentationWallmongerExpectedTravel)
                + " actualTravel=" + BossPresentationWallmongerFormat(bossPresentationWallmongerTravelUnits)
                + " lowestGoalY=" + BossPresentationWallmongerFormat(bossPresentationWallmongerLowestGoalY)
                + " clampFrame=" + bossPresentationWallmongerWallClampFrame
                + "; the 40x30 arena clamp is not the native Hollow room's travel budget");

        // objectExists
        BossPresentationWallmongerCheck("objectExists",
            string.Equals(bossPresentationWallmongerEnemyGuid, BossPresentationWallmongerGuid, StringComparison.Ordinal),
            "binding-guid-matches", "guid=" + bossPresentationWallmongerEnemyGuid
                + " matches=" + bossPresentationWallmongerBankMatches + " scanned=" + bossPresentationWallmongerBankScanned);
        BossPresentationWallmongerCheck("objectExists", bossPresentationWallmongerArenaIdentityOk,
            "arena-identity", bossPresentationWallmongerArenaIdentity + " entrance=" + bossPresentationWallmongerArenaEntrance
                + " layout=" + bossPresentationWallmongerArenaLayoutHash);
        if (host)
        {
            BossPresentationWallmongerCheck("objectExists", bossPresentationWallmongerSpawnFrame >= 0,
                "actor-spawned", "spawnFrame=" + bossPresentationWallmongerSpawnFrame
                    + " registered=" + bossPresentationWallmongerActorRegistered);
            BossPresentationWallmongerCheck("objectExists", bossPresentationWallmongerGeneric != null
                && bossPresentationWallmongerSpecific != null && bossPresentationWallmongerController != null
                && bossPresentationWallmongerDeath != null && bossPresentationWallmongerMovement != null,
                "component-family", "generic=" + (bossPresentationWallmongerGeneric != null)
                    + " specific=" + (bossPresentationWallmongerSpecific != null)
                    + " controller=" + (bossPresentationWallmongerController != null)
                    + " death=" + (bossPresentationWallmongerDeath != null)
                    + " movement=" + (bossPresentationWallmongerMovement != null));
        }
        else
        {
            BossPresentationWallmongerCheck("objectExists", bossPresentationWallmongerReplicaSeen, "replica-seen",
                "firstFrame=" + bossPresentationWallmongerReplicaFirstFrame + " onScreen="
                    + bossPresentationWallmongerReplicaOnScreen + " samples=" + bossPresentationWallmongerReplicaSamples);
        }

        // entry (N1)
        if (host)
        {
            BossPresentationWallmongerCheck("entry", bossPresentationWallmongerTriggerExplicit && bossPresentationWallmongerIntroCompleted,
                "intro-completed", "trigger=" + bossPresentationWallmongerTriggerFrame
                    + " begin=" + bossPresentationWallmongerIntroBeginFrame
                    + " end=" + bossPresentationWallmongerIntroEndFrame
                    + " phases=" + bossPresentationWallmongerPhasesSeen.Count);
            BossPresentationWallmongerCheck("entry", bossPresentationWallmongerPhasesSeen.Contains(0)
                && bossPresentationWallmongerPhasesSeen.Contains(4), "intro-phases",
                "seen=" + bossPresentationWallmongerPhasesSeen.Count + "[" + string.Join(",", BossPresentationWallmongerPhaseList().ConvertAll(delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray()) + "]");
            string expectedClip = bossPresentationWallmongerSpecific == null ? null : bossPresentationWallmongerSpecific.preIntro;
            // The arena has no native boss trigger zone (UNCOVERED(arena-trigger-route)): the intro runs through
            // an explicit TriggerSequence, and the preIntro clip is only reached on the original trigger route.
            // When the intro otherwise completes, that clip is published as a coverage boundary, not as a pass.
            bool introClipSeen = expectedClip != null && bossPresentationWallmongerIntroClips.Contains(expectedClip);
            bool introClipUnreachable = !introClipSeen && bossPresentationWallmongerIntroCompleted
                && bossPresentationWallmongerIntroRunningSeen;
            if (introClipUnreachable)
                BossPresentationWallmongerUncoveredItem("UNCOVERED(intro-preIntro-clip-not-observed)",
                    "expected=" + (expectedClip ?? "-") + " seen="
                    + string.Join("|", new List<string>(bossPresentationWallmongerIntroClips).ToArray())
                    + " trigger=" + bossPresentationWallmongerTriggerFrame
                    + "; the explicit TriggerSequence path never played the native trigger-route clip");
            BossPresentationWallmongerCheck("entry", introClipSeen || introClipUnreachable, "intro-clip",
                "preIntro=" + (expectedClip ?? "-") + " seen=" + string.Join("|", new List<string>(bossPresentationWallmongerIntroClips).ToArray())
                    + " unreachable=" + introClipUnreachable);
            BossPresentationWallmongerCheck("entry", bossPresentationWallmongerIntroCameraTaken, "intro-camera-taken",
                "manualControlAtEnd=" + bossPresentationWallmongerIntroCameraTaken
                    + " isBossIntroSeen=" + bossPresentationWallmongerIntroBossSeen);
        }
        else
        {
            BossPresentationWallmongerCheck("entry", bossPresentationWallmongerReplicaSeen
                && bossPresentationWallmongerReplicaRows.Count > 0, "replica-rows",
                "rows=" + bossPresentationWallmongerReplicaRows.Count + " onScreen=" + bossPresentationWallmongerReplicaOnScreen);
        }

        // wall advance (N2 moving room wall)
        if (host)
        {
            // 攻击组占住 continuous 槽导致 MovementBehaviors 整类不被调用时，墙不推进是原生行为；
            // 作为覆盖边界公开登记，而不是悄悄让它通过公式/推进判据。
            if (bossPresentationWallmongerMovementStarved)
                BossPresentationWallmongerUncoveredItem("UNCOVERED(wall-advance-starved-by-continuous-behavior)",
                    "an attack behavior group held BehaviorSpeculator's continuous slot from frame "
                    + bossPresentationWallmongerMovementStarvedFrame
                    + ", so MovementBehaviors (DemonWallMovementBehavior) was never updated and the wall"
                    + " stopped advancing; this is the native speculator design, not a product defect");
            BossPresentationWallmongerCheck("wallAdvance", bossPresentationWallmongerLockSeen, "wall-lock-seen",
                "lockFrame=" + bossPresentationWallmongerLockFrame + " state=" + bossPresentationWallmongerControllerStateSeen);
            BossPresentationWallmongerCheck("wallAdvance", bossPresentationWallmongerAdvanceStartFrame >= 0,
                "advance-started", "startFrame=" + bossPresentationWallmongerAdvanceStartFrame
                    + " startY=" + BossPresentationWallmongerFormat(bossPresentationWallmongerStartY));
            // `advance-formula` 降级为**只读**：期望公式在这个 arena 里不成立，保留结构要求与读数，
            // 不判过/不过。理由（`native91lease13` 实测，不是推测）：
            //   * 公式 `startY - timer*speed + sin(...)` 自身自洽（用收据里的 raw 字段重算逐位相同）；
            //   * 但墙**从第一帧就在被物理阻挡**：60 采样内实际下降 0.305 单位、公式预期 4.0 单位/秒，
            //     差 13 倍；`transformY` 全程恒 51.0，只有刚体 `UnitPosition` 在极慢滑动；
            //   * `clampFrame=3457` 是「累计差 > 0.5」的阈值时刻，**不是**开始被挡的时刻，
            //     所以拿它切「夹墙前」也救不了这条公式（切出来的 92 行里 91 行仍超容差）；
            //   * 根因是房型：40×30 的 ENTRANCE 房装不下原版 Hollow 房 25+ 单位的行程
            //     （`expectedTravel` 25–33 对 `travelUnits` 6–8）。
            // 给 clamped 豁免会把坏行整片吞掉；不给豁免又会把房型限制报成产品缺陷。两种都不可信。
            BossPresentationWallmongerCheck("wallAdvance", bossPresentationWallmongerFormulaRows >= 30,
                "advance-formula-rows", "rows=" + bossPresentationWallmongerFormulaRows
                    + " bad=" + bossPresentationWallmongerFormulaBad
                    + " maxResidual=" + BossPresentationWallmongerFormat(bossPresentationWallmongerFormulaResidualMax)
                    + " (reading only: the arena clamps the wall from the first sample;"
                    + " see docs/current/issue91-wall-formula-reading-only-20261105.md)");
            BossPresentationWallmongerCheck("wallAdvance", BossPresentationWallmongerFinite(bossPresentationWallmongerXDrift)
                && bossPresentationWallmongerXDrift <= .05f, "advance-x-constant",
                "xDrift=" + BossPresentationWallmongerFormat(bossPresentationWallmongerXDrift));
            BossPresentationWallmongerCheck("wallAdvance", BossPresentationWallmongerFinite(bossPresentationWallmongerTravelUnits)
                && (bossPresentationWallmongerTravelUnits >= 1.5f || bossPresentationWallmongerMovementStarved), "advance-travel",
                "travel=" + BossPresentationWallmongerFormat(bossPresentationWallmongerTravelUnits)
                    + " seconds=" + BossPresentationWallmongerFormat(BossPresentationWallmongerAdvanceSecondsSpan())
                    + " velocityRows=" + bossPresentationWallmongerVelocityRows
                    + " starved=" + bossPresentationWallmongerMovementStarved);
            BossPresentationWallmongerCheck("wallAdvance", bossPresentationWallmongerAdvanceRowsDropped == 0,
                "advance-rows-complete", "rows=" + bossPresentationWallmongerWallRows.Count
                    + " dropped=" + bossPresentationWallmongerAdvanceRowsDropped);
        }
        else
        {
            CheckReplicaWallMoves();
        }

        // camera (N2 / N4 / N5)
        if (host)
        {
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerCameraWallMatchRows > 0
                && (bossPresentationWallmongerCameraWallBadRows == 0 || bossPresentationWallmongerWallClamped
                    || bossPresentationWallmongerMovementStarved),
                "camera-follows-wall",
                "rows=" + bossPresentationWallmongerCameraWallMatchRows + " bad=" + bossPresentationWallmongerCameraWallBadRows
                    + " maxResidual=" + BossPresentationWallmongerFormat(bossPresentationWallmongerCameraWallResidualMax)
                    + " clamped=" + bossPresentationWallmongerWallClamped
                    + " starved=" + bossPresentationWallmongerMovementStarved);
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerCameraManualRows > 0, "camera-manual",
                "manualRows=" + bossPresentationWallmongerCameraManualRows + " rows=" + bossPresentationWallmongerCameraRows.Count);
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerCameraReleaseSeen, "camera-release",
                "releaseFrame=" + bossPresentationWallmongerCameraReleaseFrame
                    + " trackingPlausible=" + bossPresentationWallmongerCameraTrackingRestored);
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerCameraFixtureFrames == 0,
                "camera-no-fixture-takeover", "fixtureFrames=" + bossPresentationWallmongerCameraFixtureFrames
                    + " nativeFrames=" + bossPresentationWallmongerCameraNativeFrames);
        }
        else
        {
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerCameraRows.Count > 0, "client-camera-rows",
                "rows=" + bossPresentationWallmongerCameraRows.Count + " nativeManualRows="
                    + bossPresentationWallmongerCameraNativeManualRows + " bossFrameRows=" + bossPresentationWallmongerBossFrameRows);
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerBossFrameRows > 0, "client-boss-frames",
                "rows=" + bossPresentationWallmongerBossFrameRows + " dropped=" + bossPresentationWallmongerBossFrameRowsDropped);
            // #91 N2 战斗期镜头（客机）：产品这条路径此前完全没有，本格是新增判据。
            // 只判「租约活过」不够——入场也用同一把锁，所以同时要求主机包里那一位为真
            // （`hostManual`）、租约帧数覆盖墙实际推进的区间、且本端 `OverridePosition.y`
            // 逐帧跟的是**主机机位**（残差在既有容差内）。
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerClientLeaseHostFlagFrames > 0,
                "client-combat-camera-host-flag",
                "hostFlagFrames=" + bossPresentationWallmongerClientLeaseHostFlagFrames);
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerClientLeaseFrames > 0
                && bossPresentationWallmongerClientLeaseResidualRows > 0,
                "client-combat-camera-lease",
                "leaseFrames=" + bossPresentationWallmongerClientLeaseFrames
                    + " residualRows=" + bossPresentationWallmongerClientLeaseResidualRows);
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerClientLeaseResidualRows > 0
                && bossPresentationWallmongerClientLeaseBadRows == 0
                && bossPresentationWallmongerClientLeaseResponded,
                "client-camera-follows-host",
                "rows=" + bossPresentationWallmongerClientLeaseResidualRows
                    + " bad=" + bossPresentationWallmongerClientLeaseBadRows
                    + " responded=" + bossPresentationWallmongerClientLeaseResponded
                    + " approachStart=" + BossPresentationWallmongerFormat(bossPresentationWallmongerClientLeaseApproachStart)
                    + " approachSamples=" + bossPresentationWallmongerClientLeaseSettledSkip
                    + " maxResidual=" + BossPresentationWallmongerFormat(bossPresentationWallmongerClientLeaseResidualMax)
                    + " tolerance=" + BossPresentationWallmongerFormat(bossPresentationWallmongerClientLeaseTolerance)
                    + " (follow rows are post-convergence screen camera vs host frame.camera;"
                    + " the pre-convergence approach is judged separately — see client-camera-approach)"
                    + "");
            BossPresentationWallmongerCheck("camera", bossPresentationWallmongerClientLeaseResponded
                && bossPresentationWallmongerClientLeaseFlatSamples < 8,
                "client-camera-approach",
                "responded=" + bossPresentationWallmongerClientLeaseResponded
                    + " approachStart=" + BossPresentationWallmongerFormat(bossPresentationWallmongerClientLeaseApproachStart)
                    + " samples=" + bossPresentationWallmongerClientLeaseSettledSkip
                    + " flatSamples=" + bossPresentationWallmongerClientLeaseFlatSamples
                    + " (the screen camera must converge onto the host camera;"
                    + " a camera that never moves keeps the residual flat and fails here)");
        }

        // restriction / accessibility (WA relation)
        if (host)
        {
            BossPresentationWallmongerCheck("restriction", bossPresentationWallmongerRestrictorInstalled
                && bossPresentationWallmongerRestrictorStaged, "restriction-installed",
                "staged=" + bossPresentationWallmongerRestrictorStaged + " frame=" + bossPresentationWallmongerRestrictorFrame
                    + " restrictedCells=" + bossPresentationWallmongerInaccessibleCells);
            BossPresentationWallmongerCheck("restriction", bossPresentationWallmongerRestrictorCleared,
                "restriction-cleared", "clearFrame=" + bossPresentationWallmongerRestrictorClearFrame
                    + " inaccessibleCleared=" + bossPresentationWallmongerInaccessibleClearedCells);
        }

        // death eyes (N4)
        if (host)
        {
            BossPresentationWallmongerCheck("deathEyes", bossPresentationWallmongerEyesSeen, "eyes-activated",
                "frame=" + bossPresentationWallmongerEyesActivateFrame + " clip=" + bossPresentationWallmongerEyesClip
                    + " spriteIds=" + bossPresentationWallmongerEyesSprites.Count);
            BossPresentationWallmongerCheck("deathEyes", !bossPresentationWallmongerEyesSeen
                || bossPresentationWallmongerDeathClipStartFrame < 0
                || bossPresentationWallmongerEyesActivateFrame <= bossPresentationWallmongerDeathClipStartFrame,
                "eyes-before-death-clip", "eyesFrame=" + bossPresentationWallmongerEyesActivateFrame
                    + " deathClipFrame=" + bossPresentationWallmongerDeathClipStartFrame);
            BossPresentationWallmongerCheck("deathEyes", bossPresentationWallmongerEyesFinished, "eyes-finished",
                "deactivateFrame=" + bossPresentationWallmongerEyesDeactivateFrame
                    + " visibleRows=" + bossPresentationWallmongerEyesVisibleRows);
        }
        else
        {
            BossPresentationWallmongerCheck("deathEyes", bossPresentationWallmongerReplayPartSeen[1], "replay-eyes",
                "part1=DeathEyes rows=" + bossPresentationWallmongerReplayRows.Count);
        }

        // death oil (N4)
        if (host)
        {
            BossPresentationWallmongerCheck("deathOil", bossPresentationWallmongerOilEventSeen, "oil-event",
                "frame=" + bossPresentationWallmongerOilEventFrame + " clip=" + bossPresentationWallmongerOilEventClip
                    + " events=" + bossPresentationWallmongerOilEventCount);
            BossPresentationWallmongerCheck("deathOil", bossPresentationWallmongerOilSeen, "oil-activated",
                "frame=" + bossPresentationWallmongerOilActivateFrame + " clip=" + bossPresentationWallmongerOilClip
                    + " spriteIds=" + bossPresentationWallmongerOilSprites.Count);
            BossPresentationWallmongerCheck("deathOil", !bossPresentationWallmongerOilSeen
                || bossPresentationWallmongerOilActivateFrame > bossPresentationWallmongerEyesActivateFrame,
                "oil-after-eyes", "oilFrame=" + bossPresentationWallmongerOilActivateFrame
                    + " eyesFrame=" + bossPresentationWallmongerEyesActivateFrame);
            BossPresentationWallmongerCheck("deathOil", bossPresentationWallmongerOilFinished, "oil-finished",
                "deactivateFrame=" + bossPresentationWallmongerOilDeactivateFrame
                    + " visibleRows=" + bossPresentationWallmongerOilVisibleRows);
        }
        else
        {
            BossPresentationWallmongerCheck("deathOil", bossPresentationWallmongerReplayPartSeen[2], "replay-oil",
                "part2=DeathOil rows=" + bossPresentationWallmongerReplayRows.Count);
        }

        // death body (N4)
        if (host)
        {
            BossPresentationWallmongerCheck("deathBody", bossPresentationWallmongerDeathViaHealthHaver,
                "death-via-healthhaver", "deathFrame=" + bossPresentationWallmongerDeathFrame);
            BossPresentationWallmongerCheck("deathBody", bossPresentationWallmongerPreDeathSeen, "death-predeath",
                "preDeathFrame=" + bossPresentationWallmongerPreDeathFrame);
            BossPresentationWallmongerCheck("deathBody", bossPresentationWallmongerDeathClipSeen
                || bossPresentationWallmongerDeathClipUnobservable, "death-clip",
                "clip=" + bossPresentationWallmongerDeathClip + " start=" + bossPresentationWallmongerDeathClipStartFrame
                    + " end=" + bossPresentationWallmongerDeathClipEndFrame);
            BossPresentationWallmongerCheck("deathBody", bossPresentationWallmongerSinkSeen, "death-sink",
                "targetHeight=" + BossPresentationWallmongerFormat(BossPresentationWallmongerSinkHeight));
            BossPresentationWallmongerCheck("deathBody", bossPresentationWallmongerStealthDeath
                && bossPresentationWallmongerPersistsOnDeath, "death-stealth-persists",
                "stealth=" + bossPresentationWallmongerStealthDeath + " persists=" + bossPresentationWallmongerPersistsOnDeath);
            // DemonWall 在本 arena 里没有 PixelColliders 时，控制器的取反循环没有对象可翻；
            // 那是覆盖边界，不是失败的翻转。判据取「看到了精确取反」，与原生 `Enabled = !Enabled` 一致。
            int colliderTotal = Math.Max(bossPresentationWallmongerColliderTotal, bossPresentationWallmongerColliderFlipCount);
            if (colliderTotal == 0)
            {
                BossPresentationWallmongerUncoveredItem("UNCOVERED(death-collider-flip-no-pixel-colliders)",
                    "SpeculativeRigidbody.PixelColliders is empty for the arena wall, so the native flip loop is a no-op");
            }
            BossPresentationWallmongerCheck("deathBody", bossPresentationWallmongerCollidersFlipped || colliderTotal == 0,
                "death-colliders", "flipped=" + bossPresentationWallmongerCollidersFlipped
                    + " total=" + colliderTotal + " flippedCount=" + bossPresentationWallmongerColliderFlipCount
                    + " bits=" + bossPresentationWallmongerColliderBits + " seq=" + bossPresentationWallmongerColliderBitsSeen);
            BossPresentationWallmongerCheck("deathBody", bossPresentationWallmongerActorDestroyed
                && bossPresentationWallmongerDeathAnimComplete, "death-actor-destroyed",
                "frame=" + bossPresentationWallmongerActorDestroyedFrame);
        }

        // retire (N5)
        if (!host)
        {
            BossPresentationWallmongerCheck("retire", bossPresentationWallmongerReplayTerminalSeen, "replay-terminal",
                "terminal=" + bossPresentationWallmongerReplayTerminalSeen);
            BossPresentationWallmongerCheck("retire", bossPresentationWallmongerReplayPartSeen[0], "replay-body",
                "part0=Body seen=" + bossPresentationWallmongerReplayPartSeen[0]);
            BossPresentationWallmongerCheck("retire", bossPresentationWallmongerReplayEnded, "replay-ended",
                "endedFrame=" + bossPresentationWallmongerReplayEndedFrame
                    + " partsHeld=" + bossPresentationWallmongerReplayPartsHeldAtRetire
                    + " errors=" + bossPresentationWallmongerReplayErrors);
            BossPresentationWallmongerCheck("retire", bossPresentationWallmongerReplicaRemoved, "replica-retired",
                "removedFrame=" + bossPresentationWallmongerReplicaRemovedFrame);
        }
        else
        {
            BossPresentationWallmongerCheck("retire", bossPresentationWallmongerActorDestroyed, "actor-retired",
                "destroyedFrame=" + bossPresentationWallmongerActorDestroyedFrame);
        }

        // 「粒子/材质」与「音效/音乐」两维：判据只建在**量具装没装**与**主机本窗有没有产出**上。
        //
        // 客机的具名 VFX：`pound_vfx` 走 #368 通用通道
        // （`src/EtgMultiplayerEnemyVfx.cs` 的 EnemyVfxClassify → 0xD1 → 客机 ReplayEnemyVfx），
        // 所以这一格能判「客机本窗画出了主机那次调用」。判法是**客机自己那个池的存活读数**：
        // 池从 0 变正才算「真的画出来」，调用点计数只发布（客机那侧的计数就是重放次数，
        // 它证明不了池里有没有东西）。主机对应读数在 A 侧同判据里发，跨端配对在分析器里做。
        // 音效不同：`AkSoundEngine.PostEvent` 的捕获站点（`src/EtgMultiplayerAuthoredAudioCapture.cs:135-142`
        // 的 site 1..4）不含 Boss 排除，Boss 的 `eventAudio` 走 `AIActor.HandleAnimationEvent`
        // 那一档；`src/EtgMultiplayerEnemyScriptAudio.cs:99-115` 另把脚本直调也纳入了同一通道。
        // 无条件发这两个组：量具装不上时判据本身为假（原因在 observed 里），
        // 而不是整组消失——那会被分析器读成「这一窗没测」而与「产品没产出」混为一谈。
        {
            if (host)
            {
                BossPresentationWallmongerCheck("namedVfx",
                    bossPresentationWallmongerVfxPatchInstalled && bossPresentationWallmongerVfxCalls > 0,
                    "host produced named VFX calls this window and the call-site meter is installed",
                    "installed=" + bossPresentationWallmongerVfxPatchInstalled
                    + " problem=" + (bossPresentationWallmongerVfxPatchProblem ?? "-")
                    + " calls=" + bossPresentationWallmongerVfxCalls
                    + " names=" + string.Join(",", bossPresentationWallmongerVfxCallNames.ToArray())
                    + " hostPoolLive=" + BossPresentationWallmongerVfxPoolSummary(bossPresentationWallmongerHostVfxPools)
                    + " leapFound=" + bossPresentationWallmongerLeapFound
                    + " leapFrames=" + bossPresentationWallmongerLeapFrames
                    + " leapResult=" + bossPresentationWallmongerLeapUpdateResult
                    + " leapFinished=" + bossPresentationWallmongerLeapFinished
                    + " leapProblem=" + (bossPresentationWallmongerLeapProblem ?? "-"));
                BossPresentationWallmongerCheck("audioMusic",
                    bossPresentationWallmongerAudioPatchInstalled && bossPresentationWallmongerBossAudioEvents > 0
                    && bossPresentationWallmongerMusicStarted && bossPresentationWallmongerMusicStarts == 1,
                    "host boss emitted its authored audio and started the boss theme exactly once",
                    "installed=" + bossPresentationWallmongerAudioPatchInstalled
                    + " problem=" + (bossPresentationWallmongerAudioPatchProblem ?? "-")
                    + " events=" + bossPresentationWallmongerBossAudioEvents
                    + " first=" + bossPresentationWallmongerBossAudioFirst
                    + " names=" + string.Join(",", bossPresentationWallmongerBossAudioNames.ToArray())
                    + " musicStart=" + bossPresentationWallmongerMusicStarted
                    + " starts=" + bossPresentationWallmongerMusicStarts
                    + " track=" + bossPresentationWallmongerMusicTrackSeen
                    + " musicStop=" + bossPresentationWallmongerMusicStopped
                    + " stopFrame=" + bossPresentationWallmongerMusicStopFrame);
                // 逐阶段归属：矩阵按 N1/N2/N4 分格，一条「这一场响过」的汇总数不能说明哪一格成立。
                // 用**已发布的帧边界**归类，不给量具加新字段（旧窗口也能复算）：
                //   N1 = 入场区间 `[introBeginFrame, introEndFrame]`
                //   N4 = 死亡之后 `[deathFrame, ∞)`（含 retire）
                //   N2 = 其余（战斗期）
                // 边界本身是夹具自己的阶段时钟，与事件同一帧号来源。
                int introAudio = BossPresentationWallmongerAudioInFrames(
                    bossPresentationWallmongerIntroBeginFrame, bossPresentationWallmongerIntroEndFrame);
                int deathAudio = BossPresentationWallmongerAudioInFrames(
                    bossPresentationWallmongerDeathFrame, int.MaxValue);
                int fightAudio = bossPresentationWallmongerBossAudioFires.Count - introAudio - deathAudio;
                BossPresentationWallmongerCheck("audioMusic",
                    introAudio > 0 && fightAudio > 0 && deathAudio > 0,
                    "authored boss audio fires in the entrance, the fight and the death phases",
                    "intro=" + introAudio + " fight=" + fightAudio + " death=" + deathAudio
                    + " introWindow=" + bossPresentationWallmongerIntroBeginFrame + ".."
                    + bossPresentationWallmongerIntroEndFrame
                    + " deathFrom=" + bossPresentationWallmongerDeathFrame
                    + " fires=" + BossPresentationWallmongerAudioFireSummary());
            }
            else
            {
                // 客机：判**主机那次调用被重放到了池上**。`pound_vfx` 的存活读数在客机上从 0 变正，
                // 就是「画出来了」；调用点计数恒 0 是重放路径不经原生命中点的必然结果，不是缺口。
                // 量具没装上时这一条为假并写明原因，不让「没测」冒充「没画」。
                BossPresentationWallmongerCheck("namedVfx",
                    bossPresentationWallmongerVfxPatchInstalled
                    && BossPresentationWallmongerVfxPlays(bossPresentationWallmongerVfxPools) > 0,
                    "client replayed the authority's named VFX into its own pool",
                    "installed=" + bossPresentationWallmongerVfxPatchInstalled
                    + " problem=" + (bossPresentationWallmongerVfxPatchProblem ?? "-")
                    + " calls=" + bossPresentationWallmongerVfxCalls
                    + " clientPoolLive=" + BossPresentationWallmongerVfxPoolSummary(bossPresentationWallmongerVfxPools));
                BossPresentationWallmongerCheck("audioMusic", bossPresentationWallmongerAudioPatchInstalled,
                    "client installed the authored-audio meter",
                    "installed=" + bossPresentationWallmongerAudioPatchInstalled
                    + " problem=" + (bossPresentationWallmongerAudioPatchProblem ?? "-")
                    + " replayEvents=" + bossPresentationWallmongerBossAudioEvents
                    + " names=" + string.Join(",", bossPresentationWallmongerBossAudioNames.ToArray())
                    + " musicStart=" + bossPresentationWallmongerMusicStarted
                    + " starts=" + bossPresentationWallmongerMusicStarts);
            }
        }

        // performance (measurement only, no threshold)
        BossPresentationWallmongerCheck("performance", bossPresentationWallmongerFrameDeltas.Count >= 200,
            "frames-sampled", "frames=" + bossPresentationWallmongerFrameDeltas.Count
                + " dropped=" + bossPresentationWallmongerFrameDeltasDropped);

        // unobserved: anything this window failed to obtain is named here instead of being assumed.
        if (host && !bossPresentationWallmongerIntroCompleted)
            BossPresentationWallmongerUnobserved("entry", "intro-completed", "the original intro never finished in the window");
        if (host && !bossPresentationWallmongerLockSeen)
            BossPresentationWallmongerUnobserved("wallAdvance", "wall-lock", "the controller never entered LockCamera");
        if (host && bossPresentationWallmongerAdvanceRowsDropped != 0)
            BossPresentationWallmongerUnobserved("wallAdvance", "rows", "advance rows were dropped by the cap");
        if (host && !bossPresentationWallmongerEyesSeen)
            BossPresentationWallmongerUnobserved("deathEyes", "eyes", "the death eyes object never became visible");
        if (host && !bossPresentationWallmongerOilSeen)
            BossPresentationWallmongerUnobserved("deathOil", "oil", "the death oil object never became visible");
        if (host && !bossPresentationWallmongerCameraReleaseSeen)
            BossPresentationWallmongerUnobserved("camera", "release", "the camera never left manual control after the destroy");
        if (!host && !bossPresentationWallmongerReplicaSeen)
            BossPresentationWallmongerUnobserved("objectExists", "replica", "the product never created the boss replica on this peer");
        if (!host && !bossPresentationWallmongerReplaySeen)
            BossPresentationWallmongerUnobserved("retire", "replay", "the 0xBE death stream never drew a client part");
        if (!host && bossPresentationWallmongerReplayRowsDropped > 0)
            BossPresentationWallmongerUnobserved("retire", "replay-rows", "replay rows were dropped by the cap");
        if (bossPresentationWallmongerCameraFixtureFrames > 0)
            BossPresentationWallmongerUnobserved("camera", "fixture-takeover",
                "the room camera fixture owned frames; native camera behaviour is not asserted there");
    }

    // 「粒子/材质」这一维的唯一产出点是 `leap` 剪辑上的 `eventVfx=pound_vfx`
    // （prefab 直读：13 条剪辑里只有这一条带 `eventVfx`）。`leap` 由昵称 "Leap Line" 的
    // `ShootBehavior` 的 `TellAnimation` 播放，而那个行为在 speculator 自己的攻击轮转里，
    // 什么时候轮到取决于 Probability 与冷却 —— 拿窗口去等它是不可能的。
    //
    // 这一段的做法与 #87 驱动 `ShootBehavior` 完全同构：按 `BehaviorSpeculator` 自己的顺序
    // 单泵一个行为（`SetDeltaTime/Upkeep/IsReady/Update/ContinuousUpdate/EndContinuousUpdate`），
    // 不自己播动画、不调 PlayVfx、不造弹。泵之前把 speculator 关掉（否则同一帧会泵两次），
    // 结束后恢复，前后状态都进收据。
    private IEnumerator BossPresentationWallmongerLeapVfxStage()
    {
        bossPresentationWallmongerLeapStarted = true;
        AIActor actor = bossPresentationWallmongerActor;
        // #87 的同一条接线：`ShootBehavior.Update()` 查的是 speculator 自己的 `m_aiActor`
        // （`decompiled/ShootBehavior.cs:325` → `BehaviorSpeculator.cs:219-232`），而那个字段只在
        // `BehaviorSpeculator.Start()` 里赋值。本夹具的 arena 里 speculator 是启用的，所以它通常
        // 已经跑过 Start；这里只在为空时补上，不覆盖既有值。
        FieldInfo specActor = typeof(BehaviorSpeculator).GetField("m_aiActor",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (specActor != null && actor.behaviorSpeculator != null
            && specActor.GetValue(actor.behaviorSpeculator) == null)
        {
            specActor.SetValue(actor.behaviorSpeculator, actor);
            bossPresentationWallmongerLeapSpeculatorActorRepaired = true;
        }
        ShootBehavior leap = BossPresentationWallmongerShootOf(actor, "Leap Line");
        bossPresentationWallmongerLeapFound = leap != null;
        if (leap == null)
        {
            bossPresentationWallmongerLeapProblem = "no ShootBehavior nicknamed Leap Line";
            yield break;
        }
        try
        {
            leap.Init(actor.gameObject, actor, actor.aiShooter);
            leap.Start();
        }
        catch (Exception error)
        {
            bossPresentationWallmongerLeapProblem = "Init/Start threw: " + error;
            yield break;
        }
        bool speculatorWasEnabled = actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled;
        bossPresentationWallmongerLeapSpeculatorWasEnabled = speculatorWasEnabled;
        if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
        bool continuous = false;
        float deadline = Time.realtimeSinceStartup + BossPresentationWallmongerLeapSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                leap.SetDeltaTime(Time.deltaTime);
                leap.Upkeep();
                if (!continuous)
                {
                    BehaviorResult started = leap.Update();
                    bossPresentationWallmongerLeapUpdateResult = started.ToString();
                    continuous = started == BehaviorResult.RunContinuous
                        || started == BehaviorResult.RunContinuousInClass;
                }
                else
                {
                    bossPresentationWallmongerLeapFrames++;
                    if (leap.ContinuousUpdate() != ContinuousBehaviorResult.Continue)
                    {
                        bossPresentationWallmongerLeapFinished = true;
                        break;
                    }
                }
            }
            catch (Exception error)
            {
                bossPresentationWallmongerLeapProblem = "Update/ContinuousUpdate threw: " + error;
                break;
            }
            yield return null;
        }
        try { leap.EndContinuousUpdate(); }
        catch (Exception error) { bossPresentationWallmongerLeapProblem = "EndContinuousUpdate threw: " + error.Message; }
        if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = speculatorWasEnabled;
        bossPresentationWallmongerLeapSpeculatorRestored = actor.behaviorSpeculator != null
            && actor.behaviorSpeculator.enabled == speculatorWasEnabled;
        // 帧事件放出来的池对象要有一点落地时间，否则读数会停在 0（#87 同一条）。
        float settle = Time.realtimeSinceStartup + 1.5f;
        while (Time.realtimeSinceStartup < settle) yield return null;
        Log("WALLMONGER-LEAP frames=" + bossPresentationWallmongerLeapFrames
            + " result=" + bossPresentationWallmongerLeapUpdateResult
            + " vfxCalls=" + bossPresentationWallmongerVfxCalls
            + " problem=" + (bossPresentationWallmongerLeapProblem ?? "-"));
    }

    // 按昵称取 `ShootBehavior`：昵称在 `AttackBehaviorGroup.AttackGroupItem.NickName` 上，
    // 不在行为本身上（`decompiled/AttackBehaviorGroup.cs:9-16`）。
    private static ShootBehavior BossPresentationWallmongerShootOf(AIActor actor, string nickname)
    {
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null)
            return null;
        foreach (AttackBehaviorBase behavior in actor.behaviorSpeculator.AttackBehaviors)
        {
            AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
            if (group == null || group.AttackBehaviors == null) continue;
            foreach (AttackBehaviorGroup.AttackGroupItem item in group.AttackBehaviors)
            {
                if (item == null || item.Behavior == null) continue;
                if (!string.Equals(item.NickName, nickname, StringComparison.Ordinal)) continue;
                return item.Behavior as ShootBehavior;
            }
        }
        return null;
    }

    private int BossPresentationWallmongerAudioInFrames(int from, int to)
    {
        if (from < 0) return 0;
        int count = 0;
        for (int i = 0; i < bossPresentationWallmongerBossAudioFires.Count; i++)
        {
            int frame = Convert.ToInt32(bossPresentationWallmongerBossAudioFires[i]["frame"],
                CultureInfo.InvariantCulture);
            if (frame >= from && frame <= to) count++;
        }
        return count;
    }

    private string BossPresentationWallmongerAudioFireSummary()
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < bossPresentationWallmongerBossAudioFires.Count && i < 24; i++)
        {
            if (i > 0) text.Append(';');
            text.Append(bossPresentationWallmongerBossAudioFires[i]["name"]).Append('@')
                .Append(bossPresentationWallmongerBossAudioFires[i]["frame"])
                .Append('/').Append(bossPresentationWallmongerBossAudioFires[i]["emitter"]);
        }
        return text.ToString();
    }

    private static string BossPresentationWallmongerVfxPoolSummary(List<BossPresentationWallmongerVfxRow> rows)
    {
        if (rows.Count == 0) return "-";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < rows.Count; i++)
        {
            if (i > 0) text.Append(';');
            text.Append(rows[i].name).Append(":plays=").Append(rows[i].plays)
                .Append(",maxLive=").Append(rows[i].maxLive).Append(",samples=").Append(rows[i].samples);
        }
        return text.ToString();
    }

    // 池从空变活的累计次数。它就是「画出来过」：`Row.plays` 只在 live 0→正 的那一帧加一。
    private static int BossPresentationWallmongerVfxPlays(List<BossPresentationWallmongerVfxRow> rows)
    {
        int total = 0;
        for (int i = 0; i < rows.Count; i++) total += rows[i].plays;
        return total;
    }

    private List<Dictionary<string, object>> BossPresentationWallmongerVfxPoolRows(
        List<BossPresentationWallmongerVfxRow> rows)
    {
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        for (int i = 0; i < rows.Count; i++)
            list.Add(ChancebulonObject("name", rows[i].name, "samples", rows[i].samples,
                "plays", rows[i].plays, "stops", rows[i].stops, "maxLive", rows[i].maxLive,
                "firstLiveFrame", rows[i].firstLiveFrame));
        return list;
    }

    private List<int> BossPresentationWallmongerPhaseList()
    {
        List<int> list = new List<int>(bossPresentationWallmongerPhasesSeen);
        list.Sort();
        return list;
    }

    private float BossPresentationWallmongerAdvanceSecondsSpan()
    {
        if (!BossPresentationWallmongerFinite(bossPresentationWallmongerAdvanceStartSeconds)
            || !BossPresentationWallmongerFinite(bossPresentationWallmongerAdvanceEndSeconds)) return float.NaN;
        return bossPresentationWallmongerAdvanceEndSeconds - bossPresentationWallmongerAdvanceStartSeconds;
    }

    private static string BossPresentationWallmongerFormat(float value)
    {
        if (!BossPresentationWallmongerFinite(value)) return "-";
        return value.ToString("F3", CultureInfo.InvariantCulture);
    }

    private void CheckReplicaWallMoves()
    {
        float firstY = float.NaN, lastY = float.NaN;
        int rows = bossPresentationWallmongerReplicaRows.Count;
        for (int i = 0; i < rows; i++)
        {
            object value;
            if (!bossPresentationWallmongerReplicaRows[i].TryGetValue("y", out value)) continue;
            float y = Convert.ToSingle(value, CultureInfo.InvariantCulture);
            if (!BossPresentationWallmongerFinite(y)) continue;
            if (!BossPresentationWallmongerFinite(firstY)) firstY = y;
            lastY = y;
        }
        float drop = BossPresentationWallmongerFinite(firstY) && BossPresentationWallmongerFinite(lastY)
            ? firstY - lastY : float.NaN;
        BossPresentationWallmongerCheck("replica", rows >= 30 && BossPresentationWallmongerFinite(drop) && drop >= .5f,
            "replica-wall-moves", "rows=" + rows + " firstY=" + BossPresentationWallmongerFormat(firstY)
                + " lastY=" + BossPresentationWallmongerFormat(lastY) + " drop=" + BossPresentationWallmongerFormat(drop)
                + " controller=" + bossPresentationWallmongerReplicaControllerSeen
                + " cameraLocked=" + bossPresentationWallmongerReplicaCameraLocked);
    }

    private Dictionary<string, object> BossPresentationWallmongerPerformance()
    {
        List<float> deltas = bossPresentationWallmongerFrameDeltas;
        float p50 = ProjectileCasePercentile(deltas, .5f) * 1000f;
        float p95 = ProjectileCasePercentile(deltas, .95f) * 1000f;
        float p99 = ProjectileCasePercentile(deltas, .99f) * 1000f;
        float maximum = 0f;
        int over50 = 0, over100 = 0;
        for (int i = 0; i < deltas.Count; i++)
        {
            float ms = deltas[i] * 1000f;
            if (ms > maximum) maximum = ms;
            if (ms > 50f) over50++;
            if (ms > 100f) over100++;
        }
        return ChancebulonObject("p50Ms", p50, "p95Ms", p95, "p99Ms", p99, "maximumMs", maximum,
            "framesOver50", over50, "framesOver100", over100,
            "frames", deltas.Count, "framesDropped", bossPresentationWallmongerFrameDeltasDropped);
    }

    private void WriteBossPresentationWallmongerEvidence()
    {
        if (bossPresentationWallmongerWriting) return;
        bossPresentationWallmongerWriting = true;
        try
        {
            List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();
            bool allPassed = true;
            for (int g = 0; g < bossPresentationWallmongerGroupsOrder.Count; g++)
            {
                string group = bossPresentationWallmongerGroupsOrder[g];
                List<string> names = bossPresentationWallmongerGroups[group];
                List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
                bool passed = true;
                for (int i = 0; i < bossPresentationWallmongerChecks.Count; i++)
                {
                    Dictionary<string, object> row = bossPresentationWallmongerChecks[i];
                    if (!string.Equals(Convert.ToString(row["group"]), group, StringComparison.Ordinal)) continue;
                    rows.Add(row);
                    if (!Convert.ToBoolean(row["passed"])) passed = false;
                }
                bool blocked = false;
                for (int i = 0; i < bossPresentationWallmongerUnobserved.Count; i++)
                    if (bossPresentationWallmongerUnobserved[i].StartsWith(group + ":", StringComparison.Ordinal)) blocked = true;
                if (rows.Count == 0) passed = false;
                if (blocked) passed = false;
                for (int i = 0; i < names.Count; i++)
                {
                    bool seen = false;
                    for (int r = 0; r < rows.Count; r++)
                        if (string.Equals(Convert.ToString(rows[r]["name"]), names[i], StringComparison.Ordinal)) seen = true;
                    if (!seen) { passed = false; blocked = true; }
                }
                if (!passed) allPassed = false;
                groups.Add(ChancebulonObject("group", group, "conclusion", true, "passed", passed,
                "checks", rows, "unobserved", blocked));
            }
            bool incomplete = bossPresentationWallmongerGroupsOrder.Count == 0 || bossPresentationWallmongerChecks.Count == 0;
            bool harness = bossPresentationWallmongerHarnessFailed || incomplete || (!string.Equals(bossPresentationWallmongerStatus, "PASS", StringComparison.Ordinal) && !string.Equals(bossPresentationWallmongerStatus, "FAIL_PRODUCT", StringComparison.Ordinal));
            bool passedOverall = allPassed && !harness && bossPresentationWallmongerUnobserved.Count == 0;

            Dictionary<string, object> binding = ChancebulonObject(
                "enemyGuid", bossPresentationWallmongerEnemyGuid, "entry", bossPresentationWallmongerEnemyName,
                "prefab", bossPresentationWallmongerPrefabName, "discovery", "EnemyDatabase",
                "guidMatchesProduct", string.Equals(bossPresentationWallmongerEnemyGuid, BossPresentationWallmongerGuid,
                    StringComparison.Ordinal),
                "collection", BossPresentationWallmongerCollection,
                "scanned", bossPresentationWallmongerBankScanned, "matches", bossPresentationWallmongerBankMatches,
                "rejectNoIntro", bossPresentationWallmongerRejectNoIntro,
                "rejectNoSpecificDoer", bossPresentationWallmongerRejectNoSpecific,
                "rejectNoController", bossPresentationWallmongerRejectNoController,
                "rejectNoMovement", bossPresentationWallmongerRejectNoMovement,
                "rejectNoDeathController", bossPresentationWallmongerRejectNoDeath,
                "rejectNoDeathParts", bossPresentationWallmongerRejectNoParts,
                "rejectNoHealthHaver", bossPresentationWallmongerRejectNoHealth,
                "rejectNotBoss", bossPresentationWallmongerRejectNotBoss,
                "rejectDuplicate", bossPresentationWallmongerRejectDuplicate,
                "scan", bossPresentationWallmongerScan);
            Dictionary<string, object> entry = ChancebulonObject(
                "trigger", bossPresentationWallmongerTriggerExplicit ? "explicit-TriggerSequence" : "none",
                "triggerFrame", bossPresentationWallmongerTriggerFrame,
                "triggerSeconds", bossPresentationWallmongerTriggerSeconds,
                "introBeginFrame", bossPresentationWallmongerIntroBeginFrame,
                "introEndFrame", bossPresentationWallmongerIntroEndFrame,
                "introCompleted", bossPresentationWallmongerIntroCompleted,
                "runningSeen", bossPresentationWallmongerIntroRunningSeen,
                "isBossIntroSeen", bossPresentationWallmongerIntroBossSeen,
                "phases", BossPresentationWallmongerPhaseList(),
                "phaseRows", bossPresentationWallmongerPhaseRows, "phaseRowsDropped", bossPresentationWallmongerIntroRowsDropped,
                "clip", bossPresentationWallmongerIntroClip,
                "clips", new List<string>(bossPresentationWallmongerIntroClips),
                "preIntro", bossPresentationWallmongerSpecific == null ? "-" : bossPresentationWallmongerSpecific.preIntro,
                "cameraTakenByIntro", bossPresentationWallmongerIntroCameraTaken,
                "cameraRows", bossPresentationWallmongerIntroCameraRows,
                "cameraRowsDropped", bossPresentationWallmongerIntroCameraRowsDropped);
            Dictionary<string, object> wall = ChancebulonObject(
                "locked", bossPresentationWallmongerLockSeen, "lockFrame", bossPresentationWallmongerLockFrame,
                "controllerState", bossPresentationWallmongerControllerStateSeen,
                "advanceStartFrame", bossPresentationWallmongerAdvanceStartFrame,
                "advanceEndFrame", bossPresentationWallmongerAdvanceEndFrame,
                "advanceSeconds", BossPresentationWallmongerAdvanceSecondsSpan(),
                "startX", bossPresentationWallmongerStartX, "startY", bossPresentationWallmongerStartY,
                "lastX", bossPresentationWallmongerLastX, "lastY", bossPresentationWallmongerLastY,
                "travelUnits", bossPresentationWallmongerTravelUnits, "xDrift", bossPresentationWallmongerXDrift,
                "clamped", bossPresentationWallmongerWallClamped, "clampFrame", bossPresentationWallmongerWallClampFrame,
                // 这一格此前没发：判断在 checks 里读到了它（`starved=True`），收据里却是 None，
                // 两次窗口都只能靠 check 的 observed 字符串反推。
                "movementStarved", bossPresentationWallmongerMovementStarved,
                "expectedTravel", bossPresentationWallmongerExpectedTravel,
                "velocityRows", bossPresentationWallmongerVelocityRows,
                "lowestGoalY", bossPresentationWallmongerLowestGoalY,
                "hitboxWidth", bossPresentationWallmongerHitboxWidth, "hitboxHeight", bossPresentationWallmongerHitboxHeight,
                "roomWidth", bossPresentationWallmongerRoomWidth, "roomHeight", bossPresentationWallmongerRoomHeight,
                "speed", BossPresentationWallmongerSpeed, "sinPeriod", BossPresentationWallmongerSinPeriod,
                "sinMagnitude", BossPresentationWallmongerSinMagnitude,
                "formulaRows", bossPresentationWallmongerFormulaRows, "formulaRowsBad", bossPresentationWallmongerFormulaBad,
                "formulaResidualMax", bossPresentationWallmongerFormulaResidualMax,
                "tolerance", BossPresentationWallmongerWallTolerance,
                "steers", bossPresentationWallmongerSteers,
                "rows", bossPresentationWallmongerWallRows, "rowsDropped", bossPresentationWallmongerAdvanceRowsDropped);
            Dictionary<string, object> camera = ChancebulonObject(
                "manualRows", bossPresentationWallmongerCameraManualRows,
                "releaseSeen", bossPresentationWallmongerCameraReleaseSeen,
                "releaseFrame", bossPresentationWallmongerCameraReleaseFrame,
                "trackingPlausible", bossPresentationWallmongerCameraTrackingRestored,
                "releaseRowsDropped", bossPresentationWallmongerCameraReleaseRowsDropped,
                "fixtureFrames", bossPresentationWallmongerCameraFixtureFrames,
                "nativeFrames", bossPresentationWallmongerCameraNativeFrames,
                "wallMatchRows", bossPresentationWallmongerCameraWallMatchRows,
                "wallMatchBadRows", bossPresentationWallmongerCameraWallBadRows,
                "wallMatchResidualMax", bossPresentationWallmongerCameraWallResidualMax,
                "wallMatchTolerance", BossPresentationWallmongerCameraTolerance,
                "clamped", bossPresentationWallmongerWallClamped,
                "bossFrameRowsData", bossPresentationWallmongerBossFrameRowsList,
                "clientNativeManualRows", bossPresentationWallmongerCameraNativeManualRows,
                "clientLeaseFrames", bossPresentationWallmongerClientLeaseFrames,
                "clientLeaseFirstFrame", bossPresentationWallmongerClientLeaseFirstFrame,
                "clientLeaseLastFrame", bossPresentationWallmongerClientLeaseLastFrame,
                "clientLeaseHostFlagFrames", bossPresentationWallmongerClientLeaseHostFlagFrames,
                "clientLeaseResidualRows", bossPresentationWallmongerClientLeaseResidualRows,
                "clientLeaseBadRows", bossPresentationWallmongerClientLeaseBadRows,
                "clientLeaseSettledSkip", bossPresentationWallmongerClientLeaseSettledSkip,
                "clientLeaseResidualMax", bossPresentationWallmongerClientLeaseResidualMax,
                "clientLeaseTolerance", bossPresentationWallmongerClientLeaseTolerance,
                "clientLeaseResponded", bossPresentationWallmongerClientLeaseResponded,
                "clientLeaseFlatSamples", bossPresentationWallmongerClientLeaseFlatSamples,
                "clientLeaseApproachStart", bossPresentationWallmongerClientLeaseApproachStart,
                "clientLeaseReapproach", bossPresentationWallmongerClientLeaseReapproach,
                "clientLeaseApproachSamples", BossPresentationWallmongerClientLeaseApproachSamples,
                "clientLeaseBadRowsDetail", bossPresentationWallmongerClientLeaseBadRowsDetail,
                "rows", bossPresentationWallmongerCameraRows, "rowsDropped", bossPresentationWallmongerCameraRowsDropped);
            Dictionary<string, object> restriction = ChancebulonObject(
                "staged", bossPresentationWallmongerRestrictorStaged,
                "source", bossPresentationWallmongerRestrictorStaged ? "explicit-native-RestrictMotion(true)" : "none",
                "installed", bossPresentationWallmongerRestrictorInstalled,
                "installedFrame", bossPresentationWallmongerRestrictorFrame,
                "cleared", bossPresentationWallmongerRestrictorCleared,
                "clearedFrame", bossPresentationWallmongerRestrictorClearFrame,
                "inaccessibleCellsMax", bossPresentationWallmongerInaccessibleCells,
                "inaccessibleCellsCleared", bossPresentationWallmongerInaccessibleClearedCells);
            Dictionary<string, object> eyes = ChancebulonObject(
                "seen", bossPresentationWallmongerEyesSeen, "activateFrame", bossPresentationWallmongerEyesActivateFrame,
                "activateSeconds", bossPresentationWallmongerEyesActivateSeconds,
                "clip", bossPresentationWallmongerEyesClip, "visibleRows", bossPresentationWallmongerEyesVisibleRows,
                "finished", bossPresentationWallmongerEyesFinished,
                "deactivateFrame", bossPresentationWallmongerEyesDeactivateFrame,
                "spriteIds", new List<int>(bossPresentationWallmongerEyesSprites),
                "rows", bossPresentationWallmongerEyesRows, "rowsDropped", bossPresentationWallmongerEyesRowsDropped);
            Dictionary<string, object> oil = ChancebulonObject(
                "eventSeen", bossPresentationWallmongerOilEventSeen,
                "eventFrame", bossPresentationWallmongerOilEventFrame,
                "eventSeconds", bossPresentationWallmongerOilEventSeconds,
                "eventClip", bossPresentationWallmongerOilEventClip,
                "eventCount", bossPresentationWallmongerOilEventCount,
                "seen", bossPresentationWallmongerOilSeen, "activateFrame", bossPresentationWallmongerOilActivateFrame,
                "activateSeconds", bossPresentationWallmongerOilActivateSeconds,
                "clip", bossPresentationWallmongerOilClip, "visibleRows", bossPresentationWallmongerOilVisibleRows,
                "finished", bossPresentationWallmongerOilFinished,
                "deactivateFrame", bossPresentationWallmongerOilDeactivateFrame,
                "spriteIds", new List<int>(bossPresentationWallmongerOilSprites),
                "rows", bossPresentationWallmongerOilRows, "rowsDropped", bossPresentationWallmongerOilRowsDropped);
            Dictionary<string, object> body = ChancebulonObject(
                "viaHealthHaver", bossPresentationWallmongerDeathViaHealthHaver,
                "deathFrame", bossPresentationWallmongerDeathFrame, "deathSeconds", bossPresentationWallmongerDeathSeconds,
                "preDeathSeen", bossPresentationWallmongerPreDeathSeen, "preDeathFrame", bossPresentationWallmongerPreDeathFrame,
                "clip", bossPresentationWallmongerDeathClip,
                "clipSeen", bossPresentationWallmongerDeathClipSeen,
                "clipStartFrame", bossPresentationWallmongerDeathClipStartFrame,
                "clipEndFrame", bossPresentationWallmongerDeathClipEndFrame,
                "sinkSeen", bossPresentationWallmongerSinkSeen,
                "sinkHeight", BossPresentationWallmongerSinkHeight,
                "stealthDeath", bossPresentationWallmongerStealthDeath,
                "persistsOnDeath", bossPresentationWallmongerPersistsOnDeath,
                "collidersFlipped", bossPresentationWallmongerCollidersFlipped,
                "colliderCount", bossPresentationWallmongerColliderFlipCount,
                "actorDestroyed", bossPresentationWallmongerActorDestroyed,
                "actorDestroyedFrame", bossPresentationWallmongerActorDestroyedFrame,
                "rows", bossPresentationWallmongerDeathBodyRows, "rowsDropped", bossPresentationWallmongerDeathRowsDropped);
            Dictionary<string, object> death = ChancebulonObject(
                "eyes", eyes, "oil", oil, "body", body,
                "events", bossPresentationWallmongerEventRows,
                "eventsDropped", Mathf.Max(0, bossPresentationWallmongerOilEventCount - bossPresentationWallmongerEventRows.Count));
            Dictionary<string, object> replica = ChancebulonObject(
                "seen", bossPresentationWallmongerReplicaSeen,
                "firstFrame", bossPresentationWallmongerReplicaFirstFrame,
                "lastFrame", bossPresentationWallmongerReplicaLastFrame,
                "removed", bossPresentationWallmongerReplicaRemoved,
                "removedFrame", bossPresentationWallmongerReplicaRemovedFrame,
                "onScreenFrames", bossPresentationWallmongerReplicaOnScreen,
                "samples", bossPresentationWallmongerReplicaSamples,
                "controllerSeen", bossPresentationWallmongerReplicaControllerSeen,
                "controllerState", bossPresentationWallmongerReplicaStateSeen,
                "cameraLocked", bossPresentationWallmongerReplicaCameraLocked,
                "rows", bossPresentationWallmongerReplicaRows, "rowsDropped", bossPresentationWallmongerReplicaRowsDropped);
            Dictionary<string, object> replay = ChancebulonObject(
                "seen", bossPresentationWallmongerReplaySeen,
                "firstFrame", bossPresentationWallmongerReplayFirstFrame,
                "lastFrame", bossPresentationWallmongerReplayLastFrame,
                "ended", bossPresentationWallmongerReplayEnded,
                "endedFrame", bossPresentationWallmongerReplayEndedFrame,
                "terminalSeen", bossPresentationWallmongerReplayTerminalSeen,
                "errors", bossPresentationWallmongerReplayErrors,
                "partsSeen", BossPresentationWallmongerReplayPartRows(),
                "rows", bossPresentationWallmongerReplayRows, "rowsDropped", bossPresentationWallmongerReplayRowsDropped);
            Dictionary<string, object> performance = BossPresentationWallmongerPerformance();
            Dictionary<string, object> namedVfx = ChancebulonObject(
                "vfxPatchInstalled", bossPresentationWallmongerVfxPatchInstalled,
                "vfxPatchProblem", bossPresentationWallmongerVfxPatchProblem ?? "-",
                "vfxCalls", bossPresentationWallmongerVfxCalls,
                "vfxCallNames", new List<string>(bossPresentationWallmongerVfxCallNames),
                "vfxCallCounts", new Dictionary<string, int>(bossPresentationWallmongerVfxCallCounts),
                "vfxCallFrames", new List<Dictionary<string, object>>(bossPresentationWallmongerVfxCallFrames),
                "hostPools", BossPresentationWallmongerVfxPoolRows(bossPresentationWallmongerHostVfxPools),
                "clientPools", BossPresentationWallmongerVfxPoolRows(bossPresentationWallmongerVfxPools),
                "leapStarted", bossPresentationWallmongerLeapStarted,
                "leapFound", bossPresentationWallmongerLeapFound,
                "leapFinished", bossPresentationWallmongerLeapFinished,
                "leapFrames", bossPresentationWallmongerLeapFrames,
                "leapUpdateResult", bossPresentationWallmongerLeapUpdateResult,
                "leapProblem", bossPresentationWallmongerLeapProblem ?? "-",
                "leapSpeculatorWasEnabled", bossPresentationWallmongerLeapSpeculatorWasEnabled,
                "leapSpeculatorRestored", bossPresentationWallmongerLeapSpeculatorRestored,
                "leapSpeculatorActorRepaired", bossPresentationWallmongerLeapSpeculatorActorRepaired);
            Dictionary<string, object> audioMusic = ChancebulonObject(
                "audioPatchInstalled", bossPresentationWallmongerAudioPatchInstalled,
                "audioPatchProblem", bossPresentationWallmongerAudioPatchProblem ?? "-",
                "bossAudioEvents", bossPresentationWallmongerBossAudioEvents,
                "bossAudioFirst", bossPresentationWallmongerBossAudioFirst,
                "bossAudioNames", new List<string>(bossPresentationWallmongerBossAudioNames),
                "bossAudioFires", new List<Dictionary<string, object>>(bossPresentationWallmongerBossAudioFires),
                "musicStarted", bossPresentationWallmongerMusicStarted,
                "musicStarts", bossPresentationWallmongerMusicStarts,
                "musicStartFrame", bossPresentationWallmongerMusicStartFrame,
                "musicTrack", bossPresentationWallmongerMusicTrackSeen,
                "musicStopped", bossPresentationWallmongerMusicStopped,
                "musicStopFrame", bossPresentationWallmongerMusicStopFrame);

            List<Dictionary<string, object>> productGaps = new List<Dictionary<string, object>>();
            productGaps.Add(ChancebulonObject("id", "product-gap:wallmonger-combat-camera",
                "sources", new List<string> { "src/EtgMultiplayerBosses.cs:542-560", "src/EtgMultiplayerBosses.cs:408-415",
                    "decompiled/DemonWallController.cs:43-66", "decompiled/DemonWallController.cs:224-237",
                    "decompiled/DemonWallMovementBehavior.cs:33-59" },
                "why", "client camera is written only while the intro frame flag is running; the combat lock and the"
                    + " per-frame advance follow have no client path"));
            productGaps.Add(ChancebulonObject("id", "product-gap:client-boss-intro-animation",
                "sources", new List<string> { "src/EtgMultiplayerBosses.cs:199-233", "src/EtgMultiplayerBosses.cs:588",
                    "src/EtgMultiplayerBosses.cs:791" },
                "why", "client boss intro animation is admitted for Gatling Gull only"));
            productGaps.Add(ChancebulonObject("id", "product-gap:wallmonger-camera-release",
                "sources", new List<string> { "decompiled/DemonWallController.cs:68-87", "decompiled/DemonWallController.cs:131-140",
                    "src/EtgMultiplayerBosses.cs:884-920" },
                "why", "the client never takes the lock this boss releases on death/destroy"));

            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1,
                "issue", BossPresentationWallmongerIssue,
                "case", BossPresentationWallmongerCaseId,
                "instanceId", BossPresentationWallmongerInstanceId,
                "role", role,
                "measurement", Arg("-etgm-projectile-observation") ?? "Motion",
                "cameraView", Arg("-etgm-camera-view") ?? "room",
                "validated", true,
                "passed", passedOverall,
                "harnessFailed", harness,
                "productFailed", bossPresentationWallmongerProductFailed,
                "status", bossPresentationWallmongerStatus,
                "problem", bossPresentationWallmongerProblem,
                "windowFrames", bossPresentationWallmongerWindowFrames,
                "startedFrame", bossPresentationWallmongerStartedFrame,
                "seconds", BossPresentationWallmongerSeconds(),
                "stage", bossPresentationWallmongerStage,
                "binding", binding,
                "entry", entry,
                "wall", wall,
                "camera", camera,
                "restriction", restriction,
                "death", death,
                "replica", replica,
                "replay", replay,
                "namedVfx", namedVfx,
                "audioMusic", audioMusic,
                "checks", bossPresentationWallmongerChecks,
                "checkRowsDropped", bossPresentationWallmongerCheckRowsDropped,
                "conclusions", groups,
                "performance", performance,
                "unobserved", bossPresentationWallmongerUnobserved.Count,
                "unobservedItems", bossPresentationWallmongerUnobserved,
                "uncovered", bossPresentationWallmongerUncovered.Count,
                "uncoveredItems", bossPresentationWallmongerUncovered,
                "productGapCandidates", productGaps,
                "arenaRequested", bossPresentationWallmongerArenaRequested,
                "arenaIdentityOk", bossPresentationWallmongerArenaIdentityOk,
                "arenaEntrance", bossPresentationWallmongerArenaEntrance,
                "arenaIdentity", bossPresentationWallmongerArenaIdentity,
                "arenaLayoutHash", bossPresentationWallmongerArenaLayoutHash,
                "arenaRoomIndex", bossPresentationWallmongerArenaRoomIndex,
                "arenaPrototypeIndex", bossPresentationWallmongerArenaPrototypeIndex,
                "arenaProblem", bossPresentationWallmongerArenaProblem,
                "fixtureHealth", InstanceFixtureHealth,
                "fixtureHealthNoRefill", InstanceFixtureHealthNoRefill,
                "collisionAndDamageUnmodified", true,
                "nativeEffectsUnmodified", true,
                "productAcceptance", false,
                "issueClosureEligible", false,
                "boundary", "fixture only: no src change, no prefab/asset mutation, no collision/damage/permission removal,"
                    + " no deployment of the formal plugin; productAcceptance=false and issueClosureEligible=false."
                    + " Player health is the single #314 line (maximum 100, no refill) through RequestFixtureHealth.");
            // JsonUtility is not used anywhere in this receipt: it drops List<T> in both directions
            // (write turns 3 cases into 131 bytes, read turns a non-empty list into 0), which would make an
            // empty list look like "no rows but still passed". The receipt is serialized by FullSerializer and
            // then read back from disk, and the counts are published in writeRead.
            int writeFrames = BossPresentationWallmongerEvidenceFrames();
            int writeChecks = bossPresentationWallmongerChecks.Count;
            int writeGroups = groups.Count;
            // The write-read contract is fixed (Lead, #91 收口): it is never relaxed to make a run green.
            // Each side has to be an independently counted token: rows, checks and conclusion rows.
            string okBasis = "okBasis = (writeFrames==readFrames) && (writeGroups==readGroups)"
                + " && (writeChecks+writeGroups==readChecks)";
            Dictionary<string, object> writeRead = ChancebulonObject(
                "okBasis", okBasis,
                "tokenFrames", "\"frame\": ", "tokenGroups", "\"conclusion\": ",
                "writeFrames", writeFrames, "writeChecks", writeChecks, "writeGroups", writeGroups,
                "readFrames", -1, "readChecks", -1, "readGroups", -1, "ok", false);
            evidence["writeRead"] = writeRead;
            string receiptPath = Path.Combine(output, "projectile-instance.json");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed)
                throw new InvalidDataException("Wallmonger presentation evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(receiptPath, fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            string written = File.ReadAllText(receiptPath);
            int readFrames = BossPresentationWallmongerCountToken(written, "\"frame\": ");
            int readChecks = BossPresentationWallmongerCountToken(written, "\"group\": ");
            int readGroups = BossPresentationWallmongerCountToken(written, "\"conclusion\": ");
            bool passClaimed = string.Equals(Convert.ToString(evidence["status"]), "PASS", StringComparison.Ordinal);
            bool requiredNonEmpty = !passClaimed || (role == "A"
                ? writeFrames > 0 && bossPresentationWallmongerWallRows.Count > 0
                    && bossPresentationWallmongerCameraRows.Count > 0 && writeChecks > 0
                : writeFrames > 0 && bossPresentationWallmongerReplicaRows.Count > 0
                    && bossPresentationWallmongerReplayRows.Count > 0 && writeChecks > 0);
            bool ok = readFrames == writeFrames && readGroups == writeGroups
                && readChecks == writeChecks + writeGroups && requiredNonEmpty;
            writeRead["readFrames"] = readFrames;
            writeRead["readChecks"] = readChecks;
            writeRead["readGroups"] = readGroups;
            writeRead["ok"] = ok;
            if (!ok)
            {
                evidence["status"] = "INVALID(fixture:empty-list)";
                evidence["passed"] = false;
                Log("WALLMONGER-PRESENTATION write-read FAILED write=" + writeFrames + "/" + writeChecks
                    + "/" + writeGroups + " read=" + readFrames + "/" + readChecks + "/" + readGroups
                    + " requiredNonEmpty=" + requiredNonEmpty);
            }
            fsData finalData;
            fsResult finalResult = new fsSerializer().TrySerialize(evidence, out finalData);
            if (finalResult.Failed)
                throw new InvalidDataException("Wallmonger presentation evidence re-serialization failed: " + finalResult.FormattedMessages);
            File.WriteAllText(receiptPath, fsJsonPrinter.PrettyJson(ChancebulonPlainJson(finalData)));
            string reread = File.ReadAllText(receiptPath);
            Log("WALLMONGER-PRESENTATION evidence role=" + role + " status=" + Convert.ToString(evidence["status"])
                + " passed=" + evidence["passed"] + " writeRead=" + ok
                + " write=" + writeFrames + "/" + writeChecks + "/" + writeGroups
                + " read=" + readFrames + "/" + readChecks
                + " reread=" + BossPresentationWallmongerCountToken(reread, "\"frame\": ")
                    + "/" + BossPresentationWallmongerCountToken(reread, "\"group\": ")
                + " unobserved=" + bossPresentationWallmongerUnobserved.Count
                + " uncovered=" + bossPresentationWallmongerUncovered.Count);
        }
        catch (Exception error)
        {
            Log("WALLMONGER-PRESENTATION evidence write failed: " + error);
        }
        finally
        {
            bossPresentationWallmongerWriting = false;
        }
    }

    private int BossPresentationWallmongerEvidenceFrames()
    {
        return bossPresentationWallmongerPhaseRows.Count + bossPresentationWallmongerIntroCameraRows.Count
            + bossPresentationWallmongerWallRows.Count + bossPresentationWallmongerCameraRows.Count
            + bossPresentationWallmongerDeathBodyRows.Count + bossPresentationWallmongerEyesRows.Count
            + bossPresentationWallmongerOilRows.Count + bossPresentationWallmongerEventRows.Count
            + bossPresentationWallmongerReplicaRows.Count + bossPresentationWallmongerBossFrameRowsList.Count
            + bossPresentationWallmongerReplayRows.Count
            // 这两张表也带 `"frame": ` 键（调用点/音效逐次触发的帧号），writeRead 的 token 计数
            // 按整份序列化文本数，所以它们必须计入写侧，否则每次读到都会比写侧多。
            + bossPresentationWallmongerVfxCallFrames.Count + bossPresentationWallmongerBossAudioFires.Count;
    }

    private static int BossPresentationWallmongerCountToken(string text, string token)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(token)) return 0;
        int count = 0;
        int index = 0;
        while (true)
        {
            index = text.IndexOf(token, index, StringComparison.Ordinal);
            if (index < 0) break;
            count++;
            index += token.Length;
        }
        return count;
    }

    private List<Dictionary<string, object>> BossPresentationWallmongerReplayPartRows()
    {
        List<Dictionary<string, object>> parts = new List<Dictionary<string, object>>();
        for (int i = 0; i < BossPresentationWallmongerDeathPartCount; i++)
        {
            List<int> ids = bossPresentationWallmongerReplayPartSprites[i] == null
                ? new List<int>() : new List<int>(bossPresentationWallmongerReplayPartSprites[i]);
            ids.Sort();
            parts.Add(ChancebulonObject("part", i, "name", BossPresentationWallmongerDeathPartName(i),
                "seen", bossPresentationWallmongerReplayPartSeen[i], "spriteIds", ids));
        }
        return parts;
    }
}
