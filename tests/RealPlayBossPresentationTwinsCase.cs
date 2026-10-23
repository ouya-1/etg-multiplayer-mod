using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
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
    public const float PhaseTimeoutSeconds = 12f;
    public const int RetirementMaxFrames = 180;
    public const float SurvivorPreDamageFraction = 0.3f;

    // ---- probe 注册只需要这几个成员 ----
    public static bool Finished { get; private set; }
    public static string LastResult { get; private set; }
    public static bool Active { get { return phase != PhaseIdle && phase != PhaseDone; } }

    const int PhaseIdle = 0, PhaseSpawn = 1, PhaseWaitReplica = 2, PhaseKill = 3,
        PhaseObserve = 4, PhaseFinish = 5, PhaseTeardown = 6, PhaseNext = 7, PhaseDone = 8;

    sealed class TwinAgg
    {
        public string twin, guid;
        public int frames, exists, dead, enraged, gunHidden, gunShown, handHidden, clipEnrageFrames;
        public int goneFrame = -1, firstSeenFrame = -1;
        public string lastClip, lastSources;
        public float healthFirst, healthLast, maxHealth, speedFirst, speedLast;
        public float cr, cg, cb, ca;
        public string behaviorBefore = "-", behaviorAfter = "-";
    }

    static int phase = PhaseIdle;
    static string role = "A";
    static string outDir;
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
    static bool playerDownSeen, introRunningSeen, killedSurvivor;
    static int killFrame = -1;
    static float killSeconds;
    static string deadTwinKey, survivorKey;
    static int survivorKeptFrames;
    static int lastBossBars, lastBossSegments;
    static float lastBossFraction = -1f;
    static float survivorHealthBefore = -1f, survivorMaxHealth = -1f;
    static string survivorEnrageAnim = null, survivorBehaviorBefore = "-", survivorBehaviorAfter = "-";
    static float survivorHealFraction = 0.5f, survivorPostSpeed = -1f;
    static readonly List<string> closedCases = new List<string>();
    static readonly StringBuilder runLog = new StringBuilder();
    static AIActor cachedSmileyPrefab, cachedShadesPrefab;
    static FieldInfo overrideSourcesField, isEnragedField, shouldEnrageField, handsField, haversField;
    static readonly string[] planCache = new string[2];
    static string planCachePath;
    static DateTime planCacheStamp;

    public static void Reset()
    {
        phase = PhaseIdle; role = "A"; outDir = null; caseQueue.Clear(); queueIndex = -1;
        caseId = null; caseRepeat = 1; frame = 0; phaseSeconds = 0f; phaseFrameStart = 0;
        lastNow = 0f; rows = null; agg[0] = null; agg[1] = null; planScan = "-";
        invalidReason = null; playerDownSeen = false; introRunningSeen = false; killedSurvivor = false;
        killFrame = -1; killSeconds = 0f; deadTwinKey = null; survivorKey = null; survivorKeptFrames = 0;
        lastBossBars = 0; lastBossSegments = 0; lastBossFraction = -1f;
        survivorHealthBefore = -1f; survivorMaxHealth = -1f; survivorEnrageAnim = null;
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
        if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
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
        try
        {
            switch (phase)
            {
                case PhaseSpawn: TickSpawn(); break;
                case PhaseWaitReplica: TickWaitReplica(); break;
                case PhaseKill: TickKill(); break;
                case PhaseObserve: TickObserve(); break;
                case PhaseFinish: TickFinish(); break;
                case PhaseTeardown: TickTeardown(); break;
                case PhaseNext: TickNext(); break;
            }
        }
        catch (Exception error)
        {
            Fail("exception:" + error.GetType().Name + ":" + error.Message);
        }
    }

    static void AdvanceCase()
    {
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
        playerDownSeen = false; introRunningSeen = false; invalidReason = null;
        survivorHealthBefore = -1f; survivorMaxHealth = -1f; survivorEnrageAnim = null;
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
        lastRoleReadyPath = Path.Combine(outDir, "twins-" + caseId + suffix + "-" + role + "-ready.ok");
        lastKillPath = Path.Combine(outDir, "twins-" + caseId + suffix + "-kill.tsv");
        lastDonePath = Path.Combine(outDir, "twins-" + caseId + suffix + "-" + role + "-done.ok");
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
            phase = PhaseWaitReplica; phaseSeconds = 0f;
            return;
        }
        RoomHandler room = GameManager.Instance.Dungeon.data.Entrance;
        IntVector2 baseCell = room.area.basePosition;
        AIActor smileyPrefab = cachedSmileyPrefab != null ? cachedSmileyPrefab : LoadPrefab(guids[0]);
        AIActor shadesPrefab = cachedShadesPrefab != null ? cachedShadesPrefab : LoadPrefab(guids[1]);
        if (smileyPrefab == null || shadesPrefab == null) { Fail("INVALID(prefab-load)"); return; }
        AIActor smiley = AIActor.Spawn(smileyPrefab, baseCell + new IntVector2(4, 3), room, true,
            AIActor.AwakenAnimationType.Default, false);
        AIActor shades = AIActor.Spawn(shadesPrefab, baseCell + new IntVector2(8, 3), room, true,
            AIActor.AwakenAnimationType.Default, false);
        if (smiley == null || shades == null) { Fail("INVALID(spawn)"); return; }
        // 原生战斗姿的枪/手基线：空 reason 的公开重载 = BaseValue=!value + ClearOverrides
        // （decompiled/AIShooter.cs:355-370 / :381-396）。AIActor.Spawn 种出来的两具没有开场序列，
        // 会留着 BulletBrosIntroDoer 那次性登记的藏枪 override（decompiled/BulletBrosIntroDoer.cs:41-48）；
        // 不归一化的话"狂暴期藏枪 / 结束恢复"永远看不到恢复。这是夹具归一化，不是改产品。
        NormalizeGunAndHand(smiley);
        NormalizeGunAndHand(shades);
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
        WriteAllTextAtomic(Path.Combine(outDir, "twins-plan.tsv"), plan.ToString());
        Log("PLAN " + planScan);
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
        bool both = ActorsForGuid(guids[0]).Count >= 1 && ActorsForGuid(guids[1]).Count >= 1;
        if (both && !File.Exists(lastRoleReadyPath)) WriteAllTextAtomic(lastRoleReadyPath, "ready\n");
        bool peerReady = true;
        if (string.Equals(role, "A", StringComparison.Ordinal))
            peerReady = File.Exists(Path.Combine(outDir, "twins-" + caseId + "-"
                + caseRepeat.ToString(CultureInfo.InvariantCulture) + "-B-ready.ok"));
        if (both && peerReady) { phase = PhaseKill; phaseSeconds = 0f; phaseFrameStart = frame; }
        else Timeout("replicas");
    }

    // ------------------------------------------------------------------ kill
    static void TickKill()
    {
        if (!string.Equals(role, "A", StringComparison.Ordinal))
        {
            if (File.Exists(lastKillPath)) { phase = PhaseObserve; phaseSeconds = 0f; phaseFrameStart = frame; }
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
                survivorHealFraction = bro.enrageHealToPercent;
                survivorPostSpeed = bro.postEnrageMoveSpeed;
            }
        }
        catch (Exception) { }
        survivorBehaviorBefore = BehaviorSignature(survivorActor);
        try
        {
            deadActor.healthHaver.ApplyDamage(999999f, Vector2.zero, "etgm-twins-case",
                CoreDamageTypes.None, DamageCategory.Normal);
        }
        catch (Exception error) { Fail("kill-failed:" + error.GetType().Name); return; }
        killFrame = frame; killSeconds = now;
        WriteKillSignal(deadTwinKey, survivorHealthBefore);
        Log("KILL dead=" + deadTwinKey + " survivor=" + survivorKey + " survivorHealthBefore="
            + survivorHealthBefore.ToString("0.###", CultureInfo.InvariantCulture));
        phase = PhaseObserve; phaseSeconds = 0f; phaseFrameStart = frame;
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
        SampleTwin(0, guids[0], "smiley");
        SampleTwin(1, guids[1], "shades");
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
            try
            {
                tk2dSpriteAnimator animator = actor.GetComponent<tk2dSpriteAnimator>();
                if (animator != null && animator.CurrentClip != null) clip = animator.CurrentClip.name;
            }
            catch (Exception) { }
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
            if (survivorKey != null && string.Equals(twin, survivorKey, StringComparison.Ordinal)) survivorKeptFrames++;
        }
        else if (a.firstSeenFrame >= 0 && a.goneFrame < 0)
        {
            a.goneFrame = frame;
        }
        if (isDead) a.dead++;
        if (enraged) a.enraged++;
        if (!string.IsNullOrEmpty(enrageAnim) && string.Equals(clip, enrageAnim, StringComparison.Ordinal)) a.clipEnrageFrames++;
        if (gunShown == 0) a.gunHidden++;
        if (gunShown == 1) a.gunShown++;
        if (handShown == 0) a.handHidden++;
        a.lastClip = clip; a.lastSources = sources;
        if (health >= 0f) { if (a.healthFirst < 0f) a.healthFirst = health; a.healthLast = health; }
        if (maxHealth > 0f) a.maxHealth = maxHealth;
        if (speed >= 0f) { if (a.speedFirst < 0f) a.speedFirst = speed; a.speedLast = speed; }
        if (cr >= 0f) { a.cr = cr; a.cg = cg; a.cb = cb; a.ca = ca; }
        try
        {
            if (GameManager.IsBossIntro) introRunningSeen = true;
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
        WriteReceipt();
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
        if (none && phaseSeconds > 0.5f) { phase = PhaseNext; phaseSeconds = 0f; }
        else Timeout("teardown");
    }

    static void TickNext()
    {
        closedCases.Add(caseId);
        Log("CASE-DONE " + caseId + " repeat=" + caseRepeat.ToString(CultureInfo.InvariantCulture));
        AdvanceCase();
        phaseSeconds = 0f;
    }

    static void DespawnAll(string[] guids)
    {
        if (guids == null) return;
        for (int g = 0; g < guids.Length; g++)
        {
            List<AIActor> actors = ActorsForGuid(guids[g]);
            for (int i = 0; i < actors.Count; i++)
                if (actors[i] != null && actors[i].gameObject != null) SpawnManager.Despawn(actors[i].gameObject);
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
            WriteAllTextAtomic(Path.Combine(outDir, "twins-" + (caseId == null ? "plan" : caseId)
                + "-" + role + "-failed.txt"), reason + "\n");
        }
        catch (Exception) { }
        phase = PhaseDone; Finished = true; LastResult = reason;
    }

    // ------------------------------------------------------------------ receipt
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
        json.Number("survivorHealFraction", survivorHealFraction);
        json.Number("survivorPostSpeed", survivorPostSpeed);
        json.String("survivorBehaviorBefore", survivorBehaviorBefore);
        json.String("survivorBehaviorAfter", survivorBehaviorAfter);
        json.Number("bossBars", lastBossBars);
        json.Number("bossSegments", lastBossSegments);
        json.Number("bossFraction", lastBossFraction);
        json.Bool("introRunning", introRunningSeen);
        json.Bool("playerDown", playerDownSeen);
        json.String("guids", guids == null ? "-" : guids[0] + "," + guids[1]);
        // runner 不转发自定义 argv，候选身份由 wrapper 经环境变量交给驱动（同 #78 的口径）。
        json.String("candidateSha256", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA"));
        json.String("candidatePath", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_PATH"));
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
                string tsv = Path.Combine(outDir, "twins-" + caseId + "-"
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
        json.End();
        string receiptPath = Path.Combine(outDir, "twins-" + caseId + "-"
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
        int bars = 0, segments = 0;
        float fraction = -1f;
        try { ReadBossBars(out bars, out segments, out fraction); } catch (Exception) { }
        bool authority = string.Equals(role, "A", StringComparison.Ordinal);
        checks.Add(TwinsRules.BodiesBothPeers(replicas, replicas, guidsDistinct ? 2 : 1, guidsDistinct));
        // 原生 CombinedBar：两具都在时是两条；第一具死后原生会注销那一具（m_healthHavers 变 1），
        // 但 barSprites 仍是 2 段 —— 所以 pair.bars 只在控制档判，单存活档判的是 singleSurvivor.barSegments。
        if (deadTwinKey == null) checks.Add(TwinsRules.BarsBothPeers(bars, bars, segments, segments));
        else checks.Add(TwinsRules.PairBarsAfterFirstDeath(bars, segments));
        if (deadTwinKey != null && survivor != null && dead != null)
        {
            checks.Add(TwinsRules.SingleSurvivorBar(segments, 2));
            checks.Add(TwinsRules.SurvivorAlive(authority ? survivor.dead == 0 : true, survivor.dead == 0));
            if (authority)
            {
                checks.Add(TwinsRules.EnrageClip(survivor.lastClip, survivorEnrageAnim,
                    survivor.clipEnrageFrames, survivor.frames));
                checks.Add(TwinsRules.EnrageHeal(survivorHealthBefore, survivor.healthLast,
                    survivorMaxHealth > 0f ? survivorMaxHealth : survivor.maxHealth, survivorHealFraction));
                checks.Add(TwinsRules.EnrageGunHand(survivor.gunHidden, survivor.gunShown));
                checks.Add(TwinsRules.EnrageMoveSpeed(survivor.speedFirst, survivor.speedLast, survivorPostSpeed, true));
                checks.Add(TwinsRules.EnrageBehavior(
                    !string.Equals(survivorBehaviorBefore, survivorBehaviorAfter, StringComparison.Ordinal),
                    survivorBehaviorBefore, survivorBehaviorAfter));
            }
            else
            {
                checks.Add(TwinsRules.ClientClip(survivor.lastClip, survivorEnrageAnim, survivor.clipEnrageFrames));
            }
            int framesToRetire = dead.goneFrame < 0 || killFrame < 0 ? RetirementMaxFrames + 1 : dead.goneFrame - killFrame;
            checks.Add(TwinsRules.Retirement(dead.dead > 0 || dead.goneFrame >= 0, dead.goneFrame >= 0,
                survivor.exists > 0, framesToRetire, RetirementMaxFrames));
        }
        checks.Add(TwinsRules.NoIntroReplay(introRunningSeen));
        return checks;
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
        return found;
    }

    static object PluginInstance()
    {
        Type plugin = FindType("EtgMultiplayer.EtgMultiplayerPlugin");
        if (plugin == null) return null;
        PropertyInfo instance = plugin.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (instance == null) return null;
        try { return instance.GetValue(null, null); } catch (Exception) { return null; }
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
        string path = Path.Combine(outDir, "twins-plan.tsv");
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
                File.AppendAllText(Path.Combine(outDir, "twins-" + role + "-log.txt"),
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
            Begin(roleLetter, cases, repeatsValue, Path.Combine(outputDirectory, "twins"));
        }
        while (!Finished) yield return null;
        string receiptDir = Path.Combine(outputDirectory, "twins");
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
                if (text.IndexOf("\"verdict\": \"PASS\"", StringComparison.Ordinal) < 0) return false;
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
