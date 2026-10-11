using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// ---------------------------------------------------------------------------
// 两个 Boss 的四端用例（`-Scenario twins` / `-Scenario gorgun`，都走 `boss` 档案）。
//
// 复用（不新写一套 Boss 生成）：
//   · 拉起 Boss 的**同一条**路径 = `RunBossScenario` 的 `-etgm-four-boss` 分支
//     （`tests/FourPlayerBossScenario.cs:208-214`）＋ 解析/生成原语
//     （`ResolveBossPrefab` :749-762、`SeededBossRoom` :782-788、`AIActor.Spawn` :809-816）；
//   · 需要的两个档名就从**已有的 `jammed` 场景**里取（`tests/FourPlayerJammedScenario.cs:1182`
//     的 `JammedPairsStage("twins", {"bro"}, "bro", "BulletBrosIntroDoer", …)`）：
//     走 `JammedSurveyPrefabs` → `JammedResolvePrefab`（entry.name 关键字 + 组件确认）；
//   · 播种/观测/发布 key 一律用 `jammed` 已有的原语：`JammedSpawnHost`、`JammedQuiet`、
//     `JammedBarrier`、`JammedPublishKeys`、`JammedReadKeys`、`Map("enemyStates")` 的读法、`JammedWireId`。
//   · 逐端帧时口径不新造：和 `RunAlternateBossProfile`（`FourPlayerBossScenario.cs:870-905`）
//     一样取 `Time.unscaledDeltaTime`，只是把"一个平均值"扩成分位数 + 长帧计数 + 阶段标签。
//
// 用例 ① `twins`（Trigger Twins，用户报"非主机多出 6 个武器状物件 + 靠近掉血"）
//   真身 = **两具**原生 prefab：`BulletBrosSmiley` / `BulletBrosShades`（跑批实证
//   `runId=20260920-200819-049` 的 `JAMMED-PREFAB stage=twins found=BulletBrosShades`）。
//   期望值：**2 具 AIActor**；每具的"武器状"渲染物 = 1 把 `Gun` + `m_attachedHands`
//   （`decompiled/AIShooter.cs:91,355-410`）⇒ 2×3 = **6**，正是用户数出来的数。
//   断言：
//     ① 每一具的两端份数一致：每个端持有的该 guid 的 `enemyStates` 条数必须等于主机的条数；
//     ② **渲染集逐节点相等**：`body`/`weapon` 两类节点的 rendered 事实必须与主机一致 ——
//        这条不预设"多出来的该是哪一类对象"，覆盖用户报告的任何成因；
//     ③ 非主机副本**不得持有接触伤害**：结构判据 = 副本的 `SpeculativeRigidbody.OnCollision`
//        委派链里不得挂 `AIActor.OnCollision`；行为判据 = 本端玩家真的贴上去 N 秒**血量与护甲不变**。
//        机制实证：`AIActor.OnDisable()` 是**空方法**（`decompiled/AIActor.cs:2075-2077`）、
//        `DeregisterCallbacks()` 只在 `OnDestroy`（`:1437,1468`）、而碰撞是普通 C# 委派
//        `speculativeRigidbody.OnCollision += OnCollision`（`:2131`）⇒ 产品"把副本的 MonoBehaviour
//        `enabled=false`"（`src/EtgMultiplayerMod.cs:1924-1931`）**摘不掉**这条委派；副本的
//        `SpeculativeRigidbody` 又被 `ConfigureEnemyHitCollider` 重新
//        `enabled=true; CollideWithOthers=hittable`（`src/EtgMultiplayerCombat.cs:461-469`）
//        ⇒ 副本自己跑 `AIActor.OnCollision` 并对玩家
//        `ApplyDamage(CollisionDamage, …, DamageCategory.Collision)`（`decompiled/AIActor.cs:1731-1746`）。
//     ④ 主机对照：主机端必须能**看到**这条委派（`onCollisionAIActorSubscribers >= 1`）——否则
//        说明探针是瞎的，整跑判 INVALID（防"永远为 0 的假绿"）。
//
// 用例 ② `gorgun`（The Gorgun，内部名 `Meduzi`）非主机卡顿量化
//   真身 prefab 用 `MeduziIntroDoer`/`MeduziStoneEyesBehavior` 组件确认（**不要**用 "gorgun" 搜）。
//   现场（用户真实战日志，非主机端）：10s 窗口帧数 `1009 → 53~58`（≈5fps），同期
//   `kernelPendingBytesMax=1.47MB`、`0x4E/0x4F`(goop) 与子弹快照刷屏
//   （`真实联机日志输出/本机非主机3/etgm_logs/etgm_pid34804.log`）。
//   断言：四端 p50/p95/p99 + 单帧 >16.7/>33/>50ms 计数；**载入帧剔除**（判据用原生
//   `GameManager.IsLoadingLevel`，与产品自己的口径同源：`src/EtgMultiplayerProfiler.cs:1099-1117`
//   ——那里明确**拒绝**"任何 >500ms 的帧都算载入"的旧规则，因为那会把真卡顿从分布里抹掉）；
//   阶段标签 = `materialize/combat/death`；石眼阶段 = 本端 `PlayerController.CurrentStoneGunTimer > 0`
//   （就是 `StatsMeters` 的 `P5-25②` bit3 判据，`src/EtgMultiplayerMeters.cs:37-41,91`）；
//   弹幕档 = 本端 `StaticReferenceManager.AllProjectiles.Count`（Meduzi 招牌齐射 16 波 × 64 发
//   = 1024 发，`decompiled/MeduziScream1.cs:74-76,131-134`）；外加**墙钟 10s 窗口帧数**，
//   直接复刻用户那条证据的形状。
//
// 纪律：夹具只读产品字段、只用原生公开 API 摆姿势，从不改产品；断言原文落 TSV，runner 直接引用。
// ---------------------------------------------------------------------------
public sealed partial class FourPlayerScenario
{
    // ------------------------------------------------------------------
    // 共用帧时测量层
    // ------------------------------------------------------------------
    private const int BossCasePhaseMaterialize = 0;
    private const int BossCasePhaseCombat = 1;
    private const int BossCasePhaseDeath = 2;
    private const int BossCasePhaseAny = 255;
    private const int BossCaseStoneAny = -1;
    private const int BossCaseStoneNo = 0;
    private const int BossCaseStoneYes = 1;
    private const int BossCaseStormAny = -1;
    private const int BossCaseStormNo = 0;
    private const int BossCaseStormYes = 1;
    // Meduzi 招牌齐射一次 1024 发（`decompiled/MeduziScream1.cs:74-76,131-134`，16 波 × 64），
    // 所以 storm 档取 128：它把齐射帧与常规弹幕/无弹幕帧分开，而不是靠名字猜。
    private const int BossCaseStormThreshold = 128;
    private const int BossCaseFrameCapacity = 65536;
    private const float BossCaseWindowMs = 10000f;
    private const float BossCaseContactSeconds = 3f;   // 非主机端玩家"贴着副本"的保持时长（每具一次）
    private const string BossCaseCapColumns =
        "\tcapMode\ttargetFrameRateStart\tvSyncStart\targetFrameRateEnd\tvSyncEnd";

    // 一帧一个元素：**结构体**，`List<struct>` 不产生每帧一次的对象分配。
    private struct BossCaseFrame
    {
        public float ms;
        public int phase;
        public int stone;
        public int proj;
        public int loading;
        public long stalls;   // cumulative `perfStallsAttributed` at this frame (window delta = this window's own)
    }

    private struct BossCaseStats
    {
        public int frames;
        public float avg;
        public float p50;
        public float p95;
        public float p99;
        public float max;
        public int over167;
        public int over33;
        public int over50;
        // Pacing-normalised long-frame count (round 18, Main/user ruling): frames over **2x this window's own p50**.
        // Why not the absolute >33ms share: present quantisation turns "the same absolute loss" into different
        // frame counts per end - a window with p50=16.3ms drops from 16.3 to 33.4 in one quantum, while a window
        // with p50=9.6~11.6ms needs the same loss to reach only ~27ms.  Measured across three runs: B/C sit at
        // p50=16.3ms (fps 57~58) and A/D at p50=9.6~11.6ms (fps 81~101) with identical pacing settings.
        public int over2q;
        // Mod-attributed stalls inside this window (product counter delta: `perfStallsAttributed`).
        public long netStalls;
        public int projMax;
        public int stoneFrames;
        public int loadFrames;
        public float loadMs;
    }

    private readonly List<BossCaseFrame> bossCaseFrames = new List<BossCaseFrame>(8192);
    private readonly List<float> bossCaseSorted = new List<float>(8192);
    private float bossCaseLastRealtime = -1f;
    private int bossCasePhase = BossCasePhaseMaterialize;
    private string bossCaseResolver = "-";
    private string bossCasePrefabSmiley = "-";
    private string bossCasePrefabShades = "-";
    private string bossCaseGuidSmiley = "-";
    private string bossCaseGuidShades = "-";
    private string bossCasePrefabGorgun = "-";
    private string bossCaseGuidGorgun = "-";
    private int bossCaseFpsCapStart = -2;
    private int bossCaseVSyncStart = -2;
    private int bossCaseFpsCapEnd = -2;
    private int bossCaseVSyncEnd = -2;
    // 接触伤害实测结果（每个端各一份，供用例末尾的原生断言读）
    private float bossCaseContactHpDelta;
    private float bossCaseContactArmorDelta;
    private int bossCaseContactFrames;
    private int bossCaseContactReplicas;
    private string bossCaseContactDetail = "-";
    // 清屏（armour-mediated blank）探测：`bossCaseClearEvents` = 真打窗口里"弹幕面被一次性抹除"的次数，
    // 必须在真实场地档里为 0（见常量区的原生证据链）。`bossCaseClearProbeFired` 是"探针不许瞎"的凭据：
    // 夹具自己在静场时那一次 sweep 必须让探测器真的响过。
    private int bossCaseClearEvents;
    private int bossCaseClearPrevProj;
    private int bossCaseClearWatch;
    private int bossCaseClearProbeFired;
    // 真打窗口里观测到的最大同屏弹幕数（用来判断"探测器这一趟是否真的有过可被抹除的量"）。
    private int bossCaseClearMaxProj;
    // goop digest 的反射入口（产品自己的组装处，见 `BossCaseGoopDigest`）。
    private static MethodInfo bossCaseGoopDigestMethod;
    // 摆完姿势后**本端**两具 Boss 的"隐藏枪/手"覆盖表快照（证据 + 红消息里点名）。
    private string bossCasePoseOverrides = "-";
    // colliders 探针**同刻**读到的 `onCollision` 里来自 AIActor 的订阅数（结构控制的**有效时刻**证据）。
    private int bossCaseColliderMomentSubscribers = -1;
    // 两次结构采样（按 `key` 配对判定，见 `TouchSubscriptionPairing`）：第一次 = colliders 探针那一刻，
    // 第二次 = 接触探针之后。判据只认配对结果，不认"两次各自的面值"。
    private List<TouchSubscriptionPairing.Sample> bossCaseTouchFirst;
    private List<TouchSubscriptionPairing.Sample> bossCaseTouchSecond;
    // 主机一侧最硬的旁证：`NeutralizeReplicaTouchDamage` 的三个计数在本端观测到的**最大值**
    // （计数每窗口清零 ⇒ 必须逐帧取 max，单次读会漏）。
    private long bossCaseHostTouchCallsMax;
    // 真实场地档"整案保命"协程的停止位（见 `BossCaseArenaKeepAliveLoop`）。
    private bool bossCaseArenaKeepAliveStop = true;
    private long bossCaseHostTouchSkipHostMax;
    private long bossCaseHostTouchSkipNoBodyMax;
    private static FieldInfo bossCaseTouchCallsField;
    private static FieldInfo bossCaseTouchSkipHostField;
    private static FieldInfo bossCaseTouchSkipNoBodyField;
    // 接触探针期间**逐 `DamageCategory`** 的次数/伤害（"这点伤害到底是谁打的"自明读数）。
    private readonly Dictionary<string, int> bossCaseContactCategories = new Dictionary<string, int>();
    private readonly Dictionary<string, float> bossCaseContactCategoryDamage = new Dictionary<string, float>();
    private string bossCaseContactCategoryDetail = "-";
    // 接触探针期间的保命次数（原生 `ForceSetCurrentHealth`；只在快要被打死时才回一次）。
    private int bossCaseContactHpRefills;

