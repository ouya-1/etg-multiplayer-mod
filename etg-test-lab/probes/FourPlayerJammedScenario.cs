using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// P5-26 Jammed 系统的**运行期**夹具（四端）。F.121/F.123/F.138 已经把代码面、频率表与血量公式离线钉住，
// 这里只做**实机**那一半：让受控敌人在真机上生成、由产品的 curse 均值表掷点，然后把
//   * 主机 `JAMMED: key=<id> slot=<n> curseMean=<v> roll=<r> jammed=<0/1>`（`src/EtgMultiplayerJammed.cs:531`）
//   * 客户端 `JAMMED-REPLAY: key=<id> slot=<n> jammed=… boss=… forced=… curseMean=… roll=… hp=before->after`（`:882`）
// 逐端配对（runner 在四端进程退出后从每端 `player.log` 里再抓一遍这两行，做**产品自报**级别的比对）。
//
// 夹具自己观测的东西（每端一份 `jammed-rows.tsv`，runner 跨端比对）：
//   * `key`（产品 wire id = JAMMED 行里的 `key`）、`boss`、`forced`（本具 `ForceBlackPhantom`）、
//     `prevent`（本具 `PreventBlackPhantom`）、`localJammed`（本端 `AIActor.IsBlackPhantom`）、
//     `mirrorKnown/mirrorJammed`（客户端镜像表）、`hpBefore/hpAfter`（镜像里带的主机数值）、`healthMax`。
//   主机与客户端各自独立读 ⇒ 四端相等不是"抄了主机一行"。
//
// 每个阶段的 curse 由四端**各自**设置（`player.stats.SetBaseStatValue(StatType.Curse, …)`），再由主机等自己的
// 权威表（`curseBySlot`）收敛——这一步本身就是 P5-1/`D34` 那条"逐槽位上报 → 主机均值"的运行期读数；随后所有判定都用
// **主机自己的四人均值**，而主机自己的 curse 可以故意与均值不同（阶段 `split-mean9`：主机 0、三个客户端 12）。
//
// 五个特殊性（清单 P5-26）逐条对应到阶段：
//   ① `Beholster` Jam 后 4 火箭      -> `beholster`：一具非 Jam 的对照 Boss + 一具 Jam 的 Boss，
//                                      夹具按原生 speculator 的方式驱动 `BeholsterRocketBehavior`
//                                      （`Init`+`Start`，每次 Upkeep 前 `SetDeltaTime(BraveTime.DeltaTime)`），
//                                      并用 Harmony 前缀数**原生** `BeholsterController.SingleFireTentacle` 的调用次数。
//   ② `Trigger Twins` 7+ 各自判定     -> `twins`：同房间两具 Boss，逐具独立掷点（产品的 `twins` 计数 = 同房第二具及以后）。
//   ③ `Double Lich`                  -> `lich`：原生 `LichIntroDoer.PlayerWalkedIn` 给第一具打 `PreventBlackPhantom`、
//                                      并 spawn 第二具打 `ForceBlackPhantom`；curse 抬到 10（Boss 表 50%）
//                                      ⇒ "普通永不 Jam / 第二只必 Jam"是**同一 curse 下的对照**。
//   ④ 双 Dragun 独立 Jam              -> `dragun`：真 `DraGunController` prefab（High Dragun）与它自己的
//                                      `AdvancedDraGunPrefab`；原生转换里前者会被销毁 ⇒ 夹具把两具真 prefab 同时种下，
//                                      证的是"两具 Boss 各自掷点、互不共享"。
//   ⑤ 布局强制 Jam（无视 curse）      -> `forced`：游戏自己的 `DungeonPlaceable` + `DungeonPlaceableVariant
//                                      { forceBlackPhantom = true }`（`decompiled/Dungeonator/DungeonPlaceable.cs:139-146`）
//                                      走原生物化路径，curse 归零 ⇒ 命中只可能来自"布局强制"。
//
// 纪律：夹具只读产品字段/日志，不改产品；每个阶段的断言原文落 `jammed-stages.tsv`（runner 直接引用）。
public sealed partial class FourPlayerScenario
{
    // 普通敌人样本量：curse 均值 9（25%）下 12 次里"至少一次命中"且"至少两次不命中"的概率 > 99.99%，
    // 因而这一阶段同时能观察到"命中"与"不命中"两种结果（只断言区间，不做点估计）。
    private const int JammedMassCount = 12;
    // 同房间双 Boss 的配对数（每对两具 Boss 各自掷点；curse 10 时两具结果不同概率 50%）。
    private const int JammedPairAttempts = 8;
    private const int JammedBeholsterTries = 8;
    private const string JammedPlainEnemyGuid = "01972dee89fc4404a5c408d50007dad5"; // BulletMan（与 currency/combat 夹具同一具）
    private const string JammedAdvancedDraGunGuid = "05b8afe0b6cc4fffa9dc6036fa24c8ec"; // `GlobalEnemyGuids.AdvancedDraGun`

    private static readonly Dictionary<int, long> jammedTentacleFires = new Dictionary<int, long>();

    private sealed class JammedRow
    {
        public string stage;
        public string label;
        public int key = -1;
        public bool boss;
        public bool normal = true;
        public bool forcedFlag;
        public bool preventFlag;
        public bool localJammed;
        public bool mirrorKnown;
        public bool mirrorJammed;
        public bool mirrorApplied;
        public float mirrorCurseMean = -1f;
        public float mirrorRoll = -1f;
        public float mirrorHpBefore;
        public float mirrorHpAfter;
        public float healthMax = -1f;
        public float spawnHealthMax = -1f;
        public float bonusPercent;
        public float bonusFlat;
        public float globalPercent;
        public float globalFlat;
        public float globalBossPercent;
        public float globalBossFlat;
        public float movementMultiplier = -1f;
        public float cooldownMultiplier = -1f;
        public float maxTotalHealth = -1f;
        public bool replica;
        public string note = "";
    }

    private readonly List<JammedRow> jammedRows = new List<JammedRow>();
    private readonly List<string> jammedStageLines = new List<string>();
    private readonly List<GameObject> jammedSpawnedObjects = new List<GameObject>();
    private readonly List<string> jammedPrefabSurvey = new List<string>();
    private int jammedNoteProbeBudget = 40;
    private int jammedPublishProbeBudget = 40;

