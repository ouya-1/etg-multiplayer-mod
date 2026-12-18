using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Session-owned ledger; Unity and private plugin types stay behind the typed port.
    internal sealed class NpcTradeDeliveryCoordinator
    {
        internal readonly NpcTradeJournalManager Journal = new NpcTradeJournalManager();
        internal readonly HashSet<Guid> RecoveredClaims = new HashSet<Guid>();
        internal int PersistedGeneration = -1;


        internal interface IClaimPort
        {
            bool Client { get; }
            bool OriginCurrent { get; }
            bool HasOwner { get; }
            bool HasPickup { get; }
            DebrisObject SourceDebris { get; }
            DebrisObject Grounded { get; }
            Guid Operation { get; }
            Guid Participant { get; }
            bool CanUse { get; }
            bool Registered(PickupObject pickup);
        }

        internal static bool CanClaim<P>(P port, PickupObject pickup) where P : struct, IClaimPort
        {
            return !port.Client && port.OriginCurrent && port.HasOwner && port.HasPickup
                && port.SourceDebris != null && port.Grounded != null
                && ReferenceEquals(port.Grounded, port.SourceDebris)
                && port.Operation != Guid.Empty && port.Participant != Guid.Empty
                && port.CanUse && port.Registered(pickup);
        }



        internal interface IRoutePort<TEquipment, TReward> where TEquipment : class where TReward : class
        {
            bool Eligible { get; }
            float RetryAt { get; }
            void Start(float retry);
            void Finish();
            Guid Operation { get; }
            TEquipment Validate(NpcTrade trade);
            byte[] Encode(TEquipment equipment);
            byte[] EncodeLiveReward();
            bool Compatible(byte[] equipment);
            float PositionX { get; }
            float PositionY { get; }
            bool Persist();
            TReward Find(Guid operation);
            TReward Bind(NpcTrade trade, TEquipment equipment);
            bool IsOriginal(TReward reward);
            void Publish(NpcTrade trade, TReward reward);
            void Report(Exception error);
        }

        internal void Route<P, TEquipment, TReward>(P port)
            where P : struct, IRoutePort<TEquipment, TReward>
            where TEquipment : class
            where TReward : class
        {
            if (!port.Eligible || Time.unscaledTime < port.RetryAt) return;
            port.Start(Time.unscaledTime + 0.5f);
            try
            {
                NpcTrade trade = Journal.Find(port.Operation);
                TEquipment equipment = port.Validate(trade);
                if (equipment == null) return;
                byte[] bytes = port.Encode(equipment);
                if (!NpcTradeCodec.Same(bytes, port.EncodeLiveReward()) || port.Validate(trade) == null) return;
                if (trade.proposedResult == null)
                {
                    if (!port.Compatible(bytes)) return;
                    trade.proposedResult = bytes;
                    trade.rewardX = port.PositionX;
                    trade.rewardY = port.PositionY;
                    Journal.RecordChange();
                }
                else if (!NpcTradeCodec.Same(trade.proposedResult, bytes)) return;
                if (!port.Persist() || port.Validate(trade) == null) return;
                TReward reward = port.Find(trade.id) ?? port.Bind(trade, equipment);
                // Reuse the exact returned original; no ordinary drop escrow or reroll.
                if (port.IsOriginal(reward) && trade.result != null && NpcTradeCodec.Same(trade.result, bytes))
                    port.Publish(trade, reward);
            }
            catch (Exception error) { port.Report(error); }
            finally { port.Finish(); }
        }

        internal interface ICommitPort
        {
            bool EnsureLoaded();
            bool InventoryMismatch { get; }
            bool Writing { get; set; }
            void SetCandidate(List<NpcTrade> candidate);
            Guid Participant { get; }
            Guid Branch { get; }
            uint Epoch { get; }
            int Floor { get; }
            PlayerController Player { get; }
            object Dungeon { get; }
            bool Current(PlayerController player, Guid participant, Guid branch, uint epoch, int floor);
            bool Persist();
            void InvalidateLoaded();
            void Report(Exception error);
        }

        internal bool Commit<P>(P port, List<NpcTrade> candidate) where P : struct, ICommitPort
        {
            if (!port.EnsureLoaded() || port.Writing || port.InventoryMismatch) return false;
            port.Writing = true;
            uint epoch = port.Epoch; Guid host = port.Participant, branch = port.Branch;
            int generation = Journal.Generation, floor = port.Floor;
            PlayerController player = port.Player;
            object dungeon = port.Dungeon;
            try
            {
                Journal.ValidateSuccessor(candidate);
                port.SetCandidate(candidate);
                if (!port.Persist()) return false;
                if (!port.Current(player, host, branch, epoch, floor) || generation != Journal.Generation
                    || !ReferenceEquals(dungeon, port.Dungeon))
                {
                    // The atomic write may have succeeded; reload before the next decision.
                    port.InvalidateLoaded();
                    return false;
                }
                if (!Journal.TryPublish(generation, candidate)) return false;
                PersistedGeneration = Journal.Generation;
                return true;
            }
            catch (Exception error) { port.Report(error); return false; }
            finally { port.SetCandidate(null); port.Writing = false; }
        }

        internal interface IRestorePort
        {
            Guid Participant { get; }
            uint Epoch { get; }
            int Floor { get; }
            bool Client { get; }
            void ValidateAssets(NpcTrade trade);
        }

        internal List<NpcTrade> Prepare<P>(P port, byte[] bytes, HashSet<Guid> recovered)
            where P : struct, IRestorePort
        {
            List<NpcTrade> restored = NpcTradeCodec.DecodeOptional(bytes);
            NpcTradeCodec.ValidateOwner(bytes, port.Participant, port.Epoch, port.Floor);
            foreach (NpcTrade trade in restored) port.ValidateAssets(trade);
            foreach (NpcTrade trade in restored) NpcTradeStorageFlow.RecoverLocalEvidence(trade, recovered);
            if (!port.Client) restored = NpcTradeStorageFlow.MergeHostRestore(Journal.Snapshot(), restored);
            return restored;
        }

        internal void Install(List<NpcTrade> restored, HashSet<Guid> recovered)
        {
            foreach (Guid id in recovered) RecoveredClaims.Add(id);
            Journal.BeginRestore(restored);
            Journal.RecordChange();
        }

        // The host chooses private native record types; this service owns their
        // single set of indexes and leases for the same lifetime as its journal.
        internal sealed class RewardBook<TReward, TExport> where TReward : class where TExport : class
        {
            internal readonly Dictionary<Guid, TReward> ByOperation = new Dictionary<Guid, TReward>();
            internal readonly Dictionary<PickupObject, TReward> ByObject = new Dictionary<PickupObject, TReward>();
            internal readonly Dictionary<PickupObject, TExport> DeferredExports = new Dictionary<PickupObject, TExport>();
            internal TReward ClaimInFlight, Materializing;

            internal void Reset()
            {
                ByOperation.Clear();
                ByObject.Clear();
                DeferredExports.Clear();
                ClaimInFlight = Materializing = null;
            }
        }

        private readonly object rewardBook;
        private float maintenanceAt;
        private int tickCursor;
        internal NpcTradeDeliveryCoordinator() : this(null) {}
        private NpcTradeDeliveryCoordinator(object rewardBook) { this.rewardBook = rewardBook; }

        internal static NpcTradeDeliveryCoordinator WithRewards<TReward, TExport>()
            where TReward : class where TExport : class
        {
            return new NpcTradeDeliveryCoordinator(new RewardBook<TReward, TExport>());
        }

        internal RewardBook<TReward, TExport> Rewards<TReward, TExport>()
            where TReward : class where TExport : class
        {
            return (RewardBook<TReward, TExport>)rewardBook;
        }

        internal void ResetMaintenance() { maintenanceAt = 0f; tickCursor = 0; }


        private int hostJournalGeneration;
        internal int HostJournalGeneration { get { return hostJournalGeneration; } }
        internal void InvalidateHostJournalSnapshot() { hostJournalGeneration++; }

        internal interface IHostReadPort<TJournal, TInventory> where TJournal : class
        {
            bool Client { get; }
            Guid Participant { get; }
            Guid Branch { get; }
            uint Epoch { get; }
            int Floor { get; }
            PlayerController Player { get; }
            object Dungeon { get; }
            bool Loaded(Guid branch, uint epoch);
            bool Current(PlayerController player, Guid host, Guid branch, uint epoch, int floor);
            bool Writing { get; }
            bool Loading { get; set; }
            string Path(Guid host, Guid branch, uint epoch);
            bool Exists(string path);
            TJournal Read(string path, Guid host, Guid branch, uint epoch, int floor);
            byte[] Trades(TJournal journal);
            void ValidateAssets(NpcTrade trade);
            TInventory CaptureInventory(PlayerController player);
            byte[] EncodeInventory(TInventory inventory);
            void ApplyNativeContext(TJournal journal, TInventory inventory, byte[] inventoryBytes, int floor);
            void ObservePickup(int pickupId);
            void RestoreCrest(TJournal journal);
            void SetLoaded(Guid branch, uint epoch);
            void Report(Exception error);
        }

        internal bool EnsureHost<P,TJournal,TInventory>(P port)
            where P : struct, IHostReadPort<TJournal,TInventory> where TJournal : class
        {
            if (port.Client) return false;
            Guid host = port.Participant, branch = port.Branch;
            if (port.Loaded(branch, port.Epoch)) return true;
            PlayerController player = port.Player;
            if (!port.Current(player, host, branch, port.Epoch, port.Floor)) return false;
            if (port.Loading || port.Writing) return false;
            port.Loading = true;
            try
            {
                uint epoch = port.Epoch;
                int floor = port.Floor, generation = Journal.Generation;
                object dungeon = port.Dungeon;
                string path = port.Path(host, branch, epoch);
                if (port.Exists(path))
                {
                    TJournal journal = port.Read(path, host, branch, epoch, floor);
                    List<NpcTrade> restored = NpcTradeCodec.DecodeOptional(port.Trades(journal));
                    foreach (NpcTrade trade in restored) port.ValidateAssets(trade);
                    TInventory currentInventory = port.CaptureInventory(player);
                    byte[] inventory = port.EncodeInventory(currentInventory);
                    if (!port.Current(player, host, branch, epoch, floor) || generation != Journal.Generation
                        || !ReferenceEquals(dungeon, port.Dungeon)) return false;
                    port.ApplyNativeContext(journal, currentInventory, inventory, floor);
                    Journal.BeginRestore(restored);
                    foreach (NpcTrade trade in Journal)
                    {
                        port.ObservePickup(trade.pickupId);
                        if (trade.participant == port.Participant)
                            NpcTradeStorageFlow.RecoverLocalEvidence(trade, RecoveredClaims);
                    }
                    port.RestoreCrest(journal);
                }
                port.SetLoaded(branch, epoch);
                Journal.RecordChange();
                return true;
            }
            catch (Exception error) { port.Report(error); return false; }
            finally { port.Loading = false; }
        }

        internal interface ILocalPersistencePort
        {
            bool Ready { get; }
            bool NativeMutationInProgress { get; }
            bool Client { get; }
            bool EnsureHost();
            bool InventoryMismatch { get; }
            bool PersistClient();
            bool PersistHost();
        }

        internal bool PersistLocal<P>(P port) where P : struct, ILocalPersistencePort
        {
            if (!port.Ready || port.NativeMutationInProgress) return false;
            int generation = Journal.Generation;
            if (port.Client && generation == PersistedGeneration) return true;
            bool saved;
            if (port.Client) saved = port.PersistClient();
            else
            {
                if (!port.EnsureHost() || port.InventoryMismatch) return false;
                generation = Journal.Generation;
                if (generation == PersistedGeneration) return true;
                saved = port.PersistHost();
            }
            if (!saved || generation != Journal.Generation) return false;
            PersistedGeneration = generation;
            return true;
        }

        internal interface IMaintenancePort
        {
            bool Ready { get; }
            bool Client { get; }
            bool EnsureHost();
            bool ClaimInFlight { get; }
            bool Persist();
            Guid Participant { get; }
            void Retry(NpcTrade trade);
            void Report(Exception error);
        }

        internal void Tick<P>(P port) where P : struct, IMaintenancePort
        {
            if (!port.Ready) return;
            if (!port.Client && !port.EnsureHost()) return;
            if (Journal.Count == 0 || Time.unscaledTime < maintenanceAt) return;
            maintenanceAt = Time.unscaledTime + 0.05f;
            if (PersistedGeneration != Journal.Generation && !port.ClaimInFlight && !port.Persist()) return;
            for (int visited = 0; visited < Journal.Count; visited++)
            {
                if (tickCursor >= Journal.Count) tickCursor = 0;
                NpcTrade trade = Journal.At(tickCursor++);
                if (trade.participant != port.Participant
                    || (trade.localClaim == NpcTradeLocalClaim.Applied && trade.claim == NpcTradeClaim.Acknowledged)) continue;
                bool finished = trade.result == null && trade.proposedResult == null;
                foreach (NpcTradePayment payment in trade.payments)
                    if (payment.stage != NpcTradePaymentStage.Cancelled) { finished = false; break; }
                if (finished) continue;
                try { port.Retry(trade); }
                catch (Exception error) { port.Report(error); }
                break;
            }
        }
    }
}