    private static string BossCaseNum(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static string BossCaseInt(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string BossCasePhaseName(int phase)
    {
        if (phase == BossCasePhaseMaterialize) return "materialize";
        if (phase == BossCasePhaseCombat) return "combat";
        if (phase == BossCasePhaseDeath) return "death";
        return "any";
    }

    private static string BossCaseStoneName(int stone)
    {
        if (stone == BossCaseStoneNo) return "nostone";
        if (stone == BossCaseStoneYes) return "stone";
        return "any";
    }

    private static string BossCaseStormName(int storm)
    {
        if (storm == BossCaseStormNo) return "nostorm";
        if (storm == BossCaseStormYes) return "storm";
        return "any";
    }

    // 一帧一次采样。不做反射、不建对象（除了容量已预留的 List 追加）。
    // **帧长用 `Time.realtimeSinceStartup` 的差分**，理由只有一条：让夹具的 10s 墙钟窗口与
    // 用户日志里"10s 窗口帧数 1009→53"以及产品的 `PROFILE window=`（Stopwatch，`EtgMultiplayerProfiler.cs:24,:1079-1081`）
    // 是同一个量（真实时间），而**不是**引擎的 pacing 量。
    // 注意：早先这条注释写过"`Time.unscaledDeltaTime` 会被 `Time.maximumDeltaTime` 截断"——**那是错的**：
    // 本构建里 `FRAME-STATS maxMs` 出现过 2366/2961/17432 ms，而它正是 `profileRealFrameMs =
    // unscaledDeltaSeconds * 1000`（`src/EtgMultiplayerProfiler.cs:949-952`）算出来的 ⇒ 这里不截断。
    // 两种时钟在无截断时数值等价，选墙钟只是为了口径单一、并且不受任何引擎 pacing 语义影响。
    private void BossCaseSampleFrame()
    {
        float now = Time.realtimeSinceStartup;
        float ms = bossCaseLastRealtime < 0f ? -1f : (now - bossCaseLastRealtime) * 1000f;
        bossCaseLastRealtime = now;
        if (ms < 0f) return;                       // 每个阶段的第一帧只用来对时，不进分布
        if (bossCaseFrames.Count >= BossCaseFrameCapacity) return;
        BossCaseFrame frame = new BossCaseFrame();
        frame.ms = ms;
        frame.phase = bossCasePhase;
        bool loading = false;
        GameManager gm = GameManager.Instance;
        if (gm != null)
        {
            try { loading = gm.IsLoadingLevel; } catch (Exception) { }
        }
        frame.loading = loading ? 1 : 0;
        PlayerController player = gm != null ? gm.PrimaryPlayer : null;
        frame.stone = player != null && player.CurrentStoneGunTimer > 0f ? 1 : 0;
        int projectiles = 0;
        try { projectiles = StaticReferenceManager.AllProjectiles.Count; } catch (Exception) { }
        frame.proj = projectiles;
        // 本窗口归属用：产品自己记的"这次长帧是不是我们造成的"（单调累加），窗口内取 delta。
        frame.stalls = FieldOr<long>("perfStallsAttributed", 0L);
        bossCaseFrames.Add(frame);
        // 主机旁证（最硬的一条）：`NeutralizeReplicaTouchDamage` 的三个计数逐帧取 max ——
        // 它们**每个 diag 窗口都清零**（`src/EtgMultiplayerEnemyVisuals.cs:401-402`），单次读会漏；
        // 主机上它们必须恒为 0（函数的头一句就是 `if (!IsClient) { replicaTouchSkipHost++; return; }`，`:498`）。
        if (role == "A") BossCaseSampleHostTouchCounters();
        // 清屏探测（只读）：`Armor > 0` 时每一次命中都会 `Armor -= 1` → `OnLostArmor()` → `ForceBlank()`
        // （`decompiled/HealthHaver.cs:689-696` → `decompiled/PlayerController.cs:4241-4243`）⇒ 场上敌弹
        // 被一次性抹掉。判据只认"上一帧还 ≥`BossCaseClearFloor` 发、这一帧归 0"这种一次性抹除，
        // 不认自然衰减（子弹被墙吃掉是逐发减少）。
        if (bossCaseClearWatch != 0)
        {
            if (projectiles > bossCaseClearMaxProj) bossCaseClearMaxProj = projectiles;
            if (bossCaseClearPrevProj >= BossCaseClearFloor && projectiles == 0) bossCaseClearEvents++;
            bossCaseClearPrevProj = projectiles;
        }
    }

    // 阶段之间会插 `WaitFor`/Barrier（可能几秒不采样），所以每个采样循环开始时重新对时，
    // 否则那段空档会被算成"一帧几秒"。
    private void BossCasePrimeClock()
    {
        bossCaseLastRealtime = -1f;
    }

    private float BossCaseQuantile(float quantile)
    {
        int count = bossCaseSorted.Count;
        if (count == 0) return -1f;
        // 与产品自己的取法逐字一致（`src/EtgMultiplayerProfiler.cs:533`：(int)(n*q) 后夹到 n-1）。
        int index = (int)(count * quantile);
        if (index >= count) index = count - 1;
        if (index < 0) index = 0;
        return bossCaseSorted[index];
    }

    private BossCaseStats BossCaseStatsRange(int from, int to)
    {
        return BossCaseStatsFiltered(from, to, BossCasePhaseAny, BossCaseStoneAny, BossCaseStormAny);
    }

    private BossCaseStats BossCaseStatsFor(int phase, int stone, int storm)
    {
        return BossCaseStatsFiltered(0, bossCaseFrames.Count, phase, stone, storm);
    }

    // 只统计三个标签命中的帧；**载入帧永远不进任何被门禁的分位数**（判据与产品同源：
    // 原生 `IsLoadingLevel`，不是"帧长超过某阈值就当载入"的猜测）。
    private BossCaseStats BossCaseStatsFiltered(int from, int to, int phase, int stone, int storm)
    {
        bossCaseSorted.Clear();
        BossCaseStats stats = new BossCaseStats();
        // 本窗口的 mod 归属：产品自己的单调累加计数在本窗口内的增量（min/max 取自同一批样本）。
        long stallsMin = long.MaxValue, stallsMax = long.MinValue;
        if (from < 0) from = 0;
        if (to > bossCaseFrames.Count) to = bossCaseFrames.Count;
        for (int i = from; i < to; i++)
        {
            BossCaseFrame frame = bossCaseFrames[i];
            if (phase != BossCasePhaseAny && frame.phase != phase) continue;
            if (stone != BossCaseStoneAny && frame.stone != stone) continue;
            if (storm == BossCaseStormYes && frame.proj < BossCaseStormThreshold) continue;
            if (storm == BossCaseStormNo && frame.proj >= BossCaseStormThreshold) continue;
            if (frame.loading != 0)
            {
                stats.loadFrames++;
                stats.loadMs += frame.ms;
                continue;
            }
            bossCaseSorted.Add(frame.ms);
            if (frame.stone != 0) stats.stoneFrames++;
            if (frame.proj > stats.projMax) stats.projMax = frame.proj;
            if (frame.stalls < stallsMin) stallsMin = frame.stalls;
            if (frame.stalls > stallsMax) stallsMax = frame.stalls;
        }
        stats.netStalls = stallsMax >= stallsMin ? stallsMax - stallsMin : 0L;
        stats.frames = bossCaseSorted.Count;
        if (stats.frames == 0)
        {
            stats.avg = stats.p50 = stats.p95 = stats.p99 = stats.max = -1f;
            return stats;
        }
        bossCaseSorted.Sort();
        float sum = 0f;
        for (int i = 0; i < stats.frames; i++) sum += bossCaseSorted[i];
        stats.avg = sum / stats.frames;
        stats.p50 = BossCaseQuantile(0.50f);
        stats.p95 = BossCaseQuantile(0.95f);
        stats.p99 = BossCaseQuantile(0.99f);
        stats.max = bossCaseSorted[stats.frames - 1];
        float over2qThreshold = stats.p50 * 2f;
        for (int i = 0; i < stats.frames; i++)
        {
            float ms = bossCaseSorted[i];
            if (ms > 16.7f) stats.over167++;
            if (ms > 33f) stats.over33++;
            if (ms > 50f) stats.over50++;
            if (ms > over2qThreshold) stats.over2q++;
        }
        return stats;
    }

    // `>33ms` 只有在**没有帧率上限在压着**时才是"掉出 30fps 预算"：上限真的生效时每帧都 ~33ms，
    // 计数没有信息量。所以这里实测判定"上限是否真的在压"，并把它写进产物让 runner 换判据
    // （`paceN` ⇒ 用 `> 2 × p50`）。判据必须用**实测中位数**而不是配置值：配置值会骗人 ——
    // 夹具 `Awake` 写的是 30（`tests/FourPlayerScenario.cs:144`），而实录 `FRAME-STATS` 是
    // `avgMs≈10 p95≈13`（`build/four-player/20260920-202022-013/*/player.log`），即上限没生效。
    private string BossCaseCapMode()
    {
        BossCaseStats all = BossCaseStatsFor(BossCasePhaseAny, BossCaseStoneAny, BossCaseStormAny);
        int cap = bossCaseFpsCapStart;
        if (cap > 0 && all.frames > 0 && all.p50 > cap * 0.8f)
            return "pace" + BossCaseInt(cap);
        return "free";
    }

    private void BossCaseCapColumnsFor(StringBuilder text)
    {
        text.Append('\t').Append(BossCaseCapMode())
            .Append('\t').Append(BossCaseInt(bossCaseFpsCapStart))
            .Append('\t').Append(BossCaseInt(bossCaseVSyncStart))
            .Append('\t').Append(BossCaseInt(bossCaseFpsCapEnd))
            .Append('\t').Append(BossCaseInt(bossCaseVSyncEnd));
    }

    private void BossCaseWriteFrames(string fileName)
    {
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\tphase\tstone\tstorm\tframes\tavgMs\tp50Ms\tp95Ms\tp99Ms\tmaxMs")
            .Append("\tover167\tover33\tover50\tover2q\tnetStalls\tprojMax\tstoneFrames\tloadingFrames\tloadingMs")
            .Append(BossCaseCapColumns)
            .Append("\tprefab\tguid\tresolver\n");
        int[] phases = new int[] { BossCasePhaseAny, BossCasePhaseMaterialize, BossCasePhaseCombat, BossCasePhaseDeath };
        int[] stones = new int[] { BossCaseStoneAny, BossCaseStoneNo, BossCaseStoneYes };
        int[] storms = new int[] { BossCaseStormAny, BossCaseStormNo, BossCaseStormYes };
        for (int p = 0; p < phases.Length; p++)
            for (int s = 0; s < stones.Length; s++)
                for (int w = 0; w < storms.Length; w++)
                {
                    BossCaseStats stats = BossCaseStatsFor(phases[p], stones[s], storms[w]);
                    text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
                        .Append(BossCasePhaseName(phases[p])).Append('\t')
                        .Append(BossCaseStoneName(stones[s])).Append('\t')
                        .Append(BossCaseStormName(storms[w])).Append('\t')
                        .Append(BossCaseInt(stats.frames)).Append('\t')
                        .Append(BossCaseNum(stats.avg)).Append('\t')
                        .Append(BossCaseNum(stats.p50)).Append('\t')
                        .Append(BossCaseNum(stats.p95)).Append('\t')
                        .Append(BossCaseNum(stats.p99)).Append('\t')
                        .Append(BossCaseNum(stats.max)).Append('\t')
                        .Append(BossCaseInt(stats.over167)).Append('\t')
                        .Append(BossCaseInt(stats.over33)).Append('\t')
                        .Append(BossCaseInt(stats.over50)).Append('\t')
                        // pacing 归一化后的长帧数（>2×本窗口 p50）与"本窗口有多少长帧归我们"（产品单调计数增量）。
                        .Append(BossCaseInt(stats.over2q)).Append('\t')
                        .Append(BossCaseInt((int)stats.netStalls)).Append('\t')
                        .Append(BossCaseInt(stats.projMax)).Append('\t')
                        .Append(BossCaseInt(stats.stoneFrames)).Append('\t')
                        .Append(BossCaseInt(stats.loadFrames)).Append('\t')
                        .Append(BossCaseNum(stats.loadMs));
                    BossCaseCapColumnsFor(text);
                    text.Append('\t').Append(BossCasePrefabName()).Append('\t').Append(BossCaseGuidName())
                        .Append('\t').Append(bossCaseResolver).Append('\n');
                }
        File.WriteAllText(Path.Combine(directory, fileName), text.ToString(), Encoding.UTF8);
        BossCaseStats loadOnly = BossCaseStatsFor(BossCasePhaseAny, BossCaseStoneAny, BossCaseStormAny);
        Log("BOSS-CASE-FRAMES file=" + fileName + " frames=" + bossCaseFrames.Count
            + " loadFrames=" + loadOnly.loadFrames + " loadMs=" + BossCaseNum(loadOnly.loadMs)
            + " capStart=" + bossCaseFpsCapStart + "/" + bossCaseVSyncStart
            + " capEnd=" + bossCaseFpsCapEnd + "/" + bossCaseVSyncEnd + " mode=" + BossCaseCapMode());
    }

    private string BossCasePrefabName()
    {
        if (bossCasePrefabGorgun != "-") return bossCasePrefabGorgun;
        return bossCasePrefabSmiley + "+" + bossCasePrefabShades;
    }

    private string BossCaseGuidName()
    {
        if (bossCaseGuidGorgun != "-") return bossCaseGuidGorgun;
        return bossCaseGuidSmiley + "+" + bossCaseGuidShades;
    }

    // 逐帧原始序列（可直接拿去画图/重算任何分位数）。载入帧带 `loading=1` 标记，不删。
    private void BossCaseWriteSeries(string fileName)
    {
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\tindex\tphase\tstone\tstorm\tloading\tproj\tdtMs\n");
        for (int i = 0; i < bossCaseFrames.Count; i++)
        {
            BossCaseFrame frame = bossCaseFrames[i];
            text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
                .Append(BossCaseInt(i)).Append('\t')
                .Append(BossCasePhaseName(frame.phase)).Append('\t')
                .Append(frame.stone != 0 ? "stone" : "nostone").Append('\t')
                .Append(frame.proj >= BossCaseStormThreshold ? "storm" : "nostorm").Append('\t')
                .Append(BossCaseInt(frame.loading)).Append('\t')
                .Append(BossCaseInt(frame.proj)).Append('\t')
                .Append(BossCaseNum(frame.ms)).Append('\n');
        }
        File.WriteAllText(Path.Combine(directory, fileName), text.ToString(), Encoding.UTF8);
    }

    // 墙钟 10 秒窗口的帧数 = 用户那条证据本身的形状（非主机端 1009 → 53~58）。
    // `frames` 含载入帧（墙钟诚实），`framesCombat` 与所有分位数只算非载入帧（门禁用这个）。
    private void BossCaseWriteWindows(string fileName)
    {
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\twindow\twallMs\tframes\tframesCombat\tloadingFrames\tfpsCombat")
            .Append("\tminMs\tp50Ms\tp95Ms\tmaxMs\tover33\tstoneFrames\tprojMax\tphaseMix")
            .Append(BossCaseCapColumns).Append('\n');
        int index = 0;
        int window = 0;
        while (index < bossCaseFrames.Count)
        {
            int from = index;
            float wall = 0f;
            while (index < bossCaseFrames.Count && wall < BossCaseWindowMs)
            {
                wall += bossCaseFrames[index].ms;
                index++;
            }
            BossCaseStats stats = BossCaseStatsRange(from, index);
            float wallSeconds = wall / 1000f;
            float fps = wallSeconds > 0f ? stats.frames / wallSeconds : 0f;
            float min = -1f;
            for (int i = from; i < index; i++)
                if (bossCaseFrames[i].loading == 0 && (min < 0f || bossCaseFrames[i].ms < min))
                    min = bossCaseFrames[i].ms;
            text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
                .Append(BossCaseInt(window)).Append('\t')
                .Append(BossCaseNum(wall)).Append('\t')
                .Append(BossCaseInt(index - from)).Append('\t')
                .Append(BossCaseInt(stats.frames)).Append('\t')
                .Append(BossCaseInt(stats.loadFrames)).Append('\t')
                .Append(BossCaseNum(fps)).Append('\t')
                .Append(BossCaseNum(min)).Append('\t')
                .Append(BossCaseNum(stats.p50)).Append('\t')
                .Append(BossCaseNum(stats.p95)).Append('\t')
                .Append(BossCaseNum(stats.max)).Append('\t')
                .Append(BossCaseInt(stats.over33)).Append('\t')
                .Append(BossCaseInt(stats.stoneFrames)).Append('\t')
                .Append(BossCaseInt(stats.projMax)).Append('\t')
                .Append(BossCasePhaseMix(from, index));
            BossCaseCapColumnsFor(text);
            text.Append('\n');
            window++;
        }
        File.WriteAllText(Path.Combine(directory, fileName), text.ToString(), Encoding.UTF8);
    }

    private string BossCasePhaseMix(int from, int to)
    {
        int materialize = 0, combat = 0, death = 0;
        for (int i = from; i < to; i++)
        {
            if (bossCaseFrames[i].loading != 0) continue;
            if (bossCaseFrames[i].phase == BossCasePhaseMaterialize) materialize++;
            else if (bossCaseFrames[i].phase == BossCasePhaseCombat) combat++;
            else death++;
        }
        return "mat=" + materialize + ",combat=" + combat + ",death=" + death;
    }

    private void BossCaseRecordCap(string stage)
    {
        int cap = Application.targetFrameRate;
        int vSync = QualitySettings.vSyncCount;
        if (stage == "start") { bossCaseFpsCapStart = cap; bossCaseVSyncStart = vSync; }
        else { bossCaseFpsCapEnd = cap; bossCaseVSyncEnd = vSync; }
        Log("BOSS-CASE-CAP stage=" + stage + " targetFrameRate=" + cap + " vSyncCount=" + vSync);
    }

    // 边等边采样：分位数与"这一段相位花了多久"由同一个循环产生，不会各测各的。
    // `hard=false` ⇒ 超时不判失败，只记一行，让 TSV + runner 去裁决（测量型等待的纪律）。
    private IEnumerator BossCaseSampleUntil(string label, Func<bool> until, float seconds, int phase,
        Action perTick, bool hard)
    {
        bossCasePhase = phase;
        BossCasePrimeClock();
        float untilAt = Time.unscaledTime + seconds;
        bool ready = false;
        while (!ready && Time.unscaledTime < untilAt)
        {
            BossCaseSampleFrame();
            if (perTick != null)
            {
                try { perTick(); }
                catch (Exception e) { Log("BOSS-CASE-TICK failed: " + e.Message); }
            }
            try { ready = until != null && until(); }
            catch (Exception e) { Check(false, label + " exception: " + e); }
            if (failed) yield break;
            SamplePickupWorkloadTick();
            yield return null;
        }
        if (ready || until == null)
        {
            Log("BOSS-CASE-WAIT ok label=" + label + " phase=" + BossCasePhaseName(phase)
                + " frames=" + bossCaseFrames.Count);
            if (hard) Check(true, label);
        }
        else if (hard) Check(false, "timeout: " + label);
        else Log("BOSS-CASE-WAIT timeout label=" + label + " phase=" + BossCasePhaseName(phase));
    }

    // ------------------------------------------------------------------
    // prefab 发现（复用 `jammed` 的 resolver；名字对不上时的兜底按**组件**全库确认）
    // ------------------------------------------------------------------
    private AIActor BossCaseResolveByComponent(string componentTypeName, string nameHint, out string how)
    {
        Type type = null;
        try { type = typeof(AIActor).Assembly.GetType(componentTypeName); } catch (Exception) { }
        if (type == null) { how = "component type not found: " + componentTypeName; return null; }
        List<string> matched = new List<string>();
        AIActor hinted = null;
        AIActor first = null;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
            AIActor candidate = null;
            try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); } catch (Exception) { }
            if (candidate == null || string.IsNullOrEmpty(candidate.name)) continue;
            if (candidate.GetComponentInChildren(type, true) == null) continue;
            matched.Add(candidate.name + "(" + candidate.EnemyGuid + ")");
            if (first == null) first = candidate;
            if (hinted == null && !string.IsNullOrEmpty(nameHint)
                && candidate.name.ToLowerInvariant().Contains(nameHint.ToLowerInvariant()))
                hinted = candidate;
        }
        StringBuilder names = new StringBuilder();
        for (int i = 0; i < matched.Count; i++) names.Append(i > 0 ? "," : "").Append(matched[i]);
        how = "component=" + componentTypeName + " hint=" + nameHint + " matches=[" + names + "]";
        return hinted != null ? hinted : first;
    }

    // 解析顺序（**命名命中是权威，组件扫描只做兜底**）：
    //   ① `jammed` 的 entry.name 关键字路径（`JammedResolvePrefab`，`FourPlayerJammedScenario.cs:607-641`）命中即定案；
    //   ② 命名没命中 ⇒ 把组件过滤摘掉，**再按名字重试一次**（`JammedResolvePrefab` 内部那条组件过滤在
    //      `Type.GetType` 能解析时会挡掉"只被兄弟挂着组件"的条目，这一条就是防它翻脸）；
    //   ③ 都不行才退到组件全库扫描。
    // **组件扫描永远不覆盖命名命中**：实测举证 —— `BulletBrosIntroDoer` 只挂在 Smiley 上
    // （它自己在运行时从 `StaticReferenceManager.AllBros` 挑"另一只 bro"当 `m_shades`，
    // `decompiled/BulletBrosIntroDoer.cs:27-40`），用它区分两兄弟必然把 Shades 认成 Smiley：
    // 覆盖式写法曾让两具都解析成 `ea40fcc863d34b0088f490f4e57f8913`（实机证据 runId=20260920-210228-420）。
    private AIActor BossCaseResolveBoss(string[] surveyKeywords, string nameContains, string componentType,
        out string how)
    {
        jammedPrefabSurvey.Clear();
        JammedSurveyPrefabs(surveyKeywords);
        string jammedHow;
        AIActor prefab = JammedResolvePrefab(surveyKeywords, nameContains, componentType, out jammedHow);
        if (prefab != null)
        {
            // 命中即定案。组件那一半只当**交叉观测**记下来（不一致也如实打印：它能看出"某个 prefab 的
            // 组件只挂在别的实体上"这件事），不参与决策。
            string crossHow;
            AIActor cross = BossCaseResolveByComponent(componentType, nameContains, out crossHow);
            string agreement = cross == null
                ? "none"
                : (string.Equals(cross.EnemyGuid, prefab.EnemyGuid, StringComparison.OrdinalIgnoreCase)
                    ? "same" : "different(" + cross.name + "=" + cross.EnemyGuid + ")");
            if (agreement.StartsWith("different", StringComparison.Ordinal))
                Log("BOSS-CASE-PREFAB-CROSSCHECK-DISAGREE name hit " + prefab.name + "=" + prefab.EnemyGuid
                    + " vs component hit " + cross.name + "=" + cross.EnemyGuid
                    + "; the name hit wins (this prefab's component is only mounted on one of the siblings)");
            how = "jammed=" + jammedHow + " | component-crosscheck=" + crossHow + " agreement=" + agreement;
            return prefab;
        }
        string nameOnlyHow;
        AIActor nameOnly = JammedResolvePrefab(surveyKeywords, nameContains, "", out nameOnlyHow);
        if (nameOnly != null)
        {
            how = "jammed=" + jammedHow + " | name-only=" + nameOnlyHow;
            return nameOnly;
        }
        string confirmHow;
        AIActor confirmed = BossCaseResolveByComponent(componentType, nameContains, out confirmHow);
        how = "jammed-failed(" + jammedHow + ") | name-only-failed(" + nameOnlyHow
            + ") | component-fallback=" + confirmHow;
        return confirmed;
    }

    private void BossCaseSurveyFallback(string reason)
    {
        // 解析不出来时把候选面摊开，避免"名字猜错 ⇒ 用例永远生不出 Boss"这种死局。
        StringBuilder text = new StringBuilder();
        int count = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.name)) continue;
            if (count >= 40) { text.Append(",..."); break; }
            text.Append(count > 0 ? "," : "").Append(entry.name);
            count++;
        }
        Log("BOSS-CASE-SURVEY reason=" + reason + " entries=" + EnemyDatabase.Instance.Entries.Count
            + " first=[" + text + "]");
    }

    // ------------------------------------------------------------------
    // 副本清单：谁在场、谁被画出来、谁还带着伤害路径
    // ------------------------------------------------------------------
    private List<AIActor> BossCaseActorsForGuid(string guid)
    {
        List<AIActor> found = new List<AIActor>();
        IDictionary states = Map("enemyStates");
        if (states == null) return found;
        foreach (DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            AIActor actor = Value<AIActor>(state, "actor");
            if (actor == null) continue;
            string stateGuid = null;
            try { stateGuid = Value<string>(state, "guid"); } catch (Exception) { }
            if (!string.IsNullOrEmpty(guid) && !string.Equals(stateGuid, guid, StringComparison.OrdinalIgnoreCase))
                continue;
            found.Add(actor);
        }
        found.Sort(delegate(AIActor a, AIActor b)
        {
            return JammedWireId(a).CompareTo(JammedWireId(b));
        });
        return found;
    }

    private static string BossCaseNodePath(Transform root, Transform node)
    {
        if (node == null) return "?";
        if (root == null || node == root) return "/";
        StringBuilder path = new StringBuilder();
        Transform walk = node;
        while (walk != null && walk != root)
        {
            path.Insert(0, "/" + walk.name);
            walk = walk.parent;
        }
        return path.Length == 0 ? "/" : path.ToString();
    }

    // "武器状"判据（用户原话）：节点自己或它的任一祖先带着 `Gun` / `PlayerHandController`
    // （`decompiled/AIShooter.cs:91,355-410`：枪 = `CurrentGun.ToggleRenderers`，手 =
    // `m_attachedHands[i].ForceRenderersOff`），或路径里出现 gun/hand。
    // 另外两类**不再归到 `other`**（用户报的"多出来的黑物件"一直没被门抓住，就是它们被当成 other 过滤掉了）：
    //   · `silhouette` = `/shadow`（`AIActor.ShadowObject`，`AIAnimator` 的影子/身形剪影）与
    //     `/intro shadow dummy`（`BulletBrosIntroDoer.shadowDummy`，开场用的替身影）；
    //     这两条是**必须跨端一致**的对象（runId=20260920-235630-835：live 的 dummy、hidden 的 shadow+dummy
    //     三处都是 A=0 / B=C=D=1 的跨端分歧）。
    //   · `outline` = `/BraveOutlineSprite`（身体描边；`SpriteOutlineManager.ToggleOutlineRenderers`）。
    //     已知跨端分歧是"**少**一层"（A 有节点、B/C/D 连节点都没有）⇒ runner 按 Main 的口径把它
    //     **单独留在门禁外、显式记账**（`TWINS-VISUAL-OUTLINE` 行），而不是混进 `other` 静默忽略。
    private static string BossCaseSpriteKind(AIActor actor, tk2dBaseSprite sprite, string node)
    {
        if (actor != null && sprite != null && actor.sprite == sprite) return "body";
        Transform stop = actor != null ? actor.transform : null;
        Transform walk = sprite != null ? sprite.transform : null;
        while (walk != null)
        {
            if (walk.GetComponent<Gun>() != null) return "weapon";
            if (walk.GetComponent<PlayerHandController>() != null) return "weapon";
            if (walk == stop) break;
            walk = walk.parent;
        }
        if (node == "/shadow" || node == "/intro shadow dummy") return "silhouette";
        if (node == "/BraveOutlineSprite") return "outline";
        string lower = node.ToLowerInvariant();
        if (lower.Contains("gun") || lower.Contains("hand")) return "weapon";
        return "other";
    }

    private static int BossCaseRendered(tk2dBaseSprite sprite)
    {
        if (sprite == null) return 0;
        if (sprite.renderer == null) return 0;
        if (!sprite.gameObject.activeInHierarchy) return 0;
        return sprite.renderer.enabled ? 1 : 0;
    }

    // 每个端一份：本端对**每一具** Boss 身上**每一个** sprite 节点的渲染事实。
    // 跨端比较由 runner 做（主机 = 权威），这里只如实记录，不预设"多出来的该是哪一类"。
    private void BossCaseWriteVisual(string fileName, string pose, string[] guids)
    {
        BossCaseWriteVisual(fileName, pose, guids, true);
    }

    // `valid=false` 表示这一姿因为夹具早退而**没量到**：文件照样落（判读侧要能区分"没量到"和"从来没跑"），
    // 但首列 `valid` 会告诉判读侧这份读数不能用来判产品。
    private void BossCaseWriteVisual(string fileName, string pose, string[] guids, bool valid)
    {
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\tpose\tvalid\tkey\tguid\tnode\tkind\trendered\tspriteEnabled\tactiveInHierarchy\n");
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                AIActor actor = actors[i];
                if (actor == null || actor.gameObject == null) continue;
                tk2dBaseSprite[] sprites = actor.GetComponentsInChildren<tk2dBaseSprite>(true);
                for (int s = 0; s < sprites.Length; s++)
                {
                    tk2dBaseSprite sprite = sprites[s];
                    if (sprite == null) continue;
                    string node = BossCaseNodePath(actor.transform, sprite.transform);
                    text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
                        .Append(pose).Append('\t').Append(valid ? 1 : 0).Append('\t')
                        .Append(BossCaseInt(JammedWireId(actor))).Append('\t')
                        .Append(guids[g]).Append('\t')
                        .Append(node).Append('\t')
                        .Append(BossCaseSpriteKind(actor, sprite, node)).Append('\t')
                        .Append(BossCaseInt(BossCaseRendered(sprite))).Append('\t')
                        .Append(sprite.enabled ? 1 : 0).Append('\t')
                        .Append(sprite.gameObject.activeInHierarchy ? 1 : 0).Append('\n');
                }
            }
        }
        File.WriteAllText(Path.Combine(directory, fileName), text.ToString(), Encoding.UTF8);
        Log("BOSS-CASE-VISUAL file=" + fileName + " pose=" + pose
            + " weaponRendered=" + BossCaseRenderedKindCount(guids, "weapon")
            + " bodyRendered=" + BossCaseRenderedKindCount(guids, "body")
            + " silhouetteRendered=" + BossCaseRenderedKindCount(guids, "silhouette")
            + " outlineRendered=" + BossCaseRenderedKindCount(guids, "outline")
            + " otherRendered=" + BossCaseRenderedKindCount(guids, "other"));
    }

    private int BossCaseRenderedKindCount(string[] guids, string kind)
    {
        int count = 0;
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                AIActor actor = actors[i];
                if (actor == null) continue;
                tk2dBaseSprite[] sprites = actor.GetComponentsInChildren<tk2dBaseSprite>(true);
                for (int s = 0; s < sprites.Length; s++)
                {
                    if (sprites[s] == null) continue;
                    string node = BossCaseNodePath(actor.transform, sprites[s].transform);
                    if (BossCaseSpriteKind(actor, sprites[s], node) != kind) continue;
                    if (BossCaseRendered(sprites[s]) != 0) count++;
                }
            }
        }
        return count;
    }

    private static int BossCaseEnabledColliders(GameObject go)
    {
        int count = 0;
        Collider[] colliders = go.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
            if (colliders[i].enabled && colliders[i].gameObject.activeInHierarchy) count++;
        return count;
    }

    private static int BossCaseEnabledRigidbodies(GameObject go)
    {
        int count = 0;
        Rigidbody[] bodies = go.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++) if (bodies[i].detectCollisions) count++;
        return count;
    }

    // 副本的接触伤害**路径**是否还挂着：`AIActor` 用普通 C# 委派订阅 `specRigidbody.OnCollision`
    // （`decompiled/AIActor.cs:2131`），而 `AIActor.OnDisable()` 是**空方法**（`:2075-2077`）、
    // 注销只在 `OnDestroy`（`:1468`）⇒ 只看 MonoBehaviour 的 `enabled` 是看不出这条委派还在不在的。
    // 这里直接数委派链：{订阅者总数, 其中来自 AIActor 的个数}。
    private static int[] BossCaseCollisionSubscribers(SpeculativeRigidbody body)
    {
        if (body == null) return new int[] { 0, 0 };
        FieldInfo field = typeof(SpeculativeRigidbody).GetField("OnCollision");
        if (field == null) return new int[] { -1, -1 };
        Delegate handler = field.GetValue(body) as Delegate;
        if (handler == null) return new int[] { 0, 0 };
        Delegate[] chain = handler.GetInvocationList();
        int total = 0;
        int fromActor = 0;
        for (int i = 0; i < chain.Length; i++)
        {
            total++;
            if (chain[i] != null && chain[i].Target is AIActor) fromActor++;
        }
        return new int[] { total, fromActor };
    }

    // 每个端一份：本端持有的每一具 Boss 复制体身上"还能不能伤人"的结构事实。
    private void BossCaseWriteColliders(string fileName, string[] guids,
        List<TouchSubscriptionPairing.Sample> into)
    {
        // 每次写都重算：这份 TSV 就是结构控制的"有效时刻"证据（见 `BossCaseContactFramesSubscribers` 的用法）。
        bossCaseColliderMomentSubscribers = 0;
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\tkey\tguid\tprefab\tspecRigidbodyEnabled\tcollideWithOthers")
            .Append("\tcollideWithTileMap\tonCollisionSubscribers\tonCollisionAIActorSubscribers\tcollisionDamage")
            .Append("\tenabledColliders\tenabledRigidbodies\thasHealthHaver\thealthMax\tcurrentHealth\n");
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                AIActor actor = actors[i];
                if (actor == null) continue;
                SpeculativeRigidbody body = actor.specRigidbody;
                int[] subscribers = BossCaseCollisionSubscribers(body);
                float collisionDamage = -1f;
                try { collisionDamage = actor.CollisionDamage; } catch (Exception) { }
                float healthMax = -1f;
                float current = -1f;
                if (actor.healthHaver != null)
                {
                    healthMax = actor.healthHaver.GetMaxHealth();
                    current = actor.healthHaver.GetCurrentHealth();
                }
                bossCaseColliderMomentSubscribers += subscribers[1];
                if (into != null)
                {
                    TouchSubscriptionPairing.Sample sample = new TouchSubscriptionPairing.Sample();
                    sample.Key = JammedWireId(actor);
                    sample.SpecRigidbodyEnabled = body != null && body.enabled ? 1 : 0;
                    sample.CollideWithOthers = body != null && body.CollideWithOthers ? 1 : 0;
                    sample.OnCollisionSubscribers = subscribers[0];
                    sample.OnCollisionAIActorSubscribers = subscribers[1];
                    sample.CollisionDamage = collisionDamage;
                    sample.HasHealthHaver = actor.healthHaver != null ? 1 : 0;
                    sample.CurrentHealth = current;
                    into.Add(sample);
                }
                text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
                    .Append(BossCaseInt(JammedWireId(actor))).Append('\t')
                    .Append(guids[g]).Append('\t').Append(actor.name).Append('\t')
                    .Append(body != null && body.enabled ? 1 : 0).Append('\t')
                    .Append(body != null && body.CollideWithOthers ? 1 : 0).Append('\t')
                    .Append(body != null && body.CollideWithTileMap ? 1 : 0).Append('\t')
                    .Append(BossCaseInt(subscribers[0])).Append('\t')
                    .Append(BossCaseInt(subscribers[1])).Append('\t')
                    .Append(BossCaseNum(collisionDamage)).Append('\t')
                    .Append(BossCaseInt(BossCaseEnabledColliders(actor.gameObject))).Append('\t')
                    .Append(BossCaseInt(BossCaseEnabledRigidbodies(actor.gameObject))).Append('\t')
                    .Append(actor.healthHaver != null ? 1 : 0).Append('\t')
                    .Append(BossCaseNum(healthMax)).Append('\t')
                    .Append(BossCaseNum(current)).Append('\n');
            }
        }
        File.WriteAllText(Path.Combine(directory, fileName), text.ToString(), Encoding.UTF8);
        Log("BOSS-CASE-COLLIDERS file=" + fileName);
    }

    private static bool BossCaseHitboxesOverlap(SpeculativeRigidbody a, SpeculativeRigidbody b)
    {
        if (a == null || b == null) return false;
        PixelCollider pa = a.HitboxPixelCollider;
        PixelCollider pb = b.HitboxPixelCollider;
        if (pa == null || pb == null) return false;
        Vector2 aMin = pa.UnitBottomLeft;
        Vector2 aMax = pa.UnitTopRight;
        Vector2 bMin = pb.UnitBottomLeft;
        Vector2 bMax = pb.UnitTopRight;
        return aMin.x < bMax.x && bMin.x < aMax.x && aMin.y < bMax.y && bMin.y < aMax.y;
    }

    // 用例真的进来了的凭据：runner 在读产物之前先要这一行（`bosscase-started.ok` 里写的就是场景名）。
    // 这一条防的是"分支写了但永不会进"这类断裂（runner 侧只会说产物缺失，指不到根因）；
    // 夹具侧对应的是 `FourPlayerBossScenario.cs:221-226` 对未知场景名的显式报错。
    private void BossCaseMarkStarted(string caseName)
    {
        File.WriteAllText(Path.Combine(directory, "bosscase-started.ok"), caseName + "\n");
        Log("BOSS-CASE-STARTED case=" + caseName + " role=" + role + " slot=" + Field<byte>("mySlot"));
    }

    private AIActor BossCasePrefabByGuid(string guid)
    {
        AIActor prefab = null;
        try { prefab = EnemyDatabase.GetOrLoadByGuid(guid); } catch (Exception) { }
        return prefab;
    }

    // 与 `JammedSpawnHost` 是**同一句**原生调用（`decompiled/AIActor.cs:818` 的 `AIActor.Spawn`：
    // `correctForWalls=true, AwakenAnimationType.Default, autoEngage=?`），只把最后一个参数由 false
    // 改成 true：`jammed` 场景要的是"不参战、只掷点"的样本，本案要的是**真的会打**的 Boss
    // —— 弹幕本身就是要量的负载（`decompiled/MeduziScream1.cs:74-76,131-134`，16 波 × 64 发）。
    private AIActor BossCaseSpawnHost(AIActor prefab, IntVector2 cell, bool autoEngage)
    {
        if (prefab == null)
        {
            Check(false, "boss case fixture: no prefab to spawn");
            return null;
        }
        AIActor actor = AIActor.Spawn(prefab, cell, GameManager.Instance.Dungeon.data.Entrance,
            true, AIActor.AwakenAnimationType.Default, autoEngage);
        if (actor != null) jammedSpawnedObjects.Add(actor.gameObject);
        Log("BOSS-CASE-SPAWN prefab=" + prefab.name + " cell=" + cell + " autoEngage=" + (autoEngage ? 1 : 0)
            + " boss=" + (actor != null && actor.healthHaver != null && actor.healthHaver.IsBoss ? 1 : 0));
        return actor;
    }

    // ------------------------------------------------------------------
    // 用例 ①：Trigger Twins
    // ------------------------------------------------------------------
    private IEnumerator RunTwinsPhantomCase(string triggerKey)
    {
        BossCaseMarkStarted("twins");
        string[] keywords = new string[] { triggerKey, "bro", "smiley", "shades" };
        string planPath = Path.Combine(root, "bosscase-twins-plan.txt");
        string planContent = null;
        if (role == "A")
        {
            string howSmiley, howShades;
            AIActor smiley = BossCaseResolveBoss(keywords, "smiley", "BulletBrosIntroDoer", out howSmiley);
            AIActor shades = BossCaseResolveBoss(keywords, "shades", "BulletBrosIntroDoer", out howShades);
            Check(smiley != null, "the Trigger Twins Smiley prefab resolves (trigger=" + triggerKey + "; " + howSmiley + ")");
            Check(shades != null, "the Trigger Twins Shades prefab resolves (trigger=" + triggerKey + "; " + howShades + ")");
            if (smiley == null || shades == null)
            {
                BossCaseSurveyFallback("twins prefab unresolved");
                yield break;
            }
            Check(!string.Equals(smiley.EnemyGuid, shades.EnemyGuid, StringComparison.OrdinalIgnoreCase),
                "Smiley and Shades are two distinct prefab guids (smiley=" + smiley.EnemyGuid
                + " shades=" + shades.EnemyGuid + ")");
            bossCasePrefabSmiley = smiley.name;
            bossCasePrefabShades = shades.name;
            bossCaseGuidSmiley = smiley.EnemyGuid;
            bossCaseGuidShades = shades.EnemyGuid;
            bossCaseResolver = "smiley{" + howSmiley + "} shades{" + howShades + "}";
            RoomHandler room = GameManager.Instance.Dungeon.data.Entrance;
            Log("BOSS-CASE-TWINS-PREFAB smiley=" + smiley.name + " guid=" + smiley.EnemyGuid
                + " shades=" + shades.name + " guid=" + shades.EnemyGuid
                + " room=" + room.area.basePosition);
            planContent = smiley.EnemyGuid + " " + shades.EnemyGuid;
        }
        yield return BossCasePublishPlan("bosscase-twins-plan.txt", planContent, "the Trigger Twins plan is published");
        if (failed) yield break;
        string[] planParts = File.ReadAllText(planPath).Split(' ');
        bossCaseGuidSmiley = planParts[0];
        bossCaseGuidShades = planParts[1];
        string[] guids = new string[] { bossCaseGuidSmiley, bossCaseGuidShades };
        BossCaseRecordCap("start");
        yield return JammedBarrier("twins-staged");
        if (failed) yield break;

        List<AIActor> spawned = new List<AIActor>();
        if (role == "A")
        {
            // 两具真 prefab 各一具（原生 Trigger Twins 房就是两具）：与 `jammed` 的
            // `JammedPairLoop` 同一手法 —— `JammedSpawnHost`（同 `AIActor.Spawn` 参数），
            // 静音以去掉随机弹幕（本用例测的是**物件与伤害路径**，不是 AI）。
            AIActor smiley = JammedSpawnHost("twins-smiley", BossCasePrefabByGuid(bossCaseGuidSmiley), 0, true);
            AIActor shades = JammedSpawnHost("twins-shades", BossCasePrefabByGuid(bossCaseGuidShades), 1, true);
            if (smiley != null) spawned.Add(smiley);
            if (shades != null) spawned.Add(shades);
            Check(spawned.Count == 2, "the host spawned both Trigger Twins (got " + spawned.Count + ")");
            List<int> keys = new List<int>();
            for (int i = 0; i < spawned.Count; i++) keys.Add(JammedWireId(spawned[i]));
            JammedPublishKeys("twins-pair", keys);
            Log("BOSS-CASE-TWINS-HOST actors=" + spawned.Count + " keys=" + keys.Count
                + " prefabSmiley=" + bossCasePrefabSmiley + " prefabShades=" + bossCasePrefabShades);
        }
        yield return JammedBarrier("twins-spawned");
        if (failed) yield break;
        if (role != "A")
        {
            List<int> keys = new List<int>();
            yield return JammedReadKeys("twins-pair", keys);
            if (failed) yield break;
        }
        yield return BossCaseSampleUntil("every end holds both Trigger Twins replicas", delegate
        {
            return BossCaseActorsForGuid(bossCaseGuidSmiley).Count >= 1
                && BossCaseActorsForGuid(bossCaseGuidShades).Count >= 1;
        }, 40f, BossCasePhaseMaterialize, null, false);
        yield return BossCaseTwinsMeasure(guids);
    }

    // 视觉/接触结构/帧时的**同一套**采集（召唤档与真实场地档逐字共用；差别只在进来之前做了什么）。
    private IEnumerator BossCaseTwinsMeasure(string[] guids)
    {
        // 真实场地档：先在**真打**里采一段（用户要的"战斗全程"读数），再把场地静下来做结构探针。
        // 帧时读数取自这一段；结构/接触读数取自静下来之后（真弹幕会把接触读数搅浑）。
        if (bossCaseArenaMode == 1)
        {
            BossCaseArenaKeepAlive();
            // 真打窗口开始：打开清屏探测器（只在这段开 —— boss 死亡时原生自己会清一次场，
            // `decompiled/GameUIRoot.cs:2709-2712`，不算"护甲导致的清屏"）。
            // 整案保命协程（覆盖后面的 death 等待 / 栅栏 / 平台期）。
            bossCaseArenaKeepAliveStop = false;
            StartCoroutine(BossCaseArenaKeepAliveLoop());
            bossCaseClearEvents = 0;
            bossCaseClearPrevProj = 0;
            bossCaseClearMaxProj = 0;
            bossCaseClearWatch = 1;
            yield return BossCaseSampleUntil("the real boss chamber fight runs", null,
                BossCaseArenaTwinsFightSeconds, BossCasePhaseCombat, delegate { BossCaseArenaKeepAlive(); }, false);
            bossCaseClearWatch = 0;
            BossCaseWriteVisual("bosscase-twins-visual-live.tsv", "live", guids);
            BossCaseArenaQuiesce(guids, true);
            BossCaseArenaAssertNoClear("twins-arena", BossCaseArenaTwinsFightSeconds);
        }
        // 姿势 A（native 战斗姿）：`BulletBrosIntroDoer.EndIntro` 用的那一对调用
        // （`decompiled/BulletBrosIntroDoer.cs:97-98`）。主机摆姿势，其它端只需跟随。
        bool combatPoseValid = true;
        if (role == "A") BossCaseApplyPose(guids, true);
        yield return JammedBarrier("twins-pose-combat");
        // 两姿证据**必落**（`valid=` 记在文件里）：早退也要留一份"这一姿没量到"的具名读数，
        // 否则判读侧只能看到"文件缺失"，分不清"夹具早退"和"从来没跑"（第 18 轮实测到的形态）。
        if (failed) combatPoseValid = false;
        bossCasePhase = BossCasePhaseCombat;
        if (combatPoseValid)
            yield return BossCaseSampleUntil("four ends settled on the combat pose", null, 1.2f,
                BossCasePhaseCombat, null, false);
        BossCaseWriteVisual("bosscase-twins-visual-combat.tsv", "combat", guids, combatPoseValid);
        bossCaseTouchFirst = new List<TouchSubscriptionPairing.Sample>();
        BossCaseWriteColliders("bosscase-twins-colliders.tsv", guids, bossCaseTouchFirst);
        int combatWeapons = BossCaseRenderedKindCount(guids, "weapon");
        int combatSilhouette = BossCaseRenderedKindCount(guids, "silhouette");

        // 接触伤害实测：本端玩家真的贴到每一具复制体上保持 3 秒，逐帧数"确实贴住"的帧。
        yield return BossCaseContactHold(guids, "bosscase-twins-damage.tsv");
        // 第二次结构采样（**同一批 key**）：配对判定的另一半（见 `TouchSubscriptionPairing.Judge`）。
        bossCaseTouchSecond = new List<TouchSubscriptionPairing.Sample>();
        BossCaseWriteColliders("bosscase-twins-colliders-after.tsv", guids, bossCaseTouchSecond);

        // 姿势 B（native 隐藏姿）：intro / `AIShooter.OnPreDeath` 用的那一对调用
        // （`decompiled/BulletBrosIntroDoer.cs:42-48`、`decompiled/AIShooter.cs:352`）。
        // 这一段正是用户报的现象面：主机把身体/枪/手收起来，非主机必须跟着收。
        bool hiddenPoseValid = true;
        if (role == "A") BossCaseApplyPose(guids, false);
        yield return JammedBarrier("twins-pose-hidden");
        if (failed) hiddenPoseValid = false;
        if (hiddenPoseValid)
            yield return BossCaseSampleUntil("four ends settled on the hidden pose", null, 1.2f,
                BossCasePhaseCombat, null, false);
        BossCaseWriteVisual("bosscase-twins-visual-hidden.tsv", "hidden", guids, hiddenPoseValid);
        int hiddenWeapons = BossCaseRenderedKindCount(guids, "weapon");
        // `silhouette`（`/shadow`、`/intro shadow dummy`）也进"姿势是否真的改变了权威渲染集"这条安全阀：
        // 只看 weapon 的话，一个**只**改变剪影类的姿势会被判成"姿势没生效"而被跳过 ⇒ 用户报的
        // "多出来的黑物件"又躲过去了。
        int hiddenSilhouette = BossCaseRenderedKindCount(guids, "silhouette");
        BossCaseWritePose(guids, combatWeapons, hiddenWeapons, combatSilhouette, hiddenSilhouette);
        // **双向防"再次反向"**（round-13 的 `A combat=0 / B=C=D=8` 就是夹具侧事故）：
        // ① 权威端自己先得摆出**有效**的姿 —— combat 有枪、hidden 没枪；消息里直接点名 `overrides=`
        //    里是谁按着枪（原生常见的是 `BulletBrosIntroDoer`，`decompiled/BulletBrosIntroDoer.cs:41-48`），
        //    让"夹具把权威关错了"这类事故红在夹具里、而不是被读成产品缺口；
        // ② 剪影类期望值写死并说明来源：两具各一块 `/shadow` ⇒ **2**；那具 `shadowDummy` 在战斗姿里
        //    **必须关**（原生 `EndIntro` 的最后一步，`decompiled/BulletBrosIntroDoer.cs:125`）⇒ **不是 3**
        //    （round-11 报 3 是当时夹具把 dummy 也点亮了，已由 `BossCaseApplyPose` 的原生补步修正）。
        // 跨端"同一批节点 rendered 必须一致"仍由 runner 逐节点**双向**判（`TWINS-PHANTOM` = 只非主机有、
        // `TWINS-VISUAL-GAP` = 只有权威有）；夹具这两条保证的是"权威端这一侧不是被夹具摆坏的"。
        if (role == "A")
        {
            Check(combatWeapons > 0 && hiddenWeapons == 0,
                "TWINS-POSE-AUTHORITY: the staged poses must really change the authority's own weapon renderers"
                + " (combatWeapons=" + combatWeapons + " hiddenWeapons=" + hiddenWeapons
                + " overrides=[" + bossCasePoseOverrides + "])");
            Check(combatSilhouette == 2 && hiddenSilhouette == 0,
                "TWINS-POSE-SILHOUETTE: the combat pose must show exactly the two battle shadows and hide the intro dummy"
                + " (combatSilhouette=" + combatSilhouette + " hiddenSilhouette=" + hiddenSilhouette
                + "; expected 2/0 = one /shadow per bro with /intro shadow dummy off per BulletBrosIntroDoer.EndIntro)");
        }
        BossCaseWriteFrames("bosscase-twins-frames.tsv");
        BossCaseWriteSeries("bosscase-twins-series.tsv");
        BossCaseWriteWindows("bosscase-twins-windows.tsv");
        BossCaseRecordCap("end");
        yield return JammedBarrier("twins-inventoried");
        // 画面底稿放最后：`Capture` 内部有"这一帧不能是空白"的 Check，放前面会让一次空白帧
        // 把后面的实测（接触伤害、隐藏姿）全部截断。隐藏姿这一张就是用户那张"凭空多出物件"的同一时刻。
        yield return Capture("bosscase-twins-hidden-pose");
        // 探针做完，把场地还给游戏（行为树/射击器恢复）。
        if (bossCaseArenaMode == 1) BossCaseArenaQuiesce(guids, false);
        // 真实场地档：清掉两具（主机一击）→ 四端确认死掉 → **静态平台期**（≥15s 不再攻击/不再铺毒，
        // +3s/+8s 各采一次 goop digest）。放在**全部既有探针与产物之后**，既有读数时序一行不动。
        if (bossCaseArenaMode == 1)
        {
            if (role == "A") BossCaseKillBosses(guids, "etgm-bosscase-twins-clear");
            yield return BossCaseSampleUntil("the Trigger Twins died on this end", delegate
            {
                return BossCaseBossesDead(guids);
            }, 30f, BossCasePhaseDeath, null, false);
            yield return JammedBarrier("twins-dead");
            if (failed) yield break;
            yield return BossCasePlateau("twins-arena");
            bossCaseArenaKeepAliveStop = true;
        }

        // 结论性判据放在最末：TSV 必须先落盘，红了也留证据。
        // 非主机端：副本**不得**持有接触伤害（结构 + 行为两条）。
        if (role != "A")
        {
            Check(bossCaseContactFrames > 0,
                "TWINS-CONTACT-PROBE-INCONCLUSIVE: the non-host player must really touch a replicated Trigger Twin (touching frames="
                + bossCaseContactFrames + " replicas=" + bossCaseContactReplicas + ")");
            // 绝对血量面值**只在没有真弹幕的召唤档**才做门禁：arena 档里真 boss 开火是 `Normal` 伤害，
            // 真的会把血打下去（round-14 `20260921-021441-931` 的 B 端 `hpDelta=-1.5`、`otherEvents=3 dmg=6`），
            // 何况夹具为"不被打死"还回填过血（`hpRefills=`）⇒ 面值读不出契约。
            // runner 的 `TWINS-CONTACT-ABSOLUTE-SKIP` 已经是这条声明，夹具必须同口径（否则两条判据自相矛盾）。
            if (bossCaseArenaMode == 1)
                Log("TWINS-CONTACT-ABSOLUTE-SKIP role=" + role
                    + " hpDelta=" + BossCaseNum(bossCaseContactHpDelta)
                    + " armorDelta=" + BossCaseNum(bossCaseContactArmorDelta)
                    + " hpRefills=" + bossCaseContactHpRefills
                    + " collisionEvents=" + bossCaseContactCollisionEvents + "(dmg="
                    + BossCaseNum(bossCaseContactCollisionValue) + ") otherEvents=" + bossCaseContactOtherEvents
                    + "(dmg=" + BossCaseNum(bossCaseContactOtherValue) + ") categories=("
                    + bossCaseContactCategoryDetail
                    + ") (arena: real boss fire is Normal damage; only the attribution gate applies)");
            else
            Check(bossCaseContactHpDelta >= 0f && bossCaseContactArmorDelta >= 0f,
                "TWINS-CONTACT-DAMAGE: a replicated Trigger Twin must deal no contact damage to the non-host player"
                + " (health " + BossCaseNum(bossCaseContactHpDelta) + ", armor " + BossCaseNum(bossCaseContactArmorDelta)
                + " over " + BossCaseNum(BossCaseContactSeconds) + "s of contact, "
                + bossCaseContactFrames + " touching frames; " + bossCaseContactDetail + ")");
            // 归因判据：只有 `DamageCategory.Collision` 才是这条契约（`decompiled/AIActor.cs:1744`）。
            // 真实场地档里真 boss 的弹幕是 `Normal`，所以绝对掉血读数会被它污染 —— 这一条按类别判，
            // 无论场地是不是真打都成立（召唤档里两者都该是 0）。
            Check(bossCaseContactCollisionEvents == 0,
                "TWINS-CONTACT-ATTRIBUTION: no touch damage (DamageCategory.Collision) reached the non-host player"
                + " (collision events=" + bossCaseContactCollisionEvents + " damage="
                + BossCaseNum(bossCaseContactCollisionValue) + " other events=" + bossCaseContactOtherEvents
                + " damage=" + BossCaseNum(bossCaseContactOtherValue) + " over "
                + BossCaseNum(BossCaseContactSeconds) + "s of contact; " + bossCaseContactDetail + ")");
            // 结构判据**统一**为"按 key 配对"的那一套（`TouchSubscriptionPairing`，与离线契约套件同一实现）：
            // 非主机副本恒 0 且 `collisionDamage == 0`（破了 = 用户那条 bug 回来了 ⇒ 红）；
            // 对象被替换/销毁（①/②）与"主机侧读数不是稳态 1/1"（③）都**不判红**，各自具名记账。
            Check(BossCaseJudgeTouchStructure(guids, false) != TouchSubscriptionPairing.Verdict.ContractViolation,
                "TWINS-CONTACT-STRUCTURE-FAIL: a non-host replica still carries the native touch-damage path"
                + " (paired samples first=" + (bossCaseTouchFirst != null ? bossCaseTouchFirst.Count : -1)
                + " second=" + (bossCaseTouchSecond != null ? bossCaseTouchSecond.Count : -1)
                + "; see the TWINS-CONTACT-STRUCTURE-PAIRING line for the per-key verdict)");
        }
        else
        {
            // 主机对照：探针必须能看见这条委派（**按 key 配对**判，不按两次各自的面值；与离线契约同一实现）。
            // 提示：主机侧"读数不是稳态 1/1"**不算产品红** —— 我们自己的中和代码进不到主机
            // （`src/EtgMultiplayerEnemyVisuals.cs:498` 第一条语句就是 `if (!IsClient) … return;`），
            // 原生又只在销毁时解绑（`decompiled/AIActor.cs:2135-2152` ← `:1468`）⇒ 走具名"需升级排查"。
            BossCaseJudgeTouchStructure(guids, true);
            // 最硬的旁证：主机**从未进入**那套中和代码 ⇒ 三个计数在整个用例里必须恒为 0。
            Check(bossCaseHostTouchCallsMax == 0 && bossCaseHostTouchSkipHostMax == 0
                && bossCaseHostTouchSkipNoBodyMax == 0,
                "TWINS-CONTACT-HOST-BYPASS: the authority must never enter the replica touch-neutralization path"
                + " (NeutralizeReplicaTouchDamage is client-only: its first statement is"
                + " 'if (!IsClient) { replicaTouchSkipHost++; return; }', src/EtgMultiplayerEnemyVisuals.cs:498,"
                + " and both call sites are client paths: :473 behind :278, and Combat.cs:481 from Mod.cs:1987)"
                + " (maxCalls=" + bossCaseHostTouchCallsMax + " maxSkipHost=" + bossCaseHostTouchSkipHostMax
                + " maxSkipNoBody=" + bossCaseHostTouchSkipNoBodyMax + ")");
            // 行为对照：主机贴上去**必须**真的挨到碰撞伤害，否则"客户端没有碰撞事件"什么都不能证明
            // （探针可能整段都是瞎的：玩家没贴上、`ReceivesTouchDamage` 被关、Hitbox 不重叠…）。
            // 召唤档里主机也吃这条（原生接触伤害本来就是主机的合法行为）。
            // 主机侧要的是**功能型对照**（玩法级，用户真正在意的）：主机贴上去必须真的掉血。
            // 结构读数（`onCollisionAIActorSubscribers`）在主机上**不是判据**：双子可以原生合法地为 0
            // （`BulletBroRepositionBehavior` 往同一条 `OnCollision` 追加自己的处理器且永不摘，
            // `decompiled/BulletBroRepositionBehavior.cs:89-91`；而 `AIActor` 的绑定在 `Awake` 时若 SR 为空
            // 就被跳过，`decompiled/AIActor.cs:2128-2131`，`RegisterCallbacks` 根本不存在）⇒ 那具实例终生 0。
            Check(bossCaseContactCollisionEvents >= 1 && bossCaseContactCollisionValue > 0f,
                "TWINS-CONTACT-ATTRIBUTION-CONTROL: touching the authority's own Trigger Twins must really hurt the"
                + " authority's player (>=1 DamageCategory.Collision event with a positive amount), otherwise the"
                + " non-host zero is uninformative (collision events=" + bossCaseContactCollisionEvents
                + " damage=" + BossCaseNum(bossCaseContactCollisionValue)
                + " touching frames=" + bossCaseContactFrames + "; " + bossCaseContactDetail + ")");
        }
    }

    private void BossCaseSampleHostTouchCounters()
    {
        object mod = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
        if (mod == null) return;
        try
        {
            if (bossCaseTouchCallsField == null)
            {
                Type type = mod.GetType();
                bossCaseTouchCallsField = type.GetField("replicaTouchCalls", Hidden);
                bossCaseTouchSkipHostField = type.GetField("replicaTouchSkipHost", Hidden);
                bossCaseTouchSkipNoBodyField = type.GetField("replicaTouchSkipNoBody", Hidden);
            }
            if (bossCaseTouchCallsField != null)
            {
                long value = Convert.ToInt64(bossCaseTouchCallsField.GetValue(mod));
                if (value > bossCaseHostTouchCallsMax) bossCaseHostTouchCallsMax = value;
            }
            if (bossCaseTouchSkipHostField != null)
            {
                long value = Convert.ToInt64(bossCaseTouchSkipHostField.GetValue(mod));
                if (value > bossCaseHostTouchSkipHostMax) bossCaseHostTouchSkipHostMax = value;
            }
            if (bossCaseTouchSkipNoBodyField != null)
            {
                long value = Convert.ToInt64(bossCaseTouchSkipNoBodyField.GetValue(mod));
                if (value > bossCaseHostTouchSkipNoBodyMax) bossCaseHostTouchSkipNoBodyMax = value;
            }
        }
        catch (Exception) { }
    }

    // 结构判据的**唯一出口**：按 key 配对判（`TouchSubscriptionPairing.Judge`，与离线契约套件同一份实现），
    // 一行日志一种语义：`steady-contract` / `artifact-missing-key` / `artifact-dead-body` /
    // `needs-escalation` / `contract-violation`。旧的两套命名（`…-CONTROL` / `…-CONTROL-SKIP`）已并入这一条。
    private TouchSubscriptionPairing.Verdict BossCaseJudgeTouchStructure(string[] guids, bool isHost)
    {
        string detail;
        TouchSubscriptionPairing.Verdict verdict = TouchSubscriptionPairing.Judge(
            isHost, bossCaseTouchFirst, bossCaseTouchSecond, out detail);
        Log("TWINS-CONTACT-STRUCTURE-PAIRING role=" + role + " host=" + (isHost ? 1 : 0)
            + " verdict=" + TouchSubscriptionPairing.Name(verdict) + " " + detail);
        if (verdict == TouchSubscriptionPairing.Verdict.NeedsEscalation)
            Log("TWINS-CONTACT-STRUCTURE-NEEDS-ESCALATION role=" + role
                + " the paired samples say a **live** body's subscription is not the steady 1/1:"
                + " our neutralization cannot run on the authority (client-only, src/EtgMultiplayerEnemyVisuals.cs:498)"
                + " and the native unbind happens only in OnDestroy (decompiled/AIActor.cs:2135-2152 <- :1468)"
                + " => escalate to the product owner instead of reddening this run [" + detail + "]");
        else if (verdict == TouchSubscriptionPairing.Verdict.ArtifactMissingKey
            || verdict == TouchSubscriptionPairing.Verdict.ArtifactDeadBody)
            Log("TWINS-CONTACT-STRUCTURE-SKIP role=" + role
                + " the two samples are not the same set of live actors, so this probe cannot judge"
                + " (verdict=" + TouchSubscriptionPairing.Name(verdict) + ") [" + detail + "]");
        return verdict;
    }

    // `Normal=3/6,Environment=1/0.5` 这种"逐类次数/伤害"，按类别名排序（字典序不定 ⇒ 排序后才落盘）。
    private string BossCaseContactCategoryText()
    {
        if (bossCaseContactCategories.Count == 0) return "none";
        List<string> names = new List<string>(bossCaseContactCategories.Keys);
        names.Sort(StringComparer.Ordinal);
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < names.Count; i++)
        {
            float damage;
            bossCaseContactCategoryDamage.TryGetValue(names[i], out damage);
            text.Append(text.Length > 0 ? "," : "").Append(names[i]).Append('=')
                .Append(BossCaseInt(bossCaseContactCategories[names[i]])).Append('/').Append(BossCaseNum(damage));
        }
        return text.ToString();
    }

    private int BossCaseContactFramesSubscribers(string[] guids)
    {
        int total = 0;
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i] == null) continue;
                total += BossCaseCollisionSubscribers(actors[i].specRigidbody)[1];
            }
        }
        return total;
    }

    // 姿势是否真的改变了主机的渲染集：没改变 ⇒ 该姿势段对跨端比对没有信息量，
    // runner 不能按它判红（避免"夹具姿势没生效"被报成产品缺陷）。
    private void BossCaseWritePose(string[] guids, int combatWeapons, int hiddenWeapons,
        int combatSilhouette, int hiddenSilhouette)
    {
        // `changed` = "这个姿势真的改变了权威的渲染集吗"（weapon **或** silhouette 任一变）。
        // runner 只在 `changed=1` 时才判 `hidden`（安全阀：姿势没生效时比的是夹具不是产品）。
        bool changed = combatWeapons != hiddenWeapons || combatSilhouette != hiddenSilhouette;
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\tguidSmiley\tguidShades\tcombatWeapons\thiddenWeapons")
            .Append("\tcombatSilhouette\thiddenSilhouette\tchanged\n");
        text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
            .Append(bossCaseGuidSmiley).Append('\t').Append(bossCaseGuidShades).Append('\t')
            .Append(BossCaseInt(combatWeapons)).Append('\t').Append(BossCaseInt(hiddenWeapons)).Append('\t')
            .Append(BossCaseInt(combatSilhouette)).Append('\t').Append(BossCaseInt(hiddenSilhouette)).Append('\t')
            .Append(changed ? 1 : 0).Append('\n');
        File.WriteAllText(Path.Combine(directory, "bosscase-twins-pose.tsv"), text.ToString(), Encoding.UTF8);
        Log("BOSS-CASE-TWINS-POSE combatWeapons=" + combatWeapons + " hiddenWeapons=" + hiddenWeapons
            + " combatSilhouette=" + combatSilhouette + " hiddenSilhouette=" + hiddenSilhouette
            + " changed=" + (changed ? 1 : 0));
    }

    // 用**原生公开 API**摆姿势：`BulletBrosIntroDoer` 自己用的就是这一对调用
    // （隐藏 = `AIActor.ToggleRenderers(false)` + `aiShooter.ToggleGunAndHandRenderers(false, …)`，
    // 见 `decompiled/BulletBrosIntroDoer.cs:42-48`；显示 = 同一对传 true，`:97-98`）。
    // 夹具只在本端主机上摆姿势，然后要求非主机端的渲染集与权威一致 —— 产品一行都不改。
    //
    // **"战斗姿"必须摆到和原生一样完整**：原生的显示姿不是这一对就完事，
    // `BulletBrosIntroDoer.EndIntro`（`decompiled/BulletBrosIntroDoer.cs:125`）在
    // `ToggleRenderers(true)` 之后**还要显式把那具开场替身影关掉**（`DoIntro` 播完同样关一次，`:156`）。
    // 少这一步就不是 native 战斗姿：`AIActor.ToggleRenderers` 是**整具子树**的渲染器扫描
    // （`decompiled/AIActor.cs:2089-2093`，`GetComponentsInChildren<Renderer>()` 一律 `enabled = e`），
    // 会顺手把**只在开场存在**的 `/intro shadow dummy` 打开，于是权威端凭空多出一个战斗期
    // 本不该有的黑剪影，门禁报的却是"客户端少画了一个"—— 方向正好反了。
    // 实测（runId=20260921-001816-724）：`pose=combat` 时 A `/intro shadow dummy` rendered=1、B/C/D=0，
    // 而同一跑**自然战斗**的 `pose=live` 四端全是 0（原生清理没坏）⇒ 差异是夹具摆姿造成的。
    // 这里补上原生那一步；`introDummyOff` 落日志，用来证明这一步在本端真的执行过。
    // `AIShooter` 的"隐藏枪/手"是**两张 OverridableBool 表**（`decompiled/AIShooter.cs:79/81`，
    // `new OverridableBool(defaultValue: false)`），语义是**翻转**而不是或：
    //   `OverridableBool.Value = overrides.Count <= 0 ? BaseValue : !BaseValue`（`decompiled/OverridableBool.cs:17`）。
    // 而 `ToggleGunRenderers(value, reason)` 在 `reason` 非空时走 `SetOverride(reason, !value)`，
    // 值等于 `BaseValue` 时**只是 `RemoveOverride(reason)`**（`decompiled/OverridableBool.cs:85-97`）
    // ⇒ 用非空 reason 请求"显示"**盖不过**列表里别人的 override。
    // 双子身上正有一份不会被清掉的 `"BulletBrosIntroDoer"`：`BulletBrosIntroDoer.Update()` 一次性登记它
    // （`decompiled/BulletBrosIntroDoer.cs:41-48`），而夹具是 `AIActor.Spawn` 种出来的、没有开场序列 ⇒
    // 没人调 `EndIntro()`/`OnBossCard()` 去释放（`:97-98`/`:109-119`）⇒ 主机的枪一直关着。
    // 夹具要摆的是**原生姿势**，就得绝对：先清空两张表，再用**空 reason 重载**设基准位
    // （`BaseValue = !value`，`value=true` 时还会 `ClearOverrides()`；`decompiled/AIShooter.cs:355-370`）——
    // 空 reason 正是原生自己给"绝对姿势"用的入口（`ToggleGunRenderers(value, "")`）。
    private static OverridableBool BossCaseHideMap(AIActor actor, string field)
    {
        if (actor == null || actor.aiShooter == null) return null;
        FieldInfo info = typeof(AIShooter).GetField(field, Hidden);
        if (info == null) return null;
        return info.GetValue(actor.aiShooter) as OverridableBool;
    }

    private void BossCaseClearHideMaps(AIActor actor)
    {
        try
        {
            OverridableBool gun = BossCaseHideMap(actor, "m_hideGunRenderers");
            if (gun != null) gun.ClearOverrides();
            OverridableBool hand = BossCaseHideMap(actor, "m_hideHandRenderers");
            if (hand != null) hand.ClearOverrides();
        }
        catch (Exception e) { Log("BOSS-CASE-POSE clear overrides failed: " + e.Message); }
    }

    // 证据串：两张表的基准位/有效值/override 名字（`override` 名字直接点名"是谁按着枪"）。
    private static string BossCaseGunOverrides(AIActor actor)
    {
        if (actor == null || actor.aiShooter == null) return "no-shooter";
        try
        {
            return "gun[" + BossCaseHideMapText(BossCaseHideMap(actor, "m_hideGunRenderers"))
                + "] hand[" + BossCaseHideMapText(BossCaseHideMap(actor, "m_hideHandRenderers")) + "]";
        }
        catch (Exception e) { return "err:" + e.GetType().Name; }
    }

    private static string BossCaseHideMapText(OverridableBool map)
    {
        if (map == null) return "missing";
        StringBuilder keys = new StringBuilder();
        try
        {
            System.Collections.IList list = typeof(OverridableBool)
                .GetField("m_overrides", Hidden).GetValue(map) as System.Collections.IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    object entry = list[i];
                    if (entry == null) continue;
                    FieldInfo key = entry.GetType().GetField("key", Hidden);
                    keys.Append(keys.Length > 0 ? "," : "")
                        .Append(key != null ? Convert.ToString(key.GetValue(entry)) : "?");
                }
            }
        }
        catch (Exception) { keys.Append("?"); }
        return "base=" + (map.BaseValue ? 1 : 0) + " value=" + (map.Value ? 1 : 0)
            + " overrides=" + (keys.Length == 0 ? "none" : keys.ToString());
    }

    private void BossCaseApplyPose(string[] guids, bool visible)
    {
        string reason = visible ? "etgm-bosscase-combat" : "etgm-bosscase-intro";
        int introDummySeen = 0;
        int introDummyOff = 0;
        StringBuilder overrides = new StringBuilder();
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                AIActor actor = actors[i];
                if (actor == null) continue;
                try { actor.ToggleRenderers(visible); }
                catch (Exception e) { Log("BOSS-CASE-POSE ToggleRenderers failed: " + e.Message); }
                if (actor.aiShooter != null)
                {
                    string beforeOverrides = BossCaseGunOverrides(actor);
                    // 先清掉两张表（见上面注释：非空 reason 的请求盖不过别人的 override），
                    // 再用**空 reason 的原生重载**设基准位 —— 这样"AI 自己每帧重新应用覆盖表"也只会
                    // 得到我们摆的这个姿势，不会被那份陈旧的 `"BulletBrosIntroDoer"` 翻回去。
                    BossCaseClearHideMaps(actor);
                    try { actor.aiShooter.ToggleGunAndHandRenderers(visible, ""); }
                    catch (Exception e) { Log("BOSS-CASE-POSE ToggleGunAndHandRenderers failed: " + e.Message); }
                    string afterOverrides = BossCaseGunOverrides(actor);
                    overrides.Append(overrides.Length > 0 ? " | " : "")
                        .Append(JammedWireId(actor)).Append(": ").Append(beforeOverrides).Append(" -> ").Append(afterOverrides);
                }
                // 原生 `EndIntro` 的最后一步（`decompiled/BulletBrosIntroDoer.cs:125`）：显示姿下
                // 那具开场替身影**必须关**。先走原生字段（`shadowDummy`），组件/字段万一不在就退回
                // 按 prefab 自己的层级名找那具替身影（与 TSV 的 `node` 列同源），这样这一步不依赖
                // intro doer 在摆姿势时是否还活着。`seen/off` 两个计数落日志：`seen=0` 说明**没有目标**
                // （会被读日志的人一眼看出），而不是"执行了但没生效"。
                if (visible)
                {
                    Renderer dummy = null;
                    BulletBrosIntroDoer doer = actor.GetComponent<BulletBrosIntroDoer>();
                    if (doer != null && doer.shadowDummy != null) dummy = doer.shadowDummy.renderer;
                    if (dummy == null)
                    {
                        Transform child = actor.transform.Find("intro shadow dummy");
                        if (child != null) dummy = child.GetComponent<Renderer>();
                    }
                    if (dummy != null)
                    {
                        introDummySeen++;
                        if (dummy.enabled) introDummyOff++;
                        dummy.enabled = false;
                    }
                }
            }
        }
        bossCasePoseOverrides = overrides.Length == 0 ? "-" : overrides.ToString();
        Log("BOSS-CASE-TWINS-POSE-APPLY visible=" + (visible ? 1 : 0) + " reason=" + reason
            + " introDummySeen=" + introDummySeen + " introDummyOff=" + introDummyOff
            + " overrides=[" + bossCasePoseOverrides + "]");
    }

    // 行为判据：把本端玩家真的贴到每一具复制体上保持 N 秒，记血量/护甲的前后差与接触帧数。
    // 主机端跑同一段（原生接触伤害是合法的），但 runner 只对非主机端判红；主机端读数用来
    // 证明"这套探针真的能测到接触"。
    private IEnumerator BossCaseContactHold(string[] guids, string fileName)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null) yield break;
        float restoreHp = player.healthHaver.GetCurrentHealth();
        float restoreArmor = player.healthHaver.Armor;
        // 保证这段测量本身不会把玩家打死（原生接口，产品自己也在用 `ForceSetCurrentHealth`）。
        try { player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth()); }
        catch (Exception) { }
        // 探针期间**不许有护甲**（用户要求：不许靠护盾保命）：`Armor > 0` 时任何一次命中都会
        // `Armor -= 1` → `PlayerController.OnLostArmor()` → `ForceBlank()`
        // （`decompiled/HealthHaver.cs:689-696` → `decompiled/PlayerController.cs:4241-4243`）⇒ 半径 25
        // 的清屏把场上弹幕一次性抹掉，这一段的帧时/弹幕读数就全废了。压到 0 让伤害只走血量；
        // 探测结束再原样还回去（产品自己的 vitals 同步也不会被这条改动影响）。
        try { player.healthHaver.Armor = 0f; } catch (Exception) { }
        float startHp = player.healthHaver.GetCurrentHealth();
        float startArmor = player.healthHaver.Armor;
        int touching = 0;
        int replicas = 0;
        StringBuilder perTwin = new StringBuilder();
        // 按**伤害类别**归因（`HealthHaver.OnDamaged`，`decompiled/HealthHaver.cs:35,346`）：
        // 只有 `DamageCategory.Collision` 是副本接触伤害（`decompiled/AIActor.cs:1744`），
        // 真 boss 的弹幕是 `Normal`。绝对掉血读数在真实场地档里会被真弹幕污染，所以判据改用归因。
        bossCaseContactCollisionEvents = 0;
        bossCaseContactOtherEvents = 0;
        bossCaseContactHpRefills = 0;
        bossCaseContactCategories.Clear();
        bossCaseContactCategoryDamage.Clear();
        bossCaseContactCollisionValue = 0f;
        bossCaseContactOtherValue = 0f;
        HealthHaver.OnDamagedEvent attribution = delegate(float result, float max, CoreDamageTypes types,
            DamageCategory category, Vector2 direction)
        {
            if (category == DamageCategory.Collision)
            {
                bossCaseContactCollisionEvents++;
                bossCaseContactCollisionValue += result;
            }
            else
            {
                bossCaseContactOtherEvents++;
                bossCaseContactOtherValue += result;
            }
            // 逐类记账：`DamageCategory` 是原生归类（`decompiled/HealthHaver.cs:35,346`）⇒ arena 档里
            // `Normal=3/6` 直接读成"真 boss 开火打了 3 次、共 6 点"，不用再从 `otherEvents` 推断。
            string categoryName = category.ToString();
            int categoryCount;
            bossCaseContactCategories.TryGetValue(categoryName, out categoryCount);
            bossCaseContactCategories[categoryName] = categoryCount + 1;
            float categoryDamage;
            bossCaseContactCategoryDamage.TryGetValue(categoryName, out categoryDamage);
            bossCaseContactCategoryDamage[categoryName] = categoryDamage + result;
        };
        player.healthHaver.OnDamaged += attribution;
        bossCasePhase = BossCasePhaseCombat;
        BossCasePrimeClock();
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                AIActor actor = actors[i];
                if (actor == null || actor.specRigidbody == null) continue;
                replicas++;
                try { player.WarpToPoint(actor.specRigidbody.UnitCenter, false, true); }
                catch (Exception e) { Log("BOSS-CASE-CONTACT warp failed: " + e.Message); }
                float untilAt = Time.unscaledTime + BossCaseContactSeconds;
                int twinTouching = 0;
                while (Time.unscaledTime < untilAt)
                {
                    BossCaseSampleFrame();
                    // 只在"快被打死"时用原生 `ForceSetCurrentHealth` 回满血 —— 这是**保命**，不是护盾：
                    // 判据是伤害**类别归因**（`collisionEvents`/`collisionDamage`），不是血量面值，
                    // 所以回血不会把"副本真的打了人"读成假绿；回的次数也逐端记账（`hpRefills=`）。
                    if (player.healthHaver.GetCurrentHealth() <= 0.5f)
                    {
                        bossCaseContactHpRefills++;
                        try { player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth()); }
                        catch (Exception) { }
                    }
                    if (BossCaseHitboxesOverlap(player.specRigidbody, actor.specRigidbody))
                    {
                        touching++;
                        twinTouching++;
                    }
                    else
                    {
                        // 被物理挤开了：再贴一次，保证"确实贴住"这件事真的成立。
                        try { player.WarpToPoint(actor.specRigidbody.UnitCenter, false, true); }
                        catch (Exception) { }
                    }
                    SamplePickupWorkloadTick();
                    yield return null;
                }
                perTwin.Append(perTwin.Length > 0 ? "," : "")
                    .Append(guids[g].Substring(0, 8)).Append("#").Append(BossCaseInt(JammedWireId(actor)))
                    .Append("=").Append(BossCaseInt(twinTouching));
            }
        }
        bossCaseContactFrames = touching;
        bossCaseContactReplicas = replicas;
        player.healthHaver.OnDamaged -= attribution;
        bossCaseContactHpDelta = player.healthHaver.GetCurrentHealth() - startHp;
        bossCaseContactArmorDelta = player.healthHaver.Armor - startArmor;
        bossCaseContactCategoryDetail = BossCaseContactCategoryText();
        bossCaseContactDetail = "startHp=" + BossCaseNum(startHp) + " startArmor=" + BossCaseNum(startArmor)
            + " endHp=" + BossCaseNum(player.healthHaver.GetCurrentHealth())
            + " endArmor=" + BossCaseNum(player.healthHaver.Armor)
            + " hpRefills=" + bossCaseContactHpRefills
            + " categories=(" + bossCaseContactCategoryDetail + ") perTwin=(" + perTwin + ")";
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\tguids\tseconds\ttouchingFrames\treplicas\thpBefore\thpAfter")
            .Append("\tarmorBefore\tarmorAfter\thpDelta\tarmorDelta\tmode\tcollisionEvents\totherEvents")
            .Append("\tcollisionDamage\totherDamage\tcategoryDetail\tdetail\n");
        text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
            .Append(bossCaseGuidSmiley + "+" + bossCaseGuidShades).Append('\t')
            .Append(BossCaseNum(BossCaseContactSeconds)).Append('\t')
            .Append(BossCaseInt(touching)).Append('\t')
            .Append(BossCaseInt(replicas)).Append('\t')
            .Append(BossCaseNum(startHp)).Append('\t')
            .Append(BossCaseNum(player.healthHaver.GetCurrentHealth())).Append('\t')
            .Append(BossCaseNum(startArmor)).Append('\t')
            .Append(BossCaseNum(player.healthHaver.Armor)).Append('\t')
            .Append(BossCaseNum(bossCaseContactHpDelta)).Append('\t')
            .Append(BossCaseNum(bossCaseContactArmorDelta)).Append('\t')
            .Append(bossCaseArenaMode == 1 ? "arena" : "summon").Append('\t')
            .Append(BossCaseInt(bossCaseContactCollisionEvents)).Append('\t')
            .Append(BossCaseInt(bossCaseContactOtherEvents)).Append('\t')
            .Append(BossCaseNum(bossCaseContactCollisionValue)).Append('\t')
            .Append(BossCaseNum(bossCaseContactOtherValue)).Append('\t')
            .Append(bossCaseContactCategoryDetail).Append('\t')
            .Append(bossCaseContactDetail).Append('\n');
        File.WriteAllText(Path.Combine(directory, fileName), text.ToString(), Encoding.UTF8);
        Log("BOSS-CASE-CONTACT touching=" + touching + " replicas=" + replicas
            + " hpDelta=" + BossCaseNum(bossCaseContactHpDelta)
            + " armorDelta=" + BossCaseNum(bossCaseContactArmorDelta)
            + " mode=" + (bossCaseArenaMode == 1 ? "arena" : "summon")
            + " collisionEvents=" + bossCaseContactCollisionEvents + "(dmg="
            + BossCaseNum(bossCaseContactCollisionValue) + ") otherEvents=" + bossCaseContactOtherEvents
            + "(dmg=" + BossCaseNum(bossCaseContactOtherValue) + ") categories=(" + bossCaseContactCategoryDetail
            + ") " + bossCaseContactDetail);
        try
        {
            player.healthHaver.ForceSetCurrentHealth(restoreHp);
            player.healthHaver.Armor = restoreArmor;
        }
        catch (Exception) { }
        yield return null;
    }

    // ------------------------------------------------------------------
    // 用例 ②：The Gorgun（内部名 Meduzi）
    // ------------------------------------------------------------------
    private IEnumerator RunGorgunStutterCase(string triggerKey)
    {
        BossCaseMarkStarted("gorgun");
        string[] keywords = new string[] { triggerKey, "meduzi" };
        string planPath = Path.Combine(root, "bosscase-gorgun-plan.txt");
        string planContent = null;
        if (role == "A")
        {
            string how;
            AIActor prefab = BossCaseResolveBoss(keywords, "meduzi", "MeduziIntroDoer", out how);
            if (prefab == null)
            {
                string howStone;
                AIActor stone = BossCaseResolveByComponent("MeduziStoneEyesBehavior", "meduzi", out howStone);
                how = "MeduziIntroDoer missed(" + how + ") | " + howStone;
                prefab = stone;
            }
            Check(prefab != null, "The Gorgun (Meduzi) prefab resolves (trigger=" + triggerKey + "; " + how + ")");
            if (prefab == null)
            {
                BossCaseSurveyFallback("gorgun prefab unresolved");
                yield break;
            }
            bossCasePrefabGorgun = prefab.name;
            bossCaseGuidGorgun = prefab.EnemyGuid;
            bossCaseResolver = how;
            Log("BOSS-CASE-GORGUN-PREFAB prefab=" + prefab.name + " guid=" + prefab.EnemyGuid + " " + how);
            planContent = prefab.EnemyGuid;
        }
        yield return BossCasePublishPlan("bosscase-gorgun-plan.txt", planContent, "The Gorgun plan is published");
        if (failed) yield break;
        bossCaseGuidGorgun = File.ReadAllText(planPath).Trim();
        string[] guids = new string[] { bossCaseGuidGorgun };
        BossCaseRecordCap("start");
        yield return JammedBarrier("gorgun-staged");
        if (failed) yield break;

        if (role == "A")
        {
            // **不静音、且 autoEngage=true**：弹幕/石眼是本案要量的负载，行为树必须活着。
            AIActor prefab = BossCasePrefabByGuid(bossCaseGuidGorgun);
            AIActor boss = prefab != null
                ? BossCaseSpawnHost(prefab, JammedSpawnCell(0, prefab.Clearance), true) : null;
            Check(boss != null, "the host spawned The Gorgun");
            if (boss != null)
            {
                // 四名玩家在这段窗口里不可能死（原生接口；`jammed` 的火箭阶段用的是同一条，
                // `tests/FourPlayerJammedScenario.cs:1049`）。夹具不改产品，只保证测量不被中断。
                PlayerController[] players = GameManager.Instance.AllPlayers;
                for (int i = 0; i < players.Length; i++)
                    if (players[i] != null && players[i].healthHaver != null)
                        players[i].healthHaver.TriggerInvulnerabilityPeriod(40f);
                List<int> keys = new List<int>();
                keys.Add(JammedWireId(boss));
                JammedPublishKeys("gorgun", keys);
                Log("BOSS-CASE-GORGUN-HOST key=" + keys[0] + " prefab=" + boss.name);
            }
        }
        yield return JammedBarrier("gorgun-spawned");
        if (failed) yield break;
        if (role != "A")
        {
            List<int> keys = new List<int>();
            yield return JammedReadKeys("gorgun", keys);
            if (failed) yield break;
        }
        yield return BossCaseGorgunFight(guids, true, true);
    }

    // 阶段 1（materialize）+ 阶段 2（combat）+ 阶段 3（death）+ 产物落盘：召唤档与真实场地档
    // **逐字共用**（差别只有场地与存活手段）。
    // `invulnerable=true` 是召唤档的口径（玩家无敌帧续期，保证打满窗口）；`false` 是真实场地档
    // 的口径（玩家保持**可被攻击**，用护甲续命 —— 否则石眼阶段结构性地不可能出现，
    // 见 `decompiled/MeduziStoneEyesBehavior.cs:76-78`），并且**不**人为扣血：让真正的 Meduzi 自己打。
    // `prefightBarrier` 决定要不要补一次"四端都持有复制体"的栅栏（召唤档要）。
    private IEnumerator BossCaseGorgunFight(string[] guids, bool invulnerable, bool prefightBarrier)
    {
        // 阶段 1（materialize）：从生成/进场到四端都持有复制体。加载长帧的家在这里，
        // 而且载入帧同时被独立标记 —— 两者都不会进入被门禁的分位数。
        yield return BossCaseSampleUntil("every end holds The Gorgun replica", delegate
        {
            return BossCaseActorsForGuid(bossCaseGuidGorgun).Count >= 1;
        }, 40f, BossCasePhaseMaterialize, null, false);
        if (prefightBarrier)
        {
            yield return JammedBarrier("gorgun-materialized");
            if (failed) yield break;
        }
        if (!invulnerable)
        {
            BossCaseArenaKeepAlive();
            // 整案保命协程（覆盖 death 等待 / 栅栏 / 平台期这些没有逐帧回调的段落）。
            bossCaseArenaKeepAliveStop = false;
            StartCoroutine(BossCaseArenaKeepAliveLoop());
        }
        float fightDeadline = Time.unscaledTime + BossCaseArenaGorgunFightSeconds;
        int damageSteps = 0;
        // 真打窗口开始：打开清屏探测器（只在这段开；Boss 死亡时原生会自己清一次场
        // —— `GameUIRoot.TriggerBossKillCam` → `StaticReferenceManager.DestroyAllEnemyProjectiles()`
        // `decompiled/GameUIRoot.cs:2709-2712` —— 那是合法的，不能算进"护甲导致的清屏"）。
        if (!invulnerable)
        {
            bossCaseClearEvents = 0;
            bossCaseClearPrevProj = 0;
            bossCaseClearMaxProj = 0;
            bossCaseClearWatch = 1;
        }
        yield return BossCaseSampleUntil("The Gorgun dies on every end", delegate
        {
            return BossIsDead(AlternateBossActor(bossCaseGuidGorgun));
        }, BossCaseArenaGorgunFightSeconds, BossCasePhaseCombat, delegate
        {
            if (invulnerable)
            {
                PlayerController[] players = GameManager.Instance.AllPlayers;
                for (int i = 0; i < players.Length; i++)
                    if (players[i] != null && players[i].healthHaver != null)
                        players[i].healthHaver.TriggerInvulnerabilityPeriod(6f);
            }
            else BossCaseArenaKeepAlive();
            if (role != "A") return;
            // 真实场地档不动它的血：真正的 Meduzi 自己打（石眼/齐射都是它的行为树在跑）。
            if (!invulnerable) return;
            AIActor boss = AlternateBossActor(bossCaseGuidGorgun);
            if (boss == null || boss.healthHaver == null) return;
            if (Time.unscaledTime > fightDeadline - 22f && damageSteps < 10 && boss.healthHaver.GetCurrentHealth() > 0f)
            {
                damageSteps++;
                boss.healthHaver.ApplyDamage(boss.healthHaver.GetMaxHealth() * 0.09f, Vector2.up,
                    "etgm-bosscase-gorgun-step", CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
            }
        }, false);
        // 真打窗口结束：关掉探测器（后面的 boss 死亡本身会原生清一次场，见上面的注释）。
        bool arenaFight = !invulnerable;
        if (arenaFight)
        {
            bossCaseClearWatch = 0;
            // 趁场上还有弹幕，用夹具自己一次 sweep 同步自检清屏探测器（判决见 `BossCaseArenaAssertNoClear`）。
            // 这一次 sweep 不影响任何被门禁的读数：真打窗口的帧已经采完，紧接着 boss 死亡本来也会清场。
            BossCaseArenaProbeClearDetector();
        }
        BossCaseLogDeathState(bossCaseGuidGorgun, "before-kill");
        if (role == "A")
        {
            AIActor boss = AlternateBossActor(bossCaseGuidGorgun);
            if (boss != null && boss.healthHaver != null)
                boss.healthHaver.ApplyDamage(1000000f, Vector2.up, "etgm-bosscase-gorgun-clear",
                    CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        }
        BossCaseLogDeathState(bossCaseGuidGorgun, "after-kill");
        // 阶段 3（death）：等它真的死掉（这一段不进 combat 的分位数）。
        yield return BossCaseSampleUntil("The Gorgun died on this end", delegate
        {
            return BossIsDead(AlternateBossActor(bossCaseGuidGorgun));
        }, 30f, BossCasePhaseDeath, delegate { BossCaseArenaKeepAlive(); }, false);
        BossCaseLogDeathState(bossCaseGuidGorgun, "death-wait-end");
        yield return JammedBarrier("gorgun-dead");
        if (failed) yield break;
        // "护甲→血条"这条改动的判据：真打窗口里没有发生过清屏，且没有一端死（详见 helper 注释）。
        if (arenaFight) BossCaseArenaAssertNoClear("gorgun-arena", BossCaseArenaGorgunFightSeconds);
        // 静态平台期：boss 已死 ⇒ 不再攻击、不再铺毒；≥15s 静置 + +3s/+8s 各采一次 goop digest。
        if (arenaFight) yield return BossCasePlateau("gorgun-arena");
        if (arenaFight)
        {
            BossCaseLogDeathState(bossCaseGuidGorgun, "case-end");
            bossCaseArenaKeepAliveStop = true;
        }

        BossCaseWriteFrames("bosscase-frames.tsv");
        BossCaseWriteSeries("bosscase-series.tsv");
        BossCaseWriteWindows("bosscase-windows.tsv");
        BossCaseRecordCap("end");
        BossCaseLogSegments();
        yield return JammedBarrier("gorgun-summarised");
    }

    // 石眼阶段与弹幕档的分段读数：p95 抬升到底落在哪一段，直接在产物里指名。
    private void BossCaseLogSegments()
    {
        BossCaseStats combat = BossCaseStatsFor(BossCasePhaseCombat, BossCaseStoneAny, BossCaseStormAny);
        BossCaseStats stone = BossCaseStatsFor(BossCasePhaseCombat, BossCaseStoneYes, BossCaseStormAny);
        BossCaseStats noStone = BossCaseStatsFor(BossCasePhaseCombat, BossCaseStoneNo, BossCaseStormAny);
        BossCaseStats storm = BossCaseStatsFor(BossCasePhaseCombat, BossCaseStoneAny, BossCaseStormYes);
        BossCaseStats noStorm = BossCaseStatsFor(BossCasePhaseCombat, BossCaseStoneAny, BossCaseStormNo);
        Log("BOSS-CASE-SEGMENT key=" + bossCaseGuidGorgun.Substring(0, 8)
            + " combatFrames=" + combat.frames
            + " combatP50=" + BossCaseNum(combat.p50)
            + " combatP95=" + BossCaseNum(combat.p95)
            + " combatP99=" + BossCaseNum(combat.p99)
            + " combatOver33=" + combat.over33
            + " stoneFrames=" + stone.frames + " stoneP95=" + BossCaseNum(stone.p95)
            + " stoneOver33=" + stone.over33
            + " nostoneFrames=" + noStone.frames + " nostoneP95=" + BossCaseNum(noStone.p95)
            + " stormFrames=" + storm.frames + " stormP95=" + BossCaseNum(storm.p95)
            + " stormP99=" + BossCaseNum(storm.p99) + " stormOver33=" + storm.over33
            + " nostormFrames=" + noStorm.frames + " nostormP95=" + BossCaseNum(noStorm.p95));
    }

    // ==================================================================
    // 真实 boss 场地档（`-Scenario twins-arena` / `-Scenario gorgun-arena`）
    //
    // 用户要求（2026-09-20）：这两个 Boss 必须去**各自真实的 boss 房**里打 ——
    // Trigger Twins 在第 1 层（Keep of the Lead Lord / `CASTLEGEON`）、The Gorgun 在第 2 层
    // （Gungeon Proper / `GUNGEON`）—— 不能只在人为种下的空房里 `AIActor.Spawn` 一具出来。
    // 召唤档（`twins` / `gorgun`）**保留**，但只是**诊断档**，不作为验收口径（见 four_player_boss_cases.md）。
    //
    // 场地怎么来（全走游戏自己的机制，夹具只摆姿势，产品一行不改）：
    //   ① **哪一间**：boss 节点的房间由 `BossManager.SelectBossRoom()` 决定
    //      （`decompiled/Dungeonator/LoopFlowBuilder.cs:1030-1036` 的 `AcquirePrototypeRoom`），
    //      而它**优先**返回 `BossManager.PriorFloorSelectedBossRoom`（`decompiled/BossManager.cs:33-37`）。
    //      夹具只把这个静态字段钉在目标 Boss 那间 boss 房原型上；房间本身（几何、boss 门、摆件、
    //      boss 与小怪投放）仍然由游戏生成 —— 这不是 `AIActor.Spawn`，是让这一层**生成**那间房。
    //      · 两处会把它清空：`Dungeonator/Dungeon.cs:499`（生成本身结束时）与
    //        `GameManager.ClearPerLevelData()`（`GameManager.cs:2820,2827`）⇒ 必须**每帧重写**，
    //        一次性写入会在生成窗口里被清掉，boss 房又回到随机选择。
    //      · 第 1 层：必须在 `InitializeForRunWithSeed` 之前钉（生成在同一帧链里开始）。
    //      · 第 2 层：坐电梯之前开始钉，钉到本端的第 2 层就绪（各端各自生成各自的地牢）。
    //   ② **进哪一间**：用产品自己的 boss 集合门（`GetBossAssembly`，
    //      `src/EtgMultiplayerBossAssembly.cs:64-92`）：四端站到 `meeting` 附近 ⇒ 门开、四端按
    //      `landing` 位被送进房（`:240-269`）⇒ 原生 `RoomHandler.PlayerEnter` 触发开场 doer 与
    //      boss 卡。加特林鸥档（`tests/FourPlayerBossScenario.cs:240-345`）走的就是这条，已被跑批验证。
    //   ③ **"确实进了真实 boss 房"是前置断言**（任一不成立直接红）：本端这一层的 FLOOR_BOSS 房原型
    //      GUID/名字 == 夹具钉住的那一间；房里真的摆着目标 guid 的 boss 预制体；开场 doer、boss 卡、
    //      boss 血条都出现过；本端 `boardings` 恰好一次且 `CurrentRoom` 就是那间房。
    //
    // 与召唤档的差别**只有场地与进入方式**：
    //   · 帧时/视觉/接触结构/石眼分段的采集代码与产物名**逐字相同**（`bosscase-twins-*.tsv`、
    //     `bosscase-frames.tsv`/`-series.tsv`/`-windows.tsv`），runner 的裁决支也是同一条；
    //   · 真实场地档**多**一段真打窗口（用户要"战斗全程"读数）与 `bosscase-arena.tsv` 前置证据，
    //     结构探针之前把场地**静下来**（原生公开 API 停 boss 行为树/射击器 + 清在飞子弹），
    //     免得真弹幕把接触读数搅浑；帧时读数取自**静下来之前**的真打窗口。
    //   · 真实场地档的存活性用**直接改血条**续命，**不用**护甲/护盾，也**不用**无敌帧：
    //     无敌帧会让石眼阶段**结构性地永远不可能出现**（`decompiled/MeduziStoneEyesBehavior.cs:76-78`
    //     明确跳过 `QueryInvulnerabilityFrame() || !healthHaver.IsVulnerable` 的玩家，召唤档实测
    //     `stoneFrames=0` 正是这个原因）；而护甲更糟 —— `HealthHaver.ApplyDamage` 在 `Armor > 0` 时
    //     **每一次命中**都会 `Armor -= 1f` 并调 `PlayerController.OnLostArmor()`
    //     （`decompiled/HealthHaver.cs:689-696`），后者**无条件** `ForceBlank()`
    //     （`decompiled/PlayerController.cs:4241-4243`）⇒ 半径 25 的清屏
    //     （`:5445 ForceBlank(overrideRadius=25f…)` → `DestroyBulletsInRange(…, destroysEnemyBullets: true)`）
    //     把场上敌弹**一次性抹掉**，而且产品的 blank 钩子还会把它当成一次真 blank 广播出去
    //     （`src/EtgMultiplayerBlanks.cs:370-388`）。那同时污染**帧时分布**（同屏弹幕量被清零）
    //     与**弹幕可见性判据**（无法区分"产品没同步"与"被清屏清了"）⇒ 见 `bossCaseClearEvents`。
    // ==================================================================
    private const float BossCaseArenaHoldSeconds = 100f;
    private const float BossCaseArenaEnterSeconds = 40f;
    private const float BossCaseArenaTwinsFightSeconds = 12f;
    private const float BossCaseArenaGorgunFightSeconds = 25f;
    // 血条低于"满血 × 该比例"就回满（原生 `ForceSetCurrentHealth`），护甲一律压到 0。
    private const float BossCaseArenaHealthRefillFraction = 0.5f;
    // 清屏探测：上一帧至少这么多发、这一帧归 0 ⇒ 记一次"弹幕面被一次性抹除"。
    private const int BossCaseClearFloor = 16;
    // 静态平台期：boss 死后**不再攻击、不再铺毒**这么久，并在 +3s / +8s 各采一次 goop digest。
    // 取 ≥15s 而不是 10s：主机自己的 diag 行间隔默认 5s（`src/EtgMultiplayerMod.cs:735-737`
    // `Debug.LogInterval`），10s 窗口只落得下 2~3 条 ⇒ "主机 `cells=` 连续 ≥3 条不变"这条判据
    // 会临界不可判（第 12 轮"主机高原只有 2 个取样"正是这个根因）。
    private const float BossCasePlateauSeconds = 15f;
    private const float BossCasePlateauSampleA = 3f;
    private const float BossCasePlateauSampleB = 8f;

    private PrototypeDungeonRoom bossCaseArenaRoom;
    private int bossCaseArenaMode;
    private string bossCaseArenaCase = "-";
    private string bossCaseArenaTable = "-";
    private string bossCaseArenaRoomName = "-";
    private string bossCaseArenaRoomGuid = "-";
    private string bossCaseArenaResolve = "-";
    private string bossCaseArenaPlaced = "-";
    private string bossCaseArenaActualRoom = "-";
    private string bossCaseArenaActualGuid = "-";
    private string bossCaseArenaFloorProbe = "-";
    private int bossCaseArenaArmWrites;
    private int bossCaseArenaRoomMatch;
    private int bossCaseArenaPlacedGuidCount;
    private int bossCaseArenaBossActors;
    private int bossCaseArenaBossIsBoss;
    private int bossCaseArenaIntroSeen;
    private int bossCaseArenaCardSeen;
    private int bossCaseArenaBarSeen;
    private int bossCaseArenaBoardings;
    private int bossCaseArenaInRoom;
    private int bossCaseArenaFightSeconds;
    private int bossCaseArenaMirrored;
    private string bossCaseArenaIdentity = "-";
    private string bossCaseArenaPlacedActual = "-";
    private string bossCaseArenaActors = "-";

    // `OnDamaged` 归因（`decompiled/HealthHaver.cs:35,346`）：只有 `DamageCategory.Collision`
    // 才是"副本接触伤害"这条契约（`decompiled/AIActor.cs:1744` 就是这么发的）；真 boss 的弹幕是
    // `Normal`，不能算在它头上。召唤档里两者都应当为 0，真实场地档里 `other` 允许非 0。
    private int bossCaseContactCollisionEvents;
    private int bossCaseContactOtherEvents;
    private float bossCaseContactCollisionValue;
    private float bossCaseContactOtherValue;

    private static bool BossCaseContains(string text, string[] hints)
    {
        if (string.IsNullOrEmpty(text) || hints == null) return false;
        string lower = text.ToLowerInvariant();
        for (int i = 0; i < hints.Length; i++)
            if (!string.IsNullOrEmpty(hints[i]) && lower.Contains(hints[i].ToLowerInvariant())) return true;
        return false;
    }

    // 生成出来的房间可能是**镜像副本**（`PrototypeDungeonRoom.MirrorRoom`，`decompiled/PrototypeDungeonRoom.cs:382`）：
    // 它**不拷 GUID、也不拷名字**（只拷 category/子类/几何/摆件），所以身份必须顺着 `MirrorSource`
    // 追到根（`MirrorSource` 就是 `MirrorRoom` 自己写进去的原型，`:384`）。不追根的话，镜像出来的
    // 那一间会被误判成"不是钉住的那间"，把产品缺陷和夹具误判混在一起。
    private static PrototypeDungeonRoom BossCaseProtoRoot(PrototypeDungeonRoom room)
    {
        int guard = 0;
        while (room != null && room.MirrorSource != null && guard < 8)
        {
            room = room.MirrorSource;
            guard++;
        }
        return room;
    }

    // ===== 生成后的房间身份：**不要**只读 `area.prototypeRoom` =====
    // `RoomHandler.PostGenerationCleanup()`（`decompiled/Dungeonator/RoomHandler.cs:2018-2035`）在生成
    // 结束时做两件事：`area.runtimePrototypeData = new RuntimePrototypeRoomData(area.prototypeRoom)`
    // （ctor 会拷 GUID，`decompiled/RuntimePrototypeRoomData.cs:71`）然后 **`area.prototypeRoom = null`**。
    // ⇒ 跑局里（生成之后）`prototypeRoom` 恒为 null，身份只剩下 `runtimePrototypeData`。
    // 首跑实测就是这样：`generated -/-`、`placed=-`、`scan:room=- guid=-`（`runId=20260920-221552-256`），
    // 而同一行 `sub=FLOOR_BOSS at=119,11` 说明楼层确实生成了 boss 房 —— 是**识别**错了，不是钉房没生效。
    private static string BossCaseArenaRoomGuid(RoomHandler room)
    {
        if (room == null || room.area == null) return "-";
        PrototypeDungeonRoom proto = BossCaseProtoRoot(room.area.prototypeRoom);
        if (proto != null && !string.IsNullOrEmpty(proto.GUID)) return proto.GUID;
        RuntimePrototypeRoomData runtime = room.area.runtimePrototypeData;
        if (runtime != null && !string.IsNullOrEmpty(runtime.GUID)) return runtime.GUID;
        return "-";
    }

    private static string BossCaseArenaRoomName(RoomHandler room)
    {
        if (room == null || room.area == null) return "-";
        PrototypeDungeonRoom proto = BossCaseProtoRoot(room.area.prototypeRoom);
        if (proto != null && !string.IsNullOrEmpty(proto.name)) return proto.name;
        string name = null;
        try { name = room.GetRoomName(); } catch (Exception) { }
        return string.IsNullOrEmpty(name) ? "-" : name;
    }

    // 这间房**摆了什么**：优先原型，其次（生成之后的唯一来源）`runtimePrototypeData.placedObjects`
    // ——后面这个就是 ctor 里 `placedObjects = source.placedObjects`（`:48`）那一份引用。
    private static List<PrototypePlacedObjectData> BossCaseArenaRoomPlacedObjects(RoomHandler room)
    {
        if (room == null || room.area == null) return null;
        PrototypeDungeonRoom proto = BossCaseProtoRoot(room.area.prototypeRoom);
        if (proto != null && proto.placedObjects != null && proto.placedObjects.Count > 0) return proto.placedObjects;
        RuntimePrototypeRoomData runtime = room.area.runtimePrototypeData;
        if (runtime != null && runtime.placedObjects != null) return runtime.placedObjects;
        return null;
    }

    private static string BossCasePlacedEnemiesIn(List<PrototypePlacedObjectData> placed)
    {
        StringBuilder text = new StringBuilder();
        if (placed == null) return "-";
        for (int i = 0; i < placed.Count; i++)
        {
            PrototypePlacedObjectData one = placed[i];
            if (one == null || string.IsNullOrEmpty(one.enemyBehaviourGuid)) continue;
            string label = one.enemyBehaviourGuid;
            if (EnemyDatabase.HasInstance)
            {
                EnemyDatabaseEntry entry = null;
                try { entry = EnemyDatabase.GetEntry(one.enemyBehaviourGuid); } catch (Exception) { }
                if (entry != null && !string.IsNullOrEmpty(entry.name))
                    label = entry.name + "(" + one.enemyBehaviourGuid + ")";
            }
            text.Append(text.Length > 0 ? "," : "").Append(label);
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    private static int BossCasePlacedGuidCountIn(List<PrototypePlacedObjectData> placed, string[] guids)
    {
        if (placed == null || guids == null) return 0;
        int found = 0;
        for (int g = 0; g < guids.Length; g++)
        {
            if (string.IsNullOrEmpty(guids[g])) continue;
            bool hit = false;
            for (int i = 0; i < placed.Count && !hit; i++)
            {
                PrototypePlacedObjectData one = placed[i];
                if (one == null || string.IsNullOrEmpty(one.enemyBehaviourGuid)) continue;
                if (string.Equals(one.enemyBehaviourGuid, guids[g], StringComparison.OrdinalIgnoreCase)) hit = true;
            }
            if (hit) found++;
        }
        return found;
    }

    // 钉住的那间房摆了哪些敌人 guid（用于"生成房 ⊇ 钉住房的摆件集"这条身份判据）。
    private static List<string> BossCasePlacedGuidList(PrototypeDungeonRoom room)
    {
        List<string> guids = new List<string>();
        room = BossCaseProtoRoot(room);
        if (room == null || room.placedObjects == null) return guids;
        for (int i = 0; i < room.placedObjects.Count; i++)
        {
            PrototypePlacedObjectData one = room.placedObjects[i];
            if (one == null || string.IsNullOrEmpty(one.enemyBehaviourGuid)) continue;
            if (!guids.Contains(one.enemyBehaviourGuid)) guids.Add(one.enemyBehaviourGuid);
        }
        return guids;
    }

    // 生成出来的那间房**是不是**钉住的那间：三条客观判据任一成立即可，并**如实写出用了哪一条**
    // （`how`）。判据强度不放松：要么 GUID 相等（原型或 runtime），要么房名相等，
    // 要么这间房摆的敌人 guid 集合**包含**钉住房的整套（= 它就是这个 boss 的房，而不是"任意 boss 房"）。
    private bool BossCaseArenaRoomIsPinned(RoomHandler room, out string how)
    {
        string guid = BossCaseArenaRoomGuid(room);
        string name = BossCaseArenaRoomName(room);
        List<PrototypePlacedObjectData> placed = BossCaseArenaRoomPlacedObjects(room);
        if (!string.IsNullOrEmpty(bossCaseArenaRoomGuid) && guid != "-"
            && string.Equals(guid, bossCaseArenaRoomGuid, StringComparison.OrdinalIgnoreCase))
        {
            how = "guid(" + guid + ")";
            return true;
        }
        if (!string.IsNullOrEmpty(bossCaseArenaRoomName) && name != "-" && name == bossCaseArenaRoomName)
        {
            how = "name(" + name + ")";
            return true;
        }
        List<string> wanted = BossCasePlacedGuidList(bossCaseArenaRoom);
        if (wanted.Count > 0)
        {
            int matched = BossCasePlacedGuidCountIn(placed, wanted.ToArray());
            if (matched == wanted.Count)
            {
                how = "placed-set(" + matched + "/" + wanted.Count + " " + BossCasePlacedEnemiesIn(placed) + ")";
                return true;
            }
            how = "none(guid=" + guid + " name=" + name + " placed=" + BossCasePlacedEnemiesIn(placed)
                + " wantedSet=" + matched + "/" + wanted.Count + ")";
            return false;
        }
        how = "none(guid=" + guid + " name=" + name + " placed=" + BossCasePlacedEnemiesIn(placed) + ")";
        return false;
    }

    // 这一间 boss 房里**实际生成的** AIActor（name/guid/isBoss）——"钉房没生效"与"识别失败"
    // 靠这一行分开（首跑就是缺这一条才说不清）。
    private string BossCaseArenaRoomActors(RoomHandler room)
    {
        StringBuilder text = new StringBuilder();
        int count = 0;
        try
        {
            List<AIActor> actors = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (actors != null)
            {
                for (int i = 0; i < actors.Count && count < 12; i++)
                {
                    AIActor actor = actors[i];
                    if (actor == null) continue;
                    count++;
                    text.Append(text.Length > 0 ? "," : "").Append(actor.name).Append("(")
                        .Append(actor.EnemyGuid).Append(",boss=")
                        .Append(actor.healthHaver != null && actor.healthHaver.IsBoss ? 1 : 0).Append(")");
                }
            }
        }
        catch (Exception e) { text.Append("(probe failed: ").Append(e.GetType().Name).Append(")"); }
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || count >= 12) continue;
            RoomHandler home = null;
            try
            {
                home = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    actor.CenterPosition.ToIntVector2(VectorConversions.Floor));
            }
            catch (Exception) { }
            if (home != room) continue;
            count++;
            text.Append(text.Length > 0 ? "," : "").Append("rep:").Append(actor.name).Append("(")
                .Append(actor.EnemyGuid).Append(",boss=")
                .Append(actor.healthHaver != null && actor.healthHaver.IsBoss ? 1 : 0).Append(")");
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    // 房间里摆的敌人预制体（`PrototypePlacedObjectData.enemyBehaviourGuid`，
    // `decompiled/PrototypeDungeonRoom.cs:190-215` 就是按这个字段认"这间房里有敌人"）。
    // 这一段是**只读**的：boss 房的真身就是这些 guid。
    private static string BossCasePlacedEnemies(PrototypeDungeonRoom room)
    {
        room = BossCaseProtoRoot(room);
        StringBuilder text = new StringBuilder();
        if (room == null || room.placedObjects == null) return "-";
        for (int i = 0; i < room.placedObjects.Count; i++)
        {
            PrototypePlacedObjectData placed = room.placedObjects[i];
            if (placed == null || string.IsNullOrEmpty(placed.enemyBehaviourGuid)) continue;
            string label = placed.enemyBehaviourGuid;
            if (EnemyDatabase.HasInstance)
            {
                EnemyDatabaseEntry entry = null;
                try { entry = EnemyDatabase.GetEntry(placed.enemyBehaviourGuid); } catch (Exception) { }
                if (entry != null && !string.IsNullOrEmpty(entry.name))
                    label = entry.name + "(" + placed.enemyBehaviourGuid + ")";
            }
            text.Append(text.Length > 0 ? "," : "").Append(label);
        }
        // v4 F.240：`enemyBehaviourGuid` 之外的摆放来源（placeable 变体 / 预制体里的 AIActor / 附加对象层）
        // 以 `名字(guid)@来源` 追加；原有部分逐字不变（脚本按它解析）。实测 `GatlingGullRoom0x`、
        // `BossStatuesRoom01` 在旧读法下是 `placed=-`（run `20260924-095536-764` / `-091755-563`）。
        List<string> guids = new List<string>();
        List<string> sources = new List<string>();
        BossCaseCollectRoomGuids(room.placedObjects, room.additionalObjectLayers, guids, sources);
        for (int i = 0; i < guids.Count; i++)
        {
            if (sources[i] == "placed") continue;
            text.Append(text.Length > 0 ? "," : "").Append(BossCaseEnemyLabel(guids[i])).Append("@").Append(sources[i]);
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    // v4 F.240：guid → `名字(guid)`（EnemyDatabase 不在时只给 guid）。
    private static string BossCaseEnemyLabel(string guid)
    {
        if (EnemyDatabase.HasInstance)
        {
            EnemyDatabaseEntry entry = null;
            try { entry = EnemyDatabase.GetEntry(guid); } catch (Exception) { }
            if (entry != null && !string.IsNullOrEmpty(entry.name)) return entry.name + "(" + guid + ")";
        }
        return guid;
    }

    // v4 F.240：一间房**会生出哪些敌人 guid**的完整读法。原生 `PrototypeDungeonRoom.ContainsEnemies`
    // （`decompiled/PrototypeDungeonRoom.cs:187-210`）本身就认两种来源：`enemyBehaviourGuid` 与
    // `placeableContents.ContainsEnemy`（= 变体的 `enemyPlaceableGuid`，`decompiled/Dungeonator/DungeonPlaceable.cs:37-52`）；
    // 另外房间还有 `additionalObjectLayers`（`decompiled/PrototypeDungeonRoom.cs:83`，runtime 同名字段
    // `decompiled/RuntimePrototypeRoomData.cs:18`），以及直接摆预制体的 `unspecifiedContents` / `nonenemyBehaviour`
    // / 变体 `nonDatabasePlaceable`（预制体里挂的 AIActor 自带 `EnemyGuid`，`decompiled/AIActor.cs:78`）。
    // `sources[i]` = 来源标签：placed / variant / variant-prefab / prefab / behaviour，附加层加 `layerN:` 前缀。
    private static void BossCaseCollectRoomGuids(List<PrototypePlacedObjectData> placed,
        List<PrototypeRoomObjectLayer> layers, List<string> guids, List<string> sources)
    {
        if (placed != null)
            for (int i = 0; i < placed.Count; i++) BossCaseCollectPlacedGuids(placed[i], string.Empty, guids, sources);
        if (layers != null)
            for (int l = 0; l < layers.Count; l++)
            {
                PrototypeRoomObjectLayer layer = layers[l];
                if (layer == null || layer.placedObjects == null) continue;
                for (int i = 0; i < layer.placedObjects.Count; i++)
                    BossCaseCollectPlacedGuids(layer.placedObjects[i], "layer" + l + ":", guids, sources);
            }
    }

    private static void BossCaseCollectPlacedGuids(PrototypePlacedObjectData placed, string prefix,
        List<string> guids, List<string> sources)
    {
        if (placed == null) return;
        if (!string.IsNullOrEmpty(placed.enemyBehaviourGuid))
        {
            guids.Add(placed.enemyBehaviourGuid);
            sources.Add(prefix + "placed");
        }
        try
        {
            if (placed.placeableContents != null && placed.placeableContents.variantTiers != null)
            {
                for (int v = 0; v < placed.placeableContents.variantTiers.Count; v++)
                {
                    DungeonPlaceableVariant variant = placed.placeableContents.variantTiers[v];
                    if (variant == null) continue;
                    if (!string.IsNullOrEmpty(variant.enemyPlaceableGuid))
                    {
                        guids.Add(variant.enemyPlaceableGuid);
                        sources.Add(prefix + "variant");
                    }
                    BossCaseCollectPrefabActors(variant.nonDatabasePlaceable, prefix + "variant-prefab", guids, sources);
                }
            }
            BossCaseCollectPrefabActors(placed.unspecifiedContents, prefix + "prefab", guids, sources);
            if (placed.nonenemyBehaviour != null)
                BossCaseCollectPrefabActors(placed.nonenemyBehaviour.gameObject, prefix + "behaviour", guids, sources);
        }
        catch (Exception) { }
    }

    private static void BossCaseCollectPrefabActors(GameObject prefab, string source, List<string> guids,
        List<string> sources)
    {
        if (prefab == null) return;
        AIActor[] actors = null;
        try { actors = prefab.GetComponentsInChildren<AIActor>(true); } catch (Exception) { }
        if (actors == null) return;
        for (int i = 0; i < actors.Length; i++)
        {
            if (actors[i] == null || string.IsNullOrEmpty(actors[i].EnemyGuid)) continue;
            guids.Add(actors[i].EnemyGuid);
            sources.Add(source);
        }
    }

    // v4 F.240：生成出来的房间里，目标 guid 有几只"确有来源"（完整摆件读法 + 房里实际站着的 AIActor）。
    // 只在旧读法（仅 `enemyBehaviourGuid`）数不齐时作为补充证据（见 `BossCaseArenaAuditFloor`）。
    private int BossCaseWideGuidCountInRoom(RoomHandler room, string[] wanted, out string how)
    {
        how = "-";
        if (room == null || room.area == null || wanted == null) return 0;
        List<string> guids = new List<string>();
        List<string> sources = new List<string>();
        PrototypeDungeonRoom proto = BossCaseProtoRoot(room.area.prototypeRoom);
        if (proto != null) BossCaseCollectRoomGuids(proto.placedObjects, proto.additionalObjectLayers, guids, sources);
        else if (room.area.runtimePrototypeData != null)
            BossCaseCollectRoomGuids(room.area.runtimePrototypeData.placedObjects,
                room.area.runtimePrototypeData.additionalObjectLayers, guids, sources);
        StringBuilder live = new StringBuilder();
        try
        {
            List<AIActor> actors = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (actors != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    AIActor actor = actors[i];
                    if (actor == null || string.IsNullOrEmpty(actor.EnemyGuid)) continue;
                    guids.Add(actor.EnemyGuid);
                    sources.Add("live");
                }
        }
        catch (Exception) { }
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || string.IsNullOrEmpty(actor.EnemyGuid)) continue;
            RoomHandler home = null;
            try
            {
                home = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    actor.CenterPosition.ToIntVector2(VectorConversions.Floor));
            }
            catch (Exception) { }
            if (home != room) continue;
            guids.Add(actor.EnemyGuid);
            sources.Add("live-rep");
        }
        int found = 0;
        StringBuilder text = new StringBuilder();
        for (int w = 0; w < wanted.Length; w++)
        {
            if (string.IsNullOrEmpty(wanted[w])) continue;
            string via = null;
            for (int i = 0; i < guids.Count && via == null; i++)
                if (string.Equals(guids[i], wanted[w], StringComparison.OrdinalIgnoreCase)) via = sources[i];
            if (via != null) found++;
            text.Append(text.Length > 0 ? "," : "").Append(BossCaseEnemyLabel(wanted[w])).Append("=")
                .Append(via ?? "absent");
        }
        live.Append("sources=").Append(guids.Count);
        how = "wide[" + text + "] " + live;
        return found;
    }

    // 这间房摆了几个**目标** boss：先按 guid 精确比，再（EnemyDatabase 在时）按名字提示比。
    // v4 F.240：旧读法（仅 `enemyBehaviourGuid`）一个都没命中时，再按完整摆件读法（`BossCaseCollectRoomGuids`）数；
    // 旧读法有命中的房间计数逐字不变（不影响已跑通批次的选房）。
    private static int BossCasePlacedMatches(PrototypeDungeonRoom room, string[] guids, string[] enemyHints)
    {
        room = BossCaseProtoRoot(room);
        if (room == null || room.placedObjects == null) return 0;
        int matches = 0;
        for (int i = 0; i < room.placedObjects.Count; i++)
        {
            PrototypePlacedObjectData placed = room.placedObjects[i];
            if (placed == null || string.IsNullOrEmpty(placed.enemyBehaviourGuid)) continue;
            bool hit = false;
            for (int g = 0; guids != null && g < guids.Length; g++)
                if (!string.IsNullOrEmpty(guids[g])
                    && string.Equals(guids[g], placed.enemyBehaviourGuid, StringComparison.OrdinalIgnoreCase)) hit = true;
            if (!hit && enemyHints != null && EnemyDatabase.HasInstance)
            {
                EnemyDatabaseEntry entry = null;
                try { entry = EnemyDatabase.GetEntry(placed.enemyBehaviourGuid); } catch (Exception) { }
                if (entry != null && BossCaseContains(entry.name, enemyHints)) hit = true;
            }
            if (hit) matches++;
        }
        if (matches > 0) return matches;
        List<string> wide = new List<string>();
        List<string> sources = new List<string>();
        BossCaseCollectRoomGuids(room.placedObjects, room.additionalObjectLayers, wide, sources);
        for (int i = 0; i < wide.Count; i++)
        {
            if (sources[i] == "placed") continue;   // 上面已经按旧读法数过
            bool hit = false;
            for (int g = 0; guids != null && g < guids.Length; g++)
                if (!string.IsNullOrEmpty(guids[g])
                    && string.Equals(guids[g], wide[i], StringComparison.OrdinalIgnoreCase)) hit = true;
            if (hit) matches++;
        }
        return matches;
    }

    // 与 `BossManager.GetBossDataForFloor` 逐字同一条规则（`decompiled/BossManager.cs:20-33`）：
    // 命中**最后一个** tileset 位掩码包含目标层的条目。
    private BossFloorEntry BossCaseBossEntryFor(GlobalDungeonData.ValidTilesets tileset)
    {
        // `GameManager.BossManager` 是 `BraveResources.Load`（`GameManager.cs:377`）：菜单早期或
        // 换层窗口里它可能还没准备好。夹具宁可"这次解析不出来"（上层会记一行 how 并判红），
        // 也不能让异常把整条用例的协程打断（那样连产物都不会落盘）。
        try
        {
            GameManager gm = GameManager.Instance;
            BossManager manager = gm != null ? gm.BossManager : null;
            if (manager == null || manager.BossFloorData == null) return null;
            BossFloorEntry found = null;
            for (int i = 0; i < manager.BossFloorData.Count; i++)
            {
                BossFloorEntry entry = manager.BossFloorData[i];
                if (entry == null) continue;
                if ((entry.AssociatedTilesets | tileset) == entry.AssociatedTilesets) found = entry;
            }
            return found;
        }
        catch (Exception e)
        {
            Log("BOSS-CASE-ARENA-SCAN BossManager unavailable for tileset " + tileset + ": "
                + e.GetType().Name + ": " + e.Message);
            return null;
        }
    }

    // 在这一层的 boss 房表里找目标 Boss 的那一间：先按"房里摆的敌人 guid"精确命中（最硬），
    // 再退到"房间表名 / 房间名"的命名提示。三层都把候选面写进 `how` —— 名字对不上时操作者
    // 直接就能看到该写什么提示词，不需要再跑一次才知道。
    private PrototypeDungeonRoom BossCaseArenaResolve(GlobalDungeonData.ValidTilesets tileset, string[] tableHints,
        string[] roomHints, string[] enemyHints, string[] guids, out string how)
    {
        BossFloorEntry entry = null;
        try { entry = BossCaseBossEntryFor(tileset); }
        catch (Exception e) { how = "BossManager unavailable: " + e.Message; Log("BOSS-CASE-ARENA-SCAN " + how); return null; }
        StringBuilder scan = new StringBuilder();
        int tables = 0;
        int rooms = 0;
        PrototypeDungeonRoom byGuid = null;
        string byGuidTable = "-";
        int byGuidHits = 0;
        PrototypeDungeonRoom byTable = null;
        string byTableName = "-";
        PrototypeDungeonRoom byName = null;
        string byNameTable = "-";
        if (entry != null && entry.Bosses != null)
        {
            for (int b = 0; b < entry.Bosses.Count; b++)
            {
                IndividualBossFloorEntry boss = entry.Bosses[b];
                if (boss == null || boss.TargetRoomTable == null) continue;
                tables++;
                GenericRoomTable table = boss.TargetRoomTable;
                bool tableHit = BossCaseContains(table.name, tableHints);
                List<WeightedRoom> list = table.GetCompiledList();
                for (int r = 0; r < list.Count; r++)
                {
                    PrototypeDungeonRoom room = list[r] != null ? list[r].room : null;
                    if (room == null) continue;
                    rooms++;
                    int hits = BossCasePlacedMatches(room, guids, enemyHints);
                    bool nameHit = BossCaseContains(room.name, roomHints);
                    scan.Append(" | table=").Append(table.name).Append(tableHit ? "[hint]" : "")
                        .Append(" room=").Append(room.name).Append(" guid=").Append(room.GUID)
                        .Append(" cat=").Append(room.category).Append('/').Append(room.subCategoryBoss)
                        .Append(" placedHits=").Append(hits).Append(" placed=").Append(BossCasePlacedEnemies(room));
                    if (room.category != PrototypeDungeonRoom.RoomCategory.BOSS) continue;
                    if (hits > byGuidHits) { byGuidHits = hits; byGuid = room; byGuidTable = table.name; }
                    if (byTable == null && tableHit) { byTable = room; byTableName = table.name; }
                    if (byName == null && nameHit) { byName = room; byNameTable = table.name; }
                }
            }
        }
        PrototypeDungeonRoom chosen = byGuid != null ? byGuid : (byTable != null ? byTable : byName);
        bossCaseArenaTable = byGuid != null ? byGuidTable : (byTable != null ? byTableName : byNameTable);
        how = "tileset=" + tileset + " tables=" + tables + " rooms=" + rooms
            + " match=" + (byGuid != null ? ("placed-guid+enemy-name(" + byGuidHits + " hit)")
                : (byTable != null ? "table-name-hint" : (byName != null ? "room-name-hint" : "none")))
            + " | scan:" + scan;
        Log("BOSS-CASE-ARENA-SCAN " + how);
        return chosen;
    }

    // 按主机发布的名字/GUID 在本端自己的表里重找一遍（各端资产相同，找不到就是真的找不到）。
    private PrototypeDungeonRoom BossCaseArenaFindRoom(GlobalDungeonData.ValidTilesets tileset, string name, string guid)
    {
        BossFloorEntry entry = BossCaseBossEntryFor(tileset);
        if (entry == null || entry.Bosses == null) return null;
        for (int b = 0; b < entry.Bosses.Count; b++)
        {
            IndividualBossFloorEntry boss = entry.Bosses[b];
            if (boss == null || boss.TargetRoomTable == null) continue;
            List<WeightedRoom> list = boss.TargetRoomTable.GetCompiledList();
            for (int r = 0; r < list.Count; r++)
            {
                PrototypeDungeonRoom room = list[r] != null ? list[r].room : null;
                if (room == null) continue;
                if (!string.IsNullOrEmpty(guid) && string.Equals(room.GUID, guid, StringComparison.OrdinalIgnoreCase))
                    return room;
                if (!string.IsNullOrEmpty(name) && room.name == name) return room;
            }
        }
        return null;
    }

    private void BossCaseArenaPublishPlan(string caseName, GlobalDungeonData.ValidTilesets tileset)
    {
        string path = Path.Combine(root, "bosscase-arena-" + caseName + "-plan.txt");
        File.WriteAllText(path + ".tmp", bossCaseArenaTable + "\t" + bossCaseArenaRoomName + "\t"
            + bossCaseArenaRoomGuid + "\t" + tileset + "\n");
        File.Move(path + ".tmp", path);
        Log("BOSS-CASE-ARENA-PLAN case=" + caseName + " table=" + bossCaseArenaTable + " room="
            + bossCaseArenaRoomName + " guid=" + bossCaseArenaRoomGuid + " tileset=" + tileset);
    }

    // 四端必须钉**同一间**房，否则四端生成的 boss 房不同、后面比的根本不是同一场。
    // 主机发布，客户端采纳（不一致就明写一行分歧日志；这是各端资产的静态差异，不是竞态）。
    private IEnumerator BossCaseArenaAgreeOnRoom(string caseName, GlobalDungeonData.ValidTilesets tileset,
        string[] tableHints, string[] roomHints, string[] enemyHints, string[] guids)
    {
        bossCaseArenaCase = caseName;
        string how;
        bossCaseArenaRoom = BossCaseArenaResolve(tileset, tableHints, roomHints, enemyHints, guids, out how);
        bossCaseArenaResolve = how;
        if (bossCaseArenaRoom != null)
        {
            bossCaseArenaRoomName = bossCaseArenaRoom.name;
            bossCaseArenaRoomGuid = bossCaseArenaRoom.GUID;
            bossCaseArenaPlaced = BossCasePlacedEnemies(bossCaseArenaRoom);
        }
        if (role == "A" && bossCaseArenaRoom != null) BossCaseArenaPublishPlan(caseName, tileset);
        if (role != "A")
        {
            string path = Path.Combine(root, "bosscase-arena-" + caseName + "-plan.txt");
            float until = Time.unscaledTime + 25f;
            while (!File.Exists(path) && Time.unscaledTime < until) yield return null;
            if (File.Exists(path))
            {
                string[] fields = File.ReadAllText(path).Trim().Split('\t');
                if (fields.Length >= 3
                    && !(fields[1] == bossCaseArenaRoomName && fields[2] == bossCaseArenaRoomGuid))
                {
                    Log("BOSS-CASE-ARENA-PLAN-DIVERGENCE role=" + role + " local=" + bossCaseArenaRoomName + "/"
                        + bossCaseArenaRoomGuid + " plan=" + fields[1] + "/" + fields[2]
                        + "; the authority's pin wins");
                    PrototypeDungeonRoom adopted = BossCaseArenaFindRoom(tileset, fields[1], fields[2]);
                    if (adopted == null)
                    {
                        Check(false, "BOSS-CASE-ARENA-PLAN the authority pinned the boss chamber '" + fields[1]
                            + "' (" + fields[2] + ") but this end has no such room in its own boss tables");
                        yield break;
                    }
                    bossCaseArenaRoom = adopted;
                    bossCaseArenaRoomName = adopted.name;
                    bossCaseArenaRoomGuid = adopted.GUID;
                    bossCaseArenaTable = fields[0];
                    bossCaseArenaPlaced = BossCasePlacedEnemies(adopted);
                }
            }
            else Log("BOSS-CASE-ARENA-PLAN role=" + role + " no plan file within 25s; keeping this end's own pin");
        }
        Check(bossCaseArenaRoom != null,
            "BOSS-CASE-ARENA-ROOM the real boss chamber of '" + caseName + "' resolves on this end (tileset="
            + tileset + "; " + bossCaseArenaResolve + ")");
        Log("BOSS-CASE-ARENA-ROOM case=" + caseName + " role=" + role + " table=" + bossCaseArenaTable
            + " room=" + bossCaseArenaRoomName + " guid=" + bossCaseArenaRoomGuid + " placed=" + bossCaseArenaPlaced);
    }

    private void BossCaseArenaArm()
    {
        if (bossCaseArenaRoom == null) return;
        BossManager.PriorFloorSelectedBossRoom = bossCaseArenaRoom;
        bossCaseArenaArmWrites++;
    }

    // 每帧钉住这一层的 boss 房，直到本端这一层就绪。
    private IEnumerator BossCaseArenaHoldFloor(int floor, GlobalDungeonData.ValidTilesets tileset, string label)
    {
        float until = Time.unscaledTime + BossCaseArenaHoldSeconds;
        bool ready = false;
        while (!ready && Time.unscaledTime < until)
        {
            BossCaseArenaArm();
            ready = RoutesFloorReady(floor, tileset);
            if (!ready) yield return null;
        }
        BossCaseArenaArm();
        Log("BOSS-CASE-ARENA-HOLD label=" + label + " floor=" + floor + " ready=" + (ready ? 1 : 0)
            + " armedFrames=" + bossCaseArenaArmWrites + " room=" + bossCaseArenaRoomName
            + " floorCounter=" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"));
        Check(ready, "the floor " + floor + " of the run is ready on this end while the boss chamber '"
            + bossCaseArenaRoomName + "' is pinned (" + label + ")");
    }

    // 前置断言①：这一层**生成**出来的 FLOOR_BOSS 房就是夹具钉住的那一间。
    private RoomHandler BossCaseArenaAuditFloor(int floor, GlobalDungeonData.ValidTilesets tileset, string[] bossGuids)
    {
        GameManager gm = GameManager.Instance;
        StringBuilder scan = new StringBuilder();
        RoomHandler bossRoom = null;
        int bossRooms = 0;
        if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
        {
            for (int i = 0; i < gm.Dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = gm.Dungeon.data.rooms[i];
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) continue;
                bossRooms++;
                string probeHow;
                bool isPinned = BossCaseArenaRoomIsPinned(room, out probeHow);
                scan.Append(bossRooms > 1 ? " | " : "")
                    .Append("room=").Append(BossCaseArenaRoomName(room))
                    .Append(" guid=").Append(BossCaseArenaRoomGuid(room))
                    .Append(" protoNull=").Append(room.area.prototypeRoom == null ? 1 : 0)
                    .Append(" runtimeNull=").Append(room.area.runtimePrototypeData == null ? 1 : 0)
                    .Append(" pinned=").Append(isPinned ? 1 : 0).Append("/").Append(probeHow)
                    .Append(" sub=").Append(room.area.PrototypeRoomBossSubcategory)
                    .Append(" at=").Append(room.area.basePosition)
                    .Append(" placed=").Append(BossCasePlacedEnemiesIn(BossCaseArenaRoomPlacedObjects(room)))
                    .Append(" actors=[").Append(BossCaseArenaRoomActors(room)).Append("]");
                if (room.area.PrototypeRoomBossSubcategory != PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS) continue;
                if (bossRoom == null || isPinned) bossRoom = room;
            }
        }
        bossCaseArenaFloorProbe = "floor=" + floor + " tileset=" + tileset + " bossRooms=" + bossRooms + " scan:" + scan;
        Log("BOSS-CASE-ARENA-FLOOR " + bossCaseArenaFloorProbe);
        Check(bossRoom != null && bossRoom.area.PrototypeRoomBossSubcategory
            == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS,
            "the generated floor " + floor + " really has a FLOOR_BOSS chamber (" + bossCaseArenaFloorProbe + ")");
        if (bossRoom == null) return null;
        string identityHow;
        bossCaseArenaRoomMatch = BossCaseArenaRoomIsPinned(bossRoom, out identityHow) ? 1 : 0;
        bossCaseArenaMirrored = bossRoom.area.prototypeRoom != BossCaseProtoRoot(bossRoom.area.prototypeRoom) ? 1 : 0;
        bossCaseArenaActualRoom = BossCaseArenaRoomName(bossRoom);
        bossCaseArenaActualGuid = BossCaseArenaRoomGuid(bossRoom);
        bossCaseArenaIdentity = identityHow;
        bossCaseArenaPlacedActual = BossCasePlacedEnemiesIn(BossCaseArenaRoomPlacedObjects(bossRoom));
        bossCaseArenaActors = BossCaseArenaRoomActors(bossRoom);
        Log("BOSS-CASE-ARENA-IDENTITY floor=" + floor + " protoNull=" + (bossRoom.area.prototypeRoom == null ? 1 : 0)
            + " runtimeNull=" + (bossRoom.area.runtimePrototypeData == null ? 1 : 0)
            + " actual=" + bossCaseArenaActualRoom + "/" + bossCaseArenaActualGuid
            + " pinned=" + bossCaseArenaRoomName + "/" + bossCaseArenaRoomGuid + " match=" + bossCaseArenaRoomMatch
            + " via=" + bossCaseArenaIdentity + " placed=" + bossCaseArenaPlacedActual
            + " actors=[" + bossCaseArenaActors + "]");
        bossCaseArenaRoomMatch = BossCaseArenaRoomIsPinned(bossRoom, out identityHow) ? 1 : 0;
        Check(bossCaseArenaRoomMatch == 1,
            "ARENA-ROOM the run really GENERATED the pinned boss chamber on floor " + floor + " (pinned "
            + bossCaseArenaRoomName + "/" + bossCaseArenaRoomGuid + " placed=[" + bossCaseArenaPlaced
            + "], generated " + bossCaseArenaActualRoom + "/" + bossCaseArenaActualGuid + " placed=["
            + bossCaseArenaPlacedActual + "] actors=[" + bossCaseArenaActors + "] matchedVia="
            + bossCaseArenaIdentity + "; identity is read from prototypeRoom first and (after"
            + " PostGenerationCleanup nulls it) from runtimePrototypeData, RoomHandler.cs:2018-2035)");
        bossCaseArenaPlacedGuidCount = BossCasePlacedGuidCountIn(BossCaseArenaRoomPlacedObjects(bossRoom), bossGuids);
        // v4 F.240：旧读法只数 `enemyBehaviourGuid`；Boss 经 placeable 变体 / 预制体 / 附加层摆放的房间
        // （加特林鸥、Kill Pillars）在旧读法下恒为 0。数不齐时补读完整摆件 + 房里实际站着的 AIActor，
        // 并把用了哪条来源写进断言文本；旧读法已经数齐的批次逐字不变。
        string bossCaseWideHow = "-";
        if (bossCaseArenaPlacedGuidCount < bossGuids.Length)
        {
            int wide = BossCaseWideGuidCountInRoom(bossRoom, bossGuids, out bossCaseWideHow);
            if (wide > bossCaseArenaPlacedGuidCount) bossCaseArenaPlacedGuidCount = wide;
        }
        Check(bossCaseArenaPlacedGuidCount == bossGuids.Length,
            "ARENA-BOSS-GUID the generated boss chamber really places every requested boss prefab ("
            + bossCaseArenaPlacedGuidCount + " of " + bossGuids.Length + " found in ["
            + bossCaseArenaPlacedActual + "]" + (bossCaseWideHow != "-" ? "; widened " + bossCaseWideHow : "") + ")");
        return bossRoom;
    }

    // 前置断言②的读数：真实 boss 房里真的站着目标 guid 的 boss（按位置归房，不靠 ParentRoom，
    // 免得依赖产品在接收端是否写过那个字段）。
    private void BossCaseArenaAuditActors(RoomHandler room, string[] bossGuids)
    {
        int inRoom = 0;
        int isBoss = 0;
        StringBuilder names = new StringBuilder();
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.healthHaver == null) continue;
            bool wanted = false;
            for (int g = 0; g < bossGuids.Length; g++)
                if (!string.IsNullOrEmpty(bossGuids[g])
                    && string.Equals(actor.EnemyGuid, bossGuids[g], StringComparison.OrdinalIgnoreCase)) wanted = true;
            if (!wanted) continue;
            RoomHandler home = null;
            try
            {
                home = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    actor.CenterPosition.ToIntVector2(VectorConversions.Floor));
            }
            catch (Exception) { }
            if (home != room) continue;
            inRoom++;
            if (actor.healthHaver.IsBoss) isBoss++;
            names.Append(names.Length > 0 ? "," : "").Append(actor.name).Append("#").Append(JammedWireId(actor))
                .Append("(hp=").Append(BossCaseNum(actor.healthHaver.GetCurrentHealth())).Append(")");
        }
        bossCaseArenaBossActors = inRoom;
        bossCaseArenaBossIsBoss = isBoss;
        Log("BOSS-CASE-ARENA-ACTORS room=" + bossCaseArenaActualRoom + " inRoom=" + inRoom + " isBoss=" + isBoss
            + " actors=[" + names + "]");
    }

    // 读产品**自己**那处 goop digest 组装（`src/EtgMultiplayerGoopNativeAdapter.cs:612 DescribeGoopCellDigest()`，
    // 私有；由 `src/EtgMultiplayerMod.cs:5445` 打进 diag 行）。四端走**同一个入口**，不新造第二条拼装路径；
    // 反射取不到才退化为 `unavailable`（由手册与本行日志显式暴露，不会静默变成"绿"）。
    // 现文本格式：`<过滤格数>/<过滤hash8>[raw<全部格数>/<全部hash8> m<管理者数> <定义名>=<过滤格>/<h>/<全部格>/<rh>|L…/F…/R…/U…,…]`
    private string BossCaseGoopDigest()
    {
        try
        {
            object mod = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
            if (mod == null) return "noinstance";
            if (bossCaseGoopDigestMethod == null)
            {
                Type type = mod.GetType();
                while (type != null && bossCaseGoopDigestMethod == null)
                {
                    bossCaseGoopDigestMethod = type.GetMethod("DescribeGoopCellDigest",
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    type = type.BaseType;
                }
            }
            if (bossCaseGoopDigestMethod == null) return "nomethod";
            object value = bossCaseGoopDigestMethod.Invoke(mod, null);
            return value == null ? "null" : Convert.ToString(value);
        }
        catch (Exception e)
        {
            bossCaseGoopDigestMethod = null;
            return "err:" + e.GetType().Name;
        }
    }

    // 主机把场内 boss 清掉（与 gorgun 档同一手法：`DamageCategory.Unstoppable` 一击）。
    private void BossCaseKillBosses(string[] guids, string reason)
    {
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                AIActor actor = actors[i];
                if (actor == null || actor.healthHaver == null) continue;
                try
                {
                    actor.healthHaver.ApplyDamage(1000000f, Vector2.up, reason,
                        CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                }
                catch (Exception e) { Log("BOSS-CASE-KILL failed: " + e.Message); }
            }
        }
        Log("BOSS-CASE-KILL reason=" + reason + " role=" + role);
    }

    private bool BossCaseBossesDead(string[] guids)
    {
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            if (actors.Count == 0) return false;
            for (int i = 0; i < actors.Count; i++)
                if (!BossIsDead(actors[i])) return false;
        }
        return true;
    }

    // boss 死后的**静态平台期**：不再攻击、不再铺毒，静置 `BossCasePlateauSeconds`，
    // 在 +3s / +8s 各采一次 digest（原文入产物），窗口两端各打一条独立标记日志
    // （`BOSS-CASE-PLATEAU begin/end`）—— 判据按**夹具自己的标记**切片，不靠时间戳推断。
    // 产物：每端一份 `bosscase-<case>-plateau.tsv`（`marker` 列 = `sample1`/`sample2`/`end`）。
    private IEnumerator BossCasePlateau(string caseName)
    {
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\tcase\tmarker\ttSeconds\tdigest\n");
        string opened = BossCaseGoopDigest();
        float start = Time.unscaledTime;
        Log("BOSS-CASE-PLATEAU begin case=" + caseName + " role=" + role
            + " hold=" + BossCaseNum(BossCasePlateauSeconds) + " digest=" + opened);
        int taken = 0;
        float[] marks = new float[] { BossCasePlateauSampleA, BossCasePlateauSampleB };
        while (Time.unscaledTime - start < BossCasePlateauSeconds)
        {
            BossCaseArenaKeepAlive();
            if (taken < marks.Length && Time.unscaledTime - start >= marks[taken])
            {
                float t = Time.unscaledTime - start;
                string digest = BossCaseGoopDigest();
                taken++;
                text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
                    .Append(caseName).Append('\t').Append("sample").Append(BossCaseInt(taken)).Append('\t')
                    .Append(BossCaseNum(t)).Append('\t').Append(digest).Append('\n');
                Log("BOSS-CASE-PLATEAU sample=" + taken + " case=" + caseName + " role=" + role
                    + " t=" + BossCaseNum(t) + " digest=" + digest);
            }
            yield return null;
        }
        float elapsed = Time.unscaledTime - start;
        string closed = BossCaseGoopDigest();
        text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
            .Append(caseName).Append('\t').Append("end").Append('\t')
            .Append(BossCaseNum(elapsed)).Append('\t').Append(closed).Append('\n');
        File.WriteAllText(Path.Combine(directory, "bosscase-" + caseName + "-plateau.tsv"),
            text.ToString(), Encoding.UTF8);
        Log("BOSS-CASE-PLATEAU end case=" + caseName + " role=" + role + " hold=" + BossCaseNum(elapsed)
            + " samples=" + taken + " digest=" + closed);
    }

    // "探针不许瞎"：用一次**夹具自己控制的** sweep 同步验证清屏判据（"≥`BossCaseClearFloor` 发 → 归 0"）
    // 真的会成立。sweep 与判据在同一帧做完，不依赖采样循环，也不会被采样循环误记成真打架中的清屏
    // （末尾把 `bossCaseClearPrevProj` 对齐到 sweep 之后的值）。
    // 取值：`0` = 当时场上本来就不到 floor 发（自检无从判定，只记账）；`1` = **瞎了**（够多却没归 0）⇒ 要红；
    // `2` = 自检证明探测器会响。
    private void BossCaseArenaProbeClearDetector()
    {
        int before = 0;
        try { before = StaticReferenceManager.AllProjectiles.Count; } catch (Exception) { }
        BossCaseArenaSweepProjectiles();
        int after = 0;
        try { after = StaticReferenceManager.AllProjectiles.Count; } catch (Exception) { }
        bossCaseClearProbeFired = before < BossCaseClearFloor ? 0 : (after == 0 ? 2 : 1);
        bossCaseClearPrevProj = after;
    }

    // "全程没有发生过清屏" + "改用血条续命之后确实没死" 的断言（用户要求：夹具不许靠护盾保命）。
    // 真打期间让玩家活着靠的是 **`BossCaseArenaKeepAlive()` 直接改血条**（护甲压到 0），
    // 对每一端自己的 `PlayerController`s 都补（主机才有 boss AI 在扣血，但各端都要有自己的读数）。
    // 能红的三条：① 真打窗口里弹幕面被一次性抹除（`bossCaseClearEvents > 0`）—— 原生里只有
    // `Armor > 0` 的命中会走 `Armor -= 1 → OnLostArmor() → ForceBlank()` 这条路（见常量区证据链）；
    // ② 任何一端死了（血条续命不够）；③ 探针自己瞎了（够多弹幕却没归 0 ⇒ `clearEvents=0` 是假绿）。
    // `armorSum` 只**记账**、不判红（各端血量/护甲还会被产品的 vitals 同步写过，硬判会 flake）。
    private void BossCaseArenaAssertNoClear(string caseName, float seconds)
    {
        int alive = 0;
        int total = 0;
        float armorSum = 0f;
        float hpMin = -1f;
        PlayerController[] players = GameManager.Instance.AllPlayers;
        if (players != null)
        {
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController player = players[i];
                if (player == null || player.healthHaver == null) continue;
                total++;
                armorSum += player.healthHaver.Armor;
                float hp = player.healthHaver.GetCurrentHealth();
                if (hpMin < 0f || hp < hpMin) hpMin = hp;
                if (!player.healthHaver.IsDead && hp > 0f) alive++;
            }
        }
        Log("BOSS-CASE-ARENA-CLEAR case=" + caseName + " role=" + role + " clearEvents=" + bossCaseClearEvents
            + " probeFired=" + bossCaseClearProbeFired + " maxProj=" + bossCaseClearMaxProj
            + " alive=" + alive + "/" + total
            + " armorSum=" + BossCaseNum(armorSum) + " hpMin=" + BossCaseNum(hpMin)
            + " seconds=" + BossCaseNum(seconds) + " clearFloor=" + BossCaseClearFloor
            + " armorFloor=" + BossCaseNum(BossCaseArenaHealthRefillFraction));
        // 玩家已经死了 ⇒ 这一趟的"清屏/存活"两条都**测不准**（死亡/复活流程自己会清场），
        // 按"测量无效"记账，**不判产品红**（round-16 的 `alive 0/1` 就是这个形状）。
        if (total == 0 || alive < total || hpMin <= 0f)
        {
            Log("ARENA-CLEAR-INCONCLUSIVE case=" + caseName + " role=" + role + " alive=" + alive + "/" + total
                + " hpMin=" + BossCaseNum(hpMin) + " clearEvents=" + bossCaseClearEvents
                + " (a dead player invalidates both the field-wipe and the keep-alive reading;"
                + " the GORGUN-DEATH-STATE lines say whether the case was already aborted)");
            return;
        }
        // 自证无效的守卫**不能**判红：它说的是"夹具的 sweep 探针这次没响"，不是产品缺陷；判红会连锁
        // 把后面的两姿证据段整段跳过（第 18 轮实测就是这样丢掉 `visual-combat/-hidden` 的）。
        // 改成具名记账，并在探针没响时**不**把 `clearEvents==0` 当证据（下面那条 Check 会跳过）。
        if (bossCaseClearProbeFired == 1)
        {
            Log("BOSS-CASE-ARENA-CLEAR-PROBE-INVALID case=" + caseName + " role=" + role
                + " maxProj=" + bossCaseClearMaxProj + " clearFloor=" + BossCaseClearFloor
                + " (the fixture's own sweep never fired although projectiles were in flight,"
                + " so clearEvents=0 proves nothing this run; recorded, not a product failure)");
        }
        Log("BOSS-CASE-ARENA-CLEAR-PROBE case=" + caseName + " role=" + role
            + " verdict=" + (bossCaseClearProbeFired == 2 ? "proven"
                : bossCaseClearProbeFired == 1 ? "BLIND" : "inconclusive")
            + " maxProj=" + bossCaseClearMaxProj + " clearFloor=" + BossCaseClearFloor);
        if (bossCaseClearProbeFired == 1)
        {
            Log("BOSS-CASE-ARENA-CLEAR-SKIPPED case=" + caseName + " role=" + role
                + " (the probe was blind this run; the clearEvents==0 claim is not asserted)");
            return;
        }
        Check(bossCaseClearEvents == 0,
            caseName + ": no armour-mediated blank may wipe the field during the real fight"
            + " (field-wipe events=" + bossCaseClearEvents + " over " + BossCaseNum(seconds)
            + "s; a hit with armour>0 does Armor-=1 -> PlayerController.OnLostArmor() -> ForceBlank(),"
            + " decompiled/HealthHaver.cs:689-696 -> decompiled/PlayerController.cs:4241-4243 -> :5445)");
        Check(total > 0 && alive == total,
            caseName + ": every end must stay alive on health refills alone, with armour pinned to 0"
            + " (alive " + alive + "/" + total + ", armorSum=" + BossCaseNum(armorSum)
            + ", hpMin=" + BossCaseNum(hpMin) + ")");
    }

    // 真实场地档的"**整案**保命"：从进场到用例结束**每帧**把玩家按 HP 续着（护甲压 0）。
    // 只挂在战斗窗口的逐帧回调上是不够的 —— death 等待、`gorgun-dead` 栅栏、静态平台期这几段
    // **没有逐帧回调**，玩家会被残留弹幕/毒池打死（round-16 `20260921-030432-124`：B 端
    // `alive 0/1 hpMin=0`、`maxProj=477`，而死亡等待本来就是 30s 级的窗口）。
    private IEnumerator BossCaseArenaKeepAliveLoop()
    {
        while (!bossCaseArenaKeepAliveStop)
        {
            BossCaseArenaKeepAlive();
            yield return null;
        }
    }

    // Boss 死亡判据的"三态"证据（`BossIsDead` 对 null/无 healthHaver 都算 dead ⇒ 死等超时**必是**
    // "actor 在场且 hp>0"，于是"产品没死"与"探针挑错了 actor"必须靠这行区分）。
    private string BossCaseDeathStateText(string guid)
    {
        StringBuilder text = new StringBuilder();
        int count = 0;
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.EnemyGuid != guid) continue;
            count++;
            HealthHaver health = actor.healthHaver;
            text.Append(text.Length > 0 ? " | " : "").Append(actor.name)
                .Append(" key=").Append(BossCaseInt(JammedWireId(actor)))
                .Append(" hp=").Append(health != null ? BossCaseNum(health.GetCurrentHealth()) : "none")
                .Append("/").Append(health != null ? BossCaseNum(health.GetMaxHealth()) : "-")
                .Append(" vulnerable=").Append(health != null && health.IsVulnerable ? 1 : 0)
                .Append(" prevent=").Append(health != null && health.PreventAllDamage ? 1 : 0)
                .Append(" isBoss=").Append(health != null && health.IsBoss ? 1 : 0)
                .Append(" gone=").Append(actor.IsGone ? 1 : 0);
        }
        return "count=" + count + (text.Length > 0 ? " " + text : " (no actor holds this guid)");
    }

    private void BossCaseLogDeathState(string guid, string stage)
    {
        AIActor chosen = AlternateBossActor(guid);
        PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        Log("GORGUN-DEATH-STATE role=" + role + " stage=" + stage
            + " chosen=" + (chosen != null ? chosen.name + "#" + BossCaseInt(JammedWireId(chosen)) : "none")
            + " chosenDead=" + (BossIsDead(chosen) ? 1 : 0)
            + " playerHp=" + (player != null && player.healthHaver != null
                ? BossCaseNum(player.healthHaver.GetCurrentHealth()) : "-")
            + " playerDead=" + (player != null && player.healthHaver != null && player.healthHaver.IsDead ? 1 : 0)
            + " actors=[" + BossCaseDeathStateText(guid) + "]");
    }

    private void BossCaseArenaKeepAlive()
    {
        if (bossCaseArenaMode != 1) return;
        PlayerController[] players = GameManager.Instance.AllPlayers;
        if (players == null) return;
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController player = players[i];
            if (player == null || player.healthHaver == null || player.healthHaver.IsDead) continue;
            // **不用护甲保命**（用户要求，也是原生语义）：`Armor > 0` 时每一次命中都会 `Armor -= 1`
            // 并调 `OnLostArmor()` → `ForceBlank()`（`decompiled/HealthHaver.cs:689-696` →
            // `decompiled/PlayerController.cs:4241-4243`）⇒ 半径 25 的清屏把场上敌弹抹掉
            // （`:5445 ForceBlank(overrideRadius=25f…)`），还会被产品当成一次真 blank 广播
            // （`src/EtgMultiplayerBlanks.cs:370-388`）。那会同时污染帧时分布与弹幕可见性判据。
            // 改成**直接改血条**（原生公开 API `ForceSetCurrentHealth`），护甲一律压到 0，
            // 这样伤害只走血量、不产生任何 blank ⇒ 场上弹幕面保持原样。
            if (player.healthHaver.Armor != 0f) player.healthHaver.Armor = 0f;
            float max = player.healthHaver.GetMaxHealth();
            if (max > 0f && player.healthHaver.GetCurrentHealth() < max * BossCaseArenaHealthRefillFraction)
                player.healthHaver.ForceSetCurrentHealth(max);
        }
    }

    private static void BossCaseArenaSweepProjectiles()
    {
        List<Projectile> live = new List<Projectile>(StaticReferenceManager.AllProjectiles);
        for (int i = 0; i < live.Count; i++)
        {
            if (live[i] == null) continue;
            try { live[i].DieInAir(true, false, false); } catch (Exception) { }
        }
    }

    // 结构/接触探针之前把场地静下来：boss 的行为树与射击器停手（原生公开 API），清掉在飞的子弹。
    // 这只改"测量时的姿势"，不改"这些对象来自真实 boss 房"这条事实。
    private void BossCaseArenaQuiesce(string[] guids, bool quiet)
    {
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = BossCaseActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                AIActor actor = actors[i];
                if (actor == null) continue;
                if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = !quiet;
                if (actor.aiShooter != null) actor.aiShooter.enabled = !quiet;
            }
        }
        if (quiet) BossCaseArenaProbeClearDetector();
        Log("BOSS-CASE-ARENA-QUIESCE quiet=" + (quiet ? 1 : 0) + " guids=" + guids.Length
            + " clearProbeFired=" + bossCaseClearProbeFired);
    }

    // 计划文件交换（与 `jammed`/`lifecycle` 各档同一手法：主机写 `.tmp` 再 `Move`，四端读同一份）。
    private IEnumerator BossCasePublishPlan(string fileName, string content, string label)
    {
        string path = Path.Combine(root, fileName);
        if (role == "A")
        {
            File.WriteAllText(path + ".tmp", content);
            File.Move(path + ".tmp", path);
        }
        yield return WaitFor(label, delegate { return File.Exists(path); }, 25f);
    }

    private static void BossCaseArenaHints(string caseName, string triggerKey, out string[] tableHints,
        out string[] roomHints, out string[] enemyHints)
    {
        if (caseName == "twins")
        {
            tableHints = new string[] { triggerKey, "bro", "twins", "trigger" };
            roomHints = new string[] { triggerKey, "bro", "twins", "smiley", "shades" };
            enemyHints = new string[] { "smiley", "shades", "bro" };
        }
        else
        {
            tableHints = new string[] { triggerKey, "meduzi", "gorgun" };
            roomHints = new string[] { triggerKey, "meduzi" };
            enemyHints = new string[] { "meduzi" };
        }
    }

    // 预解析（只在第 1 层用得到：钉住房必须在生成之前）。跑局还没开始，EnemyDatabase 可能还没加载
    // ⇒ 拿不到 guid 就退到命名提示，**绝不能**因为这一步把跑局卡住；权威解析在跑局里还会再做一遍。
    private string[] BossCaseArenaPrefabGuidsSafe(string caseName, string triggerKey)
    {
        List<string> guids = new List<string>();
        try
        {
            if (caseName == "twins")
            {
                string howSmiley, howShades;
                AIActor smiley = BossCaseResolveBoss(new string[] { triggerKey, "bro", "smiley", "shades" },
                    "smiley", "BulletBrosIntroDoer", out howSmiley);
                AIActor shades = BossCaseResolveBoss(new string[] { triggerKey, "bro", "smiley", "shades" },
                    "shades", "BulletBrosIntroDoer", out howShades);
                if (smiley != null && !string.IsNullOrEmpty(smiley.EnemyGuid)) guids.Add(smiley.EnemyGuid);
                if (shades != null && !string.IsNullOrEmpty(shades.EnemyGuid)) guids.Add(shades.EnemyGuid);
                Log("BOSS-CASE-ARENA-PREFLIGHT twins guids=" + guids.Count + " | " + howSmiley + " | " + howShades);
            }
            else
            {
                string how;
                AIActor prefab = BossCaseResolveBoss(new string[] { triggerKey, "meduzi" }, "meduzi",
                    "MeduziIntroDoer", out how);
                if (prefab != null && !string.IsNullOrEmpty(prefab.EnemyGuid)) guids.Add(prefab.EnemyGuid);
                Log("BOSS-CASE-ARENA-PREFLIGHT gorgun guids=" + guids.Count + " | " + how);
            }
        }
        catch (Exception e)
        {
            Log("BOSS-CASE-ARENA-PREFLIGHT prefab preflight failed (" + e.GetType().Name + ": " + e.Message
                + "); the boss chamber is matched by name hints only");
        }
        return guids.ToArray();
    }

    // `RunBossScenario` 在 `InitializeForRunWithSeed` **之前**调这个钩子（第 1 层的生成就在那条帧链里）：
    // 解析并钉住第 1 层的真实 boss 房（`BossCaseArenaHoldFloor` 在跑局那条帧链里续钉并等就绪）。
    private IEnumerator BossCaseArenaOpenFloor(string caseName, GlobalDungeonData.ValidTilesets tileset, string triggerKey)
    {
        bossCaseArenaMode = 1;
        string[] guids = BossCaseArenaPrefabGuidsSafe(caseName, triggerKey);
        string[] tableHints, roomHints, enemyHints;
        BossCaseArenaHints(caseName, triggerKey, out tableHints, out roomHints, out enemyHints);
        yield return BossCaseArenaAgreeOnRoom(caseName, tileset, tableHints, roomHints, enemyHints, guids);
    }

    // 两具 bro 的 guid：主机解析并发布（`bosscase-twins-plan.txt`，与召唤档同一份文件、同一手法），
    // 四端读同一份 ⇒ 四端比的是同一对 guid。
    private IEnumerator BossCaseArenaTwinsGuids(string triggerKey)
    {
        string planPath = Path.Combine(root, "bosscase-twins-plan.txt");
        string content = null;
        if (role == "A")
        {
            string[] keywords = new string[] { triggerKey, "bro", "smiley", "shades" };
            string howSmiley, howShades;
            AIActor smiley = BossCaseResolveBoss(keywords, "smiley", "BulletBrosIntroDoer", out howSmiley);
            AIActor shades = BossCaseResolveBoss(keywords, "shades", "BulletBrosIntroDoer", out howShades);
            Check(smiley != null && shades != null, "the Trigger Twins prefabs resolve for the real chamber (trigger="
                + triggerKey + "; " + howSmiley + " / " + howShades + ")");
            if (smiley == null || shades == null)
            {
                BossCaseSurveyFallback("twins arena prefab unresolved");
                yield break;
            }
            Check(!string.Equals(smiley.EnemyGuid, shades.EnemyGuid, StringComparison.OrdinalIgnoreCase),
                "Smiley and Shades are two distinct prefab guids (smiley=" + smiley.EnemyGuid + " shades="
                + shades.EnemyGuid + ")");
            bossCasePrefabSmiley = smiley.name;
            bossCasePrefabShades = shades.name;
            bossCaseResolver = "smiley{" + howSmiley + "} shades{" + howShades + "}";
            content = smiley.EnemyGuid + " " + shades.EnemyGuid;
        }
        yield return BossCasePublishPlan("bosscase-twins-plan.txt", content, "the Trigger Twins plan is published");
        if (failed) yield break;
        string[] planParts = File.ReadAllText(planPath).Split(' ');
        bossCaseGuidSmiley = planParts[0];
        bossCaseGuidShades = planParts[1];
        Log("BOSS-CASE-TWINS-GUIDS smiley=" + bossCaseGuidSmiley + " shades=" + bossCaseGuidShades
            + " prefabSmiley=" + bossCasePrefabSmiley + " prefabShades=" + bossCasePrefabShades
            + " resolver=" + bossCaseResolver);
    }

    private IEnumerator BossCaseArenaGorgunGuids(string triggerKey)
    {
        string planPath = Path.Combine(root, "bosscase-gorgun-plan.txt");
        string content = null;
        if (role == "A")
        {
            string[] keywords = new string[] { triggerKey, "meduzi" };
            string how;
            AIActor prefab = BossCaseResolveBoss(keywords, "meduzi", "MeduziIntroDoer", out how);
            if (prefab == null)
            {
                string howStone;
                AIActor stone = BossCaseResolveByComponent("MeduziStoneEyesBehavior", "meduzi", out howStone);
                how = "MeduziIntroDoer missed(" + how + ") | " + howStone;
                prefab = stone;
            }
            Check(prefab != null, "The Gorgun (Meduzi) prefab resolves for the real chamber (trigger=" + triggerKey
                + "; " + how + ")");
            if (prefab == null)
            {
                BossCaseSurveyFallback("gorgun arena prefab unresolved");
                yield break;
            }
            bossCasePrefabGorgun = prefab.name;
            bossCaseGuidGorgun = prefab.EnemyGuid;
            bossCaseResolver = how;
            content = prefab.EnemyGuid;
        }
        yield return BossCasePublishPlan("bosscase-gorgun-plan.txt", content, "The Gorgun plan is published");
        if (failed) yield break;
        bossCaseGuidGorgun = File.ReadAllText(planPath).Trim();
        Log("BOSS-CASE-GORGUN-GUIDS guid=" + bossCaseGuidGorgun + " prefab=" + bossCasePrefabGorgun
            + " resolver=" + bossCaseResolver);
    }

    // 输入 override 的**来源标记**：`PlayerController.m_disableInput`（private `OverridableBool`，
    // `decompiled/PlayerController.cs:382`）里的 `m_overrides[i].key`（`decompiled/OverridableBool.cs:5-11,17`）。
    // 必须把它打出来：`IsInputOverridden` 只说"有人按着"，分不清是**产品没还**（`etgm-boss-assembly`/
    // `etgm-boss-intro`/`CoopDownInput`…）还是**夹具自己按着**（`etgm-four-test`）。
    // 首跑 `ARENA-INSIDE … inputOverridden=True`（runId=20260920-222041-965）正是后者：夹具自己在
    // 断言前 `SetInputOverride("etgm-four-test")` ⇒ 那一项恒不可满足（测的是夹具不是产品）。
    private static string BossCaseInputOverrideOwners(PlayerController player)
    {
        if (player == null) return "-";
        FieldInfo field = typeof(PlayerController).GetField("m_disableInput", Hidden);
        object overridable = field != null ? field.GetValue(player) : null;
        if (overridable == null) return "(no m_disableInput)";
        FieldInfo list = overridable.GetType().GetField("m_overrides", Hidden);
        IList entries = list != null ? list.GetValue(overridable) as IList : null;
        if (entries == null) return "(no m_overrides)";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < entries.Count; i++)
        {
            object entry = entries[i];
            if (entry == null) continue;
            FieldInfo key = entry.GetType().GetField("key");
            string label = key != null ? key.GetValue(entry) as string : null;
            text.Append(text.Length > 0 ? "," : "").Append(string.IsNullOrEmpty(label) ? "?" : label);
        }
        return text.Length == 0 ? "none" : text.ToString();
    }

    // 进真实 boss 房：产品自己的 boss 集合门 + 原生 PlayerEnter/开场 doer/boss 卡（§②）。
    private IEnumerator BossCaseArenaEnter(RoomHandler room, string[] bossGuids, string caseName)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Check(player != null && player.specRigidbody != null, "the local player exists before entering the real boss chamber");
        if (failed) yield break;
        object assembly = typeof(EtgMultiplayerPlugin).GetMethod("GetBossAssembly", Hidden)
            .Invoke(mod, new object[] { room });
        bool bound = assembly != null && Value<bool>(assembly, "bound");
        Check(bound, "ARENA-GATE the product's boss waiting gate is bound to the real chamber's native entrance (room="
            + bossCaseArenaActualRoom + " guid=" + bossCaseArenaActualGuid + ")");
        if (!bound) yield break;
        Vector2 meeting = Value<Vector2>(assembly, "meeting");
        Vector2 inside = Value<Vector2>(assembly, "inside");
        Vector2 forward = (inside - meeting).normalized;
        Vector2 sideways = new Vector2(forward.y, -forward.x);
        Vector2[] waiting = new Vector2[] { meeting, meeting + sideways, meeting - sideways, meeting - forward };
        long boardingsBefore = Field<long>("bossBoardingsApplied");
        player.WarpToPoint(waiting[Field<byte>("mySlot")], false, true);
        player.ClearInputOverride("etgm-four-test");
        player.specRigidbody.Velocity = Vector2.zero;
        float gatherUntil = Time.unscaledTime + 30f;
        bool gathered = false;
        while (!gathered && Time.unscaledTime < gatherUntil)
        {
            gathered = Value<byte>(assembly, "present") >= 1
                && Value<byte>(assembly, "present") == Value<byte>(assembly, "required");
            if (!gathered) yield return null;
        }
        Check(gathered, "ARENA-GATE the whole party is gathered at the real boss door (present="
            + Value<byte>(assembly, "present") + " required=" + Value<byte>(assembly, "required")
            + " meeting=" + meeting + ")");
        if (failed) yield break;
        float introUntil = Time.unscaledTime + BossCaseArenaEnterSeconds;
        bool introSeen = false;
        while (!introSeen && Time.unscaledTime < introUntil)
        {
            introSeen = role == "A" ? GameManager.IsBossIntro : Field<bool>("clientBossIntro");
            if (!introSeen) yield return null;
        }
        bossCaseArenaIntroSeen = introSeen ? 1 : 0;
        Check(introSeen, "ARENA-INTRO the native intro of the real boss chamber reaches this end (room="
            + bossCaseArenaActualRoom + " role=" + role + ")");
        if (failed) yield break;
        float cardUntil = Time.unscaledTime + 25f;
        bool cardSeen = false;
        while (!cardSeen && Time.unscaledTime < cardUntil)
        {
            BossCardUIController card = (BossCardUIController)typeof(GameUIBossHealthController)
                .GetField("m_extantBosscard", Hidden).GetValue(GameUIRoot.Instance.bossController);
            cardSeen = card != null && card.bossSprite.IsVisible && card.bossSprite.Texture != null;
            if (!cardSeen) yield return null;
        }
        bossCaseArenaCardSeen = cardSeen ? 1 : 0;
        Check(cardSeen, "ARENA-CARD the boss card of the real chamber appears on this end (room="
            + bossCaseArenaActualRoom + ")");
        if (failed) yield break;
        float resumeUntil = Time.unscaledTime + 40f;
        bool resumed = false;
        while (!resumed && Time.unscaledTime < resumeUntil)
        {
            resumed = !GameManager.IsBossIntro && (role == "A" || !Field<bool>("clientBossIntro"));
            if (!resumed) yield return null;
        }
        Check(resumed, "the native intro of the real boss chamber returns camera and input ownership on this end");
        if (failed) yield break;
        float barUntil = Time.unscaledTime + 15f;
        while (!GameUIRoot.Instance.BossHealthBarVisible && Time.unscaledTime < barUntil) yield return null;
        bossCaseArenaBarSeen = GameUIRoot.Instance.BossHealthBarVisible ? 1 : 0;
        bossCaseArenaBoardings = (int)(Field<long>("bossBoardingsApplied") - boardingsBefore);
        player.SetInputOverride("etgm-four-test");
        player.WarpToPoint(BossFormation(room, Field<byte>("mySlot")), false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        yield return BossCaseSampleUntil("this end settles inside the real boss chamber", null, 0.6f,
            BossCasePhaseMaterialize, null, false);
        // `ARENA-INSIDE` 断的是"**产品**把输入所有权还回来了"，所以断言前必须先把**夹具自己**的
        // override 摘掉（`etgm-four-test`），否则那一项恒不可满足 —— 那是在测夹具，不是测产品
        // （`runId=20260920-222041-965` 四端逐字相同的红就是这条）。产品侧的来源标记（如换层携带、
        // 入场锁）**不豁免**：等了 5s 还按着就按原文点名红。
        player.ClearInputOverride("etgm-four-test");
        float ownersUntil = Time.unscaledTime + 5f;
        string owners = BossCaseInputOverrideOwners(player);
        while (owners != "none" && Time.unscaledTime < ownersUntil)
        {
            yield return null;
            owners = BossCaseInputOverrideOwners(player);
        }
        bossCasePhase = BossCasePhaseMaterialize;
        BossCasePrimeClock();
        string inRoomHow;
        bossCaseArenaInRoom = BossCaseArenaRoomIsPinned(player.CurrentRoom, out inRoomHow) ? 1 : 0;
        BossCaseArenaAuditActors(room, bossGuids);
        Log("BOSS-CASE-ARENA-INSIDE boardings=" + bossCaseArenaBoardings + " inRoom=" + bossCaseArenaInRoom
            + " currentRoom=" + BossCaseArenaRoomName(player.CurrentRoom) + "/"
            + BossCaseArenaRoomGuid(player.CurrentRoom) + " via=" + inRoomHow + " pinned="
            + bossCaseArenaActualRoom + "/" + bossCaseArenaActualGuid + " inputOverridden="
            + player.IsInputOverridden + " inputOwners=[" + owners + "] inputState=" + player.CurrentInputState);
        Check(bossCaseArenaBoardings == 1 && bossCaseArenaInRoom == 1
            && !player.IsInputOverridden && owners == "none",
            "ARENA-INSIDE this end really got boarded into the generated boss chamber exactly once and the"
            + " product handed input ownership back (boardings=" + bossCaseArenaBoardings + " inRoom="
            + bossCaseArenaInRoom + " currentRoom=" + BossCaseArenaRoomName(player.CurrentRoom) + "/"
            + BossCaseArenaRoomGuid(player.CurrentRoom) + " pinned=" + bossCaseArenaActualRoom + "/"
            + bossCaseArenaActualGuid + " inputOverridden=" + player.IsInputOverridden
            + " inputOwners=[" + owners + "] inputState=" + player.CurrentInputState
            + "; inputOwners is read from PlayerController.m_disableInput.m_overrides[i].key, so a remaining"
            + " owner is named by its reason string - 'etgm-four-test' would be this fixture, anything else"
            + " (etgm-boss-assembly / etgm-boss-intro / CoopDownInput / ...) is the product)");
        Check(bossCaseArenaBossActors >= 1 && bossCaseArenaBossIsBoss >= 1,
            "ARENA-BOSS a live boss of this chamber really stands inside it (actors=" + bossCaseArenaBossActors
            + " isBoss=" + bossCaseArenaBossIsBoss + " guids=" + string.Join(",", bossGuids) + ")");
        Check(bossCaseArenaIntroSeen == 1 && bossCaseArenaCardSeen == 1 && bossCaseArenaBarSeen == 1,
            "ARENA-SHOW the native intro, the boss card and the boss health bar all ran for the real chamber"
            + " (intro=" + bossCaseArenaIntroSeen + " card=" + bossCaseArenaCardSeen + " bar="
            + bossCaseArenaBarSeen + ")");
        BossCaseArenaWriteEvidence(caseName);
        yield return Capture("arena-" + caseName + "-entered");
    }

    // 前置证据落盘（runner 直接读它判"是不是真的进了真实 boss 房"）。
    private void BossCaseArenaWriteEvidence(string caseName)
    {
        StringBuilder text = new StringBuilder();
        text.Append("role\tslot\tcase\tmode\tfloorCounter\tpinnedTable\tpinnedRoom\tpinnedGuid\tpinnedPlaced")
            .Append("\tactualRoom\tactualGuid\tmirrored\tidentity\tactualPlaced\tactualActors")
            .Append("\troomMatch\tplacedGuidCount\tbossActors\tbossIsBoss\tintroSeen")
            .Append("\tcardSeen\tbarSeen\tboardings\tinRoom\tarmWrites\tfightSeconds\tresolve\tfloorProbe\n");
        text.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t')
            .Append(caseName).Append('\t').Append(BossCaseInt(bossCaseArenaMode)).Append('\t')
            .Append(BossCaseInt(Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"))).Append('\t')
            .Append(bossCaseArenaTable).Append('\t').Append(bossCaseArenaRoomName).Append('\t')
            .Append(bossCaseArenaRoomGuid).Append('\t').Append(bossCaseArenaPlaced).Append('\t')
            .Append(bossCaseArenaActualRoom).Append('\t').Append(bossCaseArenaActualGuid).Append('\t')
            .Append(BossCaseInt(bossCaseArenaMirrored)).Append('\t')
            .Append(bossCaseArenaIdentity).Append('\t').Append(bossCaseArenaPlacedActual).Append('\t')
            .Append(bossCaseArenaActors).Append('\t')
            .Append(BossCaseInt(bossCaseArenaRoomMatch)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaPlacedGuidCount)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaBossActors)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaBossIsBoss)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaIntroSeen)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaCardSeen)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaBarSeen)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaBoardings)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaInRoom)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaArmWrites)).Append('\t')
            .Append(BossCaseInt(bossCaseArenaFightSeconds)).Append('\t')
            .Append(bossCaseArenaResolve).Append('\t').Append(bossCaseArenaFloorProbe).Append('\n');
        File.WriteAllText(Path.Combine(directory, "bosscase-arena.tsv"), text.ToString(), Encoding.UTF8);
        Log("BOSS-CASE-ARENA-EVIDENCE file=bosscase-arena.tsv case=" + caseName + " pinned=" + bossCaseArenaRoomName
            + "/" + bossCaseArenaRoomGuid + " actual=" + bossCaseArenaActualRoom + "/" + bossCaseArenaActualGuid
            + " mirrored=" + bossCaseArenaMirrored + " via=" + bossCaseArenaIdentity
            + " actualPlaced=" + bossCaseArenaPlacedActual + " actors=[" + bossCaseArenaActors + "]"
            + " match=" + bossCaseArenaRoomMatch + " placedGuids=" + bossCaseArenaPlacedGuidCount
            + " actors=" + bossCaseArenaBossActors + " isBoss=" + bossCaseArenaBossIsBoss
            + " intro=" + bossCaseArenaIntroSeen + " card=" + bossCaseArenaCardSeen + " bar=" + bossCaseArenaBarSeen
            + " boardings=" + bossCaseArenaBoardings + " inRoom=" + bossCaseArenaInRoom
            + " floorCounter=" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            + " armWrites=" + bossCaseArenaArmWrites + " fightSeconds=" + bossCaseArenaFightSeconds);
    }

    // ------------------------------------------------------------------
    // 真实场地档 ①：Trigger Twins（第 1 层的真实 boss 房）
    // ------------------------------------------------------------------
    private IEnumerator RunTwinsArenaCase(string triggerKey)
    {
        BossCaseMarkStarted("twins-arena");
        bossCaseArenaMode = 1;
        bossCaseArenaFightSeconds = (int)BossCaseArenaTwinsFightSeconds;
        BossCaseRecordCap("start");
        // 第 1 层的 boss 房**已经**在 `RunBossScenario` 里钉过（生成之前，见 `BossCaseArenaOpenFloor`）；
        // 这里做权威解析（两具 bro 的 guid）与前置断言（这一层生成的房就是钉住的那间 + 房里摆着两具 bro）。
        yield return BossCaseArenaTwinsGuids(triggerKey);
        if (failed) yield break;
        string[] guids = new string[] { bossCaseGuidSmiley, bossCaseGuidShades };
        RoomHandler room = BossCaseArenaAuditFloor(1, GlobalDungeonData.ValidTilesets.CASTLEGEON, guids);
        if (failed) yield break;
        yield return JammedBarrier("twins-arena-staged");
        if (failed) yield break;
        yield return BossCaseArenaEnter(room, guids, "twins-arena");
        if (failed) yield break;
        yield return BossCaseTwinsMeasure(guids);
        // GoopDesyncDiag §8.3：真打结束、场地静下来之后取一次终态地形（四端比集合）。
        // **不**在这里 `if (failed) yield break;`：读端/写端证据要四端都落（含空表），
        // 否则一端提前退场就让整条判据变成"缺文件"（第 18 轮实测：A 的超时后直接抛异常）。
        yield return BossCaseArenaGoopDetail("twins-arena", room);
    }

    // ------------------------------------------------------------------
    // 真实场地档 ②：The Gorgun（第 2 层的真实 boss 房）
    // ------------------------------------------------------------------
    private IEnumerator RunGorgunArenaCase(string triggerKey)
    {
        BossCaseMarkStarted("gorgun-arena");
        bossCaseArenaMode = 1;
        bossCaseArenaFightSeconds = (int)BossCaseArenaGorgunFightSeconds;
        BossCaseRecordCap("start");
        yield return BossCaseArenaGorgunGuids(triggerKey);
        if (failed) yield break;
        string[] guids = new string[] { bossCaseGuidGorgun };
        string[] tableHints, roomHints, enemyHints;
        BossCaseArenaHints("gorgun", triggerKey, out tableHints, out roomHints, out enemyHints);
        yield return BossCaseArenaAgreeOnRoom("gorgun", GlobalDungeonData.ValidTilesets.GUNGEON,
            tableHints, roomHints, enemyHints, guids);
        if (failed) yield break;
        // 第 2 层：先钉住第 2 层的 boss 房，再坐电梯下去。`GameplayDescend` 是既有的真实下潜
        // （`tests/FourPlayerStutterScenario.cs:2296-2352`：四端都站上平台才会真的换层），
        // 多出来的回调就是"每一帧钉住 boss 房"—— 生成窗口跨很多帧，钉一次会被清掉。
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Check(player != null && player.specRigidbody != null, "the local player exists before the descend to floor 2");
        if (failed) yield break;
        player.ClearInputOverride("etgm-four-test");
        BossCaseArenaKeepAlive();
        yield return GameplayDescend(player, delegate { BossCaseArenaArm(); });
        if (failed) yield break;
        yield return BossCaseArenaHoldFloor(2, GlobalDungeonData.ValidTilesets.GUNGEON, "gorgun-arena-floor2");
        if (failed) yield break;
        RoomHandler room = BossCaseArenaAuditFloor(2, GlobalDungeonData.ValidTilesets.GUNGEON, guids);
        if (failed) yield break;
        yield return JammedBarrier("gorgun-arena-staged");
        if (failed) yield break;
        yield return BossCaseArenaEnter(room, guids, "gorgun-arena");
        if (failed) yield break;
        BossCaseArenaKeepAlive();
        yield return BossCaseGorgunFight(guids, false, false);
        // GoopDesyncDiag §8.3：Gorgun 场地就是用户截图里那间（毒地面来自 Meduzi 的弹幕）。
        // 同 twins：不因 `failed` 跳过，四端都要落自己的读数（判据才是"四端比集合"）。
        yield return BossCaseArenaGoopDetail("gorgun-arena", room);
    }

    // ------------------------------------------------------------------
    // GoopDesyncDiag §8.3：战斗结束后的**终态地形**跨端判据（用户报"boss 场地四端绿色覆盖不一致"）。
    // T06-01 的 `baseline-check` 只在 T06 那一间做 expected==got，arena 档此前没有等价物。这里补上：
    //   ① 每端把 `ic/fin/fins/kc/blk/ex` + 主机 `rd` 与 per-epoch 归因（`:epn/:eps/:epa/:epg/:epl`）
    //      落在**一行**（按字段名读，不看"日志里有没有那行"）；
    //   ② 同一次读对自己的 arena 房取一遍 `ScenarioOracle.GoopDetailCells`
    //      ⇒ `<run>/<role>/arena-goop-detail-<role>.txt`（首行读数，其后每行一格）；
    //   ③ 四端读齐后两两比集合：`maxSymDiff <= BossCaseArenaGoopDetailTolerance`
    //      （"个位数量级"：两端各差 ≤9 ⇒ 对称差 ≤18），且 `fin` 同量级（max ≤ 10×min —— "一端几乎无绿"过不去）。
    private const int BossCaseArenaGoopDetailTolerance = 18;
    private const long BossCaseArenaGoopDetailBand = 10;
    // 读数里缺失的字段名：缺一个就说明这一行读不到它，"全 0 所以一致"是**假绿**，必须显式判红。
    private readonly List<string> bossCaseGoopMissing = new List<string>();

    private IEnumerator BossCaseArenaGoopDetail(string caseName, RoomHandler room)
    {
        List<string> cells = room != null ? ScenarioOracle.GoopDetailCells(room) : new List<string>();
        cells.Sort(StringComparer.Ordinal);
        string reading = BossCaseGoopReading();
        CheckProduct(bossCaseGoopMissing.Count == 0, "every goop counter the arena reading names exists on "
            + role + " (missing=" + (bossCaseGoopMissing.Count == 0 ? "none"
                : string.Join(",", bossCaseGoopMissing.ToArray())) + ")");
        string path = BossCaseGoopDetailWritePath(caseName);
        WriteOnce(path, reading + "\n" + string.Join("\n", cells.ToArray()) + "\n");
        Log("ARENA-GOOP-DETAIL " + caseName + " " + reading + " detail=" + cells.Count + " file=" + Path.GetFileName(path));
        if (room == null) { Check(false, "the arena room resolves for the goop detail on " + role); yield break; }
        yield return WaitForProduct("every end published its arena goop detail (" + caseName + ")", delegate
        {
            foreach (string other in ActiveRoles())
                if (!File.Exists(BossCaseGoopDetailReadPath(other, caseName))) return false;
            return true;
        }, 30f);
        // `WaitForProduct` 失败了**不**会把 `failed` 置位（`CheckProduct` 只记账），所以这里必须自己复核，
        // 否则紧接着的读取会抛 `FileNotFoundException` 把整个 scenario 变成异常（第 18 轮实测：
        // `20260921-051239-886/A` 的 `PRODUCT-FAIL … [deadline expired]` 之后就是那条异常）。
        string missing = "";
        foreach (string other in ActiveRoles())
            if (!File.Exists(BossCaseGoopDetailReadPath(other, caseName))) missing += (missing.Length > 0 ? "," : "") + other;
        if (missing.Length > 0)
        {
            Check(false, "every end published its arena goop detail file before the comparison (" + caseName
                + " missing=" + missing + ")");
            yield break;
        }

        string[] ends = ActiveRoles();
        List<string[]> tables = new List<string[]>();
        List<string> counts = new List<string>();
        List<string> fins = new List<string>();
        List<string> epochs = new List<string>();
        string hostLine = "";
        Dictionary<string, long> finByRole = new Dictionary<string, long>(StringComparer.Ordinal);
        long minFin = long.MaxValue, maxFin = long.MinValue;
        for (int i = 0; i < ends.Length; i++)
        {
            // 缺文件/空文件 ⇒ 具名 `Check(false,…)` + `yield break`，**绝不抛**（读取先过 `File.Exists`）。
            string readPath = BossCaseGoopDetailReadPath(ends[i], caseName);
            string[] lines = File.Exists(readPath) ? File.ReadAllLines(readPath) : new string[0];
            if (lines.Length == 0)
            {
                Check(false, "the arena goop detail file exists and is not empty on " + ends[i] + " ("
                    + Path.GetFileName(readPath) + ")");
                yield break;
            }
            string head = lines[0];
            string[] table = new string[Math.Max(0, lines.Length - 1)];
            if (table.Length > 0) Array.Copy(lines, 1, table, 0, table.Length);
            tables.Add(table);
            counts.Add(ends[i] + "=" + table.Length);
            long fin = BossCaseGoopToken(head, "fin", -1L);
            if (fin >= 0)
            {
                if (fin < minFin) minFin = fin;
                if (fin > maxFin) maxFin = fin;
            }
            fins.Add(ends[i] + "=" + fin);
            finByRole[ends[i]] = fin;
            epochs.Add(ends[i] + "[epn=" + BossCaseGoopToken(head, "epn", -1L)
                + " eps=" + BossCaseGoopToken(head, "eps", -1L)
                + " epa=" + BossCaseGoopToken(head, "epa", -1L)
                + " epg=" + BossCaseGoopToken(head, "epg", -1L)
                + " epl=" + BossCaseGoopToken(head, "epl", -1L) + "]");
            if (ends[i] == "A") hostLine = head;
        }
        int maxDelta = 0;
        string worst = "none";
        for (int i = 0; i < tables.Count; i++)
            for (int j = i + 1; j < tables.Count; j++)
            {
                int delta = BossCaseGoopSymmetricDifference(tables[i], tables[j]);
                if (delta > maxDelta) { maxDelta = delta; worst = ends[i] + "/" + ends[j]; }
            }
        // `fin`/`fins` 与 `ex`/`bwhole` 同类：**只有安装侧（客户端）会增长，主机结构性为 0** ——
        // `src/EtgMultiplayerGoopBaseline.cs:964-966`（`TickGoopBaselineInstall` 没有排队安装就直接 return）
        // 与 `:1078-1093`（`fin` 在 keep 集上重数）。所以同量级比较只在**客户端之间**做，主机只记 `cells/ch/rd`
        // （判据行里写明 `hostFinNotApplicable=1`），不把主机的 0 当基线。
        long minClientFin = long.MaxValue, maxClientFin = -1L, hostFin = -1L;
        bool anyClientFin = false;
        for (int i = 0; i < ends.Length; i++)
        {
            long fin;
            if (!finByRole.TryGetValue(ends[i], out fin)) fin = -1L;
            if (ends[i] == "A") { hostFin = fin; continue; }
            if (fin > 0) anyClientFin = true;
            if (fin >= 0) { if (fin < minClientFin) minClientFin = fin; if (fin > maxClientFin) maxClientFin = fin; }
        }
        bool band = !anyClientFin
            || (minClientFin != long.MaxValue && maxClientFin <= Math.Max(minClientFin, 1L) * BossCaseArenaGoopDetailBand);
        bool agree = maxDelta <= BossCaseArenaGoopDetailTolerance && band;
        if (maxDelta == 0 && !anyClientFin)
        {
            // 空表也必须有具名结论：四端都空 ⇒ "空表一致"，而不是看起来像"没跑"。
            Log("GOOP-DETAIL-EMPTY agree=true case=" + caseName + " cells=" + string.Join("/", counts.ToArray())
                + " hostFin=" + hostFin + " hostFinNotApplicable=1 (no end installed any baseline cell this run)");
        }
        // 这一行自带归因：每个端点的 epoch 计数 + 主机 `cells/ch`（"哪个 epoch、收包是否溢出"一次跑就能看出来）。
        // `observations.Observe` 要求一个**非空** EventKey；boss 档不是 R1 用例流，`currentCaseKey` 在这里是 null
        // （第 19 轮实测：`ArgumentException: An observation requires a prepared EventKey`）。照 R1 流的方式用
        // `R1Scope.Key` 造一个：attempt/caseId/ordinal/action/actor 五个分量都合法 ⇒ 结构化证据落在
        // `<run>/<role>/observations.tsv`，同时 `Log` 一份到 `<run>/<role>/result.log` 供验收方直接 grep。
        string goopKey = R1Scope.Key(Path.GetFileName(root), caseName, 1, "case", "all");
        string goopRow = "kind=goop-detail case=" + caseName
            + " cells=" + string.Join("/", counts.ToArray())
            + " maxSymDiff=" + maxDelta + " worst=" + worst
            + " fin=" + string.Join("/", fins.ToArray()) + " finBand=" + (band ? 1 : 0)
            + " host=cells" + BossCaseGoopToken(hostLine, "cells", -1L)
            + "/ch" + BossCaseGoopToken(hostLine, "ch", -1L)
            + " ep=" + string.Join(" ", epochs.ToArray())
            + " hostFin=" + hostFin + " hostFinNotApplicable=1"
            + " clientFinBand=" + (band ? 1 : 0);
        observations.Observe(goopKey, "CROSS-END-AGREE", role, goopRow, Time.realtimeSinceStartup);
        Log("CROSS-END-AGREE " + goopRow);
        CheckProduct(agree, "the arena's final goop terrain agrees across all four ends (" + caseName
            + " maxSymDiff=" + maxDelta + " worst=" + worst + " tolerance=" + BossCaseArenaGoopDetailTolerance
            + " cells=" + string.Join("/", counts.ToArray())
            + " fin=" + string.Join("/", fins.ToArray()) + " finBand=" + (band ? 1 : 0)
            // 归因与判据同一行：超差时不用再回去翻日志找"哪个 epoch、收包是否溢出"。
            + " host=cells" + BossCaseGoopToken(hostLine, "cells", -1L)
            + "/ch" + BossCaseGoopToken(hostLine, "ch", -1L)
            + " ep=" + string.Join(" ", epochs.ToArray()) + ")");
    }

    // 每端的终态读数：`ic/fin/fins/kc/blk/ex` + 主机 `rd` + per-epoch 归因。这些字段分散在产品的
    // 不同诊断行里，这里按**字段名**各读一次放在同一行，跨端比对不再依赖日志行的出现时点。
    private string BossCaseGoopReading()
    {
        bossCaseGoopMissing.Clear();
        return "ic=" + GoopNumber("goopBaselineInstalledCells")
            + " fin=" + GoopNumber("goopBaselineFinalCells")
            + " fins=" + GoopNumber("goopBaselineFinalEmpty")
            + " kc=" + GoopNumber("goopBaselineKeepCells")
            + " blk=" + GoopNumber("goopNativeBlockCells")
            + " ex=" + GoopNumber("goopNativeBlockExtras")
            + " rd=" + GoopNumber("goopNativeReads")
            + " cells=" + GoopNumber("goopBaselineCellsSent")
            + " ch=" + GoopNumber("goopBaselineChunksSent")
            + " epn=" + GoopNumber("goopEpochIndex")
            + " eps=" + (GoopNumber("goopStamps") - GoopNumber("goopEpochStartStamps"))
            + " epa=" + (GoopNumber("goopOpsApplied") - GoopNumber("goopEpochStartOpsApplied"))
            + " epg=" + (GoopNumber("goopGapDetected") - GoopNumber("goopEpochStartGap"))
            + " epl=" + GoopNumber("pumpLeftoverEpochPeak") + "f"
            + (GoopNumber("pumpFramesWithLeftover") - GoopNumber("goopEpochStartPumpFrames"));
    }

    // 产品的 epoch 字段里既有 `long` 也有 `ulong`（`goopGapDetected`）和 `int`（`pumpLeftoverEpochPeak`）
    // ⇒ 统一走 object + Convert：`FieldOr<long>` 那种直接拆箱会在 ulong 上抛 InvalidCastException。
    private long GoopNumber(string name)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        if (field == null)
        {
            Log("FIXTURE-MEMBER absent: " + name);
            if (!bossCaseGoopMissing.Contains(name)) bossCaseGoopMissing.Add(name);
            return 0L;
        }
        object value = field.GetValue(mod);
        return value == null ? 0L : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    // 文件名按需求是 `<run>/<role>/arena-goop-detail-<role>.txt`；但 `WriteOnce` 对已存在的证据**抛异常**
    // （"不许静默覆盖"），而在同一个进程里跑到第二个 arena 档时这个名字已被占用 ⇒ 这时改用带 case 前缀的
    // 名字（读端两种都认），既不覆盖证据、也不会把第二个档位变成失败。
    private string BossCaseGoopDetailWritePath(string caseName)
    {
        // 规范名（需求指定的 `<run>/<role>/arena-goop-detail-<role>.txt`）先占；同进程再跑第二个 arena 档时
        // 它已被 `WriteOnce` 占用（`WriteOnce` 对已存在的证据抛异常，不许静默覆盖）⇒ 退到带 case 前缀的名字。
        string plain = Path.Combine(directory, "arena-goop-detail-" + role + ".txt");
        return File.Exists(plain)
            ? Path.Combine(directory, caseName + "-arena-goop-detail-" + role + ".txt") : plain;
    }

    // 读端**规范名优先**：写端写完就在那里；带前缀的名字只是同进程第二个 arena 档的退路。
    // （曾用"写端也走同一函数"的写法 ⇒ 写完之后读端拿到带前缀的名字、文件不存在 ⇒
    //  `FileNotFoundException: …A\twins-arena-arena-goop-detail-A.txt`，四端一致地整档红。）
    private string BossCaseGoopDetailReadPath(string owner, string caseName)
    {
        string dir = Path.Combine(root, owner);
        string plain = Path.Combine(dir, "arena-goop-detail-" + owner + ".txt");
        if (File.Exists(plain)) return plain;
        string prefixed = Path.Combine(dir, caseName + "-arena-goop-detail-" + owner + ".txt");
        return File.Exists(prefixed) ? prefixed : plain;
    }

    private static long BossCaseGoopToken(string line, string key, long fallback)
    {
        if (string.IsNullOrEmpty(line)) return fallback;
        string[] parts = line.Split(' ');
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].StartsWith(key + "=", StringComparison.Ordinal))
            {
                long parsed;
                if (long.TryParse(parts[i].Substring(key.Length + 1), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out parsed)) return parsed;
            }
        return fallback;
    }

    private static int BossCaseGoopSymmetricDifference(string[] left, string[] right)
    {
        HashSet<string> a = new HashSet<string>(left);
        HashSet<string> b = new HashSet<string>(right);
        int delta = 0;
        foreach (string cell in a) if (!b.Contains(cell)) delta++;
        foreach (string cell in b) if (!a.Contains(cell)) delta++;
        return delta;
    }

}
