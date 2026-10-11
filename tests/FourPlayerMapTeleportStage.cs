using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

// P5-19① 地图点选传送（用户裁定 2026-09-22："只允许跳到已访问房间"）的四端夹具，
// 挂在 `routes` 场景 floor1 编队落定之后（`-etgm-maptp 1` 才跑，与 curse 的 `-etgm-lotj 1`
// 同一 opt-in 先例：新增的重阶段一律显式开关，默认 routes 行为与判据逐字不变）。
//
// 驱动的是**真实入口**，不 mock 被测代码：
//   * 反射设置 `MinimapUIController.m_currentTeleportTarget`（= 选中目标房；原生由悬停/准星写入）；
//   * 反射调用私有 `MinimapUIController.AttemptTeleport()`（= 原生点击走到的那个方法，
//     产品的 Harmony prefix 正拦在它上面：原生三门复查 + 已访问断言 + 0xA2/0xA3 事务全在链上）；
//   * "已访问"用原生 `Minimap.RevealMinimapRoom(...)` 真揭示（与玩家走进去触发的是同一条
//     `RevealedOnMap = true` 路径）。
//
// 三段断言全部读产品自己的计数（`maptp=executed/granted/rejected/timeouts/visitedRefused/
// staleVerdicts/requestsSent/retries`，反射私有字段）与原生 `player.CurrentRoom`：
//   ① B 拒绝半边（裁定核心）：目标房未揭示 ⇒ prefix 同步拒绝，`visitedRefused+1`、
//      不发 0xA2、玩家不动；
//   ② B 放行半边：原生揭示目标房 ⇒ 事务往返（B 发 0xA2、A 校验回 0xA3）⇒ `granted+1`、
//      `executed+1`、玩家落进目标房；
//   ③ A 主机本地半边：同一入口直接放行原生执行 —— `requestsSent` 恒 0、`executed` 恒 0
//      （不经客户端事务）；四端屏障后补断言 A 真的为 B 服务过请求（`granted >= +1`）。
// C/D 全程只读：自己的房间在整个阶段前后不变（其余三端不受影响）。
//
// 首跑（`r1-20260922-141707-392`，attempt 保留）当时**授权与事务全绿**（B 拒绝半边、
// B `granted/executed+1`、A 服务端 `granted>=+1`、A `requestsSent=0/executed=0` 全 PASS），
// 只有"落地"红 —— 由此定位到原生执行侧的两个前提（本夹具按原生语义补齐）：
//   * `PlayerController.AttemptTeleportToRoom` 头号门
//     `CurrentRoom.CanTeleportFromRoom() && targetRoom.CanTeleportToRoom()`，不过就**静默 return**；
//     `CanTeleportToRoom` 要求 `TeleportersActive => IsVisible || forceTeleportersActive`
//     （`RoomHandler.cs:306`）—— 夹具不走真实走图的镜头可见性，改为写原生公开字段
//     `forceTeleportersActive = true`（与原生 `DelayedRoomReset` 自己的写点同义）；
//     调用前直接调两个**公开谓词**预检，红了就点名是哪一半；
//   * `HandleTeleport` 协程对目标房的 `TeleporterController` **不判空**（arrival VFX 与
//     `SetReturnActive()` 直接解引用）—— 原生 UI 只把 icon 房给玩家点，所以执行半边的
//     目标房必须带传送器（`Minimap.roomsContainingTeleporters`，生成期由
//     `TeleporterController.ConfigureOnPlacement` 注册；空时退到组件扫描）。
// `ToggleMinimap(fullscreen:false)` 是**幂等关闭**（`Minimap.cs:281-348`：false=关、true=开），
// 地图未开时协程里那次调用只是重复关 —— 不需要模拟"开着地图点"的输入上下文。
public sealed partial class FourPlayerScenario
{
    private MinimapUIController MapTeleportResolveController()
    {
        MinimapUIController ui = UnityEngine.Object.FindObjectOfType<MinimapUIController>();
        if (ui == null && GameUIRoot.Instance != null)
            ui = GameUIRoot.Instance.GetComponentInChildren<MinimapUIController>(true);
        if (ui == null && Minimap.Instance != null)
            ui = Minimap.Instance.GetComponentInChildren<MinimapUIController>(true);
        return ui;
    }

