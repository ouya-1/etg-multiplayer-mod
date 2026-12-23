// #91 pilot：真实专属 boss 房（Wallmonger / HOLLOW）「门口集结 → 产品握手进房 → 原生 intro → 真实战斗 →
// 原生 HealthHaver 逐帧小剂量击杀」的 tests-only 驱动（partial RealPlayProbe）。
//
// 与 boss-presentation-wallmonger（合成 arena + 显式 TriggerSequence）的区别只有场地与进入方式：
// 房间由游戏自己生成（钉 BossManager.PriorFloorSelectedBossRoom），进入由产品集合门完成（GetBossAssembly），
// 击杀由真实伤害链完成（每帧 health 的 5%，一次性归零会跳过死亡中间态、kill cam 判据会假）。
//
// 红线：钉不出房 → UNCOVERED(fixture:room-not-pinnable) 并停；集结/boarding 失败 → INVALID(boss-assembly:*)；
// 不 WarpToPoint 进房、不直接调 outro/death、不取消伤害/碰撞。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BossPresentationWallmongerRoomInstance = "boss-presentation-wallmonger-room";
    private const string BossPresentationWallmongerRoomCase = "boss-presentation/wallmonger-room";
    private const string BossPresentationWallmongerRoomBossGuid = "f3b04a067a65492f8b279130323b41f0";
    private const float BossPresentationWallmongerRoomKillFraction = 0.05f;
    // Overall deadline and per-stage budgets (Lead option C): a stage timeout is recorded as
    // UNOBSERVED(stage-timeout:<stage>) and never turns the whole window red by itself.
    // FIX6: target floor / boss room are launch parameters (default stays the Wallmonger floor).
    private int BossPresentationWallmongerRoomTargetFloor
    {
        get { int value; return int.TryParse(Arg("-etgm-boss-room-entry-target-floor") ?? "4", out value) ? value : 4; }
    }

    private string BossPresentationWallmongerRoomBossHint
    {
        get { return Arg("-etgm-boss-room-entry-boss-hint") ?? string.Empty; }
    }

    private float BossPresentationWallmongerRoomOverallBudget
    {
        get { float value; return float.TryParse(Arg("-etgm-boss-room-entry-budget") ?? "600", out value) ? value : 600f; }
    }

    private GlobalDungeonData.ValidTilesets BossPresentationWallmongerRoomTargetTileset
    {
        get
        {
            int floor = BossPresentationWallmongerRoomTargetFloor;
            if (floor <= 1) return GlobalDungeonData.ValidTilesets.CASTLEGEON;
            if (floor == 2) return GlobalDungeonData.ValidTilesets.GUNGEON;
            if (floor == 3) return GlobalDungeonData.ValidTilesets.MINEGEON;
            return GlobalDungeonData.ValidTilesets.CATACOMBGEON;
        }
    }

    private string bossPresentationWallmongerRoomLastSkippedFloor = "-";

    // ---- 1a: native descend (ported, pilot-private; the stutter/routes classes are not touched) ----
    private bool bossRoomElevatorDiagLogged;

    private ElevatorDepartureController BossPresentationWallmongerRoomFindElevator()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
        ElevatorDepartureController[] found = Resources.FindObjectsOfTypeAll<ElevatorDepartureController>();
        if (!bossRoomElevatorDiagLogged)
        {
            bossRoomElevatorDiagLogged = true;
            BossPresentationWallmongerRoomLogBoth("descend scan elevators=" + (found == null ? 0 : found.Length));
        }
        ElevatorDepartureController best = null;
        if (found == null) return null;
        for (int i = 0; i < found.Length; i++)
        {
            ElevatorDepartureController elevator = found[i];
            if (elevator == null || elevator.spawnTransform == null || !elevator.gameObject.scene.IsValid()) continue;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(elevator.spawnTransform.position.x),
                Mathf.FloorToInt(elevator.spawnTransform.position.y));
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) continue;
            RoomHandler home = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (home == null || !home.IsSecretRoom)
                if (best == null || (!best.gameObject.activeInHierarchy && elevator.gameObject.activeInHierarchy))
                    best = elevator;
        }
        return best;
    }

    private int BossPresentationWallmongerRoomFloorCounter()
    {
        try { return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"); }
        catch (Exception) { return -1; }
    }

    private string BossPresentationWallmongerRoomElevatorState(ElevatorDepartureController elevator)
    {
        try
        {
            FieldInfo field = typeof(ElevatorDepartureController).GetField("m_isArrived",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return "unknown";
            object value = field.GetValue(elevator);
            return value == null ? "null" : value.ToString();
        }
        catch (Exception) { return "unknown"; }
    }

    private IEnumerator BossPresentationWallmongerRoomDescend()
    {
        // floor-progression 在场时，它才是唯一的换层驱动（FI-020 白名单）。此时 pilot 再自己踩电梯
        // 只会和它抢同一次推进：窗口 `_91pilot3` A 端 pilot 在 t=218.9 把楼层推到 2，progression
        // 紧接着在 t=229.0 报同一次 floor 2；B 端 pilot 找电梯失败（t=37.3），却照样被 progression
        // 带到了 floor 5。所以有 progression 时不跑这段，直接交给它。
        if (string.Equals(Arg("-etgm-floor-progression"), "true", StringComparison.OrdinalIgnoreCase))
        {
            bossPresentationWallmongerRoomTransport = "descend:floor-progression";
            BossPresentationWallmongerRoomLogBoth("transport=descend:floor-progression (the progression driver owns floor advance)");
            yield break;
        }
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null)
        {
            BossPresentationWallmongerRoomFail("INVALID(fixture:transport-not-native:no-player)");
            bossPresentationWallmongerRoomFinished = true;
            yield break;
        }
        ElevatorDepartureController elevator = null;
        // 客机可能早于本层加载完成（窗口 `_91pilot3` B 端 t=17.3 s 开始找，37.3 s 判 elevator-missing，
        // 而主机直到 t=55 s 才起来）。等的应该是「楼层就绪」，不是固定秒数——所以先等玩家所在层就绪，
        // 再在同一个界内找电梯。界与 gather 预算一致，不新增时限语义。
        float findUntil = Time.realtimeSinceStartup + BossPresentationWallmongerRoomGatherBudget;
        while (elevator == null && Time.realtimeSinceStartup < findUntil)
        {
            elevator = BossPresentationWallmongerRoomFindElevator();
            if (elevator != null && elevator.spawnTransform != null) break;
            elevator = null;
            if (BossPresentationWallmongerRoomArmWanted()) RealPlayBossRoomEntry.Arm(bossPresentationWallmongerRoomPinned, ref bossPresentationWallmongerRoomArmWrites);
            BossPresentationWallmongerRoomBaselineObserve(BossPresentationWallmongerRoomCurrentFloor());
            yield return null;
        }
        if (elevator == null || elevator.spawnTransform == null)
        {
            BossPresentationWallmongerRoomLogBoth("transport=descend:warp-elevator result=no-elevator");
            BossPresentationWallmongerRoomFail("INVALID(fixture:transport-not-native:elevator-missing)");
            bossPresentationWallmongerRoomFinished = true;
            BossPresentationWallmongerRoomEvidence();
            yield break;
        }
        int before = BossPresentationWallmongerRoomFloorCounter();
        int slot = 0;
        try { slot = (int)Field<byte>("mySlot"); } catch (Exception) { slot = 0; }
        Vector2 offset = new Vector2((slot % 2) * 0.8f - 0.4f, (slot / 2) * 0.6f - 0.3f);
        Vector2 platform = (Vector2)elevator.spawnTransform.position;
        player.ClearInputOverride("etgm-wallmonger-room");
        player.WarpToPoint(platform + offset, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        // 等电梯自己走到 Ready（原生 COOP 门要求所有活着的玩家都在 trigger 里）。
        // 旧写法直接进 75 s 计时，不区分「电梯还没到」和「电梯到了但不走」：窗口 `_91pilot1/2`
        // 在 t≈70 s 就已经读到 state=Ready，却仍一路等到窗口结束才判 descend-not-counted。
        // 这里把两段分开：先等 Ready，再离开 trigger / 回到平台重试，最后才用电梯自己的 DoDeparture()。
        float arrivalUntil = Time.realtimeSinceStartup + 40f;
        while (Time.realtimeSinceStartup < arrivalUntil
            && BossPresentationWallmongerRoomElevatorState(elevator) != "Ready"
            && BossPresentationWallmongerRoomFloorCounter() <= before)
        {
            if (BossPresentationWallmongerRoomArmWanted()) RealPlayBossRoomEntry.Arm(bossPresentationWallmongerRoomPinned, ref bossPresentationWallmongerRoomArmWrites);
            BossPresentationWallmongerRoomBaselineObserve(BossPresentationWallmongerRoomCurrentFloor());
            yield return null;
        }
        BossPresentationWallmongerRoomLogBoth("descend elevator state=" + BossPresentationWallmongerRoomElevatorState(elevator)
            + " platform=" + platform + " before=" + before);
        int attempts = 0;
        float departUntil = Time.realtimeSinceStartup + 90f;
        float retryAt = Time.realtimeSinceStartup + 8f;
        while (Time.realtimeSinceStartup < departUntil
            && BossPresentationWallmongerRoomFloorCounter() <= before)
        {
            if (Time.realtimeSinceStartup >= retryAt && attempts < 4)
            {
                attempts++;
                // 离开 trigger 再回来：原生 departure 触发器要重新看到玩家进入。
                Vector2 away = platform + new Vector2(attempts % 2 == 0 ? 7f : -7f, 0f);
                BossPresentationWallmongerRoomLogBoth("descend platform-trigger retry=" + attempts
                    + " state=" + BossPresentationWallmongerRoomElevatorState(elevator));
                player.WarpToPoint(away, false, true);
                yield return null;
                yield return null;
                player.WarpToPoint(platform + offset, false, true);
                player.specRigidbody.Velocity = Vector2.zero;
                retryAt = Time.realtimeSinceStartup + 8f;
            }
            if (BossPresentationWallmongerRoomArmWanted()) RealPlayBossRoomEntry.Arm(bossPresentationWallmongerRoomPinned, ref bossPresentationWallmongerRoomArmWrites);
            BossPresentationWallmongerRoomBaselineObserve(BossPresentationWallmongerRoomCurrentFloor());
            if (!GameManager.Instance.IsLoadingLevel && BossPresentationWallmongerRoomFloorCounter() > before) break;
            yield return null;
        }
        if (BossPresentationWallmongerRoomFloorCounter() <= before && role == "A")
        {
            // 电梯自己的公开出发方法（仍是这台原生电梯、仍是它自己的 DelayedLoadNextLevel），
            // 不是 tests-only 的 LoadLevel。只主机侧调用：#84 同族入口同一个做法。
            BossPresentationWallmongerRoomLogBoth("platform-trigger did not advance; calling the elevator's own DoDeparture()");
            elevator.DoDeparture();
            float counterUntil = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < counterUntil
                && BossPresentationWallmongerRoomFloorCounter() <= before)
            {
                BossPresentationWallmongerRoomBaselineObserve(BossPresentationWallmongerRoomCurrentFloor());
                yield return null;
            }
        }
        int after = BossPresentationWallmongerRoomFloorCounter();
        BossPresentationWallmongerRoomLogBoth("transport=descend:warp-elevator before=" + before + " after=" + after
            + " elevator=" + (elevator != null ? "found" : "missing"));
        if (after <= before)
        {
            BossPresentationWallmongerRoomFail("INVALID(fixture:transport-not-native:descend-not-counted)");
            bossPresentationWallmongerRoomFinished = true;
            BossPresentationWallmongerRoomEvidence();
            yield break;
        }
        bossPresentationWallmongerRoomTransport = "descend:warp-elevator";
    }

    private bool BossPresentationWallmongerRoomArmWanted()
    {
        return !BossPresentationWallmongerRoomBaselineMode && bossPresentationWallmongerRoomPinned != null;
    }

    private string bossPresentationWallmongerRoomTransport = "none";

    // 1b: hold-floor equivalent (floor counter reached target AND the boss room is placed) with a
    // bounded budget; never a fixed sleep.
    private IEnumerator BossPresentationWallmongerRoomHoldFloor()
    {
        int target = BossPresentationWallmongerRoomTargetFloor;
        // 这一段等的是**整个多楼层推进**，不是单层集结：pilot 自己那次 descend 只挪一层，
        // 剩下的层由 floor-progression 驱动走完（窗口 `_91pilot3` 实测 floor 4 在 t=623 s、
        // pilot 于 t=55 s 启动 ⇒ 需要 568 s）。用 180 s 的 gather 预算必然提前判 floor-not-ready。
        // 改成用整体预算：它是同一个窗口的上界，不引入新的时限语义。
        float until = Time.realtimeSinceStartup + BossPresentationWallmongerRoomOverallBudget;
        bool ready = false;
        while (!ready && Time.realtimeSinceStartup < until)
        {
            if (BossPresentationWallmongerRoomArmWanted())
                RealPlayBossRoomEntry.Arm(bossPresentationWallmongerRoomPinned, ref bossPresentationWallmongerRoomArmWrites);
            ready = BossPresentationWallmongerRoomFloorCounter() >= target
                && BossPresentationWallmongerRoomCurrentFloor() == target
                && BossPresentationWallmongerRoomBossRoomPlaced();
            if (!ready) yield return null;
        }
        BossPresentationWallmongerRoomLogBoth("hold-floor floor=" + BossPresentationWallmongerRoomFloorCounter()
            + " current=" + BossPresentationWallmongerRoomCurrentFloor() + " ready=" + (ready ? 1 : 0)
            + " armedFrames=" + bossPresentationWallmongerRoomArmWrites);
        if (!ready)
        {
            BossPresentationWallmongerRoomUncovered("UNOBSERVED(fixture:floor-not-ready)",
                "target=" + target + " counter=" + BossPresentationWallmongerRoomFloorCounter());
            BossPresentationWallmongerRoomFail("INVALID(fixture:floor-not-ready)");
            bossPresentationWallmongerRoomFinished = true;
            BossPresentationWallmongerRoomEvidence();
        }
    }

    private string BossPresentationWallmongerRoomForbiddenTransport()
    {
        string progression = Arg("-etgm-floor-progression");
        string startFloor = Arg("-etgm-progression-start-floor");
        int parsed;
        bool jumped = startFloor != null && int.TryParse(startFloor, out parsed) && parsed > 1;
        if (string.Equals(progression, "true", StringComparison.OrdinalIgnoreCase) || jumped)
            return "INVALID(fixture:transport-not-native:floor-progression-or-start-floor)";
        return "none";
    }

    private bool BossPresentationWallmongerRoomBossRoomPlaced()
    {
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.data == null) return false;
            for (int i = 0; i < dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = dungeon.data.rooms[i];
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    private static string ResolveBasisOf(string resolveHow)
    {
        if (string.IsNullOrEmpty(resolveHow)) return "none";
        int at = resolveHow.IndexOf("resolveBasis=", StringComparison.Ordinal);
        if (at < 0) return "none";
        string rest = resolveHow.Substring(at + "resolveBasis=".Length);
        int space = rest.IndexOf(' ');
        return space < 0 ? rest : rest.Substring(0, space);
    }
    private int bossPresentationWallmongerRoomAuditedFloor = -1;
    private bool BossPresentationWallmongerRoomBaselineMode
    {
        get { return (Arg("-etgm-boss-room-entry-mode") ?? string.Empty) == "baseline"; }
    }
    private int bossPresentationWallmongerRoomBaselineLastFloor = -1;
    private int bossPresentationWallmongerRoomBaselineWaitFloor = -1;
    private bool bossPresentationWallmongerRoomAbortedByOrder;

    private static readonly string[] BossPresentationWallmongerRoomBaselineRooms =
        new string[] { "GatlingGullRoom05", "MeduziRoom01" };

    // Phase A instrumentation (#91/FI-022): one BOSS-SELECT line per floor boundary with the value the
    // game itself selected. The write source is "external" by construction: this mode never arms.
    // FIX10: a boss room can only be read after the target floor has finished generating. The four
    // earlier windows proved the floor fingerprint itself is stable (268572BE), so a read at t=19 s is a
    // fixture defect, not seed drift.
    private bool BossPresentationWallmongerRoomNativeFloorReady(int floor)
    {
        if (floor <= 0) return false;
        if (BossPresentationWallmongerRoomFloorCounter() < floor) return false;
        if (BossPresentationWallmongerRoomCurrentFloor() != floor) return false;
        return BossPresentationWallmongerRoomBossRoomPlaced();
    }

    private string BossPresentationWallmongerRoomBossRoomName()
    {
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.data == null) return null;
            for (int i = 0; i < dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = dungeon.data.rooms[i];
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) continue;
                return room.GetRoomName();
            }
        }
        catch (Exception) { }
        return null;
    }

    private void BossPresentationWallmongerRoomBaselineObserve(int floor)
    {
        if (floor <= 0 || floor == bossPresentationWallmongerRoomBaselineLastFloor) return;
        // 这段是**被动基线**（Phase A，`-etgm-boss-room-entry-mode baseline`）的判据：不 arm、不改房，
        // 只核对本种子各层的默认 Boss 房是否仍是 GatlingGullRoom05 / MeduziRoom01。
        //
        // pin 模式下它必须跳过：pin 成功恰恰意味着房名**偏离**基线，拿默认名去比会把
        // 「钉房生效」判成 `INVALID(fixture:seed-baseline-diverged)`。窗口 `_91pilot3` 就是这样——
        // `resolve-before-descend` 提前解析后 floor 1 的 Boss 房真的被钉成 `DemonWallRoom01`，
        // 紧接着这一行把它当成了种子漂移。
        if (!BossPresentationWallmongerRoomBaselineMode) return;
        if (!BossPresentationWallmongerRoomNativeFloorReady(floor))
        {
            if (floor != bossPresentationWallmongerRoomBaselineWaitFloor)
            {
                bossPresentationWallmongerRoomBaselineWaitFloor = floor;
                BossPresentationWallmongerRoomLogBoth("boss-select-wait floor=" + floor + " reason=floor-not-ready");
            }
            return;
        }
        bossPresentationWallmongerRoomBaselineLastFloor = floor;
        string name = BossPresentationWallmongerRoomBossRoomName();
        string guid = "-", tileset = "-";
        string problem = null;
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon != null && dungeon.tileIndices != null) tileset = dungeon.tileIndices.tilesetId.ToString();
            // FIX12: `name`/`guid` 早已由上一行的 `BossPresentationWallmongerRoomBossRoomName()` 读出来，
            // 这里原本再写一次 `name = "-"` 是因为早期没有那个 helper（注释记的 CS1061）。
            // 结果是被动基线下每层都强制变成 "-"，`seed-baseline` 检查因此恒判 diverged ——
            // 窗口 `_91perf4`：`BOSS-SELECT floor=1 stage=after name=- tileset=CASTLEGEON` 紧跟着
            // `INVALID(fixture:seed-baseline-diverged) expected=GatlingGullRoom05 actual=-`。
            // 那个 helper 就在本函数上方（`:249`），这里删掉覆盖即可；读不到时它自己返回 null，
            // 下面的 `IsNullOrEmpty` 仍会走 FIX11-4 的 read-path 判定。
            guid = "-";
        }
        catch (Exception error) { problem = error.Message; }
        BossPresentationWallmongerRoomLogBoth("BOSS-SELECT floor=" + floor + " stage=after name=" + name
            + " guid=" + guid + " tileset=" + tileset + " source=external"
            + (problem == null ? "" : " error=" + problem));
        int expected = floor - 1;
        if (string.IsNullOrEmpty(name))
        {
            // FIX11-4: the floor reported ready (counter + tileset + boss room placed) yet the name is
            // unreadable -> that is a read-path defect, not "not ready".
            BossPresentationWallmongerRoomUncovered("INVALID(fixture:boss-select-read-path)", "floor=" + floor);
            bossPresentationWallmongerRoomProblem = "INVALID(fixture:boss-select-read-path)";
            BossPresentationWallmongerRoomEvidence();
            bossPresentationWallmongerRoomFinished = true;
            return;
        }
        if (expected >= 0 && expected < BossPresentationWallmongerRoomBaselineRooms.Length
            && name != BossPresentationWallmongerRoomBaselineRooms[expected])
        {
            BossPresentationWallmongerRoomUncovered("INVALID(fixture:seed-baseline-diverged)",
                "floor=" + floor + " expected=" + BossPresentationWallmongerRoomBaselineRooms[expected] + " actual=" + name);
            bossPresentationWallmongerRoomProblem = "INVALID(fixture:seed-baseline-diverged)";
            BossPresentationWallmongerRoomEvidence();
            bossPresentationWallmongerRoomFinished = true;
        }
    }
    private string bossPresentationWallmongerRoomPlanSource = "local";

    private void BossPresentationWallmongerRoomLogBoth(string line)
    {
        Log("WALLMONGER-ROOM " + line);
        Logger.LogInfo("WALLMONGER-ROOM " + line);
    }

    private int BossPresentationWallmongerRoomCurrentFloor()
    {
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon != null && dungeon.tileIndices != null)
            {
                GlobalDungeonData.ValidTilesets tileset = dungeon.tileIndices.tilesetId;
                if (tileset == GlobalDungeonData.ValidTilesets.CASTLEGEON) return 1;
                if (tileset == GlobalDungeonData.ValidTilesets.GUNGEON) return 2;
                if (tileset == GlobalDungeonData.ValidTilesets.MINEGEON) return 3;
                if (tileset == GlobalDungeonData.ValidTilesets.CATACOMBGEON) return 4;
            }
        }
        catch (Exception) { }
        return 0;
    }
    private const float BossPresentationWallmongerRoomGatherBudget = 180f;
    private const float BossPresentationWallmongerRoomIntroBudget = 120f;
    private const float BossPresentationWallmongerRoomKillBudget = 180f;

    private bool BossPresentationWallmongerRoomMode
    {
        get { return string.Equals(Arg("-etgm-boss-room-entry"), BossPresentationWallmongerRoomInstance, StringComparison.Ordinal); }
    }

    private string bossPresentationWallmongerRoomStage = "resolve";
    private float bossPresentationWallmongerRoomStarted;
    private PrototypeDungeonRoom bossPresentationWallmongerRoomPinned;
    private string bossPresentationWallmongerRoomResolveHow = "-";
    private int bossPresentationWallmongerRoomArmWrites;
    private RoomHandler bossPresentationWallmongerRoomRoom;
    private BossRoomFingerprint bossPresentationWallmongerRoomFingerprint;
    private string bossPresentationWallmongerRoomAuditHow = "-";
    private int bossPresentationWallmongerRoomAudited;
    private int bossPresentationWallmongerRoomFingerprintEqual;
    private BossRoomGatherResult bossPresentationWallmongerRoomGather = new BossRoomGatherResult();
    private int bossPresentationWallmongerRoomBoardings;
    private int bossPresentationWallmongerRoomObscuredFrames;
    private int bossPresentationWallmongerRoomInvalidBossAssembly;
    private int bossPresentationWallmongerRoomIntroStartFrame = -1;
    private int bossPresentationWallmongerRoomIntroEndFrame = -1;
    private int bossPresentationWallmongerRoomClientBossIntroFrames;
    private readonly List<int> bossPresentationWallmongerRoomClientIntroSprites = new List<int>();
    private readonly List<int> bossPresentationWallmongerRoomClientPhases = new List<int>();
    private int bossPresentationWallmongerRoomX70Flags;
    private int bossPresentationWallmongerRoomBossHealthZeroFrame = -1;
    private int bossPresentationWallmongerRoomDeathChainSeen;
    private int bossPresentationWallmongerRoomKillCamSeen;
    private int bossPresentationWallmongerRoomBossDamageTicks;
    private int bossPresentationWallmongerRoomObscuredCount;
    private readonly List<Dictionary<string, object>> bossPresentationWallmongerRoomCameraRows = new List<Dictionary<string, object>>();
    private string BossPresentationWallmongerRoomCameraView
    {
        get { return Arg("-etgm-camera-view") ?? "room"; }
    }

    // FI-017: cameraView is the test identity; cameraBasis is the frame's real camera (room vs product-native);
    // the two are never merged. Denied reason comes from the product fixture's own gate.
    private void BossPresentationWallmongerRoomSamplePhase(string phase)
    {
        try
        {
            string shotDir = Path.Combine(output, "screenshots");
            Directory.CreateDirectory(shotDir);
            CaptureProbeScreenshot(Path.Combine(shotDir, phase + ".png"));
        }
        catch (Exception shotError) { Log("WALLMONGER-ROOM screenshot " + phase + " failed: " + shotError.Message); }
        CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
        bool roomAllowed = controller != null && ProbeRoomCameraAllowed(controller);
        string denied = controller != null && !roomAllowed ? ProbeRoomCameraDeniedReason(controller) : "-";
        Camera camera = controller == null ? null : controller.Camera;
        int bossIn = 0, playersIn = 0, projectilesIn = 0, offscreen = 0;
        if (camera != null)
        {
            AIActor boss = BossPresentationWallmongerRoomFindBoss();
            if (boss != null) { if (InViewport(camera, boss.transform.position)) bossIn = 1; else offscreen++; }
            PlayerController[] players = GameManager.Instance.AllPlayers;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null) continue;
                if (InViewport(camera, players[i].CenterPosition)) playersIn++; else offscreen++;
            }
            var shots = StaticReferenceManager.AllProjectiles;
            if (shots != null)
                for (int i = 0; i < shots.Count; i++)
                {
                    Projectile shot = shots[i];
                    if (shot == null || !shot.isActiveAndEnabled) continue;
                    if (InViewport(camera, shot.transform.position)) projectilesIn++; else offscreen++;
                }
        }
        bossPresentationWallmongerRoomCameraRows.Add(ChancebulonObject(
            "phase", phase,
            "cameraView", BossPresentationWallmongerRoomCameraView,
            "cameraBasis", roomAllowed ? "room" : "product-native",
            "cameraDeniedReason", denied,
            "bossInViewport", bossIn, "playersInViewport", playersIn,
            "projectilesInViewport", projectilesIn, "offscreenCount", offscreen));
    }

    private static bool InViewport(Camera camera, Vector3 world)
    {
        Vector3 point = camera.WorldToViewportPoint(world);
        return point.z > 0f && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f;
    }
    private int bossPresentationWallmongerRoomRoomCleared;
    private bool bossPresentationWallmongerRoomFinished;
    private string bossPresentationWallmongerRoomProblem;

    // probe 的实例分发入口（与其它 presentation 实例同一形状；只在 -etgm-boss-room-entry 命中时运行）。
    private IEnumerator BossPresentationWallmongerRoomChecks()
    {
        BossPresentationWallmongerRoomBegin();
        while (!bossPresentationWallmongerRoomFinished) yield return null;
        yield return null;
    }

    private void BossPresentationWallmongerRoomBegin()
    {
        bossPresentationWallmongerRoomStarted = Time.realtimeSinceStartup;
        Log("WALLMONGER-ROOM start role=" + role + " instance=" + BossPresentationWallmongerRoomInstance
            + " targetFloor=" + BossPresentationWallmongerRoomTargetFloor
            + " tileset=" + BossPresentationWallmongerRoomTargetTileset + " hint=" + BossPresentationWallmongerRoomBossHint);
        Log("WALLMONGER-ROOM plan targetFloor=" + BossPresentationWallmongerRoomTargetFloor
            + " skipped=not-target-floor gatherBudget=" + BossPresentationWallmongerRoomGatherBudget
            + " introBudget=" + BossPresentationWallmongerRoomIntroBudget
            + " killBudget=" + BossPresentationWallmongerRoomKillBudget
            + " overall=" + BossPresentationWallmongerRoomOverallBudget);
        StartCoroutine(BossPresentationWallmongerRoomFlow());
    }

    private IEnumerator BossPresentationWallmongerRoomFlow()
    {
        int startFloor = 1;
        int.TryParse(Arg("-etgm-progression-start-floor") ?? "1", out startFloor);
        if (startFloor > 1)
        {
            // No tests-only floor jump exists (GameManager.LoadLevel is forbidden for this lane), so the
            // request is recorded instead of being faked by walking four floors inside a 120 s window.
            BossPresentationWallmongerRoomUncovered("UNOBSERVED(fixture:start-floor-unsupported)",
                "startFloor=" + startFloor + " needs a supported in-game floor jump");
            bossPresentationWallmongerRoomProblem = "UNOBSERVED(fixture:start-floor-unsupported)";
            BossPresentationWallmongerRoomEvidence();
            bossPresentationWallmongerRoomFinished = true;
            yield break;
        }
        if (!BossPresentationWallmongerRoomBaselineMode)
        {
            // 0) 先把目标层的 Boss 房解析出来。`ArmWanted()` 要求 `pinned != null`，
            // 而旧顺序是 descend → hold-floor → 才解析：目标层在 hold-floor 返回时**已经生成完了**，
            // 于是 armedFrames 恒 0（窗口 `_91pilot1/2`：两端 ready=1 armedFrames=0 pinned=<none>）。
            // 解析是纯静态查表，不碰楼层/布局，提前到这里不改变换层路径本身。
            // 注意：目标层必须选对该 Boss 实际出现的层（DemonWall 在 floor 4 / CATACOMBGEON），
            // 选错层时 Resolve 会返回 false，`pinned` 保持 null —— 这是「层选错」不是「解析坏」。
            if (bossPresentationWallmongerRoomPinned == null)
            {
                string how0;
                PrototypeDungeonRoom pinned0;
                if (RealPlayBossRoomEntry.Resolve(BossPresentationWallmongerRoomTargetTileset,
                        BossPresentationWallmongerRoomBossGuid, BossPresentationWallmongerRoomBossHint, out pinned0, out how0))
                {
                    bossPresentationWallmongerRoomPinned = pinned0;
                    bossPresentationWallmongerRoomResolveHow = how0;
                    BossPresentationWallmongerRoomLogBoth("resolve-before-descend " + how0);
                }
            }
            // 1b: native descend first, then hold until the target floor's boss room is placed.
            yield return BossPresentationWallmongerRoomDescend();
            if (bossPresentationWallmongerRoomProblem != null) yield break;
            yield return BossPresentationWallmongerRoomHoldFloor();
            if (bossPresentationWallmongerRoomProblem != null) yield break;
        }
        // ① 钉房：只在目标层的生成窗口里每帧重写（Dungeonator/Dungeon.cs:499 与 ClearPerLevelData 会清）。
        while (true)
        {
            if (bossPresentationWallmongerRoomPinned == null)
            {
                string how;
                PrototypeDungeonRoom pinned;
                if (RealPlayBossRoomEntry.Resolve(BossPresentationWallmongerRoomTargetTileset,
                        BossPresentationWallmongerRoomBossGuid, BossPresentationWallmongerRoomBossHint, out pinned, out how))
                {
                    bossPresentationWallmongerRoomPinned = pinned;
                    bossPresentationWallmongerRoomResolveHow = how;
                    BossPresentationWallmongerRoomLogBoth("resolve " + how);
                    if (how.IndexOf("resolveBasis=none", StringComparison.Ordinal) >= 0)
                    {
                        // Both tiers empty: never arm a room we could not attribute (FIX8 stage B).
                        BossPresentationWallmongerRoomUncovered("UNOBSERVED(fixture:room-not-resolvable)", how);
                        bossPresentationWallmongerRoomProblem = "UNOBSERVED(fixture:room-not-resolvable)";
                        BossPresentationWallmongerRoomEvidence();
                        bossPresentationWallmongerRoomFinished = true;
                        yield break;
                    }
                }
            }
            // Arm from the floor BEFORE the target and during the target's generation window. The old
            // check required BestGenerationDungeonPrefab to already equal the target tileset, which is
            // false during the generation that actually consumes the pin -> armWrites stayed 0 while the
            // seed default boss was generated (gob3fc A receipt: armWrites=0, pinned DemonWallRoom01).
            int currentFloor = BossPresentationWallmongerRoomCurrentFloor();
            if (BossPresentationWallmongerRoomBaselineMode)
            {
                // Phase A (passive baseline): never touch PriorFloorSelectedBossRoom at all. FI-022: a zero
                // counter cannot prove "no write happened", so we simply do not write.
                BossPresentationWallmongerRoomBaselineObserve(currentFloor);
                if (BossPresentationWallmongerRoomNativeFloorReady(currentFloor) && currentFloor >= 2)
                {
                    bossPresentationWallmongerRoomAbortedByOrder = true;
                    BossPresentationWallmongerRoomLogBoth("baseline stop floor=" + currentFloor + " (floor ready)");
                    bossPresentationWallmongerRoomFinished = true;
                    yield break;
                }
                yield return null;
                continue;
            }
            bool armWindow = currentFloor >= BossPresentationWallmongerRoomTargetFloor - 1;
            if (armWindow)
            {
                RealPlayBossRoomEntry.Arm(bossPresentationWallmongerRoomPinned, ref bossPresentationWallmongerRoomArmWrites);
                if (bossPresentationWallmongerRoomArmWrites == 1)
                    BossPresentationWallmongerRoomLogBoth("arm-first currentFloor=" + currentFloor
                        + " targetFloor=" + BossPresentationWallmongerRoomTargetFloor);
            }
            else RealPlayBossRoomEntry.Disarm();
            // FIX6 hard marker: any non-target floor must be recorded as skipped, so a window without it
            // proves the driver never took over.
            try
            {
                Dungeon current = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
                if (current != null && current.tileIndices != null)
                {
                    string currentTileset = current.tileIndices.tilesetId.ToString();
                    if (current.tileIndices.tilesetId != BossPresentationWallmongerRoomTargetTileset
                        && currentTileset != bossPresentationWallmongerRoomLastSkippedFloor)
                    {
                        bossPresentationWallmongerRoomLastSkippedFloor = currentTileset;
                        Log("WALLMONGER-ROOM skipped=not-target-floor tileset=" + currentTileset
                            + " target=" + BossPresentationWallmongerRoomTargetTileset
                            + " targetFloor=" + BossPresentationWallmongerRoomTargetFloor);
                    }
                }
            }
            catch (Exception skipError) { Log("WALLMONGER-ROOM skipped-check failed: " + skipError.Message); }
            // FIX7-2: AuditFloor alone happily returns the seed-default boss room of whatever floor is
            // current (gob3fc: floor1 BulletKingRoom01 was published as "the" target). Gate it on the floor.
            int auditFloor = BossPresentationWallmongerRoomCurrentFloor();
            if (auditFloor != BossPresentationWallmongerRoomTargetFloor)
            {
                if (auditFloor != 0 && auditFloor != bossPresentationWallmongerRoomAuditedFloor)
                {
                    bossPresentationWallmongerRoomAuditedFloor = auditFloor;
                    BossPresentationWallmongerRoomLogBoth("audit-skip floor=" + auditFloor
                        + " targetFloor=" + BossPresentationWallmongerRoomTargetFloor);
                }
                yield return null;
                continue;
            }
            BossRoomFingerprint fp;
            string auditHow;
            RoomHandler audited = RealPlayBossRoomEntry.AuditFloor(bossPresentationWallmongerRoomPinned, out fp, out auditHow);
            if (audited != null)
            {
                bossPresentationWallmongerRoomRoom = audited;
                bossPresentationWallmongerRoomFingerprint = fp;
                bossPresentationWallmongerRoomAuditHow = auditHow;
                bossPresentationWallmongerRoomAudited = 1;
                // FIX7-3: compare, do not assume. The generated room must be the pinned room by name.
                string generatedName = null;
                try { generatedName = audited.GetRoomName(); } catch (Exception) { generatedName = null; }
                bossPresentationWallmongerRoomFingerprintEqual =
                    generatedName != null && bossPresentationWallmongerRoomPinned != null
                    && string.Equals(generatedName, bossPresentationWallmongerRoomPinned.name)? 1 : 0;
                BossPresentationWallmongerRoomLogBoth("audit floor=" + auditFloor + " generated=" + generatedName
                    + " pinned=" + (bossPresentationWallmongerRoomPinned == null ? "<none>" : bossPresentationWallmongerRoomPinned.name)
                    + " fingerprintEqual=" + bossPresentationWallmongerRoomFingerprintEqual);
                break;
            }
            if (Time.realtimeSinceStartup - bossPresentationWallmongerRoomStarted > 300f)
            {
                BossPresentationWallmongerRoomUncovered("UNCOVERED(fixture:room-not-pinnable)",
                    "no HOLLOW FLOOR_BOSS room appeared within 300s; resolve=" + bossPresentationWallmongerRoomResolveHow
                    + " audit=" + auditHow);
                BossPresentationWallmongerRoomFail("INVALID(fixture:room-not-pinnable)");
                yield break;
            }
            yield return null;
        }

        // ② 两端房间计划：A 发布，B 只采纳（采纳失败不许自己再找一间）。
        if (role == "A")
        {
            RealPlayBossRoomEntry.Publish(bossPresentationWallmongerRoomFingerprint, output);
            Log("WALLMONGER-ROOM plan published " + bossPresentationWallmongerRoomFingerprint.Describe());
        }
        else
        {
            // FIX7-4: B never saw A's plan because each role writes its own output directory, so B was
            // doomed to INVALID(fixture:room-plan-missing). The plan now comes from the same per-cycle
            // room-plan artifact the fingerprint exchange already produces (A publishes, B adopts).
            string ownPlan = Path.Combine(output, "room-plan.json");
            string peerPlan = Path.Combine(Path.Combine(Path.GetDirectoryName(output), "A"), "room-plan.json");
            float waitStarted = Time.realtimeSinceStartup;
            while (!File.Exists(ownPlan))
            {
                if (File.Exists(peerPlan))
                {
                    File.Copy(peerPlan, ownPlan, true);
                    bossPresentationWallmongerRoomPlanSource = "peer";
                    BossPresentationWallmongerRoomLogBoth("room-plan copied from peer " + peerPlan);
                    break;
                }
                if (Time.realtimeSinceStartup - waitStarted > 120f)
                {
                    BossPresentationWallmongerRoomFail("INVALID(fixture:room-plan-missing)");
                    yield break;
                }
                yield return null;
            }
            if (File.Exists(ownPlan)) bossPresentationWallmongerRoomPlanSource = "peer";
            string detail;
            if (!RealPlayBossRoomEntry.Adopt(bossPresentationWallmongerRoomFingerprint, output, out detail))
            {
                BossPresentationWallmongerRoomFail("INVALID(boss-assembly:room-plan-adopt-failed:" + detail + ")");
                yield break;
            }
            BossPresentationWallmongerRoomLogBoth("plan adopted source=" + bossPresentationWallmongerRoomPlanSource + " " + detail);
        }

        // ③ 门口集结 → 产品集合握手 → 进房（全程不传进 boss 房）。
        bossPresentationWallmongerRoomStage = "gather";
        yield return StartCoroutine(RealPlayBossRoomEntry.Gather(this, bossPresentationWallmongerRoomRoom, role,
            role == "A" ? 0 : 1, BossPresentationWallmongerRoomGatherBudget, delegate(string line) { Log("WALLMONGER-ROOM " + line); },
            bossPresentationWallmongerRoomGather));
        if (!string.IsNullOrEmpty(bossPresentationWallmongerRoomGather.failure))
        {
            if (BossPresentationWallmongerRoomCurrentFloor() != BossPresentationWallmongerRoomTargetFloor)
            {
                // Non-target floor: the product gate is expected absent, so this is a skip, not a problem.
                BossPresentationWallmongerRoomLogBoth("skipped=not-target-floor reason=gate-unavailable floor="
                    + BossPresentationWallmongerRoomCurrentFloor());
                bossPresentationWallmongerRoomFinished = true;
                yield break;
            }
            if (bossPresentationWallmongerRoomGather.failure.Contains("timeout"))
            {
                BossPresentationWallmongerRoomUncovered("UNOBSERVED(stage-timeout:gather)",
                    bossPresentationWallmongerRoomGather.failure);
                bossPresentationWallmongerRoomProblem = "UNOBSERVED(stage-timeout:gather)";
                BossPresentationWallmongerRoomEvidence();
                bossPresentationWallmongerRoomFinished = true;
                yield break;
            }
            bossPresentationWallmongerRoomInvalidBossAssembly++;
            BossPresentationWallmongerRoomFail(bossPresentationWallmongerRoomGather.failure);
            yield break;
        }
        bossPresentationWallmongerRoomBoardings++;
        BossPresentationWallmongerRoomSamplePhase("gather-done");
        bossPresentationWallmongerRoomStage = "intro";

        // ④ 原生 intro（Boss 卡 / 血条 / 镜头接管由产品执行），只观测起止。
        BossPresentationWallmongerRoomSamplePhase("intro-start");
        float introStarted = Time.realtimeSinceStartup;
        while (true)
        {
            bool intro = false;
            try { intro = GameManager.IsBossIntro; } catch (Exception) { intro = false; }
            if (role != "A") BossPresentationWallmongerRoomObserveClientIntro();
            if (bossPresentationWallmongerRoomRoom != null
                && bossPresentationWallmongerRoomRoom.visibility.ToString() == "OBSCURED")
                bossPresentationWallmongerRoomObscuredCount++;
            if (intro && bossPresentationWallmongerRoomIntroStartFrame < 0)
                bossPresentationWallmongerRoomIntroStartFrame = Time.frameCount;
            if (!intro && bossPresentationWallmongerRoomIntroStartFrame >= 0)
            {
                bossPresentationWallmongerRoomIntroEndFrame = Time.frameCount;
                break;
            }
            if (Time.realtimeSinceStartup - introStarted > BossPresentationWallmongerRoomIntroBudget)
            {
                BossPresentationWallmongerRoomUncovered("UNOBSERVED(stage-timeout:intro)",
                    "GameManager.IsBossIntro never started within the stage budget");
                bossPresentationWallmongerRoomProblem = "UNOBSERVED(stage-timeout:intro)";
                break;
            }
            yield return null;
        }
        bossPresentationWallmongerRoomStage = "combat";
        BossPresentationWallmongerRoomSamplePhase("combat");
        if (Time.realtimeSinceStartup - bossPresentationWallmongerRoomStarted > BossPresentationWallmongerRoomOverallBudget)
        {
            BossPresentationWallmongerRoomUncovered("UNOBSERVED(stage-timeout:overall)",
                "overall deadline reached before combat");
            bossPresentationWallmongerRoomProblem = "UNOBSERVED(stage-timeout:overall)";
            BossPresentationWallmongerRoomEvidence();
            bossPresentationWallmongerRoomFinished = true;
            yield break;
        }
        if (role != "A")
        {
            float clientStarted = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - clientStarted < 120f)
            {
                BossPresentationWallmongerRoomObserveClientIntro();
                if (bossPresentationWallmongerRoomRoom != null
                    && bossPresentationWallmongerRoomRoom.visibility.ToString() == "OBSCURED")
                    bossPresentationWallmongerRoomObscuredCount++;
                yield return null;
            }
        }
        else
        {
            yield return StartCoroutine(BossPresentationWallmongerRoomKillBoss());
            List<AIActor> left = bossPresentationWallmongerRoomRoom == null ? null
                : bossPresentationWallmongerRoomRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            bossPresentationWallmongerRoomRoomCleared = left == null || left.Count == 0 ? 1 : 0;
        }
        BossPresentationWallmongerRoomEvidence();
        bossPresentationWallmongerRoomFinished = true;
        Log("WALLMONGER-ROOM done role=" + role + " stage=" + bossPresentationWallmongerRoomStage
            + " status=" + bossPresentationWallmongerRoomStage);
    }

    private IEnumerator BossPresentationWallmongerRoomKillBoss()
    {
        AIActor actor = null;
        float started = Time.realtimeSinceStartup;
        while (true)
        {
            actor = BossPresentationWallmongerRoomFindBoss();
            if (actor != null && actor.healthHaver != null && actor.healthHaver.IsAlive) break;
            if (Time.realtimeSinceStartup - started > 90f)
            {
                BossPresentationWallmongerRoomFail("INVALID(fixture:boss-not-found)");
                yield break;
            }
            yield return null;
        }
        HealthHaver health = actor.healthHaver;
        float killStarted = Time.realtimeSinceStartup;
        while (health != null && health.IsAlive)
        {
            // 每帧小剂量：一次性归零会跳过死亡中间态，kill cam 判据就成假通过。
            float tick = Mathf.Max(1f, health.GetCurrentHealth() * BossPresentationWallmongerRoomKillFraction);
            health.ApplyDamage(tick, Vector2.right, "etgm-wallmonger-room-pilot", CoreDamageTypes.None,
                DamageCategory.Unstoppable, true, null, false);
            bossPresentationWallmongerRoomBossDamageTicks++;
            if (health.GetCurrentHealth() <= 0f) bossPresentationWallmongerRoomBossHealthZeroFrame = Time.frameCount;
            if (Time.realtimeSinceStartup - killStarted > BossPresentationWallmongerRoomKillBudget)
            {
                BossPresentationWallmongerRoomUncovered("UNOBSERVED(stage-timeout:kill)",
                    "health did not reach zero within the stage budget");
                bossPresentationWallmongerRoomProblem = "UNOBSERVED(stage-timeout:kill)";
                yield break;
            }
            yield return null;
        }
        bossPresentationWallmongerRoomBossHealthZeroFrame = bossPresentationWallmongerRoomBossHealthZeroFrame < 0
            ? Time.frameCount : bossPresentationWallmongerRoomBossHealthZeroFrame;
        BossPresentationWallmongerRoomSamplePhase("death");
        float after = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - after < 5f)
        {
            AIActor current = BossPresentationWallmongerRoomFindBoss();
            if (current == null) bossPresentationWallmongerRoomDeathChainSeen = 1;
            try
            {
                CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
                if (camera != null && camera.ManualControl) bossPresentationWallmongerRoomKillCamSeen = 1;
            }
            catch (Exception) { }
            yield return null;
        }
    }

    private AIActor BossPresentationWallmongerRoomFindBoss()
    {
        if (bossPresentationWallmongerRoomRoom == null) return null;
        List<AIActor> enemies = bossPresentationWallmongerRoomRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return null;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor enemy = enemies[i];
            if (enemy != null && enemy.healthHaver != null
                && string.Equals(enemy.EnemyGuid, BossPresentationWallmongerRoomBossGuid, StringComparison.Ordinal))
                return enemy;
        }
        return null;
    }

    private void BossPresentationWallmongerRoomObserveClientIntro()
    {
        try { if (GameManager.IsBossIntro) bossPresentationWallmongerRoomClientBossIntroFrames++; }
        catch (Exception) { }
        tk2dSpriteAnimator[] animators = UnityEngine.Object.FindObjectsOfType<tk2dSpriteAnimator>();
        for (int i = 0; i < animators.Length; i++)
        {
            tk2dSpriteAnimator animator = animators[i];
            if (animator == null || animator.Sprite == null) continue;
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            if (clip == null || string.IsNullOrEmpty(clip.name)) continue;
            if (clip.name.IndexOf("intro", StringComparison.OrdinalIgnoreCase) < 0) continue;
            int id = animator.Sprite.spriteId;
            if (!bossPresentationWallmongerRoomClientIntroSprites.Contains(id)) bossPresentationWallmongerRoomClientIntroSprites.Add(id);
        }
        object plugin = BossPresentationWallmongerRoomPlugin();
        object frames = BossPresentationWallmongerRoomMember(plugin, "bossFrames");
        IEnumerable values = frames as IEnumerable;
        if (values != null)
        {
            foreach (object frame in values)
            {
                object flags = BossPresentationWallmongerRoomMember(frame, "flags");
                int value = flags == null ? 0 : Convert.ToInt32(flags, CultureInfo.InvariantCulture);
                bossPresentationWallmongerRoomX70Flags |= value;
                int phase = value & 0x1F;
                if (!bossPresentationWallmongerRoomClientPhases.Contains(phase)) bossPresentationWallmongerRoomClientPhases.Add(phase);
            }
        }
    }

    private static object BossPresentationWallmongerRoomPlugin()
    {
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Type type = assemblies[i].GetType("EtgMultiplayer.EtgMultiplayerPlugin", false);
            if (type == null) continue;
            PropertyInfo property = type.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (property != null && property.CanRead) return property.GetValue(null, null);
            FieldInfo field = type.GetField("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return field == null ? null : field.GetValue(null);
        }
        return null;
    }

    private static object BossPresentationWallmongerRoomMember(object target, string name)
    {
        if (target == null) return null;
        Type type = target.GetType();
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return property != null && property.CanRead ? property.GetValue(target, null) : null;
    }

    private void BossPresentationWallmongerRoomFail(string status)
    {
        bossPresentationWallmongerRoomProblem = status;
        bossPresentationWallmongerRoomStage = "failed";
        BossPresentationWallmongerRoomEvidence();
        Log("WALLMONGER-ROOM FAIL " + status);
    }

    private void BossPresentationWallmongerRoomUncovered(string name, string why)
    {
        Log("WALLMONGER-ROOM " + name + " = " + why);
    }

    private void BossPresentationWallmongerRoomEvidence()
    {
        try
        {
            Dictionary<string, object> roomEntry = ChancebulonObject(
                "instance", BossPresentationWallmongerRoomInstance,
                "case", BossPresentationWallmongerRoomCase,
                "role", role,
                "cameraView", BossPresentationWallmongerRoomCameraView,
                "cameraRows", bossPresentationWallmongerRoomCameraRows,
                "roomPlanSource", bossPresentationWallmongerRoomPlanSource,
                // transport is three-state: none (not descended), descend:warp-elevator (native), or the
                // INVALID(fixture:transport-not-native:*) string when the descend failed.
                "transport", bossPresentationWallmongerRoomTransport,
                "normalRoomsCleared", 0,
                "floor1BossDefeated", false,
                // WarpToPoint is admitted only for the A/B platform hop on the same floor; any floor change
                // through it (or through LoadLevel/LoadCustomFlowForDebug/-StartFloor) is a transport violation.
                "transportForbidden", BossPresentationWallmongerRoomForbiddenTransport(),
                "abortedByOrder", bossPresentationWallmongerRoomAbortedByOrder,
                "resolveBasis", ResolveBasisOf(bossPresentationWallmongerRoomResolveHow),
                "screenshots", "screenshots/<phase>.png (gather-done/intro-start/intro-end/combat/death)",
                "targetFloor", BossPresentationWallmongerRoomTargetFloor,
                // Whitelist trace (Lead FIX4): the FULLRUN egress precondition is bypassed only in pilot
                // mode because the C8 gather warps both peers to the door meeting, so "player physically
                // inside the defeated boss room" is mutually exclusive with the pilot design.
                "fullrunAssertBypassed", true,
                "bypassedAssert", "fullrun-boss-exit-route",
                "bypassReason", "FULLRUN boss exit starts physically inside the defeated boss room",
                "skipped", "not-target-floor(floors<" + BossPresentationWallmongerRoomTargetFloor
                    + ": progression instance advances, pilot does not gather over them)",
                "pinned", bossPresentationWallmongerRoomPinned != null,
                "pinnedGuid", bossPresentationWallmongerRoomPinned == null ? "-" : bossPresentationWallmongerRoomPinned.GUID,
                "pinnedName", bossPresentationWallmongerRoomPinned == null ? "-" : bossPresentationWallmongerRoomPinned.name,
                "resolveHow", bossPresentationWallmongerRoomResolveHow,
                "armWrites", bossPresentationWallmongerRoomArmWrites,
                "audited", bossPresentationWallmongerRoomAudited == 1,
                "auditHow", bossPresentationWallmongerRoomAuditHow,
                "fingerprintEqual", bossPresentationWallmongerRoomFingerprintEqual == 1,
                "fingerprint", bossPresentationWallmongerRoomFingerprint == null ? "-" : bossPresentationWallmongerRoomFingerprint.Describe(),
                "placedBossCount", bossPresentationWallmongerRoomPinned == null ? -1
                    : RealPlayBossRoomEntry.PlacedGuidCount(bossPresentationWallmongerRoomPinned, BossPresentationWallmongerRoomBossGuid),
                "gather", bossPresentationWallmongerRoomGather.gathered,
                "meetingSatisfied", bossPresentationWallmongerRoomGather.meetingSatisfied,
                "phase2", bossPresentationWallmongerRoomGather.phase2,
                "boarded", bossPresentationWallmongerRoomGather.boarded,
                "obscuredCount", bossPresentationWallmongerRoomObscuredCount,
                "roomCleared", bossPresentationWallmongerRoomRoomCleared == 1,
                "entrySatisfied", bossPresentationWallmongerRoomGather.boarded,
                "visibility", bossPresentationWallmongerRoomGather.visibility,
                "obscured", bossPresentationWallmongerRoomObscuredFrames,
                "invalidBossAssemblyCount", bossPresentationWallmongerRoomInvalidBossAssembly,
                "boardings", bossPresentationWallmongerRoomBoardings,
                "introStart", bossPresentationWallmongerRoomIntroStartFrame,
                "introEnd", bossPresentationWallmongerRoomIntroEndFrame,
                "bossHealthZero", bossPresentationWallmongerRoomBossHealthZeroFrame >= 0,
                "deathChain", bossPresentationWallmongerRoomDeathChainSeen == 1,
                "killCam", bossPresentationWallmongerRoomKillCamSeen == 1,
                "damageTicks", bossPresentationWallmongerRoomBossDamageTicks,
                "clientBossIntro", bossPresentationWallmongerRoomClientBossIntroFrames,
                "clientIntroSprites", new List<int>(bossPresentationWallmongerRoomClientIntroSprites),
                "clientPhaseSeen", new List<int>(bossPresentationWallmongerRoomClientPhases),
                "x70Flags", bossPresentationWallmongerRoomX70Flags,
                "problem", bossPresentationWallmongerRoomProblem,
                "productAcceptance", false,
                "issueClosureEligible", false);
            Dictionary<string, object> receipt = ChancebulonObject(
                "schema", 1, "issue", 91, "testId", BossPresentationWallmongerRoomCase,
                "instanceId", BossPresentationWallmongerRoomInstance, "role", role,
                "measurement", Arg("-etgm-projective-observation") ?? Arg("-etgm-projectile-observation") ?? "Motion",
                "cameraView", Arg("-etgm-camera-view") ?? "native",
                "roomEntry", roomEntry,
                "validated", true, "passed", false, "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "pilot only: real boss room; no src change; no deployment");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(receipt, out data);
            if (result.Failed) throw new InvalidDataException("room-entry receipt serialization failed: " + result.FormattedMessages);
            string text = fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data));
            // Canonical receipt first: the wrapper/analyzer resolve <out>/<role>/projectile-instance.json
            // (resolve_role_dir, direct before native/<role>). The room-entry copy stays human-readable.
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"), text);
            Directory.CreateDirectory(Path.Combine(output, "room-entry"));
            File.WriteAllText(Path.Combine(Path.Combine(output, "room-entry"), role + "-room-entry.json"), text);
        }
        catch (Exception error)
        {
            Log("WALLMONGER-ROOM evidence failed: " + error);
        }
    }
}
