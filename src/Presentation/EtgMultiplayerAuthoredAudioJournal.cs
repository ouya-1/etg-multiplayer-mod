using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Main-thread handoff, not a remote ACK ledger. Reserve before calling native
    // code so nested callbacks cannot consume the outer call's position or budget.
    internal sealed class AuthoredAudioJournal<T>
    {
        public const int Capacity = 1024;
        private struct Entry
        {
            public ulong Sequence;
            public byte State; // 1 reserved, 2 complete, 3 cancelled
            public T Value;
        }
        private readonly Entry[] entries = new Entry[Capacity];
        private readonly Dictionary<ulong, int> positions = new Dictionary<ulong, int>();
        private int head, count;
        private ulong lastReserved;
        private bool invalidated;

        public int Count { get { return count; } }
        public bool NeedsBaseline { get; private set; }
        public ulong FirstMissingSequence { get; private set; }
        public bool SequenceExhausted { get; private set; }
        public long CapacityRefusals { get; private set; }

        public bool Reserve(ulong sequence)
        {
            if (invalidated) return false;
            if (sequence == 0)
            {
                SequenceExhausted = true;
                NeedsBaseline = true;
                return false;
            }
            if (sequence <= lastReserved) return false;
            lastReserved = sequence;
            if (count == Capacity)
            {
                if (!NeedsBaseline) FirstMissingSequence = sequence;
                NeedsBaseline = true;
                CapacityRefusals++;
                return false;
            }
            int index = (head + count) % Capacity;
            entries[index] = new Entry { Sequence = sequence, State = 1 };
            positions.Add(sequence, index);
            count++;
            return true;
        }

        public bool Complete(ulong sequence, T value)
        {
            int index;
            if (invalidated || !positions.TryGetValue(sequence, out index) || entries[index].State != 1)
                return false;
            entries[index].Value = value;
            entries[index].State = 2;
            return true;
        }

        public bool Cancel(ulong sequence)
        {
            int index;
            if (invalidated || !positions.TryGetValue(sequence, out index) || entries[index].State != 1)
                return false;
            entries[index].State = 3;
            TrimCancelled();
            return true;
        }

        public bool TryPeek(out ulong sequence, out T value)
        {
            sequence = 0;
            value = default(T);
            if (invalidated || count == 0 || entries[head].State != 2) return false;
            sequence = entries[head].Sequence;
            value = entries[head].Value;
            return true;
        }

        // The consumer calls this only after the immutable record has transferred
        // to every required peer outbox. Adapter acceptance is not remote delivery.
        public bool Acknowledge(ulong sequence)
        {
            if (invalidated || count == 0 || entries[head].State != 2
                || entries[head].Sequence != sequence) return false;
            RemoveHead();
            TrimCancelled();
            return true;
        }

        private void RemoveHead()
        {
            positions.Remove(entries[head].Sequence);
            entries[head] = default(Entry);
            head = (head + 1) % Capacity;
            count--;
        }

        private void TrimCancelled()
        {
            while (count > 0 && entries[head].State == 3) RemoveHead();
        }

        public void Invalidate()
        {
            invalidated = true;
            Array.Clear(entries, 0, entries.Length);
            positions.Clear();
            count = head = 0;
        }
    }
}
