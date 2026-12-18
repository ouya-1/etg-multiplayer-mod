using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

// #79 扳机双子 Trigger Twins：双体 / 两种单存活者 / 狂暴 —— 原生观测用例主体。
//
// 票面口径（docs/current/boss-presentation-discovery-20261016.md:208-273）：
//   twins-pair（双体）/ twins-smiley-enraged（Shades 先死，Smiley 单存活）/ twins-shades-enraged（Smiley 先死）。
//   两种存活者分别选择和出结果；单体死亡不能提前清掉另一体血条/演出。
//
// 原生机制（只读核对，不改产品）：
//   * decompiled/BulletBroDeathController.cs:15-21 —— 一具死亡时 GetOtherBro().Enrage()；
//   * decompiled/BroController.cs:115-169 —— EnrageCR：血量低于 enrageHealToPercent 时补到该比例（:122-125）、
//     改写攻击组概率（:126-132 / :171-216）、播 enrageAnim 并藏枪手（:133-134 / :163）、
//     RegisterOverrideColor("BroEnrage") 渐变染色（:142）、enrageVfx / overheadVfx（:145-158）、
//     postEnrageMoveSpeed（:164-167）。
//   * 客户端通道：0x8B EnemyStatus bit4（src/EtgMultiplayerEnemyStatus.cs:36-44,141-157）、
//     0x10 快照 clip 下标 + BroController.enrageAnim 藏枪窗口（src/EtgMultiplayerEnemyVisuals.cs:1009-1024）、
//     0x11 通用敌人移除（src/EtgMultiplayerMod.cs:57/79/83；双子不在 0x1A/0xA4 白名单）。
//
// 本文件自包含：只引用 UnityEngine / Assembly-CSharp / System（产品状态一律反射读），
// 不引用 probe 内部类型，所以编译门可以是一条 csc 单文件命令。
//
// argv 面（probe 注册后转发，一个窗口内多 case 批跑）：
//   cases=<csv>    默认 twins-pair,twins-smiley-enraged,twins-shades-enraged
//   repeats=<n>    默认 3；twins-pair 恒 1 次
//   out=<dir>      窗口输出目录（两端同一目录，用于 plan / ready / kill 屏障文件）
public static class RealPlayBossPresentationTwinsCase
{
    public const string InstanceId = "boss-presentation-twins";
    public const string CasePair = "twins-pair";
    public const string CaseSmileyEnraged = "twins-smiley-enraged";
    public const string CaseShadesEnraged = "twins-shades-enraged";
    public const float PairObserveSeconds = 6f;
    public const float EnrageObserveSeconds = 8f;
    public const float PostIntroSeconds = 2f;
    public const float TeardownSeconds = 6f;
    public const float SettleSeconds = 3f;
    public const float IntroWaitSeconds = 75f;
    public const float PhaseTimeoutSeconds = 12f;
    public const int RetirementMaxFrames = 180;
    public const float SurvivorPreDamageFraction = 0.3f;

    // ---- probe 注册只需要这几个成员 ----
    public static bool Finished { get; private set; }
    public static string LastResult { get; private set; }
    public static bool Active { get { return phase != PhaseIdle && phase != PhaseDone; } }

    const int PhaseIdle = 0, PhaseSpawn = 1, PhaseWaitReplica = 2, PhaseKill = 3,
        PhaseObserve = 4, PhaseFinish = 5, PhaseTeardown = 6, PhaseNext = 7, PhaseDone = 8,
        PhaseIntro = 9, PhasePostIntro = 10, PhaseNextAdvance = 11;

    sealed class TwinAgg
    {
        public string twin, guid;
        public int frames, exists, dead, enraged, gunHidden, gunShown, handHidden, clipEnrageFrames;
        public int goneFrame = -1, firstSeenFrame = -1;
        public int introFrames, introGunHidden, introGunShown, dummyShown, dummyCleared;
        public int bodyVisibleFrames, tintChanges, enrageTintFrames;
        public float prevCr = -1f, prevCg = -1f, prevCb = -1f;
        public float tintBaseCr = -1f, tintBaseCg = -1f, tintBaseCb = -1f;
        public int enrageVfxSpawned, overheadVfxSpawned, enrageVfxLive, overheadVfxLive;
        public int enrageVfxInstance, overheadVfxInstance;
        public bool enrageVfxAuthored, overheadVfxAuthored;
        public string lastClip, lastSources;
        public float healthFirst, healthLast, maxHealth, speedFirst, speedLast;
        public float cr = -1f, cg = -1f, cb = -1f, ca = -1f;
        public bool colorSampled;
        public string behaviorBefore = "-", behaviorAfter = "-";
    }

    static int phase = PhaseIdle;
    static string role = "A";
    static string outDir, sharedDir, receiptDir;
    static readonly List<string> caseQueue = new List<string>();
    static string[] allCases = new string[] { CasePair, CaseSmileyEnraged, CaseShadesEnraged };
    static int repeats = 3;
    static int queueIndex = -1;
    static string caseId = null;
    static int caseRepeat = 1;
    static int frame;
    static float now, lastNow, phaseSeconds;
    static int phaseFrameStart;
    static string lastRoleReadyPath, lastKillPath, lastDonePath;
    static StringBuilder rows;
    static readonly TwinAgg[] agg = new TwinAgg[2];
    static string planScan = "-";
    static string invalidReason = null;
    // introRunningSeen = GenericIntroDoer.m_isRunning (BossFrame.flags bit0) after the first death.
    // GameManager.IsBossIntro is true for the *initial* native intro, so it must not feed this flag.
    static bool playerDownSeen, introRunningSeen, killedSurvivor;
    static int waitReplicaLogs, teardownLogs, teardownResidual = -1, observeLogs, introLogs;
    static int lastClientBodyVfx, lastClientOverheadVfx;
    static int killFrame = -1;
    static float killSeconds;
    static string deadTwinKey, survivorKey;
    static int survivorKeptFrames;
    static int lastBossBars, lastBossSegments;
    static float lastBossFraction = -1f;
    static float survivorHealthBefore = -1f, survivorMaxHealth = -1f;
    static string survivorEnrageAnim = null, survivorEnrageRootClip = null, survivorBehaviorBefore = "-", survivorBehaviorAfter = "-";
    static float survivorHealFraction = 0.5f, survivorPostSpeed = -1f;
    static readonly List<string> closedCases = new List<string>();
    static readonly StringBuilder runLog = new StringBuilder();
    static AIActor cachedSmileyPrefab, cachedShadesPrefab;
    static FieldInfo overrideSourcesField, isEnragedField, shouldEnrageField, handsField, haversField;
    static readonly string[] planCache = new string[2];
    static string planCachePath;
    static DateTime planCacheStamp;
    static FieldInfo genericRunningField;
    static bool introTriggered, introCompleted, introStarted;
    static int clientNativeIntroFrames;
    static readonly List<string> audioEvents = new List<string>();
    static long audioObservedAtStart, audioFailuresAtStart;
    static bool nativeObserversInstalled;

    public static void Reset()
    {
        phase = PhaseIdle; role = "A"; outDir = null; sharedDir = null; receiptDir = null; caseQueue.Clear(); queueIndex = -1;
        caseId = null; caseRepeat = 1; frame = 0; phaseSeconds = 0f; phaseFrameStart = 0;
        lastNow = 0f; rows = null; agg[0] = null; agg[1] = null; planScan = "-";
        introTriggered = false; introCompleted = false; introStarted = false; clientNativeIntroFrames = 0;
        audioEvents.Clear(); audioObservedAtStart = ProductAudioCounter("authoredAudioObserved");
        audioFailuresAtStart = ProductAudioCounter("authoredAudioPlaybackFailures");
        invalidReason = null; playerDownSeen = false; introRunningSeen = false; killedSurvivor = false;
        killFrame = -1; killSeconds = 0f; deadTwinKey = null; survivorKey = null; survivorKeptFrames = 0;
        lastBossBars = 0; lastBossSegments = 0; lastBossFraction = -1f;
        survivorHealthBefore = -1f; survivorMaxHealth = -1f; survivorEnrageAnim = null; survivorEnrageRootClip = null;
        survivorBehaviorBefore = "-"; survivorBehaviorAfter = "-";
        survivorHealFraction = 0.5f; survivorPostSpeed = -1f;
        closedCases.Clear(); runLog.Length = 0; cachedSmileyPrefab = null; cachedShadesPrefab = null;
        Finished = false; LastResult = null;
    }

    public static void Begin(string peerRole, string casesCsv, int requestedRepeats, string outputDirectory)
    {
        Reset();
        role = string.IsNullOrEmpty(peerRole) ? "A" : peerRole;
        repeats = requestedRepeats < 1 ? 1 : requestedRepeats;
        outDir = outputDirectory;
        sharedDir = Path.Combine(outDir, "twins");
        receiptDir = Path.Combine(Path.Combine(outDir, role), "twins");
        if (!string.IsNullOrEmpty(casesCsv))
        {
            string[] parts = casesCsv.Split(',');
            allCases = new string[parts.Length];
            for (int i = 0; i < parts.Length; i++) allCases[i] = parts[i].Trim();
        }
        for (int i = 0; i < allCases.Length; i++)
        {
            string id = allCases[i];
            if (string.IsNullOrEmpty(id)) continue;
            int times = string.Equals(id, CasePair, StringComparison.Ordinal) ? 1 : repeats;
            for (int n = 0; n < times; n++) caseQueue.Add(id);
        }
        if (!string.IsNullOrEmpty(sharedDir)) Directory.CreateDirectory(sharedDir);
        if (!string.IsNullOrEmpty(receiptDir)) Directory.CreateDirectory(receiptDir);
        Log("BEGIN role=" + role + " cases=" + string.Join(",", allCases)
            + " repeats=" + repeats.ToString(CultureInfo.InvariantCulture)
            + " queue=" + caseQueue.Count.ToString(CultureInfo.InvariantCulture));
        AdvanceCase();
    }

    public static void Step()
    {
        if (phase == PhaseIdle || phase == PhaseDone) return;
        now = Time.unscaledTime;
        float dt = now - lastNow;
        if (dt < 0f) dt = 0f;
        if (dt > 0.25f) dt = 0.25f;
        lastNow = now;
        frame++;
        phaseSeconds += dt;
        if (phase == PhaseKill || phase == PhaseObserve || phase == PhaseIntro || phase == PhasePostIntro)
            EnsureUnpaused();
        try
        {
            switch (phase)
            {
                case PhaseSpawn: TickSpawn(); break;
                case PhaseWaitReplica: TickWaitReplica(); break;
                case PhaseIntro: TickIntro(); break;
                case PhasePostIntro: TickPostIntro(); break;
                case PhaseKill: TickKill(); SampleBoth(); break;
                case PhaseObserve: TickObserve(); break;
                case PhaseFinish: TickFinish(); break;
                case PhaseTeardown: TickTeardown(); break;
                case PhaseNext: TickNext(); break;
                case PhaseNextAdvance: TickNextAdvance(); break;
            }
        }
        catch (Exception error)
        {
            Fail("exception:" + error.GetType().Name + ":" + error.Message);
        }
    }

