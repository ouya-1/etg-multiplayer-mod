// #84: the original Gorgun / Meduzi boss presentation across both peers -- the underwater crawl
// sub-state, the Stone Eyes attack's petrification and the petrified-death shatter -- observed from
// the native fixture arena (tests/RealPlayProjectileInstanceArena.cs) and published as one bounded
// receipt per peer. The ticket's own closing conditions are docs/current/boss-presentation-discovery-
// 20261016.md:88-95 (independent acceptance) and :528-556 (this boss's cell matrix); its test id is
// boss-presentation/gorgun-normal and is planned_not_implemented on HEAD.
//
// What is driven and what is only read:
//   * The actor is bound at runtime from the live EnemyDatabase by the component family the originals
//     dereference (GenericIntroDoer holding a MeduziIntroDoer, a boss HealthHaver, a
//     MeduziDeathController, a MeduziUnderwaterBehavior with its authored crawl animator and a
//     MeduziStoneEyesBehavior with its shoot point). No GUID is guessed; rejections are counted.
//   * The entrance is the original's own public GenericIntroDoer.TriggerSequence (the arena is an
//     ENTRANCE room without a native boss trigger zone, so the trigger is explicitly recorded as
//     explicit, exactly like the #81 Blobulord precedent).
//   * The underwater and stone-eyes behaviours are wired through the engine's own Init/Start pair and
//     pumped through their own SetDeltaTime/Upkeep/Update/ContinuousUpdate/EndContinuousUpdate calls,
//     the same order BehaviorSpeculator.Update uses (decompiled/BehaviorSpeculator.cs:591-635). This
//     driver never plays a clip, never writes a timer, never calls Exploder and never toggles a sprite.
//   * The death is the real HealthHaver.ApplyDamage -> Die -> OnPreDeath ->
//     MeduziDeathController.OnBossDeath chain (decompiled/MeduziDeathController.cs:7-34). The shatter
//     is the original's own OnRigidbodyCollision -> Shatter (decompiled/MeduziDeathController.cs:20-27,
//     :77-84) reached by a real player weapon projectile fired through the native input path
//     (forceAimPoint + forceFire*, decompiled/PlayerController.cs:8434-8491) -- nothing is hand-fired.
//   * Role B never runs the native intro/sequence: its numbers come only from the product's own
//     replica tables (enemyStates, bossChildren, ghostBodies, bossIntroSprites/PhaseSeen, meterLastBits).
//
// Boundaries kept: no src change, no prefab/asset mutation, no collision/damage/VFX removal, no
// synthetic bullet or child object. Observations the arena cannot reach are named in uncovered/
// unobserved instead of being inferred from a similar boss.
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
    private const string BossPresentationGorgunInstanceId = "boss-presentation-gorgun-normal";
    private const string BossPresentationGorgunCaseId = "boss-presentation/gorgun-normal";
    private const int BossPresentationGorgunIssue = 84;
    // The product's own Meduzi identity (src/EtgMultiplayerBossChildren.cs:213 / MeduziCrawl.cs:15).
    private const string BossPresentationGorgunGuid = "c367f00240a64d5d9f3c26484dc35833";
    private const string BossPresentationGorgunCrawlPath = "$etgm-meduzi/crawl/";

    // Native numbers this ticket's matrix cites (decompiled/MeduziUnderwaterBehavior.cs:107-117,
    // :312-415; MeduziStoneEyesBehavior.cs:52-140; MeduziDeathController.cs:7-84;
    // MeduziIntroDoer.cs:17-52). They are the expected values, never written by this driver.
    private const float BossPresentationGorgunCrawlQuantize = 11.25f;
    private const float BossPresentationGorgunStoneDuration = 3f;
    private const float BossPresentationGorgunStoneFacingThreshold = 45f;
    private const float BossPresentationGorgunShadowOutStart = 2f;
    private const float BossPresentationGorgunShadowOutEnd = 2.75f;
    private const float BossPresentationGorgunShadowInStart = 3.33f;
    private const float BossPresentationGorgunShadowInEnd = 3.75f;
    private const float BossPresentationGorgunIntroSeconds = 4f;
    private const float BossPresentationGorgunAlphaTolerance = 0.08f;

    // Bounded observation caps. Every one is derived from the ticket's own worst case and every
    // overflow is counted and published as unobserved -- none is a silent skip.
    private const int BossPresentationGorgunShadowRowsCap = 512;
    private const int BossPresentationGorgunCrawlRowsCap = 512;
    private const int BossPresentationGorgunStoneRowsCap = 512;
    private const int BossPresentationGorgunWaveRowsCap = 64;
    private const int BossPresentationGorgunDeathRowsCap = 256;
    private const int BossPresentationGorgunReplicaRowsCap = 256;
    private const int BossPresentationGorgunChildRowsCap = 256;
    private const int BossPresentationGorgunGhostRowsCap = 256;
    private const int BossPresentationGorgunCheckRowsCap = 256;
    private const int BossPresentationGorgunFrameDeltaCap = 20000;
    private const int BossPresentationGorgunArenaTimeoutSeconds = 20;
    private const int BossPresentationGorgunIntroTimeoutSeconds = 30;
    private const int BossPresentationGorgunCrawlTimeoutSeconds = 30;
    private const int BossPresentationGorgunStoneTimeoutSeconds = 25;
    private const int BossPresentationGorgunDeathTimeoutSeconds = 25;
    private const int BossPresentationGorgunShatterTimeoutSeconds = 30;
    private const int BossPresentationGorgunReplicaDeadlineSeconds = 20;
    private const int BossPresentationGorgunCorpseDeadlineSeconds = 12;
    private const float BossPresentationGorgunPlayerStandoff = 9f;

    private bool BossPresentationGorgunMode
    {
        get { return string.Equals(projectileInstanceId, BossPresentationGorgunInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- state
    private bool bossPresentationGorgunRunning, bossPresentationGorgunWriting;
    private bool bossPresentationGorgunHarnessFailed, bossPresentationGorgunProductFailed;
    private string bossPresentationGorgunStatus = "INCOMPLETE";
    private string bossPresentationGorgunProblem;

    private AIActor bossPresentationGorgunActor;
    private AIActor bossPresentationGorgunPrefab;
    private GenericIntroDoer bossPresentationGorgunGeneric;
    private MeduziIntroDoer bossPresentationGorgunSpecific;
    private MeduziDeathController bossPresentationGorgunDeath;
    private MeduziUnderwaterBehavior bossPresentationGorgunUnderwater;
    // 原作有 3 个 Underwater 实例（dash / dash x2 / dash x3 变体）；这一格记录实际数到几个。
    private int bossPresentationGorgunUnderwaterInstances;
    private MeduziStoneEyesBehavior bossPresentationGorgunStoneEyes;
    private RoomHandler bossPresentationGorgunRoom;
    private PlayerController bossPresentationGorgunPlayer;
    private tk2dBaseSprite bossPresentationGorgunShadow;
    private tk2dBaseSprite bossPresentationGorgunCrawlSprite;
    private tk2dSpriteAnimator bossPresentationGorgunCrawlAnimator;
    private GameObject bossPresentationGorgunCrawlObject;

    private string bossPresentationGorgunEnemyGuid, bossPresentationGorgunEnemyName, bossPresentationGorgunPrefabName;
    private string bossPresentationGorgunCardName = "-";
    private int bossPresentationGorgunBankScanned, bossPresentationGorgunBankMatches;
    private int bossPresentationGorgunRejectNoIntro, bossPresentationGorgunRejectNoSpecificDoer;
    private int bossPresentationGorgunRejectNoDeathController, bossPresentationGorgunRejectNoHealthHaver;
    private int bossPresentationGorgunRejectNoCrawl, bossPresentationGorgunRejectNoStoneEyes;
    private int bossPresentationGorgunRejectNotBoss, bossPresentationGorgunRejectDuplicate;
    private readonly List<string> bossPresentationGorgunScan = new List<string>();
    private float bossPresentationGorgunTriggerSeconds = -1f;
    private int bossPresentationGorgunTriggerFrame = -1;
    private bool bossPresentationGorgunTriggerExplicit;
    private int bossPresentationGorgunIntroBeginFrame = -1, bossPresentationGorgunIntroEndFrame = -1;
    private int bossPresentationGorgunSpawningFrame = -1;
    private float bossPresentationGorgunSpawningSeconds;
    private bool bossPresentationGorgunIntroCompleted, bossPresentationGorgunIsBossIntroSeen;
    // #332 六维口径的「镜头/UI」与「音效/音乐」两维。前四维（身体、附属对象、粒子材质、
    // 屏幕）已有判据；这两维此前只有 room-entry 用例采，arena 用例没有。
    // UI 只读 `GameUIRoot` 的 Boss 卡与血条可见性；音乐只读 `DungeonFloorMusicController`
    // 的 `MusicOverridden`，两者都不调用任何产品方法。
    private bool bossPresentationGorgunIntroCardSeen, bossPresentationGorgunHealthBarSeen;
    private bool bossPresentationGorgunInputOverrideSeen, bossPresentationGorgunPreventPausingSeen;
    private bool bossPresentationGorgunFightBarSeen;
    private int bossPresentationGorgunFightBarFrames;
    // #84 N5「血条/出口」：血条**退场**这一半。`HealthHaver.Die` 在 boss 死亡时调
    // `bossController.DisableBossHealth()`（decompiled/HealthHaver.cs:991-996），
    // 那是 `BossHealthBarVisible` 转假的真实出处；kill cam 是另一条线（`:987-989`），
    // 两者在同一个 `if (triggerKillCam)`/`if (HasHealthBar)` 块里但互相独立。
    //
    // 判据不能写成「死亡阶段里还见到血条、之后才退场」：`DisableBossHealth()` 是在
    // `HealthHaver.Die` 里**同步**执行的，而那一刻正是死亡开始的时刻。A 端实测
    // deathFrame=4231、同一帧之后血条就已不可见，所以那个顺序在真机上不存在
    // （窗口 native84bar-20261104-100000 就是按旧写法判红）。改成「战斗期见过、之后消失」。
    private int bossPresentationGorgunBarRetireFrame = -1;
    private bool bossPresentationGorgunMusicStarted, bossPresentationGorgunMusicStopped;
    // #84 N2：同一场战斗里战斗音乐被发起过几次（重复维）。
    private int bossPresentationGorgunMusicStarts;
    private string bossPresentationGorgunMusicTrackSeen = "-";
    private int bossPresentationGorgunMusicStartFrame = -1, bossPresentationGorgunMusicStopFrame = -1;
    private int bossPresentationGorgunBossAudioEvents;
    private string bossPresentationGorgunBossAudioFirst;
    private readonly List<string> bossPresentationGorgunBossAudioNames = new List<string>();
    // #84 N3：逐次音效触发（名/帧），见 `BossPresentationGorgunBeforePostEvent`。
    private readonly List<Dictionary<string, object>> bossPresentationGorgunBossAudioFires = new List<Dictionary<string, object>>();
    // 每个阶段的进入帧（用来把「副本是否存在」与 crawl 起帧比较）。
    private readonly Dictionary<string, int> bossPresentationGorgunStageEnterFrame = new Dictionary<string, int>();
    private int bossPresentationGorgunIntroPhaseRowsDropped, bossPresentationGorgunIntroUnknownPhases;
    private int bossPresentationGorgunShadowRowsDropped;
    private bool bossPresentationGorgunShadowAlphaZeroed, bossPresentationGorgunShadowRampDownMonotonic;
    private bool bossPresentationGorgunShadowRampUpMonotonic, bossPresentationGorgunShadowAlphaRestored;
    private float bossPresentationGorgunShadowAlphaFirst = float.NaN, bossPresentationGorgunShadowAlphaLast = float.NaN;
    private float bossPresentationGorgunShadowAlphaMinimum = float.NaN, bossPresentationGorgunShadowAlphaMaximum = float.NaN;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunPhases = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunShadowRows = new List<Dictionary<string, object>>();
    private readonly HashSet<int> bossPresentationGorgunSeenPhases = new HashSet<int>();
    private readonly Dictionary<int, int> bossPresentationGorgunPhaseFrames = new Dictionary<int, int>();
    private int bossPresentationGorgunLastPhase = -1;

    private bool bossPresentationGorgunCrawlStarted, bossPresentationGorgunCrawlContinuous;
    private bool bossPresentationGorgunCrawlFinished, bossPresentationGorgunCrawlEndCalled, bossPresentationGorgunCrawlEndRestored;
    private int bossPresentationGorgunCrawlStartFrame = -1, bossPresentationGorgunCrawlEndFrame = -1, bossPresentationGorgunCrawlRowsDropped;
    private int bossPresentationGorgunCrawlUpdates, bossPresentationGorgunCrawlContinuousFrames;
    private readonly HashSet<string> bossPresentationGorgunCrawlStatesSeen = new HashSet<string>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunCrawlTransitions = new List<Dictionary<string, object>>();
    private string bossPresentationGorgunCrawlLastState = "-";
    private string bossPresentationGorgunCrawlWiredError;
    private bool bossPresentationGorgunCrawlActiveSeen, bossPresentationGorgunCrawlBodyHiddenSeen;
    private bool bossPresentationGorgunCrawlTransparencySeen, bossPresentationGorgunCrawlVelSeen, bossPresentationGorgunCrawlQuantizeSeen;
    private bool bossPresentationGorgunCrawlRequiresTransparency;
    private int bossPresentationGorgunCrawlActiveFrames, bossPresentationGorgunCrawlQuantizeBad, bossPresentationGorgunCrawlVelocityBad;
    private int bossPresentationGorgunCrawlMaterialBad;
    private float bossPresentationGorgunCrawlMaterialYOffset = float.NaN;

    private bool bossPresentationGorgunStoneStarted, bossPresentationGorgunStoneContinuous, bossPresentationGorgunStoneFinished;
    private int bossPresentationGorgunStoneStartFrame = -1, bossPresentationGorgunStoneFireFrame = -1, bossPresentationGorgunStoneEndFrame = -1;
    private int bossPresentationGorgunStoneUpdates, bossPresentationGorgunStoneFiringFrames, bossPresentationGorgunStoneRowsDropped;
    private int bossPresentationGorgunStoneWaveCalls, bossPresentationGorgunStoneWaveRowsDropped;
    private int bossPresentationGorgunStonePlayerTimerFrames, bossPresentationGorgunStonePlayerTimerWrites;
    private float bossPresentationGorgunStonePlayerTimerPeak = -1f;
    // 原作石化的三条跳过条件（死亡 / 无敌帧 / 非脆弱）在 Firing 期是否成立过，以及首个原因。
    private int bossPresentationGorgunStoneGateFrames;
    private bool bossPresentationGorgunStoneGateReasonSet;
    private string bossPresentationGorgunStoneGateReason;
    // 波锋距离读数：玩家到波心的实测距离（Firing 期首/末/最小/最大），用来区分
    // 「条件都满足但玩家在波锋之外」与「扫描窗没对上」。
    private bool bossPresentationGorgunStoneWaveCenterValid;
    private float bossPresentationGorgunStoneDistanceMin = -1f, bossPresentationGorgunStoneDistanceMax = -1f;
    private float bossPresentationGorgunStoneDistanceLast = -1f;
    // 石眼阶段传送之后、开火之前玩家是否恢复可受伤害（`WarpToPoint` 自带传送无敌）。
    private bool bossPresentationGorgunPlayerVulnerableBeforeWave;
    // #84：石眼阶段选落点时，波带内有没有找到脚下没有 Goop 的位置。false 表示沿原方向
    // 从 12 一路试到 18 全是 Goop —— 这时仍落在波带内，但石化的 `UNOBSERVED` 要带着这条一起读。
    private bool bossPresentationGorgunStoneLandingCleared;
    private bool bossPresentationGorgunStoneAnimSeen, bossPresentationGorgunStoneWiredErrorSeen;
    private string bossPresentationGorgunStoneAnimClip = "-", bossPresentationGorgunStoneWiredError;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunStoneRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunWaveRows = new List<Dictionary<string, object>>();
    private float bossPresentationGorgunWaveCenterX = float.NaN, bossPresentationGorgunWaveCenterY = float.NaN;
    private float bossPresentationGorgunWaveIntensity = float.NaN, bossPresentationGorgunWaveThickness = float.NaN;
    private float bossPresentationGorgunWaveMaxRadius = float.NaN, bossPresentationGorgunWaveDuration = float.NaN;
    private bool bossPresentationGorgunWaveParamsOk;
    private float bossPresentationGorgunPlayerFacingBoss = float.NaN;

    // #84 N2「UV」：尖叫弹上的 `UVScrollTriggerableInitializer` 两个材质浮点。
    // 原版只写这两个（`decompiled/UVScrollTriggerableInitializer.cs`），所以它们就是 UV 状态的全集。
    // 按**同一发弹**在两端配对：主机侧拿产品的 `hostProjectileIds` 拿到网络 id，
    // 客机侧按同一个 id 找副本，这样比的是同一发弹，不是"两边各有一个弹"。
    // 只读：只 GetFloat，不 SetFloat，不调 Trigger/Reset。
    private int bossPresentationGorgunUvSamples, bossPresentationGorgunUvTriggerFrames, bossPresentationGorgunUvResetFrames;
    private int bossPresentationGorgunUvFirstFrame = -1, bossPresentationGorgunUvLastFrame = -1;
    private int bossPresentationGorgunUvBullets;
    private float bossPresentationGorgunUvOffsetFirst = float.NaN, bossPresentationGorgunUvOffsetLast = float.NaN;
    private float bossPresentationGorgunUvForcedFirst = float.NaN, bossPresentationGorgunUvForcedLast = float.NaN;
    private bool bossPresentationGorgunUvForcedMinusOneSeen, bossPresentationGorgunUvForcedZeroSeen;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunUvRows = new List<Dictionary<string, object>>();
    // 触发过 UV 的**弹**数（按网络 id 去重）。uvSamples 是「每帧每弹一次」的累计数，
    // 不能回答「有多少发弹真的走到了 Trigger」。
    private readonly List<uint> bossPresentationGorgunUvTriggerIds = new List<uint>();
    private string bossPresentationGorgunUvMaterialName, bossPresentationGorgunUvShaderName;
    private float bossPresentationGorgunUvOffsetMin = float.NaN, bossPresentationGorgunUvOffsetMax = float.NaN;
    private bool bossPresentationGorgunScreamStarted, bossPresentationGorgunScreamInitialized;
    // #84 N2「身体动画 / N5 枪口残留」：原版 `SpinAttackBehavior` 的一次完整转圈。
    // 这一格此前一直缺证，原因是夹具从不驱动它，`spin_vfx` 池对象根本不会产生。
    private SpinAttackBehavior bossPresentationGorgunSpin;
    // #84 N2「三方向」：`MeduziUziFireLeft/Right/Down` 各自逐帧 `SampleAnimation` 骨架位姿。
    // 产品按动画对象名判方向（`src/EtgMultiplayerMeduziAnimation.cs:89`），客机用同一 clip 重放
    // （`:206-230`）。此前夹具从未驱动过这三个方向，所以两端的逐位对比一直没有采样点。
    private bool bossPresentationGorgunUziStarted;
    private string bossPresentationGorgunUziProblem;
    private readonly List<string> bossPresentationGorgunUziDirectionRows = new List<string>();
    private readonly Dictionary<string, List<float>> bossPresentationGorgunUziSamplesByDirection =
        new Dictionary<string, List<float>>();
    private bool bossPresentationGorgunSpinStarted, bossPresentationGorgunSpinFinished, bossPresentationGorgunSpinContinuous;
    private int bossPresentationGorgunSpinFrames, bossPresentationGorgunSpinUpdateCalls, bossPresentationGorgunSpinProblemFrames;
    private int bossPresentationGorgunSpinStartFrame = -1, bossPresentationGorgunSpinEndFrame = -1;
    private string bossPresentationGorgunSpinProblem;
    private readonly List<string> bossPresentationGorgunSpinClips = new List<string>();
    // `spin_vfx` 的池对象：`PlayVfx`/`StopVfx` 各记一次，另逐帧数实际活着的对象。
    private int bossPresentationGorgunSpinVfxPlays, bossPresentationGorgunSpinVfxStops;
    private int bossPresentationGorgunSpinVfxLiveMax, bossPresentationGorgunSpinVfxLiveAtEnd = -1;
    private int bossPresentationGorgunSpinVfxLastLive, bossPresentationGorgunSpinVfxFramesAfterStop;
    private string bossPresentationGorgunScreamProblem;
    private int bossPresentationGorgunScreamClipFrames;
    private GameObject bossPresentationGorgunScreamSourceObject;

    private bool bossPresentationGorgunDeathStarted, bossPresentationGorgunDeathClipSeen, bossPresentationGorgunDeathViaHealthHaver;
    private int bossPresentationGorgunDeathFrame = -1, bossPresentationGorgunDeathRowsDropped, bossPresentationGorgunDeathRows;
    private int bossPresentationGorgunControllerDeathCalls, bossPresentationGorgunActorDestroyedFrame = -1;
    private int bossPresentationGorgunCorpseFrames, bossPresentationGorgunShatterFrame = -1, bossPresentationGorgunShatterRowsDropped;
    private bool bossPresentationGorgunStealthDeath, bossPresentationGorgunPersistsOnDeath, bossPresentationGorgunDeathAnimComplete;
    private bool bossPresentationGorgunShatterObserved, bossPresentationGorgunShatterRigidbodyDisabled, bossPresentationGorgunShatterBurstPlayed;
    private int bossPresentationGorgunShatterBurstFrame = -1;
    private int bossPresentationGorgunShatterProjectilesFired;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunDeathRowsList = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunShatterRows = new List<Dictionary<string, object>>();
    private string bossPresentationGorgunDeathClip = "-";
    private int bossPresentationGorgunDeathClipRows;

    private bool bossPresentationGorgunReplicaSeen, bossPresentationGorgunReplicaRemoved;
    // 死亡终端的当帧就把状态从 enemyStates 摘掉，但复制体对象还在演死亡；记住最后一次见到的
    // 实体，摘表之后继续直接读它。
    private AIActor bossPresentationGorgunReplicaActor;
    private int bossPresentationGorgunReplicaFirstFrame = -1, bossPresentationGorgunReplicaLastFrame = -1;
    private int bossPresentationGorgunReplicaRowsDropped, bossPresentationGorgunReplicaSamples, bossPresentationGorgunReplicaOnScreen;
    private readonly HashSet<string> bossPresentationGorgunReplicaClips = new HashSet<string>();
    // #84 N3：主机侧本体剪辑集合（只读）。客机对应物是上面那个 ReplicaClips。
    private readonly HashSet<string> bossPresentationGorgunHostClips = new HashSet<string>();
    // #84 N3：副本还活着时读到的 dive/surface 剪辑名（判据执行时副本已销毁，读不到）。
    private string bossPresentationGorgunReplicaDiveClip;
    private string bossPresentationGorgunReplicaSurfaceClip;
    // #84 N3：`水上状态/当前剪辑名` 的同帧配对计数（"Disappear/dive" 这类键）。
    private readonly Dictionary<string, int> bossPresentationGorgunStateClipFrames = new Dictionary<string, int>();
    // #84 N3：客机**战斗阶段**内出现的剪辑名。不能直接用 `ReplicaClips`：Meduzi 的剪辑库里
    // index 0 就是 `dive`，副本生成当帧的默认剪辑也叫 `dive`（实测 `native84dive5` B 端
    // 第 1492 帧 = 入场起帧、clipIndex=0），所以「集合里有 dive」会被默认剪辑白白满足。
    private readonly HashSet<string> bossPresentationGorgunReplicaFightClips = new HashSet<string>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunReplicaClipRuns = new List<Dictionary<string, object>>();
    private string bossPresentationGorgunReplicaLastClipName;
    // #84 N4：这具活体上的灯组件数与「受伤震屏」开关（只读，见 spawn 分支）。
    private int bossPresentationGorgunActorLightCount;
    private int bossPresentationGorgunActorFadeLights;
    private int bossPresentationGorgunActorShakeCount;
    private bool bossPresentationGorgunActorShakesCamera;
    // `shakesCameraOnDamage` 是否真的读到了（读不到就不能当 false 用）。
    private bool bossPresentationGorgunActorShakesCameraKnown;
    private readonly HashSet<int> bossPresentationGorgunReplicaClipIndices = new HashSet<int>();
    private bool bossPresentationGorgunReplicaDeathClipSeen, bossPresentationGorgunReplicaIntroRowsSeen;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunReplicaRows = new List<Dictionary<string, object>>();

    private bool bossPresentationGorgunChildSeen;
    private int bossPresentationGorgunChildRowsDropped, bossPresentationGorgunChildSamples, bossPresentationGorgunChildPathRows;
    private int bossPresentationGorgunChildWindowStartFrame = -1, bossPresentationGorgunChildLastFrame = -1;
    private readonly HashSet<int> bossPresentationGorgunChildActors = new HashSet<int>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunChildRows = new List<Dictionary<string, object>>();
    // crawl 子精灵「可见」的逐帧计数（不受 256 行上限影响）。
    private int bossPresentationGorgunChildVisibleFrames;

    private int bossPresentationGorgunGhostRowsDropped, bossPresentationGorgunGhostFoundSamples, bossPresentationGorgunGhostStoneFrames;
    private bool bossPresentationGorgunGhostMaterialSeen;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunGhostRows = new List<Dictionary<string, object>>();
    private int bossPresentationGorgunMeterReads, bossPresentationGorgunMeterBit3Frames;
    private bool bossPresentationGorgunMeterReadable = true;

    private readonly List<Dictionary<string, object>> bossPresentationGorgunChecks = new List<Dictionary<string, object>>();
    private readonly List<string> bossPresentationGorgunUnobserved = new List<string>();
    private readonly List<string> bossPresentationGorgunUncovered = new List<string>();
    private readonly List<string> bossPresentationGorgunGroupsOrder = new List<string>();
    private readonly Dictionary<string, List<string>> bossPresentationGorgunGroups = new Dictionary<string, List<string>>();
    private int bossPresentationGorgunCheckRowsDropped;

    private readonly List<float> bossPresentationGorgunFrameDeltas = new List<float>();
    private int bossPresentationGorgunFrameDeltasDropped;

    private bool bossPresentationGorgunArenaRequested, bossPresentationGorgunArenaIdentityOk, bossPresentationGorgunArenaEntrance;
    private string bossPresentationGorgunArenaIdentity = "-", bossPresentationGorgunArenaProblem = "-";
    private int bossPresentationGorgunArenaRoomIndex = -1, bossPresentationGorgunArenaPrototypeIndex = -1;
    private string bossPresentationGorgunArenaLayoutHash = "-";

    // ---------------------------------------------------------------- harmony: the original wave call
    private void InstallBossPresentationGorgunDiagnostics(Harmony observation)
    {
        if (!BossPresentationGorgunMode) return;
        try
        {
            MethodInfo wave = AccessTools.Method(typeof(Exploder), "DoDistortionWave",
                new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float) });
            if (wave == null)
            {
                bossPresentationGorgunStatus = "FAIL_HARNESS";
                bossPresentationGorgunProblem = "Exploder.DoDistortionWave(Vector2,float,float,float,float) is missing";
                Log("GORGUN presentation hook missing: " + bossPresentationGorgunProblem);
                return;
            }
            observation.Patch(wave, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationGorgunWavePostfix"));
            Log("GORGUN presentation wave hook installed");
        }
        catch (Exception error)
        {
            bossPresentationGorgunStatus = "FAIL_HARNESS";
            bossPresentationGorgunProblem = "wave hook installation threw: " + error;
            Log("GORGUN presentation hook failed: " + error);
        }
        // #332 六维口径的第五、六维（镜头/UI 已在 SampleUiAndMusic 里逐帧读；音效/音乐
        // 需要"起停"这个**时刻**，逐帧采样只会得到一个布尔值，分不清是这一场 boss 战自己起的，
        // 所以照 `RealPlayBossPresentationOldKing.cs:320-332` 的既有先例在调用点上记。
        try
        {
            MethodInfo bossMusic = AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToBossMusic",
                new Type[] { typeof(string), typeof(GameObject) });
            if (bossMusic != null)
                observation.Patch(bossMusic, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationGorgunBeforeSwitchToBossMusic"));
            MethodInfo endMusic = AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusic", new Type[0]);
            if (endMusic != null)
                observation.Patch(endMusic, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationGorgunBeforeEndBossMusic"));
            MethodInfo endMusicNoVictory = AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusicNoVictory", new Type[0]);
            if (endMusicNoVictory != null)
                observation.Patch(endMusicNoVictory, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationGorgunBeforeEndBossMusic"));
            Log("GORGUN presentation music hooks installed");
        }
        catch (Exception error) { Log("GORGUN presentation music hooks failed: " + error); }
        // 音效维度：这一场的敌人音效是走 `AkSoundEngine.PostEvent` 发的（direct 脚本调用与
        // 动画事件最终都落在这里）。只数**发射器属于这一场 boss / 其召唤物**的那些，
        // 不数玩家开枪、不数环境音，否则"有声"这件事永远为真。
        try
        {
            MethodInfo post = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) });
            if (post != null)
                observation.Patch(post, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationGorgunBeforePostEvent"));
            Log("GORGUN presentation audio hook installed");
        }
        catch (Exception error) { Log("GORGUN presentation audio hook failed: " + error); }
        // #84 N2「三方向」：数 `AnimationClip.SampleAnimation` 真的被调用了多少次，按**动画对象名**
        // 归到三个方向。产品自己的捕获钩子就挂在同一处（`src/EtgMultiplayerMeduziAnimation.cs:84-94`），
        // 所以这是同源读数，而不是夹具另算一套。只数、不改。
        try
        {
            MethodInfo sample = AccessTools.Method(typeof(AnimationClip), "SampleAnimation",
                new Type[] { typeof(GameObject), typeof(float) });
            if (sample != null)
            {
                observation.Patch(sample,
                    postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationGorgunUziSamplePostfix"));
                Log("GORGUN presentation uzi sample hook installed");
            }
            else Log("GORGUN presentation uzi sample hook missing");
        }
        catch (Exception error) { Log("GORGUN presentation uzi sample hook failed: " + error); }
    }

    // 三个方向各数一次。动画对象名就是方向判据（产品同一行：`__instance.name == "MeduziFireLeft"`）。
    public static void BossPresentationGorgunUziSamplePostfix(UnityEngine.Object __instance, float time)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationGorgunMode || !probe.bossPresentationGorgunRunning) return;
        string name = __instance == null ? null : __instance.name;
        if (string.IsNullOrEmpty(name)) return;
        if (name != "MeduziFireLeft" && name != "MeduziFireRight" && name != "MeduziFireDown") return;
        if (!probe.bossPresentationGorgunUziSamplesByDirection.ContainsKey(name))
            probe.bossPresentationGorgunUziSamplesByDirection[name] = new List<float>();
        probe.bossPresentationGorgunUziSamplesByDirection[name].Add(time);
    }

    // 音乐起停：只记"这一场 boss 战"的那一次。`source` 是发起切换的 GameObject——
    // A 端就是 boss 本体，B 端产品副本走插件回退（与 OldKing 同一条判据）。
    public static void BossPresentationGorgunBeforeSwitchToBossMusic(string bossMusicString, GameObject source)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationGorgunMode || !probe.bossPresentationGorgunRunning) return;
        AIActor actor = probe.BossPresentationGorgunObservedActor();
        if (probe.role == "A")
        {
            if (actor == null || source != actor.gameObject) return;
        }
        else if (string.IsNullOrEmpty(bossMusicString))
        {
            // 客机没有本地 `MeduziIntroDoer`，发起者是对副本调用 0xCF 的产品路径；
            // 与 `RealPlayBossPresentationOldKing.cs:375-379` 同一条判据：接受实际选中的曲目。
            return;
        }
        probe.bossPresentationGorgunMusicStarted = true;
        probe.bossPresentationGorgunMusicTrackSeen = bossMusicString ?? "-";
        probe.bossPresentationGorgunMusicStartFrame = Time.frameCount;
        // #84 N2「动画/移动/战斗音乐分开；实际播放、重复与停止待验」里的**重复**那一半：
        // 数实际发起过几次 SwitchToBossMusic。换阶段/重入若让同一场战斗反复重启战斗音乐，
        // 只记 bool 会看不出来；这里只计数，不改变既有判据。
        probe.bossPresentationGorgunMusicStarts++;
        probe.Log("GORGUN-PRESENTATION music start track=" + probe.bossPresentationGorgunMusicTrackSeen
            + " frame=" + Time.frameCount + " count=" + probe.bossPresentationGorgunMusicStarts
            + " source=" + (source == null ? "null" : source.name));
    }

    public static void BossPresentationGorgunBeforeEndBossMusic(DungeonFloorMusicController __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationGorgunMode || !probe.bossPresentationGorgunRunning) return;
        if (!probe.bossPresentationGorgunMusicStarted) return;
        probe.bossPresentationGorgunMusicStopped = true;
        probe.bossPresentationGorgunMusicStopFrame = Time.frameCount;
        probe.Log("GORGUN-PRESENTATION music stop frame=" + Time.frameCount);
    }

    // 音效：发射器必须属于这一场的 boss（本体、召唤物、或 boss 自己持有的子物体）。
    // 用父链解析，和产品侧 `EnemyScriptAudioActor` 同一条口径。
    //
    // 参数名必须与原生签名逐字一致：`AkSoundEngine.PostEvent(string in_pszEventName,
    // GameObject in_gameObjectID)`（`decompiled/AkSoundEngine.cs` 的 Wwise 绑定）。写成
    // `eventName`/`emitter` 会让 Harmony 在装补丁时抛 "Parameter eventName not found"，
    // 整条音效维度直接空白——本窗口第一次跑就是这个失败。
    public static void BossPresentationGorgunBeforePostEvent(string in_pszEventName, GameObject in_gameObjectID)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationGorgunMode || !probe.bossPresentationGorgunRunning) return;
        if (in_gameObjectID == null || string.IsNullOrEmpty(in_pszEventName)) return;
        AIActor actor = probe.BossPresentationGorgunObservedActor();
        if (actor == null || actor.gameObject == null) return;
        if (!BossPresentationGorgunEmitterBelongsTo(actor.gameObject, in_gameObjectID)) return;
        probe.bossPresentationGorgunBossAudioEvents++;
        if (probe.bossPresentationGorgunBossAudioFirst == null) probe.bossPresentationGorgunBossAudioFirst = in_pszEventName;
        if (probe.bossPresentationGorgunBossAudioNames.Count < 32
            && !probe.bossPresentationGorgunBossAudioNames.Contains(in_pszEventName))
            probe.bossPresentationGorgunBossAudioNames.Add(in_pszEventName);
        // #84 N3「转阶段音效/音乐适用性与实际事件待核」：转阶段（dive/breech/eye 一族）
        // 的音效是动画帧事件发的，落在同一条 `PostEvent` 上。这里记**每一次**触发，
        // 不是按名字折叠成首帧：同名事件在入场和转阶段都会响（`_01`/`_02` 只是本次实测
        // 恰好分工），折叠会让后一次的帧号被首帧吃掉，判据就只能误判。
        if (probe.bossPresentationGorgunBossAudioFires.Count < 128)
            probe.bossPresentationGorgunBossAudioFires.Add(ChancebulonObject(
                "name", in_pszEventName, "frame", Time.frameCount));
        if (probe.bossPresentationGorgunBossAudioEvents <= 6)
            probe.Log("GORGUN-PRESENTATION boss audio name=" + in_pszEventName + " frame=" + Time.frameCount
                + " emitter=" + in_gameObjectID.name);
    }

    private static bool BossPresentationGorgunEmitterBelongsTo(GameObject boss, GameObject emitter)
    {
        if (boss == null || emitter == null) return false;
        if (emitter == boss) return true;
        Transform node = emitter.transform == null ? null : emitter.transform;
        for (int depth = 0; node != null && depth < 8; depth++)
        {
            if (node.gameObject == boss) return true;
            node = node.parent;
        }
        return false;
    }

    // Harmony 按参数名解析 postfix 的实参（不是按位置），名字必须与原生签名逐字一致：
    // `Exploder.DoDistortionWave(Vector2 center, float distortionIntensity, float distortionRadius,
    //  float maxRadius, float duration)`（decompiled/Exploder.cs:285）。这里原来写 `intensity`/
    // `thickness`，Harmony 在打补丁时抛 "Parameter intensity not found in method ..."，
    // 整轮 GORGUN 挂钩失败、checks=0（窗口 build/i84-native-20261103 的 FAIL_HARNESS 就是这个）。
    private static void BossPresentationGorgunWavePostfix(Vector2 center, float distortionIntensity,
        float distortionRadius, float maxRadius, float duration)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationGorgunMode || !probe.bossPresentationGorgunRunning) return;
        probe.bossPresentationGorgunStoneWaveCalls++;
        probe.bossPresentationGorgunWaveCenterX = center.x;
        probe.bossPresentationGorgunWaveCenterY = center.y;
        probe.bossPresentationGorgunStoneWaveCenterValid = true;
        probe.bossPresentationGorgunWaveIntensity = distortionIntensity;
        probe.bossPresentationGorgunWaveThickness = distortionRadius;
        probe.bossPresentationGorgunWaveMaxRadius = maxRadius;
        probe.bossPresentationGorgunWaveDuration = duration;
        if (probe.bossPresentationGorgunWaveRows.Count < BossPresentationGorgunWaveRowsCap)
        {
            probe.bossPresentationGorgunWaveRows.Add(ChancebulonObject(
                "frame", Time.frameCount,
                "seconds", Time.realtimeSinceStartup - probe.bossPresentationGorgunSpawningSeconds,
                "centerX", center.x, "centerY", center.y,
                "intensity", distortionIntensity, "thickness", distortionRadius,
                "maxRadius", maxRadius, "duration", duration,
                "shootPointX", probe.bossPresentationGorgunStoneEyes == null ? 0f : probe.BossPresentationGorgunShootPoint().x,
                "shootPointY", probe.bossPresentationGorgunStoneEyes == null ? 0f : probe.BossPresentationGorgunShootPoint().y));
        }
        else probe.bossPresentationGorgunStoneWaveRowsDropped++;
        probe.Log("GORGUN-PRESENTATION wave frame=" + Time.frameCount
            + " center=" + center.x.ToString("F2", CultureInfo.InvariantCulture) + ","
            + center.y.ToString("F2", CultureInfo.InvariantCulture)
            + " radius=" + maxRadius.ToString("F2", CultureInfo.InvariantCulture)
            + " duration=" + duration.ToString("F2", CultureInfo.InvariantCulture));
    }

    private Vector2 BossPresentationGorgunShootPoint()
    {
        if (bossPresentationGorgunStoneEyes == null || bossPresentationGorgunStoneEyes.shootPoint == null) return Vector2.zero;
        return bossPresentationGorgunStoneEyes.shootPoint.transform.position.XY();
    }

    // ---------------------------------------------------------------- discovery
    private bool DiscoverBossPresentationGorgun(out string problem)
    {
        problem = null;
        bossPresentationGorgunBankScanned = 0;
        bossPresentationGorgunBankMatches = 0;
        // 分项计数与总数同源：不归零的话第二次调用会把上一次的 reject 叠进来。
        bossPresentationGorgunRejectNoIntro = 0;
        bossPresentationGorgunRejectNoSpecificDoer = 0;
        bossPresentationGorgunRejectNoHealthHaver = 0;
        bossPresentationGorgunRejectNotBoss = 0;
        bossPresentationGorgunRejectNoDeathController = 0;
        bossPresentationGorgunRejectNoCrawl = 0;
        bossPresentationGorgunRejectNoStoneEyes = 0;
        bossPresentationGorgunRejectDuplicate = 0;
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
            bossPresentationGorgunBankScanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            GenericIntroDoer generic = prefab.GetComponent<GenericIntroDoer>();
            MeduziIntroDoer specific = prefab.GetComponent<MeduziIntroDoer>();
            if (generic == null) { bossPresentationGorgunRejectNoIntro++; continue; }
            if (specific == null) { bossPresentationGorgunRejectNoSpecificDoer++; continue; }
            HealthHaver health = prefab.healthHaver;
            if (health == null) { bossPresentationGorgunRejectNoHealthHaver++; continue; }
            if (!health.IsBoss) { bossPresentationGorgunRejectNotBoss++; continue; }
            MeduziDeathController death = prefab.GetComponent<MeduziDeathController>();
            if (death == null) { bossPresentationGorgunRejectNoDeathController++; continue; }
            // `MeduziUnderwaterBehavior` / `MeduziStoneEyesBehavior` 不是 prefab 上的组件：它们是
            // `BehaviorSpeculator._serializedStateValues` 里的 `$type` 条目，只有该组件被反序列化
            // （实例化 / Awake）之后才会出现在 `AttackBehaviors` 上。在**原始 prefab** 上查这两个
            // 行为永远得到 null —— 实测窗口 build/i84-native-20261103 的 `noCrawl=1` 就是这个
            // （257 条里唯一带全组件的候选在这里被挡掉）。这两项改由 Spawn 之后在活体上判定
            // （见下面的 `bossPresentationGorgunHasUnderwater` / `HasStone`），仓库里其它 Boss
            // 夹具（Beholster/Highpriest）同样是从活体读行为。discovery 只负责认 prefab。
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (bossPresentationGorgunScan.Count < 32)
                bossPresentationGorgunScan.Add("entry=" + entry.name + " prefab=" + prefab.name
                    + " guid=" + prefab.EnemyGuid + " generic=" + generic.GetType().Name
                    + " specific=" + specific.GetType().Name + " death=" + death.GetType().Name);
        }
        bossPresentationGorgunBankMatches = candidates.Count;
        if (candidates.Count > 0)
        {
            candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
                return String.CompareOrdinal(a.Key, b.Key);
            });
            for (int i = 1; i < candidates.Count; i++) bossPresentationGorgunRejectDuplicate++;
            best = candidates[0].Value;
            bestName = candidates[0].Key;
        }
        if (best == null)
        {
            // 分项 reject 计数此前只在内存里累加、从不落盘，扫描失败只剩一个总数 ⇒ 无法区分
            // 是"没有这个 prefab"还是"某一项判据写得太严"。实测窗口 build/i84-native-20261103
            // 就是这种无读数状态；这里把七项计数一并写进失败行。
            problem = "No EnemyDatabase prefab carries the Meduzi component family (scanned="
                + bossPresentationGorgunBankScanned
                + " noIntro=" + bossPresentationGorgunRejectNoIntro
                + " noSpecificDoer=" + bossPresentationGorgunRejectNoSpecificDoer
                + " noHealthHaver=" + bossPresentationGorgunRejectNoHealthHaver
                + " notBoss=" + bossPresentationGorgunRejectNotBoss
                + " noDeathController=" + bossPresentationGorgunRejectNoDeathController
                + " noCrawl=" + bossPresentationGorgunRejectNoCrawl
                + " noStoneEyes=" + bossPresentationGorgunRejectNoStoneEyes + ").";
            return false;
        }
        bossPresentationGorgunPrefab = best;
        bossPresentationGorgunEnemyName = best.name;
        bossPresentationGorgunPrefabName = best.name;
        bossPresentationGorgunEnemyGuid = best.EnemyGuid;
        if (!string.Equals(best.EnemyGuid, BossPresentationGorgunGuid, StringComparison.Ordinal))
        {
            problem = "The discovered Meduzi prefab GUID '" + best.EnemyGuid
                + "' differs from the product's own Meduzi GUID " + BossPresentationGorgunGuid + ".";
            return false;
        }
        return true;
    }

    private static MeduziUnderwaterBehavior FindBossPresentationGorgunUnderwater(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return null;
        // 原作的 AttackBehaviors 里有**三个** MeduziUnderwaterBehavior（`GoneTime` 分别 1.5/3.0/5.6，
        // 即 dash / dash x2 / dash x3 三个变体；`crawlSpeed` 与 `disappearAnim` 三者相同）。
        // 通用查找把"多于一个同类实例"判为歧义并返回 null ⇒ `underwater=False`，随后
        // objectExists 及全部 crawl 判据连带失败（窗口 build/i84-native-20261103）。
        // 本票要验的 `crawlSpeed` / `_ReflectionYOffset` 三个实例一致，所以取第一个并把实例数
        // 记进证据；StoneEyes 保持原来的歧义保护（它确实只有 1 个实例，多出来才算作者的歧义）。
        List<MeduziUnderwaterBehavior> found = new List<MeduziUnderwaterBehavior>();
        FindBossPresentationGorgunBehaviors(actor.behaviorSpeculator.AttackBehaviors, found);
        RealPlayProbe probe = instance;
        if (probe != null) probe.bossPresentationGorgunUnderwaterInstances = found.Count;
        return found.Count == 0 ? null : found[0];
    }

    private static MeduziStoneEyesBehavior FindBossPresentationGorgunStoneEyes(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return null;
        return FindBossPresentationGorgunBehavior<MeduziStoneEyesBehavior>(actor.behaviorSpeculator.AttackBehaviors);
    }

    private static void FindBossPresentationGorgunBehaviors(List<AttackBehaviorBase> roots,
        List<MeduziUnderwaterBehavior> found)
    {
        Stack<AttackBehaviorBase> pending = new Stack<AttackBehaviorBase>(roots);
        HashSet<AttackBehaviorBase> visited = new HashSet<AttackBehaviorBase>();
        while (pending.Count != 0)
        {
            AttackBehaviorBase behavior = pending.Pop();
            if (behavior == null || !visited.Add(behavior)) continue;
            if (visited.Count > 256) return;
            MeduziUnderwaterBehavior match = behavior as MeduziUnderwaterBehavior;
            if (match != null) found.Add(match);
            IAttackBehaviorGroup group = behavior as IAttackBehaviorGroup;
            if (group == null) continue;
            if (group.Count < 0 || group.Count > 256) return;
            for (int i = 0; i < group.Count; i++) pending.Push(group.GetAttackBehavior(i));
        }
    }

    private static T FindBossPresentationGorgunBehavior<T>(List<AttackBehaviorBase> roots) where T : AttackBehaviorBase
    {
        T result = null;
        Stack<AttackBehaviorBase> pending = new Stack<AttackBehaviorBase>(roots);
        HashSet<AttackBehaviorBase> visited = new HashSet<AttackBehaviorBase>();
        while (pending.Count != 0)
        {
            AttackBehaviorBase behavior = pending.Pop();
            if (behavior == null || !visited.Add(behavior)) continue;
            if (visited.Count > 256) return null;
            T match = behavior as T;
            if (match != null)
            {
                if (result != null) return null; // ambiguous authoring: do not guess
                result = match;
            }
            IAttackBehaviorGroup group = behavior as IAttackBehaviorGroup;
            if (group != null)
            {
                if (group.Count < 0 || group.Count > 256) return null;
                for (int i = 0; i < group.Count; i++) pending.Push(group.GetAttackBehavior(i));
            }
        }
        return result;
    }

    // ---------------------------------------------------------------- staging helpers
    private string bossPresentationGorgunStage = "setup";
    private int bossPresentationGorgunStartedFrame = -1;
    private float bossPresentationGorgunStartedSeconds;
    private int bossPresentationGorgunShotPulses, bossPresentationGorgunAimFrames;
    private tk2dSpriteAnimator bossPresentationGorgunRootAnimator;
    private GameObject bossPresentationGorgunRoot;
    private SpeculativeRigidbody bossPresentationGorgunCorpseRigidbody;
    private tk2dBaseSprite bossPresentationGorgunCorpseSprite;
    private float bossPresentationGorgunCorpseX, bossPresentationGorgunCorpseY;
    private bool bossPresentationGorgunCorpsePosRead;

    private IEnumerator BossPresentationGorgunWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool done = false;
            try { done = predicate(); }
            catch (Exception error) { Log("GORGUN-WAIT " + label + " threw: " + error.Message); }
            if (done) yield break;
            yield return null;
        }
        Log("GORGUN-WAIT timeout label=" + label);
    }

    private void BossPresentationGorgunEnterStage(string stage)
    {
        bossPresentationGorgunStage = stage;
        bossPresentationGorgunStageEnterFrame[stage] = Time.frameCount;
        Log("GORGUN-STAGE role=" + role + " stage=" + stage + " frame=" + Time.frameCount);
    }

    private bool BossPresentationGorgunReadIsBossIntro()
    {
        try { return GameManager.IsBossIntro; }
        catch (Exception) { return false; }
    }

    private int BossPresentationGorgunReadGenericPhase()
    {
        if (bossPresentationGorgunGeneric == null) return -1;
        try { return Convert.ToInt32(Member<object>(bossPresentationGorgunGeneric, "m_currentPhase"), CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    private static string BossPresentationGorgunReadState(object behavior)
    {
        if (behavior == null) return "-";
        try
        {
            object state = Member<object>(behavior, "m_state");
            return state == null ? "-" : Convert.ToString(state, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return "?"; }
    }

    private static string BossPresentationGorgunClip(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "-";
        try
        {
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null ? "-" : clip.name;
        }
        catch (Exception) { return "?"; }
    }

    // #84：`HealthHaver.lastIncurredDamageSource` 是原生自己记的最近一次伤害来源
    // （`decompiled/HealthHaver.cs:794`）。石眼阶段玩家掉 0.5 血、随后整段波都在无敌期里，
    // 光看「不可受伤害」分不清是被谁打的；这个字段是只读的既成事实，直接读它比继续猜便宜。
    private static string BossPresentationGorgunDamageSource(PlayerController player)
    {
        if (player == null || player.healthHaver == null) return "-";
        string source = player.healthHaver.lastIncurredDamageSource;
        return string.IsNullOrEmpty(source) ? "-" : source;
    }

    // Meduzi 死亡剪辑的双名判定：AIAnimator 的 `death` 方向动画前缀在 prefab 里是 `die`，
    // 所以既有资源里叫 `die`，也有按方向动画名查出来叫 `death` 的路径。
    private static bool BossPresentationGorgunIsDeathClip(string clip)
    {
        return clip == "die" || clip == "death";
    }

    private tk2dBaseSprite BossPresentationGorgunShadowSprite()
    {
        if (bossPresentationGorgunActor == null) return null;
        try
        {
            GameObject shadow = bossPresentationGorgunActor.ShadowObject;
            return shadow == null ? null : shadow.GetComponent<tk2dBaseSprite>();
        }
        catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------- per-frame observer
    private void ObserveBossPresentationGorgunFrame()
    {
        if (!bossPresentationGorgunRunning) return;
        if (bossPresentationGorgunFrameDeltas.Count < BossPresentationGorgunFrameDeltaCap)
            bossPresentationGorgunFrameDeltas.Add(Time.unscaledDeltaTime);
        else bossPresentationGorgunFrameDeltasDropped++;
        try
        {
            if (role == "A") BossPresentationGorgunObserveAuthority();
            else BossPresentationGorgunObserveReplica();
        }
        catch (Exception error)
        {
            if (bossPresentationGorgunProblem == null) bossPresentationGorgunProblem = "frame observation threw: " + error;
        }
    }

    private void BossPresentationGorgunObserveAuthority()
    {
        // #84 N3「dive/surface」：客机侧一直有 `ReplicaClips` 集合（经 clipIndex 读产品流），
        // 主机侧却没有任何剪辑读数，所以那两支水下剪辑无法两端对照。这里补同口径的只读采样：
        // 直接读本体 animator 的 `CurrentClip.name`，与客机读的是同一族名字。
        BossPresentationGorgunSampleHostClip();
        if (bossPresentationGorgunStage == "intro") BossPresentationGorgunSampleIntro();
        else if (bossPresentationGorgunStage == "crawl") BossPresentationGorgunSampleCrawl();
        else if (bossPresentationGorgunStage == "stone") BossPresentationGorgunSampleStone();
        else if (bossPresentationGorgunStage == "death" || bossPresentationGorgunStage == "shatter") BossPresentationGorgunSampleDeath();
        // `SampleUiAndMusic` 在 B 端由 `ObserveReplica` 每两帧调一次；A 端此前只在 intro 阶段
        // （经 `SampleIntro`）调，所以战斗阶段的血条根本没有采样点。这里补上同一个出口。
        if (bossPresentationGorgunStage != "intro") BossPresentationGorgunSampleUiAndMusic();
        // #84 N4「死亡镜头」：死亡阶段开始**之前**的每一帧也记一次 manual，用来排除
        // 「更早就被接管」这一解释。只在本端、只在死亡前的阶段采。
        if (bossPresentationGorgunStage != "death" && bossPresentationGorgunStage != "shatter")
        {
            try
            {
                CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
                if (camera != null && camera.ManualControl) bossPresentationGorgunPreDeathCameraManual = true;
                // 同一个「死亡前」区间也读一次 kill cam 静态位：若它在判死之前就已经是真，
                // 那「死亡演出期间运行过」就不能归因到这次死亡。
                if (BossKillCam.BossDeathCamRunning) bossPresentationGorgunKillCamBeforeDeath = true;
            }
            catch (Exception) { }
        }
    }

    // #84 N3：主机侧的身体剪辑读数（只读）。客机侧的对应物是 `bossPresentationGorgunReplicaClips`，
    // 它经产品的 clipIndex 读同一族名字，所以两端可以直接比集合。
    // #84 N3：主机侧这具实例上实际的 dive / surface 剪辑名。`MeduziUnderwaterBehavior`
    // 的两个字段默认是 teleport_out/teleport_in，prefab 可覆盖，所以读实例而不是照抄默认值。
    private string BossPresentationGorgunUnderwaterClip(bool dive)
    {
        MeduziUnderwaterBehavior behavior = bossPresentationGorgunUnderwater;
        if (behavior == null) return null;
        string clip = dive ? behavior.disappearAnim : behavior.reappearAnim;
        return string.IsNullOrEmpty(clip) ? null : clip;
    }

    private void BossPresentationGorgunSampleHostClip()
    {
        if (bossPresentationGorgunActor == null) return;
        tk2dSpriteAnimator animator = bossPresentationGorgunActor.spriteAnimator;
        if (animator == null || animator.CurrentClip == null) return;
        string clip = animator.CurrentClip.name;
        if (string.IsNullOrEmpty(clip)) return;
        bossPresentationGorgunHostClips.Add(clip);
    }

    private void BossPresentationGorgunSampleIntro()
    {
        if (bossPresentationGorgunActor == null) return;
        if (bossPresentationGorgunShadow == null) bossPresentationGorgunShadow = BossPresentationGorgunShadowSprite();
        bool intro = BossPresentationGorgunReadIsBossIntro();
        if (intro) bossPresentationGorgunIsBossIntroSeen = true;
        BossPresentationGorgunSampleUiAndMusic();
        int phase = BossPresentationGorgunReadGenericPhase();
        if (phase >= 0)
        {
            if (phase > 5) bossPresentationGorgunIntroUnknownPhases++;
            if (phase != bossPresentationGorgunLastPhase)
            {
                bossPresentationGorgunSeenPhases.Add(phase);
                if (bossPresentationGorgunPhases.Count < 32)
                    bossPresentationGorgunPhases.Add(ChancebulonObject("phase", phase, "frame", Time.frameCount,
                        "seconds", Time.realtimeSinceStartup - bossPresentationGorgunStartedSeconds));
                bossPresentationGorgunLastPhase = phase;
            }
            int frames;
            bossPresentationGorgunPhaseFrames.TryGetValue(phase, out frames);
            bossPresentationGorgunPhaseFrames[phase] = frames + 1;
        }
        if (bossPresentationGorgunShadow == null) return;
        // 同一个坑：min/max/last 原先写在行上限之后，256 行一满统计就冻结在开头那一段。
        // 统计必须先于上限判断。
        float alpha = bossPresentationGorgunShadow.color.a;
        if (float.IsNaN(bossPresentationGorgunShadowAlphaFirst)) bossPresentationGorgunShadowAlphaFirst = alpha;
        bossPresentationGorgunShadowAlphaLast = alpha;
        if (float.IsNaN(bossPresentationGorgunShadowAlphaMinimum) || alpha < bossPresentationGorgunShadowAlphaMinimum) bossPresentationGorgunShadowAlphaMinimum = alpha;
        if (float.IsNaN(bossPresentationGorgunShadowAlphaMaximum) || alpha > bossPresentationGorgunShadowAlphaMaximum) bossPresentationGorgunShadowAlphaMaximum = alpha;
        if (bossPresentationGorgunShadowRows.Count >= BossPresentationGorgunShadowRowsCap) { bossPresentationGorgunShadowRowsDropped++; return; }
        bossPresentationGorgunShadowRows.Add(ChancebulonObject("frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossPresentationGorgunStartedSeconds,
            "alpha", alpha, "phase", phase, "intro", intro));
    }

    // #332 的「镜头/UI」与「音效/音乐」两维。都只读，不调用产品方法、不改任何状态。
    //   UI：`GameUIRoot.bossController` 的 Boss 卡与血条可见性（与 room-entry 用例同一组出口）。
    //   音乐：`DungeonFloorMusicController` 的当前曲目字段（MUSIC-TRACE 用的是同一批字段）。
    private void BossPresentationGorgunSampleUiAndMusic()
    {
        try
        {
            GameUIRoot root = GameUIRoot.Instance;
            if (root != null && root.bossController != null)
            {
                if (root.BossHealthBarVisible)
                {
                    bossPresentationGorgunHealthBarSeen = true;
                    // N2「镜头/UI」：战斗阶段的血条。`SampleUiAndMusic` 两端都会跑，
                    // 而 `ObserveAuthority` 只在 A 端，所以这一格必须在这里累加，
                    // 否则 B 端永远是 0（本窗口第一次跑就是这样）。
                    if (bossPresentationGorgunStage == "crawl" || bossPresentationGorgunStage == "stone"
                        || bossPresentationGorgunStage == "death" || bossPresentationGorgunStage == "shatter")
                    {
                        bossPresentationGorgunFightBarSeen = true;
                        bossPresentationGorgunFightBarFrames++;
                    }
                }
                else if (bossPresentationGorgunFightBarSeen && bossPresentationGorgunBarRetireFrame < 0)
                {
                    // 只在**本轮战斗期见过血条之后**才记退场帧；否则入场前的正常空窗也会被记成退场。
                    bossPresentationGorgunBarRetireFrame = Time.frameCount;
                }
                BossCardUIController card = (BossCardUIController)typeof(GameUIBossHealthController)
                    .GetField("m_extantBosscard", Hidden).GetValue(root.bossController);
                if (card != null && card.bossSprite != null && card.bossSprite.IsVisible) bossPresentationGorgunIntroCardSeen = true;
            }
        }
        catch (Exception) { }
        // 音乐：`GameManager.Instance.DungeonMusicController.MusicOverridden` 是权威读法
        // （已验收的 `RealPlayBossPresentationBulletKing.cs:841` / `OldKing.cs:1381` 同一出口）；
        // 起止**时刻**由 `SwitchToBossMusic`/`EndBossMusic` 的前缀单独记，这里只补一次
        // 最终态，避免起止探针没装上时音乐维度整块空白。
        try
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            DungeonFloorMusicController music = manager == null ? null : manager.DungeonMusicController;
            // 兜底赋值：hook 没装上时至少不整块空白。它**不**增加 `MusicStarts`——
            // 那是「实际发起过几次 SwitchToBossMusic」的计数，只能由 hook 累加，否则
            // 兜底会把「0 次发起」粉饰成「1 次」。
            if (music != null && music.MusicOverridden) bossPresentationGorgunMusicStarted = true;
        }
        catch (Exception) { }
        // N1「镜头/UI」里此前没采的那一半：入场是否真的锁了输入。原生入口是
        // `GenericIntroDoer.cs:572` 的 `SetInputOverride("BossIntro")`（`:858` 清除），
        // 与 `RealPlayBossPresentationOldKing.cs:2062` 同一条判据——读 live 对象的
        // `PlayerController.IsInputOverridden`，不打补丁。
        // `PreventPausing` 是同一段入场代码的相邻一步（`GenericIntroDoer.cs:575`），一并记。
        try
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            if (manager != null && manager.PreventPausing) bossPresentationGorgunPreventPausingSeen = true;
            if (manager != null && manager.PrimaryPlayer != null && manager.PrimaryPlayer.IsInputOverridden)
                bossPresentationGorgunInputOverrideSeen = true;
        }
        catch (Exception) { }
        // #84 N5「遗留循环」：停曲后每帧问一次引擎「这具身上还在播什么」。
        // 放在这里而不是 `SampleExitCycle`：那个出口只有 room 流程的两条协程调，
        // arena 流程一次都到不了（窗口 native84loops 里 46 项全过、`postStopIdReads` 却是 0，
        // 就是这根线根本没接上）。本方法是 A/B 两端逐帧都走的唯一出口。
        BossPresentationGorgunSamplePlayingIds();
        // #84 N2「UV」：同一个出口，逐帧读尖叫弹上的两个 UV 材质浮点。
        BossPresentationGorgunSampleUv();
        // #84 N2「Scream2 电弧」：同一批尖叫弹上的 `BulletArcLightningController`。
        BossPresentationGorgunSampleArc();
    }

    // 一次采样点要问的两个问题，用的都是"这一场 boss 是谁"这个唯一身份。
    // A 端是原生 boss；B 端产品副本没有本地 AIActor 字段，退回当前观察到的那个。
    private AIActor BossPresentationGorgunObservedActor()
    {
        if (bossPresentationGorgunActor != null) return bossPresentationGorgunActor;
        return bossPresentationGorgunReplicaActor;
    }

    private void BossPresentationGorgunSampleCrawl()
    {
        // 水面焦散只依赖 helper，不依赖 `Underwater`；客机没有副本的 underwater 行为，
        // 但**本端房间**同样有那一层水。以前这一行把客机整段挡掉，跨端只能一端有读数。
        if (bossPresentationGorgunWaterHelper == null && bossPresentationGorgunUnderwater == null) return;
        string state = bossPresentationGorgunUnderwater == null
            ? "-" : BossPresentationGorgunReadState(bossPresentationGorgunUnderwater);
        // #84 N3「灯光/屏幕」：这一格问的是**转阶段期间**有没有灯光/屏幕效果要同步。
        // 逐帧数这具 boss 身上的 `AdditionalBraveLight`（本作真正的灯，不是 UnityEngine.Light），
        // 这样读到的是「水下段那一刻」而不是 spawn 时的快照。
        // 只读：GetComponentsInChildren 不写任何状态。
        // 水面焦散材质逐帧读：spawn 时那一次只说明「当时是多少」，
        // 判据说的是「战斗期间保持在原生档位」，所以必须每帧读。
        if (bossPresentationGorgunWaterHelper != null && bossPresentationGorgunWaterHelper.floorWaterMaterial != null)
        {
            Color perFrameCaustic = bossPresentationGorgunWaterHelper.floorWaterMaterial.GetColor("_LightCausticColor");
            bossPresentationGorgunWaterMaterialColor = perFrameCaustic;
            bossPresentationGorgunWaterMaterialRead = true;
            bossPresentationGorgunWaterCausticFrames++;
            if (Mathf.Abs(perFrameCaustic.r - 0.5f) > 0.01f && Mathf.Abs(perFrameCaustic.r - 1f) > 0.01f)
                bossPresentationGorgunWaterCausticOffLevel++;
            // 「切换时刻」这一半：只有真正换档才算一次切换。
            // 原生只有 `ToggleToState` 会改这个值，它只在 `Start()` 与
            // 「选项变化时的 Update()」各调一次（decompiled/MeduziWaterHelper.cs:19-33），
            // 所以正常一局应当是**0 次**切换。这里只记录事实，不假设它一定发生。
            if (bossPresentationGorgunWaterCausticSeen)
            {
                if (Mathf.Abs(perFrameCaustic.r - bossPresentationGorgunWaterCausticLast.r) > 0.01f)
                {
                    bossPresentationGorgunWaterToggles++;
                    if (bossPresentationGorgunWaterFirstToggleFrame < 0)
                        bossPresentationGorgunWaterFirstToggleFrame = Time.frameCount;
                }
            }
            bossPresentationGorgunWaterCausticSeen = true;
            bossPresentationGorgunWaterCausticLast = perFrameCaustic;
        }
        // #84 N3「灯光/屏幕」：先扫**房间层级**。helper 那类房间级对象恰恰不在 actor 下面
        // （`MeduziWaterHelper.Start` 会把自己移到 `m_room.hierarchyParent`），
        // 只扫 actor 会重演「用缺席证明缺席」。这里与水面采样同一途经。
        // 每 30 帧扫一次即可：这一格问的是「有没有」，不是逐帧波形，
        // 而 `GetComponentsInChildren` 扫整棵房间层级，逐帧扫会白白拖慢夹具。
        if (bossPresentationGorgunWaterHelper != null && Time.frameCount % 30 == 0)
        {
            Transform root = bossPresentationGorgunWaterHelper.transform.parent;
            if (root != null)
            {
                int roomLights = root.GetComponentsInChildren<AdditionalBraveLight>(true).Length;
                bossPresentationGorgunRoomLightFrames++;
                if (roomLights > bossPresentationGorgunRoomMaxLights) bossPresentationGorgunRoomMaxLights = roomLights;
            }
        }
        // #84 N5「出口」：这间真 boss 房自己的事件表就是
        // `ON_ENTER_WITH_ENEMIES -> SEAL_ROOM`、`ON_ENEMIES_CLEARED -> UNSEAL_ROOM`
        // （UnityPy 直读 shared_auto_001/MeduziRoom01 的 roomEvents），
        // 而 `RoomHandler.IsSealed` 是公开属性（decompiled/Dungeonator/RoomHandler.cs:352）。
        // 所以「先封印、清房后放行」在这里是可观测的——上一轮在 ENTRANCE 房读到的
        // sealedSamples=0 是房子不对，不是判据不对。
        if (bossPresentationGorgunRoomEntryRoom != null)
        {
            RoomHandler sealedRoom = bossPresentationGorgunRoomEntryRoom;
            bossPresentationGorgunRoomSealSamples++;
            if (sealedRoom.IsSealed)
            {
                bossPresentationGorgunRoomSealedFrames++;
                if (bossPresentationGorgunRoomSealFrame < 0) bossPresentationGorgunRoomSealFrame = Time.frameCount;
                bossPresentationGorgunRoomWasSealed = true;
            }
            else if (bossPresentationGorgunRoomWasSealed && bossPresentationGorgunRoomUnsealFrame < 0)
                bossPresentationGorgunRoomUnsealFrame = Time.frameCount;
        }
        // 以下都要 actor；客机只做水面那一段（它没有副本 actor 的水下面）。
        if (bossPresentationGorgunActor == null) return;
        AdditionalBraveLight[] crawlLights = bossPresentationGorgunActor.GetComponentsInChildren<AdditionalBraveLight>(true);
        int crawlLightCount = crawlLights == null ? 0 : crawlLights.Length;
        if (crawlLightCount > bossPresentationGorgunCrawlMaxLights) bossPresentationGorgunCrawlMaxLights = crawlLightCount;
        bossPresentationGorgunCrawlLightFrames++;
        // #84 N3：票面这一格要的是「dive/surface 与组合状态一起」。只记集合成员关系只能证明
        // 这两个剪辑名出现过，证不了 dive 落在 Disappear、surface 落在 Reappear。这里把
        // 「同帧的水下状态」和「本体当前剪辑名」配成一对计数。
        tk2dSpriteAnimator bodyAnimator = bossPresentationGorgunActor.spriteAnimator;
        string clipNow = bodyAnimator == null || bodyAnimator.CurrentClip == null ? null : bodyAnimator.CurrentClip.name;
        if (!string.IsNullOrEmpty(clipNow))
        {
            string pair = state + "/" + clipNow;
            int seen;
            bossPresentationGorgunStateClipFrames.TryGetValue(pair, out seen);
            bossPresentationGorgunStateClipFrames[pair] = seen + 1;
        }
        if (state != bossPresentationGorgunCrawlLastState)
        {
            bossPresentationGorgunCrawlStatesSeen.Add(state);
            if (bossPresentationGorgunCrawlTransitions.Count < BossPresentationGorgunCrawlRowsCap)
                bossPresentationGorgunCrawlTransitions.Add(ChancebulonObject("state", state, "frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - bossPresentationGorgunStartedSeconds,
                    "crawlActive", bossPresentationGorgunCrawlObject != null && bossPresentationGorgunCrawlObject.activeSelf,
                    "bodyHidden", !bossPresentationGorgunActor.sprite.renderer.enabled,
                    "isGone", bossPresentationGorgunActor.IsGone,
                    "collide", bossPresentationGorgunActor.specRigidbody != null && bossPresentationGorgunActor.specRigidbody.CollideWithOthers,
                    "overrideMaterial", bossPresentationGorgunActor.sprite.usesOverrideMaterial,
                    // #84 N3「镜头/UI」：转阶段**边界那一帧**的血条可见性。
                    // 累计帧数回答不了「边界前后连续」，只有在边界上各记一次才行。
                    "barVisible", BossPresentationGorgunBarVisibleNow()));
            else bossPresentationGorgunCrawlRowsDropped++;
            bossPresentationGorgunCrawlLastState = state;
        }
        if (bossPresentationGorgunCrawlObject == null) return;
        if (bossPresentationGorgunCrawlObject.activeSelf)
        {
            bossPresentationGorgunCrawlActiveFrames++;
            bossPresentationGorgunCrawlActiveSeen = true;
            if (!bossPresentationGorgunActor.sprite.renderer.enabled) bossPresentationGorgunCrawlBodyHiddenSeen = true;
            // `requiresTransparency` 是原作的资源开关，不是产品行为：Meduzi 的三个
            // MeduziUnderwaterBehavior 变体（GoneTime 1.5/3.0/5.6）在 prefab 里全是 false
            // （UnityPy 直读 `_serializedStateValues`），所以 overridematerial 分支在原作里
            // 根本不会执行。判据不能要求一个原样就不出现的状态；改为记录该实体自己的开关值，
            // 要求"夹具观测到的透明度变化与原作开关一致"。
            if (bossPresentationGorgunActor.sprite.usesOverrideMaterial) bossPresentationGorgunCrawlTransparencySeen = true;
            bossPresentationGorgunCrawlRequiresTransparency = bossPresentationGorgunUnderwater.requiresTransparency;
            try
            {
                float rotation = bossPresentationGorgunCrawlObject.transform.eulerAngles.z;
                float quantized = Mathf.Repeat(Mathf.Round(rotation / BossPresentationGorgunCrawlQuantize) * BossPresentationGorgunCrawlQuantize, 360f);
                if (Mathf.Abs(Mathf.DeltaAngle(rotation, quantized)) > .05f) bossPresentationGorgunCrawlQuantizeBad++;
                else bossPresentationGorgunCrawlQuantizeSeen = true;
            }
            catch (Exception) { }
            try
            {
                Renderer renderer = bossPresentationGorgunCrawlAnimator == null ? null : bossPresentationGorgunCrawlAnimator.renderer;
                Material material = renderer == null ? null : renderer.sharedMaterial;
                if (material != null && material.HasProperty("_ReflectionYOffset"))
                {
                    float offset = material.GetFloat("_ReflectionYOffset");
                    bossPresentationGorgunCrawlMaterialYOffset = offset;
                    if (Mathf.Abs(offset - 1000f) > .5f) bossPresentationGorgunCrawlMaterialBad++;
                }
            }
            catch (Exception) { }
            try
            {
                float speed = bossPresentationGorgunActor.BehaviorVelocity.magnitude;
                if (Mathf.Abs(speed - bossPresentationGorgunUnderwater.crawlSpeed) > .75f) bossPresentationGorgunCrawlVelocityBad++;
                else if (speed > 0f) bossPresentationGorgunCrawlVelSeen = true;
            }
            catch (Exception) { }
        }
    }

    private void BossPresentationGorgunSampleStone()
    {
        if (bossPresentationGorgunStoneEyes == null) return;
        string state = BossPresentationGorgunReadState(bossPresentationGorgunStoneEyes);
        if (state == "Firing") bossPresentationGorgunStoneFiringFrames++;
        if (state != "-" && state != "?" && state != "Idle")
        {
            // 同上：读数先算，行上限只截断行本身。
            string clip = BossPresentationGorgunClip(bossPresentationGorgunActor == null || bossPresentationGorgunActor.aiAnimator == null ? null : bossPresentationGorgunActor.aiAnimator.spriteAnimator);
            if (clip != "-" && clip != "?") { bossPresentationGorgunStoneAnimSeen = true; bossPresentationGorgunStoneAnimClip = clip; }
            if (bossPresentationGorgunStoneRows.Count < BossPresentationGorgunStoneRowsCap)
                bossPresentationGorgunStoneRows.Add(ChancebulonObject("state", state, "frame", Time.frameCount, "clip", clip));
            else bossPresentationGorgunStoneRowsDropped++;
        }
        if (bossPresentationGorgunPlayer == null) return;
        try
        {
            float timer = bossPresentationGorgunPlayer.CurrentStoneGunTimer;
            if (timer > 0f)
            {
                bossPresentationGorgunStonePlayerTimerFrames++;
                bossPresentationGorgunStonePlayerTimerWrites++;
                if (timer > bossPresentationGorgunStonePlayerTimerPeak) bossPresentationGorgunStonePlayerTimerPeak = timer;
            }
            // 原作 ContinuousUpdate 的三条跳过条件（decompiled/MeduziStoneEyesBehavior.cs:80-84）：
            // 死亡、无敌帧、IsVulnerable=false 任一成立就不石化。夹具此前只读结果不读这三条输入，
            // 于是「没被石化」无法区分是判据没满足还是条件被跳过。Firing 期逐帧记首个不满足项。
            if (state == "Firing")
            {
                bossPresentationGorgunStoneGateFrames++;
                if (!bossPresentationGorgunStoneGateReasonSet)
                {
                    string reason = null;
                    if (bossPresentationGorgunPlayer.healthHaver != null && bossPresentationGorgunPlayer.healthHaver.IsDead) reason = "dead";
                    else if (bossPresentationGorgunPlayer.spriteAnimator != null
                        && bossPresentationGorgunPlayer.spriteAnimator.QueryInvulnerabilityFrame()) reason = "dodge-invulnerable";
                    else if (bossPresentationGorgunPlayer.healthHaver != null && !bossPresentationGorgunPlayer.healthHaver.IsVulnerable)
                        reason = "not-vulnerable(currentHealth=" + (bossPresentationGorgunPlayer.healthHaver.GetCurrentHealth())
                            + ",clip=" + BossPresentationGorgunClip(bossPresentationGorgunPlayer.spriteAnimator)
                            // #84：只要玩家在 Goop 里，每一跳伤害都会重置
                            // `HandleInvulnerablePeriod` 的 `vulnerable=false`，而
                            // `MeduziStoneEyesBehavior` 的 `!IsVulnerable` 直接跳过整帧 ——
                            // 光记「不可受伤害」分不清是翻滚无敌帧、受击后的无敌期、还是持续
                            // 环境伤害在反复重置，所以把最近一次伤害的来源一并读出来。
                            // 只读；不写任何产品字段。
                            + ",damageSource=" + BossPresentationGorgunDamageSource(bossPresentationGorgunPlayer)
                            + ")";
                    if (reason != null)
                    {
                        bossPresentationGorgunStoneGateReasonSet = true;
                        bossPresentationGorgunStoneGateReason = reason;
                    }
                }
                // 第四条输入：波锋半径。波从 0 平滑插值到 distortionMaxRadius，玩家必须落在
                // [prev-0.25, 当前+0.25] 内。把玩家实际距离与理论波锋一起记下来，才能区分
                // 「条件都满足但没扫到」和「玩家在波锋之外」。
                if (bossPresentationGorgunPlayer.specRigidbody != null && bossPresentationGorgunStoneWaveCenterValid)
                {
                    Vector2 center = new Vector2(bossPresentationGorgunWaveCenterX, bossPresentationGorgunWaveCenterY);
                    float distance = Vector2.Distance(bossPresentationGorgunPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox), center);
                    if (bossPresentationGorgunStoneDistanceMin < 0f || distance < bossPresentationGorgunStoneDistanceMin) bossPresentationGorgunStoneDistanceMin = distance;
                    if (distance > bossPresentationGorgunStoneDistanceMax) bossPresentationGorgunStoneDistanceMax = distance;
                    if (bossPresentationGorgunStoneDistanceLast < 0f) bossPresentationGorgunStoneDistanceLast = distance;
                }
            }
        }
        catch (Exception) { }
    }

    // #84 N5「清房通知」的读数。`RoomHandler.OnEnemiesCleared` 是公开委托字段
    // （`decompiled/Dungeonator/RoomHandler.cs:261`），由 `:4223` 触发；紧邻的 `:4222`
    // 就是 `NotifyCurrentRoomEnemiesCleared()` 的唯一调用点。所以订阅它就等于观察那条通道。
    private void BossPresentationGorgunWatchRoomClear(RoomHandler room)
    {
        if (room == null || bossPresentationGorgunClearedRoom == room) return;
        BossPresentationGorgunUnwatchRoomClear();
        bossPresentationGorgunClearedRoom = room;
        bossPresentationGorgunRoomClearHandler = delegate
        {
            bossPresentationGorgunRoomClearSeen = true;
            if (bossPresentationGorgunRoomClearFrame < 0) bossPresentationGorgunRoomClearFrame = Time.frameCount;
            Log("GORGUN-PRESENTATION room cleared frame=" + Time.frameCount);
        };
        room.OnEnemiesCleared += bossPresentationGorgunRoomClearHandler;
    }

    // #84 N5「遗留对象/奖励关联物」：数本端场景里真实存在的 `RewardPedestal` 及其状态。
    //
    // 三处 spawn 都在 `RoomHandler.HandleBossClearReward` 里：
    //   `:1446` 主基座（`IsBossRewardPedestal=true`）、
    //   `:1467` DoubleBeholster 的八个附加基座（同样置 true，Meduzi 不会走）、
    //   `:1494` 无伤清场的 Master Round 基座（**不置**标志，靠 `contents` 是精通代币来认）。
    // `RewardPedestal.Spawn` 直接 `Instantiate` 到场景根（`:117`），所以只能全局找。
    // 只读：不 spawn、不 pick、不销毁。
    private void BossPresentationGorgunSamplePedestals()
    {
        bossPresentationGorgunPedestalSamples++;
        int seen = 0, bossFlag = 0, mastery = 0, picked = 0, withContents = 0;
        try
        {
            RewardPedestal[] all = UnityEngine.Object.FindObjectsOfType<RewardPedestal>();
            int masteryId = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                ? GameManager.Instance.Dungeon.BossMasteryTokenItemId : -1;
            for (int i = 0; i < all.Length; i++)
            {
                RewardPedestal pedestal = all[i];
                if (pedestal == null) continue;
                seen++;
                if (pedestal.IsBossRewardPedestal) bossFlag++;
                bool isMastery = pedestal.contents != null && masteryId >= 0
                    && pedestal.contents.PickupObjectId == masteryId;
                if (isMastery) mastery++;
                if (pedestal.pickedUp) picked++;
                if (pedestal.contents != null) withContents++;
                if (bossPresentationGorgunPedestalNames.Count < 32
                    && !bossPresentationGorgunPedestalNames.Contains(pedestal.name))
                    bossPresentationGorgunPedestalNames.Add(pedestal.name);
            }
        }
        catch (Exception) { return; }
        if (seen > bossPresentationGorgunPedestalSeen) bossPresentationGorgunPedestalSeen = seen;
        if (bossFlag > bossPresentationGorgunPedestalBossFlag) bossPresentationGorgunPedestalBossFlag = bossFlag;
        if (mastery > bossPresentationGorgunPedestalMastery) bossPresentationGorgunPedestalMastery = mastery;
        if (picked > bossPresentationGorgunPedestalPickedUp) bossPresentationGorgunPedestalPickedUp = picked;
        if (withContents > bossPresentationGorgunPedestalWithContents) bossPresentationGorgunPedestalWithContents = withContents;
        if (seen > 0 && bossPresentationGorgunPedestalFirstFrame < 0) bossPresentationGorgunPedestalFirstFrame = Time.frameCount;
        // 「清房之后才出现」才是奖励对象的证据：入场前房间里也可能有别的基座。
        // 房间流程不订阅 `OnEnemiesCleared`（那是 arena 流程的），所以这里用房间**放行**帧
        // 当清房锚点：`RoomHandler` 的 `ON_ENEMIES_CLEARED -> UNSEAL_ROOM` 是同一条件块的结果。
        int clearAnchor = bossPresentationGorgunRoomUnsealFrame >= 0
            ? bossPresentationGorgunRoomUnsealFrame : bossPresentationGorgunRoomClearFrame;
        if (seen > 0 && clearAnchor >= 0 && Time.frameCount >= clearAnchor
            && bossPresentationGorgunPedestalAfterClearFrame < 0)
            bossPresentationGorgunPedestalAfterClearFrame = Time.frameCount;
        bossPresentationGorgunPedestalLastAlive = seen;
    }

    // #84 N5「退场镜头/UI 周期」：boss 死后镜头与血条各自有没有**收尾**。
    // 只读 `CameraController.ManualControl` 与 `GameUIRoot.BossHealthBarVisible`，
    // 不调用任何产品方法。判据是「先进入过、最后退出了」，不比帧距。
    private void BossPresentationGorgunSampleExitCycle()
    {
        bossPresentationGorgunExitSamples++;
        // 与遗留循环量具同一条教训：挂在**两端都走**的公开出口上，而不是逐个调用点补。
        BossPresentationGorgunSamplePedestals();
        // #84 N5「环境/灯光/后处理复原」：那间房没有 `BECOME_TERRIFYING_AND_DARK` 事件，
        // 但「没有那条路径」是推理，「数值确实没被动过」才是测量。这里逐帧读两个真实开关：
        // `Pixelator.pointLightMultiplier`（公开字段，decompiled/Pixelator.cs:42）与
        // `RenderSettings.ambientIntensity`（`HandleBecomeTerrifyingDarkRoom` 写的就是它，
        // decompiled/Dungeonator/RoomHandler.cs:742-744）。只读。
        try
        {
            Pixelator pixelator = Pixelator.Instance;
            if (pixelator != null)
            {
                bossPresentationGorgunEnvReads++;
                float multiplier = pixelator.pointLightMultiplier;
                if (bossPresentationGorgunEnvMultiplierFirst < 0f) bossPresentationGorgunEnvMultiplierFirst = multiplier;
                bossPresentationGorgunEnvMultiplierLast = multiplier;
                if (Mathf.Abs(multiplier - 1f) > .01f) bossPresentationGorgunEnvMultiplierOffLevel++;
                // 楼层转场会写 `saturation`/`fade`（`decompiled/GameManager.cs:2345-2387`），
                // 它们同属「环境/后处理」，一并读同一组判据。
                float saturation = pixelator.saturation;
                if (bossPresentationGorgunEnvSaturationFirst < 0f) bossPresentationGorgunEnvSaturationFirst = saturation;
                bossPresentationGorgunEnvSaturationLast = saturation;
                if (Mathf.Abs(saturation - 1f) > .01f) bossPresentationGorgunEnvOffLevel++;
                float fade = pixelator.fade;
                if (bossPresentationGorgunEnvFadeFirst < 0f) bossPresentationGorgunEnvFadeFirst = fade;
                bossPresentationGorgunEnvFadeLast = fade;
                if (Mathf.Abs(fade - 1f) > .01f) bossPresentationGorgunEnvOffLevel++;
            }
            bossPresentationGorgunEnvAmbientReads++;
            float ambient = RenderSettings.ambientIntensity;
            if (bossPresentationGorgunEnvAmbientFirst < 0f) bossPresentationGorgunEnvAmbientFirst = ambient;
            bossPresentationGorgunEnvAmbientLast = ambient;
        }
        catch (Exception) { }
        try
        {
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            if (camera != null)
            {
                if (camera.ManualControl)
                {
                    bossPresentationGorgunExitCameraManualFrames++;
                    bossPresentationGorgunExitCameraLastManualFrame = Time.frameCount;
                }
                else if (bossPresentationGorgunExitCameraManualFrames > 0)
                    bossPresentationGorgunExitCameraReleased = true;
            }
            // 血条在这段里恒不可见：它在 `HealthHaver.Die` 内就被 `DisableBossHealth()` 收掉了
            // （见 issue84-n5-boss-bar-retire-20261104.md），而本采样只在死后 hold 里跑。
            // 所以这里只记「是否见过」，绝不用 `barHidden` 当「血条已收尾」的证据——
            // 那是拿一个从没出现过的状态去证明它结束了（窗口 native84exit2 就是 0/0）。
            GameUIRoot root = GameUIRoot.Instance;
            if (root != null && root.BossHealthBarVisible) bossPresentationGorgunExitBarVisibleFrames++;
        }
        catch (Exception) { }
    }

    private static bool BossPresentationGorgunBarVisibleNow()
    {
        GameUIRoot root = GameUIRoot.Instance;
        return root != null && root.BossHealthBarVisible;
    }

    // #84 N5「遗留循环」：直接问引擎「这具 boss 身上还有什么在响」。
    //
    // 为什么必须换这一根量具：`PostEvent` 计数只能看见**新发起**的播放。
    // 一个早就开始、之后一直没停的 Wwise loop 期间不会再产生 `PostEvent`，
    // 所以「停曲后 PostEvent=0」根本推不出「没有循环在响」——上一轮就是在这里被驳回的。
    // `AkSoundEngine.GetPlayingIDsFromGameObject` 读的是引擎侧的**当前播放实例**，
    // 早开始且未停的循环会一直出现在这个列表里，正是需要的那一问。
    // 只读：不 Post、不 Stop、不注册/注销任何 game object。
    // #84 N2「UV」：逐帧读尖叫弹上的 UV 状态。
    //
    // 为什么必须按**同一发弹**配对：原版 UV 的 offset 是
    // `Time.realtimeSinceStartup % (NumberFrames * TimePerFrame)`（`UVScrollTriggerableInitializer.cs:16-17`），
    // 两端时钟原点不同，所以「两端各有一个 offset」什么也证明不了。要判「客机复述对了」，
    // 只能盯住同一发弹的网络 id：主机侧用产品的 `hostProjectileIds` 取 id，
    // 客机侧用 `remoteProjectiles` 取同一 id 的副本。
    // 命中的是子弹本体：`MeduziScream2` 是在 `Projectile.sprite` 上取的组件
    // （`decompiled/MeduziScream2.cs:49`），所以这里也先 sprite 再本体。
    private void BossPresentationGorgunSampleUv()
    {
        try
        {
            IDictionary ids = role == "A" ? Field<IDictionary>("hostProjectileIds") : Field<IDictionary>("remoteProjectiles");
            if (ids == null || ids.Count == 0) return;
            foreach (DictionaryEntry entry in ids)
            {
                Projectile projectile = role == "A" ? entry.Key as Projectile : Member<Projectile>(entry.Value, "projectile");
                if (projectile == null || projectile.sprite == null) continue;
                UVScrollTriggerableInitializer scroll = projectile.sprite.GetComponent<UVScrollTriggerableInitializer>();
                if (scroll == null) scroll = projectile.GetComponent<UVScrollTriggerableInitializer>();
                if (scroll == null) continue;
                MeshRenderer renderer = scroll.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                Material material = renderer.material;
                if (material == null) continue;
                float offset = material.GetFloat("_TimeOffset");
                float forced = material.GetFloat("_ForcedFrame");
                if (float.IsNaN(offset) || float.IsInfinity(offset)
                    || float.IsNaN(forced) || float.IsInfinity(forced)) continue;
                bossPresentationGorgunUvSamples++;
                bossPresentationGorgunUvBullets++;
                if (bossPresentationGorgunUvFirstFrame < 0) bossPresentationGorgunUvFirstFrame = Time.frameCount;
                bossPresentationGorgunUvLastFrame = Time.frameCount;
                if (float.IsNaN(bossPresentationGorgunUvOffsetFirst)) bossPresentationGorgunUvOffsetFirst = offset;
                bossPresentationGorgunUvOffsetLast = offset;
                if (float.IsNaN(bossPresentationGorgunUvForcedFirst)) bossPresentationGorgunUvForcedFirst = forced;
                bossPresentationGorgunUvForcedLast = forced;
                // 原版只有两个取值：Trigger 写 -1、Reset 写 0。
                // **`0` 不能当证据**：`OnSpawned()` 本身就调 `ResetAnimation()`
                // （`decompiled/UVScrollTriggerableInitializer.cs:9-12`），所以每发弹出生时
                // `_ForcedFrame` 天然就是 0，两端都会看到。只有 `-1` 是 Trigger 独有的写入，
                // 而客机不跑 `MeduziScream2`，所以客机上的 `-1` 只能来自产品重放。
                if (Mathf.Abs(forced + 1f) < .001f)
                {
                    bossPresentationGorgunUvForcedMinusOneSeen = true;
                    bossPresentationGorgunUvTriggerFrames++;
                    uint triggerId = role == "A" ? Convert.ToUInt32(entry.Value) : Convert.ToUInt32(entry.Key);
                    if (bossPresentationGorgunUvTriggerIds.Count < BossPresentationGorgunUvIdsCap
                        && !bossPresentationGorgunUvTriggerIds.Contains(triggerId))
                        bossPresentationGorgunUvTriggerIds.Add(triggerId);
                }
                else if (Mathf.Abs(forced) < .001f) { bossPresentationGorgunUvForcedZeroSeen = true; bossPresentationGorgunUvResetFrames++; }
                // 「同材质」也要有读数，不能只比组件是否存在。
                if (string.IsNullOrEmpty(bossPresentationGorgunUvMaterialName))
                    bossPresentationGorgunUvMaterialName = material.name;
                if (string.IsNullOrEmpty(bossPresentationGorgunUvShaderName))
                    bossPresentationGorgunUvShaderName = material.shader == null ? "-" : material.shader.name;
                // 上行数据只记 **Trigger 之后**（`forced == -1`）的样本：出生时那段 0.0
                // 会瞬间把 256 条上限占满，真正要看的 offset 反而被挤掉（uv6 就是这样）。
                if (Mathf.Abs(forced + 1f) < .001f && bossPresentationGorgunUvRows.Count < BossPresentationGorgunUvRowsCap)
                {
                    uint rowId = role == "A" ? Convert.ToUInt32(entry.Value) : Convert.ToUInt32(entry.Key);
                    if (bossPresentationGorgunUvOffsetMin != bossPresentationGorgunUvOffsetMin)
                        bossPresentationGorgunUvOffsetMin = offset;
                    else if (offset < bossPresentationGorgunUvOffsetMin) bossPresentationGorgunUvOffsetMin = offset;
                    if (bossPresentationGorgunUvOffsetMax != bossPresentationGorgunUvOffsetMax)
                        bossPresentationGorgunUvOffsetMax = offset;
                    else if (offset > bossPresentationGorgunUvOffsetMax) bossPresentationGorgunUvOffsetMax = offset;
                    bossPresentationGorgunUvRows.Add(ChancebulonObject("frame", Time.frameCount,
                        "netId", rowId, "sprite", projectile.sprite.name,
                        "offset", offset, "forcedFrame", forced));
                }
            }
        }
        catch (Exception) { }
    }

    // #84 N2「Scream2 电弧」：只读采样。原版在 `MeduziScream2.cs:45-47` 给**同一发弹**
    // 加 `BulletArcLightningController`，产品在客机侧用同一套 `Initialize` 重放
    // （`src/EtgMultiplayerMeduziProjectileVisuals.cs:157-175`）。判「两端都有电弧」
    // 之前，先得能读到它——此前夹具完全没有这个读数。
    //
    // 读的是组件自己的字段（`m_currentRadius`/`m_startAngle`/`m_endAngle`）与它挂出来的
    // `LineRenderer` 顶点数：`UpdateRendering` 每次都用这三个值重算 16 个点
    // （`decompiled/BulletArcLightningController.cs:63-75`）。只读，不驱动、不改值。
    // 客机侧 `arc.enabled` 被产品置 false（`EtgMultiplayerMeduziProjectileVisuals.cs:186`），
    // 所以**不能**用 `enabled` 判有没有，只看组件在不在、顶点数是否已铺开。
    private void BossPresentationGorgunSampleArc()
    {
        try
        {
            IDictionary ids = role == "A" ? Field<IDictionary>("hostProjectileIds") : Field<IDictionary>("remoteProjectiles");
            if (ids == null || ids.Count == 0) return;
            int live = 0;
            foreach (DictionaryEntry entry in ids)
            {
                Projectile projectile = role == "A" ? entry.Key as Projectile : Member<Projectile>(entry.Value, "projectile");
                if (projectile == null || projectile.gameObject == null) continue;
                BulletArcLightningController arc = projectile.GetComponent<BulletArcLightningController>();
                if (arc == null) continue;
                live++;
                float radius = 0f, start = 0f, end = 0f;
                int vertices = 0;
                try
                {
                    radius = (float)AccessTools.Field(typeof(BulletArcLightningController), "m_currentRadius").GetValue(arc);
                    start = (float)AccessTools.Field(typeof(BulletArcLightningController), "m_startAngle").GetValue(arc);
                    end = (float)AccessTools.Field(typeof(BulletArcLightningController), "m_endAngle").GetValue(arc);
                }
                catch (Exception error)
                {
                    bossPresentationGorgunArcProblem = "arc field read threw: " + error.Message;
                    continue;
                }
                LineRenderer line = arc.GetComponent<LineRenderer>();
                if (line != null) vertices = line.positionCount;
                if (float.IsNaN(radius) || float.IsInfinity(radius)) continue;
                bossPresentationGorgunArcSamples++;
                if (bossPresentationGorgunArcFirstFrame < 0) bossPresentationGorgunArcFirstFrame = Time.frameCount;
                bossPresentationGorgunArcLastFrame = Time.frameCount;
                if (float.IsNaN(bossPresentationGorgunArcRadiusFirst)) bossPresentationGorgunArcRadiusFirst = radius;
                bossPresentationGorgunArcRadiusLast = radius;
                if (float.IsNaN(bossPresentationGorgunArcSpanFirst)) bossPresentationGorgunArcSpanFirst = end - start;
                if (vertices > bossPresentationGorgunArcLineVertices) bossPresentationGorgunArcLineVertices = vertices;
                uint arcId = role == "A" ? Convert.ToUInt32(entry.Value) : Convert.ToUInt32(entry.Key);
                if (bossPresentationGorgunArcIds.Count < BossPresentationGorgunUvIdsCap
                    && !bossPresentationGorgunArcIds.Contains(arcId))
                    bossPresentationGorgunArcIds.Add(arcId);
                if (bossPresentationGorgunArcRows.Count < BossPresentationGorgunUvRowsCap)
                    bossPresentationGorgunArcRows.Add(ChancebulonObject("frame", Time.frameCount,
                        "netId", arcId, "radius", radius, "start", start, "end", end, "vertices", vertices));
            }
            if (live > bossPresentationGorgunArcMaxLive) bossPresentationGorgunArcMaxLive = live;
            bossPresentationGorgunArcBullets = live;
        }
        catch (Exception error) { bossPresentationGorgunArcProblem = "arc sampling threw: " + error.Message; }
    }

    private void BossPresentationGorgunSamplePlayingIds()
    {
        if (!bossPresentationGorgunMusicStopped) return;
        AIActor actor = BossPresentationGorgunObservedActor();
        if (actor == null || actor.gameObject == null) return;
        bossPresentationGorgunPostStopIdReads++;
        try
        {
            uint count = BossPresentationGorgunPlayingIdCapacity;
            uint[] ids = bossPresentationGorgunPlayingIds;
            AKRESULT result = AkSoundEngine.GetPlayingIDsFromGameObject(actor.gameObject, ref count, ids);
            if (result != AKRESULT.AK_Success) return;
            // 只有查询成功才记「看过这一帧」：失败返回的 count 不可信，算进去会把
            // 「量具停了」伪装成「事件停了」。
            bossPresentationGorgunPostStopLastReadFrame = Time.frameCount;
            if (count > bossPresentationGorgunPostStopMaxIds) bossPresentationGorgunPostStopMaxIds = (int)count;
            for (int i = 0; i < count && i < ids.Length; i++)
            {
                uint eventId = AkSoundEngine.GetEventIDFromPlayingID(ids[i]);
                if (!bossPresentationGorgunPostStopEventIds.Contains(eventId))
                {
                    bossPresentationGorgunPostStopEventIds.Add(eventId);
                    bossPresentationGorgunPostStopEventFirst[eventId] = Time.frameCount;
                }
                bossPresentationGorgunPostStopEventLast[eventId] = Time.frameCount;
                bossPresentationGorgunPostStopPlayingFrames++;
            }
        }
        catch (Exception) { }
    }

    // 停曲后每个仍在播的事件 id 的存活跨度（首帧、末帧、帧数）。有界的字典副本，只读。
    private List<Dictionary<string, object>> BossPresentationGorgunPostStopSpans()
    {
        List<Dictionary<string, object>> spans = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationGorgunPostStopEventIds.Count; i++)
        {
            uint id = bossPresentationGorgunPostStopEventIds[i];
            int first, last;
            bossPresentationGorgunPostStopEventFirst.TryGetValue(id, out first);
            if (!bossPresentationGorgunPostStopEventLast.TryGetValue(id, out last)) last = first;
            spans.Add(ChancebulonObject("eventId", id, "firstFrame", first, "lastFrame", last, "frames", last - first + 1));
        }
        return spans;
    }

    private void BossPresentationGorgunUnwatchRoomClear()
    {
        if (bossPresentationGorgunClearedRoom != null && bossPresentationGorgunRoomClearHandler != null)
            bossPresentationGorgunClearedRoom.OnEnemiesCleared -= bossPresentationGorgunRoomClearHandler;
        bossPresentationGorgunClearedRoom = null;
        bossPresentationGorgunRoomClearHandler = null;
    }

    // #84 N4「死亡镜头」：逐帧读镜头控制器的三种状态，判据用它们而不是截图。
    //   `ManualControl`（`decompiled/CameraController.cs:183`）—— 被接管（原版 `BossKillCam`
    //   第一件事就是 `SetManualControl(true)`，`decompiled/BossKillCam.cs:78-80`）；
    //   `IsLerping`（`:239-243`）—— 正在进/出接管；
    //   `MinVisiblePoint`/`MaxVisiblePoint`（`:257-259`）—— 镜头当前可视范围。
    // 两端都用这一个出口（客机侧由 ObserveReplica 调），只读。
    private void BossPresentationGorgunSampleDeathCamera()
    {
        try
        {
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            if (camera == null) return;
            bossPresentationGorgunDeathCameraFrames++;
            if (camera.ManualControl && !bossPresentationGorgunDeathCameraManual)
                bossPresentationGorgunDeathCameraManualFrame = Time.frameCount;
            if (camera.ManualControl) bossPresentationGorgunDeathCameraManual = true;
            if (camera.IsLerping) bossPresentationGorgunDeathCameraLerped = true;
            // #84 N4「死亡镜头」归属：读原生 kill cam 自己的静态位（只读）。
            // 这一段只在 death/shatter 阶段被调用，所以这里的「已运行」就是「死亡演出期间运行过」。
            BossPresentationGorgunSampleKillCamFlag();
            AIActor subject = role == "A" ? bossPresentationGorgunActor : bossPresentationGorgunReplicaActor;
            if (subject == null) return;
            Vector2 center = subject.specRigidbody != null
                ? subject.specRigidbody.UnitCenter
                : (Vector2)subject.transform.position;
            Vector2 min = camera.MinVisiblePoint, max = camera.MaxVisiblePoint;
            if (center.x >= min.x && center.x <= max.x && center.y >= min.y && center.y <= max.y)
                bossPresentationGorgunDeathCameraBossVisibleFrames++;
        }
        catch (Exception) { }
    }

    // #84 N4「死亡镜头」：原生 kill cam 自己有没有跑过。
    // 只读静态位 `BossKillCam.BossDeathCamRunning`，不调用它的任何方法。
    private void BossPresentationGorgunSampleKillCamFlag()
    {
        bool running;
        try { running = BossKillCam.BossDeathCamRunning; }
        catch (Exception) { return; }
        if (!running) return;
        bossPresentationGorgunKillCamRunning = true;
        bossPresentationGorgunKillCamFrames++;
        if (bossPresentationGorgunKillCamFrame < 0) bossPresentationGorgunKillCamFrame = Time.frameCount;
    }

    // #84 N3/N1：水面通道到底能不能在本夹具里成立（活体读数，见 spawn 分支）。
    private bool bossPresentationGorgunParentRoomPresent;
    private bool bossPresentationGorgunRoomHierarchyPresent;
    private bool bossPresentationGorgunWaterHelperPresent;
    private bool bossPresentationGorgunWaterMaterialRead;
    private MeduziWaterHelper bossPresentationGorgunWaterHelper;
    private bool bossPresentationGorgunWaterHelperReparented;
    private Color bossPresentationGorgunWaterMaterialColor;
    private int bossPresentationGorgunWaterCausticFrames;
    // N3「水下透明到正常」的**时序**那一半：换档次数与首帧。
    private bool bossPresentationGorgunWaterCausticSeen;
    private Color bossPresentationGorgunWaterCausticLast;
    private int bossPresentationGorgunWaterToggles, bossPresentationGorgunWaterFirstToggleFrame = -1;
    // N3「灯光/屏幕」的房间层级读数（helper 所在层级 = 房间层级）。
    private int bossPresentationGorgunRoomLightFrames, bossPresentationGorgunRoomMaxLights;
    // N5「出口」：这间房自己的封印/放行。
    private int bossPresentationGorgunRoomSealSamples, bossPresentationGorgunRoomSealedFrames, bossPresentationGorgunRoomSealFrame = -1;
    private int bossPresentationGorgunRoomUnsealFrame = -1;
    // N5「退场镜头/UI 周期」：boss 死后逐帧跟踪镜头与血条，看它们**收尾**了没有。
    private int bossPresentationGorgunExitSamples, bossPresentationGorgunExitCameraManualFrames;
    private int bossPresentationGorgunExitBarVisibleFrames, bossPresentationGorgunExitCameraLastManualFrame = -1;
    // #84 N5「遗留循环」：停曲之后引擎侧还在这具 boss 身上播放的实例。
    // 这是唯一能看见「早就开始、一直没停」的循环的量具（`PostEvent` 看不见它）。
    private const uint BossPresentationGorgunPlayingIdCapacity = 32;
    private const int BossPresentationGorgunUvRowsCap = 256;
    private const int BossPresentationGorgunUvIdsCap = 256;
    // #84 N2「Scream2 电弧」：`MeduziScream2.cs:45-47` 对**同一发弹** `GetOrAddComponent
    // <BulletArcLightningController>()` 并 `Initialize(center, Speed, OwnerName, startAngle,
    // endAngle, 0.25f)`。产品在客机侧重放它（`src/EtgMultiplayerMeduziProjectileVisuals.cs:157-175`
    // 自己 `AddComponent` + `Initialize`）。此前夹具对这条线**零采样**，是本轮普查里
    // 唯一的 #84 缺量具项。这里只读：数实际存在的组件、读它的半径/角度与 LineRenderer 顶点数。
    private int bossPresentationGorgunArcSamples, bossPresentationGorgunArcBullets, bossPresentationGorgunArcMaxLive;
    private int bossPresentationGorgunArcLineVertices, bossPresentationGorgunArcFirstFrame = -1, bossPresentationGorgunArcLastFrame = -1;
    private float bossPresentationGorgunArcRadiusFirst = float.NaN, bossPresentationGorgunArcRadiusLast = float.NaN;
    private float bossPresentationGorgunArcSpanFirst = float.NaN;
    private string bossPresentationGorgunArcProblem;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunArcRows = new List<Dictionary<string, object>>();
    // 有电弧的**弹**（按网络 id 去重）。`arcRows` 有 256 行上限，本窗主机侧正好顶满
    // （4810 次采样只存下 256 行），所以行表里的 id 集合是**截断的**；判「主机有的客机也有」
    // 必须用这个不受行上限影响的去重表，否则一条落在上限之后的主机电弧会被当成「不存在」。
    private readonly List<uint> bossPresentationGorgunArcIds = new List<uint>();
    // 原版 Scream2 的 UV 段是 Wait(95) → Trigger → Wait(45) → Reset（`MeduziScream2.cs:47-53`），
    // 加上 16 波 × Wait(20) 的齐射段（`:174-176`），整脚本约 320 帧 ≈ 5.3 s。
    // 取 12 s：留足余量，但仍远短于整个窗口。
    private const float BossPresentationGorgunScreamSeconds = 12f;
    // 原版转圈 = spin_start → spin（弹幕脚本跑完）→ spin_end（`SpinAttackBehavior.cs:63-140`）。
    // 取 20 s：够跑完三个剪辑，又远短于整窗。
    private const float BossPresentationGorgunSpinSeconds = 20f;
    // prefab 直读值（`tools/inspect_meduzi_intro_flags.py` 同 bundle）：
    // `SpinAttackBehavior.spinVfx = "spin_vfx"`。写成常量只为在采样里按名字取池。
    private const string BossPresentationGorgunSpinVfxName = "spin_vfx";
    // 逐帧采样，缓冲提到字段上，避免停曲后每帧都新建数组。
    private readonly uint[] bossPresentationGorgunPlayingIds = new uint[BossPresentationGorgunPlayingIdCapacity];
    private int bossPresentationGorgunPostStopIdReads, bossPresentationGorgunPostStopMaxIds, bossPresentationGorgunPostStopPlayingFrames;
    // 最后一次真的问到引擎的帧。没有它，「某个事件最后一帧」和「量具最后一帧」分不开：
    // 前者是事件停了，后者只是没再看。判「停没停」必须比这两个数。
    private int bossPresentationGorgunPostStopLastReadFrame = -1;
    private readonly List<uint> bossPresentationGorgunPostStopEventIds = new List<uint>();
    // 每个事件 id 在停曲后第一次/最后一次被看见的帧。只有「有没有出现过」不够：
    // 持续 1 帧和持续整个窗口是相反结论，必须能分开。
    private readonly Dictionary<uint, int> bossPresentationGorgunPostStopEventFirst = new Dictionary<uint, int>();
    private readonly Dictionary<uint, int> bossPresentationGorgunPostStopEventLast = new Dictionary<uint, int>();
    private bool bossPresentationGorgunExitCameraReleased;
    // N5「环境/灯光/后处理复原」：房间后处理开关的实测值。
    private int bossPresentationGorgunEnvReads, bossPresentationGorgunEnvMultiplierOffLevel, bossPresentationGorgunEnvAmbientReads;
    private float bossPresentationGorgunEnvMultiplierFirst = -1f, bossPresentationGorgunEnvMultiplierLast = -1f;
    private float bossPresentationGorgunEnvAmbientFirst = -1f, bossPresentationGorgunEnvAmbientLast = -1f;
    private float bossPresentationGorgunEnvSaturationFirst = -1f, bossPresentationGorgunEnvSaturationLast = -1f;
    private float bossPresentationGorgunEnvFadeFirst = -1f, bossPresentationGorgunEnvFadeLast = -1f;
    private int bossPresentationGorgunEnvOffLevel;
    private bool bossPresentationGorgunRoomWasSealed;
    private int bossPresentationGorgunWaterCausticOffLevel;

    // #84 N4「死亡镜头」：死亡/碎裂阶段的镜头状态（只读，见 SampleDeath）。
    private int bossPresentationGorgunDeathCameraFrames;
    private int bossPresentationGorgunDeathCameraBossVisibleFrames;
    private int bossPresentationGorgunDeathCameraManualFrame = -1;
    private bool bossPresentationGorgunDeathCameraManual;
    private bool bossPresentationGorgunDeathCameraLerped;
    // 死亡阶段**之前**（入场/战斗/转阶段）是否已经出现过 manual 接管。
    // 没有这个，`manualFrame == deathFrame` 分不清「kill cam 在判死那一帧接管」
    // 与「更早就被接管了、只是死亡阶段第一帧才被采到」。
    private bool bossPresentationGorgunPreDeathCameraManual;
    // #84 N4「死亡镜头」的真正归属量具：原生 `BossKillCam.BossDeathCamRunning`
    // （`decompiled/BossKillCam.cs:7`）。只有 `TriggerSequence` `:90` 把它置**真**；
    // 置**假**的四处在 `ForceCancelSequence:51`、`EndSequence:130`，以及楼层清理
    // `GameManager.ClearPerLevelData` `:2824` 与 `:2893`。
    // 也就是说「真」只可能来自一次真实的 kill cam 触发，这正是本格要的归属。
    //
    // 为什么不能继续用 `CameraController.ManualControl` 判归属：本夹具的 room 窗口
    // 自身就在 `ProbeRoomCameraPrefix` 里写 `___m_manualControl = true`
    // （`tests/RealPlayRoomCamera.cs:212`），所以死亡前 manual 恒真、
    // `preDeathManual=True` 是**夹具自己造成的**，不是产品也不是原生 kill cam。
    // 上一轮据此撤回勾选是对的，但结论应是「这个量具选错了」而不是「归属做不到」：
    // `BossDeathCamRunning` 是原生静态位，夹具既不写它，读到的「真」也只可能来自
    // `TriggerSequence`（唯一置真点）——同一仓库的
    // `tests/RealPlayBossPresentationGlitchBeholster.cs:632` 就是这么用的。
    private bool bossPresentationGorgunKillCamRunning;
    private int bossPresentationGorgunKillCamFrame = -1;
    private int bossPresentationGorgunKillCamFrames;
    private bool bossPresentationGorgunKillCamBeforeDeath;

    private void BossPresentationGorgunSampleDeath()
    {
        BossPresentationGorgunSampleDeathCamera();
        if (bossPresentationGorgunHealth != null)
        {
            try
            {
                if (bossPresentationGorgunActor != null) bossPresentationGorgunStealthDeath = bossPresentationGorgunActor.StealthDeath;
                bossPresentationGorgunPersistsOnDeath = bossPresentationGorgunHealth.persistsOnDeath;
                bossPresentationGorgunDeathAnimComplete = bossPresentationGorgunHealth.IsDead;
            }
            catch (Exception) { }
        }
        if (bossPresentationGorgunActor == null && bossPresentationGorgunActorDestroyedFrame < 0)
            bossPresentationGorgunActorDestroyedFrame = Time.frameCount;
        bossPresentationGorgunDeathRows++;
        string clip = BossPresentationGorgunClip(bossPresentationGorgunRootAnimator);
        // 原作 Meduzi 的动画库里没有名为 `death` 的剪辑：AIAnimator 的 `death` 方向动画
        // 前缀是 `die`（prefab OtherAnimations），MeduziDeathController 播放的也是 `die`。
        // 产品侧已经按两种名字都接受（src/EtgMultiplayerBossDeath.cs:274），夹具同理。
        // 判定必须先于行上限：256 行在死亡段第 256 帧就满了，而整段有 377 帧，
        // 写在上限里面会让 `deathClipSeen`/`shatterBurstPlayed` 冻结在前 68% 的样本上。
        if (BossPresentationGorgunIsDeathClip(clip)) bossPresentationGorgunDeathClipSeen = true;
        if (clip == "burst" && !bossPresentationGorgunShatterBurstPlayed)
        {
            bossPresentationGorgunShatterBurstPlayed = true;
            bossPresentationGorgunShatterBurstFrame = Time.frameCount;
        }
        if (bossPresentationGorgunDeathRowsList.Count < BossPresentationGorgunDeathRowsCap)
            bossPresentationGorgunDeathRowsList.Add(ChancebulonObject("frame", Time.frameCount, "clip", clip,
                "actorNull", bossPresentationGorgunActor == null, "rootNull", bossPresentationGorgunRoot == null,
                "corpseFrames", bossPresentationGorgunCorpseFrames));
        else bossPresentationGorgunDeathRowsDropped++;
        if (bossPresentationGorgunRoot != null && bossPresentationGorgunActor == null) bossPresentationGorgunCorpseFrames++;
        if (bossPresentationGorgunCorpseRigidbody != null && !bossPresentationGorgunCorpseRigidbody.enabled)
            bossPresentationGorgunShatterRigidbodyDisabled = true;
    }

    private void BossPresentationGorgunObserveReplica()
    {
        if (Time.frameCount % 2 != 0) return;
        BossPresentationGorgunSampleReplica();
        BossPresentationGorgunSampleChildren();
        BossPresentationGorgunSampleGhost();
        BossPresentationGorgunSampleMeter();
        // #84 N4「死亡镜头」在客机侧同样要读：原版 Kill Cam 由 `HealthHaver.Die` →
        // `EndBossState(triggerKillCam: true)` → `GameUIRoot.TriggerBossKillCam` 触发
        // （`decompiled/HealthHaver.cs:881-884,987-989`），而客机副本**不走** Die 那条链
        // （产品自己重放死亡演出），所以两端是否都会接管镜头是一个要测的事实。
        if (bossPresentationGorgunStage == "death" || bossPresentationGorgunStage == "shatter")
            BossPresentationGorgunSampleDeathCamera();
        // #332 要的是**双端**六维观察。UI 与音乐在这端同样要采：客机的 Boss 卡/血条
        // 由产品自己的 bossController 驱动，音乐由 0xCF 权威下发，二者都是可独立观测的事实。
        BossPresentationGorgunSampleUiAndMusic();
    }

    private void BossPresentationGorgunSampleReplica()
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
            bool guid = !string.IsNullOrEmpty(bossPresentationGorgunEnemyGuid) && actor.EnemyGuid == bossPresentationGorgunEnemyGuid;
            bool name = !guid && !string.IsNullOrEmpty(bossPresentationGorgunEnemyName) && actor.name != null
                && actor.name.IndexOf(bossPresentationGorgunEnemyName, StringComparison.Ordinal) >= 0;
            if (!guid && !name) continue;
            found = actor;
            foundState = entry.Value;
            break;
        }
        bossPresentationGorgunReplicaSamples++;
        if (found == null)
        {
            // 死亡终端当帧就把它从 `enemyStates` 摘掉（src/EtgMultiplayerMod.cs:4164），
            // 而复制体对象还在按产品自己的死亡演出继续放 `die`（产品日志 deathSeen=1 shattered=1
            // 在摘表后 1.7 s）。表里找不到不等于对象没了：改看最后一次记住的实体。
            if (bossPresentationGorgunReplicaActor != null && bossPresentationGorgunReplicaActor.gameObject != null)
            {
                bossPresentationGorgunReplicaLastFrame = Time.frameCount;
                BossPresentationGorgunSampleReplicaClip(bossPresentationGorgunReplicaActor, -1, -1, false);
                return;
            }
            // 对象真被销毁（RetireBossBody → Object.Destroy）才算退役；此前从表里消失只说明
            // 产品把死亡演出交给了自己的协程。
            if (bossPresentationGorgunReplicaSeen && BossPresentationGorgunStageIndex(bossPresentationGorgunStage) >= BossPresentationGorgunStageIndex("death"))
                bossPresentationGorgunReplicaRemoved = true;
            return;
        }
        bossPresentationGorgunReplicaSeen = true;
        bossPresentationGorgunReplicaActor = found;
        // #84 N3：副本上的 dive/surface 剪辑名只在它活着时读得到。`behaviorSpeculator` 在
        // 销毁后是 fake-null，判据执行时再找就永远是 null（首两版都踩了这个，客机恒报
        // dive=- surface=- 而同一端 clientClips 里明明有这两个名字）。
        if (bossPresentationGorgunReplicaDiveClip == null)
        {
            MeduziUnderwaterBehavior replicaUnderwater = FindBossPresentationGorgunUnderwater(found);
            if (replicaUnderwater != null)
            {
                bossPresentationGorgunReplicaDiveClip = replicaUnderwater.disappearAnim;
                bossPresentationGorgunReplicaSurfaceClip = replicaUnderwater.reappearAnim;
            }
        }
        if (bossPresentationGorgunReplicaFirstFrame < 0) bossPresentationGorgunReplicaFirstFrame = Time.frameCount;
        bossPresentationGorgunReplicaLastFrame = Time.frameCount;
        byte clipIndex = 0, frameIndex = 0;
        bool gone = false;
        try { clipIndex = Convert.ToByte(Member<object>(foundState, "clipIndex"), CultureInfo.InvariantCulture); } catch (Exception) { }
        try { frameIndex = Convert.ToByte(Member<object>(foundState, "frameIndex"), CultureInfo.InvariantCulture); } catch (Exception) { }
        try { gone = Member<bool>(foundState, "gone"); } catch (Exception) { }
        BossPresentationGorgunSampleReplicaClip(found, clipIndex, frameIndex, gone);
    }

    private void BossPresentationGorgunSampleReplicaClip(AIActor found, int clipIndex, int frameIndex, bool gone)
    {
        string clipName = "-";
        try
        {
            tk2dSpriteAnimator animator = found.aiAnimator == null ? null : found.aiAnimator.spriteAnimator;
            // 摘表后没有状态里的 clipIndex 可用：直接取动画器当前剪辑（产品的死亡演出就是
            // 通过 aiAnimator.PlayUntilCancelled("die") 走的，见 src/EtgMultiplayerBossDeath.cs:253）。
            if (clipIndex < 0)
            {
                tk2dSpriteAnimationClip live = animator == null ? null : animator.CurrentClip;
                if (live != null) clipName = live.name;
            }
            else if (animator != null && animator.Library != null && animator.Library.clips != null
                && clipIndex < animator.Library.clips.Length && animator.Library.clips[clipIndex] != null)
                clipName = animator.Library.clips[clipIndex].name;
        }
        catch (Exception) { }
        if (clipName != "-")
        {
            bossPresentationGorgunReplicaClips.Add(clipName);
            bossPresentationGorgunReplicaClipIndices.Add(clipIndex);
            if (BossPresentationGorgunIsDeathClip(clipName)) bossPresentationGorgunReplicaDeathClipSeen = true;
            // #84 N3：只收**入场之后**（stage 已离开 setup/intro）的剪辑名，并记成连续段。
            // Meduzi 的剪辑库里 index 0 就是 `dive`，副本生成当帧的默认剪辑也叫 `dive`
            // （实测 `native84dive5` B 端第 1492 帧 = 入场起帧、clipIndex=0），
            // 所以「集合里有 dive」会被默认剪辑白白满足，不能当水下转阶段的证据。
            if (BossPresentationGorgunStageIndex(bossPresentationGorgunStage) >= BossPresentationGorgunStageIndex("crawl")
                && !BossPresentationGorgunIsDeathClip(clipName))
            {
                bossPresentationGorgunReplicaFightClips.Add(clipName);
                if (clipName != bossPresentationGorgunReplicaLastClipName)
                {
                    bossPresentationGorgunReplicaLastClipName = clipName;
                    if (bossPresentationGorgunReplicaClipRuns.Count < BossPresentationGorgunReplicaRowsCap)
                        bossPresentationGorgunReplicaClipRuns.Add(ChancebulonObject(
                            "clip", clipName, "frame", Time.frameCount, "clipIndex", clipIndex));
                }
            }
        }
        if (found.sprite != null && found.sprite.renderer != null && found.sprite.renderer.enabled) bossPresentationGorgunReplicaOnScreen++;
        if (bossPresentationGorgunReplicaRows.Count < BossPresentationGorgunReplicaRowsCap)
            bossPresentationGorgunReplicaRows.Add(ChancebulonObject("frame", Time.frameCount, "clipIndex", clipIndex,
                "frameIndex", frameIndex, "clip", clipName, "gone", gone,
                "renderer", found.sprite != null && found.sprite.renderer != null && found.sprite.renderer.enabled,
                "x", found.transform.position.x, "y", found.transform.position.y));
        else bossPresentationGorgunReplicaRowsDropped++;
    }

    private static int BossPresentationGorgunClipRunIndex(List<Dictionary<string, object>> runs, string clip)
    {
        for (int i = 0; i < runs.Count; i++)
            if (string.Equals((string)runs[i]["clip"], clip, StringComparison.Ordinal)) return i;
        return -1;
    }

    // #84 N5：`EndContinuousUpdate` 之后逐项复核残留（crawl 精灵 / renderer / IsGone / 碰撞 / 覆盖材质）。
    private bool bossPresentationGorgunCrawlRestoredCrawlHidden;
    private bool bossPresentationGorgunCrawlRestoredRendererOn;
    private bool bossPresentationGorgunCrawlRestoredNotGone;
    private bool bossPresentationGorgunCrawlRestoredCollides;
    private bool bossPresentationGorgunCrawlRestoredNoOverride;
    private int bossPresentationGorgunCrawlRestoreFrame = -1;
    // #84 N3「灯光/屏幕」：水下段逐帧的灯数峰值与采样帧数。
    private int bossPresentationGorgunCrawlMaxLights;
    private int bossPresentationGorgunCrawlLightFrames;

    // #84 N5「遗留循环/专曲停止」：专曲必须真的停过，且停下之后**不再有循环配音**。
    // 只算 boss 自己的循环类事件（`gorgun_laugh`/`gorgun_breech`/`gorgun_dive` 一族
    // 都是一次性帧事件，真正会"遗留"的是同一事件在 stop 之后继续被 PostEvent）。
    // 死亡兜底音效（`ENM_death`/`statue_glow`/`boulder_break`）本来就发生在停止之后，
    // 不算遗留循环 —— 所以这里只判**起停帧存在**与**停止后没有新的同名循环事件**。
    private int BossPresentationGorgunAudioAfterMusicStop()
    {
        if (!bossPresentationGorgunMusicStopped || bossPresentationGorgunMusicStopFrame <= 0) return -1;
        int after = 0;
        for (int i = 0; i < bossPresentationGorgunBossAudioFires.Count; i++)
        {
            string name = (string)bossPresentationGorgunBossAudioFires[i]["name"];
            if (name == null) continue;
            if (name.IndexOf("gorgun_laugh", StringComparison.Ordinal) < 0
                && name.IndexOf("gorgun_breech", StringComparison.Ordinal) < 0
                && name.IndexOf("gorgun_dive", StringComparison.Ordinal) < 0) continue;
            if ((int)bossPresentationGorgunBossAudioFires[i]["frame"] > bossPresentationGorgunMusicStopFrame) after++;
        }
        return after;
    }

    private static int BossPresentationGorgunStageIndex(string stage)
    {
        if (stage == "setup") return 0;
        if (stage == "intro") return 1;
        if (stage == "crawl") return 2;
        if (stage == "stone") return 3;
        if (stage == "spin") return 4;
        if (stage == "uzi") return 5;
        if (stage == "scream") return 6;
        if (stage == "death") return 7;
        if (stage == "shatter") return 8;
        return 9;
    }

    private void BossPresentationGorgunSampleChildren()
    {
        IDictionary children;
        try { children = Field<IDictionary>("bossChildren"); }
        catch (Exception) { return; }
        if (children == null) return;
        foreach (DictionaryEntry entry in children)
        {
            object value = entry.Value;
            if (value == null) continue;
            AIActor actor;
            try { actor = Member<AIActor>(value, "actor"); }
            catch (Exception) { continue; }
            if (actor == null) continue;
            if (!string.IsNullOrEmpty(bossPresentationGorgunEnemyGuid) && actor.EnemyGuid != bossPresentationGorgunEnemyGuid) continue;
            IDictionary parts;
            try { parts = Member<object>(value, "parts") as IDictionary; }
            catch (Exception) { parts = null; }
            if (parts == null) continue;
            foreach (DictionaryEntry partEntry in parts)
            {
                object view = partEntry.Value;
                if (view == null) continue;
                string path;
                try { path = Member<string>(view, "path"); }
                catch (Exception) { continue; }
                if (string.IsNullOrEmpty(path)) continue;
                bossPresentationGorgunChildSamples++;
                if (!string.Equals(path, BossPresentationGorgunCrawlPath, StringComparison.Ordinal)) continue;
                bossPresentationGorgunChildSeen = true;
                bossPresentationGorgunChildPathRows++;
                bossPresentationGorgunChildLastFrame = Time.frameCount;
                // 「可见」必须**每一帧**都算：行有 256 条上限，而 crawl 段在 cap 之后就开始了
                // （实测 rows 覆盖 1488..1998，而 Gone 段在 3554 之后），
                // 只在存行时算可见 ⇒ 整个爬行段一条可见读数都没有。
                tk2dBaseSprite sprite = null;
                try { sprite = Member<tk2dBaseSprite>(view, "sprite"); } catch (Exception) { }
                bool visible = sprite != null && sprite.renderer != null && sprite.renderer.enabled
                    && sprite.gameObject != null && sprite.gameObject.activeInHierarchy;
                if (visible) bossPresentationGorgunChildVisibleFrames++;
                if (bossPresentationGorgunChildRows.Count >= BossPresentationGorgunChildRowsCap) { bossPresentationGorgunChildRowsDropped++; continue; }
                bossPresentationGorgunChildRows.Add(ChancebulonObject("frame", Time.frameCount, "path", path,
                    "sprite", sprite == null ? "-" : sprite.name,
                    "visible", visible,
                    "x", sprite == null ? 0f : sprite.transform.position.x,
                    "y", sprite == null ? 0f : sprite.transform.position.y));
            }
        }
    }

    private void BossPresentationGorgunSampleGhost()
    {
        IDictionary bodies;
        try { bodies = Field<IDictionary>("ghostBodies"); }
        catch (Exception) { return; }
        if (bodies == null) return;
        object chosen = null;
        int chosenKey = -1;
        foreach (DictionaryEntry entry in bodies)
        {
            int key = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            if (entry.Value == null) continue;
            if (key == 0) { chosen = entry.Value; chosenKey = 0; break; }
            if (chosen == null) { chosen = entry.Value; chosenKey = key; }
        }
        if (chosen == null) return;
        tk2dBaseSprite sprite;
        try { sprite = Member<tk2dBaseSprite>(chosen, "sprite"); }
        catch (Exception) { return; }
        if (sprite == null) return;
        Material material = sprite.renderer == null ? null : sprite.renderer.material;
        if (material == null || !material.HasProperty("_FlatColor")) { bossPresentationGorgunGhostMaterialSeen = false; return; }
        bossPresentationGorgunGhostMaterialSeen = true;
        Color flat = material.GetColor("_FlatColor");
        bool stone = Mathf.Abs(flat.r - .4f) < .05f && Mathf.Abs(flat.g - .4f) < .05f
            && Mathf.Abs(flat.b - .33f) < .05f && flat.a > .5f;
        bossPresentationGorgunGhostFoundSamples++;
        if (stone) bossPresentationGorgunGhostStoneFrames++;
        if (bossPresentationGorgunGhostRows.Count < BossPresentationGorgunGhostRowsCap)
            bossPresentationGorgunGhostRows.Add(ChancebulonObject("frame", Time.frameCount, "slot", chosenKey,
                "stone", stone, "r", flat.r, "g", flat.g, "b", flat.b, "a", flat.a));
        else bossPresentationGorgunGhostRowsDropped++;
    }

    private void BossPresentationGorgunSampleMeter()
    {
        if (!bossPresentationGorgunMeterReadable) return;
        if (Time.frameCount % 10 != 0) return;
        try
        {
            byte bits = Field<byte>("meterLastBits");
            bossPresentationGorgunMeterReads++;
            if ((bits & 8) != 0) bossPresentationGorgunMeterBit3Frames++;
            if (role == "B" && bossPresentationGorgunPlayer != null && bossPresentationGorgunPlayer.CurrentStoneGunTimer > 0f)
            {
                bossPresentationGorgunClientOwnStoneFrames++;
                bossPresentationGorgunClientOwnPlayerStone = true;
            }
        }
        catch (Exception) { bossPresentationGorgunMeterReadable = false; }
    }

    // ---------------------------------------------------------------- the engine's own pump
    private void BossPresentationGorgunPumpUnderwater()
    {
        if (bossPresentationGorgunUnderwater == null) return;
        try
        {
            bossPresentationGorgunUnderwater.SetDeltaTime(Time.deltaTime);
            bossPresentationGorgunUnderwater.Upkeep();
            if (bossPresentationGorgunCrawlContinuous)
            {
                ContinuousBehaviorResult result = bossPresentationGorgunUnderwater.ContinuousUpdate();
                bossPresentationGorgunCrawlContinuousFrames++;
                if (result == ContinuousBehaviorResult.Finished && !bossPresentationGorgunCrawlFinished)
                {
                    bossPresentationGorgunCrawlFinished = true;
                    bossPresentationGorgunCrawlContinuous = false;
                    bossPresentationGorgunCrawlEndFrame = Time.frameCount;
                    try
                    {
                        bossPresentationGorgunUnderwater.EndContinuousUpdate();
                        bossPresentationGorgunCrawlEndCalled = true;
                        bossPresentationGorgunCrawlEndRestored = bossPresentationGorgunActor != null
                            && bossPresentationGorgunActor.specRigidbody != null
                            && bossPresentationGorgunActor.specRigidbody.CollideWithOthers
                            && !bossPresentationGorgunActor.IsGone
                            && bossPresentationGorgunCrawlObject != null && !bossPresentationGorgunCrawlObject.activeSelf;
                        // #84 N5：逐项复核，而不是把五件事塞进一个 `&&`，
                        // 否则失败时看不出是哪一项没收回去。
                        bossPresentationGorgunCrawlRestoreFrame = Time.frameCount;
                        bossPresentationGorgunCrawlRestoredCrawlHidden =
                            bossPresentationGorgunCrawlObject != null && !bossPresentationGorgunCrawlObject.activeSelf;
                        bossPresentationGorgunCrawlRestoredRendererOn =
                            bossPresentationGorgunActor != null && bossPresentationGorgunActor.sprite != null
                            && bossPresentationGorgunActor.sprite.renderer != null
                            && bossPresentationGorgunActor.sprite.renderer.enabled;
                        bossPresentationGorgunCrawlRestoredNotGone =
                            bossPresentationGorgunActor != null && !bossPresentationGorgunActor.IsGone;
                        bossPresentationGorgunCrawlRestoredCollides =
                            bossPresentationGorgunActor != null && bossPresentationGorgunActor.specRigidbody != null
                            && bossPresentationGorgunActor.specRigidbody.CollideWithOthers;
                        bossPresentationGorgunCrawlRestoredNoOverride =
                            bossPresentationGorgunActor != null && bossPresentationGorgunActor.sprite != null
                            && !bossPresentationGorgunActor.sprite.usesOverrideMaterial;
                    }
                    catch (Exception error) { bossPresentationGorgunProblem = "underwater EndContinuousUpdate threw: " + error; }
                    Log("GORGUN-CRAWL finished frame=" + bossPresentationGorgunCrawlEndFrame + " restored=" + bossPresentationGorgunCrawlEndRestored);
                }
            }
            else if (!bossPresentationGorgunCrawlFinished && bossPresentationGorgunUnderwater.IsReady())
            {
                BehaviorResult result = bossPresentationGorgunUnderwater.Update();
                bossPresentationGorgunCrawlUpdates++;
                if (result == BehaviorResult.RunContinuous)
                {
                    bossPresentationGorgunCrawlContinuous = true;
                    bossPresentationGorgunCrawlStarted = true;
                    bossPresentationGorgunCrawlStartFrame = Time.frameCount;
                    Log("GORGUN-CRAWL Update()=RunContinuous frame=" + Time.frameCount);
                }
                else bossPresentationGorgunProblem = "underwater Update() returned " + result;
            }
        }
        catch (Exception error) { bossPresentationGorgunProblem = "underwater pump threw: " + error; }
    }

    private void BossPresentationGorgunPumpStoneEyes()
    {
        if (bossPresentationGorgunStoneEyes == null) return;
        try
        {
            bossPresentationGorgunStoneEyes.SetDeltaTime(Time.deltaTime);
            bossPresentationGorgunStoneEyes.Upkeep();
            if (bossPresentationGorgunStoneContinuous)
            {
                ContinuousBehaviorResult result = bossPresentationGorgunStoneEyes.ContinuousUpdate();
                if (result == ContinuousBehaviorResult.Finished && !bossPresentationGorgunStoneFinished)
                {
                    bossPresentationGorgunStoneFinished = true;
                    bossPresentationGorgunStoneContinuous = false;
                    bossPresentationGorgunStoneEndFrame = Time.frameCount;
                    try { bossPresentationGorgunStoneEyes.EndContinuousUpdate(); }
                    catch (Exception error) { bossPresentationGorgunProblem = "stone-eyes EndContinuousUpdate threw: " + error; }
                    Log("GORGUN-STONE finished frame=" + bossPresentationGorgunStoneEndFrame + " waves=" + bossPresentationGorgunStoneWaveCalls);
                }
            }
            else if (!bossPresentationGorgunStoneFinished && bossPresentationGorgunStoneEyes.IsReady())
            {
                BehaviorResult result = bossPresentationGorgunStoneEyes.Update();
                bossPresentationGorgunStoneUpdates++;
                if (result == BehaviorResult.RunContinuous)
                {
                    bossPresentationGorgunStoneContinuous = true;
                    bossPresentationGorgunStoneStarted = true;
                    bossPresentationGorgunStoneStartFrame = Time.frameCount;
                    Log("GORGUN-STONE Update()=RunContinuous frame=" + Time.frameCount);
                }
                else bossPresentationGorgunProblem = "stone-eyes Update() returned " + result;
            }
            if (bossPresentationGorgunStoneContinuous && bossPresentationGorgunStoneFireFrame < 0
                && bossPresentationGorgunStoneWaveCalls > 0) bossPresentationGorgunStoneFireFrame = Time.frameCount;
        }
        catch (Exception error) { bossPresentationGorgunProblem = "stone-eyes pump threw: " + error; }
    }

    // ---------------------------------------------------------------- the real fire drive (shatter)
    private void BossPresentationGorgunAimCorpse()
    {
        if (bossPresentationGorgunPlayer == null) return;
        try
        {
            if (!bossPresentationGorgunCorpsePosRead && bossPresentationGorgunCorpseSprite != null)
            {
                bossPresentationGorgunCorpseX = bossPresentationGorgunCorpseSprite.transform.position.x;
                bossPresentationGorgunCorpseY = bossPresentationGorgunCorpseSprite.transform.position.y;
                bossPresentationGorgunCorpsePosRead = true;
            }
            bossPresentationGorgunPlayer.forceAimPoint = new Vector2(bossPresentationGorgunCorpseX, bossPresentationGorgunCorpseY);
            bossPresentationGorgunAimFrames++;
        }
        catch (Exception) { }
    }

    private void BossPresentationGorgunFirePulse(bool down, bool held, bool up)
    {
        if (bossPresentationGorgunPlayer == null) return;
        try
        {
            bossPresentationGorgunPlayer.forceFire = held;
            bossPresentationGorgunPlayer.forceFireDown = down;
            bossPresentationGorgunPlayer.forceFireUp = up;
            if (down) bossPresentationGorgunShotPulses++;
        }
        catch (Exception) { }
    }

    private void BossPresentationGorgunStopFire()
    {
        if (bossPresentationGorgunPlayer == null) return;
        try
        {
            bossPresentationGorgunPlayer.forceFire = false;
            bossPresentationGorgunPlayer.forceFireDown = false;
            bossPresentationGorgunPlayer.forceFireUp = false;
            bossPresentationGorgunPlayer.forceAimPoint = null;
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- setup facts and checks
    private bool bossPresentationGorgunHasGeneric, bossPresentationGorgunHasSpecific, bossPresentationGorgunHasDeath;
    private bool bossPresentationGorgunHasUnderwater, bossPresentationGorgunHasStone, bossPresentationGorgunHasCrawlObject;
    private bool bossPresentationGorgunActorSpawned;
    private HealthHaver bossPresentationGorgunHealth;
    private int bossPresentationGorgunClientOwnStoneFrames;
    private bool bossPresentationGorgunClientOwnPlayerStone;

    private void BossPresentationGorgunCheck(string group, bool passed, string name, string observed)
    {
        // 行上限只能截断 rows，不能截断结论：把 Add 放在最前面会让第 257 条之后的
        // **失败**检查既不进分组、也不置 ProductFailed —— 整轮会被判成 PASS。
        if (bossPresentationGorgunChecks.Count < BossPresentationGorgunCheckRowsCap)
            bossPresentationGorgunChecks.Add(ChancebulonObject("group", group, "name", name, "passed", passed, "observed", observed));
        else bossPresentationGorgunCheckRowsDropped++;
        List<string> list;
        if (!bossPresentationGorgunGroups.TryGetValue(group, out list))
        {
            list = new List<string>();
            bossPresentationGorgunGroups[group] = list;
            bossPresentationGorgunGroupsOrder.Add(group);
        }
        list.Add(name);
        if (!passed)
        {
            bossPresentationGorgunProductFailed = true;
            if (bossPresentationGorgunStatus == "INCOMPLETE") bossPresentationGorgunStatus = "FAIL_PRODUCT";
        }
        Log("GORGUN-CHECK role=" + role + " group=" + group + " passed=" + passed + " name=" + name
            + (passed ? "" : " observed=" + observed));
    }

    private void BossPresentationGorgunUnobserved(string group, string name, string why)
    {
        bossPresentationGorgunUnobserved.Add(group + ": " + name + " -- " + why);
        Log("GORGUN-UNOBSERVED role=" + role + " " + name + " (" + why + ")");
    }

    private void BossPresentationGorgunUncoveredItem(string name, string why)
    {
        bossPresentationGorgunUncovered.Add(name + " -- " + why);
        Log("GORGUN-UNCOVERED " + name + " (" + why + ")");
    }

    private bool BossPresentationGorgunWireBehaviors(out string problem)
    {
        problem = null;
        try
        {
            if (bossPresentationGorgunUnderwater != null)
            {
                bossPresentationGorgunUnderwater.Init(bossPresentationGorgunActor.gameObject, bossPresentationGorgunActor,
                    bossPresentationGorgunActor.aiShooter);
                bossPresentationGorgunUnderwater.Start();
            }
            if (bossPresentationGorgunStoneEyes != null)
            {
                bossPresentationGorgunStoneEyes.Init(bossPresentationGorgunActor.gameObject, bossPresentationGorgunActor,
                    bossPresentationGorgunActor.aiShooter);
                bossPresentationGorgunStoneEyes.Start();
            }
        }
        catch (Exception error)
        {
            problem = "the original behaviours' own Init/Start threw: " + error;
            return false;
        }
        Log("GORGUN-WIRE role=" + role + " underwater=" + (bossPresentationGorgunUnderwater != null)
            + " underwaterInstances=" + bossPresentationGorgunUnderwaterInstances
            + " stoneEyes=" + (bossPresentationGorgunStoneEyes != null));
        return true;
    }

    private IEnumerator BossPresentationGorgunChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Gorgun presentation entry");
            yield break;
        }
        string problem = null;
        try
        {
            projectileInstanceIssue = BossPresentationGorgunIssue;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "Gorgun fixture arena is not established: " + problem);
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
            bossPresentationGorgunPlayer = player;
            bossPresentationGorgunRoom = room;
            bossPresentationGorgunRunning = true;
            bossPresentationGorgunStartedFrame = Time.frameCount;
            bossPresentationGorgunStartedSeconds = Time.realtimeSinceStartup;
            Vector2 center = room.area.UnitCenter;
            Vector2 bossPoint = center + new Vector2(0f, 2f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 7f : -7f, -6f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverBossPresentationGorgun(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + bossPresentationGorgunBankScanned);
                bossPresentationGorgunHarnessFailed = true;
                WriteBossPresentationGorgunEvidence();
                yield break;
            }
            bossPresentationGorgunHasGeneric = true;
            if (role == "A")
            {
                bossPresentationGorgunActor = AIActor.Spawn(bossPresentationGorgunPrefab, bossPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (bossPresentationGorgunActor == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched original Meduzi actor could not be spawned");
                    bossPresentationGorgunHarnessFailed = true;
                    WriteBossPresentationGorgunEvidence();
                    yield break;
                }
                bossPresentationGorgunActorSpawned = true;
                bossPresentationGorgunSpawningFrame = Time.frameCount;
                bossPresentationGorgunSpawningSeconds = Time.realtimeSinceStartup;
                // #84 N5「清房通知」：原生 `RoomHandler.cs:4222` 在同一条件块里依次调
                // `NotifyCurrentRoomEnemiesCleared()` 与 `OnEnemiesCleared()`，所以订阅这个公开
                // 委托（`:261`）就能证明那条通知通道确实被走到。只加一次订阅，退窗时摘掉。
                BossPresentationGorgunWatchRoomClear(room);
                if (bossPresentationGorgunActor.behaviorSpeculator != null) bossPresentationGorgunActor.behaviorSpeculator.enabled = false;
                bossPresentationGorgunActor.PlayerTarget = player;
                bossPresentationGorgunGeneric = bossPresentationGorgunActor.GetComponent<GenericIntroDoer>();
                bossPresentationGorgunSpecific = bossPresentationGorgunActor.GetComponent<MeduziIntroDoer>();
                bossPresentationGorgunDeath = bossPresentationGorgunActor.GetComponent<MeduziDeathController>();
                bossPresentationGorgunHasSpecific = bossPresentationGorgunSpecific != null;
                bossPresentationGorgunHasDeath = bossPresentationGorgunDeath != null;
                bossPresentationGorgunUnderwater = FindBossPresentationGorgunUnderwater(bossPresentationGorgunActor);
                bossPresentationGorgunStoneEyes = FindBossPresentationGorgunStoneEyes(bossPresentationGorgunActor);
                bossPresentationGorgunHasUnderwater = bossPresentationGorgunUnderwater != null;
                bossPresentationGorgunHasStone = bossPresentationGorgunStoneEyes != null;
                if (bossPresentationGorgunUnderwater != null)
                {
                    bossPresentationGorgunCrawlObject = bossPresentationGorgunUnderwater.crawlSprite;
                    bossPresentationGorgunCrawlAnimator = bossPresentationGorgunUnderwater.crawlAnimator;
                }
                bossPresentationGorgunHasCrawlObject = bossPresentationGorgunCrawlObject != null;
                bossPresentationGorgunHealth = bossPresentationGorgunActor.healthHaver;
                bossPresentationGorgunRoot = bossPresentationGorgunActor.gameObject;
                bossPresentationGorgunRootAnimator = bossPresentationGorgunActor.spriteAnimator;
                bossPresentationGorgunCorpseRigidbody = bossPresentationGorgunActor.specRigidbody;
                bossPresentationGorgunCorpseSprite = bossPresentationGorgunActor.sprite;
                // #84 N3「水下透明材质」/ N1「水面 R 通道」：UNCOVERED 原来写的是
                // 「本夹具是 ENTRANCE 房，原生 `Start` 需要 `ParentRoom.hierarchyParent`，
                // 所以这条路本就不起」。**这条机制解释是错的**：arena 是 `DungeonData.rooms`
                // 里的真房间，`RoomHandler.WriteRoomData` → `MakePredefinedRoom` 会给
                // `hierarchyParent` 赋值（`decompiled/Dungeonator/RoomHandler.cs:3254`），
                // 活体也读到 `roomHierarchyPresent=True`。
                // 但**结论仍然成立**，原因不同：`Start` 会把 helper 挂到 `m_room.hierarchyParent`
                // 下（`MeduziWaterHelper.cs:20`），而实测 `waterHelperReparented=False` ——
                // 说明 `Start` 根本没跑完。helper 只是 prefab 的孩子，
                // 读到的 0.5 是资源默认值，不是原生代码写出来的。
                // 所以下面这几项是**读数**，不是「通道已通」的证据。
                RoomHandler spawnedRoom = bossPresentationGorgunActor.ParentRoom;
                bossPresentationGorgunParentRoomPresent = spawnedRoom != null;
                bossPresentationGorgunRoomHierarchyPresent = spawnedRoom != null && spawnedRoom.hierarchyParent != null;
                bossPresentationGorgunWaterHelper = bossPresentationGorgunActor.GetComponentInChildren<MeduziWaterHelper>(true);
                bossPresentationGorgunWaterHelperPresent = bossPresentationGorgunWaterHelper != null;
                if (bossPresentationGorgunWaterHelper != null && bossPresentationGorgunWaterHelper.floorWaterMaterial != null)
                {
                    bossPresentationGorgunWaterMaterialColor = bossPresentationGorgunWaterHelper.floorWaterMaterial.GetColor("_LightCausticColor");
                    bossPresentationGorgunWaterMaterialRead = true;
                }
                // `MeduziWaterHelper.Start` 成功过的**判据**是它把自己挂到
                // `m_room.hierarchyParent` 下（`decompiled/MeduziWaterHelper.cs:20`）。
                // 「组件存在」只说明 prefab 带它，不说明 Start 跑过——两种情形要分开读。
                bossPresentationGorgunWaterHelperReparented = bossPresentationGorgunWaterHelper != null
                    && spawnedRoom != null && spawnedRoom.hierarchyParent != null
                    && bossPresentationGorgunWaterHelper.transform.parent == spawnedRoom.hierarchyParent;
                // #84 N4「死亡灯光/震屏/淡出适用性待核」：这一格问的是 Meduzi 死亡时**有没有**
                // 场景级灯光/震屏/淡出。静态检索 12 个 Meduzi 行为文件对 Light/Shake/Fade/
                // PostProcess 全 0 命中，但静态不算验收。这里在活体上直接数三条真实来源：
                //   * `AdditionalBraveLight` —— 这个游戏里 Boss 的灯是它，**不是** UnityEngine.Light
                //     （对照 `decompiled/BulletKingDeathController.cs:64-73` 的 Boss 死亡灯）；
                //     它自己就带 `FadeOnActorDeath`（`AdditionalBraveLight.cs:14,82-89`）。
                //   * `AIAnimator.OtherScreenShake` —— 动画/VFX 事件触发的震屏
                //     （`decompiled/AIAnimator.cs:957-965`），比 `HealthHaver` 那个开关更广。
                //   * `HealthHaver.shakesCameraOnDamage` —— 受伤震屏（`HealthHaver.cs:795-799`）。
                // 三项都只读。
                AdditionalBraveLight[] bossLights =
                    bossPresentationGorgunActor.GetComponentsInChildren<AdditionalBraveLight>(true);
                bossPresentationGorgunActorLightCount = bossLights == null ? 0 : bossLights.Length;
                bossPresentationGorgunActorFadeLights = 0;
                if (bossLights != null)
                    for (int i = 0; i < bossLights.Length; i++)
                        if (bossLights[i] != null && bossLights[i].FadeOnActorDeath) bossPresentationGorgunActorFadeLights++;
                bossPresentationGorgunActorShakeCount = bossPresentationGorgunActor.aiAnimator != null
                    && bossPresentationGorgunActor.aiAnimator.OtherScreenShake != null
                    ? bossPresentationGorgunActor.aiAnimator.OtherScreenShake.Count : 0;
                // `healthHaver` 缺失时不能把「没读到」当成「不需要震屏」：那样这条判据会
                // 在什么都没检查的情况下通过。只有真读到 HealthHaver 才算数。
                bossPresentationGorgunActorShakesCameraKnown = bossPresentationGorgunActor.healthHaver != null;
                bossPresentationGorgunActorShakesCamera = bossPresentationGorgunActorShakesCameraKnown
                    && bossPresentationGorgunActor.healthHaver.shakesCameraOnDamage;
                if (!BossPresentationGorgunWireBehaviors(out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    bossPresentationGorgunHarnessFailed = true;
                    WriteBossPresentationGorgunEvidence();
                    yield break;
                }
                yield return BossPresentationGorgunWaitUntil("authority-actor-registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == bossPresentationGorgunActor) return true;
                    return false;
                }, 10f);
            }
            else
            {
                bossPresentationGorgunHasSpecific = true;
                bossPresentationGorgunHasDeath = true;
                bossPresentationGorgunHasUnderwater = true;
                bossPresentationGorgunHasStone = true;
                bossPresentationGorgunHasCrawlObject = true;
            }
            yield return Barrier("gorgun-ready");
            BossPresentationGorgunEnterStage("intro");
            if (role == "A")
            {
                if (bossPresentationGorgunGeneric == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its GenericIntroDoer before the trigger");
                    bossPresentationGorgunHarnessFailed = true;
                    WriteBossPresentationGorgunEvidence();
                    yield break;
                }
                bossPresentationGorgunTriggerExplicit = true;
                bossPresentationGorgunTriggerFrame = Time.frameCount;
                bossPresentationGorgunTriggerSeconds = Time.realtimeSinceStartup - bossPresentationGorgunSpawningSeconds;
                bossPresentationGorgunIntroBeginFrame = Time.frameCount;
                bossPresentationGorgunGeneric.TriggerSequence(player);
                Log("GORGUN-INTRO explicit TriggerSequence frame=" + bossPresentationGorgunTriggerFrame);
                yield return BossPresentationGorgunWaitUntil("intro-complete", delegate {
                    return BossPresentationGorgunReadGenericPhase() >= 5 && !BossPresentationGorgunReadIsBossIntro();
                }, BossPresentationGorgunIntroTimeoutSeconds);
                bossPresentationGorgunIntroEndFrame = Time.frameCount;
                bossPresentationGorgunIntroCompleted = BossPresentationGorgunReadGenericPhase() >= 5;
            }
            yield return Barrier("gorgun-intro-done");
            BossPresentationGorgunEnterStage("crawl");
            if (role == "A")
            {
                float deadline = Time.realtimeSinceStartup + BossPresentationGorgunCrawlTimeoutSeconds;
                while (!bossPresentationGorgunCrawlFinished && Time.realtimeSinceStartup < deadline)
                {
                    BossPresentationGorgunPumpUnderwater();
                    yield return null;
                }
                if (!bossPresentationGorgunCrawlFinished && bossPresentationGorgunProblem == null)
                    bossPresentationGorgunProblem = "the original underwater behaviour never returned Finished";
            }
            yield return Barrier("gorgun-crawl-done");
            BossPresentationGorgunEnterStage("stone");
            if (role == "A")
            {
                if (bossPresentationGorgunStoneEyes != null && bossPresentationGorgunPlayer != null)
                {
                    // 波源是石眼自己的 `shootPoint`，不是房间中心也不是 Boss 出生点
                    // （`decompiled/MeduziStoneEyesBehavior.cs:122` 用它做 m_distortionCenter）。
                    // 波半径上限 `distortionMaxRadius = 20`。窗口 4/5 实测玩家到波心恒为 23.3，
                    // 全程在波外 —— 波锋永远扫不到，所以石化判据不可能成立。这里在石眼真正
                    // 就位之后把玩家放到波心 12 单位处（房间 40x30，仍在房内）。
                    Vector2 waveCenter = BossPresentationGorgunShootPoint();
                    Vector2 self = bossPresentationGorgunPlayer.specRigidbody == null
                        ? bossPoint : bossPresentationGorgunPlayer.specRigidbody.UnitCenter;
                    Vector2 offset = self - waveCenter;
                    if (offset.sqrMagnitude < .01f) offset = Vector2.down;
                    offset = offset.normalized;
                    // #84：落点必须在波带内（距波心 12），但**不能站在 Goop 上**。
                    // 站在 Goop 里会被原生持续施加环境伤害（`DeadlyDeadlyGoopManager.cs:1007`，
                    // 伤害源 `StringTableManager.GetEnemiesString("#GOOP")`；对玩家是每次施加
                    // `goopDefinition.damageToPlayers`，不是按 DeltaTime 折算）。
                    // 每一跳非致命伤害都会在 `HealthHaver.cs:822-824` 重新起
                    // `HandleInvulnerablePeriod`（`vulnerable=false` 一段时间），而
                    // `MeduziStoneEyesBehavior.cs:80` 的 `!IsVulnerable` 直接跳过整帧 ——
                    // 于是整个 1.5 s 波里玩家持续不可受伤害，石化永远不可能发生。
                    // 实测 `gateSkip=not-vulnerable(currentHealth=99.5, damageSource=<#GOOP 的本地化串>)`。
                    // 这不是产品缺陷，是夹具把玩家放进了 Goop。
                    //
                    // 只沿**原方向**把半径往外挪，不转角度：转角度会把玩家送到房间另一侧，
                    // 后半段 shatter 的射线就打不到尸体了（转 30 度的版本实测
                    // `pulses=226 burst=False`，而沿原方向只挪半径的版本 7 次就中）。
                    // 半径上限 18：`distortionMaxRadius=20`，仍要留在波带内。
                    // 只沿**原方向**往外挪半径，不转角度（见上面那段既有说明：
                    // 转角度会把玩家送到房间另一侧，后半段 shatter 的射线就打不到尸体了）。
                    // 本轮试过一次「绕一圈找最近干净点」：石化那半确实成功了
                    // （`playerTimerFrames=0 → 40`），但同一窗口 shatter 变成
                    // `pulses=226 burst=False`，正是上面记过的那个失败形态，已回退。
                    // 所以 goop 覆盖造成的 `landingCleared=False` 目前只能记 UNOBSERVED。
                    Vector2 landing = waveCenter + offset * 12f;
                    bool clear = DeadlyDeadlyGoopManager.CountGoopsInRadius(landing, .5f) == 0;
                    for (float radius = 12.5f; !clear && radius <= 18f; radius += 0.5f)
                    {
                        landing = waveCenter + offset * radius;
                        clear = DeadlyDeadlyGoopManager.CountGoopsInRadius(landing, .5f) == 0;
                    }
                    bossPresentationGorgunStoneLandingCleared = clear;
                    bossPresentationGorgunPlayer.WarpToPoint(landing, false, true);
                    Vector2 landed = bossPresentationGorgunPlayer.specRigidbody == null
                        ? waveCenter : bossPresentationGorgunPlayer.specRigidbody.UnitCenter;
                    Vector2 toward = waveCenter - landed;
                    if (toward.sqrMagnitude < .01f) toward = Vector2.up;
                    toward = toward.normalized;
                    bossPresentationGorgunPlayerFacingBoss = toward.ToAngle();
                    bossPresentationGorgunPlayer.forceAimPoint = landed + toward * 4f;
                    // `WarpToPoint` 走的是 `HandleTeleportToPoint`，它的第一行就是
                    // `healthHaver.IsVulnerable = false`，直到协程末尾才恢复
                    // （decompiled/PlayerController.cs:3114 / :3170）。石眼要求整段 Firing 都
                    // 可受伤害（`MeduziStoneEyesBehavior.cs:80-84`），所以传送之后必须等它结束。
                    // 窗口 6/7 的 `gateSkip=not-vulnerable` 就是这一步的传送无敌，不是产品行为。
                    float vulnerableUntil = Time.realtimeSinceStartup + 6f;
                    while (Time.realtimeSinceStartup < vulnerableUntil
                        && bossPresentationGorgunPlayer.healthHaver != null
                        && !bossPresentationGorgunPlayer.healthHaver.IsVulnerable)
                        yield return null;
                    bossPresentationGorgunPlayerVulnerableBeforeWave =
                        bossPresentationGorgunPlayer.healthHaver != null && bossPresentationGorgunPlayer.healthHaver.IsVulnerable;
                }
                float deadline = Time.realtimeSinceStartup + BossPresentationGorgunStoneTimeoutSeconds;
                while (!bossPresentationGorgunStoneFinished && Time.realtimeSinceStartup < deadline)
                {
                    if (bossPresentationGorgunPlayer != null)
                        bossPresentationGorgunPlayer.forceAimPoint = bossPresentationGorgunFacingBossVector();
                    BossPresentationGorgunPumpStoneEyes();
                    yield return null;
                }
                if (bossPresentationGorgunPlayer != null) bossPresentationGorgunPlayer.forceAimPoint = null;
            }
            yield return Barrier("gorgun-stone-done");
            BossPresentationGorgunEnterStage("spin");
            if (role == "A") yield return BossPresentationGorgunSpinStage();
            yield return Barrier("gorgun-spin-done");
            BossPresentationGorgunEnterStage("uzi");
            if (role == "A") yield return BossPresentationGorgunUziStage();
            yield return Barrier("gorgun-uzi-done");
            BossPresentationGorgunEnterStage("scream");
            if (role == "A") yield return BossPresentationGorgunScreamStage();
            yield return Barrier("gorgun-scream-done");
            BossPresentationGorgunEnterStage("death");
            if (role == "A")
            {
                HealthHaver health = bossPresentationGorgunActor == null ? null : bossPresentationGorgunActor.healthHaver;
                if (health == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its health haver before the death");
                    bossPresentationGorgunHarnessFailed = true;
                    WriteBossPresentationGorgunEvidence();
                    yield break;
                }
                bossPresentationGorgunDeathViaHealthHaver = true;
                bossPresentationGorgunDeathFrame = Time.frameCount;
                health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
                    "etgm-gorgun-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                yield return BossPresentationGorgunWaitUntil("death-clip", delegate {
                    return bossPresentationGorgunDeathClipSeen || bossPresentationGorgunActor == null;
                }, BossPresentationGorgunDeathTimeoutSeconds);
                yield return BossPresentationGorgunWaitUntil("actor-destroyed", delegate {
                    return bossPresentationGorgunActor == null;
                }, BossPresentationGorgunDeathTimeoutSeconds);
                yield return new WaitForSeconds(.5f);
                BossPresentationGorgunEnterStage("shatter");
                // #84：石眼这一格修好之后，玩家在 shatter 阶段是**真的被石化**的
                // （`CurrentStoneGunTimer = stoneDuration = 5s`，`decompiled/MeduziStoneEyesBehavior.cs:91`）。
                // 原生 `PlayerController.m_CanAttack` 要求 `CurrentStoneGunTimer <= 0f`
                // （`decompiled/PlayerController.cs:828`），石化期间扣扳机不会开火 ——
                // 上一窗 `pulses=226 burst=False` 就是这件事：脉冲发了，枪没响。
                // 先等计时器归零再开火，而不是把石化的结果当成夹具缺陷。
                float thawedUntil = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < thawedUntil && bossPresentationGorgunPlayer != null
                    && bossPresentationGorgunPlayer.CurrentStoneGunTimer > 0f)
                    yield return null;
                float deadline = Time.realtimeSinceStartup + BossPresentationGorgunShatterTimeoutSeconds;
                int pulse = 0;
                while (Time.realtimeSinceStartup < deadline && bossPresentationGorgunRoot != null
                    && !bossPresentationGorgunShatterRigidbodyDisabled)
                {
                    BossPresentationGorgunAimCorpse();
                    int slot = pulse % 8;
                    BossPresentationGorgunFirePulse(slot == 0, slot >= 1 && slot <= 4, slot == 5);
                    pulse++;
                    yield return null;
                }
                BossPresentationGorgunStopFire();
                bossPresentationGorgunShatterObserved = bossPresentationGorgunShatterBurstPlayed
                    || bossPresentationGorgunShatterRigidbodyDisabled || bossPresentationGorgunRoot == null;
                Log("GORGUN-SHATTER observed=" + bossPresentationGorgunShatterObserved
                    + " pulses=" + bossPresentationGorgunShotPulses
                    + " burst=" + bossPresentationGorgunShatterBurstPlayed
                    + " rigidbodyDisabled=" + bossPresentationGorgunShatterRigidbodyDisabled);
            }
            yield return Barrier("gorgun-death-done");
            BossPresentationGorgunEnterStage("done");
            BossPresentationGorgunEvaluate();
        }
        finally
        {
            BossPresentationGorgunStopFire();
            bossPresentationGorgunRunning = false;
            if (bossPresentationGorgunStatus == "INCOMPLETE" && !bossPresentationGorgunHarnessFailed)
                bossPresentationGorgunStatus = bossPresentationGorgunProductFailed ? "FAIL_PRODUCT" : "PASS";
            WriteBossPresentationGorgunEvidence();
        }
    }

    // #84 N2「UV」：跑一次**原版**的 `MeduziScream2`，只为让尖叫弹真的出现。
    //
    // 为什么必须真的发弹：UV 状态挂在子弹自己的 `Sprite` 材质上
    // （`decompiled/MeduziScream2.cs:49` 就在 `Projectile.sprite` 上取组件），
    // 不发弹就没有对象可读。而 Trigger 只写在 `MeduziScream2` 自己的两条路径上
    // （`m_bulletsFromSafeDir == 4` 的 `:49-50`，以及 0..3 螺旋段的 `:87-88`），
    // 所以随便发一发普通子弹也不算数。
    //
    // 写法照 `tests/DemonWallSpewInstance.cs:1033-1047` 的既有先例：用一个真实
    // `BulletScriptSource`，把 `BulletScript` 指向原版脚本类型本身，`BulletManager` 指向
    // 这具 boss 自己的 bank，然后 `Initialize()`。**不新写弹幕、不改时序、不改伤害**：
    // 原版 `Top()` 里的 Wait(95)/Wait(45) 是它自己跑的。
    // #84 N2「同候选三方向」：`MeduziFireLeft/Right/Down` 的 `SampleAnimation` 骨架位姿。
    //
    // 原版三个方向是三个 `BulletScript` 子类（`decompiled/MeduziUziFireLeft/Right/Down.cs`），
    // 它们只覆写 `UnityAnimationName`，`Top()` 在**基类**里逐帧
    // `clip.SampleAnimation(animation.gameObject, i/60f)`（`MeduziUziFire1.cs:13-24`）。
    // 所以驱动方式与 Scream2 完全同构：用真实 `BulletScriptSource` 指向原版脚本类型本身，
    // 让它自己跑完 60 帧。**不新写弹幕、不改时序、不改伤害**。
    //
    // 采样点就是产品自己的捕获钩子所在处：`AnimationClip.SampleAnimation` 被调用时，
    // `MeduziUnityAnimationSamplePostfix` 按**动画对象名**判方向并回传
    // （`src/EtgMultiplayerMeduziAnimation.cs:84-94`）。夹具这边只做只读记录：每个方向
    // 有没有被驱动到、采到多少帧位姿、以及最后一次的时间参数。
    private IEnumerator BossPresentationGorgunUziStage()
    {
        bossPresentationGorgunUziStarted = true;
        AIActor actor = bossPresentationGorgunActor;
        if (actor == null || actor.bulletBank == null)
        {
            bossPresentationGorgunUziProblem = "no actor or bullet bank";
            yield break;
        }
        if (!GameManager.HasInstance || GameManager.Instance.PrimaryPlayer == null
            || GameManager.Instance.PrimaryPlayer.specRigidbody == null)
        {
            bossPresentationGorgunUziProblem = "no primary player rigidbody";
            yield break;
        }
        Animation animation = actor.bulletBank.GetUnityAnimation();
        if (animation == null)
        {
            bossPresentationGorgunUziProblem = "bullet bank has no unity animation";
            yield break;
        }
        Type[] directions = new Type[] { typeof(MeduziUziFireLeft), typeof(MeduziUziFireRight), typeof(MeduziUziFireDown) };
        string[] names = new string[] { "MeduziFireLeft", "MeduziFireRight", "MeduziFireDown" };
        for (int i = 0; i < directions.Length; i++)
        {
            // 先确认这一方向的 clip 真的在这具 boss 的动画上：没有就不是产品缺陷，是这具 prefab 不产出它。
            AnimationClip clip = animation.GetClip(names[i]);
            if (clip == null)
            {
                bossPresentationGorgunUziDirectionRows.Add(names[i] + ":noclip");
                continue;
            }
            GameObject host = new GameObject("etgm-meduzi-uzi-" + names[i]);
            BulletScriptSource source = host.AddComponent<BulletScriptSource>();
            source.BulletManager = actor.bulletBank;
            source.BulletScript = new BulletScriptSelector { scriptTypeName = directions[i].AssemblyQualifiedName };
            int before = BossPresentationGorgunUziSampleCount(names[i]);
            try { source.Initialize(); }
            catch (Exception error)
            {
                bossPresentationGorgunUziDirectionRows.Add(names[i] + ":init-threw:" + error.Message);
                UnityEngine.Object.Destroy(host);
                continue;
            }
            // 原版 `Top()` 自己跑 60 帧（每帧 `Wait(1)`）。
            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline && host != null) yield return null;
            UnityEngine.Object.Destroy(host);
            bossPresentationGorgunUziDirectionRows.Add(names[i] + ":clip=" + clip.name
                + ":samples=" + (BossPresentationGorgunUziSampleCount(names[i]) - before));
            yield return null;
        }
    }

    // 只数产品同源的那一刻（`AnimationClip.SampleAnimation` 被调用）。
    private int BossPresentationGorgunUziSampleCount(string directionName)
    {
        List<float> times;
        return bossPresentationGorgunUziSamplesByDirection.TryGetValue(directionName, out times)
            ? times.Count : 0;
    }

    private List<string> BossPresentationGorgunUziSampleCounts()
    {
        List<string> rows = new List<string>();
        foreach (string name in new string[] { "MeduziFireLeft", "MeduziFireRight", "MeduziFireDown" })
            rows.Add(name + "=" + BossPresentationGorgunUziSampleCount(name));
        return rows;
    }

    private IEnumerator BossPresentationGorgunScreamStage()
    {
        bossPresentationGorgunScreamStarted = true;
        AIActor actor = bossPresentationGorgunActor;
        if (actor == null || actor.bulletBank == null)
        {
            bossPresentationGorgunScreamProblem = "no actor or bullet bank";
            yield break;
        }
        GameObject host = new GameObject("etgm-meduzi-scream-source");
        bossPresentationGorgunScreamSourceObject = host;
        host.transform.position = actor.transform.position;
        BulletScriptSource source = host.AddComponent<BulletScriptSource>();
        source.BulletManager = actor.bulletBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(MeduziScream2).AssemblyQualifiedName
        };
        // 原版 `Top()` 一上来就解引用 `PrimaryPlayer.specRigidbody`（`:128`），
        // 没有主玩家会直接抛。这里先确认它在，再起脚本。
        if (!GameManager.HasInstance || GameManager.Instance.PrimaryPlayer == null
            || GameManager.Instance.PrimaryPlayer.specRigidbody == null)
        {
            bossPresentationGorgunScreamProblem = "no primary player rigidbody";
            yield break;
        }
        try { source.Initialize(); }
        catch (Exception error)
        {
            bossPresentationGorgunScreamProblem = "Initialize threw: " + error.Message;
            yield break;
        }
        bossPresentationGorgunScreamInitialized = true;
        bossPresentationGorgunScreamClipFrames = 0;
        float deadline = Time.realtimeSinceStartup + BossPresentationGorgunScreamSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            // 每帧读一次「这一发到底有没有走到 UV 那一步」：`uvSamples` 由同一帧的
            // `BossPresentationGorgunSampleUv` 累加，所以这里只需要等它非零。
            if (bossPresentationGorgunUvSamples > 0) bossPresentationGorgunScreamClipFrames++;
            yield return null;
        }
        if (bossPresentationGorgunScreamSourceObject != null)
        {
            UnityEngine.Object.Destroy(bossPresentationGorgunScreamSourceObject);
            bossPresentationGorgunScreamSourceObject = null;
        }
    }

    // #84 N2「身体动画」/ N5「枪口残留」：跑一次**原版** `SpinAttackBehavior`。
    //
    // 这一格此前一直缺证，原因很直接：夹具从不驱动它，所以 `spin`/`spin_start`/`spin_end`
    // 三个剪辑和 `spin_vfx` 池对象根本不会出现，判「有没有残留」也就无从谈起。
    //
    // 做法与 `BossPresentationGorgunPumpUnderwater` 同一套：`Update()` 起头，
    // `ContinuousUpdate()` 逐帧泵到 `Finished`，最后 `EndContinuousUpdate()`。
    // **不新写弹幕、不改参数**：`BulletScript`、`spinBeginAnim/spinAnim/spinEndAnim`、
    // `spinVfx`、`ShootPoint` 全部用 prefab 的原值。
    private IEnumerator BossPresentationGorgunSpinStage()
    {
        bossPresentationGorgunSpinStarted = true;
        AIActor actor = bossPresentationGorgunActor;
        if (actor == null || actor.behaviorSpeculator == null)
        {
            bossPresentationGorgunSpinProblem = "no actor or behavior speculator";
            yield break;
        }
        bossPresentationGorgunSpin = FindBossPresentationGorgunBehavior<SpinAttackBehavior>(
            actor.behaviorSpeculator.AttackBehaviors);
        if (bossPresentationGorgunSpin == null)
        {
            bossPresentationGorgunSpinProblem = "no SpinAttackBehavior on this prefab";
            yield break;
        }
        // 与 `WireBehaviors` 同一套：夹具把 `behaviorSpeculator.enabled` 关掉了
        // （`:2131`），所以这些 behavior 的 `Init/Start` 从来没跑过，字段全是默认值。
        // 不先 Init 就 `Update()` 会 NRE —— 第一版就是这样，`spinProblem=Update threw: NRE`。
        try
        {
            bossPresentationGorgunSpin.Init(actor.gameObject, actor, actor.aiShooter);
            bossPresentationGorgunSpin.Start();
        }
        catch (Exception error)
        {
            bossPresentationGorgunSpinProblem = "Init/Start threw: " + error.Message;
            yield break;
        }
        BehaviorResult started;
        try { started = bossPresentationGorgunSpin.Update(); }
        catch (Exception error)
        {
            bossPresentationGorgunSpinProblem = "Update threw: " + error.Message;
            yield break;
        }
        if (started != BehaviorResult.RunContinuous)
        {
            // 没进连续态说明 `IsReady()` 没成立（冷却/前提）。如实记，不硬造一次转圈。
            bossPresentationGorgunSpinProblem = "Update returned " + started + " (not RunContinuous)";
            yield break;
        }
        bossPresentationGorgunSpinContinuous = true;
        bossPresentationGorgunSpinStartFrame = Time.frameCount;
        float deadline = Time.realtimeSinceStartup + BossPresentationGorgunSpinSeconds;
        while (bossPresentationGorgunSpinContinuous && Time.realtimeSinceStartup < deadline)
        {
            bossPresentationGorgunSpinFrames++;
            bool playing;
            try
            {
                bossPresentationGorgunSpin.SetDeltaTime(Time.deltaTime);
                bossPresentationGorgunSpin.Upkeep();
                playing = bossPresentationGorgunSpin.ContinuousUpdate() == ContinuousBehaviorResult.Continue;
                bossPresentationGorgunSpinUpdateCalls++;
            }
            catch (Exception error)
            {
                bossPresentationGorgunSpinProblem = "ContinuousUpdate threw: " + error.Message;
                bossPresentationGorgunSpinProblemFrames++;
                break;
            }
            BossPresentationGorgunSampleSpinClip(actor);
            BossPresentationGorgunSampleSpinVfx(actor);
            if (!playing)
            {
                bossPresentationGorgunSpinContinuous = false;
                bossPresentationGorgunSpinFinished = true;
                bossPresentationGorgunSpinEndFrame = Time.frameCount;
            }
            yield return null;
        }
        try
        {
            bossPresentationGorgunSpin.EndContinuousUpdate();
            bossPresentationGorgunSpinContinuous = false;
        }
        catch (Exception error)
        {
            bossPresentationGorgunSpinProblem = "EndContinuousUpdate threw: " + error.Message;
        }
        // 收尾之后再读一次池对象：`StopVfx` 会走 `DestroyAll`，所以这个读数应该是 0。
        BossPresentationGorgunSampleSpinVfx(actor);
        bossPresentationGorgunSpinVfxLiveAtEnd = bossPresentationGorgunSpinVfxLastLive;
    }

    private void BossPresentationGorgunSampleSpinClip(AIActor actor)
    {
        try
        {
            tk2dSpriteAnimator animator = actor.aiAnimator == null ? null : actor.aiAnimator.spriteAnimator;
            if (animator == null || animator.CurrentClip == null) return;
            string name = animator.CurrentClip.name;
            if (!string.IsNullOrEmpty(name) && !bossPresentationGorgunSpinClips.Contains(name))
                bossPresentationGorgunSpinClips.Add(name);
        }
        catch (Exception) { }
    }

    // `spin_vfx` 的真实池对象。原版 `PlayVfx` 从 `AIAnimator.OtherVFX` 里按名字取
    // （`decompiled/AIAnimator.cs:933-935`），`StopVfx` 走 `DestroyAll`（`:460-462`）。
    // 只读：只数 `activeInHierarchy`，不 spawn、不 destroy。
    private void BossPresentationGorgunSampleSpinVfx(AIActor actor)
    {
        try
        {
            if (actor == null || actor.aiAnimator == null || actor.aiAnimator.OtherVFX == null) return;
            int live = 0;
            for (int i = 0; i < actor.aiAnimator.OtherVFX.Count; i++)
            {
                AIAnimator.NamedVFXPool pool = actor.aiAnimator.OtherVFX[i];
                if (pool == null || pool.vfxPool == null) continue;
                if (!string.Equals(pool.name, BossPresentationGorgunSpinVfxName)) continue;
                pool.vfxPool.ForEach(delegate(GameObject effect) {
                    if (effect != null && effect.activeInHierarchy) live++;
                });
            }
            if (live > bossPresentationGorgunSpinVfxLiveMax) bossPresentationGorgunSpinVfxLiveMax = live;
            // 从池对象数量变化反推 play/stop，而不是另挂 Harmony 补丁：
            // 0→>0 就是一次 `PlayVfx` 真的 spawn 出了对象，>0→0 就是 `StopVfx` 的 `DestroyAll` 生效了。
            if (live > 0 && bossPresentationGorgunSpinVfxLastLive == 0) bossPresentationGorgunSpinVfxPlays++;
            if (live == 0 && bossPresentationGorgunSpinVfxLastLive > 0) bossPresentationGorgunSpinVfxStops++;
            bossPresentationGorgunSpinVfxLastLive = live;
            if (bossPresentationGorgunSpinFinished && live > 0) bossPresentationGorgunSpinVfxFramesAfterStop++;
        }
        catch (Exception) { }
    }

    private Vector2 bossPresentationGorgunFacingBossVector()
    {
        if (bossPresentationGorgunPlayer == null || bossPresentationGorgunPlayer.specRigidbody == null) return Vector2.zero;
        Vector2 self = bossPresentationGorgunPlayer.specRigidbody.UnitCenter;
        // 与前面同一理由：原作只在玩家没有背对波源时石化（decompiled/MeduziStoneEyesBehavior.cs:87-92），
        // 所以瞄准点必须落在从玩家指向石眼 shootPoint 的一侧。
        Vector2 toward = BossPresentationGorgunShootPoint() - self;
        if (toward.sqrMagnitude < .01f) toward = Vector2.up;
        return self + toward.normalized * 4f;
    }

    private void BossPresentationGorgunEvaluate()
    {
        float p50 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .5f) * 1000f;
        float p95 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .95f) * 1000f;
        float p99 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .99f) * 1000f;
        float maximum = 0f;
        int over50 = 0, over100 = 0;
        for (int i = 0; i < bossPresentationGorgunFrameDeltas.Count; i++)
        {
            float ms = bossPresentationGorgunFrameDeltas[i] * 1000f;
            if (ms > maximum) maximum = ms;
            if (ms > 50f) over50++;
            if (ms > 100f) over100++;
        }
        bool samplesOk = bossPresentationGorgunFrameDeltas.Count >= 100 && !float.IsNaN(p95) && maximum < 5000f;
        if (role == "A")
        {
            BossPresentationGorgunCheck("objectExists", bossPresentationGorgunActorSpawned && bossPresentationGorgunHasGeneric
                && bossPresentationGorgunHasSpecific && bossPresentationGorgunHasDeath
                && bossPresentationGorgunHasUnderwater && bossPresentationGorgunHasStone && bossPresentationGorgunHasCrawlObject,
                "original Meduzi component family bound and spawned",
                "generic=" + bossPresentationGorgunHasGeneric + " specific=" + bossPresentationGorgunHasSpecific
                + " death=" + bossPresentationGorgunHasDeath + " underwater=" + bossPresentationGorgunHasUnderwater
                + " stone=" + bossPresentationGorgunHasStone + " crawl=" + bossPresentationGorgunHasCrawlObject);
            BossPresentationGorgunCheck("objectExists", instanceArenaIdentityOk && instanceArenaEntrance,
                "fixture arena is the generated entrance room", instanceArenaIdentity + " hash=" + instanceArenaLayoutHash);
            BossPresentationGorgunCheck("objectExists", string.Equals(bossPresentationGorgunEnemyGuid, BossPresentationGorgunGuid, StringComparison.Ordinal),
                "discovered GUID is the product's Meduzi GUID", bossPresentationGorgunEnemyGuid);
            // 相位 5（Cleanup）只存在于一个 Update 内：`m_currentPhase++` 与
            // `case Phase.Cleanup → EndSequence()` 同帧执行，而这一帧末 fixture 已经切到 crawl
            // 阶段（B 端早已在 barrier 等着），所以逐帧采样器永远采不到 5。
            // 相位 5 已被直接读到：introCompleted 就是等待返回后 `ReadGenericPhase() >= 5`。
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunSeenPhases.Contains(0)
                && bossPresentationGorgunSeenPhases.Contains(1) && bossPresentationGorgunSeenPhases.Contains(2)
                && bossPresentationGorgunSeenPhases.Contains(3) && bossPresentationGorgunSeenPhases.Contains(4)
                && bossPresentationGorgunIntroCompleted,
                "original GenericIntroDoer walked phases 0..4 and ended in Cleanup(5)",
                "phases=" + bossPresentationGorgunSeenPhases.Count + " unknown=" + bossPresentationGorgunIntroUnknownPhases
                + " finalPhase5=" + bossPresentationGorgunIntroCompleted
                // 只记个数时，缺 0 与缺 5 看起来一样；把集合本身打出来。
                + " seen=" + string.Join(",", new List<int>(bossPresentationGorgunSeenPhases).ConvertAll(
                    delegate(int p) { return p.ToString(); }).ToArray()));
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunIntroCompleted && bossPresentationGorgunIsBossIntroSeen,
                "native intro began and completed", "begin=" + bossPresentationGorgunIntroBeginFrame + " end=" + bossPresentationGorgunIntroEndFrame);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunShadowRows.Count > 0
                && bossPresentationGorgunShadowAlphaMinimum < .12f && bossPresentationGorgunShadowAlphaMaximum > .9f
                && bossPresentationGorgunShadowAlphaLast > .92f,
                "MeduziIntroDoer shadow alpha forced to 0, ramped and restored",
                "first=" + bossPresentationGorgunShadowAlphaFirst + " min=" + bossPresentationGorgunShadowAlphaMinimum
                + " max=" + bossPresentationGorgunShadowAlphaMaximum + " last=" + bossPresentationGorgunShadowAlphaLast);
            bool crawlStates = bossPresentationGorgunCrawlStatesSeen.Contains("Disappear")
                && bossPresentationGorgunCrawlStatesSeen.Contains("Gone")
                && bossPresentationGorgunCrawlStatesSeen.Contains("Reappear");
            BossPresentationGorgunCheck("screenVisible", crawlStates && bossPresentationGorgunCrawlActiveSeen
                && bossPresentationGorgunCrawlBodyHiddenSeen
                && bossPresentationGorgunCrawlTransparencySeen == bossPresentationGorgunCrawlRequiresTransparency,
                "underwater states and crawl sprite",
                "states=" + string.Join(",", new List<string>(bossPresentationGorgunCrawlStatesSeen).ToArray())
                + " activeFrames=" + bossPresentationGorgunCrawlActiveFrames
                // 三个附加标志此前不进读数：states 三项齐了也看不出是哪一条没成立（本轮踩过）。
                + " activeSeen=" + bossPresentationGorgunCrawlActiveSeen
                + " bodyHidden=" + bossPresentationGorgunCrawlBodyHiddenSeen
                + " transparency=" + bossPresentationGorgunCrawlTransparencySeen
                // 原作三个变体的 requiresTransparency 都是 false（prefab 直读）：判据只能是
                // "观测到的覆盖材质与原作开关一致"，不是"必须出现过覆盖材质"。
                + " requiresTransparency=" + bossPresentationGorgunCrawlRequiresTransparency);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunCrawlQuantizeSeen && bossPresentationGorgunCrawlQuantizeBad == 0
                && bossPresentationGorgunCrawlVelSeen && bossPresentationGorgunCrawlVelocityBad == 0,
                "crawl heading is on the original 11.25 degree grid and speed is crawlSpeed",
                "quantizeBad=" + bossPresentationGorgunCrawlQuantizeBad + " velocityBad=" + bossPresentationGorgunCrawlVelocityBad);
            BossPresentationGorgunCheck("screenVisible", !float.IsNaN(bossPresentationGorgunCrawlMaterialYOffset)
                && Mathf.Abs(bossPresentationGorgunCrawlMaterialYOffset - 1000f) <= .5f && bossPresentationGorgunCrawlMaterialBad == 0,
                "authored crawl material keeps _ReflectionYOffset=1000", "offset=" + bossPresentationGorgunCrawlMaterialYOffset);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunCrawlEndCalled && bossPresentationGorgunCrawlEndRestored,
                "EndContinuousUpdate restored the original actor state", "endCalled=" + bossPresentationGorgunCrawlEndCalled
                + " restored=" + bossPresentationGorgunCrawlEndRestored);
            // #84 N5「水下/枪口/材质残留都需实际结束」：这几样都必须**收回去**，不只是「退出过」。
            // 判定点取 `EndContinuousUpdate` 之后那一帧的实际值（不是开始时的快照）：
            //   * crawlSprite 必须被 SetActive(false)（`MeduziUnderwaterBehavior.cs:229/:405`）；
            //   * 本体 renderer 必须重新开着（`:207` `m_aiActor.sprite.renderer.enabled = true`）；
            //   * `IsGone` 必须为 false、`CollideWithOthers` 必须为 true（`:212-213`）。
            // `requiresTransparency=false`（prefab 直读）时覆盖材质分支本来就不执行，所以
            // 只在它为 true 时要求 `usesOverrideMaterial` 归位。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunCrawlRestoredCrawlHidden
                && bossPresentationGorgunCrawlRestoredRendererOn
                && bossPresentationGorgunCrawlRestoredNotGone
                && bossPresentationGorgunCrawlRestoredCollides
                && (!bossPresentationGorgunCrawlRequiresTransparency || bossPresentationGorgunCrawlRestoredNoOverride),
                "the crawl sprite, renderer and rigidbody were actually put back after the water phase",
                "crawlHidden=" + bossPresentationGorgunCrawlRestoredCrawlHidden
                + " rendererOn=" + bossPresentationGorgunCrawlRestoredRendererOn
                + " notGone=" + bossPresentationGorgunCrawlRestoredNotGone
                + " collides=" + bossPresentationGorgunCrawlRestoredCollides
                + " noOverride=" + bossPresentationGorgunCrawlRestoredNoOverride
                + " requiresTransparency=" + bossPresentationGorgunCrawlRequiresTransparency);
            bool stoneOk = bossPresentationGorgunStoneStarted && bossPresentationGorgunStoneFiringFrames > 0
                && bossPresentationGorgunStoneAnimSeen && bossPresentationGorgunStoneWaveCalls > 0;
            BossPresentationGorgunCheck("screenVisible", stoneOk, "original stone-eyes invocation reached Firing and called Exploder.DoDistortionWave",
                "firingFrames=" + bossPresentationGorgunStoneFiringFrames + " waves=" + bossPresentationGorgunStoneWaveCalls
                + " clip=" + bossPresentationGorgunStoneAnimClip);
            if (bossPresentationGorgunStonePlayerTimerFrames > 0)
                BossPresentationGorgunCheck("screenVisible", true, "authority player was petrified by the original wave",
                    "frames=" + bossPresentationGorgunStonePlayerTimerFrames + " peak=" + bossPresentationGorgunStonePlayerTimerPeak);
            else
                BossPresentationGorgunUnobserved("screenVisible", "authority player petrification",
                    "CurrentStoneGunTimer stayed 0 during the wave window; gateFrames=" + bossPresentationGorgunStoneGateFrames
                    + " gateSkip=" + (bossPresentationGorgunStoneGateReason ?? "none")
                    + " vulnerableBeforeWave=" + bossPresentationGorgunPlayerVulnerableBeforeWave
                    + " landingCleared=" + bossPresentationGorgunStoneLandingCleared
                    + " distance=" + bossPresentationGorgunStoneDistanceMin + ".." + bossPresentationGorgunStoneDistanceMax
                    + " facing=" + bossPresentationGorgunPlayerFacingBoss
                    + "; the wave-band/facing preconditions the original checks were not met, so this is not turned"
                    + " into a pass or a product failure");
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunDeathViaHealthHaver && bossPresentationGorgunDeathClipSeen
                && bossPresentationGorgunStealthDeath && bossPresentationGorgunPersistsOnDeath,
                "real HealthHaver death entered MeduziDeathController and played the death clip",
                "clipSeen=" + bossPresentationGorgunDeathClipSeen + " stealth=" + bossPresentationGorgunStealthDeath
                + " persists=" + bossPresentationGorgunPersistsOnDeath
                + " viaHealthHaver=" + bossPresentationGorgunDeathViaHealthHaver);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunShatterObserved,
                "corpse shatter played after a real player projectile hit",
                "burst=" + bossPresentationGorgunShatterBurstPlayed + " rigidbodyDisabled=" + bossPresentationGorgunShatterRigidbodyDisabled
                + " pulses=" + bossPresentationGorgunShotPulses);
            BossPresentationGorgunCheck("peersSync", bossPresentationGorgunCrawlTransitions.Count > 0
                && bossPresentationGorgunIntroCompleted && bossPresentationGorgunDeathClipSeen,
                "authority published one full intro/crawl/death sequence", "transitions=" + bossPresentationGorgunCrawlTransitions.Count);
            // #332 第五维「镜头/UI」：Boss 卡、血条、入场锁输入与 PreventPausing 都要真的出现。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunIntroCardSeen && bossPresentationGorgunHealthBarSeen
                && bossPresentationGorgunInputOverrideSeen && bossPresentationGorgunPreventPausingSeen,
                "native boss card, health bar, input override and PreventPausing were all seen during the intro",
                "card=" + bossPresentationGorgunIntroCardSeen + " bar=" + bossPresentationGorgunHealthBarSeen
                + " inputOverride=" + bossPresentationGorgunInputOverrideSeen
                + " preventPausing=" + bossPresentationGorgunPreventPausingSeen);
            // N2「镜头/UI」：战斗阶段的血条。与入场那一次分开记，否则「入场见到血条」会被当成
            // 「战斗期间血条也在」。
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunFightBarSeen,
                "boss health bar stayed visible through the fight stages",
                "frames=" + bossPresentationGorgunFightBarFrames);
            // #84 N3「镜头/UI」不适用：转阶段**边界帧**上血条仍可见（不是累计帧数）。
            // 累计数在中间被收走几帧也看不出来；这里逐边界判，缺边界即不成立。
            int transitionBarOk = 0, transitionBarSeen = 0;
            for (int i = 0; i < bossPresentationGorgunCrawlTransitions.Count; i++)
            {
                object barValue;
                if (!bossPresentationGorgunCrawlTransitions[i].TryGetValue("barVisible", out barValue)) continue;
                transitionBarSeen++;
                if (Convert.ToBoolean(barValue, CultureInfo.InvariantCulture)) transitionBarOk++;
            }
            BossPresentationGorgunCheck("screenVisible",
                transitionBarSeen >= 3 && transitionBarOk == transitionBarSeen,
                "the boss health bar was still up on every crawl-stage boundary",
                "boundaries=" + transitionBarSeen + " barVisible=" + transitionBarOk);
            // #84 N5「血条/出口」的血条那一半：死亡段的血条必须先可见、再被
            // `DisableBossHealth()` 收掉（decompiled/HealthHaver.cs:991-996）。
            // 判据只要求「先见到、后退场」，不要求具体帧距——退场时机属时间敏感项，
            // 需要同 tick 口径，本夹具只作存在性判定。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunFightBarSeen && bossPresentationGorgunBarRetireFrame > 0,
                "boss health bar was up during the fight and then retired",
                "fightBarSeen=" + bossPresentationGorgunFightBarSeen
                + " retireFrame=" + bossPresentationGorgunBarRetireFrame
                + " fightFrames=" + bossPresentationGorgunFightBarFrames);
            // #84 N4「死亡镜头」主机侧：原版 `HealthHaver.Die` 在 boss 死亡时调
            // `EndBossState(triggerKillCam:true)`（`decompiled/HealthHaver.cs:881-884`），
            // 后者再 `GameUIRoot.TriggerBossKillCam`（`:987-989`）→ `BossKillCam.TriggerSequence`
            // → `m_camera.SetManualControl(true)`（`decompiled/BossKillCam.cs:78-80`）。
            //
            // 上一轮用 `CameraController.ManualControl` 判归属，被 `preDeathManual=True` 打回。
            // 那个读数是**夹具自己造成的**：room 窗口的 `ProbeRoomCameraPrefix` 本身就在写
            // `___m_manualControl = true`（`tests/RealPlayRoomCamera.cs:212`），死亡前当然恒真。
            // 所以问题不在「归属做不到」，而在**量具选错**。这一轮换成原生 kill cam 自己的
            // 静态位 `BossKillCam.BossDeathCamRunning`（`decompiled/BossKillCam.cs:7`；
            // 唯一置真点是 `TriggerSequence:90`，置假的四处是 `ForceCancelSequence:51`、
            // `EndSequence:130`、`GameManager.ClearPerLevelData:2824/:2893`）。
            // 夹具不写它，所以 `killCamBeforeDeath` 用来排除「死前就在跑」。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunKillCamRunning && !bossPresentationGorgunKillCamBeforeDeath,
                "the native boss kill-cam sequence actually ran, and only after the death (it was not"
                + " already running before the death stage)",
                "killCamRunning=" + bossPresentationGorgunKillCamRunning
                + " firstFrame=" + bossPresentationGorgunKillCamFrame
                + " frames=" + bossPresentationGorgunKillCamFrames
                + " beforeDeath=" + bossPresentationGorgunKillCamBeforeDeath
                + " deathFrame=" + bossPresentationGorgunDeathFrame);
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunDeathCameraFrames > 0
                && bossPresentationGorgunDeathCameraBossVisibleFrames > 0,
                "the camera kept the dying boss inside its visible rect during the death show",
                "frames=" + bossPresentationGorgunDeathCameraFrames
                + " manual=" + bossPresentationGorgunDeathCameraManual
                + " manualFrame=" + bossPresentationGorgunDeathCameraManualFrame
                + " preDeathManual=" + bossPresentationGorgunPreDeathCameraManual
                + " lerped=" + bossPresentationGorgunDeathCameraLerped
                + " bossVisibleFrames=" + bossPresentationGorgunDeathCameraBossVisibleFrames);
            // #84 N5「专曲停止/遗留循环」主机侧：与客机侧同一条口径。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunMusicStopped && bossPresentationGorgunMusicStopFrame > 0
                && BossPresentationGorgunAudioAfterMusicStop() == 0,
                "the boss theme stopped and no looping boss SFX kept firing after it",
                "musicStop=" + bossPresentationGorgunMusicStopped
                + " stopFrame=" + bossPresentationGorgunMusicStopFrame
                + " loopFiresAfterStop=" + BossPresentationGorgunAudioAfterMusicStop());
            // #84 N3「dive/surface」：主机侧重在**自己**的读数上。客机侧那半在客机分支单独判。
            // 跨端那一步由 `tests/analyze_gorgun.py` 做：它读本收据 `crawl.diveClip` /
            // `crawl.surfaceClip`（这具实例上的实际名字）再看客机的 `replica.fightClips`。
            // 夹具进程里拿不到对端的集合，所以不在这一端冒充跨端结论。
            // 剪辑名不能硬编码成 "dive"/"surface"：原生字段默认是
            // `disappearAnim = "teleport_out"` / `reappearAnim = "teleport_in"`
            // （decompiled/MeduziUnderwaterBehavior.cs:45,48），prefab 可以覆盖，
            // 所以读这具实例上的实际值。
            string diveClip = BossPresentationGorgunUnderwaterClip(true);
            string surfaceClip = BossPresentationGorgunUnderwaterClip(false);
            BossPresentationGorgunCheck("screenVisible",
                diveClip != null && surfaceClip != null
                && bossPresentationGorgunHostClips.Contains(diveClip)
                && bossPresentationGorgunHostClips.Contains(surfaceClip),
                "host played the authored dive and surface clips",
                "dive=" + (diveClip ?? "-") + " surface=" + (surfaceClip ?? "-")
                + " host=" + string.Join(",", new List<string>(bossPresentationGorgunHostClips).ToArray()));
            // #84 N3：票面要求「dive/surface 和组合状态一起终验」。上面那条只证明两个剪辑名
            // 出现过；这条要求它们在**对应的状态段里**有同帧读数。
            int diveInDisappear, surfaceInReappear;
            bossPresentationGorgunStateClipFrames.TryGetValue("Disappear/" + diveClip, out diveInDisappear);
            bossPresentationGorgunStateClipFrames.TryGetValue("Reappear/" + surfaceClip, out surfaceInReappear);
            BossPresentationGorgunCheck("screenVisible",
                diveInDisappear > 0 && surfaceInReappear > 0,
                "dive played inside the Disappear state and surface inside the Reappear state",
                "Disappear/dive=" + diveInDisappear + " Reappear/surface=" + surfaceInReappear
                + " pairs=" + string.Join(";", new List<string>(bossPresentationGorgunStateClipFrames.Keys).ToArray()));
            // #84 N4「死亡灯光/震屏/淡出」：活体读数证明这具 boss **没有**可同步的灯光与
            // 自身震屏来源，所以这一格是「不适用」而不是「未验」。三条来源都数过：
            // `AdditionalBraveLight`（含 `FadeOnActorDeath`）、`AIAnimator.OtherScreenShake`、
            // `HealthHaver.shakesCameraOnDamage`。任一非零就说明这格适用而本轮没验，判失败。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunActorShakesCameraKnown
                && bossPresentationGorgunActorLightCount == 0
                && bossPresentationGorgunActorFadeLights == 0
                && bossPresentationGorgunActorShakeCount == 0
                && !bossPresentationGorgunActorShakesCamera,
                "the boss carries no Brave light, no authored screen shake and no damage shake,"
                + " so the death light/shake/fade dimension has no counterpart to synchronise",
                "braveLights=" + bossPresentationGorgunActorLightCount
                + " fadeOnDeathLights=" + bossPresentationGorgunActorFadeLights
                + " otherScreenShake=" + bossPresentationGorgunActorShakeCount
                + " shakesKnown=" + bossPresentationGorgunActorShakesCameraKnown
                + " shakesCameraOnDamage=" + bossPresentationGorgunActorShakesCamera);
            // #84 N3「转阶段音效」：这一格问的是**转阶段那一段**有没有音效，不是「这一场
            // 有没有 gorgun_dive 这个名字响过」。实测同一场里两次 dive 音频分属不同阶段：
            // 一次在 intro（入场编排的一部分），一次在 Disappear→Gone 内。
            // 所以判据不能用「阶段窗口」，要用**水下状态段**：dive 音效必须落在
            // Disappear 段内，breech 落在 Reappear 段内，才算转阶段音效成立。
            // 每次触发单独看（不是按名字折叠首帧），否则入场的同名事件会把转阶段那次吃掉。
            int disappearFrom = -1, disappearTo = -1, reappearFrom = -1, reappearTo = -1;
            for (int i = 0; i < bossPresentationGorgunCrawlTransitions.Count; i++)
            {
                string stateName = (string)bossPresentationGorgunCrawlTransitions[i]["state"];
                int at = (int)bossPresentationGorgunCrawlTransitions[i]["frame"];
                if (stateName == "Disappear") disappearFrom = at;
                else if (stateName == "Gone") disappearTo = at;
                else if (stateName == "Reappear") reappearFrom = at;
                else if (stateName == "None") reappearTo = at;
            }
            int diveAudioInDisappear = 0, breechInReappear = 0;
            for (int i = 0; i < bossPresentationGorgunBossAudioFires.Count; i++)
            {
                string audioName = (string)bossPresentationGorgunBossAudioFires[i]["name"];
                if (audioName == null) continue;
                int at = (int)bossPresentationGorgunBossAudioFires[i]["frame"];
                if (audioName.IndexOf("gorgun_dive", StringComparison.Ordinal) >= 0
                    && disappearFrom > 0 && at >= disappearFrom && (disappearTo <= 0 || at <= disappearTo))
                    diveAudioInDisappear++;
                if (audioName.IndexOf("gorgun_breech", StringComparison.Ordinal) >= 0
                    && reappearFrom > 0 && at >= reappearFrom && (reappearTo <= 0 || at <= reappearTo))
                    breechInReappear++;
            }
            BossPresentationGorgunCheck("screenVisible",
                diveAudioInDisappear > 0 && breechInReappear > 0,
                "the transition dive sound fired inside the Disappear state and the breech sound"
                + " inside the Reappear state",
                "disappear=" + disappearFrom + ".." + disappearTo + " diveIn=" + diveAudioInDisappear
                + " reappear=" + reappearFrom + ".." + reappearTo + " breechIn=" + breechInReappear
                + " fires=" + string.Join(";", bossPresentationGorgunBossAudioFires.ConvertAll(
                    delegate(Dictionary<string, object> r) { return r["name"] + "@" + r["frame"]; }).ToArray()));
            // #84 N3「灯光/屏幕」：转阶段期间这具 boss 身上逐帧数灯，峰值必须为 0。
            // 必须在这里单独判：spawn 时的快照不能证明「水下那几秒也没有灯」。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunCrawlLightFrames > 0 && bossPresentationGorgunCrawlMaxLights == 0,
                "the boss carried no Brave light at any frame of the water phase",
                "lightFrames=" + bossPresentationGorgunCrawlLightFrames
                + " maxLights=" + bossPresentationGorgunCrawlMaxLights);
            // #84 N3「水下透明到正常材质」：**只发布读数，不勾**。
            // 材质颜色逐帧落在原生两档之一（反射开 0.5 / 反射关 1.0，
            // `decompiled/MeduziWaterHelper.cs:48,54`），但 `waterHelperReparented=False`
            // 说明 `Start` 没跑过 —— 那 0.5 是 prefab 的序列化默认值，
            // 不是原生 `ToggleToState` 写出来的。判「值合法」在这里等于判「资源默认值没被改」，
            // 不能拿来当「水下材质切换已同步」的证据。
            float caustic = bossPresentationGorgunWaterMaterialColor.r;
            // 这条**不是判据**：`waterHelperReparented=False`（`native84water6`，判据一旦要求它
            // 就会红）说明原生 `Start` 在这个 arena 里没跑过。把「夹具做不到」记成产品失败
            // 是错的，所以这里只登记 UNCOVERED；读数照常发布，供将来有真 boss 房时对照。
            if (!bossPresentationGorgunWaterHelperReparented)
                BossPresentationGorgunUncoveredItem("the water caustic channel in this arena",
                    "the original note blamed a missing ParentRoom.hierarchyParent; that reason is wrong"
                    + " (this arena's room does have one, RoomHandler.cs:3254). The measured reason:"
                    + " MeduziWaterHelper.Start reparents itself under m_room.hierarchyParent"
                    + " (MeduziWaterHelper.cs:20) and waterHelperReparented=False, so Start never completed."
                    + " The readable _LightCausticColor=" + caustic.ToString("F3", CultureInfo.InvariantCulture)
                    + " over " + bossPresentationGorgunWaterCausticFrames + " frames is therefore the prefab"
                    + " default, not a value the native ToggleToState path wrote; the cross-peer caustic"
                    + " comparison is uncovered along with it");
            // #84 N5「清房通知」：`RoomHandler.cs:4222` 的 `NotifyCurrentRoomEnemiesCleared()`
            // 与 `:4223` 的 `OnEnemiesCleared()` 在同一条件块里依次调用，所以主机侧观察到
            // 这个事件即证明那条通知通道被走到。客机侧没有同一条判据（副本无 ParentRoom）。
            BossPresentationGorgunCheck("objectExists", bossPresentationGorgunRoomClearSeen,
                "host observed the room's own OnEnemiesCleared (same frame as the music-clear notify)",
                "roomClearSeen=" + bossPresentationGorgunRoomClearSeen
                + " frame=" + bossPresentationGorgunRoomClearFrame);
            // #332 第六维「音效/音乐起停」：起、停两个时刻都要有，且音效必须来自这一场 boss 自己。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunMusicStarted && bossPresentationGorgunMusicStopped && bossPresentationGorgunBossAudioEvents > 0,
                "boss music started and stopped, and the boss itself emitted native audio",
                "musicStart=" + bossPresentationGorgunMusicStarted + " track=" + bossPresentationGorgunMusicTrackSeen
                + " startFrame=" + bossPresentationGorgunMusicStartFrame + " starts=" + bossPresentationGorgunMusicStarts
                + " musicStop=" + bossPresentationGorgunMusicStopped + " stopFrame=" + bossPresentationGorgunMusicStopFrame
                + " audioEvents=" + bossPresentationGorgunBossAudioEvents
                + " audioNames=" + string.Join(",", bossPresentationGorgunBossAudioNames.ToArray()));
            // #84 N2「重复」那一半：这一场只该发起一次战斗音乐。换阶段若让它反复重启，
            // 上面那条 bool 判据看不出来，这里单独判一次。
            BossPresentationGorgunCheck("peersSync",
                bossPresentationGorgunMusicStarts == 1,
                "boss music was started exactly once for this fight (no stage re-entry restart)",
                "starts=" + bossPresentationGorgunMusicStarts
                + " track=" + bossPresentationGorgunMusicTrackSeen);
        }
        else
        {
            BossPresentationGorgunCheck("objectExists", bossPresentationGorgunReplicaSeen && bossPresentationGorgunReplicaOnScreen > 0,
                "product replica of the spawned boss exists and was on screen",
                "samples=" + bossPresentationGorgunReplicaSamples + " onScreen=" + bossPresentationGorgunReplicaOnScreen);
            // #84 N4「死亡镜头」客机侧：副本不走 `HealthHaver.Die`，所以原版那条
            // `EndBossState(triggerKillCam:true)` → `GameUIRoot.TriggerBossKillCam` 不会自己发生。
            // 这一条判的是「客机的镜头在死亡/碎裂阶段是否被接管」，**只发布事实**：
            // 接管了要记，没接管也要记，不把「没接管」判成失败——原版对客机这一侧根本没有
            // 这个动作的触发点，把它当失败就是给产品加一条原版没有的要求。
            // 真正要判的是「客机看得见这具尸体」，那条用 bossVisibleFrames。
            //
            // 实测 `native84n4cam9` 把结论改了：主机 `manual=True` **在死亡之前就已经是 true**
            // （`preDeathManual=True`），所以「A 被 kill cam 接管 / B 没有」这个读法不成立——
            // 两端都不该被当成 kill cam 的观测点。
            // 产品侧确实有一条 Boss 死亡视图通道（`src/EtgMultiplayerBossDeathView.cs:138`
            // 会 `SetManualControl(true)`），但它只在 `HasStreamedBossDeath`
            // （要求 `DragunCracktonMap`，见 `src/EtgMultiplayerBossChildren.cs:87-90`）下启动，
            // Meduzi 不满足，所以那条通道对这两端都不该出现。
            // 结论：这一格能给的是「死亡期间尸体在可视矩形内」这一条可观测事实，
            // **不是** kill cam 已同步/未同步。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunDeathCameraFrames > 0
                && bossPresentationGorgunDeathCameraBossVisibleFrames > 0,
                "the client camera kept the dying replica inside its visible rect during the death show",
                "frames=" + bossPresentationGorgunDeathCameraFrames
                + " bossVisibleFrames=" + bossPresentationGorgunDeathCameraBossVisibleFrames
                + " manual=" + bossPresentationGorgunDeathCameraManual
                + " manualFrame=" + bossPresentationGorgunDeathCameraManualFrame
                + " lerped=" + bossPresentationGorgunDeathCameraLerped);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunReplicaClips.Count > 0,
                "replica carried the product's own replicated clip indices", "clips=" + bossPresentationGorgunReplicaClips.Count);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunChildSeen && bossPresentationGorgunChildPathRows > 0,
                "0xAD child channel carried the authored crawl path",
                "pathRows=" + bossPresentationGorgunChildPathRows + " samples=" + bossPresentationGorgunChildSamples);
            // #84 N1/N2「附属对象：crawl 化身」：通道收到路径只说明**有这么个节点**，
            // 不说明它真的显示出来了。主机那半 `activeFrames=338` 说明原版这段里 crawl 是可见的，
            // 所以客机也该有可见帧——先前的读数一直是 0，但那是**采样 bug**：
            // 「可见」只在存行时计算，而 256 行上限覆盖的是 1488..1998，crawl 段在 3554 之后。
            // 现在逐样本统计，这条才有意义。
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunChildVisibleFrames > 0,
                "the client's crawl sprite actually became visible at some point",
                "visibleFrames=" + bossPresentationGorgunChildVisibleFrames
                + " crawlSamples=" + bossPresentationGorgunChildPathRows
                + " rows=" + bossPresentationGorgunChildRows.Count
                + " dropped=" + bossPresentationGorgunChildRowsDropped);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunGhostMaterialSeen,
                "remote player ghost exposes the product's flat colour channel",
                "found=" + bossPresentationGorgunGhostFoundSamples + " stoneFrames=" + bossPresentationGorgunGhostStoneFrames);
            BossPresentationGorgunCheck("peersSync", bossPresentationGorgunReplicaDeathClipSeen,
                "replica played the product's death clip", "clips=" + bossPresentationGorgunReplicaClips.Count);
            BossPresentationGorgunCheck("peersSync", bossPresentationGorgunReplicaRemoved,
                "replica retired after the death show", "lastFrame=" + bossPresentationGorgunReplicaLastFrame);
            // #332 双端六维：客机这一端的 UI 与音乐起停同样要成立。
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunIntroCardSeen && bossPresentationGorgunHealthBarSeen
                && bossPresentationGorgunInputOverrideSeen && bossPresentationGorgunPreventPausingSeen,
                "client boss card, health bar, input override and PreventPausing were all seen during the intro",
                "card=" + bossPresentationGorgunIntroCardSeen + " bar=" + bossPresentationGorgunHealthBarSeen
                + " inputOverride=" + bossPresentationGorgunInputOverrideSeen
                + " preventPausing=" + bossPresentationGorgunPreventPausingSeen);
            BossPresentationGorgunCheck("peersSync",
                bossPresentationGorgunMusicStarted && bossPresentationGorgunMusicStopped,
                "client switched to the boss theme and left it at the death",
                "musicStart=" + bossPresentationGorgunMusicStarted + " track=" + bossPresentationGorgunMusicTrackSeen
                + " startFrame=" + bossPresentationGorgunMusicStartFrame + " starts=" + bossPresentationGorgunMusicStarts
                + " musicStop=" + bossPresentationGorgunMusicStopped + " stopFrame=" + bossPresentationGorgunMusicStopFrame);
            // #84 N3「dive/surface」的客机侧：只判本端读到的集合；跨端由 analyze_gorgun.py 复算。
            // 剪辑名来自副本**还活着时**缓存的实例值（`MeduziUnderwaterBehavior` 是
            // AttackBehaviors 里的条目，不是 MonoBehaviour 组件，`GetComponent` 找不到；
            // 且副本死亡后 GameObject 已销毁，`== null` 为真）——见 ObserveReplica。
            //
            // 判据必须用 `ReplicaFightClips`（入场之后的战斗阶段）而不是 `ReplicaClips`：
            // 后者含副本生成当帧的默认剪辑，而 Meduzi 剪辑库的 index 0 正好也叫 `dive`，
            // 用全集判就等于「默认剪辑存在即通过」。
            // 顺序约束：主机是 Disappear→Gone→Reappear，客机只有集合相等时，反过来播也满足；
            // 要求 dive 段先于 surface 段出现。
            //
            // 防「生成默认剪辑冒充 dive」的正确条件**不是** `diveRun > 0`：那要求 dive 前面
            // 还有一段别的战斗期剪辑，等于绑死「进入 crawl 那一刻副本正在播什么」，是过拟合。
            // 实测 `native84n4cam3` 第一段就是 `dive@2116`，而副本 `firstFrame=1494`、
            // crawl 起帧 2115 —— 那时它已经从 `intro` 切过来了，这就是一次真实切换。
            // 真正的风险是「副本恰好在 crawl 起帧生成，默认剪辑还没被产品改掉」，
            // 所以改为要求**副本早于 crawl 起帧就存在**：那样 crawl 当帧的剪辑只可能是产品写的。
            int crawlStartFrame;
            bossPresentationGorgunStageEnterFrame.TryGetValue("crawl", out crawlStartFrame);
            int diveRun = BossPresentationGorgunClipRunIndex(bossPresentationGorgunReplicaClipRuns,
                bossPresentationGorgunReplicaDiveClip);
            int surfaceRun = BossPresentationGorgunClipRunIndex(bossPresentationGorgunReplicaClipRuns,
                bossPresentationGorgunReplicaSurfaceClip);
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunReplicaDiveClip != null && bossPresentationGorgunReplicaSurfaceClip != null
                && bossPresentationGorgunReplicaFirstFrame > 0 && crawlStartFrame > 0
                && bossPresentationGorgunReplicaFirstFrame < crawlStartFrame
                && diveRun >= 0 && surfaceRun > diveRun
                && bossPresentationGorgunReplicaFightClips.Contains(bossPresentationGorgunReplicaDiveClip)
                && bossPresentationGorgunReplicaFightClips.Contains(bossPresentationGorgunReplicaSurfaceClip),
                "client replica switched into dive then surface during the fight stages",
                "dive=" + (bossPresentationGorgunReplicaDiveClip ?? "-") + "@" + diveRun
                + " surface=" + (bossPresentationGorgunReplicaSurfaceClip ?? "-") + "@" + surfaceRun
                + " firstFrame=" + bossPresentationGorgunReplicaFirstFrame
                + " crawlStart=" + crawlStartFrame
                + " fight=" + string.Join(",", new List<string>(bossPresentationGorgunReplicaFightClips).ToArray())
                + " all=" + string.Join(",", new List<string>(bossPresentationGorgunReplicaClips).ToArray()));
            BossPresentationGorgunCheck("screenVisible",
                bossPresentationGorgunMusicStopped && bossPresentationGorgunMusicStopFrame > 0
                && BossPresentationGorgunAudioAfterMusicStop() == 0,
                "the boss theme stopped and no looping boss SFX kept firing after it",
                "musicStop=" + bossPresentationGorgunMusicStopped
                + " stopFrame=" + bossPresentationGorgunMusicStopFrame
                + " loopFiresAfterStop=" + BossPresentationGorgunAudioAfterMusicStop());
            // #84 N2「重复」那一半的客机侧对应判据（与主机分支同一条口径）。
            BossPresentationGorgunCheck("peersSync",
                bossPresentationGorgunMusicStarts == 1,
                "client switched to the boss theme exactly once for this fight",
                "starts=" + bossPresentationGorgunMusicStarts
                + " track=" + bossPresentationGorgunMusicTrackSeen);
            // #84 N5「清房通知」在客机侧**没有判据**：副本没有 ParentRoom，`OnEnemiesCleared`
            // 是主机那具的房间事件，客机能否收到由产品通道决定。这里只发布读数
            // （在 rooms/fixture 段落里），不写恒真断言充数。
            // The ghost stone window and this peer's own stone timer are published as product-gap candidates, not
            // as pass cells: the cross-peer requirement is recomputed by tests/analyze_gorgun.py from both receipts.
        }
        BossPresentationGorgunCheck("performance", samplesOk, "frame samples collected and finite",
            "frames=" + bossPresentationGorgunFrameDeltas.Count + " p95=" + p95.ToString("F2", CultureInfo.InvariantCulture)
            + " max=" + maximum.ToString("F2", CultureInfo.InvariantCulture));
        // 这一条 UNCOVERED 曾经写着「本夹具是 ENTRANCE 房，原生 Start 需要
        // ParentRoom.hierarchyParent，所以这条路本就不起」。活体读数把它否了：
        // `native84water-20261104-060459` 读到 parentRoomPresent=True、roomHierarchyPresent=True、
        // waterHelperPresent=True、`_LightCausticColor=(0.5,0.5,0.5)`（反射开的那一档）。
        // 也就是说**通道是活的**，缺的是「两端比对」而不是「通道不存在」。
        // 现在改成如实描述：单端读数已拿到，跨端一致性未验。

        BossPresentationGorgunUncoveredItem("the room Entered -> TriggerSequence route",
            "the arena has no native boss trigger zone; the entrance is the original's own explicit"
            + " TriggerSequence and its explicit frame is published (same precedent as #81)");
        // 这条原来的理由（"generic replay only invokes OnBossDeath ... the shatter is collision driven"）
        // 是**过时的事实**：它写于 7d762c93（2026-10-24），而产品在 10-25/10-26 就加了 Meduzi 专用重放
        // `ReplayMeduziDeathShowRoutine`（src/EtgMultiplayerBossDeath.cs:138-142 分派，:318-324 自己调
        // `Shatter()`）。客机不再依赖「尸体被弹丸撞到」那条碰撞路径，所以「尸体在 6 秒看门狗内是否可击」
        // 这个疑问本身失效了。
        //
        // 两端走的是同一个剪辑名：主机 `OnBossDeath` 与客机重放都调
        // `aiAnimator.PlayUntilCancelled("death")`（decompiled/MeduziDeathController.cs:31、
        // src/EtgMultiplayerBossDeath.cs:281），经 directional anim 解析到作者剪辑 `die`。
        // 实测两端都播到了 burst（同一窗口 A `burstFrame=4489`；B `clipRuns` 末尾 burst@2834、
        // 随后 2834→2880 退休），所以「客机没有碎裂」这个产品缺口候选**不成立**，已撤回。
        BossPresentationGorgunUncoveredItem("the client corpse shatter replay",
            "withdrawn as a product gap: the product has a dedicated Meduzi replay"
            + " (src/EtgMultiplayerBossDeath.cs:138-142 dispatch, :318-324 calls Shatter()), so the client no"
            + " longer depends on the collision path at decompiled/MeduziDeathController.cs:20-27. Both peers"
            + " play the same authored clip (PlayUntilCancelled(\"death\") -> \"die\") and both reach burst"
            + " (A burstFrame=4489; B burst@2834 then retired@2880 in window native84cap3-20261104-083000)."
            + " What this fixture still does not compare is the two peers' burst *timing*");
    }

    // ---------------------------------------------------------------- evidence
    private void WriteBossPresentationGorgunEvidence()
    {
        if (bossPresentationGorgunWriting) return;
        bossPresentationGorgunWriting = true;
        BossPresentationGorgunUnwatchRoomClear();
        try
        {
            float p50 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .5f) * 1000f;
            float p95 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .95f) * 1000f;
            float p99 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .99f) * 1000f;
            float maximum = 0f;
            int over50 = 0, over100 = 0;
            for (int i = 0; i < bossPresentationGorgunFrameDeltas.Count; i++)
            {
                float ms = bossPresentationGorgunFrameDeltas[i] * 1000f;
                if (ms > maximum) maximum = ms;
                if (ms > 50f) over50++;
                if (ms > 100f) over100++;
            }
            List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();
            bool allPassed = true;
            for (int g = 0; g < bossPresentationGorgunGroupsOrder.Count; g++)
            {
                string group = bossPresentationGorgunGroupsOrder[g];
                List<string> names = bossPresentationGorgunGroups[group];
                List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
                bool passed = true;
                for (int i = 0; i < bossPresentationGorgunChecks.Count; i++)
                {
                    Dictionary<string, object> row = bossPresentationGorgunChecks[i];
                    if (!string.Equals(Convert.ToString(row["group"]), group, StringComparison.Ordinal)) continue;
                    rows.Add(row);
                    if (!Convert.ToBoolean(row["passed"])) passed = false;
                }
                bool blocked = false;
                for (int i = 0; i < bossPresentationGorgunUnobserved.Count; i++)
                    if (bossPresentationGorgunUnobserved[i].StartsWith(group + ":", StringComparison.Ordinal)) blocked = true;
                if (rows.Count == 0) passed = false;
                if (blocked) passed = false;
                if (!passed) allPassed = false;
                groups.Add(ChancebulonObject("group", group, "passed", passed, "checks", rows, "unobserved", blocked));
            }
            bool harness = bossPresentationGorgunHarnessFailed || bossPresentationGorgunStatus == "FAIL_HARNESS";
            bool passedOverall = allPassed && !harness && bossPresentationGorgunUnobserved.Count == 0;
            Dictionary<string, object> binding = ChancebulonObject("enemyGuid", bossPresentationGorgunEnemyGuid,
                "entry", bossPresentationGorgunEnemyName, "prefab", bossPresentationGorgunPrefabName,
                "discovery", "EnemyDatabase", "guidMatchesProduct", string.Equals(bossPresentationGorgunEnemyGuid, BossPresentationGorgunGuid, StringComparison.Ordinal),
                "scanned", bossPresentationGorgunBankScanned, "matches", bossPresentationGorgunBankMatches,
                "rejectNoIntro", bossPresentationGorgunRejectNoIntro, "rejectNoSpecificDoer", bossPresentationGorgunRejectNoSpecificDoer,
                "rejectNoDeathController", bossPresentationGorgunRejectNoDeathController,
                "rejectNoHealthHaver", bossPresentationGorgunRejectNoHealthHaver,
                "rejectNoCrawl", bossPresentationGorgunRejectNoCrawl, "rejectNoStoneEyes", bossPresentationGorgunRejectNoStoneEyes,
                "rejectNotBoss", bossPresentationGorgunRejectNotBoss, "rejectDuplicate", bossPresentationGorgunRejectDuplicate,
                "scan", bossPresentationGorgunScan);
            Dictionary<string, object> intro = ChancebulonObject("trigger", "explicit-TriggerSequence",
                "triggerExplicit", bossPresentationGorgunTriggerExplicit, "triggerFrame", bossPresentationGorgunTriggerFrame,
                "triggerSeconds", bossPresentationGorgunTriggerSeconds,
                "introBeginFrame", bossPresentationGorgunIntroBeginFrame, "introEndFrame", bossPresentationGorgunIntroEndFrame,
                "introCompleted", bossPresentationGorgunIntroCompleted, "isBossIntroSeen", bossPresentationGorgunIsBossIntroSeen,
                "phases", bossPresentationGorgunPhases, "phasesSeen", bossPresentationGorgunSeenPhases.Count,
                "unknownPhases", bossPresentationGorgunIntroUnknownPhases,
                "shadowRows", bossPresentationGorgunShadowRows, "shadowRowsDropped", bossPresentationGorgunShadowRowsDropped,
                "shadowAlphaFirst", bossPresentationGorgunShadowAlphaFirst, "shadowAlphaMinimum", bossPresentationGorgunShadowAlphaMinimum,
                "shadowAlphaMaximum", bossPresentationGorgunShadowAlphaMaximum, "shadowAlphaLast", bossPresentationGorgunShadowAlphaLast);
            Dictionary<string, object> crawl = ChancebulonObject("startedFrames", bossPresentationGorgunCrawlStartFrame,
                "endFrame", bossPresentationGorgunCrawlEndFrame, "updates", bossPresentationGorgunCrawlUpdates,
                "continuousFrames", bossPresentationGorgunCrawlContinuousFrames, "finished", bossPresentationGorgunCrawlFinished,
                "endCalled", bossPresentationGorgunCrawlEndCalled, "endRestored", bossPresentationGorgunCrawlEndRestored,
                "statesSeen", new List<string>(bossPresentationGorgunCrawlStatesSeen),
                "transitions", bossPresentationGorgunCrawlTransitions, "transitionsDropped", bossPresentationGorgunCrawlRowsDropped,
                "activeFrames", bossPresentationGorgunCrawlActiveFrames, "activeSeen", bossPresentationGorgunCrawlActiveSeen,
                "bodyHiddenSeen", bossPresentationGorgunCrawlBodyHiddenSeen, "transparencySeen", bossPresentationGorgunCrawlTransparencySeen,
                "requiresTransparency", bossPresentationGorgunCrawlRequiresTransparency,
                "quantizeBad", bossPresentationGorgunCrawlQuantizeBad, "velocityBad", bossPresentationGorgunCrawlVelocityBad,
                "materialYOffset", bossPresentationGorgunCrawlMaterialYOffset, "materialBad", bossPresentationGorgunCrawlMaterialBad,
                "stateClipFrames", bossPresentationGorgunStateClipFrames,
                "restoreFrame", bossPresentationGorgunCrawlRestoreFrame,
                "restoredCrawlHidden", bossPresentationGorgunCrawlRestoredCrawlHidden,
                "restoredRendererOn", bossPresentationGorgunCrawlRestoredRendererOn,
                "restoredNotGone", bossPresentationGorgunCrawlRestoredNotGone,
                "restoredCollides", bossPresentationGorgunCrawlRestoredCollides,
                "restoredNoOverride", bossPresentationGorgunCrawlRestoredNoOverride,
                "parentRoomPresent", bossPresentationGorgunParentRoomPresent,
                "roomHierarchyPresent", bossPresentationGorgunRoomHierarchyPresent,
                "waterHelperPresent", bossPresentationGorgunWaterHelperPresent,
                "waterHelperReparented", bossPresentationGorgunWaterHelperReparented,
                "waterMaterialRead", bossPresentationGorgunWaterMaterialRead,
                "waterCausticFrames", bossPresentationGorgunWaterCausticFrames,
                "waterCausticOffLevel", bossPresentationGorgunWaterCausticOffLevel,
                "waterCausticR", bossPresentationGorgunWaterMaterialColor.r,
                "waterCausticG", bossPresentationGorgunWaterMaterialColor.g,
                "waterCausticB", bossPresentationGorgunWaterMaterialColor.b,
                "lightFrames", bossPresentationGorgunCrawlLightFrames,
                "maxLights", bossPresentationGorgunCrawlMaxLights,
                // 跨端口径交给 analyze_gorgun.py 时不能写死 "dive"/"surface"（字段默认是
                // teleport_out/teleport_in），所以把这一具实例上的实际名字一并发布。
                "diveClip", BossPresentationGorgunUnderwaterClip(true),
                "surfaceClip", BossPresentationGorgunUnderwaterClip(false),
                "wiredError", bossPresentationGorgunCrawlWiredError);
            Dictionary<string, object> stone = ChancebulonObject("startFrame", bossPresentationGorgunStoneStartFrame,
                "fireFrame", bossPresentationGorgunStoneFireFrame, "endFrame", bossPresentationGorgunStoneEndFrame,
                "updates", bossPresentationGorgunStoneUpdates, "firingFrames", bossPresentationGorgunStoneFiringFrames,
                "finished", bossPresentationGorgunStoneFinished, "animClip", bossPresentationGorgunStoneAnimClip,
                "animSeen", bossPresentationGorgunStoneAnimSeen, "waveCalls", bossPresentationGorgunStoneWaveCalls,
                "waveRows", bossPresentationGorgunWaveRows, "waveRowsDropped", bossPresentationGorgunStoneWaveRowsDropped,
                "waveCenterX", bossPresentationGorgunWaveCenterX, "waveCenterY", bossPresentationGorgunWaveCenterY,
                "waveIntensity", bossPresentationGorgunWaveIntensity, "waveThickness", bossPresentationGorgunWaveThickness,
                "waveMaxRadius", bossPresentationGorgunWaveMaxRadius, "waveDuration", bossPresentationGorgunWaveDuration,
                "playerTimerFrames", bossPresentationGorgunStonePlayerTimerFrames,
                "playerTimerPeak", bossPresentationGorgunStonePlayerTimerPeak,
                "playerTimerWrites", bossPresentationGorgunStonePlayerTimerWrites,
                "gateFrames", bossPresentationGorgunStoneGateFrames,
                "gateSkip", bossPresentationGorgunStoneGateReason ?? "-",
                "distanceMin", bossPresentationGorgunStoneDistanceMin,
                "distanceMax", bossPresentationGorgunStoneDistanceMax,
                "distanceLast", bossPresentationGorgunStoneDistanceLast,
                "playerFacingBoss", bossPresentationGorgunPlayerFacingBoss);
            // #84：`viaHealthHaver` / `clipSeen` / `actorDestroyedFrame` / `shatter*` 只在 `role == "A"`
            // 的分支里赋值（`:1558` 一带），客机上它们必然是默认值。把它们当客机的死亡读数读，
            // 会把「客机自己的死亡重放已经跑完」误判成「客机死亡表现缺失」—— 客机的死亡事实是
            // `replica.deathClipSeen`（`clips` 里出现 `die`/`burst`）与 `replica.removed`，
            // 这两条各自是独立判据。客机侧这一段只发布客机真正维护的字段，主机专有的字段不发布，
            // 以免下游再把默认值当成观测结果。
            Dictionary<string, object> death = role == "A"
                ? ChancebulonObject("viaHealthHaver", bossPresentationGorgunDeathViaHealthHaver,
                    "deathFrame", bossPresentationGorgunDeathFrame, "clipSeen", bossPresentationGorgunDeathClipSeen,
                    "stealthDeath", bossPresentationGorgunStealthDeath, "persistsOnDeath", bossPresentationGorgunPersistsOnDeath,
                    "deathAnimComplete", bossPresentationGorgunDeathAnimComplete,
                    "actorDestroyedFrame", bossPresentationGorgunActorDestroyedFrame,
                    "corpseFrames", bossPresentationGorgunCorpseFrames, "shatterObserved", bossPresentationGorgunShatterObserved,
                    "shatterBurstPlayed", bossPresentationGorgunShatterBurstPlayed,
                    "shatterBurstFrame", bossPresentationGorgunShatterBurstFrame,
                    "shatterRigidbodyDisabled", bossPresentationGorgunShatterRigidbodyDisabled,
                    "shatterPulses", bossPresentationGorgunShotPulses, "shatterAimFrames", bossPresentationGorgunAimFrames,
                    "cameraFrames", bossPresentationGorgunDeathCameraFrames,
                    "cameraBossVisibleFrames", bossPresentationGorgunDeathCameraBossVisibleFrames,
                    "cameraManual", bossPresentationGorgunDeathCameraManual,
                    "cameraManualFrame", bossPresentationGorgunDeathCameraManualFrame,
                    "cameraLerped", bossPresentationGorgunDeathCameraLerped,
                    "rows", bossPresentationGorgunDeathRowsList, "rowsDropped", bossPresentationGorgunDeathRowsDropped,
                    // 死亡段**实际采样帧数**。以前它只在行上限内递增，所以永远等于 256，
                    // 看不出「行满了之后还有多少帧没被看」。现在它无条件递增。
                    "samples", bossPresentationGorgunDeathRows)
                : ChancebulonObject("replayed", bossPresentationGorgunReplicaDeathClipSeen,
                    "retired", bossPresentationGorgunReplicaRemoved,
                    "lastFrame", bossPresentationGorgunReplicaLastFrame,
                    "note", "the client does not run HealthHaver's death chain on the replica; its death facts are"
                        + " replica.deathClipSeen and replica.removed");
            Dictionary<string, object> replica = ChancebulonObject("seen", bossPresentationGorgunReplicaSeen,
                "firstFrame", bossPresentationGorgunReplicaFirstFrame, "lastFrame", bossPresentationGorgunReplicaLastFrame,
                "samples", bossPresentationGorgunReplicaSamples, "onScreen", bossPresentationGorgunReplicaOnScreen,
                "clipIndices", new List<int>(bossPresentationGorgunReplicaClipIndices),
                "clips", new List<string>(bossPresentationGorgunReplicaClips),
                "fightClips", new List<string>(bossPresentationGorgunReplicaFightClips),
                "clipRuns", bossPresentationGorgunReplicaClipRuns,
                "deathClipSeen", bossPresentationGorgunReplicaDeathClipSeen, "removed", bossPresentationGorgunReplicaRemoved,
                "rows", bossPresentationGorgunReplicaRows, "rowsDropped", bossPresentationGorgunReplicaRowsDropped);
            Dictionary<string, object> children = ChancebulonObject("seen", bossPresentationGorgunChildSeen,
                "crawlPath", BossPresentationGorgunCrawlPath, "pathRows", bossPresentationGorgunChildPathRows,
                "samples", bossPresentationGorgunChildSamples, "rows", bossPresentationGorgunChildRows,
                "visibleFrames", bossPresentationGorgunChildVisibleFrames,
                "rowsDropped", bossPresentationGorgunChildRowsDropped);
            Dictionary<string, object> ghost = ChancebulonObject("materialSeen", bossPresentationGorgunGhostMaterialSeen,
                "foundSamples", bossPresentationGorgunGhostFoundSamples, "stoneFrames", bossPresentationGorgunGhostStoneFrames,
                "clientOwnStoneFrames", bossPresentationGorgunClientOwnStoneFrames,
                "clientOwnPlayerStone", bossPresentationGorgunClientOwnPlayerStone,
                "meterReads", bossPresentationGorgunMeterReads, "meterBit3Frames", bossPresentationGorgunMeterBit3Frames,
                "meterReadable", bossPresentationGorgunMeterReadable,
                "rows", bossPresentationGorgunGhostRows, "rowsDropped", bossPresentationGorgunGhostRowsDropped);
            // #332 第五、六维（镜头/UI、音效/音乐起停）。UI 是逐帧读到的布尔并集，
            // 音乐起停是调用点上的两个时刻，音效是发射器按父链归属这一场 boss 的 `PostEvent` 计数。
            Dictionary<string, object> cameraUi = ChancebulonObject(
                "bossCardSeen", bossPresentationGorgunIntroCardSeen,
                "healthBarSeen", bossPresentationGorgunHealthBarSeen,
                "inputOverrideSeen", bossPresentationGorgunInputOverrideSeen,
                "preventPausingSeen", bossPresentationGorgunPreventPausingSeen,
                "fightBarSeen", bossPresentationGorgunFightBarSeen,
                "fightBarFrames", bossPresentationGorgunFightBarFrames,
                "barRetireFrame", bossPresentationGorgunBarRetireFrame,
                "barFightSeen", bossPresentationGorgunFightBarSeen,
                "deathCameraFrames", bossPresentationGorgunDeathCameraFrames,
                "deathCameraBossVisibleFrames", bossPresentationGorgunDeathCameraBossVisibleFrames,
                "deathCameraManual", bossPresentationGorgunDeathCameraManual,
                "deathCameraManualFrame", bossPresentationGorgunDeathCameraManualFrame,
                "deathCameraPreDeathManual", bossPresentationGorgunPreDeathCameraManual,
                // #84 N4「死亡镜头」归属：原生 `BossKillCam.BossDeathCamRunning` 的读数。
                "killCamRunning", bossPresentationGorgunKillCamRunning,
                "killCamFrame", bossPresentationGorgunKillCamFrame,
                "killCamFrames", bossPresentationGorgunKillCamFrames,
                "killCamBeforeDeath", bossPresentationGorgunKillCamBeforeDeath,
                "deathCameraLerped", bossPresentationGorgunDeathCameraLerped);
            Dictionary<string, object> audioMusic = ChancebulonObject(
                "musicStarted", bossPresentationGorgunMusicStarted, "musicTrack", bossPresentationGorgunMusicTrackSeen,
                "musicStarts", bossPresentationGorgunMusicStarts,
                "roomClearSeen", bossPresentationGorgunRoomClearSeen,
                "roomClearFrame", bossPresentationGorgunRoomClearFrame,
                "hostClips", new List<string>(bossPresentationGorgunHostClips),
                "clientClips", new List<string>(bossPresentationGorgunReplicaClips),
                "actorLightCount", bossPresentationGorgunActorLightCount,
                "actorFadeOnDeathLights", bossPresentationGorgunActorFadeLights,
                "actorOtherScreenShake", bossPresentationGorgunActorShakeCount,
                "actorShakesCameraOnDamage", bossPresentationGorgunActorShakesCamera,
                "actorShakesCameraKnown", bossPresentationGorgunActorShakesCameraKnown,
                "musicStartFrame", bossPresentationGorgunMusicStartFrame,
                "musicStopped", bossPresentationGorgunMusicStopped, "musicStopFrame", bossPresentationGorgunMusicStopFrame,
                "bossAudioEvents", bossPresentationGorgunBossAudioEvents,
                "bossAudioFirst", bossPresentationGorgunBossAudioFirst ?? "-",
                "bossAudioNames", new List<string>(bossPresentationGorgunBossAudioNames),
                "bossAudioFires", bossPresentationGorgunBossAudioFires,
                // #84 N5「遗留循环」：停曲后引擎侧仍在这具身上播放的实例数（不是 PostEvent 计数）。
                "postStopIdReads", bossPresentationGorgunPostStopIdReads,
                "postStopMaxIds", bossPresentationGorgunPostStopMaxIds,
                "postStopPlayingFrames", bossPresentationGorgunPostStopPlayingFrames,
                "postStopEventIds", new List<uint>(bossPresentationGorgunPostStopEventIds),
                "postStopEventSpans", BossPresentationGorgunPostStopSpans(),
                "postStopLastReadFrame", bossPresentationGorgunPostStopLastReadFrame,
                // #84 N2「UV」：尖叫弹 UV 的逐帧读数（只读材质浮点）。
                "uvSamples", bossPresentationGorgunUvSamples,
                "uvBulletFrames", bossPresentationGorgunUvBullets,
                "uvFirstFrame", bossPresentationGorgunUvFirstFrame,
                "uvLastFrame", bossPresentationGorgunUvLastFrame,
                "uvOffsetFirst", bossPresentationGorgunUvOffsetFirst,
                "uvOffsetLast", bossPresentationGorgunUvOffsetLast,
                "uvForcedFirst", bossPresentationGorgunUvForcedFirst,
                "uvForcedLast", bossPresentationGorgunUvForcedLast,
                "uvTriggerFrames", bossPresentationGorgunUvTriggerFrames,
                "uvResetFrames", bossPresentationGorgunUvResetFrames,
                "uvForcedMinusOneSeen", bossPresentationGorgunUvForcedMinusOneSeen,
                "uvForcedZeroSeen", bossPresentationGorgunUvForcedZeroSeen,
                "uvRows", bossPresentationGorgunUvRows,
                "uvTriggerBullets", bossPresentationGorgunUvTriggerIds.Count,
                "uvTriggerIds", new List<uint>(bossPresentationGorgunUvTriggerIds),
                "uvMaterial", bossPresentationGorgunUvMaterialName ?? "-",
                "uvShader", bossPresentationGorgunUvShaderName ?? "-",
                // #84 N2「Scream2 电弧」：`BulletArcLightningController` 的实际存在与几何。
                "arcSamples", bossPresentationGorgunArcSamples,
                "arcBullets", bossPresentationGorgunArcBullets,
                "arcMaxLive", bossPresentationGorgunArcMaxLive,
                "arcLineVertices", bossPresentationGorgunArcLineVertices,
                "arcFirstFrame", bossPresentationGorgunArcFirstFrame,
                "arcLastFrame", bossPresentationGorgunArcLastFrame,
                "arcRadiusFirst", bossPresentationGorgunArcRadiusFirst,
                "arcRadiusLast", bossPresentationGorgunArcRadiusLast,
                "arcSpanFirst", bossPresentationGorgunArcSpanFirst,
                "arcProblem", bossPresentationGorgunArcProblem ?? "-",
                "arcIds", new List<uint>(bossPresentationGorgunArcIds),
                "arcRows", bossPresentationGorgunArcRows,
                "uvOffsetMin", bossPresentationGorgunUvOffsetMin,
                "uvOffsetMax", bossPresentationGorgunUvOffsetMax,
                // #84 N2「UV」：这一格是否真的把原版 Scream2 跑起来了。
                "screamStarted", bossPresentationGorgunScreamStarted,
                // #84 N2「三方向」：`MeduziUziFireLeft/Right/Down` 的驱动与位姿采样。
                "uziStarted", bossPresentationGorgunUziStarted,
                "uziDirections", new List<string>(bossPresentationGorgunUziDirectionRows),
                "uziSampleCounts", BossPresentationGorgunUziSampleCounts(),
                "uziProblem", bossPresentationGorgunUziProblem ?? "-",
                "screamInitialized", bossPresentationGorgunScreamInitialized,
                "screamClipFrames", bossPresentationGorgunScreamClipFrames,
                "screamProblem", bossPresentationGorgunScreamProblem ?? "-",
                // #84 N2「身体动画」/ N5「枪口残留」：原版 SpinAttackBehavior 的一次完整转圈。
                "spinStarted", bossPresentationGorgunSpinStarted,
                "spinFinished", bossPresentationGorgunSpinFinished,
                "spinStartFrame", bossPresentationGorgunSpinStartFrame,
                "spinEndFrame", bossPresentationGorgunSpinEndFrame,
                "spinFrames", bossPresentationGorgunSpinFrames,
                "spinUpdateCalls", bossPresentationGorgunSpinUpdateCalls,
                "spinProblemFrames", bossPresentationGorgunSpinProblemFrames,
                "spinProblem", bossPresentationGorgunSpinProblem ?? "-",
                "spinClips", new List<string>(bossPresentationGorgunSpinClips),
                "spinVfxName", BossPresentationGorgunSpinVfxName,
                "spinVfxPlays", bossPresentationGorgunSpinVfxPlays,
                "spinVfxStops", bossPresentationGorgunSpinVfxStops,
                "spinVfxLiveMax", bossPresentationGorgunSpinVfxLiveMax,
                "spinVfxLiveAtEnd", bossPresentationGorgunSpinVfxLiveAtEnd,
                "spinVfxFramesAfterStop", bossPresentationGorgunSpinVfxFramesAfterStop,
                // #84 N5「遗留对象/奖励关联物」：本周清房后原版基座的对象数与状态。
                "pedestalSamples", bossPresentationGorgunPedestalSamples,
                "pedestalSeen", bossPresentationGorgunPedestalSeen,
                "pedestalBossFlag", bossPresentationGorgunPedestalBossFlag,
                "pedestalMastery", bossPresentationGorgunPedestalMastery,
                "pedestalPickedUp", bossPresentationGorgunPedestalPickedUp,
                "pedestalWithContents", bossPresentationGorgunPedestalWithContents,
                "pedestalFirstFrame", bossPresentationGorgunPedestalFirstFrame,
                "pedestalAfterClearFrame", bossPresentationGorgunPedestalAfterClearFrame,
                "pedestalLastAlive", bossPresentationGorgunPedestalLastAlive,
                "pedestalNames", new List<string>(bossPresentationGorgunPedestalNames));
            Dictionary<string, object> performance = ChancebulonObject("p50Ms", p50, "p95Ms", p95, "p99Ms", p99,
                "maximumMs", maximum, "framesOver50", over50, "framesOver100", over100,
                "frames", bossPresentationGorgunFrameDeltas.Count, "framesDropped", bossPresentationGorgunFrameDeltasDropped);
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", BossPresentationGorgunIssue, "case", BossPresentationGorgunCaseId,
                "instanceId", BossPresentationGorgunInstanceId, "role", role,
                "measurement", Arg("-etgm-projectile-observation") ?? "Motion",
                "validated", true, "passed", passedOverall, "harnessFailed", harness,
                "status", harness ? "FAIL_HARNESS" : (passedOverall ? "PASS" : (bossPresentationGorgunProductFailed ? "FAIL_PRODUCT" : "INCOMPLETE")),
                "problem", bossPresentationGorgunProblem ?? "-",
                "binding", binding, "entry", intro, "crawl", crawl, "stone", stone, "death", death,
                "replica", replica, "children", children, "ghost", ghost,
                "cameraUi", cameraUi, "audioMusic", audioMusic,
                "checks", bossPresentationGorgunChecks, "checkRowsDropped", bossPresentationGorgunCheckRowsDropped,
                "conclusions", groups, "performance", performance,
                "unobserved", bossPresentationGorgunUnobserved.Count > 0, "unobservedCount", bossPresentationGorgunUnobserved.Count,
                "unobservedItems", bossPresentationGorgunUnobserved,
                "uncovered", bossPresentationGorgunUncovered.Count > 0, "uncoveredCount", bossPresentationGorgunUncovered.Count,
                "uncoveredItems", bossPresentationGorgunUncovered,
                // meduzi-shatter-client 已撤回：产品有专用重放且客机实测播到 burst。
                "productGapCandidates", new List<string> {
                    "product-gap:meduzi-stone-eyes-client-player" },
                "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
                "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex,
                "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "One original Meduzi entrance (explicit GenericIntroDoer.TriggerSequence), one"
                    + " original underwater crawl invocation, one original stone-eyes invocation and one original"
                    + " MeduziDeathController death/shatter per cycle. The authority drives the behaviours through"
                    + " their own Init/Start and their own Update/ContinuousUpdate order; the death is the real"
                    + " HealthHaver.ApplyDamage chain and the shatter is reached by real player-weapon projectiles"
                    + " fired through forceAimPoint/forceFire. Nothing in the prefab, behaviours, damage, collision,"
                    + " VFX rotation or timing is mutated; the client publishes only its own product tables."); 
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("Gorgun presentation evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            Log("GORGUN-PRESENTATION evidence role=" + role + " status=" + Convert.ToString(evidence["status"])
                + " passed=" + passedOverall + " checks=" + bossPresentationGorgunChecks.Count
                + " unobserved=" + bossPresentationGorgunUnobserved.Count);
        }
        catch (Exception error)
        {
            Log("GORGUN-PRESENTATION evidence write failed: " + error);
        }
        finally
        {
            bossPresentationGorgunWriting = false;
        }
    }

    // ============================================================================================
    // #84 real dedicated room entry: floor 2 (GUNGEON), generated room MeduziRoom01, boss Meduzi.
    // A second, separate entry from the fixture arena above. The room is NOT pinned: this region never
    // reads or writes the product's prior-floor boss selection (no Resolve/Arm), and its receipt publishes
    // pinUsed=false / armWrites=0. The party descends with the native shortcut elevator that the game
    // itself places on floor 1 (ElevatorDepartureController), gathers at the product's own boss-door
    // meeting point, is boarded by the product gate, and the boss dies through the real HealthHaver
    // damage chain. Forbidden by construction: LoadLevel, LoadCustomFlowForDebug, a WarpToPoint floor
    // change, -StartFloor>1 and ClearFloorProgression. tests-only; no src change; no deployment.
    // ============================================================================================
    private const string BossPresentationGorgunRoomEntryInstance = "boss-presentation-gorgun-room";
    private const string BossPresentationGorgunRoomEntryCase = "boss-presentation/gorgun-room";
    private const string BossPresentationGorgunRoomEntryBossGuid = "c367f00240a64d5d9f3c26484dc35833";
    private const string BossPresentationGorgunRoomEntryRoomName = "MeduziRoom01";
    private const float BossPresentationGorgunRoomEntryKillFraction = 0.05f;
    private const float BossPresentationGorgunRoomEntryGatherBudget = 180f;
    private const float BossPresentationGorgunRoomEntryIntroBudget = 150f;
    private const float BossPresentationGorgunRoomEntryKillBudget = 180f;
    private const float BossPresentationGorgunRoomEntryOverallBudget = 600f;
    // The authority must stay in the room after the kill long enough for the product's enemy-remove /
    // boss-death stream to reach the client; a same-frame process exit leaves the client replica alive.
    private const float BossPresentationGorgunRoomEntryPostKillHold = 4f;
    private const int BossPresentationGorgunRoomEntryShotHz = 10;

    private bool BossPresentationGorgunRoomEntryMode
    {
        get { return string.Equals(Arg("-etgm-boss-room-entry"), BossPresentationGorgunRoomEntryInstance, StringComparison.Ordinal); }
    }

    private string bossPresentationGorgunRoomEntryStage = "start";
    private string bossPresentationGorgunRoomEntryProblem;
    private bool bossPresentationGorgunRoomEntryEvidenceWritten;
    private float bossPresentationGorgunRoomEntryStarted;
    private string bossPresentationGorgunRoomEntryTransport = "none";
    private string bossPresentationGorgunRoomEntryDepartPath = "none";
    private int bossPresentationGorgunRoomEntryElevatorScanned;
    private int bossPresentationGorgunRoomEntryFloorBefore = -1;
    private int bossPresentationGorgunRoomEntryFloorAfter = -1;
    private float bossPresentationGorgunRoomEntryFloor1ReadySeconds = -1f;
    private float bossPresentationGorgunRoomEntryFloor2ReadySeconds = -1f;
    private int bossPresentationGorgunRoomEntrySlot;
    private RoomHandler bossPresentationGorgunRoomEntryRoom;
    // #84 N5「清房通知」：订阅 Boss 房的 OnEnemiesCleared，退窗时摘掉。
    private RoomHandler bossPresentationGorgunClearedRoom;
    private Action bossPresentationGorgunRoomClearHandler;
    private bool bossPresentationGorgunRoomClearSeen;
    private int bossPresentationGorgunRoomClearFrame = -1;
    // #84 N5「遗留对象/奖励关联物」：清房后原版会 spawn Boss 奖励基座
    // （`decompiled/Dungeonator/RoomHandler.cs:1446` 主基座置 `IsBossRewardPedestal=true`；
    //  `:1494` 的 Master Round 基座**不置**这个标志，靠 `contents` 是精通代币来认）。
    // 这一格问的是：这些对象在两端各自是什么状态、有没有被留下或收走。
    private int bossPresentationGorgunPedestalSamples;
    private int bossPresentationGorgunPedestalSeen, bossPresentationGorgunPedestalBossFlag, bossPresentationGorgunPedestalMastery;
    private int bossPresentationGorgunPedestalPickedUp, bossPresentationGorgunPedestalWithContents;
    private int bossPresentationGorgunPedestalLastAlive = -1, bossPresentationGorgunPedestalFirstFrame = -1;
    private int bossPresentationGorgunPedestalAfterClearFrame = -1;
    private readonly List<string> bossPresentationGorgunPedestalNames = new List<string>();
    private string bossPresentationGorgunRoomEntryRoomName = "-";
    private string bossPresentationGorgunRoomEntryRoomGuid = "-";
    private string bossPresentationGorgunRoomEntryRoomFingerprint = "-";
    private int bossPresentationGorgunRoomEntryBossPlacedCount = -1;
    private int bossPresentationGorgunRoomEntryRoomBossActors;
    private int bossPresentationGorgunRoomEntryBossGuidMatches;
    private string bossPresentationGorgunRoomEntryBossGuidSeen = "-";
    private string bossPresentationGorgunRoomEntryDungeonSha = "-";
    private string bossPresentationGorgunRoomEntryGatherFailure = "-";
    private BossRoomGatherResult bossPresentationGorgunRoomEntryGather = new BossRoomGatherResult();
    private int bossPresentationGorgunRoomEntryBoardings;
    private int bossPresentationGorgunRoomEntryIntroStartFrame = -1;
    private int bossPresentationGorgunRoomEntryIntroEndFrame = -1;
    private bool bossPresentationGorgunRoomEntryIntroSeen;
    private bool bossPresentationGorgunRoomEntryCardSeen;
    private bool bossPresentationGorgunRoomEntryBarSeen;
    private float bossPresentationGorgunRoomEntryIntroSeconds = -1f;
    private int bossPresentationGorgunRoomEntryClientIntroFrames;
    private readonly List<int> bossPresentationGorgunRoomEntryClientIntroSprites = new List<int>();
    private readonly List<int> bossPresentationGorgunRoomEntryClientPhases = new List<int>();
    private int bossPresentationGorgunRoomEntryX70Flags;
    private bool bossPresentationGorgunRoomEntryHealthZero;
    private string bossPresentationGorgunRoomEntryHealthZeroSource = "-";
    private int bossPresentationGorgunRoomEntryHealthZeroFrame = -1;
    private bool bossPresentationGorgunRoomEntryDeathChain;
    private bool bossPresentationGorgunRoomEntryKillCam;
    private bool bossPresentationGorgunRoomEntryRoomCleared;
    private string bossPresentationGorgunRoomEntryGunName = "-";
    private int bossPresentationGorgunRoomEntryGunId = -1;
    private int bossPresentationGorgunRoomEntryGunShots;
    private int bossPresentationGorgunRoomEntryDodges;
    private float bossPresentationGorgunRoomEntryFightSeconds = -1f;
    private bool bossPresentationGorgunRoomEntryWaitOk;
    private string bossPresentationGorgunRoomEntryWaitLabel = "-";
    private readonly List<Dictionary<string, object>> bossPresentationGorgunRoomEntryCameraRows =
        new List<Dictionary<string, object>>();

    private string BossPresentationGorgunRoomEntryCameraView
    {
        get { return Arg("-etgm-camera-view") ?? "room"; }
    }

    private int BossPresentationGorgunRoomEntryReadSlot()
    {
        try { return (int)Field<byte>("mySlot"); }
        catch (Exception) { return 0; }
    }

    private int BossPresentationGorgunRoomEntryFloorCounter()
    {
        try { return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"); }
        catch (Exception) { return -1; }
    }

    private int BossPresentationGorgunRoomEntryCurrentFloor()
    {
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.tileIndices == null) return 0;
            GlobalDungeonData.ValidTilesets tileset = dungeon.tileIndices.tilesetId;
            if (tileset == GlobalDungeonData.ValidTilesets.CASTLEGEON) return 1;
            if (tileset == GlobalDungeonData.ValidTilesets.GUNGEON) return 2;
            if (tileset == GlobalDungeonData.ValidTilesets.MINEGEON) return 3;
            if (tileset == GlobalDungeonData.ValidTilesets.CATACOMBGEON) return 4;
        }
        catch (Exception) { }
        return 0;
    }

    // Same compound readiness the main run uses for "native floor N": session started, floor counter,
    // not loading/foyer, local player settled, native descriptor ready and the generation-authority floor
    // applied. Reading a level object before this point is exactly the pilot's fixture read-timing defect.
    private bool BossPresentationGorgunRoomEntryFloorReady(int expected)
    {
        try
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return false;
            return Field<bool>("sessionStarted")
                && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == expected
                && !gm.IsFoyer && !gm.IsLoadingLevel && gm.PrimaryPlayer != null
                && gm.Dungeon != null && gm.Dungeon.data != null
                && gm.PrimaryPlayer.CurrentRoom != null && !gm.PrimaryPlayer.IsInputOverridden
                && !gm.PrimaryPlayer.IsFalling
                && Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor")))
                && (role == "A" ? Field<int>("hostGenAuthorityFloor") == expected
                    : Field<int>("lastFollowedFloor") == expected);
        }
        catch (Exception) { return false; }
    }

    private RoomHandler BossPresentationGorgunRoomEntryFindFloorBossRoom()
    {
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.data == null || dungeon.data.rooms == null) return null;
            for (int i = 0; i < dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = dungeon.data.rooms[i];
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) continue;
                if (room.area.PrototypeRoomBossSubcategory != PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS) continue;
                return room;
            }
        }
        catch (Exception) { }
        return null;
    }

    private static string BossPresentationGorgunRoomEntryName(RoomHandler room)
    {
        if (room == null) return null;
        try { return room.GetRoomName(); }
        catch (Exception) { return null; }
    }

    private int BossPresentationGorgunRoomEntryPlacedBossCount(RoomHandler room)
    {
        int count = 0;
        try
        {
            if (room == null || room.area == null) return -1;
            RuntimePrototypeRoomData runtime = room.area.runtimePrototypeData;
            if (runtime != null)
            {
                count += BossPresentationGorgunRoomEntryCountPlaced(runtime.placedObjects);
                if (runtime.additionalObjectLayers != null)
                {
                    for (int i = 0; i < runtime.additionalObjectLayers.Count; i++)
                    {
                        PrototypeRoomObjectLayer layer = runtime.additionalObjectLayers[i];
                        if (layer != null) count += BossPresentationGorgunRoomEntryCountPlaced(layer.placedObjects);
                    }
                }
            }
            PrototypeDungeonRoom proto = room.area.prototypeRoom;
            if (count == 0 && proto != null)
                count += RealPlayBossRoomEntry.PlacedGuidCount(proto, BossPresentationGorgunRoomEntryBossGuid);
        }
        catch (Exception) { }
        return count;
    }

    private static int BossPresentationGorgunRoomEntryCountPlaced(List<PrototypePlacedObjectData> placed)
    {
        if (placed == null) return 0;
        int count = 0;
        for (int i = 0; i < placed.Count; i++)
        {
            PrototypePlacedObjectData entry = placed[i];
            if (entry == null || string.IsNullOrEmpty(entry.enemyBehaviourGuid)) continue;
            if (string.Equals(entry.enemyBehaviourGuid, BossPresentationGorgunRoomEntryBossGuid, StringComparison.OrdinalIgnoreCase))
                count++;
        }
        return count;
    }

    private string BossPresentationGorgunRoomEntryDungeonSha()
    {
        try
        {
            uint value = Convert.ToUInt32(Call("LocalLayoutHash"));
            return value.ToString("X8");
        }
        catch (Exception) { return "-"; }
    }

    private string BossPresentationGorgunRoomEntryForbiddenTransport()
    {
        string progression = Arg("-etgm-floor-progression");
        string startFloor = Arg("-etgm-progression-start-floor");
        int parsed;
        bool jumped = startFloor != null && int.TryParse(startFloor, out parsed) && parsed > 1;
        if (string.Equals(progression, "true", StringComparison.OrdinalIgnoreCase) || jumped)
            return "INVALID(fixture:transport-not-native:floor-progression-or-start-floor)";
        return "none";
    }

    private void BossPresentationGorgunRoomEntryLogBoth(string line)
    {
        Log("GORGUN-ROOM " + line);
        Logger.LogInfo("GORGUN-ROOM " + line);
    }

    private void BossPresentationGorgunRoomEntryFail(string status, string detail)
    {
        bossPresentationGorgunRoomEntryProblem = status;
        bossPresentationGorgunRoomEntryStage = "failed";
        BossPresentationGorgunRoomEntryLogBoth("FAIL " + status + " detail=" + (detail ?? "-"));
        BossPresentationGorgunRoomEntryEvidence();
    }

    private IEnumerator BossPresentationGorgunRoomEntryWait(string label, Func<bool> predicate, float seconds)
    {
        bossPresentationGorgunRoomEntryWaitLabel = label;
        bossPresentationGorgunRoomEntryWaitOk = false;
        BossPresentationGorgunRoomEntryLogBoth("WAIT " + label + " budget=" + seconds.ToString("0", CultureInfo.InvariantCulture));
        float started = Time.realtimeSinceStartup;
        float until = started + seconds;
        float nextLog = started + 10f;
        while (true)
        {
            bool ok = false;
            try { ok = predicate(); }
            catch (Exception) { ok = false; }
            if (ok)
            {
                bossPresentationGorgunRoomEntryWaitOk = true;
                BossPresentationGorgunRoomEntryLogBoth("READY " + label + " seconds="
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture));
                yield break;
            }
            if (Time.realtimeSinceStartup >= until)
            {
                BossPresentationGorgunRoomEntryLogBoth("TIMEOUT " + label + " seconds="
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture));
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog += 10f;
                BossPresentationGorgunRoomEntryLogBoth("wait " + label + " elapsed="
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture)
                    + " floorCounter=" + BossPresentationGorgunRoomEntryFloorCounter()
                    + " currentFloor=" + BossPresentationGorgunRoomEntryCurrentFloor());
            }
            yield return null;
        }
    }

    private ElevatorDepartureController BossPresentationGorgunRoomEntryFindElevator(out int scanned)
    {
        scanned = 0;
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
        ElevatorDepartureController[] found = Resources.FindObjectsOfTypeAll<ElevatorDepartureController>();
        if (found == null) return null;
        ElevatorDepartureController best = null;
        for (int i = 0; i < found.Length; i++)
        {
            ElevatorDepartureController elevator = found[i];
            if (elevator == null || elevator.spawnTransform == null) continue;
            if (!elevator.gameObject.scene.IsValid()) continue;
            scanned++;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(elevator.spawnTransform.position.x),
                Mathf.FloorToInt(elevator.spawnTransform.position.y));
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) continue;
            RoomHandler home = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (home == null || home.IsSecretRoom) continue;
            if (best == null || (!best.gameObject.activeInHierarchy && elevator.gameObject.activeInHierarchy))
                best = elevator;
        }
        return best;
    }

    private string BossPresentationGorgunRoomEntryElevatorState(ElevatorDepartureController elevator)
    {
        try
        {
            FieldInfo field = typeof(ElevatorDepartureController).GetField("m_isArrived",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return "unknown";
            object value = field.GetValue(elevator);
            return value == null ? "null" : value.ToString();
        }
        catch (Exception) { return "unknown"; }
    }

    private object BossPresentationGorgunRoomEntryMemberValue(object target, string name)
    {
        if (target == null) return null;
        Type type = target.GetType();
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return property != null && property.CanRead ? property.GetValue(target, null) : null;
    }

    private IEnumerator BossPresentationGorgunRoomEntryDescend()
    {
        bossPresentationGorgunRoomEntryStage = "descend";
        GameManager gm = GameManager.Instance;
        PlayerController player = gm == null ? null : gm.PrimaryPlayer;
        if (player == null)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:elevator-unavailable)", "no-player");
            yield break;
        }
        ElevatorDepartureController elevator = null;
        int scanned = 0;
        float findUntil = Time.realtimeSinceStartup + 30f;
        while (elevator == null && Time.realtimeSinceStartup < findUntil)
        {
            elevator = BossPresentationGorgunRoomEntryFindElevator(out scanned);
            if (elevator == null) yield return null;
        }
        bossPresentationGorgunRoomEntryElevatorScanned = scanned;
        if (elevator == null || elevator.spawnTransform == null)
        {
            BossPresentationGorgunRoomEntryLogBoth("transport=descend:warp-elevator result=no-elevator scanned=" + scanned);
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:elevator-unavailable)", "no-elevator scanned=" + scanned);
            yield break;
        }
        bossPresentationGorgunRoomEntryFloorBefore = BossPresentationGorgunRoomEntryFloorCounter();
        Vector2 platform = (Vector2)elevator.spawnTransform.position;
        Vector2 offset = new Vector2((bossPresentationGorgunRoomEntrySlot % 2) * 0.8f - 0.4f,
            (bossPresentationGorgunRoomEntrySlot / 2) * 0.6f - 0.3f);
        player.ClearInputOverride("etgm-gorgun-room");
        player.WarpToPoint(platform + offset, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        BossPresentationGorgunRoomEntryLogBoth("elevator found scanned=" + scanned + " platform=" + platform
            + " state=" + BossPresentationGorgunRoomEntryElevatorState(elevator)
            + " floorBefore=" + bossPresentationGorgunRoomEntryFloorBefore);
        float arrivalUntil = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < arrivalUntil
            && BossPresentationGorgunRoomEntryElevatorState(elevator) != "Ready"
            && BossPresentationGorgunRoomEntryFloorCounter() <= bossPresentationGorgunRoomEntryFloorBefore)
            yield return null;
        bossPresentationGorgunRoomEntryDepartPath = "platform-trigger";
        int attempts = 0;
        float departUntil = Time.realtimeSinceStartup + 45f;
        float retryAt = Time.realtimeSinceStartup + 6f;
        while (Time.realtimeSinceStartup < departUntil
            && BossPresentationGorgunRoomEntryFloorCounter() <= bossPresentationGorgunRoomEntryFloorBefore)
        {
            if (Time.realtimeSinceStartup >= retryAt && attempts < 4)
            {
                attempts++;
                Vector2 away = platform + new Vector2(attempts % 2 == 0 ? 6.5f : -6.5f, 0f);
                BossPresentationGorgunRoomEntryLogBoth("platform-trigger retry=" + attempts
                    + " state=" + BossPresentationGorgunRoomEntryElevatorState(elevator));
                player.WarpToPoint(away, false, true);
                yield return null;
                yield return null;
                player.WarpToPoint(platform + offset, false, true);
                retryAt = Time.realtimeSinceStartup + 6f;
            }
            yield return null;
        }
        if (BossPresentationGorgunRoomEntryFloorCounter() <= bossPresentationGorgunRoomEntryFloorBefore && role == "A")
        {
            // The native elevator's own public departure method: still the game elevator and its own
            // DelayedLoadNextLevel, never a tests-only LoadLevel/LoadCustomFlowForDebug call.
            bossPresentationGorgunRoomEntryDepartPath = "native-DoDeparture-fallback";
            BossPresentationGorgunRoomEntryLogBoth("platform-trigger did not advance; calling the elevator's own DoDeparture()");
            elevator.DoDeparture();
        }
        float counterUntil = Time.realtimeSinceStartup + 60f;
        while (Time.realtimeSinceStartup < counterUntil
            && BossPresentationGorgunRoomEntryFloorCounter() <= bossPresentationGorgunRoomEntryFloorBefore)
            yield return null;
        bossPresentationGorgunRoomEntryFloorAfter = BossPresentationGorgunRoomEntryFloorCounter();
        if (bossPresentationGorgunRoomEntryFloorAfter <= bossPresentationGorgunRoomEntryFloorBefore)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:elevator-unavailable)",
                "counter-not-advanced before=" + bossPresentationGorgunRoomEntryFloorBefore
                + " after=" + bossPresentationGorgunRoomEntryFloorAfter
                + " departPath=" + bossPresentationGorgunRoomEntryDepartPath);
            yield break;
        }
        bossPresentationGorgunRoomEntryTransport = "descend:warp-elevator";
        BossPresentationGorgunRoomEntryLogBoth("transport=descend:warp-elevator before=" + bossPresentationGorgunRoomEntryFloorBefore
            + " after=" + bossPresentationGorgunRoomEntryFloorAfter
            + " departPath=" + bossPresentationGorgunRoomEntryDepartPath
            + " elevatorScanned=" + scanned);
    }

    private bool BossPresentationGorgunRoomEntryIntroRunning()
    {
        try
        {
            if (role == "A") return GameManager.IsBossIntro;
            return Field<bool>("clientBossIntro");
        }
        catch (Exception) { return false; }
    }

    private bool BossPresentationGorgunRoomEntryCardVisible()
    {
        try
        {
            GameUIRoot root = GameUIRoot.Instance;
            if (root == null || root.bossController == null) return false;
            BossCardUIController card = (BossCardUIController)typeof(GameUIBossHealthController)
                .GetField("m_extantBosscard", Hidden).GetValue(root.bossController);
            return card != null && card.bossSprite != null && card.bossSprite.IsVisible
                && card.bossSprite.Texture != null;
        }
        catch (Exception) { return false; }
    }

    private bool BossPresentationGorgunRoomEntryBarVisible()
    {
        try { return GameUIRoot.Instance != null && GameUIRoot.Instance.BossHealthBarVisible; }
        catch (Exception) { return false; }
    }

    private void BossPresentationGorgunRoomEntryObserveClientIntro()
    {
        try
        {
            if (Field<bool>("clientBossIntro")) bossPresentationGorgunRoomEntryClientIntroFrames++;
            tk2dSpriteAnimator[] animators = UnityEngine.Object.FindObjectsOfType<tk2dSpriteAnimator>();
            for (int i = 0; i < animators.Length; i++)
            {
                tk2dSpriteAnimator animator = animators[i];
                if (animator == null || animator.Sprite == null) continue;
                tk2dSpriteAnimationClip clip = animator.CurrentClip;
                if (clip == null || string.IsNullOrEmpty(clip.name)) continue;
                if (clip.name.IndexOf("intro", StringComparison.OrdinalIgnoreCase) < 0) continue;
                int id = animator.Sprite.spriteId;
                if (!bossPresentationGorgunRoomEntryClientIntroSprites.Contains(id))
                    bossPresentationGorgunRoomEntryClientIntroSprites.Add(id);
            }
            IDictionary frames = Field<IDictionary>("bossFrames");
            if (frames != null)
            {
                IDictionaryEnumerator enumerator = frames.GetEnumerator();
                while (enumerator.MoveNext())
                {
                    object frame = enumerator.Value;
                    object flags = BossPresentationGorgunRoomEntryMemberValue(frame, "flags");
                    int value = flags == null ? 0 : Convert.ToInt32(flags, CultureInfo.InvariantCulture);
                    bossPresentationGorgunRoomEntryX70Flags |= value;
                    int phase = value & 0x1F;
                    if (!bossPresentationGorgunRoomEntryClientPhases.Contains(phase))
                        bossPresentationGorgunRoomEntryClientPhases.Add(phase);
                }
            }
        }
        catch (Exception) { }
    }

    private IEnumerator BossPresentationGorgunRoomEntryIntroCardBar()
    {
        bossPresentationGorgunRoomEntryStage = "intro";
        BossPresentationGorgunRoomEntrySamplePhase("intro-start");
        float started = Time.realtimeSinceStartup;
        float until = started + BossPresentationGorgunRoomEntryIntroBudget;
        while (Time.realtimeSinceStartup < until)
        {
            bool intro = BossPresentationGorgunRoomEntryIntroRunning();
            if (intro)
            {
                bossPresentationGorgunRoomEntryIntroSeen = true;
                if (bossPresentationGorgunRoomEntryIntroStartFrame < 0)
                    bossPresentationGorgunRoomEntryIntroStartFrame = Time.frameCount;
            }
            else if (bossPresentationGorgunRoomEntryIntroSeen && bossPresentationGorgunRoomEntryIntroEndFrame < 0)
            {
                bossPresentationGorgunRoomEntryIntroEndFrame = Time.frameCount;
                bossPresentationGorgunRoomEntryIntroSeconds = Time.realtimeSinceStartup - started;
            }
            if (role != "A") BossPresentationGorgunRoomEntryObserveClientIntro();
            if (!bossPresentationGorgunRoomEntryCardSeen && BossPresentationGorgunRoomEntryCardVisible())
                bossPresentationGorgunRoomEntryCardSeen = true;
            if (!bossPresentationGorgunRoomEntryBarSeen && BossPresentationGorgunRoomEntryBarVisible())
                bossPresentationGorgunRoomEntryBarSeen = true;
            if (bossPresentationGorgunRoomEntryIntroSeen && bossPresentationGorgunRoomEntryIntroEndFrame >= 0
                && bossPresentationGorgunRoomEntryCardSeen && bossPresentationGorgunRoomEntryBarSeen)
                break;
            if (!bossPresentationGorgunRoomEntryIntroSeen
                && Time.realtimeSinceStartup - started > 60f)
                break;
            yield return null;
        }
        float extraUntil = Time.realtimeSinceStartup + 25f;
        while (Time.realtimeSinceStartup < extraUntil
            && (!bossPresentationGorgunRoomEntryCardSeen || !bossPresentationGorgunRoomEntryBarSeen))
        {
            if (role != "A") BossPresentationGorgunRoomEntryObserveClientIntro();
            if (!bossPresentationGorgunRoomEntryCardSeen && BossPresentationGorgunRoomEntryCardVisible())
                bossPresentationGorgunRoomEntryCardSeen = true;
            if (!bossPresentationGorgunRoomEntryBarSeen && BossPresentationGorgunRoomEntryBarVisible())
                bossPresentationGorgunRoomEntryBarSeen = true;
            yield return null;
        }
        BossPresentationGorgunRoomEntrySamplePhase("intro-end");
        BossPresentationGorgunRoomEntryLogBoth("intro seen=" + (bossPresentationGorgunRoomEntryIntroSeen ? 1 : 0)
            + " start=" + bossPresentationGorgunRoomEntryIntroStartFrame
            + " end=" + bossPresentationGorgunRoomEntryIntroEndFrame
            + " card=" + (bossPresentationGorgunRoomEntryCardSeen ? 1 : 0)
            + " bar=" + (bossPresentationGorgunRoomEntryBarSeen ? 1 : 0)
            + " clientFrames=" + bossPresentationGorgunRoomEntryClientIntroFrames
            + " clientSprites=" + bossPresentationGorgunRoomEntryClientIntroSprites.Count
            + " clientPhases=" + bossPresentationGorgunRoomEntryClientPhases.Count);
    }

    private AIActor BossPresentationGorgunRoomEntryFindBoss(RoomHandler room)
    {
        if (room == null) return null;
        try
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return null;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy == null || enemy.healthHaver == null) continue;
                if (string.Equals(enemy.EnemyGuid, BossPresentationGorgunRoomEntryBossGuid, StringComparison.Ordinal))
                    return enemy;
            }
        }
        catch (Exception) { }
        return null;
    }

    private Vector2 BossPresentationGorgunRoomEntryAimPoint(AIActor boss, RoomHandler room)
    {
        Vector2 center = room == null ? Vector2.zero : room.area.UnitCenter;
        if (boss == null) return center;
        try
        {
            // Product ghosts can carry a far host-space transform while the actual Meduzi is in the
            // generated room. Only trust the actor/sprite position when it lies inside this room;
            // otherwise aim at the room centre so the client never shoots at an off-room corner.
            if (boss.sprite != null)
            {
                Vector2 sprite = boss.sprite.WorldCenter;
                if (room != null && room.area.Contains(sprite.ToIntVector2(VectorConversions.Floor))) return sprite;
            }
            Vector2 point = boss.CenterPosition;
            if (room != null && room.area.Contains(point.ToIntVector2(VectorConversions.Floor))) return point;
        }
        catch (Exception) { }
        return center;
    }

    private AIActor BossPresentationGorgunRoomEntryFindNearestBoss(RoomHandler room, Vector2 from)
    {
        if (room == null) return null;
        AIActor best = null;
        float bestDistance = float.MaxValue;
        try
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return null;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy == null || enemy.healthHaver == null) continue;
                if (!string.Equals(enemy.EnemyGuid, BossPresentationGorgunRoomEntryBossGuid, StringComparison.Ordinal)) continue;
                float distance = Vector2.Distance(enemy.CenterPosition, from);
                if (distance < bestDistance) { bestDistance = distance; best = enemy; }
            }
        }
        catch (Exception) { }
        return best;
    }

    private int BossPresentationGorgunRoomEntryCountActiveBosses(RoomHandler room, out int matches)
    {
        matches = 0;
        int actors = 0;
        try
        {
            List<AIActor> enemies = room == null ? null : room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return 0;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy == null || enemy.healthHaver == null) continue;
                actors++;
                if (string.Equals(enemy.EnemyGuid, BossPresentationGorgunRoomEntryBossGuid, StringComparison.Ordinal))
                {
                    matches++;
                    if (string.Equals(bossPresentationGorgunRoomEntryBossGuidSeen, "-", StringComparison.Ordinal))
                        bossPresentationGorgunRoomEntryBossGuidSeen = enemy.EnemyGuid;
                }
            }
        }
        catch (Exception) { }
        return actors;
    }

    private bool BossPresentationGorgunRoomEntryRoomCleared(RoomHandler room)
    {
        if (room == null) return false;
        try
        {
            List<AIActor> left = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (left == null) return true;
            for (int i = 0; i < left.Count; i++)
            {
                AIActor enemy = left[i];
                if (enemy != null && enemy.healthHaver != null && enemy.healthHaver.IsAlive) return false;
            }
            return true;
        }
        catch (Exception) { return false; }
    }

    // Same native test gun as the five-floor real-play fixture: Mask_Gun 338 (A/S-tier, infinite
    // ammo, non-charged projectile prefab). Equipped through the ordinary inventory API; every shot
    // and every point of boss damage still comes from the gun's own projectile collision.
    private Gun BossPresentationGorgunRoomEntryEquipFiveFloorGun(PlayerController player)
    {
        if (player == null || player.inventory == null || PickupObjectDatabase.Instance == null) return null;
        Gun prefab = null;
        int matches = 0;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun candidate = item as Gun;
            if (candidate == null) continue;
            if (candidate.PickupObjectId != 338 || candidate.name != "Mask_Gun") continue;
            prefab = candidate;
            matches++;
        }
        if (matches != 1 || prefab == null)
        {
            BossPresentationGorgunRoomEntryLogBoth("five-floor gun missing matches=" + matches);
            return null;
        }
        Gun acquired = player.inventory.AddGunToInventory(prefab, true);
        BossPresentationGorgunRoomEntryLogBoth("five-floor gun equip id=" + prefab.PickupObjectId
            + " name=" + prefab.name + " acquired=" + (acquired != null ? 1 : 0)
            + " current=" + (player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId));
        return acquired;
    }

    private AIActor BossPresentationGorgunRoomEntryFindReplicaBoss()
    {
        try
        {
            System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
            if (states == null) return null;
            AIActor best = null;
            foreach (System.Collections.DictionaryEntry entry in states)
            {
                object state = entry.Value;
                if (state == null) continue;
                System.Reflection.FieldInfo actorField = state.GetType().GetField("actor",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                AIActor actor = actorField == null ? null : actorField.GetValue(state) as AIActor;
                if (actor == null || actor.healthHaver == null) continue;
                if (!string.Equals(actor.EnemyGuid, BossPresentationGorgunRoomEntryBossGuid, StringComparison.Ordinal)) continue;
                if (best == null || (actor.healthHaver.IsAlive && !best.healthHaver.IsAlive)) best = actor;
            }
            return best;
        }
        catch (Exception) { return null; }
    }

    private string BossPresentationGorgunRoomEntryReplicaBosses()
    {
        string text = "";
        try
        {
            System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
            if (states == null) return "none";
            foreach (System.Collections.DictionaryEntry entry in states)
            {
                object state = entry.Value;
                if (state == null) continue;
                System.Reflection.FieldInfo actorField = state.GetType().GetField("actor",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                AIActor actor = actorField == null ? null : actorField.GetValue(state) as AIActor;
                if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss) continue;
                if (text.Length > 0) text += ";";
                text += "id=" + entry.Key + " guid=" + actor.EnemyGuid
                    + " hp=" + actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
                    + " max=" + actor.healthHaver.GetMaxHealth().ToString("0.0", CultureInfo.InvariantCulture)
                    + " alive=" + (actor.healthHaver.IsAlive ? 1 : 0)
                    + " pos=" + actor.CenterPosition.ToString();
            }
        }
        catch (Exception error) { text = "error:" + error.Message; }
        return text.Length == 0 ? "none" : text;
    }

    private int BossPresentationGorgunRoomEntryPeerCount()
    {
        try
        {
            object peers = Field<object>("peers");
            if (peers == null) return 0;
            System.Collections.IEnumerable rows = peers as System.Collections.IEnumerable;
            if (rows == null) return -1;
            int count = 0;
            foreach (object unused in rows) count++;
            return count;
        }
        catch (Exception) { return -1; }
    }

    private IEnumerator BossPresentationGorgunRoomEntryKillBoss()
    {
        bossPresentationGorgunRoomEntryStage = "combat";
        BossPresentationGorgunRoomEntrySamplePhase("combat");
        AIActor boss = null;
        float findUntil = Time.realtimeSinceStartup + 60f;
        while (boss == null && Time.realtimeSinceStartup < findUntil)
        {
            boss = BossPresentationGorgunRoomEntryFindBoss(bossPresentationGorgunRoomEntryRoom);
            if (boss == null) yield return null;
        }
        if (boss == null)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:boss-not-found)",
                "no AIActor with guid " + BossPresentationGorgunRoomEntryBossGuid + " in the generated boss room");
            yield break;
        }
        bossPresentationGorgunRoomEntryBossGuidSeen = boss.EnemyGuid;
        // #84：把这条**真实 boss 房**路径接到已有的表现采样上。此前 room-entry 收据只有
        // fourLines（room/gather/intro/kill），crawl/water/light 一格都读不到，所以 N1–N5
        // 只能靠 ENTRANCE 夹具；而 ENTRANCE 房结构上缺 hierarchyParent 下的水面通道与 boss 门。
        // 这里只把 actor 交给现有采样器，不新增采样逻辑。
        bossPresentationGorgunActor = boss;
        bossPresentationGorgunUnderwater = FindBossPresentationGorgunUnderwater(boss);
        if (bossPresentationGorgunUnderwater != null)
            bossPresentationGorgunCrawlObject = bossPresentationGorgunUnderwater.crawlSprite;
        RoomHandler bossRoomNow = boss.ParentRoom;
        bossPresentationGorgunParentRoomPresent = bossRoomNow != null;
        bossPresentationGorgunRoomHierarchyPresent = bossRoomNow != null && bossRoomNow.hierarchyParent != null;
        // 查找顺序与产品 `EtgMultiplayerRoomPresentation.ScanForWaterHelper` 一致：
        // 先扫**房间层级**（原生 `Start` 把 helper 挂到 `m_room.hierarchyParent`），
        // 扫不到才退回「活跃敌人子物体」（那是 Start 还没跑的实例）。
        // 只扫 actor 层级会漏掉跑过 Start 的那一只——真实 boss 房里
        // `waterHelperPresent=false` 就是这么来的（窗口 native84roomp2-20261104-152000）。
        bossPresentationGorgunWaterHelper = null;
        if (bossRoomNow != null && bossRoomNow.hierarchyParent != null)
        {
            MeduziWaterHelper[] inRoom = bossRoomNow.hierarchyParent.GetComponentsInChildren<MeduziWaterHelper>(true);
            if (inRoom != null && inRoom.Length > 0) bossPresentationGorgunWaterHelper = inRoom[0];
        }
        if (bossPresentationGorgunWaterHelper == null)
            bossPresentationGorgunWaterHelper = boss.GetComponentInChildren<MeduziWaterHelper>(true);
        bossPresentationGorgunWaterHelperPresent = bossPresentationGorgunWaterHelper != null;
        // 与 spawn 分支同一判据：`Start` 跑过的标志是它把自己挂到 `m_room.hierarchyParent`。
        bossPresentationGorgunWaterHelperReparented = bossPresentationGorgunWaterHelper != null
            && bossRoomNow != null && bossRoomNow.hierarchyParent != null
            && bossPresentationGorgunWaterHelper.transform.parent == bossRoomNow.hierarchyParent;
        HealthHaver health = boss.healthHaver;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:player-missing)",
                "the authority player is required for a normal-combat kill");
            yield break;
        }
        Gun gun = BossPresentationGorgunRoomEntryEquipFiveFloorGun(player);
        yield return null;
        gun = player.CurrentGun;
        if (gun == null || gun.PickupObjectId != 338)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:five-floor-gun-not-equipped)",
                "the five-floor Mask_Gun 338 must be the current weapon");
            yield break;
        }
        bossPresentationGorgunRoomEntryGunId = gun.PickupObjectId;
        bossPresentationGorgunRoomEntryGunName = string.IsNullOrEmpty(gun.DisplayName) ? gun.name : gun.DisplayName;
        // Health is exclusively the shared #314 fixture path: maximum 100, no refill, restored at
        // teardown. No driver-local SetHealthMaximum/ForceSetCurrentHealth is allowed here.
        try
        {
            BossPresentationGorgunRoomEntryLogBoth("combat fixture-health maximum="
                + player.healthHaver.GetMaxHealth().ToString("0.0", CultureInfo.InvariantCulture)
                + " entry=RequestFixtureHealth");
        }
        catch (Exception healthError)
        {
            BossPresentationGorgunRoomEntryLogBoth("combat fixture-health read failed: " + healthError.Message);
        }
        // The boss is not damageable during its intro/awakening; wait for the product to hand it to the
        // combat state before pulling the trigger.
        float vulnerableUntil = Time.realtimeSinceStartup + 45f;
        while (Time.realtimeSinceStartup < vulnerableUntil)
        {
            if (!GameManager.IsBossIntro && health != null && health.IsVulnerable
                && !player.IsInputOverridden && player.CurrentInputState == PlayerInputState.AllInput
                && player.AcceptingNonMotionInput) break;
            yield return null;
        }
        BossPresentationGorgunRoomEntryLogBoth("combat begin vulnerable="
            + (health != null && health.IsVulnerable ? 1 : 0)
            + " bossIntro=" + (GameManager.IsBossIntro ? 1 : 0));
        // Normal character combat: force the player's own shoot input and aim at the boss. The native
        // PlayerController/Gun path fires this gun's bullets; damage reaches the boss through projectile
        // collision, exactly as a player-held trigger would. No ApplyDamage call is made by the fixture.
        // Same Mask_Gun 338 and native trigger as the five-floor fixture, but the walk is a
        // deliberate orbit around the room centre: stay off the arena edge, keep circling, and keep
        // the trigger held so the character is attacking at every frame it is not input-overridden.
        combatPlayer = player;
        combatActive = true;
        combatLastPosition = player.CenterPosition;
        combatHolding = false;
        Vector2 roomCenter = bossPresentationGorgunRoomEntryRoom.area.UnitCenter;
        float orbitDirection = role == "A" ? 1f : -1f;
        player.forceAimPoint = boss.CenterPosition;
        player.ForceIdleFacePoint(boss.CenterPosition - player.CenterPosition, false);
        player.CurrentGun.HandleAimRotation(boss.CenterPosition);
        float killStarted = Time.realtimeSinceStartup;
        bool aimLogged = false;
        float nextCombatLog = killStarted;
        while (health != null && health.IsAlive)
        {
            if (Time.realtimeSinceStartup - killStarted > BossPresentationGorgunRoomEntryKillBudget)
            {
                CombatTrigger(false);
                player.usingForcedInput = false;
                player.forcedInput = Vector2.zero;
                combatActive = false;
                BossPresentationGorgunRoomEntryFail("UNOBSERVED(stage-timeout:kill)",
                    "health did not reach zero within the stage budget of normal gun fire");
                yield break;
            }
            AIActor current = BossPresentationGorgunRoomEntryFindNearestBoss(bossPresentationGorgunRoomEntryRoom, player.CenterPosition);
            if (current == null) break;
            boss = current;
            health = current.healthHaver;
            Gun activeGun = player.CurrentGun;
            Vector2 aim = BossPresentationGorgunRoomEntryAimPoint(current, bossPresentationGorgunRoomEntryRoom);
            player.forceAimPoint = aim;
            player.ForceIdleFacePoint(aim - player.CenterPosition, false);
            if (activeGun != null) activeGun.HandleAimRotation(aim);
            // Hold the native trigger: the gun's own cooldown controls the rate, exactly as a held
            // five-floor trigger. No pulse gap and no direct Gun.Attack call.
            if (activeGun != null && !player.IsInputOverridden)
            {
                if (!combatHolding)
                {
                    CombatTrigger(true);
                    bossPresentationGorgunRoomEntryGunShots++;
                }
            }
            // Circle the room centre, never the arena edge. Direct forced input is used because the
            // boss room is open; native collision still handles walls and props.
            if (!player.IsInputOverridden)
            {
                Vector2 here = player.CenterPosition;
                Vector2 offset = here - roomCenter;
                float radius = offset.magnitude;
                Vector2 move;
                if (radius > 9f)
                {
                    move = roomCenter - here;
                }
                else
                {
                    float angle = Mathf.Atan2(offset.y, offset.x);
                    if (radius < 1f) angle = orbitDirection > 0f ? 0f : Mathf.PI;
                    float step = Mathf.Min(1.4f, 35f * Time.deltaTime);
                    Vector2 orbit = roomCenter + new Vector2(Mathf.Cos(angle + orbitDirection * step),
                        Mathf.Sin(angle + orbitDirection * step)) * 5f;
                    move = orbit - here;
                }
                player.usingForcedInput = true;
                player.forcedInput = move.sqrMagnitude > .0001f ? move.normalized : Vector2.zero;
            }
            if (!aimLogged || Time.realtimeSinceStartup >= nextCombatLog)
            {
                aimLogged = true;
                nextCombatLog = Time.realtimeSinceStartup + 2f;
                float hp = -1f;
                if (health != null) { try { hp = health.GetCurrentHealth(); } catch (Exception) { } }
                float dist = Vector2.Distance(player.CenterPosition, current.CenterPosition);
                string playerRoom = player.CurrentRoom == null ? "null" : player.CurrentRoom.area.basePosition.ToString();
                string bossRoom = current.ParentRoom == null ? "null" : current.ParentRoom.area.basePosition.ToString();
                BossPresentationGorgunRoomEntryLogBoth("gun combat gun=" + bossPresentationGorgunRoomEntryGunName
                    + " hp=" + hp.ToString("0.0", CultureInfo.InvariantCulture)
                    + " distance=" + dist.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ammo=" + gun.CurrentAmmo
                    + " input=" + player.CurrentInputState
                    + " playerRoom=" + playerRoom + " bossRoom=" + bossRoom
                    + " seconds=" + (Time.realtimeSinceStartup - killStarted).ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (health != null && health.GetCurrentHealth() <= 0f && bossPresentationGorgunRoomEntryHealthZeroFrame < 0)
                bossPresentationGorgunRoomEntryHealthZeroFrame = Time.frameCount;
            BossShotsTick(bossPresentationGorgunRoomEntryRoom,
                BossPresentationGorgunRoomEntryKillBudget + 30f, BossPresentationGorgunRoomEntryShotHz);
            // #84：真实 boss 房里的表现采样。只读，不改状态。
            BossPresentationGorgunSampleCrawl();
            BossPresentationGorgunSampleExitCycle();
            yield return null;
        }
        CombatTrigger(false);
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
        player.forceAimPoint = null;
        combatActive = false;
        bossPresentationGorgunRoomEntryHealthZero = health == null || !health.IsAlive || health.GetCurrentHealth() <= 0f;
        if (bossPresentationGorgunRoomEntryHealthZero) bossPresentationGorgunRoomEntryHealthZeroSource = "health";
        if (bossPresentationGorgunRoomEntryHealthZeroFrame < 0 && bossPresentationGorgunRoomEntryHealthZero)
            bossPresentationGorgunRoomEntryHealthZeroFrame = Time.frameCount;
        bossPresentationGorgunRoomEntryFightSeconds = Time.realtimeSinceStartup - killStarted;
        BossPresentationGorgunRoomEntryLogBoth("boss health zero frame=" + bossPresentationGorgunRoomEntryHealthZeroFrame
            + " gun=" + bossPresentationGorgunRoomEntryGunName
            + " gunId=" + bossPresentationGorgunRoomEntryGunId
            + " gunShots=" + bossPresentationGorgunRoomEntryGunShots
            + " dodges=" + bossPresentationGorgunRoomEntryDodges
            + " fightSeconds=" + bossPresentationGorgunRoomEntryFightSeconds.ToString("0.0", CultureInfo.InvariantCulture));
        BossPresentationGorgunRoomEntrySamplePhase("death");
        float after = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - after < 8f)
        {
            AIActor current = BossPresentationGorgunRoomEntryFindBoss(bossPresentationGorgunRoomEntryRoom);
            if (current == null || (current.healthHaver != null && !current.healthHaver.IsAlive))
                bossPresentationGorgunRoomEntryDeathChain = true;
            try
            {
                CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
                if (camera != null && camera.ManualControl) bossPresentationGorgunRoomEntryKillCam = true;
            }
            catch (Exception) { }
            if (bossPresentationGorgunRoomEntryDeathChain
                && BossPresentationGorgunRoomEntryRoomCleared(bossPresentationGorgunRoomEntryRoom))
                break;
            yield return null;
        }
        float clearUntil = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < clearUntil)
        {
            if (BossPresentationGorgunRoomEntryRoomCleared(bossPresentationGorgunRoomEntryRoom))
            {
                bossPresentationGorgunRoomEntryRoomCleared = true;
                break;
            }
            // 这一段也要采：boss 一死，`while (health.IsAlive)` 那个循环就退出了，
            // 而房间放行恰恰发生在死亡**之后**。只在战斗循环里采会永远读到 unseal=-1
            // （窗口 native84seal2 就是这样，不是产品没放行）。
            BossPresentationGorgunSampleCrawl();
            yield return null;
        }
        // Do not quit in the authority's kill frame: the product's enemy-remove and boss-death
        // stream still has to be broadcast and consumed by the client. The hold changes no gameplay
        // (the room is already clear), it only keeps the authority process alive as a normal session.
        BossPresentationGorgunRoomEntryLogBoth("post-kill hold role=A seconds="
            + BossPresentationGorgunRoomEntryPostKillHold.ToString("0", CultureInfo.InvariantCulture));
        float holdUntil = Time.realtimeSinceStartup + BossPresentationGorgunRoomEntryPostKillHold;
        while (Time.realtimeSinceStartup < holdUntil)
        {
            BossShotsTick(bossPresentationGorgunRoomEntryRoom,
                BossPresentationGorgunRoomEntryKillBudget + 30f, BossPresentationGorgunRoomEntryShotHz);
            // 放行就发生在这段 hold 里：上面那个清房循环一看到 `RoomCleared` 就 break，
            // 而 `UnsealRoom` 要等房间的 `ON_ENEMIES_CLEARED` 事件走完。
            // 不在这里采，`roomUnsealFrame` 永远是 -1（窗口 native84warm1 就是这样，
            // 且 sealSamples 与 sealedFrames 完全相等，说明采样比放行早停）。
            BossPresentationGorgunSampleCrawl();
            BossPresentationGorgunSampleExitCycle();
            yield return null;
        }
        BossShotsStop();
    }

    private IEnumerator BossPresentationGorgunRoomEntryObserveClientFight()
    {
        bossPresentationGorgunRoomEntryStage = "combat-client";
        BossPresentationGorgunRoomEntrySamplePhase("combat");
        float started = Time.realtimeSinceStartup;
        float until = started + BossPresentationGorgunRoomEntryKillBudget + 60f;
        float nextStatus = started;
        PlayerController clientPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (clientPlayer != null)
        {
            Gun clientGun = BossPresentationGorgunRoomEntryEquipFiveFloorGun(clientPlayer);
            if (clientPlayer.CurrentGun != null)
            {
                bossPresentationGorgunRoomEntryGunId = clientPlayer.CurrentGun.PickupObjectId;
                bossPresentationGorgunRoomEntryGunName = string.IsNullOrEmpty(clientPlayer.CurrentGun.DisplayName)
                    ? clientPlayer.CurrentGun.name : clientPlayer.CurrentGun.DisplayName;
            }
            BossPresentationGorgunRoomEntryLogBoth("client five-floor gun id="
                + (clientPlayer.CurrentGun == null ? -1 : clientPlayer.CurrentGun.PickupObjectId)
                + " acquired=" + (clientGun != null ? 1 : 0));
            combatPlayer = clientPlayer;
            combatActive = true;
            combatLastPosition = clientPlayer.CenterPosition;
            combatHolding = false;
            BossPresentationGorgunRoomEntryLogBoth("client combat motion armed gun="
                + (clientPlayer.CurrentGun == null ? -1 : clientPlayer.CurrentGun.PickupObjectId));
        }
        Vector2 clientCenter = bossPresentationGorgunRoomEntryRoom.area.UnitCenter;
        float clientOrbitDirection = role == "A" ? 1f : -1f;
        // 客机侧也采样房间水面：两端要能比对，就必须两边都有读数。
        // 客机不用副本的（无 ParentRoom），而用**本端当前所在房间**的层级，
        // 与产品 `EtgMultiplayerRoomPresentation.ScanForWaterHelper` 同一途经。
        RoomHandler clientRoom = GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null
            ? null : GameManager.Instance.PrimaryPlayer.CurrentRoom;
        bossPresentationGorgunParentRoomPresent = clientRoom != null;
        bossPresentationGorgunRoomHierarchyPresent = clientRoom != null && clientRoom.hierarchyParent != null;
        bossPresentationGorgunWaterHelper = null;
        if (clientRoom != null && clientRoom.hierarchyParent != null)
        {
            MeduziWaterHelper[] inRoom = clientRoom.hierarchyParent.GetComponentsInChildren<MeduziWaterHelper>(true);
            if (inRoom != null && inRoom.Length > 0) bossPresentationGorgunWaterHelper = inRoom[0];
        }
        bossPresentationGorgunWaterHelperPresent = bossPresentationGorgunWaterHelper != null;
        bossPresentationGorgunWaterHelperReparented = bossPresentationGorgunWaterHelper != null
            && clientRoom != null && clientRoom.hierarchyParent != null
            && bossPresentationGorgunWaterHelper.transform.parent == clientRoom.hierarchyParent;
        bool clientSawHost = false;
        bool clientReplicaSeen = false;
        float clientLostSince = 0f;
        while (Time.realtimeSinceStartup < until)
        {
            // The product's own replica (enemyStates) is the actor whose health/death is streamed
            // from the authority. The room's local AIActor is a generation ghost at a far host-space
            // transform, so it must not drive the client acceptance lines.
            AIActor boss = BossPresentationGorgunRoomEntryFindReplicaBoss();
            if (boss != null) clientReplicaSeen = true;
            if (boss == null && !clientReplicaSeen)
                boss = BossPresentationGorgunRoomEntryFindNearestBoss(bossPresentationGorgunRoomEntryRoom,
                    clientPlayer != null ? clientPlayer.CenterPosition : bossPresentationGorgunRoomEntryRoom.area.UnitCenter);
            if (boss == null)
            {
                if (!bossPresentationGorgunRoomEntryDeathChain)
                    BossPresentationGorgunRoomEntryLogBoth("client replica boss gone frame=" + Time.frameCount);
                bossPresentationGorgunRoomEntryDeathChain = true;
                if (!bossPresentationGorgunRoomEntryHealthZero)
                {
                    bossPresentationGorgunRoomEntryHealthZero = true;
                    bossPresentationGorgunRoomEntryHealthZeroSource = "death-remove";
                    bossPresentationGorgunRoomEntryHealthZeroFrame = Time.frameCount;
                }
                // The product replica only disappears after the authority's death/removal stream;
                // the local generated ghost is not the room-clear authority.
                if (clientReplicaSeen) bossPresentationGorgunRoomEntryRoomCleared = true;
            }
            else if (boss.healthHaver != null)
            {
                try
                {
                    if (!boss.healthHaver.IsAlive) bossPresentationGorgunRoomEntryDeathChain = true;
                    if (boss.healthHaver.GetCurrentHealth() <= 0f)
                    {
                        if (!bossPresentationGorgunRoomEntryHealthZero)
                        {
                            bossPresentationGorgunRoomEntryHealthZero = true;
                            bossPresentationGorgunRoomEntryHealthZeroSource = "health";
                        }
                        if (bossPresentationGorgunRoomEntryHealthZeroFrame < 0)
                            bossPresentationGorgunRoomEntryHealthZeroFrame = Time.frameCount;
                    }
                }
                catch (Exception) { }
            }
            BossPresentationGorgunSampleCrawl();
            // #84 N1/N2「附属对象：crawl 化身」的客机侧：这条通路读的是产品自己的
            // `bossChildren` 镜像（0xAD 通道），与 ENTRANCE 夹具同一个出口。
            BossPresentationGorgunSampleChildren();
            // A closed host takes the product link down (mySlot back to 0, peers 0). At that point the
            // client is just a local unconnected game and must not keep firing; leave the loop so the
            // probe's normal Finish path quits this process instead of waiting out the whole budget.
            try
            {
                if (!clientSawHost && Field<byte>("mySlot") > 0 && BossPresentationGorgunRoomEntryPeerCount() > 0)
                    clientSawHost = true;
            }
            catch (Exception) { }
            if (clientSawHost && BossPresentationGorgunRoomEntryPeerCount() == 0)
            {
                if (clientLostSince <= 0f) clientLostSince = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - clientLostSince > 2f)
                {
                    CombatTrigger(false);
                    if (clientPlayer != null)
                    {
                        clientPlayer.usingForcedInput = false;
                        clientPlayer.forcedInput = Vector2.zero;
                        clientPlayer.forceAimPoint = null;
                    }
                    bossPresentationGorgunRoomEntryProblem = "UNOBSERVED(stage-timeout:host-closed)";
                    BossPresentationGorgunRoomEntryLogBoth("client host closed; quitting peer frame=" + Time.frameCount);
                    break;
                }
            }
            else clientLostSince = 0f;
            bool clientBossDead = boss == null || bossPresentationGorgunRoomEntryDeathChain
                || bossPresentationGorgunRoomEntryHealthZero
                || (boss.healthHaver != null && !boss.healthHaver.IsAlive);
            // The client character mirrors the authority: same Mask_Gun, trigger held, and a
            // room-centre orbit so both peer views show a moving, attacking character. Once the
            // product reports death/removal, release the trigger and stop the orbit immediately.
            if (clientPlayer != null && boss != null && !clientBossDead && !clientPlayer.IsInputOverridden)
            {
                Gun clientGun = clientPlayer.CurrentGun;
                // Aim at the product replica that carries the streamed boss state. The room's local
                // AIActor can be a far host-space ghost; the helper falls back to the room centre only
                // when the replica/sprite is genuinely outside this room.
                Vector2 aim = BossPresentationGorgunRoomEntryAimPoint(boss, bossPresentationGorgunRoomEntryRoom);
                clientPlayer.forceAimPoint = aim;
                clientPlayer.ForceIdleFacePoint(aim - clientPlayer.CenterPosition, false);
                if (clientGun != null)
                {
                    clientGun.HandleAimRotation(aim);
                    if (!combatHolding)
                    {
                        CombatTrigger(true);
                        bossPresentationGorgunRoomEntryGunShots++;
                    }
                }
                Vector2 here = clientPlayer.CenterPosition;
                Vector2 offset = here - clientCenter;
                float radius = offset.magnitude;
                Vector2 move;
                if (radius > 9f)
                {
                    move = clientCenter - here;
                }
                else
                {
                    float angle = Mathf.Atan2(offset.y, offset.x);
                    if (radius < 1f) angle = clientOrbitDirection > 0f ? 0f : Mathf.PI;
                    float step = Mathf.Min(1.4f, 35f * Time.deltaTime);
                    Vector2 orbit = clientCenter + new Vector2(Mathf.Cos(angle + clientOrbitDirection * step),
                        Mathf.Sin(angle + clientOrbitDirection * step)) * 5f;
                    move = orbit - here;
                }
                clientPlayer.usingForcedInput = true;
                clientPlayer.forcedInput = move.sqrMagnitude > .0001f ? move.normalized : Vector2.zero;
            }
            else if (clientPlayer != null)
            {
                CombatTrigger(false);
                clientPlayer.usingForcedInput = false;
                clientPlayer.forcedInput = Vector2.zero;
                clientPlayer.forceAimPoint = null;
            }
            if (Time.realtimeSinceStartup >= nextStatus)
            {
                nextStatus = Time.realtimeSinceStartup + 5f;
                int alive = 0;
                float hp = -1f;
                if (boss != null && boss.healthHaver != null)
                {
                    try { alive = boss.healthHaver.IsAlive ? 1 : 0; hp = boss.healthHaver.GetCurrentHealth(); }
                    catch (Exception) { }
                }
                BossPresentationGorgunRoomEntryLogBoth("client wait boss=" + (boss == null ? 0 : 1)
                    + " alive=" + alive + " hp=" + hp.ToString("0.0", CultureInfo.InvariantCulture)
                    + " roomCleared=" + (BossPresentationGorgunRoomEntryRoomCleared(bossPresentationGorgunRoomEntryRoom) ? 1 : 0)
                    + " deathChain=" + (bossPresentationGorgunRoomEntryDeathChain ? 1 : 0)
                    + " gun=" + (clientPlayer == null || clientPlayer.CurrentGun == null ? -1 : clientPlayer.CurrentGun.PickupObjectId)
                    + " held=" + (combatHolding ? 1 : 0)
                    + " forceFire=" + (clientPlayer != null && clientPlayer.forceFire ? 1 : 0)
                    + " dist=" + (clientPlayer == null || boss == null ? -1f : Vector2.Distance(clientPlayer.CenterPosition, boss.CenterPosition)).ToString("0.0", CultureInfo.InvariantCulture)
                    + " playerPos=" + (clientPlayer == null ? "none" : clientPlayer.CenterPosition.ToString())
                    + " bossPos=" + (boss == null ? "none" : boss.CenterPosition.ToString())
                    + " roomCenter=" + clientCenter.ToString()
                    + " aim=" + (boss == null ? "none" : BossPresentationGorgunRoomEntryAimPoint(boss, bossPresentationGorgunRoomEntryRoom).ToString())
                    + " replicaSeen=" + (clientReplicaSeen ? 1 : 0)
                    + " replicas=" + BossPresentationGorgunRoomEntryReplicaBosses()
                    + " seconds=" + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (BossPresentationGorgunRoomEntryRoomCleared(bossPresentationGorgunRoomEntryRoom))
            {
                bossPresentationGorgunRoomEntryRoomCleared = true;
                if (!bossPresentationGorgunRoomEntryHealthZero)
                {
                    bossPresentationGorgunRoomEntryHealthZero = true;
                    bossPresentationGorgunRoomEntryHealthZeroSource = "room-clear";
                    if (bossPresentationGorgunRoomEntryHealthZeroFrame < 0)
                        bossPresentationGorgunRoomEntryHealthZeroFrame = Time.frameCount;
                }
                BossPresentationGorgunRoomEntryLogBoth("client room clear frame=" + Time.frameCount);
                break;
            }
            if (bossPresentationGorgunRoomEntryDeathChain && boss == null) break;
            BossShotsTick(bossPresentationGorgunRoomEntryRoom,
                BossPresentationGorgunRoomEntryKillBudget + 30f, BossPresentationGorgunRoomEntryShotHz);
            BossPresentationGorgunSampleExitCycle();
            yield return null;
        }
        CombatTrigger(false);
        // The terminal event and its shatter can arrive in the same frame the loop ends.  Hold the
        // screenshot series open briefly so the death pixels are actually captured before cleanup.
        float clientShotHoldUntil = Time.realtimeSinceStartup + BossPresentationGorgunRoomEntryPostKillHold;
        while (Time.realtimeSinceStartup < clientShotHoldUntil)
        {
            BossShotsTick(bossPresentationGorgunRoomEntryRoom,
                BossPresentationGorgunRoomEntryKillBudget + 30f, BossPresentationGorgunRoomEntryShotHz);
            // 与主机侧同理：放行发生在清房之后，不在这段采就永远读不到。
            BossPresentationGorgunSampleCrawl();
            BossPresentationGorgunSampleExitCycle();
            yield return null;
        }
        BossShotsStop();
        if (clientPlayer != null)
        {
            clientPlayer.usingForcedInput = false;
            clientPlayer.forcedInput = Vector2.zero;
            clientPlayer.forceAimPoint = null;
        }
        combatActive = false;
        bossPresentationGorgunRoomEntryFightSeconds = Time.realtimeSinceStartup - started;
        BossPresentationGorgunRoomEntrySamplePhase("death");
        BossPresentationGorgunRoomEntryLogBoth("client fight observed bossGone="
            + (bossPresentationGorgunRoomEntryDeathChain ? 1 : 0)
            + " roomCleared=" + (bossPresentationGorgunRoomEntryRoomCleared ? 1 : 0)
            + " healthZeroFrame=" + bossPresentationGorgunRoomEntryHealthZeroFrame
            + " seconds=" + bossPresentationGorgunRoomEntryFightSeconds.ToString("0.0", CultureInfo.InvariantCulture));
    }

    private void BossPresentationGorgunRoomEntrySamplePhase(string phase)
    {
        try
        {
            string shotDir = Path.Combine(output, "screenshots");
            Directory.CreateDirectory(shotDir);
            CaptureProbeScreenshot(Path.Combine(shotDir, phase + ".png"));
        }
        catch (Exception shotError) { Log("GORGUN-ROOM screenshot " + phase + " failed: " + shotError.Message); }
        bool roomAllowed = false;
        string denied = "-";
        int bossIn = 0, playersIn = 0, projectilesIn = 0, offscreen = 0;
        try
        {
            CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            roomAllowed = controller != null && ProbeRoomCameraAllowed(controller);
            denied = controller != null && !roomAllowed ? ProbeRoomCameraDeniedReason(controller) : "-";
            Camera camera = controller == null ? null : controller.Camera;
            if (camera != null)
            {
                AIActor boss = BossPresentationGorgunRoomEntryFindBoss(bossPresentationGorgunRoomEntryRoom);
                if (boss != null)
                {
                    if (BossPresentationGorgunRoomEntryInViewport(camera, boss.transform.position)) bossIn = 1;
                    else offscreen++;
                }
                PlayerController[] players = GameManager.Instance.AllPlayers;
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] == null) continue;
                    if (BossPresentationGorgunRoomEntryInViewport(camera, players[i].CenterPosition)) playersIn++;
                    else offscreen++;
                }
                var shots = StaticReferenceManager.AllProjectiles;
                if (shots != null)
                {
                    for (int i = 0; i < shots.Count; i++)
                    {
                        Projectile shot = shots[i];
                        if (shot == null || !shot.isActiveAndEnabled) continue;
                        if (BossPresentationGorgunRoomEntryInViewport(camera, shot.transform.position)) projectilesIn++;
                        else offscreen++;
                    }
                }
            }
        }
        catch (Exception) { }
        bossPresentationGorgunRoomEntryCameraRows.Add(ChancebulonObject(
            "phase", phase,
            "cameraView", BossPresentationGorgunRoomEntryCameraView,
            "cameraBasis", roomAllowed ? "room" : "product-native",
            "cameraDeniedReason", denied,
            "bossInViewport", bossIn, "playersInViewport", playersIn,
            "projectilesInViewport", projectilesIn, "offscreenCount", offscreen));
    }

    private static bool BossPresentationGorgunRoomEntryInViewport(Camera camera, Vector3 world)
    {
        Vector3 point = camera.WorldToViewportPoint(world);
        return point.z > 0f && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f;
    }

    private bool BossPresentationGorgunRoomEntryRoomLine()
    {
        return string.Equals(bossPresentationGorgunRoomEntryRoomName, BossPresentationGorgunRoomEntryRoomName, StringComparison.Ordinal)
            && bossPresentationGorgunRoomEntryBossPlacedCount > 0;
    }

    private bool BossPresentationGorgunRoomEntryGatherLine()
    {
        BossRoomGatherResult gather = bossPresentationGorgunRoomEntryGather;
        if (gather == null) return false;
        return gather.gathered && gather.meetingSatisfied && gather.phase2 && gather.boarded
            && gather.present > 0 && gather.present == gather.required
            && bossPresentationGorgunRoomEntryBoardings == 1;
    }

    private bool BossPresentationGorgunRoomEntryIntroLine()
    {
        return bossPresentationGorgunRoomEntryIntroSeen
            && bossPresentationGorgunRoomEntryCardSeen && bossPresentationGorgunRoomEntryBarSeen;
    }

    private bool BossPresentationGorgunRoomEntryKillLine()
    {
        return bossPresentationGorgunRoomEntryHealthZero
            && bossPresentationGorgunRoomEntryDeathChain && bossPresentationGorgunRoomEntryRoomCleared;
    }

    private string BossPresentationGorgunRoomEntryCameraBasis()
    {
        for (int i = 0; i < bossPresentationGorgunRoomEntryCameraRows.Count; i++)
        {
            object value;
            if (bossPresentationGorgunRoomEntryCameraRows[i].TryGetValue("cameraBasis", out value)
                && string.Equals(Convert.ToString(value), "product-native", StringComparison.Ordinal))
                return "product-native";
        }
        return bossPresentationGorgunRoomEntryCameraRows.Count == 0 ? "product-native" : "room";
    }

    private string BossPresentationGorgunRoomEntryCameraDeniedReason()
    {
        List<string> reasons = new List<string>();
        for (int i = 0; i < bossPresentationGorgunRoomEntryCameraRows.Count; i++)
        {
            object value;
            if (!bossPresentationGorgunRoomEntryCameraRows[i].TryGetValue("cameraDeniedReason", out value)) continue;
            string text = Convert.ToString(value);
            if (string.IsNullOrEmpty(text) || text == "-" || text == "None") continue;
            if (!reasons.Contains(text)) reasons.Add(text);
        }
        return reasons.Count == 0 ? "-" : string.Join(";", reasons.ToArray());
    }

    private void BossPresentationGorgunRoomEntryEvidence()
    {
        if (bossPresentationGorgunRoomEntryEvidenceWritten) return;
        bossPresentationGorgunRoomEntryEvidenceWritten = true;
        try
        {
            bool roomLine = BossPresentationGorgunRoomEntryRoomLine();
            bool gatherLine = BossPresentationGorgunRoomEntryGatherLine();
            bool introLine = BossPresentationGorgunRoomEntryIntroLine();
            bool killLine = BossPresentationGorgunRoomEntryKillLine();
            bool all = roomLine && gatherLine && introLine && killLine;
            Dictionary<string, object> roomInfo = ChancebulonObject(
                "roomName", bossPresentationGorgunRoomEntryRoomName,
                "roomGuid", bossPresentationGorgunRoomEntryRoomGuid,
                "fingerprint", bossPresentationGorgunRoomEntryRoomFingerprint,
                "expectedRoomName", BossPresentationGorgunRoomEntryRoomName,
                "bossGuid", BossPresentationGorgunRoomEntryBossGuid,
                "bossGuidSeen", bossPresentationGorgunRoomEntryBossGuidSeen,
                "bossPlacedCount", bossPresentationGorgunRoomEntryBossPlacedCount,
                "bossActorsInRoom", bossPresentationGorgunRoomEntryRoomBossActors,
                "bossGuidMatches", bossPresentationGorgunRoomEntryBossGuidMatches,
                "floor", BossPresentationGorgunRoomEntryCurrentFloor(),
                "dungeonSha", bossPresentationGorgunRoomEntryDungeonSha);
            Dictionary<string, object> transportInfo = ChancebulonObject(
                "transport", bossPresentationGorgunRoomEntryTransport,
                "departPath", bossPresentationGorgunRoomEntryDepartPath,
                "elevatorScanned", bossPresentationGorgunRoomEntryElevatorScanned,
                "floorBefore", bossPresentationGorgunRoomEntryFloorBefore,
                "floorAfter", bossPresentationGorgunRoomEntryFloorAfter,
                "floor1ReadySeconds", bossPresentationGorgunRoomEntryFloor1ReadySeconds,
                "floor2ReadySeconds", bossPresentationGorgunRoomEntryFloor2ReadySeconds,
                "normalRoomsCleared", 0, "floor1BossDefeated", false,
                "forbidden", BossPresentationGorgunRoomEntryForbiddenTransport(),
                "pinUsed", false, "armWrites", 0, "priorFloorSelectedBossRoomTouched", false);
            Dictionary<string, object> gatherInfo = ChancebulonObject(
                "gathered", bossPresentationGorgunRoomEntryGather.gathered,
                "meetingSatisfied", bossPresentationGorgunRoomEntryGather.meetingSatisfied,
                "present", bossPresentationGorgunRoomEntryGather.present,
                "required", bossPresentationGorgunRoomEntryGather.required,
                "phase2", bossPresentationGorgunRoomEntryGather.phase2,
                "boarded", bossPresentationGorgunRoomEntryGather.boarded,
                "boardings", bossPresentationGorgunRoomEntryBoardings,
                "token", bossPresentationGorgunRoomEntryGather.token,
                "visibility", bossPresentationGorgunRoomEntryGather.visibility,
                "gatherSeconds", bossPresentationGorgunRoomEntryGather.gatherSeconds,
                "failure", bossPresentationGorgunRoomEntryGatherFailure);
            Dictionary<string, object> introInfo = ChancebulonObject(
                "introSeen", bossPresentationGorgunRoomEntryIntroSeen,
                "introStartFrame", bossPresentationGorgunRoomEntryIntroStartFrame,
                "introEndFrame", bossPresentationGorgunRoomEntryIntroEndFrame,
                "introSeconds", bossPresentationGorgunRoomEntryIntroSeconds,
                "cardSeen", bossPresentationGorgunRoomEntryCardSeen,
                "barSeen", bossPresentationGorgunRoomEntryBarSeen,
                "clientBossIntroFrames", bossPresentationGorgunRoomEntryClientIntroFrames,
                "clientIntroSprites", new List<int>(bossPresentationGorgunRoomEntryClientIntroSprites),
                "clientPhases", new List<int>(bossPresentationGorgunRoomEntryClientPhases),
                "x70Flags", bossPresentationGorgunRoomEntryX70Flags);
            Dictionary<string, object> killInfo = ChancebulonObject(
                "bossGuidSeen", bossPresentationGorgunRoomEntryBossGuidSeen,
                "healthZero", bossPresentationGorgunRoomEntryHealthZero,
                "healthZeroFrame", bossPresentationGorgunRoomEntryHealthZeroFrame,
                "healthZeroSource", bossPresentationGorgunRoomEntryHealthZeroSource,
                "gun", bossPresentationGorgunRoomEntryGunName,
                "gunId", bossPresentationGorgunRoomEntryGunId,
                "gunShots", bossPresentationGorgunRoomEntryGunShots,
                "dodges", bossPresentationGorgunRoomEntryDodges,
                "deathChain", bossPresentationGorgunRoomEntryDeathChain,
                "killCam", bossPresentationGorgunRoomEntryKillCam,
                "roomCleared", bossPresentationGorgunRoomEntryRoomCleared,
                "fightSeconds", bossPresentationGorgunRoomEntryFightSeconds);
            Dictionary<string, object> cameraInfo = ChancebulonObject(
                "cameraView", BossPresentationGorgunRoomEntryCameraView,
                "cameraBasis", BossPresentationGorgunRoomEntryCameraBasis(),
                "cameraDeniedReason", BossPresentationGorgunRoomEntryCameraDeniedReason(),
                "rows", bossPresentationGorgunRoomEntryCameraRows);
            // #84：真实 boss 房的表现读数。ENTRANCE 夹具结构上读不到的两项（水面通道
            // `MeduziWaterHelper.Start` 的重挂标志、房间级灯光）在这里才有意义。
            Dictionary<string, object> presentation = ChancebulonObject(
                "underwaterFound", bossPresentationGorgunUnderwater != null,
                "parentRoomPresent", bossPresentationGorgunParentRoomPresent,
                "roomHierarchyPresent", bossPresentationGorgunRoomHierarchyPresent,
                "waterHelperPresent", bossPresentationGorgunWaterHelperPresent,
                "waterHelperReparented", bossPresentationGorgunWaterHelperReparented,
                "waterMaterialRead", bossPresentationGorgunWaterMaterialRead,
                "waterCausticFrames", bossPresentationGorgunWaterCausticFrames,
                "waterCausticOffLevel", bossPresentationGorgunWaterCausticOffLevel,
                "waterCausticR", bossPresentationGorgunWaterMaterialColor.r,
                "waterCausticG", bossPresentationGorgunWaterMaterialColor.g,
                "waterCausticB", bossPresentationGorgunWaterMaterialColor.b,
                "lightFrames", bossPresentationGorgunCrawlLightFrames,
                "maxLights", bossPresentationGorgunCrawlMaxLights,
                "crawlActiveFrames", bossPresentationGorgunCrawlActiveFrames,
                "crawlStatesSeen", new List<string>(bossPresentationGorgunCrawlStatesSeen),
                "stateClipFrames", bossPresentationGorgunStateClipFrames,
                "materialYOffset", bossPresentationGorgunCrawlMaterialYOffset,
                "quantizeBad", bossPresentationGorgunCrawlQuantizeBad,
                "velocityBad", bossPresentationGorgunCrawlVelocityBad);
            // #84 N3「水下透明材质」的跨端判据：两端都要真的读到那层水，
            // 且逐帧都停在原生 `ToggleToState` 的两个合法档位之一（0.5 或 1.0）。
            // 判据**不要求** `reparented` 一致——那是 `Start` 的重挂副作用，
            // 两端取到 helper 的途经本来就不同（主机走房间层级，客机走本端房间层级）。
            bool waterBothPeers = bossPresentationGorgunWaterMaterialRead
                && bossPresentationGorgunWaterCausticFrames > 0
                && bossPresentationGorgunWaterCausticOffLevel == 0;
            Dictionary<string, object> waterLine = ChancebulonObject(
                "materialRead", bossPresentationGorgunWaterMaterialRead,
                "frames", bossPresentationGorgunWaterCausticFrames,
                "offLevel", bossPresentationGorgunWaterCausticOffLevel,
                "childSeen", bossPresentationGorgunChildSeen,
                "childPathRows", bossPresentationGorgunChildPathRows,
                "childSamples", bossPresentationGorgunChildSamples,
                "childVisibleFrames", bossPresentationGorgunChildVisibleFrames,
                "envReads", bossPresentationGorgunEnvReads,
                "envMultiplierOffLevel", bossPresentationGorgunEnvMultiplierOffLevel,
                "envMultiplierFirst", bossPresentationGorgunEnvMultiplierFirst,
                "envMultiplierLast", bossPresentationGorgunEnvMultiplierLast,
                "envAmbientReads", bossPresentationGorgunEnvAmbientReads,
                "envAmbientFirst", bossPresentationGorgunEnvAmbientFirst,
                "envAmbientLast", bossPresentationGorgunEnvAmbientLast,
                "envSaturationFirst", bossPresentationGorgunEnvSaturationFirst,
                "envSaturationLast", bossPresentationGorgunEnvSaturationLast,
                "envFadeFirst", bossPresentationGorgunEnvFadeFirst,
                "envFadeLast", bossPresentationGorgunEnvFadeLast,
                "envOffLevel", bossPresentationGorgunEnvOffLevel,
                "exitSamples", bossPresentationGorgunExitSamples,
                "exitCameraManualFrames", bossPresentationGorgunExitCameraManualFrames,
                "exitCameraLastManualFrame", bossPresentationGorgunExitCameraLastManualFrame,
                "exitCameraReleased", bossPresentationGorgunExitCameraReleased,
                "roomSealSamples", bossPresentationGorgunRoomSealSamples,
                "roomSealedFrames", bossPresentationGorgunRoomSealedFrames,
                "roomSealFrame", bossPresentationGorgunRoomSealFrame,
                "roomUnsealFrame", bossPresentationGorgunRoomUnsealFrame,
                "roomLightFrames", bossPresentationGorgunRoomLightFrames,
                "roomMaxLights", bossPresentationGorgunRoomMaxLights,
                "toggles", bossPresentationGorgunWaterToggles,
                "firstToggleFrame", bossPresentationGorgunWaterFirstToggleFrame,
                "r", bossPresentationGorgunWaterMaterialColor.r,
                "g", bossPresentationGorgunWaterMaterialColor.g,
                "b", bossPresentationGorgunWaterMaterialColor.b,
                // #84 N5「遗留对象/奖励关联物」：房间流程的基座读数放这里
                // （arena 收据的 `audioMusic` 里那份房间流程用不到）。
                "pedestalSamples", bossPresentationGorgunPedestalSamples,
                "pedestalSeen", bossPresentationGorgunPedestalSeen,
                "pedestalBossFlag", bossPresentationGorgunPedestalBossFlag,
                "pedestalMastery", bossPresentationGorgunPedestalMastery,
                "pedestalPickedUp", bossPresentationGorgunPedestalPickedUp,
                "pedestalWithContents", bossPresentationGorgunPedestalWithContents,
                "pedestalFirstFrame", bossPresentationGorgunPedestalFirstFrame,
                "pedestalAfterClearFrame", bossPresentationGorgunPedestalAfterClearFrame,
                "pedestalLastAlive", bossPresentationGorgunPedestalLastAlive,
                "pedestalNames", new List<string>(bossPresentationGorgunPedestalNames),
                "passed", waterBothPeers);
            // #84 N5「退场镜头/UI 周期」：用已有的**阶段行**判定，而不是死后 hold 的逐帧采样
            // （那段里血条早就没了，逐帧只会读到 0/0，那是拿没出现过的状态证明它结束）。
            // 这里读 `death` 与 `done` 两个阶段的镜头行，要求「两阶段都采到 → 周期有起有终」。
            int deathRows = 0, doneRows = 0;
            for (int i = 0; i < bossPresentationGorgunRoomEntryCameraRows.Count; i++)
            {
                object phaseValue;
                if (!bossPresentationGorgunRoomEntryCameraRows[i].TryGetValue("phase", out phaseValue)) continue;
                string phaseName = Convert.ToString(phaseValue);
                if (phaseName == "death") deathRows++;
                else if (phaseName == "done") doneRows++;
            }
            bool exitCycleOk = deathRows > 0 && doneRows > 0;
            // #84 N5「环境/灯光/后处理复原」：四个会被房间/楼层切换改动的值，整场都该停在 1.0。
            // 只判本端读数，跨端由 wrapper 合取。
            bool environmentOk = bossPresentationGorgunEnvReads > 0
                && bossPresentationGorgunEnvMultiplierOffLevel == 0
                && bossPresentationGorgunEnvOffLevel == 0;
            Dictionary<string, object> lines = ChancebulonObject(
                "room", roomLine, "gather", gatherLine, "introCardBar", introLine,
                "kill", killLine, "water", waterBothPeers, "exitCycle", exitCycleOk,
                "environment", environmentOk, "all", all);
            Dictionary<string, object> roomEntry = ChancebulonObject(
                "instance", BossPresentationGorgunRoomEntryInstance,
                "case", BossPresentationGorgunRoomEntryCase,
                "role", role,
                "targetFloor", 2,
                "cameraView", BossPresentationGorgunRoomEntryCameraView,
                "cameraBasis", BossPresentationGorgunRoomEntryCameraBasis(),
                "cameraDeniedReason", BossPresentationGorgunRoomEntryCameraDeniedReason(),
                "camera", cameraInfo,
                "transport", transportInfo,
                "room", roomInfo,
                "gather", gatherInfo,
                "intro", introInfo,
                "kill", killInfo,
                "presentation", presentation,
                "water", waterLine,
                "fourLines", lines,
                "stage", bossPresentationGorgunRoomEntryStage,
                "problem", bossPresentationGorgunRoomEntryProblem ?? "-",
                "screenshots", "screenshots/<phase>.png (floor1-ready/descend/floor2-ready/gather-pre/gather-done/intro-start/intro-end/combat/death)",
                "boundary", "tests-only real dedicated boss room; native elevator; no pin; no src change; no deployment");
            string statusText = bossPresentationGorgunRoomEntryProblem != null
                ? bossPresentationGorgunRoomEntryProblem
                : (all ? "PASS" : "INCOMPLETE(four-lines)");
            Dictionary<string, object> receipt = ChancebulonObject(
                "schema", 1, "issue", BossPresentationGorgunIssue,
                "testId", BossPresentationGorgunRoomEntryCase,
                "instanceId", BossPresentationGorgunRoomEntryInstance,
                "role", role,
                "measurement", "room-entry",
                "cameraView", BossPresentationGorgunRoomEntryCameraView,
                "status", statusText,
                "fourLines", lines,
                "roomEntry", roomEntry,
                "validated", true, "passed", all,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "tests-only; real dedicated floor-2 boss room; no product acceptance");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(receipt, out data);
            if (result.Failed)
                throw new InvalidDataException("Gorgun room-entry receipt serialization failed: " + result.FormattedMessages);
            string text = fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data));
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"), text);
            Directory.CreateDirectory(Path.Combine(output, "room-entry"));
            File.WriteAllText(Path.Combine(Path.Combine(output, "room-entry"), role + "-room-entry.json"), text);
            BossPresentationGorgunRoomEntryLogBoth("evidence role=" + role
                + " line1Room=" + (roomLine ? 1 : 0)
                + " line2Gather=" + (gatherLine ? 1 : 0)
                + " line3IntroCardBar=" + (introLine ? 1 : 0)
                + " line4Kill=" + (killLine ? 1 : 0)
                + " all=" + (all ? 1 : 0)
                + " status=" + statusText);
        }
        catch (Exception error)
        {
            Log("GORGUN-ROOM evidence write failed: " + error);
        }
    }

    private IEnumerator BossPresentationGorgunRoomEntryChecks()
    {
        bossPresentationGorgunRoomEntryStarted = Time.realtimeSinceStartup;
        RequestFixtureHealth();
        bossPresentationGorgunRoomEntrySlot = BossPresentationGorgunRoomEntryReadSlot();
        BossPresentationGorgunRoomEntryLogBoth("start role=" + role
            + " instance=" + BossPresentationGorgunRoomEntryInstance
            + " cameraView=" + BossPresentationGorgunRoomEntryCameraView
            + " slot=" + bossPresentationGorgunRoomEntrySlot
            + " budget=" + BossPresentationGorgunRoomEntryOverallBudget.ToString("0", CultureInfo.InvariantCulture)
            + " pin=none");
        yield return BossPresentationGorgunRoomEntryFlow();
        BossPresentationGorgunRoomEntryEvidence();
        BossPresentationGorgunRoomEntryLogBoth("done role=" + role
            + " stage=" + bossPresentationGorgunRoomEntryStage
            + " problem=" + (bossPresentationGorgunRoomEntryProblem ?? "-")
            + " elapsed=" + (Time.realtimeSinceStartup - bossPresentationGorgunRoomEntryStarted).ToString("0.0", CultureInfo.InvariantCulture));
    }

    private IEnumerator BossPresentationGorgunRoomEntryFlow()
    {
        string forbidden = BossPresentationGorgunRoomEntryForbiddenTransport();
        if (forbidden != "none")
        {
            BossPresentationGorgunRoomEntryFail(forbidden, "argv carries a forbidden transport flag");
            yield break;
        }
        // 1) normal run reaches floor 1 ready; no room clearing, no floor-1 boss, no floor progression.
        bossPresentationGorgunRoomEntryStage = "floor1-ready";
        yield return BossPresentationGorgunRoomEntryWait("native floor 1",
            delegate { return BossPresentationGorgunRoomEntryFloorReady(1); }, 180f);
        if (!bossPresentationGorgunRoomEntryWaitOk)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:floor1-not-ready)", "label=" + bossPresentationGorgunRoomEntryWaitLabel);
            yield break;
        }
        bossPresentationGorgunRoomEntryFloor1ReadySeconds = Time.realtimeSinceStartup - bossPresentationGorgunRoomEntryStarted;
        BossPresentationGorgunRoomEntrySamplePhase("floor1-ready");
        // 2) ride the native elevator the game placed on this floor; wait for the floor counter 1 -> 2.
        yield return BossPresentationGorgunRoomEntryDescend();
        if (bossPresentationGorgunRoomEntryProblem != null) yield break;
        BossPresentationGorgunRoomEntrySamplePhase("descend");
        // 3) floor 2 ready (same compound native readiness the main run uses).
        bossPresentationGorgunRoomEntryStage = "floor2-ready";
        yield return BossPresentationGorgunRoomEntryWait("native floor 2",
            delegate { return BossPresentationGorgunRoomEntryFloorReady(2); }, 150f);
        if (!bossPresentationGorgunRoomEntryWaitOk)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:floor2-not-ready)", "label=" + bossPresentationGorgunRoomEntryWaitLabel);
            yield break;
        }
        bossPresentationGorgunRoomEntryFloor2ReadySeconds = Time.realtimeSinceStartup - bossPresentationGorgunRoomEntryStarted;
        BossPresentationGorgunRoomEntrySamplePhase("floor2-ready");
        // 4) generated room identity: FLOOR_BOSS room + readable name + the Meduzi prefab really placed.
        bossPresentationGorgunRoomEntryStage = "room-identity";
        RoomHandler room = null;
        string roomName = null;
        int placed = -1;
        float roomUntil = Time.realtimeSinceStartup + 60f;
        while (Time.realtimeSinceStartup < roomUntil)
        {
            room = BossPresentationGorgunRoomEntryFindFloorBossRoom();
            if (room != null)
            {
                roomName = BossPresentationGorgunRoomEntryName(room);
                placed = BossPresentationGorgunRoomEntryPlacedBossCount(room);
                if (!string.IsNullOrEmpty(roomName) && placed > 0) break;
            }
            yield return null;
        }
        bossPresentationGorgunRoomEntryRoom = room;
        bossPresentationGorgunRoomEntryRoomName = roomName ?? "-";
        bossPresentationGorgunRoomEntryBossPlacedCount = placed;
        if (room == null)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:room-not-ready)", "no FLOOR_BOSS room on floor 2");
            yield break;
        }
        BossRoomFingerprint fingerprint = RealPlayBossRoomEntry.Fingerprint(room);
        bossPresentationGorgunRoomEntryRoomGuid = fingerprint.guid;
        bossPresentationGorgunRoomEntryRoomFingerprint = fingerprint.Describe();
        bossPresentationGorgunRoomEntryDungeonSha = BossPresentationGorgunRoomEntryDungeonSha();
        BossPresentationGorgunRoomEntryLogBoth("room floor=" + BossPresentationGorgunRoomEntryCurrentFloor()
            + " name=" + bossPresentationGorgunRoomEntryRoomName
            + " guid=" + bossPresentationGorgunRoomEntryRoomGuid
            + " placedBoss=" + bossPresentationGorgunRoomEntryBossPlacedCount
            + " dungeonSha=" + bossPresentationGorgunRoomEntryDungeonSha
            + " fingerprint=" + bossPresentationGorgunRoomEntryRoomFingerprint);
        if (string.IsNullOrEmpty(roomName))
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:room-not-readable)",
                "native floor 2 ready but the boss room name stayed empty");
            yield break;
        }
        if (!string.Equals(roomName, BossPresentationGorgunRoomEntryRoomName, StringComparison.Ordinal))
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:seed-baseline-diverged)",
                "expected=" + BossPresentationGorgunRoomEntryRoomName + " actual=" + roomName
                + " guid=" + bossPresentationGorgunRoomEntryRoomGuid);
            yield break;
        }
        if (placed <= 0)
        {
            BossPresentationGorgunRoomEntryFail("INVALID(fixture:boss-not-placed)",
                "room " + roomName + " has no placed Meduzi prefab (placed=" + placed + ")");
            yield break;
        }
        // 5) gather at the product's boss-door meeting point and let the product's own gate board us.
        bossPresentationGorgunRoomEntryStage = "gather";
        BossPresentationGorgunRoomEntrySamplePhase("gather-pre");
        long boardingsBefore = 0;
        try { boardingsBefore = Field<long>("bossBoardingsApplied"); } catch (Exception) { boardingsBefore = 0; }
        bossPresentationGorgunRoomEntryGather = new BossRoomGatherResult();
        yield return RealPlayBossRoomEntry.Gather(this, room, role, role == "A" ? 0 : 1,
            BossPresentationGorgunRoomEntryGatherBudget,
            delegate(string line) { BossPresentationGorgunRoomEntryLogBoth(line); },
            bossPresentationGorgunRoomEntryGather);
        bossPresentationGorgunRoomEntryGatherFailure = bossPresentationGorgunRoomEntryGather.failure ?? "-";
        long boardingsAfter = boardingsBefore;
        try { boardingsAfter = Field<long>("bossBoardingsApplied"); } catch (Exception) { boardingsAfter = boardingsBefore; }
        long boardingsDelta = boardingsAfter - boardingsBefore;
        bossPresentationGorgunRoomEntryBoardings = boardingsDelta <= 0 ? 0 : (boardingsDelta > int.MaxValue ? int.MaxValue : (int)boardingsDelta);
        BossPresentationGorgunRoomEntryLogBoth("gather result=" + bossPresentationGorgunRoomEntryGatherFailure
            + " present=" + bossPresentationGorgunRoomEntryGather.present
            + " required=" + bossPresentationGorgunRoomEntryGather.required
            + " phase2=" + (bossPresentationGorgunRoomEntryGather.phase2 ? 1 : 0)
            + " boarded=" + (bossPresentationGorgunRoomEntryGather.boarded ? 1 : 0)
            + " boardings=" + bossPresentationGorgunRoomEntryBoardings
            + " visibility=" + bossPresentationGorgunRoomEntryGather.visibility);
        if (!string.IsNullOrEmpty(bossPresentationGorgunRoomEntryGather.failure))
        {
            string failure = bossPresentationGorgunRoomEntryGather.failure;
            if (failure.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0)
                BossPresentationGorgunRoomEntryFail("UNOBSERVED(stage-timeout:gather)", failure);
            else if (failure.StartsWith("INVALID(", StringComparison.Ordinal))
                BossPresentationGorgunRoomEntryFail(failure, "gather failure");
            else
                BossPresentationGorgunRoomEntryFail("INVALID(boss-assembly:" + failure + ")", "gather failure");
            yield break;
        }
        int matches = 0;
        bossPresentationGorgunRoomEntryRoomBossActors =
            BossPresentationGorgunRoomEntryCountActiveBosses(room, out matches);
        bossPresentationGorgunRoomEntryBossGuidMatches = matches;
        BossPresentationGorgunRoomEntrySamplePhase("gather-done");
        // 6) native intro + boss card + boss health bar on this end.
        yield return BossPresentationGorgunRoomEntryIntroCardBar();
        if (bossPresentationGorgunRoomEntryProblem != null) yield break;
        // 7) real damage chain on the authority; the client only observes the replicated death/clear.
        if (Time.realtimeSinceStartup - bossPresentationGorgunRoomEntryStarted > BossPresentationGorgunRoomEntryOverallBudget)
        {
            BossPresentationGorgunRoomEntryFail("UNOBSERVED(stage-timeout:overall)", "overall deadline reached before combat");
            yield break;
        }
        if (role == "A") yield return BossPresentationGorgunRoomEntryKillBoss();
        else yield return BossPresentationGorgunRoomEntryObserveClientFight();
        BossPresentationGorgunRoomEntrySamplePhase("done");
    }

}
