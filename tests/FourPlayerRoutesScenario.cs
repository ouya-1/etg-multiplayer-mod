using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private const float ExitGateRadius = 2.5f;

    private IEnumerator YieldUnscaled(float seconds)
    {
        // native death cinematics can zero Time.timeScale; the gate test must
        // not depend on scaled time
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private static List<Vector2> ClearCells(RoomHandler room)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        List<Vector2> cells = new List<Vector2>();
        for (int x = room.area.basePosition.x; x < room.area.basePosition.x + room.area.dimensions.x - 1; x++)
            for (int y = room.area.basePosition.y; y < room.area.basePosition.y + room.area.dimensions.y - 1; y++)
            {
                bool clear = true;
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 2; dy++)
                        if (!data.CheckInBoundsAndValid(x + dx, y + dy)
                            || data[x + dx, y + dy].type != CellType.FLOOR) clear = false;
                if (clear && data.GetAbsoluteRoomFromPosition(new IntVector2(x, y)) == room)
                    cells.Add(new Vector2(x + 0.5f, y + 0.5f));
            }
        return cells;
    }

    private ElevatorDepartureController FindRunElevator()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
        // vanilla parks room contents under a Room_ object that stays asleep
        // until a player enters or the camera reaches it, so a placed elevator
        // is routinely inactive: enumerate scene instances, prefer active ones
        ElevatorDepartureController[] found = UnityEngine.Resources.FindObjectsOfTypeAll<ElevatorDepartureController>();
        if (!diagLogged)
        {
            diagLogged = true;
            Log("SCAN gridW=" + gm.Dungeon.data.Width + " gridH=" + gm.Dungeon.data.Height);
            try
            {
                GameLevelDefinition level = gm.GetLastLoadedLevelDefinition();
                Log("SCAN level=" + (level != null ? level.dungeonSceneName : "null")
                    + " flow=" + (level != null && level.lastSelectedFlowEntry != null
                        ? level.lastSelectedFlowEntry.flowPath : "null"));
                foreach (RoomHandler room in gm.Dungeon.data.rooms)
                    if (room.area != null && room.area.prototypeRoom != null
                        && room.area.prototypeRoom.category != PrototypeDungeonRoom.RoomCategory.NORMAL)
                        Log("SCAN room " + room.area.prototypeRoom.category + " \""
                            + room.GetRoomName() + "\" at " + room.area.basePosition
                            + " secret=" + room.IsSecretRoom);
            }
            catch (Exception e) { Log("SCAN dump failed: " + e.Message); }
        }
        ElevatorDepartureController best = null;
        foreach (ElevatorDepartureController elevator in found)
        {
            if (elevator == null || elevator.spawnTransform == null || !elevator.gameObject.scene.IsValid()) continue;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(elevator.spawnTransform.position.x),
                Mathf.FloorToInt(elevator.spawnTransform.position.y));
            bool inBounds = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y);
            RoomHandler home = inBounds ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
            Log("SCAN elevator at " + cell + " active=" + elevator.gameObject.activeInHierarchy
                + " inBounds=" + inBounds + " home=" + (home != null)
                + " secret=" + (home != null && home.IsSecretRoom));
            if (!inBounds) continue;
            if (home == null || !home.IsSecretRoom)
                if (best == null || (!best.gameObject.activeInHierarchy && elevator.gameObject.activeInHierarchy))
                    best = elevator;
        }
        return best;
    }

    private bool diagLogged;

    private static Vector2 FindAwayCell(RoomHandler room, Vector2 platform)
    {
        List<Vector2> candidates = ClearCells(room);
        candidates.Sort(delegate(Vector2 a, Vector2 b)
        {
            return (b - platform).sqrMagnitude.CompareTo((a - platform).sqrMagnitude);
        });
        foreach (Vector2 candidate in candidates)
            if ((candidate - platform).sqrMagnitude > 25f) return candidate;
        return candidates.Count > 0 ? candidates[0] : platform;
    }

    private bool RoutesFloorReady(int floor, GlobalDungeonData.ValidTilesets tileset)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null || gm.Dungeon == null
            || gm.Dungeon.data == null || gm.PrimaryPlayer.specRigidbody == null) return false;
        PlayerController player = gm.PrimaryPlayer;
        if (player.IsFalling || player.CurrentInputState != PlayerInputState.AllInput || player.IsInputOverridden
            || player.CurrentRoom == null || !gm.Dungeon.data.rooms.Contains(player.CurrentRoom)) return false;
        if (Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") != floor) return false;
        if (role != "A" && (Field<float>("followLoadTimer") >= 0f || Field<bool>("pendingStartSeen"))) return false;
        return gm.Dungeon.tileIndices.tilesetId == tileset;
    }

    private IEnumerator RunRoutesScenario()
    {
        yield return WaitFor("main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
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
        Check((int)GameManager.Instance.PrimaryPlayer.characterIdentity == Identities[Array.IndexOf(Roles, role)],
            "correct local character");
        Mark("selected");
        yield return WaitFor("all four character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("three remote players in foyer", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        Check(Map("ghosts").Count == 3, "three remote ghost objects exist in the foyer");
        Mark("foyer");
        yield return WaitFor("all four foyer acknowledgements", delegate { return AllMarked("foyer"); }, 30f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        if (role == "A")
        {
            GameManager.Instance.InitializeForRunWithSeed(438270);
            Invoke("OnSessionStartPressed");
        }

        yield return WaitFor("native floor 1", delegate { return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON); }, 60f);
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        byte slot = Field<byte>("mySlot");
        Vector2 spot;
        Check(FindFormationSpot(slot, out spot), "formation has a distinct valid ground cell");
        if (failed) yield break;
        player.WarpToPoint(spot, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        Mark("entrance-moved");
        yield return WaitFor("all entrance moves", delegate { return AllMarked("entrance-moved"); }, 30f);
        if (failed) yield break;
        float settledAfter = Time.unscaledTime + 0.4f;
        yield return WaitFor("fresh relayed positions in the entrance", delegate
        {
            return ReadyPlayers(1) && GhostsMatch(settledAfter) && Map("pendingEnemySpawns").Count == 0;
        }, 20f);
        if (failed) yield break;
        WriteState("floor1");
        Mark("floor1");
        yield return WaitFor("all floor1 checkpoints", delegate { return AllMarked("floor1"); }, 30f);
        if (failed) yield break;

        // P5-19① 地图点选传送阶段（`-etgm-maptp 1` 才跑，与 curse 的 `-etgm-lotj 1` 同一
        // opt-in 先例，默认 routes 行为逐字不变）。选在 floor1 编队落定之后、电梯门禁之前：
        // 下一阶段会把四人显式 warp 到平台/远处，因此这里把 B/A 挪进其它房间不会影响后续门。
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-maptp") == "1")
            yield return RunMapTeleportStage();
        if (failed) yield break;

        // ---- vanilla gate, phase A: a partial party never departs ----
        ElevatorDepartureController elevator = null;
        yield return WaitFor("floor 1 elevator present", delegate
        {
            elevator = FindRunElevator();
            return elevator != null && elevator.spawnTransform != null;
        }, 20f);
        if (failed) yield break;
        Vector2 platform = elevator.spawnTransform.position;
        IntVector2 platformCell = new IntVector2(Mathf.FloorToInt(platform.x), Mathf.FloorToInt(platform.y));
        GameManager gm2 = GameManager.Instance;
        RoomHandler exitRoom = gm2.Dungeon.data.GetAbsoluteRoomFromPosition(platformCell);
        Check(exitRoom != null, "the elevator platform resolves to a room");
        if (failed) yield break;
        Log("ELEVATOR platform=" + platform + " room=" + exitRoom.area.basePosition);
        Vector2 platformOffset = new Vector2((slot % 2) * 0.8f - 0.4f, (slot / 2) * 0.6f - 0.3f);
        Vector2 awayCell = FindAwayCell(exitRoom, platform);
        if (role == "A") player.WarpToPoint(platform + platformOffset, false, true);
        else player.WarpToPoint(awayCell, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        Mark("gate-partial");
        yield return WaitFor("all gate-partial positions", delegate { return AllMarked("gate-partial"); }, 30f);
        if (failed) yield break;
        yield return YieldUnscaled(8f);
        Check(Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == 1 && !GameManager.Instance.IsLoadingLevel,
            "an elevator with only one player aboard waits for the rest of the party");
        Mark("gate-blocked");
        yield return WaitFor("all gate-blocked acknowledgements", delegate { return AllMarked("gate-blocked"); }, 20f);
        if (failed) yield break;

        // ---- 反例档 A2'：三个人上台、第四个人只是**站着**在远处 ⇒ 依旧不下楼 ----
        // 这一档必须排在 A2 前面：没有它，"三站一倒能走"什么都不能证明（把人数放宽成 3 也会通过）。
        // 站位与阶段 A 相反：三名队友上平台，A 站在远处但不倒地。
        if (role == "A") player.WarpToPoint(awayCell, false, true);
        else player.WarpToPoint(platform + platformOffset, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        Mark("gate-three");
        yield return WaitFor("all gate-three positions", delegate { return AllMarked("gate-three"); }, 30f);
        if (failed) yield break;
        yield return YieldUnscaled(8f);
        Check(Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == 1 && !GameManager.Instance.IsLoadingLevel,
            "three players aboard do not depart while the fourth is merely standing off the platform");
        Mark("gate-three-blocked");
        yield return WaitFor("all gate-three-blocked acknowledgements",
            delegate { return AllMarked("gate-three-blocked"); }, 20f);
        if (failed) yield break;

        // ---- 阶段 A2：3 站 1 倒 ⇒ 四人一起换层，倒地者被带下去并复活 ----
        // 用户语义（2026-09-20）：4 人里 1 人倒地时，其余 3 人只要都在电梯上就该换层，而且倒地的
        // 那个人**跟着下去、当场复活**。倒地走真实因果而不是戳内部状态：本档让**主机**挨一发夹具
        // 种下的原生敌弹（与生命周期档 `DownLifePlayer` 同一手法，`FireIncomingShot` 只由主机开火；
        // 那一段会先把四端编队重排，所以这里自己写一段不改站位的版本）。
        // 让倒地者是主机，是因为"换层携带"的相位理由（`LifeReasonFloorLoad`=8）是**主机自己槽位**
        // 的相位，只有它能同时在四端读到；若倒的是客户端，四端只能读到 ReviveCommitted(6)。
        if (role == "A")
        {
            SpawnRoutesIncomingEnemy();
            if (failed) yield break;
            // 与生命周期档同一顺序：先松开夹具的输入钉，再补到"一发致命"的血量，让产品自己的
            // 倒地输入锁（CoopDownInput）成为唯一的输入状态。
            player.ClearInputOverride("etgm-four-test");
            player.healthHaver.Armor = 0f;
            player.healthHaver.ForceSetCurrentHealth(0.5f);
        }
        yield return WaitFor("the downing target's native hit protection has expired", delegate
        {
            return role != "A" || (player.healthHaver.IsVulnerable
                && !player.spriteAnimator.QueryInvulnerabilityFrame() && !player.IsEthereal);
        }, 8f);
        if (failed) yield break;
        Mark("gate-downed-ready");
        yield return WaitFor("all gate-downed-ready positions",
            delegate { return AllMarked("gate-downed-ready"); }, 20f);
        if (failed) yield break;
        if (role == "A") FireIncomingShot("A", 0);
        yield return WaitFor("a native enemy projectile downs the host on the authority", delegate
        {
            object life = Map("coopLives")[0];
            return life != null && Value<bool>(life, "downed") && Value<int>(life, "deaths") == 1
                && (int)Value<byte>(life, "phase") == 1 && (int)Value<byte>(life, "reason") == 1;
        }, 15f);
        if (failed) yield break;
        if (role == "A")
        {
            Check(Field<bool>("localDowned") && player.healthHaver.IsDead && player.IsInputOverridden,
                "the downed host is really down and its own input is locked");
            Check(((Vector2)player.transform.position - platform).sqrMagnitude > ExitGateRadius * ExitGateRadius,
                "the downed body really lies off the platform (distance="
                + Number(((Vector2)player.transform.position - platform).magnitude) + " > " + ExitGateRadius + ")");
        }
        Mark("gate-downed");
        yield return WaitFor("all gate-downed acknowledgements", delegate { return AllMarked("gate-downed"); }, 20f);
        if (failed) yield break;
        // 门禁自己的观测映射（`EtgMultiplayerExits.cs:114-120`）：倒地席位仍是在线的，但不阻塞；
        // 站着的那三位仍然阻塞。这就是"倒地者不参与"这条口径在四端各自的读数。
        Vector2 observedPoint;
        bool observedBlocking;
        bool observedConnected;
        ObserveExitSlot(0, out observedPoint, out observedBlocking, out observedConnected);
        Check(observedConnected && !observedBlocking,
            "the gate counts the downed host slot as connected but not blocking (blocking=" + observedBlocking
            + " point=" + observedPoint + ")");
        if (role != "A")
        {
            byte own = Field<byte>("mySlot");
            ObserveExitSlot(own, out observedPoint, out observedBlocking, out observedConnected);
            Check(observedConnected && observedBlocking,
                "a standing teammate is still blocking (slot " + own + " point=" + observedPoint + ")");
        }
        // 换层等待前松开夹具的输入钉（它把 CurrentInputState 钉成 NoInput，而 floor-ready 判据把
        // NoInput 当作"这一层还没安顿好"）；玩家零输入，站位不会变。
        player.ClearInputOverride("etgm-four-test");
        yield return WaitFor("unanimous departure with one downed teammate aboard", delegate
        {
            return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON);
        }, 90f);
        if (failed) yield break;
        // 复活（换层携带）：权威记录里这次死亡已被提交为换层携带，并且记着"被哪一层带下去"。
        yield return WaitFor("the floor carry reaches every end as a committed revival", delegate
        {
            return !LifeDown("A") && LifeDeaths("A") == 1 && LifeRevivedDeaths("A") == 1
                && LifeReason("A") == 8 && Value<int>(Map("coopLives")[0], "reviveFloor") == 2;
        }, 15f);
        if (failed) yield break;
        if (role == "A")
            yield return WaitFor("the carried body is really back on its feet on the new floor", delegate
            {
                PlayerController revived = GameManager.Instance.PrimaryPlayer;
                return !Field<bool>("localDowned") && revived != null && !revived.healthHaver.IsDead
                    && revived.healthHaver.GetCurrentHealth() >= 1f
                    && revived.CurrentInputState == PlayerInputState.AllInput && !revived.IsInputOverridden
                    && Field<long>("coopReviveRetries") == 0L;
            }, 15f);
        if (failed) yield break;
        Mark("gate-carried");
        yield return WaitFor("all gate-carried acknowledgements", delegate { return AllMarked("gate-carried"); }, 20f);
        if (failed) yield break;
        yield return RoutesFloorCheckpoint(slot, 2, "floor2", "floor 2");
        if (failed) yield break;

        // ---- 阶段 B：全员（倒地者已随换层被救起）在台上 ⇒ 再换一层 ----
        // 原来这一档就是 floor 1 → floor 2 的那次换层，A2 已经占用了那一次，于是它挪到
        // floor 2 → floor 3：既保住"四个人都在台上就跑"的端到端证据，又证明**被换层救起的人
        // 重新是正常参与者**（他能再站上电梯、再跟着走一层）。
        PlayerController boarding = GameManager.Instance.PrimaryPlayer;
        boarding.ClearInputOverride("etgm-four-test");
        yield return WaitFor("floor 2 elevator present", delegate
        {
            elevator = FindRunElevator();
            return elevator != null && elevator.spawnTransform != null;
        }, 20f);
        if (failed) yield break;
        Vector2 platformTwo = elevator.spawnTransform.position;
        Log("ELEVATOR2 platform=" + platformTwo + " role=" + role);
        boarding.WarpToPoint(platformTwo + platformOffset, false, true);
        boarding.specRigidbody.Velocity = Vector2.zero;
        Mark("gate-full");
        yield return WaitFor("all players aboard the floor 2 elevator",
            delegate { return AllMarked("gate-full"); }, 30f);
        if (failed) yield break;
        yield return WaitFor("unanimous elevator departure into the native third floor", delegate
        {
            return RoutesFloorReady(3, GlobalDungeonData.ValidTilesets.MINEGEON);
        }, 90f);
        if (failed) yield break;
        yield return RoutesFloorCheckpoint(slot, 3, "floor3", "floor 3");
        if (failed) yield break;
        Mark("routes-complete");
        yield return WaitFor("all four completions", delegate { return AllMarked("routes-complete"); }, 20f);
    }

    // 到达某一层后的标准检查点：编队落位 -> 位置/幽灵收敛 -> WriteState -> 截图 -> 四端会合。
    // floor 2 与 floor 3 用的是同一份，避免把同一段逐字复制两遍（stage 同时是落盘文件名与 Mark 名）。
    private IEnumerator RoutesFloorCheckpoint(byte slot, int floor, string stage, string label)
    {
        PlayerController arrived = GameManager.Instance.PrimaryPlayer;
        arrived.SetInputOverride("etgm-four-test");
        Vector2 spot;
        Check(FindFormationSpot(slot, out spot), label + " formation has a distinct valid ground cell");
        if (failed) yield break;
        arrived.WarpToPoint(spot, false, true);
        arrived.specRigidbody.Velocity = Vector2.zero;
        Mark(stage + "-moved");
        yield return WaitFor("all " + label + " moves", delegate { return AllMarked(stage + "-moved"); }, 30f);
        if (failed) yield break;
        float settled = Time.unscaledTime + 0.4f;
        yield return WaitFor("fresh relayed positions on " + label, delegate
        {
            return ReadyPlayers(floor) && GhostsMatch(settled) && Map("pendingEnemySpawns").Count == 0;
        }, 20f);
        if (failed) yield break;
        HealthScalingWitness(stage);
        WriteState(stage);
        yield return Capture(stage);
        Mark(stage);
        yield return WaitFor("all " + label + " checkpoints", delegate { return AllMarked(stage); }, 30f);
    }

    // W-4（缺口清单）：把"逐层血量倍率"变成**每端可比的读数**（不改任何产品代码）。
    // 依据（A 级）：`decompiled/AIActor.cs:388-400` —— 敌人的最大生命 =
    //   基础值 × (2P 合作倍率 `COOP_ENEMY_HEALTH_MULTIPLIER`，仅当 `CurrentGameType == COOP_2_PLAYER`)
    //          × 层定义倍率 `GameManager.Instance.GetLastLoadedLevelDefinition().enemyHealthMultiplier`
    // 这里把这两个乘数、当前 tileset 与层计数原样读出来：**四端必须逐字相同**，且**跨层必须跟着变**。
    private void HealthScalingWitness(string stage)
    {
        string tileset = "n/a";
        string level = "n/a";
        string coop = "n/a";
        string floorCounter = "n/a";
        try
        {
            if (GameManager.Instance != null && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.tileIndices != null)
                tileset = GameManager.Instance.Dungeon.tileIndices.tilesetId.ToString();
            GameLevelDefinition definition = GameManager.Instance.GetLastLoadedLevelDefinition();
            if (definition != null)
                level = definition.enemyHealthMultiplier.ToString("0.####", CultureInfo.InvariantCulture);
            coop = GameManager.Instance.COOP_ENEMY_HEALTH_MULTIPLIER.ToString("0.####", CultureInfo.InvariantCulture);
            floorCounter = Field<int>("hostFloorCounter").ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error) { Log("HPSCALE read failed: " + error.GetType().Name); }
        Log("HPSCALE stage=" + stage + " role=" + role + " tileset=" + tileset + " floorCounter=" + floorCounter
            + " levelMult=" + level + " coopMult=" + coop);
    }

    // 门禁的观测映射（`EtgMultiplayerExits.cs:114-120` 的私有实例方法）：夹具读产品自己的读数，
    // 而不是在测试里把"在线且没倒地"再写一遍。
    private void ObserveExitSlot(int slot, out Vector2 point, out bool blocking, out bool connected)
    {
        object[] args = new object[] { slot, Vector2.zero, false, false };
        typeof(EtgMultiplayerPlugin).GetMethod("ExitObserveSlot", Hidden).Invoke(mod, args);
        point = (Vector2)args[1];
        blocking = (bool)args[2];
        connected = (bool)args[3];
    }

    // 原生弹丸的来源：与 vitals / lifecycle 两档同一手法（`FourPlayerVitalsScenario.cs:44-53`）——
    // routes 档没有战斗阶段，所以在这里自己种一个不动、不开枪的 Bullet Kin 给 `FireIncomingShot` 用。
    private void SpawnRoutesIncomingEnemy()
    {
        if (incomingEnemy != null) return;
        Vector2 position;
        Check(FindFormationSpot(5, out position), "the downing projectile has a clear source cell");
        if (failed) return;
        incomingEnemy = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(CombatEnemyGuid), position,
            GameManager.Instance.Dungeon.data.Entrance, false, AIActor.AwakenAnimationType.Default, false);
        incomingEnemy.enabled = false;
        incomingEnemy.behaviorSpeculator.enabled = false;
        incomingEnemy.aiShooter.enabled = false;
        incomingEnemy.bulletBank.enabled = false;
        incomingEnemy.State = AIActor.ActorState.Normal;
        incomingEnemy.IsGone = false;
    }
}
