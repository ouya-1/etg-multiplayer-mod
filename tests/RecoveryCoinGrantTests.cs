using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

#if !COIN_GRANT_CONTROL
namespace UnityEngine
{
    public static class Mathf { public static int Clamp(int x, int a, int b) { return Math.Max(a, Math.Min(x, b)); } }
}
#endif
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
#if !COIN_GRANT_CONTROL
        private readonly List<byte[]> fixtureGrants = new List<byte[]>();
        private int fixtureFlights, fixturePending;
        private CoinClaimResult fixtureAnswer;
        private void StartCoinFlight(uint id, byte slot) { fixtureFlights++; worldCoins.Remove(id); }
        private void BroadcastRunPacket(byte[] packet) { fixtureGrants.Add(packet); }
        private void RegisterPendingIncomeCommit(IncomeCommit commit, byte[] packet) { fixturePending++; }
        private void RecordAndSendClaimAnswer(CoinClaimResult result, PeerHandle peer) { fixtureAnswer = result; }
        private void HostAnnounceCoinRemoval(uint id) { }
        private static bool ShouldLogCoinClaim() { return false; }
#else
        private int fixtureFlights;
        private CoinClaimResult fixtureAnswer;
#endif

        // Only field availability differs in the old protocol. Builders/receivers are actual product members.
        private static IncomeCommit Grant(EtgMultiplayerPlugin p, uint revision)
        {
            var commit = new IncomeCommit { BranchId = p.IncomeBranch(), CoinId = 12, CommitSeq = 7,
                CumulativeEarned = 50, ContentHash = 17, SourceEventId = 9, CollectorSlot = 1, Ordinal = 2 };
            FieldInfo field = typeof(IncomeCommit).GetField("TerminalRevision");
            if (field != null) { object boxed = commit; field.SetValue(boxed, revision); commit = (IncomeCommit)boxed; }
            return commit;
        }
        private static EtgMultiplayerPlugin GrantClient(bool tick = true)
        {
            var p = CoinClient();
            p.InstallIncomeBaseline(0, 0, 0, new byte[0], 0, 0, 0, 0, p.IncomeBranch());
            if (tick) p.TickRecoveryBarrier();
            return p;
        }
        private static void DeliverGrant(EtgMultiplayerPlugin p, IncomeCommit commit, bool ledger)
        {
            if (ledger) p.HandleCoinLedger(p.BuildCoinLedger(commit));
            else p.HandleCoinGrant(p.BuildCoinGrant(commit, 5));
        }
        private static void GrantCases()
        {
            foreach (bool ledger in new[] { false, true })
            {
                string name = ledger ? "ledger" : "grant";
                var p = GrantClient(); IncomeCommit commit = Grant(p, 100);
                byte[] wire = ledger ? p.BuildCoinLedger(commit) : p.BuildCoinGrant(commit, 5);
                Check(wire.Length == (WireProtocol.Revision >= 125 ? 73 : 65)
                    && BitConverter.ToUInt32(wire, 61) == 100, name + "-wire-revision");
                DeliverGrant(p, commit, ledger);
                Check(p.coinTerminals.RevisionOf(12) == 100 && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                    name + "-imports-authority-and-wallet");
                p.coinTerminals.CompactBehindCut(50);
                Check(p.coinTerminals.IsTerminal(12), name + "-survives-earlier-cut");
                int flights = p.fixtureFlights;
                DeliverGrant(p, commit, ledger);
                Check(p.fixtureFlights == flights && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                    name + "-duplicate-no-second-flight-or-credit");
                p.coinTerminals.CompactBehindCut(100);
                DeliverGrant(p, commit, ledger);
                Check(p.coinTerminals.Count == 0 && p.fixtureFlights == flights, name + "-covered-cut-no-resurrection");
                foreach (int variant in new[] { 0, 1, 2, 3, 4 })
                {
                    p = GrantClient(); commit = Grant(p, variant == 0 ? 0u : 100u);
                    if (variant == 1) p.coinTerminals.InstallTerminal(12, CoinTerminalState.Expired, 100);
                    if (variant == 2) p.coinTerminals.InstallTerminal(12, CoinTerminalState.Collected, 101);
                    if (variant == 3)
                        for (uint i = 1000; i < 1000 + CoinTerminalLedger.Capacity; i++) p.coinTerminals.MarkGrounded(i, 1);
                    if (variant == 4) p.coinTerminals.MarkGrounded(12, 101);
                    DeliverGrant(p, commit, ledger);
                    Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83
                        && p.wallet.InMemoryAppliedCommit == 0 && p.fixtureFlights == 0,
                        name + "-rejected-before-wallet-" + variant);
                    Check(!p.incomeBaselineInstalled && !p.liveCoinsInstalled && !p.recoveryReadiness.GameplayAllowed
                        && p.lastAckState == AckNeedBaseline, name + "-rejected-holds-ready-" + variant);
                }
                p = GrantClient(); commit = Grant(p, uint.MaxValue);
                DeliverGrant(p, commit, ledger);
                Check(p.coinTerminals.RevisionOf(12) == uint.MaxValue, name + "-max-authority-revision");
                p = GrantClient(); commit = Grant(p, 100); commit.BranchId = Guid.NewGuid();
                DeliverGrant(p, commit, ledger);
                Check(p.coinTerminals.Count == 0 && p.wallet.InMemoryAppliedCommit == 0, name + "-foreign-branch");
                p = GrantClient(); commit = Grant(p, 100); p.pendingStartSeen = true;
                DeliverGrant(p, commit, ledger);
                Check(p.coinTerminals.Count == 0 && p.wallet.InMemoryAppliedCommit == 0, name + "-not-ready-no-terminal");
                p.pendingStartSeen = false; DeliverGrant(p, commit, ledger);
                Check(p.coinTerminals.RevisionOf(12) == 100 && p.wallet.InMemoryAppliedCommit == 7, name + "-ready-retry");
                p = GrantClient(false); commit = Grant(p, 0);
                Check(p.incomeBaselineInstalled && p.liveCoinsInstalled && !p.recoveryReadiness.GameplayAllowed,
                    name + "-pending-installed-setup");
                DeliverGrant(p, commit, ledger);
                Check(!p.incomeBaselineInstalled && !p.liveCoinsInstalled && p.wallet.InMemoryAppliedCommit == 0,
                    name + "-pending-installed-refusal");
                p = GrantClient(); commit = Grant(p, 100);
                byte[] legacy = new byte[61];
                Array.Copy(ledger ? p.BuildCoinLedger(commit) : p.BuildCoinGrant(commit, 5), legacy, legacy.Length);
                legacy[5] = 123;
                if (ledger) p.HandleCoinLedger(legacy); else p.HandleCoinGrant(legacy);
                Check(p.wallet.InMemoryAppliedCommit == 0 && p.coinTerminals.Count == 0,
                    name + "-legacy-size-rejected");
            }
            var host = GrantClient(); host.hosting = true; host.incomeLedger.Reset(host.IncomeBranch());
            var coin = new WorldCoin { coinId = 12, revision = 2, phase = CoinPhaseGrounded, amount = 5,
                sourceEventId = 9, ordinal = 2, floor = 1 };
            host.coinTerminals.MarkGrounded(12, 2); host.worldCoins[12] = coin;
            host.GrantTeamIncome(coin, 1, 7, new PeerHandle());
            byte[] sent = host.fixtureGrants.Count == 1 ? host.fixtureGrants[0] : new byte[0];
            Check(sent.Length == (WireProtocol.Revision >= 125 ? 73 : 65)
                && BitConverter.ToUInt32(sent, 61) == host.coinTerminals.RevisionOf(12)
                && host.fixtureAnswer.ResultRevision == host.coinTerminals.RevisionOf(12),
                "host-publishes-post-terminal-revision");
            Check(host.incomeLedger.CommitSeq == 1 && host.fixturePending == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 88, "host-commit-published-once");
            host.GrantTeamIncome(coin, 1, 7, new PeerHandle());
            Check(host.incomeLedger.CommitSeq == 1 && host.fixtureGrants.Count == 1, "host-duplicate-no-second-commit");
            host = GrantClient(); host.hosting = true; host.incomeLedger.Reset(host.IncomeBranch());
            host.coinTerminals.MarkGrounded(12, uint.MaxValue); host.worldCoins[12] = coin;
            host.GrantTeamIncome(coin, 1, 7, new PeerHandle());
            Check(host.incomeLedger.CommitSeq == 0 && host.fixtureGrants.Count == 0 && host.worldCoins.ContainsKey(12)
                && host.fixtureFlights == 0, "host-exhausted-revision-before-commit");
            host = GrantClient(); host.hosting = true; host.incomeLedger.Reset(host.IncomeBranch());
            host.coinTerminals.MarkGrounded(12, 2);
            for (uint i = 1000; i < 1000 + CoinTerminalLedger.Capacity - 1; i++) host.coinTerminals.MarkGrounded(i, 2);
            host.GrantTeamIncome(coin, 1, 7, new PeerHandle());
            Check(host.incomeLedger.CommitSeq == 1 && host.coinTerminals.IsTerminal(12),
                "exception-full-ledger-existing-coin-can-settle");
            host = GrantClient(); host.hosting = true; host.incomeLedger.Reset(host.IncomeBranch());
            var invalid = new WorldCoin { coinId = 0, amount = 5, sourceEventId = 9, ordinal = 2 };
            host.GrantTeamIncome(invalid, 1, 7, new PeerHandle());
            Check(host.incomeLedger.CommitSeq == 0 && host.fixtureGrants.Count == 0,
                "host-zero-coin-cannot-mint");
            var watermark = GrantClient(); IncomeCommit mark = Grant(watermark, 0); mark.CoinId = 0;
            watermark.HandleCoinLedger(watermark.BuildCoinLedger(mark));
            Check(watermark.wallet.InMemoryAppliedCommit == 7 && watermark.coinTerminals.Count == 0,
                "exception-pure-watermark-needs-no-terminal");
        }
        internal static int RunGrantCases()
        {
            GrantCases();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class RecoveryCoinGrantTests { private static int Main() { return EtgMultiplayerPlugin.RunGrantCases(); } }
}
