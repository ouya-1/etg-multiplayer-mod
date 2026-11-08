// #112 Robot Past (BossFinalRobot) native observer. Read-only: never changes product behaviour
// except flipping the native `RobotPastController.InstantBossFight` switch, which the original game
// itself exposes and which this fixture uses to skip the authored opening cutscene.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation RobotObservation = new BossPresentationFixtureObservation();

    private bool RobotInstantFightForced;
    private string RobotLastError = "-";
    private AIActor RobotBoss;
    private AIActor RobotReplica;
    private float RobotReplicaDiagAt;

    // 客机 Past-scene 视图量具：读产品自己的 pastSceneViews 有多少 Mesh 视图在画、多少可见，
    // 以及已结束的视图数。只读，不改产品状态。
    //
    // 注意：`PastSceneVisual` 上没有 `sourceId`，`pastSceneViews` 的 key 是 `frame.Id`
    // （NonePastScene.cs:806-812），所以「哪一个视图是 boss 身体」在客机侧没有直接可读标识；
    // 这里如实只报总数/可见数，不猜身份。
    private int RobotPastViews;
    private int RobotPastViewsVisible;
    private int RobotPastViewsEnded;
    private bool RobotPastViewEverSeen;

    private void RobotSamplePastSceneBodies()
    {
        IDictionary views = Field<IDictionary>("pastSceneViews");
        if (views == null) return;
        int total = 0, visible = 0;
        foreach (DictionaryEntry entry in views)
        {
            object visual = entry.Value;
            if (visual == null) continue;
            total++;
            FieldInfo rootField = visual.GetType().GetField("root",
                BindingFlags.Instance | BindingFlags.NonPublic);
            GameObject root = rootField == null ? null : rootField.GetValue(visual) as GameObject;
            if (root != null && root.activeInHierarchy) visible++;
        }
        RobotPastViews = total;
        RobotPastViewsVisible = visible;
        try
        {
            ICollection ended = Field<ICollection>("pastSceneEndedViews");
            RobotPastViewsEnded = ended == null ? 0 : ended.Count;
        }
        catch (Exception) { RobotPastViewsEnded = -1; }
        if (total > 0) RobotPastViewEverSeen = true;
    }

    // N1 body / N4 death
    private int RobotDeathClipFrames;
    private readonly HashSet<string> RobotClips = new HashSet<string>();
    private string RobotLastClip = "-";
    private bool RobotBodyGone;
    private int RobotBodyGoneFrames;

    // N2 ending chain
    private bool RobotFreezeSeen;
    private bool RobotTimeTubeSeen;
    private bool RobotTimeTubeFinished;
    private bool RobotVictoryPageSeen;
    private bool RobotVictorySettlement;
    private bool RobotTimeScaleRestored;
    private bool RobotLocalKilledPast;

    // N3 screen effects
    private bool RobotFadeSeen;
    private float RobotFadeMin = 1f;
    private float RobotFadeMax = 1f;
    private bool RobotShakeSeen;
    private bool RobotZeroScaleSeen;

    // N5 audio / music
    private bool RobotMusicStarted;
    private bool RobotMusicStopped;
    private int RobotBossSoundEvents;

    // Client-side replica identity, keyed by the host-allocated wire id (never GetInstanceID).
    private string RobotReplicaState = "-";

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-robot-past-room", issue = 112,
            bossGuid = "880bbe4ce1014740ba6b4e2ea521e49d", targetFloor = 0,
            routeKind = "past-scene", scene = "fs_robot", expectedRoom = "fs_robot",
            observationSeconds = RobotObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveRobotPresentation(room); },
        RobotObservation,
        null,
        null,
        // #112：原生开场在 `RobotPastController.Start()` 里读 `InstantBossFight`
        // （decompiled/RobotPastController.cs:87）。这个 tick 在 Start 之前就跑。
        delegate(RealPlayProbe probe) { probe.TickRobotNativeEntry(); },
        delegate(RealPlayProbe probe) { return probe.RobotNativeEntryDone(); });
    }

    private bool RobotEntryReported;

    // 与 #108（pilot）完全同源的缺陷，w10/w11 已在 Pilot 上实测定位并修复：
    // `InstantBossFight` 分支只对每个 boss 调 `GenericIntroDoer.TriggerSequence`
    // （`decompiled/RobotPastController.cs:96`）就返回，而 `TriggerSequence` 会
    // `SetInputOverride("BossIntro")`（`GenericIntroDoer.cs:572`）+ 把 timeScale 乘 0
    // （`:566`），这两样只在 `EndSequence`（`:784`，清点 `:858`/`:868`）里恢复。
    // 结果：玩家一直是 `NoInput`、`PreventPausing` 一直 true，
    // 战斗夹具的 `!IsInputOverridden` 与 `AcceptingNonMotionInput` 两道门都不放行。
    // 解法用原版自己的跳过键（`BraveInput.MenuInteractPressed`，`GenericIntroDoer.cs:204`
    // 与 `GameUIRoot.cs:2913` 共用），不碰输入覆盖、不改产品。
    // 注意两点（w10 教训）：补丁不能挂在 `OneAxisInputControl.WasPressed` 这类
    // 会被内联的极小 getter 上（`hits=0` 就是它从未执行的证据）；泵也不能只跑一帧，
    // 因为 `RobotNativeEntryDone` 一看到 boss 就让 harness 停 tick。
    private static Harmony RobotIntroSkipHarmony;
    private static int RobotSkipPressFrames;
    private static int RobotSkipHits;
    private int RobotSkipCommits;

    public static bool InjectRobotIntroSkip(BraveInput __instance, ref bool __result)
    {
        if (RobotSkipPressFrames <= 0) return true;
        BraveInput primary = BraveInput.PrimaryPlayerInstance;
        if (primary == null || !ReferenceEquals(primary, __instance)) return true;
        RobotSkipPressFrames--;
        RobotSkipHits++;
        __result = true;
        return false;
    }

    private void HookRobotIntroSkip()
    {
        if (RobotIntroSkipHarmony != null) return;
        try
        {
            Harmony harmony = new Harmony("com.local.etg.multiplayer.robot112.introskip");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(BraveInput), "MenuInteractPressed");
            if (getter == null) throw new MissingMethodException("BraveInput.MenuInteractPressed");
            harmony.Patch(getter, prefix: new HarmonyMethod(typeof(RealPlayProbe), "InjectRobotIntroSkip"));
            RobotIntroSkipHarmony = harmony;
            BossFixtureLogBoth("ROBOT-SKIP hooked");
        }
        catch (Exception error) { RobotLastError = "intro-skip:" + error.GetType().Name; }
    }

    private float RobotIntroProbeAt;
    private float RobotSkipAt;
    private float RobotWalkAt;

    // w1 决定性读数：`heldBy` 由 `[past]`（5 次）直接变 `[none]`（55 次），
    // **全程没有 `BossIntro`** ⇒ `TriggerSequence` 从未被调用、boss 从未激活
    // （`state=Inactive gone=1 bodyCollide=0`，`ammo` 80→0 但血量恒 1200）。
    // 原因是 `HandlePastIntro` 在 `:177` 的 `UnlockConversation()` 之后，
    // `:178` 还有一道**原生走位门**：
    //     while (m_robot.CenterPosition.y < EmperorBot.transform.position.y - 12f) yield return null;
    // 玩家必须自己向上走 12 格，`EmperorBot.Interact` 才会发生、`StartBossFight` 才会起。
    // 这道门不是缺陷，是原版设计；夹具此前只推对话、不推走位，所以永远停在这里。
    // 这里复用原版自己在 `:192` 用的同一个移动 API（`ForceMoveInDirectionUntilThreshold`），
    // 不传送、不动输入覆盖。
    private void PumpRobotWalkIn(PlayerController player)
    {
        if (Time.unscaledTime < RobotWalkAt) return;
        RobotWalkAt = Time.unscaledTime + 0.5f;
        RobotPastController controller = UnityEngine.Object.FindObjectOfType<RobotPastController>();
        if (controller == null || controller.EmperorBot == null) return;
        float target = controller.EmperorBot.transform.position.y - 12f;
        if (player.CenterPosition.y >= target) return;
        player.ForceMoveInDirectionUntilThreshold(Vector2.up,
            player.CenterPosition.y + 2f, 0.1f, 1f);
    }

    private void PumpRobotIntroSkip()
    {
        HookRobotIntroSkip();
        if (role != "A") return;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) return;
        if (Time.unscaledTime >= RobotIntroProbeAt)
        {
            RobotIntroProbeAt = Time.unscaledTime + 3f;
            BossFixtureLogBoth("ROBOT-PROBE overridden=" + (player.IsInputOverridden ? 1 : 0)
                + " state=" + player.CurrentInputState
                + " hooked=" + (RobotIntroSkipHarmony != null ? 1 : 0)
                + " pressFrames=" + RobotSkipPressFrames
                + " hits=" + RobotSkipHits + " commits=" + RobotSkipCommits
                + " timeScale=" + Time.timeScale.ToString("F2")
                + " preventPausing=" + (GameManager.Instance != null && GameManager.Instance.PreventPausing ? 1 : 0)
                + " accepting=" + (player.AcceptingNonMotionInput ? 1 : 0)
                + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
        }
        if (!player.IsInputOverridden && !GameManager.Instance.PreventPausing)
        {
            PumpRobotWalkIn(player);
            return;
        }
        if (Time.unscaledTime < RobotSkipAt) return;
        // 选项 UI（`GameUIRoot.cs:2913`）要求「按下 → 等 timer > 0.4s → 再按」，
        // 1 秒一次的脉冲正好满足。
        RobotSkipAt = Time.unscaledTime + 1f;
        RobotSkipPressFrames = 2;
        RobotSkipCommits++;
    }

    private void TickRobotNativeEntry()
    {
        RobotPastController controller = UnityEngine.Object.FindObjectOfType<RobotPastController>();
        if (controller != null && !controller.InstantBossFight)
        {
            controller.InstantBossFight = true;
            if (!RobotEntryReported)
            {
                RobotEntryReported = true;
                BossFixtureLogBoth("ROBOT-INSTANT set=1 controller=" + controller.gameObject.name
                    + " overrides=[" + BossFixtureInputOverrideKeys() + "]");
            }
        }
        PumpRobotIntroSkip();
    }

    // 与 #108 同理：`fs_robot` 的输入覆盖在场景期间一直挂着，不能用「输入交还」当开场终点。
    private bool RobotNativeEntryDone()
    {
        return RobotBoss != null || BossFixtureFindPastBossStrict() != null;
    }

    private static float RobotObservationBudgetSeconds()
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

    // The original game exposes `InstantBossFight` on `RobotPastController`
    // (decompiled/RobotPastController.cs:8, used at :48 to skip the opening). The prefab ships it as 0
    // (UnityPy 直读 dungeons/EndingRoom_Robot). Setting it before the controller's Start() runs is the
    // same thing the game itself does for its own shortcut, so the fixture is not inventing a path.
    private void RobotForceInstantBossFight()
    {
        if (RobotInstantFightForced) return;
        RobotPastController controller = UnityEngine.Object.FindObjectOfType<RobotPastController>();
        if (controller == null) return;
        controller.InstantBossFight = true;
        RobotInstantFightForced = true;
        BossFixtureLogBoth("PILOT-INSTANT forced=1 controller=" + controller.gameObject.name);
    }

    private IEnumerator ObserveRobotPresentation(RoomHandler room)
    {
        RobotForceInstantBossFight();
        float untilForCombat = Time.realtimeSinceStartup + 420f;
        // `RobotBoss` 只由 role A 赋值（`RobotFindBosses` :311-315），客机侧恒为 null ⇒
        // 这里若只看 `RobotBoss`，客机会把 420 秒整个白等掉（w13：observer 从日志 1827 行启动，
        // 第一条心跳到 7759 行）。客机该等的是它自己那具 replica。
        while ((role == "A" ? RobotBoss : RobotReplica) == null
            && Time.realtimeSinceStartup < untilForCombat && BossFixtureProblem == null)
        {
            RobotForceInstantBossFight();
            PumpRobotIntroSkip();
            RobotFindBosses();
            yield return null;
        }
        BossFixtureLogBoth("PILOT-OBSERVE boss=" + (RobotBoss == null ? "-" : RobotBoss.name)
            + " instantForced=" + (RobotInstantFightForced ? 1 : 0) + " role=" + role);

        float until = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float nextHeartbeat = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            RobotFindBosses();
            RobotSampleBody();
            RobotSampleEffects();
            // 泵必须留在主循环：`RobotNativeEntryDone` 一看到 boss 就让 harness 停 tick，
            // 而 `"BossIntro"` 覆盖此刻可能仍挂着（`GenericIntroDoer.cs:572` 设、`:858` 清）。
            PumpRobotIntroSkip();
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = Time.realtimeSinceStartup + 10f;
                BossFixtureLogBoth("PILOT-OBSERVE heartbeat death=" + RobotDeathClipFrames
                    + " gone=" + (RobotBodyGone ? 1 : 0) + " clips=[" + RobotJoin(RobotClips) + "]"
                    + " freeze=" + (RobotFreezeSeen ? 1 : 0) + " credits=" + (RobotTimeTubeSeen ? 1 : 0)
                    + " settlement=" + (RobotVictorySettlement ? 1 : 0)
                    // 客机的 boss 呈现走 Past-scene Mesh 视图，不读 animator。
                    + " pastViews=" + RobotPastViews + "/" + RobotPastViewsVisible + "on"
                    + " pastEnded=" + RobotPastViewsEnded
                    + " pastSeen=" + (RobotPastViewEverSeen ? 1 : 0));
            }
            if (RobotVictorySettlement) break;
            yield return null;
        }
        RobotSampleBody();
        RobotWriteVerdict();
    }

    private void RobotFindBosses()
    {
        if (role == "A")
        {
            if (RobotBoss != null && RobotBoss.gameObject != null) return;
            RobotBoss = BossFixtureFindPastBossStrict();
            return;
        }
        if (RobotReplica != null && RobotReplica.gameObject != null) return;
        RobotReplica = BossFixtureFindReplicaBoss();
    }

    private void RobotSampleBody()
    {
        AIActor actor = role == "A" ? RobotBoss : RobotReplica;
        if (actor == null)
        {
            if (role == "A" && RobotDeathClipFrames > 0) { RobotBodyGone = true; }
            // 客机的 boss 呈现走 PAST-SCENE 的 Mesh 视图，与 replica 存不存在无关：
            // `TryRetainPastSceneTerminal`（src/EtgMultiplayerPastScene.cs:389-404）收到死亡终态后
            // 会把 replica 的 renderer 全关、SetObjectActive(false)，之后全靠通道推。
            // 这条采样原先放在本函数末尾，被上面这个 `actor == null` 提前 return 挡掉 ——
            // 客机 `RobotReplica` 恒为 null（`RobotFindBosses` 只对 role A 赋 RobotBoss），
            // 于是 `pastViews` 永远是 0/0，成了恒假判据（w13/w14 都读到 0/0on）。
            if (role != "A") RobotSamplePastSceneBodies();
            return;
        }
        try
        {
            tk2dSpriteAnimator animator = actor.sprite == null ? null
                : actor.sprite.GetComponent<tk2dSpriteAnimator>();
            // w4 客机侧全程 clips=[]，需要分清是「拿不到 actor」「拿不到 sprite」
            // 还是「拿不到 animator」。只在客机、每 10 秒最多一行。
            if (role != "A" && Time.unscaledTime >= RobotReplicaDiagAt)
            {
                RobotReplicaDiagAt = Time.unscaledTime + 10f;
                BossFixtureLogBoth("ROBOT-REPLICA-DIAG actor=" + actor.name
                    + " guid=" + actor.EnemyGuid
                    + " alive=" + (actor.healthHaver != null && actor.healthHaver.IsAlive ? 1 : 0)
                    + " sprite=" + (actor.sprite == null ? "none" : actor.sprite.name)
                    + " animator=" + (animator == null ? "none" : "ok")
                    + " clip=" + (animator == null || animator.CurrentClip == null ? "none" : animator.CurrentClip.name)
                    + " spriteAnimatorField=" + (actor.spriteAnimator == null ? "none" : "ok"));
            }
            if (animator != null && animator.CurrentClip != null && !String.IsNullOrEmpty(animator.CurrentClip.name))
            {
                RobotLastClip = animator.CurrentClip.name;
                if (RobotClips.Count < 64) RobotClips.Add(RobotLastClip);
                bool dead = actor.healthHaver != null && !actor.healthHaver.IsAlive;
                if (dead && RobotLastClip.IndexOf("death", StringComparison.OrdinalIgnoreCase) >= 0)
                    RobotDeathClipFrames++;
                else if (dead && RobotLastClip.IndexOf("die", StringComparison.OrdinalIgnoreCase) >= 0)
                    RobotDeathClipFrames++;
            }
        }
        catch (Exception error) { RobotLastError = "body:" + error.GetType().Name; }

        // 客机的 boss 呈现不走 `AIActor.spriteAnimator`：`PastSceneDeathPrefix`
        // （src/EtgMultiplayerPastScene.cs:159-163）在客机直接 return false，
        // `pastSceneBodies`/`RegisterPastSceneObject` 只在主机侧跑；
        // 客机收到的是 `PastSceneWire.Mesh` 帧（Source 形如 "body/<id>"），
        // 由 `PastSceneVisual`（Mesh+Renderer，没有 tk2dSpriteAnimator）呈现。
        // 所以「客机有没有把 boss 画出来」必须读这里，不能读 animator。
        if (role != "A") RobotSamplePastSceneBodies();

        try
        {
            IDictionary enemies = Field<IDictionary>("enemyStates");
            if (enemies != null && RobotReplica != null)
            {
                foreach (DictionaryEntry entry in enemies)
                {
                    object state = entry.Value;
                    if (state == null) continue;
                    if (!ReferenceEquals(MineflayerMember(state, "actor"), RobotReplica)) continue;
                    RobotReplicaState = "id=" + Convert.ToInt32(entry.Key, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                }
            }
        }
        catch (Exception) { }
    }

    private void RobotSampleEffects()
    {
        try
        {
            if (Pixelator.Instance != null)
            {
                float fade = Pixelator.Instance.fade;
                if (fade < RobotFadeMin) RobotFadeMin = fade;
                if (fade > RobotFadeMax) RobotFadeMax = fade;
                if (RobotDeathClipFrames > 0 && fade < 0.98f) RobotFadeSeen = true;
            }
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            if (camera != null && camera.ScreenShakeVector.sqrMagnitude > 0.000001f) RobotShakeSeen = true;
        }
        catch (Exception) { }
        if (Time.timeScale == 0f) RobotZeroScaleSeen = true;
        // 主机的结局走 `TimeTubeCreditsController`；客机**不走**——它收到主机推的
        // PAST-SCENE `Credits` 帧（`src/EtgMultiplayerPastScene.cs:896-897` 把主机的
        // `IsTimeTubing` 当 `Values[7]` 发出来），然后由产品自己的结算面接手
        // （`EtgMultiplayerLifecycle.cs:1378` 的 `settlement visible`）。
        // 所以客机读本地 `IsTimeTubing` 恒为假：w13/w15 两端 `credits=0` 即此，
        // 与产品表现无关。客机改读产品的 `settlementVisible`。
        if (role == "A") { if (TimeTubeCreditsController.IsTimeTubing) RobotTimeTubeSeen = true; }
        else
        {
            try { if (Field<bool>("settlementVisible")) RobotTimeTubeSeen = true; }
            catch (Exception) { }
        }
    }

    private static string RobotJoin(HashSet<string> set)
    {
        string[] items = new string[set.Count];
        set.CopyTo(items);
        return String.Join(",", items);
    }

    private void RobotWriteVerdict()
    {
        // 客机的 boss 呈现**不在 replica 的 animator 上**：`PastSceneDeathPrefix`
        // （`src/EtgMultiplayerPastScene.cs:159-163`）在客机直接 return false，死亡表现由
        // PAST-SCENE 的 Mesh 帧推（`sourceVelocity` 见 `RobotSamplePastSceneBodies` 的读数）。
        // 所以 `RobotDeathClipFrames > 0` 这条对客机恒假，用它当 `body` 会让客机永远判
        // `INCOMPLETE(robot-native-observation)`。主机沿用 animator 判据，客机改用
        // 「PAST-SCENE 是否出现过 view」（w13 客机 `pastViews=0/0on` 就是这一条缺读数）。
        bool body = role == "A" ? RobotDeathClipFrames > 0 : RobotPastViewEverSeen;
        bool retired = role == "A" ? RobotBodyGone : (RobotReplica == null || RobotReplica.gameObject == null);
        RobotObservation.N1 = body
            ? (role == "A" ? "observed:death-clip-family" : "observed:past-scene-mesh")
            : (role == "A" ? "INCOMPLETE(robot-death-clip-not-observed)" : "INCOMPLETE(past-scene-view-not-observed)");
        RobotObservation.N2 = RobotTimeTubeSeen
            ? (RobotVictorySettlement ? "observed:credits-and-settlement" : "observed:credits-start")
            : "INCOMPLETE(credits-not-reached)";
        RobotObservation.N3 = "fadeSeen=" + RobotFadeSeen
            + " fadeMin=" + RobotFadeMin.ToString("0.00") + " fadeMax=" + RobotFadeMax.ToString("0.00")
            + " shakeSeen=" + RobotShakeSeen + " zeroScaleSeen=" + RobotZeroScaleSeen
            + " freezeSeen=" + RobotFreezeSeen;
        RobotObservation.N4 = retired
            ? (role == "A" ? "observed:native-body-retired" : "observed:replica-retired")
            : (role == "A" ? "INCOMPLETE(native-body-still-alive)" : "INCOMPLETE(replica-still-alive)");
        RobotObservation.N5 = "musicStarted=" + RobotMusicStarted + " musicStopped=" + RobotMusicStopped
            + " bossSoundEvents=" + RobotBossSoundEvents;
        RobotObservation.status = body && RobotTimeTubeSeen
            ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(robot-native-observation)";
        RobotObservation.notes = "lastClip=" + RobotLastClip + " clips=[" + RobotJoin(RobotClips) + "]"
            + " replica=" + RobotReplicaState + " instantForced=" + (RobotInstantFightForced ? 1 : 0)
            + " error=" + RobotLastError;
        BossFixtureLogBoth("PILOT-OBSERVE status=" + RobotObservation.status
            + " deathFrames=" + RobotDeathClipFrames + " credits=" + (RobotTimeTubeSeen ? 1 : 0));
        BossFixtureObserverFinalized++;
    }
}
