using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Mathf
    {
        public static int Min(int left, int right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
}

public class PickupObject { public int PickupObjectId; }
public class Gun : PickupObject { }
public class PlayerItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class PassiveItem : PickupObject { }
public sealed class BlankModificationItem : PassiveItem
{
    public string name;
    public bool MakeBlankDealDamage;
    public bool BlankReflectsEnemyBullets;
    public float BlankDamage, BlankDamageRadius, BlankStunTime;
    public float BlankForceMultiplier = 1f;
}
public sealed class PlayerController
{
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
}
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, BlankModificationItem> Items = new Dictionary<int, BlankModificationItem>();
    public static int Reads;
    public static PassiveItem GetById(int identifier)
    {
        Reads++;
        BlankModificationItem item;
        return Items.TryGetValue(identifier, out item) ? item : null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int wireCases, wireFailures, wireErrors;
        private sealed class WireAssertion : Exception
        {
            public WireAssertion(string message) : base(message) { }
        }
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new WireAssertion(message);
        }
        private static void Case(string name, Action action)
        {
            wireCases++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (WireAssertion failure) { wireFailures++; Console.WriteLine("FAIL " + name + " " + failure.Message); }
            catch (Exception error) { wireErrors++; Console.WriteLine("ERROR " + name + " " + error); }
        }
        private CompatPickupWireMap pickupWireMap;
        private readonly List<byte[]> sentReferences = new List<byte[]>();
        private BlankEffectProfiles.BlankEffectSpec executedCapability;
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sentReferences.Add(packet);
            sent.Add(new SentPacket { bytes = (byte[])packet.Clone(), target = target });
        }
        internal static BlankEffectOutcome ExecuteBlankEffect(Vector2 center, float radius, float timeAtMaxRadius,
            bool silent, bool breaksWalls, bool breaksObjects, bool authoritative, BlankEffectProfiles.BlankEffectSpec capability = null,
            int blankerSlot = -1, bool observeReflection = false)
        {
            if (effectOwner == null || !effectOwner.replayingBlank || authoritative == effectOwner.IsClient)
                throw new InvalidOperationException("Unexpected effect endpoint role or replay mode.");
            if (authoritative && effectOwner.applyingEffectAttributionSlot != blankerSlot)
                throw new InvalidOperationException("Blank attribution does not match the replay owner.");
            effectOwner.executedCapability = capability;
            effectOwner.effectCalls++;
            return BlankEffectOutcome.Executed;
        }
        private sealed class Exchange
        {
            public EtgMultiplayerPlugin host, client;
            public Peer peer;
            public byte[] request;
            public PendingBlankRequest pending;
        }
        private static readonly List<int> stockIds = new List<int>();
        private static CompatPickupWireMap DirectoryFor(int extraA, int extraB)
        {
            var slots = new List<PickupObject>(new PickupObject[950]);
            foreach (int id in stockIds) slots[id] = new BlankModificationItem { PickupObjectId = id };
            var keys = new CompatPickupCatalog();
            keys.Register("mod:a", extraA); keys.Register("mod:b", extraB);
            slots[extraA] = new BlankModificationItem { PickupObjectId = extraA };
            slots[extraB] = new BlankModificationItem { PickupObjectId = extraB };
            return CompatPickupWireMap.Build(slots, keys);
        }
        private static int[] DistinctIds(int count)
        {
            int[] identifiers = new int[count];
            // The full-size case uses 255 real stock slots, not every integer in a range.
            for (int index = 0; index < count; index++) identifiers[index] = stockIds[index];
            return identifiers;
        }
        private static Exchange Fresh(int[] identifiers, bool reverse = false)
        {
            Time.unscaledTime = 10f;
            PickupObjectDatabase.Items.Clear();
            PickupObjectDatabase.Reads = 0;
            PlayerController player = new PlayerController();
            player.passiveItems.Add(new PassiveItem());
            foreach (int identifier in identifiers)
            {
                BlankModificationItem item;
                if (!PickupObjectDatabase.Items.TryGetValue(identifier, out item))
                {
                    item = new BlankModificationItem { PickupObjectId = identifier, name = "synthetic-" + identifier };
                    PickupObjectDatabase.Items.Add(identifier, item);
                }
                player.passiveItems.Add(item);
            }
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            Exchange exchange = new Exchange();
            exchange.host = new EtgMultiplayerPlugin { hosting = true };
            exchange.host.ClearManualPeer();
            exchange.client = new EtgMultiplayerPlugin { mySlot = 1 };
            exchange.client.pickupWireMap = reverse ? DirectoryFor(940,830) : DirectoryFor(830,940);
            exchange.host.pickupWireMap = reverse ? DirectoryFor(830,940) : DirectoryFor(940,830);
            exchange.client.SetManualPeer(new PeerHandle(9));
            exchange.peer = new Peer();
            exchange.host.peers.Add(exchange.peer.handle, exchange.peer);
            // The fixture supplies the connection established before request/ACK dispatch.
            exchange.client.localOriginBinding = exchange.peer.originBinding;
            exchange.client.BeginBlankRequest(new Vector2(3, 4), 10f, 1f, false, true, true);
            Require(exchange.client.sent.Count == 1 && exchange.client.blankPendingRequests.ContainsKey(1),
                "BeginBlankRequest did not send and retain transaction 1.");
            exchange.request = exchange.client.sent[0].bytes;
            exchange.pending = exchange.client.blankPendingRequests[1];
            return exchange;
        }
        private static void Receive(Exchange exchange, byte[] packet)
        {
            Require(IsCompletePacket(packet), "Actual Mod blank shape rejected the request.");
            exchange.host.currentEnvelopeBinding = exchange.client.localOriginBinding;
            try { exchange.host.HandleBlankUsed(packet, exchange.peer.handle); }
            finally { exchange.host.currentEnvelopeBinding = 0; }
        }
        private static byte[] LastAck(Exchange exchange)
        {
            SentPacket sentPacket = exchange.host.sent[exchange.host.sent.Count - 1];
            Require(sentPacket.target.Equals(exchange.peer.handle) && IsCompletePacket(sentPacket.bytes)
                && sentPacket.bytes[4] == MsgBlankAck && BitConverter.ToUInt32(sentPacket.bytes, 8) == 1,
                "Actual ACK has the wrong shape, destination or transaction.");
            return sentPacket.bytes;
        }
        private static void Execute(Exchange exchange)
        {
            effectOwner = exchange.host;
            exchange.host.TickDeferredBlanks();
            Require(exchange.host.effectCalls == 1 && exchange.host.blankExecutions == 1
                && exchange.host.BlankReceiverFor(exchange.peer).StateOfSequence(1) == TxnState.Executed,
                "The actual queue did not execute and commit exactly one effect endpoint.");
        }
        private static bool SamePacket(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++)
                if (first[index] != second[index]) return false;
            return true;
        }
        private static byte[] Resized(byte[] original, int size)
        {
            byte[] changed = new byte[size];
            Array.Copy(original, changed, Math.Min(original.Length, size));
            return changed;
        }
        private static void RoundTrip(int[] identifiers, int expectedLength)
        {
            Exchange exchange = Fresh(identifiers);
            byte[] packet = exchange.request;
            Require(packet.Length == expectedLength && packet[BlankCapabilityCountOffset] == identifiers.Length,
                "Collection/build/write changed the declared count or payload length.");
            Require(IsCompletePacket(packet), "Actual Mod shape rejected a complete capability packet.");
            for (int index = 0; index < identifiers.Length; index++)
                Require(BitConverter.ToInt32(packet, BlankCapabilityIdsOffset + index * 4) == identifiers[index],
                    "Capability IDs lost order or a repeated entry.");
            Require(ReferenceEquals(exchange.client.sentReferences[0], exchange.pending.packet)
                && SamePacket(packet, exchange.pending.packet), "Initial send did not retain its full request.");
            Receive(exchange, packet);
            Require(LastAck(exchange)[6] == BlankAckAccepted && exchange.host.pendingBlankReplays.Count == 1,
                "Complete request was not admitted once.");
            BlankEffectProfiles.BlankEffectSpec spec = exchange.host.pendingBlankReplays[0].capability;
            if (identifiers.Length == 0)
            {
                Require(spec == null && PickupObjectDatabase.Reads == 0, "Empty capability unexpectedly resolved items.");
                return;
            }
            Require(spec != null && spec.itemCount == identifiers.Length && spec.items.Count == identifiers.Length
                && spec.sourceSlot == exchange.peer.assignedSlot
                && spec.capabilityRevision == BitConverter.ToUInt32(packet, BlankCapabilityRevisionOffset)
                && PickupObjectDatabase.Reads == identifiers.Length,
                "Read/Resolve did not retain the full capability and authenticated slot.");
            for (int index = 0; index < identifiers.Length; index++)
                Require(ReferenceEquals(spec.items[index], PickupObjectDatabase.Items[identifiers[index]]),
                    "Read/Resolve did not use the synthetic database entry in wire order.");
            Require(packet.Length <= WireProtocol.MaxInnerPayload, "Capability packet exceeded the product payload budget.");
        }
        private static void Conflict(int changedIndex, bool executed)
        {
            Exchange exchange = Fresh(DistinctIds(6));
            Receive(exchange, exchange.request);
            PendingBlankReplay admitted = exchange.host.pendingBlankReplays[0];
            if (executed) Execute(exchange);
            byte[] changed = (byte[])exchange.request.Clone();
            int offset = BlankCapabilityIdsOffset + changedIndex * 4;
            Array.Copy(BitConverter.GetBytes(900 + changedIndex), 0, changed, offset, 4);
            Require(BitConverter.ToUInt32(changed, 24) == BitConverter.ToUInt32(exchange.request, 24)
                && BitConverter.ToUInt32(changed, BlankCapabilityRevisionOffset)
                    == BitConverter.ToUInt32(exchange.request, BlankCapabilityRevisionOffset),
                "Conflict input changed the transaction or revision.");
            Receive(exchange, changed);
            byte[] ack = LastAck(exchange);
            ReliableTransactionReceiver ledger = exchange.host.BlankReceiverFor(exchange.peer);
            Require(ack[6] == BlankAckRejected && ack[12] == BlankReasonStale
                && exchange.host.blankRequestsStale == 1 && exchange.host.blankRequestsDuplicate == 0
                && exchange.host.blankRequestsAccepted == 1 && PickupObjectDatabase.Reads == 6
                && ledger.StateOfSequence(1) == (executed ? TxnState.Executed : TxnState.Accepted),
                "Changed trailing ID did not conflict through the real payload hash and ledger.");
            Require(exchange.host.effectCalls == (executed ? 1 : 0)
                && exchange.host.pendingBlankReplays.Count == (executed ? 0 : 1)
                && (executed || ReferenceEquals(admitted, exchange.host.pendingBlankReplays[0])),
                "Conflict changed retained work or executed another effect endpoint.");
        }
        private static void ExactDuplicate()
        {
            Exchange exchange = Fresh(new[] { 321, 322, 321, 343, 344, 344 });
            Receive(exchange, exchange.request);
            PendingBlankReplay admitted = exchange.host.pendingBlankReplays[0];
            Receive(exchange, (byte[])exchange.request.Clone());
            Require(LastAck(exchange)[6] == BlankAckAccepted && exchange.host.blankRequestsAccepted == 1
                && exchange.host.blankRequestsDuplicate == 1 && exchange.host.pendingBlankReplays.Count == 1
                && ReferenceEquals(admitted, exchange.host.pendingBlankReplays[0]) && exchange.host.effectCalls == 0,
                "Exact accepted retry changed the queue or ACK.");
            Execute(exchange);
            Require(ReferenceEquals(exchange.host.executedCapability, admitted.capability)
                && exchange.host.executedCapability.items.Count == 6,
                "Host execution did not pass the full resolved capability to its effect endpoint.");
            for (int retry = 0; retry < 2; retry++)
            {
                Receive(exchange, (byte[])exchange.request.Clone());
                Require(LastAck(exchange)[6] == BlankAckExecuted, "Exact completed retry did not return Executed.");
                exchange.host.TickDeferredBlanks();
            }
            Require(exchange.host.effectCalls == 1
                && exchange.host.blankExecutions == 1 && exchange.host.blankRequestsDuplicate == 3
                && exchange.host.pendingBlankReplays.Count == 0 && PickupObjectDatabase.Reads == 6,
                "Completed duplicate re-resolved or re-executed its capability.");
        }
        private static void LostAckRetry(int count)
        {
            Exchange exchange = Fresh(DistinctIds(count));
            Receive(exchange, exchange.request);
            byte[] retained = exchange.pending.packet;
            GameManager.Instance.PrimaryPlayer.passiveItems.Clear();
            Time.unscaledTime = exchange.pending.nextRetryAt - 0.01f;
            exchange.client.TickBlankRequests();
            Require(exchange.client.sent.Count == 1, "Retry ran before the product interval.");
            for (int retry = 1; retry <= 2; retry++)
            {
                Time.unscaledTime = exchange.pending.nextRetryAt;
                exchange.client.TickBlankRequests();
                byte[] packet = exchange.client.sent[retry].bytes;
                Require(ReferenceEquals(exchange.client.sentReferences[retry], retained)
                    && ReferenceEquals(exchange.pending.packet, retained) && SamePacket(packet, exchange.request)
                    && packet[BlankCapabilityCountOffset] == count && IsCompletePacket(packet),
                    "TickBlankRequests did not resend the complete original array.");
                Receive(exchange, packet);
                Require(LastAck(exchange)[6] == (retry == 1 ? BlankAckAccepted : BlankAckExecuted),
                    "Lost-ACK retransmission did not keep the actual receiver state.");
                if (retry == 1) Execute(exchange);
                else
                {
                    exchange.client.currentEnvelopeBinding = exchange.peer.originBinding;
                    try { exchange.client.HandleBlankAck(LastAck(exchange)); }
                    finally { exchange.client.currentEnvelopeBinding = 0; }
                }
            }
            Time.unscaledTime = 20f;
            exchange.client.TickBlankRequests();
            Require(exchange.client.sent.Count == 3 && exchange.client.blankRequestRetries == 2
                && exchange.client.blankPendingRequests.Count == 0 && exchange.client.blankExecutedAcks == 1
                && exchange.client.blankRequestFailures == 0 && exchange.host.effectCalls == 1,
                "Executed ACK did not retire the original retry without re-execution.");
        }
        private static void RelayEcho()
        {
            Exchange exchange = Fresh(DistinctIds(6));
            Receive(exchange, exchange.request);
            Execute(exchange);
            byte[] relay = exchange.host.sent[exchange.host.sent.Count - 1].bytes;
            Require(relay.Length == 52 && relay[4] == MsgBlankUsed && relay[5] == 1
                && (relay[6] & BlankFlagRelay) != 0 && relay[BlankCapabilityCountOffset] == 0
                && BitConverter.ToUInt32(relay, BlankCapabilityRevisionOffset) == 0 && IsCompletePacket(relay),
                "Host relay did not retain the minimum empty-capability layout.");
            exchange.client.HandleBlankRelay(relay);
            effectOwner = exchange.client;
            exchange.client.TickDeferredBlanks();
            exchange.client.HandleBlankRelay((byte[])relay.Clone());
            Require(exchange.client.blankRelayOwnEchoes == 1 && exchange.client.blankRequestsDuplicate == 1
                && exchange.client.pendingBlankReplays.Count == 0 && exchange.client.effectCalls == 0
                && exchange.client.BlankRelayReceiver(0).StateOfSequence(1) == TxnState.Executed
                && exchange.client.BlankRelayReceiver(0).TerminalPrefix == 2,
                "Own echo replayed or failed to commit the real relay ledger.");
            EtgMultiplayerPlugin observer = new EtgMultiplayerPlugin { mySlot = 2 };
            observer.SetManualPeer(new PeerHandle(9));
            observer.HandleBlankRelay(relay);
            effectOwner = observer;
            observer.TickDeferredBlanks();
            observer.HandleBlankRelay((byte[])relay.Clone());
            observer.TickDeferredBlanks();
            Require(observer.effectCalls == 1 && observer.executedCapability == null
                && observer.pendingBlankReplays.Count == 0 && observer.blankRequestsDuplicate == 1
                && observer.BlankRelayReceiver(0).StateOfSequence(1) == TxnState.Executed,
                "Other receiver did not replay the empty relay exactly once.");
        }
        private static void CrossLayout(bool reverse)
        {
            int sender = reverse ? 940 : 830, local = reverse ? 830 : 940;
            Exchange e = Fresh(new[] {sender, sender}, reverse);
            var expected = new BlankModificationItem { PickupObjectId = local, name = "mod:a", MakeBlankDealDamage = true, BlankDamage = 3f };
            var decoy = new BlankModificationItem { PickupObjectId = sender, name = "mod:b", MakeBlankDealDamage = true, BlankDamage = 11f };
            PickupObjectDatabase.Items.Clear();
            PickupObjectDatabase.Items.Add(local, expected); PickupObjectDatabase.Items.Add(sender, decoy);
            Receive(e, e.request); Execute(e);
            var spec = e.host.executedCapability;
            Require(spec != null && spec.items.Count == 2 && spec.items[0] == expected && spec.items[1] == expected && spec.damage == 6f,
                "Expected two mod:a modifiers; actual damage=" + (spec == null ? "none" : spec.damage.ToString()));
            Require(BitConverter.ToInt32(e.request, BlankCapabilityIdsOffset) == 824, "Client sent its own DB slot");
            Receive(e, e.pending.packet);
            Require(LastAck(e)[6] == BlankAckExecuted && e.host.effectCalls == 1, "Stable retry replayed the modifiers");
        }
        public static int RunBlankCapabilityWireCases(string stock)
        {
            Case("reflection-flag-roundtrip", delegate {
                EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
                byte[] ordinary = sender.BuildBlankDatagram(new Vector2(), 25f, 0.5f, false, true, true, 1, false);
                byte[] reflecting = sender.BuildBlankDatagram(new Vector2(), 25f, 0.5f, false, true, true, 1, false, 0, true);
                Require(reflecting.Length == 52 && IsCompletePacket(reflecting), "Reflection changed shape");
                Require((reflecting[6] ^ ordinary[6]) == 0x20, "Reflection flag missing");
                Require(reflecting[33] == 0 && reflecting[34] == 0 && reflecting[35] == 0, "Reserved bytes changed");
                Require(BlankPayloadHash(reflecting) != BlankPayloadHash(ordinary), "Reflection is absent from payload digest");
                Require(sender.ReadBlankCapability(reflecting, 1).reflectsEnemyBullets, "Synergy without items was lost");
                Require(sender.ReadBlankCapability(ordinary, 1) == null, "Ordinary blank gained a capability");
            });
            foreach (string id in stock.Split(',')) stockIds.Add(int.Parse(id));
            Case("cross-layout-a-to-b", delegate { CrossLayout(false); });
            Case("cross-layout-b-to-a", delegate { CrossLayout(true); });
            Case("unknown-sender-id-is-not-stock", delegate {
                var e = Fresh(new[] {900});
                Receive(e, e.request); Execute(e);
                Require(e.host.executedCapability == null && e.host.blankCapabilityRejected == 1, "Unregistered sender modifier executed");
            });
            Case("raw-local-id-is-not-a-wire-reference", delegate {
                var e = Fresh(new[] {940});
                Array.Copy(BitConverter.GetBytes(940), 0, e.request, BlankCapabilityIdsOffset, 4);
                Receive(e, e.request); Execute(e);
                Require(e.host.executedCapability == null && e.host.blankCapabilityRejected == 1, "Host picked a valid local item using a nonexistent wire slot");
            });
            for (int count = 0; count <= 4; count++)
            {
                int captured = count;
                Case("compatible-count-" + captured, delegate { RoundTrip(DistinctIds(captured), 52); });
            }
            Case("six-id-roundtrip", delegate { RoundTrip(DistinctIds(6), 60); });
            Case("repeated-id-roundtrip", delegate { RoundTrip(new[] { 321, 322, 321, 343, 344, 344 }, 60); });
            Case("maximum-255-roundtrip", delegate { RoundTrip(DistinctIds(255), 1056); });
            foreach (int count in new[] { 0, 4, 6, 255 })
            {
                int captured = count;
                Case("shape-tail-" + captured, delegate {
                    Exchange exchange = Fresh(DistinctIds(captured));
                    Require(IsCompletePacket(exchange.request), "Complete shape was rejected.");
                    Require(!IsCompletePacket(Resized(exchange.request, exchange.request.Length - 1)), "Missing tail was admitted.");
                    Require(!IsCompletePacket(Resized(exchange.request, exchange.request.Length + 1)), "Extra tail was admitted.");
                    Require(!IsCompletePacket(Resized(exchange.request, exchange.request.Length + 4)), "Extra ID tail was admitted.");
                });
            }
            Case("declared-count-mismatch", delegate {
                Exchange exchange = Fresh(DistinctIds(6));
                byte[] more = (byte[])exchange.request.Clone(); more[BlankCapabilityCountOffset] = 7;
                byte[] less = (byte[])exchange.request.Clone(); less[BlankCapabilityCountOffset] = 5;
                Require(!IsCompletePacket(more) && !IsCompletePacket(less), "Declared count did not determine exact length.");
                byte[] oldLength = Resized(exchange.request, 52);
                Require(!IsCompletePacket(oldLength), "Six-ID request truncated to legacy length was admitted.");
            });
            Case("initial-shape-boundary", delegate {
                Exchange exchange = Fresh(DistinctIds(6));
                byte[] magic = (byte[])exchange.request.Clone(); magic[0] ^= 1;
                byte[] revision = (byte[])exchange.request.Clone(); revision[7] ^= 1;
                Require(!IsCompletePacket(null) && !IsCompletePacket(new byte[7])
                    && !IsCompletePacket(magic) && !IsCompletePacket(revision), "Actual initial/header boundary admitted invalid input.");
            });
            Case("fifth-id-conflict-accepted", delegate { Conflict(4, false); });
            Case("sixth-id-conflict-accepted", delegate { Conflict(5, false); });
            Case("fifth-id-conflict-executed", delegate { Conflict(4, true); });
            Case("sixth-id-conflict-executed", delegate { Conflict(5, true); });
            Case("exact-retry-no-reexecution", ExactDuplicate);
            Case("lost-ack-six-full-retry", delegate { LostAckRetry(6); });
            Case("lost-ack-255-full-retry", delegate { LostAckRetry(255); });
            Case("empty-relay-own-echo", RelayEcho);
            Console.WriteLine("BLANK-CAPABILITY-WIRE cases=" + wireCases + " failures=" + wireFailures + " errors=" + wireErrors);
            return wireErrors != 0 ? 2 : wireFailures != 0 ? 1 : 0;
        }
    }
}

public static class BlankCapabilityWireMain
{
    public static int Main(string[] args) { return EtgMultiplayer.EtgMultiplayerPlugin.RunBlankCapabilityWireCases(args[0]); }
}
