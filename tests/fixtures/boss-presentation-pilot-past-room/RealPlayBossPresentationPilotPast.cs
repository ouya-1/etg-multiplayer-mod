// #108 Pilot Past (BossFinalMarine) native observer. Read-only: never changes product behaviour
// except flipping the native `PilotPastController.InstantBossFight` switch, which the original game
// itself exposes and which this fixture uses to skip the authored opening cutscene.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using InControl;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation PilotObservation = new BossPresentationFixtureObservation();

    private bool PilotInstantFightForced;
    private string PilotLastError = "-";
    private AIActor PilotBoss;
    private AIActor PilotReplica;
    private bool PilotEntryReported;

    // N1 body / N4 death
    private int PilotDeathClipFrames;
    private readonly HashSet<string> PilotClips = new HashSet<string>();
    private string PilotLastClip = "-";
    private bool PilotBodyGone;
    private int PilotBodyGoneFrames;

    // N2 ending chain
    private bool PilotFreezeSeen;
    private bool PilotTimeTubeSeen;
    private bool PilotTimeTubeFinished;
    private bool PilotVictoryPageSeen;
    private bool PilotVictorySettlement;
    private bool PilotTimeScaleRestored;
    private bool PilotLocalKilledPast;

    // N3 screen effects
    private bool PilotFadeSeen;
    private float PilotFadeMin = 1f;
    private float PilotFadeMax = 1f;
    private bool PilotShakeSeen;
    private bool PilotZeroScaleSeen;

    // N5 audio / music
    private bool PilotMusicStarted;
    private bool PilotMusicStopped;
    private int PilotBossSoundEvents;

    // Client-side replica identity, keyed by the host-allocated wire id (never GetInstanceID).
    private string PilotReplicaState = "-";

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-pilot-past-room", issue = 108,
            bossGuid = "b98b10fca77d469e80fb45f3c5badec5", targetFloor = 0,
            routeKind = "past-scene", scene = "fs_pilot", expectedRoom = "fs_pilot",
            observationSeconds = PilotObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObservePilotPresentation(room); },
        PilotObservation,
        null,
        null,
        // #108：原生开场在 `PilotPastController.Start()` 里读 `InstantBossFight`
        // （decompiled/PilotPastController.cs:36-65）。这个 tick 在 Start 之前就跑，
        // 所以在这里置位才来得及；放到 observer 协程里就太晚了。
        delegate(RealPlayProbe probe) { probe.TickPilotNativeEntry(); },
        delegate(RealPlayProbe probe) { return probe.PilotNativeEntryDone(); });
    }

    private static float PilotObservationBudgetSeconds()
    {
        string raw = null;
        string[] argv = Environment.GetCommandLineArgs();
        for (int i = 0; i < argv.Length - 1; i++)
            if (string.Equals(argv[i], "-etgm-boss-presentation-seconds", StringComparison.OrdinalIgnoreCase))
            {
                raw = argv[i + 1];
                break;
            }
        int parsed;
        if (!string.IsNullOrEmpty(raw)
            && int.TryParse(raw, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out parsed)
            && parsed > 0)
            return parsed;
        return 120f;
    }

    // The original game exposes `InstantBossFight` on `PilotPastController`
    // (decompiled/PilotPastController.cs:8, used at :48 to skip the opening). The prefab ships it as 0
    // (UnityPy 直读 dungeons/EndingRoom_Pilot). Setting it before the controller's Start() runs is the
    // same thing the game itself does for its own shortcut, so the fixture is not inventing a path.
    private void PilotForceInstantBossFight()
    {
        if (PilotInstantFightForced) return;
        PilotPastController controller = UnityEngine.Object.FindObjectOfType<PilotPastController>();
        if (controller == null) return;
        controller.InstantBossFight = true;
        PilotInstantFightForced = true;
        BossFixtureLogBoth("PILOT-INSTANT forced=1 controller=" + controller.gameObject.name);
    }

    // #108：`fs_pilot` 的原生开场由 `PilotPastController.Start()` 驱动，它在
    // `Dungeon.IsGenerating` 之后立刻读 `InstantBossFight`（decompiled/PilotPastController.cs:36-48）。
    // 原版自己用这个开关跳过 HegemonyShip 飞入；我们复用它，而不是传送或伪造入场。
    // 这段必须在 Start 之前跑到，所以挂在 tick 上（observer 协程开始得太晚）。
    private int PilotInstantSeq;

    // `InstantBossFight` 分支（PilotPastController.cs:48-70）只把入场「推起来」：
    // 它对每个 boss HealthHaver 调 `GenericIntroDoer.TriggerSequence`（:58）然后 `yield break`。
    // TriggerSequence 会设 `SetInputOverride("BossIntro")`（GenericIntroDoer.cs:572），
    // 而它只在 `EndSequence()`（:784，清除点 :858）里被清掉。
    // 结果：玩家输入一直是 NoInput（PlayerController.cs:912 的 m_disableInput 门），
    // 共享战斗夹具的 `!player.IsInputOverridden` 开火门（RealPlayBossPresentationFixture.cs:1553）
    // 永远不放行 ⇒ 打不动 boss。
    //
    // 解法用**原版自己的跳过键**：`GenericIntroDoer.InvariantUpdate` 每帧读
    // `BraveInput.MenuInteractPressed`（:206），按下就推进 phase 到 CameraOutro→Cleanup→EndSequence，
    // 正常清掉 "BossIntro"。这里注入的正是那个按键，不碰输入覆盖、不改产品。
    private static Harmony PilotSkipHarmony;
    private static int PilotSkipPressFrames;
    private int PilotSkipCommits;

    public static bool InjectPilotIntroSkip(OneAxisInputControl __instance, ref bool __result)
    {
        if (PilotSkipPressFrames <= 0) return true;
        // 不能拿缓存下来的控件引用做比较：`BraveInput.m_activeGungeonActions` 会被
        // 重建/置空（decompiled/BraveInput.cs:362,369,487,532,582 的
        // `new GungeonActions()` / `= null`），场景切换后旧引用就失效了——
        // w9 里 press 打到第 24 次都没推动任何东西，很可能就是这个。
        // 每次按键都从当前实例现取一次，只按「是谁在读」而非「是哪个对象」来判定。
        OneAxisInputControl current = PilotCurrentInteractControl();
        if (current == null || !ReferenceEquals(current, __instance)) return true;
        PilotSkipPressFrames--;
        __result = true;
        return false;
    }

    private static OneAxisInputControl PilotCurrentInteractControl()
    {
        BraveInput input = BraveInput.PrimaryPlayerInstance;
        if (input == null || input.ActiveActions == null) return null;
        return input.ActiveActions.InteractAction;
    }

    private void HookPilotIntroSkip()
    {
        if (PilotSkipHarmony != null) return;
        try
        {
            // 补丁挂在 `OneAxisInputControl.WasPressed` 这个**类型级** getter 上，
            // 不绑定具体控件实例：`BraveInput.m_activeGungeonActions` 会在场景切换时
            // 被重建（decompiled/BraveInput.cs:362,369,487,532,582），缓存实例会后手失效。
            // 每次按下时由 `InjectPilotIntroSkip` 现取当前实例再比较。
            Harmony harmony = new Harmony("com.local.etg.multiplayer.pilot108.introskip");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(OneAxisInputControl), "WasPressed");
            if (getter == null) throw new MissingMethodException("OneAxisInputControl.WasPressed");
            harmony.Patch(getter, prefix: new HarmonyMethod(typeof(RealPlayProbe), "InjectPilotIntroSkip"));
            PilotSkipHarmony = harmony;
            bool ready = PilotCurrentInteractControl() != null;
            BossFixtureLogBoth("PILOT-SKIP hooked control=" + (ready ? "ok" : "pending"));
        }
        catch (Exception error) { PilotLastError = "intro-skip:" + error.GetType().Name; }
    }

    private static void UnhookPilotIntroSkip()
    {
        if (PilotSkipHarmony != null) PilotSkipHarmony.UnpatchSelf();
        PilotSkipHarmony = null;
        PilotSkipPressFrames = 0;
    }

    // 只在「Boss 已起、但输入仍被覆盖」时按一下，且限次；不刷屏、不无限按。
    private float PilotIntroProbeAt;

    private void PumpPilotIntroSkip()
    {
        // 先把「为什么没进」本身变成读数：每个 guard 单独标号，避免再靠猜。
        // 原本这里要求 `PilotInstantFightForced`，但那个字段由 observer 协程里的
        // `PilotForceInstantBossFight()` 才置位（:102），tick 阶段它一直是 false，
        // 于是泵从来没跑过（w8: PILOT-PROBE-EXIT not-forced）。
        // tick 里真正该看的是它自己写的 `PilotInstantSeq`（置过 InstantBossFight 就 >0）。
        if (role != "A") { PilotProbeWhy("role=" + role); return; }
        if (PilotInstantSeq <= 0) { PilotProbeWhy("instant-not-set"); return; }
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) { PilotProbeWhy("no-player"); return; }
        if (Time.unscaledTime >= PilotIntroProbeAt)
        {
            PilotIntroProbeAt = Time.unscaledTime + 3f;
            BossFixtureLogBoth("PILOT-PROBE overridden=" + (player.IsInputOverridden ? 1 : 0)
                + " state=" + player.CurrentInputState
                + " hooked=" + (PilotSkipHarmony != null ? 1 : 0)
                + " pressFrames=" + PilotSkipPressFrames
                + " commits=" + PilotSkipCommits
                + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
        }
        if (!player.IsInputOverridden) return;
        if (Time.unscaledTime < PilotSkipAt) return;
        // 选项 UI（GameUIRoot.cs:2913）要求「按下 → 等 timer > 0.4s → 再按」；
        // 1 秒一次的脉冲正好满足，不要调快，否则对话选项永远确认不了（w9 就是这样卡住的）。
        PilotSkipAt = Time.unscaledTime + 1f;
        PilotSkipPressFrames = 2;
        PilotSkipCommits++;
        BossFixtureLogBoth("PILOT-SKIP press=" + PilotSkipCommits
            + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
    }

    private string PilotLastWhy = "-";

    private void PilotProbeWhy(string why)
    {
        if (PilotLastWhy == why) return;
        PilotLastWhy = why;
        BossFixtureLogBoth("PILOT-PROBE-EXIT " + why);
    }

    private float PilotSkipAt;

    private void TickPilotNativeEntry()
    {
        HookPilotIntroSkip();
        // 每帧都试：控制器可能在 DontDestroyOnLoad 之前就被重建，单次置位会漏。
        PilotPastController controller = UnityEngine.Object.FindObjectOfType<PilotPastController>();
        // 注意：控制器在开场结束后会被销毁/切换，这里**不能** early return，
        // 否则下面的 skip 泵就再也不会跑（w6 就是这样，一行 PILOT-PROBE 都没有）。
        if (controller != null && !controller.InstantBossFight)
        {
            controller.InstantBossFight = true;
            PilotInstantSeq++;
            if (!PilotEntryReported)
            {
                PilotEntryReported = true;
                BossFixtureLogBoth("PILOT-INSTANT set=1 seq=" + PilotInstantSeq
                    + " controller=" + controller.gameObject.name
                    + " overrides=[" + BossFixtureInputOverrideKeys() + "]");
            }
        }
        PumpPilotIntroSkip();
    }

    // 开场走完的判据不是「输入交还」。
    // 2026-11-06 更正：本注释原先写 `UnlockConversation` 不清 `"past"` 覆盖，但源码
    // `decompiled/PastCameraUtility.cs:7` 就是 `ClearInputOverride("past")`——**它会清**。
    // 且 `InstantBossFight` 分支在 `:48` 就 `yield break`，走不到 `:80` 的 `SetInputOverride("past")`。
    // 2026-11-08 归因（见 docs/current/evidence-614-622/pilot-input-lock-rootcause-20261108.md）：
    // 直接原因是 `GenericIntroDoer:572` 设的 `"BossIntro"` 覆盖没被清——
    // `InstantBossFight` 分支只 `TriggerSequence` 把入场推起来，没把它推到 `EndSequence`。
    // 已在 `PumpPilotIntroSkip` 里用原版自己的跳过键（`BraveInput.MenuInteractPressed`，
    // `GenericIntroDoer.cs:206`）推完入场，从而正常清掉该覆盖。
    // 判据仍用「Boss 已被 TriggerSequence 推起来」，不依赖对输入锁的猜测。
    // 这段 tick 是**唯一**能在 `Start()` 之前/期间跑的位置，也是唯一能持续泵 skip 的地方
    // （harness 的 `BossFixtureWait` 一旦这个委托返回 true 就退出轮询，
    //  `RealPlayBossPastFixture.cs:529-537`）。
    //
    // 早先这里写「Boss 出现就算开场完成」，结果 harness 立刻停 tick，
    // `PumpPilotIntroSkip` 再也没跑过 —— w4/w5/w6 全程没有一条 PILOT-PROBE 就是这个原因。
    // 而 `"past"` 覆盖恰恰在 Boss 出现之后仍然挂着（`PilotPastController.cs:142` 卡在
    // `FriendTalker.IsTalking`），所以「看到 Boss」根本不是开场结束的判据。
    //
    // 现在改成：**输入真的交还**（或明确已被覆盖且正在泵）才算完；
    // 只要还被覆盖就继续泵，让 skip 有机会把入场推完。
    private bool PilotNativeEntryDone()
    {
        AIActor boss = BossFixtureFindPastBossStrict();
        bool bossSeen = PilotBoss != null || boss != null;
        // 「看到 Boss」就收尾：observer 必须尽早开始采样（N1..N5 全靠它），
        // 而输入锁的解除由 tick 里的 PumpPilotIntroSkip 独立负责，
        // 不要求这里也一起等。（早先让它等输入交还，结果 observer 一直没启动，
        //  w9 整个窗口一条 PILOT-OBSERVE heartbeat 都没有。）
        return bossSeen;
    }

    private IEnumerator ObservePilotPresentation(RoomHandler room)
    {
        PilotForceInstantBossFight();
        float untilForCombat = Time.realtimeSinceStartup + 420f;
        while (PilotBoss == null && Time.realtimeSinceStartup < untilForCombat && BossFixtureProblem == null)
        {
            PilotForceInstantBossFight();
            PilotFindBosses();
            yield return null;
        }
        BossFixtureLogBoth("PILOT-OBSERVE boss=" + (PilotBoss == null ? "-" : PilotBoss.name)
            + " instantForced=" + (PilotInstantFightForced ? 1 : 0) + " role=" + role);

        float until = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float nextHeartbeat = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            PilotFindBosses();
            PilotSampleBody();
            PilotSampleEffects();
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = Time.realtimeSinceStartup + 10f;
                BossFixtureLogBoth("PILOT-OBSERVE heartbeat death=" + PilotDeathClipFrames
                    + " gone=" + (PilotBodyGone ? 1 : 0) + " clips=[" + PilotJoin(PilotClips) + "]"
                    + " freeze=" + (PilotFreezeSeen ? 1 : 0) + " credits=" + (PilotTimeTubeSeen ? 1 : 0)
                    + " settlement=" + (PilotVictorySettlement ? 1 : 0));
            }
            if (PilotVictorySettlement) break;
            yield return null;
        }
        PilotSampleBody();
        PilotWriteVerdict();
    }

    private void PilotFindBosses()
    {
        if (role == "A")
        {
            if (PilotBoss != null && PilotBoss.gameObject != null) return;
            PilotBoss = BossFixtureFindPastBossStrict();
            return;
        }
        if (PilotReplica != null && PilotReplica.gameObject != null) return;
        PilotReplica = BossFixtureFindReplicaBoss();
    }

    private void PilotSampleBody()
    {
        AIActor actor = role == "A" ? PilotBoss : PilotReplica;
        if (actor == null)
        {
            if (role == "A" && PilotDeathClipFrames > 0) { PilotBodyGone = true; }
            return;
        }
        try
        {
            tk2dSpriteAnimator animator = actor.sprite == null ? null
                : actor.sprite.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.CurrentClip != null && !String.IsNullOrEmpty(animator.CurrentClip.name))
            {
                PilotLastClip = animator.CurrentClip.name;
                if (PilotClips.Count < 64) PilotClips.Add(PilotLastClip);
                bool dead = actor.healthHaver != null && !actor.healthHaver.IsAlive;
                if (dead && PilotLastClip.IndexOf("death", StringComparison.OrdinalIgnoreCase) >= 0)
                    PilotDeathClipFrames++;
                else if (dead && PilotLastClip.IndexOf("die", StringComparison.OrdinalIgnoreCase) >= 0)
                    PilotDeathClipFrames++;
            }
        }
        catch (Exception error) { PilotLastError = "body:" + error.GetType().Name; }

        try
        {
            IDictionary enemies = Field<IDictionary>("enemyStates");
            if (enemies != null && PilotReplica != null)
            {
                foreach (DictionaryEntry entry in enemies)
                {
                    object state = entry.Value;
                    if (state == null) continue;
                    if (!ReferenceEquals(MineflayerMember(state, "actor"), PilotReplica)) continue;
                    PilotReplicaState = "id=" + Convert.ToInt32(entry.Key, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                }
            }
        }
        catch (Exception) { }
    }

    private void PilotSampleEffects()
    {
        try
        {
            if (Pixelator.Instance != null)
            {
                float fade = Pixelator.Instance.fade;
                if (fade < PilotFadeMin) PilotFadeMin = fade;
                if (fade > PilotFadeMax) PilotFadeMax = fade;
                if (PilotDeathClipFrames > 0 && fade < 0.98f) PilotFadeSeen = true;
            }
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            if (camera != null && camera.ScreenShakeVector.sqrMagnitude > 0.000001f) PilotShakeSeen = true;
        }
        catch (Exception) { }
        if (Time.timeScale == 0f) PilotZeroScaleSeen = true;
        if (TimeTubeCreditsController.IsTimeTubing) PilotTimeTubeSeen = true;
    }

    private static string PilotJoin(HashSet<string> set)
    {
        string[] items = new string[set.Count];
        set.CopyTo(items);
        return String.Join(",", items);
    }

    private void PilotWriteVerdict()
    {
        UnhookPilotIntroSkip();
        bool body = PilotDeathClipFrames > 0;
        bool retired = role == "A" ? PilotBodyGone : (PilotReplica == null || PilotReplica.gameObject == null);
        PilotObservation.N1 = body ? "observed:death-clip-family" : "INCOMPLETE(pilot-death-clip-not-observed)";
        PilotObservation.N2 = PilotTimeTubeSeen
            ? (PilotVictorySettlement ? "observed:credits-and-settlement" : "observed:credits-start")
            : "INCOMPLETE(credits-not-reached)";
        PilotObservation.N3 = "fadeSeen=" + PilotFadeSeen
            + " fadeMin=" + PilotFadeMin.ToString("0.00") + " fadeMax=" + PilotFadeMax.ToString("0.00")
            + " shakeSeen=" + PilotShakeSeen + " zeroScaleSeen=" + PilotZeroScaleSeen
            + " freezeSeen=" + PilotFreezeSeen;
        PilotObservation.N4 = retired
            ? (role == "A" ? "observed:native-body-retired" : "observed:replica-retired")
            : (role == "A" ? "INCOMPLETE(native-body-still-alive)" : "INCOMPLETE(replica-still-alive)");
        PilotObservation.N5 = "musicStarted=" + PilotMusicStarted + " musicStopped=" + PilotMusicStopped
            + " bossSoundEvents=" + PilotBossSoundEvents;
        PilotObservation.status = body && PilotTimeTubeSeen
            ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(pilot-native-observation)";
        PilotObservation.notes = "lastClip=" + PilotLastClip + " clips=[" + PilotJoin(PilotClips) + "]"
            + " replica=" + PilotReplicaState + " instantForced=" + (PilotInstantFightForced ? 1 : 0)
            + " skipPresses=" + PilotSkipCommits + " error=" + PilotLastError;
        BossFixtureLogBoth("PILOT-OBSERVE status=" + PilotObservation.status
            + " deathFrames=" + PilotDeathClipFrames + " credits=" + (PilotTimeTubeSeen ? 1 : 0));
        BossFixtureObserverFinalized++;
    }
}
