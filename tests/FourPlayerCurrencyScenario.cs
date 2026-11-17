using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// C batch four-player currency scenario (plan C-T1/C-T2/C-T3):
//   1. the host spawns a real enemy, forces its native death reward to a total
//      face value of 10 and kills it through the native damage path, so the
//      coins come from AIActor.HandleRewards -> HandleLootPinata ->
//      SpawnManager.SpawnDebris (the leak the plan found);
//   2. every process must see the same world-coin pieces (one display copy
//      per coin, not one per player);
//   3. exactly one designated collector (a client) really walks into the coins
//      - no SpawnCurrency substitution, no wallet arithmetic, no warp onto the
//      coin - and afterwards all four wallets must show exactly +10.
public sealed partial class FourPlayerScenario
{
    private const string CurrencyEnemyGuid = "01972dee89fc4404a5c408d50007dad5"; // BulletMan
    private const int CurrencyRewardTotal = 10;
    // P4-7 散弹探针的指定拾取者（跑批实测：A=slot0, B=1, C=2, D=3）。
    private const string SpreadClaimRole = "C";
    private const int SpreadClaimSlot = 2;

    // P2-6 / P0-3 定向反例（第 27 轮续⑤）：把**第一条** `MsgCoinResult`(0x4A) 丢掉一次，让收集者的认领
    // 保持 pending ⇒ 产品自己的 2.5s 重试会**重发同一个 claimId** ⇒ 主机必须从**答案记录**回放
    // （`coinClaimDuplicatesAnswered`）或给出**终态应答**（`coinClaimTerminalRejects`），且钱包只能 +1 次、
    // `coinClaimStarved` 不得增长。丢掉的是**本端收到的**那一份，不改任何产品语义。
    private bool coinResultDropArmed;
    private int coinResultDropped;

