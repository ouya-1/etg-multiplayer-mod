using System;
using System.Collections.Generic;

namespace UnityEngine { public static class Time { public static float unscaledTime; } }
namespace BepInEx.Configuration { public sealed class ConfigEntry<T> { public T Value; } }

namespace EtgMultiplayer
{
    // Connection admission, transport and queue implementations are explicit boundaries.
    // DiscardConnectionWork, scheduler, packet builder and wire definitions are product code.
    public partial class EtgMultiplayerPlugin
    {
        private struct PeerHandle { public int id; }
        private enum SendResult { Sent, BufferConsumed, WouldBlock }
        private sealed class SteamSocketsTransport
        {
            public bool IsPeerCongested(PeerHandle peer) { return false; }
        }
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot, loadedFloor, layoutFloor, layoutJudgedFloor, environmentInFlight;
            public uint layoutHash, originBinding;
            public float lastRx;
            public bool transportRecoveryPending;
            public Guid participantId = Guid.NewGuid(), processId = Guid.NewGuid(), incarnationId = Guid.NewGuid();
            public readonly List<int> blankLedger = new List<int>(), environmentLedger = new List<int>();
            public GenAuthoritySendState genAuthoritySend;
        }
        private sealed class Baselines
        {
            public readonly List<PeerHandle> abandoned = new List<PeerHandle>();
            public void AbandonPeer(PeerHandle peer) { abandoned.Add(peer); }
        }
        private sealed class Streams
        {
            public int calls, floor;
            public byte domain;
            public Guid wire, origin;
            public void DropWhere(Guid session, Guid owner, int targetFloor, byte targetDomain)
            { calls++; wire = session; origin = owner; floor = targetFloor; domain = targetDomain; }
        }
        private sealed class SentPacket { public PeerHandle peer; public byte[] bytes; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly HashSet<PeerHandle> pendingTransportRecovery = new HashSet<PeerHandle>();
        private readonly List<string> discarded = new List<string>();
        private readonly List<SentPacket> sent = new List<SentPacket>();
        private Baselines baselineTransfers = new Baselines();
        private readonly Streams blankStreams = new Streams();
        private bool IsClient, hosting = true, sessionStarted = true;
        private int hostGenAuthorityFloor = 1, hostFloorCounter = 1, hostGenAuthorityCursor;
        private uint hostGenAuthorityEpoch = 9, sessionEpoch = 9;
        private byte[] hostGenAuthorityBytes = new byte[35168], hostGenAuthorityDigest = new byte[32];
        private float hostGenAuthorityNextSend;
        private object activeTransport;
        private BepInEx.Configuration.ConfigEntry<bool> cfgBoundedGenAuthority =
            new BepInEx.Configuration.ConfigEntry<bool> { Value = true };
        private Guid wireSessionId = Guid.NewGuid();
        private SendResult nextResult = SendResult.Sent;
        private void DiscardHostHitQueue(Peer peer) { discarded.Add("hits:" + peer.assignedSlot); }
        private void DiscardHostEnvironmentQueue(Peer peer) { discarded.Add("environment:" + peer.assignedSlot); }
        private void DiscardHostBlankQueue(Peer peer) { discarded.Add("blanks:" + peer.assignedSlot); }
        private void ForgetDeathAckForSlot(int slot) { discarded.Add("death:" + slot); }
        private void ReleasePeerOrigin(Peer peer)
        { discarded.Add("origin:" + peer.assignedSlot); peer.originBinding = 0; peer.incarnationId = Guid.Empty; }
        private void ReleasePeerPoseNamespace(Peer peer) { discarded.Add("pose:" + peer.assignedSlot); }
        private SendResult TrySendWorldPacketToPeer(byte[] bytes, PeerHandle target)
        {
            if (nextResult != SendResult.WouldBlock) sent.Add(new SentPacket { peer = target, bytes = bytes });
            return nextResult;
        }
        private bool BroadcastWorldPacket(byte[] bytes)
        {
            foreach (PeerHandle peer in peers.Keys) TrySendWorldPacketToPeer(bytes, peer);
            return true;
        }
        private Peer Add(int slot)
        {
            Peer peer = new Peer { handle = new PeerHandle { id = slot }, assignedSlot = slot,
                loadedFloor = 1, layoutFloor = 1, layoutHash = 123, layoutJudgedFloor = 1,
                environmentInFlight = 2, originBinding = (uint)(slot + 10), transportRecoveryPending = true };
            peer.genAuthoritySend = new GenAuthoritySendState { snapshot = hostGenAuthorityBytes,
                incarnation = peer.incarnationId, cursor = 2200, retryAt = 99f };
            peer.blankLedger.Add(1); peer.environmentLedger.Add(2);
            peers.Add(peer.handle, peer); pendingTransportRecovery.Add(peer.handle);
            return peer;
        }
        private void Reattach(Peer peer, bool newProcess)
        {
            PeerHandle old = peer.handle;
            DiscardConnectionWork(peer);
            peers.Remove(old);
            peer.handle = new PeerHandle { id = old.id + 10 };
            peer.lastRx = 0f;
            peer.originBinding = 42;
            peer.incarnationId = Guid.NewGuid();
            if (newProcess) peer.processId = Guid.NewGuid();
            peers.Add(peer.handle, peer);
        }
        private void Tick(float now) { UnityEngine.Time.unscaledTime = now; TickGenAuthorityBroadcast(); }
        private static int checks, failures;
        private static void Check(bool pass, string name)
        {
            checks++;
            Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
            if (!pass) failures++;
        }
        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.DiscardConnectionWork(null);
            Check(p.discarded.Count == 0 && p.baselineTransfers.abandoned.Count == 0, "discard-null");
            Peer a = p.Add(1), b = p.Add(2);
            Guid participant = a.participantId, process = a.processId, wire = p.wireSessionId;
            uint binding = a.originBinding;
            byte[] snapshot = p.hostGenAuthorityBytes, digest = p.hostGenAuthorityDigest;
            GenAuthoritySendState otherState = b.genAuthoritySend;
            PeerHandle oldHandle = a.handle;
            p.DiscardConnectionWork(a);
            Check(a.loadedFloor == 0, "clear-loaded-floor");
            Check(a.layoutFloor == 0, "clear-layout-floor");
            Check(a.layoutHash == 0, "clear-layout-hash");
            Check(a.layoutJudgedFloor == 0, "clear-layout-judgement");
            Check(a.genAuthoritySend == null, "clear-generation-cursor");
            Check(!a.transportRecoveryPending && !p.pendingTransportRecovery.Contains(oldHandle), "clear-transport-pending");
            Check(a.originBinding == 0 && a.incarnationId == Guid.Empty, "retire-origin");
            Check(a.blankLedger.Count == 0, "clear-blank-ledger");
            Check(a.environmentLedger.Count == 0, "clear-environment-ledger");
            Check(a.environmentInFlight == 0, "clear-environment-inflight");
            Check(p.blankStreams.calls == 1 && p.blankStreams.wire == wire &&
                p.blankStreams.origin == WireProtocol.OriginKey(binding) && p.blankStreams.floor == 0 &&
                p.blankStreams.domain == TransactionDomains.Blank, "retire-exact-transaction-namespace");
            Check(p.discarded.Contains("death:1") && p.discarded.Contains("pose:1"), "retire-death-and-pose");
            Check(p.baselineTransfers.abandoned.Count == 1 && p.baselineTransfers.abandoned[0].id == 1,
                "abandon-exact-baseline");
            Check(p.discarded.Contains("hits:1") && p.discarded.Contains("environment:1") &&
                p.discarded.Contains("blanks:1"), "discard-existing-queues");
            Check(a.participantId == participant && a.processId == process && a.assignedSlot == 1 &&
                a.handle.id == oldHandle.id, "retain-participant-process-seat");
            Check(p.wireSessionId == wire && p.sessionEpoch == 9 && p.hostFloorCounter == 1 &&
                object.ReferenceEquals(snapshot, p.hostGenAuthorityBytes) &&
                object.ReferenceEquals(digest, p.hostGenAuthorityDigest), "retain-authoritative-world");
            Check(b.loadedFloor == 1 && b.layoutFloor == 1 && b.layoutHash == 123 && b.layoutJudgedFloor == 1 &&
                object.ReferenceEquals(otherState, b.genAuthoritySend) && b.originBinding == 12 &&
                b.blankLedger.Count == 1 && p.pendingTransportRecovery.Contains(b.handle),
                "other-peer-untouched");
            p.DiscardConnectionWork(a);
            Check(a.layoutFloor == 0 && a.layoutHash == 0 && a.genAuthoritySend == null &&
                p.blankStreams.calls == 1, "discard-idempotent");
            p.baselineTransfers = null; p.DiscardConnectionWork(a);
            Check(p.discarded.Count == 18, "optional-baseline");
            Check(p.blankStreams.calls == 1, "unbound-origin-no-stream-drop");

            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.hosting = false; p.IsClient = true;
            p.DiscardConnectionWork(a);
            Check(p.discarded.Contains("hits:1"), "client-discards-hit-queue");
            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.hosting = false;
            p.DiscardConnectionWork(a);
            Check(!p.discarded.Contains("hits:1") && p.discarded.Contains("environment:1"),
                "offline-retains-existing-hit-policy");
            foreach (bool freshProcess in new[] { false, true })
            {
                p = new EtgMultiplayerPlugin(); a = p.Add(1); process = a.processId; participant = a.participantId;
                p.Reattach(a, freshProcess); p.Tick(0f);
                Check(p.sent.Count == 24 && p.sent[0].peer.id == 11 &&
                    BitConverter.ToInt32(p.sent[0].bytes, 20) == 0 &&
                    a.participantId == participant && (a.processId != process) == freshProcess,
                    freshProcess ? "new-process-reattach-resends" : "same-process-reattach-resends");
            }
            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.cfgBoundedGenAuthority.Value = false;
            p.Reattach(a, true); p.Tick(0f);
            Check(p.sent.Count == 24 && BitConverter.ToInt32(p.sent[0].bytes, 20) == 0,
                "legacy-reattach-resends");

            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.Tick(0f);
            Check(p.sent.Count == 0, "current-receipt-suppresses-send");
            p.Reattach(a, true); p.Tick(.11f);
            Check(p.sent.Count == 24 && BitConverter.ToUInt32(p.sent[0].bytes, 0) == Magic &&
                p.sent[0].bytes[4] == MsgGenAuthority && p.sent[0].bytes[7] == ProtocolRevision &&
                BitConverter.ToInt32(p.sent[0].bytes, 8) == 1 &&
                BitConverter.ToUInt32(p.sent[0].bytes, 12) == 9, "resend-current-wire-packet");
            Check(p.sent.Count == 24 && a.genAuthoritySend != null && a.genAuthoritySend.cursor == 26400,
                "resend-budget-bounded");
            p.Tick(.22f);
            Check(p.sent.Count == 32 && a.genAuthoritySend.cursor == 0, "resend-tail-without-wrap-burst");
            p.Tick(.5f);
            Check(p.sent.Count == 32, "resend-repair-cooldown");
            p.Tick(1.23f);
            Check(p.sent.Count == 56 && BitConverter.ToInt32(p.sent[32].bytes, 20) == 0,
                "resend-repairs-packet-loss");
            a.layoutFloor = 1; a.layoutHash = 456; p.Tick(1.4f);
            Check(p.sent.Count == 56, "new-current-receipt-stops-resend");
            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.Reattach(a, true);
            p.nextResult = SendResult.WouldBlock; p.Tick(0f);
            Check(p.sent.Count == 0 && a.genAuthoritySend != null && a.genAuthoritySend.cursor == 0,
                "send-failure-retains-zero-cursor");
            p.nextResult = SendResult.BufferConsumed; p.Tick(.11f);
            Check(p.sent.Count == 24 && a.genAuthoritySend.cursor == 26400, "transport-acceptance-advances-cursor");
            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.Reattach(a, true); a.lastRx = PeerTimeout; p.Tick(0);
            Check(p.sent.Count == 0, "expired-connection-cannot-send");
            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.Reattach(a, true); p.hostGenAuthorityEpoch++; p.Tick(0);
            Check(p.sent.Count == 0, "old-epoch-cannot-send");
            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.Reattach(a, true); p.hostGenAuthorityFloor++; p.Tick(0);
            Check(p.sent.Count == 0, "old-floor-cannot-send");
            p = new EtgMultiplayerPlugin(); a = p.Add(1); p.Reattach(a, true); p.sessionStarted = false; p.Tick(0);
            Check(p.sent.Count == 0, "inactive-session-cannot-send");
            p.sessionStarted = true; p.hosting = false; p.Tick(.11f);
            Check(p.sent.Count == 0, "nonhost-cannot-send");
            p.hosting = true; p.IsClient = true; p.Tick(.22f);
            Check(p.sent.Count == 0, "client-cannot-send");
            Console.WriteLine("RECOVERY-LAYOUT checks=" + checks + " failures=" + failures +
                " native=0 admission=fixture transport=fixture cleanup=product scheduler=product");
            return failures == 0 ? 0 : 1;
        }
    }
}
