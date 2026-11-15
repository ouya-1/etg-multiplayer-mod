using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RelayScenario
        {
            internal readonly EtgMultiplayerPlugin host, sender;
            internal readonly Peer origin;
            internal readonly Projectile projectile;
            internal readonly PlayerShot shot;
            internal Peer recipient;

            internal RelayScenario(bool withRecipient = true)
            {
                host = AdmissionHost();
                origin = host.AdmitShotRecipient(101);
                if (withRecipient) recipient = host.AdmitShotRecipient(102);
                sender = Client(origin.assignedSlot);
                sender.localBinding = origin.originBinding;
                projectile = sender.Capture(2);
                shot = sender.localPlayerShots[projectile];
            }

            internal PlayerShotProductionEntry Entry
            { get { return host.playerShotProduction[PlayerShotKey(origin.assignedSlot, shot.frame.id)]; } }

            internal byte[] Live(float position = 2f)
            {
                projectile.sprite.transform.position = new Vector3(position, 3, 4);
                sender.sent.Clear();
                sender.Step();
                return Packet(MsgPlayerShots);
            }

            internal byte[] TerminalPose()
            {
                projectile.sprite.transform.position = new Vector3(4.5f, 5, 4);
                sender.ForgetLocalPlayerShot(projectile);
                sender.sent.Clear();
                sender.Step();
                return Packet(MsgPlayerShots);
            }

            internal byte[] EndPacket()
            {
                sender.sent.Clear();
                sender.Step(0.21f);
                return Packet(MsgPlayerShotEnds);
            }

            private byte[] Packet(byte type)
            {
                foreach (Transmission transmission in sender.sent)
                    if (transmission.data[WorldEnvelopeSize + 4] == type
                        && Ids(new List<Transmission> { transmission }, type).Contains(shot.frame.id))
                        return transmission.data;
                throw new InvalidOperationException("Actual producer did not emit the requested packet.");
            }

            internal void Accept(byte[] wrapped)
            {
                WireEnvelope envelope;
                string error;
                Require(EnvelopeCodec.TryRead(wrapped, wrapped.Length, out envelope, out error)
                    && envelope.OriginBindingId == origin.originBinding
                    && envelope.WireSessionId == host.wireSessionId && envelope.SessionEpoch == host.sessionEpoch
                    && envelope.Floor == host.hostFloorCounter, "Producer envelope did not match the admitted origin.");
                host.currentEnvelopeBinding = envelope.OriginBindingId;
                byte[] packet = Inner(wrapped);
                host.RelayPlayerShotPacket(packet, origin.handle, packet[4] == MsgPlayerShotEnds);
            }

            internal void Flush()
            { host.FlushPlayerShotProduction(new List<PlayerShotProductionEntry>(host.playerShotProduction.Values)); }

            internal List<Transmission> ToRecipient()
            { return host.ShotPacketsTo(recipient.handle); }
        }

        private static void RequireRelayOrder(RelayScenario scenario, byte[] pose, byte[] end)
        {
            List<Transmission> sent = scenario.ToRecipient();
            Require(sent.Count == 2 && Inner(sent[0].data)[4] == MsgPlayerShots
                && Inner(sent[1].data)[4] == MsgPlayerShotEnds, "Pending relay birth was skipped before End.");
            byte[] actualPose = Inner(sent[0].data), actualEnd = Inner(sent[1].data);
            byte[] sourcePose = Inner(pose), sourceEnd = Inner(end);
            Require(BitConverter.ToUInt32(actualPose, 8) == BitConverter.ToUInt32(sourcePose, 8)
                && BitConverter.ToUInt32(actualPose, PlayerShotSourceOffset) == BitConverter.ToUInt32(sourcePose, PlayerShotSourceOffset)
                && BitConverter.ToUInt32(actualEnd, 8) == BitConverter.ToUInt32(sourceEnd, 8)
                && BitConverter.ToUInt32(actualEnd, PlayerShotSourceOffset) == BitConverter.ToUInt32(sourceEnd, PlayerShotSourceOffset),
                "Relay mixed terminal pose and End headers.");
            Require(BitConverter.ToSingle(actualPose, PlayerShotHeaderSize + 12) == 4.5f
                && BitConverter.ToSingle(actualPose, PlayerShotHeaderSize + 16) == 5f
                && BitConverter.ToSingle(actualPose, PlayerShotHeaderSize + 24) == 0f
                && BitConverter.ToSingle(actualPose, PlayerShotHeaderSize + 28) == 0f,
                "Relay did not preserve the actual frozen final position and velocity.");
            EtgMultiplayerPlugin receiver = Client(scenario.recipient.assignedSlot);
            receiver.remotePlayers[scenario.origin.assignedSlot].originBinding = scenario.origin.originBinding;
            receiver.currentEnvelopeBinding = scenario.origin.originBinding;
            Require(receiver.HandlePlayerShots(actualPose)
                && receiver.teammateShots.ContainsKey(PlayerShotKey(scenario.origin.assignedSlot, scenario.shot.frame.id)),
                "Receiver rejected the relayed terminal birth.");
            Require(receiver.HandlePlayerShotEnds(actualEnd) && receiver.teammateShots.Count == 0,
                "Receiver did not end the relayed birth.");
        }

        private static void RunPlayerShotRelayTests()
        {
            Case("relay1069-live-hello-birth", delegate {
                RelayScenario scenario = new RelayScenario(false);
                byte[] first = scenario.Live(); scenario.Accept(first);
                scenario.recipient = scenario.host.AdmitShotRecipient(102);
                scenario.Flush();
                Require(scenario.ToRecipient().Count == 0, "Hello replayed a cached relay record.");
                byte[] live = scenario.Live(17);
                Require((Inner(live)[PlayerShotHeaderSize + 9] & ~15) == 0, "Live admission control used a new wire bit.");
                scenario.Accept(live); scenario.Flush();
                Require(Frames(scenario.ToRecipient()) == 1, "Fresh live relay missed the accepted recipient.");
                Require(BitConverter.ToSingle(Inner(scenario.ToRecipient()[0].data), PlayerShotHeaderSize + 12) == 17,
                    "Relay birth used the pre-Hello pose.");
                Require(scenario.host.ShotPacketsTo(scenario.origin.handle).Count == 0, "Relay echoed to its accepted origin.");
            });
            Case("relay1069-reconnect-birth", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.Live()); scenario.Flush();
                PlayerShotProductionTarget old = AdmissionTarget(scenario.Entry, scenario.recipient);
                scenario.host.DisconnectShotRecipient(scenario.recipient);
                scenario.host.AdmitShotRecipient(112, scenario.recipient);
                scenario.Flush();
                Require(scenario.ToRecipient().Count == 0, "Reconnect reused a cached relay pose.");
                scenario.Accept(scenario.Live(19)); scenario.Flush();
                Require(Frames(scenario.ToRecipient()) == 1, "Fresh live relay missed the reconnected recipient.");
                PlayerShotProductionTarget replacement = AdmissionTarget(scenario.Entry, scenario.recipient);
                Require(scenario.Entry.targets.Count == 1 && !ReferenceEquals(old, replacement)
                    && old.binding != replacement.binding && replacement.birthSent, "Relay did not replace the old slot tuple.");
            });
            Case("relay1069-terminal-bit-produced", delegate {
                RelayScenario scenario = new RelayScenario();
                scenario.projectile.sprite.FlipX = true; scenario.projectile.sprite.FlipY = true;
                scenario.projectile.sprite.IsPerpendicular = true;
                scenario.projectile.specRigidbody.Velocity = new Vector2(21, 9);
                byte[] live = scenario.Live();
                Require(Inner(live)[PlayerShotHeaderSize + 9] == 15
                    && PlayerShotLocalFrameValid(scenario.shot), "Live frame no longer uses only the appearance bits.");
                byte[] terminal = scenario.TerminalPose();
                Require(Inner(terminal)[PlayerShotHeaderSize + 9] == 31, "Local End did not encode TerminalReplay.");
                Require(terminal.Length == live.Length && terminal.Length == WorldEnvelopeSize + 24 + 52,
                    "TerminalReplay changed the record size.");
            });
            Case("relay1069-terminal-bit-decoded", delegate {
                RelayScenario scenario = new RelayScenario();
                byte[] terminal = Inner(scenario.TerminalPose());
                terminal[PlayerShotHeaderSize + 9] |= 0x10;
                Require(scenario.host.ValidatePlayerShotFrames(terminal, 1), "TerminalReplay bit rejected by frame decoder.");
                foreach (byte reserved in new byte[] { 0x20, 0x40, 0x80 })
                {
                    byte[] invalid = (byte[])terminal.Clone(); invalid[PlayerShotHeaderSize + 9] |= reserved;
                    Require(!scenario.host.ValidatePlayerShotFrames(invalid, 1), "Reserved player-shot flag was accepted.");
                }
            });
            Case("relay1069-terminal-does-not-admit", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.Live()); scenario.Flush();
                Peer newcomer = scenario.host.AdmitShotRecipient(103);
                byte[] terminal = scenario.TerminalPose(); scenario.Accept(terminal); scenario.Flush();
                Require(scenario.host.ShotPacketsTo(newcomer.handle).Count == 0
                    && scenario.Entry.targets.Count == 1, "Terminal replay admitted a new recipient.");
                Require(Frames(scenario.ToRecipient()) == 1, "Terminal replay stopped serving its existing recipient.");
            });
            Case("relay1069-same-pump-birth-before-end", delegate {
                RelayScenario scenario = new RelayScenario();
                byte[] pose = scenario.TerminalPose();
                byte[] end = scenario.EndPacket();
                scenario.Accept(pose); scenario.Accept(end);
                Require(unchecked((int)(BitConverter.ToUInt32(Inner(end), 8) - BitConverter.ToUInt32(Inner(pose), 8))) > 0,
                    "Producer did not issue a later End sequence.");
                scenario.host.TickPlayerShotProduction(0);
                RequireRelayOrder(scenario, pose, end);
            });
            Case("relay1069-wouldblock-waits-before-end", delegate {
                RelayScenario scenario = new RelayScenario();
                byte[] pose = scenario.TerminalPose(); scenario.Accept(pose);
                byte[] end = scenario.EndPacket(); scenario.Accept(end);
                PlayerShotProductionTarget target = AdmissionTarget(scenario.Entry, scenario.recipient);
                float observedAt = scenario.Entry.observedAt;
                scenario.host.sendResult = SendResult.WouldBlock; scenario.Flush();
                Require(scenario.host.attempts.Count == 1 && Inner(scenario.host.attempts[0].data)[4] == MsgPlayerShots,
                    "Blocked terminal birth did not attempt pose first.");
                Require(!target.birthSent && !target.endSent, "WouldBlock counted as successful delivery.");
                scenario.host.attempts.Clear(); scenario.host.sendResult = SendResult.Sent;
                Time.unscaledTime += 0.01f; scenario.Flush();
                Require(scenario.host.attempts.Count == 0, "End escaped while terminal birth waited for nextFrameAt.");
                Time.unscaledTime = target.nextFrameAt + 0.001f; scenario.Flush();
                RequireRelayOrder(scenario, pose, end);
                Require(scenario.Entry.observedAt == observedAt, "Retry refreshed the terminal pose expiry.");
            });
            Case("relay1069-expiry-releases-end", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.TerminalPose());
                float observedAt = scenario.Entry.observedAt;
                byte[] end = scenario.EndPacket(); scenario.Accept(end);
                scenario.host.sendResult = SendResult.WouldBlock; scenario.Flush();
                Time.unscaledTime = observedAt + 0.75f;
                scenario.Accept(end);
                Require(scenario.Entry.observedAt == observedAt, "Repeated End renewed the pose age.");
                scenario.host.sent.Clear(); scenario.host.sendResult = SendResult.Sent; scenario.Flush();
                Require(Frames(scenario.ToRecipient()) == 0 && Ids(scenario.ToRecipient(), MsgPlayerShotEnds).Contains(scenario.shot.frame.id),
                    "Expired terminal birth pinned End or replayed stale pose.");
                PlayerShotProductionTarget target = AdmissionTarget(scenario.Entry, scenario.recipient);
                Require(!target.birthSent && target.endSent, "Expiry fabricated a successful birth.");
                Time.unscaledTime = target.firstEndAt + 1.01f; scenario.host.TickPlayerShotProduction(0);
                Require(scenario.host.playerShotProduction.Count == 0, "Successful End did not finish its original repeat window.");
            });
            Case("relay1069-born-target-ends-directly", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.Live()); scenario.Flush();
                scenario.host.sent.Clear(); scenario.Accept(scenario.TerminalPose()); scenario.Accept(scenario.EndPacket()); scenario.Flush();
                Require(Frames(scenario.ToRecipient()) == 0 && Ids(scenario.ToRecipient(), MsgPlayerShotEnds).Contains(scenario.shot.frame.id),
                    "Already-born recipient received an unnecessary terminal birth.");
            });
            Case("relay1069-end-only-and-live-window", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.TerminalPose();
                byte[] end = scenario.EndPacket(); scenario.Accept(end);
                Projectile liveProjectile = scenario.sender.Capture(9);
                uint liveId = scenario.sender.localPlayerShots[liveProjectile].frame.id;
                scenario.sender.sent.Clear(); scenario.sender.Step();
                foreach (Transmission packet in scenario.sender.sent)
                    if (Inner(packet.data)[4] == MsgPlayerShots) scenario.Accept(packet.data);
                try { scenario.host.TickPlayerShotProduction(0); }
                catch (ArgumentNullException error)
                {
                    if (error.ParamName != "value" || error.StackTrace == null
                        || !error.StackTrace.Contains("FlushPlayerShotProduction")
                        || !error.StackTrace.Contains("System.BitConverter.")
                        || scenario.Entry.header != null || scenario.Entry.record != null) throw;
                    throw new InvalidOperationException("End-only pose batch passed a null header to BitConverter.", error);
                }
                Require(Ids(scenario.ToRecipient(), MsgPlayerShotEnds).Contains(scenario.shot.frame.id)
                    && Ids(scenario.ToRecipient(), MsgPlayerShots).SetEquals(new uint[] { liveId }),
                    "End-only entry blocked or polluted the same-owner live batch.");
                Require(scenario.Entry.record == null && scenario.Entry.ended, "Unknown End fabricated a pose record.");
                scenario.host.sent.Clear(); Time.unscaledTime += 0.051f; scenario.Flush();
                Require(Ids(scenario.ToRecipient(), MsgPlayerShotEnds).Contains(scenario.shot.frame.id),
                    "End-only entry lost its normal repeated End.");
            });
            Case("relay1069-end-first-keeps-tombstone", delegate {
                RelayScenario scenario = new RelayScenario(); byte[] pose = scenario.TerminalPose();
                scenario.Accept(scenario.EndPacket()); scenario.Accept(pose); scenario.Flush();
                ulong key = PlayerShotKey(1, scenario.shot.frame.id);
                Require(scenario.host.endedTeammateShots.Contains(key) && !scenario.host.teammateShots.ContainsKey(key)
                    && scenario.Entry.record == null && Frames(scenario.ToRecipient()) == 0,
                    "Deferred terminal pose revived an ended shot.");
                Require(scenario.host.shotEndedLatchDrops > 0, "Late pose did not reach the real tombstone consumer.");
            });
            Case("relay1069-unknown-terminal-keeps-targets", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.TerminalPose()); scenario.Flush();
                Require(Frames(scenario.ToRecipient()) == 1 && scenario.Entry.targets.Count == 1,
                    "First-seen terminal lost the existing target capture behavior.");
            });
            Case("relay1069-live-cache-is-not-terminal", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.Live());
                scenario.TerminalPose(); scenario.Accept(scenario.EndPacket()); scenario.Flush();
                Require(Frames(scenario.ToRecipient()) == 0 && Ids(scenario.ToRecipient(), MsgPlayerShotEnds).Contains(scenario.shot.frame.id),
                    "Cached live sample was replayed as a terminal birth.");
            });
            Case("relay1069-same-tuple-progress", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.Live()); scenario.Flush();
                PlayerShotProductionTarget target = AdmissionTarget(scenario.Entry, scenario.recipient);
                float nextAt = target.nextFrameAt; uint sentVersion = target.sentVersion;
                scenario.host.HandleParticipantHello(AdmissionHello(scenario.recipient.participantId,
                    scenario.recipient.processIdentity, scenario.recipient.admissionAttempt), scenario.recipient.handle);
                scenario.host.sent.Clear(); scenario.Accept(scenario.Live(7));
                Require(ReferenceEquals(target, AdmissionTarget(scenario.Entry, scenario.recipient))
                    && target.birthSent && target.sentVersion == sentVersion && target.nextFrameAt == nextAt,
                    "New live record reset the existing target's progress.");
            });
            Case("relay1069-rejected-and-stale-records", delegate {
                RelayScenario scenario = new RelayScenario(false); byte[] first = scenario.Live(); scenario.Accept(first);
                scenario.recipient = scenario.host.AdmitShotRecipient(102);
                scenario.Accept(first); scenario.Flush();
                Require(scenario.Entry.targets.Count == 0 && scenario.ToRecipient().Count == 0, "Duplicate record authorized relay birth.");
                byte[] invalid = scenario.Live(8);
                invalid = (byte[])invalid.Clone(); invalid[WorldEnvelopeSize + PlayerShotHeaderSize + 9] |= 0x20;
                scenario.Accept(invalid); scenario.Flush();
                Require(scenario.Entry.targets.Count == 0 && scenario.ToRecipient().Count == 0, "Rejected frame authorized relay birth.");
            });
            Case("relay1069-no-hello-no-admission", delegate {
                RelayScenario scenario = new RelayScenario(false); scenario.Accept(scenario.Live());
                Peer peer = Member(2, 0); scenario.host.peers[peer.handle] = peer;
                scenario.host.BuildSlotAssignment(peer);
                scenario.Accept(scenario.Live(7)); scenario.Flush();
                Require(scenario.Entry.targets.Count == 0 && scenario.host.ShotPacketsTo(peer.handle).Count == 0,
                    "Assignment without accepted Hello authorized a relay recipient.");
            });
            Case("relay1069-namespace-retirement", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.TerminalPose()); scenario.Accept(scenario.EndPacket());
                scenario.host.sessionEpoch++; scenario.Flush();
                Require(scenario.host.sent.Count == 0, "Retired namespace sent a terminal birth or End.");
                scenario.host.ClearPlayerShotState();
                Require(scenario.host.playerShotProduction.Count == 0, "Session clear retained terminal relay work.");
            });
            Case("relay1069-unsent-end-contract", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.Accept(scenario.TerminalPose()); scenario.Accept(scenario.EndPacket());
                scenario.host.sendResult = SendResult.WouldBlock;
                for (int tick = 0; tick < 30; tick++) scenario.host.Step();
                Require(scenario.host.playerShotProduction.Count == 1
                    && !AdmissionTarget(scenario.Entry, scenario.recipient).endSent, "Unsent End was silently discarded.");
                scenario.host.sendResult = SendResult.Sent; scenario.host.sent.Clear(); scenario.host.Step();
                Require(Frames(scenario.ToRecipient()) == 0 && Ids(scenario.ToRecipient(), MsgPlayerShotEnds).Contains(scenario.shot.frame.id),
                    "Transport recovery renewed stale birth or lost the unsent End.");
            });
            Case("relay1069-independent-target-ending", delegate {
                RelayScenario scenario = new RelayScenario(); Peer alreadyBorn = scenario.host.AdmitShotRecipient(103);
                scenario.host.sendResultForTarget = delegate(PeerHandle handle) {
                    return handle.Equals(scenario.recipient.handle) ? SendResult.WouldBlock : SendResult.Sent;
                };
                scenario.Accept(scenario.Live()); scenario.Flush();
                Require(!AdmissionTarget(scenario.Entry, scenario.recipient).birthSent
                    && AdmissionTarget(scenario.Entry, alreadyBorn).birthSent, "Mixed-target setup did not split birth progress.");
                scenario.host.sent.Clear(); scenario.host.attempts.Clear(); scenario.host.sendResultForTarget = null;
                byte[] pose = scenario.TerminalPose(); scenario.Accept(pose);
                byte[] end = scenario.EndPacket(); scenario.Accept(end); scenario.Flush();
                RequireRelayOrder(scenario, pose, end);
                List<Transmission> completed = scenario.host.ShotPacketsTo(alreadyBorn.handle);
                Require(completed.Count == 1 && Inner(completed[0].data)[4] == MsgPlayerShotEnds,
                    "One pending birth made another target replay or wait for End.");
            });
            Case("relay1069-wrapped-pose-end-headers", delegate {
                RelayScenario scenario = new RelayScenario(); scenario.sender.playerShotSequence = uint.MaxValue - 1;
                byte[] pose = scenario.TerminalPose();
                byte[] end = scenario.EndPacket();
                scenario.Accept(pose); scenario.Accept(end); scenario.Flush();
                Require(BitConverter.ToUInt32(Inner(pose), 8) == uint.MaxValue
                    && BitConverter.ToUInt32(Inner(end), 8) == 1, "Real producer did not wrap and skip sequence zero.");
                RequireRelayOrder(scenario, pose, end);
            });
        }
    }
}
