using System;
using System.Collections.Generic;

// Frozen pre-R3 currency semantics.
//
// This is a faithful, self-contained copy of the shipped C implementation that
// the R3 income model replaces.  It exists so every R3 counterexample is shown
// against the old logic instead of being argued in prose:
//   * per-grant `amount` credit with a bounded id set as the only dedup;
//   * generation compare that adopts any newer generation's value blindly;
//   * an ACK that closes a grant id globally, with no participant check;
//   * a coin removed on collection and re-created by any later Spawn;
//   * no durable watermark at all (the wallet and the watermark are the same
//     memory state, so an acknowledgement cannot lag a file).
// Never compiled into the product.
public static class LegacyCIncome
{
    public const int AppliedGrantHistory = 256;

    public sealed class Ledger
    {
        public uint incomeGeneration = 1;
        public long appliedEarned;
        public uint appliedEarnedGeneration = 1;
        public long wallet;
        public readonly HashSet<uint> appliedCoinGrantIds = new HashSet<uint>();
        public readonly List<uint> appliedCoinGrantOrder = new List<uint>();
        public readonly Dictionary<uint, float> pendingGrantRetry = new Dictionary<uint, float>();
        public int walletWrites;
        public long coinGrantDuplicates;
        public long coinStaleGenerationRejects;

        // Copy of ApplyCoinGrant (shipped): the wallet grows by `amount` and the
        // only thing that can stop a second credit is the bounded id set.
        public void ApplyCoinGrant(uint grantId, uint generation, int amount)
        {
            if (generation > incomeGeneration)
            {
                incomeGeneration = generation;
                appliedEarnedGeneration = generation;
                appliedEarned = 0;
            }
            else if (generation < incomeGeneration)
            {
                coinStaleGenerationRejects++;
                return;
            }
            if (!appliedCoinGrantIds.Add(grantId))
            {
                coinGrantDuplicates++;
                return;
            }
            appliedCoinGrantOrder.Add(grantId);
            if (appliedCoinGrantOrder.Count > AppliedGrantHistory)
            {
                appliedCoinGrantIds.Remove(appliedCoinGrantOrder[0]);
                appliedCoinGrantOrder.RemoveAt(0);
            }
            wallet += amount;
            walletWrites++;
            appliedEarned += amount;
            appliedEarnedGeneration = generation;
        }

        // Copy of HandleCoinLedger (shipped): a same-generation snapshot only
        // repairs upward; a different generation is adopted unconditionally.
        public void HandleCoinLedger(uint generation, long authoritative)
        {
            if (generation == appliedEarnedGeneration && generation == incomeGeneration)
            {
                long delta = authoritative - appliedEarned;
                if (delta > 0)
                {
                    wallet += (int)Math.Min(delta, int.MaxValue);
                    walletWrites++;
                    appliedEarned = authoritative;
                }
            }
            else if (generation != incomeGeneration)
            {
                incomeGeneration = generation;
                appliedEarned = authoritative;
                appliedEarnedGeneration = generation;
            }
        }

        // Copy of HandleCoinGrantAck (shipped): the ack carries only a grant id,
        // so whoever sends it closes the delivery for every receiver.
        public void HandleCoinGrantAck(uint grantId)
        {
            pendingGrantRetry.Remove(grantId);
        }
    }

    // Copy of the shipped host coin lifecycle: collection removes the coin from
    // worldCoins, and a later Spawn with the same id finds the dictionary empty.
    public sealed class WorldCoins
    {
        public readonly Dictionary<uint, byte> coins = new Dictionary<uint, byte>();
        public int replicasCreated;

        public void Spawn(uint coinId)
        {
            if (coins.ContainsKey(coinId)) return;
            coins[coinId] = 1; // Grounded
            replicasCreated++;
        }

        public void Collect(uint coinId)
        {
            byte phase;
            if (!coins.TryGetValue(coinId, out phase) || phase >= 3) return;
            coins[coinId] = 3; // Collected
            coins.Remove(coinId);
        }

        // HandleCoinClaim (shipped) answers only by granting: a duplicate claim
        // for an already collected coin returns nothing at all.
        public bool Claim(uint coinId, out string receipt)
        {
            receipt = null;
            byte phase;
            if (!coins.TryGetValue(coinId, out phase) || phase >= 3) return false;
            return true;
        }
    }
}
