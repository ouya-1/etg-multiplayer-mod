using System;
using System.Collections.Generic;
using UnityEngine;

public static class Foyer { public static bool DoMainMenu; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class Peer
        {
            public Guid processIdentity, admissionAttempt, incarnationId;
            public float lastRx, drillRoomRetryAt, rttMs, lastRttSampleAt, nextPingAt;
            public uint drillRoomReplayCursor, drillRoomAcknowledgedCursor, drillRoomReplayCut;
            public uint lastSentStamp, lastPeerStamp, layoutHash, spiceSequence, cloverSequence, superhotSequence;
            public int loadedFloor, layoutFloor, layoutJudgedFloor, rttEchoMisses, environmentInFlight, spiceStage, superhotFloor;
            public bool contentVerified, drillRoomReplayStarted, hostResumeRequired, hasClover;
            public object genAuthoritySend;
            public SuperhotSample superhot;
            public readonly List<int> blankLedger = new List<int>(), environmentLedger = new List<int>();
        }

        private struct SuperhotSample { }
        private sealed class AdrenalineRoomState
        { public readonly Dictionary<uint, int> RemoteAttempts = new Dictionary<uint, int>(); }
        private sealed class AdmissionBaselineBoundary { public void AbandonPeer(PeerHandle handle) { } }
        private enum TransportKind { None, Udp, Steam }
        private enum LinkState { Idle, Listening, Connecting, Connected }
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly HashSet<Guid> lobbyRemovedIdentities = new HashSet<Guid>();
        private readonly HashSet<ulong> lobbyRemovedSteamIds = new HashSet<ulong>();
        private readonly Dictionary<int, AdrenalineRoomState> adrenalineRooms = new Dictionary<int, AdrenalineRoomState>();
        private readonly HashSet<PeerHandle> pendingTransportRecovery = new HashSet<PeerHandle>();
        private readonly Dictionary<Peer, int> hitHistories = new Dictionary<Peer, int>();
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly List<int> pendingDrillRoomEvents = new List<int>(), pendingEnemyHits = new List<int>();
        private readonly ReliableStreamRegistry blankStreams = new ReliableStreamRegistry();
        private AdmissionBaselineBoundary baselineTransfers;
        private TransportKind activeTransportKind = TransportKind.Udp;
        private LinkState link;
        private string linkError;
        private byte lobbyFoyerMask;
        private int lobbyStage, lobbyLoadMembers, rosterRevision;
        private bool lobbyReturning, lobbyGameplayBegun = true, teamEntryCommitted, contentGateReadyLogged, hasRosterRevision;
        private long protocolMismatchRejects, contentManifestDeferred, contentManifestRejections, contentManifestMatches;
        private long sessionFullRejections, steamUnexpectedPeers;
        private uint admissionContent = 123;
        private bool steamAdmissionAllowed = true;

        private uint LocalContentFingerprint() { return admissionContent; }
        private void NoteContentDeferral(string side) { }
        private ulong SteamIdOfPeer(PeerHandle handle) { return (ulong)handle.id; }
        private bool BindSteamParticipant(PeerHandle handle, Guid identity, int slot) { return steamAdmissionAllowed; }
        private void QueueLobbyRemoval(Guid identity, Guid attempt, PeerHandle endpoint, int slot, bool immediate) { }
        private void CaptureDrillParticipantPosition(Peer peer) { }
        private void ClearLobbyHoldAndResend(int slot) { }
        private void BroadcastRoster() { }
        private bool LobbySeatHeld(int slot) { return false; }
        private void EnsureWireSession() { Require(wireSessionId != Guid.Empty, "Fixture must supply a session."); }
        private void RemoveRemotePlayer(int slot)
        {
            Peer removed;
            remotePlayers.TryGetValue(slot, out removed);
            remotePlayers.Remove(slot);
            RetirePlayerShotPeer(removed);
        }
        private void DiscardHostHitQueue(Peer peer) { }
        private void DiscardHostEnvironmentQueue(Peer peer) { }
        private void DiscardHostBlankQueue(Peer peer) { }
        private void ForgetDeathAckForSlot(int slot) { }
        private void ReleasePeerPoseNamespace(Peer peer) { }
        private void ResetLobbyReadiness() { }
        private void ClearPingSnapshot() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearGhosts() { }
        private void DumpLinkLedger(Peer peer, string reason) { }

