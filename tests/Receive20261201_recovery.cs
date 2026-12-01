using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public uint originBinding, connectionGeneration;
            public Guid participantId;
            public PeerHandle handle;
            public int assignedSlot = 1, environmentInFlight;
            public bool recoveryRequired;
            public float lastRx;
            public bool contentVerified, hasIdentity;
            public byte charIdentity;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private uint currentEnvelopeBinding = 17;
        private bool hosting;
        private sealed class Readiness { public bool GameplayAllowed = true; }
        private readonly Readiness recoveryReadiness = new Readiness();
        private readonly NpcTradeInbox npcTradeInbox = new NpcTradeInbox();
        private readonly List<NpcTradeOutbound> npcTradeOutgoing = new List<NpcTradeOutbound>();
        private readonly Dictionary<string, float> npcTradeNextSend = new Dictionary<string, float>();
        private readonly Func<byte[], bool, byte[]> NpcTradeEquipmentProjection = (bytes, toWire) => bytes;
        private List<NpcTrade> npcTrades = new List<NpcTrade>(), npcTradeHostCandidate;
        private readonly HashSet<int> npcTradeNativePayments = new HashSet<int>();
        private bool npcTradeGrantActive, npcTradeWriting, npcTradeHostInventoryMismatch;
        private object npcTradeClaimInFlight;
        private int npcTradeGeneration, npcTradePersistedGeneration = -1, nextPickupNetId = 1;
        private Guid npcTradeLoadedBranch;
        private uint npcTradeLoadedEpoch;
        private sealed class NpcTradeAction
        {
            public Guid operation, payment;
            public bool nativeStarted, nativeDebitEntered, rejected;
        }
        private readonly Dictionary<int, NpcTradeAction> npcTradeActions = new Dictionary<int, NpcTradeAction>();
        private bool npcHostJournalDirty, npcHostJournalWriting;
        private int npcHostJournalGeneration;
        private string fixtureNpcPath;
        private sealed class NpcHostJournal
        {
            public Guid host, branch;
            public uint epoch;
            public int floor;
            public Inventory inventory;
            public List<int> records;
            public byte[] transactions, crest;
        }
        private int storageEntries, nativeEntries, nativeThread;
        private bool nativeReservationReady = true;
        private readonly List<byte[]> sentRecoveryPackets = new List<byte[]>();
        private Guid CurrentBranchId() { return wallet.BranchId; }
        private Guid NpcAuthorityBranch() { return wallet.BranchId; }
        private bool NpcTradeStorageReady() { return true; }
        private bool EnsureNpcHostTransactions() { storageEntries++; return true; }
        private void ReportNpcInteractionError(Exception error) { errors.Add(error.Message); }
        private void SetNpcTradeAdmission(NpcTradeAction action, NpcTrade trade) { }
        private void CancelNpcTradeAction(NpcTradeAction action) { action.rejected = true; }
        private bool ValidateNpcReservationNative(NpcTrade trade, NpcTradePayment payment, int slot)
        {
            nativeEntries++;
            nativeThread = Thread.CurrentThread.ManagedThreadId;
            return nativeReservationReady;
        }
        private static bool HarmlessUnreservedNpcTrade(NpcTrade trade) { return true; }
        private object ResolveNpcService(NpcTrade trade) { return new object(); }
        private sealed class RecoveryEquipment { public PickupState state = new PickupState(); }
        private static RecoveryEquipment DecodeNpcTradeEquipment(byte[] bytes) { return new RecoveryEquipment(); }
        private sealed class Gun { }
        private static class PickupObjectDatabase { public static object GetById(int id) { return new Gun(); } }
        private bool NpcRemoteInReach(int slot, Vector2 target, float range, out Peer peer) { peer = null; return true; }
        private bool NpcHostJournalCurrent(PlayerController player, Guid owner, Guid branch, uint epoch, int floor)
        { return !IsClient && sessionStarted && owner == participantId && branch == CurrentBranchId() && epoch == sessionEpoch && floor == hostFloorCounter; }
        private Inventory CaptureCrestRecoveryInventory(PlayerController player, out byte[] crest)
        { crest = CaptureFixtureCrest(); return new Inventory { currency = snapshotCurrency }; }
        private List<int> CaptureNpcContributions(Inventory inventory) { return new List<int>(); }
        private void CaptureNpcHostTransactions(NpcHostJournal journal)
        { journal.transactions = NpcTradeCodec.Encode(npcTradeHostCandidate ?? npcTrades); }
        private string NpcHostJournalPath(Guid owner, Guid branch, uint epoch) { return fixtureNpcPath; }
        private static byte[] EncodeNpcHostJournal(NpcHostJournal journal)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(journal.transactions.Length);
                writer.Write(journal.transactions);
                writer.Write(journal.crest);
                return stream.ToArray();
            }
        }
        private static NpcHostJournal DecodeNpcHostJournal(byte[] payload)
        {
            using (var reader = new BinaryReader(new MemoryStream(payload)))
                return new NpcHostJournal { transactions = reader.ReadBytes(reader.ReadInt32()) };
        }
        private static void ValidateNpcHostSuccessor(NpcHostJournal before, NpcHostJournal after)
        { NpcTradeCodec.ValidateSuccessor(NpcTradeCodec.Decode(before.transactions), NpcTradeCodec.Decode(after.transactions)); }

        private sealed class CrestDoorBinding { }
        private readonly Dictionary<Guid, CrestOfferingTransaction> crestOfferings = new Dictionary<Guid, CrestOfferingTransaction>();
        private readonly Dictionary<Guid, PassiveItem> crestOfferingItems = new Dictionary<Guid, PassiveItem>();
        private uint crestOfferingEpoch;
        private bool clientJournalRestoreActive, CheckpointLocalBlocked;
        private sealed class PassiveItem { public int PickupObjectId; }
        private sealed class CrestDoorOffering { public PlayerController player; public PassiveItem item; public int pickupId; }
        private List<CrestDoorOffering> crestDoorOfferingScope;
        private const float EnvironmentRequestTotalTimeout = 10f;
        private const int PendingHostRequestCapacity = 64, PendingHostRequestPerConnection = 8;
        private int pendingHostEnvironmentCount;
        private sealed class PendingEnvironmentRequest
        {
            public CrestOfferingFrame crestOffering;
            public int slot, floor;
            public uint epoch, connectionGeneration;
            public float receivedAt;
        }
        private sealed class HostEnvironmentQueue { public readonly Queue<PendingEnvironmentRequest> requests = new Queue<PendingEnvironmentRequest>(); }
        private readonly HostEnvironmentQueue fixtureEnvironmentQueue = new HostEnvironmentQueue();
        private HostEnvironmentQueue HostEnvironmentQueueFor(Peer peer) { return fixtureEnvironmentQueue; }
        private bool FloorAlreadyStandsHere(FloorDescriptor floor) { return true; }
        private Guid fixtureCrestToken;
        private Guid CurrentCrestToken() { return fixtureCrestToken; }
        private void ReleaseCrestRequest(CrestOfferingTransaction transaction) { }
        private void RejectCrestOffering(CrestOfferingTransaction transaction) { transaction.cancelled = true; }
        private void StartCommittedCrestDoor(CrestOfferingTransaction transaction) { nativeEntries++; }
        private void SendCrestOffering(CrestOfferingTransaction transaction, Guid owner, CrestOfferingCommand command)
        { sentRecoveryPackets.Add(CrestOfferingWire.Build(CrestOfferingWire.Copy(transaction.frame, command))); }
        private byte[] CaptureFixtureCrest()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                foreach (var transaction in crestOfferings.Values)
                {
                    writer.Write(transaction.frame.operation.ToByteArray());
                    writer.Write(transaction.committed);
                    writer.Write(transaction.localApplied);
                    foreach (var offering in transaction.frame.offerings)
                    { writer.Write(offering.Key.ToByteArray()); writer.Write(offering.Value.ToByteArray()); }
                }
                return stream.ToArray();
            }
        }

        private NpcOxProgress npcOxLocal;
        private bool npcOxAwaitingSnapshot;
        private void ApplyNpcOxPersonalProgress(NpcOxProgress progress) { nativeEntries++; snapshotCurrency++; }
        private void RetireNpcOxTakenSources() { nativeEntries++; }
        private void ShowNpcOxSources() { nativeEntries++; }
        private uint gunSoulWorldHistoryApplied, localBonfireSequence;
        private bool gunSoulWorldOnlineResultApplied, gunSoulWorldRecoveryReady;
        private byte[] pendingGunSoulBonfire;
        private sealed class GunSoulFrame { public uint sequence; public byte phase, members; }
        private sealed class GunSoulPlan { public GunSoulFrame frame; public readonly Dictionary<int, byte> receipts = new Dictionary<int, byte>(); }
        private GunSoulPlan gunSoulReset;
        private void HandleGunSoulWorldRequest(byte[] packet, int slot) { }
        private void CompleteGunSoulWorldRecovery() { gunSoulWorldOnlineResultApplied = gunSoulWorldRecoveryReady = false; }
        private void ReleaseRecoveryProtection() { }

        private static EtgMultiplayerPlugin ReceivePlugin(string name, bool client)
        {
            var plugin = Create(name);
            plugin.IsClient = client;
            plugin.hosting = !client;
            plugin.fixtureNpcPath = Path.Combine(output, name + "-npc.bin");
            plugin.peers[plugin.manualPeer] = new Peer {
                originBinding = client ? 0u : plugin.currentEnvelopeBinding,
                participantId = client ? plugin.host : Guid.NewGuid(), connectionGeneration = 1, handle = plugin.manualPeer };
            return plugin;
        }
        private static NpcTrade Draft(EtgMultiplayerPlugin plugin, bool fromHost)
        {
            var trade = new NpcTrade { id = Guid.NewGuid(), service = Guid.NewGuid(), kind = 1,
                host = fromHost ? plugin.host : plugin.participantId,
                participant = fromHost ? plugin.participantId : plugin.peers[plugin.manualPeer].participantId,
                branch = plugin.CurrentBranchId(), epoch = plugin.sessionEpoch, floor = 1 };
            trade.payments.Add(new NpcTradePayment { id = Guid.NewGuid(), equipment = new byte[] { 1 },
                stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting });
            return trade;
        }
        private static List<byte[]> TradePackets(NpcTrade trade, byte type)
        { return NpcTradeWire.Encode(type, NpcTradeCommand.Reserve, NpcTradeWire.Payload(trade, trade.payments[0].id)); }
        private static void ReceiveCases()
        {
            var hostPlugin = ReceivePlugin("receive-host", false);
            NpcTrade request = Draft(hostPlugin, false);
            request.payments[0].equipment = new byte[3000];
            List<byte[]> fragments = TradePackets(request, MsgNpcTradeRequest);
            int before = writes;
            foreach (byte[] packet in fragments) hostPlugin.HandleNpcTradeRequest(packet, hostPlugin.manualPeer);
            Check(hostPlugin.storageEntries == 0 && hostPlugin.nativeEntries == 0 && writes == before
                && hostPlugin.npcTradeOutgoing.Count == 0 && hostPlugin.npcTrades.Count == 0,
                "npc-request-receive-has-no-read-write-native-work-or-commit-reply");
            hostPlugin.currentEnvelopeBinding = 99;
            hostPlugin.TickRecoveryReceive();
            var durable = DecodeNpcHostJournal(ReadRecoveryFile(hostPlugin.fixtureNpcPath, RecoveryKindNpcHost));
            Check(hostPlugin.npcTrades.Count == 1 && NpcTradeCodec.Decode(durable.transactions)[0].payments[0].authorized
                && hostPlugin.npcTradeOutgoing[0].command == NpcTradeCommand.Reserve,
                "npc-request-fragments-commit-real-file-before-success-reply");
            Check(hostPlugin.currentEnvelopeBinding == 99 && hostPlugin.nativeThread == Thread.CurrentThread.ManagedThreadId
                && hostPlugin.nativeThread != writeThread, "deferred-binding-restored-and-native-work-stays-on-business-thread");

            var failed = ReceivePlugin("receive-host-fail", false);
            request = Draft(failed, false);
            failWrite = true;
            foreach (var packet in TradePackets(request, MsgNpcTradeRequest)) failed.HandleNpcTradeRequest(packet, failed.manualPeer);
            failed.TickRecoveryReceive();
            Check(failed.npcTrades.Count == 0 && failed.npcTradeOutgoing[0].command == NpcTradeCommand.Rejected
                && failed.errors.Count > 0 && !File.Exists(failed.fixtureNpcPath),
                "npc-write-failure-never-publishes-authority-or-success");
            failWrite = false;
            failed.npcTradeOutgoing.Clear();
            foreach (var packet in TradePackets(request, MsgNpcTradeRequest)) failed.HandleNpcTradeRequest(packet, failed.manualPeer);
            failed.TickRecoveryReceive();
            Check(failed.npcTrades.Count == 1 && failed.npcTradeOutgoing[0].command == NpcTradeCommand.Reserve,
                "npc-retransmit-after-failed-write-commits-once");

            var client = ReceivePlugin("receive-client", true);
            NpcTrade local = Draft(client, true);
            client.npcTrades.Add(local);
            NpcTrade reply = NpcTradeCodec.Copy(local);
            reply.payments[0].authorized = true;
            before = writes;
            foreach (var packet in TradePackets(reply, MsgNpcTradeReply)) client.HandleNpcTradeReply(packet);
            Check(!client.npcTrades[0].payments[0].authorized && client.captures == 0 && writes == before,
                "npc-reply-receive-does-not-advance-local-evidence-or-write");
            failWrite = true;
            client.TickRecoveryReceive();
            Check(client.npcTradePersistedGeneration < client.npcTradeGeneration && client.clientRecoveryWrites == 0,
                "client-trade-durable-generation-stays-behind-failed-write");
            failWrite = false;
            foreach (var packet in TradePackets(reply, MsgNpcTradeReply)) client.HandleNpcTradeReply(packet);
            client.TickRecoveryReceive();
            byte[] clientBytes = ReadRecoveryFile(client.clientRecoveryPath, 2);
            byte[] transactions = new byte[BitConverter.ToInt32(clientBytes, 8)];
            Array.Copy(clientBytes, 12, transactions, 0, transactions.Length);
            Check(client.npcTradePersistedGeneration == client.npcTradeGeneration
                && NpcTradeCodec.Decode(transactions)[0].payments[0].authorized,
                "client-transport-binding-zero-still-persists-authoritative-reply-before-durable-generation");

            var crest = ReceivePlugin("receive-crest", true);
            var frame = new CrestOfferingFrame { command = CrestOfferingCommand.Prepare, operation = Guid.NewGuid(),
                requester = crest.participantId, token = Guid.NewGuid(), epoch = 1, floor = 1, door = 1, request = 1 };
            crest.fixtureCrestToken = frame.token;
            byte[] prepare = CrestOfferingWire.Build(frame);
            before = writes;
            crest.HandleCrestOfferingPacket(prepare, crest.manualPeer);
            Check(crest.crestOfferings.Count == 0 && crest.sentRecoveryPackets.Count == 0 && writes == before,
                "crest-receive-does-not-prepare-consume-read-or-write");
            failWrite = true;
            crest.TickRecoveryReceive();
            Check(!crest.crestOfferings[frame.operation].prepared && crest.sentRecoveryPackets.Count == 0,
                "crest-prepare-never-offers-before-durable-write");
            failWrite = false;
            crest.HandleCrestOfferingPacket(prepare, crest.manualPeer);
            crest.TickRecoveryReceive();
            Check(crest.crestOfferings[frame.operation].prepared && crest.sentRecoveryPackets.Count == 1
                && crest.sentRecoveryPackets[0][6] == (byte)CrestOfferingCommand.Offer,
                "crest-offer-follows-successful-client-save");
            frame.command = CrestOfferingCommand.Commit;
            frame.offerings[crest.participantId] = frame.token;
            crest.sentRecoveryPackets.Clear();
            crest.HandleCrestOfferingPacket(CrestOfferingWire.Build(frame), crest.manualPeer);
            failWrite = true;
            crest.TickRecoveryReceive();
            Check(!crest.crestOfferings[frame.operation].localPersisted && crest.sentRecoveryPackets.Count == 0,
                "crest-commit-does-not-ack-failed-client-save");
            failWrite = false;
            crest.HandleCrestOfferingPacket(CrestOfferingWire.Build(frame), crest.manualPeer);
            crest.TickRecoveryReceive();
            Check(crest.crestOfferings[frame.operation].localPersisted && crest.sentRecoveryPackets.Count == 1
                && crest.sentRecoveryPackets[0][6] == (byte)CrestOfferingCommand.Ack,
                "crest-commit-ack-follows-written-local-application");

            var ox = ReceivePlugin("receive-ox", true);
            ox.npcOxLocal = new NpcOxProgress();
            byte[] snapshot = NpcOxSourceWire.Write(new NpcOxProgress { Stage = 1 }, NpcOxSourceWire.Snapshot, 1);
            before = writes;
            ox.HandleNpcOxSource(snapshot);
            Check(ox.nativeEntries == 0 && ox.captures == 0 && writes == before, "ox-receive-does-not-enter-native-hooks-or-io");
            ox.TickRecoveryReceive();
            Check(ox.npcOxLocal.Stage == 1 && ox.nativeEntries > 0 && ox.clientRecoveryWrites == 1,
                "ox-source-reconciliation-and-save-run-on-business-tick");
            var oldFloor = ReceivePlugin("receive-old-floor", true);
            oldFloor.npcOxLocal = new NpcOxProgress();
            oldFloor.HandleNpcOxSource(snapshot);
            oldFloor.myFloor = 2;
            oldFloor.TickRecoveryReceive();
            Check(oldFloor.npcOxLocal.Stage == 0 && oldFloor.nativeEntries == 0 && oldFloor.captures == 0,
                "floor-scoped-queued-snapshot-loses-authority-after-floor-change");
            Check(WireProtocol.ScopeOf(CrestOfferingWire.Message) == WireProtocol.ScopeRun
                && WireProtocol.ScopeOf(MsgNpcTradeRequest) == WireProtocol.ScopeRun
                && WireProtocol.ScopeOf(NpcOxSourceWire.Message) == WireProtocol.ScopeFloor,
                "deferred-scope-check-uses-actual-run-and-floor-protocol-registry");

            var gunSoul = ReceivePlugin("receive-gunsoul", true);
            gunSoul.gunSoulWorldOnlineResultApplied = gunSoul.gunSoulWorldRecoveryReady = true;
            gunSoul.gunSoulWorldHistoryApplied = 7;
            byte[] acknowledgement = new byte[12]; acknowledgement[5] = 3; acknowledgement[6] = 128;
            Array.Copy(BitConverter.GetBytes(7u), 0, acknowledgement, 8, 4);
            before = writes;
            gunSoul.HandleGunSoulAck(acknowledgement, 1);
            Check(gunSoul.clientRecoveryDirty && gunSoul.clientRecoveryTimer == 0 && writes == before && gunSoul.captures == 0,
                "gunsoul-completion-receive-only-requests-next-tick-save");
            gunSoul.TickClientRecoveryPersistence(0);
            gunSoul.CompleteClientRecoveryWrite(true);
            Check(gunSoul.clientRecoveryWrites == 1, "gunsoul-completion-is-saved-on-next-tick");

            var stale = ReceivePlugin("receive-stale", false);
            request = Draft(stale, false);
            foreach (var packet in TradePackets(request, MsgNpcTradeRequest)) stale.HandleNpcTradeRequest(packet, stale.manualPeer);
            stale.peers[stale.manualPeer] = new Peer { originBinding = 17 };
            stale.TickRecoveryReceive();
            Check(stale.storageEntries == 0 && stale.npcTradeOutgoing.Count == 0, "replaced-connection-never-executes-old-deferred-transaction");
            var transition = ReceivePlugin("receive-before-floor", true);
            transition.npcOxLocal = new NpcOxProgress();
            transition.HandleNpcOxSource(snapshot);
            transition.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 2 });
            transition.TickRecoveryFloor();
            Check(transition.myFloor == 2 && transition.npcOxLocal.Stage == 1
                && BitConverter.ToInt32(ReadRecoveryFile(transition.clientRecoveryPath, 2), 4) == 1,
                "floor-flush-drains-received-recovery-work-before-changing-floor-identity");
        }
    }
}