    // ------------------------------------------------------------------
    // Harmony：只读观察点（数原生 `BeholsterController.SingleFireTentacle` 的调用次数，逐 Boss 实例）
    // ------------------------------------------------------------------
    private void InstallJammedTestHooks()
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "jammed") return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.jammed");
        MethodInfo fire = AccessTools.Method(typeof(BeholsterController), "SingleFireTentacle");
        if (fire == null)
        {
            Log("JAMMED fixture: BeholsterController.SingleFireTentacle is missing, the rocket probe is disabled");
            return;
        }
        harmony.Patch(fire, prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("JammedTentacleFirePrefix")));
        MethodInfo note = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NoteJammedBecame");
        if (note != null)
            harmony.Patch(note, prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("JammedNoteProbe")));
        MethodInfo publish = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PublishJammedAssign");
        if (publish != null)
            harmony.Patch(publish, prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("JammedPublishProbe")));
        Log("JAMMED fixture: the tentacle probe counts native SingleFireTentacle calls, per boss instance;"
            + " the note/publish probes record the packet that actually went on the wire");
    }

    // 只读探针：记录"发布时手上到底有没有判定上下文"（整包参数），前 40 条。
    public static void JammedNoteProbe(AIActor actor, bool jammed)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.jammedNoteProbeBudget-- <= 0) return;
        IDictionary pending = test.Map("jammedDecisions");
        int instance = actor != null && actor.gameObject != null ? actor.gameObject.GetInstanceID() : -1;
        StringBuilder keys = new StringBuilder();
        foreach (DictionaryEntry entry in pending) keys.Append(entry.Key).Append(' ');
        test.Log("JAMMED-NOTE-PROBE jammed=" + (jammed ? 1 : 0) + " instance=" + instance
            + " pending=" + pending.Count + " pendingKeys=[" + keys.ToString().Trim() + "]");
    }

    public static void JammedPublishProbe(int id, bool jammed, bool boss, bool forced, float curseMean,
        float roll, float healthBefore, float healthAfter)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.jammedPublishProbeBudget-- <= 0) return;
        test.Log("JAMMED-PUBLISH-PROBE key=" + id + " jammed=" + (jammed ? 1 : 0) + " boss=" + (boss ? 1 : 0)
            + " forced=" + (forced ? 1 : 0) + " curseMean=" + curseMean.ToString("R", CultureInfo.InvariantCulture)
            + " roll=" + roll.ToString("R", CultureInfo.InvariantCulture)
            + " hp=" + healthBefore.ToString("R", CultureInfo.InvariantCulture)
            + "->" + healthAfter.ToString("R", CultureInfo.InvariantCulture));
    }

    public static bool JammedTentacleFirePrefix(BeholsterController __instance)
    {
        if (__instance == null || __instance.gameObject == null) return true;
        int instance = __instance.gameObject.GetInstanceID();
        long count;
        jammedTentacleFires.TryGetValue(instance, out count);
        jammedTentacleFires[instance] = count + 1;
        return true;
    }

    private static long JammedTentacleFires(AIActor actor)
    {
        if (actor == null || actor.gameObject == null) return -1L;
        long count;
        return jammedTentacleFires.TryGetValue(actor.gameObject.GetInstanceID(), out count) ? count : 0L;
    }

    // ------------------------------------------------------------------
    // 产品状态读取（只读）
    // ------------------------------------------------------------------
    private long JammedCounter(string name)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        if (field == null)
        {
            Log("JAMMED fixture: product counter is missing: " + name);
            return -1L;
        }
        object value = field.GetValue(mod);
        return value == null ? -1L : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private int JammedWireId(AIActor actor)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("EnemyIdForActor", Hidden);
        if (method == null) return -1;
        object value = method.Invoke(mod, new object[] { actor });
        return value == null ? -1 : (int)value;
    }

    private AIActor JammedReplicaFor(int key)
    {
        IDictionary states = Map("enemyStates");
        object state = states == null ? null : states[key];
        return state == null ? null : Value<AIActor>(state, "actor");
    }

    private object JammedMirrorFor(int key, out bool known)
    {
        IDictionary mirrors = Map("jammedMirrors");
        object mirror = mirrors == null ? null : mirrors[key];
        known = mirror != null;
        return mirror;
    }

    // ------------------------------------------------------------------
    // 播种与观测
    // ------------------------------------------------------------------
    private void JammedSetLocalCurse(int value)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.stats.SetBaseStatValue(PlayerStats.StatType.Curse, value, player);
    }

    // 离四名玩家都 ≥3 格的落脚点（确定性：先按 x 再按 y 排序后按阶段序号取格）。
    private IntVector2 JammedSpawnCell(int index, IntVector2 clearance)
    {
        RoomHandler room = GameManager.Instance.Dungeon.data.Entrance;
        List<Vector2> candidates = ClearCells(room);
        List<Vector2> chosen = new List<Vector2>();
        PlayerController[] players = GameManager.Instance.AllPlayers;
        foreach (Vector2 candidate in candidates)
        {
            bool clear = true;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null) continue;
                if ((candidate - (Vector2)players[i].transform.position).sqrMagnitude < 9f) { clear = false; break; }
            }
            if (clear) chosen.Add(candidate);
        }
        if (chosen.Count == 0) chosen = candidates;
        chosen.Sort(delegate(Vector2 a, Vector2 b)
        {
            int x = a.x.CompareTo(b.x);
            return x != 0 ? x : a.y.CompareTo(b.y);
        });
        Vector2 pick = chosen[(index * 5) % chosen.Count];
        IntVector2? cell = room.GetNearestAvailableCell(pick, clearance, CellTypes.FLOOR);
        return cell.HasValue ? cell.Value : new IntVector2((int)pick.x, (int)pick.y);
    }

    // 让夹具种下的敌人不动、不开枪（只关子组件，与 `FourPlayerVitalsScenario` 的 `incomingEnemy` 同一手法）。
    private static void JammedQuiet(AIActor actor)
    {
        if (actor == null) return;
        if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
        if (actor.aiShooter != null) actor.aiShooter.enabled = false;
        if (actor.bulletBank != null) actor.bulletBank.enabled = false;
        actor.State = AIActor.ActorState.Normal;
        actor.IsGone = false;
    }

    // 只压 AI 决策、保留枪/弹药库：Beholster 的火箭要真的打出去，`aiShooter`/`bulletBank` 不能被关。
    private static void JammedQuietBrain(AIActor actor)
    {
        if (actor == null) return;
        if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
    }

    private AIActor JammedSpawnBossHost(string label, AIActor prefab, int index)
    {
        AIActor actor = JammedSpawnHost(label, prefab, index, false);
        if (actor != null) JammedQuietBrain(actor);
        return actor;
    }

    private readonly Dictionary<int, float> jammedSpawnHealth = new Dictionary<int, float>();

    private AIActor JammedSpawnHost(string label, AIActor prefab, int index, bool quiet)
    {
        if (prefab == null)
        {
            Check(false, "jammed fixture: no prefab for " + label);
            return null;
        }
        IntVector2 cell = JammedSpawnCell(index, prefab.Clearance);
        AIActor actor = AIActor.Spawn(prefab, cell, GameManager.Instance.Dungeon.data.Entrance, false,
            AIActor.AwakenAnimationType.Default, false);
        if (actor == null)
        {
            Check(false, "jammed fixture: AIActor.Spawn returned null for " + label);
            return null;
        }
        // 判定在下一帧的 `AIActor.Start()` 里发生（`decompiled/AIActor.cs:1024`）⇒ 此刻读到的就是
        // 公式里的 **base**：同一具敌人、Jam 之前的血量上限（不是别的实例推出来的）。
        if (actor.healthHaver != null)
            jammedSpawnHealth[actor.gameObject.GetInstanceID()] = actor.healthHaver.GetMaxHealth();
        if (quiet) JammedQuiet(actor);
        jammedSpawnedObjects.Add(actor.gameObject);
        Log("JAMMED-SPAWN label=" + label + " prefab=" + prefab.name + " guid=" + actor.EnemyGuid + " cell=" + cell
            + " boss=" + (actor.healthHaver != null && actor.healthHaver.IsBoss ? 1 : 0));
        return actor;
    }

    // 这一具敌人自己的 `BlackPhantomProperties`（原版数据 + 产品钉住的全局项）：公式的两个输入都在这里。
    private static void JammedFillChampion(JammedRow row, AIActor actor)
    {
        if (row == null || actor == null) return;
        BlackPhantomProperties rules = actor.BlackPhantomProperties;
        if (rules == null) return;
        row.bonusPercent = rules.BonusHealthPercentIncrease;
        row.bonusFlat = rules.BonusHealthFlatIncrease;
        row.globalPercent = BlackPhantomProperties.GlobalPercentIncrease;
        row.globalFlat = BlackPhantomProperties.GlobalFlatIncrease;
        row.globalBossPercent = BlackPhantomProperties.GlobalBossPercentIncrease;
        row.globalBossFlat = BlackPhantomProperties.GlobalBossFlatIncrease;
        row.movementMultiplier = rules.MovementSpeedMultiplier;
        row.cooldownMultiplier = rules.CooldownMultiplier;
        row.maxTotalHealth = rules.MaxTotalHealth;
    }

    private JammedRow JammedHostRow(string stage, string label, AIActor actor)
    {
        JammedRow row = new JammedRow();
        row.stage = stage;
        row.label = label;
        row.key = actor != null ? JammedWireId(actor) : -1;
        row.boss = actor != null && actor.healthHaver != null && actor.healthHaver.IsBoss;
        row.normal = actor != null && actor.IsNormalEnemy;
        row.forcedFlag = actor != null && actor.ForceBlackPhantom;
        row.preventFlag = actor != null && actor.PreventBlackPhantom;
        row.localJammed = actor != null && actor.IsBlackPhantom;
        row.healthMax = actor != null && actor.healthHaver != null ? actor.healthHaver.GetMaxHealth() : -1f;
        if (actor != null && actor.gameObject != null)
        {
            float spawn;
            if (jammedSpawnHealth.TryGetValue(actor.gameObject.GetInstanceID(), out spawn)) row.spawnHealthMax = spawn;
        }
        JammedFillChampion(row, actor);
        row.replica = actor != null;
        if (row.key < 0) row.note = "unregistered";
        jammedRows.Add(row);
        return row;
    }

    private JammedRow JammedClientRow(string stage, string label, int key)
    {
        JammedRow row = new JammedRow();
        row.stage = stage;
        row.label = label;
        row.key = key;
        AIActor actor = JammedReplicaFor(key);
        row.replica = actor != null;
        row.boss = actor != null && actor.healthHaver != null && actor.healthHaver.IsBoss;
        row.normal = actor != null && actor.IsNormalEnemy;
        row.forcedFlag = actor != null && actor.ForceBlackPhantom;
        row.preventFlag = actor != null && actor.PreventBlackPhantom;
        row.localJammed = actor != null && actor.IsBlackPhantom;
        row.healthMax = actor != null && actor.healthHaver != null ? actor.healthHaver.GetMaxHealth() : -1f;
        JammedFillChampion(row, actor);
        bool known;
        object mirror = JammedMirrorFor(key, out known);
        row.mirrorKnown = known;
        if (known)
        {
            row.mirrorJammed = Value<bool>(mirror, "jammed");
            row.mirrorApplied = Value<bool>(mirror, "applied");
            row.mirrorCurseMean = Value<float>(mirror, "curseMean");
            row.mirrorRoll = Value<float>(mirror, "roll");
            row.mirrorHpBefore = Value<float>(mirror, "healthBefore");
            row.mirrorHpAfter = Value<float>(mirror, "healthAfter");
        }
        jammedRows.Add(row);
        return row;
    }

    private IEnumerator JammedWaitCounter(string name, long target, string label, float seconds)
    {
        long observed = JammedCounter(name);
        float until = Time.realtimeSinceStartup + seconds;
        while (observed < target && Time.realtimeSinceStartup < until)
        {
            yield return null;
            observed = JammedCounter(name);
        }
        Check(observed >= target, label + " (" + name + "=" + observed + " < " + target + ")");
    }

    // 只记读数、不算失败的等待：用于"掷点次数取决于走了哪条门禁"的地方（`PreventBlackPhantom` 那一支
    // 在产品的 `JammedDecide` 里是**不掷点**的，所以不能用掷点数去等它）。
    private IEnumerator JammedSoftWaitCounter(string name, long target, string label, float seconds)
    {
        long observed = JammedCounter(name);
        float until = Time.realtimeSinceStartup + seconds;
        while (observed < target && Time.realtimeSinceStartup < until)
        {
            yield return null;
            observed = JammedCounter(name);
        }
        Log("JAMMED-WAIT " + label + " " + name + "=" + observed + " target=" + target);
    }

    private IEnumerator JammedBarrier(string stage)
    {
        Mark(stage);
        yield return WaitFor("all four ends reached " + stage, delegate { return AllMarked(stage); }, 40f);
    }

    private void JammedPublishKeys(string stage, List<int> keys)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < keys.Count; i++) text.Append(keys[i]).Append('\n');
        string path = Path.Combine(Path.Combine(root, "A"), "jammed-keys-" + stage + ".txt");
        File.WriteAllText(path + ".tmp", text.ToString());
        File.Move(path + ".tmp", path);
    }

    private IEnumerator JammedReadKeys(string stage, List<int> keys)
    {
        string path = Path.Combine(Path.Combine(root, "A"), "jammed-keys-" + stage + ".txt");
        yield return WaitFor("the host published the " + stage + " enemy ids", delegate { return File.Exists(path); }, 20f);
        if (failed) yield break;
        string[] lines = File.ReadAllText(path).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.Length == 0) continue;
            keys.Add(int.Parse(trimmed, CultureInfo.InvariantCulture));
        }
    }

    // 客户端：等到本端真的持有这些 id 的复制体（产品的 `enemyStates`），再逐具读镜像与原生冠军位。
    private IEnumerator JammedCollectClientRows(string stage, string label, List<int> keys)
    {
        // 两个条件都要满足才算"本端已经定型"：① 每一具都有复制体；② 凡是本端**已经**是冠军态的复制体，
        // 镜像也必须已经施加（`applied`）。再留 2 秒宽限（0x91 心跳 0.5s 一拍）——否则会把"包还在路上"
        // 读成"客户端没 Jam"（首跑就是这么误报的）。
        float start = Time.realtimeSinceStartup;
        float until = start + 25f;
        while (Time.realtimeSinceStartup < until)
        {
            bool ready = true;
            for (int i = 0; i < keys.Count; i++)
            {
                AIActor replica = JammedReplicaFor(keys[i]);
                if (replica == null) { ready = false; break; }
                if (!replica.IsBlackPhantom) continue;
                bool mirrorKnown;
                object mirror = JammedMirrorFor(keys[i], out mirrorKnown);
                if (!mirrorKnown || !Value<bool>(mirror, "applied")) { ready = false; break; }
            }
            if (ready && Time.realtimeSinceStartup - start >= 2f) break;
            yield return null;
        }
        int missing = 0;
        int known = 0;
        int mismatches = 0;
        for (int i = 0; i < keys.Count; i++)
        {
            JammedRow row = JammedClientRow(stage, label, keys[i]);
            if (!row.replica) missing++;
            if (row.mirrorKnown) known++;
            if (row.mirrorKnown ? (row.mirrorJammed != row.localJammed) : row.localJammed) mismatches++;
        }
        IDictionary mirrors = Map("jammedMirrors");
        Log("JAMMED-CLIENT stage=" + stage + " slot=" + Field<byte>("mySlot") + " keys=" + keys.Count
            + " missingReplicas=" + missing + " known=" + known + " mismatches=" + mismatches
            + " mirrorTable=" + (mirrors == null ? 0 : mirrors.Count) + " replays=" + JammedCounter("jammedReplays"));
        CheckProduct(mismatches == 0, "P5-26 on " + role + " the replayed mirror equals the native champion state for every "
            + stage + " enemy (" + known + " mirrored, " + mismatches + " mismatched)");
        JammedStage(stage, "clientMirror", mismatches == 0, "known=" + known + " mismatches=" + mismatches);
    }

    private void JammedStage(string stage, string expect, bool ok, string detail)
    {
        jammedStageLines.Add(role + "\t" + Field<byte>("mySlot") + "\t" + stage + "\t" + expect + "\t"
            + (ok ? 1 : 0) + "\t" + detail + "\t"
            + JammedCounter("jammedRolls") + "\t" + JammedCounter("jammedSpawns") + "\t"
            + JammedCounter("jammedStatApplications") + "\t" + JammedCounter("jammedForced") + "\t"
            + JammedCounter("jammedPrevented") + "\t" + JammedCounter("jammedTwinPairedRolls") + "\t"
            + JammedCounter("jammedBossRolls") + "\t" + JammedCounter("jammedBossSpawns") + "\t"
            + JammedCounter("jammedHealthFormulaChecks") + "\t" + JammedCounter("jammedHealthFormulaMismatches"));
        Log("JAMMED-STAGE role=" + role + " stage=" + stage + " expect=" + expect + " ok=" + (ok ? 1 : 0)
            + " detail=" + detail + " rolls=" + JammedCounter("jammedRolls")
            + " jams=" + JammedCounter("jammedSpawns")
            + " forced=" + JammedCounter("jammedForced")
            + " prevented=" + JammedCounter("jammedPrevented")
            + " twins=" + JammedCounter("jammedTwinPairedRolls")
            + " bossRolls=" + JammedCounter("jammedBossRolls")
            + " hp=" + JammedCounter("jammedHealthFormulaChecks")
            + " hpBad=" + JammedCounter("jammedHealthFormulaMismatches"));
    }

    // ------------------------------------------------------------------
    // 阶段 0：curse 链路（四端各自设值 → 主机权威表收敛；同时给出均值口径的读数）
    // ------------------------------------------------------------------
    private IEnumerator JammedCurseStage(string stage, int[] perSlot)
    {
        JammedSetLocalCurse(perSlot[Field<byte>("mySlot")]);
        yield return YieldUnscaled(0.3f);
        yield return JammedBarrier("jammed-curse-" + stage);
        if (failed) yield break;
        if (role == "A")
        {
            bool converged = false;
            float until = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < until)
            {
                Dictionary<int, byte> table = SnapshotCurseBySlot();
                bool ok = true;
                for (int slot = 0; slot < perSlot.Length; slot++)
                    if (SlotCurse(table, slot) != perSlot[slot]) ok = false;
                if (ok) { converged = true; break; }
                yield return null;
            }
            Dictionary<int, byte> final = SnapshotCurseBySlot();
            StringBuilder expected = new StringBuilder();
            for (int slot = 0; slot < perSlot.Length; slot++)
                expected.Append(slot > 0 ? "," : "").Append(perSlot[slot]);
            Log("JAMMED-CURSE stage=" + stage + " table=" + DescribeCurse(final) + " wanted=" + expected
                + " converged=" + (converged ? 1 : 0) + " mean=" + JammedCounter("jammedMeanCurse"));
            CheckProduct(converged, "P5-26 the host curse table converges on the four reported curses ("
                + DescribeCurse(final) + " wanted " + expected + ")");
            JammedStage(stage, "curse=" + expected, converged, "table=" + DescribeCurse(final));
        }
        yield return YieldUnscaled(0.6f);
    }

    // ------------------------------------------------------------------
    // 通用：主机已种下的一批 actor ⇒ 记行 + 发布 key + 客户端观测（两个屏障）
    // ------------------------------------------------------------------
    private IEnumerator JammedObserve(string stage, string label, List<AIActor> actors, long rollsTarget)
    {
        List<int> keys = new List<int>();
        if (role == "A")
        {
            yield return JammedWaitCounter("jammedRolls", rollsTarget, stage + " every spawned actor was judged", 30f);
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i] == null) continue;
                JammedRow row = JammedHostRow(stage, label, actors[i]);
                if (row.key >= 0) keys.Add(row.key);
            }
            JammedPublishKeys(stage, keys);
            Log("JAMMED-HOST stage=" + stage + " actors=" + actors.Count + " keys=" + keys.Count
                + " jams=" + JammedCounter("jammedSpawns") + " forced=" + JammedCounter("jammedForced")
                + " prevented=" + JammedCounter("jammedPrevented"));
        }
        yield return JammedBarrier("jammed-spawned-" + stage);
        if (failed) yield break;
        if (role != "A")
        {
            yield return JammedReadKeys(stage, keys);
            if (failed) yield break;
            yield return JammedCollectClientRows(stage, label, keys);
            if (failed) yield break;
        }
        yield return JammedBarrier("jammed-observed-" + stage);
    }

    // ------------------------------------------------------------------
    // 阶段 1/2/3：普通敌人的频率表（curse 0 ⇒ 必然 0 命中；均值 9 ⇒ 25%；均值 10 ⇒ 50%）
    // ------------------------------------------------------------------
    private IEnumerator JammedMassStage(string stage, int count, bool expectNoJam, bool hardFail)
    {
        List<AIActor> spawned = new List<AIActor>();
        long rollsBefore = 0;
        if (role == "A")
        {
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(JammedPlainEnemyGuid);
            Check(prefab != null, "the jammed fixture resolves the plain enemy prefab");
            if (prefab == null) yield break;
            rollsBefore = JammedCounter("jammedRolls");
            long jamsBefore = JammedCounter("jammedSpawns");
            for (int i = 0; i < count; i++)
            {
                AIActor actor = JammedSpawnHost(stage, prefab, i, true);
                if (actor == null) yield break;
                spawned.Add(actor);
            }
            yield return JammedWaitCounter("jammedRolls", rollsBefore + count, stage + " every spawn was judged", 30f);
            long jams = JammedCounter("jammedSpawns") - jamsBefore;
            bool ok = expectNoJam ? jams == 0 : (jams >= 1 && jams <= count - 2);
            Log("JAMMED-MASS stage=" + stage + " spawned=" + count + " jams=" + jams + " tableRow="
                + (expectNoJam ? "0%" : "expected-by-curse"));
            JammedStage(stage, expectNoJam ? "jams=0" : "1<=jams<=" + (count - 2), ok,
                "spawned=" + count + " jams=" + jams + " pendingContexts=" + Map("jammedDecisions").Count);
            if (hardFail)
                CheckProduct(ok, "P5-26 plain-enemy jam count matches the table row for this curse (" + stage
                    + ": " + jams + " of " + count + ")");
        }
        yield return JammedObserve(stage, "plain", spawned, role == "A" ? rollsBefore + count : 0);
    }

    // ------------------------------------------------------------------
    // prefab 发现（按 EnemyDatabase 的 **entry.name** 过滤，先不加载；命中后再按组件确认）
    // ------------------------------------------------------------------
    private void JammedSurveyPrefabs(string[] keywords)
    {
        if (role != "A") return;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.name)) continue;
            string lower = entry.name.ToLowerInvariant();
            for (int i = 0; i < keywords.Length; i++)
                if (lower.Contains(keywords[i]))
                {
                    jammedPrefabSurvey.Add(entry.name);
                    break;
                }
        }
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < jammedPrefabSurvey.Count; i++) text.Append(i > 0 ? "," : "").Append(jammedPrefabSurvey[i]);
        Log("JAMMED-SURVEY keywords=" + string.Join(",", keywords) + " entries=" + EnemyDatabase.Instance.Entries.Count
            + " matched=" + jammedPrefabSurvey.Count + " names=[" + text + "]");
    }

    private AIActor JammedResolvePrefab(string[] keywords, string nameContains, string componentType, out string how)
    {
        // 精确名优先（否则 `Lich` 会被 `Infinilich`、`DraGun` 会被 `DraGun_Knife` 抢走），其余按原顺序。
        List<string> ordered = new List<string>();
        for (int i = 0; i < jammedPrefabSurvey.Count; i++)
        {
            string entryName = jammedPrefabSurvey[i];
            if (!string.IsNullOrEmpty(nameContains)
                && !entryName.ToLowerInvariant().Contains(nameContains.ToLowerInvariant())) continue;
            if (string.Equals(entryName, nameContains, StringComparison.OrdinalIgnoreCase)) ordered.Insert(0, entryName);
            else ordered.Add(entryName);
        }
        StringBuilder names = new StringBuilder();
        int matched = 0;
        for (int i = 0; i < ordered.Count; i++)
        {
            string entryName = ordered[i];
            matched++;
            names.Append(matched > 1 ? "," : "").Append(entryName);
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || entry.name != entryName) continue;
                AIActor candidate = null;
                try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); } catch { }
                if (candidate == null) continue;
                if (!string.IsNullOrEmpty(componentType))
                {
                    Type type = Type.GetType(componentType);
                    if (type != null && candidate.GetComponentInChildren(type, true) == null) continue;
                }
                how = "name=" + candidate.name + " guid=" + candidate.EnemyGuid + " candidates=[" + names + "]";
                return candidate;
            }
        }
        how = "no prefab matched (candidates=[" + names + "])";
        return null;
    }

    // ------------------------------------------------------------------
    // 阶段：同房间两具 Boss 的**独立**掷点（Trigger Twins / 双 Dragun 共用的代码路径）
    // ------------------------------------------------------------------
    // 每对两具 Actor 各自掷一次点：`differentPairs` 统计"两只结果不同"的对数（共享一次掷点则必然同为 0 或同为 1）。
    private IEnumerator JammedPairLoop(string stage, string label, AIActor prefabA, AIActor prefabB, string detail)
    {
        List<AIActor> pairs = new List<AIActor>();
        long rollsBefore = 0;
        if (role == "A")
        {
            if (prefabA == null)
            {
                JammedStage(stage, label, false, "no prefab resolvable: " + detail);
                yield break;
            }
            if (prefabB == null) prefabB = prefabA;
            rollsBefore = JammedCounter("jammedRolls");
            long twinsBefore = JammedCounter("jammedTwinPairedRolls");
            long bossRollsBefore = JammedCounter("jammedBossRolls");
            int differentPairs = 0;
            int jammedTotal = 0;
            for (int attempt = 0; attempt < JammedPairAttempts; attempt++)
            {
                AIActor first = JammedSpawnHost(stage, prefabA, attempt * 2, true);
                AIActor second = JammedSpawnHost(stage, prefabB, attempt * 2 + 1, true);
                if (first == null || second == null) break;
                pairs.Add(first);
                pairs.Add(second);
                yield return JammedWaitCounter("jammedRolls", rollsBefore + (attempt + 1) * 2,
                    stage + " pair " + attempt + " judged", 40f);
                if (failed) break;
                bool a = first.IsBlackPhantom;
                bool b = second.IsBlackPhantom;
                if (a != b) differentPairs++;
                if (a) jammedTotal++;
                if (b) jammedTotal++;
            }
            long twins = JammedCounter("jammedTwinPairedRolls") - twinsBefore;
            long bossRolls = JammedCounter("jammedBossRolls") - bossRollsBefore;
            int bossFlags = 0;
            for (int i = 0; i < pairs.Count; i++)
                if (pairs[i] != null && pairs[i].healthHaver != null && pairs[i].healthHaver.IsBoss) bossFlags++;
            Log("JAMMED-PAIRS stage=" + stage + " prefabA=" + prefabA.name + " prefabB=" + prefabB.name
                + " pairs=" + (pairs.Count / 2) + " jammed=" + jammedTotal + " differentPairs=" + differentPairs
                + " productTwins=" + twins + " bossRolls=" + bossRolls + " bossFlagged=" + bossFlags);
            bool ok = pairs.Count >= JammedPairAttempts && differentPairs > 0 && bossRolls >= pairs.Count;
            JammedStage(stage, label, ok, "prefabA=" + prefabA.name + " prefabB=" + prefabB.name
                + " pairs=" + (pairs.Count / 2) + " jammed=" + jammedTotal + " differentPairs=" + differentPairs
                + " productTwins=" + twins + " bossRolls=" + bossRolls + " bossFlagged=" + bossFlags
                + " " + detail);
        }
        yield return JammedObserve(stage, label, pairs, role == "A" ? rollsBefore + JammedPairAttempts * 2 : 0);
    }

    private IEnumerator JammedPairsStage(string stage, string[] keywords, string nameContains, string componentType,
        string label)
    {
        AIActor prefab = null;
        string how = "client side";
        if (role == "A")
        {
            prefab = JammedResolvePrefab(keywords, nameContains, componentType, out how);
            Log("JAMMED-PREFAB stage=" + stage + " found=" + (prefab != null ? prefab.name : "none") + " " + how);
        }
        yield return JammedPairLoop(stage, label, prefab, prefab, how);
    }

    // 阶段 ④：High Dragun 与它自己的 `AdvancedDraGunPrefab`（原生转换里前者会被销毁 ⇒ 夹具把两具真 prefab 同时种下）。
    private IEnumerator JammedDragunStage(string stage)
    {
        AIActor high = null;
        AIActor advanced = null;
        string how = "client side";
        if (role == "A")
        {
            high = JammedResolvePrefab(new string[] { "dragun" }, "dragun", "DraGunController", out how);
            if (high != null)
            {
                DraGunController controller = high.GetComponent<DraGunController>();
                if (controller != null) advanced = controller.AdvancedDraGunPrefab;
                if (advanced == null) advanced = EnemyDatabase.GetOrLoadByGuid(JammedAdvancedDraGunGuid);
            }
            Log("JAMMED-PREFAB stage=" + stage + " high=" + (high != null ? high.name : "none")
                + " advanced=" + (advanced != null ? advanced.name : "none") + " " + how);
        }
        yield return JammedPairLoop(stage, "dragun-independent", high, advanced,
            "high/advanced pair from the same native reference");
    }

    // ------------------------------------------------------------------
    // 阶段 ⑤：布局强制 Jam（无视 curse）—— 用游戏自己的 DungeonPlaceable + forceBlackPhantom
    // ------------------------------------------------------------------
    private IEnumerator JammedForcedStage(string stage)
    {
        List<AIActor> forced = new List<AIActor>();
        long rollsBefore = 0;
        long forcedBefore = 0;
        if (role == "A")
        {
            RoomHandler room = GameManager.Instance.Dungeon.data.Entrance;
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(JammedPlainEnemyGuid);
            if (prefab == null) { JammedStage(stage, "forced-curse0", false, "no plain prefab"); yield break; }
            DungeonPlaceable placeable = ScriptableObject.CreateInstance<DungeonPlaceable>();
            placeable.width = placeable.height = 1;
            placeable.respectsEncounterableDifferentiator = false;
            placeable.variantTiers = new List<DungeonPlaceableVariant>();
            DungeonPlaceableVariant variant = new DungeonPlaceableVariant();
            variant.percentChance = 1f;
            variant.enemyPlaceableGuid = JammedPlainEnemyGuid;
            variant.forceBlackPhantom = true;                                  // 布局强制的那个字段
            variant.prerequisites = new DungeonPrerequisite[0];
            variant.materialRequirements = new DungeonPlaceableRoomMaterialRequirement[0];
            placeable.variantTiers.Add(variant);
            IntVector2 cell = JammedSpawnCell(7, prefab.Clearance);
            IntVector2 local = new IntVector2(cell.x - room.area.basePosition.x, cell.y - room.area.basePosition.y);
            rollsBefore = JammedCounter("jammedRolls");
            forcedBefore = JammedCounter("jammedForced");
            GameObject spawned = null;
            try
            {
                int variantIndex;
                spawned = placeable.InstantiateObject(room, local, out variantIndex, 0, false, false);
            }
            catch (Exception error)
            {
                Log("JAMMED-FORCED instantiate failed: " + error.GetType().Name + " " + error.Message);
            }
            AIActor actor = spawned != null ? spawned.GetComponent<AIActor>() : null;
            if (actor == null)
            {
                JammedStage(stage, "forced-curse0", false, "the native placeable path produced no AIActor");
                yield break;
            }
            JammedQuiet(actor);
            jammedSpawnedObjects.Add(actor.gameObject);
            forced.Add(actor);
            Log("JAMMED-FORCED spawn prefab=" + actor.name + " forceFlag=" + (actor.ForceBlackPhantom ? 1 : 0)
                + " localCurse=" + PlayerStats.GetTotalCurse());
            yield return JammedWaitCounter("jammedRolls", rollsBefore + 1, stage + " the forced actor was judged", 25f);
            if (failed) yield break;
            long forceDelta = JammedCounter("jammedForced") - forcedBefore;
            bool ok = forceDelta >= 1 && actor.IsBlackPhantom;
            Log("JAMMED-FORCED result forceCounter=" + forceDelta + " jammed=" + (actor.IsBlackPhantom ? 1 : 0));
            JammedStage(stage, "forced-curse0", ok, "forceCounter=" + forceDelta
                + " jammed=" + (actor.IsBlackPhantom ? 1 : 0));
        }
        yield return JammedObserve(stage, "forced", forced, role == "A" ? rollsBefore + 1 : 0);
    }

    // ------------------------------------------------------------------
    // 阶段 ③：Double Lich（原生 intro 的 Prevent/Force 两道门禁）
    // ------------------------------------------------------------------
    private IEnumerator JammedLichStage(string stage)
    {
        List<AIActor> liches = new List<AIActor>();
        long rollsBefore = 0;
        long preventedBefore = 0;
        long forcedBefore = 0;
        string introSource = "none";
        if (role == "A")
        {
            GameManager.IsGunslingerPast = true;     // 原生 Double Lich 的开关（`LichIntroDoer.PlayerWalkedIn`）
            string how;
            AIActor prefab = JammedResolvePrefab(new string[] { "lich" }, "lich", "LichIntroDoer", out how);
            Log("JAMMED-PREFAB stage=" + stage + " found=" + (prefab != null ? prefab.name : "none") + " " + how);
            if (prefab == null)
            {
                JammedStage(stage, "lich-gates", false, "no lich prefab resolvable: " + how);
                yield break;
            }
            rollsBefore = JammedCounter("jammedRolls");
            preventedBefore = JammedCounter("jammedPrevented");
            forcedBefore = JammedCounter("jammedForced");
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            AIActor first = JammedSpawnHost(stage, prefab, 0, true);
            if (first != null)
            {
                liches.Add(first);
                // 原生路径：`LichIntroDoer.PlayerWalkedIn` 会把这一具标成 Prevent、再 spawn 第二具标成 Force。
                // 与原生时机一样，这句在 spawn 的**同一帧**执行（`AIActor.Start` 还没跑）。
                try
                {
                    LichIntroDoer doer = first.GetComponentInChildren<LichIntroDoer>(true);
                    if (doer != null)
                    {
                        doer.PlayerWalkedIn(player, new List<tk2dSpriteAnimator>());
                        introSource = "native-intro";
                    }
                    else introSource = "no-doer";
                }
                catch (Exception error)
                {
                    introSource = "intro-threw:" + error.GetType().Name;
                    Log("JAMMED-LICH intro threw: " + error.GetType().Name + " " + error.Message);
                }
            }
            // 原生 intro 之后，同 prefab 的第二具（由原生代码 spawn）应当带着 ForceBlackPhantom 出现。
            yield return YieldUnscaled(0.5f);
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor == null || actor.EnemyGuid != prefab.EnemyGuid) continue;
                if (!liches.Contains(actor)) liches.Add(actor);
            }
            // 兜底（也是有意的第二组对照）：同一帧给两具新 clone 分别打 Prevent / Force 标记。
            AIActor preventClone = JammedSpawnHost(stage, prefab, 1, true);
            if (preventClone != null)
            {
                preventClone.PreventBlackPhantom = true;
                liches.Add(preventClone);
            }
            AIActor forceClone = JammedSpawnHost(stage, prefab, 2, true);
            if (forceClone != null)
            {
                forceClone.ForceBlackPhantom = true;
                liches.Add(forceClone);
            }
            // Prevent 门禁那一支不掷点（产品在 `JammedDecide` 里先返回），所以只软等一次再按标记判定。
            yield return JammedSoftWaitCounter("jammedRolls", rollsBefore + 1, stage + " lich decisions", 4f);
            int jammed = 0;
            int prevented = 0;
            int forced = 0;
            foreach (AIActor actor in liches)
            {
                if (actor == null) continue;
                if (actor.IsBlackPhantom) jammed++;
                if (actor.PreventBlackPhantom) prevented++;
                if (actor.ForceBlackPhantom) forced++;
            }
            long preventedCount = JammedCounter("jammedPrevented") - preventedBefore;
            long forcedCount = JammedCounter("jammedForced") - forcedBefore;
            bool ok = prevented > 0 && forced > 0 && forcedCount >= 1 && preventedCount >= 1;
            Log("JAMMED-LICH stage=" + stage + " liches=" + liches.Count + " jammed=" + jammed
                + " preventFlagged=" + prevented + " forceFlagged=" + forced + " intro=" + introSource
                + " productPrevented=" + preventedCount + " productForced=" + forcedCount);
            JammedStage(stage, "lich-gates", ok, "liches=" + liches.Count + " jammed=" + jammed
                + " preventFlagged=" + prevented + " forceFlagged=" + forced + " intro=" + introSource
                + " productPrevented=" + preventedCount + " productForced=" + forcedCount);
        }
        int rollable = 0;
        for (int i = 0; i < liches.Count; i++) if (liches[i] != null && !liches[i].PreventBlackPhantom) rollable++;
        yield return JammedObserve(stage, "lich", liches, role == "A" ? rollsBefore + rollable : 0);
    }

    // ------------------------------------------------------------------
    // 阶段 ①：Beholster 的火箭攻击（Jam 后 4 发 vs 未 Jam 2 发）
    // ------------------------------------------------------------------
    private static BeholsterRocketBehavior JammedRocketBehavior(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null) return null;
        foreach (AttackBehaviorBase behavior in actor.behaviorSpeculator.AttackBehaviors)
        {
            BeholsterRocketBehavior direct = behavior as BeholsterRocketBehavior;
            if (direct != null) return direct;
            AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
            if (group == null) continue;
            foreach (AttackBehaviorGroup.AttackGroupItem item in group.AttackBehaviors)
            {
                BeholsterRocketBehavior nested = item.Behavior as BeholsterRocketBehavior;
                if (nested != null) return nested;
            }
        }
        return null;
    }

    private static int JammedPrivateInt(object instance, string name)
    {
        if (instance == null) return -1;
        FieldInfo field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        return field == null ? -1 : Convert.ToInt32(field.GetValue(instance), CultureInfo.InvariantCulture);
    }

    private static string JammedTentacleState(AIActor actor)
    {
        if (actor == null) return "-";
        BeholsterController controller = actor.GetComponent<BeholsterController>();
        if (controller == null) return "no-controller";
        FieldInfo field = typeof(BeholsterController).GetField("m_tentacles", BindingFlags.Instance | BindingFlags.NonPublic);
        BeholsterTentacleController[] tentacles = field == null ? null : field.GetValue(controller) as BeholsterTentacleController[];
        if (tentacles == null) return "no-tentacles";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < tentacles.Length; i++)
        {
            if (tentacles[i] == null) { text.Append(i > 0 ? "," : "").Append("null"); continue; }
            text.Append(i > 0 ? "," : "").Append(tentacles[i].IsReady ? "ready" : "waiting")
                .Append(":cd").Append(JammedPrivateInt(tentacles[i], "m_cooldown"));
        }
        return text.ToString();
    }

    private IEnumerator JammedDriveRockets(string stage, AIActor boss, bool jammed, bool control)
    {
        BeholsterRocketBehavior behavior = JammedRocketBehavior(boss);
        if (behavior == null)
        {
            JammedStage(stage + (control ? "-control" : "-jammed"), "beholster-rockets", false,
                "no BeholsterRocketBehavior on " + (boss != null ? boss.name : "null"));
            yield break;
        }
        behavior.Init(boss.gameObject, boss, boss.aiShooter);
        behavior.Start();
        behavior.LineOfSight = false;                       // 跳过房间射线，其余判据保持原生
        boss.OverrideTarget = GameManager.Instance.PrimaryPlayer.specRigidbody;
        int angles = behavior.FiringAngles != null ? behavior.FiringAngles.Length : -1;
        int tentacles = behavior.Tentacles != null ? behavior.Tentacles.Length : -1;
        long firesBefore = JammedTentacleFires(boss);
        int fires = 0;
        bool finished = false;
        bool ranContinuous = false;
        float until = Time.realtimeSinceStartup + 20f;
        BehaviorResult started = behavior.Update();
        if (started == BehaviorResult.RunContinuous)
        {
            ranContinuous = true;
            while (Time.realtimeSinceStartup < until)
            {
                // 原生 speculator 就是这么喂时钟的（`BehaviorSpeculator.cs:597`）：先 SetDeltaTime 再 Upkeep。
                behavior.SetDeltaTime(BraveTime.DeltaTime);
                behavior.Upkeep();
                if (behavior.ContinuousUpdate() == ContinuousBehaviorResult.Finished) { finished = true; break; }
                yield return null;
            }
            behavior.EndContinuousUpdate();
        }
        fires = (int)(JammedTentacleFires(boss) - firesBefore);
        int fireIndex = JammedPrivateInt(behavior, "m_fireIndex");
        string slotName = control ? "control" : "jammed";
        bool ok = finished && angles > 0 && fires == (jammed ? angles * 2 : angles) && fireIndex == fires;
        Log("JAMMED-BEHOLSTER stage=" + stage + " which=" + slotName + " jammed=" + (jammed ? 1 : 0)
            + " nativeFires=" + fires + " fireIndex=" + fireIndex + " angles=" + angles
            + " tentacles=" + tentacles + " windUp=" + behavior.WindUpTime
            + " fireCooldown=" + behavior.FireCooldown + " started=" + started
            + " finished=" + (finished ? 1 : 0) + " ranContinuous=" + (ranContinuous ? 1 : 0)
            + " tentacleState=" + JammedTentacleState(boss));
        JammedStage(stage + (control ? "-control" : "-jammed"), "beholster-rockets", ok,
            "nativeFires=" + fires + " fireIndex=" + fireIndex + " angles=" + angles
            + " jammed=" + (jammed ? 1 : 0) + " finished=" + (finished ? 1 : 0));
    }

    private IEnumerator JammedBeholsterStage(string stage)
    {
        AIActor prefab = null;
        AIActor control = null;
        AIActor jammedBoss = null;
        string how = "client side";
        List<AIActor> controlSet = new List<AIActor>();
        long controlRolls = 0;
        if (role == "A")
        {
            prefab = JammedResolvePrefab(new string[] { "beholster" }, "beholster", "BeholsterRocketBehavior", out how);
            Log("JAMMED-PREFAB stage=" + stage + " found=" + (prefab != null ? prefab.name : "none") + " " + how);
            if (prefab == null)
            {
                JammedStage(stage, "beholster-rockets", false, "no beholster prefab resolvable: " + how);
                yield break;
            }
            // 对照组：编排里已经把 curse 压到 0（Boss 表 7 点以下恒 0%）⇒ 这一具必然不 Jam。
            controlRolls = JammedCounter("jammedRolls");
            control = JammedSpawnBossHost(stage, prefab, 0);
            if (control == null) yield break;
            controlSet.Add(control);
        }
        yield return JammedObserve(stage + "-control", "beholster", controlSet, role == "A" ? controlRolls + 1 : 0);
        if (failed) yield break;
        if (role == "A" && control != null && control.IsBlackPhantom)
        {
            JammedStage(stage, "beholster-rockets", false, "the control boss was jammed at curse mean 0");
            yield break;
        }
        // 命中组：四端 curse → 10（均值 10，Boss 表 50%）⇒ 反复种直到 Jam（上限 `JammedBeholsterTries` 次）。
        yield return JammedCurseStage("curse-beholster10", new int[] { 10, 10, 10, 10 });
        if (failed) yield break;
        List<AIActor> hitSet = new List<AIActor>();
        long hitRolls = 0;
        if (role == "A")
        {
            hitRolls = JammedCounter("jammedRolls");
            for (int attempt = 0; attempt < JammedBeholsterTries; attempt++)
            {
                AIActor candidate = JammedSpawnBossHost(stage, prefab, attempt + 2);
                if (candidate == null) yield break;
                yield return JammedWaitCounter("jammedRolls", hitRolls + attempt + 1,
                    stage + " candidate " + attempt + " judged", 25f);
                if (failed) yield break;
                if (candidate.IsBlackPhantom) { jammedBoss = candidate; break; }
                candidate.healthHaver.ApplyDamage(1000000f, Vector2.up, "etgm-jammed-discard",
                    CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                jammedSpawnedObjects.Remove(candidate.gameObject);
            }
            if (jammedBoss == null)
            {
                JammedStage(stage, "beholster-rockets", false,
                    "no jammed beholster after " + JammedBeholsterTries + " spawns at curse mean 10");
            }
            else
            {
                hitSet.Add(jammedBoss);
                Log("JAMMED-BEHOLSTER picked jammedInstance=" + jammedBoss.gameObject.GetInstanceID()
                    + " controlInstance=" + control.gameObject.GetInstanceID());
            }
        }
        yield return JammedObserve(stage + "-hit", "beholster", hitSet, role == "A" && jammedBoss != null ? hitRolls + 1 : 0);
        if (failed) yield break;
        // 驱动两具 Boss 的火箭行为（先给玩家一段原生无敌：夹具安全，不改产品）。
        PlayerController[] players = GameManager.Instance.AllPlayers;
        for (int i = 0; i < players.Length; i++)
            if (players[i] != null && players[i].healthHaver != null) players[i].healthHaver.TriggerInvulnerabilityPeriod(30f);
        if (role == "A" && control != null && jammedBoss != null)
        {
            yield return JammedDriveRockets(stage, jammedBoss, true, false);
            yield return JammedDriveRockets(stage, control, false, true);
        }
        else
        {
            yield return YieldUnscaled(3f);
        }
        yield return JammedBarrier("jammed-beholster-driven-" + stage);
    }

    // ------------------------------------------------------------------
    // 输出
    // ------------------------------------------------------------------
    private void JammedWriteRows()
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "jammed-rows.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\tstage\tlabel\tkey\tboss\tnormal\tforced\tprevent\tlocalJammed"
                + "\tmirrorKnown\tmirrorJammed\tmirrorApplied\tcurseMean\troll\thpBefore\thpAfter\thealthMax"
                + "\treplica\tspawnHealthMax\tbonusPercent\tbonusFlat\tglobalPercent\tglobalFlat"
                + "\tglobalBossPercent\tglobalBossFlat\tmovementMultiplier\tcooldownMultiplier\tmaxTotalHealth");
            for (int i = 0; i < jammedRows.Count; i++)
            {
                JammedRow row = jammedRows[i];
                file.WriteLine(role + "\t" + Field<byte>("mySlot") + "\t" + row.stage + "\t" + row.label + "\t"
                    + row.key + "\t" + (row.boss ? 1 : 0) + "\t" + (row.normal ? 1 : 0) + "\t"
                    + (row.forcedFlag ? 1 : 0) + "\t"
                    + (row.preventFlag ? 1 : 0) + "\t" + (row.localJammed ? 1 : 0) + "\t"
                    + (row.mirrorKnown ? 1 : 0) + "\t" + (row.mirrorJammed ? 1 : 0) + "\t"
                    + (row.mirrorApplied ? 1 : 0) + "\t" + Number(row.mirrorCurseMean) + "\t"
                    + Number(row.mirrorRoll) + "\t" + Number(row.mirrorHpBefore) + "\t"
                    + Number(row.mirrorHpAfter) + "\t" + Number(row.healthMax) + "\t"
                    + (row.replica ? 1 : 0) + "\t" + Number(row.spawnHealthMax) + "\t"
                    + Number(row.bonusPercent) + "\t" + Number(row.bonusFlat) + "\t"
                    + Number(row.globalPercent) + "\t" + Number(row.globalFlat) + "\t"
                    + Number(row.globalBossPercent) + "\t" + Number(row.globalBossFlat) + "\t"
                    + Number(row.movementMultiplier) + "\t" + Number(row.cooldownMultiplier) + "\t"
                    + Number(row.maxTotalHealth));
            }
        }
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "jammed-stages.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\tstage\texpect\tok\tdetail\trolls\tjams\tstats\tforced\tprevented"
                + "\ttwins\tbossRolls\tbossJams\thpChecks\thpBad");
            for (int i = 0; i < jammedStageLines.Count; i++) file.WriteLine(jammedStageLines[i]);
        }
        Log("JAMMED-ROWS role=" + role + " slot=" + Field<byte>("mySlot") + " rows=" + jammedRows.Count
            + " stages=" + jammedStageLines.Count);
    }

    private void JammedWriteProductState()
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "lifecycle-" + role + ".tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tscenario\tslot\tproductChecks\tproductFailures");
            file.WriteLine(role + "\tjammed\t" + Field<byte>("mySlot") + "\t" + productChecks + "\t" + productFailures);
        }
        Log("JAMMED-RESULT role=" + role + " productChecks=" + productChecks + " productFailures=" + productFailures);
    }

    private void JammedCleanup()
    {
        if (role != "A") return;
        for (int i = 0; i < jammedSpawnedObjects.Count; i++)
        {
            GameObject spawned = jammedSpawnedObjects[i];
            if (spawned == null) continue;
            AIActor actor = spawned.GetComponent<AIActor>();
            if (actor == null || actor.healthHaver == null) continue;
            if (actor.healthHaver.GetCurrentHealth() <= 0f) continue;
            actor.healthHaver.ApplyDamage(1000000f, Vector2.up, "etgm-jammed-clear",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        }
        jammedSpawnedObjects.Clear();
    }

    // ------------------------------------------------------------------
    // 编排
    // ------------------------------------------------------------------
    private IEnumerator RunJammedScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        // This four-seat fixture tests the curse table alone. A saved Hard/Hell bonus
        // would invalidate both zero-curse controls before any rolls are observed.
        RunDifficultyRules rules = (RunDifficultyRules)InvokeWith("GetActiveFloorDifficultyRules");
        Check(rules.ActiveFloorPlayerCount == 4, "jammed fixture: four players locked for this floor");
        Check(rules.MobJamPp == 0 && rules.BossJamPp == 0
            && !rules.HasFlag(RunDifficultyRules.FlagForceJamEligibleBoss),
            "jammed fixture: select Normal for curse-only controls (no difficulty jam bonuses)");
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        Log("JAMMED-BEGIN role=" + role + " slot=" + Field<byte>("mySlot")
            + " baseLevelHealthModifier=" + AIActor.BaseLevelHealthModifier.ToString("R", CultureInfo.InvariantCulture)
            + " room=" + (GameManager.Instance.Dungeon.data.Entrance != null
                ? GameManager.Instance.Dungeon.data.Entrance.GetRoomName() : "null")
            + " connected=" + Map("peers").Count);
        JammedSurveyPrefabs(new string[] { "beholster", "bro", "smiley", "shades", "twin", "dragun", "lich", "king" });

        // 阶段 1：四端 curse = 0 ⇒ 频率表 0% 档（确定性：任何一次命中都是缺陷）
        yield return JammedCurseStage("curse-0", new int[] { 0, 0, 0, 0 });
        if (failed) yield break;
        yield return JammedMassStage("mass-curse0", JammedMassCount, true, true);
        if (failed) yield break;

        // 阶段 2：主机 0 / 三客户端 12 ⇒ 均值 round(36/4)=9（25% 行）。主机自己 curse 是 0，
        //         所以"主机读自己 curse"这条旧路径在这里必然 0 命中 ⇒ 命中即证明用的是四人均值。
        //         这一档只作读数（12 次 25% 抽到 0 命中本身有 3% 概率，不足以当门禁）。
        yield return JammedCurseStage("curse-split9", new int[] { 0, 12, 12, 12 });
        if (failed) yield break;
        yield return JammedMassStage("mass-split9", JammedMassCount, false, false);
        if (failed) yield break;

        // 阶段 3：主机 0 / 三客户端 13,13,14 ⇒ 均值 10（50% 行）。主机自己仍是 0 ⇒ 命中只能来自四人均值；
        //         这一档同时是频率表的门禁（0 命中在 50% 下的概率是 2.4e-4）。
        yield return JammedCurseStage("curse-split10", new int[] { 0, 13, 13, 14 });
        if (failed) yield break;
        yield return JammedMassStage("mass-split10", JammedMassCount, false, true);
        if (failed) yield break;

        // 阶段 4：四端 10 ⇒ 均值 10（50% 档）
        yield return JammedCurseStage("curse-mean10", new int[] { 10, 10, 10, 10 });
        if (failed) yield break;
        yield return JammedMassStage("mass-mean10", JammedMassCount, false, true);
        if (failed) yield break;
        JammedCleanup();
        yield return JammedBarrier("jammed-mass-cleared");

        // 阶段 ⑤：布局强制（curse 归零）
        yield return JammedCurseStage("curse-forced0", new int[] { 0, 0, 0, 0 });
        if (failed) yield break;
        yield return JammedForcedStage("forced");
        if (failed) yield break;

        // 阶段 ②/④：同房间两具 Boss 的独立判定
        yield return JammedCurseStage("curse-pairs10", new int[] { 10, 10, 10, 10 });
        if (failed) yield break;
        yield return JammedPairsStage("twins", new string[] { "bro" }, "bro", "BulletBrosIntroDoer",
            "twins-independent");
        if (failed) yield break;
        yield return JammedDragunStage("dragun");
        if (failed) yield break;

        // 阶段 ③：Double Lich
        yield return JammedLichStage("lich");
        if (failed) yield break;

        // 阶段 ①：Beholster（对照组用 curse 0，随后本阶段内部再抬到 10）
        yield return JammedCurseStage("curse-beholster0", new int[] { 0, 0, 0, 0 });
        if (failed) yield break;
        yield return JammedBeholsterStage("beholster");
        if (failed) yield break;

        JammedCleanup();
        JammedWriteRows();
        JammedWriteProductState();
        yield return JammedBarrier("jammed-complete");
        Log("JAMMED-DONE role=" + role);
    }
}
