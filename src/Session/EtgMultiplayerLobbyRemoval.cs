using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using PendingLobbyRemoval = EtgMultiplayer.EtgMultiplayerPlugin.PendingLobbyRemoval;

namespace EtgMultiplayer
{
    internal static class LobbyRemovalFlow
    {
        internal interface IPort
        {
            Dictionary<Guid, PendingLobbyRemoval> Entries { get; }
            bool Hosting { get; }
            bool Client { get; }
            byte Kick { get; }
            byte Hello { get; }
            byte Reject { get; }
            float Now { get; }
            string SteamId(PeerHandle handle);
            byte[] Build(Guid attempt, int slot, bool rejection);
            void Send(byte[] packet, PeerHandle handle);
            void Forget(string steamId, PeerHandle handle);
            Guid ReadId(byte[] packet, int offset);
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct LobbyRemovalNative
        {
            [FieldOffset(0)] internal uint Word;
            [FieldOffset(0)] internal byte B0;
            [FieldOffset(1)] internal byte B1;
            [FieldOffset(2)] internal byte B2;
            [FieldOffset(3)] internal byte B3;
        }

        internal static void LobbyRemovalWrite32(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 4) throw new ArgumentException();
            LobbyRemovalNative bytes = new LobbyRemovalNative { Word = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }

        internal static void QueueLobbyRemoval<T>(T port, Guid identity, Guid attempt, PeerHandle handle, int slot, bool rejection) where T : struct, IPort
        {
            if (identity == Guid.Empty || attempt == Guid.Empty || !handle.IsValid) return;
            PendingLobbyRemoval pending;
            if (port.Entries.TryGetValue(identity, out pending))
            {
                if (pending.handle.Equals(handle))
                {
                    if (pending.attempt != attempt)
                    {
                        pending.attempt = attempt;
                        pending.packet = port.Build(attempt, slot, rejection);
                        pending.expiresAt = port.Now + 30f;
                    }
                    else if (rejection && pending.packet[4] != port.Reject)
                        pending.packet = port.Build(attempt, slot, true);
                    return;
                }
                FinishLobbyRemoval(port, identity);
            }
            // An untrusted Hello can change its claimed identity, but one real
            // connection still owns only one pending removal and one SDK handle.
            Guid sameConnection = Guid.Empty;
            foreach (KeyValuePair<Guid, PendingLobbyRemoval> entry in port.Entries)
                if (entry.Value.handle.Equals(handle)) { sameConnection = entry.Key; break; }
            if (sameConnection != Guid.Empty) port.Entries.Remove(sameConnection);
            // Retired connections must not consume the adapter's bounded handle table.
            if (port.Entries.Count >= 4)
            {
                Guid oldest = Guid.Empty;
                float deadline = float.MaxValue;
                foreach (KeyValuePair<Guid, PendingLobbyRemoval> entry in port.Entries)
                    if (entry.Value.expiresAt < deadline) { oldest = entry.Key; deadline = entry.Value.expiresAt; }
                FinishLobbyRemoval(port, oldest);
            }
            pending = new PendingLobbyRemoval();
            pending.handle = handle;
            pending.attempt = attempt;
            pending.steamId = port.SteamId(handle);
            pending.packet = port.Build(attempt, slot, rejection);
            pending.nextSendAt = port.Now + 0.5f;
            pending.expiresAt = port.Now + 30f;
            port.Entries[identity] = pending;
            port.Send(pending.packet, handle);
        }

        internal static bool SteamRemovalPending<T>(T port, string sender) where T : struct, IPort
        {
            foreach (PendingLobbyRemoval pending in port.Entries.Values)
                if (pending.steamId == sender) return true;
            return false;
        }

        internal static bool HasPendingLobbyRemovalForHandle<T>(T port, PeerHandle handle) where T : struct, IPort
        {
            foreach (KeyValuePair<Guid, PendingLobbyRemoval> entry in port.Entries)
                if (entry.Value.handle.Equals(handle)) return true;
            return false;
        }

        internal static void FinishLobbyRemoval<T>(T port, Guid identity) where T : struct, IPort
        {
            PendingLobbyRemoval pending;
            if (!port.Entries.TryGetValue(identity, out pending)) return;
            port.Entries.Remove(identity);
            port.Forget(pending.steamId, pending.handle);
        }

        internal static void ClearLobbyRemovals<T>(T port) where T : struct, IPort
        {
            foreach (Guid identity in new List<Guid>(port.Entries.Keys))
                FinishLobbyRemoval(port, identity);
        }

        internal static void TickLobbyRemovals<T>(T port) where T : struct, IPort
        {
            if (!port.Hosting || port.Client || port.Entries.Count == 0) return;
            float now = port.Now;
            foreach (Guid identity in new List<Guid>(port.Entries.Keys))
            {
                PendingLobbyRemoval pending = port.Entries[identity];
                if (now >= pending.expiresAt) { FinishLobbyRemoval(port, identity); continue; }
                if (now < pending.nextSendAt) continue;
                pending.nextSendAt = now + 0.5f;
                port.Send(pending.packet, pending.handle);
            }
        }

        internal static bool HandleRemovedPeerPacket<T>(T port, byte[] packet, PeerHandle from, int offset = 0) where T : struct, IPort
        {
            if (port.Client || !port.Hosting) return false;
            byte opcode = packet[offset + 4];
            Guid acknowledged = Guid.Empty;
            foreach (KeyValuePair<Guid, PendingLobbyRemoval> entry in port.Entries)
            {
                PendingLobbyRemoval pending = entry.Value;
                if (!pending.handle.Equals(from)) continue;
                if (opcode == port.Kick && packet[offset + 6] == 1
                    && port.ReadId(packet, offset + 24) == pending.attempt)
                {
                    acknowledged = entry.Key;
                    break;
                }
                // A fresh Hello can carry a new attempt after the client restarts.
                return opcode != port.Hello;
            }
            if (acknowledged != Guid.Empty) FinishLobbyRemoval(port, acknowledged);
            return opcode == port.Kick;
        }

    }
}
