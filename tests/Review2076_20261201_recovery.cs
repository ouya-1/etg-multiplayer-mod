using System;
using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void Review2076RecoveryCases()
        {
            DisconnectedRecoveryCases();
            SameSlotRecoveryCases();
            DelayedCatalogRecoveryCases();
            RetiredClientFailureCases();
            IncomeContinuationCases();
        }

        private static void DisconnectedRecoveryCases()
        {
            var client = Create("round2-disconnected");
            client.snapshotCurrency = 12;
            Check(client.PersistClientRecovery(), "round2-disconnect-seeds-valid-journal");
            client.snapshotCurrency = 24;
            client.MarkClientRecoveryDirty();
            client.sinceLastRx = 5f;
            Check(!client.PersistClientRecovery() && client.FlushRecoveryWrites(true, false)
                && client.availableClientJournal.inventory.currency == 12 && client.captures == 1,
                "round2-default-save-and-floor-flush-skip-heartbeat-expired-capture-without-lock");
            Check(client.FlushRecoveryWrites(true, true) && client.sinceLastRx == 5f
                && client.availableClientJournal.inventory.currency == 24
                && BitConverter.ToInt32(ReadRecoveryFile(client.clientRecoveryPath, 2), 0) == 24,
                "round2-explicit-disconnected-flush-saves-dirty-journal-without-changing-timeout");

            Action<EtgMultiplayerPlugin>[] blockers = {
                plugin => plugin.clientRecoveryRequired = true,
                plugin => plugin.clientHostResumeRequired = true,
                plugin => plugin.gunSoulWorldRecovering = true,
                plugin => plugin.mySlot = 0,
                plugin => GameManager.Instance.IsLoadingLevel = true,
                plugin => GameManager.Instance.PrimaryPlayer.IsFalling = true,
                plugin => plugin.pendingLocalDrops.Add(1),
                plugin => plugin.clientLoadingFloor = new FloorDescriptor(),
                plugin => plugin.localVitals.sequence = 0,
                plugin => plugin.applyingRecovery = true
            };
            for (int index = 0; index < blockers.Length; index++)
            {
                var blocked = Create("round2-disconnected-blocker-" + index);
                blocked.sinceLastRx = 5f;
                blockers[index](blocked);
                Check(blocked.SaveClientRecovery(true, true) == ClientRecoverySaveResult.Unavailable
                    && blocked.captures == 0 && !File.Exists(blocked.clientRecoveryPath),
                    "round2-disconnected-override-keeps-native-and-recovery-blocker-" + index);
            }
        }

        private static void SameSlotRecoveryCases()
        {
            var client = Create("round2-same-slot");
            client.snapshotCurrency = 10;
            Check(client.PersistClientRecovery(), "round2-same-slot-seed");
            client.snapshotCurrency = 20;
            client.completedPickupGrants.Add(17);
            client.pendingRecoveryPickupAcks.Add(17);
            failWrite = true;
            Check(!client.PersistClientRecovery(), "round2-same-slot-failed-newer-snapshot");
            int before = client.captures;
            client.bufferedClientJournal = ReadRecoveryFile(client.clientRecoveryPath, 2);
            client.PrepareClientRecovery(client.manualPeer);
            Check(client.pendingClientJournal == null && client.failedClientRecoveryWrites.ContainsKey(client.clientRecoveryPath)
                && client.availableClientJournal.inventory.currency == 10 && client.pickupAcks == 0
                && client.bufferedClientJournal == null,
                "round2-same-slot-cannot-start-stale-restore-while-newer-write-still-fails");
            writeEntered.Reset();
            client.TryLoadBufferedClientJournal();
            Check(!writeEntered.WaitOne(0), "round2-failed-prepare-does-not-trigger-per-tick-buffered-write-retries");
            failWrite = false;
            BlockWrites();
            RunBlockedBoundary(() => client.PrepareClientRecovery(client.manualPeer),
                () => Check(client.pendingClientJournal == null && writeEntered.WaitOne(2000),
                    "round2-same-slot-recovery-waits-for-failed-payload-rewrite"), "round2-same-slot-retry");
            Check(client.availableClientJournal.inventory.currency == 20 && client.pendingClientJournal.inventory.currency == 20
                && client.pendingClientJournal.grants.Contains(17) && client.pickupAcks == 0 && client.captures == before
                && client.failedClientRecoveryWrites.Count == 0
                && BitConverter.ToInt32(ReadRecoveryFile(client.clientRecoveryPath, 2), 0) == 20,
                "round2-same-slot-prepare-reloads-rewritten-journal-before-selecting-restore");
            client.clientRecoveryRequired = true;
            int writesBefore = writes;
            Check(client.FlushRecoveryWrites() && writes == writesBefore && client.pendingClientJournal.inventory.currency == 20,
                "round2-same-slot-no-delayed-newer-write-after-restoration-selection");

            var delayed = Create("round2-reload-after-flush");
            delayed.snapshotCurrency = 30;
            Check(delayed.PersistClientRecovery(), "round2-delayed-seed");
            delayed.snapshotCurrency = 40;
            failWrite = true;
            Check(!delayed.PersistClientRecovery(), "round2-delayed-failure");
            delayed.clientRecoveryRequired = true;
            failWrite = false;
            Check(delayed.FlushRecoveryWrites() && delayed.availableClientJournal.inventory.currency == 30,
                "round2-background-retry-does-not-publish-journal-as-live-game-state");
            delayed.PrepareClientRecovery(delayed.manualPeer);
            Check(delayed.pendingClientJournal.inventory.currency == 40 && delayed.availableClientJournal.inventory.currency == 40,
                "round2-same-slot-reload-detects-already-repaired-file-without-failure-marker");
        }

        private static void DelayedCatalogRecoveryCases()
        {
            var healthy = Create("round2-healthy-prepare");
            healthy.snapshotCurrency = 62;
            Check(healthy.PersistClientRecovery(), "round2-healthy-prepare-seed");
            ClientRecoveryJournal previous = healthy.availableClientJournal;
            healthy.pickupWireMap = null;
            using (var locked = new FileStream(healthy.clientRecoveryPath, FileMode.Open, FileAccess.Read, FileShare.None))
                healthy.PrepareClientRecovery(healthy.manualPeer);
            Check(ReferenceEquals(healthy.availableClientJournal, previous)
                && ReferenceEquals(healthy.pendingClientJournal, previous) && healthy.recoveryError.Length == 0,
                "round2-healthy-prepare-preserves-valid-journal-without-reopening-disk-or-needing-catalog");

            var delayed = Create("round2-catalog-delayed");
            delayed.snapshotCurrency = 12;
            Check(delayed.PersistClientRecovery(), "round2-delayed-catalog-seed");
            delayed.snapshotCurrency = 34;
            failWrite = true;
            Check(!delayed.PersistClientRecovery(), "round2-delayed-catalog-newer-write-fails");
            failWrite = false;
            delayed.pickupWireMap = null;
            delayed.PrepareClientRecovery(delayed.manualPeer);
            Check(delayed.failedClientRecoveryWrites.Count == 0 && delayed.bufferedClientJournal != null
                && delayed.availableClientJournal == null && delayed.pendingClientJournal == null
                && delayed.clientRecoveryReloadRequired, "round2-repaired-journal-waits-for-catalog-before-decode");
            delayed.clientRecoveryRequired = true;
            delayed.clientRecoveryCompletedEpoch = 12;
            delayed.TryLoadBufferedClientJournal();
            Check(delayed.clientRecoveryRequired && delayed.pendingClientJournal == null
                && delayed.bufferedClientJournal != null, "round2-catalog-not-ready-keeps-recovery-and-buffer");
            delayed.pickupWireMap = new object();
            int before = writes;
            delayed.TryLoadBufferedClientJournal();
            Check(delayed.clientRecoveryRequired && delayed.clientRecoveryCompletedEpoch == 12
                && delayed.pendingClientJournal.inventory.currency == 34
                && ReferenceEquals(delayed.availableClientJournal, delayed.pendingClientJournal)
                && delayed.bufferedClientJournal == null && !delayed.clientRecoveryReloadRequired
                && delayed.pickupAcks == 0 && writes == before,
                "round2-catalog-ready-selects-new-journal-without-recursive-prepare-or-clearing-recovery");
            previous = delayed.pendingClientJournal;
            delayed.TryLoadBufferedClientJournal();
            Check(ReferenceEquals(delayed.pendingClientJournal, previous) && writes == before
                && delayed.clientRecoveryRequired, "round2-delayed-catalog-completes-once-without-dead-recovery");
        }

        private static void RetiredClientFailureCases()
        {
            var client = Create("round2-retired-client");
            client.recoveryDirectory = output;
            string pathA = client.clientRecoveryPath = client.RecoverySlotPath("client", SaveManager.SaveSlot.A);
            client.snapshotCurrency = 10;
            failWritePath = pathA;
            Check(!client.PersistClientRecovery(), "round2-retired-client-a-fails");
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.B;
            client.RefreshRecoverySaveSlot();
            client.snapshotCurrency = 20;
            Check(client.FlushRecoveryWrites() && client.availableClientJournal.inventory.currency == 20
                && client.failedClientRecoveryWrites.ContainsKey(pathA) && client.recoveryError.Length == 0
                && client.errors.Exists(message => message.Contains("Retired client journal write failed")),
                "round2-retired-slot-failure-warns-and-retains-without-blocking-current-slot");
            client.QueueRecoveryFloor(new FloorDescriptor { epoch = 1, generation = 2 });
            client.TickRecoveryFloor();
            Check(client.myFloor == 2 && client.failedClientRecoveryWrites.ContainsKey(pathA),
                "round2-retired-slot-failure-does-not-block-client-floor");
            client.IsClient = false;
            client.hosting = true;
            client.clientRecoveryPath = pathA;
            client.BeginHostFloor(new FloorDescriptor { epoch = 1, generation = 3 });
            Check(client.hostFloorCounter == 3 && client.failedClientRecoveryWrites.ContainsKey(pathA),
                "round2-host-floor-ignores-old-client-file-failure-even-at-same-path");
            failWritePath = null;
            Check(client.FlushRecoveryWrites() && client.failedClientRecoveryWrites.Count == 0
                && BitConverter.ToInt32(ReadRecoveryFile(pathA, 2), 0) == 10,
                "round2-retired-client-failure-remains-retryable-after-host-transition");
        }

        private static void IncomeContinuationCases()
        {
            var continuation = Create("round2-income-continuation");
            continuation.IsClient = false;
            continuation.hosting = true;
            WalletApplication previous = continuation.wallet;
            StartBlockedIncome(continuation, 9);
            Credit(continuation, 10);
            continuation.incomePersistAttempts = 2;
            continuation.runBranchId = Guid.NewGuid();
            Guid branch = continuation.runBranchId;
            RunBlockedBoundary(() => continuation.AdoptIncomeContinuation(branch, 4, 40),
                () => Check(ReferenceEquals(previous, continuation.wallet) && previous.DurableAppliedCommit == 0,
                    "round2-continuation-keeps-old-wallet-until-inflight-write-settles"), "round2-income-continuation");
            Check(previous.DurableAppliedCommit == 9 && continuation.wallet.BranchId == branch
                && continuation.wallet.InMemoryAppliedCommit == 4 && continuation.wallet.InMemoryAppliedEarned == 40
                && continuation.incomeRecoveryWrite == null && !continuation.incomePersistPending
                && !continuation.incomePersistInFlight && continuation.incomePersistAttempts == 0
                && continuation.incomePersistAt == 0f && continuation.persistCommitSeq == 0
                && continuation.persistCumulative == 0 && continuation.acknowledgements == 0,
                "round2-continuation-clears-old-pending-cut-and-retry-state-before-new-baseline");
            int before = writes;
            continuation.TickIncomePersist(100);
            Check(writes == before && continuation.incomeRecoveryWrite == null,
                "round2-continuation-cannot-write-old-pending-credit-into-new-branch");

            var failed = Create("round2-retired-income");
            failed.IsClient = false;
            failed.hosting = true;
            previous = failed.wallet;
            Guid oldBranch = previous.BranchId;
            failWrite = true;
            StartBlockedIncome(failed, 8);
            failed.runBranchId = Guid.NewGuid();
            branch = failed.runBranchId;
            RunBlockedBoundary(() => failed.AdoptIncomeContinuation(branch, 3, 30), () => { }, "round2-failed-continuation");
            Check(failed.failedIncomeJournalBytes != null && failed.failedIncomeJournalBranch == oldBranch
                && previous.Persist == PersistState.Failed && failed.wallet.BranchId == branch
                && failed.wallet.DurableAppliedCommit == 3 && !failed.incomePersistPending && !failed.incomePersistInFlight,
                "round2-retired-income-failure-keeps-original-branch-ownership");
            failWrite = false;
            byte[] newer = new byte[40];
            Array.Copy(branch.ToByteArray(), newer, 16);
            Array.Copy(BitConverter.GetBytes(3UL), 0, newer, 16, 8);
            Array.Copy(BitConverter.GetBytes(30L), 0, newer, 24, 8);
            WriteRecoveryFile(failed.incomePath, RecoveryKindIncome, newer);
            before = writes;
            failed.TickIncomePersist(100);
            Check(failed.FlushRecoveryWrites(false) && failed.FlushRecoveryWrites(false) && writes == before
                && failed.failedIncomeJournalBytes != null && failed.failedIncomeJournalBranch == oldBranch
                && EnvelopeCodec.ReadGuid(ReadRecoveryFile(failed.incomePath, RecoveryKindIncome), 0) == branch
                && failed.acknowledgements == 0,
                "round2-retired-income-retry-cannot-overwrite-new-branch-shared-file-or-block-flush");
            Credit(failed, 4);
            Check(failed.FlushRecoveryWrites(false) && failed.failedIncomeJournalBytes == null
                && failed.failedIncomeJournalBranch == Guid.Empty && failed.wallet.DurableAppliedCommit == 4
                && EnvelopeCodec.ReadGuid(ReadRecoveryFile(failed.incomePath, RecoveryKindIncome), 0) == branch,
                "round2-current-branch-real-write-supersedes-retired-failure");

            var sameBranch = Create("round2-same-branch-newer-cut");
            Guid same = sameBranch.wallet.BranchId;
            sameBranch.runBranchId = same;
            failWrite = true;
            Credit(sameBranch, 4);
            Check(!sameBranch.FlushRecoveryWrites(false), "round2-same-branch-old-cut-fails");
            sameBranch.ResetIncomeState();
            Check(sameBranch.failedIncomeJournalBranch == same && sameBranch.wallet.BranchId == same,
                "round2-same-branch-reset-retains-failed-cut-ownership");
            failWrite = false;
            Credit(sameBranch, 8);
            Check(sameBranch.FlushRecoveryWrites(false) && sameBranch.failedIncomeJournalBytes == null
                && sameBranch.wallet.DurableAppliedCommit == 8 && sameBranch.acknowledgedCommit == 8,
                "round2-same-branch-newer-write-retires-old-failed-cut");
            before = writes;
            sameBranch.TickIncomePersist(100);
            Check(sameBranch.FlushRecoveryWrites(false) && writes == before
                && BitConverter.ToUInt64(ReadRecoveryFile(sameBranch.incomePath, RecoveryKindIncome), 16) == 8
                && BitConverter.ToInt64(ReadRecoveryFile(sameBranch.incomePath, RecoveryKindIncome), 24) == 80,
                "round2-same-branch-obsolete-failure-never-rewrites-newer-durable-file");
        }
    }
}
