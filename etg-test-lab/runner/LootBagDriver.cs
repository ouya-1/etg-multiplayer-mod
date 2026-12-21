using System.Collections;
using System.Collections.Generic;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class EtgLabDriver
{
    void BagBalance(string test, string stage, PlayerController player, object state)
    {
        var ledger = (IncomeLedger)Member(state, "incomeLedger");
        EmitEvent("bag_balance", "{\"test\":" + Quote(test) + ",\"stage\":" + Quote(stage)
            + ",\"held\":" + SynBool(player.HasPassiveItem(605)) + ",\"wallet\":" + player.carriedConsumables.Currency
            + ",\"position\":" + Quote(SSPosition(player.CenterPosition)) + ",\"seq\":" + ledger.CommitSeq
            + ",\"total\":" + ledger.TotalCommitted + ",\"returned\":" + Member(state, "personalCoinsReturned")
            + ",\"applied\":" + Member(state, "personalCoinsCreditsApplied")
            + ",\"pending\":" + (((IDictionary)Member(state, "pendingPersonalCoinCredits")).Count
                + ((IDictionary)Member(state, "clientClaims")).Count + ((IDictionary)Member(state, "announcedCoins")).Count)
            + ",\"live\":" + ((IDictionary)Member(state, "worldCoins")).Count + "}");
    }

    IEnumerator ObserveLootBag(EtgMultiplayerPlugin mod, PlayerController player)
    {
        sweepDeadline = SynNow + 25;
        while (player.IsInputOverridden || player.IsFalling || player.CurrentRoom != GameManager.Instance.Dungeon.data.Entrance)
        {
            CheckSyn(SynNow < sweepDeadline, "Waiting for entrance");
            yield return null;
        }
        bool host = role == "host";
        if (host) OwnFile("bag-origin", SSPosition(player.CenterPosition));
        foreach (object tick in RegressionBarrier("bag-ready")) yield return null;
        Vector2 origin = SSParsePosition(PickupRead("bag-origin"));
        var state = StateOwner(mod, "currencyState");
        var world = (IDictionary)Member(state, "worldCoins");
        var terminals = (CoinTerminalLedger)Member(state, "coinTerminals");
        var recorded = new HashSet<uint>();
        int initial = player.carriedConsumables.Currency;
        CheckSyn(!player.HasPassiveItem(605) && world.Count == 0 && terminals.Count == 0, "Need clean wallets and room");
        try
        {
            player.carriedConsumables.Currency = host ? 100 : 80;
            foreach (string test in new[] { "host-self", "host-peer", "host-expire", "host-both", "client-both", "client-self", "client-peer" })
            {
                var observed = new Dictionary<uint, object>();
                bool hurt = test.StartsWith(role);
                bool collect = test != "host-expire" && hurt == test.EndsWith("self");
                bool held = hurt || test.EndsWith("both");
                if (held && !player.HasPassiveItem(605)) LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(605).gameObject, player);
                if (!held && player.HasPassiveItem(605)) player.DropPassiveItem(player.passiveItems.OfType<BankBagItem>().Single());
                player.stats.RecalculateStats(player, false, false);
                sweepDeadline = SynNow + 25;
                Vector2 start = hurt || collect ? origin : origin + Vector2.right * 4.5f;
                double ready = SynNow + 1.5;
                while (SynNow < ready || Vector2.Distance(player.CenterPosition, start) > .45f || !player.healthHaver.IsVulnerable)
                {
                    CheckSyn(SynNow < sweepDeadline, "Could not stage " + test + " at " + start + " from " + player.CenterPosition);
                    Move(player, start);
                    yield return null;
                }
                Release();
                BagBalance(test, "before", player, state);
                foreach (object tick in RegressionBarrier(test + "-ready")) yield return null;
                if (hurt)
                {
                    player.healthHaver.ApplyDamage(.5f, Vector2.right, "Lab loot bag", CoreDamageTypes.None, DamageCategory.Normal);
                    BagBalance(test, "hit", player, state);
                }
                float elapsed = 0;
                while (elapsed < 9f)
                {
                    CheckSyn(SynNow < sweepDeadline, "Spill timeout " + test);
                    Vector2 target = origin + Vector2.left * 3.5f;
                    float distance = float.MaxValue;
                    foreach (DictionaryEntry pair in world)
                    {
                        var coin = pair.Value;
                        if (host) observed[(uint)pair.Key] = coin;
                        var pickup = (CurrencyPickup)Member(coin, "pickup");
                        if (!collect || pickup == null || (byte)Member(coin, "phase") != CoinTerminalState.Grounded) continue;
                        Vector2 point = pickup.specRigidbody != null ? pickup.specRigidbody.UnitCenter : pickup.sprite.WorldCenter;
                        float range = Vector2.Distance(point, player.CenterPosition);
                        if (range >= distance) continue;
                        distance = range;
                        target = point;
                    }
                    if (!collect) Move(player, hurt ? target : start);
                    else if (elapsed > .6f && distance < float.MaxValue) Move(player, target);
                    else Release();
                    yield return null;
                    elapsed += BraveTime.DeltaTime;
                }
                Release();
                foreach (object tick in RegressionBarrier(test + "-settled")) yield return null;
                foreach (var pair in terminals.SnapshotRecords())
                {
                    if (!recorded.Add(pair.Key)) continue;
                    string details = "";
                    if (host)
                    {
                        var coin = observed[pair.Key];
                        details = ",\"amount\":" + Member(coin, "amount") + ",\"owner\":" + Member(coin, "personalOwnerSlot")
                            + ",\"collector\":" + (pair.Value.State == CoinTerminalState.Collected ? (byte)Member(coin, "collectorSlot") : -1);
                    }
                    EmitEvent("bag_coin", "{\"test\":" + Quote(test) + ",\"id\":" + pair.Key
                        + ",\"phase\":" + Quote(CoinTerminalState.Name(pair.Value.State)) + details + "}");
                }
                BagBalance(test, "after", player, state);
            }
            foreach (object tick in RegressionBarrier("bag-finished")) yield return null;
        }
        finally
        {
            Release();
            if (player.HasPassiveItem(605)) player.DropPassiveItem(player.passiveItems.OfType<BankBagItem>().Single());
            player.carriedConsumables.Currency = initial;
        }
    }
}
