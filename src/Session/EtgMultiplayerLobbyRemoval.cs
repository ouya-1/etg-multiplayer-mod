using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct LobbyRemovalNative
        {
            [FieldOffset(0)] internal uint Word;
            [FieldOffset(0)] internal byte B0;
            [FieldOffset(1)] internal byte B1;
            [FieldOffset(2)] internal byte B2;
            [FieldOffset(3)] internal byte B3;
        }

        private static void LobbyRemovalWrite32(byte[] packet, int offset, uint value)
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

        private const byte RejectReasonRemoved = 5;
        private Guid admissionAttemptId { get { return sessionAdmission.AdmissionAttemptId; } }
        private sealed class PendingLobbyRemoval
        {
            public PeerHandle handle;
            public Guid attempt;
            public string steamId;
            public byte[] packet;
            public float nextSendAt, expiresAt;
        }
        private readonly Dictionary<Guid, PendingLobbyRemoval> pendingLobbyRemovals =
            new Dictionary<Guid, PendingLobbyRemoval>();

        private byte[] BuildLobbyRemoval(Guid attempt, int slot, bool rejection)
        {
            byte[] packet = new byte[40];
            WritePacketHeader(packet, rejection ? MsgReject : MsgLobbyKick, 0, Vector3.zero,
                rejection ? RejectReasonRemoved : (byte)0, 0, 0);
            packet[7] = ProtocolRevision;
            LobbyRemovalWrite32(packet, 8, unchecked((uint)lobbyEpoch));
            packet[12] = (byte)slot;
            Array.Copy(attempt.ToByteArray(), 0, packet, 24, 16);
            return packet;
        }

        private void QueueLobbyRemoval(Guid identity, Guid attempt, PeerHandle handle, int slot, bool rejection)
        {
            if (identity == Guid.Empty || attempt == Guid.Empty || !handle.IsValid) return;
            PendingLobbyRemoval pending;
            if (pendingLobbyRemovals.TryGetValue(identity, out pending))
            {
                if (pending.handle.Equals(handle))
                {
                    if (pending.attempt != attempt)
                    {
                        pending.attempt = attempt;
                        pending.packet = BuildLobbyRemoval(attempt, slot, rejection);
                        pending.expiresAt = Time.unscaledTime + 30f;
                    }
                    else if (rejection && pending.packet[4] != MsgReject)
                        pending.packet = BuildLobbyRemoval(attempt, slot, true);
                    return;
                }
                FinishLobbyRemoval(identity);
            }
            // An untrusted Hello can change its claimed identity, but one real
            // connection still owns only one pending removal and one SDK handle.
            Guid sameConnection = Guid.Empty;
            foreach (KeyValuePair<Guid, PendingLobbyRemoval> entry in pendingLobbyRemovals)
                if (entry.Value.handle.Equals(handle)) { sameConnection = entry.Key; break; }
            if (sameConnection != Guid.Empty) pendingLobbyRemovals.Remove(sameConnection);
            // Retired connections must not consume the adapter's bounded handle table.
            if (pendingLobbyRemovals.Count >= 4)
            {
                Guid oldest = Guid.Empty;
                float deadline = float.MaxValue;
                foreach (KeyValuePair<Guid, PendingLobbyRemoval> entry in pendingLobbyRemovals)
                    if (entry.Value.expiresAt < deadline) { oldest = entry.Key; deadline = entry.Value.expiresAt; }
                FinishLobbyRemoval(oldest);
            }
            pending = new PendingLobbyRemoval();
            pending.handle = handle;
            pending.attempt = attempt;
            pending.steamId = IsSteamPeerHandle(handle) ? SteamIdOfPeer(handle) : "";
            pending.packet = BuildLobbyRemoval(attempt, slot, rejection);
            pending.nextSendAt = Time.unscaledTime + 0.5f;
            pending.expiresAt = Time.unscaledTime + 30f;
            pendingLobbyRemovals[identity] = pending;
            SendTo(pending.packet, handle);
        }

        private bool SteamRemovalPending(string sender)
        {
            foreach (PendingLobbyRemoval pending in pendingLobbyRemovals.Values)
                if (pending.steamId == sender) return true;
            return false;
        }

        private bool HasPendingLobbyRemovalForHandle(PeerHandle handle)
        {
            foreach (KeyValuePair<Guid, PendingLobbyRemoval> entry in pendingLobbyRemovals)
                if (entry.Value.handle.Equals(handle)) return true;
            return false;
        }

        private void FinishLobbyRemoval(Guid identity)
        {
            PendingLobbyRemoval pending;
            if (!pendingLobbyRemovals.TryGetValue(identity, out pending)) return;
            pendingLobbyRemovals.Remove(identity);
            if (pending.steamId.Length > 0) ForgetSteamPeerRecord(pending.steamId);
        }

        private void ClearLobbyRemovals()
        {
            foreach (Guid identity in new List<Guid>(pendingLobbyRemovals.Keys))
                FinishLobbyRemoval(identity);
        }

        private void TickLobbyRemovals()
        {
            if (!hosting || IsClient || pendingLobbyRemovals.Count == 0) return;
            float now = Time.unscaledTime;
            foreach (Guid identity in new List<Guid>(pendingLobbyRemovals.Keys))
            {
                PendingLobbyRemoval pending = pendingLobbyRemovals[identity];
                if (now >= pending.expiresAt) { FinishLobbyRemoval(identity); continue; }
                if (now < pending.nextSendAt) continue;
                pending.nextSendAt = now + 0.5f;
                SendTo(pending.packet, pending.handle);
            }
        }

        private bool HandleRemovedPeerPacket(byte[] packet, PeerHandle from, int offset = 0)
        {
            if (IsClient || !hosting) return false;
            byte opcode = packet[offset + 4];
            Guid acknowledged = Guid.Empty;
            foreach (KeyValuePair<Guid, PendingLobbyRemoval> entry in pendingLobbyRemovals)
            {
                PendingLobbyRemoval pending = entry.Value;
                if (!pending.handle.Equals(from)) continue;
                if (opcode == MsgLobbyKick && packet[offset + 6] == 1
                    && ReadParticipantId(packet, offset + 24) == pending.attempt)
                {
                    acknowledged = entry.Key;
                    break;
                }
                // A fresh Hello can carry a new attempt after the client restarts.
                return opcode != MsgHello;
            }
            if (acknowledged != Guid.Empty) FinishLobbyRemoval(acknowledged);
            return opcode == MsgLobbyKick;
        }

        private void AcceptLobbyRemoval(byte[] packet)
        {
            if (!IsClient || admissionAttemptId == Guid.Empty
                || ReadParticipantId(packet, 24) != admissionAttemptId) return;
            byte[] ack = (byte[])packet.Clone();
            ack[4] = MsgLobbyKick;
            ack[6] = 1;
            for (int i = 0; i < 3; i++) SendTo(ack, manualPeer);
            ReleaseRecoveryProtection();
            ResetLocalSessionState();
            SteamSessionTeardown("removed-from-lobby");
            connectionState.SetLinkError(MenuText("Removed by room host.", "已被房主移出房间。"));
            LogBoth("LOBBY_REMOVED terminal; automatic retries stopped.");
            if (GameManager.HasInstance)
            {
                if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                GameManager.Instance.LoadMainMenu();
                sessionAdmission.RequestMenuReopenAfterLeave();
            }
        }
    }
}
