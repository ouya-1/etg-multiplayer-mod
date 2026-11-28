using System;
using System.Collections.Generic;
using UnityEngine;

// Boundary fixture: no Unity loop, sockets, Steam SDK, floor load or GameplayBegin
// side effects. Product members and Peer fields are inserted from real AST spans
// by test_first_load_admission.ps1; this file supplies only state/input/effect stubs.
namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public static class Time { public static float unscaledTime = 10f; }
}
public static class Foyer { public static bool DoMainMenu = true; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Phase inputs are supplied at the already-validated host Hello boundary.
        private bool IsClient, hosting, sessionStarted, lobbyGameplayBegun, teamEntryCommitted;
        private byte lobbyStage, lobbyLoadMembers;
        private bool lobbyReturning;
        private uint localContent = 123u, rosterRevision, lobbyEpoch = 7u;
        private long protocolMismatchRejects, contentManifestDeferred, contentManifestRejections,
            contentManifestMatches, sessionFullRejections, steamUnexpectedPeers;
        private bool contentGateReadyLogged;
        private Guid participantId, wireSessionId;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, float> lobbyHolds = new Dictionary<int, float>();
        private readonly HashSet<Guid> lobbyRemovedIdentities = new HashSet<Guid>();
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<PeerHandle> destinations = new List<PeerHandle>();
        private readonly List<int> removedPlayers = new List<int>();
        private int broadcasts, steamBinds, forgottenSteamPeers, deferrals, clearedHolds;
        private TransportKind activeTransportKind;

        // Hello also retires drill replays, checkpoint transfers and shot-recipient state.
        // These effects are outside the seat/identity checks below; do not replace any admission logic.
        private sealed class CheckpointSender { }
        private sealed class PlayerShotProductionTarget { }
        private readonly PlayerShotProductionTarget[] playerShotAcceptedRecipients = new PlayerShotProductionTarget[3];
        private PlayerShotProductionTarget CapturePlayerShotTarget(Peer peer) { return null; }
        private bool SamePlayerShotTarget(PlayerShotProductionTarget a, PlayerShotProductionTarget b) { return a == b; }
        private void CaptureDrillParticipantPosition(Peer peer) { }
        // Recorded boundary effects, deliberately not evidence of actual network delivery.
        private uint LocalContentFingerprint() { return localContent; }
        private void NoteContentDeferral(string side) { deferrals++; }
        private void LogBoth(string text) { }
        private void SendTo(byte[] packet, PeerHandle handle)
        {
            sent.Add((byte[])packet.Clone()); destinations.Add(handle);
        }
        private string SteamIdOfPeer(PeerHandle handle) { return "steam#" + handle.id; }
        private bool BindSteamParticipant(PeerHandle handle, Guid identity, int slot)
        { steamBinds++; return true; }
        private void ForgetSteamPeerRecord(string id) { forgottenSteamPeers++; }
        private void RemoveRemotePlayer(int slot) { removedPlayers.Add(slot); }
        private bool ClearLobbyHoldAndResend(int slot)
        { bool removed = lobbyHolds.Remove(slot); if (removed) clearedHolds++; return removed; }
        private void BroadcastRoster() { broadcasts++; }
        private void EnsureWireSession()
        { if (wireSessionId == Guid.Empty) wireSessionId = Host; }
        private uint BindPeerOrigin(Peer peer)
        { if (peer.originBinding == 0) peer.originBinding = (uint)(100 + peer.assignedSlot); return peer.originBinding; }

        private static readonly Guid Host = new Guid("00000000-0000-0000-0000-000000000001");
        private static readonly Guid B = new Guid("00000000-0000-0000-0000-000000000002");
        private static readonly Guid C = new Guid("00000000-0000-0000-0000-000000000003");
        private static readonly Guid D = new Guid("00000000-0000-0000-0000-000000000004");
        private static readonly Guid ProcessB = new Guid("10000000-0000-0000-0000-000000000002");
        private static readonly Guid ProcessC = new Guid("10000000-0000-0000-0000-000000000003");
        private static readonly Guid Attempt = new Guid("20000000-0000-0000-0000-000000000003");
        private static readonly PeerHandle BHandle = new PeerHandle { id = 11 };
        private static readonly PeerHandle CHandle = new PeerHandle { id = 12 };
        private Peer originalB;

