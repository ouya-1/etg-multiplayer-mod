#if ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Threading;
using EtgMultiplayer;
using EtgMultiplayerMod;

internal static class SharedKeysTests
{
    private static int checks;
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();
    private const SharedKeyCategory Door = SharedKeyCategory.Door;

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static void Policy()
    {
        RunDifficultyRules[] rules = {
            RunDifficultyRules.CreateNormal(), RunDifficultyRules.CreateHard(), RunDifficultyRules.CreateHell()
        };
        int[,] first = { {100,100,100}, {100,100,100}, {100,100,100}, {133,147,160} };
        int[,] later = { {100,100,100}, {100,100,100}, {120,132,144}, {160,176,192} };
        for (int tier = 0; tier < 3; tier++)
        for (int custom = 0; custom <= 1; custom++)
        {
            RunDifficultyRules r = rules[tier];
            if (custom == 1)
            {
                r.PresetId = (byte)DifficultyPresetId.Custom;
                r.MobShotSpeedBps += 500;
                r.ShellBudgetBps = (ushort)(tier == 2 ? 10000 : 12000);
                Check(r.ClassifyPreset() == DifficultyPresetId.Custom, "custom preset");
            }
            Check(SharedKeyPolicy.IsEnabled(r) && SharedKeyPolicy.GetInitialKeys(r) == 1, "team start");
            Check(SharedKeyPolicy.GetDropRetentionPercent(r) == 100 && SharedKeyPolicy.GetCatchUpKeys(r) == 0, "sources");
            for (int n = -1; n <= 5; n++)
            {
                int row = Math.Min(4, Math.Max(1, n)) - 1;
                Check(SharedKeyPolicy.ComputeShopKeyPrice(100, n, r, true) == first[row,tier], "Castle 1");
                Check(SharedKeyPolicy.ComputeShopKeyPrice(100, n, r, false) == later[row,tier], "later / sewer");
            }
        }
        Check(SharedKeyPolicy.ComputeShopKeyPrice(50, 4, rules[0], true) == 66, "66.5 rounds down");
        Check(SharedKeyPolicy.ComputeShopKeyPrice(50, 4, rules[1], true) == 74, "73.5 rounds up");
        Check(SharedKeyPolicy.ComputeShopKeyPrice(1, 3, rules[0], false) == 1, "minimum");
        Check(SharedKeyPolicy.ComputeShopKeyPrice(0, 4, rules[2], false) == 0, "free");
        Check(SharedKeyPolicy.ComputeShopKeyPrice(-1, 4, rules[2], false) == -1, "sentinel");
        Check(SharedKeyPolicy.ComputeShopKeyPrice(int.MaxValue, 9, rules[2], false) == int.MaxValue, "no overflow");
        foreach (int id in new int[] {-1, 0, 66, 67, 68, 146, 147, 148, 392, 727})
        {
            Check(SharedKeyPolicy.IsOrdinarySharedKeyItemId(id, false) == (id == 67 || id == 147), "item id " + id);
            Check(!SharedKeyPolicy.IsOrdinarySharedKeyItemId(id, true), "rat flag " + id);
        }
    }

