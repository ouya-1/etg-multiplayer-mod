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
using System.Reflection;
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
    // #620：`MarineReplica` 只存当前引用，本体被 `enemyStates` 移除后就永久丢失，
    // verdict 时读到 `replicaFound=0`——那是取样时刻问题，不是「客机没收到过」。
    // 这个持久标记回答的是「本次窗口里客机到底有没有过 boss 本体」。
    private bool MarineReplicaEverSeen;
    // #620：客机 boss 副本的贴片轨迹（见 `MarineSampleClip`）。boss 副本不走 animator，
    // 所以 `CurrentClip` 恒 null；改记 spriteId 变化次数，用来判定副本有没有在动。
    private int MarineReplicaSpriteId = -1;
    private int MarineReplicaSpriteChanges;
    // #620：客机 boss 副本进入死亡剪辑的采样次数。与主机的 `deathFrames` 不同口径——
    // 主机数的是 animator 帧，这里数的是「权威 clipIndex 指向死亡剪辑」的采样次数。
    private int MarineReplicaDeathClips;

    // N1 body / N4 death：这具 boss 的死亡走 `BossFinalMarineDeathController`，
    // 与 Pilot 一样可能没有 `die` 剪辑，所以「活着/不活着」单独记，不依赖剪辑名。
    private readonly HashSet<string> MarineClips = new HashSet<string>();
    private int MarineDeathClipFrames;
    private bool MarineBodyGone;

    // N2 传送门 / 实验室演员 / 收尾。主机读本地控制器字段；客机读 PAST-SCENE 通道的 view
    // （见 `MarineSamplePastSceneChannel` 的注释），两套读数落在同一组具名量上。
    private bool MarinePortalSeen;
    private int MarineActorsAliveMax;
    private bool MarineActorsHidden;
    private bool MarineVictoryTalkSeen;
    private bool MarineVictoryDialogueSeen;
    private int MarineChannelViews;
    private string MarineChannelSources = "";
    private int MarineFogCount;
    private float MarineFogRadiusMin = -1f;
    private float MarineFogRadiusMax = -1f;
    // `saturation < 0.95` 读的是开场淡入，不是结局冻结：`PastLabMarineController.Start()`
    // 一进场景就调 `Pixelator.Instance.TriggerPastFadeIn()`（`decompiled/PastLabMarineController.cs:99`），
    // `HandlePastFadeIn` 先把 `saturation` 压到 0、再花 3 秒拉回 1（`decompiled/Pixelator.cs:2553-2569`）。
    // m6 实测两端 flag 的时间戳就等于「native Past scene ready」，比 boss 死亡早 243 秒。
    // 结局冻结的真实判据是时标：`HandleBossKilled()` 在 `Pixelator.FreezeFrame()` 之后
    // `BraveTime.RegisterTimeScaleMultiplier(0f, …)`（`:288-296`），`Time.timeScale` 只在那一段为 0。
    // 所以这里改成读「时间缩放在 credits 之前是否为 0」，并保留 `saturation` 只当淡入诊断。
    private bool MarineFreezeSeen;
    private bool MarineFadeInSeen;
    private int MarineFreezeZeroSamples;
    private int MarineFreezeShadeSamples;
    private bool MarineTimeTubeSeen;
    // #620：credits / 胜利页各只截一次，拍完置回 false。
    private bool MarineCreditsShot;
    private bool MarineSettlementShot;
    private bool MarineBodyShot;
    private bool MarineTimeScaleRestored;
    private bool MarineVictorySettlement;

    // 逐对象判据（#620 第 3 项复核指出的缺口）：四具演员各自的身体 renderer、传送门本体、
    // 雾的逐帧取值序列、对白原文、结局四个边界的先后。
    private readonly bool[] MarineActorBody = new bool[4];
    private readonly bool[] MarineActorRetired = new bool[4];
    private int MarineActorsAllSeen;
    private int MarineActorsRetiredAfterDeath;
    private bool MarinePortalBodyDrawn;
    private float MarinePortalLocalTime = -1f;
    private readonly List<string> MarineFogSteps = new List<string>();
    private string MarineFogLast = "";
    private readonly List<string> MarineDialogueSeen = new List<string>();
    private float MarineFreezeAt = -1f, MarineCreditsAt = -1f, MarineSettlementAt = -1f, MarineRestoreAt = -1f;
    private float MarineDeathAt = -1f;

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
            // #620：这具 Past boss 有 1150 血，共享的 180 秒枪火预算在 m22 里停在 168/1150 就超时
            // （`UNOBSERVED(stage-timeout:kill)`，不是产品问题）。给本票一个够用的击杀预算。
            killBudgetSeconds = 420f,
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
                    + " fogN=" + MarineFogCount
                    + " fogRadius=" + MarineFogRadiusMin.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + ".." + MarineFogRadiusMax.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " actorsMax=" + MarineActorsAliveMax
                    + " actorsHidden=" + (MarineActorsHidden ? 1 : 0)
                    + " victoryTalk=" + (MarineVictoryTalk() ? 1 : 0)
                    + " views=" + MarineChannelViews
                    + " freeze=" + (MarineFreezeSeen ? 1 : 0)
                    + " freezeZero=" + MarineFreezeZeroSamples
                    + " freezeShade=" + MarineFreezeShadeSamples
                    + " fadeIn=" + (MarineFadeInSeen ? 1 : 0)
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
            if (MarineReplica != null && MarineReplica.gameObject != null) { MarineReplicaEverSeen = true; return; }
            // #620：曾经找到过、现在却取不到了——客机侧的副本是被移出 `enemyStates` 而消失的，
            // 那份 `AIActor` 引用会变成 Unity 假 null，`MarineSampleBody` 开头的 `actor == null`
            // 直接 return，于是 `MarineDeathAt` 永远停在 −1。这里补记「见过之后消失了」。
            if (MarineReplicaEverSeen && MarineDeathAt < 0f)
                MarineDeathAt = Time.realtimeSinceStartup;
            AIActor found = BossFixtureFindReplicaBoss();
            if (found != null)
            {
                MarineReplica = found;
                MarineReplicaEverSeen = true;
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

    // 胜利对白这张子项的载体两端不同：主机是 `VictoryTalkDoer` 这个 GameObject 被
    // `HandleBossKilled()` 激活（`:274`）；客机不跑那条协程，对白由 PAST-SCENE 的
    // `Dialogue` 帧经 `ApplyPastSceneDialogue` 写进 `pastSceneShownTexts`（`:1304-1327`）。
    // 所以判据按端取各自的承载物，不是给客机放水——客机上 `VictoryTalkDoer` 永远不会亮。
    private bool MarineVictoryTalk()
    {
        return role == "A" ? MarineVictoryTalkSeen : MarineVictoryDialogueSeen;
    }

    private void MarineSampleBody()
    {
        AIActor actor = role == "A" ? MarineBoss : MarineReplica;
        if (actor == null || actor.gameObject == null) return;
        if (actor.healthHaver != null && !actor.healthHaver.IsAlive)
        {
            MarineBodyGone = true;
            if (MarineDeathAt < 0f) MarineDeathAt = Time.realtimeSinceStartup;
        }
        if (actor.spriteAnimator == null) return;
        tk2dSpriteAnimationClip clip = actor.spriteAnimator.CurrentClip;
        if (clip == null)
        {
            // #620：客机 boss 副本**刻意**不走本地 animator——`EtgMultiplayerMod.cs:4622-4629`
            // 里 `bossPresentation` 那条分支直接把主机下发的 `frame.spriteId` 用
            // `spr.SetSprite` 贴上去。所以副本的 `CurrentClip` 恒为 null，
            // 拿它当判据永远读不到死亡剪辑（m13 实测客机 `clips=[]` 就是这个原因）。
            // 改读贴片 id 的变化轨迹：`MarineDeathClipFrames` 只统计动画帧，
            // 这里改记「sprite 变了几次」，作为「客机 boss 有没有在动」的可判定量。
            if (role != "A" && actor.sprite != null)
            {
                int id = actor.sprite.spriteId;
                if (MarineReplicaSpriteId != id)
                {
                    if (MarineReplicaSpriteId >= 0) MarineReplicaSpriteChanges++;
                    MarineReplicaSpriteId = id;
                }
            }
            // #620：这里才是「客机播的是不是死亡剪辑」的判据——每帧读产品权威状态
            // `EnemyState.clipIndex`（副本自身，见 `MarineReplicaActors`），用副本动画库翻译成名字。
            if (role != "A" && MarineReplica != null)
            {
                string authorityClip = MarineReplicaClipName(MarineReplica);
                if (authorityClip != null && MarineIsDeathClip(authorityClip)) MarineReplicaDeathClips++;
            }
            return;
        }
        MarineClips.Add(clip.name);
        // 死亡剪辑名逐 boss 不同（Gunon 是 `die`、Convict 是 `die`，也有 `death`），
        // 所以整词匹配两种写法，不用 `Contains("die")` 免得误命中 `idle`。
        if (MarineIsDeathClip(clip.name)) MarineDeathClipFrames++;
    }

    // #620：`BossFixtureReplicaBosses` 要求 `healthHaver.IsBoss`，而客机副本未必带着这个标记，
    // 于是它报 `none` 却同时有 `bossRx acc=5722`。这里不过滤 IsBoss，把表里每个有 actor 的
    // 条目都列出来（含 guid / alive / IsBoss），用来判定「副本到底在不在」。
    // #620：从产品权威状态 `EnemyState.clipIndex` 反查这一具当前该播的剪辑名。
    // boss 副本不走 animator，`animator.CurrentClip` 恒 null，所以只能用这条路。
    private string MarineReplicaClipName(AIActor actor)
    {
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null) return null;
        foreach (System.Collections.DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            System.Reflection.FieldInfo actorField = state.GetType().GetField("actor",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (!ReferenceEquals(actorField == null ? null : actorField.GetValue(state), actor)) continue;
            System.Reflection.FieldInfo clipField = state.GetType().GetField("clipIndex",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (clipField == null) return null;
            int index = (byte)clipField.GetValue(state);
            tk2dSpriteAnimator anim = actor.spriteAnimator;
            if (anim == null || anim.Library == null || anim.Library.clips == null
                || index < 0 || index >= anim.Library.clips.Length || anim.Library.clips[index] == null) return null;
            return anim.Library.clips[index].name;
        }
        return null;
    }

    private string MarineReplicaActors()
    {
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null) return "no-table";
        string text = "";
        foreach (System.Collections.DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            System.Reflection.FieldInfo actorField = state.GetType().GetField("actor",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            AIActor actor = actorField == null ? null : actorField.GetValue(state) as AIActor;
            if (actor == null) continue;
            if (text.Length > 0) text += ";";
            // #620：boss 副本不走 animator（`CurrentClip` 恒 null），所以「客机在播哪个剪辑」
            // 只能从产品自己的权威状态 `EnemyState.clipIndex` 反查。用副本的
            // `tk2dSpriteAnimator.Library.clips[]` 翻译成名字（Library 与 enabled 无关，可读）。
            System.Reflection.FieldInfo clipField = state.GetType().GetField("clipIndex",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            int clipIndex = clipField == null ? -1 : (byte)clipField.GetValue(state);
            string clipName = "-";
            tk2dSpriteAnimator anim = actor.spriteAnimator;
            if (anim != null && anim.Library != null && anim.Library.clips != null
                && clipIndex >= 0 && clipIndex < anim.Library.clips.Length
                && anim.Library.clips[clipIndex] != null)
            {
                clipName = anim.Library.clips[clipIndex].name;
                // 计数只在 `MarineSampleClip` 每帧做，这里只取值，避免双计。
            }
            text += "id=" + entry.Key + " guid=" + actor.EnemyGuid
                + " clipIdx=" + clipIndex + " clip=" + clipName
                + " boss=" + (actor.healthHaver != null && actor.healthHaver.IsBoss ? 1 : 0)
                + " alive=" + (actor.healthHaver != null && actor.healthHaver.IsAlive ? 1 : 0)
                + " gone=" + (actor.IsGone ? 1 : 0);
        }
        return text.Length == 0 ? "none" : text;
    }

    // #620 m16 结论：客机走 PAST-SCENE 通道建出来的视图是独立的 `EtgmPastScene_<id>` GameObject，
    // **不在** `enemyStates` / `bossChildren` / `enemyVfxDying` 里，所以 `enemy-visuals/*.json`
    // 看不到它们——那张表只能回答「本地副本是否被关停」。通道到底送出了什么、客机建成了什么样，
    // 只能直接读插件的 `pastSceneViews`。这里用产品自己的 `Describe()`（一行读完 on/材质槽/
    // 几何/包围盒/layer/排序/shader/emissive/贴图尺寸/位置），不另造一套读数。
    private const int MarineViewDescribed = 6;
    private int MarineViewsMax;
    // #620：m20 实测 bodyRx=94、bodyBlocked=0、bodyEnds=4——帧全到、没被 End 表挡，
    // 4 个 body 视图建出来后又被 4 个 End 正常 Dispose。所以「verdict 时刻查表」必然为空，
    // 那是量具取样太晚。这里改成每帧记录 body/ 视图的峰值条数与首次建成时刻。
    private int MarineBodyViewsPeak;
    private string MarineBodyViewFirst;

    private int MarineViewCount()
    {
        System.Collections.IDictionary views = Field<System.Collections.IDictionary>("pastSceneViews");
        return views == null ? -1 : views.Count;
    }

    private int MarineBodyViewCount()
    {
        System.Collections.IDictionary views = Field<System.Collections.IDictionary>("pastSceneViews");
        if (views == null) return -1;
        int count = 0;
        foreach (System.Collections.DictionaryEntry entry in views)
        {
            object visual = entry.Value;
            if (visual == null) continue;
            System.Reflection.FieldInfo source = visual.GetType().GetField("Source",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            string name = source == null ? null : source.GetValue(visual) as string;
            if (name != null && name.StartsWith("body/", StringComparison.Ordinal)) count++;
        }
        return count;
    }

    private string MarineViewDump(string prefix)
    {
        System.Collections.IDictionary views = Field<System.Collections.IDictionary>("pastSceneViews");
        if (views == null) return "no-table";
        System.Collections.Generic.List<string> body = new System.Collections.Generic.List<string>();
        foreach (System.Collections.DictionaryEntry entry in views)
        {
            object visual = entry.Value;
            if (visual == null) continue;
            System.Reflection.MethodInfo describe = visual.GetType().GetMethod("Describe",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            string text = describe == null ? "no-describe" : describe.Invoke(visual, null) as string;
            if (text != null && text.StartsWith(prefix, StringComparison.Ordinal)) body.Add(entry.Key + ":" + text);
        }
        return body.Count == 0 ? "none(" + prefix + ")" : string.Join(" || ", body.ToArray());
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
        // 场景控制器（传送门、四具实验室演员、胜利对白）。m3 诊断证明**客机上也有同一套**：
        //   A  found=1 name=EndingRoom_Soldier(Clone) active=1 portal=1 actors=4 victoryTalk=1
        //   B  found=1 name=EndingRoom_Soldier(Clone) active=1 portal=1 actors=4 victoryTalk=1
        // 但「有对象」不等于「这些对象在演」。产品的分工是：客机**不跑**本地导演
        // （`RegisterPastSceneController` 在客机上 `StopAllCoroutines()` 并禁用全部 `TalkDoerLite`，
        // `src/EtgMultiplayerPastScene.cs:276-284`；`PastSceneClientDirectorPrefix` 只在
        // `pastSceneApplyingControl` 为真时放行 `Update`/`OnBossKilled`，`:222-226`），
        // 客机看到的传送门/演员/对白全部由 PAST-SCENE 通道的 view 与 Dialogue 帧呈现。
        // 所以两端读**各自真正承载表现的那个对象**：主机读控制器字段，客机读通道。
        // 这不是为客机放宽判据——`OnBossKilled` 在客机上本来就不该执行，
        // 拿它的效果去要求客机等于要求一个产品明确不做的事。
        MarineProbeController(role);
        if (role == "A") MarineSampleHostController(); else MarineSampleChannel();
        MarineSampleFog();
        MarineSampleDialogue();
        if (Pixelator.Instance != null && Pixelator.Instance.saturation < 0.95f) MarineFadeInSeen = true;
        // 冻结帧只在「boss 已倒下、credits 未开始」这一段里判，开场淡入因此被排除。
        // 两个见证分开记，因为两端承载方式不同：
        //   · `timeScale==0` 只有主机有（`HandleBossKilled()` :289 的 0 倍时标，客机不跑那条协程）；
        //   · `saturation<0.95` 两端都有——主机的 `SetFreezeFramePower` 直接写自己的 Pixelator，
        //     客机则由 PAST-SCENE 的 View 帧带回同一个值（`src/EtgMultiplayerPastScene.cs:1257`
        //     把 `frame.Values[20]` 写进 `pixelator.saturation`）。
        if (MarineBodyGone && !MarineTimeTubeSeen)
        {
            if (Time.timeScale <= 0f) { MarineFreezeZeroSamples++; MarineFreezeSeen = true; }
            if (Pixelator.Instance != null && Pixelator.Instance.saturation < 0.95f)
            {
                MarineFreezeShadeSamples++;
                MarineFreezeSeen = true;
            }
            if (MarineFreezeAt < 0f && MarineFreezeSeen) MarineFreezeAt = Time.realtimeSinceStartup;
        }
        // `IsTimeTubing` 是原版自己维护的静态标志（decompiled/TimeTubeCreditsController.cs:94 置真、
        // :329 置假）。不再并列 `CreditsPanel.activeInHierarchy`——那是 DF GUI 常驻件，
        // 恒真，w21（#622）已实测它是零证据量的假读数。
        if (TimeTubeCreditsController.IsTimeTubing)
        {
            if (!MarineTimeTubeSeen) MarineCreditsShot = true;
            MarineTimeTubeSeen = true;
            if (MarineCreditsAt < 0f) MarineCreditsAt = Time.realtimeSinceStartup;
        }
        // 恢复：冻结确实发生过之后，时标回到正数。
        if (MarineFreezeSeen && Time.timeScale > 0f && MarineRestoreAt < 0f)
        {
            MarineTimeScaleRestored = true;
            MarineRestoreAt = Time.realtimeSinceStartup;
        }
        // 读产品的持久字段 `settlementVisible`（`src/EtgMultiplayerLifecycle.cs:414/454/1362`）；
        // `victorySettlementRequested`/`settlementPending` 是瞬时请求标志，会在采样间隔之间
        // 翻转又落下（#622 的 w23 读到、w24 没读到，而两次结算都真实发生过），只作补充。
        MarineVictorySettlement = Field<bool>("settlementVisible")
            || Field<bool>("victorySettlementRequested")
            || Field<bool>("settlementPending");
        if (MarineVictorySettlement && MarineSettlementAt < 0f)
        {
            MarineSettlementAt = Time.realtimeSinceStartup;
            MarineSettlementShot = true;
        }
        // #620：票面第 3 项点名的「时间管隧道像素」与「胜利页原生背景」此前从没被任何窗口拍过——
        // 夹具只在 intro-start / intro-end / combat / death / done 五个固定相位截图，
        // 而这两个对象活在这五相位之外。这里各补一次一次性截图，写盘后立刻置回 false。
        if (MarineCreditsShot)
        {
            MarineCreditsShot = false;
            MarineCaptureOnce("credits");
        }
        if (MarineSettlementShot)
        {
            MarineSettlementShot = false;
            MarineCaptureOnce("victory-page");
        }
        // #620：与 `body/` 视图存在同帧的那一张。只在第一次看到视图时置位，写盘后立刻落下。
        if (MarineBodyShot)
        {
            MarineBodyShot = false;
            MarineCaptureOnce("body-view");
        }
        // #620：客机侧通道视图的实时规模。`Describe()` 每帧对全部视图调用太重，
        // 所以只记计数；内容在死亡那一刻与 verdict 各抓一次。
        if (role != "A")
        {
            int views = MarineViewCount();
            if (views > MarineViewsMax) MarineViewsMax = views;
            // #620：body/ 视图在身体被杀后会立刻被 End 帧 Dispose，verdict 时刻查表必为空。
            // 每帧数一次峰值，并在第一次看到时记下当时的 Describe()。
            int bodyViews = MarineBodyViewCount();
            if (bodyViews > MarineBodyViewsPeak) MarineBodyViewsPeak = bodyViews;
            if (MarineBodyViewFirst == null && bodyViews > 0)
            {
                MarineBodyViewFirst = Time.realtimeSinceStartup.ToString("0.00",
                    System.Globalization.CultureInfo.InvariantCulture) + "@" + bodyViews + ":" + MarineViewDump("body/");
                // #620 第 3 项最后一块缺证是「客机画面上到底画出了什么」。此前所有量具只读数据结构，
                // 这一刻是唯一能同时拿到「body/ 视图在表里」和「同一帧像素」的时机——End 帧之后视图就没了。
                MarineBodyShot = true;
            }
        }
    }

    // 一次性相位截图。`BossFixtureSamplePhase` 会额外采 JSON 行摘要，这里只需要像素，
    // 所以直接走 `CaptureProbeScreenshot`（它自己就落 enemy-visuals/projectile-visuals 的 json）。
    private void MarineCaptureOnce(string phase)
    {
        try
        {
            string directory = System.IO.Path.Combine(output, "screenshots");
            System.IO.Directory.CreateDirectory(directory);
            CaptureProbeScreenshot(System.IO.Path.Combine(directory, phase + ".png"));
        }
        catch (Exception error) { Log("MARINE-CAPTURE " + phase + " failed: " + error.Message); }
    }

    private void MarineSampleHostController()
    {
        PastLabMarineController controller = MarineFindController();
        if (controller == null) return;
        // 传送门：`Engage()` 在 :74 把它 `SetActive(true)`，随后 `HandlePortal()`（`:78-88`）
        // 播 5 秒后 `PlayAndDisableObject("portal_out")`。它是**开场**效果，不是收尾，
        // 所以不按死亡门限。m4 实测这是真实翻转：`MARINE-CONTROLLER` 在玩家走到触发线前
        // 读到 `portalActive=0`，`Engage()` 之后变为 1。
        //
        // 不读 `TerrorPortal.localScale.x`：`HandlePortal()` 只改材质 `_LocalTime`、
        // 不动缩放，那个读数任何时刻都是 1.0（m1–m4 四窗实测如此），零证据量。
        if (controller.TerrorPortal != null && controller.TerrorPortal.gameObject.activeInHierarchy)
        {
            MarinePortalSeen = true;
            // 「激活」不等于「在画」：`HandlePortal()` 真正推进的是材质的 `_LocalTime`，
            // 并在 `PlayAndDisableObject("portal_out")` 时关掉。两个都读才是本体证据。
            tk2dBaseSprite portalSprite = controller.TerrorPortal.Sprite as tk2dBaseSprite;
            if (portalSprite != null && portalSprite.renderer != null && portalSprite.renderer.enabled)
                MarinePortalBodyDrawn = true;
            if (portalSprite != null && portalSprite.renderer != null && portalSprite.renderer.material != null)
            {
                Vector4 localTime = portalSprite.renderer.material.GetVector("_LocalTime");
                if (localTime.y > MarinePortalLocalTime) MarinePortalLocalTime = localTime.y;
            }
        }
        // 四具演员逐个读**自己的**身体 renderer，不按名字计数、不数子物体。
        MarineSampleActorBody(0, controller.LeftRedMarine);
        MarineSampleActorBody(1, controller.LeftGreenMarine);
        MarineSampleActorBody(2, controller.RightRedMarine);
        MarineSampleActorBody(3, controller.RightGreenMarine);
        int alive = 0;
        for (int i = 0; i < MarineActorBody.Length; i++) if (MarineActorBody[i]) alive++;
        if (alive > MarineActorsAliveMax) MarineActorsAliveMax = alive;
        if (MarineActorsAliveMax > 0 && alive == 0) MarineActorsHidden = true;
        // 胜利对白：`HandleBossKilled()` 在 :274 把它 `SetActive(true)`，随后 `Interact`（:288）。
        // m4 实测开场读到 `victoryTalk=0`、死亡后才为 1，激活本身就是信号。
        if (controller.VictoryTalkDoer != null && controller.VictoryTalkDoer.gameObject.activeInHierarchy)
            MarineVictoryTalkSeen = true;
    }

    // 每具演员的身体 renderer：`MarineSeen` 记「曾经在画」，`Retired` 记「boss 已死之后在画→不在画」。
    private void MarineSampleActorBody(int index, tk2dSpriteAnimator animator)
    {
        bool drawn = animator != null && animator.gameObject != null && animator.gameObject.activeInHierarchy
            && animator.Sprite != null && animator.Sprite.renderer != null && animator.Sprite.renderer.enabled;
        if (drawn && !MarineActorBody[index]) MarineActorsAllSeen++;
        if (!drawn && MarineActorBody[index] && MarineBodyGone) MarineActorsRetiredAfterDeath++;
        MarineActorBody[index] = drawn;
    }

    // 主机侧读产品自己往外发的那张表（`hostPastSceneTexts`，`src/EtgMultiplayerPastScene.cs:457-463`），
    // 客机侧读收到的 `pastSceneShownTexts`。两端取的是**同一句话的原文**，不是「有任意新字符串」。
    private void MarineSampleDialogue()
    {
        IDictionary table = Field<IDictionary>(role == "A" ? "hostPastSceneTexts" : "pastSceneShownTexts");
        if (table == null) return;
        foreach (DictionaryEntry entry in table)
        {
            object value = entry.Value;
            string text = role == "A" ? MarineMember(value, "Text") as string : value as string;
            if (string.IsNullOrEmpty(text) || MarineDialogueSeen.Contains(text)) continue;
            if (MarineDialogueSeen.Count < 24) MarineDialogueSeen.Add(text);
        }
    }

    // #619 同款判据：客机的表现走 PAST-SCENE 通道。主机每帧把被登记 renderer 的位置/可见性
    // 编成 `Mesh`/`Particles` 帧（`PastSceneCapture.ReadRenderer`，`src/EtgMultiplayerPastSceneVisual.cs:67`），
    // 客机在 `ApplyPastSceneFrame` 里建 `PastSceneVisual` 并逐帧写 `renderer.enabled = frame.Visible`
    // （`src/EtgMultiplayerPastScene.cs:924-940`、`EtgMultiplayerPastSceneVisual.cs:265`）。
    // 所以「客机上演员还在不在画面上」等价于「通道里那几条 view 的 renderer 还开着没有」。
    private void MarineSampleChannel()
    {
        IDictionary views = Field<IDictionary>("pastSceneViews");
        int total = 0, portal = 0;
        bool leftRed = false, leftGreen = false, rightRed = false, rightGreen = false;
        string sources = "";
        if (views != null)
            foreach (DictionaryEntry entry in views)
            {
                total++;
                object visual = entry.Value;
                if (!MarineChannelVisible(visual)) continue;
                string source = MarineMember(visual, "Source") as string;
                if (string.IsNullOrEmpty(source)) continue;
                if (sources.Length < 240) sources += (sources.Length == 0 ? "" : "|") + source;
                if (source.IndexOf("/TerrorPortal/", StringComparison.Ordinal) >= 0) portal++;
                if (source.IndexOf("/LeftRedMarine/", StringComparison.Ordinal) >= 0) leftRed = true;
                else if (source.IndexOf("/LeftGreenMarine/", StringComparison.Ordinal) >= 0) leftGreen = true;
                else if (source.IndexOf("/RightRedMarine/", StringComparison.Ordinal) >= 0) rightRed = true;
                else if (source.IndexOf("/RightGreenMarine/", StringComparison.Ordinal) >= 0) rightGreen = true;
            }
        MarineChannelViews = total;
        MarineChannelSources = sources;
        // 与主机同一条口径：传送门是开场效果，不按死亡门限。
        if (portal > 0)
        {
            MarinePortalSeen = true;
            MarinePortalBodyDrawn = true;
        }
        // 按**具名演员**计数，不数 renderer：每具演员自己带一张阴影 sprite，数 renderer 会得 8。
        // 但「名字命中」只证明这条 view 存在；逐具记 body 位才是「这一具在不在画」。
        MarineActorBody[0] = leftRed; MarineActorBody[1] = leftGreen;
        MarineActorBody[2] = rightRed; MarineActorBody[3] = rightGreen;
        int actors = 0;
        for (int i = 0; i < MarineActorBody.Length; i++) if (MarineActorBody[i]) actors++;
        if (actors > MarineActorsAliveMax) MarineActorsAliveMax = actors;
        if (MarineActorsAliveMax > 0 && actors == 0) MarineActorsHidden = true;
        // 胜利对白在客机上是一条 `PastSceneWire.Dialogue` 帧，`ApplyPastSceneDialogue` 把它
        // 记进产品字段 `pastSceneShownTexts`（`src/EtgMultiplayerPastScene.cs:1304-1327`）。
        //
        // 不能只看「这张表非空」——`PastLabMarineController.Engage()`（`:63`）自己的
        // `#PRIMERDYNE_MARINE_ENTRY_01` 入场对白也走同一条通道，那样从入场起就恒真。
        // 所以只认 **boss 已经倒下之后**才第一次出现的文本：入场对白在 boss 死前就已经
        // 出现过，会被排除；胜利对白是 `HandleBossKilled()`（`:288`）在玩家传送（`:265`）
        // 之后才 `Interact` 的，必然落在死亡之后。
        IDictionary texts = Field<IDictionary>("pastSceneShownTexts");
        if (texts != null)
            foreach (DictionaryEntry entry in texts)
            {
                string text = entry.Value as string;
                if (string.IsNullOrEmpty(text)) continue;
                if (!MarineDialogueTexts.Add(text)) continue;
                if (MarineBodyGone) MarineVictoryDialogueSeen = true;
            }
    }

    private readonly HashSet<string> MarineDialogueTexts = new HashSet<string>();

    private static bool MarineChannelVisible(object visual)
    {
        Renderer renderer = MarineMember(visual, "renderer") as Renderer;
        if (renderer == null || !renderer.enabled) return false;
        GameObject root = MarineMember(visual, "root") as GameObject;
        return root != null && root.activeInHierarchy;
    }

    private static object MarineMember(object owner, string name)
    {
        if (owner == null) return null;
        Type type = owner.GetType();
        while (type != null)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null) return field.GetValue(owner);
            type = type.BaseType;
        }
        return null;
    }

    // 雾半径是这条子范围里真正会变的量：`DimensionFogController.radius`
    // （decompiled/DimensionFogController.cs:13/21/35）在 `Update()` 里按
    // Growing(`growSpeed`)/Contracting(`contractSpeed`)/Stable 三段推进，
    // `BossFinalMarinePortalBehavior`（`:107`）把它交给 Marine 的传送门行为。
    // 客机的 `Update()` 被 `PastSceneFogUpdatePrefix` 挡掉，字段由 `ApplyPastSceneFrame`
    // 的 `Fog` 分支按主机帧写入（`src/EtgMultiplayerPastScene.cs:1014-1025`）——
    // 两端读同一字段，只是驱动者不同。
    private void MarineSampleFog()
    {
        foreach (DimensionFogController fog in UnityEngine.Object.FindObjectsOfType<DimensionFogController>())
        {
            if (fog == null) continue;
            MarineFogCount++;
            float radius = fog.radius;
            if (MarineFogRadiusMin < 0f || radius < MarineFogRadiusMin) MarineFogRadiusMin = radius;
            if (radius > MarineFogRadiusMax) MarineFogRadiusMax = radius;
            // 逐帧取值序列：相邻相同不重复记。**必须带时间戳**——m23 用只带值的 64 步序列比雾半径，
            // 两端都在 64 步封顶，按 60fps 只覆盖开头几秒，读出的 max 差（10.31 vs 15.98）是采样截断、
            // 不是雾不同。带 `t=` 才能做逐刻配对；上限放宽到 512 步，雾稳定后基本不再增长。
            string step = radius.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            if (step != MarineFogLast && MarineFogSteps.Count < 512)
            {
                // 用 UTC 墙钟而不是 realtimeSinceStartup：两台实例的 realtimeSinceStartup 起点不同
                // （m23 实测差 11.041 s），只有墙钟能直接跨端配对。
                MarineFogSteps.Add(DateTime.UtcNow.ToString("HH:mm:ss.fff",
                    System.Globalization.CultureInfo.InvariantCulture) + ":" + step);
                MarineFogLast = step;
            }
        }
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
            + " fogN=" + MarineFogCount
            + " fogRadius=" + MarineFogRadiusMin.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + ".." + MarineFogRadiusMax.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " freezeSeen=" + MarineFreezeSeen
            + " timeScaleRestored=" + MarineTimeScaleRestored;
        MarineObservation.N4 = MarineActorsAliveMax > 0 && MarineActorsHidden
            ? "observed:lab-actors-retired(max=" + MarineActorsAliveMax + ")"
            : "INCOMPLETE(lab-actors-still-visible,max=" + MarineActorsAliveMax + ")";
        MarineObservation.N5 = "victoryTalk=" + MarineVictoryTalk()
            + " clips=" + MarineClips.Count
            + " views=" + MarineChannelViews;
        MarineObservation.status = body && ending && MarineVictoryTalk()
            ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(marine-past-native-observation)";
        // 补齐复核点名的四项：传送门本体、四具逐个、雾逐帧、对白原文、结局四边界先后。
        BossFixtureLogBoth("MARINE-DETAIL"
            + " portalDrawn=" + (MarinePortalBodyDrawn ? 1 : 0)
            + " portalLocalTime=" + MarinePortalLocalTime.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            + " actorBody=" + (MarineActorBody[0] ? "1" : "0") + (MarineActorBody[1] ? "1" : "0")
            + (MarineActorBody[2] ? "1" : "0") + (MarineActorBody[3] ? "1" : "0")
            + " actorsAllSeen=" + MarineActorsAllSeen
            + " actorsRetiredAfterDeath=" + MarineActorsRetiredAfterDeath
            + " fogSteps=[" + string.Join(",", MarineFogSteps.ToArray()) + "]"
            + " dialogues=" + MarineDialogueSeen.Count
            + " dialogue=[" + string.Join(" | ", MarineDialogueSeen.ToArray()) + "]"
            + " deathAt=" + MarineDeathAt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            + " freezeAt=" + MarineFreezeAt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            + " creditsAt=" + MarineCreditsAt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            + " settlementAt=" + MarineSettlementAt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            + " restoreAt=" + MarineRestoreAt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            // #620：B 侧 `deathFrames=0` 一直没定因。`MarineSampleClip` 读 `actor.spriteAnimator`，
            // `MarineReplica` 为 null 就整段跳过；而 `MarineReplica` 来自产品自己的 `enemyStates`。
            // 这里把「客机 replica 找到没有」和「enemyStates 里有几具 boss」一起打出来，
            // 才能区分「产品没同步这具 boss」与「同步了但量具没采到」。
            + " replicaFound=" + (MarineReplica != null && MarineReplica.gameObject != null ? 1 : 0)
            + " replicaEver=" + (MarineReplicaEverSeen ? 1 : 0)
            + " replicaSpriteChanges=" + MarineReplicaSpriteChanges
            + " replicaDeathClips=" + MarineReplicaDeathClips
            + " replicaActors=" + MarineReplicaActors());
        // #620：客机画面上到底有没有 boss——直接读通道视图，不再靠 `enemyStates` 侧推。
        if (role != "A")
        {
            BossFixtureLogBoth("MARINE-VIEWS viewsMax=" + MarineViewsMax
                + " viewCount=" + MarineViewCount()
                + " bodyViewsPeak=" + MarineBodyViewsPeak
                + " bodyViewFirst=" + (MarineBodyViewFirst == null ? "-" : MarineBodyViewFirst)
                + " bodyViewsNow=" + MarineViewDump("body/")
                + " marineViewsNow=" + MarineViewDump("marine-"));
        }
        MarineObservation.notes = "deathFrames=" + MarineDeathClipFrames
            + " actorsMax=" + MarineActorsAliveMax
            + " pastSources=" + MarineChannelSources
            + " error=" + MarineLastError;
        BossFixtureLogBoth("MARINE-VERDICT deathFrames=" + MarineDeathClipFrames
            + " gone=" + (MarineBodyGone ? 1 : 0)
            + " clips=[" + MarineJoin(MarineClips) + "]"
            + " portal=" + (MarinePortalSeen ? 1 : 0)
            + " fogN=" + MarineFogCount
            + " fogRadius=" + MarineFogRadiusMin.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + ".." + MarineFogRadiusMax.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " actorsMax=" + MarineActorsAliveMax
            + " actorsHidden=" + (MarineActorsHidden ? 1 : 0)
            + " victoryTalk=" + (MarineVictoryTalk() ? 1 : 0)
            + " views=" + MarineChannelViews
            + " freeze=" + (MarineFreezeSeen ? 1 : 0)
            + " freezeZero=" + MarineFreezeZeroSamples
            + " freezeShade=" + MarineFreezeShadeSamples
            + " fadeIn=" + (MarineFadeInSeen ? 1 : 0)
            + " credits=" + (MarineTimeTubeSeen ? 1 : 0)
            + " settlement=" + (MarineVictorySettlement ? 1 : 0)
            + " timeScaleRestored=" + (MarineTimeScaleRestored ? 1 : 0)
            + " status=" + MarineObservation.status
            + " error=" + MarineLastError);
        BossFixtureObserverFinalized++;
    }
}
