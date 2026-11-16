using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Dungeonator;

public partial class ObjectDatabase<T> where T : class
{
    public readonly List<T> Objects = new List<T>();
}

public partial class PickupObjectDatabase : ObjectDatabase<PickupObject>
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool hosting, ClientRecoveryBlocked, pendingStartSeen;
        private float followLoadTimer = -1f;
        private byte mySlot = 1;
        private PeerHandle manualPeer = new PeerHandle { id = 100 };
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private uint currentEnvelopeBinding;
        private PlayerController fixturePlayer;
        private readonly List<byte[]> sentReports = new List<byte[]>();
        private readonly FixtureReadiness recoveryReadiness = new FixtureReadiness();
        private sealed class FixtureReadiness
        {
            public bool ready = true;
            public string StageName { get { return ready ? "ready" : "waiting"; } }
            public bool AllowGameplayRequest() { return ready; }
        }
        private void ViewportGateRejected(string gate, string detail) { }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sentReports.Add((byte[])packet.Clone()); }

        private static EtgMultiplayerPlugin TeamEndpoint(bool client)
        {
            EtgMultiplayerPlugin plugin = Start(client, true);
            plugin.hosting = !client;
            plugin.generationAssemblyOpen = false;
            plugin.fixturePlayer = new PlayerController();
            Activate(plugin);
            return plugin;
        }

        private static void Activate(EtgMultiplayerPlugin plugin)
        {
            Instance = plugin;
            GameManager.Instance.PrimaryPlayer = plugin.fixturePlayer;
        }

        private Peer AddTeamPeer(int slot)
        {
            Peer peer = new Peer();
            peer.handle = new PeerHandle { id = slot };
            peer.assignedSlot = slot;
            peer.originBinding = originBindings.Bind(Guid.NewGuid(), Guid.NewGuid());
            peers.Add(peer.handle, peer);
            return peer;
        }

        private void Deliver(byte[] packet, Peer peer, uint binding)
        {
            if (!IsCompletePacket(packet) || !IsWorldPayload(packet[4])
                || !WireProtocol.IsPayloadLegalInScope(packet[4], WireProtocol.ScopeRun)) return;
            currentEnvelopeBinding = binding;
            HandleClientWorldPacket(packet, peer.handle);
        }

        private byte[] LatestReport()
        {
            if (sentReports.Count == 0) return new byte[12];
            return sentReports[sentReports.Count - 1];
        }

        private static bool TeamFlag(EtgMultiplayerPlugin host)
        {
            Activate(host);
            return PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem));
        }

        private static void CheckTeamLifecycleChest(EtgMultiplayerPlugin host, bool expectedHeld, string action)
        {
            Activate(host);
            host.OpenGenerationDiag();
            Chest authoritative = Generate(false, 1, true, null);
            int hostCalls = BraveRandom.GeneratorRandom.Calls;
            new Dungeon().FloorReached();
            string snapshot = host.Publish();
            Dictionary<string, string> decoded = new Dictionary<string, string>();
            DecodeGenAuthoritySnapshot(snapshot, decoded);
            EtgMultiplayerPlugin observer = TeamEndpoint(true);
            observer.currentFloorDescriptor.generation = host.currentFloorDescriptor.generation;
            observer.OpenGenerationDiag();
            observer.Receive(snapshot, host.currentFloorDescriptor.generation, host.sessionEpoch);
            Chest replica = Generate(!expectedHeld, 1, true, null);
            int clientCalls = BraveRandom.GeneratorRandom.Calls;
            Instance = null;
            Chest expected = Generate(expectedHeld, 1, true, null);
            Check(decoded.ContainsKey("P:SevenLeafClover") && decoded["P:SevenLeafClover"] == (expectedHeld ? "1" : "0")
                && authoritative.quality == expected.quality && replica.quality == expected.quality
                && hostCalls == clientCalls && clientCalls == BraveRandom.GeneratorRandom.Calls
                && EnvironmentId(EnvironmentChest, authoritative) == EnvironmentId(EnvironmentChest, replica),
                "team-" + action + "-to-snapshot-to-client-native-chest");
            Activate(host);
        }

        private static void TeamLifecycle()
        {
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            Peer peer = host.AddTeamPeer(1);
            EtgMultiplayerPlugin client = TeamEndpoint(true);
            SevenLeafCloverItem item = new SevenLeafCloverItem();
            item.Pickup(client.fixturePlayer);
            byte[] picked = client.LatestReport();
            Check(client.sentReports.Count == 1 && picked[4] == MsgCloverReport && picked[6] == 1,
                "team-pickup-postfix-publishes-native-held-flag");
            host.Deliver(picked, peer, peer.originBinding);
            Check(peer.hasClover && TeamFlag(host), "team-pickup-report-consumed-by-host-or");
            CheckTeamLifecycleChest(host, true, "pickup");
            Activate(client);
            client.fixturePlayer.CallerDrop(item);
            byte[] dropped = client.LatestReport();
            Check(client.sentReports.Count == 2 && dropped[6] == 0 && !PassiveItem.LocalFlag,
                "team-drop-postfix-publishes-native-cleared-flag");
            host.Deliver(dropped, peer, peer.originBinding);
            Check(!peer.hasClover && !TeamFlag(host), "team-drop-report-removes-host-effect");
            CheckTeamLifecycleChest(host, false, "drop");
            Activate(client);
            SevenLeafCloverItem destroyed = new SevenLeafCloverItem();
            destroyed.Pickup(client.fixturePlayer);
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            AccessTools.DeclaredMethod(typeof(SevenLeafCloverItem), "OnDestroy").Invoke(destroyed, null);
            Check(client.sentReports.Count == 4 && client.LatestReport()[6] == 0 && !PassiveItem.LocalFlag,
                "team-destroy-postfix-publishes-native-cleared-flag");
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(!TeamFlag(host), "team-destroy-report-removes-host-effect");
            CheckTeamLifecycleChest(host, false, "destroy");
            Activate(client);
            SevenLeafCloverItem first = new SevenLeafCloverItem(), second = new SevenLeafCloverItem();
            first.Pickup(client.fixturePlayer);
            second.Pickup(client.fixturePlayer);
            client.fixturePlayer.CallerDrop(first);
            Check(client.LatestReport()[6] == 1 && PassiveItem.ActiveFlagItems[client.fixturePlayer][typeof(SevenLeafCloverItem)] == 1,
                "team-dropping-one-of-two-local-clovers-keeps-native-flag");
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(TeamFlag(host), "team-native-count-is-reported-as-one-boolean");
            Peer remaining = host.AddTeamPeer(2);
            EtgMultiplayerPlugin otherHolder = TeamEndpoint(true);
            otherHolder.mySlot = 2;
            SevenLeafCloverItem otherItem = new SevenLeafCloverItem();
            otherItem.Pickup(otherHolder.fixturePlayer);
            host.Deliver(otherHolder.LatestReport(), remaining, remaining.originBinding);
            Activate(client);
            client.fixturePlayer.CallerDrop(second);
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(!peer.hasClover && remaining.hasClover && TeamFlag(host), "team-one-remote-holder-dropping-preserves-other-holder");
            Activate(otherHolder);
            otherHolder.fixturePlayer.CallerDrop(otherItem);
            host.Deliver(otherHolder.LatestReport(), remaining, remaining.originBinding);
            Check(!TeamFlag(host), "team-final-remote-holder-dropping-clears-or");
        }

        private static void TeamPacketAndOrder()
        {
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            Peer peer = host.AddTeamPeer(1);
            Check(!peer.hasClover && peer.cloverSequence == 0 && !TeamFlag(host), "team-unreported-peer-does-not-grant-clover");
            EtgMultiplayerPlugin client = TeamEndpoint(true);
            client.PublishCloverReport();
            byte[] empty = client.LatestReport();
            host.Deliver(empty, peer, peer.originBinding);
            Check(empty.Length == 12 && empty[5] == 1 && empty[7] == WireProtocol.Revision
                && BitConverter.ToUInt32(empty, 8) == 1 && peer.cloverSequence == 1 && !TeamFlag(host),
                "team-false-report-real-12-byte-codec-and-consumption");
            Activate(client);
            SevenLeafCloverItem item = new SevenLeafCloverItem();
            item.Pickup(client.fixturePlayer);
            byte[] held = client.LatestReport();
            host.Deliver(held, peer, peer.originBinding);
            host.Deliver(empty, peer, peer.originBinding);
            Check(peer.hasClover && peer.cloverSequence == 2, "team-older-false-cannot-overwrite-new-true");
            byte[] duplicate = (byte[])held.Clone();
            duplicate[6] = 0;
            host.Deliver(duplicate, peer, peer.originBinding);
            Check(peer.hasClover && peer.cloverSequence == 2, "team-duplicate-sequence-does-not-overwrite");
            Activate(client);
            client.fixturePlayer.CallerDrop(item);
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            host.Deliver(held, peer, peer.originBinding);
            Check(!peer.hasClover && peer.cloverSequence == 3, "team-older-true-cannot-resurrect-dropped-clover");
            foreach (string fault in new[] { "length", "magic", "slot-zero", "slot-large", "flag", "revision", "sequence-zero" })
            {
                byte[] bad = (byte[])held.Clone();
                if (fault == "length") Array.Resize(ref bad, 13);
                if (fault == "magic") bad[0] ^= 1;
                if (fault == "slot-zero") bad[5] = 0;
                if (fault == "slot-large") bad[5] = 4;
                if (fault == "flag") bad[6] = 8;
                if (fault == "revision") bad[7]--;
                if (fault == "sequence-zero") Array.Clear(bad, 8, 4);
                Check(!IsCompletePacket(bad), "team-packet-boundary-rejects-" + fault);
            }
            TransportOpcodePolicy row;
            Check(IsWorldPayload(MsgCloverReport) && WireProtocol.ScopeOf(MsgCloverReport) == WireProtocol.ScopeRun
                && !WireProtocol.IsPayloadLegalInScope(MsgCloverReport, WireProtocol.ScopeFloor)
                && EtgMultiplayerTransportPolicy.TryGet(MsgCloverReport, out row)
                && row.Delivery == DeliveryKind.ReliableNoNagle, "team-real-world-run-scope-and-reliable-policy");
            Activate(client);
            client.cloverReportSequence = uint.MaxValue;
            client.PublishCloverReport();
            peer.cloverSequence = uint.MaxValue;
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(BitConverter.ToUInt32(client.LatestReport(), 8) == 1 && peer.cloverSequence == 1,
                "team-sequence-wrap-skips-zero-and-is-newer");
        }

        private static void TeamReadinessAndPolling()
        {
            EtgMultiplayerPlugin client = TeamEndpoint(true);
            new SevenLeafCloverItem().Pickup(client.fixturePlayer);
            client.TickCloverThroughUpdate(0.49f);
            Check(client.sentReports.Count == 1, "team-event-report-defers-heartbeat-for-half-second");
            client.TickCloverThroughUpdate(0.02f);
            Check(client.sentReports.Count == 2 && BitConverter.ToUInt32(client.LatestReport(), 8) == 2,
                "team-real-update-call-republishes-at-half-second");
            client.fixturePlayer.healthHaver.IsDead = true;
            client.TickCloverThroughUpdate(0.5f);
            Check(client.sentReports.Count == 3 && client.LatestReport()[6] == 1,
                "team-death-preserves-native-flag-and-report");
            foreach (string gate in new[] { "session", "slot", "loading", "recovery", "foyer", "follow-load", "pending-start", "player", "health", "rigidbody", "room" })
            {
                client = TeamEndpoint(true);
                if (gate == "session") client.sessionStarted = false;
                if (gate == "slot") client.mySlot = 0;
                if (gate == "loading") GameManager.Instance.IsLoadingLevel = true;
                if (gate == "recovery") client.ClientRecoveryBlocked = true;
                if (gate == "foyer") GameManager.Instance.IsFoyer = true;
                if (gate == "follow-load") client.followLoadTimer = 0;
                if (gate == "pending-start") client.pendingStartSeen = true;
                if (gate == "player") GameManager.Instance.PrimaryPlayer = null;
                if (gate == "health") client.fixturePlayer.healthHaver = null;
                if (gate == "rigidbody") client.fixturePlayer.specRigidbody = null;
                if (gate == "room") client.fixturePlayer.CurrentRoom = null;
                CloverHoldingChanged();
                client.TickCloverThroughUpdate(1f);
                Check(client.sentReports.Count == 0, "team-no-report-when-" + gate);
                GameManager.Instance.IsLoadingLevel = GameManager.Instance.IsFoyer = false;
            }
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            new SevenLeafCloverItem().Pickup(host.fixturePlayer);
            host.TickCloverThroughUpdate(1f);
            Check(host.sentReports.Count == 0 && TeamFlag(host), "team-host-native-holder-does-not-uplink");
            host.sessionStarted = false;
            PassiveItem.LocalFlag = false;
            Peer peer = host.AddTeamPeer(1);
            peer.hasClover = true;
            Check(!TeamFlag(host), "team-offline-host-does-not-use-remote-or");
            Instance = null;
            CloverHoldingChanged();
            Check(!PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem)), "team-no-instance-leaves-native-result");
        }

        private static void TeamBindingAndReset()
        {
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            Peer peer = host.AddTeamPeer(1);
            EtgMultiplayerPlugin client = TeamEndpoint(true);
            new SevenLeafCloverItem().Pickup(client.fixturePlayer);
            byte[] report = client.LatestReport();
            host.Deliver(report, peer, peer.originBinding + 100);
            Check(!peer.hasClover && peer.cloverSequence == 0, "team-wrong-origin-binding-cannot-report");
            host.peers.Remove(peer.handle);
            host.Deliver(report, peer, peer.originBinding);
            Check(!peer.hasClover, "team-unknown-connection-cannot-report");
            host.peers.Add(peer.handle, peer);
            foreach (string gate in new[] { "not-host", "unassigned", "recovery", "barrier" })
            {
                host.hosting = gate != "not-host";
                peer.assignedSlot = gate == "unassigned" ? 0 : 1;
                peer.recoveryRequired = gate == "recovery";
                host.recoveryReadiness.ready = gate != "barrier";
                host.Deliver(report, peer, peer.originBinding);
                Check(!peer.hasClover && peer.cloverSequence == 0, "team-host-consumer-gate-" + gate);
            }
            host.hosting = true;
            peer.assignedSlot = 1;
            peer.recoveryRequired = false;
            host.recoveryReadiness.ready = true;
            byte[] claimedOther = (byte[])report.Clone();
            claimedOther[5] = 2;
            Peer other = host.AddTeamPeer(2);
            host.Deliver(claimedOther, peer, peer.originBinding);
            Check(peer.hasClover && !other.hasClover, "team-report-applies-to-connection-not-claimed-slot");
            uint oldBinding = peer.originBinding;
            host.ReleasePeerOrigin(peer);
            Guid participant, incarnation;
            Check(!peer.hasClover && peer.cloverSequence == 0 && peer.originBinding == 0
                && !host.originBindings.TryResolve(oldBinding, out participant, out incarnation), "team-reconnect-release-clears-clover-and-old-origin");
            peer.originBinding = host.originBindings.Bind(Guid.NewGuid(), Guid.NewGuid());
            host.Deliver(report, peer, oldBinding);
            Check(!peer.hasClover && peer.cloverSequence == 0, "team-old-origin-does-not-contaminate-rebound-seat");
            host.Deliver(report, peer, peer.originBinding);
            Check(peer.hasClover && peer.cloverSequence == 1, "team-rebound-seat-accepts-new-sequence-one");
            host.peers.Remove(peer.handle);
            Peer fresh = host.AddTeamPeer(1);
            Check(!fresh.hasClover && fresh.cloverSequence == 0 && !TeamFlag(host), "team-new-seat-does-not-inherit-previous-holder");
            host.Deliver(report, fresh, fresh.originBinding);
            host.generationRemoteClover = true;
            host.cloverReportSequence = 90;
            host.cloverReportTimer = 0.4f;
            host.ResetCombatSession();
            Check(!fresh.hasClover && fresh.cloverSequence == 0 && !host.generationRemoteClover
                && host.cloverReportSequence == 0 && host.cloverReportTimer == 0, "team-session-reset-clears-all-clover-state");
            Activate(client);
            client.ResetCombatSession();
            client.TickCloverThroughUpdate(0f);
            Check(BitConverter.ToUInt32(client.LatestReport(), 8) == 1 && client.LatestReport()[6] == 1,
                "team-client-reset-reports-existing-native-flag-from-sequence-one");
        }

        private static void TeamEligibility()
        {
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            Peer peer = host.AddTeamPeer(1);
            peer.hasClover = true;
            foreach (string state in new[] { "active", "unassigned", "timeout", "recovery", "transport-recovery" })
            {
                peer.assignedSlot = state == "unassigned" ? 0 : 1;
                peer.lastRx = state == "timeout" ? PeerTimeout : 0;
                peer.recoveryRequired = state == "recovery";
                peer.transportRecoveryPending = state == "transport-recovery";
                Check(TeamFlag(host) == (state == "active"), "team-remote-eligibility-" + state);
            }
            peer.transportRecoveryPending = false;
            PassiveItem.ActiveFlagItems[host.fixturePlayer] = new Dictionary<Type, int> { { typeof(OtherPassiveItem), 0 } };
            Check(!PassiveItem.IsFlagSetAtAll(typeof(OtherPassiveItem)), "team-remote-clover-does-not-modify-other-passive-types");
        }

        private static void TeamGenerationChain()
        {
            foreach (int holders in new[] { 0, 1, 2, 3 })
            foreach (int seed in new[] { 1, 3 })
            {
                EtgMultiplayerPlugin host = TeamEndpoint(false);
                for (int slot = 1; slot <= 3; slot++)
                {
                    Peer peer = host.AddTeamPeer(slot);
                    EtgMultiplayerPlugin holder = TeamEndpoint(true);
                    holder.mySlot = (byte)slot;
                    if (slot <= holders) new SevenLeafCloverItem().Pickup(holder.fixturePlayer);
                    else holder.PublishCloverReport();
                    host.Deliver(holder.LatestReport(), peer, peer.originBinding);
                }
                Activate(host);
                host.OpenGenerationDiag();
                Chest hostChest = Generate(false, seed, true, null);
                int calls = BraveRandom.GeneratorRandom.Calls;
                new Dungeon().FloorReached();
                string snapshot = host.Publish();
                Dictionary<string, string> decoded = new Dictionary<string, string>();
                DecodeGenAuthoritySnapshot(snapshot, decoded);
                Check(decoded.ContainsKey("P:SevenLeafClover") && decoded["P:SevenLeafClover"] == (holders > 0 ? "1" : "0"),
                    "team-reported-holders-to-generation-snapshot-" + holders + "-seed-" + seed);
                EtgMultiplayerPlugin client = TeamEndpoint(true);
                client.OpenGenerationDiag();
                client.Receive(snapshot, 1, 7);
                Chest clientChest = Generate(false, seed, true, null);
                int clientCalls = BraveRandom.GeneratorRandom.Calls;
                Instance = null;
                Chest expected = Generate(holders > 0, seed, true, null);
                int expectedCalls = BraveRandom.GeneratorRandom.Calls;
                Check(hostChest.quality == expected.quality && clientChest.quality == expected.quality
                    && hostChest.transform.position.x == clientChest.transform.position.x
                    && EnvironmentId(EnvironmentChest, hostChest) == EnvironmentId(EnvironmentChest, clientChest)
                    && calls == expectedCalls && clientCalls == expectedCalls,
                    "team-client-native-branch-and-single-or-rng-" + holders + "-seed-" + seed);
                Console.WriteLine("TEAM_CHAIN holders=" + holders + " seed=" + seed + " host=" + hostChest.quality
                    + " client=" + clientChest.quality + " expected=" + expected.quality + " rng=" + calls + "/" + expectedCalls);
            }
        }

        private static void TeamGenerationFreeze()
        {
            foreach (bool initiallyHeld in new[] { false, true })
            {
                EtgMultiplayerPlugin host = TeamEndpoint(false);
                Peer peer = host.AddTeamPeer(1);
                EtgMultiplayerPlugin client = TeamEndpoint(true);
                SevenLeafCloverItem item = new SevenLeafCloverItem();
                if (initiallyHeld) item.Pickup(client.fixturePlayer); else client.PublishCloverReport();
                host.Deliver(client.LatestReport(), peer, peer.originBinding);
                Activate(host);
                host.OpenGenerationDiag();
                Check(TeamFlag(host) == initiallyHeld, "team-generation-captures-opening-remote-or-" + initiallyHeld);
                Activate(client);
                if (initiallyHeld) client.fixturePlayer.CallerDrop(item); else item.Pickup(client.fixturePlayer);
                host.Deliver(client.LatestReport(), peer, peer.originBinding);
                Check(peer.hasClover == !initiallyHeld && TeamFlag(host) == initiallyHeld,
                    "team-new-report-does-not-change-open-generation-" + initiallyHeld);
                PassiveItem.LocalFlag = true;
                Check(TeamFlag(host), "team-local-native-flag-remains-live-during-generation-" + initiallyHeld);
                PassiveItem.LocalFlag = false;
                TeamFlag(host);
                new Dungeon().FloorReached();
                Dictionary<string, string> decoded = new Dictionary<string, string>();
                DecodeGenAuthoritySnapshot(host.Publish(), decoded);
                Check(decoded["P:SevenLeafClover"] == (initiallyHeld ? "1" : "0") && TeamFlag(host) == !initiallyHeld,
                    "team-frozen-snapshot-and-live-post-generation-or-" + initiallyHeld);
                host.currentFloorDescriptor.generation++;
                host.OpenGenerationDiag();
                Check(TeamFlag(host) == !initiallyHeld, "team-next-floor-captures-new-report-" + initiallyHeld);
            }
        }

        private static CheckpointPlayer SavedCloverPlayer(byte slot, params int[] pickupIds)
        {
            CheckpointPlayer player = new CheckpointPlayer { slot = slot, inventory = new RecoveryInventory() };
            foreach (int pickupId in pickupIds)
                player.inventory.passives.Add(new RecoveryEquipment { state = new PickupState { pickupId = pickupId } });
            return player;
        }

        private static void TeamCheckpointGeneration()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            PickupObjectDatabase.Instance.Objects.Add(new PickupObject());
            PickupObjectDatabase.Instance.Objects.Add(new PassiveItem());
            PickupObjectDatabase.Instance.Objects.Add(new SevenLeafCloverItem());
            PickupObjectDatabase.Instance.Objects.Add(new SevenLeafCloverItem());
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            host.hostContinuationPending = true;
            host.continuingHostCheckpoint = new HostCheckpoint();
            host.continuingHostCheckpoint.players.Add(0, SavedCloverPlayer(0, 1));
            host.continuingHostCheckpoint.players.Add(2, SavedCloverPlayer(2, 1, 2, 3));
            host.OpenGenerationDiag();
            Check(host.peers.Count == 0 && host.generationRemoteClover && TeamFlag(host),
                "team-checkpoint-remote-clover-first-layer-without-reports");
            Check(!PassiveItem.IsFlagSetForCharacter(host.fixturePlayer, typeof(SevenLeafCloverItem))
                && !host.RemoteTeamHasClover() && host.peers.Count == 0,
                "team-checkpoint-does-not-create-peer-or-native-holding");
            CheckTeamLifecycleChest(host, true, "checkpoint-first-layer");
            Check(!host.RemoteTeamHasClover() && !TeamFlag(host),
                "team-checkpoint-effect-ends-with-generation-window");
            Peer unrelated = host.AddTeamPeer(1);
            Peer restored = host.AddTeamPeer(2);
            host.OpenGenerationDiag();
            Check(host.generationRemoteClover && !unrelated.hasClover && unrelated.cloverSequence == 0
                && !restored.hasClover && restored.cloverSequence == 0 && !host.RemoteTeamHasClover(),
                "team-checkpoint-never-forges-existing-peer-report-state");
            host.hostContinuationPending = false;
            host.currentFloorDescriptor.generation++;
            host.hostDungeonLayoutFloor = host.currentFloorDescriptor.generation;
            host.OpenGenerationDiag();
            Check(host.continuingHostCheckpoint != null && !host.generationRemoteClover && !TeamFlag(host),
                "team-finished-continuation-does-not-reuse-old-checkpoint-next-floor");
            CheckTeamLifecycleChest(host, false, "checkpoint-finished-next-floor");

            host = TeamEndpoint(false);
            host.hostContinuationPending = true;
            host.continuingHostCheckpoint = new HostCheckpoint();
            host.continuingHostCheckpoint.players.Add(0, SavedCloverPlayer(0, 2));
            host.continuingHostCheckpoint.players.Add(1, SavedCloverPlayer(1, 1));
            host.OpenGenerationDiag();
            Check(!host.generationRemoteClover && !TeamFlag(host),
                "team-checkpoint-host-only-item-cannot-replace-native-flag");
            new SevenLeafCloverItem().Pickup(host.fixturePlayer);
            Check(!host.generationRemoteClover && TeamFlag(host),
                "team-checkpoint-host-native-restoration-remains-live");

            foreach (string state in new[] { "no-clover", "empty", "no-checkpoint", "non-passive", "missing-pickup", "client" })
            {
                EtgMultiplayerPlugin endpoint = TeamEndpoint(state == "client");
                endpoint.hostContinuationPending = true;
                endpoint.continuingHostCheckpoint = new HostCheckpoint();
                CheckpointPlayer saved = SavedCloverPlayer(1, state == "missing-pickup" ? 99 : state == "client" ? 2 : 1);
                if (state != "empty") endpoint.continuingHostCheckpoint.players.Add(1, saved);
                if (state == "no-checkpoint") endpoint.continuingHostCheckpoint = null;
                if (state == "non-passive")
                {
                    saved.inventory.guns.Add(new RecoveryEquipment { state = new PickupState { pickupId = 2 } });
                    saved.inventory.actives.Add(new RecoveryEquipment { state = new PickupState { pickupId = 3 } });
                }
                endpoint.OpenGenerationDiag();
                Check(!endpoint.generationRemoteClover && !TeamFlag(endpoint), "team-checkpoint-ignores-" + state);
            }
        }

        private static int RunTeam(Harmony harmony, string variant)
        {
            foreach (string method in new[] { "Pickup", "Drop", "OnDestroy" })
            {
                Patches patches = Harmony.GetPatchInfo(AccessTools.DeclaredMethod(typeof(SevenLeafCloverItem), method));
                Check(patches != null && patches.Postfixes.Any(patch => patch.PatchMethod.Name == "CloverHoldingChanged"),
                    "team-real-installer-hooks-" + method);
            }
            TeamLifecycle();
            TeamPacketAndOrder();
            TeamReadinessAndPolling();
            TeamBindingAndReset();
            TeamEligibility();
            TeamGenerationChain();
            TeamGenerationFreeze();
            TeamCheckpointGeneration();
            Console.WriteLine("CLOVER976 checks=" + checks + " failures=" + failures + " variant=" + variant);
            Console.WriteLine("BOUNDARY real product Clover/authority/Harmony, native extracted flags/item/database lookup/generation prefix; base inventory, asset list and Unity objects, socket send, readiness provider and envelope harness are substitutes; checkpoint data fields and world dispatch/reset statements are selected product slices, no checkpoint codec/restore execution; no game/network/Wwise execution; no WINDOW");
            return failures == 0 ? 0 : 1;
        }
    }
}
