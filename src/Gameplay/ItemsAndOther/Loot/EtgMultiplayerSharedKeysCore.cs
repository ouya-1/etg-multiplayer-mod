using System;
using System.Collections.Generic;
using System.IO;
using EtgMultiplayer;

namespace EtgMultiplayerMod
{
    public static class SharedKeyPolicy
    {
        public const int InitialTeamKeys = 1;
        public const int OrdinaryKeyId = 67;
        public const int IronKeyId = 147; // KeyBullet Placeable grants the same KeyBullets as #67.
        public const int RatKeyId = 727;
        public const int NpcJailKeyId = 392;

        public static bool IsEnabled(RunDifficultyRules rules) { return true; }
        public static int GetInitialKeys(RunDifficultyRules rules) { return InitialTeamKeys; }
        public static int GetDropRetentionPercent(RunDifficultyRules rules) { return 100; }
        public static int GetCatchUpKeys(RunDifficultyRules rules) { return 0; }

        public static bool IsOrdinarySharedKeyItemId(int pickupId, bool isRatKey)
        {
            if (isRatKey || pickupId == RatKeyId || pickupId == NpcJailKeyId) return false;
            return pickupId == OrdinaryKeyId || pickupId == IronKeyId;
        }

        // Only Castle 1 is first floor. The Oubliette uses the later-floor rate.
        // Round the rate to hundredths BEFORE applying it to the vanilla price.
        public static decimal GetShopKeyPriceMultiplier(int frozenPlayerCount, RunDifficultyRules rules,
            bool isFirstFloor)
        {
            int players = Math.Min(4, Math.Max(2, frozenPlayerCount));
            if (players == 2 || (players == 3 && isFirstFloor)) return 1m;
            decimal b = 1m + rules.EvaluateRewardTier() / 10m;
            decimal rate = players == 3 ? 1.20m * b : isFirstFloor ? 4m * b / 3m : 1.60m * b;
            return Math.Round(rate, 2);
        }

        public static int ComputeShopKeyPrice(int baseModifiedPrice, int frozenPlayerCount,
            RunDifficultyRules rules, bool isFirstFloor)
        {
            if (baseModifiedPrice <= 0) return baseModifiedPrice;
            decimal price = baseModifiedPrice * GetShopKeyPriceMultiplier(frozenPlayerCount, rules, isFirstFloor);
            // ShopItemController.ModifiedPrice uses Mathf.RoundToInt (nearest, ties to even).
            return (int)Math.Min(int.MaxValue, Math.Max(1m, Math.Round(price, 0, MidpointRounding.ToEven)));
        }
    }
}

namespace EtgMultiplayer
{
    public enum SharedKeyCategory : byte
    {
        None = 0, Door = 1, Chest = 2, Lock = 3, Oubliette = 4, Pickup = 5, Shop = 6, Direct = 7
    }

    public enum SharedKeyReason : byte
    {
        None = 0, Pickup = 1, ShopPurchase = 2, Shrine = 3, Sweep = 4, Direct = 5,
        InfiniteKey = 6, InsufficientKeys = 7, TargetBusy = 8, Invalid = 9,
        InvalidToken = 10, Failed = 11, OublietteWaiver = 12
    }

    public enum SharedKeyPhase : byte
    {
        Reserve = 1, Reserved = 2, Commit = 3, Committed = 4, Failed = 5, Rejected = 6,
        Credit = 7, Snapshot = 8
    }

    [Serializable]
    public struct SharedKeyTxOutcome
    {
        public Guid PlayerId;
        public long TxId, TargetId, Token, Version;
        public int ReservedCost, Balance;
        public SharedKeyPhase Phase;
        public SharedKeyCategory Category;
        public SharedKeyReason Reason;
    }

    [Serializable]
    public struct SharedKeyPurchase
    {
        public Guid PlayerId;
        public int ShopId, SlotIndex, StockGen;

        public override int GetHashCode()
        {
            unchecked { return ((PlayerId.GetHashCode() * 397 ^ ShopId) * 397 ^ SlotIndex) * 397 ^ StockGen; }
        }
    }

    // Detached value records; only settled transactions survive recovery. No live
    // token is restored, but the high-water mark prevents reusing an old token.
    [Serializable]
    public sealed class SharedKeyCheckpoint
    {
        public Guid RunId;
        public int FloorGeneration, SharedKeyCount;
        public long Version, LastToken;
        public bool OublietteWaiverUsed;
        public int[] Pickups;
        public SharedKeyPurchase[] Purchases;
        public SharedKeyTxOutcome[] Settled;
        public SharedKeyPacket[] Bottles = new SharedKeyPacket[0];
    }

