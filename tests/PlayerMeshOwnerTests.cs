using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class MeshOwnerAssertionFailure : Exception
    {
        public MeshOwnerAssertionFailure(string message) : base(message) { }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static int meshChecks, meshFailures, meshErrors;
        private static void Require(bool condition, string message)
        { if (!condition) throw new MeshOwnerAssertionFailure(message); }
        private static void MeshCase(string name, Action body)
        {
            meshChecks++;
            Time.unscaledTime = 10f;
            StaticReferenceManager.AllProjectiles.Clear();
            GameManager.Instance = new GameManager();
            UnityEngine.Object.destroyObserver = null;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (MeshOwnerAssertionFailure error)
            { meshFailures++; Console.WriteLine("FAIL " + name + " :: " + error.GetType().Name + ": " + error.Message); }
            catch (Exception error)
            { meshErrors++; Console.WriteLine("ERROR " + name + " :: " + error.GetType().Name + ": " + error.Message); }
            finally { UnityEngine.Object.destroyObserver = null; }
        }
        private static EtgMultiplayerPlugin MeshHost()
        { return new EtgMultiplayerPlugin { hosting = true, fixturePrefab = MakeBeam(new tk2dSpriteCollectionData(), 4) }; }
        private static EtgMultiplayerPlugin MeshClient(int slot, uint binding)
        {
            return new EtgMultiplayerPlugin { IsClient = true, mySlot = (byte)slot, localBinding = binding,
                fixturePrefab = MakeBeam(new tk2dSpriteCollectionData(), 4) };
        }
        private Peer MeshAdmit(int endpoint, Peer returning = null)
        {
            Guid identity = returning == null ? Guid.NewGuid() : returning.participantId;
            Guid process = returning == null ? Guid.NewGuid() : returning.processIdentity;
            PeerHandle handle = new PeerHandle(endpoint);
            HandleParticipantHello(AdmissionHello(identity, process, Guid.NewGuid()), handle);
            Peer admitted;
            Require(peers.TryGetValue(handle, out admitted) && admitted.participantId == identity,
                "Actual Hello did not assign the participant.");
            Transmission assignment = sent.FindLast(delegate(Transmission item) { return item.target.Equals(handle) && item.data[4] == MsgSlotAssign; });
            Require(assignment != null && TeamEntryWire.Valid(assignment.data, ProtocolRevision)
                && BitConverter.ToUInt32(assignment.data, 40) == admitted.originBinding && admitted.originBinding != 0,
                "Actual slot assignment did not carry the accepted binding.");
            sent.Clear();
            return admitted;
        }
        private void MeshIdentity(Peer peer)
        {
            remotePlayers[peer.assignedSlot] = new Peer { assignedSlot = peer.assignedSlot,
                participantId = peer.participantId, originBinding = peer.originBinding, handle = peer.handle };
        }
        private PlayerMeshFrame MeshFrame(int vertices = 80)
        {
            Projectile beam = MakeBeam(fixturePrefab.sprite.Collection, vertices);
            NetworkProjectile description = null;
            CaptureLocalPlayerMesh(beam, beam.sprite, ref description);
            LocalPlayerMesh local = localPlayerMeshes[beam.sprite.filter];
            Require(ReadLocalPlayerMesh(beam.sprite.filter, local), "Actual native mesh read boundary failed.");
            local.frame.shot.sequence = 1;
            return local.frame;
        }
        private byte[][] MeshPackets(PlayerMeshFrame frame)
        {
            List<byte[]> packets = new List<byte[]>();
            for (int start = 0; start < frame.vertices.Length; start += PlayerMeshChunkVertices)
                packets.Add(BuildPlayerMeshPacket(frame, start, Math.Min(PlayerMeshChunkVertices, frame.vertices.Length - start)));
            return packets.ToArray();
        }
        private static byte[] MeshEnd(int slot, uint id)
        {
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgPlayerMeshEnds; packet[5] = (byte)slot; packet[6] = 1; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            return packet;
        }
        private byte[] MeshEnvelope(byte[] packet, uint binding)
        { return EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, (ushort)myFloor, sessionEpoch, wireSessionId, binding); }
        private void MeshUplink(Peer peer, byte[] packet, uint binding)
        { HandleWorldEnvelope(MeshEnvelope(packet, binding), peer.handle); }
        private static byte[] MeshSequence(byte[] packet, uint sequence)
        {
            byte[] changed = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(sequence), 0, changed, 12, 4);
            return changed;
        }
        private static void DeliverMesh(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, Peer recipient)
        {
            foreach (Transmission transmission in host.sent.ToArray())
                if (transmission.target.Equals(recipient.handle) && transmission.data[4] == MsgWorldEnvelope)
                    client.HandleWorldEnvelope(transmission.data, client.manualPeer);
        }
        private bool HasMeshSlot(int slot)
        {
            return pendingPlayerMeshes.Keys.Concat(supersededPlayerMeshes.Keys).Concat(rejectedMeshSequences.Keys)
                .Concat(endedPlayerMeshes).Concat(teammateMeshes.Keys).Any(key => (int)(key >> 32) == slot);
        }
        private void SeedFiveMeshTables(Peer peer, EtgMultiplayerPlugin sender)
        {
            PlayerMeshFrame partial = sender.MeshFrame();
            byte[] first = sender.MeshPackets(partial)[0];
            MeshUplink(peer, first, peer.originBinding);
            MeshUplink(peer, MeshSequence(first, 2), peer.originBinding);
            PlayerMeshFrame rendered = sender.MeshFrame(4);
            MeshUplink(peer, sender.MeshPackets(rendered)[0], peer.originBinding);
            PlayerMeshFrame conflict = sender.MeshFrame();
            byte[] conflictPacket = sender.MeshPackets(conflict)[0];
            MeshUplink(peer, conflictPacket, peer.originBinding);
            byte[] changed = (byte[])conflictPacket.Clone(); changed[PlayerMeshHeaderSize] ^= 1;
            MeshUplink(peer, changed, peer.originBinding);
            MeshUplink(peer, MeshEnd(peer.assignedSlot, 90), peer.originBinding);
            Require(pendingPlayerMeshes.ContainsKey(PlayerShotKey(peer.assignedSlot, partial.shot.id))
                && supersededPlayerMeshes.ContainsKey(PlayerShotKey(peer.assignedSlot, partial.shot.id))
                && rejectedMeshSequences.ContainsKey(PlayerShotKey(peer.assignedSlot, conflict.shot.id))
                && teammateMeshes.ContainsKey(PlayerShotKey(peer.assignedSlot, rendered.shot.id))
                && endedPlayerMeshes.Contains(PlayerShotKey(peer.assignedSlot, 90)), "Five-table setup did not use actual mesh handlers.");
        }
        public static int RunMeshOwnerFixture()
        {
            MeshCase("mesh1089-leave-hello-same-slot-id", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer old = host.MeshAdmit(101);
                EtgMultiplayerPlugin sender = MeshClient(old.assignedSlot, old.originBinding);
                uint oldBinding = old.originBinding; Guid oldIdentity = old.participantId;
                byte[] packet = sender.MeshPackets(sender.MeshFrame(4))[0];
                host.MeshUplink(old, packet, oldBinding); host.MeshUplink(old, MeshEnd(old.assignedSlot, 1), oldBinding);
                host.HandlePeerLeaveRequest(old.handle);
                Require(!host.participants.ContainsKey(oldIdentity) && !host.peers.ContainsKey(old.handle), "Explicit Leave did not release the seat.");
                Peer fresh = host.MeshAdmit(111);
                Require(fresh.assignedSlot == old.assignedSlot && fresh.originBinding != oldBinding, "New participant did not reuse the released slot with a new binding.");
                EtgMultiplayerPlugin restarted = MeshClient(fresh.assignedSlot, fresh.originBinding);
                byte[] newPacket = restarted.MeshPackets(restarted.MeshFrame(4))[0];
                Require(BitConverter.ToUInt32(newPacket, 8) == 1, "Fresh process did not start mesh id at one.");
                host.MeshUplink(fresh, newPacket, fresh.originBinding);
                Require(host.teammateMeshes.ContainsKey(PlayerShotKey(fresh.assignedSlot, 1)), "New participant mesh was hidden by the old slot tombstone.");
            });
            MeshCase("mesh1089-end-only-leave", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                host.MeshUplink(peer, MeshEnd(peer.assignedSlot, 1), peer.originBinding);
                host.HandlePeerLeaveRequest(peer.handle);
                Require(!host.HasMeshSlot(peer.assignedSlot), "End-only mesh namespace survived explicit Leave.");
            });
            MeshCase("mesh1089-relay-origin-binding", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer origin = host.MeshAdmit(101), recipient = host.MeshAdmit(102);
                EtgMultiplayerPlugin sender = MeshClient(origin.assignedSlot, origin.originBinding);
                EtgMultiplayerPlugin receiver = MeshClient(recipient.assignedSlot, recipient.originBinding); receiver.MeshIdentity(origin);
                host.MeshUplink(origin, sender.MeshPackets(sender.MeshFrame(4))[0], origin.originBinding);
                Require(host.sent.Count == 1 && host.sent[0].target.Equals(recipient.handle), "Relay did not exclude the origin.");
                WireEnvelope envelope; string error;
                Require(EnvelopeCodec.TryRead(host.sent[0].data, host.sent[0].data.Length, out envelope, out error), "Relay envelope was malformed.");
                Require(envelope.OriginBindingId == origin.originBinding, "Relay replaced the originating mesh binding with the host binding.");
                DeliverMesh(host, receiver, recipient);
                Require(receiver.teammateMeshes.ContainsKey(PlayerShotKey(origin.assignedSlot, 1)), "Relayed mesh did not reach the receiving client.");
                host.sent.Clear();
                host.MeshUplink(origin, MeshEnd(origin.assignedSlot, 1), origin.originBinding);
                Require(host.sent.Count == 1 && EnvelopeCodec.TryRead(host.sent[0].data, host.sent[0].data.Length, out envelope, out error)
                    && envelope.OriginBindingId == origin.originBinding, "Relayed End did not retain the originating binding.");
                DeliverMesh(host, receiver, recipient);
                Require(receiver.teammateMeshes.Count == 0 && receiver.endedPlayerMeshes.Contains(PlayerShotKey(origin.assignedSlot, 1)),
                    "Relayed End did not retire the receiving client mesh.");
            });
            MeshCase("mesh1089-old-uplink-mesh", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101); host.MeshAdmit(102);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                byte[] packet = sender.MeshPackets(sender.MeshFrame(4))[0]; uint retired = peer.originBinding;
                host.ReleasePeerOrigin(peer); host.BindPeerOrigin(peer); host.sent.Clear();
                host.MeshUplink(peer, packet, retired);
                Require(!host.HasMeshSlot(peer.assignedSlot) && host.sent.Count == 0 && peer.highestPlayerMeshId == 0,
                    "Old mesh binding changed state, relay output or the recovery watermark.");
            });
            MeshCase("mesh1089-old-uplink-end", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101); host.MeshAdmit(102);
                uint retired = peer.originBinding; host.ReleasePeerOrigin(peer); host.BindPeerOrigin(peer); host.sent.Clear();
                host.MeshUplink(peer, MeshEnd(peer.assignedSlot, 900), retired);
                Require(!host.HasMeshSlot(peer.assignedSlot) && host.sent.Count == 0 && peer.highestPlayerMeshId == 0,
                    "Old End binding changed tombstones, relay output or the recovery watermark.");
            });
            MeshCase("mesh1089-client-old-downlink", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin receiver = MeshClient(2, 50); receiver.MeshIdentity(peer);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                byte[] packet = sender.MeshPackets(sender.MeshFrame(4))[0];
                receiver.HandleWorldEnvelope(sender.MeshEnvelope(packet, peer.originBinding), receiver.manualPeer);
                receiver.HandleWorldEnvelope(sender.MeshEnvelope(MeshEnd(peer.assignedSlot, 1), peer.originBinding + 100), receiver.manualPeer);
                Require(receiver.teammateMeshes.Count == 1 && receiver.endedPlayerMeshes.Count == 0,
                    "Wrong-binding downlink End retired the current mesh.");
                byte[] otherId = (byte[])packet.Clone();
                Array.Copy(BitConverter.GetBytes(2u), 0, otherId, 8, 4);
                receiver.HandleWorldEnvelope(sender.MeshEnvelope(otherId, peer.originBinding + 100), receiver.manualPeer);
                Require(receiver.teammateMeshes.Count == 1 && receiver.pendingPlayerMeshes.Count == 0,
                    "Wrong-binding downlink mesh opened a new id.");
            });
            MeshCase("mesh1089-five-tables-exact-bytes", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer first = host.MeshAdmit(101), second = host.MeshAdmit(102);
                host.SeedFiveMeshTables(first, MeshClient(first.assignedSlot, first.originBinding));
                host.SeedFiveMeshTables(second, MeshClient(second.assignedSlot, second.originBinding));
                long oneFrame = 80 * PlayerMeshVertexBytes;
                Require(host.pendingPlayerMeshBytes == 2 * oneFrame && host.supersededPlayerMeshBytes == 2 * oneFrame,
                    "Five-table setup has incorrect byte totals.");
                RemotePlayerMesh other = host.teammateMeshes[PlayerShotKey(second.assignedSlot, 2)];
                int destroyed = 0;
                UnityEngine.Object.destroyObserver = delegate(UnityEngine.Object value) {
                    Require(!host.HasMeshSlot(first.assignedSlot), "Retirement destroyed visuals before detaching the slot tables.");
                    destroyed++;
                };
                host.HandlePeerLeaveRequest(first.handle);
                Require(!host.HasMeshSlot(first.assignedSlot) && host.pendingPlayerMeshBytes == oneFrame
                    && host.supersededPlayerMeshBytes == oneFrame && host.rejectedMeshSequences.Count == 1
                    && host.endedPlayerMeshes.Count == 1 && host.teammateMeshes.Count == 1
                    && ReferenceEquals(other, host.teammateMeshes[PlayerShotKey(second.assignedSlot, 2)]) && destroyed == 3,
                    "Slot retirement did not clear five tables with exact independent byte accounting.");
                Require(!host.playerShotOwners.ContainsKey(first.assignedSlot)
                    && host.playerShotOwners.ContainsKey(second.assignedSlot), "Slot retirement changed another owner lease.");
            });
            MeshCase("mesh1089-rebind-first-mesh", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin receiver = MeshClient(2, 50); receiver.MeshIdentity(peer);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                byte[] packet = sender.MeshPackets(sender.MeshFrame(4))[0];
                receiver.HandleWorldEnvelope(sender.MeshEnvelope(packet, peer.originBinding), receiver.manualPeer);
                receiver.remotePlayers[peer.assignedSlot].originBinding++;
                byte[] changed = (byte[])packet.Clone(); changed[16] = 39;
                receiver.HandleWorldEnvelope(sender.MeshEnvelope(changed, peer.originBinding + 1), receiver.manualPeer);
                Require(receiver.teammateMeshes[PlayerShotKey(peer.assignedSlot, 1)].frame.shot.template == 39,
                    "First new-binding frame retained the old mesh asset.");
            });
            MeshCase("mesh1089-rebind-first-end", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin receiver = MeshClient(2, 50); receiver.MeshIdentity(peer);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                receiver.HandleWorldEnvelope(sender.MeshEnvelope(sender.MeshPackets(sender.MeshFrame(4))[0], peer.originBinding), receiver.manualPeer);
                receiver.remotePlayers[peer.assignedSlot].originBinding++;
                receiver.HandleWorldEnvelope(sender.MeshEnvelope(MeshEnd(peer.assignedSlot, 9), peer.originBinding + 1), receiver.manualPeer);
                Require(receiver.teammateMeshes.Count == 0 && receiver.endedPlayerMeshes.SetEquals(new[] { PlayerShotKey(peer.assignedSlot, 9) }),
                    "First new-binding End retained the old rendered mesh.");
            });
            MeshCase("mesh1089-mesh-only-host-recovery", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                host.MeshUplink(peer, sender.MeshPackets(sender.MeshFrame(4))[0], peer.originBinding);
                peer.recoveryRequired = true; host.TickPlayerMeshes(0);
                Require(!host.HasMeshSlot(peer.assignedSlot) && host.playerShotOwners.Count == 0,
                    "Mesh-only owner survived the host recovery gate.");
            });
            MeshCase("mesh1089-mesh-only-client-recovery", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin receiver = MeshClient(2, 50); receiver.MeshIdentity(peer);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                receiver.HandleWorldEnvelope(sender.MeshEnvelope(sender.MeshPackets(sender.MeshFrame(4))[0], peer.originBinding), receiver.manualPeer);
                receiver.ClientRecoveryBlocked = true; receiver.TickPlayerMeshes(0);
                Require(!receiver.HasMeshSlot(peer.assignedSlot) && receiver.playerShotOwners.Count == 0,
                    "Mesh-only owner survived the client recovery gate.");
            });
            MeshCase("mesh1089-shared-shot-owner-retirement", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                host.MeshUplink(peer, MeshEnd(peer.assignedSlot, 1), peer.originBinding);
                byte[] header = new byte[24]; header[5] = (byte)peer.assignedSlot;
                Array.Copy(BitConverter.GetBytes(host.hostFloorCounter), 0, header, 12, 4);
                Array.Copy(BitConverter.GetBytes(peer.originBinding), 0, header, 16, 4);
                host.currentEnvelopeBinding = peer.originBinding;
                PlayerShotOwnerLease lease;
                Require(host.TryPlayerShotOwner(header, out lease), "Actual shot tuple overload did not admit owner.");
                host.RetirePlayerShotOwner(peer.assignedSlot, lease);
                Require(!host.HasMeshSlot(peer.assignedSlot), "Shot-owner retirement did not retire the mesh namespace.");
            });
            RunMeshOwnerControls();
            Console.WriteLine("MESH1089 checks=" + meshChecks + " failures=" + meshFailures + " errors=" + meshErrors);
            return meshFailures == 0 && meshErrors == 0 ? 0 : 1;
        }
        private static void RunMeshOwnerControls()
        {
            MeshCase("mesh1089-end-first", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                host.MeshUplink(peer, MeshEnd(peer.assignedSlot, 1), peer.originBinding);
                byte[][] packets = sender.MeshPackets(sender.MeshFrame());
                foreach (byte[] packet in packets) host.MeshUplink(peer, packet, peer.originBinding);
                Require(host.endedPlayerMeshes.Contains(PlayerShotKey(peer.assignedSlot, 1)) && host.teammateMeshes.Count == 0
                    && host.pendingPlayerMeshBytes == 0 && host.supersededPlayerMeshBytes == 0, "End-first mesh resurrected or retained bytes.");
                Time.unscaledTime += 2f; host.TickPlayerMeshes(0);
                Require(host.endedPlayerMeshes.Contains(PlayerShotKey(peer.assignedSlot, 1)), "Tombstone expired without owner retirement or global Clear.");
                host.ClearPlayerMeshState();
                foreach (byte[] packet in packets) host.MeshUplink(peer, packet, peer.originBinding);
                Require(host.teammateMeshes.ContainsKey(PlayerShotKey(peer.assignedSlot, 1)), "Global Clear did not release the mesh tombstone.");
            });
            MeshCase("mesh1089-reordered-fragments", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                byte[][] packets = sender.MeshPackets(sender.MeshFrame());
                host.MeshUplink(peer, packets[0], peer.originBinding);
                host.MeshUplink(peer, MeshSequence(packets[0], 2), peer.originBinding);
                host.MeshUplink(peer, packets[1], peer.originBinding);
                Require(host.teammateMeshes[PlayerShotKey(peer.assignedSlot, 1)].frame.shot.sequence == 1
                    && host.pendingPlayerMeshBytes == 80 * PlayerMeshVertexBytes && host.supersededPlayerMeshBytes == 0,
                    "Superseded frame could not complete after reordering.");
                host.MeshUplink(peer, MeshSequence(packets[1], 2), peer.originBinding);
                Require(host.teammateMeshes[PlayerShotKey(peer.assignedSlot, 1)].frame.shot.sequence == 2
                    && host.pendingPlayerMeshBytes == 0 && host.supersededPlayerMeshBytes == 0, "Newest frame did not complete with zero pending bytes.");
            });
            MeshCase("mesh1089-duplicate-conflict", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                byte[] packet = sender.MeshPackets(sender.MeshFrame())[0];
                host.MeshUplink(peer, packet, peer.originBinding); host.MeshUplink(peer, packet, peer.originBinding);
                Require(host.pendingPlayerMeshBytes == 80 * PlayerMeshVertexBytes, "Duplicate fragment counted twice.");
                byte[] changed = (byte[])packet.Clone(); changed[PlayerMeshHeaderSize] ^= 1;
                host.MeshUplink(peer, changed, peer.originBinding); host.MeshUplink(peer, packet, peer.originBinding);
                Require(host.pendingPlayerMeshBytes == 0 && host.pendingPlayerMeshes.Count == 0
                    && host.rejectedMeshSequences.Count == 1, "Conflicting fragment reopened its rejected sequence.");
            });
            MeshCase("mesh1089-pending-window", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                byte[] packet = sender.MeshPackets(sender.MeshFrame())[0]; host.MeshUplink(peer, packet, peer.originBinding);
                Time.unscaledTime += 0.2f; host.MeshUplink(peer, packet, peer.originBinding);
                Time.unscaledTime += 0.06f; host.TickPlayerMeshes(0);
                Require(host.pendingPlayerMeshes.Count == 0 && host.pendingPlayerMeshBytes == 0, "Duplicate fragment renewed the original reassembly window.");
            });
            MeshCase("mesh1089-ack104-recovery", delegate { MeshRecoveryControl(0, 42); });
            MeshCase("mesh1089-ack104-local-higher", delegate { MeshRecoveryControl(80, 80); });
            MeshCase("mesh1089-host-zero-direct", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer recipient = host.MeshAdmit(101);
                EtgMultiplayerPlugin receiver = MeshClient(recipient.assignedSlot, recipient.originBinding);
                receiver.MeshIdentity(new Peer { assignedSlot = 0, originBinding = host.localBinding, participantId = host.participantId, handle = receiver.manualPeer });
                PlayerMeshFrame frame = host.MeshFrame(4);
                host.BroadcastWorldPacket(host.MeshPackets(frame)[0]); DeliverMesh(host, receiver, recipient);
                Require(receiver.teammateMeshes.ContainsKey(PlayerShotKey(0, 1)), "Host slot zero mesh did not use its direct binding.");
            });
            MeshCase("mesh1089-envelope-gates", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                EtgMultiplayerPlugin sender = MeshClient(peer.assignedSlot, peer.originBinding);
                EtgMultiplayerPlugin receiver = MeshClient(2, 50); receiver.MeshIdentity(peer);
                byte[] packet = sender.MeshPackets(sender.MeshFrame(4))[0]; byte[] envelope = sender.MeshEnvelope(packet, peer.originBinding);
                receiver.HandleWorldEnvelope(envelope, new PeerHandle(999));
                receiver.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 5, sender.sessionEpoch, sender.wireSessionId, peer.originBinding), receiver.manualPeer);
                receiver.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 4, sender.sessionEpoch + 1, sender.wireSessionId, peer.originBinding), receiver.manualPeer);
                receiver.HandleWorldEnvelope(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 4, sender.sessionEpoch, Guid.NewGuid(), peer.originBinding), receiver.manualPeer);
                Require(!receiver.HasMeshSlot(peer.assignedSlot) && receiver.envSrcMismatch == 1 && receiver.envelopeFloorRejects == 1
                    && receiver.envelopeSessionRejects == 1 && receiver.wireSessionRejects == 1, "Actual envelope source, floor, epoch or session gate failed.");
            });
            MeshCase("mesh1089-rejected-hello", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
                host.MeshUplink(peer, MeshEnd(peer.assignedSlot, 1), peer.originBinding);
                host.HandleParticipantHello(AdmissionHello(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 999), new PeerHandle(103));
                Require(host.peers.Count == 1 && host.participants.Count == 1 && host.endedPlayerMeshes.Count == 1,
                    "Rejected Hello changed an existing mesh namespace.");
            });
            MeshCase("mesh1089-same-binding-end-refresh", delegate {
                EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101); uint binding = peer.originBinding;
                host.MeshUplink(peer, MeshEnd(peer.assignedSlot, 1), binding);
                host.MeshAdmit(101, peer);
                host.MeshUplink(peer, MeshEnd(peer.assignedSlot, 2), binding);
                Require(peer.originBinding == binding && host.endedPlayerMeshes.SetEquals(new[] { PlayerShotKey(peer.assignedSlot, 1), PlayerShotKey(peer.assignedSlot, 2) }),
                    "Periodic Hello or same-binding End cleared existing tombstones.");
            });
        }
        private static void MeshRecoveryControl(uint localCounter, uint expected)
        {
            EtgMultiplayerPlugin host = MeshHost(); Peer peer = host.MeshAdmit(101);
            host.MeshUplink(peer, MeshEnd(peer.assignedSlot, 42), peer.originBinding);
            uint oldBinding = peer.originBinding; host.peers.Remove(peer.handle); host.DropConnection(peer.handle, peer, "expired");
            Require(host.participants[peer.participantId] == peer && peer.highestPlayerMeshId == 42, "Timeout lost the retained mesh watermark.");
            host.MeshAdmit(111, peer); peer.recoveryRequired = true;
            byte[] ack = host.MeshRecoveryAck(peer);
            Require(peer.originBinding != oldBinding && BitConverter.ToUInt32(ack, 104) == 42, "Actual ACK104 lost the retained mesh watermark.");
            EtgMultiplayerPlugin recovered = MeshClient(peer.assignedSlot, peer.originBinding); recovered.nextPlayerMeshId = localCounter;
            recovered.RestoreMeshWatermark(ack, peer);
            Require(recovered.nextPlayerMeshId == expected, "Actual recovery capture/publication did not keep the maximum mesh id.");
            PlayerMeshFrame frame = recovered.MeshFrame(4);
            Require(frame.shot.id == expected + 1, "Actual mesh capture reused a recovered id.");
            host.MeshUplink(peer, recovered.MeshPackets(frame)[0], peer.originBinding);
            Require(host.teammateMeshes.ContainsKey(PlayerShotKey(peer.assignedSlot, expected + 1)), "Recovered mesh did not render after the new binding.");
        }
    }
    public static class PlayerMeshOwnerTests
    {
        public static int Main() { return EtgMultiplayerPlugin.RunMeshOwnerFixture(); }
    }
}
