using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;

namespace UnityEngine
{
    internal static class Time
    {
        public static float realtimeSinceStartup;
        public static float unscaledTime { get { return realtimeSinceStartup; } }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum LinkState { Connecting }

        private sealed class Peer
        {
            public int assignedSlot;
            public Guid participantId;
            public PeerHandle handle;
            public uint originBinding;
            public float lastRx;
        }

        private sealed class Connection : ITransport
        {
            public readonly HashSet<PeerHandle> live = new HashSet<PeerHandle>();
            public Action<PeerHandle> onClose;
            public int closes;
            public DisconnectReason lastReason;
            public TransportState State { get { return TransportState.Connected; } }
            public int MaxDatagramBytes { get { return 1200; } }
            public ReceiveResult Receive(out ReceivedPacket packet) { packet = null; return ReceiveResult.Empty; }
            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
            {
                return live.Contains(peer) ? SendResult.Sent : SendResult.NotConnected;
            }
            public bool TryGetSteamId(PeerHandle peer, out ulong id) { id = 44UL; return live.Contains(peer); }
            public void Close(PeerHandle peer, DisconnectReason reason)
            {
                if (!live.Remove(peer)) return;
                closes++;
                lastReason = reason;
                if (onClose != null) onClose(peer);
            }
            public void Dispose() { }
        }

        private const float LobbyReconnectHoldSeconds = 30f;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly Dictionary<int, float> lobbyHolds = new Dictionary<int, float>();
        private sealed class PendingLobbyRemoval { public PeerHandle handle; }
        private readonly Dictionary<Guid, PendingLobbyRemoval> pendingLobbyRemovals =
            new Dictionary<Guid, PendingLobbyRemoval>();
        private readonly HashSet<Peer> hitHistories = new HashSet<Peer>();
        private readonly HashSet<PeerHandle> deferred = new HashSet<PeerHandle>();
        private readonly List<int> pendingDrillRoomEvents = new List<int>(), pendingEnemyHits = new List<int>();
        private readonly List<int> coopSignals = new List<int>();
        private readonly SteamLobbySession steamLobby = new SteamLobbySession(true);
        private void ReleaseSteamParticipant(Guid id) { }
        private readonly Guid participantId = Guid.NewGuid();
        private readonly object journal = new object();
        private ITransport activeTransport;
        private Connection steamSocketsTransport;
        private CompositeHostTransport hybridHostTransport;
        private TransportKind activeTransportKind;
        private SteamBackendKind backend;
        private PeerHandle steamSocketsBoundPeer, manualPeer;
        private Guid admissionAttemptId = Guid.NewGuid();
        private object gunSoulReset, clientRecoveryHandshake;
        private double steamTimeoutGraceUntil;
        private bool IsClient, hosting, sessionStarted, lobbyReturning, hasRosterRevision, protectedForRecovery;
        private int lobbyEpoch = 1, mySlot, lobbyRevision, rosterRevision, worldState;
        private byte lobbyFoyerMask, lobbyHoldMask;
        private float sinceLastRx, helloTimer;
        private LinkState link;
        private string linkError;

