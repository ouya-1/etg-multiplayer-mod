using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // 小地图点击队友头像传送：
    //   1. 全屏小地图下鼠标悬停（或手柄准星对准）同层存活队友头像时，高亮该头像（白色描边）；
    //   2. 点击确认（经 MinimapUIController.AttemptTeleport，复用原版防拖拽误触阈值）后，
    //      按默认安全规则校验本地与目标队友房间（双方均非战斗、未封门、未倒地），
    //      主机直接执行，客机经 0xA2/0xA3 走主机房间权威校验后执行；
    //   3. 落点取队友位置附近最近的可站立安全 FLOOR 格（避开坑洞/墙体/陷阱），使用原版
    //      PlayerController.TeleportToPoint 播放传送光束并同步切房与同伴跟随。
    public partial class EtgMultiplayerPlugin
    {
        private static FieldInfo minimapTeleportIconSpriteField;
        private int hoveredTeammateTeleportSlot = -1;
        private tk2dBaseSprite hoveredTeammateTeleportSprite;
        private int mapTeleportPendingTeammateSlot = -1;
        private uint mapTeleportPendingTeammateTxn;

        private void InstallMinimapTeammateTeleportHook(Harmony harmony)
        {
            if (harmony == null) return;
            minimapTeleportIconSpriteField = AccessTools.Field(typeof(MinimapUIController),
                "m_currentTeleportIconSprite");
            MethodInfo selectIcon = AccessTools.Method(typeof(MinimapUIController),
                "SelectNearbyTeleportIcon", new Type[] { typeof(Vector2) });
            if (selectIcon == null) return;
            harmony.Patch(selectIcon, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("MinimapSelectTeammateTeleportPostfix",
                    BindingFlags.NonPublic | BindingFlags.Static)));
        }

        private static void MinimapSelectTeammateTeleportPostfix(MinimapUIController __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.UpdateHoveredTeammateMinimapTarget(__instance, __0);
        }

        private void ClearHoveredTeammateTeleport()
        {
            if (hoveredTeammateTeleportSprite != null)
            {
                try { SpriteOutlineManager.RemoveOutlineFromSprite(hoveredTeammateTeleportSprite); }
                catch (Exception) { }
                hoveredTeammateTeleportSprite = null;
            }
            hoveredTeammateTeleportSlot = -1;
        }

        private static void ClearNativeMinimapTeleportSelection(MinimapUIController controller)
        {
            if (controller == null) return;
            if (minimapTeleportIconSpriteField != null)
            {
                try
                {
                    tk2dBaseSprite nativeSprite = minimapTeleportIconSpriteField.GetValue(controller) as tk2dBaseSprite;
                    if (nativeSprite != null) SpriteOutlineManager.RemoveOutlineFromSprite(nativeSprite);
                    minimapTeleportIconSpriteField.SetValue(controller, null);
                }
                catch (Exception) { }
            }
            if (mapTeleportTargetField != null)
            {
                try { mapTeleportTargetField.SetValue(controller, null); }
                catch (Exception) { }
            }
        }

        private bool TryHandleHoveredTeammateMapTeleport()
        {
            if (hoveredTeammateTeleportSlot < 0) return false;
            TryInitiateTeammateMapTeleport(hoveredTeammateTeleportSlot);
            return true;
        }

        private bool CanLocalPlayerInitiateTeammateTeleportNow(out PlayerController[] players)
        {
            players = null;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool isLoading = gm == null || gm.IsLoadingLevel;
            bool isFoyer = gm != null && gm.IsFoyer;
            bool preventAll = !Minimap.HasInstance || Minimap.Instance == null || Minimap.Instance.PreventAllTeleports;
            bool convBar = GameUIRoot.Instance != null && GameUIRoot.Instance.DisplayingConversationBar;
            if (isLoading || isFoyer || preventAll || convBar || !sessionStarted || localDowned
                || gameOverRequested || settlementPending || settlementFinalized || clientBossIntro
                || LocalCartKey() != 0)
            {
                return false;
            }
            if (IsClient && (link != LinkState.Connected || mySlot == 0 || ClientRecoveryBlocked
                || gunSoulReset != null || gunSoulWorldRecovering))
            {
                return false;
            }
            players = gm.AllPlayers;
            if (players == null || players.Length == 0) return false;
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController player = players[i];
                if (player == null || player.healthHaver == null || !player.healthHaver.IsAlive) return false;
                RoomHandler room = player.CurrentRoom;
                bool roomValid = room != null;
                bool roomPreventsLeaving = roomValid && room.CompletelyPreventLeaving;
                bool roomCanTeleportFrom = false;
                if (roomValid)
                {
                    try { roomCanTeleportFrom = room.CanTeleportFromRoom(); }
                    catch (Exception) { roomCanTeleportFrom = false; }
                }
                if (!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                    sessionStarted, isLoading, isFoyer, preventAll, convBar, localDowned,
                    player.IsInCombat, player.IsInMinecart, roomValid, roomPreventsLeaving,
                    roomCanTeleportFrom, LocalCartKey() != 0))
                {
                    return false;
                }
            }
            return true;
        }

        private bool TryResolveEligibleTeammateTarget(int targetSlot, out RoomHandler targetRoom,
            out Vector2 safeSpot, out GameObject markerObj)
        {
            targetRoom = null;
            safeSpot = Vector2.zero;
            markerObj = null;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon == null || dungeon.data == null || dungeon.data.rooms == null) return false;

            int localSlot = IsClient ? mySlot : 0;
            int floor = IsClient ? myFloor : hostFloorCounter;
            Peer matchedPeer = null;
            GameObject matchedGhost = null;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer peer = kv.Value;
                if (peer == null || peer.assignedSlot != targetSlot) continue;
                GameObject ghost;
                if (!ghosts.TryGetValue(kv.Key, out ghost) || ghost == null) return false;
                matchedPeer = peer;
                matchedGhost = ghost;
                break;
            }
            if (matchedPeer == null || matchedGhost == null) return false;

            if (!minimapMarkers.TryGetValue(targetSlot, out markerObj) || markerObj == null) return false;
            tk2dBaseSprite markerSprite = MarkerSprite(markerObj);
            bool markerVisible = markerSprite != null && markerSprite.renderer != null && markerSprite.renderer.enabled;
            bool sameFloor = matchedPeer.floor == floor;
            CoopLife life;
            bool targetDowned = coopLives.TryGetValue(targetSlot, out life) && LifeIsDown(life.phase);

            Vector2 ghostPos = matchedGhost.transform.position;
            RoomHandler room = matchedPeer.remoteOccupiedRoom;
            // Occupancy and the rendered ghost can switch rooms on different frames.
            if (room == null || drillCombatRooms.Count != 0)
            {
                RoomHandler ghostRoom;
                try { ghostRoom = ghostPos.GetAbsoluteRoom(); }
                catch (Exception) { ghostRoom = null; }
                if (drillCombatRooms.Contains(room) || drillCombatRooms.Contains(ghostRoom)) return false;
                if (room == null) room = ghostRoom;
            }
            bool roomValid = room != null && room.area != null && dungeon.data.rooms.Contains(room);
            bool roomPreventsMinimap = roomValid && room.PreventMinimapUpdates;
            bool roomOpen = roomValid && MapTeleportRoomOpen(room);
            bool roomCanTeleportFrom = false;
            if (roomValid)
            {
                try { roomCanTeleportFrom = room.CanTeleportFromRoom(); }
                catch (Exception) { roomCanTeleportFrom = false; }
            }
            if (!MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                targetSlot, localSlot, sameFloor, markerVisible, targetDowned,
                roomValid, roomOpen, roomPreventsMinimap, roomCanTeleportFrom))
            {
                return false;
            }

            Vector2 resolved = ResolveTeammateTeleportSpot(dungeon.data, ghostPos, room);
            if (resolved == Vector2.zero) return false;
            targetRoom = room;
            safeSpot = resolved;
            return true;
        }

        private static Vector2 ResolveTeammateTeleportSpot(DungeonData data, Vector2 desired, RoomHandler targetRoom)
        {
            if (data == null || targetRoom == null) return Vector2.zero;
            Vector2 candidate = MidRunJoinFlow.SafeHotJoinWarpPosition(desired);
            if (candidate != Vector2.zero)
            {
                try
                {
                    if (candidate.GetAbsoluteRoom() == targetRoom) return candidate;
                }
                catch (Exception) { }
            }
            foreach (IntVector2 cell in targetRoom.CellsWithoutExits)
            {
                if (MidRunJoinFlow.IsWalkableHotJoinCell(data, cell, targetRoom))
                    return cell.ToCenterVector2();
            }
            return Vector2.zero;
        }

        private void UpdateHoveredTeammateMinimapTarget(MinimapUIController controller, Vector2 screenPosition)
        {
            Minimap minimap = Minimap.HasInstance ? Minimap.Instance : null;
            PlayerController[] players;
            if (controller == null || minimap == null || !minimap.IsFullscreen || minimap.cameraRef == null
                || !CanLocalPlayerInitiateTeammateTeleportNow(out players))
            {
                ClearHoveredTeammateTeleport();
                return;
            }

            Vector2 viewport = BraveUtility.GetMinimapViewportPosition(screenPosition);
            viewport.x = (viewport.x - 0.5f) * (BraveCameraUtility.ASPECT / 1.7777778f) + 0.5f;
            Vector2 cursorMinimapPos = minimap.cameraRef.ViewportPointToRay(viewport).origin.XY();

            int bestSlot = -1;
            float bestDistSq = float.MaxValue;
            tk2dBaseSprite bestSprite = null;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer peer = kv.Value;
                if (peer == null) continue;
                int slot = peer.assignedSlot;
                RoomHandler targetRoom;
                Vector2 safeSpot;
                GameObject markerObj;
                if (!TryResolveEligibleTeammateTarget(slot, out targetRoom, out safeSpot, out markerObj)) continue;
                tk2dBaseSprite sprite = MarkerSprite(markerObj);
                if (sprite == null) continue;
                Bounds bounds = sprite.GetBounds();
                float maxHalfExtent = Mathf.Max(bounds.extents.x, bounds.extents.y);
                float hitRadius = MinimapCoopRules.ResolveTeammateHoverRadius(maxHalfExtent);
                Vector2 delta = cursorMinimapPos - sprite.WorldCenter;
                float distSq = delta.x * delta.x + delta.y * delta.y;
                if (MinimapCoopRules.IsBetterTeammateHoverCandidate(
                    bestSlot, bestDistSq, slot, distSq, hitRadius * hitRadius))
                {
                    bestSlot = slot;
                    bestDistSq = distSq;
                    bestSprite = sprite;
                }
            }

            if (bestSlot < 0 || bestSprite == null)
            {
                ClearHoveredTeammateTeleport();
                return;
            }

            ClearNativeMinimapTeleportSelection(controller);
            bestSprite.ignoresTiltworldDepth = true;
            if (hoveredTeammateTeleportSprite != bestSprite)
            {
                ClearHoveredTeammateTeleport();
                try { SpriteOutlineManager.AddOutlineToSprite(bestSprite, Color.white); }
                catch (Exception) { }
                hoveredTeammateTeleportSprite = bestSprite;
            }
            hoveredTeammateTeleportSlot = bestSlot;
            if (controller.ControllerCrosshair != null)
            {
                controller.ControllerCrosshair.SpriteName = "minimap_select_square_001";
                if (controller.ControllerCrosshair.SpriteInfo != null)
                    controller.ControllerCrosshair.Size = controller.ControllerCrosshair.SpriteInfo.sizeInPixels * 3f;
                dfPanel panel = controller.ControllerCrosshair.GetComponentInChildren<dfPanel>();
                if (panel != null) panel.IsVisible = true;
            }
        }

        private void TryInitiateTeammateMapTeleport(int targetSlot)
        {
            PlayerController[] players;
            RoomHandler targetRoom;
            Vector2 safeSpot;
            GameObject markerObj;
            if (!CanLocalPlayerInitiateTeammateTeleportNow(out players)
                || !TryResolveEligibleTeammateTarget(targetSlot, out targetRoom, out safeSpot, out markerObj))
            {
                mapTeleportTail.mapTeleportBlocked++;
                return;
            }

            if (!IsClient)
            {
                mapTeleportTail.mapTeleportExecuted++;
                ExecuteTeammateMapTeleport(players, targetRoom, safeSpot, targetSlot);
                return;
            }

            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            if (!MapTeleportClientReady(manager, targetRoom))
            {
                mapTeleportTail.mapTeleportBlocked++;
                return;
            }
            if (mapTeleportArrival != null) return;
            if (mapTeleportPendingTeammateSlot == targetSlot && mapTeleportPendingRoom == targetRoom
                && mapTeleportRequest.IsPendingOn(myFloor))
            {
                return;
            }
            mapTeleportRequest.Begin(myFloor);
            mapTeleportPendingRoom = targetRoom;
            mapTeleportPendingTeammateSlot = targetSlot;
            mapTeleportPendingTeammateTxn = mapTeleportRequest.Id;
            SendMapTeleportRequest();
        }

        private bool TryExecutePendingTeammateMapTeleport(uint txn)
        {
            if (mapTeleportPendingTeammateSlot < 0 || mapTeleportPendingTeammateTxn != txn)
                return false;
            int targetSlot = mapTeleportPendingTeammateSlot;
            RoomHandler authorizedRoom = mapTeleportPendingRoom;
            mapTeleportPendingTeammateSlot = -1;
            mapTeleportPendingTeammateTxn = 0u;
            ResetMapTeleportPending();
            PlayerController[] players;
            RoomHandler currentTargetRoom;
            Vector2 safeSpot;
            GameObject markerObj;
            if (!CanLocalPlayerInitiateTeammateTeleportNow(out players)
                || !TryResolveEligibleTeammateTarget(targetSlot, out currentTargetRoom, out safeSpot, out markerObj)
                || currentTargetRoom != authorizedRoom)
            {
                mapTeleportTail.mapTeleportBlocked++;
                return true;
            }
            mapTeleportTail.mapTeleportExecuted++;
            ExecuteTeammateMapTeleport(players, currentTargetRoom, safeSpot, targetSlot);
            return true;
        }

        private void ExecuteTeammateMapTeleport(PlayerController[] players, RoomHandler targetRoom,
            Vector2 safeSpot, int targetSlot)
        {
            ClearHoveredTeammateTeleport();
            if (players == null || players.Length == 0 || targetRoom == null) return;
            try
            {
                targetRoom.SetRoomActive(true);
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerController player = players[i];
                    if (player == null) continue;
                    Vector2 adjusted = safeSpot;
                    if (player.specRigidbody != null)
                        adjusted = safeSpot - (player.specRigidbody.UnitCenter - player.specRigidbody.Position.UnitPosition);
                    AkSoundEngine.PostEvent("Play_OBJ_teleport_depart_01", player.gameObject);
                    player.TeleportToPoint(adjusted, true);
                    if (player.specRigidbody != null) player.specRigidbody.Velocity = Vector2.zero;
                    if (player.knockbackDoer != null)
                        player.knockbackDoer.TriggerTemporaryKnockbackInvulnerability(1f);
                    StartCoroutine(FinishTeammateTeleportArrival(player, targetRoom));
                }
                LogBoth("Minimap teammate teleport executed: targetSlot=" + targetSlot
                    + " room=" + targetRoom.GetRoomName() + " spot=" + safeSpot);
            }
            catch (Exception error)
            {
                mapTeleportTail.mapTeleportBlocked++;
                LogBoth("Minimap teammate teleport failed: " + error.Message);
            }
        }

        private IEnumerator FinishTeammateTeleportArrival(PlayerController player, RoomHandler targetRoom)
        {
            float deadline = Time.unscaledTime + 3f;
            yield return new WaitForSeconds(0.7f);
            while (player != null && player.CurrentInputState == PlayerInputState.NoInput
                && Time.unscaledTime < deadline)
            {
                yield return null;
            }
            if (player == null || !sessionStarted) yield break;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || gm.IsFoyer) yield break;
            try
            {
                if (player.specRigidbody != null) player.specRigidbody.RecheckTriggers = true;
                if (targetRoom != null && player.CurrentRoom != targetRoom
                    && player.CenterPosition.GetAbsoluteRoom() == targetRoom)
                {
                    player.ForceChangeRoom(targetRoom);
                }
                player.WarpFollowersToPlayer();
            }
            catch (Exception) { }
        }
    }
}
