using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly List<int> eaten = new List<int>();
        private readonly List<int> authors = new List<int>();

        private Peer Join(int slot)
        {
            Peer peer = new Peer { assignedSlot = slot, handle = new PeerHandle { id = slot }, incarnationId = Guid.NewGuid() };
            peers[peer.handle] = peer;
            remotePlayers[slot] = new Peer { hasPos = true, floor = (ushort)hostFloorCounter };
            activeEffectsState.activeItemAnswerIncarnation[slot] = peer.incarnationId;
            return peer;
        }

        private void RequestEat(Peer peer, int enemy, uint txn)
        {
            if (!enemyStates.ContainsKey(enemy))
            {
                AIActor actor = new AIActor();
                actor.erase = delegate { eaten.Add(enemy); authors.Add(applyingEffectAttributionSlot); };
                actor.gameObject.parts[typeof(KeyBulletManController)] = new KeyBulletManController();
                enemyStates.Add(enemy, new EnemyState { actor = actor, floor = hostFloorCounter });
            }
            byte[] packet = BuildEnvironmentTrapRequestPacket(enemy, Vector2.zero, txn, CheeseWheelEatEnemyTrapAction);
            packet[5] = (byte)peer.assignedSlot;
            HandleEnvironmentRequest(packet, peer);
        }

        private void ExpectAck(int index, Peer peer, int enemy, uint txn, byte status)
        {
            byte actual = peer.environmentLedger.StatusOf(txn);
            Check(actual == status, "txn " + txn + " ledger expected " + status + ", got " + actual + ", sent " + answers.Count);
            Check(answers.Count > index && targets[index].Equals(peer.handle), "ACK recipient " + txn);
            byte[] packet = answers[index];
            Check(packet.Length == 40 && packet[4] == 0x85 && packet[6] == status && packet[7] == ProtocolRevision
                && BitConverter.ToUInt32(packet, 8) == txn && BitConverter.ToInt32(packet, 12) == enemy, "ACK body " + txn);
        }

        private static void CheckCheeseTransactions(CheeseWheelItem cheese)
        {
            Time.unscaledTime = 10;
            var host = Fixture(false, 5);
            Peer first = host.Join(1);
            host.RequestEat(first, 20, 101);
            host.TickHostEnvironmentRequests();
            Check(host.answers.Count == 0 && first.environmentInFlight == 0 && first.environmentLedger.StatusOf(101) == EnvironmentAckBusy
                && host.activeEffectsState.pendingCheeseEatsBySlot[1].Count == 1, "external queue takes ownership");
            Check(!IsActorEligibleForCheeseEat(host.enemyStates[20].actor, true), "predicted target suppresses another normal collision");
            host.RequestEat(first, 20, 101);
            host.ExpectAck(0, first, 20, 101, EnvironmentAckBusy);
            Check(first.environmentInFlight == 0, "retry did not take another queue slot");
            host.RequestEat(first, 20, 102);
            host.TickHostEnvironmentRequests();
            host.ExpectAck(1, first, 20, 102, EnvironmentAckUnknown);
            Check(host.activeEffectsState.pendingCheeseEatsBySlot[1].Count == 1, "conflict does not steal pending target");
            var other = Fixture(false, 6);
            Peer independent = other.Join(1);
            other.RequestEat(independent, 20, 101);
            other.TickHostEnvironmentRequests();
            Time.unscaledTime = 10.149f;
            host.TickPendingCheeseEats();
            Time.unscaledTime = 10.15f;
            host.TickPendingCheeseEats();
            Check(host.answers.Count == 2 && host.eaten.Count == 0, "wait through inclusive deadline");
            Check(host.Execute(cheese, ActiveProfileCheeseWheel, 1, Vector2.zero), "lease at deadline");
            host.ExpectAck(2, first, 20, 101, EnvironmentAckApplied);
            host.RequestEat(first, 20, 101);
            host.ExpectAck(3, first, 20, 101, EnvironmentAckApplied);
            host.RequestEat(first, 20, 102);
            host.ExpectAck(4, first, 20, 102, EnvironmentAckUnknown);
            host.RequestEat(first, 20, 103);
            host.RequestEat(first, 21, 104);
            host.TickHostEnvironmentRequests();
            host.ExpectAck(5, first, 20, 103, EnvironmentAckUnknown);
            host.ExpectAck(6, first, 21, 104, EnvironmentAckApplied);
            host.TickPendingCheeseEats();
            Check(host.answers.Count == 7 && host.eaten.Count == 2 && host.eaten[0] == 20 && host.eaten[1] == 21
                && host.enemyStates[20].actor.GetComponent<KeyBulletManController>().rewards == 1
                && host.authors[0] == 1 && host.applyingEffectAttributionSlot == -1, "award once with restored attribution");
            Check(!host.enemyStates[20].actor.silent && host.enemyStates[21].actor.silent
                && host.activeEffectsState.hostCheeseLastEatAudioAt == Time.unscaledTime, "one sound across deferred and immediate eats");
            Time.unscaledTime = 10.151f;
            other.TickPendingCheeseEats();
            other.TickPendingCheeseEats();
            other.ExpectAck(0, independent, 20, 101, EnvironmentAckUnknown);
            Check(other.answers.Count == 1 && other.eaten.Count == 0, "isolated host times out once");

            var full = Fixture(false, 7);
            Peer owner = full.Join(1), neighbor = full.Join(2);
            for (int index = 0; index < 9; index++) full.RequestEat(owner, 30 + index, (uint)(300 + index));
            for (int frame = 0; frame < 3; frame++) full.TickHostEnvironmentRequests();
            full.ExpectAck(0, owner, 38, 308, EnvironmentAckUnknown);
            full.RequestEat(neighbor, 30, 300);
            full.TickHostEnvironmentRequests();
            Check(full.activeEffectsState.pendingCheeseEatsBySlot[1].Count == 8 && full.activeEffectsState.pendingCheeseEatsBySlot[2].Count == 1, "eight per slot");
            full.Execute(cheese, ActiveProfileCheeseWheel, 1, Vector2.zero);
            for (int index = 0; index < 8; index++) full.ExpectAck(index + 1, owner, 30 + index, (uint)(300 + index), EnvironmentAckApplied);
            Check(full.eaten.Count == 8 && full.eaten[0] == 30 && full.eaten[7] == 37, "immediate flush in arrival order");
            full.sessionAuthority.InstallEpoch(8);
            full.TickPendingCheeseEats();
            full.ExpectAck(9, neighbor, 30, 300, EnvironmentAckUnknown);
            Check(full.activeEffectsState.pendingCheeseEatsBySlot.Count == 0, "epoch retires other pending slot");
            var late = Fixture(false, 1);
            Peer delayed = late.Join(1);
            late.RequestEat(delayed, 11, 1);
            late.RequestEat(delayed, 12, 2);
            late.TickHostEnvironmentRequests();
            Time.unscaledTime += .16f;
            late.TickPendingCheeseEats();
            late.ExpectAck(0, delayed, 12, 2, EnvironmentAckUnknown);
            late.ExpectAck(1, delayed, 11, 1, EnvironmentAckUnknown);
            late.RequestEat(delayed, 13, 3);
            late.TickHostEnvironmentRequests();
            late.sessionAuthority.InstallEpoch(2);
            late.Execute(cheese, ActiveProfileCheeseWheel, 1, Vector2.zero);
            late.ExpectAck(2, delayed, 13, 3, EnvironmentAckUnknown);
            Check(late.eaten.Count == 0 && late.HasActiveHostCheeseLease(1), "new lease cannot revive old epoch");
            late.RetireCheeseWheelSlot(1);
            late.RequestEat(delayed, 14, 4);
            late.RequestEat(delayed, 15, 5);
            late.TickHostEnvironmentRequests();
            late.enemyStates[14].actor.healthHaver.IsDead = true;
            late.Execute(cheese, ActiveProfileCheeseWheel, 2, Vector2.zero);
            late.ExpectAck(3, delayed, 14, 4, EnvironmentAckUnknown);
            late.ExpectAck(4, delayed, 15, 5, EnvironmentAckApplied);
            Check(late.HasActiveHostCheeseLease(1) && late.eaten.Count == 1 && late.eaten[0] == 15, "recheck target on lease arrival");
            CheckConnectionRetirement(cheese);
        }

        private static void CheckConnectionRetirement(CheeseWheelItem cheese)
        {
            var host = Fixture(false, 8);
            Peer peer = host.Join(1), neighbor = host.Join(2);
            host.RequestEat(peer, 25, 1);
            host.RequestEat(neighbor, 35, 1);
            host.TickHostEnvironmentRequests();
            host.DiscardConnectionWork(peer);
            Check(!host.activeEffectsState.pendingCheeseEatsBySlot.ContainsKey(1) && peer.environmentLedger.Count == 0
                && host.activeEffectsState.pendingCheeseEatsBySlot[2].Count == 1 && neighbor.environmentLedger.StatusOf(1) == EnvironmentAckBusy,
                "retire original connection before handle reuse, not neighbor");
            host.peers.Remove(peer.handle);
            peer.handle = new PeerHandle { id = 3 };
            host.peers[peer.handle] = peer;
            host.RequestEat(peer, 26, 1);
            host.Execute(cheese, ActiveProfileCheeseWheel, 1, Vector2.zero);
            Check(host.eaten.Count == 0 && host.answers.Count == 0 && peer.environmentLedger.StatusOf(1) == EnvironmentAckBusy,
                "connection replacement cannot consume or settle the previous pending request");
            host.TickHostEnvironmentRequests();
            host.ExpectAck(0, peer, 26, 1, EnvironmentAckApplied);
            Check(host.eaten.Count == 1 && host.eaten[0] == 26, "only replacement consumes");
            host.DiscardConnectionWork(peer);
            Check(host.HasActiveHostCheeseLease(1), "connection retirement does not release seat lease");
            host.RetireActiveItemAnswersForRebind(1, Guid.NewGuid());
            Check(!host.HasActiveHostCheeseLease(1), "seat replacement ends lease");
            host.RequestEat(peer, 27, 2);
            host.TickHostEnvironmentRequests();
            host.RetireActiveItemAnswersForRebind(1, Guid.Empty);
            Check(!host.activeEffectsState.pendingCheeseEatsBySlot.ContainsKey(1) && host.activeEffectsState.pendingCheeseEatsBySlot.ContainsKey(2),
                "departure retires only its pending request");
            host.RequestEat(peer, 28, 3);
            host.TickHostEnvironmentRequests();
            Check(host.activeEffectsState.pendingCheeseEatsBySlot.Count == 2, "both slots waiting before floor teardown");
            host.ClearEnemies();
            host.sessionAuthority.PublishHostFloor(5);
            host.TickPendingCheeseEats();
            Check(host.activeEffectsState.pendingCheeseEatsBySlot.Count == 0 && host.activeEffectsState.cheeseConsumedEnemies.Count == 0
                && host.answers.Count == 1, "floor teardown drops pending and consumed targets");

            var moved = Fixture(false, 9);
            Peer previous = moved.Join(1);
            moved.RequestEat(previous, 19, 1);
            moved.TickHostEnvironmentRequests();
            previous.assignedSlot = 2;
            moved.Execute(cheese, ActiveProfileCheeseWheel, 1, Vector2.zero);
            Check(moved.eaten.Count == 0 && moved.answers.Count == 0 && previous.environmentLedger.StatusOf(1) == EnvironmentAckBusy,
                "injected stale source cannot collect for a different slot");
        }

        private static void CheckEnvironmentScheduling()
        {
            var host = Fixture(false, 5);
            Peer first = host.Join(1), second = host.Join(2);
            host.remotePlayers[1].hasPos = host.remotePlayers[2].hasPos = false;
            for (int index = 1; index <= 4; index++) host.RequestEat(first, index, (uint)index);
            host.RequestEat(second, 11, 1);
            host.RequestEat(second, 12, 2);
            host.TickHostEnvironmentRequests();
            host.ExpectAck(0, first, 1, 1, EnvironmentAckUnknown);
            host.ExpectAck(1, second, 11, 1, EnvironmentAckUnknown);
            host.ExpectAck(2, first, 2, 2, EnvironmentAckUnknown);
            Check(host.answers.Count == 3 && first.environmentInFlight == 2 && second.environmentInFlight == 1, "three attempts across two queues");
            host.TickHostEnvironmentRequests();
            host.ExpectAck(3, second, 12, 2, EnvironmentAckUnknown);
            host.ExpectAck(4, first, 3, 3, EnvironmentAckUnknown);
            host.ExpectAck(5, first, 4, 4, EnvironmentAckUnknown);
            Check(host.environmentState.pendingHostEnvironmentCount == 0, "idle peer does not cost a turn");

            first.environmentInFlight = PendingHostRequestPerConnection;
            host.RequestEat(first, 5, 5);
            Check(!first.environmentLedger.Contains(5) && host.environmentState.pendingHostEnvironmentCount == 0
                && host.answers[6][6] == EnvironmentAckBusy && BitConverter.ToUInt32(host.answers[6], 8) == 5, "full queue Busy without admission");
            first.environmentInFlight = 0;
            host.RequestEat(first, 5, 5);
            Check(first.environmentInFlight == 1 && first.environmentLedger.StatusOf(5) == EnvironmentAckBusy, "retry admitted");
            var frame = new CrestOfferingFrame { operation = Guid.NewGuid() };
            host.crestOfferings.Add(frame.operation, new CrestOfferingTransaction());
            host.HostEnvironmentQueueFor(second).requests.Enqueue(new PendingEnvironmentRequest {
                crestOffering = frame, slot = 2, floor = host.hostFloorCounter, epoch = host.sessionEpoch,
                connectionGeneration = second.connectionGeneration });
            second.environmentInFlight++;
            host.environmentState.replayQueue.HostRequestQueued();
            host.RequestEat(second, 13, 3);
            host.TickHostEnvironmentRequests(true);
            Check(host.crestSlot == 2 && host.answers.Count == 7 && host.environmentState.pendingHostEnvironmentCount == 2
                && first.environmentInFlight == 1 && second.environmentInFlight == 1, "crest-only leaves other work queued");
            host.DiscardConnectionWork(second);
            Check(host.environmentState.pendingHostEnvironmentCount == 1 && second.environmentInFlight == 0, "discard only departing connection");
            host.sessionAuthority.PublishHostFloor(5);
            host.TickHostEnvironmentRequests();
            host.ExpectAck(7, first, 5, 5, EnvironmentAckUnknown);
            Check(host.environmentState.environmentRequestsStale == 1 && host.answers.Count == 8 && first.environmentInFlight == 0
                && host.environmentState.pendingHostEnvironmentCount == 0, "floor change settles stale request without replaying cancelled work");

            host.environmentState.pendingEnvironmentReplayFirstAt[5] = 1;
            host.environmentState.pendingEnvironmentReplayAttempts[5] = 7;
            Time.unscaledTime = 3;
            Check(!host.EnvironmentReplayEpisodeExhausted(5), "time alone does not exhaust replay");
            host.environmentState.pendingEnvironmentReplayAttempts[5] = 8;
            Time.unscaledTime = 2.99f;
            Check(!host.EnvironmentReplayEpisodeExhausted(5), "attempts alone do not exhaust replay");
            Time.unscaledTime = 3;
            Check(host.EnvironmentReplayEpisodeExhausted(5) && EnvironmentReplayDrainPerFrame == 2, "ordinary replay budget and cutoff");
        }

        internal sealed class NpcPersonalVariant { public int source; }
        private sealed class CrestOfferingTransaction {}
        private readonly Dictionary<Guid, CrestOfferingTransaction> crestOfferings = new Dictionary<Guid, CrestOfferingTransaction>();
        private readonly HashSet<Peer> cursePotReportLedgers = new HashSet<Peer>();
        private readonly System.Diagnostics.Stopwatch profileClock = new System.Diagnostics.Stopwatch();
        private uint currentEnvelopeBinding;
        private bool IsCoopDown(int slot) { return false; }
        private bool IsEnvironmentDirection(byte direction) { throw new NotSupportedException(); }
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { return false; }
        private bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer peer) { throw new NotSupportedException(); }
        private void HandleCursePotRequest(byte[] packet, Peer peer) { throw new NotSupportedException(); }
        private void HandleRatMazeInput(byte[] packet, Peer peer) { throw new NotSupportedException(); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid participant) { throw new NotSupportedException(); }
        private int crestSlot;
        private void BeginCrestOffering(CrestOfferingTransaction offering, int slot) { crestSlot = slot; }
        private void RejectCrestOffering(CrestOfferingTransaction offering) { throw new NotSupportedException(); }
        private double ProfileSeconds(long ticks) { return 0; }
        private void PerfBusinessApplied(float started, string label) {}
        private void PerfDeferredWork(double elapsed, string label) {}
    }
}
