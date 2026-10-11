using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static byte[] CapacityPayload(EtgMultiplayerPlugin p, uint cut, uint liveId,
            uint terminalId, uint terminalRevision)
        {
            int liveOffset = 46 + (terminalId == 0 ? 0 : CoinBaselineTerminalSize);
            byte[] packet = new byte[liveOffset + (liveId == 0 ? 0 : CoinBaselineCoinSize)];
            BitConverter.GetBytes(Magic).CopyTo(packet, 0);
            packet[4] = MsgCoinBaseline; packet[5] = ProtocolRevision;
            p.IncomeBranch().ToByteArray().CopyTo(packet, 6);
            BitConverter.GetBytes(7UL).CopyTo(packet, 22);
            BitConverter.GetBytes(50L).CopyTo(packet, 30);
            BitConverter.GetBytes(cut).CopyTo(packet, 38);
            if (terminalId != 0) {
                BitConverter.GetBytes((ushort)1).CopyTo(packet, 42);
                BitConverter.GetBytes(terminalId).CopyTo(packet, 44);
                BitConverter.GetBytes(terminalRevision).CopyTo(packet, 48);
                packet[52] = CoinTerminalState.Expired;
            }
            if (liveId != 0) {
                BitConverter.GetBytes((ushort)1).CopyTo(packet, liveOffset - 2);
                CoinPacket(liveId, 1).CopyTo(packet, liveOffset);
            }
#if COIN_NAMESPACE_WIRE
            return p.StampCoinPacket(packet);
#else
            return packet;
#endif
        }

        private static void CapacityReceive(EtgMultiplayerPlugin p, byte[] payload, ulong sequence, uint frontier)
        {
            var snapshot = new CoinBaselineWire.Snapshot(payload, sequence, 1, frontier);
            for (int i = snapshot.Count - 1; i >= 0; i--) p.HandleCoinBaselineChunk(snapshot.Packet(i));
            p.TickRecoveryBarrier();
        }

        private static void Saturate(EtgMultiplayerPlugin p, bool terminal)
        {
            for (uint i = 1; i <= CoinTerminalLedger.Capacity; i++)
                if (terminal) p.coinTerminals.InstallTerminal(1000 + i, CoinTerminalState.Expired, i);
                else p.coinTerminals.MarkGrounded(1000 + i, i);
        }

        internal static int RunCapacityCases()
        {
            foreach (bool terminal in new[] { false, true })
            foreach (bool live in new[] { false, true })
            {
                var p = CoinClient(); Saturate(p, terminal);
                byte[] payload = CapacityPayload(p, 4096, live ? 12u : 0u, live ? 0u : 12u, 4097);
                CapacityReceive(p, payload, 1, 4097);
                string name = "full-" + terminal + "-live-" + live;
                Check(p.liveCoinsInstalled && p.recoveryReadiness.GameplayAllowed
                    && p.coinTerminals.Count == 1 && p.coinTerminals.CutRevision == 4096,
                    name + "-reclaims-before-admission");
                Check(live ? p.worldCoins.ContainsKey(12) && p.worldCoins[12].pickup != null
                    : p.coinTerminals.IsTerminal(12) && p.coinTerminals.RevisionOf(12) == 4097,
                    name + "-installs-exact-member");
                CapacityReceive(p, payload, 2, 4097);
                Check(p.liveCoinsInstalled && p.coinTerminals.Count == 1
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133
                    && SpawnManager.calls == (live ? 1 : 0), name + "-repeat-no-credit-or-allocation");
            }
            var covered = CoinClient(); Saturate(covered, true);
            CapacityReceive(covered, CapacityPayload(covered, 4097, 0, 12, 4097), 1, 4097);
            Check(covered.liveCoinsInstalled && covered.coinTerminals.Count == 0
                && covered.coinTerminals.CutRevision == 4097, "incoming-terminal-already-covered-needs-no-slot");
            var future = CoinClient(); Saturate(future, false);
            CapacityReceive(future, CapacityPayload(future, 4095, 12, 0, 0), 1, 4095);
            Check(future.liveCoinsInstalled && future.coinTerminals.Count == 2
                && future.coinTerminals.RevisionOf(5096) == 4096,
                "exception-post-frontier-grounded-record-survives");
            var noProof = CoinClient(); Saturate(noProof, false);
            noProof.HandleCoinBaseline(CapacityPayload(noProof, 0, 12, 0, 0));
            Check(!noProof.liveCoinsInstalled && noProof.coinTerminals.Count == CoinTerminalLedger.Capacity
                && noProof.coinTerminals.RevisionOf(1001) == 1, "exception-no-frontier-cannot-retire-grounded");
            CapacityReceive(noProof, CapacityPayload(noProof, 0, 12, 0, 0), 1, 4096);
            Check(!noProof.liveCoinsInstalled && noProof.coinTerminals.Count == CoinTerminalLedger.Capacity
                && noProof.coinTerminals.RevisionOf(1001) == 1, "exception-frontier-alone-cannot-retire-grounded");
            var aboveCut = CoinClient(); Saturate(aboveCut, true);
            CapacityReceive(aboveCut, CapacityPayload(aboveCut, 4095, 12, 0, 0), 1, 4096);
            Check(aboveCut.liveCoinsInstalled && aboveCut.coinTerminals.Count == 2
                && aboveCut.coinTerminals.IsTerminal(5096), "exception-terminal-above-cut-survives");
            var survivor = CoinClient(); survivor.InstallCoinPacket(CoinPacket(12, 1));
            object copy = survivor.worldCoins[12].pickup;
            CapacityReceive(survivor, CapacityPayload(survivor, 4096, 12, 0, 0), 1, 4096);
            Check(survivor.liveCoinsInstalled && survivor.coinTerminals.RevisionOf(12) == 1
                && ReferenceEquals(copy, survivor.worldCoins[12].pickup), "exception-explicit-live-below-cut-survives");
            var staleLive = CoinClient();
            staleLive.coinTerminals.InstallTerminal(12, CoinTerminalState.Expired, 2);
            CapacityReceive(staleLive, CapacityPayload(staleLive, 2, 12, 0, 0), 1, 2);
            Check(staleLive.liveCoinsInstalled && staleLive.worldCoins.Count == 0 && SpawnManager.calls == 0,
                "compaction-cannot-revive-same-snapshot-live-row");
            foreach (int invalid in new[] { 0, 1, 2 })
            {
                var p = CoinClient(); Saturate(p, true);
                byte[] payload = CapacityPayload(p, 4096, 0, 1001, 1);
                if (invalid == 0) payload[52] = CoinTerminalState.Collected;
                if (invalid == 1) BitConverter.GetBytes(2u).CopyTo(payload, 48);
                if (invalid == 2) payload[52] = 255;
                CapacityReceive(p, payload, 1, 4096);
                Check(!p.liveCoinsInstalled && !p.recoveryReadiness.GameplayAllowed
                    && p.coinTerminals.Count == CoinTerminalLedger.Capacity && p.coinTerminals.CutRevision == 0
                    && p.coinTerminals.RevisionOf(1001) == 1, "invalid-" + invalid + "-no-destructive-reclamation");
                Check(p.wallet.InMemoryAppliedCommit == 0 && !p.incomePersistPending
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                    "invalid-" + invalid + "-no-wallet-before-validation");
            }
            var max = CoinClient();
            CapacityReceive(max, CapacityPayload(max, uint.MaxValue, 0, 0, 0), 1, uint.MaxValue);
            Check(max.liveCoinsInstalled && !max.coinTerminals.MarkGrounded(12, 0),
                "exhausted-cut-cannot-restart-local-counter");
            var boundary = CoinClient(); Saturate(boundary, true);
            CapacityReceive(boundary, CapacityPayload(boundary, 4096, 12, 0, 0), 1, 100);
            Check(!boundary.liveCoinsInstalled && boundary.coinTerminals.CutRevision == 0
                && boundary.coinTerminals.Count == CoinTerminalLedger.Capacity,
                "cut-beyond-complete-frontier-is-invalid");
            var loss = CoinClient(); Saturate(loss, true);
            byte[] large = new byte[46 + 65 * CoinBaselineCoinSize];
            Array.Copy(CapacityPayload(loss, 4096, 0, 0, 0), large, 46);
            BitConverter.GetBytes((ushort)65).CopyTo(large, 44);
            for (uint i = 1; i <= 65; i++) CoinPacket(i, 1).CopyTo(large, 46 + (i - 1) * CoinBaselineCoinSize);
#if COIN_NAMESPACE_WIRE
            large = loss.StampCoinPacket(large);
#endif
            var wire = new CoinBaselineWire.Snapshot(large, 1, 1, 4096);
            loss.HandleCoinBaselineChunk(wire.Packet(0));
            Check(loss.coinTerminals.CutRevision == 0 && loss.coinTerminals.Count == CoinTerminalLedger.Capacity
                && loss.worldCoins.Count == 0, "incomplete-snapshot-never-reclaims");
            CapacityReceive(loss, large, 2, 4096);
            Check(loss.liveCoinsInstalled && loss.worldCoins.Count == 65 && loss.coinTerminals.Count == 65,
                "complete-retry-reclaims-after-loss");
            foreach (int mode in new[] { 0, 1, 2 })
            {
                var p = CoinClient();
                byte[] single = CapacityPayload(p, 0, 0, 12, 10);
                byte[] pair = new byte[46 + 2 * CoinBaselineTerminalSize];
                Array.Copy(single, pair, 53);
                BitConverter.GetBytes((ushort)2).CopyTo(pair, 42);
                Array.Copy(single, 44, pair, 53, 9);
                if (mode == 1) pair[61] = CoinTerminalState.Collected;
                if (mode == 2) BitConverter.GetBytes(11u).CopyTo(pair, 57);
#if COIN_NAMESPACE_WIRE
                pair = p.StampCoinPacket(pair);
#endif
                CapacityReceive(p, pair, 1, 11);
                Check(mode == 0 ? p.liveCoinsInstalled && p.coinTerminals.Count == 1
                    : !p.liveCoinsInstalled && p.coinTerminals.Count == 0
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                    "terminal-prefix-duplicate-" + mode + "-atomic");
            }
            var allocation = CoinClient(); Saturate(allocation, true); SpawnManager.mode = 1;
            byte[] repair = CapacityPayload(allocation, 4096, 12, 0, 0);
            CapacityReceive(allocation, repair, 1, 4096);
            Check(!allocation.liveCoinsInstalled && !allocation.recoveryReadiness.GameplayAllowed
                && allocation.coinTerminals.Count == 1 && allocation.coinTerminals.RevisionOf(12) == 1,
                "native-allocation-failure-retains-admission-not-ready");
            SpawnManager.mode = 0;
            CapacityReceive(allocation, repair, 2, 4096);
            Check(allocation.liveCoinsInstalled && allocation.worldCoins[12].pickup != null
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                "native-allocation-retry-no-recredit");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class RecoveryCoinCapacityTests
    {
        private static int Main() { return EtgMultiplayerPlugin.RunCapacityCases(); }
    }
}