    private static void Credits()
    {
        SharedKeyLedger l = new SharedKeyLedger();
        l.ResetForNewRun(A);
        Check(l.SharedKeyCount == 1 && l.RunId == A, "initial");
        Check(!l.TryCreditPickup(1, 0) && !l.TryCreditPickup(1, -1), "ignore invalid credit");
        Check(l.TryCreditPickup(1, 2) && !l.TryCreditPickup(1, 2), "one pickup");
        Check(!l.TryCreditPickup(1, 1), "same wire cannot be replayed with a different key amount");
        Check(l.TryCreditShopPurchase(A, 7, 1, 0, 1) && !l.TryCreditShopPurchase(A, 7, 1, 0, 2), "one purchase");
        Check(l.TryCreditShopPurchase(B, 7, 1, 0, 1) && l.TryCreditShopPurchase(A, 8, 1, 0, 1)
            && l.TryCreditShopPurchase(A, 7, 2, 0, 1) && l.TryCreditShopPurchase(A, 7, 1, 1, 1), "shop identity");
        Check(l.TryCreditDirect(A, 1, 2, SharedKeyReason.Shrine)
            && !l.TryCreditDirect(A, 1, 3, SharedKeyReason.Sweep)
            && l.TryCreditDirect(B, 1, 1, SharedKeyReason.Sweep), "direct identity");
        Check(l.SharedKeyCount == 11 && l.Version == 8, "credit totals");
        SharedKeyTxOutcome old, now;
        Check(!l.TryReserveSpend(A, 1, 12, 1, false, Door, out old)
            && old.Phase == SharedKeyPhase.Committed, "credit replay as spend");
        Check(l.TryReserveSpend(A, 2, 12, 1, false, Door, out old)
            && !l.TryCreditDirect(A, 2, 1, SharedKeyReason.Direct), "pending blocks direct");
        SharedKeyCheckpoint c = l.ExportCheckpoint();
        l.AdvanceFloor(2);
        l.AdvanceFloor(2);
        l.AdvanceFloor(1);
        Check(l.TotalReserved == 0 && l.Version == 9 && l.SharedKeyCount == 11 && l.FloorGeneration == 2, "floor");
        Check(l.TryCreditPickup(1, 1) && l.TryCreditShopPurchase(A, 7, 1, 0, 1)
            && l.TryCreditDirect(A, 1, 1, SharedKeyReason.Direct), "new scope");
        Check(l.TryReserveSpend(A, 2, 12, 1, false, Door, out now) && now.Token != old.Token, "new token");
        Check(l.CommitReservation(A, 2, old.Token, true).Phase == SharedKeyPhase.Rejected
            && l.TotalReserved == 1, "old floor commit");
        l.ImportCheckpoint(c);
        Check(l.RunId == A && l.FloorGeneration == 1 && l.SharedKeyCount == 11 && l.Version == 8
            && l.TotalReserved == 0, "checkpoint values");
        Check(!l.TryCreditPickup(1, 1) && !l.TryCreditShopPurchase(A, 7, 1, 0, 1)
            && !l.TryCreditDirect(B, 1, 1, SharedKeyReason.Sweep), "checkpoint dedup");
        Check(l.TryReserveSpend(A, 2, 12, 1, false, Door, out now) && now.Token != old.Token, "checkpoint token");
        l.ResetForNewRun(B, int.MaxValue);
        Check(!l.TryCreditPickup(42, 1) && l.SharedKeyCount == int.MaxValue, "overflow");
        l.ResetForNewRun(B, -1);
        Check(l.SharedKeyCount == 0 && l.TotalReserved == 0 && l.TryCreditPickup(1, 1), "new run");
    }

