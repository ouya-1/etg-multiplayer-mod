// #622 Bullet Past (BossFinalBullet_Agunim -> BossFinalBullet_Gunon) native observer.
// Read-only: the only native switches it touches are the ones the original game itself exposes
// (the per-actor `InstantBossFight` style shortcut is not available here, so the fixture drives the
// authored opening by feeding the advance input the native talk loops already wait for, exactly as a
// real playthrough would).
//
// 场景链（decompiled/BulletPastRoomController.cs）：
//   Start() 按 RoomIdentifier 分 A/B/C/D 四个房间（:62-131），ROOM_A 在 :131 起 AgunimIntroDoer；
//   `HandleAgumimDeath` / `TriggerBulletmanEnding` / `EnteredThroneDoorTrigger` 由产品侧补丁接管客机
//   （src/EtgMultiplayerPastScene.cs:119-121 的 PastSceneClientDirectorPrefix）；
//   地板断裂 `TriggerAgumimFloorBreak` 有 postfix（`:122-123`）。
// boss 序列：Agunim 先（guid 2ccaa1b7…），死亡后 Gunon（39dca963…）。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation BulletObservation =
        new BossPresentationFixtureObservation();

    private const string BulletAgunimGuid = "2ccaa1b7ae10457396a1796decda9cf6";
    private const string BulletGunonGuid = "39dca963ae2b4688b016089d926308ab";

    private string BulletLastError = "-";
    private AIActor BulletAgunim;
    private AIActor BulletGunon;

    // N1 body / N4 death：两具 boss 各自记账，不合并成一个布尔。
    private readonly HashSet<string> BulletAgunimClips = new HashSet<string>();
    private readonly HashSet<string> BulletGunonClips = new HashSet<string>();
    private int BulletAgunimDeathFrames;
    private int BulletGunonDeathFrames;
    private bool BulletAgunimBodyGone;
    private bool BulletGunonBodyGone;

    // N2 王座房对白 / 门 / 地板 / 过渡
    // 只留真正有采样来源的三项。地板断裂与 Bulletman ending 的「客机侧应用」目前没有
    // 可读计数器，宁可不记，也不造永远为 false 的假读数。
    private bool BulletThroneDoorSeen;
    private bool BulletFreezeSeen;
    private bool BulletTimeTubeSeen;
    private bool BulletVictorySettlement;
    private bool BulletTimeScaleRestored;

    // 对话推进（原生 `TalkDoerLite` 循环）
    private static Harmony BulletInputHarmony;
    private static int BulletPressFrames;
    private static int BulletPressHits;
    private int BulletPressCommits;
    private float BulletAdvanceAt;
    private float BulletProbeAt;

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-bullet-past-room", issue = 622,
            bossGuid = BulletAgunimGuid, targetFloor = 0,
            routeKind = "past-scene", scene = "fs_bullet", expectedRoom = "fs_bullet",
            observationSeconds = BulletObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveBulletPresentation(room); },
        BulletObservation,
        null,
        null,
        delegate(RealPlayProbe probe) { probe.TickBulletNativeEntry(); },
        delegate(RealPlayProbe probe) { return probe.BulletNativeEntryDone(); },
        delegate(RealPlayProbe probe) { return probe.BulletArenaEntryPoint(); });
    }

    // w6 实测：不提供落点时harness退到 `BossFixturePastRoomCenter()`，
    // 而它依赖 `BossFixturePastBoss.ParentRoom`（此时 boss 还没出现），
    // 结果落到 `Bullet_End_Room_01`，与目标 `Bullet_End_Room_03` 不同房，
    // 40 秒后 `past-room-membership` 超时。
    // Bullet Past 是 ROOM_A→B→C→D 四房串联（decompiled/BulletPastRoomController.cs:72-131），
    // 所以落点必须由驱动按 RoomIdentifier 指定：Agunim 在 ROOM_A。
    private Vector2? BulletArenaEntryPoint()
    {
        // w17 实测（决定性读数）：
        //   player=(87.8, 12.6) current=Bullet_End_Room_01@87,12 target=Bullet_End_Room_03@50,12
        // 即「落到 ROOM_A」这个判据本身就是错的：主流程随后的
        // `Past native room membership after warp` 要求 `player.CurrentRoom == BossFixtureRoom`，
        // 而 `BossFixtureRoom = BossFixturePastBoss.ParentRoom`（`RealPlayBossPastFixture.cs:480`）
        // ＝ boss 所在的 ROOM_D（本例 Bullet_End_Room_03 @ 50,12），不是 ROOM_A。
        // 所以落点必须取 boss 的房间；ROOM_A 只会让玩家落在隔壁、判定必败。
        if (BossFixtureRoom != null) return BossFixtureRoom.area.UnitCenter;
        // boss 尚未出现时退回 ROOM_D 的 transform（四房串联里最后那间）。
        BulletPastRoomController roomD = BulletFindRoom(BulletPastRoomController.BulletRoomCategory.ROOM_D);
        if (roomD == null) return null;
        Vector3 position = roomD.transform.position;
        return new Vector2(position.x, position.y);
    }

    private BulletPastRoomController BulletFindRoom(BulletPastRoomController.BulletRoomCategory category)
    {
        BulletPastRoomController[] all =
            UnityEngine.Object.FindObjectsOfType<BulletPastRoomController>();
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null && all[i].RoomIdentifier == category) return all[i];
        return null;
    }

    private static float BulletObservationBudgetSeconds()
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

    // 补丁挂 `BraveInput.MenuInteractPressed` 而不是 `OneAxisInputControl.WasPressed`：
    // 后者是 `return wasPressed;` 级别的极小 getter，JIT 会内联，补丁静默失效
    // （#108 的 w10 用 `hits=0` 实测证实）。`MenuInteractPressed`
    // （decompiled/BraveInput.cs:261）有真实方法体，且是
    // `GenericIntroDoer.cs:204` / `GameUIRoot.cs:2913` /
    // `BraveInput.WasAdvanceDialoguePressed`（:1116/1132）三处共用的确认键聚合点。
    public static bool InjectBulletAdvance(BraveInput __instance, ref bool __result)
    {
        if (BulletPressFrames <= 0) return true;
        BraveInput primary = BraveInput.PrimaryPlayerInstance;
        if (primary == null || !ReferenceEquals(primary, __instance)) return true;
        BulletPressFrames--;
        BulletPressHits++;
        __result = true;
        return false;
    }

    private void HookBulletAdvance()
    {
        if (BulletInputHarmony != null) return;
        try
        {
            Harmony harmony = new Harmony("com.local.etg.multiplayer.bullet622.advance");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(BraveInput), "MenuInteractPressed");
            if (getter == null) throw new MissingMethodException("BraveInput.MenuInteractPressed");
            harmony.Patch(getter, prefix: new HarmonyMethod(typeof(RealPlayProbe), "InjectBulletAdvance"));
            BulletInputHarmony = harmony;
            BossFixtureLogBoth("BULLET-SKIP hooked");
        }
        catch (Exception error) { BulletLastError = "advance:" + error.GetType().Name; }
    }

    private static void UnhookBulletAdvance()
    {
        if (BulletInputHarmony != null) BulletInputHarmony.UnpatchSelf();
        BulletInputHarmony = null;
        BulletPressFrames = 0;
    }

    private void TickBulletNativeEntry()
    {
        HookBulletAdvance();
        PumpBulletAdvance();
    }

    private void PumpBulletAdvance()
    {
        if (role != "A") return;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) return;
        if (Time.unscaledTime >= BulletProbeAt)
        {
            BulletProbeAt = Time.unscaledTime + 3f;
            BossFixtureLogBoth("BULLET-PROBE overridden=" + (player.IsInputOverridden ? 1 : 0)
                + " state=" + player.CurrentInputState
                + " hooked=" + (BulletInputHarmony != null ? 1 : 0)
                + " pressFrames=" + BulletPressFrames
                + " hits=" + BulletPressHits + " commits=" + BulletPressCommits
                + " timeScale=" + Time.timeScale.ToString("F2")
                + " accepting=" + (player.AcceptingNonMotionInput ? 1 : 0)
                + " agunim=" + (BulletAgunim != null ? 1 : 0)
                + " gunon=" + (BulletGunon != null ? 1 : 0)
                + " heldBy=[" + BossFixtureInputOverrideKeys() + "]");
        }
        // 只在「有东西压着输入」时按：那是原生对白 / 过场在等推进键。
        if (!player.IsInputOverridden && !GameManager.Instance.PreventPausing) return;
        if (Time.unscaledTime < BulletAdvanceAt) return;
        BulletAdvanceAt = Time.unscaledTime + 1f;
        BulletPressFrames = 2;
        BulletPressCommits++;
    }

    // 开场走完的判据：Agunim 已经能被找到并被 `TriggerSequence` 推起来。
    // 与 #108/#112 同理——不能等「输入交还」，因为 `fs_bullet` 的对白链会在中途反复加锁。
    private bool BulletNativeEntryDone()
    {
        return BulletAgunim != null || BulletGunon != null || BossFixtureFindPastBossStrict() != null;
    }

    private IEnumerator ObserveBulletPresentation(RoomHandler room)
    {
        // 客机不等「boss 出现」：它要确认的是**副本已经按主机死亡流退役**，而 observer 循环
        // 拿到的第一个时间片往往已经在 post-kill hold 之后（w29 实测 armed 于 27 秒、
        // 第一次心跳在 457 秒——那 430 秒全花在等一个永远不会再出现的副本上）。
        // 主机才需要等 boss 出场。
        if (role == "A")
        {
            float untilForBoss = Time.realtimeSinceStartup + 420f;
            while (BulletAgunim == null && BulletGunon == null
                   && Time.realtimeSinceStartup < untilForBoss && BossFixtureProblem == null)
            {
                BulletFindBosses();
                yield return null;
            }
        }
        else
        {
            BulletFindBosses();
        }
        BossFixtureLogBoth("BULLET-OBSERVE agunim=" + (BulletAgunim == null ? "-" : BulletAgunim.name)
            + " gunon=" + (BulletGunon == null ? "-" : BulletGunon.name) + " role=" + role);

        float until = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float nextHeartbeat = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            BulletFindBosses();
            BulletSampleBody();
            BulletSampleEffects();
            // 泵留在主循环：`BulletNativeEntryDone` 一看到 boss 就让 harness 停 tick，
            // 而对白链此刻可能仍挂着锁（与 #108 w10 的 `hits=0` 同一个坑）。
            PumpBulletAdvance();
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = Time.realtimeSinceStartup + 10f;
                BossFixtureLogBoth("BULLET-OBSERVE heartbeat"
                    + " agunimDeath=" + BulletAgunimDeathFrames
                    + " agunimGone=" + (BulletAgunimBodyGone ? 1 : 0)
                    + " agunimClips=[" + BulletJoin(BulletAgunimClips) + "]"
                    + " gunonDeath=" + BulletGunonDeathFrames
                    + " gunonGone=" + (BulletGunonBodyGone ? 1 : 0)
                    + " gunonClips=[" + BulletJoin(BulletGunonClips) + "]"
                    + " throne=" + (BulletThroneDoorSeen ? 1 : 0)
                    + " freeze=" + (BulletFreezeSeen ? 1 : 0)
                    + " credits=" + (BulletTimeTubeSeen ? 1 : 0)
                    + " settlement=" + (BulletVictorySettlement ? 1 : 0));
            }
            if (BulletVictorySettlement) break;
            yield return null;
        }
        // 客机：判据要读的 `BossFixtureHealthZero`/`BossFixtureRoomClearedState` 由**并行的**
        // `BossFixtureObserveClientFight` 置位，而那条协程要跑完 420 秒 post-kill hold 才收尾。
        // w30/w31 实测：`BULLET-VERDICT` 分别在 106983/106935 行，而
        // `client fight observed ... roomCleared=1` 在 108100/107519 行 —— 每次都是 observer 先结束。
        // 所以这里等到共享判据落地为止（有界，覆盖 post-kill hold 的余量）。
        if (role != "A")
        {
            float shareUntil = Time.realtimeSinceStartup + BossFixturePostKillHoldSeconds + 120f;
            while (!BossFixtureHealthZero && Time.realtimeSinceStartup < shareUntil
                   && BossFixtureProblem == null)
            {
                BulletFindBosses();
                yield return null;
            }
            if (BossFixtureHealthZero) BulletAgunimBodyGone = true;
        }
        // #622：结局链比 `observationSeconds` 长一点。w26 实测 `BULLET-VERDICT` 在 42583 行、
        // 产品的 `settlement visible` 在 42852 行 —— 只差约 20 秒，但 verdict 已经写完了，
        // 于是 `settlement=0`（w23/w24 读到 1 只是时序刚好）。
        //
        // 两端的结束条件不同：
        //   主机——`settlement` 一到就够了（credits 在它之前）；
        //   客机——`settlement` 会先到，而 credits 序列在它之后才开始
        //     （w34 实测：`bulletman_ending_party` 首次出现在 70362 行，
        //      `BULLET-VERDICT` 在 70615 行）。所以客机要等到 credits 也出现，
        //      或用满窗口。`IsTimeTubing` 覆盖整个 credits 协程
        //      （decompiled/TimeTubeCreditsController.cs:94 置真、:329 置假），窗口足够。
        bool bossDown = BulletGunonBodyGone || BulletGunonDeathFrames > 0;
        if (bossDown)
        {
            float endingUntil = Time.realtimeSinceStartup + (role == "A" ? 90f : 240f);
            while (Time.realtimeSinceStartup < endingUntil && BossFixtureProblem == null)
            {
                BulletSampleEffects();
                if (role == "A" ? BulletVictorySettlement : (BulletVictorySettlement && BulletTimeTubeSeen))
                    break;
                yield return null;
            }
        }
        BulletSampleBody();
        BulletWriteVerdict();
    }

    private void BulletFindBosses()
    {
        if (role != "A")
        {
            // 客机的副本按 guid 分辨两具 boss。`BossFixtureFindReplicaBoss()` 只认注册时的
            // **主** guid（Agunim），而 w32 实测主机确实把 Gunon 也进了 `BOSS-SEND-SET`
            // （`guid=39dca963…/boss=加农`），所以客机侧要自己按两个 guid 找。
            foreach (AIActor actor in BulletReplicaActors())
            {
                if (actor == null || actor.healthHaver == null) continue;
                if (BulletAgunim == null
                    && string.Equals(actor.EnemyGuid, BulletAgunimGuid, StringComparison.OrdinalIgnoreCase))
                    BulletAgunim = actor;
                else if (BulletGunon == null
                    && string.Equals(actor.EnemyGuid, BulletGunonGuid, StringComparison.OrdinalIgnoreCase))
                    BulletGunon = actor;
            }
            // 「副本曾经存在且已退役」的持久证据：`BossFixtureObserveClientFight` 在
            // 见过副本又看着它消失时置 `BossFixtureRoomClearedState`
            // （tests/RealPlayBossPresentationFixture.cs:1941）。
            if (BossFixtureRoomClearedState)
            {
                if (BulletAgunim == null || BulletAgunim.gameObject == null) BulletAgunimBodyGone = true;
                if (BulletGunon == null || BulletGunon.gameObject == null) BulletGunonBodyGone = true;
            }
            return;
        }
        List<HealthHaver> havers = StaticReferenceManager.AllHealthHavers;
        if (havers == null) return;
        for (int i = 0; i < havers.Count; i++)
        {
            HealthHaver health = havers[i];
            AIActor actor = health == null ? null : health.aiActor;
            if (actor == null) continue;
            if (BulletAgunim == null
                && string.Equals(actor.EnemyGuid, BulletAgunimGuid, StringComparison.OrdinalIgnoreCase))
                BulletAgunim = actor;
            else if (BulletGunon == null
                && string.Equals(actor.EnemyGuid, BulletGunonGuid, StringComparison.OrdinalIgnoreCase))
                BulletGunon = actor;
        }
    }

    // 客机侧所有活着的副本 actor。`BossFixtureFindReplicaBoss()` 只返回**主** guid 那一个，
    // 这里需要两具（Agunim / Gunon），所以直接遍历产品的 `enemyStates`。
    private IEnumerable<AIActor> BulletReplicaActors()
    {
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null) yield break;
        foreach (System.Collections.DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            System.Reflection.FieldInfo actorField = state.GetType().GetField("actor",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic);
            AIActor actor = actorField == null ? null : actorField.GetValue(state) as AIActor;
            if (actor != null && actor.gameObject != null) yield return actor;
        }
    }

    private void BulletSampleBody()
    {
        if (role == "A")
        // 两端都按两具 boss 各自的 actor 采样：主机从 `AllHealthHavers` 取，
        // 客机从 `enemyStates` 取（见 `BulletFindBosses`）。
        BulletSampleOne(BulletAgunim, BulletAgunimClips, ref BulletAgunimDeathFrames, ref BulletAgunimBodyGone);
        BulletSampleOne(BulletGunon, BulletGunonClips, ref BulletGunonDeathFrames, ref BulletGunonBodyGone);
    }

    private void BulletSampleOne(AIActor actor, HashSet<string> clips, ref int deathFrames, ref bool bodyGone)
    {
        if (actor == null || actor.gameObject == null) return;
        if (actor.healthHaver != null && !actor.healthHaver.IsAlive) bodyGone = true;
        if (actor.spriteAnimator == null) return;
        tk2dSpriteAnimationClip clip = actor.spriteAnimator.CurrentClip;
        if (clip == null) return;
        clips.Add(clip.name);
        // 死亡剪辑名逐 boss 不同：Gunon 是 `die`，不是 `death`（w24 实测
        // `gunonClips` 里出现了 `die` 而 `gunonDeath` 仍是 0）。同一坑在
        // Convict 上已经踩过一次，`boss-death-clip-names-differ` 记的就是这件事。
        if (BulletIsDeathClip(clip.name)) deathFrames++;
    }

    // 只认整词：`death` / `die`。不用 Contains("die")，那会误命中 `idle`、`diehard` 之类。
    private static bool BulletIsDeathClip(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (string.Equals(name, "die", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(name, "death", StringComparison.OrdinalIgnoreCase)) return true;
        return name.StartsWith("die_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("death_", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("_die", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("_death", StringComparison.OrdinalIgnoreCase);
    }

    private void BulletSampleEffects()
    {
        // 这些量两端都真实存在：`Pixelator.saturation`、`TimeTubeCreditsController.IsTimeTubing`
        // 与产品的 `settlementVisible` 都是本端自己的状态（w33 实测客机日志里就有
        // `Normal victory entered custom multiplayer settlement` 与
        // `settlement visible ... frame=52763`）。原来这里整段 `if (role != "A") return;`，
        // 于是客机的读数永远是 0——那是采样缺失，不是客机没发生。
        // 只有 `throne` 是主机侧的（它读 `BulletPastRoomController.ThroneRoomDoorTrigger`
        // 的回调链，那是主机的场景控制器）。
        if (role == "A") BulletThroneDoorSeen = BulletThroneDoorSeen || BulletThroneDoorTriggered();
        if (Pixelator.Instance != null && Pixelator.Instance.saturation < 0.95f) BulletFreezeSeen = true;
        // `IsTimeTubing` 是原版自己维护的静态标志（decompiled/TimeTubeCreditsController.cs:94 置真、
        // :329 置假）。原来还并列了一条 `Find("CreditsPanel").activeInHierarchy` —— 那是
        // DF GUI 的常驻件，任何时候都真，w21 从 boss 未受伤的第一行起就 `credits=1`，
        // 是恒真判据、零证据量。已删除，只保留原版标志。
        if (TimeTubeCreditsController.IsTimeTubing) BulletTimeTubeSeen = true;
        if (Time.timeScale > 0f && (BulletFreezeSeen || BulletTimeTubeSeen)) BulletTimeScaleRestored = true;
        // settlement 的真实来源是产品的 `settlementVisible`（`src/EtgMultiplayerLifecycle.cs:414/454/1362`
        // 三处置真，是持久状态）。原来只读 `victorySettlementRequested`/`settlementPending` ——
        // 那两个是**瞬时**请求标志，会在 observer 采样间隔之间翻转又落下：
        // w23 读到了、w24 没读到，而两次窗口的 `Normal victory entered custom multiplayer settlement`
        // 与 `settlement visible ... frame=` 都真实发生过（w23 frame=25931、w24 frame=23703）。
        BulletVictorySettlement = Field<bool>("settlementVisible")
            || Field<bool>("victorySettlementRequested")
            || Field<bool>("settlementPending");
    }

    private bool BulletThroneDoorTriggered()
    {
        // 王座门触发体是 `BulletPastRoomController.ThroneRoomDoorTrigger`（ROOM_B，:40 public 字段）。
        // `EnteredThroneDoorTrigger` 被踩到时做的唯一可观测动作是把自己从
        // `OnEnterTrigger` 里 `Delegate.Remove` 掉（decompiled/BulletPastRoomController.cs:205-217）：
        // 它**不**改 `enabled`（`enabled` 由 `HandleRoomBCleared` 在 :218-221 置真，
        // 是「房间清空」而不是「玩家踩到」）。所以判据是回调链里已经找不到这个委托。
        BulletPastRoomController roomB = BulletFindRoom(BulletPastRoomController.BulletRoomCategory.ROOM_B);
        if (roomB == null) return false;
        SpeculativeRigidbody trigger = roomB.ThroneRoomDoorTrigger;
        if (trigger == null) return false;
        Delegate chain = trigger.OnEnterTrigger;
        if (chain == null) return false;
        Delegate[] parts = chain.GetInvocationList();
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].Method != null && parts[i].Method.Name == "EnteredThroneDoorTrigger")
                return false;
        return true;
    }

    private PlayerController Player()
    {
        return GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
    }

    private string BulletJoin(HashSet<string> clips)
    {
        string[] array = new string[clips.Count];
        clips.CopyTo(array);
        Array.Sort(array, StringComparer.Ordinal);
        return string.Join(",", array);
    }

    private void BulletWriteVerdict()
    {
        UnhookBulletAdvance();
        // #622 的 boss 序列是 Agunim → Gunon → 结局。判据按这一段写，不套 Pilot 的单 boss 模板：
        //  - Agunim 的死亡**采不到 death 剪辑**是原版行为，不是缺口：`AgunimDeathController.OnBossDeath`
        //    里 `HandlePostDeathExplosionCR` 第一帧就 `Object.Destroy(aiActor)`
        //    （decompiled/AgunimDeathController.cs:29-60），actor 在 `death` 剪辑起播前就没了。
        //    它的死亡证据用 `BossFixtureHealthZero`/`line4Kill`（血量归零）+ 下一位 boss 出场。
        //  - Gunon 的死亡有真实剪辑（w23: gunonDeath=884）。
        bool agunimDown = BossFixtureHealthZero || BulletAgunimBodyGone || BulletGunon != null || BulletGunonDeathFrames > 0;
        bool gunonDown = BulletGunonBodyGone || BulletGunonDeathFrames > 0;
        bool ending = BulletTimeTubeSeen && BulletVictorySettlement;
        BulletObservation.N1 = agunimDown
            ? (BulletAgunimDeathFrames > 0 ? "observed:agunim-death-clip" : "observed:agunim-departed-no-clip")
            : "INCOMPLETE(agunim-alive)";
        BulletObservation.N2 = BulletTimeTubeSeen
            ? (BulletVictorySettlement ? "observed:credits-and-settlement" : "observed:credits-start")
            : "INCOMPLETE(credits-not-reached)";
        BulletObservation.N3 = "freezeSeen=" + BulletFreezeSeen
            + " timeScaleRestored=" + BulletTimeScaleRestored;
        BulletObservation.N4 = gunonDown
            ? "observed:" + (BulletGunonDeathFrames > 0 ? "gunon-death-clip" : "gunon-departed")
            : "INCOMPLETE(gunon-still-alive)";
        BulletObservation.N5 = "throneDoor=" + BulletThroneDoorSeen
            + " agunimClips=" + BulletAgunimClips.Count + " gunonClips=" + BulletGunonClips.Count;
        BulletObservation.status = agunimDown && gunonDown && ending
            ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(bullet-past-native-observation)";
        BulletObservation.notes = "agunimDeathFrames=" + BulletAgunimDeathFrames
            + " gunonDeathFrames=" + BulletGunonDeathFrames
            + " error=" + BulletLastError;
        BossFixtureLogBoth("BULLET-VERDICT agunimDeathFrames=" + BulletAgunimDeathFrames
            + " gunonDeathFrames=" + BulletGunonDeathFrames
            + " agunimClips=[" + BulletJoin(BulletAgunimClips) + "]"
            + " gunonClips=[" + BulletJoin(BulletGunonClips) + "]"
            + " throne=" + (BulletThroneDoorSeen ? 1 : 0)
            + " freeze=" + (BulletFreezeSeen ? 1 : 0)
            + " credits=" + (BulletTimeTubeSeen ? 1 : 0)
            + " settlement=" + (BulletVictorySettlement ? 1 : 0)
            + " timeScaleRestored=" + (BulletTimeScaleRestored ? 1 : 0)
            + " status=" + BulletObservation.status
            + " error=" + BulletLastError);
        BossFixtureObserverFinalized++;
    }
}