    public sealed class SharedKeyLedger
    {
        // The enclosing tables belong to exactly one (run, floor) and are
        // replaced/cleared on every scope change. Never accept an older floor.
        private struct TxKey
        {
            public readonly Guid PlayerId;
            public readonly long TxId;

            public TxKey(Guid playerId, long txId) { PlayerId = playerId; TxId = txId; }
            public override int GetHashCode()
            {
                unchecked { return PlayerId.GetHashCode() * 397 ^ TxId.GetHashCode(); }
            }
        }

        private readonly object gate = new object();
        private readonly Dictionary<TxKey, SharedKeyTxOutcome> pending = new Dictionary<TxKey, SharedKeyTxOutcome>();
        private readonly HashSet<long> targets = new HashSet<long>();
        private Dictionary<TxKey, SharedKeyTxOutcome> settled = new Dictionary<TxKey, SharedKeyTxOutcome>();
        private HashSet<int> pickups = new HashSet<int>();
        private HashSet<SharedKeyPurchase> purchases = new HashSet<SharedKeyPurchase>();

        private Guid run;
        private int floor, count, reserved;
        private long version, lastToken;
        private bool waiverUsed;

        public Guid RunId { get { lock (gate) return run; } }
        public int FloorGeneration { get { lock (gate) return floor; } }
        public int SharedKeyCount { get { lock (gate) return count; } }
        public int TotalReserved { get { lock (gate) return reserved; } }
        public long Version { get { lock (gate) return version; } }
        public bool OublietteWaiverUsed { get { lock (gate) return waiverUsed; } }

        private void ClearPending()
        {
            pending.Clear();
            targets.Clear();
            reserved = 0;
        }

        private void ClearFloor()
        {
            ClearPending();
            settled.Clear();
            pickups.Clear();
            purchases.Clear();
        }

        public void ResetForNewRun(Guid runId, int initialKeys = EtgMultiplayerMod.SharedKeyPolicy.InitialTeamKeys)
        {
            if (runId == Guid.Empty) throw new ArgumentException("Missing run id", "runId");
            lock (gate)
            {
                ClearFloor();
                run = runId;
                floor = 1;
                count = Math.Max(0, initialKeys);
                version = 0;
                waiverUsed = false;
                // Keep tokens unique even if the same player reuses txId in the next run.
            }
        }

        public void AdvanceFloor(int newFloorGen)
        {
            lock (gate)
            {
                if (run == Guid.Empty || newFloorGen <= floor) return;
                if (version == long.MaxValue) throw new InvalidOperationException("Version exhausted");
                ClearFloor();
                floor = newFloorGen;
                version++;
            }
        }

        private bool CanCredit(int amount)
        {
            return run != Guid.Empty && amount > 0 && amount <= int.MaxValue - count && version < long.MaxValue;
        }

        private void Credit(int amount)
        {
            count += amount;
            version++;
        }

        public bool TryCreditPickup(int pickupNetId, int amount)
        {
            lock (gate)
            {
                if (!CanCredit(amount) || !pickups.Add(pickupNetId)) return false;
                Credit(amount);
                return true;
            }
        }

        internal bool HasShopPurchase(SharedKeyPacket packet)
        {
            lock (gate)
            {
                return packet.RunId == run && packet.FloorGeneration == floor
                    && packet.TargetId > 0 && packet.TargetId <= int.MaxValue && packet.Draw <= 65535
                    && purchases.Contains(new SharedKeyPurchase {
                        PlayerId = packet.PlayerId, ShopId = (int)packet.TargetId,
                        SlotIndex = (int)packet.Draw, StockGen = packet.StockGeneration
                    });
            }
        }

        public bool TryCreditShopPurchase(Guid playerId, int shopId, int slotIndex, int stockGen, int amount)
        {
            lock (gate)
            {
                if (!CanCredit(amount) || playerId == Guid.Empty || slotIndex < 0 || stockGen < 0) return false;
                SharedKeyPurchase key = new SharedKeyPurchase {
                    PlayerId = playerId, ShopId = shopId, SlotIndex = slotIndex, StockGen = stockGen
                };
                if (!purchases.Add(key)) return false;
                Credit(amount);
                return true;
            }
        }

