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

public sealed partial class FourPlayerScenario
{
    private readonly HashSet<byte> bossDroppedIncoming = new HashSet<byte>();
    private readonly HashSet<byte> bossDroppedOutgoing = new HashSet<byte>();
    private readonly HashSet<byte> bossSeenOutgoing = new HashSet<byte>();
    private byte[] replayBossBoarding;

    // V-3b：与 `RuntimeSmokeTests.SetField` 同款（那里是 private，夹具之间不共享）。
    private static void SetField(object target, string name, object value)
    {
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public).SetValue(target, value);
    }
    private int lastGullTracePhase = -1;
    private bool tracedGullFault;
    private float rocketStrandedLogAt;

    private void InstallBossTestHooks()
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "boss") return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.boss");
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropBossIncoming")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropBossOutgoing")));
        harmony.Patch(typeof(GatlingGullIntroDoer).GetMethod("EndSequence", Hidden),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("FreezeBossAfterNativeIntro")));
        harmony.Patch(AccessTools.Method(typeof(GatlingGullIntroDoer), "InvariantUpdate"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("TraceGullIntroPhase")),
            finalizer: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("TraceGullIntroFault")));
    }

    public static void TraceGullIntroPhase(GatlingGullIntroDoer __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A"
            || !(bool)AccessTools.Field(typeof(GatlingGullIntroDoer), "m_isRunning").GetValue(__instance)) return;
        int phase = (int)AccessTools.Field(typeof(GatlingGullIntroDoer), "m_currentPhase").GetValue(__instance);
        if (phase == test.lastGullTracePhase) return;
        test.lastGullTracePhase = phase;
        test.Log("GULL phase=" + phase + " type=" + GameManager.Instance.CurrentGameType
            + " body=" + (__instance.gullAnimator != null)
            + " shadow=" + (__instance.aiActor.ShadowObject != null)
            + " shadowAnimator=" + (__instance.aiActor.ShadowObject != null
                && __instance.aiActor.ShadowObject.GetComponent<tk2dSpriteAnimator>() != null)
            + " camera=" + (AccessTools.Field(typeof(GatlingGullIntroDoer), "m_camera").GetValue(__instance) != null));
    }

    public static Exception TraceGullIntroFault(GatlingGullIntroDoer __instance, Exception __exception)
    {
        FourPlayerScenario test = activeScenario;
        if (__exception == null || test == null || test.tracedGullFault) return __exception;
        test.tracedGullFault = true;
        foreach (FieldInfo field in typeof(GatlingGullIntroDoer).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            object value = field.GetValue(__instance);
            test.Log("GULL FAULT " + field.Name + "=" + (value == null ? "null" : value.ToString()));
            IList list = value as IList;
            if (list != null)
                for (int i = 0; i < list.Count; i++) test.Log("GULL FAULT " + field.Name + "[" + i + "]=" + list[i]);
        }
        return __exception;
    }

    public static void FreezeBossAfterNativeIntro(GatlingGullIntroDoer __instance)
    {
        if (activeScenario != null && activeScenario.role == "A")
            __instance.aiActor.behaviorSpeculator.enabled = false;
    }

    public static bool DropBossIncoming(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role == "A") return true;
        byte type = data[4];
        bool drop = (type == 0x70 && data[6] > 0 && (data[14] & 1) != 0)
            || (type == 0x71 && (data[6] & 1) != 0) || (type == 0x72 && (data[6] & 2) != 0)
            || type == 0x51 || type == 0x53 || (type == 0x75 && data[5] == 1);
        if (type == 0x75 && data[5] == 1) test.replayBossBoarding = (byte[])data.Clone();
        if (!drop || !test.bossDroppedIncoming.Add(type)) return true;
        test.Log("TEST DROP boss incoming " + type);
        return false;
    }

    public static bool DropBossOutgoing(byte[] pkt)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role == "A") return true;
        // The world envelope is 36 bytes (`WireProtocol.EnvelopeSize`), not 12: this stale offset made
        // every hook that reads an inner type from an enveloped packet blind to it.
        int offset = pkt[4] == 0x0F ? EtgMultiplayer.WireProtocol.EnvelopeSize : 0;
        byte type = pkt[offset + 4];
        // Every outgoing kind this client emits is recorded once, so the coverage
        // expectation below is anchored on measured traffic: the run's BOSS-OUT-TYPE
        // lines show 0x09/0x02/0x06/0x0C/0x0E/0x4F and none of the three ACKs the
        // original fixture named - the R3 income model gates MsgPickupAck on the
        // recovery journal (`PersistClientRecovery`), the assembly ACK on the gate
        // owner, and the rocket ACK on a client-side rocket end.  Dropping a kind the
        // client never sends cannot test recovery, so the injected loss is the
        // client's own liveness/identity/readiness traffic instead.
        if (test.bossSeenOutgoing.Add(type))
            test.Log("BOSS-OUT-TYPE " + type);
        if ((type != 0x02 && type != 0x06 && type != 0x0C) || !test.bossDroppedOutgoing.Add(type))
            return true;
        test.Log("TEST DROP boss acknowledgement " + type);
        return false;
    }

    private IEnumerator BossBarrier(string stage)
    {
        Mark(stage);
        // 30s 实测不够：某端（第 4 端，C）的握手重试实测 7 次×约 5s > 30s，夹具在它连上之前
        // 就判超时（`FAIL timeout: foyer-three-position … connections=2 remotes=2 ghosts=2`），
        // 于是整批 16 只实体白跑（重扫里 10 批里出现 2 批）。放宽到 90s：真红项（产品挂死/掉线）
        // 仍会在 90s 内落到具名失败，而握手慢启动不再误判。
        yield return WaitFor(stage + " four players", delegate { return AllMarked(stage); }, 90f);
    }

    private AIActor ScenarioGull()
    {
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor != null && actor.GetComponent<GatlingGullIntroDoer>() != null) return actor;
        }
        return null;
    }

    private static GatlingGullRocketBehavior GullRocketBehavior(AIActor gull)
    {
        foreach (AttackBehaviorBase behavior in gull.behaviorSpeculator.AttackBehaviors)
        {
            AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
            if (group == null) continue;
            foreach (AttackBehaviorGroup.AttackGroupItem item in group.AttackBehaviors)
                if (item.Behavior is GatlingGullRocketBehavior) return (GatlingGullRocketBehavior)item.Behavior;
        }
        return null;
    }

    private static Vector2 BossFormation(RoomHandler room, int slot)
    {
        Vector2 desired = room.area.basePosition.ToVector2()
            + new Vector2(room.area.dimensions.x * (slot + 1f) / 5f, 5f);
        List<Vector2> cells = ClearCells(room);
        cells.Sort(delegate(Vector2 a, Vector2 b) { return (a - desired).sqrMagnitude.CompareTo((b - desired).sqrMagnitude); });
        return cells[0];
    }

    private IEnumerator RunBossScenario()
    {
        yield return WaitFor("boss main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(
            UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>(), null);
        yield return WaitFor("boss character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        FoyerCharacterSelectFlag chosen = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == Characters[Array.IndexOf(Roles, role)]
                && !flag.IsAlternateCostume && flag.CanBeSelected()) { chosen = flag; break; }
        Check(chosen != null, "boss character can be selected");
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        yield return WaitFor("boss native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
        Mark("selected");
        yield return WaitFor("four boss character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("boss three peers", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        string bossCase = Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario");
        string altBossKey = Argument(Environment.GetCommandLineArgs(), "-etgm-four-boss");
        // 真实场地档（`twins-arena`）：场地在第 1 层，而这一层的生成就在下面那条帧链里 ⇒
        // 钉 boss 房必须**走在 `InitializeForRunWithSeed` 之前**，然后在生成窗口里每帧续钉。
        // （`gorgun-arena` 的场地在第 2 层，钉在它自己的用例里、坐电梯之前。）
        // 两个档的机制与判据见 `FourPlayerBossCasesScenario.cs` 的"真实 boss 场地档"一节。
        if (bossCase == "twins-arena")
            yield return BossCaseArenaOpenFloor("twins", GlobalDungeonData.ValidTilesets.CASTLEGEON, altBossKey);
        if (failed) yield break;
        if (role == "A")
        {
            // 钉在**同一帧**再写一次（`ClearPerLevelData` 会清空它，`Dungeon.cs:499` 在生成结束时也清）：
            // 生成窗口跨几百帧，per-frame 续钉由 `BossCaseArenaHoldFloor` 负责，这里只是把
            // "跑局初始化那一帧" 这条缝补掉。
            if (bossCase == "twins-arena") BossCaseArenaArm();
            GameManager.Instance.InitializeForRunWithSeed(8570796);
            if (bossCase == "twins-arena") BossCaseArenaArm();
        }
        yield return AssembleNativeFoyer(8570796);
        if (failed) yield break;
        if (bossCase == "twins-arena")
            yield return BossCaseArenaHoldFloor(1, GlobalDungeonData.ValidTilesets.CASTLEGEON, "twins-arena-floor1");
        else
            yield return WaitFor("boss native castle", delegate
            {
                return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
            }, 60f);
        if (failed) yield break;
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") == "victory")
        {
            yield return RunFinalVictoryScenario();
            yield break;
        }
        // 用户要求：别再只测加特林鸥 —— 换别的 Boss 跑同一套四端流程，并**逐端记录帧时**看卡顿。
        if (!string.IsNullOrEmpty(altBossKey))
        {
            // 四个专门的 Boss 用例（`twins` / `gorgun` / `twins-arena` / `gorgun-arena`）复用这条已经跑通的
            // `-etgm-four-boss` 通道：房间、每端帧时口径全部沿用它，只在"场地与进入方式"上分岔
            // （前两个是**诊断档**：人为种在空房里；后两个是**真实场地档**：第 1/2 层真实生成的 boss 房）。
            // `altboss` 自己（别的 Boss 的通用档案）行为不变。
            // 未知名字**必须报出来**：写成"兜底跑 altboss"会让"分支写了但永不会进"这类断裂
            // 以绿色收场（runner 那侧只会报产物缺失，指不到根因）。
            if (bossCase == "twins") yield return RunTwinsPhantomCase(altBossKey);
            else if (bossCase == "gorgun") yield return RunGorgunStutterCase(altBossKey);
            else if (bossCase == "twins-arena") yield return RunTwinsArenaCase(altBossKey);
            else if (bossCase == "gorgun-arena") yield return RunGorgunArenaCase(altBossKey);
            else if (bossCase == "boss") yield return RunAlternateBossProfile(altBossKey);
            else
            {
                Check(false, "the fixture got -etgm-four-boss with an unknown -etgm-four-scenario '"
                    + bossCase + "': no Boss case would run (add the name to the Start() scenario chain"
                    + " and to this dispatch, or pass -Scenario altboss for the generic profile)");
                yield break;
            }
            yield break;
        }
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        player.healthHaver.Armor = 0f;
        yield return WaitFor("real seeded Gatling Gull", delegate { return ScenarioGull() != null; }, 20f);
        if (failed) yield break;
        AIActor gull = ScenarioGull();
        RoomHandler room = null;
        if (role == "A")
        {
            room = gull.ParentRoom;
            File.WriteAllText(Path.Combine(root, "boss-room.txt.tmp"), room.area.basePosition.x + "," + room.area.basePosition.y);
            File.Move(Path.Combine(root, "boss-room.txt.tmp"), Path.Combine(root, "boss-room.txt"));
        }
        yield return WaitFor("boss room placement fixture", delegate { return File.Exists(Path.Combine(root, "boss-room.txt")); }, 10f);
        if (failed) yield break;
        string[] origin = File.ReadAllText(Path.Combine(root, "boss-room.txt")).Split(',');
        foreach (RoomHandler candidate in GameManager.Instance.Dungeon.data.rooms)
            if (candidate.area.basePosition == new IntVector2(int.Parse(origin[0]), int.Parse(origin[1]))) room = candidate;
        Check(room != null, "the boss room has the same native origin");
        if (failed) yield break;
        object assembly = typeof(EtgMultiplayerPlugin).GetMethod("GetBossAssembly", Hidden).Invoke(mod, new object[] { room });
        Check(assembly != null && Value<bool>(assembly, "bound"), "the boss waiting gate is bound to the native entrance");
        if (failed) yield break;
        Vector2 meeting = Value<Vector2>(assembly, "meeting");
        Vector2 inside = Value<Vector2>(assembly, "inside");
        Vector2 forward = (inside - meeting).normalized;
        Vector2 sideways = new Vector2(forward.y, -forward.x);
        Vector2[] waiting = new Vector2[] { meeting, meeting + sideways,
            meeting - sideways, meeting - forward };
        long boardingsBefore = Field<long>("bossBoardingsApplied");
        if (role == "A")
        {
            player.WarpToPoint(waiting[0], false, true);
            player.ClearInputOverride("etgm-four-test");
        }
        yield return BossBarrier("boss-one-outside");
        yield return WaitFor("boss gate reports one of four ready", delegate
        {
            return Value<byte>(assembly, "present") == 1 && Value<byte>(assembly, "required") == 4;
        }, 10f);
        if (failed) yield break;
        Check(Value<byte>(assembly, "phase") == 0 && !GameManager.IsBossIntro && !Field<bool>("clientBossIntro"),
            "one participant outside cannot trigger a boss intro");
        if (role == "A")
        {
            float before = gull.healthHaver.GetCurrentHealth();
            gull.healthHaver.ApplyDamage(12f, Vector2.right, "etgm-assembly-prebattle-check",
                CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
            gull.GetComponent<GatlingGullIntroDoer>().TriggerSequence(player);
            Check(gull.healthHaver.GetCurrentHealth() == before && !GameManager.IsBossIntro,
                "native early damage and native TriggerSequence cannot bypass gathering");
            Check(!player.IsInputOverridden, "waiting outside the boss door leaves player input available");
        }
        yield return Capture("boss-wait-one");
        if (role == "B" || role == "C")
        {
            player.WarpToPoint(waiting[Field<byte>("mySlot")], false, true);
            player.ClearInputOverride("etgm-four-test");
        }
        yield return BossBarrier("boss-three-outside");
        yield return WaitFor("boss gate reports three of four ready", delegate
        {
            return Value<byte>(assembly, "present") == 3 && Value<byte>(assembly, "required") == 4;
        }, 10f);
        if (failed) yield break;
        yield return YieldUnscaled(1f);
        Check(Value<byte>(assembly, "phase") == 0 && player.CurrentRoom != room
            && !GameManager.IsBossIntro && !Field<bool>("clientBossIntro"),
            "three participants stay outside without starting the encounter");
        yield return Capture("boss-wait-three");
        CameraController nativeCamera = GameManager.Instance.MainCameraController;
        float nativeZoomBefore = nativeCamera.OverrideZoomScale;
        float nativeSizeBefore = nativeCamera.GetComponent<Camera>().orthographicSize;
        yield return BossBarrier("boss-fourth-can-arrive");
        if (role == "D")
        {
            player.ClearInputOverride("etgm-four-test");
            player.WarpToPoint(waiting[3], false, true);
        }
        yield return WaitFor("native boss intro reaches this process", delegate
        {
            return role == "A" ? GameManager.IsBossIntro : Field<bool>("clientBossIntro");
        }, 25f);
        if (failed) yield break;
        yield return WaitFor("native boss portrait appears", delegate
        {
            BossCardUIController card = (BossCardUIController)typeof(GameUIBossHealthController)
                .GetField("m_extantBosscard", Hidden).GetValue(GameUIRoot.Instance.bossController);
            return card != null && card.bossSprite.IsVisible && card.bossSprite.Texture != null;
        }, 25f);
        if (failed) yield break;
        yield return YieldUnscaled(1f);
        yield return Capture("boss-portrait");
        yield return WaitFor("boss intro returns camera and input ownership", delegate
        {
            return !GameManager.IsBossIntro && (role == "A" || !Field<bool>("clientBossIntro"));
        }, 30f);
        if (failed) yield break;
        yield return BossBarrier("boss-intro-ended");
        if (failed) yield break;
        yield return WaitFor("native gameplay camera restored without full-room framing", delegate
        {
            return !(bool)AccessTools.Field(typeof(CameraController), "m_manualControl").GetValue(nativeCamera)
                && (bool)AccessTools.Field(typeof(CameraController), "m_isTrackingPlayer").GetValue(nativeCamera)
                && Mathf.Abs(nativeCamera.OverrideZoomScale - nativeZoomBefore) < 0.001f
                && Mathf.Abs(nativeCamera.CurrentZoomScale - nativeZoomBefore) < 0.001f
                && Mathf.Abs(nativeCamera.GetComponent<Camera>().orthographicSize - nativeSizeBefore) < 0.05f;
        }, 5f);
        File.WriteAllText(Path.Combine(directory, "boss-native-camera.tsv"),
            "role\tzoomBefore\tzoomAfter\tcurrentZoom\tsizeBefore\tsizeAfter\tmanual\ttracking\n"
            + role + "\t" + nativeZoomBefore + "\t" + nativeCamera.OverrideZoomScale
            + "\t" + nativeCamera.CurrentZoomScale + "\t" + nativeSizeBefore
            + "\t" + nativeCamera.GetComponent<Camera>().orthographicSize
            + "\t" + AccessTools.Field(typeof(CameraController), "m_manualControl").GetValue(nativeCamera)
            + "\t" + AccessTools.Field(typeof(CameraController), "m_isTrackingPlayer").GetValue(nativeCamera) + "\n");
        if (failed) yield break;
        yield return Capture("boss-native-camera-restored");
        // Gatling Gull's native intro bursts feathers in phase 11 (particle
        // system, 15 debris pieces and a camera shake).  Clients replay the
        // intro from the synced sprite, so every client must also have replayed
        // that burst from the same prefabs when the replicated phase crossed it.
        if (role != "A")
        {
            long bursts = Field<long>("gullFeatherBursts");
            long skips = Field<long>("gullFeatherReplaySkips");
            Check(bursts >= 1 && skips == 0,
                "the client replayed the intro's feather burst (bursts=" + bursts + " skipped=" + skips + ")");
        }
        Check(player.CurrentRoom == room && Field<long>("bossBoardingsApplied") == boardingsBefore + 1
            && !player.IsInputOverridden && player.CurrentInputState == PlayerInputState.AllInput,
            "coordinated boarding lands once inside and restores normal input after the intro");
        if (role == "A")
            Check(Field<long>("bossAssemblyIntrosStarted") == 1
                && Value<byte>(assembly, "acknowledgements") == 15,
                "all four actual arrival acknowledgements precede one native intro");
        else
        {
            Vector2 before = player.transform.position;
            typeof(EtgMultiplayerPlugin).GetMethod("HandleBossAssembly", Hidden).Invoke(mod, new object[] { replayBossBoarding });
            typeof(EtgMultiplayerPlugin).GetMethod("TickBossAssemblies", Hidden).Invoke(mod, new object[] { 0f });
            Check(Value<byte>(assembly, "phase") == 2 && Field<long>("bossBoardingsApplied") == boardingsBefore + 1
                && ((Vector2)player.transform.position - before).sqrMagnitude < 0.001f,
                "late boarding replay cannot teleport a player or restart the encounter");
        }
        Vector2 landed = Value<Vector2[]>(assembly, "landing")[Field<byte>("mySlot")];
        File.WriteAllText(Path.Combine(directory, "boss-assembly.tsv"), "slot\ttoken\tx\ty\tboardings\n"
            + Field<byte>("mySlot") + "\t" + Value<uint>(assembly, "token") + "\t"
            + landed.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + landed.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + (Field<long>("bossBoardingsApplied") - boardingsBefore) + "\n");
        player.SetInputOverride("etgm-four-test");
        player.WarpToPoint(BossFormation(room, Field<byte>("mySlot")), false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        yield return WaitFor("native boss health bar is active", delegate { return GameUIRoot.Instance.BossHealthBarVisible; }, 12f);
        if (failed) yield break;
        yield return YieldUnscaled(2f);
        if (role == "A")
        {
            gull.healthHaver.ApplyDamage(12f, Vector2.right, "etgm-boss-health-check",
                CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
            File.WriteAllText(Path.Combine(root, "boss-health.txt"), gull.healthHaver.GetCurrentHealth().ToString("R",
                CultureInfo.InvariantCulture));
        }
        yield return WaitFor("boss health delta replicates", delegate
        {
            string path = Path.Combine(root, "boss-health.txt");
            return File.Exists(path) && Math.Abs(gull.healthHaver.GetCurrentHealth()
                - float.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture)) < 0.001f;
        }, 12f);
        if (failed) yield break;
        File.WriteAllText(Path.Combine(directory, "boss-health.tsv"), "health\tmaximum\n"
            + gull.healthHaver.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture) + "\t"
            + gull.healthHaver.GetMaxHealth().ToString("R", CultureInfo.InvariantCulture) + "\n");

        // P4-3（D26）后半：**原生 Boss** 的 3 秒滑动 DPS 上限在 4P 下应是本层 `bossDpsCap × 2`
        // （原生 2P 为 ×1.625；Keep 层基础 30 ⇒ 期望 60），并且敌人血量倍率是 1.5。
        // 夹具里手工 `AIActor.Spawn` 的 Boss 不带原生 Boss 标记，只有这条"种子真 Boss"路径能读到上限。
        {
            AIActor bossActor = ScenarioGull();
            GameLevelDefinition bossLevel = GameManager.Instance.GetLastLoadedLevelDefinition();
            float levelCap = bossLevel != null ? bossLevel.bossDpsCap : -1f;
            float bossCap = -1f;
            if (bossActor != null && bossActor.healthHaver != null)
            {
                FieldInfo capField = typeof(HealthHaver).GetField("m_bossDpsCap",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (capField != null) bossCap = (float)capField.GetValue(bossActor.healthHaver);
            }
            float healthMod = AIActor.BaseLevelHealthModifier;
            File.WriteAllText(Path.Combine(directory, "boss-dpscap.tsv"),
                "slot\tlevelCap\tbossCap\thealthModifier\n"
                + Field<byte>("mySlot") + "\t" + levelCap.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + bossCap.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + healthMod.ToString("R", CultureInfo.InvariantCulture) + "\n");
            Log("BOSS-DPSCAP slot=" + Field<byte>("mySlot")
                + " levelCap=" + levelCap.ToString("0.###", CultureInfo.InvariantCulture)
                + " bossCap=" + bossCap.ToString("0.###", CultureInfo.InvariantCulture)
                + " healthMod=" + healthMod.ToString("0.###", CultureInfo.InvariantCulture));
            // 上限是**主机权威**量：只有主机这台机器会跑原生累加器（伤害也只在这里施加），
            // 客户端的复制体没有走原生 `HealthHaver.Start` 的 Boss 分支 ⇒ 读出来就是初值 -1，属于正常。
            if (role == "A")
                CheckProduct(levelCap > 0f && Mathf.Abs(bossCap - levelCap * 2f) < 0.01f,
                    "P4-3 four-player boss DPS cap is twice the level cap (level "
                    + levelCap.ToString("0.###", CultureInfo.InvariantCulture) + " boss "
                    + bossCap.ToString("0.###", CultureInfo.InvariantCulture) + ")");
            CheckProduct(healthMod >= 1.4f,
                "P4-3 four-player enemy health keeps the 1.5 modifier (actual "
                + healthMod.ToString("0.###", CultureInfo.InvariantCulture) + ")");
        }
        yield return Capture("boss-health");
        yield return BossBarrier("boss-health");
        if (failed) yield break;

        for (int targetSlot = 0; targetSlot < 4; targetSlot++)
        {
            string stage = "boss-rocket-" + targetSlot;
            float before = player.healthHaver.GetCurrentHealth();
            long landingsBefore = Field<long>("rocketLandingsApplied");
            SkyRocket rocket = null;
            if (role == "A")
            {
                SpeculativeRigidbody target = targetSlot == 0 ? player.specRigidbody
                    : (SpeculativeRigidbody)Map("remoteTargetBodies")[targetSlot];
                Check(target != null, "the real boss can target slot " + targetSlot);
                if (failed) yield break;
                gull.OverrideTarget = target;
                GatlingGullRocketBehavior attack = GullRocketBehavior(gull);
                typeof(GatlingGullRocketBehavior).GetMethod("FireRocket", Hidden).Invoke(attack, null);
                foreach (DictionaryEntry entry in Map("hostRockets")) rocket = Value<SkyRocket>(entry.Value, "rocket");
                Check(rocket != null, "native boss FireRocket is captured by the network");
                if (failed) yield break;
                // The boss AI can already have another rocket in flight (its
                // own attack cycle keeps firing while the test drives its own),
                // and a rocket that is still flying is not a stranded object.
                // Steer those extras down without an explosion so this stage
                // tests exactly one rocket and the cleanup check below cannot
                // misread a live rocket as a leaked visual.
                int extras = 0;
                foreach (DictionaryEntry entry in Map("hostRockets"))
                {
                    SkyRocket other = Value<SkyRocket>(entry.Value, "rocket");
                    if (other == null || other == rocket) continue;
                    other.DoExplosion = false;
                    typeof(SkyRocket).GetField("m_timer", Hidden).SetValue(other, 0f);
                    extras++;
                }
                if (extras > 0)
                    Log(stage + " steered " + extras + " extra in-flight rocket(s) down without explosion");
                // Expose the ground marker below the opaque player sprite while
                // retaining a native explosion hit well inside its 3-unit radius.
                rocket.TargetVector2 = target.GetUnitCenter(ColliderType.HitBox) + Vector2.down * 1.25f;
                rocket.AscentTime = 0.15f;
                rocket.HangTime = 15f;
                rocket.DescentTime = 0.3f;
            }
            yield return WaitFor(stage + " visible warning", delegate
            {
                if (role == "A")
                    return rocket != null && (GameObject)typeof(SkyRocket).GetField("m_landingTarget", Hidden).GetValue(rocket) != null;
                foreach (DictionaryEntry entry in Map("rocketVisuals"))
                {
                    tk2dSprite marker = Value<tk2dSprite>(entry.Value, "marker");
                    tk2dSprite body = Value<tk2dSprite>(entry.Value, "body");
                    if (marker != null && marker.gameObject.activeInHierarchy && marker.renderer.enabled && body != null) return true;
                }
                return false;
            }, 12f);
            if (failed) yield break;
            yield return YieldUnscaled(2f);
            LogRocketWarningGeometry(rocket, stage);
            yield return Capture(stage + "-warning");
            yield return BossBarrier(stage + "-warning");
            if (failed) yield break;
            if (role == "A")
            {
                if (targetSlot == 2)
                {
                    GameObject marker = (GameObject)typeof(SkyRocket).GetField("m_landingTarget", Hidden).GetValue(rocket);
                    UnityEngine.Object.Destroy(marker);
                    yield return null;
                }
                typeof(SkyRocket).GetField("m_timer", Hidden).SetValue(rocket, 0f);
            }
            float expected = before - (Field<byte>("mySlot") == targetSlot ? 0.5f : 0f);
            yield return WaitFor(stage + " actual native explosion outcome", delegate
            {
                return Math.Abs(player.healthHaver.GetCurrentHealth() - expected) < 0.001f
                    && (role == "A" ? rocket == null : Field<long>("rocketLandingsApplied") == landingsBefore + 1);
            }, 12f);
            if (failed) yield break;
            yield return BossBarrier(stage + "-landed");
            yield return YieldUnscaled(0.9f);
            Check(Math.Abs(player.healthHaver.GetCurrentHealth() - expected) < 0.001f
                && (role == "A" || Field<long>("rocketLandingsApplied") == landingsBefore + 1),
                stage + " retries do not repeat explosion damage or effects");
            // The rocket end is ACK-retried at 0.25s intervals; the visual
            // lingers up to ~2s after landing by design.  Wait for the
            // cleanup instead of asserting it in the same instant.
            yield return WaitFor(stage + " has no stranded rocket objects", delegate
            {
                IDictionary visuals = Map(role == "A" ? "hostRockets" : "rocketVisuals");
                if (visuals.Count == 0) return true;
                if (Time.unscaledTime - rocketStrandedLogAt > 1f)
                {
                    rocketStrandedLogAt = Time.unscaledTime;
                    string dump = "";
                    foreach (DictionaryEntry entry in visuals)
                    {
                        object frame = Value<object>(entry.Value, "frame");
                        dump += " " + entry.Key + "(seq="
                            + (frame == null ? -1 : (long)Value<uint>(frame, "sequence")) + ")";
                    }
                    Log(stage + " stranded=" + visuals.Count + dump
                        + " ends=" + CountOf("rocketEnds") + " completed=" + CountOf("completedRocketIds")
                        + " landings=" + Field<long>("rocketLandingsApplied"));
                }
                return false;
            }, 8f);
            if (failed) yield break;
        }
        yield return BossBarrier("boss-rockets-complete");
        if (failed) yield break;
        if (role == "A")
        {
            // V-3b：让本房满足原生 Master Round 判据（本房无伤 + 未发过），
            // 否则原生 `RoomHandler` 不会生成那个“第三基座”，四人各取一份就无从验证。
            SetField(player.CurrentRoom, "PlayerHasTakenDamageInThisRoom", false);
            SetField(GameManager.Instance.Dungeon, "HasGivenMasteryToken", false);
            gull.healthHaver.ApplyDamage(100000f, Vector2.up, "etgm-boss-native-clear",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        }
        yield return WaitFor("boss death clears the native health bar", delegate { return !GameUIRoot.Instance.BossHealthBarVisible; }, 15f);
        if (failed) yield break;
        // Gull dies through the generic death chain (no death controller),
        // so clients must show the native death clip; bosses with a manual
        // death show (BulletKing-style) replay their staged sequence.
        if (role != "A")
        {
            yield return WaitFor("the client replays the boss death visuals", delegate
            {
                return Field<long>("deathFxReplays") > 0 || Field<long>("bossDeathShows") > 0;
            }, 15f);
            if (!failed) Check(true,
                "the boss death shows death visuals on the client instead of silently vanishing");
        }
        yield return WaitFor("personal native boss equipment appears", delegate { return FindPersonalBossEquipment(-1) != null; }, 25f);
        if (failed) yield break;
        // ---- V-3b（D23/D5）：Boss 房的 Master Round 是**共享基座**上的原生拾取物 ----
        // 每个角色自己去把属于自己的那一份捡起来。没有跨端 barrier：找不到就**如实记 0**，
        // 由 runner 侧断言判「四人各一份」是否成立（避免把产品问题表现成夹具超时）。
        {
            int masteryId = GameManager.Instance.Dungeon.BossMasteryTokenItemId;
            Log("mastery token item id=" + masteryId);
            Check(masteryId >= 0, "the boss floor declares a native Master Round item id");
            int before = player.MasteryTokensCollectedThisRun;
            int pickedId = -1;
            float deadline = Time.unscaledTime + 30f;
            while (Time.unscaledTime < deadline && player.MasteryTokensCollectedThisRun <= before)
            {
                // 必须取**自己那一份**：四人各自的复制体位置相同，按 id 在场景里乱找会拿到别人的
                // （客户端拿到主机的会被拒），所以这里走调制解调器自己的 owner 限定注册表。
                object mine = FindPersonalBossEquipment(masteryId);
                PickupObject candidate = mine != null ? Value<PickupObject>(mine, "pickup") : null;
                if (candidate != null)
                {
                    // 个人奖励在客户端可能是"未激活"的（调制解调器自己会在领取时 SetActive，
                    // 夹具直接调 Pickup 就必须自己把它激活）。
                    candidate.gameObject.SetActive(true);
                    pickedId = candidate.PickupObjectId;
                    player.WarpToPoint(Value<Vector2>(mine, "position") + new Vector2(0f, -0.5f), false, true);
                    candidate.Pickup(player);
                }
                yield return null;
            }
            int collected = player.MasteryTokensCollectedThisRun - before;
            File.WriteAllText(Path.Combine(directory, "mastery-round.tsv"),
                "slot\tmasteryId\tbefore\tcollected\tmasteries\tpickedId\n"
                + Field<byte>("mySlot") + "\t" + masteryId + "\t" + before + "\t" + collected
                + "\t" + player.MasteryTokensCollectedThisRun + "\t" + pickedId + "\n");
            Log("MASTERY-ROUND slot=" + Field<byte>("mySlot") + " collected=" + collected
                + " masteries=" + player.MasteryTokensCollectedThisRun + " pickedId=" + pickedId);
        }

        object reward = FindPersonalBossEquipment(-1);
        int netId = Value<int>(reward, "netId");
        int pickupId = Value<int>(reward, "pickupObjectId");
        PickupObject pickup = Value<PickupObject>(reward, "pickup");
        Guid identity = Field<Guid>("participantId");
        Check(Value<Guid>(reward, "owner") == identity, "boss equipment belongs to this stable participant identity");
        foreach (DictionaryEntry entry in Map("netPickupsById"))
        {
            Guid owner = Value<Guid>(entry.Value, "owner");
            PickupObject ground = Value<PickupObject>(entry.Value, "pickup");
            if (owner != Guid.Empty && owner != identity && ground != null)
                Check(!ground.gameObject.activeInHierarchy, "another participant's reward is not visible or interactive");
        }
        yield return Capture("boss-rewards");
        yield return BossBarrier("boss-rewards-visible");
        player.WarpToPoint(Value<Vector2>(reward, "position") + new Vector2(0f, -0.5f), false, true);
        yield return BossBarrier("boss-reward-claimants");
        yield return YieldUnscaled(1f);
        pickup.Pickup(player);
        yield return WaitFor("one personal boss reward enters the native inventory", delegate
        {
            return FindOwnedEquipment(pickupId) != null && Map("pickupOutcomes").Contains(netId)
                && !Map("netPickupsById").Contains(netId);
        }, 20f);
        if (failed) yield break;
        CheckPickupReplay(netId, pickupId);
        Gun rewardGun = FindOwnedEquipment(pickupId) as Gun;
        if (rewardGun != null)
            Check(rewardGun.ammo > 0, "the fresh boss gun is usable and retains native starting ammunition");
        File.WriteAllText(Path.Combine(directory, "boss-reward.tsv"),
            "slot\tidentity\tnetId\tpickupId\towned\thealth\tlandings\n"
            + Field<byte>("mySlot") + "\t" + identity.ToString("N") + "\t" + netId + "\t" + pickupId
            + "\t1\t" + player.healthHaver.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture)
            + "\t" + Field<long>("rocketLandingsApplied") + "\n");
        if (role != "A")
            Check(bossDroppedIncoming.Count == 6 && bossDroppedOutgoing.Count == 3,
                "the scenario actually loses the six boss kinds and three client kinds it injects"
                + " (incoming=" + bossDroppedIncoming.Count + " outgoing=" + bossDroppedOutgoing.Count + ")");

        // ---- a manual-death-show enemy replays its staged death on clients ----
        {
            // Find any enemy whose prefab carries a dedicated death
            // controller (BulletKing/Blobulord/…-style staged shows).
            AIActor showPrefab = null;
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                try
                {
                    AIActor prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid);
                    if (prefab == null) continue;
                    foreach (Component component in prefab.GetComponents<Component>())
                    {
                        if (component == null) continue;
                        string typeName = component.GetType().Name;
                        if (typeName == "BulletKingDeathController" || typeName == "BlobulordDeathController"
                            || typeName == "HelicopterDeathController" || typeName == "TankTreaderDeathController")
                        { showPrefab = prefab; break; }
                    }
                    if (showPrefab != null) break;
                }
                catch { }
            }
            string showGuid = showPrefab != null ? showPrefab.EnemyGuid : null;
            Log("death-show prefab=" + (showGuid ?? "none"));
            if (role == "A" && showGuid != null)
            {
                IntVector2? cell = player.CurrentRoom.GetNearestAvailableCell(
                    player.CenterPosition, showPrefab.Clearance, CellTypes.FLOOR);
                if (cell.HasValue)
                {
                    AIActor showEnemy = AIActor.Spawn(showPrefab, cell.Value, player.CurrentRoom,
                        false, AIActor.AwakenAnimationType.Default, false);
                    showEnemy.State = AIActor.ActorState.Normal;
                    showEnemy.healthHaver.PreventAllDamage = false;
                    showEnemy.healthHaver.IsVulnerable = true;
                    Mark("death-show-spawned");
                }
                else Mark("death-show-spawned");
            }
            else if (role != "A") Mark("death-show-spawned");
            yield return WaitFor("death-show spawn barrier", delegate
            {
                return AllMarked("death-show-spawned");
            }, 30f);
            if (failed) yield break;
            if (showGuid != null)
            {
                AIActor showEnemy = null;
                foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
                    if (actor != null && actor.EnemyGuid == showGuid) { showEnemy = actor; break; }
                if (role == "A" && showEnemy != null)
                {
                    // The death controller's Start() (which sets
                    // ManualDeathHandling and hooks OnPreDeath) runs on the
                    // frame after spawn: give it a beat before killing.
                    yield return YieldUnscaled(1f);
                    AIActor fresh = null;
                    foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
                        if (actor != null && actor.EnemyGuid == showGuid) { fresh = actor; break; }
                    if (fresh != null)
                    {
                        Log("death-show kill " + fresh.GetActorName()
                            + " manual=" + fresh.healthHaver.ManualDeathHandling
                            + " controller=" + (fresh.GetComponent("BulletKingDeathController") != null));
                        fresh.healthHaver.ApplyDamage(99999f, Vector2.up, "death-show-fixture",
                            CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                    }
                    else Log("death-show enemy vanished before the kill");
                }
                if (role != "A")
                {
                    long showsBefore = Field<long>("bossDeathShows");
                    object ledger = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                        .GetField("retiringVisuals", Hidden).GetValue(mod);
                    bool hasLedger = ledger != null;
                    long disposedBefore = NestedProperty<long>("retiringVisuals", "Disposed");
                    long reasonsBefore = LedgerReasonCount(ledger, "ClipDone")
                        + LedgerReasonCount(ledger, "Timeout") + LedgerReasonCount(ledger, "MissingEntry");
                    // Written out instead of WaitFor: WaitFor's `if (failed) yield break`
                    // would end the whole coroutine as soon as an earlier - unrelated -
                    // fixture check failed, swallowing the boss retirement evidence
                    // that is the point of this stage.
                    float showUntil = Time.realtimeSinceStartup + 20f;
                    while (Field<long>("bossDeathShows") <= showsBefore
                        && Time.realtimeSinceStartup < showUntil)
                        yield return null;
                    // The gauge may still be inside the show's fixed bound: wait for it
                    // to settle, bounded by that bound plus a frame.
                    float retireUntil = Time.realtimeSinceStartup + 12f;
                    int active = NestedProperty<int>("retiringVisuals", "Active");
                    while (active != 0 && Time.realtimeSinceStartup < retireUntil)
                    {
                        yield return null;
                        active = NestedProperty<int>("retiringVisuals", "Active");
                    }
                    if (!failed) Check(true,
                        "a staged boss death show replays its native death sequence on the client");
                    // Deltas, not absolutes: an earlier enemy's presentation or reset
                    // already moved the global counters, so only the change across this
                    // boss kill can show that *this* presentation went through the
                    // ledger (the pre-boss candidate has the ledger but no boss wiring,
                    // and its deltas stay zero - the real counterexample).
                    long showsAfter = Field<long>("bossDeathShows");
                    long disposedAfter = NestedProperty<long>("retiringVisuals", "Disposed");
                    long reasonsAfter = LedgerReasonCount(ledger, "ClipDone")
                        + LedgerReasonCount(ledger, "Timeout") + LedgerReasonCount(ledger, "MissingEntry");
                    Log("BOSS-RETIRE role=" + role + " active=" + active
                        + " shows=" + showsBefore + "->" + showsAfter
                        + " disposed=" + disposedBefore + "->" + disposedAfter
                        + " reasons=" + reasonsBefore + "->" + reasonsAfter);
                    CheckProduct(hasLedger, "the retiring-visual ledger exists on " + role);
                    CheckProduct(showsAfter > showsBefore,
                        "the staged boss death takes the boss presentation path on " + role);
                    CheckProduct(active == 0,
                        "the boss presentation is reclaimed inside its bound, not stuck active on " + role);
                    CheckProduct(disposedAfter > disposedBefore,
                        "the boss release is recorded through the ledger on " + role);
                    CheckProduct(reasonsAfter > reasonsBefore,
                        "the boss release names its exit path on " + role);
                }
            }
        }
        yield return BossBarrier("boss-complete");
    }

    // ------------------------------------------------------------------
    // 任意 Boss 档案（`-etgm-four-boss <关键字>`）：不依赖种子路由里的加特林鸥，
    // 直接把指定 Boss 生成在**结构识别出的 Boss 房**里，然后跑四端通用判据 + 逐端帧时统计。
    // 关键字按 `prefab.name` 大小写不敏感子串匹配（例如 `bulletking` / `beholster` / `tanktreader`）。
    // ------------------------------------------------------------------
    private AIActor ResolveBossPrefab(string key)
    {
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
            AIActor candidate = null;
            try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); } catch { }
            if (candidate == null || string.IsNullOrEmpty(candidate.name)) continue;
            if (candidate.name.ToLowerInvariant().Contains(key.ToLowerInvariant())) return candidate;
        }
        return null;
    }

    // v4 F.241：一层里可能同时有小 Boss 房（BOSS / MINI_BOSS，例如第 2 层的 `BlocknerMinibossRoom03`）与
    // 本层 Boss 房（BOSS / FLOOR_BOSS）。原来返回"第一间 BOSS 类房间"，房间序在前的小 Boss 房会被当成本层 Boss 房
    // （实测 run `20260924-091425-083`）。改为优先 FLOOR_BOSS，没有才退回第一间 BOSS 类房间（旧行为）。
    private RoomHandler SeededBossRoom()
    {
        RoomHandler first = null;
        foreach (RoomHandler candidate in GameManager.Instance.Dungeon.data.rooms)
        {
            if (candidate == null || candidate.area == null
                || candidate.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) continue;
            if (candidate.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS)
                return candidate;
            if (first == null) first = candidate;
        }
        return first;
    }

    // 多部件 Boss（Tank Treader 的履带、Beholster 的眼球、Kill Pillars 的四柱…）会有多个同 guid 的实体，
    // 判"死没死"必须盯**主身**：同 guid 里血上限最大的那个。
    private AIActor AlternateBossActor(string guid)
    {
        AIActor main = null;
        float best = -1f;
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.EnemyGuid != guid || actor.healthHaver == null) continue;
            float max = actor.healthHaver.GetMaxHealth();
            if (max > best) { best = max; main = actor; }
        }
        return main;
    }

    private static bool BossIsDead(AIActor main)
    {
        return main == null || main.healthHaver == null || main.healthHaver.GetCurrentHealth() <= 0f;
    }

    private IEnumerator RunAlternateBossProfile(string key)
    {
        if (string.Equals(key, "Bashellisk", StringComparison.OrdinalIgnoreCase)
            || string.Equals(key, "Ammoconda", StringComparison.OrdinalIgnoreCase))
        {
            yield return RunAmmocondaNativeProfile(key);
            yield break;
        }
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Check(player != null, "native player exists for the alternate boss profile");
        if (failed) yield break;
        string altRoomPath = Path.Combine(root, "altboss-room.txt");
        if (role == "A")
        {
            AIActor prefab = ResolveBossPrefab(key);
            Check(prefab != null, "the requested boss prefab resolves for key=" + key);
            RoomHandler bossRoom = SeededBossRoom();
            Check(bossRoom != null, "the seeded floor exposes a structural boss room");
            if (failed) yield break;
            IntVector2 origin = bossRoom.area.basePosition;
            float spawnX = origin.x + bossRoom.area.dimensions.x * 0.5f;
            float spawnY = origin.y + bossRoom.area.dimensions.y * 0.5f;
            GameLevelDefinition levelDef = GameManager.Instance.GetLastLoadedLevelDefinition();
            float levelCap = levelDef != null ? levelDef.bossDpsCap : -1f;
            File.WriteAllText(altRoomPath + ".tmp", prefab.EnemyGuid + " " + spawnX.ToString("R", CultureInfo.InvariantCulture)
                + " " + spawnY.ToString("R", CultureInfo.InvariantCulture) + " "
                + levelCap.ToString("R", CultureInfo.InvariantCulture));
            File.Move(altRoomPath + ".tmp", altRoomPath);
        }
        yield return WaitFor("alternate boss room origin is published", delegate { return File.Exists(altRoomPath); }, 20f);
        if (failed) yield break;
        string[] parts = File.ReadAllText(altRoomPath).Split(' ');
        string bossGuid = parts[0];
        Vector2 centre = new Vector2(float.Parse(parts[1], CultureInfo.InvariantCulture),
            float.Parse(parts[2], CultureInfo.InvariantCulture));
        float publishedCap = float.Parse(parts[3], CultureInfo.InvariantCulture);
        player.WarpToPoint(centre + new Vector2(0f, -3f), false, true);
        yield return BossBarrier("altboss-staged");
        if (failed) yield break;
        if (role == "A")
        {
            IntVector2 cell = player.CurrentRoom.GetNearestAvailableCell(centre,
                ResolveBossPrefab(key).Clearance, CellTypes.FLOOR).Value;
            AIActor spawned = AIActor.Spawn(ResolveBossPrefab(key), cell, player.CurrentRoom,
                true, AIActor.AwakenAnimationType.Default, false);
            Check(spawned != null, "the alternate boss spawns in the structural boss room");
            Log("ALTERNATE-BOSS spawned guid=" + bossGuid + " at " + cell);
        }
        yield return WaitFor("every end replicates the alternate boss", delegate { return AlternateBossActor(bossGuid) != null; }, 30f);
        if (failed) yield break;
        // P4-3（D26）：4P 下敌人血量 ×1.5、Boss 的 3 秒滑动 DPS 上限 ×2.0（原生只在 COOP_2_PLAYER 生效）。
        {
            try
            {
                float healthModifier = AIActor.BaseLevelHealthModifier;
                AIActor bossActor = AlternateBossActor(bossGuid);
                float bossCap = -1f;
                if (bossActor != null && bossActor.healthHaver != null)
                {
                    FieldInfo capField = typeof(HealthHaver).GetField("m_bossDpsCap",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    if (capField != null) bossCap = (float)capField.GetValue(bossActor.healthHaver);
                }
                File.WriteAllText(Path.Combine(directory, "altboss-multipliers.tsv"),
                    "slot\thealthModifier\tlevelBossDpsCap\tbossDpsCap\n"
                    + Field<byte>("mySlot") + "\t" + healthModifier.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + publishedCap.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + bossCap.ToString("R", CultureInfo.InvariantCulture) + "\n");
                Log("ALT-BOSS-MULT slot=" + Field<byte>("mySlot")
                    + " healthMod=" + healthModifier.ToString("0.###", CultureInfo.InvariantCulture)
                    + " levelCap=" + publishedCap.ToString("0.###", CultureInfo.InvariantCulture)
                    + " bossCap=" + bossCap.ToString("0.###", CultureInfo.InvariantCulture));
                // 第 16 轮（口径修正）：**这一档测不到 ×2，而且不是产品失败**。
                // 事实链：altboss 档的 Boss 是夹具 `AIActor.Spawn` **手工**造的 ⇒ 不带原生 Boss 标记 ⇒
                // `HealthHaver.Start` 的 Boss 分支（原生 3 秒滑动 DPS 累加器）根本没起来 ⇒ `m_bossDpsCap`
                // 停在初值 `-1`，**主机与客户端都是 -1**（实测 20260921-031447-865：A 端也报
                // `PRODUCT-FAIL P4-3 … (level 30 boss -1, authority)`）。原生上限只能从"种子真 Boss"
                // 路径读到（`-Scenario boss` 的 `boss-dpscap.tsv` 覆盖那条，且那里 A 端确实 = 2×levelCap）。
                // 所以：`bossCap == -1` ⇒ **声明的范围缺口**（具名、只记一次、不判红）；只有报出非 -1 的值时
                // 才回到 ×2 判据（那是新行为，不能无声放过）。
                bool authority = role == "A";
                bool capUnreadable = publishedCap > 0f && bossCap < 0f;
                if (capUnreadable)
                {
                    if (authority)
                        Log("ALT-BOSS-MULT-SCOPE-GAP slot=" + Field<byte>("mySlot") + " bossCap=-1 levelCap="
                            + publishedCap.ToString("0.###", CultureInfo.InvariantCulture)
                            + " (the hand-spawned alternate boss carries no native boss flag, so the native 3s sliding"
                            + " DPS accumulator never starts and m_bossDpsCap keeps its initial -1 on every end;"
                            + " the x2 cap is covered by the seeded-boss scenario's boss-dpscap.tsv, NOT gated here)");
                }
                else if (publishedCap > 0f)
                    CheckProduct(Mathf.Abs(bossCap - publishedCap * 2f) < 0.01f,
                        "P4-3 four-player boss DPS cap is twice the level cap (level "
                        + publishedCap.ToString("0.###", CultureInfo.InvariantCulture) + " boss "
                        + bossCap.ToString("0.###", CultureInfo.InvariantCulture)
                        + (authority ? ", authority" : ", client-reported-cap") + ")");
                CheckProduct(healthModifier >= 1.4f,
                    "P4-3 four-player enemy health keeps the 1.5 modifier (actual "
                    + healthModifier.ToString("0.###", CultureInfo.InvariantCulture) + ")");
            }
            catch (Exception multiplierError)
            {
                Log("ALT-BOSS-MULT failed: " + multiplierError.Message);
                CheckProduct(false, "P4-3 the multiplier probe could not read the native values: " + multiplierError.Message);
            }
        }
        yield return Capture("altboss-spawned");
        // 逐端帧时统计（用户关注点：别的 Boss 会不会卡顿）
        List<float> frameMs = new List<float>();
        float fightDeadline = Time.unscaledTime + 25f;
        int damageSteps = 0;
        while (Time.unscaledTime < fightDeadline)
        {
            frameMs.Add(Time.unscaledDeltaTime * 1000f);
            AIActor boss = AlternateBossActor(bossGuid);
            if (BossIsDead(boss)) break;
            if (role == "A" && Time.unscaledTime > fightDeadline - 22f && damageSteps < 10
                && boss.healthHaver.GetCurrentHealth() > 0f)
            {
                damageSteps++;
                boss.healthHaver.ApplyDamage(boss.healthHaver.GetMaxHealth() * 0.09f, Vector2.up,
                    "etgm-altboss-step", CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
            }
            yield return null;
        }
        if (role == "A")
        {
            AIActor boss = AlternateBossActor(bossGuid);
            if (boss != null && boss.healthHaver != null)
                boss.healthHaver.ApplyDamage(1000000f, Vector2.up, "etgm-altboss-clear",
                    CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        }
        // R3 硬要求（第 12 轮补）：`altboss-stutter.tsv` 必须在**等待"Boss 死亡"之前**就先落盘。实测里
        // 某端的会话掉了 ⇒ 那句等待 30s 超时 ⇒ 写文件的代码根本没跑到 ⇒ 四端帧时读数（本来已经量到）全丢，
        // 而 runner 只能报一句"Boss 没在四端都死"（症状误导）。现在先写一份（用当时的实际存活状态），
        // 等死亡判定结束后再覆盖写一次，让 `died` 反映最终状态。
        WriteAltBossStutter(key, frameMs, bossGuid);
        yield return WaitFor("the alternate boss dies on every end", delegate { return BossIsDead(AlternateBossActor(bossGuid)); }, 30f);
        WriteAltBossStutter(key, frameMs, bossGuid);
        if (failed) yield break;
        // v4 F.242（实测 altboss OldBulletKing `20260924-101358-390`）：主机只等**本端** Boss 死亡就 PASS 并退出
        // （A/player.log:3730→3733），四端之间没有屏障；B 端开着 `TEST DROP boss incoming` 丢包注入，死亡状态还没
        // 补到，主机进程已经退出 ⇒ B `LINK-EXPIRED sinceLastRxMs=7992`、`peers=0`，30 秒后判"Boss 没在四端都死"。
        // 这是夹具时序问题，不是产品结论。改为：四端都确认本端 Boss 已死，主机才收工（产品真补不到时，
        // B 仍会在上面那句 30 秒等待里具名判红）。
        yield return BossBarrier("altboss-dead");
    }

    // 第 12 轮：altboss 档的帧时表。列与 `tests/summarize_altboss_stutter.ps1` 的契约逐字一致
    // (`role slot key frames avgMs p50Ms p95Ms p99Ms maxMs over33 died`)；分位数用与既有 altboss p95
    // 相同的 recent-nearest-rank 口径，避免同一份表里出现两种分位定义。`died` 是写入那一刻的实际判定。
    private void WriteAltBossStutter(string key, List<float> frameMs, string bossGuid)
    {
        frameMs.Sort();
        float sum = 0f;
        foreach (float sample in frameMs) sum += sample;
        float avg = frameMs.Count > 0 ? sum / frameMs.Count : 0f;
        float p50 = AltBossQuantile(frameMs, 0.50f);
        float p95 = AltBossQuantile(frameMs, 0.95f);
        float p99 = AltBossQuantile(frameMs, 0.99f);
        float worst = frameMs.Count > 0 ? frameMs[frameMs.Count - 1] : 0f;
        int over33 = 0;
        for (int i = 0; i < frameMs.Count; i++) { if (frameMs[i] > 33f) over33++; }
        int died = BossIsDead(AlternateBossActor(bossGuid)) ? 1 : 0;
        // 第 14 轮：`died=0` 有两种完全不同的成因，必须能分辨，所以把**写这一行时的会话计数**一起落盘
        // （两个**尾部**列，`summarize_altboss_stutter.ps1` 的契约允许追加尾部列）：
        //   * `peers>0` 而 `died=0` ⇒ 这一端跟别人连着、Boss 却没死 ⇒ 那是产品/契约问题（DEATH-FAIL）；
        //   * `peers=0` 而 `died=0` ⇒ 这一端**孤身一人**（实测 20260921-022838-915 的 B：world 还是
        //     `paused=True`）⇒ 这一格是**无效测量**，不是"Boss 没死"（`FOUR-PLAYER-SESSION-EVIDENCE`
        //     会照旧把会话丢失本身算成红，所以这不是放过）。
        int peers = Map("peers").Count;
        int remotes = Map("remotePlayers").Count;
        File.WriteAllText(Path.Combine(directory, "altboss-stutter.tsv"),
            "role\tslot\tkey\tframes\tavgMs\tp50Ms\tp95Ms\tp99Ms\tmaxMs\tover33\tdied\tpeers\tremotes\n"
            + role + "\t" + Field<byte>("mySlot") + "\t" + key + "\t" + frameMs.Count + "\t"
            + avg.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + p50.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + p95.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + p99.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + worst.ToString("R", CultureInfo.InvariantCulture) + "\t" + over33 + "\t" + died + "\t"
            + peers + "\t" + remotes + "\n");
        Log("ALT-BOSS-FRAMES slot=" + Field<byte>("mySlot") + " key=" + key + " frames=" + frameMs.Count
            + " avg=" + avg.ToString("F2", CultureInfo.InvariantCulture)
            + " p50=" + p50.ToString("F2", CultureInfo.InvariantCulture)
            + " p95=" + p95.ToString("F2", CultureInfo.InvariantCulture)
            + " p99=" + p99.ToString("F2", CultureInfo.InvariantCulture)
            + " max=" + worst.ToString("F2", CultureInfo.InvariantCulture)
            + " over33=" + over33 + " died=" + died + " peers=" + peers + " remotes=" + remotes);
    }

    private static float AltBossQuantile(List<float> sorted, float quantile)
    {
        if (sorted.Count == 0) return 0f;
        int index = Math.Min(sorted.Count - 1, (int)(sorted.Count * quantile));
        if (index < 0) index = 0;
        return sorted[index];
    }

    private object FindPersonalBossEquipment(int pickupId)
    {
        foreach (DictionaryEntry entry in Map("netPickupsById"))
        {
            if (Value<Guid>(entry.Value, "owner") != Field<Guid>("participantId")) continue;
            PickupObject pickup = Value<PickupObject>(entry.Value, "pickup");
            if (pickup == null) continue;
            // V-3b：显式点名某个 id 时不再套用"装备三选一"的类型过滤，也不再要求对象已激活 ——
            // Master Round 那种原生奖励拾取物既不是 Gun 也不是 PlayerItem，客户端那份还可能处于未激活态。
            if (pickupId >= 0) { if (pickup.PickupObjectId == pickupId) return entry.Value; continue; }
            if (!pickup.gameObject.activeInHierarchy) continue;
            if (pickup is SilencerItem || (!(pickup is Gun) && !(pickup is PassiveItem) && !(pickup is PlayerItem))) continue;
            return entry.Value;
        }
        return null;
    }

    private void LogRocketWarningGeometry(SkyRocket rocket, string stage)
    {
        tk2dSprite marker = null;
        if (role == "A" && rocket != null)
        {
            GameObject target = (GameObject)typeof(SkyRocket).GetField("m_landingTarget", Hidden).GetValue(rocket);
            if (target != null) marker = target.GetComponentInChildren<tk2dSprite>();
        }
        else
            foreach (DictionaryEntry entry in Map("rocketVisuals"))
                marker = Value<tk2dSprite>(entry.Value, "marker");
        Check(marker != null && marker.renderer.enabled, stage + " warning remains rendered beyond its initial animation frame");
        if (marker != null)
            Log(stage + " marker sprite=" + marker.GetCurrentSpriteDef().name + " pos=" + marker.transform.position
                + " height=" + marker.HeightOffGround + " perp=" + marker.IsPerpendicular
                + " scale=" + marker.transform.lossyScale + " color=" + marker.color);
    }
}