        private SteamBackendKind SelectedSteamBackendKind() { return backend; }
        private static string SteamIdText(ulong id) { return id.ToString(CultureInfo.InvariantCulture); }
        private static string MenuText(string english, string chinese) { return english; }
        private void ResetLobbyReadiness() { }
        private void DiscardConnectionWork(Peer peer) { DropDeferredPacketsFrom(peer.handle); }
        private void DropDeferredPacketsFrom(PeerHandle handle) { deferred.Remove(handle); }
        private void BeginGunSoulWorldRecovery() { }
        private void ClearBossAssemblies() { worldState &= ~1; }
        private void ClearPastScene() { worldState &= ~2; }
        private void ClearPingSnapshot() { worldState &= ~4; }
        private void ClearPlayerShotState() { worldState &= ~8; }
        private void ClearCoopPastDuel() { worldState &= ~16; }
        private void ClearSuperhotClock() { worldState &= ~32; }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private bool personalPauseActive;
        private void EndPersonalBook() { }
        private void HandoffPersonalPause() { }
        private bool localDowned;
        private bool localMidRunGhostWaiting;
        private sealed class ShrineLedgerStub { public int ReleaseReservationsForSlot(int slot, uint binding) { return 0; } }
        private readonly ShrineLedgerStub shrineLedger = new ShrineLedgerStub();
        private void RemovePeerAndRetire(PeerHandle handle) { peers.Remove(handle); }
        private void ClearGhosts() { worldState &= ~64; }
        private void ResetMidRunJoinState(bool preserveLocalGhostWait = false) { worldState &= ~128; }
        private void ResetMapTeleportPending() { }
        private void EndClientBossIntro() { }
        private void ClearClientDisconnectExtras() { }
        private void ClearBossDeathView() { }
        private void ResetCameraZoomLeases() { }
        private void ClearBossMusicState() { }
        private void ClearTreadnaughtPresentation() { }
        private void RemoveDoctorParticipant(int slot) { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void ClearRemotePlayers() { remotePlayers.Clear(); }
        private void DumpLinkLedger(Peer peer, string reason) { }
        private void LogBoth(string message) { }
        private void NoteLobbyEvent(string message) { }
        private void SendLobbyState() { }
        private void ResetRatMazeRecoveryBaseline() { }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void ClearAuthoredAudioPlayback() { }
        private void ClearClientInventoryPreparation() { }
        private void CancelLocalClone() { }
        private void SetCoopChestMode(bool enabled) { }
        private int heroSacrificeSlot = -1;
        private void ClearHeroSacrifice() { }
        private void ProtectForRecovery() { protectedForRecovery = true; }
        private PeerHandle rejectedHelloPeer, removalHelloPeer;
        private void HandleParticipantHello(byte[] data, PeerHandle from)
        {
            if (from.Equals(rejectedHelloPeer)) return;
            if (from.Equals(removalHelloPeer))
            {
                pendingLobbyRemovals[Guid.NewGuid()] = new PendingLobbyRemoval { handle = from };
                return;
            }
            peers.Add(from, new Peer { handle = from });
        }

        private static void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
        }

        private static void ReconnectClearsWorld()
        {
            var plugin = new EtgMultiplayerPlugin { IsClient = true, mySlot = 2, worldState = 255, hasRosterRevision = true };
            plugin.pendingEnemyHits.Add(1);
            plugin.pendingDrillRoomEvents.Add(1);
            plugin.remotePlayers.Add(1, new Peer());
            plugin.clientRecoveryHandshake = new object();
            Guid identity = plugin.participantId, previousAttempt = plugin.admissionAttemptId;
            object retainedJournal = plugin.journal;
            plugin.ResetCurrentClientForReconnect();
            Check(plugin.worldState == 0 && plugin.pendingEnemyHits.Count == 0, "bug11-world-cleanup");
            Check(plugin.participantId == identity && ReferenceEquals(plugin.journal, retainedJournal)
                && plugin.admissionAttemptId != previousAttempt && plugin.protectedForRecovery
                && plugin.clientRecoveryHandshake == null && plugin.pendingDrillRoomEvents.Count == 0
                && plugin.remotePlayers.Count == 0 && plugin.mySlot == 0 && !plugin.hasRosterRevision
                && plugin.sinceLastRx == PeerTimeout && plugin.helloTimer == 0f && plugin.linkError == "", "bug11-recovery-boundary");
        }

        private static void HostClosesExceptKick()
        {
            foreach (string reason in new[] { "expired", "left", "reliable-overflow", "removed", "held" })
            {
                var wire = new Connection();
                var lan = new Connection();
                var hybrid = new CompositeHostTransport(lan, wire);
                var plugin = new EtgMultiplayerPlugin { hosting = true, activeTransport = hybrid, hybridHostTransport = hybrid };
                var handle = new PeerHandle { id = 7, endpoint = new IPEndPoint(IPAddress.Loopback, 7777) };
                var peer = new Peer { assignedSlot = 1, participantId = Guid.NewGuid(), handle = handle, lastRx = PeerTimeout };
                hybrid.SetPeerOrigin(handle, PeerTransportOrigin.Steam);
                wire.live.Add(handle);
                lan.live.Add(handle);
                wire.onClose = closed => Check(peer.handle.Equals(closed), "bug30-close-before-hold-clears-handle");
                if (reason == "held")
                {
                    UnityEngine.Time.realtimeSinceStartup = 50f;
                    Check(plugin.TryHoldLobbySeat(handle, peer) && !peer.handle.IsValid && peer.lastRx == 0f
                        && plugin.participants[peer.participantId] == peer && plugin.lobbyHolds[1] == 80f, "bug30-preserve-seat");
                }
                else plugin.DropConnection(handle, peer, reason);

                if (reason == "removed")
                {
                    Check(wire.closes == 0 && hybrid.GetPeerOrigin(handle) == PeerTransportOrigin.Steam
                        && hybrid.TrySend(handle, default(TransportSendPolicy), new byte[1], 0, 1) == SendResult.Sent,
                        "bug30-kick-route-still-live");
                }
                else
                {
                    Check(wire.closes == 1 && lan.closes == 0 && !wire.live.Contains(handle), "bug30-close-uses-original-route");
                    DisconnectReason expected = reason == "left" ? DisconnectReason.LocalClose
                        : reason == "reliable-overflow" ? DisconnectReason.ProtocolError : DisconnectReason.Timeout;
                    Check(wire.lastReason == expected, "bug30-close-reason");
                }
            }
        }

