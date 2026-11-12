using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace UnityEngine
{
    // Only the full UDP adapter's default clock needs this engine boundary.
    public static class Time { public static float realtimeSinceStartup; }
}

namespace EtgMultiplayer
{
    // The runner appends full Transport/UdpTransport source and AST slices of
    // recovery, SetManualPeer, NoteUntoleratedDrop and the real client source gate.
    // This is not a HandlePacket dispatcher or a complete session handshake.
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public PeerHandle handle;
            public bool transportRecoveryPending;
            public uint untoleratedDrops;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery = new Dictionary<PeerHandle, Peer>();
        private long untoleratedDrops, untoleratedDropEscalations, srcMismatch, srcMismatchChunk;
        private float sinceLastRx;
        private enum LinkState { Connecting, Connected }
        private LinkState link = LinkState.Connected;
        private string linkError = "before-recovery";

        // Observable boundary spies only: no fake cleanup implementation.
        private readonly List<PeerHandle> deferredDrops = new List<PeerHandle>();
        private readonly List<Peer> discarded = new List<Peer>();
        private int heldSeats, droppedConnections, sourceAccepted;
        private bool holdSeat = true;
        private void DropDeferredPacketsFrom(PeerHandle handle) { deferredDrops.Add(handle); }
        private void DiscardConnectionWork(Peer peer) { discarded.Add(peer); }
        private bool TryHoldLobbySeat(PeerHandle handle, Peer peer) { heldSeats++; return holdSeat; }
        private void DropConnection(PeerHandle handle, Peer peer, string reason) { droppedConnections++; }
        private void LogBoth(string message) { }
        private SteamLobbySession steamLobby;
        private sealed class SteamLobbySession
        {
            internal int failures;
            internal string reason;
            internal void NoteSessionFailure(string value) { failures++; reason = value; }
        }
        // Steam/native is deliberately a spy, not SDK execution or a UDP fallback.
        private sealed class FakeSteamTransport : ITransport
        {
            internal int closes;
            internal PeerHandle closedPeer;
            internal DisconnectReason closedReason;
            public TransportState State { get { return TransportState.Listening; } }
            public int MaxDatagramBytes { get { return 65507; } }
            public ReceiveResult Receive(out ReceivedPacket packet) { packet = null; return ReceiveResult.Empty; }
            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
            { return SendResult.Sent; }
            public void Close(PeerHandle peer, DisconnectReason reason)
            { closes++; closedPeer = peer; closedReason = reason; }
            public void Dispose() { }
        }

