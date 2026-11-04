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

public sealed partial class FourPlayerScenario
{
    private bool lifecycleScenario;
    private bool simulatedRescueHeld;
    // 由借用救援路径的场景显式打开（见 `InjectedRescueAction`）。
    private bool rescueInputArmed;
    private bool droppedDownSnapshot;
    private bool droppedDeathReport;
    private bool droppedFinalReady;
    private bool droppedFinalResult;
    private bool droppedFinalAck;
    private int initialLifeGunCount;
    private bool observeMovementReset;
    // 抓帧默认关闭：只有明确要看"四个端各画了什么"的运行才打开，普通运行的命令行与之前一致。
    private bool captureModelFrames;
    // 火类状态探针：只有显式打开的运行才跑（默认命令行与之前完全一致）。
    private bool fireProbe;
    // 死亡矩阵"爆炸"行的探针：同样只在显式打开时跑。
    private bool deathProbe;
    // R12（计划 14.3.4）：最后一波倒地**之前**让一个客户端彻底静音（夹具前缀丢掉它的外发包），
    // 于是那一端的传输在冻结前就过期——冻结表必须在"缺端"的情况下照常冻结，并标成不完整，
    // 而不是把那一端的数字当成 0，也不是一直等它。
    private bool lifecycleMissingEnd;
    // R12（计划 14.3.4 的"未定事务"那一支）：把权威端的命中预算按住（=这一帧的工作量已经花光）
    // 并且不让延后队列落地，于是**真实**的远程命中请求会在冻结前堆积起来。
    private bool lifecycleBacklogBurst;
    private static bool lifecycleHoldBacklog;
    private long lifeBacklogBefore, lifeBacklogAfter;
    private long lifeCutAtFreeze;
    private double lifeFrozenSlot2Damage;
    private uint lifeFrozenChecksum;
    private uint lifeFrozenRevision;
    private Guid lifeFrozenId;
    private static bool lifecycleSilent;
    private uint lifeTickBefore;
    private long lifeCutBefore, lifeCutAfter;
    private uint lifeMembershipBefore;

    // ------------------------------------------------------------------
    // P5-28（用户 2026-09-20 实机复现）：倒地的玩家按 ESC 打开设置页 ⇒ 救援条走完人不复活，
    // 且此后再也救不起来。本档**只在输入层注入**：把本端 `PauseAction.WasPressed` 这一帧的取值
    // 置真，让原生自己走 `GameManager.InvariantUpdate`（`decompiled/GameManager.cs:2694`）
    // → `Pause()`（`:2238`）→ `GameUIRoot.ShowPauseMenu()`；夹具**不调** `Pause()`、**不碰**
    // `panelOpen`（那两次尝试都让 B 端 NRE，见台账 F.105）。`Move.Vector` 的虚拟摇杆与矿车夹具同源，
    // 只用来证明复活后的原生身体真的能走动。
    // ------------------------------------------------------------------
    private bool lifePauseCase;
    // #413 A4：`-etgm-life-pit 1` 时在正常生命周期之后追加一档「真掉坑 → 队友救起」。
    // 默认关闭，既有命令行与基线逐字不变。
    private bool lifePitCase;
    private static bool lifePauseInjectEnabled;
    private OneAxisInputControl lifePauseControl;
    private int lifePauseFrames;
    private int lifePauseFrame = -1;
    private long lifePauseInjected;
    private long lifePauseOpenedFrame = -1L;
    private long lifePauseClosedFrame = -1L;
    private string lifePausePanelFacts = "none";
    private bool lifeRevivedWhileMenuOpen;
    private long lifeReviveFrame = -1L;
    private long lifeRetriesAtMenu = -1L;
    private long lifeRetriesAtRevive = -1L;
    private long lifeRetriesAtSettle = -1L;
    private long lifePendingAtMenu = -1L;
    private long lifePendingAtRevive = -1L;
    private long lifePendingAtSettle = -1L;
    private static bool lifeMoveInjectEnabled;
    private TwoAxisInputControl lifeMoveControl;
    private bool lifeMoveArmed;
    private Vector2 lifeMoveVector;
    private long lifeMoveFrames;

