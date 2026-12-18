using System;
using System.Collections.Generic;
using Access = EtgMultiplayer.EtgMultiplayerPlugin.IdentityAnnouncementAccess;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

namespace EtgMultiplayer
{
    // Instant Slow also reads the accepted binding; keep the same cursor and peer objects.
    internal sealed class IdentityAnnouncementCursor
    {
        internal Guid wire, participant;
        internal uint epoch, binding, sequence, roster, localBinding;
        internal int slot;
        internal byte character, localSlot;
        internal bool client;
        internal PeerHandle host;
        internal Peer source, player;
    }

    internal static class IdentityAnnouncementAdmission
    {
        internal const int Size = 56;

        internal sealed class State
        {
            internal readonly IdentityAnnouncementCursor[] Cursors = new IdentityAnnouncementCursor[EtgMultiplayerPlugin.MaxPeers + 1];
            internal readonly uint[] Retired = new uint[EtgMultiplayerPlugin.MaxPeers + 1];
            internal readonly IdentityAnnouncementSequenceCore Sequence = new IdentityAnnouncementSequenceCore();
            internal readonly IdentityRosterCore Roster = new IdentityRosterCore();
            internal Guid Wire;

            internal void Reset(Guid wire, RosterAnnouncementLedgerCore announcements)
            {
                Wire = wire;
                Array.Clear(Cursors, 0, Cursors.Length);
                Array.Clear(Retired, 0, Retired.Length);
                Sequence.Reset();
                Roster.Reset();
                announcements.InvalidateReceivedRoster();
            }
        }

        internal sealed class IdentityAnnouncementSequenceCore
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

        internal static bool EnsureNamespace(State state, Guid wire, RosterAnnouncementLedgerCore announcements)
        {
            if (wire == Guid.Empty) return false;
            if (state.Wire != wire) state.Reset(wire, announcements);
            return true;
        }

        internal static bool IsCompletePacket(byte[] packet)
        {
            return packet != null && packet.Length == Size
                && BitConverter.ToUInt32(packet, 0) == Access.PacketMagic && packet[4] == Access.IdentityMessage
                && packet[5] <= EtgMultiplayerPlugin.MaxPeers && packet[6] <= Access.MaxCharacter
                && packet[7] == Access.Revision && Access.ReadId(packet, 8) != Guid.Empty
                && BitConverter.ToUInt32(packet, 24) != 0u
                && Access.ReadId(packet, 28) != Guid.Empty
                && BitConverter.ToUInt32(packet, 48) != 0u;
        }

        private static bool ContextCurrent(Access live, IdentityAnnouncementCursor cursor)
        {
            if (cursor == null || cursor.wire != live.Wire
                || cursor.epoch != live.Epoch
                || cursor.client != live.Client || cursor.localSlot != live.LocalSlot
                || (live.Client && (!cursor.host.Equals(live.Host) || cursor.localBinding != live.LocalBinding)))
                return false;
            Peer source;
            if (cursor.source == null || !live.Peers.TryGetValue(cursor.source.handle, out source)
                || !object.ReferenceEquals(source, cursor.source) || source.transportRecoveryPending)
                return false;
            if (live.Client)
                return live.LocalSlot > 0 && live.LocalBinding != 0u && source.handle.Equals(live.Host)
                    && live.Announcements.HasReceivedRoster && live.RosterEpoch == cursor.epoch
                    && live.State.Roster.Contains(cursor.slot);
            return live.Hosting && source.contentVerified && !source.recoveryRequired
                && source.assignedSlot == cursor.slot && source.originBinding == cursor.binding
                && source.participantId == cursor.participant;
        }

        private static bool Newer(State state, IdentityAnnouncementCursor candidate)
        {
            // OriginBindingTable never reuses or wraps a binding within a wire
            // session. Packet sequences do wrap, and use the existing serial rule.
            if (candidate.binding <= state.Retired[candidate.slot]) return false;
            IdentityAnnouncementCursor previous = state.Cursors[candidate.slot];
            if (previous == null) return true;
            if (candidate.binding < previous.binding) return false;
            if (candidate.binding != previous.binding) return true;
            if (candidate.participant != previous.participant) return false;
            return candidate.epoch != previous.epoch
                || unchecked((int)(candidate.sequence - previous.sequence)) > 0;
        }

        private static bool Current(Access live, IdentityAnnouncementCursor cursor)
        {
            Peer player;
            return ContextCurrent(live, cursor)
                && object.ReferenceEquals(live.State.Cursors[cursor.slot], cursor)
                && cursor.binding > live.State.Retired[cursor.slot]
                && live.Players.TryGetValue(cursor.slot, out player)
                && object.ReferenceEquals(player, cursor.player) && player.hasIdentity
                && player.originBinding == cursor.binding && player.participantId == cursor.participant;
        }

        internal static bool Admitted(Access live, int slot, uint binding, Peer player)
        {
            if (slot < 0 || slot > EtgMultiplayerPlugin.MaxPeers) return false;
            IdentityAnnouncementCursor cursor = live.State.Cursors[slot];
            return cursor != null && cursor.binding == binding
                && object.ReferenceEquals(cursor.player, player) && Current(live, cursor);
        }

