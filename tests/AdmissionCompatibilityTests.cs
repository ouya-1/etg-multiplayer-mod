using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } }
}
namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; public bool IsValid { get { return id != 0; } } }
    public static class Foyer { public static bool DoMainMenu = true; }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const byte MsgHello = 9, MsgReject = 8, MsgSlotAssign = 3;
        private const byte RejectReasonProtocol = 4, RejectReasonContentManifest = 2;
        private const int PacketSize = 24;
        private byte mySlot;
        private bool IsClient, hosting = true, teamEntryCommitted;
        private Guid participantId = Guid.NewGuid(), connectionProcessId = Guid.NewGuid(), admissionAttemptId = Guid.NewGuid();
        private Guid wireSessionId = Guid.NewGuid();
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private bool contentGateReadyLogged;
        private long protocolMismatchRejects, contentManifestDeferred, contentManifestRejections, contentManifestMatches;
        private sealed class FixtureMap { public bool HasExternal; public ulong CatalogStamp, LayoutStamp; }
        private FixtureMap pickupWireMap = new FixtureMap();
        private uint localContent = 0x12345678u;
        private readonly List<byte[]> sent = new List<byte[]>();
        private sealed class Peer
        {
            public int assignedSlot, drillRoomReplayCursor, drillRoomAcknowledgedCursor, loadedFloor;
            public bool hostResumeRequired, recoveryRequired, contentVerified, drillRoomReplayStarted, checkpointDeflate;
            public Guid participantId, processIdentity, admissionAttempt;
            public PeerHandle handle;
            public float drillRoomRetryAt, lastRx;
            public uint drillRoomReplayCut;
            public object hostResumeSender;
        }
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f;
        private enum TransportKind { Udp, Steam }
        private TransportKind activeTransportKind;
        private bool steamAllowed = true, sessionStarted, lobbyReturning, lobbyGameplayBegun;
        private int lobbyStage, lobbyLoadMembers, rosterRevision;
        private long sessionFullRejections, steamUnexpectedPeers;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly HashSet<Guid> lobbyRemovedIdentities = new HashSet<Guid>();
        private readonly HashSet<ulong> lobbyRemovedSteamIds = new HashSet<ulong>();
        private ulong SteamIdOfPeer(PeerHandle handle) { return (ulong)handle.id; }
        private bool BindSteamParticipant(PeerHandle handle, Guid identity, int slot) { return steamAllowed; }
        private void QueueLobbyRemoval(Guid identity, Guid attempt, PeerHandle handle, int slot, bool immediate) { }
        private void CaptureDrillParticipantPosition(Peer peer) { }
        private void RemoveRemotePlayer(int slot) { }
        private void ClearLobbyHoldAndResend(int slot) { }
        private bool LobbySeatHeld(int slot) { return false; }
        private void BroadcastRoster() { }
        private sealed class PlayerShotProductionTarget { }
        private readonly PlayerShotProductionTarget[] playerShotAcceptedRecipients = new PlayerShotProductionTarget[3];
        private PlayerShotProductionTarget CapturePlayerShotTarget(Peer peer) { return null; }
        private bool SamePlayerShotTarget(PlayerShotProductionTarget a, PlayerShotProductionTarget b) { return a == b; }
        private int srcMismatch, srcMismatchChunk, blankTransactionCounter, clientReadyAdvertisedFloor;
        private byte lastSentIdentity, clientFloorWaitSlot;
        private const byte MsgGoopChunk = 0xa0;
        private static byte InnerTypeOf(byte[] data) { return data[4]; }
        private bool clientTeamEntryGranted, clientRecoveryRequired, clientHostResumeRequired;
        private uint sessionEpoch, clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch, localOriginBinding, clientReadyAdvertisedEpoch;
        private Guid clientFloorWaitWire;
        private object clientFloorWait, pendingClientJournal;
        private bool AcceptWireSession(Guid id) { bool changed = wireSessionId != id; wireSessionId = id; return changed; }
        private void ResetRatMazeRecoveryBaseline() { }
        private void RotateLocalIncarnation(string reason) { }
        private void ClearStatusCrystals() { }
        private void ResetRemotePoseState(string reason) { }
        private void BeginRecoveryBarrier(string reason, int floor) { }
        private uint LocalContentFingerprint() { return localContent; }
        private void LogBoth(string text) { }
        private void NoteContentDeferral(string side) { }
        private void SendTo(byte[] data, PeerHandle endpoint) { sent.Add(data); }
        private void EnsureWireSession() { }
        private uint BindPeerOrigin(Peer peer) { return 17u; }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            Console.WriteLine("CHECK|" + name + "|" + (ok ? "PASS" : "FAIL"));
            if (!ok) failures++;
        }
        private static byte[] Hello(uint content, int compatibility, int size, byte revision)
        {
            byte[] data = new byte[size];
            Array.Copy(BitConverter.GetBytes(Magic), data, 4);
            data[4] = MsgHello; data[6] = revision;
            if (size >= 44) Array.Copy(BitConverter.GetBytes(content), 0, data, 40, 4);
            if (size >= 64) Array.Copy(BitConverter.GetBytes(compatibility), 0, data, 60, 4);
            return data;
        }
        private static EtgMultiplayerPlugin Host(byte[] packet)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.HandleParticipantHello(packet, new PeerHandle());
            return host;
        }
        // Use actual b026502d and candidate Hello writers, admission, and assignment readers in both roles.
        private static void CheckpointHandshake()
        {
            PeerHandle endpoint = new PeerHandle { id = 21 }, other = new PeerHandle { id = 22 };
            foreach (bool oldHost in new[] { false, true })
                foreach (bool oldClient in new[] { false, true })
                {
                    string pair = (oldHost ? "old" : "new") + " host / " + (oldClient ? "old" : "new") + " client";
                    EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(), client = new EtgMultiplayerPlugin { IsClient = true };
                    if (oldClient) client.Build380Hello(); else client.BuildProjectedHello();
                    byte[] hello = client.sent[0];
                    Check(hello.Length == 64 && hello[7] == (oldClient ? 0 : 1) && (oldHost ? Raw380HelloIngress(hello) : HelloIngress(hello)), pair + " advertises own capabilities");
                    if (oldHost) host.Handle380Hello(hello, endpoint); else host.HandleParticipantHello(hello, endpoint);
                    int hostVersion = oldHost ? Raw380Protocol.CompatibilityRevision : WireProtocol.CompatibilityRevision;
                    int clientVersion = oldClient ? Raw380Protocol.CompatibilityRevision : WireProtocol.CompatibilityRevision;
                    if (hostVersion != clientVersion)
                    {
                        Check(host.sent.Count == 1 && host.sent[0][4] == MsgReject && host.sent[0][6] == RejectReasonProtocol
                            && host.peers.Count == 0 && host.participants.Count == 0, pair + " refuses foreign hello before seat allocation");
                        // Also exercise a validly shaped assignment from the foreign host, independent of the Hello gate.
                        Peer target = new Peer { participantId = client.participantId, assignedSlot = 1 };
                        byte[] foreignReply = oldHost ? host.Build380Assignment(target) : host.BuildSlotAssignment(target);
                        if (oldClient) client.Receive380Assignment(foreignReply, client.manualPeer);
                        else client.ReceiveAssignment(foreignReply, client.manualPeer);
                        Check(client.mySlot == 0 && client.peers.Count == 0, pair + " refuses foreign host assignment");
                        continue;
                    }
                    bool selected = !oldHost && !oldClient;
                    Peer seat = host.peers[endpoint]; byte[] assignment = host.sent[0];
                    Check(seat.participantId == client.participantId && seat.checkpointDeflate == selected,
                        pair + " host selection");
                    Check(assignment.Length == 52 && assignment[45] == (selected ? 1 : 0) && assignment[46] == 0 && assignment[47] == 0,
                        pair + " assignment echoes selection");
                    // A capable client must clear an earlier selection on an old host's ordinary 380 reply.
                    if (!oldClient) client.peers[client.manualPeer] = new Peer { checkpointDeflate = !selected };
                    if (oldClient) client.Receive380Assignment(assignment, client.manualPeer);
                    else client.ReceiveAssignment(assignment, client.manualPeer);
                    Peer applied;
                    Check(client.mySlot == seat.assignedSlot && client.mySlot != 0 && client.peers.TryGetValue(client.manualPeer, out applied) && applied.checkpointDeflate == selected,
                        pair + " client accepts and records selection");
                }

            EtgMultiplayerPlugin h = new EtgMultiplayerPlugin(), c = new EtgMultiplayerPlugin { IsClient = true };
            c.BuildProjectedHello(); byte[] current = c.sent[0]; current[7] |= 0x80;
            h.HandleParticipantHello(current, endpoint); Peer retained = h.peers[endpoint]; byte[] accepted = h.sent[0];
            Check(retained.checkpointDeflate && accepted[45] == 1, "host selects only known capability bits");
            EtgMultiplayerPlugin rawOnly = new EtgMultiplayerPlugin { IsClient = true };
            rawOnly.BuildProjectedHello(); rawOnly.sent[0][7] = 0; // Same generation, no optional capability offered.
            PeerHandle rawEndpoint = new PeerHandle { id = 23 };
            h.HandleParticipantHello(rawOnly.sent[0], rawEndpoint);
            Check(h.peers[rawEndpoint].assignedSlot != retained.assignedSlot && !h.peers[rawEndpoint].checkpointDeflate
                && h.sent[h.sent.Count - 1][45] == 0 && retained.checkpointDeflate && h.BuildSlotAssignment(retained)[45] == 1,
                "one host keeps capable and raw-only seats independent");
            object sender = retained.hostResumeSender = new object();
            h.HandleParticipantHello(current, endpoint);
            Check(retained.hostResumeSender == sender, "repeated capable hello preserves transfer cursor");
            byte[] raw = (byte[])current.Clone(); raw[7] = 0x80;
            byte[] stale = (byte[])raw.Clone(); Guid.NewGuid().ToByteArray().CopyTo(stale, 24);
            int replies = h.sent.Count;
            h.HandleParticipantHello(stale, endpoint); h.HandleParticipantHello(raw, other);
            Check(h.sent.Count == replies && !h.peers.ContainsKey(other) && retained.checkpointDeflate && retained.hostResumeSender == sender,
                "stale process and unaccepted endpoint cannot change live selection or sender");
            h.activeTransportKind = TransportKind.Steam; h.steamAllowed = false;
            h.HandleParticipantHello(raw, endpoint);
            Check(h.sent[h.sent.Count - 1][4] == MsgReject && retained.checkpointDeflate && retained.hostResumeSender == sender,
                "Steam admission refusal preserves selection and sender");
            h.activeTransportKind = TransportKind.Udp;
            retained.lastRx = PeerTimeout; retained.hostResumeRequired = true;
            h.HandleParticipantHello(raw, other); byte[] downgraded = h.sent[h.sent.Count - 1];
            Check(h.peers[other] == retained && !h.peers.ContainsKey(endpoint) && !retained.checkpointDeflate
                && retained.hostResumeSender == null && downgraded[45] == 0 && downgraded[6] == 2,
                "retained seat drops old transfer and echoes raw for unknown-only offer");
            retained.hostResumeSender = new object(); h.HandleParticipantHello(current, other);
            Check(retained.checkpointDeflate && retained.hostResumeSender == null && h.sent[h.sent.Count - 1][45] == 1,
                "return to deflate discards raw sender");

            c.ReceiveAssignment(accepted, c.manualPeer); Peer connection = c.peers[c.manualPeer];
            c.ReceiveAssignment(downgraded, other);
            Check(!c.peers.ContainsKey(other) && connection.checkpointDeflate, "other source cannot change selected connection");
            byte[] foreign = (byte[])downgraded.Clone(); Guid.NewGuid().ToByteArray().CopyTo(foreign, 8);
            c.ReceiveAssignment(foreign, c.manualPeer);
            Check(connection.checkpointDeflate, "foreign assignment identity preserves selection");
            byte[] invalid = (byte[])downgraded.Clone(); invalid[5] = 0; c.ReceiveAssignment(invalid, c.manualPeer);
            Check(connection.checkpointDeflate, "invalid assignment slot preserves selection");
            invalid = (byte[])downgraded.Clone(); invalid[48] ^= 1; c.ReceiveAssignment(invalid, c.manualPeer);
            Check(connection.checkpointDeflate, "foreign assignment compatibility preserves selection");
        }
        private static void CatalogHandshake()
        {
            PeerHandle ep = new PeerHandle { id = 73 };
            var client = new EtgMultiplayerPlugin { IsClient = true }; var host = new EtgMultiplayerPlugin();
            client.pickupWireMap = new FixtureMap { HasExternal = true, CatalogStamp = 0x1020304050607080UL, LayoutStamp = 9 };
            host.pickupWireMap = new FixtureMap { HasExternal = true, CatalogStamp = client.pickupWireMap.CatalogStamp, LayoutStamp = 9 };
            var waiting = new EtgMultiplayerPlugin();
            waiting.peers[ep] = new Peer(); waiting.RepeatAssignments();
            Check(waiting.sent.Count == 0 && waiting.peers[ep].assignedSlot == 0, "maintenance does not allocate seats");
            waiting.peers[ep].assignedSlot = 1; waiting.RepeatAssignments();
            Check(waiting.sent.Count == 0,"maintenance does not confirm unverified seat");
            waiting.peers[ep].contentVerified = true; waiting.RepeatAssignments();
            Check(waiting.sent.Count == 1 && waiting.sent[0][4] == MsgSlotAssign,"maintenance repeats verified assignment");
            client.BuildProjectedHello(); byte[] offer = client.sent[0];
            Check(offer.Length == 80 && HelloIngress(offer), "catalog hello ingress");
            host.HandleParticipantHello(offer,ep); byte[] receipt = host.sent[0];
            Check(host.peers.ContainsKey(ep) && receipt.Length == 68 && TeamEntryWire.Valid(receipt,ProtocolRevision), "catalog host accepts identical layout");
            client.ReceiveAssignment(receipt,client.manualPeer);
            Check(client.mySlot != 0, "catalog client accepts matching receipt");
            var legacy = new EtgMultiplayerPlugin(); legacy.BuildProjectedHello();
            Check(!PreCatalog383Ingress(offer) && PreCatalog383Ingress(legacy.sent[0]), "old 383 host only admits stock shape");
            Check(!PreCatalog383Team.Valid(receipt,ProtocolRevision) && PreCatalog383Team.Valid(legacy.BuildSlotAssignment(new Peer{assignedSlot=1}),ProtocolRevision),"old 383 client only accepts stock shape");
            var missing = new EtgMultiplayerPlugin(); missing.pickupWireMap = host.pickupWireMap;
            missing.HandleParticipantHello(legacy.sent[0],ep);
            Check(missing.peers.Count == 0 && missing.sent[0][6] == RejectReasonContentManifest,"stock offer cannot enter modded host");
            var stockHost = Host(offer);
            Check(stockHost.peers.Count == 0 && stockHost.contentManifestRejections == 1,"modded offer cannot enter stock host");
            foreach(int index in new int[]{64,72}) {
                var wrong = new EtgMultiplayerPlugin(); wrong.pickupWireMap = host.pickupWireMap;
                byte[] bad = (byte[])offer.Clone(); bad[index] ^= 1; wrong.HandleParticipantHello(bad,ep);
                Check(wrong.peers.Count == 0 && wrong.contentManifestRejections == 1,"wrong offer before seat " + index);
            }
            foreach(int index in new int[]{52,60}) {
                var wrong = new EtgMultiplayerPlugin { IsClient=true, participantId=client.participantId, pickupWireMap=client.pickupWireMap };
                byte[] bad = (byte[])receipt.Clone(); bad[index] ^= 1; wrong.ReceiveAssignment(bad,wrong.manualPeer);
                Check(wrong.mySlot == 0 && wrong.peers.Count == 0,"wrong receipt before binding " + index);
            }
            var stripped=new EtgMultiplayerPlugin { IsClient=true, participantId=client.participantId, pickupWireMap=client.pickupWireMap };
            stripped.ReceiveAssignment(Copy(receipt,0,52),stripped.manualPeer);
            Check(stripped.mySlot==0 && stripped.peers.Count==0,"stripped receipt cannot downgrade");
            Check(!HelloIngress(Copy(offer,0,79)) && !TeamEntryWire.Valid(Copy(receipt,0,67),ProtocolRevision),"partial trailers refused");
        }
        public static int Main()
        {
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            sender.BuildProjectedHello();
            byte[] encoded = sender.sent[0];
            Check(encoded.Length == 64 && encoded[6] == ProtocolRevision, "hello size and existing byte");
            Check(BitConverter.ToInt32(encoded, 60) == WireProtocol.CompatibilityRevision, "hello compatibility suffix");
            Check(new Guid(Copy(encoded, 8, 16)) == sender.participantId && new Guid(Copy(encoded, 24, 16)) == sender.connectionProcessId
                && new Guid(Copy(encoded, 44, 16)) == sender.admissionAttemptId, "hello identity fields preserved");
            Check(HelloIngress(encoded), "new hello reaches current gate");
            Check(!LegacyHelloIngress(encoded), "new hello cannot reach old host gate");
            EtgMultiplayerPlugin same = Host(encoded);
            Check(same.contentManifestMatches == 1 && same.sent.Count == 1 && same.sent[0][4] == MsgSlotAssign, "same compatibility and content admit identity");
            foreach (int size in new[] { 40, 44, 60 })
            {
                byte[] old = Hello(0x12345678u, 255, size, ProtocolRevision);
                Check(HelloIngress(old), "legacy shape reaches refusal " + size);
                if (size == 60) Check(LegacyHelloIngress(old), "legacy hello input is valid for old host");
                EtgMultiplayerPlugin refused = Host(old);
                Check(refused.protocolMismatchRejects == 1 && refused.contentManifestMatches == 0
                    && refused.sent.Count == 1 && refused.sent[0][6] == RejectReasonProtocol, "legacy host refusal " + size);
            }
            foreach (int foreign in new[] { 0, WireProtocol.CompatibilityRevision - 2, WireProtocol.CompatibilityRevision - 1, WireProtocol.CompatibilityRevision + 1 })
            {
                EtgMultiplayerPlugin refused = Host(Hello(0x12345678u, foreign, 64, ProtocolRevision));
                Check(refused.protocolMismatchRejects == 1 && refused.contentManifestMatches == 0, "foreign compatibility refused " + foreign);
            }
            EtgMultiplayerPlugin prior = Host(Hello(0x12345678u, WireProtocol.CompatibilityRevision, 64, (byte)(ProtocolRevision - 1)));
            Check(prior.protocolMismatchRejects == 1 && prior.contentManifestMatches == 0, "old wire still refused");
            EtgMultiplayerPlugin content = Host(Hello(7u, WireProtocol.CompatibilityRevision, 64, ProtocolRevision));
            Check(content.contentManifestRejections == 1 && content.contentManifestMatches == 0
                && content.sent[0][6] == RejectReasonContentManifest, "content refusal preserved");
            EtgMultiplayerPlugin deferred = new EtgMultiplayerPlugin(); deferred.localContent = 0;
            deferred.HandleParticipantHello(encoded, new PeerHandle());
            Check(deferred.contentManifestDeferred == 1 && deferred.contentManifestMatches == 0 && deferred.sent.Count == 0, "content not ready defers");
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(); client.IsClient = true;
            client.HandleParticipantHello(encoded, new PeerHandle());
            Check(client.contentManifestMatches == 0 && client.sent.Count == 0, "client role does not admit");
            Peer peer = new Peer { assignedSlot = 2 };
            byte[] assigned = sender.BuildSlotAssignment(peer);
            Check(assigned.Length == 52 && assigned[7] == ProtocolRevision && BitConverter.ToInt32(assigned, 48) == WireProtocol.CompatibilityRevision, "assignment suffix built by product");
            Check(TeamEntryWire.Valid(assigned, ProtocolRevision), "new assignment accepts same compatibility");
            Check(!LegacyAssignmentValid(assigned, ProtocolRevision), "old client rejects new assignment length");
            Check(new Guid(Copy(assigned, 8, 16)) == peer.participantId && new Guid(Copy(assigned, 24, 16)) == sender.wireSessionId
                && BitConverter.ToUInt32(assigned, 40) == 17u && assigned[44] == 0, "assignment ownership and wait preserved");
            sender.teamEntryCommitted = true; assigned = sender.BuildSlotAssignment(peer);
            Check(assigned[44] == 1 && TeamEntryWire.Valid(assigned, ProtocolRevision), "entry grant preserved");
            foreach (int foreign in new[] { 0, WireProtocol.CompatibilityRevision - 2, WireProtocol.CompatibilityRevision - 1, WireProtocol.CompatibilityRevision + 1 })
            {
                Array.Copy(BitConverter.GetBytes(foreign), 0, assigned, 48, 4);
                Check(!TeamEntryWire.Valid(assigned, ProtocolRevision), "assignment foreign compatibility " + foreign);
            }
            byte[] legacyAssignment = Copy(assigned, 0, 48);
            Check(LegacyAssignmentValid(legacyAssignment, ProtocolRevision), "legacy assignment input is valid for old client");
            Check(!TeamEntryWire.Valid(legacyAssignment, ProtocolRevision), "new client rejects legacy assignment");
            CatalogHandshake();
            CheckpointHandshake();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
        private static byte[] Copy(byte[] data, int offset, int count) { byte[] copy = new byte[count]; Array.Copy(data, offset, copy, 0, count); return copy; }
    }
}
