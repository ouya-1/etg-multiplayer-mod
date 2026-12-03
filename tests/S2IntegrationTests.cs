using System;
using System.Collections.Generic;
using System.Diagnostics;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer
{
    internal static partial class Time { internal static float realtimeSinceStartup; }

    // Product methods are extracted by test_s2_integration.ps1. Game objects,
    // UI and non-transport ledgers are stubs; tracker, governor, wire wrapping
    // codec, send boundary, recovery dispatch and Sockets adapter are real.
    public partial class EtgMultiplayerPlugin
    {
        private bool hosting = true, IsClient, sessionStarted = true, hasRosterRevision;
        private int myFloor = 1, mySlot, rosterRevision, lobbyEpoch, lobbyRevision, goopBaselineNextStream;
        private bool lobbyReturning, broadcastSkipLogged;
        private byte lobbyFoyerMask, lobbyHoldMask;
        private float sinceLastRx, goopBaselineLastAt, goopBaselineServedAt;
        private string linkError;
        private enum LinkState { Connecting }
        private LinkState link;
        private long untoleratedDrops, untoleratedDropEscalations, broadcastPeerSends, broadcastPeerSkips;
        private long goopBaselineOutboxBytes, goopBaselineOutboxDeferred, goopBaselineFloorBarrier;
        private long goopBaselinePartsSent, goopBaselineTransfersSuspended, goopBaselineOutboxDropped;
        private long goopBaselineOutboxDrains, goopBaselineOutboxPeak, goopBaselineTransfersRefused;
        private long worldPacketsDroppedNoSession;
        private BaselineTransferTracker baselineTransfers;
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly List<byte[]> goopBaselineLastDatagrams = new List<byte[]>();
        private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Peer, int> hitHistories = new Dictionary<Peer, int>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, float> lobbyHolds = new Dictionary<int, float>();
        private readonly List<int> pendingEnemyHits = new List<int>();
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason)
        {
            if (activeTransport != null) activeTransport.Close(handle, DisconnectReason.Timeout);
        }
        private readonly Guid wireSessionId = Guid.NewGuid();
        private bool TransportReady { get { return activeTransport != null; } }
        private PeerHandle manualPeer;
        private bool HasManualPeer;
        private Guid admissionAttemptId;
        internal enum TransportKind { None = 0, Udp = 1, Steam = 2 }
        private TransportKind activeTransportKind = TransportKind.None;
        private UdpTransport udpTransport;
        // Compile boundary only; S2's recovery scenario selects Steam explicitly.
        // No fake UDP id allocation: the dedicated #806 suite owns that evidence.
        private sealed class UdpTransport
        {
            internal PeerHandle HandleFor(System.Net.IPEndPoint endpoint)
            {
                throw new NotSupportedException("UDP handle allocation is not covered by this legacy fixture");
            }
        }
        private readonly SteamLobbySession steamLobby = new SteamLobbySession(true);
        private sealed class StreamsStub { internal void DropWhere(Guid session, object origin, int floor, byte domain) { } }
        private readonly StreamsStub blankStreams = new StreamsStub();

        internal sealed partial class Peer
        {
            internal PeerHandle handle;
            internal Guid participantId;
            internal uint untoleratedDrops, originBinding;
            internal float lastRx;
            internal int environmentInFlight;
            internal readonly List<int> blankLedger = new List<int>();
            internal readonly List<int> environmentLedger = new List<int>();
            // K2: the extracted session-teardown body writes these product fields
            // (src/EtgMultiplayerSession.cs:782 clears connection.layoutJudgedFloor,
            // src/EtgMultiplayerMod.cs:270 declares it as `public int`), so the S2
            // partial declares them with the product's real types:
            //   loadedFloor / layoutFloor / layoutJudgedFloor -> int
            //   layoutHash -> uint (compared against 0u in the product)
            //   genAuthoritySend -> EtgMultiplayerPlugin.GenAuthoritySendState
            internal int loadedFloor;
            internal int layoutFloor;
            internal uint layoutHash;
            internal int layoutJudgedFloor;
            internal GenAuthoritySendState genAuthoritySend;
        }

        // Fixture-side mirror of the product's private nested send-state class
        // (src/EtgMultiplayerGenerationAuthority.cs:124-130 declares snapshot /
        // incarnation / cursor / retryAt).  The S2 extracted body only assigns
        // `connection.genAuthoritySend = null`, so this mirror keeps the product
        // contract and its field set visible instead of hiding it behind an empty
        // stub.
        internal sealed class GenAuthoritySendState
        {
            internal byte[] snapshot;
            internal Guid incarnation;
            internal int cursor;
            internal float retryAt;
        }

        private void ResetLobbyReadiness() { }
        private void ClearGhosts() { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void DumpLinkLedger(Peer peer, string reason) { }
        private void DropDeferredPacketsFrom(PeerHandle peer) { }
        private void DiscardHostHitQueue(Peer peer) { }
        private void DiscardHostEnvironmentQueue(Peer peer) { }
        private void DiscardHostBlankQueue(Peer peer) { }
        private void ForgetDeathAckForSlot(int slot) { }
        private void ReleasePeerOrigin(Peer peer) { }
        private void ReleasePeerPoseNamespace(Peer peer) { }
        // K2 boundary: the extracted session teardown calls the product's private
        // ClearPlayerShotState (src/EtgMultiplayerPlayerShots.cs:871; also called
        // from src/EtgMultiplayerProjectiles.cs:1294 and
        // src/EtgMultiplayerSession.cs:858).  S2 asserts nothing about player-shot
        // state, so this observable spy records the call instead of faking product
        // behaviour; if an assertion ever depends on the real state, extract the
        // real helper rather than extending this spy.
        internal int clearPlayerShotStateCalls;
        private void ClearPlayerShotState() { clearPlayerShotStateCalls++; }
        private void NoteLobbyEvent(string text) { }
        private void SendLobbyState() { }
        private static string MenuText(string english, string chinese) { return english; }
        private static double ProfileSeconds(long ticks) { return (double)ticks / Stopwatch.Frequency; }
        private byte[] WrapWorldPacket(byte[] inner)
        {
            if (!sessionStarted) return null;
            return EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, (ushort)myFloor, 1, wireSessionId, 1);
        }

        private static BoundaryScene Scene(bool steam)
        {
            BoundaryScene s = steam ? BoundarySceneSteam() : BoundarySceneNew();
            s.Record.handle = s.Peer;
            s.Record.participantId = Guid.NewGuid();
            s.Plugin.participants[s.Record.participantId] = s.Record;
            return s;
        }
        private static List<byte[]> Packets(int count)
        {
            List<byte[]> result = new List<byte[]>();
            for (int i = 0; i < count; i++) result.Add(BoundaryPacket(1024, 0x4E));
            return result;
        }
        private static void Tick(BoundaryScene scene, float now)
        {
            // The fixture clock stays in SECONDS (`Time.realtimeSinceStartup`,
            // `Time.unscaledTime`, `scene.ClockSeconds`), and the transfer/tracker
            // APIs keep receiving seconds.  The governor/stream APIs are the
            // millisecond ones: the product reads this fixture clock as
            // `Time.realtimeSinceStartup * 1000.0`, so the frame must open on the
            // same millisecond instant, not on the raw seconds value.
            double nowMs = now * 1000.0;
            Time.realtimeSinceStartup = now;
            Time.unscaledTime = now;
            scene.ClockSeconds = now;
            scene.Plugin.workGovernor.BeginFrame(nowMs);
            scene.Plugin.TickGoopBaselineOutbox();
        }

#if FULL_SUITE
        internal static void S201()
        {
            foreach (int count in new int[] { 63, 64, 65, 127, 128, 129, 255, 256, 257, 1024 })
            {
                BoundaryScene s = Scene(false);
                EtgMultiplayerPlugin p = s.Plugin;
                SendAssert.Equal(1, p.OpenBaselineTransfers(s.Record, 1, 1, Packets(count)), "large snapshot opens");
                for (int i = 0; i < count; i++) Tick(s, i * 0.02f);
                BaselineTransferTracker.Transfer t;
                SendAssert.True(p.baselineTransfers.TryGet(1, out t) && t.Finished, "large snapshot finishes");
                SendAssert.Equal(count, s.Scripted.SendCalls, "every datagram submitted exactly once");
                SendAssert.Equal(1024 + WireProtocol.EnvelopeSize, s.Scripted.LastCount, "actual wire length");
                SendAssert.True(p.workGovernor.PeerPendingPeakBytes(1) <= BaselineTransferTracker.SubmitWindowBytes,
                    "window is bounded including envelope bytes");
                SendAssert.Equal(0, p.workGovernor.PeerPendingBytes(1), "window drained");
                SendAssert.Equal(0, p.workGovernor.PeerPendingReleaseViolations, "no double release");
                SendAssert.True(p.baselineTransfers.IsUnconfirmed(1), "SDK send is not application Applied");
                SendAssert.True(p.baselineTransfers.NoteApplied(s.Peer, 1, 1, 1), "matching applied releases snapshot");
                SendAssert.Equal(0, p.baselineTransfers.SnapshotBytes, "snapshot storage released");
                Console.WriteLine("S201 sizeKiB={0} sent={1} peakWirePending={2}", count, s.Scripted.SendCalls,
                    p.workGovernor.PeerPendingPeakBytes(1));
            }
        }

        internal static void S202()
        {
            BoundaryScene s = Scene(true);
            using (s.Transport)
            {
                EtgMultiplayerPlugin p = s.Plugin;
                p.OpenBaselineTransfers(s.Record, 2, 1, Packets(129));
                long pending = p.workGovernor.PeerPendingBytes(1);
                s.Fake.Script_Send = FakeBridge.SendOutcome.LimitExceeded;
                Tick(s, 1);
                BaselineTransferTracker.Transfer t;
                p.baselineTransfers.TryGet(1, out t);
                SendAssert.Equal(0, t.cursor, "WouldBlock keeps cursor");
                SendAssert.Equal(pending, p.workGovernor.PeerPendingBytes(1), "WouldBlock keeps wire reservation");
                SendAssert.Equal(1, s.Fake.SendCalls, "no busy retry within frame");
                s.Fake.Script_Send = FakeBridge.SendOutcome.Queued;
                for (int i = 0; i < 129; i++) Tick(s, 2 + i * 0.02f);
                SendAssert.True(t.Finished, "SDK recovery drains large snapshot");
            }
        }

        internal static void S203()
        {
            BoundaryScene s = Scene(false);
            EtgMultiplayerPlugin p = s.Plugin;
            List<byte[]> data = Packets(32);
            p.OpenBaselineTransfers(s.Record, 3, 1, data);
            Peer other = new Peer();
            other.handle = BoundaryPeer(42); other.assignedSlot = 2;
            p.peers[other.handle] = other;
            SendAssert.True(p.CanOpenBaselineTransfers(other), "busy A does not block opening B");
            SendAssert.Equal(1, p.OpenBaselineTransfers(other, 3, 1, data), "B opens shared snapshot");
            SendAssert.Equal(32768, p.baselineTransfers.SnapshotBytes, "shared snapshot stored once");
            Tick(s, 1);
            BaselineTransferTracker.Transfer a, b;
            p.baselineTransfers.TryGet(1, out a); p.baselineTransfers.TryGet(2, out b);
            SendAssert.True(a.cursor > 0 && b.cursor > 0 && Math.Abs(a.cursor - b.cursor) <= 1,
                "both peers served fairly in same frame");
            p.baselineTransfers.NoteNotConnected(1);
            SendAssert.Equal(0, p.workGovernor.PeerPendingBytes(1), "disconnect releases staged bytes");
            p.myFloor = 2;
            Tick(s, 2);
            SendAssert.Equal(0, p.baselineTransfers.ActiveCount, "suspended and sending old floors retired");
            SendAssert.Equal(0, p.workGovernor.BulkPendingBytes, "floor clears global staged bytes");
            p.OpenBaselineTransfers(other, 4, 2, data);
            p.ClearGoopBaselineSender();
            SendAssert.Equal(0, p.baselineTransfers.SnapshotBytes, "teardown needs no additional tick");
        }

        internal static void S204()
        {
            BoundaryScene s = Scene(true);
            using (s.Transport)
            {
                s.Fake.LastConnection().UserData += 100;
                s.Transport.PumpEvents();
                SendAssert.True(!s.Transport.IsPeerConnected(s.Peer), "current mismatch retires old peer");
                int calls = s.Fake.SendCalls;
                SendAssert.Equal(SendResult.NotConnected, s.Plugin.SendTo(BoundaryPacket(16, 2), s.Peer), "no stale send");
                SendAssert.Equal(calls, s.Fake.SendCalls, "mismatch cannot reach native send");
                SendAssert.Equal(0, s.Fake.CloseConnectionCalls, "new owner is not closed");
            }
            s = Scene(true);
            using (s.Transport)
            {
                s.Fake.LastConnection().UserData += 100;
                SendAssert.Equal(SendResult.NotConnected, s.Plugin.SendTo(BoundaryPacket(16, 2), s.Peer),
                    "send rechecks ownership even without another Pump");
                SendAssert.Equal(0, s.Fake.SendCalls, "operation-time mismatch never submits");
            }
        }

        internal static void S205()
        {
            foreach (bool lobby in new bool[] { false, true })
            {
                BoundaryScene s = Scene(true);
                using (s.Transport)
                {
                    EtgMultiplayerPlugin p = s.Plugin;
                    p.sessionStarted = !lobby; p.lobbyEpoch = 1;
                    p.baselineTransfers = new BaselineTransferTracker(p.workGovernor);
                    p.baselineTransfers.TryOpen(s.Peer, 1, 5, 1, Packets(2), 0);
                    for (int i = 0; i < 31; i++) p.NoteUntoleratedDrop(s.Record, 0x48, "receive-backlog-overflow");
                    SendAssert.True(!s.Record.transportRecoveryPending, "31 drops do not escalate");
                    // The real broadcaster must be allowed to finish its foreach after
                    // scheduling a failed connection, without removing peers mid-iteration.
                    s.Fake.LastConnection().State = 2;
                    s.Transport.PumpEvents();
                    p.BroadcastPacket(BoundaryPacket(16, 0x48));
                    p.NoteUntoleratedDrop(s.Record, 0x48, "duplicate");
                    SendAssert.Equal(1, p.untoleratedDropEscalations, "escalation deduplicated");
                    SendAssert.True(p.peers.ContainsKey(s.Peer), "no mutation during peer enumeration");
                    SendAssert.Equal(SendResult.NotConnected, p.SendTo(BoundaryPacket(16, 2), s.Peer), "quarantined sends stop");
                    p.ProcessTransportRecovery();
                    p.ProcessTransportRecovery();
                    SendAssert.True(!p.peers.ContainsKey(s.Peer), "safe-point removes old mapping");
                    SendAssert.Equal(1, s.Fake.CloseConnectionCalls, "old transport closed exactly once");
                    SendAssert.Equal(0, p.baselineTransfers.ActiveCount, "old baseline abandoned");
                    SendAssert.True(p.participants.ContainsKey(s.Record.participantId), "participant retained for recovery");
                    SendAssert.True(!lobby || p.lobbyHolds.ContainsKey(1), "lobby seat held");
                }
            }
        }

        internal static void S206()
        {
            BoundaryScene s = Scene(false);
            EtgMultiplayerPlugin p = s.Plugin;
            BaselineTransferTracker tracker = p.BaselineTransfers();
            List<byte[]> data = Packets(2);
            tracker.TryOpen(s.Peer, 1, 6, 1, data, 0);
            tracker.NoteNotConnected(1);
            PeerHandle replacement = BoundaryPeer(88);
            SendAssert.True(tracker.TryOpen(replacement, 1, 7, 1, data, 1), "new handle reopens same slot");
            tracker.AbandonPeer(s.Peer);
            SendAssert.True(tracker.HasTransfer(7), "late cleanup cannot erase replacement");
            SendAssert.True(!tracker.NoteApplied(s.Peer, 1, 7, 1), "old handle ACK cannot retire replacement");
            SendAssert.True(!tracker.NoteApplied(replacement, 1, 7, 2), "wrong floor ACK refused");
            SendAssert.True(!tracker.NoteApplied(replacement, 1, 7, 1), "ACK before completion refused");
            tracker.NoteAccepted(1, 2); tracker.NoteAccepted(1, 2);
            SendAssert.True(tracker.NoteApplied(replacement, 1, 7, 1), "matching completion retires");
            tracker.TryOpen(replacement, 1, 8, 1, data, 3);
            tracker.NoteNotConnected(1);
            tracker.Expire(34);
            SendAssert.Equal(0, tracker.ActiveCount, "unreconnected suspension expires");
        }

        internal static void S207()
        {
            FakeBridge fake = new FakeBridge();
            using (SteamSocketsTransport transport = new SteamSocketsTransport(fake.Exports, FakeBridge.Token, delegate { return 0; }))
            {
                string error;
                SendAssert.True(transport.BeginListen(17, 1, out error), "listen");
                FakeBridge.Conn conn = fake.OfferIncoming(fake.LastListener(), 76561198000000001UL);
                transport.PumpEvents();
                SteamPeerEvent ev;
                SendAssert.True(transport.TryDequeueEvent(out ev), "incoming offered");
                conn.UserData += 100;
                SendAssert.True(!transport.TryAcceptIncoming(ev.Peer, out error), "accept checks current ownership");
                SendAssert.Equal(0, fake.AcceptCalls, "wrong owner never accepted");
                SendAssert.Equal(0, fake.CloseConnectionCalls, "wrong owner never closed");
            }
        }

        internal static void S208()
        {
            BoundaryScene s = Scene(true);
            using (s.Transport)
            {
                EtgMultiplayerPlugin p = s.Plugin;
                Peer[] records = new Peer[3];
                records[0] = s.Record;
                FakeBridge.Conn blocked = s.Fake.LastConnection();
                for (int i = 1; i < 3; i++)
                {
                    PeerHandle handle;
                    string error;
                    SendAssert.True(s.Transport.BeginConnect(76561198000000001UL + (ulong)i,
                        17, 1, i + 1, out handle, out error), "connect another peer");
                    s.Fake.MakeConnected(s.Fake.LastConnection());
                    Peer peer = new Peer(); peer.handle = handle; peer.assignedSlot = i + 1;
                    p.peers[handle] = peer; records[i] = peer;
                }
                blocked.PendingReliableBytes = 150000;
                s.ClockSeconds = 1;
                s.Transport.PumpEvents();
                List<byte[]> data = Packets(257);
                foreach (Peer peer in records) p.OpenBaselineTransfers(peer, 9, 1, data);
                for (int frame = 0; frame < 150; frame++)
                {
                    Tick(s, 1 + frame * 0.02f);
                    BaselineTransferTracker.Transfer a, b, c;
                    p.baselineTransfers.TryGet(1, out a); p.baselineTransfers.TryGet(2, out b);
                    p.baselineTransfers.TryGet(3, out c);
                    SendAssert.Equal(0, a.cursor, "only congested peer is paused");
                    SendAssert.True(b.cursor > 0 && c.cursor > 0 && Math.Abs(b.cursor - c.cursor) <= 1,
                        "both healthy peers served from first frame, evenly");
                }
                BaselineTransferTracker.Transfer healthy;
                p.baselineTransfers.TryGet(2, out healthy);
                SendAssert.True(healthy.Finished, "healthy peer finishes while A stays blocked");
                SendAssert.Equal(SendResult.Sent, p.SendTo(BoundaryPacket(16, 0x02), records[0].handle),
                    "Control is not blocked by Bulk");
                SendAssert.Equal(SendResult.Sent, p.SendTo(BoundaryPacket(16, 0x48), records[0].handle),
                    "Event is not blocked by Bulk");
                blocked.PendingReliableBytes = 0;
                s.ClockSeconds = 5;
                s.Transport.PumpEvents();
                for (int frame = 0; frame < 100; frame++) Tick(s, 5 + frame * 0.02f);
                p.baselineTransfers.TryGet(1, out healthy);
                SendAssert.True(healthy.Finished, "formerly blocked peer recovers");
                p.ClearGoopBaselineSender();
                SendAssert.Equal(0, p.workGovernor.BulkPendingBytes, "all stages released");
                SendAssert.Equal(0, p.workGovernor.PeerPendingReleaseViolations, "no double release");
            }
        }

        internal static void S209()
        {
            BoundaryScene s = Scene(false);
            EtgMultiplayerPlugin p = s.Plugin;
            BaselineTransferTracker t = p.BaselineTransfers();
            p.workGovernor.TryNotePeerPendingBytes(1, 131073, 0);
            SendAssert.True(!t.TryOpen(s.Peer, 1, 10, 1, Packets(257), 0), "local admission pauses production");
            SendAssert.Equal(0, t.SnapshotBytes, "refused opening rolls back snapshot storage");
            SendAssert.Equal(131073, p.workGovernor.PeerPendingBytes(1), "other producer's bytes untouched");
            p.workGovernor.ReleasePeerPendingBytes(1, 131073);
            p.workGovernor.TryBeginBulkTransfer(FrameWorkGovernor.BulkWindowBytes);
            SendAssert.True(!t.TryOpen(s.Peer, 1, 10, 1, Packets(2), 0), "global stage cap refuses");
            SendAssert.Equal(0, p.workGovernor.PeerPendingBytes(1), "stage admission rollback is exact");
            SendAssert.Equal(0, t.SnapshotBytes, "global refusal does not retain snapshot");
            p.workGovernor.EndBulkTransfer(FrameWorkGovernor.BulkWindowBytes);
            List<byte[]> full = Packets(4096);
            SendAssert.True(t.TryOpen(s.Peer, 1, 10, 1, full, 0), "4MiB snapshot permitted");
            SendAssert.True(t.TryOpen(BoundaryPeer(42), 2, 10, 1, full, 0), "same snapshot shares storage");
            SendAssert.Equal(FrameWorkGovernor.BulkWindowBytes, t.SnapshotBytes, "shared storage counted once");
            SendAssert.True(!t.TryOpen(BoundaryPeer(43), 3, 11, 1, Packets(1), 0), "new snapshot over cap refused");
            t.AbandonAll();
            SendAssert.Equal(0, t.SnapshotBytes, "last reference releases storage");
            SendAssert.Equal(0, p.workGovernor.BulkPendingBytes, "all staged reservations released");
        }

        internal static void S210()
        {
            BoundaryScene s = Scene(true);
            using (s.Transport)
            {
                EtgMultiplayerPlugin p = s.Plugin;
                p.IsClient = true; p.hosting = false; p.SetManualPeer(s.Peer);
                p.activeTransportKind = TransportKind.Steam;
                SteamLobbyMetadata meta = new SteamLobbyMetadata();
                meta.Protocol = WireProtocol.Revision; meta.Recovery = 6; meta.ContentHash = "A1B2C3D4";
                meta.HostSteamId = "76561198000000001"; meta.SessionLabel = "s2-test";
                meta.TransportCapability = SteamTransportCapabilities.Sockets; meta.Joinable = true;
                int gen = p.steamLobby.BeginJoinLobby("109775241000000001");
                SendAssert.True(p.steamLobby.HandleLobbyEnter(gen, true, p.steamLobby.CurrentLobbyId,
                    meta.Serialize(), 2, WireProtocol.Revision, 6, meta.ContentHash, meta.TransportCapability).OpenTransport,
                    "real lobby validates metadata");
                p.steamLobby.NoteTransportOpened(true, "test");
                p.steamLobby.NoteSessionEstablished(); p.steamLobby.NoteBaselineInstalled();
                for (int i = 0; i < 32; i++) p.NoteUntoleratedDrop(s.Record, 0x48, "receive-backlog-overflow");
                p.ProcessTransportRecovery();
                SendAssert.True(p.steamLobby.Phase == SteamLobbyPhase.Suspended, "real lobby suspended");
                SendAssert.Equal(1, s.Fake.CloseConnectionCalls, "client old connection closed");
                SendAssert.True(!p.peers.ContainsKey(s.Peer), "client mapping removed");
                SendAssert.EqualString(meta.HostSteamId, p.steamLobby.HostSteamId, "stable host retained");
                double delay;
                SendAssert.True(p.steamLobby.BeginReconnect(10, out delay) && delay > 0, "existing backoff starts");
                SendAssert.True(!p.steamLobby.ReconnectDue(10) && p.steamLobby.ReconnectDue(10 + delay),
                    "reconnect obeys backoff rather than recursive dialing");
                p.steamLobby.NoteReconnectEstablished();
                SendAssert.True(p.steamLobby.Phase == SteamLobbyPhase.BaselineSync,
                    "transport reconnect alone does not mark Playing");
            }
            s = Scene(true);
            using (s.Transport)
            {
                EtgMultiplayerPlugin p = s.Plugin;
                for (int i = 0; i < 32; i++) p.NoteUntoleratedDrop(s.Record, 0x48, "stale-action");
                Peer replacement = new Peer(); replacement.handle = s.Peer; replacement.assignedSlot = 1;
                p.peers[s.Peer] = replacement;
                p.ProcessTransportRecovery();
                SendAssert.True(ReferenceEquals(replacement, p.peers[s.Peer]), "stale action leaves new mapping");
                SendAssert.Equal(0, s.Fake.CloseConnectionCalls, "stale action does not close replacement");
            }
        }
#endif

        // These expectations use the common pre/post S2 API and compile unchanged against
        // either product tree. Missing new helpers are not replaced with product stubs.
        internal static void R201()
        {
            BoundaryScene s = Scene(false);
            SendAssert.Equal(1, s.Plugin.OpenBaselineTransfers(s.Record, 21, 1, Packets(129)), "129KiB opens");
            for (int i = 0; i < 150; i++) Tick(s, 1 + i * 0.02f);
            BaselineTransferTracker.Transfer t;
            s.Plugin.baselineTransfers.TryGet(1, out t);
            SendAssert.True(t.Finished && s.Scripted.SendCalls == 129, "129KiB finishes without self-deadlock");
        }

        internal static void R202()
        {
            BoundaryScene s = Scene(false);
            SendAssert.Equal(1, s.Plugin.OpenBaselineTransfers(s.Record, 22, 1, Packets(257)), "257KiB opens");
            for (int i = 0; i < 150; i++) Tick(s, 1 + i * 0.02f);
            SendAssert.Equal(257, s.Scripted.SendCalls, "257KiB finishes");
        }

        internal static void R203()
        {
            BoundaryScene s = Scene(false);
            s.Plugin.OpenBaselineTransfers(s.Record, 23, 1, Packets(2));
            s.Scripted.Next = SendResult.NotConnected;
            Tick(s, 1);
            s.Plugin.myFloor = 2;
            Tick(s, 2);
            SendAssert.Equal(0, s.Plugin.baselineTransfers.ActiveCount, "floor change retires suspended transfer");
            SendAssert.Equal(0, s.Plugin.workGovernor.PeerPendingBytes(1), "floor change releases pending");
        }

        internal static void R204()
        {
            BoundaryScene s = Scene(true);
            using (s.Transport)
            {
                s.Fake.LastConnection().UserData += 100;
                s.Transport.PumpEvents();
                SendAssert.True(!s.Transport.IsPeerConnected(s.Peer), "known ownership mismatch stops old peer");
                SendAssert.Equal(SendResult.NotConnected, s.Plugin.SendTo(BoundaryPacket(16, 2), s.Peer),
                    "known ownership mismatch cannot send");
                SendAssert.Equal(0, s.Fake.SendCalls, "wrong owner gets no native send");
            }
        }

        internal static void R205()
        {
            BoundaryScene s = Scene(true);
            using (s.Transport)
            {
                for (int i = 0; i < 32; i++) s.Plugin.NoteUntoleratedDrop(s.Record, 0x48, "receive-backlog-overflow");
                // Old code was synchronous; the new code drains at Update safe points.
                // Invoke the safe point only if it exists in the selected product.
                System.Reflection.MethodInfo drain = typeof(EtgMultiplayerPlugin).GetMethod("ProcessTransportRecovery",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (drain != null) drain.Invoke(s.Plugin, null);
                SendAssert.True(!s.Plugin.peers.ContainsKey(s.Peer), "reliable-loss fault removes old peer");
                SendAssert.Equal(1, s.Fake.CloseConnectionCalls, "reliable-loss fault closes transport");
            }
        }
    }

    internal static class S2IntegrationMain
    {
        private static int Main()
        {
            Action[] cases = {
#if FULL_SUITE
                EtgMultiplayerPlugin.S201, EtgMultiplayerPlugin.S202,
                EtgMultiplayerPlugin.S203, EtgMultiplayerPlugin.S204, EtgMultiplayerPlugin.S205,
                EtgMultiplayerPlugin.S206, EtgMultiplayerPlugin.S207, EtgMultiplayerPlugin.S208,
                EtgMultiplayerPlugin.S209, EtgMultiplayerPlugin.S210,
#endif
                EtgMultiplayerPlugin.R201, EtgMultiplayerPlugin.R202, EtgMultiplayerPlugin.R203,
                EtgMultiplayerPlugin.R204, EtgMultiplayerPlugin.R205 };
            int passed = 0;
            foreach (Action test in cases)
            {
                try { test(); passed++; Console.WriteLine("PASS " + test.Method.Name); }
                catch (Exception ex) { Console.WriteLine("FAIL " + test.Method.Name + " " + ex); }
            }
            Console.WriteLine("S2_INTEGRATION_RESULT pass={0} fail={1} productVerified=false", passed, cases.Length - passed);
            return passed == cases.Length ? 0 : 1;
        }
    }
}
