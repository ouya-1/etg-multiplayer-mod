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
// boss 序列：Agunim 先（guid 1ffc5cf8…），死亡后 Gunon（d60cb515…）。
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

    private const string BulletAgunimGuid = "1ffc5cf829894f0dbb7f7c0ec9785af7";
    private const string BulletGunonGuid = "d60cb515fd584a789f37642c28f0c8d5";

    private string BulletLastError = "-";
    private AIActor BulletAgunim;
    private AIActor BulletGunon;
    private AIActor BulletReplica;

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
            bossGuids = new[] { BulletAgunimGuid, BulletGunonGuid },
            routeKind = "past-scene", scene = "fs_bullet", expectedRoom = "fs_bullet",
            observationSeconds = BulletObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveBulletPresentation(room); },
        BulletObservation,
        null,
        null,
        delegate(RealPlayProbe probe) { probe.TickBulletNativeEntry(); },
        delegate(RealPlayProbe probe) { return probe.BulletNativeEntryDone(); });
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
        float untilForBoss = Time.realtimeSinceStartup + 420f;
        while (BulletAgunim == null && BulletGunon == null
               && Time.realtimeSinceStartup < untilForBoss && BossFixtureProblem == null)
        {
            BulletFindBosses();
            yield return null;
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
        BulletSampleBody();
        BulletWriteVerdict();
    }

    private void BulletFindBosses()
    {
        if (role != "A")
        {
            if (BulletReplica != null && BulletReplica.gameObject != null) return;
            BulletReplica = BossFixtureFindReplicaBoss();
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

    private void BulletSampleBody()
    {
        if (role == "A")
        {
            BulletSampleOne(BulletAgunim, BulletAgunimClips, ref BulletAgunimDeathFrames, ref BulletAgunimBodyGone);
            BulletSampleOne(BulletGunon, BulletGunonClips, ref BulletGunonDeathFrames, ref BulletGunonBodyGone);
        }
        else BulletSampleOne(BulletReplica, BulletAgunimClips, ref BulletAgunimDeathFrames, ref BulletAgunimBodyGone);
    }

    private void BulletSampleOne(AIActor actor, HashSet<string> clips, ref int deathFrames, ref bool bodyGone)
    {
        if (actor == null || actor.gameObject == null) return;
        if (actor.healthHaver != null && !actor.healthHaver.IsAlive) bodyGone = true;
        if (actor.spriteAnimator == null) return;
        tk2dSpriteAnimationClip clip = actor.spriteAnimator.CurrentClip;
        if (clip == null) return;
        clips.Add(clip.name);
        if (clip.name.IndexOf("death", StringComparison.OrdinalIgnoreCase) >= 0) deathFrames++;
    }

    private void BulletSampleEffects()
    {
        if (role != "A") return;
        if (GameManager.Instance != null && GameManager.Instance.MainCameraController != null
            && GameManager.Instance.MainCameraController.ManualControl
            && Player() != null
            && Vector2.Distance(GameManager.Instance.MainCameraController.OverridePosition.XY(),
                Player().CenterPosition) < 2f) BulletThroneDoorSeen = true;
        if (Pixelator.Instance != null && Pixelator.Instance.saturation < 0.95f) BulletFreezeSeen = true;
        if (TimeTubeCreditsController.IsTimeTubing) BulletTimeTubeSeen = true;
        if (GameUIRoot.Instance != null && GameUIRoot.Instance.Manager != null)
        {
            Transform credits = GameUIRoot.Instance.Manager.transform.Find("CreditsPanel");
            if (credits != null && credits.gameObject.activeInHierarchy) BulletTimeTubeSeen = true;
        }
        if (Time.timeScale > 0f && (BulletFreezeSeen || BulletTimeTubeSeen)) BulletTimeScaleRestored = true;
        // settlement 只有「产品自己请求了结算」这一个真实来源；读插件字段，不从画面猜。
        BulletVictorySettlement = Field<bool>("victorySettlementRequested")
            || Field<bool>("settlementPending");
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
        BossFixtureLogBoth("BULLET-VERDICT agunimDeathFrames=" + BulletAgunimDeathFrames
            + " gunonDeathFrames=" + BulletGunonDeathFrames
            + " agunimClips=[" + BulletJoin(BulletAgunimClips) + "]"
            + " gunonClips=[" + BulletJoin(BulletGunonClips) + "]"
            + " throne=" + (BulletThroneDoorSeen ? 1 : 0)
            + " freeze=" + (BulletFreezeSeen ? 1 : 0)
            + " credits=" + (BulletTimeTubeSeen ? 1 : 0)
            + " settlement=" + (BulletVictorySettlement ? 1 : 0)
            + " timeScaleRestored=" + (BulletTimeScaleRestored ? 1 : 0)
            + " error=" + BulletLastError);
    }
}
