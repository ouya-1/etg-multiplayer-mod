using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo NativeVisibilityRenderers =
            AccessTools.Field(typeof(ObjectVisibilityManager), "m_renderers");
        private static readonly FieldInfo NativeVisibilityOwner =
            AccessTools.Field(typeof(ObjectVisibilityManager), "m_object");
        private readonly HashSet<RoomHandler> admittedCombatRooms = new HashSet<RoomHandler>();
        private readonly HashSet<AIActor> deferredRoomEngagement = new HashSet<AIActor>();
        private readonly List<AIActor> finishedRoomEngagement = new List<AIActor>();

        private void ResetRemoteRoomState(Peer player)
        {
            player.roomFootprint = new RoomFootprint();
            player.remoteOccupiedRoom = null;
            player.remoteOccupiedFloor = -1;
            // Keep the prior observation until the observer can emit OnExited
            // after checking whether another player still occupies that room.
            activatedPlayerRooms.Remove(player.assignedSlot);
        }

        private static RoomFootprint SampleRoomFootprint(PlayerController player)
        {
            if (player == null || player.specRigidbody == null
                || player.specRigidbody.PrimaryPixelCollider == null) return new RoomFootprint();
            PixelCollider collider = player.specRigidbody.PrimaryPixelCollider;
            IntVector2 min = collider.LowerLeft, max = collider.UpperRight;
            return new RoomFootprint { Present = true, MinX = min.x, MinY = min.y, MaxX = max.x, MaxY = max.y };
        }

        private void WriteRoomFootprint(byte[] packet)
        {
            GameManager gm = GameManager.Instance;
            RoomFootprintWire.Write(packet, SampleRoomFootprint(gm == null ? null : gm.PrimaryPlayer));
        }

        private static CellData FootprintCell(DungeonData data, int x, int y)
        {
            return data.GetCellSafe(PhysicsEngine.PixelToUnit(new IntVector2(x, y))
                .ToIntVector2(VectorConversions.Floor));
        }

        private static RoomHandler InteriorRoom(CellData cell)
        {
            // nearestRoom includes corridors; neither it nor a doorframe is admission.
            return cell == null || cell.isExitCell || cell.isDoorFrameCell ? null : cell.parentRoom;
        }

        private RoomHandler ResolveFootprintRoom(RoomFootprint footprint, RoomHandler previous)
        {
            GameManager gm = GameManager.Instance;
            if (!RoomFootprintWire.Valid(footprint) || gm == null || gm.Dungeon == null
                || gm.Dungeon.data == null) return null;
            DungeonData data = gm.Dungeon.data;
            CellData a = FootprintCell(data, footprint.MinX, footprint.MinY);
            CellData b = FootprintCell(data, footprint.MaxX, footprint.MinY);
            CellData c = FootprintCell(data, footprint.MinX, footprint.MaxY);
            CellData d = FootprintCell(data, footprint.MaxX, footprint.MaxY);
            if (a == null || b == null || c == null || d == null) return null;
            RoomHandler room = InteriorRoom(a);
            if (room != null && InteriorRoom(b) == room && InteriorRoom(c) == room && InteriorRoom(d) == room)
                return room;
            // Crossing the doorway does not repeatedly exit/re-enter the old room.
            // This retention is occupancy only; first admission always passes null.
            if (previous != null && (TouchesRoom(a, previous) || TouchesRoom(b, previous)
                || TouchesRoom(c, previous) || TouchesRoom(d, previous))) return previous;
            return null;
        }

        private static bool TouchesRoom(CellData cell, RoomHandler room)
        {
            return cell.parentRoom == room || (cell.isExitCell
                && (cell.connectedRoom1 == room || cell.connectedRoom2 == room));
        }

        private bool IsLivingLocalRoomOccupant(PlayerController player)
        {
            return !localDowned && player != null && !player.IsGhost
                && player.healthHaver != null && !player.healthHaver.IsDead;
        }

        // A real local OnEntered arms the entry. A blocked footprint or missing snapshot can
        // delay its first application; reading the same accepted snapshot is not a new event.
        private RoomHandler pendingClientRoomEntry;
        private NetworkRoom lastClientDoorState;

        private void SealClientEnteredRoom(RoomHandler room, NetworkRoom state)
        {
            bool onEntry = pendingClientRoomEntry == room;
            if (!onEntry && state == lastClientDoorState) return;
            // Revival can set CurrentRoom directly without an OnEntered; don't interpret
            // the previous room's seal bit or enemy count as an edge in this one.
            NetworkRoom previous = lastClientDoorState;
            if (previous != null && (previous.origin.x != state.origin.x || previous.origin.y != state.origin.y))
                previous = null;
            bool hostSealed = (state.flags & 1) != 0;
            // Bits 1..7 count releases: even if we missed 2 and only saw 1 -> 3, the
            // prior occupant's door was released. Another player's entry (2 -> 3) isn't ours.
            // A release known before this entry is its baseline, not a new action.
            bool mirrorOpened = (state.remoteDoorRevision >> 1) != (previous == null ? 0 : previous.remoteDoorRevision >> 1);
            bool hostOpened = !hostSealed && (mirrorOpened || (previous != null && (previous.flags & 1) != 0));
            bool live = state.enemies > 0;
            bool lateEnemies = live && (previous == null || previous.enemies == 0);
            // The host deliberately doesn't seal its own doors on a synthetic remote entry.
            // Repair a late first wave, but don't replay ON_ENTER on periodic broadcasts.
            bool shouldSeal = hostSealed || (!hostOpened && (onEntry || lateEnemies)
                && RoomEntrySealRules.WillSealOnEntry(room, live, onEntry));
            if (shouldSeal)
            {
                GameManager gm = GameManager.Instance;
                PlayerController local = gm == null ? null : gm.PrimaryPlayer;
                if (!IsLivingLocalRoomOccupant(local) || local.CurrentRoom != room
                    || BossAssemblyHolding(room)
                    || ResolveFootprintRoom(SampleRoomFootprint(local), null) != room) return;
            }
            pendingClientRoomEntry = null;
            lastClientDoorState = state;
            // Clear/unseal remains available even while the occupant is standing in a doorway.
            bool combatCleared = state.remoteDoorRevision == 0 && !live && previous != null && previous.enemies > 0;
            bool hostClearAndOpen = !hostSealed && !live && (state.remoteDoorRevision & 1) == 0;
            if (room.IsSealed == shouldSeal || (!shouldSeal && !hostOpened && !combatCleared && !hostClearAndOpen)) return;

            bool wasApplying = applyingNetworkRoom;
            applyingNetworkRoom = true;
            try
            {
                if (shouldSeal) room.SealRoom(); else room.UnsealRoom();
                currentRoomSealed = room.IsSealed;
                LogBoth("Client " + (shouldSeal ? "sealed" : "unsealed") + " own room " + room.GetRoomName()
                    + " (entry=" + onEntry + ", hostSealed=" + hostSealed + ", live=" + state.enemies + ")");
            }
            finally { applyingNetworkRoom = wasApplying; }
        }

        private bool CanEngageNetworkRoom(RoomHandler room)
        {
            if (room == null || BossAssemblyHolding(room)) return false;
            if (admittedCombatRooms.Contains(room)) return true;
            GameManager gm = GameManager.Instance;
            PlayerController local = gm == null ? null : gm.PrimaryPlayer;
            if (IsLivingLocalRoomOccupant(local)
                && ResolveFootprintRoom(SampleRoomFootprint(local), null) == room)
            {
                admittedCombatRooms.Add(room);
                return true;
            }
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
                if (IsRemoteTargetEligible(pair.Key, pair.Value)
                    && ResolveFootprintRoom(pair.Value.roomFootprint, null) == room)
                {
                    admittedCombatRooms.Add(room);
                    return true;
                }
            return false;
        }

        public static void NativeRoomVisibilityEngagementGuard(ObjectVisibilityManager __instance,
            bool simpleEnabled, ref bool allowEngagement)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient
                || !simpleEnabled || !allowEngagement
                || plugin.CanEngageNetworkRoom(__instance.parentRoom)) return;
            allowEngagement = false;
            List<Component> renderers = NativeVisibilityRenderers.GetValue(__instance) as List<Component>;
            if (renderers == null) return;
            foreach (Component component in renderers)
            {
                AIActor actor = component as AIActor;
                if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsBoss && !actor.HasBeenEngaged)
                    plugin.deferredRoomEngagement.Add(actor);
            }
        }

        // #111 Convict Past: ConvictPastController.HandleBossStart reveals every boss by calling
        // ObjectVisibilityManager.ChangeToVisibility directly (ConvictPastController.cs:288). A client
        // replica reaches that call with its own Start() not yet run - the replica is built inactive and
        // the native scene coroutine never waits for it - so `m_object` is still null and AcquireRenderers
        // throws NullReferenceException out of the native coroutine, ending the whole boss start on this
        // end. Restore the owner the way Start() would, and only when there is none to read.
        public static void NativeRoomVisibilityOwnerPrefix(ObjectVisibilityManager __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient) return;
            GameObject owner = NativeVisibilityOwner.GetValue(__instance) as GameObject;
            if (owner != null) return;
            NativeVisibilityOwner.SetValue(__instance, __instance.gameObject);
        }

        private void ReplayDeferredRoomEngagement()
        {
            finishedRoomEngagement.Clear();
            foreach (AIActor actor in deferredRoomEngagement)
            {
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead || actor.HasBeenEngaged)
                    finishedRoomEngagement.Add(actor);
                else if (actor.enabled && actor.gameObject.activeInHierarchy
                    && CanEngageNetworkRoom(actor.GetAbsoluteParentRoom()))
                {
                    actor.HasBeenEngaged = true;
                    finishedRoomEngagement.Add(actor);
                }
            }
            foreach (AIActor actor in finishedRoomEngagement) deferredRoomEngagement.Remove(actor);
        }
    }
}
