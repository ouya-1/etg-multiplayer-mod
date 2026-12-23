using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;

// #85 弹药巨蛇 Ammoconda/Bashellisk：身体节段 / 吞食强化 / 逐节死亡 —— 原生观测入口。
//
// 票面（docs/current/boss-presentation-discovery-20261016.md:585-641）：
//   boss-presentation/ammoconda-normal（普通节段形态）、boss-presentation/ammoconda-fed（吞食后的强化/新增节段）。
//   关闭条件按该文档「独立验收」：独立原生双端观察 + 实际负载性能。本驱动只做观测，不改产品、不改伤害/碰撞/权限。
//
// 原生机制（只读核对，全部走游戏自己的入口）：
//   * decompiled/BashelliskHeadController.cs:54 Start（Body.AddFirst(this) + startingSegments 次 Grow）、
//     :265 PickupCR（bite_open -> heal -> Grow -> ApplyEffect(buffEffect) -> 销毁 pickup）、
//     :349 SpawnBodyPickup（血量 <80% 或 initialSpawnDelay 到点由 Update 自己调）、
//     :188 OnPostRigidbodyMovement（只有 SeekPickup 态 CanPickup=true 时头才吃 pickup）。
//   * decompiled/BashelliskSeekTargetBehavior.cs:105-189：SeekPlayer -> ConsideringPickup -> SeekPickup。
//   * decompiled/BashelliskIntroDoer.cs:36-93：入场锁朝向 + 圆轨迹；GenericIntroDoer.TriggerSequence(:532) 是唯一入口。
//   * decompiled/BashelliskDeathController.cs:25-80：OnPreDeath -> OnDeathCR，尾->头逐节 breakVfx + 0.3s*0.9 衰减延迟，
//     最后 StealthDeath + DeathAnimationComplete + Destroy。
//
// 产品通道（只读；驱动不改它们）：
//   * 0xAC 身体节段：主机 BroadcastBossParts（src/EtgMultiplayerReplicaParts.cs:95），客机 TickReplicaBodyParts(:162)
//     重建 sprite + 命中盒；驱动只读客机内部 replicaBodyFrames 观察真实呈现。
//   * 0xB9 逐节死亡：主机 BashelliskDeathController.OnDeathCR 迭代器捕获（src/EtgMultiplayerBashelliskDeathCapture.cs:49），
//     客机 BashelliskDeathVisual 重建（src/EtgMultiplayerBashelliskDeathVisual.cs:135/240，对象名
//     EtgmBashelliskDeath_<enemy>_<id> / EtgmBashelliskDeathFx_...）。
//   * 0x70 Boss 状态、0x10 姿态、0x13/0x11 敌人出生/移除是既有通用通道，驱动只读。
//
// 自包含：只引用 UnityEngine / Assembly-CSharp / System / 仓库公开的 ProjectileInstanceArena；不引用 probe 内部类型。
// argv（probe 转发；一窗多 case）：
//   -etgm-boss-presentation-cases=<csv|all>（默认 all）
//   -etgm-boss-presentation-repeats=<1..5>（默认 3；第 1 周期 normal，其余周期 fed）
//   -etgm-projectile-seconds=<n>（窗口上限：驱动超时自己收尾，不静默重跑）
//   -etgm-real-root=<runner run 根>（共享 windowDir 的唯一来源；runner 每端 output 是 <run>/<role>，
//     而 plan/ready/done/finished 屏障与跨端收据判定要求两端同目录，缺这一条两端各写各的目录）
public static class RealPlayBossPresentationAmmocondaCase
{
    public const string InstanceId = "boss-presentation-ammoconda";
    public const int Issue = 85;
    public const string TestNormal = "boss-presentation/ammoconda-normal";
    public const string TestFed = "boss-presentation/ammoconda-fed";
    public const string SelectorNormal = "ammoconda-normal";
    public const string SelectorFed = "ammoconda-fed";

    public const string CaseIntro = "n1";
    public const string CaseFight = "n2";
    public const string CaseFeed = "n3";
    public const string CaseDeath = "n4";
    public const string CaseExit = "n5";

    // 窗口长度（秒）。n3 的 seek/pickup 节奏由 prefab 实值决定，30s 是不伪造成本的上限。
    public const float IntroSeconds = 12f;
    public const float FightSeconds = 8f;
    public const float FeedSeconds = 30f;
    public const float DeathSeconds = 12f;
    public const float ExitSeconds = 3f;
    public const float BarrierSeconds = 45f;
    public const float ReplicaSeconds = 25f;
    public const float PlanSeconds = 60f;
    // 判据阈值（与 RealPlayBossPresentationAmmocondaChecks.cs 和 analyze_ammoconda_receipts.py 同一口径）。
    public const float PosTolerance = 1.0f;
    public const float MatchRateMinimum = 0.99f;

    const int PhaseIdle = 0, PhasePlan = 1, PhaseSpawn = 2, PhaseWaitReplica = 3,
        PhaseCaseReady = 4, PhaseCaseRun = 5, PhaseCaseFinish = 6, PhaseNextCase = 7, PhaseDone = 9;

    sealed class CaseState
    {
        public string selector, caseId;
        public int cycle;
        public float startedAt;
        public bool hostTriggered, feedTriggered, killIssued;
        public int frames;
        public int hostBodyFirst = -1, hostBodyLast = -1, hostBodyPeak = -1;
        public int hostPickupPeak, hostGrowDelta = -1;
        public bool hostMidPickupSeen, hostBiteOpenSeen, hostBiteCloseSeen;
        public float hostHealthFirst = -1f, hostHealthAfterFeed = -1f, hostMaxHealth = -1f;
        public int hostSegmentGone, hostSegmentTotal = -1;
        public bool hostActorGone;
        public int clientPartFirst = -1, clientPartLast = -1, clientPartPeak = -1;
        public int clientGrowFrames = -1, clientDeathPartPeak, clientDeathParticlePeak;
        public int clientPickupPeak, clientResidue;
        public bool clientHeadSeen, clientDeathSeen;
        public readonly List<BashelliskSegment> deathSegmentRefs = new List<BashelliskSegment>();
        public readonly List<int> deathSegmentGoneFrames = new List<int>();
        public readonly Dictionary<string, string> facts = new Dictionary<string, string>();
        public readonly StringBuilder frameSeries = new StringBuilder();
    }

    static int phase = PhaseIdle;
    static string role = "A";
    static string outDir;
    static string windowDir;
    static string sharedRoot = "-";
    static string sharedRootSource = "-";
    static int repeats = 3;
    static readonly List<string> caseQueue = new List<string>();
    static bool queueFed;
    static int queueIndex = -1;
    static CaseState current;
    static float phaseSeconds, lastNow;
    static int frame;
    static bool readyWritten;
    static string prefabGuid, prefabName, prefabScan;
    static string invalidReason;
    static readonly List<string> closedCases = new List<string>();
    static readonly StringBuilder runLog = new StringBuilder();
    static AIActor bossActor;
    static BashelliskHeadController bossHead;
    static GenericIntroDoer bossGeneric;
    static BashelliskDeathController bossDeath;
    static AIActor clientActor;
    static bool replicaSeen;
    static string arenaIdentity = "-";
    static string productSha = "-";
    static string productPath = "-";
    static string observation = "motion";
    static FieldInfo replicaFramesField;
    static readonly Dictionary<Type, FieldInfo> partSpriteFields = new Dictionary<Type, FieldInfo>();
    static FieldInfo introRunningField, introPhaseField, introAnimatorsField;
    static FieldInfo nextSpawnThresholdField;
    static int introPhasePeak = -1, introAnimatorPeak;
    static bool introRunningSeen, introFinishedSeen;
    static float caseStartTime;