    // 执行半边的可用目标房 = 带 `TeleporterController` 的非入口房（头注的协程判空依据）。
    // 主源：`Minimap.roomsContainingTeleporters`（生成期 `ConfigureOnPlacement` 注册）。
    // 兜底：该列表空（注册时机不符预期）时按组件扫——`GetComponentsInRoom` 走
    // `FindObjectsOfType`（只看活物件），未唤醒的房先 `SetRoomActive(true)`（native 的
    // `AttemptTeleportToRoom` 自己也是先唤醒再找传送器）；至多唤醒两间，正是随后要去的房。
    private List<RoomHandler> MapTeleportPadRooms()
    {
        List<RoomHandler> result = new List<RoomHandler>();
        PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        RoomHandler current = player != null ? player.CurrentRoom : null;
        if (Minimap.Instance != null && Minimap.Instance.roomsContainingTeleporters != null)
        {
            for (int i = 0; i < Minimap.Instance.roomsContainingTeleporters.Count; i++)
            {
                RoomHandler room = Minimap.Instance.roomsContainingTeleporters[i];
                if (room == null || room == current || room.area == null || room.IsSecretRoom) continue;
                if (!result.Contains(room)) result.Add(room);
            }
        }
        if (result.Count > 0) return result;
        Dungeon dungeon = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
        if (dungeon == null || dungeon.data == null || dungeon.data.rooms == null) return result;
        for (int i = 0; i < dungeon.data.rooms.Count && result.Count < 2; i++)
        {
            RoomHandler room = dungeon.data.rooms[i];
            if (room == null || room == current || room.area == null || room.IsSecretRoom) continue;
            room.SetRoomActive(true);
            if (room.GetComponentsInRoom<TeleporterController>().Count > 0 && !result.Contains(room))
                result.Add(room);
        }
        return result;
    }

    // ------------------------------------------------------------------ 遗留 6：Return rift（"每人一个"）
    // A 级依据（原生这一版**本来就有**这套机制，用户裁定的"每个人一个"正是它的原生语义）：
    //   · 传送落地后原生做两件事：`teleporter.SetReturnActive()` 与 `m_returnTeleporter = teleporter`
    //     （`decompiled/PlayerController.cs:3438-3445`）；返回时（`isReturnTeleport: true`）
    //     `teleporter.ClearReturnActive(); m_returnTeleporter = null;`（`:3433-3437`）。
    //     ⇒ **"旋转紫色裂隙"就是落点那口传送器的 `portalVFX`**（`SetReturnActive()` 的实现 =
    //     `portalVFX.gameObject.SetActive(true)`，`decompiled/TeleporterController.cs:65-69`）。
    //   · `TeleporterController.Interact(player)` 要求 `m_activated && interactor.CanReturnTeleport`，
    //     随后调 `AttemptReturnTeleport(this)`（`:107-118`）；后者的判据是
    //     `CanReturnTeleport && teleporter == m_returnTeleporter && CurrentRoom.CanTeleportFromRoom()`，
    //     目标 = `m_cachedTeleportSpot`（`AttemptTeleportToRoom` 出发前记下的**出发位置**）
    //     ⇒ **"交互可返回原位"**。
    //   · 唯一性是**每 PlayerController 一份** `m_returnTeleporter` ⇒ 原生即"每人一个"；
    //     第二次传送先 `ClearReturnActive()` 旧的再 `SetReturnActive()` 新的（`:3438-3445`）。
    //   · 两道门都要求**房间已清**（`m_activated` 的原生 `Update` 与 `CanTeleportFromRoom()` 都看
    //     `HasActiveEnemies(RoomClear)` / 封门）⇒ 夹具优先挑"当前就清"的传送器房；挑不到就只断言
    //     存在/唯一半边，并把返回半边记成具名缺口（不算通过）。
    private static bool MapTeleportPadActivated(TeleporterController pad)
    {
        if (pad == null) return false;
        FieldInfo field = typeof(TeleporterController).GetField("m_activated", Hidden);
        return field != null && (bool)field.GetValue(pad);
    }

    private static TeleporterController MapTeleportBoundReturnPad(PlayerController who)
    {
        if (who == null) return null;
        FieldInfo field = typeof(PlayerController).GetField("m_returnTeleporter", Hidden);
        return field != null ? field.GetValue(who) as TeleporterController : null;
    }