        internal static void Retire(Access live, int slot, Peer expected)
        {
            if ((!live.Hosting && !live.Client) || slot < 0 || slot > EtgMultiplayerPlugin.MaxPeers || live.State.Wire != live.Wire) return;
            if (!live.Hosting && slot == 0 && expected == null) return;
            if (live.Client && !live.Peers.ContainsKey(live.Host)) return;
            IdentityAnnouncementCursor cursor = live.State.Cursors[slot];
            if (cursor == null || (expected != null && !object.ReferenceEquals(cursor.player, expected))) return;
            if (cursor.binding > live.State.Retired[slot]) live.State.Retired[slot] = cursor.binding;
        }

        private static IdentityAnnouncementCursor Accept(Access live, byte[] packet, PeerHandle from)
        {
            if (!IsCompletePacket(packet) || live.Wire == Guid.Empty
                || Access.ReadId(packet, 28) != live.Wire
                || BitConverter.ToUInt32(packet, 44) != live.Epoch
                || !EnsureNamespace(live.State, live.Wire, live.Announcements))
                return null;
            Peer source;
            if (!live.Peers.TryGetValue(from, out source) || source == null) return null;
            int slot = live.Client ? packet[5] : source.assignedSlot;
            if (slot < 0 || slot > EtgMultiplayerPlugin.MaxPeers || (live.Client ? slot == live.LocalSlot : slot == 0)) return null;
            IdentityAnnouncementCursor candidate = new IdentityAnnouncementCursor {
                wire = live.Wire, epoch = BitConverter.ToUInt32(packet, 44), slot = slot,
                binding = BitConverter.ToUInt32(packet, 24), sequence = BitConverter.ToUInt32(packet, 48),
                roster = BitConverter.ToUInt32(packet, 52), participant = Access.ReadId(packet, 8),
                character = packet[6], client = live.Client, host = live.Host, source = source,
                localSlot = live.LocalSlot, localBinding = live.LocalBinding
            };
            if (!ContextCurrent(live, candidate)
                || (live.Client && candidate.roster != live.RosterRevision)
                || !Newer(live.State, candidate)) return null;
            IdentityAnnouncementCursor previous = live.State.Cursors[slot];
            Peer player;
            if (live.Players.TryGetValue(slot, out player) && player.hasIdentity
                && (player.originBinding != candidate.binding || player.participantId != candidate.participant
                    || live.State.Cursors[slot] == null))
            {
                live.RemovePlayer(slot);
                if (!ContextCurrent(live, candidate)
                    || (live.Client && candidate.roster != live.RosterRevision)
                    || !Newer(live.State, candidate)) return null;
            }
            if (!live.Players.TryGetValue(slot, out player))
            {
                player = new Peer();
                player.assignedSlot = slot;
                player.claimedSlot = (byte)slot;
                live.Players[slot] = player;
            }
            if (live.Client && previous != null
                && (previous.epoch != candidate.epoch || previous.participant != candidate.participant))
                live.ClearReceipts(slot);
            if (!live.Client) live.RetireAnswers(slot, source.incarnationId);
            bool logIdentity = !player.hasIdentity || player.charIdentity != candidate.character;
            bool changedCharacter = player.hasIdentity && logIdentity;
            player.handle = from;
            player.lastRx = 0f;
            player.charIdentity = candidate.character;
            player.participantId = candidate.participant;
            player.originBinding = candidate.binding;
            player.hasIdentity = true;
            candidate.player = player;
            live.State.Cursors[slot] = candidate;
            source.lastRx = 0f;
            live.MarkReceived();
            if (live.Hosting && !live.Client && !live.Started && changedCharacter) live.ResetReadiness();
            if (!Current(live, candidate)) return null;
            if (logIdentity) live.Log("Remote slot " + slot + " is character " + candidate.character);
            return Current(live, candidate) ? candidate : null;
        }

        internal static void Handle(Access live, byte[] packet, PeerHandle from)
        {
            IdentityAnnouncementCursor cursor = Accept(live, packet, from);
            if (cursor == null || live.Client) return;
            byte[] forwarded = live.Build(cursor.slot, cursor.character, cursor.participant);
            if (forwarded == null || !Current(live, cursor)) return;
            List<Peer> recipients = new List<Peer>(live.Peers.Values);
            foreach (Peer recipient in recipients)
            {
                if (!Current(live, cursor)) return;
                Peer current;
                if (recipient == null || recipient.handle.Equals(from) || recipient.assignedSlot <= 0
                    || !recipient.contentVerified || recipient.recoveryRequired || recipient.transportRecoveryPending
                    || recipient.lastRx >= Access.Timeout || !live.Peers.TryGetValue(recipient.handle, out current)
                    || !object.ReferenceEquals(current, recipient)) continue;
                live.Send(forwarded, recipient.handle);
            }
        }
    }
}
