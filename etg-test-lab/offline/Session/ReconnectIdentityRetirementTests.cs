using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
    }

    public class Object
    {
        public static void Destroy(GameObject value) { }
    }

    public sealed class GameObject : Object { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // This identity-only fixture models a host continuing; the pause consumer is exercised by ReconnectWaitTests.
        private readonly IdleWait reconnectWait = new IdleWait();
        private sealed class IdleWait { public byte Slot { get { return 0; } } public void Accept(EtgMultiplayerPlugin p, byte[] packet) { } }
        private const int hostFloorCounter = 1;
        private sealed class GameManager
        {
            public static readonly GameManager Instance = new GameManager();
            public static bool HasInstance { get { return Instance != null; } }
            public bool IsLoadingLevel;
        }
        private static class Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
        private bool hostFloorLoading, pendingStartSeen;
        private object clientLoadingFloor;
        private float followLoadTimer = -1f;
        private sealed class Peer
        {
            public int loadedFloor = 1;
            public PeerHandle handle;
            public Guid participantId;
            public Guid incarnationId;
            public uint originBinding;
            public int assignedSlot;
            public byte claimedSlot, charIdentity;
            public bool hasIdentity, contentVerified, recoveryRequired, transportRecoveryPending;
            public float lastRx;
        }

        private sealed class ChallengeRoomGroup
        {
            public readonly HashSet<int> OwnerEvents = new HashSet<int>();
        }

        private sealed class RescueChannel { public int target; }
        private enum LinkState { Connecting, Connected }
        private sealed class AdapterBoundary
        {
            public PeerHandle connected;
            public ulong host;
            public bool IsPeerConnected(PeerHandle peer) { return connected.Equals(peer); }
            public bool TryGetSteamId(PeerHandle peer, out ulong value)
            { value = host; return connected.Equals(peer); }
        }

        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly HashSet<int> playerVitals = new HashSet<int>();
        private readonly HashSet<int> vitalsEquipment = new HashSet<int>();
        private readonly HashSet<int> playerItemPoofSeen = new HashSet<int>();
        private readonly HashSet<int> kickableKickAudioSeen = new HashSet<int>();
        private readonly HashSet<int> challengeOwnerProfiles = new HashSet<int>();
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
        private sealed class StateCoalescerStub { public void RemovePeer(PeerHandle peer) { } public void Clear() { } }
        private readonly StateCoalescerStub stateCoalescer = new StateCoalescerStub();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, object> ghostBodies = new Dictionary<int, object>();
        private readonly Dictionary<int, object> ghostCostumes = new Dictionary<int, object>();
        private readonly Dictionary<int, object> ghostShips = new Dictionary<int, object>();
        private readonly HashSet<int> ghostIdentity = new HashSet<int>();
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // No HUD signals in this fixture.
        private readonly List<int> pendingDrillRoomEvents = new List<int>();
        private readonly List<int> pendingEnemyHits = new List<int>();
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void ClearPingSnapshot() { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private bool personalPauseActive;
        private void EndPersonalBook() { }
        private void HandoffPersonalPause() { }
        private bool localDowned;
        private bool localMidRunGhostWaiting;
        private void ClearGhosts() { }
        private void ResetMidRunJoinState(bool preserveLocalGhostWait = false) { }
        private void EndClientBossIntro() { }
        private void ClearClientDisconnectExtras() { }
        private void ClearBossDeathView() { }
        private void ResetCameraZoomLeases() { }
        private void ClearBossMusicState() { }
        private void ClearTreadnaughtPresentation() { }
        private void ResetMapTeleportPending() { }
        private readonly List<byte[]> sent = new List<byte[]>();
        private Guid wireSessionId, participantId, admissionAttemptId;
        private uint localOriginBinding;
        private bool hosting, sessionStarted, recoveryRuntimeEnabled = true;
        private byte mySlot;
        private float sinceLastRx, helloTimer;
        private LinkState link;
        private string linkError;
        private int localRescueTarget = -1;
        private const byte LifeReasonRescuerLost = 1;
        private object gunSoulReset, clientRecoveryHandshake;
        private TransportKind activeTransportKind;
        private AdapterBoundary steamSocketsTransport;
        private ulong steamSocketsBoundHost;
        private PeerHandle steamSocketsBoundPeer;
        private int persisted, protectedCount, presentationRemovals, droppedDeferred;
        private static int checks, failures;

        private static bool IsCompletePacket(byte[] packet)
        {
            return packet != null && packet.Length == PacketSize + 16
                && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == MsgRoster;
        }

        private uint LocalOriginBinding() { return localOriginBinding; }
        private SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.Sockets; }
        private bool PersistClientRecovery() { persisted++; return true; }
        private bool FlushRecoveryWrites() { return PersistClientRecovery(); }
        private void ClearActiveItemSlotReceipts(int slot) { }
        private void RetireActiveItemAnswersForRebind(int slot, Guid incarnation) { }
        private void ClearCompatPersistentVisualSlot(int slot) { }
        private void ClearCompatProjectileImpactVfxSlot(int slot) { }
        private void ClearCompatAttachedVfxSlot(int slot) { }
        private void ClearCompatWorldPointVfxSlot(int slot) { }
        private void DestroyShadowPeer(int slot) { }
        private void RetirePlayerCheeseGhost(int slot) { }
        private void RetirePlayerCardboardGhost(int slot) { }
        private void ProtectForRecovery() { protectedCount++; }
        private void DropDeferredPacketsFrom(PeerHandle peer) { droppedDeferred++; }
        private void ResetRatMazeRecoveryBaseline() { }
        private void BeginGunSoulWorldRecovery() { }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void ClearAuthoredAudioPlayback() { }
        private void ClearClientInventoryPreparation() { }
        private void DiscardConnectionWork(Peer peer) { }
        private void SetCoopChestMode(bool value) { }
        private void ClearHeroSacrifice() { }
        private void CancelLocalClone() { }
        private void RemoveBelloParticipant(int slot) { }
        private void RemoveDoctorParticipant(int slot) { }
        private void ClearGhostShots(int slot) { }
        private void ClearPlayerCigaretteSlot(int slot) { }
        private void ClearPlayerDownwellAfterImageSlot(int slot) { }
        private void ClearPlayerBurnBurstSlot(int slot) { }
        private void ClearPlayerCosmicSlot(int slot) { }
        private void ClearPlayerBattleStandardSlot(int slot) { }
        private void ClearPlayerRageFaceSlot(int slot) { }
        private void ClearPlayerJetpackSlot(int slot) { }
        private void ClearGunLightSlot(int slot) { }
        private void ClearTalkingGunSlot(int slot) { }
        private void ClearBlackHolePresentationSlot(int slot) { }
        private void ClearInstantSingleVisualSlot(int slot) { }
        private void ClearCompanionPetSlot(int slot) { }
        private void ReleaseGhostCorpse(int slot) { }
        private void ReleaseMinimapMarker(int slot) { }
        private void CancelRescueChannel(int slot, byte reason) { }
        private void InvalidatePingSlot(int slot) { }
        private void RemoveRemoteTarget(int slot) { }
        private void RetirePlayerShotPeer(Peer peer) { }
        private void ReleasePresentation(int slot) { presentationRemovals++; }
        private void ResetLobbyReadiness() { }
        private void LogBoth(string value) { }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void BroadcastPacket(byte[] packet) { sent.Add(packet); }

        private static void Check(string name, bool condition)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS|" : "FAIL|") + name);
        }

        private static Guid Person(int slot)
        { return new Guid(slot + 1, 2, 3, new byte[] { 4, 5, 6, 7, 8, 9, 10, 11 }); }

        private static Peer Member(int slot, int handle, uint binding)
        {
            return new Peer { assignedSlot = slot, handle = new PeerHandle { id = handle },
                originBinding = binding, participantId = Person(slot), contentVerified = true };
        }

        private static EtgMultiplayerPlugin Host()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.hosting = host.sessionStarted = true;
            host.wireSessionId = new Guid("12345678-1234-1234-1234-123456789abc");
            host.sessionEpoch = 7;
            host.participantId = Person(0);
            host.localOriginBinding = 10;
            host.rosterRevision = 1;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer peer = Member(slot, 100 + slot, (uint)(10 + slot));
                host.peers.Add(peer.handle, peer);
                host.participants.Add(peer.participantId, peer);
            }
            return host;
        }

        private static EtgMultiplayerPlugin Client(EtgMultiplayerPlugin host)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.SetManualPeer(new PeerHandle { id = 100 });
            client.participantId = Person(2);
            client.mySlot = 2;
            client.localOriginBinding = 12;
            client.sessionStarted = true;
            client.sessionEpoch = host.sessionEpoch;
            client.wireSessionId = host.wireSessionId;
            client.peers.Add(client.manualPeer, Member(0, client.manualPeer.id, 10));
            Roster(host, client);
            foreach (int slot in new[] { 0, 1, 3 })
                client.HandleIdentityAnnouncement(host.BuildIdentityPacket(slot, 1, Person(slot)), client.manualPeer);
            return client;
        }

        private static void Roster(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client)
        {
            host.sent.Clear();
            host.BroadcastRoster();
            client.ApplyRoster(host.sent[0]);
        }

        private static bool Known(EtgMultiplayerPlugin client, int slot, uint binding)
        {
            Peer peer;
            return client.remotePlayers.TryGetValue(slot, out peer) && peer.hasIdentity
                && peer.originBinding == binding && peer.participantId == Person(slot)
                && client.RemoteIdentityAdmitted(slot, binding, peer);
        }

        private static void Reconnect(bool sockets)
        {
            string name = sockets ? "sockets" : "same-peer";
            EtgMultiplayerPlugin host = Host(), client = Client(host);
            Check(name + ".initial-host", Known(client, 0, 10));
            Check(name + ".initial-teammate", Known(client, 1, 11));
            PeerHandle retiredSeat = new PeerHandle { id = 103 };
            host.peers.Remove(retiredSeat);
            host.rosterRevision++;
            Roster(host, client);
            Check(name + ".real-departure-recorded", client.retiredIdentityBindings[3] == 13);
            host.peers.Add(retiredSeat, Member(3, retiredSeat.id, 23));
            host.rosterRevision++;
            Roster(host, client);
            byte[] beforeReconnect = host.BuildIdentityPacket(0, 2, Person(0));
            client.HandleIdentityAnnouncement(beforeReconnect, client.manualPeer);
            IdentityAnnouncementCursor previous = client.identityAnnouncements[0];
            PeerHandle oldHost = client.manualPeer;
            Guid attempt = client.admissionAttemptId;
            int removals = client.presentationRemovals;
            bool reset;
            if (sockets)
            {
                client.activeTransportKind = TransportKind.Steam;
                client.steamSocketsBoundHost = 76561198000000001UL;
                PeerHandle next = new PeerHandle { id = 200 };
                client.steamSocketsTransport = new AdapterBoundary {
                    connected = next, host = client.steamSocketsBoundHost };
                reset = client.RebindSteamClientForReconnect(next, client.steamSocketsBoundHost);
            }
            else reset = client.ReconnectCurrentClient(oldHost);
            Check(name + ".actual-reset-entry", reset && client.persisted == 1 && client.protectedCount == 1);
            Check(name + ".cleanup-retained", client.remotePlayers.Count == 0
                && client.peers.Count == 0 && client.presentationRemovals == removals + 3);
            Check(name + ".local-seat-reset", client.mySlot == 0 && !client.hasRosterRevision
                && client.admissionAttemptId != attempt);
            Check(name + ".host-not-retired", client.retiredIdentityBindings[0] == 0);
            Check(name + ".teammate-not-retired", client.retiredIdentityBindings[1] == 0);
            Check(name + ".prior-retirement-retained", client.retiredIdentityBindings[3] == 13);
            Check(name + ".old-context-invalid", !client.IdentityAnnouncementCurrent(previous));
            Check(name + ".transport-target", sockets
                ? !client.manualPeer.Equals(oldHost) && client.steamSocketsBoundPeer.Equals(client.manualPeer)
                    && client.droppedDeferred == 1
                : client.manualPeer.Equals(oldHost) && client.droppedDeferred == 0);
            client.mySlot = 2;
            client.localOriginBinding = 22;
            client.peers.Add(client.manualPeer, Member(0, client.manualPeer.id, 10));
            client.HandleIdentityAnnouncement(host.BuildIdentityPacket(0, 2, Person(0)), client.manualPeer);
            Check(name + ".roster-still-required", !Known(client, 0, 10));
            host.rosterRevision++;
            Roster(host, client);
            client.HandleIdentityAnnouncement(beforeReconnect, client.manualPeer);
            Check(name + ".old-roster-still-rejected", !Known(client, 0, 10));
            byte[] staleSequence = (byte[])beforeReconnect.Clone();
            Array.Copy(BitConverter.GetBytes(host.rosterRevision), 0, staleSequence, 52, 4);
            client.HandleIdentityAnnouncement(staleSequence, client.manualPeer);
            Check(name + ".old-sequence-still-rejected", !Known(client, 0, 10));
            client.HandleIdentityAnnouncement(host.BuildIdentityPacket(0, 2, Person(0)), client.manualPeer);
            client.HandleIdentityAnnouncement(host.BuildIdentityPacket(1, 3, Person(1)), client.manualPeer);
            byte[] retiredAnnouncement = host.BuildIdentityPacket(3, 4, Person(3));
            Array.Copy(BitConverter.GetBytes(13u), 0, retiredAnnouncement, 24, 4);
            client.HandleIdentityAnnouncement(retiredAnnouncement, client.manualPeer);
            Check(name + ".host-restored", Known(client, 0, 10));
            Check(name + ".teammate-restored", Known(client, 1, 11));
            Check(name + ".recovery-host-resolves", client.ParticipantForSlot(0) == Person(0));
            Check(name + ".departed-seat-stays-retired", !Known(client, 3, 13));
            PeerHandle teammate = new PeerHandle { id = 101 };
            host.peers.Remove(teammate);
            host.rosterRevision++;
            Roster(host, client);
            Check(name + ".new-real-departure-retires", client.retiredIdentityBindings[1] == 11);
            host.peers.Add(teammate, Member(1, teammate.id, 31));
            host.rosterRevision++;
            Roster(host, client);
            byte[] oldBinding = host.BuildIdentityPacket(1, 5, Person(1));
            Array.Copy(BitConverter.GetBytes(11u), 0, oldBinding, 24, 4);
            client.HandleIdentityAnnouncement(oldBinding, client.manualPeer);
            Check(name + ".departed-binding-cannot-revive", !Known(client, 1, 11));
            client.HandleIdentityAnnouncement(host.BuildIdentityPacket(1, 6, Person(1)), client.manualPeer);
            Check(name + ".new-incarnation-admitted", Known(client, 1, 31));
        }

        private static void CustomAppearanceIdentity()
        {
            EtgMultiplayerPlugin host = Host(), owner = Client(host), observer = Client(host);
            owner.mySlot = 1;
            owner.participantId = Person(1);
            owner.localOriginBinding = 11;
            foreach (byte character in new byte[] { 11, 42, 254 })
            {
                byte[] packet = owner.BuildIdentityPacket(1, character, Person(1));
                Check("custom.producer." + character, packet != null);
                host.sent.Clear();
                host.HandleIdentityAnnouncement(packet, new PeerHandle { id = 101 });
                Check("custom.host." + character, Known(host, 1, 11) && host.remotePlayers[1].charIdentity == character);
                if (host.sent.Count != 0) observer.HandleIdentityAnnouncement(host.sent[0], observer.manualPeer);
                Check("custom.relay." + character, Known(observer, 1, 11) && observer.remotePlayers[1].charIdentity == character);
            }
            Check("custom.unknown-is-not-character", owner.BuildIdentityPacket(1, 255, Person(1)) == null);
        }

        private static void HostDeparture()
        {
            EtgMultiplayerPlugin host = Host(), owner = Client(host);
            owner.mySlot = 1;
            owner.participantId = Person(1);
            owner.localOriginBinding = 11;
            PeerHandle sender = new PeerHandle { id = 101 };
            host.HandleIdentityAnnouncement(owner.BuildIdentityPacket(1, 1, Person(1)), sender);
            Check("host.initial-member", Known(host, 1, 11));
            host.RemoveRemotePlayer(1);
            Check("host.true-departure-retires", host.retiredIdentityBindings[1] == 11);
            host.HandleIdentityAnnouncement(owner.BuildIdentityPacket(1, 2, Person(1)), sender);
            Check("host.departed-binding-rejected", !Known(host, 1, 11));
        }

        private static void NonHostLeaveResetsAndIgnoresSlot0Retirement()
        {
            EtgMultiplayerPlugin host = Host();
            EtgMultiplayerPlugin client = Client(host);
            client.mySlot = 3;
            client.participantId = Person(3);
            client.localOriginBinding = 31;
            Roster(host, client);
            client.HandleIdentityAnnouncement(host.BuildIdentityPacket(0, 5, Person(0)), client.manualPeer);
            Check("leave-reset.initial-host", Known(client, 0, 10));

            // Simulate leaving session back to Listening state (not hosting, not IsClient):
            // an expired stray slot-0 packet must NOT retire slot 0, and ResetIdentityAnnouncements
            // must wipe retiredIdentityBindings so rejoining the same wireSessionId admits host again.
            client.hosting = false;
            client.ClearManualPeer();
            client.RetireRemoteIdentity(0, null);
            Check("leave-reset.nonhost-slot0-not-retired", client.retiredIdentityBindings[0] == 0);
            client.retiredIdentityBindings[0] = 10;
            client.ResetIdentityAnnouncements();
            Check("leave-reset.reset-clears-retired", client.retiredIdentityBindings[0] == 0 && client.identityAnnouncementWire == Guid.Empty);
        }

        public static int Main()
        {
            try
            {
                Reconnect(false);
                Reconnect(true);
                HostDeparture();
                CustomAppearanceIdentity();
                NonHostLeaveResetsAndIgnoresSlot0Retirement();
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR|" + error);
                return 2;
            }
            Console.WriteLine("SUMMARY|" + checks + "|" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
