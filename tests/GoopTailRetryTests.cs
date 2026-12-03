// #851: extracted product methods, not a reimplementation of the repair policy.
// Native install/watchdog, metadata objects, diagnostics and SDK are explicit
// fixture boundaries. Full GoopWire/Protocol/ReliableStream/Transport/TransportPolicy sources
// and the real World wrapping + Mod peer-admission methods are supplied by the runner.
// This does not execute native installation, floor-reset, Steam or remote delivery.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
}
public class GoopDefinition { }
public class DeadlyDeadlyGoopManager { public sealed class GoopPositionData { } }
public struct IntVector2 { }

namespace EtgMultiplayer
{
    internal class ScriptedTransport : ITransport
    {
        internal SendResult Next = SendResult.Sent;
        internal readonly List<byte[]> Attempts = new List<byte[]>();
        internal readonly List<byte[]> Accepted = new List<byte[]>();
        public TransportState State { get { return TransportState.Connected; } }
        public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }
        public ReceiveResult Receive(out ReceivedPacket packet)
        { packet = null; return ReceiveResult.Empty; }
        public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy,
            byte[] buffer, int offset, int count)
        {
            byte[] copy = new byte[count];
            Array.Copy(buffer, offset, copy, 0, count);
            Attempts.Add(copy);
            if (Next == SendResult.Sent || Next == SendResult.BufferConsumed) Accepted.Add(copy);
            return Next;
        }
        public void Close(PeerHandle peer, DisconnectReason reason) { }
        public void Dispose() { }
    }
    internal sealed class SteamSocketsTransport : ScriptedTransport
    {
        internal bool Congested;
        internal bool IsPeerCongested(PeerHandle peer) { return Congested; }
    }

    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope;
        const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;
        bool hosting, sessionStarted = true, localSessionLeftNatively;
        bool IsClient { get { return !hosting && sessionStarted; } }
        uint sessionEpoch = 1;
        Guid wireSessionId = new Guid("c77928e5-531f-4811-8ef8-02a1cc560cc9");
        int myFloor = 3, hostFloorCounter = 3;
        PeerHandle manualPeer = new PeerHandle { id = 1 };
        object currentFloorDescriptor = new object(), clientLoadingFloor;
        static readonly IEqualityComparer<IntVector2> GoopCellComparer = EqualityComparer<IntVector2>.Default;
        bool pendingStartSeen;
        float followLoadTimer = -1f;
        readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        bool goopSnapshotRequired, goopDeferredPrompt;
        // Named phase declarations are a fixture boundary; no native phase transition is simulated.
        const byte GoopBaselinePhaseIdle = 0, GoopBaselinePhaseAwaitingParts = 1,
            GoopBaselinePhaseInstalling = 2, GoopBaselinePhaseCommitting = 3;
        uint clientGoopBaselineId;
        byte clientGoopBaselinePhase;
        long goopBaselineShapeRejects;
        sealed class Peer
        {
            internal bool transportRecoveryPending;
            internal float lastTxAt;
            internal uint datagramsSentTo;
        }
        readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        enum TransportKind { Udp }
        TransportKind activeTransportKind = TransportKind.Udp;
        bool listenFailed;
        ITransport activeTransport;
        readonly ScriptedTransport sdk = new ScriptedTransport();
        long nativeLeaveSendsBlocked, sendAttempts, sendNotConnected, sendInvalidPackets;
        long sendErrors, packetsOutDroppedNoTransport, sendUnknownOpcodes, sendBulkPaused;
        long packetsOut, sendWouldBlock, sendDropped, sendNotAttempted, worldPacketsDroppedNoSession;
        float lastStateBackpressureAt;
        void EnsureWireSession() { }
        uint LocalOriginBinding() { return 9u; }
        void LogBoth(string text) { }
        void ProfileSend(int bytes) { }
        void NotePeerTrace(Peer peer, byte type, byte channel, bool sending) { }
        void TickGoopBaselineWatchdog() { }

        static int checks, failures;
        static void Check(bool value, string name)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        static EtgMultiplayerPlugin Client()
        {
            Time.unscaledTime = 1f;
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.activeTransport = p.sdk;
            p.peers[p.manualPeer] = new Peer();
            p.goopDefinitions.Add(new GoopDefinition());
            return p;
        }
        bool RequestAt(int index, uint expectedCut, byte expectedWant)
        {
            if (index < 0 || index >= sdk.Attempts.Count) return false;
            byte[] wrapped = sdk.Attempts[index];
            WireEnvelope envelope;
            string error;
            if (!EnvelopeCodec.TryRead(wrapped, wrapped.Length, out envelope, out error)) return false;
            if (envelope.Scope != WireProtocol.ScopeFloor || envelope.Floor != myFloor
                || envelope.SessionEpoch != sessionEpoch || envelope.WireSessionId != wireSessionId
                || envelope.OriginBindingId != 9u) return false;
            byte[] inner = new byte[envelope.InnerLength];
            Array.Copy(wrapped, envelope.InnerOffset, inner, 0, inner.Length);
            ushort floor;
            uint cut;
            byte want;
            GoopWireError wireError;
            return GoopWire.TryReadRequest(inner, ProtocolRevision, out floor, out cut, out want, out wireError)
                && floor == myFloor && cut == expectedCut && want == expectedWant;
        }
        void PublishTail()
        {
            // Native installer boundary: its successful completion invokes this real method
            // after the barrier has released (id=0/Idle). Seed real pre-cut repair state.
            goopUnresolvedOpIds.Add(5UL);
            goopUnresolvedAsks[5UL] = 1;
            appliedGoopOpIds.Add(5UL);
            appliedGoopOpOrder.Enqueue(5UL);
            goopSnapshotRequired = true;
            goopBaselineRequested = true;
            PublishGoopBaselineCut(42UL);
        }
        static void ReorderedTail(bool expired)
        {
            EtgMultiplayerPlugin client = Client();
            client.PublishGoopBaselineCut(100UL);
            client.NoteGoopUnresolved(101UL, true);
            client.goopUnresolvedAsks[101UL] = 1;
            client.MarkGoopOpApplied(102UL);
            client.goopNextExpectedOpId = 103UL;
            if (expired) client.SettleGoopOp(101UL);
            client.MarkGoopOpApplied(101UL);
            Check(client.GoopCut() == 102 && client.goopUnresolvedOpIds.Count == 0
                && client.goopUnresolvedAsks.Count == 0, "reordered-tail-hole-and-ask-settled-" + expired);

            client.sdk.Next = SendResult.WouldBlock;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Time.unscaledTime = 1f + attempt * 0.5f;
                client.TickGoopRepair();
                Check(client.RequestAt(attempt, 102u, GoopWire.RequestWantReplay) && client.sdk.Accepted.Count == 0,
                    "reordered-tail-wouldblock-" + expired + "-" + attempt);
            }
            Time.unscaledTime = 2.5f;
            client.sdk.Next = expired ? SendResult.BufferConsumed : SendResult.Sent;
            client.TickGoopRepair();
            Check(client.RequestAt(3, 102u, GoopWire.RequestWantReplay) && client.sdk.Accepted.Count == 1,
                "reordered-tail-replay-accepted-" + expired);
            Time.unscaledTime = 3f;
            client.TickGoopRepair();
            Check(client.sdk.Attempts.Count == 4, "reordered-tail-no-retry-after-acceptance-" + expired);
        }
        public static int Main()
        {
            ReorderedTail(false);
            ReorderedTail(true);
            foreach (bool trackedHoles in new[] { true, false })
            {
                EtgMultiplayerPlugin required = Client();
                required.goopSnapshotRequired = true;
                required.RequestGoopBaseline("gap-capacity");
                if (trackedHoles) required.NoteGoopUnresolved(5UL, true);
                float lastRequestAt = -1000f;
                bool throttled = true;
                bool continued = false;
                for (int tick = 0; tick < 40; tick++)
                {
                    Time.unscaledTime = 1f + tick * 0.5f;
                    int before = required.sdk.Attempts.Count;
                    required.TickGoopRepair();
                    if (required.sdk.Attempts.Count == before) continue;
                    throttled &= Time.unscaledTime - lastRequestAt >= GoopBaselineRepeatSeconds;
                    lastRequestAt = Time.unscaledTime;
                    continued |= Time.unscaledTime >= 15f;
                    Check(required.RequestAt(before, trackedHoles ? 4u : 0u, GoopWire.RequestWantBaseline),
                        "required-snapshot-request-keeps-cut-and-want-" + trackedHoles + "-" + tick);
                }
                Check(continued && required.goopSnapshotRequired && required.goopBaselineRequested,
                    "required-snapshot-retries-after-wait-cap-" + trackedHoles);
                Check(throttled, "required-snapshot-keeps-rate-limit-" + trackedHoles);
                int beforeInstall = required.sdk.Attempts.Count;
                required.clientGoopBaselineId = 42;
                required.clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
                for (int tick = 0; tick < 20; tick++)
                {
                    Time.unscaledTime = 22f + tick * 0.5f;
                    required.TickGoopRepair();
                }
                Check(required.sdk.Attempts.Count == beforeInstall,
                    "required-snapshot-install-suppresses-retries-" + trackedHoles);
                required.clientGoopBaselineId = 0;
                required.clientGoopBaselinePhase = GoopBaselinePhaseIdle;
                required.PublishGoopBaselineCut(42UL);
                Time.unscaledTime = 33f;
                required.TickGoopRepair();
                Check(required.RequestAt(beforeInstall, 42u, GoopWire.RequestWantReplay)
                    && !required.goopSnapshotRequired && !required.goopRepairPending,
                    "required-snapshot-installed-releases-tail-" + trackedHoles);
                Time.unscaledTime = 35f;
                required.TickGoopRepair();
                Check(required.sdk.Attempts.Count == beforeInstall + 1,
                    "required-snapshot-installed-stops-retries-" + trackedHoles);
            }
            EtgMultiplayerPlugin p = Client();
            p.TickGoopRequest(); // Ready, same floor already requested; no later floor wake-up.
            Check(p.goopRequestedFloor == 3 && p.sdk.Attempts.Count == 1, "floor-initial-request");
            p.PublishTail();
            Check(p.appliedGoopOpPrefix == 42UL && p.goopCutApplied == 42UL
                && p.goopNextExpectedOpId == 43UL && p.GoopCut() == 42u
                && p.appliedGoopOpIds.Count == 0 && p.appliedGoopOpOrder.Count == 0
                && p.goopUnresolvedOpIds.Count == 0 && p.goopUnresolvedAsks.Count == 0
                && !p.goopSnapshotRequired && !p.goopBaselineRequested
                && p.goopRepairPending && p.goopRepairReason == "baseline-tail",
                "publish-real-cut-clears-holes-and-requests-tail");
            p.sdk.Next = SendResult.WouldBlock;
            p.TickGoopRepair();
            Check(p.goopRepairPending && p.goopRepairReason == "baseline-tail"
                && p.goopRepairNextAt == 1.5f && p.goopReplayRequests == 1
                && p.sdk.Accepted.Count == 1 && p.sendWouldBlock == 1,
                "tail-wouldblock-preserves-pending-and-reason");
            Check(p.RequestAt(1, 42u, GoopWire.RequestWantReplay), "tail-real-enveloped-request-cut");
            Time.unscaledTime = 1.499f;
            p.TickGoopRequest();
            p.TickGoopRepair();
            Check(p.sdk.Attempts.Count == 2 && p.goopReplayRequests == 1, "tail-before-half-second-no-attempt");
            Time.unscaledTime = 1.5f;
            p.sdk.Next = SendResult.Sent;
            p.TickGoopRepair();
            Check(p.sdk.Attempts.Count == 3 && p.sdk.Accepted.Count == 2 && p.packetsOut == 2
                && p.RequestAt(2, 42u, GoopWire.RequestWantReplay)
                && !p.goopRepairPending && p.goopRepairReason == "" && p.goopReplayRequests == 2,
                "tail-retry-sent-at-half-second-consumes-pending");
            Time.unscaledTime = 2f;
            p.TickGoopRequest();
            p.TickGoopRepair();
            Check(p.sdk.Attempts.Count == 3, "tail-silent-after-accepted-with-no-other-wakeup");

            p = Client(); p.PublishTail(); p.sdk.Next = SendResult.BufferConsumed;
            p.TickGoopRepair();
            Check(!p.goopRepairPending && p.goopRepairReason == "" && p.packetsOut == 1
                && p.sdk.Accepted.Count == 1, "tail-bufferconsumed-consumes-pending");
            SendResult[] refused = { SendResult.NotConnected, SendResult.InvalidPacket,
                SendResult.Dropped, SendResult.Failed };
            foreach (SendResult result in refused)
            {
                p = Client(); p.PublishTail(); p.sdk.Next = result; p.TickGoopRepair();
                Check(p.goopRepairPending && p.goopRepairReason == "baseline-tail"
                    && p.goopRepairNextAt == 1.5f && p.goopReplayRequests == 1
                    && p.sdk.Accepted.Count == 0, "tail-refused-single-edge-" + result);
            }
            p = Client(); p.PublishTail(); p.peers[p.manualPeer].transportRecoveryPending = true;
            p.TickGoopRepair();
            Check(p.goopRepairPending && p.sdk.Attempts.Count == 0 && p.sendNotConnected == 1,
                "tail-real-peer-admission-preserves-pending");
            p = Client(); p.PublishTail(); p.wireSessionId = Guid.Empty; p.TickGoopRepair();
            Check(p.goopRepairPending && p.sdk.Attempts.Count == 0 && p.worldPacketsDroppedNoSession == 1,
                "tail-real-world-admission-preserves-pending");

            p = Client(); p.NoteGoopUnresolved(5UL, true); p.TickGoopRepair();
            Time.unscaledTime = 1.499f; p.TickGoopRepair();
            Check(p.sdk.Attempts.Count == 1 && p.goopUnresolvedAsks[5UL] == 1,
                "existing-holes-half-second-cadence");
            Time.unscaledTime = 1.5f; p.TickGoopRepair();
            Check(p.sdk.Attempts.Count == 2 && p.goopUnresolvedAsks[5UL] == GoopRepairAskPerIdCap
                && p.goopRepairAskMax == GoopRepairAskPerIdCap && p.goopReplayRequests == 2,
                "existing-holes-ask-budget-and-statistics-unchanged");
            p = Client(); p.PublishTail(); p.NoteGoopDefinitionNeed(); p.sdk.Next = SendResult.WouldBlock;
            p.TickGoopRepair();
            Check(p.RequestAt(0, 42u, (byte)(GoopWire.RequestWantReplay | GoopWire.RequestWantDefinitions))
                && !p.goopDefinitionTableNeed && p.goopDefinitionAsks == 1,
                "existing-definition-want-consumed-on-attempt-even-refused");
            Time.unscaledTime = 1.5f; p.sdk.Next = SendResult.Sent; p.TickGoopRepair();
            Check(p.RequestAt(1, 42u, GoopWire.RequestWantReplay) && p.goopDefinitionAsks == 1,
                "existing-definition-want-not-rearmed-by-tail-retry");

            p = Client(); p.NoteGoopUnresolved(7UL, true); p.RequestGoopBaseline("fixture");
            p.clientGoopBaselineId = 42; p.clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
            p.TickGoopRepair();
            Time.unscaledTime = 1.5f; p.clientGoopBaselinePhase = GoopBaselinePhaseCommitting;
            p.TickGoopRepair();
            Check(p.sdk.Attempts.Count == 0 && p.goopRepairBaselineAckWhileBusy == 2,
                "existing-busy-installing-committing-suppression");
            Time.unscaledTime = 3.1f; p.clientGoopBaselinePhase = GoopBaselinePhaseAwaitingParts;
            p.TickGoopRepair();
            Check(p.sdk.Attempts.Count == 1 && p.RequestAt(0, 6u, GoopWire.RequestWantBaseline),
                "existing-busy-awaitingparts-baseline-only");

            p = Client(); p.currentFloorDescriptor = null; p.TickGoopRequest();
            Check(p.sdk.Attempts.Count == 0 && p.goopRequestedFloor == -1, "request-real-metadata-readiness-gate");
            p.currentFloorDescriptor = new object(); p.clientLoadingFloor = new object(); p.TickGoopRequest();
            Check(p.sdk.Attempts.Count == 0, "request-real-loading-metadata-gate");
            Console.WriteLine("GOOP_TAIL_RETRY checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false sdkBoundary=true catalogBoundary=false floorResetNotRun=true");
            return failures == 0 ? 0 : 1;
        }
    }
}