    private void InstallLifecycleTestHooks()
    {
        lifecycleScenario = Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") == "lifecycle";
        captureModelFrames = Argument(Environment.GetCommandLineArgs(), "-etgm-capture-frames") == "1";
        fireProbe = Argument(Environment.GetCommandLineArgs(), "-etgm-fire-probe") == "1";
        deathProbe = Argument(Environment.GetCommandLineArgs(), "-etgm-death-probe") == "1";
        string mode = Argument(Environment.GetCommandLineArgs(), "-etgm-lifecycle-mode");
        lifecycleMissingEnd = mode == "missing-end";
        lifecycleBacklogBurst = mode == "backlog";
        // 救援键注入**始终装上**（`InjectedRescueAction` 自己判断该不该生效）：借这条真实救援路径的场景
        // （P2-4 的拾取反例）不是 lifecycle 档，装在这里才不会漏。
        new Harmony("com.local.etg.multiplayer.fourtest.rescueinput").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("RescueActionHeld", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("InjectedRescueAction")));
        if (!lifecycleScenario) return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.lifecycle");
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropLifecycleIncoming")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropLifecycleOutgoing")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("TickHostRescues", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveMovementResetBefore")),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveMovementResetAfter")));
        if (lifecycleBacklogBurst)
        {
            // 两个注入点：预算归零（这一帧已经没有剩余工作量）与落地被按住。
            harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("ResetHostHitBudget", Hidden),
                postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("HoldLifecycleHitBudget")));
            harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("DrainDeferredHostHits", Hidden),
                prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("HoldLifecycleHitDrain")));
        }
        // P5-28：`-etgm-life-pause 1` 时把"倒地端按 ESC"做成一次**真实按键**（不给既有命令行添东西）。
        lifePauseCase = Argument(Environment.GetCommandLineArgs(), "-etgm-life-pause") == "1";
        // #413 A4：只在显式打开时追加掉坑档；不参与输入注入，不需要额外 Harmony 接线。
        lifePitCase = Argument(Environment.GetCommandLineArgs(), "-etgm-life-pit") == "1";
        // 走动注入（`WalkAfterRevive` 的虚拟摇杆）与暂停键是两件事：掉坑档也要证「救起来能走」，
        // 所以 Move 轴在 `lifePauseCase || lifePitCase` 时都装上；暂停键只在 P5-28 那一档装。
        if (lifePauseCase || lifePitCase)
        {
            MethodInfo moveGetter = AccessTools.PropertyGetter(typeof(TwoAxisInputControl), "Vector");
            if (moveGetter == null) Log("LIFECYCLE fixture: 走动轴 getter 找不到，走动判据停用");
            else
            {
                harmony.Patch(moveGetter,
                    prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("InjectLifecycleMoveVector")));
                lifeMoveInjectEnabled = true;
            }
        }
        if (!lifePauseCase) return;
        MethodInfo pressGetter = AccessTools.PropertyGetter(typeof(OneAxisInputControl), "WasPressed");
        if (pressGetter == null)
        {
            Log("LIFECYCLE fixture: P5-28 的按键 getter 找不到，用例停用");
            return;
        }
        harmony.Patch(pressGetter,
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("InjectLifecyclePauseKey")));
        lifePauseInjectEnabled = true;
        Log("LIFECYCLE fixture: P5-28 就位 —— 只替换本端 PauseAction.WasPressed（原生自己按 ESC）");
    }

    // 一帧一次"按下"。多给一帧就等于又按了一次：原生在暂停中读到这个 getter 会走 `Unpause()`，
    // 所以帧数必须精确到 1。
    public static bool InjectLifecyclePauseKey(OneAxisInputControl __instance, ref bool __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !lifePauseInjectEnabled || test.lifePauseFrames <= 0
            || !ReferenceEquals(test.lifePauseControl, __instance)) return true;
        int frame = Time.frameCount;
        if (test.lifePauseFrame == frame) return true;
        test.lifePauseFrame = frame;
        test.lifePauseFrames--;
        test.lifePauseInjected++;
        __result = true;
        return false;
    }

    public static bool InjectLifecycleMoveVector(TwoAxisInputControl __instance, ref Vector2 __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !lifeMoveInjectEnabled || !test.lifeMoveArmed
            || !ReferenceEquals(test.lifeMoveControl, __instance)) return true;
        __result = test.lifeMoveVector;
        test.lifeMoveFrames++;
        return false;
    }

    // 这一端 player.log 里某个记号的行数。产品的 `LogBoth` 与夹具的 `Log` 走同一条 BepInEx 通道、
    // 落在同一个 `<run>/<role>/player.log`，所以这里读到的是**产品自己写下的**证据，
    // 不是夹具对产品的复述。Unity 写盘有缓冲 ⇒ 先用调用方自己的新鲜记号确认这份文件是当前的。
    private long LogLineCount(string token, string freshness)
    {
        string path = Path.Combine(directory, "player.log");
        for (int attempt = 0; attempt < 60; attempt++)
        {
            string text = null;
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    text = reader.ReadToEnd();
            }
            catch (Exception error)
            {
                Log("PAUSE-LOG unreadable (" + error.GetType().Name + "): " + path);
                return -1L;
            }
            if (text != null && text.Contains(freshness))
            {
                long count = 0;
                int at = text.IndexOf(token, StringComparison.Ordinal);
                while (at >= 0)
                {
                    count++;
                    at = text.IndexOf(token, at + token.Length, StringComparison.Ordinal);
                }
                return count;
            }
            float until = Time.realtimeSinceStartup + 0.05f;
            while (Time.realtimeSinceStartup < until) { }
        }
        return -1L;
    }

    private string NativePauseFacts()
    {
        try
        {
            GameUIRoot ui = GameUIRoot.Instance;
            GameManager gm = GameManager.Instance;
            if (ui == null || gm == null) return "GameUIRoot/GameManager=none";
            PauseMenuController menu = ui.PauseMenuPanel == null
                ? null : ui.PauseMenuPanel.GetComponent<PauseMenuController>();
            return "paused=" + gm.IsPaused
                + " pausePanelVisible=" + (ui.PauseMenuPanel != null && ui.PauseMenuPanel.IsVisible)
                + " pausePanelModal=" + (ui.PauseMenuPanel != null
                    && dfGUIManager.ModalStackContainsControl(ui.PauseMenuPanel))
                + " submenu=" + ui.HasOpenPauseSubmenu()
                + " optionsVisible=" + (menu != null && menu.OptionsMenu != null && menu.OptionsMenu.IsVisible)
                + " timeScale=" + Time.timeScale.ToString("0.###", CultureInfo.InvariantCulture);
        }
        catch (Exception error) { return "pause facts failed: " + error.GetType().Name + ": " + error.Message; }
    }

    // 原生"人到底站起来了没有"的读数：全是原生对象（血量/输入状态/输入锁），不读本端账本。
    private static bool NativeBodyStanding()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        return player != null && !player.healthHaver.IsDead && !player.IsInputOverridden
            && player.CurrentInputState == PlayerInputState.AllInput
            && player.healthHaver.GetCurrentHealth() > 0f;
    }

    private static string NativeStandingFacts()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) return "native=no player";
        return "native health=" + LifeNumber(player.healthHaver.GetCurrentHealth())
            + " dead=" + player.healthHaver.IsDead
            + " input=" + player.CurrentInputState
            + " overridden=" + player.IsInputOverridden
            + " invulnerable=" + player.healthHaver.IsVulnerable;
    }

    public static void HoldLifecycleHitBudget()
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A" || !lifecycleHoldBacklog) return;
        typeof(EtgMultiplayerPlugin).GetField("hostHitBudget", Hidden).SetValue(test.mod, 0);
    }

    public static bool HoldLifecycleHitDrain()
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A" || !lifecycleHoldBacklog) return true;
        return false;
    }

    public static void ObserveMovementResetBefore(ref object __state)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A" || !test.observeMovementReset) return;
        object channel = test.Map("rescueChannels")[2];
        if (channel == null || Value<float>(channel, "progress") < 0.8f
            || Time.unscaledTime - Value<float>(channel, "lastPulse") >= 0.5f
            || Value<double>(test.Map("runStats")[2], "damageTaken") != Value<double>(channel, "damageAtStart")) return;
        object[] position = new object[] { 2, new Vector2() };
        bool available = (bool)typeof(EtgMultiplayerPlugin).GetMethod("TryCoopPosition", Hidden).Invoke(test.mod, position);
        if (available && ((Vector2)position[1] - Value<Vector2>(channel, "anchor")).sqrMagnitude > 0.25f * 0.25f)
            __state = channel;
    }

    public static void ObserveMovementResetAfter(object __state)
    {
        FourPlayerScenario test = activeScenario;
        if (__state == null || test == null || !test.observeMovementReset
            || ReferenceEquals(test.Map("rescueChannels")[2], __state)
            || !test.LifeDown("B") || test.LifeProgress("B") >= 0.7f) return;
        test.observeMovementReset = false;
        uint nextRevision = test.Field<uint>("coopLifeRevision") + 1;
        string proof = Path.Combine(test.root, "movement-reset-proof.tsv");
        test.Log("RESCUE movement reset with live held-input pulse before=" + Value<float>(__state, "progress")
            + " after=" + test.LifeProgress("B") + " nextRevision=" + nextRevision);
        File.WriteAllText(proof + ".tmp", nextRevision.ToString(CultureInfo.InvariantCulture));
        File.Move(proof + ".tmp", proof);
    }

    public static bool InjectedRescueAction(ref bool __result)
    {
        FourPlayerScenario scenario = activeScenario;
        // `rescueInputArmed`：别的场景（如 P2-4 的拾取反例）要借这条真实救援路径时自己打开；
        // 不打开时逐字保持原行为。
        if (scenario == null
            || (!scenario.lifecycleScenario && !scenario.ReconnectDowned && !scenario.rescueInputArmed))
            return true;
        __result = scenario.simulatedRescueHeld;
        return false;
    }

    public static bool DropLifecycleIncoming(byte[] data)
    {
        FourPlayerScenario scenario = activeScenario;
        if (scenario == null || !scenario.lifecycleScenario || scenario.role == "A") return true;
        if (data[4] == 0x60 && !scenario.droppedDownSnapshot)
        {
            for (int i = 0; i < data[6]; i++)
                if (data[16 + i * 36 + 1] != 0)
                {
                    scenario.droppedDownSnapshot = true;
                    scenario.Log("TEST DROP first downed-player snapshot");
                    return false;
                }
        }
        if (data[4] == 0x54 && !scenario.droppedFinalResult)
        {
            scenario.droppedFinalResult = true;
            scenario.Log("TEST DROP first final settlement");
            return false;
        }
        return true;
    }

    public static bool DropLifecycleOutgoing(byte[] pkt)
    {
        FourPlayerScenario scenario = activeScenario;
        if (scenario == null || !scenario.lifecycleScenario || scenario.role == "A") return true;
        // R12：静音开关一旦打开，这一端的外发包全部丢掉（收到的照收）。
        if (lifecycleSilent) return false;
        // The world envelope is 36 bytes (`WireProtocol.EnvelopeSize`), not 12: this stale offset made
        // every hook that reads an inner type from an enveloped packet blind to it.
        int offset = pkt[4] == 0x0F ? EtgMultiplayer.WireProtocol.EnvelopeSize : 0;
        byte type = pkt[offset + 4];
        if (type == 0x34 && pkt[offset + 9] != 0 && !scenario.droppedDeathReport)
        {
            scenario.droppedDeathReport = true;
            scenario.Log("TEST DROP first native death report");
            return false;
        }
        if (type == 0x63 && !scenario.droppedFinalReady)
        {
            scenario.droppedFinalReady = true;
            scenario.Log("TEST DROP first final-report barrier");
            return false;
        }
        if (type == 0x62 && !scenario.droppedFinalAck)
        {
            scenario.droppedFinalAck = true;
            scenario.Log("TEST DROP first final settlement acknowledgement");
            return false;
        }
        return true;
    }

    private int LifeSlot(string who) { return Array.IndexOf(Roles, who); }

    private bool LifeDown(string who)
    {
        object life = Map("coopLives")[LifeSlot(who)];
        return life != null && Value<bool>(life, "downed");
    }

    private float LifeProgress(string who)
    {
        object life = Map("coopLives")[LifeSlot(who)];
        return life == null ? 0f : Value<float>(life, "progress");
    }

    private void HoldRescue(string who, bool held)
    {
        if (role != who) return;
        simulatedRescueHeld = held;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (held) player.ClearInputOverride("etgm-four-test");
        else player.SetInputOverride("etgm-four-test");
    }

    // 会合默认等所有端；缺端窗口里（有一段端按设计收不到、也发不出任何东西）只等剩下的三个。
    private string[] lifeBarrierRoles;

    private IEnumerator LifeBarrier(string stage)
    {
        Mark(stage);
        string[] roles = lifeBarrierRoles;
        yield return WaitFor("all lifecycle peers at " + stage, delegate
        {
            if (roles == null) return AllMarked(stage);
            foreach (string item in roles)
                if (!File.Exists(Path.Combine(Path.Combine(root, item), stage + ".ok"))) return false;
            return true;
        }, 25f);
    }

    private IEnumerator LifeDelay(string stage, float duration)
    {
        float deadline = Time.unscaledTime + duration;
        yield return WaitFor(stage, delegate { return Time.unscaledTime >= deadline; }, duration + 5f);
    }

    private IEnumerator LifeFormation(string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 point;
        Check(FindFormationSpot(Field<byte>("mySlot"), out point), stage + " has a safe native formation cell");
        if (failed) yield break;
        if (!Field<bool>("localDowned")) player.WarpToPoint(point, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        if (!Field<bool>("localDowned")) player.SetInputOverride("etgm-four-test");
        yield return LifeBarrier(stage + "-moved");
        float after = Time.unscaledTime + 0.4f;
        yield return WaitFor(stage + " positions arrive through the host", delegate
        {
            return ReadyPlayers(Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")) && GhostsMatch(after);
        }, 20f);
    }

    // 缺端窗口里的倒地：走同一条真实因果路径（权威端用原生弹丸打中目标），但**不等**
    // "位置/幽灵在四端收敛"——那一段恰恰是被静音的那一端做不到的事。少了什么、为什么，
    // 都写在这里：这一档量的是冻结表在缺端时怎么标，而不是位置复制。
    private IEnumerator DownLifePlayerWhileMissing(string victim, int death, string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (role == victim)
        {
            player.ClearInputOverride("etgm-four-test");
            player.healthHaver.Armor = 0f;
            player.healthHaver.ForceSetCurrentHealth(0.5f);
        }
        yield return WaitFor(stage + " native hit protection expires", delegate
        {
            return role != victim || (player.healthHaver.IsVulnerable
                && !player.spriteAnimator.QueryInvulnerabilityFrame() && !player.IsEthereal);
        }, 8f);
        if (failed) yield break;
        yield return LifeBarrier(stage + "-vulnerable");
        if (role == "A") FireIncomingShot(victim, 0);
        yield return WaitFor(stage + " native enemy projectile causes a shared downing", delegate
        {
            object life = Map("coopLives")[LifeSlot(victim)];
            return life != null && Value<bool>(life, "downed") && Value<int>(life, "deaths") == death;
        }, 15f);
        if (failed) yield break;
        if (role == victim)
            Check(Field<bool>("localDowned") && player.healthHaver.IsDead,
                stage + " locks the real downed player's input");
        yield return LifeBarrier(stage + "-down");
    }

    private IEnumerator DownLifePlayer(string victim, int death, string stage)
    {
        yield return LifeFormation(stage);
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (role == victim)
        {
            player.ClearInputOverride("etgm-four-test");
            player.healthHaver.Armor = 0f;
            player.healthHaver.ForceSetCurrentHealth(0.5f);
        }
        yield return WaitFor(stage + " native hit protection expires", delegate
        {
            return role != victim || (player.healthHaver.IsVulnerable
                && !player.spriteAnimator.QueryInvulnerabilityFrame() && !player.IsEthereal);
        }, 8f);
        if (failed) yield break;
        yield return LifeBarrier(stage + "-vulnerable");
        int guns = player.inventory.AllGuns.Count;
        int passives = player.passiveItems.Count, actives = player.activeItems.Count;
        if (role == "A") FireIncomingShot(victim, 0);
        yield return WaitFor(stage + " native enemy projectile causes a shared downing", delegate
        {
            object life = Map("coopLives")[LifeSlot(victim)];
            return life != null && Value<bool>(life, "downed") && Value<int>(life, "deaths") == death;
        }, 15f);
        if (failed) yield break;
        // 用户 2026-09-18 定的玩法语义：**四个人全倒地就是这一局结束**，走游戏自己的结算流程。
        // 这条用例既是"共享倒地"也是"全灭"，所以判据按当下这一下的真实结果分两条路，
        // 不能像以前那样无条件断言"不进原生死亡暂停"——那条断言只在"还有人站着"时才成立，
        // 放在全灭这一刻它自相矛盾（放行给游戏、游戏当然会暂停），实测
        // `r1-20260918-183415-556`：`FAIL wipe-A never enters the native single-player death pause`。
        bool wipeNow = Field<bool>("gameOverRequested");
        if (wipeNow)
        {
            // 全灭：必须进入游戏自己的结算流程，而不是原地继续。
            Check(GameManager.Instance.IsPaused,
                stage + " a team wipe really hands over to the game's own game-over flow");
            if (failed) yield break;
            Check(Field<long>("gameOverRequestFailures") == 0L,
                stage + " handing over to the game's own flow raised nothing (requests="
                + Field<long>("gameOverRequests") + ")");
            if (failed) yield break;
        }
        else
        {
            Check(!GameManager.Instance.IsPaused,
                stage + " never enters the native single-player death pause");
            if (failed) yield break;
        }
        // A native lethal hit registers a brief death hitstop (StickyFriction,
        // ~0.075s of Time.timeScale 0); a cooperative downing that is *not* a wipe
        // must resume once it expires instead of staying frozen like the native game over.
        if (!wipeNow)
        {
            yield return WaitFor(stage + " keeps native world simulation running",
                delegate { return Time.timeScale > 0f; }, 2f);
            if (failed) yield break;
        }
        if (role == victim && !wipeNow)
        {
            Check(Field<bool>("localDowned") && player.healthHaver.IsDead && player.IsInputOverridden,
                stage + " locks the real downed player's input");
            Check(player.inventory.AllGuns.Count == guns && player.passiveItems.Count == passives
                && player.activeItems.Count == actives, stage + " preserves the real native inventory");
        }
        yield return LifeBarrier(stage + "-down");
        if (wipeNow) yield break;
        // R10.1: the downing is a phase of the authority's machine on every end.  A *new* death
        // ordinal outranks whatever the previous episode left behind: the older completion stays in
        // revivedDeaths (so it can never be replayed onto this episode) while the phase is Downed.
        yield return WaitFor(stage + " every end reads the Downed phase of this ordinal", delegate
        {
            return LifeDown(victim) && LifePhase(victim) == 1 && LifeReason(victim) == 1
                && LifeRevision(victim) > 0u && LifeRevivedDeaths(victim) < LifeDeaths(victim);
        }, 6f);
        CheckProduct(LifeDown(victim) && LifePhase(victim) == 1 && LifeReason(victim) == 1
            && LifeRevivedDeaths(victim) < LifeDeaths(victim) && LifeDeaths(victim) == death,
            stage + " the authority's phase is Downed/lethal for the new death ordinal " + death
            + " on every end, with the older completion kept out of the new episode ("
            + LifeFacts(victim) + ")");
    }

    private IEnumerator MoveLifeRescuer(string rescuer, string victim, string stage)
    {
        if (role == rescuer)
        {
            Vector2 spot;
            Check(FindFormationSpot(LifeSlot(victim), out spot), stage + " has a nearby rescue cell");
            if (failed) yield break;
            GameManager.Instance.PrimaryPlayer.WarpToPoint(spot + Vector2.right * 0.75f, false, true);
            GameManager.Instance.PrimaryPlayer.specRigidbody.Velocity = Vector2.zero;
        }
        yield return LifeBarrier(stage + "-near");
        yield return LifeDelay(stage + " nearby position is replicated", 0.7f);
    }

    private IEnumerator RescueLifePlayer(string rescuer, string victim, string stage)
    {
        long cameraBefore = Field<long>("coopReviveCameraFeedback");
        yield return MoveLifeRescuer(rescuer, victim, stage);
        if (failed) yield break;
        yield return RescueLifeBody(rescuer, victim, stage, false, cameraBefore);
    }

    // P5-28：同一段救援，但**倒地端在整段救援里停在自己的原生 ESC 菜单上**（输入层注入，原生自己
    // 暂停/开菜单）。除了那两处菜单开关与"复活后真的能走"的测量，救援本身逐句与正常档相同 ——
    // 语义不复制第二份。
    private IEnumerator PausedRescueLifePlayer(string rescuer, string victim, string stage)
    {
        long cameraBefore = Field<long>("coopReviveCameraFeedback");
        yield return MoveLifeRescuer(rescuer, victim, stage);
        if (failed) yield break;
        if (role == victim)
        {
            yield return OpenNativePauseMenu(stage);
            if (failed) yield break;
        }
        yield return LifeBarrier(stage + "-menu-open");
        if (failed) yield break;
        // 四端各画一张：倒地端那张必须是**原生暂停/设置页**，其余三端是世界画面。
        yield return Capture(stage + "-menu");
        if (failed) yield break;
        yield return RescueLifeBody(rescuer, victim, stage, true, cameraBefore);
    }

    // 倒地端按 ESC：一次真实按键注入 ⇒ 原生自己暂停并开菜单。过程证据（哪张面板真的开了）落盘。
    private IEnumerator OpenNativePauseMenu(string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        BraveInput input = player == null ? null : BraveInput.GetInstanceForPlayer(player.PlayerIDX);
        lifePauseControl = input != null && input.ActiveActions != null
            ? input.ActiveActions.PauseAction as OneAxisInputControl : null;
        Check(lifePauseControl != null, stage + " 倒地端拿得到自己那一个原生 PauseAction（type="
            + (lifePauseControl == null ? "none" : lifePauseControl.GetType().Name) + "）");
        if (lifePauseControl == null) yield break;
        Check(!GameManager.Instance.IsPaused,
            stage + " 注入之前这一端并不在暂停里，所以等一下的暂停只能来自这次按键");
        if (failed) yield break;
        lifeRetriesAtMenu = Field<long>("coopReviveRetries");
        Log("P5-28 probe menu " + stage);
        lifePendingAtMenu = LogLineCount("Player REVIVE-PENDING", "P5-28 probe menu " + stage);
        lifePauseFrames = 1;
        lifePauseFrame = -1;
        yield return WaitFor(stage + " 原生自己按 ESC 暂停并打开菜单", delegate
        {
            GameManager gm = GameManager.Instance;
            return gm != null && gm.IsPaused;
        }, 5f);
        if (failed) yield break;
        lifePauseOpenedFrame = Time.frameCount;
        Check(lifePauseInjected > 0, stage + " 暂停来自输入层的一次真实按键（injected="
            + lifePauseInjected + "）");
        // `ShowPauseMenu()`（`decompiled/GameUIRoot.cs:2724-2740`）里面板是 `component.ShwoopOpen()`
        // **扫进来**的、同时 `dfGUIManager.PushModal`：按键那一两帧里画面还没有那张面板，
        // 所以这里等动画走完（非暂停时钟）再取事实与截图，否则截到的是"还没画出来的一帧"。
        Log("P5-28 probe menu-fade " + stage);
        float faded = Time.unscaledTime + 0.9f;
        while (Time.unscaledTime < faded) yield return null;
        lifePausePanelFacts = NativePauseFacts();
        Check(GameUIRoot.Instance != null && GameUIRoot.Instance.PauseMenuPanel != null
            && dfGUIManager.ModalStackContainsControl(GameUIRoot.Instance.PauseMenuPanel),
            stage + " 打开的是**原生暂停页**（它真的是当下推上去的那张模态），不是夹具摆出来的面板："
            + lifePausePanelFacts);
        Log("PAUSE-MENU opened " + stage + " frame=" + lifePauseOpenedFrame + " " + lifePausePanelFacts
            + " injected=" + lifePauseInjected + " retries=" + lifeRetriesAtMenu
            + " pendingLines=" + lifePendingAtMenu);
    }

    // #413 A4：真掉坑致死 → 队友救起。判据全部取自原生对象，不用反射伪造 `m_isFalling`：
    // `PlayerController.cs:1833` 每帧调 `HandlePitChecks()`（`GameActor.cs:802`），而它只在
    // **五个采样点全都落在 open pit 上**时才 `Fall()`（`:830-843`）；`Dungeon.CellSupportsFalling`
    // 要求 `type == PIT && !fallingPrevented`（`Dungeon.cs:1828`）。所以这里做的只是
    // `WarpToPoint` 到一个 2x2 的 PIT 块，坠落由原生自己判 —— 与本票用户现场那条路径同源。
    private IEnumerator PitFallStage(string victim, string rescuer, string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        bool mine = role == victim;
        // 每个进程扫自己的原生 `Dungeon.data`：四端跑的是同一个种子，各自的读数正好互证。
        // 只在受害端往坑里放人 —— 选手位置本来就是本端权威。
        Vector2 pitCell;
        int pitBlocks = FindOpenPitBlock(out pitCell);
        Log("PIT scene role=" + role + " blocks=" + pitBlocks + " cell="
            + pitCell.x + "," + pitCell.y);
        Check(pitBlocks > 0, stage + " 本端这一层真的存在 2x2 的 open pit 块（role=" + role
            + " blocks=" + pitBlocks + "）");
        if (failed) yield break;
        if (mine)
        {
            player.ClearInputOverride("etgm-four-test");
            player.healthHaver.Armor = 0f;
            // 坑伤害是 0.5（`PlayerController.cs:6072`）；留 0.5 才能死，与前几档同一口径。
            player.healthHaver.ForceSetCurrentHealth(0.5f);
        }
        yield return WaitFor(stage + " native hit protection expires", delegate
        {
            return !mine || (player.healthHaver.IsVulnerable
                && !player.spriteAnimator.QueryInvulnerabilityFrame() && !player.IsEthereal);
        }, 8f);
        if (failed) yield break;
        yield return LifeBarrier(stage + "-vulnerable");
        bool falling = false;
        if (mine)
        {
            // 落点在 2x2 块的中心：碰撞盒四角各差 0.5 格，五个采样点必定全在 PIT 里。
            // EtG 的 `transform.position` 是碰撞盒的**底边中点**（`UnitCenter` 才加半高），
            // 所以要把整块的中心换算成「脚底」：块中心 y 减去半个碰撞盒高度。
            float halfHeight = player.specRigidbody.PrimaryPixelCollider != null
                ? player.specRigidbody.PrimaryPixelCollider.UnitHeight * 0.5f : 0.5f;
            Vector2 target = pitCell + new Vector2(1f, 1f - halfHeight);
            Log("PIT warp " + stage + " from=" + player.transform.position + " to=" + target
                + " halfHeight=" + halfHeight
                + " collider=" + (player.specRigidbody.PrimaryPixelCollider != null
                    ? player.specRigidbody.PrimaryPixelCollider.UnitWidth + "x"
                        + player.specRigidbody.PrimaryPixelCollider.UnitHeight : "none"));
            player.WarpToPoint(target, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            // 先确认传送**真的落上去了**：否则「没坠落」会被误读成产品缺陷，
            // 而实际是选点/房间切换的问题（r8 就是这么混过去的）。
            yield return null;
            float landed = ((Vector2)player.transform.position - target).magnitude;
            Log("PIT landed " + stage + " at=" + player.transform.position + " delta=" + landed);
            Check(landed <= 1.5f, stage + " 传送真的落到了目标坑格上（delta=" + landed
                + " position=" + player.transform.position + " target=" + target + "）");
            if (failed) yield break;
            // 原生坠落要 2 秒（`FallDownCR`），之后 `PitRespawn` 才施加那 0.5 点坑伤害。
            yield return WaitFor(stage + " native pit check really starts a fall", delegate
            {
                return player.IsFalling;
            }, 3f);
            falling = player.IsFalling;
            CheckProduct(falling, stage + " 原生 HandlePitChecks 真的判定了坠落（实测 IsFalling="
                + player.IsFalling + " position=" + player.transform.position
                + " target=" + target + "）");
        }
        yield return WaitFor(stage + " pit damage goes through the shared downing", delegate
        {
            object life = Map("coopLives")[LifeSlot(victim)];
            return life != null && Value<bool>(life, "downed");
        }, 20f);
        if (failed) yield break;
        if (mine)
        {
            // 判据一：倒地时人还在坠落状态里（这正是本票的缺陷条件）。
            Log("PIT downed " + stage + " falling=" + player.IsFalling
                + " collideTileMap=" + (player.specRigidbody != null
                    ? player.specRigidbody.CollideWithTileMap : false)
                + " input=" + player.CurrentInputState + " " + NativeStandingFacts());
        }
        yield return LifeBarrier(stage + "-down");
        if (failed) yield break;
        // 救起前记属性快照，与 `RestoreCoopPlayerNative` 之间的差值就是 B2。
        if (mine) lifePitAttributesBefore = AttributeFingerprint(player);
        // 救援半径是 2.5（`EtgMultiplayerLifecycle.cs:22`）。`MoveLifeRescuer` 走的是出生房里的
        // 会合格，离这块坑可能几十格，直接用它救不到人 —— 这里把救援端放到坑边的地板上。
        if (role == rescuer)
        {
            // 站位以受害者**当前**位置为基准（掉落过程中它已经沉了约 2.5 格）。
            Vector2 victimAt = LifeNetPosition(LifeSlot(victim));
            Vector2 beside = PitRescueStand(victimAt);
            PlayerController rescuerPlayer = GameManager.Instance.PrimaryPlayer;
            rescuerPlayer.ClearInputOverride("etgm-four-test");
            rescuerPlayer.WarpToPoint(beside, false, true);
            rescuerPlayer.specRigidbody.Velocity = Vector2.zero;
            Log("PIT rescuer " + stage + " stand=" + beside);
        }
        yield return LifeBarrier(stage + "-rescuer");
        yield return LifeDelay(stage + " rescuer position is replicated", 0.7f);
        if (failed) yield break;
        HoldRescue(rescuer, true);
        yield return WaitFor(stage + " rescue advances through real held input", delegate
        {
            return LifeProgress(victim) >= 0.5f;
        }, 10f);
        if (failed) yield break;
        yield return WaitFor(stage + " host commits revival", delegate { return !LifeDown(victim); }, 15f);
        if (failed) yield break;
        HoldRescue(rescuer, false);
        yield return LifeDelay(stage + " revival settles", 1f);
        if (failed) yield break;
        if (mine)
        {
            // 判据二：复活后原生真的脱离坠落状态，且碰撞/输入都回来了。
            CheckProduct(!player.IsFalling, stage + " 复活后原生 IsFalling=False（实测 falling="
                + player.IsFalling + "）");
            CheckProduct(player.specRigidbody != null && player.specRigidbody.CollideWithTileMap,
                stage + " 复活后 CollideWithTileMap 恢复（实测 "
                + (player.specRigidbody != null ? player.specRigidbody.CollideWithTileMap.ToString() : "no body")
                + "）");
            CheckProduct(player.CurrentInputState == PlayerInputState.AllInput,
                stage + " 复活后当前输入状态回到 AllInput（实测 " + player.CurrentInputState + "）");
            // 判据三：站的位置不在坑格上，否则下一帧 `HandlePitChecks` 会二次坠落。
            IntVector2 standing = (player.transform.position + new Vector3(0f, 0.25f, 0f))
                .IntXY(VectorConversions.Floor);
            bool overPit = DungeonCellIsOpenPit(standing);
            CheckProduct(!overPit, stage + " 复活落点不在 open pit 格上（cell="
                + standing.x + "," + standing.y + " overPit=" + overPit
                + " position=" + player.transform.position + "）");
            lifePitAttributesAfter = AttributeFingerprint(player);
            Log("PIT attributes-before " + stage + " " + lifePitAttributesBefore);
            Log("PIT attributes-after " + stage + " " + lifePitAttributesAfter);
            CheckProduct(lifePitAttributesBefore == lifePitAttributesAfter,
                stage + " 复活前后被动道具属性完全一致（ownerless/baseline，B2）: before="
                + lifePitAttributesBefore + " after=" + lifePitAttributesAfter);
        }
        yield return LifeBarrier(stage + "-revived");
        if (failed) yield break;
        // 判据四：用原生摇杆真的把身体开走（同 `WalkAfterRevive` 的虚拟摇杆，不读账本）。
        yield return WalkAfterRevive(stage, victim);
        if (failed) yield break;
        if (mine)
            CheckProduct(!player.IsFalling, stage + " 走动之后仍然没有回到坠落状态（falling="
                + player.IsFalling + "）");
        yield return LifeBarrier(stage + "-done");
    }

    // 受害者在本端看到的网络位置；读不到就退回本端自己的位置（受害端自己读就是它本人）。
    private Vector2 LifeNetPosition(int slot)
    {
        if (slot == Field<byte>("mySlot"))
            return GameManager.Instance.PrimaryPlayer.transform.position;
        IDictionary players = Map("remotePlayers");
        if (players != null && players.Contains(slot) && Value<bool>(players[slot], "hasPos"))
        {
            Vector3 net = Value<Vector3>(players[slot], "netPos");
            return new Vector2(net.x, net.y);
        }
        return GameManager.Instance.PrimaryPlayer.transform.position;
    }

    // 坑边最近的、站得住的格子。救援半径 2.5，取曼哈顿距离最近的 FLOOR 格中心。
    // r11 实测：按**坑块**选出来的是 (183.5, 98.5)，而受害者已经沉到 (185.0, 96.4)，
    // 两点距离 2.58 > `RescueRadius = 2.5` ⇒ 救援脉冲被 `RescueInRange` 整条丢弃。
    // 所以站位的基准是受害者**当前**位置，而不是坑块坐标。
    private static Vector2 PitRescueStand(Vector2 victimAt)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        int px = Mathf.RoundToInt(victimAt.x), py = Mathf.RoundToInt(victimAt.y);
        Vector2 best = victimAt;
        float bestDistance = float.MaxValue;
        for (int x = px - 5; x <= px + 5; x++)
            for (int y = py - 5; y <= py + 5; y++)
            {
                if (!DungeonCellIsFloor(new IntVector2(x, y))) continue;
                Vector2 center = new Vector2(x + 0.5f, y + 0.5f);
                float distance = (center - victimAt).magnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = center;
            }
        return best;
    }

    // 可坠落的 2x2 块：只接受 **NORMAL** 房间里的坑。r8 的实测反例是选到了 boss 房里的块
    // （日志 `BOSS-HOST-ROOM id=29 frame.room=(33,129)`，而选中的块是 `(42,129)`），
    // `WarpToPoint` 跨房间时被房间切换接管、人没落上去，坠落自然没发生。
    // r10 的反例是反过来只搜「玩家当前所在房间」——出生房本来就没有坑，`blocks=0`。
    // 所以这里搜整层、只排除 BOSS/EXIT，取离玩家最近的一块。
    private int FindOpenPitBlock(out Vector2 cell)
    {
        cell = Vector2.zero;
        DungeonData data = GameManager.Instance.Dungeon.data;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 here = player != null ? (Vector2)player.transform.position : Vector2.zero;
        int found = 0;
        float bestDistance = float.MaxValue;
        for (int x = 1; x < data.Width - 1; x++)
            for (int y = 1; y < data.Height - 1; y++)
            {
                bool all = true;
                for (int dx = 0; dx < 2 && all; dx++)
                    for (int dy = 0; dy < 2; dy++)
                        if (!DungeonCellIsOpenPit(new IntVector2(x + dx, y + dy))) { all = false; break; }
                if (!all) continue;
                RoomHandler room = data.GetAbsoluteRoomFromPosition(new IntVector2(x, y));
                if (room == null) continue;
                PrototypeDungeonRoom.RoomCategory category = room.area.PrototypeRoomCategory;
                if (category == PrototypeDungeonRoom.RoomCategory.BOSS
                    || category == PrototypeDungeonRoom.RoomCategory.EXIT) continue;
                // 四周至少一格是地板，救人的队友才有地方站。
                if (!DungeonCellIsFloor(new IntVector2(x - 1, y)) && !DungeonCellIsFloor(new IntVector2(x + 2, y))
                    && !DungeonCellIsFloor(new IntVector2(x, y - 1)) && !DungeonCellIsFloor(new IntVector2(x, y + 2)))
                    continue;
                found++;
                float distance = ((Vector2)(new IntVector2(x, y)) - here).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    cell = new Vector2(x, y);
                }
            }
        return found;
    }

    private static bool DungeonCellIsOpenPit(IntVector2 cell)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        if (!data.CheckInBoundsAndValid(cell)) return false;
        CellData value = data[cell];
        return value != null && value.type == CellType.PIT && !value.fallingPrevented;
    }

    private static bool DungeonCellIsFloor(IntVector2 cell)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        return data.CheckInBoundsAndValid(cell) && data[cell] != null && data[cell].type == CellType.FLOOR;
    }

    // B2：只读、可比的属性指纹。`ownerlessStatModifiers` 是票面点名要「条目数与取值不变」的那张表；
    // Curse 走原生属性本体。两边都只是读，不做任何复位。
    private string AttributeFingerprint(PlayerController player)
    {
        StringBuilder text = new StringBuilder();
        text.Append("ownerless=").Append(player.ownerlessStatModifiers == null
            ? -1 : player.ownerlessStatModifiers.Count);
        if (player.ownerlessStatModifiers != null)
            foreach (StatModifier modifier in player.ownerlessStatModifiers)
                text.Append('[').Append(modifier.statToBoost).Append(',')
                    .Append(modifier.modifyType).Append(',')
                    .Append(LifeNumber(modifier.amount)).Append(']');
        text.Append(" curse=").Append(LifeNumber(player.stats.GetBaseStatValue(PlayerStats.StatType.Curse)));
        text.Append(" guns=").Append(player.inventory != null ? player.inventory.AllGuns.Count : -1)
            .Append(" passives=").Append(player.passiveItems != null ? player.passiveItems.Count : -1)
            .Append(" actives=").Append(player.activeItems != null ? player.activeItems.Count : -1);
        return text.ToString();
    }

    private string lifePitAttributesBefore = "";
    private string lifePitAttributesAfter = "";

    // 门厅出发前的准备位**不是**一个可点的布尔量：主机的 `lobbyReady` 每帧由
    // `FoyerAssemblyMask()` 重新算出来（`EtgMultiplayerFoyerLobby.cs:820-825`），而它的判据是
    // 「每个成员与 `FoyerAssemblyPoint` 的距离 ≤ `ExitGateRadius = 2.5`」
    // （`EtgMultiplayerFoyerGate.cs:113-124`、`EtgMultiplayerExits.cs:20`）。
    // 所以这里照门厅用例的做法：把四端都摆到门前，准备位由产品自己派生。
    private IEnumerator SetLobbyReadyAndDepart()
    {
        FoyerGungeonDoor door = null;
        yield return WaitFor("lifecycle native front door registered with the party gate", delegate
        {
            door = Field<FoyerGungeonDoor>("foyerPartyDoor");
            return door != null && door.specRigidbody != null;
        }, 20f);
        if (failed) yield break;
        Vector2 point = door.specRigidbody.UnitCenter + Vector2.down * 1.5f;
        Vector2[] spots = new Vector2[] { point + Vector2.up * 1.5f, point + Vector2.left,
            point + Vector2.right, point + Vector2.down };
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.WarpToPoint(spots[Field<byte>("mySlot")], false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        yield return LifeBarrier("lifecycle-at-front-door");
        if (failed) yield break;
        if (Field<byte>("lobbyMembers") != 15)
            yield return WaitFor("lifecycle four lobby members", delegate
            {
                return Field<byte>("lobbyMembers") == 15;
            }, 30f);
        if (failed) yield break;
        yield return WaitFor("lifecycle every end is ready before departure", delegate
        {
            return (Field<byte>("lobbyReady") & Field<byte>("lobbyMembers")) == Field<byte>("lobbyMembers");
        }, 25f);
        if (failed)
            Log("LOBBY-READY timeout role=" + role + " slot=" + Field<byte>("mySlot")
                + " members=" + Field<byte>("lobbyMembers") + " mask=" + Field<byte>("lobbyFoyerMask")
                + " ready=" + Field<byte>("lobbyReady") + " epoch=" + Field<uint>("lobbyEpoch")
                + " stage=" + Field<byte>("lobbyStage") + " position=" + player.transform.position);
        yield break;
    }

    private IEnumerator WalkAfterRevive(string stage, string victim)
    {
        if (role != victim) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Check(!GameManager.Instance.IsPaused, stage + " 走动测量之前原生已经不在暂停里");
        if (failed) yield break;
        BraveInput input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
        lifeMoveControl = input != null && input.ActiveActions != null ? input.ActiveActions.Move : null;
        Check(lifeMoveControl != null, stage + " 复活之后本端自己的原生移动轴可达（type="
            + (lifeMoveControl == null ? "none" : lifeMoveControl.GetType().Name) + "）");
        if (lifeMoveControl == null) yield break;
        player.ClearInputOverride("etgm-four-test");
        double damageBefore = LifeRunDamageTaken();
        Vector2[] directions = new Vector2[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down };
        Vector2 start = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        float best = 0f;
        int bestDirection = -1;
        for (int i = 0; i < directions.Length; i++)
        {
            Vector2 before = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            lifeMoveVector = directions[i];
            lifeMoveArmed = true;
            float until = Time.unscaledTime + 0.4f;
            while (Time.unscaledTime < until) yield return null;
            lifeMoveArmed = false;
            player.specRigidbody.Velocity = Vector2.zero;
            float moved = Vector2.Distance(before, player.specRigidbody.GetUnitCenter(ColliderType.HitBox));
            if (moved > best) { best = moved; bestDirection = i; }
            if (best >= 0.5f) break;
        }
        lifeMoveArmed = false;
        Vector2 end = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        double damageAfter = LifeRunDamageTaken();
        if (lifeMoveFrames == 0L)
            Check(false, stage + " 虚拟摇杆一次都没被读到：夹具注入没到位，走动这一条不能当产品证据");
        else
            CheckProduct(best >= 0.5f, stage + " 复活后的身体真的被原生摇杆开走了（best="
                + LifeNumber(best) + " 格 方向#" + bestDirection + " 起点=" + LifeNumber(start.x) + ","
                + LifeNumber(start.y) + " 终点=" + LifeNumber(end.x) + "," + LifeNumber(end.y)
                + " injectedFrames=" + lifeMoveFrames + "）");
        Log("PAUSE-WALK " + stage + " best=" + LifeNumber(best) + " direction=" + bestDirection
            + " start=" + LifeNumber(start.x) + "," + LifeNumber(start.y)
            + " end=" + LifeNumber(end.x) + "," + LifeNumber(end.y)
            + " injectedFrames=" + lifeMoveFrames + " damageTaken=" + damageBefore + "->" + damageAfter);
        // 这里**不**再把夹具的输入锁装回去：`PlayerController.CurrentInputState` 的 getter 在
        // `m_disableInput.Value` 为真时直接返回 NoInput（`decompiled/PlayerController.cs:906-930`），
        // 而救援档紧接着要断言 `CurrentInputState == AllInput`。下一个阶段（`LifeFormation`）与
        // 本档末尾的 (F) 块各自会重新装上这把锁。
    }

    private double LifeRunDamageTaken()
    {
        object stats = Map("runStats")[LifeSlot(role)];
        return stats == null ? -1.0 : Value<double>(stats, "damageTaken");
    }

    private IEnumerator RescueLifeBody(string rescuer, string victim, string stage, bool pauseVictim,
        long cameraBefore)
    {
        HoldRescue(rescuer, true);
        yield return WaitFor(stage + " rescue advances through real held input", delegate { return LifeProgress(victim) >= 0.5f; }, 8f);
        if (failed) yield break;
        yield return WaitFor(stage + " host commits revival", delegate { return !LifeDown(victim); }, 10f);
        if (failed) yield break;
        // R10.1: the commit is a phase the ends can read, and the recovery window that follows it -
        // including its camera feedback - belongs to the end that owns the body.  No other end
        // applies it, because the record carries no such instruction.
        // The record is a snapshot channel: the *durable* facts must reach every end (the commit is
        // in revivedDeaths and the player is no longer downed), and the transient commit/recovery
        // window must be observable wherever the snapshot arrives - always on the end that owns the
        // body, which runs the window itself.  A single lost snapshot may skip a transient phase;
        // that is not a defect and is not asserted as if it were.
        yield return WaitFor(stage + " the committed phase reaches the ends", delegate
        {
            int phase = LifePhase(victim);
            return LifeRevivedDeaths(victim) == LifeDeaths(victim) && !LifeDown(victim)
                && (phase == 4 || phase == 5 || (phase == 0 && LifeReason(victim) == 7)
                    || (role == victim && Field<byte>("localLifePhase") >= 4));
        }, 5f);
        int committedPhase = LifePhase(victim);
        bool ownerRecovering = role == victim && Field<byte>("localLifePhase") >= 4;
        CheckProduct(!LifeDown(victim) && LifeRevivedDeaths(victim) == LifeDeaths(victim)
            && (committedPhase == 4 || committedPhase == 5
                || (committedPhase == 0 && LifeReason(victim) == 7) || ownerRecovering),
            stage + " the rescue commits as a readable phase: the commit/recovery window on the ends"
            + " that catch the snapshot and always on the end that owns the body (" + LifeFacts(victim)
            + " local=" + Field<byte>("localLifePhase") + " role=" + role + ")");
        CheckProduct(role == victim
                ? Field<long>("coopReviveCameraFeedback") > cameraBefore
                : Field<long>("coopReviveCameraFeedback") == cameraBefore,
            stage + " the recovery feedback is local: the revived end applied it, this end did not"
            + " (role=" + role + " own=" + Field<long>("coopReviveCameraFeedback")
            + " before=" + cameraBefore + ")");
        if (pauseVictim)
        {
            if (role == victim)
            {
                // ① 救援条走完的**下一拍**：原生身体真的站起来。读的全是原生对象（血量/输入状态/
                // IsDead），不是本端账本 —— 用户报的正是"账本说活了、原生还躺着"。
                // 夹具在这一档里**不设硬期限**：产品没落地时是 `CheckProduct` 判红（不中断流程，
                // 后面还能量到"关掉菜单之后才站起来"这一半事实）。
                float standUntil = Time.unscaledTime + 2.5f;
                bool standingWhileOpen = false;
                while (Time.unscaledTime < standUntil)
                {
                    if (NativeBodyStanding()) { standingWhileOpen = true; break; }
                    yield return null;
                }
                lifeReviveFrame = Time.frameCount;
                lifeRevivedWhileMenuOpen = standingWhileOpen;
                lifeRetriesAtRevive = Field<long>("coopReviveRetries");
                Log("P5-28 probe revive " + stage);
                lifePendingAtRevive = LogLineCount("Player REVIVE-PENDING", "P5-28 probe revive " + stage);
                CheckProduct(standingWhileOpen, stage + " 救援条走完的下一拍原生身体就站起来了"
                    + "（菜单还开着：openFrame=" + lifePauseOpenedFrame + " frame=" + lifeReviveFrame
                    + " localDowned=" + Field<bool>("localDowned") + " " + NativeStandingFacts()
                    + " " + NativePauseFacts() + "）");
                Log("PAUSE-REVIVE " + stage + " standingWhileOpen=" + standingWhileOpen
                    + " openFrame=" + lifePauseOpenedFrame + " frame=" + lifeReviveFrame
                    + " localPhase=" + Field<byte>("localLifePhase") + " retries=" + lifeRetriesAtRevive
                    + " pendingLines=" + lifePendingAtRevive + " " + NativeStandingFacts());
            }
            yield return LifeBarrier(stage + "-standing");
            if (failed) yield break;
            // 关菜单：同样是输入层的一次真实按键（原生在暂停中读到 PauseAction ⇒ Unpause()）。
            if (role == victim)
            {
                lifePauseFrames = 1;
                lifePauseFrame = -1;
                yield return WaitFor(stage + " 原生自己再按一次 ESC 关掉菜单", delegate
                {
                    GameManager gm = GameManager.Instance;
                    return gm != null && !gm.IsPaused;
                }, 5f);
                if (failed) yield break;
                lifePauseClosedFrame = Time.frameCount;
                Log("PAUSE-MENU closed " + stage + " frame=" + lifePauseClosedFrame + " "
                    + NativePauseFacts() + " injected=" + lifePauseInjected);
                // 关掉菜单之后再站不起来就是产品问题（①的后半：F.105 的手工判据"关面板后 ≤1 秒内复活"）。
                if (!lifeRevivedWhileMenuOpen)
                {
                    float closeUntil = Time.unscaledTime + 3f;
                    bool standingAfterClose = false;
                    while (Time.unscaledTime < closeUntil)
                    {
                        if (NativeBodyStanding()) { standingAfterClose = true; break; }
                        yield return null;
                    }
                    CheckProduct(standingAfterClose, stage + " 关掉菜单之后原生身体在 3 秒内站了起来"
                        + "（" + NativeStandingFacts() + "）");
                }
            }
            yield return LifeBarrier(stage + "-menu-closed");
            if (failed) yield break;
            yield return WalkAfterRevive(stage, victim);
            if (failed) yield break;
            // 走动之后再截：这一刻画面已经从暂停的像素化里恢复，且这一端的身体是真的站着/走着。
            yield return Capture(stage + "-revived");
            if (failed) yield break;
            if (role == victim)
            {
                // ② 待复活必须**有界**：复活之后不再出现新的 REVIVE-PENDING、重试计数不再增长。
                //    先让这一端自己的记号落盘，再读产品写进同一个 player.log 的行数。
                Log("P5-28 probe settle " + stage);
                float settle = Time.unscaledTime + 1.2f;
                while (Time.unscaledTime < settle) yield return null;
                Log("P5-28 probe settle2 " + stage);
                lifeRetriesAtSettle = Field<long>("coopReviveRetries");
                lifePendingAtSettle = LogLineCount("Player REVIVE-PENDING", "P5-28 probe settle2 " + stage);
                long revivedLines = LogLineCount("Player REVIVED", "P5-28 probe settle2 " + stage);
                Log("PAUSE-PENDING summary " + stage + " pendingLines menu=" + lifePendingAtMenu
                    + " revive=" + lifePendingAtRevive + " settle=" + lifePendingAtSettle
                    + " revivedLines=" + revivedLines + " retries menu=" + lifeRetriesAtMenu
                    + " revive=" + lifeRetriesAtRevive + " settle=" + lifeRetriesAtSettle);
                if (lifePendingAtRevive < 0L || lifePendingAtSettle < 0L)
                    Check(false, stage + " player.log 读不到产品行数（pending=" + lifePendingAtRevive
                        + " settle=" + lifePendingAtSettle + "），日志判据无法成立");
                else
                {
                    // 产品自己的两行日志：① 复活 ② 待复活（只有真的需要重试时才该出现）
                    CheckProduct(revivedLines >= 1, stage + " 产品自己写下了 Player REVIVED（player.log 里 "
                        + revivedLines + " 行）");
                    CheckProduct(lifeRetriesAtRevive == 0L
                            ? lifePendingAtRevive == 0L && lifeRetriesAtSettle == 0L
                            : lifePendingAtRevive > lifePendingAtMenu,
                        stage + " REVIVE-PENDING 与重试计数一致：需要重试时才打日志、且随后清零"
                        + "（retries menu=" + lifeRetriesAtMenu + " revive=" + lifeRetriesAtRevive
                        + " settle=" + lifeRetriesAtSettle + " / lines menu=" + lifePendingAtMenu
                        + " revive=" + lifePendingAtRevive + " settle=" + lifePendingAtSettle + "）");
                    // ② 有界：复活之后重试必须停下来（不再反复）
                    CheckProduct(lifeRetriesAtSettle == lifeRetriesAtRevive
                            && lifePendingAtSettle == lifePendingAtRevive,
                        stage + " 复活之后待复活不再反复（retries " + lifeRetriesAtRevive + " -> "
                        + lifeRetriesAtSettle + "，lines " + lifePendingAtRevive + " -> "
                        + lifePendingAtSettle + "）");
                }
            }
            yield return LifeBarrier(stage + "-pause-case-done");
            if (failed) yield break;
        }
        else if (lifePauseCase && role == victim)
        {
            // ③ 同一次运行里的反例：**不开菜单**的正常救援，一次成功、重试计数必须还是 0
            //    （这一端的进程从未进过暂停，所以这个读数是干净的）。
            CheckProduct(Field<long>("coopReviveRetries") == 0L && !Field<bool>("localDowned")
                    && NativeBodyStanding(),
                stage + " 不开菜单的正常救援一次成功、一次到位（retries="
                + Field<long>("coopReviveRetries") + " localDowned=" + Field<bool>("localDowned")
                + " " + NativeStandingFacts() + "）");
            Log("P5-28 probe plain " + stage);
            long pending = LogLineCount("Player REVIVE-PENDING", "P5-28 probe plain " + stage);
            if (pending < 0L) Check(false, stage + " player.log 读不到，反例的日志判据无法成立");
            else CheckProduct(pending == 0L, stage + " 不开菜单的正常救援没有 REVIVE-PENDING"
                + "（player.log 里 " + pending + " 行）");
        }
        HoldRescue(rescuer, false);
        // R10.1: the episode ends in Alive - the owner's own recovery window closed - and the
        // completion stays recorded so a later end receiving this table cannot replay it.
        yield return WaitFor(stage + " the recovery window closes into Alive on every end", delegate
        {
            return LifePhase(victim) == 0 && !LifeDown(victim)
                && LifeRevivedDeaths(victim) == LifeDeaths(victim);
        }, 8f);
        CheckProduct(LifePhase(victim) == 0 && !LifeDown(victim)
            && LifeRevivedDeaths(victim) == LifeDeaths(victim) && LifeProfile(victim) == 0,
            stage + " the episode closes in Alive on every end (" + LifeFacts(victim) + ")");
        if (role == victim)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(!Field<bool>("localDowned") && player.healthHaver.GetCurrentHealth() == 1f
                && player.CurrentInputState == PlayerInputState.AllInput,
                stage + " restores native health and usable controls");
            player.SetInputOverride("etgm-four-test");
        }
        yield return WaitFor(stage + " rescue counter is authoritative", delegate
        {
            object stats = Map("runStats")[LifeSlot(rescuer)];
            return stats != null && Value<int>(stats, "revives") == 1;
        }, 8f);
        if (failed) yield break;
        yield return LifeBarrier(stage + "-revived");
    }

    // R10.1: two rescuers holding the same target advance one rescue, never two - the progress is
    // the best channel's, not their sum - and releasing both is a real *cancellation* of the phase
    // machine, published with its reason, instead of a silent reset to zero.
    private IEnumerator TwoRescuerStage(string victim, string stage)
    {
        yield return MoveLifeRescuer("C", victim, stage + "-c");
        if (failed) yield break;
        // D stands on the other side of the body: two rescuers in one cell push each other around,
        // and a rescuer that really moves is supposed to invalidate its own channel.
        if (role == "D")
        {
            Vector2 spot;
            Check(FindFormationSpot(LifeSlot(victim), out spot), stage + " has a rescue cell for D");
            if (failed) yield break;
            GameManager.Instance.PrimaryPlayer.WarpToPoint(spot + Vector2.left * 0.75f, false, true);
            GameManager.Instance.PrimaryPlayer.specRigidbody.Velocity = Vector2.zero;
        }
        yield return LifeBarrier(stage + "-d-near");
        yield return LifeDelay(stage + " both nearby positions are replicated", 0.7f);
        HoldRescue("C", true);
        HoldRescue("D", true);
        yield return WaitFor(stage + " both rescuers hold a channel at the authority", delegate
        {
            // The channel table lives on the authority; a client reads the record the host publishes
            // from it, so only A can assert the count.
            bool channelOk = role != "A" || LifeChannels() >= 2;
            return channelOk && LifeProgress(victim) >= 0.4f && LifePhase(victim) == 2;
        }, 10f);
        CheckProduct(LifePhase(victim) == 2 && LifeProgress(victim) > 0f
            && (role != "A" || LifeChannels() >= 2),
            stage + " two live channels put the target in Reviving on every end ("
            + LifeFacts(victim) + " channels=" + (role == "A" ? LifeChannels() : -1) + ")");
        if (failed) yield break;
        float t0 = Time.unscaledTime, p0 = LifeProgress(victim);
        float deadline = t0 + 1f;
        yield return WaitFor(stage + " a one-second window with both rescuers", delegate
        { return Time.unscaledTime >= deadline; }, 4f);
        float window = Time.unscaledTime - t0, gain = LifeProgress(victim) - p0;
        int channels = role == "A" ? LifeChannels() : -1;
        Log("R10.1 " + stage + " bothRescuers window=" + LifeNumber(window) + " gain=" + LifeNumber(gain)
            + " channels=" + channels + " " + LifeFacts(victim));
        CheckProduct(gain > 0f && gain <= window * 1.6f,
            stage + " two rescuers do not stack into a faster rescue: the progress of one channel's"
            + " rate, never two (window=" + LifeNumber(window) + "s gain=" + LifeNumber(gain)
            + "s channels=" + channels + ")");
        HoldRescue("C", false);
        HoldRescue("D", false);
        yield return WaitFor(stage + " releasing both rescuers publishes the cancellation", delegate
        {
            return LifePhase(victim) == 3 && LifeReason(victim) >= 3 && LifeReason(victim) <= 5;
        }, 8f);
        CheckProduct(LifeDown(victim) && LifePhase(victim) == 3 && LifeReason(victim) >= 3
            && LifeReason(victim) <= 5 && LifeProgress(victim) < 0.2f,
            stage + " an interrupted rescue is a Cancelled phase with the reason its channel died,"
            + " not a silent reset (" + LifeFacts(victim) + ")");
        yield return LifeBarrier(stage + "-cancelled");
    }

    private IEnumerator RescueInterruptions()
    {
        yield return MoveLifeRescuer("C", "B", "move-interrupt");
        if (failed) yield break;
        observeMovementReset = role == "A";
        HoldRescue("C", true);
        yield return WaitFor("movement test has in-progress rescue", delegate { return LifeProgress("B") >= 0.8f; }, 8f);
        if (failed) yield break;
        if (role == "C")
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.WarpToPoint((Vector2)player.transform.position + Vector2.right * 0.6f, false, true);
        }
        string proof = Path.Combine(root, "movement-reset-proof.tsv");
        yield return WaitFor("authority observes movement resetting progress before held input ends",
            delegate { return File.Exists(proof); }, 3f);
        if (failed) yield break;
        uint resetRevision = uint.Parse(File.ReadAllText(proof), CultureInfo.InvariantCulture);
        yield return WaitFor("movement reset reaches this process in a newer authoritative snapshot", delegate
        {
            uint revision = Field<uint>(role == "A" ? "coopLifeRevision" : "receivedCoopLifeRevision");
            return unchecked((int)(revision - resetRevision)) >= 0 && LifeDown("B") && LifeProgress("B") < 0.7f;
        }, 3f);
        if (failed) yield break;
        Check(LifeDown("B") && LifeProgress("B") < 0.7f, "moving the rescuer resets continuous progress");
        HoldRescue("C", false);
        yield return WaitFor("released movement rescue clears", delegate { return LifeProgress("B") == 0f; }, 5f);
        if (failed) yield break;
        yield return LifeBarrier("move-interrupted");
        yield return MoveLifeRescuer("C", "B", "damage-interrupt");
        if (failed) yield break;
        double before = Value<double>(Map("runStats")[LifeSlot("C")], "damageTaken");
        HoldRescue("C", true);
        yield return WaitFor("damage test has in-progress rescue", delegate { return LifeProgress("B") >= 0.8f; }, 8f);
        if (failed) yield break;
        if (role == "C")
            GameManager.Instance.PrimaryPlayer.healthHaver.ApplyDamage(0.5f, Vector2.zero, "etgm-rescue-interrupt",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        yield return WaitFor("rescuer damage interrupts at the authority", delegate
        {
            return Value<double>(Map("runStats")[LifeSlot("C")], "damageTaken") >= before + 0.5d
                && LifeDown("B") && LifeProgress("B") < 0.7f;
        }, 8f);
        if (failed) yield break;
        HoldRescue("C", false);
        yield return WaitFor("released damaged rescue clears", delegate { return LifeProgress("B") == 0f; }, 5f);
        if (failed) yield break;
        Check(Value<int>(Map("runStats")[LifeSlot("C")], "revives") == 0,
            "interrupted rescues award no revival credit");
        yield return LifeBarrier("damage-interrupted");
    }

    // R10.1 (plan 13.2) counterexample: the *presentation* of a downed teammate on each process.
    // The native downed presentation is real on exactly one process - the one that owns the body:
    // grey sprite, gun and hand renderers off, the `death_coop` clip.  Every other process knows the
    // slot is downed (the product's own `coopLives` bit) and yet draws that peer's ghost exactly like
    // a live one: white body, gun sprite still enabled, no downed pose.  Both halves are read here,
    // four-end, from native state (sprite colours and renderer enables), and nothing is written to
    // make either reading come out a particular way.
    private IEnumerator DownedPresentationStage(string victim, string stage)
    {
        yield return LifeBarrier(stage + "-presentation");
        int slot = LifeSlot(victim);
        bool known = LifeDown(victim);
        Check(known, stage + " the fixture reads the downed slot through the product's own life table");
        string facts;
        bool ownerGrey = false, ownerGunHidden = false, ghostGrey = false, ghostGunHidden = false;
        if (role == victim)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Color own = player.sprite != null ? player.sprite.color : Color.white;
            ownerGrey = own.r <= 0.66f && own.g <= 0.66f && own.b <= 0.66f;
            ownerGunHidden = !OwnGunRendererVisible(player);
            bool pose = player.spriteAnimator != null
                && player.spriteAnimator.GetClipByName("death_coop") != null
                && player.spriteAnimator.IsPlaying("death_coop");
            facts = "role=" + role + " localDowned=" + (Field<bool>("localDowned") ? 1 : 0)
                + " ownColor=" + LifeNumber(own.r) + "/" + LifeNumber(own.g) + "/" + LifeNumber(own.b)
                + " ownGunVisible=" + (ownerGunHidden ? 0 : 1) + " deathCoopClip=" + (pose ? 1 : 0);
        }
        else
        {
            GameObject ghost;
            int enabled, total;
            tk2dBaseSprite body = GhostBodyForSlot(slot, out ghost, out enabled, out total);
            Color color = body != null ? body.color : Color.white;
            ghostGrey = body != null && color.r <= 0.66f && color.g <= 0.66f && color.b <= 0.66f;
            // The remote gun's own renderer, taken from the presentation pump's visual - the half the
            // native downing switch turns off on the owner's process.
            ghostGunHidden = !RemoteGunRendererVisible(slot);
            facts = "role=" + role + " coopLivesDowned=" + (known ? 1 : 0)
                + " ghost=" + (ghost != null ? 1 : 0)
                + " ghostColor=" + LifeNumber(color.r) + "/" + LifeNumber(color.g) + "/"
                + LifeNumber(color.b) + " ghostSpritesEnabled=" + enabled + "/" + total
                + " ghostGunVisible=" + (ghostGunHidden ? 0 : 1)
                + " downedGreyFrames=" + Field<long>("presentationDownedGreyFrames")
                + " downedGunHidden=" + Field<long>("presentationDownedGunHidden")
                + " bodySprite=" + (body != null ? 1 : 0);
        }
        Log("R10.1 " + stage + " " + facts + " " + LifeFacts(victim));
        if (role == victim)
            Check(ownerGrey && ownerGunHidden,
                stage + " the process that owns the downed body presents it natively (" + facts + ")");
        // The claim this stage was written to establish: the downed presentation is not a property of
        // the owner's process any more - every end draws the same grey body and no gun, which is what
        // the counterexample run showed was missing.
        CheckProduct(role == victim ? ownerGrey && ownerGunHidden : ghostGrey && ghostGunHidden,
            stage + " a downed teammate is presented downed on every end, in the owner's own terms"
            + " (grey body, hidden gun) (" + facts + ")");
        // The phase machine's own state for that slot, as this end received it.
        Vector2 anchor = LifeAnchor(victim);
        bool anchorSane = !float.IsNaN(anchor.x) && !float.IsNaN(anchor.y)
            && !float.IsInfinity(anchor.x) && !float.IsInfinity(anchor.y)
            && anchor.sqrMagnitude < 1000000f;
        CheckProduct(known && LifeDown(victim) && LifePhase(victim) == 1 && LifeReason(victim) == 1
            && LifeProfile(victim) == 1 && LifeRevision(victim) > 0u && LifeTicks(victim) >= 0f
            && LifeRevivedDeaths(victim) < LifeDeaths(victim) && anchorSane,
            stage + " every end reads the authority's Downed phase with its reason, profile, revision,"
            + " frozen anchor and live episode clock (" + LifeFacts(victim) + ")");
        CheckProduct(Field<long>("coopReviveCameraFeedback") == 0L,
            stage + " a downing alone applies no recovery feedback anywhere (this end="
            + Field<long>("coopReviveCameraFeedback") + " role=" + role + ")");
        yield return LifeBarrier(stage + "-presented");
    }

    // R10.1 (plan 13.2): the phase machine's own state, read from the product's life table on every
    // end - the same fields the record carries, never a local guess about what the authority meant.
    private object LifeOf(string who)
    {
        try { return Map("coopLives")[LifeSlot(who)]; }
        catch (Exception) { return null; }
    }

    private int LifePhase(string who)
    {
        object life = LifeOf(who);
        return life == null ? -1 : (int)Value<byte>(life, "phase");
    }

    private int LifeReason(string who)
    {
        object life = LifeOf(who);
        return life == null ? -1 : (int)Value<byte>(life, "reason");
    }

    private int LifeProfile(string who)
    {
        object life = LifeOf(who);
        return life == null ? -1 : (int)Value<byte>(life, "profile");
    }

    private uint LifeRevision(string who)
    {
        object life = LifeOf(who);
        return life == null ? 0u : Value<uint>(life, "lifeRevision");
    }

    private int LifeDeaths(string who)
    {
        object life = LifeOf(who);
        return life == null ? -1 : Value<int>(life, "deaths");
    }

    private int LifeRevivedDeaths(string who)
    {
        object life = LifeOf(who);
        return life == null ? -1 : Value<int>(life, "revivedDeaths");
    }

    private float LifeTicks(string who)
    {
        object life = LifeOf(who);
        return life == null ? -1f : Value<float>(life, "episodeTicks");
    }

    private Vector2 LifeAnchor(string who)
    {
        object life = LifeOf(who);
        return life == null ? Vector2.zero : Value<Vector2>(life, "anchor");
    }

    private int LifeChannels()
    {
        IDictionary channels = Map("rescueChannels");
        return channels == null ? -1 : channels.Count;
    }

    private string LifeFacts(string who)
    {
        object life = LifeOf(who);
        if (life == null) return "life[" + who + "]=none";
        Vector2 anchor = Value<Vector2>(life, "anchor");
        return "life[" + who + "]=phase" + Value<byte>(life, "phase")
            + " reason" + Value<byte>(life, "reason") + " profile" + Value<byte>(life, "profile")
            + " rev" + Value<uint>(life, "lifeRevision") + " deaths" + Value<int>(life, "deaths")
            + " revived" + Value<int>(life, "revivedDeaths")
            + " ticks" + LifeNumber(Value<float>(life, "episodeTicks"))
            + " anchor=" + LifeNumber(anchor.x) + "," + LifeNumber(anchor.y)
            + " progress=" + LifeNumber(Value<float>(life, "progress"));
    }

    // The remote gun renderer this process draws for a peer, read from the presentation pump's own
    // visual rather than from a bookkeeping bool: it is the half the native downing switch turns off
    // on the owner's process, so a downed peer must not keep it enabled here either.
    private bool RemoteGunRendererVisible(int slot)
    {
        try
        {
            IDictionary visuals = Map("remoteGunVisuals");
            if (visuals == null || !visuals.Contains(slot)) return false;
            object visual = visuals[slot];
            if (visual == null) return false;
            tk2dBaseSprite sprite = Value<tk2dBaseSprite>(visual, "sprite");
            return sprite != null && sprite.renderer != null && sprite.renderer.enabled;
        }
        catch (Exception) { return false; }
    }

    private static string LifeNumber(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    // The gun the owner is holding: the native renderer the co-op downing switch turns off.  Read
    // through the same object graph the game draws, not through the mod's own bookkeeping.
    private static bool OwnGunRendererVisible(PlayerController player)
    {
        try
        {
            if (player.inventory == null || player.inventory.CurrentGun == null) return false;
            tk2dBaseSprite sprite = player.inventory.CurrentGun.sprite;
            return sprite != null && sprite.renderer != null && sprite.renderer.enabled;
        }
        catch (Exception) { return false; }
    }

    // The ghost this process draws for a slot, taken from the presentation pump's own ghost table so
    // the reading is about the peer the product actually presents.  The body is the sprite the
    // product itself animates (its own ghostBodies entry for that slot); the first sprite in the
    // subtree is only the fallback for frames where that entry does not exist yet.  The enabled
    // count covers the body and the gun sprite the pump enables together with it.
    private tk2dBaseSprite GhostBodyForSlot(int slot, out GameObject ghost, out int enabled, out int total)
    {
        ghost = null;
        enabled = 0;
        total = 0;
        try
        {
            var ghosts = Map("ghosts");
            if (ghosts == null) return null;
            ghost = ghosts[slot] as GameObject;
            if (ghost == null) return null;
            tk2dBaseSprite first = null;
            foreach (tk2dBaseSprite sprite in ghost.GetComponentsInChildren<tk2dBaseSprite>(true))
            {
                if (sprite == null || sprite.renderer == null) continue;
                total++;
                if (sprite.renderer.enabled) enabled++;
                if (first == null) first = sprite;
            }
            IDictionary bodies = Map("ghostBodies");
            if (bodies != null && bodies.Contains(slot))
            {
                object entry = bodies[slot];
                if (entry != null && ReferenceEquals(Value<GameObject>(entry, "ghost"), ghost))
                {
                    tk2dBaseSprite productBody = Value<tk2dBaseSprite>(entry, "sprite");
                    if (productBody != null) return productBody;
                }
            }
            return first;
        }
        catch (Exception) { return null; }
    }

    // 【用户报缺陷】改手持武器同步之后，同一个队友在不同端被画成了不同的模型。参照物不取本端对身份的
    // 重建（那正是产品自己的代码，重建成什么都不奇怪），而是**每个端发布自己那个槽位正在用的真实身体**：
    // 本端 PrimaryPlayer 的原生 sprite（对象名 + 动画库 + 图集）与身份。其余端拿自己画出来的幽灵体去比，
    // 比的是同一具身体的同一个对象、同一个动画库、同一张图集。clip 名只记录不断言（相位与边界会短暂不同）。
    // 换手持武器是用户报的触发点，所以这里不是"某一帧对不对"：监视窗口里每个端各换一次枪，整段窗口逐帧
    // 复查，任何一帧不一致都算产品失败并留下当时的事实。
    private IEnumerator RemoteModelParityStage(string stage)
    {
        PlayerController local = GameManager.Instance.PrimaryPlayer;
        int own = Field<byte>("mySlot");
        string ownIdentity = IdentityOf(local);
        string ownSprite = ObjectNameOf(local != null ? local.sprite : null);
        string ownFacts = ModelFacts(local != null ? local.sprite : null,
            local != null ? local.spriteAnimator : null);
        Check(local != null && local.sprite != null && local.sprite.Collection != null,
            stage + " role " + role + " has a native body of its own to publish (" + ownFacts + ")");
        string ownAlt = local != null && local.IsUsingAlternateCostume ? "1" : "0";
        // 手持武器也是"模型"的一部分：枪自己的图集名与 sprite 编号一起发布，接收端才能拿它画的枪去比。
        string ownGun = GunFacts(local);
        // 只有"库名+图集名"相等并不足以说明画出来的是同一张图：同一名字的图集数据、当前帧、以及精灵
        // 自身的着色（原生 co-op 会按玩家位给身体上色）都会改变屏幕上的像素。四项一起发布：图集实例 id、
        // 动画库实例 id、当前 sprite 编号、身体颜色。
        string ownImage = BodyImage(local != null ? local.sprite : null,
            local != null ? local.spriteAnimator : null);
        string ownOutline = OutlineFacts(BodyOutlineChild(local != null ? local.sprite : null));
        // 原生对枪也给描边：AddOutlineToSprite(gunSprite, outlineColor, 0.2f, 0.05f)，
        // 除非这把枪自己声明 PreventOutlines（decompiled/PlayerController.cs:7855）。
        string ownGunOutline = GunOutlineFacts(local);
        WriteOnce(Path.Combine(root, stage + "-body-" + role + ".tsv"),
            own + "\t" + ownIdentity + "\t" + ownSprite + "\t" + ownFacts + "\t" + ownAlt
            + "\t" + ownGun             + "\t" + ownImage + "\t" + ownOutline + "\t" + ownGunOutline + "\n");
        Log("REMOTE-MODEL " + stage + " role=" + role + " mySlot=" + own + " published["
            + ownSprite + " " + ownFacts + "] identity=" + ownIdentity + " altCostume=" + ownAlt);
        yield return WaitFor("every end published the body of its own slot for " + stage, delegate
        {
            for (int i = 0; i < Roles.Length; i++)
                if (!File.Exists(Path.Combine(root, stage + "-body-" + Roles[i] + ".tsv"))) return false;
            return true;
        }, 25f);
        string[] want = new string[Roles.Length], wantBy = new string[Roles.Length];
        string[] wantIdentity = new string[Roles.Length], wantSprite = new string[Roles.Length];
        string[] wantAlt = new string[Roles.Length], wantGun = new string[Roles.Length];
        string[] wantImage = new string[Roles.Length], wantOutline = new string[Roles.Length];
        string[] wantGunOutline = new string[Roles.Length];
        for (int i = 0; i < Roles.Length; i++)
        {
            string[] row = ReadShared(Path.Combine(root, stage + "-body-" + Roles[i] + ".tsv"))
                .Trim().Split('\t');
            int slot;
            if (row.Length < 9 || !int.TryParse(row[0].Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out slot) || slot < 0 || slot >= Roles.Length) continue;
            wantIdentity[slot] = row[1].Trim();
            wantSprite[slot] = row[2].Trim();
            want[slot] = row[3].Trim();
            wantAlt[slot] = row[4].Trim();
            wantGun[slot] = row[5].Trim();
            wantImage[slot] = row[6].Trim();
            wantOutline[slot] = row[7].Trim();
            wantGunOutline[slot] = row[8].Trim();
            wantBy[slot] = Roles[i];
        }
        float window = 8f;
        float until = Time.unscaledTime + window;
        float switchAt = Time.unscaledTime + 2.5f;
        bool switched = false;
        int samples = 0, wrongModel = 0, wrongIdentity = 0, noVisibleSprite = 0, wrongCostume = 0, noMaterial = 0;
        int wrongGunAtlas = 0, gunSpritePhases = 0, wrongImage = 0, wrongOutline = 0;
        int wrongGunOutline = 0;
        string mismatch = null, firstImageMismatch = null, firstOutlineMismatch = null;
        string firstGunOutlineMismatch = null;
        while (Time.unscaledTime < until)
        {
            if (!switched && Time.unscaledTime >= switchAt)
            {
                switched = true;
                SwitchOwnGun(stage);
            }
            samples++;
            for (int slot = 0; slot < Roles.Length; slot++)
            {
                if (slot == own) continue;
                GameObject ghost;
                int enabled, total;
                tk2dBaseSprite body = GhostBodyForSlot(slot, out ghost, out enabled, out total);
                tk2dSpriteAnimator animator = body != null ? body.GetComponent<tk2dSpriteAnimator>() : null;
                string mine = ModelFacts(body, animator);
                string peerIdentity = PeerIdentity(slot);
                string remoteCostume = PeerCostume(slot);
                string paint = PaintFacts(slot, body);
                bool modelOk = ghost != null && body != null && ObjectNameOf(body) == wantSprite[slot]
                    && ModelMatches(mine, want[slot]);
                bool identityOk = peerIdentity == wantIdentity[slot];
                bool costumeOk = remoteCostume == wantAlt[slot];
                string gunMine = GunFactsForSlot(slot);
                bool gunAtlasOk = GunAtlasMatches(gunMine, wantGun[slot]);
                string imageMine = BodyImage(body, animator);
                bool imageOk = imageMine == wantImage[slot];
                string gunOutlineMine = GunOutlineFactsForSlot(slot);
                // 产品所有者口径（2026-09-16，用户报："枪械就不要描边了，只需要角色进行描边即可"）：
                // 远端手里的枪**任何一端都不描边**。原生会给本地玩家的枪加描边
                // （`PlayerController.cs:7855`），§11.48 当时按原生补过这条；现在这条判据反过来——
                // 有描边才是失败。原生的读数（`wantGunOutline`）只作为事实留在日志里，供对账。
                string gunOutlineNative = wantGunOutline[slot] ?? "none";
                bool gunOutlineOk = GunOutlineAbsent(gunOutlineMine);
                string outlineMine = OutlineFacts(BodyOutlineChild(body));
                string outlineWanted = wantOutline[slot] ?? "none";
                // 原生给每一具玩家身体都加了描边，所以两端都应当有；比较的是原生那条调用的几何参数
                // （z 偏移与 _LuminanceCutoff），颜色按槽位区分是本 mod 的设计，逐帧记录但不判失败。
                bool outlineOk = outlineWanted == "none" || outlineMine == "none"
                    || OutlineGeometry(outlineMine) == OutlineGeometry(outlineWanted);
                if (gunAtlasOk && gunMine != wantGun[slot]) gunSpritePhases++;
                if (ghost != null && enabled == 0) noVisibleSprite++;
                if (paint.IndexOf("bodyMaterial=none") >= 0) noMaterial++;
                // 每个槽位在窗口的第一帧把绘制事实留档一次：没有不一致时也要有证据说明这些量被读过
                // （材质、描边的几何/排序/透明度、远端枪的图集与材质）。
                if (samples == 1) Log("REMOTE-MODEL " + stage + " paint role=" + role + " slot=" + slot
                    + " body=" + ObjectNameOf(body) + " gunMine=" + gunMine + " " + paint);
                if (!gunAtlasOk) wrongGunAtlas++;
                if (!gunOutlineOk)
                {
                    wrongGunOutline++;
                    if (firstGunOutlineMismatch == null)
                        firstGunOutlineMismatch = "role=" + role + " slot=" + slot
                            + " thisEnd[" + gunOutlineMine + "] native[" + gunOutlineNative + "]"
                            + " gun=" + gunMine + " at="
                            + LifeNumber(Time.unscaledTime - (until - window));
                }
                if (!outlineOk)
                {
                    wrongOutline++;
                    if (firstOutlineMismatch == null)
                        firstOutlineMismatch = "role=" + role + " slot=" + slot
                            + " thisEnd[" + outlineMine + "] theirEnd[" + outlineWanted + "]"
                            + " frame[thisEnd=" + BodyFrame(body) + "] at="
                            + LifeNumber(Time.unscaledTime - (until - window));
                }
                if (!imageOk)
                {
                    wrongImage++;
                    if (firstImageMismatch == null)
                        firstImageMismatch = "role=" + role + " slot=" + slot
                            + " thisEnd[" + imageMine + "] theirEnd[" + (wantImage[slot] ?? "?")
                            + "] library=" + mine + " theirs=" + (want[slot] ?? "?")
                            + " at=" + LifeNumber(Time.unscaledTime - (until - window));
                }
                if (modelOk && identityOk && costumeOk && gunAtlasOk && imageOk && outlineOk
                    && gunOutlineOk) continue;
                if (!costumeOk) wrongCostume++;
                if (modelOk && identityOk && costumeOk && gunAtlasOk && imageOk && outlineOk
                    && !gunOutlineOk) continue;
                if (modelOk) wrongIdentity++;
                else wrongModel++;
                if (mismatch == null)
                    mismatch = "role=" + role + " slot=" + slot
                        + " mine[sprite=" + ObjectNameOf(body) + " " + mine + "]"
                        + " theirs[by=" + (wantBy[slot] ?? "?") + " sprite=" + (wantSprite[slot] ?? "?")
                        + " " + (want[slot] ?? "not-published") + "]"
                        + " ghost=" + (ghost != null ? 1 : 0) + " sprites=" + enabled + "/" + total
                        + " peerIdentity=" + peerIdentity + " theirIdentity="
                        + (wantIdentity[slot] ?? "?") + " peerAltCostume=" + remoteCostume
                        + " theirAltCostume=" + (wantAlt[slot] ?? "?") + " image[thisEnd=" + imageMine + " theirs="
                        + (wantImage[slot] ?? "?") + "] outline[thisEnd=" + outlineMine + " theirs="
                        + outlineWanted + "] gun[thisEnd=" + gunMine + " theirs="
                        + (wantGun[slot] ?? "?") + "] " + paint
                        + " at=" + LifeNumber(Time.unscaledTime - (until - window));
            }
            yield return null;
        }
        Log("REMOTE-MODEL " + stage + " window role=" + role + " samples=" + samples
            + " wrongModel=" + wrongModel + " wrongIdentity=" + wrongIdentity
            + " wrongCostume=" + wrongCostume + " wrongGunAtlas=" + wrongGunAtlas
            + " framesWithADifferentImage=" + wrongImage
            + " framesWithADifferentOutline=" + wrongOutline
            + " framesWithAGunOutline=" + wrongGunOutline
            + " gunSpritePhaseFrames=" + gunSpritePhases
            + " framesWithNoBodyMaterial=" + noMaterial
            + " ghostFramesWithNoVisibleSprite=" + noVisibleSprite + " switched=" + (switched ? 1 : 0));
        if (mismatch != null) Log("REMOTE-MODEL " + stage + " FIRST-MISMATCH " + mismatch);
        if (firstImageMismatch != null) Log("REMOTE-MODEL " + stage + " FIRST-IMAGE-MISMATCH " + firstImageMismatch);
        if (firstOutlineMismatch != null)
            Log("REMOTE-MODEL " + stage + " FIRST-OUTLINE-MISMATCH " + firstOutlineMismatch);
        if (firstGunOutlineMismatch != null)
            Log("REMOTE-MODEL " + stage + " FIRST-GUN-OUTLINE-PRESENT " + firstGunOutlineMismatch);
        // 远端手里的枪不描边是产品所有者的口径（不是原生行为），所以这里断言"有描边帧数为 0"。
        CheckProduct(mismatch == null && noMaterial == 0 && wrongGunAtlas == 0 && wrongImage == 0
            && wrongOutline == 0 && wrongGunOutline == 0,
            stage + " every frame of the weapon-switch window draws, for every remote slot, the very"
            + " body that slot's own end plays, under the identity and costume that end announced,"
            + " with the body's own material and the gun's own atlas (first mismatch: "
            + (mismatch ?? "none") + ", frames without a body material: " + noMaterial
            + ", frames with the wrong gun atlas: " + wrongGunAtlas
            + ", frames that drew a different image for a remote body: " + wrongImage
            + ", frames whose remote outline differs from the native one: " + wrongOutline
            + ", frames whose remote gun outline differs from that gun's own: " + wrongGunOutline + ")");
        yield return LifeBarrier(stage + "-done");
    }

    // 画出来的是不是"同一个模型"还取决于材质与图集：tk2d 精灵用的是图集自带的材质，材质一旦被换成描边
    // 材质或为空，屏幕上就是一块纯色（用户报的"异常色块"）。身体、描边子精灵、远端枪三者一起读出来。
    private string PaintFacts(int slot, tk2dBaseSprite body)
    {
        string bodyMaterial = "none";
        try
        {
            if (body != null && body.renderer != null && body.renderer.sharedMaterial != null)
                bodyMaterial = body.renderer.sharedMaterial.name;
        }
        catch (Exception) { bodyMaterial = "error"; }
        string outline = "none";
        try
        {
            IDictionary outlines = Map("remoteOutlines");
            if (outlines != null && outlines.Contains(slot))
            {
                object entry = outlines[slot];
                tk2dBaseSprite outlineSprite = entry != null ? Value<tk2dBaseSprite>(entry, "sprite") : null;
                // 描边是原生管理器加的一个子精灵（身体的一份着色拷贝）。这里读的 z 偏移与
                // _LuminanceCutoff 就是原生那条调用的两个参数，与"那个端自己身上那套"逐帧比对；
                // 排序号与身体的关系一起记，方便回看谁盖住谁。
                outline = OutlineFacts(outlineSprite);
                Renderer renderer = outlineSprite != null ? outlineSprite.renderer : null;
                if (renderer != null && body != null && body.renderer != null)
                    outline += " order=" + renderer.sortingOrder + "bodyOrder=" + body.renderer.sortingOrder;
            }
        }
        catch (Exception) { outline = "error"; }
        string gun = "none";
        try
        {
            IDictionary visuals = Map("remoteGunVisuals");
            if (visuals != null && visuals.Contains(slot))
            {
                object visual = visuals[slot];
                tk2dBaseSprite gunSprite = visual != null ? Value<tk2dBaseSprite>(visual, "sprite") : null;
                if (gunSprite != null)
                    gun = (gunSprite.Collection != null ? gunSprite.Collection.name : "?") + "/"
                        + (gunSprite.renderer != null && gunSprite.renderer.sharedMaterial != null
                            ? gunSprite.renderer.sharedMaterial.name : "no-material")
                        + (gunSprite.renderer != null && gunSprite.renderer.enabled ? "/vis" : "/hid");
            }
        }
        catch (Exception) { gun = "error"; }
        return "bodyMaterial=" + bodyMaterial + " outline=" + outline + " gun=" + gun;
    }

    // 一具身体画出来的像素由四件事决定：图集实例、动画库实例、当前 sprite（帧）编号、身体颜色
    // （原生 co-op 按玩家位给身体上色）。名字相同不算"同一张图"，所以这里记录实例 id 与色值。
    private static string BodyImage(tk2dBaseSprite sprite, tk2dSpriteAnimator animator)
    {
        if (animator == null && sprite != null) animator = sprite.GetComponent<tk2dSpriteAnimator>();
        string collection = sprite != null && sprite.Collection != null
            ? sprite.Collection.name + "@" + sprite.Collection.GetInstanceID() : "none";
        string library = animator != null && animator.Library != null
            ? animator.Library.name + "@" + animator.Library.GetInstanceID() : "none";
        string color = sprite != null
            ? LifeNumberStatic(sprite.color.r) + "/" + LifeNumberStatic(sprite.color.g) + "/"
              + LifeNumberStatic(sprite.color.b) + "/" + LifeNumberStatic(sprite.color.a)
            : "none";
        return collection + "|" + library + "|" + color;
    }

    // 当前 sprite 编号（帧）单独读：相位允许相差几帧，所以只记录、不并入"同一张图"的判定。
    private static string BodyFrame(tk2dBaseSprite sprite)
    {
        return sprite != null ? sprite.spriteId.ToString(CultureInfo.InvariantCulture) : "none";
    }

    // 手持武器这条：拥有者端读"我这把枪自己身上的描边"，接收端读"我为那个槽位画的那把枪身上的描边"。
    private static string GunOutlineFacts(PlayerController player)
    {
        try
        {
            if (player == null || player.inventory == null || player.inventory.CurrentGun == null)
                return "none";
            Gun gun = player.inventory.CurrentGun;
            if (gun.PreventOutlines) return "prevented";
            return OutlineFacts(BodyOutlineChild(gun.sprite));
        }
        catch (Exception) { return "error"; }
    }

    private string GunOutlineFactsForSlot(int slot)
    {
        try
        {
            IDictionary visuals = Map("remoteGunVisuals");
            if (visuals == null || !visuals.Contains(slot)) return "none";
            object visual = visuals[slot];
            tk2dBaseSprite sprite = visual != null ? Value<tk2dBaseSprite>(visual, "sprite") : null;
            return OutlineFacts(BodyOutlineChild(sprite));
        }
        catch (Exception) { return "error"; }
    }

    // 原生对 PreventOutlines 的枪不加描边：这种情况下"没有描边"才是对的。
    private static bool GunOutlineAbsent(string facts)
    {
        return facts == null || facts == "none" || facts.StartsWith("none", StringComparison.Ordinal);
    }

    // 原生玩家代码给**每一具玩家身体**加的描边是什么参数：PlayerController 调用
    // SpriteOutlineManager.AddOutlineToSprite(sprite, outlineColor, 0.1f, 0f, NORMAL)
    // （decompiled/PlayerController.cs:1344 与 2548），第三个参数是 z 偏移，第四个是
    // _LuminanceCutoff（亮度阈值）。这里把描边子精灵的 z 偏移、材质上的阈值、描边颜色一起读出来：
    // 本端为某个远端槽位画的身体，与那个槽位自己的端身上那套描边必须一致——不一致就是屏幕上多出来
    // 的着色块，也就是用户报的"异常色块"。
    private static string OutlineFacts(tk2dBaseSprite outlineSprite)
    {
        if (outlineSprite == null) return "none";
        Renderer renderer = outlineSprite.renderer;
        Material material = renderer != null ? renderer.sharedMaterial : null;
        float cutoff = material != null && material.HasProperty("_LuminanceCutoff")
            ? material.GetFloat("_LuminanceCutoff") : float.NaN;
        Color tint = material != null && material.HasProperty("_OverrideColor")
            ? material.GetColor("_OverrideColor") : Color.clear;
        return (material != null ? material.name : "none")
            + " z=" + LifeNumberStatic(outlineSprite.transform.localPosition.z)
            + " cutoff=" + (float.IsNaN(cutoff) ? "n/a" : LifeNumberStatic(cutoff))
            + " color=" + LifeNumberStatic(tint.r) + "/" + LifeNumberStatic(tint.g) + "/"
            + LifeNumberStatic(tint.b)
            + (renderer != null && renderer.enabled ? "/vis" : "/hid");
    }

    // 描边事实里真正决定"画出来是不是同一套描边"的两个参数（z 偏移、_LuminanceCutoff）。
    private static string OutlineGeometry(string facts)
    {
        if (facts == null) return "none";
        string[] parts = facts.Split(' ');
        string z = "none", cutoff = "none";
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].StartsWith("z=", StringComparison.Ordinal)) z = parts[i];
            if (parts[i].StartsWith("cutoff=", StringComparison.Ordinal)) cutoff = parts[i];
        }
        return z + "/" + cutoff;
    }

    // 身体身上的那套描边，用原生管理器的判据找：直接子节点里 IsOutlineSprite（"BraveOutlineSprite"）。
    private static tk2dBaseSprite BodyOutlineChild(tk2dBaseSprite body)
    {
        if (body == null) return null;
        Transform t = body.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            tk2dBaseSprite child = t.GetChild(i).GetComponent<tk2dBaseSprite>();
            if (child != null && child.IsOutlineSprite) return child;
        }
        return null;
    }

    private static string LifeNumberStatic(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    // 本端自己手里那把枪的画法：图集名 + sprite 编号（原生 sprite 对象，不是账本字段）。
    private static string GunFacts(PlayerController player)
    {
        try
        {
            if (player == null || player.inventory == null || player.inventory.CurrentGun == null) return "none";
            tk2dBaseSprite sprite = player.inventory.CurrentGun.sprite;
            if (sprite == null || sprite.Collection == null) return "none";
            return sprite.Collection.name + "#" + sprite.spriteId;
        }
        catch (Exception) { return "error"; }
    }

    // 本端为某个远端槽位画的那把枪：同样是图集名 + sprite 编号。
    private string GunFactsForSlot(int slot)
    {
        try
        {
            IDictionary visuals = Map("remoteGunVisuals");
            if (visuals == null || !visuals.Contains(slot)) return "none";
            object visual = visuals[slot];
            tk2dBaseSprite sprite = visual != null ? Value<tk2dBaseSprite>(visual, "sprite") : null;
            if (sprite == null || sprite.Collection == null) return "none";
            return sprite.Collection.name + "#" + sprite.spriteId;
        }
        catch (Exception) { return "error"; }
    }

    // 枪的"模型"一致由**图集**决定：图集不同就是另一张图（屏幕上是不属于这把枪的像素）；sprite 编号
    // 跟随持枪动画帧，允许一帧相位差，所以只计数不当作失败。
    private static bool GunAtlasMatches(string mine, string want)
    {
        string a = (mine ?? "").Split('#')[0];
        string b = (want ?? "").Split('#')[0];
        return a == b && a != "none" && a != "error";
    }

    // The costume state this end holds for a slot, from the same peer table the ghost builder reads.
    private string PeerCostume(int slot)
    {
        if (slot == Field<byte>("mySlot"))
            return GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.IsUsingAlternateCostume ? "1" : "0";
        IDictionary players = Map("remotePlayers");
        if (players != null && players.Contains(slot))
            return Value<bool>(players[slot], "remoteAltCostume") ? "1" : "0";
        return "?";
    }

    // 每个端在同一道屏障后抓一张自己窗口的画面，四张图放在一起就是"同一时刻四个端各画了什么"的直接
    // 证据——用户报的现象是眼睛看到的，所以证据里要有可看的帧，而不是只有资源名。
    private IEnumerator ScreenCaptureStage(string stage)
    {
        yield return LifeBarrier(stage + "-ready");
        string path = Path.Combine(directory, stage + "-" + role + ".png");
        bool requested = false;
        try { UnityEngine.ScreenCapture.CaptureScreenshot(path); requested = true; }
        catch (Exception error) { Log("CAPTURE " + stage + " role=" + role + " failed: " + error.Message); }
        Log("CAPTURE " + stage + " role=" + role + " path=" + path + " requested=" + (requested ? 1 : 0));
        yield return LifeDelay(stage + "-settled", 0.8f);
        Check(File.Exists(path), stage + " role " + role + " wrote its own rendered frame");
        yield return LifeBarrier(stage + "-done");
    }

    // 火类接收端时间线（先立反例）：宿主用场景里真实存在的 GameActorFireEffect，经公开的
    // GameActor.ApplyEffect 挂到自己那具身体上（原生同一个入口：效果带 AppliesTint 时会
    // RegisterOverrideColor(TintColor)，落到身体材质的 _OverrideColor 上）。随后逐帧比对
    // "权威那具身体现在被改成什么颜色" 与 "其余端为那个槽位画出来的身体被改成什么颜色"。
    private IEnumerator FireStatusStage(string stage)
    {
        yield return LifeBarrier(stage + "-ready");
        string carrier = FireCarrierFacts();
        GameActorFireEffect authored = FindAuthoredFireEffect();
        string flameNames = FireFlameNames(authored);
        string authorityFile = Path.Combine(root, stage + "-authority-A.tsv");
        if (role == "A")
            Log("FIRE " + stage + " role=A carrier[" + carrier + "] authored["
                + (authored != null ? authored.effectIdentifier : "none") + "] flames[" + flameNames + "]"
                + " carrierSet=IsOnFire");
        float window = 10f;
        float until = Time.unscaledTime + window;
        float applyAt = Time.unscaledTime + 1.5f;
        // 熄灭时刻：窗口后半段必须能看到"权威不烧了"，否则"接收端清掉"这半边永远量不到。
        float clearAt = Time.unscaledTime + 6.5f;
        // 延迟参照：姿态 footer 按本 mod 自己的节拍发送，接收端不可能在权威那具身体变化的那一帧
        // 就看到同一个值。合同比的是"这一端现在画出来的"与"权威 lagFrames 帧之前的状态"——允许
        // 传播时间，不允许停在旧值、也不允许永远到不了；末帧还要求两边同为"已熄灭"。
        int lagFrames = 30;
        bool applied = false, burned = false, cleared = false;
        int samples = 0, burnFrames = 0, mismatch = 0;
        int ownTintedFrames = 0, warmingSamples = 0, worstLagFrames = 0;
        List<string> history = new List<string>();
        List<string> mineHistory = new List<string>();
        string lastMineKey = "none|none#0";
        int ownBurnFrames = 0, publishOk = 0, publishFail = 0;
        float nextTimelineAt = 0f;
        long ownFirstTintAt = 0, authorityFirstBurnAt = 0;
        string firstMismatch = null, firstOwn = "none", ownWhileBurning = "none", lastOwn = "none";
        while (Time.unscaledTime < until)
        {
            if (role == "A")
            {
                PlayerController me = GameManager.Instance.PrimaryPlayer;
                if (!applied && Time.unscaledTime >= applyAt)
                {
                    try
                    {
                        // 玩家"着火"的原生状态是 `PlayerController.IsOnFire`（游戏自己在三处把它置真：
                        // 站在火上 DeadlyDeadlyGoopManager.cs:935、被火焰光束打中 BasicBeamController.cs:983、
                        // 熔炉地面 RoomHandler.cs:854），可见的红色来自玩家自己 Update 里写下的
                        // `_FlatColor=(1,0,0,0.7)`（PlayerController.cs:2191/2213），而不是 `_OverrideColor`
                        // ——后者装的是中毒/诅咒/吸蓝的合成色。夹具照游戏自己的做法置这个状态位，之后
                        // 视觉全部由游戏自己的 Update 产生（本安装里 `GameActorFireEffect` 直接挂到玩家
                        // 身上只留下一帧 `_OverrideColor`，是本轮实测到的原生事实，不足以做时间线载体）。
                        if (me != null) { me.IsOnFire = true; applied = true; }
                    }
                    catch (Exception e) { Log("FIRE " + stage + " ignite failed: " + e.Message); }
                }
                if (applied && me != null && me.IsOnFire && Time.unscaledTime >= clearAt)
                {
                    me.IsOnFire = false;
                    me.CurrentFireMeterValue = 0f;
                    cleared = true;
                }
                // 火表归零：燃烧的**可见**状态（IsOnFire + 游戏自己写的 flat 色）与火表无关，
                // 但火表满一格会让原生对玩家造成 0.5 点真实伤害，那样这条状态时间线就会改动本场景
                // 自己记账的伤害总量（runner 对四个槽位的 damageTaken 有硬断言）。夹具只把这条
                // 副作用按住，被观察的视觉与状态一字不改。
                if (applied && me != null && me.IsOnFire) me.CurrentFireMeterValue = 0f;
                string own = FirePaintFacts(me != null ? me.sprite : null, me);
                own += FireVfxFacts(me != null ? me.sprite : null, flameNames);
                if (firstOwn == "none") firstOwn = own;
                bool ownBurning = FireTinted(own) || LiveFlames(own) > 0;
                if (ownBurning)
                {
                    burned = true;
                    ownBurnFrames++;
                    if (ownWhileBurning == "none") ownWhileBurning = own;
                }
                lastOwn = own;
                if (role == "A" && Time.unscaledTime >= nextTimelineAt)
                {
                    // 权威自己的时间线（每半秒一条）：这一批的证据里要能直接看到"它烧了多久、
                    // 什么时候不烧了"，而不是只看到一个终值。
                    nextTimelineAt = Time.unscaledTime + 0.5f;
                    Log("FIRE " + stage + " authority t=" + LifeNumber(Time.unscaledTime - (until - window))
                        + " burning=" + (ownBurning ? 1 : 0) + " tint=" + FireTint(own)
                        + " flames=" + LiveFlames(own));
                }
                try
                {
                    // 覆盖写：File.Move 在目标已存在时会抛（Windows 语义），用它等于只写了第一帧，
                    // 而接收端会一直读那个"还没着火"的旧值。写临时文件再 Copy(overwrite) 才每帧都新。
                    File.WriteAllText(authorityFile + ".tmp", own);
                    File.Copy(authorityFile + ".tmp", authorityFile, true);
                    publishOk++;
                }
                // 读端开着同一个文件时 Copy 会抛（Windows 没有 Delete 共享），这一计数把它说清楚：
                // 读端读到旧值到底是产品没做，还是这条发布通道自己丢了帧。
                catch (Exception) { publishFail++; }
            }
            else
            {
                samples++;
                string want = ReadShared(authorityFile).Trim();
                GameObject ghost;
                int enabled, total;
                tk2dBaseSprite body = GhostBodyForSlot(0, out ghost, out enabled, out total);
                string mine = FirePaintFacts(body, null);
                mine += FireVfxFacts(body, flameNames);
                int wantFlames = LiveFlames(want);
                int mineFlames = LiveFlames(mine);
                string wantKey = FirePaintKey(want) + "#" + wantFlames;
                string mineKey = FirePaintKey(mine) + "#" + mineFlames;
                bool burning = FireTinted(want) || wantFlames > 0;
                if (burning) burnFrames++;
                if (burning && authorityFirstBurnAt == 0)
                    authorityFirstBurnAt = (long)(Time.unscaledTime * 1000f);
                if (mineKey != "none|none#0")
                {
                    ownTintedFrames++;
                    if (ownFirstTintAt == 0) ownFirstTintAt = (long)(Time.unscaledTime * 1000f);
                }
                // 延迟参照：接收端不可能在权威那一帧就变，但**变化之后**必须收敛到"权威 lagFrames 帧
                // 之前"的那个值。这是网络时间线的诚实合同：一边是逐帧读到的权威真值，另一边是隔网
                // 络按本 mod 自己的节拍过来的副本，两者永远差着一段传播时间；把参照延后这段，等于
                // 要求"该到的都到了、且没有停在旧值上"，而不是要求零延迟。
                // 两个采样序列都留满整个窗口（约 700 条），比较放在窗口结束后统一做：只有拿到
                // "权威从现在到 lagFrames 帧之前"的整段状态，才能判断这一端画的是不是其中出现过的
                // 一个值。早期版本把参照表按窗口大小裁剪，等于只比了头几条采样——那种"通过"是假的。
                history.Add(wantKey);
                mineHistory.Add(mineKey);
                lastMineKey = mineKey;
            }
            yield return null;
        }
        string finalKey = history.Count > 0 ? history[history.Count - 1] : "none|none#0";
        if (role != "A")
        {
            // 参照是一份由**另一个进程**每帧写一次的文件：权威在同一帧里先读自己的材质、后跑
            // `PlayerController.Update`（把 IsOnFire 变成 flat 色的是后者），再加上两个进程的帧序
            // 与调度，这份文件本身会落后它自己的材质一两帧。所以按"采样对采样"比，允许的窗口是
            // 双侧的：向后 lagFrames 帧（真实的网络传播），向前 leadFrames 帧（发布偏差，约 50ms，
            // 不是给产品的余量）。窗口外的任何一次不一致照常算失败，末帧另有收敛断言。
            int leadFrames = 3;
            int compared = 0;
            for (int i = 0; i < mineHistory.Count && i < history.Count; i++)
            {
                if (i < lagFrames) { warmingSamples++; continue; }
                compared++;
                int low = i - lagFrames;
                int high = Math.Min(history.Count - 1, i + leadFrames);
                bool matched = false;
                // 从"最新允许的那一条"往回扫：第一条命中的就是能解释这一帧的**最近**的权威状态，
                // 它的年龄才是这一端真实的滞后。反着扫永远命中窗口最老的那条，会把滞后一路报成
                // 窗口上限（一个只会骗自己的读数）。
                for (int j = high; j >= low; j--)
                    if (FirePaintSame(history[j], mineHistory[i]))
                    {
                        matched = true;
                        int age = i - j;
                        if (age > worstLagFrames) worstLagFrames = age;
                        break;
                    }
                if (matched) continue;
                mismatch++;
                if (firstMismatch == null)
                    firstMismatch = "role=" + role + " slot=0 sample=" + i
                        + " thisEnd[" + mineHistory[i] + "]"
                        + " authorityNow[" + history[i] + "]"
                        + " authorityOldest[" + history[low] + "]"
                        + " authorityNewestAllowed[" + history[high] + "]";
            }
            Log("FIRE " + stage + " role=" + role + " window samples=" + samples
                + " burnFrames=" + burnFrames + " ownTintedFrames=" + ownTintedFrames
                + " warming=" + warmingSamples + " compared=" + compared
                + " arrivalLagMs=" + (ownFirstTintAt != 0 ? (ownFirstTintAt - authorityFirstBurnAt) : -1)
                + " lag=" + lagFrames + "/" + leadFrames + " worstLagFrames=" + worstLagFrames
                + " finalThis[" + lastMineKey + "] finalAuthority["
                + finalKey + "] framesDifferingFromAuthority=" + mismatch);
            if (firstMismatch != null) Log("FIRE " + stage + " FIRST-MISMATCH " + firstMismatch);
            CheckProduct(burnFrames > 0 && ownTintedFrames > 0 && mismatch == 0
                && FirePaintSame(lastMineKey, finalKey),
                stage + " the burn state the authority's own body really carries (the material's own"
                + " _FlatColor / _OverrideColor and the authored flame objects around it) reaches the"
                + " body this end draws for slot 0 and, inside the propagation window (" + lagFrames
                + " frames back) plus the reference's own publication skew (" + leadFrames
                + " frames forward), matches the authority sample for sample and ends on the same"
                + " cleared state (burnSamples=" + burnFrames + " ownTinted=" + ownTintedFrames
                + " compared=" + compared + " worstLagFrames=" + worstLagFrames + " mismatching="
                + mismatch + " finalThis=" + lastMineKey + " finalAuthority="
                + finalKey + ", first mismatch: " + (firstMismatch ?? "none") + ")");
        }
        else
        {
            Log("FIRE " + stage + " role=A window own[first=" + firstOwn + "] burning["
                + ownWhileBurning + "] burned=" + (burned ? 1 : 0) + " cleared=" + (cleared ? 1 : 0)
                + " burnFrames=" + ownBurnFrames
                + " published=" + publishOk + "/" + publishFail + " last[" + lastOwn + "]");
            CheckProduct(applied && burned && cleared,
                stage + " the authority's own body really caught fire through the game's own player-fire"
                + " state (the flat colour it writes while IsOnFire and the authored flame objects"
                + " around it), and really stopped again (ignited=" + (applied ? 1 : 0)
                + " burned=" + (burned ? 1 : 0) + " cleared=" + (cleared ? 1 : 0) + ")");
        }
        yield return LifeBarrier(stage + "-done");
    }

    // ---- 13.5 "爆炸" 行 ----------------------------------------------------------------
    // 本版"死亡真的会炸"的原生链只有 OnDeathBehavior 家族的 ExplodeOnDeath（另外两个实现，
    // SpawnEnemyOnDeath / SpawnShardsOnDeath，属分裂行；BarrageModule 只被玩家协同
    // BarrageSynergyProcessor 使用，敌人死亡弹幕在本版**没有载体**，这条照实记）。这里先在各端
    // 自己的敌人数据库里把带组件的 prefab 找出来（资产事实逐端记录、不假设四端相同），宿主再用它
    // 做一次真实死亡：宿主那具身体跑原生链（爆炸真的发生、伤害归宿主），其余端记录自己画出了什么、
    // 以及有没有本地副作用（自己的玩家掉血 / 本地弹丸）。
    private sealed class ExplodeCarrier
    {
        public AIActor prefab;
        public string guid;
        public string enemyName;
        public string effectName = "none";
        public bool doDamage;
        public float damageToPlayer;
        public float damage;
        public float damageRadius = -1f;
    }

    // 实例/类型桥接读数（只记录）：产品对账循环"看不到地面掉落"时，先排除"夹具和产品
    // 不是同一个插件实例 / 不是同一份静态状态"这一层。用引用相等而不是名字相等。
    // 本端本局钱包的原始读数（只读原生字段，不经过本 mod 的账本）。
    private string WalletNow()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.carriedConsumables == null) return "none";
            return player.carriedConsumables.Currency.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error) { return "err:" + error.GetType().Name; }
    }

    private string walletAtBoss = "none";

    // 场上每个 CurrencyPickup 的原始状态（不套任何"算不算地面掉落"的过滤），加产品 worldCoins
    // 的逐条记录：用来判定接收端副本是"不存在"还是"存在但夹具的可见性过滤把它挡掉了"。
    private void LogCoinCandidates(Vector2 point)
    {
        int live = 0, meta = 0;
        try
        {
            int logged = 0;
            foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
            {
                live++;
                if (coin.IsMetaCurrency) meta++;
                if (logged >= 8) continue;
                logged++;
                DebrisObject debris = coin.GetComponent<DebrisObject>();
                bool triggered = false;
                try { triggered = debris != null && debris.HasBeenTriggered; } catch (Exception) { }
                Log("COIN-CAND role=" + role + " id=" + coin.PickupObjectId
                    + " meta=" + (coin.IsMetaCurrency ? 1 : 0)
                    + " active=" + (coin.gameObject.activeInHierarchy ? 1 : 0)
                    + " selfActive=" + (coin.gameObject.activeSelf ? 1 : 0)
                    + " enabled=" + (coin.enabled ? 1 : 0)
                    + " sprite=" + (coin.sprite != null ? (coin.sprite.enabled ? 1 : 0) : -1)
                    + " debris=" + (debris != null ? (triggered ? 2 : 1) : 0)
                    + " prevent=" + (coin.PreventPickup ? 1 : 0)
                    + " dist=" + Vector2.Distance(coin.transform.position, point)
                        .ToString("F1", CultureInfo.InvariantCulture)
                    + " pos=" + coin.transform.position);
            }
            IDictionary coins = Map("worldCoins");
            int recorded = 0;
            if (coins != null)
            {
                foreach (DictionaryEntry entry in coins)
                {
                    object world = entry.Value;
                    if (world == null || recorded >= 8) continue;
                    recorded++;
                    Type type = world.GetType();
                    const BindingFlags inner = BindingFlags.Instance | BindingFlags.Public;
                    FieldInfo idField = type.GetField("pickupObjectId", inner);
                    FieldInfo phaseField = type.GetField("phase", inner);
                    FieldInfo metaField = type.GetField("isMeta", inner);
                    FieldInfo pickupField = type.GetField("pickup", inner);
                    FieldInfo posField = type.GetField("position", inner);
                    object pickupValue = pickupField != null ? pickupField.GetValue(world) : null;
                    Log("COIN-RECORD role=" + role + " coinId=" + entry.Key
                        + " pickupId=" + (idField != null ? idField.GetValue(world).ToString() : "?")
                        + " phase=" + (phaseField != null ? phaseField.GetValue(world).ToString() : "?")
                        + " isMeta=" + (metaField != null ? metaField.GetValue(world).ToString() : "?")
                        + " pickupNull=" + (pickupValue == null ? 1 : 0)
                        + " pos=" + (posField != null ? posField.GetValue(world).ToString() : "?"));
                }
            }
        }
        catch (Exception error) { Log("COIN-CAND failed role=" + role + ": " + error.Message); }
        Log("COIN-CAND role=" + role + " total=" + live + " meta=" + meta);
    }

    // ---- 元货币拾取探针（R10.3 带掉落行 · 可拾取面）--------------------------------
    // 原生对元货币的结算是 `GameStatsManager.RegisterStatChange(TrackedStats.META_CURRENCY, v)`
    // （decompiled/CurrencyPickup.cs:126），本局钱包 `carriedConsumables.Currency` 与它无关；
    // 所以探针的 oracle 是"档案统计 +value、本局钱包不变、四端实体同帧消失"。
    private int MetaCoinCount()
    {
        int count = 0;
        try
        {
            foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
                if (coin != null && coin.IsMetaCurrency && coin.gameObject.activeInHierarchy) count++;
        }
        catch (Exception) { }
        return count;
    }

    private bool FindMetaCoin(out Vector2 position)
    {
        position = Vector2.zero;
        float best = float.MaxValue;
        bool found = false;
        try
        {
            foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
            {
                if (coin == null || !coin.IsMetaCurrency || !coin.gameObject.activeInHierarchy) continue;
                Vector2 at = coin.transform.position;
                float distance = ((Vector2)GameManager.Instance.PrimaryPlayer.transform.position - at).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                position = at;
                found = true;
            }
        }
        catch (Exception) { }
        return found;
    }

    // 币面值：探针只读原生字段，不替产品估价。
    private int MetaCoinTotalValue()
    {
        int total = 0;
        try
        {
            foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
                if (coin != null && coin.IsMetaCurrency && coin.gameObject.activeInHierarchy)
                    total += coin.currencyValue;
        }
        catch (Exception) { }
        return total;
    }

    private string MetaStatNow()
    {
        try
        {
            if (!GameStatsManager.HasInstance) return "none";
            return Mathf.RoundToInt(GameStatsManager.Instance
                .GetPlayerStatValue(TrackedStats.META_CURRENCY)).ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error) { return "err:" + error.GetType().Name; }
    }

    private IEnumerator MetaCollectStage()
    {
        int startCount = MetaCoinCount();
        int startValue = MetaCoinTotalValue();
        string startWallet = WalletNow();
        string startStat = MetaStatNow();
        long claimsSentBefore = FieldOr<long>("metaCoinClaimsSent", -1L);
        long claimsServedBefore = FieldOr<long>("metaCoinClaimsServed", -1L);
        Log("META-COLLECT role=" + role + " begin id=" + role + " coins=" + startCount
            + " value=" + startValue + " wallet=" + startWallet + " stat=" + startStat
            + " claimsSent=" + claimsSentBefore + " claimsServed=" + claimsServedBefore);
        yield return LifeBarrier("meta-collect-start");
        if (role == "B" && startCount > 0)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Vector2 target;
            if (FindMetaCoin(out target))
            {
                player.WarpToPoint(target + new Vector2(0f, 4.0f), false, true);
                yield return LifeDelay("meta-collect-approach", 0.6f);
            }
            // 一枚一枚真的走过去（每一枚都会各自触发一次原生拾取与一次 claim）。
            for (int leg = 0; leg < 6; leg++)
            {
                if (!FindMetaCoin(out target)) break;
                player.ForceMoveToPoint(target, 0f, 0.9f);
                yield return LifeDelay("meta-collect-leg", 1f);
            }
        }
        float until = Time.unscaledTime + 25f;
        while (Time.unscaledTime < until && MetaCoinCount() > 0) yield return null;
        yield return LifeBarrier("meta-collect-done");
        int endCount = MetaCoinCount();
        string endWallet = WalletNow();
        string endStat = MetaStatNow();
        long claimsSent = FieldOr<long>("metaCoinClaimsSent", -1L);
        long claimsServed = FieldOr<long>("metaCoinClaimsServed", -1L);
        Log("META-COLLECT role=" + role + " done id=" + role + " coins=" + endCount
            + " wallet=" + endWallet + " stat=" + endStat
            + " claimsSent=" + claimsSent + " claimsServed=" + claimsServed
            + " startCoins=" + startCount + " startValue=" + startValue);
        if (startCount > 0)
        {
            CheckProduct(endCount == 0,
                "every meta coin the world showed is gone on " + role + " after one end collected it (left="
                + endCount + ")");
            CheckProduct(endWallet == startWallet,
                "the run wallet is untouched by meta currency on " + role + " (" + startWallet + " -> "
                + endWallet + ")");
            if (role == "B")
            {
                int delta = -1;
                int.TryParse(startStat, NumberStyles.Integer, CultureInfo.InvariantCulture, out delta);
                int final = -1;
                int.TryParse(endStat, NumberStyles.Integer, CultureInfo.InvariantCulture, out final);
                CheckProduct(delta >= 0 && final - delta == startValue,
                    "the collector's native META_CURRENCY stat grew by every coin it took on " + role
                    + " (+" + (final - delta) + " for the world's " + startValue + ")");
                CheckProduct(claimsSent - claimsSentBefore >= 1,
                    "the meta pickup went through the claim path on " + role + " (sent="
                    + (claimsSent - claimsSentBefore) + ")");
            }
            if (role == "A")
                CheckProduct(claimsServed - claimsServedBefore >= 1,
                    "the host served the meta claim without an income commit on " + role + " (served="
                    + (claimsServed - claimsServedBefore) + ")");
        }
        else Log("META-COLLECT role=" + role + " skipped: no meta coin in this world");
    }

    private void LogSweepBridge(string at)
    {
        try
        {
            EtgMultiplayer.EtgMultiplayerPlugin live = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
            FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                .GetField("groundLootTracePath", BindingFlags.Static | BindingFlags.Public);
            object path = field != null ? field.GetValue(null) : null;
            long sweeps = 0;
            try
            {
                FieldInfo sweepField = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                    .GetField("groundLootSweeps", BindingFlags.Instance | BindingFlags.NonPublic);
                if (sweepField != null && live != null)
                    sweeps = Convert.ToInt64(sweepField.GetValue(live));
            }
            catch (Exception) { }
            Log("SWEEP-BRIDGE at=" + at
                + " modNull=" + (mod == null ? 1 : 0)
                + " instNull=" + (live == null ? 1 : 0)
                + " same=" + (mod != null && ReferenceEquals(mod, live) ? 1 : 0)
                + " modHash=" + (mod != null
                    ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(mod) : -1)
                + " instHash=" + (live != null
                    ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(live) : -1)
                + " pathField=" + (field != null ? 1 : 0)
                + " pathValue=" + (path == null ? "null" : path.ToString())
                + " sweeps=" + sweeps
                + " modAsm=" + (mod != null ? mod.GetType().Assembly.Location : "n/a")
                + " instAsm=" + typeof(EtgMultiplayer.EtgMultiplayerPlugin).Assembly.Location);
        }
        catch (Exception error) { Log("SWEEP-BRIDGE failed at=" + at + ": " + error.Message); }
    }

    private ExplodeCarrier FindExplodingEnemyPrefab(string stage)
    {
        ExplodeCarrier best = null;
        int scanned = 0, withDeathBehaviour = 0, withExplode = 0, withEffect = 0, splitters = 0, sharders = 0;
        try
        {
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                AIActor prefab = null;
                try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                catch (Exception) { }
                if (prefab == null) continue;
                scanned++;
                ExplodeOnDeath explode = prefab.GetComponentInChildren<ExplodeOnDeath>(true);
                SpawnEnemyOnDeath split = prefab.GetComponentInChildren<SpawnEnemyOnDeath>(true);
                SpawnShardsOnDeath shards = prefab.GetComponentInChildren<SpawnShardsOnDeath>(true);
                if (explode == null && split == null && shards == null) continue;
                withDeathBehaviour++;
                if (split != null) splitters++;
                if (shards != null) sharders++;
                if (explode == null) continue;
                withExplode++;
                ExplosionData data = explode.explosionData;
                string effect = data != null && data.effect != null ? data.effect.name : "none";
                if (effect != "none") withEffect++;
                Log("DEATH-EXPLODE asset candidate role=" + role + " name=" + prefab.name
                    + " guid=" + entry.myGuid + " effect=" + effect
                    + " doDamage=" + (data != null && data.doDamage ? 1 : 0)
                    + " damageToPlayer=" + (data != null
                        ? data.damageToPlayer.ToString("F2", CultureInfo.InvariantCulture) : "?")
                    + " damage=" + (data != null
                        ? data.damage.ToString("F2", CultureInfo.InvariantCulture) : "?")
                    + " radius=" + (data != null
                        ? data.damageRadius.ToString("F2", CultureInfo.InvariantCulture) : "?")
                    + " deathType=" + (int)explode.deathType
                    + " preDelay=" + explode.preDeathDelay.ToString("F2", CultureInfo.InvariantCulture)
                    + " chain=" + (explode.LinearChainExplosion ? 1 : 0)
                    + " chainCount=" + explode.ChainNumExplosions
                    + " chainDist=" + explode.ChainDistance.ToString("F1", CultureInfo.InvariantCulture)
                    + " bossTab=" + (entry.isInBossTab ? 1 : 0) + " normal=" + (entry.isNormalEnemy ? 1 : 0));
                // 只挑"爆炸真的带 VFX、且不是 Boss 表里的"那一支做载体：没有 effect 的爆炸在本进程
                // 什么都画不出来，用它做 oracle 等于把"不可观测"当成"通过"。
                if (best == null && effect != "none" && !entry.isInBossTab)
                {
                    best = new ExplodeCarrier();
                    best.prefab = prefab;
                    best.guid = entry.myGuid;
                    best.enemyName = prefab.name;
                    best.effectName = effect;
                    best.doDamage = data != null && data.doDamage;
                    best.damageToPlayer = data != null ? data.damageToPlayer : 0f;
                    best.damage = data != null ? data.damage : 0f;
                    best.damageRadius = data != null ? data.damageRadius : -1f;
                }
            }
        }
        catch (Exception error) { Log("DEATH-EXPLODE asset scan failed role=" + role + ": " + error.Message); }
        Log("DEATH-EXPLODE asset scan role=" + role + " scanned=" + scanned + " withDeathBehaviour="
            + withDeathBehaviour + " withExplode=" + withExplode + " withEffect=" + withEffect
            + " splitters=" + splitters + " sharders=" + sharders
            + " carrier=" + (best != null ? best.enemyName : "none"));
        return best;
    }

    // 名字前缀计数的 VFX 读数。表现对象可能是 tk2d 精灵、粒子系统或别的池化对象，而粒子类型在本
    // 夹具的引用集里没有（独立 Unity 模块），所以按 GameObject 的 Transform 数——那是所有表现对象
    // 都有的东西，也不会把"某一种表示"当成全部。"命中位置附近"与"全场任意位置"分开记：前者证明
    // 它出现在死亡点，后者防止把别处的同类效果算进这一条。
    private static int CountNamedVfx(string namePrefix, Vector2 point, float radius)
    {
        if (string.IsNullOrEmpty(namePrefix) || namePrefix == "none") return 0;
        int count = 0;
        float limit = radius * radius;
        try
        {
            foreach (Transform transform in UnityEngine.Object.FindObjectsOfType<Transform>())
            {
                if (transform == null || transform.gameObject == null) continue;
                if (!transform.gameObject.name.StartsWith(namePrefix, StringComparison.Ordinal)) continue;
                if (radius >= 0f && ((Vector2)transform.position - point).sqrMagnitude > limit) continue;
                count++;
            }
        }
        catch (Exception) { }
        return count;
    }

    // 任一处的最近实例的位置：只用来记录"这一端到底把爆炸画在哪儿"，供证据里对账，不参与判据。
    private static string NearestNamedVfxPosition(string namePrefix)
    {
        string best = "none";
        float bestDistance = float.MaxValue;
        try
        {
            foreach (Transform transform in UnityEngine.Object.FindObjectsOfType<Transform>())
            {
                if (transform == null || transform.gameObject == null) continue;
                if (!transform.gameObject.name.StartsWith(namePrefix, StringComparison.Ordinal)) continue;
                float distance = ((Vector2)transform.position).sqrMagnitude;
                if (distance <= bestDistance)
                {
                    bestDistance = distance;
                    best = transform.position.ToString("F1");
                }
            }
        }
        catch (Exception) { }
        return best;
    }

    private static string NearestNamedVfx(string namePrefix, Vector2 point, float radius)
    {
        string best = "none";
        float bestDistance = radius < 0f ? float.MaxValue : radius * radius;
        try
        {
            foreach (Transform transform in UnityEngine.Object.FindObjectsOfType<Transform>())
            {
                if (transform == null || transform.gameObject == null) continue;
                if (!transform.gameObject.name.StartsWith(namePrefix, StringComparison.Ordinal)) continue;
                float distance = ((Vector2)transform.position - point).sqrMagnitude;
                if (distance <= bestDistance) { bestDistance = distance; best = transform.gameObject.name; }
            }
        }
        catch (Exception) { }
        return best;
    }

    // 本进程里"敌人自己发射的弹丸"的数量与样例名：副本身上的死亡链若在本地跑起来，会在这里留下
    // 痕迹（原生链的子弹 owner 是那具身体）。宿主自己那条链的子弹由原生生成，同样被记下来。
    private static int EnemyOwnedProjectiles(out string sample)
    {
        sample = "none";
        int count = 0;
        try
        {
            foreach (Projectile projectile in UnityEngine.Object.FindObjectsOfType<Projectile>())
            {
                if (projectile == null || projectile.Owner == null) continue;
                GameActor owner = projectile.Owner;
                if (owner is PlayerController) continue;
                if (!(owner is AIActor)) continue;
                count++;
                if (sample == "none")
                    sample = owner.name + ":" + (projectile.gameObject != null ? projectile.gameObject.name : "?");
            }
        }
        catch (Exception) { }
        return count;
    }

    private float PlayerHealthOf()
    {
        try
        {
            PlayerController controller = GameManager.Instance.PrimaryPlayer;
            if (controller == null || controller.healthHaver == null) return -1f;
            return controller.healthHaver.GetCurrentHealth();
        }
        catch (Exception) { return -1f; }
    }

    // 爆炸行的四端观测。宿主在**离自己玩家最远、靠近一个远端队友**的位置让载体敌人死亡：宿主那条
    // 链的爆炸因此（在权威世界里）伤不到任何真实玩家，而"某个端偷偷跑了原生爆炸"会立刻在它自己的
    // 玩家血量上留下痕迹——两个方向都能被这一条读数分开。
    private IEnumerator DeathExplodeStage(string stage)
    {
        yield return LifeBarrier(stage + "-ready");
        string factsFile = Path.Combine(root, stage + "-host-A.tsv");
        ExplodeCarrier carrier = FindExplodingEnemyPrefab(stage);
        AIActor spawned = null;
        Vector2 deathPoint = Vector2.zero;
        Vector2 publishedPoint = new Vector2(-9999f, -9999f);
        bool killed = false;
        // Unity 的"假 null"：载体被它自己的死亡清理销毁之后，同一个引用读起来就是 null，所以"到底
        // 生成过没有"必须在生成的当帧就记成一个普通 bool，不能事后拿引用来判。
        bool didSpawn = false;
        float hostHealthBefore = -1f;
        string hostSample = "none";
        if (role == "A")
        {
            Vector2 point = Vector2.zero;
            bool havePoint = false;
            try
            {
                IDictionary players = Map("remotePlayers");
                PlayerController me = GameManager.Instance.PrimaryPlayer;
                foreach (DictionaryEntry pair in players)
                {
                    object peer = pair.Value;
                    if (peer == null) continue;
                    Vector3 net = Value<Vector3>(peer, "netPos");
                    Vector2 candidate = new Vector2(net.x, net.y) + new Vector2(2.5f, 0f);
                    if (me != null && (candidate - (Vector2)me.transform.position).sqrMagnitude < 36f) continue;
                    point = candidate;
                    havePoint = true;
                    break;
                }
            }
            catch (Exception error) { Log("DEATH-EXPLODE point failed: " + error.Message); }
            if (!havePoint)
            {
                PlayerController me = GameManager.Instance.PrimaryPlayer;
                if (me != null) point = (Vector2)me.transform.position + new Vector2(8f, 0f);
            }
            deathPoint = point;
            hostHealthBefore = PlayerHealthOf();
            if (carrier != null)
            {
                try
                {
                    spawned = AIActor.Spawn(carrier.prefab, point, GameManager.Instance.Dungeon.data.Entrance,
                        false, AIActor.AwakenAnimationType.Default, false);
                    didSpawn = spawned != null;
                    if (didSpawn && spawned.healthHaver != null)
                    {
                        spawned.healthHaver.PreventAllDamage = false;
                        killed = true;
                    }
                }
                catch (Exception error) { Log("DEATH-EXPLODE spawn failed: " + error.Message); }
            }
            Log("DEATH-EXPLODE " + stage + " host spawn carrier="
                + (carrier != null ? carrier.enemyName + " guid=" + carrier.guid : "none")
                + " effect=" + (carrier != null ? carrier.effectName : "none")
                + " point=" + point.ToString("F1") + " spawned=" + (didSpawn ? 1 : 0)
                + " hpBefore=" + hostHealthBefore.ToString("F2", CultureInfo.InvariantCulture));
            try
            {
                // 死亡点必须一起发布：这次死的是**敌人**，接收端并没有"slot 0 玩家"这个锚点可用
                // （slot 0 是主机自己那具身体，跟这次死亡无关）。发布的是宿主自己那条链爆炸的那一点。
                File.WriteAllText(factsFile + ".tmp",
                    (carrier != null ? carrier.effectName : "none") + "|"
                    + point.x.ToString("F3", CultureInfo.InvariantCulture) + "|"
                    + point.y.ToString("F3", CultureInfo.InvariantCulture));
                File.Copy(factsFile + ".tmp", factsFile, true);
            }
            catch (Exception) { }
            yield return LifeDelay(stage + "-spawned", 0.6f);
            // 原生链炸的是**死亡当帧的命中框中心**（`ExplodeOnDeath.OnTrigger` 传的就是它），不是生成点：
            // 浮动敌人在这 0.6 秒里会漂，用生成点当参照会把"画在对的地方"判成没画（本轮实测就是这样）。
            if (spawned != null && spawned.specRigidbody != null)
            {
                try { deathPoint = spawned.specRigidbody.GetUnitCenter(ColliderType.HitBox); }
                catch (Exception) { }
                try
                {
                    File.WriteAllText(factsFile + ".tmp",
                        (carrier != null ? carrier.effectName : "none") + "|"
                        + deathPoint.x.ToString("F3", CultureInfo.InvariantCulture) + "|"
                        + deathPoint.y.ToString("F3", CultureInfo.InvariantCulture));
                    File.Copy(factsFile + ".tmp", factsFile, true);
                }
                catch (Exception) { }
            }
            if (spawned != null && spawned.healthHaver != null)
            {
                try
                {
                    // 原生死亡链的入口：HealthHaver.ApplyDamage -> Die -> OnDeath -> ExplodeOnDeath。
                    spawned.healthHaver.ApplyDamage(99999f, Vector2.zero, "life-death-probe",
                        CoreDamageTypes.None, DamageCategory.Normal);
                }
                catch (Exception error) { Log("DEATH-EXPLODE kill failed: " + error.Message); }
            }
        }
        else
        {
            // 接收端从宿主发布的文件里读这次死亡用的爆炸 VFX 名（它自己那份 prefab 里同名资产），
            // 死亡点由宿主在日志里给出，接收端用自己的副本位置代替（每端画的都是同一具身体）。
            string published = "";
            for (int i = 0; i < 300; i++)
            {
                published = ReadShared(factsFile).Trim();
                if (published.IndexOf('|') >= 0) break;
                yield return null;
            }
            // 注意：接收端的 `carrier` 是**本端自己扫描**的结果（四端数据库一致，但它不是 null），
            // 所以这里不能再用"carrier == null"当条件——那个条件会让死亡点整段解析被跳过（本批实测
            // 就是栽在这上面：发布点一直是哨兵值，near 计数永远为 0）。
            if (published.IndexOf('|') >= 0)
            {
                string[] parts = published.Split('|');
                if (carrier == null)
                {
                    carrier = new ExplodeCarrier();
                    carrier.effectName = parts[0];
                }
                float px, py;
                if (parts.Length >= 3
                    && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                    && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                {
                    deathPoint = new Vector2(px, py);
                    publishedPoint = deathPoint;
                }
            }
        }
        float window = 5f;
        float until = Time.unscaledTime + window;
        int samples = 0, vfxNear = 0, vfxAnywhere = 0, bullets = 0;
        float healthBefore = PlayerHealthOf();
        float healthWorst = healthBefore;
        string firstNear = "none", firstBullet = "none", vfxSeenAt = "none";
        // 两条**分开**的产品事实：这条终态在线上真的带了"爆炸"这件事（flag），以及本端真的把这份
        // 表现跑起来了（vfx/miss）。只看"附近有没有出现过这个名字的 VFX"分不开"产品送到了"和
        // "碰巧画了"；只看计数器又证明不了画在哪儿。
        long explodeFlagsBefore = FieldOr<long>("deathExplosionFlagsSeen", -1L);
        long explodeSpawnBefore = FieldOr<long>("deathExplosionVfxSpawned", -1L);
        long explodeMissBefore = FieldOr<long>("deathExplosionVfxMissing", -1L);
        while (Time.unscaledTime < until)
        {
            samples++;
            Vector2 point = deathPoint;
            string effect = carrier != null ? carrier.effectName : "none";
            // 半径 6：接收端把爆炸画在**它自己那具副本**的位置上（`PresentDeathExplosion` 用的是
            // `specRigidbody.GetUnitCenter(HitBox)`），而副本位置来自 10Hz 的姿态流——浮动敌人在死亡
            // 前一瞬的位移会让两边差出一两个单位（本轮实测 C 端 `spawned=1 vfxAnywhere=1 vfxNear=0`
            // 就是这种差，不是没画）。6 个单位仍然把爆炸钉在"死亡现场"这一带（房间尺度远大于此），
            // 而 anywhere 计数继续守住"画到别处去了"这条。
            int near = CountNamedVfx(effect, point, 6f);
            int anywhere = CountNamedVfx(effect, Vector2.zero, -1f);
            if (near > vfxNear) vfxNear = near;
            if (anywhere > vfxAnywhere) vfxAnywhere = anywhere;
            if (firstNear == "none" && near > 0) firstNear = NearestNamedVfx(effect, point, 6f);
            if (vfxSeenAt == "none" && anywhere > 0) vfxSeenAt = NearestNamedVfxPosition(effect);
            string sample;
            int enemyBullets = EnemyOwnedProjectiles(out sample);
            if (enemyBullets > bullets)
            {
                bullets = enemyBullets;
                if (firstBullet == "none") firstBullet = sample;
            }
            float health = PlayerHealthOf();
            if (health >= 0f && (healthWorst < 0f || health < healthWorst)) healthWorst = health;
            yield return null;
        }
        float healthAfter = PlayerHealthOf();
        float lost = healthBefore >= 0f && healthAfter >= 0f ? healthBefore - healthAfter : 0f;
        long explodeFlags = FieldOr<long>("deathExplosionFlagsSeen", -1L) - explodeFlagsBefore;
        long explodeSpawned = FieldOr<long>("deathExplosionVfxSpawned", -1L) - explodeSpawnBefore;
        long explodeMissed = FieldOr<long>("deathExplosionVfxMissing", -1L) - explodeMissBefore;
        Log("DEATH-EXPLODE " + stage + " role=" + role + " window samples=" + samples
            + " flagsSeen=" + explodeFlags + " spawned=" + explodeSpawned + " missed=" + explodeMissed
            + " carrier=" + (carrier != null ? carrier.enemyName + "/" + carrier.effectName : "none")
            + " vfxNear=" + vfxNear + " vfxAnywhere=" + vfxAnywhere
            + " firstNear=" + firstNear + " enemyBullets=" + bullets
            + " deathPoint=" + publishedPoint.ToString("F1") + " vfxSeenAt=" + vfxSeenAt
            + " firstBullet=" + firstBullet
            + " hpBefore=" + healthBefore.ToString("F2", CultureInfo.InvariantCulture)
            + " hpAfter=" + healthAfter.ToString("F2", CultureInfo.InvariantCulture)
            + " hpLost=" + lost.ToString("F2", CultureInfo.InvariantCulture)
            + " hostSpawned=" + (role == "A" ? (didSpawn ? 1 : 0) : -1)
            + " hostKilled=" + (role == "A" ? (killed ? 1 : 0) : -1)
            + " hostHpBefore=" + (role == "A"
                ? hostHealthBefore.ToString("F2", CultureInfo.InvariantCulture) : "-")
            + " hostSample=" + hostSample);
        if (role == "A")
        {
            // 宿主半边：载体真的生成了、真的死了，而且原生链的爆炸真的在死亡点画出了 VFX。
            CheckProduct(didSpawn && killed && vfxNear > 0,
                stage + " the authority's own death chain really exploded: the carrier died natively and"
                + " its own explosion VFX appeared at the death point (spawned=" + (didSpawn ? 1 : 0)
                + " vfxNear=" + vfxNear + " effect=" + (carrier != null ? carrier.effectName : "none")
                + " first=" + firstNear + ")");
        }
        else
        {
            // 接收端半边（本批的反例就在这一条上）：同一具身体在权威世界炸了，这一端必须画出同一个
            // 爆炸的**表现**，但绝不能有本地副作用。
            CheckProduct(explodeFlags > 0,
                stage + " the terminal this end received really carried the explosion fact the"
                + " authority's own chain ran (flagsSeen=" + explodeFlags + " spawned=" + explodeSpawned
                + " missed=" + explodeMissed + ")");
            CheckProduct(vfxNear > 0,
                stage + " the explosion the authority's own chain ran is presented on this end too:"
                + " the same effect appears at the body this end draws (vfxNear=" + vfxNear
                + " anywhere=" + vfxAnywhere + " first=" + firstNear
                + " spawned=" + explodeSpawned + " missed=" + explodeMissed
                + " effect=" + (carrier != null ? carrier.effectName : "none") + ")");
            CheckProduct(lost <= 0f,
                stage + " presenting the authority's explosion does not damage this end's own player"
                + " (hpBefore=" + healthBefore.ToString("F2", CultureInfo.InvariantCulture)
                + " hpAfter=" + healthAfter.ToString("F2", CultureInfo.InvariantCulture)
                + " lost=" + lost.ToString("F2", CultureInfo.InvariantCulture) + ")");
            CheckProduct(bullets == 0,
                stage + " the authority's death chain spawns no bullets on this end"
                + " (enemyBullets=" + bullets + " first=" + firstBullet + ")");
        }
        yield return LifeBarrier(stage + "-done");
    }

    // ---- 13.5 "分裂" 行 ----------------------------------------------------------------
    // 本版的分裂链是 OnDeathBehavior 家族的 SpawnEnemyOnDeath（扫描里 12 个敌人带它）。它生成的是
    // **真敌人**（原生 SpawnEnemies → 真正的 AIActor，有自己的 guid/生命/AI/掉落），所以这一行的
    // 合同不是"画一个表现"，而是"同一个子代实体在每一端都恰好出现一次、身份一致、不由客户端自己掷骰子"。
    // 探针要能把三种情况分开：宿主生成的真子代、接收端画出来的副本、以及客户端**本地自己长出来**的
    // （那就是缺陷，因为掷骰子的权利在权威手里）。
    private sealed class SplitCarrier
    {
        public AIActor prefab;
        public string guid;
        public string enemyName;
        public string childGuid = "none";
        public int minCount = 1;
        public int maxCount = 1;
        public float chance = 0f;
        public string spawnVfx = "none";
        public float generations = 0f;
        public bool dropsLoot;
    }

    private SplitCarrier FindSplittingEnemyPrefab(string stage)
    {
        SplitCarrier best = null;
        int scanned = 0, splitters = 0, withGuids = 0, guaranteed = 0;
        try
        {
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                AIActor prefab = null;
                try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                catch (Exception) { }
                if (prefab == null) continue;
                scanned++;
                SpawnEnemyOnDeath split = prefab.GetComponentInChildren<SpawnEnemyOnDeath>(true);
                if (split == null) continue;
                splitters++;
                string child = split.enemyGuidsToSpawn != null && split.enemyGuidsToSpawn.Length > 0
                    ? split.enemyGuidsToSpawn[0] : "none";
                if (child == "none") continue;
                withGuids++;
                // 只在"必定触发、至少一个、非 Boss"的候选里挑载体：`chanceToSpawn < 1` 的载体可能这一轮
                // 一个子代都不生成，用它做 oracle 就是把随机当成失败。
                bool usable = split.chanceToSpawn >= 1f && split.minSpawnCount >= 1 && !entry.isInBossTab;
                if (usable) guaranteed++;
                Log("DEATH-SPLIT asset candidate role=" + role + " name=" + prefab.name
                    + " guid=" + entry.myGuid + " child=" + child
                    + " min=" + split.minSpawnCount + " max=" + split.maxSpawnCount
                    + " chance=" + split.chanceToSpawn.ToString("F2", CultureInfo.InvariantCulture)
                    + " vfx=" + (string.IsNullOrEmpty(split.spawnVfx) ? "none" : split.spawnVfx)
                    + " generations=" + split.guaranteedSpawnGenerations
                        .ToString("F1", CultureInfo.InvariantCulture)
                    + " dropsLoot=" + (split.spawnsCanDropLoot ? 1 : 0)
                    + " deathType=" + (int)split.deathType
                    + " bossTab=" + (entry.isInBossTab ? 1 : 0) + " usable=" + (usable ? 1 : 0));
                if (best == null && usable)
                {
                    best = new SplitCarrier();
                    best.prefab = prefab;
                    best.guid = entry.myGuid;
                    best.enemyName = prefab.name;
                    best.childGuid = child;
                    best.minCount = split.minSpawnCount;
                    best.maxCount = split.maxSpawnCount;
                    best.chance = split.chanceToSpawn;
                    best.spawnVfx = string.IsNullOrEmpty(split.spawnVfx) ? "none" : split.spawnVfx;
                    best.generations = split.guaranteedSpawnGenerations;
                    best.dropsLoot = split.spawnsCanDropLoot;
                }
            }
        }
        catch (Exception error) { Log("DEATH-SPLIT asset scan failed role=" + role + ": " + error.Message); }
        Log("DEATH-SPLIT asset scan role=" + role + " scanned=" + scanned + " splitters=" + splitters
            + " withGuids=" + withGuids + " guaranteed=" + guaranteed
            + " carrier=" + (best != null ? best.enemyName : "none"));
        return best;
    }

    // 死亡点附近"某些身体"的读数，按身份分三类：宿主/本进程本地生成的真身体（prefab 原名）、
    // 本 mod 的副本（`EtgmEnemy_<id>`），以及两者之外的同 guid 身体（不该存在，记下来）。
    private static int CountChildrenNear(string childGuid, Vector2 point, float radius,
        out int replicas, out int unnamed, out string names)
    {
        replicas = 0;
        unnamed = 0;
        names = "none";
        int total = 0;
        float limit = radius * radius;
        // radius <= 0 = 不限距离（`CountFlames`/`CountNamedVfx` 的同一约定）。这里原先没有这条，
        // 传 -1 只会把"任意位置"变成"1 单位以内"——本轮实测 A 端 `childrenNear=1 childrenAnywhere=0`
        // 就是这么来的假读数，两边含义刚好反过来。
        bool anywhere = radius <= 0f;
        try
        {
            foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
            {
                if (actor == null || actor.gameObject == null) continue;
                if (actor.EnemyGuid != childGuid) continue;
                if (!anywhere && ((Vector2)actor.transform.position - point).sqrMagnitude > limit) continue;
                total++;
                string name = actor.gameObject.name;
                if (name.StartsWith("EtgmEnemy_", StringComparison.Ordinal))
                {
                    replicas++;
                    if (names == "none") names = name;
                    else names += "," + name;
                }
                else unnamed++;
            }
        }
        catch (Exception) { }
        return total;
    }

    private IEnumerator DeathSplitStage(string stage)
    {
        yield return LifeBarrier(stage + "-ready");
        SplitCarrier carrier = FindSplittingEnemyPrefab(stage);
        string factsFile = Path.Combine(root, stage + "-host-A.tsv");
        AIActor spawned = null;
        bool didSpawn = false, killed = false;
        Vector2 deathPoint = Vector2.zero;
        Vector2 publishedPoint = new Vector2(-9999f, -9999f);
        if (role == "A")
        {
            Vector2 point = Vector2.zero;
            bool havePoint = false;
            try
            {
                IDictionary players = Map("remotePlayers");
                PlayerController me = GameManager.Instance.PrimaryPlayer;
                foreach (DictionaryEntry pair in players)
                {
                    object peer = pair.Value;
                    if (peer == null) continue;
                    Vector3 net = Value<Vector3>(peer, "netPos");
                    Vector2 candidate = new Vector2(net.x, net.y) + new Vector2(3.5f, 0f);
                    if (me != null && (candidate - (Vector2)me.transform.position).sqrMagnitude < 36f) continue;
                    point = candidate;
                    havePoint = true;
                    break;
                }
            }
            catch (Exception error) { Log("DEATH-SPLIT point failed: " + error.Message); }
            if (!havePoint)
            {
                PlayerController me = GameManager.Instance.PrimaryPlayer;
                if (me != null) point = (Vector2)me.transform.position + new Vector2(8f, 0f);
            }
            deathPoint = point;
            if (carrier != null)
            {
                try
                {
                    spawned = AIActor.Spawn(carrier.prefab, point, GameManager.Instance.Dungeon.data.Entrance,
                        false, AIActor.AwakenAnimationType.Default, false);
                    didSpawn = spawned != null;
                    if (didSpawn && spawned.healthHaver != null)
                    {
                        spawned.healthHaver.PreventAllDamage = false;
                        killed = true;
                    }
                }
                catch (Exception error) { Log("DEATH-SPLIT spawn failed: " + error.Message); }
            }
            Log("DEATH-SPLIT " + stage + " host carrier="
                + (carrier != null ? carrier.enemyName + " child=" + carrier.childGuid
                    + " min=" + carrier.minCount + " max=" + carrier.maxCount : "none")
                + " point=" + point.ToString("F1") + " spawned=" + (didSpawn ? 1 : 0));
            try
            {
                File.WriteAllText(factsFile + ".tmp",
                    (carrier != null ? carrier.childGuid : "none") + "|"
                    + (carrier != null ? carrier.minCount : 0) + "|"
                    + point.x.ToString("F3", CultureInfo.InvariantCulture) + "|"
                    + point.y.ToString("F3", CultureInfo.InvariantCulture));
                File.Copy(factsFile + ".tmp", factsFile, true);
            }
            catch (Exception) { }
            yield return LifeDelay(stage + "-spawned", 0.6f);
            if (spawned != null && spawned.healthHaver != null)
            {
                try
                {
                    spawned.healthHaver.ApplyDamage(99999f, Vector2.zero, "life-split-probe",
                        CoreDamageTypes.None, DamageCategory.Normal);
                }
                catch (Exception error) { Log("DEATH-SPLIT kill failed: " + error.Message); }
            }
        }
        else
        {
            string published = "";
            for (int i = 0; i < 300; i++)
            {
                published = ReadShared(factsFile).Trim();
                if (published.IndexOf('|') >= 0) break;
                yield return null;
            }
            if (published.IndexOf('|') >= 0)
            {
                string[] parts = published.Split('|');
                if (carrier == null)
                {
                    carrier = new SplitCarrier();
                    carrier.childGuid = parts[0];
                }
                int min;
                if (parts.Length >= 2 && int.TryParse(parts[1], out min)) carrier.minCount = min;
                float px, py;
                if (parts.Length >= 4
                    && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                    && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                {
                    deathPoint = new Vector2(px, py);
                    publishedPoint = deathPoint;
                }
            }
        }
        float window = 6f;
        float until = Time.unscaledTime + window;
        int samples = 0, childrenMax = 0, replicasMax = 0, unnamedMax = 0, duplicateFrames = 0;
        string namesAtMax = "none";
        while (Time.unscaledTime < until)
        {
            samples++;
            int replicas, unnamed;
            string names;
            int children = CountChildrenNear(carrier != null ? carrier.childGuid : "none",
                deathPoint, 6f, out replicas, out unnamed, out names);
            if (children > childrenMax)
            {
                childrenMax = children;
                replicasMax = replicas;
                unnamedMax = unnamed;
                namesAtMax = names;
            }
            if (replicas > 0)
            {
                // 同一具副本被画两次（同 id 名字出现两次）就是"子 Spawn 重复"这一条的直接反例。
                string[] parts = names.Split(',');
                HashSet<string> unique = new HashSet<string>();
                for (int i = 0; i < parts.Length; i++) unique.Add(parts[i]);
                if (unique.Count != parts.Length) duplicateFrames++;
            }
            yield return null;
        }
        Log("DEATH-SPLIT " + stage + " role=" + role + " window samples=" + samples
            + " child=" + (carrier != null ? carrier.childGuid : "none")
            + " min=" + (carrier != null ? carrier.minCount : -1)
            + " children=" + childrenMax + " replicas=" + replicasMax + " localBodies=" + unnamedMax
            + " duplicateFrames=" + duplicateFrames + " names=" + namesAtMax
            + " deathPoint=" + publishedPoint.ToString("F1"));
        if (role == "A")
        {
            // 探针必须自己收尾：分裂出来的是**活敌人**，留在队友身边会扰动后面的阶段（本轮实测：两次
            // 带分裂探针的运行都在 A 端"两救援"阶段超时，而不带它的运行没有）。宿主把这次分裂出来的
            // 子代清掉（原生擦除路径），副本由产品自己的移除同步跟着消失。
            int cleaned = 0;
            try
            {
                foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
                {
                    if (actor == null || actor.gameObject == null) continue;
                    if (carrier == null || actor.EnemyGuid != carrier.childGuid) continue;
                    if (((Vector2)actor.transform.position - deathPoint).sqrMagnitude > 36f) continue;
                    try { actor.EraseFromExistence(); }
                    catch (Exception) { UnityEngine.Object.Destroy(actor.gameObject); }
                    cleaned++;
                }
            }
            catch (Exception error) { Log("DEATH-SPLIT cleanup failed: " + error.Message); }
            Log("DEATH-SPLIT " + stage + " host cleanup cleared=" + cleaned);
            CheckProduct(didSpawn && childrenMax >= (carrier != null ? carrier.minCount : 1),
                stage + " the authority's own split really happened: the carrier died natively and its own"
                + " chain spawned its children (spawned=" + (didSpawn ? 1 : 0)
                + " killed=" + (killed ? 1 : 0) + " children=" + childrenMax
                + " min=" + (carrier != null ? carrier.minCount : -1) + " names=" + namesAtMax + ")");
        }
        else
        {
            // 接收端半边：同一个子代必须出现、必须恰好一次、而且必须是**复制来的**（带 id 的副本），
            // 不能是这一端自己掷骰子长出来的。
            CheckProduct(childrenMax >= (carrier != null ? carrier.minCount : 1),
                stage + " the children the authority's own split generated are present on this end too"
                + " (children=" + childrenMax + " replicas=" + replicasMax + " localBodies=" + unnamedMax
                + " min=" + (carrier != null ? carrier.minCount : -1) + " names=" + namesAtMax + ")");
            CheckProduct(unnamedMax == 0,
                stage + " every child this end draws is an entity the authority announced, not one this"
                + " end rolled itself (replicas=" + replicasMax + " localBodies=" + unnamedMax + ")");
            CheckProduct(duplicateFrames == 0,
                stage + " no child entity is drawn twice on this end (duplicateFrames=" + duplicateFrames + ")");
        }
        yield return LifeBarrier(stage + "-done");
    }

    // 一具身体现在被效果改成了什么颜色：原生把效果颜色写在材质的 _OverrideColor 上
    // （GameActor.RegisterOverrideColor → renderer.material.SetColor），另外把精灵自身颜色与
    // GameActor 自己的覆盖色栈顶一起读出来，三样都能说明"这具身体现在是不是被烧成了另一个颜色"。
    // 一条读数里"被染色"的判据：材质的 _OverrideColor 或 GameActor 覆盖色栈顶的 alpha > 0
    // （默认值在两端分别是 0/0/0/0 与 1/1/1/0，alpha 都是 0，都不算染色）。
    private static bool FireTinted(string facts)
    {
        return FireTint(facts) != "none" || FireFlat(facts) != "none";
    }

    // 一条读数里"这具身体被改成了什么颜色"的合并键：覆盖色栈/材质属性和材质 flat 属性两条通道
    // 一起比。火只走 flat，毒/诅咒/吸蓝走覆盖色，用一条键比就同时盖住两者。
    private static string FirePaintKey(string facts)
    {
        return FireTint(facts) + "|" + FireFlat(facts);
    }

    // 键的相等：颜色分量是 8 位通道过线（协议里每个分量一个字节），接收端最多差 1/255，所以按
    // 数值比、容差半个字节多一点，而不是字符串相等——否则"0.698 vs 0.7"这种量化差会被记成不一致。
    private static bool FirePaintSame(string a, string b)
    {
        if (a == b) return true;
        if (a == null || b == null) return false;
        int aHash = a.IndexOf('#'), bHash = b.IndexOf('#');
        if (aHash < 0 || bHash < 0 || a.Substring(aHash) != b.Substring(bHash)) return false;
        string[] left = a.Substring(0, aHash).Split('|'), right = b.Substring(0, bHash).Split('|');
        if (left.Length != 2 || right.Length != 2) return false;
        return FireChannelsSame(left[0], right[0]) && FireChannelsSame(left[1], right[1]);
    }

    private static bool FireChannelsSame(string a, string b)
    {
        if (a == b) return true;
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a == "none" || b == "none") return false;
        string[] left = a.Split('/'), right = b.Split('/');
        if (left.Length != 4 || right.Length != 4) return false;
        for (int i = 0; i < 4; i++)
        {
            float x, y;
            if (!float.TryParse(left[i], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return false;
            if (!float.TryParse(right[i], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return false;
            if (Math.Abs(x - y) > 0.01f) return false;
        }
        return true;
    }

    private static string FireFlat(string facts)
    {
        if (string.IsNullOrEmpty(facts)) return "none";
        foreach (string token in facts.Split(' '))
            if (token.StartsWith("flat=", StringComparison.Ordinal))
            {
                string value = token.Substring("flat=".Length);
                return TintAlpha(value) > 0f ? value : "none";
            }
        return "none";
    }

    private static string FireTint(string facts)
    {
        if (string.IsNullOrEmpty(facts)) return "none";
        string[] parts = facts.Split(' ');
        string overrideColor = null, stack = null;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].StartsWith("override=", StringComparison.Ordinal))
                overrideColor = parts[i].Substring("override=".Length);
            if (parts[i].StartsWith("stack=", StringComparison.Ordinal))
                stack = parts[i].Substring("stack=".Length);
        }
        string best = "none";
        if (TintAlpha(overrideColor) > 0f) best = overrideColor;
        if (TintAlpha(stack) > 0f) best = stack;
        return best;
    }

    private static float TintAlpha(string rgba)
    {
        if (string.IsNullOrEmpty(rgba) || rgba == "none") return 0f;
        string[] parts = rgba.Split('/');
        if (parts.Length < 4) return 0f;
        float value;
        return float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            ? value : 0f;
    }

    // 本安装数据库里真实存在的火效果资产（燃烧子弹命中时走的就是它）。不自己拼效果对象。
    // 首选"真的带火焰 prefab"的那一支：没有 FlameVfx 也没有染色的效果在这具身体上没有任何可见
    // 表现，用它做 oracle 什么都量不到。候选清单一起写进日志，作为该批次火类资产的实测事实。
    private GameActorFireEffect FindAuthoredFireEffect()
    {
        GameActorFireEffect best = null;
        try
        {
            if (PickupObjectDatabase.Instance == null) return null;
            string facts = "";
            int candidates = 0;
            for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
            {
                PickupObject pickup = PickupObjectDatabase.Instance.Objects[i];
                if (pickup == null) continue;
                BulletStatusEffectItem status = pickup.GetComponent<BulletStatusEffectItem>();
                if (status == null || status.FireModifierEffect == null) continue;
                GameActorFireEffect fire = status.FireModifierEffect;
                int flames = 0;
                try { if (fire.FlameVfx != null) flames = fire.FlameVfx.Count; } catch (Exception) { }
                bool tint = false;
                try { tint = fire.AppliesTint; } catch (Exception) { }
                candidates++;
                if (candidates <= 6)
                    facts += " [" + pickup.name + " id=" + fire.effectIdentifier + " flames=" + flames
                        + " tint=" + (tint ? 1 : 0) + " duration=" + Number(fire.duration) + "]";
                if (best == null && flames > 0) best = fire;
            }
            Log("FIRE-AUTHORED candidates=" + candidates + facts);
        }
        catch (Exception) { }
        return best;
    }

    private static string FireFlameNames(GameActorFireEffect effect)
    {
        if (effect == null) return "none";
        try
        {
            if (effect.FlameVfx == null || effect.FlameVfx.Count == 0) return "none";
            string text = "";
            for (int i = 0; i < effect.FlameVfx.Count; i++)
                text += (i == 0 ? "" : ",") + (effect.FlameVfx[i] != null ? effect.FlameVfx[i].name : "?");
            return text;
        }
        catch (Exception) { return "error"; }
    }

    // 身体周围现在有多少个"该效果自己那套火焰 prefab 的活体"（原生把它们摆在命中框内的随机点上，
    // 不挂在身体下面，所以要按名字 + 距离数）。
    private static string FireVfxFacts(tk2dBaseSprite body, string flameNames)
    {
        if (body == null) return " flames=0 anywhere=0";
        return " flames=" + CountFlames(flameNames, body.WorldCenter, 2f)
            + " anywhere=" + CountFlames(flameNames, Vector2.zero, -1f);
    }

    private static int LiveFlames(string facts)
    {
        if (string.IsNullOrEmpty(facts)) return 0;
        string[] parts = facts.Split(' ');
        for (int i = 0; i < parts.Length; i++)
        {
            if (!parts[i].StartsWith("flames=", StringComparison.Ordinal)) continue;
            int value;
            if (int.TryParse(parts[i].Substring("flames=".Length), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value)) return value;
        }
        return 0;
    }

    // radius < 0 = 不限距离（"场景里到底有没有这些火焰对象"）。
    private static int CountFlames(string flameNames, Vector2 point, float radius)
    {
        if (string.IsNullOrEmpty(flameNames) || flameNames == "none" || flameNames == "error") return 0;
        string[] names = flameNames.Split(',');
        int count = 0;
        float limit = radius * radius;
        try
        {
            foreach (tk2dSpriteAnimator animator in
                UnityEngine.Object.FindObjectsOfType<tk2dSpriteAnimator>())
            {
                if (animator == null || animator.gameObject == null) continue;
                string name = animator.gameObject.name;
                bool matches = false;
                for (int i = 0; i < names.Length; i++)
                    if (name.StartsWith(names[i], StringComparison.Ordinal)) { matches = true; break; }
                if (!matches) continue;
                if (radius >= 0f
                    && ((Vector2)animator.transform.position - point).sqrMagnitude > limit) continue;
                count++;
            }
        }
        catch (Exception) { }
        return count;
    }

    private static string FirePaintFacts(tk2dBaseSprite sprite, GameActor actor)
    {
        string material = "none", overrideColor = "none", flatColor = "none";
        try
        {
            if (sprite != null && sprite.renderer != null)
            {
                Material instance = sprite.renderer.material;
                if (instance != null)
                {
                    material = instance.name;
                    if (instance.HasProperty("_OverrideColor"))
                    {
                        Color tint = instance.GetColor("_OverrideColor");
                        overrideColor = LifeNumberStatic(tint.r) + "/" + LifeNumberStatic(tint.g) + "/"
                            + LifeNumberStatic(tint.b) + "/" + LifeNumberStatic(tint.a);
                    }
                    // 玩家身上"着火"的可见红色走的是同一个材质上的另一个属性：原生
                    // `ChangeFlatColorOverride` 写 `_FlatColor`（`PlayerController.cs:2340`，属性 id 在
                    // 1196 行注册），火使 `targetColor=(1,0,0,0.7)`。两条都读出来，才既看到"被染色"
                    // 也看到"被染成了什么颜色"。
                    if (instance.HasProperty("_FlatColor"))
                    {
                        Color flat = instance.GetColor("_FlatColor");
                        flatColor = LifeNumberStatic(flat.r) + "/" + LifeNumberStatic(flat.g) + "/"
                            + LifeNumberStatic(flat.b) + "/" + LifeNumberStatic(flat.a);
                    }
                }
            }
        }
        catch (Exception) { overrideColor = "error"; }
        string spriteColor = sprite != null
            ? LifeNumberStatic(sprite.color.r) + "/" + LifeNumberStatic(sprite.color.g) + "/"
              + LifeNumberStatic(sprite.color.b) + "/" + LifeNumberStatic(sprite.color.a)
            : "none";
        string stack = "none";
        if (actor != null)
        {
            try
            {
                Color current = actor.CurrentOverrideColor;
                stack = LifeNumberStatic(current.r) + "/" + LifeNumberStatic(current.g) + "/"
                    + LifeNumberStatic(current.b) + "/" + LifeNumberStatic(current.a);
            }
            catch (Exception) { stack = "error"; }
        }
        return "material=" + material + " override=" + overrideColor + " flat=" + flatColor
            + " sprite=" + spriteColor + " stack=" + stack;
    }

    private void SwitchOwnGun(string stage)
    {
        try
        {
            PlayerController me = GameManager.Instance.PrimaryPlayer;
            int guns = me != null && me.inventory != null && me.inventory.AllGuns != null
                ? me.inventory.AllGuns.Count : 0;
            Log("REMOTE-MODEL " + stage + " switch role=" + role + " guns=" + guns);
            if (guns > 1) me.inventory.ChangeGun(1, false, true);
        }
        catch (Exception error) { Log("REMOTE-MODEL " + stage + " switch failed: " + error.Message); }
    }

    // The character table the ghost builder itself uses (remotePlayers[slot].charIdentity), so the
    // comparison is against the same value the receiver draws from - the peers table is only a
    // fallback because a client's own connection table does not carry every remote slot.
    private string PeerIdentity(int slot)
    {
        if (slot == Field<byte>("mySlot")) return IdentityOf(GameManager.Instance.PrimaryPlayer);
        IDictionary players = Map("remotePlayers");
        if (players != null && players.Contains(slot))
            return Value<byte>(players[slot], "charIdentity").ToString(CultureInfo.InvariantCulture);
        return "?";
    }

    private static string IdentityOf(PlayerController player)
    {
        return player == null ? "none"
            : ((int)player.characterIdentity).ToString(CultureInfo.InvariantCulture);
    }

    private static string ObjectNameOf(tk2dBaseSprite sprite)
    {
        return sprite == null || sprite.gameObject == null ? "none" : sprite.gameObject.name;
    }

    // 一个身体真正在用的三样东西：动画库（clip 归属）、图集（像素来源）、当前 clip 名。
    private static string ModelFacts(tk2dBaseSprite sprite, tk2dSpriteAnimator animator)
    {
        if (animator == null && sprite != null) animator = sprite.GetComponent<tk2dSpriteAnimator>();
        string library = animator != null && animator.Library != null ? animator.Library.name : "none";
        string collection = sprite != null && sprite.Collection != null ? sprite.Collection.name : "none";
        string clip = animator != null && animator.CurrentClip != null ? animator.CurrentClip.name : "none";
        return library + "|" + collection + "|" + clip;
    }

    // 模型（库 + 图集）严格比较；clip 名不参与，因为它随相位变化，不能当成模型差异。
    private static bool ModelMatches(string mine, string want)
    {
        string[] a = (mine ?? "").Split('|');
        string[] b = (want ?? "").Split('|');
        if (a.Length < 2 || b.Length < 2) return false;
        return a[0] == b[0] && a[1] == b[1] && a[0] != "none" && a[1] != "none";
    }

    // 全库探测（不动任何游戏状态）：本安装里每个角色 prefab 的身体到底是哪一个对象、哪一套库。
    // 产品的接收端用一条启发式挑身体（子对象名 "PlayerSprite"，否则 clip 最多的那个动画器），而原生
    // 代码用的是 PlayerController.sprite / spriteAnimator；两者只要有一个角色对不上，"同一个队友在不同端
    // 被画成不同的模型"就是必然。这里读的是产品自己那条规则（反射调用其私有实现），不是本测试的复刻。
    private IEnumerator CharacterBodyProbeStage(string stage)
    {
        if (role == "A")
        {
            MethodInfo rule = typeof(EtgMultiplayerPlugin).GetMethod("PrefabBodyAnimator",
                BindingFlags.Static | BindingFlags.NonPublic);
            Check(rule != null, stage + " the product's own body rule is callable for this probe");
            for (int identity = 0; identity <= 10; identity++)
            {
                string path = null, error = null;
                GameObject prefab = null;
                try
                {
                    path = CharacterSelectController.GetCharacterPathFromIdentity((PlayableCharacters)identity);
                    prefab = path != null ? BraveResources.Load(path) as GameObject : null;
                }
                catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
                if (prefab == null)
                {
                    Log("REMOTE-MODEL " + stage + " identity=" + identity + " path=" + (path ?? "none")
                        + " prefab=missing error=" + (error ?? "none"));
                    continue;
                }
                PlayerController pc = prefab.GetComponent<PlayerController>();
                PlayerController pcAny = prefab.GetComponentInChildren<PlayerController>(true);
                tk2dBaseSprite native = pc != null ? pc.sprite : null;
                tk2dSpriteAnimator nativeAnim = pc != null ? pc.spriteAnimator : null;
                tk2dSpriteAnimator heuristic = rule != null
                    ? rule.Invoke(null, new object[] { prefab }) as tk2dSpriteAnimator : null;
                tk2dBaseSprite first = null;
                tk2dBaseSprite[] sprites = prefab.GetComponentsInChildren<tk2dBaseSprite>(true);
                if (sprites.Length > 0) first = sprites[0];
                string nativeFacts = native != null
                    ? native.gameObject.name + "/" + (native.Collection != null ? native.Collection.name : "?")
                    : "none";
                string nativeAnimFacts = nativeAnim != null
                    ? nativeAnim.gameObject.name + "/" + (nativeAnim.Library != null ? nativeAnim.Library.name : "?")
                    : "none";
                string heuristicFacts = heuristic != null
                    ? heuristic.gameObject.name + "/" + (heuristic.Library != null ? heuristic.Library.name : "?")
                    : "none";
                Log("REMOTE-MODEL " + stage + " identity=" + identity + " path=" + path
                    + " prefab=" + prefab.name + " rootScripts=" + prefab.GetComponents<MonoBehaviour>().Length
                    + " children=" + prefab.transform.childCount
                    + " animatorsInTree=" + prefab.GetComponentsInChildren<tk2dSpriteAnimator>(true).Length
                    + " spritesInTree=" + sprites.Length
                    + " controllerOnRoot=" + (pc != null ? 1 : 0)
                    + " controllerInTree=" + (pcAny != null ? 1 : 0)
                    + " altCostume=" + (pcAny != null && pcAny.AlternateCostumeLibrary != null
                        ? pcAny.AlternateCostumeLibrary.name : "none")
                    + " native[sprite=" + nativeFacts + " animator=" + nativeAnimFacts + "]"
                    + " productRule[" + heuristicFacts + "]"
                    + " firstSprite=" + (first != null ? first.gameObject.name : "none")
                    + " clips=" + (nativeAnim != null && nativeAnim.Library != null && nativeAnim.Library.clips != null
                        ? nativeAnim.Library.clips.Length : -1));
                StringBuilder tree = new StringBuilder();
                for (int c = 0; c < prefab.transform.childCount && c < 10; c++)
                {
                    Transform child = prefab.transform.GetChild(c);
                    tk2dBaseSprite cs = child.GetComponent<tk2dBaseSprite>();
                    tk2dSpriteAnimator ca = child.GetComponent<tk2dSpriteAnimator>();
                    tree.Append(" | ").Append(child.name)
                        .Append(" sprite=").Append(cs != null
                            ? (cs.Collection != null ? cs.Collection.name : "?") : "-")
                        .Append(" animator=").Append(ca != null
                            ? (ca.Library != null ? ca.Library.name : "?") : "-")
                        .Append(" controller=").Append(child.GetComponent<PlayerController>() != null ? 1 : 0)
                        .Append(" scripts=").Append(child.GetComponents<MonoBehaviour>().Length);
                }
                Log("REMOTE-MODEL " + stage + " tree identity=" + identity + tree.ToString());
                CheckProduct(nativeAnim == null || heuristic == null || ReferenceEquals(heuristic, nativeAnim),
                    stage + " identity " + identity + " (" + path + "): the body rule the receiver uses picks"
                    + " the very animator the native player code animates (productRule=" + heuristicFacts
                    + " native=" + nativeAnimFacts + " firstSprite="
                    + (first != null ? first.gameObject.name : "none") + ")");
            }
        }
        yield return LifeBarrier(stage + "-done");
    }

    // `probesOnly` 是"死亡矩阵自己的场景"（runner 的 `-Scenario deaths`）：引导段与生命周期逐字相同，
    // 进世界之后只跑两个死亡探针就收尾。这样探针既不需要在生命周期的序列里找位置（它在那里生成/杀死
    // 敌人会改变房间状态、扰动后面的救援与清屏阶段——实测四次带探针的运行分别倒在 two-rescuers、
    // rescue-c-b 与 wipe-B 上），也不必牺牲任何一条后续断言。
    // ---- R10.3（计划 13.5 Boss 两行）-------------------------------------
    // 单阶段 Boss 的判据是"专用 death controller 的多阶段演出在每一端都真的跑过、并且经由退役账本
    // 释放"（计划 8.5.4 的 Boss 分支）；多阶段 Boss 的判据是"阶段推进不等于终死"：
    //   (a) 权威端原生链真的生出下一阶段（`SpawnEnemyOnDeath` 的子代）；
    //   (b) 每一端看到的是同一批带 id 的副本，没有本地自造；
    //   (c) 没有任何一端因此提前清房 / 发奖励 / 进 Boss 演出。
    // (c) 用三类原生事实量：`RewardPedestal.IsBossRewardPedestal`、`BossKillCam`、`GameManager.IsBossIntro`。
    private sealed class BossCarrier
    {
        public AIActor prefab;
        public string guid;
        public string enemyName;
        public string controllers = "none";
        public int bossBar = -1;
        public bool introDoer;
        public string phaseGuids = "none";
        public string secondPhaseGuids = "none";
        public string childGuid = "none";
        public float generations;
        public float chance = -1f;
        public bool cycle;
    }

    // 与产品 `HasManualDeathShow` 读同一组组件。夹具只用它挑载体与记事实；"这个身体会不会走 Boss
    // 演出分支"的真值仍由反射调用产品自己的判定拿到，避免夹具复制一份规则之后与产品漂移。
    private static readonly string[] BossShowControllers = new string[]
    {
        "BulletKingDeathController", "BlobulordDeathController", "HelicopterDeathController",
        "TankTreaderDeathController", "BunkerBossDeathController", "GunonDeathController",
        "MeduziDeathController", "DemonWallDeathController", "GiantPowderSkullDeathController",
        "ResourcefulRatDeathController", "InfinilichDeathController"
    };

    private static string BossControllersOf(AIActor prefab)
    {
        string names = "none";
        for (int i = 0; i < BossShowControllers.Length; i++)
        {
            if (prefab.GetComponent(BossShowControllers[i]) == null) continue;
            names = names == "none" ? BossShowControllers[i] : names + "," + BossShowControllers[i];
        }
        return names;
    }

    private static int CountBossRewardPedestals()
    {
        int count = 0;
        try
        {
            foreach (RewardPedestal pedestal in UnityEngine.Object.FindObjectsOfType<RewardPedestal>())
                if (pedestal != null && pedestal.IsBossRewardPedestal) count++;
        }
        catch (Exception) { }
        return count;
    }

    private static int CountBossKillCams()
    {
        int count = 0;
        try
        {
            foreach (BossKillCam cam in UnityEngine.Object.FindObjectsOfType<BossKillCam>())
                if (cam != null && cam.gameObject != null) count++;
        }
        catch (Exception) { }
        return count;
    }

    private void FindBossCarriers(string stage, out BossCarrier showA, out BossCarrier showB, out BossCarrier phase)
    {
        showA = null;
        showB = null;
        phase = null;
        int scanned = 0, bosses = 0, shows = 0, chains = 0, withIntro = 0, cycles = 0, phaseScore = -1;
        try
        {
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                AIActor prefab = null;
                try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                catch (Exception) { }
                if (prefab == null) continue;
                scanned++;
                HealthHaver health = prefab.healthHaver;
                int bar = health != null ? (int)health.bossHealthBar : -1;
                bool isBoss = health != null && health.IsBoss;
                SpawnEnemyOnDeath split = prefab.GetComponentInChildren<SpawnEnemyOnDeath>(true);
                if (!isBoss && split == null) continue;
                if (isBoss) bosses++;
                string controllers = BossControllersOf(prefab);
                if (controllers != "none") shows++;
                GenericIntroDoer intro = prefab.GetComponentInChildren<GenericIntroDoer>(true);
                if (intro != null) withIntro++;
                BossCarrier candidate = new BossCarrier();
                candidate.prefab = prefab;
                candidate.guid = entry.myGuid;
                candidate.enemyName = prefab.name;
                candidate.controllers = controllers;
                candidate.bossBar = bar;
                candidate.introDoer = intro != null;
                if (split != null)
                {
                    candidate.generations = split.guaranteedSpawnGenerations;
                    candidate.chance = split.chanceToSpawn;
                    if (split.enemyGuidsToSpawn != null && split.enemyGuidsToSpawn.Length > 0)
                    {
                        chains++;
                        candidate.phaseGuids = string.Join(",", split.enemyGuidsToSpawn);
                        candidate.childGuid = split.enemyGuidsToSpawn[0];
                        AIActor firstChild = null;
                        try { firstChild = EnemyDatabase.GetOrLoadByGuid(split.enemyGuidsToSpawn[0]); }
                        catch (Exception) { }
                        if (firstChild != null)
                        {
                            SpawnEnemyOnDeath again = firstChild.GetComponentInChildren<SpawnEnemyOnDeath>(true);
                            if (again != null && again.enemyGuidsToSpawn != null && again.enemyGuidsToSpawn.Length > 0)
                            {
                                candidate.secondPhaseGuids = string.Join(",", again.enemyGuidsToSpawn);
                                candidate.cycle = Array.IndexOf(again.enemyGuidsToSpawn, entry.myGuid) >= 0;
                                if (candidate.cycle) cycles++;
                            }
                        }
                    }
                }
                Log("DEATH-BOSS asset role=" + role + " name=" + prefab.name + " guid=" + entry.myGuid
                    + " bossBar=" + bar + " controllers=" + controllers
                    + " phase=" + candidate.phaseGuids + " secondPhase=" + candidate.secondPhaseGuids
                    + " cycle=" + (candidate.cycle ? 1 : 0)
                    + " generations=" + (split != null
                        ? split.guaranteedSpawnGenerations.ToString("F1", CultureInfo.InvariantCulture) : "-")
                    + " chance=" + (split != null
                        ? split.chanceToSpawn.ToString("F2", CultureInfo.InvariantCulture) : "-")
                    + " intro=" + (candidate.introDoer ? 1 : 0)
                    + " persist=" + (health != null && health.persistsOnDeath ? 1 : 0)
                    + " preventAutoKill=" + (prefab.PreventAutoKillOnBossDeath ? 1 : 0)
                    + " bossTab=" + (entry.isInBossTab ? 1 : 0));
                // 载体选择：两支"有专用 death controller"的单阶段 Boss（两支必须用不同的 controller，
                // 计划 13.5 的"至少两种不同 controller"），以及一支"子代自己还会再裂"的真多阶段链。
                // 不按开场演出过滤：带 controller 的 Boss **几乎全都有**开场演出（本轮扫描 withIntro=36/40），
                // 按它过滤等于一个载体都选不出来（上一轮 showA/showB=none 就是这个假限制）。
                if (isBoss && controllers != "none")
                {
                    if (showA == null) showA = candidate;
                    else if (showB == null
                        && controllers != showA.controllers
                        && candidate.guid != showA.guid) showB = candidate;
                }
                // 多阶段链的评分：**排除自我复活**（子代就是自己，例如 Zombullet：那不是"阶段"而是原地复活，
                // 上一轮就是它被选中，把一条 boss 阶段链顶掉了），再优先"保证会生成"、"子代本身还会再裂出
                // 别的 guid"（扇出 ≥2）。分值只用来排序，判据仍然只看四端事实。
                if (candidate.secondPhaseGuids != "none" && candidate.childGuid != candidate.guid)
                {
                    int distinct = 0;
                    string[] guids = candidate.phaseGuids.Split(',');
                    for (int i = 0; i < guids.Length; i++)
                    {
                        bool seen = false;
                        for (int j = 0; j < i; j++) if (guids[j] == guids[i]) { seen = true; break; }
                        if (!seen) distinct++;
                    }
                    int score = (candidate.generations > 0f || candidate.chance >= 1f ? 100 : 0)
                        + (distinct >= 2 ? 10 : 0) + (candidate.cycle ? 1 : 0);
                    if (score >= 100 && score > phaseScore)
                    {
                        phaseScore = score;
                        phase = candidate;
                    }
                }
            }
        }
        catch (Exception error) { Log("DEATH-BOSS asset scan failed role=" + role + ": " + error.Message); }
        Log("DEATH-BOSS asset scan role=" + role + " scanned=" + scanned + " bosses=" + bosses
            + " shows=" + shows + " chains=" + chains + " cycles=" + cycles + " withIntro=" + withIntro
            + " phaseScore=" + phaseScore
            + " showA=" + (showA != null ? showA.enemyName + "/" + showA.controllers : "none")
            + " showB=" + (showB != null ? showB.enemyName + "/" + showB.controllers : "none")
            + " phase=" + (phase != null ? phase.enemyName + "->" + phase.phaseGuids : "none"));
    }

    // 落点沿用爆炸/分裂探针的规矩：挑一个**真的站着队友**的位置（那必然是可行走格），并且离本进程的
    // 身体 ≥6 单位，免得探针生成的东西直接压在本地玩家身上。
    private Vector2 BossProbePoint(int index, out bool ok)
    {
        ok = false;
        Vector2 point = Vector2.zero;
        try
        {
            IDictionary players = Map("remotePlayers");
            PlayerController me = GameManager.Instance.PrimaryPlayer;
            int seen = 0;
            foreach (DictionaryEntry pair in players)
            {
                object peer = pair.Value;
                if (peer == null) continue;
                if (seen++ < index) continue;
                Vector3 net = Value<Vector3>(peer, "netPos");
                Vector2 candidate = new Vector2(net.x, net.y) + new Vector2(3.5f, 0f);
                if (me != null && (candidate - (Vector2)me.transform.position).sqrMagnitude < 36f) continue;
                point = candidate;
                ok = true;
                break;
            }
        }
        catch (Exception error) { Log("DEATH-BOSS point failed: " + error.Message); }
        if (!ok)
        {
            PlayerController me = GameManager.Instance.PrimaryPlayer;
            if (me != null) point = (Vector2)me.transform.position + new Vector2(8f - 2f * index, 4f * (index - 1));
        }
        return point;
    }

    private static void PublishBossFacts(string path, string guid, string childGuid, Vector2 point)
    {
        try
        {
            File.WriteAllText(path + ".tmp",
                guid + "|" + childGuid + "|"
                + point.x.ToString("F3", CultureInfo.InvariantCulture) + "|"
                + point.y.ToString("F3", CultureInfo.InvariantCulture));
            File.Copy(path + ".tmp", path, true);
        }
        catch (Exception) { }
    }

    private static string[] ReadBossFacts(string path)
    {
        try
        {
            string[] parts = File.ReadAllText(path).Split('|');
            return parts.Length >= 4 ? parts : null;
        }
        catch (Exception) { return null; }
    }

    private IEnumerator DeathBossStage(string stage)
    {
        yield return LifeBarrier(stage + "-ready");
        BossCarrier showA, showB, phase;
        FindBossCarriers(stage, out showA, out showB, out phase);
        BossCarrier[] carriers = new BossCarrier[] { showA, showB, phase };
        string[] tags = new string[] { "showA", "showB", "phase" };
        for (int index = 0; index < carriers.Length; index++)
        {
            BossCarrier carrier = carriers[index];
            string tag = tags[index];
            bool phaseRow = tag == "phase";
            Check(carrier != null, "the build has a " + tag + " boss carrier to probe");
            yield return LifeBarrier(stage + "-" + tag + "-ready");
            string factsFile = Path.Combine(root, stage + "-" + tag + "-host-A.tsv");
            string guid = carrier != null ? carrier.guid : "none";
            string childGuid = carrier != null ? carrier.childGuid : "none";
            Vector2 point = new Vector2(-9999f, -9999f);
            AIActor spawned = null;
            bool didSpawn = false, deadAtKill = false;
            long showsBefore = Field<long>("bossDeathShows");
            long disposedBefore = NestedProperty<long>("retiringVisuals", "Disposed");
            if (role == "A")
            {
                bool havePoint;
                point = BossProbePoint(index, out havePoint);
                if (carrier != null)
                {
                    try
                    {
                        spawned = AIActor.Spawn(carrier.prefab, point, GameManager.Instance.Dungeon.data.Entrance,
                            false, AIActor.AwakenAnimationType.Default, false);
                        didSpawn = spawned != null;
                        if (didSpawn && spawned.healthHaver != null) spawned.healthHaver.PreventAllDamage = false;
                    }
                    catch (Exception error) { Log("DEATH-BOSS " + tag + " spawn failed: " + error.Message); }
                    bool manualShow = false;
                    try
                    {
                        MethodInfo manual = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                            .GetMethod("HasManualDeathShow", Hidden);
                        manualShow = manual != null && spawned != null
                            && (bool)manual.Invoke(mod, new object[] { spawned });
                    }
                    catch (Exception error) { Log("DEATH-BOSS " + tag + " product check failed: " + error.Message); }
                    Log("DEATH-BOSS " + tag + " host spawn carrier=" + carrier.enemyName + " guid=" + guid
                        + " controllers=" + carrier.controllers + " bossBar=" + carrier.bossBar
                        + " phase=" + carrier.phaseGuids + " secondPhase=" + carrier.secondPhaseGuids
                        + " cycle=" + (carrier.cycle ? 1 : 0)
                        + " generations=" + carrier.generations.ToString("F1", CultureInfo.InvariantCulture)
                        + " chance=" + carrier.chance.ToString("F2", CultureInfo.InvariantCulture)
                        + " point=" + point.ToString("F1") + " walkableSpot=" + (havePoint ? 1 : 0)
                        + " spawned=" + (didSpawn ? 1 : 0)
                        + " productManualShow=" + (manualShow ? 1 : 0)
                        + " realBoss=" + (spawned != null && spawned.healthHaver != null
                            && spawned.healthHaver.IsBoss ? 1 : 0)
                        + " manualFlag=" + (spawned != null && spawned.healthHaver != null
                            && spawned.healthHaver.ManualDeathHandling ? 1 : 0));
                    // 参照点取**死亡当帧的命中框中心**（爆炸行的教训：生成点会漂）。
                    if (didSpawn && spawned.specRigidbody != null)
                    {
                        try { point = spawned.specRigidbody.GetUnitCenter(ColliderType.HitBox); }
                        catch (Exception) { }
                    }
                }
                PublishBossFacts(factsFile, guid, childGuid, point);
                yield return LifeDelay(stage + "-" + tag + "-spawned", 0.6f);
                if (didSpawn && spawned != null && spawned.healthHaver != null)
                {
                    try
                    {
                        spawned.healthHaver.ApplyDamage(99999f, Vector2.zero, "life-boss-probe",
                            CoreDamageTypes.None, DamageCategory.Normal);
                        // Boss 的伤害有 sanity check，打不死时直接走原生 Die，保证"这次死亡真的发生"。
                        if (!spawned.healthHaver.IsDead) spawned.healthHaver.Die(Vector2.zero);
                        deadAtKill = spawned.healthHaver.IsDead;
                    }
                    catch (Exception error) { Log("DEATH-BOSS " + tag + " kill failed: " + error.Message); }
                }
                Log("DEATH-BOSS " + tag + " host killed=" + (deadAtKill ? 1 : 0)
                    + " point=" + point.ToString("F1"));
            }
            else
            {
                float readUntil = Time.unscaledTime + 12f;
                while (Time.unscaledTime < readUntil)
                {
                    if (File.Exists(factsFile))
                    {
                        string[] parts = ReadBossFacts(factsFile);
                        if (parts != null)
                        {
                            guid = parts[0];
                            childGuid = parts[1];
                            float px, py;
                            if (float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                                && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                                point = new Vector2(px, py);
                            break;
                        }
                    }
                    yield return null;
                }
            }
            yield return LifeBarrier(stage + "-" + tag + "-killed");
            float window = phaseRow ? 6f : 5f;
            float until = Time.unscaledTime + window;
            int childrenNear = 0, childrenAnywhere = 0, replicasNear = 0, replicasAnywhere = 0;
            int localNear = 0, localAnywhere = 0, pedestals = 0, killCams = 0;
            bool introSeen = false;
            string namesNear = "none", namesAnywhere = "none";
            while (Time.unscaledTime < until)
            {
                int nearReplicas, nearLocal, anyReplicas, anyLocal;
                string nearNames, anyNames;
                int near = CountChildrenNear(childGuid, point, 8f, out nearReplicas, out nearLocal, out nearNames);
                int anywhere = CountChildrenNear(childGuid, point, -1f, out anyReplicas, out anyLocal, out anyNames);
                if (near > childrenNear) { childrenNear = near; namesNear = nearNames; }
                if (anywhere > childrenAnywhere) { childrenAnywhere = anywhere; namesAnywhere = anyNames; }
                if (nearReplicas > replicasNear) replicasNear = nearReplicas;
                if (anyReplicas > replicasAnywhere) replicasAnywhere = anyReplicas;
                if (nearLocal > localNear) localNear = nearLocal;
                if (anyLocal > localAnywhere) localAnywhere = anyLocal;
                int pedestalNow = CountBossRewardPedestals();
                if (pedestalNow > pedestals) pedestals = pedestalNow;
                int killCamNow = CountBossKillCams();
                if (killCamNow > killCams) killCams = killCamNow;
                if (GameManager.IsBossIntro) introSeen = true;
                yield return null;
            }
            // Boss 演出是**分阶段**的：窗口只保证"开始过"，退役账本还要等它自己散场（同 boss 场景的
            // 收尾读法：先等 shows 增量出现，再等 active 归零，两个上界都在）。
            int active = NestedProperty<int>("retiringVisuals", "Active");
            if (!phaseRow && role != "A")
            {
                float showUntil = Time.realtimeSinceStartup + 20f;
                while (Field<long>("bossDeathShows") <= showsBefore && Time.realtimeSinceStartup < showUntil)
                    yield return null;
                float settleUntil = Time.realtimeSinceStartup + 12f;
                while (active != 0 && Time.realtimeSinceStartup < settleUntil)
                {
                    yield return null;
                    active = NestedProperty<int>("retiringVisuals", "Active");
                }
            }
            long showsAfter = Field<long>("bossDeathShows");
            long disposedAfter = NestedProperty<long>("retiringVisuals", "Disposed");
            Log("DEATH-BOSS " + tag + " role=" + role
                + " carrier=" + (carrier != null ? carrier.enemyName + "/" + carrier.controllers : "none")
                + " child=" + childGuid + " point=" + point.ToString("F1")
                + " childrenNear=" + childrenNear + " childrenAnywhere=" + childrenAnywhere
                + " replicasNear=" + replicasNear + " replicasAnywhere=" + replicasAnywhere
                + " localNear=" + localNear + " localAnywhere=" + localAnywhere
                + " names=" + (namesAnywhere != "none" ? namesAnywhere : namesNear)
                + " shows=" + showsBefore + "->" + showsAfter
                + " disposed=" + disposedBefore + "->" + disposedAfter + " active=" + active
                + " pedestals=" + pedestals + " killCams=" + killCams + " bossIntro=" + (introSeen ? 1 : 0)
                + " spawned=" + (didSpawn ? 1 : 0) + " killed=" + (deadAtKill ? 1 : 0));
            // 判据分两类，各自只说自己的事实：
            //  * 演出行（两支不同 controller 的单阶段 Boss）：只有接收端会走产品的 Boss 演出分支，
            //    权威端跑的是原生 controller 自己；两端都不得因此发奖励/进 Boss 演出。
            //  * 阶段行：权威端原生链必须真的推进；接收端必须拿到同 id 副本且不能本地自造。
            if (!phaseRow && role != "A")
            {
                CheckProduct(showsAfter > showsBefore,
                    "the staged boss death takes the boss presentation path on " + role + " (" + tag + ")");
                CheckProduct(disposedAfter > disposedBefore,
                    "the boss presentation is released through the retiring ledger on " + role + " (" + tag + ")");
                CheckProduct(active == 0,
                    "the boss presentation is reclaimed inside its bound on " + role + " (" + tag + ")");
            }
            if (!phaseRow && role == "A")
            {
                CheckProduct(deadAtKill, "the authority really killed the " + tag + " boss body");
            }
            if (phaseRow)
            {
                if (role == "A")
                {
                    CheckProduct(childrenAnywhere >= 1,
                        "the authority's own death chain advanced to the next phase (" + tag + ")");
                    CheckProduct(replicasAnywhere == 0,
                        "the authority does not make replicas of its own phase body (" + tag + ")");
                }
                else
                {
                    CheckProduct(replicasAnywhere >= 1,
                        "the next phase arrives as this end's own replica (" + tag + ")");
                    CheckProduct(localAnywhere == 0,
                        "no end fabricates the next phase locally (" + tag + ")");
                }
            }
            CheckProduct(pedestals == 0, "no boss reward pedestal appears on " + role + " (" + tag + ")");
            // 宿主对**真的终死**会跑原生 kill cam（本轮实测两支 show 载体各 killCams=1）——那是权威端
            // 自己的终死演出，不是"提前清房"，把它要求成 0 会把宿主正确的行为判成缺陷。恒为 0 的只有两处：
            // 接收端（任何一行：接收端不得为一次复制来的死亡跑本地的终死演出）与阶段行（非末阶段）。
            if (role != "A" || phaseRow)
                CheckProduct(killCams == 0, "no boss kill cam starts on " + role + " (" + tag + ")");
            else
                Check(killCams >= 1, "the authority's own final-death presentation ran on " + role + " (" + tag + ")");
            // 这一条是**夹具假设**（在已经进过的房间里生成不该触发开场演出），不是产品义务。
            Check(!introSeen, "the probe spawn itself starts no boss intro on " + role + " (" + tag + ")");
        }
        if (role == "A")
        {
            // 探针自己收尾：阶段链留下的是**活敌人**（同分裂探针的教训，虽然本场景之后就没有阶段了，
            // 仍然把这次生成的东西按原生擦除路径清掉，并记数）。
            int cleaned = 0;
            try
            {
                foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
                {
                    if (actor == null || actor.gameObject == null) continue;
                    bool ours = false;
                    for (int i = 0; i < carriers.Length; i++)
                    {
                        if (carriers[i] == null) continue;
                        if (actor.EnemyGuid == carriers[i].guid || actor.EnemyGuid == carriers[i].childGuid)
                        { ours = true; break; }
                    }
                    if (!ours) continue;
                    if (actor.gameObject.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
                    try { actor.EraseFromExistence(); }
                    catch (Exception) { UnityEngine.Object.Destroy(actor.gameObject); }
                    cleaned++;
                }
            }
            catch (Exception error) { Log("DEATH-BOSS cleanup failed: " + error.Message); }
            Log("DEATH-BOSS cleanup cleared=" + cleaned);
        }
    }

    // ---- R10.3（计划 13.5「特殊/伪装/变形」行）----------------------------
    // 这一行要的是"身份/形态的改版 + 部件的切换/过渡"，反例是"旧形态帧与终态交错"。本版真正**同一个
    // 实体换形态**的机制是伪装族：`MimicAwakenBehavior` 在同一个 `tk2dSpriteAnimator` 上播 `awakenAnim`
    // （躯干 sprite 集合不变，变的是 clip），`WallMimicController` 是墙版。敌人的姿态流里本来就带
    // `clipIndex/frameIndex`（`ApplyEnemyBodyFrame` 按 (collection, spriteId) 落地），所以这一行要量的是
    // "宿主换了形态之后，各端画出来的**是同一个形态**，并且换形态那一跳各端都跟上了"。
    private sealed class DisguiseCarrier
    {
        public AIActor prefab;
        public string guid;
        public string enemyName;
        public string awakenAnim = "none";
        public string controllers = "none";
        public int bossBar = -1;
        public int clips;
        public string initialClip = "none";
        public string collection = "none";
    }

    private static string SpriteCollectionOf(AIActor actor)
    {
        try
        {
            if (actor == null || actor.sprite == null || actor.sprite.Collection == null) return "none";
            return actor.sprite.Collection.name;
        }
        catch (Exception) { return "none"; }
    }

    // 这一端**画出来的**形态：sprite 集合 + spriteId 是"哪一张图"，clip/frame 是它在动画里的位置。
    // 三者一起才能说"两端画的是同一个形态"——只看 clip 名字会在两个 prefab 上得到同名 clip。
    private static string DrawnFormOf(AIActor actor)
    {
        if (actor == null || actor.gameObject == null || actor.sprite == null) return "none";
        string form = SpriteCollectionOf(actor) + "#" + actor.sprite.spriteId;
        try
        {
            tk2dSpriteAnimator animator = actor.GetComponent<tk2dSpriteAnimator>();
            if (animator == null) animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
            if (animator != null && animator.CurrentClip != null)
                form += "/" + animator.CurrentClip.name + ":" + animator.CurrentFrame;
            else form += "/noclip:-1";
        }
        catch (Exception) { form += "/error"; }
        return form;
    }

    private static string FormNameOf(string drawn)
    {
        if (string.IsNullOrEmpty(drawn)) return "none";
        int slash = drawn.IndexOf('/');
        return slash > 0 ? drawn.Substring(0, slash) : drawn;
    }

    private static AIActor FindActorByGuid(string guid)
    {
        if (string.IsNullOrEmpty(guid) || guid == "none") return null;
        try
        {
            foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
            {
                if (actor == null || actor.gameObject == null) continue;
                if (actor.EnemyGuid == guid) return actor;
            }
        }
        catch (Exception) { }
        return null;
    }

    private DisguiseCarrier FindDisguiseCarrier(string stage)
    {
        DisguiseCarrier best = null;
        int scanned = 0, withAwaken = 0, withWall = 0, withMimic = 0, bestScore = -1;
        try
        {
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                AIActor prefab = null;
                try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                catch (Exception) { }
                if (prefab == null) continue;
                scanned++;
                MimicAwakenBehavior awaken = prefab.GetComponentInChildren<MimicAwakenBehavior>(true);
                Component wall = prefab.GetComponent("WallMimicController");
                Component mimic = prefab.GetComponent("MimicController");
                if (awaken == null && wall == null && mimic == null) continue;
                if (awaken != null) withAwaken++;
                if (wall != null) withWall++;
                if (mimic != null) withMimic++;
                DisguiseCarrier candidate = new DisguiseCarrier();
                candidate.prefab = prefab;
                candidate.guid = entry.myGuid;
                candidate.enemyName = prefab.name;
                candidate.bossBar = prefab.healthHaver != null ? (int)prefab.healthHaver.bossHealthBar : -1;
                candidate.collection = SpriteCollectionOf(prefab);
                if (awaken != null && !string.IsNullOrEmpty(awaken.awakenAnim)) candidate.awakenAnim = awaken.awakenAnim;
                if (wall != null) candidate.controllers = "WallMimicController";
                if (mimic != null) candidate.controllers =
                    candidate.controllers == "none" ? "MimicController" : candidate.controllers + ",MimicController";
                try
                {
                    tk2dSpriteAnimator animator = prefab.GetComponentInChildren<tk2dSpriteAnimator>(true);
                    if (animator != null && animator.Library != null && animator.Library.clips != null)
                    {
                        candidate.clips = animator.Library.clips.Length;
                        candidate.initialClip = animator.Library.clips.Length > 0 && animator.Library.clips[0] != null
                            ? animator.Library.clips[0].name : "none";
                    }
                }
                catch (Exception) { }
                Log("DEATH-DISGUISE asset role=" + role + " name=" + prefab.name + " guid=" + entry.myGuid
                    + " awakenAnim=" + candidate.awakenAnim + " controllers=" + candidate.controllers
                    + " bossBar=" + candidate.bossBar + " clips=" + candidate.clips
                    + " firstClip=" + candidate.initialClip + " collection=" + candidate.collection
                    + " intro=" + (prefab.GetComponentInChildren<GenericIntroDoer>(true) != null ? 1 : 0)
                    + " bossTab=" + (entry.isInBossTab ? 1 : 0));
                // 载体：优先"有 awakenAnim 的真伪装"（那才是同一实体换形态），其次有 Mimic/Wall 控制器；
                // 不要 Boss 表里的（Boss 房那套另有探针）。
                int score = (candidate.awakenAnim != "none" ? 100 : 0)
                    + (candidate.controllers != "none" ? 10 : 0) + (candidate.bossBar <= 0 ? 1 : 0);
                if (score > 0 && score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }
        }
        catch (Exception error) { Log("DEATH-DISGUISE asset scan failed role=" + role + ": " + error.Message); }
        Log("DEATH-DISGUISE asset scan role=" + role + " scanned=" + scanned + " withAwaken=" + withAwaken
            + " withWall=" + withWall + " withMimic=" + withMimic
            + " carrier=" + (best != null ? best.enemyName + "/" + best.awakenAnim : "none"));
        return best;
    }

    private IEnumerator DeathDisguiseStage(string stage)
    {
        yield return LifeBarrier(stage + "-ready");
        DisguiseCarrier carrier = FindDisguiseCarrier(stage);
        Check(carrier != null, "the build has a disguise/form-change carrier to probe");
        yield return LifeBarrier(stage + "-probe-ready");
        string factsFile = Path.Combine(root, stage + "-host-A.tsv");
        AIActor spawned = null;
        bool didSpawn = false;
        Vector2 point = Vector2.zero;
        if (role == "A")
        {
            PlayerController me = GameManager.Instance.PrimaryPlayer;
            // 伪装要靠**玩家靠近**才会醒（`MimicAwakenBehavior.IsReady`），所以这次载体是生成在
            // 本地玩家旁边：本行量的就是"靠近之后换形态各端画的是不是同一个形态"。
            if (me != null) point = (Vector2)me.transform.position + new Vector2(3f, 0f);
            if (carrier != null)
            {
                try
                {
                    spawned = AIActor.Spawn(carrier.prefab, point, GameManager.Instance.Dungeon.data.Entrance,
                        false, AIActor.AwakenAnimationType.Default, false);
                    didSpawn = spawned != null;
                    if (didSpawn && spawned.healthHaver != null) spawned.healthHaver.PreventAllDamage = false;
                }
                catch (Exception error) { Log("DEATH-DISGUISE spawn failed: " + error.Message); }
            }
            Log("DEATH-DISGUISE " + stage + " host spawn carrier="
                + (carrier != null ? carrier.enemyName + " guid=" + carrier.guid + " awakenAnim=" + carrier.awakenAnim
                    + " controllers=" + carrier.controllers : "none")
                + " point=" + point.ToString("F1") + " spawned=" + (didSpawn ? 1 : 0)
                + " formAtSpawn=" + (spawned != null ? DrawnFormOf(spawned) : "none"));
            PublishBossFacts(factsFile, carrier != null ? carrier.guid : "none",
                carrier != null ? carrier.awakenAnim : "none", point);
        }
        else
        {
            float readUntil = Time.unscaledTime + 12f;
            string[] parts = null;
            while (Time.unscaledTime < readUntil)
            {
                if (File.Exists(factsFile))
                {
                    parts = ReadBossFacts(factsFile);
                    if (parts != null)
                    {
                        float px, py;
                        if (float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                            && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                            point = new Vector2(px, py);
                        break;
                    }
                }
                yield return null;
            }
        }
        string guid = carrier != null ? carrier.guid : "none";
        string awakenAnim = carrier != null ? carrier.awakenAnim : "none";
        yield return LifeBarrier(stage + "-spawned");
        // 观测窗：逐帧记"这一端画出来的形态"，按出现顺序去重。形态是 (collection, spriteId)，动画位置
        // 只在第一条读数里带（它每帧都在变，不能当身份）。
        float until = Time.unscaledTime + 8f;
        List<string> forms = new List<string>();
        List<string> clips = new List<string>();
        int samples = 0, awakeFirstFrame = -1, lostFrames = 0;
        string lastDrawn = "none";
        // 副本**出生**在哪：本轮实测的缺陷就是"生成定义不带位置，副本落在 prefab 原点，终态先到时表现
        // 画在 (1.0, 1.1)"。这条判据在出生的第一个采样上量，之后敌人会自己走动，不参与。
        float firstDistance = -1f;
        while (Time.unscaledTime < until)
        {
            samples++;
            AIActor actor = FindActorByGuid(guid);
            if (actor == null) lostFrames++;
            else
            {
                string drawn = DrawnFormOf(actor);
                lastDrawn = drawn;
                if (firstDistance < 0f)
                    firstDistance = ((Vector2)actor.transform.position - point).magnitude;
                string form = FormNameOf(drawn);
                if (!forms.Contains(form)) forms.Add(form);
                try
                {
                    tk2dSpriteAnimator animator = actor.GetComponent<tk2dSpriteAnimator>();
                    if (animator == null) animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
                    if (animator != null && animator.CurrentClip != null)
                    {
                        string clip = animator.CurrentClip.name;
                        if (!clips.Contains(clip)) clips.Add(clip);
                        if (awakeFirstFrame < 0 && clip == awakenAnim) awakeFirstFrame = samples;
                    }
                }
                catch (Exception) { }
            }
            yield return null;
        }
        string formList = forms.Count > 0 ? string.Join(",", forms.ToArray()) : "none";
        string clipList = clips.Count > 0 ? string.Join(",", clips.ToArray()) : "none";
        Log("DEATH-DISGUISE " + stage + " role=" + role
            + " carrier=" + (carrier != null ? carrier.enemyName : "none") + " awakenAnim=" + awakenAnim
            + " samples=" + samples + " forms=" + formList + " clips=" + clipList
            + " awakeFirstFrame=" + awakeFirstFrame + " lostFrames=" + lostFrames
            + " firstDistance=" + firstDistance.ToString("F1", CultureInfo.InvariantCulture)
            + " last=" + lastDrawn + " spawned=" + (didSpawn ? 1 : 0));
        // 每一端画出来的那具身体，出生点必须就是权威端摆它的地方（8 单位是给"出生后走了两步"的余量；
        // 本条的直接反例是 `20260916-235033-249` B 端的 (1.0, 1.1) 对权威 (108.5, 121.1)）。
        CheckProduct(role == "A" || (firstDistance >= 0f && firstDistance <= 8f),
            "the disguise carrier's replica is born near the authority's own position on " + role
            + " (firstDistance=" + firstDistance.ToString("F1", CultureInfo.InvariantCulture) + ")");
        if (role == "A" && spawned != null)
        {
            int cleaned = 0;
            try
            {
                foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
                {
                    if (actor == null || actor.gameObject == null) continue;
                    if (actor.EnemyGuid != guid) continue;
                    if (actor.gameObject.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
                    try { actor.EraseFromExistence(); }
                    catch (Exception) { UnityEngine.Object.Destroy(actor.gameObject); }
                    cleaned++;
                }
            }
            catch (Exception error) { Log("DEATH-DISGUISE cleanup failed: " + error.Message); }
            Log("DEATH-DISGUISE cleanup cleared=" + cleaned);
        }
    }

    // ---- R10.3（13.5 伪装/变形行的反例：旧形态帧与终态交错）----------------
    // 计划点名的反例是"旧形态帧与终态交错"：在**换形态的那一瞬**击杀，于是"伪装形态的旧帧""终态"和
    // "退役"三件事在线上交错。要量的是三件独立的事实，各自都能单独失败：
    //   (1) 终态的表现真的在每一端跑过（`deathFxReplays` 增量）；
    //   (2) 身体退役之后，这一端不再画出**旧形态**（伪装那一张图）——迟到帧把旧形态重新摆上去就是缺陷；
    //   (3) 退役过的身体不会被迟到帧**复活**（同一 guid 的活动身体再次出现）。
    private IEnumerator DeathDisguiseInterleaveStage(string stage)
    {
        yield return LifeBarrier(stage + "-ready");
        DisguiseCarrier carrier = FindDisguiseCarrier(stage);
        Check(carrier != null, "the build has a disguise carrier for the interleave case");
        string factsFile = Path.Combine(root, stage + "-host-A.tsv");
        string guid = carrier != null ? carrier.guid : "none";
        AIActor spawned = null;
        bool didSpawn = false, formChanged = false, killed = false, deadAtKill = false;
        Vector2 point = Vector2.zero;
        string spawnForm = "none", changeForm = "none";
        long replaysBefore = Field<long>("deathFxReplays");
        if (role == "A")
        {
            PlayerController me = GameManager.Instance.PrimaryPlayer;
            // 生成在玩家的**另一侧**（第一个探针占了右边），保证靠近就会醒。
            if (me != null) point = (Vector2)me.transform.position + new Vector2(-3f, 0f);
            if (carrier != null)
            {
                try
                {
                    spawned = AIActor.Spawn(carrier.prefab, point, GameManager.Instance.Dungeon.data.Entrance,
                        false, AIActor.AwakenAnimationType.Default, false);
                    didSpawn = spawned != null;
                    if (didSpawn && spawned.healthHaver != null) spawned.healthHaver.PreventAllDamage = false;
                }
                catch (Exception error) { Log("DEATH-DISGUISE-X spawn failed: " + error.Message); }
                if (didSpawn) spawnForm = FormNameOf(DrawnFormOf(spawned));
                PublishBossFacts(factsFile, guid, spawnForm, point);
                // 等宿主自己画出来的图**变了**（换形态真的开始），在那一刻击杀。
                float changeUntil = Time.unscaledTime + 8f;
                while (Time.unscaledTime < changeUntil)
                {
                    if (spawned == null) break;
                    string now = FormNameOf(DrawnFormOf(spawned));
                    if (now != "none" && spawnForm != "none" && now != spawnForm)
                    {
                        changeForm = now;
                        formChanged = true;
                        break;
                    }
                    yield return null;
                }
                if (formChanged && spawned != null && spawned.healthHaver != null)
                {
                    try
                    {
                        spawned.healthHaver.ApplyDamage(99999f, Vector2.zero, "life-disguise-x-probe",
                            CoreDamageTypes.None, DamageCategory.Normal);
                        if (!spawned.healthHaver.IsDead) spawned.healthHaver.Die(Vector2.zero);
                        killed = true;
                        deadAtKill = spawned.healthHaver.IsDead;
                    }
                    catch (Exception error) { Log("DEATH-DISGUISE-X kill failed: " + error.Message); }
                }
                Log("DEATH-DISGUISE-X host carrier=" + carrier.enemyName + " guid=" + guid
                    + " spawnForm=" + spawnForm + " changeForm=" + changeForm
                    + " formChanged=" + (formChanged ? 1 : 0) + " killed=" + (killed ? 1 : 0)
                    + " deadAtKill=" + (deadAtKill ? 1 : 0) + " point=" + point.ToString("F1"));
            }
        }
        else
        {
            float readUntil = Time.unscaledTime + 14f;
            while (Time.unscaledTime < readUntil)
            {
                string[] parts = File.Exists(factsFile) ? ReadBossFacts(factsFile) : null;
                if (parts != null)
                {
                    guid = parts[0];
                    spawnForm = parts[1];
                    float px, py;
                    if (float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                        && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                        point = new Vector2(px, py);
                    break;
                }
                yield return null;
            }
        }
        // 客户端要等宿主"换完形态并击杀"再开始量；宿主用击杀后的固定延时对齐。
        if (role == "A") yield return LifeDelay(stage + "-armed", 1.2f);
        yield return LifeBarrier(stage + "-armed");
        float until = Time.unscaledTime + 7f;
        int samples = 0, goneFrames = 0, reappearFrames = 0, oldFormAfterGone = 0, aliveFrames = 0;
        bool gone = false;
        string firstForm = "none", lastForm = "none";
        List<string> formsSeen = new List<string>();
        while (Time.unscaledTime < until)
        {
            samples++;
            AIActor actor = FindActorByGuid(guid);
            if (actor == null)
            {
                if (samples > 2)
                {
                    gone = true;
                    goneFrames++;
                }
            }
            else
            {
                aliveFrames++;
                if (gone) reappearFrames++;
                string form = FormNameOf(DrawnFormOf(actor));
                lastForm = form;
                if (firstForm == "none") firstForm = form;
                if (!formsSeen.Contains(form)) formsSeen.Add(form);
                // 退役之后还画出**出生时那个形态**（对 WallMimic 就是墙的伪装图）= 旧形态帧与终态交错。
                if (gone && spawnForm != "none" && form == spawnForm) oldFormAfterGone++;
            }
            yield return null;
        }
        long replays = Field<long>("deathFxReplays") - replaysBefore;
        Log("DEATH-DISGUISE-X " + stage + " role=" + role
            + " carrier=" + (carrier != null ? carrier.enemyName : "none") + " guid=" + guid
            + " hostSpawnForm=" + spawnForm
            + " firstForm=" + firstForm + " lastForm=" + lastForm
            + " forms=" + (formsSeen.Count > 0 ? string.Join(",", formsSeen.ToArray()) : "none")
            + " samples=" + samples + " aliveFrames=" + aliveFrames + " goneFrames=" + goneFrames
            + " reappearFrames=" + reappearFrames + " oldFormAfterGone=" + oldFormAfterGone
            + " deathFxReplays=" + replays + " spawned=" + (didSpawn ? 1 : 0)
            + " formChanged=" + (formChanged ? 1 : 0) + " killed=" + (killed ? 1 : 0));
        if (role == "A")
        {
            // 夹具自检：这次击杀必须真的发生在"换形态之后"（否则这一阶段什么都没量到）。
            Check(formChanged && killed && deadAtKill,
                "the interleave probe killed the disguise carrier right at its form change");
            CheckProduct(reappearFrames == 0 && oldFormAfterGone == 0,
                "the authority never draws the retired body or its old form again on " + role);
        }
        else
        {
            CheckProduct(replays >= 1, "the terminal's presentation ran on " + role + " (deathFxReplays delta)");
            CheckProduct(reappearFrames == 0,
                "no late frame resurrects the retired disguise body on " + role
                + " (reappearFrames=" + reappearFrames + ")");
            CheckProduct(oldFormAfterGone == 0,
                "no end draws the old (disguised) form after the body retired on " + role
                + " (oldFormAfterGone=" + oldFormAfterGone + ")");
        }
        if (role == "A")
        {
            int cleaned = 0;
            try
            {
                foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
                {
                    if (actor == null || actor.gameObject == null) continue;
                    if (actor.EnemyGuid != guid) continue;
                    if (actor.gameObject.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
                    try { actor.EraseFromExistence(); }
                    catch (Exception) { UnityEngine.Object.Destroy(actor.gameObject); }
                    cleaned++;
                }
            }
            catch (Exception error) { Log("DEATH-DISGUISE-X cleanup failed: " + error.Message); }
            Log("DEATH-DISGUISE-X cleanup cleared=" + cleaned);
        }
    }

    // ---- R10.3（13.5「带掉落」行）-----------------------------------------
    // 行的要求是"唯一 source roll/mint + 已授权物件运动 + loot 先到，无二次 roll"。金币那一半在 R3/货币批次
    // 已有四端证据（每端 +10）；这一行补的是**物品**那一半：权威端掉出来的东西，每一端看到的必须是同一批
    // （按 pickupId 身份比），而且接收端**没有本地自造**（本端画的那件是网络拾取物，不是本地 mint 的）。
    //
    // 载体用"必定掉落"：原生 `AIActor.AdditionalSafeItemDrops`（非空时在死亡奖励里逐件 `LootEngine.SpawnItem`，
    // 摆到房间的 best reward location），或 `AdditionalSimpleItemDrops`（以圆形散布）。两者都走产品已挂的
    // `LootEngine.SpawnItem` postfix → `WorldLootSpawnPostfix` → `ObserveLocalDrop`，也就是真实路径。
    private sealed class LootCarrier
    {
        public AIActor prefab;
        public string guid;
        public string enemyName;
        public int safeDrops;
        public int simpleDrops;
        public string itemIds = "none";
        public bool mimic;
    }

    // 地面掉落 = 带 `DebrisObject` 的 PickupObject（LootEngine.SpawnItem 生成的正是这种）。玩家身上/背包里的
    // PickupObject 没有 DebrisObject，所以不会被算进来。
    private static List<PickupObject> GroundPickups()
    {
        List<PickupObject> found = new List<PickupObject>();
        try
        {
            foreach (PickupObject pickup in UnityEngine.Object.FindObjectsOfType<PickupObject>())
            {
                if (pickup == null || pickup.gameObject == null) continue;
                if (pickup.GetComponent<DebrisObject>() == null) continue;
                // **可见且激活**才算"场上的地面掉落"：宝箱把内容物实例化成未激活的隐藏子物体，
                // 它们也有 DebrisObject，但对玩家不可见、也不是"掉在地上的东西"。不做这一步，
                // 读数会把隐藏内容物当成"只存在于某一端的掉落"（本轮三枚 `297/coin` 就是这么来的假读数：
                // 我的 `CurrencyPickup.Start` 钩子从未被调用，正是因为未激活的对象不跑 `Start`）。
                if (!pickup.gameObject.activeInHierarchy) continue;
                if (pickup.sprite == null || !pickup.sprite.enabled) continue;
                found.Add(pickup);
            }
        }
        catch (Exception) { }
        return found;
    }

    private string GroundLootFacts(Vector2 point, float radius, out int unregistered)
    {
        unregistered = 0;
        string facts = "none";
        int count = 0;
        float limit = radius * radius;
        bool anywhere = radius <= 0f;
        try
        {
            IDictionary netByObject = Map("netPickupsByObject");
            List<PickupObject> pickups = GroundPickups();
            for (int i = 0; i < pickups.Count; i++)
            {
                PickupObject pickup = pickups[i];
                Vector2 position = pickup.transform.position;
                if (!anywhere && (position - point).sqrMagnitude > limit) continue;
                bool registered = false;
                bool coinRegistered = false;
                bool escrow = false;
                bool announced = false;
                try
                {
                    registered = netByObject != null && netByObject.Contains(pickup.GetInstanceID());
                    IDictionary coinByObject = Map("coinIdByObject");
                    coinRegistered = coinByObject != null && coinByObject.Contains(pickup.GetInstanceID());
                    IDictionary pendingDrops = Map("pendingLocalDrops");
                    if (pendingDrops != null && pendingDrops.Contains(pickup.GetInstanceID())) escrow = true;
                    // 本端自己造、主机还没采纳的币：产品把它握在 `announcedCoins` 里。这个形状必须
                    // 算"未登记"，否则"换登记表"会顺手放过本地自造。
                    IDictionary announcedCoins = Map("announcedCoins");
                    if (announcedCoins != null)
                    {
                        foreach (DictionaryEntry announceEntry in announcedCoins)
                        {
                            object announcedCoin = announceEntry.Value;
                            if (announcedCoin == null) continue;
                            FieldInfo pickupField = announcedCoin.GetType().GetField("pickup",
                                BindingFlags.Instance | BindingFlags.Public);
                            object held = pickupField != null ? pickupField.GetValue(announcedCoin) : null;
                            if (held is PickupObject && ReferenceEquals(held, pickup)) { announced = true; break; }
                        }
                    }
                }
                catch (Exception) { }
                // 网络性按类型看登记表：装备看装备表，货币看货币表（产品的币从不进装备表）。
                bool networked = pickup is CurrencyPickup ? coinRegistered : registered;
                if (!networked || announced) unregistered++;
                count++;
                // 名字与 kind 一起记：只记 id 无法判断这件东西是什么、该不该被共享（本轮 A 端那件
                // `297` 就是"只存在于宿主、未登记"的读数，需要靠名字定位它来自哪条原生路径）。
                // 状态位一起记：`enabled=false` 的组件不会跑 `Start`/`Awake`，"可见但从未被产品观察"
                // 就是这个形状；`preventPickup` 表示原生把它挡在可拾取之外。
                DebrisObject debrisOf = pickup.GetComponent<DebrisObject>();
                string entry = pickup.PickupObjectId
                    + (pickup is CurrencyPickup ? "/coin" : "/" + pickup.name)
                    + "#" + position.x.ToString("F0", CultureInfo.InvariantCulture)
                    + "/" + position.y.ToString("F0", CultureInfo.InvariantCulture)
                    + " en" + (pickup.enabled ? 1 : 0)
                    + " cr" + (coinRegistered ? 1 : 0) + " pd" + (escrow ? 1 : 0)
                    + (pickup is CurrencyPickup && ((CurrencyPickup)pickup).PreventPickup ? "!prevent" : "")
                    + " db" + (debrisOf != null && debrisOf.HasBeenTriggered ? 1 : 0)
                    + (networked && !announced ? "" : (announced ? "!self" : "!"));
                facts = facts == "none" ? entry : facts + "," + entry;
            }
        }
        catch (Exception error) { Log("DEATH-LOOT facts failed: " + error.Message); }
        return count + "[" + facts + "]";
    }

    // 这一端场上的地面掉落，按 pickupId 去重排序——身份对账用。
    private static string GroundLootIds()
    {
        List<int> ids = new List<int>();
        try
        {
            List<PickupObject> pickups = GroundPickups();
            for (int i = 0; i < pickups.Count; i++)
            {
                int id = pickups[i].PickupObjectId;
                if (!ids.Contains(id)) ids.Add(id);
            }
        }
        catch (Exception) { }
        ids.Sort();
        if (ids.Count == 0) return "none";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < ids.Count; i++)
        {
            if (i > 0) text.Append(",");
            text.Append(ids[i]);
        }
        return text.ToString();
    }

    private LootCarrier FindLootCarrier(string stage)
    {
        LootCarrier best = null;
        int scanned = 0, withSafe = 0, withSimple = 0, mimics = 0, bestScore = -1;
        try
        {
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                AIActor prefab = null;
                try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                catch (Exception) { }
                if (prefab == null) continue;
                scanned++;
                int safe = prefab.AdditionalSafeItemDrops != null ? prefab.AdditionalSafeItemDrops.Count : 0;
                int simple = prefab.AdditionalSimpleItemDrops != null ? prefab.AdditionalSimpleItemDrops.Count : 0;
                if (safe == 0 && simple == 0) continue;
                if (safe > 0) withSafe++;
                if (simple > 0) withSimple++;
                LootCarrier candidate = new LootCarrier();
                candidate.prefab = prefab;
                candidate.guid = entry.myGuid;
                candidate.enemyName = prefab.name;
                candidate.safeDrops = safe;
                candidate.simpleDrops = simple;
                try { candidate.mimic = prefab.IsMimicEnemy; } catch (Exception) { }
                if (candidate.mimic) mimics++;
                string ids = "none";
                for (int i = 0; i < safe; i++)
                {
                    PickupObject item = prefab.AdditionalSafeItemDrops[i];
                    if (item == null) continue;
                    string one = item.PickupObjectId.ToString(CultureInfo.InvariantCulture);
                    ids = ids == "none" ? one : ids + "," + one;
                }
                for (int i = 0; i < simple; i++)
                {
                    PickupObject item = prefab.AdditionalSimpleItemDrops[i];
                    if (item == null) continue;
                    string one = item.PickupObjectId.ToString(CultureInfo.InvariantCulture);
                    ids = ids == "none" ? one : ids + "," + one;
                }
                candidate.itemIds = ids;
                Log("DEATH-LOOT asset role=" + role + " name=" + prefab.name + " guid=" + entry.myGuid
                    + " safe=" + safe + " simple=" + simple + " ids=" + ids
                    + " mimic=" + (candidate.mimic ? 1 : 0)
                    + " bossBar=" + (prefab.healthHaver != null ? (int)prefab.healthHaver.bossHealthBar : -1)
                    + " bossTab=" + (entry.isInBossTab ? 1 : 0));
                // 优先"必定掉落 + 不带开场演出 + 非 Boss 表"：泛用、确定、不牵扯 Boss 房流程。
                int score = (safe > 0 ? 100 : 0) + (simple > 0 ? 10 : 0)
                    + (prefab.GetComponentInChildren<GenericIntroDoer>(true) == null ? 1 : 0)
                    + (entry.isInBossTab ? 0 : 1);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }
        }
        catch (Exception error) { Log("DEATH-LOOT asset scan failed role=" + role + ": " + error.Message); }
        Log("DEATH-LOOT asset scan role=" + role + " scanned=" + scanned + " withSafe=" + withSafe
            + " withSimple=" + withSimple + " mimics=" + mimics
            + " carrier=" + (best != null ? best.enemyName + "/safe" + best.safeDrops + ",simple" + best.simpleDrops
                + " ids=" + best.itemIds : "none"));
        return best;
    }

    // 阶段边界的地面掉落读数：把"哪一阶段的击杀铸出了这件东西"钉死。只记事实，不判失败。
    private void MarkGroundLoot(string mark)
    {
        int unregistered;
        GameManager gm = GameManager.Instance;
        Log("DEATH-LOOT mark role=" + role + " at=" + mark + " ids=" + GroundLootIds()
            + " facts=" + GroundLootFacts(Vector2.zero, -1f, out unregistered)
            + " unregistered=" + unregistered
            + " gm=" + (gm == null ? "null" : (gm.IsFoyer ? "foyer"
                : (gm.IsLoadingLevel ? "loading" : "in-game"))));
    }

    private IEnumerator DeathLootStage(string stage)
    {
        yield return LifeBarrier(stage + "-ready");
        LootCarrier carrier = FindLootCarrier(stage);
        // 本版**没有**任何敌人带 `AdditionalSafeItemDrops`/`AdditionalSimpleItemDrops`（257 条全扫，
        // 见资产扫描行），所以"必定掉落"没有载体：这一行就只能量**真实击杀掉出来的东西**（Boss/终点
        // 死亡控制器自己造的金币就是这一类），因此这里不设"必须有载体"的判据，判据落在身份对账上。
        Log("DEATH-LOOT " + stage + " carrier-carried=" + (carrier != null ? carrier.enemyName : "none")
            + " (no guaranteed-drop enemy in this build: " + (carrier == null ? 1 : 0) + ")");
        yield return LifeBarrier(stage + "-probe-ready");
        string factsFile = Path.Combine(root, stage + "-host-A.tsv");
        string idsFile = Path.Combine(root, stage + "-ids-A.tsv");
        AIActor spawned = null;
        bool didSpawn = false, killed = false;
        Vector2 point = Vector2.zero;
        string guid = carrier != null ? carrier.guid : "none";
        {
            // 基线：本探针一件东西都还没掉之前，这一端场上已经有的地面掉落（含"只存在于某一端"的差异）。
            int baselineUnregistered;
            Log("DEATH-LOOT " + stage + " baseline role=" + role
                + " ids=" + GroundLootIds()
                + " facts=" + GroundLootFacts(Vector2.zero, -1f, out baselineUnregistered)
                + " unregistered=" + baselineUnregistered);
        }
        if (role == "A")
        {
            Vector2 spot = Vector2.zero;
            bool haveSpot = false;
            try
            {
                IDictionary players = Map("remotePlayers");
                PlayerController me = GameManager.Instance.PrimaryPlayer;
                foreach (DictionaryEntry pair in players)
                {
                    object peer = pair.Value;
                    if (peer == null) continue;
                    Vector3 net = Value<Vector3>(peer, "netPos");
                    Vector2 candidate = new Vector2(net.x, net.y) + new Vector2(3.5f, 0f);
                    if (me != null && (candidate - (Vector2)me.transform.position).sqrMagnitude < 36f) continue;
                    spot = candidate;
                    haveSpot = true;
                    break;
                }
            }
            catch (Exception error) { Log("DEATH-LOOT point failed: " + error.Message); }
            if (!haveSpot)
            {
                PlayerController me = GameManager.Instance.PrimaryPlayer;
                if (me != null) spot = (Vector2)me.transform.position + new Vector2(8f, 0f);
            }
            point = spot;
            if (carrier != null)
            {
                try
                {
                    spawned = AIActor.Spawn(carrier.prefab, point, GameManager.Instance.Dungeon.data.Entrance,
                        false, AIActor.AwakenAnimationType.Default, false);
                    didSpawn = spawned != null;
                    if (didSpawn && spawned.healthHaver != null) spawned.healthHaver.PreventAllDamage = false;
                }
                catch (Exception error) { Log("DEATH-LOOT spawn failed: " + error.Message); }
            }
            Log("DEATH-LOOT " + stage + " host carrier="
                + (carrier != null ? carrier.enemyName + " guid=" + guid + " safe=" + carrier.safeDrops
                    + " simple=" + carrier.simpleDrops + " ids=" + carrier.itemIds : "none")
                + " point=" + point.ToString("F1") + " spawned=" + (didSpawn ? 1 : 0));
            PublishBossFacts(factsFile, guid, "loot", point);
            yield return LifeDelay(stage + "-spawned", 0.6f);
            if (didSpawn && spawned != null && spawned.healthHaver != null)
            {
                try
                {
                    spawned.healthHaver.ApplyDamage(99999f, Vector2.zero, "life-loot-probe",
                        CoreDamageTypes.None, DamageCategory.Normal);
                    if (!spawned.healthHaver.IsDead) spawned.healthHaver.Die(Vector2.zero);
                    killed = spawned.healthHaver.IsDead;
                }
                catch (Exception error) { Log("DEATH-LOOT kill failed: " + error.Message); }
            }
        }
        else
        {
            float readUntil = Time.unscaledTime + 12f;
            while (Time.unscaledTime < readUntil)
            {
                string[] parts = File.Exists(factsFile) ? ReadBossFacts(factsFile) : null;
                if (parts != null)
                {
                    guid = parts[0];
                    float px, py;
                    if (float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                        && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                        point = new Vector2(px, py);
                    break;
                }
                yield return null;
            }
        }
        yield return LifeBarrier(stage + "-killed");
        float until = Time.unscaledTime + 8f;
        int samples = 0, nearMax = 0, unregisteredMax = 0;
        string factsNear = "none", factsAnywhere = "none";
        bool lootSeenBeforeBodyGone = false;
        while (Time.unscaledTime < until)
        {
            samples++;
            int unregisteredNear, unregisteredAny;
            string near = GroundLootFacts(point, 12f, out unregisteredNear);
            string anywhere = GroundLootFacts(point, -1f, out unregisteredAny);
            int nearCount = 0;
            int bracket = near.IndexOf('[');
            if (bracket > 0) int.TryParse(near.Substring(0, bracket), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out nearCount);
            if (nearCount > nearMax) { nearMax = nearCount; factsNear = near; }
            if (factsAnywhere == "none" || (anywhere != "none" && anywhere != "0[none]")) factsAnywhere = anywhere;
            if (unregisteredAny > unregisteredMax) unregisteredMax = unregisteredAny;
            if (nearCount > 0 && FindActorByGuid(guid) != null) lootSeenBeforeBodyGone = true;
            yield return null;
        }
        Log("DEATH-LOOT " + stage + " role=" + role + " coinStats=obs"
            + FieldOr<long>("coinSpawnsObserved", -1L)
            + "/miss" + FieldOr<long>("coinSourceMisses", -1L)
            + "/cap" + FieldOr<long>("coinTerminalCapacityHolds", -1L)
            + "/world" + (Map("worldCoins") != null ? Map("worldCoins").Count : -1)
            + " entries=" + FieldOr<long>("coinEntriesByStart", -1L)
            + "/" + FieldOr<long>("coinEntriesByTrigger", -1L)
            + " errs=" + FieldOr<long>("coinEntryErrors", -1L)
            + " tracePickups=" + FieldOr<long>("groundLootTracePickups", -1L)
            + " sweeps="
            + FieldOr<long>("groundLootSweeps", -1L) + " sweepAdopted="
            + FieldOr<long>("groundLootSweepAdopted", -1L) + " sweepErrors="
            + FieldOr<long>("groundLootSweepErrors", -1L) + " carrier="
            + (carrier != null ? carrier.enemyName : "none") + " guid=" + guid
            + " samples=" + samples + " near=" + nearMax + " nearFacts=" + factsNear
            + " anywhere=" + factsAnywhere + " unregistered=" + unregisteredMax
            + " lootWhileBodyAlive=" + (lootSeenBeforeBodyGone ? 1 : 0)
            + " meta=reg" + FieldOr<long>("metaCoinsRegistered", -1L)
            + "/rep" + FieldOr<long>("metaReplicasMade", -1L)
            + "/claims" + FieldOr<long>("metaCoinClaimsServed", -1L)
            + " sent" + FieldOr<long>("metaCoinClaimsSent", -1L)
            + "/host" + FieldOr<long>("metaCoinsCollectedNative", -1L)
            + " ghost" + FieldOr<long>("metaGhostTouches", -1L)
            + " errs" + FieldOr<long>("metaCoinErrors", -1L)
            + " adopted" + FieldOr<long>("metaCoinsAdopted", -1L)
            + " wallet=" + WalletNow()
            + " walletAtBoss=" + walletAtBoss
            + " killed=" + (killed ? 1 : 0));
        LogCoinCandidates(point);
        // 权威端把"它这一次真的掉出来的身份集"落盘，供各端对账（不是判据本身，判据在下面按身份比）。
        if (role == "A")
        {
            // 权威端把"这一次真的掉出来的身份集"落盘，接收端按身份对账（比的是 pickupId，不是位置）。
            string authorityIds = GroundLootIds();
            PublishBossFacts(idsFile, authorityIds, "loot", Vector2.zero);
            Log("DEATH-LOOT " + stage + " authorityDrop=" + authorityIds + " killed=" + (killed ? 1 : 0));
            int cleaned = 0;
            try
            {
                foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
                {
                    if (actor == null || actor.gameObject == null) continue;
                    if (actor.EnemyGuid != guid) continue;
                    if (actor.gameObject.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
                    try { actor.EraseFromExistence(); }
                    catch (Exception) { UnityEngine.Object.Destroy(actor.gameObject); }
                    cleaned++;
                }
            }
            catch (Exception error) { Log("DEATH-LOOT cleanup failed: " + error.Message); }
            Log("DEATH-LOOT cleanup cleared=" + cleaned);
        }
        // 判据（第一版）：权威端确实掉了东西，而且接收端画出来的每一件都必须是**网络拾取物**
        // （`netPickupsByObject` 里有登记），也就是"不是本地自造"。
        if (role == "A")
        {
            CheckProduct(nearMax >= 1 || factsAnywhere != "0[none]",
                "the authority's own death really dropped ground loot");
        }
        else
        {
            CheckProduct(unregisteredMax == 0,
                "every ground pickup this end draws is a network pickup, not a local mint on " + role
                + " (unregistered=" + unregisteredMax + ")");
            // 身份对账：等权威把它的身份集落盘（有界），再比同一批 pickupId。
            string authorityIds = "none";
            float idUntil = Time.unscaledTime + 12f;
            while (Time.unscaledTime < idUntil)
            {
                string[] parts = File.Exists(idsFile) ? ReadBossFacts(idsFile) : null;
                if (parts != null) { authorityIds = parts[0]; break; }
                yield return null;
            }
            string mine = GroundLootIds();
            Log("DEATH-LOOT " + stage + " role=" + role + " authorityIds=" + authorityIds + " thisEndIds=" + mine);
            CheckProduct(authorityIds == mine,
                "every end shows the same ground-loot identities as the authority on " + role
                + " (authority=" + authorityIds + ", thisEnd=" + mine + ")");
        }
    }

    // 窄用例：**进场 → 四人全死 → 只看多人自绘结算页**。
    private IEnumerator RunWipeOnlyCase()
    {
        yield return LifeBarrier("wipe-only-ready");
        if (failed) yield break;
        yield return LifeDelay("wipe-only settle before the kill", 1.0f);
        if (failed) yield break;
        // 直接进入联机倒地状态，不调用原版 PlayerController.Die：窄用例不应播放准星/射击死亡演出。
        Invoke("ForceLocalPlayerDownForSettlement");
        yield return LifeBarrier("wipe-only-down");
        if (failed) yield break;
        yield return WaitFor("wipe-only: custom settlement handoff fires", delegate
        {
            return Field<bool>("gameOverRequested");
        }, 30f);
        Check(Field<bool>("gameOverRequested"),
            "the four-player wipe hands off to the custom multiplayer settlement on " + role);
        Check(!Field<bool>("nativeDeathPageOwnsSettlement"),
            "the native death page does not own the wipe result on " + role);
        Check(Field<string>("deathSummaryOpenReport") == "custom",
            "the wipe uses the custom settlement path without the native death animation on " + role
            + " (" + Field<string>("deathSummaryOpenReport") + ")");
        yield return WaitFor("wipe-only: custom settlement becomes visible", delegate
        {
            return Field<bool>("settlementVisible") && Field<long>("settlementCardsDrawn") > 0;
        }, 30f);
        yield return WaitFor("wipe-only: custom settlement freezes its shared result", delegate
        {
            return Field<bool>("settlementFinalized");
        }, 40f);
        yield return LifeDelay("wipe-only: custom cards finish rendering", 1.0f);
        string cards = Field<string>("settlementCardReport");
        Log("WIPE-ONLY on " + role + ": custom=true visible=" + Field<bool>("settlementVisible")
            + " finalized=" + Field<bool>("settlementFinalized") + " cards=" + cards
            + " nativePages=" + Field<long>("deathSummaryPagesSeen"));
        Check(Field<bool>("settlementVisible") && !Field<bool>("nativeDeathPageOwnsSettlement"),
            "only the custom multiplayer settlement is visible on " + role);
        Check(Field<long>("settlementCardsDrawn") > 0 && cards.StartsWith("cards=4"),
            "the custom result renders four real participant cards on " + role + " (" + cards + ")");
        Check(Field<long>("deathSummaryPagesSeen") == 0,
            "the wipe does not open the native death page or its death animation on " + role);
        for (int shot = 0; shot < 4; shot++)
        {
            yield return LifeDelay("wipe-only custom capture " + shot, 0.8f);
            yield return Capture(shot == 0 ? "wipe-custom-settlement" : "wipe-custom-settlement-" + shot);
        }
        yield return LifeBarrier("wipe-only-done");
        WriteLifecycleProductState();
    }

    private IEnumerator RunLifecycleScenario(bool probesOnly, bool wipeOnly)
    {
        yield return WaitFor("lifecycle main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return WaitFor("lifecycle character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        FoyerCharacterSelectFlag chosen = null;
        string character = Characters[Array.IndexOf(Roles, role)];
        bool wantAlt = RoleWantsAltCostume();
        bool altFlagsInFoyer = false;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
        {
            if (flag.CharacterPrefabPath != character) continue;
            if (flag.IsAlternateCostume) altFlagsInFoyer = true;
            if (flag.IsAlternateCostume == wantAlt && flag.CanBeSelected()) { chosen = flag; break; }
        }
        // 这条存档里备用服装旗标通常根本不在场（解锁条件没满足）。原生在选中这种旗标时调用的正是
        // `PlayerController.SwapToAlternateCostume()`（decompiled/Foyer.cs:588），所以这里退到同一步
        // API：角色真的穿上备用服装、姿态带上 FlagAltCostume，接收端的 ApplyRemoteCostume 才被真正执行。
        bool altViaSwap = false;
        if (chosen == null && wantAlt)
        {
            foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
                if (flag.CharacterPrefabPath == character && !flag.IsAlternateCostume && flag.CanBeSelected())
                { chosen = flag; break; }
            altViaSwap = chosen != null;
        }
        Check(chosen != null, "lifecycle requested character is selectable (alternate costume="
            + (wantAlt ? 1 : 0) + (altViaSwap ? ", via the native swap API" : "") + ")");
        Log("REMOTE-MODEL life-alt role=" + role + " requested=" + (wantAlt ? 1 : 0)
            + " altFlagsInFoyer=" + (altFlagsInFoyer ? 1 : 0) + " viaSwap=" + (altViaSwap ? 1 : 0));
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        yield return WaitFor("lifecycle native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        if (altViaSwap)
        {
            GameManager.Instance.PrimaryPlayer.SwapToAlternateCostume();
            Check(GameManager.Instance.PrimaryPlayer.IsUsingAlternateCostume,
                "lifecycle role " + role + " really wears the alternate costume (native swap API)");
        }
        // A requested character that never made it into the run must not read as "the model was
        // fine": the fixture names the character it asked for and the identity the game gave it.
        int characterIndex = Array.IndexOf(Roles, role);
        Log("REMOTE-MODEL life-select role=" + role + " requested=" + character
            + " altRequested=" + (wantAlt ? 1 : 0)
            + " altActual=" + (GameManager.Instance.PrimaryPlayer.IsUsingAlternateCostume ? 1 : 0)
            + " identity=" + (int)GameManager.Instance.PrimaryPlayer.characterIdentity
            + " wantedIdentity=" + Identities[characterIndex]
            + " library=" + ModelFacts(GameManager.Instance.PrimaryPlayer.sprite,
                GameManager.Instance.PrimaryPlayer.spriteAnimator));
        Check(RoleCharacterOverridden() == false
            || (int)GameManager.Instance.PrimaryPlayer.characterIdentity == Identities[characterIndex]
            || Identities[characterIndex] < 0,
            "lifecycle role " + role + " really is the requested character " + character
            + " (identity " + GameManager.Instance.PrimaryPlayer.characterIdentity + ")");
        GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
        Mark("selected");
        yield return WaitFor("all four lifecycle character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("lifecycle three peers", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        // 主机的准备位由 `FoyerAssemblyMask()` 逐帧派生（站在门前），不是夹具置的布尔量。
        // 四端都到齐之后，`TickFoyerGate` 会自己 `RequestLobbyStart()`，这里不再手动按一次。
        yield return SetLobbyReadyAndDepart();
        if (failed) yield break;
        if (role == "A") GameManager.Instance.InitializeForRunWithSeed(438270);
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        yield return WaitFor("lifecycle native castle", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 60f);
        if (failed) yield break;
        initialLifeGunCount = GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Count;
        yield return LifeFormation("life-start");
        if (failed) yield break;
        // wipe-only 是结算页的窄测试：进场并确认四端形成安全队形后，直接进入真实全灭
        // 交接，不运行与结算无关的 combat/incoming-attack 断言，避免角色差异把测试挡在结算之前。
        if (wipeOnly)
        {
            yield return RunWipeOnlyCase();
            yield break;
        }
        // #413 A4 只要「进层 → 掉坑 → 倒地 → 救起」，不依赖战斗场景的敌人生成与开火断言。
        // 掉坑档单独跑时先走它，避免战斗档的既有缺口把本票的窗口挡在前面。
        if (lifePitCase)
        {
            // 掉坑档自成一段：下面各段都假定「每端正好 1 死 1 救」，这里跑完直接收尾，
            // 不去碰那些账本基线。四端仍要一起走完，否则 barrier 会对不齐。
            yield return PitFallStage("A", "B", "pit-A");
            yield return PitFallStage("D", "C", "pit-D");
            yield return LifeBarrier("life-pit-complete");
            yield return MetaCollectStage();
            WriteLifecycleProductState();
            yield break;
        }
        yield return RunCombatScenario();
        if (failed) yield break;
        yield return RunIncomingAttackScenario();
        if (failed) yield break;
        if (role == "B")
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Gun ground = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(38).gameObject,
                player.CenterPosition, Quaternion.identity).GetComponent<Gun>();
            ground.Pickup(player);
            player.CurrentGun.ammo = 13;
        }
        yield return LifeBarrier("life-inventory");
        // 全库身体探测先于"每个端画的是不是同一具身体"的窗口跑：它不动游戏状态，只读本安装里每个
        // 角色 prefab 的身体归属，用来判定接收端那条挑身体的规则是否与原生代码一致。
        yield return CharacterBodyProbeStage("life-body-probe");
        if (failed) yield break;
        // 用户报的缺陷落在这里：B 刚刚换过手持武器，所以"每个端画出来的身体是否还是同一个模型"要在
        // 换枪之后再问一次。
        if (probesOnly)
        {
            // 进场基线：**任何探针动手之前**，这一端场上已经有的地面掉落。它把"预置在世界里的东西"与
            // "这次击杀掉出来的东西"分开——本轮 A 端那件 `297/coin` 到底是哪一种，靠这条读数定性。
            {
                int unregistered;
                Log("DEATH-LOOT entry-baseline role=" + role + " ids=" + GroundLootIds()
                    + " facts=" + GroundLootFacts(Vector2.zero, -1f, out unregistered)
                    + " unregistered=" + unregistered);
            }
            // 造币路径诊断（只记录）：定位"只存在于权威端的那枚金币是谁造的"。
            InstallCoinTraceHooks();
            // 把对账诊断的落盘路径交给产品（产品侧只写文件、不打日志）。
            try
            {
                FieldInfo traceField = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                    .GetField("groundLootTracePath", BindingFlags.Static | BindingFlags.Public);
                string tracePath = Path.Combine(root, "sweep-trace-" + role + ".tsv");
                if (traceField != null) traceField.SetValue(null, tracePath);
                object readback = traceField != null ? traceField.GetValue(null) : null;
                Log("sweep trace path set: field=" + (traceField != null ? 1 : 0)
                    + " value=" + (readback == null ? "null" : readback.ToString()));
            }
            catch (Exception error) { Log("sweep trace path failed: " + error.Message); }
            LogSweepBridge("after-set");
            // 死亡矩阵场景：世界里此刻四端都已到位，这里只跑两个探针，之后直接收尾。
            if (deathProbe) yield return DeathExplodeStage("life-death");
            walletAtBoss = WalletNow();
            MarkGroundLoot("after-explode");
            if (deathProbe) yield return DeathSplitStage("life-split");
            MarkGroundLoot("after-split");
            if (deathProbe) yield return DeathBossStage("life-boss");
            MarkGroundLoot("after-boss");
            ReportCoinTrace("after-boss");
            if (deathProbe) yield return DeathDisguiseStage("life-disguise");
            MarkGroundLoot("after-disguise");
            if (deathProbe) yield return DeathDisguiseInterleaveStage("life-disguise-x");
            MarkGroundLoot("after-interleave");
            if (deathProbe) yield return DeathLootStage("life-loot");
            yield return MetaCollectStage();
            WriteLifecycleProductState();
            yield return LifeBarrier("lifecycle-complete");
            yield break;
        }
        yield return RemoteModelParityStage("life-model");
        if (failed) yield break;
        if (captureModelFrames) yield return ScreenCaptureStage("life-frame");
        if (fireProbe) yield return FireStatusStage("life-fire");
        yield return DownLifePlayer("B", 1, "down-b");
        if (failed) yield break;
        yield return Capture("life-down");
        // R10.1 (plan 13.2) counterexample: what each process *draws* for the downed teammate,
        // measured here - after the down is replicated, before any rescue - and with no product
        // change.  The implementation batch replaces this stage's reading with the product claim.
        yield return DownedPresentationStage("B", "down-b");
        if (failed) yield break;
        yield return TwoRescuerStage("B", "two-rescuers");
        if (failed) yield break;
        yield return RescueInterruptions();
        if (failed) yield break;
        // P5-28：`-etgm-life-pause 1` 时，B（倒地者）在整段救援里开着自己的原生 ESC 菜单；
        // 默认（无此开关）逐字走原来那一句。
        if (lifePauseCase) yield return PausedRescueLifePlayer("C", "B", "rescue-c-b");
        else yield return RescueLifePlayer("C", "B", "rescue-c-b");
        if (failed) yield break;
        yield return WaitFor("native revival protection expires before the next real wound", delegate
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            return role != "B" || (player.healthHaver.IsVulnerable && !player.spriteAnimator.QueryInvulnerabilityFrame());
        }, 6f);
        if (failed) yield break;
        if (role == "B")
        {
            Gun gun = FindOwnedEquipment(38) as Gun;
            Check(gun != null && gun.ammo == 13, "rescue preserves the downed player's actual gun ammunition");
            GameManager.Instance.PrimaryPlayer.healthHaver.ApplyDamage(0.5f, Vector2.zero, "etgm-after-revive",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        }
        yield return LifeDelay("repeated revival snapshots arrive", 0.8f);
        if (role == "B")
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.GetCurrentHealth() == 0.5f,
                "repeated host revival state never heals twice");
        yield return LifeBarrier("no-double-revival");

        foreach (string victim in new string[] { "C", "D", "A" })
        {
            string rescuer = victim == "C" ? "D" : victim == "D" ? "A" : "B";
            yield return DownLifePlayer(victim, 1, "down-" + victim);
            if (failed) yield break;
            yield return RescueLifePlayer(rescuer, victim, "rescue-" + rescuer + "-" + victim);
            if (failed) yield break;
        }
        for (int slot = 0; slot < 4; slot++)
        {
            object stats = Map("runStats")[slot];
            Check(Value<int>(stats, "deaths") == 1 && Value<int>(stats, "revives") == 1,
                "slot " + slot + " has exactly one downing and one completed rescue");
        }
        yield return LifeBarrier("four-rescues");
        // 掉坑档在进场后已经跑过（见 `lifePitCase` 那段），这里不再重复。
        // R12（计划 14.3.3）：最后的倒地之前先记下这一端的会话坐标，冻结之后要证明冻结表
        // 说的"冻结拍/切口/成员版本"确实落在这一刻之后、而且不越界。
        // §11.95（计划 14.4）：给这一端起一个**长中文名**，强制重新公告一次（走真实的
        // `MsgPlayerName` 通路）。冻结后的结算表要用它验证"长名截断 + 完整 tooltip"。
        if (role == "C")
        {
            SetFieldValue("localPlayerName", "地牢里的第四个倒霉蛋");
            SetFieldValue("playerNameAnnounced", false);
            SetFieldValue("playerNameSendTimer", 0f);
            Log("VIEW long name announced=" + Field<string>("localPlayerName"));
        }
        lifeTickBefore = Field<uint>("sessionTick");
        lifeCutBefore = Field<long>("appliedHitOrdinal");
        lifeMembershipBefore = Field<uint>("rosterRevision");
        if (lifecycleMissingEnd)
        {
            // 真实缺端：这一端从此刻起一个外发包都不发，权威端那边它的传输会自然过期
            // （`PeerTimeout` 8 秒），然后才轮到最后一波倒地与冻结。
            if (role == "C")
            {
                lifecycleSilent = true;
                Log("LIFECYCLE silence armed cut=" + lifeCutBefore);
            }
            yield return LifeBarrier("wipe-silence-armed");
            if (role == "A")
            {
                yield return WaitFor("the silent participant's transport expires before the last wipe",
                    delegate { return !Map("remotePlayers").Contains(2); }, 25f);
                if (failed) yield break;
                Log("LIFECYCLE counterpart expired roster=" + Field<uint>("rosterRevision")
                    + " participants=" + Map("participants").Count);
            }
            yield return LifeBarrier("wipe-silence-expired");
        }
        // 缺端模式：静音的那一端**不参与**最后一波倒地的会合（它连自己的行动都发不出去），
        // 所以剩下的三个端才是这一段的参与者；这就是"冻结时少一个端"这件事本身。
        if (lifecycleBacklogBurst)
        {
            // 注入点：权威端这一帧的命中工作量被占满、延后队列不许落地。之后客户端打出的
            // **真实**命中请求只会排进那个队列——这就是计划 14.3.4 说的"已接纳的因果事件
            // 还没落地"的现场。
            if (role == "A") lifecycleHoldBacklog = true;
            yield return LifeBarrier("backlog-hold-armed");
            if (role != "A")
            {
                Vector2 spot = GameManager.Instance.PrimaryPlayer.CenterPosition;
                AIActor target = NearestEnemyNear(spot, 40f);
                Check(target != null, "the backlog burst has a real enemy to shoot on " + role);
                if (failed) yield break;
                // 这一靶子要活着撑到"落地被放回来"那一刻：目标死了的话，那些被按住的命中
                // 释放时只会被当成无效请求丢掉，量不到"晚到的已接纳事务真的落地"。
                // 抬高它的当前血量不改玩法，只是让这一档的反例真的成立。
                target.healthHaver.ForceSetCurrentHealth(500f);
                Log("LIFECYCLE backlog target " + target.name + " hp="
                    + target.healthHaver.GetCurrentHealth());
                for (int shot = 0; shot < 6 && !failed; shot++)
                {
                    yield return FireCombatShot(target, 1f);
                    yield return LifeDelay("backlog burst shot " + (shot + 1), 0.25f);
                }
                Log("LIFECYCLE backlog burst fired reported=" + Field<long>("enemyHitsReported"));
            }
            if (role == "A")
            {
                yield return WaitFor("accepted hit requests pile up in the authority's deferred queue",
                    delegate { return Field<int>("deferredHostHitCount") > 0; }, 25f);
                lifeBacklogBefore = Field<int>("deferredHostHitCount");
                Check(lifeBacklogBefore > 0,
                    "real client hits are held in the authority's deferred queue (backlog="
                    + lifeBacklogBefore + ")");
            }
            yield return LifeBarrier("backlog-piled");
            if (failed) yield break;
        }
        string[] wipeOrder = lifecycleMissingEnd
            ? new string[] { "B", "D", "A" } : new string[] { "B", "C", "D", "A" };
        string[] liveRoles = lifecycleMissingEnd
            ? new string[] { "A", "B", "D" } : ActiveRoles();
        string[] quietRoles = stageRoles;
        if (lifecycleMissingEnd)
        {
            stageRoles = liveRoles;
            lifeBarrierRoles = liveRoles;
        }
        if (lifecycleMissingEnd && role == "C")
        {
            // 静音期间权威端已经不认识这条连接了（传输过期即回收），所以它**收不到**冻结包。
            // 它要等到权威端那边宣布缺端冻结完成，再把自己放回网上，然后才收到那份**完整**的
            // 冻结结果（计划 14.3.5：重连/晚加入直接收完整冻结结果，不重播整局伤害）。
            // 顺序不能反：反了就是"它等一个只有它自己能触发的结果"。
            yield return WaitFor("the authority reports the missing-end freeze",
                delegate { return File.Exists(Path.Combine(root, "A/settlement-frozen-missing.ok")); }, 60f);
            if (failed) yield break;
            lifecycleSilent = false;
            Log("LIFECYCLE silence released before the settlement replay");
            yield return WaitFor("the restored link receives the frozen settlement",
                delegate { return Field<bool>("settlementFinalized"); }, 40f);
        }
        else
        {
            foreach (string victim in wipeOrder)
            {
                if (lifecycleMissingEnd) yield return DownLifePlayerWhileMissing(victim, 2, "wipe-" + victim);
                else yield return DownLifePlayer(victim, 2, "wipe-" + victim);
                if (failed) break;
            }
        }
        if (!failed)
            yield return WaitFor("all authoritative final statistics arrive", delegate { return Field<bool>("settlementFinalized"); }, 25f);
        stageRoles = quietRoles;
        // 缺端窗口到此结束：后面的会合（读坐标、放回链路、ACK、重启）又是四个端的事。
        lifeBarrierRoles = null;
        if (failed) yield break;
        WriteLifecycleSettlement();
        WriteLifecycleFreeze();
        Check(Map("settlementStats").Count == 4, "final table includes all four participants");
        for (int slot = 0; slot < 4; slot++)
        {
            object stats = Map("settlementStats")[slot];
            // 缺端模式下 slot 2 在最后一波倒地时不在网上（它只保留了此前那一次倒地/救援），
            // 其余三端照旧两死一救——这不是"少算"，而是这一档自己造成的现场。
            // `-etgm-life-pit 1` 时 A/D 在掉坑档里各多一次，所以基线再 +1。
            int expectedDeaths = lifecycleMissingEnd && slot == 2 ? 1 : 2;
            Check(Value<int>(stats, "deaths") == expectedDeaths && Value<int>(stats, "revives") == 1,
                "final slot " + slot + " keeps authoritative downing and rescue totals (deaths="
                + Value<int>(stats, "deaths") + " expected=" + expectedDeaths + ")");
        }
        // 掉坑那 0.5 点是打在自己身上的 `damageTaken`，不进 `damageDealt` 的 60 点基线。
        Check(Math.Abs(TotalDamage() - 60d) < 0.001d,
            "final damage remains the actual sixty-point native enemy health loss");
        // R11（计划 14.3.3）：冻结记录集的**校验和**四端必须一致——ACK 带回的是各端自己按记录
        // 逐字节算出来的那个值，主机不一致就计入 `settlementAckMismatch`（它必须为 0）。
        settlementChecksums[role] = Field<uint>("settlementChecksum");
        Check(settlementChecksums[role] != 0u,
            "the frozen settlement carries a real checksum on " + role + " ("
            + settlementChecksums[role] + ")");
        Check(Field<long>("settlementChecksumRejected") == 0L
            && Field<long>("settlementProtocolRejected") == 0L,
            "no settlement datagram was refused on " + role);
        // R12（计划 14.3.3）：`Begin(settlementId, branch, freezeTick, commitCut, membershipRevision)`
        // ——冻结表得说得出"我是哪一次结算、在哪条分支上、冻结在哪一拍、算到哪个切口、
        // 谁在场是第几版"，四端还必须读到同一份（四端一致性在 runner 里逐列比）。
        Guid settlementId = Field<Guid>("settlementId");
        Guid settlementBranch = Field<Guid>("settlementBranch");
        uint freezeTick = Field<uint>("settlementFreezeTick");
        uint membership = Field<uint>("settlementMembershipRevision");
        byte integrity = Field<byte>("settlementIntegrity");
        lifeCutAfter = Field<long>("appliedHitOrdinal");
        long cut = Field<long>("settlementCommitCut");
        Check(settlementId != Guid.Empty && settlementBranch != Guid.Empty,
            "the frozen settlement names its own instance and branch on " + role + " (id="
            + settlementId.ToString("N") + " branch=" + settlementBranch.ToString("N") + ")");
        Check(freezeTick > 0u && membership > 0u && cut >= 0L,
            "the frozen settlement carries real begin coordinates on " + role + " (freezeTick="
            + freezeTick + " cut=" + cut + " membership=" + membership + ")");
        if (role == "A")
        {
            Check(freezeTick >= lifeTickBefore && freezeTick <= Field<uint>("sessionTick"),
                "the freeze tick is a real point on this session's clock (before=" + lifeTickBefore
                + " freeze=" + freezeTick + " now=" + Field<uint>("sessionTick") + ")");
            Check(cut >= lifeCutBefore && cut <= lifeCutAfter,
                "the commit cut is inside the window this end actually applied (before="
                + lifeCutBefore + " cut=" + cut + " now=" + lifeCutAfter + ")");
            Check(membership >= lifeMembershipBefore,
                "the membership revision covers every join and leave this run saw (before="
                + lifeMembershipBefore + " frozen=" + membership + ")");
            Check(Field<long>("settlementAckIdMismatch") == 0L,
                "every acknowledgement named this settlement instance (mismatch="
                + Field<long>("settlementAckIdMismatch") + ")");
        }
        if (lifecycleBacklogBurst)
        {
            // 未定事务那一半（计划 14.3.4）：冻结时队列里还有已接纳、没落地的命中，所以这一份表
            // 必须标"不完整（未落地事务 N）"，而**不是**当成零、也不是无限期等下去（有限期限 3 秒）。
            lifeBacklogAfter = Field<int>("deferredHostHitCount");
            Check((integrity & 2) != 0,
                "a settlement frozen with accepted-but-unapplied hits is marked incomplete on " + role
                + " (integrity=" + integrity + " backlog=" + Field<long>("settlementIncompleteBacklog") + ")");
            // 未落地的事务同时意味着那几个客户端**没法**确认最终状态（它们的命中还在等确认，
            // `pendingEnemyHits` 非空）。以前这一条会让冻结无限期等下去——现在它是有界的，
            // 而且把"谁没确认"标了出来（这是这一批驱动出来的第三个真问题）。
            Check((integrity & 8) != 0,
                "ends that could not confirm their final state are marked on " + role
                + " (integrity=" + integrity + " unconfirmed=" + Field<byte>("settlementUnconfirmedSlots") + ")");
            if (role == "A")
                Check(Field<long>("settlementUnconfirmedFreezes") >= 1L,
                    "the unconfirmed freeze is counted on the authority ("
                    + Field<long>("settlementUnconfirmedFreezes") + ")");
            Check(Field<long>("settlementIncompleteBacklog") > 0,
                "the frozen table records how many accepted transactions were still in flight on "
                + role + " (" + Field<long>("settlementIncompleteBacklog") + ")");
            if (role == "A")
                Check(Field<long>("settlementIncompleteFreezes") >= 1L,
                    "the incomplete freeze is counted on the authority (" + Field<long>("settlementIncompleteFreezes") + ")");
        }
        if (lifecycleMissingEnd)
        {
            // 缺端那一半（计划 14.3.4）：这一份表**必须**标出不完整，而且不能把缺的那一端
            // 写成 0——它名下的数字还是它自己的（identity 与 totals 都在四端 tsv 里逐列比过）。
            Check((integrity & 4) != 0,
                "a settlement frozen without a live participant is marked incomplete on " + role
                + " (integrity=" + integrity + ")");
            Check(Value<double>(Map("settlementStats")[2], "damageTaken") >= 0.5d,
                "the missing participant's own totals stay in the frozen table on " + role
                + " (taken=" + Value<double>(Map("settlementStats")[2], "damageTaken") + ")");
        }
        else if (!lifecycleBacklogBurst)
        {
            // 完整那一半：已接纳的事务在冻结前都落地了（`SettlementPendingBacklog()==0`），
            // 所以这一份表标的是"完整"，而不是"看起来完整"。
            Check(integrity == 1,
                "the frozen settlement is marked complete when every accepted event landed on "
                + role + " (integrity=" + integrity + " backlog=" + Field<long>("settlementIncompleteBacklog") + ")");
        }
        if (role == "A")
        {
            yield return LifeDelay("settlement acknowledgements carry checksums back", 1.5f);
            Check(Field<long>("settlementAckMismatch") == 0L,
                "every settlement acknowledgement matched the authority's checksum (mismatch="
                + Field<long>("settlementAckMismatch") + ")");
        }
        // ---- §11.95（计划 14.4）结算视图：view-model、重建纪律、排序、页签、明细、窄窗口、长名 ----
        if (Field<bool>("settlementFinalized") || Field<bool>("settlementPending"))
        {
            // 视图是**懒重建**的：命令改的是输入，重建发生在下一帧的绘制里。所以先空跑两帧
            // 让冻结造成的第一次重建落定，再开始量"静止窗口里不再重建"。
            yield return null;
            yield return null;
            long buildsBefore = Field<long>("settlementViewModelBuilds");
            long drawsBefore = Field<long>("settlementViewModelDraws");
            yield return LifeDelay("the settlement panel draws without rebuilding", 1.2f);
            long buildsIdle = Field<long>("settlementViewModelBuilds");
            long drawsIdle = Field<long>("settlementViewModelDraws");
            // 【已停用绘制】用户 2026-09-18：自绘面板不再显示，所以"静止窗口里要画够 20 帧"
            // 这条不再成立（`draws` 恒为 0）。**"视图只重建一次"这条性质保留**——它是数据层的
            // 事实（冻结之后不再重建），与画不画无关。
            Check(buildsIdle == buildsBefore,
                "the settlement view is built once and not rebuilt afterwards on " + role
                + " (builds " + buildsBefore + "->" + buildsIdle + ", draws "
                + drawsBefore + "->" + drawsIdle + " with the panel retired)");
            object view = Field<object>("settlementView");
            Check(view != null, "the settlement view-model exists on " + role);
            if (view == null) { }
            else
            {
                IList rows = Value<IList>(view, "rows");
                Check(rows != null && rows.Count == 4,
                    "the view-model carries one row per slot on " + role + " (rows="
                    + (rows == null ? -1 : rows.Count) + ")");
                // §11.100（用户 2026-09-18 的卡片式结算界面）：每张卡要带六个统计格（造成伤害/
                // 承受伤害/对首领伤害/击杀/倒地/救援）与真实道具图标；没有来源的格子留空而不是 0。
                object card = null;
                if (rows != null)
                    for (int i = 0; i < rows.Count; i++)
                        if (Value<int>(rows[i], "slot") == 1) card = rows[i];
                IList labels = card == null ? null : Value<IList>(card, "statLabels");
                IList values = card == null ? null : Value<IList>(card, "statValues");
                Check(labels != null && labels.Count == 6 && values != null && values.Count == 6,
                    "every card carries the six statistic cells on " + role + " (cells="
                    + (labels == null ? -1 : labels.Count) + ")");
                Check(labels != null && labels.Count == 6
                    && Convert.ToString(labels[0]) == "造成伤害"
                    && Convert.ToString(labels[2]) == "对首领伤害"
                    && Convert.ToString(labels[5]) == "救援次数",
                    "the card cells are the ones the reference image shows on " + role
                    + " (" + (labels == null ? "none" : string.Join("/", ToStrings(labels))) + ")");
                IList items = card == null ? null : Value<IList>(card, "items");
                Check(items != null && items.Count > 0,
                    "the card carries this run's real equipment ids on " + role + " (items="
                    + (items == null ? -1 : items.Count) + ")");
                // 卡片内的文字用**屏幕像素**判：名字那一带必须出现非底色像素。
                // 早先这条断言读的是逐字字形的调用计数，但卡片已经改用标签绘制
                // （逐字字形在这一处调用栈位置拿不到可用的 GUI 绘制状态，调用计数正常而
                // 像素不落地——实测 `20260918-162605-928`）。像素判据更接近"用户真的看得见"，
                // 也不会因为实现换了一条绘制路径就失去意义。
                // 【已停用绘制】卡片文字的像素判据随面板停用（面板不再绘制，像素恒为 0）。
                // 卡片这一层的文字内容仍由上面的六个统计格/道具 id 断言覆盖。
                // 卡片画在取景框**之外**（按比例缩放整排），所以计的是"这份报告里画了几张"，
                // 不是"滚动视图里画了几张"——后者现在恒为 0，改版前那版才用它。
                // 【已停用绘制】"总览页真的按卡片版式画出来"随面板停用（它读的是绘制报告）。
                // 版式相关的量值（`settlementCardReport`）仍在诊断里可见，只是不再当判据。
                string title = Value<string>(view, "titleLine");
                string scope = Value<string>(view, "scopeLine");
                Check(title.Contains("团队总伤害") && title.Contains("战斗时长") && title.Contains("首领"),
                    "the overview header carries team damage, run duration and bosses on " + role
                    + " (" + title + ")");
                Check(scope.Contains("历史参与者") && scope.Contains("未归属伤害") && scope.Contains("数据完整性"),
                    "the scope line carries history, unattributed damage and integrity on " + role
                    + " (" + scope + ")");
                // §11.97（计划 14.3.4/14.4）：缺端那一档里，**哪一端**没确认必须是接收端自己能读到的
                // 事实——§11.94 只把这一位留在主机上，客户端在完整性那一行上只能说"不完整"。
                if (lifecycleMissingEnd)
                {
                    byte missing = Field<byte>("settlementMissingSlots");
                    Check((missing & 4) != 0,
                        "the end that was off the wire is named as a missing end on " + role
                        + " (unsupported flags=" + Field<byte>("settlementIntegrity") + ")");
                    Check(scope.Contains("缺端：") && scope.Contains("P3"),
                        "the integrity line names the missing slot on " + role + " (" + scope + ")");
                }
                // 长中文名：显示名被截断、tooltip 保留完整名字（计划 14.4）。
                object carrier = null;
                for (int i = 0; i < rows.Count; i++)
                    if (Value<int>(rows[i], "slot") == 2) carrier = rows[i];
                string label = carrier == null ? "" : Value<string>(carrier, "label");
                string tooltip = carrier == null ? "" : Value<string>(carrier, "tooltip");
                // 线上名字的上限是 24 个 UTF-8 字节（8 个汉字，`PlayerNameMaxBytes`），
                // 所以"完整名字"就是这份 24 字节的名字；单元格再截到 6 字符 + 省略号。
                Check(tooltip.Length >= 8 && label != tooltip && label.Length <= 7,
                    "a long Chinese name is truncated in the cell and kept whole in the tooltip on "
                    + role + " (label=" + label + " tooltip=" + tooltip + " chars=" + tooltip.Length + ")");
                // §11.96（计划 14.3.7）：参战时长已经上线——有记录的参与者必须给出权威端累计的真实
                // 秒数，"未知"只留给真的没有这一项数据的记录；伤害 0 的那一槽仍然显示 0 而不是 "-"。
                for (int i = 0; i < rows.Count; i++)
                {
                    object row = rows[i];
                    string participation = Value<string>(row, "participation");
                    Check(Value<bool>(row, "known")
                        ? participation.EndsWith("s", StringComparison.Ordinal)
                        : participation == "未知",
                        "participation time comes from the authority on " + role + " (slot="
                        + Value<int>(row, "slot") + " " + participation + ")");
                    if (Value<double>(row, "damageValue") == 0d && Value<bool>(row, "known"))
                        Check(Value<string>(row, "damage") == "0",
                            "a real zero stays a zero in the table on " + role);
                }
                // 参战时长是**权威端**的数：主机把自己的逐槽秒数写进四端共享的会合文件，
                // 三个客户端拿自己收到的冻结表逐槽对——"客户端显示的数与权威端一致"这条
                // 必须在客户端那一侧真的比过（§11.89 的教训：拿进程内表比就是空转）。
                // 排序：按伤害降序 == 夹具自己按结算表算出来的顺序；再回到 slot 顺序。
                InvokeScoreboard("SettlementCycleSort");
                yield return null;
                yield return null;
                long buildsSorted = Field<long>("settlementViewModelBuilds");
                Check(buildsSorted == buildsIdle + 1,
                    "changing the sort rebuilds the view exactly once on " + role + " ("
                    + buildsIdle + "->" + buildsSorted + ")");
                object sorted = Field<object>("settlementView");
                IList sortedRows = Value<IList>(sorted, "rows");
                double previous = double.MaxValue;
                bool descending = true;
                for (int i = 0; i < sortedRows.Count; i++)
                {
                    double value = Value<double>(sortedRows[i], "damageValue");
                    if (value > previous + 0.001d) descending = false;
                    previous = value;
                }
                Check(descending, "the damage sort is really ordered on " + role + " ("
                    + RowOrderText(sortedRows) + ")");
                InvokeScoreboard("SettlementRestoreSlotOrder");
                yield return null;
                yield return null;
                object restored = Field<object>("settlementView");
                IList restoredRows = Value<IList>(restored, "rows");
                bool slotOrder = true;
                for (int i = 0; i < restoredRows.Count; i++)
                    if (Value<int>(restoredRows[i], "slot") != i) slotOrder = false;
                Check(slotOrder, "restoring the slot order really restores it on " + role
                    + " (" + RowOrderText(restoredRows) + ")");
                // 页签（计划 14.4 的四页）：首领 / 房间 / 联机 各看一遍再回到总览。
                InvokeScoreboard("SettlementCycleTab");
                yield return null;
                yield return null;
                object bossTab = Field<object>("settlementView");
                string bossLine = Value<string>(bossTab, "bossLine");
                Check(Value<int>(bossTab, "tab") == 1 && bossLine.Contains("本局首领"),
                    "the boss tab counts the run's bosses on " + role + " (" + bossLine + ")");
                InvokeScoreboard("SettlementCycleTab");
                yield return null;
                yield return null;
                object roomTab = Field<object>("settlementView");
                IList rooms = Value<IList>(roomTab, "rooms");
                Check(Value<int>(roomTab, "tab") == 2 && rooms != null && rooms.Count >= 1,
                    "the room tab carries a per-room ledger on " + role + " (rooms="
                    + (rooms == null ? -1 : rooms.Count) + ")");
                InvokeScoreboard("SettlementCycleTab");
                yield return null;
                yield return null;
                object network = Field<object>("settlementView");
                IList lines = Value<IList>(network, "networkLines");
                Check(Value<int>(network, "tab") == 3 && lines != null && lines.Count >= 4
                    && Convert.ToString(lines[0]).Contains("p95"),
                    "the network tab shows link quality on its own on " + role + " ("
                    + (lines == null || lines.Count == 0 ? "none" : Convert.ToString(lines[0])) + ")");
                InvokeScoreboard("SettlementCycleTab");
                // 个人明细：选中一行之后明细行说的是那个人。
                InvokeScoreboard("SettlementSelectSlot", 1);
                yield return null;
                yield return null;
                object detail = Field<object>("settlementView");
                int selected = Value<int>(detail, "selectedSlot");
                string detailLine = Value<string>(detail, "detailLine");
                Check(selected >= 0 && selected <= 3 && detailLine.Contains("个人明细"),
                    "selecting a participant produces a personal detail line on " + role
                    + " (slot=" + selected + " " + detailLine + ")");
                // 【已停用】用户 2026-09-18：这张自绘面板不再显示，它的 IMGUI 布局断言随之停用
                // （面板绘制入口已直接返回，`settlementDetailLineWidth` 等量值恒为 0，留着必然判红）。
                // 上面那条"选中参与者产生个人明细行"仍然保留：它量的是**面板数据层**（视图模型
                // 里的选中项与明细文本），与是否显示无关，冻结账本身仍要被断言。
                // 停用的只有下面这三条纯排版断言（单行裁剪、明细行放得下、格子不被切）。
            }
        }
        if (lifecycleMissingEnd && role == "A") Mark("settlement-frozen-missing");
        yield return LifeBarrier("settlement-provenance-read");
        if (lifecycleBacklogBurst)
        {
            // 计划 14.3.5：冻结之后这张表**不许悄悄变动**。把落地放回来，让那些已接纳的命中
            // 真的应用下去（权威端的切口因此增长），冻结表（校验和与逐槽数字）必须一字不动。
            lifeCutAtFreeze = Field<long>("appliedHitOrdinal");
            lifeFrozenSlot2Damage = Value<double>(Map("settlementStats")[2], "damageDealt");
            lifeFrozenChecksum = Field<uint>("settlementChecksum");
            lifeFrozenRevision = Field<uint>("settlementRevision");
            lifeFrozenId = Field<Guid>("settlementId");
            // "冻结表带着不完整记录"这条必须在**放开落地之前**、四端**一起**量：主机一放开就会
            // 落地完并发补正（计划 14.3.5），那一刻 backlog 已经归零。第一次实跑 A 端把这条放在
            // 放开之后（`20260918-114307-602`：A 红、B/C/D 绿）就是栽在这里。
            Check(Field<bool>("settlementFinalized") && Field<long>("settlementIncompleteBacklog") > 0,
                "the freeze keeps its incomplete record without rewriting it on " + role
                + " (backlog=" + Field<long>("settlementIncompleteBacklog")
                + " integrity=" + Field<byte>("settlementIntegrity") + ")");
            yield return LifeBarrier("backlog-freeze-read");
            // 旧表在放开之前一字不动（主机放开之后会立刻换新表，所以这条也必须先量）。
            Check(Field<uint>("settlementChecksum") == lifeFrozenChecksum
                || Field<Guid>("settlementId") != lifeFrozenId,
                "the frozen table is never rewritten in place on " + role + " (checksum="
                + Field<uint>("settlementChecksum") + " frozen=" + lifeFrozenChecksum
                + " id changed=" + (Field<Guid>("settlementId") != lifeFrozenId) + ")");
            if (role == "A")
            {
                lifecycleHoldBacklog = false;
                yield return WaitFor("the held hits land once the freeze is over",
                    delegate { return Field<int>("deferredHostHitCount") == 0; }, 25f);
                Check(Field<long>("appliedHitOrdinal") > lifeCutAtFreeze,
                    "the held hits really applied after the freeze (cut " + lifeCutAtFreeze + " -> "
                    + Field<long>("appliedHitOrdinal") + " applied=" + Field<long>("enemyHitsApplied")
                    + " backlog=" + Field<int>("deferredHostHitCount") + ")");
            }
            yield return LifeBarrier("backlog-released");
            // §11.100（计划 14.3.5）：补正只能走**显式的新 revision**——权威端重新冻一张表（新的
            // settlementId/冻结拍/切口/revision/校验和）并广播；接收端按"版本前进"收下新版、
            // 旧版作废。这里量三件事：权威端真的发过补正、四端都收下了新版、新版与旧版不是同一张表。
            // 权威端要等"这一批已接纳的命中真的落地完"才发补正，所以先由主机等到队列清空
            // （别的端在屏障前面等），四端再一起读版本号——第一次实跑是各端各等各的，主机那一侧
            // 的发布还没发生就断言了（实测 `20260918-111926-061`）。
            if (role == "A")
                yield return WaitFor("the corrected settlement waits for the queue to drain",
                    delegate { return Field<int>("deferredHostHitCount") == 0; }, 25f);
            yield return LifeDelay("the explicit settlement correction is published", 3.0f);
            yield return LifeBarrier("settlement-correction");
            uint revisionNow = Field<uint>("settlementRevision");
            uint revisionAfter = revisionNow;
            Check(unchecked((int)(revisionNow - lifeFrozenRevision)) > 0,
                "the corrected settlement is a newer revision on " + role + " ("
                + lifeFrozenRevision + " -> " + revisionNow + ")");
            Check(Field<uint>("settlementChecksum") != lifeFrozenChecksum
                || Field<Guid>("settlementId") != lifeFrozenId,
                "the corrected settlement is a new table, not the old one rewritten on " + role
                + " (checksum " + lifeFrozenChecksum + " -> " + Field<uint>("settlementChecksum")
                + " corrections=" + Field<long>("settlementCorrectionsApplied") + ")");
            yield return WaitFor("the corrected settlement arrives on every end", delegate
            {
                return Field<long>("settlementIncompleteBacklog") == 0
                    && Field<uint>("settlementRevision") == revisionNow;
            }, 20f);
            Check(Field<long>("settlementIncompleteBacklog") == 0
                && Field<uint>("settlementRevision") == revisionNow,
                "the corrected settlement no longer reports an unlanded backlog on " + role
                + " (backlog=" + Field<long>("settlementIncompleteBacklog")
                + " integrity=" + Field<byte>("settlementIntegrity")
                + " revision=" + Field<uint>("settlementRevision") + ")");
            if (role == "A")
                Check(Field<long>("settlementCorrectionsSent") >= 1
                    && revisionNow > lifeFrozenRevision
                    && Field<uint>("settlementCommitCut") > lifeCutAtFreeze,
                    "the authority published the correction explicitly on " + role
                    + " (sent=" + Field<long>("settlementCorrectionsSent")
                    + " events=" + Field<long>("settlementCorrectionEvents")
                    + " revision=" + revisionNow + " cut=" + Field<long>("settlementCommitCut")
                    + " frozenCut=" + lifeCutAtFreeze + ")");
            else
                Check(Field<long>("settlementCorrectionsApplied") >= 1,
                    "the client applied the corrected revision instead of the stale one on " + role
                    + " (applied=" + Field<long>("settlementCorrectionsApplied") + ")");
        }
        if (lifecycleMissingEnd && role == "A")
            yield return WaitFor("the missing end is back on the wire after the freeze",
                delegate { return Map("remotePlayers").Count == 3; }, 25f);
        // §11.98（计划 14.4 的"房间"页签）：房间账同样是权威端的事实。这一条必须放在"离线的端
        // 回到线上"之后——缺端那一档里 slot 2 整段不在线上，屏障在它回来之前永远等不齐
        // （第一次实跑就是这么超时的：`20260918-091452-753` 四端在 `settlement-rooms` 上超时）。
        if (role == "A")
            WriteOnce(Path.Combine(root, "settlement-rooms-host.txt"), RoomLedgerEvidence());
        yield return LifeBarrier("settlement-rooms");
        InvokeScoreboard("SettlementCycleTab");
        InvokeScoreboard("SettlementCycleTab");
        yield return null;
        yield return null;
        CheckRoomLedger();
        // §11.96（计划 14.3.7）：参战时长是**权威端**的数——主机把冻结表里逐槽的秒数写进四端共享的
        // 会合文件，三个客户端拿自己收到的冻结表逐槽对。这一步必须放在"离线的那个端回来之后"：
        // 缺端那一档里 slot 2 整段不在线上，屏障在它回来之前永远等不齐（第一次实跑就是这么超时的：
        // `20260918-081158-847` 四端在 `settlement-participation` 上等到超时）。
        if (role == "A")
            WriteOnce(Path.Combine(root, "settlement-participation-host.txt"), ParticipationEvidence());
        yield return LifeBarrier("settlement-participation");
        CheckParticipantParticipation();
        // 截图前回到**总览**页：卡片排版就在那一页（用户 2026-09-18 的参考图），
        // 停在房间页截出来的图看不到卡片。
        // 【已停用】自绘面板不再显示，所以"切到总览页再截图""字形方块诊断图""关闭/重开面板"
        // 这一组动作与断言一并停用。原版结算页的截图与断言在下面的 death-summary 段。
        yield return LifeDelay("duplicate final-result retries arrive", 0.7f);
        // 这里原来是"最终结果之后自绘面板不显示""面板键不能把它带回来"两句，出自"原生页接管"
        // 那一版设计。它们与同一段 30 行之后的判据（自绘结算必须可见、且是唯一的结果界面）
        // 互相矛盾：中间没有任何产品动作能先隐藏再显示，而夹具自己按一次面板键就会把标志翻掉
        // （实测 `20260919-051315-498`：`settlement visible on … frame=5503` →
        // `settlement visible off paused=True finalized=True frame=6118`）。
        // 所以这里改成当下设计的判据——最终结果页必须留着、面板键不能把它关掉；
        // "已退役的旧面板不许出现、不许被带回来"那两句移到本局结束之后，那里它才是可判的
        // （见 `the coordinated restart returns to the foyer` 之后）。
        Invoke("ToggleNetworkUi");
        Check(Field<bool>("settlementVisible"),
            "the final result page stays up and the panel key cannot dismiss it on " + role);
        // R11（用户 2026-09-18）：**在原版结算画面上的队友显示与切换**。
        // 页面跟着游戏自己的死亡流程出现（用户 2026-09-18 定：不抢它的生命周期），
        // 所以这里**不去人为打开它**，只读"它开着的时候插件有没有接上"。
        // 判据分两层：曾经出现过（`seen` 峰值）与接上之后的真实读数。
        // 全灭结算现在完全由自绘多人页面负责：不调用原版 DoGameOver，不创建原版死亡页，
        // 所以这段断言只检查纯自绘页面与真实冻结数据。
        yield return LifeBarrier("death-summary-open");
        yield return WaitFor("the custom multiplayer settlement is visible", delegate
        {
            return Field<bool>("settlementVisible") && Field<bool>("settlementFinalized")
                && Field<long>("settlementCardsDrawn") > 0;
        }, 30f);
        string customCards = Field<string>("settlementCardReport");
        Log("DEATH-SUMMARY custom on " + role + ": visible=" + Field<bool>("settlementVisible")
            + " finalized=" + Field<bool>("settlementFinalized") + " cards=" + customCards
            + " nativePages=" + Field<long>("deathSummaryPagesSeen"));
        Check(Field<bool>("settlementVisible") && !Field<bool>("nativeDeathPageOwnsSettlement"),
            "the custom multiplayer settlement is the only result UI on " + role);
        Check(Field<long>("settlementCardsDrawn") > 0 && customCards.StartsWith("cards=4"),
            "the custom result renders four real participant cards on " + role + " (" + customCards + ")");
        Check(Field<long>("deathSummaryPagesSeen") == 0,
            "the full lifecycle does not open the native death page or death animation on " + role);
        for (int shot = 0; shot < 2; shot++)
        {
            yield return LifeDelay("custom death settlement capture " + shot, 0.8f);
            yield return Capture(shot == 0 ? "custom-death-settlement" : "custom-death-settlement-" + shot);
        }
        yield return LifeBarrier("death-summary-done");
        Screen.SetResolution(640, 360, false);
        yield return WaitFor("compact result viewport", delegate { return Screen.width == 640 && Screen.height == 360; }, 8f);
        if (failed) yield break;
        yield return null;
        yield return null;
        // 【已停用】同上：窄窗口这一档的两条排版断言随面板停用。仍然在这里换一次分辨率，
        // 因为下面那批断言要的是这个窗口尺寸下的真实读数。
        Screen.SetResolution(640, 360, false);
        Screen.SetResolution(960, 540, false);
        if (role != "A")
            // 突发事件那一档里客户端**不会**发那条"最终状态就绪"：它的命中请求还被权威端按着，
            // `pendingEnemyHits` 非空——这正是这一档要量的东西。所以这里只要求那一条可以在
            // 缺省流程里丢的包在缺省流程里丢过，别的四条照旧。
            Check(droppedDownSnapshot && droppedDeathReport && droppedFinalResult && droppedFinalAck
                && (droppedFinalReady || lifecycleBacklogBurst),
                "downing and settlement recovery were exercised with deliberate packet loss"
                + (lifecycleBacklogBurst && !droppedFinalReady
                    ? " (no final-ready barrier while the held hits were unacknowledged)" : ""));
        else
        {
            yield return WaitFor("all three final settlements acknowledged", delegate
            {
                return Field<HashSet<Guid>>("settlementAcknowledged").Count == 3;
            }, 10f);
        }
        if (failed) yield break;
        uint epoch = Field<uint>("sessionEpoch");
        yield return LifeBarrier("settlement-verified");
        if (role == "A") Invoke("RestartToFoyer");
        // A coordinated restart lands the whole party back in the Breach, not
        // a new first floor: the run is torn down but the session survives.
        yield return WaitFor("the coordinated restart returns to the foyer", delegate
        {
            GameManager gm = GameManager.Instance;
            return gm != null && gm.IsFoyer && !gm.IsLoadingLevel && !Field<bool>("sessionStarted");
        }, 70f);
        if (failed) yield break;
        Check(GameManager.Instance.IsFoyer, "restart lands in the multiplayer foyer, not a new first floor");
        // "已退役的旧面板不许出现 / 面板键不能把它带回来"这两句从结算末段搬到这里：只有在这一局
        // 真正结束（回前厅、结算层复位）之后，"不显示"才是这一局该有的状态；放在结算末段会与
        // 同一段"自绘结算必须可见"直接打架（那两句原本就是被停用的"关闭/重开面板"组里漏掉的）。
        yield return WaitFor("the settlement layer is retired after the run",
            delegate { return !Field<bool>("settlementVisible"); }, 20f);
        if (failed) yield break;
        Invoke("ToggleNetworkUi");
        Check(!Field<bool>("settlementVisible"),
            "the panel key command cannot bring the retired settlement panel back on " + role);
        yield return WaitFor("the party stays connected in the foyer", delegate
        {
            int expected = role == "A" ? 3 : 1;
            return Map("peers").Count == expected && Map("ghosts").Count == 3;
        }, 40f);
        if (failed) yield break;
        // 到了前厅再量一次：这一刻起不再有新的活跃帧，而且我们改过的可见性已经还原。
        yield return LifeDelay("the foyer HUD scope is sampled", 0.6f);
        yield return null;
        yield return null;
        long activeInFoyer = Field<long>("consumablesHudActedFrames");
        yield return LifeDelay("the foyer HUD scope stays idle", 1.0f);
        Check(Field<long>("consumablesHudActedFrames") == activeInFoyer,
            "the coin counter hook stops acting once the party is back in the foyer on " + role
            + " (active " + activeInFoyer + "->" + Field<long>("consumablesHudActedFrames")
            + " restores=" + Field<long>("consumablesHudRestores") + ")");
        Check(Field<bool>("sessionStarted") == false || GameManager.Instance.IsFoyer,
            "the foyer really is the foyer when the HUD scope is measured on " + role
            + " (isFoyer=" + GameManager.Instance.IsFoyer
            + " override=" + GameManager.Instance.CurrentLevelOverrideState + ")");
        Check(Map("peers").Count == (role == "A" ? 3 : 1),
            "the network session survives the foyer restart");
        // Walk the party to the front door; the gate starts the new run.
        FoyerGungeonDoor door = Field<FoyerGungeonDoor>("foyerPartyDoor");
        Check(door != null && door.specRigidbody != null, "the foyer gate re-arms after the restart");
        if (failed) yield break;
        Vector2 doorPoint = door.specRigidbody.UnitCenter + Vector2.down * 1.5f;
        Vector2[] doorSpots = new Vector2[] { doorPoint + Vector2.up * 1.5f, doorPoint + Vector2.left,
            doorPoint + Vector2.right, doorPoint + Vector2.down };
        GameManager.Instance.PrimaryPlayer.WarpToPoint(doorSpots[Field<byte>("mySlot")], false, true);
        yield return WaitFor("the gate starts the new coordinated run", delegate
        {
            return Field<uint>("sessionEpoch") != epoch
                && RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 90f);
        if (failed) yield break;
        PlayerController fresh = GameManager.Instance.PrimaryPlayer;
        Check(!fresh.healthHaver.IsDead && fresh.healthHaver.GetCurrentHealth() == 3f
            && !fresh.healthHaver.PreventAllDamage && !Field<bool>("localDowned"),
            "native restart creates an alive unprotected player");
        Check(fresh.inventory.AllGuns.Count == initialLifeGunCount && FindOwnedEquipment(38) == null,
            "native restart resets inventory instead of carrying the old run's equipment");
        Check(!Field<bool>("settlementFinalized") && Map("settlementStats").Count == 0,
            "a new session clears the old frozen table");
        // §11.99（计划 14.4 的 ConsumablesHud 作用域）：作用域只看**游戏自己的状态**——
        // 进到地牢里那几帧真的在管（写次数从 0 变成几个具体次数），一旦回到前厅就不再动 UI。
        // 判据落在三条可读的事上：会话内的活跃帧、会话内**真的写了几次**（"不每帧覆盖所有 UI"）、
        // 以及回到前厅之后不再有新的活跃帧。
        yield return LifeDelay("the run HUD scope is sampled", 1.2f);
        long activeInRun = Field<long>("consumablesHudActedFrames");
        long writesInRun = Field<long>("consumablesHudWrites");
        Check(activeInRun > 0 && writesInRun > 0 && writesInRun <= 8,
            "the coin counter hook is active inside the run and only writes what it must on " + role
            + " (active=" + activeInRun + " writes=" + writesInRun
            + " restores=" + Field<long>("consumablesHudRestores") + ")");
        yield return LifeFormation("restart");
        if (failed) yield break;
        // R12：把"哪一槽、什么值"写进失败信息——上一版只报超时，看不出是哪一条记录残留
        // （第一次实测只能确认 A 干净、B/C/D 不干净）。
        string cleanText = "none";
        float cleanUntil = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < cleanUntil)
        {
            cleanText = RunStatsText();
            if (RunStatsClean()) break;
            yield return null;
        }
        Check(RunStatsClean(), "new-run statistics are clean on every slot (" + cleanText + ")");
        if (failed) yield break;
        yield return WaitForEnemyConvergence("restart");
        if (failed) yield break;
        WriteState("restart");
        yield return Capture("life-restart");
        yield return LifeBarrier("lifecycle-complete");
        WriteLifecycleProductState();
    }

    // 产品断言账目落盘：`CheckProduct` 的失败不进夹具的 RESULT 计数，所以 runner 只看 RESULT 行时
    // "每端 PRODUCT-FAIL"仍会读成 FOUR-PLAYER-PASS（本批之前就是这样）。这里把本端的产品检查数与
    // 失败数写成与地牢场景同形的状态文件，runner 据此单独裁决 productResult。
    private void WriteLifecycleProductState()
    {
        string path = Path.Combine(directory, "lifecycle-" + role + ".tsv");
        using (StreamWriter file = new StreamWriter(path, false, Encoding.UTF8))
        {
            file.WriteLine("role\tscenario\tslot\tproductChecks\tproductFailures");
            file.WriteLine(role + "\tlifecycle\t" + Field<byte>("mySlot") + "\t"
                + productChecks + "\t" + productFailures);
        }
        Log("LIFECYCLE-RESULT role=" + role + " productChecks=" + productChecks
            + " productFailures=" + productFailures);
    }

    private static readonly Dictionary<string, uint> settlementChecksums = new Dictionary<string, uint>();

    // 冻结表的坐标（逐端一份，runner 逐列比四端是否一致）。
    private void WriteLifecycleFreeze()
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "settlement-freeze.tsv"), false, Encoding.UTF8))
        {
            // unconfirmed 是 §11.97 上线的"谁没确认"逐端掩码：四个端的这一列必须逐字一致，
            // 于是 runner 的后置校验能一起比到它。
            file.WriteLine("id	branch	freezeTick	commitCut	membership	integrity	backlog	missing	unconfirmed	checksum");
            file.WriteLine(Field<Guid>("settlementId").ToString("N") + "	"
                + Field<Guid>("settlementBranch").ToString("N") + "	"
                + Field<uint>("settlementFreezeTick") + "	"
                + Field<long>("settlementCommitCut") + "	"
                + Field<uint>("settlementMembershipRevision") + "	"
                + Field<byte>("settlementIntegrity") + "	"
                + Field<long>("settlementIncompleteBacklog") + "	"
                + Field<byte>("settlementMissingSlots") + "	"
                + Field<byte>("settlementUnconfirmedSlots") + "	"
                + Field<uint>("settlementChecksum"));
        }
    }

    // §11.98（计划 14.4 的"房间"页签）：冻结后的房间账（每个房间的伤害/击杀/首领），一行一房间。
    // 会合文件写的是**权威端自己的房间账**（冻结快照），不是当前页签上那一份字符串——页签是懒
    // 重建的，刚切过去的那一帧还可能显示上一次的内容（实测 `20260918-094413-005`：主机写下的
    // 还是被冻结前那一笔 54，客户端按记录求和读到的是后来累计的 6）。
    private string RoomLedgerEvidence()
    {
        IDictionary table = Map("frozenRoomLedger");
        if (table == null || table.Count == 0) table = Map("roomLedger");
        List<string> names = new List<string>();
        foreach (DictionaryEntry pair in table) names.Add((string)pair.Key);
        names.Sort(StringComparer.Ordinal);
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < names.Count; i++)
        {
            object entry = table[names[i]];
            text.Append(Value<string>(entry, "room")).Append(TabChar())
                .Append(Value<double>(entry, "damage").ToString("R", CultureInfo.InvariantCulture)).Append(TabChar())
                .Append(Value<int>(entry, "kills")).Append(TabChar())
                .Append(Value<int>(entry, "bosses")).Append(LineBreak());
        }
        return text.ToString();
    }

    // C# 5 里不能写 `'\n'` 之外的花样；这里统一取一个换行字符，免得源码里出现真实的换行文字面量。
    private static string[] ToStrings(IList list)
    {
        if (list == null) return new string[0];
        string[] text = new string[list.Count];
        for (int i = 0; i < list.Count; i++) text[i] = Convert.ToString(list[i]);
        return text;
    }

    private static char LineBreak() { return '\n'; }
    private static char TabChar() { return '	'; }

    // 房间账必须是**权威端的事实**：每个端拿自己收到的房间页与主机的会合文件逐行比（房间名、
    // 伤害、击杀、首领数），并对"每个房间的伤害不低于该房间的击杀数"这种明显的假账做一次自检。
    private void CheckRoomLedger()
    {
        string path = Path.Combine(root, "settlement-rooms-host.txt");
        if (!File.Exists(path)) { Check(false, "the room ledger rendezvous exists on " + role); return; }
        string[] expected = File.ReadAllLines(path);
        // 逐行比的是**权威端自己那一份账**（房间名 + 伤害 + 击杀 + 首领）。客户端不从房间里读，
        // 它读的是随记录来的份额；两者必须对得上（名字在客户端那一侧是哈希前缀，形状不同，
        // 所以这一条只比数值，不比名字——名字的对应关系由"哪些记录带了几项份额"决定）。
        IList rooms = Value<IList>(Field<object>("settlementView"), "rooms");
        int compared = 0;
        double totalDamage = 0d;
        for (int i = 0; i < expected.Length; i++)
        {
            if (string.IsNullOrEmpty(expected[i])) continue;
            string[] parts = expected[i].Split('	');
            if (parts.Length < 4) continue;
            if (i >= (rooms == null ? 0 : rooms.Count))
            { Check(false, "the room tab is missing a room on " + role + " (" + parts[0] + ")"); continue; }
            object row = rooms[i];
            compared++;
            double damage = Value<double>(row, "damage");
            totalDamage += damage;
            double expectedDamage = double.Parse(parts[1], CultureInfo.InvariantCulture);
            int expectedKills = int.Parse(parts[2], CultureInfo.InvariantCulture);
            int expectedBosses = int.Parse(parts[3], CultureInfo.InvariantCulture);
            Check(Math.Abs(damage - expectedDamage) < 0.01d
                && Value<int>(row, "kills") == expectedKills
                && Value<int>(row, "bosses") == expectedBosses,
                "room " + parts[0] + " matches the authority on " + role + " (damage "
                + Number((float)damage) + " kills " + Value<int>(row, "kills")
                + " bosses " + Value<int>(row, "bosses") + " expected " + Number((float)expectedDamage)
                + "/" + expectedKills + "/" + expectedBosses + ")");
        }
        Check(compared >= 1, "the room ledger has content on " + role + " (rooms=" + compared + ")");
        Check(totalDamage > 0d, "the room ledger accounts real damage on " + role + " (total "
            + Number((float)totalDamage) + ")");
    }

    // §11.96（计划 14.3.7）：冻结表里逐槽的参战时长（权威端累计的秒数），写成会合文件的一行一槽。
    private string ParticipationEvidence()
    {
        IDictionary table = Map("settlementStats");
        StringBuilder text = new StringBuilder();
        for (int slot = 0; slot <= 3; slot++)
        {
            if (table == null || !table.Contains(slot) || table[slot] == null) continue;
            text.Append(slot).Append('\t')
                .Append(Number(Value<float>(table[slot], "participation"))).Append('\n');
        }
        return text.ToString();
    }

    // 参战时长只有权威端在算：每一端拿自己那份**冻结表**与主机的会合文件逐槽比（客户端也有内容，
    // 不是拿进程内空表比空转）。missing-end 那一档里 slot 2 是整段离线的，它的秒数必须**少**于主机。
    private void CheckParticipantParticipation()
    {
        string path = Path.Combine(root, "settlement-participation-host.txt");
        if (!File.Exists(path)) { Check(false, "the participation rendezvous exists on " + role); return; }
        IDictionary table = Map("settlementStats");
        float host = -1f;
        float missing = -1f;
        int compared = 0;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] parts = line.Split('\t');
            if (parts.Length < 2) continue;
            int slot = int.Parse(parts[0], CultureInfo.InvariantCulture);
            float expected = float.Parse(parts[1], CultureInfo.InvariantCulture);
            if (slot == 0) host = expected;
            if (slot == 2) missing = expected;
            if (table == null || !table.Contains(slot) || table[slot] == null)
            { Check(false, "the frozen table has slot " + slot + " for the participation check on " + role); continue; }
            float mine = Value<float>(table[slot], "participation");
            compared++;
            Check(mine == expected,
                "participation seconds match the authority on " + role + " (slot " + slot + " "
                + Number(mine) + "s)");
            Check(mine > 0f, "participation is a real number, not zero or unknown, on " + role
                + " (slot " + slot + " " + Number(mine) + "s)");
        }
        Check(compared >= 4, "every participant carries participation seconds on " + role
            + " (compared=" + compared + ")");
        if (lifecycleMissingEnd)
            Check(host > 0f && missing > 0f && missing + 1f <= host,
                "an end that was off the wire is not credited with the time it was away on " + role
                + " (slot2 " + Number(missing) + "s < slot0 " + Number(host) + "s)");
    }

    private bool RunStatsClean()
    {
        IDictionary table = Map("runStats");
        if (table == null || table.Count != 4) return false;
        foreach (DictionaryEntry pair in table)
            if (Value<double>(pair.Value, "damageDealt") != 0d || Value<double>(pair.Value, "damageTaken") != 0d
                || Value<int>(pair.Value, "deaths") != 0 || Value<int>(pair.Value, "revives") != 0
                || Value<int>(pair.Value, "kills") != 0) return false;
        return true;
    }

    private string RunStatsText()
    {
        IDictionary table = Map("runStats");
        StringBuilder text = new StringBuilder();
        text.Append("count=").Append(table == null ? -1 : table.Count);
        if (table != null)
            foreach (DictionaryEntry pair in table)
                text.Append(" | ").Append(pair.Key).Append(": dealt=")
                    .Append(Value<double>(pair.Value, "damageDealt").ToString("F2", CultureInfo.InvariantCulture))
                    .Append(" taken=")
                    .Append(Value<double>(pair.Value, "damageTaken").ToString("F2", CultureInfo.InvariantCulture))
                    .Append(" kills=").Append(Value<int>(pair.Value, "kills"))
                    .Append(" deaths=").Append(Value<int>(pair.Value, "deaths"))
                    .Append(" revives=").Append(Value<int>(pair.Value, "revives"))
                    .Append(" id=").Append(Value<Guid>(pair.Value, "participantId").ToString("N").Substring(30))
                    .Append(" departed=").Append(Value<bool>(pair.Value, "departed") ? 1 : 0);
        return text.ToString();
    }

    private void SetFieldValue(string name, object value)
    {
        System.Reflection.FieldInfo info = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        if (info == null) { Check(false, "missing product field " + name); return; }
        info.SetValue(mod, value);
    }

    private void InvokeScoreboard(string name, params object[] arguments)
    {
        System.Reflection.MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden);
        if (method == null) { Check(false, "missing product method " + name); return; }
        method.Invoke(mod, arguments);
    }

    private static string RowOrderText(IList rows)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < rows.Count; i++)
        {
            if (text.Length > 0) text.Append(',');
            text.Append(Value<int>(rows[i], "slot")).Append('=')
                .Append(Value<double>(rows[i], "damageValue").ToString("0.0", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private void WriteLifecycleSettlement()
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "settlement.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("slot\tidentity\tcharacter\tdamage\tkills\tdamageTaken\tdeaths\trevives");
            for (int slot = 0; slot < 4; slot++)
            {
                object stats = Map("settlementStats")[slot];
                file.WriteLine(slot + "\t" + ((Guid)Map("settlementIdentities")[slot]).ToString("N")
                    + "\t" + Value<byte>(stats, "character")
                    + "\t" + Value<double>(stats, "damageDealt").ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + Value<int>(stats, "kills")
                    + "\t" + Value<double>(stats, "damageTaken").ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + Value<int>(stats, "deaths") + "\t" + Value<int>(stats, "revives"));
            }
        }
    }
}
