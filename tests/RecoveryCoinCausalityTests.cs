using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin CausalClient(uint revision)
        {
            var p = CoinClient();
            byte[] row = CoinPacket(12, 1);
            BitConverter.GetBytes(revision).CopyTo(row, 16);
            byte[] packet = new byte[CoinSpawnPacketSize];
            BitConverter.GetBytes(Magic).CopyTo(packet, 0);
            packet[4] = MsgCoinSpawn; packet[5] = ProtocolRevision;
            Array.Copy(row, 0, packet, 6, 32);
#if COIN_NAMESPACE_WIRE
            packet = p.StampCoinPacket(packet);
#endif
            p.HandleCoinSpawn(packet);
            return p;
        }

        internal static int RunCausalityCases()
        {
            foreach (byte state in new[] { CoinTerminalState.Collected, CoinTerminalState.Expired })
            {
                foreach (uint revision in new[] { 9u, 10u, 11u })
                {
                    var ledger = new CoinTerminalLedger();
                    ledger.MarkGrounded(12, 10);
                    bool preflight = ledger.CanInstallTerminal(12, state, revision);
                    bool installed = ledger.InstallTerminal(12, state, revision);
                    string name = "direct-" + state + "-" + revision;
                    Check(preflight == (revision > 10) && installed == preflight, name + "-preflight-agrees");
                    Check(ledger.Count == 1 && ledger.RevisionOf(12) == (revision > 10 ? revision : 10)
                        && ledger.IsTerminal(12) == (revision > 10)
                        && ledger.CollectedCount + ledger.ExpiredCount == (revision > 10 ? 1 : 0),
                        name + "-record-and-counters");
                }
                var duplicate = new CoinTerminalLedger();
                duplicate.MarkGrounded(12, 10);
                duplicate.InstallTerminal(12, state, 11);
                Check(duplicate.InstallTerminal(12, state, 11)
                    && !duplicate.InstallTerminal(12, state, 12)
                    && duplicate.RevisionOf(12) == 11
                    && duplicate.CollectedCount + duplicate.ExpiredCount == 1,
                    "exception-immutable-terminal-" + state);

                var provisional = new CoinTerminalLedger();
                provisional.MarkGrounded(12, 100);
                provisional.MarkTerminal(12, state, 7);
                Check(provisional.InstallTerminal(12, state, 4) && provisional.RevisionOf(12) == 4,
                    "exception-provisional-counter-" + state);

                foreach (uint cut in new[] { 0u, 10u })
                foreach (uint revision in new[] { 9u, 10u })
                {
                    var p = CausalClient(10);
                    object view = p.worldCoins[12].pickup;
                    byte[] payload = CapacityPayload(p, cut, 0, 12, revision);
                    payload[52] = state;
                    CapacityReceive(p, payload, 1, 10);
                    string name = "baseline-" + state + "-" + cut + "-" + revision;
                    Check(!p.liveCoinsInstalled && !p.recoveryReadiness.GameplayAllowed
                        && p.coinTerminals.Count == 1 && p.coinTerminals.CutRevision == 0
                        && !p.coinTerminals.IsTerminal(12) && p.coinTerminals.RevisionOf(12) == 10,
                        name + "-refused-before-reclamation");
                    Check(p.wallet.InMemoryAppliedCommit == 0 && !p.incomePersistPending
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                        name + "-no-wallet-side-effects");
                    Check(p.worldCoins.ContainsKey(12) && ReferenceEquals(view, p.worldCoins[12].pickup)
                        && p.worldCoins[12].pickup != null && SpawnManager.calls == 1,
                        name + "-same-live-view");
                    BitConverter.GetBytes(11u).CopyTo(payload, 48);
                    CapacityReceive(p, payload, 2, 11);
                    Check(p.liveCoinsInstalled && p.recoveryReadiness.GameplayAllowed
                        && p.coinTerminals.RevisionOf(12) == 11 && p.worldCoins.Count == 0
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                        name + "-newer-repair");
                }
                foreach (uint cut in new[] { 0u, 11u })
                {
                    var p = CausalClient(10);
                    byte[] payload = CapacityPayload(p, cut, 0, 12, 11);
                    payload[52] = state;
                    CapacityReceive(p, payload, 1, 11);
                    CapacityReceive(p, payload, 2, 11);
                    Check(p.liveCoinsInstalled && p.worldCoins.Count == 0
                        && p.coinTerminals.Count == (cut == 0 ? 1 : 0)
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                        "exception-newer-terminal-" + state + "-" + cut);
                }
                var corrected = CoinClient();
                corrected.coinTerminals.MarkGrounded(12, 100);
                corrected.coinTerminals.MarkTerminal(12, state, 7);
                byte[] correction = CapacityPayload(corrected, 0, 0, 12, 4);
                correction[52] = state;
                CapacityReceive(corrected, correction, 1, 4);
                Check(corrected.liveCoinsInstalled && corrected.coinTerminals.RevisionOf(12) == 4
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                    "exception-baseline-provisional-counter-" + state);
            }
            foreach (uint revision in new[] { 1u, uint.MaxValue })
            {
                var p = CausalClient(uint.MaxValue);
                CapacityReceive(p, CapacityPayload(p, uint.MaxValue, 0, 12, revision), 1, uint.MaxValue);
                Check(!p.liveCoinsInstalled && p.coinTerminals.RevisionOf(12) == uint.MaxValue
                    && !p.coinTerminals.IsTerminal(12) && p.coinTerminals.CutRevision == 0
                    && p.worldCoins.ContainsKey(12), "exhausted-baseline-" + revision + "-cannot-rebase");
                Check(!p.coinTerminals.MarkGrounded(13, 0)
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                    "exhausted-baseline-" + revision + "-no-restart-or-credit");
            }
            var full = CoinClient(); Saturate(full, false);
            CapacityReceive(full, CapacityPayload(full, 0, 0, 1001, 4097), 1, 4097);
            Check(full.liveCoinsInstalled && full.coinTerminals.Count == CoinTerminalLedger.Capacity
                && full.coinTerminals.IsTerminal(1001) && full.coinTerminals.RevisionOf(1001) == 4097,
                "exception-full-ledger-existing-grounded-transition");
            var preparedLedger = new CoinTerminalLedger();
            preparedLedger.MarkGrounded(12, 10);
            CoinTerminalLedger prepared;
            var rows = new List<CoinTerminalLedger.Record> {
                new CoinTerminalLedger.Record { CoinId = 13, Revision = 11, State = CoinTerminalState.Expired },
                new CoinTerminalLedger.Record { CoinId = 12, Revision = 9, State = CoinTerminalState.Expired }
            };
            Check(!preparedLedger.TryPrepareBaseline(rows, new HashSet<uint>(), 0, 11, out prepared)
                && prepared == null && preparedLedger.Count == 1
                && preparedLedger.RevisionOf(12) == 10 && preparedLedger.RevisionOf(13) == 0
                && preparedLedger.ExpiredCount == 0, "late-conflict-discards-candidate");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }

    internal static class RecoveryCoinCausalityTests
    {
        private static int Main() { return EtgMultiplayerPlugin.RunCausalityCases(); }
    }
}
