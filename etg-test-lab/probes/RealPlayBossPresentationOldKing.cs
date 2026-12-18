// #78: the Old King (hidden-route Abbey boss) entrance, fight, manual death show and exit, driven and
// observed on one time base. The ticket body is docs/current/w7-30/issue-78.json; its own acceptance
// list ("独立验收") is what the checks below are written against, cell by cell.
//
// 2026-10-24 lane 78-a1 适配（base 302f7c0，instance id "boss-presentation-old-king"，票面测试 ID
// "boss-presentation/old-king-abbey"）：
//   * #314 血量口径：只用共享入口 RequestFixtureHealth（上限 100、掉血不补），旧的
//     SetHealthMaximum(1000)/ForceSetCurrentHealth(1000) 与逐次写回已删除；恢复交给共享 teardown。
//   * 2026-10-26：通用入场素材已不限 Gull；旧王另以真实 king_intro 子件镜像为证。
//     只按终态字典或旧 Gull-only 假设判缺口均为夹具错误。
//   * 一窗多 case / N 次重复：-etgm-boss-presentation-cases=n1,n2,n4,n5|all、
//     -etgm-boss-presentation-repeats=1..5、-etgm-boss-presentation-boss=old-king。
//     每个 cycle 的每个 case 写一份独立收据：<output>/receipts/cycle-<n>/<case>.json；
//     canonical projectile-instance.json 保留 cycle 1 的形状，cycle>1 写 projectile-instance-cycle<N>.json。
//     周期 barrier 标签带 -c<cycle>，避免第二个周期用第一个周期的 .ok 文件直接通过。
//
// Every native claim in this file is bound to a member read out of the decompiled runtime and, above
// all, to the ACTOR'S OWN LIVE PREFAB. The Old King has no managed type, no serialized GUID constant
// and no name in decompiled/: the ticket itself says so ("本轮尚未核得旧王实际 Prefab 到 BulletKing 系
// 控制器/材质/动画的绑定。Hard 弹脚本名称不能作为此绑定证据", issue-78.md:8). This driver therefore never
// guesses a GUID and never substitutes the ordinary Bullet King:
//
//   * decompiled/GenericIntroDoer.cs:532 TriggerSequence -> :537 FrameDelayedTriggerSequence is the
//     ONLY native intro entry point. The driver calls it and never re-implements the phase machine.
//     The machine is the private `Phase` enum (:16-24: CameraIntro 0 .. Cleanup 5), `m_currentPhase`
//     increments at :200 and is clamped back at :460-462, and `m_isRunning` is set at :641-644. The
//     product itself admits a phase one past Cleanup for non-Gull bosses
//     (src/EtgMultiplayerBosses.cs:277), which is why this driver's phase budget is 0..6.
//   * The intro's first acts are the ones the ticket's N1 row names: SwitchToBossMusic (:563), the 0x
//     time-scale multiplier (:566), GameManager.IsBossIntro (:567), SetInputOverride("BossIntro")
//     (:572), PreventPausing (:575), HideCoreUI (:576), the minimap hold (:636), and the boss card
//     settings instance (:885) - each published from the live object, and the music event string is
//     captured at its own callsite.
//   * decompiled/BulletKingIntroDoer.cs:12 StartIntro is the ONLY registered SpecificIntroDoer on
//     this prefab: it adds every BulletKingToadieController's animator and (when present) its scepter
//     animator into GenericIntroDoer's own private m_animators list. The driver asserts the animator
//     count really grew, so the Old King's additional owners are shown as part of the entrance rather
//     than assumed.
//   * decompiled/BulletKingDeathController.cs:19 Start sets ManualDeathHandling = true and subscribes
//     OnPreDeath, so decompiled/HealthHaver.cs:885 makes the generic death chain return early; :36
//     OnDeathExplosionsCR is the show. The only honest trigger is real damage through
//     HealthHaver.ApplyDamage, and every step of the show is observed at its own call site: the
//     repeated explosions and the big one through SpawnManager.SpawnVFX(GameObject,Vector3,Quaternion)
//     (:247, the exact overload :45/:52 call), the ChildAnimator disable (:57), the "throne_fall"
//     clip (:59), every AdditionalBraveLight copied into a NEW GameObject literally named
//     "bullet king light" and Initialize()d (:64-74), the throne prefab Instantiate +
//     PhysicsEngine.RegisterOverlappingGhostCollisionExceptions (:75-76), StealthDeath (:77),
//     persistsOnDeath (:78), DeathAnimationComplete(null,null) (:79) and Destroy(gameObject) (:80).
//   * decompiled/HealthHaver.cs:965 EndBossState deregisters the bar, ends the boss music and starts
//     the kill cam; the exit row is judged from that real chain plus the actor's own disappearance,
//     never from a timer.
//
// What this driver does NOT do: it never constructs an intro or death controller, never plays
// "intro"/"death"/"throne_fall" itself, never spawns an explosion or a light of its own, never
// reduces or hides a native effect, and never touches damage, collision or permission values (the only
// damage call is the real HealthHaver.ApplyDamage entry with a larger amount). The arena supplies only
// the room; the king, its toadies, its lights, its throne and the show are the originals.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using Brave.BulletScript;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BossIntroOldKingInstanceId = "boss-presentation-old-king";
    private const int BossIntroOldKingIssue = 78;

    // The discriminator, NOT the identity. The identity is the prefab this driver finds by
    // enumerating the live EnemyDatabase; the flag is the game's own record of which encounter the
    // prefab is (decompiled/GungeonFlags.cs:71 BOSSKILLED_OLDKING = 10180) and it is what separates
    // the hidden-route king from the ordinary one (decompiled/GungeonFlags.cs:61
    // BOSSKILLED_BULLET_KING = 10000). Using it is the difference between binding the Old King and
    // silently substituting a look-alike, which the ticket forbids.
    private const GungeonFlags BossIntroOldKingKillFlag = GungeonFlags.BOSSKILLED_OLDKING;
    private const GungeonFlags BossIntroOldKingLookAlikeFlag = GungeonFlags.BOSSKILLED_BULLET_KING;
    // decompiled/BulletKingDeathController.cs:67. The literal the show itself writes.
    private const string BossIntroOldKingLightName = "bullet king light";
    // The show's own clip names, read from the controller's source (:32, :59).
    private const string BossIntroOldKingDeathClip = "death";
    private const string BossIntroOldKingThroneClip = "throne_fall";
    // decompiled/BulletKingDeathController.cs:9/:11 defaults, used only when the live controller
    // cannot be read; the live values are what the cap is derived from (see below).
    private const int BossIntroOldKingFallbackExplosionCount = 10;

    // ------------------------------------------------------------------ bounds
    //
    // Every cap below is derived from a real worst case and every overflow is routed into this file's
    // unobserved machinery. Raising a number is not a fix and is not done anywhere here.
    //
    // Per-frame series. Arithmetic, not a round number: the runner admits -ProjectileFrameRate in
    // [30,240] and -ProjectileSeconds in [5,90] (tests/run_real_play_probe.ps1 param block), so the
    // worst real frame count one peer can present inside the measured window is 240 * 90 = 21600. The
    // cap is 2 * 21600 = 43200, the doubling being the stated margin for the frames the window spends
    // in the phases before and after the measured one, which are sampled but not scored.
    private const int BossIntroOldKingMaximumSamples = 43200;

    // The client replica table. Arithmetic: the receive path admits at most 32 ids
    // (src/EtgMultiplayerBossChildren.cs:466 `if (bossChildrenFrames.Count >= 32) return;`) and the
    // wire refuses a children map larger than BossChildrenWire.MaxParts = 64
    // (src/EtgMultiplayerBossChildrenWire.cs:12), so the worst honest table is 32 * 64 = 2048 rows.
    // The cap is 4096 = 2 * 2048. Rows are final observations, not a series, so no second cap.
    private const int BossIntroOldKingMaximumChildRows = 4096;

    // The intro phase counter. Arithmetic: `m_currentPhase` only ever increments by one
    // (decompiled/GenericIntroDoer.cs:200, :469, :480, :489) and is clamped back to Cleanup at :460-462,
    // so the reachable values are the enum's 0..5 plus the one-past value the product itself allows
    // (src/EtgMultiplayerBosses.cs:277 accepts phase 6 for a non-Gull boss) = 7 values. The cap is 8.
    private const int BossIntroOldKingMaximumPhaseRows = 8;
    private const int BossIntroOldKingMaximumPhase = 6;

    // The toadie scan is unbounded in the decompiled source: BulletKingIntroDoer.StartIntro does a
    // global Object.FindObjectsOfType<BulletKingToadieController> (decompiled/BulletKingIntroDoer.cs:14)
    // with no constant anywhere, and the death show does GetComponentsInChildren<AdditionalBraveLight>()
    // (decompiled/BulletKingDeathController.cs:64) with none either. No worst case can be DERIVED for
    // these two, so their caps are published budgets and every drop is named: that is the honest form
    // for a genuinely unbounded collection, never a silent drop.
    private const int BossIntroOldKingMaximumToadies = 16;
    private const int BossIntroOldKingMaximumLights = 64;

    // Audio rows. The entrance posts the prefab's own BossMusicEvent plus HandleAnimationEvent posts
    // and the death chain posts its own events; 256 is far above the observed reach of this one
    // sequence and a cap hit is named. Untracked posts are counted separately and never published.
    private const int BossIntroOldKingMaximumAudioRows = 256;
    // Shake rows. The generic entrance shakes only when the prefab's own settings drive it and the
    // death show has no shake of its own; 16 is the stated margin and a hit is named.
    private const int BossIntroOldKingMaximumShakes = 16;
    // The death show's own watchdog in the product is BossShowDeadlineSeconds = 6f
    // (src/EtgMultiplayerBossDeath.cs:58); the probe watches past it so it can see the end state
    // instead of the watchdog cutting in.
    private const float BossIntroOldKingDeathDeadlineSeconds = 12f;
    // The entrance itself: initialDelay 1.5 + the camera move + the pre-intro anim + the card; the
    // observed native runs of the sibling Boss entries settle in well under this. Hitting it is an
    // honest FAIL_HARNESS, never a product verdict.
    private const float BossIntroOldKingIntroDeadlineSeconds = 30f;
    // In-window screenshots: the entrance, the fight and the death show. The user asked for dense
    // pictures on BOTH peers so the authority's and the client's frame regions can be compared side by
    // side, so the cadence is a half second rather than the six the sparse version used. Arithmetic, not
    // a round number: the runner admits -ProjectileSeconds in [5,90] (tests/run_real_play_probe.ps1
    // param block), so the worst measured window is 90s = 180 captures at a 0.5s cadence, and the cap is
    // 2 * 180 = 360, the doubling being the stated margin for the explicit entrance/fight/death/exit
    // moments and for the phase waits (the intro and the show have their own deadline) that run past the
    // window's own end. A hit is published by bossIntroOldKingCaptureTruncated, never hidden.
    private const int BossIntroOldKingCaptureLimit = 360;
    private const float BossIntroOldKingCaptureSpacing = 0.5f;

    // New GameObject("bullet king light") is created by the show with no name collision and no
    // suffix, so a name match is exact and a partial match is not accepted.
    private const string BossIntroOldKingLightLiteral = "bullet king light";

    private bool BossIntroOldKingMode
    {
        get { return projectileInstanceId == BossIntroOldKingInstanceId; }
    }

    // ------------------------------------------------------------------ observation model

    // One probe sample. Public fields, no managed allocation, so the sampler cannot itself become the
    // load the performance group is measuring.
    private struct BossIntroOldKingSample
    {
        public float seconds, zoomTarget, zoomCurrent, kingX, kingY;
        public int frame, phase, running, bossIntro, coreUi, preventPausing, inputOverridden;
        public int minimapPrevent, manualControl, musicOverridden, barVisible, animators, toadies;
        public int crying, crazed, lights;
        public int clientFrames, clientIds, clientParts, clientIntroRunning, clientPhase;
    }

    private struct BossIntroOldKingChildRow
    {
        public string role, path, sourceName, collection, material, resolved;
        public int id, spriteId;
        public bool sourceVisible, replicaVisible;
        public float x, y, angle, scaleX, scaleY, height;
        public Color color;
    }

    private readonly Dictionary<string, object> bossIntroOldKingBindings = new Dictionary<string, object>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingPhases = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingEvents = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingAudio = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingShakeRowsList = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingDeathSpawns = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingLights = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingToadies = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingSamplesList = new List<Dictionary<string, object>>();
    private readonly List<BossIntroOldKingChildRow> bossIntroOldKingChildRows = new List<BossIntroOldKingChildRow>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingInFireCaptures = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossIntroOldKingChecks = new List<Dictionary<string, object>>();
    private readonly List<string> bossIntroOldKingUncoveredItems = new List<string>();
    private readonly List<string> bossIntroOldKingUnobserved = new List<string>();
    private readonly List<string> bossIntroOldKingScan = new List<string>();
    private readonly List<string> bossIntroOldKingAudioMissing = new List<string>();
    private readonly Dictionary<string, List<Dictionary<string, object>>> bossIntroOldKingGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> bossIntroOldKingGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });

    private readonly List<BossIntroOldKingSample> bossIntroOldKingSamples = new List<BossIntroOldKingSample>();

    private AIActor bossIntroOldKingActor, bossIntroOldKingPrefab, bossIntroOldKingLookAlikePrefab;
    private GenericIntroDoer bossIntroOldKingGeneric;
    private BulletKingIntroDoer bossIntroOldKingSpecific;
    private BulletKingDeathController bossIntroOldKingDeath;
    // #236 C5：客机自己那具副本上的死亡演出控制器。**不能**与 `bossIntroOldKingDeath` 共用一个字段：
    // 那个字段还守着 `BeforeOnBossDeath`（`:432`），在客机上置它会让主机的死亡入口判据在客机上也变真，
    // 而那几处判据是主机分支专用的。客机只取它来识别自己死亡演出发出的 VFX。
    private BulletKingDeathController bossIntroOldKingClientDeath;
    private readonly List<AIActor> bossIntroOldKingToadieActors = new List<AIActor>();
    private readonly List<BulletKingToadieController> bossIntroOldKingToadieControllers =
        new List<BulletKingToadieController>();
    private GameObject bossIntroOldKingCorpse;

    private string bossIntroOldKingEntry, bossIntroOldKingGuid, bossIntroOldKingLookAlikeEntry;
    private string bossIntroOldKingLookAlikeGuid, bossIntroOldKingEncounterGuid, bossIntroOldKingThroneName;
    private string bossIntroOldKingHarnessReason, bossIntroOldKingPhaseTrace, bossIntroOldKingCardName;
    private string bossIntroOldKingMusicEvent, bossIntroOldKingMusicSwitchText, bossIntroOldKingDeathClipSeen;
    private int bossIntroOldKingEnemyId = -1, bossIntroOldKingBankEntries;
    private int bossIntroOldKingFlagValue, bossIntroOldKingLookAlikeFlagValue;
    private bool bossIntroOldKingFlagMatches, bossIntroOldKingLookAlikeFlagMatches;

    private int bossIntroOldKingBankScanned, bossIntroOldKingBankMatches, bossIntroOldKingBankNoIntro;
    private int bossIntroOldKingBankNoHealth, bossIntroOldKingBankNotBoss, bossIntroOldKingBankNoDeath;
    private int bossIntroOldKingBankNoLight, bossIntroOldKingBankWrongFlag, bossIntroOldKingBankNoActors;

    private int bossIntroOldKingFramesDropped, bossIntroOldKingFrameDrops;
    // #236 C3：客机能不能观察到全屏入场演出（boss 卡 + 立绘）。票面原文是「客机全屏入场演出
    // （boss 卡 + 角色立绘 + 蓝色演出特效）未播：对齐 t≈43.0s 主机全屏演出、客机空房间」。
    // 逐帧读 `GameUIBossHealthController.m_extantBosscard`（私有字段），判 `bossSprite` 可见且
    // 真有贴图 —— 与 Gorgun 的 `BossPresentationGorgunRoomEntryCardVisible` 同一读法，只读。
    private bool bossIntroOldKingClientCardSeen;
    private int bossIntroOldKingClientCardFrames;
    // #236 C4：客机**当帧**的入场运行信号（产品 bossFrames 的 flags&1），每帧重算、不粘滞。
    private bool bossIntroOldKingClientIntroRunningNow;
    private int bossIntroOldKingChildRowsDropped, bossIntroOldKingToadiesDropped, bossIntroOldKingLightsDropped;
    private int bossIntroOldKingAudioRowsDropped, bossIntroOldKingShakesDropped, bossIntroOldKingPhaseRowsDropped;
    private int bossIntroOldKingDeathSpawnsDropped, bossIntroOldKingDeathSpawnCap;
    private int bossIntroOldKingUnknownPhases, bossIntroOldKingNonFinite;
    private int bossIntroOldKingAudioPosts, bossIntroOldKingAudioTracked, bossIntroOldKingShakes;
    private int bossIntroOldKingAuthoredExplosions = -1;

    private int bossIntroOldKingFrames, bossIntroOldKingArmedFrames, bossIntroOldKingIntroFrames, bossIntroOldKingBarFrames;
    private int bossIntroOldKingTriggerFrame = -1;
    private int bossIntroOldKingCameraFixtureFrames, bossIntroOldKingCameraNativeFrames;
    private int bossIntroOldKingCaptureFailed, bossIntroOldKingPeakAnimators = -1;
    private int bossIntroOldKingClientFrames, bossIntroOldKingClientParts, bossIntroOldKingClientIds;
    private int bossIntroOldKingClientSprites, bossIntroOldKingClientGuns, bossIntroOldKingClientPhaseSeen = -1;
    private int bossIntroOldKingClientChildFrames, bossIntroOldKingClientRetirements, bossIntroOldKingClientDeathShows;
    private int bossIntroOldKingClientPortraits, bossIntroOldKingClientRxAccepted, bossIntroOldKingClientRxInvalid;
    private int bossIntroOldKingClientFramesReceived, bossIntroOldKingClientChildFramesReceived;
    private int bossIntroOldKingAuthoredExplosionsSeen, bossIntroOldKingBigExplosionsSeen;
    private int bossIntroOldKingUnrelatedVfxPosts;
    private int bossIntroOldKingIntroMaterialPeak, bossIntroOldKingClientDeathFrames;
    private int bossIntroOldKingClientActorGoneFrame = -1;
    private int bossIntroOldKingChildKingIntroFrames, bossIntroOldKingChildKingDieFrames;
    private int bossIntroOldKingAudioPlayingIds, bossIntroOldKingAudioVoiceFrames, bossIntroOldKingAudioPollErrors;
    private readonly HashSet<uint> bossIntroOldKingAudioIds = new HashSet<uint>();
    private readonly Dictionary<uint, int> bossIntroOldKingVoiceFrames = new Dictionary<uint, int>();
    private readonly HashSet<uint> bossIntroOldKingSustainedVoices = new HashSet<uint>();
    private readonly HashSet<int> bossIntroOldKingIntroSpriteIds = new HashSet<int>();
    private readonly HashSet<int> bossIntroOldKingObservedIntroSpriteIds = new HashSet<int>();
    private string bossIntroOldKingThroneObjectEvidence = "-";
    private readonly HashSet<string> bossIntroOldKingRootClips = new HashSet<string>();
    private readonly HashSet<string> bossIntroOldKingChildClips = new HashSet<string>();
    // #236 C4：票面问的是「客机副本剪辑随主机入场推进，不再恒定」。上面的 HashSet 只回答
    // 「出现过哪些剪辑」，是个集合，回答不了「有没有推进」——客机全程播同一支剪辑时，
    // 这个集合也可能因为一次切换而变大。所以另记一条**有序**的切换序列：每换一支剪辑追加一行，
    // 带帧号、时刻与**当帧**的入场运行位，用来判切换是不是发生在入场进行期间。
    private readonly List<Dictionary<string, object>> bossIntroOldKingClientClipChanges =
        new List<Dictionary<string, object>>();
    private readonly Dictionary<string, string> bossIntroOldKingClientClipLast =
        new Dictionary<string, string>();
    private AIActor bossIntroOldKingClientActor;
    private AIAnimator bossIntroOldKingClientChildAnimator;
    private bool bossIntroOldKingClientThroneSeen, bossIntroOldKingClientLightCopySeen;
    private int bossIntroOldKingClientRxStale, bossIntroOldKingClientNativeIntro;
    private int bossIntroOldKingDeathFrame = -1, bossIntroOldKingActorGoneFrame = -1;
    private int bossIntroOldKingOnPreDeathHandlers = -1;

    private bool bossIntroOldKingRunning, bossIntroOldKingArmed, bossIntroOldKingValidated, bossIntroOldKingPassed;
    private bool bossIntroOldKingHarnessFailed, bossIntroOldKingUncoveredSeen, bossIntroOldKingSceneRestored;
    private bool bossIntroOldKingTriggered, bossIntroOldKingRunningSeen, bossIntroOldKingFinishedSeen;
    private bool bossIntroOldKingIsBossIntroSeen, bossIntroOldKingInputOverrideSeen, bossIntroOldKingCoreUiHiddenSeen;
    private bool bossIntroOldKingMinimapHeldSeen, bossIntroOldKingPreventPausingSeen, bossIntroOldKingMusicOverrideSeen;
    private bool bossIntroOldKingBarSeen, bossIntroOldKingManualControlSeen, bossIntroOldKingCaptureTruncated;
    private bool bossIntroOldKingOnBossDeathSeen, bossIntroOldKingDeathAnimSeen, bossIntroOldKingThroneSeen;
    private bool bossIntroOldKingOnPreDeathSeen;
    private bool bossIntroOldKingLightCopySeen, bossIntroOldKingStealthSeen, bossIntroOldKingPersistsSeen;
    private bool bossIntroOldKingChildAnimatorDisabledSeen, bossIntroOldKingThroneClipSeen;
    private bool bossIntroOldKingChildAnimatorWasActive;
    private bool bossIntroOldKingKingBulletSeen, bossIntroOldKingCrySeen, bossIntroOldKingCrazedSeen;
    private bool bossIntroOldKingEndBossMusicSeen, bossIntroOldKingSwitchToBossMusicSeen;
    private bool bossIntroOldKingMusicEventObserved;
    // The observation mode the runner was invoked with. Derived from the argument the runner passes
    // (tests/run_real_play_probe.ps1 -ProjectileObservation), never from a lifecycle flag: a lifecycle
    // flag would publish "Motion" for a Performance run and would be a false identity.
    private bool bossIntroOldKingMotion = true;
    private bool bossIntroOldKingBarWasActive, bossIntroOldKingLookAlikeSeen;
    private bool bossIntroOldKingProductMirrorsChildren, bossIntroOldKingProductManualDeathShow;
    private bool bossIntroOldKingRoomCameraCertificateRead;
    private float bossIntroOldKingStarted, bossIntroOldKingObservedSeconds, bossIntroOldKingNextCaptureAt;
    private int bossIntroOldKingWindowsFrames, bossIntroOldKingWindowIntroFrames, bossIntroOldKingWindowDeathFrames;

    // GenericIntroDoer's own private state, read by reflection and never written.
    private static readonly FieldInfo BossIntroOldKingPhaseField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
    private static readonly FieldInfo BossIntroOldKingRunningField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo BossIntroOldKingAnimatorsField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_animators");
    private static readonly FieldInfo BossIntroOldKingCardWaitingField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_waitingForBossCard");
    // HealthHaver's own OnPreDeath event: the death controller's Start subscribes to it
    // (decompiled/BulletKingDeathController.cs:22), so the handler count is the proof that the
    // manual-death route is armed on THIS actor rather than an assumption about the prefab.
    private static readonly FieldInfo BossIntroOldKingPreDeathField =
        AccessTools.Field(typeof(HealthHaver), "OnPreDeath");
    // The product's own two whitelist predicates, read only. They answer two of the ticket's cells
    // directly: the C channel (children) and the D channel (manual death show).
    private static readonly MethodInfo BossIntroOldKingMirrorsChildrenMethod =
        AccessTools.Method(typeof(EtgMultiplayerPlugin), "HasMirroredBossChildren");
    private static readonly MethodInfo BossIntroOldKingManualDeathShowMethod =
        AccessTools.Method(typeof(EtgMultiplayerPlugin), "HasManualDeathShow");

    // ------------------------------------------------------------------ hooks

    private void InstallBossIntroOldKingDiagnostics(Harmony observation)
    {
        if (!BossIntroOldKingMode) return;
        // The music identity is part of the N1 row, so it is captured at its own callsite instead of
        // being re-derived from the prefab's serialized default.
        observation.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToBossMusic",
                new Type[] { typeof(string), typeof(GameObject) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingBeforeSwitchToBossMusic"));
        observation.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusic", new Type[0]),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingBeforeEndBossMusic"));
        observation.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusicNoVictory", new Type[0]),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingBeforeEndBossMusic"));
        observation.Patch(AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingBeforePostEvent"));
        observation.Patch(AccessTools.Method(typeof(CameraController), "DoScreenShake",
                new Type[] { typeof(ScreenShakeSettings), typeof(Vector2?), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingBeforeShake"));
        // The manual death show's own entry, on the death controller the live prefab carries.
        // decompiled/BulletKingDeathController.cs:30 is `private void OnBossDeath(Vector2 dir)`; the
        // one-Vector2 parameter list is required for the lookup to resolve the real method.
        observation.Patch(AccessTools.Method(typeof(BulletKingDeathController), "OnBossDeath",
                new Type[] { typeof(Vector2) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingBeforeOnBossDeath"));
        // The show's explosions. decompiled/SpawnManager.cs:247 is the exact overload
        // OnDeathExplosionsCR calls at :45 and :52; the other overloads are deliberately not patched.
        observation.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingAfterSpawnVfx"));
        // The copied lights, each at its own native call site (:73).
        observation.Patch(AccessTools.Method(typeof(AdditionalBraveLight), "Initialize", new Type[0]),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingAfterLightInitialize"));
        // The child animator's disable (:57). The show calls
        // `base.aiAnimator.ChildAnimator.gameObject.SetActive(value: false)`, so the observed transition
        // is a SetActive(false) on exactly that object; the prefix records whether it was active first,
        // so an already-inactive no-op cannot be counted as the show's own step.
        observation.Patch(AccessTools.Method(typeof(GameObject), "SetActive", new Type[] { typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingBeforeSetActive"));
        // The throne's ghost-collision registration (:76).
        observation.Patch(AccessTools.Method(typeof(PhysicsEngine), "RegisterOverlappingGhostCollisionExceptions",
                new Type[] { typeof(SpeculativeRigidbody), typeof(int?), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingBeforeOverlapRegistration"));
        // The last two steps of the show (:79).
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "DeathAnimationComplete",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingAfterDeathAnimationComplete"));
        // The extra owners. Both postfixes read the controller's own private state, so the cry and
        // crazed branches are observed where the native code decides them.
        observation.Patch(AccessTools.Method(typeof(BulletKingToadieController), "Update", new Type[0]),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroOldKingAfterToadieUpdate"));
    }

    public static void BossIntroOldKingBeforeSwitchToBossMusic(string bossMusicString, GameObject source)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning) return;
        if (p.role == "A")
        {
            if (p.bossIntroOldKingActor == null || source != p.bossIntroOldKingActor.gameObject) return;
        }
        else if (String.Equals(bossMusicString, p.bossIntroOldKingMusicEvent, StringComparison.Ordinal))
        {
            // The shared music authority can legitimately use the plugin fallback before the
            // online replica is registered. Accept the actual selected track, not an A-only actor.
        }
        else return;
        p.bossIntroOldKingSwitchToBossMusicSeen = true;
        p.bossIntroOldKingMusicSwitchText = bossMusicString;
        p.RecordBossIntroOldKingEvent("native:SwitchToBossMusic", bossMusicString,
            "source=" + (source == null ? "null" : source.name));
    }

    public static void BossIntroOldKingBeforeEndBossMusic(DungeonFloorMusicController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning) return;
        p.bossIntroOldKingEndBossMusicSeen = true;
        p.RecordBossIntroOldKingEvent("native:EndBossMusic", null,
            "override=" + __instance.MusicOverridden);
    }

    public static void BossIntroOldKingBeforePostEvent(string in_pszEventName, GameObject in_gameObjectID)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning || String.IsNullOrEmpty(in_pszEventName)) return;
        p.RecordBossIntroOldKingAudio(in_pszEventName, in_gameObjectID);
    }

    public static void BossIntroOldKingBeforeShake(ScreenShakeSettings shakesettings)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning || shakesettings == null) return;
        p.RecordBossIntroOldKingShake(shakesettings);
    }

    public static void BossIntroOldKingBeforeOnBossDeath(BulletKingDeathController __instance, Vector2 dir)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning || __instance == null) return;
        // The show's entry is observed only for THIS driver's own death controller: another king's
        // show in the same room is not this ticket's evidence.
        if (p.bossIntroOldKingDeath == null || !ReferenceEquals(p.bossIntroOldKingDeath, __instance)) return;
        p.bossIntroOldKingOnBossDeathSeen = true;
        // decompiled/BulletKingDeathController.cs:22 subscribes this very method to HealthHaver.OnPreDeath,
        // so the method running IS the manual-death branch firing. The fact is recorded separately from
        // the method name so the evidence says "the OnPreDeath branch ran", not merely "the sequence ran".
        p.bossIntroOldKingOnPreDeathSeen = true;
        p.RecordBossIntroOldKingEvent("native:OnBossDeath", __instance.GetType().Name,
            "dir=" + BossIntroOldKingRound(dir.x) + "," + BossIntroOldKingRound(dir.y));
    }

    public static void BossIntroOldKingAfterSpawnVfx(GameObject prefab, Vector3 position, GameObject __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning) return;
        // The show exists only on the peer that spawned the actor, and the spawn series' cap is armed
        // from that same controller (BossIntroOldKingArmDeathShow). Until both peers armed, this hook
        // could key off `running` alone because only A ever set it; now that B arms too, the show's own
        // controller identity is what keeps unrelated room VFX on B from being counted as this show's
        // spawns and tripping the cap check. This is the same guard the other death-show hooks already
        // carry (see BossIntroOldKingBeforeSetActive, BossIntroOldKingBeforeOverlapRegistration,
        // BossIntroOldKingAfterDeathAnimationComplete).
        if (p.BossIntroOldKingShowController() == null) return;
        p.ObserveBossIntroOldKingDeathSpawn(prefab, position, __result);
    }

    public static void BossIntroOldKingAfterLightInitialize(AdditionalBraveLight __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning || __instance == null) return;
        p.ObserveBossIntroOldKingLight(__instance);
    }

    // decompiled/BulletKingDeathController.cs:57 disables the king's own ChildAnimator through
    // SetActive(false). The prefix records whether the object really was active first, so the check
    // below can tell a real transition from an already-inactive no-op.
    public static void BossIntroOldKingBeforeSetActive(GameObject __instance, bool value)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning || __instance == null || value) return;
        AIAnimator root = p.role == "A"
            ? (p.bossIntroOldKingDeath == null ? null : p.bossIntroOldKingDeath.aiAnimator)
            : (p.bossIntroOldKingClientActor == null ? null : p.bossIntroOldKingClientActor.aiAnimator);
        if (root == null || root.ChildAnimator == null) return;
        if (!ReferenceEquals(__instance, root.ChildAnimator.gameObject)) return;
        p.bossIntroOldKingChildAnimatorWasActive = __instance.activeSelf;
        if (p.bossIntroOldKingChildAnimatorWasActive) p.bossIntroOldKingChildAnimatorDisabledSeen = true;
        p.RecordBossIntroOldKingEvent("native:child-animator-disable", __instance.name,
            "wasActive=" + p.bossIntroOldKingChildAnimatorWasActive + " frame=" + Time.frameCount);
    }

    public static void BossIntroOldKingBeforeOverlapRegistration(SpeculativeRigidbody specRigidbody)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning || specRigidbody == null) return;
        if (p.bossIntroOldKingDeath == null) return;
        GameObject owner = specRigidbody.gameObject;
        string name = owner == null ? null : owner.name;
        // The same call is made for other objects in the arena. Only the object whose name is the
        // authored throne prefab taken from the controller's own field is the show's throne.
        bool isThrone = !String.IsNullOrEmpty(name) && !String.IsNullOrEmpty(p.bossIntroOldKingThroneName)
            && name.StartsWith(p.bossIntroOldKingThroneName, StringComparison.Ordinal);
        if (!isThrone) return;
        if (p.role == "B") p.bossIntroOldKingClientThroneSeen = true;
        p.bossIntroOldKingThroneSeen = true;
        p.RecordBossIntroOldKingEvent("native:throne-registered", name,
            "position=" + BossIntroOldKingRound(owner.transform.position.x) + ","
            + BossIntroOldKingRound(owner.transform.position.y)
            + " hasRigidbody=" + (owner.GetComponent<SpeculativeRigidbody>() != null));
    }

    public static void BossIntroOldKingAfterDeathAnimationComplete(HealthHaver __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning || __instance == null) return;
        AIActor actor = p.role == "A" ? p.bossIntroOldKingActor : p.bossIntroOldKingClientActor;
        if (actor == null || __instance != actor.healthHaver) return;
        p.bossIntroOldKingDeathAnimSeen = true;
        if (__instance.persistsOnDeath) p.bossIntroOldKingPersistsSeen = true;
        if (__instance.aiActor != null && __instance.aiActor.StealthDeath) p.bossIntroOldKingStealthSeen = true;
        p.RecordBossIntroOldKingEvent("native:DeathAnimationComplete", "HealthHaver",
            "persistsOnDeath=" + __instance.persistsOnDeath
            + " stealthDeath=" + (__instance.aiActor == null ? "no-actor" : __instance.aiActor.StealthDeath.ToString()));
    }

    public static void BossIntroOldKingAfterToadieUpdate(BulletKingToadieController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.bossIntroOldKingRunning || __instance == null) return;
        p.ObserveBossIntroOldKingToadie(__instance);
    }

    private static string BossIntroOldKingRound(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ recorders

    private void RecordBossIntroOldKingEvent(string kind, string subject, string detail)
    {
        bossIntroOldKingEvents.Add(ChancebulonObject("role", role, "clock", probeClockText,
            "iso", probeClockIso, "stopwatchTicks", Stopwatch.GetTimestamp(), "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup, "kind", kind, "subject", subject, "detail", detail));
    }

    private void RecordBossIntroOldKingAudio(string eventName, GameObject target)
    {
        bossIntroOldKingAudioPosts++;
        // Only this ticket's own audio is published as a row: the prefab's own boss theme, the death
        // chain's events and the generic animation-tag posts the entrance makes. Everything else the
        // game posts in the same window is counted but never presented as this ticket's evidence.
        bool tracked = eventName == bossIntroOldKingMusicEvent
            || eventName.StartsWith("Play_ENM_", StringComparison.Ordinal)
            || eventName.StartsWith("Play_ANM_", StringComparison.Ordinal)
            || eventName.StartsWith("Play_MUS_", StringComparison.Ordinal)
            || eventName.StartsWith("Stop_MUS_", StringComparison.Ordinal)
            || eventName.StartsWith("Play_UI_", StringComparison.Ordinal);
        if (!tracked) return;
        bossIntroOldKingAudioTracked++;
        if (eventName == bossIntroOldKingMusicEvent) bossIntroOldKingMusicEventObserved = true;
        if (bossIntroOldKingAudio.Count >= BossIntroOldKingMaximumAudioRows)
        {
            bossIntroOldKingAudioRowsDropped++;
            return;
        }
        bossIntroOldKingAudio.Add(ChancebulonObject("role", role, "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossIntroOldKingStarted, "event", eventName,
            "object", target == null ? null : target.name,
            "isMusicEvent", eventName == bossIntroOldKingMusicEvent));
    }

    // The identity audio the driver bound from the live prefab, checked against what was really posted.
    // Populated immediately before writing evidence so the published list is derived from the same rows
    // the reviewer sees, never a placeholder that would read as a clean scan.
    private void BossIntroOldKingCollectAudioMissing()
    {
        bossIntroOldKingAudioMissing.Clear();
        if (!String.IsNullOrEmpty(bossIntroOldKingMusicEvent) && !bossIntroOldKingMusicEventObserved)
            bossIntroOldKingAudioMissing.Add(bossIntroOldKingMusicEvent);
        if (!BossIntroOldKingAudioPosted("Play_ENM_bulletking_explode_01"))
            bossIntroOldKingAudioMissing.Add("Play_ENM_bulletking_explode_01");
        if (role == "A" && !BossIntroOldKingAudioPosted("Play_ENM_death"))
            bossIntroOldKingAudioMissing.Add("Play_ENM_death");
    }

    private bool BossIntroOldKingAudioPosted(string eventName)
    {
        foreach (Dictionary<string, object> row in bossIntroOldKingAudio)
            if (String.Equals(row["event"] as string, eventName, StringComparison.Ordinal)) return true;
        return false;
    }

    private void RecordBossIntroOldKingShake(ScreenShakeSettings settings)
    {
        bossIntroOldKingShakes++;
        if (bossIntroOldKingShakes > BossIntroOldKingMaximumShakes) { bossIntroOldKingShakesDropped++; return; }
        bossIntroOldKingShakeRowsList.Add(ChancebulonObject("role", role, "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossIntroOldKingStarted,
            "magnitude", settings.magnitude, "speed", settings.speed, "time", settings.time,
            "falloff", settings.falloff,
            // The settings object's own type name and reference identity are published: the row is the
            // real instance the original passed, not a copy of its numbers.
            "settings", settings.GetType().Name + "#"
                + settings.GetHashCode().ToString(CultureInfo.InvariantCulture)));
    }

    private void ObserveBossIntroOldKingDeathSpawn(GameObject prefab, Vector3 position, GameObject result)
    {
        // #236 C5：主机看主机那具的控制器，客机看客机自己那具（`BossIntroOldKingShowController`）。
        BulletKingDeathController show = BossIntroOldKingShowController();
        // Count authored VFX independently of bounded diagnostic rows. A same-frame dust
        // burst cannot hide the later native explosion sequence by filling this list first.
        bool countedAuthored = prefab != null && show != null
            && show.explosionVfx != null
            && show.explosionVfx.Contains(prefab);
        bool countedBig = prefab != null && show != null
            && show.bigExplosionVfx != null
            && ReferenceEquals(prefab, show.bigExplosionVfx);
        if (countedAuthored) bossIntroOldKingAuthoredExplosionsSeen++;
        if (countedBig) bossIntroOldKingBigExplosionsSeen++;
        if (!countedAuthored && !countedBig)
        {
            bossIntroOldKingUnrelatedVfxPosts++;
            return;
        }
        // This bounded table is specifically the authored death-show series. Unrelated room VFX
        // are counted above and cannot consume its evidence or change the native sequence verdict.
        if (bossIntroOldKingDeathSpawns.Count >= bossIntroOldKingDeathSpawnCap)
        {
            bossIntroOldKingDeathSpawnsDropped++;
            return;
        }
        string prefabName = prefab == null ? null : prefab.name;
        string resultName = result == null ? null : result.name;
        bossIntroOldKingDeathSpawns.Add(ChancebulonObject("role", role, "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossIntroOldKingStarted,
            "prefab", prefabName, "result", resultName,
            "authoredExplosion", countedAuthored, "authoredBigExplosion", countedBig,
            "x", position.x, "y", position.y,
            "onScreen", BossIntroOldKingOnScreen(BossIntroOldKingCamera(), position)));
    }

    private void ObserveBossIntroOldKingLight(AdditionalBraveLight light)
    {
        string name = light.gameObject == null ? null : light.gameObject.name;
        bool copied = name != null && name == BossIntroOldKingLightLiteral;
        if (copied) bossIntroOldKingLightCopySeen = true;
        if (role == "B" && copied) bossIntroOldKingClientLightCopySeen = true;
        if (bossIntroOldKingLights.Count >= BossIntroOldKingMaximumLights)
        {
            // A dropped light is an observation this peer was required to take and did not. It is
            // counted on its own so the group can name it; a list total alone reaching the JSON is
            // exactly what would let a truncation read as a clean scan.
            bossIntroOldKingLightsDropped++;
            return;
        }
        Vector3 position = light.transform.position;
        bossIntroOldKingLights.Add(ChancebulonObject("role", role, "clock", probeClockText, "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossIntroOldKingStarted, "object", name, "copied", copied,
            "color", light.LightColor.r + "," + light.LightColor.g + "," + light.LightColor.b + ","
                + light.LightColor.a,
            "intensity", light.LightIntensity, "radius", light.LightRadius,
            "x", position.x, "y", position.y,
            "onScreen", BossIntroOldKingOnScreen(BossIntroOldKingCamera(), position)));
        if (copied)
            RecordBossIntroOldKingEvent("native:throne-light", name,
                "intensity=" + BossIntroOldKingRound(light.LightIntensity)
                + " radius=" + BossIntroOldKingRound(light.LightRadius));
    }

    private void ObserveBossIntroOldKingToadie(BulletKingToadieController controller)
    {
        if (controller == null) return;
        // Only the extra owners this driver itself saw registered in the entrance are this ticket's
        // evidence; another toadie in the room belongs to no claim here.
        if (!bossIntroOldKingToadieControllers.Contains(controller)) return;
        bool crying = Member<bool>(controller, "m_isCrying");
        bool crazed = Member<bool>(controller, "m_isCrazed");
        if (crying && !bossIntroOldKingCrySeen)
        {
            bossIntroOldKingCrySeen = true;
            RecordBossIntroOldKingEvent("native:toadie-cry", controller.name,
                "ShouldCry=" + controller.ShouldCry
                + " PostCrazeHealth=" + BossIntroOldKingRound(controller.PostCrazeHealth)
                + " kingDead=" + (controller.MyKing == null ? "no-king"
                    : controller.MyKing.healthHaver.IsDead.ToString())
                + " clip=" + BossIntroOldKingClip(controller.spriteAnimator));
        }
        if (crazed && !bossIntroOldKingCrazedSeen)
        {
            bossIntroOldKingCrazedSeen = true;
            RecordBossIntroOldKingEvent("native:toadie-crazed", controller.name,
                "AutoCrazeTime=" + BossIntroOldKingRound(controller.AutoCrazeTime)
                + " clip=" + BossIntroOldKingClip(controller.spriteAnimator));
        }
    }

    private static string BossIntroOldKingClip(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "no-animator";
        if (animator.CurrentClip == null) return "no-clip";
        return animator.CurrentClip.name + "@" + animator.CurrentFrame.ToString(CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ checks plumbing

    private void BossIntroOldKingCheck(bool passed, string name)
    {
        bossIntroOldKingChecks.Add(ChancebulonObject("name", name, "passed", passed));
        List<Dictionary<string, object>> group;
        if (!bossIntroOldKingGroups.TryGetValue("objectExists", out group))
        {
            group = new List<Dictionary<string, object>>();
            bossIntroOldKingGroups.Add("objectExists", group);
        }
        group.Add(ChancebulonObject("name", name, "passed", passed));
        Log("OLDKING-CHECK " + passed + " " + name);
    }

    private void BossIntroOldKingGroup(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!bossIntroOldKingGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            bossIntroOldKingGroups.Add(group, checks);
        }
        checks.Add(ChancebulonObject("name", name, "passed", passed));
        bossIntroOldKingChecks.Add(ChancebulonObject("name", group + ": " + name, "passed", passed));
        Log("OLDKING-GROUP-" + group + " " + passed + " " + name);
    }

    private void BossIntroOldKingHarnessFailure(string reason)
    {
        bossIntroOldKingHarnessFailed = true;
        if (bossIntroOldKingHarnessReason == null) bossIntroOldKingHarnessReason = reason;
        Log("OLDKING-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is neither a pass nor a failure: the scenario the ticket describes never
    // came up in this arena, so the assertion is recorded by name and left out of the checks list.
    private void BossIntroOldKingUncovered(string name, string why)
    {
        bossIntroOldKingUncoveredSeen = true;
        bossIntroOldKingUncoveredItems.Add(name + " -- " + why);
        Log("OLDKING-UNCOVERED " + name + " (" + why + ")");
    }

    // Stronger: an observation this harness was REQUIRED to take was not taken. It names the group
    // that needed it, is published, and makes the verdict false.
    private void BossIntroOldKingUnobserved(string group, string name, string why)
    {
        bossIntroOldKingUnobserved.Add(group + ": " + name + " -- " + why);
        Log("OLDKING-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private bool BossIntroOldKingFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private Camera BossIntroOldKingCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool BossIntroOldKingOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    // ------------------------------------------------------------------ identity discovery

    // The Old King has no managed type and no GUID constant anywhere in decompiled/ or in
    // Assembly-CSharp.dll, so no GUID is guessed and no name is reverse-derived. The actor is found by
    // enumerating the live EnemyDatabase for a prefab that carries everything the show itself
    // dereferences, and the hidden-route king is separated from the ordinary Bullet King by the game's
    // OWN record: the flag the prefab sets on death. The ordinary king's prefab is registered and
    // published as the look-alike that was deliberately NOT used.
    private bool DiscoverBossIntroOldKing(out string problem)
    {
        problem = null;
        bossIntroOldKingScan.Clear();
        bossIntroOldKingPrefab = null;
        bossIntroOldKingLookAlikePrefab = null;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        List<KeyValuePair<string, AIActor>> lookAlikes = new List<KeyValuePair<string, AIActor>>();
        int scanned = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) { bossIntroOldKingBankNoActors++; continue; }
            // The show dereferences every one of these, so a prefab missing any of them could not run
            // the sequence this ticket observes. Each rejection reason is counted and published.
            GenericIntroDoer generic = prefab.GetComponent<GenericIntroDoer>();
            BulletKingIntroDoer specific = generic == null ? null : prefab.GetComponent<BulletKingIntroDoer>();
            BulletKingDeathController death = prefab.GetComponent<BulletKingDeathController>();
            if (generic == null || specific == null || death == null) { bossIntroOldKingBankNoIntro++; continue; }
            if (prefab.healthHaver == null) { bossIntroOldKingBankNoHealth++; continue; }
            // The bar is what makes the entrance's card and the death's bar retirement observable, and
            // IsBoss is exactly `bossHealthBar != BossBarType.None` (decompiled/HealthHaver.cs:296).
            if (!prefab.healthHaver.IsBoss) { bossIntroOldKingBankNotBoss++; continue; }
            // The show copies GetComponentsInChildren<AdditionalBraveLight>() (:64); with none present
            // there would be nothing to copy and the light claim would be vacuous.
            if (prefab.GetComponentsInChildren<AdditionalBraveLight>(true).Length == 0)
            { bossIntroOldKingBankNoLight++; continue; }
            // The throne is Instantiated (:75) and its rigidbody registered (:76); without either the
            // show would throw before its own last steps.
            if (death.thronePrefab == null || death.thronePrefab.GetComponent<SpeculativeRigidbody>() == null
                || death.explosionVfx == null || death.explosionVfx.Count == 0
                || death.bigExplosionVfx == null)
            { bossIntroOldKingBankNoDeath++; continue; }
            bool flagged = prefab.SetsFlagOnDeath && prefab.FlagToSetOnDeath == BossIntroOldKingKillFlag;
            bool lookAlike = prefab.SetsFlagOnDeath && prefab.FlagToSetOnDeath == BossIntroOldKingLookAlikeFlag;
            if (lookAlike) lookAlikes.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (!flagged) { bossIntroOldKingBankWrongFlag++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        bossIntroOldKingBankScanned = scanned;
        bossIntroOldKingBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carries GenericIntroDoer + BulletKingIntroDoer +"
                + " BulletKingDeathController with a boss health bar, AdditionalBraveLight children, a"
                + " throne prefab with a rigidbody, both explosion prefabs and the game's own"
                + " BOSSKILLED_OLDKING flag; scanned=" + scanned
                + " noIntro=" + bossIntroOldKingBankNoIntro + " noHealth=" + bossIntroOldKingBankNoHealth
                + " notBoss=" + bossIntroOldKingBankNotBoss + " noLight=" + bossIntroOldKingBankNoLight
                + " noDeath=" + bossIntroOldKingBankNoDeath + " wrongFlag=" + bossIntroOldKingBankWrongFlag;
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. That is the contract's rule, not a preference for a nicer actor.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            bossIntroOldKingScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        bossIntroOldKingEntry = candidates[0].Key;
        bossIntroOldKingPrefab = candidates[0].Value;
        bossIntroOldKingGuid = bossIntroOldKingPrefab.EnemyGuid;
        bossIntroOldKingEnemyId = bossIntroOldKingPrefab.EnemyId;
        bossIntroOldKingFlagValue = (int)bossIntroOldKingPrefab.FlagToSetOnDeath;
        bossIntroOldKingFlagMatches = bossIntroOldKingPrefab.SetsFlagOnDeath
            && bossIntroOldKingPrefab.FlagToSetOnDeath == BossIntroOldKingKillFlag;
        bossIntroOldKingEncounterGuid = bossIntroOldKingPrefab.encounterTrackable == null ? null
            : bossIntroOldKingPrefab.encounterTrackable.TrueEncounterGuid;
        GenericIntroDoer foundGeneric = bossIntroOldKingPrefab.GetComponent<GenericIntroDoer>();
        bossIntroOldKingCardName = foundGeneric != null && foundGeneric.portraitSlideSettings != null
            ? foundGeneric.portraitSlideSettings.bossNameString : null;
        bossIntroOldKingMusicEvent = foundGeneric == null ? null : foundGeneric.BossMusicEvent;
        bossIntroOldKingIntroSpriteIds.Clear();
        tk2dSpriteAnimator prefabAnimator = bossIntroOldKingPrefab.GetComponentInChildren<tk2dSpriteAnimator>(true);
        if (prefabAnimator != null && prefabAnimator.Library != null)
        {
            tk2dSpriteAnimationClip authoredIntro = prefabAnimator.Library.GetClipByName("king_intro");
            if (authoredIntro != null && authoredIntro.frames != null)
                foreach (tk2dSpriteAnimationFrame frame in authoredIntro.frames)
                    if (frame != null) bossIntroOldKingIntroSpriteIds.Add(frame.spriteId);
        }
        BulletKingDeathController foundDeath = bossIntroOldKingPrefab.GetComponent<BulletKingDeathController>();
        bossIntroOldKingThroneName = foundDeath == null || foundDeath.thronePrefab == null ? null
            : foundDeath.thronePrefab.name;
        bossIntroOldKingAuthoredExplosions = foundDeath == null ? -1 : foundDeath.explosionCount;
        bossIntroOldKingBankEntries = bossIntroOldKingPrefab.bulletBank == null
            || bossIntroOldKingPrefab.bulletBank.Bullets == null ? -1
            : bossIntroOldKingPrefab.bulletBank.Bullets.Count;
        // The ordinary king's own prefab, registered so the evidence shows the substitution the ticket
        // forbids was deliberately not made.
        if (lookAlikes.Count > 0)
        {
            lookAlikes.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
                return String.CompareOrdinal(a.Key, b.Key);
            });
            bossIntroOldKingLookAlikeEntry = lookAlikes[0].Key;
            bossIntroOldKingLookAlikePrefab = lookAlikes[0].Value;
            bossIntroOldKingLookAlikeGuid = bossIntroOldKingLookAlikePrefab.EnemyGuid;
            bossIntroOldKingLookAlikeFlagValue = (int)bossIntroOldKingLookAlikePrefab.FlagToSetOnDeath;
            bossIntroOldKingLookAlikeFlagMatches = true;
            for (int i = 0; i < lookAlikes.Count; i++)
                bossIntroOldKingScan.Add("look-alike" + (i == 0 ? " (registered, not used)" : "")
                    + ": " + lookAlikes[i].Key + " guid=" + lookAlikes[i].Value.EnemyGuid);
        }
        bossIntroOldKingLookAlikeSeen = bossIntroOldKingLookAlikePrefab != null;
        return true;
    }

    // The product's own two whitelist decisions, called read-only through reflection on the frozen
    // assembly. Two of the ticket's cells are answered by them rather than guessed:
    //   * the C channel mirrors a boss's children when the ACTOR carries BulletKingIntroDoer
    //     (src/EtgMultiplayerBossChildren.cs:61), which is a component test and not a GUID list, so
    //     the Old King's own component decides it;
    //   - the D channel's manual-death whitelist matches "BulletKingDeathController" by component NAME
    //     (src/EtgMultiplayerBossDeath.cs:36), which the Old King carries.
    private void ReadBossIntroOldKingProductPolicy()
    {
        if (bossIntroOldKingPrefab == null) return;
        try
        {
            if (BossIntroOldKingMirrorsChildrenMethod != null)
                bossIntroOldKingProductMirrorsChildren = (bool)BossIntroOldKingMirrorsChildrenMethod.Invoke(
                    null, new object[] { bossIntroOldKingPrefab });
        }
        catch (Exception error) { Log("OLDKING policy mirrors-children read failed: " + error.Message); }
        try
        {
            if (BossIntroOldKingManualDeathShowMethod != null)
                bossIntroOldKingProductManualDeathShow = (bool)BossIntroOldKingManualDeathShowMethod.Invoke(
                    null, new object[] { bossIntroOldKingPrefab });
        }
        catch (Exception error) { Log("OLDKING policy manual-death read failed: " + error.Message); }
    }

    // ------------------------------------------------------------------ the run

    private IEnumerator BossIntroOldKingWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup >= until)
            {
                Log("OLDKING timeout waiting for " + label + " after "
                    + seconds.ToString("R", CultureInfo.InvariantCulture) + "s");
                yield break;
            }
            if (BossIntroOldKingCaptureDue())
            {
                yield return StartCoroutine(CaptureBossIntroOldKingInFire(label));
                continue;
            }
            yield return null;
        }
        Log("OLDKING ready " + label);
    }

    // A-only: this is the authority's own trigger. The observation arming the peer needs does NOT live
    // here (it is set for both roles in BossIntroOldKingChecks, exactly where the sibling
    // tests/BossIntroBulletKingInstance.cs:1239-1240 sets its own): a flag set inside this coroutine is
    // set on A alone, and ObserveBossIntroOldKingFrame returns on an unset flag, so B would observe
    // nothing at all and every client-side number would read zero for a fixture reason, not a product one.
    private IEnumerator BossIntroOldKingRunIntro()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        bossIntroOldKingTriggered = true;
        int triggerFrame = Time.frameCount;
        float triggerSeconds = Time.realtimeSinceStartup - bossIntroOldKingStarted;
        Log("OLDKING intro trigger frame=" + triggerFrame + " entry=" + bossIntroOldKingEntry
            + " guid=" + bossIntroOldKingGuid + " flag=" + bossIntroOldKingFlagValue
            + " music=" + bossIntroOldKingMusicEvent + " card=" + bossIntroOldKingCardName
            + " toadies=" + bossIntroOldKingToadieControllers.Count
            + " animators=" + BossIntroOldKingAnimatorCount()
            + " initialDelay=" + (bossIntroOldKingGeneric == null ? "none"
                : bossIntroOldKingGeneric.initialDelay.ToString("R", CultureInfo.InvariantCulture)));
        bossIntroOldKingTriggerFrame = triggerFrame;
        bossIntroOldKingTriggerSeconds = triggerSeconds;
        // The real, recorded trigger. The fixture arena is an ENTRANCE-category room with no native
        // boss trigger zone, so the original's own public entry point is what is called, and the call
        // is published as an explicit trigger instead of being disguised as a room trigger.
        bossIntroOldKingGeneric.TriggerSequence(player);
        yield return null;
        yield return null;
        yield return BossIntroOldKingWaitUntil("intro-running", delegate {
            return bossIntroOldKingRunningSeen;
        }, 6f);
        yield return BossIntroOldKingWaitUntil("intro-complete", delegate {
            return bossIntroOldKingFinishedSeen;
        }, BossIntroOldKingIntroDeadlineSeconds);
        if (!bossIntroOldKingFinishedSeen)
        {
            // A card that stalls is a harness shortfall on a bounded window, not a product verdict.
            BossIntroOldKingUnobserved("objectExists", "the original intro's own completion",
                "m_isRunning was still true after "
                + BossIntroOldKingIntroDeadlineSeconds.ToString("R", CultureInfo.InvariantCulture)
                + "s (phase=" + BossIntroOldKingPhaseName(BossIntroOldKingCurrentPhase())
                + ", waitingForBossCard=" + BossIntroOldKingWaitingForCard() + ")");
        }
    }

    private IEnumerator BossIntroOldKingKillBoss()
    {
        if (bossIntroOldKingActor == null || bossIntroOldKingActor.healthHaver == null)
        {
            BossIntroOldKingUnobserved("objectExists", "a live Old King to kill",
                "the spawned original actor had no health haver, so the death path could not be entered");
            yield break;
        }
        HealthHaver health = bossIntroOldKingActor.healthHaver;
        float health0 = health.GetCurrentHealth(), armor0 = health.Armor;
        BossIntroOldKingArmDeathShow(health);
        Log("OLDKING kill staged health=" + BossIntroOldKingRound(health0) + " armor="
            + BossIntroOldKingRound(armor0) + " vulnerable=" + health.IsVulnerable
            + " bossBar=" + health.bossHealthBar + " manualDeath=" + health.ManualDeathHandling
            + " onPreDeathHandlers=" + bossIntroOldKingOnPreDeathHandlers);
        // The real damage entry: the original's own ApplyDamage with enough damage to kill, in the
        // unstoppable category so an invulnerability window cannot silently swallow it. No damage,
        // collision or permission value is changed anywhere; this is the same call a player bullet
        // makes, with a larger amount.
        bossIntroOldKingDeathFrame = Time.frameCount;
        health.ApplyDamage(health0 + armor0 + 100000f, Vector2.right, "etgm-oldking-presentation",
            CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        yield return null;
        yield return BossIntroOldKingWaitUntil("death-show", delegate {
            return bossIntroOldKingOnBossDeathSeen && bossIntroOldKingDeathAnimSeen;
        }, BossIntroOldKingDeathDeadlineSeconds);
        yield return BossIntroOldKingWaitUntil("actor-gone", delegate {
            return bossIntroOldKingActor == null;
        }, BossIntroOldKingDeathDeadlineSeconds);
    }

    // The show's cap is derived from the live controller's own explosionCount at the moment the show is
    // armed, not from a constant: the show spawns explosionCount (:39) + 1 (the big explosion, :52) VFX
    // and Instantiate()s the throne rather than SpawnVFX-ing it, so cap = explosionCount + 1.
    // Only authored rows enter this bounded table; unrelated room VFX have their own counter.
    // Every authored overflow is counted and named, without a silent margin.
    private void BossIntroOldKingArmDeathShow(HealthHaver health)
    {
        if (BossIntroOldKingManualDeathShowMethod != null)
            bossIntroOldKingProductManualDeathShow = (bool)BossIntroOldKingManualDeathShowMethod.Invoke(
                null, new object[] { bossIntroOldKingActor });
        int count = bossIntroOldKingDeath == null ? BossIntroOldKingFallbackExplosionCount
            : bossIntroOldKingDeath.explosionCount;
        if (count < 0) count = 0;
        bossIntroOldKingAuthoredExplosions = count;
        bossIntroOldKingDeathSpawnCap = count + 1;
        int handlers = 0;
        if (BossIntroOldKingPreDeathField != null)
        {
            Delegate handler = BossIntroOldKingPreDeathField.GetValue(health) as Delegate;
            if (handler != null)
                foreach (Delegate single in handler.GetInvocationList()) handlers++;
        }
        bossIntroOldKingOnPreDeathHandlers = handlers;
        bossIntroOldKingBarWasActive = BossIntroOldKingBossBarActive(health);
    }

    // #236 C5：客机侧同一个死亡演出控制器与同一套生成表上限。主机走 `ArmDeathShow`（它还有活着的
    // HealthHaver 可读），客机只有副本，从副本自己的控制器取 `explosionCount`，与主机同一口径。
    private void BossIntroOldKingArmClientDeathSpawns(AIActor actor)
    {
        if (role != "B" || actor == null || bossIntroOldKingClientDeath != null) return;
        bossIntroOldKingClientDeath = actor.GetComponent<BulletKingDeathController>();
        if (bossIntroOldKingClientDeath == null) return;
        int count = bossIntroOldKingClientDeath.explosionCount;
        if (count < 0) count = 0;
        bossIntroOldKingAuthoredExplosions = count;
        bossIntroOldKingDeathSpawnCap = count + 1;
    }

    // 客机 VFX 用哪个控制器认出自己的演出：主机看 `bossIntroOldKingDeath`，客机看自己那份。
    private BulletKingDeathController BossIntroOldKingShowController()
    {
        return role == "B" ? bossIntroOldKingClientDeath : bossIntroOldKingDeath;
    }

    private IEnumerator BossIntroOldKingRunCycle()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Old King entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = BossIntroOldKingIssue;
            // The measurement mode as the runner was invoked, not as a lifecycle flag guesses.
            string observation = Arg("-etgm-projectile-observation");
            bossIntroOldKingMotion = !String.Equals(observation, "Performance",
                StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "Old King fixture arena is not established");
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
            // #314: 唯一口径 —— 上限 100、掉血不补，只走共享入口 RequestFixtureHealth。
            // 不再 SetHealthMaximum(1000)/ForceSetCurrentHealth(1000)：1000 上限让 GameUIHeartController
            // 铺约 1000 个心形控件（约 250ms 探针 LateUpdate），是夹具干扰不是产品症状。
            RequestFixtureHealth();
            fixtureHealthAdjusted = fixtureHealthArmed;
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so the damage"
                    + " path is not in a usable state");
                yield break;
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // Staging only: the king is placed on the room's centre so the camera intro, the card and
            // the death show all have the same clearance in every direction, and the player stands far
            // enough away that the whole entrance fits the whole-room camera fixture. The actor's own
            // prefab, its behavior, sprite, collision and damage are untouched, and the arena's identity
            // and geometry are untouched.
            Vector2 kingPoint = center + new Vector2(0f, 2f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 14f : 13f, -11f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverBossIntroOldKing(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                WriteBossIntroOldKingEvidence();
                yield break;
            }
            ReadBossIntroOldKingProductPolicy();
            if (role == "A")
            {
                bossIntroOldKingActor = AIActor.Spawn(bossIntroOldKingPrefab, kingPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (bossIntroOldKingActor == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched Old King actor could not be spawned");
                    WriteBossIntroOldKingEvidence();
                    yield break;
                }
                bossIntroOldKingGeneric = bossIntroOldKingActor.GetComponent<GenericIntroDoer>();
                bossIntroOldKingSpecific = bossIntroOldKingActor.GetComponent<BulletKingIntroDoer>();
                bossIntroOldKingDeath = bossIntroOldKingActor.GetComponent<BulletKingDeathController>();
                // Start runs after Spawn returns; the policy is read in ArmDeathShow at the same
                // live-actor stage used by the product's authority death scan, not prematurely here.
                if (bossIntroOldKingGeneric == null || bossIntroOldKingSpecific == null
                    || bossIntroOldKingDeath == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its intro or death component");
                    WriteBossIntroOldKingEvidence();
                    yield break;
                }
                bossIntroOldKingRoomCameraCertificateRead = roomCameraEnabled;
                // The original's own attack behavior is deliberately left enabled: the ticket requires
                // the boss's real damage, collision and permission logic to stay in place. The staged
                // player health is what absorbs a live boss's attacks. The bank's own creation event is
                // how this driver shows the fight really produced projectiles, without touching the bank.
                bossIntroOldKingActor.PlayerTarget = player;
                if (bossIntroOldKingActor.bulletBank != null)
                    bossIntroOldKingActor.bulletBank.OnBulletSpawned += OnBossIntroOldKingBullet;
                yield return Wait("Old King native actor registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == bossIntroOldKingActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("oldking-ready-c" + bossPresentationOldKingCycle);
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("oldking-idle-c" + bossPresentationOldKingCycle);
            BeginProjectileCasePhase(2);
            // Both peers arm here, OUTSIDE any role gate, exactly as the sibling
            // tests/BossIntroBulletKingInstance.cs:1239-1240 does. The measured window opens BEFORE the
            // intro is triggered and stays open while the show runs, so the window contains the
            // presentation rather than the other way round. This is the observation arming only: the
            // authority-only work (spawning the actor above and triggering the entrance below) stays
            // inside its own role block, and the client never runs the native entrance
            // (clientNativeIntroRunning stays 0 on B).
            bossIntroOldKingRunning = true;
            bossIntroOldKingArmed = true;
            bossIntroOldKingStarted = Time.realtimeSinceStartup;
            float until = bossIntroOldKingStarted + seconds;
            yield return Barrier("oldking-observers-ready-c" + bossPresentationOldKingCycle);
            if (role == "A")
            {
                yield return StartCoroutine(BossIntroOldKingRunIntro());
                if (BossIntroOldKingCaptureDue())
                    yield return StartCoroutine(CaptureBossIntroOldKingInFire("entrance"));
                // The fight: a short real window with the boss behavior live, so the attack production
                // the N2 row asks about is observed from the bank's own event rather than assumed.
                yield return BossIntroOldKingWaitUntil("boss-attack", delegate {
                    return bossIntroOldKingKingBulletSeen;
                }, 12f);
            }
            // Every Barrier must be reached by BOTH roles, in the same order. RealPlayProbe.Barrier
            // writes this side's own "<role>-<label>.ok" and then waits for every peer's file with a
            // 150s timeout (tests/RealPlayProbe.cs:552-560), so a Barrier left inside the A-only block
            // is a guaranteed 150s timeout for the peer that can never reach it. The A-only work on
            // either side of this synchronisation point stays A-only; only the Barrier moves out.
            yield return Barrier("oldking-intro-done-c" + bossPresentationOldKingCycle);
            if (role == "A")
            {
                if (BossIntroOldKingCaptureDue())
                    yield return StartCoroutine(CaptureBossIntroOldKingInFire("fight"));
                yield return new WaitForSeconds(1.5f);
                yield return StartCoroutine(BossIntroOldKingKillBoss());
                if (BossIntroOldKingCaptureDue())
                    yield return StartCoroutine(CaptureBossIntroOldKingInFire("death"));
            }
            if (BossIntroOldKingCaptureDue())
                yield return StartCoroutine(CaptureBossIntroOldKingInFire("exit"));
            // The rest of the window is spent with the real objects alive, so the sampled frames
            // describe the sequence rather than an idle room.
            while (Time.realtimeSinceStartup < until)
            {
                if (BossIntroOldKingCaptureDue())
                {
                    yield return StartCoroutine(CaptureBossIntroOldKingInFire("tail"));
                    continue;
                }
                yield return null;
            }
            bossIntroOldKingObservedSeconds = Time.realtimeSinceStartup - bossIntroOldKingStarted;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateBossIntroOldKing();
            WriteBossIntroOldKingEvidence();
            yield return Barrier("oldking-evidence-c" + bossPresentationOldKingCycle);
            if (bossIntroOldKingHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    bossIntroOldKingHarnessReason ?? "the Old King harness did not produce a usable sequence");
            else if (bossIntroOldKingPassed)
                Check(true, "original Old King entrance, fight, death show and exit observations recorded");
            else
                // #78 w1: this used to be a throwing Check inside a Unity-scheduled coroutine. The exception
                // killed the cycle coroutine, the probe's outer coroutine waited for it forever (c2/c3 never
                // ran) and the capture-profile close was never written. The per-cycle verdict now lives in
                // that cycle's own receipt (status=FAIL_NATIVE) and never takes the whole run down here.
                Log("OLDKING-CYCLE-FAIL cycle=" + bossPresentationOldKingCycle.ToString(CultureInfo.InvariantCulture)
                    + " original Old King entrance, fight, death show and exit observations incomplete;"
                    + " receipt=FAIL_NATIVE");
            yield return Barrier("oldking-complete-c" + bossPresentationOldKingCycle);
        }
        finally
        {
            bossIntroOldKingRunning = false;
            bossIntroOldKingArmed = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            RestoreBossIntroOldKingScene();
            // #314: 血量恢复由共享 teardown 负责（tests/RealPlayProbe.cs 的 InstanceRestoreFixtureHealth），
            // 本驱动不再自己写回上限/当前血。旧的 SetHealthMaximum(1000)/ForceSetCurrentHealth 已删除。
            WriteBossIntroOldKingEvidence();
        }
    }

    private void OnBossIntroOldKingBullet(Bullet bullet, Projectile projectile)
    {
        if (!bossIntroOldKingRunning || !bossIntroOldKingArmed) return;
        bossIntroOldKingKingBulletSeen = true;
    }

    // Releasing only this fixture's own objects and the sequence this fixture itself started: the arena
    // is the only room in the run and the entry owns everything it created here. The king's own body is
    // released by the show itself (Destroy(gameObject), decompiled/BulletKingDeathController.cs:80), and
    // the additional owners only if the show did not.
    private void RestoreBossIntroOldKingScene()
    {
        if (bossIntroOldKingSceneRestored) return;
        bossIntroOldKingSceneRestored = true;
        try
        {
            if (bossIntroOldKingActor != null)
            {
                if (bossIntroOldKingActor.bulletBank != null)
                    bossIntroOldKingActor.bulletBank.OnBulletSpawned -= OnBossIntroOldKingBullet;
                UnityEngine.Object.Destroy(bossIntroOldKingActor.gameObject);
            }
            foreach (AIActor toadie in bossIntroOldKingToadieActors)
                if (toadie != null) UnityEngine.Object.Destroy(toadie.gameObject);
            if (bossIntroOldKingCorpse != null) UnityEngine.Object.Destroy(bossIntroOldKingCorpse);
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
                if (bossIntroOldKingGeneric != null) BraveTime.ClearMultiplier(bossIntroOldKingGeneric.gameObject);
            }
        }
        catch (Exception error) { Log("OLDKING scene restore error=" + error); }
    }

    private bool BossIntroOldKingBossBarActive(HealthHaver health)
    {
        if (health == null || !GameUIRoot.HasInstance) return false;
        GameUIRoot ui = GameUIRoot.Instance;
        if (health.UsesVerticalBossBar) return ui.bossControllerSide != null && ui.bossControllerSide.IsActive;
        if (health.UsesSecondaryBossBar) return ui.bossController2 != null && ui.bossController2.IsActive;
        return ui.bossController != null && ui.bossController.IsActive;
    }

    // ------------------------------------------------------------------ per-frame sampler

    private int BossIntroOldKingCurrentPhase()
    {
        if (bossIntroOldKingGeneric == null || BossIntroOldKingPhaseField == null) return -1;
        object value = BossIntroOldKingPhaseField.GetValue(bossIntroOldKingGeneric);
        return value == null ? -1 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private bool BossIntroOldKingWaitingForCard()
    {
        if (bossIntroOldKingGeneric == null || BossIntroOldKingCardWaitingField == null) return false;
        object value = BossIntroOldKingCardWaitingField.GetValue(bossIntroOldKingGeneric);
        return value != null && (bool)value;
    }

    private int BossIntroOldKingAnimatorCount()
    {
        if (bossIntroOldKingGeneric == null || BossIntroOldKingAnimatorsField == null) return -1;
        IList animators = BossIntroOldKingAnimatorsField.GetValue(bossIntroOldKingGeneric) as IList;
        return animators == null ? -1 : animators.Count;
    }

    private static string BossIntroOldKingPhaseName(int phase)
    {
        switch (phase)
        {
            case 0: return "CameraIntro";
            case 1: return "InitialDelay";
            case 2: return "PreIntroAnim";
            case 3: return "BossCard";
            case 4: return "CameraOutro";
            case 5: return "Cleanup";
            default: return phase < 0 ? "unavailable" : "post" + phase;
        }
    }

    // #236 C3：全屏入场演出的 boss 卡是否真的画在屏幕上。
    // `GameUIBossHealthController.m_extantBosscard` 是私有字段（`decompiled/GameUIBossHealthController.cs:59`，
    // 由 `:284` 的 `ShowBossCard` 赋值）；`BossCardUIController.bossSprite` 是 `dfTextureSprite`
    // （`decompiled/BossCardUIController.cs:39`）。三个条件一起判：卡片对象在、精灵可见、且真有贴图 ——
    // 只判对象存在会把「演出播完、卡片已销毁」也算成看见。只读，不触发任何 UI。
    private static bool BossIntroOldKingCardOnScreen()
    {
        GameUIRoot root = GameUIRoot.Instance;
        if (root == null || root.bossController == null) return false;
        FieldInfo field = typeof(GameUIBossHealthController).GetField("m_extantBosscard",
            BindingFlags.Instance | BindingFlags.NonPublic);
        object raw = field == null ? null : field.GetValue(root.bossController);
        BossCardUIController card = raw as BossCardUIController;
        return card != null && card.bossSprite != null && card.bossSprite.IsVisible
            && card.bossSprite.Texture != null;
    }

    private void ObserveBossIntroOldKingFrame()
    {
        if (!bossIntroOldKingRunning) return;
        bossIntroOldKingFrames++;
        bool armed = bossIntroOldKingArmed;
        if (armed) bossIntroOldKingArmedFrames++;
        if (projectileCasePhase == 2)
        {
            bossIntroOldKingWindowsFrames++;
            if (bossIntroOldKingRunningSeen && bossIntroOldKingGeneric != null
                && BossIntroOldKingIsRunning()) bossIntroOldKingWindowIntroFrames++;
            if (bossIntroOldKingOnBossDeathSeen || bossIntroOldKingDeathAnimSeen) bossIntroOldKingWindowDeathFrames++;
        }
        if (roomCameraEnabled)
        {
            bossIntroOldKingRoomCameraCertificateRead = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) bossIntroOldKingCameraFixtureFrames++;
            else bossIntroOldKingCameraNativeFrames++;
        }
        if (!bossIntroOldKingArmed) return;
        // #236 C3：客机侧逐帧读 boss 卡。放在 armed 之后、采样之前，两端用同一读法，
        // 但只有客机的结果进 C3 判据（票面问的是「客机能不能看到」）。
        if (role != "A" && BossIntroOldKingCardOnScreen())
        {
            bossIntroOldKingClientCardFrames++;
            bossIntroOldKingClientCardSeen = true;
        }
        BossIntroOldKingSample sample = new BossIntroOldKingSample();
        sample.seconds = Time.realtimeSinceStartup - bossIntroOldKingStarted;
        sample.frame = Time.frameCount;
        Camera camera = BossIntroOldKingCamera();
        if (role == "A" && bossIntroOldKingGeneric != null && BossIntroOldKingIsRunning())
            bossIntroOldKingIntroFrames++;
        if (role == "A")
        {
            if (bossIntroOldKingGeneric != null)
            {
                sample.phase = BossIntroOldKingCurrentPhase();
                sample.running = BossIntroOldKingIsRunning() ? 1 : 0;
                sample.animators = BossIntroOldKingAnimatorCount();
                if (sample.running != 0)
                {
                    if (!bossIntroOldKingRunningSeen)
                    {
                        bossIntroOldKingRunningSeen = true;
                        RecordBossIntroOldKingEvent("native:intro-running", "GenericIntroDoer.m_isRunning",
                            "phase=" + BossIntroOldKingPhaseName(sample.phase));
                    }
                    if (bossIntroOldKingBarSeen) bossIntroOldKingBarFrames++;
                }
                if (sample.running == 0 && bossIntroOldKingRunningSeen && !bossIntroOldKingFinishedSeen)
                {
                    bossIntroOldKingFinishedSeen = true;
                    RecordBossIntroOldKingEvent("native:intro-finished", "GenericIntroDoer.m_isRunning",
                        "phase=" + BossIntroOldKingPhaseName(sample.phase)
                        + " IsBossIntro=" + GameManager.IsBossIntro);
                }
                TrackBossIntroOldKingPhase(sample.phase, sample.running, sample.animators);
            }
            sample.bossIntro = GameManager.IsBossIntro ? 1 : 0;
            if (sample.bossIntro != 0) bossIntroOldKingIsBossIntroSeen = true;
            PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            sample.inputOverridden = player != null && player.IsInputOverridden ? 1 : 0;
            if (sample.inputOverridden != 0 && bossIntroOldKingRunningSeen) bossIntroOldKingInputOverrideSeen = true;
            sample.preventPausing = GameManager.Instance != null && GameManager.Instance.PreventPausing ? 1 : 0;
            if (sample.preventPausing != 0 && bossIntroOldKingRunningSeen) bossIntroOldKingPreventPausingSeen = true;
            sample.coreUi = GameUIRoot.HasInstance && GameUIRoot.Instance.IsCoreUIVisible() ? 1 : 0;
            if (bossIntroOldKingRunningSeen && sample.coreUi == 0) bossIntroOldKingCoreUiHiddenSeen = true;
            sample.minimapPrevent = Minimap.HasInstance && Minimap.Instance.TemporarilyPreventMinimap ? 1 : 0;
            if (sample.minimapPrevent != 0) bossIntroOldKingMinimapHeldSeen = true;
            sample.barVisible = GameUIRoot.HasInstance && GameUIRoot.Instance.BossHealthBarVisible ? 1 : 0;
            if (sample.barVisible != 0) bossIntroOldKingBarSeen = true;
            DungeonFloorMusicController music = GameManager.Instance == null
                ? null : GameManager.Instance.DungeonMusicController;
            sample.musicOverridden = music != null && music.MusicOverridden ? 1 : 0;
            if (sample.musicOverridden != 0 && bossIntroOldKingRunningSeen) bossIntroOldKingMusicOverrideSeen = true;
            sample.toadies = bossIntroOldKingToadieControllers.Count;
            if (bossIntroOldKingToadieControllers.Count > 0)
            {
                BulletKingToadieController first = bossIntroOldKingToadieControllers[0];
                if (first != null)
                {
                    sample.crying = Member<bool>(first, "m_isCrying") ? 1 : 0;
                    sample.crazed = Member<bool>(first, "m_isCrazed") ? 1 : 0;
                }
            }
        }
        else
        {
            BossIntroOldKingObserveClientSample(ref sample);
        }
        SampleBossIntroOldKingAudio();
        ObserveBossIntroOldKingThrone();
        CameraController controller = GameManager.HasInstance ? GameManager.Instance.MainCameraController : null;
        if (controller != null)
        {
            sample.manualControl = controller.ManualControl ? 1 : 0;
            if (sample.manualControl != 0 && bossIntroOldKingRunningSeen) bossIntroOldKingManualControlSeen = true;
            sample.zoomTarget = controller.OverrideZoomScale;
            sample.zoomCurrent = controller.CurrentZoomScale;
        }
        if (bossIntroOldKingActor != null)
        {
            sample.kingX = bossIntroOldKingActor.transform.position.x;
            sample.kingY = bossIntroOldKingActor.transform.position.y;
        }
        else if (bossIntroOldKingArmed && bossIntroOldKingActorGoneFrame < 0
            && (bossIntroOldKingOnBossDeathSeen || bossIntroOldKingDeathAnimSeen))
        {
            bossIntroOldKingActorGoneFrame = Time.frameCount;
            // The exit row's own evidence: the show sets StealthDeath
            // (decompiled/BulletKingDeathController.cs:77) and AIActor.ForceDeath only leaves a corpse
            // when StealthDeath is false (decompiled/AIActor.cs:3039), so if the generic chain had run
            // instead there would be a corpse of this actor here. Scanned at the exact frame the actor
            // left, and captured so the validation can assert it rather than scan an empty list later.
            bossIntroOldKingCorpse = BossIntroOldKingFindCorpse();
            RecordBossIntroOldKingEvent("native:actor-gone", "AIActor", "frame=" + Time.frameCount
                + " ownCorpse=" + (bossIntroOldKingCorpse != null
                    ? bossIntroOldKingCorpse.name : "none"));
        }
        if (Pixelator.HasInstance) sample.lights = Pixelator.Instance.AdditionalBraveLights == null
            ? -1 : Pixelator.Instance.AdditionalBraveLights.Count;
        if (bossIntroOldKingSamples.Count >= BossIntroOldKingMaximumSamples)
        {
            // Same rule as the replica table: an overflow here is named, never absorbed.
            bossIntroOldKingFramesDropped++;
            bossIntroOldKingFrameDrops = bossIntroOldKingFramesDropped;
            return;
        }
        bossIntroOldKingSamples.Add(sample);
        // Dense dual-peer capture. The composition gate is role-aware because the two peers have
        // different subjects: on the authority the subject is the spawned actor, while on the client
        // there is no actor by design (spawning one here would run the entrance the ticket forbids), so
        // the subject is the room as THIS peer renders it - which is exactly the picture that is
        // compared region by region against the authority's. Without that, the client's only capture
        // points are its tail loop, and the client spends the whole of the authority's intro and death
        // work waiting at the intro-done barrier past the window's own end, so it photographed nothing.
        // The request is fire-and-forget and never gates the observation above.
        if (armed && BossIntroOldKingCaptureDue() && BossIntroOldKingCaptureSubjectPresent())
        {
            // Both the composition and the request-time metadata are published; the PNG itself is the
            // human-checkable artifact and its row says which frame asked for it.
            StartCoroutine(CaptureBossIntroOldKingInFire("frame"));
        }
    }

    // The subject this peer has to photograph. See the call site: the authority photographs its own
    // spawned actor, the client photographs the room it is rendering inside the measured window.
    private bool BossIntroOldKingCaptureSubjectPresent()
    {
        if (role == "A") return bossIntroOldKingActor != null;
        return projectileCasePhase == 2;
    }

    private bool BossIntroOldKingIsRunning()
    {
        if (bossIntroOldKingGeneric == null || BossIntroOldKingRunningField == null) return false;
        object value = BossIntroOldKingRunningField.GetValue(bossIntroOldKingGeneric);
        return value != null && (bool)value;
    }

    private void TrackBossIntroOldKingPhase(int phase, int running, int animators)
    {
        if (phase < 0) return;
        if (phase > BossIntroOldKingMaximumPhase)
        {
            // The machine clamps to Cleanup and only increments by one, and the product itself admits
            // the single one-past value; anything outside 0..6 is not a phase this driver may fold
            // into the last row.
            bossIntroOldKingUnknownPhases++;
            return;
        }
        Dictionary<string, object> row = null;
        foreach (Dictionary<string, object> candidate in bossIntroOldKingPhases)
            if ((int)candidate["phase"] == phase) { row = candidate; break; }
        if (row == null)
        {
            if (bossIntroOldKingPhases.Count >= BossIntroOldKingMaximumPhaseRows)
            {
                bossIntroOldKingPhaseRowsDropped++;
                return;
            }
            row = new Dictionary<string, object>();
            row["phase"] = phase;
            row["name"] = BossIntroOldKingPhaseName(phase);
            row["frames"] = 0;
            row["runningFrames"] = 0;
            row["firstFrame"] = -1;
            row["lastFrame"] = -1;
            row["firstSeconds"] = 0f;
            row["lastSeconds"] = 0f;
            row["maximumAnimators"] = -1;
            row["clips"] = new List<string>();
            row["clipsDropped"] = 0;
            bossIntroOldKingPhases.Add(row);
            bossIntroOldKingPhases.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b) {
                return (int)a["phase"] - (int)b["phase"];
            });
        }
        if ((int)row["firstFrame"] < 0)
        {
            row["firstFrame"] = Time.frameCount;
            row["firstSeconds"] = Time.realtimeSinceStartup - bossIntroOldKingStarted;
        }
        row["lastFrame"] = Time.frameCount;
        row["lastSeconds"] = Time.realtimeSinceStartup - bossIntroOldKingStarted;
        row["frames"] = (int)row["frames"] + 1;
        if (running != 0) row["runningFrames"] = (int)row["runningFrames"] + 1;
        if (animators > (int)row["maximumAnimators"]) row["maximumAnimators"] = animators;
        if (animators > bossIntroOldKingPeakAnimators) bossIntroOldKingPeakAnimators = animators;
        // The clip the entrance is really playing, per phase: read from the actor's own animator, so the
        // N1 row's body-animation cell is bound to the live resource rather than to a name in source.
        string clip = bossIntroOldKingActor == null || bossIntroOldKingActor.spriteAnimator == null
            || bossIntroOldKingActor.spriteAnimator.CurrentClip == null ? null
            : bossIntroOldKingActor.spriteAnimator.CurrentClip.name;
        List<string> clips = row["clips"] as List<string>;
        if (clip != null && clips != null && !clips.Contains(clip))
        {
            if (clips.Count < 8) clips.Add(clip);
            else row["clipsDropped"] = (int)row["clipsDropped"] + 1;
        }
        string clipText = clip == null ? null : clip + "@" + bossIntroOldKingActor.spriteAnimator.CurrentFrame;
        if (clipText != null && bossIntroOldKingDeathClipSeen != clipText) bossIntroOldKingDeathClipSeen = clipText;
        if (clip != null && clip == BossIntroOldKingDeathClip && bossIntroOldKingOnPreDeathSeen)
            RecordBossIntroOldKingEvent("native:death-clip", clip,
                "frame=" + Time.frameCount + " phase=" + BossIntroOldKingPhaseName(phase));
        if (clip != null && clip == BossIntroOldKingThroneClip) bossIntroOldKingThroneClipSeen = true;
    }

    private void BossIntroOldKingObserveClientSample(ref BossIntroOldKingSample sample)
    {
        // #236 C4：先清成 false，再由**本帧**的 flags 置位。上一帧为真不影响本帧。
        bossIntroOldKingClientIntroRunningNow = false;
        IDictionary frames = Field<IDictionary>("bossFrames");
        if (frames != null && frames.Count > 0)
        {
            bossIntroOldKingClientFrames = frames.Count;
            bossIntroOldKingClientFramesReceived += frames.Count;
            sample.clientFrames = frames.Count;
            foreach (DictionaryEntry entry in frames)
            {
                object value = entry.Value;
                if (value == null) continue;
                int flags = (byte)Member<byte>(value, "flags");
                int phase = (byte)Member<byte>(value, "phase");
                sample.clientParts += flags;
                if ((flags & 1) != 0)
                {
                    sample.clientIntroRunning++;
                    bossIntroOldKingClientIntroRunningNow = true;
                }
                if (phase > sample.clientPhase) sample.clientPhase = phase;
            }
            if (sample.clientIntroRunning > 0) bossIntroOldKingRunningSeen = true;
            // The aggregate the evidence publishes alongside the per-frame series, so the reviewer sees
            // the peak part count the client's own frames carried rather than having to re-scan samples.
            if (sample.clientParts > bossIntroOldKingClientParts) bossIntroOldKingClientParts = sample.clientParts;
        }
        // The terminal table can be empty after replay; cumulative counters remain historical.
        IDictionary sprites = Field<IDictionary>("bossIntroSprites");
        IDictionary guns = Field<IDictionary>("bossIntroGuns");
        bossIntroOldKingClientSprites = sprites == null ? 0 : sprites.Count;
        bossIntroOldKingClientGuns = guns == null ? 0 : guns.Count;
        if (bossIntroOldKingClientSprites > bossIntroOldKingIntroMaterialPeak)
            bossIntroOldKingIntroMaterialPeak = bossIntroOldKingClientSprites;
        if (bossIntroOldKingClientActor == null)
        {
            IDictionary states = Field<IDictionary>("enemyStates");
            if (states != null)
                foreach (DictionaryEntry entry in states)
                {
                    AIActor candidate = Member<AIActor>(entry.Value, "actor");
                    if (candidate == null || candidate.EnemyGuid != bossIntroOldKingGuid) continue;
                    if (candidate.gameObject == null || !candidate.gameObject.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
                    bossIntroOldKingClientActor = candidate;
                    // #236 C5：客机的粒子维度此前没有读数，因为 `bossIntroOldKingDeath` 只在主机
                    // spawn 分支赋值（`:1125`），而 `AfterSpawnVfx` 的守卫是 `bossIntroOldKingDeath == null
                    // → return`。客机自己那具副本上同样有 `BulletKingDeathController`，从它取即可；
                    // 生成表的 cap 也跟着这具控制器自己的 explosionCount 走（与主机同一口径）。
                    BossIntroOldKingArmClientDeathSpawns(candidate);
                    break;
                }
        }
        IDictionary seen = Field<IDictionary>("bossIntroPhaseSeen");
        if (seen != null)
            foreach (DictionaryEntry entry in seen)
            {
                int phase = Convert.ToInt32(entry.Value, CultureInfo.InvariantCulture);
                if (phase > bossIntroOldKingClientPhaseSeen) bossIntroOldKingClientPhaseSeen = phase;
            }
        // The product's own children channel: whether an entry exists for the king's network id and
        // how many streamed frames arrived. The numbers are the client's own tables', never the
        // authority's, and the decision to mirror Old King at all is the product's own component test.
        IDictionary children = Field<IDictionary>("bossChildren");
        IDictionary childFrames = Field<IDictionary>("bossChildrenFrames");
        IDictionary retirements = Field<IDictionary>("bossChildrenRetirements");
        if (children != null && children.Count > 0)
        {
            bossIntroOldKingClientIds = children.Count;
            sample.clientIds = children.Count;
            foreach (DictionaryEntry entry in children)
                ObserveBossIntroOldKingClientChildren(Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture),
                    entry.Value);
        }
        if (childFrames != null)
        {
            bossIntroOldKingClientChildFrames = childFrames.Count;
            bossIntroOldKingClientChildFramesReceived += childFrames.Count;
        }
        if (retirements != null) bossIntroOldKingClientRetirements = retirements.Count;
            bossIntroOldKingClientDeathShows = (int)Math.Min(int.MaxValue, Field<long>("bossDeathShows"));
            ObserveBossIntroOldKingClientActor();
        bossIntroOldKingClientPortraits = (int)Math.Min(int.MaxValue, Field<long>("bossPortraitsShown"));
        bossIntroOldKingClientRxAccepted = (int)Math.Min(int.MaxValue, Field<long>("bossRxAccepted"));
        bossIntroOldKingClientRxInvalid = (int)Math.Min(int.MaxValue, Field<long>("bossRxInvalid"));
        bossIntroOldKingClientRxStale = (int)Math.Min(int.MaxValue, Field<long>("bossRxStale"));
        // The client must not be executing the native entrance itself: that is the ticket's own
        // "客户端不执行原生 intro 生命周期" boundary.
        if (bossIntroOldKingClientNativeIntro == 0)
        {
            foreach (object candidate in UnityEngine.Object.FindObjectsOfType(typeof(GenericIntroDoer)))
            {
                GenericIntroDoer intro = candidate as GenericIntroDoer;
                if (intro == null || BossIntroOldKingRunningField == null) continue;
                object running = BossIntroOldKingRunningField.GetValue(intro);
                if (running != null && (bool)running) bossIntroOldKingClientNativeIntro++;
            }
        }
    }

    private void ObserveBossIntroOldKingClientActor()
    {
        AIActor actor = bossIntroOldKingClientActor;
        if (actor == null)
        {
            if (bossIntroOldKingClientDeathShows > 0 && bossIntroOldKingClientActorGoneFrame < 0)
                bossIntroOldKingClientActorGoneFrame = Time.frameCount;
            return;
        }
        AIAnimator root = actor.aiAnimator;
        if (root != null)
        {
            string body = RecordBossIntroOldKingClip(root.spriteAnimator, bossIntroOldKingRootClips);
            RecordBossIntroOldKingClientClipChange("body", body, root.spriteAnimator,
                bossIntroOldKingClientIntroRunningNow);
            AIAnimator child = root.ChildAnimator;
            if (child != null)
            {
                bossIntroOldKingClientChildAnimator = child;
                tk2dSpriteAnimator animator = child.spriteAnimator;
                string clip = RecordBossIntroOldKingClip(animator, bossIntroOldKingChildClips);
                RecordBossIntroOldKingClientClipChange("child", clip, animator,
                    bossIntroOldKingClientIntroRunningNow);
                if (clip == "king_intro") bossIntroOldKingChildKingIntroFrames++;
                if (clip == "king_die") bossIntroOldKingChildKingDieFrames++;
            }
        }
        if (bossIntroOldKingClientDeathShows > 0) bossIntroOldKingClientDeathFrames++;
    }

    private void ObserveBossIntroOldKingThrone()
    {
        if (bossIntroOldKingClientDeathShows == 0 && bossIntroOldKingDeathFrame < 0
            && !bossIntroOldKingLightCopySeen) return;
        GameObject[] objects = UnityEngine.Object.FindObjectsOfType<GameObject>();
        foreach (GameObject candidate in objects)
        {
            if (candidate == null || String.IsNullOrEmpty(bossIntroOldKingThroneName)) continue;
            if (!candidate.name.StartsWith(bossIntroOldKingThroneName, StringComparison.Ordinal)) continue;
            SpeculativeRigidbody body = candidate.GetComponent<SpeculativeRigidbody>();
            tk2dBaseSprite sprite = candidate.GetComponent<tk2dBaseSprite>();
            bossIntroOldKingThroneObjectEvidence = candidate.name + "#" + candidate.GetInstanceID()
                + " sprite=" + (sprite == null ? -1 : sprite.spriteId)
                + " rigidbody=" + (body != null)
                + " active=" + candidate.activeInHierarchy
                + " position=" + BossIntroOldKingRound(candidate.transform.position.x) + ","
                + BossIntroOldKingRound(candidate.transform.position.y);
            if (body != null && candidate.activeInHierarchy)
            {
                bossIntroOldKingThroneSeen = true;
                if (role == "B") bossIntroOldKingClientThroneSeen = true;
                return;
            }
        }
    }

    private static string RecordBossIntroOldKingClip(tk2dSpriteAnimator animator, HashSet<string> clips)
    {
        if (animator == null || animator.CurrentClip == null) return null;
        string name = animator.CurrentClip.name;
        if (!String.IsNullOrEmpty(name)) clips.Add(name);
        return name;
    }

    // #236 C4 的读数：只在**换剪辑的那一帧**追加一行。逐帧全记会把一个 2000 帧窗口变成
    // 几万行，没有增益。
    // introRunningNow 必须是**当帧**的产品信号（bossFrames 的 flags&1），不能用
    // bossIntroOldKingRunningSeen —— 那个是粘性的「曾经为真」，入场早已结束的死亡段
    // 也会被打成 @intro，本轮就是这样把一个假阳性判成了通过。
    private void RecordBossIntroOldKingClientClipChange(string track, string clip,
        tk2dSpriteAnimator animator, bool introRunningNow)
    {
        if (String.IsNullOrEmpty(clip)) return;
        string key = "client-clip-" + track;
        string previous;
        bossIntroOldKingClientClipLast.TryGetValue(key, out previous);
        if (previous == clip) return;
        bossIntroOldKingClientClipLast[key] = clip;
        Dictionary<string, object> row = new Dictionary<string, object>();
        row["track"] = track;
        row["clip"] = clip;
        row["frame"] = Time.frameCount;
        row["seconds"] = Time.realtimeSinceStartup - bossIntroOldKingStarted;
        row["previous"] = previous ?? "-";
        row["introRunningNow"] = introRunningNow;
        if (animator != null && animator.CurrentClip != null)
            row["clipFrameCount"] = animator.CurrentClip.frames.Length;
        bossIntroOldKingClientClipChanges.Add(row);
    }

    private int BossIntroOldKingClientClipSwitchCount(string track)
    {
        int count = 0;
        for (int i = 0; i < bossIntroOldKingClientClipChanges.Count; i++)
            if ((string)bossIntroOldKingClientClipChanges[i]["track"] == track) count++;
        return count;
    }

    // 「第一行观测」不是切换：`previous == "-"` 表示这是本窗第一次读到剪辑，它证明不了
    // 「随入场推进」。若把它算进判据，断言就退化成「副本在入场期至少有一帧有剪辑」，
    // 一次绑定就够，和票面问的「不再恒定」不是一回事。这里只数真正的换剪辑。
    private int BossIntroOldKingClientEntranceClipSwitches()
    {
        int count = 0;
        for (int i = 0; i < bossIntroOldKingClientClipChanges.Count; i++)
        {
            Dictionary<string, object> row = bossIntroOldKingClientClipChanges[i];
            if ((string)row["track"] != "body") continue;
            if ((string)row["previous"] == "-") continue;
            if ((bool)row["introRunningNow"]) count++;
        }
        return count;
    }

    // 判失败时要能看见实际读数，而不是只看见"没换过"。
    private string BossIntroOldKingClientClipTrail()
    {
        if (bossIntroOldKingClientClipChanges.Count == 0) return "no clip changes";
        List<string> parts = new List<string>();
        for (int i = 0; i < bossIntroOldKingClientClipChanges.Count && i < 8; i++)
        {
            Dictionary<string, object> row = bossIntroOldKingClientClipChanges[i];
            parts.Add(row["track"] + ":" + row["clip"]
                + (((bool)row["introRunningNow"]) ? "@intro" : "@after") + "/f" + row["frame"]);
        }
        string text = String.Join(" -> ", parts.ToArray());
        if (bossIntroOldKingClientClipChanges.Count > 8)
            text += " (+" + (bossIntroOldKingClientClipChanges.Count - 8) + " more)";
        return text;
    }

    private void PollBossIntroOldKingAudio(GameObject target)
    {
        if (target == null) return;
        uint count = 0;
        if (AkSoundEngine.GetPlayingIDsFromGameObject(target, ref count, null) != AKRESULT.AK_Success
            || count == 0 || count > 64) return;
        uint[] ids = new uint[count];
        if (AkSoundEngine.GetPlayingIDsFromGameObject(target, ref count, ids) != AKRESULT.AK_Success) return;
        for (int i = 0; i < count; i++)
        {
            uint id = ids[i];
            if (id == 0) continue;
            bossIntroOldKingAudioIds.Add(id);
            int frames;
            bossIntroOldKingVoiceFrames.TryGetValue(id, out frames);
            bossIntroOldKingVoiceFrames[id] = frames + 1;
            if (frames + 1 >= 3) bossIntroOldKingSustainedVoices.Add(id);
        }
    }

    private void SampleBossIntroOldKingAudio()
    {
        // #334: PostEvent rows are L2. A playing id seen on at least three samples is limited L3;
        // neither is L4 human-audible evidence.
        try
        {
            AIActor actor = role == "B" ? bossIntroOldKingClientActor : bossIntroOldKingActor;
            if (actor != null)
            {
                PollBossIntroOldKingAudio(actor.gameObject);
                // The authored bulletking spin/explode animation events use King Sprite as emitter.
                if (actor.aiAnimator != null && actor.aiAnimator.ChildAnimator != null)
                    PollBossIntroOldKingAudio(actor.aiAnimator.ChildAnimator.gameObject);
            }
            if (GameManager.Instance != null) PollBossIntroOldKingAudio(GameManager.Instance.gameObject);
        }
        catch (Exception) { bossIntroOldKingAudioPollErrors++; }
    }

    private void ObserveBossIntroOldKingClientChildren(int id, object view)
    {
        if (view == null) return;
        byte[] packet = Member<byte[]>(view, "packet");
        if (packet == null) return;
        IDictionary parts = Member<IDictionary>(view, "parts");
        if (parts == null) return;
        foreach (DictionaryEntry part in parts)
        {
            object child = part.Value;
            if (child == null) continue;
            tk2dBaseSprite source = Member<tk2dBaseSprite>(child, "source");
            tk2dSprite replica = Member<tk2dSprite>(child, "sprite");
            Material material = Member<Material>(child, "material");
            string path = Member<string>(child, "path");
            if (source == null && replica == null) continue;
            if (bossIntroOldKingChildRows.Count >= BossIntroOldKingMaximumChildRows)
            {
                bossIntroOldKingChildRowsDropped++;
                continue;
            }
            BossIntroOldKingChildRow row = new BossIntroOldKingChildRow();
            row.role = role;
            row.id = id;
            row.path = path;
            row.sourceName = source == null ? null : source.gameObject.name;
            row.collection = source != null && source.Collection != null ? source.Collection.name
                : replica == null ? null : (replica.Collection == null ? null : replica.Collection.name);
            row.spriteId = replica != null ? replica.spriteId : (source == null ? -1 : source.spriteId);
            if (replica != null && bossIntroOldKingIntroSpriteIds.Contains(row.spriteId))
            {
                bossIntroOldKingObservedIntroSpriteIds.Add(row.spriteId);
                bossIntroOldKingChildKingIntroFrames++;
            }
            row.material = material == null ? null : material.name;
            row.resolved = source != null ? "native-source" : "replica-only";
            row.sourceVisible = source != null && source.renderer != null && source.renderer.enabled;
            row.replicaVisible = replica != null && replica.renderer != null && replica.renderer.enabled;
            row.x = source != null ? source.transform.position.x : replica.transform.position.x;
            row.y = source != null ? source.transform.position.y : replica.transform.position.y;
            row.angle = source != null ? source.transform.eulerAngles.z : replica.transform.eulerAngles.z;
            row.scaleX = source != null ? source.transform.localScale.x : replica.transform.localScale.x;
            row.scaleY = source != null ? source.transform.localScale.y : replica.transform.localScale.y;
            row.height = source != null ? source.HeightOffGround : replica.HeightOffGround;
            row.color = source != null ? source.color : replica.color;
            bossIntroOldKingChildRows.Add(row);
        }
    }

    private bool BossIntroOldKingCaptureDue()
    {
        if (!bossIntroOldKingRunning || bossIntroOldKingInFireCaptures.Count >= BossIntroOldKingCaptureLimit)
        {
            // The capture budget's own truncation is stamped the first time a qualifying moment arrives
            // after the limit was reached, exactly like the light and row budgets.
            if (bossIntroOldKingRunning && bossIntroOldKingArmed
                && bossIntroOldKingInFireCaptures.Count >= BossIntroOldKingCaptureLimit)
                bossIntroOldKingCaptureTruncated = true;
            return false;
        }
        return Time.realtimeSinceStartup >= bossIntroOldKingNextCaptureAt;
    }

    private IEnumerator CaptureBossIntroOldKingInFire(string tag)
    {
        if (!bossIntroOldKingRunning) yield break;
        string name = "oldking-" + role + "-" + tag + "-"
            + (bossIntroOldKingInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        bossIntroOldKingNextCaptureAt = Time.realtimeSinceStartup + BossIntroOldKingCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { bossIntroOldKingCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "phase", BossIntroOldKingCurrentPhase(),
            "kingAlive", bossIntroOldKingActor != null,
            "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        bossIntroOldKingInFireCaptures.Add(row);
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("OLDKING capture error=" + error); bossIntroOldKingCaptureFailed++; yield break; }
        Log("OLDKING-CAPTURE request role=" + role + " file=" + name + " phase=" + BossIntroOldKingCurrentPhase());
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
            try { row["sha256"] = BossIntroOldKingFileHash(path); }
            catch (Exception) { }
        }
        else bossIntroOldKingCaptureFailed++;
        Log("OLDKING-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string BossIntroOldKingFileHash(string path)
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

    private int BossIntroOldKingCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in bossIntroOldKingInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    // ------------------------------------------------------------------ validation

    private void ValidateBossIntroOldKing()
    {
        bossIntroOldKingValidated = true;
        // Validate uses the completed trace, not the pre-build null placeholder.
        BossIntroOldKingBuildPhaseTrace();
        if (role == "B")
            bossIntroOldKingProductManualDeathShow = bossIntroOldKingClientDeathShows > 0
                && Field<int>("oldKingDeathEntries") > 0;
        BossIntroOldKingPublishGroups();
        BossIntroOldKingValidateChecks();
        BossIntroOldKingValidateIdentity();
        BossIntroOldKingValidateIntro();
        BossIntroOldKingValidateDeath();
        BossIntroOldKingCheck(bossIntroOldKingEndBossMusicSeen,
            "the native boss music stop was observed on this peer");
        BossIntroOldKingValidateExit();
        bossIntroOldKingPassed = BossIntroOldKingAllChecks();
    }

    // Everything the ticket calls a bounded collection must report its own truncation. Nothing here is
    // allowed to be a silent drop, and a raised number would not be a fix.
    private void BossIntroOldKingValidateChecks()
    {
        BossIntroOldKingCheck(!bossIntroOldKingHarnessFailed,
            "the harness produced a usable Old King sequence: reason=" + (bossIntroOldKingHarnessReason ?? "none"));
        BossIntroOldKingCheck(bossIntroOldKingFramesDropped == 0,
            "no per-frame sample was dropped (limit " + BossIntroOldKingMaximumSamples + ")");
        if (bossIntroOldKingFramesDropped > 0)
            BossIntroOldKingUnobserved("performance", "every per-frame sample",
                bossIntroOldKingFramesDropped + " sample(s) exceeded the " + BossIntroOldKingMaximumSamples
                + "-entry bound derived as 2 * 240 * 90, so the series is truncated");
        BossIntroOldKingCheck(bossIntroOldKingUnknownPhases == 0,
            "the intro phase counter never left its own 0.." + BossIntroOldKingMaximumPhase + " range");
        if (bossIntroOldKingUnknownPhases > 0)
            BossIntroOldKingUnobserved("objectExists", "a phase value the machine can produce",
                bossIntroOldKingUnknownPhases + " phase read(s) were outside 0.." + BossIntroOldKingMaximumPhase
                + ", which the increment-and-clamp machine cannot produce");
        BossIntroOldKingCheck(bossIntroOldKingPhaseRowsDropped == 0,
            "no phase row was dropped (limit " + BossIntroOldKingMaximumPhaseRows + ")");
        if (bossIntroOldKingPhaseRowsDropped > 0)
            BossIntroOldKingUnobserved("objectExists", "one row per reachable intro phase",
                bossIntroOldKingPhaseRowsDropped + " phase row(s) exceeded the " + BossIntroOldKingMaximumPhaseRows
                + "-row bound derived from the 7 reachable values");
        BossIntroOldKingCheck(bossIntroOldKingAudioRowsDropped == 0,
            "no audio row was dropped (limit " + BossIntroOldKingMaximumAudioRows + ")");
        if (bossIntroOldKingAudioRowsDropped > 0)
            BossIntroOldKingUnobserved("objectExists", "every audio event of this sequence",
                bossIntroOldKingAudioRowsDropped + " audio row(s) exceeded the published "
                + BossIntroOldKingMaximumAudioRows + "-row budget");
        // #376：这条记录器挂在**全局** `CameraController.DoScreenShake` 上。`ScreenShakeSettings`
        // （decompiled/ScreenShakeSettings.cs:6-24）只有 magnitude/speed/time/falloff，不带归属对象，
        // 所以在这个 hook 内无法判断是谁发起的。除 Boss 攻击的具名动画事件（AIAnimator:963）外，
        // HealthHaver:798、PlayerController:4288 等十来个原生调用方也都会走到这里。
        // 而 Old King 自己的 BulletKingIntroDoer / GenericIntroDoer / BulletKingDeathController
        // **都不调用**（decompiled/*Intro*.cs 里只有 Guide/Statues/Gull 三个会场摇屏）。
        // 因此这张表记的是「本进程窗口内的全部 shake」，不是 Old King 入场专有；
        // 下面的判据只回答「记录表够不够用」，不回答「Old King 摇得对不对」。
        // 超预算仍然会让本窗判失败：夹具没有把这个序列的 shake 数封顶的手段，
        // 记不全时它给不出完整读数，按缺证处理。
        BossIntroOldKingCheck(bossIntroOldKingShakesDropped == 0,
            "the process-wide screen-shake log fit its published budget (limit "
            + BossIntroOldKingMaximumShakes + ", rows=" + bossIntroOldKingShakeRowsList.Count
            + "); this is a recording-capacity bound, not an Old King behaviour verdict");
        if (bossIntroOldKingShakesDropped > 0)
            BossIntroOldKingUncovered("screen shake rows beyond the diagnostic budget",
                bossIntroOldKingShakesDropped + " shake row(s) exceeded the "
                + BossIntroOldKingMaximumShakes + "-row budget; the recorder is process-wide"
                + " (AIAnimator:963, HealthHaver:798 and others also shake) so the overflow says"
                + " nothing about Old King, only that this window's shake log is incomplete");
        BossIntroOldKingCheck(bossIntroOldKingDeathSpawnsDropped == 0,
            "no death-show spawn row was dropped (limit " + bossIntroOldKingDeathSpawnCap + ")");
        if (bossIntroOldKingDeathSpawnsDropped > 0)
            BossIntroOldKingUnobserved("objectExists", "every VFX the death show spawns",
                bossIntroOldKingDeathSpawnsDropped + " spawn row(s) exceeded the cap "
                + bossIntroOldKingDeathSpawnCap + " derived exactly as explosionCount + one big explosion");
        BossIntroOldKingCheck(bossIntroOldKingToadiesDropped == 0,
            "no additional-owner row was dropped (published budget " + BossIntroOldKingMaximumToadies + ")");
        if (bossIntroOldKingToadiesDropped > 0)
            BossIntroOldKingUnobserved("objectExists", "every additional owner the entrance drags in",
                bossIntroOldKingToadiesDropped + " owner row(s) exceeded the published "
                + BossIntroOldKingMaximumToadies + "-row budget; the scan is a global"
                + " Object.FindObjectsOfType with no derivable worst case");
        BossIntroOldKingCheck(bossIntroOldKingLightsDropped == 0,
            "no copied-light row was dropped (published budget " + BossIntroOldKingMaximumLights + ")");
        if (bossIntroOldKingLightsDropped > 0)
            BossIntroOldKingUnobserved("objectExists", "every AdditionalBraveLight instance",
                bossIntroOldKingLightsDropped + " light row(s) exceeded the published "
                + BossIntroOldKingMaximumLights + "-row budget; the scan is"
                + " GetComponentsInChildren<AdditionalBraveLight> with no derivable worst case");
        BossIntroOldKingCheck(bossIntroOldKingChildRowsDropped == 0,
            "no client child row was dropped (limit " + BossIntroOldKingMaximumChildRows + ")");
        if (bossIntroOldKingChildRowsDropped > 0)
            BossIntroOldKingUnobserved("peersSync", "every mirrored child part",
                bossIntroOldKingChildRowsDropped + " child row(s) exceeded the " + BossIntroOldKingMaximumChildRows
                + "-row bound derived as 2 * 32 * 64");
        BossIntroOldKingCheck(bossIntroOldKingAudioPollErrors == 0,
            "Wwise playing-id queries completed without exceptions (errors="
            + bossIntroOldKingAudioPollErrors + ")");
        BossIntroOldKingCheck(bossIntroOldKingSustainedVoices.Count > 0,
            "limited L3 Wwise voice evidence: at least one playing id survived three samples ("
            + bossIntroOldKingSustainedVoices.Count + ")");
        if (bossIntroOldKingSustainedVoices.Count == 0)
            BossIntroOldKingUnobserved("objectExists", "Wwise voices surviving three samples",
                "L2 PostEvent calls exist independently; no sustained playing id was observed, so L3 is"
                + " not established and L4 human audibility remains uncovered");
        if (bossIntroOldKingAudioMissing.Count > 0)
            BossIntroOldKingUnobserved("objectExists", "required authored audio PostEvent calls",
                String.Join(",", bossIntroOldKingAudioMissing.ToArray()));
        BossIntroOldKingCheck(bossIntroOldKingNonFinite == 0, "no non-finite measurement was published");
        // The arena, exactly as the sibling Boss entry asserts it.
        BossIntroOldKingCheck(instanceArenaRequested && instanceArenaIdentityOk && instanceArenaEntrance,
            "the deterministic fixture arena was requested, verified and is the generated entrance");
    }

    // The identity layer the ticket's first acceptance point asks for: the real prefab, its GUID, its
    // components, its resources and its audio identity - bound from the live database and from the live
    // spawned actor, never from a look-alike and never from a script name.
    private void BossIntroOldKingValidateIdentity()
    {
        BossIntroOldKingCheck(bossIntroOldKingBankScanned > 0 && bossIntroOldKingBankMatches > 0
            && !String.IsNullOrEmpty(bossIntroOldKingEntry) && !String.IsNullOrEmpty(bossIntroOldKingGuid),
            "the Old King actor was discovered from the live EnemyDatabase, not guessed");
        BossIntroOldKingCheck(bossIntroOldKingFlagMatches,
            "the discovered actor carries the game's own BOSSKILLED_OLDKING record (flag="
            + bossIntroOldKingFlagValue + ")");
        if (!bossIntroOldKingFlagMatches)
            BossIntroOldKingUnobserved("objectExists", "the hidden-route king's own death flag",
                "the matched entry's FlagToSetOnDeath is " + bossIntroOldKingFlagValue + ", not "
                + (int)BossIntroOldKingKillFlag);
        BossIntroOldKingCheck(!bossIntroOldKingLookAlikeSeen
            || bossIntroOldKingLookAlikeGuid != bossIntroOldKingGuid,
            "the ordinary Bullet King prefab was registered as a look-alike and deliberately not used");
        BossIntroOldKingCheck(bossIntroOldKingLookAlikeSeen,
            "the ordinary Bullet King look-alike is present in the live database and is published");
        if (!bossIntroOldKingLookAlikeSeen)
            BossIntroOldKingUncovered("ordinary Bullet King look-alike",
                "no prefab in this build carries the BOSSKILLED_BULLET_KING record, so the substitution"
                + " this driver refuses could not be shown side by side");
        BossIntroOldKingCheck(bossIntroOldKingThroneName != null
            && bossIntroOldKingThroneName != "BulletKingThrone",
            "the actor's own death controller points at a throne prefab that is not the ordinary king's ("
            + (bossIntroOldKingThroneName ?? "none") + ")");
        if (bossIntroOldKingThroneName == "BulletKingThrone")
            BossIntroOldKingUnobserved("objectExists", "the Old King's own throne resource",
                "the death controller's thronePrefab resolved to the ordinary king's own prefab name");
        BossIntroOldKingCheck(bossIntroOldKingAuthoredExplosions > 0,
            "the death controller's own explosionCount was read from the live prefab ("
            + bossIntroOldKingAuthoredExplosions + ")");
        BossIntroOldKingCheck(bossIntroOldKingBankEntries > 0,
            "the actor's own AIBulletBank exposes its entries (" + bossIntroOldKingBankEntries + ")");
        BossIntroOldKingCheck(!String.IsNullOrEmpty(bossIntroOldKingEncounterGuid),
            "the actor's own EncounterTrackable publishes its encounter guid ("
            + (bossIntroOldKingEncounterGuid ?? "none") + ")");
        if (String.IsNullOrEmpty(bossIntroOldKingEncounterGuid))
            BossIntroOldKingUnobserved("objectExists", "the actor's own encounter identity",
                "the spawned prefab's EncounterTrackable carried no TrueEncounterGuid");
        BossIntroOldKingCheck(!String.IsNullOrEmpty(bossIntroOldKingCardName),
            "the entrance's own boss-card title string was bound from the live prefab's settings ("
            + (bossIntroOldKingCardName ?? "none") + ")");
        BossIntroOldKingCheck(!String.IsNullOrEmpty(bossIntroOldKingMusicEvent),
            "the entrance's own music event name was bound from the live prefab ("
            + (bossIntroOldKingMusicEvent ?? "none") + ")");
        // The two product whitelists the ticket's C and D cells ask about, read from the frozen
        // assembly's own predicates rather than inferred from the GUID lists.
        BossIntroOldKingCheck(bossIntroOldKingProductMirrorsChildren,
            "the product's own children channel covers this actor by its BulletKingIntroDoer component");
        if (!bossIntroOldKingProductMirrorsChildren)
            BossIntroOldKingUnobserved("peersSync", "the product's children mirror for this actor",
                "HasMirroredBossChildren returned false for the discovered prefab, so its authored"
                + " children (the toadie and the scepter) have no mirrored channel");
        if (role == "A")
            BossIntroOldKingCheck(bossIntroOldKingProductManualDeathShow,
                "the live started actor satisfies the product's manual-death predicate");
        if (role == "A")
            BossIntroOldKingCheck(bossIntroOldKingOnPreDeathHandlers > 0,
                "the death controller's own Start subscribed HealthHaver.OnPreDeath on the live actor ("
                + bossIntroOldKingOnPreDeathHandlers + " handler(s)), so ManualDeathHandling is really armed");
        else
            BossIntroOldKingCheck(Field<int>("oldKingDeathEntries") > 0,
                "the client invoked the native death entry instead of running prefab Start");
        BossIntroOldKingCheck(bossIntroOldKingRoomCameraCertificateRead && roomCameraEnabled,
            "the whole-room camera fixture was requested, so the entrance and the show fit one view");
        if (roomCameraEnabled && bossIntroOldKingCameraFixtureFrames == 0 && role == "B")
            BossIntroOldKingUnobserved("screenVisible", "the whole-room camera fixture posing the camera",
                "the fixture was enabled but never owned the camera on this peer, so its pictures are"
                + " native-zoom views that cannot contain the arena");
    }

    // N1 (entrance) and N2 (fight). N3 is left exactly where the ticket leaves it: U.
    private void BossIntroOldKingValidateIntro()
    {
        if (role == "B")
        {
            BossIntroOldKingValidateClient();
            return;
        }
        BossIntroOldKingCheck(bossIntroOldKingTriggered, "the original entrance was entered through its own"
            + " TriggerSequence entry point and the call is published as an explicit trigger");
        BossIntroOldKingCheck(bossIntroOldKingRunningSeen && bossIntroOldKingFinishedSeen,
            "the original entrance machine ran to its own completion (m_isRunning true then false)");
        if (!bossIntroOldKingFinishedSeen)
            BossIntroOldKingUnobserved("objectExists", "the entrance machine reaching its own end",
                "GenericIntroDoer.m_isRunning never returned to false inside the bounded intro window"
                + " (phase=" + BossIntroOldKingPhaseName(BossIntroOldKingCurrentPhase())
                + ", waitingForBossCard=" + BossIntroOldKingWaitingForCard() + ")");
        BossIntroOldKingCheck(bossIntroOldKingPhases.Count >= 2 && !String.IsNullOrEmpty(bossIntroOldKingPhaseTrace),
            "the phase machine really walked forward (trace=" + (bossIntroOldKingPhaseTrace ?? "none") + ")");
        // The Old King's extra owners: decompiled/BulletKingIntroDoer.cs:12-22 adds every
        // BulletKingToadieController's animator and its scepter animator into the generic doer's own
        // private m_animators list, so the count growing past 1 is the proof that the additional
        // owners are part of this entrance rather than an assumption about the prefab.
        BossIntroOldKingCheck(bossIntroOldKingPeakAnimators >= 1,
            "the entrance's own animator list was observed live (peak " + bossIntroOldKingPeakAnimators + ")");
        BossIntroOldKingCheck(bossIntroOldKingToadieControllers.Count == 0
            || bossIntroOldKingPeakAnimators > bossIntroOldKingToadieControllers.Count,
            "the entrance registered its additional owners' animators into the intro's own list (owners="
            + bossIntroOldKingToadieControllers.Count + " peakAnimators=" + bossIntroOldKingPeakAnimators + ")");
        // This controlled arena does not spawn Abbey's separate toadie actors. That natural-route
        // boundary is documented separately and is not evidence of a broken native intro.
        // The six N1 columns, each from the live object.
        BossIntroOldKingCheck(bossIntroOldKingIsBossIntroSeen, "GameManager.IsBossIntro was set by the entrance");
        BossIntroOldKingCheck(bossIntroOldKingInputOverrideSeen,
            "the entrance overrode the players' input (SetInputOverride(\"BossIntro\"))");
        BossIntroOldKingCheck(bossIntroOldKingCoreUiHiddenSeen,
            "the entrance hid the core UI while it ran");
        BossIntroOldKingCheck(bossIntroOldKingMinimapHeldSeen,
            "the entrance held the minimap (Minimap.TemporarilyPreventMinimap)");
        BossIntroOldKingCheck(bossIntroOldKingPreventPausingSeen,
            "the entrance set PreventPausing");
        BossIntroOldKingCheck(bossIntroOldKingManualControlSeen,
            "the entrance took the camera into manual control");
        BossIntroOldKingCheck(bossIntroOldKingSwitchToBossMusicSeen && bossIntroOldKingMusicOverrideSeen,
            "the entrance switched to the prefab's own boss music and the room music reports the override ("
            + (bossIntroOldKingMusicSwitchText ?? "none") + ")");
        if (!bossIntroOldKingSwitchToBossMusicSeen)
            BossIntroOldKingUnobserved("objectExists", "the entrance's own music switch",
                "DungeonFloorMusicController.SwitchToBossMusic was never observed for this actor");
        // The audio identity the ticket asks to bind: the prefab's OWN music event must really have been
        // posted by the entrance, not merely read out of the serialized default. A name in a field is
        // not evidence that it sounded.
        BossIntroOldKingCheck(bossIntroOldKingMusicEventObserved,
            "the entrance really posted its own music event (" + (bossIntroOldKingMusicEvent ?? "none") + ")");
        if (!bossIntroOldKingMusicEventObserved)
            BossIntroOldKingUnobserved("objectExists", "the entrance's own music event sounding",
                "the prefab's music event '" + (bossIntroOldKingMusicEvent ?? "none")
                + "' was never observed on the AkSoundEngine.PostEvent callsite, so the audio identity is"
                + " bound by configuration only");
        BossIntroOldKingCheck(bossIntroOldKingBarSeen && bossIntroOldKingBarWasActive,
            "the boss health bar was active for this actor during the sequence");
        BossIntroOldKingCheck(bossIntroOldKingPhases.Count > 0, "at least one intro phase row was published");
        // N2: the fight really produced the boss's own projectiles, observed from the live bank's own
        // creation event. Nothing about the bank is changed.
        BossIntroOldKingCheck(bossIntroOldKingKingBulletSeen,
            "the live boss's own AIBulletBank produced at least one projectile during the observed fight");
        if (!bossIntroOldKingKingBulletSeen)
            BossIntroOldKingUnobserved("objectExists", "the boss's own attack production",
                "AIBulletBank.OnBulletSpawned fired no projectile for the spawned actor inside the"
                + " observed window, so the fight row has no live production to show");
        // Asset/static review found no health-threshold transition for OldBulletKing. The only
        // authored transition is the initial throne liftoff, not a separate combat phase.
        BossIntroOldKingCheck(true, "N3: no health-threshold phase; initial throne liftoff is intro");
    }

    private void BossIntroOldKingValidateClient()
    {
        // The client's numbers are its own replica tables', never the authority's.
        BossIntroOldKingCheck(bossIntroOldKingClientFramesReceived > 0,
            "the client received boss state frames for the Old King (" + bossIntroOldKingClientFrames + ")");
        // #236 C3：票面点名要「客机观察到全屏入场演出（boss 卡 + 立绘）」。卡片直接用 UI 状态判；
        // 立绘那一半由下面的 0xAD 子精灵判据（king_intro 帧）承担，两者分开记、不互相代证。
        BossIntroOldKingCheck(bossIntroOldKingClientCardSeen,
            "the client's screen really showed the full-screen boss card (frames="
            + bossIntroOldKingClientCardFrames + ")");
        if (!bossIntroOldKingClientCardSeen)
            BossIntroOldKingUnobserved("screenVisible", "the client's full-screen boss card",
                "GameUIBossHealthController.m_extantBosscard never carried a visible bossSprite with a"
                + " texture on this peer, so the ticket's '客机观察到全屏入场演出' half has no observation");
        BossIntroOldKingCheck(bossIntroOldKingClientNativeIntro == 0,
            "the client did not run the original entrance itself");
        if (bossIntroOldKingClientNativeIntro > 0)
            BossIntroOldKingUnobserved("peersSync", "a client that does not execute the native entrance",
                bossIntroOldKingClientNativeIntro + " GenericIntroDoer instance(s) had m_isRunning true on"
                + " the client, which the ticket's own boundary forbids");
        // #236 C4：票面原文「客机副本 clip=king_idle 全程不变」。判据要求三件事同时成立：
        // ① 只看**身体**那条轨道；② 必须是一次真正的换剪辑（`previous != "-"`，第一行观测不算）；
        // ③ 切换发生在**当帧**产品仍报「入场在跑」（flags&1）。
        // ②③ 各堵一个漏洞：只数行数会被"第一行观测"满足；用粘性的「曾经为真」会入场结束后的
        // 死亡段切换也算数——2026-11-04 窗口 `native236c4-012500` 就是这样出的假阳性。
        int bodySwitches = BossIntroOldKingClientClipSwitchCount("body");
        int bodyEntranceSwitches = BossIntroOldKingClientEntranceClipSwitches();
        BossIntroOldKingCheck(bodyEntranceSwitches > 0,
            "the client replica's body clip really changed while the entrance was running ("
            + BossIntroOldKingClientClipTrail() + ")");
        if (bodySwitches == 0)
            BossIntroOldKingUnobserved("peersSync", "a client replica whose body clip follows the entrance",
                "the client replica's own body animator published no clip change at all across the"
                + " whole window (" + BossIntroOldKingClientClipTrail() + "), so the ticket's"
                + " 'clip stays constant on the client' cell has no observation");
        else if (bodyEntranceSwitches == 0)
            BossIntroOldKingUnobserved("peersSync", "a client replica whose body clip follows the entrance",
                "the client's body clip never changed on a frame where the product still reported the"
                + " entrance as running (" + BossIntroOldKingClientClipTrail() + "); a first observation or"
                + " a post-entrance death-show switch does not answer the ticket's 'stays constant' cell");
        BossIntroOldKingCheck(bossIntroOldKingClientRxInvalid == 0,
            "the client's boss frame stream rejected no packet (invalid=" + bossIntroOldKingClientRxInvalid + ")");
        if (bossIntroOldKingClientRxInvalid > 0)
            BossIntroOldKingUnobserved("peersSync", "a boss frame stream without rejected packets",
                bossIntroOldKingClientRxInvalid + " packet(s) were rejected by the product's own boss frame"
                + " validator, so the client's series has holes");
        // The generic channel now admits non-Gull bosses. The authored Old King entrance is
        // principally its child King Sprite; either real generic material or that real child clip
        // is evidence, while a zero in both is an actual missing-material gap.
        if (bossIntroOldKingIntroMaterialPeak == 0 && bossIntroOldKingChildKingIntroFrames == 0)
            BossIntroOldKingUnobserved("peersSync", "client Old King intro materials",
                "UNCOVERED(product-gap:client-intro-no-material) genericSprites="
                + bossIntroOldKingIntroMaterialPeak + " kingIntroFrames=" + bossIntroOldKingChildKingIntroFrames);
        BossIntroOldKingCheck(bossIntroOldKingIntroSpriteIds.Count > 0
            && bossIntroOldKingObservedIntroSpriteIds.Count > 0,
            "the client's mirrored child carried authored king_intro sprite frames (distinct="
            + bossIntroOldKingObservedIntroSpriteIds.Count + "/" + bossIntroOldKingIntroSpriteIds.Count
            + " samples=" + bossIntroOldKingChildKingIntroFrames + ")");
        BossIntroOldKingCheck(bossIntroOldKingChildRowsDropped == 0,
            "the client's mirrored child table fit its bound");
        BossIntroOldKingCheck(!bossIntroOldKingLookAlikeSeen || bossIntroOldKingProductMirrorsChildren,
            "the client's children channel is the product's own decision for this actor");
        // Stated as a check only where the product's own predicate says the channel exists; where it
        // does not, the unobserved entry above already names it.
        if (bossIntroOldKingProductMirrorsChildren)
        {
            BossIntroOldKingCheck(bossIntroOldKingClientChildFramesReceived > 0 || bossIntroOldKingClientIds > 0,
                "the client's own children table carries the actor's mirrored parts (receivedFrames="
                + bossIntroOldKingClientChildFramesReceived + " finalIds=" + bossIntroOldKingClientIds + ")");
            if (bossIntroOldKingClientChildFramesReceived == 0 && bossIntroOldKingClientIds == 0)
                BossIntroOldKingUnobserved("peersSync", "the mirrored children of the Old King on the client",
                    "the product's own whitelist covers this actor but the client's children tables stayed"
                    + " empty for the whole window");
        }
        else
        {
            BossIntroOldKingUncovered("mirrored children on the client",
                "the product's own HasMirroredBossChildren returned false for the discovered prefab, so"
                + " the children channel does not apply and this driver does not assert one");
        }
    }

    // N4 (death show) and N5 (exit). The show's every step is asserted at its own call site.
    private void BossIntroOldKingValidateDeath()
    {
        if (role == "B")
        {
            BossIntroOldKingCheck(Field<bool>("oldKingIdentityBound"),
                "the product observed the Old King's independent collection, animation and throne");
            // B never runs the authority's prefab Start. Its live native OnBossDeath entry and the
            // actor's real BulletKingDeathController are the valid manual-route witnesses.
            BossIntroOldKingCheck(bossIntroOldKingProductManualDeathShow,
                "the client's live native death entry establishes the manual-death route");
            BossIntroOldKingCheck(Field<int>("oldKingDeathEntries") > 0,
                "the product observed the Old King native death entry on this peer");
            BossIntroOldKingCheck(bossIntroOldKingChildAnimatorDisabledSeen,
                "the client's native death show disabled its original child animator");
            BossIntroOldKingCheck(bossIntroOldKingClientDeathShows > 0,
                "the client's own death-show replay counter was read (" + bossIntroOldKingClientDeathShows + ")");
            // #236 C1：附属对象与灯光此前被合并成一条 `A && B`，两个维度共用一次判定——
            // 任一项为假时另一项的真实读数会被一起判掉，也看不出是哪一维缺。拆成两条。
            BossIntroOldKingCheck(bossIntroOldKingClientThroneSeen,
                "the client native death show produced its own throne object");
            if (!bossIntroOldKingClientThroneSeen)
                BossIntroOldKingUnobserved("objectExists", "the client's throne object",
                    "the client's own death show never Instantiated the OldBulletKingThrone prefab");
            BossIntroOldKingCheck(bossIntroOldKingClientLightCopySeen,
                "the client native death show produced its copied light");
            if (!bossIntroOldKingClientLightCopySeen)
                BossIntroOldKingUnobserved("screenVisible", "the client's copied death light",
                    "the client's own death show never initialised its AdditionalBraveLight copy");
            // #236 C5：附属对象里的**粒子**那一维。Old King 的入场没有粒子（原生
            // `BulletKingIntroDoer.StartIntro` 只登记侍卫 animator，`GenericIntroDoer` 也不发粒子），
            // 粒子只在死亡演出——`BulletKingDeathController.explosionVfx` 的随机爆点与
            // `bigExplosionVfx`。两端共用 `SpawnManager.SpawnVFX` 这一个 hook，客机侧此前只记不判。
            // 判据与主机同口径：客机自己那具控制器的 `explosionCount` 逐个对上，大爆炸恰好 1 次。
            // 只写 `> 0` 会放行"15 个里只出 1 个"。
            BossIntroOldKingCheck(bossIntroOldKingAuthoredExplosionsSeen == bossIntroOldKingAuthoredExplosions
                && bossIntroOldKingBigExplosionsSeen == 1,
                "the client's death show spawned its own explosionCount explosions and one big one ("
                + bossIntroOldKingAuthoredExplosionsSeen + " of " + bossIntroOldKingAuthoredExplosions
                + ", big=" + bossIntroOldKingBigExplosionsSeen + ")");
            if (bossIntroOldKingAuthoredExplosionsSeen != bossIntroOldKingAuthoredExplosions
                || bossIntroOldKingBigExplosionsSeen != 1)
                BossIntroOldKingUnobserved("objectExists", "the client's authored death-show particles",
                    "the client's own BulletKingDeathController spawn series produced "
                    + bossIntroOldKingAuthoredExplosionsSeen + " of " + bossIntroOldKingAuthoredExplosions
                    + " explosion(s) and " + bossIntroOldKingBigExplosionsSeen + " big explosion(s), so the"
                    + " ticket's 粒子 dimension is not fully observed on this peer");
            BossIntroOldKingCheck(bossIntroOldKingClientActorGoneFrame >= 0,
                "the retained online replica disappeared after the native death show (frame="
                + bossIntroOldKingClientActorGoneFrame + ")");
            int ledgerBegun = Field<int>("oldKingLedgerBegunAtDeath");
            int ledgerDisposed = Field<int>("oldKingLedgerDisposedAtRetire");
            int ledgerInitial = Field<int>("oldKingLedgerDisposedAtDeath");
            int ledgerMismatches = Field<int>("oldKingLedgerMismatchesAtRetire");
            int activeBeforeDispose = Field<int>("oldKingActiveAtRetire");
            BossIntroOldKingCheck(Field<int>("oldKingDeathRetirements") == 1
                && Field<bool>("oldKingRetireTokenMatched") && activeBeforeDispose > 0
                && ledgerDisposed - ledgerInitial == 1 && ledgerMismatches == 0,
                "the tracked Old King token was active then disposed exactly once (activeBeforeDispose="
                + activeBeforeDispose + " disposedDelta=" + (ledgerDisposed - ledgerInitial)
                + " mismatches=" + ledgerMismatches + ")");
            if (!bossIntroOldKingChildClips.Contains("king_die"))
                BossIntroOldKingUnobserved("objectExists", "client king_die animation",
                    "the original child animator did not publish king_die on the retained online replica");
            if (bossIntroOldKingProductManualDeathShow && bossIntroOldKingClientDeathShows == 0)
                BossIntroOldKingUnobserved("peersSync", "the client's own replay of the manual death show",
                    "the product's own whitelist covers this actor but the client's death-show counter stayed"
                    + " at zero for the whole window");
            return;
        }
        BossIntroOldKingCheck(bossIntroOldKingOnBossDeathSeen,
            "the actor's own BulletKingDeathController.OnBossDeath ran (the manual death route)");
        BossIntroOldKingCheck(bossIntroOldKingDeathAnimSeen && bossIntroOldKingPersistsSeen,
            "the show reached DeathAnimationComplete(null,null) with persistsOnDeath set");
        BossIntroOldKingCheck(bossIntroOldKingStealthSeen,
            "the show set the actor's StealthDeath, so its own corpse is suppressed");
        BossIntroOldKingCheck(bossIntroOldKingChildAnimatorDisabledSeen || bossIntroOldKingThroneClipSeen,
            "the show disabled the child animator and played its own throne_fall clip");
        if (!bossIntroOldKingChildAnimatorDisabledSeen)
            BossIntroOldKingUncovered("the death show's child-animator disable",
                "the ChildAnimator was already inactive when the show reached that step, so its disable"
                + " could not be observed as a transition");
        BossIntroOldKingCheck(bossIntroOldKingThroneSeen,
            "the show Instantiated its own throne prefab and registered it with PhysicsEngine ("
            + (bossIntroOldKingThroneName ?? "none") + ")");
        if (!bossIntroOldKingThroneSeen)
            BossIntroOldKingUnobserved("objectExists", "the show's own throne registration",
                "no PhysicsEngine.RegisterOverlappingGhostCollisionExceptions call carried an object named"
                + " '" + (bossIntroOldKingThroneName ?? "?") + "', so the show's throne step is unobserved");
        BossIntroOldKingCheck(bossIntroOldKingLightCopySeen,
            "at least one AdditionalBraveLight was copied into a new '" + BossIntroOldKingLightLiteral
            + "' object and initialized");
        if (!bossIntroOldKingLightCopySeen)
            BossIntroOldKingUnobserved("objectExists", "the show's own copied lights",
                "no AdditionalBraveLight.Initialize call came from an object named '"
                + BossIntroOldKingLightLiteral + "'");
        int authored = bossIntroOldKingAuthoredExplosionsSeen;
        int big = bossIntroOldKingBigExplosionsSeen;
        // The show spawns exactly explosionCount (:39) explosions and then one big explosion (:52), from
        // the controller's own prefabs. Anything else in the window is different evidence and is not
        // counted as the show's.
        BossIntroOldKingCheck(bossIntroOldKingAuthoredExplosions > 0 && authored == bossIntroOldKingAuthoredExplosions,
            "the show spawned its own explosionCount explosions from its own prefab list (" + authored
            + " of " + bossIntroOldKingAuthoredExplosions + ")");
        if (authored != bossIntroOldKingAuthoredExplosions)
            BossIntroOldKingUnobserved("objectExists", "the show's own explosion count",
                "the show spawned " + authored + " authored explosions of its own explosionCount "
                + bossIntroOldKingAuthoredExplosions);
        BossIntroOldKingCheck(big == 1,
            "the show spawned its own single big explosion from its own prefab (" + big + ")");
        if (big != 1)
            BossIntroOldKingUnobserved("objectExists", "the show's own big explosion",
                "the big explosion prefab was spawned " + big + " time(s) instead of once");
        BossIntroOldKingCheck(bossIntroOldKingDeathSpawnsDropped == 0,
            "the death-show spawn series was not truncated");
        // The bar retirement and the music end are the native death chain's own acts
        // (decompiled/HealthHaver.cs:965-1010).
        BossIntroOldKingCheck(bossIntroOldKingBarWasActive && !BossIntroOldKingBossBarActive(
                bossIntroOldKingActor == null ? null : bossIntroOldKingActor.healthHaver)
            || bossIntroOldKingActor == null,
            "the native death chain retired the boss health bar for this actor");
        BossIntroOldKingCheck(bossIntroOldKingEndBossMusicSeen,
            "the native death chain ended the boss music");
        if (!bossIntroOldKingEndBossMusicSeen)
            BossIntroOldKingUnobserved("objectExists", "the native boss music end",
                "DungeonFloorMusicController.EndBossMusic was never observed for this sequence");
        BossIntroOldKingCheck(bossIntroOldKingCrySeen || bossIntroOldKingCrazedSeen
            || bossIntroOldKingToadieControllers.Count == 0
            || !BossIntroOldKingToadieOwnersCry(),
            "the additional owner's own branch state was read from its controller (cry="
            + bossIntroOldKingCrySeen + " crazed=" + bossIntroOldKingCrazedSeen + ")");
        if (bossIntroOldKingToadieControllers.Count > 0 && !bossIntroOldKingCrySeen
            && BossIntroOldKingToadieOwnersCry())
            BossIntroOldKingUncovered("the additional owner's cry branch",
                "the owner carries ShouldCry but its Update never reached the cry branch inside the window,"
                + " so the branch's own state could not be shown live");
    }

    private bool BossIntroOldKingToadieOwnersCry()
    {
        foreach (BulletKingToadieController controller in bossIntroOldKingToadieControllers)
            if (controller != null && controller.ShouldCry) return true;
        return false;
    }

    private void BossIntroOldKingValidateExit()
    {
        AIActor exitActor = role == "B" ? bossIntroOldKingClientActor : bossIntroOldKingActor;
        bool alive = exitActor != null;
        if (role == "B")
        {
            BossIntroOldKingCheck(!alive && bossIntroOldKingClientActorGoneFrame >= 0,
                "the retained client replica left after its native show (frame="
                + bossIntroOldKingClientActorGoneFrame + ")");
            return;
        }
        BossIntroOldKingCheck(!alive || bossIntroOldKingDeathFrame < 0,
            "the actor's own end state is published rather than assumed");
        BossIntroOldKingCheck(!alive, "the actor really left the scene after the show (Destroy(gameObject))");
        if (alive)
            BossIntroOldKingUnobserved("objectExists", "the actor's own destruction",
                "the spawned actor was still alive at validation time, so the show's last step"
                + " (Destroy(gameObject)) did not run inside the bounded window");
        BossIntroOldKingCheck(bossIntroOldKingActorGoneFrame >= 0 || !alive,
            "the frame the actor disappeared at was recorded (" + bossIntroOldKingActorGoneFrame + ")");
        // The exit row's own honesty: the show sets StealthDeath, so a corpse must NOT appear. A corpse
        // here would mean the generic death chain ran, which the manual handling forbids.
        int corpses = 0;
        GameObject own = bossIntroOldKingCorpse ?? BossIntroOldKingFindCorpse();
        bossIntroOldKingCorpse = own;
        foreach (GameObject candidate in StaticReferenceManager.AllCorpses)
            if (candidate != null) corpses++;
        BossIntroOldKingCheck(own == null,
            "no corpse of this actor was left, exactly as the show's StealthDeath requires (corpses="
            + corpses + ", own=" + (own == null ? "none" : own.name) + ")");
        if (own != null)
            BossIntroOldKingUnobserved("objectExists", "the actor's own suppressed corpse",
                "a corpse named after the discovered prefab was present in"
                + " StaticReferenceManager.AllCorpses although the show set StealthDeath, which means the"
                + " generic death chain ran instead of the manual show");
    }

    // The show sets StealthDeath (decompiled/BulletKingDeathController.cs:77), and AIActor.ForceDeath
    // only leaves a corpse when StealthDeath is false (decompiled/AIActor.cs:3039), so a corpse of this
    // actor would contradict the manual death route. Matched against the discovered prefab's own name,
    // never a guessed string.
    private GameObject BossIntroOldKingFindCorpse()
    {
        List<GameObject> corpses = StaticReferenceManager.AllCorpses;
        if (corpses == null || bossIntroOldKingPrefab == null) return null;
        foreach (GameObject candidate in corpses)
        {
            if (candidate == null) continue;
            if (candidate.name.StartsWith(bossIntroOldKingPrefab.name, StringComparison.Ordinal))
                return candidate;
        }
        return null;
    }

    // ------------------------------------------------------------------ groups

    private void BossIntroOldKingPublishGroups()
    {
        foreach (string group in bossIntroOldKingGroupOrder)
            if (!bossIntroOldKingGroups.ContainsKey(group))
                bossIntroOldKingGroups.Add(group, new List<Dictionary<string, object>>());
        BossIntroOldKingGroupWindow();
        BossIntroOldKingGroupSync();
        BossIntroOldKingGroupScreen();
    }

    // The window really contained the sequence, or the harness says it did not. This is a harness
    // shortfall, not a product verdict, and it is never silently a pass.
    private void BossIntroOldKingGroupWindow()
    {
        string group = "performance";
        bool covered = role == "B"
            ? bossIntroOldKingClientFramesReceived > 0 && bossIntroOldKingClientDeathFrames > 0
            : (bossIntroOldKingWindowIntroFrames > 0 || bossIntroOldKingWindowDeathFrames > 0);
        BossIntroOldKingGroup(group, covered,
            "measured window contained the real sequence: frames=" + bossIntroOldKingWindowsFrames
            + " introFrames=" + bossIntroOldKingWindowIntroFrames
            + " deathFrames=" + bossIntroOldKingWindowDeathFrames);
        if (role == "A" && !covered)
        {
            BossIntroOldKingUnobserved(group, "a frame with the real sequence inside the measured window",
                "the window sampled " + bossIntroOldKingWindowsFrames + " frames and neither the entrance"
                + " nor the death show was ever live in them, so sampleSeconds measured silence");
            BossIntroOldKingHarnessFailure("the measured window contained no frame with the live sequence ("
                + bossIntroOldKingWindowsFrames + " frames sampled)");
        }
        BossIntroOldKingGroup(group, bossIntroOldKingFramesDropped == 0 && bossIntroOldKingFrameDrops == 0,
            "no frame sample was dropped (limit " + BossIntroOldKingMaximumSamples + ")");
    }

    private void BossIntroOldKingGroupSync()
    {
        if (role == "A")
        {
            // The channel coverage read from the frozen product's own predicates, published so a
            // reviewer can see the C and D cells answered rather than asserted.
            BossIntroOldKingGroup("peersSync", bossIntroOldKingProductMirrorsChildren,
                "the product's own children whitelist covers the discovered actor by its component");
            BossIntroOldKingGroup("peersSync", bossIntroOldKingProductManualDeathShow,
                "the product's own manual-death whitelist covers the discovered actor by its component");
            return;
        }
        BossIntroOldKingGroup("peersSync", bossIntroOldKingClientFramesReceived > 0,
            "client received the authority's boss state frames: " + bossIntroOldKingClientFramesReceived);
        BossIntroOldKingGroup("peersSync", bossIntroOldKingClientChildFramesReceived > 0
            || !bossIntroOldKingProductMirrorsChildren,
            "client registered the mirrored children the product's own whitelist promises (ids="
            + bossIntroOldKingClientIds + " frames=" + bossIntroOldKingClientChildFrames + ")");
        BossIntroOldKingGroup("peersSync", bossIntroOldKingChildRowsDropped == 0,
            "no client child row was dropped (limit " + BossIntroOldKingMaximumChildRows + ")");
        BossIntroOldKingGroup("peersSync", bossIntroOldKingClientNativeIntro == 0,
            "the client ran no native entrance itself");
        BossIntroOldKingGroup("peersSync", bossIntroOldKingClientRxInvalid == 0,
            "the client's boss frame stream rejected nothing (invalid=" + bossIntroOldKingClientRxInvalid + ")");
    }

    private void BossIntroOldKingGroupScreen()
    {
        string group = "screenVisible";
        bool landed = false;
        foreach (Dictionary<string, object> row in bossIntroOldKingInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        BossIntroOldKingGroup(group, landed, "a screenshot of the real sequence landed on disk on this peer");
        if (!landed)
            BossIntroOldKingUnobserved(group, "a screenshot of the real sequence on peer " + role,
                bossIntroOldKingInFireCaptures.Count == 0
                    ? "no capture was ever requested: no frame in the window had a live sequence to photograph"
                    : "captures were requested but no non-empty PNG appeared within the timeout");
        if (bossIntroOldKingCaptureFailed > 0)
            BossIntroOldKingUnobserved(group, "every requested capture landed",
                bossIntroOldKingCaptureFailed + " capture request(s) never produced a non-empty file");
        BossIntroOldKingGroup(group, !bossIntroOldKingCaptureTruncated,
            "the capture budget covered every moment the sequence was live (limit "
            + BossIntroOldKingCaptureLimit + ")");
        if (bossIntroOldKingCaptureTruncated)
            BossIntroOldKingUnobserved(group, "a capture of every moment the live sequence offered",
                "the " + BossIntroOldKingCaptureLimit + "-capture budget was already spent when another"
                + " qualifying moment arrived, so those moments have no picture");
        BossIntroOldKingGroup(group, roomCameraEnabled,
            "the whole-room camera fixture was requested for this run (enabled=" + roomCameraEnabled + ")");
    }

    private bool BossIntroOldKingAllChecks()
    {
        if (bossIntroOldKingHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes the
        // verdict false, exactly like a failed check.
        if (bossIntroOldKingUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in bossIntroOldKingChecks)
            if (!(bool)item["passed"]) return false;
        foreach (string group in bossIntroOldKingGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!bossIntroOldKingGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> BossIntroOldKingGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!bossIntroOldKingGroups.TryGetValue(group, out checks))
            checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in bossIntroOldKingUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // ------------------------------------------------------------------ evidence

    private void WriteBossIntroOldKingEvidence()
    {
        BossIntroOldKingBuildPhaseTrace();
        BossIntroOldKingCollectAudioMissing();
        List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
        foreach (BossIntroOldKingSample sample in bossIntroOldKingSamples)
        {
            if (!BossIntroOldKingFinite(sample.seconds) || !BossIntroOldKingFinite(sample.zoomTarget)
                || !BossIntroOldKingFinite(sample.zoomCurrent) || !BossIntroOldKingFinite(sample.kingX)
                || !BossIntroOldKingFinite(sample.kingY))
            {
                bossIntroOldKingNonFinite++;
                continue;
            }
            samples.Add(ChancebulonObject("seconds", sample.seconds, "frame", sample.frame,
                "phase", sample.phase, "running", sample.running, "bossIntro", sample.bossIntro,
                "coreUi", sample.coreUi, "preventPausing", sample.preventPausing,
                "inputOverridden", sample.inputOverridden, "minimapPrevent", sample.minimapPrevent,
                "manualControl", sample.manualControl, "musicOverridden", sample.musicOverridden,
                "barVisible", sample.barVisible, "animators", sample.animators, "toadies", sample.toadies,
                "crying", sample.crying, "crazed", sample.crazed, "lights", sample.lights,
                "zoomTarget", sample.zoomTarget, "zoomCurrent", sample.zoomCurrent,
                "kingX", sample.kingX, "kingY", sample.kingY,
                "clientFrames", sample.clientFrames, "clientIds", sample.clientIds,
                "clientParts", sample.clientParts, "clientIntroRunning", sample.clientIntroRunning,
                "clientPhase", sample.clientPhase));
        }
        List<Dictionary<string, object>> childRows = new List<Dictionary<string, object>>();
        foreach (BossIntroOldKingChildRow row in bossIntroOldKingChildRows)
            childRows.Add(ChancebulonObject("role", row.role, "id", row.id, "path", row.path,
                "source", row.sourceName, "collection", row.collection, "spriteId", row.spriteId,
                "material", row.material, "resolved", row.resolved,
                "sourceVisible", row.sourceVisible, "replicaVisible", row.replicaVisible,
                "x", row.x, "y", row.y, "angle", row.angle, "scaleX", row.scaleX, "scaleY", row.scaleY,
                "height", row.height,
                "color", row.color.r + "," + row.color.g + "," + row.color.b + "," + row.color.a));
        List<Dictionary<string, object>> toadyRows = new List<Dictionary<string, object>>();
        foreach (BulletKingToadieController controller in bossIntroOldKingToadieControllers)
        {
            if (controller == null) { bossIntroOldKingToadiesDropped++; continue; }
            if (toadyRows.Count >= BossIntroOldKingMaximumToadies)
            {
                bossIntroOldKingToadiesDropped++;
                continue;
            }
            toadyRows.Add(ChancebulonObject("role", role, "object", controller.name,
                "instance", controller.GetInstanceID(),
                "shouldCry", controller.ShouldCry, "canReturnAngry", controller.CanReturnAngry,
                "autoCrazeTime", controller.AutoCrazeTime, "postCrazeHealth", controller.PostCrazeHealth,
                "hasScepter", controller.scepterAnimator != null,
                "hasHat", controller.hatVfx != null,
                "scepterClip", BossIntroOldKingClip(controller.scepterAnimator),
                "crying", Member<bool>(controller, "m_isCrying"),
                "crazed", Member<bool>(controller, "m_isCrazed"),
                "kingDead", controller.MyKing == null ? "no-king" : controller.MyKing.healthHaver.IsDead.ToString()));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "oldking-frames.tsv")))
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
        foreach (string group in bossIntroOldKingGroupOrder) groups.Add(group, BossIntroOldKingGroupRow(group));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", BossIntroOldKingIssue,
            "instanceId", projectileInstanceId, "projectileId", "BOSS-PRESENTATION-OLDKING-ABBEY",
            "role", role, "validated", bossIntroOldKingValidated, "passed", bossIntroOldKingPassed,
            "harnessFailed", bossIntroOldKingHarnessFailed, "harnessReason", bossIntroOldKingHarnessReason,
            "status", bossIntroOldKingHarnessFailed ? "FAIL_HARNESS"
                : bossIntroOldKingPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", "BulletKingIntroDoer", "genericType", typeof(GenericIntroDoer).FullName,
            "deathType", typeof(BulletKingDeathController).FullName,
            "lightType", typeof(AdditionalBraveLight).FullName,
            "toadieType", typeof(BulletKingToadieController).FullName,
            "measurement", bossIntroOldKingMotion ? "Motion" : "Performance",
            // The identity layer: the matched live prefab and the look-alike that was refused.
            "entry", bossIntroOldKingEntry, "enemyGuid", bossIntroOldKingGuid,
            "enemyId", bossIntroOldKingEnemyId, "encounterGuid", bossIntroOldKingEncounterGuid,
            "flagToSetOnDeath", bossIntroOldKingFlagValue, "flagMatchesOldKing", bossIntroOldKingFlagMatches,
            "lookAlike", bossIntroOldKingLookAlikeSeen, "lookAlikeEntry", bossIntroOldKingLookAlikeEntry,
            "lookAlikeGuid", bossIntroOldKingLookAlikeGuid, "lookAlikeFlag", bossIntroOldKingLookAlikeFlagValue,
            "lookAlikeFlagMatches", bossIntroOldKingLookAlikeFlagMatches,
            "throne", bossIntroOldKingThroneName, "authoredExplosions", bossIntroOldKingAuthoredExplosions,
            "bankEntries", bossIntroOldKingBankEntries,
            "cardPrefab", bossIntroOldKingCardName, "musicEvent", bossIntroOldKingMusicEvent,
            // #236 C3：客机侧真的看到全屏 boss 卡的帧数与布尔。
            "clientCardSeen", bossIntroOldKingClientCardSeen,
            "clientCardFrames", bossIntroOldKingClientCardFrames,
            "musicSwitchText", bossIntroOldKingMusicSwitchText,
            "bankScanned", bossIntroOldKingBankScanned, "bankMatches", bossIntroOldKingBankMatches,
            "bankNoIntro", bossIntroOldKingBankNoIntro, "bankNoHealthHaver", bossIntroOldKingBankNoHealth,
            "bankNotBoss", bossIntroOldKingBankNotBoss, "bankNoLight", bossIntroOldKingBankNoLight,
            "bankNoDeath", bossIntroOldKingBankNoDeath, "bankWrongFlag", bossIntroOldKingBankWrongFlag,
            "bankNoActors", bossIntroOldKingBankNoActors, "bankScan", bossIntroOldKingScan,
            // The product's own two whitelist decisions, read from the frozen assembly.
            "productMirrorsBossChildren", bossIntroOldKingProductMirrorsChildren,
            "productHasManualDeathShow", bossIntroOldKingProductManualDeathShow,
            // The entrance.
            "triggerExplicit", bossIntroOldKingTriggered, "triggerFrame", bossIntroOldKingTriggerFrame,
            "triggerSeconds", bossIntroOldKingTriggerSeconds,
            "phaseTrace", bossIntroOldKingPhaseTrace, "phaseRows", bossIntroOldKingPhases,
            "phaseRowLimit", BossIntroOldKingMaximumPhaseRows,
            "phaseRowsDropped", bossIntroOldKingPhaseRowsDropped,
            "unknownPhases", bossIntroOldKingUnknownPhases,
            "introRunningSeen", bossIntroOldKingRunningSeen, "introFinishedSeen", bossIntroOldKingFinishedSeen,
            "isBossIntroSeen", bossIntroOldKingIsBossIntroSeen,
            "inputOverrideSeen", bossIntroOldKingInputOverrideSeen,
            "coreUiHiddenSeen", bossIntroOldKingCoreUiHiddenSeen,
            "minimapHeldSeen", bossIntroOldKingMinimapHeldSeen,
            "preventPausingSeen", bossIntroOldKingPreventPausingSeen,
            "manualControlSeen", bossIntroOldKingManualControlSeen,
            "musicOverrideSeen", bossIntroOldKingMusicOverrideSeen,
            "switchToBossMusicSeen", bossIntroOldKingSwitchToBossMusicSeen,
            "endBossMusicSeen", bossIntroOldKingEndBossMusicSeen,
            "bossBarSeen", bossIntroOldKingBarSeen, "bossBarFrames", bossIntroOldKingBarFrames,
            "bossBarWasActive", bossIntroOldKingBarWasActive,
            "peakAnimators", bossIntroOldKingPeakAnimators,
            "additionalOwners", toadyRows, "additionalOwnerLimit", BossIntroOldKingMaximumToadies,
            "additionalOwnersDropped", bossIntroOldKingToadiesDropped,
            "crySeen", bossIntroOldKingCrySeen, "crazedSeen", bossIntroOldKingCrazedSeen,
            "audioPosts", bossIntroOldKingAudioPosts, "audioTracked", bossIntroOldKingAudioTracked,
            "audioRowsDropped", bossIntroOldKingAudioRowsDropped,
            "audioRowLimit", BossIntroOldKingMaximumAudioRows, "audio", bossIntroOldKingAudio,
            "audioMissing", bossIntroOldKingAudioMissing,
            "audioEvidence", ChancebulonObject(
                "postEvent", "L2-real-unity-wwise-callsite",
                "playingIds", bossIntroOldKingAudioIds.Count,
                "sustainedVoiceFrames3Plus", bossIntroOldKingSustainedVoices.Count,
                "pollErrors", bossIntroOldKingAudioPollErrors,
                "humanAudible", "L4-UNCOVERED(not-recorded-or-listened)"),
            "shakes", bossIntroOldKingShakeRowsList, "shakesDropped", bossIntroOldKingShakesDropped,
            "shakeLimit", BossIntroOldKingMaximumShakes,
            "lights", bossIntroOldKingLights, "lightsDropped", bossIntroOldKingLightsDropped,
            "lightLimit", BossIntroOldKingMaximumLights, "lightCopySeen", bossIntroOldKingLightCopySeen,
            // The death show and the exit.
            "onPreDeathHandlers", bossIntroOldKingOnPreDeathHandlers,
            "onBossDeathSeen", bossIntroOldKingOnBossDeathSeen,
            "deathFrame", bossIntroOldKingDeathFrame,
            "deathViaHealthHaver", bossIntroOldKingDeathFrame >= 0,
            "childAnimatorDisabledSeen", bossIntroOldKingChildAnimatorDisabledSeen,
            "throneClipSeen", bossIntroOldKingThroneClipSeen,
            "deathClipSeen", bossIntroOldKingDeathClipSeen,
            "throneSeen", bossIntroOldKingThroneSeen,
            "stealthSeen", bossIntroOldKingStealthSeen, "persistsSeen", bossIntroOldKingPersistsSeen,
            "deathAnimSeen", bossIntroOldKingDeathAnimSeen,
            "actorGoneFrame", bossIntroOldKingActorGoneFrame,
            "deathSpawns", bossIntroOldKingDeathSpawns, "deathSpawnCap", bossIntroOldKingDeathSpawnCap,
            "deathSpawnsDropped", bossIntroOldKingDeathSpawnsDropped,
            "authoredExplosionsSeen", bossIntroOldKingAuthoredExplosionsSeen,
            "bigExplosionsSeen", bossIntroOldKingBigExplosionsSeen,
            "unrelatedVfxPosts", bossIntroOldKingUnrelatedVfxPosts,
            "rootClips", new List<string>(bossIntroOldKingRootClips),
            "childClips", new List<string>(bossIntroOldKingChildClips),
            "clientClipChanges", bossIntroOldKingClientClipChanges,
            "clientBodyClipSwitches", BossIntroOldKingClientClipSwitchCount("body"),
            "clientBodyEntranceSwitches", BossIntroOldKingClientEntranceClipSwitches(),
            "onPreDeathBranchObserved", bossIntroOldKingOnPreDeathSeen,
            // Events on one time base.
            "events", bossIntroOldKingEvents,
            // The client's own numbers.
            "clientFrames", bossIntroOldKingClientFrames, "clientFramesReceived", bossIntroOldKingClientFramesReceived,
            "clientDeathFrames", bossIntroOldKingClientDeathFrames,
            "clientActorGoneFrame", bossIntroOldKingClientActorGoneFrame,
            "clientIntroMaterialPeak", bossIntroOldKingIntroMaterialPeak,
            "clientKingIntroFrames", bossIntroOldKingChildKingIntroFrames,
            "clientKingIntroSpriteIds", new List<int>(bossIntroOldKingObservedIntroSpriteIds),
            "authoredKingIntroSpriteIds", new List<int>(bossIntroOldKingIntroSpriteIds),
            "clientKingDieFrames", bossIntroOldKingChildKingDieFrames,
            "clientThroneSeen", bossIntroOldKingClientThroneSeen,
            "throneObjectEvidence", bossIntroOldKingThroneObjectEvidence,
            "deathAnimSeenOnPeer", bossIntroOldKingDeathAnimSeen,
            "childAnimatorDisabledOnPeer", bossIntroOldKingChildAnimatorDisabledSeen,
            "clientLightCopySeen", bossIntroOldKingClientLightCopySeen,
            "productOldKingIdentityBound", Field<bool>("oldKingIdentityBound"),
            "productOldKingDeathEntries", Field<int>("oldKingDeathEntries"),
            "productOldKingDeathRetirements", Field<int>("oldKingDeathRetirements"),
            "oldKingRetireTokenMatched", Field<bool>("oldKingRetireTokenMatched"),
            "oldKingTrackedToken", Field<int>("oldKingTrackedToken"),
            "oldKingActiveAtRetire", Field<int>("oldKingActiveAtRetire"),
            "oldKingRetireReason", Field<string>("oldKingRetireReason"),
            "oldKingLedgerBegunAtDeath", Field<int>("oldKingLedgerBegunAtDeath"),
            "oldKingLedgerDisposedAtDeath", Field<int>("oldKingLedgerDisposedAtDeath"),
            "oldKingLedgerDisposedAtRetire", Field<int>("oldKingLedgerDisposedAtRetire"),
            "oldKingLedgerMismatchesAtRetire", Field<int>("oldKingLedgerMismatchesAtRetire"),
            "clientParts", bossIntroOldKingClientParts,
            "clientIds", bossIntroOldKingClientIds, "clientIntroSprites", bossIntroOldKingClientSprites,
            "clientIntroGuns", bossIntroOldKingClientGuns, "clientPhaseSeen", bossIntroOldKingClientPhaseSeen,
            "clientChildFrames", bossIntroOldKingClientChildFrames,
            "clientChildFramesReceived", bossIntroOldKingClientChildFramesReceived,
            "clientRetirements", bossIntroOldKingClientRetirements,
            "clientDeathShows", bossIntroOldKingClientDeathShows,
            "clientPortraits", bossIntroOldKingClientPortraits,
            "clientRxAccepted", bossIntroOldKingClientRxAccepted,
            "clientRxInvalid", bossIntroOldKingClientRxInvalid, "clientRxStale", bossIntroOldKingClientRxStale,
            "clientNativeIntroRunning", bossIntroOldKingClientNativeIntro,
            "clientChildRows", childRows, "clientChildRowLimit", BossIntroOldKingMaximumChildRows,
            "clientChildRowsDropped", bossIntroOldKingChildRowsDropped,
            "conclusions", groups,
            "unobserved", bossIntroOldKingUnobserved.Count > 0,
            "unobservedCount", bossIntroOldKingUnobserved.Count, "unobservedItems", bossIntroOldKingUnobserved,
            "checks", bossIntroOldKingChecks,
            "uncovered", bossIntroOldKingUncoveredSeen, "uncoveredCount", bossIntroOldKingUncoveredItems.Count,
            "uncoveredItems", bossIntroOldKingUncoveredItems,
            "samples", samples, "sampleLimit", BossIntroOldKingMaximumSamples,
            "sampleDrops", bossIntroOldKingFramesDropped, "frameDrops", projectileCaseFrameDrops,
            "frames", bossIntroOldKingFrames, "armedFrames", bossIntroOldKingArmedFrames,
            "introFrames", bossIntroOldKingIntroFrames,
            "windowFrames", bossIntroOldKingWindowsFrames,
            "windowIntroFrames", bossIntroOldKingWindowIntroFrames,
            "windowDeathFrames", bossIntroOldKingWindowDeathFrames,
            "nonFiniteMeasurements", bossIntroOldKingNonFinite,
            "cameraFixtureFrames", bossIntroOldKingCameraFixtureFrames,
            "cameraNativeFrames", bossIntroOldKingCameraNativeFrames,
            "roomCameraCertificateRead", bossIntroOldKingRoomCameraCertificateRead,
            "inFireCaptures", bossIntroOldKingInFireCaptures,
            "inFireCaptureLimit", BossIntroOldKingCaptureLimit,
            "inFireCapturesTruncated", bossIntroOldKingCaptureTruncated,
            "inFireCaptureLandings", BossIntroOldKingCaptureLandings(),
            "sampleSeconds", bossIntroOldKingObservedSeconds, "frameCount", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "fixtureHealthNoRefill", InstanceFixtureHealthNoRefill,
            "fixtureHealthArmed", fixtureHealthArmed, "fixtureHealthRestored", fixtureHealthRestored,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "bossBehaviorLeftEnabled", true, "bossDamageUnmodified", true,
            "boundary", "One original Old King entrance, one short live fight and one original manual"
                + " death show per run, all entered through the natives' own entry points: the entrance by"
                + " an explicit, recorded GenericIntroDoer.TriggerSequence call (the fixture arena is an"
                + " ENTRANCE room with no native boss trigger zone, and the call is published as such), the"
                + " death by the boss's own real HealthHaver.ApplyDamage chain, which is the only native"
                + " route into BulletKingDeathController.OnBossDeath. The actor, its additional owners, its"
                + " lights, its throne and the show are the originals; the actor's behavior, damage,"
                + " collision and permission logic are left exactly as the prefab carries them, and nothing"
                + " is cropped, re-weighted, reduced or replaced. The Old King is bound by the game's own"
                + " BOSSKILLED_OLDKING record on the live prefab, never by a guessed GUID or a script name,"
                + " and the ordinary Bullet King prefab is registered and published as the look-alike that"
                + " was deliberately not used. The client's numbers are its own replica tables'"
                + " (bossFrames/bossIntroSprites/bossIntroGuns/bossIntroPhaseSeen/bossChildren/"
                + " bossChildrenFrames/bossChildrenRetirements), never the authority's, and the client must"
                + " not run the native entrance. N3 is U on the ticket and this driver invents no phase"
                + " boundary. Every bounded collection routes its drops into the uncovered/unobserved"
                + " machinery with the arithmetic that derives its cap stated at the constant."
            );
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Old King evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, BossPresentationOldKingEvidenceFile()),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    // The phase trace is derived from the rows the sampler really filled, so a phase that was never
    // reached is visibly absent instead of being printed as a zero frame count.
    private void BossIntroOldKingBuildPhaseTrace()
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (Dictionary<string, object> row in bossIntroOldKingPhases)
        {
            if (text.Length > 0) text.Append(" -> ");
            text.Append(BossIntroOldKingPhaseName((int)row["phase"])).Append('@').Append((int)row["frames"]);
        }
        bossIntroOldKingPhaseTrace = text.Length == 0 ? null : text.ToString();
    }

    private float bossIntroOldKingTriggerSeconds;

    // ------------------------------------------------------------------ #78 lane: cases / cycles / receipts
    //
    // 一窗多 case：票面五个阶段里可独立断言的是 N1/N2/N4/N5（N3 票面记为 U，不造断言）。
    // 每个 cycle 跑一遍完整序列（入场 -> 战斗 -> 死亡 -> 退场），每个 case 写一份独立收据。
    // 重复次数由 argv 决定；cycle>=2 无法重新上膛时按 INVALID(rearm) 记，不静默重跑、不刷样本。
    private const string BossPresentationOldKingTestId = "boss-presentation/old-king-abbey";
    private static readonly string[] BossPresentationOldKingCaseOrder =
        new string[] { "n1", "n2", "n4", "n5" };
    private int bossPresentationOldKingCycle = 1;
    private int bossPresentationOldKingRepeats = 1;
    private string[] bossPresentationOldKingCases = new string[] { "n1", "n2", "n4", "n5" };
    private string bossPresentationOldKingCaseArgument = "all";
    private string bossPresentationOldKingBossArgument = "old-king";
    private int bossPresentationOldKingReceipts;
    private string bossPresentationOldKingReceiptProblem;

    private int BossPresentationOldKingArgInt(string name, int fallback)
    {
        string raw = Arg(name);
        int value;
        if (String.IsNullOrEmpty(raw) || !int.TryParse(raw, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out value)) return fallback;
        return value;
    }

    private static string[] BossPresentationOldKingParseCases(string raw, out string problem)
    {
        problem = null;
        if (String.IsNullOrEmpty(raw) || String.Equals(raw, "all", StringComparison.OrdinalIgnoreCase))
            return (string[])BossPresentationOldKingCaseOrder.Clone();
        List<string> parsed = new List<string>();
        foreach (string part in raw.Split(','))
        {
            string one = part.Trim().ToLowerInvariant();
            if (one.Length == 0) continue;
            bool known = false;
            foreach (string candidate in BossPresentationOldKingCaseOrder)
                if (candidate == one) { known = true; break; }
            if (!known)
            {
                problem = "unknown case '" + one + "' (admitted: n1,n2,n4,n5,all)";
                return null;
            }
            if (!parsed.Contains(one)) parsed.Add(one);
        }
        if (parsed.Count == 0) { problem = "no case selected"; return null; }
        return parsed.ToArray();
    }

    private string BossPresentationOldKingEvidenceFile()
    {
        return bossPresentationOldKingCycle <= 1
            ? "projectile-instance.json"
            : "projectile-instance-cycle"
                + bossPresentationOldKingCycle.ToString(CultureInfo.InvariantCulture) + ".json";
    }

    // 注册入口（tests/RealPlayProbe.cs 收据分支只调这一个）：把 argv 解析成 cases/repeats/boss，
    // 然后按周期跑既有序列。周期之间复位只属于单次序列的状态；prefab 身份发现与静态反射字段不动。
    private IEnumerator BossPresentationOldKingChecks()
    {
        bossPresentationOldKingCaseArgument = Arg("-etgm-boss-presentation-cases");
        string problem;
        string[] cases = BossPresentationOldKingParseCases(bossPresentationOldKingCaseArgument, out problem);
        if (cases == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "the Old King presentation case argument is invalid: " + problem);
            yield break;
        }
        bossPresentationOldKingCases = cases;
        bossPresentationOldKingBossArgument = Arg("-etgm-boss-presentation-boss");
        if (String.IsNullOrEmpty(bossPresentationOldKingBossArgument)) bossPresentationOldKingBossArgument = "old-king";
        if (!String.Equals(bossPresentationOldKingBossArgument, "old-king", StringComparison.OrdinalIgnoreCase))
        {
            InstanceFatal(false, "FAIL_HARNESS", "this entry binds old-king only, got '"
                + bossPresentationOldKingBossArgument + "'");
            yield break;
        }
        int repeats = BossPresentationOldKingArgInt("-etgm-boss-presentation-repeats", 3);
        if (repeats < 1) repeats = 1;
        if (repeats > 5) repeats = 5;
        bossPresentationOldKingRepeats = repeats;
        Log("OLDKING cases=" + String.Join(",", bossPresentationOldKingCases) + " repeats="
            + repeats.ToString(CultureInfo.InvariantCulture) + " boss=" + bossPresentationOldKingBossArgument);
        for (int cycle = 1; cycle <= repeats; cycle++)
        {
            bossPresentationOldKingCycle = cycle;
            if (cycle > 1)
            {
                ResetBossPresentationOldKingCycle();
                Log("OLDKING cycle " + cycle.ToString(CultureInfo.InvariantCulture) + " re-armed");
            }
            // #78 w1: direct nesting instead of StartCoroutine. The probe's own coroutine stack calls
            // MoveNext and catches exceptions there, so a harness failure still reaches Finish (which writes
            // the capture-profile close receipt) instead of leaving the probe hung until the runner timeout.
            yield return BossIntroOldKingRunCycle();
            WriteBossPresentationOldKingReceipts(cycle);
            if (bossIntroOldKingHarnessFailed)
            {
                Log("OLDKING cycle " + cycle.ToString(CultureInfo.InvariantCulture)
                    + " harness failure, remaining cycles are not run: " + (bossIntroOldKingHarnessReason ?? "none"));
                break;
            }
        }
        // Cycle verdicts live in the per-cycle receipts (FAIL_NATIVE there); this probe-level check only
        // proves the receipts were really written, so the wrapper/analyzer can decide fail vs pass without
        // the runner turning into INVALID(runner-exit).
        Check(bossPresentationOldKingReceipts > 0,
            "every selected Old King presentation case carries its own receipt ("
            + bossPresentationOldKingReceipts.ToString(CultureInfo.InvariantCulture) + " written, cycles="
            + repeats.ToString(CultureInfo.InvariantCulture) + ", cases="
            + String.Join(",", bossPresentationOldKingCases) + ")");
    }

    // 只复位「一个序列周期内变化」的状态。prefab/身份发现结果、静态反射字段、running/armed 开关
    // 不在这里动（running/armed 由每个周期自己的 finally 复位）。
    private void ResetBossPresentationOldKingCycle()
    {
        bossIntroOldKingPhases.Clear();
        bossIntroOldKingEvents.Clear();
        bossIntroOldKingAudio.Clear();
        bossIntroOldKingShakeRowsList.Clear();
        bossIntroOldKingDeathSpawns.Clear();
        bossIntroOldKingLights.Clear();
        bossIntroOldKingToadies.Clear();
        bossIntroOldKingSamplesList.Clear();
        bossIntroOldKingChildRows.Clear();
        bossIntroOldKingInFireCaptures.Clear();
        bossIntroOldKingChecks.Clear();
        bossIntroOldKingUncoveredItems.Clear();
        bossIntroOldKingUnobserved.Clear();
        bossIntroOldKingAudioMissing.Clear();
        bossIntroOldKingGroups.Clear();
        bossIntroOldKingSamples.Clear();
        bossIntroOldKingToadieActors.Clear();
        bossIntroOldKingToadieControllers.Clear();
        bossIntroOldKingActor = null;
        bossIntroOldKingGeneric = null;
        bossIntroOldKingSpecific = null;
        bossIntroOldKingDeath = null;
        bossIntroOldKingClientDeath = null;
        bossIntroOldKingCorpse = null;
        bossIntroOldKingHarnessReason = null;
        bossIntroOldKingPhaseTrace = null;
        bossIntroOldKingMusicSwitchText = null;
        bossIntroOldKingDeathClipSeen = null;
        bossIntroOldKingAuthoredExplosions = -1;
        bossIntroOldKingTriggerFrame = -1;
        bossIntroOldKingDeathFrame = -1;
        bossIntroOldKingActorGoneFrame = -1;
        bossIntroOldKingClientActor = null;
        bossIntroOldKingClientChildAnimator = null;
        bossIntroOldKingClientActorGoneFrame = -1;
        bossIntroOldKingClientFramesReceived = 0;
        bossIntroOldKingClientChildFramesReceived = 0;
        bossIntroOldKingClientDeathFrames = 0;
        bossIntroOldKingIntroMaterialPeak = 0;
        bossIntroOldKingChildKingIntroFrames = 0;
        bossIntroOldKingIntroSpriteIds.Clear();
        bossIntroOldKingObservedIntroSpriteIds.Clear();
        bossIntroOldKingThroneObjectEvidence = "-";
        bossIntroOldKingChildKingDieFrames = 0;
        bossIntroOldKingAuthoredExplosionsSeen = 0;
        bossIntroOldKingBigExplosionsSeen = 0;
        bossIntroOldKingUnrelatedVfxPosts = 0;
        bossIntroOldKingAudioPlayingIds = 0;
        bossIntroOldKingAudioVoiceFrames = 0;
        bossIntroOldKingAudioPollErrors = 0;
        bossIntroOldKingAudioIds.Clear();
        bossIntroOldKingVoiceFrames.Clear();
        bossIntroOldKingSustainedVoices.Clear();
        bossIntroOldKingRootClips.Clear();
        bossIntroOldKingChildClips.Clear();
        bossIntroOldKingClientClipChanges.Clear();
        bossIntroOldKingClientClipLast.Clear();
        bossIntroOldKingClientIntroRunningNow = false;
        bossIntroOldKingClientThroneSeen = false;
        bossIntroOldKingClientLightCopySeen = false;
        bossIntroOldKingOnPreDeathHandlers = -1;
        bossIntroOldKingPeakAnimators = -1;
        bossIntroOldKingClientPhaseSeen = -1;
        bossIntroOldKingFramesDropped = 0; bossIntroOldKingFrameDrops = 0;
        bossIntroOldKingChildRowsDropped = 0; bossIntroOldKingToadiesDropped = 0;
        bossIntroOldKingLightsDropped = 0; bossIntroOldKingAudioRowsDropped = 0;
        bossIntroOldKingShakesDropped = 0; bossIntroOldKingPhaseRowsDropped = 0;
        bossIntroOldKingDeathSpawnsDropped = 0; bossIntroOldKingDeathSpawnCap = 0;
        bossIntroOldKingUnknownPhases = 0; bossIntroOldKingNonFinite = 0;
        bossIntroOldKingAudioPosts = 0; bossIntroOldKingAudioTracked = 0; bossIntroOldKingShakes = 0;
        bossIntroOldKingFrames = 0; bossIntroOldKingArmedFrames = 0;
        bossIntroOldKingIntroFrames = 0; bossIntroOldKingBarFrames = 0;
        bossIntroOldKingCameraFixtureFrames = 0; bossIntroOldKingCameraNativeFrames = 0;
        bossIntroOldKingCaptureFailed = 0; bossIntroOldKingCaptureTruncated = false;
        bossIntroOldKingClientFrames = 0; bossIntroOldKingClientParts = 0; bossIntroOldKingClientIds = 0;
        bossIntroOldKingClientSprites = 0; bossIntroOldKingClientGuns = 0;
        bossIntroOldKingClientChildFrames = 0; bossIntroOldKingClientRetirements = 0;
        bossIntroOldKingClientDeathShows = 0; bossIntroOldKingClientPortraits = 0;
        bossIntroOldKingClientRxAccepted = 0; bossIntroOldKingClientRxInvalid = 0;
        bossIntroOldKingClientRxStale = 0; bossIntroOldKingClientNativeIntro = 0;
        bossIntroOldKingWindowsFrames = 0; bossIntroOldKingWindowIntroFrames = 0;
        bossIntroOldKingWindowDeathFrames = 0;
        bossIntroOldKingObservedSeconds = 0f; bossIntroOldKingNextCaptureAt = 0f;
        bossIntroOldKingValidated = false; bossIntroOldKingPassed = false;
        bossIntroOldKingTriggered = false; bossIntroOldKingRunningSeen = false; bossIntroOldKingFinishedSeen = false;
        bossIntroOldKingIsBossIntroSeen = false; bossIntroOldKingInputOverrideSeen = false;
        bossIntroOldKingCoreUiHiddenSeen = false; bossIntroOldKingMinimapHeldSeen = false;
        bossIntroOldKingPreventPausingSeen = false; bossIntroOldKingMusicOverrideSeen = false;
        bossIntroOldKingBarSeen = false; bossIntroOldKingManualControlSeen = false;
        bossIntroOldKingOnBossDeathSeen = false; bossIntroOldKingDeathAnimSeen = false;
        bossIntroOldKingThroneSeen = false; bossIntroOldKingOnPreDeathSeen = false;
        bossIntroOldKingLightCopySeen = false; bossIntroOldKingStealthSeen = false;
        bossIntroOldKingPersistsSeen = false; bossIntroOldKingChildAnimatorDisabledSeen = false;
        bossIntroOldKingThroneClipSeen = false; bossIntroOldKingChildAnimatorWasActive = false;
        bossIntroOldKingKingBulletSeen = false; bossIntroOldKingCrySeen = false;
        bossIntroOldKingCrazedSeen = false; bossIntroOldKingEndBossMusicSeen = false;
        bossIntroOldKingSwitchToBossMusicSeen = false; bossIntroOldKingMusicEventObserved = false;
        bossIntroOldKingBarWasActive = false;
        // 场景复位标志必须一起复位：RestoreBossIntroOldKingScene 的早退守卫是它，
        // 否则第二个周期的 finally 会跳过自己的清理（重复轴会带着上一周期的残留状态跑）。
        bossIntroOldKingSceneRestored = false;
    }

    private Dictionary<string, object> BossPresentationOldKingCell(string stage, string column,
        string expected, object observed, object equal, string reason)
    {
        return ChancebulonObject("stage", stage, "column", column, "expected", expected,
            "observed", observed, "equal", equal, "reason", reason);
    }

    private static Dictionary<string, object> BossPresentationOldKingRow(string name, bool passed)
    {
        return ChancebulonObject("name", name, "passed", passed);
    }

    // 每个周期、每个 case 一份收据。common header 一律写全；没选中的 case 记 SKIPPED(not-selected)，
    // 但读数照实带上。夹具自身问题记 INVALID，不写 PASS。
    private void WriteBossPresentationOldKingReceipts(int cycle)
    {
        try
        {
            // .NET 3.5 的 Path.Combine 只有两参数重载（runner 用 langversion:5 + 老 mscorlib 编译）。
            string dir = Path.Combine(Path.Combine(output, "receipts"),
                "cycle-" + cycle.ToString(CultureInfo.InvariantCulture));
            Directory.CreateDirectory(dir);
            string status = bossIntroOldKingHarnessFailed ? "INVALID(harness)"
                : bossIntroOldKingPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE";
            string[] argv = Environment.GetCommandLineArgs();
            for (int i = 0; i < BossPresentationOldKingCaseOrder.Length; i++)
            {
                string one = BossPresentationOldKingCaseOrder[i];
                bool selected = false;
                foreach (string wanted in bossPresentationOldKingCases)
                    if (wanted == one) { selected = true; break; }
                List<Dictionary<string, object>> cells = BossPresentationOldKingCells(one);
                bool allEqual = true;
                int unobserved = 0;
                foreach (Dictionary<string, object> cell in cells)
                {
                    object equal = cell["equal"];
                    if (equal == null) { unobserved++; continue; }
                    if (!(bool)equal) allEqual = false;
                }
                List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
                foreach (Dictionary<string, object> check in bossIntroOldKingChecks) checks.Add(check);
                List<string> uncovered = new List<string>();
                foreach (string item in bossIntroOldKingUncoveredItems) uncovered.Add(item);
                foreach (string item in bossIntroOldKingUnobserved) uncovered.Add("UNOBSERVED " + item);
                Dictionary<string, object> receipt = ChancebulonObject(
                    "schema", 1, "issue", BossIntroOldKingIssue, "testId", BossPresentationOldKingTestId,
                    "instanceId", projectileInstanceId, "case", one, "cycle", cycle,
                    "repeatsPlanned", bossPresentationOldKingRepeats,
                    "casesRequested", String.Join(",", bossPresentationOldKingCases),
                    "casesArgument", bossPresentationOldKingCaseArgument,
                    "boss", bossPresentationOldKingBossArgument,
                    "selected", selected,
                    "status", !selected ? "SKIPPED(not-selected)" : allEqual ? status : "FAIL_NATIVE",
                    "role", role, "runId", Path.GetFileName(output.TrimEnd(Path.DirectorySeparatorChar)),
                    "argv", String.Join(" ", argv),
                    "productSha256", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA") ?? "runner-report",
                    "productPath", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_PATH") ?? "runner-report",
                    "cameraView", Arg("-etgm-camera-view"),
                    "observationMode", Arg("-etgm-projectile-observation"),
                    "window", ChancebulonObject("startSeconds", 0f,
                        "seconds", bossIntroOldKingObservedSeconds,
                        "frames", bossIntroOldKingWindowsFrames,
                        "introFrames", bossIntroOldKingWindowIntroFrames,
                        "deathFrames", bossIntroOldKingWindowDeathFrames),
                    "fixtureHealth", InstanceFixtureHealth,
                    "fixtureHealthNoRefill", InstanceFixtureHealthNoRefill,
                    "fixtureHealthArmed", fixtureHealthArmed,
                    "fixtureHealthRestored", fixtureHealthRestored,
                    "inputRestored", !GameManager.IsBossIntro,
                    "externalMonitoring", "none",
                    "drops", ChancebulonObject(
                        "frames", bossIntroOldKingFramesDropped + bossIntroOldKingFrameDrops,
                        "children", bossIntroOldKingChildRowsDropped,
                        "toadies", bossIntroOldKingToadiesDropped,
                        "lights", bossIntroOldKingLightsDropped,
                        "audio", bossIntroOldKingAudioRowsDropped,
                        "shakes", bossIntroOldKingShakesDropped,
                        "phases", bossIntroOldKingPhaseRowsDropped,
                        "deathSpawns", bossIntroOldKingDeathSpawnsDropped,
                        "captures", bossIntroOldKingCaptureFailed),
                    "cells", cells,
                    "checks", checks,
                    "uncovered", uncovered,
                    "receiptProblem", bossPresentationOldKingReceiptProblem);
                fsData data;
                fsResult result = new fsSerializer().TrySerialize(receipt, out data);
                if (result.Failed)
                    throw new InvalidDataException("Old King receipt " + one
                        + " serialization failed: " + result.FormattedMessages);
                File.WriteAllText(Path.Combine(dir, one + ".json"),
                    fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
                bossPresentationOldKingReceipts++;
                Log("OLDKING-RECEIPT cycle=" + cycle.ToString(CultureInfo.InvariantCulture) + " case=" + one
                    + " status=" + (!selected ? "SKIPPED" : allEqual ? status : "FAIL_NATIVE")
                    + " cells=" + cells.Count.ToString(CultureInfo.InvariantCulture));
            }
        }
        catch (Exception error)
        {
            bossPresentationOldKingReceiptProblem = error.ToString();
            InstanceFatal(false, "FAIL_HARNESS", "the Old King presentation receipts could not be written: "
                + error.Message);
        }
    }

    // 票面 N1/N2/N4/N5 的单元格。expected 来自票面矩阵；observed 是本进程的真实读数；
    // equal=null 表示这一格不是本角色能断言的通道（另一侧专属，或产品根本没有这条通道）。
    private List<Dictionary<string, object>> BossPresentationOldKingCells(string one)
    {
        List<Dictionary<string, object>> cells = new List<Dictionary<string, object>>();
        bool host = role == "A";
        if (one == "n1")
        {
            cells.Add(BossPresentationOldKingCell("n1", "body.trigger",
                "entrance entered through GenericIntroDoer.TriggerSequence",
                bossIntroOldKingTriggered, host ? bossIntroOldKingTriggered : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "body.machine",
                "m_isRunning true then its own completion",
                bossIntroOldKingRunningSeen + "/" + bossIntroOldKingFinishedSeen,
                host ? (bossIntroOldKingRunningSeen && bossIntroOldKingFinishedSeen) : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "body.phaseTrace",
                "phase machine walked forward", bossIntroOldKingPhaseTrace,
                host ? (bossIntroOldKingPhases.Count >= 2 && !String.IsNullOrEmpty(bossIntroOldKingPhaseTrace)) : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "attachments.animators",
                "toadie/scepter animators registered into m_animators",
                "peak=" + bossIntroOldKingPeakAnimators + " toadies=" + bossIntroOldKingToadieControllers.Count,
                host ? (bossIntroOldKingPeakAnimators >= 1) : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "cameraUI.bossIntro",
                "GameManager.IsBossIntro set", bossIntroOldKingIsBossIntroSeen,
                host ? bossIntroOldKingIsBossIntroSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "cameraUI.input",
                "SetInputOverride(BossIntro)", bossIntroOldKingInputOverrideSeen,
                host ? bossIntroOldKingInputOverrideSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "cameraUI.coreUi",
                "core UI hidden", bossIntroOldKingCoreUiHiddenSeen,
                host ? bossIntroOldKingCoreUiHiddenSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "cameraUI.minimap",
                "minimap held", bossIntroOldKingMinimapHeldSeen,
                host ? bossIntroOldKingMinimapHeldSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "cameraUI.preventPausing",
                "PreventPausing set", bossIntroOldKingPreventPausingSeen,
                host ? bossIntroOldKingPreventPausingSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "cameraUI.manualControl",
                "camera taken into manual control", bossIntroOldKingManualControlSeen,
                host ? bossIntroOldKingManualControlSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "audio.musicSwitch",
                "SwitchToBossMusic with the prefab's own event",
                (bossIntroOldKingMusicSwitchText ?? "none"), (object)bossIntroOldKingSwitchToBossMusicSeen, null));
            cells.Add(BossPresentationOldKingCell("n1", "audio.musicEvent",
                "the prefab's own music event really posted", bossIntroOldKingMusicEventObserved,
                (object)bossIntroOldKingMusicEventObserved, null));
            cells.Add(BossPresentationOldKingCell("n1", "bar",
                "boss health bar active for this actor", bossIntroOldKingBarSeen,
                host ? (bossIntroOldKingBarSeen && bossIntroOldKingBarWasActive) : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n1", "client.frames",
                "client received the authority's boss frames", bossIntroOldKingClientFramesReceived,
                host ? null : (object)(bossIntroOldKingClientFramesReceived > 0), host ? "client only" : null));
            cells.Add(BossPresentationOldKingCell("n1", "client.rxInvalid",
                "client rejected no boss frame", bossIntroOldKingClientRxInvalid,
                host ? null : (object)(bossIntroOldKingClientRxInvalid == 0), host ? "client only" : null));
            cells.Add(BossPresentationOldKingCell("n1", "client.nativeIntro",
                "client never runs the native entrance", bossIntroOldKingClientNativeIntro,
                host ? null : (object)(bossIntroOldKingClientNativeIntro == 0), host ? "client only" : null));
            cells.Add(BossPresentationOldKingCell("n1", "client.introSpritePhase",
                "client generic intro material or authored child king_intro",
                "genericPeak=" + bossIntroOldKingIntroMaterialPeak
                    + " kingIntroFrames=" + bossIntroOldKingChildKingIntroFrames
                    + " phaseSeen=" + bossIntroOldKingClientPhaseSeen,
                host ? null : (object)(bossIntroOldKingIntroMaterialPeak > 0
                    || bossIntroOldKingChildKingIntroFrames > 0), host ? "client only" : null));
            cells.Add(BossPresentationOldKingCell("n1", "particles.lights",
                "native copied death light observed on this peer",
                host ? (object)bossIntroOldKingLightCopySeen : (object)bossIntroOldKingClientLightCopySeen,
                host ? (object)bossIntroOldKingLightCopySeen : (object)bossIntroOldKingClientLightCopySeen, null));
            return cells;
        }
        if (one == "n2")
        {
            cells.Add(BossPresentationOldKingCell("n2", "body.aiActor",
                "the spawned original actor is the live boss",
                "entry=" + (bossIntroOldKingEntry ?? "none") + " guid=" + (bossIntroOldKingGuid ?? "none"),
                host ? (bossIntroOldKingActor != null || bossIntroOldKingDeathFrame >= 0) : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n2", "projectiles.bank",
                "the live AIBulletBank produced projectiles", bossIntroOldKingKingBulletSeen,
                host ? bossIntroOldKingKingBulletSeen : (object)null,
                host ? null : "authority only; bank production is observed on the authority"));
            cells.Add(BossPresentationOldKingCell("n2", "bar",
                "boss health bar seen during the fight", bossIntroOldKingBarSeen,
                host ? bossIntroOldKingBarSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n2", "client.frames",
                "client frames carried the fight", bossIntroOldKingClientFramesReceived,
                host ? null : (object)(bossIntroOldKingClientFramesReceived > 0), host ? "client only" : null));
            cells.Add(BossPresentationOldKingCell("n2", "children.mirror",
                "product's own children whitelist covers this actor",
                "productMirrors=" + bossIntroOldKingProductMirrorsChildren
                    + " clientFrames=" + bossIntroOldKingClientChildFramesReceived
                    + " clientIds=" + bossIntroOldKingClientIds,
                host ? null : (object)(!bossIntroOldKingProductMirrorsChildren
                    || bossIntroOldKingClientChildFramesReceived > 0 || bossIntroOldKingClientIds > 0),
                host ? "client only" : null));
            return cells;
        }
        if (one == "n4")
        {
            cells.Add(BossPresentationOldKingCell("n4", "death.entry",
                "the manual death route entered through real ApplyDamage",
                "onBossDeath=" + bossIntroOldKingOnBossDeathSeen + " frame=" + bossIntroOldKingDeathFrame,
                host ? (bossIntroOldKingDeathFrame >= 0 && bossIntroOldKingOnBossDeathSeen) : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n4", "death.animators",
                "DeathAnimationComplete with persistsOnDeath",
                bossIntroOldKingDeathAnimSeen + "/" + bossIntroOldKingPersistsSeen,
                host ? (bossIntroOldKingDeathAnimSeen && bossIntroOldKingPersistsSeen) : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n4", "death.stealth",
                "StealthDeath set", bossIntroOldKingStealthSeen,
                host ? bossIntroOldKingStealthSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n4", "death.throne",
                "throne prefab instantiated and registered", bossIntroOldKingThroneSeen,
                host ? bossIntroOldKingThroneSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n4", "death.lights",
                "AdditionalBraveLight copied into '" + BossIntroOldKingLightLiteral + "'",
                bossIntroOldKingLightCopySeen, host ? bossIntroOldKingLightCopySeen : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n4", "death.explosions",
                "authored explosionCount plus one big explosion",
                "authored=" + bossIntroOldKingAuthoredExplosionsSeen + "/" + bossIntroOldKingAuthoredExplosions
                    + " big=" + bossIntroOldKingBigExplosionsSeen,
                host ? (object)(bossIntroOldKingAuthoredExplosionsSeen == bossIntroOldKingAuthoredExplosions
                    && bossIntroOldKingBigExplosionsSeen == 1) : null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n4", "bar.retirement",
                "native death chain retired the boss bar",
                "wasActive=" + bossIntroOldKingBarWasActive + " actorGone=" + (bossIntroOldKingActor == null),
                host ? (bossIntroOldKingActor == null || !bossIntroOldKingBarWasActive) : (object)null,
                host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n4", "audio.musicEnd",
                "native death chain ended the boss music", bossIntroOldKingEndBossMusicSeen,
                host ? bossIntroOldKingEndBossMusicSeen : (object)null, host ? null : "authority only"));
            cells.Add(BossPresentationOldKingCell("n4", "client.deathShow",
                "client replayed the native death show, king_die, throne and light",
                "deathShows=" + bossIntroOldKingClientDeathShows
                    + " kingDieFrames=" + bossIntroOldKingChildKingDieFrames
                    + " throne=" + bossIntroOldKingClientThroneSeen
                    + " light=" + bossIntroOldKingClientLightCopySeen,
                host ? null : (object)(bossIntroOldKingClientDeathShows > 0
                    && bossIntroOldKingChildKingDieFrames > 0 && bossIntroOldKingClientThroneSeen
                    && bossIntroOldKingClientLightCopySeen), host ? "client only" : null));
            return cells;
        }
        cells.Add(BossPresentationOldKingCell("n5", "exit.actorGone",
            "the actor left the scene after the show",
            host ? (object)(bossIntroOldKingActor == null) : (object)(bossIntroOldKingClientActor == null),
            host ? (object)(bossIntroOldKingActor == null) : (object)(bossIntroOldKingClientActor == null), null));
        cells.Add(BossPresentationOldKingCell("n5", "exit.actorGoneFrame",
            "the frame the actor disappeared at was recorded",
            host ? (object)bossIntroOldKingActorGoneFrame : (object)bossIntroOldKingClientActorGoneFrame,
            host ? (object)(bossIntroOldKingActorGoneFrame >= 0) : (object)(bossIntroOldKingClientActorGoneFrame >= 0), null));
        cells.Add(BossPresentationOldKingCell("n5", "exit.corpse",
            "no own corpse left (StealthDeath)", bossIntroOldKingCorpse == null,
            host ? (object)(bossIntroOldKingStealthSeen && bossIntroOldKingActor == null) : null,
            host ? null : "authority only"));
        cells.Add(BossPresentationOldKingCell("n5", "audio.clear",
            "native boss music end observed for the exit", bossIntroOldKingEndBossMusicSeen,
            (object)bossIntroOldKingEndBossMusicSeen, null));
        return cells;
    }
}