    private static PlayerController MapTeleportLocalPlayer()
    {
        return GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
    }

    private static Vector2 MapTeleportUnitPosition(PlayerController who)
    {
        if (who == null || who.specRigidbody == null) return Vector2.zero;
        return who.specRigidbody.Position.UnitPosition;
    }

    // 原生在 `AttemptTeleportToRoom` 出发前记下的"回哪去"坐标（`noForce` 时 = 玩家当时所在）。
    private static Vector2 MapTeleportCachedSpot(PlayerController who)
    {
        if (who == null) return Vector2.zero;
        FieldInfo field = typeof(PlayerController).GetField("m_cachedTeleportSpot", Hidden);
        return field != null ? (Vector2)field.GetValue(who) : Vector2.zero;
    }

    // 本端**看得见的裂隙**数（跨全层）：原生那两条只切 `portalVFX` 子物件的 active，
    // 所以这就是"此刻本端屏幕上亮着的返回裂隙有几口"。
    // ⚠️ 这里必须**一次** `FindObjectsOfType`，不能按房间循环调 `GetComponentsInRoom`——
    // 后者内部就是整场景 `FindObjectsOfType`（`decompiled/Dungeonator/RoomHandler.cs:1858-1868`），
    // 按房间循环 = 17 倍全场景扫描。实测（`r1-20260922-190443-273`）：主机因此卡了 8 秒，
    // 客户端 `LINK-EXPIRED sinceLastRxMs=7993` 掉线 ⇒ 整跑 INVALID。
    // 口径：只统计"活物件上"的 pad（未唤醒房间里的 pad 数不到）⇒ 对**负向**断言偏保守，
    // 正向断言（刚落点那口）不受影响（原生 `AttemptTeleportToRoom` 自己会 `SetRoomActive(true)`）。
    private int MapTeleportReturnRiftCount()
    {
        int count = 0;
        try
        {
            TeleporterController[] pads = UnityEngine.Object.FindObjectsOfType<TeleporterController>();
            if (pads == null) return -1;
            for (int i = 0; i < pads.Length; i++)
            {
                TeleporterController pad = pads[i];
                if (pad == null || pad.portalVFX == null || pad.portalVFX.gameObject == null) continue;
                if (pad.portalVFX.gameObject.activeSelf) count++;
            }
        }
        catch (Exception) { return -1; }
        return count;
    }

    // 返回半边：先给原生 `Update` 有界时间把 pad 激活（本端主玩家在该房 + 该房无活跃敌人），
    // 激活了就按玩家按键走的那条 `Interact`；激活不了就记具名缺口并改走 `Interact` 内部的同一步
    // `AttemptReturnTeleport`（原生返回门，不含 `m_activated` 那道）——两条都断"回到原位 + 裂隙熄灭"。
    // 存在 + 唯一（"每人一个"）半边：绑定的那口 pad 必须**就在落点房里**、`portalVFX` 亮着、
    // 且本端**只有一口**亮着。返回绑定的 pad 供返回半边直接使用。
    // 注意**不用** `room.GetComponentsInRoom<TeleporterController>()` 找 pad：它内部是
    // `FindObjectsOfType`（只见活物件）⇒ 未唤醒房里的 pad 会查不到（实测
    // `r1-20260922-191010-164`：客户端落进 11,128 后查不到那口 pad，返回半边拿到 null）。
    // 玩家身上的 `m_returnTeleporter` 才是权威身份，房间归属按 pad 自己的位置解析。
    private TeleporterController MapTeleportRiftPresenceHalf(RoomHandler landed, string who)
    {
        PlayerController player = MapTeleportLocalPlayer();
        TeleporterController bound = MapTeleportBoundReturnPad(player);
        RoomHandler padRoom = null;
        try
        {
            Dungeon dungeon = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
            if (bound != null && bound.transform != null && dungeon != null)
                padRoom = dungeon.GetRoomFromPosition(
                    bound.transform.position.XY().ToIntVector2(VectorConversions.Floor));
        }
        catch (Exception) { }
        int lit = MapTeleportReturnRiftCount();
        Check(bound != null && padRoom != null && landed != null && padRoom == landed,
            "the return rift of " + who + " sits in the room it landed in (padRoom="
                + (padRoom != null ? padRoom.area.basePosition.ToString() : "none")
                + " landed=" + (landed != null ? landed.area.basePosition.ToString() : "none") + ")");
        Check(bound != null && bound.portalVFX != null && bound.portalVFX.gameObject.activeSelf,
            "the rift is lit on the landing pad of " + who + " (portalVFX active)");
        Check(lit == 1,
            "exactly one rift is lit on " + who + " (per-player uniqueness, riftCount=" + lit + ")");
        Log("MAPTELEPORT-RIFT role=" + role + " landed="
            + (landed != null ? landed.area.basePosition.ToString() : "none")
            + " padRoom=" + (padRoom != null ? padRoom.area.basePosition.ToString() : "none")
            + " lit=" + lit + " bound=" + (bound != null ? 1 : 0)
            + " cached=" + MapTeleportCachedSpot(player).ToString("F2"));
        return bound;
    }

