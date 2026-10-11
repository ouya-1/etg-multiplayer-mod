using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static WorldCoin ExpiryCoin(EtgMultiplayerPlugin p)
        {
            var native = NativeCoin();
            p.RegisterHostWorldCoin(native, new Vector2(2, 3));
            return p.worldCoins[p.coinIdByObject[native.GetInstanceID()]];
        }
        private static Peer ExpiryPeer(EtgMultiplayerPlugin p)
        {
            var peer = new Peer();
            p.fixturePeers[1] = peer;
            return peer;
        }
        private static void ExhaustExpiry(EtgMultiplayerPlugin p)
        {
            p.coinTerminals.InstallTerminal(9000, CoinTerminalState.Expired, uint.MaxValue);
#if COIN_NAMESPACE_WIRE
            // This suite tests refusal retention when no replacement namespace
            // remains. Recoverable exhaustion has its own namespace regressions.
            p.coinNamespace = ulong.MaxValue;
#endif
        }
        internal static int RunExpiryCases()
        {
            var p = PickupHost(); var coin = ExpiryCoin(p);
            uint id = coin.coinId, revision = coin.revision;
            int objectId = coin.pickup.GetInstanceID();
            byte[] spawn = p.BuildCoinSpawn(coin);
            UnityEngine.Object.Destroy(coin.pickup.gameObject);
            p.sentSpawns.Clear();
            p.ExecuteExpiryScan(1);
            byte state; uint terminal;
            Check(p.coinTerminals.TryGet(id, out state, out terminal) && state == CoinTerminalState.Expired
                && terminal > revision && !p.worldCoins.ContainsKey(id), "native-expiry-publishes-new-terminal");
            Check(!p.coinIdByObject.ContainsKey(objectId), "native-fake-null-clears-reverse-index");
            Check(p.incomeLedger.CommitSeq == 0 && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                "native-expiry-is-not-income");
            Check(p.sentSpawns.Count == 1 && BitConverter.ToUInt32(p.sentSpawns[0], 11) == terminal,
                "native-expiry-publishes-exact-terminal-revision");
            p.ExecuteExpiryScan(2);
            Check(p.sentSpawns.Count == 1 && p.coinTerminals.ExpiredCount == 1, "repeat-expiry-is-idempotent");
            var client = CoinClient();
            client.HandleCoinSpawn(spawn);
            if (p.sentSpawns.Count > 0) client.HandleCoinRemove(p.sentSpawns[0]);
            client.HandleCoinSpawn(spawn);
            Check(p.sentSpawns.Count == 1 && !client.worldCoins.ContainsKey(id) && client.coinTerminals.IsTerminal(id),
                "delayed-spawn-after-expiry-cannot-revive");

            p = PickupHost(); coin = ExpiryCoin(p); id = coin.coinId;
            p.coinTerminals.InstallTerminal(id, CoinTerminalState.Collected, coin.revision + 1);
            UnityEngine.Object.Destroy(coin.pickup.gameObject); p.sentSpawns.Clear();
            p.ExecuteExpiryScan(1);
            Check(p.coinTerminals.TryGet(id, out state, out terminal) && state == CoinTerminalState.Collected
                && p.sentSpawns.Count == 0 && p.worldCoins.Count == 0, "collected-decision-is-not-republished-as-expired");

            p = PickupHost(); coin = ExpiryCoin(p); id = coin.coinId; revision = coin.revision;
            var peer = ExpiryPeer(p); ExhaustExpiry(p);
            p.QueueCoinBaseline(peer);
            Check(p.coinBaselineDeliveries.Count == 1, "control-snapshot-exists-before-expiry-refusal");
            UnityEngine.Object.Destroy(coin.pickup.gameObject); p.sentSpawns.Clear();
            p.ExecuteExpiryScan(1);
            Check(p.worldCoins.ContainsKey(id) && coin.phase == CoinPhaseExpired
                && ReferenceEquals(coin.pickup, null) && p.coinTerminals.RevisionOf(id) == revision
                && !p.coinTerminals.IsTerminal(id), "refused-expiry-retains-unresolved-identity");
            Check(p.sentSpawns.Count == 0 && p.coinRemoveResends.Count == 0,
                "refused-expiry-cannot-publish-grounded-revision-as-removal");
            Check(p.coinBaselineDeliveries.Count == 0, "refused-expiry-invalidates-stale-deliveries");
            ulong sequence = p.coinBaselineSequence;
            p.QueueCoinBaseline(peer); p.TickCoinBaselineTransfers(2);
            Check(p.coinBaselineDeliveries.Count == 0 && p.coinBaselineSequence == sequence
                && p.fixturePackets.Count == 0, "unresolved-expiry-holds-new-and-queued-baselines");
            p.ExecuteExpiryScan(2);
            Check(p.worldCoins.ContainsKey(id) && p.sentSpawns.Count == 0 && p.coinIdByObject.Count == 0,
                "exhausted-expiry-remains-pending-without-native-index");
            Check(p.incomeLedger.CommitSeq == 0 && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                "refused-expiry-does-not-credit-wallet");
            // Install an externally recovered authoritative terminal, then retry the
            // actual tick. This is a recovery boundary, not a local revision restart.
            p.coinTerminals.InstallTerminal(id, CoinTerminalState.Expired, revision + 1);
            p.ExecuteExpiryScan(3);
            p.QueueCoinBaseline(peer);
            Check(!p.worldCoins.ContainsKey(id) && p.sentSpawns.Count == 1
                && p.coinBaselineDeliveries.Count == 1, "authoritative-repair-releases-pending-expiry");

            p = PickupHost(); coin = ExpiryCoin(p); id = coin.coinId;
            var native = coin.pickup;
            p.incomeLedger.CommitSeq = 7; p.incomeLedger.TotalCommitted = 50;
            peer = ExpiryPeer(p); p.QueueCoinBaseline(peer);
            p.coinTerminals.InstallTerminal(99, CoinTerminalState.Expired, 2);
            p.HostAnnounceCoinRemoval(99);
            p.clientClaims[1] = new CoinClaimTransaction();
            var announced = Announced(p, 7);
            p.ClearWorldCoins();
            Check(native == null && p.worldCoins.Count == 0 && p.coinIdByObject.Count == 0
                && p.coinTerminals.TryGet(id, out state, out terminal) && state == CoinTerminalState.Expired,
                "host-floor-clear-expires-and-destroys-live-coins");
            Check(p.coinBaselineDeliveries.Count == 0 && p.coinRemoveResends.Count == 0
                && p.clientClaims.Count == 0, "floor-clear-drops-old-delivery-and-claim-work");
            Check(p.incomeLedger.CommitSeq == 7 && p.incomeLedger.TotalCommitted == 50
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                "floor-clear-preserves-income");
            Check(announced != null && !announced.PreventPickup && p.announcedCoins.Count == 0,
                "floor-clear-releases-announcement-latch");

            p = PickupHost(); coin = ExpiryCoin(p); id = coin.coinId; native = coin.pickup;
            ExhaustExpiry(p); peer = ExpiryPeer(p); p.QueueCoinBaseline(peer);
            p.ClearWorldCoins(); p.hostFloorCounter = 2;
            Check(native == null && p.worldCoins.ContainsKey(id) && coin.floor == 1
                && coin.phase == CoinPhaseExpired && ReferenceEquals(coin.pickup, null),
                "floor-clear-detaches-view-but-retains-refused-terminal");
            p.ClearWorldCoins(); p.QueueCoinBaseline(peer);
            Check(p.worldCoins.Count == 1 && p.coinBaselineDeliveries.Count == 0
                && !p.coinTerminals.IsTerminal(id), "repeat-floor-clear-cannot-forget-refusal");
            p.ResetIncomeState();
            Check(p.worldCoins.Count == 0 && p.coinTerminals.Count == 0 && p.coinBaselineSequence == 0,
                "new-branch-reset-clears-unresolved-expiry");
            p.QueueCoinBaseline(peer);
            Check(p.coinBaselineDeliveries.Count == 1, "new-branch-reset-releases-baseline-hold");
            p.coinTerminals.InstallTerminal(9000, CoinTerminalState.Expired, 1);
            p.HostAnnounceCoinRemoval(9000);
            Check(p.coinRemoveResends.Count == 1, "control-removal-retry-exists-before-branch-reset");
            p.ResetIncomeState();
            Check(p.coinRemoveResends.Count == 0, "new-branch-reset-drops-old-removal-retries");

            p = CoinClient(); p.InstallCoinPacket(CoinPacket(12, 1)); native = p.worldCoins[12].pickup;
            p.ClearWorldCoins();
            Check(native == null && p.worldCoins.Count == 0 && !p.coinTerminals.IsTerminal(12),
                "client-floor-clear-cannot-invent-terminal-authority");
            Check(p.coinTerminals.InstallTerminal(12, CoinTerminalState.Collected, 2),
                "client-floor-clear-allows-late-authoritative-collected");

            p = PickupHost(); coin = ExpiryCoin(p); native = coin.pickup;
            p.worldCoins.Remove(coin.coinId);
            p.coinFlights.Add(new CoinFlight { coin = coin });
            p.ClearWorldCoins();
            Check(native == null && p.coinFlights.Count == 0 && p.coinIdByObject.Count == 0,
                "floor-clear-destroys-detached-collection-flight");
            p = PickupHost(); coin = ExpiryCoin(p); native = coin.pickup;
            p.worldCoins.Remove(coin.coinId); p.coinFlights.Add(new CoinFlight { coin = coin });
            p.ResetIncomeState();
            Check(native == null && p.coinFlights.Count == 0, "branch-reset-destroys-detached-flight");
            p = PickupHost(); coin = ExpiryCoin(p); native = coin.pickup;
            objectId = native.GetInstanceID();
            p.worldCoins.Remove(coin.coinId); p.coinFlights.Add(new CoinFlight { coin = coin });
            UnityEngine.Object.Destroy(native.gameObject);
            p.ExecuteFlightNull();
            Check(p.coinFlights.Count == 0 && !p.coinIdByObject.ContainsKey(objectId),
                "native-destroyed-flight-retires-managed-index");

            foreach (bool missing in new[] { false, true })
            {
                p = PickupHost(); coin = ExpiryCoin(p); native = coin.pickup;
                objectId = native.GetInstanceID();
                p.worldCoins.Remove(coin.coinId); p.coinFlights.Add(new CoinFlight { coin = coin });
                if (missing) p.coinIdByObject.Remove(objectId);
                else p.coinIdByObject[objectId] = 6000;
                p.ExecuteFlightNull();
                Check(p.coinFlights.Count == 0 && native != null && ReferenceEquals(coin.pickup, null)
                    && (missing ? !p.coinIdByObject.ContainsKey(objectId) : p.coinIdByObject[objectId] == 6000),
                    "active-flight-lost-owner-" + missing + "-stops-before-motion");
            }
            p = PickupHost(); coin = ExpiryCoin(p); native = coin.pickup;
            p.worldCoins.Remove(coin.coinId); p.coinFlights.Add(new CoinFlight { coin = coin });
            p.ExecuteFlightNull();
            Check(p.coinFlights.Count == 1 && ReferenceEquals(coin.pickup, native) && native != null,
                "exception-owned-flight-retains-animation");

            p = PickupHost(); coin = ExpiryCoin(p); native = coin.pickup;
            p.worldCoins.Remove(coin.coinId); p.coinFlights.Add(new CoinFlight { coin = coin });
            p.coinIdByObject[native.GetInstanceID()] = 6000;
            p.ClearWorldCoins();
            Check(native != null,
                "exception-retired-flight-cannot-destroy-rebound-object");
            p = PickupHost(); coin = ExpiryCoin(p);
            UnityEngine.Object.Destroy(coin.pickup.gameObject);
            p.ExecuteExpiryScan(0.5f);
            Check(p.worldCoins.Count == 1 && !p.coinTerminals.IsTerminal(coin.coinId),
                "exception-expiry-scan-keeps-interval-bound");
            p.hosting = false; p.ExecuteExpiryScan(1);
            Check(p.worldCoins.Count == 1 && !p.coinTerminals.IsTerminal(coin.coinId),
                "exception-client-tick-cannot-expire-authority");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class RecoveryCoinExpiryTests
    {
        private static int Main() { return EtgMultiplayerPlugin.RunExpiryCases(); }
    }
}
