using System;
using System.Collections.Generic;
using UnityEngine;

// Compiled beside the full EnvironmentAlivePending fixture in both modes.
// Unity/Harmony callbacks and datagram delivery are explicit models. Product
// Minor prefix/send/register, host admission/drain/apply/ACK and Door admission
// are source slices; this fixture does not claim Steam or native execution.
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Peer, TransactionLedger> cursePotReportLedgers = new Dictionary<Peer, TransactionLedger>();
        private readonly List<uint> doorReplies = new List<uint>();
        private int discardedBlankQueues;
        private void DropCursePotState(MinorBreakable target) {}
        private void CaptureKickableBreak(MinorBreakable target) {}
        private void DiscardHostBlankQueue(Peer peer) { discardedBlankQueues++; }
        private void SendDoorStateTo(PeerHandle target, byte doorClass, byte lockMode, int id, Vector2 position, uint txn)
        { doorReplies.Add(txn); }

        private static void AddTarget(EtgMultiplayerPlugin plugin, Component target)
        {
            plugin.world.Add(target.id, target);
            if (!plugin.IsClient) plugin.environmentIndex.Add(target.id, target);
        }
        private static EtgMultiplayerPlugin EmptyHost()
        { return new EtgMultiplayerPlugin { IsClient = false, hosting = true }; }

        private static void ReorderedFirstDeliveries()
        {
            Time.unscaledTime = 10f;
            var a = new MinorBreakable { id = 37 };
            var b = new MinorBreakable { id = 38 };
            var client = Client(a);
            AddTarget(client, b);
            var host = EmptyHost();
            var hostA = new MinorBreakable { id = 37 };
            var hostB = new MinorBreakable { id = 38 };
            AddTarget(host, hostA); AddTarget(host, hostB);
            var peer = new Peer();
            Instance = client;
            Check(!MinorBreakPrefix(a) && !MinorBreakPrefix(b), "both live Minor prefixes suppress local native breaks");
            Check(client.wire.Count == 2 && client.pendingEnvironmentRequests.Count == 2
                && a.calls == 0 && b.calls == 0 && !a.IsBroken && !b.IsBroken,
                "two distinct live Minor actions remain pending without local work");
            byte[] first = client.wire[0], second = client.wire[1];
            Check(BitConverter.ToUInt32(first, 12) == 1 && BitConverter.ToUInt32(second, 12) == 2
                && BitConverter.ToInt32(first, 8) == 37 && BitConverter.ToInt32(second, 8) == 38,
                "actual request builder assigns sequential transactions to different live targets");
            // Both datagrams are delivered, second then first. This models order,
            // not a real UDP socket or its Failed/WouldBlock result.
            host.HandleEnvironmentRequest(second, peer);
            host.HandleEnvironmentRequest(first, peer);
            Check(host.pendingHostEnvironmentCount == 2 && peer.environmentLedger.Contains(1)
                && peer.environmentLedger.Contains(2) && peer.environmentLedger.Highest == 2
                && hostA.calls == 0 && hostB.calls == 0,
                "reordered lower-first delivery is admitted before native drain");
            Instance = host;
            host.TickHostEnvironmentRequests();
            Check(hostA.calls == 1 && hostB.calls == 1 && hostA.IsBroken && hostB.IsBroken
                && host.pendingHostEnvironmentCount == 0 && peer.environmentInFlight == 0
                && host.environmentRequestsApplied == 2 && host.wire.Count == 2,
                "reordered live Minor actions each break once and receive one precise ACK");
            Check(BitConverter.ToUInt32(host.wire[0], 8) == 2 && BitConverter.ToUInt32(host.wire[1], 8) == 1,
                "ACKs name actual drain order rather than highest transaction");
            client.HandleEnvironmentAck(host.wire[0]);
            Check(client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests.ContainsKey(1),
                "transaction two ACK clears only transaction two pending");
            client.HandleEnvironmentAck(host.wire[1]);
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 2,
                "transaction one ACK clears the remaining lower-first pending");
            host.HandleEnvironmentRequest(first, peer); host.HandleEnvironmentRequest(second, peer);
            host.TickHostEnvironmentRequests();
            Check(hostA.calls == 1 && hostB.calls == 1 && host.pendingHostEnvironmentCount == 0
                && host.environmentRequestDuplicates == 2 && host.wire.Count == 4,
                "known admitted retries return ACK without repeating either break");
        }

        private static void BusyThenSameTransaction()
        {
            var target = new MinorBreakable { id = 41 };
            var client = Client(target);
            var hostTarget = new MinorBreakable { id = 41 };
            var host = EmptyHost(); AddTarget(host, hostTarget);
            var peer = new Peer(); Instance = client;
            Check(!MinorBreakPrefix(target), "Busy case starts through actual Minor prefix");
            byte[] request = client.wire[0];
            host.pendingHostEnvironmentCount = PendingHostRequestCapacity; // Explicit capacity boundary model.
            host.HandleEnvironmentRequest(request, peer);
            Check(peer.environmentLedger.Count == 0 && !peer.environmentLedger.HasHighest
                && peer.environmentInFlight == 0 && host.wire.Count == 1 && host.wire[0][6] == EnvironmentAckBusy,
                "Busy is answered before Admit and leaves the same transaction retryable");
            client.HandleEnvironmentAck(host.wire[0]);
            Check(client.pendingEnvironmentRequests.ContainsKey(1), "Busy ACK preserves original pending");
            host.pendingHostEnvironmentCount = 0;
            host.HandleEnvironmentRequest(request, peer);
            Check(peer.environmentLedger.Contains(1) && host.pendingHostEnvironmentCount == 1,
                "same unadmitted transaction is accepted when capacity returns");
            Instance = host; host.TickHostEnvironmentRequests();
            client.HandleEnvironmentAck(host.wire[1]);
            Check(hostTarget.calls == 1 && client.pendingEnvironmentRequests.Count == 0,
                "Busy recovery completes exactly one native-boundary break");
        }

        private static void SerialWindowHostBoundary()
        {
            var major = new MajorBreakable { id = 45 };
            var host = Host(major); var peer = new Peer();
            var builder = Client(new MajorBreakable { id = 45 });
            byte[] high = builder.BuildEnvironmentRequestPacket(45, EnvironmentMajor, 1f, Vector2.zero, 128);
            byte[] edge = builder.BuildEnvironmentRequestPacket(45, EnvironmentMajor, 1f, Vector2.zero, 65);
            byte[] old = builder.BuildEnvironmentRequestPacket(45, EnvironmentMajor, 1f, Vector2.zero, 64);
            host.HandleEnvironmentRequest(high, peer);
            host.HandleEnvironmentRequest(edge, peer);
            Check(peer.environmentLedger.Contains(65) && host.pendingHostEnvironmentCount == 2,
                "age63 first delivery enters the actual host queue");
            host.HandleEnvironmentRequest(old, peer);
            Check(!peer.environmentLedger.Contains(64) && host.pendingHostEnvironmentCount == 2
                && host.wire.Count == 1 && host.wire[0][6] == EnvironmentAckUnknown
                && BitConverter.ToUInt32(host.wire[0], 8) == 64,
                "age64 unknown request returns original Unknown ACK without new work");
            Instance = host; host.TickHostEnvironmentRequests();
            Check(major.calls == 2 && Near(major.HitPoints, 98f), "only the two admitted relative damage requests apply");
            host.HandleEnvironmentRequest(high, peer); host.HandleEnvironmentRequest(edge, peer);
            host.TickHostEnvironmentRequests();
            Check(major.calls == 2 && host.environmentRequestDuplicates == 2,
                "known in-window retries never apply relative damage twice");
        }

        private static void ContinuousNormalRequests()
        {
            var client = new EtgMultiplayerPlugin(); var host = EmptyHost(); var peer = new Peer();
            Time.unscaledTime = 30f;
            for (int i = 0; i < 12; i++)
            {
                Time.unscaledTime = 30f + i * 0.1f;
                var local = new MinorBreakable { id = 100 + i };
                var remote = new MinorBreakable { id = local.id };
                AddTarget(client, local); AddTarget(host, remote); Instance = client;
                Check(!MinorBreakPrefix(local), "normal request prefix " + i);
                host.HandleEnvironmentRequest(client.wire[i], peer);
                Instance = host; host.TickHostEnvironmentRequests();
                client.HandleEnvironmentAck(host.wire[i]);
                Check(remote.calls == 1 && local.calls == 0 && client.pendingEnvironmentRequests.Count == 0,
                    "continuous normal request and exact ACK " + i);
            }
            Check(peer.environmentLedger.Count == 12 && peer.environmentLedger.Highest == 12
                && host.environmentRequestsApplied == 12, "continuous ordinary requests retain original behavior");
        }

        private static void FloorAndConnectionConsumers()
        {
            var host = EmptyHost(); var peer = new Peer(); host.peers.Add(peer.handle, peer);
            var target = new MinorBreakable { id = 54 }; AddTarget(host, target);
            var builder = Client(new MinorBreakable { id = 54 });
            byte[] packet = builder.BuildEnvironmentRequestPacket(54, EnvironmentMinor, 100000f, Vector2.zero, 1);
            host.HandleEnvironmentRequest(packet, peer);
            host.environmentRequestCounter = 8;
            host.pendingEnvironmentSends.Add(packet);
            host.ScopeClearEnvironmentSourceSlice();
            Check(host.pendingHostEnvironmentCount == 0 && host.pendingHostEnvironmentRequests.Count == 0
                && peer.environmentLedger.Count == 0 && !peer.environmentLedger.HasHighest
                && host.environmentRequestCounter == 0 && host.pendingEnvironmentSends.Count == 0,
                "actual floor consumer statements clear queue peer ledger counter and queued sends");
            host.HandleEnvironmentRequest(packet, peer);
            peer.blankLedger.Admit(1, TransactionLedger.Accepted);
            host.ScopeDiscardConnectionSourceSlice(peer);
            Check(host.pendingHostEnvironmentCount == 0 && host.pendingHostEnvironmentRequests.Count == 0
                && peer.environmentLedger.Count == 0 && peer.blankLedger.Count == 0
                && peer.environmentInFlight == 0 && host.discardedBlankQueues == 1,
                "actual connection consumer orders discard before both ledger clears and inFlight reset");
            Instance = host; host.TickHostEnvironmentRequests();
            Check(target.calls == 0, "discarded queued requests perform no later break");
            host.HandleEnvironmentRequest(packet, peer); host.TickHostEnvironmentRequests();
            Check(target.calls == 1, "fresh connection scope can admit the reused transaction");
            // Full DiscardConnectionWork and full ClearEnvironmentState outer
            // lifecycle are NOT_RUN: unrelated product domains are not sliced.
        }

        private sealed class DoorModel
        {
            public bool locked = true, busted, found = true, inRange = true;
            public int unlocks, breaks;
        }
        private readonly Dictionary<int, DoorModel> modeledDoors = new Dictionary<int, DoorModel>();
        private void DrainDoorModel()
        {
            // Explicit lookup/range/native Unlock/BreakLock models, not product
            // ApplyDoorLockRequest. The actual host handler produced this queue.
            foreach (PendingDoorLockApply pending in pendingDoorApplies)
            {
                DoorModel door;
                if (!modeledDoors.TryGetValue(pending.id, out door) || !door.found || !door.inRange) continue;
                if (pending.want == DoorLockWire.WantBusted)
                {
                    if (!door.busted) { door.busted = true; door.breaks++; }
                }
                else if (door.locked) { door.locked = false; door.unlocks++; }
            }
            pendingDoorApplies.Clear();
        }
        private static byte[] DoorRequest(uint txn, int id, byte want)
        {
            byte[] request = DoorLockWire.BuildRequest(txn, 1, DoorLockWire.ClassDoorController,
                id, 2f, 3f, DoorLockWire.LockModeNormal);
            request[DoorLockWire.WantOffset] = want;
            return request;
        }
        private static void DoorAncientAdmissionAndKnownReply()
        {
            var host = EmptyHost(); var peer = new Peer();
            peer.environmentLedger.Admit(128, TransactionLedger.Accepted);
            for (uint i = 65; i < 128; i++) peer.environmentLedger.Admit(i, TransactionLedger.Accepted);
            peer.environmentLedger.Admit(129, TransactionLedger.Accepted);
            Check(peer.environmentLedger.Count == 64 && peer.environmentLedger.Contains(128),
                "window128 survives before an ancient door insert");
            var unlock = new DoorModel(); var busted = new DoorModel();
            host.modeledDoors.Add(60, unlock); host.modeledDoors.Add(61, busted);
            byte[] oldUnlock = DoorRequest(1, 60, DoorLockWire.WantUnlocked);
            byte[] oldBusted = DoorRequest(2, 61, DoorLockWire.WantBusted);
            host.HandleDoorLockRequest(oldUnlock, peer); host.HandleDoorLockRequest(oldBusted, peer);
            Check(host.pendingDoorApplies.Count == 2 && host.doorReplies.Count == 0
                && peer.environmentLedger.Contains(128) && peer.environmentLedger.Count == 64,
                "unknown ancient door requests enter original queue without evicting window damage128");
            host.DrainDoorModel();
            host.HandleDoorLockRequest(oldUnlock, peer); host.HandleDoorLockRequest(oldBusted, peer);
            host.DrainDoorModel();
            Check(unlock.unlocks == 1 && busted.breaks == 1 && peer.environmentLedger.Contains(128),
                "ancient retransmission relies on explicit modeled Unlock and BreakLock idempotence");
            int replies = host.doorReplies.Count;
            host.HandleDoorLockRequest(DoorRequest(128, 60, DoorLockWire.WantUnlocked), peer);
            Check(host.pendingDoorApplies.Count == 0 && host.doorReplies.Count == replies + 1
                && host.doorReplies[replies] == 128 && host.doorLockDuplicates == 1,
                "known shared-window retry directly answers through actual door host handler");
        }

