using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using tk2dRuntime.TileMap;
using UnityEngine;

namespace EtgMultiplayer
{
    // R11（用户要求：队友需要在小地图显示）。
    //
    // 原生事实（decompiled/Minimap.cs:457-514）：`Minimap.m_playerMarkers` 只在**第一次**
    // `UpdatePlayerPositionExact` 时按 `GameManager.Instance.AllPlayers` 各建一个标记，而每帧定位用的
    // 索引是 `player.IsPrimaryPlayer ? 0 : 1` —— 也就是每个进程只为自己的本地玩家画标记。
    // 四人局里每台机器的本地玩家只有一个，所以另外三个队友在自己屏幕上根本没有地图标记；
    // 去掉头顶小三角之后（2026-09-17 用户确认），屏幕外/换房间时的身份提示就只剩描边，
    // 小地图因此必须补上。
    //
    // 同时修复联机小地图五项已知问题：
    //   1. 本地玩家倒地成幽灵（localDowned）时原生 GetCameraBasePosition 跳过 IsDead 造成 0/0=NaN；
    //   2. 远端 RevealMinimapRoom(..., false) 覆盖本地当前房高亮，以及 OBSCURED 房错画空心+白框；
    //   3. 活着的远端队友小地图图标漏判 PreventMinimapUpdates 与切层抖动；
    //   4. 队友探明/清场房间内传送阵需点亮图标（在 MasteryHiddenFloor 与 Rooms 协同）；
    //   5. 客机 Boss 过场锁图 TemporarilyPreventMinimap 在切层/断线中断时的兜底释放。
    public partial class EtgMultiplayerPlugin
    {
        private const string MinimapMarkerPrefix = "etgm-minimap-slot";
        private const float MinimapWorldScale = 0.125f;
        private const float MinimapQuantise = 0.0625f;

        private readonly Dictionary<int, GameObject> minimapMarkers = new Dictionary<int, GameObject>();
        // 每个远端槽位那个角色自己的地图图标 prefab，在 MakeGhost 里随角色 prefab 一起解析。
        private readonly Dictionary<int, GameObject> ghostMinimapIcons = new Dictionary<int, GameObject>();
        private sealed class MinimapDisplayState
        {
            internal readonly List<int> scratchMinimapLive = new List<int>();
            internal readonly Dictionary<RoomHandler, int> pendingPartyRevealFrames = new Dictionary<RoomHandler, int>();
            internal readonly List<RoomHandler> scratchPartyExploredRooms = new List<RoomHandler>();
            internal bool minimapCoopHooksInstalled;
            internal long minimapMarkersBuilt, minimapMarkersReleased, minimapMarkerFrames, minimapMarkerHiddenFrames, minimapMarkerNoIcon;
            internal readonly List<int> scratchMinimapStale = new List<int>();
        }

        private readonly MinimapDisplayState minimapDisplayState = new MinimapDisplayState();

        private static FieldInfo minimapPlayerMarkersField;
        private static FieldInfo minimapShouldBuildTilemapField;
        private static FieldInfo minimapRevealProcessedMapField;


        private void InstallMinimapCoopHooks(Harmony harmony)
        {
            if (minimapDisplayState.minimapCoopHooksInstalled || harmony == null) return;
            try
            {
                const BindingFlags instanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                const BindingFlags hookFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                minimapPlayerMarkersField = AccessTools.Field(typeof(Minimap), "m_playerMarkers");
                minimapShouldBuildTilemapField = AccessTools.Field(typeof(Minimap), "m_shouldBuildTilemap");
                minimapRevealProcessedMapField = AccessTools.Field(typeof(Minimap), "m_revealProcessedMap");

                int patched = 0;
                MethodInfo getCamBase = typeof(Minimap).GetMethod("GetCameraBasePosition", instanceFlags);
                if (getCamBase != null)
                {
                    harmony.Patch(getCamBase, postfix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("MinimapCameraBasePositionPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo revealRoom = typeof(Minimap).GetMethod("RevealMinimapRoom", instanceFlags, null,
                    new Type[] { typeof(RoomHandler), typeof(bool), typeof(bool), typeof(bool) }, null);
                if (revealRoom != null)
                {
                    harmony.Patch(revealRoom, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("MinimapRevealCoopPrefix", hookFlags)));
                    patched++;
                }
                MethodInfo lateUpdate = typeof(Minimap).GetMethod("LateUpdate", instanceFlags);
                if (lateUpdate != null)
                {
                    harmony.Patch(lateUpdate, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("MinimapLateUpdatePartyFillPrefix", hookFlags)));
                    patched++;
                }
                InstallMinimapTeammateTeleportHook(harmony);
                InstallMinimapTeamEquipmentHooks(harmony);
                LogBoth("Minimap coop hooks installed (" + patched + "/3 methods).");
            }
            catch (Exception e)
            {
                LogBoth("Minimap coop hooks failed: " + e.Message);
            }
            minimapDisplayState.minimapCoopHooksInstalled = true;
        }

