using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // These are witnesses of one install, not a second copy of live plugin state.
    internal abstract class RecoveryCommitReceipt<TJournal> where TJournal : class
    {
        public PlayerController player;
        public GameManager manager;
        public object inventory, consumables, health, dungeon, data, descriptor, loading;
        public TJournal journal, pending, snapshot;
        public byte[] bytes;
        public Guid wire, run, participant, host, transportParticipant, incomeId, incomeBranch;
        public uint epoch, binding, transportBinding, transportGeneration, identityBinding, identityGeneration;
        public uint hitSequence;
        public byte slot;
        public int floor, followedFloor, npcGeneration, tradeGeneration, nextDrop;
        public PeerHandle connection;
        public EtgMultiplayerPlugin.Peer transport, identity;
        public bool started, completed, failed, hostResume, recoveryRequired, incomeInstalled, incomeRestored;
        public bool positionPending;
        public Vector2 positionBeforeRoomReplay;
        public WalletApplication wallet, walletBefore, walletAfter;
        public readonly List<GameObject> created = new List<GameObject>();
    }

    // The port reaches into the host's private native records. Transaction state and
    // decisions belong to this service; the host never receives the mutable attempt set.
    internal interface IRecoveryCommitHost<TJournal, TReceipt>
    {
        int Floor { get; }
        int FollowedFloor { get; }
        uint Epoch { get; }
        uint Binding { get; }
        PeerHandle Connection { get; }
        TJournal Pending { get; }
        object Loading { get; }
        EtgMultiplayerPlugin.FloorDescriptor Descriptor { get; }
        bool FloorReady();
        bool MatchesSession(TJournal journal);
        bool CanRebind(PlayerController player);
        bool ReplacementPeers(TReceipt restore, out EtgMultiplayerPlugin.Peer transport, out EtgMultiplayerPlugin.Peer identity);
        void RestartHandshake();
        bool IncomeInstalled { get; }
        byte[] Encode(TJournal journal);
        TReceipt CaptureOwner(TJournal journal, PlayerController player);
        void CaptureEscrows(TReceipt restore);
        bool OwnerCurrent(TReceipt restore);
        bool Identified(TReceipt restore);
        bool InstallCurrent(TReceipt restore);
        void CheckManagedInputs(TReceipt restore);
        void PrepareNpcRecords(TReceipt restore, TJournal snapshot);
        void ReconcileWallet(WalletApplication wallet);
        void PrepareEscrows(TReceipt restore, TJournal snapshot);
        void CancelPosition();
        void CheckInventoryPreparation(TJournal journal, PlayerController player);
        bool InventoryPrepared { get; }
        void ApplyInventory(PlayerController player, TReceipt restore);
        void RestoreCrest(PlayerController player, TReceipt restore);
        void RestoreShopPersonal(PlayerController player, TReceipt restore);
        void StageDrops(TReceipt restore);
        void RestoreAppearance(PlayerController player, TReceipt restore);
        void RestoreShop(TReceipt restore);
        void RestoreFloorNpcs(TReceipt restore);
        bool RestoreGunslingIfPresent(TReceipt restore);
        bool RestoreWinchesterIfPresent(TReceipt restore);
        void RestoreGunSoul(TReceipt restore);
        void InstallRecords(TReceipt restore);
        void InstallProgress(TReceipt restore);
        void RestoreCredit(byte generation, float applied, uint sequence);
        void NotifyInstalled(TReceipt restore);
        void RetainCrest(PlayerController player);
        void CleanupWinchester(TReceipt restore);
        void CleanupGunsling(TReceipt restore);
        void CancelShop(TReceipt restore);
        void Log(string message);
    }

    internal sealed class RecoveryCommitCoordinator<TJournal, TReceipt, THost>
        where TJournal : class, ClientJournalCodecPolicy.IWire
        where TReceipt : RecoveryCommitReceipt<TJournal>
        where THost : struct, IRecoveryCommitHost<TJournal, TReceipt>
    {
        private const int ClientJournalRestoreCapacity = 8;
        private readonly Dictionary<PlayerController, TReceipt> attempts = new Dictionary<PlayerController, TReceipt>();
        internal readonly ClientJournalRestoreGuardCore Guard = new ClientJournalRestoreGuardCore();

        internal bool TryGetValue(PlayerController player, out TReceipt receipt) { return attempts.TryGetValue(player, out receipt); }
        internal void Clear() { attempts.Clear(); }
        internal void Remove(PlayerController player) { attempts.Remove(player); }

        private static void RequireRecovery(bool valid, string message)
        {
            if (!valid) throw new System.IO.InvalidDataException(message);
        }

        internal sealed class ClientJournalRestoreGuardCore
        {
            private bool journalRestoreInProgress;
            internal bool Active { get { return journalRestoreInProgress; } }

            internal void Enter()
            {
                RequireRecovery(!journalRestoreInProgress, "Client journal restoration is already in progress.");
                journalRestoreInProgress = true;
            }

            internal void Clear() { journalRestoreInProgress = false; }
        }

        private static WalletApplication CopyRecoveryWallet(WalletApplication source)
        {
            WalletApplication copy = new WalletApplication();
            InstallRecoveryWallet(copy, source);
            return copy;
        }

        private static void InstallRecoveryWallet(WalletApplication target, WalletApplication source)
        {
            target.Participant = source.Participant; target.BranchId = source.BranchId;
            target.InMemoryAppliedCommit = source.InMemoryAppliedCommit;
            target.InMemoryAppliedEarned = source.InMemoryAppliedEarned;
            target.DurableAppliedCommit = source.DurableAppliedCommit;
            target.DurableAppliedEarned = source.DurableAppliedEarned;
            target.WalletRevision = source.WalletRevision; target.Persist = source.Persist;
            target.PendingBaselineId = source.PendingBaselineId; target.DeltaSincePersist = source.DeltaSincePersist;
        }

        internal static bool RecoveryWalletSame(WalletApplication left, WalletApplication right)
        {
            return left.Participant == right.Participant && left.BranchId == right.BranchId
                && left.InMemoryAppliedCommit == right.InMemoryAppliedCommit
                && left.InMemoryAppliedEarned == right.InMemoryAppliedEarned
                && left.DurableAppliedCommit == right.DurableAppliedCommit
                && left.DurableAppliedEarned == right.DurableAppliedEarned
                && left.WalletRevision == right.WalletRevision && left.Persist == right.Persist
                && left.PendingBaselineId == right.PendingBaselineId && left.DeltaSincePersist == right.DeltaSincePersist;
        }

        internal static bool RecoveryBytesSame(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
            return true;
        }

        private static TReceipt Capture(THost host, TJournal journal, PlayerController player)
        {
            TReceipt restore = host.CaptureOwner(journal, player);
            RequireRecovery(restore.snapshot != null, "Could not freeze the recovery journal.");
            restore.walletBefore = CopyRecoveryWallet(restore.wallet);
            host.CaptureEscrows(restore);
            return restore;
        }

        private static bool PayloadCurrent(THost host, TReceipt restore)
        {
            try { return RecoveryBytesSame(restore.bytes, host.Encode(restore.journal)); }
            catch (Exception) { return false; }
        }

        private static bool Current(THost host, TReceipt restore, bool checkPayload = true)
        {
            return host.Identified(restore) && WorldCurrent(host, restore)
                && (!checkPayload || PayloadCurrent(host, restore));
        }

        private static bool WorldCurrent(THost host, TReceipt restore)
        {
            GameManager gm = GameManager.Instance;
            return gm != null && gm.Dungeon != null
                && ReferenceEquals(gm.Dungeon, restore.dungeon) && ReferenceEquals(gm.Dungeon.data, restore.data)
                && ReferenceEquals(host.Descriptor, restore.descriptor)
                && ReferenceEquals(host.Loading, restore.loading) && host.FollowedFloor == restore.followedFloor
                && host.Floor == restore.floor;
        }

        internal void RequireCurrent(THost host, TReceipt restore)
        {
            RequireRecovery(Current(host, restore), "Client recovery changed during native restoration.");
        }

        internal bool Committed(THost host, TJournal journal, bool checkPayload)
        {
            TReceipt restore;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            return player != null && attempts.TryGetValue(player, out restore)
                && ReferenceEquals(restore.journal, journal) && restore.completed && !restore.failed
                && Current(host, restore, checkPayload);
        }

        // A completed attempt is re-anchored when the host accepts a later floor generation: the same
        // player, session, host and journal payload stay in force, the world is settled on the followed
        // generation, and every effect the commit installed is still observable. No native callback is
        // replayed while renewing, so a failed or quarantined attempt can never become renewable.
        private static bool Renewable(THost host, TReceipt restore, TJournal journal, PlayerController player)
        {
            if (restore == null || player == null || !restore.completed || restore.failed) return false;
            if (!ReferenceEquals(restore.journal, journal)) return false;
            if (!ReferenceEquals(GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null, player)) return false;
            return host.Identified(restore) && FloorAdvanced(host, restore)
                && host.IncomeInstalled && PayloadCurrent(host, restore) && host.InstallCurrent(restore);
        }

        private static bool FloorAdvanced(THost host, TReceipt restore)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            // The receipt may only follow the world forward onto a settled, natively ready generation.
            // A descriptor swap without a generation advance, a rollback, and a floor that is still
            // loading must all refuse renewal instead of re-anchoring the attempt onto another world.
            if (host.Loading != null || host.FollowedFloor != host.Floor) return false;
            if (host.Floor <= restore.floor) return false;
            if (host.Descriptor == null || ReferenceEquals(host.Descriptor, restore.descriptor)
                || host.Descriptor.epoch != host.Epoch || host.Descriptor.generation != host.Floor) return false;
            return host.FloorReady();
        }

        // A lost completion ACK can strand a successfully installed journal on the old
        // connection. Rebinding can coincide with following a newer floor. Validate
        // both before advancing either receipt; retain the original install witnesses.
        internal bool TryRebind(THost host, TJournal journal)
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            TReceipt restore;
            if (player == null || !host.CanRebind(player) || !attempts.TryGetValue(player, out restore)
                || !restore.started || !restore.completed || restore.failed
                || !ReferenceEquals(restore.journal, journal) || !ReferenceEquals(host.Pending, journal)
                || !host.OwnerCurrent(restore) || host.Binding <= restore.binding) return false;

            bool advance = host.Floor > restore.floor;
            if (advance ? !FloorAdvanced(host, restore)
                : !WorldCurrent(host, restore) || host.Loading != null
                    || host.FollowedFloor != host.Floor || !host.FloorReady()) return false;

            EtgMultiplayerPlugin.Peer transport, identity;
            if (!host.ReplacementPeers(restore, out transport, out identity)
                || !PayloadCurrent(host, restore) || !host.InstallCurrent(restore)) return false;

            // Binding cancels the network income baseline, not the installed native wallet.
            // Check its saved cut without marking the replacement network baseline ready.
            if (!host.IncomeInstalled && (restore.wallet.BranchId != restore.snapshot.incomeBranch
                || restore.wallet.InMemoryAppliedCommit < restore.snapshot.incomeCommit
                || restore.wallet.InMemoryAppliedEarned < restore.snapshot.incomeCumulative)) return false;

            if (advance)
            {
                restore.floor = host.Floor;
                restore.followedFloor = host.FollowedFloor;
                restore.descriptor = host.Descriptor;
                restore.loading = host.Loading;
                restore.dungeon = GameManager.Instance.Dungeon;
                restore.data = GameManager.Instance.Dungeon.data;
            }
            restore.binding = host.Binding;
            restore.connection = host.Connection;
            restore.transport = transport;
            restore.transportParticipant = transport.participantId;
            restore.transportBinding = transport.originBinding;
            restore.transportGeneration = transport.connectionGeneration;
            restore.identity = identity;
            restore.identityBinding = identity.originBinding;
            restore.identityGeneration = identity.connectionGeneration;
            host.RestartHandshake();
            return true;
        }

        private void Renew(THost host, TJournal journal, PlayerController player)
        {
            TReceipt renewed = Capture(host, journal, player);
            renewed.started = true;
            renewed.completed = true;
            RequireRecovery(Current(host, renewed), "A renewed recovery receipt does not describe the live world.");
            attempts[player] = renewed;
            host.Log("Client recovery receipt renewed for floor " + renewed.floor + ".");
        }

        internal void RequireManagedInputs(THost host, TReceipt restore)
        {
            RequireCurrent(host, restore);
            host.CheckManagedInputs(restore);
        }

        private void Prepare(THost host, TReceipt restore)
        {
            TJournal snapshot = restore.snapshot;
            host.PrepareNpcRecords(restore, snapshot);
            restore.walletAfter = CopyRecoveryWallet(restore.walletBefore);
            if (restore.walletAfter.BranchId != snapshot.incomeBranch)
                restore.walletAfter.Reset(restore.participant, snapshot.incomeBranch);
            restore.walletAfter.AdoptBaseline(snapshot.incomeCommit, snapshot.incomeCumulative, Guid.NewGuid());
            host.ReconcileWallet(restore.walletAfter);
            host.PrepareEscrows(restore, snapshot);
            RequireManagedInputs(host, restore);
        }

        private static void CleanupStage(THost host, TReceipt restore)
        {
            host.CancelShop(restore);
            foreach (GameObject created in restore.created)
            {
                if (created == null) continue;
                try
                {
                    PickupObject pickup = created.GetComponent<PickupObject>();
                    if (restore.player != null && pickup != null) restore.player.additionalItems.Remove(pickup);
                    UnityEngine.Object.Destroy(created);
                }
                catch (Exception error) { host.Log("Uncommitted recovery escrow cleanup failed: " + error.Message); }
            }
        }

        private void InstallNative(THost host, TReceipt restore, bool appliedInventory)
        {
            PlayerController player = restore.player;
            if (appliedInventory) host.RestoreShopPersonal(player, restore);
            RequireManagedInputs(host, restore);
            host.StageDrops(restore);
            if (appliedInventory) host.RestoreAppearance(player, restore);
            RequireManagedInputs(host, restore);
            if (restore.snapshot.floor == restore.floor)
            {
                host.RestoreShop(restore);
                Dungeonator.DungeonData data = GameManager.Instance.Dungeon.data;
                int x = Mathf.FloorToInt(restore.snapshot.position.x), y = Mathf.FloorToInt(restore.snapshot.position.y);
                if (data.CheckInBoundsAndValid(x, y) && data[x, y].type == Dungeonator.CellType.FLOOR)
                    player.WarpToPoint(restore.snapshot.position, false, true);
                else
                {
                    restore.positionPending = true;
                    restore.positionBeforeRoomReplay = player.transform.position;
                }
                host.RestoreFloorNpcs(restore);
            }
        }

        // Native NPC callbacks can retire the binding or change the live inputs.
        // Recheck only after actual callbacks, before publishing any staged escrow.
        private void Publish(THost host, TReceipt restore)
        {
            RequireManagedInputs(host, restore);
            if (restore.snapshot.floor == restore.floor)
            {
                if (host.RestoreGunslingIfPresent(restore)) RequireManagedInputs(host, restore);
                if (host.RestoreWinchesterIfPresent(restore)) RequireManagedInputs(host, restore);
                host.RestoreGunSoul(restore);
            }
            host.InstallRecords(restore);
            InstallRecoveryWallet(restore.wallet, restore.walletAfter);
            host.InstallProgress(restore);
            // Install with the item cooldowns, never on receipt renewal. A later
            // floor or a restarted host owns a different cumulative ledger.
            if (restore.snapshot.floor == restore.floor && restore.snapshot.damageWire == restore.wire)
                host.RestoreCredit(restore.snapshot.damageGeneration, restore.snapshot.damageApplied, restore.snapshot.damageSequence);
            restore.completed = true;
            host.NotifyInstalled(restore);
        }

        internal void Restore(THost host, TJournal journal)
        {
            Guard.Enter();
            TReceipt restore = null;
            try
            {
                RequireRecovery(journal != null && host.MatchesSession(journal), "Recovery belongs to a different session.");
                PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                RequireRecovery(player != null, "Client recovery player is unavailable.");
                TReceipt previous;
                if (attempts.TryGetValue(player, out previous))
                {
                    RequireRecovery(previous.completed && !previous.failed && ReferenceEquals(previous.journal, journal),
                        "This native recovery attempt cannot be replayed.");
                    if (Current(host, previous) || TryRebind(host, journal)) return;
                    RequireRecovery(Renewable(host, previous, journal, player),
                        "This native recovery attempt cannot be replayed.");
                    Renew(host, journal, player);
                    return;
                }
                List<PlayerController> retired = new List<PlayerController>();
                foreach (PlayerController owner in attempts.Keys)
                    if (owner == null) retired.Add(owner);
                foreach (PlayerController owner in retired) attempts.Remove(owner);
                // A completed attempt belongs to the player instance that installed it. A different live
                // player must not adopt the journal and replay every native install (inventory, escrows,
                // npc records) on top of the state the first player already owns. A failed attempt is the
                // opposite case and stays retryable by a fresh player.
                foreach (KeyValuePair<PlayerController, TReceipt> holder in attempts)
                {
                    if (holder.Value == null || !holder.Value.completed || holder.Value.failed) continue;
                    RequireRecovery(!ReferenceEquals(holder.Value.journal, journal),
                        "A completed recovery attempt cannot be adopted by another player.");
                }
                RequireRecovery(attempts.Count < ClientJournalRestoreCapacity, "Recovery attempt capacity exhausted.");
                host.CancelPosition();
                restore = Capture(host, journal, player);
                Prepare(host, restore);
                host.CheckInventoryPreparation(journal, player);
                // A native attempt is consumed even when a later phase fails or retires its owner.
                restore.started = true;
                attempts.Add(player, restore);
                bool appliedInventory = !host.InventoryPrepared;
                if (appliedInventory)
                {
                    host.ApplyInventory(player, restore);
                    RequireManagedInputs(host, restore);
                    host.RestoreCrest(player, restore);
                }
                InstallNative(host, restore, appliedInventory);
                Publish(host, restore);
            }
            catch
            {
                if (restore != null && !restore.completed)
                {
                    restore.failed = true;
                    if (host.OwnerCurrent(restore)) host.RetainCrest(restore.player);
                    host.CleanupWinchester(restore);
                    host.CleanupGunsling(restore);
                    CleanupStage(host, restore);
                }
                throw;
            }
            finally { Guard.Clear(); }
        }
    }
}
