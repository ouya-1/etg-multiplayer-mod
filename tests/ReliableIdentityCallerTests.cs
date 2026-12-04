using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public static class Time { public static float unscaledTime; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int value; }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot = 1;
            public uint originBinding = 17, connectionGeneration = 1;
        }
        private sealed class BlankEffectSpec { }
        private struct Ack { public uint txn; public byte state, reason; }
        private readonly List<Ack> acks = new List<Ack>();
        private readonly List<byte[]> appliedDeaths = new List<byte[]>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly long[] blankRequestsBySlot = new long[4];
        private long blankRequestsDuplicate, blankRequestsStale, blankQueueRejects, blankRequestsAccepted;
        private long blankInvalidDatagrams, blankStaleRelays, blankRelayOwnEchoes, blanksBroadcastReceived;
        private bool IsClient, hosting = true, sessionStarted = true;
        private int myFloor = 2, hostFloorCounter = 2, mySlot = 1;
        private uint sessionEpoch = 7, currentEnvelopeBinding;
        private readonly Guid wireSessionId = new Guid("44444444-4444-4444-4444-444444444444");
        private static readonly Guid Branch = new Guid("55555555-5555-5555-5555-555555555555");
        private const byte ProtocolRevision = WireProtocol.Revision;
        private Guid CurrentBranchId() { return Branch; }
        private bool IsCoopDown(int slot) { return false; }
        private uint BindPeerOrigin(Peer peer) { return peer.originBinding = 17; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static string DescribeBlank(bool a, bool b, bool c) { return "fixture"; }
        private void LogBoth(string text) { }
        // These services terminate the test boundary; admission and ordering are product code.
        private BlankEffectSpec ReadBlankCapability(byte[] packet, int slot) { return null; }
        private void SendBlankAck(byte slot, uint txn, byte status, byte reason, PeerHandle target)
        {
            acks.Add(new Ack { txn = txn, state = status, reason = reason });
        }
        private void ParseDeathRecords(byte[] packet) { appliedDeaths.Add(packet); }

        private static byte[] BlankPacket(uint txn, float radius, bool relay)
        {
            byte[] packet = new byte[52];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = 0x80;
            packet[5] = 1;
            packet[6] = relay ? (byte)8 : (byte)0;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(radius), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, 20, 4);
            Array.Copy(BitConverter.GetBytes(txn), 0, packet, 24, 4);
            return packet;
        }

        public static void RunIdentityCallerCases()
        {
            PeerHandle handle = new PeerHandle { value = 1 };
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Peer peer = new Peer();
            host.peers.Add(handle, peer);
            byte[] original = BlankPacket(1, 10f, false);
            byte[] conflict = BlankPacket(1, 11f, false);
            host.HandleBlankUsed(original, handle);
            ReliableIdentityTests.Check("caller-host-admits-original",
                host.pendingBlankReplays.Count == 1 && host.acks[0].state == BlankAckAccepted);
            host.HandleBlankUsed(conflict, handle);
            ReliableIdentityTests.Check("caller-host-live-conflict",
                host.acks[1].state == BlankAckRejected && host.acks[1].reason == BlankReasonStale
                && host.pendingBlankReplays.Count == 1 && host.pendingBlankReplays[0].radius == 10f);
            ReliableTransactionReceiver ledger = host.BlankReceiverFor(peer);
            // Model the effect executor's completion boundary, not native blank execution.
            ledger.Commit(1, BlankPayloadHash(original));
            host.pendingBlankReplays.Clear();
            host.HandleBlankUsed(conflict, handle);
            ReliableIdentityTests.Check("caller-host-terminal-conflict",
                host.acks[2].state == BlankAckRejected && host.blankRequestsStale == 2
                && host.blankRequestsDuplicate == 0 && host.pendingBlankReplays.Count == 0);
            host.HandleBlankUsed(original, handle);
            ReliableIdentityTests.Check("caller-host-terminal-exact-retry",
                host.acks[3].state == BlankAckExecuted && host.acks[3].txn == 1
                && host.blankRequestsDuplicate == 1 && ledger.TerminalPrefix == 2
                && ledger.StateOfSequence(1) == TxnState.Executed);

            EtgMultiplayerPlugin relay = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            original = BlankPacket(7, 10f, true);
            conflict = BlankPacket(7, 11f, true);
            relay.HandleBlankRelay(original);
            ReliableIdentityTests.Check("caller-relay-own-echo",
                relay.blankRelayOwnEchoes == 1 && relay.pendingBlankReplays.Count == 0
                && relay.BlankRelayReceiver(0).TerminalPrefix == 8);
            relay.HandleBlankRelay(conflict);
            ReliableIdentityTests.Check("caller-relay-terminal-conflict",
                relay.blankStaleRelays == 1 && relay.blankRequestsDuplicate == 0
                && relay.blankRelayOwnEchoes == 1);
            relay.HandleBlankRelay(original);
            ReliableIdentityTests.Check("caller-relay-terminal-exact-retry",
                relay.blankRequestsDuplicate == 1 && relay.blankRelayOwnEchoes == 1);
            original = BlankPacket(8, 10f, true); original[5] = 2;
            relay.HandleBlankRelay(original);
            ReliableIdentityTests.Check("caller-relay-other-origin-queued",
                relay.pendingBlankReplays.Count == 1 && relay.pendingBlankReplays[0].slot == 2);
            relay.HandleBlankRelay(BlankPacket(8, 11f, true));
            ReliableIdentityTests.Check("caller-relay-live-conflict",
                relay.blankStaleRelays == 2 && relay.pendingBlankReplays.Count == 1
                && relay.pendingBlankReplays[0].radius == 10f);

            EtgMultiplayerPlugin death = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            death.DeathStreamReceiver().SetBase(10);
            death.nextDeathConsume = 10;
            original = DeathStreamWire.DeathPacketForTest(10, 1);
            conflict = (byte[])original.Clone(); conflict[8] = 1;
            death.OfferDeathPacketToStream(original);
            ReliableIdentityTests.Check("caller-death-first-consumed",
                death.appliedDeaths.Count == 1 && death.deathStreamConsumed == 1
                && death.nextDeathConsume == 11 && death.deathAckDirty);
            death.OfferDeathPacketToStream(conflict);
            ReliableIdentityTests.Check("caller-death-terminal-conflict",
                death.deathStreamRefused == 1 && death.deathStreamDuplicates == 0
                && death.appliedDeaths.Count == 1);
            death.OfferDeathPacketToStream(original);
            ReliableIdentityTests.Check("caller-death-terminal-exact-retry",
                death.deathStreamDuplicates == 1 && death.appliedDeaths.Count == 1);
            byte[] held = DeathStreamWire.DeathPacketForTest(12, 1);
            death.OfferDeathPacketToStream(held);
            ReliableIdentityTests.Check("caller-death-gap-holds",
                death.deathStreamHold.Count == 1 && death.deathStreamHeld == 1
                && death.appliedDeaths.Count == 1);
            UnityEngine.Time.unscaledTime = 1;
            death.TickDeathStreamGap(0);
            UnityEngine.Time.unscaledTime = 5;
            death.TickDeathStreamGap(0);
            ReliableIdentityTests.Check("caller-death-gap-abandons-and-consumes",
                death.deathStreamAbandons == 1 && death.appliedDeaths.Count == 2
                && Object.ReferenceEquals(death.appliedDeaths[1], held) && death.nextDeathConsume == 13);
            death.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(11, 1));
            ReliableIdentityTests.Check("caller-death-abandoned-request-not-duplicate",
                death.deathStreamRefused == 2 && death.deathStreamDuplicates == 1
                && death.appliedDeaths.Count == 2);
            host.OfferDeathPacketToStream(original);
            ReliableIdentityTests.Check("caller-host-refuses-death-replay", host.appliedDeaths.Count == 0);
            host.HandleBlankUsed(BlankPacket(2, 10f, true), handle);
            ReliableIdentityTests.Check("caller-host-refuses-client-relay",
                host.blankInvalidDatagrams == 1 && host.pendingBlankReplays.Count == 0);
        }
    }
}