        private static void MinimapCameraBasePositionPostfix(Minimap __instance, ref Vector3 __result)
        {
            if (__instance == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            bool resultNaN = float.IsNaN(__result.x) || float.IsNaN(__result.y) || float.IsNaN(__result.z);
            if (!MinimapCoopRules.ShouldFallbackMinimapCameraBasePosition(
                plugin != null && plugin.sessionStarted,
                plugin != null && plugin.localDowned,
                resultNaN))
            {
                return;
            }
            if (minimapPlayerMarkersField != null)
            {
                try
                {
                    List<Tuple<Transform, Renderer>> markers =
                        minimapPlayerMarkersField.GetValue(__instance) as List<Tuple<Transform, Renderer>>;
                    if (markers != null && markers.Count > 0 && markers[0] != null && markers[0].First != null)
                    {
                        Vector3 pos = markers[0].First.position;
                        if (!float.IsNaN(pos.x) && !float.IsNaN(pos.y))
                        {
                            __result = pos.WithZ(-5f);
                            return;
                        }
                    }
                }
                catch (Exception) { }
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (local != null)
            {
                Vector3 world = local.transform.position;
                Vector3 offset = QuantiseMinimapOffset(new Vector3(world.x * MinimapWorldScale,
                    world.y * MinimapWorldScale, 0f));
                __result = (__instance.transform.position + offset).WithZ(-5f);
                return;
            }
            if (resultNaN) __result = __instance.transform.position.WithZ(-5f);
        }

        private static void MinimapRevealCoopPrefix(Minimap __instance, RoomHandler __0, ref bool __3)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            bool isLocalCurrent = local != null && local.CurrentRoom == __0;
            __3 = MinimapCoopRules.ResolveRevealIsCurrentRoom(plugin.sessionStarted, __3, isLocalCurrent);
            if (MinimapCoopRules.ShouldPaintPartyExploredObscuredRoom(
                plugin.sessionStarted,
                plugin.IsRoomExploredByParty(__0),
                isLocalCurrent,
                __0.visibility == RoomHandler.VisibilityStatus.OBSCURED,
                __0.IsSecretRoom))
            {
                plugin.minimapDisplayState.pendingPartyRevealFrames[__0] = Time.frameCount;
            }
        }

        private static void MinimapLateUpdatePartyFillPrefix(Minimap __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.minimapDisplayState.pendingPartyRevealFrames.Count == 0) return;
            if (__instance == null || __instance.tilemap == null || minimapShouldBuildTilemapField == null) return;
            bool shouldBuild;
            try { shouldBuild = (bool)minimapShouldBuildTilemapField.GetValue(__instance); }
            catch (Exception) { return; }
            if (!shouldBuild) return;

            MinimapDisplayState state = plugin.minimapDisplayState;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                state.pendingPartyRevealFrames.Clear();
                return;
            }
            PlayerController local = gm.PrimaryPlayer;
            RoomHandler localRoom = local != null ? local.CurrentRoom : null;
            // RevealMinimapRoomInternal 首次 yield 后才写地砖。同帧其他房间触发的全图构建不能提前消费它。
            int frame = Time.frameCount;
            state.scratchPartyExploredRooms.Clear();
            foreach (KeyValuePair<RoomHandler, int> reveal in state.pendingPartyRevealFrames)
                if (reveal.Value != frame) state.scratchPartyExploredRooms.Add(reveal.Key);

            for (int i = 0; i < state.scratchPartyExploredRooms.Count; i++)
            {
                RoomHandler room = state.scratchPartyExploredRooms[i];
                state.pendingPartyRevealFrames.Remove(room);
                if (room == null || room.visibility != RoomHandler.VisibilityStatus.OBSCURED || room == localRoom
                    || room.OverrideTilemap != null || room.IsSecretRoom)
                {
                    continue;
                }
                PaintPartyExploredObscuredRoom(__instance, gm.Dungeon.data, room);
            }
            state.scratchPartyExploredRooms.Clear();
        }