        public bool TryCreditDirect(Guid playerId, long txId, int amount, SharedKeyReason reason)
        {
            lock (gate)
            {
                TxKey key = new TxKey(playerId, txId);
                if (!CanCredit(amount) || playerId == Guid.Empty || txId <= 0
                    || reason < SharedKeyReason.Shrine || reason > SharedKeyReason.Direct
                    || settled.ContainsKey(key) || pending.ContainsKey(key)) return false;
                Credit(amount);
                settled.Add(key, new SharedKeyTxOutcome {
                    PlayerId = playerId, TxId = txId, Category = SharedKeyCategory.Direct,
                    Phase = SharedKeyPhase.Committed, Reason = reason, Balance = count, Version = version
                });
                return true;
            }
        }

        // True means the host should perform the native operation exactly once.
        // On a retry, return false and replay the original pending or terminal response.
        public bool TryReserveSpend(Guid playerId, long txId, long targetId, int cost, bool holderHasInfiniteKey,
            SharedKeyCategory category, out SharedKeyTxOutcome outcome)
        {
            lock (gate)
            {
                TxKey key = new TxKey(playerId, txId);
                if (settled.TryGetValue(key, out outcome) || pending.TryGetValue(key, out outcome)) return false;
                outcome = new SharedKeyTxOutcome {
                    PlayerId = playerId, TxId = txId, TargetId = targetId, Category = category,
                    Version = version, Balance = count, Phase = SharedKeyPhase.Rejected, Reason = SharedKeyReason.Invalid
                };
                if (run == Guid.Empty || playerId == Guid.Empty || txId <= 0) return false;
                int effectiveCost = holderHasInfiniteKey ? 0 : cost;
                if (targetId == 0 || cost < 0 || (!holderHasInfiniteKey && cost == 0)
                    || category < SharedKeyCategory.Door || category > SharedKeyCategory.Oubliette
                    || lastToken == long.MaxValue || version == long.MaxValue)
                    outcome.Reason = SharedKeyReason.Invalid;
                else if (targets.Contains(targetId)) outcome.Reason = SharedKeyReason.TargetBusy;
                else if (effectiveCost > count - reserved) outcome.Reason = SharedKeyReason.InsufficientKeys;
                else
                {
                    outcome.Phase = SharedKeyPhase.Reserved;
                    outcome.Reason = holderHasInfiniteKey ? SharedKeyReason.InfiniteKey : SharedKeyReason.None;
                    outcome.ReservedCost = effectiveCost;
                    outcome.Token = ++lastToken;
                    pending.Add(key, outcome);
                    targets.Add(targetId);
                    reserved += effectiveCost;
                    return true;
                }
                settled.Add(key, outcome);
                return false;
            }
        }

        public SharedKeyTxOutcome CommitReservation(Guid playerId, long txId, long token, bool succeeded)
        {
            lock (gate)
            {
                TxKey key = new TxKey(playerId, txId);
                SharedKeyTxOutcome result;
                if (settled.TryGetValue(key, out result)) return result;
                if (!pending.TryGetValue(key, out result) || token != result.Token)
                    return new SharedKeyTxOutcome {
                        PlayerId = playerId, TxId = txId, Balance = count, Version = version,
                        Phase = SharedKeyPhase.Rejected, Reason = SharedKeyReason.InvalidToken
                    };

                pending.Remove(key);
                targets.Remove(result.TargetId);
                reserved -= result.ReservedCost;
                if (succeeded && version < long.MaxValue)
                {
                    count -= result.ReservedCost;
                    version++;
                    result.Phase = SharedKeyPhase.Committed;
                }
                else
                {
                    result.Phase = SharedKeyPhase.Failed;
                    result.Reason = SharedKeyReason.Failed;
                }
                result.Balance = count;
                result.Version = version;
                settled.Add(key, result);
                return result;
            }
        }

        // Host calls only at the Castle 1 Oubliette entrance. A pending debit
        // cannot be counted as either a paid key or a deficit; settle it first.
        public bool TryApplyOublietteDeficitWaiver(int remainingLocks, bool teamCanStillAcquireOrdinaryKey,
            out int paidFromPool, out int waivedLocks)
        {
            lock (gate)
            {
                paidFromPool = waivedLocks = 0;
                if (run == Guid.Empty || floor != 1 || waiverUsed || teamCanStillAcquireOrdinaryKey
                    || remainingLocks <= count || remainingLocks > 2 || reserved != 0
                    || version == long.MaxValue) return false;
                paidFromPool = count;
                waivedLocks = remainingLocks - paidFromPool;
                count = 0;
                waiverUsed = true;
                version++;
                return true;
            }
        }

