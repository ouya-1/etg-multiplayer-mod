using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Reconnect pause is not part of the shrine identity projection.
        private readonly IdleWait reconnectWait = new IdleWait();
        private sealed class IdleWait { public byte Slot { get { return 0; } } public void Accept(EtgMultiplayerPlugin p, byte[] packet) { } }
        private void RemoveDoctorParticipant(int slot) { }
        private enum LinkState { Connecting, Connected }
        private LinkState link;
        private string linkError;
        private float sinceLastRx;
        private uint localOriginBinding { get { return binding; } }
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, byte> ghostIdentity = new Dictionary<int, byte>();
        private sealed partial class Peer
        {
            public byte claimedSlot, charIdentity;
            public bool hasIdentity, contentVerified = true;
            public float lastRx;
        }
        // Native ghost/shot cleanup and raw transport are outside this identity/shrine projection.
        private void RemoveRemoteTarget(int slot) { }
        private void RetirePlayerShotPeer(Peer peer) { }
        private void ReleasePresentation(int slot) { }
        private void ResetLobbyReadiness() { throw new InvalidOperationException("Outside active shrine session."); }
        private void SendTo(byte[] packet, PeerHandle target) { SendWorldPacket(packet, target); }
        private void BroadcastPacket(byte[] packet) { BroadcastWorldPacket(packet); }

        private static void AdmitIdentityEndpoints(Endpoint host, params Endpoint[] clients)
        {
            host.Activate();
            host.plugin.remotePlayers.Clear();
            foreach (Endpoint endpoint in clients)
            {
                Peer source = host.plugin.FindPeerBySlot(endpoint.plugin.mySlot);
                source.participantId = endpoint.plugin.participantId;
                source.contentVerified = true;
                byte[] identity = endpoint.plugin.BuildIdentityPacket(endpoint.plugin.mySlot, 1, endpoint.plugin.participantId);
                host.plugin.HandleIdentityAnnouncement(identity, source.handle);
                Check(host.plugin.RemoteIdentityAdmitted(source.assignedSlot, source.originBinding,
                    host.plugin.remotePlayers[source.assignedSlot]), "host actual identity admission setup failed");
            }
            host.plugin.sent.Clear(); host.plugin.BroadcastRoster();
            byte[] roster = (byte[])host.plugin.sent[0].packet.Clone();
            foreach (Endpoint endpoint in clients)
            {
                endpoint.Activate();
                endpoint.plugin.remotePlayers.Clear();
                Peer source = endpoint.plugin.peers[endpoint.plugin.manualPeer];
                source.originBinding = 0; source.participantId = Guid.Empty; source.contentVerified = true;
                endpoint.plugin.ApplyRoster(roster);
                for (int slot = 0; slot < 4; slot++)
                {
                    if (slot == endpoint.plugin.mySlot) continue;
                    Peer physical = slot == 0 ? null : host.plugin.FindPeerBySlot(slot);
                    if (slot != 0 && physical == null) continue;
                    Guid identity = slot == 0 ? host.plugin.participantId : physical.participantId;
                    endpoint.plugin.HandleIdentityAnnouncement(host.plugin.BuildIdentityPacket(slot, 1, identity),
                        endpoint.plugin.manualPeer);
                    Peer admitted = endpoint.plugin.remotePlayers[slot];
                    Check(endpoint.plugin.RemoteIdentityAdmitted(slot, admitted.originBinding, admitted),
                        "client actual identity admission setup failed");
                }
                endpoint.plugin.sent.Clear(); endpoint.plugin.TrackShrineFloor();
            }
            host.Activate();
            foreach (Peer identity in host.plugin.remotePlayers.Values)
            { identity.hasPos = true; identity.poseUpdatedAt = Time.unscaledTime; identity.netPos = new Vector3(10, 10, 0); }
            host.plugin.sent.Clear(); host.plugin.TrackShrineFloor();
        }
        private static Pair IdentityPair(Func<Component> factory)
        {
            Pair pair = new Pair(factory);
            AdmitIdentityEndpoints(pair.host, pair.client);
            pair.client.Activate();
            return pair;
        }
        private static Trio IdentityTrio()
        {
            Trio trio = new Trio();
            AdmitIdentityEndpoints(trio.pair.host, trio.pair.client, trio.observer);
            trio.pair.client.Activate();
            return trio;
        }
        private static Func<Component> SimpleFactory()
        { return delegate { return new ShrineController(); }; }
        private static Func<Component> WorldFactory()
        { return delegate { return new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true }; }; }
        private static void RefreshHostIdentity(Pair pair)
        {
            pair.host.plugin.binding++;
            pair.client.Activate();
            pair.client.plugin.HandleIdentityAnnouncement(pair.host.plugin.BuildIdentityPacket(0, 1,
                pair.host.plugin.participantId), pair.client.plugin.manualPeer);
        }
        private static void RefreshOwnerIdentity(Pair pair)
        {
            pair.client.plugin.binding++;
            Peer source = pair.host.plugin.FindPeerBySlot(1);
            source.originBinding = pair.client.plugin.binding;
            pair.host.Activate();
            pair.host.plugin.HandleIdentityAnnouncement(pair.client.plugin.BuildIdentityPacket(1, 1,
                pair.client.plugin.participantId), source.handle);
        }
        private static void CheckClientRetirement(string fault)
        {
            Pair pair = IdentityPair(SimpleFactory());
            pair.Start(); PendingShrineInteraction pending = pair.client.plugin.Pending(pair.client.shrine);
            Check(pending != null, "no admitted client reservation before retirement");
            Peer physical = pair.client.plugin.peers[pair.client.plugin.manualPeer];
            if (fault == "identity") RefreshHostIdentity(pair);
            if (fault == "generation") physical.connectionGeneration++;
            if (fault == "participant") physical.participantId = Guid.NewGuid();
            if (fault == "binding") physical.originBinding++;
            if (fault == "handle") physical.handle = new PeerHandle { value = 90 };
            if (fault == "physical") pair.client.plugin.peers[pair.client.plugin.manualPeer] =
                new Peer { assignedSlot = 0, handle = pair.client.plugin.manualPeer, originBinding = 0, participantId = Guid.Empty };
            if (fault == "removed") pair.client.plugin.RemoveRemotePlayer(0);
            if (fault == "identity-generation") pair.client.plugin.remotePlayers[0].connectionGeneration++;
            if (fault == "identity-slot") pair.client.plugin.remotePlayers[0].assignedSlot = 3;
            if (fault == "identity-handle") pair.client.plugin.remotePlayers[0].handle = new PeerHandle { value = 90 };
            pair.client.plugin.currentEnvelopeBinding = 10;
            pair.client.plugin.Grant(pending, false);
            Check(!pending.granted, "retired source or identity admitted a deferred native grant");
            pair.client.plugin.TickShrines(0);
            Check(NativeFixture.attempts == 0, "retired source or identity executed native shrine");
        }
        private static void CheckOwnerRetirement(string fault)
        {
            Pair pair = IdentityPair(delegate { return new ChallengeShrineController(); });
            pair.host.Activate();
            Peer physical = pair.host.plugin.FindPeerBySlot(1);
            pair.host.plugin.currentEnvelopeBinding = 12;
            pair.host.plugin.HandleShrineUsePacket(Use(pair.host.shrine, 1, 1, 1, 0, 12), physical);
            Check(pair.host.plugin.pendingHostShrineUses.Count == 1, "actual owner request did not enter host queue");
            if (fault == "identity") RefreshOwnerIdentity(pair);
            if (fault == "generation") physical.connectionGeneration++;
            if (fault == "participant") physical.participantId = Guid.NewGuid();
            if (fault == "handle") physical.handle = new PeerHandle { value = 90 };
            if (fault == "physical") pair.host.plugin.peers[pair.host.plugin.manualPeer] =
                new Peer { assignedSlot = 1, handle = pair.host.plugin.manualPeer, originBinding = 12,
                    participantId = pair.client.plugin.participantId };
            if (fault == "identity-generation") pair.host.plugin.remotePlayers[1].connectionGeneration++;
            if (fault == "identity-slot") pair.host.plugin.remotePlayers[1].assignedSlot = 3;
            if (fault == "identity-handle") pair.host.plugin.remotePlayers[1].handle = new PeerHandle { value = 90 };
            pair.host.plugin.sent.Clear(); pair.host.plugin.TickHostShrineUses();
            Check(NativeFixture.attempts == 0 && pair.host.plugin.sent.Count == 0,
                "retired owner request executed or answered");
        }
        private static void CheckObserverIdentityField(string fault)
        {
            Trio trio = IdentityTrio(); bool blocked = true;
            trio.pair.host.plugin.chooseSendResult = delegate(byte[] packet, PeerHandle target) {
                return blocked && target.value == 2 ? SendResult.WouldBlock : SendResult.Sent;
            };
            NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(12);
            Check(NativeFixture.spawns == 2, "observer identity field setup did not commit");
            Peer identity = trio.pair.host.plugin.remotePlayers[2];
            if (fault == "generation") identity.connectionGeneration++;
            if (fault == "slot") identity.assignedSlot = 3;
            if (fault == "handle") identity.handle = new PeerHandle { value = 90 };
            blocked = false; trio.pair.host.plugin.sendAttempts.Clear(); trio.Retry(12);
            foreach (SentPacket packet in trio.pair.host.plugin.sendAttempts)
                Check(packet.target.value != 2 || packet.packet[4] != ShrineRules.MsgUse,
                    "changed observer identity metadata inherited a retained world outcome");
            Check(NativeFixture.spawns == 2, "changed observer identity metadata replayed an old reward");
        }
        private static void CheckPaidIdentityRetirement(string fault)
        {
            Pair pair = IdentityPair(SimpleFactory()); pair.Start(); pair.Uplink(); pair.Downlink(false);
            Check(NativeFixture.completed == 1, "paid identity retirement setup never paid");
            pair.client.plugin.sent.Clear(); pair.client.plugin.sendAttempts.Clear();
            pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
            if (fault == "identity") RefreshHostIdentity(pair);
            if (fault == "identity-generation") pair.client.plugin.remotePlayers[0].connectionGeneration++;
            if (fault == "binding") pair.client.plugin.peers[pair.client.plugin.manualPeer].originBinding++;
            if (fault == "participant") pair.client.plugin.peers[pair.client.plugin.manualPeer].participantId = Guid.NewGuid();
            pair.client.plugin.ClientRecoveryBlocked = false; pair.Retry();
            Check(pair.client.plugin.sendAttempts.Count == 0
                && pair.client.plugin.retiredShrineSettlements.Count == 1
                && pair.client.plugin.pendingShrineUses.Count == 0
                && NativeFixture.completed == 1 && pair.client.game.PrimaryPlayer.currency == 99,
                "retired payment transferred to a changed host identity or connection");
        }
        private static void RunIdentityCases()
        {
            Case("actual-identity-objects-are-distinct", delegate {
                Pair pair = IdentityPair(SimpleFactory());
                Check(!ReferenceEquals(pair.client.plugin.peers[pair.client.plugin.manualPeer], pair.client.plugin.remotePlayers[0])
                    && !ReferenceEquals(pair.host.plugin.FindPeerBySlot(1), pair.host.plugin.remotePlayers[1]),
                    "actual identity did not produce independent player objects");
            });
            Case("actual-client-request-admitted", delegate {
                Pair pair = IdentityPair(SimpleFactory()); pair.Start();
                Check(pair.client.plugin.pendingShrineUses.Count == 1 && pair.client.plugin.sent.Count == 1
                    && NativeFixture.attempts == 0, "actual identity cannot reserve client shrine before payment");
            });
            Case("actual-host-request-reserved", delegate {
                Pair pair = IdentityPair(SimpleFactory()); pair.host.Activate();
                pair.host.plugin.currentEnvelopeBinding = 12; pair.host.plugin.HostRequest(pair.host.shrine, 1, 0);
                Check(pair.host.plugin.sent.Count == 1 && pair.host.plugin.sent[0].packet[12] == 3
                    && NativeFixture.attempts == 0, "host rejected physically separate admitted requester");
            });
            Case("actual-simple-roundtrip", delegate {
                Pair pair = IdentityPair(SimpleFactory()); pair.Start(); pair.Finish();
                Check(NativeFixture.attempts == 1 && NativeFixture.completed == 1
                    && pair.client.game.PrimaryPlayer.currency == 99 && pair.client.plugin.pendingShrineUses.Count == 0
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 1,
                    "actual identity simple transaction did not settle exactly once");
            });
            Case("actual-world-three-endpoints", delegate {
                Trio trio = IdentityTrio(); NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1
                    && trio.pair.client.plugin.pendingShrineUses.Count == 0,
                    "actual admitted owner/observer failed committed world replay");
            });
            Case("actual-blank-host-roundtrip", delegate {
                Pair pair = IdentityPair(delegate { return new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true }; });
                NativeFixture.spawnChest = true; pair.Start(); pair.Finish();
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 2
                    && pair.client.plugin.pendingShrineUses.Count == 0, "actual blank host roll did not settle");
            });
            Case("actual-challenge-host-roundtrip", delegate {
                Pair pair = IdentityPair(delegate { return new ChallengeShrineController(); });
                pair.Start(); pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.plugin.pendingShrineUses.Count == 0,
                    "actual challenge host effect failed or duplicated");
            });
            Case("actual-host-local-broadcast", delegate {
                Pair pair = IdentityPair(WorldFactory()); pair.host.Activate();
                NativeFixture.spawnChest = true; Accept(pair.host.shrine);
                for (int i = 0; i < 8; i++) { pair.host.Activate(); pair.host.plugin.TickShrines(0); pair.Downlink(false); }
                Check(NativeFixture.spawns == 2 && NativeFixture.attempts == 1,
                    "physical audience without identity reference received no host result");
            });
            Case("actual-unbound-physical-host-result", delegate {
                Pair pair = IdentityPair(SimpleFactory()); pair.Start(); pair.Uplink(); pair.Downlink(false);
                Check(pair.client.plugin.peers[pair.client.plugin.manualPeer].originBinding == 0
                    && pair.client.plugin.remotePlayers[0].originBinding == 10 && NativeFixture.completed == 1,
                    "host result envelope binding was compared to unbound physical connection");
            });
            Case("actual-client-host-identity-retired", delegate { CheckClientRetirement("identity"); });
            Case("actual-client-host-generation-retired", delegate { CheckClientRetirement("generation"); });
            Case("actual-client-host-participant-retired", delegate { CheckClientRetirement("participant"); });
            Case("actual-client-host-binding-retired", delegate { CheckClientRetirement("binding"); });
            Case("actual-client-host-handle-retired", delegate { CheckClientRetirement("handle"); });
            Case("actual-client-host-physical-retired", delegate { CheckClientRetirement("physical"); });
            Case("actual-client-host-removed", delegate { CheckClientRetirement("removed"); });
            Case("actual-owner-identity-retired", delegate { CheckOwnerRetirement("identity"); });
            Case("actual-owner-generation-retired", delegate { CheckOwnerRetirement("generation"); });
            Case("actual-owner-participant-retired", delegate { CheckOwnerRetirement("participant"); });
            Case("actual-owner-handle-retired", delegate { CheckOwnerRetirement("handle"); });
            Case("actual-owner-physical-retired", delegate { CheckOwnerRetirement("physical"); });
            Case("actual-observer-delivery-retry", delegate {
                Trio trio = IdentityTrio(); bool blocked = true;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] packet, PeerHandle target) {
                    return blocked && target.value == 2 ? SendResult.WouldBlock : SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(12);
                Check(NativeFixture.spawns == 2 && trio.pair.client.plugin.pendingShrineUses.Count == 0,
                    "actual requester did not finish while observer blocked");
                blocked = false; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "actual observer did not receive retained result");
            });
            Case("actual-observer-identity-fences-outbox", delegate {
                Trio trio = IdentityTrio(); bool blocked = true;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] packet, PeerHandle target) {
                    return blocked && target.value == 2 ? SendResult.WouldBlock : SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(12);
                Check(NativeFixture.spawns == 2, "actual observer fence setup not committed");
                Peer physical = trio.pair.host.plugin.FindPeerBySlot(2);
                physical.originBinding = ++trio.observer.plugin.binding;
                trio.pair.host.plugin.HandleIdentityAnnouncement(trio.observer.plugin.BuildIdentityPacket(2, 1,
                    trio.observer.plugin.participantId), physical.handle);
                blocked = false; trio.pair.host.plugin.sendAttempts.Clear(); trio.Retry(12);
                foreach (SentPacket packet in trio.pair.host.plugin.sendAttempts)
                    Check(packet.target.value != 2 || packet.packet[4] != ShrineRules.MsgUse,
                        "retired observer inherited old world outcome");
                Check(NativeFixture.spawns == 2, "retired observer replayed old reward");
            });
            Case("actual-paid-recovery-settlement", delegate {
                Pair pair = IdentityPair(SimpleFactory()); pair.Start(); pair.Uplink(); pair.Downlink(false);
                Check(NativeFixture.completed == 1, "actual recovery setup never paid");
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.ClientRecoveryBlocked = false; pair.Retry(); pair.Finish();
                Check(NativeFixture.completed == 1 && pair.client.plugin.pendingShrineUses.Count == 0
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 1,
                    "actual identity recovery lost or repeated payment");
            });
            Case("actual-client-identity-generation-retired", delegate { CheckClientRetirement("identity-generation"); });
            Case("actual-client-identity-slot-retired", delegate { CheckClientRetirement("identity-slot"); });
            Case("actual-client-identity-handle-retired", delegate { CheckClientRetirement("identity-handle"); });
            Case("actual-owner-identity-generation-retired", delegate { CheckOwnerRetirement("identity-generation"); });
            Case("actual-owner-identity-slot-retired", delegate { CheckOwnerRetirement("identity-slot"); });
            Case("actual-owner-identity-handle-retired", delegate { CheckOwnerRetirement("identity-handle"); });
            Case("actual-observer-identity-generation-retired", delegate { CheckObserverIdentityField("generation"); });
            Case("actual-observer-identity-slot-retired", delegate { CheckObserverIdentityField("slot"); });
            Case("actual-observer-identity-handle-retired", delegate { CheckObserverIdentityField("handle"); });
            Case("actual-paid-host-identity-retired", delegate { CheckPaidIdentityRetirement("identity"); });
            Case("actual-paid-host-identity-generation-retired", delegate { CheckPaidIdentityRetirement("identity-generation"); });
            Case("actual-paid-host-binding-retired", delegate { CheckPaidIdentityRetirement("binding"); });
            Case("actual-paid-host-participant-retired", delegate { CheckPaidIdentityRetirement("participant"); });
            Case("actual-physical-zero-origin-cannot-grant", delegate {
                Pair pair = IdentityPair(SimpleFactory()); pair.Start();
                PendingShrineInteraction pending = pair.client.plugin.Pending(pair.client.shrine);
                Check(pending != null, "zero-origin control did not reserve");
                pair.client.plugin.currentEnvelopeBinding = 0; pair.client.plugin.Grant(pending, false);
                Check(!pending.granted && NativeFixture.attempts == 0,
                    "unbound physical host metadata authorized an invalid result origin");
            });
            Case("actual-unadmitted-host-cannot-reserve", delegate {
                Pair pair = IdentityPair(SimpleFactory()); pair.client.plugin.RemoveRemotePlayer(0); pair.Start();
                Check(pair.client.plugin.sent.Count == 0 && pair.client.plugin.pendingShrineUses.Count == 0
                    && NativeFixture.attempts == 0, "missing admitted host failed open");
            });
            Case("actual-unadmitted-owner-cannot-execute", delegate {
                Pair pair = IdentityPair(delegate { return new ChallengeShrineController(); });
                pair.host.Activate(); pair.host.plugin.RemoveRemotePlayer(1);
                pair.host.plugin.currentEnvelopeBinding = 12; pair.host.plugin.HostRequest(pair.host.shrine, 1, 0);
                Check(NativeFixture.attempts == 0 && pair.host.plugin.sent.Count == 0,
                    "physical owner without admitted identity executed or received an authority verdict");
            });
            Case("actual-cost-callback-retires-host-identity", delegate {
                Pair pair = IdentityPair(delegate { return new AdvancedShrineController(); }); bool called = false;
                NativeFixture.costCallback = delegate {
                    called = true; NativeFixture.costCallback = null; RefreshHostIdentity(pair);
                };
                pair.Start();
                Check(called && pair.client.plugin.sent.Count == 0
                    && pair.client.plugin.pendingShrineUses.Count == 0 && NativeFixture.attempts == 0,
                    "cost admission callback transferred a reservation to a replacement host identity");
            });
            Case("actual-delivery-callback-retires-observer-identity", delegate {
                Trio trio = IdentityTrio(); bool blocked = true, called = false;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] packet, PeerHandle target) {
                    if (target.value != 2) return SendResult.Sent;
                    if (blocked) return SendResult.WouldBlock;
                    if (!called)
                    {
                        called = true;
                        trio.pair.host.plugin.remotePlayers[2].connectionGeneration++;
                    }
                    return SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(12);
                Check(NativeFixture.spawns == 2, "delivery callback setup did not commit");
                blocked = false; trio.pair.host.plugin.sendAttempts.Clear(); trio.Retry(12);
                foreach (SentPacket packet in trio.pair.host.plugin.sendAttempts)
                    Check(packet.target.value != 2 || packet.packet[4] != ShrineRules.MsgUse,
                        "state send callback authorized an outcome for a changed observer identity");
                foreach (ShrineDelivery delivery in trio.pair.host.plugin.shrineDeliveries.Values)
                    foreach (ShrineDeliveryTarget target in delivery.targets)
                        if (target.handle.value == 2)
                            Check(!target.stateSent, "retired observer accepted a state-send completion receipt");
                Check(called && NativeFixture.spawns == 2, "delivery callback was skipped or replayed an old reward");
            });
        }
    }
}
