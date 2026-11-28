using System;
using System.Linq;

namespace EtgMultiplayer
{
    internal static class CoinZeroSlotProbe { public static int Main() { return EtgMultiplayerPlugin.CheckCoinZero(); } }
    public partial class EtgMultiplayerPlugin
    {
        internal static int CheckCoinZero()
        {
            Case("zero pickup slot: host birth", () => ZeroCoin(false));
            Case("zero pickup slot: client announce", () => ZeroCoin(true));
            Case("stock gun in zero slot: reject coin", () => ZeroCoinDenial(true));
            Case("zero scene ID: reject valid currency", () => ZeroCoinDenial(false));
            Console.WriteLine("zero-slot scenarios="+total+" failed="+failed); return failed==0 ? 0 : 1;
        }
        private static void ZeroCoin(bool announce)
        {
            var h=End(true, zeroSlot:new CurrencyPickup{currencyValue=19});
            var c=End(false, zeroSlot:new CurrencyPickup{currencyValue=77}); h.nextCoinId=1400;
            if (announce)
            {
                c.ObserveWorldCoin((CurrencyPickup)c.items[0]);
                Check(c.packets.Count==1, "local slot zero did not produce an announce");
                h.Use(); h.HandleCoinAnnounce(c.packets[0], h.peers[Handle]);
            }
            else { h.Use(); h.ObserveWorldCoin((CurrencyPickup)h.items[0]); }
            Check(h.worldCoins.ContainsKey(1400), "authority did not mint slot zero with positive scene ID");
            byte[] spawn=h.packets.Single(p=>p[4]==MsgCoinSpawn), baseline=h.BuildCoinBaseline();
            c.Use(); c.HandleCoinSpawn(spawn);
            var restored=End(false, zeroSlot:new CurrencyPickup{currencyValue=77}); restored.HandleCoinBaseline(baseline);
            foreach (var receiver in new[]{c,restored})
            {
                WorldCoin coin; Check(receiver.worldCoins.TryGetValue(1400,out coin) && coin.pickup!=null
                    && coin.pickup.PickupObjectId==0 && coin.amount==19 && coin.pickup.currencyValue==19,
                    "spawn or baseline lost slot zero or used the client's own value");
            }
            Check(restored.liveCoinsInstalled && restored.incomeBaselineInstalled, "baseline incomplete");
        }
        private static void ZeroCoinDenial(bool lamp)
        {
            var h=End(true, zeroSlot:new Gun()); var c=End(false, zeroSlot:new Gun()); h.nextCoinId=1400;
            h.Use(); h.ObserveWorldCoin((CurrencyPickup)h.items[68]);
            byte[] spawn=h.packets[0]; h.ObserveWorldCoin((CurrencyPickup)h.items[70]);
            IncomeCommit grant; h.incomeLedger.TryCommit(37,80,1,new CoinOrigin(17,0),11,out grant);
            byte[] baseline=h.BuildCoinBaseline();
            // Only replace the wrong domain, preserving a valid preceding row and wallet delta.
            if (lamp) { BitConverter.GetBytes((ushort)0).CopyTo(spawn,10); BitConverter.GetBytes((ushort)0).CopyTo(baseline,46+CoinBaselineCoinSize+4); }
            else { BitConverter.GetBytes(0u).CopyTo(spawn,6); BitConverter.GetBytes(0u).CopyTo(baseline,46+CoinBaselineCoinSize); }
            c.Use(); c.HandleCoinSpawn(h.packets[1]); var existing=c.worldCoins[1401];
            c.HandleCoinSpawn(spawn); Check(c.worldCoins.Count==1 && c.coinTerminals.Count==1, "invalid spawn created a coin");
            c.HandleCoinBaseline(baseline);
            Console.WriteLine("  baseline: coins="+c.worldCoins.Count+" previous="+(c.worldCoins.ContainsKey(1401) && c.worldCoins[1401]==existing)
                +" terminals="+c.coinTerminals.Count+" wallet="+c.game.PrimaryPlayer.carriedConsumables.Currency+" watermark="+c.LocalWallet().InMemoryAppliedCommit);
            Check(c.worldCoins.Count==1 && c.worldCoins[1401]==existing && c.coinTerminals.Count==1
                && c.game.PrimaryPlayer.carriedConsumables.Currency==20 && c.LocalWallet().InMemoryAppliedCommit==0,
                "invalid second row changed wallet, terminal ledger or visible coins");
            if (!lamp) return;
            c.packets.Clear(); c.ObserveWorldCoin((CurrencyPickup)c.items[68]); byte[] report=c.packets.Single();
            BitConverter.GetBytes((ushort)0).CopyTo(report,10); h.Use(); h.HandleCoinAnnounce(report,h.peers[Handle]);
            Check(h.worldCoins.Count==2 && h.nextCoinId==1402, "Lamp minted through announce");
        }
    }
}
