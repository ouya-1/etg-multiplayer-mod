using System;
using System.Linq;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class QueryAllocationProbe
    {
        public static int Main() { return EtgMultiplayerPlugin.MeasureStockQueries(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        internal static int MeasureStockQueries()
        {
            var counter = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            Console.WriteLine("x64=" + Environment.Is64BitProcess + " CLR=" + Environment.Version);
            MeasureStockQuery(2, counter);
            MeasureStockQuery(10, counter);
            return 0;
        }

        private static void MeasureStockQuery(int payments, Func<long> counter)
        {
            const int warm = 128, block = 1024, blocks = 3;
            var c = End(false); var h = End(true);
            c.Use(); var trade = c.Paid(true); trade.kind = (byte)(payments == 2 ? 1 : 2);
            // Different ammo counts represent different real item receipts even when guns share a prefab.
            for (int i = 1; i < payments; i++) trade.payments.Add(new NpcTradePayment { id=Guid.NewGuid(), authorized=true,
                local=NpcTradeLocalPayment.Paid, stage=NpcTradePaymentStage.Paid, inventoryIndex=i == 1 ? 8 : i+8,
                equipment=c.Equipment(i % 2 == 1 ? 8 : 7, i % 2 == 1 ? 7 : 8, 74+i) });
            trade.proposedResult = c.Equipment(7, 8, 90);
            NpcTradeCodec.CommitResult(trade, 1400, trade.proposedResult, 0, 0);
            c.npcTrades.Add(trade); h.npcTrades.Add(NpcTradeCodec.Copy(trade));
            var sizes = new[] { new long[block*blocks], new long[block*blocks], new long[block*blocks] };
            for (int n = -warm; n < block*blocks; n++)
            {
                Time.unscaledTime += 2f; c.Use(); c.packets.Clear(); h.packets.Clear();
                long a = counter();
                bool queued = c.QueueNpcTradeRequest(trade, NpcTradeCommand.Query, Guid.Empty);
                c.TickNpcTradeNetwork();
                long b = counter();
                if (!queued || c.packets.Count == 0) throw new Exception("Query was not sent");
                h.Use();
                long d = counter();
                for (int i=0; i<c.packets.Count; i++) h.HandleNpcTradeRequest(c.packets[i], Handle);
                h.TickNpcTradeNetwork();
                long e = counter();
                if (h.packets.Count == 0 || h.packets[0][6] != (byte)NpcTradeCommand.Query)
                    throw new Exception("Query did not reach the host or produce a reply");
                c.Use(); int savesBefore = c.saves;
                long f = counter();
                for (int i=0; i<h.packets.Count; i++) c.HandleNpcTradeReply(h.packets[i]);
                long g = counter();
                if (c.saves != savesBefore + 1 || c.npcTrades[0].claim != NpcTradeClaim.None)
                    throw new Exception("Reply did not reconcile the unclaimed reward");
                if (n >= 0) { sizes[0][n]=b-a; sizes[1][n]=e-d; sizes[2][n]=g-f; }
            }
            // Statistics and console formatting execute AFTER all measurements, not between calls/blocks.
            string[] legs = { "client_send", "host_receive_reply", "client_receive" };
            for (int leg=0; leg<legs.Length; leg++)
            {
                long[] all = sizes[leg];
                var mode = all.GroupBy(v => v).OrderByDescending(g => g.Count()).First();
                string means = string.Join(",", Enumerable.Range(0, blocks).Select(i =>
                    all.Skip(i*block).Take(block).Average().ToString("F4", System.Globalization.CultureInfo.InvariantCulture)));
                Console.WriteLine("payments=" + payments + " " + legs[leg] + " warm=" + warm + " block=" + block
                    + " B/op=[" + means + "] mode=" + mode.Key + " other=" + (all.Length-mode.Count()) + "/" + all.Length
                    + " range=" + all.Min() + ".." + all.Max());
            }
        }
    }
}
