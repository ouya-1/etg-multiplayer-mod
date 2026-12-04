using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    // Runs extracted product observers, room-state tick, target selection and pose
    // receiver together. Engine side effects remain stand-ins, not native evidence.
    public partial class EtgMultiplayerPlugin
    {
        private static void SetPosition(byte[] packet, float x, float y, ushort floor)
        {
            Array.Copy(BitConverter.GetBytes(x), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(y), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(floor), 0, packet, 22, 2);
        }
        private static void SetLocal(RoomHandler room, RoomFootprint box)
        {
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            local.CurrentRoom = room;
            local.specRigidbody = new SpeculativeRigidbody { PrimaryPixelCollider = Collider(box),
                HitboxPixelCollider = Collider(box) };
        }
        private void PublishRoom(RoomHandler room, uint sequence, int enemies, byte flags)
        {
            byte[] packet = new byte[20]; packet[6] = 1;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes((short)room.area.basePosition.x), 0, packet, 12, 2);
            Array.Copy(BitConverter.GetBytes((short)room.area.basePosition.y), 0, packet, 14, 2);
            packet[16] = flags;
            Array.Copy(BitConverter.GetBytes((ushort)enemies), 0, packet, 18, 2);
            HandleRoomState(packet);
        }
        private static void DelayedClientSealCases()
        {
            foreach (string initial in new[] { "unknown", "known-empty" })
            {
                EtgMultiplayerPlugin p = Setup(); p.IsClient = true; p.hosting = false;
                RoomHandler room = new RoomHandler { name = "own" }, remote = new RoomHandler { name = "other" };
                room.area.IsProceduralRoom = true; // This delayed-enemy case is a native combat room.
                remote.area.basePosition = new IntVector2(8, 8);
                GameManager.Instance.Dungeon.data.rooms.Add(room);
                GameManager.Instance.Dungeon.data.rooms.Add(remote);
                Four(room); SetLocal(room, Box(0, 0, 16, 16));
                if (initial == "known-empty") p.PublishRoom(room, 1, 0, 0);
                ClientRoomEnteredPostfix(room, GameManager.Instance.PrimaryPlayer);
                Check(!room.IsSealed, initial + " entry has no invented enemies");
                p.PublishRoom(remote, 2, 1, 1); p.PublishRoom(room, 2, 1, 0);
                p.TickNetworkRooms(0.1f); p.TickNetworkRooms(0.1f);
                Check(room.IsSealed && room.seals == 1 && p.currentRoomSealed,
                    initial + " delayed authoritative enemies seal own entered room once");
                Check(!remote.IsSealed && remote.seals == 0, initial + " remote sealed bit never locks local outside");
                Check(!p.applyingNetworkRoom, initial + " room mutation scope restored");
                p.PublishRoom(room, 1, 0, 0); p.TickNetworkRooms(0.1f);
                Check(room.IsSealed, initial + " stale room state cannot release own doors");
                p.PublishRoom(room, 3, 0, 0); p.TickNetworkRooms(0.1f); p.TickNetworkRooms(0.1f);
                Check(!room.IsSealed && room.unseals == 1 && GameManager.Instance.PrimaryPlayer.clears == 1,
                    initial + " authoritative clear unseals and notifies once");
            }
            foreach (string guard in new[] { "boss-holding", "ghost", "dead", "downed", "doorframe" })
            {
                EtgMultiplayerPlugin p = Setup(); p.IsClient = true;
                RoomHandler room = new RoomHandler { name = guard };
                Four(room); SetLocal(room, Box(0, 0, 16, 16));
                GameManager.Instance.Dungeon.data.rooms.Add(room);
                p.PublishRoom(room, 1, 1, 1);
                if (guard == "boss-holding") p.heldRooms.Add(room);
                if (guard == "ghost") GameManager.Instance.PrimaryPlayer.IsGhost = true;
                if (guard == "dead") GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
                if (guard == "downed") p.localDowned = true;
                if (guard == "doorframe") GameManager.Instance.Dungeon.data.cells["1,1"].isDoorFrameCell = true;
                ClientRoomEnteredPostfix(room, GameManager.Instance.PrimaryPlayer); p.TickNetworkRooms(0.1f);
                Check(!room.IsSealed && room.seals == 0, guard + " cannot trigger own-room seal");
                if (guard == "boss-holding")
                {
                    bool nativeSeal = true;
                    Check(!ClientWillSealOnEntry(room, ref nativeSeal) && !nativeSeal,
                        "native client seal prediction respects boss holding");
                }
                p.heldRooms.Clear(); p.localDowned = false;
                GameManager.Instance.PrimaryPlayer.IsGhost = false;
                GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = false;
                GameManager.Instance.Dungeon.data.cells["1,1"].isDoorFrameCell = false;
                p.TickNetworkRooms(0.1f);
                Check(room.IsSealed && room.seals == 1, guard + " release or recovery seals without another OnEntered");
            }
        }
        private static void LivingLocalOccupancyCases()
        {
            foreach (string state in new[] { "ghost", "dead", "downed" })
            {
                EtgMultiplayerPlugin p = Setup();
                RoomHandler room = new RoomHandler { name = "corpse-room" }, next = new RoomHandler { name = "next" };
                room.connectedRooms.Add(next); Four(room); SetLocal(room, Box(0, 0, 16, 16));
                Peer peer = p.AddPeer(1, Box(0, 0, 16, 16));
                p.ObserveNetworkRooms();
                if (state == "ghost") GameManager.Instance.PrimaryPlayer.IsGhost = true;
                if (state == "dead") GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
                if (state == "downed") p.localDowned = true;
                Four(next); p.ObserveNetworkRooms(); p.ObserveNetworkRooms();
                Check(!p.occupiedNetworkRooms.Contains(room) && room.exits == 1,
                    state + " local body does not retain living occupancy after survivor leaves");
                Check(p.awakeNetworkRooms.Contains(room) && p.awakeNetworkRooms.Contains(next),
                    state + " local corpse visibility stays separate from occupied set");
                p.ReleasePeerPoseNamespace(peer); p.ObserveNetworkRooms();
                Check(next.exits == 1 && p.occupiedNetworkRooms.Count == 0,
                    state + " last living disconnect exits once");
                p.ClearNetworkRooms(); Four(room);
                Check(!p.CanEngageNetworkRoom(room), state + " local body cannot first-activate combat");
                p.localDowned = false; GameManager.Instance.PrimaryPlayer.IsGhost = false;
                GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = false;
                p.ObserveNetworkRooms();
                Check(p.occupiedNetworkRooms.Contains(room) && p.CanEngageNetworkRoom(room),
                    state + " revival restores native local occupancy and admission");
            }
            EtgMultiplayerPlugin plugin = Setup();
            RoomHandler deadLocal = new RoomHandler { name = "dead-local" };
            Four(deadLocal); SetLocal(deadLocal, Box(0, 0, 16, 16)); plugin.localDowned = true;
            plugin.AddPeer(1, Box(0, 0, 16, 16)); plugin.ObserveNetworkRooms();
            Check(deadLocal.entries == 1, "living remote still receives entry when host corpse is in that room");
        }
        private static void PoseArrivalAndFloorCases()
        {
            EtgMultiplayerPlugin p = Setup(); RoomHandler room = new RoomHandler { name = "arrival" }; Four(room);
            Peer peer = p.AddPeer(1, new RoomFootprint());
            byte[] packet = Packet(Box(0, 0, 16, 16), 1);
            p.currentDatagramQueueDelay = 2;
            p.ApplyRemotePose(packet, peer, new PeerHandle(), 1);
            Check(peer.hasPos && peer.poseGate.Watermark.PoseSeq == 1, "queued pose retains sequence accounting");
            Check(peer.lastPacketTime == 8 && peer.poseUpdatedAt == 8 && peer.lastPoseRenderTime == 8,
                "pose freshness uses arrival time before local backlog");
            Check(!p.IsRemoteTargetEligible(1, peer) && p.ResolveRemoteRoom(peer) == null
                && !p.CanEngageNetworkRoom(room), "queued stale pose cannot admit room or target");
            p.currentDatagramQueueDelay = 0; packet = Packet(Box(0, 0, 16, 16), 2);
            p.ApplyRemotePose(packet, peer, new PeerHandle(), 1);
            Check(peer.lastPacketTime == 10 && p.ResolveRemoteRoom(peer) == room,
                "new fresh sample restores occupancy after backlog");
            packet = Packet(Box(0, 0, 16, 16), 3);
            Array.Copy(BitConverter.GetBytes((uint)10100), 0, packet, 28, 4);
            p.ApplyRemotePose(packet, peer, new PeerHandle(), 1);
            Check(peer.lastPoseRenderTime > 15 && peer.lastPacketTime == 10 && peer.poseUpdatedAt == 10,
                "future source render clock cannot extend arrival freshness");
            Time.unscaledTime = 11.6f;
            Check(!p.IsRemoteTargetEligible(1, peer) && p.ResolveRemoteRoom(peer) == null,
                "source-ahead pose expires on receiver arrival clock");
            RoomFootprintWire.Write(packet, Box(1, 1, 16, 16));
            float renderBefore = peer.lastPoseRenderTime;
            p.ApplyRemotePose(packet, peer, new PeerHandle(), 1);
            Check(peer.lastPacketTime == Time.unscaledTime && peer.poseUpdatedAt == 10
                && peer.lastPoseRenderTime == renderBefore,
                "same-sample revision refreshes arrival only, not the source clocks");
            p = Setup(); peer = p.AddPeer(1, new RoomFootprint());
            for (uint seq = 1; seq <= 3; seq++)
            {
                packet = Packet(Box(0, 0, 16, 16), seq); SetPosition(packet, seq * 0.1f, 1, 2);
                p.ApplyRemotePose(packet, peer, new PeerHandle(), 1);
            }
            Check(Math.Abs(peer.velocity.x - 2) < 0.001f && peer.lastPacketTime == 10
                && peer.lastPoseRenderTime > 10.09f, "same-frame drain derives velocity from source render intervals");
            foreach (ushort floor in new ushort[] { 3, 258 })
            {
                p = Setup(); peer = p.AddPeer(1, new RoomFootprint());
                byte[] first = Packet(Box(0, 0, 16, 16), 1); SetPosition(first, 1, 1, 2);
                p.ApplyRemotePose(first, peer, new PeerHandle(), 1);
                Time.unscaledTime += 0.05f;
                byte[] second = Packet(Box(0, 0, 16, 16), 2); SetPosition(second, 1.1f, 1, 2);
                p.ApplyRemotePose(second, peer, new PeerHandle(), 1);
                Check(peer.history.Count == 2 && peer.velocity.x > 1, "same-floor source cadence keeps velocity floor=" + floor);
                ulong resets = peer.poseGate.Watermark.Resets;
                Time.unscaledTime += 0.05f;
                byte[] changed = Packet(Box(20, 20, 16, 16), 3); SetPosition(changed, 1.2f, 1, floor);
                p.ApplyRemotePose(changed, peer, new PeerHandle(), 1);
                Check(peer.floor == floor && peer.history.Count == 1 && peer.velocity.sqrMagnitude == 0
                    && peer.prevNetPos.x == peer.netPos.x && peer.poseGate.Watermark.PoseSeq == 3
                    && peer.poseGate.Watermark.Resets == resets,
                    "floor transition clears spatial history without resetting sequence floor=" + floor);
                p.ApplyRemotePose(second, peer, new PeerHandle(), 1);
                Check(peer.floor == floor && peer.history.Count == 1 && peer.poseGate.Watermark.PoseSeq == 3,
                    "old-floor sequence stays rejected after transition floor=" + floor);
                byte[] revision = (byte[])changed.Clone(); SetPosition(revision, 1.3f, 1, 2);
                int footers = p.footerReads; p.ApplyRemotePose(revision, peer, new PeerHandle(), 1);
                Check(peer.floor == floor && peer.netPos.x == 1.2f && p.footerReads == footers,
                    "same sequence cannot revise into another floor floor=" + floor);
                p.ClearNetworkRooms();
                Check(!peer.hasPos && peer.history.Count == 0 && peer.lastPacketTime < 0
                    && peer.lastPoseRenderTime < 0 && peer.poseGate.Watermark.PoseSeq == 3,
                    "local floor teardown clears spatial state but retains watermark floor=" + floor);
            }
        }
        private static void TargetFootprintAndStealthCases()
        {
            EtgMultiplayerPlugin p = Setup();
            RoomHandler room = new RoomHandler { name = "occupied" }, other = new RoomHandler { name = "transform-only" };
            Four(room); Fill(9, 9, other, false, false);
            Peer peer = p.AddPeer(1, Box(0, 0, 16, 16));
            SpeculativeRigidbody body = new SpeculativeRigidbody { UnitCenter = new Vector2(1, 1) };
            body.transform.position = new Vector3(9, 9, 0); p.remoteTargetBodies[1] = body;
            AIActor actor = new AIActor { room = room, specRigidbody = new SpeculativeRigidbody() };
            Check(p.SelectNetworkEnemyTarget(actor, null) == body,
                "target selection uses primary footprint room rather than transform room");
            p.ResolveRemoteRoom(peer); GameManager.Instance.Dungeon.data.cells["1,1"].parentRoom = other;
            Check(p.SelectNetworkEnemyTarget(actor, null) == body,
                "cross-door target uses retained occupancy until full entry");
            actor.sight = false;
            Check(p.SelectNetworkEnemyTarget(actor, null) == null, "ordinary target selection still requires native line of sight");
            actor.SuppressTargetSwitch = true;
            Check(p.SelectNetworkEnemyTarget(actor, body) == body,
                "suppressed target switch shares primary footprint occupancy");
            actor.sight = true;
            body.transform.position = new Vector3(0, 0, 0); // Also defeats the legacy transform-based selector.
            peer.remoteStealthed = true;
            Check(p.ResolveRemoteRoom(peer) == room && p.IsRemoteTargetEligible(1, peer),
                "stealth keeps living room occupancy eligibility");
            Check(p.SelectNetworkEnemyTarget(actor, body) == null,
                "suppressed target switch cannot retain stealthed remote");
            actor.SuppressTargetSwitch = false;
            Check(p.SelectNetworkEnemyTarget(actor, null) == null, "ordinary selection excludes stealthed remote");
            Four(room); peer.remoteStealthed = false; p.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == body, "visible remote becomes authoritative target");
            actor.specRigidbody.m_initialized = false; p.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == null && !p.networkEnemyTargets.ContainsKey(actor),
                "uninitialized actor releases owned override in admitted room");
            actor.specRigidbody.m_initialized = true; p.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == body, "initialized actor resumes admitted room selection");
            peer.remoteStealthed = true; p.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == null && !p.networkEnemyTargets.ContainsKey(actor),
                "stealth releases existing enemy override without releasing room");
            peer.remoteStealthed = false; p.UpdateNetworkEnemyTarget(actor); actor.IsGone = true;
            peer.remoteStealthed = true; p.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == null, "temporarily gone actor cannot retain newly stealthed target");
            peer.remoteStealthed = false; p.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == null && !p.networkEnemyTargets.ContainsKey(actor),
                "temporarily gone actor cannot acquire a new visible target");
            peer.remoteStealthed = false; actor.IsGone = false;
            Fill(9, 9, room, false, false);
            body.transform.position = new Vector3(9, 9, 0); Four(other);
            Check(p.SelectNetworkEnemyTarget(actor, null) == null,
                "full primary entry into another room removes previous target eligibility");
            Four(room); p.playerVitals[1].flags = 1;
            Check(p.SelectNetworkEnemyTarget(actor, null) == null, "ordinary selection excludes downed remote");
            actor.SuppressTargetSwitch = true;
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "downed remote cannot survive target fast path");
            p.playerVitals[1].flags = 0; peer.lastPacketTime = 8;
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "stale remote cannot survive target fast path");
            actor.SuppressTargetSwitch = false;
            Check(p.SelectNetworkEnemyTarget(actor, null) == null, "ordinary selection excludes stale remote");
        }
        private static void DoorwayObservationCases()
        {
            EtgMultiplayerPlugin p = Setup();
            RoomHandler a = new RoomHandler { name = "A" }, b = new RoomHandler { name = "B" };
            Four(a); Peer peer = p.AddPeer(1, Box(0, 0, 16, 16));
            p.ObserveNetworkRooms();
            for (int i = 0; i < 32; i++)
            {
                CellData corner = GameManager.Instance.Dungeon.data.cells["1,1"];
                corner.isDoorFrameCell = true; corner.parentRoom = b;
                p.ObserveNetworkRooms();
                Check(a.entries == 1 && a.exits == 0 && b.entries == 0 && peer.remoteOccupiedRoom == a,
                    "doorway jitter retains old occupancy without repeated native events " + i);
                corner.isDoorFrameCell = false; corner.parentRoom = a;
                p.ObserveNetworkRooms();
            }
            Four(b); p.ObserveNetworkRooms(); p.ObserveNetworkRooms();
            Check(a.entries == 1 && a.exits == 1 && b.entries == 1 && b.exits == 0,
                "full corner entry changes native room events once after jitter");
        }
        private static void TargetPermanenceCases()
        {
            EtgMultiplayerPlugin p = Setup();
            RoomHandler room = new RoomHandler { name = "rocket-room" };
            Four(room);
            Peer peer = p.AddPeer(1, Box(0, 0, 16, 16));
            SpeculativeRigidbody body = new SpeculativeRigidbody { UnitCenter = new Vector2(1, 1) };
            p.remoteTargetBodies[1] = body;
            AIActor actor = new AIActor { room = room, specRigidbody = new SpeculativeRigidbody(),
                sight = false, behaviorSpeculator = new BehaviorSpeculator() };
            TargetPlayerBehavior behavior = new TargetPlayerBehavior();
            actor.behaviorSpeculator.TargetBehaviors.Add(behavior);
            Check(p.SelectNetworkEnemyTarget(actor, body) == body,
                "native object permanence retains established remote without sight");
            Check(p.SelectNetworkEnemyTarget(actor, null) == null,
                "object permanence cannot acquire unseen remote");
            behavior.ObjectPermanence = false;
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "disabled object permanence still requires sight");
            behavior.ObjectPermanence = true; peer.remoteStealthed = true;
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "object permanence releases stealth");
            peer.remoteStealthed = false; p.playerVitals[1].flags = 1;
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "object permanence releases downed");
            p.playerVitals[1].flags = 0; peer.lastPacketTime = 8;
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "object permanence releases stale");
            peer.lastPacketTime = 10; peer.floor = 3;
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "object permanence releases old floor");
            peer.floor = 2; Four(new RoomHandler());
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "object permanence releases other room");
            Four(room); actor.behaviorSpeculator.TargetBehaviors.Add(new TargetBehaviorBase());
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "mixed native target policy is not inferred");
            actor.behaviorSpeculator.TargetBehaviors.Clear();
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "missing native policy does not retain");
            actor.behaviorSpeculator = null;
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "missing native speculator does not retain");
            actor.behaviorSpeculator = new BehaviorSpeculator();
            actor.behaviorSpeculator.TargetBehaviors.Add(behavior);
            GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            GameManager.Instance.PrimaryPlayer.specRigidbody = new SpeculativeRigidbody();
            Check(p.SelectNetworkEnemyTarget(actor, body) == null, "closer living local still wins target selection");
            GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
            Check(p.SelectNetworkEnemyTarget(actor, body) == body, "dead host does not displace retained survivor");
        }
        private static void IntegrationCases()
        {
            DelayedClientSealCases(); LivingLocalOccupancyCases(); PoseArrivalAndFloorCases();
            TargetFootprintAndStealthCases(); DoorwayObservationCases(); TargetPermanenceCases();
        }
    }
}