    private static void ShopAndBottleReceipts()
    {
        SharedKeyLedger ledger = new SharedKeyLedger();
        ledger.ResetForNewRun(A, 0);
        Check(ledger.TryCreditShopPurchase(A, 19, 2, 0, 1), "granted ordinary key");
        Check(!ledger.TryCreditShopPurchase(A, 19, 2, 0, 1), "duplicate grant at same shelf");
        Check(ledger.TryCreditShopPurchase(B, 19, 2, 0, 1), "other participant's same index");
        Check(ledger.TryCreditShopPurchase(A, 19, 2, 1, 1), "restocked shelf");
        SharedKeyPacket drink = new SharedKeyPacket {
            MessageCode = SharedKeyWire.Request, RunId = A, FloorGeneration = 1,
            Phase = SharedKeyPhase.Credit, PlayerId = B, TxId = 91, TargetId = (1L << 32) | 12L,
            Reason = SharedKeyReason.Direct, Category = SharedKeyCategory.Direct, Flags = 1, Amount = 1
        };
        SharedKeyPacket decoded;
        Check(SharedKeyWire.TryDecode(SharedKeyWire.Encode(drink), out decoded) && decoded.Equals(drink),
            "bottle receipt wire roundtrip");
        Check(ledger.TryCreditDirect(decoded.PlayerId, decoded.TxId, 1, decoded.Reason)
            && !ledger.TryCreditDirect(decoded.PlayerId, decoded.TxId, 1, decoded.Reason)
            && ledger.SharedKeyCount == 4 && ledger.Version == 4, "one key per drink");
        SharedKeyLedger restored = new SharedKeyLedger();
        restored.ImportCheckpoint(ledger.ExportCheckpoint());
        Check(!restored.TryCreditDirect(B, 91, 1, SharedKeyReason.Direct)
            && !restored.TryCreditShopPurchase(A, 19, 2, 0, 1), "receipt replay after restore");
    }

#if ETGM_SHARED_KEY_SETTLEMENT_TEST
    // Include src/EtgMultiplayerSharedKeys.cs too for the Unity-free runtime decisions.
    private static void ShopReconnect()
    {
        SharedKeyPacket request = new SharedKeyPacket {
            MessageCode = SharedKeyWire.Request, RunId = A, FloorGeneration = 1, PlayerId = B,
            Reason = SharedKeyReason.ShopPurchase, Category = SharedKeyCategory.Shop,
            Phase = SharedKeyPhase.Credit, TargetId = 19, Draw = 2, StockGeneration = 3, Amount = 1, TxId = 51
        };
        SharedKeyPacket retry;
        Check(SharedKeyWire.TryDecode(SharedKeyWire.Encode(request), out retry) && retry.Equals(request), "purchase roundtrip");
        Check(!SharedKeySettlement.Expired(retry, A, 1, B, false, 45f, 5f), "credit survives reconnect");
        Check(SharedKeySettlement.Expired(retry, B, 1, B, false, 45f, 5f)
            && SharedKeySettlement.Expired(retry, A, 2, B, false, 45f, 5f)
            && SharedKeySettlement.Expired(retry, A, 1, A, false, 45f, 5f), "retry scoped to run, floor and buyer");
        SharedKeyLedger ledger = new SharedKeyLedger();
        ledger.ResetForNewRun(A, 0);
        Check(!ledger.HasShopPurchase(retry), "unverified new sale");
        Check(ledger.TryCreditShopPurchase(B, 19, 2, 3, 1), "verified sale");
        long version = ledger.Version;
        Check(ledger.HasShopPurchase(retry) && ledger.Version == version && ledger.SharedKeyCount == 1,
            "lost reply acknowledged without granting twice");
        SharedKeyLedger restored = new SharedKeyLedger();
        restored.ImportCheckpoint(ledger.ExportCheckpoint());
        Check(restored.HasShopPurchase(retry), "purchase survives checkpoint");
        SharedKeyPacket other = retry; other.PlayerId = A;
        Check(!restored.HasShopPurchase(other), "different buyer");
        other = retry; other.StockGeneration++;
        Check(!restored.HasShopPurchase(other), "different stock generation");
        other = retry; other.TargetId += 1L << 32;
        Check(!restored.HasShopPurchase(other), "no shop ID truncation");
        other = retry; other.Draw++;
        Check(!restored.HasShopPurchase(other), "different slot");
        restored.AdvanceFloor(2);
        Check(!restored.HasShopPurchase(retry), "new floor clears receipts");
        other = retry; other.Amount = 2;
        Check(!SharedKeySettlement.ShopCredit(other), "invalid credit");
        other = new SharedKeyPacket {
            MessageCode = SharedKeyWire.Request, RunId = A, FloorGeneration = 1, PlayerId = B,
            Reason = SharedKeyReason.Direct, Category = SharedKeyCategory.Direct, Phase = SharedKeyPhase.Credit,
            TargetId = SharedKeyBottleBook.Source(1, 19), Amount = 1, TxId = 52
        };
        Check(!SharedKeySettlement.Expired(other, A, 1, B, false, 45f, 5f), "pending fill survives late reply");
        Check(SharedKeySettlement.Expired(other, B, 1, B, false, 45f, 5f)
            && SharedKeySettlement.Expired(other, A, 2, B, false, 45f, 5f)
            && SharedKeySettlement.Expired(other, A, 1, A, false, 45f, 5f), "fill scoped to run, floor and holder");
        other.Flags = SharedKeyBottleBook.Drink;
        Check(SharedKeySettlement.Expired(other, A, 1, B, false, 45f, 5f), "key drink still times out");
        other = retry; other.Phase = SharedKeyPhase.Reserve; other.Category = SharedKeyCategory.Lock;
        Check(SharedKeySettlement.Expired(other, A, 1, B, false, 5f, 5f), "Flynt reservation still expires");
    }