        private static void ClientClosesOnlySockets()
        {
            foreach (SteamBackendKind backendKind in new[] { SteamBackendKind.Sockets, SteamBackendKind.LegacyP2P, SteamBackendKind.None })
            {
                bool steam = backendKind != SteamBackendKind.None;
                var wire = new Connection();
                var handle = new PeerHandle { id = 8 };
                var plugin = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true,
                    activeTransportKind = steam ? TransportKind.Steam : TransportKind.Udp,
                    activeTransport = wire, backend = backendKind, manualPeer = handle, steamSocketsBoundPeer = handle };
                int generation = plugin.steamLobby.BeginCreateLobby("1");
                Check(plugin.steamLobby.HandleLobbyCreated(generation, true, "2") && plugin.steamLobby.NoteHostSessionStarted(), "fixture-lobby-active");
                plugin.steamLobby.NoteSessionEstablished();
                plugin.steamLobby.NoteBaselineInstalled();
                wire.live.Add(handle);
                if (backendKind == SteamBackendKind.Sockets)
                    wire.onClose = closed => Check(!plugin.steamSocketsBoundPeer.IsValid
                        && plugin.steamLobby.Phase == SteamLobbyPhase.Playing, "bug31-unbind-close-notify-order");
                plugin.DropConnection(handle, new Peer { handle = handle }, "expired");
                Check(plugin.manualPeer.Equals(handle) && wire.live.Contains(handle) == (backendKind != SteamBackendKind.Sockets),
                    "bug31-close-sockets-only");
                if (steam)
                {
                    double delay;
                    Check(plugin.steamLobby.Suspends == 1 && plugin.steamLobby.Phase == SteamLobbyPhase.Suspended
                        && plugin.steamLobby.BeginReconnect(20d, out delay) && plugin.steamLobby.ReconnectDue(20d + delay),
                        "bug31-schedules-reconnect");
                }
                else Check(plugin.steamLobby.Suspends == 0, "bug31-no-udp-steam-failure");
            }

