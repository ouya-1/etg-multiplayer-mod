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
    //     2) 目标非空；**本端已访问断言** `RoomHandler.RevealedOnMap`（裁定核心；拒绝计数可见）；
    //     3) 上行 `MsgMapTeleportRequest`（0xA2，带目标房基准格坐标与 txn，0.5s 有界重发）；
    //     4) 收到 `MsgMapTeleportVerdict`（0xA3，txn 匹配）放行 ⇒ 原生 `AttemptTeleportToRoom`
    //        对本进程全部玩家执行（4P 拓扑 = 每进程 1 人）；拒绝/超时 ⇒ 不传送（fail closed）。
    //   主机 链路校验"目标格在本层房间表里解析得出同一房间"后回 verdict；主机自己的传送不走事务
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

        // 只读诊断计数（有界；进 diag 行）。
        private long mapTeleportRequestsSent, mapTeleportRequestRetries;
        private long mapTeleportGranted, mapTeleportRejected, mapTeleportTimeouts;
        private long mapTeleportExecuted, mapTeleportVisitedRefused, mapTeleportStaleVerdicts;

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
            if (plugin.link != LinkState.Connected || plugin.mySlot == 0
                || plugin.ClientRecoveryBlocked || plugin.gunSoulReset != null || plugin.gunSoulWorldRecovering)
                return false;

            // 授权语义（裁定原文"只允许跳到已访问房间"）：本端迷雾状态只有本端知道，
            // `RevealedOnMap` 是原生"已在地图上揭示"标志（`Minimap.RevealMinimapRoomInternal` 写入）。
            if (!target.RevealedOnMap)
            {
                plugin.mapTeleportVisitedRefused++;
                return false;
            }
            if (!target.TeleportersActive && (GameManager.Instance == null || !GameManager.Instance.InTutorial))
            {
                plugin.LogBoth("Map teleport refused: revealed room has no active teleporter: " + target.GetRoomName());
                plugin.mapTeleportVisitedRefused++;
                return false;
            }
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
            if (target == null) return;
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
            // 目标房的基准格坐标。用 `area.basePosition`（`decompiled/Minimap.cs:1040` 证实的
            // `room.area.basePosition` 口径 = 绝对格，与主机侧 `GetAbsoluteRoomFromPosition`
            // 反查同一坐标系；`RoomHandler` 类不在 dump 里，不赌它有 `absolutePosition` 属性）。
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
            if (!IsClient || mapTeleportPendingTxn == 0u || mapTeleportPendingRoom == null) return;
            if (mapTeleportPendingFloor != myFloor)
            {
                ResetMapTeleportPending();
                return;
            }
            if (mapTeleportPendingAttempts >= MapTeleportMaxAttempts)
            {
                // 没等到 verdict：不传送（授权是 fail closed 的；诊断可见，不留悬空 pending）。
                mapTeleportTimeouts++;
                ResetMapTeleportPending();
                return;
            }
            if (Time.unscaledTime >= mapTeleportPendingNextAt) SendMapTeleportRequest();
        }

        private void ResetMapTeleportPending()
        {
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
            if (txn != mapTeleportPendingTxn || mapTeleportPendingRoom == null || mapTeleportPendingFloor != myFloor)
            {
                if (mapTeleportPendingRoom != null && mapTeleportPendingFloor != myFloor)
                    ResetMapTeleportPending();
                // 迟到/错位的 verdict（pending 已超时放弃、切层失效或被新请求顶掉）：不执行任何动作。
                mapTeleportStaleVerdicts++;
                return;
            }
            RoomHandler target = mapTeleportPendingRoom;
            ResetMapTeleportPending();
            if (verdict != MapTeleportWire.VerdictGrant)
            {
                mapTeleportRejected++;
                return;
            }
            mapTeleportGranted++;
            ExecuteMapTeleport(target);
        }

        // 放行后的原生执行（照原方法体：对本进程全部玩家传送；4P 拓扑 = 每进程 1 人）。
        private void ExecuteMapTeleport(RoomHandler target)
        {
            GameManager manager = GameManager.Instance;
            if (target == null || manager == null) return;
            if (manager.IsLoadingLevel || clientBossIntro || localDowned) return;
            if (sessionStarted && IsClient && (link != LinkState.Connected || mySlot == 0
                || ClientRecoveryBlocked || gunSoulReset != null || gunSoulWorldRecovering))
                return;
            if (Minimap.Instance != null && Minimap.Instance.PreventAllTeleports) return;
            if (GameUIRoot.Instance != null && GameUIRoot.Instance.DisplayingConversationBar) return;
            if (!target.TeleportersActive && !manager.InTutorial)
            {
                LogBoth("Map teleport cancelled: target teleporter no longer active: " + target.GetRoomName());
                return;
            }
            PlayerController[] players = manager.AllPlayers;
            if (players == null) return;
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController player = players[i];
                if (player != null && player.CurrentRoom != null && player.CurrentRoom.CompletelyPreventLeaving)
                    return;
            }
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController player = players[i];
                if (player != null) player.AttemptTeleportToRoom(target);
            }
            mapTeleportExecuted++;
        }

        // ---------------------------------------------------------------- 主机：校验并回 verdict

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
            // 主机侧目标校验：目标格必须在**本层**房间表里解析得出房间（同层存在性 = 主机能验的
            // 全部；"该端是否已访问"是发起端的本地事实，主机不知迷雾）。
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null
                && roomX == Math.Floor(roomX) && roomY == Math.Floor(roomY)
                && roomX >= -100000f && roomX <= 100000f && roomY >= -100000f && roomY <= 100000f)
            {
                IntVector2 cell = new IntVector2((int)roomX, (int)roomY);
                RoomHandler resolved = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
                if (resolved != null)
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
                .Append('/').Append(mapTeleportRequestsSent).Append('/').Append(mapTeleportRequestRetries);
            return mapTeleportDiagScratch.ToString();
        }

        private readonly StringBuilder mapTeleportDiagScratch = new StringBuilder(80);
    }
}