    private static void Settlement()
    {
        Check(SharedKeySettlement.CurrentFloor(3, 3, 3, 3), "peer loaded floor");
        Check(!SharedKeySettlement.CurrentFloor(0, 3, 3, 3), "unloaded peer");
        Check(!SharedKeySettlement.CurrentFloor(2, 3, 3, 3), "stale peer");
        Check(!SharedKeySettlement.CurrentFloor(3, 3, 2, 3), "stale packet");
        Check(!SharedKeySettlement.CurrentFloor(3, 3, 3, 2), "stale ledger");
        Check(SharedKeySettlement.UseAuthority(false, true, true), "ordinary lock or shrine despite legacy flag");
        Check(!SharedKeySettlement.UseAuthority(false, true, false), "unrelated legacy target remains off");
        Check(!SharedKeySettlement.UseAuthority(false, false, true), "single player unchanged");
        Check(SharedKeySettlement.UseAuthority(true, false, false), "legacy enabled unchanged");
        Check(SharedKeySettlement.ValidShopAmounts(false, 0, 1), "ordinary credit exactly one");
        Check(!SharedKeySettlement.ValidShopAmounts(false, 0, 2)
            && !SharedKeySettlement.ValidShopAmounts(false, 1, 1), "wrong amount or mixed payment");
        for (int cost = 0; cost <= 4; cost++)
            Check(SharedKeySettlement.ValidShopAmounts(true, cost, 0) == (cost >= 1 && cost <= 3), "Flynt price " + cost);
        Check(SharedKeySettlement.SettleShop(true, true, true, false), "paid grant");
        Check(SharedKeySettlement.SettleShop(true, true, false, false), "free, stolen or ForceSteal grant");
        Check(!SharedKeySettlement.SettleShop(true, false, false, false), "failed theft or ForceOutOfStock");
        Check(!SharedKeySettlement.SettleShop(true, false, true, false), "payment is not a grant");
        Check(!SharedKeySettlement.SettleShop(true, true, false, true), "failed interaction");
        Check(!SharedKeySettlement.SettleShop(false, true, false, false), "no Flynt debit on theft");
        Check(SharedKeySettlement.SettleShop(false, false, true, false), "paid Flynt");
        Check(!SharedKeySettlement.SettleShop(false, false, true, true), "Flynt exception releases reservation");

        SharedKeyLedger ledger = new SharedKeyLedger();
        ledger.ResetForNewRun(A, 0);
        SharedKeyBottleBook book = new SharedKeyBottleBook();
        SharedKeyPacket store = new SharedKeyPacket {
            MessageCode = SharedKeyWire.Request, Phase = SharedKeyPhase.Credit, RunId = A,
            FloorGeneration = 1, PlayerId = B, TxId = 123, TargetId = SharedKeyBottleBook.Source(1, 4),
            Amount = 1, Category = SharedKeyCategory.Direct, Reason = SharedKeyReason.Direct
        };
        int retirements = 0;
        Predicate<int> retire = delegate(int id) { retirements++; return id == 4; };
        bool credited;
        Check(!book.Apply(store, ledger, id => false, out credited) && !credited, "no verified source");
        Check(book.Apply(store, ledger, retire, out credited) && !credited
            && ledger.SharedKeyCount == 0, "fill retires but does not credit");
        Check(book.Apply(store, ledger, retire, out credited) && !credited && retirements == 1, "fill retry");
        SharedKeyPacket drink = store;
        drink.Flags = SharedKeyBottleBook.Drink;
        drink.Amount = 2;
        Check(!book.Apply(drink, ledger, retire, out credited), "drink amount bound");
        drink.Amount = 1;
        drink.PlayerId = A;
        Check(!book.Apply(drink, ledger, retire, out credited), "bound holder");
        drink.PlayerId = B;
        drink.TxId++;
        Check(!book.Apply(drink, ledger, retire, out credited), "bound receipt");
        drink.TxId--;
        ledger.AdvanceFloor(2);
        Check(!book.Apply(drink, ledger, retire, out credited), "reject stale packet");
        drink.FloorGeneration = 2;
        Check(book.Apply(drink, ledger, retire, out credited) && credited, "carry to next floor and drink");
        Check(book.Apply(drink, ledger, retire, out credited) && !credited && retirements == 1
            && ledger.SharedKeyCount == 1, "retry ACK without new credit");
        book.Clear();
        Check(!book.Apply(drink, ledger, retire, out credited) && retirements == 1, "expired source cannot be reused");
    }
#endif