        private static void PaintPartyExploredObscuredRoom(Minimap minimap, DungeonData data, RoomHandler room)
        {
            if (minimap == null || data == null || room == null || minimap.tilemap == null
                || minimap.indexGrid == null)
            {
                return;
            }
            try
            {
                bool[,] processed = minimapRevealProcessedMapField != null
                    ? minimapRevealProcessedMapField.GetValue(minimap) as bool[,]
                    : null;
                if (processed == null || processed.GetLength(0) != data.Width || processed.GetLength(1) != data.Height)
                {
                    processed = new bool[data.Width, data.Height];
                    if (minimapRevealProcessedMapField != null)
                        minimapRevealProcessedMapField.SetValue(minimap, processed);
                }
                else
                {
                    Array.Clear(processed, 0, processed.GetLength(0) * processed.GetLength(1));
                }

                HashSet<IntVector2> allCells = room.GetCellsAndAllConnectedExitsSlow();
                if (allCells == null) return;
                foreach (IntVector2 item in allCells)
                {
                    CellData cell = data[item];
                    if (cell == null || cell.isSecretRoomCell || cell.isWallMimicHideout) continue;
                    if (!cell.isExitCell)
                    {
                        if (item.x >= 0 && item.y >= 0 && item.x < processed.GetLength(0)
                            && item.y < processed.GetLength(1))
                        {
                            processed[item.x, item.y] = true;
                        }
                        minimap.tilemap.SetTile(item.x, item.y, 0, 49);
                    }
                }
                IntVector2[] cardinals = IntVector2.CardinalsAndOrdinals;
                int width = processed.GetLength(0);
                int height = processed.GetLength(1);
                foreach (IntVector2 item in allCells)
                {
                    for (int i = 0; i < cardinals.Length; i++)
                    {
                        IntVector2 key = item + cardinals[i];
                        if (key.x < 0 || key.x >= width || key.y < 0 || key.y >= height || processed[key.x, key.y])
                            continue;
                        processed[key.x, key.y] = true;
                        CellData cellData = data[key];
                        if (cellData == null) continue;
                        if (cellData.isWallMimicHideout || cellData.type == CellType.WALL
                            || cellData.isExitCell || cellData.isSecretRoomCell)
                        {
                            List<CellData> neighbors = data.GetCellNeighbors(cellData, true);
                            if (neighbors == null || neighbors.Count < 8) continue;
                            int wallTile = minimap.indexGrid.GetIndexGivenSides(
                                IsMinimapFloorSide(neighbors[0]), IsMinimapFloorSide(neighbors[1]),
                                IsMinimapFloorSide(neighbors[2]), IsMinimapFloorSide(neighbors[3]),
                                IsMinimapFloorSide(neighbors[4]), IsMinimapFloorSide(neighbors[5]),
                                IsMinimapFloorSide(neighbors[6]), IsMinimapFloorSide(neighbors[7]));
                            bool bordersRoomFloor = false;
                            for (int n = 0; n < 8; n++)
                            {
                                CellData neighbor = neighbors[n];
                                if (neighbor != null && neighbor.type == CellType.FLOOR
                                    && neighbor.parentRoom != room && !neighbor.isExitCell)
                                {
                                    bordersRoomFloor = true;
                                    break;
                                }
                            }
                            if (!bordersRoomFloor) minimap.tilemap.SetTile(key.x, key.y, 0, wallTile);
                        }
                    }
                }
            }
            catch (Exception) { }
        }

        private static bool IsMinimapFloorSide(CellData neighbor)
        {
            return neighbor != null && neighbor.type != CellType.WALL
                && !neighbor.isExitCell && !neighbor.isWallMimicHideout;
        }

        private static string MinimapMarkerName(int slot)
        {
            return MinimapMarkerPrefix + slot;
        }