    private IEnumerator MapTeleportReturnHalf(TeleporterController pad, RoomHandler origin, Vector2 departure)
    {
        PlayerController player = MapTeleportLocalPlayer();
        if (pad == null)
        {
            Check(false, "the return rift resolved a real pad before the return half (no native binding on this end)");
            yield break;
        }
        float until = Time.unscaledTime + 5f;
        while (Time.unscaledTime < until && !MapTeleportPadActivated(pad)) yield return null;
        bool activated = MapTeleportPadActivated(pad);
        Log("MAPTELEPORT-RIFT-PAD role=" + role + " activated=" + (activated ? 1 : 0)
            + " padRoom=" + (pad != null && pad.transform != null
                ? pad.transform.position.XY().ToIntVector2(VectorConversions.Floor).ToString() : "none"));
        if (activated) pad.Interact(player);
        else
        {
            Log("MAPTELEPORT-RETURN-GAP role=" + role
                + " reason=pad-not-activated (the native click gate needs a cleared pad room; falling back to the same native entry Interact uses)");
            player.AttemptReturnTeleport(pad);
        }
        yield return WaitFor("the native return lands the player back in the room it left from",
            delegate { return player.CurrentRoom == origin; }, 12f);
        Vector2 back = MapTeleportUnitPosition(player);
        Check(player.CurrentRoom == origin,
            "the return rift brings the player back to the room it teleported from (origin="
                + (origin != null ? origin.area.basePosition.ToString() : "none") + ")");
        Check(Vector2.Distance(back, departure) <= 0.75f,
            "the return rift lands on the departure position (departure=" + departure.ToString("F2")
                + " back=" + back.ToString("F2") + ")");
        yield return YieldUnscaled(0.2f);
        // 原生 `HandleTeleport(isReturnTeleport: true)` 的收尾**在房间切换之后**：还原渲染器 →
        // 抵达 VFX → `WaitForSeconds(0.75f)` → 离开 VFX → `WaitForSeconds(0.25f)` →
        // `teleporter.ClearReturnActive(); m_returnTeleporter = null;`
        // （`decompiled/PlayerController.cs:3419-3446`）⇒ 绑定与熄灭必须**有界等**，不能固定等一小段。
        yield return WaitFor("the native return finishes its tail (binding cleared)",
            delegate { return !player.CanReturnTeleport; }, 8f);
        Check(!player.CanReturnTeleport,
            "the return consumes the native return binding (m_returnTeleporter cleared)");
        Check(pad.portalVFX == null || !pad.portalVFX.gameObject.activeSelf,
            "the rift closes after the return (portalVFX inactive)");
        int left = MapTeleportReturnRiftCount();
        Check(left == 0, "no rift stays lit after the return (riftCount=" + left + ")");
    }