        public SharedKeyCheckpoint ExportCheckpoint()
        {
            lock (gate)
            {
                SharedKeyCheckpoint snapshot = new SharedKeyCheckpoint {
                    RunId = run, FloorGeneration = floor, SharedKeyCount = count, Version = version,
                    LastToken = lastToken, OublietteWaiverUsed = waiverUsed,
                    Pickups = new int[pickups.Count], Purchases = new SharedKeyPurchase[purchases.Count],
                    Settled = new SharedKeyTxOutcome[settled.Count]
                };
                pickups.CopyTo(snapshot.Pickups);
                purchases.CopyTo(snapshot.Purchases);
                settled.Values.CopyTo(snapshot.Settled, 0);
                return snapshot;
            }
        }

        public void ImportCheckpoint(SharedKeyCheckpoint checkpoint)
        {
            if (checkpoint == null) throw new ArgumentNullException("checkpoint");
            if (checkpoint.RunId == Guid.Empty || checkpoint.FloorGeneration < 1 || checkpoint.SharedKeyCount < 0
                || checkpoint.Version < 0 || checkpoint.LastToken < 0 || checkpoint.Pickups == null
                || checkpoint.Purchases == null || checkpoint.Settled == null)
                throw new ArgumentException("Invalid shared key checkpoint", "checkpoint");

            // Build the replacement before changing any live state.
            Dictionary<TxKey, SharedKeyTxOutcome> restored = new Dictionary<TxKey, SharedKeyTxOutcome>();
            foreach (SharedKeyTxOutcome outcome in checkpoint.Settled)
            {
                if ((outcome.Phase != SharedKeyPhase.Committed && outcome.Phase != SharedKeyPhase.Failed
                    && outcome.Phase != SharedKeyPhase.Rejected) || outcome.PlayerId == Guid.Empty
                    || outcome.TxId <= 0 || outcome.Version < 0 || outcome.Version > checkpoint.Version
                    || outcome.Balance < 0 || outcome.Token < 0 || outcome.Token > checkpoint.LastToken)
                    throw new ArgumentException("Invalid settled transaction", "checkpoint");
                restored.Add(new TxKey(outcome.PlayerId, outcome.TxId), outcome);
            }
            HashSet<int> restoredPickups = new HashSet<int>(checkpoint.Pickups);
            HashSet<SharedKeyPurchase> restoredPurchases = new HashSet<SharedKeyPurchase>(checkpoint.Purchases);
            lock (gate)
            {
                ClearPending();
                run = checkpoint.RunId;
                floor = checkpoint.FloorGeneration;
                count = checkpoint.SharedKeyCount;
                version = checkpoint.Version;
                lastToken = Math.Max(lastToken, checkpoint.LastToken);
                waiverUsed = checkpoint.OublietteWaiverUsed;
                settled = restored;
                pickups = restoredPickups;
                purchases = restoredPurchases;
            }
        }
    }

    public struct SharedKeyPacket
    {
        public byte MessageCode;
        public SharedKeyPhase Phase;
        public Guid RunId;
        public int FloorGeneration;
        public Guid PlayerId;
        public long TxId, TargetId, Version;
        public int Balance;
        public SharedKeyCategory Category;
        public SharedKeyReason Reason;
        public ushort Flags;
        public int Cost, Amount;
        public uint EquipmentSequence;
        public long Token;
        public uint Draw;
        public int StockGeneration;
    }

    public static class SharedKeyWire
    {
        public const int Size = 104;
        public const byte Marker = (byte)'K';
#if ETGM_DIFFICULTY_OFFLINE_TEST
        // Mirror the shared header without pulling in the plugin transport.
        public const uint Magic = 0x4D475445;
        public const byte Revision = 255;
        public const byte Request = 0xA0, State = 0xA1;
#else
        public const uint Magic = WireProtocol.Magic;
        public const byte Revision = WireProtocol.Revision;
        public const byte Request = DoorLockWire.MsgDoorLockRequest, State = DoorLockWire.MsgDoorLockState;
#endif

        private static bool ValidPhase(byte code, SharedKeyPhase phase)
        {
            if (code == Request)
                return phase == SharedKeyPhase.Reserve || phase == SharedKeyPhase.Commit || phase == SharedKeyPhase.Credit;
            return code == State && (phase == SharedKeyPhase.Reserved || phase == SharedKeyPhase.Committed
                || phase == SharedKeyPhase.Failed || phase == SharedKeyPhase.Rejected || phase == SharedKeyPhase.Snapshot);
        }

