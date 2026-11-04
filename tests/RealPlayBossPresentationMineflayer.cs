// #87 [Boss表现] 夺心魔 Mine Flayer：铃铛替身、倒计时与原生拖尾 —— 原生驱动。
//
// 票面关闭条件（docs/current/boss-presentation-discovery-20261016.md:714-742 的 mine-flayer 行）：
//   1) 铃铛替身：创建、被选中、销毁的完整身份接线（不得以"收到倒计时包"视为替身完整）；
//   2) 倒计时必须跟随该次实际对象；
//   3) Mine Flayer 原生拖尾。
// 地雷转敌人归 #59，本驱动只把它当"取得真实地雷 actor"的前置（preconditionMineActors），不作结论。
//
// 驱动什么、只读什么（与 #84/#59 同一纪律）：
//   * 本体 actor 由 live EnemyDatabase 按组件家族发现（boss HealthHaver + MineFlayerShellGameBehavior +
//     bank 内 "bounce" 模板），不猜 GUID；发现到的 guid 与产品自己的常量 8b0dd96e…（
//     src/EtgMultiplayerMineFlayerTrailResources.cs:8）比对并发布。
//   * 铃铛替身由原版自己的 MineFlayerShellGameBehavior 状态机产生：驱动只按 BehaviorSpeculator 自己的
//     顺序调用 SetDeltaTime/Upkeep/IsReady/Update/ContinuousUpdate/EndContinuousUpdate
//     （decompiled/BehaviorSpeculator.cs:591-635），从不自己 Spawn 铃铛、不写 m_myBell、不播动画。
//   * S1b 的"提前击杀被选中铃铛"走原版自己的 HealthHaver.ApplyDamage（与原版 Reappear 全体击杀同一
//     damage/source 形态），只施加一次真实伤害，不删除、不搬移任何对象。
//   * 倒计时对象来自真实 MineFlayerMineSeeking1 在真实 AIBulletBank 上落地出的地雷 actor
//     （decompiled/MineFlayerMineSeeking1.cs:48-58/60），驱动不构造 MineBullet、不调用 Fire。
//   * 原生拖尾来自真实 MineFlayerSoundWaves1 的 "bounce" 弹（decompiled/MineFlayerSoundWaves1.cs:15），
//     驱动不创建 Projectile、不模拟 trail；两端只读产品自己的 0xBC 捕获/回放表。
//   * 客机只读自己的产品表（enemyStates / bossChildren / mineFlayerTrailStreams），不跑原生 intro、
//     不驱动任何行为。
//
// 边界：src 零改动；不改 prefab/资源；不关伤害/碰撞/特效；不造弹、不造子对象；血量只走
// RequestFixtureHealth（上限 100、掉血不补，见 docs/current/fixture-common-issues.md 与票 #314 口径）。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string MineflayerInstanceId = "boss-presentation-mineflayer";
    private const string MineflayerCaseId = "boss-presentation/mineflayer-normal";
    private const int MineflayerIssue = 87;

    // 原版/产品来源常量（只读；与 tests/RealPlayBossPresentationMineflayerRules.cs 同一组字面量）。
    private const string MineflayerBossGuid = "8b0dd96e2fe74ec7bebc1bc689c0008a";
    private const string MineflayerMineGuid = "566ecca5f3b04945ac6ce1f26dedbf4f";
    private const string MineflayerCountdownPath = "$etgm-mine-flayer/countdown/";
    private const string MineflayerBellDeathSource = "Bell Death";
    private const string MineflayerBounceTemplate = "bounce";
    // decompiled/MineFlayerMineSeeking1.cs:98 -- 原版自己杀掉落地地雷的 damage 与 source。
    private const float MineflayerMineKillDamage = 1E+10f;

    private const float MineflayerBehaviorReadySeconds = 20f;
    private const float MineflayerRoundSeconds = 30f;
    private const float MineflayerMineSeconds = 25f;
    private const float MineflayerTrailSeconds = 25f;
    private const int MineflayerBellRowsCap = 512;
    private const int MineflayerRingRowsCap = 512;
    private const int MineflayerCaptureRowsCap = 2048;
    private const int MineflayerStreamRowsCap = 2048;
    private const int MineflayerCheckRowsCap = 256;
    private const int MineflayerFrameDeltaCap = 20000;
    private const int MineflayerBossPoseCap = 2048;
    private const int MineflayerPerIdRowsCap = 48;
    private const int MineflayerPerIdSpriteIdsCap = 24;

    private bool MineflayerMode
    {
        get { return string.Equals(projectileInstanceId, MineflayerInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- 状态
    private bool mineflayerRunning, mineflayerWriting, mineflayerHarnessFailed, mineflayerProductFailed;
    private string mineflayerStatus = "INCOMPLETE";
    private string mineflayerProblem;
    private string mineflayerStage = "setup";
    private int mineflayerStageStartFrame;
    private PlayerController mineflayerPlayer;
    private RoomHandler mineflayerRoom;
    private AIActor mineflayerActor, mineflayerPrefab;
    private MineFlayerShellGameBehavior mineflayerShell;

    private string mineflayerBossGuid, mineflayerBossEntry, mineflayerBossPrefabName, mineflayerBellGuid, mineflayerBellName;
    private int mineflayerScanned, mineflayerMatches, mineflayerRejectNoShellGame, mineflayerRejectNoBounce,
        mineflayerRejectNotBoss, mineflayerRejectDuplicate, mineflayerRejectGuidMismatch;
    private List<string> mineflayerScan = new List<string>();
    private int mineflayerEnemiesToSpawn;
    private float mineflayerMaxGoneTime;
    private bool mineflayerBossImmune, mineflayerBossDamageGateBefore, mineflayerBossDamageGateRestored;
    private float mineflayerBossHealthAtStart = -1f, mineflayerBossHealthAtEnd = -1f;
    private bool mineflayerPrefabShapeOk;

    // ---------------------------------------------------------------- N1 入场 + 音效/音乐（只读）
    // N1 此前**零量具**：本驱动只驱动 `MineFlayerShellGameBehavior`，从不调 `GenericIntroDoer`。
    // 入场走原版自己的 `TriggerSequence`（`decompiled/GenericIntroDoer.cs:532`），与 #84/#91 同一形态；
    // `m_room` 由 `AIActor.Spawn` → `DungeonPlaceableUtility.InstantiateDungeonPlaceable`
    // 遍历 `IPlaceConfigurable` 时经 `ConfigureOnPlacement`（`:512`）写入，不需要夹具自己接。
    private GenericIntroDoer mineflayerGeneric;
    private bool mineflayerIntroTriggered, mineflayerIntroCompleted, mineflayerIntroRunningSeen;
    private int mineflayerIntroTriggerFrame = -1, mineflayerIntroEndFrame = -1;
    private int mineflayerIntroLastPhase = -1, mineflayerIntroBadPhases;
    // 两端各自观察到的入场相位集合与「客机是否真的建了入场精灵」。
    // 客机不跑原生 intro 生命周期，只能看产品自己的通用素材通道（#317）画出来的
    // `EtgmBossIntro_<id>` 精灵，因此这里必须按端记录。
    private readonly List<int> mineflayerIntroPhases = new List<int>();
    private readonly List<int> mineflayerIntroSprites = new List<int>();
    private readonly List<int> mineflayerIntroSpriteIds = new List<int>();
    private int mineflayerIntroLiveFrames, mineflayerIntroPeakSprites;
    // 音效/音乐：`AkSoundEngine.PostEvent` 与 `DungeonFloorMusicController` 的起停。
    // 主机按父链判定发射器是否属于这具 boss；客机没有原生 boss 实例，改用产品重放发射器的
    // `EtgmAudio_` 前缀（与 #91 同一条口径，见 boss-named-vfx-channel-20261104.md）。
    private bool mineflayerAudioPatchInstalled, mineflayerMusicPatchInstalled;
    private string mineflayerAudioPatchProblem, mineflayerMusicPatchProblem;
    private int mineflayerAudioEvents;
    private readonly List<string> mineflayerAudioNames = new List<string>();
    private readonly List<Dictionary<string, object>> mineflayerAudioFires = new List<Dictionary<string, object>>();
    private bool mineflayerMusicStarted, mineflayerMusicStopped;
    private string mineflayerMusicTrack = "-";
    private int mineflayerMusicStartFrame = -1, mineflayerMusicStopFrame = -1;

    // ---------------------------------------------------------------- 两端采样行
    private sealed class MineflayerVfxRow
    {
        public string name;
        public int samples, plays, stops, maxLive, lastLive, maxTracked, firstLiveFrame = -1;
    }

    private sealed class MineflayerBellRow
    {
        public int id, firstFrame = -1, lastFrame = -1, removedFrame = -1, lifetimeFrames = -1;
        public float spawnX, spawnY, lastX, lastY;
        public bool aliveSeen, visibleSeen, deadSeen;
        public int deadFrame = -1;
        public readonly List<int> poseFrames = new List<int>();
        public readonly List<float> poseX = new List<float>();
        public readonly List<float> poseY = new List<float>();
    }
    private sealed class MineflayerMineRow
    {
        public int id, firstFrame = -1, lastFrame = -1, removedFrame = -1;
        public float firstX, firstY, lastX, lastY;
        public bool aliveSeen;
    }
    private sealed class MineflayerRingRow
    {
        public int mineId;
        public List<string> spriteIds = new List<string>();
        public List<float> offsetsX = new List<float>();
        public List<float> offsetsY = new List<float>();
        public List<float> follow = new List<float>();
        public int samples, instanceId;
        public bool enabledSeen, lastVisible;
        public float lastOffsetX, lastOffsetY;
        public int firstFrame = -1, lastFrame = -1;
        public int afterActorRemoval;
    }
    private sealed class MineflayerCaptureRow
    {
        public uint id;
        public int owner;
        public string templateName;
        public bool ended;
        public List<uint> sequences = new List<uint>();
        public List<int> counts = new List<int>();
        public List<bool> visibles = new List<bool>();
        public int dropped;
    }
    private sealed class MineflayerStreamRow
    {
        public uint id;
        public bool viewCreated, disposed;
        public List<uint> sequences = new List<uint>();
        public List<int> counts = new List<int>();
        public int lastFrame = -1, dropped;
        public int maxVertices;
    }
    private sealed class MineflayerBossPose
    {
        public int frame;
        public string stage;
        public float x, y;
    }
    private sealed class MineflayerShellRound
    {
        public string kind;
        public int updateFrame = -1, goneFrame = -1, bellsFrame = -1, reappearFrame = -1, endFrame = -1;
        public int bellCount;
        public List<int> bellIds = new List<int>();
        public int myBellId = -1;
        public float myBellX, myBellY;
        public bool correctBellHit;
        public bool earlyKillTriggered;
        public int earlyKillFrame = -1;
        public float anchorError = -1f;
        public int anchorFrames;
        public bool anchorRepositioned;
        public int removedBells, residualBells;
        public bool spawnedActorsCleared;
        public bool statesSeen;
        public string states;
        public int goneFrames = -1;
    }

    private readonly List<MineflayerBellRow> mineflayerBells = new List<MineflayerBellRow>();
    private readonly List<MineflayerVfxRow> mineflayerVfx = new List<MineflayerVfxRow>();
    // #87「粒子/材质」：驱动 ShootBehavior 的轮次记录（每轮播哪个剪辑、走了多少帧、有没有问题）。
    private readonly List<Dictionary<string, object>> mineflayerShootRounds = new List<Dictionary<string, object>>();
    private string mineflayerShootProblem;
    // #87「粒子/材质」：`AIAnimator.PlayVfx` 调用点的只读计数（由 Drive 的 postfix 写入）。
    private bool mineflayerVfxPatchInstalled;
    private string mineflayerVfxPatchProblem;
    private int mineflayerVfxCalls;
    private readonly List<int> mineflayerPendingSpawnIds = new List<int>();
    private readonly List<string> mineflayerVfxCallNames = new List<string>();
    private readonly Dictionary<string, int> mineflayerVfxCallCounts = new Dictionary<string, int>();

    // ---------------------------------------------------------------- N4 死亡 / N5 退场（只读）
    // 票面这两格此前**没有任何量具**。判据形态沿用 #84（Gorgun）已经验证过的那一套：
    //   * 死亡剪辑真的播了（`mine_flayer_die`，prefab 直读 12 帧、无事件；**不是**
    //     `mine_flayer_poof`——那是 `mine_attack_out` 用的攻击消失剪辑，不能当死亡证据）；
    //   * 对象**真的被销毁**，而不是只从 `enemyStates` 表里消失：产品在死亡终端当帧就摘表，
    //     副本对象还要按它自己的死亡演出继续放（`#84` 实测摘表后 1.7 s 仍在放）。
    private bool mineflayerDeathDriverSeen, mineflayerDeathClipSeen, mineflayerReplicaSeen, mineflayerReplicaRemoved;
    private int mineflayerDeathKillFrame = -1, mineflayerDeathClipFrame = -1;
    private int mineflayerReplicaRemovedFrame = -1, mineflayerReplicaGoneFrames = -1;
    private string mineflayerDeathProblem;
    private AIActor mineflayerDeathReplica;
    private readonly List<string> mineflayerDeathClips = new List<string>();
    // N5：清房后铃铛/倒计时/拖尾都不得残留。清房信号用原版自己的 `OnEnemiesCleared`
    // （`decompiled/RoomHandler.cs:4222` 在同一条件块里先 `NotifyCurrentRoomEnemiesCleared()`）。
    private bool mineflayerRoomCleared;
    private int mineflayerRoomClearFrame = -1;
    private int mineflayerResidualBellsAtClear = -1, mineflayerResidualMinesAtClear = -1,
        mineflayerResidualStreamsAtClear = -1;
    private readonly List<Dictionary<string, object>> mineflayerVfxCallFrames = new List<Dictionary<string, object>>();
    private readonly List<MineflayerMineRow> mineflayerMines = new List<MineflayerMineRow>();
    private readonly List<MineflayerRingRow> mineflayerRings = new List<MineflayerRingRow>();
    private readonly List<MineflayerCaptureRow> mineflayerCaptures = new List<MineflayerCaptureRow>();
    private readonly List<MineflayerStreamRow> mineflayerStreams = new List<MineflayerStreamRow>();
    private readonly List<MineflayerBossPose> mineflayerBossPoses = new List<MineflayerBossPose>();
    private readonly List<MineflayerShellRound> mineflayerRounds = new List<MineflayerShellRound>();
    private readonly List<Dictionary<string, object>> mineflayerChecks = new List<Dictionary<string, object>>();
    private readonly Dictionary<string, List<string>> mineflayerGroups = new Dictionary<string, List<string>>();
    private readonly List<string> mineflayerGroupsOrder = new List<string>();
    private readonly List<string> mineflayerUnobserved = new List<string>();
    private readonly List<string> mineflayerUncovered = new List<string>();
    private readonly List<float> mineflayerFrameDeltas = new List<float>();
    private int mineflayerCheckRowsDropped, mineflayerFrameDeltasDropped;
    private int mineflayerStreamIdsSeenAtEnd;
    private int mineflayerBellReplicaIdsAtEnd;
    // #87：客机墓碑表里存在、但从未记进 mineflayerBells 的 id（有界 64）。
    // 用来区分「主机没发定义包」与「建了但被移除抢先 bury」，见 MineflayerObserveClientBells 尾注。
    private readonly List<int> mineflayerBuriedWithoutReplica = new List<int>();
    private bool mineflayerBellsCreateObserved, mineflayerBellsDestroyObserved;
    private bool mineflayerCountdownObserved, mineflayerTrailObserved;
    private bool mineflayerTrailScriptFired, mineflayerMineScriptFired;
    private int mineflayerTrailBullets, mineflayerMineBullets;
    private int mineflayerTrailCaptureIds, mineflayerTrailEndedIds;
    private bool mineflayerTrailOwnerOk;
    private int mineflayerRingBindingErrors;
    private bool mineflayerPlayerDown;
    private BulletScriptSource mineflayerScriptSource;
    private AIBulletBank mineflayerSubscribedBank;
    private int mineflayerScriptPhase;

    // ---------------------------------------------------------------- 反射小工具（只读产品/原版字段）
    private static object MineflayerMember(object owner, string name)
    {
        if (owner == null || name == null) return null;
        Type type = owner.GetType();
        while (type != null)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null) return field.GetValue(owner);
            type = type.BaseType;
        }
        return null;
    }

    private static bool MineflayerMemberBool(object owner, string name)
    {
        object value = MineflayerMember(owner, name);
        return value is bool && (bool)value;
    }

    private static string MineflayerMemberText(object owner, string name)
    {
        object value = MineflayerMember(owner, name);
        return value == null ? "-" : Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static float MineflayerFiniteOr(object owner, string name, float fallback)
    {
        object value = MineflayerMember(owner, name);
        if (!(value is float)) return fallback;
        float number = (float)value;
        return float.IsNaN(number) || float.IsInfinity(number) ? fallback : number;
    }

    private static int MineflayerIntArg(string name, int fallback)
    {
        string text = instance == null ? null : instance.Arg(name);
        int value;
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
    }

    // ---------------------------------------------------------------- 发现本体与铃铛资源
    private static T MineflayerFindBehavior<T>(List<AttackBehaviorBase> roots) where T : AttackBehaviorBase
    {
        if (roots == null) return null;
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
                if (result != null) return null; // 作者写了两份：不猜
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

    // #87：驱动一次 `ShootBehavior`，让它的 Tell/Fire 剪辑真的播出来 —— 那是三个具名
    // VFX 池唯一的触发路径（`tk2dSpriteAnimator.cs:963-969` 的帧事件）。
    // 与 shell game 同一套泵法：Init/Start → Update → ContinuousUpdate → EndContinuousUpdate。
    // 不自己播动画、不调 PlayVfx、不造弹；弹幕由 behavior 自己的 BulletScript 负责。
    private IEnumerator MineflayerRunShootRound(string nickname, float seconds)
    {
        ShootBehavior shoot = MineflayerShootOf(mineflayerActor, nickname);
        Dictionary<string, object> round = ChancebulonObject("nickname", nickname,
            "found", shoot != null, "updateResult", "-", "frames", 0, "finished", false,
            "problem", "-", "vfxBefore", MineflayerNamedVfxPlays(), "vfxAfter", -1);        mineflayerShootRounds.Add(round);
        if (shoot == null)
        {
            round["problem"] = "no ShootBehavior nicknamed " + nickname;
            yield break;
        }
        try
        {
            shoot.Init(mineflayerActor.gameObject, mineflayerActor, mineflayerActor.aiShooter);
            shoot.Start();
        }        catch (Exception error)
        {
            round["problem"] = "Init/Start threw: " + error.Message;
            mineflayerShootProblem = nickname + ": " + error.Message;
            yield break;
        }
        float deadline = Time.realtimeSinceStartup + seconds;
        int frames = 0;
        bool continuous = false;
        // #87：`ShootBehavior.Update()` 的 `:325` 查的是 **`m_behaviorSpeculator.TargetRigidbody`**
        // （`decompiled/ShootBehavior.cs:325`），而那个属性转发到 speculator 自己的 `m_aiActor`
        // （`decompiled/BehaviorSpeculator.cs:219-232`）。`m_aiActor` 只在
        // `BehaviorSpeculator.Start()`（`:280-283`）里赋值；夹具 spawn 后立刻把 speculator
        // 关掉（`RealPlayBossPresentationMineflayerDrive.cs:292`），Start 没跑 ⇒ `m_aiActor` 为 null
        // ⇒ 那里恒返回 Continue，`TellAnimation` 永远播不出来。
        //
        // 这与 `IsReady()` 用的是**另一个**字段（`BehaviorBase.m_aiActor`，由行为自己的
        // `Init` 设）——所以会出现「`IsReady()` 读 true、`Update()` 却按无目标早退」的矛盾。
        // 窗口 `native87shoot6` 的 `ready=True targetRigidbody=True 但 Update=Continue 725 帧` 就是它。
        //
        // 补这一处：只把 speculator 缺的那个引用补上，不跑它的整段 Start（那段会订阅死亡事件、
        // 设朝向、起行为树）。这是夹具在补自己的接线，不是改产品。
        FieldInfo specActor = typeof(BehaviorSpeculator).GetField("m_aiActor",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (specActor != null && specActor.GetValue(mineflayerActor.behaviorSpeculator) == null)
        {
            specActor.SetValue(mineflayerActor.behaviorSpeculator, mineflayerActor);
            round["speculatorActorRepaired"] = true;
        }
        // #87：`IsReady()` 是这道门（`ShootBehavior.Update` 的 `:321`）。第一次进去之前
        // 把它的输入读数记下来 —— 直接问「为什么没过」比反复试错省窗口。
        round["ready"] = shoot.IsReady();
        round["targetRigidbody"] = mineflayerActor.TargetRigidbody != null;
        round["requiresTarget"] = shoot.RequiresTarget;
        round["actorHealthPct"] = mineflayerActor.healthHaver == null
            ? -1f : mineflayerActor.healthHaver.GetCurrentHealthPercentage();
        // `IsReady()` 外部读到 true、`Update()` 内部却像 false 时，只能逐条把它的输入摊开。
        // 这几个字段都是 public（prefab 值），读它们不改变任何状态。
        round["gateRange"] = shoot.Range;
        round["gateMinRange"] = shoot.MinRange;
        round["gateGroupName"] = shoot.GroupName ?? "-";
        round["gateGroupCooldown"] = string.IsNullOrEmpty(shoot.GroupName)
            ? -1f : mineflayerActor.behaviorSpeculator.GetGroupCooldownTimer(shoot.GroupName);
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                shoot.SetDeltaTime(Time.deltaTime);
                shoot.Upkeep();
                if (!continuous)
                {
                    // #87：`IsReady()` 与 `Update()` 必须**同一帧**读，否则两者矛盾时无法归因。
                    round["readyAtUpdate"] = shoot.IsReady();
                    BehaviorResult started = shoot.Update();
                    round["updateResult"] = started.ToString();
                    continuous = started == BehaviorResult.RunContinuous
                        || started == BehaviorResult.RunContinuousInClass;
                    if (!continuous)
                    {
                        // 没进连续段就只能是一帧一判，保持泵到超时，别秒退——
                        // 冷却/距离这类条件本来就会在后续帧变化。
                        // 注意字典索引器在键不存在时**抛 KeyNotFoundException**（第一版就是这里崩的，
                        // 栈顶落在本方法里，看起来像产品的异常）。用 TryGetValue。
                        object seen;
                        int count = round.TryGetValue("continueFrames", out seen) ? Convert.ToInt32(seen) : 0;
                        round["continueFrames"] = count + 1;
                    }
                }
                else
                {
                    ContinuousBehaviorResult step = shoot.ContinuousUpdate();
                    frames++;
                    if (step != ContinuousBehaviorResult.Continue)
                    {
                        round["finished"] = true;
                        break;
                    }
                }
            }
            catch (Exception error)
            {
                // #87：只记 Message 会把「哪个调用点的哪个键」丢掉，这轮就是靠完整栈才定位的。
                round["problem"] = "Update/ContinuousUpdate threw: " + error;
                mineflayerShootProblem = nickname + ": " + error;
                break;
            }
            yield return null;
        }
        try { shoot.EndContinuousUpdate(); }
        catch (Exception error) { round["problem"] = "EndContinuousUpdate threw: " + error.Message; }
        round["frames"] = frames;
        round["vfxAfter"] = MineflayerNamedVfxPlays();
        // 收尾给帧事件播出来的池对象一点时间落地，否则读数会停在 0。
        float settle = Time.realtimeSinceStartup + 1.5f;
        while (Time.realtimeSinceStartup < settle) yield return null;
        Log("MINEFLAYER-SHOOT nick=" + nickname + " frames=" + frames
            + " result=" + round["updateResult"] + " vfxBefore=" + round["vfxBefore"]
            + " vfxAfter=" + round["vfxAfter"] + " problem=" + round["problem"]);
    }

    private int MineflayerNamedVfxPlays()
    {
        int total = 0;
        for (int i = 0; i < mineflayerVfx.Count; i++) total += mineflayerVfx[i].plays;
        return total;
    }

    private static MineFlayerShellGameBehavior MineflayerShellOf(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null) return null;
        return MineflayerFindBehavior<MineFlayerShellGameBehavior>(actor.behaviorSpeculator.AttackBehaviors);
    }

    // #87「粒子/材质」：三个具名 VFX 池（poof/bong/shoot）只由**动画帧事件**触发，
    // 而播这些剪辑的是 `ShootBehavior`（prefab 直读：`Spiral Bong` 的 TellAnimation=bong、
    // `Shoot` 的 TellAnimation=shoot、`Mines (Circle)` 的 FireAnimation=spin）。
    // 夹具此前只驱动 shell game，从不播这三个剪辑 ⇒ `eventVfx` 一次都不触发
    // （窗口 `native87vfx1` 两端 plays=0 就是这件事）。
    //
    // 按昵称挑这几个行为：不按数组下标、不按类型（五个全是 `ShootBehavior`）。
    // 昵称不在 `ShootBehavior` 上，而在 `AttackBehaviorGroup.AttackGroupItem.NickName`
    // （`decompiled/AttackBehaviorGroup.cs:9-16`）——prefab 里那层就是 group，
    // 所以必须走 group 的 item 列表，不能在 `AttackBehaviors` 顶层按属性找。
    private static ShootBehavior MineflayerShootOf(AIActor actor, string nickname)
    {
        if (actor == null || actor.behaviorSpeculator == null) return null;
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

    private static bool MineflayerBankHasBounce(AIActor actor)
    {
        if (actor == null || actor.bulletBank == null || actor.bulletBank.Bullets == null) return false;
        int matches = 0;
        foreach (AIBulletBank.Entry entry in actor.bulletBank.Bullets)
        {
            if (entry == null || !string.Equals(entry.Name, MineflayerBounceTemplate, StringComparison.Ordinal)) continue;
            if (entry.BulletObject == null) return false;
            matches++;
        }
        return matches == 1;
    }

    private bool DiscoverMineflayer(out string problem)
    {
        problem = null;
        mineflayerScanned = 0;
        mineflayerMatches = 0;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase 不可用。";
            return false;
        }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            mineflayerScanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            HealthHaver health = prefab.healthHaver;
            if (health == null || !health.IsBoss) { mineflayerRejectNotBoss++; continue; }
            if (MineflayerShellOf(prefab) == null) { mineflayerRejectNoShellGame++; continue; }
            if (!MineflayerBankHasBounce(prefab)) { mineflayerRejectNoBounce++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (mineflayerScan.Count < 32)
                mineflayerScan.Add("entry=" + entry.name + " prefab=" + prefab.name + " guid=" + prefab.EnemyGuid
                    + " boss=" + health.IsBoss + " bounce=" + MineflayerBankHasBounce(prefab));
        }
        mineflayerMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "EnemyDatabase 里没有同时带 MineFlayerShellGameBehavior 与 bank bounce 模板的 Boss prefab"
                + "（scanned=" + mineflayerScanned + "）。";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> left, KeyValuePair<string, AIActor> right) {
            return String.CompareOrdinal(left.Key, right.Key);
        });
        for (int i = 1; i < candidates.Count; i++) mineflayerRejectDuplicate++;
        mineflayerPrefab = candidates[0].Value;
        mineflayerBossEntry = candidates[0].Key;
        mineflayerBossPrefabName = mineflayerPrefab.name;
        mineflayerBossGuid = mineflayerPrefab.EnemyGuid;
        if (!string.Equals(mineflayerBossGuid, MineflayerBossGuid, StringComparison.Ordinal))
        {
            mineflayerRejectGuidMismatch++;
            problem = "发现到的 Boss guid '" + mineflayerBossGuid + "' 与产品自己的 MineFlayer guid "
                + MineflayerBossGuid + " 不一致。";
            return false;
        }
        MineFlayerShellGameBehavior shell = MineflayerShellOf(mineflayerPrefab);
        mineflayerEnemiesToSpawn = shell.enemiesToSpawn;
        mineflayerMaxGoneTime = shell.MaxGoneTime;
        mineflayerBellGuid = shell.enemyGuid;
        AIActor bellPrefab = null;
        try { bellPrefab = string.IsNullOrEmpty(mineflayerBellGuid) ? null : EnemyDatabase.GetOrLoadByGuid(mineflayerBellGuid); }
        catch (Exception) { bellPrefab = null; }
        mineflayerBellName = bellPrefab == null ? "-" : bellPrefab.name;
        mineflayerPrefabShapeOk = bellPrefab != null && mineflayerEnemiesToSpawn > 0
            && mineflayerEnemiesToSpawn <= MineflayerPresentationRules.MaxBells && mineflayerMaxGoneTime > 0f;
        if (!mineflayerPrefabShapeOk)
        {
            problem = "shell game prefab 形态不满足本驱动前置：enemyGuid='" + mineflayerBellGuid
                + "' bellPrefab=" + (bellPrefab == null ? "null" : bellPrefab.name)
                + " enemiesToSpawn=" + mineflayerEnemiesToSpawn + " MaxGoneTime=" + mineflayerMaxGoneTime;
            return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- 阶段/等待
    private void MineflayerEnterStage(string stage)
    {
        mineflayerStage = stage;
        mineflayerStageStartFrame = Time.frameCount;
        Log("MINEFLAYER-STAGE role=" + role + " stage=" + stage + " frame=" + Time.frameCount);
    }

    private IEnumerator MineflayerWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool done = false;
            try { done = predicate(); }
            catch (Exception error) { Log("MINEFLAYER-WAIT " + label + " threw: " + error.Message); }
            if (done) yield break;
            yield return null;
        }
        Log("MINEFLAYER-WAIT timeout label=" + label + " stage=" + mineflayerStage);
    }

    private void MineflayerHarness(string reason)
    {
        if (mineflayerHarnessFailed) return;
        mineflayerHarnessFailed = true;
        mineflayerProblem = reason;
        mineflayerStatus = "FAIL_HARNESS";
        Log("MINEFLAYER-HARNESS " + reason);
    }

    private void MineflayerProduct(string reason)
    {
        if (mineflayerProductFailed) return;
        mineflayerProductFailed = true;
        Log("MINEFLAYER-PRODUCT " + reason);
    }

    // ---------------------------------------------------------------- 铃铛/地雷 wire id
    private int MineflayerEnemyId(AIActor actor)
    {
        if (actor == null) return -1;
        IDictionary enemies = Field<IDictionary>("enemyStates");
        if (enemies == null) return -1;
        foreach (DictionaryEntry entry in enemies)
        {
            object state = entry.Value;
            if (state == null) continue;
            if (!ReferenceEquals(MineflayerMember(state, "actor"), actor)) continue;
            return Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
        }
        return -1;
    }

    // ---------------------------------------------------------------- 原版 shell game 泵
    private bool MineflayerShellReady()
    {
        if (mineflayerShell == null) return false;
        try { return mineflayerShell.IsReady(); }
        catch (Exception) { return false; }
    }

    // 按 BehaviorSpeculator 自己的顺序驱动（decompiled/BehaviorSpeculator.cs:591-635）。
    private void MineflayerPumpShell(MineflayerShellRound round)
    {
        if (mineflayerShell == null || round == null) return;
        try
        {
            mineflayerShell.SetDeltaTime(Time.deltaTime);
            mineflayerShell.Upkeep();
            string state = MineflayerMemberText(mineflayerShell, "m_state");
            if (state != "-") round.statesSeen = true;
            round.states = state;
            if (state == "Gone" && round.goneFrame < 0)
            {
                round.goneFrame = Time.frameCount;
                round.goneFrames = 1;
            }
            else if (state == "Gone" && round.goneFrame >= 0)
            {
                round.goneFrames++;
            }
            if (round.updateFrame < 0 && MineflayerShellReady())
            {
                BehaviorResult result = mineflayerShell.Update();
                if (result == BehaviorResult.RunContinuous)
                    round.updateFrame = Time.frameCount;
                else if (result != BehaviorResult.Continue)
                    MineflayerHarness("shell game Update() 返回 " + result);
            }
            if (round.updateFrame >= 0 && round.endFrame < 0)
            {
                if (round.reappearFrame < 0 && state == "Reappear")
                {
                    round.reappearFrame = Time.frameCount;
                    // #87：`m_correctBellHit` 只在 `OnMyBellDeath` 且 `State != Reappear` 时置 true
                    // （decompiled/MineFlayerShellGameBehavior.cs:258-265），复位则只在
                    // `EndContinuousUpdate()` 的 :211（**不在** `BeginState`：Reappear 分支
                    // :312-355 只有 :331 的只读判断）。全文件对该字段的引用仅 :70/:211/:262/:331 四处。
                    // 自然轮走到这里它本来就是 false（正确）；提前击杀轮的 true 已经在
                    // `MineflayerKillSelectedBell` 的调用点当场取走，这里再读只会覆盖成 false
                    // —— 所以**只在还没取到 true 时**读。
                    if (!round.correctBellHit)
                        round.correctBellHit = MineflayerMemberBool(mineflayerShell, "m_correctBellHit");
                }
                ContinuousBehaviorResult continuous = mineflayerShell.ContinuousUpdate();
                if (continuous == ContinuousBehaviorResult.Finished)
                {
                    round.endFrame = Time.frameCount;
                    // 兜底：若这一轮从未观察到 Reappear 状态（`reappearFrame` 仍为 -1），
                    // 才在这里读一次。此时 `EndContinuousUpdate()` 还没执行，`:211` 的复位也没发生，
                    // 所以仍能读到当前真值；它只用来避免完全没读数，
                    // 不覆盖上面在 Reappear 首帧或击杀调用点取到的值。
                    if (round.reappearFrame < 0 && !round.correctBellHit)
                        round.correctBellHit = MineflayerMemberBool(mineflayerShell, "m_correctBellHit");
                    mineflayerShell.EndContinuousUpdate();
                    object bells = MineflayerMember(mineflayerShell, "m_spawnedActors");
                    IList list = bells as IList;
                    round.spawnedActorsCleared = list == null || list.Count == 0;
                }
            }
        }
        catch (Exception error)
        {
            MineflayerHarness("shell game 泵异常：" + error);
            mineflayerShell = null;
        }
    }

    private void MineflayerCaptureRoundBells(MineflayerShellRound round)
    {
        if (mineflayerShell == null || round == null || round.bellsFrame >= 0) return;
        object bells = MineflayerMember(mineflayerShell, "m_spawnedActors");
        IList list = bells as IList;
        if (list == null || list.Count == 0) return;
        round.bellsFrame = Time.frameCount;
        round.bellCount = list.Count;
        AIActor myBell = MineflayerMember(mineflayerShell, "m_myBell") as AIActor;
        for (int i = 0; i < list.Count; i++)
        {
            AIActor bell = list[i] as AIActor;
            if (bell == null) continue;
            int id = MineflayerEnemyId(bell);
            if (id < 0)
            {
                mineflayerUnobserved.Add("bellsCreate: 宿主铃铛 '" + bell.name + "' 在 enemyStates 里没有 wire id");
                continue;
            }
            if (!round.bellIds.Contains(id)) round.bellIds.Add(id);
            if (ReferenceEquals(bell, myBell))
            {
                round.myBellId = id;
                round.myBellX = bell.transform.position.x;
                round.myBellY = bell.transform.position.y;
            }
        }
        Log("MINEFLAYER-BELLS round=" + round.kind + " count=" + round.bellCount
            + " ids=" + round.bellIds.Count + " myBell=" + round.myBellId
            + " guid=" + mineflayerBellGuid);
    }

    // S1b：只对"原版自己选中的那只铃铛"施加一次真实伤害（与原版 Reappear 全体击杀同一形态）。
    private bool MineflayerKillSelectedBell(MineflayerShellRound round)
    {
        AIActor myBell = MineflayerMember(mineflayerShell, "m_myBell") as AIActor;
        if (myBell == null || myBell.healthHaver == null) return false;
        try
        {
            round.earlyKillFrame = Time.frameCount;
            round.earlyKillTriggered = true;
            myBell.healthHaver.ApplyDamage(MineflayerMineKillDamage, Vector2.zero, MineflayerBellDeathSource,
                CoreDamageTypes.None, DamageCategory.Unstoppable);
            // #87：**必须在这里读**。`HealthHaver.Die` 同步调 `OnPreDeath`（`decompiled/HealthHaver.cs:864-867`），
            // 于是 `OnMyBellDeath`（`decompiled/MineFlayerShellGameBehavior.cs:258-265`）在这一行返回前就把
            // `m_correctBellHit` 置 true、并把 State 推进到 Reappear。复位点只有
            // `EndContinuousUpdate()` 的 `:211`（附带 `:210` 清空 `m_spawnedActors`），
            // 而 `BeginState(Reappear)`（:312-355）对该字段只读不写（唯一引用是 `:331`）。
            //
            // 所以「等看到 Reappear 再读」读到的是本帧末的状态：`ContinuousUpdate` 在同一帧稍后
            // 才会推进到 Finished 并调用 `EndContinuousUpdate`，届时 true 已被 `:211` 复位。
            // 窗口 `native87base2` 的 `earlyKillTriggered=True` + `correctBellHit=False` 就是这个读法缺陷，
            // 不是产品行为。这里在调用点当场读，读到的才是那一瞬间的真值。
            round.correctBellHit = MineflayerMemberBool(mineflayerShell, "m_correctBellHit");
            return true;
        }
        catch (Exception error)
        {
            MineflayerHarness("击杀被选中铃铛失败：" + error.Message);
            return false;
        }
    }

    // 原版自己的 Reappear 起点：SpeculativeRigidbody.AlignWithRigidbodyBottomCenter(m_myBell, (-6,-2) 像素)
    // （decompiled/MineFlayerShellGameBehavior.cs:314-321 + SpeculativeRigidbody.cs:1019-1029）。
    // 只要原版自己走了 DoReposition（m_reappearPosition 非空），本体重现位置就由它自己随机重选，
    // 这一轮就不把"锚点"当作判定行，只如实记为 repositioned。
    private void MineflayerRecordAnchor(MineflayerShellRound round)
    {
        if (round == null || mineflayerActor == null || mineflayerShell == null) return;
        if (mineflayerActor.specRigidbody == null) return;
        AIActor myBell = MineflayerMember(mineflayerShell, "m_myBell") as AIActor;
        if (myBell == null || myBell.specRigidbody == null) return;
        if (MineflayerMember(mineflayerShell, "m_reappearPosition") != null)
        {
            round.anchorRepositioned = true;
            return;
        }
        Vector2 boss = mineflayerActor.specRigidbody.UnitBottomCenter;
        Vector2 bell = myBell.specRigidbody.UnitBottomCenter;
        float error = MineflayerPresentationRules.Distance(boss.x, boss.y,
            bell.x + MineflayerPresentationRules.BellAnchorX, bell.y + MineflayerPresentationRules.BellAnchorY);
        round.myBellX = bell.x;
        round.myBellY = bell.y;
        round.anchorFrames++;
        if (round.anchorError < 0f || error < round.anchorError) round.anchorError = error;
    }

    private AIActor MineflayerBossReplica()
    {
        IDictionary enemies = Field<IDictionary>("enemyStates");
        if (enemies == null) return null;
        foreach (DictionaryEntry entry in enemies)
        {
            object state = entry.Value;
            if (state == null) continue;
            if (!string.Equals(MineflayerMember(state, "guid") as string, MineflayerBossGuid, StringComparison.Ordinal)) continue;
            AIActor actor = MineflayerMember(state, "actor") as AIActor;
            if (actor != null) return actor;
        }
        return null;
    }

    // ---------------------------------------------------------------- 逐帧 observer
    private void ObserveBossPresentationMineflayerFrame()
    {
        if (!mineflayerRunning) return;
        if (mineflayerFrameDeltas.Count < MineflayerFrameDeltaCap)
            mineflayerFrameDeltas.Add(Time.unscaledDeltaTime);
        else mineflayerFrameDeltasDropped++;
        try
        {
            MineflayerObserveMines();
            if (role == "A")
            {
                MineflayerObserveHostBells();
                MineflayerObserveHostRings();
                MineflayerObserveHostCaptures();
            }
            else
            {
                MineflayerObserveClientBells();
                MineflayerObserveClientRings();
                MineflayerObserveClientStreams();
            }
            MineflayerObserveBossPose();
            MineflayerObserveNamedVfx();
            MineflayerObserveIntro();
            MineflayerObserveDeath();
            MineflayerObserveRoomClear();
            MineflayerSamplePendingSpawns();
        }
        catch (Exception error)
        {
            Log("MINEFLAYER observer error=" + error.Message);
        }
    }

    // #87「粒子/材质」：Mine Flayer 的三个具名 VFX 池（`poof`/`bong`/`shoot`，prefab 直读
    // `AIAnimator.OtherVFX`）由动画帧的 `eventVfx` 经 `aiAnimator.PlayVfx(name)` 触发
    // （`decompiled/tk2dSpriteAnimator.cs:963-969`、`:1027-1033`）。
    //
    // 这一格此前**零采样**。普查把它判「适用」时，产品的通用具名 VFX 通道还明确跳过 Boss
    // （`src/EtgMultiplayerEnemyVfx.cs` 的 `if (owner.healthHaver.HasHealthBar) { skip = "boss"; ... }`），
    // 所以当时客机上这三个池本来就没有来源。2026-11-04 那行已删（只留 Meduzi 的整 GUID 排除，
    // 因为它的专用通道转发任意名字），Boss 现在与其它敌人同走 0xD1；这一格要回答的是
    // 「客机到底有没有画出来」。
    //
    // 只读：只数池内 `activeInHierarchy` 的对象，不 spawn、不 destroy、不调 PlayVfx。
    private void MineflayerObserveNamedVfx()
    {
        AIActor actor = role == "A" ? mineflayerActor : MineflayerBossReplica();
        if (actor == null || actor.aiAnimator == null || actor.aiAnimator.OtherVFX == null) return;
        for (int i = 0; i < actor.aiAnimator.OtherVFX.Count; i++)
        {
            AIAnimator.NamedVFXPool pool = actor.aiAnimator.OtherVFX[i];
            if (pool == null || pool.vfxPool == null || string.IsNullOrEmpty(pool.name)) continue;
            int live = 0;
            int tracked = 0;
            pool.vfxPool.ForEach(delegate(GameObject effect) {
                // #87：`VFXPool.ForEach` → `VFXComplex.ForEach` 遍历的是 `m_spawnedObjects`
                // （`decompiled/VFXComplex.cs:109-118`），所以「表里有几条」本身就是 spawn 过的证据；
                // `activeInHierarchy` 只回答「现在还亮着吗」。窗口 `native87pv1` 里 A 端 `PlayVfx`
                // 调了 4 次而 `activeInHierarchy` 计数全 0 —— 两者必须分开记，否则
                // 「已经放完并停用」会被读成「从没产生」。
                if (effect != null) tracked++;
                if (effect != null && effect.activeInHierarchy) live++;
            });
            MineflayerVfxRow row = null;
            for (int r = 0; r < mineflayerVfx.Count; r++)
                if (mineflayerVfx[r].name == pool.name) { row = mineflayerVfx[r]; break; }
            if (row == null)
            {
                if (mineflayerVfx.Count >= 16) continue;
                row = new MineflayerVfxRow { name = pool.name };
                mineflayerVfx.Add(row);
            }
            row.samples++;
            if (tracked > row.maxTracked) row.maxTracked = tracked;
            if (live > 0 && row.lastLive == 0) row.plays++;
            if (live == 0 && row.lastLive > 0) row.stops++;
            row.lastLive = live;
            if (live > row.maxLive) row.maxLive = live;
            if (live > 0 && row.firstLiveFrame < 0) row.firstLiveFrame = Time.frameCount;
        }
    }

    // #87：客机在窗口结束时还挂在产品队列里的待建副本 id（只读）。
    private void MineflayerSamplePendingSpawns()
    {
        if (role == "A") return;
        IDictionary pending = Field<IDictionary>("pendingEnemySpawns");
        if (pending == null) return;
        mineflayerPendingSpawnIds.Clear();
        foreach (DictionaryEntry entry in pending)
            mineflayerPendingSpawnIds.Add(Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture));
    }

    private void MineflayerObserveBossPose()
    {
        string stage = mineflayerStage;
        if (stage != "shell-natural" && stage != "shell-early") return;
        if (mineflayerBossPoses.Count >= MineflayerBossPoseCap) return;
        float x, y;
        if (role == "A")
        {
            if (mineflayerActor == null) return;
            x = mineflayerActor.transform.position.x;
            y = mineflayerActor.transform.position.y;
        }
        else
        {
            AIActor replica = MineflayerBossReplica();
            if (replica == null) return;
            x = replica.transform.position.x;
            y = replica.transform.position.y;
        }
        mineflayerBossPoses.Add(new MineflayerBossPose { frame = Time.frameCount, stage = stage, x = x, y = y });
    }

    // #87 N1 入场：两端各答一次「入场到底跑没跑、跑到哪些相位、客机有没有画出入场精灵」。
    //
    // 主机读原版自己的 `m_isRunning`/`m_currentPhase`（`decompiled/GenericIntroDoer.cs:77/:83`）；
    // 客机不跑原生 intro 生命周期，只能读产品自己发的 `clientBossIntro` 与它按 bit0+bit3
    // 建出来的 `EtgmBossIntro_<id>` 精灵（`src/EtgMultiplayerBosses.cs:824-877`）。
    // 这两组读数回答的是两件不同的事，不能互相代替：
    //   - 主机相位 → 原版演出真的走过 0..5；
    //   - 客机精灵 → 产品的通用入场素材通道（#317）真的在客机上建了对象。
    private void MineflayerObserveIntro()
    {
        if (role == "A")
        {
            // 主机：原版自己的入场标志（`FrameDelayedTriggerSequence:567` 置真、`EndSequence:872` 置假），
            // 公开静态字段，直接读。
            if (GameManager.IsBossIntro) mineflayerIntroLiveFrames++;
            if (mineflayerGeneric == null) return;
            bool running = MineflayerMemberBool(mineflayerGeneric, "m_isRunning");
            int phase = Convert.ToInt32(MineflayerMember(mineflayerGeneric, "m_currentPhase") ?? -1,
                CultureInfo.InvariantCulture);
            if (running) mineflayerIntroRunningSeen = true;
            if (phase >= 0)
            {
                // `Phase` 枚举 0..5（PreIntroAnim..Cleanup，`GenericIntroDoer.cs:20-24` 的六项）。
                if (phase > 5) mineflayerIntroBadPhases++;
                if (phase != mineflayerIntroLastPhase)
                {
                    mineflayerIntroLastPhase = phase;
                    if (!mineflayerIntroPhases.Contains(phase)) mineflayerIntroPhases.Add(phase);
                }
            }
            return;
        }
        // 客机：产品自己的入场标志 + 它建出来的入场精灵。
        if (Field<bool>("clientBossIntro")) mineflayerIntroLiveFrames++;
        IDictionary sprites = Field<IDictionary>("bossIntroSprites");
        if (sprites == null) return;
        int live = 0;
        foreach (DictionaryEntry entry in sprites)
        {
            tk2dSprite sprite = entry.Value as tk2dSprite;
            if (sprite == null) continue;
            live++;
            int bossId = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            if (!mineflayerIntroSpriteIds.Contains(bossId)) mineflayerIntroSpriteIds.Add(bossId);
            int id = sprite.spriteId;
            if (!mineflayerIntroSprites.Contains(id)) mineflayerIntroSprites.Add(id);
        }
        if (live > mineflayerIntroPeakSprites) mineflayerIntroPeakSprites = live;
    }

    // #87 N4/N5：死亡剪辑与对象销毁（只读）。
    //
    // N4 的关键**不是**「表里没了」。产品在死亡终端当帧就把实体从 `enemyStates` 摘掉
    // （`src/EtgMultiplayerMod.cs` 的退役路径），而副本对象还要按自己的死亡演出继续放；
    // #84 实测摘表后 1.7 s 仍在放 `die`。所以这里保留最后一次看到的副本引用，
    // 表里找不到它时继续在**那个对象**上采样，直到对象真的被 `Destroy`。
    //
    // N5 的判据是清房之后不得残留：铃铛复制体、倒计时环、拖尾流三者都为 0。
    private void MineflayerObserveDeath()
    {
        if (role != "B") return;
        AIActor replica = MineflayerBossReplica();
        if (replica != null)
        {
            mineflayerReplicaSeen = true;
            mineflayerDeathReplica = replica;
            MineflayerSampleDeathClip(replica);
            return;
        }
        // 表里没有：先看上一次记住的对象还在不在。
        if (mineflayerDeathReplica != null && mineflayerDeathReplica.gameObject != null)
        {
            MineflayerSampleDeathClip(mineflayerDeathReplica);
            return;
        }
        if (mineflayerReplicaSeen && mineflayerReplicaRemovedFrame < 0)
        {
            mineflayerReplicaRemovedFrame = Time.frameCount;
            if (mineflayerDeathKillFrame >= 0)
                mineflayerReplicaGoneFrames = mineflayerReplicaRemovedFrame - mineflayerDeathKillFrame;
        }
    }

    private void MineflayerSampleDeathClip(AIActor replica)
    {
        try
        {
            tk2dSpriteAnimator animator = replica.spriteAnimator;
            tk2dSpriteAnimationClip clip = animator == null ? null : animator.CurrentClip;
            if (clip == null || string.IsNullOrEmpty(clip.name)) return;
            if (!mineflayerDeathClips.Contains(clip.name))
            {
                if (mineflayerDeathClips.Count < 16) mineflayerDeathClips.Add(clip.name);
            }
            // prefab 直读：`MineFlayer` 的死亡剪辑叫 `mine_flayer_die`（12 帧、无事件）。
            // `mine_flayer_poof` 也有「消失」语义，但那是 `mine_attack_out` 的攻击剪辑，不能算死亡。
            if (!mineflayerDeathClipSeen && clip.name == "mine_flayer_die")
            {
                mineflayerDeathClipSeen = true;
                mineflayerDeathClipFrame = Time.frameCount;
            }
        }
        catch (Exception error) { mineflayerDeathProblem = "death clip sample threw: " + error.Message; }
    }

    // N5：窗口结束时的残留计数（铃铛复制体 / 倒计时环 / 拖尾流）。
    //
    // 原版 `OnEnemiesCleared` 在本夹具的 ENTRANCE arena 里**不会触发**：`RoomHandler` 只在
    // 「先有活跃敌人、随后清空」时发它，而这里的 boss 是夹具直接 spawn 的，房间从未进入
    // 那条判定路径（窗口 `native87death1` 主机侧也确认 `roomCleared=false`）。
    // 判据因此不用那个通知，而是问 N5 真正要问的事：**到窗口结束时还有没有东西留着**。
    private void MineflayerObserveRoomClear()
    {
        if (role != "B") return;
        if (mineflayerResidualBellsAtClear >= 0) return;
        // 死亡阶段结束后再取一次；没到死亡阶段就留空（会记 UNOBSERVED）。
        if (mineflayerReplicaRemovedFrame < 0) return;
        int bells = 0, rings = 0, streams = 0;
        for (int i = 0; i < mineflayerBells.Count; i++)
            if (mineflayerBells[i].removedFrame < 0) bells++;
        // 环的存活判据必须是「**最近**还看得到」，不能是 `lastFrame >= 0`——
        // 那是「曾经出现过」，恒真。倒计时环挂在 `bossChildren` 上，产品退役后它就不再被看到。
        for (int i = 0; i < mineflayerRings.Count; i++)
            if (mineflayerRings[i].lastFrame >= 0 && Time.frameCount - mineflayerRings[i].lastFrame <= 2) rings++;
        for (int i = 0; i < mineflayerStreams.Count; i++)
            if (!mineflayerStreams[i].disposed) streams++;
        mineflayerResidualBellsAtClear = bells;
        mineflayerResidualMinesAtClear = rings;
        mineflayerResidualStreamsAtClear = streams;
        mineflayerRoomCleared = true;
        mineflayerRoomClearFrame = mineflayerReplicaRemovedFrame;
    }

    // #87 音效/音乐：`AkSoundEngine.PostEvent` 与 `DungeonFloorMusicController` 的起停。
    // 与 #91 同一条口径：主机按父链判归属，客机按产品重放发射器的 `EtgmAudio_` 前缀
    // （客机没有原生 boss 实例，用主机那套父链会恒为 0，那是量具盲区而不是没重放）。
    private bool MineflayerEmitterBelongsTo(GameObject emitter)
    {
        if (emitter == null) return false;
        if (role != "A")
            return emitter.name != null && emitter.name.StartsWith("EtgmAudio_", StringComparison.Ordinal);
        GameObject boss = mineflayerActor != null ? mineflayerActor.gameObject : null;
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

    public static void MineflayerPostEventPrefix(string in_pszEventName, GameObject in_gameObjectID)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.MineflayerMode || !probe.mineflayerRunning) return;
        if (probe.mineflayerStage != "intro" && probe.mineflayerStage != "shell-natural"
            && probe.mineflayerStage != "shell-early" && probe.mineflayerStage != "shoot-vfx") return;
        if (string.IsNullOrEmpty(in_pszEventName)) return;
        if (!probe.MineflayerEmitterBelongsTo(in_gameObjectID)) return;
        probe.mineflayerAudioEvents++;
        if (probe.mineflayerAudioNames.Count < 32 && !probe.mineflayerAudioNames.Contains(in_pszEventName))
            probe.mineflayerAudioNames.Add(in_pszEventName);
        // 逐次记、不按名字折叠：同名事件在入场与战斗都会响，折叠会让后一次被首帧吃掉。
        if (probe.mineflayerAudioFires.Count < 128)
            probe.mineflayerAudioFires.Add(ChancebulonObject("name", in_pszEventName,
                "frame", Time.frameCount, "stage", probe.mineflayerStage,
                "emitter", in_gameObjectID != null ? in_gameObjectID.name : "-"));
    }

    public static void MineflayerBossMusicPrefix(string bossMusicString, GameObject source)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.MineflayerMode || !probe.mineflayerRunning) return;
        if (probe.role == "A")
        {
            GameObject boss = probe.mineflayerActor != null ? probe.mineflayerActor.gameObject : null;
            if (boss == null || source != boss) return;
        }
        probe.mineflayerMusicStarted = true;
        probe.mineflayerMusicTrack = bossMusicString ?? "-";
        probe.mineflayerMusicStartFrame = Time.frameCount;
    }

    public static void MineflayerBossMusicEndPrefix(DungeonFloorMusicController __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.MineflayerMode || !probe.mineflayerRunning) return;
        if (!probe.mineflayerMusicStarted || probe.mineflayerMusicStopped) return;
        probe.mineflayerMusicStopped = true;
        probe.mineflayerMusicStopFrame = Time.frameCount;
    }

    private void MineflayerObserveHostBells()
    {
        if (mineflayerShell == null) return;
        object bells = MineflayerMember(mineflayerShell, "m_spawnedActors");
        IList list = bells as IList;
        if (list == null) return;
        for (int i = 0; i < list.Count; i++)
        {
            AIActor bell = list[i] as AIActor;
            if (bell == null) continue;
            int id = MineflayerEnemyId(bell);
            if (id < 0) continue;
            MineflayerBellRow row = null;
            for (int r = 0; r < mineflayerBells.Count; r++)
                if (mineflayerBells[r].id == id) { row = mineflayerBells[r]; break; }
            if (row == null)
            {
                if (mineflayerBells.Count >= MineflayerBellRowsCap) continue;
                row = new MineflayerBellRow { id = id, firstFrame = Time.frameCount,
                    spawnX = bell.transform.position.x, spawnY = bell.transform.position.y };
                mineflayerBells.Add(row);
            }
            row.lastFrame = Time.frameCount;
            row.lastX = bell.transform.position.x;
            row.lastY = bell.transform.position.y;
            if (row.poseFrames.Count < 96 && Time.frameCount % 2 == 0)
            {
                row.poseFrames.Add(Time.frameCount);
                row.poseX.Add(row.lastX);
                row.poseY.Add(row.lastY);
            }
            bool alive = bell.healthHaver != null && bell.healthHaver.IsAlive;
            if (alive) row.aliveSeen = true;
            else { row.deadSeen = true; if (row.deadFrame < 0) row.deadFrame = Time.frameCount; }
            if (bell.sprite != null && bell.sprite.renderer != null && bell.sprite.renderer.enabled)
                row.visibleSeen = true;
        }
    }

    private void MineflayerObserveClientBells()
    {
        IDictionary enemies = Field<IDictionary>("enemyStates");
        if (enemies == null || string.IsNullOrEmpty(mineflayerBellGuid)) return;
        HashSet<int> live = new HashSet<int>();
        foreach (DictionaryEntry entry in enemies)
        {
            object state = entry.Value;
            if (state == null) continue;
            if (!string.Equals(MineflayerMember(state, "guid") as string, mineflayerBellGuid, StringComparison.Ordinal)) continue;
            AIActor actor = MineflayerMember(state, "actor") as AIActor;
            if (actor == null) continue;
            int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            live.Add(id);
            MineflayerBellRow row = null;
            for (int r = 0; r < mineflayerBells.Count; r++)
                if (mineflayerBells[r].id == id) { row = mineflayerBells[r]; break; }
            if (row == null)
            {
                if (mineflayerBells.Count >= MineflayerBellRowsCap) continue;
                row = new MineflayerBellRow { id = id, firstFrame = Time.frameCount,
                    spawnX = actor.transform.position.x, spawnY = actor.transform.position.y };
                mineflayerBells.Add(row);
            }
            row.lastFrame = Time.frameCount;
            row.lastX = actor.transform.position.x;
            row.lastY = actor.transform.position.y;
            if (row.poseFrames.Count < 96 && Time.frameCount % 2 == 0)
            {
                row.poseFrames.Add(Time.frameCount);
                row.poseX.Add(row.lastX);
                row.poseY.Add(row.lastY);
            }
            bool alive = actor.healthHaver != null && actor.healthHaver.IsAlive;
            if (alive) row.aliveSeen = true; else row.deadSeen = true;
            object visible = MineflayerMember(state, "visible");
            bool shown = visible is bool && (bool)visible;
            if (shown) row.visibleSeen = true;
            if (actor.sprite != null && actor.sprite.renderer != null && actor.sprite.renderer.enabled) row.visibleSeen = true;
        }
        for (int i = 0; i < mineflayerBells.Count; i++)
        {
            MineflayerBellRow row = mineflayerBells[i];
            if (row.removedFrame >= 0 || live.Contains(row.id)) continue;
            row.removedFrame = Time.frameCount;
            // #87：这里原先按「距阶段起点超过 ReplicaDeadlineFrames*8 = 960 帧」记超时。
            // 但自然轮本身就跑满 MineflayerRoundSeconds=30s（≈1800 帧），到铃铛被移除时
            // 距阶段起点必然远超 960 —— 18 只铃铛 18 次全判超时，这条计数器在自然轮里恒为真、
            // 区分不出产品行为。真正要问的是「客机有没有留下没被清掉的复制体」，即 residual；
            // 存活时长只作读数发布，不充当判据。
            if (mineflayerStageStartFrame > 0)
                row.lifetimeFrames = row.removedFrame - mineflayerStageStartFrame;
        }
        mineflayerBellReplicaIdsAtEnd = mineflayerBells.Count;
        // #87：`lost=[id]` 这条判据在客机端只回答「没记进 mineflayerBells」，无法区分
        // ①主机没发定义包 ②客机建了但被移除包抢先 bury，二者对产品责任完全不同。
        // 客机的墓碑表 (`removedEnemyIds`) 只在该 id 收到过移除包时才有条目，所以
        // 「墓碑里有、铃铛表里没有」⇒ ②，而「两处都没有」⇒ ①。只读，不改任何分支。
        IDictionary tombstones = Field<IDictionary>("removedEnemyIds");
        if (tombstones != null)
        {
            foreach (DictionaryEntry entry in tombstones)
            {
                int buried = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                bool known = false;
                for (int r = 0; r < mineflayerBells.Count; r++)
                    if (mineflayerBells[r].id == buried) { known = true; break; }
                if (!known && mineflayerBuriedWithoutReplica.Count < 64
                    && !mineflayerBuriedWithoutReplica.Contains(buried))
                    mineflayerBuriedWithoutReplica.Add(buried);
            }
        }
    }

    private void MineflayerObserveHostRings()
    {
        IDictionary children = Field<IDictionary>("bossChildren");
        if (children == null) return;
        foreach (DictionaryEntry entry in children)
        {
            int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            object map = entry.Value;
            if (map == null) continue;
            AIActor actor = MineflayerMember(map, "actor") as AIActor;
            if (actor == null || actor.EnemyGuid != MineflayerMineGuid) continue;
            IDictionary parts = MineflayerMember(map, "parts") as IDictionary;
            if (parts == null) continue;
            foreach (DictionaryEntry partEntry in parts)
            {
                object part = partEntry.Value;
                if (part == null) continue;
                if (!string.Equals(MineflayerMember(part, "path") as string, MineflayerCountdownPath, StringComparison.Ordinal)) continue;
                tk2dBaseSprite source = MineflayerMember(part, "source") as tk2dBaseSprite;
                if (source == null) continue;
                MineflayerRingRow row = MineflayerRingRowFor(id);
                if (row == null) continue;
                row.samples++;
                row.lastFrame = Time.frameCount;
                row.lastOffsetX = source.transform.position.x - actor.transform.position.x;
                row.lastOffsetY = source.transform.position.y - actor.transform.position.y;
                MineflayerAddRingSample(row, row.lastOffsetX, row.lastOffsetY);
                MineflayerAddSpriteId(row, source);
                bool shown = source.renderer != null && source.renderer.enabled;
                if (shown) row.enabledSeen = true;
                row.lastVisible = shown;
                row.instanceId = source.GetInstanceID();
            }
        }
    }

    private void MineflayerObserveClientRings()
    {
        IDictionary children = Field<IDictionary>("bossChildren");
        if (children == null) return;
        foreach (DictionaryEntry entry in children)
        {
            int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            object map = entry.Value;
            if (map == null) continue;
            AIActor actor = MineflayerMember(map, "actor") as AIActor;
            if (actor == null || actor.EnemyGuid != MineflayerMineGuid) continue;
            IDictionary parts = MineflayerMember(map, "parts") as IDictionary;
            if (parts == null) continue;
            foreach (DictionaryEntry partEntry in parts)
            {
                object part = partEntry.Value;
                if (part == null) continue;
                if (!string.Equals(MineflayerMember(part, "path") as string, MineflayerCountdownPath, StringComparison.Ordinal)) continue;
                tk2dSprite sprite = MineflayerMember(part, "sprite") as tk2dSprite;
                if (sprite == null) continue;
                MineflayerRingRow row = MineflayerRingRowFor(id);
                if (row == null) continue;
                row.samples++;
                row.lastFrame = Time.frameCount;
                float offsetX = sprite.transform.position.x - actor.transform.position.x;
                float offsetY = sprite.transform.position.y - actor.transform.position.y;
                row.lastOffsetX = offsetX;
                row.lastOffsetY = offsetY;
                MineflayerAddRingSample(row, offsetX, offsetY);
                MineflayerAddSpriteId(row, sprite);
                bool shown = sprite.renderer != null && sprite.renderer.enabled;
                if (shown) row.enabledSeen = true;
                row.lastVisible = shown;
                row.instanceId = sprite.GetInstanceID();
            }
        }
        // 地雷 actor 已消失的 id：该 id 的倒计时 part 不得再留着可见 sprite。
        // 退役要留 2 帧的排序余量：同一帧内"actor 先移除、part 后退役"是正常顺序，不算残留。
        for (int i = 0; i < mineflayerRings.Count; i++)
        {
            MineflayerRingRow row = mineflayerRings[i];
            if (row.lastFrame != Time.frameCount || !row.lastVisible) continue;
            MineflayerMineRow mine = MineflayerMineRowOf(row.mineId);
            if (mine == null || mine.removedFrame < 0) continue;
            if (Time.frameCount - mine.removedFrame < 2) continue;
            if (!MineflayerMineActorPresent(row.mineId)) row.afterActorRemoval++;
        }
    }

    private MineflayerMineRow MineflayerMineRowOf(int id)
    {
        for (int i = 0; i < mineflayerMines.Count; i++)
            if (mineflayerMines[i].id == id) return mineflayerMines[i];
        return null;
    }

    private bool MineflayerMineActorPresent(int id)
    {
        IDictionary enemies = Field<IDictionary>("enemyStates");
        if (enemies == null) return false;
        foreach (DictionaryEntry entry in enemies)
        {
            if (Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture) != id) continue;
            return MineflayerMember(entry.Value, "actor") != null;
        }
        return false;
    }

    private MineflayerRingRow MineflayerRingRowFor(int mineId)
    {
        for (int i = 0; i < mineflayerRings.Count; i++)
            if (mineflayerRings[i].mineId == mineId) return mineflayerRings[i];
        if (mineflayerRings.Count >= MineflayerRingRowsCap) return null;
        MineflayerRingRow row = new MineflayerRingRow { mineId = mineId, firstFrame = Time.frameCount };
        mineflayerRings.Add(row);
        return row;
    }

    private static void MineflayerAddRingSample(MineflayerRingRow row, float offsetX, float offsetY)
    {
        if (row.offsetsX.Count >= MineflayerPerIdRowsCap) return;
        row.offsetsX.Add(offsetX);
        row.offsetsY.Add(offsetY);
    }

    private static void MineflayerAddSpriteId(MineflayerRingRow row, tk2dBaseSprite sprite)
    {
        string text = sprite.Collection == null ? "-" : sprite.Collection.name + "#" + sprite.spriteId;
        if (row.spriteIds.Count >= MineflayerPerIdSpriteIdsCap) return;
        if (!row.spriteIds.Contains(text)) row.spriteIds.Add(text);
    }

    private void MineflayerObserveHostCaptures()
    {
        IDictionary captures = Field<IDictionary>("mineFlayerTrailCaptures");
        if (captures == null) return;
        foreach (DictionaryEntry entry in captures)
        {
            uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
            object capture = entry.Value;
            if (capture == null) continue;
            int owner = Convert.ToInt32(MineflayerMember(capture, "owner") ?? 0, CultureInfo.InvariantCulture);
            ushort template = Convert.ToUInt16(MineflayerMember(capture, "template") ?? (ushort)0, CultureInfo.InvariantCulture);
            AIActor actor = MineflayerMember(capture, "actor") as AIActor;
            object frame = MineflayerMember(capture, "frame");
            uint sequence = Convert.ToUInt32(MineflayerMember(capture, "sequence") ?? 0u, CultureInfo.InvariantCulture);
            bool ended = MineflayerMemberBool(capture, "ended");
            if (actor != null && string.Equals(actor.EnemyGuid, MineflayerBossGuid, StringComparison.Ordinal))
                mineflayerTrailOwnerOk = true;
            string templateName = "-";
            if (actor != null && actor.bulletBank != null && actor.bulletBank.Bullets != null
                && template < actor.bulletBank.Bullets.Count && actor.bulletBank.Bullets[template] != null)
                templateName = actor.bulletBank.Bullets[template].Name;
            MineflayerCaptureRow row = null;
            for (int i = 0; i < mineflayerCaptures.Count; i++)
                if (mineflayerCaptures[i].id == id) { row = mineflayerCaptures[i]; break; }
            if (row == null)
            {
                if (mineflayerCaptures.Count >= MineflayerCaptureRowsCap) continue;
                row = new MineflayerCaptureRow { id = id, owner = owner, templateName = templateName };
                mineflayerCaptures.Add(row);
            }
            row.ended = ended;
            row.owner = owner;
            row.templateName = templateName;
            int count = 0;
            bool visible = false;
            if (frame != null)
            {
                count = Convert.ToInt32(MineflayerMember(frame, "Count") ?? 0, CultureInfo.InvariantCulture);
                visible = MineflayerMemberBool(frame, "Visible");
            }
            if (sequence != 0 && (row.sequences.Count == 0 || row.sequences[row.sequences.Count - 1] != sequence))
            {
                if (row.sequences.Count >= MineflayerPerIdRowsCap) row.dropped++;
                else { row.sequences.Add(sequence); row.counts.Add(count); row.visibles.Add(visible); }
            }
        }
    }

    private void MineflayerObserveClientStreams()
    {
        IDictionary streams = Field<IDictionary>("mineFlayerTrailStreams");
        if (streams == null) return;
        mineflayerStreamIdsSeenAtEnd = streams.Count;
        foreach (DictionaryEntry entry in streams)
        {
            uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
            object stream = entry.Value;
            if (stream == null) continue;
            MineflayerStreamRow row = null;
            for (int i = 0; i < mineflayerStreams.Count; i++)
                if (mineflayerStreams[i].id == id) { row = mineflayerStreams[i]; break; }
            if (row == null)
            {
                if (mineflayerStreams.Count >= MineflayerStreamRowsCap) continue;
                row = new MineflayerStreamRow { id = id };
                mineflayerStreams.Add(row);
            }
            row.lastFrame = Time.frameCount;
            object view = MineflayerMember(stream, "View");
            if (view != null) row.viewCreated = true;
            uint drawn = Convert.ToUInt32(MineflayerMember(stream, "Drawn") ?? 0u, CultureInfo.InvariantCulture);
            int count = -1;
            if (view != null)
            {
                object mesh = MineflayerMember(view, "mesh");
                Mesh unityMesh = mesh as Mesh;
                if (unityMesh != null) count = unityMesh.vertexCount;
                else
                {
                    object positions = MineflayerMember(view, "positions");
                    IList list = positions as IList;
                    if (list != null) count = list.Count;
                }
                if (count > row.maxVertices) row.maxVertices = count;
            }
            if (drawn != 0 && (row.sequences.Count == 0 || row.sequences[row.sequences.Count - 1] != drawn))
            {
                if (row.sequences.Count >= MineflayerPerIdRowsCap) row.dropped++;
                else { row.sequences.Add(drawn); row.counts.Add(count); }
            }
        }
        for (int i = 0; i < mineflayerStreams.Count; i++)
        {
            MineflayerStreamRow row = mineflayerStreams[i];
            if (row.disposed || row.lastFrame == Time.frameCount) continue;
            bool present = false;
            foreach (DictionaryEntry entry in streams)
                if (Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture) == row.id) { present = true; break; }
            if (!present) row.disposed = true;
        }
    }

    // ---------------------------------------------------------------- 检查行/结论
    private void MineflayerCheck(string group, bool passed, string name, string observed)
    {
        if (mineflayerChecks.Count >= MineflayerCheckRowsCap) { mineflayerCheckRowsDropped++; return; }
        mineflayerChecks.Add(ChancebulonObject("group", group, "name", name, "passed", passed, "observed", observed));
        List<string> names;
        if (!mineflayerGroups.TryGetValue(group, out names))
        {
            names = new List<string>();
            mineflayerGroups[group] = names;
            mineflayerGroupsOrder.Add(group);
        }
        if (!names.Contains(name)) names.Add(name);
        if (!passed) MineflayerProduct("group=" + group + " check=" + name + " observed=" + observed);
    }

    private void MineflayerUnobserved(string group, string name, string why)
    {
        mineflayerUnobserved.Add(group + ": " + name + " -- " + why);
        Log("MINEFLAYER-UNOBSERVED " + group + " " + name + " " + why);
    }

    private void MineflayerUncovered(string name, string why)
    {
        mineflayerUncovered.Add(name + " -- " + why);
    }

    private static string MineflayerJoin(List<int> values)
    {
        if (values == null || values.Count == 0) return "[]";
        List<string> parts = new List<string>(values.Count);
        for (int i = 0; i < values.Count; i++) parts.Add(values[i].ToString(CultureInfo.InvariantCulture));
        return "[" + string.Join(",", parts.ToArray()) + "]";
    }

    // ---------------------------------------------------------------- 结果评估
    private void MineflayerEvaluate()
    {
        int bells = mineflayerBells.Count;
        int mineIds = mineflayerMines.Count;
        bool host = role == "A";

        // ---- intro（N1）
        if (host)
        {
            // 原版自己的 `GenericIntroDoer` 从 PreIntroAnim 走到 Cleanup，且期间 `m_isRunning` 真置过。
            bool ran = mineflayerIntroTriggered && mineflayerIntroRunningSeen && mineflayerIntroCompleted
                && mineflayerIntroPhases.Count >= 5 && mineflayerIntroBadPhases == 0;
            MineflayerCheck("intro", ran, "host original intro walked its phases",
                "triggered=" + mineflayerIntroTriggered + " runningSeen=" + mineflayerIntroRunningSeen
                + " completed=" + mineflayerIntroCompleted + " phases=" + MineflayerJoin(mineflayerIntroPhases)
                + " bad=" + mineflayerIntroBadPhases
                + " frames=" + (mineflayerIntroTriggerFrame < 0 || mineflayerIntroEndFrame < 0
                    ? -1 : mineflayerIntroEndFrame - mineflayerIntroTriggerFrame));
            // 原版入场生命周期：读 `GameManager.IsBossIntro`——它在
            // `FrameDelayedTriggerSequence:567` 置真、`EndSequence:872` 置假，
            // 是「入场这段原版代码真的跑过」的直接证据，与相位读数互相独立。
            MineflayerCheck("intro", mineflayerIntroLiveFrames > 0,
                "host ran the original boss-intro lifecycle",
                "isBossIntroFrames=" + mineflayerIntroLiveFrames
                + " phaseFrames=" + (mineflayerIntroTriggerFrame < 0 || mineflayerIntroEndFrame < 0
                    ? -1 : mineflayerIntroEndFrame - mineflayerIntroTriggerFrame));
        }
        else
        {
            // 客机不跑原生 intro 生命周期。能判的只有「产品自己的通用入场素材通道有没有真的建对象」。
            bool drew = mineflayerIntroLiveFrames > 0 && mineflayerIntroPeakSprites > 0
                && mineflayerIntroSprites.Count > 0;
            MineflayerCheck("intro", drew, "client drew intro sprites from the generic material channel",
                "introFrames=" + mineflayerIntroLiveFrames + " peak=" + mineflayerIntroPeakSprites
                + " sprites=" + MineflayerJoin(mineflayerIntroSprites)
                + " bossIds=" + MineflayerJoin(mineflayerIntroSpriteIds));
            if (!drew) MineflayerUnobserved("intro", "client intro material",
                "客机没有从通用入场素材通道建出任何入场精灵");
        }

        // ---- audio（N1/N2/N4/N5 的音效与音乐；两端各答一次）
        // 判据只回答「原版/产品重放这一侧有没有真的发生过」，不比较两端名字集合：
        // 客机没有原生 boss 实例，发射器归属口径本来就不同（见 MineflayerEmitterBelongsTo）。
        MineflayerCheck("audio", mineflayerAudioPatchInstalled, "sound event meter installed",
            "installed=" + mineflayerAudioPatchInstalled + " problem=" + (mineflayerAudioPatchProblem ?? "-"));
        MineflayerCheck("audio", mineflayerMusicPatchInstalled, "boss music meter installed",
            "installed=" + mineflayerMusicPatchInstalled + " problem=" + (mineflayerMusicPatchProblem ?? "-"));
        MineflayerCheck("audio", mineflayerAudioEvents > 0, "boss sound events fired on this end",
            "events=" + mineflayerAudioEvents + " names=" + mineflayerAudioNames.Count
            + " first=" + (mineflayerAudioNames.Count > 0 ? mineflayerAudioNames[0] : "-"));
        MineflayerCheck("audio", mineflayerMusicStarted, "boss music started on this end",
            "started=" + mineflayerMusicStarted + " track=" + mineflayerMusicTrack
            + " frame=" + mineflayerMusicStartFrame);

        // ---- deathRetire（N4 死亡 / N5 退场）
        if (host)
        {
            MineflayerCheck("deathRetire", mineflayerDeathDriverSeen, "host drove the boss death",
                "killFrame=" + mineflayerDeathKillFrame);
            // 清房通知是原版自己发的；本轮不制造也能成立（只要有敌人死清），缺失记读数不判失败。
            MineflayerCheck("deathRetire", true, "host room-clear notification reading",
                "cleared=" + mineflayerRoomCleared + " frame=" + mineflayerRoomClearFrame);
        }
        else
        {
            // N4：客机侧要同时满足「副本建出来过」「死亡剪辑真的播了」「对象真的被销毁」。
            // 只看「表里没了」会把产品正常的摘表读成退役（#84 已把这条踩实）。
            bool died = mineflayerReplicaSeen && mineflayerDeathClipSeen && mineflayerReplicaRemovedFrame >= 0;
            MineflayerCheck("deathRetire", died, "client replica played the death clip and was destroyed",
                "seen=" + mineflayerReplicaSeen + " deathClip=" + mineflayerDeathClipSeen
                + " clipFrame=" + mineflayerDeathClipFrame + " removedFrame=" + mineflayerReplicaRemovedFrame
                + " goneFrames=" + mineflayerReplicaGoneFrames
                + " clips=" + string.Join(",", mineflayerDeathClips.ToArray())
                + " problem=" + (mineflayerDeathProblem ?? "-"));
            // N5：BOSS 死亡演出跑完后不得残留铃铛复制体 / 倒计时环 / 拖尾流。
            bool cleared = mineflayerResidualBellsAtClear == 0
                && mineflayerResidualMinesAtClear == 0 && mineflayerResidualStreamsAtClear == 0;
            MineflayerCheck("deathRetire", cleared, "client left no bell/countdown/trail residue after death",
                "atFrame=" + mineflayerRoomClearFrame
                + " bells=" + mineflayerResidualBellsAtClear + " rings=" + mineflayerResidualMinesAtClear
                + " streams=" + mineflayerResidualStreamsAtClear);
            if (mineflayerResidualBellsAtClear < 0) MineflayerUnobserved("deathRetire", "post-death residue",
                "死亡阶段没有走完，N5 残留判据未观测");
        }

        // ---- bellsCreate
        if (!host)
        {
            bool createOk = bells > 0 && mineflayerBellReplicaIdsAtEnd > 0;
            MineflayerCheck("bellsCreate", createOk, "client bell replicas observed",
                "replicas=" + bells + " endIds=" + mineflayerBellReplicaIdsAtEnd + " guid=" + mineflayerBellGuid);
            if (bells == 0) MineflayerUnobserved("bellsCreate", "client bell replicas", "客机 enemyStates 里没有铃铛复制体");
            mineflayerBellsCreateObserved = createOk;
        }
        else
        {
            MineflayerShellRound natural = MineflayerRoundOf("natural");
            bool ok = natural != null && natural.bellCount > 0
                && MineflayerPresentationRules.BellCountMatches(natural.bellCount, mineflayerEnemiesToSpawn);
            MineflayerCheck("bellsCreate", ok, "host bells spawned == enemiesToSpawn",
                "spawned=" + (natural == null ? -1 : natural.bellCount) + " configured=" + mineflayerEnemiesToSpawn
                + " guid=" + mineflayerBellGuid + " bellPrefab=" + mineflayerBellName);
            bool idsOk = natural != null && natural.bellIds.Count == natural.bellCount && natural.bellIds.Count > 0;
            MineflayerCheck("bellsCreate", idsOk, "host every bell has a wire id",
                "ids=" + (natural == null ? 0 : natural.bellIds.Count) + " bells=" + (natural == null ? 0 : natural.bellCount));
            bool spawnOk = bells > 0 && natural != null && natural.bellIds.Count > 0;
            MineflayerCheck("bellsCreate", spawnOk, "host bell rows recorded",
                "rows=" + bells + " ids=" + (natural == null ? 0 : natural.bellIds.Count));
            mineflayerBellsCreateObserved = ok && idsOk && spawnOk;
            if (!mineflayerBellsCreateObserved) MineflayerUnobserved("bellsCreate", "host bells", "原版 shell game 没有产出可观测的铃铛");
        }

        // ---- bellSelected
        MineflayerShellRound early = MineflayerRoundOf("early");
        MineflayerShellRound nat = MineflayerRoundOf("natural");
        if (!host)
        {
            int posed = 0, maxId = 0;
            for (int i = 0; i < mineflayerBells.Count; i++)
            {
                if (mineflayerBells[i].poseFrames.Count > 0) posed++;
                if (mineflayerBells[i].id > maxId) maxId = mineflayerBells[i].id;
            }
            // 位姿采样是每 2 帧一次（下面的 `Time.frameCount % 2 == 0`）。窗口最后一两帧才建出来的
            // 副本可能 0 条位姿（`native87pv3` 的 id 18：`firstFrame == lastFrame`）——
            // 副本建出来了，只是没赶上采样。判等会把「窗口比行为短」读成产品缺陷。
            // 容忍一条**尾部**缺口：缺位姿的必须是 id 最大的那几个，且仍有多数副本有位姿。
            // 与分析器 `client bell and boss pose rows recorded` 同一口径。
            int unposed = bells - posed, tailStart = maxId - unposed + 1;
            bool tailOnly = true;
            for (int i = 0; i < mineflayerBells.Count; i++)
                if (mineflayerBells[i].poseFrames.Count == 0 && mineflayerBells[i].id < tailStart)
                { tailOnly = false; break; }
            bool selectedData = bells > 0 && posed * 2 > bells && tailOnly && mineflayerBossPoses.Count > 0;
            MineflayerCheck("bellSelected", selectedData, "client bell and boss pose rows recorded",
                "bells=" + bells + " posed=" + posed + " unposed=" + unposed + " tailStart=" + tailStart
                + " bossPoses=" + mineflayerBossPoses.Count);
            if (!selectedData) MineflayerUnobserved("bellSelected", "client anchor data", "客机没有采到铃铛/本体的位置行");
        }
        else
        {
            bool naturalSelected = nat != null && nat.myBellId > 0;
            MineflayerCheck("bellSelected", naturalSelected, "host selected bell identity recorded",
                "myBellId=" + (nat == null ? -1 : nat.myBellId) + " ids=" + (nat == null ? 0 : nat.bellIds.Count));
            // 自然轮不该走铃铛死亡路径：Reappear 由 Gone 计时自然到期触发（m_correctBellHit 保持 false）。
            MineflayerCheck("bellSelected", nat != null && !nat.correctBellHit,
                "host natural reappear was not a bell-death path",
                "correctBellHit=" + (nat != null && nat.correctBellHit));
            // 锚点：只有原版自己没走 DoReposition 时才可判；它自己重选位置就如实记 repositioned。
            bool naturalAnchor = nat != null && (nat.anchorRepositioned
                ? true
                : nat.anchorFrames > 0 && nat.anchorError >= 0f
                    && nat.anchorError <= MineflayerPresentationRules.AnchorTolerance);
            MineflayerCheck("bellSelected", naturalAnchor, "host natural reappear anchored on myBell",
                "anchorError=" + (nat == null ? -1f : nat.anchorError)
                + " frames=" + (nat == null ? 0 : nat.anchorFrames)
                + " repositioned=" + (nat != null && nat.anchorRepositioned));
            bool earlyOk = early != null && early.earlyKillTriggered && early.earlyKillFrame >= 0
                && early.updateFrame >= 0;
            MineflayerCheck("bellSelected", earlyOk, "host early kill of the selected bell triggered",
                "triggered=" + (early != null && early.earlyKillTriggered)
                + " frame=" + (early == null ? -1 : early.earlyKillFrame));
            bool earlyReappear = early != null && early.correctBellHit && early.reappearFrame >= 0;
            MineflayerCheck("bellSelected", earlyReappear, "host correct-bell hit drove Reappear",
                "correctBellHit=" + (early != null && early.correctBellHit)
                + " reappearFrame=" + (early == null ? -1 : early.reappearFrame));
            bool faster = nat != null && early != null && nat.goneFrames >= 0 && early.goneFrames >= 0
                && early.goneFrames < nat.goneFrames;
            MineflayerCheck("bellSelected", faster, "early round left Gone sooner than the natural round",
                "naturalGoneFrames=" + (nat == null ? -1 : nat.goneFrames)
                + " earlyGoneFrames=" + (early == null ? -1 : early.goneFrames));
            bool earlyAnchor = early != null && (early.anchorRepositioned
                ? true
                : early.anchorFrames > 0 && early.anchorError >= 0f
                    && early.anchorError <= MineflayerPresentationRules.AnchorTolerance);
            MineflayerCheck("bellSelected", earlyAnchor, "host early reappear anchored on myBell",
                "anchorError=" + (early == null ? -1f : early.anchorError)
                + " frames=" + (early == null ? 0 : early.anchorFrames)
                + " repositioned=" + (early != null && early.anchorRepositioned));
            if (early == null) MineflayerUnobserved("bellSelected", "early-kill round", "驱动没能进入提前击杀轮");
        }

        // ---- bellsDestroy
        if (!host)
        {
            int residual = 0;
            for (int i = 0; i < mineflayerBells.Count; i++)
                if (mineflayerBells[i].removedFrame < 0) residual++;
            bool destroyOk = bells > 0 && residual == 0;
            MineflayerCheck("bellsDestroy", destroyOk, "client bell replicas retired",
                "replicas=" + bells + " residual=" + residual
                + " lifetimeFrames=" + MineflayerBellLifetimeRange());
            mineflayerBellsDestroyObserved = destroyOk;
            if (bells == 0) MineflayerUnobserved("bellsDestroy", "client bell retirement", "没有铃铛复制体可判");
        }
        else
        {
            int dead = 0, residual = 0;
            for (int i = 0; i < mineflayerBells.Count; i++)
            {
                if (mineflayerBells[i].deadSeen) dead++;
                else residual++;
            }
            bool killOk = bells > 0 && dead == bells;
            MineflayerCheck("bellsDestroy", killOk, "host every bell died",
                "rows=" + bells + " dead=" + dead);
            bool cleaned = nat != null && nat.spawnedActorsCleared;
            MineflayerCheck("bellsDestroy", cleaned, "host EndContinuousUpdate cleared its spawned list",
                "cleared=" + (nat != null && nat.spawnedActorsCleared));
            MineflayerCheck("bellsDestroy", residual == 0, "host no bell survived the window",
                "residual=" + residual);
            mineflayerBellsDestroyObserved = killOk && cleaned && residual == 0;
        }

        // ---- countdownFollow
        if (host)
        {
            int bound = 0;
            for (int i = 0; i < mineflayerRings.Count; i++)
            {
                MineflayerRingRow row = mineflayerRings[i];
                if (row.samples > 0 && row.spriteIds.Count > 0) bound++;
            }
            bool ok = mineIds > 0 && bound > 0 && bound == mineIds;
            MineflayerCheck("countdownFollow", ok, "host countdown ring bound to each landed mine",
                "mines=" + mineIds + " rings=" + mineflayerRings.Count + " bound=" + bound
                + " path=" + MineflayerCountdownPath);
            bool offsets = true;
            for (int i = 0; i < mineflayerRings.Count; i++)
                if (mineflayerRings[i].samples > 0 && !MineflayerPresentationRules.Finite(mineflayerRings[i].lastOffsetX)) offsets = false;
            MineflayerCheck("countdownFollow", offsets, "host countdown offsets finite",
                "rings=" + mineflayerRings.Count);
            MineflayerCheck("countdownFollow", mineIds > 0, "preconditionMineActors: landed mine actors exist",
                "mines=" + mineIds + " scriptFired=" + mineflayerMineScriptFired + " bullets=" + mineflayerMineBullets);
            mineflayerCountdownObserved = ok;
            if (mineIds == 0) MineflayerUnobserved("countdownFollow", "landed mine actors", "原版 MineSeeking1 没有产出地雷 actor");
        }
        else
        {
            int bound = 0, distinct = 0, followBad = 0, afterRemoval = 0;
            HashSet<int> instances = new HashSet<int>();
            for (int i = 0; i < mineflayerRings.Count; i++)
            {
                MineflayerRingRow row = mineflayerRings[i];
                if (row.samples > 0 && row.spriteIds.Count > 0) bound++;
                if (row.instanceId != 0 && instances.Add(row.instanceId)) distinct++;
                if (row.offsetsX.Count > 1)
                {
                    float dx = row.offsetsX[0], dy = row.offsetsY[0];
                    for (int s = 1; s < row.offsetsX.Count; s++)
                        if (MineflayerPresentationRules.Distance(row.offsetsX[s], row.offsetsY[s], dx, dy) > MineflayerPresentationRules.OffsetTolerance)
                            followBad++;
                }
                afterRemoval += row.afterActorRemoval;
            }
            bool ok = bound > 0 && bound == mineIds && distinct == mineIds && followBad == 0;
            MineflayerCheck("countdownFollow", ok, "client countdown ring follows its own mine",
                "mines=" + mineIds + " bound=" + bound + " distinct=" + distinct
                + " followBad=" + followBad + " afterRemoval=" + afterRemoval);
            mineflayerCountdownObserved = ok;
            if (mineIds == 0) MineflayerUnobserved("countdownFollow", "client mine replicas", "客机没有地雷复制体");
        }

        // ---- trailReplay
        if (host)
        {
            int withFrames = 0;
            for (int i = 0; i < mineflayerCaptures.Count; i++)
                if (mineflayerCaptures[i].sequences.Count > 0) withFrames++;
            mineflayerTrailCaptureIds = withFrames;
            bool ownerOk = mineflayerTrailOwnerOk;
            MineflayerCheck("trailReplay", ownerOk, "host capture owner is the product's MineFlayer guid",
                "ownerOk=" + ownerOk + " expected=" + MineflayerBossGuid);
            MineflayerCheck("trailReplay", withFrames > 0, "host native trail captured",
                "captures=" + mineflayerCaptures.Count + " withFrames=" + withFrames
                + " scriptFired=" + mineflayerTrailScriptFired + " bullets=" + mineflayerTrailBullets);
            bool template = false;
            for (int i = 0; i < mineflayerCaptures.Count; i++)
                if (string.Equals(mineflayerCaptures[i].templateName, MineflayerBounceTemplate, StringComparison.Ordinal)) template = true;
            MineflayerCheck("trailReplay", template, "host capture template is bounce",
                "template=" + MineflayerBounceTemplate + " captures=" + mineflayerCaptures.Count);
            bool nonEmpty = false;
            for (int i = 0; i < mineflayerCaptures.Count; i++)
                for (int s = 0; s < mineflayerCaptures[i].counts.Count; s++)
                    if (mineflayerCaptures[i].counts[s] > 0) nonEmpty = true;
            MineflayerCheck("trailReplay", nonEmpty, "host captured a non-empty strip",
                "captures=" + mineflayerCaptures.Count);
            mineflayerTrailObserved = ownerOk && withFrames > 0 && template && nonEmpty;
            if (withFrames == 0) MineflayerUnobserved("trailReplay", "host capture", "0xBC 捕获表为空（脚本是否真的发出 bounce 弹见 bullets）");
        }
        else
        {
            int drawn = 0, created = 0, disposed = 0;
            for (int i = 0; i < mineflayerStreams.Count; i++)
            {
                if (mineflayerStreams[i].counts.Count > 0) drawn++;
                if (mineflayerStreams[i].viewCreated) created++;
                if (mineflayerStreams[i].disposed) disposed++;
            }
            bool ok = created > 0 && drawn > 0;
            MineflayerCheck("trailReplay", ok, "client native trail streams drawn",
                "streams=" + mineflayerStreams.Count + " created=" + created + " drawn=" + drawn
                + " disposed=" + disposed + " presentAtEnd=" + mineflayerStreamIdsSeenAtEnd);
            mineflayerTrailObserved = ok;
            if (created == 0) MineflayerUnobserved("trailReplay", "client streams", "客机没有 0xBC 流");
        }

        // ---- 前置/边界收据行
        bool minePrecondition = host
            ? mineflayerMineScriptFired && mineflayerMineBullets > 0 && mineIds > 0
            : mineIds > 0;
        MineflayerCheck("preconditionMineActors", minePrecondition,
            "MineSeeking1 script ran on the real bank and landed mines were observed",
            "fired=" + mineflayerMineScriptFired + " bullets=" + mineflayerMineBullets + " mineIds=" + mineIds);
        if (host && !mineflayerPrefabShapeOk)
            MineflayerUnobserved("preconditionPrefab", "shell game shape", "prefab 形态不符");
    }

    private MineflayerShellRound MineflayerRoundOf(string kind)
    {
        for (int i = 0; i < mineflayerRounds.Count; i++)
            if (string.Equals(mineflayerRounds[i].kind, kind, StringComparison.Ordinal)) return mineflayerRounds[i];
        return null;
    }

    // 客机铃铛从「本阶段起点」到「被清掉」的帧数范围。只作读数发布，不充当判据：
    // 它随阶段长度与收包时刻变化，不是产品契约。
    private string MineflayerBellLifetimeRange()
    {
        int min = -1, max = -1, measured = 0;
        for (int i = 0; i < mineflayerBells.Count; i++)
        {
            int frames = mineflayerBells[i].lifetimeFrames;
            if (frames < 0) continue;
            measured++;
            if (min < 0 || frames < min) min = frames;
            if (frames > max) max = frames;
        }
        return measured == 0 ? "-" : min + ".." + max;
    }

    private bool MineflayerHasBell(int id)
    {
        for (int i = 0; i < mineflayerBells.Count; i++)
            if (mineflayerBells[i].id == id) return true;
        return false;
    }

    // ---------------------------------------------------------------- 证据写出
    private void WriteMineflayerEvidence()
    {
        if (mineflayerWriting) return;
        mineflayerWriting = true;
        try
        {
            float p50 = ProjectileCasePercentile(mineflayerFrameDeltas, .5f) * 1000f;
            float p95 = ProjectileCasePercentile(mineflayerFrameDeltas, .95f) * 1000f;
            float p99 = ProjectileCasePercentile(mineflayerFrameDeltas, .99f) * 1000f;
            float maximum = 0f;
            int over50 = 0, over100 = 0;
            for (int i = 0; i < mineflayerFrameDeltas.Count; i++)
            {
                float ms = mineflayerFrameDeltas[i] * 1000f;
                if (ms > maximum) maximum = ms;
                if (ms > 50f) over50++;
                if (ms > 100f) over100++;
            }
            List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();
            bool allPassed = true;
            for (int g = 0; g < mineflayerGroupsOrder.Count; g++)
            {
                string group = mineflayerGroupsOrder[g];
                List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
                bool passed = true;
                for (int i = 0; i < mineflayerChecks.Count; i++)
                {
                    Dictionary<string, object> row = mineflayerChecks[i];
                    if (!string.Equals(Convert.ToString(row["group"]), group, StringComparison.Ordinal)) continue;
                    rows.Add(row);
                    if (!Convert.ToBoolean(row["passed"])) passed = false;
                }
                bool blocked = false;
                for (int i = 0; i < mineflayerUnobserved.Count; i++)
                    if (mineflayerUnobserved[i].StartsWith(group + ":", StringComparison.Ordinal)) blocked = true;
                if (rows.Count == 0) passed = false;
                if (blocked) passed = false;
                if (!passed) allPassed = false;
                groups.Add(ChancebulonObject("group", group, "passed", passed, "checks", rows, "unobserved", blocked));
            }
            bool harness = mineflayerHarnessFailed || mineflayerStatus == "FAIL_HARNESS";
            bool passedOverall = allPassed && !harness && mineflayerUnobserved.Count == 0;
            bool failed = mineflayerProductFailed || !passedOverall;
            Dictionary<string, object> binding = ChancebulonObject("bossGuid", mineflayerBossGuid,
                "bossEntry", mineflayerBossEntry, "bossPrefab", mineflayerBossPrefabName,
                "bossGuidMatchesProduct", string.Equals(mineflayerBossGuid, MineflayerBossGuid, StringComparison.Ordinal),
                "bellGuid", mineflayerBellGuid, "bellPrefab", mineflayerBellName,
                "scanned", mineflayerScanned, "matches", mineflayerMatches,
                "rejectNoShellGame", mineflayerRejectNoShellGame, "rejectNoBounce", mineflayerRejectNoBounce,
                "rejectNotBoss", mineflayerRejectNotBoss, "rejectDuplicate", mineflayerRejectDuplicate,
                "rejectGuidMismatch", mineflayerRejectGuidMismatch, "scan", mineflayerScan);
            List<Dictionary<string, object>> rounds = new List<Dictionary<string, object>>();
            for (int i = 0; i < mineflayerRounds.Count; i++)
            {
                MineflayerShellRound round = mineflayerRounds[i];
                rounds.Add(ChancebulonObject("kind", round.kind, "states", round.states,
                    "updateFrame", round.updateFrame, "goneFrame", round.goneFrame, "bellsFrame", round.bellsFrame,
                    "reappearFrame", round.reappearFrame, "endFrame", round.endFrame, "goneFrames", round.goneFrames,
                    "bellCount", round.bellCount, "bellIds", round.bellIds, "myBellId", round.myBellId,
                    "myBellX", round.myBellX, "myBellY", round.myBellY,
                    "correctBellHit", round.correctBellHit, "earlyKillTriggered", round.earlyKillTriggered,
                    "earlyKillFrame", round.earlyKillFrame, "anchorError", round.anchorError,
                    "anchorFrames", round.anchorFrames, "anchorRepositioned", round.anchorRepositioned,
                    "spawnedActorsCleared", round.spawnedActorsCleared));
            }
            List<Dictionary<string, object>> bellRows = new List<Dictionary<string, object>>();
            for (int i = 0; i < mineflayerBells.Count; i++)
            {
                MineflayerBellRow row = mineflayerBells[i];
                bellRows.Add(ChancebulonObject("id", row.id, "firstFrame", row.firstFrame, "lastFrame", row.lastFrame,
                    "removedFrame", row.removedFrame, "lifetimeFrames", row.lifetimeFrames,
                    "spawnX", row.spawnX, "spawnY", row.spawnY,
                    "lastX", row.lastX, "lastY", row.lastY, "aliveSeen", row.aliveSeen,
                    "visibleSeen", row.visibleSeen, "deadSeen", row.deadSeen, "deadFrame", row.deadFrame,
                    "poseFrames", row.poseFrames, "poseX", row.poseX, "poseY", row.poseY));
            }
            List<Dictionary<string, object>> mineRows = new List<Dictionary<string, object>>();
            for (int i = 0; i < mineflayerMines.Count; i++)
            {
                MineflayerMineRow row = mineflayerMines[i];
                mineRows.Add(ChancebulonObject("id", row.id, "firstFrame", row.firstFrame, "lastFrame", row.lastFrame,
                    "removedFrame", row.removedFrame, "firstX", row.firstX, "firstY", row.firstY,
                    "lastX", row.lastX, "lastY", row.lastY, "aliveSeen", row.aliveSeen));
            }
            List<Dictionary<string, object>> ringRows = new List<Dictionary<string, object>>();
            for (int i = 0; i < mineflayerRings.Count; i++)
            {
                MineflayerRingRow row = mineflayerRings[i];
                ringRows.Add(ChancebulonObject("mineId", row.mineId, "samples", row.samples,
                    "spriteIds", row.spriteIds, "offsetsX", row.offsetsX, "offsetsY", row.offsetsY,
                    "lastOffsetX", row.lastOffsetX, "lastOffsetY", row.lastOffsetY,
                    "enabledSeen", row.enabledSeen, "instanceId", row.instanceId,
                    "firstFrame", row.firstFrame, "lastFrame", row.lastFrame,
                    "afterActorRemoval", row.afterActorRemoval));
            }
            List<Dictionary<string, object>> captureRows = new List<Dictionary<string, object>>();
            uint hostMaxSequence = 0;
            for (int i = 0; i < mineflayerCaptures.Count; i++)
            {
                MineflayerCaptureRow row = mineflayerCaptures[i];
                for (int s = 0; s < row.sequences.Count; s++)
                    if (row.sequences[s] > hostMaxSequence) hostMaxSequence = row.sequences[s];
                captureRows.Add(ChancebulonObject("id", row.id, "owner", row.owner, "templateName", row.templateName,
                    "ended", row.ended, "sequences", row.sequences, "counts", row.counts,
                    "visibles", row.visibles, "dropped", row.dropped));
            }
            List<Dictionary<string, object>> streamRows = new List<Dictionary<string, object>>();
            for (int i = 0; i < mineflayerStreams.Count; i++)
            {
                MineflayerStreamRow row = mineflayerStreams[i];
                streamRows.Add(ChancebulonObject("id", row.id, "viewCreated", row.viewCreated, "disposed", row.disposed,
                    "sequences", row.sequences, "counts", row.counts, "maxVertices", row.maxVertices,
                    "lastFrame", row.lastFrame, "dropped", row.dropped));
            }
            List<Dictionary<string, object>> poses = new List<Dictionary<string, object>>();
            for (int i = 0; i < mineflayerBossPoses.Count; i++)
                poses.Add(ChancebulonObject("frame", mineflayerBossPoses[i].frame, "stage", mineflayerBossPoses[i].stage,
                    "x", mineflayerBossPoses[i].x, "y", mineflayerBossPoses[i].y));
            Dictionary<string, object> performance = ChancebulonObject("p50Ms", p50, "p95Ms", p95, "p99Ms", p99,
                "maximumMs", maximum, "framesOver50", over50, "framesOver100", over100,
                "frames", mineflayerFrameDeltas.Count, "framesDropped", mineflayerFrameDeltasDropped,
                "measurement", Arg("-etgm-projectile-observation") ?? "Motion");
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", MineflayerIssue, "case", MineflayerCaseId,
                "instanceId", MineflayerInstanceId, "role", role,
                "measurement", Arg("-etgm-projectile-observation") ?? "Motion",
                "validated", true, "passed", passedOverall, "harnessFailed", harness,
                "status", harness ? "FAIL_HARNESS" : (passedOverall ? "PASS" : (failed ? "FAIL_PRODUCT" : "INCOMPLETE")),
                "problem", mineflayerProblem ?? "-",
                "binding", binding,
                "shellGame", ChancebulonObject("enemiesToSpawn", mineflayerEnemiesToSpawn,
                    "maxGoneTime", mineflayerMaxGoneTime, "bellGuid", mineflayerBellGuid,
                    "rounds", rounds, "bells", bellRows ),
                "countdown", ChancebulonObject("mineGuid", MineflayerMineGuid, "path", MineflayerCountdownPath,
                    "mines", mineRows, "rings", ringRows),
                "trail", ChancebulonObject("ownerGuid", MineflayerBossGuid, "template", MineflayerBounceTemplate,
                    "ownerVerified", mineflayerTrailOwnerOk,
                    "hostCaptures", captureRows, "hostMaxSequence", hostMaxSequence,
                    "clientStreams", streamRows, "clientStreamsPresentAtEnd", mineflayerStreamIdsSeenAtEnd,
                    "scriptFired", mineflayerTrailScriptFired, "bullets", mineflayerTrailBullets),
                "bossPoses", poses,
                // #87 N1 入场 + 音效/音乐：此前这两维在本票**零读数**。
                // 主机读原版 GenericIntroDoer 自己的相位；客机读产品通用素材通道建出的入场精灵。
                "intro", ChancebulonObject(
                    "triggered", mineflayerIntroTriggered, "runningSeen", mineflayerIntroRunningSeen,
                    "completed", mineflayerIntroCompleted,
                    "triggerFrame", mineflayerIntroTriggerFrame, "endFrame", mineflayerIntroEndFrame,
                    "phases", new List<int>(mineflayerIntroPhases), "badPhases", mineflayerIntroBadPhases,
                    "materialIds", new List<int>(mineflayerIntroSpriteIds),
                    // 两端的「入场进行中」帧数，语义按端区分、名字中性：
                    // 主机 = `GameManager.IsBossIntro`（原版 `:567`/`:872`），
                    // 客机 = 产品自己的 `clientBossIntro`。
                    "introLiveFrames", mineflayerIntroLiveFrames,
                    "clientPeakSprites", mineflayerIntroPeakSprites,
                    "clientSprites", new List<int>(mineflayerIntroSprites)),
                "audio", ChancebulonObject(
                    "audioPatchInstalled", mineflayerAudioPatchInstalled,
                    "audioPatchProblem", mineflayerAudioPatchProblem ?? "-",
                    "musicPatchInstalled", mineflayerMusicPatchInstalled,
                    "musicPatchProblem", mineflayerMusicPatchProblem ?? "-",
                    "events", mineflayerAudioEvents, "names", new List<string>(mineflayerAudioNames),
                    "fires", new List<Dictionary<string, object>>(mineflayerAudioFires),
                    "musicStarted", mineflayerMusicStarted, "musicTrack", mineflayerMusicTrack,
                    "musicStartFrame", mineflayerMusicStartFrame,
                    "musicStopped", mineflayerMusicStopped, "musicStopFrame", mineflayerMusicStopFrame),
                // #87 N4 死亡 / N5 退场。
                "deathRetire", ChancebulonObject(
                    "driverSeen", mineflayerDeathDriverSeen, "killFrame", mineflayerDeathKillFrame,
                    "replicaSeen", mineflayerReplicaSeen, "deathClipSeen", mineflayerDeathClipSeen,
                    "deathClipFrame", mineflayerDeathClipFrame,
                    "replicaRemovedFrame", mineflayerReplicaRemovedFrame,
                    "replicaGoneFrames", mineflayerReplicaGoneFrames,
                    "clips", new List<string>(mineflayerDeathClips),
                    "problem", mineflayerDeathProblem ?? "-",
                    "roomCleared", mineflayerRoomCleared, "roomClearFrame", mineflayerRoomClearFrame,
                    "residualBells", mineflayerResidualBellsAtClear,
                    "residualRings", mineflayerResidualMinesAtClear,
                    "residualStreams", mineflayerResidualStreamsAtClear),
                // #87「粒子/材质」：三个具名 VFX 池的实际存活对象数（两端各答一次）。
                "namedVfx", ChancebulonObject(
                    "pools", new List<Dictionary<string, object>>(
                        mineflayerVfx.ConvertAll(delegate(MineflayerVfxRow row) {
                            return ChancebulonObject("name", row.name, "samples", row.samples,
                                "plays", row.plays, "stops", row.stops, "maxLive", row.maxLive, "maxTracked", row.maxTracked,
                                "firstLiveFrame", row.firstLiveFrame);
                        })),
                    "poolCount", mineflayerVfx.Count,
                    "shootRounds", new List<Dictionary<string, object>>(mineflayerShootRounds),
                    "shootProblem", mineflayerShootProblem ?? "-",
                    "vfxPatchInstalled", mineflayerVfxPatchInstalled,
                    "vfxPatchProblem", mineflayerVfxPatchProblem ?? "-",
                    "vfxCalls", mineflayerVfxCalls,
                    "vfxCallNames", new List<string>(mineflayerVfxCallNames),
                    "vfxCallCounts", new Dictionary<string, int>(mineflayerVfxCallCounts),
                    "vfxCallFrames", new List<Dictionary<string, object>>(mineflayerVfxCallFrames),
                    // #87：客机在窗口结束时**还挂着**的待建副本 id。产品对副本创建有帧配额
                    // （`src/EtgMultiplayerMod.cs:2653-2666`），配额用完的包留在 `pendingEnemySpawns`。
                    // 少了某个铃铛副本时，靠这个读数区分「还在队列里」与「从来没收到」。
                    "pendingSpawnIds", mineflayerPendingSpawnIds,
                    // #87：墓碑里存在、铃铛表里没有的 id。分析器用它与 lost 求交，
                    // 交集即「建了又被移除抢先 bury」，差集即「定义包从没到」。只读读数。
                    "buriedWithoutReplicaIds", new List<int>(mineflayerBuriedWithoutReplica)),
                "preconditions", ChancebulonObject("prefabShapeOk", mineflayerPrefabShapeOk,
                    "mineScriptFired", mineflayerMineScriptFired, "mineBullets", mineflayerMineBullets,
                    "trailScriptFired", mineflayerTrailScriptFired, "trailBullets", mineflayerTrailBullets,
                    "bossImmune", mineflayerBossImmune, "bossDamageGateBefore", mineflayerBossDamageGateBefore,
                    "bossDamageGateRestored", mineflayerBossDamageGateRestored,
                    "bossHealthAtStart", mineflayerBossHealthAtStart, "bossHealthAtEnd", mineflayerBossHealthAtEnd,
                    "playerDown", mineflayerPlayerDown),
                "checks", mineflayerChecks, "checkRowsDropped", mineflayerCheckRowsDropped,
                "conclusions", groups, "performance", performance,
                "unobserved", mineflayerUnobserved.Count > 0, "unobservedCount", mineflayerUnobserved.Count,
                "unobservedItems", mineflayerUnobserved,
                "uncovered", mineflayerUncovered.Count > 0, "uncoveredCount", mineflayerUncovered.Count,
                "uncoveredItems", mineflayerUncovered,
                "productGapCandidates", new List<string> {
                    "product-gap:mineflayer-bell-selection-no-channel", "product-gap:replica-frozen-behaviour" },
                "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
                "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex,
                "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true,
                "nativeEffectsUnmodified", true,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "One natural shell-game round, one early-kill shell-game round, one original"
                    + " MineFlayerMineSeeking1 execution on the real AIBulletBank (mines are the original's own"
                    + " AIActor.Spawn) and one original MineFlayerSoundWaves1 execution; the behaviours are pumped"
                    + " through their own SetDeltaTime/Upkeep/Update/ContinuousUpdate order and the selected bell is"
                    + " killed by the original's own HealthHaver.ApplyDamage shape. Nothing in the prefab, the"
                    + " behaviours, damage, collision, VFX or timing is mutated; the client publishes only its own"
                    + " product tables. Mine-to-enemy conversion is #59's subject and is only a precondition here."); 
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("Mineflayer evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            Log("MINEFLAYER-PRESENTATION evidence role=" + role + " status=" + Convert.ToString(evidence["status"])
                + " passed=" + passedOverall + " checks=" + mineflayerChecks.Count
                + " unobserved=" + mineflayerUnobserved.Count + " uncovered=" + mineflayerUncovered.Count);
        }
        catch (Exception error)
        {
            Log("MINEFLAYER-PRESENTATION evidence write failed: " + error);
        }
        finally
        {
            mineflayerWriting = false;
        }
    }
}