        private static EtgMultiplayerPlugin AdmissionHost()
        { return new EtgMultiplayerPlugin { hosting = true, localBinding = 10 }; }

        private static byte[] AdmissionHello(Guid identity, Guid process, Guid attempt, uint content = 123)
        {
            byte[] packet = new byte[ContentManifest.HelloSize];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = 1;
            packet[6] = ProtocolRevision;
            Array.Copy(identity.ToByteArray(), 0, packet, 8, 16);
            Array.Copy(process.ToByteArray(), 0, packet, 24, 16);
            Array.Copy(attempt.ToByteArray(), 0, packet, ContentManifest.HelloAttemptOffset, 16);
            Array.Copy(BitConverter.GetBytes(content), 0, packet, ContentManifest.HelloFingerprintOffset, 4);
            Array.Copy(BitConverter.GetBytes(WireProtocol.CompatibilityRevision), 0, packet, ContentManifest.HelloCompatibilityOffset, 4);
            return packet;
        }

        private Peer AdmitShotRecipient(int endpoint, Peer returning = null)
        {
            Guid identity = returning == null ? Guid.NewGuid() : returning.participantId;
            Guid process = returning == null ? Guid.NewGuid() : returning.processIdentity;
            PeerHandle handle = new PeerHandle(endpoint);
            HandleParticipantHello(AdmissionHello(identity, process, Guid.NewGuid()), handle);
            Peer admitted;
            Require(peers.TryGetValue(handle, out admitted) && admitted.participantId == identity && admitted.originBinding != 0,
                "Actual Hello did not admit and bind the recipient.");
            Transmission assignment = sent.FindLast(delegate(Transmission item) {
                return item.target.Equals(handle) && item.data[4] == MsgSlotAssign;
            });
            Require(assignment != null && TeamEntryWire.Valid(assignment.data, ProtocolRevision)
                && BitConverter.ToUInt32(assignment.data, 40) == admitted.originBinding,
                "Actual assignment did not carry the accepted binding.");
            sent.Clear(); attempts.Clear();
            return admitted;
        }

        private void DisconnectShotRecipient(Peer peer)
        {
            uint binding = peer.originBinding;
            peers.Remove(peer.handle);
            DropConnection(peer.handle, peer, "expired");
            Guid identity, incarnation;
            Require(peer.originBinding == 0 && !originBindings.TryResolve(binding, out identity, out incarnation)
                && participants[peer.participantId] == peer, "Actual DropConnection did not release binding and retain seat.");
            sent.Clear(); attempts.Clear();
        }

        private PlayerShotProductionEntry AdmissionEntry(Projectile projectile)
        { return playerShotProduction[PlayerShotKey(0, localPlayerShots[projectile].frame.id)]; }

        private List<Transmission> ShotPacketsTo(PeerHandle handle)
        {
            return sent.FindAll(delegate(Transmission item) {
                return item.target.Equals(handle) && item.data.Length >= WorldEnvelopeSize + PlayerShotHeaderSize
                    && (item.data[WorldEnvelopeSize + 4] == MsgPlayerShots || item.data[WorldEnvelopeSize + 4] == MsgPlayerShotEnds);
            });
        }

        private static PlayerShotProductionTarget AdmissionTarget(PlayerShotProductionEntry entry, Peer peer)
        { return entry.targets.Find(delegate(PlayerShotProductionTarget target) { return target.slot == peer.assignedSlot; }); }