        public static bool IsSharedKeyPacket(byte[] data, int offset, int length)
        {
            if (data == null || length != Size || offset < 0 || offset > data.Length - Size) return false;
            return data[offset] == (Magic & 255) && data[offset + 1] == ((Magic >> 8) & 255)
                && data[offset + 2] == ((Magic >> 16) & 255) && data[offset + 3] == (Magic >> 24)
                && (data[offset + 4] == Request || data[offset + 4] == State)
                && data[offset + 5] == Marker && data[offset + 7] == Revision;
        }

        private static bool Valid(SharedKeyPacket p)
        {
            if (!ValidPhase(p.MessageCode, p.Phase) || p.RunId == Guid.Empty || p.FloorGeneration < 0
                || p.Version < 0 || p.Balance < 0 || p.Category > SharedKeyCategory.Direct
                || p.Reason > SharedKeyReason.OublietteWaiver || p.Cost < 0 || p.Amount < 0
                || p.Token < 0 || p.StockGeneration < 0) return false;
            if (p.Phase == SharedKeyPhase.Snapshot) return p.TxId >= 0;
            if (p.PlayerId == Guid.Empty || p.TxId <= 0) return false;
            if (p.Phase == SharedKeyPhase.Reserve || p.Phase == SharedKeyPhase.Reserved || p.Phase == SharedKeyPhase.Commit)
            {
                if (p.TargetId == 0 || p.Category < SharedKeyCategory.Door || p.Category > SharedKeyCategory.Oubliette)
                    return false;
                if (p.Phase != SharedKeyPhase.Reserve && p.Token == 0) return false;
            }
            return p.Phase != SharedKeyPhase.Credit || p.Amount > 0;
        }

        // BinaryWriter/BinaryReader specify little-endian integers independent of
        // CPU byte order. GUIDs use the same byte order as Guid.ToByteArray().
        public static byte[] Encode(SharedKeyPacket p)
        {
            if (!Valid(p)) throw new ArgumentException("Invalid shared key packet", "p");
            byte[] data = new byte[Size];
            using (BinaryWriter w = new BinaryWriter(new MemoryStream(data, true)))
            {
                w.Write(Magic);                 // 0
                w.Write(p.MessageCode);         // 4
                w.Write(Marker);                // 5
                w.Write((byte)p.Phase);         // 6
                w.Write(Revision);              // 7
                w.Write(p.RunId.ToByteArray()); // 8
                w.Write(p.FloorGeneration);     // 24
                w.Write(p.PlayerId.ToByteArray()); // 28
                w.Write(p.TxId);                // 44
                w.Write(p.TargetId);            // 52
                w.Write(p.Version);             // 60
                w.Write(p.Balance);             // 68
                w.Write((byte)p.Category);      // 72
                w.Write((byte)p.Reason);        // 73
                w.Write(p.Flags);               // 74
                w.Write(p.Cost);                // 76
                w.Write(p.Amount);              // 80
                w.Write(p.EquipmentSequence);   // 84
                w.Write(p.Token);               // 88
                w.Write(p.Draw);                // 96
                w.Write(p.StockGeneration);     // 100
            }
            return data;
        }

        public static bool TryDecode(byte[] data, out SharedKeyPacket packet)
        {
            return TryDecode(data, 0, data == null ? 0 : data.Length, out packet);
        }

        public static bool TryDecode(byte[] data, int offset, int length, out SharedKeyPacket packet)
        {
            packet = new SharedKeyPacket();
            if (!IsSharedKeyPacket(data, offset, length)) return false;
            SharedKeyPacket p = new SharedKeyPacket {
                MessageCode = data[offset + 4], Phase = (SharedKeyPhase)data[offset + 6]
            };
            using (BinaryReader r = new BinaryReader(new MemoryStream(data, offset + 8, Size - 8, false)))
            {
                p.RunId = new Guid(r.ReadBytes(16));
                p.FloorGeneration = r.ReadInt32();
                p.PlayerId = new Guid(r.ReadBytes(16));
                p.TxId = r.ReadInt64();
                p.TargetId = r.ReadInt64();
                p.Version = r.ReadInt64();
                p.Balance = r.ReadInt32();
                p.Category = (SharedKeyCategory)r.ReadByte();
                p.Reason = (SharedKeyReason)r.ReadByte();
                p.Flags = r.ReadUInt16();
                p.Cost = r.ReadInt32();
                p.Amount = r.ReadInt32();
                p.EquipmentSequence = r.ReadUInt32();
                p.Token = r.ReadInt64();
                p.Draw = r.ReadUInt32();
                p.StockGeneration = r.ReadInt32();
            }
            if (!Valid(p)) return false;
            packet = p;
            return true;
        }
    }
}