    // Staging guard, not a product verdict: GameManager.OnApplicationFocus pauses the game when
    // the window loses focus and PreventPausing is clear, which registers a 0x "_GameManager"
    // multiplier while the two windows are running side by side (t32: dead=smiley, then
    // timeScale=0 for the whole observation window and EnrageCR never advanced). Resuming clears
    // that multiplier through the native path; nothing about the product's own gate is changed.
    static void EnsureUnpaused()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || !gm.IsPaused) return;
            if (!string.Equals(role, "A", StringComparison.Ordinal)) return;
            gm.Unpause();
            Log("STAGING resumed paused game timeScale=" + Time.timeScale.ToString("0.000", CultureInfo.InvariantCulture));
        }
        catch (Exception error) { Log("STAGING resume failed " + error.GetType().Name); }
    }

    static void RecoverFrozenClock()
    {
        try
        {
            EnsureUnpaused();
            if (Time.timeScale > 0.0001f) return;
            FieldInfo sources = typeof(BraveTime).GetField("m_sources", BindingFlags.Static | BindingFlags.NonPublic);
            System.Collections.IList owners = sources == null ? null : sources.GetValue(null) as System.Collections.IList;
            bool anyAlive = false;
            if (owners != null)
                for (int i = 0; i < owners.Count; i++)
                {
                    GameObject owner = owners[i] as GameObject;
                    if (owner != null) { anyAlive = true; break; }
                }
            if (anyAlive)
            {
                Log("CLOCK still frozen with a live owner: sources=" + BraveTimeSources()
                    + " timeScale=" + Time.timeScale.ToString("0.000", CultureInfo.InvariantCulture));
                return;
            }
            BraveTime.ClearAllMultipliers();
            Log("CLOCK recovered stale multipliers from destroyed owners; timeScale="
                + Time.timeScale.ToString("0.000", CultureInfo.InvariantCulture));
        }
        catch (Exception error) { Log("CLOCK recovery failed " + error.GetType().Name); }
    }

    static void AdvanceCase()
    {
        RecoverFrozenClock();
        queueIndex++;
        if (queueIndex >= caseQueue.Count)
        {
            phase = PhaseDone;
            Finished = true;
            LastResult = "twins-presentation cases=" + closedCases.Count.ToString(CultureInfo.InvariantCulture)
                + " invalid=" + (invalidReason == null ? "-" : invalidReason);
            Log("DONE " + LastResult);
            return;
        }
        caseId = caseQueue[queueIndex];
        caseRepeat = 1;
        for (int i = 0; i < queueIndex; i++)
            if (string.Equals(caseQueue[i], caseId, StringComparison.Ordinal)) caseRepeat++;
        deadTwinKey = null; survivorKey = null;
        killFrame = -1; survivorKeptFrames = 0; killedSurvivor = false;
        playerDownSeen = false; introRunningSeen = false; invalidReason = null; waitReplicaLogs = 0;
        teardownLogs = 0; teardownResidual = -1; observeLogs = 0; introLogs = 0;
        lastClientBodyVfx = 0; lastClientOverheadVfx = 0;
        // Per-case state: a case that inherits `introTriggered` from the previous one skips
        // TriggerSequence entirely (t12 case 2 logged "INTRO complete" with no trigger and no intro
        // clip at all), which also leaves the doer's gun/hand hide override set.
        introTriggered = false; introCompleted = false; introStarted = false; clientNativeIntroFrames = 0;
        audioEvents.Clear(); audioObservedAtStart = ProductAudioCounter("authoredAudioObserved");
        audioFailuresAtStart = ProductAudioCounter("authoredAudioPlaybackFailures");
        // Bar and tint baselines are per case: `lastBossBars` otherwise carries the PREVIOUS case's
        // peak (t12 case 2 read bars=4/segments=4 from case 1 plus the new pair), and the sampled
        // tint would start from the previous case's body.
        lastBossBars = 0; lastBossSegments = 0; lastBossFraction = -1f;
        survivorHealthBefore = -1f; survivorMaxHealth = -1f; survivorEnrageAnim = null; survivorEnrageRootClip = null;
        survivorBehaviorBefore = "-"; survivorBehaviorAfter = "-";
        survivorHealFraction = 0.5f; survivorPostSpeed = -1f;
        rows = new StringBuilder();
        rows.Append("frame\trole\ttwin\tguid\texists\tisDead\tisEnraged\thealth\tmaxHealth\tspeed")
            .Append("\tclip\tenrageAnim\tgunShown\thandShown\tcolorRGBA\toverrideSources")
            .Append("\tbossBars\tbossSegments\tbossFraction\tintroRunning\tplayerDown\n");
        agg[0] = NewAgg("smiley"); agg[1] = NewAgg("shades");
        if (string.Equals(caseId, CaseSmileyEnraged, StringComparison.Ordinal))
        {
            deadTwinKey = "shades"; survivorKey = "smiley";
        }
        else if (string.Equals(caseId, CaseShadesEnraged, StringComparison.Ordinal))
        {
            deadTwinKey = "smiley"; survivorKey = "shades";
        }
        string suffix = "-" + caseRepeat.ToString(CultureInfo.InvariantCulture);
        lastRoleReadyPath = Path.Combine(sharedDir, "twins-" + caseId + suffix + "-" + role + "-ready.ok");
        lastKillPath = Path.Combine(sharedDir, "twins-" + caseId + suffix + "-kill.tsv");
        lastDonePath = Path.Combine(sharedDir, "twins-" + caseId + suffix + "-" + role + "-done.ok");
        phase = string.Equals(role, "A", StringComparison.Ordinal) ? PhaseSpawn : PhaseWaitReplica;
        phaseSeconds = 0f;
        Log("CASE-START " + caseId + " repeat=" + caseRepeat.ToString(CultureInfo.InvariantCulture)
            + " dead=" + (deadTwinKey == null ? "none" : deadTwinKey));
    }

    static TwinAgg NewAgg(string twin)
    {
        TwinAgg a = new TwinAgg();
        a.twin = twin; a.guid = "-"; a.lastClip = "-"; a.lastSources = "-";
        return a;
    }

    // ------------------------------------------------------------------ spawn
    static void TickSpawn()
    {
        string[] guids = ReadPlanGuids();
        if (guids == null)
        {
            if (string.Equals(role, "A", StringComparison.Ordinal))
            {
                DiscoverPrefabs();
                if (cachedSmileyPrefab == null || cachedShadesPrefab == null) { Fail("INVALID(prefab-unresolved)"); return; }
                if (string.Equals(cachedSmileyPrefab.EnemyGuid, cachedShadesPrefab.EnemyGuid, StringComparison.OrdinalIgnoreCase))
                {
                    Fail("INVALID(prefab-ambiguous)");
                    return;
                }
                WritePlan();
                guids = ReadPlanGuids();
                if (guids == null) { Fail("INVALID(plan-write)"); return; }
            }
            else { Timeout("plan"); return; }
        }
        if (!string.Equals(role, "A", StringComparison.Ordinal))
        {
            // The peer mirrors the pair through the host's SPAWN records; do not spend a bounded
            // respawn window on an empty wait that the host has not started yet.
            phase = PhaseWaitReplica; phaseSeconds = 0f;
            return;
        }
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
        {
            Fail("INVALID(spawn-dungeon) gm=" + (gm == null ? "null" : "ok")
                + " dungeon=" + (gm == null || gm.Dungeon == null ? "null" : "ok"));
            return;
        }
        RoomHandler room = gm.Dungeon.data.Entrance;
        if (room == null) { Fail("INVALID(spawn-entrance)"); return; }
        IntVector2 baseCell = room.area.basePosition;
        AIActor smileyPrefab = cachedSmileyPrefab != null ? cachedSmileyPrefab : LoadPrefab(guids[0]);
        AIActor shadesPrefab = cachedShadesPrefab != null ? cachedShadesPrefab : LoadPrefab(guids[1]);
        if (smileyPrefab == null || shadesPrefab == null) { Fail("INVALID(prefab-load)"); return; }
        AIActor smiley = null, shades = null;
        try
        {
            smiley = AIActor.Spawn(smileyPrefab, baseCell + new IntVector2(4, 3), room, true,
                AIActor.AwakenAnimationType.Default, false);
        }
        catch (Exception error) { Fail("INVALID(spawn-smiley):" + error.GetType().Name + ":" + error.Message); return; }
        try
        {
            shades = AIActor.Spawn(shadesPrefab, baseCell + new IntVector2(8, 3), room, true,
                AIActor.AwakenAnimationType.Default, false);
        }
        catch (Exception error) { Fail("INVALID(spawn-shades):" + error.GetType().Name + ":" + error.Message); return; }
        if (smiley == null || shades == null) { Fail("INVALID(spawn)"); return; }
        // 原生战斗姿的枪/手基线：空 reason 的公开重载 = BaseValue=!value + ClearOverrides
        // （decompiled/AIShooter.cs:355-370 / :381-396）。AIActor.Spawn 种出来的两具没有开场序列，
        // 会留着 BulletBrosIntroDoer 那次性登记的藏枪 override（decompiled/BulletBrosIntroDoer.cs:41-48）；
        // 不归一化的话"狂暴期藏枪 / 结束恢复"永远看不到恢复。这是夹具归一化，不是改产品。
        NormalizeGunAndHand(smiley);
        NormalizeGunAndHand(shades);
        // Native AIActor.OnEngaged (decompiled/AIActor.cs:2477-2537) is what registers the boss bar
        // into GameUIBossHealthController. ObjectVisibilityManager only engages non-boss actors, so a
        // boss becomes engaged on its first damage event. A staged arena that never damages the boss
        // therefore keeps m_healthHavers empty and the bar reads 0/1 segments (t9). Flip the same
        // native flag the first hit would flip; the boss's own behavior/sprite/health is untouched.
        Engage(smiley, "smiley");
        Engage(shades, "shades");
        Log("SPAWN smiley=" + smiley.name + " shades=" + shades.name + " cell=" + baseCell.x + "," + baseCell.y);
        phase = PhaseWaitReplica; phaseSeconds = 0f;
    }

    static void WritePlan()
    {
        StringBuilder plan = new StringBuilder();
        plan.Append("schema\t1\n");
        plan.Append("smiley\t").Append(cachedSmileyPrefab.EnemyGuid).Append('\t').Append(cachedSmileyPrefab.name).Append('\n');
        plan.Append("shades\t").Append(cachedShadesPrefab.EnemyGuid).Append('\t').Append(cachedShadesPrefab.name).Append('\n');
        plan.Append("cases\t").Append(string.Join(",", allCases)).Append('\n');
        plan.Append("repeats\t").Append(repeats.ToString(CultureInfo.InvariantCulture)).Append('\n');
        plan.Append("scan\t").Append(planScan).Append('\n');
        WriteAllTextAtomic(Path.Combine(sharedDir, "twins-plan.tsv"), plan.ToString());
        Log("PLAN " + planScan);
    }

    static void Engage(AIActor actor, string twin)
    {
        if (actor == null) return;
        try
        {
            if (!actor.HasBeenEngaged) actor.HasBeenEngaged = true;
            Log("ENGAGE " + twin + " engaged=" + (actor.HasBeenEngaged ? 1 : 0)
                + " isBoss=" + (actor.healthHaver != null && actor.healthHaver.IsBoss ? 1 : 0)
                + " hasBar=" + (actor.healthHaver != null && actor.healthHaver.HasHealthBar ? 1 : 0));
        }
        catch (Exception error) { Log("ENGAGE " + twin + " failed " + error.GetType().Name); }
    }

    static void NormalizeGunAndHand(AIActor actor)
    {
        if (actor == null) return;
        try { if (actor.aiShooter != null) actor.aiShooter.ToggleGunAndHandRenderers(true, ""); }
        catch (Exception) { }
    }

    // ------------------------------------------------------------------ wait replicas
    static void TickWaitReplica()
    {
        string[] guids = ReadPlanGuids();
        if (guids == null) { Timeout("plan-read"); return; }
        int smileyCount = ActorsForGuid(guids[0]).Count;
        int shadesCount = ActorsForGuid(guids[1]).Count;
        bool both = smileyCount >= 1 && shadesCount >= 1;
        // A silent wait is indistinguishable from "the host never registered the pair" and from
        // "the client never built the replicas". Sample the counts so the failing side is visible.
        if (waitReplicaLogs < 6 && (int)(phaseSeconds) > waitReplicaLogs)
        {
            waitReplicaLogs++;
            Log("WAIT-REPLICA " + guids[0] + "=" + smileyCount + " " + guids[1] + "=" + shadesCount
                + " states=" + EnemyStateCount() + " t=" + phaseSeconds.ToString("0.0", CultureInfo.InvariantCulture));
        }
        if (both && !File.Exists(lastRoleReadyPath)) WriteAllTextAtomic(lastRoleReadyPath, "ready\n");
        bool peerReady = true;
        if (string.Equals(role, "A", StringComparison.Ordinal))
            peerReady = File.Exists(Path.Combine(sharedDir, "twins-" + caseId + "-"
                + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-B-ready.ok"));
        if (both && peerReady) { phase = PhaseIntro; phaseSeconds = 0f; phaseFrameStart = frame; }
        else Timeout("replicas");
    }

    // The authority enters the real GenericIntroDoer; the client only observes its mirrored actors.
    static void TickIntro()
    {
        SampleBoth();
        string[] guids = ReadPlanGuids();
        if (guids == null) { Timeout("intro-plan"); return; }
        if (IntroControllerRunning(guids) && !string.Equals(role, "A", StringComparison.Ordinal)) clientNativeIntroFrames++;
        if (string.Equals(role, "A", StringComparison.Ordinal))
        {
            if (!introTriggered)
            {
                List<AIActor> actors = ActorsForGuid(guids[0]);
                if (actors.Count == 0) { Timeout("intro-owner"); return; }
                GenericIntroDoer intro = actors[0].GetComponent<GenericIntroDoer>();
                if (intro == null) { Fail("INVALID(intro-missing)"); return; }
                // Native gate: FrameDelayedTriggerSequence yield-breaks when PreventPausing is set
                // (decompiled/GenericIntroDoer.cs:539), so m_isRunning never flips and the whole
                // authored intro silently skips - while the 0x multiplier it would have registered
                // is not the only possible source. Record the gate and every live multiplier source.
                Log("INTRO gate preventPausing=" + (GameManager.Instance.PreventPausing ? 1 : 0)
                    + " isBossIntro=" + (GameManager.IsBossIntro ? 1 : 0)
                    + " timeScale=" + Time.timeScale.ToString("0.000", CultureInfo.InvariantCulture)
                    + " running=" + (GenericRunning(intro) ? 1 : 0)
                    + " sources=" + BraveTimeSources());
                intro.TriggerSequence(GameManager.Instance.PrimaryPlayer);
                introTriggered = true;
                Log("INTRO trigger native=" + actors[0].name);
            }
            GenericIntroDoer running = ActorsForGuid(guids[0]).Count > 0
                ? ActorsForGuid(guids[0])[0].GetComponent<GenericIntroDoer>() : null;
            if (running == null)
            {
                // The previous case's teardown can still be settling when a fresh spawn registers.
                // One bounded respawn keeps this a staging retry, not a product verdict.
                if (phaseSeconds < 3f) return;
                int n = ActorsForGuid(guids[0]).Count + ActorsForGuid(guids[1]).Count;
                if (n == 0 && string.Equals(role, "A", StringComparison.Ordinal))
                {
                    Log("INTRO-RESPAWN previous case retired the pair before this intro");
                    phase = PhaseSpawn; phaseSeconds = 0f; phaseFrameStart = frame;
                    return;
                }
                Timeout("intro-owner-gone"); return;
            }
            if (genericRunningField == null)
                genericRunningField = typeof(GenericIntroDoer).GetField("m_isRunning", BindingFlags.Instance | BindingFlags.NonPublic);
            bool active = genericRunningField != null && (bool)genericRunningField.GetValue(running);
            // `FrameDelayedTriggerSequence` sets m_isRunning one frame (and one 0x multiplier) after
            // the trigger (decompiled/GenericIntroDoer.cs:537-566,:637). Reading "not running" in
            // that gap declared the intro complete before it ever ran, and the whole observation
            // window then ran inside the intro's 0x time scale (t16: timeScale=0.000 for the rest of
            // the window, IsBossIntro=1). Wait for the start edge first.
            if (introTriggered && active && !introStarted)
                Log("INTRO running phase=" + IntroPhaseName(running) + " bro=" + BroIntroState(running));
            if (introTriggered && active) introStarted = true;
            if (introStarted && active && introLogs < 8 && phaseSeconds > 1f + introLogs * 2f)
            {
                introLogs++;
                Log("INTRO running phase=" + IntroPhaseName(running) + " bro=" + BroIntroState(running)
                    + " sources=" + BraveTimeSources());
            }
            if (introTriggered && introStarted && !active)
            {
                introCompleted = true;
                Log("INTRO complete phase=" + IntroPhaseName(running)
                    + " timeScale=" + Time.timeScale.ToString("0.000", CultureInfo.InvariantCulture)
                    + " gameIntro=" + (GameManager.IsBossIntro ? 1 : 0));
                WriteAllTextAtomic(Path.Combine(sharedDir, "twins-" + caseId + "-"
                    + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-intro-done.ok"), "done" + (char)10);
                Log("INTRO complete");
            }
            else if (phaseSeconds > 75f)
            {
                Fail(introStarted ? "INVALID(timeout:intro-finish)" : "INVALID(timeout:intro-start)");
                return;
            }
            else return;
        }
        else
        {
            if (File.Exists(Path.Combine(sharedDir, "twins-" + caseId + "-"
                + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-intro-done.ok"))) introCompleted = true;
            // The authority's native intro runs the authored BossCard coroutine (its own ~1.5 s of
            // invariant time plus the phase countdowns), so the peer cannot use the generic
            // per-phase timeout here: that reported INVALID(timeout:peer-intro) at 12 s while the
            // authority was still legitimately inside m_isRunning (t19).
            else if (phaseSeconds > IntroWaitSeconds) { Timeout("peer-intro"); return; }
            else return;
        }
        phase = PhasePostIntro;
        phaseSeconds = 0f; phaseFrameStart = frame;
    }

    static void TickPostIntro()
    {
        // The authored intro ends only AFTER GenericIntroDoer.m_isRunning flips: EndIntro clears the
        // dummy and restores the gun/hand. Sample that recovery for a short fixed window on both
        // peers instead of judging it from the intro phase alone.
        SampleBoth();
        if (phaseSeconds >= PostIntroSeconds)
        {
            phase = deadTwinKey == null ? PhaseObserve : PhaseKill;
            phaseSeconds = 0f; phaseFrameStart = frame;
        }
    }

    // GenericIntroDoer.m_isRunning is the native entrance flag (BossFrame.flags bit0).
    static bool IntroControllerRunning(string[] guids)
    {
        if (guids == null) return false;
        if (genericRunningField == null)
            genericRunningField = typeof(GenericIntroDoer).GetField("m_isRunning", BindingFlags.Instance | BindingFlags.NonPublic);
        if (genericRunningField == null) return false;
        for (int i = 0; i < guids.Length; i++)
        {
            List<AIActor> actors = ActorsForGuid(guids[i]);
            for (int a = 0; a < actors.Count; a++)
            {
                if (actors[a] == null) continue;
                GenericIntroDoer intro = actors[a].GetComponent<GenericIntroDoer>();
                if (intro != null && (bool)genericRunningField.GetValue(intro)) return true;
            }
        }
        return false;
    }

    static void SampleBoth()
    {
        string[] guids = ReadPlanGuids();
        if (guids == null) return;
        SampleTwin(0, guids[0], "smiley");
        SampleTwin(1, guids[1], "shades");
    }

    // ------------------------------------------------------------------ kill
    static void TickKill()
    {
        if (!string.Equals(role, "A", StringComparison.Ordinal))
        {
            if (File.Exists(lastKillPath))
            {
                ReadKillSignal();
                killFrame = frame; // local receive timestamp; peer frame clocks are not comparable
                phase = PhaseObserve; phaseSeconds = 0f; phaseFrameStart = frame;
            }
            else Timeout("kill-signal");
            return;
        }
        string[] guids = ReadPlanGuids();
        if (guids == null) { Timeout("plan-read"); return; }
        List<AIActor> smiley = ActorsForGuid(guids[0]);
        List<AIActor> shades = ActorsForGuid(guids[1]);
        if (smiley.Count < 1 || shades.Count < 1) { Timeout("kill-actors"); return; }
        if (deadTwinKey == null)
        {
            killFrame = frame; killSeconds = now;
            WriteKillSignal("none", -1f);
            phase = PhaseObserve; phaseSeconds = 0f; phaseFrameStart = frame;
            return;
        }
        AIActor deadActor = string.Equals(deadTwinKey, "smiley", StringComparison.Ordinal) ? smiley[0] : shades[0];
        AIActor survivorActor = string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? smiley[0] : shades[0];
        try
        {
            HealthHaver health = survivorActor.healthHaver;
            float max = health.GetMaxHealth();
            float target = max * SurvivorPreDamageFraction;
            float current = health.GetCurrentHealth();
            if (current > target + 1f)
                health.ApplyDamage(current - target, Vector2.zero, "etgm-twins-case",
                    CoreDamageTypes.None, DamageCategory.Normal);
            survivorMaxHealth = max;
            survivorHealthBefore = health.GetCurrentHealth();
        }
        catch (Exception) { }
        try
        {
            BroController bro = survivorActor.GetComponent<BroController>();
            if (bro != null)
            {
                survivorEnrageAnim = bro.enrageAnim;
                survivorEnrageRootClip = ResolveAuthoredRootClip(survivorActor, survivorEnrageAnim);
                survivorHealFraction = bro.enrageHealToPercent;
                survivorPostSpeed = bro.postEnrageMoveSpeed;
            }
        }
        catch (Exception) { }
        survivorBehaviorBefore = BehaviorSignature(survivorActor);
        CaptureSurvivorVfxPrefabs(survivorActor);
        // TSV, not space-delimited: the authored overhead prefab name contains a space
        // ("VFX_Bullet_Bro_Rage 2"), which t25's space parser confused with the body VFX.
        string vfxText = "body\t" + survivorBodyVfxName + "\noverhead\t" + survivorOverheadVfxName
            + "\nenrageAnim\t" + (string.IsNullOrEmpty(survivorEnrageAnim) ? "-" : survivorEnrageAnim)
            + "\nhealTo\t" + survivorHealFraction.ToString("0.###", CultureInfo.InvariantCulture)
            + "\npostSpeed\t" + survivorPostSpeed.ToString("0.###", CultureInfo.InvariantCulture)
            + "\nmaxHealth\t" + survivorMaxHealth.ToString("0.###", CultureInfo.InvariantCulture) + (char)10;
        WriteAllTextAtomic(Path.Combine(sharedDir, "twins-" + caseId + "-"
            + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-vfx-plan.tsv"), vfxText);
        try
        {
            deadActor.healthHaver.ApplyDamage(999999f, Vector2.zero, "etgm-twins-case",
                CoreDamageTypes.None, DamageCategory.Normal);
        }
        catch (Exception error) { Fail("kill-failed:" + error.GetType().Name); return; }
        killFrame = frame; killSeconds = now;
        WriteKillSignal(deadTwinKey, survivorHealthBefore);
        Log("KILL timeScale=" + Time.timeScale.ToString("0.00", CultureInfo.InvariantCulture)
            + " gameIntro=" + (GameManager.IsBossIntro ? 1 : 0)
            + " preventPausing=" + (GameManager.Instance != null && GameManager.Instance.PreventPausing ? 1 : 0)
            + " dead=" + deadTwinKey + " survivor=" + survivorKey
            + " survivorHealthBefore=" + survivorHealthBefore.ToString("0.###", CultureInfo.InvariantCulture)
            + " deadSub=" + DeathSubscription(deadActor) + " survivorSub=" + DeathSubscription(survivorActor)
            + " bros=" + LiveBroCount() + " survivorGate=" + BroGate(survivorActor)
            + " enrageRoot=" + survivorEnrageRootClip + " sources=" + BraveTimeSources());
        phase = PhaseObserve; phaseSeconds = 0f; phaseFrameStart = frame;
    }

    // PlayUntilFinished accepts a directional name ("enrage"), but the root animator reports
    // its resolved authored clip ("anger" here). Follow DirectionalAnimation.GetInfo instead of
    // comparing the public field with the root clip name.
    static string ResolveAuthoredRootClip(AIActor actor, string authored)
    {
        if (actor == null || actor.aiAnimator == null || string.IsNullOrEmpty(authored)) return null;
        if (actor.aiAnimator.spriteAnimator != null
            && actor.aiAnimator.spriteAnimator.GetClipByName(authored) != null) return authored;
        try
        {
            FieldInfo other = typeof(AIAnimator).GetField("OtherAnimations", BindingFlags.Instance | BindingFlags.Public);
            List<AIAnimator.NamedDirectionalAnimation> named = other == null ? null
                : other.GetValue(actor.aiAnimator) as List<AIAnimator.NamedDirectionalAnimation>;
            if (named == null) return null;
            for (int i = 0; i < named.Count; i++)
            {
                if (named[i] == null || named[i].anim == null
                    || !string.Equals(named[i].name, authored, StringComparison.OrdinalIgnoreCase)
                    || named[i].anim.Type == DirectionalAnimation.DirectionType.None) continue;
                List<string> names = new List<string>();
                for (int angle = -180; angle <= 180; angle += 15)
                {
                    DirectionalAnimation.Info info = named[i].anim.GetInfo((float)angle);
                    if (info != null && !string.IsNullOrEmpty(info.name) && !names.Contains(info.name)) names.Add(info.name);
                }
                return string.Join("|", names.ToArray());
            }
        }
        catch (Exception error) { Log("CLIP-RESOLVE " + error.GetType().Name + ":" + error.Message); }
        return null;
    }

    static bool AuthoredClipPlaying(AIActor actor, string authored, string rootClip)
    {
        if (actor == null || string.IsNullOrEmpty(authored)) return false;
        try { if (actor.aiAnimator != null && actor.aiAnimator.IsPlaying(authored)) return true; }
        catch (Exception) { }
        if (string.IsNullOrEmpty(rootClip) || actor.aiAnimator == null
            || actor.aiAnimator.spriteAnimator == null || actor.aiAnimator.spriteAnimator.CurrentClip == null)
            return false;
        string actual = actor.aiAnimator.spriteAnimator.CurrentClip.name;
        string[] names = rootClip.Split('|');
        for (int i = 0; i < names.Length; i++)
            if (string.Equals(actual, names[i], StringComparison.Ordinal)) return true;
        return false;
    }

    static void ReadKillSignal()
    {
        string[] lines = File.ReadAllLines(lastKillPath);
        for (int i = 0; i < lines.Length; i++)
        {
            string[] pair = lines[i].Split('\t');
            if (pair.Length != 2) continue;
            if (pair[0] == "survivorHealthBefore")
                float.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out survivorHealthBefore);
        }
    }

    static void WriteKillSignal(string dead, float healthBefore)
    {
        StringBuilder text = new StringBuilder();
        text.Append("deadTwin\t").Append(dead == null ? "none" : dead).Append('\n');
        text.Append("survivorHealthBefore\t").Append(healthBefore.ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
        text.Append("killSeconds\t").Append(killSeconds.ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
        WriteAllTextAtomic(lastKillPath, text.ToString());
    }

    // ------------------------------------------------------------------ observe
    static void TickObserve()
    {
        string[] guids = ReadPlanGuids();
        if (guids == null) { Timeout("plan-read"); return; }
        if (!string.Equals(role, "A", StringComparison.Ordinal)) { ReadVfxPlan(); ReadSurvivorPlan(); }
        SampleBoth();
        // Staging clock: EnrageCR advances on BraveTime.DeltaTime and the authored intro owns a
        // 0x time-scale multiplier, so a leftover freeze shows up here rather than in the clip.
        if (observeLogs < 6 && (int)phaseSeconds > observeLogs * 2)
        {
            observeLogs++;
            Log("OBSERVE t=" + phaseSeconds.ToString("0.0", CultureInfo.InvariantCulture)
                + " timeScale=" + Time.timeScale.ToString("0.000", CultureInfo.InvariantCulture)
                + " unscaledDelta=" + (Time.unscaledDeltaTime * 1000f).ToString("0.0", CultureInfo.InvariantCulture) + "ms"
                + " gameIntro=" + (GameManager.IsBossIntro ? 1 : 0)
                + " preventPausing=" + (GameManager.Instance != null && GameManager.Instance.PreventPausing ? 1 : 0)
                + " gate=" + BroGate(LiveSurvivor()));
        }
        float window = deadTwinKey == null ? PairObserveSeconds : EnrageObserveSeconds;
        if (phaseSeconds >= window)
        {
            if (survivorKey != null)
            {
                int slot = string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? 0 : 1;
                List<AIActor> actors = ActorsForGuid(guids[slot]);
                if (actors.Count > 0) survivorBehaviorAfter = BehaviorSignature(actors[0]);
            }
            phase = PhaseFinish; phaseSeconds = 0f; phaseFrameStart = frame;
        }
    }

    static void SampleTwin(int slot, string guid, string twin)
    {
        TwinAgg a = agg[slot];
        if (a == null) return;
        a.frames++;
        List<AIActor> actors = ActorsForGuid(guid);
        AIActor actor = actors.Count > 0 ? actors[0] : null;
        bool exists = actor != null;
        bool isDead = false;
        float health = -1f, maxHealth = -1f, speed = -1f;
        string clip = "-", enrageAnim = "-", sources = "-";
        int gunShown = -1, handShown = -1;
        float cr = -1f, cg = -1f, cb = -1f, ca = -1f;
        bool enraged = false;
        if (exists)
        {
            a.exists++;
            if (a.firstSeenFrame < 0) a.firstSeenFrame = frame;
            try
            {
                HealthHaver hh = actor.healthHaver;
                if (hh != null)
                {
                    health = hh.GetCurrentHealth();
                    maxHealth = hh.GetMaxHealth();
                    isDead = hh.IsDead;
                }
            }
            catch (Exception) { }
            try { speed = actor.MovementSpeed; } catch (Exception) { }
            if (actor.sprite != null && actor.sprite.renderer != null && actor.sprite.renderer.enabled) a.bodyVisibleFrames++;
            string spriteClip = "-", aiClip = "-";
            try
            {
                tk2dSpriteAnimator animator = actor.GetComponent<tk2dSpriteAnimator>();
                if (animator == null) animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
                if (animator != null && animator.CurrentClip != null) spriteClip = animator.CurrentClip.name;
            }
            catch (Exception) { }
            try
            {
                AIAnimator ai = actor.aiAnimator;
                if (ai != null && ai.spriteAnimator != null && ai.spriteAnimator.CurrentClip != null)
                    aiClip = ai.spriteAnimator.CurrentClip.name;
            }
            catch (Exception) { }
            // The product drives the replica body through its pose animator, the native intro drives
            // aiAnimator. Take whichever one is actually playing the authored intro so "the client
            // never reached intro" and "the client plays it on the other animator" stay distinct.
            clip = aiClip != "-" ? aiClip : spriteClip;
            // The replica draws the streamed clip now (its local animator is off during native
            // intro playback); the authority has a real animator and must be read from it.
            if (!string.Equals(role, "A", StringComparison.Ordinal))
            {
                string streamedClip = StreamedClipName(actor);
                if (!string.IsNullOrEmpty(streamedClip)) clip = streamedClip;
            }
            try
            {
                BroController bro = actor.GetComponent<BroController>();
                if (bro != null)
                {
                    if (!string.IsNullOrEmpty(bro.enrageAnim)) enrageAnim = bro.enrageAnim;
                    if (isEnragedField == null)
                        isEnragedField = typeof(BroController).GetField("m_isEnraged", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (shouldEnrageField == null)
                        shouldEnrageField = typeof(BroController).GetField("m_shouldEnrage", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (isEnragedField != null)
                    {
                        object value = isEnragedField.GetValue(bro);
                        enraged = value is bool && (bool)value;
                    }
                    if (!enraged && shouldEnrageField != null)
                    {
                        object pending = shouldEnrageField.GetValue(bro);
                        enraged = pending is bool && (bool)pending;
                    }
                }
            }
            catch (Exception) { }
            bool enrageClipPlaying = AuthoredClipPlaying(actor, enrageAnim,
                survivorEnrageRootClip != null ? survivorEnrageRootClip : ResolveAuthoredRootClip(actor, enrageAnim));
            try
            {
                gunShown = GunRenderersShown(actor) ? 1 : 0;
                handShown = HandRenderersShown(actor) ? 1 : 0;
            }
            catch (Exception) { }
            try
            {
                tk2dBaseSprite body = actor.sprite;
                if (body != null && body.renderer != null && body.renderer.material != null)
                {
                    Color tint = body.renderer.material.GetColor("_OverrideColor");
                    cr = tint.r; cg = tint.g; cb = tint.b; ca = tint.a;
                }
            }
            catch (Exception) { }
            try { sources = OverrideSources(actor); } catch (Exception) { }
            try
            {
                if (string.Equals(clip, "intro", StringComparison.Ordinal))
                {
                    a.introFrames++;
                    if (gunShown == 0) a.introGunHidden++;
                }
                else if (a.introFrames > 0 && gunShown == 1) a.introGunShown++;
                BulletBrosIntroDoer intro = actor.GetComponent<BulletBrosIntroDoer>();
                if (intro != null && intro.shadowDummy != null)
                {
                    bool shown = intro.shadowDummy.renderer != null && intro.shadowDummy.renderer.enabled;
                    if (shown) a.dummyShown++; else if (a.dummyShown > 0) a.dummyCleared++;
                }
                if (enrageClipPlaying) a.enrageTintFrames++;
                // BroController lerps `_OverrideColor` over enrageAnimTime (1 s), so a per-frame
                // 0.02 threshold can never fire (t27: 192 raw changes, 0 counted). Compare against
                // the last *committed* colour and advance the reference only when the drift is
                // real: a gradual lerp accumulates, a static colour stays at zero.
                if (cr >= 0f && a.tintBaseCr >= 0f &&
                    (Mathf.Abs(cr - a.tintBaseCr) > .02f || Mathf.Abs(cg - a.tintBaseCg) > .02f
                     || Mathf.Abs(cb - a.tintBaseCb) > .02f))
                {
                    a.tintChanges++;
                    a.tintBaseCr = cr; a.tintBaseCg = cg; a.tintBaseCb = cb;
                }
                BroController bro = actor.GetComponent<BroController>();
                if (bro != null)
                {
                    FieldInfo bodyField = typeof(BroController).GetField("m_enrageVfx", BindingFlags.Instance | BindingFlags.NonPublic);
                    FieldInfo overheadField = typeof(BroController).GetField("m_overheadVfxInstance", BindingFlags.Instance | BindingFlags.NonPublic);
                    GameObject body = bodyField == null ? null : bodyField.GetValue(bro) as tk2dBaseSprite == null ? null : (bodyField.GetValue(bro) as tk2dBaseSprite).gameObject;
                    GameObject overhead = overheadField == null ? null : overheadField.GetValue(bro) as GameObject;
                    // Client replay is product-owned; frozen BroController has no native VFX fields.
                    if (!string.Equals(role, "A", StringComparison.Ordinal))
                    {
                        body = InstanceAlive(lastClientBodyVfx);
                        overhead = InstanceAlive(lastClientOverheadVfx);
                    }
                    if (body != null) { a.enrageVfxLive++; a.enrageVfxInstance = body.GetInstanceID(); }
                    if (overhead != null) { a.overheadVfxLive++; a.overheadVfxInstance = overhead.GetInstanceID(); }
                }
            }
            catch (Exception error) { Log("SAMPLE-VISUAL " + error.GetType().Name); }
            if (survivorKey != null && string.Equals(twin, survivorKey, StringComparison.Ordinal)) survivorKeptFrames++;
        }
        else if (a.firstSeenFrame >= 0 && a.goneFrame < 0)
        {
            a.goneFrame = frame;
        }
        // Never evaluate absent-actor defaults as a clip match: t13 counted a destroyed brother.
        if (isDead) a.dead++;
        if (exists)
        {
            if (enraged) a.enraged++;
            bool enrageShown = AuthoredClipPlaying(actor, enrageAnim,
                survivorEnrageRootClip != null ? survivorEnrageRootClip : ResolveAuthoredRootClip(actor, enrageAnim));
            if (!enrageShown && !string.Equals(role, "A", StringComparison.Ordinal))
                enrageShown = ReplicaDisplayingClip(actor,
                    survivorEnrageRootClip != null ? survivorEnrageRootClip : ResolveAuthoredRootClip(actor, enrageAnim));
            if (enrageShown) a.clipEnrageFrames++;
            if (gunShown == 0) a.gunHidden++;
            if (gunShown == 1) a.gunShown++;
            if (handShown == 0) a.handHidden++;
        }
        a.lastClip = clip; a.lastSources = sources;
        if (health >= 0f) { if (a.healthFirst < 0f) a.healthFirst = health; a.healthLast = health; }
        if (maxHealth > 0f) a.maxHealth = maxHealth;
        if (speed >= 0f) { if (a.speedFirst < 0f) a.speedFirst = speed; a.speedLast = speed; }
        if (cr >= 0f)
        {
            a.prevCr = a.cr; a.prevCg = a.cg; a.prevCb = a.cb;
            a.cr = cr; a.cg = cg; a.cb = cb; a.ca = ca; a.colorSampled = true;
            if (a.tintBaseCr < 0f) { a.tintBaseCr = cr; a.tintBaseCg = cg; a.tintBaseCb = cb; }
        }
        try
        {
            // Only count an entrance *after* the kill signal: the authored first entrance is expected.
            if (killFrame >= 0 && IntroControllerRunning(ReadPlanGuids())) introRunningSeen = true;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player != null && player.healthHaver != null && player.healthHaver.IsDead) playerDownSeen = true;
        }
        catch (Exception) { }
        int bars = 0, segments = 0;
        float fraction = -1f;
        try { ReadBossBars(out bars, out segments, out fraction); } catch (Exception) { }
        if (bars > 0 || segments > 0) { lastBossBars = bars; lastBossSegments = segments; lastBossFraction = fraction; }
        rows.Append(frame.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(role).Append('\t').Append(twin).Append('\t').Append(guid).Append('\t')
            .Append(exists ? "1" : "0").Append('\t').Append(isDead ? "1" : "0").Append('\t')
            .Append(enraged ? "1" : "0").Append('\t')
            .Append(TwinsRules.Num(health)).Append('\t').Append(TwinsRules.Num(maxHealth)).Append('\t')
            .Append(TwinsRules.Num(speed)).Append('\t').Append(clip).Append('\t').Append(enrageAnim).Append('\t')
            .Append(gunShown.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(handShown.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(TwinsRules.Num(cr)).Append(',').Append(TwinsRules.Num(cg)).Append(',')
            .Append(TwinsRules.Num(cb)).Append(',').Append(TwinsRules.Num(ca)).Append('\t')
            .Append(sources).Append('\t')
            .Append(bars.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(segments.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(TwinsRules.Num(fraction)).Append('\t')
            .Append(introRunningSeen ? "1" : "0").Append('\t').Append(playerDownSeen ? "1" : "0").Append('\n');
    }

    // ------------------------------------------------------------------ finish / teardown / next
    static void TickFinish()
    {
        // The receipt is the observation record: write it before the fixture's own cleanup kill,
        // which deregisters the last boss bar (decompiled/GameUIBossHealthController.cs:219-236).
        WriteReceipt();
        if (string.Equals(role, "A", StringComparison.Ordinal) && !killedSurvivor)
        {
            killedSurvivor = true;
            if (survivorKey != null)
            {
                string[] guids = ReadPlanGuids();
                if (guids != null)
                {
                    int slot = string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? 0 : 1;
                    List<AIActor> survivor = ActorsForGuid(guids[slot]);
                    if (survivor.Count > 0)
                    {
                        try
                        {
                            survivor[0].healthHaver.ApplyDamage(999999f, Vector2.zero, "etgm-twins-case-finish",
                                CoreDamageTypes.None, DamageCategory.Normal);
                        }
                        catch (Exception) { }
                    }
                }
            }
        }
        WriteAllTextAtomic(lastDonePath, "done\n");
        phase = PhaseTeardown; phaseSeconds = 0f; phaseFrameStart = frame;
    }

    static void TickTeardown()
    {
        string[] guids = ReadPlanGuids();
        bool none = true;
        if (guids != null)
            none = ActorsForGuid(guids[0]).Count == 0 && ActorsForGuid(guids[1]).Count == 0;
        if (string.Equals(role, "A", StringComparison.Ordinal))
        {
            try { DespawnAll(guids); } catch (Exception) { }
            if (none || phaseSeconds > 4f) { phase = PhaseNext; phaseSeconds = 0f; }
            return;
        }
        // B: mirror only. If the authority's native cleanup is still running, wait it out within the
        // bounded window instead of racing into the next case.
        // The client only loses a replica through the product's removal channel, and that removal is
        // produced by the authority's own sweep. Teardown is staging, not an acceptance criterion:
        // the dead brother's retirement is judged by `retirement.deadBrother` inside the observation
        // window, so a residual replica here must be recorded, not turned into a blocking failure
        // that also kills the remaining cases in the same window.
        teardownResidual = guids == null ? -1
            : ActorsForGuid(guids[0]).Count + ActorsForGuid(guids[1]).Count;
        if (none || phaseSeconds > TeardownSeconds)
        {
            if (!none) Log("TEARDOWN residual=" + teardownResidual + " states=" + EnemyStateCount()
                + " seconds=" + phaseSeconds.ToString("0.0", CultureInfo.InvariantCulture));
            phase = PhaseNext; phaseSeconds = 0f;
        }
    }

    static void TickNext()
    {
        closedCases.Add(caseId);
        Log("CASE-DONE " + caseId + " repeat=" + caseRepeat.ToString(CultureInfo.InvariantCulture));
        // Cross-peer gate: the authority must not start the next case while the peer is still
        // sampling its own receipt (the peer's removal channel and its post-intro window run on
        // its own clock). Advance only once both sides have written their done marker.
        string suffix = "-" + caseRepeat.ToString(CultureInfo.InvariantCulture);
        string peerDone = Path.Combine(sharedDir, "twins-" + caseId + suffix + "-"
            + (string.Equals(role, "A", StringComparison.Ordinal) ? "B" : "A") + "-done.ok");
        if (!File.Exists(peerDone))
        {
            if (phaseSeconds > PhaseTimeoutSeconds)
            {
                Log("CASE-ADVANCE peer-done-missing case=" + caseId + " peer=" + Path.GetFileName(peerDone));
                phase = PhaseNextAdvance;
            }
            return;
        }
        phase = PhaseNextAdvance;
    }

    static void TickNextAdvance()
    {
        // Settle before the next case: the previous bodies were destroyed this frame, and the
        // native intro doer pairs itself through StaticReferenceManager.AllBros. Spawning while a
        // destroyed bro is still registered makes the doer pick a dead body and silently skip the
        // authored intro clip (t13 case 2).
        if (LiveBroCount() > 0 && phaseSeconds < SettleSeconds) return;
        AdvanceCase();
        phaseSeconds = 0f;
    }

    static string IntroPhaseName(GenericIntroDoer intro)
    {
        if (intro == null) return "-";
        try
        {
            FieldInfo phase = typeof(GenericIntroDoer).GetField("m_currentPhase", BindingFlags.Instance | BindingFlags.NonPublic);
            if (phase == null) return "unknown";
            return phase.GetValue(intro).ToString();
        }
        catch (Exception error) { return "err:" + error.GetType().Name; }
    }

    // Read the native BulletBrosIntroDoer's own references: `Update` pairs the two bros and
    // `DoIntro` is stuck waiting for `IsIntroFinished` if either reference is still missing.
    static string BroIntroState(GenericIntroDoer intro)
    {
        if (intro == null) return "-";
        try
        {
            BulletBrosIntroDoer doer = intro.GetComponent<BulletBrosIntroDoer>();
            if (doer == null) return "no-doer";
            FieldInfo smiley = typeof(BulletBrosIntroDoer).GetField("m_smiley", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo shades = typeof(BulletBrosIntroDoer).GetField("m_shades", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo initialized = typeof(BulletBrosIntroDoer).GetField("m_initialized", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo finished = typeof(BulletBrosIntroDoer).GetField("m_finished", BindingFlags.Instance | BindingFlags.NonPublic);
            string smileyName = smiley == null ? "?" : ((smiley.GetValue(doer) as AIAnimator) == null ? "null" : "set");
            string shadesName = shades == null ? "?" : ((shades.GetValue(doer) as AIAnimator) == null ? "null" : "set");
            return "initialized=" + (initialized != null && (bool)initialized.GetValue(doer) ? 1 : 0)
                + " finished=" + (finished != null && (bool)finished.GetValue(doer) ? 1 : 0)
                + " smiley=" + smileyName + " shades=" + shadesName
                + " doerEnabled=" + (doer.enabled ? 1 : 0)
                + " doerActive=" + (doer.gameObject.activeInHierarchy ? 1 : 0)
                + " bros=" + LiveBroCount();
        }
        catch (Exception error) { return "err:" + error.GetType().Name; }
    }

    static FieldInfo genericRunningField2;
    static bool GenericRunning(GenericIntroDoer intro)
    {
        if (intro == null) return false;
        if (genericRunningField2 == null)
            genericRunningField2 = typeof(GenericIntroDoer).GetField("m_isRunning", BindingFlags.Instance | BindingFlags.NonPublic);
        return genericRunningField2 != null && (bool)genericRunningField2.GetValue(intro);
    }

    // Every game object currently holding a BraveTime multiplier, with its value. A 0x entry that
    // nobody expected is the whole reason Time.timeScale stayed 0 (t15).
    static string BraveTimeSources()
    {
        try
        {
            System.Reflection.FieldInfo sources = typeof(BraveTime).GetField("m_sources", BindingFlags.Static | BindingFlags.NonPublic);
            System.Reflection.FieldInfo multipliers = typeof(BraveTime).GetField("m_multipliers", BindingFlags.Static | BindingFlags.NonPublic);
            if (sources == null || multipliers == null) return "unreadable";
            System.Collections.IList owners = sources.GetValue(null) as System.Collections.IList;
            System.Collections.IList values = multipliers.GetValue(null) as System.Collections.IList;
            if (owners == null || values == null) return "none";
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < owners.Count; i++)
            {
                GameObject owner = owners[i] as GameObject;
                if (text.Length > 0) text.Append('|');
                text.Append(owner == null ? "<destroyed>" : owner.name);
                text.Append('=').Append(((float)values[i]).ToString("0.###", CultureInfo.InvariantCulture));
            }
            return text.Length == 0 ? "none" : text.ToString();
        }
        catch (Exception error) { return "err:" + error.GetType().Name; }
    }

    static AIActor LiveSurvivor()
    {
        if (string.IsNullOrEmpty(survivorKey)) return null;
        string[] guids = ReadPlanGuids();
        if (guids == null) return null;
        int slot = string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? 0 : 1;
        List<AIActor> actors = ActorsForGuid(guids[slot]);
        return actors.Count > 0 ? actors[0] : null;
    }

    // Live (non-destroyed) BroController instances registered natively.
    static int LiveBroCount()
    {
        int live = 0;
        try
        {
            for (int i = 0; i < StaticReferenceManager.AllBros.Count; i++)
            {
                BroController bro = StaticReferenceManager.AllBros[i];
                if (bro != null && bro.gameObject != null) live++;
            }
        }
        catch (Exception) { }
        return live;
    }

    // Native enrage gate: `BroController.Update` starts EnrageCR only when
    // `m_shouldEnrage && behaviorSpeculator.IsInterruptable`
    // (decompiled/BroController.cs:80-88). Log all three so a missing enrage is attributable.
    // `BulletBroDeathController.Start` subscribes `healthHaver.OnDeath` to call the other bro's
    // `Enrage()` (decompiled/BulletBroDeathController.cs:7-21). If the component or the
    // subscription is missing, `m_shouldEnrage` can never become true and the enrage never starts.
    static string DeathSubscription(AIActor actor)
    {
        if (actor == null) return "-";
        try
        {
            bool controller = actor.GetComponent<BulletBroDeathController>() != null;
            // HealthHaver.OnDeath is a field-like event, so only += / -= is legal from outside;
            // read the backing delegate field to count subscribers without touching the subscription.
            FieldInfo backing = typeof(HealthHaver).GetField("OnDeath",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Delegate handlers = backing == null || actor.healthHaver == null
                ? null : backing.GetValue(actor.healthHaver) as Delegate;
            int subscribers = handlers == null ? 0 : handlers.GetInvocationList().Length;
            return (controller ? "ctl" : "noctl") + ":onDeath" + subscribers.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error) { return "err:" + error.GetType().Name; }
    }

    static string BroGate(AIActor actor)
    {
        if (actor == null) return "-";
        try
        {
            BroController bro = actor.GetComponent<BroController>();
            if (bro == null) return "no-bro";
            if (shouldEnrageField == null)
                shouldEnrageField = typeof(BroController).GetField("m_shouldEnrage", BindingFlags.Instance | BindingFlags.NonPublic);
            if (isEnragedField == null)
                isEnragedField = typeof(BroController).GetField("m_isEnraged", BindingFlags.Instance | BindingFlags.NonPublic);
            object pending = shouldEnrageField == null ? null : shouldEnrageField.GetValue(bro);
            object enraged = isEnragedField == null ? null : isEnragedField.GetValue(bro);
            bool interruptable = actor.behaviorSpeculator != null && actor.behaviorSpeculator.IsInterruptable;
            return "should=" + ((pending is bool && (bool)pending) ? 1 : 0)
                + " isEnraged=" + ((enraged is bool && (bool)enraged) ? 1 : 0)
                + " interruptable=" + (interruptable ? 1 : 0);
        }
        catch (Exception error) { return "err:" + error.GetType().Name; }
    }

    static void DespawnAll(string[] guids)
    {
        if (guids == null) return;
        // Clearing here is what the native intro would have done in its own cleanup. Destroying the
        // owner first leaves an entry whose source is gone, and ClearMultiplier can never remove it
        // (t16: `sources=<destroyed>=0` kept Time.timeScale at 0 for every later case).
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = ActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i] == null || actors[i].gameObject == null) continue;
                // Finish the native death route instead of only destroying the object: EndBossState
                // deregisters the boss bar (decompiled/HealthHaver.cs:965-990), and the authored
                // intro's cleanup clears its own 0x multiplier. Destroy() alone skips both, which is
                // why later cases measured bars=4 and a permanently frozen clock (t20).
                try
                {
                    if (actors[i].healthHaver != null && actors[i].healthHaver.IsBoss
                        && actors[i].healthHaver.HasHealthBar)
                        actors[i].healthHaver.EndBossState(false);
                }
                catch (Exception) { }
                GenericIntroDoer intro = actors[i].GetComponent<GenericIntroDoer>();
                try { if (intro != null) intro.StopAllCoroutines(); } catch (Exception) { }
                try { BraveTime.ClearMultiplier(actors[i].gameObject); } catch (Exception) { }
                if (intro != null)
                {
                    GameManager.IsBossIntro = false;
                    if (GameManager.Instance != null) GameManager.Instance.PreventPausing = false;
                }
                UnityEngine.Object.Destroy(actors[i].gameObject);
            }
        }
    }

    static void Timeout(string what)
    {
        if (phaseSeconds < PhaseTimeoutSeconds) return;
        Fail("INVALID(timeout:" + what + ")");
    }

    static void Fail(string reason)
    {
        invalidReason = reason;
        Log("FAIL " + reason + " phase=" + phase.ToString(CultureInfo.InvariantCulture));
        try
        {
            WriteAllTextAtomic(Path.Combine(receiptDir, "twins-" + (caseId == null ? "plan" : caseId)
                + "-" + role + "-failed.txt"), reason + "\n");
        }
        catch (Exception) { }
        phase = PhaseDone; Finished = true; LastResult = reason;
    }

    // ------------------------------------------------------------------ receipt
    static long ProductVisualCounter(string name)
    {
        try
        {
            object plugin = PluginInstance();
            if (plugin == null) return -1;
            FieldInfo field = plugin.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return field == null ? -2 : Convert.ToInt64(field.GetValue(plugin), CultureInfo.InvariantCulture);
        }
        catch (Exception) { return -3; }
    }

    static void WriteReceipt()
    {
        string[] guids = ReadPlanGuids();
        TwinsJson json = new TwinsJson();
        json.BeginObject(null);
        json.Number("schema", 1);
        json.Number("issue", 79);
        json.String("instanceId", InstanceId);
        json.String("case", caseId);
        json.Number("repeat", caseRepeat);
        json.String("role", role);
        json.String("peer", string.Equals(role, "A", StringComparison.Ordinal) ? "authority" : "client");
        json.String("deadTwin", deadTwinKey == null ? "none" : deadTwinKey);
        json.String("survivorTwin", survivorKey == null ? "none" : survivorKey);
        json.String("prefabScan", planScan);
        json.Bool("autoEngage", false);
        json.Number("killFrame", killFrame);
        json.Number("survivorKeptFrames", survivorKeptFrames);
        json.Number("survivorHealthBefore", survivorHealthBefore);
        json.Number("survivorMaxHealth", survivorMaxHealth);
        json.String("survivorEnrageAnim", survivorEnrageAnim);
        json.String("survivorEnrageRootClip", survivorEnrageRootClip);
        json.Number("survivorHealFraction", survivorHealFraction);
        json.Number("survivorPostSpeed", survivorPostSpeed);
        json.String("survivorBehaviorBefore", survivorBehaviorBefore);
        json.String("survivorBehaviorAfter", survivorBehaviorAfter);
        json.Number("bossBars", lastBossBars);
        json.Number("bossSegments", lastBossSegments);
        json.Number("bossFraction", lastBossFraction);
        json.Bool("introRunning", introRunningSeen);
        json.Bool("introTriggered", introTriggered);
        json.Bool("introCompleted", introCompleted);
        json.Number("clientNativeIntroFrames", clientNativeIntroFrames);
        // Staging observation, not a judgement: replicas still tracked when teardown gave up.
        json.Number("teardownResidual", teardownResidual);
        json.Number("audioObservedDelta", (int)Math.Min(int.MaxValue,
            ProductAudioCounter("authoredAudioObserved") - audioObservedAtStart));
        json.Number("audioPlaybackFailuresDelta", (int)Math.Min(int.MaxValue,
            ProductAudioCounter("authoredAudioPlaybackFailures") - audioFailuresAtStart));
        json.BeginArray("audioEvents");
        for (int i = 0; i < audioEvents.Count; i++) json.String(null, audioEvents[i]);
        json.End();
        json.Bool("playerDown", playerDownSeen);
        json.String("guids", guids == null ? "-" : guids[0] + "," + guids[1]);
        // runner 不转发自定义 argv，候选身份由 wrapper 经环境变量交给驱动（同 #78 的口径）。
        json.String("candidateSha256", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA"));
        json.String("candidatePath", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_PATH"));
        json.Number("productVisualReceived", ProductVisualCounter("bossActorVisualReceived"));
        json.Number("productVisualBodySpawned", ProductVisualCounter("bossActorVisualBodySpawned"));
        json.Number("productVisualOverheadSpawned", ProductVisualCounter("bossActorVisualOverheadSpawned"));
        json.Number("productVisualDropped", ProductVisualCounter("bossActorVisualDropped"));
        json.BeginArray("aggregates");
        for (int i = 0; i < 2; i++)
        {
            TwinAgg a = agg[i];
            json.BeginObject(null);
            json.String("twin", a.twin);
            json.String("guid", a.guid);
            json.Number("frames", a.frames);
            json.Number("existsFrames", a.exists);
            json.Number("deadFrames", a.dead);
            json.Number("enragedFrames", a.enraged);
            json.Number("clipEnrageFrames", a.clipEnrageFrames);
            json.Number("introFrames", a.introFrames);
            json.Number("introGunHiddenFrames", a.introGunHidden);
            json.Number("introGunShownFrames", a.introGunShown);
            json.Number("dummyShownFrames", a.dummyShown);
            json.Number("dummyClearedFrames", a.dummyCleared);
            json.Number("bodyVisibleFrames", a.bodyVisibleFrames);
            json.Number("tintChanges", a.tintChanges);
            json.Number("enrageTintFrames", a.enrageTintFrames);
            json.Number("enrageVfxSpawned", a.enrageVfxSpawned);
            json.Number("overheadVfxSpawned", a.overheadVfxSpawned);
            json.Number("enrageVfxLiveFrames", a.enrageVfxLive);
            json.Number("overheadVfxLiveFrames", a.overheadVfxLive);
            json.Number("enrageVfxInstance", a.enrageVfxInstance);
            json.Number("overheadVfxInstance", a.overheadVfxInstance);
            json.Bool("enrageVfxAuthored", a.enrageVfxAuthored);
            json.Bool("overheadVfxAuthored", a.overheadVfxAuthored);
            json.Number("gunHiddenFrames", a.gunHidden);
            json.Number("gunShownFrames", a.gunShown);
            json.Number("handHiddenFrames", a.handHidden);
            json.Number("goneFrame", a.goneFrame);
            json.Number("firstSeenFrame", a.firstSeenFrame);
            json.String("clip", a.lastClip);
            json.String("overrideSources", a.lastSources);
            json.Number("healthFirst", a.healthFirst);
            json.Number("healthLast", a.healthLast);
            json.Number("maxHealth", a.maxHealth);
            json.Number("speedFirst", a.speedFirst);
            json.Number("speedLast", a.speedLast);
            json.Number("colorR", a.cr);
            json.Number("colorG", a.cg);
            json.Number("colorB", a.cb);
            json.Number("colorA", a.ca);
            json.End();
        }
        json.End();
        if (rows != null)
        {
            try
            {
                string tsv = Path.Combine(receiptDir, "twins-" + caseId + "-"
                    + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-" + role + ".tsv");
                WriteAllTextAtomic(tsv, rows.ToString());
            }
            catch (Exception) { }
        }
        List<TwinsCheck> checks = BuildChecks(guids);
        json.BeginArray("checks");
        for (int i = 0; i < checks.Count; i++) json.Check(checks[i]);
        json.End();
        json.BeginArray("uncovered");
        json.Uncovered(new TwinsUncovered("enrage-vfx",
            "channel-absent: 0xAD 白名单不含 BroController 的 enrageVfx / overheadVfx，客机无通道可观测"));
        json.Uncovered(new TwinsUncovered("enrage-audio",
            "channel-absent: 0xBF 只捕获四处动画 callsite，脚本直发与专属狂暴事件不在捕获面"));
        json.Uncovered(new TwinsUncovered("color-lerp-shape",
            "0x8B bit4 只送终值色（src/EtgMultiplayerEnemyStatus.cs:141-157），渐变形态不判"));
        json.Uncovered(new TwinsUncovered("post-enrage-speed-on-client",
            "客机只有位置流这一间接量，移动速度不单列判据"));
        json.End();
        bool passed = checks.Count > 0;
        for (int i = 0; i < checks.Count; i++) if (!checks[i].equal) passed = false;
        json.String("verdict", invalidReason != null ? "INVALID" : (passed ? "PASS" : "FAIL"));
        json.String("invalidReason", invalidReason);
        json.String("candidateSourceNote", "twins-native-window");
        json.End();
        string receiptPath = Path.Combine(receiptDir, "twins-" + caseId + "-"
            + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-" + role + ".json");
        WriteAllTextAtomic(receiptPath, json.Done());
        Log("RECEIPT " + Path.GetFileName(receiptPath) + " verdict=" + (passed ? "PASS" : "FAIL"));
    }

    static List<TwinsCheck> BuildChecks(string[] guids)
    {
        List<TwinsCheck> checks = new List<TwinsCheck>();
        if (invalidReason != null) return checks;
        TwinAgg smiley = agg[0], shades = agg[1];
        TwinAgg dead = deadTwinKey == null ? null
            : (string.Equals(deadTwinKey, "smiley", StringComparison.Ordinal) ? smiley : shades);
        TwinAgg survivor = survivorKey == null ? null
            : (string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? smiley : shades);
        int replicas = (smiley != null && smiley.exists > 0 ? 1 : 0) + (shades != null && shades.exists > 0 ? 1 : 0);
        bool guidsDistinct = guids != null && !string.Equals(guids[0], guids[1], StringComparison.OrdinalIgnoreCase);
        // Judged from the sampled snapshot taken while both bodies were alive. A live read here
        // races the fixture's own cleanup kill (t12 single-survivor read segments=1 bars=0).
        int bars = lastBossBars, segments = lastBossSegments;
        bool authority = string.Equals(role, "A", StringComparison.Ordinal);
        checks.Add(TwinsRules.BodiesBothPeers(replicas, replicas, guidsDistinct ? 2 : 1, guidsDistinct));
        // 原生 CombinedBar：两具都在时是两条；第一具死后原生会注销那一具（m_healthHavers 变 1），
        // 但 barSprites 仍是 2 段 —— 所以 pair.bars 只在控制档判，单存活档判的是 singleSurvivor.barSegments。
        if (deadTwinKey == null) checks.Add(TwinsRules.BarsBothPeers(bars, bars, segments, segments));
        else checks.Add(TwinsRules.PairBarsAfterFirstDeath(bars, segments));
        if (deadTwinKey != null && survivor != null && dead != null)
        {
            checks.Add(TwinsRules.SingleSurvivorBar(segments, 2));
            checks.Add(TwinsRules.SurvivorAlive(survivor.dead == 0, survivor.dead == 0));
            if (authority)
            {
                checks.Add(TwinsRules.EnrageClip(survivor.lastClip, survivorEnrageAnim,
                    survivor.clipEnrageFrames, survivor.frames));
                checks.Add(TwinsRules.EnrageHeal(survivorHealthBefore, survivor.healthLast,
                    survivorMaxHealth > 0f ? survivorMaxHealth : survivor.maxHealth, survivorHealFraction));
                checks.Add(TwinsRules.EnrageGunHand(survivor.gunHidden, survivor.gunShown));
                checks.Add(TwinsRules.EnrageTintTransition(survivor.tintChanges,
                    survivor.enrageTintFrames, survivor.ca));
                checks.Add(TwinsRules.EnrageVfx(survivor.enrageVfxAuthored, survivor.overheadVfxAuthored,
                    survivor.enrageVfxSpawned, survivor.enrageVfxLive,
                    survivor.overheadVfxSpawned, survivor.overheadVfxLive));
                checks.Add(TwinsRules.EnrageMoveSpeed(survivor.speedFirst, survivor.speedLast, survivorPostSpeed, true));
                checks.Add(TwinsRules.EnrageBehavior(
                    !string.Equals(survivorBehaviorBefore, survivorBehaviorAfter, StringComparison.Ordinal),
                    survivorBehaviorBefore, survivorBehaviorAfter));
            }
            else
            {
                checks.Add(TwinsRules.ClientClip(survivor.lastClip, survivorEnrageAnim, survivor.clipEnrageFrames));
                checks.Add(TwinsRules.ClientEnrageVfx(survivor.enrageVfxLive, survivor.overheadVfxLive,
                    survivor.enrageVfxAuthored, survivor.overheadVfxAuthored));
            }
            int framesToRetire = dead.goneFrame < 0 || killFrame < 0 ? RetirementMaxFrames + 1 : dead.goneFrame - killFrame;
            checks.Add(TwinsRules.Retirement(dead.dead > 0 || dead.goneFrame >= 0, dead.goneFrame >= 0,
                survivor.exists > 0, framesToRetire, RetirementMaxFrames));
        }
        checks.Add(TwinsRules.NoIntroReplay(introRunningSeen));
        checks.Add(TwinsRules.NativeIntro(role == "A" ? introTriggered : true, introCompleted, clientNativeIntroFrames));
        checks.Add(TwinsRules.IntroVisuals(smiley.introFrames, shades.introFrames,
            smiley.dummyShown, shades.dummyShown, smiley.dummyCleared + shades.dummyCleared,
            smiley.introGunHidden + shades.introGunHidden, smiley.introGunShown + shades.introGunShown));
        return checks;
    }

    // ------------------------------------------------------------------ native observation callsites
    public static void InstallNativeObservation(Harmony harmony)
    {
        if (!Mode || harmony == null || nativeObserversInstalled) return;
        nativeObserversInstalled = true;
        harmony.Patch(AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
            new Type[] { typeof(string), typeof(GameObject) }),
            prefix: new HarmonyMethod(typeof(RealPlayBossPresentationTwinsCase), "BeforeNativeAudio"));
        harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
            postfix: new HarmonyMethod(typeof(RealPlayBossPresentationTwinsCase), "AfterNativeVfx"));
        harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(RealPlayBossPresentationTwinsCase), "AfterNativeVfx"));
        Log("OBSERVERS native-audio+vfx installed");
    }

    public static void BeforeNativeAudio(string in_pszEventName, GameObject in_gameObjectID)
    {
        if (string.IsNullOrEmpty(in_pszEventName) || audioEvents.Count >= 128) return;
        audioEvents.Add(in_pszEventName + "|" + (in_gameObjectID == null ? "-" : in_gameObjectID.name));
    }

    public static void AfterNativeVfx(GameObject prefab, GameObject __result)
    {
        if (__result == null || agg[0] == null || agg[1] == null) return;
        for (int i = 0; i < 2; i++)
        {
            TwinAgg a = agg[i];
            if (!a.enrageVfxAuthored && !a.overheadVfxAuthored) continue;
            string name = prefab == null ? "" : prefab.name;
            if (!string.Equals(role, "A", StringComparison.Ordinal))
            {
                if (a.enrageVfxAuthored && string.Equals(name, survivorBodyVfxName, StringComparison.Ordinal))
                { a.enrageVfxInstance = __result.GetInstanceID(); lastClientBodyVfx = a.enrageVfxInstance; }
                if (a.overheadVfxAuthored && string.Equals(name, survivorOverheadVfxName, StringComparison.Ordinal))
                { a.overheadVfxInstance = __result.GetInstanceID(); lastClientOverheadVfx = a.overheadVfxInstance; }
            }
            if (a.enrageVfxAuthored && string.Equals(name, survivorBodyVfxName, StringComparison.Ordinal))
            {
                a.enrageVfxSpawned++;
                Log("VFX body survivor=" + a.twin + " prefab=" + name + " instance=" + __result.GetInstanceID());
            }
            if (a.overheadVfxAuthored && string.Equals(name, survivorOverheadVfxName, StringComparison.Ordinal))
            {
                a.overheadVfxSpawned++;
                Log("VFX overhead survivor=" + a.twin + " prefab=" + name + " instance=" + __result.GetInstanceID());
            }
        }
    }

    // Boss replicas use the streamed clip/frame directly during native intro playback; their
    // disabled local animator has no CurrentClip. Read the same 0x10 sample used to draw the body.
    // A replica draws the streamed frame directly, so its animator never holds the clip. Confirm
    // the enrage animation by the *displayed sprite*: collect every frame sprite id of the resolved
    // authored enrage clip from this peer's own library and compare with the body's current id.
    static bool ReplicaDisplayingClip(AIActor actor, string rootClipNames)
    {
        if (actor == null || actor.sprite == null || string.IsNullOrEmpty(rootClipNames)) return false;
        int shown = actor.sprite.spriteId;
        string[] names = rootClipNames.Split('|');
        tk2dSpriteAnimator[] animators = actor.GetComponentsInChildren<tk2dSpriteAnimator>(true);
        for (int a = 0; a < animators.Length; a++)
        {
            tk2dSpriteAnimator animator = animators[a];
            if (animator == null || animator.Library == null || animator.Library.clips == null) continue;
            for (int n = 0; n < names.Length; n++)
            {
                tk2dSpriteAnimationClip clip = animator.GetClipByName(names[n]);
                if (clip == null || clip.frames == null) continue;
                for (int f = 0; f < clip.frames.Length; f++)
                {
                    tk2dSpriteAnimationFrame frame = clip.frames[f];
                    if (frame != null && frame.spriteId == shown) return true;
                }
            }
        }
        return false;
    }

    static string StreamedClipName(AIActor actor)
    {
        try
        {
            object plugin = PluginInstance();
            FieldInfo statesField = plugin.GetType().GetField("enemyStates", BindingFlags.Instance | BindingFlags.NonPublic);
            IDictionary states = statesField == null ? null : statesField.GetValue(plugin) as IDictionary;
            foreach (DictionaryEntry entry in states)
            {
                object state = entry.Value;
                FieldInfo actorField = state.GetType().GetField("actor", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (actorField == null || actorField.GetValue(state) as AIActor != actor) continue;
                FieldInfo clipField = state.GetType().GetField("clipIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo frameField = state.GetType().GetField("frameIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (clipField == null || frameField == null || Convert.ToInt32(frameField.GetValue(state)) == 255) return null;
                int index = Convert.ToInt32(clipField.GetValue(state));
                // The product caches `st.animator` from `GetComponent` then `GetComponentInChildren`
                // (`ApplyEnemyBodyFrame`); resolving the index through any other library produced a
                // wrong name (t29 B mapped the anger index to `idle`). Use the same order here.
                tk2dSpriteAnimator animator = actor.GetComponent<tk2dSpriteAnimator>();
                if (animator == null) animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
                if (animator != null && animator.Library != null && animator.Library.clips != null
                    && index >= 0 && index < animator.Library.clips.Length)
                {
                    tk2dSpriteAnimationClip authored = animator.Library.clips[index];
                    if (authored != null && !string.IsNullOrEmpty(authored.name)) return authored.name;
                }
                return null;
            }
        }
        catch (Exception) { }
        return null;
    }

    static GameObject InstanceAlive(int instanceId)
    {
        if (instanceId == 0) return null;
        try
        {
            GameObject[] objects = UnityEngine.Object.FindObjectsOfType<GameObject>();
            for (int i = 0; i < objects.Length; i++)
                if (objects[i] != null && objects[i].GetInstanceID() == instanceId) return objects[i];
        }
        catch (Exception) { }
        return null;
    }

    static GameObject FindProductEnrageVfx(AIActor actor, string prefabName)
    {
        if (actor == null || string.IsNullOrEmpty(prefabName) || prefabName == "-") return null;
        string instanceName = prefabName + "(Clone)";
        Transform[] children = actor.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
            if (children[i] != null && (children[i].name == prefabName || children[i].name == instanceName))
                return children[i].gameObject;
        return null;
    }

    static string survivorBodyVfxName = "-", survivorOverheadVfxName = "-";

    static void CaptureSurvivorVfxPrefabs(AIActor actor)
    {
        if (actor == null) return;
        BroController bro = actor.GetComponent<BroController>();
        if (bro == null) return;
        survivorBodyVfxName = bro.enrageVfx == null ? "-" : bro.enrageVfx.name;
        survivorOverheadVfxName = bro.overheadVfx == null ? "-" : bro.overheadVfx.name;
        int slot = string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? 0 : 1;
        agg[slot].enrageVfxAuthored = bro.enrageVfx != null;
        agg[slot].overheadVfxAuthored = bro.overheadVfx != null;
        agg[slot].lastSources = "-";
    }

    static void ReadSurvivorPlan()
    {
        // The client has no native BroController to read enrageAnim/healTo/speed from. The authority
        // publishes the authored values with the kill signal; parse only keys that really exist so a
        // missing plan never silently becomes "the prefab has no enrage animation".
        string path = Path.Combine(sharedDir, "twins-" + caseId + "-"
            + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-vfx-plan.tsv");
        if (!File.Exists(path)) return;
        int slot = string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? 0 : 1;
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            string[] parts = lines[i].Split('	');
            if (parts.Length < 2) continue;
            string key = parts[0], value = parts[1];
            if (key == "enrageAnim") survivorEnrageAnim = value;
            if (key == "healTo") float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out survivorHealFraction);
            if (key == "postSpeed") float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out survivorPostSpeed);
        }
        string[] guids = ReadPlanGuids();
        if (guids != null && !string.IsNullOrEmpty(survivorEnrageAnim))
        {
            string guid = string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? guids[0] : guids[1];
            List<AIActor> actors = ActorsForGuid(guid);
            if (actors.Count > 0) survivorEnrageRootClip = ResolveAuthoredRootClip(actors[0], survivorEnrageAnim);
        }
    }

    static void ReadVfxPlan()
    {
        string path = Path.Combine(sharedDir, "twins-" + caseId + "-"
            + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-vfx-plan.tsv");
        if (!File.Exists(path)) return;
        int slot = string.Equals(survivorKey, "smiley", StringComparison.Ordinal) ? 0 : 1;
        agg[slot].enrageVfxAuthored = false; agg[slot].overheadVfxAuthored = false;
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            // The plan is TSV (`key<TAB>value`); the authored overhead name itself contains a
            // space, so splitting on '=' or ' ' silently disabled both authored flags (t27 B).
            string[] parts = lines[i].Split('	');
            if (parts.Length < 2) continue;
            string key = parts[0], value = parts[1];
            if (key == "body") { survivorBodyVfxName = value; agg[slot].enrageVfxAuthored = value != "-"; }
            if (key == "overhead") { survivorOverheadVfxName = value; agg[slot].overheadVfxAuthored = value != "-"; }
        }
    }

    static long ProductAudioCounter(string fieldName)
    {
        try
        {
            object plugin = PluginInstance();
            if (plugin == null) return 0;
            FieldInfo field = plugin.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            return field == null ? 0 : Convert.ToInt64(field.GetValue(plugin), CultureInfo.InvariantCulture);
        }
        catch (Exception) { return 0; }
    }

    // ------------------------------------------------------------------ native helpers（反射 / try-catch）
    static string BehaviorSignature(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null) return "-";
        List<string> parts = new List<string>();
        try { CollectBehaviorProbs(actor.behaviorSpeculator.AttackBehaviors, parts); }
        catch (Exception) { return "-"; }
        if (parts.Count == 0) return "-";
        parts.Sort(StringComparer.Ordinal);
        return string.Join(";", parts.ToArray());
    }

    static void CollectBehaviorProbs(IList attacks, List<string> parts)
    {
        if (attacks == null) return;
        for (int i = 0; i < attacks.Count; i++)
        {
            object attack = attacks[i];
            if (attack == null) continue;
            AttackBehaviorGroup group = attack as AttackBehaviorGroup;
            if (group != null)
            {
                IList items = group.AttackBehaviors as IList;
                if (items == null) continue;
                for (int n = 0; n < items.Count; n++)
                {
                    object item = items[n];
                    if (item == null) continue;
                    Type itemType = item.GetType();
                    FieldInfo behaviorField = itemType.GetField("Behavior");
                    FieldInfo probabilityField = itemType.GetField("Probability");
                    object behavior = behaviorField == null ? null : behaviorField.GetValue(item);
                    float probability = 0f;
                    if (probabilityField != null)
                    {
                        object raw = probabilityField.GetValue(item);
                        if (raw is float) probability = (float)raw;
                    }
                    string name = behavior == null ? "null" : behavior.GetType().Name;
                    parts.Add(name + "=" + TwinsRules.Num(probability));
                    AttackBehaviorGroup nested = behavior as AttackBehaviorGroup;
                    if (nested != null) CollectBehaviorProbs(nested.AttackBehaviors as IList, parts);
                }
                continue;
            }
            parts.Add(attack.GetType().Name + "=*");
        }
    }

    static bool GunRenderersShown(AIActor actor)
    {
        if (actor == null || actor.aiShooter == null) return false;
        Gun gun = actor.aiShooter.CurrentGun;
        if (gun == null) return false;
        tk2dBaseSprite sprite = gun.GetSprite();
        return sprite != null && sprite.renderer != null && sprite.renderer.enabled;
    }

    static bool HandRenderersShown(AIActor actor)
    {
        if (actor == null || actor.aiShooter == null) return false;
        if (handsField == null)
            handsField = typeof(AIShooter).GetField("m_attachedHands", BindingFlags.Instance | BindingFlags.NonPublic);
        if (handsField == null) return false;
        IList hands = handsField.GetValue(actor.aiShooter) as IList;
        if (hands == null || hands.Count == 0) return false;
        PlayerHandController hand = hands[0] as PlayerHandController;
        return hand != null && hand.renderer != null && hand.renderer.enabled;
    }

    static string OverrideSources(AIActor actor)
    {
        if (actor == null) return "-";
        if (overrideSourcesField == null)
            overrideSourcesField = typeof(GameActor).GetField("m_overrideColorSources", BindingFlags.Instance | BindingFlags.NonPublic);
        if (overrideSourcesField == null) return "-";
        IList sources = overrideSourcesField.GetValue(actor) as IList;
        if (sources == null || sources.Count == 0) return "-";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < sources.Count; i++)
        {
            string name = sources[i] as string;
            if (string.IsNullOrEmpty(name)) continue;
            if (text.Length > 0) text.Append('|');
            text.Append(name);
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    static void ReadBossBars(out int bars, out int segments, out float fraction)
    {
        bars = 0; segments = 0; fraction = -1f;
        GameUIBossHealthController ui = GameUIRoot.Instance == null ? null : GameUIRoot.Instance.bossController;
        if (ui == null) return;
        if (ui.barSprites != null) segments = ui.barSprites.Count;
        if (haversField == null)
            haversField = typeof(GameUIBossHealthController).GetField("m_healthHavers", BindingFlags.Instance | BindingFlags.NonPublic);
        if (haversField == null) return;
        IList list = haversField.GetValue(ui) as IList;
        if (list == null) return;
        bars = list.Count;
        if (segments <= 0) return;
        float total = 0f;
        for (int i = 0; i < list.Count; i++)
        {
            HealthHaver health = list[i] as HealthHaver;
            if (health == null) continue;
            float max = health.GetMaxHealth();
            if (max <= 0f) continue;
            total += health.GetCurrentHealth() / max / segments;
        }
        fraction = total;
    }

    static List<AIActor> ActorsForGuid(string guid)
    {
        List<AIActor> found = new List<AIActor>();
        object plugin = PluginInstance();
        if (plugin == null) return found;
        FieldInfo statesField = plugin.GetType().GetField("enemyStates", BindingFlags.Instance | BindingFlags.NonPublic);
        if (statesField == null) return found;
        IDictionary states = statesField.GetValue(plugin) as IDictionary;
        if (states == null) return found;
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
            found.Add(actor);
        }
        if (found.Count == 0 && !string.IsNullOrEmpty(guid))
        {
            // The host's registration is an asynchronous product path; a freshly spawned boss can
            // be missing from `enemyStates` for a moment (t27/t28 case 3: states=0 with both bodies
            // present). Fall back to the native registry so staging never waits on a product event
            // that has not fired yet.
            List<AIActor> all = StaticReferenceManager.AllEnemies;
            if (all != null)
                for (int i = 0; i < all.Count; i++)
                {
                    AIActor actor = all[i];
                    if (actor == null || actor.EnemyGuid != guid) continue;
                    found.Add(actor);
                }
        }
        return found;
    }

    static int EnemyStateCount()
    {
        object plugin = PluginInstance();
        if (plugin == null) return -1;
        FieldInfo statesField = plugin.GetType().GetField("enemyStates", BindingFlags.Instance | BindingFlags.NonPublic);
        if (statesField == null) return -2;
        IDictionary states = statesField.GetValue(plugin) as IDictionary;
        return states == null ? -3 : states.Count;
    }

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

    // ------------------------------------------------------------------ prefab discovery
    static void DiscoverPrefabs()
    {
        StringBuilder scan = new StringBuilder();
        int examined = 0;
        try
        {
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                AIActor candidate = null;
                try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); } catch (Exception) { }
                if (candidate == null) continue;
                bool isBro = false, hasIntro = false;
                try { isBro = candidate.GetComponent<BroController>() != null; } catch (Exception) { }
                if (!isBro) continue;
                examined++;
                try { hasIntro = candidate.GetComponent<BulletBrosIntroDoer>() != null; } catch (Exception) { }
                string name = candidate.name == null ? "-" : candidate.name.ToLowerInvariant();
                scan.Append(examined > 1 ? ";" : "").Append(candidate.name).Append('(')
                    .Append(entry.myGuid).Append(",intro=").Append(hasIntro ? "1" : "0").Append(')');
                if (cachedSmileyPrefab == null && name.Contains("smiley")) cachedSmileyPrefab = candidate;
                else if (cachedShadesPrefab == null && name.Contains("shades")) cachedShadesPrefab = candidate;
            }
            if (cachedSmileyPrefab == null || cachedShadesPrefab == null)
            {
                // 名字没命中时按"只有一具挂 BulletBrosIntroDoer"区分：该 doer 只挂 Smiley 一具
                // （decompiled/BulletBrosIntroDoer.cs:27-40）。两具都挂/都不挂就如实判 ambiguous。
                foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                    AIActor candidate = null;
                    try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); } catch (Exception) { }
                    if (candidate == null) continue;
                    bool isBro = false, hasIntro = false;
                    try { isBro = candidate.GetComponent<BroController>() != null; } catch (Exception) { }
                    if (!isBro) continue;
                    try { hasIntro = candidate.GetComponent<BulletBrosIntroDoer>() != null; } catch (Exception) { }
                    if (hasIntro && cachedSmileyPrefab == null) cachedSmileyPrefab = candidate;
                    else if (!hasIntro && cachedShadesPrefab == null) cachedShadesPrefab = candidate;
                }
            }
        }
        catch (Exception error)
        {
            scan.Append(" scan-exception:").Append(error.GetType().Name);
        }
        planScan = scan.ToString();
    }

    static AIActor LoadPrefab(string guid)
    {
        try { return EnemyDatabase.GetOrLoadByGuid(guid); } catch (Exception) { return null; }
    }

    // ------------------------------------------------------------------ 文件 / 日志
    static string[] ReadPlanGuids()
    {
        if (string.IsNullOrEmpty(outDir)) return null;
        string path = Path.Combine(sharedDir, "twins-plan.tsv");
        if (!File.Exists(path)) return null;
        DateTime stamp = File.GetLastWriteTimeUtc(path);
        if (planCache[0] != null && planCachePath == path && planCacheStamp == stamp) return planCache;
        string[] lines = File.ReadAllLines(path);
        string smileyGuid = null, shadesGuid = null;
        for (int i = 0; i < lines.Length; i++)
        {
            string[] parts = lines[i].Split('\t');
            if (parts.Length < 2) continue;
            if (string.Equals(parts[0], "smiley", StringComparison.Ordinal)) smileyGuid = parts[1];
            else if (string.Equals(parts[0], "shades", StringComparison.Ordinal)) shadesGuid = parts[1];
            else if (string.Equals(parts[0], "scan", StringComparison.Ordinal)) planScan = parts[1];
        }
        if (string.IsNullOrEmpty(smileyGuid) || string.IsNullOrEmpty(shadesGuid)) return null;
        planCache[0] = smileyGuid; planCache[1] = shadesGuid;
        planCachePath = path; planCacheStamp = stamp;
        if (agg[0] != null) agg[0].guid = smileyGuid;
        if (agg[1] != null) agg[1].guid = shadesGuid;
        return planCache;
    }

    static void WriteAllTextAtomic(string path, string text)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        File.Move(temp, path);
    }

    static void Log(string message)
    {
        runLog.Append(message).Append('\n');
        try { Debug.Log("[etgm-twins] " + message); } catch (Exception) { }
        try
        {
            if (!string.IsNullOrEmpty(outDir))
                File.AppendAllText(Path.Combine(receiptDir, "twins-" + role + "-log.txt"),
                    message + "\n", new UTF8Encoding(false));
        }
        catch (Exception) { }
    }

    // ------------------------------------------------------------------ probe 注册用的两个入口（3 处登记：Mode/Step/RunChecks）
    public static bool Mode
    {
        get { return string.Equals(CommandLineValue("-etgm-projectile-instance"), InstanceId, StringComparison.Ordinal); }
    }

    static bool runChecksStarted;

    public static IEnumerator RunChecks(string outputDirectory, string roleLetter)
    {
        if (!runChecksStarted)
        {
            runChecksStarted = true;
            string cases = CommandLineValue("-etgm-boss-presentation-cases");
            string repeatsText = CommandLineValue("-etgm-boss-presentation-repeats");
            int repeatsValue = 3;
            if (!string.IsNullOrEmpty(repeatsText))
                int.TryParse(repeatsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out repeatsValue);
            if (string.IsNullOrEmpty(cases) || string.Equals(cases, "all", StringComparison.Ordinal)) cases = null;
            // Shared barrier root: runner gives each peer its own output (<run>/<role>), while the plan,
            // ready/kill/done barriers and the cross-peer verdict all need one directory both peers see.
            // Only -etgm-real-root (<run>) qualifies; without it, fall back to this peer's output.
            string declaredRoot = CommandLineValue("-etgm-real-root");
            string sharedRoot = string.IsNullOrEmpty(declaredRoot) ? outputDirectory : declaredRoot;
            Begin(roleLetter, cases, repeatsValue, sharedRoot);
        }
        while (!Finished) yield return null;
        if (!AllReceiptsPass(receiptDir))
            throw new InvalidOperationException("twins presentation checks failed: " + Summary());
    }

    static string CommandLineValue(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.Ordinal)) return args[i + 1];
        return null;
    }

    // 收据自检：每份 twins-*-A.json / -B.json 的 verdict 必须是 PASS；出现 *-failed.txt 即失败。
    static bool AllReceiptsPass(string directory)
    {
        try
        {
            if (!Directory.Exists(directory)) return false;
            if (Directory.GetFiles(directory, "twins-*-failed.txt").Length > 0) return false;
            string[] receipts = Directory.GetFiles(directory, "twins-*.json");
            int judged = 0;
            for (int i = 0; i < receipts.Length; i++)
            {
                string text = File.ReadAllText(receipts[i]);
                // `TwinsJson` emits compact JSON, so a spaced-only match rejected every receipt:
                // t33 had four PASS receipts and the probe still threw, keeping the wrapper from
                // ever reaching the analyzer.
                string passCompact = "\u0022verdict\u0022:\u0022PASS\u0022";
                string passSpaced = "\u0022verdict\u0022: \u0022PASS\u0022";
                if (text.IndexOf(passCompact, StringComparison.Ordinal) < 0
                    && text.IndexOf(passSpaced, StringComparison.Ordinal) < 0) return false;
                judged++;
            }
            return judged > 0;
        }
        catch (Exception) { return false; }
    }

    public static string Summary()
    {
        StringBuilder text = new StringBuilder();
        text.Append("twins-presentation role=").Append(role)
            .Append(" cases=").Append(closedCases.Count.ToString(CultureInfo.InvariantCulture))
            .Append(" queue=").Append(caseQueue.Count.ToString(CultureInfo.InvariantCulture))
            .Append(" phase=").Append(phase.ToString(CultureInfo.InvariantCulture))
            .Append(" invalid=").Append(invalidReason == null ? "-" : invalidReason);
        return text.ToString();
    }
}
