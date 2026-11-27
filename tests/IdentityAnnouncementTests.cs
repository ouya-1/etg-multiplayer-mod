using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Reconnect pause is not part of this identity/shot projection.
        private readonly IdleWait reconnectWait = new IdleWait();
        private sealed class IdleWait { public byte Slot { get { return 0; } } public void Accept(EtgMultiplayerPlugin p, byte[] packet) { } }
        // These identity-only synthetic poses have their own layout, not the game's pose slot.
        private readonly FixturePoseCopy poseReceiveBuffer = new FixturePoseCopy();
        private class FixturePoseCopy { public byte[] Rent(int size) { return new byte[size]; } public void Return(byte[] data) {} }
        // These branches are not identity/roster/shot behavior. Unexpected
        // dispatch into one fails the fixture instead of simulating its result.
        private const byte MsgRestartFoyer = 0x0A, MsgCheckpoint = 0x0C,
            MsgRecoveryHandshake = 0x0D, MsgFloorReady = 0x0E, MsgLobbyReady = 0xA5,
            MsgLobbyState = 0xA6, MsgLobbyAck = 0xA7, MsgLobbyName = 0xA8,
            MsgLobbyFoyerReady = 0xA9, MsgLobbyGameplayBegin = 0xAA, MsgLobbyKick = 0xAB,
            RejectReasonRemoved = 5;
        private enum TransportKind { Udp, Steam }
        private enum LinkState { Connecting, Connected }
        private sealed class FixtureHistory
        {
            public void Add(float x, float y, float time, uint sequence) { Outside(); }
        }
        private static class PositionSampleHistory
        {
            public static bool IsSeqNewer(uint candidate, uint previous)
            { return unchecked((int)(candidate - previous)) > 0; }
        }
        private sealed partial class Peer
        {
            public Guid participantId;
            public byte claimedSlot, charIdentity, clipIndex, clipFrame;
            public bool contentVerified, hasIdentity, hasPos, hasPoseSeq, flipX;
            public bool remoteBodyHidden, remoteStealthed, remoteAltCostume;
            public uint poseSeq;
            public Vector2 velocity;
            public Vector3 netPos, prevNetPos, lastPos;
            public float rttMs, lastPacketTime, poseUpdatedAt, sprLocalX;
            public ushort floor;
            public readonly FixtureHistory history = new FixtureHistory();
        }
        private Guid participantId;
        private double currentDatagramQueueDelay, pendingDatagramQueueDelay;
        private bool localSessionLeftNatively, clientTeamEntryGranted, clientHostResumeRequired;
        private bool clientRecoveryRequired, fixtureRemoved, fixtureSteamAuthorized = true;
        private uint clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch;
        private uint clientReadyAdvertisedEpoch;
        private int clientReadyAdvertisedFloor;
        private uint localOriginBinding;
        private object pendingClientJournal;
        private byte lastSentIdentity;
        private float sinceLastRx;
        private string linkError;
        private LinkState link;
        private TransportKind activeTransportKind;
        private long nativeLeaveIgnoredPackets, srcMismatch, srcMismatchChunk, unwrappedWorldDrops;
        private long unwrappedGoopChunkDrops, unwrappedGoopBeginDrops, unwrappedGoopEndDrops;
        private long contentManifestRejectsReceived, contentManifestRejections, sessionFullRejections;
        private long characterIdentityRejects, poseOriginRejects, barePoseRejects, heartbeatCountAbsent;
        private long stalePlayerStateRejects, positionPacketsIn, envelopedPosePacketsIn, envelopeOriginRejects;
        private int appliedPoses, lobbyResets, identityLogs;
        private Action onLobbyReset, onIdentityLog;
        private static void Outside() { throw new InvalidOperationException("Outside identity fixture."); }
        private static byte InnerMessageType(byte[] data) { return data[4]; }
        private static byte InnerTypeOf(byte[] data) { return data[4]; }
        private static int ChannelIdOf(byte[] data) { return 0; }
        private static bool IsWorldPayload(byte type)
        { return WireProtocol.ScopeOf(type) != WireProtocol.ScopeControl; }
        private static bool IsCompletePacket(byte[] data)
        {
            if (data == null || data.Length < 8) return false;
            if (data[4] == MsgIdentity || data[4] == MsgRoster || data[4] == MsgHeartbeat)
                return IdentityControlShape(data);
            if (data[4] == MsgWorldEnvelope) return data.Length >= WorldEnvelopeSize + 8;
            // Pose payload decoding/render history is not part of this fixture.
            if (data[4] == MsgPlayerState) return data.Length == PacketSize;
            Outside();
            return false;
        }
        private void NotePeerDatagramDecoded(Peer peer, byte type, byte channel) { }
        private void HandleRemoteLeave() { Outside(); }
        private void HandleRestartFoyerPacket(byte[] data, PeerHandle from) { Outside(); }
        private void AcceptLobbyRemoval(byte[] data) { Outside(); }
        private uint LocalContentFingerprint() { return 1; }
        private void HandleCheckpointPacket(byte[] data, PeerHandle from) { Outside(); }
        private void HandleRecoveryHandshake(byte[] data, PeerHandle from) { Outside(); }
        private bool AcceptWireSession(Guid session) { Outside(); return false; }
        private void RotateLocalIncarnation(string reason) { Outside(); }
        private uint blankTransactionCounter;
        private void ResetRemotePoseState(string reason) { Outside(); }
        private void BeginRecoveryBarrier(string reason, int stage) { Outside(); }
        private void AcceptLobbyState(byte[] data) { Outside(); }
        private void AcceptLobbyGameplayBegin(byte[] data) { Outside(); }
        private void AcceptLobbyKick(byte[] data) { Outside(); }
        private bool HandleRemovedPeerPacket(byte[] data, PeerHandle from) { return fixtureRemoved; }
        private bool SteamPacketAuthorized(ulong id, byte[] data) { return fixtureSteamAuthorized; }
        private ulong SteamIdOfPeer(PeerHandle peer) { return (ulong)peer.id; }
        private void HandleParticipantHello(byte[] data, PeerHandle from) { Outside(); }
        private void AcceptLobbyReady(byte[] data, PeerHandle from) { Outside(); }
        private void AcceptLobbyAck(byte[] data, PeerHandle from) { Outside(); }
        private void AcceptLobbyName(byte[] data, PeerHandle from) { Outside(); }
        private void AcceptFoyerReady(byte[] data, PeerHandle from) { Outside(); }
        private void HandleFloorReady(byte[] data, PeerHandle from) { Outside(); }
        private void HandlePeerLeaveRequest(PeerHandle from) { Outside(); }
        private int NextFreeSlot() { Outside(); return 0; }
        private byte[] BuildSlotAssignment(Peer peer)
        { return BuildPacket(MsgSlotAssign, (byte)peer.assignedSlot, Vector3.zero); }
        private static bool HasHeartbeatDatagramCount(byte[] data) { return data.Length >= 28; }
        private static bool HasHeartbeatPing(byte[] data) { return data.Length >= 36; }
        private static uint NowStampMs() { return (uint)(Time.unscaledTime * 1000f); }
        private void NotePeerDatagramsSent(Peer peer, uint count, uint epoch) { }
        private void NoteHeartbeatPing(Peer peer, uint sent, uint echo, uint now) { }
        private void PromptHeartbeatReply(PeerHandle origin, Peer peer) { }
        private void NotePingReport(byte[] data, int offset) { }
        private float SampleArrivalTime() { return Time.unscaledTime - (float)currentDatagramQueueDelay; }
        private void ResetLobbyReadiness()
        { lobbyResets++; if (onLobbyReset != null) onLobbyReset(); }
        private void BindPeerOrigin(Peer peer) { peer.originBinding = 11; }
        private void ApplyRemotePose(byte[] data, Peer peer, PeerHandle source, uint binding)
        { peer.hasPos = true; appliedPoses++; }
        private void RelayRemotePose(byte[] data, int slot, PeerHandle source, uint binding, ushort floor) { }

        private static Guid Participant(int slot)
        { return new Guid(slot + 1, 2, 3, new byte[] { 4, 5, 6, 7, 8, 9, 10, 11 }); }
        private static EtgMultiplayerPlugin IdentityHost()
        {
            EtgMultiplayerPlugin p = Host();
            p.participantId = Participant(0);
            p.localOriginBinding = p.localBinding;
            foreach (Peer peer in p.peers.Values)
            { peer.participantId = Participant(peer.assignedSlot); peer.contentVerified = true; }
            return p;
        }
        private static EtgMultiplayerPlugin IdentityClient(int slot)
        {
            EtgMultiplayerPlugin p = Client(slot);
            p.participantId = Participant(slot);
            p.localOriginBinding = p.localBinding;
            p.peers[p.manualPeer] = Member(0, 10);
            p.peers[p.manualPeer].participantId = Participant(0);
            p.peers[p.manualPeer].contentVerified = true;
            p.remotePlayers.Clear();
            return p;
        }
        private static byte[] RosterPacket(EtgMultiplayerPlugin host, int mask, uint revision)
        {
            host.rosterRevision = revision;
            host.sent.Clear();
            host.BroadcastRoster();
            byte[] packet = (byte[])host.sent[0].data.Clone();
            packet[6] = (byte)mask;
            return packet;
        }
        private static void Roster(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, int mask, uint revision)
        { client.HandlePacket(RosterPacket(host, mask, revision), client.manualPeer); }
        private byte[] Identity(int slot, byte character)
        { return BuildIdentityPacket(slot, character, Participant(slot)); }
        private static bool Known(EtgMultiplayerPlugin p, int slot, byte character, uint binding)
        {
            Peer peer;
            return p.remotePlayers.TryGetValue(slot, out peer) && peer.hasIdentity
                && peer.charIdentity == character && peer.originBinding == binding
                && peer.participantId == Participant(slot);
        }
        private static bool Unknown(EtgMultiplayerPlugin p, int slot)
        { Peer peer; return !p.remotePlayers.TryGetValue(slot, out peer) || !peer.hasIdentity; }
        private static int IdentityRelays(EtgMultiplayerPlugin p)
        {
            int count = 0;
            foreach (Sent item in p.sent) if (item.data != null && item.data[4] == MsgIdentity) count++;
            return count;
        }
        private static byte[] U32(byte[] original, int offset, uint value)
        {
            byte[] result = (byte[])original.Clone();
            if (result.Length >= offset + 4) Array.Copy(BitConverter.GetBytes(value), 0, result, offset, 4);
            return result;
        }
        private static byte[] GuidAt(byte[] original, int offset, Guid value)
        {
            byte[] result = (byte[])original.Clone();
            if (result.Length >= offset + 16) Array.Copy(value.ToByteArray(), 0, result, offset, 16);
            return result;
        }
        private static byte[] Character(byte[] original, byte value)
        { byte[] result = (byte[])original.Clone(); result[6] = value; return result; }
        private static void IdentityProducerChecks()
        {
            EtgMultiplayerPlugin host = IdentityHost(), owner = IdentityClient(1), observer = IdentityClient(2);
            Roster(host, observer, 15, 1);
            byte[] packet = owner.Identity(1, 2);
            Check(packet != null && BitConverter.ToUInt32(packet, 24) == 11, "client producer uses its granted local binding");
            Check(packet != null && packet.Length == 56, "identity producer has exact namespace and sequence layout");
            Check(packet != null && packet.Length == 56 && ReadParticipantId(packet, 28) == owner.wireSessionId,
                "identity producer carries wire session");
            Check(packet != null && packet.Length == 56 && BitConverter.ToUInt32(packet, 44) == owner.sessionEpoch
                && BitConverter.ToUInt32(packet, 48) != 0, "identity producer carries epoch and nonzero sequence");
            host.HandlePacket(packet, new PeerHandle(101));
            Check(Known(host, 1, 2, 11), "owner producer passes host identity admission");
            byte[] announced = host.Identity(1, 2);
            observer.HandlePacket(announced, observer.manualPeer);
            Check(Known(observer, 1, 2, 11), "host producer passes client identity admission");
            Check(host.Identity(0, 3) != null, "host identity producer remains available");
            owner.localBinding = owner.localOriginBinding = 0;
            Check(owner.Identity(1, 2) == null, "identity producer refuses missing local binding");
            owner = IdentityClient(1);
            owner.wireSessionId = Guid.Empty;
            Check(owner.Identity(1, 2) == null, "identity producer refuses missing wire session");
        }
        private static void IdentityOrderingChecks()
        {
            EtgMultiplayerPlugin host = IdentityHost(), observer = IdentityClient(2);
            Roster(host, observer, 15, 1);
            byte[] older = host.Identity(1, 2), newer = host.Identity(1, 3);
            observer.HandlePacket(newer, observer.manualPeer);
            observer.HandlePacket(older, observer.manualPeer);
            Check(Known(observer, 1, 3, 11), "older character announcement cannot roll identity back");
            observer.HandlePacket(Character(newer, 4), observer.manualPeer);
            Check(Known(observer, 1, 3, 11), "conflicting duplicate identity cannot change character");
            Peer admitted = observer.remotePlayers[1];
            admitted.lastRx = 3f;
            observer.HandlePacket(newer, observer.manualPeer);
            Check(ReferenceEquals(observer.remotePlayers[1], admitted) && admitted.lastRx == 3f,
                "exact duplicate identity is side-effect free");
            older = host.Identity(1, 5);
            observer.wireSessionId = Guid.NewGuid();
            observer.HandlePacket(older, observer.manualPeer);
            Check(Known(observer, 1, 3, 11), "old wire identity cannot mutate current player");
            Check(observer.hasRosterRevision && observer.lastRosterRevision == 1,
                "rejected wire identity cannot clear the accepted roster");
            observer.wireSessionId = host.wireSessionId;
            observer.sessionEpoch++;
            observer.HandlePacket(older, observer.manualPeer);
            Check(Known(observer, 1, 3, 11), "old epoch identity cannot mutate current player");
            observer.sessionEpoch = host.sessionEpoch;
            observer.myFloor++;
            observer.HandlePacket(host.Identity(1, 6), observer.manualPeer);
            Check(Known(observer, 1, 6, 11), "identity remains run scoped across a floor transition");
            observer.HandlePacket(host.Identity(1, 7), new PeerHandle(999));
            Check(Known(observer, 1, 6, 11), "identity only accepts the configured host endpoint");
            observer.HandlePacket(GuidAt(host.Identity(1, 7), 8, Participant(3)), observer.manualPeer);
            Check(Known(observer, 1, 6, 11), "same binding cannot name a different participant");
        }
        private static void IdentityAdmissionChecks()
        {
            foreach (string fault in new[] { "participant", "binding", "zero-binding", "content", "recovery",
                "transport", "removed", "steam", "wire", "epoch" })
            {
                EtgMultiplayerPlugin host = IdentityHost(), owner = IdentityClient(1);
                byte[] packet = owner.Identity(1, 2);
                Peer source = host.peers[new PeerHandle(101)];
                if (fault == "participant") packet = GuidAt(packet, 8, Participant(3));
                if (fault == "binding") packet = U32(packet, 24, 99);
                if (fault == "zero-binding") packet = U32(packet, 24, 0);
                if (fault == "content") source.contentVerified = false;
                if (fault == "recovery") source.recoveryRequired = true;
                if (fault == "transport") source.transportRecoveryPending = true;
                if (fault == "removed") host.fixtureRemoved = true;
                if (fault == "steam") { host.activeTransportKind = TransportKind.Steam; host.fixtureSteamAuthorized = false; }
                if (fault == "wire") host.wireSessionId = Guid.NewGuid();
                if (fault == "epoch") host.sessionEpoch++;
                host.HandlePacket(packet, source.handle);
                Check(Unknown(host, 1) && IdentityRelays(host) == 0, "host rejects identity " + fault + " before apply or relay");
            }
            EtgMultiplayerPlugin canonical = IdentityHost(), sender = IdentityClient(1);
            byte[] forgedSlot = sender.Identity(1, 2);
            forgedSlot[5] = 3;
            canonical.HandlePacket(forgedSlot, new PeerHandle(101));
            Check(Known(canonical, 1, 2, 11) && Unknown(canonical, 3), "host canonicalizes identity slot from accepted connection");
        }
        private static void IdentityRetirementChecks()
        {
            EtgMultiplayerPlugin host = IdentityHost(), observer = IdentityClient(2), owner = IdentityClient(1);
            Roster(host, observer, 15, 1);
            Roster(host, owner, 15, 1);
            owner.HandlePacket(host.Identity(0, 1), owner.manualPeer);
            byte[] oldIdentity = host.Identity(1, 2);
            observer.HandlePacket(oldIdentity, observer.manualPeer);
            byte[] oldShot = owner.Frame(1);
            observer.HandlePacket(oldShot, observer.manualPeer);
            Check(observer.teammateShots.Count == 1, "accepted identity can own a relayed shot");
            Roster(host, observer, 13, 2);
            observer.HandlePacket(oldIdentity, observer.manualPeer);
            observer.HandlePacket(oldShot, observer.manualPeer);
            Check(Unknown(observer, 1) && observer.teammateShots.Count == 0,
                "retired roster member cannot return through old identity and shot");
            Roster(host, observer, 15, 3);
            observer.HandlePacket(oldIdentity, observer.manualPeer);
            Check(Unknown(observer, 1), "reopened seat does not admit its retired identity");
            observer.HandlePacket(host.Identity(1, 2), observer.manualPeer);
            Check(Unknown(observer, 1), "current roster and sequence cannot revive a retired binding");
            host.peers[new PeerHandle(101)].originBinding = 21;
            observer.HandlePacket(host.Identity(1, 3), observer.manualPeer);
            Check(Known(observer, 1, 3, 21), "new incarnation can reclaim reopened seat");
            observer.HandlePacket(host.Identity(3, 4), observer.manualPeer);
            Peer third = observer.remotePlayers[3];
            byte[] staleBinding = U32(host.Identity(1, 5), 24, 11);
            observer.HandlePacket(staleBinding, observer.manualPeer);
            Check(Known(observer, 1, 3, 21) && ReferenceEquals(observer.remotePlayers[3], third),
                "new sequence cannot revive an older binding or disturb another seat");
            Roster(host, observer, 13, 3);
            Check(Known(observer, 1, 3, 21), "conflicting same-revision roster cannot retire an admitted identity");
            byte[] pose = BuildPacket(MsgPlayerState, 1, new Vector3(2, 3, 0));
            byte[] envelope = EnvelopeCodec.Write(pose, WireProtocol.ScopeFloor, 4,
                host.sessionEpoch, host.wireSessionId, 21);
            observer.HandlePacket(envelope, observer.manualPeer);
            Check(observer.appliedPoses == 1, "admitted identity permits its matching pose");
            Roster(host, observer, 13, 4);
            observer.HandlePacket(envelope, observer.manualPeer);
            Check(!observer.remotePlayers.ContainsKey(1) && observer.appliedPoses == 1,
                "retired owner cannot be recreated by a delayed enveloped pose");
            Roster(host, observer, 15, 5);
            observer.HandlePacket(envelope, observer.manualPeer);
            Check(Unknown(observer, 1) && observer.appliedPoses == 1,
                "roster placeholder does not admit a pose before a new identity");
            host = IdentityHost();
            host.HandlePacket(BuildPacket(MsgHeartbeat, 1, Vector3.zero), new PeerHandle(101));
            host.HandlePacket(EnvelopeCodec.Write(pose, WireProtocol.ScopeFloor, 4,
                host.sessionEpoch, host.wireSessionId, 11), new PeerHandle(101));
            Check(Unknown(host, 1) && host.appliedPoses == 0,
                "host heartbeat placeholder cannot admit a pose before identity");
        }
        private static void IdentityFaultChecks()
        {
            foreach (string fault in new[] { "short", "long", "revision", "slot", "character",
                "participant", "binding", "wire", "sequence" })
            {
                EtgMultiplayerPlugin host = IdentityHost(), observer = IdentityClient(2);
                Roster(host, observer, 15, 1);
                byte[] packet = host.Identity(1, 2);
                if (fault == "short") Array.Resize(ref packet, packet.Length - 1);
                if (fault == "long") Array.Resize(ref packet, packet.Length + 1);
                if (fault == "revision") packet[7]--;
                if (fault == "slot") packet[5] = 4;
                if (fault == "character") packet[6] = 255;
                if (fault == "participant") packet = GuidAt(packet, 8, Guid.Empty);
                if (fault == "binding") packet = U32(packet, 24, 0);
                if (fault == "wire") packet = GuidAt(packet, 28, Guid.Empty);
                if (fault == "sequence") packet = U32(packet, 48, 0);
                observer.HandlePacket(packet, observer.manualPeer);
                Check(Unknown(observer, 1), "identity exact shape rejects " + fault);
            }
            EtgMultiplayerPlugin sender = IdentityHost(), client = IdentityClient(2);
            Roster(sender, client, 15, 1);
            byte[] nearWrap = U32(sender.Identity(1, 2), 48, uint.MaxValue - 1);
            byte[] wrapped = U32(sender.Identity(1, 3), 48, 1);
            client.HandlePacket(nearWrap, client.manualPeer);
            client.HandlePacket(wrapped, client.manualPeer);
            client.HandlePacket(Character(nearWrap, 4), client.manualPeer);
            Check(Known(client, 1, 3, 11), "identity sequence wraps without accepting pre-wrap replay");
            sender.peers[new PeerHandle(101)].originBinding = uint.MaxValue;
            client.HandlePacket(sender.Identity(1, 5), client.manualPeer);
            Check(Known(client, 1, 5, uint.MaxValue), "binding exhaustion value is not a wrapped sequence");
            sender.peers[new PeerHandle(101)].originBinding = 1;
            client.HandlePacket(sender.Identity(1, 6), client.manualPeer);
            Check(Known(client, 1, 5, uint.MaxValue), "exhausted binding cannot wrap to an old incarnation");
            sender.peers[new PeerHandle(101)].originBinding = 99;
            client.HandlePacket(sender.Identity(1, 6), client.manualPeer);
            Check(Known(client, 1, 5, uint.MaxValue), "unretired lower binding still cannot replace a newer incarnation");
            sender = IdentityHost();
            sender.Identity(0, 1);
            var counter = typeof(EtgMultiplayerPlugin).GetField("identityAnnouncementSequence",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (counter != null) counter.SetValue(sender, uint.MaxValue);
            byte[] next = sender.Identity(0, 2);
            Check(next != null && next.Length == 56 && BitConverter.ToUInt32(next, 48) == 1,
                "identity producer skips sequence zero on wrap");
            client = IdentityClient(2);
            Roster(sender, client, 15, 1);
            sender.Identity(1, 2); // A lost announcement is not delivered.
            client.HandlePacket(sender.Identity(1, 3), client.manualPeer);
            Check(Known(client, 1, 3, 11), "later identity snapshot recovers a lost first announcement");
            client.HandlePacket(sender.Identity(1, 3), client.manualPeer);
            Check(client.identityLogs == 1, "unchanged periodic identity does not repeat change logging");
            byte[] oldRoster = RosterPacket(sender, 1, 2);
            client.HandlePacket(GuidAt(oldRoster, 24, Guid.NewGuid()), client.manualPeer);
            Check(Known(client, 1, 3, 11) && client.lastRosterRevision == 1,
                "roster from another wire cannot retire a current owner");
            sender.sessionEpoch = client.sessionEpoch = 8;
            Roster(sender, client, 15, 1);
            client.HandlePacket(U32(sender.Identity(1, 4), 48, 1), client.manualPeer);
            Check(Known(client, 1, 4, 11), "new epoch admits the same connection without a stale sequence fence");
            sender = IdentityHost(); client = IdentityClient(2);
            sender.sessionStarted = client.sessionStarted = false;
            Roster(sender, client, 15, 1);
            client.HandlePacket(sender.Identity(1, 2), client.manualPeer);
            Check(Known(client, 1, 2, 11), "lobby identity uses epoch zero without gameplay readiness");
        }
        private static EtgMultiplayerPlugin IdentityObserverWithShot(out EtgMultiplayerPlugin host)
        {
            host = IdentityHost();
            EtgMultiplayerPlugin observer = IdentityClient(2), owner = IdentityClient(1);
            Roster(host, observer, 15, 1);
            Roster(host, owner, 15, 1);
            owner.HandlePacket(host.Identity(0, 1), owner.manualPeer);
            observer.HandlePacket(host.Identity(1, 2), observer.manualPeer);
            observer.HandlePacket(owner.Frame(1), observer.manualPeer);
            observer.TickTeammateShots(0.01f);
            return observer;
        }
        private static void IdentityReentryChecks()
        {
            foreach (string changed in new[] { "wire", "epoch", "local-binding", "local-slot", "host" })
            {
                EtgMultiplayerPlugin host;
                EtgMultiplayerPlugin observer = IdentityObserverWithShot(out host);
                host.peers[new PeerHandle(101)].originBinding = 21;
                byte[] next = host.Identity(1, 3);
                observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject.onDestroy = delegate
                {
                    if (changed == "wire") observer.wireSessionId = Guid.NewGuid();
                    if (changed == "epoch") observer.sessionEpoch++;
                    if (changed == "local-binding") observer.localOriginBinding++;
                    if (changed == "local-slot") observer.mySlot = 3;
                    if (changed == "host")
                    {
                        Peer connection = observer.peers[observer.manualPeer];
                        observer.peers.Remove(observer.manualPeer);
                        observer.manualPeer = connection.handle = new PeerHandle(199);
                        observer.peers[observer.manualPeer] = connection;
                    }
                };
                observer.HandlePacket(next, observer.manualPeer);
                Check(Unknown(observer, 1), "identity replacement cannot cross callback " + changed);
            }
            foreach (bool differentBinding in new[] { false, true })
            {
                EtgMultiplayerPlugin host;
                EtgMultiplayerPlugin observer = IdentityObserverWithShot(out host);
                host.peers[new PeerHandle(101)].originBinding = 21;
                byte[] older = host.Identity(1, 3);
                if (differentBinding) host.peers[new PeerHandle(101)].originBinding = 31;
                byte[] newer = host.Identity(1, 4);
                observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject.onDestroy =
                    delegate { observer.HandlePacket(newer, observer.manualPeer); };
                observer.HandlePacket(older, observer.manualPeer);
                Check(Known(observer, 1, 4, differentBinding ? 31u : 21u),
                    "replacement callback wins with newer " + (differentBinding ? "binding" : "sequence"));
            }
            foreach (bool newWire in new[] { false, true })
            {
                EtgMultiplayerPlugin host;
                EtgMultiplayerPlugin observer = IdentityObserverWithShot(out host);
                observer.HandlePacket(host.Identity(3, 2), observer.manualPeer);
                byte[] removing = RosterPacket(host, 1, 2);
                observer.teammateShots[PlayerShotKey(1, 1)].visual.gameObject.onDestroy = delegate
                {
                    if (newWire) host.wireSessionId = observer.wireSessionId = Guid.NewGuid();
                    Roster(host, observer, 9, 3);
                    observer.HandlePacket(host.Identity(3, 5), observer.manualPeer);
                };
                observer.HandlePacket(removing, observer.manualPeer);
                Check(Known(observer, 3, 5, 13) && observer.lastRosterRevision == 3,
                    "old roster cleanup cannot erase callback roster in " + (newWire ? "new wire" : "same wire"));
            }
            foreach (string changed in new[] { "source", "source-replacement", "recipient", "newer-identity" })
            {
                EtgMultiplayerPlugin host = IdentityHost(), owner = IdentityClient(1);
                host.onSend = delegate
                {
                    host.onSend = null;
                    if (changed == "source") host.peers.Remove(new PeerHandle(101));
                    if (changed == "source-replacement")
                    {
                        Peer replacement = Member(1, 11);
                        replacement.contentVerified = true;
                        replacement.participantId = Participant(1);
                        host.peers[replacement.handle] = replacement;
                    }
                    if (changed == "recipient") host.peers[new PeerHandle(103)] = Member(3, 23);
                    if (changed == "newer-identity") host.HandlePacket(owner.Identity(1, 4), new PeerHandle(101));
                };
                bool completed = true;
                try { host.HandlePacket(owner.Identity(1, 2), new PeerHandle(101)); }
                catch (InvalidOperationException) { completed = false; }
                int oldRelays = 0;
                foreach (Sent sent in host.sent)
                    if (sent.data[4] == MsgIdentity && sent.data[6] == 2) oldRelays++;
                Check(completed && oldRelays == 1, "identity fanout stops on callback " + changed);
            }
            EtgMultiplayerPlugin lobby = IdentityHost(), member = IdentityClient(1);
            lobby.sessionStarted = member.sessionStarted = false;
            lobby.HandlePacket(member.Identity(1, 2), new PeerHandle(101));
            lobby.sent.Clear();
            lobby.onLobbyReset = delegate
            {
                lobby.onLobbyReset = null;
                lobby.HandlePacket(member.Identity(1, 4), new PeerHandle(101));
            };
            lobby.HandlePacket(member.Identity(1, 3), new PeerHandle(101));
            bool staleRelay = false;
            foreach (Sent sent in lobby.sent) if (sent.data[4] == MsgIdentity && sent.data[6] == 3) staleRelay = true;
            Check(Known(lobby, 1, 4, 11) && !staleRelay,
                "lobby reset callback cannot overwrite or relay an older identity");
        }
#if PLAYER_SHOT_PRODUCTION
        private static void IdentityShotProductionChecks()
        {
            EtgMultiplayerPlugin host = IdentityHost(), owner = IdentityClient(1);
            Peer physical = owner.peers[owner.manualPeer];
            physical.originBinding = 0;
            physical.participantId = Guid.Empty;
            Roster(host, owner, 15, 1);
            owner.HandlePacket(host.Identity(0, 1), owner.manualPeer);
            Check(Known(owner, 0, 1, 10) && !ReferenceEquals(physical, owner.remotePlayers[0]),
                "production uses distinct physical and admitted host objects");
            owner.Capture(1);
            owner.sent.Clear();
            Time.unscaledTime += 0.06f;
            owner.TickPlayerShots(0.06f);
            byte[] shot = null;
            foreach (Sent sent in owner.sent)
                if (sent.data.Length > WorldEnvelopeSize && sent.data[WorldEnvelopeSize + 4] == MsgPlayerShots)
                    shot = sent.data;
            Check(shot != null, "actual identity admission reaches the bounded producer scheduler");
            host.HandlePacket(owner.Identity(1, 2), new PeerHandle(101));
            if (shot != null) host.HandlePacket(shot, new PeerHandle(101));
            Check(host.teammateShots.Count == 1,
                "identity-admitted production crosses the actual envelope and host dispatch");
            foreach (string change in new[] { "roster", "identity", "source", "generation" })
            {
                host = IdentityHost();
                owner = IdentityClient(1);
                physical = owner.peers[owner.manualPeer];
                physical.originBinding = 0;
                physical.participantId = Guid.Empty;
                Roster(host, owner, 15, 1);
                owner.HandlePacket(host.Identity(0, 1), owner.manualPeer);
                owner.Capture(1);
                owner.sent.Clear();
                if (change == "roster") Roster(host, owner, 14, 2);
                if (change == "identity") owner.remotePlayers[0] = Member(0, 10);
                if (change == "source") owner.peers[owner.manualPeer] = Member(0, 0);
                if (change == "generation") physical.connectionGeneration++;
                Time.unscaledTime += 0.06f;
                owner.TickPlayerShots(0.06f);
                if (change == "roster")
                    Check(owner.sent.Count > 0, "invalid hostless roster cannot retire admitted production");
                else
                    Check(owner.sent.Count == 0, "actual identity producer retires queued work on " + change);
            }
        }
#endif
        private static int RunIdentityAnnouncements()
        {
            foreach (Action suite in new Action[] { IdentityProducerChecks, IdentityOrderingChecks,
                IdentityAdmissionChecks, IdentityRetirementChecks, IdentityFaultChecks, IdentityReentryChecks
#if PLAYER_SHOT_PRODUCTION
                , IdentityShotProductionChecks
#endif
            })
            {
                try { suite(); }
                catch (Exception ex)
                { Check(false, "unexpected exception in " + suite.Method.Name); Console.WriteLine(ex); }
            }
            Console.WriteLine("IDENTITY-ANNOUNCEMENT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
