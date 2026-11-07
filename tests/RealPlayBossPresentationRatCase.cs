// #94 资源丰富的鼠王 Resourceful Rat（一阶段）：对白 / 钻地 / 机甲房衔接 —— 原生观测用例主体。
//
// 票面口径（docs/current/boss-presentation-discovery-20261016.md:59,:1200-1227）：
//   boss-presentation/rat-phase-one 的三个独立检查：
//     * dialogue      —— N1 镜头/UI「入场对白框、继续输入与镜头」+ N1 音效；
//     * burrow        —— N3 身体「战败后钻地，随后进入机甲房；不是同体动画续播」+ N3 附属格栅/坑洞；
//     * mech-transition —— N3 镜头/UI「坠落/机甲房接管与玩家控制权」+ N5「同层房间衔接」。
//
// 原生机制（本地 decompiled 只读，不提交；本文件不复制其源码）：
//   * 对白：ResourcefulRatIntroDoer.DoIntro -> DoRatTalk -> TalkRaw：TextBoxManager.ShowTextBox(
//     transform.position+(2.25,7.5,0), transform, 5f, plaintext, "ratboss", instant:false)，每行等
//     BraveInput.GetInstanceForPlayer(0/1).WasAdvanceDialoguePressed() 后 ClearTextBox（:20-28,:77-106）。
//     该协程没有任何嘴型/动画播放调用；SpecificIntroDoer.StartIntro 是空实现（:29-31）。
//   * 钻地：ResourcefulRatDeathController.Start 置 ManualDeathHandling/OverrideKillCamTime=5/TrackDuringDeath
//     （:8-11）；BossDeathCR 等 0.66s -> OpenGrate -> 0.33s -> move/dodge -> pitfall -> EnablePitfalls(true)
//     -> BossKillCam.SetPhaseCountdown(0.5) -> StealthDeath/DeathAnimationComplete/Destroy（:25-70）。
//   * 机甲房衔接：ResourcefulRatBossRoomController.LateStart 把鼠王房 TargetPitfallRoom 指向机甲房、挂
//     OnTargetPitfallRoom、ForcePitfallForFliers（:23-41）；玩家坠落后 PlayerController 调
//     CurrentRoom.OnTargetPitfallRoom()（PlayerController.cs:6020-6023），DoMetalGearPitfall 做 0.66 镜头/
//     锁房、"lich transition" 输入覆盖、spinfall、淡出、机甲 Init 与 TriggerSequence（:100-176）。
//
// 产品通道（src 冻结，只读；缺口只登记 UNCOVERED，不改 src）：
//   * 0x70 只发 Boss 状态（EtgMultiplayerBosses.cs:182-285），无 TextBox；客机副本组件全冻结
//     （EtgMultiplayerMod.cs:2473-2498），因此客机不跑鼠王入场；
//   * 死亡当帧 IsDead 即移出快照 alive 表（EtgMultiplayerMod.cs:3298-3303），客机收不到 move/dodge/pitfall；
//   * 手动死亡演出白名单不含鼠王（EtgMultiplayerBossDeath.cs:32-49 / EtgMultiplayerMod.cs:3314）；
//   * 房间只有 0x74 状态（EtgMultiplayerRooms.cs:13），布局只静态带 TargetPitfallRoom/DarkSouls 依赖
//     （EtgMultiplayerDungeonLayout.cs:332/:506），无运行期房间接管执行器；
//   * 客机入场根精灵只对 Gatling Gull 放开（EtgMultiplayerBosses.cs:193-200/:588）。
//
// 边界：不改伤害/碰撞/权限/正式角色配置；不生成合成弹/演出；不部署正式插件；产品状态一律反射读。
// productAcceptance=false、issueClosureEligible=false（原生通过后由 prometheus/atlas 另判）。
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
using InControl;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string RatInstanceId = "boss-presentation-rat";
    private const string RatTestId = "boss-presentation/rat-phase-one";
    private const int RatIssue = 94;
    private static readonly string[] RatCaseOrder = new string[] { "dialogue", "burrow", "mech-transition" };

    // 有界观察上限：每个溢出都计数并发布，不静默截断。
    private const int RatClipRowsCap = 256;
    private const int RatTextboxRowsCap = 32;
    private const int RatReplicaRowsCap = 64;
    private const int RatCheckRowsCap = 256;
    private const int RatFrameDeltaCap = 20000;
    private const int RatScanRowsCap = 24;
    private const float RatSampleInterval = 0.05f;
    private const float RatSpawnTimeoutSeconds = 20f;
    private const float RatReplicaWaitSeconds = 40f;
    private const float RatIntroTimeoutSeconds = 60f;
    private const float RatDeathTimeoutSeconds = 20f;
    private const float RatTransitionTimeoutSeconds = 25f;
    private const float RatPlayerStandoff = 8f;

    private static readonly string[] RatIntroCandidateKeys = new string[] {
        "#RATFIGHTINTRO_START_POSTVICTORY",
        "#RATFIGHTINTRO_REPEATED_ATTEMPTS",
        "#RATFIGHTINTRO_6_NOTES_ATTEMPT_002",
        "#RATFIGHTINTRO_6_NOTES_ATTEMPT_001",
        "#RATFIGHTINTRO_5_NOTES",
        "#RATFIGHTINTRO_4_NOTES",
        "#RATFIGHTINTRO_3_OR_LESS_NOTES_01",
        "#RATFIGHTINTRO_3_OR_LESS_NOTES_02",
        "#RATFIGHTINTRO_3_OR_LESS_NOTES_03",
        "#RATFIGHTINTRO_FOUND_ZERO_NOTES"
    };

    private static readonly FieldInfo RatTextBoxMapField = AccessTools.Field(typeof(TextBoxManager), "extantTextBoxMap");
    private static readonly FieldInfo RatTextBoxMeshField = AccessTools.Field(typeof(TextBoxManager), "textMesh");
    private static readonly FieldInfo RatGenericRunningField = AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo RatGenericPhaseField = AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
    // spinfall 的判据，见 RatObserveAuthority 里那段注释。
    private static readonly FieldInfo RatQueuedAnimationField = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");

    private bool BossPresentationRatMode
    {
        get { return String.Equals(projectileInstanceId, RatInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- state
    private sealed class RatReplicaRow
    {
        public int id = -1;
        public string guid = "-";
        public AIActor actor;
        public string firstClip = "-";
        public int firstSeenFrame = -1;
        public string lastClip = "-";
        public int goneFrame = -1;
        public bool tombstoned;
    }

    private bool ratRunning, ratWriting, ratHarnessFailed, ratProductFailed, ratEvaluated;
    private string ratStatus = "INCOMPLETE";
    private string ratProblem;
    private string ratStage = "setup";
    private int ratStartedFrame = -1;
    private float ratStartedSeconds;
    private string ratCasesArgument = "-", ratBossArgument = "-";
    private readonly List<string> ratCases = new List<string>();
    private readonly HashSet<string> ratCompletedCases = new HashSet<string>();
    private readonly List<Dictionary<string, object>> ratChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> ratConclusions = new List<Dictionary<string, object>>();
    private readonly List<string> ratGroupsOrder = new List<string>();
    private readonly Dictionary<string, List<string>> ratGroups = new Dictionary<string, List<string>>();
    private readonly List<string> ratUnobserved = new List<string>();
    private readonly List<string> ratUncovered = new List<string>();
    private readonly List<Dictionary<string, object>> ratClipRows = new List<Dictionary<string, object>>();
    private readonly List<string> ratClipSequence = new List<string>();
    private readonly List<Dictionary<string, object>> ratTextboxRows = new List<Dictionary<string, object>>();
    private readonly List<string> ratMouthClips = new List<string>();
    private readonly List<Dictionary<string, object>> ratStages = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> ratTransitionRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> ratReplicaRows = new List<Dictionary<string, object>>();
    private readonly List<float> ratFrameDeltas = new List<float>();
    private int ratFrameDeltasDropped, ratClipRowsDropped, ratTextboxRowsDropped, ratCheckRowsDropped;
    private int ratReplicaRowsDropped, ratTransitionRowsDropped;
    private float ratLastSampleAt = -1000f;

    // discovery / spawn
    private AIActor ratTemplateActor;
    private GameObject ratTemplate;
    private AIActor ratPrefabActor;
    private string ratEntryName = "-", ratPrefabName = "-", ratGuid = "-";
    private int ratScanned, ratMatches, ratRejectNotDummy, ratRejectNoPrefab, ratRejectComponents, ratRejectDuplicate;
    private readonly List<string> ratScan = new List<string>();
    private GameObject ratRoot;
    private AIActor ratActor;
    private ResourcefulRatController ratControllerComponent;
    private ResourcefulRatIntroDoer ratIntro;
    private GenericIntroDoer ratGeneric;
    private ResourcefulRatDeathController ratDeath;
    private RoomHandler ratRoom;
    private PlayerController ratPlayer;
    private bool ratSpawned, ratConfigured, ratRigidbodyInit;
    private bool ratIntroTriggered, ratIntroCompleted;
    private int ratIntroBeginFrame = -1, ratIntroEndFrame = -1;
    private readonly HashSet<int> ratPhasesSeen = new HashSet<int>();
    private int ratUnknownPhases, ratSuppressSkippingFrames, ratAdvancePresses;
    private string ratTextBoxText = "-";
    private int ratTextBoxCount, ratTextBoxFrames;
    private bool ratTextMatchedCandidate, ratTextBoxParentIsRat, ratTextBoxSeen;
    private string ratCandidateSummary = "-";
    private string ratLastClip = "-", ratMouthSummary = "-";
    private bool ratMouthObservable;
    // #94 w2: dialogue text-source diagnostics. TextBoxManager.SetText() early-returns on an empty
    // string (decompiled/TextBoxManager.cs:499) and the instant:false path sets the mesh to empty
    // before the reveal coroutine runs (:606-615), so "box present but text empty" is only meaningful
    // together with (a) what the active language table resolved and (b) a positive control that the
    // reader can read a box it showed itself.
    private string ratTextSourceLanguage = "-";
    private string ratTextSourceKey = "-";
    private string ratTextSourceResolved = "-";
    private bool ratTextSourceResolvedEmpty;
    private bool ratTextSourceAllCandidatesEmpty = true;
    private readonly List<Dictionary<string, object>> ratTextSourceRows = new List<Dictionary<string, object>>();
    private string ratTextBoxLastSampleText = "-";
    private bool ratTextboxPositiveControl;
    private string ratTextboxPositiveControlText = "-";
    private bool ratClientTextboxPositiveControlArmed, ratClientTextboxPositiveControlSeen;
    private int ratClientTextboxPositiveControlMax = -1;
    private bool ratClientReplicaInstrumentMoved;
    // #94：死亡重放在 `enemyStates.Remove` 之后，表内采样拍不到；这一组记录退休期间看到的剪辑。
    private readonly List<string> ratClientRetiringClips = new List<string>();
    private string ratClientRetiringClip = "-";
    private int ratClientRetiringFrame = -1, ratClientRetiringGoneFrame = -1;

    // burrow
    private bool ratDeathPreconditions, ratDeathDispatched, ratDeathObserved;
    private int ratDeathFrame = -1, ratActorGoneFrame = -1;
    private bool ratKillCamSeen, ratKillCamCountdownSeen;
    private float ratKillCamCountdown = -1f;
    private int ratPitfallBefore = -1, ratPitfallAfter = -1;
    private string ratBurrowSequence = "-";
    private int ratPitfallCells;
    private bool ratRoomControllerAttached, ratRoomControllerLateStart;
    private ResourcefulRatBossRoomController ratRoomController;
    // The arena is an entrance room and carries no BossKillCam object; the native death coroutine only
    // calls SetPhaseCountdown when Object.FindObjectOfType<BossKillCam>() is non-null
    // (decompiled/ResourcefulRatDeathController.cs:62-66). A bare, inert cam (m_isRunning=false) is
    // staged so that native branch runs; its InvariantUpdate returns immediately when not running
    // (decompiled/BossKillCam.cs:140-145), so this only reproduces the boss-room precondition.
    private BossKillCam ratKillCam;
    private bool ratKillCamStaged;
    private string ratKillCamProblem = "-";

    // mech-transition
    private AIActor ratMechPrefab;
    private string ratMechEntryName = "-", ratMechGuid = "-";
    private int ratMechScanned, ratMechMatches, ratMechReject;
    private GameObject ratMechRoot;
    private AIActor ratMechActor;
    private MetalGearRatIntroDoer ratMechIntro;
    private GenericIntroDoer ratMechGeneric;
    private bool ratMechSpawned, ratMechWiring, ratMechWiringTargetSameRoom, ratMechWiringForcePitfall;
    private bool ratMechCallbackInvoked, ratMechCallbackCalled, ratMechIntroTriggered;
    private int ratMechWiringFrame = -1, ratMechCallbackFrame = -1, ratMechIntroPhaseSeen = -1;
    private float ratMechZoomMax = -1f, ratMechZoomAtCallback = -1f;
    private bool ratMechCameraLocked, ratMechInputOverrideSeen, ratMechSpinfallSeen;
    private bool ratMechInitSeen, ratMechMusicSeen;
    private string ratMechProblem = "-";
    // #95 N2：主机侧同一对部件读数（判「两具独立、各自活着」，不是只看根身 clip）。
    private string ratMechPartFirst = "-", ratMechPartLast = "-";
    private int ratMechPartSamples;
    private bool ratMechPartDiffer, ratMechPartChanged;
    // #95 N1：入场替身与环境灯。`MetalGearRatIntroDoer.Init()`（`:35-36` 取 `intro dummy` /
    // `intro dummy lights`，`:51` 调 ParentRoom.BecomeTerrifyingDarkRoom）**不受房间原型事件表驱动**
    // ——普查把「灯光/屏幕」18 格统一判 N 时只查了 SEAL/UNSEAL，漏了脚本直调这条路径。
    // 这里读的就是那次调用的结果：房的 IsDarkAndTerrifying、ambientIntensity、
    // pointLightMultiplier、PlayerLight*，以及两具替身的 active + 灯光替身的剪辑。
    private bool ratMechDarkSeen, ratMechIntroDummySeen, ratMechIntroLightsSeen;
    private string ratMechDummyRow = "-";
    private float ratMechAmbientLit = -1f, ratMechAmbientDark = -1f, ratMechLightMultiplierMin = -1f;
    private int ratMechDummySamples;
    // #95 N1 退场半格：`GenericIntroDoer.InvariantUpdate` 的跳过分支（`:222-258`）在
    // `MenuInteractPressed` 的下一帧调 `m_specificIntroDoer.EndIntro()`，后者执行
    // `EndTerrifyingDarkRoom`（`MetalGearRatIntroDoer.cs:142`）。判据是「变暗过之后又变亮」，
    // 不是「按了键」——按了键没退场等于没过。
    private bool ratMechSkipRequested, ratMechDarkEnded;
    private int ratMechSkipFrame = -1, ratMechDarkEndFrame = -1;
    private float ratMechAmbientAfterEnd = -1f;
    // 渐变完成后的环境光：`ratMechAmbientPeak` 是 1.2 秒窗口内的最大值，
    // `ratMechAmbientSettled` 在窗口结束时定稿（<0 表示还没跑完）。
    private float ratMechAmbientPeak = -1f, ratMechAmbientSettled = -1f;
    private float ratMechDarkEndAt = -1f;
    // #95 N3：机甲死亡 → Punchout 接管。`MetalGearRatDeathController.OnDeathCR` 在 :113
    // `Instantiate(PunchoutMinigamePrefab)` + :114 `punchoutController.Init()`。
    // PunchoutMinigame 的 prefab 层级（UnityPy 直读）：
    //   player(PunchoutPlayerController) / coop player / rat(PunchoutAIActor) / arena / ui root(dfGUIManager) / timer
    // 这一格要证的是「那六个场景对象真的出现了、且 punchout 接管了镜头与输入」，不是只看一个布尔。
    private PunchoutController ratPunchout;
    private bool ratPunchoutSpawned, ratPunchoutInited, ratPunchoutCamera, ratPunchoutInput, ratPunchoutTeardown;
    private int ratPunchoutFrame = -1, ratPunchoutInitFrame = -1;
    private string ratPunchoutParts = "-", ratPunchoutState = "-";
    private float ratPunchoutZoom = -1f;
    private int ratPunchoutSamples;
    // #96 N5 退场：原生超时分支（`Timer <= 0f`，`:149-163`）会让对手进 `EscapeState`；
    // 胜负两条收尾都是 public（`DoWinFade` `:296` / `DoLoseFade` `:332`），最终都调
    // `TeardownPunchout`（`:537`）把镜头/输入/UI 还回去。本窗用 `DoLoseFade` 这条
    // ——它是游戏在计时耗尽时自己走的路，不是自造演出。
    private bool ratPunchoutLoseRequested;
    private int ratPunchoutLoseFrame = -1;
    private bool ratPunchoutCameraReleased, ratPunchoutInputReleased;
    private float ratPunchoutZoomAfter = -1f;

    // client observations (B 端只读产品副本表；期望 0/空是 gap 证据，不是 PASS)
    private RatReplicaRow ratClientRat, ratClientMech;
    private int ratClientTextboxMax = -1, ratClientTextBoxSamples;
    private int ratClientBossFrameMax;
    private bool ratClientBossIntroSeen;
    private float ratClientZoomMax = -1f;
    // #95 N3：原生的「推近」是把 `OverrideZoomScale` 调小（MGR 0.66），取最大值永远读不到。
    private float ratClientZoomMin = -1f;
    private int ratClientRoomEntries;
    // #95 N2：机甲两具部件的独立装配读数。B 端此前永远 `mechReplicaId=-1`，因为
    // `ratMechGuid` 只在 `RatSpawnMech`（A 端）里赋值，B 端从没发现过那具预制体——
    // 那是我的量具缺口，不是产品缺口。这里在两端都先跑一次 `RatDiscoverMech` 绑 guid。
    private string ratClientMechPartFirst = "-", ratClientMechPartLast = "-";
    private int ratClientMechPartSamples;
    private bool ratClientMechPartDiffer, ratClientMechPartChanged;
    // #95 N2 客机侧：产品 0xAD 镜像件的那一对（`part.sprite`，不是 `part.source`）。
    // 与原件的读数分开记，否则「原件恒定」会被误读成「客机没动」。
    private string ratClientMechMirrorFirst = "-", ratClientMechMirrorLast = "-";
    private bool ratClientMechMirrorChanged;
    // 「曾经读到过两具都有帧号」——首帧采样时产品那张表还没建，读到 `none` 是常态，
    // 不能拿首帧判红（窗口 `rat95-mirror-20261106` 就是这么被自己的量具判错的：
    // `mirrorFirst=none`、`mirrorLast=150>141`、`changed=True`，产品其实一直是对的）。
    private bool ratClientMechMirrorSeen;
    private readonly List<string> ratClientMechMirrorSteps = new List<string>();
    // #95「战斗」：两端部件 spriteId 去重序列（0xAD 只传 spriteId，剪辑名不跨端）。
    private readonly List<string> ratMechPartIds = new List<string>();
    private string ratMechPartLastIds = "-";
    private readonly List<string> ratClientMechIds = new List<string>();
    private string ratClientMechIdsLast = "-";
    // #95 N4 客机侧死亡重放：产品在复制体上播 `death` 剪辑，播完由退休台账收尾。
    // 读 `aiAnimator`（重放走的就是它），不是 `spriteAnimator`（复制体上被产品关掉）。
    private string ratClientMechDeathClip = "-";
    private int ratClientMechDeathFrame = -1;
    private readonly List<string> ratClientMechDeathClips = new List<string>();
    private string ratClientMechDeathProbe = "-";
    private int ratClientMechDeathProbes;
    // #95 N1 客机侧：产品 0xB8 灯光流是否把这次变暗带过来（只读本端状态）。
    private bool ratClientDarkSeen;
    private float ratClientLightMultiplierMin = -1f;
    // #95 N5 客机侧退场：与主机三个字段对称。暗房态由玩家所在房间读（机甲死后那具已没了）。
    private int ratClientDarkEndFrame = -1;
    private float ratClientAmbientMin = -1f, ratClientAmbientAfterEnd = -1f;

    // input commit (native API, same shape as tests/FourPlayerFoyerInteractionScenario.cs:57-117)
    private static OneAxisInputControl ratAdvanceControl;
    private static bool ratAdvanceArmed, ratAdvanceRelease;
    private static int ratAdvanceFrame = -1, ratAdvanceCommits;
    private static bool ratInputHooked;

    // ---------------------------------------------------------------- input hook
    private static void RatCommitInput(ulong tick, float deltaTime)
    {
        if (ratAdvanceControl == null) return;
        // OneAxisInputControl publishes WasPressed only on a false->true edge, and the rat intro waits for
        // WasAdvanceDialoguePressed once per line, so every committed press is followed by a release.
        if (ratAdvanceRelease)
        {
            ratAdvanceControl.CommitWithState(false, tick, deltaTime);
            ratAdvanceRelease = false;
            return;
        }
        if (!ratAdvanceArmed || Time.frameCount < ratAdvanceFrame) return;
        ratAdvanceControl.CommitWithState(true, tick, deltaTime);
        ratAdvanceArmed = false;
        ratAdvanceRelease = true;
        ratAdvanceCommits++;
    }

    private void RatHookInput()
    {
        ratAdvanceControl = null;
        ratAdvanceArmed = false;
        ratAdvanceRelease = false;
        ratAdvanceFrame = -1;
        ratAdvanceCommits = 0;
        if (ratInputHooked) InputManager.OnUpdate -= RatCommitInput;
        InputManager.OnUpdate += RatCommitInput;
        ratInputHooked = true;
        try
        {
            BraveInput input = BraveInput.GetInstanceForPlayer(0);
            if (input != null && input.ActiveActions != null) ratAdvanceControl = input.ActiveActions.MenuSelectAction;
        }
        catch (Exception error) { ratProblem = "native advance input was unavailable: " + error.Message; }
    }

    private void RatUnhookInput()
    {
        if (ratInputHooked) InputManager.OnUpdate -= RatCommitInput;
        ratInputHooked = false;
        ratAdvanceArmed = false;
        ratAdvanceRelease = false;
    }

    private void RatRequestAdvance()
    {
        if (ratAdvanceControl == null) return;
        ratAdvanceArmed = true;
        ratAdvanceFrame = Time.frameCount + 1;
    }

    // ---------------------------------------------------------------- discovery
    private static T RatComponent<T>(GameObject root) where T : Component
    {
        if (root == null) return null;
        T found = root.GetComponent<T>();
        if (found == null) found = root.GetComponentInChildren<T>(true);
        return found;
    }

    private bool RatDiscover(out string problem)
    {
        problem = null;
        ratScanned = 0; ratMatches = 0;
        ratTemplateActor = null; ratTemplate = null; ratPrefabActor = null;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            ratScanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) { ratRejectNoPrefab++; continue; }
            AIActorDummy dummy = prefab as AIActorDummy;
            GameObject real = dummy == null ? prefab.gameObject : dummy.realPrefab;
            if (real == null) { ratRejectNoPrefab++; continue; }
            ResourcefulRatController controller = RatComponent<ResourcefulRatController>(real);
            ResourcefulRatIntroDoer intro = RatComponent<ResourcefulRatIntroDoer>(real);
            GenericIntroDoer generic = RatComponent<GenericIntroDoer>(real);
            ResourcefulRatDeathController death = RatComponent<ResourcefulRatDeathController>(real);
            if (controller == null || intro == null || generic == null || death == null)
            { ratRejectComponents++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (ratScan.Count < RatScanRowsCap)
                ratScan.Add("entry=" + entry.name + " prefab=" + real.name + " guid=" + prefab.EnemyGuid
                    + " dummy=" + (dummy != null)
                    + " components=controller+intro+generic+death");
        }
        ratMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase entry carries ResourcefulRatController + ResourcefulRatIntroDoer +"
                + " GenericIntroDoer + ResourcefulRatDeathController (scanned=" + ratScanned + ").";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b)
        { return String.CompareOrdinal(a.Key, b.Key); });
        for (int i = 1; i < candidates.Count; i++) ratRejectDuplicate++;
        ratTemplateActor = candidates[0].Value;
        ratEntryName = ratTemplateActor.name;
        AIActorDummy chosenDummy = ratTemplateActor as AIActorDummy;
        ratTemplate = chosenDummy == null ? ratTemplateActor.gameObject : chosenDummy.realPrefab;
        if (ratTemplate == null) { problem = "the discovered rat entry has no template GameObject."; return false; }
        ratPrefabName = ratTemplate.name;
        ratGuid = ratTemplateActor.EnemyGuid;
        ratPrefabActor = ratTemplate.GetComponent<AIActor>();
        return true;
    }

    private bool RatDiscoverMech(out string problem)
    {
        problem = null;
        ratMechScanned = 0; ratMechMatches = 0; ratMechReject = 0;
        ratMechPrefab = null;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            ratMechScanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) { ratMechReject++; continue; }
            GameObject candidate = prefab.gameObject;
            AIActor actor = prefab;
            AIActorDummy dummy = prefab as AIActorDummy;
            if (dummy != null)
            {
                if (dummy.realPrefab == null) { ratMechReject++; continue; }
                candidate = dummy.realPrefab;
                actor = dummy.realPrefab.GetComponent<AIActor>();
                if (actor == null) actor = dummy.realPrefab.GetComponentInChildren<AIActor>(true);
            }
            if (actor == null) { ratMechReject++; continue; }
            if (RatComponent<MetalGearRatIntroDoer>(candidate) == null
                || RatComponent<MetalGearRatController>(candidate) == null
                || RatComponent<GenericIntroDoer>(candidate) == null)
            { ratMechReject++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, actor));
        }
        ratMechMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carries MetalGearRatIntroDoer + MetalGearRatController +"
                + " GenericIntroDoer (scanned=" + ratMechScanned + ").";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b)
        { return String.CompareOrdinal(a.Key, b.Key); });
        ratMechEntryName = candidates[0].Key;
        ratMechPrefab = candidates[0].Value;
        ratMechGuid = ratMechPrefab.EnemyGuid;
        return true;
    }

    // ---------------------------------------------------------------- spawn
    private bool RatSpawn(PlayerController player, RoomHandler room, out string problem)
    {
        problem = null;
        if (ratTemplate == null)
        { problem = "the discovered rat entry has no template GameObject."; return false; }
        try
        {
            Vector2 point = room.area.UnitCenter + new Vector2(0f, 1.5f);
            IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
            ratRoot = DungeonPlaceableUtility.InstantiateDungeonPlaceable(ratTemplate, room,
                cell - room.area.basePosition, false);
            if (ratRoot == null) { problem = "the original rat prefab could not be placed in the arena."; return false; }
            if (!ratRoot.activeSelf) ratRoot.SetActive(true);
            ratActor = ratRoot.GetComponent<AIActor>();
            if (ratActor == null) ratActor = ratRoot.GetComponentInChildren<AIActor>(true);
            if (ratActor == null) { problem = "the placed rat root has no AIActor."; return false; }
            ratControllerComponent = RatComponent<ResourcefulRatController>(ratActor.gameObject);
            ratIntro = RatComponent<ResourcefulRatIntroDoer>(ratActor.gameObject);
            ratGeneric = RatComponent<GenericIntroDoer>(ratActor.gameObject);
            ratDeath = RatComponent<ResourcefulRatDeathController>(ratActor.gameObject);
            if (ratControllerComponent == null || ratIntro == null || ratGeneric == null || ratDeath == null)
            { problem = "the placed rat actor lost one of controller/intro/generic/death."; return false; }
            RoomHandler genericRoom = null;
            try { genericRoom = Member<RoomHandler>(ratGeneric, "m_room"); }
            catch (Exception) { }
            if (!ReferenceEquals(genericRoom, room)) { ratGeneric.ConfigureOnPlacement(room); ratConfigured = true; }
            if (!ReferenceEquals(ratActor.ParentRoom, room)) ratActor.ConfigureOnPlacement(room);
            try { ratActor.specRigidbody.Initialize(); ratRigidbodyInit = true; }
            catch (Exception error) { Log("RAT rigidbody init failed: " + error.Message); }
            if (ratActor.behaviorSpeculator != null) ratActor.behaviorSpeculator.enabled = false;
            if (ratActor.aiShooter != null) ratActor.aiShooter.enabled = false;
            ratActor.PlayerTarget = player;
            ratSpawned = true;
        }
        catch (Exception error)
        { problem = "placing the original rat prefab threw: " + error; return false; }
        return true;
    }

    private bool RatSpawnMech(PlayerController player, RoomHandler room, out string problem)
    {
        problem = null;
        if (!RatDiscoverMech(out problem)) return false;
        try
        {
            Vector2 point = room.area.UnitCenter + new Vector2(0f, -6f);
            ratMechActor = AIActor.Spawn(ratMechPrefab, point, room, false,
                AIActor.AwakenAnimationType.Default, false);
            if (ratMechActor == null) { problem = "the metal gear rat actor could not be spawned."; return false; }
            ratMechRoot = ratMechActor.gameObject;
            ratMechIntro = RatComponent<MetalGearRatIntroDoer>(ratMechActor.gameObject);
            ratMechGeneric = RatComponent<GenericIntroDoer>(ratMechActor.gameObject);
            if (ratMechIntro == null || ratMechGeneric == null)
            { problem = "the spawned metal gear rat has no intro/generic doer."; return false; }
            if (ratMechActor.behaviorSpeculator != null) ratMechActor.behaviorSpeculator.enabled = false;
            if (ratMechActor.aiShooter != null) ratMechActor.aiShooter.enabled = false;
            ratMechActor.State = AIActor.ActorState.Normal;
            ratMechActor.IsGone = false;
            ratMechActor.PlayerTarget = player;
            ratMechSpawned = true;
        }
        catch (Exception error)
        { problem = "spawning the metal gear rat actor threw: " + error; return false; }
        return true;
    }

    private tk2dSpriteAnimator RatBorrowedAnimator()
    {
        try
        {
            if (ratActor != null && ratActor.aiAnimator != null && ratActor.aiAnimator.spriteAnimator != null)
                return ratActor.aiAnimator.spriteAnimator;
            if (ratActor != null) return ratActor.GetComponentInChildren<tk2dSpriteAnimator>(true);
        }
        catch (Exception) { }
        return null;
    }

    // arena 没有原生 ResourcefulRatBossRoomController（它挂在鼠王房 prefab 上）；夹具补一个同类型组件，
    // grateAnimator 借用鼠王自己的 animator（真动画库没有 rat_grate clip，只记录 clipPresent=false）。
    private bool RatAttachRoomController(out string problem)
    {
        problem = null;
        if (ratRoomController != null) return true;
        try
        {
            if (ratRoom == null || ratActor == null || ratActor.ParentRoom == null)
            { problem = "the rat room/actor is unavailable before the room controller."; return false; }
            GameObject go = new GameObject("EtgmRatBossRoomController");
            go.transform.position = ratRoom.area.UnitCenter;
            ratRoomController = go.AddComponent<ResourcefulRatBossRoomController>();
            ratRoomController.grateAnimator = RatBorrowedAnimator();
            ratRoomControllerAttached = true;
        }
        catch (Exception error)
        { problem = "attaching ResourcefulRatBossRoomController threw: " + error; return false; }
        return true;
    }

    // #95 N3：`MetalGearRatDeathController.OnDeathCR` 的 `:105` 用
    // `Object.FindObjectOfType<MetalGearRatRoomController>()` 且**不判空**，紧跟着 `:107`
    // 就调它的 `TransformToDestroyedRoom()`。原生里这具组件属于机甲房实例；arena 里没有，
    // 所以这里补一具裸组件复现「机甲房里死」的前置条件——与 `ratRoomController` 的既有挂法同源。
    private MetalGearRatRoomController ratMechRoomController;

    private bool RatAttachMechRoomController(out string problem)
    {
        problem = null;
        if (ratMechRoomController != null) return true;
        if (ratMechActor == null || ratMechActor.ParentRoom == null)
        { problem = "the mech actor and its room are required before the room controller."; return false; }
        try
        {
            GameObject go = new GameObject("EtgmMetalGearRatRoomController");
            go.transform.position = ratMechActor.ParentRoom.area.UnitCenter;
            ratMechRoomController = go.AddComponent<MetalGearRatRoomController>();
            // 两个序列化槽位在原生里是房间实例上的预制体对象；裸组件时为 null，
            // `Start` 的协程一调 `EnablePitfalls(false)` 就 `floorCover.SetActive` 空引用
            // （窗口 rat-n3-punchout 实测：MetalGearRatRoomController.EnablePitfalls NRE）。
            // 这里补两个空壳，只为让原生那条协程跑得下去；不是伪造房间内容。
            ratMechRoomController.floorCover = new GameObject("EtgmMechFloorCover");
            ratMechRoomController.brokenMetalGear = new GameObject("EtgmMechBroken");
            ratMechRoomController.floorCover.SetActive(true);
            ratMechRoomController.brokenMetalGear.SetActive(false);
            return true;
        }
        catch (Exception error)
        { problem = "attaching MetalGearRatRoomController threw: " + error; return false; }
    }

    // ---------------------------------------------------------------- per-frame observation
    private void ObserveBossPresentationRatFrame()    {
        if (!ratRunning) return;
        if (ratFrameDeltas.Count < RatFrameDeltaCap) ratFrameDeltas.Add(Time.unscaledDeltaTime);
        else ratFrameDeltasDropped++;
        try
        {
            if (role == "A") RatObserveAuthority();
            else RatObserveClient();
        }
        catch (Exception error)
        {
            if (ratProblem == null) ratProblem = "frame observation threw: " + error;
        }
    }

    private void RatObserveAuthority()
    {
        // intro phase
        if (ratGeneric != null)
        {
            int phase = -1;
            try { phase = Convert.ToInt32(RatGenericPhaseField.GetValue(ratGeneric), CultureInfo.InvariantCulture); }
            catch (Exception) { }
            if (phase >= 0 && phase <= 5) ratPhasesSeen.Add(phase);
            else if (phase > 5) { ratPhasesSeen.Add(5); ratUnknownPhases++; }
            bool running = false;
            try { running = Convert.ToBoolean(RatGenericRunningField.GetValue(ratGeneric), CultureInfo.InvariantCulture); }
            catch (Exception) { }
            if (running && ratIntroBeginFrame < 0) ratIntroBeginFrame = Time.frameCount;
        }
        if (ratIntro != null)
        {
            bool finished = false;
            try { finished = ratIntro.IsIntroFinished; }
            catch (Exception) { }
            if (finished && ratIntroBeginFrame >= 0 && ratIntroEndFrame < 0) ratIntroEndFrame = Time.frameCount;
        }
        // dialogue textboxes (host)
        RatSampleTextboxes();
        // native clip + mouth evidence
        string clip = RatClipName(ratActor);
        if (clip != "-" && !String.Equals(clip, ratLastClip, StringComparison.Ordinal))
        {
            ratLastClip = clip;
            RatRecordClip("host", clip);
        }
        if (ratTextBoxCount > 0)
        {
            ratTextBoxFrames++;
            if (!ratMouthClips.Contains(clip) && clip != "-" && ratMouthClips.Count < 8) ratMouthClips.Add(clip);
        }
        // death / burrow
        if (ratActor != null && ratActor.healthHaver != null && ratActor.healthHaver.IsDead && !ratDeathObserved)
        {
            ratDeathObserved = true;
            if (ratDeathFrame < 0) ratDeathFrame = Time.frameCount;
        }
        if (ratDeath != null && !ratDeathDispatched)
        {
            HealthHaver health = ratActor == null ? null : ratActor.healthHaver;
            if (health != null && health.IsDead) ratDeathDispatched = true;
        }
        if (ratActor == null && ratSpawned && ratActorGoneFrame < 0) ratActorGoneFrame = Time.frameCount;
        BossKillCam cam = null;
        try { cam = UnityEngine.Object.FindObjectOfType<BossKillCam>(); }
        catch (Exception) { }
        if (cam != null)
        {
            ratKillCamSeen = true;
            float countdown = -1f;
            try { countdown = Member<float>(cam, "m_phaseCountdown"); }
            catch (Exception) { }
            // The staged cam starts at its default 0; keep the largest observed value so the receipt
            // shows what the native SetPhaseCountdown(0.5) wrote instead of the initial zero.
            if (countdown >= 0f && countdown > ratKillCamCountdown)
                ratKillCamCountdown = countdown;
            if (countdown > 0f && countdown <= 0.75f) ratKillCamCountdownSeen = true;
        }
        // mech transition
        if (ratMechActor != null)
        {
            if (ratMechGeneric != null)
            {
                int phase = -1;
                try { phase = Convert.ToInt32(RatGenericPhaseField.GetValue(ratMechGeneric), CultureInfo.InvariantCulture); }
                catch (Exception) { }
                if (phase > ratMechIntroPhaseSeen) ratMechIntroPhaseSeen = phase;
                bool running = false;
                try { running = Convert.ToBoolean(RatGenericRunningField.GetValue(ratMechGeneric), CultureInfo.InvariantCulture); }
                catch (Exception) { }
                if (running) ratMechIntroTriggered = true;
            }
            if (ratMechIntro != null)
            {
                try
                {
                    if (Member<bool>(ratMechIntro, "m_initialized")) ratMechInitSeen = true;
                    if (Member<bool>(ratMechIntro, "m_musicStarted")) ratMechMusicSeen = true;
                }
                catch (Exception) { }
            }
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            if (camera != null && ratMechCallbackCalled)
            {
                // DoMetalGearPitfall drives SetZoomScaleImmediate(0.66f), i.e. CurrentZoomScale (not the
                // manual OverrideZoomScale field), so the sampled value must come from the current scale.
                float zoom = camera.CurrentZoomScale;
                if (zoom > ratMechZoomMax) ratMechZoomMax = zoom;
                if (ratMechZoomAtCallback < 0f && zoom > 0.5f && zoom < 0.8f) ratMechZoomAtCallback = zoom;
                if (camera.LockToRoom) ratMechCameraLocked = true;
            }
            if (ratPlayer != null && ratPlayer.IsInputOverridden && ratMechCallbackCalled)
                ratMechInputOverrideSeen = true;
            // spinfall 的判据**不是** `IsFalling`：`DoMetalGearPitfall` 调的是
            // `PlayerController.DoSpinfallSpawn(3f)`（decompiled/ResourcefulRatBossRoomController.cs:149），
            // 而 `HandleSpinfallSpawn`（PlayerController.cs:5743-5788）全程不碰 `m_isFalling`
            // ——它设的是 `m_handlingQueuedAnimation`（:5758 置真、:5784 置假）并播
            // `spinfall`/`spinfall_armorless`。用 `IsFalling` 当判据永远是 false，
            // 会把一次**已经播了 spinfall** 的链报成 FAIL_NATIVE（窗口 `rat-mech-native-a` 实测：
            // cameraLocked/zoom/Init/intro 四项全 True，唯独 `inputOverride && spinfall` 判红）。
            if (ratPlayer != null && ratMechCallbackCalled
                && (RatSpinfallRunning(ratPlayer) || RatPlayerClip(ratPlayer) == "spinfall"
                    || RatPlayerClip(ratPlayer) == "spinfall_armorless"))
                ratMechSpinfallSeen = true;
            // #95 N2：两具部件各自的动画器（与客机同一对读数）。
            string parts = RatMechPartRow(ratMechActor);
            ratMechPartSamples++;
            if (ratMechPartFirst == "-") ratMechPartFirst = parts;
            else if (!String.Equals(parts, ratMechPartLast, StringComparison.Ordinal))
                ratMechPartChanged = true;
            ratMechPartLast = parts;
            int split = parts.IndexOf('>');
            if (split > 0 && parts.Substring(0, split) != parts.Substring(split + 1))
                ratMechPartDiffer = true;
            // #95「战斗」：主机两具部件的 spriteId 去重序列，供与客机镜像件跨端比对。
            // 0xAD 每帧发原件 spriteId，客机 SetSprite 画同一对值 ⇒ 两端的 id 序列应当逐项相同。
            // 只记 spriteId（`RatMechPartSpriteIds`），不记剪辑名——0xAD 不传剪辑。
            string ids = RatMechPartSpriteIds(ratMechActor);
            if (!String.Equals(ids, ratMechPartLastIds, StringComparison.Ordinal)
                && ratMechPartIds.Count < 32)
            {
                ratMechPartIds.Add(ids);
                ratMechPartLastIds = ids;
                BossFixtureLogBoth("MECH-PARTIDS host " + ids);
            }
            RatSampleMechIntroDummies();
        }
        // 必须在 `ratMechActor != null` 块**之外**：机甲一死 `ratMechActor` 就变 null，
        // 而 Punchout 正是它死之后才出现的（窗口 rat-n3-punchout-b/-c 两次实测 `samples=1`，
        // 都只采到它出生的那一帧）。
        RatSamplePunchout();
    }

    // `m_handlingQueuedAnimation` 是 protected（PlayerController.cs:386），反射只读。
    private static bool RatSpinfallRunning(PlayerController player)
    {
        try
        {
            return Convert.ToBoolean(RatQueuedAnimationField.GetValue(player), CultureInfo.InvariantCulture);
        }
        catch (Exception) { return false; }
    }

    private static string RatPlayerClip(PlayerController player)
    {
        try
        {
            return player.spriteAnimator != null && player.spriteAnimator.CurrentClip != null
                ? player.spriteAnimator.CurrentClip.name : "-";
        }
        catch (Exception) { return "-"; }
    }

    // #95 N2 量具：机甲臂/炮口是**独立装配**的 AIActor 子树，不是根身精灵的一部分
    // （`MetalGearRatController.cs:8-28` 的 `MetalGearPart { AIAnimator, PixelCollider, AutoAimer }`）：
    //   TailGun — 自己的 `idle_tailgun` / `tailgun_fire` 等剪辑；
    //   Radome  — 挂在 TailGun 下的第二具，`idle_radome` / `missile_in` 等剪辑；
    //   两者 `BodyPartController` 各自 RegisterBodySprite，受击闪白独立。
    // 判装配身份要读**部件自己**的动画器与它序列化的炮口/死亡碰撞体号，根身的 clip 相同不代表部件在动。
    private string RatMechPartRow(AIActor actor)
    {
        MetalGearRatController controller = actor == null ? null
            : RatComponent<MetalGearRatController>(actor.gameObject);
        if (controller == null) return "no-controller";
        return RatMechPartClip(controller.Tailgun) + ">" + RatMechPartClip(controller.Radome);
    }

    // #95「战斗」：两具部件的 spriteId（不含剪辑名/朝向位）。0xAD 只传 spriteId，
    // 所以跨端比对只能用这个。`-` 表示该部件不可用。
    private static string RatMechPartSpriteIds(AIActor actor)
    {
        MetalGearRatController controller = actor == null ? null
            : RatComponent<MetalGearRatController>(actor.gameObject);
        if (controller == null) return "-";
        return RatMechPartSpriteId(controller.Tailgun) + ">" + RatMechPartSpriteId(controller.Radome);
    }

    private static string RatMechPartSpriteId(MetalGearRatController.MetalGearPart part)
    {
        if (part == null || part.AIAnimator == null || part.AIAnimator.sprite == null) return "-";
        return part.AIAnimator.sprite.spriteId.ToString(CultureInfo.InvariantCulture);
    }

    private static string RatMechPartClip(MetalGearRatController.MetalGearPart part)
    {
        if (part == null || part.AIAnimator == null || part.AIAnimator.spriteAnimator == null) return "-";
        tk2dSpriteAnimator animator = part.AIAnimator.spriteAnimator;
        tk2dBaseSprite sprite = part.AIAnimator.sprite;
        return (animator.CurrentClip != null ? animator.CurrentClip.name : "-")
            + "#" + (sprite != null ? sprite.spriteId : -1)
            + "#" + (part.AutoAimer != null && part.AutoAimer.enabled ? 1 : 0);
    }

    // #95 N2 客机侧：0xAD 不传剪辑名，客机上那两具由产品镜像件驱动，所以要读
    // `part.sprite`（产品自建的镜像件），**不能读 `part.AIAnimator.sprite`**——那是复制体
    // prefab 上被产品关掉的原件，帧号永远停在初始值（#93 N4 在同一处栽过：
    // `issue93-children-gauges-20261106.md` §二 第 4 条）。产品把镜像件按
    // `$etgm-metal-gear-rat/tailgun/`、`$etgm-metal-gear-rat/radome/` 两个路径登记。
    private string RatMechMirrorRow(AIActor actor)
    {
        if (actor == null) return "no-actor";
        System.Collections.IDictionary table = RatMirrorParts(actor);
        if (table == null) return "none";
        string tailgun = "-", radome = "-";
        foreach (System.Collections.DictionaryEntry entry in table)
        {
            object value = entry.Value;
            if (value == null) continue;
            string path = Member<string>(value, "path");
            tk2dBaseSprite drawn = Member<tk2dBaseSprite>(value, "sprite");
            if (path == null || drawn == null) continue;
            if (path == "$etgm-metal-gear-rat/tailgun/") tailgun = drawn.spriteId.ToString(CultureInfo.InvariantCulture);
            else if (path == "$etgm-metal-gear-rat/radome/") radome = drawn.spriteId.ToString(CultureInfo.InvariantCulture);
        }
        return tailgun + ">" + radome;
    }

    // 产品的 0xAD 镜像表：`Dictionary<int, BossChildren>`，每个 `BossChildren.parts` 是
    // `Dictionary<uint, BossChildView>`。这里只读，不建表、不驱动。
    private System.Collections.IDictionary RatMirrorParts(AIActor actor)
    {
        try
        {
            System.Collections.IDictionary children = Field<System.Collections.IDictionary>("bossChildren");
            if (children == null) return null;
            foreach (System.Collections.DictionaryEntry entry in children)
            {
                object value = entry.Value;
                if (value == null || !ReferenceEquals(Member<AIActor>(value, "actor"), actor)) continue;
                return Member<System.Collections.IDictionary>(value, "parts");
            }
        }
        catch (Exception) { }
        return null;
    }

    // #95 N1 量具：`Init()` 直接调 `ParentRoom.BecomeTerrifyingDarkRoom(0f, 0.1f, 1f, "Play_Empty_Event_01")`
    // （`MetalGearRatIntroDoer.cs:51`），**不经过房间原型事件表** —— 普查按「事件表只有 SEAL/UNSEAL」
    // 把灯光/屏幕 18 格统一判 N 时漏了脚本直调这条路径。这里读那次调用的结果，以及 `:58` 点亮、
    // `:109-110` 关闭的两具入场替身。只读，不驱动任何东西。
    private void RatSampleMechIntroDummies()
    {
        if (ratMechActor == null) return;
        ratMechDummySamples++;
        RoomHandler room = ratMechActor.ParentRoom;
        if (room != null)
        {
            if (room.IsDarkAndTerrifying) ratMechDarkSeen = true;
            float ambient = RenderSettings.ambientIntensity;
            float min = float.MaxValue;
            try { if (Pixelator.HasInstance) min = Pixelator.Instance.pointLightMultiplier; }
            catch (Exception) { min = float.MaxValue; }
            if (ratMechAmbientLit < 0f) ratMechAmbientLit = ambient;
            if (room.IsDarkAndTerrifying)
            {
                ratMechAmbientDark = ambient;
                if (min != float.MaxValue && (ratMechLightMultiplierMin < 0f || min < ratMechLightMultiplierMin))
                    ratMechLightMultiplierMin = min;
            }
        }
        Transform dummy = ratMechActor.transform.Find("intro dummy");
        Transform lights = ratMechActor.transform.Find("intro dummy lights");
        bool dummyOn = dummy != null && dummy.gameObject.activeInHierarchy;
        bool lightsOn = lights != null && lights.gameObject.activeInHierarchy;
        if (dummyOn) ratMechIntroDummySeen = true;
        if (lightsOn) ratMechIntroLightsSeen = true;
        if (dummyOn || lightsOn)
        {
            tk2dSpriteAnimator animator = lights != null ? lights.GetComponent<tk2dSpriteAnimator>() : null;
            string clip = animator != null && animator.CurrentClip != null ? animator.CurrentClip.name : "-";
            string row = "dummy=" + (dummyOn ? 1 : 0) + " lights=" + (lightsOn ? 1 : 0) + " clip=" + clip;
            if (!String.Equals(row, ratMechDummyRow, StringComparison.Ordinal)) ratMechDummyRow = row;
        }
        // #95 N1 退场半格：变暗之后又变亮 ⇒ `EndIntro` 的 `EndTerrifyingDarkRoom` 跑过。
        // 只在「已经变暗过」之后才认，避免把从未变暗时的默认亮度读成退场。
        if (ratMechDarkSeen && !ratMechDarkEnded && room != null && !room.IsDarkAndTerrifying)
        {
            ratMechDarkEnded = true;
            ratMechDarkEndFrame = Time.frameCount;
            ratMechAmbientAfterEnd = RenderSettings.ambientIntensity;
        }
        // `EndTerrifyingDarkRoom(1f, …)`（`RoomHandler.cs`）是**1 秒渐变**，不是瞬间复位：
        // 上面那一行只读到渐变起点。这里继续跟到它稳定，回答「环境光是否完全恢复」。
        // 用 `Time.realtimeSinceStartup` 而不是帧数——探针的帧率不保证 60。
        if (ratMechDarkEnded && ratMechAmbientSettled < 0f)
        {
            if (RenderSettings.ambientIntensity > ratMechAmbientPeak)
                ratMechAmbientPeak = RenderSettings.ambientIntensity;
            if (ratMechAmbientPeak >= 0f && ratMechDarkEndAt < 0f)
                ratMechDarkEndAt = Time.realtimeSinceStartup;
            if (ratMechDarkEndAt >= 0f && Time.realtimeSinceStartup - ratMechDarkEndAt >= 1.2f)
                ratMechAmbientSettled = ratMechAmbientPeak;
        }
    }

    // #95 N3：机甲死亡后由 `MetalGearRatDeathController.OnDeathCR`（`:113-114`）实例化并 Init 的
    // PunchoutMinigame。判据读的是**那六个场景对象各自的活跃状态**，不是「有 PunchoutController」：
    // 只报类型存在的话，任何残留/prefab 引用都能让它为真。
    private void RatSamplePunchout()
    {
        if (ratPunchout == null)
        {
            try { ratPunchout = UnityEngine.Object.FindObjectOfType<PunchoutController>(); }
            catch (Exception) { return; }
            if (ratPunchout == null) return;
            ratPunchoutSpawned = true;
            ratPunchoutFrame = Time.frameCount;
        }
        if (ratPunchout == null) { ratPunchoutTeardown = true; return; }
        ratPunchoutSamples++;
        Transform root = ratPunchout.transform;
        bool player = ActiveChild(root, "player");
        bool coop = ActiveChild(root, "coop player");
        bool rat = ActiveChild(root, "rat");
        bool arena = ActiveChild(root, "arena");
        bool ui = ActiveChild(root, "ui root");
        bool timer = ActiveChild(root, "timer");
        ratPunchoutParts = "player=" + (player ? 1 : 0) + " coop=" + (coop ? 1 : 0)
            + " rat=" + (rat ? 1 : 0) + " arena=" + (arena ? 1 : 0)
            + " ui=" + (ui ? 1 : 0) + " timer=" + (timer ? 1 : 0);
        try
        {
            if (ratPunchout.Opponent != null && ratPunchout.Opponent.state != null)
                ratPunchoutState = ratPunchout.Opponent.state.GetType().Name;
        }
        catch (Exception) { }
        try
        {
            CameraController camera = GameManager.Instance != null ? GameManager.Instance.MainCameraController : null;
            if (camera != null)
            {
                if (camera.CurrentZoomScale > ratPunchoutZoom) ratPunchoutZoom = camera.CurrentZoomScale;
                if (camera.LockToRoom) ratPunchoutCamera = true;
            }
        }
        catch (Exception) { }
        // `Init()` 把 `m_isInitialized` 置 true（:209）；输入覆盖是 "punchout" 这个 key（:495）。
        try
        {
            if (Member<bool>(ratPunchout, "m_isInitialized"))
            {
                if (!ratPunchoutInited) ratPunchoutInitFrame = Time.frameCount;
                ratPunchoutInited = true;
            }
        }
        catch (Exception) { }
        if (ratPlayer != null)
        {
            if (PlayerHasOverride("punchout")) ratPunchoutInput = true;
            if (ratPunchoutLoseRequested && !PlayerHasOverride("punchout")) ratPunchoutInputReleased = true;
        }
        // #96 N5：`TeardownPunchout` 把 `LockToRoom` 关掉并 `SetZoomScaleImmediate(1f)`
        // （`PunchoutController.cs:545-548`）。只有在曾经锁过之后才认，避免把从未接管时的默认值读成归还。
        if (ratPunchoutCamera && !ratPunchoutCameraReleased)
        {
            try
            {
                CameraController camera = GameManager.Instance != null ? GameManager.Instance.MainCameraController : null;
                if (camera != null && !camera.LockToRoom)
                {
                    ratPunchoutCameraReleased = true;
                    ratPunchoutZoomAfter = camera.CurrentZoomScale;
                }
            }
            catch (Exception) { }
        }
    }

    private static bool ActiveChild(Transform root, string name)
    {
        Transform child = root.Find(name);
        return child != null && child.gameObject.activeInHierarchy;
    }

    private bool PlayerHasOverride(string key)
    {
        try
        {
            object overridable = Member<object>(ratPlayer, "m_disableInput");
            if (overridable == null) return false;
            MethodInfo method = overridable.GetType().GetMethod("HasOverride",
                BindingFlags.Public | BindingFlags.Instance);
            return method != null && Convert.ToBoolean(method.Invoke(overridable, new object[] { key }),
                CultureInfo.InvariantCulture);
        }
        catch (Exception) { return false; }
    }

    private void RatObserveClient()
    {
        // client textbox: expected 0 — recorded as product-gap evidence, never a pass
        int count = -1;
        try { count = TextBoxManager.ExtantTextBoxCount; }
        catch (Exception) { }
        if (count >= 0)
        {
            if (ratClientTextboxPositiveControlArmed)
            {
                // Fixture positive control: the synthetic box below is not product behaviour and must not
                // pollute the product-gap evidence (client textboxMax=0 expected).
                if (count > ratClientTextboxPositiveControlMax) ratClientTextboxPositiveControlMax = count;
                if (count > 0) ratClientTextboxPositiveControlSeen = true;
            }
            else
            {
                ratClientTextBoxSamples++;
                if (count > ratClientTextboxMax) ratClientTextboxMax = count;
            }
        }
        try { if (Field<bool>("clientBossIntro")) ratClientBossIntroSeen = true; }
        catch (Exception) { }
        IDictionary states = null;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { }
        if (states == null) return;
        foreach (DictionaryEntry entry in states)
        {
            object state = entry.Value;
            AIActor actor = null;
            string guid = "-";
            try { actor = Member<AIActor>(state, "actor"); }
            catch (Exception) { }
            try { guid = Convert.ToString(Member<object>(state, "guid"), CultureInfo.InvariantCulture); }
            catch (Exception) { }
            if (actor == null || String.IsNullOrEmpty(guid)) continue;
            RatReplicaRow row = null;
            if (String.Equals(guid, ratGuid, StringComparison.Ordinal)) row = ratClientRat;
            else if (String.Equals(guid, ratMechGuid, StringComparison.Ordinal)) row = ratClientMech;
            if (row == null && String.Equals(guid, ratGuid, StringComparison.Ordinal))
            { row = new RatReplicaRow(); ratClientRat = row; ratReplicaRows.Add(ChancebulonObject("role", "client", "kind", "rat", "guid", guid)); }
            else if (row == null && String.Equals(guid, ratMechGuid, StringComparison.Ordinal))
            { row = new RatReplicaRow(); ratClientMech = row; ratReplicaRows.Add(ChancebulonObject("role", "client", "kind", "mech", "guid", guid)); }
            // The product keys its replica by the spawned actor's own EnemyGuid; a dummy prefab's guid can
            // differ from realPrefab's, so a name fallback keeps the client observation honest. "MetalGear"
            // is checked first because it also contains "Rat".
            if (row == null && actor.name != null)
            {
                string replicaName = actor.name;
                bool mechName = replicaName.IndexOf("MetalGear", StringComparison.OrdinalIgnoreCase) >= 0
                    || replicaName.IndexOf("Mech", StringComparison.OrdinalIgnoreCase) >= 0;
                bool ratName = !mechName && replicaName.IndexOf("Rat", StringComparison.OrdinalIgnoreCase) >= 0;
                if (ratName)
                {
                    row = new RatReplicaRow();
                    ratClientRat = row;
                    ratReplicaRows.Add(ChancebulonObject("role", "client", "kind", "rat",
                        "guid", guid, "matchedBy", "name", "name", replicaName));
                }
                else if (mechName)
                {
                    row = new RatReplicaRow();
                    ratClientMech = row;
                    ratReplicaRows.Add(ChancebulonObject("role", "client", "kind", "mech",
                        "guid", guid, "matchedBy", "name", "name", replicaName));
                }
            }
            if (row == null) continue;
            if (row.id < 0) { row.id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture); row.firstSeenFrame = Time.frameCount; }
            row.actor = actor;
            string clip = RatClipName(actor);
            if (String.Equals(row.firstClip, "-", StringComparison.Ordinal)) row.firstClip = clip;
            row.lastClip = clip;
        }
        if (ratClientRat != null && ratClientRat.id >= 0)
        {
            bool tombstoned = false;
            try { tombstoned = Convert.ToBoolean(Call("IsEnemyTombstoned", ratClientRat.id), CultureInfo.InvariantCulture); }
            catch (Exception) { }
            ratClientRat.tombstoned = tombstoned;
            if (ratClientRat.goneFrame < 0 && (tombstoned || ratClientRat.actor == null))
                ratClientRat.goneFrame = Time.frameCount;
        }
        // #95 N4 客机侧死亡重放：产品在复制体上播 `death` 剪辑（`ReplayMechDeathShowRoutine`），
        // 播完由退休台账收尾。读 `aiAnimator`（重放走的就是它），不是 `spriteAnimator`
        // （复制体上被产品关掉，`CurrentClip` 恒停在初始帧）。
        // 采样对象用 `ratClientMech.actor`：它在 `HandleEnemyRemove` 之后**保留**最后一次赋过的引用
        //（那个循环只更新仍在 `enemyStates` 里的项，不会把它置 null），对象本身也还在，
        // 所以重放期间读得到。产品那张 `bossChildrenRetirements` 在这里不适用——它只由
        // `RetainBossChildrenForDeath` 填，而那条要求 `HasStreamedBossDeath`（Dragun 族专用），
        // 机甲走的是 `DeathFlagsBoss` + `ReplayBossDeathShow` 这条。
        if (ratClientMech != null && ratClientMech.id >= 0)
        {
            AIActor retiring = ratClientMech.actor;
            string deathClip = RatAiClipName(retiring);
            // 有界诊断：只在**剪辑名**变化时记一条（不是每帧），否则 40 条会在前 40 帧用光，
            // 死亡段（约 46 秒）永远打不到。窗口 `rat95-death5` 就是这么被自己的上限挡住的。
            if (!String.Equals(deathClip, ratClientMechDeathProbe, StringComparison.Ordinal))
            {
                ratClientMechDeathProbe = deathClip;
                if (ratClientMechDeathProbes < 40)
                {
                    ratClientMechDeathProbes++;
                    BossFixtureLogBoth("MECH-DEATHPROBE clip=" + deathClip
                        + " live=" + (retiring == null ? 0 : 1)
                        + " ai=" + (retiring != null && retiring.aiAnimator != null ? 1 : 0)
                        + " frame=" + Time.frameCount);
                }
            }
            if (!String.Equals(deathClip, "-", StringComparison.Ordinal)
                && !String.Equals(deathClip, ratClientMechDeathClip, StringComparison.Ordinal))
            {
                ratClientMechDeathClips.Add(deathClip);
                ratClientMechDeathClip = deathClip;
                ratClientMechDeathFrame = Time.frameCount;
            }
            // 「已退休」= 产品把那一具销毁了（`RetireBossBody` 里 `Destroy(actor.gameObject)`）。
            // Unity 的假 null 语义在这里正好可用，不需要读产品内部台账。
            if (ratClientMech.goneFrame < 0 && retiring == null && ratClientMechDeathClips.Count > 0)
                ratClientMech.goneFrame = Time.frameCount;
        }
        // #95 N1：客机上同一件事的读数——产品的 0xB8 灯光流到底有没有把这一次变暗带过来。
        // 只读本端 RenderSettings / Pixelator / 房状态，不看主机。
        if (ratClientMech != null && ratClientMech.actor != null)
        {
            ratClientMechPartSamples++;
            string parts = RatMechPartRow(ratClientMech.actor);
            if (ratClientMechPartFirst == "-") ratClientMechPartFirst = parts;
            else if (!String.Equals(parts, ratClientMechPartLast, StringComparison.Ordinal))
                ratClientMechPartChanged = true;
            ratClientMechPartLast = parts;
            int split = parts.IndexOf('>');
            if (split > 0 && parts.Substring(0, split) != parts.Substring(split + 1))
                ratClientMechPartDiffer = true;
            // #95 N2：镜像件那一对（产品按 `$etgm-metal-gear-rat/tailgun|radome/` 登记）。
            // 与上面 `parts` 分开记：`parts` 读的是复制体 prefab 上的原件，产品不驱动它，
            // 两具在客机上恒为初始帧；镜像件才是「客机实际画出来的那一帧」。
            string mirror = RatMechMirrorRow(ratClientMech.actor);
            // #95「战斗」：客机镜像件的 spriteId 序列，与主机原件的序列跨端比对。
            // 用 `part.sprite`（产品自建并逐帧 SetSprite 的那具），不是 `part.source`。
            string mirrorIds = RatMechMirrorSpriteIds(ratClientMech.actor);
            if (!String.Equals(mirrorIds, ratClientMechIdsLast, StringComparison.Ordinal)
                && ratClientMechIds.Count < 32)
            {
                ratClientMechIds.Add(mirrorIds);
                ratClientMechIdsLast = mirrorIds;
                BossFixtureLogBoth("MECH-PARTIDS client " + mirrorIds);
            }
            if (ratClientMechMirrorFirst == "-") ratClientMechMirrorFirst = mirror;
            else if (!String.Equals(mirror, ratClientMechMirrorLast, StringComparison.Ordinal))
                ratClientMechMirrorChanged = true;
            ratClientMechMirrorLast = mirror;
            // 「两具都读到帧号」才算见过。`none`（表未建）与 `->`（只建成一具）都不算。
            if (mirror.IndexOf('>') > 0 && mirror[0] != '-' && mirror[mirror.IndexOf('>') + 1] != '-')
            {
                ratClientMechMirrorSeen = true;
                if (ratClientMechMirrorSteps.Count < 16
                    && (ratClientMechMirrorSteps.Count == 0
                        || !String.Equals(ratClientMechMirrorSteps[ratClientMechMirrorSteps.Count - 1], mirror,
                            StringComparison.Ordinal)))
                    ratClientMechMirrorSteps.Add(mirror);
            }
            RoomHandler room = ratClientMech.actor.ParentRoom;
            if (room != null && room.IsDarkAndTerrifying) ratClientDarkSeen = true;
            try
            {
                float min = Pixelator.HasInstance ? Pixelator.Instance.pointLightMultiplier : 1f;
                if (ratClientLightMultiplierMin < 0f || min < ratClientLightMultiplierMin)
                    ratClientLightMultiplierMin = min;
            }
            catch (Exception) { }
        }
        // #95 N5 客机侧退场：机甲一死，上面那个块就采不到了（`ratClientMech.actor` 变 null），
        // 而「暗房有没有解除、环境光有没有回亮」恰好发生在**那之后**。所以这里按
        // **玩家所在房间**独立采一遍全周期，与主机 `ratMechDarkSeen/ratMechDarkEnded/
        // ratMechAmbientSettled` 三个字段对称。
        try
        {
            RoomHandler here = GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null
                ? GameManager.Instance.PrimaryPlayer.CurrentRoom : null;
            if (here != null)
            {
                if (here.IsDarkAndTerrifying) ratClientDarkSeen = true;
                else if (ratClientDarkSeen && ratClientDarkEndFrame < 0) ratClientDarkEndFrame = Time.frameCount;
                float ambient = RenderSettings.ambientIntensity;
                if (ratClientAmbientMin < 0f || ambient < ratClientAmbientMin) ratClientAmbientMin = ambient;
                if (ratClientDarkEndFrame >= 0 && (ratClientAmbientAfterEnd < 0f || ambient > ratClientAmbientAfterEnd))
                    ratClientAmbientAfterEnd = ambient;
            }
        }
        catch (Exception) { }
        // #94：死亡重放发生在这一具被移出 `enemyStates` **之后**（`HandleEnemyRemove` 先
        // `enemyStates.Remove(id)` 再 `ReplayBossDeathShow`），上面那个循环只看表内存活项，
        // 拍不到 miss/dodge/pitfall。这里对已经离开表的那具身体继续采样：`actor` 引用是
        // 早先存下的，对象还在就还能读动画器。
        if (ratClientRat != null && ratClientRat.actor != null && ratClientRat.actor.gameObject != null)
        {
            string retiringClip = RatClipName(ratClientRat.actor);
            if (!String.Equals(retiringClip, ratClientRetiringClip, StringComparison.Ordinal))
            {
                ratClientRetiringClip = retiringClip;
                if (ratClientRetiringClips.Count < 32) ratClientRetiringClips.Add(retiringClip);
            }
            if (ratClientRetiringFrame < 0) ratClientRetiringFrame = Time.frameCount;
        }
        else if (ratClientRetiringFrame >= 0 && ratClientRetiringGoneFrame < 0)
        {
            ratClientRetiringGoneFrame = Time.frameCount;
        }
        // Positive control for the client death-show instrument: the replica row recorded a real clip
        // change and/or a removal frame, so the same sampler that reports "no move/dodge/pitfall replay"
        // demonstrably moves on native traffic.
        if (ratClientRat != null && ratClientRat.id >= 0
            && (!String.Equals(ratClientRat.lastClip, "-", StringComparison.Ordinal) || ratClientRat.goneFrame >= 0))
            ratClientReplicaInstrumentMoved = true;
        // client camera / boss frame counts
        CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
        // #95 N3：原生推近镜头是把 `OverrideZoomScale` 往**小**调（MGR 的 `ModifyCamera(true)`
        // 设 0.66，拉远才回 1.0）。原来这里取最大值 `>`，于是 0.66 永远输不过初始的 1.0，
        // 读数恒为 1 —— 那是量具写反了，不是产品没推。这里同时记最小与最大：
        // `zoomMin` 才是「推得最近」，`zoomMax` 保留给「有没有被拉远过」。
        if (camera != null)
        {
            if (ratClientZoomMin < 0f || camera.OverrideZoomScale < ratClientZoomMin)
                ratClientZoomMin = camera.OverrideZoomScale;
            if (camera.OverrideZoomScale > ratClientZoomMax) ratClientZoomMax = camera.OverrideZoomScale;
        }
        int frames = 0;
        try
        {
            IDictionary bossFrames = Field<IDictionary>("bossFrames");
            if (bossFrames != null) frames = bossFrames.Count;
        }
        catch (Exception) { }
        if (frames > ratClientBossFrameMax) ratClientBossFrameMax = frames;
    }

    private static string RatClipName(AIActor actor)
    {
        if (actor == null) return "-";
        try
        {
            tk2dSpriteAnimator animator = actor.spriteAnimator;
            if (animator != null && animator.CurrentClip != null) return animator.CurrentClip.name;
        }
        catch (Exception) { }
        return "-";
    }

    // 客机镜像件的 spriteId 那一对。与 `RatMechMirrorRow` 分开：那个返回 `spriteId`
    // 已够用，这里复用同一张表，只是明确语义（跨端比对用）。
    private string RatMechMirrorSpriteIds(AIActor actor)
    {
        if (actor == null) return "-";
        System.Collections.IDictionary table = RatMirrorParts(actor);
        if (table == null) return "-";
        string tailgun = "-", radome = "-";
        foreach (System.Collections.DictionaryEntry entry in table)
        {
            object value = entry.Value;
            if (value == null) continue;
            string path = Member<string>(value, "path");
            tk2dBaseSprite drawn = Member<tk2dBaseSprite>(value, "sprite");
            if (path == null || drawn == null) continue;
            if (path == "$etgm-metal-gear-rat/tailgun/") tailgun = drawn.spriteId.ToString(CultureInfo.InvariantCulture);
            else if (path == "$etgm-metal-gear-rat/radome/") radome = drawn.spriteId.ToString(CultureInfo.InvariantCulture);
        }
        return tailgun + ">" + radome;
    }

    // 产品的退休重放走 `aiAnimator.PlayUntilCancelled`（`PlayRetiringBossClip`），
    // 而复制体的 `spriteAnimator` 是产品关掉的、`CurrentClip` 恒停在初始帧。
    // 读 `aiAnimator` 才是「产品这次让它播了什么」。
    private static string RatAiClipName(AIActor actor)
    {
        if (actor == null) return "-";
        try
        {
            tk2dSpriteAnimator animator = actor.aiAnimator != null ? actor.aiAnimator.spriteAnimator : null;
            if (animator != null && animator.CurrentClip != null) return animator.CurrentClip.name;
        }
        catch (Exception) { }
        return "-";
    }


    // The native burrow coroutine plays the legacy clip names "move" and "dodge"
    // (decompiled/ResourcefulRatDeathController.cs:37/:51/:59), but the real animator resolves them through
    // its own clip table: this build records "run_left" for the move beat and "dodge_left" for the dodge beat.
    // Contract (sisyphus ruling for #94): the analyzer accepts the alias families below and the fixture
    // keeps the product's real clip names; neither side renames the other.
    private static readonly string[] RatMoveClipAliases = new string[] { "move", "run_", "walk_" };
    private static readonly string[] RatDodgeClipAliases = new string[] { "dodge", "dodge_", "roll_" };
    private static readonly string[] RatPitfallClipAliases = new string[] { "pitfall" };

    private static bool RatClipMatchesFamily(string clip, string[] aliases)
    {
        if (String.IsNullOrEmpty(clip)) return false;
        for (int i = 0; i < aliases.Length; i++)
        {
            string alias = aliases[i];
            if (String.Equals(clip, alias, StringComparison.Ordinal)) return true;
            if (alias.EndsWith("_", StringComparison.Ordinal) && clip.StartsWith(alias, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool RatSequenceHasFamily(List<string> sequence, string[] aliases)
    {
        for (int i = 0; i < sequence.Count; i++)
            if (RatClipMatchesFamily(sequence[i], aliases)) return true;
        return false;
    }

    private static string RatAliasBasis()
    {
        return "move in {move,run_*,walk_*}; dodge in {dodge,dodge_*,roll_*}; pitfall in {pitfall}";
    }

    // Read-only replication of ResourcefulRatIntroDoer.SelectIntroString
    // (decompiled/ResourcefulRatIntroDoer.cs:30-75): it never writes a flag here, it only reports which
    // key the native code would have chosen for the current runtime save.
    private string RatExpectedIntroKey()
    {
        try
        {
            GameStatsManager stats = GameStatsManager.Instance;
            if (stats == null) return "-";
            if (stats.GetFlag(GungeonFlags.BOSSKILLED_RESOURCEFULRAT)) return "#RATFIGHTINTRO_START_POSTVICTORY";
            if (stats.GetFlag(GungeonFlags.HAS_ATTEMPTED_RESOURCEFUL_RAT))
            {
                if (stats.GetFlag(GungeonFlags.RESOURCEFUL_RAT_COMPLETE)
                    && !stats.GetFlag(GungeonFlags.RESOURCEFUL_RAT_INTRO_SIX_ALT))
                    return "#RATFIGHTINTRO_6_NOTES_ATTEMPT_002";
                return "#RATFIGHTINTRO_REPEATED_ATTEMPTS";
            }
            if (stats.GetFlag(GungeonFlags.RESOURCEFUL_RAT_NOTE_06)) return "#RATFIGHTINTRO_6_NOTES_ATTEMPT_001";
            if (stats.GetFlag(GungeonFlags.RESOURCEFUL_RAT_NOTE_05)) return "#RATFIGHTINTRO_5_NOTES";
            if (stats.GetFlag(GungeonFlags.RESOURCEFUL_RAT_NOTE_04)) return "#RATFIGHTINTRO_4_NOTES";
            if (stats.GetFlag(GungeonFlags.RESOURCEFUL_RAT_NOTE_01))
                return "#RATFIGHTINTRO_3_OR_LESS_NOTES_01|#RATFIGHTINTRO_3_OR_LESS_NOTES_02|#RATFIGHTINTRO_3_OR_LESS_NOTES_03";
            return "#RATFIGHTINTRO_FOUND_ZERO_NOTES";
        }
        catch (Exception) { return "-"; }
    }

    // Records what the active language table resolves for every candidate intro key. GetString() returns
    // "STRING_NOT_FOUND" for a key that is entirely absent (decompiled/StringTableManager.cs:299-318), so a
    // "-"/empty resolution means the key exists but its value is empty (blank lines are added as empty
    // strings by the loader, :650-670).
    private void RatDiagnoseIntroStrings()
    {
        ratTextSourceLanguage = "-";
        try { ratTextSourceLanguage = GameManager.Options.CurrentLanguage.ToString(); } catch (Exception) { }
        ratTextSourceKey = RatExpectedIntroKey();
        ratTextSourceRows.Clear();
        bool anyText = false;
        for (int i = 0; i < RatIntroCandidateKeys.Length && ratTextSourceRows.Count < 16; i++)
        {
            string key = RatIntroCandidateKeys[i];
            int count = 0;
            string weighted = "-";
            string exact = "-";
            try { count = StringTableManager.GetNumStrings(key); } catch (Exception) { }
            try { weighted = StringTableManager.GetString(key); } catch (Exception) { }
            try { if (count > 0) exact = StringTableManager.GetExactString(key, 0); } catch (Exception) { }
            bool empty = String.IsNullOrEmpty(weighted) && String.IsNullOrEmpty(exact);
            if (!empty) anyText = true;
            ratTextSourceRows.Add(ChancebulonObject("key", key, "numStrings", count,
                "weighted", weighted == null ? "-" : weighted, "exact0", exact == null ? "-" : exact));
            // The 3-or-less branch is a Random choice among three keys, so the expected value is the
            // '|'-joined triple; a component match is the same evidence.
            if (ratTextSourceKey.IndexOf(key, StringComparison.Ordinal) >= 0)
            {
                ratTextSourceResolved = String.IsNullOrEmpty(weighted) ? exact : weighted;
                ratTextSourceResolvedEmpty = String.IsNullOrEmpty(ratTextSourceResolved);
                if (ratTextSourceResolvedEmpty) ratTextSourceResolved = "-";
            }
        }
        ratTextSourceAllCandidatesEmpty = !anyText;
    }

    // Positive control for the text reader: show a native box with a known string through the same
    // TextBoxManager entry the intro uses, read it back through the same map+textMesh path, then clear it.
    private void RatRunTextboxPositiveControl()
    {
        ratTextboxPositiveControl = false;
        ratTextboxPositiveControlText = "-";
        if (ratActor == null) return;
        const string control = "ETGM-RAT-TEXTBOX-CONTROL";
        try
        {
            TextBoxManager.ShowTextBox(ratActor.transform.position + new Vector3(0f, 2f, 0f), ratActor.transform,
                2f, control, "ratboss", true);
            RatSampleTextboxes();
            ratTextboxPositiveControlText = ratTextBoxLastSampleText;
            ratTextboxPositiveControl = String.Equals(ratTextBoxLastSampleText, control, StringComparison.Ordinal);
            TextBoxManager.ClearTextBox(ratActor.transform);
        }
        catch (Exception error)
        {
            ratTextboxPositiveControlText = "threw: " + error.Message;
            ratTextboxPositiveControl = false;
        }
    }

    // Stages the bare BossKillCam the native death coroutine looks for; see the field comment.
    private bool RatStageKillCam(out string problem)
    {
        problem = null;
        if (ratKillCamStaged) return true;
        if (ratRoom == null) { problem = "the arena room is unavailable for the kill-cam staging."; return false; }
        try
        {
            GameObject go = new GameObject("EtgmRatBossKillCam");
            go.transform.position = ratRoom.area.UnitCenter;
            ratKillCam = go.AddComponent<BossKillCam>();
            ratKillCamStaged = true;
            return true;
        }
        catch (Exception error)
        {
            problem = "staging the inert BossKillCam threw: " + error.Message;
            ratKillCamProblem = problem;
            return false;
        }
    }

    private void RatRecordClip(string peer, string clip)
    {
        if (ratClipRows.Count >= RatClipRowsCap) { ratClipRowsDropped++; return; }
        ratClipRows.Add(ChancebulonObject("frame", Time.frameCount, "peer", peer, "clip", clip));
        if (ratClipSequence.Count < 64 && !ratClipSequence.Contains(clip)) ratClipSequence.Add(clip);
    }

    private void RatSampleTextboxes()
    {
        ratTextBoxLastSampleText = "-";
        if (ratActor == null) return;
        IDictionary map = null;
        try { map = RatTextBoxMapField == null ? null : (IDictionary)RatTextBoxMapField.GetValue(null); }
        catch (Exception) { }
        if (map == null) return;
        int count = 0;
        string text = "-";
        bool parentIsRat = false;
        foreach (DictionaryEntry entry in map)
        {
            count++;
            Transform parent = entry.Key as Transform;
            GameObject box = entry.Value as GameObject;
            if (parent == null || box == null) continue;
            bool isRat = parent == ratActor.transform || parent.IsChildOf(ratActor.transform);
            if (isRat) parentIsRat = true;
            if (box != null)
            {
                TextBoxManager manager = box.GetComponent<TextBoxManager>();
                if (manager != null && RatTextBoxMeshField != null)
                {
                    tk2dTextMesh mesh = RatTextBoxMeshField.GetValue(manager) as tk2dTextMesh;
                    if (mesh != null && !String.IsNullOrEmpty(mesh.text))
                    {
                        if (!isRat && count > 1) continue;
                        text = mesh.text;
                    }
                }
            }
        }
        if (count > 0)
        {
            ratTextBoxSeen = true;
            if (parentIsRat) ratTextBoxParentIsRat = true;
            if (ratTextBoxCount == 0) ratTextBoxCount = count;
            if (ratTextboxRows.Count < RatTextboxRowsCap)
            {
                ratTextboxRows.Add(ChancebulonObject("frame", Time.frameCount, "count", count,
                    "parentIsRat", parentIsRat, "text", text));
            }
            else ratTextboxRowsDropped++;
            if (!String.Equals(text, "-", StringComparison.Ordinal))
            {
                ratTextBoxLastSampleText = text;
                ratTextBoxText = text;
                ratTextMatchedCandidate = RatTextMatchesCandidate(text);
            }
        }
        else ratTextBoxCount = 0;
    }

    private bool RatTextMatchesCandidate(string text)
    {
        for (int i = 0; i < RatIntroCandidateKeys.Length; i++)
        {
            string key = RatIntroCandidateKeys[i];
            try
            {
                string plain = StringTableManager.GetString(key);
                if (!String.IsNullOrEmpty(plain) && RatTextContains(text, plain)) return true;
                int lines = StringTableManager.GetNumStrings(key);
                for (int n = 0; n < lines; n++)
                {
                    string exact = StringTableManager.GetExactString(key, n);
                    if (!String.IsNullOrEmpty(exact) && RatTextContains(text, exact)) return true;
                }
            }
            catch (Exception) { }
        }
        return false;
    }

    private static bool RatTextContains(string shown, string candidate)
    {
        if (String.IsNullOrEmpty(shown) || String.IsNullOrEmpty(candidate)) return false;
        if (String.Equals(shown.Trim(), candidate.Trim(), StringComparison.Ordinal)) return true;
        if (shown.Length >= 8 && candidate.Length >= 8)
        {
            int probe = Math.Min(12, Math.Min(shown.Length, candidate.Length));
            return shown.Trim().IndexOf(candidate.Trim().Substring(0, probe), StringComparison.Ordinal) >= 0
                || candidate.Trim().IndexOf(shown.Trim().Substring(0, probe), StringComparison.Ordinal) >= 0;
        }
        return false;
    }

    private int RatCountOpenPitfallCells()
    {
        if (ratRoom == null) return -1;
        try
        {
            IntVector2 origin = ratRoom.area.basePosition + new IntVector2(16, 10);
            int open = 0;
            ratPitfallCells = 0;
            for (int x = 0; x < 4; x++)
                for (int y = 0; y < 4; y++)
                {
                    CellData cell = GameManager.Instance.Dungeon.data[origin + new IntVector2(x, y)];
                    if (cell == null) continue;
                    ratPitfallCells++;
                    if (!cell.fallingPrevented) open++;
                }
            return open;
        }
        catch (Exception error)
        {
            Log("RAT pitfall cell scan failed: " + error.Message);
            return -1;
        }
    }
}
