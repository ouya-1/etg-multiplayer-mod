using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Mathf { public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); } }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot = 1;
            public Guid participantId = Guid.NewGuid(), incarnationId = Guid.NewGuid();
            public PeerHandle handle = new PeerHandle { id = 1 };
        }
        private readonly List<byte[]> sentAdoptions = new List<byte[]>(), sentSpawns = new List<byte[]>();
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sentAdoptions.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sentSpawns.Add(packet); }
        private void StartCoinFlight(uint coinId, byte slot) {
#if COIN_GRANT_CONTROL
            fixtureFlights++; worldCoins.Remove(coinId);
#endif
        }
#if !COIN_PICKUP_TEST
        private void ResetCoinPickupLatch(CurrencyPickup pickup) { fixtureLatchResets++; }
#endif
        private int fixtureLatchResets;
        private static byte[] Announce(uint token, uint minUnadopted = 0u)
        {
            byte[] packet = new byte[CoinAnnouncePacketSize];
            Array.Copy(BitConverter.GetBytes(token), 0, packet, 6, 4);
            Array.Copy(BitConverter.GetBytes((ushort)68), 0, packet, 10, 2);
            Array.Copy(BitConverter.GetBytes((ushort)5), 0, packet, 12, 2);
            Array.Copy(BitConverter.GetBytes(9UL), 0, packet, 22, 8);
            Array.Copy(BitConverter.GetBytes(2u), 0, packet, 30, 4);
            Array.Copy(BitConverter.GetBytes(minUnadopted == 0u ? token : minUnadopted), 0, packet, 34, 4);
#if COIN_NAMESPACE_WIRE
            packet[4] = MsgCoinAnnounce; packet[5] = ProtocolRevision;
            return new EtgMultiplayerPlugin().StampCoinPacket(packet);
#else
            return packet;
#endif
        }
        private static CurrencyPickup Announced(EtgMultiplayerPlugin p, uint token)
        {
            CurrencyPickup original = new GameObject().AddCurrency();
            original.PreventPickup = true;
            p.announcedCoins[token] = new AnnouncedCoin { token = token, pickup = original, pickupObjectId = 68, amount = 5 };
            return original;
        }
        private static void AdoptCases()
        {
            foreach (int mode in new[] { 0, 1, 2, 3, 4, 5 })
            {
                var p = CoinClient(); CurrencyPickup original = Announced(p, 7);
                var world = new WorldCoin { coinId = 12, revision = 3, pickupObjectId = 68, amount = 9, floor = 1, phase = CoinPhaseGrounded };
                if (mode > 0) { p.worldCoins[12] = world; p.coinTerminals.MarkGrounded(12, 3); }
                if (mode > 1) p.CreateCoinReplica(world);
                if (mode == 2) UnityEngine.Object.Destroy(world.pickup.gameObject);
                if (mode == 3) p.coinIdByObject.Clear();
                if (mode == 4) world.floor = 2;
                if (mode == 5) world.pickupObjectId = 69;
                p.HandleCoinAdopt(p.BuildCoinAdopt(7, 12, 3));
                Check(original != null && original.PreventPickup && p.announcedCoins.ContainsKey(7),
                    "pending-" + mode + "-preserves-native-and-retry");
                Check(p.lastAckState == AckNeedBaseline && p.acknowledgements == 1,
                    "pending-" + mode + "-requests-repair");
                p.HandleCoinAdopt(p.BuildCoinAdopt(7, 12, 3));
                Check(p.acknowledgements == 1, "pending-" + mode + "-throttles-repair");
                // Simulate successful replica repair through the actual constructor/registry.
                p.DestroyCoinReplica(12); world = new WorldCoin { coinId = 12, revision = 3, pickupObjectId = 68, amount = 9, floor = 1, phase = CoinPhaseGrounded };
                p.worldCoins[12] = world; p.coinTerminals.MarkGrounded(12, 3); p.CreateCoinReplica(world);
                p.HandleCoinAdopt(p.BuildCoinAdopt(7, 12, 3));
                Check(original == null && world.pickup != null && !p.announcedCoins.ContainsKey(7),
                    "pending-" + mode + "-retry-hands-off-after-repair");
            }
            var terminal = CoinClient(); CurrencyPickup old = Announced(terminal, 7);
            terminal.coinTerminals.InstallTerminal(12, CoinTerminalState.Collected, 4);
            terminal.HandleCoinAdopt(terminal.BuildCoinAdopt(7, 12, 3));
            Check(old == null && terminal.coinTerminals.IsTerminal(12) && !terminal.announcedCoins.ContainsKey(7),
                "terminal-before-adopt-consumes-only-native-duplicate");
            var reject = CoinClient(); old = Announced(reject, 7);
#if COIN_PICKUP_TEST
            old.FixtureTouch();
#endif
            reject.HandleCoinAdopt(reject.BuildCoinAdopt(7, 0, 0));
            Check(old == null && !reject.announcedCoins.ContainsKey(7),
                "explicit-rejection-retires-unaccepted-coin-without-income");
            var conflict = CoinClient(); old = Announced(conflict, 7);
            conflict.HandleCoinAdopt(conflict.BuildCoinAdopt(7, 12, 3));
            conflict.HandleCoinAdopt(conflict.BuildCoinAdopt(7, 0, 0));
            Check(old != null && old.PreventPickup && conflict.announcedCoins.ContainsKey(7),
                "accepted-pending-cannot-be-rejected-later");
            var zero = CoinClient(); old = Announced(zero, 7);
            zero.HandleCoinAdopt(zero.BuildCoinAdopt(7, 12, 0));
            Check(old != null && zero.announcedCoins.ContainsKey(7) && zero.coinTerminals.Count == 0,
                "zero-revision-is-not-a-local-allocation");
            var full = CoinClient(); old = Announced(full, 7);
            for (uint i = 100; i < 100 + CoinTerminalLedger.Capacity; i++) full.coinTerminals.MarkGrounded(i, 1);
            full.HandleCoinAdopt(full.BuildCoinAdopt(7, 12, 3));
            Check(old != null && full.announcedCoins.ContainsKey(7), "full-ledger-adopt-cannot-destroy-unreplaced-coin");
        }
        private static void AnnounceCases()
        {
            var host = CoinClient(); host.hosting = true; var peer = new Peer();
            ((CurrencyPickup)PickupObjectDatabase.source).currencyValue = 9;
            byte[] request = Announce(7); host.HandleCoinAnnounce(request, peer);
            byte[] accepted = host.sentAdoptions[host.sentAdoptions.Count - 1];
            uint id = BitConverter.ToUInt32(accepted, 10), revision = BitConverter.ToUInt32(accepted, 14);
            Check(id != 0 && host.worldCoins[id].amount == 9, "host-value-is-authoritative");
            host.FinishCoin(host.worldCoins[id], 1, 1);
            host.HandleCoinAnnounce(request, peer);
            byte[] duplicate = host.sentAdoptions[host.sentAdoptions.Count - 1];
            Check(BitConverter.ToUInt32(duplicate, 10) == id && BitConverter.ToUInt32(duplicate, 14) == revision,
                "terminal-retry-replays-original-acceptance");
            host.HandleCoinAnnounce(request, peer);
            Check(host.worldCoins.Count == 0 && host.nextCoinId == id + 1,
                "terminal-key-not-pruned-or-reminted");
            foreach (int field in new[] { 10, 12, 22, 30 }) {
                byte[] changed = (byte[])request.Clone(); changed[field] ^= 1;
                int replies = host.sentAdoptions.Count;
                host.HandleCoinAnnounce(changed, peer);
                Check(host.sentAdoptions.Count == replies && host.worldCoins.Count == 0,
                    "conflicting-retry-never-rejects-accepted-token-" + field);
            }
            request[14] = 1;
            host.HandleCoinAnnounce(request, peer);
            Check(BitConverter.ToUInt32(host.sentAdoptions[host.sentAdoptions.Count - 1], 10) == id,
                "exception-moving-native-position-keeps-receipt");
            var missing = CoinClient(); missing.hosting = true; PickupObjectDatabase.source = null;
            missing.HandleCoinAnnounce(Announce(8), peer);
            PickupObjectDatabase.source = new GameObject().AddCurrency();
            ((CurrencyPickup)PickupObjectDatabase.source).currencyValue = 5;
            missing.HandleCoinAnnounce(Announce(8), peer);
            Check(missing.worldCoins.Count == 0 && BitConverter.ToUInt32(missing.sentAdoptions[missing.sentAdoptions.Count - 1], 10) == 0,
                "rejected-receipt-cannot-later-mint-same-token");
            host.hostFloorCounter++;
            host.HandleCoinAnnounce(Announce(1u), peer);
            Check(host.announceWindows[peer.participantId].Floor == host.hostFloorCounter
                && host.announceWindows[peer.participantId].Active.Count == 1, "only-obsolete-floor-receipts-can-prune");
        }
        private static void CrossEndCases()
        {
            foreach (bool terminal in new[] { false, true }) {
                var host = CoinClient(); host.hosting = true; var peer = new Peer();
                ((CurrencyPickup)PickupObjectDatabase.source).currencyValue = 9;
                byte[] request = Announce(7); host.HandleCoinAnnounce(request, peer);
                byte[] adopt = host.sentAdoptions[0], spawn = host.sentSpawns[0];
                uint id = BitConverter.ToUInt32(adopt, 10);
                var client = CoinClient(); CurrencyPickup original = Announced(client, 7);
                client.HandleCoinAdopt(adopt);
                Check(original != null && client.announcedCoins.ContainsKey(7), "cross-" + terminal + "-adopt-before-spawn-held");
                if (terminal) {
                    host.FinishCoin(host.worldCoins[id], 1, 1);
                    client.HandleCoinBaseline(host.BuildCoinBaseline());
                } else client.HandleCoinSpawn(spawn);
                host.HandleCoinAnnounce(request, peer);
                client.HandleCoinAdopt(host.sentAdoptions[host.sentAdoptions.Count - 1]);
                Check(original == null && !client.announcedCoins.ContainsKey(7)
                    && (terminal ? client.worldCoins.Count == 0 : client.worldCoins.Count == 1),
                    "cross-" + terminal + "-actual-retry-resolves-handoff");
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                    "cross-" + terminal + "-adoption-never-credits-wallet");
                client.HandleCoinAdopt(adopt);
                Check(client.worldCoins.Count == (terminal ? 0 : 1), "cross-" + terminal + "-late-adopt-idempotent");
            }
            var same = CoinClient(); CurrencyPickup own = Announced(same, 7);
            same.worldCoins[12] = new WorldCoin { coinId = 12, revision = 3, pickupObjectId = 68, floor = 1,
                phase = CoinPhaseGrounded, pickup = own };
            same.coinTerminals.MarkGrounded(12, 3); same.coinIdByObject[own.GetInstanceID()] = 12;
            same.HandleCoinAdopt(same.BuildCoinAdopt(7, 12, 3));
            Check(own != null && !own.PreventPickup && !same.announcedCoins.ContainsKey(7),
                "exception-native-is-already-registered-replica");

            var cutHost = CoinClient(); cutHost.hosting = true;
            cutHost.coinTerminals.CompactBehindCut(50);
            var cut = CoinClient(); own = Announced(cut, 7);
            cut.HandleCoinBaseline(cutHost.BuildCoinBaseline());
            cut.HandleCoinAdopt(cut.BuildCoinAdopt(7, 12, 3));
            Check(own == null && !cut.announcedCoins.ContainsKey(7), "complete-cut-absence-resolves-compacted-terminal");
            var pendingCut = CoinClient(); own = Announced(pendingCut, 7);
            pendingCut.coinTerminals.CompactBehindCut(50);
            pendingCut.HandleCoinAdopt(pendingCut.BuildCoinAdopt(7, 12, 3));
            Check(own != null && pendingCut.announcedCoins.ContainsKey(7), "cut-without-install-cannot-consume-original");

            var full = CoinClient(); full.hosting = true; var participant = new Peer();
            PickupObjectDatabase.source = null;
            for (uint i = 1; i <= MaxActiveAnnounceWindow; i++) full.HandleCoinAnnounce(Announce(i, 1u), participant);
            Check(full.announceWindows[participant.participantId].Active.Count == MaxActiveAnnounceWindow,
                "receipt-budget-retains-all-current-floor-decisions");
            PickupObjectDatabase.source = new GameObject().AddCurrency();
            full.HandleCoinAnnounce(Announce(1, 1u), participant);
            full.HandleCoinAnnounce(Announce((uint)MaxActiveAnnounceWindow + 1u, 1u), participant);
            Check(full.worldCoins.Count == 0 && full.announceWindows[participant.participantId].Active.Count == MaxActiveAnnounceWindow,
                "receipt-budget-retry-and-overflow-never-remint");
            full.hostFloorCounter++;
            full.HandleCoinAnnounce(Announce((uint)MaxActiveAnnounceWindow + 1u), participant);
            Check(full.worldCoins.Count == 1 && full.announceWindows[participant.participantId].Active.Count == 1, "new-floor-reclaims-receipt-budget");
            var other = new Peer();
            full.HandleCoinAnnounce(Announce((uint)MaxActiveAnnounceWindow + 1u), other);
            Check(full.worldCoins.Count == 2, "participant-token-is-not-global");
            other.incarnationId = Guid.NewGuid();
            full.HandleCoinAnnounce(Announce((uint)MaxActiveAnnounceWindow + 1u), other);
            Check(full.worldCoins.Count == 3, "replacement-incarnation-has-separate-token");
        }
        internal static int RunAdoptCases()
        {
            AdoptCases(); AnnounceCases(); CrossEndCases();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class RecoveryCoinAdoptTests { private static int Main() { return EtgMultiplayerPlugin.RunAdoptCases(); } }
}