    private static void Spend()
    {
        SharedKeyLedger l = new SharedKeyLedger();
        l.ResetForNewRun(A);
        SharedKeyTxOutcome x, y;
        Check(!l.TryReserveSpend(A, 10, 9, -1, false, Door, out x), "negative cost");
        Check(l.TryReserveSpend(A, 1, 9, 1, false, Door, out x), "reserve");
        Check(!l.TryReserveSpend(A, 1, 8, 2, true, Door, out y) && x.Equals(y), "pending replay");
        Check(!l.TryReserveSpend(B, 1, 9, 1, true, Door, out y) && y.Reason == SharedKeyReason.TargetBusy, "busy");
        Check(!l.TryReserveSpend(B, 2, 8, 1, false, Door, out y)
            && y.Reason == SharedKeyReason.InsufficientKeys, "overspend");
        Check(l.CommitReservation(A, 1, x.Token + 1, true).Reason == SharedKeyReason.InvalidToken
            && l.TotalReserved == 1, "wrong token");
        SharedKeyTxOutcome fail = l.CommitReservation(A, 1, x.Token, false);
        Check(fail.Phase == SharedKeyPhase.Failed && l.TotalReserved == 0 && l.SharedKeyCount == 1, "abort");
        Check(l.CommitReservation(A, 1, x.Token, true).Equals(fail), "failed replay");
        Check(!l.TryReserveSpend(B, 2, 8, 1, false, Door, out x) && x.Equals(y), "rejection cached");
        Check(l.TryReserveSpend(A, 3, 9, 1, false, Door, out x), "target released");
        SharedKeyTxOutcome ok = l.CommitReservation(A, 3, x.Token, true);
        Check(ok.Phase == SharedKeyPhase.Committed && ok.Balance == 0 && ok.Version == 1, "commit");
        Check(l.TryReserveSpend(B, 3, 8, 2, true, Door, out y) && y.ReservedCost == 0, "infinite");
        Check(l.CommitReservation(B, 3, y.Token, true).Balance == 0 && l.Version == 2, "free commit");
        Check(l.CommitReservation(A, 3, x.Token, false).Equals(ok)
            && !l.TryReserveSpend(A, 3, 9, 1, false, Door, out y) && y.Equals(ok), "terminal replay");
    }

    private static void Race(bool sameTarget)
    {
        SharedKeyLedger l = new SharedKeyLedger();
        l.ResetForNewRun(A, sameTarget ? 2 : 1);
        using (ManualResetEvent start = new ManualResetEvent(false))
        {
            int wins = 0;
            long token = 0;
            Guid winner = Guid.Empty;
            Thread[] threads = new Thread[2];
            for (int i = 0; i < 2; i++)
            {
                int slot = i;
                threads[i] = new Thread(delegate() {
                    SharedKeyTxOutcome o;
                    start.WaitOne();
                    if (l.TryReserveSpend(slot == 0 ? A : B, 100, sameTarget ? 1 : 1 + slot, 1, false, Door, out o))
                    {
                        Interlocked.Increment(ref wins);
                        winner = o.PlayerId;
                        token = o.Token;
                    }
                });
                threads[i].Start();
            }
            start.Set();
            foreach (Thread thread in threads) thread.Join();
            Check(wins == 1 && l.TotalReserved == 1, "one reservation");
            for (int i = 0; i < threads.Length; i++)
            {
                threads[i] = new Thread(delegate() { l.CommitReservation(winner, 100, token, true); });
                threads[i].Start();
            }
            foreach (Thread thread in threads) thread.Join();
            Check(l.SharedKeyCount == (sameTarget ? 1 : 0) && l.TotalReserved == 0 && l.Version == 1, "one debit");
        }
    }