    public static bool Finished { get; private set; }
    public static string LastResult { get; private set; }

    public static bool Mode
    {
        get { return string.Equals(CommandLineValue("-etgm-projectile-instance"), InstanceId, StringComparison.Ordinal); }
    }

    public static void Step()
    {
        if (phase == PhaseIdle || phase == PhaseDone) return;
        float now = Time.unscaledTime;
        float dt = lastNow <= 0f ? 0f : now - lastNow;
        if (dt < 0f) dt = 0f;
        if (dt > 0.25f) dt = 0.25f;
        lastNow = now;
        phaseSeconds += dt;
        frame++;
        try
        {
            switch (phase)
            {
                case PhasePlan: TickPlan(); break;
                case PhaseSpawn: TickSpawn(); break;
                case PhaseWaitReplica: TickWaitReplica(); break;
                case PhaseCaseReady: TickCaseReady(); break;
                case PhaseCaseRun: TickCaseRun(); break;
                case PhaseCaseFinish: TickCaseFinish(); break;
                case PhaseNextCase: TickNextCase(); break;
            }
        }
        catch (Exception error)
        {
            Fail("exception:" + error.GetType().Name + ":" + error.Message);
        }
    }

    public static IEnumerator RunChecks(string outputDirectory, string roleLetter)
    {
        Begin(roleLetter, outputDirectory);
        while (!Finished) yield return null;
        // 布局前置门已经失败（共享根不存在）时不再读目录，并且必须抛出让 probe 记成失败：
        // 静默 return 会被上层读成「检查跑完了」。
        if (string.IsNullOrEmpty(windowDir) || !Directory.Exists(windowDir))
            throw new InvalidOperationException("ammoconda layout preflight failed: "
                + (invalidReason == null ? "shared-root-unavailable" : invalidReason));
        // 等对端也写完收据再判：两端 finished 标记齐了才读目录，避免只看到半个周期的收据。
        string peerFinished = Path.Combine(windowDir, "ammoconda-finished-"
            + (string.Equals(role, "A", StringComparison.Ordinal) ? "B" : "A") + ".ok");
        float waitStart = Time.unscaledTime;
        while (!File.Exists(peerFinished) && Time.unscaledTime - waitStart < BarrierSeconds) yield return null;
        // #85 布局断言：A/B 两份收据必须都落在同一个 windowDir 里（同一 token）。判据规则不动，
        // 只把「布局不成立」与「产品判据不成立」分开记：前者 INVALID(layout-preflight:...)，后者照旧。
        string layout = WriteLayoutPreflight();
        Log("LAYOUT-PREFLIGHT " + layout);
        string verdict = layout.StartsWith("FAIL", StringComparison.Ordinal)
            ? "INVALID(layout-preflight:paired-receipts-missing)"
            : RealPlayBossPresentationAmmocondaChecks.JudgeReceipts(windowDir, queueFed);
        // 两端同写一份 ammoconda-cross.tsv 会互相抢句柄；只让 A 写（内容由共享目录里的收据算得）。
        if (string.Equals(role, "A", StringComparison.Ordinal))
            RealPlayBossPresentationAmmocondaChecks.WriteCrossFile(windowDir);
        Log("VERDICT " + verdict);
        if (!verdict.StartsWith("PASS", StringComparison.Ordinal))
            throw new InvalidOperationException("ammoconda presentation checks failed: " + verdict);
    }