        private static void RequireAdmissionFrame(EtgMultiplayerPlugin host, PlayerShotProductionEntry entry, Peer peer, float x)
        {
            List<Transmission> packets = host.ShotPacketsTo(peer.handle);
            Require(Frames(packets) == 1 && Ids(packets, MsgPlayerShots).Contains(entry.id), "Accepted recipient missed the live shot birth.");
            byte[] packet = Inner(packets[0].data);
            Require(IsCompletePlayerShotPacket(packet, false), "Producer emitted an invalid birth packet.");
            Require(BitConverter.ToUInt32(packet, PlayerShotSourceOffset) == entry.sampleMillis,
                "Birth used a cached source time.");
            Require(BitConverter.ToSingle(packet, PlayerShotHeaderSize + 12) == x
                && entry.local.frame.position.x == x && entry.observedAt == Time.unscaledTime,
                "Birth did not follow successful current sampling.");
            PlayerShotProductionTarget target = AdmissionTarget(entry, peer);
            Require(target != null && target.birthSent && target.sentVersion == entry.version && target.binding == peer.originBinding,
                "Birth receipt did not belong to the new exact tuple and version.");
        }

        private static void AdvanceAdmissionModel(EtgMultiplayerPlugin host, Projectile projectile, float dt = 0.051f)
        {
            projectile.sprite.transform.position += new Vector3(10 * dt, 0, 0);
            host.Step(dt);
        }

        private static void RunAdmissionModelCase(bool blocked)
        {
            EtgMultiplayerPlugin host = AdmissionHost();
            Peer original = host.AdmitShotRecipient(101);
            Projectile projectile = host.Capture(2);
            projectile.specRigidbody.Velocity = new Vector2(10, 0);
            host.Step();
            AdvanceAdmissionModel(host, projectile);
            AdvanceAdmissionModel(host, projectile);
            PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
            Require(entry.modelLinear && entry.modelWarmupsLeft == 0, "Fixture did not reach model steady state.");
            PlayerShotProductionTarget oldTarget = AdmissionTarget(entry, original);
            LinearShotModel anchor = entry.model;
            float lastSent = entry.modelLastSentAt, oldDue = oldTarget.nextFrameAt;
            uint sentVersion = entry.modelSentVersion, version = entry.version, oldVersion = oldTarget.sentVersion;
            long warmups = host.playerShotModelWarmups, traffic = host.playerShotModelFramesSent;
            Peer newcomer = host.AdmitShotRecipient(102);
            host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
            Require(host.ShotPacketsTo(newcomer.handle).Count == 0, "Admission sent cached state before sampling.");
            host.sendResultForTarget = delegate(PeerHandle handle) { return blocked && handle.Equals(newcomer.handle) ? SendResult.WouldBlock : SendResult.Sent; };
            AdvanceAdmissionModel(host, projectile);
            Require(entry.version > version && entry.sendDecision == PlayerShotSendDecision.None, "None control did not cross a fresh version.");
            PlayerShotProductionTarget target = AdmissionTarget(entry, newcomer);
            Require(target != null && !ReferenceEquals(target, oldTarget), "No independent accepted-recipient target.");
            if (blocked)
            {
                Require(!target.birthSent && target.sentVersion == 0 && host.playerShotModelFramesSent == traffic,
                    "WouldBlock recorded birth or successful model traffic.");
                Require(entry.modelLastSentAt == lastSent && entry.modelSentVersion == sentVersion
                    && entry.modelWarmupsLeft == 0 && entry.model.time == anchor.time && entry.model.x == anchor.x
                    && host.playerShotModelWarmups == warmups && oldTarget.sentVersion == oldVersion && oldTarget.nextFrameAt == oldDue,
                    "WouldBlock changed shared model state or another recipient's receipt.");
                Require(host.attempts.Exists(delegate(Transmission item) { return item.target.Equals(newcomer.handle) && item.result == SendResult.WouldBlock; }),
                    "WouldBlock control did not reach the real Flush send.");
                host.sendResultForTarget = null;
                for (int sample = 0; sample < 4; sample++) AdvanceAdmissionModel(host, projectile);
                Require(!target.birthSent && entry.sendDecision == PlayerShotSendDecision.Keepalive
                    && host.ShotPacketsTo(original.handle).Count == 1,
                    "Original recipient did not retain its own keepalive schedule during the blocked birth.");
                anchor = entry.model; lastSent = entry.modelLastSentAt; sentVersion = entry.modelSentVersion;
                oldDue = oldTarget.nextFrameAt; oldVersion = oldTarget.sentVersion;
                traffic = host.playerShotModelFramesSent;
                host.sent.Clear();
                AdvanceAdmissionModel(host, projectile);
                Require(entry.sendDecision == PlayerShotSendDecision.None, "Retry did not remain a fresh None sample.");
            }
            RequireAdmissionFrame(host, entry, newcomer, projectile.sprite.transform.position.x);
            Require(host.ShotPacketsTo(original.handle).Count == 0 && ReferenceEquals(oldTarget, AdmissionTarget(entry, original))
                && oldTarget.nextFrameAt == oldDue && oldTarget.sentVersion == oldVersion, "Birth changed the original recipient receipt.");
            Require(entry.modelLastSentAt == lastSent && entry.modelSentVersion == sentVersion && entry.modelWarmupsLeft == 0
                && entry.model.time == anchor.time && entry.model.x == anchor.x && entry.model.y == anchor.y
                && entry.model.z == anchor.z && entry.model.vx == anchor.vx && entry.model.vy == anchor.vy
                && host.playerShotModelWarmups == warmups && host.playerShotModelFramesSent == traffic + 1,
                "Birth-only send changed shared model anchor, warmup, lastSent or traffic accounting.");
        }

