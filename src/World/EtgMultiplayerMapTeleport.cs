using System;
using System.Collections.Generic;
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
        private static readonly Func<TeleporterController, RoomHandler> MapPadRoom = MapPadGetter<RoomHandler>("m_room");
        private static readonly Func<TeleporterController, bool> MapPadActivated = MapPadGetter<bool>("m_activated");

        private static Func<TeleporterController, T> MapPadGetter<T>(string name)
        {
            FieldInfo field = AccessTools.Field(typeof(TeleporterController), name);
            if (field == null || field.FieldType != typeof(T)) return null;
            var pad = System.Linq.Expressions.Expression.Parameter(typeof(TeleporterController), "pad");
            var value = System.Linq.Expressions.Expression.Field(pad, field);
            return System.Linq.Expressions.Expression.Lambda<Func<TeleporterController, T>>(value, pad).Compile();
        }

        private static readonly MethodInfo MasteryTeleporterActivateMethod =
            AccessTools.Method(typeof(TeleporterController), "Activate");
        private static readonly MethodInfo MasteryMinimapUpdateTeleporterIconMethod =
            AccessTools.Method(typeof(Minimap), "UpdateTeleporterIconForRoom", new Type[] { typeof(RoomHandler) });

        private static FieldInfo mapTeleportTargetField;

        // 客户端：在途请求（同时最多一笔）。
        private readonly MapTeleportRequest mapTeleportRequest = new MapTeleportRequest();
        private RoomHandler mapTeleportPendingRoom;

        // A granted transaction owns the same floor/room/txn until arrival or cancellation.
        private struct MapTeleportTraveller
        {
            public PlayerController player;
            public bool sameRoom, sawInputLock, couldReturn;
        }
        private MapTeleportTraveller[] mapTeleportArrival;

        // ---------------------------------------------------------------- 挂点

        private void InstallMapTeleportHooks(Harmony harmony)
        {
            if (mapTeleportTail.mapTeleportHooksInstalled) return;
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
            mapTeleportTail.mapTeleportHooksInstalled = true;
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
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.TryHandleHoveredTeammateMapTeleport())
                return false;

            RoomHandler target = CurrentMapTeleportTarget(__instance);
            if (target == null) return false;

            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.drillCombatRooms.Contains(target)) return false;
            if (!plugin.IsClient) return plugin.LocalCartKey() == 0;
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
            if (mapTeleportPendingRoom == target && mapTeleportRequest.IsPendingOn(myFloor)) return;
            if (!CanDispatchMapTeleport(target, out players))
            {
                if (target != null && (!target.RevealedOnMap || !target.TeleportersActive))
                    mapTeleportTail.mapTeleportVisitedRefused++;
                else mapTeleportTail.mapTeleportBlocked++;
                return;
            }
            mapTeleportRequest.Begin(myFloor);
            mapTeleportPendingRoom = target;
            SendMapTeleportRequest();
        }

        private void SendMapTeleportRequest()
        {
            RoomHandler room = mapTeleportPendingRoom;
            if (room == null || mapTeleportRequest.Id == 0u || !HasManualPeer) return;
            // Both ends identify a room by its exact base cell on the current floor.
            IntVector2 basePos = room.area.basePosition;
            byte[] packet = MapTeleportWire.BuildRequest(mySlot, mapTeleportRequest.Id,
                basePos.x, basePos.y);
            // `SendWorldPacket` 是 void：会话闸门挡掉时内部计入 `worldPacketsDroppedNoSession`，
            // 这里照发不误 —— 重发节奏由 attempts/nextAt 驱动，超时自然放弃（fail closed）。
            SendWorldPacket(packet, manualPeer);
            mapTeleportTail.mapTeleportRequestsSent++;
            if (mapTeleportRequest.Attempts > 0) mapTeleportTail.mapTeleportRequestRetries++;
            mapTeleportRequest.RecordSend(Time.unscaledTime);
        }

        private MapTeleportRequest.Step AdvanceMapTeleportRequest(float now)
        {
            MapTeleportRequest.Step step = mapTeleportRequest.Evaluate(myFloor, now, mapTeleportArrival != null);
            if (step == MapTeleportRequest.Step.Timeout) mapTeleportTail.mapTeleportTimeouts++;
            if (step == MapTeleportRequest.Step.Timeout || step == MapTeleportRequest.Step.Cancel)
                ResetMapTeleportPending();
            return step;
        }

        // 每帧推进（与 `TickChestCarry` 同段挂接）：有界重发，超时放弃（fail closed）。
        private void TickMapTeleport(float dt)
        {
            if (mapTeleportRequest.Id == 0u) return;
            if (!IsClient || !sessionStarted || mapTeleportPendingRoom == null)
            {
                ResetMapTeleportPending();
                return;
            }
            float now = Time.unscaledTime;
            if (AdvanceMapTeleportRequest(now) == MapTeleportRequest.Step.Retry) SendMapTeleportRequest();
            else if (mapTeleportArrival != null) ObserveMapTeleportArrival(now);
        }

        private void ResetMapTeleportPending()
        {
            if (mapTeleportArrival != null) mapTeleportTail.mapTeleportCancelled++;
            mapTeleportArrival = null;
            mapTeleportTail.mapTeleportArrivalUntil = 0f;
            mapTeleportRequest.Clear();
            mapTeleportPendingRoom = null;
        }

        // ---------------------------------------------------------------- 客户端：收 verdict

        private void HandleMapTeleportVerdict(byte[] data)
        {
            uint txn;
            byte verdict;
            byte reason;
            if (!MapTeleportWire.ReadVerdict(data, ProtocolRevision, out txn, out verdict, out reason))
            {
                mapTeleportTail.mapTeleportRejected++;   // 形状坏包与正常拒绝共用计数出口（都有界）
                return;
            }
            // Packets can be handled before the tick on the deadline frame.
            AdvanceMapTeleportRequest(Time.unscaledTime);
            MapTeleportRequest.Verdict decision = mapTeleportRequest.ClassifyVerdict(txn,
                mapTeleportPendingRoom != null, mapTeleportArrival != null, verdict == MapTeleportWire.VerdictGrant);
            if (decision == MapTeleportRequest.Verdict.Stale)
            {
                // Late, superseded or duplicate verdict: never dispatch twice.
                mapTeleportTail.mapTeleportStaleVerdicts++;
                return;
            }
            if (decision == MapTeleportRequest.Verdict.Reject)
            {
                mapTeleportTail.mapTeleportRejected++;
                ResetMapTeleportPending();
                return;
            }
            mapTeleportTail.mapTeleportGranted++;
            if (TryExecutePendingTeammateMapTeleport(txn)) return;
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
            bool tutorialTarget = manager.InTutorial
                && MapTeleportAdmissionRules.IsTutorialTarget(target.GetRoomName());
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
                    // Keep the destination query lazy and evaluate native doors before the tutorial exception.
                    bool nativeDoorsOpen = player.CurrentRoom.CanTeleportFromRoom() && target.CanTeleportToRoom();
                    if (!MapTeleportAdmissionRules.CanDispatchTraveller(nativeDoorsOpen, tutorialTarget, sameRoom))
                        return false;
                }
                return HasActiveMapTeleporter(target,
                    MapTeleportAdmissionRules.MayUseTutorialBypass(tutorialTarget, allInTarget));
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
                mapTeleportTail.mapTeleportBlocked++;
                ResetMapTeleportPending();
                return;
            }

            MapTeleportTraveller[] travellers = new MapTeleportTraveller[players.Length];
            mapTeleportArrival = travellers;
            mapTeleportTail.mapTeleportArrivalUntil = MapTeleportArrivalRules.Deadline(Time.unscaledTime);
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
            if (MapTeleportArrivalRules.HasExpired(now, mapTeleportTail.mapTeleportArrivalUntil)
                || !MapTeleportClientReady(manager, mapTeleportPendingRoom))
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
                bool inTargetRoom = player.CurrentRoom == mapTeleportPendingRoom;
                // Don't credit walking into the target after a silent refusal. Keep native
                // property reads conditional and in the same order as the original gates.
                bool canReturn = MapTeleportArrivalRules.NeedsReturnEvidence(inTargetRoom,
                    traveller.sawInputLock, traveller.couldReturn) && player.CanReturnTeleport;
                if (!MapTeleportArrivalRules.HasArrivalEvidence(inTargetRoom, traveller.sawInputLock,
                    traveller.couldReturn, canReturn)) return;
                // For a same-room jump there is no room transition, so wait for completion.
                if (traveller.sameRoom)
                {
                    bool canReturnNow = player.CanReturnTeleport;
                    if (!MapTeleportArrivalRules.SameRoomComplete(canReturnNow,
                        canReturnNow && player.CurrentInputState != PlayerInputState.NoInput)) return;
                }
            }
            mapTeleportArrival = null;
            mapTeleportTail.mapTeleportExecuted++;
            ResetMapTeleportPending();
        }

        // ---------------------------------------------------------------- 主机：校验并回 verdict

        private bool CanGrantMapTeleport(RoomHandler room)
        {
            if (drillCombatRooms.Contains(room)) return false;
            // The native exit query checks ordinary doors without imposing the host's
            // TeleportersActive / fog on the requester. The client still checks both ends.
            try
            {
                bool roomOpen = MapTeleportRoomOpen(room);
                return MapTeleportAdmissionRules.CanGrantHostRoom(roomOpen, roomOpen && room.CanTeleportFromRoom());
            }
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
                mapTeleportTail.mapTeleportRejected++;
                return;
            }
            byte verdict = MapTeleportWire.VerdictReject;
            byte reason = MapTeleportWire.ReasonMalformed;
            GameManager gm = GameManager.Instance;
            // GetAbsoluteRoomFromPosition may return the *nearest* room, including for
            // off-map cells. Match the exact origin in this floor's room table instead.
            if (sessionStarted && !IsClient && gm != null && !gm.IsLoadingLevel
                && gm.Dungeon != null && gm.Dungeon.data != null && gm.Dungeon.data.rooms != null
                && MapTeleportAdmissionRules.ValidHostCoordinates(roomX, roomY))
            {
                RoomHandler resolved = null;
                foreach (RoomHandler room in gm.Dungeon.data.rooms)
                {
                    if (room == null || room.area == null) continue;
                    IntVector2 origin = room.area.basePosition;
                    if (!MapTeleportAdmissionRules.IsExactBaseCell(origin.x, origin.y, roomX, roomY)) continue;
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
            if (verdict == MapTeleportWire.VerdictGrant) mapTeleportTail.mapTeleportGranted++;
            else mapTeleportTail.mapTeleportRejected++;
            byte[] reply = MapTeleportWire.BuildVerdict(txn, verdict, reason);
            SendWorldPacket(reply, connection.handle);
        }

        // ---------------------------------------------------------------- 诊断（有界）

        private string DescribeMapTeleport()
        {
            mapTeleportTail.mapTeleportDiagScratch.Length = 0;
            mapTeleportTail.mapTeleportDiagScratch.Append("maptp=");
            mapTeleportTail.mapTeleportDiagScratch
                .Append(mapTeleportTail.mapTeleportExecuted).Append('/').Append(mapTeleportTail.mapTeleportGranted)
                .Append('/').Append(mapTeleportTail.mapTeleportRejected).Append('/').Append(mapTeleportTail.mapTeleportTimeouts)
                .Append('/').Append(mapTeleportTail.mapTeleportVisitedRefused).Append('/').Append(mapTeleportTail.mapTeleportStaleVerdicts)
                .Append('/').Append(mapTeleportTail.mapTeleportRequestsSent).Append('/').Append(mapTeleportTail.mapTeleportRequestRetries)
                .Append(" maptpBlocked=").Append(mapTeleportTail.mapTeleportBlocked)
                .Append(" maptpCancelled=").Append(mapTeleportTail.mapTeleportCancelled);
            return mapTeleportTail.mapTeleportDiagScratch.ToString();
        }

        private sealed class MapTeleportTailState
        {
            internal bool mapTeleportHooksInstalled;
            internal float mapTeleportArrivalUntil;

            // 只读诊断计数（有界；进 diag 行）。
            internal long mapTeleportRequestsSent, mapTeleportRequestRetries;
            internal long mapTeleportGranted, mapTeleportRejected, mapTeleportTimeouts;
            internal long mapTeleportExecuted, mapTeleportVisitedRefused, mapTeleportStaleVerdicts;
            internal long mapTeleportBlocked, mapTeleportCancelled;
            internal readonly StringBuilder mapTeleportDiagScratch = new StringBuilder(80);
        }

        private readonly MapTeleportTailState mapTeleportTail = new MapTeleportTailState();

        private static void TeleporterTeammateActivatePostfix(TeleporterController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || MapPadRoom == null)
                return;
            // The updating controller can be the old fallback, not the hierarchy's current pad.
            plugin.ReconcileMapTeleporter(MapPadRoom(__instance));
        }

        private sealed class MapPadLookupMetricsCore
        {
            private int profiledPadLookups, profiledPadSceneScans;
            private long profiledPadLookupTicks;

            internal int Lookups { get { return profiledPadLookups; } }
            internal int SceneScans { get { return profiledPadSceneScans; } }
            internal long LookupTicks { get { return profiledPadLookupTicks; } }

            internal void BeginLookup() { profiledPadLookups++; }
            internal void BeginSceneScan() { profiledPadSceneScans++; }
            internal void FinishLookup(long started, long finished)
            {
                profiledPadLookupTicks += finished - started;
            }

            internal void ResetWindow()
            {
                profiledPadLookups = profiledPadSceneScans = 0;
                profiledPadLookupTicks = 0;
            }
        }

        private readonly MapPadLookupMetricsCore mapPadLookupMetrics = new MapPadLookupMetricsCore();
        private int mapPadLookups { get { return mapPadLookupMetrics.Lookups; } }
        private int mapPadSceneScans { get { return mapPadLookupMetrics.SceneScans; } }
        private long mapPadLookupTicks { get { return mapPadLookupMetrics.LookupTicks; } }

        private const float MapPadMissRetrySeconds = 0.5f;

        // A pad can be discovered long before activation or the icon refresh can finish.
        // A managed null is a timed miss; a destroyed Unity object invalidates immediately.
        private sealed class MapPadBinding
        {
            public TeleporterController pad;
            public Transform parent, hierarchy;
            public int childCount;
            public float retryAt;
            public GameObject refreshedIcon;
        }

        private readonly Dictionary<RoomHandler, MapPadBinding> mapPadBindings =
            new Dictionary<RoomHandler, MapPadBinding>();

        private static int MapPadChildCount(Transform hierarchy)
        {
            return hierarchy == null ? -1 : hierarchy.childCount;
        }

        private MapPadBinding CachedMapPad(RoomHandler room)
        {
            MapPadBinding binding;
            if (!mapPadBindings.TryGetValue(room, out binding)) return null;
            bool miss = ReferenceEquals(binding.pad, null);
            if (miss && Time.unscaledTime >= binding.retryAt) return null;
            if (room.hierarchyParent != binding.hierarchy || MapPadChildCount(binding.hierarchy) != binding.childCount)
                return null;
            if (miss) return binding;
            if (binding.pad == null || binding.pad.transform.parent != binding.parent
                || MapPadRoom(binding.pad) != room) return null;
            return binding;
        }

        private MapPadBinding DiscoverMapPad(RoomHandler room)
        {
            bool profile = profileEnabled;
            long started = profile ? profileClock.ElapsedTicks : 0L;
            if (profile) mapPadLookupMetrics.BeginLookup();
            TeleporterController pad = room.hierarchyParent == null ? null
                : room.hierarchyParent.GetComponentInChildren<TeleporterController>(true);
            if (pad == null)
            {
                if (profile) mapPadLookupMetrics.BeginSceneScan();
                List<TeleporterController> pads = room.GetComponentsInRoom<TeleporterController>();
                if (pads != null && pads.Count > 0) pad = pads[0];
            }
            if (profile) mapPadLookupMetrics.FinishLookup(started, profileClock.ElapsedTicks);
            if (pad == null || MapPadRoom == null || MapPadRoom(pad) != room) pad = null;

            Transform parent = pad == null ? null : pad.transform.parent;
            MapPadBinding binding;
            if (!mapPadBindings.TryGetValue(room, out binding)
                || !ReferenceEquals(binding.pad, pad) || binding.parent != parent)
            {
                binding = new MapPadBinding { pad = pad, parent = parent };
                mapPadBindings[room] = binding;
            }
            binding.hierarchy = room.hierarchyParent;
            binding.childCount = MapPadChildCount(binding.hierarchy);
            if (pad == null) binding.retryAt = Time.unscaledTime + MapPadMissRetrySeconds;
            return binding;
        }

        // A visible room alone returns TeleportersActive even with no registered/active pad.
        private bool HasActiveMapTeleporter(RoomHandler room, bool tutorial)
        {
            Minimap map = Minimap.Instance;
            GameObject icon;
            if (map == null || !map.RoomToTeleportMap.TryGetValue(room, out icon) || icon == null
                || MapPadActivated == null) return false;
            // Always revalidate selection and dispatch. A nested or count-neutral attachment
            // can escape the cheap hierarchy stamp; publish it for the next eligible repair.
            TeleporterController pad = DiscoverMapPad(room).pad;
            return pad != null && (tutorial || (room.TeleportersActive && MapPadActivated(pad)));
        }

        // Dormant pads never run Update. Reconcile the icon independently of the activation
        // animation; a late registration can install an inactive icon after the reveal.
        private void ReconcileMapTeleporter(RoomHandler room)
        {
            if (!sessionStarted || room == null || !room.RevealedOnMap || room.IsSecretRoom
                || MapPadActivated == null || MasteryTeleporterActivateMethod == null
                || MasteryMinimapUpdateTeleporterIconMethod == null) return;
            Minimap map = Minimap.Instance;
            GameObject icon;
            if (map == null || !map.RoomToTeleportMap.TryGetValue(room, out icon) || icon == null) return;

            MapPadBinding binding = CachedMapPad(room);
            if (binding != null && ReferenceEquals(binding.pad, null)) return;
            if (binding != null && binding.refreshedIcon == icon
                && room.forceTeleportersActive && icon.activeSelf && MapPadActivated(binding.pad)) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null
                || gunSoulReset != null || gunSoulWorldRecovering || (IsClient && ClientRecoveryBlocked)
                || !IsNetworkRoomAuthoritativelyCleared(room)) return;
            PlayerController[] locals = gm.AllPlayers;
            if (locals != null)
                for (int i = 0; i < locals.Length; i++)
                    if (locals[i] != null && locals[i].IsInCombat) return;
            try
            {
                if (binding == null) binding = DiscoverMapPad(room);
                TeleporterController pad = binding.pad;
                if (pad == null) return;
                // Even an already visible icon needs its pending refresh after a UI block.
                binding.refreshedIcon = null;
                if (!MapPadActivated(pad))
                {
                    MasteryTeleporterActivateMethod.Invoke(pad, null);
                    if (!MapPadActivated(pad)) return;
                }

                room.forceTeleportersActive = true;
                if (map.TemporarilyPreventMinimap || (GameUIRoot.Instance != null
                    && GameUIRoot.Instance.DisplayingConversationBar)) return;
                if (!icon.activeSelf) icon.SetActive(true);
                MasteryMinimapUpdateTeleporterIconMethod.Invoke(map, new object[] { room });
                binding.refreshedIcon = icon;
            }
            catch (Exception error)
            {
                // A partially constructed pad must not abort the room-state pass.
                if (!networkRoomLedger.TryLogTeleporterReconcile()) return;
                LogBoth("Map teleporter not ready: " + error.Message);
            }
        }
    }
}
