using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace EtgMultiplayer
{
    internal static class PickupSharingService
    {
        internal const float PickupShareRadius = 2.5f;
        internal static bool WithinRadius(float squaredDistance)
        {
            // Match the original strict greater-than rejection, including IEEE edge cases.
            return !(squaredDistance > PickupShareRadius * PickupShareRadius);
        }

        internal interface Port<T> where T : class
        {
            int Id(T entry); bool Active(T entry); Vector2 Position(T entry); RoomHandler Room(Vector2 ground);
            bool CanUse(); bool Find(int id, out T entry);
            Guid LocalOwner { get; } bool Client { get; } int LocalSlot { get; }
            Guid Owner(T entry); bool Claimed(T entry); bool PendingClaim(T entry);
            bool Pending(T entry); void SetPending(T entry, bool value); bool Reach(int slot, T entry);
            void Send(T entry); bool HasOutcome(T entry); void Rainbow(T entry);
            void Show(T entry); void CountAndLog(T entry); void Publish(T entry);
            bool Settling { get; }
        }

        internal static T Nearest<T,P>(P p, Dictionary<int,T>.ValueCollection entries, PlayerController player,
            Vector2 position) where T : class where P : struct, Port<T>
        {
            T nearest = null;
            float distance = PickupShareRadius * PickupShareRadius;
            foreach (T entry in entries)
            {
                if (p.Owner(entry) != p.LocalOwner || p.Owner(entry) == Guid.Empty || p.Claimed(entry)
                    || p.PendingClaim(entry) || !p.Active(entry)) continue;
                Vector2 ground = p.Position(entry);
                if (!PickupShareRoomMatch(player.CurrentRoom, p.Room(ground))) continue;
                float squared = (position - ground).sqrMagnitude;
                if (squared > distance || (nearest != null && squared == distance && p.Id(entry) > p.Id(nearest))) continue;
                distance = squared;
                nearest = entry;
            }
            return nearest;
        }

        internal static bool Request<T,P>(P p, int id) where T : class where P : struct, Port<T>
        {
            T entry;
            if (!p.CanUse() || !p.Find(id, out entry) || p.Owner(entry) != p.LocalOwner
                || p.Owner(entry) == Guid.Empty || p.Claimed(entry) || p.PendingClaim(entry)
                || !p.Reach(p.Client ? p.LocalSlot : 0, entry)) return false;
            if (p.Client) {
                if (!p.Pending(entry)) { p.SetPending(entry, true); p.Send(entry); }
            } else Commit<T,P>(p, entry);
            return true;
        }

        private static void Commit<T,P>(P p, T entry) where T : class where P : struct, Port<T>
        {
            if (p.Claimed(entry) || p.HasOutcome(entry)) return;
            if (p.Owner(entry) != Guid.Empty) {
                p.Rainbow(entry);
                p.Show(entry);
                p.CountAndLog(entry);
            }
            p.Publish(entry);
        }

        internal static bool Authorize<T,P>(P p, int id, Guid owner, int slot) where T : class where P : struct, Port<T>
        {
            T entry;
            if (p.Find(id, out entry) && !p.Claimed(entry)
                && (p.Owner(entry) == Guid.Empty || (p.Owner(entry) == owner && !p.Settling && p.Reach(slot, entry)))) {
                Commit<T,P>(p, entry);
                return true;
            }
            return false;
        }

        internal static void ApplyResult<T,P>(P p, byte[] packet) where T : class where P : struct, Port<T>
        {
            T entry;
            int id = BitConverter.ToInt32(packet, 8);
            if (packet[12] > 1 || !p.Find(id, out entry)) return;
            p.SetPending(entry, false);
            if (packet[12] == 1) p.Show(entry);
        }

        internal static bool IsSecretRoom(RoomHandler room)
        {
            if (room == null) return false;
            return room.WasEverSecretRoom
                || room.secretRoomManager != null
                || (room.area != null && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SECRET);
        }

        internal static bool IsOpenedSecretRoom(RoomHandler room)
        {
            if (room == null) return false;
            if (room.WasEverSecretRoom)
                return room.secretRoomManager == null || room.secretRoomManager.IsOpen;
            return room.area != null && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SECRET;
        }

        internal static bool PickupShareRoomMatch(RoomHandler playerRoom, RoomHandler pickupRoom)
        {
            if (playerRoom == pickupRoom) return true;
            if (playerRoom == null || pickupRoom == null) return true;
            return IsOpenedSecretRoom(playerRoom) || IsOpenedSecretRoom(pickupRoom);
        }
    }
}