#if CANDIDATE
        private static void DedicatedLedgerCases()
        {
            var ledger = new EnvironmentTransactionLedger();
            Check(ledger.Count == 0 && !ledger.HasHighest && ledger.Highest == 0 && ledger.IsNew(128),
                "dedicated empty ledger API");
            ledger.Admit(128, EnvironmentTransactionLedger.Accepted);
            for (uint i = 65; i < 128; i++) ledger.Admit(i, EnvironmentTransactionLedger.Accepted);
            Check(ledger.Count == 64 && ledger.Highest == 128 && ledger.Contains(128)
                && ledger.Contains(65), "128 then65..127 fills bounded serial window");
            ledger.Admit(129, EnvironmentTransactionLedger.Accepted);
            Check(ledger.Count == 64 && ledger.Highest == 129 && ledger.Contains(128)
                && !ledger.Contains(65) && ledger.Contains(66), "max-age eviction avoids FIFO duplicate128 counterexample");
            ledger.Admit(1, EnvironmentTransactionLedger.Accepted);
            Check(ledger.Count == 64 && !ledger.Contains(1) && ledger.Contains(128),
                "ancient insertion evicts itself rather than in-window128");
            ledger.Update(128, EnvironmentTransactionLedger.Executed);
            ledger.Update(1, EnvironmentTransactionLedger.Executed);
            Check(ledger.StatusOf(128) == EnvironmentTransactionLedger.Executed
                && ledger.StatusOf(1) == EnvironmentTransactionLedger.Unknown
                && ledger.CountWithStatus(EnvironmentTransactionLedger.Executed) == 1
                && ledger.CountWithStatus(EnvironmentTransactionLedger.Accepted) == 63,
                "Update known only and CountWithStatus preserve status API");
            ledger.Admit(128, EnvironmentTransactionLedger.Accepted);
            Check(ledger.Count == 64 && ledger.Highest == 129
                && ledger.CountWithStatus(EnvironmentTransactionLedger.Accepted) == 64,
                "known readmission updates without adding or moving highest");
            ledger.Clear();
            Check(ledger.Count == 0 && !ledger.HasHighest && ledger.Highest == 0
                && ledger.CountWithStatus(EnvironmentTransactionLedger.Accepted) == 0,
                "dedicated Clear resets dictionary watermark and status count");
            ledger.Admit(uint.MaxValue - 1, EnvironmentTransactionLedger.Accepted);
            ledger.Admit(uint.MaxValue, EnvironmentTransactionLedger.Accepted);
            Check(ledger.IsNew(0), "normal uint wrap moves forward");
            ledger.Admit(0, EnvironmentTransactionLedger.Accepted);
            ledger.Admit(1, EnvironmentTransactionLedger.Accepted);
            Check(ledger.Highest == 1 && ledger.Count == 4 && ledger.Contains(uint.MaxValue - 1)
                && !ledger.IsNew(uint.MaxValue) && ledger.IsNew(2), "wrap comparison and retained retry identities");
            ledger.Clear(); ledger.Admit(128, EnvironmentTransactionLedger.Accepted);
            ledger.Admit(65, EnvironmentTransactionLedger.Accepted);
            Check(unchecked(ledger.Highest - 65u) == 63 && unchecked(ledger.Highest - 64u) == 64
                && !ledger.Contains(64), "age63 versus64 fixture endpoints");
        }
#endif
        public static int Main()
        {
            AlivePendingMain(); // Preserve every existing Alive assertion/formula.
            foreach (Action test in new Action[] { ReorderedFirstDeliveries, BusyThenSameTransaction,
                SerialWindowHostBoundary, ContinuousNormalRequests, FloorAndConnectionConsumers,
                DoorAncientAdmissionAndKnownReply
#if CANDIDATE
                , DedicatedLedgerCases
#endif
            })
            {
                Console.WriteLine("CASE " + test.Method.Name);
                try { test(); }
                catch (AssertionFailure) {}
                catch (Exception error)
                {
                    Console.WriteLine("EXCEPTION_TYPE " + error.GetType().FullName);
                    Console.WriteLine("EXCEPTION_MESSAGE " + error.Message);
                    Console.WriteLine("EXCEPTION_STACK " + error.StackTrace);
                    return 1;
                }
            }
            Console.WriteLine("ENVIRONMENT_REORDERED_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
