using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static byte[] CapabilityPacket(bool relay)
        {
            byte[] packet = BlankPacket(1, 10f, relay);
            packet[28] = 1;
            packet[32] = 4;
            for (int i = 0; i < 4; i++)
                Array.Copy(BitConverter.GetBytes(100 + i), 0, packet, 36 + i * 4, 4);
            return packet;
        }

        private static byte[] PayloadChange(byte[] original, int offset)
        {
            byte[] changed = (byte[])original.Clone();
            changed[offset] ^= 1;
            return changed;
        }

        public static void RunBlankPayloadCases()
        {
            byte[] original = CapabilityPacket(false);
            uint hash = BlankPayloadHash(original);
            for (int i = 6; i < 52; i++)
            {
                if (i >= 24 && i < 28 || i >= 33 && i < 36) continue;
                ReliableIdentityTests.Check("blank-hash-field-" + i,
                    BlankPayloadHash(PayloadChange(original, i)) != hash);
            }
            bool same = true;
            foreach (int offset in new int[] { 0, 1, 2, 3, 4, 5, 24, 25, 26, 27, 33, 34, 35 })
                same &= BlankPayloadHash(PayloadChange(original, offset)) == hash;
            ReliableIdentityTests.Check("blank-hash-nonpayload-exceptions", same);
            byte[] padded = new byte[60];
            Array.Copy(original, padded, original.Length);
            padded[55] = 1;
            ReliableIdentityTests.Check("blank-hash-trailing-exception", BlankPayloadHash(padded) == hash);
            byte[] fewer = (byte[])original.Clone();
            fewer[32] = 2;
            byte[] unused = PayloadChange(fewer, 44); unused[51] ^= 1;
            ReliableIdentityTests.Check("blank-hash-unused-capability-slots",
                BlankPayloadHash(fewer) == BlankPayloadHash(unused));
            fewer[32] = 0;
            unused = PayloadChange(fewer, 36); unused[51] ^= 1;
            ReliableIdentityTests.Check("blank-hash-zero-capabilities",
                BlankPayloadHash(fewer) == BlankPayloadHash(unused));
            byte[] relayPacket = CapabilityPacket(true);
            ReliableIdentityTests.Check("blank-hash-relay-origin",
                BlankPayloadHash(relayPacket) != BlankPayloadHash(PayloadChange(relayPacket, 5)));

            PeerHandle handle = new PeerHandle { value = 1 };
            foreach (byte state in new byte[] { TxnState.Accepted, TxnState.Executed, TxnState.Aborted })
            {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                Peer peer = new Peer();
                host.peers.Add(handle, peer);
                host.HandleBlankUsed(original, handle);
                ReliableTransactionReceiver ledger = host.BlankReceiverFor(peer);
                // Native capability lookup/execution remains outside this admission fixture.
                if (state == TxnState.Executed) ledger.Commit(1, hash);
                if (state == TxnState.Aborted) ledger.Abort(1, hash);
                if (state != TxnState.Accepted) host.pendingBlankReplays.Clear();
                int pending = host.pendingBlankReplays.Count;
                foreach (int offset in new int[] { 28, 32, 36, 40, 44, 48 })
                {
                    host.HandleBlankUsed(PayloadChange(original, offset), handle);
                    Ack ack = host.acks[host.acks.Count - 1];
                    ReliableIdentityTests.Check("blank-host-" + TxnState.Name(state) + "-capability-" + offset,
                        ack.state == BlankAckRejected && ack.reason == BlankReasonStale
                        && host.pendingBlankReplays.Count == pending && host.blankRequestsAccepted == 1
                        && host.blankRequestsDuplicate == 0 && ledger.StateOfSequence(1) == state);
                }
                host.HandleBlankUsed(original, handle);
                byte expectedAck = state == TxnState.Aborted ? BlankAckRejected
                    : state == TxnState.Executed ? BlankAckExecuted : BlankAckAccepted;
                ReliableIdentityTests.Check("blank-host-" + TxnState.Name(state) + "-exact-retry",
                    host.acks[host.acks.Count - 1].state == expectedAck
                    && host.blankRequestsDuplicate == 1 && host.pendingBlankReplays.Count == pending);
                byte[] reserved = PayloadChange(original, 33);
                host.HandleBlankUsed(reserved, handle);
                ReliableIdentityTests.Check("blank-host-" + TxnState.Name(state) + "-reserved-retry",
                    host.acks[host.acks.Count - 1].state == expectedAck
                    && host.blankRequestsDuplicate == 2 && host.pendingBlankReplays.Count == pending);
            }

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            client.HandleBlankRelay(relayPacket);
            byte[] other = (byte[])relayPacket.Clone(); other[5] = 2;
            client.HandleBlankRelay(other);
            ReliableIdentityTests.Check("blank-relay-terminal-origin-conflict",
                client.blankStaleRelays == 1 && client.blankRequestsDuplicate == 0
                && client.blankRelayOwnEchoes == 1 && client.pendingBlankReplays.Count == 0);
            client.HandleBlankRelay(relayPacket);
            ReliableIdentityTests.Check("blank-relay-terminal-origin-retry",
                client.blankRequestsDuplicate == 1 && client.blankRelayOwnEchoes == 1);

            client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            client.HandleBlankRelay(other);
            client.HandleBlankRelay(relayPacket);
            ReliableIdentityTests.Check("blank-relay-live-origin-conflict",
                client.blankStaleRelays == 1 && client.blankRequestsDuplicate == 0
                && client.blankRelayOwnEchoes == 0 && client.pendingBlankReplays.Count == 1
                && client.pendingBlankReplays[0].slot == 2);
            client.HandleBlankRelay(other);
            ReliableIdentityTests.Check("blank-relay-live-origin-retry",
                client.blankRequestsDuplicate == 1 && client.pendingBlankReplays.Count == 1);
        }
    }
}
