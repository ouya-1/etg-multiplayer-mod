using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // The existing recovery fixtures supply the native floor/player/replica inputs and capture ACKs.
        // Only generated datagrams cross the transport boundary. No socket or income file is opened.
        private sealed class Peer { internal int assignedSlot = 1; internal PeerHandle handle = new PeerHandle { id = 1 }; internal Guid incarnationId = Guid.NewGuid(); }
        private readonly Peer peer = new Peer();
        private readonly PeerHandle manualPeer = new PeerHandle { id = 1 };
        private readonly List<byte[]> sent = new List<byte[]>();
        private Peer FindPeerBySlot(int slot) { return slot == peer.assignedSlot ? peer : null; }
        private SendResult TrySendTo(byte[] packet, PeerHandle destination) { sent.Add(packet); return SendResult.Sent; }
        private void EnsureWireSession() { }
        private uint LocalOriginBinding() { return localOriginBinding; }
        // This arrival schedule only supplies the stock copper prefab; external mapping is tested separately.
        private CurrencyPickup CoinPickupFromWire(ushort id) { return id == 68 ? PickupObjectDatabase.GetById(68) as CurrencyPickup : null; }
        private bool TryRolloverHostCoins() { return false; } // far below the terminal revision limit
        private void RequestIncomePersist() { }
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        private static class Mathf { public static int Clamp(int v, int lo, int hi) { return Math.Min(Math.Max(lo, v), hi); } }
        private long incomeProtocolErrors, incomeStaleBranchRejects, incomeCoveredDuplicates, incomeAppliedCommits,
            coinTerminalCapacityHolds, liveBaselineCoins, liveBaselineInstalls, metaReplicasMade, coinSourceMisses;
        private static string groundLootTracePath;
        private static long groundLootTraceLines;

        // Diagnostics and unrelated handlers referenced by the real HandleWorldEnvelope.
        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope, MsgPlayerState = 1, MsgEnemyDeath = 0x1A, MsgEnemyRemove = 0x11,
            MsgPlayerViewport = 0x7B, MsgGoopChunk = 0x4E, MsgGoopOps = 0x48, MsgGoopBaselineBegin = 0x4D, MsgGoopBaselineEnd = 0x4F;
        private enum FloorPacketTraceGate { Dispatch, PoseRoute, Epoch, Wire, Floor, Source }
        private int envelopeRejects, envelopeSessionRejects, envelopeFloorRejects, wireSessionRejects, envSrcMismatch, envSrcMismatchChunk,
            envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver, envDeathEpochRejectsEver, envRemoveEpochRejectsEver,
            envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver, envChunkFloorRejectsEver, envBeginFloorRejectsEver,
            envEndFloorRejectsEver, envSessionGoopOpRejects, envFloorGoopOpRejects, envFloorRejectsChunk, envChunkToDispatch;
        private uint currentEnvelopeBinding;
        private static void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        private static void ProfileInvalidPacket(byte type) { }
        private static void ViewportGateRejected(string gate, string reason) { }
        private void ApplyEnvelopedRemotePose(byte[] packet, PeerHandle source, WireEnvelope envelope) { throw new NotSupportedException(); }
        private void HandleClientWorldPacket(byte[] packet, PeerHandle source) { throw new NotSupportedException(); }

        private float sendTick;
        private byte[][] SendSnapshot()
        {
            sent.Clear(); QueueCoinBaseline(peer);
            for (int tick = 0; tick < 3; tick++) TickCoinBaselineTransfers(++sendTick); // both fixture snapshots fit in two ticks
            return sent.ToArray();
        }
        private void Deliver(byte[] packet) { HandleWorldEnvelope(packet, manualPeer); }
        private static void FloorArrival(bool whileAssembling)
        {
            EtgMultiplayerPlugin host = CoinClient(); host.hosting = true; host.incomeLedger.Reset(host.IncomeBranch());
            EtgMultiplayerPlugin client = CoinClient(); client.wireSessionId = host.wireSessionId;
            client.Deliver(host.SendSnapshot()[0]); client.TickRecoveryBarrier();
            Check(client.recoveryReadiness.AllowGameplayRequest() && client.recoveryReadiness.Current.Floor == 1,
                "floor one starts with an installed wallet");
            byte[][] old = host.SendSnapshot(); // an already requested floor-one pass, held in flight
            host.hostFloorCounter = 2; client.myFloor = 2; client.TickRecoveryBarrier();
            Check(!client.recoveryReadiness.AllowGameplayRequest(), "new floor requires its own baseline");
            byte[] raw = new byte[old[0].Length - WorldEnvelopeSize], unused;
            Array.Copy(old[0], WorldEnvelopeSize, raw, 0, raw.Length);
            Check(new CoinBaselineWire.Receiver().Accept(raw, host.wireSessionId, host.sessionEpoch, 2, out unused)
                == CoinBaselineWire.Result.Rejected, "old first part cannot bind a fresh receiver");
            // Enough current live coins for a two-part snapshot; keep the first replica for the grant below.
            for (uint id = 1; id <= 30; id++) {
                host.coinTerminals.MarkGrounded(id, id);
                host.worldCoins.Add(id, new WorldCoin { coinId = id, floor = 2, phase = CoinPhaseGrounded,
                    amount = 5, pickupObjectId = 68, revision = id, sourceEventId = id });
            }
            byte[][] current = host.SendSnapshot();
            Check(old.Length == 1 && current.Length == 2, "host queued and sent both whole snapshots");
            client.Deliver(current[0]);
            Check(!client.incomeBaselineInstalled && !client.liveCoinsInstalled && client.lastAckState == AckNeedBaseline,
                "first current part waits for completion");
            if (!whileAssembling) {
                client.Deliver(current[1]); client.TickRecoveryBarrier();
                Check(client.recoveryReadiness.AllowGameplayRequest() && client.worldCoins.Count == 30, "new floor installed before late arrival");
            }
            Time.unscaledTime += CoinBaselineRequestSeconds + 1f; // a spurious repair is observable, not rate limited
            int acks = client.acknowledgements;
            client.Deliver(old[0]);
            Check(client.acknowledgements == acks, whileAssembling ? "assembly: no stale repair ACK" : "ready: no stale repair ACK");
            if (whileAssembling) {
                Check(!client.incomeBaselineInstalled && !client.liveCoinsInstalled && client.worldCoins.Count == 0,
                    "assembly: old snapshot cannot install a prefix");
                client.Deliver(current[1]); client.TickRecoveryBarrier();
            }
            Check(client.incomeBaselineInstalled && client.liveCoinsInstalled && client.recoveryReadiness.AllowGameplayRequest()
                && client.worldCoins.Count == 30 && client.IncomeApplicationReady(), "current floor authorizes gameplay and income");
            IncomeCommit grant;
            uint hash = CommitContentHash(host.IncomeBranch(), 1, 5, 1, 1, 0);
            host.incomeLedger.TryCommit(5, 1, 1, new CoinOrigin(1, 0), hash, out grant);
            host.coinTerminals.MarkTerminal(1, CoinTerminalState.Collected, grant.CommitSeq);
            grant.TerminalRevision = host.coinTerminals.RevisionOf(1);
            // A coin grant from a retired wire/epoch must be rejected by the actual envelope gate, not by dedup.
            byte[] payment = host.BuildCoinGrant(grant, 5);
            int acksBeforeForeign = client.acknowledgements;
            client.Deliver(EnvelopeCodec.Write(payment, WireProtocol.ScopeRun, 0, host.sessionEpoch, Guid.NewGuid(), host.LocalOriginBinding()));
            client.Deliver(EnvelopeCodec.Write(payment, WireProtocol.ScopeRun, 0, host.sessionEpoch - 1, host.wireSessionId, host.LocalOriginBinding()));
            Check(client.wireSessionRejects == 1 && client.envelopeSessionRejects == 1 && client.wallet.InMemoryAppliedCommit == 0
                && client.acknowledgements == acksBeforeForeign, "foreign wire and epoch rejected before dispatch");
            client.Deliver(host.WrapRunPacket(payment));
            Check(client.wallet.InMemoryAppliedCommit == 1 && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 88
                && client.coinTerminals.IsTerminal(1), "current grant dispatched, terminal installed and wallet credited");
            if (whileAssembling) return;

            // Shape-valid current data with a damaged payload still revokes both domains and requests a replacement.
            host.worldCoins.Remove(1); // the collected coin; the other 29 remain grounded
            byte[][] damaged = host.SendSnapshot();
            damaged[damaged.Length - 1][damaged[damaged.Length - 1].Length - 1] ^= 1;
            client.Deliver(damaged[0]); Time.unscaledTime += CoinBaselineRequestSeconds + 1f;
            acks = client.acknowledgements; client.Deliver(damaged[1]);
            Check(!client.incomeBaselineInstalled && !client.liveCoinsInstalled && !client.recoveryReadiness.AllowGameplayRequest()
                && client.acknowledgements == acks + 1 && client.lastAckState == AckNeedBaseline,
                "corrupt current snapshot requests repair and keeps wallet closed");
            foreach (byte[] part in host.SendSnapshot()) client.Deliver(part);
            client.TickRecoveryBarrier();
            Check(client.recoveryReadiness.AllowGameplayRequest() && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 88,
                "fresh current snapshot repairs without a second credit");
            byte[][] conflicting = host.SendSnapshot();
            client.Deliver(conflicting[0]);
            byte[] duplicate = (byte[])conflicting[0].Clone();
            duplicate[duplicate.Length - 1] ^= 1;
            Time.unscaledTime += CoinBaselineRequestSeconds + 1f;
            acks = client.acknowledgements; client.Deliver(duplicate);
            client.Deliver(conflicting[1]); client.TickRecoveryBarrier();
            Check(!client.liveCoinsInstalled && !client.incomeBaselineInstalled && !client.recoveryReadiness.AllowGameplayRequest()
                && client.acknowledgements == acks + 1 && client.lastAckState == AckNeedBaseline,
                "conflicting current part requests repair; same sequence cannot install");
            foreach (byte[] part in host.SendSnapshot()) client.Deliver(part);
            client.TickRecoveryBarrier();
            Check(client.recoveryReadiness.AllowGameplayRequest() && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 88,
                "fresh sequence repairs a current conflict without a second credit");
            host.hostFloorCounter = 3; byte[] future = host.SendSnapshot()[0];
            Time.unscaledTime += CoinBaselineRequestSeconds + 1f;
            acks = client.acknowledgements; client.Deliver(future);
            Check(!client.liveCoinsInstalled && !client.incomeBaselineInstalled && !client.recoveryReadiness.AllowGameplayRequest()
                && client.acknowledgements == acks + 1 && client.lastAckState == AckNeedBaseline, "future floor still requests repair");
        }
        public static int RunCoinFloorArrival()
        {
            FloorArrival(false); FloorArrival(true);
            Console.WriteLine("COIN_FLOOR_ARRIVAL checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
