using System;

namespace EtgMultiplayer
{
    // Actual post-envelope baseline receiver, wallet, terminal ledger and replica
    // creation. Transport, Unity allocation and journal I/O use the existing fixture.
    public partial class EtgMultiplayerPlugin
    {
        private static byte[] TerminalPacket(EtgMultiplayerPlugin p, uint revision, uint cut, byte state)
        {
            byte[] packet = IncomeCoinPacket(p.IncomeBranch(), new byte[0], true);
            BitConverter.GetBytes(cut).CopyTo(packet, 38);
            BitConverter.GetBytes(12u).CopyTo(packet, 44);
            BitConverter.GetBytes(revision).CopyTo(packet, 48);
            packet[52] = state;
            return packet;
        }

        private static byte[] LateLivePacket(EtgMultiplayerPlugin p, uint revision, uint cut)
        {
            byte[] coin = CoinPacket(12, 1);
            BitConverter.GetBytes(revision).CopyTo(coin, 16);
            byte[] packet = IncomeCoinPacket(p.IncomeBranch(), coin, false);
            BitConverter.GetBytes(cut).CopyTo(packet, 38);
            return packet;
        }

        public static int CoinTerminalCases()
        {
            foreach (byte state in new byte[] { CoinTerminalState.Collected, CoinTerminalState.Expired })
            {
                for (int prior = 0; prior < 4; prior++)
                {
                    EtgMultiplayerPlugin p = CoinClient();
                    if (prior == 1) p.coinTerminals.MarkGrounded(12, 2);
                    if (prior == 2) p.coinTerminals.MarkTerminal(12, state, 3);
                    if (prior == 3)
                    {
                        p.coinTerminals.MarkGrounded(12, 500);
                        p.coinTerminals.MarkTerminal(12, state, 3);
                    }
                    byte[] terminal = TerminalPacket(p, 100, 50, state);
                    string name = state + "-prior-" + prior;
                    p.HandleCoinBaseline(terminal);
                    p.TickRecoveryBarrier();
                    Check(p.coinTerminals.IsTerminal(12) && p.coinTerminals.RevisionOf(12) == 100
                        && p.coinTerminals.CutRevision == 50, name + "-retains-host-revision-above-cut");
                    Check(p.incomeBaselineInstalled && p.liveCoinsInstalled
                        && p.recoveryReadiness.GameplayAllowed && p.worldCoins.Count == 0
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                        name + "-terminal-only-recovery-completes-once");
                    p.HandleCoinBaseline(LateLivePacket(p, 99, 50));
                    Check(p.worldCoins.Count == 0 && SpawnManager.calls == 0
                        && p.coinTerminals.IsTerminal(12)
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                        name + "-late-live-baseline-cannot-resurrect-terminal");
                    p.HandleCoinBaseline(terminal);
                    Check(p.coinTerminals.Count == 1 && p.coinTerminals.RevisionOf(12) == 100,
                        name + "-duplicate-terminal-preserves-identity");
                    p.HandleCoinBaseline(TerminalPacket(p, 100, 100, state));
                    Check(p.coinTerminals.Count == 0 && p.coinTerminals.CutRevision == 100,
                        name + "-exact-authoritative-cut-can-compact");
                }
            }
            EtgMultiplayerPlugin full = CoinClient();
            full.HandleCoinBaseline(IncomeCoinPacket(full.IncomeBranch(), new byte[0], false));
            full.TickRecoveryBarrier();
            for (uint i = 1; i <= CoinTerminalLedger.Capacity; i++)
                full.coinTerminals.MarkGrounded(1000 + i, i);
            full.HandleCoinBaseline(TerminalPacket(full, 5000, 0, CoinTerminalState.Expired));
            Check(!full.incomeBaselineInstalled && !full.liveCoinsInstalled
                && !full.recoveryReadiness.GameplayAllowed && !full.coinTerminals.IsTerminal(12),
                "capacity-refusal-revokes-previous-ready");
            full.coinTerminals.Clear();
            full.HandleCoinBaseline(TerminalPacket(full, 5000, 0, CoinTerminalState.Expired));
            full.TickRecoveryBarrier();
            Check(full.coinTerminals.RevisionOf(12) == 5000 && full.liveCoinsInstalled
                && full.recoveryReadiness.GameplayAllowed
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                "capacity-repair-retry-never-recredits");

            EtgMultiplayerPlugin conflict = CoinClient();
            conflict.HandleCoinBaseline(TerminalPacket(conflict, 100, 0, CoinTerminalState.Collected));
            conflict.HandleCoinBaseline(TerminalPacket(conflict, 100, 0, CoinTerminalState.Expired));
            byte actual; uint revision;
            conflict.coinTerminals.TryGet(12, out actual, out revision);
            Check(actual == CoinTerminalState.Collected && revision == 100
                && !conflict.liveCoinsInstalled, "conflicting-terminal-never-overwrites-first-decision-or-publishes-ready");
            foreach (uint conflictingRevision in new uint[] { 99, 101 })
            {
                EtgMultiplayerPlugin p = CoinClient();
                p.HandleCoinBaseline(TerminalPacket(p, 100, 0, CoinTerminalState.Collected));
                p.HandleCoinBaseline(TerminalPacket(p, conflictingRevision, 0, CoinTerminalState.Collected));
                Check(p.coinTerminals.RevisionOf(12) == 100 && !p.liveCoinsInstalled,
                    "conflicting-authoritative-revision-" + conflictingRevision + "-cannot-redecide-terminal");
            }

            foreach (byte invalid in new byte[] { 0, 255 })
            {
                EtgMultiplayerPlugin p = CoinClient();
                p.HandleCoinBaseline(TerminalPacket(p, 100, 0, invalid));
                Check(!p.liveCoinsInstalled && !p.coinTerminals.IsTerminal(12),
                    "invalid-terminal-state-" + invalid + "-cannot-install");
            }
            EtgMultiplayerPlugin zero = CoinClient();
            zero.HandleCoinBaseline(TerminalPacket(zero, 0, 0, CoinTerminalState.Collected));
            Check(!zero.liveCoinsInstalled && !zero.coinTerminals.IsTerminal(12),
                "zero-authoritative-revision-is-not-local-allocation");
            EtgMultiplayerPlugin max = CoinClient();
            max.HandleCoinBaseline(TerminalPacket(max, uint.MaxValue, uint.MaxValue - 1, CoinTerminalState.Expired));
            Check(max.liveCoinsInstalled && max.coinTerminals.RevisionOf(12) == uint.MaxValue,
                "maximum-authoritative-revision-remains-above-cut");
            Check(!max.coinTerminals.MarkGrounded(99, 0) && !max.coinTerminals.MarkTerminal(98, CoinTerminalState.Expired, 0),
                "exhausted-local-counter-cannot-wrap-to-zero-or-restart");
            CoinTerminalLedger local = new CoinTerminalLedger();
            local.MarkGrounded(1, uint.MaxValue);
            Check(!local.MarkTerminal(1, CoinTerminalState.Collected, 1)
                && !local.IsTerminal(1) && local.RevisionOf(1) == uint.MaxValue,
                "exhausted-counter-does-not-mutate-existing-grounded-record");

            EtgMultiplayerPlugin live = CoinClient();
            live.HandleCoinBaseline(LateLivePacket(live, 2, 50));
            Check(live.liveCoinsInstalled && live.worldCoins.Count == 1 && SpawnManager.calls == 1,
                "exception-live-baseline-members-below-cut-are-still-live");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class RecoveryCoinTerminalTests
    {
        public static int Main() { return EtgMultiplayerPlugin.CoinTerminalCases(); }
    }
}