        // Called from the ghost drive, after the presentation tick: a marker can only be as visible
        // as the body it stands for, and the body's visibility is decided there.
        private void TickMinimapMarkers(float dt)
        {
            ReleaseAbandonedBossIntroMinimap();
            if (!sessionStarted || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || GameManager.Instance.IsFoyer || gameOverRequested || settlementPending || settlementFinalized)
            {
                ReleaseMinimapMarkers();
                return;
            }
            Minimap minimap = null;
            try { minimap = Minimap.Instance; }
            catch (Exception) { }
            if (minimap == null)
            {
                ReleaseMinimapMarkers();
                return;
            }
            if (!minimap.IsFullscreen) ClearHoveredTeammateTeleport();
            minimapDisplayState.scratchMinimapLive.Clear();
            int localSlot = IsClient ? mySlot : 0;
            if (localDowned && (!IsClient || mySlot > 0))
            {
                PlayerController local = GameManager.Instance.PrimaryPlayer;
                if (local != null)
                {
                    GameObject localMarker = EnsureMinimapMarker(localSlot, minimap);
                    if (localMarker != null)
                    {
                        bool localVisible = local.sprite != null && local.sprite.renderer != null
                            && local.sprite.renderer.enabled && local.CurrentRoom != null
                            && !local.CurrentRoom.PreventMinimapUpdates;
                        ApplyMinimapMarker(localMarker, minimap, local.transform.position,
                            DimMinimapSlotColor(localSlot), localVisible);
                        minimapDisplayState.scratchMinimapLive.Add(localSlot);
                    }
                }
            }
            int floor = IsClient ? myFloor : hostFloorCounter;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer peer = kv.Value;
                GameObject ghost;
                if (!ghosts.TryGetValue(kv.Key, out ghost) || ghost == null) continue;
                bool sameFloorNow = peer.floor == floor;
                float mismatchNow = PeerFloorMismatchSeconds(peer, sameFloorNow);
                if (!MinimapCoopRules.ShouldTrackRemoteMinimapOnFloor(
                    sameFloorNow, mismatchNow, GhostFloorMismatchGraceSeconds)) continue;
                RemotePresentation presentation = PresentationFor(peer.assignedSlot);
                RoomHandler remoteRoom = peer.remoteOccupiedRoom;
                if (remoteRoom == null && dungeon != null && dungeon.data != null)
                {
                    try { remoteRoom = ((Vector2)ghost.transform.position).GetAbsoluteRoom(); }
                    catch (Exception) { }
                }
                bool preventMinimap = remoteRoom != null && remoteRoom.PreventMinimapUpdates;
                bool visible = MinimapCoopRules.ShouldShowRemoteMinimapMarker(
                    presentation != null && presentation.visible, preventMinimap);
                CoopLife life;
                bool downed = coopLives.TryGetValue(peer.assignedSlot, out life) && LifeIsDown(life.phase);
                GameObject marker = EnsureMinimapMarker(peer.assignedSlot, minimap);
                if (marker == null) continue;
                ApplyMinimapMarker(marker, minimap, ghost.transform.position,
                    downed ? DimMinimapSlotColor(peer.assignedSlot) : SlotColor(peer.assignedSlot), visible);
                if (visible) minimapDisplayState.minimapMarkerFrames++;
                else minimapDisplayState.minimapMarkerHiddenFrames++;
                minimapDisplayState.scratchMinimapLive.Add(peer.assignedSlot);
            }
            // A slot with no live ghost (a disconnect, a floor change, a body that went away) must not
            // leave a marker behind: only this module's own objects are destroyed, and only the ones
            // this frame did not drive.
            if (minimapMarkers.Count != minimapDisplayState.scratchMinimapLive.Count) ReleaseMinimapMarkersExceptLive();
        }

        private void ReleaseAbandonedBossIntroMinimap()
        {
            if (!bossRoomViewLease.HasIntroMinimap) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (!MinimapCoopRules.ShouldReleaseAbandonedBossIntroMinimap(
                true, clientBossIntro, sessionStarted,
                gm == null || gm.IsLoadingLevel, gm != null && gm.IsFoyer))
            {
                return;
            }
            bossRoomViewLease.AbandonIntroMinimap();
        }

        private static Vector3 QuantiseMinimapOffset(Vector3 offset)
        {
            return new Vector3(Mathf.Round(offset.x / MinimapQuantise) * MinimapQuantise,
                Mathf.Round(offset.y / MinimapQuantise) * MinimapQuantise, offset.z);
        }

        private static tk2dBaseSprite MarkerSprite(GameObject marker)
        {
            if (marker == null) return null;
            return marker.GetComponent<tk2dBaseSprite>();
        }

        private static void ApplyMinimapMarker(GameObject marker, Minimap minimap, Vector2 world,
            Color color, bool visible)
        {
            if (marker.transform.parent != minimap.transform) marker.transform.parent = minimap.transform;
            marker.transform.position = minimap.transform.position
                + QuantiseMinimapOffset(new Vector3(world.x * MinimapWorldScale,
                    world.y * MinimapWorldScale, -1f));
            tk2dBaseSprite sprite = MarkerSprite(marker);
            if (sprite == null) return;
            if (sprite.renderer != null && sprite.renderer.enabled != visible)
                sprite.renderer.enabled = visible;
            if (sprite.color != color) sprite.color = color;
        }

        private static Color DimMinimapSlotColor(int slot)
        {
            Color color = SlotColor(slot);
            return new Color(color.r * 0.55f, color.g * 0.55f, color.b * 0.55f, color.a);
        }

        private GameObject MinimapIconPrefabFor(int slot)
        {
            GameObject prefab;
            if (ghostMinimapIcons.TryGetValue(slot, out prefab) && prefab != null) return prefab;
            try
            {
                PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                if (local != null && local.minimapIconPrefab != null) return local.minimapIconPrefab;
            }
            catch (Exception) { }
            return null;
        }

        private GameObject EnsureMinimapMarker(int slot, Minimap minimap)
        {
            GameObject marker;
            if (minimapMarkers.TryGetValue(slot, out marker))
            {
                if (marker != null) return marker;
                // The old marker went away with its Minimap (a new floor, a new run): rebuild.
                minimapMarkers.Remove(slot);
            }
            GameObject prefab = MinimapIconPrefabFor(slot);
            if (prefab == null)
            {
                minimapDisplayState.minimapMarkerNoIcon++;
                return null;
            }
            try
            {
                marker = UnityEngine.Object.Instantiate(prefab, minimap.transform.position, Quaternion.identity);
            }
            catch (Exception e)
            {
                minimapDisplayState.minimapMarkerNoIcon++;
                LogBoth("minimap marker for slot " + slot + " could not be created: " + e.Message);
                return null;
            }
            marker.name = MinimapMarkerName(slot);
            marker.transform.parent = minimap.transform;
            tk2dBaseSprite sprite = MarkerSprite(marker);
            if (sprite != null)
            {
                // The native local marker is put on the "Foreground" sorting layer (Minimap.cs:478).
                if (sprite.renderer != null) sprite.renderer.sortingLayerName = "Foreground";
                sprite.color = SlotColor(slot);
            }
            minimapMarkers[slot] = marker;
            minimapDisplayState.minimapMarkersBuilt++;
            GameObject own;
            bool characterIcon = ghostMinimapIcons.TryGetValue(slot, out own) && own != null;
            LogBoth("Minimap marker for slot " + slot + " built from "
                + (characterIcon ? "that character's own icon prefab" : "the local player's icon prefab"));
            return marker;
        }

        private void ReleaseMinimapMarker(int slot)
        {
            if (slot == hoveredTeammateTeleportSlot) ClearHoveredTeammateTeleport();
            GameObject marker;
            if (!minimapMarkers.TryGetValue(slot, out marker)) return;
            minimapMarkers.Remove(slot);
            if (marker != null) UnityEngine.Object.Destroy(marker);
            minimapDisplayState.minimapMarkersReleased++;
        }

        private void ReleaseMinimapMarkersExceptLive()
        {
            minimapDisplayState.scratchMinimapStale.Clear();
            foreach (KeyValuePair<int, GameObject> kv in minimapMarkers)
                if (!minimapDisplayState.scratchMinimapLive.Contains(kv.Key)) minimapDisplayState.scratchMinimapStale.Add(kv.Key);
            for (int i = 0; i < minimapDisplayState.scratchMinimapStale.Count; i++) ReleaseMinimapMarker(minimapDisplayState.scratchMinimapStale[i]);
        }


        private void ClearGhostMinimapIcons()
        {
            ghostMinimapIcons.Clear();
        }

        private void ReleaseGhostMinimapForSlot(int slot)
        {
            ghostMinimapIcons.Remove(slot);
            ReleaseMinimapMarker(slot);
        }

        private void ReleaseMinimapMarkers()
        {
            ClearHoveredTeammateTeleport();
            minimapDisplayState.pendingPartyRevealFrames.Clear();
            minimapDisplayState.scratchPartyExploredRooms.Clear();
            ReleaseAbandonedBossIntroMinimap();
            if (minimapMarkers.Count == 0) return;
            minimapDisplayState.scratchMinimapStale.Clear();
            foreach (KeyValuePair<int, GameObject> kv in minimapMarkers) minimapDisplayState.scratchMinimapStale.Add(kv.Key);
            for (int i = 0; i < minimapDisplayState.scratchMinimapStale.Count; i++) ReleaseMinimapMarker(minimapDisplayState.scratchMinimapStale[i]);
        }
    }
}