    public static bool DropFirstCoinResult(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.coinResultDropArmed || data == null || data.Length < 5) return true;
        if (data[4] != 0x4A || test.coinResultDropped >= 1) return true;
        test.coinResultDropped++;
        test.Log("TEST DROP coin result (claim answer) 1");
        return false;
    }

    private bool CoinAnswerCounterArmed()
    {
        return Argument(Environment.GetCommandLineArgs(), "-etgm-p26") == "1";
    }

    // 认领者端：等自己的 claim 表排空（收到答案即排空）并断言没有饿死。
    private IEnumerator VerifyCoinClaimAnswerPath(int mySlot)
    {
        long starvedBefore = Field<long>("coinClaimStarved");
        IDictionary claims = Map("clientClaims");
        float until = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < until && claims != null && claims.Count > 0) yield return null;
        claims = Map("clientClaims");
        int pending = claims != null ? claims.Count : -1;
        long starvedDelta = Field<long>("coinClaimStarved") - starvedBefore;
        Log("P26-ANSWER role=" + role + " slot=" + mySlot + " dropped=" + coinResultDropped
            + " pendingClaims=" + pending + " starvedDelta=" + starvedDelta
            + " wallet=" + GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency);
        Check(coinResultDropped >= 1,
            "the fixture dropped one coin-result packet on this end, so the claim had to be re-sent (dropped="
            + coinResultDropped + ")");
        CheckProduct(pending == 0,
            "the re-sent claim was answered and its latch cleared (clientClaims=" + pending + ")");
        CheckProduct(starvedDelta == 0,
            "the re-sent claim never starved (coinClaimStarved delta=" + starvedDelta + ")");
        yield break;
    }

    private IEnumerator RunCurrencyScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");

        int mySlot = Field<byte>("mySlot");
        int walletBefore = player.carriedConsumables.Currency;
        long observedBefore = Field<long>("coinSpawnsObserved");
        long rejectsBefore = Field<long>("coinCollectRejects");

        // Barriers via marker files (the established fixture pattern): nobody
        // collects before every process has observed the full drop, so the
        // observation assertions cannot race the collection.
        string seenFile = Path.Combine(root, "currency-seen-" + role + ".ok");
        string collectedFile = Path.Combine(root, "currency-collected.ok");
        if (File.Exists(seenFile)) File.Delete(seenFile);
        if (role == "B" && File.Exists(collectedFile)) File.Delete(collectedFile);

        Vector2 deathPosition = Vector2.zero;
        if (role == "A")
        {
            // A real enemy at a real cell ~6 units away, with its native death
            // reward pinned so the drop is deterministic in value (not a mock:
            // the vanilla splitting and multipliers still run).
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(CurrencyEnemyGuid);
            Check(prefab != null, "the currency fixture resolves a real enemy prefab");
            RoomHandler room = player.CurrentRoom;
            IntVector2? cell = room != null
                ? room.GetNearestAvailableCell(player.CenterPosition + new Vector2(6f, 0f),
                    IntVector2.One, CellTypes.FLOOR)
                : (IntVector2?)null;
            Check(cell.HasValue, "the currency fixture finds a spawn cell in the current room");
            if (prefab == null || !cell.HasValue) yield break;
            AIActor actor = AIActor.Spawn(prefab, cell.Value, room, false,
                AIActor.AwakenAnimationType.Default, false);
            Check(actor != null, "the currency fixture spawns a real enemy on the host");
            if (actor == null) yield break;
            if (actor.healthHaver != null)
            {
                actor.healthHaver.SetHealthMaximum(60f);
                actor.healthHaver.ForceSetCurrentHealth(60f);
            }
            actor.CanDropCurrency = true;
            actor.AssignedCurrencyToDrop = CurrencyRewardTotal;
            deathPosition = actor.transform.position;
            File.WriteAllText(Path.Combine(root, "currency-death.tsv"),
                deathPosition.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + deathPosition.y.ToString("R", CultureInfo.InvariantCulture));
            yield return YieldUnscaled(1f);
            // Native kill path: rewards run inside AIActor death handling.
            actor.healthHaver.ApplyDamage(9999f, Vector2.zero, "currency-fixture",
                CoreDamageTypes.None, DamageCategory.Normal, true);
            Log("CURRENCY-DEATH at " + deathPosition);
        }

        yield return WaitFor("the death plan exists", delegate
        { return File.Exists(Path.Combine(root, "currency-death.tsv")); }, 20f);
        if (failed) yield break;
        string[] deathFields = File.ReadAllText(Path.Combine(root, "currency-death.tsv")).Split('\t');
        deathPosition = new Vector2(float.Parse(deathFields[0], CultureInfo.InvariantCulture),
            float.Parse(deathFields[1], CultureInfo.InvariantCulture));

        // Every process sees the same world-coin pieces summing to 10: one
        // display copy per coin on every process (no per-player copies).
        int[] pieceCounts = new int[4];
        yield return WaitFor("the world coins appear on this process", delegate
        {
            int pieces, total;
            if (!SumWorldCoinsNear(deathPosition, 7f, out pieces, out total)) return false;
            pieceCounts[mySlot] = pieces;
            return total == CurrencyRewardTotal;
        }, 25f);
        if (!failed)
        {
            int pieces, total;
            SumWorldCoinsNear(deathPosition, 7f, out pieces, out total);
            Check(total == CurrencyRewardTotal,
                "the observed coins total exactly " + CurrencyRewardTotal + " (sum=" + total + ")");
            if (role == "A")
            {
                // coinSpawnsObserved counts the host's native captures; a
                // client only receives replicas, so it must stay flat there.
                Check(Field<long>("coinSpawnsObserved") > observedBefore,
                    "the death-reward observation channel saw the drop (delta="
                        + (Field<long>("coinSpawnsObserved") - observedBefore) + ")");
            }
            Log("CURRENCY-PIECES role=" + role + " pieces=" + pieces + " sum=" + total);
            File.WriteAllText(seenFile, "seen");
        }
        if (failed) yield break;

        // One collector (B, a client) walks into the coins only after every
        // process has observed the drop.  Everyone else holds still, so the
        // income can only come from B's real pickup.
        if (role == "B")
        {
            yield return WaitFor("all four processes observed the world coins", delegate
            {
                foreach (string r in new string[] { "A", "B", "C", "D" })
                    if (!File.Exists(Path.Combine(root, "currency-seen-" + r + ".ok"))) return false;
                return true;
            }, 25f);
            if (failed) yield break;
            Vector2 approach = deathPosition + new Vector2(0f, 4.6f);
            player.WarpToPoint(approach, false, true);
            yield return YieldUnscaled(0.6f);
            for (int leg = 0; leg < 8; leg++)
            {
                Vector2 target;
                if (!NearestWorldCoin(deathPosition, 8f, out target)) break;
                player.ForceMoveToPoint(target, 0f, 0.9f);
                yield return YieldUnscaled(1f);
            }
            // The grants need one flight + delivery round before every wallet
            // is final; wait until every piece is consumed.
            yield return WaitFor("the collector consumes every coin", delegate
            {
                int pieces, total;
                return !SumWorldCoinsNear(deathPosition, 8f, out pieces, out total) || total == 0;
            }, 15f);
            File.WriteAllText(collectedFile, "collected");
        }
        else
        {
            // A/C/D wait for the single real collection before asserting their
            // own wallets (the income arrives only after B's pickup).
            yield return WaitFor("the designated collector finished the pickup", delegate
            {
                return File.Exists(collectedFile);
            }, 45f);
            if (failed) yield break;
        }
        yield return YieldUnscaled(2f);

        int walletAfter = GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency;
        Check(walletAfter - walletBefore == CurrencyRewardTotal,
            "the " + role + " wallet gained exactly +" + CurrencyRewardTotal
                + " from one real collection (delta=" + (walletAfter - walletBefore) + ")");
        int survivors, survivorSum;
        SumWorldCoinsNear(deathPosition, 8f, out survivors, out survivorSum);
        Check(survivorSum == 0, "no coin piece survives on the " + role + " process");
        Check(Field<long>("coinCollectRejects") == rejectsBefore,
            "no claim was rejected on the way (rejects=" + (Field<long>("coinCollectRejects") - rejectsBefore) + ")");
        // The commit ledger is the host's authority; every process also carries a
        // wallet whose applied watermark must match what it was credited.  Both
        // are read as the real objects, not as counters invented for the test.
        WalletApplication wallet = LocalWalletForFixture();
        Check(wallet != null && wallet.InMemoryAppliedEarned >= CurrencyRewardTotal,
            "the " + role + " income wallet applied the team commits (applied="
                + (wallet != null ? wallet.InMemoryAppliedEarned : -1L)
                + " durable=" + (wallet != null ? wallet.DurableAppliedEarned : -1L) + ")");
        if (role == "A")
        {
            long cumulative = NestedField<long>("incomeLedger", "TotalCommitted");
            Check(cumulative >= CurrencyRewardTotal,
                "the host income ledger holds the team income (cumulative=" + cumulative + ")");
        }
        Log("CURRENCY-RESULT role=" + role + " slot=" + mySlot + " delta="
            + (walletAfter - walletBefore) + " wallet=" + walletAfter);
        yield return RunAnnouncePermutation(deathPosition);
        if (failed) yield break;
        yield return RunSpreadAmmoProbe(mySlot);
        if (failed) yield break;
        yield return RunCurseRecalcProbe(mySlot);
        if (failed) yield break;

        // Machine-readable per-role summary for the runner (per-role file in
        // this role's result directory: four processes writing one shared
        // path raced on Windows).
        File.WriteAllText(Path.Combine(directory, "currency-" + role + ".tsv"), string.Join(Environment.NewLine, new string[]
        {
            "slot\twalletDelta\tcoinRejects\tobservedDelta",
            mySlot + "\t" + (walletAfter - walletBefore) + "\t"
                + (Field<long>("coinCollectRejects") - rejectsBefore) + "\t"
                + (Field<long>("coinSpawnsObserved") - observedBefore)
        }) + Environment.NewLine);
    }

    // R3-C08 (plan 6.4 rules 5/6, R3-C08 permutation): a coin this *client*
    // observed locally must reach the host through the announce path - builder,
    // validator, world whitelist, dispatch, source permission and cleanup in the
    // same batch - and the host must mint it for its own value of that pickup,
    // never for the value the client reported.  Role B really walks into the
    // resulting replica and the wallets are read natively.
    //
    // Two rounds, because the capture layer differs per native entry:
    //   spawn-item-wrong-value: LootEngine.SpawnItem, the generic loot entry.
    //     Its coins raised neither spawn depth, so before the C08 fix a client
    //     coin took the equipment escrow path, was destroyed on the ground and
    //     never announced - the run of 20260914-0137xx times out exactly there.
    //     The client's prefab copy is set to hostValue+1 before the spawn, so the
    //     announce reports a value the host must refuse to trust.
    //   spawn-currency-native-value: LootEngine.SpawnCurrency, the entry the
    //     enemy drop and death reward use.  The reported value is the native one,
    //     so this round must record no mismatch.
    private IEnumerator RunAnnouncePermutation(Vector2 deathPosition)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null) { Check(false, "the announce permutation needs a native player"); yield break; }

        PickupObject template = null;
        foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
        {
            CurrencyPickup coin = candidate as CurrencyPickup;
            if (coin != null && !coin.IsMetaCurrency) { template = candidate; break; }
        }
        Check(template != null, "the announce fixture resolves a real team coin template");
        if (template == null) yield break;
        CurrencyPickup templateCoin = (CurrencyPickup)template;
        int hostValue = Mathf.Clamp(templateCoin.currencyValue, 0, 10000);

        // The main phase asserts that no coin piece survives within 8 units of the
        // death position, and the announce coin is spawned 3.4 units from it, so
        // the announce phase may only start after every role has finished its own
        // main-phase checks: run 20260914-0235xx failed on D because C was already
        // spawning the announce coin inside D's survivor radius.
        uint sessionEpoch = Field<uint>("sessionEpoch");
        WriteOnce(Path.Combine(root, "currency-main-done-" + role + "-" + sessionEpoch + ".ok"), role);
        yield return WaitFor("all roles finished the main currency phase", delegate
        {
            for (int i = 0; i < activeRoleCount; i++)
                if (!File.Exists(Path.Combine(root, "currency-main-done-" + Roles[i] + "-" + sessionEpoch + ".ok")))
                    return false;
            return true;
        }, 60f);
        if (failed) yield break;

        string[] entries = new string[] { "spawn-item-wrong-value", "spawn-currency-native-value" };
        List<string> rows = new List<string>();
        rows.Add("slot	entry	hostValue	reportedValue	walletDelta	mismatches	announceRejects");
        for (int round = 0; round < entries.Length; round++)
        {
            uint epoch = Field<uint>("sessionEpoch");
            if (round > 0)
            {
                // Rounds must not overlap.  Without this barrier the next round's
                // coin is spawned as soon as the spawner is done, and its team
                // income lands in every wallet while the collector is still
                // measuring the previous round: run 20260914-0210xx read delta=2
                // on B because both rounds' income had already arrived.
                string settled = Path.Combine(root,
                    "announce-done-" + entries[round - 1] + "-" + epoch + ".ok");
                yield return WaitFor("the " + entries[round - 1] + " round settled", delegate
                {
                    return File.Exists(settled);
                }, 60f);
                if (failed) yield break;
            }

            string entry = entries[round];
            bool wrongValue = round == 0;
            // Both rounds use the same spot: it is where the main phase's native
            // death rewards landed and the collector reached them, so the walk is
            // known to be possible there.  The rounds never overlap (each coin is
            // consumed and settled before the next round starts), so the sums stay
            // unambiguous.  An earlier version offset round 2 by another 6.8
            // units and the coin landed out of reach: the product rejected the
            // claim at distance 7.3, which is the trade rule working, not a bug.
            Vector2 at = deathPosition + new Vector2(0f, -3.4f);
            int reported = wrongValue && hostValue < 10000 ? hostValue + 1 : hostValue;
            int walletBefore = player.carriedConsumables.Currency;
            long rejectsBefore = Field<long>("coinCollectRejects");
            long mismatchesBefore = Field<long>("coinAnnounceValueMismatches");
            long announceRejectsBefore = Field<long>("coinAnnounceRejects");

            // Names carry the session epoch: the game root keeps stage files from
            // earlier attempts and WriteOnce refuses to overwrite, so a fixed
            // name would collide on the next run.
            string plan = Path.Combine(root, "announce-plan-" + entry + "-" + epoch + ".tsv");
            if (role == "C")
            {
                if (wrongValue)
                {
                    // The prefab is the only place the value can be set before the
                    // spawn hook reads it; the change and its restore stay inside
                    // this client process, so the host still values this pickup
                    // with its own number.
                    templateCoin.currencyValue = reported;
                    DebrisObject debris = LootEngine.SpawnItem(template.gameObject, at, Vector2.zero, 0f,
                        invalidUntilGrounded: false, doDefaultItemPoof: false, disableHeightBoost: true);
                    templateCoin.currencyValue = hostValue;
                    Check(debris != null, "the announce fixture spawns a real coin through the generic item entry");
                }
                else
                {
                    LootEngine.SpawnCurrency(at, hostValue, false);
                }
                WriteOnce(plan, epoch + "	" + hostValue + "	" + reported);
                Log("ANNOUNCE-PLAN entry=" + entry + " hostValue=" + hostValue + " reported=" + reported);
            }
            // The game root keeps stage files from earlier attempts, so the plan
            // is only accepted once it carries this run's epoch.
            yield return WaitFor("the announce plan exists (" + entry + ")", delegate
            {
                return File.Exists(plan);
            }, 20f);
            if (failed) yield break;
            string[] fields = File.ReadAllText(plan).Split('	');
            hostValue = int.Parse(fields[1], CultureInfo.InvariantCulture);
            reported = int.Parse(fields[2], CultureInfo.InvariantCulture);

            // Every process must show exactly one world coin there, carrying the
            // host's value: the announce was minted once, the reported value did
            // not leak into the replica, and a client coin captured by the
            // generic entry was not destroyed by the escrow path.
            int pieces = 0, total = 0;
            yield return WaitFor("the announced coin becomes one host-valued replica (" + entry + ")", delegate
            {
                SumWorldCoinsNear(at, 4.5f, out pieces, out total);
                return total == hostValue;
            }, 25f);
            if (failed) yield break;
            Check(total == hostValue, "the " + entry + " replica carries the host value " + hostValue
                + ", not the reported " + reported + " (sum=" + total + ")");
            Check(Field<long>("coinAnnounceRejects") == announceRejectsBefore,
                "the host did not reject the " + entry + " announce (rejects="
                    + (Field<long>("coinAnnounceRejects") - announceRejectsBefore) + ")");
            if (role == "C")
            {
                // The adopt and the spawn broadcast travel as two datagrams, so
                // the local coin can still be held for a moment after the replica
                // is already visible; the assertion is about the final state.
                yield return WaitFor("the " + entry + " announce is resolved, not left held", delegate
                {
                    return Map("announcedCoins").Count == 0;
                }, 10f);
                if (failed) yield break;
            }
            if (role == "A")
            {
                // The mismatch counter lives on the host: it is the host that
                // decides a reported value is wrong and substitutes its own.
                // The announce and the replica broadcast travel as separate
                // datagrams, so this end can see the replica before the announce
                // it came from has been counted - wait for the final state under
                // a bound instead of reading the counter exactly once (the same
                // shape the client-side checks above already use; a single read
                // here is what made this check flaky).
                if (wrongValue)
                    yield return WaitFor("the host counts the wrong reported value as a mismatch", delegate
                    {
                        return Field<long>("coinAnnounceValueMismatches") - mismatchesBefore > 0;
                    }, 15f);
                long mismatches = Field<long>("coinAnnounceValueMismatches") - mismatchesBefore;
                if (wrongValue)
                    Check(mismatches > 0, "the host recorded the client's value as a mismatch and used its own");
                else
                    Check(mismatches == 0, "the native-entry announce reported the native value (mismatches="
                        + mismatches + ")");
            }

            if (role == "A" && CoinAnswerCounterArmed() && round == 0)
            {
                // 主机侧：重发的同 claimId 必须被**答案记录回放**（`coinClaimDuplicatesAnswered`）或
                // **终态应答**（`coinClaimTerminalRejects`）接住 —— 两者都是 P2-6 修复后的"必有应答"路径。
                yield return WaitFor("the host answers the re-sent claim", delegate
                {
                    return Field<long>("coinClaimDuplicatesAnswered") + Field<long>("coinClaimTerminalRejects") > 0;
                }, 15f);
                long dup = Field<long>("coinClaimDuplicatesAnswered");
                long terminal = Field<long>("coinClaimTerminalRejects");
                Log("P26-ANSWER host role=A dup=" + dup + " terminal=" + terminal);
                CheckProduct(dup + terminal >= 1,
                    "the host answered the re-sent claim from the record or terminally (dup=" + dup
                        + " terminal=" + terminal + ")");
            }
            if (role == "B")
            {
                // P2-6 定向反例：第 0 轮把本端收到的第一条币结果丢掉 ⇒ 认领保持 pending ⇒ 产品自己的
                // 0.35s 重试**重发同一个 claimId**（`src/EtgMultiplayerCurrency.cs:2166-2200`）。
                if (CoinAnswerCounterArmed() && round == 0) coinResultDropArmed = true;
                player.WarpToPoint(at + new Vector2(0f, 4.2f), false, true);
                yield return YieldUnscaled(0.6f);
                for (int leg = 0; leg < 10; leg++)
                {
                    Vector2 target;
                    if (!NearestWorldCoin(at, 6f, out target)) break;
                    player.ForceMoveToPoint(target, 0f, 0.9f);
                    yield return YieldUnscaled(1f);
                }
                yield return WaitFor("the collector consumes the announced coin (" + entry + ")", delegate
                {
                    int live, liveTotal;
                    return !SumWorldCoinsNear(at, 6f, out live, out liveTotal) || liveTotal == 0;
                }, 15f);
                if (CoinAnswerCounterArmed() && round == 0)
                {
                    coinResultDropArmed = false;
                    yield return VerifyCoinClaimAnswerPath(Field<byte>("mySlot"));
                }
            }
            yield return YieldUnscaled(2f);
            int walletAfter = GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency;
            Check(walletAfter - walletBefore == hostValue,
                "the " + role + " wallet gained exactly the host value +" + hostValue + " from the " + entry
                    + " coin (delta=" + (walletAfter - walletBefore) + ")");
            Check(Field<long>("coinCollectRejects") == rejectsBefore,
                "no legitimate pickup was rejected in the " + entry + " round");
            rows.Add(Field<byte>("mySlot") + "	" + entry + "	" + hostValue + "	" + reported + "	"
                + (walletAfter - walletBefore) + "	" + (Field<long>("coinAnnounceValueMismatches") - mismatchesBefore)
                + "	" + (Field<long>("coinAnnounceRejects") - announceRejectsBefore));
            Log("ANNOUNCE-RESULT role=" + role + " entry=" + entry + " hostValue=" + hostValue
                + " reported=" + reported + " delta=" + (walletAfter - walletBefore));
            // The collector owns the round boundary: the next round may only
            // start once this one is settled and measured here.
            if (role == "B")
                WriteOnce(Path.Combine(root, "announce-done-" + entry + "-" + epoch + ".ok"),
                    "slot=" + Field<byte>("mySlot") + " delta=" + (walletAfter - walletBefore));
            if (failed) yield break;
        }
        File.WriteAllText(Path.Combine(directory, "currency-announce-" + role + ".tsv"),
            string.Join(Environment.NewLine, rows.ToArray()) + Environment.NewLine);
    }

    private bool SumWorldCoinsNear(Vector2 center, float radius, out int pieces, out int total)
    {
        pieces = 0;
        total = 0;
        float radiusSq = radius * radius;
        foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
        {
            if (coin == null || coin.IsMetaCurrency) continue;
            if (((Vector2)coin.transform.position - center).sqrMagnitude > radiusSq) continue;
            pieces++;
            total += coin.currencyValue;
        }
        return total > 0;
    }

    private bool NearestWorldCoin(Vector2 center, float radius, out Vector2 position)
    {
        position = Vector2.zero;
        float best = radius * radius;
        bool found = false;
        foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
        {
            if (coin == null || coin.IsMetaCurrency) continue;
            float distance = ((Vector2)coin.transform.position - center).sqrMagnitude;
            if (distance <= best)
            {
                best = distance;
                position = coin.transform.position;
                found = true;
            }
        }
        return found;
    }

        // P4-7（D21）散弹探针：一次真实的世界消耗品仲裁（kind 4 / SPREAD_AMMO），验证
    //   (1) 非获胜者的**每一把枪**都按 `FloorToInt(AdjustedMaxAmmo * 0.2)` 补弹（原版只补"另一名玩家"）；
    //   (2) 获胜者**不**吃队友加成（否则与原生 +50%/+20% 叠加）；
    //   (3) 四人抢同一次广播时加成**只施加一次**（计数 = 1，不是 4）。
    // 这一支走的是既有权威通道：host 登记（`RegisterOwnedHostPickup`）-> 广播 spawn -> 拾取者的碰撞
    // 变成 claim -> host `CommitHostPickup` 广播 `MsgPickupRemove` -> 各端本地施加。
    private IEnumerator RunSpreadAmmoProbe(int mySlot)
    {
        PlayerController local = GameManager.Instance.PrimaryPlayer;
        if (local == null || local.inventory == null) { Check(false, "the spread probe needs a native player"); yield break; }
        // claim gate 的前提：`CanCollectWorldConsumable` 要求**当前枪**能装弹（非无限、未满）。
        // 跑批实测起始枪是无限弹药枪（`ammo=2^30-1 / max=2^31-1 / infinite=True`），
        // 因此先本地换到一把可装弹的枪（数据库模板；与 pickups 场景同一手法，走的是原生 Pickup）。
        bool hasFinite = false;
        List<Gun> guns = local.inventory.AllGuns;
        for (int i = 0; i < guns.Count; i++)
            if (guns[i] != null && !guns[i].InfiniteAmmo && guns[i].AdjustedMaxAmmo > 0) hasFinite = true;
        if (!hasFinite)
        {
            Gun template = FindDroppableGunTemplate();
            Check(template != null, "the spread probe resolves a droppable gun template");
            if (template == null) yield break;
            Gun fresh = UnityEngine.Object.Instantiate(template.gameObject).GetComponent<Gun>();
            Check(fresh != null, "the spread probe instantiates a finite gun");
            if (fresh == null) yield break;
            fresh.Pickup(local);   // 本地拾取（未登记 -> 前缀放行给原生），并成为当前枪
            guns = local.inventory.AllGuns;
        }
        Gun current = local.CurrentGun;
        if (current != null && current.InfiniteAmmo)
        {
            for (int i = 0; i < guns.Count; i++)
                if (guns[i] != null && guns[i] != current && !guns[i].InfiniteAmmo && guns[i].AdjustedMaxAmmo > 0)
                {
                    local.inventory.ChangeGun(i);
                    break;
                }
        }
        current = local.CurrentGun;
        Check(current != null && current.CanGainAmmo && !current.InfiniteAmmo,
            "the " + role + " probe holds a gun that can gain ammo for the claim gate");
        if (current == null || !current.CanGainAmmo || current.InfiniteAmmo) yield break;
        // 每把枪打到半仓：满仓时 `GainAmmo` 被上限夹住，补弹量恒 0，探测不到任何东西。
        for (int i = 0; i < guns.Count; i++)
        {
            Gun gun = guns[i];
            if (gun == null || gun.AdjustedMaxAmmo <= 0 || gun.InfiniteAmmo) continue;
            gun.ammo = Mathf.Max(1, gun.AdjustedMaxAmmo / 2);
        }
        int[] before = new int[guns.Count];
        int[] maxima = new int[guns.Count];
        for (int i = 0; i < guns.Count; i++)
        {
            before[i] = guns[i] != null ? guns[i].ammo : 0;
            maxima[i] = guns[i] != null ? guns[i].AdjustedMaxAmmo : 0;
        }
        Mark("spread-ready");
        yield return WaitFor("every process prepared its clips for the spread probe",
            delegate { return AllMarked("spread-ready"); }, 60f);
        if (failed) yield break;

        long appliesBefore = Field<long>("spreadAmmoTeammateApplies");
        Vector2 spot = Vector2.zero;
        int pickupId = -1;
        // 目标 id（以及放置点）必须广播给所有进程：只有 host 知道它挑中的模板 id，
        // 而注册表查找要用它当键（上一轮"非 A 角色拿到 -1"就是这么失败的）。
        string targetFile = Path.Combine(root, "spread-ammo-target.tsv");
        if (role == "A")
        {
            if (File.Exists(targetFile)) File.Delete(targetFile);
            AmmoPickup template = FindSpreadAmmoTemplate();
            Check(template != null, "the spread fixture resolves a real AmmoPickup template");
            if (template == null) yield break;
            pickupId = template.PickupObjectId;
            AmmoPickup ground = UnityEngine.Object.Instantiate(template.gameObject).GetComponent<AmmoPickup>();
            Check(ground != null, "the spread fixture instantiates a native AmmoPickup");
            if (ground == null) yield break;
            ground.mode = AmmoPickup.AmmoPickupMode.SPREAD_AMMO;
            // 放在**指定拾取者上报的位置**上：`ClaimIsInReach` 用的是同一份 `remotePlayers[slot].netPos`，
            // 这样"能不能收下"只取决于仲裁，不再取决于能不能把玩家 warp 到位（上一轮 C 的 warp 没落点）。
            Vector2 collector = Vector2.zero;
            bool hasCollector = false;
            IDictionary remotes = Map("remotePlayers");
            object collectorPeer = remotes.Contains(SpreadClaimSlot) ? remotes[SpreadClaimSlot] : null;
            if (collectorPeer != null && Value<bool>(collectorPeer, "hasPos"))
            {
                collector = (Vector2)Value<Vector3>(collectorPeer, "netPos");  // Peer.netPos 是 Vector3
                hasCollector = true;
            }
            Check(hasCollector, "the host knows where the designated spread collector stands");
            if (!hasCollector) yield break;
            spot = collector;
            ground.transform.position = spot;
            MethodInfo register = typeof(EtgMultiplayerPlugin).GetMethod("RegisterOwnedHostPickup", Hidden);
            Check(register != null, "the spread fixture can reach the host pickup registrar");
            if (register == null) yield break;
            register.Invoke(mod, new object[] { pickupId, ground, Guid.Empty, null });
            File.WriteAllText(targetFile + ".tmp", "pickupId\tx\ty\n"
                + pickupId.ToString(CultureInfo.InvariantCulture) + "\t"
                + spot.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + spot.y.ToString("R", CultureInfo.InvariantCulture) + "\n");
            File.Move(targetFile + ".tmp", targetFile);
            Log("SPREAD-FIXTURE id=" + pickupId + " at " + spot);
        }
        yield return WaitFor("the spread fixture target is published", delegate { return File.Exists(targetFile); }, 30f);
        if (failed) yield break;
        string[] rows = File.ReadAllLines(targetFile);
        pickupId = int.Parse(rows[1].Split('\t')[0], CultureInfo.InvariantCulture);
        spot = new Vector2(float.Parse(rows[1].Split('\t')[1], CultureInfo.InvariantCulture),
            float.Parse(rows[1].Split('\t')[2], CultureInfo.InvariantCulture));
        // 位置广播每 0.75s 一轮；等两轮，保证客户端那份复制体也落在同一个点上。
        yield return YieldUnscaled(2f);

        if (role == SpreadClaimRole)
        {
            PickupObject shared = SharedAmmoById(pickupId);
            Check(shared != null, "the designated collector resolves the shared spread ammo (registry id=" + pickupId + ")");
            if (shared == null) yield break;
            // 重试若干次：单次 claim 可能因位置包稍旧被判"距离不符"而丢弃，而仲裁对重复 claim 是幂等的
            // （`pickupOutcomes` 去重 + `entry.claimed`）——重试不会叠加，正是"四人抢同一份"的语义。
            for (int attempt = 0; attempt < 6 && SharedAmmoById(pickupId) != null; attempt++)
            {
                shared.Pickup(local);   // 前缀把它变成网络 claim
                object claimEntry = RegistryEntryById(pickupId);
                Log("SPREAD-CLAIM role=" + role + " attempt=" + attempt + " pendingClaim="
                    + (claimEntry != null && Value<bool>(claimEntry, "pendingClaim"))
                    + " claimed=" + (claimEntry != null && Value<bool>(claimEntry, "claimed"))
                    + " outcomes=" + Map("pickupOutcomes").Count);
                yield return YieldUnscaled(1f);
            }
        }
        yield return WaitFor("the spread ammo left every ground", delegate
        {
            return SharedAmmoById(pickupId) == null || Map("pickupOutcomes").Contains(pickupId);
        }, 40f);
        if (failed) yield break;
        yield return YieldUnscaled(1.5f);

        long applies = Field<long>("spreadAmmoTeammateApplies") - appliesBefore;
        bool winner = role == SpreadClaimRole;
        int mismatches = 0;
        string detail = "";
        for (int i = 0; i < guns.Count; i++)
        {
            Gun gun = guns[i];
            if (gun == null || gun.InfiniteAmmo) continue;
            int expected = winner ? gun.ammo : Mathf.Min(maxima[i], before[i] + Mathf.FloorToInt(maxima[i] * 0.2f));
            if (gun.ammo != expected)
            {
                mismatches++;
                detail += " [" + i + " " + before[i] + "->" + gun.ammo + " want " + expected + "/max" + maxima[i] + "]";
            }
        }
        Check(applies == (winner ? 0 : 1),
            "the " + role + " spread teammate bonus applied " + applies + " time(s)"
                + (winner ? " (it won the pickup)" : " (it did not win)"));
        Check(mismatches == 0, "the " + role + " ammo deltas match the native formula" + detail);
        Log("SPREAD-RESULT role=" + role + " slot=" + mySlot + " winner=" + winner
            + " applies=" + applies + " mismatches=" + mismatches + " gunId=" + pickupId);
    }


    // P5-4（依赖 `D19` 的 Curse 通路）：把"属性重算"当成**离散事件**验证一次。
    //   (1) 本机：`PlayerStats.RecalculateStats` 被观测到，并把生命/Curse 上报**提前**（`statRecalcPushes` +1）；
    //   (2) 跨进程：新 Curse 立刻经 `MsgVitalsReport` 的既有空洞字节送到主机（`curseBySlot[slot] == 5`），
    //       主机的 `D34` 均值随之变成 round(5/4)=1。
    // 这条同时补上 P5-1 遗留 #1（"非零 Curse 只证明了承载、未验证数值语义"）。
    private IEnumerator RunCurseRecalcProbe(int mySlot)
    {
        PlayerController local = GameManager.Instance.PrimaryPlayer;
        string doneFile = Path.Combine(root, "curse-recalc-" + role + ".ok");
        long pushesBefore = Field<long>("statRecalcPushes");
        long observedBefore = Field<long>("statRecalcObserved");
        if (role == SpreadClaimRole)
        {
            local.ownerlessStatModifiers.Add(new StatModifier {
                statToBoost = PlayerStats.StatType.Curse, modifyType = StatModifier.ModifyMethod.ADDITIVE, amount = 5f });
            local.stats.RecalculateStats(local, false, false);
        }
        yield return YieldUnscaled(0.5f);
        long pushes = Field<long>("statRecalcPushes") - pushesBefore;
        long observed = Field<long>("statRecalcObserved") - observedBefore;
        if (role == SpreadClaimRole)
        {
            Check(observed >= 1, "the recalculation hook observed the local stat recalculation (observed=" + observed + ")");
            Check(pushes >= 1, "a recalculation pushed the vitals report instead of waiting for the sample (pushes=" + pushes + ")");
        }
        File.WriteAllText(doneFile + ".tmp", "ok");
        File.Move(doneFile + ".tmp", doneFile);
        yield return WaitFor("every process finished the recalc probe", delegate
        {
            for (int i = 0; i < 4; i++) if (!File.Exists(Path.Combine(root, "curse-recalc-" + (char)('A' + i) + ".ok"))) return false;
            return true;
        }, 45f);
        if (failed) yield break;
        // 上报周期 0.2s；给两轮余量，主机的权威表必须已经拿到 C 报上来的 5 点。
        yield return YieldUnscaled(1f);
        int slotCurse = -1;
        IDictionary bySlot = Map("curseBySlot");
        if (bySlot.Contains(SpreadClaimSlot) && bySlot[SpreadClaimSlot] != null)
            slotCurse = Convert.ToInt32(bySlot[SpreadClaimSlot], CultureInfo.InvariantCulture);
        int average = -1;
        if (role == "A")
        {
            object avg = InvokeOptional("AverageCurse");
            if (avg != null) average = Convert.ToInt32(avg, CultureInfo.InvariantCulture);
        }
        if (role == "A")
        {
            Check(slotCurse == 5, "the host read the collector's non-zero curse off the wire (slot=" + slotCurse + ")");
            Check(average == 1, "the four-player average follows the reported curse (average=" + average + ")");
        }
        Log("CURSE-RESULT role=" + role + " slot=" + mySlot + " observed=" + observed
            + " pushes=" + pushes + " slotCurse=" + slotCurse + " average=" + average);
    }

    private PickupObject SharedAmmoById(int pickupId)
    {
        object entry = RegistryEntryById(pickupId);
        return entry == null ? null : Value<PickupObject>(entry, "pickup");
    }

    private object RegistryEntryById(int pickupId)
    {
        if (pickupId <= 0) return null;
        foreach (DictionaryEntry pair in Map("netPickupsById"))
            if (Value<int>(pair.Value, "pickupObjectId") == pickupId) return pair.Value;
        return null;
    }

    private AmmoPickup FindSpreadAmmoTemplate()
    {
        foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
        {
            AmmoPickup ammo = candidate as AmmoPickup;
            if (ammo != null && ammo.SpreadAmmoOtherGunsPercent > 0f && ammo.PickupObjectId > 0) return ammo;
        }
        return null;
    }

    private AmmoPickup NearestAmmoPickup(Vector2 position, float radius)
    {
        AmmoPickup found = null;
        float best = radius * radius;
        foreach (AmmoPickup item in UnityEngine.Object.FindObjectsOfType<AmmoPickup>())
        {
            if (item == null) continue;
            float d = ((Vector2)item.transform.position - position).sqrMagnitude;
            if (d <= best) { found = item; best = d; }
        }
        return found;
    }
}
