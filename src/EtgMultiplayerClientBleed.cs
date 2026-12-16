using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ClientBleedStatusTrapAction = 0xB9;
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

        private static bool IsValidClientBleedAmount(float amount)
        {
            return amount == -1f || (amount > 0f && amount <= ClientBleedMaxAmount);
        }

        private void ObserveClientBleed(int enemyId, ushort wireGun, float amount, float now)
        {
            if (!IsValidClientBleedAmount(amount)) return;
            long key = ((long)enemyId << 32) | wireGun;
            if (amount == -1f)
            {
                if (!SendCustomEnvironmentTrapRequest(enemyId, new Vector2(amount, wireGun), ClientBleedStatusTrapAction))
                    clientBleedSentinels.Enqueue(key);
                return;
            }
            ClientBleedBatch batch;
            if (!clientBleedBatches.TryGetValue(key, out batch)) batch.due = now + ClientBleedBatchSeconds;
            batch.amount += amount;
            clientBleedBatches[key] = batch;
        }

        private void ClearClientBleed()
        {
            clientBleedBatches.Clear();
            clientBleedDue.Clear();
            clientBleedSentinels.Clear();
        }

        private void TickClientBleed(float now)
        {
            if (clientBleedBatches.Count == 0 && clientBleedSentinels.Count == 0) return;
            if (!IsClient || !sessionStarted || clientStatusEffectFloor != myFloor) ClearClientBleed();
            else FlushClientBleed(now);
        }

        private void FlushClientBleed(float now)
        {
            while (clientBleedSentinels.Count > 0)
            {
                long key = clientBleedSentinels.Peek();
                if (!SendCustomEnvironmentTrapRequest((int)(key >> 32), new Vector2(-1f, (ushort)key),
                    ClientBleedStatusTrapAction)) break;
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
                if (!SendCustomEnvironmentTrapRequest((int)(key >> 32), new Vector2(amount, (ushort)key),
                    ClientBleedStatusTrapAction)) continue;
                if (!fragment) clientBleedBatches.Remove(key);
                else
                {
                    batch.amount -= ClientBleedMaxAmount;
                    clientBleedBatches[key] = batch;
                }
            }
            clientBleedDue.Clear();
        }

        private static bool TryReadClientBleed(Vector2 position, out float amount)
        {
            amount = 0f;
            if (!IsValidClientBleedAmount(position.x) || !IsFinite(position.y)
                || position.y < 0f || position.y > NoRemoteGun || position.y != (ushort)position.y) return false;
            // Preserve the existing full charge for the native projectile sentinel.
            amount = position.x == -1f ? 1f : position.x;
            return true;
        }
    }
}
