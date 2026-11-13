using System;

namespace EtgMultiplayer
{
    // Actual post-envelope spawn/remove/baseline handlers and ledger. Native
    // allocation, authenticated delivery and journal I/O remain fixture boundaries.
    public partial class EtgMultiplayerPlugin
    {
        private static byte[] SpawnPacket(uint id, uint revision)
        {
            byte[] packet = new byte[CoinSpawnPacketSize];
            BitConverter.GetBytes(id).CopyTo(packet, 6);
            BitConverter.GetBytes((ushort)68).CopyTo(packet, 10);
            BitConverter.GetBytes((ushort)5).CopyTo(packet, 12);
            BitConverter.GetBytes(2.5f).CopyTo(packet, 14);
            BitConverter.GetBytes(3.5f).CopyTo(packet, 18);
            BitConverter.GetBytes(revision).CopyTo(packet, 22);
            BitConverter.GetBytes(9UL).CopyTo(packet, 26);
            BitConverter.GetBytes(2u).CopyTo(packet, 34);
#if COIN_NAMESPACE_WIRE
            packet[4] = MsgCoinSpawn; packet[5] = ProtocolRevision;
            return new EtgMultiplayerPlugin().StampCoinPacket(packet);
#else
            return packet;
#endif
        }

        private static byte[] RemovePacket(uint id, uint revision)
        {
            byte[] packet = new byte[CoinRemovePacketSize];
            BitConverter.GetBytes(id).CopyTo(packet, 6);
            packet[10] = CoinTerminalState.Expired;
            BitConverter.GetBytes(revision).CopyTo(packet, 11);
#if COIN_NAMESPACE_WIRE
            packet[4] = MsgCoinRemove; packet[5] = ProtocolRevision;
            return new EtgMultiplayerPlugin().StampCoinPacket(packet);
#else
            return packet;
#endif
        }

        private static void EmptyCoinCut(EtgMultiplayerPlugin p, uint cut, bool tick = true)
        {
            byte[] packet = IncomeCoinPacket(p.IncomeBranch(), new byte[0], false);
            BitConverter.GetBytes(cut).CopyTo(packet, 38);
            p.HandleCoinBaseline(packet);
            if (tick) p.TickRecoveryBarrier();
        }