    private IEnumerator RunMapTeleportStage()
    {
        PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        Dungeon dungeon = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
        RoomHandler current = player != null ? player.CurrentRoom : null;
        Check(player != null && dungeon != null && dungeon.data != null && dungeon.data.rooms != null
            && current != null, "the map teleport stage runs on a loaded floor with the player in a room");
        if (failed) yield break;

        int candidates = 0;
        for (int i = 0; i < dungeon.data.rooms.Count; i++)
        {
            RoomHandler room = dungeon.data.rooms[i];
            if (room != null && room != current && room.area != null && !room.IsSecretRoom
                && !room.RevealedOnMap) candidates++;
        }
        Check(candidates >= 1,
            "the floor offers at least one unrevealed non-secret room for the refusal half (candidates="
                + candidates + ")");
        if (failed) yield break;

        MinimapUIController ui = MapTeleportResolveController();
        Check(ui != null, "the native MinimapUIController resolves while the party stands on the floor");
        if (ui == null) yield break;
        FieldInfo targetField = typeof(MinimapUIController).GetField("m_currentTeleportTarget", Hidden);
        MethodInfo attempt = typeof(MinimapUIController).GetMethod("AttemptTeleport", Hidden);
        Check(targetField != null && attempt != null,
            "the native map teleport entry points resolve by name (m_currentTeleportTarget / AttemptTeleport)");
        if (targetField == null || attempt == null) yield break;

        // 执行半边（B 的 grant、A 的本地）目标必须**带原生传送器**（头注的协程判空依据）。
        List<RoomHandler> padRooms = MapTeleportPadRooms();
        Check(padRooms.Count >= 1,
            "the floor offers at least one non-entrance room carrying a native TeleporterController (padRooms="
                + padRooms.Count + ")");
        if (failed) yield break;

        RoomHandler refuseTarget = null;
        for (int i = 0; i < dungeon.data.rooms.Count; i++)
        {
            RoomHandler room = dungeon.data.rooms[i];
            if (room == null || room == current || room.area == null || room.IsSecretRoom || room.RevealedOnMap)
                continue;
            refuseTarget = room;
            break;
        }
        if (refuseTarget == null)
        {
            Check(false, "the map teleport stage resolved its refusal target room");
            yield break;
        }
        RoomHandler grantTarget = padRooms[0];
        RoomHandler hostTarget = padRooms[padRooms.Count > 1 ? 1 : 0];
        // 遗留 6 的返回半边要求落点房"已清"（原生返回门与 pad 的 `m_activated` 都看这个），
        // 所以优先挑当前就清的传送器房；挑不到就按原序用，返回半边会以具名缺口记下来（不冒充通过）。
        List<RoomHandler> clearPads = new List<RoomHandler>();
        for (int i = 0; i < padRooms.Count; i++)
            if (padRooms[i].CanTeleportFromRoom()) clearPads.Add(padRooms[i]);
        if (clearPads.Count > 0) grantTarget = clearPads[0];
        if (clearPads.Count > 1) hostTarget = clearPads[1];
        else if (clearPads.Count == 1 && padRooms.Count > 1 && padRooms[1] != clearPads[0])
            hostTarget = padRooms[1];
        else if (clearPads.Count == 1) hostTarget = clearPads[0];
        Log("MAPTELEPORT-PADS role=" + role + " pads=" + padRooms.Count + " clear=" + clearPads.Count);
        Log("MAPTELEPORT-TARGETS role=" + role + " refuse=" + refuseTarget.area.basePosition
            + " grant=" + grantTarget.area.basePosition + " host=" + hostTarget.area.basePosition
            + " padRooms=" + padRooms.Count);

        RoomHandler snapRoom = current;
        long refusedBefore = Field<long>("mapTeleportVisitedRefused");
        long sentBefore = Field<long>("mapTeleportRequestsSent");
        long grantedBefore = Field<long>("mapTeleportGranted");
        long executedBefore = Field<long>("mapTeleportExecuted");
        Log("MAPTELEPORT-START role=" + role + " candidates=" + candidates
            + " refused=" + refusedBefore + " sent=" + sentBefore
            + " granted=" + grantedBefore + " executed=" + executedBefore);
        Mark("maptp-snap");
        yield return WaitFor("all four snapshot the pre-teleport map state",
            delegate { return AllMarked("maptp-snap"); }, 30f);
        if (failed) yield break;

        if (role == "B")
        {
            // ① 裁定核心：未揭示房必须被同步拒绝，线上一个字节都不许有。
            targetField.SetValue(ui, refuseTarget);
            attempt.Invoke(ui, null);
            yield return YieldUnscaled(0.8f);
            long refused = Field<long>("mapTeleportVisitedRefused");
            long sent = Field<long>("mapTeleportRequestsSent");
            Check(refused == refusedBefore + 1,
                "an unrevealed room is refused by the visited-only assertion (visitedRefused "
                    + refusedBefore + " -> " + refused + ")");
            Check(sent == sentBefore,
                "the refused attempt never put a request on the wire (requestsSent=" + sent + ")");
            Check(player.CurrentRoom == snapRoom,
                "the refused attempt leaves the player in the entrance room");

            // ② 放行半边：原生揭示 → 0xA2/0xA3 事务 → 原生执行（执行侧两道原生门先预检：
            //    发起房 CanTeleportFromRoom、目标房 CanTeleportToRoom——后者要 TeleportersActive，
            //    照原生 DelayedRoomReset 的写法置 forceTeleportersActive）。
            if (Minimap.Instance != null)
                Minimap.Instance.RevealMinimapRoom(grantTarget, true, false, false);
            yield return WaitFor("the grant target is revealed on the initiating end",
                delegate { return grantTarget.RevealedOnMap; }, 5f);
            if (failed) yield break;
            grantTarget.forceTeleportersActive = true;
            Check(player.CurrentRoom != null && player.CurrentRoom.CanTeleportFromRoom(),
                "the room the player teleports FROM satisfies the native CanTeleportFromRoom gate");
            Check(grantTarget.CanTeleportToRoom(),
                "the granted room satisfies the native CanTeleportToRoom gate (forceTeleportersActive)");
            if (failed) yield break;
            targetField.SetValue(ui, grantTarget);
            Vector2 departure = MapTeleportUnitPosition(player);
            attempt.Invoke(ui, null);
            yield return WaitFor("the granted map teleport executes on the initiating end",
                delegate { return Field<long>("mapTeleportExecuted") >= executedBefore + 1; }, 8f);
            long granted = Field<long>("mapTeleportGranted");
            long executed = Field<long>("mapTeleportExecuted");
            long timeouts = Field<long>("mapTeleportTimeouts");
            Check(executed >= executedBefore + 1,
                "the host's verdict grants the transaction and the native teleport executes (granted "
                    + granted + " executed " + executedBefore + " -> " + executed
                    + " timeouts=" + timeouts + ")");
            yield return WaitFor("the native teleport lands the player in the granted room",
                delegate { return player.CurrentRoom == grantTarget; }, 6f);
            Check(player.CurrentRoom == grantTarget,
                "the player now stands in the granted visited room (" + grantTarget.area.basePosition + ")");

            // ④ 遗留 6（Return rift，"每人一个"）：原生在落地那一刻给**本端玩家**绑上落点那口 pad
            //    并点亮它的 `portalVFX`（= 那团旋转紫色裂隙）。
            yield return WaitFor("the native return rift goes live on the initiating end",
                delegate { return player.CanReturnTeleport; }, 6f);
            TeleporterController grantPad = MapTeleportRiftPresenceHalf(grantTarget, "the initiating end");
            yield return MapTeleportReturnHalf(grantPad, snapRoom, departure);
            // ④b "每人一个"的**替换语义**（第二次传送把绑定点换到新的落点、旧那口熄灭）：
            // 原生依据在 `decompiled/PlayerController.cs:3438-3445`（`ClearReturnActive()` 旧的 +
            // `SetReturnActive()` 新的），本夹具**不做第二轮传送的读数** —— 实测
            // `r1-20260922-191010-164`：那一轮额外传送 + 返回把客户端压到 p95≈48.5ms，并诱发
            // `LINK-EXPIRED`（主机那边 B 掉线、整跑 INVALID）。要补的话得先把这条链路变便宜，
            // 属下一轮的事；**如实声明为未覆盖边界**，不冒充通过。
            Log("MAPTELEPORT-RETURN-GAP role=" + role
                + " reason=replace-half-not-measured (A-level: PlayerController.cs:3438-3445 clears the previous rift; a second live teleport was removed after r1-20260922-191010-164)");
        }
        else if (role == "A")
        {
            // ③ 主机本地半边：不经事务（requestsSent / executed 恒 0），原生直接执行
            //    （同 B：执行侧两道原生门先预检 + forceTeleportersActive）。
            if (Minimap.Instance != null)
                Minimap.Instance.RevealMinimapRoom(hostTarget, true, false, false);
            yield return WaitFor("the host's own target is revealed on the authority",
                delegate { return hostTarget.RevealedOnMap; }, 5f);
            if (failed) yield break;
            hostTarget.forceTeleportersActive = true;
            Check(player.CurrentRoom != null && player.CurrentRoom.CanTeleportFromRoom(),
                "the room the host teleports FROM satisfies the native CanTeleportFromRoom gate");
            Check(hostTarget.CanTeleportToRoom(),
                "the host's target room satisfies the native CanTeleportToRoom gate (forceTeleportersActive)");
            if (failed) yield break;
            targetField.SetValue(ui, hostTarget);
            Vector2 hostDeparture = MapTeleportUnitPosition(player);
            attempt.Invoke(ui, null);
            yield return WaitFor("the host's own map teleport executes natively",
                delegate { return player.CurrentRoom == hostTarget; }, 6f);
            Check(player.CurrentRoom == hostTarget,
                "the host teleports through the native path of the same entry ("
                    + hostTarget.area.basePosition + ")");
            Check(Field<long>("mapTeleportRequestsSent") == 0,
                "the host's own teleport never puts a request on the wire (requestsSent="
                    + Field<long>("mapTeleportRequestsSent") + ")");
            Check(Field<long>("mapTeleportExecuted") == 0,
                "the host's own teleport does not run through the client verdict path (executed="
                    + Field<long>("mapTeleportExecuted") + ")");

            // ④ 遗留 6 的主机半边：主机本地那次传送同样应当拿到"返回裂隙"（同一条原生落地路径）。
            yield return WaitFor("the native return rift goes live on the authority",
                delegate { return player.CanReturnTeleport; }, 6f);
            TeleporterController hostPad = MapTeleportRiftPresenceHalf(hostTarget, "the authority");
            yield return MapTeleportReturnHalf(hostPad, snapRoom, hostDeparture);
        }
        else
        {
            // C/D：只读 —— 同期自己的房间一动不动，也**不该有**自己的返回裂隙（"每人一个"的负半边：
            // 裂隙跟着**传送的那个人**走，不会跑到没传送的端上）。
            yield return YieldUnscaled(0.1f);
            Check(player.CurrentRoom == snapRoom,
                "an uninvolved end keeps its own room while the others teleport");
            int lit = MapTeleportReturnRiftCount();
            Check(!player.CanReturnTeleport && lit == 0,
                "an uninvolved end carries no return rift of its own (canReturn="
                    + (player.CanReturnTeleport ? 1 : 0) + " riftCount=" + lit + ")");
        }

        Mark("maptp-work");
        yield return WaitFor("all four finished their map teleport work",
            delegate { return AllMarked("maptp-work"); }, 40f);
        if (failed) yield break;

        if (role == "A")
        {
            long served = Field<long>("mapTeleportGranted");
            Check(served >= grantedBefore + 1,
                "the authority served the client's map teleport request through the 0xA2/0xA3 transaction (granted "
                    + grantedBefore + " -> " + served + ")");
        }
        if (role == "C" || role == "D")
        {
            Check(player.CurrentRoom == snapRoom,
                "an uninvolved end still holds its own room after the whole map teleport stage");
            int lit = MapTeleportReturnRiftCount();
            Check(!player.CanReturnTeleport && lit == 0,
                "an uninvolved end still carries no return rift after the whole stage (canReturn="
                    + (player.CanReturnTeleport ? 1 : 0) + " riftCount=" + lit + ")");
        }
        Log("MAPTELEPORT-RIFT-END role=" + role
            + " canReturn=" + (player.CanReturnTeleport ? 1 : 0)
            + " riftCount=" + MapTeleportReturnRiftCount()
            + " room=" + (player.CurrentRoom != null ? player.CurrentRoom.area.basePosition.ToString() : "none")
            + " snap=" + (snapRoom != null ? snapRoom.area.basePosition.ToString() : "none"));
        Log("MAPTELEPORT role=" + role
            + " executed=" + Field<long>("mapTeleportExecuted")
            + " granted=" + Field<long>("mapTeleportGranted")
            + " rejected=" + Field<long>("mapTeleportRejected")
            + " timeouts=" + Field<long>("mapTeleportTimeouts")
            + " visitedRefused=" + Field<long>("mapTeleportVisitedRefused")
            + " stale=" + Field<long>("mapTeleportStaleVerdicts")
            + " sent=" + Field<long>("mapTeleportRequestsSent")
            + " retries=" + Field<long>("mapTeleportRequestRetries"));
    }
}
