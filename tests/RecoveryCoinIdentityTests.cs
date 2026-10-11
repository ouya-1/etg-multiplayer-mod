using System;

namespace EtgMultiplayer
{
    // HandleCoinBaseline is the actual post-envelope receiver. Envelope transport,
    // Unity containers/allocation and journal file I/O retain the existing boundaries.
    public partial class EtgMultiplayerPlugin
    {
        private static byte[] IncomeCoinPacket(Guid branch, byte[] coins, bool terminal)
        {
            int countOffset = 44 + (terminal ? CoinBaselineTerminalSize : 0);
            byte[] packet = new byte[countOffset + 2 + coins.Length];
            branch.ToByteArray().CopyTo(packet, 6);
            BitConverter.GetBytes(7UL).CopyTo(packet, 22);
            BitConverter.GetBytes(50L).CopyTo(packet, 30);
            BitConverter.GetBytes((ushort)(terminal ? 1 : 0)).CopyTo(packet, 42);
            if (terminal)
            {
                BitConverter.GetBytes(77u).CopyTo(packet, 44);
                BitConverter.GetBytes(2u).CopyTo(packet, 48);
                packet[52] = CoinTerminalState.Collected;
            }
            BitConverter.GetBytes((ushort)(coins.Length / CoinBaselineCoinSize)).CopyTo(packet, countOffset);
            coins.CopyTo(packet, countOffset + 2);
#if COIN_NAMESPACE_WIRE
            packet[4] = MsgCoinBaseline; packet[5] = ProtocolRevision;
            return new EtgMultiplayerPlugin().StampCoinPacket(packet);
#else
            return packet;
#endif
        }

        private static byte[] RepeatedCoin(int changedOffset)
        {
            byte[] pair = new byte[CoinBaselineCoinSize * 2];
            CoinPacket(12, 1).CopyTo(pair, 0);
            CoinPacket(12, 1).CopyTo(pair, CoinBaselineCoinSize);
            if (changedOffset >= 0) pair[CoinBaselineCoinSize + changedOffset] ^= 1;
            return pair;
        }

        public static int CoinIdentityCases()
        {
            int[] offsets = { 4, 6, 8, 12, 16, 20, 28, 32 };
            string[] fields = { "resource", "amount", "position-x", "position-y", "revision",
                                "source-event", "ordinal", "floor" };
            for (int ready = 0; ready < 2; ready++)
            {
                for (int field = 0; field < offsets.Length; field++)
                {
                    EtgMultiplayerPlugin p = CoinClient();
                    if (ready != 0) p.InstallCoinPacket(CoinPacket(12, 1));
                    Guid walletBranch = p.wallet.BranchId, authorityBefore = p.incomeBranchAuthority;
                    Guid authority = ready == 0 ? Guid.NewGuid() : p.IncomeBranch();
                    ulong memory = p.wallet.InMemoryAppliedCommit, durable = p.wallet.DurableAppliedCommit;
                    long earned = p.wallet.InMemoryAppliedEarned;
                    int balance = GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency;
                    bool pending = p.incomePersistPending;
                    RecoveryBaseline ns = p.recoveryReadiness.Current;
                    CurrencyPickup pickup = ready == 0 ? null : p.worldCoins[12].pickup;
                    int calls = SpawnManager.calls;
                    string name = (ready == 0 ? "fresh-" : "ready-") + fields[field];
                    byte[] invalid = IncomeCoinPacket(authority, RepeatedCoin(offsets[field]), true);
                    p.HandleCoinBaseline(invalid);
                    Check(p.incomeProtocolErrors == 1 && p.lastAckState == AckNeedBaseline
                        && p.wallet.BranchId == walletBranch && p.incomeBranchAuthority == authorityBefore
                        && p.wallet.InMemoryAppliedCommit == memory && p.wallet.InMemoryAppliedEarned == earned
                        && p.wallet.DurableAppliedCommit == durable && p.incomePersistPending == pending
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == balance,
                        name + "-reject-before-wallet-namespace-and-ack");
                    Check(p.worldCoins.Count == ready && SpawnManager.calls == calls
                        && !p.coinTerminals.IsTerminal(77) && p.incomeBaselineInstalled == (ready != 0)
                        && p.liveCoinsInstalled == (ready != 0)
                        && p.recoveryReadiness.GameplayAllowed == (ready != 0)
                        && p.recoveryReadiness.Current.Equals(ns)
                        && (ready == 0 || ReferenceEquals(p.worldCoins[12].pickup, pickup)),
                        name + "-reject-before-coins-terminals-and-ready");
                    int acknowledgementsBefore = p.acknowledgements;
                    p.HandleCoinBaseline(invalid);
                    Check(p.incomeProtocolErrors == 2 && p.acknowledgements == acknowledgementsBefore
                        && p.lastAckState == AckNeedBaseline
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == balance,
                        name + "-conflict-retry-request-is-throttled");
                    p.HandleCoinBaseline(IncomeCoinPacket(authority, CoinPacket(12, 1), false));
                    p.TickRecoveryBarrier();
                    Check(p.liveCoinsInstalled && p.recoveryReadiness.GameplayAllowed
                        && p.worldCoins.Count == 1 && p.worldCoins[12].pickup != null
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                        name + "-valid-retry-installs-without-double-credit");
                }
            }
            EtgMultiplayerPlugin identical = CoinClient();
            identical.HandleCoinBaseline(IncomeCoinPacket(identical.IncomeBranch(), RepeatedCoin(-1), false));
            identical.TickRecoveryBarrier();
            Check(identical.incomeProtocolErrors == 0 && identical.recoveryReadiness.GameplayAllowed
                && identical.worldCoins.Count == 1 && SpawnManager.calls == 1,
                "identical-duplicate-is-accepted-once");
            EtgMultiplayerPlugin padding = CoinClient();
            padding.HandleCoinBaseline(IncomeCoinPacket(padding.IncomeBranch(), RepeatedCoin(34), false));
            padding.TickRecoveryBarrier();
            Check(padding.incomeProtocolErrors == 0 && padding.recoveryReadiness.GameplayAllowed
                && padding.worldCoins.Count == 1 && SpawnManager.calls == 1,
                "reserved-padding-is-not-semantic-identity");
            EtgMultiplayerPlugin distinct = CoinClient();
            byte[] rows = RepeatedCoin(0);
            distinct.HandleCoinBaseline(IncomeCoinPacket(distinct.IncomeBranch(), rows, false));
            distinct.TickRecoveryBarrier();
            Check(distinct.incomeProtocolErrors == 0 && distinct.recoveryReadiness.GameplayAllowed
                && distinct.worldCoins.Count == 2 && SpawnManager.calls == 2,
                "distinct-ids-with-equal-content-are-not-merged");
            EtgMultiplayerPlugin empty = CoinClient();
            empty.HandleCoinBaseline(IncomeCoinPacket(empty.IncomeBranch(), new byte[0], false));
            empty.TickRecoveryBarrier();
            Check(empty.incomeProtocolErrors == 0 && empty.recoveryReadiness.GameplayAllowed
                && empty.worldCoins.Count == 0 && SpawnManager.calls == 0,
                "empty-wire-baseline-remains-valid");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class RecoveryCoinIdentityTests
    {
        public static int Main() { return EtgMultiplayerPlugin.CoinIdentityCases(); }
    }
}
