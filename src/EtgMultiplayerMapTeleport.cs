using System;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-19①（Revision 65 批次）：地图点选传送 —— 两个新交互入口里的"地图 UI 点选"半边。
    //
    // 链路（授权语义见 `MapTeleportWire` 文件头）：
    //   客户端 `MinimapUIController.AttemptTeleport` 的 prefix 拦下原方法：
    //     1) 原生三门逐条复查（`PreventAllTeleports` / 对话栏 / `CompletelyPreventLeaving`）——
    //        被拦下的原方法体不会自己跑它们；
    //     2) 本端已揭示、传送点已启用；目的房与玩家均通过原生门禁；
    //     3) 上行 `MsgMapTeleportRequest`（0xA2，带目标房基准格坐标与 txn，0.5s 有界重发）；
    //     4) 收到 `MsgMapTeleportVerdict`（0xA3，txn 匹配）放行 ⇒ 原生 `AttemptTeleportToRoom`
    //        对本进程全部玩家执行，异步确认到达后才算成功；拒绝/超时 ⇒ 不传送。
    //   主机 校验本层房间基准格与权威战斗/封门状态后回 verdict；主机自己的传送不走事务
    //        （权威、本地执行，原生照跑）；无会话时 prefix 全程放行原生（单机行为零变化）。
    //   （遗留 1 的另一半"传送到已访问房间" = 上面第 2 步的授权语义本身，同一入口完成。）
    public partial class EtgMultiplayerPlugin
    {
        private const float MapTeleportRetryInterval = 0.5f;
        private const int MapTeleportMaxAttempts = 6;      // 6 × 0.5s = 3s 后放弃（fail closed）

        private static FieldInfo mapTeleportTargetField;
        private bool mapTeleportHooksInstalled;

        // 客户端：在途请求（同时最多一笔）。
        private uint mapTeleportTxnCounter;
        private uint mapTeleportPendingTxn;
        private RoomHandler mapTeleportPendingRoom;
        private int mapTeleportPendingFloor;
        private float mapTeleportPendingNextAt;
        private int mapTeleportPendingAttempts;

        // A granted transaction owns the same floor/room/txn until arrival or cancellation.
        private const float MapTeleportArrivalWindow = 4f;
        private struct MapTeleportTraveller
        {
            public PlayerController player;
            public bool sameRoom, sawInputLock, couldReturn;
        }
        private MapTeleportTraveller[] mapTeleportArrival;
        private float mapTeleportArrivalUntil;

        // 只读诊断计数（有界；进 diag 行）。
        private long mapTeleportRequestsSent, mapTeleportRequestRetries;
        private long mapTeleportGranted, mapTeleportRejected, mapTeleportTimeouts;
        private long mapTeleportExecuted, mapTeleportVisitedRefused, mapTeleportStaleVerdicts;
        private long mapTeleportBlocked, mapTeleportCancelled;

        // ---------------------------------------------------------------- 挂点

        private void InstallMapTeleportHooks(Harmony harmony)
        {
            if (mapTeleportHooksInstalled) return;
            MethodInfo attempt = AccessTools.Method(typeof(MinimapUIController), "AttemptTeleport");
            if (attempt == null)
            {
                LogBoth("Map teleport hooks skipped: MinimapUIController.AttemptTeleport not found.");
                return;
            }
            harmony.Patch(attempt, prefix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("MapTeleportAttemptPrefix",
                    System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.Static)));
            mapTeleportTargetField = AccessTools.Field(typeof(MinimapUIController),
                "m_currentTeleportTarget");
            mapTeleportHooksInstalled = true;
            InstallMinimapDockDropHooks(harmony);
            InstallMinimapCoopHooks(harmony);
            LogBoth("Map teleport hooks applied (visited-only + host room check, fail closed).");
        }

        // 原生 `AttemptTeleport` 的 prefix：return true = 放行原方法（原生门禁与执行照跑）；
        // return false = 已在本 prefix 内完成门禁判定且不执行传送。
        private static bool MapTeleportAttemptPrefix(MinimapUIController __instance)
        {
            if (ConsumeMinimapDockTeleportSuppression()) return false;
            // 原生三门逐条复查（原方法被拦下；放行路径由原生再跑一遍，幂等只读，无害）。
            if (Minimap.Instance != null && Minimap.Instance.PreventAllTeleports) return false;
            if (GameUIRoot.Instance != null && GameUIRoot.Instance.DisplayingConversationBar)
                return false;
            PlayerController[] players = GameManager.Instance != null ? GameManager.Instance.AllPlayers : null;
            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerController player = players[i];
                    if (player != null && player.CurrentRoom != null
                        && player.CurrentRoom.CompletelyPreventLeaving) return false;
                }
            }
            RoomHandler target = CurrentMapTeleportTarget(__instance);
            if (target == null) return false;

            EtgMultiplayerPlugin plugin = Instance;
            // 无会话 / 主机：本地语义与原生一致（主机是权威，自己传自己；单机零变化）。
            if (plugin == null || !plugin.sessionStarted) return true;
            if (!plugin.IsClient) return true;
            plugin.RequestMapTeleport(target);
            return false;
        }

        private static RoomHandler CurrentMapTeleportTarget(MinimapUIController instance)
        {
            if (instance == null || mapTeleportTargetField == null) return null;
            try { return mapTeleportTargetField.GetValue(instance) as RoomHandler; }
            catch (Exception) { return null; }
        }

        // ---------------------------------------------------------------- 客户端：请求与重发

        private void RequestMapTeleport(RoomHandler target)
        {
            PlayerController[] players;
            if (mapTeleportArrival != null) return;
            if (!CanDispatchMapTeleport(target, out players))
            {
                if (target != null && (!target.RevealedOnMap || !target.TeleportersActive))
                    mapTeleportVisitedRefused++;
                else mapTeleportBlocked++;
                return;
            }
            uint txn = ++mapTeleportTxnCounter;
            if (txn == 0u) txn = ++mapTeleportTxnCounter;   // 0 保留不用
            mapTeleportPendingTxn = txn;
            mapTeleportPendingRoom = target;
            mapTeleportPendingFloor = myFloor;
            mapTeleportPendingAttempts = 0;
            mapTeleportPendingNextAt = 0f;
            SendMapTeleportRequest();
        }

        private void SendMapTeleportRequest()
        {
            RoomHandler room = mapTeleportPendingRoom;
            if (room == null || mapTeleportPendingTxn == 0u || !HasManualPeer) return;
            // Both ends identify a room by its exact base cell on the current floor.
            IntVector2 basePos = room.area.basePosition;
            byte[] packet = MapTeleportWire.BuildRequest(mySlot, mapTeleportPendingTxn,
                basePos.x, basePos.y);
            // `SendWorldPacket` 是 void：会话闸门挡掉时内部计入 `worldPacketsDroppedNoSession`，
            // 这里照发不误 —— 重发节奏由 attempts/nextAt 驱动，超时自然放弃（fail closed）。
            SendWorldPacket(packet, manualPeer);
            mapTeleportRequestsSent++;
            if (mapTeleportPendingAttempts > 0) mapTeleportRequestRetries++;
            mapTeleportPendingAttempts++;
            mapTeleportPendingNextAt = Time.unscaledTime + MapTeleportRetryInterval;
        }

        // 每帧推进（与 `TickChestCarry` 同段挂接）：有界重发，超时放弃（fail closed）。
        private void TickMapTeleport(float dt)
        {
            if (mapTeleportPendingTxn == 0u) return;
            if (mapTeleportPendingFloor != myFloor || !IsClient || !sessionStarted || mapTeleportPendingRoom == null)
            {
                ResetMapTeleportPending();
                return;
            }
            float now = Time.unscaledTime;
            if (mapTeleportArrival != null)
            {
                ObserveMapTeleportArrival(now);
                return;
            }
            // The final send owns its entire interval, just like the first five.
            if (now < mapTeleportPendingNextAt) return;
            if (mapTeleportPendingAttempts >= MapTeleportMaxAttempts)
            {
                mapTeleportTimeouts++;
                ResetMapTeleportPending();
                return;
            }
            SendMapTeleportRequest();
        }

        private void ResetMapTeleportPending()
        {
            if (mapTeleportArrival != null) mapTeleportCancelled++;
            mapTeleportArrival = null;
            mapTeleportArrivalUntil = 0f;
            mapTeleportPendingTxn = 0u;
            mapTeleportPendingRoom = null;
            mapTeleportPendingFloor = 0;
            mapTeleportPendingAttempts = 0;
            mapTeleportPendingNextAt = 0f;
        }

        // ---------------------------------------------------------------- 客户端：收 verdict

        private void HandleMapTeleportVerdict(byte[] data)
        {
            uint txn;
            byte verdict;
            byte reason;
            if (!MapTeleportWire.ReadVerdict(data, ProtocolRevision, out txn, out verdict, out reason))
            {
                mapTeleportRejected++;   // 形状坏包与正常拒绝共用计数出口（都有界）
                return;
            }
            // Packets can be handled before the tick on the deadline frame.
            if (mapTeleportPendingFloor != myFloor) ResetMapTeleportPending();
            else if (mapTeleportArrival == null && mapTeleportPendingAttempts >= MapTeleportMaxAttempts
                && Time.unscaledTime >= mapTeleportPendingNextAt)
            {
                mapTeleportTimeouts++;
                ResetMapTeleportPending();
            }
            if (txn != mapTeleportPendingTxn || mapTeleportPendingRoom == null || mapTeleportArrival != null)
            {
                // Late, superseded or duplicate verdict: never dispatch twice.
                mapTeleportStaleVerdicts++;
                return;
            }
            if (verdict != MapTeleportWire.VerdictGrant)
            {
                mapTeleportRejected++;
                ResetMapTeleportPending();
                return;
            }
            mapTeleportGranted++;
            ExecuteMapTeleport(mapTeleportPendingRoom);
        }

        private bool MapTeleportClientReady(GameManager manager, RoomHandler target)
        {
            return sessionStarted && IsClient && link == LinkState.Connected && mySlot != 0
                && !ClientRecoveryBlocked && gunSoulReset == null && !gunSoulWorldRecovering
                && manager != null && !manager.IsLoadingLevel && !clientBossIntro && !localDowned
                && target != null && manager.Dungeon != null && manager.Dungeon.data != null
                && manager.Dungeon.data.rooms != null && manager.Dungeon.data.rooms.Contains(target);
        }

        // Use exactly the same client checks at selection and immediately before dispatch.
        // Preflight everyone before moving anyone; native room methods own special-door rules.
        private bool CanDispatchMapTeleport(RoomHandler target, out PlayerController[] players)
        {
            players = null;
            GameManager manager = GameManager.Instance;
            if (!MapTeleportClientReady(manager, target) || !MapTeleportRoomOpen(target)
                || !target.RevealedOnMap || target.IsSecretRoom
                || Minimap.Instance == null || Minimap.Instance.PreventAllTeleports
                || (GameUIRoot.Instance != null && GameUIRoot.Instance.DisplayingConversationBar)
                || LocalCartKey() != 0) return false;

            players = manager.AllPlayers;
            if (players == null || players.Length == 0) return false;
            bool tutorialTarget = manager.InTutorial && string.Equals(target.GetRoomName(),
                "Tutorial_Room_0065_teleporter", StringComparison.OrdinalIgnoreCase);
            bool allInTarget = true;
            try
            {
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerController player = players[i];
                    if (player == null || player.IsInMinecart || player.IsInCombat
                        || player.CurrentRoom == null || player.CurrentRoom.CompletelyPreventLeaving) return false;
                    bool sameRoom = player.CurrentRoom == target;
                    if (!sameRoom) allInTarget = false;
                    if (!(player.CurrentRoom.CanTeleportFromRoom() && target.CanTeleportToRoom())
                        && !(tutorialTarget && sameRoom)) return false;
                }
                return HasActiveMapTeleporter(target, tutorialTarget && allInTarget);
            }
            catch (Exception error)
            {
                LogBoth("Map teleport check failed: " + error.Message);
                return false;
            }
        }

        private void ExecuteMapTeleport(RoomHandler target)
        {
            PlayerController[] players;
            if (!CanDispatchMapTeleport(target, out players))
            {
                mapTeleportBlocked++;
                ResetMapTeleportPending();
                return;
            }

            MapTeleportTraveller[] travellers = new MapTeleportTraveller[players.Length];
            mapTeleportArrival = travellers;
            mapTeleportArrivalUntil = Time.unscaledTime + MapTeleportArrivalWindow;
            try
            {
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerController player = players[i];
                    travellers[i].player = player;
                    travellers[i].sameRoom = player.CurrentRoom == target;
                    travellers[i].couldReturn = player.CanReturnTeleport;
                    bool hadInput = player.CurrentInputState != PlayerInputState.NoInput;
                    player.AttemptTeleportToRoom(target);
                    if (mapTeleportArrival != travellers) return; // e.g. a synchronous floor reset
                    travellers[i].sawInputLock = hadInput && player.CurrentInputState == PlayerInputState.NoInput;
                }
            }
            catch (Exception error)
            {
                if (mapTeleportArrival == travellers) ResetMapTeleportPending();
                LogBoth("Map teleport cancelled: " + error.Message);
            }
        }

        private void ObserveMapTeleportArrival(float now)
        {
            GameManager manager = GameManager.Instance;
            if (now >= mapTeleportArrivalUntil || !MapTeleportClientReady(manager, mapTeleportPendingRoom))
            {
                ResetMapTeleportPending();
                return;
            }
            PlayerController[] players = manager.AllPlayers;
            if (players == null || players.Length != mapTeleportArrival.Length)
            {
                ResetMapTeleportPending();
                return;
            }
            for (int i = 0; i < players.Length; i++)
            {
                MapTeleportTraveller traveller = mapTeleportArrival[i];
                PlayerController player = traveller.player;
                if (player == null || players[i] != player)
                {
                    ResetMapTeleportPending();
                    return;
                }
                if (player.CurrentRoom != mapTeleportPendingRoom) return;
                // Don't credit walking into the target after a silent refusal. HandleTeleport
                // takes input synchronously and enables return teleport at completion.
                if (!traveller.sawInputLock && (traveller.couldReturn || !player.CanReturnTeleport)) return;
                // For a same-room jump there is no room transition, so wait for completion.
                if (traveller.sameRoom && (!player.CanReturnTeleport
                    || player.CurrentInputState == PlayerInputState.NoInput)) return;
            }
            mapTeleportArrival = null;
            mapTeleportExecuted++;
            ResetMapTeleportPending();
        }

        // ---------------------------------------------------------------- 主机：校验并回 verdict

        private bool CanGrantMapTeleport(RoomHandler room)
        {
            // The native exit query checks ordinary doors without imposing the host's
            // TeleportersActive / fog on the requester. The client still checks both ends.
            try { return MapTeleportRoomOpen(room) && room.CanTeleportFromRoom(); }
            catch (Exception error)
            {
                LogBoth("Map teleport room check failed: " + error.Message);
                return false;
            }
        }

        // `HandleClientWorldPacket` 的 0xA2 分支：参数与该链上其它分支同型（`Peer connection`，
        // 回包走 `connection.handle`）；房间校验与"谁请求的"无关 —— 传送执行在请求端本地。
        private void HandleMapTeleportRequest(byte[] data, Peer connection)
        {
            byte slot;
            uint txn;
            float roomX;
            float roomY;
            if (!MapTeleportWire.ReadRequest(data, ProtocolRevision, out slot, out txn,
                out roomX, out roomY) || connection == null)
            {
                mapTeleportRejected++;
                return;
            }
            byte verdict = MapTeleportWire.VerdictReject;
            byte reason = MapTeleportWire.ReasonMalformed;
            GameManager gm = GameManager.Instance;
            // GetAbsoluteRoomFromPosition may return the *nearest* room, including for
            // off-map cells. Match the exact origin in this floor's room table instead.
            if (sessionStarted && !IsClient && gm != null && !gm.IsLoadingLevel
                && gm.Dungeon != null && gm.Dungeon.data != null && gm.Dungeon.data.rooms != null
                && roomX == Math.Floor(roomX) && roomY == Math.Floor(roomY)
                && roomX >= -100000f && roomX <= 100000f && roomY >= -100000f && roomY <= 100000f)
            {
                RoomHandler resolved = null;
                foreach (RoomHandler room in gm.Dungeon.data.rooms)
                {
                    if (room == null || room.area == null) continue;
                    IntVector2 origin = room.area.basePosition;
                    if (origin.x != (int)roomX || origin.y != (int)roomY) continue;
                    if (resolved != null) { resolved = null; break; }
                    resolved = room;
                }
                if (CanGrantMapTeleport(resolved))
                {
                    verdict = MapTeleportWire.VerdictGrant;
                    reason = MapTeleportWire.ReasonNone;
                }
                else
                {
                    reason = MapTeleportWire.ReasonUnknownRoom;
                }
            }
            if (verdict == MapTeleportWire.VerdictGrant) mapTeleportGranted++;
            else mapTeleportRejected++;
            byte[] reply = MapTeleportWire.BuildVerdict(txn, verdict, reason);
            SendWorldPacket(reply, connection.handle);
        }

        // ---------------------------------------------------------------- 诊断（有界）

        private string DescribeMapTeleport()
        {
            mapTeleportDiagScratch.Length = 0;
            mapTeleportDiagScratch.Append("maptp=");
            mapTeleportDiagScratch
                .Append(mapTeleportExecuted).Append('/').Append(mapTeleportGranted)
                .Append('/').Append(mapTeleportRejected).Append('/').Append(mapTeleportTimeouts)
                .Append('/').Append(mapTeleportVisitedRefused).Append('/').Append(mapTeleportStaleVerdicts)
                .Append('/').Append(mapTeleportRequestsSent).Append('/').Append(mapTeleportRequestRetries)
                .Append(" maptpBlocked=").Append(mapTeleportBlocked)
                .Append(" maptpCancelled=").Append(mapTeleportCancelled);
            return mapTeleportDiagScratch.ToString();
        }

        private readonly StringBuilder mapTeleportDiagScratch = new StringBuilder(80);
    }
}
