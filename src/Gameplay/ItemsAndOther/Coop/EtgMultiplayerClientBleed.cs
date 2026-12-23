using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal interface IClientBleedSender
    {
        bool TrySendClientBleed(int enemyId, ushort wireGun, float amount);
    }

    internal sealed class ClientBleedCore
    {
        private const float ClientBleedBatchSeconds = 0.25f;
        private const float ClientBleedMaxAmount = 4f;
        private struct ClientBleedBatch
        {
            public double amount;
            public float due;
        }
        private readonly Dictionary<long, ClientBleedBatch> clientBleedBatches = new Dictionary<long, ClientBleedBatch>();
        private readonly List<long> clientBleedDue = new List<long>();
        private readonly Queue<long> clientBleedSentinels = new Queue<long>();

        internal static bool IsValidClientBleedAmount(float amount)
        {
            return amount == -1f || (amount > 0f && amount <= ClientBleedMaxAmount);
        }

        internal void Observe(IClientBleedSender sender, int enemyId, ushort wireGun, float amount, float now)
        {
            if (!IsValidClientBleedAmount(amount)) return;
            long key = ((long)enemyId << 32) | wireGun;
            if (amount == -1f)
            {
                if (!sender.TrySendClientBleed(enemyId, wireGun, amount))
                    clientBleedSentinels.Enqueue(key);
                return;
            }
            ClientBleedBatch batch;
            if (!clientBleedBatches.TryGetValue(key, out batch)) batch.due = now + ClientBleedBatchSeconds;
            batch.amount += amount;
            clientBleedBatches[key] = batch;
        }

        internal void Clear()
        {
            clientBleedBatches.Clear();
            clientBleedDue.Clear();
            clientBleedSentinels.Clear();
        }

        internal bool HasPending
        {
            get { return clientBleedBatches.Count != 0 || clientBleedSentinels.Count != 0; }
        }

        internal void Flush(IClientBleedSender sender, float now)
        {
            while (clientBleedSentinels.Count > 0)
            {
                long key = clientBleedSentinels.Peek();
                if (!sender.TrySendClientBleed((int)(key >> 32), (ushort)key, -1f)) break;
                clientBleedSentinels.Dequeue();
            }
            clientBleedDue.Clear();
            foreach (KeyValuePair<long, ClientBleedBatch> pair in clientBleedBatches)
                if (now >= pair.Value.due) clientBleedDue.Add(pair.Key);
            for (int i = 0; i < clientBleedDue.Count; i++)
            {
                long key = clientBleedDue[i];
                ClientBleedBatch batch;
                if (!clientBleedBatches.TryGetValue(key, out batch)) continue;
                bool fragment = batch.amount > ClientBleedMaxAmount;
                float amount = fragment ? ClientBleedMaxAmount : (float)batch.amount;
                if (!sender.TrySendClientBleed((int)(key >> 32), (ushort)key, amount)) continue;
                if (!fragment) clientBleedBatches.Remove(key);
                else
                {
                    batch.amount -= ClientBleedMaxAmount;
                    clientBleedBatches[key] = batch;
                }
            }
            clientBleedDue.Clear();
        }
    }
}