    private static void Waiver()
    {
        SharedKeyLedger l = new SharedKeyLedger();
        l.ResetForNewRun(A);
        int paid, waived;
        Check(!l.TryApplyOublietteDeficitWaiver(2, true, out paid, out waived), "still obtainable");
        foreach (int n in new int[] {-1,0,1,3})
            Check(!l.TryApplyOublietteDeficitWaiver(n, false, out paid, out waived)
                && paid == 0 && waived == 0 && !l.OublietteWaiverUsed, "not a deficit");
        SharedKeyTxOutcome o;
        l.TryReserveSpend(A, 1, 2, 1, false, Door, out o);
        Check(!l.TryApplyOublietteDeficitWaiver(2, false, out paid, out waived), "reserved key");
        l.CommitReservation(A, 1, o.Token, false);
        Check(l.TryApplyOublietteDeficitWaiver(2, false, out paid, out waived) && paid == 1 && waived == 1, "pay first");
        SharedKeyLedger restored = new SharedKeyLedger();
        restored.ImportCheckpoint(l.ExportCheckpoint());
        Check(restored.SharedKeyCount == 0 && restored.Version == 1 && restored.OublietteWaiverUsed
            && !restored.TryApplyOublietteDeficitWaiver(2, false, out paid, out waived), "once per run");
        l.ResetForNewRun(B, 0);
        Check(l.TryApplyOublietteDeficitWaiver(2, false, out paid, out waived)
            && paid == 0 && waived == 2 && l.SharedKeyCount == 0, "double waiver");
        l.ResetForNewRun(A, 0);
        l.AdvanceFloor(2);
        Check(!l.TryApplyOublietteDeficitWaiver(1, false, out paid, out waived), "not Castle 1");
    }

    private static void Recovery()
    {
        SharedKeyLedger l = new SharedKeyLedger();
        l.ResetForNewRun(A, 3);
        SharedKeyTxOutcome x, y, z;
        Check(l.TryReserveSpend(A, 1, 1, 2, false, SharedKeyCategory.Chest, out x), "multi-cost");
        Check(l.TryReserveSpend(B, 1, 2, 1, false, SharedKeyCategory.Lock, out y)
            && l.TotalReserved == 3 && l.SharedKeyCount == 3, "reserve to exact balance");
        Check(!l.TryReserveSpend(B, 2, 3, 1, false, Door, out z), "no keys left unreserved");
        SharedKeyTxOutcome done = l.CommitReservation(B, 1, y.Token, true);
        Check(done.Balance == 2 && l.TotalReserved == 2, "commit out of order");
        Check(l.CommitReservation(A, 1, x.Token, true).Balance == 0, "pay two");
        SharedKeyCheckpoint c = l.ExportCheckpoint();
        SharedKeyLedger copy = new SharedKeyLedger();
        copy.ImportCheckpoint(c);
        Check(copy.CommitReservation(B, 1, y.Token, true).Equals(done)
            && copy.SharedKeyCount == 0 && copy.Version == 2, "replay original result, not current balance");
        Check(copy.TryCreditPickup(100, 1) && !copy.TryReserveSpend(B, 2, 3, 1, false, Door, out x)
            && x.Equals(z), "recovered denial remains terminal after credit");
        c.SharedKeyCount = -1;
        bool rejected = false;
        try { copy.ImportCheckpoint(c); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected && copy.Version == 3 && copy.SharedKeyCount == 1, "invalid checkpoint is atomic");
        int paid, waived;
        Check(l.TryApplyOublietteDeficitWaiver(1, false, out paid, out waived)
            && paid == 0 && waived == 1, "one remaining lock");
        Check(!copy.OublietteWaiverUsed, "detached checkpoint");
    }