        static partial void RunPlayerShotAdmissionTests()
        {
            Case("admission1051-late-join-fresh-birth", delegate {
                EtgMultiplayerPlugin host = AdmissionHost();
                Projectile projectile = host.Capture(2); host.Step();
                PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                Peer peer = host.AdmitShotRecipient(101);
                host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
                Require(host.ShotPacketsTo(peer.handle).Count == 0, "Hello sent a cached record.");
                projectile.sprite.transform.position = new Vector3(17, 3, 4); host.Step();
                RequireAdmissionFrame(host, entry, peer, 17);
            });
            Case("admission1051-reconnect-new-binding", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer peer = host.AdmitShotRecipient(101);
                Projectile projectile = host.Capture(2); host.Step();
                PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                PlayerShotProductionTarget oldTarget = AdmissionTarget(entry, peer);
                host.DisconnectShotRecipient(peer); host.Step();
                Require(oldTarget.retired, "Old target was not fenced after disconnect.");
                uint binding = oldTarget.binding;
                host.AdmitShotRecipient(111, peer);
                Require(peer.originBinding != binding, "Reconnect did not get a new binding.");
                host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
                Require(host.ShotPacketsTo(peer.handle).Count == 0, "Reconnect borrowed cached state.");
                projectile.sprite.transform.position = new Vector3(19, 3, 4); host.Step();
                RequireAdmissionFrame(host, entry, peer, 19);
                Require(entry.targets.Count == 1 && !ReferenceEquals(oldTarget, AdmissionTarget(entry, peer)), "Reconnect accumulated or reused mutable targets.");
                for (int repeat = 0; repeat < 3; repeat++)
                {
                    host.DisconnectShotRecipient(peer); host.AdmitShotRecipient(112 + repeat, peer); host.Step();
                    Require(entry.targets.Count == 1 && AdmissionTarget(entry, peer).birthSent, "Repeated reconnect accumulated targets.");
                }
            });
            Case("admission1051-hello-before-context", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer peer = host.AdmitShotRecipient(101);
                Require(host.playerShotProductionContext == null, "Hello unexpectedly created production context.");
                System.Reflection.FieldInfo registrations = typeof(EtgMultiplayerPlugin).GetField("playerShotAcceptedRecipients",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                object accepted = registrations == null ? null : ((Array)registrations.GetValue(host)).GetValue(peer.assignedSlot - 1);
                if (registrations != null) Require(accepted != null, "Hello did not register before first production context.");
                Projectile projectile = host.Capture(2); host.Step();
                if (registrations != null)
                    Require(ReferenceEquals(accepted, ((Array)registrations.GetValue(host)).GetValue(peer.assignedSlot - 1)),
                        "First Prepare cleared the accepted recipient registration.");
                RequireAdmissionFrame(host, host.AdmissionEntry(projectile), peer, 2);
            });
            Case("admission1051-periodic-hello-keeps-receipt", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer peer = host.AdmitShotRecipient(101);
                Projectile projectile = host.Capture(2); host.Step();
                PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                PlayerShotProductionTarget target = AdmissionTarget(entry, peer);
                uint binding = peer.originBinding, version = target.sentVersion;
                float due = target.nextFrameAt;
                host.HandleParticipantHello(AdmissionHello(peer.participantId, peer.processIdentity, peer.admissionAttempt), peer.handle);
                host.sent.Clear(); host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
                Require(peer.originBinding == binding && ReferenceEquals(target, AdmissionTarget(entry, peer))
                    && target.birthSent && target.sentVersion == version && target.nextFrameAt == due && host.sent.Count == 0,
                    "Same-tuple Hello reset or resent birth.");
                host.Step();
                Require(ReferenceEquals(target, AdmissionTarget(entry, peer)) && target.birthSent,
                    "Fresh sampling replaced the existing same-tuple receipt.");
            });
            Case("admission1051-independent-entry-targets", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Projectile first = host.Capture(2), second = host.Capture(3); host.Step();
                Peer peer = host.AdmitShotRecipient(101); host.Step();
                PlayerShotProductionTarget firstTarget = AdmissionTarget(host.AdmissionEntry(first), peer);
                PlayerShotProductionTarget secondTarget = AdmissionTarget(host.AdmissionEntry(second), peer);
                Require(firstTarget != null && secondTarget != null && !ReferenceEquals(firstTarget, secondTarget)
                    && firstTarget.birthSent && secondTarget.birthSent && Frames(host.ShotPacketsTo(peer.handle)) == 2,
                    "Live entries did not receive independent target receipts.");
            });
            Case("admission1051-model-none-fresh-birth", delegate { RunAdmissionModelCase(false); });
            Case("admission1051-model-none-wouldblock-retry", delegate { RunAdmissionModelCase(true); });
            foreach (string ending in new[] { "ended", "inactive", "invalid", "owner" })
            {
                string mode = ending;
                Case("admission1051-before-sample-" + mode, delegate {
                    EtgMultiplayerPlugin host = AdmissionHost(); Projectile projectile = host.Capture(2); host.Step();
                    PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                    Peer peer = host.AdmitShotRecipient(101);
                    if (mode == "ended") host.ForgetLocalPlayerShot(projectile);
                    if (mode == "inactive") projectile.gameObject.activeInHierarchy = false;
                    if (mode == "invalid") projectile.sprite.transform.position = new Vector3(float.NaN, 0, 0);
                    if (mode == "owner") projectile.SetOwnerWithoutNotification(new AIActor());
                    host.Step(); host.Step(PlayerShotReplayWindow + 0.051f);
                    Require(entry.targets.Count == 0 && host.ShotPacketsTo(peer.handle).Count == 0,
                        "Ended or invalid local entry acquired a recipient from cached state.");
                });
            }
            foreach (string mutation in new[] { "binding", "generation", "peer", "handle", "participant", "slot" })
            {
                string field = mutation;
                Case("admission1051-unaccepted-" + field, delegate {
                    EtgMultiplayerPlugin host = AdmissionHost(); Peer peer = host.AdmitShotRecipient(101);
                    Projectile projectile = host.Capture(2); host.Step();
                    PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                    PlayerShotProductionTarget target = AdmissionTarget(entry, peer);
                    if (field == "binding") peer.originBinding++;
                    if (field == "generation") peer.connectionGeneration++;
                    if (field == "participant") peer.participantId = Guid.NewGuid();
                    if (field == "slot") peer.assignedSlot = 2;
                    if (field == "handle") { host.peers.Remove(peer.handle); peer.handle = new PeerHandle(111); host.peers[peer.handle] = peer; }
                    if (field == "peer")
                    {
                        Peer replacement = Member(peer.assignedSlot, peer.originBinding);
                        replacement.participantId = peer.participantId;
                        replacement.connectionGeneration = peer.connectionGeneration;
                        host.peers[peer.handle] = replacement;
                    }
                    host.sent.Clear(); projectile.sprite.transform.position = new Vector3(12, 3, 4); host.Step();
                    Require(target.retired && entry.targets.Count == 1 && host.sent.Count == 0,
                        "Fresh Step authorized an unaccepted tuple mutation.");
                });
            }
            Case("admission1051-rejected-hello", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Projectile projectile = host.Capture(2); host.Step();
                PeerHandle handle = new PeerHandle(101);
                host.HandleParticipantHello(AdmissionHello(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 999), handle);
                Require(host.contentManifestRejections == 1 && !host.peers.ContainsKey(handle), "Content rejection control failed.");
                host.sent.Clear(); host.Step();
                Require(host.AdmissionEntry(projectile).targets.Count == 0 && host.sent.Count == 0, "Rejected Hello authorized birth.");
            });
            Case("admission1051-protocol-rejected-hello", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Projectile projectile = host.Capture(2); host.Step();
                byte[] packet = AdmissionHello(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
                packet[ContentManifest.HelloCompatibilityOffset] ^= 1;
                host.HandleParticipantHello(packet, new PeerHandle(101));
                Require(host.protocolMismatchRejects == 1 && host.peers.Count == 0, "Protocol rejection control failed.");
                host.sent.Clear(); host.Step();
                Require(host.AdmissionEntry(projectile).targets.Count == 0 && host.sent.Count == 0, "Protocol rejection authorized birth.");
            });
            Case("admission1051-steam-rejected-hello", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); host.activeTransportKind = TransportKind.Steam;
                host.steamAdmissionAllowed = false;
                Projectile projectile = host.Capture(2); host.Step();
                host.HandleParticipantHello(AdmissionHello(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), new PeerHandle(101));
                Require(host.steamUnexpectedPeers == 1 && host.peers.Count == 0, "Steam roster rejection control failed.");
                host.sent.Clear(); host.Step();
                Require(host.AdmissionEntry(projectile).targets.Count == 0 && host.sent.Count == 0, "Steam rejection authorized birth.");
            });
            Case("admission1051-assignment-without-hello", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Projectile projectile = host.Capture(2); host.Step();
                Peer peer = Member(1, 0); host.peers[peer.handle] = peer;
                byte[] assignment = host.BuildSlotAssignment(peer);
                Require(peer.originBinding != 0 && TeamEntryWire.Valid(assignment, ProtocolRevision), "Direct assignment control failed.");
                host.Step();
                Require(host.AdmissionEntry(projectile).targets.Count == 0 && host.ShotPacketsTo(peer.handle).Count == 0,
                    "Generic assignment or binding authorized an existing shot without accepted Hello.");
            });
            Case("admission1051-steam-accepted-birth", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); host.activeTransportKind = TransportKind.Steam;
                Projectile projectile = host.Capture(2); host.Step();
                Peer peer = host.AdmitShotRecipient(101); host.Step();
                RequireAdmissionFrame(host, host.AdmissionEntry(projectile), peer, 2);
            });
#if PLAYER_SHOT_RELAY
            RunPlayerShotRelayTests();
#else
            Case("admission1051-relay-unchanged", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                Relay(host, packet); host.Step();
                PlayerShotProductionEntry entry = host.playerShotProduction[PlayerShotKey(1, 1)];
                Peer old = host.peers[new PeerHandle(102)];
                host.participants[old.participantId] = old; old.processIdentity = Guid.NewGuid();
                host.DisconnectShotRecipient(old); host.AdmitShotRecipient(112, old);
                uint version = entry.version;
                Array.Copy(BitConverter.GetBytes(2u), 0, packet, 8, 4); Relay(host, packet); host.Step();
                Require(entry.version > version && host.ShotPacketsTo(new PeerHandle(103)).Count == 1,
                    "Relay control did not consume and forward a fresh source record.");
                Require(host.ShotPacketsTo(old.handle).Count == 0 && entry.targets.Count == 2,
                    "Host-local admission changed relay recipient semantics.");
                Relay(host, Terminal(packet, 3)); host.Step();
                Require(entry.ended && host.ShotPacketsTo(old.handle).Count == 0,
                    "Relay terminal state gained a newly admitted recipient.");
            });
#endif
        }
    }
}
