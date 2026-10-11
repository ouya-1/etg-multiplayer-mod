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
using InControl;
using UnityEngine;
using UnityEngine.SceneManagement;

// P5-15a / P5-16a / P5-17a 的**定向实跑**夹具（F.65 判定"代码面无缺口，只欠非主机端实跑"）。
// 一次四开跑把三条取完（F.124 的 "A 场景=陷阱/可交互/部件/捷径/保存"），每条各自落一份 tsv：
//
//   * `progression-part.tsv`    （P5-15a 铁匠 Bullet 部件）
//       主机用**产品自己的世界生成观察点**（`LootEngine.SpawnItem` ⇒ `WorldLootSpawnPostfix`）放下一件
//       真实的 Bullet 部件；四端都要看到这个实体；**非主机端 B 走原生碰撞把它拿走**；四端都要看到实体
//       消失；部件只进 B 的库存。另记 `IsPrimaryPlayer` / `AllPlayers.Length` —— F.64 用来判定
//       "D29 门禁结构性已满足"的两条前提，必须在**非主机端**也成立。
//       本条分两段：① 第一层里证"部件的**世界状态**四端一致"（主机经产品自己的 `LootEngine.SpawnItem`
//       观察点放下、四端同位置可见、非主机原生拾取后只有他自己那份消失）；② **阶段 3 原生下潜到 Forge**，
//       由非主机端把手上那件部件**走原生对话交给真的铁匠**（`BlacksmithDetectItem`/`TakeBlacksmithPickup`
//       是房间 FSM 里的数据，只有在 Forge 才存在）—— 2026-09-22 实测 `run=20260922-035903-173` 通过：
//       四端同一份需求表（`348/351/349/350`）、每端各交一次（`native take A=1 B=1 C=1 D=1`）、
//       四端自己的存档对需求标志一致 `00000 -> 10000`，且 B 交的正是它**本局原生拾取**到的那件（`id=348`）。
//       交付动作的**唯一门禁**（`TalkDoerLite.Interact` 里的 `!interactor.IsPrimaryPlayer && PreventCoopInteraction`）
//       在非主机端不成立，由 tailor 阶段实测的 `interactPassed`（那位 NPC 的 `PreventCoopInteraction=true`）作证。
//
//   * `progression-tailor.tsv`  （P5-16a Tailor/Sherpa 电梯材料 + 捷径按 host 放行）
//       大厅电梯房那位 NPC（内部名 Sherpa，即清单里的 Tailor）是**真实场景对象**：夹具按 FSM 里的
//       `SherpaDetectItem`/`TakeSherpaPickup` 反查他，按他 FSM 自己的 `pickupId` 与空响币/钥匙/弹壳/HC
//       把材料备齐，然后**非主机端 B** 走原生 `TalkDoerLite.Interact` + 原生对话推进（注入的只是
//       "按下交互键"这一路输入，与矿车夹具注入摇杆同源）真的把材料交出去。
//       ⚠️ 收材料那台 FSM **不在大厅**（F.134 四次尝试 `native 0/0/0`）：全游戏唯一的 spawn 点是
//       `ElevatorArrivalController.ConfigureOnPlacement` 在 `READY_FOR_UNLOCKS` + "本档未解锁"时实例化的
//       `Global Prefabs/ElevatorMaintenanceSign`，而**唯一会出牌的格子是第 2 层 GUNGEON 且
//       `!UNLOCK1_COMPLETE`**（F.135）⇒ 夹具从第 1 层层末电梯**原生下潜**到第 2 层到达厅，在那里盘点
//       这面牌子（tileset / 放置时的 READY / `UNLOCK1_COMPLETE` 三条分支输入逐端读出）并由 B 交材料；
//       `sign*` 一组列就是这一段：`signPresent/signName/signActions/signDemand` 是"牌子在不在、身上有
//       什么动作"的只读盘点，`signBefore/After`+`signElementsBefore/After` 是四端各自在**同一道屏障**
//       前后量的读数（只有动手那端允许变）。
//       "捷径按 host 放行"（D33）的证据走**产品自己的编解码链**：主机用
//       `CaptureCheckpointNativeContext` + `WriteCheckpointNativeContext`（检查点转移用的同一对函数）
//       把**主机自己的原生上下文**（含主机的 `GungeonFlags`）写成 blob，非主机端用
//       `ReadCheckpointNativeContext` + `ApplyCheckpointNativeContext`（继续局恢复用的同一对函数）
//       应用它 ⇒ `GameStatsManager.GetFlag` 被产品的 `CheckpointGenerationFlagPrefix` 前缀改写成
//       **主机检查点的标志集**，原生 `ShortcutElevatorController.DetermineAvailableShortcuts()`
//       随之按主机放行；窗口关掉后各端回到"自己的存档"（D33 的另一半：解锁各机独立）。
//
//   * `progression-save.tsv`    （P5-17a 电梯房保存按钮 + 元进度）
//       四端各自进本层那台层末电梯（`ElevatorDepartureController`）的房间，把它连同它
//       `ConfigureOnPlacement` 里生成的 `Global Prefabs/CryoElevatorButton` 唤醒，然后走**按钮的原生
//       回调链** `SwitchToCryoElevator()` → `DoCryoDeparture(playerless: false)` —— 这正是"层末保存并
//       退出"：`GameManager.DoMidgameSave` + `GameStatsManager.Save` + 回选人界面。
//       四端在保存前写**互不相同**的元进度（HC = 10×(slot+1)，只有主机持有 `SHERPA_UNLOCK1_COMPLETE`），
//       保存后从**各端自己的存档文件**读回（`SaveManager.Load`）：`ActiveA.game` 的
//       `levelSaved`/关卡货币、`SlotA.save` 的 HC 与标志 ⇒ 各机独立（D32/D33）且跨退出不丢；
//       最后再走一次原生 Continue 重进，核对在线值（拿不到就如实记 `restoredLevel=-`）。
public sealed partial class FourPlayerScenario
{
    private static readonly BindingFlags ProgInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly BindingFlags ProgStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string ProgressionScenarioName = "progression";

    private bool ProgressionRun
    {
        get { return Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") == ProgressionScenarioName; }
    }

    // ------------------------------------------------------------------
    // 对话推进注入（与矿车夹具的虚拟摇杆同源：只在本端 `InteractAction` 上、只在推进窗口里）。
    // `DialogueBox.OnUpdate` 读的是 `BraveInput.WasAdvanceDialoguePressed` ⇒ `MenuInteractPressed`
    // ⇒ `ActiveActions.InteractAction.WasPressed`，所以拦下这一个 getter 就等于替玩家按下交互键。
    // ------------------------------------------------------------------
    private OneAxisInputControl progressionInteractControl;
    private int progressionPressFrames;
    private long progressionPressInjected;
    // 阶段 2 种下的那件部件（铁匠阶段要接着用它：四端都拿同一件、B 的那件是原生交互捡的）。
    private int progressionPartId = -1;
    private string progressionPartName = "-";

    private void InstallProgressionTestHooks()
    {
        if (!ProgressionRun) return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.progression");
        MethodInfo getter = AccessTools.PropertyGetter(typeof(OneAxisInputControl), "WasPressed");
        if (getter == null)
        {
            Log("PROGRESSION fixture: OneAxisInputControl.WasPressed 没有 getter，对话推进注入停用");
            return;
        }
        harmony.Patch(getter, prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("InjectProgressionInteract")));
        Log("PROGRESSION fixture: 对话推进注入就位（只替换本端交互键的 WasPressed）");
        InstallProgressionNativeHooks(harmony);
    }

