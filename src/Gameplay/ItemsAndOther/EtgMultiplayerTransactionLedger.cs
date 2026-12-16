using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Connection/session/floor-scoped transaction ledger for reliable game
    // transactions (Blank events, environment damage requests).
    //
    // Kept free of UnityEngine so the protocol rules the plugin applies in game
    // can be exercised by plain unit tests (and by the in-game smoke suite):
    //   * uint transaction numbers with wrap-safe comparison, so a client that
    //     stops and resumes across 2^31 events cannot replay an old blank;
    //   * a bounded recent window, so a retransmitted request is recognised
    //     even after newer transactions arrived (the old 16-value window could
    //     not tell a late retransmission from a new event);
    //   * an explicit two-step lifecycle (IsNew -> Admit / Update), so a
    //     request is only registered after it was admitted: a queue-full
    //     rejection must not poison the retry, and a duplicate must never
    //     execute twice.
    //
    // The ledger belongs to one connection (or one sender role) and is cleared
    // whenever the session, floor or connection generation changes.
    public sealed class TransactionLedger
    {
        public const int RecentCapacity = 64;
        private const byte StatusNone = 0;
        private const byte StatusAccepted = 1;
        private const byte StatusExecuted = 2;

        private uint highest;
        private bool hasHighest;
        private readonly List<uint> order = new List<uint>();
        private readonly Dictionary<uint, byte> recent = new Dictionary<uint, byte>();

        public int Count { get { return order.Count; } }
        public uint Highest { get { return highest; } }
        public bool HasHighest { get { return hasHighest; } }

        public static byte Accepted { get { return StatusAccepted; } }
        public static byte Executed { get { return StatusExecuted; } }
        public static byte Unknown { get { return StatusNone; } }

        // Wrap-safe: true when txn is strictly after the highest admitted one.
        public bool IsNew(uint txn)
        {
            if (!hasHighest) return true;
            return unchecked((int)(txn - highest)) > 0;
        }

        public bool Contains(uint txn)
        {
            return recent.ContainsKey(txn);
        }

        public byte StatusOf(uint txn)
        {
            byte status;
            return recent.TryGetValue(txn, out status) ? status : StatusNone;
        }

        // Registers a transaction that has been admitted for execution (or, for
        // host-authored relays, one that has been accepted for application).
        public void Admit(uint txn, byte status)
        {
            if (recent.ContainsKey(txn))
            {
                recent[txn] = status;
                return;
            }
            if (IsNew(txn))
            {
                highest = txn;
                hasHighest = true;
            }
            recent[txn] = status;
            order.Add(txn);
            while (order.Count > RecentCapacity)
            {
                uint oldest = order[0];
                order.RemoveAt(0);
                recent.Remove(oldest);
            }
        }

        public void Update(uint txn, byte status)
        {
            if (recent.ContainsKey(txn)) recent[txn] = status;
        }

        public void Clear()
        {
            highest = 0;
            hasHighest = false;
            order.Clear();
            recent.Clear();
        }

        // How many of the recent transactions are still in a non-terminal
        // state; used to keep per-connection in-flight work bounded.
        public int CountWithStatus(byte status)
        {
            int count = 0;
            for (int i = 0; i < order.Count; i++)
            {
                byte value;
                if (recent.TryGetValue(order[i], out value) && value == status) count++;
            }
            return count;
        }
    }

    // Environment requests can arrive for the first time below the highest
    // admitted transaction. Retain the nearest serials, not insertion order:
    // an ancient idempotent door request must not evict an in-window damage id.
    public sealed class EnvironmentTransactionLedger
    {
        public const int RecentCapacity = 64;
        private uint highest;
        private bool hasHighest;
        private readonly Dictionary<uint, byte> recent = new Dictionary<uint, byte>();

        public int Count { get { return recent.Count; } }
        public uint Highest { get { return highest; } }
        public bool HasHighest { get { return hasHighest; } }
        public static byte Accepted { get { return 1; } }
        public static byte Executed { get { return 2; } }
        public static byte Unknown { get { return 0; } }

        public bool IsNew(uint txn)
        {
            return !hasHighest || unchecked((int)(txn - highest)) > 0;
        }

        public bool Contains(uint txn)
        {
            return recent.ContainsKey(txn);
        }

        public byte StatusOf(uint txn)
        {
            byte status;
            return recent.TryGetValue(txn, out status) ? status : Unknown;
        }

        public void Admit(uint txn, byte status)
        {
            if (recent.ContainsKey(txn))
            {
                recent[txn] = status;
                return;
            }
            if (IsNew(txn))
            {
                highest = txn;
                hasHighest = true;
            }
            recent[txn] = status;
            if (recent.Count > RecentCapacity)
            {
                uint oldest = txn;
                uint greatestAge = 0;
                foreach (uint key in recent.Keys)
                {
                    uint age = unchecked(highest - key);
                    if (age > greatestAge)
                    {
                        greatestAge = age;
                        oldest = key;
                    }
                }
                recent.Remove(oldest);
            }
        }

        public void Update(uint txn, byte status)
        {
            if (recent.ContainsKey(txn)) recent[txn] = status;
        }

        public void Clear()
        {
            highest = 0;
            hasHighest = false;
            recent.Clear();
        }

        public int CountWithStatus(byte status)
        {
            int count = 0;
            foreach (byte value in recent.Values)
                if (value == status) count++;
            return count;
        }
    }
}