            var reconnectWire = new Connection();
            var reconnectHandle = new PeerHandle { id = 18 };
            var reconnecting = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true,
                activeTransportKind = TransportKind.Steam, activeTransport = reconnectWire,
                backend = SteamBackendKind.Sockets, manualPeer = reconnectHandle, steamSocketsBoundPeer = reconnectHandle };
            int gen = reconnecting.steamLobby.BeginCreateLobby("1");
            Check(reconnecting.steamLobby.HandleLobbyCreated(gen, true, "2") && reconnecting.steamLobby.NoteHostSessionStarted(),
                "fixture-reconnect-lobby-active");
            reconnecting.steamLobby.NoteSessionEstablished();
            reconnecting.steamLobby.NoteBaselineInstalled();
            reconnecting.steamLobby.NoteSessionFailure("sockets-bound-peer-closed");
            reconnecting.steamSocketsBoundPeer = default(PeerHandle);
            double reconnectDelay;
            Check(reconnecting.steamLobby.BeginReconnect(30d, out reconnectDelay)
                && reconnecting.steamLobby.Phase == SteamLobbyPhase.Reconnecting, "fixture-reconnecting");
            reconnecting.DropConnection(reconnectHandle, new Peer { handle = reconnectHandle }, "expired");
            Check(reconnecting.steamLobby.Phase == SteamLobbyPhase.Reconnecting && reconnecting.steamLobby.Suspends == 1,
                "bug31-no-double-suspend-during-reconnect");
        }

        private static void InboundExpiresAndRetires()
        {
            var wire = new Connection();
            var lan = new Connection();
            var hybrid = new CompositeHostTransport(lan, wire);
            var plugin = new EtgMultiplayerPlugin { hosting = true, steamSocketsTransport = wire, hybridHostTransport = hybrid };
            var missing = new PeerHandle { id = 1 };
            var hello = new PeerHandle { id = 2 };
            var disconnected = new PeerHandle { id = 3 };
            var outbound = new PeerHandle { id = 4 };
            var rejected = new PeerHandle { id = 5 };
            var kicked = new PeerHandle { id = 6 };
            plugin.rejectedHelloPeer = rejected;
            plugin.removalHelloPeer = kicked;
            UnityEngine.Time.realtimeSinceStartup = 20f;
            foreach (PeerHandle handle in new[] { missing, hello, disconnected, outbound, rejected, kicked })
            {
                wire.live.Add(handle);
                hybrid.SetPeerOrigin(handle, handle.Equals(missing) || handle.Equals(rejected)
                    ? PeerTransportOrigin.Lan : PeerTransportOrigin.Steam);
                plugin.NoteSteamInboundConnected(new SteamPeerEvent { Peer = handle,
                    AttemptGeneration = handle.Equals(outbound) ? 1 : 0 });
            }
            Check(plugin.pendingInboundHandshakeAt.Count == 5, "bug32-track-inbound-only");
            wire.live.Remove(disconnected);
            plugin.HandleSteamHostPeerDisconnected(disconnected);
            Check(!plugin.pendingInboundHandshakeAt.ContainsKey(disconnected), "bug32-disconnect-without-business-peer");
            plugin.DispatchHelloFixture(MsgHello, null, hello);
            Check(!plugin.pendingInboundHandshakeAt.ContainsKey(hello) && plugin.peers.ContainsKey(hello), "bug32-hello-clears-deadline");
            plugin.DispatchHelloFixture(MsgHello, null, kicked);
            Check(!plugin.pendingInboundHandshakeAt.ContainsKey(kicked), "bug32-removal-hello-clears-deadline");
            plugin.DispatchHelloFixture(MsgHello, null, rejected);
            Check(plugin.pendingInboundHandshakeAt.ContainsKey(rejected) && !plugin.peers.ContainsKey(rejected),
                "bug32-rejected-hello-stays-tracked");
            plugin.deferred.Add(missing);
            plugin.TickSteamInboundHandshakeTimeout(27.99d);
            Check(wire.closes == 0, "bug32-no-early-timeout");
            plugin.steamTimeoutGraceUntil = 30d;
            plugin.TickSteamInboundHandshakeTimeout(28d);
            Check(wire.closes == 0 && plugin.pendingInboundHandshakeAt.ContainsKey(missing), "bug32-loading-grace");
            plugin.TickSteamInboundHandshakeTimeout(30d);
            plugin.TickSteamInboundHandshakeTimeout(31d);
            Check(wire.closes == 2 && !wire.live.Contains(missing) && !wire.live.Contains(rejected)
                && wire.live.Contains(hello) && wire.live.Contains(kicked) && wire.live.Contains(outbound)
                && hybrid.GetPeerOrigin(missing) != PeerTransportOrigin.Lan
                && hybrid.GetPeerOrigin(rejected) != PeerTransportOrigin.Lan
                && hybrid.GetPeerOrigin(hello) == PeerTransportOrigin.Steam
                && wire.lastReason == DisconnectReason.Timeout && plugin.pendingInboundHandshakeAt.Count == 0
                && !plugin.deferred.Contains(missing), "bug32-rejected-hello-expires-and-forgets-origin");
        }

        public static int Main()
        {
            try
            {
                ReconnectClearsWorld();
                HostClosesExceptKick();
                ClientClosesOnlySockets();
                InboundExpiresAndRetires();
                Console.WriteLine("PASS BUG-11/30/31/32");
                return 0;
            }
            catch (InvalidOperationException error)
            {
                Console.WriteLine("FAIL " + error.Message);
                return 1;
            }
        }
    }
}