    public static bool InjectProgressionInteract(OneAxisInputControl __instance, ref bool __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.progressionPressFrames <= 0
            || !ReferenceEquals(test.progressionInteractControl, __instance)) return true;
        test.progressionPressFrames--;
        test.progressionPressInjected++;
        __result = true;
        return false;
    }

    private void ProgressionArmPress(int frames) { progressionPressFrames = frames; }

    // ------------------------------------------------------------------
    // 原生"收材料"动作的观察点（P5-16a/P5-15a 的真正证据）
    //
    // 这两条条目要证的是"**非主机端把东西真的交出去了**"。位标志翻了不等于东西交出去了：
    // 实测 20260920-150754-137 里 B 与大厅那位 NPC 说完话，`SHERPA_UNLOCK1_REWARDED` 就翻了，
    // 但那时 `SHERPA_UNLOCK1_ELEMENT1..4` 全是 0 —— 那是他那台 FSM 的"给奖励"分支，不是交材料。
    // 所以这里给 vanilla 那两族动作挂**只读**的 postfix（`OnEnter` + 真正的"拿走"那一步），
    // 记下它们到底跑没跑、有没有真的从本端玩家身上拿走东西。夹具只观察，不改行为。
    // ------------------------------------------------------------------
    private long progressionSherpaDetect;
    private long progressionSherpaPrepare;
    private long progressionSherpaTake;
    private long progressionSherpaTakeOk;
    private long progressionSmithDetect;
    private long progressionSmithTake;
    private long progressionSmithTakeOk;
    private long progressionNativeFlags;

    private void ProgNative(string message) { ProgLine("native " + message); }

    private void InstallProgressionNativeHooks(Harmony harmony)
    {
        string[,] patches = new string[,] {
            { "HutongGames.PlayMaker.Actions.SherpaDetectItem", "OnEnter", "ProgressionSherpaDetectPostfix" },
            { "HutongGames.PlayMaker.Actions.PrepareTakeSherpaPickup", "OnEnter", "ProgressionSherpaPreparePostfix" },
            { "HutongGames.PlayMaker.Actions.TakeSherpaPickup", "OnEnter", "ProgressionSherpaTakePostfix" },
            { "HutongGames.PlayMaker.Actions.TakeSherpaPickup", "TakeAwayPickup", "ProgressionTakeAwayPostfix" },
            { "HutongGames.PlayMaker.Actions.BlacksmithDetectItem", "OnEnter", "ProgressionSmithDetectPostfix" },
            { "HutongGames.PlayMaker.Actions.TakeBlacksmithPickup", "OnEnter", "ProgressionSmithTakePostfix" },
            { "HutongGames.PlayMaker.Actions.TakeBlacksmithPickup", "TakeAwayPickup", "ProgressionSmithTakeAwayPostfix" },
            { "HutongGames.PlayMaker.Actions.SetSaveFlag", "OnEnter", "ProgressionSetSaveFlagPostfix" },
            { "ElevatorArrivalController", "ConfigureOnPlacement", "ProgressionArrivalPlacementPostfix" },
        };
        // 一条挂不上不该带走其余几条（这一族动作是本装反编译里逐条核过的，但版本差异要能如实报出来）。
        for (int i = 0; i < patches.GetLength(0); i++)
        {
            try
            {
                Type target = AccessTools.TypeByName(patches[i, 0]);
                if (target == null) { Log("PROGRESSION fixture: 没有 " + patches[i, 0]); continue; }
                MethodInfo method = AccessTools.Method(target, patches[i, 1]);
                if (method == null) { Log("PROGRESSION fixture: " + patches[i, 0] + "." + patches[i, 1] + " 不存在"); continue; }
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod(patches[i, 2])));
            }
            catch (Exception error)
            {
                Log("PROGRESSION fixture: " + patches[i, 0] + "." + patches[i, 1] + " 观察点没挂上 " + error.Message);
            }
        }
        Log("PROGRESSION fixture: 原生收材料动作观察点就位（只读 postfix）");
    }

    private static string ProgState(object action)
    {
        object fsm = ProgMember(action, "Fsm");
        object name = fsm == null ? null : ProgMember(fsm, "ActiveStateName");
        return name == null ? "-" : name.ToString();
    }

    public static void ProgressionSherpaDetectPostfix(HutongGames.PlayMaker.Actions.SherpaDetectItem __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || __instance == null) return;
        test.progressionSherpaDetect++;
        int targets = __instance.AllValidTargets == null ? -1 : __instance.AllValidTargets.Count;
        object id = ProgFsmValue(__instance, "pickupId");
        test.ProgNative("sherpa DetectItem type=" + __instance.detectType + " id="
            + (id == null ? "-" : id.ToString()) + " matched=" + targets
            + " state=" + ProgState(__instance));
    }

    public static void ProgressionSherpaPreparePostfix(HutongGames.PlayMaker.Actions.PrepareTakeSherpaPickup __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || __instance == null) return;
        test.progressionSherpaPrepare++;
        test.ProgNative("sherpa PrepareTakePickup index=" + __instance.CurrentPickupTargetIndex
            + " state=" + ProgState(__instance));
    }

    public static void ProgressionSherpaTakePostfix(HutongGames.PlayMaker.Actions.TakeSherpaPickup __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || __instance == null) return;
        test.progressionSherpaTake++;
        test.ProgNative("sherpa TakePickup state=" + ProgState(__instance));
    }

    // `TakeAwayPickup` 的返回值就是"东西真的从本端玩家身上拿走了没有"。
    public static void ProgressionTakeAwayPostfix(PlayerController player, int pickupId, bool __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null) return;
        test.progressionSherpaTakeOk += __result ? 1 : 0;
        test.ProgNative("sherpa TakeAwayPickup id=" + pickupId + " took=" + __result);
    }

    public static void ProgressionSmithDetectPostfix(HutongGames.PlayMaker.Actions.BlacksmithDetectItem __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || __instance == null) return;
        test.progressionSmithDetect++;
        string desire = "-";
        try { desire = ProgressionDesireText(__instance.GetCurrentDesire()); }
        catch (Exception error) { desire = "read-error:" + error.Message; }
        test.ProgNative("smith DetectItem desire=" + desire + " state=" + ProgState(__instance));
    }

    public static void ProgressionSmithTakePostfix(HutongGames.PlayMaker.Actions.TakeBlacksmithPickup __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || __instance == null) return;
        test.progressionSmithTake++;
        test.ProgNative("smith TakePickup state=" + ProgState(__instance));
    }

    public static void ProgressionSmithTakeAwayPostfix(PlayerController player, int pickupId, bool __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null) return;
        test.progressionSmithTakeOk += __result ? 1 : 0;
        test.ProgNative("smith TakeAwayPickup id=" + pickupId + " took=" + __result);
    }

    // 只记与那两位 NPC 有关的 `SetSaveFlag`：位标志是被哪台 FSM 的哪个状态写下的，
    // 这正是"交材料"与"发奖励"两条分支的分水岭。
    public static void ProgressionSetSaveFlagPostfix(HutongGames.PlayMaker.Actions.SetSaveFlag __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || __instance == null) return;
        string owner = __instance.Owner == null ? "-" : __instance.Owner.name;
        if (owner.IndexOf("Sherpa", StringComparison.OrdinalIgnoreCase) < 0
            && owner.IndexOf("Shortcut", StringComparison.OrdinalIgnoreCase) < 0
            && owner.IndexOf("Blacksmith", StringComparison.OrdinalIgnoreCase) < 0
            && owner.IndexOf("Maintenance", StringComparison.OrdinalIgnoreCase) < 0) return;
        test.progressionNativeFlags++;
        test.ProgNative("SetSaveFlag owner=" + owner + " flag=" + __instance.targetFlag + " value="
            + (__instance.value == null ? "-" : __instance.value.Value.ToString())
            + " state=" + ProgState(__instance));
    }

    // ------------------------------------------------------------------
    // P5-16a 的正确现场（F.135）：`Global Prefabs/ElevatorMaintenanceSign` 全游戏**唯一**的 spawn 点在
    // `ElevatorArrivalController.ConfigureOnPlacement`（`:78-114`），而它是**关卡组装**时读标志的
    // ⇒ "出不出牌"只由三个输入决定：放置时的 tileset、`SHERPA_READY_FOR_UNLOCKS`、`SHERPA_UNLOCK1_COMPLETE`。
    // 这里给 `ConfigureOnPlacement` 挂一个**只读** postfix，把这三个输入连同"这一下到底实例化了没有"
    // 一起记下来：一条出不来的跑，这就是"为什么出不了牌"的可复核读数，而不是一句"没找到"。
    // ------------------------------------------------------------------
    private int progSignPlacements;
    private string progSignPlacementText = "-";

    public static void ProgressionArrivalPlacementPostfix(ElevatorArrivalController __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || __instance == null) return;
        int signs = ProgressionSignCount(__instance.gameObject.scene);
        test.progSignPlacements++;
        test.progSignPlacementText = "tileset=" + ProgressionTilesetName()
            + " ready=" + ProgFlag(ProgressionFlag(GungeonFlags.SHERPA_READY_FOR_UNLOCKS))
            + " unlock1=" + ProgFlag(ProgressionFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE))
            + " signs=" + signs;
        test.ProgLine("sign: ConfigureOnPlacement " + test.progSignPlacementText + " owner="
            + __instance.name + " pos=" + __instance.transform.position
            + " level=" + ProgressionLoadedLevelName());
    }

    // `Global Prefabs/ElevatorMaintenanceSign` 是**无父物体**实例化出来的（`ConfigureOnPlacement:112-113`
    // 只给位置与朝向）⇒ 它就是那个场景的一个根物体，名字里带着 `MaintenanceSign`。
    private static int ProgressionSignCount(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return 0;
        int count = 0;
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
            if (roots[i] != null) count += ProgressionSignIn(roots[i].transform);
        return count;
    }

    private static int ProgressionSignIn(Transform node)
    {
        int count = ProgressionIsSign(node.gameObject) ? 1 : 0;
        for (int i = 0; i < node.childCount; i++) count += ProgressionSignIn(node.GetChild(i));
        return count;
    }

    private static bool ProgressionIsSign(GameObject go)
    {
        return go != null && go.name.IndexOf("MaintenanceSign", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool ProgressionFlag(GungeonFlags flag)
    {
        GameStatsManager stats = GameStatsManager.Instance;
        return stats != null && stats.GetFlag(flag);
    }

    private static string ProgressionTilesetName()
    {
        GameManager gm = GameManager.Instance;
        return gm == null || gm.Dungeon == null ? "-" : gm.Dungeon.tileIndices.tilesetId.ToString();
    }

    // 放置那一刻那三个输入（与 `ConfigureOnPlacement` 用的是同一对 `GetFlag`）。
    private static string ProgressionSignBranchText()
    {
        return "tileset=" + ProgressionTilesetName()
            + " ready=" + ProgFlag(ProgressionFlag(GungeonFlags.SHERPA_READY_FOR_UNLOCKS))
            + " unlock1=" + ProgFlag(ProgressionFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE));
    }

    // 到达厅里那面牌子的宿主：按名字找（`ElevatorMaintenanceSign`），名字认不到就由"谁带那一族动作"
    // 兜底（与材料 NPC 的判定同源）。
    private static TalkDoerLite ProgressionFindSignNpc()
    {
        List<TalkDoerLite> npcs = ProgressionNpcs();
        for (int i = 0; i < npcs.Count; i++)
        {
            string name = npcs[i].name;
            if (name.IndexOf("Sign", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Maintenance", StringComparison.OrdinalIgnoreCase) >= 0) return npcs[i];
        }
        return null;
    }

    // 站在目标旁边的一格**地板**上：到达厅里电梯周围是 PIT 格（`ConfigureOnPlacement` 自己铺的），
    // 直接 `WarpToPoint` 到牌子旁边会把本端玩家送下去。
    private static Vector2 ProgressionStandingSpot(Vector2 target)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        IntVector2 cell = new IntVector2(Mathf.FloorToInt(target.x), Mathf.FloorToInt(target.y));
        Vector2 best = target;
        float bestDistance = float.MaxValue;
        for (int x = -4; x <= 4; x++)
            for (int y = -4; y <= 4; y++)
            {
                int cx = cell.x + x;
                int cy = cell.y + y;
                if (!data.CheckInBoundsAndValid(cx, cy)) continue;
                if (data[cx, cy].type != CellType.FLOOR) continue;
                Vector2 center = new Vector2(cx + 0.5f, cy + 0.5f);
                float distance = (center - target).sqrMagnitude;
                if (distance < bestDistance) { bestDistance = distance; best = center; }
            }
        return best;
    }

    // ------------------------------------------------------------------
    // 小工具
    // ------------------------------------------------------------------
    private static string ProgCell(string value)
    {
        return string.IsNullOrEmpty(value) ? "-" : value.Replace('\t', ' ').Replace('\n', ' ');
    }

    private static string ProgFlag(bool value) { return value ? "1" : "0"; }

    private static string ProgFloat(float value) { return value.ToString("R", CultureInfo.InvariantCulture); }

    private void ProgLine(string message) { Log("PROGRESSION " + message); }

    // 与 WaitFor 同形但**超时不判 FAIL**：本场景每条各自裁决，一条卡住不该废掉另外两条的取证
    // （每一跑的机器代价很高）。
    private IEnumerator ProgWait(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool ready = false;
            try { ready = predicate(); }
            catch (Exception error) { ProgLine(label + " exception: " + error.Message); }
            if (ready) { ProgLine("OK " + label); yield break; }
            SamplePickupWorkloadTick();
            yield return null;
        }
        ProgLine("TIMEOUT " + label + " world=" + DescribeWorld());
    }

    // R1 的截图（与既有 `Capture` 同款做法），但**不因一帧颜色少就判 FAIL**：本场景的核心是状态断言，
    // 截图只作"四画面核对"的素材；真拍不出东西时如实记一行，不把整条实跑带崩。
    private IEnumerator ProgCapture(string stage)
    {
        Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture(1);
        int colors = -1;
        if (frame != null)
        {
            Color32[] pixels = frame.GetPixels32();
            HashSet<uint> distinct = new HashSet<uint>();
            int stride = Math.Max(1, pixels.Length / 4096);
            for (int i = 0; i < pixels.Length; i += stride)
            {
                Color32 pixel = pixels[i];
                distinct.Add((uint)(pixel.r << 16 | pixel.g << 8 | pixel.b));
            }
            colors = distinct.Count;
            UnityEngine.Object.Destroy(frame);
        }
        string path = Path.Combine(directory, stage + ".png");
        ScreenCapture.CaptureScreenshot(path, 1);
        yield return ProgWait("screenshot " + stage, delegate
        {
            return File.Exists(path) && new FileInfo(path).Length > 512;
        }, 8f);
        ProgLine("capture " + stage + " colors=" + colors);
    }

    // 跨端屏障：窗口给得很宽且**超时不死**（同 ProgWait 的理由）。谁最后到都不影响取证，
    // 每端的三份 tsv 是各自写的，runner 只按文件裁决。
    private IEnumerator ProgBarrier(string stage, float seconds)
    {
        Mark(stage);
        yield return ProgWait(stage + " four ends", delegate { return AllMarked(stage); }, seconds);
    }

    private void ProgTsv(string name, string header, List<string> rows)
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, name + ".tsv"), false, Encoding.UTF8))
        {
            file.WriteLine(header);
            for (int i = 0; i < rows.Count; i++) file.WriteLine(rows[i]);
        }
        ProgLine("wrote " + name + ".tsv rows=" + rows.Count);
    }

    private static object ProgObject(object instance, string name)
    {
        if (instance == null) return null;
        FieldInfo field = instance.GetType().GetField(name);
        return field == null ? null : field.GetValue(instance);
    }

    // PlayMaker 的类型一半是属性一半是字段（`FsmState.Actions` 在本装里就是字段），
    // 夹具两者都认，免得"扫描没扫到"被误读成"这台上没有这个动作"。
    private static object ProgMember(object instance, string name)
    {
        if (instance == null) return null;
        Type type = instance.GetType();
        PropertyInfo property = type.GetProperty(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property != null) return property.GetValue(instance, null);
        FieldInfo field = type.GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(instance);
    }

    private static Array ProgArray(object instance, string name)
    {
        return ProgMember(instance, name) as Array;
    }

    private static T ProgProperty<T>(object instance, string name)
    {
        if (instance == null) return default(T);
        PropertyInfo property = instance.GetType().GetProperty(name);
        if (property == null) return default(T);
        return (T)property.GetValue(instance, null);
    }

    // PlayMaker 的 `FsmInt`/`FsmString` 只有 `.Value`，用反射读，免得为夹具加一条 PlayMaker.dll 引用。
    private static object ProgFsmValue(object action, string field)
    {
        object wrapper = ProgObject(action, field);
        if (wrapper == null) return null;
        return ProgProperty<object>(wrapper, "Value");
    }

    private string ProgressionShortcutDigest()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        StringBuilder text = new StringBuilder();
        string[] names = new string[] { "READY", "TALKF", "U1C", "U1E1", "U1E2", "U1E3", "U1E4",
            "U2C", "U2E1", "U2E2", "U2E3", "U2E4", "U3C", "U4C" };
        GungeonFlags[] flags = new GungeonFlags[] {
            GungeonFlags.SHERPA_READY_FOR_UNLOCKS,
            GungeonFlags.SHERPA_PLAYER_HAS_TALKED_FOYER,
            GungeonFlags.SHERPA_UNLOCK1_COMPLETE, GungeonFlags.SHERPA_UNLOCK1_ELEMENT1,
            GungeonFlags.SHERPA_UNLOCK1_ELEMENT2, GungeonFlags.SHERPA_UNLOCK1_ELEMENT3,
            GungeonFlags.SHERPA_UNLOCK1_ELEMENT4,
            GungeonFlags.SHERPA_UNLOCK2_COMPLETE, GungeonFlags.SHERPA_UNLOCK2_ELEMENT1,
            GungeonFlags.SHERPA_UNLOCK2_ELEMENT2, GungeonFlags.SHERPA_UNLOCK2_ELEMENT3,
            GungeonFlags.SHERPA_UNLOCK2_ELEMENT4,
            GungeonFlags.SHERPA_UNLOCK3_COMPLETE, GungeonFlags.SHERPA_UNLOCK4_COMPLETE };
        for (int i = 0; i < flags.Length; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(names[i]).Append('=').Append(stats.GetFlag(flags[i]) ? 1 : 0);
        }
        return text.ToString();
    }

    // ------------------------------------------------------------------
    // 前置元进度：大厅里这些 NPC / 捷径电梯只在"已经打过照面"的存档里才有状态。夹具用**原生**
    // `SetFlag` 把玩家放到那一步（正常由一局游戏走出来）—— 这是前置条件，不是断言对象。
    // ------------------------------------------------------------------
    // 这一条**必须在大厅场景载入之前**跑完。
    //
    // 那位电梯房 NPC 的 FSM 只在**自己起来的那一刻**读存档标志（`MassiveSaveFlagSwitchboard` 决定
    // 走哪条分支），之后夹具再改标志他也不会换脸：实测 20260920-142622-249 / 20260920-142907-162
    // 两跑里，夹具都是在场景载入之后才 `SetFlag(false)`，他的 FSM 于是停在
    // `All Unlocks Idle Chat` / `modeBegin`，`SherpaDetectItem` 那一族动作一次都没进过。
    // 换成"载入前就退回未解锁"，与"正常玩到还没解锁那一步的玩家"是同一个存档状态。
    private void ProgressionSeedPrerequisites()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        if (stats == null) { ProgLine("seed: GameStatsManager 还没有实例"); return; }
        stats.SetFlag(GungeonFlags.SHERPA_PLAYER_HAS_TALKED_FOYER, true);
        stats.SetFlag(GungeonFlags.SHERPA_READY_FOR_UNLOCKS, true);
        // 真实存档是"四档全解锁"的：那把他站在电梯房、FSM 走 `All Unlocks Idle Chat`。
        // 条目要证的是"还没解锁的玩家去交材料"，所以把他退回大厅那张"收材料"的脸。
        stats.SetFlag(GungeonFlags.SHERPA_ACTIVE_IN_ELEVATOR_ROOM, false);
        List<GungeonFlags> shortcuts = ProgressionClearShortcutProgress();
        List<GungeonFlags> smith = ProgressionClearBlacksmithProgress();
        ProgLine("seed: cleared " + shortcuts.Count + " shortcut + " + smith.Count + " blacksmith progress flags");
        ProgLine("seed: " + ProgressionShortcutDigest());
        ProgLine("seed: blacksmith=" + ProgressionBlacksmithDigest());
    }

    private static bool ProgressionFsmHasAction(object fsm, string[] names)
    {
        try
        {
            Array states = ProgArray(fsm, "FsmStates");
            if (states == null) return false;
            for (int i = 0; i < states.Length; i++)
            {
                Array actions = ProgArray(states.GetValue(i), "Actions");
                if (actions == null) continue;
                for (int j = 0; j < actions.Length; j++)
                {
                    object action = actions.GetValue(j);
                    if (action == null) continue;
                    string name = action.GetType().Name;
                    for (int k = 0; k < names.Length; k++) if (name == names[k]) return true;
                }
            }
        }
        catch (Exception error) { Console.WriteLine(error.Message); }
        return false;
    }

    // 全场景扫"带某一族动作的 FSM"。材料提交/铁匠那台 FSM 未必挂在 `TalkDoerLite` 自己那个
    // GameObject 上（`TalkDoerLite.playmakerFsms` 只取同一个 GameObject），所以必须
    // `Resources.FindObjectsOfTypeAll(fsmType)` 才能扫到子物体/未激活物体上的那一台。
    private static TalkDoerLite ProgressionFindNpcWithFsm(string[] actions, out object foundFsm, out string where)
    {
        foundFsm = null;
        where = "-";
        Type fsmType = ProgressionFsmType();
        if (fsmType == null) { where = "no PlayMakerFSM type"; return null; }
        UnityEngine.Object[] fsms = Resources.FindObjectsOfTypeAll(fsmType);
        for (int i = 0; i < fsms.Length; i++)
        {
            Component component = fsms[i] as Component;
            if (component == null || !component.gameObject.scene.IsValid()) continue;
            if (!ProgressionFsmHasAction(fsms[i], actions)) continue;
            TalkDoerLite owner = component.gameObject.GetComponentInParent<TalkDoerLite>();
            if (owner == null) continue;
            foundFsm = fsms[i];
            where = owner.name + "/" + component.gameObject.name + "@"
                + (component.gameObject.activeInHierarchy ? "on" : "off");
            return owner;
        }
        return null;
    }

    private static TalkDoerLite ProgressionFindNpcNamed(params string[] anyOf)
    {
        List<TalkDoerLite> npcs = ProgressionNpcs();
        for (int i = 0; i < npcs.Count; i++)
        {
            string lower = npcs[i].name.ToLowerInvariant();
            for (int j = 0; j < anyOf.Length; j++)
                if (lower.IndexOf(anyOf[j], StringComparison.Ordinal) >= 0) return npcs[i];
        }
        return null;
    }

    // 铁匠/材料 NPC 的 FSM 上那一族动作（`...DetectItem` + `Take...Pickup`）。
    private static readonly string[] ProgressionMaterialFsmActions =
        new string[] { "SherpaDetectItem", "TakeSherpaPickup", "PrepareTakeSherpaPickup" };
    private static readonly string[] ProgressionBlacksmithFsmActions =
        new string[] { "BlacksmithDetectItem", "TakeBlacksmithPickup" };

    // 把这个 NPC 的 FSM 里**产品自己的**需求（`SherpaDetectItem.detectType/pickupId/numToTake`、
    // `MassiveSaveFlagSwitchboard` 的 currentMode 表）dump 出来：一条不成功的跑也要留下"卡在哪一步"。
    // "非需求类"动作名最多记这么多个（有界；奖励那半边在 FSM 后续状态里、不在 C# 里，
    // 只记名字就够回答"奖励走的是哪条通道"）。
    private const int ProgressionFsmNameCap = 24;

    private static string ProgressionDescribeFsm(object fsm)
    {
        StringBuilder text = new StringBuilder();
        List<string> otherActions = new List<string>();
        try
        {
            Array states = ProgArray(fsm, "FsmStates");
            if (states == null) return "no FsmStates";
            for (int i = 0; i < states.Length; i++)
            {
                object state = states.GetValue(i);
                Array actions = ProgArray(state, "Actions");
                if (actions == null) continue;
                for (int j = 0; j < actions.Length; j++)
                {
                    object action = actions.GetValue(j);
                    if (action == null) continue;
                    string name = action.GetType().Name;
                    if (name == "SherpaDetectItem")
                        text.Append(" desire(").Append(ProgObject(action, "detectType")).Append('#')
                            .Append(ProgFsmValue(action, "pickupId")).Append('x')
                            .Append(ProgFsmValue(action, "numToTake")).Append("/ev=")
                            .Append(ProgObject(action, "SuccessEvent")).Append(')');
                    else if (name == "BlacksmithDetectItem")
                    {
                        // `desires` 是**数据**：`TakeBlacksmithPickup` 就是照着里头的 flagToSet 打勾的
                        // ⇒ "她要什么 / 交付后置哪条标志"必须原样落进日志。
                        Array desires = ProgObject(action, "desires") as Array;
                        if (desires == null) { text.Append(" desires=none"); continue; }
                        for (int k = 0; k < desires.Length; k++)
                        {
                            object desire = desires.GetValue(k);
                            text.Append(" want(").Append(ProgObject(desire, "type")).Append('/')
                                .Append(ProgObject(desire, "specificItemId")).Append('x')
                                .Append(ProgObject(desire, "amount")).Append("->")
                                .Append(ProgObject(desire, "flagToSet")).Append(')');
                        }
                    }
                    else if (name == "MassiveSaveFlagSwitchboard")
                    {
                        Array entries = ProgObject(action, "entries") as Array;
                        if (entries == null) continue;
                        for (int k = 0; k < entries.Length; k++)
                        {
                            object entry = entries.GetValue(k);
                            text.Append(" mode(").Append(ProgObject(entry, "RequiredFlag")).Append('=')
                                .Append(ProgObject(entry, "RequiredFlagState")).Append("->")
                                .Append(ProgObject(entry, "mode")).Append('/')
                                .Append(ProgObject(entry, "CompletedFlag")).Append(')');
                        }
                    }
                    else if (name == "DialogueBox")
                        text.Append(" dlg(").Append(ProgObject(action, "sequence")).Append(')');
                    else if (otherActions.Count < ProgressionFsmNameCap && !otherActions.Contains(name))
                        otherActions.Add(name);
                }
            }
        }
        catch (Exception error) { text.Append(" dump-error:").Append(error.Message); }
        if (otherActions.Count > 0)
            text.Append(" otherActions(").Append(string.Join(",", otherActions.ToArray())).Append(')');
        return text.Length == 0 ? "-" : text.ToString();
    }

    // 从 FSM 自己的需求里收集 pickupId（要交给 NPC 的具体物品）。
    private static List<int> ProgressionSherpaItemIds(object fsm)
    {
        List<int> ids = new List<int>();
        try
        {
            Array states = ProgArray(fsm, "FsmStates");
            if (states == null) return ids;
            for (int i = 0; i < states.Length; i++)
            {
                Array actions = ProgArray(states.GetValue(i), "Actions");
                if (actions == null) continue;
                for (int j = 0; j < actions.Length; j++)
                {
                    object action = actions.GetValue(j);
                    if (action == null || action.GetType().Name != "SherpaDetectItem") continue;
                    object type = ProgObject(action, "detectType");
                    string kind = type == null ? "-" : type.ToString();
                    if (kind != "SPECIFIC_ITEM")
                    {
                        // `SOMETHING_EXPLOSIVE/GOOPY/FLYING` 不是某个 id：备料也得按它自己那一类挑一件
                        // （否则 FSM 只会说一句"我没看到我要的东西"就过去）。
                        int sample = ProgressionDetectSample(kind);
                        if (sample > 0 && !ids.Contains(sample)) ids.Add(sample);
                        continue;
                    }
                    object value = ProgFsmValue(action, "pickupId");
                    if (value == null) continue;
                    int id = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                    if (id > 0 && !ids.Contains(id)) ids.Add(id);
                }
            }
        }
        catch (Exception error) { Console.WriteLine(error.Message); }
        return ids;
    }

    // `SOMETHING_EXPLOSIVE` / `SOMETHING_GOOPY` / `SOMETHING_FLYING` 这三种需求看的是"身上有没有这一**类**东西"
    // （vanilla 的 `SherpaDetectItem.FindExplosives:186` / `FindGoopers:126` / `FindFlight:95` 用的就是下面
    // 这几个组件）⇒ 夹具用同一批判定在道具库里挑一件真的算数的备给本端玩家。
    private static int ProgressionDetectSample(string detectType)
    {
        if (!PickupObjectDatabase.HasInstance) return -1;
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            PickupObject obj = objects[i];
            if (obj == null || obj.PickupObjectId <= 0) continue;
            if (!ProgressionDetectMatches(obj, detectType)) continue;
            return obj.PickupObjectId;
        }
        return -1;
    }

    private static bool ProgressionDetectMatches(PickupObject obj, string detectType)
    {
        if (detectType == "SOMETHING_FLYING")
            return obj is WingsItem || obj.GetType().Name == "JetpackItem";
        if (detectType == "SOMETHING_GOOPY")
        {
            if (obj is PassiveGooperItem) return true;
            SpawnObjectPlayerItem gooper = obj as SpawnObjectPlayerItem;
            if (gooper != null && gooper.objectToSpawn != null
                && gooper.objectToSpawn.GetComponent<ThrownGoopItem>() != null) return true;
            return ProgressionProjectileMatches(obj, true);
        }
        if (detectType == "SOMETHING_EXPLOSIVE")
        {
            GameObject spawned = null;
            SpawnObjectPlayerItem spawn = obj as SpawnObjectPlayerItem;
            if (spawn != null) spawned = spawn.objectToSpawn;
            RemoteMineItem mine = obj as RemoteMineItem;
            if (mine != null) spawned = mine.objectToSpawn;
            if (spawned != null && (spawned.GetComponent<RemoteMineController>() != null
                || spawned.GetComponent<ProximityMine>() != null)) return true;
            return ProgressionProjectileMatches(obj, false);
        }
        return false;
    }

    private static bool ProgressionProjectileMatches(PickupObject obj, bool goop)
    {
        Gun gun = obj as Gun;
        if (gun == null || gun.Volley == null || gun.Volley.projectiles == null) return false;
        for (int i = 0; i < gun.Volley.projectiles.Count; i++)
        {
            ProjectileModule module = gun.Volley.projectiles[i];
            if (module == null || module.projectiles == null) continue;
            for (int j = 0; j < module.projectiles.Count; j++)
            {
                Projectile projectile = module.projectiles[j];
                if (projectile == null) continue;
                if (goop)
                {
                    if (projectile.GetComponent<GoopModifier>() != null) return true;
                }
                else if (projectile.GetComponent<ExplosiveModifier>() != null) return true;
            }
        }
        return false;
    }

    // 一台 FSM 的全部状态名：一眼看出它到底有没有"收材料"那条分支（`All Unlocks Idle Chat` 那种
    // 只讲闲话的状态机与带 `SherpaDetectItem` 的状态机是两回事）。
    private static string ProgressionFsmStateNames(object fsm)
    {
        Array states = ProgArray(fsm, "FsmStates");
        if (states == null) return "no FsmStates";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < states.Length; i++)
        {
            object state = states.GetValue(i);
            if (state == null) continue;
            object name = ProgMember(state, "Name");
            if (text.Length > 0) text.Append('|');
            text.Append(name == null ? "-" : name.ToString());
        }
        return text.Length == 0 ? "none" : text.ToString();
    }

    // 铁匠当前那份需求表（`BlacksmithDetectItem.desires`）：夹具照它备料，照它的 flagToSet 断言。
    private static List<object> ProgressionBlacksmithDesires(object fsm)
    {
        List<object> result = new List<object>();
        Array states = ProgArray(fsm, "FsmStates");
        if (states == null) return result;
        for (int i = 0; i < states.Length; i++)
        {
            Array actions = ProgArray(states.GetValue(i), "Actions");
            if (actions == null) continue;
            for (int j = 0; j < actions.Length; j++)
            {
                object action = actions.GetValue(j);
                if (action == null || action.GetType().Name != "BlacksmithDetectItem") continue;
                Array desires = ProgObject(action, "desires") as Array;
                if (desires == null) continue;
                for (int k = 0; k < desires.Length; k++) result.Add(desires.GetValue(k));
            }
        }
        return result;
    }

    private static string ProgressionDesireText(object desire)
    {
        if (desire == null) return "-";
        return ProgCell(ProgObject(desire, "type") + "/" + ProgObject(desire, "specificItemId")
            + "x" + ProgObject(desire, "amount") + "->" + ProgObject(desire, "flagToSet"));
    }

    // 需求表里出现过的"具体物品" id（`SPECIFIC_ITEM`），铁匠那四件部件就在里头。
    private static List<int> ProgressionDesireItemIds(List<object> desires)
    {
        List<int> ids = new List<int>();
        for (int i = 0; i < desires.Count; i++)
        {
            if (Convert.ToString(ProgObject(desires[i], "type"), CultureInfo.InvariantCulture) != "SPECIFIC_ITEM") continue;
            int id = Convert.ToInt32(ProgObject(desires[i], "specificItemId"), CultureInfo.InvariantCulture);
            if (id > 0 && !ids.Contains(id)) ids.Add(id);
        }
        return ids;
    }

    private static bool ProgressionPlayerHas(PlayerController player, int pickupId)
    {
        for (int i = 0; i < player.inventory.AllGuns.Count; i++)
            if (player.inventory.AllGuns[i] != null && player.inventory.AllGuns[i].PickupObjectId == pickupId) return true;
        for (int i = 0; i < player.activeItems.Count; i++)
            if (player.activeItems[i] != null && player.activeItems[i].PickupObjectId == pickupId) return true;
        for (int i = 0; i < player.passiveItems.Count; i++)
            if (player.passiveItems[i] != null && player.passiveItems[i].PickupObjectId == pickupId) return true;
        return false;
    }

    // 单件物品的原生交付入口（`Pickup`）——`ProgressionFillMaterials` 与铁匠阶段都用它。
    private void ProgressionGivePickup(PlayerController player, int id)
    {
        if (ProgressionPlayerHas(player, id)) return;
        PickupObject prefab = PickupObjectDatabase.GetById(id);
        if (prefab == null) { ProgLine("material: pickup " + id + " 不在道具库里"); return; }
        try
        {
            PickupObject spawned = UnityEngine.Object.Instantiate(prefab.gameObject).GetComponent<PickupObject>();
            if (spawned == null) { ProgLine("material: pickup " + id + " 实例化后没有 PickupObject"); return; }
            spawned.Pickup(player);
            ProgLine("material: gave pickup " + id + " (" + ProgressionPickupName(prefab) + ") has="
                + ProgressionPlayerHas(player, id));
        }
        catch (Exception error) { ProgLine("material: pickup " + id + " 交付异常 " + error.Message); }
    }

    // 材料必须真的在玩家身上：空响币/钥匙/弹壳/HC 走原生字段与原生统计入口，具体物品按 FSM 自己的 pickupId 给。
    private void ProgressionFillMaterials(PlayerController player, List<int> itemIds)
    {
        player.Blanks = 6;
        player.carriedConsumables.Currency = 600;
        player.carriedConsumables.KeyBullets = 9;
        GameStatsManager stats = GameStatsManager.Instance;
        stats.ClearStatValueGlobal(TrackedStats.META_CURRENCY);
        stats.RegisterStatChange(TrackedStats.META_CURRENCY, 60f);
        for (int i = 0; i < itemIds.Count; i++) ProgressionGivePickup(player, itemIds[i]);
        ProgLine("material: blanks=" + player.Blanks + " shells=" + player.carriedConsumables.Currency
            + " keys=" + player.carriedConsumables.KeyBullets + " hc="
            + stats.GetPlayerStatValue(TrackedStats.META_CURRENCY).ToString("0", CultureInfo.InvariantCulture));
    }

    // 铁匠那一步要的是**具体部件**：把币/钥匙/HC 归零，需求表里"只有那一件能被我满足"就唯一了
    // （否则 B 还带着 Tailor 阶段发的 600 弹壳，四端会各自满足不同的需求，断言也就对不上）。
    private void ProgressionZeroConsumables(PlayerController player)
    {
        player.Blanks = 0;
        player.carriedConsumables.Currency = 0;
        player.carriedConsumables.KeyBullets = 0;
        GameStatsManager.Instance.ClearStatValueGlobal(TrackedStats.META_CURRENCY);
    }

    // 材料读数：原生"拿走"动作跑过之后，这些数字必须真的掉下来——这是"交出去了"与"只是被发了奖励"
    // 的分水岭（实测 20260920-150754-137：标志翻了而材料一件没少）。
    private static string ProgressionMaterialText(PlayerController player)
    {
        GameStatsManager stats = GameStatsManager.Instance;
        return "shells=" + player.carriedConsumables.Currency + ",keys=" + player.carriedConsumables.KeyBullets
            + ",blanks=" + player.Blanks + ",hc="
            + stats.GetPlayerStatValue(TrackedStats.META_CURRENCY).ToString("0.##", CultureInfo.InvariantCulture);
    }

    // 第一档捷径材料的原生进度标志（`ELEMENT1..4` + `COMPLETE`）：交材料那条链写的就是它们
    // （`PrepareTakeSherpaPickup.IsOnSherpaMoneyStep` 证明 ELEMENT1 = "第一件材料已交"）。
    // "发奖励"那条分支只写 `REWARDED`，两者不会混。
    private static string ProgressionSherpaElementText()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        return ProgFlag(stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_ELEMENT1))
            + ProgFlag(stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_ELEMENT2))
            + ProgFlag(stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_ELEMENT3))
            + ProgFlag(stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_ELEMENT4))
            + ProgFlag(stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE));
    }

    // 这位 NPC 自己那台 FSM 里的需求（`SherpaDetectItem.pickupId`）：备料必须照它来，
    // 否则 FSM 只会说一句"我没看到我要的东西"就过去。需求类型也一并报出来：爆炸物/黏液/飞行物这类
    // 需求不是某个 id，夹具只能如实记下"它要的是一类东西"。
    private static List<int> ProgressionNpcDemandIds(TalkDoerLite npc, out string types)
    {
        List<int> ids = new List<int>();
        List<string> kinds = new List<string>();
        Array fsms = ProgressionFsmsOf(npc);
        for (int i = 0; fsms != null && i < fsms.Length; i++)
        {
            Array states = ProgArray(fsms.GetValue(i), "FsmStates");
            if (states == null) continue;
            for (int s = 0; s < states.Length; s++)
            {
                Array actions = ProgArray(states.GetValue(s), "Actions");
                if (actions == null) continue;
                for (int a = 0; a < actions.Length; a++)
                {
                    object action = actions.GetValue(a);
                    if (action == null || action.GetType().Name != "SherpaDetectItem") continue;
                    string type = Convert.ToString(ProgObject(action, "detectType"), CultureInfo.InvariantCulture);
                    if (kinds.IndexOf(type) < 0) kinds.Add(type);
                    object id = ProgFsmValue(action, "pickupId");
                    if (type != "SPECIFIC_ITEM" || id == null) continue;
                    int value = Convert.ToInt32(id, CultureInfo.InvariantCulture);
                    if (value > 0 && !ids.Contains(value)) ids.Add(value);
                }
            }
        }
        types = kinds.Count == 0 ? "none" : string.Join(",", kinds.ToArray());
        return ids;
    }

    private static string ProgressionPickupName(PickupObject pickup)
    {
        EncounterTrackable trackable = pickup.GetComponent<EncounterTrackable>();
        if (trackable != null && trackable.journalData != null)
        {
            string name = trackable.journalData.GetPrimaryDisplayName();
            if (!string.IsNullOrEmpty(name)) return name;
        }
        return pickup.name;
    }

    // ------------------------------------------------------------------
    // 捷径：本端自己的解析（原生 `DetermineAvailableShortcuts` 的表 vs. 本端标志）
    // ------------------------------------------------------------------
    private static ShortcutElevatorController ProgressionFindShortcutElevator()
    {
        ShortcutElevatorController[] found = Resources.FindObjectsOfTypeAll<ShortcutElevatorController>();
        for (int i = 0; i < found.Length; i++)
            if (found[i] != null && found[i].gameObject.scene.IsValid() && found[i].definedShortcuts != null)
                return found[i];
        return null;
    }

    private static List<GungeonFlags> ProgressionAvailableShortcuts(ShortcutElevatorController elevator)
    {
        List<GungeonFlags> result = new List<GungeonFlags>();
        FieldInfo field = typeof(ShortcutElevatorController).GetField("availableShortcuts", ProgInstance);
        if (field == null) return result;
        List<ShortcutDefinition> list = field.GetValue(elevator) as List<ShortcutDefinition>;
        if (list == null) return result;
        for (int i = 0; i < list.Count; i++) result.Add(list[i].requiredFlag);
        return result;
    }

    private static List<GungeonFlags> ProgressionExpectedShortcuts(ShortcutElevatorController elevator)
    {
        List<GungeonFlags> result = new List<GungeonFlags>();
        GameStatsManager stats = GameStatsManager.Instance;
        for (int i = 0; i < elevator.definedShortcuts.Length; i++)
        {
            GungeonFlags flag = elevator.definedShortcuts[i].requiredFlag;
            if (flag == GungeonFlags.NONE || stats.GetFlag(flag)) result.Add(flag);
        }
        return result;
    }

    private static void ProgressionRefreshShortcuts(ShortcutElevatorController elevator)
    {
        MethodInfo method = typeof(ShortcutElevatorController).GetMethod("DetermineAvailableShortcuts", ProgInstance);
        if (method != null) method.Invoke(elevator, null);
    }

    private static string ProgressionFlagsText(List<GungeonFlags> flags)
    {
        if (flags.Count == 0) return "none";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < flags.Count; i++)
        {
            if (i > 0) text.Append('+');
            text.Append((int)flags[i]);
        }
        return text.ToString();
    }

    // ------------------------------------------------------------------
    // 主机检查点上下文：用**产品自己的编解码**搬运（检查点转移用的就是这一对函数）
    // ------------------------------------------------------------------
    private static object ProgressionCaptureNativeContext()
    {
        MethodInfo capture = typeof(EtgMultiplayerPlugin).GetMethod("CaptureCheckpointNativeContext", ProgStatic);
        return capture == null ? null : capture.Invoke(null, null);
    }

    private static byte[] ProgressionEncodeNativeContext(object context)
    {
        MethodInfo write = typeof(EtgMultiplayerPlugin).GetMethod("WriteCheckpointNativeContext", ProgStatic);
        if (write == null || context == null) return null;
        using (MemoryStream stream = new MemoryStream())
        {
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                write.Invoke(null, new object[] { writer, context });
                writer.Flush();
            }
            return stream.ToArray();
        }
    }

    private static object ProgressionDecodeNativeContext(byte[] bytes)
    {
        MethodInfo read = typeof(EtgMultiplayerPlugin).GetMethod("ReadCheckpointNativeContext", ProgStatic);
        if (read == null || bytes == null) return null;
        using (MemoryStream stream = new MemoryStream(bytes))
        using (BinaryReader reader = new BinaryReader(stream))
            return read.Invoke(null, new object[] { reader });
    }

    // 应用/收回主机上下文时，产品会顺手改这些原生状态；夹具先存后还，别把这一跑带出轨道。
    private sealed class ProgressionNativeSnapshot
    {
        public GameManager.GameMode mode;
        public int shortcut;
        public string injectedFlow;
        public bool turbo;
        public bool rainbow;
        public MidGameStaticShopData shop;
    }

    private static ProgressionNativeSnapshot ProgressionSnapshot()
    {
        GameManager gm = GameManager.Instance;
        GameStatsManager stats = GameStatsManager.Instance;
        ProgressionNativeSnapshot snapshot = new ProgressionNativeSnapshot();
        snapshot.mode = gm.CurrentGameMode;
        snapshot.shortcut = gm.LastShortcutFloorLoaded;
        snapshot.injectedFlow = gm.InjectedFlowPath;
        snapshot.turbo = stats.isTurboMode;
        snapshot.rainbow = stats.rainbowRunToggled;
        snapshot.shop = BaseShopController.GetStaticShopDataForMidGameSave();
        return snapshot;
    }

    private void ProgressionRestore(ProgressionNativeSnapshot snapshot)
    {
        GameManager gm = GameManager.Instance;
        GameStatsManager stats = GameStatsManager.Instance;
        gm.CurrentGameMode = snapshot.mode;
        gm.LastShortcutFloorLoaded = snapshot.shortcut;
        gm.InjectedFlowPath = snapshot.injectedFlow;
        stats.isTurboMode = snapshot.turbo;
        stats.rainbowRunToggled = snapshot.rainbow;
        if (snapshot.shop != null) BaseShopController.LoadFromMidGameSave(snapshot.shop);
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("checkpointGenerationContext", ProgInstance);
        if (field != null) field.SetValue(mod, null);
    }

    private void ProgressionApplyNativeContext(object context)
    {
        MethodInfo apply = typeof(EtgMultiplayerPlugin).GetMethod("ApplyCheckpointNativeContext", ProgInstance);
        if (apply == null) { ProgLine("gating: ApplyCheckpointNativeContext 不存在"); return; }
        apply.Invoke(mod, new object[] { context });
    }

    private static bool ProgressionHasOwnFlag(GungeonFlags flag)
    {
        return GameStatsManager.Instance.m_flags.Contains(flag);
    }

    // ------------------------------------------------------------------
    // 大厅 NPC / FSM 盘点（P5-15a 的门禁前提 + P5-16a 的材料提交都靠它）
    // ------------------------------------------------------------------
    private static Type ProgressionFsmType()
    {
        // `PlayMakerFSM` 在 **PlayMaker.dll 的全局命名空间**里（`PlayMakerFSM`，不是
        // `HutongGames.PlayMaker.PlayMakerFSM`）⇒ 按类型名扫程序集扫不到它；最可靠的是从
        // `TalkDoerLite.playmakerFsms` 这个数组的**元素类型**拿（数组为空也有元素类型）。
        List<TalkDoerLite> npcs = ProgressionNpcs();
        for (int i = 0; i < npcs.Count; i++)
        {
            Array fsms = ProgressionFsmsOf(npcs[i]);
            if (fsms == null) continue;
            Type element = fsms.GetType().GetElementType();
            if (element != null) return element;
        }
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Type type = null;
            try { type = assemblies[i].GetType("PlayMakerFSM", false); }
            catch (Exception error) { Console.WriteLine(error.Message); }
            if (type != null) return type;
        }
        return null;
    }

    // 读 FSM 的字符串变量（`MassiveSaveFlagSwitchboard` 把选中的分支写进 `currentMode`）。
    private static string ProgressionFsmString(object fsm, string name)
    {
        if (fsm == null) return "-";
        object variables = ProgMember(fsm, "FsmVariables");
        if (variables == null) return "-";
        MethodInfo getter = variables.GetType().GetMethod("GetFsmString");
        if (getter == null) return "-";
        object wrapper = null;
        try { wrapper = getter.Invoke(variables, new object[] { name }); }
        catch (Exception error) { Console.WriteLine(error.Message); }
        if (wrapper == null) return "-";
        object value = ProgMember(wrapper, "Value");
        return value == null ? "-" : value.ToString();
    }

    // 该对象身上的 FSM 数组：TalkDoer 的 `playmakerFsms` 只取同 GameObject（`GetComponents`），
    // 场景里另一些 FSM 挂在子物体上，所以另配一条按类型全场景扫描的路。
    private static Array ProgressionFsmsOf(TalkDoerLite npc)
    {
        return ProgArray(npc, "playmakerFsms");
    }

    private static string ProgressionActionList(object state)
    {
        Array actions = ProgArray(state, "Actions");
        if (actions == null) return "-";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < actions.Length; i++)
        {
            object action = actions.GetValue(i);
            if (action == null) continue;
            if (text.Length > 0) text.Append(',');
            text.Append(action.GetType().Name);
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    private static string ProgressionFsmActiveDigest(object fsm)
    {
        object state = ProgMember(ProgMember(fsm, "Fsm"), "ActiveState");
        string name = ProgMember(fsm, "ActiveStateName") as string;
        return (name == null ? "-" : name) + "[" + ProgressionActionList(state) + "]";
    }

    // 全场景 FSM 盘点：谁身上带着 Sherpa/Blacksmith 那批动作（`...DetectItem`/`Take...Pickup`）。
    private static string ProgressionFsmInventory()
    {
        Type fsmType = ProgressionFsmType();
        if (fsmType == null) return "no PlayMakerFSM type";
        UnityEngine.Object[] fsms = Resources.FindObjectsOfTypeAll(fsmType);
        StringBuilder text = new StringBuilder();
        int hits = 0;
        for (int i = 0; i < fsms.Length && hits < 24; i++)
        {
            Component component = fsms[i] as Component;
            if (component == null || !component.gameObject.scene.IsValid()) continue;
            string names = ProgressionMaterialActionNames(fsms[i]);
            if (names.Length == 0) continue;
            hits++;
            if (text.Length > 0) text.Append('|');
            text.Append(ProgressionOwnerName(component.gameObject)).Append(":").Append(names);
        }
        return text.Length == 0 ? "no material-taking FSM found in the scene" : text.ToString();
    }

    // 一台 FSM 里出现过的**全部**动作类型名（诊断用：材料步骤到底用哪个动作）。
    private static string ProgressionAllActionNames(object fsm)
    {
        if (fsm == null) return "-";
        HashSet<string> names = new HashSet<string>();
        List<string> ordered = new List<string>();
        Array states = ProgArray(fsm, "FsmStates");
        if (states == null) return "no FsmStates";
        for (int i = 0; i < states.Length; i++)
        {
            object state = states.GetValue(i);
            Array actions = ProgArray(state, "Actions");
            if (actions == null) continue;
            for (int j = 0; j < actions.Length; j++)
            {
                object action = actions.GetValue(j);
                if (action == null) continue;
                string name = action.GetType().Name;
                if (names.Add(name)) ordered.Add(name);
            }
        }
        ordered.Sort(StringComparer.Ordinal);
        return string.Join(",", ordered.ToArray());
    }

    // 全场景 FSM 名册（owner+当前状态），诊断"电梯房里到底有哪些状态机在跑"。
    private static string ProgressionAllFsmInventory(int limit)
    {
        Type fsmType = ProgressionFsmType();
        if (fsmType == null) return "no PlayMakerFSM type";
        UnityEngine.Object[] fsms = Resources.FindObjectsOfTypeAll(fsmType);
        StringBuilder text = new StringBuilder();
        int count = 0;
        for (int i = 0; i < fsms.Length && count < limit; i++)
        {
            Component component = fsms[i] as Component;
            if (component == null || !component.gameObject.scene.IsValid()) continue;
            count++;
            if (text.Length > 0) text.Append('|');
            text.Append(ProgressionOwnerName(component.gameObject)).Append(':')
                .Append(ProgressionFsmActiveDigest(fsms[i]));
        }
        return text.Length == 0 ? "none" : text.ToString();
    }

    private static string ProgressionMaterialActionNames(object fsm)
    {
        string[] wanted = new string[] { "SherpaDetectItem", "TakeSherpaPickup", "PrepareTakeSherpaPickup",
            "BlacksmithDetectItem", "TakeBlacksmithPickup", "MassiveSaveFlagSwitchboard" };
        StringBuilder text = new StringBuilder();
        Array states = ProgArray(fsm, "FsmStates");
        if (states == null) return string.Empty;
        for (int i = 0; i < states.Length; i++)
        {
            Array actions = ProgArray(states.GetValue(i), "Actions");
            if (actions == null) continue;
            for (int j = 0; j < actions.Length; j++)
            {
                object action = actions.GetValue(j);
                if (action == null) continue;
                string name = action.GetType().Name;
                for (int k = 0; k < wanted.Length; k++)
                    if (name == wanted[k] && text.ToString().IndexOf(name, StringComparison.Ordinal) < 0)
                    {
                        if (text.Length > 0) text.Append('+');
                        text.Append(name);
                    }
            }
        }
        return text.ToString();
    }

    private static string ProgressionOwnerName(GameObject go)
    {
        if (go == null) return "-";
        TalkDoerLite npc = go.GetComponent<TalkDoerLite>();
        if (npc != null) return go.name;
        TalkDoerLite parent = go.GetComponentInParent<TalkDoerLite>();
        if (parent != null) return parent.name + "/" + go.name;
        return go.name;
    }

    private static List<TalkDoerLite> ProgressionNpcs()
    {
        List<TalkDoerLite> result = new List<TalkDoerLite>();
        TalkDoerLite[] npcs = Resources.FindObjectsOfTypeAll<TalkDoerLite>();
        for (int i = 0; i < npcs.Length; i++)
            if (npcs[i] != null && npcs[i].gameObject.scene.IsValid()) result.Add(npcs[i]);
        return result;
    }

    // 材料提交那位 NPC：**先认 FSM**（谁身上带着 `SherpaDetectItem` 那一族动作，谁才是真正收材料的那台
    // FSM 的宿主），名字只作日志与兜底。上一跑（20260920-142907-162）反过来先认名字，结果认到的
    // `NPC_Shortcut_Sherpa_ElevatorRoom(Clone)` 身上根本没有那族动作 ⇒ 备料备了个空。
    private static TalkDoerLite ProgressionFindMaterialsNpc(out object materialsFsm, out string where)
    {
        TalkDoerLite owner = ProgressionFindNpcWithFsm(
            new string[] { "SherpaDetectItem", "TakeSherpaPickup", "PrepareTakeSherpaPickup" }, out materialsFsm, out where);
        if (owner != null) return owner;
        TalkDoerLite named = ProgressionFindNpcNamed("sherpa", "shortcut", "tailor");
        if (named != null) where = "name-only:" + named.name;
        return named;
    }

    private static string ProgressionNpcDigest()
    {
        List<TalkDoerLite> npcs = ProgressionNpcs();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < npcs.Count; i++)
        {
            if (text.Length > 0) text.Append('|');
            text.Append(npcs[i].name).Append('@').Append(npcs[i].gameObject.activeInHierarchy ? "on" : "off")
                .Append(":pc").Append(npcs[i].PreventCoopInteraction ? 1 : 0)
                .Append(":ok").Append(npcs[i].IsInteractable ? 1 : 0);
        }
        return text.ToString();
    }

    // 门禁取证的 NPC：优先那位电梯房 NPC（他的 FSM 是活的。
    // 本装实测：大厅里 `PreventCoopInteraction=true` 的对象都是**选人旗标**（`NPC_FoyerCharacter_*`，
    // 状态机停在 `Sitting Around`，不可对话），拿它们做"门禁不挡人"的取证是空的。所以改成：在**可对话**
    // 的 NPC 上把 `PreventCoopInteraction` 打开（这就是原版给铁匠/Tailor 设的那个字段），再让非主机端
    // 的玩家照常 `Interact` —— 命中"门禁开着也不挡"，比拿一台不会说话的 NPC 强。
    // 门禁取证的 NPC：**选一位纯对话的常驻 NPC**，不拿要交材料/要交付部件的那两位做实验
    // （上一跑 B 就是在"给 Sherpa 强开 PreventCoopInteraction 再对话"那一步卡死的）。
    // 原版这条字段本来就是给铁匠/Tailor 设的同一个 `TalkDoerLite.PreventCoopInteraction`，
    // 取谁都能验"门禁开着也挡不住本端玩家"。
    private static TalkDoerLite ProgressionFindGateNpc()
    {
        string[] preferred = new string[] { "manservantes", "tonic", "daisuke", "witchkeeper", "bowler" };
        List<TalkDoerLite> npcs = ProgressionNpcs();
        for (int k = 0; k < preferred.Length; k++)
            for (int i = 0; i < npcs.Count; i++)
            {
                TalkDoerLite npc = npcs[i];
                if (!npc.IsInteractable || !npc.gameObject.activeInHierarchy) continue;
                if (npc.name.ToLowerInvariant().IndexOf(preferred[k], StringComparison.Ordinal) < 0) continue;
                return npc;
            }
        for (int i = 0; i < npcs.Count; i++)
        {
            TalkDoerLite npc = npcs[i];
            if (!npc.IsInteractable || !npc.gameObject.activeInHierarchy) continue;
            // `NPC_FoyerCharacter_*` 是选人旗标：在选人界面里 `Interact` 会被 `CanBeSelected` 挡掉，
            // 拿它做门禁取证是空的（第一次实跑的实测）。
            if (npc.name.IndexOf("FoyerCharacter", StringComparison.Ordinal) >= 0) continue;
            if (npc.name.IndexOf("Sherpa", StringComparison.Ordinal) >= 0) continue;
            if (npc.name.IndexOf("Shortcut", StringComparison.Ordinal) >= 0) continue;
            return npc;
        }
        return null;
    }

    // 四档捷径全部退回"没解锁"：本装实测的存档全解锁，那位 NPC 的 FSM 会停在 `All Unlocks Idle Chat`
    // 分支，材料步骤根本不会出现。退到未解锁才走他 FSM 的"收材料"分支 —— 这正是"还没解锁捷径的玩家"
    // 的真实状态。返回被清的那批标志，调用方负责打印。
    private static List<GungeonFlags> ProgressionClearShortcutProgress()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        List<GungeonFlags> flags = new List<GungeonFlags>();
        GungeonFlags[] all = new GungeonFlags[] {
            GungeonFlags.SHERPA_UNLOCK1_COMPLETE, GungeonFlags.SHERPA_UNLOCK1_ELEMENT1,
            GungeonFlags.SHERPA_UNLOCK1_ELEMENT2, GungeonFlags.SHERPA_UNLOCK1_ELEMENT3,
            GungeonFlags.SHERPA_UNLOCK1_ELEMENT4, GungeonFlags.SHERPA_UNLOCK1_REWARDED,
            GungeonFlags.SHERPA_UNLOCK2_COMPLETE, GungeonFlags.SHERPA_UNLOCK2_ELEMENT1,
            GungeonFlags.SHERPA_UNLOCK2_ELEMENT2, GungeonFlags.SHERPA_UNLOCK2_ELEMENT3,
            GungeonFlags.SHERPA_UNLOCK2_ELEMENT4, GungeonFlags.SHERPA_UNLOCK2_REWARDED,
            GungeonFlags.SHERPA_UNLOCK3_COMPLETE, GungeonFlags.SHERPA_UNLOCK3_ELEMENT1,
            GungeonFlags.SHERPA_UNLOCK3_ELEMENT2, GungeonFlags.SHERPA_UNLOCK3_ELEMENT3,
            GungeonFlags.SHERPA_UNLOCK3_ELEMENT4, GungeonFlags.SHERPA_UNLOCK3_REWARDED,
            GungeonFlags.SHERPA_UNLOCK4_COMPLETE, GungeonFlags.SHERPA_UNLOCK4_ELEMENT1,
            GungeonFlags.SHERPA_UNLOCK4_ELEMENT2, GungeonFlags.SHERPA_UNLOCK4_ELEMENT3,
            GungeonFlags.SHERPA_UNLOCK4_ELEMENT4, GungeonFlags.SHERPA_UNLOCK4_REWARDED,
            GungeonFlags.SHERPA_HAS_GIVEN_CURRENT_INITIAL,
            GungeonFlags.SHERPA_HAS_UNLOCKED_BOSSRUSH, GungeonFlags.SHERPA_BOSSRUSH_COMPLETE };
        for (int i = 0; i < all.Length; i++) { flags.Add(all[i]); stats.SetFlag(all[i], false); }
        return flags;
    }

    // 铁匠那份同理：`BlacksmithDetectItem.DoCheck` 一上来就 `if (GetFlag(desire.flagToSet)) NextDesire();`
    // ⇒ 存档里四件部件都交过的话，她一句"要什么"都不会说。退回未交付才是"还拿着部件来找她"的状态。
    private static List<GungeonFlags> ProgressionClearBlacksmithProgress()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        List<GungeonFlags> flags = new List<GungeonFlags>();
        GungeonFlags[] all = new GungeonFlags[] {
            GungeonFlags.BLACKSMITH_ELEMENT1, GungeonFlags.BLACKSMITH_ELEMENT2,
            GungeonFlags.BLACKSMITH_ELEMENT3, GungeonFlags.BLACKSMITH_ELEMENT4,
            GungeonFlags.BLACKSMITH_BULLET_COMPLETE };
        for (int i = 0; i < all.Length; i++) { flags.Add(all[i]); stats.SetFlag(all[i], false); }
        return flags;
    }

    private static string ProgressionBlacksmithDigest()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        return "met=" + ProgFlag(stats.GetFlag(GungeonFlags.BLACKSMITH_MET_PREVIOUSLY))
            + ",e1=" + ProgFlag(stats.GetFlag(GungeonFlags.BLACKSMITH_ELEMENT1))
            + ",e2=" + ProgFlag(stats.GetFlag(GungeonFlags.BLACKSMITH_ELEMENT2))
            + ",e3=" + ProgFlag(stats.GetFlag(GungeonFlags.BLACKSMITH_ELEMENT3))
            + ",e4=" + ProgFlag(stats.GetFlag(GungeonFlags.BLACKSMITH_ELEMENT4))
            + ",complete=" + ProgFlag(stats.GetFlag(GungeonFlags.BLACKSMITH_BULLET_COMPLETE));
    }

    // 四件 Bullet 部件：铁匠只会要这四样（`DesiredItem.DetectType.SPECIFIC_ITEM`），其它类型她都收。
    private static List<GungeonFlags> ProgressionBlacksmithElementFlags()
    {
        return new List<GungeonFlags>(new GungeonFlags[] {
            GungeonFlags.BLACKSMITH_ELEMENT1, GungeonFlags.BLACKSMITH_ELEMENT2,
            GungeonFlags.BLACKSMITH_ELEMENT3, GungeonFlags.BLACKSMITH_ELEMENT4 });
    }

    // 所有以 SHERPA_ 开头的标志（逐条打印真值）：一条不成功的跑也要留下"FSM 看到了什么"。
    private static string ProgressionSherpaFlagDump()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        StringBuilder text = new StringBuilder();
        Array values = Enum.GetValues(typeof(GungeonFlags));
        List<string> names = new List<string>();
        for (int i = 0; i < values.Length; i++)
        {
            string name = values.GetValue(i).ToString();
            if (name.IndexOf("SHERPA_", StringComparison.Ordinal) != 0) continue;
            if (stats.GetFlag((GungeonFlags)values.GetValue(i))) names.Add(name);
        }
        names.Sort(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(names[i]);
        }
        return text.Length == 0 ? "none set" : text.ToString();
    }

    // 后置清标志**不算**前置条件：FSM 已经在场景载入时定好了分支，之后再清只会让日志与断言对不上号。
    // 保留这个只读的打印，用来佐证"载入前那批标志现在确实还是未解锁"，不做任何写入。
    private void ProgressionLogShortcutPrecondition(string stage)
    {
        GameStatsManager stats = GameStatsManager.Instance;
        ProgLine(stage + ": shortcut progress own=" + ProgFlag(stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE))
            + " set=" + ProgressionSherpaFlagDump());
    }

    private static List<int> ProgressionMasterRoundIds()
    {
        List<int> ids = new List<int>();
        if (!PickupObjectDatabase.HasInstance) return ids;
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            PickupObject obj = objects[i];
            if (obj == null) continue;
            string display = ProgressionPickupName(obj);
            if (display != null && display.IndexOf("Master Round", StringComparison.OrdinalIgnoreCase) >= 0)
                ids.Add(obj.PickupObjectId);
        }
        return ids;
    }

    // 一段"对话驱动"：不在对话里就按交互键，在对话里就推进文本。B 用它跟门禁 NPC 与电梯房 NPC 说话。
    private IEnumerator ProgressionConverse(TalkDoerLite npc, PlayerController player, float seconds, string tag,
        Func<bool> done)
    {
        int attempts = 0;
        int lastLog = -1;
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            if (done != null && done()) break;
            if (npc.State == TalkDoerLite.TalkingState.Conversation)
            {
                if (TextBoxManager.TextBoxCanBeAdvanced(npc.speakPoint))
                    TextBoxManager.AdvanceTextBox(npc.speakPoint);
                else ProgressionArmPress(2);
            }
            else if (npc.IsInteractable)
            {
                attempts++;
                npc.Interact(player);
            }
            int second = Mathf.FloorToInt(Time.realtimeSinceStartup);
            if (second != lastLog)
            {
                lastLog = second;
                object firstFsm = ProgressionFsmsOf(npc) != null && ProgressionFsmsOf(npc).Length > 0
                    ? ProgressionFsmsOf(npc).GetValue(0) : null;
                ProgLine(tag + ": t=" + second + " state=" + npc.State + " interactable=" + npc.IsInteractable
                    + " spoken=" + npc.NumTimesSpokenTo + " injected=" + progressionPressInjected
                    + " mode=" + ProgressionFsmString(firstFsm, "currentMode")
                    + " fsm=" + ProgressionFsmActiveDigest(firstFsm));
            }
            yield return null;
        }
        progressionInteractControl = null;
        progressionPressFrames = 0;
        ProgLine(tag + ": done attempts=" + attempts + " spoken=" + npc.NumTimesSpokenTo
            + " state=" + npc.State + " " + ProgressionShortcutDigest());
    }

    // ------------------------------------------------------------------
    // 阶段 1（大厅）：Tailor/Sherpa 材料提交 + 捷径按 host 放行
    // ------------------------------------------------------------------
    // P5-16a 的材料提交：证据字段 + 一次尝试 + 一份 tsv
    //
    // 实测纠正（20260920-152548-754，`tailor: sherpaFsm0 states=...`）：大厅那位
    // `NPC_Shortcut_Sherpa_ElevatorRoom` 的 FSM **没有**交材料那一族动作——它的动作表是
    // `TestConsumable/TakeConsumable/SetSaveFlag/DialogueBox/...`，状态是
    // `Idle | First Talk Ever | Have I talked to you here? | Announce | Which elevators are unlocked? |
    //  One/Two/Three elevator talk | Rewarded? | First/Second/Third/Fourth Reward | Cost | Set Cost |
    //  Not Enough Minerals | Take Meta | Unlock Boss Rush ...`，走到的分支是 `First Reward`。
    // 所以在那里"标志翻了"是**发奖励**，不是交材料（原生拿走动作计数 0、材料一件没少）。
    // 交材料那台 FSM（`SherpaDetectItem` → `PrepareTakeSherpaPickup` → `TakeSherpaPickup`）只可能在
    // 别处 ⇒ 夹具在**两处**各试一次（大厅 + 层末电梯房），每处都看**原生动作真的拿走了东西没有**，
    // 两次的结论合成同一份 tsv（成功的那次优先，都没成功就记最后一次）。
    // ------------------------------------------------------------------
    private bool progTailorSherpaFound;
    private string progTailorSherpaName = "-";
    private bool progTailorMaterialsFsm;
    private string progTailorMaterialsWhere = "-";
    private bool progTailorGatePreventCoop;
    private string progTailorGateNpc = "-";
    private bool progTailorGatePassed;
    private int progTailorAttempts;
    private bool progTailorInteractPassed;
    private bool progTailorElevatorFound;
    private bool progTailorAvailableMatches;
    private bool progTailorGatedFollowsHost;
    private bool progTailorGatedHasShortcut;
    private bool progTailorHostUnlock1;
    private bool progTailorOwnUnlock1;
    private string progTailorAvailableText = "-";
    private string progTailorOwnText = "-";
    private bool progMaterialAttempted;
    private bool progMaterialSubmitted;
    private string progMaterialWhere = "none";
    private string progMaterialFlag = "-";
    private string progMaterialLastFlag = "-";
    private string progMaterialDemandSource = "-";
    private string progMaterialDemandTypes = "-";
    private long progMaterialDetect;
    private long progMaterialTake;
    private long progMaterialTakeOk;
    private string progMaterialBefore = "-";
    private string progMaterialAfter = "-";
    private float progMaterialTotalBefore;
    private float progMaterialTotalAfter;
    private string progMaterialElementsBefore = "-";
    private string progMaterialElementsAfter = "-";
    private int progMaterialSpoken;

    private static float ProgressionMaterialTotal(PlayerController player)
    {
        GameStatsManager stats = GameStatsManager.Instance;
        // 只作"有没有东西离开本端玩家"的一个加权读数（各档量级拉开，免得小数额变化被掩盖）。
        return player.carriedConsumables.Currency + player.carriedConsumables.KeyBullets * 100f
            + player.Blanks * 1000f + stats.GetPlayerStatValue(TrackedStats.META_CURRENCY) * 10000f;
    }

    private void ProgressionWriteTailorTsv()
    {
        List<string> rows = new List<string>();
        rows.Add(role + "\t" + Field<byte>("mySlot") + "\t" + ProgFlag(progTailorSherpaFound) + "\t"
            + ProgCell(progTailorSherpaName) + "\t" + ProgFlag(progTailorMaterialsFsm) + "\t"
            + ProgCell(progTailorMaterialsWhere) + "\t" + ProgFlag(progTailorGatePreventCoop) + "\t"
            + ProgCell(progTailorGateNpc) + "\t" + ProgFlag(progTailorGatePassed) + "\t"
            + progTailorAttempts + "\t" + ProgFlag(progTailorInteractPassed) + "\t"
            + ProgFlag(progTailorElevatorFound) + "\t" + ProgFlag(progTailorAvailableMatches) + "\t"
            + ProgFlag(progTailorGatedFollowsHost) + "\t" + ProgFlag(progTailorGatedHasShortcut) + "\t"
            + ProgFlag(progTailorHostUnlock1) + "\t" + ProgFlag(progTailorOwnUnlock1) + "\t"
            + ProgFlag(progMaterialSubmitted) + "\t" + ProgCell(progMaterialFlag) + "\t"
            + ProgCell(progMaterialLastFlag) + "\t"
            + ProgCell(progMaterialWhere) + "\t" + ProgCell(progMaterialDemandSource) + "\t"
            + ProgCell(progMaterialDemandTypes) + "\t" + progMaterialDetect + "\t" + progMaterialTake
            + "\t" + progMaterialTakeOk + "\t" + ProgCell(progMaterialBefore) + "\t"
            + ProgCell(progMaterialAfter) + "\t" + ProgFloat(progMaterialTotalBefore) + "\t"
            + ProgFloat(progMaterialTotalAfter) + "\t" + ProgCell(progMaterialElementsBefore) + "\t"
            + ProgCell(progMaterialElementsAfter) + "\t" + progMaterialSpoken + "\t"
            + ProgFlag(GameStatsManager.Instance.GetFlag(GungeonFlags.SHERPA_UNLOCK1_REWARDED)) + "\t"
            + ProgCell(progTailorAvailableText) + "\t" + ProgCell(progTailorOwnText) + "\t"
            + ProgFlag(progSignDescended) + "\t" + progSignControllers + "\t" + ProgFlag(progSignPresent) + "\t"
            + ProgCell(progSignName) + "\t" + ProgFlag(progSignTalkDoer) + "\t" + ProgCell(progSignActions) + "\t"
            + ProgCell(progSignDemand) + "\t" + progSignPlacements + "\t" + ProgCell(progSignPlacementText) + "\t"
            + ProgCell(progSignFloor) + "\t" + ProgCell(progSignTileset) + "\t" + ProgFlag(progSignAttempted) + "\t"
            + ProgCell(progSignFlag) + "\t" + ProgCell(progSignBefore) + "\t" + ProgCell(progSignAfter) + "\t"
            + ProgCell(progSignElementsBefore) + "\t" + ProgCell(progSignElementsAfter) + "\t"
            + ProgFloat(progSignTotalBefore) + "\t" + ProgFloat(progSignTotalAfter));
        ProgTsv("progression-tailor", "role\tslot\tsherpaFound\tsherpaName\tmaterialsFsm\tmaterialsWhere"
            + "\tgatePreventCoop\tgateNpc\tgatePassed\tinteractAttempts\tinteractPassed\televatorFound"
            + "\tavailableMatches\tgatedFollowsHost\tgatedHasShortcut\thostUnlock1\townUnlock1\tsubmitted"
            + "\tsubmissionFlag\tlastAttemptFlag\tmaterialWhere\tdemandSource\tdemandTypes\tnativeDetect"
            + "\tnativeTake\tnativeTakeOk\tmaterialsBefore\tmaterialsAfter\tmaterialTotalBefore"
            + "\tmaterialTotalAfter\telementsBefore\telementsAfter\tmaterialSpoken\townRewarded\tavailable\town"
            + "\tsignDescended\tsignControllers\tsignPresent\tsignName\tsignTalkDoer\tsignActions\tsignDemand"
            + "\tsignPlacements\tsignPlacement\tsignFloor\tsignTileset\tsignAttempted\tsignFlag\tsignBefore"
            + "\tsignAfter\tsignElementsBefore\tsignElementsAfter\tsignTotalBefore\tsignTotalAfter",
            rows);
    }

    // 一次材料提交尝试：按那台 FSM 自己的需求备料 → 原生对话（跑满窗口）→
    // **原生"拿走"动作真的从本端玩家身上拿走了东西** + 本端自己的标志真的翻了，两条都成立才算提交。
    // `resetMeeting` 会把"他已经在大厅跟本端照过面/这档已经发过奖励"退回未发生：`Have I talked to you
    // here?` / `Rewarded?` 那两条分支是 FSM 每次交互重新判的，退回之后这次交互才可能走到 `Cost` 那一步。
    private IEnumerator ProgressionTryMaterials(string where, TalkDoerLite npc, object fsm, PlayerController player,
        float seconds, bool resetMeeting)
    {
        if (npc == null)
        {
            ProgLine("material: " + where + " 没有可交材料的 NPC");
            yield break;
        }
        GameStatsManager stats = GameStatsManager.Instance;
        if (resetMeeting)
        {
            stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_REWARDED, false);
            stats.SetFlag(GungeonFlags.SHERPA_PLAYER_HAS_TALKED_ELEVATOR_ROOM, false);
            stats.SetFlag(GungeonFlags.SHERPA_HAS_GIVEN_CURRENT_INITIAL, false);
            ProgLine("material: " + where + " 退回'还没在电梯房照过面/还没发过奖励' -> "
                + ProgressionShortcutDigest());
        }
        List<int> itemIds = ProgressionSherpaItemIds(fsm);
        string demandTypes;
        // 需求**类型**与需求**物品**分开读：`SOMETHING_*` 那三种不是某个 id（只有类型），
        // `SPECIFIC_ITEM` 才是某个 id。两条都报出来，"备了什么料"与"它要什么"才对得上号。
        List<int> npcIds = ProgressionNpcDemandIds(npc, out demandTypes);
        string source = "materialsFsm";
        if (itemIds.Count == 0)
        {
            itemIds = npcIds;
            source = "npcFsm";
        }
        if (itemIds.Count == 0)
        {
            itemIds = ProgressionMasterRoundIds();
            source = "masterRound";
        }
        ProgLine("material: " + where + " npc=" + npc.name + " source=" + source + " types=" + demandTypes
            + " pickupIds=" + string.Join(",", itemIds.ConvertAll(
                delegate(int id) { return id.ToString(CultureInfo.InvariantCulture); }).ToArray()));
        ProgressionFillMaterials(player, itemIds);
        List<GungeonFlags> watched = ProgressionWatchedUnlockFlags();
        string watchBefore = ProgressionFlagSetText(watched);
        string before = ProgressionMaterialText(player);
        float totalBefore = ProgressionMaterialTotal(player);
        string elementsBefore = ProgressionSherpaElementText();
        long detectBefore = progressionSherpaDetect;
        long takeBefore = progressionSherpaTake;
        long takeOkBefore = progressionSherpaTakeOk;
        int spokenBefore = npc.NumTimesSpokenTo;
        BraveInput input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
        if (input != null && input.ActiveActions != null)
            progressionInteractControl = input.ActiveActions.InteractAction as OneAxisInputControl;
        player.ClearInputOverride("etgm-four-test");
        yield return ProgressionConverse(npc, player, seconds, "material(" + where + ":" + npc.name + ")", null);
        long detect = progressionSherpaDetect - detectBefore;
        long take = progressionSherpaTake - takeBefore;
        long takeOk = progressionSherpaTakeOk - takeOkBefore;
        string flag = ProgressionFirstFlipped(watched, watchBefore);
        string after = ProgressionMaterialText(player);
        float totalAfter = ProgressionMaterialTotal(player);
        string elementsAfter = ProgressionSherpaElementText();
        bool took = takeOk > 0 || totalAfter < totalBefore - 0.001f;
        bool ok = flag != "-" && took;
        ProgLine("material: " + where + " done spoken " + spokenBefore + "->" + npc.NumTimesSpokenTo
            + " flag=" + flag + " nativeDetect=" + detect + " nativeTake=" + take + " nativeTakeOk=" + takeOk
            + " took=" + took + " materials " + before + " -> " + after + " total "
            + ProgFloat(totalBefore) + " -> " + ProgFloat(totalAfter) + " elements " + elementsBefore + " -> "
            + elementsAfter + " submitted=" + ok);
        // 试过的那几次都要留痕：
        //  * `progMaterialFlag` = **第一次**看到的标志变化（之后不再被"-"覆盖，否则"试过什么"会被后面
        //    什么都没发生的尝试抹掉——20260920-153723-771 就是这个毛病）；
        //  * `progMaterialLastFlag` = 最后一次尝试的标志变化；
        //  * 成功的一次（`ok`）优先占住其余证据字段，都没成功就记最后一次，如实反映"卡在哪"。
        if (flag != "-" && progMaterialFlag == "-") progMaterialFlag = flag;
        progMaterialLastFlag = flag;
        if (ok || !progMaterialSubmitted)
        {
            progMaterialAttempted = true;
            progMaterialSubmitted = ok;
            progMaterialWhere = where;
            progMaterialDemandSource = source;
            progMaterialDemandTypes = demandTypes;
            progMaterialDetect = detect;
            progMaterialTake = take;
            progMaterialTakeOk = takeOk;
            progMaterialBefore = before;
            progMaterialAfter = after;
            progMaterialTotalBefore = totalBefore;
            progMaterialTotalAfter = totalAfter;
            progMaterialElementsBefore = elementsBefore;
            progMaterialElementsAfter = elementsAfter;
            progMaterialSpoken = npc.NumTimesSpokenTo - spokenBefore;
        }
    }

    private IEnumerator RunProgressionTailorPhase()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        GameStatsManager stats = GameStatsManager.Instance;
        ProgLine("tailor: npcs=" + ProgressionNpcDigest());
        ProgLine("tailor: material fsms=" + ProgressionFsmInventory());
        ProgLine("tailor: fsm roster=" + ProgressionAllFsmInventory(40));
        object materialsFsm;
        string materialsWhere;
        TalkDoerLite sherpa = ProgressionFindMaterialsNpc(out materialsFsm, out materialsWhere);
        ShortcutElevatorController elevator = ProgressionFindShortcutElevator();
        ProgLine("tailor: materialsNpc=" + (sherpa == null ? "none" : sherpa.name + " active="
                + sherpa.gameObject.activeInHierarchy + " preventCoop=" + sherpa.PreventCoopInteraction
                + " interactable=" + sherpa.IsInteractable + " pos=" + sherpa.transform.position)
            + " fsmFound=" + (materialsFsm != null) + " where=" + materialsWhere
            + " elevator=" + (elevator == null ? "none" : elevator.name + " defs=" + elevator.definedShortcuts.Length));
        if (materialsFsm != null)
        {
            ProgLine("tailor: materialsFsm states=" + ProgressionFsmStateNames(materialsFsm));
            ProgLine("tailor: materialsFsm actions=" + ProgressionAllActionNames(materialsFsm));
            ProgLine("tailor: materialsFsm demand=" + ProgressionDescribeFsm(materialsFsm));
            ProgLine("tailor: materialsFsm mode=" + ProgressionFsmString(materialsFsm, "currentMode")
                + " active=" + ProgressionFsmActiveDigest(materialsFsm));
        }
        if (sherpa != null)
        {
            Array sherpaFsms = ProgressionFsmsOf(sherpa);
            StringBuilder fsmList = new StringBuilder();
            for (int i = 0; sherpaFsms != null && i < sherpaFsms.Length; i++)
            {
                object fsm = sherpaFsms.GetValue(i);
                if (i > 0) fsmList.Append('|');
                fsmList.Append(i).Append(':').Append(ProgressionMaterialActionNames(fsm)).Append('@')
                    .Append(ProgressionFsmActiveDigest(fsm)).Append("/mode=")
                    .Append(ProgressionFsmString(fsm, "currentMode"));
            }
            ProgLine("tailor: npcFsms=" + (fsmList.Length == 0 ? "none" : fsmList.ToString()));
            // 交材料那条链（`SherpaDetectItem` → `PrepareTakeSherpaPickup` → `TakeSherpaPickup`）到底在不在
            // 这位 NPC 名下的 FSM 里、以及他有哪些状态：一行 dump 就能把"是没这条链"与"没走到那条分支"
            // 分开——上一跑两者混在一起，标志翻了就被当成了交材料。
            for (int i = 0; sherpaFsms != null && i < sherpaFsms.Length; i++)
            {
                object fsm = sherpaFsms.GetValue(i);
                ProgLine("tailor: sherpaFsm" + i + " states=" + ProgressionFsmStateNames(fsm));
                ProgLine("tailor: sherpaFsm" + i + " actions=" + ProgressionAllActionNames(fsm));
                ProgLine("tailor: sherpaFsm" + i + " audit=" + ProgressionDescribeFsm(fsm));
            }
            string sherpaDemandTypes;
            List<int> sherpaDemand = ProgressionNpcDemandIds(sherpa, out sherpaDemandTypes);
            ProgLine("tailor: sherpaDemand types=" + sherpaDemandTypes + " ids=" + string.Join(",",
                sherpaDemand.ConvertAll(delegate(int id) { return id.ToString(CultureInfo.InvariantCulture); }).ToArray()));
        }
        // 门禁取证的 NPC **另选一位**：拿要交材料的那位做门禁实验会把他的对话推进搅在一起
        // （上一跑 B 就是这么卡死的）。这里挑一位纯对话的常驻 NPC，原版那条字段是原版给铁匠/Tailor
        // 设的同一个字段，取谁都能验"门禁开着也不挡本端玩家"。
        TalkDoerLite gated = ProgressionFindGateNpc();
        ProgLine("tailor: gateNpc=" + (gated == null ? "none" : gated.name + " nativePreventCoop="
            + gated.PreventCoopInteraction + " interactable=" + gated.IsInteractable));
        ProgressionLogShortcutPrecondition("tailor");

        // (1) 主机侧的"host 已解锁"是 D33 的另一半（原生 SetFlag）
        if (role == "A")
        {
            stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE, true);
            ProgLine("tailor: host 前置 unlock1=" + stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE));
        }
        if (elevator != null) ProgressionRefreshShortcuts(elevator);

        // (2) 主机把自己的原生上下文用产品的编码器写成 blob（检查点转移的同一对函数）
        string contextPath = Path.Combine(root, "progression-host-context.bin");
        if (role == "A")
        {
            byte[] bytes = ProgressionEncodeNativeContext(ProgressionCaptureNativeContext());
            if (bytes == null || bytes.Length == 0) ProgLine("tailor: 主机上下文编码失败，放行取证作废");
            else File.WriteAllBytes(contextPath, bytes);
        }
        yield return ProgWait("host native context blob", delegate
        {
            return File.Exists(contextPath) && new FileInfo(contextPath).Length > 8;
        }, 25f);

        // (3) 非主机端应用主机上下文 ⇒ `GetFlag` 由产品前缀改写成主机检查点的标志集 ⇒ 原生
        //     `DetermineAvailableShortcuts` 按 host 放行（D33）。窗口结束后收回。
        bool gatedFollowsHost = false;
        bool gatedHasShortcut = false;
        ProgressionNativeSnapshot snapshot = ProgressionSnapshot();
        if (role != "A" && File.Exists(contextPath))
        {
            byte[] bytes = File.ReadAllBytes(contextPath);
            object context = ProgressionDecodeNativeContext(bytes);
            if (context != null)
            {
                ProgressionApplyNativeContext(context);
                bool hostFlag = stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE);
                bool ownFlag = ProgressionHasOwnFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE);
                gatedFollowsHost = hostFlag && !ownFlag;
                if (elevator != null)
                {
                    ProgressionRefreshShortcuts(elevator);
                    List<GungeonFlags> available = ProgressionAvailableShortcuts(elevator);
                    gatedHasShortcut = available.Contains(GungeonFlags.SHERPA_UNLOCK1_COMPLETE);
                    ProgLine("gating: available under host context = " + ProgressionFlagsText(available)
                        + " (own=" + ProgressionFlagsText(ProgressionExpectedShortcuts(elevator)) + ")");
                }
                ProgLine("gating: hostFlag=" + hostFlag + " ownFlag=" + ownFlag
                    + " followsHost=" + gatedFollowsHost + " hasShortcut=" + gatedHasShortcut);
            }
            else ProgLine("gating: 主机上下文 blob 解码失败 (" + bytes.Length + " bytes)");
        }
        ProgressionRestore(snapshot);
        if (elevator != null) ProgressionRefreshShortcuts(elevator);

        int gateAttempts = 0;
        bool gatePassed = false;
        bool preventCoop = false;
        if (role == "B")
        {
            BraveInput input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
            if (input != null && input.ActiveActions != null)
                progressionInteractControl = input.ActiveActions.InteractAction as OneAxisInputControl;
            player.ClearInputOverride("etgm-four-test");

            // (4a) D29 的门禁前提：非主机端和一台**带 `PreventCoopInteraction`** 的真实 NPC 说话
            if (gated != null)
            {
                // 打开原版那条门禁字段本身（原版靠它让"非 P1"的玩家吃闭门羹），再证明它挡不住本端玩家。
                bool nativeGate = gated.PreventCoopInteraction;
                gated.PreventCoopInteraction = true;
                preventCoop = gated.PreventCoopInteraction;
                Vector2 gateSpot = gated.specRigidbody != null
                    ? gated.specRigidbody.UnitCenter + new Vector2(0.9f, 0f) : (Vector2)gated.transform.position;
                player.WarpToPoint(gateSpot, false, true);
                player.specRigidbody.Velocity = Vector2.zero;
                yield return YieldUnscaled(0.5f);
                int before = gated.NumTimesSpokenTo;
                yield return ProgressionConverse(gated, player, 8f, "gate(" + gated.name + ")", null);
                gateAttempts = 1;
                gatePassed = gated.NumTimesSpokenTo > before;
                ProgLine("gate: " + gated.name + " nativePreventCoop=" + nativeGate + " enforcedGate=" + preventCoop
                    + " spoken " + before + "->" + gated.NumTimesSpokenTo + " passed=" + gatePassed
                    + " isPrimary=" + player.IsPrimaryPlayer + " allPlayers=" + GameManager.Instance.AllPlayers.Length
                    + " on role " + role);
                gated.PreventCoopInteraction = nativeGate;
            }

            // (4b) 大厅里这位 NPC 的对话（非主机端能原生到达他并说上话），再按材料 FSM 试交材料。
            // 交材料那条链只可能在带 `SherpaDetectItem` 那一族动作的 FSM 上；大厅这位没有（实测），
            // 所以这里试两次——原样一次，以及把"已经照过面 / 已经发过奖励"退回未发生一次——每次都按
            // **原生动作真的拿走东西了没有**裁决，绝不拿"标志翻了"顶替。
            if (sherpa != null)
            {
                Vector2 target = sherpa.specRigidbody != null
                    ? sherpa.specRigidbody.UnitCenter + new Vector2(0.9f, 0f) : (Vector2)sherpa.transform.position;
                player.WarpToPoint(target, false, true);
                player.specRigidbody.Velocity = Vector2.zero;
                yield return YieldUnscaled(0.5f);
                BraveInput pressInput = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
                if (pressInput != null && pressInput.ActiveActions != null)
                    progressionInteractControl = pressInput.ActiveActions.InteractAction as OneAxisInputControl;
                player.ClearInputOverride("etgm-four-test");
                int before = sherpa.NumTimesSpokenTo;
                yield return ProgressionConverse(sherpa, player, 15f, "tailor(" + sherpa.name + ")", null);
                progTailorAttempts = sherpa.NumTimesSpokenTo - before;
                progTailorInteractPassed = sherpa.NumTimesSpokenTo > before || sherpa.TalkingPlayer == player;
                ProgLine("tailor: B 与大厅那位 spoken " + before + "->" + sherpa.NumTimesSpokenTo
                    + " passed=" + progTailorInteractPassed + " " + ProgressionShortcutDigest());
                yield return ProgressionTryMaterials("foyer", sherpa, materialsFsm, player, 20f, false);
                yield return ProgressionTryMaterials("foyer-reset", sherpa, materialsFsm, player, 20f, true);
                // 第三/第四次：那台 FSM 自己的分支表里还有 `Announce`（"我给你讲讲怎么解锁"）与随电梯旋转
                // 送进去的 `rotatoPotato` 事件（`ShortcutElevatorController.SetSherpaText` 就是这么给同房间
                // NPC 发的）。这两个都是**原版自己用的入口**，夹具照它发一次，看会不会走到 `Cost`/`Take Meta`
                // 那一步（`rotatoPotato` 是事件注入，与注入交互键同源）。
                stats.SetFlag(GungeonFlags.SHERPA_HAS_GIVEN_CURRENT_INITIAL, true);
                stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_REWARDED, false);
                yield return ProgressionTryMaterials("foyer-initial", sherpa, materialsFsm, player, 20f, false);
                try { sherpa.SendPlaymakerEvent("rotatoPotato"); ProgLine("material: foyer-rotato sent rotatoPotato"); }
                catch (Exception error) { ProgLine("material: foyer-rotato 事件发送异常 " + error.Message); }
                yield return ProgressionTryMaterials("foyer-rotato", sherpa, materialsFsm, player, 20f, false);
            }
        }
        yield return YieldUnscaled(0.4f);
        yield return ProgBarrier("progression-tailor", 120f);

        // (5) 收集：本端自己的捷径解析 vs. 本端自己的标志；主机把"host 已解锁"这一半广播给其余端入表
        List<GungeonFlags> own = elevator == null ? new List<GungeonFlags>() : ProgressionExpectedShortcuts(elevator);
        List<GungeonFlags> native = elevator == null ? new List<GungeonFlags>() : ProgressionAvailableShortcuts(elevator);
        bool availableMatches = own.Count == native.Count;
        if (availableMatches)
            for (int i = 0; i < own.Count; i++) if (own[i] != native[i]) availableMatches = false;
        bool ownUnlock1 = stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE);
        string statePath = Path.Combine(root, "progression-host-unlock-" + role + ".tsv");
        File.WriteAllText(statePath, (role == "A" ? "1" : "0") + "\t" + (ownUnlock1 ? "1" : "0"));
        yield return ProgWait("all four host-unlock states", delegate
        {
            foreach (string item in EarlyRoles())
                if (!File.Exists(Path.Combine(root, "progression-host-unlock-" + item + ".tsv"))) return false;
            return true;
        }, 25f);
        bool hostUnlock1 = false;
        string hostPath = Path.Combine(root, "progression-host-unlock-A.tsv");
        if (File.Exists(hostPath))
        {
            string[] fields = File.ReadAllText(hostPath).Split('\t');
            hostUnlock1 = fields.Length > 1 && fields[1] == "1";
        }
        ProgLine("tailor: elevator " + (elevator == null ? "missing" : "present"));
        progTailorSherpaFound = sherpa != null;
        progTailorSherpaName = sherpa == null ? "-" : sherpa.name;
        progTailorMaterialsFsm = materialsFsm != null;
        progTailorMaterialsWhere = materialsWhere;
        progTailorGatePreventCoop = preventCoop;
        progTailorGateNpc = gated == null ? "-" : gated.name;
        progTailorGatePassed = gatePassed;
        progTailorElevatorFound = elevator != null;
        progTailorAvailableMatches = availableMatches;
        progTailorGatedFollowsHost = gatedFollowsHost;
        progTailorGatedHasShortcut = gatedHasShortcut;
        progTailorHostUnlock1 = hostUnlock1;
        progTailorOwnUnlock1 = ownUnlock1;
        progTailorAvailableText = ProgressionFlagsText(native);
        progTailorOwnText = ProgressionFlagsText(own);
        ProgressionWriteTailorTsv();
        Mark("progression-tailor-written");
        yield return ProgWait("all four tailor writes", delegate { return AllMarked("progression-tailor-written"); }, 60f);
    }

    // 提交断言看的这一组标志：四档捷径的**进度**标志（COMPLETE / ELEMENT1..4 / REWARDED）。
    // 不写死"就是 UNLOCK1_COMPLETE"：那位 NPC 的 FSM 先要哪一格由它自己的分支决定。
    private static List<GungeonFlags> ProgressionWatchedUnlockFlags()
    {
        return new List<GungeonFlags>(new GungeonFlags[] {
            GungeonFlags.SHERPA_UNLOCK1_COMPLETE, GungeonFlags.SHERPA_UNLOCK1_ELEMENT1,
            GungeonFlags.SHERPA_UNLOCK1_ELEMENT2, GungeonFlags.SHERPA_UNLOCK1_ELEMENT3,
            GungeonFlags.SHERPA_UNLOCK1_ELEMENT4, GungeonFlags.SHERPA_UNLOCK1_REWARDED,
            GungeonFlags.SHERPA_UNLOCK2_COMPLETE, GungeonFlags.SHERPA_UNLOCK2_ELEMENT1,
            GungeonFlags.SHERPA_UNLOCK3_COMPLETE, GungeonFlags.SHERPA_UNLOCK4_COMPLETE });
    }

    private static string ProgressionFlagSetText(List<GungeonFlags> flags)
    {
        GameStatsManager stats = GameStatsManager.Instance;
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < flags.Count; i++)
            text.Append(stats.GetFlag(flags[i]) ? '1' : '0');
        return text.ToString();
    }

    // 哪一条先翻的（`before` 是同一批标志的 0/1 串，等长）。
    private static string ProgressionFirstFlipped(List<GungeonFlags> flags, string before)
    {
        GameStatsManager stats = GameStatsManager.Instance;
        for (int i = 0; i < flags.Count; i++)
            if (i < before.Length && before[i] == '0' && stats.GetFlag(flags[i])) return flags[i].ToString();
        return "-";
    }

    // ------------------------------------------------------------------
    // 阶段 2（一层入口房）：非主机端拿到一件真实的 Bullet 部件
    // ------------------------------------------------------------------
    private static PickupObject ProgressionFindBulletPart(out string kind)
    {
        kind = "-";
        if (!PickupObjectDatabase.HasInstance) return null;
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            PickupObject obj = objects[i];
            if (obj == null) continue;
            string type = obj.GetType().Name;
            if (type == "AncientPrimerItem" || type == "ArcaneGunpowderItem"
                || type == "AstralSlugItem" || type == "ObsidianShellItem")
            {
                kind = type;
                return obj;
            }
        }
        return null;
    }

    // "还在场上"的判据是**自由实体**：`transform.parent == null`。
    // 原生收走一件被动物品时 `PassiveItem.Pickup` → `player.AcquirePassiveItem` 会把它
    // `transform.parent = GunPivot` 并关掉渲染（`ShouldBeDestroyedOnExistence` 默认 false ⇒ 不销毁），
    // 所以"场上还有没有"不能按坐标数（已收走那件就挂在站在原地的玩家身上）。
    private static bool ProgressionPickupIsWorldFree(PickupObject pickup)
    {
        return pickup != null && pickup.gameObject != null && pickup.transform.parent == null
            && pickup.gameObject.activeInHierarchy;
    }

    private static int ProgressionWorldPickups(int pickupId, Vector2 center, float radius)
    {
        int count = 0;
        PickupObject[] found = UnityEngine.Object.FindObjectsOfType<PickupObject>();
        for (int i = 0; i < found.Length; i++)
        {
            PickupObject pickup = found[i];
            if (pickup == null || pickup.PickupObjectId != pickupId) continue;
            if (!ProgressionPickupIsWorldFree(pickup)) continue;
            if (((Vector2)pickup.transform.position - center).sqrMagnitude > radius * radius) continue;
            count++;
        }
        return count;
    }

    private static bool ProgressionNearestWorldPickup(int pickupId, Vector2 center, float radius, out Vector2 target)
    {
        target = Vector2.zero;
        float best = radius * radius;
        bool found = false;
        PickupObject[] objects = UnityEngine.Object.FindObjectsOfType<PickupObject>();
        for (int i = 0; i < objects.Length; i++)
        {
            PickupObject pickup = objects[i];
            if (pickup == null || pickup.PickupObjectId != pickupId) continue;
            if (!ProgressionPickupIsWorldFree(pickup)) continue;
            float distance = ((Vector2)pickup.transform.position - center).sqrMagnitude;
            if (distance > best) continue;
            best = distance;
            target = pickup.transform.position;
            found = true;
        }
        return found;
    }

    private IEnumerator RunProgressionBulletPartPhase()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        byte slot = Field<byte>("mySlot");
        string positionPath = Path.Combine(root, "progression-part-position.tsv");
        if (role == "A")
        {
            string hostKind;
            PickupObject prefab = ProgressionFindBulletPart(out hostKind);
            Check(prefab != null, "the item database carries a real Bullet component pickup");
            if (prefab != null)
            {
                // 位置按 **B 的开局格**取（同一层、同一间入口房 ⇒ 四端同一格），B 要走过来拿。
                Vector2 near = player.transform.position;
                Vector2 bSpot;
                if (FindFormationSpot(1, out bSpot)) near = bSpot;
                Vector2 spawn = near + new Vector2(3f, 0f);
                RoomHandler room = player.CurrentRoom;
                if (room != null)
                {
                    IntVector2? cell = room.GetNearestAvailableCell(spawn, IntVector2.One, CellTypes.FLOOR);
                    if (cell.HasValue) spawn = cell.Value.ToVector2() + new Vector2(0.5f, 0.5f);
                }
                File.WriteAllText(positionPath, ProgFloat(spawn.x) + "\t" + ProgFloat(spawn.y) + "\t"
                    + prefab.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + ProgCell(ProgressionPickupName(prefab)) + "\t" + hostKind);
                ProgLine("part: host chose " + hostKind + " id=" + prefab.PickupObjectId + " ("
                    + ProgressionPickupName(prefab) + ") at " + spawn);
            }
        }
        yield return ProgWait("the part spawn position exists", delegate { return File.Exists(positionPath); }, 25f);
        if (!File.Exists(positionPath)) { ProgLine("part: 没有位置文件，停止该阶段"); yield break; }
        string[] fields = File.ReadAllText(positionPath).Split('\t');
        Vector2 position = new Vector2(float.Parse(fields[0], CultureInfo.InvariantCulture),
            float.Parse(fields[1], CultureInfo.InvariantCulture));
        int partId = int.Parse(fields[2], CultureInfo.InvariantCulture);
        string partName = fields[3];
        string kind = fields[4];
        progressionPartId = partId;
        progressionPartName = partName;

        // 世界怎么来的：这个 mod 的枪/物品生成是**种子化**的（每端按同一份种子各长一份世界），
        // 所以夹具让**每一端**用游戏自己的 `LootEngine.SpawnItem` 在同一个世界里种下同一件部件
        // —— 形态与房间奖励/商店补货一致；产品的世界生成钩子（`WorldLootSpawnPostfix`）只登记币，
        // 物品的"四端一致"来自**确定性生成**，这也正是本条目要核对的：同一世界位置上四端各有一件同 id 的部件。
        PickupObject partPrefab = PickupObjectDatabase.GetById(partId);
        int localBefore = ProgressionWorldPickups(partId, position, 5f);
        if (partPrefab != null && localBefore == 0)
        {
            LootEngine.SpawnItem(partPrefab.gameObject, position, Vector2.zero, 0.6f);
            ProgLine("part: local world spawn on " + role + " at " + position);
        }
        bool seen = false;
        yield return ProgWait("the part entity appears in this end's own world", delegate
        {
            seen = ProgressionWorldPickups(partId, position, 5f) > 0;
            return seen;
        }, 25f);
        int seenCount = ProgressionWorldPickups(partId, position, 5f);
        ProgLine("part: world entity seen=" + seen + " freeCount=" + seenCount + " on " + role);
        yield return ProgBarrier("progression-part-seen", 45f);

        // 非主机端 B 走**原生拾取**把它拿走。原生的拾取是"走到 1 格内 + 按交互键"，不是踩上去自动拿：
        // `PlayerController.Update` 只在 `m_activeActions.InteractAction.WasPressed` 时调
        // `IPlayerInteractable.Interact`（`PassiveItem.Interact` ⇒ `Pickup`），产品在每一个具体
        // `Pickup` 上的仲裁前缀（`FilterEquipmentPickup`：不属于共享装备表 ⇒ 交回原生）照常执行。
        // 上一跑只走到实体旁边**没按过键**，所以 `acquireRoute=api`（夹具兜底）——这次按下去。
        string acquireRoute = "none";
        if (role == "B")
        {
            BraveInput input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
            if (input != null && input.ActiveActions != null)
                progressionInteractControl = input.ActiveActions.InteractAction as OneAxisInputControl;
            player.ClearInputOverride("etgm-four-test");
            Vector2[] offsets = new Vector2[] { new Vector2(0f, 0f), new Vector2(0.45f, 0f),
                new Vector2(-0.45f, 0f), new Vector2(0f, 0.45f), new Vector2(0f, -0.45f) };
            for (int attempt = 0; attempt < offsets.Length && !ProgressionPlayerHas(player, partId); attempt++)
            {
                Vector2 target;
                if (!ProgressionNearestWorldPickup(partId, position, 8f, out target)) break;
                player.WarpToPoint(target + offsets[attempt], false, true);
                player.specRigidbody.Velocity = Vector2.zero;
                yield return YieldUnscaled(0.4f);
                IPlayerInteractable nearest = player.CurrentRoom != null
                    ? player.CurrentRoom.GetNearestInteractable(player.CenterPosition, 1f, player) : null;
                ProgressionArmPress(4);
                yield return YieldUnscaled(0.5f);
                ProgLine("part: B attempt=" + attempt + " nearest="
                    + (nearest == null ? "none" : nearest.GetType().Name) + " pressed=" + progressionPressInjected
                    + " has=" + ProgressionPlayerHas(player, partId));
                if (ProgressionPlayerHas(player, partId)) acquireRoute = "interact";
            }
            progressionInteractControl = null;
            progressionPressFrames = 0;
            if (!ProgressionPlayerHas(player, partId))
            {
                // 兜底①：直接调**原生交互入口**（`IPlayerInteractable.Interact` = 按键之后那一句），
                // 输入注入没生效时它仍是原生那条路（不是 `Pickup` 的 API 直呼）。
                PickupObject[] objects = UnityEngine.Object.FindObjectsOfType<PickupObject>();
                for (int i = 0; i < objects.Length; i++)
                {
                    PickupObject pickup = objects[i];
                    if (pickup == null || pickup.PickupObjectId != partId) continue;
                    if (!ProgressionPickupIsWorldFree(pickup)) continue;
                    if (((Vector2)pickup.transform.position - position).sqrMagnitude > 64f) continue;
                    if (pickup is PassiveItem) ((PassiveItem)pickup).Interact(player);
                    else if (pickup is PlayerItem) ((PlayerItem)pickup).Interact(player);
                    else if (pickup is Gun) ((Gun)pickup).Interact(player);
                    acquireRoute = "interact-direct";
                    break;
                }
                yield return YieldUnscaled(0.5f);
            }
            ProgLine("part: B acquire route=" + acquireRoute + " has=" + ProgressionPlayerHas(player, partId));
        }
        yield return ProgBarrier("progression-part-claimed", 45f);

        // 四端各自的观察：B 自己那份实体被吃掉、部件进 B 的私人库存；**另外三端的自己那份世界原样不动**
        // （D1：物品是每人一份、商店/世界货架不同步 ⇒ 别人的拾取不会搬走你屏幕上的东西）。
        // "被吃掉"看的是**世界里的自由实体**（`transform.parent == null`）：原生收走一件被动物品时
        // `PassiveItem.Pickup` 会把它挂到玩家的 `GunPivot` 上并关掉渲染（`ShouldBeDestroyedOnExistence`
        // 默认 false ⇒ 不销毁）——上一跑按"5 格内还有没有这个 id"来判，把已经收走的那件（挂到玩家身上、
        // 就站在同一格）也算成了"还在场上"，`ownEntityGone` 于是永远是 0。
        int localAfter = ProgressionWorldPickups(partId, position, 5f);
        bool ownGone = localAfter == 0;
        bool owns = ProgressionPlayerHas(player, partId);
        ProgLine("part: after freeCount=" + localAfter + " ownGone=" + ownGone + " owns=" + owns + " on " + role);
        yield return ProgCapture("progression-part");
        yield return ProgBarrier("progression-part-done", 45f);

        bool blacksmithFound = false;
        TalkDoerLite[] npcs = Resources.FindObjectsOfTypeAll<TalkDoerLite>();
        for (int i = 0; i < npcs.Length; i++)
        {
            if (npcs[i] == null) continue;
            Array fsms = ProgArray(npcs[i], "playmakerFsms");
            if (fsms == null) continue;
            for (int j = 0; j < fsms.Length; j++)
                if (ProgressionFsmHasAction(fsms.GetValue(j),
                    new string[] { "BlacksmithDetectItem", "TakeBlacksmithPickup" })) blacksmithFound = true;
        }
        List<string> rows = new List<string>();
        rows.Add(role + "\t" + slot + "\t" + partId.ToString(CultureInfo.InvariantCulture) + "\t" + ProgCell(partName)
            + "\t" + kind + "\t" + ProgFlag(seen) + "\t" + seenCount + "\t" + ProgFlag(ownGone) + "\t" + localAfter
            + "\t" + ProgFlag(owns) + "\t" + acquireRoute
            + "\t" + ProgFlag(player.IsPrimaryPlayer) + "\t" + GameManager.Instance.AllPlayers.Length
            + "\t" + ProgFlag(blacksmithFound));
        ProgTsv("progression-part", "role\tslot\tpartId\tpartName\tpartKind\tentitySeen\tseenFree"
            + "\townFreeGone\townFreeAfter\townsPart\tacquireRoute\tisPrimary\tallPlayers\tblacksmithFound", rows);
        Mark("progression-part-written");
        yield return ProgWait("all four part writes", delegate { return AllMarked("progression-part-written"); }, 60f);
    }

    // ------------------------------------------------------------------
    // 阶段 3（Forge）：非主机端把 Bullet 部件交给铁匠（她只在 Forge）
    // ------------------------------------------------------------------
    // "这一层真的可以动了"：场景名就是那一层的 `dungeonSceneName`（`GetLevelDefinitionFromName` 用的
    // 同一个名字），比拿 tileset 猜更直接；其余条件与既有 `FloorReady` 同源。
    // "这一层真的载进来了"的读数：**不能用 `SceneManager.GetActiveScene()`**。地下城场景是
    // `LoadNextLevelAsync_CR` 里 `SceneManager.LoadScene("LoadingDungeon")` 之后再**附加加载**
    // （`ResourceManager.LoadSceneAsyncFromBundle(..., LoadSceneMode.Additive)`，
    // `decompiled/GameManager.cs:2120/2142/2147`）⇒ 活动场景恒为 `LoadingDungeon`。
    // 实测（20260920-150754-137）：A 端在 Forge 里 `tileset=FORGEGEON` 却因为活动场景名不等于
    // `tt_forge` 白等了 240s，铁匠阶段于是在没到位的现场空跑。游戏自己记着最后载入的层定义
    // （`GameManager.GetLastLoadedLevelDefinition()`，public），拿它比。
    private static string ProgressionLoadedLevelName()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return "-";
        GameLevelDefinition loaded = gm.GetLastLoadedLevelDefinition();
        return loaded == null || string.IsNullOrEmpty(loaded.dungeonSceneName) ? "-" : loaded.dungeonSceneName;
    }

    private static bool ProgressionInScene(string sceneName)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.Dungeon == null) return false;
        return ProgressionLoadedLevelName() == sceneName;
    }

    private bool ProgressionSceneReady(string sceneName)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null || gm.Dungeon == null
            || gm.Dungeon.data == null || gm.PrimaryPlayer.specRigidbody == null) return false;
        if (ProgressionLoadedLevelName() != sceneName) return false;
        PlayerController player = gm.PrimaryPlayer;
        if (player.IsFalling || player.CurrentInputState != PlayerInputState.AllInput || player.IsInputOverridden
            || player.CurrentRoom == null || !gm.Dungeon.data.rooms.Contains(player.CurrentRoom)) return false;
        if (role != "A" && (Field<float>("followLoadTimer") >= 0f || Field<bool>("pendingStartSeen"))) return false;
        return true;
    }

    // host 发起换层（原生 `LoadCustomLevel`，与既有场景把队伍送到别的层的做法同一条），四端各自等到位。
    // 已经在目标层就不发那次加载 —— 于是"上一阶段已经 hop 过"与"这一阶段自己 hop"是同一段代码。
    private IEnumerator ProgressionEnsureFloor(string sceneName, float seconds)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player != null) player.ClearInputOverride("etgm-four-test");
        yield return ProgBarrier("progression-hop-" + sceneName, 60f);
        // 主机换层之前先等产品自己的"上一层已经就位"握手：`LoadCustomLevelHook` 在
        // `hostFloorLoading` 还是 true 时会**直接吞掉**主机发起的 `LoadCustomLevel`
        // （实测 20260920-163920-950：请求比 `Host world ready: 4 tt5` 早一帧 ⇒ 那次换层被吞，
        // 队伍在第 2 层多待了 240s，保存阶段于是在第 2 层上跑）。
        if (!ProgressionInScene(sceneName) && role == "A")
            yield return ProgWait("host world handshake before " + sceneName,
                delegate { return !Field<bool>("hostFloorLoading"); }, 30f);
        if (!ProgressionInScene(sceneName) && role == "A")
        {
            ProgLine("floor: host loading " + sceneName + " from level=" + ProgressionLoadedLevelName());
            GameManager.Instance.LoadCustomLevel(sceneName);
        }
        if (!ProgressionSceneReady(sceneName))
            yield return ProgWait("the party stands in " + sceneName,
                delegate { return ProgressionSceneReady(sceneName); }, seconds);
        if (ProgressionSceneReady(sceneName))
        {
            ProgLine("floor: reached " + sceneName + " level=" + ProgressionLoadedLevelName());
            GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
            yield return YieldUnscaled(1.0f);
        }
        else ProgLine("floor: 没到 " + sceneName + "（" + DescribeWorld() + "）");
    }

    // 铁匠：**先按名字**找到人（`NPC_Blacksmith`），唤醒她那一间房、把本端玩家送到她面前，再按她 FSM 上的
    // `BlacksmithDetectItem`/`TakeBlacksmithPickup` 认那台 FSM。
    // 上一跑（20260920-150754-137）反过来"先扫 FSM"：那时她还没被房间激活，扫描一无所获，`smithFound=0`
    // 白跑一场；而且更早的根因是"到 Forge 了没有"用了 `GetActiveScene()`（地下城是附加加载的，见上面）。
    private static TalkDoerLite ProgressionFindBlacksmith(out object smithFsm, out string where)
    {
        smithFsm = null;
        where = "-";
        TalkDoerLite smith = ProgressionFindNpcNamed("blacksmith");
        if (smith == null) { where = "no NPC_Blacksmith in the scene"; return null; }
        Array fsms = ProgressionFsmsOf(smith);
        for (int i = 0; fsms != null && i < fsms.Length; i++)
        {
            if (!ProgressionFsmHasAction(fsms.GetValue(i), ProgressionBlacksmithFsmActions)) continue;
            smithFsm = fsms.GetValue(i);
            where = smith.name + "/fsm" + i;
            return smith;
        }
        TalkDoerLite owner = ProgressionFindNpcWithFsm(ProgressionBlacksmithFsmActions, out smithFsm, out where);
        if (owner != null) return owner;
        where = "name-only:" + smith.name + " fsms=" + (fsms == null ? 0 : fsms.Length);
        return smith;
    }

    // 让这位 NPC 的房间真正活起来：先把她这条父链上被关掉的物体打开，再把房间标成活动
    // （与保存阶段唤醒层末电梯房用的是同一对原生入口）。
    private static void ProgressionWakeNpcRoom(TalkDoerLite npc)
    {
        if (npc == null) return;
        Transform node = npc.transform;
        while (node != null && !node.gameObject.activeSelf)
        {
            node.gameObject.SetActive(true);
            node = node.parent;
        }
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
        IntVector2 cell = new IntVector2(Mathf.FloorToInt(npc.transform.position.x),
            Mathf.FloorToInt(npc.transform.position.y));
        RoomHandler room = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
            ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
        if (room != null) room.SetRoomActive(true);
    }

    // 当前那一条需求：照 `BlacksmithDetectItem.DoCheck` 自己的语义（跳过 `flagToSet` 已经设上的，
    // 剩下第一条就是她这次要的东西）。
    private static object ProgressionCurrentDesire(List<object> desires)
    {
        GameStatsManager stats = GameStatsManager.Instance;
        for (int i = 0; i < desires.Count; i++)
        {
            object raw = ProgObject(desires[i], "flagToSet");
            if (raw == null) continue;
            if (!stats.GetFlag((GungeonFlags)raw)) return desires[i];
        }
        return desires.Count == 0 ? null : desires[desires.Count - 1];
    }

    // 把那一条需求的材料备齐：具体物品走原生 `Pickup`，币/钥匙/HC 走原生字段与统计入口，
    // 数量按她自己的 `amount`（原生 `TakeBlacksmithPickup` 就是按这个数量扣的）。
    private void ProgressionSatisfyDesire(PlayerController player, object desire)
    {
        if (desire == null) return;
        string type = Convert.ToString(ProgObject(desire, "type"), CultureInfo.InvariantCulture);
        int amount = Convert.ToInt32(ProgObject(desire, "amount"), CultureInfo.InvariantCulture);
        if (type == "SPECIFIC_ITEM")
            ProgressionGivePickup(player, Convert.ToInt32(ProgObject(desire, "specificItemId"), CultureInfo.InvariantCulture));
        else if (type == "CURRENCY")
            player.carriedConsumables.Currency = Math.Max(player.carriedConsumables.Currency, amount + 10);
        else if (type == "KEYS")
            player.carriedConsumables.KeyBullets = Math.Max(player.carriedConsumables.KeyBullets, amount + 1);
        else if (type == "META_CURRENCY")
        {
            GameStatsManager stats = GameStatsManager.Instance;
            float current = stats.GetPlayerStatValue(TrackedStats.META_CURRENCY);
            if (current < amount) stats.RegisterStatChange(TrackedStats.META_CURRENCY, amount + 1f - current);
        }
    }

    // 铁匠那台 FSM 上的四件部件（`desires[].specificItemId`）里挑一件**本端已经拿在手上**的：
    // B 手里那件是上一阶段走原生交互从世界里捡来的；其余三端由夹具用原生 `Pickup` 补上同一件，
    // 于是四端的交付都是同一条原生对话链（`BlacksmithDetectItem` → `TakeBlacksmithPickup`）。
    private IEnumerator RunProgressionBlacksmithPhase(int partId, string partName)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        GameStatsManager stats = GameStatsManager.Instance;
        byte slot = Field<byte>("mySlot");
        object smithFsm;
        string smithWhere;
        TalkDoerLite smith = ProgressionFindBlacksmith(out smithFsm, out smithWhere);
        ProgLine("smith: npcs=" + ProgressionNpcDigest());
        ProgLine("smith: fsms=" + ProgressionFsmInventory());
        ProgLine("smith: blacksmith=" + (smith == null ? "none" : smith.name + " active="
                + smith.gameObject.activeInHierarchy + " preventCoop=" + smith.PreventCoopInteraction
                + " interactable=" + smith.IsInteractable + " pos=" + smith.transform.position)
            + " fsm=" + smithWhere + " level=" + ProgressionLoadedLevelName());
        if (smith != null)
        {
            player.ClearInputOverride("etgm-four-test");
            Vector2 target = smith.specRigidbody != null
                ? smith.specRigidbody.UnitCenter + new Vector2(0.9f, 0f) : (Vector2)smith.transform.position;
            player.WarpToPoint(target, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            ProgressionWakeNpcRoom(smith);
            yield return YieldUnscaled(0.8f);
            if (smithFsm == null)
            {
                smith = ProgressionFindBlacksmith(out smithFsm, out smithWhere);
                ProgLine("smith: after wake active=" + (smith == null ? "-" : smith.gameObject.activeInHierarchy.ToString())
                    + " interactable=" + (smith == null ? "-" : smith.IsInteractable.ToString())
                    + " fsm=" + smithWhere + " level=" + ProgressionLoadedLevelName());
            }
        }
        // 铁匠 FSM 的**完整审计**（需求 + 非需求类动作名）：奖励（`Bullet`）那半边不在 C# 里，
        // 只有把 FSM 的动作名记下来才能回答"奖励发放走的是哪条通道"，不必再猜。
        ProgLine("smith: audit=" + (smithFsm == null ? "-" : ProgressionDescribeFsm(smithFsm)));
        List<object> desires = smithFsm == null ? new List<object>() : ProgressionBlacksmithDesires(smithFsm);
        StringBuilder want = new StringBuilder();
        for (int i = 0; i < desires.Count; i++)
        {
            if (i > 0) want.Append('|');
            want.Append(ProgressionDesireText(desires[i]));
        }

        bool holdsPart = ProgressionPlayerHas(player, partId);
        ProgressionZeroConsumables(player);
        object desire = ProgressionCurrentDesire(desires);
        string desireNow = ProgressionDesireText(desire);
        ProgressionSatisfyDesire(player, desire);
        // 手里那件部件（B 是上一阶段原生捡来的）留着：四端的断言照着它，交付链用的是她当前要的那一件。
        ProgressionGivePickup(player, partId);
        bool holdsBeforeTalk = ProgressionPlayerHas(player, partId);
        string materialsBefore = ProgressionMaterialText(player);
        string beforeFlags = ProgressionBlacksmithElementText();
        long detectBefore = progressionSmithDetect;
        long takeBefore = progressionSmithTake;
        long takeOkBefore = progressionSmithTakeOk;
        int attempts = 0;
        bool delivered = false;
        if (smith != null)
        {
            BraveInput input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
            if (input != null && input.ActiveActions != null)
                progressionInteractControl = input.ActiveActions.InteractAction as OneAxisInputControl;
            player.ClearInputOverride("etgm-four-test");
            int before = smith.NumTimesSpokenTo;
            // 收工条件：原生"拿走"真的从本端玩家身上拿走了东西，**并且**她那条需求的标志真的翻了。
            // 两条缺一不可 —— 前一版只看标志翻，于是把"她什么都没拿"也算成了交付。
            yield return ProgressionConverse(smith, player, 45f, "smith(" + smith.name + ")",
                delegate { return progressionSmithTakeOk > takeOkBefore && ProgressionBlacksmithElementText() != beforeFlags; });
            attempts = smith.NumTimesSpokenTo - before;
            delivered = progressionSmithTakeOk > takeOkBefore && ProgressionBlacksmithElementText() != beforeFlags;
            ProgLine("smith: " + role + " spoken " + before + "->" + smith.NumTimesSpokenTo
                + " desire=" + desireNow + " nativeDetect=" + (progressionSmithDetect - detectBefore)
                + " nativeTake=" + (progressionSmithTake - takeBefore) + " nativeTakeOk="
                + (progressionSmithTakeOk - takeOkBefore) + " delivered=" + delivered + " materials "
                + materialsBefore + " -> " + ProgressionMaterialText(player) + " holds="
                + ProgressionPlayerHas(player, partId) + " " + ProgressionBlacksmithDigest());
        }
        yield return ProgCapture("progression-smith");
        yield return ProgBarrier("progression-smith-done", 90f);

        string afterFlags = ProgressionBlacksmithElementText();
        List<string> rows = new List<string>();
        rows.Add(role + "\t" + slot + "\t" + ProgCell(ProgressionLoadedLevelName()) + "\t" + ProgFlag(smith != null)
            + "\t" + ProgCell(smithWhere) + "\t" + ProgCell(smith == null ? "-" : smith.name)
            + "\t" + desires.Count + "\t" + ProgCell(want.Length == 0 ? "-" : want.ToString())
            + "\t" + partId.ToString(CultureInfo.InvariantCulture) + "\t" + ProgCell(partName)
            + "\t" + ProgFlag(holdsPart) + "\t" + ProgFlag(holdsBeforeTalk) + "\t" + attempts
            + "\t" + ProgFlag(delivered) + "\t" + ProgCell(beforeFlags) + "\t" + ProgCell(afterFlags)
            + "\t" + ProgFlag(player.IsPrimaryPlayer) + "\t" + GameManager.Instance.AllPlayers.Length
            + "\t" + ProgCell(desireNow) + "\t" + (progressionSmithDetect - detectBefore)
            + "\t" + (progressionSmithTake - takeBefore) + "\t" + (progressionSmithTakeOk - takeOkBefore)
            + "\t" + ProgCell(materialsBefore) + "\t" + ProgCell(ProgressionMaterialText(player)));
        ProgTsv("progression-smith", "role\tslot\tscene\tsmithFound\tsmithWhere\tsmithName\tdesires"
            + "\tdesireList\tpartId\tpartName\theldPartBefore\theldPartAtTalk\tinteractAttempts\tdelivered"
            + "\tbeforeFlags\tafterFlags\tisPrimary\tallPlayers\tcurrentDesire\tnativeDetect\tnativeTake"
            + "\tnativeTakeOk\tmaterialsBefore\tmaterialsAfter", rows);
        Mark("progression-smith-written");
        yield return ProgWait("all four smith writes", delegate { return AllMarked("progression-smith-written"); }, 90f);
    }

    private static string ProgressionBlacksmithElementText()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        List<GungeonFlags> flags = ProgressionBlacksmithElementFlags();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < flags.Count; i++) text.Append(stats.GetFlag(flags[i]) ? '1' : '0');
        text.Append(stats.GetFlag(GungeonFlags.BLACKSMITH_BULLET_COMPLETE) ? '1' : '0');
        return text.ToString();
    }

    // ------------------------------------------------------------------
    // 阶段 3.5（P5-16a 的正确现场）：第 1 层层末电梯 -> **原生下潜** -> 第 2 层（GUNGEON）到达厅
    //
    // F.134 那四次尝试失败的结构性原因（F.135 查清）：`ElevatorArrivalController.ConfigureOnPlacement`
    // 的分支表里，试过的三个现场分别是"无 case（大厅）"、"无 case（第 1 层 CASTLEGEON）"、
    // "前置 `UNLOCK3_COMPLETE` 未满足（Forge）"；**唯一会出牌的格子是第 2 层 GUNGEON 且
    // `!UNLOCK1_COMPLETE`**，而夹具从来没有载入过第 2 层。这一段就是补上那块：四端一起坐第 1 层的
    // 层末电梯**原生下潜**（vanilla 规则：全队到齐才发车）到第 2 层到达厅，在那里只读盘点那面牌子
    // （在不在、身上有没有 `TalkDoerLite` + `SherpaDetectItem/PrepareTakeSherpaPickup/TakeSherpaPickup`），
    // 再由**非主机端 B** 走原生对话把材料交出去。
    // ------------------------------------------------------------------
    private bool progSignDescended;
    private int progSignControllers;
    private bool progSignPresent;
    private string progSignName = "-";
    private bool progSignTalkDoer;
    private string progSignActions = "-";
    private string progSignDemand = "-";
    private string progSignFloor = "-";
    private string progSignTileset = "-";
    private bool progSignAttempted;
    private string progSignFlag = "-";
    private string progSignBefore = "-";
    private string progSignAfter = "-";
    private string progSignElementsBefore = "-";
    private string progSignElementsAfter = "-";
    private float progSignTotalBefore;
    private float progSignTotalAfter;

    // 产品自己的"这一层已经就位"握手（`EtgMultiplayerFloors.TickExplicitFloor` 用同一条判据清
    // `hostFloorLoading`）。**夹具的输入锁必须在它之后再加**：`NativeFloorReady` 里的一项是
    // `NativePlayerInputReady`（要求 `CurrentInputState == AllInput`），而 `SetInputOverride` 会让它
    // 恒为假 ⇒ 握手永远不完成，主机随后的换层会被 `LoadCustomLevelHook`
    // （`if (plugin.hostFloorLoading) return false;`）**直接吞掉**。
    // 实测 20260920-163920-950：夹具的 `LoadCustomLevel("tt_castle")` 正好比
    // `Host world ready: 4 tt5` 早一帧 ⇒ 那次换层被吞，队伍在第 2 层多待了 240s，
    // 保存阶段于是在第 2 层上跑（mid 存档 level=MINEGEON）。
    private bool ProgressionWorldHandshake()
    {
        if (role == "A") return !Field<bool>("hostFloorLoading");
        return Field<float>("followLoadTimer") < 0f && !Field<bool>("pendingStartSeen");
    }

    private IEnumerator ProgressionHandshake(string stage, float seconds)
    {
        yield return ProgWait(stage + " (product floor handshake)",
            delegate { return ProgressionWorldHandshake(); }, seconds);
        ProgLine("handshake: " + stage + " ready=" + ProgressionWorldHandshake()
            + " hostLoading=" + Field<bool>("hostFloorLoading")
            + " followTimer=" + Field<float>("followLoadTimer")
            + " pendingStart=" + Field<bool>("pendingStartSeen")
            + " myFloor=" + Field<int>("myFloor") + " hostFloor=" + Field<int>("hostFloorCounter"));
    }

    // "到达第 2 层"（世界已经换完、可以读现场）：tileset `GUNGEON` 只属于第 2 层，而**层名不能当判据**
    // —— 实测这一版的第 2 层场景名是 `tt5`（`PROGRESSION sign: ConfigureOnPlacement … level=tt5
    // tileset=GUNGEON`），照 `tt_gungeon` 等会白等一整个窗口。也**不**用 mod 的 generation 计数：
    // 这一跑里队伍已经经过好几段夹具发起的换层（Castle/Forge/Castle）。
    private bool ProgressionSignArrived()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.Dungeon == null
            || gm.Dungeon.data == null || gm.PrimaryPlayer == null) return false;
        return ProgressionTilesetName() == "GUNGEON";
    }

    // 再加一层"本端玩家也到位了"（原生"电梯到达"序列会短暂接管输入）：与既有 `ProgressionSceneReady`
    // 同源，只是把层名判据换成 tileset。
    private bool ProgressionSignFloorReady()
    {
        if (!ProgressionSignArrived()) return false;
        GameManager gm = GameManager.Instance;
        PlayerController player = gm.PrimaryPlayer;
        if (player.specRigidbody == null) return false;
        if (player.IsFalling || player.IsInputOverridden
            || player.CurrentRoom == null || !gm.Dungeon.data.rooms.Contains(player.CurrentRoom)) return false;
        if (role != "A" && (Field<float>("followLoadTimer") >= 0f || Field<bool>("pendingStartSeen"))) return false;
        return true;
    }

    private IEnumerator RunProgressionElevatorSignPhase()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        GameStatsManager stats = GameStatsManager.Instance;
        // (1) 放置前的前置：牌子要的是"**还没解锁第一档捷径**"（`ConfigureOnPlacement:78-110` 的
        //     `GUNGEON` 格 + `PrepareTakeSherpaPickup.IsOnSherpaMoneyStep` 的 `ELEMENT1 && !ELEMENT2`），
        //     同时 Sherpa 已经愿意收材料。这就是 F.134 那轮的反面：那一轮清空的是"解锁"，
        //     而这里**保留 `!UNLOCK1_COMPLETE`**、只把 `READY_FOR_UNLOCKS` 立起来。
        stats.SetFlag(GungeonFlags.SHERPA_READY_FOR_UNLOCKS, true);
        stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE, false);
        stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_ELEMENT1, false);
        stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_ELEMENT2, false);
        stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_ELEMENT3, false);
        stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_ELEMENT4, false);
        ProgLine("sign: 前置 " + ProgressionLoadedLevelName() + " " + ProgressionSignBranchText()
            + " elements=" + ProgressionSherpaElementText());
        Mark("progression-sign-prereq");
        yield return ProgWait("all four sign prerequisites", delegate { return AllMarked("progression-sign-prereq"); }, 60f);

        // (2) 上第 1 层的层末电梯：四端到齐才发车（与 routes/txn 夹具同一条原生路）
        ElevatorDepartureController elevator = ProgressionFindElevator();
        bool boarded = elevator != null && elevator.spawnTransform != null;
        ProgLine("sign: departure elevator=" + (elevator == null ? "none" : elevator.name) + " boarded=" + boarded
            + " level=" + ProgressionLoadedLevelName());
        byte slot = Field<byte>("mySlot");
        if (boarded)
        {
            Vector2 platform = elevator.spawnTransform.position;
            // 层末电梯房可能还没被唤醒（队伍是被送到入口房的）：照产品自己的入口把它连同层级唤醒
            // （与保存阶段用的是同一对原生入口），否则电梯的 trigger/Update 都不在这个房间里跑。
            DungeonData data = GameManager.Instance.Dungeon.data;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(platform.x), Mathf.FloorToInt(platform.y));
            RoomHandler room = data.CheckInBoundsAndValid(cell.x, cell.y) ? data.GetAbsoluteRoomFromPosition(cell) : null;
            bool woke = room != null && room.SetRoomActive(true);
            Transform node = elevator.transform;
            while (node != null && !node.gameObject.activeSelf)
            {
                node.gameObject.SetActive(true);
                node = node.parent;
            }
            ProgLine("sign: elevator room=" + (room == null ? "none" : room.GetRoomName()) + " woke=" + woke
                + " active=" + elevator.gameObject.activeInHierarchy);
            player.ClearInputOverride("etgm-four-test");
            player.WarpToPoint(platform + new Vector2((slot % 2) * 0.8f - 0.4f, (slot / 2) * 0.6f - 0.3f), false, true);
            player.specRigidbody.Velocity = Vector2.zero;
        }
        Mark("progression-sign-boarded");
        yield return ProgWait("all four boarded the departure elevator",
            delegate { return AllMarked("progression-sign-boarded"); }, 60f);
        // 到达判据用**tileset**（见 `ProgressionSignArrived`）：层名/世界计数在这一跑里都不成立。
        yield return ProgWait("the native descent into the second floor arrival hall",
            delegate { return ProgressionSignArrived(); }, 180f);
        progSignDescended = ProgressionSignArrived();
        player = GameManager.Instance.PrimaryPlayer;
        yield return ProgWait("the arrival sequence hands the party back its input",
            delegate { return ProgressionSignFloorReady(); }, 60f);
        // 输入锁加之前先等产品自己的握手（否则握手永远不完成、主机下一次换层会被吞，见上面的注释）。
        yield return ProgressionHandshake("progression-sign-arrival", 90f);
        if (player != null) player.SetInputOverride("etgm-four-test");
        yield return YieldUnscaled(1.5f);
        progSignFloor = ProgressionLoadedLevelName();
        progSignTileset = ProgressionTilesetName();
        ProgLine("sign: descent=" + progSignDescended + " floor=" + progSignFloor + " tileset=" + progSignTileset
            + " " + ProgressionSignBranchText() + " placements=" + progSignPlacements
            + " placementInputs=" + progSignPlacementText);

        // (3) 只读盘点：到达厅在不在、牌子在不在、牌子身上有没有那一族动作
        ElevatorArrivalController[] arrivals = Resources.FindObjectsOfTypeAll<ElevatorArrivalController>();
        StringBuilder arrivalText = new StringBuilder();
        progSignControllers = 0;
        int signs = 0;
        for (int i = 0; i < arrivals.Length; i++)
        {
            ElevatorArrivalController arrival = arrivals[i];
            if (arrival == null || !arrival.gameObject.scene.IsValid()) continue;
            progSignControllers++;
            int here = ProgressionSignCount(arrival.gameObject.scene);
            if (here > signs) signs = here;
            if (arrivalText.Length > 0) arrivalText.Append('|');
            arrivalText.Append(arrival.name).Append('@').Append(arrival.transform.position).Append(":signs=").Append(here);
        }
        if (player != null)
        {
            int here = ProgressionSignCount(player.gameObject.scene);
            if (here > signs) signs = here;
        }
        progSignPresent = signs > 0;
        ProgLine("sign: arrivalControllers=" + progSignControllers + " ["
            + (arrivalText.Length == 0 ? "-" : arrivalText.ToString()) + "] signs=" + signs);
        ProgLine("sign: fsms=" + ProgressionFsmInventory());
        ProgLine("sign: roster=" + ProgressionAllFsmInventory(60));
        ProgLine("sign: npcs=" + ProgressionNpcDigest());
        object hostedFsm;
        string hostedWhere;
        TalkDoerLite materialNpc = ProgressionFindMaterialsNpc(out hostedFsm, out hostedWhere);
        TalkDoerLite signNpc = ProgressionFindSignNpc();
        if (signNpc != null && materialNpc == null)
        {
            Array signFsms = ProgressionFsmsOf(signNpc);
            for (int i = 0; signFsms != null && i < signFsms.Length; i++)
                if (ProgressionFsmHasAction(signFsms.GetValue(i), new string[] { "SherpaDetectItem" }))
                { materialNpc = signNpc; hostedFsm = signFsms.GetValue(i); hostedWhere = "sign-name:" + signNpc.name; break; }
        }
        if (signNpc == null && materialNpc != null) signNpc = materialNpc;
        if (signNpc != null) progSignPresent = true;
        progSignName = signNpc != null ? signNpc.name : (materialNpc != null ? materialNpc.name : "-");
        progSignTalkDoer = signNpc != null;
        progSignActions = hostedFsm == null ? "-" : ProgCell(ProgressionAllActionNames(hostedFsm));
        string demandTypes = "none";
        List<int> demandIds = materialNpc == null ? new List<int>() : ProgressionNpcDemandIds(materialNpc, out demandTypes);
        progSignDemand = ProgCell(demandTypes + " ids=" + string.Join(",", demandIds.ConvertAll(
            delegate(int id) { return id.ToString(CultureInfo.InvariantCulture); }).ToArray()));
        if (materialNpc != null)
        {
            ProgLine("sign: host=" + materialNpc.name + " where=" + hostedWhere + " talkDoer=" + progSignTalkDoer
                + " active=" + materialNpc.gameObject.activeInHierarchy + " interactable=" + materialNpc.IsInteractable
                + " pos=" + materialNpc.transform.position);
            ProgLine("sign: hostStates=" + ProgressionFsmStateNames(hostedFsm));
            ProgLine("sign: hostActions=" + progSignActions);
            ProgLine("sign: hostAudit=" + ProgressionDescribeFsm(hostedFsm));
        }
        else ProgLine("sign: 到达厅里没有材料 FSM 宿主（where=" + hostedWhere + "）");
        yield return ProgCapture("progression-sign");

        // 四端"交出去之前"的读数（世界/元进度现场一致性的那一半）
        progSignElementsBefore = ProgressionSherpaElementText();
        progSignBefore = ProgressionMaterialText(player);
        progSignTotalBefore = ProgressionMaterialTotal(player);
        Mark("progression-sign-attempt-before");
        yield return ProgWait("all four sign pre-attempt readings",
            delegate { return AllMarked("progression-sign-attempt-before"); }, 90f);
        // 慢一点的端可能到这会儿才把到达厅组装完（`ConfigureOnPlacement` 在关卡组装时跑）：动手之前
        // **只读**再确认一次——`signPresent` 取两次读数的并集，名字与动作以第一次的盘点为准。
        if (!progSignPresent && player != null
            && (ProgressionSignCount(player.gameObject.scene) > 0 || ProgressionFindSignNpc() != null))
        {
            progSignPresent = true;
            ProgLine("sign: 迟到读数 present=1（第一次盘点时这台还没组装完）");
        }

        // (4) 非主机端 B 在到达厅里把材料交出去：注入的只是"按下交互键"这一路输入
        //     （与矿车夹具注入摇杆同源），收材料那三步是 vanilla 的 `Detect -> Prepare -> Take`。
        if (role == "B" && materialNpc != null)
        {
            progSignAttempted = true;
            // 这一段要的是**在这个现场**交出去的那份证据 ⇒ 把"已经交过一次"的判定退回未发生
            // （`ProgressionTryMaterials` 的成功一次优先占位；大厅那几次从没成功过，退回去只影响这一段的读数）。
            progMaterialSubmitted = false;
            BraveInput input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
            if (input != null && input.ActiveActions != null)
                progressionInteractControl = input.ActiveActions.InteractAction as OneAxisInputControl;
            player.ClearInputOverride("etgm-four-test");
            Vector2 stand = ProgressionStandingSpot((Vector2)materialNpc.transform.position + new Vector2(0.9f, 0f));
            player.WarpToPoint(stand, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            ProgLine("sign: B 站到 " + stand + "（牌子在 " + materialNpc.transform.position + "）");
            yield return YieldUnscaled(0.5f);
            yield return ProgressionTryMaterials("arrival-room", materialNpc, hostedFsm, player, 45f, false);
            if (!progMaterialSubmitted)
                yield return ProgressionTryMaterials("arrival-room-reset", materialNpc, hostedFsm, player, 45f, true);
            progSignFlag = progMaterialLastFlag;
            // "交出去之前"只取那一次尝试自己量到的读数（它是在**备料之后**取的，否则夹具发的那批材料
            // 会把"东西离开本端玩家"的读数盖掉）。
            if (progMaterialAttempted)
            {
                progSignBefore = progMaterialBefore;
                progSignElementsBefore = progMaterialElementsBefore;
                progSignTotalBefore = progMaterialTotalBefore;
            }
        }
        yield return ProgBarrier("progression-sign-attempt", 180f);
        // 四端"交出去之后"的读数（同一道屏障之后各端自己量）：只有动手那一端（B）允许有变化。
        progSignAfter = ProgressionMaterialText(player);
        progSignElementsAfter = ProgressionSherpaElementText();
        progSignTotalAfter = ProgressionMaterialTotal(player);
        ProgLine("sign: done descended=" + progSignDescended + " present=" + progSignPresent + " name=" + progSignName
            + " actions=" + progSignActions + " attempt=" + progSignAttempted + " submitted=" + progMaterialSubmitted
            + " flag=" + progSignFlag + " nativeDetect=" + progressionSherpaDetect + " nativeTake="
            + progressionSherpaTake + " nativeTakeOk=" + progressionSherpaTakeOk + " materials "
            + progSignBefore + " -> " + progSignAfter + " elements " + progSignElementsBefore + " -> "
            + progSignElementsAfter + " total " + ProgFloat(progSignTotalBefore) + " -> "
            + ProgFloat(progSignTotalAfter));
        ProgressionWriteTailorTsv();
        Mark("progression-tailor-written");
        yield return ProgWait("all four sign writes", delegate { return AllMarked("progression-tailor-written"); }, 60f);
    }

    // ------------------------------------------------------------------
    // 阶段 4（本层层末电梯房）：保存按钮 + 元进度各机独立
    // ------------------------------------------------------------------
    private static ElevatorDepartureController ProgressionFindElevator()
    {
        ElevatorDepartureController[] placed = Resources.FindObjectsOfTypeAll<ElevatorDepartureController>();
        for (int i = 0; i < placed.Length; i++)
        {
            ElevatorDepartureController controller = placed[i];
            if (controller == null || !controller.gameObject.scene.IsValid() || controller.spawnTransform == null) continue;
            return controller;
        }
        return null;
    }

    // 平台外 3~6.5 格的**地板**格（产品自己的 cell 数据）：既能让电梯到位（8 格内），
    // 又落在产品 exit gate 的 2.5 半径之外（免得被它顺手送下一层）。
    private static List<Vector2> ProgressionPlatformSpots(Vector2 platform, int count)
    {
        List<Vector2> spots = new List<Vector2>();
        DungeonData data = GameManager.Instance.Dungeon.data;
        for (int x = -9; x <= 9; x++)
            for (int y = -9; y <= 9; y++)
            {
                int cx = Mathf.FloorToInt(platform.x) + x;
                int cy = Mathf.FloorToInt(platform.y) + y;
                if (!data.CheckInBoundsAndValid(cx, cy)) continue;
                if (data[cx, cy].type != CellType.FLOOR) continue;
                Vector2 center = new Vector2(cx + 0.5f, cy + 0.5f);
                float distance = (center - platform).magnitude;
                if (distance < 3f || distance > 6.5f) continue;
                spots.Add(center);
            }
        spots.Sort(delegate(Vector2 a, Vector2 b)
        {
            return (a - platform).sqrMagnitude.CompareTo((b - platform).sqrMagnitude);
        });
        List<Vector2> chosen = new List<Vector2>();
        for (int i = 0; i < spots.Count && chosen.Count < count; i++)
        {
            bool separated = true;
            for (int j = 0; j < chosen.Count; j++)
                if ((chosen[j] - spots[i]).sqrMagnitude < 4f) separated = false;
            if (separated) chosen.Add(spots[i]);
        }
        while (chosen.Count < count && spots.Count > 0) chosen.Add(spots[0]);
        return chosen;
    }

    private static int ProgressionTribool(FieldInfo field, object instance)
    {
        if (field == null) return -1;
        object value = field.GetValue(instance);
        if (value == null) return -1;
        return ((Tribool)value).value;
    }

    private IEnumerator RunProgressionSavePhase()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        GameStatsManager stats = GameStatsManager.Instance;
        byte slot = Field<byte>("mySlot");
        int marker = 10 * (slot + 1);
        ElevatorDepartureController elevator = ProgressionFindElevator();
        ProgLine("save: elevator=" + (elevator == null ? "none" : elevator.name + " active="
            + elevator.gameObject.activeInHierarchy));
        if (elevator == null)
        {
            List<string> empty = new List<string>();
            empty.Add(role + "\t" + slot + "\t0\t" + marker + "\t0\t0\t0\t-\t-\t-\t-\t-\t-\t-\t-");
            ProgTsv("progression-save", "role\tslot\televatorFound\tmarker\tsaveInvoked\tmidSaveExists"
                + "\tgameSaveExists\tmidLevelSaved\tmidCurrency\tsavedHc\tsavedHostFlag\trestoredLevel\tliveHc"
                + "\tliveFlag\treenterRoute", empty);
            Mark("progression-save-written");
            yield break;
        }
        Vector2 platform = elevator.spawnTransform != null
            ? (Vector2)elevator.spawnTransform.position : (Vector2)elevator.transform.position;
        // 唤醒房间（原生入口，与产品 `EtgMultiplayerExits.WakeElevatorRoom` 同一套）
        DungeonData data = GameManager.Instance.Dungeon.data;
        IntVector2 cell = new IntVector2(Mathf.FloorToInt(platform.x), Mathf.FloorToInt(platform.y));
        RoomHandler room = data.CheckInBoundsAndValid(cell.x, cell.y) ? data.GetAbsoluteRoomFromPosition(cell) : null;
        bool woke = false;
        if (room != null) woke = room.SetRoomActive(true);
        Transform node = elevator.transform;
        while (node != null && !node.gameObject.activeSelf)
        {
            node.gameObject.SetActive(true);
            node = node.parent;
        }
        ProgLine("save: room=" + (room == null ? "none" : room.GetRoomName()) + " woke=" + woke
            + " platform=" + platform + " active=" + elevator.gameObject.activeInHierarchy);

        // 四端各自站到平台外的地板格
        List<Vector2> spots = ProgressionPlatformSpots(platform, 4);
        Vector2 mine = spots.Count > slot ? spots[slot] : platform + new Vector2(4f, 0f);
        player.ClearInputOverride("etgm-four-test");
        player.WarpToPoint(mine, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        yield return ProgBarrier("progression-elevator-positioned", 60f);
        yield return YieldUnscaled(1.5f);
        FieldInfo arrivedField = typeof(ElevatorDepartureController).GetField("m_isArrived", ProgInstance);
        FieldInfo cryoField = typeof(ElevatorDepartureController).GetField("m_isCryoArrived", ProgInstance);
        FieldInfo cryoAnimatorField = typeof(ElevatorDepartureController).GetField("m_activeCryoElevatorAnimator", ProgInstance);
        ProgLine("save: arrived=" + ProgressionTribool(arrivedField, elevator) + " cryo="
            + ProgressionTribool(cryoField, elevator) + " distance="
            + ((Vector2)player.transform.position - platform).magnitude);
        yield return ProgCapture("progression-elevator");

        // ---- P5-16a 的第二处尝试：层末电梯房 ------------------------------------------
        // 大厅那位 NPC 的 FSM 没有交材料那一族动作（`tailor: sherpaFsm0 states=...` 的 dump 就是证据）。
        // 交材料那台 FSM 若存在，最可能在这一间房（`ElevatorArrivalController` 只在"该建的捷径还没建"时
        // 往这间房里加东西）。先把这间房里带那一族动作的 FSM 全点名（"在不在"一行就有答案），
        // 再让非主机端 B 在这间房里试一次；结论并回同一份 tailor tsv。
        ProgLine("material: elevatorRoom fsms=" + ProgressionFsmInventory());
        ProgLine("material: elevatorRoom npcs=" + ProgressionNpcDigest());
        object mFsm;
        string mWhere;
        TalkDoerLite mNpc = ProgressionFindMaterialsNpc(out mFsm, out mWhere);
        ProgLine("material: elevatorRoom npc=" + (mNpc == null ? "none" : mNpc.name) + " fsmFound="
            + (mFsm != null) + " where=" + mWhere + " level=" + ProgressionLoadedLevelName());
        if (role == "B" && mNpc != null)
        {
            Vector2 mTarget = mNpc.specRigidbody != null
                ? mNpc.specRigidbody.UnitCenter + new Vector2(0.9f, 0f) : (Vector2)mNpc.transform.position;
            player.WarpToPoint(mTarget, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            yield return YieldUnscaled(0.5f);
            yield return ProgressionTryMaterials("elevator-room", mNpc, mFsm, player, 45f, false);
            player.WarpToPoint(mine, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            yield return YieldUnscaled(0.4f);
        }
        yield return ProgBarrier("progression-material-attempt", 90f);
        ProgressionWriteTailorTsv();

        // 本端自己的元进度标记（原生 API）：HC 各机不同，只有主机持有捷径解锁
        stats.ClearStatValueGlobal(TrackedStats.META_CURRENCY);
        stats.RegisterStatChange(TrackedStats.META_CURRENCY, marker);
        if (role == "A") stats.SetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE, true);
        float hcBefore = stats.GetPlayerStatValue(TrackedStats.META_CURRENCY);
        float carriedCurrency = player.carriedConsumables.Currency;
        ProgLine("save: marker hc=" + hcBefore + " carried=" + carriedCurrency + " inSession=" + stats.IsInSession
            + " hostFlag=" + stats.GetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE) + " on " + role);

        // 保存按钮：墙上 `CryoElevatorButton` 的原生回调 ⇒ 进 cryo 电梯 ⇒ DoMidgameSave + 回选人界面
        bool saveInvoked = false;
        if (ProgressionTribool(arrivedField, elevator) == 1)
        {
            try
            {
                // 与 mid-game 保存同一条原生语义：把本局统计并入存档统计，再写盘
                stats.MoveSessionStatsToSavedSessionStats();
                elevator.SwitchToCryoElevator();   // = `TalkDoerLite.OnGenericFSMActionA` 挂上去的那个原生回调
                ProgLine("save: cryo elevator summoned");
            }
            catch (Exception error) { ProgLine("save: SwitchToCryoElevator 异常 " + error.Message); }
        }
        yield return ProgWait("the save button takes the party out", delegate
        {
            if (!saveInvoked && ProgressionTribool(cryoField, elevator) == 1 && cryoAnimatorField != null
                && cryoAnimatorField.GetValue(elevator) != null)
            {
                saveInvoked = true;
                elevator.DoCryoDeparture(false);   // 玩家踏进 cryo 电梯：产品在这里 DoMidgameSave + 退出
                ProgLine("save: DoCryoDeparture(false) invoked");
            }
            return saveInvoked && (GameManager.Instance.IsFoyer || Foyer.DoMainMenu);
        }, 60f);
        yield return ProgWait("the mid-game save exists on disk", delegate
        {
            return File.Exists(Path.Combine(SaveManager.SavePath, "ActiveA.game"));
        }, 60f);
        yield return YieldUnscaled(1.0f);
        yield return ProgCapture("progression-final");

        // 读回**本端自己的存档**
        string midLevel = "-";
        string midCurrency = "-";
        string savedHc = "-";
        string savedHostFlag = "-";
        MidGameSaveData mid;
        if (SaveManager.Load<MidGameSaveData>(SaveManager.MidGameSave, out mid, true))
        {
            midLevel = mid.levelSaved.ToString();
            midCurrency = mid.playerOneData != null
                ? mid.playerOneData.CurrentCurrency.ToString(CultureInfo.InvariantCulture) : "-";
        }
        else ProgLine("save: 读不回 ActiveA.game");
        GameStatsManager saved;
        if (SaveManager.Load<GameStatsManager>(SaveManager.GameSave, out saved, true))
        {
            savedHc = ProgFloat(saved.GetPlayerStatValue(TrackedStats.META_CURRENCY));
            savedHostFlag = ProgFlag(saved.m_flags.Contains(GungeonFlags.SHERPA_UNLOCK1_COMPLETE));
        }
        else ProgLine("save: 读不回 SlotA.save");
        bool midExists = File.Exists(Path.Combine(SaveManager.SavePath, "ActiveA.game"));
        bool gameExists = File.Exists(Path.Combine(SaveManager.SavePath, "SlotA.save"));
        ProgLine("save: disk mid=" + midExists + " game=" + gameExists + " level=" + midLevel
            + " currency=" + midCurrency + " hc=" + savedHc + " hostFlag=" + savedHostFlag);

        // 重进（原生 Continue）。
        //
        // 关键实测（20260920-142622-249）：`DoCryoDeparture` 的返回路在联机会话里**到不了主菜单** ——
        // `LoadCharacterSelect` 会 `LoadNextLevel()`，而产品的 `LoadNextLevelHook` 把它当成一次
        // 团队换层接管了（A 端日志 `Checkpoint barrier started: destination=tt_foyer players=4`），
        // 四端此后 `loading=True` 且再没有场景切换。产品自己给的"回主菜单"入口是暂停菜单的
        // LEAVE MULTIPLAYER（`LeaveMultiplayerToMainMenu`）：复位会话状态后 `GameManager.LoadMainMenu()`
        // ——那是**原生**主菜单；host 离开还会 `MsgLeaveSession` 广播，其余端走 `HandleRemoteLeave` 同样回主菜单。
        string restoredLevel = "-";
        string liveHc = "-";
        bool liveFlag = false;
        string reenterRoute = "none";
        yield return ProgWait("the native main menu comes back (host leave propagates)", delegate
        {
            return ProgressionMainMenuReady();
        }, 25f);
        if (!ProgressionMainMenuReady())
        {
            bool left = ProgressionLeaveSession();
            ProgLine("save: session leave invoked=" + left + " started=" + Field<bool>("sessionStarted")
                + " hosting=" + Field<bool>("hosting"));
        }
        yield return ProgWait("the native main menu comes back", delegate { return ProgressionMainMenuReady(); }, 90f);
        yield return ProgWait("the main menu accepts Continue", delegate { return ProgressionContinueReady(); }, 45f);
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        if (menu == null) ProgLine("save: 现场没有 MainMenuFoyerController（" + DescribeWorld() + "）");
        else if (!Foyer.DoMainMenu) ProgLine("save: 不在主菜单（Foyer.DoMainMenu=false，" + DescribeWorld() + "）");
        else
        {
            MethodInfo continueMethod = typeof(MainMenuFoyerController).GetMethod("OnContinueGameSelected", ProgInstance);
            MidGameSaveData probe;
            if (continueMethod == null) ProgLine("save: OnContinueGameSelected 不存在");
            else if (!GameManager.VerifyAndLoadMidgameSave(out probe))
                ProgLine("save: 中局存档校验失败（" + DescribeWorld() + "）");
            else
            {
                continueMethod.Invoke(menu, new object[] { null, null });
                reenterRoute = "continue";
                ProgLine("save: native Continue invoked");
                yield return ProgWait("the continued run comes back",
                    delegate { return ProgressionContinuedReady(); }, 120f);
                if (!ProgressionContinuedReady())
                {
                    // 菜单那层外壳（淡入 / 立体布景的守卫）没放行时，退回**同一段原生调用序列**本身
                    // ——就是 `OnContinueGameSelected` 方法体里那几句，逐句照搬，并把这一事实写进 tsv，
                    // 免得把"菜单守卫没放行"当成"存档恢复失败"。
                    ProgLine("save: 原生 Continue 的守卫没放行，改走同一段原生调用序列");
                    ProgressionReenterChain(probe);
                    reenterRoute = "native-chain";
                    yield return ProgWait("the continued run comes back (native chain)",
                        delegate { return ProgressionContinuedReady(); }, 120f);
                }
            }
        }
        GameManager gm2 = GameManager.Instance;
        if (ProgressionContinuedReady())
        {
            restoredLevel = gm2.Dungeon != null ? gm2.Dungeon.tileIndices.tilesetId.ToString() : "-";
            liveHc = ProgFloat(GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.META_CURRENCY));
            liveFlag = GameStatsManager.Instance.GetFlag(GungeonFlags.SHERPA_UNLOCK1_COMPLETE);
        }
        ProgLine("save: re-entered route=" + reenterRoute + " level=" + restoredLevel + " hc=" + liveHc
            + " flag=" + liveFlag);
        List<string> rows = new List<string>();
        rows.Add(role + "\t" + slot + "\t1\t" + marker + "\t" + ProgFlag(saveInvoked) + "\t" + ProgFlag(midExists)
            + "\t" + ProgFlag(gameExists) + "\t" + midLevel + "\t" + midCurrency + "\t" + savedHc + "\t"
            + savedHostFlag + "\t" + restoredLevel + "\t" + liveHc + "\t" + ProgFlag(liveFlag)
            + "\t" + ProgCell(reenterRoute));
        ProgTsv("progression-save", "role\tslot\televatorFound\tmarker\tsaveInvoked\tmidSaveExists\tgameSaveExists"
            + "\tmidLevelSaved\tmidCurrency\tsavedHc\tsavedHostFlag\trestoredLevel\tliveHc\tliveFlag"
            + "\treenterRoute", rows);
        Mark("progression-save-written");
        yield return ProgWait("all four save writes", delegate { return AllMarked("progression-save-written"); }, 60f);
    }

    private static bool ProgressionMainMenuReady()
    {
        if (!GameManager.HasInstance) return false;
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        return menu != null && Foyer.DoMainMenu && !GameManager.Instance.IsLoadingLevel;
    }

    // 主菜单真的准备好了接 Continue：菜单在、没在淡出、立体布景已揭开（`IsRevealed(doReveal: true)`
    // 会把 `m_rushed` 打开，所以反复问就是在催它快揭）。
    private static bool ProgressionContinueReady()
    {
        if (!ProgressionMainMenuReady()) return false;
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        FieldInfo faded = typeof(MainMenuFoyerController).GetField("m_faded", ProgInstance);
        if (faded != null && (bool)faded.GetValue(menu)) return false;
        TitleDioramaController diorama = UnityEngine.Object.FindObjectOfType<TitleDioramaController>();
        return diorama == null || diorama.IsRevealed(true);
    }

    private static bool ProgressionContinuedReady()
    {
        GameManager gm = GameManager.Instance;
        return gm != null && gm.PrimaryPlayer != null && !gm.IsFoyer && !gm.IsLoadingLevel && gm.Dungeon != null;
    }

    // 联机会话的**产品自己**的离开路径（暂停菜单 LEAVE MULTIPLAYER）。会话已经结束就什么都不做。
    private bool ProgressionLeaveSession()
    {
        if (!Field<bool>("sessionStarted") && !Field<bool>("hosting")) return false;
        MethodInfo leave = typeof(EtgMultiplayerPlugin).GetMethod("LeaveMultiplayerToMainMenu", ProgInstance);
        if (leave == null) { ProgLine("save: LeaveMultiplayerToMainMenu 不存在"); return false; }
        leave.Invoke(mod, null);
        return true;
    }

    // `MainMenuFoyerController.OnContinueGameSelected` 的方法体（原样照搬的调用序列）。
    private void ProgressionReenterChain(MidGameSaveData mid)
    {
        GameManager gm = GameManager.Instance;
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        if (menu != null)
        {
            MethodInfo disable = typeof(MainMenuFoyerController).GetMethod("DisableMainMenu", ProgInstance);
            if (disable != null) disable.Invoke(menu, null);
        }
        Dungeon.ShouldAttemptToLoadFromMidgameSave = true;
        if (Pixelator.Instance != null) Pixelator.Instance.FadeToBlack(0.15f, false, 0.05f);
        gm.FlushAudio();
        gm.SetNextLevelIndex(gm.GetTargetLevelIndexFromSavedTileset(mid.levelSaved));
        gm.GeneratePlayersFromMidGameSave(mid);
        gm.IsFoyer = false;
        Foyer.DoIntroSequence = false;
        Foyer.DoMainMenu = false;
        gm.IsSelectingCharacter = false;
        gm.DelayedLoadMidgameSave(0.25f, mid);
    }

    // ------------------------------------------------------------------
    // 主流程
    // ------------------------------------------------------------------
    private IEnumerator RunProgressionScenario()
    {
        yield return WaitFor("main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        ProgressionSeedPrerequisites();
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return WaitFor("character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        string character = Characters[Array.IndexOf(Roles, role)];
        FoyerCharacterSelectFlag selected = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == character && !flag.IsAlternateCostume && flag.CanBeSelected())
            { selected = flag; break; }
        Check(selected != null, "requested base character is selectable: " + character);
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        yield return WaitFor("local player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 15f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
        Mark("selected");
        yield return WaitFor("all four character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("three remote players in foyer", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        yield return ProgCapture("progression-foyer");

        // P5-16a：材料提交 + 捷径按 host 放行（都在大厅里做完，再开局）
        yield return RunProgressionTailorPhase();
        if (failed) yield break;

        // 开局（与 pickups 场景同一条已验证的开局路）
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        if (role == "A")
        {
            GameManager.Instance.InitializeForRunWithSeed(438270);
            Invoke("OnSessionStartPressed");
        }
        yield return WaitFor("floor 1", delegate { return FloorReady(1); }, 90f);
        if (failed) yield break;
        PlayerController localPlayer = GameManager.Instance.PrimaryPlayer;
        localPlayer.SetInputOverride("etgm-four-test");
        byte slot = Field<byte>("mySlot");
        Vector2 spot;
        Check(FindFormationSpot(slot, out spot), "the first-floor party has a valid formation cell");
        if (failed) yield break;
        localPlayer.WarpToPoint(spot, false, true);
        localPlayer.specRigidbody.Velocity = Vector2.zero;
        Mark("entrance-moved");
        yield return WaitFor("all entrance moves", delegate { return AllMarked("entrance-moved"); }, 30f);
        if (failed) yield break;
        yield return YieldUnscaled(0.8f);

        // P5-15a：非主机端拿到一件 Bullet 部件（世界状态四端一致 + 原生交互拾取）
        yield return RunProgressionBulletPartPhase();
        if (failed) yield break;

        // P5-15a 另一半：把队伍送到 Forge，非主机端把部件交给铁匠（她只在 Forge）
        yield return ProgressionEnsureFloor("tt_forge", 240f);
        yield return RunProgressionBlacksmithPhase(progressionPartId, progressionPartName);
        if (failed) yield break;

        // 层末电梯房在 Castle 那一层：把队伍送回去再验保存按钮（`ProgressionEnsureFloor` 幂等）
        yield return ProgressionEnsureFloor("tt_castle", 240f);

        // P5-16a：第 1 层层末电梯**原生下潜**到第 2 层（GUNGEON）到达厅 —— 牌子唯一会出牌的格子
        yield return RunProgressionElevatorSignPhase();
        if (failed) yield break;

        // 保存阶段仍回第 1 层的层末电梯房做（`ProgressionEnsureFloor` 幂等）
        yield return ProgressionEnsureFloor("tt_castle", 240f);

        // P5-17a：层末电梯房的保存按钮 + 元进度各机独立 + 原生 Continue 重进
        yield return RunProgressionSavePhase();
        if (failed) yield break;

        Mark("progression-complete");
        yield return ProgWait("all four progression completions", delegate { return AllMarked("progression-complete"); }, 120f);
    }
}