        private static EtgMultiplayerPlugin HostAB(bool firstLoad)
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.hosting = true; p.participantId = Host; p.activeTransportKind = TransportKind.Udp;
            p.sessionStarted = firstLoad; p.lobbyLoadMembers = firstLoad ? (byte)3 : (byte)0;
            p.originalB = new Peer { handle = BHandle, participantId = B, processIdentity = ProcessB,
                assignedSlot = 1, contentVerified = true, loadedFloor = 1, lastRx = 0f };
            p.peers[BHandle] = p.originalB; p.participants[B] = p.originalB;
            return p;
        }
        private static byte[] Hello(Guid identity, Guid process)
        {
#if STOCK_CATALOG_HELLO
            byte[] packet = StockHelloPacket(ContentManifest.HelloSize);
#else
            byte[] packet = new byte[ContentManifest.HelloSize];
#endif
            Array.Copy(BuildPacket(MsgHello, 0, Vector3.zero, ProtocolRevision), packet, PacketSize);
            Array.Copy(identity.ToByteArray(), 0, packet, 8, 16);
            Array.Copy(process.ToByteArray(), 0, packet, 24, 16);
            Array.Copy(BitConverter.GetBytes(123u), 0, packet, ContentManifest.HelloFingerprintOffset, 4);
            Array.Copy(Attempt.ToByteArray(), 0, packet, ContentManifest.HelloAttemptOffset, 16);
            Array.Copy(BitConverter.GetBytes(WireProtocol.CompatibilityRevision), 0, packet,
                ContentManifest.HelloCompatibilityOffset, 4);
            return packet;
        }
        private void ReceiveHello(Guid identity, Guid process, PeerHandle handle)
        {
            byte[] packet = Hello(identity, process);
            Assert(!HandleRemovedPeerPacket(packet, handle), "valid Hello was consumed by removal precheck");
            HandleParticipantHello(packet, handle);
        }
        private static void Assert(bool condition, string reason)
        { if (!condition) throw new InvalidOperationException(reason); }
        private static void Equal<T>(T expected, T actual, string label)
        { Assert(EqualityComparer<T>.Default.Equals(expected, actual), label + " expected=" + expected + " actual=" + actual); }
        private void NoCSeat(byte reason)
        {
            Assert(!participants.ContainsKey(C), "C participant unexpectedly allocated");
            Assert(!peers.ContainsKey(CHandle), "C endpoint unexpectedly attached");
            Equal(1, participants.Count, "participant count"); Equal(1, peers.Count, "peer count");
            Equal(1, originalB.assignedSlot, "B slot"); Equal((byte)3, ConnectedLobbyMembers(), "current AB mask");
            Equal(0u, rosterRevision, "roster revision"); Equal(0, broadcasts, "roster sends");
            Equal(0, removedPlayers.Count, "player-cleanup effects");
            Equal(1, sent.Count, "reject count"); Equal(MsgReject, sent[0][4], "reject opcode");
            Equal(reason, sent[0][6], "reject reason"); Equal(CHandle, destinations[0], "reject recipient");
        }
        private void CAdmitted(int slot, byte mask)
        {
            Assert(participants.ContainsKey(C) && peers.ContainsKey(CHandle), "C not attached");
            Peer c = participants[C]; Assert(object.ReferenceEquals(c, peers[CHandle]), "C identity/endpoint disagree");
            Equal(C, c.participantId, "C identity"); Equal(ProcessC, c.processIdentity, "C process");
            Equal(slot, c.assignedSlot, "C slot"); Equal(mask, ConnectedLobbyMembers(), "current mask");
            Assert(c.contentVerified, "C content not verified"); Equal(Attempt, c.admissionAttempt, "C attempt");
            Equal(1, sent.Count, "assignment count"); Equal(MsgSlotAssign, sent[0][4], "assignment opcode");
            Equal((byte)slot, sent[0][5], "assignment slot"); Equal(CHandle, destinations[0], "assignment recipient");
            Equal(C, ReadParticipantId(sent[0], 8), "assignment identity");
            Equal(1u, rosterRevision, "roster revision"); Equal(1, broadcasts, "roster broadcast effect");
        }
        private void DetachB(bool keepHandle)
        {
            peers.Remove(BHandle); originalB.lastRx = PeerTimeout;
            if (!keepHandle) originalB.handle = default(PeerHandle);
        }
        private void BReconnected()
        {
            Assert(peers.ContainsKey(CHandle), "B reconnect endpoint not attached");
            Assert(object.ReferenceEquals(originalB, peers[CHandle]), "reconnect replaced B participant object");
            Equal(1, originalB.assignedSlot, "returning B slot"); Equal(B, originalB.participantId, "returning identity");
            Equal(1, participants.Count, "returning participant count"); Equal((byte)3, ConnectedLobbyMembers(), "rejoined AB mask");
            Equal(MsgSlotAssign, sent[0][4], "returning assignment"); Equal((byte)1, sent[0][5], "returning assignment slot");
        }

        private static int total, failures;
        private static void Row(string name, Action body)
        {
            total++;
            try { body(); Console.WriteLine("ROW\t" + name + "\tPASS\tchecked"); }
            catch (Exception e)
            {
                failures++; Console.WriteLine("ROW\t" + name + "\tFAIL\t" + e.Message.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
            }
        }
        public static int Main()
        {
            Row("NewUdpBeforeActualFloorReject", delegate {
                EtgMultiplayerPlugin p = HostAB(true); p.originalB.loadedFloor = 0;
                p.ReceiveHello(C, ProcessC, CHandle); p.NoCSeat(3);
                Equal((byte)3, p.lobbyLoadMembers, "frozen AB mask");
                Assert(!FoyerLobbyRules.CanBeginGameplay(p.lobbyLoadMembers, p.ConnectedLobbyMembers(), 1, false), "host not loaded must block Begin");
            });
            Row("NewUdpWaitingReadyReject", delegate {
                EtgMultiplayerPlugin p = HostAB(true); p.ReceiveHello(C, ProcessC, CHandle); p.NoCSeat(3);
                Equal((byte)3, p.lobbyLoadMembers, "frozen AB mask");
                Assert(!FoyerLobbyRules.CanBeginGameplay(3, p.ConnectedLobbyMembers(), 1, true), "B readiness must still gate Begin");
                Assert(FoyerLobbyRules.CanBeginGameplay(3, p.ConnectedLobbyMembers(), 3, true), "ready original AB must be able to Begin");
            });
            Row("OriginalABBeforeActualFloorBlocked", delegate { EtgMultiplayerPlugin p = HostAB(true); Equal((byte)3, p.ConnectedLobbyMembers(), "AB mask"); Assert(!FoyerLobbyRules.CanBeginGameplay(3, 3, 3, false), "host-load gate lost"); });
            Row("OriginalABWaitingReadyBlocked", delegate { EtgMultiplayerPlugin p = HostAB(true); Equal(1, p.originalB.assignedSlot, "B slot"); Assert(!FoyerLobbyRules.CanBeginGameplay(3, p.ConnectedLobbyMembers(), 1, true), "B-load gate lost"); });
            Row("OriginalABReadyCanBegin", delegate { EtgMultiplayerPlugin p = HostAB(true); Assert(FoyerLobbyRules.CanBeginGameplay(p.lobbyLoadMembers, p.ConnectedLobbyMembers(), 3, true), "AB readiness gate rejected"); });
            Row("OrdinaryLobbyNewSlot", delegate { EtgMultiplayerPlugin p = HostAB(false); p.ReceiveHello(C, ProcessC, CHandle); p.CAdmitted(2, 7); });
            Row("PrepareNewSlotBusy", delegate { EtgMultiplayerPlugin p = HostAB(false); p.lobbyStage = 1; p.ReceiveHello(C, ProcessC, CHandle); p.NoCSeat(3); });
            Row("CountdownNewSlotBusy", delegate { EtgMultiplayerPlugin p = HostAB(false); p.lobbyStage = 2; p.ReceiveHello(C, ProcessC, CHandle); p.NoCSeat(3); });
            Row("PrepareExistingHelloAllowed", delegate { EtgMultiplayerPlugin p = HostAB(false); p.lobbyStage = 1; p.ReceiveHello(B, ProcessB, BHandle); Equal(1, p.originalB.assignedSlot, "existing B slot"); Equal(MsgSlotAssign, p.sent[0][4], "existing assignment"); Equal(0, p.broadcasts, "existing no new roster"); });
            Row("ReturningLobbyNewBusy", delegate { EtgMultiplayerPlugin p = HostAB(false); p.lobbyReturning = true; p.ReceiveHello(C, ProcessC, CHandle); p.NoCSeat(3); });
            Row("ReturningLobbyAssignedSeatReconnect", delegate { EtgMultiplayerPlugin p = HostAB(false); p.lobbyReturning = true; p.DetachB(false); p.lobbyHolds[1] = 40f; p.ReceiveHello(B, ProcessB, CHandle); p.BReconnected(); Equal(0, p.lobbyHolds.Count, "return hold cleared"); Equal(1, p.clearedHolds, "clear hold effect"); });
            Row("ReturningLobbyUnassignedIdentityBusy", delegate { EtgMultiplayerPlugin p = HostAB(false); p.lobbyReturning = true; p.participants[C] = new Peer { participantId = C }; p.ReceiveHello(C, ProcessC, CHandle); Equal(0, p.participants[C].assignedSlot, "known unassigned C"); Assert(!p.peers.ContainsKey(CHandle), "known unassigned C attached"); Equal((byte)3, p.sent[0][6], "busy reason"); });
            Row("HeldLobbyNewUsesNextFree", delegate { EtgMultiplayerPlugin p = HostAB(false); p.DetachB(false); p.lobbyHolds[1] = 40f; p.ReceiveHello(C, ProcessC, CHandle); p.CAdmitted(2, 7); Equal(1, p.originalB.assignedSlot, "held B slot"); Assert(p.LobbySeatHeld(1), "B hold stolen"); });
            Row("HeldLobbyOriginalReconnect", delegate { EtgMultiplayerPlugin p = HostAB(false); p.DetachB(false); p.lobbyHolds[1] = 40f; p.ReceiveHello(B, ProcessB, CHandle); p.BReconnected(); Assert(!p.LobbySeatHeld(1), "B hold not cleared"); });
            Row("FirstLoadConnectedSeatHello", delegate { EtgMultiplayerPlugin p = HostAB(true); p.ReceiveHello(B, ProcessB, BHandle); Equal(1, p.originalB.assignedSlot, "existing B slot"); Equal(MsgSlotAssign, p.sent[0][4], "existing assignment"); Equal((byte)3, p.ConnectedLobbyMembers(), "existing AB mask"); Equal(0u, p.rosterRevision, "existing roster unchanged"); });
            Row("FirstLoadAssignedIdentityReconnect", delegate { EtgMultiplayerPlugin p = HostAB(true); p.DetachB(false); p.ReceiveHello(B, ProcessB, CHandle); p.BReconnected(); Equal((byte)3, p.lobbyLoadMembers, "frozen AB mask"); });
            Row("FirstLoadExpiredEndpointReconnect", delegate { EtgMultiplayerPlugin p = HostAB(true); p.DetachB(true); p.ReceiveHello(B, ProcessB, CHandle); p.BReconnected(); });
            Row("FirstLoadConnectedUnassignedReject", delegate { EtgMultiplayerPlugin p = HostAB(true); Peer c = new Peer(); p.peers[CHandle] = c; p.ReceiveHello(C, ProcessC, CHandle); Equal(0, c.assignedSlot, "connected unassigned C slot"); Assert(!p.participants.ContainsKey(C), "unassigned C admitted"); Equal((byte)3, p.ConnectedLobbyMembers(), "current AB mask"); Equal((byte)3, p.lobbyLoadMembers, "frozen AB mask"); Equal(MsgReject, p.sent[0][4], "busy opcode"); Equal((byte)3, p.sent[0][6], "busy reason"); });
            Row("FirstLoadKnownUnassignedIdentityReject", delegate { EtgMultiplayerPlugin p = HostAB(true); Peer c = new Peer { participantId = C }; p.participants[C] = c; p.ReceiveHello(C, ProcessC, CHandle); Equal(0, c.assignedSlot, "known unassigned C slot"); Assert(!p.peers.ContainsKey(CHandle), "known C attached"); Equal((byte)3, p.ConnectedLobbyMembers(), "current AB mask"); Equal((byte)3, p.lobbyLoadMembers, "frozen AB mask"); Equal(MsgReject, p.sent[0][4], "busy opcode"); });
            Row("GameplayBegunNewSlot", delegate { EtgMultiplayerPlugin p = HostAB(true); p.lobbyGameplayBegun = true; p.ReceiveHello(C, ProcessC, CHandle); p.CAdmitted(2, 7); });
            Row("LaterFloorNewSlot", delegate { EtgMultiplayerPlugin p = HostAB(true); p.lobbyLoadMembers = 0; p.originalB.loadedFloor = 2; p.ReceiveHello(C, ProcessC, CHandle); p.CAdmitted(2, 7); });
            Row("ExitedSessionResidualMaskNewSlot", delegate { EtgMultiplayerPlugin p = HostAB(true); p.sessionStarted = false; p.ReceiveHello(C, ProcessC, CHandle); p.CAdmitted(2, 7); });
            Row("RestartLobbyResidualMaskNewSlot", delegate { EtgMultiplayerPlugin p = HostAB(false); p.lobbyLoadMembers = 3; p.ReceiveHello(C, ProcessC, CHandle); p.CAdmitted(2, 7); });
            Row("SteamFirstLoadKeepsOldAdmission", delegate { EtgMultiplayerPlugin p = HostAB(true); p.activeTransportKind = TransportKind.Steam; p.ReceiveHello(C, ProcessC, CHandle); p.CAdmitted(2, 7); Equal(1, p.steamBinds, "Steam bind effect"); });
            Row("SteamPrepareKeepsBusy", delegate { EtgMultiplayerPlugin p = HostAB(false); p.activeTransportKind = TransportKind.Steam; p.lobbyStage = 1; p.ReceiveHello(C, ProcessC, CHandle); p.NoCSeat(3); Equal(0, p.steamBinds, "busy before Steam bind"); });
            Row("ProtocolRevisionMismatchNoSeat", delegate { EtgMultiplayerPlugin p = HostAB(true); byte[] h = Hello(C, ProcessC); h[6] = unchecked((byte)(ProtocolRevision + 1)); p.HandleParticipantHello(h, CHandle); p.NoCSeat(RejectReasonProtocol); Equal(1L, p.protocolMismatchRejects, "protocol rejection count"); });
            Row("CompatibilityMismatchNoSeat", delegate { EtgMultiplayerPlugin p = HostAB(true); byte[] h = Hello(C, ProcessC); Array.Copy(BitConverter.GetBytes(WireProtocol.CompatibilityRevision - 1), 0, h, ContentManifest.HelloCompatibilityOffset, 4); p.HandleParticipantHello(h, CHandle); p.NoCSeat(RejectReasonProtocol); });
            Row("HelloLengthMismatchNoSeat", delegate { EtgMultiplayerPlugin p = HostAB(true); byte[] h = Hello(C, ProcessC); Array.Resize(ref h, h.Length - 1); p.HandleParticipantHello(h, CHandle); p.NoCSeat(RejectReasonProtocol); });
            Row("ContentMismatchNoSeat", delegate { EtgMultiplayerPlugin p = HostAB(true); byte[] h = Hello(C, ProcessC); Array.Copy(BitConverter.GetBytes(124u), 0, h, ContentManifest.HelloFingerprintOffset, 4); p.HandleParticipantHello(h, CHandle); p.NoCSeat(RejectReasonContentManifest); Equal(1L, p.contentManifestRejections, "content reject count"); });
            Row("HostContentDeferredNoSeat", delegate { EtgMultiplayerPlugin p = HostAB(true); p.localContent = 0; p.ReceiveHello(C, ProcessC, CHandle); Equal(0, p.sent.Count, "deferral no reject"); Assert(!p.participants.ContainsKey(C) && !p.peers.ContainsKey(CHandle), "deferred C acquired seat"); Equal(1L, p.contentManifestDeferred, "deferral count"); Equal(1, p.deferrals, "deferral effect"); Equal((byte)3, p.ConnectedLobbyMembers(), "AB mask"); });
            Row("RemovedIdentityNoSeat", delegate { EtgMultiplayerPlugin p = HostAB(true); p.lobbyRemovedIdentities.Add(C); p.ReceiveHello(C, ProcessC, CHandle); p.NoCSeat(RejectReasonRemoved); Equal(1, p.pendingLobbyRemovals.Count, "pending removal"); Equal(Attempt, p.pendingLobbyRemovals[C].attempt, "removed attempt"); });
            Row("RemovedSteamIdentityNoSeat", delegate { EtgMultiplayerPlugin p = HostAB(true); p.activeTransportKind = TransportKind.Steam; p.lobbyRemovedSteamIds.Add(p.SteamIdOfPeer(CHandle)); p.ReceiveHello(C, ProcessC, CHandle); p.NoCSeat(RejectReasonRemoved); Equal(0, p.steamBinds, "removed before Steam bind"); });
            Row("RemovedHelloWithoutPendingPasses", delegate { EtgMultiplayerPlugin p = HostAB(true); Assert(!p.HandleRemovedPeerPacket(Hello(C, ProcessC), CHandle), "fresh Hello consumed"); Equal(0, p.pendingLobbyRemovals.Count, "no pending state invented"); });
            Row("RemovedHelloWithPendingPasses", delegate { EtgMultiplayerPlugin p = HostAB(true); p.QueueLobbyRemoval(C, Attempt, CHandle, 0, true); Assert(!p.HandleRemovedPeerPacket(Hello(C, ProcessC), CHandle), "pending fresh Hello consumed"); Equal(1, p.pendingLobbyRemovals.Count, "pending retained"); Equal(CHandle, p.pendingLobbyRemovals[C].handle, "pending endpoint"); });
            Row("RemovalNonHelloPendingConsumed", delegate { EtgMultiplayerPlugin p = HostAB(true); p.QueueLobbyRemoval(C, Attempt, CHandle, 0, true); Assert(p.HandleRemovedPeerPacket(BuildPacket(MsgSlotAssign, 0, Vector3.zero), CHandle), "non-Hello pending packet not consumed"); Equal(1, p.pendingLobbyRemovals.Count, "pending retained"); });
            Row("RemovalAcknowledgementCompletes", delegate { EtgMultiplayerPlugin p = HostAB(true); p.activeTransportKind = TransportKind.Steam; p.QueueLobbyRemoval(C, Attempt, CHandle, 0, true); byte[] ack = p.BuildLobbyRemoval(Attempt, 0, false); ack[6] = 1; Assert(p.HandleRemovedPeerPacket(ack, CHandle), "ack not consumed"); Equal(0, p.pendingLobbyRemovals.Count, "ack removed pending"); Equal(1, p.forgottenSteamPeers, "Steam forget effect"); });
            Row("WrongIdentityConnectedPreserved", delegate { EtgMultiplayerPlugin p = HostAB(true); p.ReceiveHello(C, ProcessC, BHandle); Equal(B, p.originalB.participantId, "B identity preserved"); Equal(1, p.originalB.assignedSlot, "B slot preserved"); Assert(!p.participants.ContainsKey(C), "wrong identity admitted"); Equal(0, p.sent.Count, "wrong identity no assignment"); });
            Row("LiveOriginalEndpointReconnectDenied", delegate { EtgMultiplayerPlugin p = HostAB(true); p.ReceiveHello(B, ProcessB, CHandle); Assert(!p.peers.ContainsKey(CHandle), "live B stolen by endpoint"); Equal(BHandle, p.originalB.handle, "live B endpoint"); Equal(0, p.sent.Count, "live reconnect no assignment"); });
            Row("LiveRestartDenied", delegate { EtgMultiplayerPlugin p = HostAB(true); p.ReceiveHello(B, ProcessC, BHandle); Equal(ProcessB, p.originalB.processIdentity, "live B process"); Equal(0, p.sent.Count, "live restart no assignment"); });
            Row("ReservedSeatNewUsesNextFree", delegate { EtgMultiplayerPlugin p = HostAB(true); p.lobbyLoadMembers = 0; p.DetachB(false); p.ReceiveHello(C, ProcessC, CHandle); p.CAdmitted(2, 5); Equal(1, p.originalB.assignedSlot, "reserved B slot"); Assert(p.ParticipantSlotReserved(1), "reserved B released"); });
            Row("FullReservedSeatsReject", delegate { EtgMultiplayerPlugin p = HostAB(true); p.lobbyGameplayBegun = true; p.DetachB(false); p.participants[D] = new Peer { participantId = D, assignedSlot = 2 }; Guid third = new Guid("00000000-0000-0000-0000-000000000005"); p.participants[third] = new Peer { participantId = third, assignedSlot = 3 }; p.ReceiveHello(C, ProcessC, CHandle); Assert(!p.participants.ContainsKey(C) && !p.peers.ContainsKey(CHandle), "full run admitted C"); Equal(1L, p.sessionFullRejections, "full-seat rejection count"); Equal(MsgReject, p.sent[0][4], "full reject opcode"); Equal((byte)1, p.sent[0][6], "full reject reason"); Equal(3, p.participants.Count, "reserved participant count"); });
            Console.WriteLine("SUMMARY first-load-admission total=" + total + " passed=" + (total - failures) + " failed=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
