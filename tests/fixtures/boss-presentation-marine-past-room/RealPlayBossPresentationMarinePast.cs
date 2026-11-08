// #620 Marine (Soldier) Past — BossFinalMarine native observer.
// Read-only. The only native switch it touches is the advance input the authored talk loops already
// wait for, exactly as a real playthrough would.
//
// 场景链（decompiled/PastLabMarineController.cs）：
//   `Engage()`（:49）起传送门 `HandlePortal()`（:65），`TerrorPortal` 用
//   `sprite.renderer.material.SetVector("_LocalTime", …)` 逐帧推进（:86）；
//   实验室演员是 `LeftRedMarine` / `LeftGreenMarine` / `RightRedMarine` / `RightGreenMarine`
//   四具 tk2dSpriteAnimator（:7-13），`HandleBossKilled()` 里统一关闭（:270-273）；
//   boss 死亡走 `BossFinalMarineDeathController:81 → PastLabMarineController.OnBossKilled()`（:249），
//   之后传送玩家 → `VictoryTalkDoer.Interact` 对白 → 冻结帧 → 时间管 credits → 胜利页（:259-300）。
//
// 与 Bullet/Pilot 的差别：
//   - `BossFinalMarine` 的 `SkipBossCard=0`、`bossHealthBar=1`（MainBar）、
//     `OnlyAllowSpecialBossDamage=0`、`maximumHealth=1150`（UnityPy 直读 prefab），
//     所以普通枪就能打，不需要反射那套，也不再需要 `BossFixtureIntroCardExpected` 的特例。
//   - 场景控制器是 `PastLabMarineController`（`fs_soldier`），不是 `BulletPastRoomController`。
using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation MarineObservation =
        new BossPresentationFixtureObservation();

    private const string MarineBossGuid = "dc3cd41623d447aeba77c77c99598426";

    private string MarineLastError = "-";
    private AIActor MarineBoss;
    private AIActor MarineReplica;

    // N1 body / N4 death：这具 boss 的死亡走 `BossFinalMarineDeathController`，
    // 与 Pilot 一样可能没有 `die` 剪辑，所以「活着/不活着」单独记，不依赖剪辑名。
    private readonly HashSet<string> MarineClips = new HashSet<string>();
    private int MarineDeathClipFrames;
    private bool MarineBodyGone;

    // N2 传送门 / 实验室演员 / 收尾。
    private bool MarinePortalSeen;
    private float MarinePortalRadiusMin = -1f;
    private int MarineActorsAliveMax;
    private bool MarineActorsHidden;
    private bool MarineVictoryTalkSeen;
    private bool MarineFreezeSeen;
    private bool MarineTimeTubeSeen;
    private bool MarineTimeScaleRestored;
    private bool MarineVictorySettlement;

    // 对话推进（原生 `TalkDoerLite` 循环）
    private static Harmony MarineInputHarmony;
    private static int MarinePressFrames;
    private static int MarinePressHits;
    private int MarinePressCommits;
    private float MarineAdvanceAt;
    private float MarineProbeAt;

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-marine-past-room", issue = 620,
            bossGuid = MarineBossGuid, targetFloor = 0,
            routeKind = "past-scene", scene = "fs_soldier", expectedRoom = "fs_soldier",
            observationSeconds = MarineObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveMarinePresentation(room); },
        MarineObservation,
        null,
        null,
        delegate(RealPlayProbe probe) { probe.TickMarineNativeEntry(); },
        delegate(RealPlayProbe probe) { return probe.MarineNativeEntryDone(); },
        delegate(RealPlayProbe probe) { return probe.MarineArenaEntryPoint(); });
    }

    // `fs_soldier` 只有一个竞技场，boss 的 `ParentRoom` 就是落点。w6 的 Bullet Past 教训
    // 是「别按房间序号猜」——那里是四房串联，这里不是，但同一条原则适用：
    // 落点由 boss 自己所在的房间决定。
    private Vector2? MarineArenaEntryPoint()
    {
        if (BossFixtureRoom != null) return BossFixtureRoom.area.UnitCenter;
        return null;
    }

    private static float MarineObservationBudgetSeconds()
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
        return 600f;
    }

    // 与 #622/#108 同一个挂点：`BraveInput.MenuInteractPressed`（decompiled/BraveInput.cs:261）
    // 是 `GenericIntroDoer.cs:204` / `GameUIRoot.cs:2913` / `WasAdvanceDialoguePressed`（:1116/1132）
    // 三处共用的确认键聚合点，有真实方法体、不会被 JIT 内联掉。
    public static bool InjectMarineAdvance(BraveInput __instance, ref bool __result)
    {
        if (MarinePressFrames <= 0) return true;
        BraveInput primary = BraveInput.PrimaryPlayerInstance;
        if (primary == null || !ReferenceEquals(primary, __instance)) return true;
        MarinePressFrames--;
        MarinePressHits++;
        __result = true;
        return false;
    }

    private void HookMarineAdvance()
    {
        if (MarineInputHarmony != null) return;
        try
        {
            Harmony harmony = new Harmony("com.local.etg.multiplayer.marine620.advance");
            System.Reflection.MethodInfo getter =
                AccessTools.PropertyGetter(typeof(BraveInput), "MenuInteractPressed");
            if (getter == null) throw new MissingMethodException("BraveInput.MenuInteractPressed");
            harmony.Patch(getter, prefix: new HarmonyMethod(typeof(RealPlayProbe), "InjectMarineAdvance"));
            MarineInputHarmony = harmony;
            BossFixtureLogBoth("MARINE-SKIP hooked");
        }
        catch (Exception error) { MarineLastError = "advance:" + error.GetType().Name; }
    }

    private static void UnhookMarineAdvance()
    {
        if (MarineInputHarmony != null) MarineInputHarmony.UnpatchSelf();
        MarineInputHarmony = null;
        MarinePressFrames = 0;
    }

    private void TickMarineNativeEntry()
    {
        HookMarineAdvance();
        PumpMarineAdvance();
    }

    private void PumpMarineAdvance()
    {
        if (role != "A") return;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) return;
        if (Time.unscaledTime >= MarineProbeAt)
        {
            MarineProbeAt = Time.unscaledTime + 3f;
            BossFixtureLogBoth("MARINE-PROBE overridden=" + (player.IsInputOverridden ? 1 : 0)
                + " state=" + player.CurrentInputState
                + " hooked=" + (MarineInputHarmony != null ? 1 : 0)
                + " pressFrames=" + MarinePressFrames
                + " hits=" + MarinePressHits + " commits=" + MarinePressCommits
                + " timeScale=" + Time.timeScale.ToString("F2")
                + " accepting=" + (player.AcceptingNonMotionInput ? 1 : 0)
                + " boss=" + (MarineBoss != null ? 1 : 0)
                + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
        }
        // 只在「有东西压着输入」时按：那是原生对白 / 过场在等推进键。
        if (!player.IsInputOverridden && !GameManager.Instance.PreventPausing) return;
        if (Time.unscaledTime < MarineAdvanceAt) return;
        MarineAdvanceAt = Time.unscaledTime + 1f;
        MarinePressFrames = 2;
        MarinePressCommits++;
    }

    private bool MarineNativeEntryDone()
    {
        return MarineBoss != null || BossFixtureFindPastBossStrict() != null;
    }

    private IEnumerator ObserveMarinePresentation(RoomHandler room)
    {
        // 客机不等 boss 出现：它要确认的是副本已按主机死亡流退役，而 observer 循环拿到的
        // 第一个时间片往往已在 post-kill hold 之后（#622 的 w29 实测：armed 27 秒、
        // 第一次心跳 457 秒，那 430 秒全花在等一个不会再出现的副本上）。
        if (role == "A")
        {
            float untilForBoss = Time.realtimeSinceStartup + 420f;
            while (MarineBoss == null
                   && Time.realtimeSinceStartup < untilForBoss && BossFixtureProblem == null)
            {
                MarineFindBoss();
                yield return null;
            }
        }
        else
        {
            MarineFindBoss();
        }
        BossFixtureLogBoth("MARINE-OBSERVE boss=" + (MarineBoss == null ? "-" : MarineBoss.name)
            + " role=" + role);

        float until = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float nextHeartbeat = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            MarineFindBoss();
            MarineSampleBody();
            MarineSampleEffects();
            PumpMarineAdvance();
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = Time.realtimeSinceStartup + 10f;
                BossFixtureLogBoth("MARINE-OBSERVE heartbeat"
                    + " death=" + MarineDeathClipFrames
                    + " gone=" + (MarineBodyGone ? 1 : 0)
                    + " clips=[" + MarineJoin(MarineClips) + "]"
                    + " portal=" + (MarinePortalSeen ? 1 : 0)
                    + " radiusMin=" + MarinePortalRadiusMin.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " actorsMax=" + MarineActorsAliveMax
                    + " actorsHidden=" + (MarineActorsHidden ? 1 : 0)
                    + " victoryTalk=" + (MarineVictoryTalkSeen ? 1 : 0)
                    + " freeze=" + (MarineFreezeSeen ? 1 : 0)
                    + " credits=" + (MarineTimeTubeSeen ? 1 : 0)
                    + " settlement=" + (MarineVictorySettlement ? 1 : 0));
            }
            if (MarineVictorySettlement) break;
            yield return null;
        }
        // 客机：判据要读的共享字段由并行的 `BossFixtureObserveClientFight` 置位，
        // 而那条协程要跑完 420 秒 post-kill hold 才收尾（#622 的 w30/w31 实测：
        // observer 每次都比它早结束）。等到共享判据落地为止，窗口覆盖 post-kill hold。
        if (role != "A")
        {
            float shareUntil = Time.realtimeSinceStartup + BossFixturePostKillHoldSeconds + 120f;
            while (!BossFixtureHealthZero && Time.realtimeSinceStartup < shareUntil
                   && BossFixtureProblem == null)
            {
                MarineFindBoss();
                yield return null;
            }
            if (BossFixtureHealthZero) MarineBodyGone = true;
        }
        // 结局链可能比 `observationSeconds` 长一点（#622 的 w26 实测只差约 20 秒，
        // 但 verdict 已写完导致 settlement=0）。
        // 客机的 `settlement` 会先到、credits 序列在它之后才开始（#622 的 w34 实测），
        // 所以客机要等到 credits 也出现或用满窗口。
        if (MarineBodyGone || MarineDeathClipFrames > 0)
        {
            float endingUntil = Time.realtimeSinceStartup + (role == "A" ? 90f : 240f);
            while (Time.realtimeSinceStartup < endingUntil && BossFixtureProblem == null)
            {
                MarineSampleEffects();
                if (role == "A" ? MarineVictorySettlement : (MarineVictorySettlement && MarineTimeTubeSeen))
                    break;
                yield return null;
            }
        }
        MarineSampleBody();
        MarineWriteVerdict();
    }

    private void MarineFindBoss()
    {
        if (role != "A")
        {
            // 客机 observer 可能启动得比 boss 副本的寿命晚（#622 的 w26/w27 实测：副本
            // 早已 `replica boss gone`）。所以找不到当前副本时，用共享夹具自己的持久判据：
            // `BossFixtureObserveClientFight` 见过副本又看着它消失时会置
            // `BossFixtureRoomClearedState`（tests/RealPlayBossPresentationFixture.cs:1941）。
            if (MarineReplica != null && MarineReplica.gameObject != null) return;
            AIActor found = BossFixtureFindReplicaBoss();
            if (found != null)
            {
                MarineReplica = found;
                return;
            }
            if (BossFixtureRoomClearedState) MarineBodyGone = true;
            return;
        }
        List<HealthHaver> havers = StaticReferenceManager.AllHealthHavers;
        if (havers == null) return;
        for (int i = 0; i < havers.Count; i++)
        {
            HealthHaver health = havers[i];
            AIActor actor = health == null ? null : health.aiActor;
            if (actor == null) continue;
            if (MarineBoss == null
                && string.Equals(actor.EnemyGuid, MarineBossGuid, StringComparison.OrdinalIgnoreCase))
                MarineBoss = actor;
        }
    }

    private void MarineSampleBody()
    {
        AIActor actor = role == "A" ? MarineBoss : MarineReplica;
        if (actor == null || actor.gameObject == null) return;
        if (actor.healthHaver != null && !actor.healthHaver.IsAlive) MarineBodyGone = true;
        if (actor.spriteAnimator == null) return;
        tk2dSpriteAnimationClip clip = actor.spriteAnimator.CurrentClip;
        if (clip == null) return;
        MarineClips.Add(clip.name);
        // 死亡剪辑名逐 boss 不同（Gunon 是 `die`、Convict 是 `die`，也有 `death`），
        // 所以整词匹配两种写法，不用 `Contains("die")` 免得误命中 `idle`。
        if (MarineIsDeathClip(clip.name)) MarineDeathClipFrames++;
    }

    private static bool MarineIsDeathClip(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (string.Equals(name, "die", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(name, "death", StringComparison.OrdinalIgnoreCase)) return true;
        return name.StartsWith("die_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("death_", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("_die", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("_death", StringComparison.OrdinalIgnoreCase);
    }

    private void MarineSampleEffects()
    {
        // 场景控制器（传送门、四具实验室演员、胜利对白）只在主机侧有意义——它由主机的
        // `PastLabMarineController` 驱动。而 `freeze`/`credits`/`settlement` 是**本端自己的**
        // 状态，客机同样会发生（#622 的 w33 实测客机日志里就有
        // `Normal victory entered custom multiplayer settlement` 与 `settlement visible`）。
        // 客机侧先探一次控制器实况：m1/m2 两窗的客机读数全空，但还分不清是
        // 「客机没有这个控制器」还是「有控制器但字段为空」。
        MarineProbeController(role);
        PastLabMarineController controller = role == "A" ? MarineFindController() : null;
        if (controller != null)
        {
            // 传送门：`Engage()` 把它 `SetActive(true)`（decompiled/PastLabMarineController.cs:74）。
            // 半径证据取 `TerrorPortal` 的 localScale——原版 `HandlePortal()` 在 :78-88 逐帧改材质
            // `_LocalTime` 并推进缩放，这里只读，不改。
            if (controller.TerrorPortal != null && controller.TerrorPortal.gameObject.activeInHierarchy)
            {
                MarinePortalSeen = true;
                float radius = controller.TerrorPortal.transform.localScale.x;
                if (MarinePortalRadiusMin < 0f || radius < MarinePortalRadiusMin) MarinePortalRadiusMin = radius;
            }
            int alive = 0;
            if (MarineActive(controller.LeftRedMarine)) alive++;
            if (MarineActive(controller.LeftGreenMarine)) alive++;
            if (MarineActive(controller.RightRedMarine)) alive++;
            if (MarineActive(controller.RightGreenMarine)) alive++;
            if (alive > MarineActorsAliveMax) MarineActorsAliveMax = alive;
            if (MarineActorsAliveMax > 0 && alive == 0) MarineActorsHidden = true;
            // 胜利对白：`HandleBossKilled()` 在 :274 把它 `SetActive(true)`，随后 `Interact`（:288）。
            if (controller.VictoryTalkDoer != null && controller.VictoryTalkDoer.gameObject.activeInHierarchy)
                MarineVictoryTalkSeen = true;
        }
        if (Pixelator.Instance != null && Pixelator.Instance.saturation < 0.95f) MarineFreezeSeen = true;
        // `IsTimeTubing` 是原版自己维护的静态标志（decompiled/TimeTubeCreditsController.cs:94 置真、
        // :329 置假）。不再并列 `CreditsPanel.activeInHierarchy`——那是 DF GUI 常驻件，
        // 恒真，w21（#622）已实测它是零证据量的假读数。
        if (TimeTubeCreditsController.IsTimeTubing) MarineTimeTubeSeen = true;
        if (Time.timeScale > 0f && (MarineFreezeSeen || MarineTimeTubeSeen)) MarineTimeScaleRestored = true;
        // 读产品的持久字段 `settlementVisible`（`src/EtgMultiplayerLifecycle.cs:414/454/1362`）；
        // `victorySettlementRequested`/`settlementPending` 是瞬时请求标志，会在采样间隔之间
        // 翻转又落下（#622 的 w23 读到、w24 没读到，而两次结算都真实发生过），只作补充。
        MarineVictorySettlement = Field<bool>("settlementVisible")
            || Field<bool>("victorySettlementRequested")
            || Field<bool>("settlementPending");
    }

    private static bool MarineActive(tk2dSpriteAnimator animator)
    {
        return animator != null && animator.gameObject != null && animator.gameObject.activeInHierarchy;
    }

    private PastLabMarineController MarineFindController()
    {
        PastLabMarineController[] all = UnityEngine.Object.FindObjectsOfType<PastLabMarineController>();
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null) return all[i];
        return null;
    }

    // 一次性诊断：记录本端到底找得到几个 `PastLabMarineController`、字段是否齐。
    // m1/m2 两窗客机的场景对象读数全空（clips=[] portal=0 actorsMax=0 victoryTalk=0），
    // 但分不清是「客机没有这个控制器」还是「有控制器但字段为空」。
    private void MarineProbeController(string who)
    {
        if (MarineControllersSeen >= 0) return;
        PastLabMarineController[] all = UnityEngine.Object.FindObjectsOfType<PastLabMarineController>();
        MarineControllersSeen = all.Length;
        string detail = "";
        if (all.Length > 0 && all[0] != null)
            detail = " name=" + all[0].gameObject.name
                + " active=" + (all[0].gameObject.activeInHierarchy ? 1 : 0)
                + " portal=" + (all[0].TerrorPortal != null ? 1 : 0)
                + " portalActive=" + (all[0].TerrorPortal != null && all[0].TerrorPortal.gameObject.activeInHierarchy ? 1 : 0)
                + " actors=" + ((all[0].LeftRedMarine != null ? 1 : 0)
                    + (all[0].LeftGreenMarine != null ? 1 : 0)
                    + (all[0].RightRedMarine != null ? 1 : 0)
                    + (all[0].RightGreenMarine != null ? 1 : 0))
                + " victoryTalk=" + (all[0].VictoryTalkDoer != null ? 1 : 0);
        BossFixtureLogBoth("MARINE-CONTROLLER role=" + who + " found=" + all.Length + detail);
    }

    private int MarineControllersSeen = -1;

    private string MarineJoin(HashSet<string> clips)
    {
        string[] array = new string[clips.Count];
        clips.CopyTo(array);
        Array.Sort(array, StringComparer.Ordinal);
        return string.Join(",", array);
    }

    private void MarineWriteVerdict()
    {
        UnhookMarineAdvance();
        // `BossFinalMarine` 的 prefab 直读是 `SkipBossCard=0`、`bossHealthBar=1`、
        // `OnlyAllowSpecialBossDamage=0`、`maximumHealth=1150`，所以它走最规矩的一条路：
        // 普通枪打死 → `BossFinalMarineDeathController:81` 调 `OnBossKilled()` →
        // 传送 → `VictoryTalkDoer` 对白 → 冻结帧 → 时间管 credits → 胜利页。
        bool body = MarineBodyGone || MarineDeathClipFrames > 0;
        bool ending = MarineTimeTubeSeen && MarineVictorySettlement;
        MarineObservation.N1 = body
            ? (MarineDeathClipFrames > 0 ? "observed:death-clip-family" : "observed:body-retired")
            : "INCOMPLETE(marine-still-alive)";
        MarineObservation.N2 = MarineTimeTubeSeen
            ? (MarineVictorySettlement ? "observed:credits-and-settlement" : "observed:credits-start")
            : "INCOMPLETE(credits-not-reached)";
        MarineObservation.N3 = "portalSeen=" + MarinePortalSeen
            + " portalRadiusMin=" + MarinePortalRadiusMin.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " freezeSeen=" + MarineFreezeSeen
            + " timeScaleRestored=" + MarineTimeScaleRestored;
        MarineObservation.N4 = MarineActorsAliveMax > 0 && MarineActorsHidden
            ? "observed:lab-actors-retired(max=" + MarineActorsAliveMax + ")"
            : "INCOMPLETE(lab-actors-still-visible,max=" + MarineActorsAliveMax + ")";
        MarineObservation.N5 = "victoryTalk=" + MarineVictoryTalkSeen
            + " clips=" + MarineClips.Count;
        MarineObservation.status = body && ending && MarineVictoryTalkSeen
            ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(marine-past-native-observation)";
        MarineObservation.notes = "deathFrames=" + MarineDeathClipFrames
            + " actorsMax=" + MarineActorsAliveMax
            + " error=" + MarineLastError;
        BossFixtureLogBoth("MARINE-VERDICT deathFrames=" + MarineDeathClipFrames
            + " gone=" + (MarineBodyGone ? 1 : 0)
            + " clips=[" + MarineJoin(MarineClips) + "]"
            + " portal=" + (MarinePortalSeen ? 1 : 0)
            + " radiusMin=" + MarinePortalRadiusMin.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " actorsMax=" + MarineActorsAliveMax
            + " actorsHidden=" + (MarineActorsHidden ? 1 : 0)
            + " victoryTalk=" + (MarineVictoryTalkSeen ? 1 : 0)
            + " freeze=" + (MarineFreezeSeen ? 1 : 0)
            + " credits=" + (MarineTimeTubeSeen ? 1 : 0)
            + " settlement=" + (MarineVictorySettlement ? 1 : 0)
            + " timeScaleRestored=" + (MarineTimeScaleRestored ? 1 : 0)
            + " status=" + MarineObservation.status
            + " error=" + MarineLastError);
        BossFixtureObserverFinalized++;
    }
}
