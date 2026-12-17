using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcTradeJournalManager
        {
            private List<NpcTrade> trades = new List<NpcTrade>();
            private int generation;
            private NpcTradeAction resume;
            private struct Receipt { public byte[] local, wire; }
            private List<Receipt> pairs;
            private CompatPickupWireMap map;
            private int cursor;

            internal int Generation { get { return generation; } }
            internal int Count { get { return trades.Count; } }
            internal NpcTrade At(int index) { return trades[index]; }
            public List<NpcTrade>.Enumerator GetEnumerator() { return trades.GetEnumerator(); }
            internal NpcTrade Find(Guid id) { return NpcTradeCodec.Find(trades, id); }
            internal NpcTrade FindPayment(Guid id) { return NpcTradeCodec.FindPayment(trades, id); }
            internal List<NpcTrade> Snapshot() { return NpcTradeCodec.Copy(trades); }
            internal byte[] Encode(List<NpcTrade> candidate = null) { return NpcTradeCodec.Encode(candidate ?? trades); }
            internal byte[] CaptureLocal(List<NpcTrade> candidate, Guid participant)
            {
                List<NpcTrade> local = new List<NpcTrade>();
                foreach (NpcTrade trade in candidate ?? trades)
                    if (trade.participant == participant) local.Add(trade);
                return NpcTradeCodec.Encode(local);
            }

            internal void ValidateSuccessor(List<NpcTrade> candidate)
            {
                NpcTradeCodec.ValidateSuccessor(trades, candidate);
            }

            // Keep native reward identity, but never retain a caller's list container.
            internal void BeginRestore(List<NpcTrade> restored) { trades = new List<NpcTrade>(restored); }
            internal void ClearTransactions() { trades.Clear(); }
            internal void RecordChange() { generation++; }
            internal bool TryPublish(int expected, List<NpcTrade> next)
            {
                if (generation != expected) return false;
                BeginRestore(next);
                RecordChange();
                return true;
            }

            internal void ArmResume(NpcTradeAction pending) { resume = pending; }
            internal NpcTradeAction ConsumeResume(object action)
            {
                NpcTradeAction pending = resume;
                if (pending == null || !ReferenceEquals(pending.action.action, action)) return null;
                resume = null;
                return pending;
            }
            internal void CancelResume(NpcTradeAction pending)
            {
                if (ReferenceEquals(resume, pending)) resume = null;
            }
            internal void ClearResume() { resume = null; }

            internal void ClearReceipts() { pairs = null; map = null; }
            internal byte[] Lookup(CompatPickupWireMap current, byte[] bytes, bool toWire)
            {
                if (pairs == null || map != current)
                {
                    pairs = new List<Receipt>();
                    map = current;
                    cursor = 0;
                }
                foreach (Receipt pair in pairs)
                    if (NpcTradeCodec.Same(bytes, toWire ? pair.local : pair.wire))
                        return pair.local == pair.wire ? bytes : (toWire ? pair.wire : pair.local);
                return null;
            }

            internal void Remember(CompatPickupWireMap current, byte[] source, byte[] projected, bool toWire)
            {
                if (pairs == null || map != current) return;
                Receipt receipt = new Receipt { local = toWire ? source : projected, wire = toWire ? projected : source };
                if (pairs.Count < NpcTradeCodec.MaxPayments + NpcTradeCodec.MaxTrades) pairs.Add(receipt);
                else
                {
                    pairs[cursor] = receipt;
                    cursor = (cursor + 1) % pairs.Count;
                }
            }
        }
    }
}