    // ------------------------------------------------------------------ 生命周期
    static void Begin(string roleLetter, string outputDirectory)
    {
        role = string.IsNullOrEmpty(roleLetter) ? "A" : roleLetter;
        outDir = outputDirectory;
        // #85 布局（F-01 族）：runner 给每一端独立的 output（<run>/<role>），而本入口的 plan/ready/done/
        // finished 屏障和跨端收据判定都要求两端落在同一个 windowDir。共享根只认 runner 传入的
        // -etgm-real-root（<run>）；缺省时退回本端 output（单进程复现用）。两种情况都必须是绝对且存在的目录，
        // 不静默回退到「写一个谁都读不到」的目录。
        string declaredRoot = CommandLineValue("-etgm-real-root");
        sharedRoot = string.IsNullOrEmpty(declaredRoot) ? outputDirectory : declaredRoot;
        sharedRootSource = string.IsNullOrEmpty(declaredRoot) ? "outputDirectory" : "-etgm-real-root";
        if (string.IsNullOrEmpty(sharedRoot) || !Path.IsPathRooted(sharedRoot) || !Directory.Exists(sharedRoot))
        {
            windowDir = null;
            Log("LAYOUT shared-root=" + (sharedRoot ?? "-") + " source=" + sharedRootSource + " status=missing");
            Fail("INVALID(layout-preflight:shared-root-missing)");
            return;
        }
        sharedRoot = Path.GetFullPath(sharedRoot);
        string repeatsText = CommandLineValue("-etgm-boss-presentation-repeats");
        int parsed;
        if (!string.IsNullOrEmpty(repeatsText)
            && int.TryParse(repeatsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) repeats = parsed;
        if (repeats < 1) repeats = 1;
        if (repeats > 5) repeats = 5;
        // 窗口子目录按「候选身份 + 秒数 + 重复数」取 token：同一窗口两端必然相同，
        // 不同窗口（正确性 240/3 vs 性能 180/2）互不覆盖，避免读到上一窗的 plan/ready 标记。
        string secondsText = CommandLineValue("-etgm-projectile-seconds") ?? "-";
        string token = "run-" + (productShaRaw().Length >= 8 ? productShaRaw().Substring(0, 8) : "nohash")
            + "-s" + secondsText + "-r" + repeats.ToString(CultureInfo.InvariantCulture);
        windowDir = Path.Combine(Path.Combine(sharedRoot, "ammoconda"), token);
        Directory.CreateDirectory(windowDir);
        if (string.Equals(role, "A", StringComparison.Ordinal)) CleanStaleWindowFiles();
        BuildQueue(CommandLineValue("-etgm-boss-presentation-cases"));
        productSha = Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA") ?? "-";
        productPath = Environment.GetEnvironmentVariable("ETGM_CANDIDATE_PATH") ?? "-";
        observation = CommandLineValue("-etgm-projectile-observation") ?? "motion";
        Log("BEGIN role=" + role + " repeats=" + repeats.ToString(CultureInfo.InvariantCulture)
            + " queue=" + caseQueue.Count.ToString(CultureInfo.InvariantCulture) + " product=" + productSha
            + " windowDir=" + windowDir + " sharedRoot=" + sharedRoot + "(" + sharedRootSource + ")");
        phase = PhasePlan;
        phaseSeconds = 0f;
    }

    static string productShaRaw()
    {
        return Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA") ?? "-";
    }

    static void CleanStaleWindowFiles()
    {
        // #85：上一窗若被中断，plan/ready/done 标记会让本窗的屏障误判；A 在写自己的 plan 前清掉
        // 旧标记（只清本 token 目录里的 ammoconda-* 文件，不碰其他目录）。
        // 两端现在共用同一个 windowDir，所以不要删对端正在写的日志：只跳过 ammoconda-<peer>-log.txt。
        string peerLog = "ammoconda-" + (string.Equals(role, "A", StringComparison.Ordinal) ? "B" : "A") + "-log.txt";
        try
        {
            string[] files = Directory.GetFiles(windowDir, "ammoconda-*");
            for (int i = 0; i < files.Length; i++)
            {
                if (string.Equals(Path.GetFileName(files[i]), peerLog, StringComparison.Ordinal)) continue;
                try { File.Delete(files[i]); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    static void BuildQueue(string casesCsv)
    {
        caseQueue.Clear();
        bool wantNormal = true, wantFed = true;
        queueFed = false;
        if (!string.IsNullOrEmpty(casesCsv) && !string.Equals(casesCsv, "all", StringComparison.Ordinal))
        {
            wantNormal = false; wantFed = false;
            string[] parts = casesCsv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim();
                if (string.Equals(id, SelectorNormal, StringComparison.Ordinal)) wantNormal = true;
                else if (string.Equals(id, SelectorFed, StringComparison.Ordinal)) wantFed = true;
            }
        }
        for (int cycle = 1; cycle <= repeats; cycle++)
        {
            bool normal = wantNormal && (cycle == 1 || !wantFed);
            bool fed = wantFed && (cycle > 1 || !wantNormal);
            if (normal) AddCycle(cycle, SelectorNormal, new string[] { CaseIntro, CaseFight, CaseDeath, CaseExit });
            if (fed) { AddCycle(cycle, SelectorFed, new string[] { CaseIntro, CaseFight, CaseFeed, CaseDeath, CaseExit }); queueFed = true; }
        }
        if (caseQueue.Count == 0) AddCycle(1, SelectorNormal, new string[] { CaseIntro, CaseFight, CaseDeath, CaseExit });
    }

    static void AddCycle(int cycle, string selector, string[] cases)
    {
        for (int i = 0; i < cases.Length; i++)
            caseQueue.Add(selector + "|" + cases[i] + "|" + cycle.ToString(CultureInfo.InvariantCulture));
    }

    static string[] SplitQueue(string entry)
    {
        string[] parts = entry.Split('|');
        return parts.Length >= 3 ? parts : null;
    }

    static void TickPlan()
    {
        string path = Path.Combine(windowDir, "ammoconda-plan.tsv");
        if (string.Equals(role, "A", StringComparison.Ordinal))
        {
            if (!DiscoverBoss()) { Fail("INVALID(prefab-unresolved:" + (prefabScan ?? "-") + ")"); return; }
            StringBuilder plan = new StringBuilder();
            plan.Append("schema\t1\n");
            plan.Append("guid\t").Append(prefabGuid).Append('\n');
            plan.Append("name\t").Append(prefabName).Append('\n');
            plan.Append("scan\t").Append(prefabScan).Append('\n');
            plan.Append("arena\t").Append(arenaIdentity).Append('\n');
            plan.Append("repeats\t").Append(repeats.ToString(CultureInfo.InvariantCulture)).Append('\n');
            WriteAllTextAtomic(path, plan.ToString());
            phase = PhaseSpawn;
            phaseSeconds = 0f;
            return;
        }
        if (File.Exists(path) && ReadPlan(path)) { phase = PhaseSpawn; phaseSeconds = 0f; return; }
        if (phaseSeconds > PlanSeconds) Fail("INVALID(plan-timeout)");
    }

    static bool ReadPlan(string path)
    {
        try
        {
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('\t');
                if (parts.Length < 2) continue;
                if (parts[0] == "guid") prefabGuid = parts[1];
                else if (parts[0] == "name") prefabName = parts[1];
                else if (parts[0] == "scan") prefabScan = parts[1];
                else if (parts[0] == "arena") arenaIdentity = parts[1];
            }
            return !string.IsNullOrEmpty(prefabGuid);
        }
        catch (Exception) { return false; }
    }

    static void TickSpawn()
    {
        if (!string.Equals(role, "A", StringComparison.Ordinal)) { phase = PhaseWaitReplica; phaseSeconds = 0f; return; }
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player != null ? player.CurrentRoom : null;
        if (player == null || room == null) { if (phaseSeconds > BarrierSeconds) Fail("INVALID(player)"); return; }
        AIActor prefab = LoadPrefab(prefabGuid);
        if (prefab == null) { Fail("INVALID(prefab-load)"); return; }
        Vector2 center = room.area.UnitCenter;
        try { player.WarpToPoint(center + new Vector2(14f, -11f), false, true); } catch (Exception) { }
        try
        {
            PlayerController second = GameManager.Instance.SecondaryPlayer;
            if (second != null) second.WarpToPoint(center + new Vector2(13f, -11f), false, true);
        }
        catch (Exception) { }
        bossActor = AIActor.Spawn(prefab, center + new Vector2(0f, 2f), room, false,
            AIActor.AwakenAnimationType.Default, false);
        if (bossActor == null) { Fail("INVALID(spawn)"); return; }
        bossHead = bossActor.GetComponent<BashelliskHeadController>();
        bossGeneric = bossActor.GetComponent<GenericIntroDoer>();
        bossDeath = bossActor.GetComponent<BashelliskDeathController>();
        if (bossHead == null || bossGeneric == null || bossDeath == null) { Fail("INVALID(components)"); return; }
        Log("SPAWN " + bossActor.name + " body=" + bossHead.Body.Count.ToString(CultureInfo.InvariantCulture)
            + " segmentPrefabs=" + bossHead.segmentPrefabs.Count.ToString(CultureInfo.InvariantCulture));
        phase = PhaseWaitReplica;
        phaseSeconds = 0f;
    }

    static void TickWaitReplica()
    {
        if (string.Equals(role, "A", StringComparison.Ordinal))
        {
            if (bossActor == null) { Fail("INVALID(host-actor-gone)"); return; }
        }
        else
        {
            clientActor = FindByGuid(prefabGuid);
            if (clientActor != null && clientActor.GetComponent<BashelliskHeadController>() != null) replicaSeen = true;
        }
        bool ready = string.Equals(role, "A", StringComparison.Ordinal) || replicaSeen;
        if (ready) { NextCase(); return; }
        if (phaseSeconds > ReplicaSeconds) Fail("INVALID(replica-timeout)");
    }

    // ------------------------------------------------------------------ case 调度
    static void NextCase()
    {
        queueIndex++;
        if (queueIndex >= caseQueue.Count) { Finish(); return; }
        string[] parts = SplitQueue(caseQueue[queueIndex]);
        if (parts == null) { Fail("INVALID(queue)"); return; }
        current = new CaseState();
        current.selector = parts[0];
        current.caseId = parts[1];
        int cycleValue;
        int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out cycleValue);
        current.cycle = cycleValue;
        current.startedAt = Time.unscaledTime;
        caseStartTime = Time.unscaledTime;
        readyWritten = false;
        phase = PhaseCaseReady;
        phaseSeconds = 0f;
        Log("CASE " + current.caseId + " selector=" + current.selector
            + " cycle=" + current.cycle.ToString(CultureInfo.InvariantCulture));
    }

    static string CaseTag()
    {
        return current.caseId + "-c" + current.cycle.ToString(CultureInfo.InvariantCulture);
    }

    static string ReadyPath(string who) { return Path.Combine(windowDir, "ammoconda-" + CaseTag() + "-" + who + "-ready.ok"); }
    static string DonePath() { return Path.Combine(windowDir, "ammoconda-" + CaseTag() + "-A-done.ok"); }

    static void TickCaseReady()
    {
        string peer = string.Equals(role, "A", StringComparison.Ordinal) ? "B" : "A";
        if (!readyWritten)
        {
            WriteAllTextAtomic(ReadyPath(role), "ready\n");
            readyWritten = true;
        }
        if (File.Exists(ReadyPath(peer)))
        {
            phase = PhaseCaseRun;
            phaseSeconds = 0f;
            StartCase();
            return;
        }
        if (phaseSeconds > BarrierSeconds) Fail("INVALID(barrier-timeout:" + peer + ")");
    }

    static void StartCase()
    {
        if (!string.Equals(role, "A", StringComparison.Ordinal)) return;
        if (string.Equals(current.caseId, CaseIntro, StringComparison.Ordinal))
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (bossGeneric == null || player == null) { Fail("INVALID(intro-precondition)"); return; }
            introRunningSeen = false; introFinishedSeen = false; introPhasePeak = -1; introAnimatorPeak = 0;
            bossGeneric.TriggerSequence(player);
            current.hostTriggered = true;
            Log("TRIGGER intro");
        }
        else if (string.Equals(current.caseId, CaseFeed, StringComparison.Ordinal))
        {
            if (bossHead == null || bossHead.healthHaver == null) { Fail("INVALID(feed-precondition)"); return; }
            float max = bossHead.healthHaver.GetMaxHealth();
            float healthNow = bossHead.healthHaver.GetCurrentHealth();
            // 原生条件是比较 m_nextSpawnHealthThreshold（每次吞食后 -0.2）；直接按当前阈值打，
            // 避免先前的自然 spawn/吞食把阈值降到 0.6 后 0.75 打不出新的 pickup。
            float threshold = ReadNextSpawnThreshold(0.8f);
            float target = max * Mathf.Max(0.05f, threshold - 0.03f);
            try
            {
                if (healthNow > target + 1f)
                    bossHead.healthHaver.ApplyDamage(healthNow - target, Vector2.zero, "etgm-ammoconda-feed",
                        CoreDamageTypes.None, DamageCategory.Normal);
            }
            catch (Exception error) { Fail("INVALID(feed-damage:" + error.GetType().Name + ")"); return; }
            current.feedTriggered = true;
            current.hostHealthFirst = bossHead.healthHaver.GetCurrentHealth();
            current.hostMaxHealth = max;
            Log("TRIGGER feed health=" + current.hostHealthFirst.ToString("0.###", CultureInfo.InvariantCulture));
        }
        else if (string.Equals(current.caseId, CaseDeath, StringComparison.Ordinal))
        {
            // 先记下当前节段引用，death 期间逐帧看哪些被原生销毁。
            CaptureDeathSegments();
            KillBoss();
            current.killIssued = true;
        }
    }

    static void TickCaseRun()
    {
        float t = Time.unscaledTime - caseStartTime;
        SampleCurrent(t);
        float window = WindowFor(current.caseId);
        bool timeUp = t >= window;
        bool done;
        if (string.Equals(role, "A", StringComparison.Ordinal))
        {
            done = timeUp;
            if (string.Equals(current.caseId, CaseIntro, StringComparison.Ordinal) && current.hostTriggered)
                done = done || (introFinishedSeen && t > 1.0f);
            if (string.Equals(current.caseId, CaseFeed, StringComparison.Ordinal) && current.hostGrowDelta >= 1)
                done = true;
            if (string.Equals(current.caseId, CaseDeath, StringComparison.Ordinal) && current.killIssued && bossActor == null)
                done = true;
        }
        else
        {
            float grace = 0f;
            if (string.Equals(current.caseId, CaseIntro, StringComparison.Ordinal)) grace = 2f;
            else if (string.Equals(current.caseId, CaseFeed, StringComparison.Ordinal)) grace = 4f;
            else if (string.Equals(current.caseId, CaseDeath, StringComparison.Ordinal)) grace = 6f;
            else if (string.Equals(current.caseId, CaseExit, StringComparison.Ordinal)) grace = 0f;
            done = timeUp || (File.Exists(DonePath()) && t >= grace);
        }
        if (done) { phase = PhaseCaseFinish; phaseSeconds = 0f; }
    }

    static float WindowFor(string caseId)
    {
        if (string.Equals(caseId, CaseIntro, StringComparison.Ordinal)) return IntroSeconds;
        if (string.Equals(caseId, CaseFight, StringComparison.Ordinal)) return FightSeconds;
        if (string.Equals(caseId, CaseFeed, StringComparison.Ordinal)) return FeedSeconds;
        if (string.Equals(caseId, CaseDeath, StringComparison.Ordinal)) return DeathSeconds;
        return ExitSeconds;
    }

    static void TickCaseFinish()
    {
        if (string.Equals(role, "A", StringComparison.Ordinal)) WriteAllTextAtomic(DonePath(), "done\n");
        if (current.frames <= 0) current.facts["windowEmpty"] = "true";
        WriteReceipt();
        closedCases.Add(current.selector + "/" + current.caseId + "/c" + current.cycle.ToString(CultureInfo.InvariantCulture));
        phase = PhaseNextCase;
        phaseSeconds = 0f;
    }

    static void TickNextCase()
    {
        if (current != null && string.Equals(current.caseId, CaseExit, StringComparison.Ordinal))
        {
            DestroyHostActor();
            clientActor = null;
            replicaSeen = false;
        }
        NextCase();
    }

    static void Finish()
    {
        if (!string.IsNullOrEmpty(windowDir))
            WriteAllTextAtomic(Path.Combine(windowDir, "ammoconda-finished-" + role + ".ok"), "finished\n");
        phase = PhaseDone;
        Finished = true;
        LastResult = "ammoconda-presentation role=" + role + " cases="
            + closedCases.Count.ToString(CultureInfo.InvariantCulture)
            + " invalid=" + (invalidReason == null ? "-" : invalidReason);
        Log("DONE " + LastResult);
    }

    static void Fail(string reason)
    {
        invalidReason = reason;
        Log("FAIL " + reason);
        if (current != null && current.frames > 0 && phase >= PhaseCaseRun && phase < PhaseCaseFinish) WriteReceipt();
        Finish();
    }

    // 布局断言（#85，F-01 族）：枚举本 token 目录里的收据，证明每个 (case,cycle) 都有 A/B 两份。
    // 每一端各写一份 ammoconda-layout-preflight-<role>.tsv（不同名，不抢句柄），返回 PASS(...) 或 FAIL(...)。
    static string WriteLayoutPreflight()
    {
        StringBuilder report = new StringBuilder();
        report.Append("role\tkey\thasA\thasB\n");
        Dictionary<string, bool[]> pairs = new Dictionary<string, bool[]>();
        int files = 0;
        try
        {
            string[] found = Directory.GetFiles(windowDir, "ammoconda-*-c*-*.json");
            for (int i = 0; i < found.Length; i++)
            {
                string name = Path.GetFileName(found[i]);
                string stem = name.Substring(0, name.Length - 5);
                if (stem.Length < 2) continue;
                char letter = stem[stem.Length - 1];
                if (letter != 'A' && letter != 'B') continue;
                string key = stem.Substring(0, stem.Length - 2);
                bool[] flags;
                if (!pairs.TryGetValue(key, out flags)) { flags = new bool[2]; pairs[key] = flags; }
                flags[letter == 'A' ? 0 : 1] = true;
                files++;
            }
        }
        catch (Exception error) { return "FAIL(enumerate:" + error.GetType().Name + ")"; }
        int paired = 0, missing = 0;
        foreach (KeyValuePair<string, bool[]> pair in pairs)
        {
            bool complete = pair.Value[0] && pair.Value[1];
            if (complete) paired++; else missing++;
            report.Append(role).Append('\t').Append(pair.Key).Append('\t')
                .Append(pair.Value[0] ? "1" : "0").Append('\t').Append(pair.Value[1] ? "1" : "0").Append('\n');
        }
        report.Append(role).Append("\tTOTAL\t").Append(paired.ToString(CultureInfo.InvariantCulture))
            .Append('\t').Append(missing.ToString(CultureInfo.InvariantCulture)).Append('\n');
        try
        {
            WriteAllTextAtomic(Path.Combine(windowDir, "ammoconda-layout-preflight-" + role + ".tsv"), report.ToString());
        }
        catch (Exception) { }
        if (files == 0) return "FAIL(no-receipts window=" + windowDir + ")";
        if (missing > 0) return "FAIL(paired=" + paired.ToString(CultureInfo.InvariantCulture)
            + " missingPeer=" + missing.ToString(CultureInfo.InvariantCulture) + " window=" + windowDir + ")";
        return "PASS(keys=" + paired.ToString(CultureInfo.InvariantCulture)
            + " receipts=" + files.ToString(CultureInfo.InvariantCulture) + " window=" + windowDir + ")";
    }

    // ------------------------------------------------------------------ 采样
    static void SampleCurrent(float t)
    {
        current.frames++;
        bool host = string.Equals(role, "A", StringComparison.Ordinal);
        if (!host && clientActor == null) clientActor = FindByGuid(prefabGuid);
        AIActor actor = host ? bossActor : clientActor;
        if (actor == null)
        {
            if (host) current.facts["hostGone"] = "true";
            else
            {
                current.facts["clientGone"] = "true";
                // 场景扫描每 5 帧一次：它只为残留计数，不参与逐帧轨迹比较（性能窗不额外付扫描开销）。
                if (current.frames % 5 == 0) current.clientResidue = CountClientDeathObjects() + CountClientBossPartObjects();
            }
            return;
        }
        BashelliskHeadController head = actor.GetComponent<BashelliskHeadController>();
        if (head == null) return;
        if (host) SampleHost(t, head);
        else SampleClient(t, actor, head);
    }

    static void SampleHost(float t, BashelliskHeadController head)
    {
        if (current.hostBodyFirst < 0) current.hostBodyFirst = head.Body.Count;
        current.hostBodyLast = head.Body.Count;
        if (head.Body.Count > current.hostBodyPeak) current.hostBodyPeak = head.Body.Count;
        if (current.hostHealthFirst < 0f && head.healthHaver != null)
            current.hostHealthFirst = head.healthHaver.GetCurrentHealth();
        if (string.Equals(current.caseId, CaseIntro, StringComparison.Ordinal))
        {
            bool running = ReadIntroRunning();
            if (running) introRunningSeen = true;
            else if (introRunningSeen) introFinishedSeen = true;
            int introPhase = ReadIntroPhase();
            if (introPhase > introPhasePeak) introPhasePeak = introPhase;
            int animators = ReadIntroAnimatorCount();
            if (animators > introAnimatorPeak) introAnimatorPeak = animators;
        }
        if (string.Equals(current.caseId, CaseFeed, StringComparison.Ordinal))
        {
            if (head.AvailablePickups.Count > current.hostPickupPeak) current.hostPickupPeak = head.AvailablePickups.Count;
            if (head.IsMidPickup) current.hostMidPickupSeen = true;
            string clip = ClipName(head.aiAnimator);
            if (clip != null && clip.IndexOf("bite_open", StringComparison.Ordinal) >= 0) current.hostBiteOpenSeen = true;
            if (clip != null && clip.IndexOf("bite_close", StringComparison.Ordinal) >= 0) current.hostBiteCloseSeen = true;
            if (current.hostBodyFirst >= 0 && head.Body.Count > current.hostBodyFirst)
                current.hostGrowDelta = head.Body.Count - current.hostBodyFirst;
            if (current.hostGrowDelta >= 1 && current.hostHealthAfterFeed < 0f && head.healthHaver != null)
                current.hostHealthAfterFeed = head.healthHaver.GetCurrentHealth();
        }
        if (string.Equals(current.caseId, CaseDeath, StringComparison.Ordinal)) TrackHostSegmentDeath();
        AppendHostParts(t, head);
    }

    static void SampleClient(float t, AIActor actor, BashelliskHeadController head)
    {
        int parts = 0;
        try { parts = ReadClientParts(actor).Count; } catch (Exception) { }
        if (current.clientPartFirst < 0) current.clientPartFirst = parts;
        current.clientPartLast = parts;
        if (parts > current.clientPartPeak) current.clientPartPeak = parts;
        if (current.clientPartFirst >= 0 && parts > current.clientPartFirst && current.clientGrowFrames < 0)
            current.clientGrowFrames = current.frames;
        current.clientHeadSeen = true;
        // 场景扫描（FindObjectsOfType）每 3 帧一次：计数只需要峰值，不参与逐帧轨迹比较。
        bool scan = (current.frames % 3) == 0;
        if (scan && string.Equals(current.caseId, CaseFeed, StringComparison.Ordinal))
        {
            int pickups = CountClientPickups();
            if (pickups > current.clientPickupPeak) current.clientPickupPeak = pickups;
        }
        if (scan && string.Equals(current.caseId, CaseDeath, StringComparison.Ordinal))
        {
            int partsSeen, effectsSeen;
            CountClientDeathVisuals(out partsSeen, out effectsSeen);
            if (partsSeen > current.clientDeathPartPeak) current.clientDeathPartPeak = partsSeen;
            if (effectsSeen > current.clientDeathParticlePeak) current.clientDeathParticlePeak = effectsSeen;
            if (partsSeen > 0 || effectsSeen > 0) current.clientDeathSeen = true;
        }
        if (scan && string.Equals(current.caseId, CaseExit, StringComparison.Ordinal))
            current.clientResidue = CountClientDeathObjects() + CountClientBossPartObjects();
        AppendClientParts(t, actor);
    }

    static void KillBoss()
    {
        if (bossActor == null || bossActor.healthHaver == null) return;
        try
        {
            bossActor.healthHaver.ApplyDamage(999999f, Vector2.zero, "etgm-ammoconda-death",
                CoreDamageTypes.None, DamageCategory.Normal);
            Log("TRIGGER death");
        }
        catch (Exception error) { Fail("INVALID(death-damage:" + error.GetType().Name + ")"); }
    }

    static void CaptureDeathSegments()
    {
        current.deathSegmentRefs.Clear();
        current.deathSegmentGoneFrames.Clear();
        current.hostSegmentTotal = 0;
        if (bossHead == null) return;
        foreach (BashelliskSegment segment in bossHead.Body)
        {
            if (segment == null || object.ReferenceEquals(segment, bossHead)) continue;
            current.deathSegmentRefs.Add(segment);
            current.deathSegmentGoneFrames.Add(-1);
            current.hostSegmentTotal++;
        }
        current.hostSegmentGone = 0;
    }

    static void TrackHostSegmentDeath()
    {
        if (current.deathSegmentRefs.Count == 0)
        {
            CaptureDeathSegments();
            return;
        }
        int gone = 0;
        for (int i = 0; i < current.deathSegmentRefs.Count; i++)
        {
            if (current.deathSegmentGoneFrames[i] < 0 && current.deathSegmentRefs[i] == null)
                current.deathSegmentGoneFrames[i] = current.frames;
            if (current.deathSegmentGoneFrames[i] >= 0) gone++;
        }
        current.hostSegmentGone = gone;
    }

    static void AppendHostParts(float t, BashelliskHeadController head)
    {
        int index = 0;
        Vector3 headPosition = head.transform.position;
        try
        {
            foreach (BashelliskSegment segment in head.Body)
            {
                if (segment == null || object.ReferenceEquals(segment, head)) continue;
                tk2dBaseSprite sprite = segment.sprite;
                if (sprite == null) { index++; continue; }
                Vector3 position = sprite.transform.position;
                Color32 color = sprite.color;
                current.frameSeries.Append("H\t").Append(t.ToString("0.000", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(index.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(position.x.ToString("0.000", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(position.y.ToString("0.000", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(sprite.spriteId.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(sprite.FlipX ? "1" : "0").Append('\t').Append(sprite.FlipY ? "1" : "0").Append('\t')
                    .Append(color.r.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(color.g.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(color.b.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(color.a.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(headPosition.x.ToString("0.000", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(headPosition.y.ToString("0.000", CultureInfo.InvariantCulture)).Append('\n');
                index++;
            }
        }
        catch (Exception) { }
    }

    static void AppendClientParts(float t, AIActor actor)
    {
        List<string[]> parts;
        try { parts = ReadClientParts(actor); } catch (Exception) { return; }
        Vector3 headPosition = actor.transform.position;
        for (int i = 0; i < parts.Count; i++)
        {
            string[] p = parts[i];
            current.frameSeries.Append("C\t").Append(t.ToString("0.000", CultureInfo.InvariantCulture)).Append('\t')
                .Append(i.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(p[0]).Append('\t').Append(p[1]).Append('\t').Append(p[2]).Append('\t')
                .Append(p[3]).Append('\t').Append(p[4]).Append('\t').Append(p[5]).Append('\t')
                .Append(p[6]).Append('\t').Append(p[7]).Append('\t').Append(p[8]).Append('\t')
                .Append(headPosition.x.ToString("0.000", CultureInfo.InvariantCulture)).Append('\t')
                .Append(headPosition.y.ToString("0.000", CultureInfo.InvariantCulture)).Append('\n');
        }
    }

    // ------------------------------------------------------------------ 客机只读观察
    static object PluginInstance()
    {
        Type plugin = FindType("EtgMultiplayer.EtgMultiplayerPlugin");
        if (plugin == null) return null;
        // EtgMultiplayerPlugin.Instance is a public static FIELD, not a property
        // (src/EtgMultiplayerMod.cs:947). GetProperty always returned null here, which made every
        // enemyStates lookup silently empty; read the field directly.
        FieldInfo instance = plugin.GetField("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (instance == null) return null;
        try { return instance.GetValue(null); } catch (Exception) { return null; }
    }

    static Type FindType(string fullName)
    {
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Type type = null;
            try { type = assemblies[i].GetType(fullName, false); } catch (Exception) { }
            if (type != null) return type;
        }
        return null;
    }

    static AIActor FindByGuid(string guid)
    {
        object plugin = PluginInstance();
        if (plugin == null) return null;
        FieldInfo statesField = plugin.GetType().GetField("enemyStates", BindingFlags.Instance | BindingFlags.NonPublic);
        if (statesField == null) return null;
        IDictionary states = statesField.GetValue(plugin) as IDictionary;
        if (states == null) return null;
        foreach (DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            Type stateType = state.GetType();
            FieldInfo actorField = stateType.GetField("actor", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo guidField = stateType.GetField("guid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            AIActor actor = actorField == null ? null : actorField.GetValue(state) as AIActor;
            string stateGuid = guidField == null ? null : guidField.GetValue(state) as string;
            if (actor == null) continue;
            if (!string.IsNullOrEmpty(guid) && !string.Equals(stateGuid, guid, StringComparison.OrdinalIgnoreCase)) continue;
            return actor;
        }
        return null;
    }

    static List<string[]> ReadClientParts(AIActor actor)
    {
        List<string[]> result = new List<string[]>();
        if (actor == null) return result;
        object plugin = PluginInstance();
        if (plugin == null) return result;
        if (replicaFramesField == null)
            replicaFramesField = plugin.GetType().GetField("replicaBodyFrames", BindingFlags.Instance | BindingFlags.NonPublic);
        if (replicaFramesField == null) return result;
        IDictionary frames = replicaFramesField.GetValue(plugin) as IDictionary;
        if (frames == null) return result;
        foreach (DictionaryEntry entry in frames)
        {
            object frame = entry.Value;
            if (frame == null) continue;
            Type frameType = frame.GetType();
            FieldInfo actorField = frameType.GetField("actor", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            AIActor owner = actorField == null ? null : actorField.GetValue(frame) as AIActor;
            if (!object.ReferenceEquals(owner, actor)) continue;
            FieldInfo partsField = frameType.GetField("parts", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            IList parts = partsField == null ? null : partsField.GetValue(frame) as IList;
            if (parts == null) continue;
            for (int i = 0; i < parts.Count; i++)
            {
                object part = parts[i];
                if (part == null) continue;
                Type partType = part.GetType();
                FieldInfo spriteField;
                if (!partSpriteFields.TryGetValue(partType, out spriteField))
                {
                    spriteField = partType.GetField("sprite", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    partSpriteFields[partType] = spriteField;
                }
                tk2dBaseSprite sprite = spriteField == null ? null : spriteField.GetValue(part) as tk2dBaseSprite;
                if (sprite == null) { result.Add(new string[] { "0", "0", "-1", "0", "0", "0", "0", "0", "0" }); continue; }
                Vector3 position = sprite.transform.position;
                Color32 color = sprite.color;
                result.Add(new string[] {
                    position.x.ToString("0.000", CultureInfo.InvariantCulture),
                    position.y.ToString("0.000", CultureInfo.InvariantCulture),
                    sprite.spriteId.ToString(CultureInfo.InvariantCulture),
                    sprite.FlipX ? "1" : "0",
                    sprite.FlipY ? "1" : "0",
                    ((int)color.r).ToString(CultureInfo.InvariantCulture),
                    ((int)color.g).ToString(CultureInfo.InvariantCulture),
                    ((int)color.b).ToString(CultureInfo.InvariantCulture),
                    ((int)color.a).ToString(CultureInfo.InvariantCulture)
                });
            }
            break;
        }
        return result;
    }

    static int CountClientParts(AIActor actor) { return ReadClientParts(actor).Count; }

    static int CountClientPickups()
    {
        int count = 0;
        UnityEngine.Object[] found = UnityEngine.Object.FindObjectsOfType(typeof(AIActor));
        for (int i = 0; i < found.Length; i++)
        {
            AIActor actor = found[i] as AIActor;
            if (actor == null) continue;
            try { if (actor.GetComponent<BashelliskBodyPickupController>() != null) count++; } catch (Exception) { }
        }
        return count;
    }

    static int CountClientDeathObjects()
    {
        int parts, effects;
        CountClientDeathVisuals(out parts, out effects);
        return parts + effects;
    }

    static int CountClientBossPartObjects()
    {
        int count = 0;
        UnityEngine.Object[] sprites = UnityEngine.Object.FindObjectsOfType(typeof(tk2dBaseSprite));
        for (int i = 0; i < sprites.Length; i++)
        {
            tk2dBaseSprite sprite = sprites[i] as tk2dBaseSprite;
            if (sprite != null && sprite.gameObject.name.StartsWith("EtgmBossPart_", StringComparison.Ordinal)) count++;
        }
        return count;
    }

    static void CountClientDeathVisuals(out int parts, out int effects)
    {
        parts = 0; effects = 0;
        UnityEngine.Object[] sprites = UnityEngine.Object.FindObjectsOfType(typeof(tk2dBaseSprite));
        for (int i = 0; i < sprites.Length; i++)
        {
            tk2dBaseSprite sprite = sprites[i] as tk2dBaseSprite;
            if (sprite != null && sprite.gameObject.name.StartsWith("EtgmBashelliskDeath_", StringComparison.Ordinal)) parts++;
        }
        UnityEngine.Object[] systems = UnityEngine.Object.FindObjectsOfType(typeof(ParticleSystem));
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem system = systems[i] as ParticleSystem;
            if (system != null && system.gameObject.name.StartsWith("EtgmBashelliskDeathFx_", StringComparison.Ordinal)) effects++;
        }
    }

    // ------------------------------------------------------------------ 入场反射
    static bool ReadIntroRunning()
    {
        if (bossGeneric == null) return false;
        if (introRunningField == null)
            introRunningField = typeof(GenericIntroDoer).GetField("m_isRunning", BindingFlags.Instance | BindingFlags.NonPublic);
        if (introRunningField == null) return false;
        try { return (bool)introRunningField.GetValue(bossGeneric); } catch (Exception) { return false; }
    }

    static int ReadIntroPhase()
    {
        if (bossGeneric == null) return -1;
        if (introPhaseField == null)
            introPhaseField = typeof(GenericIntroDoer).GetField("m_currentPhase", BindingFlags.Instance | BindingFlags.NonPublic);
        if (introPhaseField == null) return -1;
        try { return Convert.ToInt32(introPhaseField.GetValue(bossGeneric), CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    static float ReadNextSpawnThreshold(float fallback)
    {
        if (bossHead == null) return fallback;
        if (nextSpawnThresholdField == null)
            nextSpawnThresholdField = typeof(BashelliskHeadController).GetField("m_nextSpawnHealthThreshold",
                BindingFlags.Instance | BindingFlags.NonPublic);
        if (nextSpawnThresholdField == null) return fallback;
        try { return (float)nextSpawnThresholdField.GetValue(bossHead); }
        catch (Exception) { return fallback; }
    }

    static int ReadIntroAnimatorCount()
    {
        if (bossGeneric == null) return 0;
        if (introAnimatorsField == null)
            introAnimatorsField = typeof(GenericIntroDoer).GetField("m_animators", BindingFlags.Instance | BindingFlags.NonPublic);
        if (introAnimatorsField == null) return 0;
        try
        {
            IList list = introAnimatorsField.GetValue(bossGeneric) as IList;
            return list == null ? 0 : list.Count;
        }
        catch (Exception) { return 0; }
    }

    static string ClipName(AIAnimator animator)
    {
        if (animator == null) return "-";
        try
        {
            tk2dSpriteAnimator spriteAnimator = animator.spriteAnimator;
            if (spriteAnimator == null || spriteAnimator.CurrentClip == null) return "-";
            return spriteAnimator.CurrentClip.name;
        }
        catch (Exception) { return "-"; }
    }

    // ------------------------------------------------------------------ prefab 发现
    static bool DiscoverBoss()
    {
        StringBuilder scan = new StringBuilder();
        List<string> matches = new List<string>();
        try
        {
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                AIActor candidate = null;
                try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); } catch (Exception) { }
                if (candidate == null) continue;
                BashelliskHeadController head = null;
                BashelliskDeathController death = null;
                GenericIntroDoer intro = null;
                try { head = candidate.GetComponent<BashelliskHeadController>(); } catch (Exception) { }
                if (head == null) continue;
                try { death = candidate.GetComponent<BashelliskDeathController>(); } catch (Exception) { }
                try { intro = candidate.GetComponent<GenericIntroDoer>(); } catch (Exception) { }
                scan.Append(scan.Length > 0 ? ";" : "").Append(candidate.name).Append('(').Append(entry.myGuid)
                    .Append(",death=").Append(death != null ? "1" : "0")
                    .Append(",intro=").Append(intro != null ? "1" : "0")
                    .Append(",segments=").Append(head.segmentPrefabs != null ? head.segmentPrefabs.Count : 0)
                    .Append(')');
                if (death == null) continue;
                matches.Add(entry.myGuid);
            }
        }
        catch (Exception error) { scan.Append(" scan-exception:").Append(error.GetType().Name); }
        prefabScan = scan.ToString();
        if (matches.Count == 0) return false;
        matches.Sort(StringComparer.Ordinal);
        prefabGuid = matches[0];
        AIActor prefab = LoadPrefab(prefabGuid);
        prefabName = prefab != null ? prefab.name : "-";
        if (matches.Count > 1)
            prefabScan = prefabScan + ";ambiguous=" + matches.Count.ToString(CultureInfo.InvariantCulture);
        arenaIdentity = SafeArenaIdentity();
        return true;
    }

    static string SafeArenaIdentity()
    {
        try
        {
            // ProjectileInstanceArenaPlan 是纯函数身份/布局面；ProjectileInstanceArena 是 Unity 半（Enabled）。
            return "requested=" + (ProjectileInstanceArena.Enabled ? "1" : "0")
                + ",matched=" + (ProjectileInstanceArenaPlan.MatchesInstance(InstanceId) ? "1" : "0")
                + ",room=" + ProjectileInstanceArenaPlan.CurrentRoomName()
                + ",size=" + ProjectileInstanceArenaPlan.CurrentWidth().ToString(CultureInfo.InvariantCulture)
                + "x" + ProjectileInstanceArenaPlan.CurrentHeight().ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error) { return "unavailable:" + error.GetType().Name; }
    }

    static AIActor LoadPrefab(string guid)
    {
        try { return EnemyDatabase.GetOrLoadByGuid(guid); } catch (Exception) { return null; }
    }

    static void DestroyHostActor()
    {
        try { if (bossActor != null) UnityEngine.Object.Destroy(bossActor.gameObject); } catch (Exception) { }
        bossActor = null;
        bossHead = null;
        bossGeneric = null;
        bossDeath = null;
    }

    // ------------------------------------------------------------------ 收据 / 事实
    static void WriteReceipt()
    {
        if (current == null) return;
        string testId = string.Equals(current.selector, SelectorFed, StringComparison.Ordinal) ? TestFed : TestNormal;
        current.facts["status"] = current.frames > 0 ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INVALID(window-empty)";
        current.facts["invalidReason"] = invalidReason ?? "null";
        current.facts["windowFrames"] = current.frames.ToString(CultureInfo.InvariantCulture);
        current.facts["hostBodyFirst"] = current.hostBodyFirst.ToString(CultureInfo.InvariantCulture);
        current.facts["hostBodyLast"] = current.hostBodyLast.ToString(CultureInfo.InvariantCulture);
        current.facts["hostBodyPeak"] = current.hostBodyPeak.ToString(CultureInfo.InvariantCulture);
        current.facts["hostPickupPeak"] = current.hostPickupPeak.ToString(CultureInfo.InvariantCulture);
        current.facts["feedSpawnThreshold"] = ReadNextSpawnThreshold(-1f).ToString("0.###", CultureInfo.InvariantCulture);
        current.facts["hostGrowDelta"] = current.hostGrowDelta.ToString(CultureInfo.InvariantCulture);
        current.facts["hostMidPickupSeen"] = current.hostMidPickupSeen ? "true" : "false";
        current.facts["hostBiteOpenSeen"] = current.hostBiteOpenSeen ? "true" : "false";
        current.facts["hostBiteCloseSeen"] = current.hostBiteCloseSeen ? "true" : "false";
        current.facts["hostHealthFirst"] = current.hostHealthFirst.ToString("0.###", CultureInfo.InvariantCulture);
        current.facts["hostHealthAfterFeed"] = current.hostHealthAfterFeed.ToString("0.###", CultureInfo.InvariantCulture);
        current.facts["hostMaxHealth"] = current.hostMaxHealth.ToString("0.###", CultureInfo.InvariantCulture);
        current.facts["hostSegmentTotal"] = current.hostSegmentTotal.ToString(CultureInfo.InvariantCulture);
        current.facts["hostSegmentGone"] = current.hostSegmentGone.ToString(CultureInfo.InvariantCulture);
        current.facts["hostActorGone"] = (bossActor == null) ? "true" : "false";
        current.facts["clientPartFirst"] = current.clientPartFirst.ToString(CultureInfo.InvariantCulture);
        current.facts["clientPartLast"] = current.clientPartLast.ToString(CultureInfo.InvariantCulture);
        current.facts["clientPartPeak"] = current.clientPartPeak.ToString(CultureInfo.InvariantCulture);
        current.facts["clientGrowFrames"] = current.clientGrowFrames.ToString(CultureInfo.InvariantCulture);
        current.facts["clientDeathPartPeak"] = current.clientDeathPartPeak.ToString(CultureInfo.InvariantCulture);
        current.facts["clientDeathParticlePeak"] = current.clientDeathParticlePeak.ToString(CultureInfo.InvariantCulture);
        current.facts["clientPickupPeak"] = current.clientPickupPeak.ToString(CultureInfo.InvariantCulture);
        current.facts["clientResidue"] = current.clientResidue.ToString(CultureInfo.InvariantCulture);
        current.facts["clientHeadSeen"] = current.clientHeadSeen ? "true" : "false";
        current.facts["clientDeathSeen"] = current.clientDeathSeen ? "true" : "false";
        current.facts["introRunningSeen"] = introRunningSeen ? "true" : "false";
        current.facts["introFinishedSeen"] = introFinishedSeen ? "true" : "false";
        current.facts["introPhasePeak"] = introPhasePeak.ToString(CultureInfo.InvariantCulture);
        current.facts["introAnimatorPeak"] = introAnimatorPeak.ToString(CultureInfo.InvariantCulture);

        string[] cells = RealPlayBossPresentationAmmocondaChecks.Cells(current.caseId, role, current.facts);
        string verdict = RealPlayBossPresentationAmmocondaChecks.RoleVerdict(current.caseId, role, current.facts);
        Jw json = new Jw();
        json.Begin();
        json.Number("schema", 1);
        json.Number("issue", Issue);
        json.String("instanceId", InstanceId);
        json.String("testId", testId);
        json.String("selector", current.selector);
        json.String("case", current.caseId);
        json.Number("cycle", current.cycle);
        json.Number("repeatsPlanned", repeats);
        json.String("role", role);
        json.String("peer", string.Equals(role, "A", StringComparison.Ordinal) ? "authority" : "client");
        json.Number("windowFrames", current.frames);
        json.String("prefabGuid", prefabGuid ?? "-");
        json.String("prefabName", prefabName ?? "-");
        json.String("prefabScan", prefabScan ?? "-");
        json.String("arena", arenaIdentity);
        json.String("candidateSha256", productSha);
        json.String("candidatePath", productPath);
        json.String("observation", observation);
        json.String("frameSeries", "ammoconda-" + current.caseId + "-c"
            + current.cycle.ToString(CultureInfo.InvariantCulture) + "-" + role + "-frames.tsv");
        json.Number("fixtureHealth", 100);
        json.Bool("fixtureHealthRequested", false);
        json.Bool("fixtureHealthNoRefill", true);
        json.ObjectBegin("facts");
        foreach (KeyValuePair<string, string> pair in current.facts) json.String(pair.Key, pair.Value);
        json.ObjectEnd();
        json.ArrayBegin("cells");
        for (int i = 0; i + 3 < cells.Length; i += 4)
        {
            json.ObjectBeginRaw();
            json.String("stage", cells[i]);
            json.String("column", cells[i + 1]);
            json.String("expected", cells[i + 2]);
            json.String("observed", cells[i + 3]);
            json.ObjectEnd();
        }
        json.ArrayEnd();
        json.ArrayBegin("uncovered");
        string[] uncovered = RealPlayBossPresentationAmmocondaChecks.UncoveredFor(current.caseId);
        for (int i = 0; i < uncovered.Length; i++) json.StringRaw(uncovered[i]);
        json.ArrayEnd();
        json.String("verdict", verdict);
        json.String("invalidReason", invalidReason ?? "");
        json.End();
        string stem = "ammoconda-" + current.caseId + "-c" + current.cycle.ToString(CultureInfo.InvariantCulture) + "-" + role;
        WriteAllTextAtomic(Path.Combine(windowDir, stem + ".json"), json.Text());
        WriteAllTextAtomic(Path.Combine(windowDir, stem + "-frames.tsv"), current.frameSeries.ToString());
        StringBuilder facts = new StringBuilder();
        facts.Append("key\tvalue\n");
        foreach (KeyValuePair<string, string> pair in current.facts)
            facts.Append(pair.Key).Append('\t').Append(pair.Value).Append('\n');
        WriteAllTextAtomic(Path.Combine(windowDir, stem + "-facts.tsv"), facts.ToString());
    }

    static void WriteAllTextAtomic(string path, string text)
    {
        if (string.IsNullOrEmpty(path)) return;
        string temp = path + ".tmp";
        File.WriteAllText(temp, text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        File.Move(temp, path);
    }

    static void Log(string message)
    {
        runLog.Append(message).Append('\n');
        try { Debug.Log("[etgm-ammoconda] " + message); } catch (Exception) { }
        try
        {
            if (!string.IsNullOrEmpty(windowDir))
                File.AppendAllText(Path.Combine(windowDir, "ammoconda-" + role + "-log.txt"), message + "\n",
                    new UTF8Encoding(false));
        }
        catch (Exception) { }
    }

    static string CommandLineValue(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.Ordinal)) return args[i + 1];
        return null;
    }

    // 极简 JSON 写入器（C#5；无外部依赖）。
    sealed class Jw
    {
        readonly StringBuilder text = new StringBuilder();
        bool first;

        public void Begin() { text.Append("{\n"); first = true; }
        public void End() { text.Append("\n}\n"); }
        void Sep() { if (!first) text.Append(",\n"); first = false; text.Append("  "); }
        public void Number(string name, int value) { Sep(); text.Append(Quote(name)).Append(": ").Append(value.ToString(CultureInfo.InvariantCulture)); }
        public void Bool(string name, bool value) { Sep(); text.Append(Quote(name)).Append(": ").Append(value ? "true" : "false"); }
        public void String(string name, string value) { Sep(); text.Append(Quote(name)).Append(": ").Append(Quote(value)); }
        public void ObjectBegin(string name) { Sep(); text.Append(Quote(name)).Append(": {"); first = true; }
        public void ObjectBeginRaw() { Sep(); text.Append("{"); first = true; }
        public void ObjectEnd() { text.Append("}"); first = false; }
        public void ArrayBegin(string name) { Sep(); text.Append(Quote(name)).Append(": ["); first = true; }
        public void ArrayEnd() { text.Append("]"); first = false; }
        public void StringRaw(string value) { Sep(); text.Append(Quote(value)); }
        public string Text() { return text.ToString(); }
        static string Quote(string value)
        {
            string source = value ?? "";
            StringBuilder b = new StringBuilder("\"");
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c == '\n') b.Append("\\n");
                else if (c == '\r') b.Append("\\r");
                else if (c == '\t') b.Append("\\t");
                else b.Append(c);
            }
            b.Append('"');
            return b.ToString();
        }
    }
}