    private static void Wire()
    {
        // Each payload byte equals its absolute offset, except the two enum bytes.
        SharedKeyPacket p = new SharedKeyPacket {
            MessageCode = 0xA0, Phase = SharedKeyPhase.Reserve,
            RunId = new Guid("0b0a0908-0d0c-0f0e-1011-121314151617"), FloorGeneration = 0x1b1a1918,
            PlayerId = new Guid("1f1e1d1c-2120-2322-2425-262728292a2b"),
            TxId = 0x333231302f2e2d2c, TargetId = 0x3b3a393837363534, Version = 0x434241403f3e3d3c,
            Balance = 0x47464544, Category = Door, Reason = SharedKeyReason.None, Flags = 0x4b4a,
            Cost = 0x4f4e4d4c, Amount = 0x53525150, EquipmentSequence = 0x57565554,
            Token = 0x5f5e5d5c5b5a5958, Draw = 0x63626160, StockGeneration = 0x67666564
        };
        byte[] raw = SharedKeyWire.Encode(p);
        byte[] header = {69,84,71,77,160,75,1,255};
        Check(raw.Length == 104, "size");
        for (int i = 0; i < 104; i++)
            Check(raw[i] == (i < 8 ? header[i] : i == 72 ? 1 : i == 73 ? 0 : i), "offset " + i);
        SharedKeyPacket q;
        byte[] buffer = new byte[110];
        Array.Copy(raw, 0, buffer, 3, 104);
        Check(SharedKeyWire.TryDecode(buffer, 3, 104, out q) && q.Equals(p), "offset round trip");
        Check(!SharedKeyWire.TryDecode(buffer, out q) && !SharedKeyWire.TryDecode(null, out q), "length/null");
        foreach (int offset in new int[] {-1, 7, int.MaxValue})
            Check(!SharedKeyWire.TryDecode(buffer, offset, 104, out q), "bounds");
        for (int n = 0; n < 104; n++) Check(!SharedKeyWire.TryDecode(raw, 0, n, out q), "truncated");
        byte[] legacy = new byte[32];
        Array.Copy(raw, legacy, 8);
        Check(!SharedKeyWire.IsSharedKeyPacket(legacy, 0, 32), "32B door packet");
        foreach (int i in new int[] {0,1,2,3,4,5,6,7,27,51,67,71,72,73,79,83,95,103})
        {
            byte[] bad = (byte[])raw.Clone();
            bad[i] ^= 0x80;
            Check(!SharedKeyWire.TryDecode(bad, out q) && q.Equals(default(SharedKeyPacket)), "bad field " + i);
        }
        raw[4] = 0xA1;
        Check(!SharedKeyWire.TryDecode(raw, out q), "wrong channel");
        p.MessageCode = 0xA1;
        p.Phase = SharedKeyPhase.Reserved;
        p.EquipmentSequence = p.Draw = uint.MaxValue;
        p.Flags = ushort.MaxValue;
        Check(SharedKeyWire.TryDecode(SharedKeyWire.Encode(p), out q) && p.Equals(q), "state round trip");
        foreach (SharedKeyPhase phase in new SharedKeyPhase[] { SharedKeyPhase.Commit, SharedKeyPhase.Credit,
            SharedKeyPhase.Committed, SharedKeyPhase.Failed, SharedKeyPhase.Rejected })
        {
            p.Phase = phase;
            p.MessageCode = phase == SharedKeyPhase.Commit || phase == SharedKeyPhase.Credit
                ? SharedKeyWire.Request : SharedKeyWire.State;
            Check(SharedKeyWire.TryDecode(SharedKeyWire.Encode(p), out q) && p.Equals(q), "phase " + phase);
        }
        p.Phase = SharedKeyPhase.Reserved;
        p.Token = 0;
        bool rejected = false;
        try { SharedKeyWire.Encode(p); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "reserved response requires token");
        p.Phase = SharedKeyPhase.Snapshot;
        p.TxId = 0;
        p.PlayerId = Guid.Empty;
        Check(SharedKeyWire.TryDecode(SharedKeyWire.Encode(p), out q) && p.Equals(q), "snapshot");
    }

    public static int Main()
    {
        Policy();
        Credits();
        ShopAndBottleReceipts();
#if ETGM_SHARED_KEY_SETTLEMENT_TEST
        ShopReconnect();
        Settlement();
#endif
        Spend();
        Race(true);
        Race(false);
        Waiver();
        Recovery();
        Wire();
        Console.WriteLine("PASS SharedKeysTests: {0} assertions, 0 failures", checks);
        return 0;
    }
}
#endif
