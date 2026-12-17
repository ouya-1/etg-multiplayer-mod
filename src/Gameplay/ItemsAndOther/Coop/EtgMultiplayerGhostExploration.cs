using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        private readonly HashSet<RoomHandler> ghostVisibleRooms = new HashSet<RoomHandler>();
        private static readonly FieldInfo GhostRoomNativeVisible = AccessTools.Field(typeof(RoomHandler), "m_currentlyVisible");
        private readonly GhostExplorationAnchorCore ghostExplorationAnchor = new GhostExplorationAnchorCore();

        private sealed class GhostExplorationAnchorCore
        {
            private SpeculativeRigidbody ghostMovementBody;
            private RoomHandler ghostDepartureRoom;

            internal bool HasDepartureRoom { get { return ghostDepartureRoom != null; } }
            internal bool IsDepartureRoom(RoomHandler room) { return room == ghostDepartureRoom; }

            internal void ApplyDowning(EtgMultiplayerPlugin plugin, PlayerController player)
            {
                if (ghostMovementBody != null) ghostMovementBody.MovementRestrictor -= plugin.RestrictGhostMovement;
                ghostMovementBody = player.specRigidbody;
                ghostMovementBody.MovementRestrictor += plugin.RestrictGhostMovement;
                ghostDepartureRoom = plugin.localDownAnchor.GetAbsoluteRoom();
                if (ghostDepartureRoom != null && !IsPermanentSecretRoom(ghostDepartureRoom)) ghostDepartureRoom = null;
            }

            internal void ObserveInterior(RoomHandler interior)
            {
                if (interior != null && interior != ghostDepartureRoom) ghostDepartureRoom = null;
            }

            internal void DetachMovement(EtgMultiplayerPlugin plugin)
            {
                if (ghostMovementBody != null) ghostMovementBody.MovementRestrictor -= plugin.RestrictGhostMovement;
                ghostMovementBody = null;
            }

            internal void FinishClear() { ghostDepartureRoom = null; }
        }

        private long ghostMovementBlocked;

        private static bool IsPermanentSecretRoom(RoomHandler room)
        {
            return room.WasEverSecretRoom || room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SECRET;
        }

        private bool GhostRoomAllowed(RoomHandler room)
        {
            return room != null && (ghostExplorationAnchor.IsDepartureRoom(room)
                || !IsPermanentSecretRoom(room) && ghostExploredRooms.Contains(room));
        }

        private void RestrictGhostMovement(SpeculativeRigidbody body, IntVector2 previousOffset,
            IntVector2 pixelOffset, ref bool validLocation)
        {
            GameManager gm = GameManager.Instance;
            if (!sessionStarted || !localDowned || !gm.PrimaryPlayer.IsGhost || !validLocation
                || gm.IsLoadingLevel || BraveUtility.isLoadingLevel) return;
            if (ghostExplorationAnchor.HasDepartureRoom)
            {
                RoomHandler interior = ResolveFootprintRoom(SampleRoomFootprint(gm.PrimaryPlayer), null);
                ghostExplorationAnchor.ObserveInterior(interior);
            }
            PixelCollider collider = body.PrimaryPixelCollider;
            IntVector2 lower = collider.LowerLeft;
            IntVector2 upper = collider.UpperRight;
            int minX = Mathf.FloorToInt((lower.x + pixelOffset.x) / 16f);
            int minY = Mathf.FloorToInt((lower.y + pixelOffset.y) / 16f);
            int maxX = Mathf.FloorToInt((upper.x + pixelOffset.x) / 16f);
            int maxY = Mathf.FloorToInt((upper.y + pixelOffset.y) / 16f);
            for (int cellX = minX; cellX <= maxX; cellX++)
                for (int cellY = minY; cellY <= maxY; cellY++)
                {
                    CellData cell = gm.Dungeon.data.GetCellSafe(new IntVector2(cellX, cellY));
                    bool allowed = false;
                    if (cell != null)
                    {
                        if (cell.isExitCell)
                            allowed = GhostRoomAllowed(cell.connectedRoom1) && GhostRoomAllowed(cell.connectedRoom2);
                        else if (cell.isDoorFrameCell && cell.occlusionData.occlusionParentDefintion != null)
                        {
                            RuntimeExitDefinition exit = cell.occlusionData.occlusionParentDefintion;
                            allowed = GhostRoomAllowed(exit.upstreamRoom) && GhostRoomAllowed(exit.downstreamRoom);
                        }
                        else allowed = GhostRoomAllowed(cell.parentRoom);
                    }
                    if (allowed) continue;
                    validLocation = false;
                    ghostMovementBlocked++;
                    return;
                }
        }

        private static bool IsNetworkGhost(PlayerController player)
        {
            return Instance != null && Instance.sessionStarted && player.IsGhost;
        }

        public static void GhostRoomEnter(RoomHandler room, PlayerController player)
        {
            if (!IsNetworkGhost(player)) { room.PlayerEnter(player); return; }
            Instance.ShowGhostRoom(room, player);
            tk2dTileMap tilemap = room.OverrideTilemap != null ? room.OverrideTilemap : GameManager.Instance.Dungeon.MainTilemap;
            if (PhysicsEngine.Instance.TileMap != tilemap)
            {
                PhysicsEngine.Instance.ClearAllCachedTiles();
                PhysicsEngine.Instance.TileMap = tilemap;
            }
            GameManager.Instance.DungeonMusicController.NotifyEnteredNewRoom(room);
            Pixelator.Instance.ProcessRoomAdditionalExits(player.transform.position.IntXY(VectorConversions.Floor), room, false);
        }

        public static void GhostRoomVisible(RoomHandler room, PlayerController player)
        {
            if (!IsNetworkGhost(player)) { room.OnBecameVisible(player); return; }
            Instance.ShowGhostRoom(room, player);
        }

        public static void GhostRoomExit(RoomHandler room, PlayerController player)
        {
            if (!IsNetworkGhost(player)) { room.PlayerExit(player); return; }
            Instance.HideGhostRoom(room, player);
        }

        public static void GhostRoomInvisible(RoomHandler room, PlayerController player)
        {
            if (!IsNetworkGhost(player)) { room.OnBecameInvisible(player); return; }
            Instance.HideGhostRoom(room, player);
        }

        public static void GhostRoomCell(RoomHandler room, PlayerController player, IntVector2 cell, Vector2 corner)
        {
            if (!IsNetworkGhost(player)) { room.PlayerInCell(player, cell, corner); return; }
            Instance.ShowGhostRoom(room, player);
        }

        private void ShowGhostRoom(RoomHandler room, PlayerController player, bool restoring = false)
        {
            if (!restoring && !GhostRoomAllowed(room)) return;
            if (!ghostVisibleRooms.Add(room) && room.visibility == RoomHandler.VisibilityStatus.CURRENT) return;
            room.visibility = RoomHandler.VisibilityStatus.CURRENT;
            room.SetRoomActive(true);
            Pixelator.Instance.ProcessOcclusionChange(player.transform.position.IntXY(VectorConversions.Floor), 1f, room);
            foreach (ObjectVisibilityManager visibility in UnityEngine.Object.FindObjectsOfType<ObjectVisibilityManager>())
                if (visibility.parentRoom == room)
                    visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.CURRENT, false);
        }

        private void HideGhostRoom(RoomHandler room, PlayerController player)
        {
            if (!ghostVisibleRooms.Remove(room) && room.visibility != RoomHandler.VisibilityStatus.CURRENT) return;
            if (IsLivingLocalRoomOccupant(player) && player.CurrentRoom == room) return;
            foreach (Peer peer in remotePlayers.Values)
                if (ResolveRemoteRoom(peer) == room) return;
            room.visibility = RoomHandler.VisibilityStatus.VISITED;
            GhostRoomNativeVisible.SetValue(room, false);
            Pixelator.Instance.ProcessOcclusionChange(player.transform.position.IntXY(VectorConversions.Floor), 0.3f, room);
            foreach (ObjectVisibilityManager visibility in UnityEngine.Object.FindObjectsOfType<ObjectVisibilityManager>())
                if (visibility.parentRoom == room)
                    visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.VISITED, false);
        }

        private void ClearGhostExploration(PlayerController restoring = null)
        {
            ghostExplorationAnchor.DetachMovement(this);
            if (restoring != null && ghostVisibleRooms.Count > 0 && restoring.CurrentRoom != null)
            {
                ShowGhostRoom(restoring.CurrentRoom, restoring, true);
                GhostRoomNativeVisible.SetValue(restoring.CurrentRoom, true);
            }
            if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
                foreach (RoomHandler room in new List<RoomHandler>(ghostVisibleRooms))
                    if (restoring == null || room != restoring.CurrentRoom)
                        HideGhostRoom(room, GameManager.Instance.PrimaryPlayer);
            ghostVisibleRooms.Clear();
            ghostExplorationAnchor.FinishClear();
        }

        public static IEnumerable<CodeInstruction> GhostRoomProcessingTranspiler(IEnumerable<CodeInstruction> original)
        {
            Dictionary<MethodInfo, MethodInfo> replacements = new Dictionary<MethodInfo, MethodInfo>();
            string[] native = { "PlayerEnter", "OnBecameVisible", "PlayerExit", "OnBecameInvisible", "PlayerInCell" };
            string[] replacement = { "GhostRoomEnter", "GhostRoomVisible", "GhostRoomExit", "GhostRoomInvisible", "GhostRoomCell" };
            for (int index = 0; index < native.Length; index++)
                replacements[AccessTools.Method(typeof(RoomHandler), native[index])] =
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement[index]);
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                MethodInfo target = copy.operand as MethodInfo;
                MethodInfo substitute;
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt)
                    && target != null && replacements.TryGetValue(target, out substitute))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = substitute;
                }
                yield return copy;
            }
        }
    }
}
