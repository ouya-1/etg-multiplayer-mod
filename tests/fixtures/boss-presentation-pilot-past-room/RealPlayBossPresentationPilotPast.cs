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
    // #619：BossFinalRogue 的死亡演出是舰体 `Drift()`（每帧 `+(1,-1)*DeltaTime`），
    // 不是动画剪辑；这具 boss 的库里没有 `die`。见 `PilotWriteVerdict` 的说明。
    private bool PilotBodyDrifted;
    private bool PilotBodyPosKnown;
    private Vector2 PilotLastBodyPos;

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
            observationSeconds = PilotObservationBudgetSeconds(),
            // BossFinalRogue 满血 5200（w14 的 `gun combat hp=5200.0`）。共享常量 180s 是按普通
            // 体算的；实测战斗要到窗口第 ~175 秒才真正开始（被 boss 入场与输入锁拖后），
            // 180s 预算会在开火后几秒就超时，无法区分「打不动」和「没时间打」。
            killBudgetSeconds = 600f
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
    // 补丁真的被执行过多少次。w9 的 `commits=24` 只证明夹具**发出**了按键，
    // 不证明原版**读到**了它——补丁挂在内联 getter 上会静默失效。
    private static int PilotSkipHits;
    private int PilotSkipCommits;
    // w15 之后的决定性分辨点：`forceFireDown` 为真而 `m_shouldContinueFiring` 恒假，
    // 只能是「`HandleGunFiringInternal` 没被调用」或「调用时 `targetGun` 为 null」。
    // 补丁挂在基类私有方法上，两个数一起读就能分开这两种情况。
    // 若 `firingCalls` 一直为 0，则玩家是走了 override 的子类（`PlayerSpaceshipController`），
    // 那时夹具的 `forceFire*` 注入对该路径完全无效——这是夹具缺陷，不是产品缺陷。
    private static int PilotFiringCallCount;
    private static int PilotFiringNullGunCount;
    // w16 决定性读数：`playerType=PlayerSpaceshipController`、`firingCalls=0`。
    // `PlayerSpaceshipController`（:248-338）override 了 `HandlePlayerInput()`，其射击分支
    // （:315）只读 `BraveInput.GetInstanceForPlayer(PlayerIDX).GetButtonDown(Shoot)`，
    // **完全不读 `forceFire` / `forceFireDown`**。夹具此前注的就是这两个基类字段，
    // 所以 `forceFire=1` 而 `m_shouldContinueFiring` 恒为 0 —— 这是**夹具缺陷**，不是产品缺陷。
    //
    // 修法走原生自己的输入读取点：对 `BraveInput.GetButton` 挂 prefix，在 Past 战斗期
    // 对主玩家的 Shoot 返回 true。这让控制器的原分支自然成立，
    // 既不直调 `FireProjectiles()`、也不改产品。
    private static int PilotShipHoldFrames;
    private static int PilotShipHoldHits;

    // 补丁目标是 `BraveInput.MenuInteractPressed`（decompiled/BraveInput.cs:261），
    // 也就是原版自己的「确认/交互键」聚合点。三处原生消费者读的都是它：
    //   - `GenericIntroDoer.InvariantUpdate`（:204）→ 跳过 boss 入场
    //   - `GameUIRoot.HandlePlayerConversationResponse`（:2913）→ 确认对话选项
    //   - `BraveInput.WasAdvanceDialoguePressed`（:1116/1132）→ 推进对话文本
    // 早先补丁挂在 `OneAxisInputControl.WasPressed` 上，但那是个 `return wasPressed;`
    // 级别的极小 getter，JIT 很可能把它内联，补丁就永远不执行——w9 里
    // `commits=24` 却一行都没推动，这是比「控件实例失效」更直接的解释。
    // `MenuInteractPressed` 有真实的短路方法体，且是三处共同入口，一次补丁全覆盖。
    public static bool InjectPilotIntroSkip(BraveInput __instance, ref bool __result)
    {
        if (PilotSkipPressFrames <= 0) return true;
        // 只按「是谁在读」判定，不缓存控件实例：`BraveInput.m_activeGungeonActions`
        // 会在场景切换时被重建/置空（decompiled/BraveInput.cs:362,369,487,532,582）。
        BraveInput primary = BraveInput.PrimaryPlayerInstance;
        if (primary == null || !ReferenceEquals(primary, __instance)) return true;
        PilotSkipPressFrames--;
        PilotSkipHits++;
        __result = true;
        return false;
    }

    private static bool PilotInteractControlReady()
    {
        BraveInput input = BraveInput.PrimaryPlayerInstance;
        return input != null && input.ActiveActions != null;
    }

    private void HookPilotIntroSkip()
    {
        if (PilotSkipHarmony != null) return;
        try
        {
            // 补丁挂在 `BraveInput.MenuInteractPressed`（类型级属性，不绑实例）。
            // 原因见 `InjectPilotIntroSkip` 上方注释：三处原生消费者共用这个聚合点。
            Harmony harmony = new Harmony("com.local.etg.multiplayer.pilot108.introskip");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(BraveInput), "MenuInteractPressed");
            if (getter == null) throw new MissingMethodException("BraveInput.MenuInteractPressed");
            harmony.Patch(getter, prefix: new HarmonyMethod(typeof(RealPlayProbe), "InjectPilotIntroSkip"));
            // 射击路径分辨：基类 `PlayerController.HandleGunFiringInternal` 是 `forceFireDown`
            // 唯一被读的地方（:8434/:8456）。挂 prefix 只计数，不改任何行为。
            MethodInfo firing = AccessTools.Method(typeof(PlayerController), "HandleGunFiringInternal");
            if (firing != null)
                harmony.Patch(firing, prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObservePilotGunFiring"));
            // 飞船路径：`PlayerSpaceshipController.HandlePlayerInput():315` 的射击门是
            // `GetButtonDown(Shoot)`。挂 `GetButton` 无效（w17：shipHits=0）。
            MethodInfo getButtonDown = AccessTools.Method(typeof(BraveInput), "GetButtonDown");
            if (getButtonDown != null)
                harmony.Patch(getButtonDown, prefix: new HarmonyMethod(typeof(RealPlayProbe), "InjectPilotShipTrigger"));
            PilotSkipHarmony = harmony;
            bool ready = PilotInteractControlReady();
            BossFixtureLogBoth("PILOT-SKIP hooked control=" + (ready ? "ok" : "pending")
                + " firingHook=" + (firing != null ? "ok" : "missing")
                + " shipHook=" + (getButtonDown != null ? "ok" : "missing"));
        }
        catch (Exception error) { PilotLastError = "intro-skip:" + error.GetType().Name; }
    }

    // 只计数，不 return false、不碰参数。
    public static void ObservePilotGunFiring(Gun targetGun)
    {
        PilotFiringCallCount++;
        if (targetGun == null) PilotFiringNullGunCount++;
    }

    // `PlayerSpaceshipController.HandlePlayerInput():315` 的唯一射击门是
    // `GetButtonDown(Shoot)`（**不是** `GetButton`——后者只在 `:300` 的松手检测里用，
    // 挂错了就会出现「补丁已装、条件满足、hits 恒为 0」，w17 实测如此）。
    // `GetButtonDown`（`BraveInput.cs:967`）有真实方法体，不会被内联。
    public static bool InjectPilotShipTrigger(BraveInput __instance,
        GungeonActions.GungeonActionType controlType, ref bool __result)
    {
        if (controlType != GungeonActions.GungeonActionType.Shoot) return true;
        if (PilotShipHoldFrames <= 0) return true;
        BraveInput primary = BraveInput.PrimaryPlayerInstance;
        if (primary == null || !ReferenceEquals(primary, __instance)) return true;
        PilotShipHoldHits++;
        __result = true;
        return false;
    }

    private static void UnhookPilotIntroSkip()
    {
        if (PilotSkipHarmony != null) PilotSkipHarmony.UnpatchSelf();
        PilotSkipHarmony = null;
        PilotSkipPressFrames = 0;
    }

    // 只在「Boss 已起、但输入仍被覆盖」时按一下，且限次；不刷屏、不无限按。
    // 飞船扳机的唯一设置点：两端共用，避免客机再次被 role 分支挡掉。
    // `InjectPilotShipTrigger` 只在 `PilotShipHoldFrames > 0` 时才把
    // `BraveInput.GetButtonDown(Shoot)` 报成按下，所以这里每帧续一次余额。
    private void PumpPilotShipTrigger()
    {
        PlayerController shipPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (shipPlayer == null) { PilotProbeWhy("no-player"); return; }
        if (shipPlayer is PlayerSpaceshipController && !shipPlayer.IsInputOverridden && combatActive)
            PilotShipHoldFrames = 2;
    }

    private float PilotIntroProbeAt;

    private void PumpPilotIntroSkip()
    {
        // 先把「为什么没进」本身变成读数：每个 guard 单独标号，避免再靠猜。
        // 原本这里要求 `PilotInstantFightForced`，但那个字段由 observer 协程里的
        // `PilotForceInstantBossFight()` 才置位（:102），tick 阶段它一直是 false，
        // 于是泵从来没跑过（w8: PILOT-PROBE-EXIT not-forced）。
        // tick 里真正该看的是它自己写的 `PilotInstantSeq`（置过 InstantBossFight 就 >0）。
        //
        // #619 分叉：客机**不**跳过开场、也不置 `PilotInstantSeq`（那两项归主机，
        // `PlayerSpaceshipController.HandlePlayerInput:315` 的射击分支只读
        // `GetButtonDown(Shoot)`，与输入锁无关）。但客机的飞船扳机此前被这一行整段挡掉，
        // 于是 `PilotShipHoldFrames` 在客机恒为 0、`InjectPilotShipTrigger` 从不生效，
        // w70 客机侧一颗飞船弹都没打出去。扳机必须两端都给。
        if (role != "A")
        {
            if (PilotInstantSeq > 0) PumpPilotShipTrigger();
            else PilotProbeWhy("role=" + role);
            return;
        }
        if (PilotInstantSeq <= 0) { PilotProbeWhy("instant-not-set"); return; }
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) { PilotProbeWhy("no-player"); return; }
        if (Time.unscaledTime >= PilotIntroProbeAt)
        {
            PilotIntroProbeAt = Time.unscaledTime + 3f;
            BossFixtureLogBoth("PILOT-PROBE overridden=" + (player.IsInputOverridden ? 1 : 0)
                + " state=" + player.CurrentInputState
                // w15 决定性读数：`forceFireDown=1`、`suppressClick=0`、`m_CanAttack` 全绿、
                // `gunShots=20474`，而 `shouldFire=0`、`ammo` 一发不掉。这说明要么
                // `HandleGunFiringInternal` 根本没被调用，要么它里面的 `targetGun` 是 null。
                // 玩家实际类型是最省事的分辨点：`PlayerSpaceshipController`（Past 飞行段）
                // override 了 `HandlePlayerInput()`（:248-338），其射击分支（:315）只读真实按键，
                // **完全不读 `forceFire` / `forceFireDown`** —— 夹具注的这两个字段在那条路径里没人看。
                // 基类路径（`PlayerController.HandleGunFiringInternal` :8434/:8456）才读 `forceFireDown`。
                + " playerType=" + player.GetType().Name
                + " gunType=" + (player.CurrentGun == null ? "null" : player.CurrentGun.GetType().Name)
                + " gunId=" + (player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId)
                + " firingCalls=" + PilotFiringCallCount
                + " firingNullGun=" + PilotFiringNullGunCount
                + " hooked=" + (PilotSkipHarmony != null ? 1 : 0)
                + " pressFrames=" + PilotSkipPressFrames
                + " hits=" + PilotSkipHits
                + " commits=" + PilotSkipCommits
                // `GameUIRoot.cs:2895` 的选项循环靠 `timer += BraveTime.DeltaTime` 累加，
                // 而 `BraveTime.CacheDeltaTimeForFrame`（:29）取 `Mathf.Min(0.1f, Time.deltaTime)`——
                // 受 timeScale 缩放。`GenericIntroDoer.cs:566` 的
                // `RegisterTimeScaleMultiplier(0f, …)` 会让 DeltaTime 恒为 0，
                // 那样 `timer > 0.4f` 永远不成立，按多少次都确认不了。这里直接读出来。
                + " timeScale=" + Time.timeScale.ToString("F2")
                + " braveDt=" + BraveTime.DeltaTime.ToString("F4")
                // 开火门（`RealPlayBossPresentationFixture.cs:1554`）要 `!IsInputOverridden`，
                // 但真正决定 `HandleGunFiringInternal` 会不会跑的是
                // `AcceptingNonMotionInput`（`PlayerController.cs:934`）
                // = `AllInput && !GameManager.Instance.PreventPausing`。
                // `GenericIntroDoer` 在 `:567` 把 `PreventPausing` 设 true，
                // 只在 `EndSequence`（:868）清。这两项一起读，才能分清「没按」和「按了但被吞」。
                + " preventPausing=" + (GameManager.Instance != null && GameManager.Instance.PreventPausing ? 1 : 0)
                + " accepting=" + (player.AcceptingNonMotionInput ? 1 : 0)
                + " bossIntro=" + (GameManager.IsBossIntro ? 1 : 0)
                + " preventShooting=" + (SuperReaperController.PreventShooting ? 1 : 0)
                + " shouldFire=" + (BossFixtureShouldContinueFiring(player) ? 1 : 0)
                + " forceFire=" + (player.forceFire ? 1 : 0)
                + " forceFireDown=" + (player.forceFireDown ? 1 : 0)
                + " forceFireUp=" + (player.forceFireUp ? 1 : 0)
                + " combatHolding=" + (combatHolding ? 1 : 0)
                + " gunShots=" + BossFixtureGunShots
                // `HandleGunFiringInternal` 的第一个分支就是 `if (SuppressThisClick)`，
                // 它会 ConsumeButtonDown(Shoot) 并跳过 `m_CanAttack && flag`
                // （decompiled/PlayerController.cs:8439-8455）。若它为真，
                // 无论 forceFireDown 是不是 1 都开不出枪。
                + " suppressClick=" + (player.SuppressThisClick ? 1 : 0)
                // `m_CanAttack`（`PlayerController.cs:828`）=
                //   (!IsDodgeRolling || IsSlidingOverSurface) && !IsGunLocked && CurrentStoneGunTimer <= 0f
                // 它是 `forceFireDown` 那条分支（:8456 `m_CanAttack && flag`）的硬前提；
                // 这一条不成立，`m_shouldContinueFiring` 就永远起不来，`forceFire` 也不会被消费。
                + " gunLocked=" + (player.IsGunLocked ? 1 : 0)
                + " rolling=" + (player.IsDodgeRolling ? 1 : 0)
                + " stoneGun=" + player.CurrentStoneGunTimer.ToString("F2")
                + " shipHold=" + PilotShipHoldFrames
                + " shipHits=" + PilotShipHoldHits
                + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
            // 飞船路径的扳机由 `InjectPilotShipTrigger` 提供。只在战斗期（输入已交还、
            // boss 已出现）打开，避免影响开场对白与选项 UI。
            // 每帧重新置一个较大的余额，`HandlePlayerInput` 一帧读一次，按住不放即持续开火。
            PumpPilotShipTrigger();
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
        // #619：客机不填 `PilotBoss`——`PilotFindBosses` 的客机分支只填 `PilotReplica`
        // （见 `:444`）。所以这里若只看 `PilotBoss`，客机必然等满 420 秒才进观察窗，
        // 120 秒的观察预算基本被吃光，w43 全程一条 `PILOT-OBSERVE heartbeat` 都没有。
        // 两端各自等自己那个句柄。
        while ((role == "A" ? PilotBoss : PilotReplica) == null
            && Time.realtimeSinceStartup < untilForCombat && BossFixtureProblem == null)
        {
            PilotForceInstantBossFight();
            PilotFindBosses();
            yield return null;
        }
        BossFixtureLogBoth("PILOT-OBSERVE boss="
            + ((role == "A" ? PilotBoss : PilotReplica) == null ? "-"
                : (role == "A" ? PilotBoss.name : PilotReplica.name))
            + " instantForced=" + (PilotInstantFightForced ? 1 : 0) + " role=" + role);

        float until = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float nextHeartbeat = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            PilotFindBosses();
            PilotSampleBody();
            PilotSamplePastSceneChannel();
            PilotSampleEffects();
            // w10 决定性读数：`PILOT-PROBE` 全程只出现**一次**（hits=0、commits=1）。
            // `PilotNativeEntryDone` 一看到 boss 就返回 true，harness 随即停掉 tick 轮询
            // （`RealPlayBossPastFixture.cs:529-537`），`PumpPilotIntroSkip` 再没跑过——
            // 而 `"past"` 覆盖此刻仍然挂着（`PilotPastController.cs:80` 设的，
            // 要等到 `:146` 的 `PastCameraUtility.UnlockConversation()` 才清）。
            // 所以泵必须挪到这里，与 boss 是否出现无关。
            PumpPilotIntroSkip();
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

    // #619：客机的 Past boss 死亡表现**不在 replica 上**。`TryRetainPastSceneTerminal`
    // （`src/EtgMultiplayerPastScene.cs:389-404`）在收到死亡终态时主动把这一具的 renderer 全关、
    // 刚体全停、GameObject `SetActive(false)`，改由 PAST-SCENE 通道每帧推位置/旋转/缩放/可见来呈现。
    // 所以客机侧必须读那条通道的 view，读 `PilotReplica` 只会恒得 `clips=[]` / `drifted=0`。
    // w63 实测：主机 `sources=21→40`（+19），客机 5 秒后 `views=20→39`（+19），逐轮对齐。
    //
    // 判据读「boss 退役之后**新登记**的 view」，不依赖 Source 前缀：房间自带的 20 条 view
    // 在 boss 死之前就在那里，拿总数当判据恒真；而死亡表现的 Source 既有 `body/<id>`
    // （`PastSceneDeathPrefix` 登记的身体）也有 `death-effect/<n>`（`PastSceneSpawnPostfix`
    // 登记的爆炸），分不清就先不筛前缀，只认「退役那一刻之后新出现的 id」。
    private readonly HashSet<uint> PilotPastViewsBeforeDeath = new HashSet<uint>();
    private bool PilotPastDeathBaselineTaken;
    private int PilotPastNewViewsPeak;
    private string PilotPastNewViewSamples = "";

    private void PilotSamplePastSceneChannel()
    {
        if (role != "B") return;
        try
        {
            IDictionary map = Field<object>("pastSceneViews") as IDictionary;
            if (map == null) return;
            if (!PilotPastDeathBaselineTaken)
            {
                AIActor replica = PilotReplica;
                bool retiredNow = replica == null || replica.gameObject == null
                    || !replica.gameObject.activeSelf
                    || (replica.healthHaver != null && !replica.healthHaver.IsAlive);
                if (!retiredNow) return;
                // 退役这一拍先记下"已经存在的 view"，此后只数新冒出来的。
                foreach (DictionaryEntry entry in map) PilotPastViewsBeforeDeath.Add(Convert.ToUInt32(entry.Key, System.Globalization.CultureInfo.InvariantCulture));
                PilotPastDeathBaselineTaken = true;
                return;
            }
            int fresh = 0;
            string samples = "";
            foreach (DictionaryEntry entry in map)
            {
                uint key = Convert.ToUInt32(entry.Key, System.Globalization.CultureInfo.InvariantCulture);
                if (PilotPastViewsBeforeDeath.Contains(key)) continue;
                fresh++;
                if (samples.Length < 160)
                {
                    string source = MineflayerMember(entry.Value, "Source") as string;
                    samples += (samples.Length == 0 ? "" : "|") + source;
                }
            }
            if (fresh > PilotPastNewViewsPeak)
            {
                PilotPastNewViewsPeak = fresh;
                PilotPastNewViewSamples = samples;
            }
        }
        catch (Exception error) { PilotLastError = "pastScene:" + error.GetType().Name; }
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
            // #619：死亡后按 `BossFinalRogueDeathController.Drift()` 的位移判死亡演出。
            // 只在 `!IsAlive` 之后采，避免把战斗期的正常位移当成漂移。
            bool deadNow = actor.healthHaver != null && !actor.healthHaver.IsAlive;
            Vector2 bodyPos = actor.transform.position.XY();
            if (deadNow && PilotBodyPosKnown
                && (bodyPos - PilotLastBodyPos).sqrMagnitude > 0.01f) PilotBodyDrifted = true;
            PilotLastBodyPos = bodyPos;
            PilotBodyPosKnown = true;
            if (animator != null && animator.CurrentClip != null && !String.IsNullOrEmpty(animator.CurrentClip.name))
            {
                PilotLastClip = animator.CurrentClip.name;
                if (PilotClips.Count < 64) PilotClips.Add(PilotLastClip);
                if (deadNow && PilotLastClip.IndexOf("death", StringComparison.OrdinalIgnoreCase) >= 0)
                    PilotDeathClipFrames++;
                else if (deadNow && PilotLastClip.IndexOf("die", StringComparison.OrdinalIgnoreCase) >= 0)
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
        PilotSamplePastSceneChannel();

        // #619：`PilotDeathClipFrames` 对 BossFinalRogue **恒为 0**——它动画库的 28 个
        // clip 里没有 `die`/`death`（UnityPy 直读 shared_auto_002 的
        // `-8274894153465655573`），`BossFinalRogueDeathController.OnBossDeath` 那句
        // `aiAnimator.PlayUntilCancelled("die")` 找不到 clip，`CurrentClip` 一直是
        // `core_idle`。w44 实测：boss 已 `health zero`、两端都进 credits，
        // 而 `deathFrames=0` 把 verdict 卡成 INCOMPLETE。
        // 这具 boss 的死亡演出是 `Drift()` 的舰体漂移 + `OnDeathExplosionsCR()` 的爆炸，
        // 所以改用漂移位移作判据。
        // 客机没有这条位移可读：产品把 replica 整个停用，改由 PAST-SCENE 通道推渲染器状态
        // （`TryRetainPastSceneTerminal`，见 `PilotSamplePastSceneChannel` 的注释）。
        // 客机的等价判据是「死亡特效 view 在通道里被登记过」。
        bool body = role == "A"
            ? (PilotDeathClipFrames > 0 || PilotBodyDrifted)
            : PilotPastNewViewsPeak > 0;
        bool retired = role == "A" ? PilotBodyGone : (PilotReplica == null || PilotReplica.gameObject == null);
        PilotObservation.N1 = body
            ? (role == "A"
                ? (PilotDeathClipFrames > 0 ? "observed:death-clip-family" : "observed:death-drift")
                : "observed:past-scene-death-views")
            : "INCOMPLETE(pilot-death-clip-not-observed)";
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
            + " skipPresses=" + PilotSkipCommits + " error=" + PilotLastError
            + " pastNewViews=" + PilotPastNewViewsPeak + "[" + PilotPastNewViewSamples + "]";
        BossFixtureLogBoth("PILOT-OBSERVE status=" + PilotObservation.status
            + " deathFrames=" + PilotDeathClipFrames + " drifted=" + (PilotBodyDrifted ? 1 : 0)
            + " pastNewViews=" + PilotPastNewViewsPeak
            + " credits=" + (PilotTimeTubeSeen ? 1 : 0));
        BossFixtureObserverFinalized++;
    }
}
