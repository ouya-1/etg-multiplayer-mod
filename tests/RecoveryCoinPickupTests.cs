using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Native collision/lifetime and packet delivery are boundaries. The prefix,
        // observation, registration, terminal admission, commit and wallet are product.
        private static EtgMultiplayerPlugin Instance;
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly Dictionary<int, object> netPickupsByObject = new Dictionary<int, object>();
        private readonly List<byte[]> fixtureGrants = new List<byte[]>();
        private int fixturePending;
        private void BroadcastRunPacket(byte[] packet) { fixtureGrants.Add(packet); }
        private void RegisterPendingIncomeCommit(IncomeCommit commit, byte[] packet) { fixturePending++; }
        private void RecordAndSendClaimAnswer(CoinClaimResult result, PeerHandle peer) {
#if COIN_GRANT_CONTROL
            fixtureAnswer = result;
#endif
        }
        private bool ShouldLogCoinClaim() { return false; }
        private bool IsLoadingLevelForCoins() { return GameManager.Instance != null && GameManager.Instance.IsLoadingLevel; }

        private static EtgMultiplayerPlugin PickupHost()
        {
            var p = CoinClient(); p.hosting = true; Instance = p;
            p.incomeLedger.Reset(p.IncomeBranch());
            p.InstallIncomeFixture();
            return p;
        }
        private static CurrencyPickup NativeCoin()
        {
            var coin = new GameObject().AddCurrency();
            coin.currencyValue = 5;
            coin.transform.position = new Vector3(2, 3, 0);
            return coin;
        }
        private static bool Touch(CurrencyPickup coin, PlayerController player)
        {
            coin.FixtureTouch();
            return CurrencyPickupPrefix(coin, player, true);
        }
        internal static int RunPickupCases()
        {
            var p = PickupHost(); var coin = NativeCoin();
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 88,
                "unobserved-host-touch-enters-team-commit");
            Check(p.fixtureGrants.Count == 1 && p.fixturePending == 1 && p.worldCoins.Count == 0,
                "unobserved-host-touch-publishes-exactly-once");
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 1
                && p.fixtureGrants.Count == 1, "repeat-touch-after-terminal-never-remints");
            foreach (int refusal in new[] { 0, 1, 2, 3 })
            {
                p = PickupHost(); coin = NativeCoin();
                if (refusal == 0) p.nextCoinId = 0;
                if (refusal == 1) p.coinTerminals.MarkGrounded(100, uint.MaxValue);
                if (refusal == 2)
                    for (uint id = 1; id <= 1024; id++) p.worldCoins[id] = new WorldCoin { coinId = id };
                if (refusal == 3)
                    for (uint id = 100; id < 100 + CoinTerminalLedger.Capacity; id++) p.coinTerminals.MarkGrounded(id, 1);
                uint next = p.nextCoinId;
                Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 0
                    && p.fixtureGrants.Count == 0 && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                    "refusal-" + refusal + "-never-falls-back-to-native-credit");
                Check(coin != null && !coin.FixtureLatched && !coin.PreventPickup
                    && !p.coinIdByObject.ContainsKey(coin.GetInstanceID()) && p.nextCoinId == next,
                    "refusal-" + refusal + "-retains-retryable-native-and-identity");
            }
            p = PickupHost(); coin = NativeCoin();
            for (uint id = 1; id <= 1024; id++) p.worldCoins[id] = new WorldCoin { coinId = id };
            Touch(coin, GameManager.Instance.PrimaryPlayer);
            p.worldCoins.Clear();
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 88,
                "capacity-released-touch-retries-through-team-wallet");
            p = PickupHost(); coin = NativeCoin();
            p.coinTerminals.MarkGrounded(100, uint.MaxValue - 1);
            p.RegisterHostWorldCoin(coin, new Vector2(2, 3));
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 0
                && !coin.FixtureLatched && p.worldCoins.Count == 1,
                "registered-terminal-refusal-rearms-host-touch");
            p = PickupHost(); coin = NativeCoin();
            p.RegisterHostWorldCoin(coin, new Vector2(2, 3));
            Check(!Touch(coin, new PlayerController()) && !coin.FixtureLatched && p.incomeLedger.CommitSeq == 0,
                "ghost-touch-never-credits-or-locks-host-coin");
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 1,
                "real-player-can-collect-after-ghost-touch");

            foreach (int block in new[] { 0, 1, 2, 3 })
            {
                p = PickupHost(); coin = NativeCoin();
                var player = GameManager.Instance.PrimaryPlayer;
                if (block == 0) GameManager.Instance = null;
                if (block == 1) GameManager.Instance.IsLoadingLevel = true;
                if (block == 2) GameManager.Instance.IsFoyer = true;
                if (block == 3) player = null;
                Check(!Touch(coin, player) && !coin.FixtureLatched && p.incomeLedger.CommitSeq == 0
                    && p.coinIdByObject.Count == 0, "unready-" + block + "-no-native-or-registration");
            }
            foreach (bool loading in new[] { true, false })
            {
                p = PickupHost(); coin = NativeCoin();
                p.RegisterHostWorldCoin(coin, new Vector2(2, 3));
                GameManager.Instance.IsLoadingLevel = loading;
                GameManager.Instance.IsFoyer = !loading;
                Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 0
                    && p.worldCoins.Count == 1 && !coin.FixtureLatched,
                    "registered-unready-" + loading + "-cannot-commit");
            }
            foreach (int wrong in new[] { 0, 1, 2 })
            {
                p = PickupHost(); coin = NativeCoin();
                p.RegisterHostWorldCoin(coin, new Vector2(2, 3));
                uint id = p.coinIdByObject[coin.GetInstanceID()];
                if (wrong == 0) p.worldCoins[id].pickup = NativeCoin();
                if (wrong == 1) p.worldCoins[id].floor = 2;
                if (wrong == 2) p.worldCoins[id].phase = CoinPhaseCollected;
                Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 0,
                    "stale-identity-floor-phase-" + wrong + "-cannot-grant");
            }
            foreach (int excluded in new[] { 0, 1, 2 })
            {
                p = PickupHost(); coin = NativeCoin();
                if (excluded == 0) p.pendingLocalDrops[coin.GetInstanceID()] = new object();
                if (excluded == 1) p.netPickupsByObject[coin.GetInstanceID()] = new object();
                if (excluded == 2) p.spawningSharedPickup = true;
                Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.coinIdByObject.Count == 0
                    && !coin.FixtureLatched, "other-owner-" + excluded + "-not-readmitted-or-native-credited");
            }
            p = PickupHost(); p.hosting = false; coin = NativeCoin();
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.announcedCoins.Count == 1
                && coin.PreventPickup && !coin.FixtureLatched && p.incomeLedger.CommitSeq == 0,
                "client-unobserved-touch-announces-and-holds");
            int sent = p.sentAdoptions.Count;
            Touch(coin, GameManager.Instance.PrimaryPlayer);
            Check(p.announcedCoins.Count == 1 && p.sentAdoptions.Count == sent,
                "client-repeated-touch-does-not-duplicate-announcement");
            uint token = 0;
            foreach (uint key in p.announcedCoins.Keys) token = key;
            p.HandleCoinAdopt(p.BuildCoinAdopt(token, 0, 0));
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 0
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                "client-rejected-announcement-never-falls-back-to-wallet");
            p = PickupHost(); p.hosting = false; p.InstallCoinPacket(CoinPacket(12, 1));
            coin = p.worldCoins[12].pickup;
            Check(!Touch(coin, new PlayerController()) && !coin.FixtureLatched && p.clientClaims.Count == 0,
                "client-ghost-touch-rearms-without-claim");
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.clientClaims.Count == 1
                && coin.PreventPickup && p.incomeLedger.CommitSeq == 0,
                "client-registered-touch-uses-product-claim");
            sent = p.sentAdoptions.Count; Touch(coin, GameManager.Instance.PrimaryPlayer);
            Check(p.clientClaims.Count == 1 && p.sentAdoptions.Count == sent,
                "client-pending-claim-touch-never-duplicates");
            p = PickupHost(); p.hosting = false; p.pendingStartSeen = true; coin = NativeCoin();
            Check(!Touch(coin, GameManager.Instance.PrimaryPlayer) && p.announcedCoins.Count == 0
                && !coin.FixtureLatched, "client-loading-touch-stays-retryable");

            p = PickupHost(); coin = NativeCoin(); coin.IsMetaCurrency = true;
            Check(Touch(coin, GameManager.Instance.PrimaryPlayer) && p.incomeLedger.CommitSeq == 0
                && p.coinIdByObject.Count == 0, "exception-meta-remains-native");
            coin = NativeCoin(); p.sessionStarted = false;
            Check(Touch(coin, GameManager.Instance.PrimaryPlayer), "exception-no-session-remains-native");
            Instance = null;
            Check(Touch(coin, GameManager.Instance.PrimaryPlayer), "exception-no-plugin-remains-native");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class RecoveryCoinPickupTests
    {
        private static int Main() { return EtgMultiplayerPlugin.RunPickupCases(); }
    }
}
