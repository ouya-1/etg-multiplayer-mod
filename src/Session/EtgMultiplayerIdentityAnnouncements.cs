using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int IdentityAnnouncementSize = 56;
        private sealed class IdentityAnnouncementCursor
        {
            public Guid wire, participant;
            public uint epoch, binding, sequence, roster, localBinding;
            public int slot;
            public byte character, localSlot;
            public bool client;
            public PeerHandle host;
            public Peer source, player;
        }
        private readonly IdentityAnnouncementCursor[] identityAnnouncements =
            new IdentityAnnouncementCursor[MaxPeers + 1];
        private readonly uint[] retiredIdentityBindings = new uint[MaxPeers + 1];
        private Guid identityAnnouncementWire;
        private sealed class IdentityAnnouncementSequenceCore
        {
            private uint lastIdentityAnnouncementSequence;

            internal uint AdvanceForPacket()
            {
                unchecked
                {
                    lastIdentityAnnouncementSequence++;
                    if (lastIdentityAnnouncementSequence == 0u) lastIdentityAnnouncementSequence++;
                    return lastIdentityAnnouncementSequence;
                }
            }

            internal void Reset()
            {
                lastIdentityAnnouncementSequence = 0u;
            }
        }
        private readonly IdentityAnnouncementSequenceCore identityAnnouncementSequenceCore = new IdentityAnnouncementSequenceCore();
        private readonly IdentityRosterCore identityRosterCore = new IdentityRosterCore();

        private void ResetIdentityAnnouncements()
        {
            identityAnnouncementWire = Guid.Empty;
            Array.Clear(identityAnnouncements, 0, identityAnnouncements.Length);
            Array.Clear(retiredIdentityBindings, 0, retiredIdentityBindings.Length);
            identityAnnouncementSequenceCore.Reset();
            identityRosterCore.Reset();
            rosterAnnouncements.InvalidateReceivedRoster();
        }

        private bool EnsureIdentityAnnouncementNamespace()
        {
            if (wireSessionId == Guid.Empty) return false;
            if (identityAnnouncementWire == wireSessionId) return true;
            identityAnnouncementWire = wireSessionId;
            Array.Clear(identityAnnouncements, 0, identityAnnouncements.Length);
            Array.Clear(retiredIdentityBindings, 0, retiredIdentityBindings.Length);
            identityAnnouncementSequenceCore.Reset();
            identityRosterCore.Reset();
            rosterAnnouncements.InvalidateReceivedRoster();
            return true;
        }

        private static bool IsCompleteIdentityPacket(byte[] packet)
        {
            return packet != null && packet.Length == IdentityAnnouncementSize
                && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == MsgIdentity
                && packet[5] <= MaxPeers && packet[6] <= MaxLobbyCharacterIdentity
                && packet[7] == ProtocolRevision && ReadParticipantId(packet, 8) != Guid.Empty
                && BitConverter.ToUInt32(packet, 24) != 0u
                && ReadParticipantId(packet, 28) != Guid.Empty
                && BitConverter.ToUInt32(packet, 48) != 0u;
        }

        private bool IdentityAnnouncementContextCurrent(IdentityAnnouncementCursor cursor)
        {
            if (cursor == null || cursor.wire != wireSessionId
                || cursor.epoch != (sessionStarted ? sessionEpoch : 0u)
                || cursor.client != IsClient || cursor.localSlot != mySlot
                || (IsClient && (!cursor.host.Equals(manualPeer) || cursor.localBinding != localOriginBinding)))
                return false;
            Peer source;
            if (cursor.source == null || !peers.TryGetValue(cursor.source.handle, out source)
                || !object.ReferenceEquals(source, cursor.source) || source.transportRecoveryPending)
                return false;
            if (IsClient)
                return mySlot > 0 && localOriginBinding != 0u && source.handle.Equals(manualPeer)
                    && rosterAnnouncements.HasReceivedRoster && lastRosterEpoch == cursor.epoch
                    && identityRosterCore.Contains(cursor.slot);
            return hosting && source.contentVerified && !source.recoveryRequired
                && source.assignedSlot == cursor.slot && source.originBinding == cursor.binding
                && source.participantId == cursor.participant;
        }

        private bool IdentityAnnouncementNewer(IdentityAnnouncementCursor candidate)
        {
            // OriginBindingTable never reuses or wraps a binding within a wire
            // session. Packet sequences do wrap, and use the existing serial rule.
            if (candidate.binding <= retiredIdentityBindings[candidate.slot]) return false;
            IdentityAnnouncementCursor previous = identityAnnouncements[candidate.slot];
            if (previous == null) return true;
            if (candidate.binding < previous.binding) return false;
            if (candidate.binding != previous.binding) return true;
            if (candidate.participant != previous.participant) return false;
            return candidate.epoch != previous.epoch
                || unchecked((int)(candidate.sequence - previous.sequence)) > 0;
        }

        private bool IdentityAnnouncementCurrent(IdentityAnnouncementCursor cursor)
        {
            Peer player;
            return IdentityAnnouncementContextCurrent(cursor)
                && object.ReferenceEquals(identityAnnouncements[cursor.slot], cursor)
                && cursor.binding > retiredIdentityBindings[cursor.slot]
                && remotePlayers.TryGetValue(cursor.slot, out player)
                && object.ReferenceEquals(player, cursor.player) && player.hasIdentity
                && player.originBinding == cursor.binding && player.participantId == cursor.participant;
        }

        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer player)
        {
            if (slot < 0 || slot > MaxPeers) return false;
            IdentityAnnouncementCursor cursor = identityAnnouncements[slot];
            return cursor != null && cursor.binding == binding
                && object.ReferenceEquals(cursor.player, player) && IdentityAnnouncementCurrent(cursor);
        }

        private void RetireRemoteIdentity(int slot, Peer expected)
        {
            if ((!hosting && !IsClient) || slot < 0 || slot > MaxPeers || identityAnnouncementWire != wireSessionId) return;
            if (!hosting && slot == 0 && expected == null) return;
            if (IsClient && !peers.ContainsKey(manualPeer)) return;
            IdentityAnnouncementCursor cursor = identityAnnouncements[slot];
            if (cursor == null || (expected != null && !object.ReferenceEquals(cursor.player, expected))) return;
            if (cursor.binding > retiredIdentityBindings[slot]) retiredIdentityBindings[slot] = cursor.binding;
        }

        private IdentityAnnouncementCursor AcceptIdentityAnnouncement(byte[] packet, PeerHandle from)
        {
            if (!IsCompleteIdentityPacket(packet) || wireSessionId == Guid.Empty
                || ReadParticipantId(packet, 28) != wireSessionId
                || BitConverter.ToUInt32(packet, 44) != (sessionStarted ? sessionEpoch : 0u)
                || !EnsureIdentityAnnouncementNamespace())
                return null;
            Peer source;
            if (!peers.TryGetValue(from, out source) || source == null) return null;
            int slot = IsClient ? packet[5] : source.assignedSlot;
            if (slot < 0 || slot > MaxPeers || (IsClient ? slot == mySlot : slot == 0)) return null;
            IdentityAnnouncementCursor candidate = new IdentityAnnouncementCursor {
                wire = wireSessionId, epoch = BitConverter.ToUInt32(packet, 44), slot = slot,
                binding = BitConverter.ToUInt32(packet, 24), sequence = BitConverter.ToUInt32(packet, 48),
                roster = BitConverter.ToUInt32(packet, 52), participant = ReadParticipantId(packet, 8),
                character = packet[6], client = IsClient, host = manualPeer, source = source,
                localSlot = mySlot, localBinding = localOriginBinding
            };
            if (!IdentityAnnouncementContextCurrent(candidate)
                || (IsClient && candidate.roster != lastRosterRevision)
                || !IdentityAnnouncementNewer(candidate)) return null;
            IdentityAnnouncementCursor previous = identityAnnouncements[slot];
            Peer player;
            if (remotePlayers.TryGetValue(slot, out player) && player.hasIdentity
                && (player.originBinding != candidate.binding || player.participantId != candidate.participant
                    || identityAnnouncements[slot] == null))
            {
                RemoveRemotePlayer(slot);
                if (!IdentityAnnouncementContextCurrent(candidate)
                    || (IsClient && candidate.roster != lastRosterRevision)
                    || !IdentityAnnouncementNewer(candidate)) return null;
            }
            if (!remotePlayers.TryGetValue(slot, out player))
            {
                player = new Peer();
                player.assignedSlot = slot;
                player.claimedSlot = (byte)slot;
                remotePlayers[slot] = player;
            }
            if (IsClient && previous != null
                && (previous.epoch != candidate.epoch || previous.participant != candidate.participant))
                ClearActiveItemSlotReceipts(slot);
            if (!IsClient) RetireActiveItemAnswersForRebind(slot, source.incarnationId);
            bool logIdentity = !player.hasIdentity || player.charIdentity != candidate.character;
            bool changedCharacter = player.hasIdentity && logIdentity;
            player.handle = from;
            player.lastRx = 0f;
            player.charIdentity = candidate.character;
            player.participantId = candidate.participant;
            player.originBinding = candidate.binding;
            player.hasIdentity = true;
            candidate.player = player;
            identityAnnouncements[slot] = candidate;
            source.lastRx = 0f;
            connectionState.ResetSinceLastRx();
            connectionState.SetLinkWithError(LinkState.Connected, "");
            if (hosting && !IsClient && !sessionStarted && changedCharacter) ResetLobbyReadiness();
            if (!IdentityAnnouncementCurrent(candidate)) return null;
            if (logIdentity) LogBoth("Remote slot " + slot + " is character " + candidate.character);
            return IdentityAnnouncementCurrent(candidate) ? candidate : null;
        }

        private void HandleIdentityAnnouncement(byte[] packet, PeerHandle from)
        {
            IdentityAnnouncementCursor cursor = AcceptIdentityAnnouncement(packet, from);
            if (cursor == null || IsClient) return;
            byte[] forwarded = BuildIdentityPacket(cursor.slot, cursor.character, cursor.participant);
            if (forwarded == null || !IdentityAnnouncementCurrent(cursor)) return;
            List<Peer> recipients = new List<Peer>(peers.Values);
            foreach (Peer recipient in recipients)
            {
                if (!IdentityAnnouncementCurrent(cursor)) return;
                Peer current;
                if (recipient == null || recipient.handle.Equals(from) || recipient.assignedSlot <= 0
                    || !recipient.contentVerified || recipient.recoveryRequired || recipient.transportRecoveryPending
                    || recipient.lastRx >= PeerTimeout || !peers.TryGetValue(recipient.handle, out current)
                    || !object.ReferenceEquals(current, recipient)) continue;
                SendTo(forwarded, recipient.handle);
            }
        }
    }
}
