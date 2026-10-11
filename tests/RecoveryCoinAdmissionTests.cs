using System;

namespace EtgMultiplayer
{
    // The receiver, live installer, ledger and readiness are actual product code.
    // Unity allocation, delivery and journal I/O retain the recovery fixture boundaries.
    public partial class EtgMultiplayerPlugin
    {
        private static void FillCoinLedger(EtgMultiplayerPlugin p, int count)
        {
            for (uint i = 1; i <= count; i++) p.coinTerminals.MarkGrounded(1000 + i, i);
        }

        private static void ReceiveLiveRows(EtgMultiplayerPlugin p, byte[] rows)
        {
            p.HandleCoinBaseline(IncomeCoinPacket(p.IncomeBranch(), rows, false));
            p.TickRecoveryBarrier();
        }

        public static int CoinAdmissionCases()
        {
            for (int ready = 0; ready < 2; ready++)
            {
                for (int prior = 0; prior < 4; prior++)
                {
                    EtgMultiplayerPlugin p = CoinClient();
                    if (ready != 0) ReceiveLiveRows(p, new byte[0]);
                    CurrencyPickup retained = null;
                    if (prior != 0)
                    {
                        WorldCoin coin = new WorldCoin { coinId = 12, floor = 1,
                            phase = CoinPhaseGrounded, revision = 1, pickupObjectId = 68, amount = 5 };
                        p.worldCoins[12] = coin;
                        if (prior != 3)
                        {
                            p.CreateCoinReplica(coin);
                            retained = coin.pickup;
                            if (prior == 2) UnityEngine.Object.Destroy(retained.gameObject);
                        }
                    }
                    FillCoinLedger(p, CoinTerminalLedger.Capacity);
                    int calls = SpawnManager.calls, acks = p.acknowledgements;
                    string name = "ready-" + ready + "-prior-" + prior;
                    byte[] row = CoinPacket(12, 1);
                    ReceiveLiveRows(p, row);
                    Check(!p.liveCoinsInstalled && !p.incomeBaselineInstalled
                        && !p.recoveryReadiness.GameplayAllowed, name + "-ledger-refusal-cannot-publish-ready");
                    Check(p.coinTerminals.Count == CoinTerminalLedger.Capacity
                        && p.coinTerminals.RevisionOf(12) == 0 && p.coinTerminalCapacityHolds == 1,
                        name + "-refusal-preserves-bounded-ledger");
                    Check(SpawnManager.calls == calls
                        && (prior == 0 ? !p.worldCoins.ContainsKey(12) :
                            ReferenceEquals(p.worldCoins[12].pickup, retained)),
                        name + "-refusal-does-not-allocate-or-replace");
                    Check(p.acknowledgements == acks + 2
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                        name + "-refusal-requests-repair-without-extra-income");
                    acks = p.acknowledgements;
                    ReceiveLiveRows(p, row);
                    Check(!p.liveCoinsInstalled && p.acknowledgements == acks + 1
                        && SpawnManager.calls == calls, name + "-retry-request-is-throttled");
                    // Capacity relief is explicit fixture setup, not a claim about
                    // production baseline cut scheduling or compaction ordering.
                    p.coinTerminals.MarkTerminal(1001, CoinTerminalState.Expired, 0);
                    p.coinTerminals.CompactBehindCut(p.coinTerminals.RevisionOf(1001));
                    ReceiveLiveRows(p, row);
                    Check(p.liveCoinsInstalled && p.recoveryReadiness.GameplayAllowed
                        && p.coinTerminals.RevisionOf(12) == 1 && p.coinTerminals.AtCapacity
                        && p.worldCoins[12].pickup != null && p.coinIdByObject.Count == 1
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                        name + "-capacity-relief-retry-installs-once");
                }
            }
            EtgMultiplayerPlugin partial = CoinClient();
            FillCoinLedger(partial, CoinTerminalLedger.Capacity - 1);
            byte[] pair = new byte[CoinBaselineCoinSize * 2];
            CoinPacket(12, 1).CopyTo(pair, 0); CoinPacket(13, 1).CopyTo(pair, CoinBaselineCoinSize);
            ReceiveLiveRows(partial, pair);
            Check(partial.worldCoins.ContainsKey(12) && !partial.worldCoins.ContainsKey(13)
                && SpawnManager.calls == 1 && !partial.liveCoinsInstalled,
                "partial-capacity-retains-only-admitted-member");
            WorldCoin firstCoin;
            CurrencyPickup first = partial.worldCoins.TryGetValue(12, out firstCoin) ? firstCoin.pickup : null;
            partial.coinTerminals.MarkTerminal(1001, CoinTerminalState.Expired, 0);
            partial.coinTerminals.CompactBehindCut(partial.coinTerminals.RevisionOf(1001));
            ReceiveLiveRows(partial, pair);
            Check(partial.liveCoinsInstalled && partial.recoveryReadiness.GameplayAllowed
                && first != null && ReferenceEquals(first, partial.worldCoins[12].pickup) && SpawnManager.calls == 2
                && partial.worldCoins.Count == 2 && partial.coinIdByObject.Count == 2,
                "partial-capacity-retry-creates-only-rejected-member");

            EtgMultiplayerPlugin known = CoinClient();
            ReceiveLiveRows(known, CoinPacket(12, 1));
            FillCoinLedger(known, CoinTerminalLedger.Capacity - 1);
            ReceiveLiveRows(known, CoinPacket(12, 1));
            Check(known.liveCoinsInstalled && known.recoveryReadiness.GameplayAllowed
                && SpawnManager.calls == 1 && known.coinTerminalCapacityHolds == 0,
                "exception-known-grounded-member-needs-no-new-slot");
            known.coinTerminals.MarkTerminal(12, CoinTerminalState.Collected, 7);
            ReceiveLiveRows(known, CoinPacket(12, 1));
            Check(known.liveCoinsInstalled && known.worldCoins.Count == 0
                && SpawnManager.calls == 1 && known.coinTerminalCapacityHolds == 0,
                "exception-terminal-wins-even-at-capacity");
            ReceiveLiveRows(known, CoinPacket(13, 2));
            Check(known.liveCoinsInstalled && known.worldCoins.Count == 0
                && known.coinTerminalCapacityHolds == 0, "exception-foreign-floor-needs-no-ledger-slot");

            for (int visible = 0; visible < 2; visible++)
            {
                EtgMultiplayerPlugin conflict = CoinClient();
                if (visible != 0) ReceiveLiveRows(conflict, CoinPacket(12, 1));
                else conflict.coinTerminals.MarkGrounded(12, 1);
                byte[] newer = CoinPacket(12, 1);
                BitConverter.GetBytes(2u).CopyTo(newer, 16);
                int calls = SpawnManager.calls;
                ReceiveLiveRows(conflict, newer);
                Check(!conflict.liveCoinsInstalled && !conflict.recoveryReadiness.GameplayAllowed
                    && conflict.coinTerminals.RevisionOf(12) == 1 && SpawnManager.calls == calls,
                    "ledger-revision-refusal-visible-" + visible + "-cannot-bypass-admission");
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class RecoveryCoinAdmissionTests
    {
        public static int Main() { return EtgMultiplayerPlugin.CoinAdmissionCases(); }
    }
}
