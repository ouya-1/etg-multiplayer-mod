using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RoomHandler { }
        private static readonly RoomHandler fixtureRoom = new RoomHandler();
        private sealed class GameDungeon { public DungeonData data = new DungeonData(); }
        private sealed class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler> { fixtureRoom }; }
        private static class Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
        private static EtgMultiplayerPlugin Instance;
        private static class SaveManager
        {
            public enum SaveSlot { A, B }
            public static SaveSlot CurrentSaveSlot;
        }
        private SaveManager.SaveSlot? recoverySaveSlot;
        private string recoveryDirectory, hostCheckpointError = "";
        private object availableHostCheckpoint, pendingHostCheckpoint, continuingHostCheckpoint, hostCheckpointBarrier;
        private object activeCheckpointNativeRestore, hostCheckpointNativeRestore, clientCheckpointNativeRestore;
        private readonly List<object> checkpointNativeRestores = new List<object>();
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController, ClientJournalRestore>();
        private readonly List<object> clientRecoveryCompletions = new List<object>();
        private bool hostContinuationPending, hostContinuationPrepared, hostSelectingCharacter;
        private bool recoverySelectingCharacter, clientRecoveryCompletionActive, incomeWalletRestored;
        private byte[] bufferedClientJournal;
        private uint clientRecoveryCompletedEpoch, localOriginBinding = 1, nextHitSequence;
        private int nextDropId;
        private Guid lastClientCheckpoint, incomeBaselineId, incomeBranchAuthority;
        private float hostCheckpointRetry, hostCheckpointNoticeUntil, coinSnapshotAt;
        private ulong coinNamespace, installingCoinNamespace;
        private bool replacingCoinNamespace;
        private long incomeJournalLagging;
        private readonly IncomeLedger incomeLedger = new IncomeLedger();
        private readonly List<int> coinTerminals = new List<int>(), coinClaims = new List<int>(), pendingIncomeCommits = new List<int>();
        private readonly List<int> clientClaims = new List<int>(), announcedCoins = new List<int>(), pendingAnnounceSendQueue = new List<int>(), rejectedCoinRefs = new List<int>(), announceWindows = new List<int>();
        private uint minUnadoptedCoinToken;
        private int coinAnnounceRetryCursor;
        private float coinAnnounceLastWakeAt;
        private void ResetCoinBaselineTransfers() { }
        private void WorldCoinReset() { }
        private void ResetClientHostContinuation() { }
        private void ClearClientInventoryPreparation() { }
        private void InitializeHostCheckpoint() { }
        private object pickupWireMap = new object();
        private bool liveCoinsInstalled;
        private long incomeBaselineInstalls;
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool enabled) { }
        private void ClearHeroSacrifice() { }
        private bool ConnectionMatches(PeerHandle target, string address) { return target.Equals(manualPeer); }
        private sealed class NpcContribution { }
        private sealed class PreparedNpcTradeRestore { }
        private sealed class RecoveryEscrowSnapshot { }
        private sealed class GameObject { }
        private static RecoveryEscrowSnapshot CaptureRecoveryEscrow(PendingDrop drop) { throw new NotSupportedException(); }
        private static PlayerVitals CopyRecoveryVitals(PlayerVitals source) { return new PlayerVitals { sequence = source.sequence }; }
        private static ClientRecoveryJournal DecodeClientJournal(byte[] bytes)
        {
            using (var reader = new BinaryReader(new MemoryStream(bytes)))
            {
                var journal = new ClientRecoveryJournal();
                journal.inventory.currency = reader.ReadInt32();
                journal.floor = reader.ReadInt32();
                journal.transactions = reader.ReadBytes(reader.ReadInt32());
                journal.crest = reader.ReadBytes(reader.ReadInt32());
                journal.identity = new Guid(reader.ReadBytes(16));
                journal.host = new Guid(reader.ReadBytes(16));
                journal.epoch = reader.ReadUInt32();
                journal.nativeSaveSlot = (SaveManager.SaveSlot)reader.ReadInt32();
                int grants = reader.ReadInt32();
                for (int index = 0; index < grants; index++) journal.grants.Add(reader.ReadInt32());
                return journal;
            }
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer peer) { return peer.participantId == host; }
        private float peerAnnounceTimer;
        private byte lastSentIdentity = 255;
        private int maintenanceTicks, expiredPeers;
        private void TickLobbyRemovals() { maintenanceTicks++; }
        private bool TryHoldLobbySeat(PeerHandle handle, Peer peer) { return false; }
        private void DropConnection(PeerHandle handle, Peer peer, string reason) { expiredPeers++; }
        private byte[] BuildSlotAssignment(Peer peer) { return new byte[1]; }
        private void BroadcastRoster() { }
        private void BroadcastPacket(byte[] packet) { }
        private byte[] BuildIdentityPacket(int slot, byte character, Guid identity) { return new byte[1]; }

        private static void RunBlockedBoundary(Action operation, Action beforeRelease, string name)
        {
            Exception failure = null;
            var entered = new ManualResetEvent(false);
            var boundary = new Thread(() => {
                entered.Set();
                try { operation(); }
                catch (Exception error) { failure = error; }
            });
            boundary.Start();
            try
            {
                Check(entered.WaitOne(2000) && SpinWait.SpinUntil(() => !boundary.IsAlive
                    || (boundary.ThreadState & ThreadState.WaitSleepJoin) != 0, 2000)
                    && boundary.IsAlive, name + "-waits-for-writer");
                beforeRelease();
            }
            finally
            {
                allowWrite.Set();
                if (!boundary.Join(3000)) throw new Exception(name + "-did-not-resume");
                entered.Close();
            }
            if (failure != null) throw new Exception(name + "-boundary-failed", failure);
        }

        private static void UnavailableSnapshotCases()
        {
            string[] names = { "recovering", "host-resume", "gun-soul", "falling", "foyer", "loading",
                "pending-drop", "no-vitals", "disconnected", "no-player", "no-manager", "floor-loading",
                "floor-mismatch", "no-descriptor", "no-host", "applying", "npc-purchase", "npc-reward", "no-slot" };
            Action<EtgMultiplayerPlugin>[] unavailable = {
                plugin => plugin.clientRecoveryRequired = true,
                plugin => plugin.clientHostResumeRequired = true,
                plugin => plugin.gunSoulWorldRecovering = true,
                plugin => GameManager.Instance.PrimaryPlayer.IsFalling = true,
                plugin => GameManager.Instance.IsFoyer = true,
                plugin => GameManager.Instance.IsLoadingLevel = true,
                plugin => plugin.pendingLocalDrops.Add(1),
                plugin => plugin.localVitals.sequence = 0,
                plugin => plugin.sinceLastRx = 3f,
                plugin => GameManager.Instance.PrimaryPlayer = null,
                plugin => GameManager.HasInstance = false,
                plugin => plugin.clientLoadingFloor = new FloorDescriptor(),
                plugin => plugin.lastFollowedFloor = 0,
                plugin => plugin.currentFloorDescriptor = null,
                plugin => plugin.host = Guid.Empty,
                plugin => plugin.applyingRecovery = true,
                plugin => plugin.npcShopPurchasing = 1,
                plugin => plugin.npcWinchesterRewardAdvancing = true,
                plugin => plugin.mySlot = 0
            };
            for (int index = 0; index < names.Length; index++)
                for (int action = 0; action < 3; action++)
                {
                    string name = names[index] + "-" + action;
                    var plugin = ReceivePlugin("unavailable-" + name, true);
                    plugin.snapshotCurrency = 15;
                    Check(plugin.PersistClientRecovery(), name + "-seed-durable-journal");
                    ClientRecoveryJournal durable = plugin.availableClientJournal;
                    int capturesBefore = plugin.captures;
                    plugin.snapshotCurrency = 99;
                    plugin.completedPickupGrants.Add(27);
                    plugin.pendingRecoveryPickupAcks.Add(27);
                    plugin.MarkClientRecoveryDirty();
                    Credit(plugin, 3);
                    unavailable[index](plugin);
                    Check(plugin.SaveClientRecovery(true) == ClientRecoverySaveResult.Unavailable
                        && !plugin.PersistClientRecovery(), name + "-critical-save-still-requires-snapshot");
                    if (action == 0) plugin.LeaveMultiplayerToMainMenu();
                    else if (action == 1)
                    {
                        plugin.HandleRemoteLeave();
                        plugin.TickPeerMaintenance(0.1f);
                    }
                    else
                    {
                        plugin.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 2 });
                        plugin.TickRecoveryFloor();
                    }
                    bool disconnectedExit = names[index] == "disconnected" && action != 2;
                    Check((action == 2 ? plugin.myFloor == 2 && plugin.pendingRecoveryFloor == null : plugin.resetCalls == 1)
                        && plugin.captures == capturesBefore + (disconnectedExit ? 1 : 0)
                        && (disconnectedExit ? plugin.availableClientJournal.inventory.currency == 99
                            : ReferenceEquals(plugin.availableClientJournal, durable))
                        && BitConverter.ToInt32(ReadRecoveryFile(plugin.clientRecoveryPath, 2), 0) == (disconnectedExit ? 99 : 15)
                        && plugin.wallet.DurableAppliedCommit == 3 && plugin.pickupAcks == (disconnectedExit ? 1 : 0),
                        name + (disconnectedExit ? "-disconnected-exit-saves-latest-without-clearing-timeout"
                            : "-transition-preserves-journal-skips-capture-drains-income-no-false-ack"));
                }

            var pending = ReceivePlugin("unavailable-inflight", true);
            pending.snapshotCurrency = 42;
            BlockWrites();
            Check(pending.SaveClientRecovery(false) == ClientRecoverySaveResult.Pending && writeEntered.WaitOne(2000),
                "unavailable-inflight-client-write-started");
            pending.clientRecoveryRequired = true;
            RunBlockedBoundary(pending.LeaveMultiplayerToMainMenu,
                () => Check(pending.resetCalls == 0 && pending.availableClientJournal == null,
                    "unavailable-exit-does-not-teardown-before-current-client-write"), "unavailable-exit");
            Check(pending.resetCalls == 1 && pending.captures == 1 && pending.availableClientJournal.inventory.currency == 42,
                "unavailable-exit-settles-existing-client-write-without-new-capture");
        }

        private static void StickyWriteFailureCases()
        {
            var plugin = ReceivePlugin("sticky-failure", true);
            plugin.snapshotCurrency = 10;
            Check(plugin.PersistClientRecovery(), "sticky-seed");
            plugin.snapshotCurrency = 11;
            failWrite = true;
            Check(!plugin.PersistClientRecovery() && plugin.failedClientRecoveryWrites.ContainsKey(plugin.clientRecoveryPath), "sticky-records-io-failure");
            plugin.clientRecoveryRequired = true;
            Check(!plugin.FlushRecoveryWrites() && !plugin.FlushRecoveryWrites(false)
                && !plugin.CompleteClientRecoveryWrite(true) && plugin.recoveryError.Contains("injected disk failure"),
                "unavailable-and-repeated-flush-cannot-forget-consumed-io-failure");
            plugin.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 2 });
            plugin.TickRecoveryFloor();
            plugin.TickRecoveryFloor();
            Check(plugin.myFloor == 1 && plugin.pendingRecoveryFloor != null, "sticky-failure-also-blocks-capture-disabled-floor");
            plugin.HandleRemoteLeave();
            plugin.TickPeerMaintenance(0.25f);
            plugin.TickPeerMaintenance(0.25f);
            Check(plugin.remoteLeavePending && plugin.resetCalls == 0 && plugin.maintenanceTicks == 2
                && plugin.peers[plugin.manualPeer].lastRx == 0.5f, "remote-leave-failure-and-backoff-do-not-starve-maintenance");
            plugin.clientRecoveryRequired = false;
            failWrite = false;
            plugin.snapshotCurrency = 10;
            int before = writes;
            Check(plugin.FlushRecoveryWrites() && writes == before + 1 && plugin.failedClientRecoveryWrites.Count == 0
                && plugin.recoveryError.Length == 0, "sticky-error-clears-only-after-real-write-even-if-payload-matches-old-file");

            var timeout = ReceivePlugin("remote-retry-timeout", true);
            timeout.HandleRemoteLeave();
            failWrite = true;
            timeout.TickPeerMaintenance(0.25f);
            failWrite = false;
            timeout.peers[timeout.manualPeer].lastRx = PeerTimeout - 0.25f;
            timeout.TickPeerMaintenance(0.5f);
            Check(timeout.expiredPeers == 1 && timeout.peers.Count == 0, "remote-leave-retry-does-not-starve-peer-timeout");
            timeout.TickPeerMaintenance(0.1f);
            Check(!timeout.remoteLeavePending && timeout.resetCalls == 0, "expired-remote-leave-owner-is-retired");
        }

        private static void ClientSlotFailureCases()
        {
            var initial = Create("client-slot-initial");
            initial.recoveryDirectory = output;
            initial.clientRecoveryPath = null;
            initial.recoverySaveSlot = null;
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.A;
            initial.RefreshRecoverySaveSlot();
            Check(initial.clientRecoveryPath == initial.RecoverySlotPath("client", SaveManager.SaveSlot.A)
                && initial.recoveryError.Length == 0 && initial.failedClientRecoveryWrites.Count == 0,
                "first-slot-load-without-previous-path-still-initializes");
            var slots = Create("client-slot-failure");
            slots.recoveryDirectory = output;
            slots.recoverySaveSlot = SaveManager.SaveSlot.A;
            string pathA = slots.clientRecoveryPath = slots.RecoverySlotPath("client", SaveManager.SaveSlot.A);
            string pathB = slots.RecoverySlotPath("client", SaveManager.SaveSlot.B);
            slots.snapshotCurrency = 15;
            Check(slots.PersistClientRecovery(), "client-slot-a-seed-durable");
            slots.snapshotCurrency = 25;
            failWrite = true;
            BlockWrites();
            Check(slots.SaveClientRecovery(false) == ClientRecoverySaveResult.Pending && writeEntered.WaitOne(2000),
                "client-slot-a-inflight-write-started");
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.B;
            RunBlockedBoundary(slots.RefreshRecoverySaveSlot,
                () => Check(slots.clientRecoveryPath == pathA && slots.recoverySaveSlot == SaveManager.SaveSlot.A,
                    "client-slot-switch-waits-before-replacing-owner"), "client-slot-failed-write");
            Check(slots.clientRecoveryPath == pathB && slots.failedClientRecoveryWrites.ContainsKey(pathA)
                && BitConverter.ToInt32(slots.failedClientRecoveryWrites[pathA], 0) == 25
                && BitConverter.ToInt32(ReadRecoveryFile(pathA, 2), 0) == 15,
                "slot-switch-retains-failed-a-payload-and-original-valid-file");
            failWrite = false;
            slots.snapshotCurrency = 41;
            Check(slots.PersistClientRecovery() && slots.failedClientRecoveryWrites.ContainsKey(pathA)
                && !slots.failedClientRecoveryWrites.ContainsKey(pathB)
                && BitConverter.ToInt32(ReadRecoveryFile(pathB, 2), 0) == 41,
                "successful-b-write-does-not-clear-failed-a-record");
            int capturesBeforeReturn = slots.captures;
            int acksBeforeReturn = slots.pickupAcks;
            slots.snapshotCurrency = 99;
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.A;
            slots.RefreshRecoverySaveSlot();
            Check(slots.clientRecoveryPath == pathA && slots.failedClientRecoveryWrites.Count == 0
                && slots.captures == capturesBeforeReturn && slots.pickupAcks == acksBeforeReturn
                && slots.availableClientJournal.inventory.currency == 25 && slots.pendingClientJournal.inventory.currency == 25
                && BitConverter.ToInt32(ReadRecoveryFile(pathA, 2), 0) == 25
                && BitConverter.ToInt32(ReadRecoveryFile(pathB, 2), 0) == 41,
                "back-to-a-rewrites-retained-a-before-read-without-capturing-b-or-publishing-acks");

            var unavailable = Create("client-slot-unavailable");
            unavailable.recoveryDirectory = output;
            unavailable.recoverySaveSlot = SaveManager.SaveSlot.A;
            pathA = unavailable.clientRecoveryPath = unavailable.RecoverySlotPath("client", SaveManager.SaveSlot.A);
            pathB = unavailable.RecoverySlotPath("client", SaveManager.SaveSlot.B);
            unavailable.snapshotCurrency = 72;
            failWrite = true;
            Check(!unavailable.PersistClientRecovery(), "unavailable-slot-a-records-failure");
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.B;
            unavailable.RefreshRecoverySaveSlot();
            unavailable.clientRecoveryRequired = true;
            int before = unavailable.captures;
            Check(unavailable.FlushRecoveryWrites() && unavailable.FlushRecoveryWrites()
                && unavailable.failedClientRecoveryWrites.ContainsKey(pathA) && !File.Exists(pathB)
                && unavailable.errors.Exists(message => message.Contains("Retired client journal write failed")),
                "unavailable-b-retains-and-warns-a-failure-without-blocking-current-slot");
            failWrite = false;
            BlockWrites();
            bool flushed = false;
            RunBlockedBoundary(() => flushed = unavailable.FlushRecoveryWrites(),
                () => Check(writeEntered.WaitOne(2000) && unavailable.failedClientRecoveryWrites.ContainsKey(pathA)
                    && unavailable.availableClientJournal == null, "old-slot-retry-enqueue-is-not-durable-success"),
                "unavailable-slot-rewrite");
            Check(flushed && unavailable.failedClientRecoveryWrites.Count == 0 && unavailable.captures == before
                && unavailable.recoveryError.Length == 0
                && unavailable.availableClientJournal == null && unavailable.pickupAcks == 0 && !File.Exists(pathB)
                && BitConverter.ToInt32(ReadRecoveryFile(pathA, 2), 0) == 72,
                "unavailable-b-can-flush-a-without-inheriting-permanent-error-or-fake-snapshot");

            var multiple = Create("client-slot-both-fail");
            multiple.recoveryDirectory = output;
            multiple.recoverySaveSlot = SaveManager.SaveSlot.A;
            pathA = multiple.clientRecoveryPath = multiple.RecoverySlotPath("client", SaveManager.SaveSlot.A);
            pathB = multiple.RecoverySlotPath("client", SaveManager.SaveSlot.B);
            multiple.snapshotCurrency = 11;
            failWrite = true;
            Check(!multiple.PersistClientRecovery(), "two-slot-a-fails");
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.B;
            multiple.RefreshRecoverySaveSlot();
            multiple.snapshotCurrency = 22;
            Check(!multiple.PersistClientRecovery() && multiple.failedClientRecoveryWrites.Count == 2,
                "b-failure-does-not-overwrite-retained-a-failure");
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.A;
            multiple.RefreshRecoverySaveSlot();
            Check(multiple.failedClientRecoveryWrites.Count == 2 && multiple.recoveryError.Contains("injected disk failure"),
                "return-to-a-failed-rewrite-remains-observable-and-retained");
            failWrite = false;
            multiple.snapshotCurrency = 33;
            Check(multiple.PersistClientRecovery() && !multiple.failedClientRecoveryWrites.ContainsKey(pathA)
                && multiple.failedClientRecoveryWrites.ContainsKey(pathB), "successful-a-successor-clears-only-a-failure");
            multiple.clientRecoveryRequired = true;
            Check(multiple.FlushRecoveryWrites() && multiple.failedClientRecoveryWrites.Count == 0
                && BitConverter.ToInt32(ReadRecoveryFile(pathA, 2), 0) == 33
                && BitConverter.ToInt32(ReadRecoveryFile(pathB, 2), 0) == 22,
                "flush-repairs-remaining-b-without-replaying-superseded-a");

            var exited = Create("client-failure-after-native-exit");
            exited.snapshotCurrency = 19;
            Check(exited.PersistClientRecovery(), "native-exit-retry-seeds-valid-journal");
            exited.snapshotCurrency = 29;
            exited.completedPickupGrants.Add(51);
            exited.pendingRecoveryPickupAcks.Add(51);
            failWrite = true;
            Check(!exited.PersistClientRecovery() && exited.clientRecoveryDirty,
                "native-exit-retry-retains-failed-snapshot-and-dirty-state");
            exited.ResetLocalSessionState();
            exited.IsClient = false;
            exited.availableClientJournal = null;
            exited.lastClientJournalBytes = null;
            int capturesBeforeShutdown = exited.captures;
            Check(!exited.PersistClientRecovery() && !exited.FlushRecoveryWrites()
                && exited.failedClientRecoveryWrites.ContainsKey(exited.clientRecoveryPath)
                && BitConverter.ToInt32(ReadRecoveryFile(exited.clientRecoveryPath, 2), 0) == 19,
                "no-session-persist-and-failed-retry-cannot-claim-durable-success");
            failWrite = false;
            BlockWrites();
            RunBlockedBoundary(exited.ShutdownRecoveryWriter,
                () => Check(writeEntered.WaitOne(2000) && exited.failedClientRecoveryWrites.ContainsKey(exited.clientRecoveryPath)
                    && exited.availableClientJournal == null && exited.pickupAcks == 0,
                    "shutdown-after-native-reset-waits-for-retained-snapshot-rewrite"), "native-exit-shutdown");
            Check(exited.failedClientRecoveryWrites.Count == 0 && exited.clientRecoveryWrite == null
                && exited.recoveryError.Length == 0 && exited.captures == capturesBeforeShutdown
                && BitConverter.ToInt32(ReadRecoveryFile(exited.clientRecoveryPath, 2), 0) == 29
                && exited.availableClientJournal == null && exited.lastClientJournalBytes == null
                && exited.pickupAcks == 0 && exited.pendingRecoveryPickupAcks.Contains(51)
                && !exited.errors.Exists(message => message.Contains("Recovery shutdown flush incomplete")),
                "shutdown-after-native-reset-rewrites-durably-without-journal-publication-or-ack");
            int writesAfterShutdown = writes;
            Check(exited.FlushRecoveryWrites() && writes == writesAfterShutdown,
                "no-session-flush-reports-repaired-state-without-extra-write");
        }

        private static void IncomeFailureLatchCases()
        {
            var active = Create("income-latch-active");
            Credit(active, 1);
            Check(active.FlushRecoveryWrites(false), "income-latch-seed");
            Credit(active, 2);
            failWrite = true;
            Check(!active.FlushRecoveryWrites(false) && !active.FlushRecoveryWrites(false)
                && active.failedIncomeJournalBytes != null && active.incomePersistFailures == 2
                && active.wallet.DurableAppliedCommit == 1 && active.acknowledgedCommit == 1
                && BitConverter.ToUInt64(ReadRecoveryFile(active.incomePath, RecoveryKindIncome), 16) == 1,
                "income-repeated-flush-preserves-error-file-and-durable-watermark");
            failWrite = false;
            BlockWrites();
            active.TickIncomePersist(100);
            Check(writeEntered.WaitOne(2000) && active.failedIncomeJournalBytes != null && !active.incomePersistPending,
                "income-rewrite-enqueue-does-not-clear-failure-latch");
            Credit(active, 3);
            RunBlockedBoundary(active.WaitForIncomeRecoveryWrite,
                () => Check(active.wallet.DurableAppliedCommit == 1 && active.acknowledgedCommit == 1
                    && active.failedIncomeJournalBytes != null, "income-rewrite-wait-keeps-error-and-old-ack"),
                "income-active-rewrite");
            Check(active.failedIncomeJournalBytes == null && active.incomePersistAttempts == 0
                && active.wallet.DurableAppliedCommit == 2 && active.acknowledgedCommit == 2
                && active.incomePersistPending && active.wallet.Persist == PersistState.Dirty
                && BitConverter.ToUInt64(ReadRecoveryFile(active.incomePath, RecoveryKindIncome), 16) == 2,
                "successful-rewrite-clears-error-only-for-written-cut-and-retains-newer-income");
            Check(active.FlushRecoveryWrites(false) && active.wallet.DurableAppliedCommit == 3
                && active.acknowledgedCommit == 3, "newer-income-flush-follows-successful-rewrite");

            var reset = Create("income-latch-reset");
            WalletApplication previous = reset.wallet;
            Guid previousBranch = previous.BranchId;
            reset.runBranchId = previousBranch;
            failWrite = true;
            StartBlockedIncome(reset, 9);
            RunBlockedBoundary(reset.ResetIncomeState, () => { }, "income-failing-reset");
            Check(reset.failedIncomeJournalBytes != null && !reset.incomePersistPending
                && reset.incomePersistAttempts == 0 && previous.Persist == PersistState.Failed
                && reset.wallet.DurableAppliedCommit == 0 && reset.acknowledgements == 0,
                "income-failure-latch-survives-wallet-reset-and-cleared-retry-counters");
            Check(!reset.FlushRecoveryWrites(false) && !reset.FlushRecoveryWrites(false)
                && reset.failedIncomeJournalBytes != null && reset.acknowledgements == 0
                && !File.Exists(reset.incomePath), "retired-income-failure-cannot-become-flush-success-on-second-call");
            failWrite = false;
            BlockWrites();
            bool saved = false;
            RunBlockedBoundary(() => saved = reset.FlushRecoveryWrites(false),
                () => Check(writeEntered.WaitOne(2000) && reset.failedIncomeJournalBytes != null
                    && reset.wallet.DurableAppliedCommit == 0 && reset.acknowledgements == 0,
                    "retired-income-rewrite-stays-failed-until-file-completes"), "income-retired-rewrite");
            byte[] payload = ReadRecoveryFile(reset.incomePath, RecoveryKindIncome);
            Check(saved && reset.failedIncomeJournalBytes == null && reset.failedIncomeJournalPath == null
                && EnvelopeCodec.ReadGuid(payload, 0) == previousBranch && BitConverter.ToUInt64(payload, 16) == 9
                && BitConverter.ToInt64(payload, 24) == 90 && reset.wallet.DurableAppliedCommit == 0
                && reset.acknowledgements == 0, "retired-rewrite-restores-failed-snapshot-without-crediting-or-acking-new-wallet");
            int writesAfterRepair = writes;
            Check(reset.FlushRecoveryWrites(false) && writes == writesAfterRepair,
                "successful-retired-rewrite-releases-latch-without-redundant-writes");

            var superseded = Create("income-latch-superseded");
            failWrite = true;
            StartBlockedIncome(superseded, 5);
            superseded.wallet.Reset(superseded.participantId, Guid.NewGuid());
            allowWrite.Set();
            superseded.WaitForIncomeRecoveryWrite();
            Check(superseded.failedIncomeJournalBytes != null && !superseded.incomePersistPending
                && superseded.incomePersistFailures == 1 && superseded.acknowledgements == 0,
                "retired-inflight-error-is-latched-before-owner-check");
            failWrite = false;
            Credit(superseded, 7);
            Guid newBranch = superseded.wallet.BranchId;
            Check(superseded.FlushRecoveryWrites(false) && superseded.failedIncomeJournalBytes == null
                && superseded.wallet.DurableAppliedCommit == 7 && superseded.acknowledgedCommit == 7
                && EnvelopeCodec.ReadGuid(ReadRecoveryFile(superseded.incomePath, RecoveryKindIncome), 0) == newBranch,
                "successful-current-owner-rewrite-supersedes-retired-failure-at-same-path");
            writesAfterRepair = writes;
            Check(superseded.FlushRecoveryWrites(false) && writes == writesAfterRepair,
                "superseded-failed-snapshot-cannot-overwrite-new-branch-after-repair");
        }

        private static void StartBlockedIncome(EtgMultiplayerPlugin plugin, ulong commit)
        {
            Credit(plugin, commit);
            BlockWrites();
            plugin.TickIncomePersist(3f);
            Check(writeEntered.WaitOne(2000), "income-boundary-write-started-" + commit);
        }

        private static void IncomeBoundaryRaceCases()
        {
            var reconcile = Create("reconcile-race");
            Credit(reconcile, 1);
            Check(reconcile.FlushRecoveryWrites(false), "reconcile-seed-older-durable-cut");
            var prepared = CopyRecoveryWallet(reconcile.wallet);
            prepared.AdoptBaseline(2, 20, Guid.NewGuid());
            StartBlockedIncome(reconcile, 2);
            RunBlockedBoundary(() => reconcile.ReconcileIncomeJournal(prepared),
                () => Check(prepared.DurableAppliedCommit == 2 && reconcile.wallet.DurableAppliedCommit == 1,
                    "reconcile-waits-before-reading-stale-file"), "reconcile");
            Check(prepared.DurableAppliedCommit == 2 && reconcile.wallet.DurableAppliedCommit == 2
                && reconcile.incomeRecoveryWrite == null && reconcile.acknowledgedCommit == 2 && reconcile.incomeJournalLagging == 0,
                "reconcile-reads-completed-cut-and-settles-wallet-before-restore");

            var failed = Create("reconcile-failure");
            Credit(failed, 1);
            Check(failed.FlushRecoveryWrites(false), "reconcile-failure-seed");
            prepared = CopyRecoveryWallet(failed.wallet);
            prepared.AdoptBaseline(2, 20, Guid.NewGuid());
            failWrite = true;
            StartBlockedIncome(failed, 2);
            RunBlockedBoundary(() => failed.ReconcileIncomeJournal(prepared), () => { }, "reconcile-failure");
            failWrite = false;
            Check(prepared.DurableAppliedCommit == 1 && failed.wallet.DurableAppliedCommit == 1
                && failed.incomePersistPending && failed.incomePersistFailures == 1 && failed.acknowledgedCommit == 1,
                "failed-write-reconcile-uses-real-file-without-false-durable-ack");

            var slot = Create("slot-race");
            slot.recoveryDirectory = output;
            slot.recoverySaveSlot = SaveManager.SaveSlot.A;
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.B;
            string oldPath = slot.clientRecoveryPath;
            StartBlockedIncome(slot, 3);
            RunBlockedBoundary(slot.RefreshRecoverySaveSlot,
                () => Check(slot.recoverySaveSlot == SaveManager.SaveSlot.A && slot.clientRecoveryPath == oldPath,
                    "slot-identity-unchanged-until-income-completes"), "slot-change");
            Check(slot.recoverySaveSlot == SaveManager.SaveSlot.B && slot.clientRecoveryPath != oldPath
                && slot.incomeRecoveryWrite == null && slot.wallet.DurableAppliedCommit == 3 && slot.acknowledgedCommit == 3,
                "slot-change-settles-income-before-resetting-recovery-owners");

            var prepare = Create("prepare-race");
            prepare.clientRecoveryRequired = true;
            prepare.pendingClientJournal = new ClientRecoveryJournal();
            ClientRecoveryJournal pending = prepare.pendingClientJournal;
            StartBlockedIncome(prepare, 4);
            RunBlockedBoundary(() => prepare.PrepareClientRecovery(prepare.manualPeer),
                () => Check(prepare.clientRecoveryRequired && ReferenceEquals(prepare.pendingClientJournal, pending),
                    "prepare-owner-not-cleared-before-income-completes"), "prepare-recovery");
            Check(!prepare.clientRecoveryRequired && prepare.pendingClientJournal == null
                && prepare.incomeRecoveryWrite == null && prepare.wallet.DurableAppliedCommit == 4 && prepare.acknowledgedCommit == 4,
                "prepare-recovery-settles-income-before-resetting-restore");

            var reset = Create("reset-race");
            WalletApplication oldWallet = reset.wallet;
            StartBlockedIncome(reset, 5);
            RunBlockedBoundary(reset.ResetIncomeState,
                () => Check(ReferenceEquals(reset.wallet, oldWallet) && oldWallet.DurableAppliedCommit == 0,
                    "reset-keeps-old-wallet-until-write-finishes"), "income-reset");
            Check(!ReferenceEquals(reset.wallet, oldWallet) && oldWallet.DurableAppliedCommit == 5
                && reset.wallet.DurableAppliedCommit == 0 && reset.incomeRecoveryWrite == null
                && !reset.incomePersistInFlight && reset.acknowledgedCommit == 5
                && BitConverter.ToUInt64(ReadRecoveryFile(reset.incomePath, RecoveryKindIncome), 16) == 5,
                "income-reset-settles-old-wallet-before-clearing-no-late-completion-on-new-owner");

            var capture = ReceivePlugin("restore-capture-race", true);
            capture.remotePlayers[0] = capture.peers[capture.manualPeer];
            ClientRecoveryJournal journal = capture.CaptureClientJournal();
            ClientJournalRestore restore = null;
            StartBlockedIncome(capture, 6);
            RunBlockedBoundary(() => restore = capture.CaptureClientJournalRestore(journal, GameManager.Instance.PrimaryPlayer),
                () => Check(restore == null && capture.wallet.DurableAppliedCommit == 0,
                    "restore-capture-does-not-freeze-inflight-wallet"), "restore-capture");
            Check(restore.walletBefore.DurableAppliedCommit == 6 && RecoveryWalletSame(restore.walletBefore, capture.wallet),
                "restore-wallet-before-includes-completion-revision-and-durable-cut");
            capture.ReconcileIncomeJournal(restore.walletBefore);
            Check(RecoveryWalletSame(restore.walletBefore, capture.wallet) && capture.incomeRecoveryWrite == null,
                "reconcile-does-not-late-mutate-frozen-restore-inputs");
        }
    }
}