        private static string scenario;
        private static int checks, failures;
        private static void Check(string name, bool value)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine("CHECK|" + scenario + "." + name + "|" + (value ? "PASS" : "FAIL"));
        }
        private static EtgMultiplayerPlugin BoundUdp()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.udpTransport = new UdpTransport();
            plugin.activeTransport = plugin.udpTransport;
            plugin.activeTransportKind = TransportKind.Udp;
            int port;
            SocketError error;
            string log;
            if (!plugin.udpTransport.TryBind(0, 1, out port, out error, out log))
                throw new Exception("loopback bind failed: " + error);
            return plugin;
        }
        private static Peer Record(EtgMultiplayerPlugin plugin, PeerHandle handle)
        {
            Peer peer = new Peer();
            peer.handle = handle;
            plugin.peers[handle] = peer;
            return peer;
        }
        private static void ReachLimit(EtgMultiplayerPlugin plugin, Peer peer)
        {
            // Exactly the product's 32-drop path, not direct queue injection.
            for (int i = 0; i < 32; i++) plugin.NoteUntoleratedDrop(peer, 0x48, "udp-recovery-fixture");
        }
        private static ReceivedPacket ReceiveLoopback(EtgMultiplayerPlugin plugin, UdpClient sender)
        {
            IPEndPoint bound = (IPEndPoint)plugin.udpTransport.Client.Client.LocalEndPoint;
            byte[] bytes = new byte[16];
            bytes[4] = 0x48;
            sender.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, bound.Port));
            if (!plugin.udpTransport.Client.Client.Poll(2000000, SelectMode.SelectRead))
                throw new Exception("loopback receive timed out");
            ReceivedPacket packet;
            if (plugin.udpTransport.Receive(out packet) != ReceiveResult.Packet)
                throw new Exception("real UDP adapter did not return Packet");
            return packet;
        }
        private static void ClientUdp()
        {
            EtgMultiplayerPlugin p = BoundUdp();
            try
            {
                using (UdpClient sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                using (UdpClient other = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                {
                    ReceivedPacket received = ReceiveLoopback(p, sender);
                    p.SetManualPeer(received.peer);
                    Check("initial.source", p.manualPeer.Equals(received.peer) && !received.synthetic);
                    for (int cycle = 1; cycle <= 2; cycle++)
                    {
                        string prefix = "cycle" + cycle + ".";
                        PeerHandle oldSource = received.peer;
                        PeerHandle oldTarget = p.manualPeer;
                        Guid oldAttempt = p.admissionAttemptId;
                        Peer old = Record(p, oldSource);
                        long escalations = p.untoleratedDropEscalations;
                        for (int i = 0; i < 31; i++) p.NoteUntoleratedDrop(old, 0x48, "udp-recovery-fixture");
                        Check(prefix + "before32", p.pendingTransportRecovery.Count == 0
                            && !old.transportRecoveryPending && p.untoleratedDropEscalations == escalations);
                        p.NoteUntoleratedDrop(old, 0x48, "udp-recovery-fixture");
                        Check(prefix + "at32", p.pendingTransportRecovery.Count == 1 && old.transportRecoveryPending
                            && p.untoleratedDropEscalations == escalations + 1 && old.untoleratedDrops == 0);
                        p.ProcessTransportRecovery();
                        Check(prefix + "target.valid", p.HasManualPeer && p.manualPeer.IsValid);
                        Check(prefix + "target.changed", !p.manualPeer.Equals(oldTarget));
                        Check(prefix + "attempt.changed", p.admissionAttemptId != oldAttempt
                            && p.admissionAttemptId != Guid.Empty);
                        Check(prefix + "cleanup", !p.peers.ContainsKey(oldSource)
                            && p.discarded.Count == cycle && ReferenceEquals(p.discarded[cycle - 1], old)
                            && p.deferredDrops.Count == cycle && p.deferredDrops[cycle - 1].Equals(oldSource)
                            && p.pendingTransportRecovery.Count == 0 && p.heldSeats == 0 && p.droppedConnections == 0);
                        Check(prefix + "state", p.sinceLastRx == PeerTimeout && p.link == LinkState.Connecting
                            && p.linkError == "" && p.udpTransport.State == TransportState.Listening);
                        received = ReceiveLoopback(p, sender);
                        Check(prefix + "nextReceive.new", p.manualPeer.Equals(received.peer)
                            && !received.peer.Equals(oldSource) && !received.synthetic
                            && received.sender.Equals(oldSource.endpoint));
                        int accepted = p.sourceAccepted;
                        long mismatches = p.srcMismatch;
                        p.SourceGateSample(received.buffer, received.peer);
                        Check(prefix + "source.accept", p.sourceAccepted == accepted + 1 && p.srcMismatch == mismatches);
                        accepted = p.sourceAccepted;
                        mismatches = p.srcMismatch;
                        p.SourceGateSample(received.buffer, oldSource);
                        Check(prefix + "source.oldRejected", p.sourceAccepted == accepted && p.srcMismatch == mismatches + 1);
                        ReceivedPacket otherPacket = ReceiveLoopback(p, other);
                        accepted = p.sourceAccepted;
                        mismatches = p.srcMismatch;
                        p.SourceGateSample(otherPacket.buffer, otherPacket.peer);
                        Check(prefix + "source.otherEndpointRejected", p.sourceAccepted == accepted
                            && p.srcMismatch == mismatches + 1 && !otherPacket.sender.Equals(received.sender));
                    }
                    Check("physical.receives", p.udpTransport.PhysicalReceives == 5);
                }
            }
            finally { p.udpTransport.Dispose(); }
        }
        private static void HostUdp(bool hold)
        {
            EtgMultiplayerPlugin p = BoundUdp();
            try
            {
                using (UdpClient sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                {
                    ReceivedPacket first = ReceiveLoopback(p, sender);
                    Peer old = Record(p, first.peer);
                    p.holdSeat = hold;
                    ReachLimit(p, old);
                    p.ProcessTransportRecovery();
                    Check("clientTarget.unchanged", !p.IsClient && !p.HasManualPeer && !p.manualPeer.IsValid
                        && p.admissionAttemptId == Guid.Empty);
                    Check("old.removed", !p.peers.ContainsKey(first.peer) && p.pendingTransportRecovery.Count == 0);
                    Check("cleanup", p.deferredDrops.Count == 1 && p.deferredDrops[0].Equals(first.peer)
                        && p.discarded.Count == 0);
                    Check("seat.path", p.heldSeats == 1 && p.droppedConnections == (hold ? 0 : 1));
                    ReceivedPacket next = ReceiveLoopback(p, sender);
                    Check("close.newId", !next.peer.Equals(first.peer) && next.sender.Equals(first.sender));
                    Check("listener.retained", p.udpTransport.State == TransportState.Listening && !next.synthetic);
                    Check("clientState.unchanged", p.sinceLastRx == 0 && p.link == LinkState.Connected
                        && p.linkError == "before-recovery");
                }
            }
            finally { p.udpTransport.Dispose(); }
        }
        private static void SteamClient()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.udpTransport = new UdpTransport();
            try
            {
                IPEndPoint endpoint = new IPEndPoint(IPAddress.Loopback, 12345);
                PeerHandle udpProbe = p.udpTransport.HandleFor(endpoint);
                FakeSteamTransport steam = new FakeSteamTransport();
                p.activeTransport = steam;
                p.activeTransportKind = TransportKind.Steam;
                p.steamLobby = new SteamLobbySession();
                PeerHandle target = new PeerHandle();
                target.id = PeerHandleAllocator.Next();
                p.SetManualPeer(target);
                Guid attempt = p.admissionAttemptId;
                Peer old = Record(p, target);
                ReachLimit(p, old);
                p.ProcessTransportRecovery();
                Check("close.original", steam.closes == 1 && steam.closedPeer.Equals(target)
                    && steam.closedReason == DisconnectReason.ProtocolError);
                Check("target.unchanged", p.HasManualPeer && p.manualPeer.Equals(target));
                Check("attempt.unchanged", p.admissionAttemptId == attempt);
                Check("udp.notRebound", p.udpTransport.HandleFor(endpoint).Equals(udpProbe));
                Check("cleanup", p.discarded.Count == 1 && ReferenceEquals(p.discarded[0], old)
                    && p.deferredDrops.Count == 1 && p.deferredDrops[0].Equals(target)
                    && !p.peers.ContainsKey(target) && p.pendingTransportRecovery.Count == 0);
                Check("lobby.failure", p.steamLobby.failures == 1 && p.steamLobby.reason == "reliable-overflow");
                Check("state", p.sinceLastRx == PeerTimeout && p.link == LinkState.Connecting && p.linkError == "");
                p.SourceGateSample(new byte[16], target);
                Check("source.afterGate", p.sourceAccepted == 1 && p.srcMismatch == 0);
            }
            finally { p.udpTransport.Dispose(); }
        }
        private static void StaleQueuedPeer()
        {
            EtgMultiplayerPlugin p = BoundUdp();
            try
            {
                using (UdpClient sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                {
                    ReceivedPacket first = ReceiveLoopback(p, sender);
                    p.SetManualPeer(first.peer);
                    Guid attempt = p.admissionAttemptId;
                    Peer old = Record(p, first.peer);
                    ReachLimit(p, old);
                    Peer replacement = Record(p, first.peer);
                    p.ProcessTransportRecovery();
                    Check("replacement.retained", p.peers.ContainsKey(first.peer)
                        && ReferenceEquals(p.peers[first.peer], replacement) && !replacement.transportRecoveryPending);
                    Check("pending.drained", p.pendingTransportRecovery.Count == 0);
                    Check("target.unchanged", p.manualPeer.Equals(first.peer) && p.HasManualPeer);
                    Check("attempt.unchanged", p.admissionAttemptId == attempt);
                    Check("cleanup.notCalled", p.discarded.Count == 0 && p.deferredDrops.Count == 0
                        && p.heldSeats == 0 && p.droppedConnections == 0);
                    ReceivedPacket next = ReceiveLoopback(p, sender);
                    Check("replacement.notClosed", next.peer.Equals(first.peer));
                    p.SourceGateSample(next.buffer, next.peer);
                    Check("source.accept", p.sourceAccepted == 1 && p.srcMismatch == 0);
                    Check("state.unchanged", p.sinceLastRx == 0 && p.link == LinkState.Connected
                        && p.linkError == "before-recovery" && p.udpTransport.State == TransportState.Listening);
                }
            }
            finally { p.udpTransport.Dispose(); }
        }
        public static int Main(string[] args)
        {
            scenario = args.Length == 1 ? args[0] : "missing";
            bool executed = false;
            try
            {
                switch (scenario)
                {
                    case "client-udp": ClientUdp(); break;
                    case "host-udp-hold": HostUdp(true); break;
                    case "host-udp-drop": HostUdp(false); break;
                    case "client-steam": SteamClient(); break;
                    case "stale-queued-peer": StaleQueuedPeer(); break;
                    default: throw new Exception("unknown scenario");
                }
                executed = true;
            }
            catch (Exception error) { Console.WriteLine("ERROR|" + scenario + "|" + error); }
            Console.WriteLine("SUMMARY|" + scenario + "|" + checks + "|" + failures + "|" + executed);
            return executed && failures == 0 ? 0 : 1;
        }
    }
}