        public static int CoinOrderCases()
        {
            for (int spawned = 0; spawned < 2; spawned++)
            {
                EtgMultiplayerPlugin p = CoinClient();
                if (spawned != 0) p.HandleCoinSpawn(SpawnPacket(12, 2));
                p.HandleCoinRemove(RemovePacket(12, 100));
                string label = "spawned-" + spawned;
                Check(p.coinTerminals.IsTerminal(12) && p.coinTerminals.RevisionOf(12) == 100
                    && p.worldCoins.Count == 0 && p.coinIdByObject.Count == 0,
                    label + "-remove-installs-host-revision-before-destroy");
                p.HandleCoinRemove(RemovePacket(12, 100));
                Check(p.coinTerminals.Count == 1 && p.coinTerminals.RevisionOf(12) == 100,
                    label + "-duplicate-remove-keeps-exact-identity");
                EmptyCoinCut(p, 50);
                Check(p.coinTerminals.IsTerminal(12) && p.coinTerminals.RevisionOf(12) == 100
                    && p.coinTerminals.CutRevision == 50 && p.liveCoinsInstalled,
                    label + "-baseline-cannot-compact-newer-remove");
                int calls = SpawnManager.calls;
                p.HandleCoinSpawn(SpawnPacket(12, 99));
                Check(p.worldCoins.Count == 0 && SpawnManager.calls == calls,
                    label + "-late-spawn-cannot-revive-removed-coin");
                int acks = p.acknowledgements;
                p.HandleCoinRemove(RemovePacket(12, 101));
                Check(p.coinTerminals.RevisionOf(12) == 100 && p.acknowledgements == acks + 1
                    && !p.liveCoinsInstalled && !p.recoveryReadiness.GameplayAllowed,
                    label + "-conflicting-remove-holds-ready-and-requests-repair");
                p.HandleCoinBaseline(TerminalPacket(p, 100, 100, CoinTerminalState.Expired));
                p.TickRecoveryBarrier();
                Check(p.liveCoinsInstalled && p.recoveryReadiness.GameplayAllowed
                    && p.coinTerminals.Count == 0 && p.coinTerminals.CutRevision == 100,
                    label + "-authoritative-repair-compacts-and-readies");
                foreach (uint stale in new uint[] { 0, 99, 100 })
                {
                    calls = SpawnManager.calls;
                    p.HandleCoinSpawn(SpawnPacket(12, stale));
                    Check(p.worldCoins.Count == 0 && SpawnManager.calls == calls
                        && p.coinTerminals.Count == 0,
                        label + "-compacted-cut-refuses-spawn-" + stale);
                }
                p.HandleCoinSpawn(SpawnPacket(13, 101));
                Check(p.worldCoins.ContainsKey(13) && p.coinTerminals.RevisionOf(13) == 101,
                    label + "-exception-spawn-above-cut-is-live");
            }

            EtgMultiplayerPlugin survivor = CoinClient();
            survivor.HandleCoinBaseline(LateLivePacket(survivor, 2, 100));
            CurrencyPickup copy = survivor.worldCoins[12].pickup;
            survivor.HandleCoinRemove(RemovePacket(12, 99));
            Check(survivor.worldCoins.ContainsKey(12) && ReferenceEquals(copy, survivor.worldCoins[12].pickup)
                && !survivor.coinTerminals.IsTerminal(12),
                "exception-baseline-survivor-below-cut-ignores-old-remove");
            survivor.HandleCoinRemove(RemovePacket(12, 101));
            Check(survivor.worldCoins.Count == 0 && survivor.coinTerminals.RevisionOf(12) == 101,
                "survivor-new-remove-above-cut-still-applies");

            foreach (uint stale in new uint[] { 1, 2 })
            {
                EtgMultiplayerPlugin p = CoinClient();
                p.HandleCoinSpawn(SpawnPacket(12, 2));
                p.HandleCoinRemove(RemovePacket(12, stale));
                Check(p.worldCoins.ContainsKey(12) && !p.coinTerminals.IsTerminal(12)
                    && p.coinTerminals.RevisionOf(12) == 2,
                    "remove-" + stale + "-cannot-precede-grounded-revision");
            }
            foreach (byte state in new byte[] { CoinTerminalState.Expired, CoinTerminalState.Collected })
            {
                EtgMultiplayerPlugin p = CoinClient();
                p.coinTerminals.MarkTerminal(12, state, 7);
                p.HandleCoinRemove(RemovePacket(12, 100));
                byte actual; uint revision;
                p.coinTerminals.TryGet(12, out actual, out revision);
                Check(actual == state && revision == (state == CoinTerminalState.Expired ? 100u : 1u),
                    "provisional-" + state + "-same-decision-adopts-host-order-only");
            }
            for (int ready = 0; ready < 2; ready++)
            for (int visible = 0; visible < 2; visible++)
            {
                EtgMultiplayerPlugin p = CoinClient();
                EmptyCoinCut(p, 0, ready != 0);
                string label = "full-ready-" + ready + "-visible-" + visible;
                Check(p.incomeBaselineInstalled && p.liveCoinsInstalled
                    && p.recoveryReadiness.GameplayAllowed == (ready != 0),
                    label + "-baseline-installed-before-refusal");
                if (visible != 0)
                {
                    WorldCoin coin = new WorldCoin { coinId = 12, floor = 1, revision = 2,
                        phase = CoinPhaseGrounded, pickupObjectId = 68, amount = 5 };
                    p.worldCoins[12] = coin;
                    p.CreateCoinReplica(coin);
                }
                for (uint i = 1; i <= CoinTerminalLedger.Capacity; i++) p.coinTerminals.MarkGrounded(1000 + i, i);
                int acks = p.acknowledgements, calls = SpawnManager.calls;
                p.HandleCoinRemove(RemovePacket(12, 5000));
                Check(!p.liveCoinsInstalled && !p.incomeBaselineInstalled && !p.recoveryReadiness.GameplayAllowed
                    && p.acknowledgements == acks + 1 && p.lastAckState == AckNeedBaseline,
                    label + "-refused-remove-revokes-ready-and-requests");
                Check(p.coinTerminals.AtCapacity && !p.coinTerminals.IsTerminal(12)
                    && p.worldCoins.Count == visible && SpawnManager.calls == calls,
                    label + "-refusal-does-not-mutate-untracked-copy");
                p.HandleCoinRemove(RemovePacket(12, 5000));
                Check(p.acknowledgements == acks + 1 && p.coinTerminalCapacityHolds == 2,
                    label + "-repair-request-throttled");
                // Explicit fixture relief, not production cut scheduling evidence.
                p.coinTerminals.Clear();
                p.HandleCoinRemove(RemovePacket(12, 5000));
                Check(p.coinTerminals.IsTerminal(12) && p.coinTerminals.RevisionOf(12) == 5000
                    && p.worldCoins.Count == 0 && p.coinIdByObject.Count == 0
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                    label + "-retry-installs-and-cleans-without-income");
            }
            foreach (uint id in new uint[] { 0, 12 })
            {
                EtgMultiplayerPlugin p = CoinClient();
                p.HandleCoinRemove(RemovePacket(id, id == 0 ? 100u : 0u));
                p.HandleCoinSpawn(SpawnPacket(id, id == 0 ? 100u : 0u));
                Check(p.coinTerminals.Count == 0 && p.worldCoins.Count == 0 && SpawnManager.calls == 0,
                    "invalid-id-or-revision-" + id + "-does-not-enter-ledger");
            }
            EtgMultiplayerPlugin max = CoinClient();
            EmptyCoinCut(max, uint.MaxValue - 1);
            max.HandleCoinSpawn(SpawnPacket(12, uint.MaxValue));
            Check(max.worldCoins.Count == 1 && max.coinTerminals.RevisionOf(12) == uint.MaxValue,
                "maximum-wire-revision-above-cut-not-wrapped");
            max.HandleCoinRemove(RemovePacket(12, 1));
            Check(max.worldCoins.Count == 1 && !max.coinTerminals.IsTerminal(12),
                "wrapped-remove-cannot-destroy-maximum-revision");
            EtgMultiplayerPlugin host = CoinClient();
            host.hosting = true;
            host.HandleCoinSpawn(SpawnPacket(12, 2)); host.HandleCoinRemove(RemovePacket(12, 3));
            Check(host.worldCoins.Count == 0 && host.coinTerminals.Count == 0, "host-never-applies-client-replica-handlers");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }

    public static class RecoveryCoinOrderTests
    {
        public static int Main() { return EtgMultiplayerPlugin.CoinOrderCases(); }
    }
}
