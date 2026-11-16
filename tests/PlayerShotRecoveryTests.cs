using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class Peer
        {
            public uint highestPlayerMeshId;
            public int lastDropOperation;
            public object hostResumeSender;
        }

        private sealed class PickupOutcome { public readonly HashSet<Guid> acknowledged = new HashSet<Guid>(); }
        private sealed class PlayerVitals { }
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly Dictionary<int, uint> rescueSequences = new Dictionary<int, uint>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private Guid connectionProcessId;
        private bool clientRecoveryRequired, clientRecoveryApplied, clientHostResumeRequired, clientHostResumeApplied;
        private bool hostFloorLoading, hostContinuationPending;
        private string recoveryHandshakeRejectReason;
        private float recoveryHandshakeRejectTimer;
        private bool ClientRecoveryHandshakeMatches(byte[] packet, PeerHandle source)
        { throw new NotSupportedException("Client recovery completion is outside this fixture."); }
        private void CompleteClientRecoveryHandshake(byte[] packet, PeerHandle source)
        { throw new NotSupportedException("Client recovery completion is outside this fixture."); }
        private void WriteVitalsCoreRecord(byte[] packet, int offset, int slot, PlayerVitals vitals)
        { throw new NotSupportedException("Vitals restoration is outside this fixture."); }
        private void ReplayRecentDeathDescriptors() { }
        private void BeginDrillRoomReplay(Peer peer) { }
        private void RepublishLocalDoctorPresentation() { }
        private void ReplayDoctorPresentation(Peer peer) { }
        private bool GunSoulPeerWorldRecoveryReady(Peer peer) { return true; }

        private static Peer RecoveryRecipient(EtgMultiplayerPlugin host, int endpoint, bool transport)
        {
            Peer peer = host.AdmitShotRecipient(endpoint);
            if (transport)
            {
                peer.transportRecoveryPending = true;
                return peer;
            }
            uint binding = peer.originBinding;
            host.DisconnectShotRecipient(peer);
            host.HandleParticipantHello(AdmissionHello(peer.participantId, Guid.NewGuid(), Guid.NewGuid()), peer.handle);
            Transmission assignment = host.sent.FindLast(delegate(Transmission item) {
                return item.target.Equals(peer.handle) && item.data[4] == MsgSlotAssign;
            });
            Require(peer.recoveryRequired && peer.originBinding != 0 && peer.originBinding != binding
                && assignment != null && assignment.data[6] == 1,
                "Restarted Hello did not establish a recovery recipient.");
            host.sent.Clear(); host.attempts.Clear();
            return peer;
        }

        private static void OpenRecovery(EtgMultiplayerPlugin host, Peer peer)
        {
            PlayerShotProductionTarget accepted = host.playerShotAcceptedRecipients[peer.assignedSlot - 1];
            uint binding = peer.originBinding;
            byte[] request = BuildRecoveryHandshake(1, (byte)peer.assignedSlot, host.sessionEpoch,
                host.hostFloorCounter, peer.processIdentity);
            host.HandleRecoveryHandshake(request, peer.handle);
            Transmission acknowledgement = host.sent.FindLast(delegate(Transmission item) {
                return item.target.Equals(peer.handle) && item.data[4] == MsgRecoveryHandshake;
            });
            Require(!peer.recoveryRequired && peer.originBinding == binding && acknowledgement != null
                && acknowledgement.data[6] == 2
                && ReadParticipantId(acknowledgement.data, RecoveryHandshakeNonceOffset)
                    == ReadParticipantId(request, RecoveryHandshakeNonceOffset)
                && ReferenceEquals(accepted, host.playerShotAcceptedRecipients[peer.assignedSlot - 1]),
                "Actual host recovery handshake changed the accepted tuple or failed to open its gate.");
            host.sent.Clear(); host.attempts.Clear();
        }

        private static void SetRecoveryGate(Peer peer, bool transport)
        {
            if (transport) peer.transportRecoveryPending = true;
            else peer.recoveryRequired = true;
        }

        private static void FinishRecoveryShot(EtgMultiplayerPlugin host, Projectile projectile)
        {
            host.ForgetLocalPlayerShot(projectile);
            projectile.gameObject.activeInHierarchy = false;
        }

        private static void DrainRecoveryTicks(EtgMultiplayerPlugin host)
        {
            for (int tick = 0; tick < 32; tick++) host.Step();
        }

        private static int RunPlayerShotRecoveryTests()
        {
            foreach (bool transportGate in new[] { false, true })
            {
                bool transport = transportGate;
                string gate = transport ? "transport" : "recovery";
                Case("recovery1077-local-capture-" + gate, delegate {
                    EtgMultiplayerPlugin host = AdmissionHost();
                    Peer recipient = RecoveryRecipient(host, 101, transport);
                    Projectile projectile = host.Capture(2);
                    PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                    Require(AdmissionTarget(entry, recipient) == null,
                        "Local capture retained a recovery recipient before birth.");
                    FinishRecoveryShot(host, projectile); DrainRecoveryTicks(host);
                    Require(host.playerShotProduction.Count == 0 && host.playerShotLocalReserved == 0
                        && host.ShotPacketsTo(recipient.handle).Count == 0,
                        "Recipient-free local End retained production capacity or sent gameplay.");
                });
                Case("recovery1077-relay-capture-" + gate, delegate {
                    RelayScenario scenario = new RelayScenario(false);
                    scenario.recipient = RecoveryRecipient(scenario.host, 102, transport);
                    scenario.Accept(scenario.Live());
                    Require(AdmissionTarget(scenario.Entry, scenario.recipient) == null,
                        "Relay capture retained a recovery recipient before birth.");
                    scenario.TerminalPose(); scenario.Accept(scenario.EndPacket()); scenario.host.Step();
                    Require(scenario.host.playerShotProduction.Count == 0 && scenario.ToRecipient().Count == 0,
                        "Recipient-free relay End retained production or sent gameplay.");
                });
                Case("recovery1077-local-live-admission-" + gate, delegate {
                    EtgMultiplayerPlugin host = AdmissionHost(); Projectile projectile = host.Capture(2); host.Step();
                    PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                    Peer recipient = RecoveryRecipient(host, 101, transport);
                    projectile.sprite.transform.position = new Vector3(17, 3, 4); host.Step();
                    Require(AdmissionTarget(entry, recipient) == null,
                        "Fresh local sampling admitted a recovery recipient.");
                    Require(host.ShotPacketsTo(recipient.handle).Count == 0,
                        "Recovery recipient received a local live sample.");
                    if (!transport)
                    {
                        OpenRecovery(host, recipient);
                        host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
                        Require(host.ShotPacketsTo(recipient.handle).Count == 0,
                            "Recovery handshake admitted a cached local sample.");
                        projectile.sprite.transform.position = new Vector3(23, 3, 4); host.Step();
                        RequireAdmissionFrame(host, entry, recipient, 23);
                    }
                });
                Case("recovery1077-relay-live-admission-" + gate, delegate {
                    RelayScenario scenario = new RelayScenario(false); scenario.Accept(scenario.Live());
                    scenario.recipient = RecoveryRecipient(scenario.host, 102, transport);
                    scenario.Accept(scenario.Live(19)); scenario.host.Step();
                    Require(AdmissionTarget(scenario.Entry, scenario.recipient) == null,
                        "Fresh relay ingress admitted a recovery recipient.");
                    Require(scenario.ToRecipient().Count == 0, "Recovery recipient received a relayed live sample.");
                    if (!transport)
                    {
                        OpenRecovery(scenario.host, scenario.recipient); scenario.Flush();
                        Require(scenario.ToRecipient().Count == 0, "Recovery handshake admitted a cached relay record.");
                        scenario.Accept(scenario.Live(25)); scenario.host.Step();
                        Require(Frames(scenario.ToRecipient()) == 1
                            && AdmissionTarget(scenario.Entry, scenario.recipient).birthSent
                            && BitConverter.ToSingle(Inner(scenario.ToRecipient()[0].data), PlayerShotHeaderSize + 12) == 25,
                            "Fresh relay ingress did not admit the recovered recipient without another Hello.");
                    }
                });
                Case("recovery1077-local-unborn-end-" + gate, delegate {
                    EtgMultiplayerPlugin host = AdmissionHost(); Peer recipient = host.AdmitShotRecipient(101);
                    host.sendResult = SendResult.WouldBlock;
                    Projectile projectile = host.Capture(2); host.Step();
                    PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                    PlayerShotProductionTarget target = AdmissionTarget(entry, recipient);
                    Require(target != null && !target.birthSent && host.attempts.Count > 0,
                        "Unborn local setup did not attempt a rejected birth.");
                    SetRecoveryGate(recipient, transport); host.sendResult = SendResult.Sent;
                    FinishRecoveryShot(host, projectile); DrainRecoveryTicks(host);
                    Require(target.retired && host.playerShotProduction.Count == 0 && host.playerShotLocalReserved == 0,
                        "Unborn local End remained reserved behind recovery.");
                    if (!transport)
                    {
                        OpenRecovery(host, recipient); host.Step();
                        Require(host.ShotPacketsTo(recipient.handle).Count == 0,
                            "Recovery completion replayed a retired local terminal.");
                    }
                });
                Case("recovery1077-relay-unborn-end-" + gate, delegate {
                    RelayScenario scenario = new RelayScenario(); scenario.host.sendResult = SendResult.WouldBlock;
                    scenario.Accept(scenario.Live()); scenario.host.Step();
                    PlayerShotProductionTarget target = AdmissionTarget(scenario.Entry, scenario.recipient);
                    Require(target != null && !target.birthSent && scenario.host.attempts.Count > 0,
                        "Unborn relay setup did not attempt a rejected birth.");
                    SetRecoveryGate(scenario.recipient, transport); scenario.host.sendResult = SendResult.Sent;
                    scenario.Accept(scenario.TerminalPose()); scenario.Accept(scenario.EndPacket());
                    DrainRecoveryTicks(scenario.host);
                    Require(target.retired && scenario.host.playerShotProduction.Count == 0,
                        "Unborn relay End remained reserved behind recovery.");
                    if (!transport)
                    {
                        OpenRecovery(scenario.host, scenario.recipient); scenario.host.Step();
                        Require(scenario.ToRecipient().Count == 0, "Recovery completion replayed a retired relay terminal.");
                    }
                });
            }
            Case("recovery1077-local-same-tuple-rejoin", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer healthy = host.AdmitShotRecipient(101);
                Projectile projectile = host.Capture(2);
                projectile.specRigidbody.Velocity = new Vector2(10, 0);
                host.Step(); AdvanceAdmissionModel(host, projectile); AdvanceAdmissionModel(host, projectile);
                PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                PlayerShotProductionTarget healthyTarget = AdmissionTarget(entry, healthy);
                Require(entry.modelLinear && entry.modelHasSentSnapshot && entry.modelWarmupsLeft == 0
                    && healthyTarget.birthSent && host.playerShotModelWarmups == 2,
                    "Recovery None control did not complete normal model warmup for its healthy recipient.");
                Peer recipient = host.AdmitShotRecipient(102);
                host.sendResultForTarget = delegate(PeerHandle handle) {
                    return handle.Equals(recipient.handle) ? SendResult.WouldBlock : SendResult.Sent;
                };
                AdvanceAdmissionModel(host, projectile);
                PlayerShotProductionTarget before = AdmissionTarget(entry, recipient);
                Require(entry.sendDecision == PlayerShotSendDecision.None && before != null && !before.birthSent
                    && host.attempts.Exists(delegate(Transmission item) {
                        return item.target.Equals(recipient.handle) && item.result == SendResult.WouldBlock;
                    }), "Recovery None control did not attempt the unborn recipient through WouldBlock.");
                recipient.recoveryRequired = true; AdvanceAdmissionModel(host, projectile);
                host.sendResultForTarget = null; OpenRecovery(host, recipient);
                host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry> { entry });
                bool sentCached = host.ShotPacketsTo(recipient.handle).Count != 0;
                LinearShotModel anchor = entry.model;
                float lastSent = entry.modelLastSentAt, healthyDue = healthyTarget.nextFrameAt;
                uint version = entry.version, sentVersion = entry.modelSentVersion, healthyVersion = healthyTarget.sentVersion;
                long warmups = host.playerShotModelWarmups, traffic = host.playerShotModelFramesSent;
                host.sent.Clear(); AdvanceAdmissionModel(host, projectile);
                Require(entry.version > version && entry.modelLinear && entry.modelWarmupsLeft == 0
                    && entry.sendDecision == PlayerShotSendDecision.None,
                    "Recovery birth sample did not retain the normal None decision.");
                PlayerShotProductionTarget after = AdmissionTarget(entry, recipient);
                Require(!sentCached && before.retired && !ReferenceEquals(before, after)
                    && after != null && after.birthSent && SamePlayerShotTarget(before, after),
                    "Local recovery did not replace the retired same-tuple target on fresh sampling.");
                RequireAdmissionFrame(host, entry, recipient, projectile.sprite.transform.position.x);
                Require(host.ShotPacketsTo(healthy.handle).Count == 0
                    && ReferenceEquals(healthyTarget, AdmissionTarget(entry, healthy))
                    && healthyTarget.nextFrameAt == healthyDue && healthyTarget.sentVersion == healthyVersion,
                    "Recovery None birth changed the healthy recipient's receipt.");
                Require(entry.modelLastSentAt == lastSent && entry.modelSentVersion == sentVersion
                    && entry.model.time == anchor.time && entry.model.x == anchor.x && entry.model.y == anchor.y
                    && entry.model.z == anchor.z && entry.model.vx == anchor.vx && entry.model.vy == anchor.vy
                    && host.playerShotModelWarmups == warmups && host.playerShotModelFramesSent == traffic + 1,
                    "Recovery None birth changed shared model state or successful traffic accounting.");
            });
            Case("recovery1077-relay-same-tuple-rejoin", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.host.sendResult = SendResult.WouldBlock;
                scenario.Accept(scenario.Live()); scenario.host.Step();
                PlayerShotProductionTarget before = AdmissionTarget(scenario.Entry, scenario.recipient);
                scenario.recipient.recoveryRequired = true; scenario.host.Step();
                scenario.host.sendResult = SendResult.Sent; OpenRecovery(scenario.host, scenario.recipient);
                scenario.Flush(); bool sentCached = scenario.ToRecipient().Count != 0;
                scenario.host.sent.Clear(); scenario.Accept(scenario.Live(29)); scenario.host.Step();
                PlayerShotProductionTarget after = AdmissionTarget(scenario.Entry, scenario.recipient);
                Require(!sentCached && before.retired && !ReferenceEquals(before, after)
                    && after != null && after.birthSent && SamePlayerShotTarget(before, after),
                    "Relay recovery did not replace the retired same-tuple target on fresh ingress.");
                Require(Frames(scenario.ToRecipient()) == 1
                    && BitConverter.ToSingle(Inner(scenario.ToRecipient()[0].data), PlayerShotHeaderSize + 12) == 29,
                    "Relay recovery sent a cached pose instead of the fresh record.");
            });
            Case("recovery1077-born-local-end", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer recipient = host.AdmitShotRecipient(101);
                Projectile projectile = host.Capture(2); host.Step();
                PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                PlayerShotProductionTarget target = AdmissionTarget(entry, recipient);
                Require(target.birthSent, "Local born control did not send birth.");
                recipient.recoveryRequired = true; host.sent.Clear(); FinishRecoveryShot(host, projectile);
                DrainRecoveryTicks(host);
                Require(!target.retired && !target.endSent && host.playerShotProduction.ContainsKey(entry.key)
                    && host.ShotPacketsTo(recipient.handle).Count == 0, "Recovery discarded or sent an already-born local End.");
                OpenRecovery(host, recipient); host.Step();
                Require(target.endSent && ReferenceEquals(target, AdmissionTarget(entry, recipient))
                    && Ids(host.ShotPacketsTo(recipient.handle), MsgPlayerShotEnds).Contains(entry.id),
                    "Already-born local End did not resume after recovery.");
                DrainRecoveryTicks(host);
                Require(host.playerShotProduction.Count == 0, "Successful local End did not finish its repeat window.");
            });
            Case("recovery1077-born-relay-end", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.Live()); scenario.host.Step();
                PlayerShotProductionEntry entry = scenario.Entry;
                PlayerShotProductionTarget target = AdmissionTarget(entry, scenario.recipient);
                Require(target.birthSent, "Relay born control did not send birth.");
                scenario.recipient.recoveryRequired = true; scenario.host.sent.Clear();
                scenario.Accept(scenario.TerminalPose()); scenario.Accept(scenario.EndPacket());
                DrainRecoveryTicks(scenario.host);
                Require(!target.retired && !target.endSent && scenario.host.playerShotProduction.ContainsKey(entry.key)
                    && scenario.ToRecipient().Count == 0, "Recovery discarded or sent an already-born relay End.");
                OpenRecovery(scenario.host, scenario.recipient); scenario.host.Step();
                Require(target.endSent && Ids(scenario.ToRecipient(), MsgPlayerShotEnds).Contains(entry.id),
                    "Already-born relay End did not resume after recovery.");
                DrainRecoveryTicks(scenario.host);
                Require(scenario.host.playerShotProduction.Count == 0, "Successful relay End did not finish its repeat window.");
            });
            Case("recovery1077-capacity-multiple-scans", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer recipient = RecoveryRecipient(host, 101, false);
                int captured = 0;
                for (int wave = 0; wave < 12; wave++)
                {
                    for (int shotIndex = 0; shotIndex < 128; shotIndex++)
                    {
                        Projectile projectile = host.Capture(2);
                        if (host.localPlayerShots.ContainsKey(projectile)) captured++;
                        FinishRecoveryShot(host, projectile);
                    }
                    host.Step();
                }
                DrainRecoveryTicks(host);
                Require(captured == 1536 && host.playerShotProductionCapacityDrops == 0
                    && host.playerShotLocalReserved == 0 && host.playerShotProduction.Count == 0,
                    "Recovery-only unborn entries exhausted local capacity across normal production scans.");
                Require(recipient.recoveryRequired && host.ShotPacketsTo(recipient.handle).Count == 0,
                    "Capacity control opened recovery or sent gameplay to its blocked recipient.");
                Peer healthy = host.AdmitShotRecipient(102);
                Projectile next = host.Capture(31);
                Require(host.localPlayerShots.ContainsKey(next), "Capacity did not admit the next live projectile.");
                host.Step(); RequireAdmissionFrame(host, host.AdmissionEntry(next), healthy, 31);
                Require(recipient.recoveryRequired && host.ShotPacketsTo(recipient.handle).Count == 0,
                    "Healthy birth after capacity drain sent gameplay to the recovering recipient.");
            });
            Case("recovery1077-mixed-target-ending", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer healthy = host.AdmitShotRecipient(101);
                Peer recovering = host.AdmitShotRecipient(102);
                host.sendResultForTarget = delegate(PeerHandle handle) {
                    return handle.Equals(recovering.handle) ? SendResult.WouldBlock : SendResult.Sent;
                };
                Projectile projectile = host.Capture(2); host.Step();
                PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                PlayerShotProductionTarget born = AdmissionTarget(entry, healthy), unborn = AdmissionTarget(entry, recovering);
                Require(born.birthSent && !unborn.birthSent, "Mixed recipients did not acquire independent birth receipts.");
                recovering.recoveryRequired = true; host.sendResultForTarget = null; host.sent.Clear();
                FinishRecoveryShot(host, projectile); DrainRecoveryTicks(host);
                Require(unborn.retired && !born.retired && born.endSent
                    && Ids(host.ShotPacketsTo(healthy.handle), MsgPlayerShotEnds).Contains(entry.id)
                    && host.ShotPacketsTo(recovering.handle).Count == 0 && host.playerShotLocalReserved == 0,
                    "Unborn recovery recipient pinned a completed healthy target.");
            });
            Case("recovery1077-client-scope", delegate {
                EtgMultiplayerPlugin client = Client(1); client.sendResult = SendResult.WouldBlock;
                client.Capture(2); client.Step(); client.ClientRecoveryBlocked = true;
                client.attempts.Clear(); client.Step();
                Require(client.playerShotProduction.Count == 0 && client.playerShotLocalReserved == 0
                    && client.attempts.Count == 0, "Client recovery failed to retire its production context.");
                client.ClientRecoveryBlocked = false; client.sendResult = SendResult.Sent;
                Projectile next = client.Capture(33); client.Step();
                Require(client.localPlayerShots.ContainsKey(next) && Frames(client.sent) == 1,
                    "Client production did not resume in its current namespace.");
            });
            Case("recovery1077-wouldblock-keeps-end", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer recipient = host.AdmitShotRecipient(101);
                host.sendResult = SendResult.WouldBlock; Projectile projectile = host.Capture(2); host.Step();
                PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                PlayerShotProductionTarget target = AdmissionTarget(entry, recipient);
                FinishRecoveryShot(host, projectile); DrainRecoveryTicks(host);
                Require(!target.retired && !target.endSent && host.playerShotProduction.ContainsKey(entry.key),
                    "Ordinary WouldBlock was treated as a recovery retirement.");
                host.sendResult = SendResult.Sent; host.Step();
                Require(target.endSent && Ids(host.ShotPacketsTo(recipient.handle), MsgPlayerShotEnds).Contains(entry.id),
                    "Ordinary rejected End did not retry after transport acceptance returned.");
            });
            Case("recovery1077-disconnect-rebind", delegate {
                EtgMultiplayerPlugin host = AdmissionHost(); Peer recipient = host.AdmitShotRecipient(101);
                host.sendResult = SendResult.WouldBlock; Projectile projectile = host.Capture(2); host.Step();
                PlayerShotProductionEntry entry = host.AdmissionEntry(projectile);
                PlayerShotProductionTarget old = AdmissionTarget(entry, recipient);
                recipient.transportRecoveryPending = true; host.DisconnectShotRecipient(recipient); host.Step();
                host.sendResult = SendResult.Sent; host.AdmitShotRecipient(111, recipient);
                projectile.sprite.transform.position = new Vector3(35, 3, 4); host.Step();
                PlayerShotProductionTarget current = AdmissionTarget(entry, recipient);
                Require(old.retired && current != null && current.birthSent && current.binding != old.binding
                    && !recipient.transportRecoveryPending, "Disconnected target was not replaced by its newly admitted binding.");
                RequireAdmissionFrame(host, entry, recipient, 35);
            });
            Console.WriteLine("PLAYER-SHOT-RECOVERY checks=" + checks + " failures=" + failures
                + " native=fixture unity=0 protocol=" + ProtocolRevision);
            return failures == 0 ? 0 : 1;
        }
    }
}
