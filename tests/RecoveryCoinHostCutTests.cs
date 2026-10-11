using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin CutHost(int live, int peers)
        {
            var host = CoinClient(); host.hosting = true;
            for (uint id = 1; id <= CoinTerminalLedger.Capacity; id++)
            {
                if (id <= live)
                {
                    host.coinTerminals.MarkGrounded(id, id);
                    var pickup = new GameObject().AddCurrency();
                    host.worldCoins[id] = new WorldCoin { coinId = id, revision = id, floor = 1,
                        amount = 5, pickupObjectId = 68, phase = CoinPhaseGrounded, pickup = pickup };
                    host.coinIdByObject[pickup.GetInstanceID()] = id;
                }
                else host.coinTerminals.InstallTerminal(id, CoinTerminalState.Expired, id);
            }
            host.nextCoinId = 5000;
            for (int slot = 1; slot <= peers; slot++) host.fixturePeers[slot] = new Peer {
                assignedSlot = slot, handle = new PeerHandle { id = slot },
                incarnationId = Guid.NewGuid(), participantId = Guid.NewGuid() };
            return host;
        }

        private static void DrainCut(EtgMultiplayerPlugin host, float start)
        {
            for (int i = 0; i < 90; i++) host.TickCoinBaselineTransfers(start + i);
        }

        internal static int RunHostCutCases()
        {
            var host = CutHost(2, 3);
            host.HostAnnounceCoinRemoval(4096);
            byte[] originalRemove = host.sentSpawns[host.sentSpawns.Count - 1];
            object survivor = host.worldCoins[1].pickup;
            host.QueueCoinBaseline(host.fixturePeers[1]);
            Check(host.coinTerminals.CutRevision == 4096 && host.coinTerminals.Count == 2,
                "requested-complete-cut-reclaims-terminal-capacity");
            Check(host.worldCoins.Count == 2 && ReferenceEquals(survivor, host.worldCoins[1].pickup)
                && host.coinTerminals.RevisionOf(1) == 1, "cut-keeps-explicit-grounded-native-identity");
            Check(host.coinBaselineDeliveries.Count == 3, "cut-queues-all-connected-peers");
            host.ExecuteRemovalRetryBlock(1);
            byte[] resent = host.sentSpawns[host.sentSpawns.Count - 1];
            Check(Convert.ToBase64String(originalRemove) == Convert.ToBase64String(resent)
                && BitConverter.ToUInt32(resent, 11) == 4096, "remove-retry-retains-authoritative-revision-after-cut");
            host.HostAnnounceCoinRemoval(4096);
            Check(Convert.ToBase64String(originalRemove) == Convert.ToBase64String(host.sentSpawns[host.sentSpawns.Count - 1])
                && host.coinRemoveResends[4096].until == 2.4f, "repeated-remove-after-cut-keeps-original-packet-and-expiry");
            host.ExecuteRemovalRetryBlock(3);
            Check(host.coinRemoveResends.Count == 0, "remove-retry-retains-expiry-bound");
            int sent = host.sentSpawns.Count;
            host.HostAnnounceCoinRemoval(4096);
            Check(host.sentSpawns.Count == sent && host.coinRemoveResends.Count == 0,
                "retired-remove-without-receipt-cannot-publish-zero-revision");
            host.fixtureBlockedSlot = 2; host.TickCoinBaselineTransfers(1);
            Check(host.coinBaselineDeliveries.ContainsKey(2) && host.coinBaselineDeliveries[2].cursor == 0
                && host.coinBaselineDeliveries.ContainsKey(3) && host.coinBaselineDeliveries[3].cursor == 1,
                "cut-snapshot-backpressure-does-not-starve-other-peer");
            host.fixtureBlockedSlot = 0; DrainCut(host, 2);
            Check(host.fixturePackets.ContainsKey(2) && host.fixturePackets.ContainsKey(3)
                && host.coinBaselineDeliveries.Count == 0, "cut-delivery-bounded-pass-all-peers");
            var client = CoinClient();
            List<byte[]> packets = host.fixturePackets[1];
            for (int i = packets.Count - 1; i >= 1; i--) client.HandleCoinBaselineChunk(Inner(packets[i]));
            Check(client.coinTerminals.CutRevision == 0 && !client.liveCoinsInstalled,
                "lost-first-chunk-never-applies-cut");
            client.HandleCoinBaselineChunk(Inner(packets[0]));
            Check(client.liveCoinsInstalled && client.coinTerminals.CutRevision == 4096
                && client.worldCoins.Count == 2, "complete-cut-installs-explicit-live-survivors");
            var stale = new WorldCoin { coinId = 4000, revision = 4000, amount = 5, pickupObjectId = 68, floor = 1 };
            client.HandleCoinSpawn(host.BuildCoinSpawn(stale));
            Check(!client.worldCoins.ContainsKey(4000), "late-precut-spawn-cannot-resurrect");
            client.HandleCoinRemove(originalRemove);
            Check(client.coinTerminals.Count == 2, "late-precut-remove-cannot-recreate-terminal");
            var fresh = new WorldCoin { coinId = 6000, revision = 4097, amount = 5, pickupObjectId = 68, floor = 1 };
            client.HandleCoinSpawn(host.BuildCoinSpawn(fresh));
            Check(client.worldCoins.ContainsKey(6000), "exception-postcut-spawn-materializes");

            host = CutHost(0, 2);
            // An older in-flight snapshot must be superseded when reclamation advances the cut.
            byte[] old = host.BuildCoinBaseline();
            host.coinBaselineSequence = 7;
            host.coinBaselineDeliveries[2] = new CoinBaselineDelivery {
                peer = host.fixturePeers[2], incarnation = host.fixturePeers[2].incarnationId,
                epoch = host.sessionEpoch, wire = host.wireSessionId, cursor = 1,
                snapshot = new CoinBaselineWire.Snapshot(old, 7, 1, 4096) };
            host.QueueCoinBaseline(host.fixturePeers[2]);
            Check(host.coinTerminals.Count == 0 && host.coinBaselineDeliveries.Count == 2
                && host.coinBaselineDeliveries[2].snapshot.sequence > 7 && host.coinBaselineDeliveries[2].cursor == 0,
                "cut-supersedes-older-partial-snapshot-for-requesting-peer");
            ulong sequence = host.coinBaselineSequence;
            host.TickCoinBaselineTransfers(1); host.QueueCoinBaseline(host.fixturePeers[2]);
            Check(host.coinBaselineSequence == sequence && host.coinBaselineDeliveries[2].cursor == 1,
                "exception-repeat-request-does-not-restart-current-cut");

            foreach (int peers in new[] { 0, 2 })
            {
                host = CutHost(0, peers);
                var native = new GameObject().AddCurrency(); native.currencyValue = 5;
                host.RegisterHostWorldCoin(native, new Vector2(2, 3));
                uint id;
                Check(host.coinIdByObject.TryGetValue(native.GetInstanceID(), out id) && id == 5000
                    && host.coinTerminals.RevisionOf(id) == 4097 && host.coinTerminals.Count == 1,
                    "native-admission-reclaims-before-allocation-peers-" + peers);
                Check(host.coinBaselineDeliveries.Count == peers && host.nextCoinId == 5001,
                    "native-admission-publishes-cut-without-consuming-extra-identity-peers-" + peers);
            }
            host = CutHost(0, 2);
            ((CurrencyPickup)PickupObjectDatabase.source).currencyValue = 5;
            host.HandleCoinAnnounce(Announce(7), host.fixturePeers[1]);
            byte[] reply = host.sentAdoptions[host.sentAdoptions.Count - 1];
            Check(BitConverter.ToUInt32(reply, 10) == 5000 && host.worldCoins.ContainsKey(5000)
                && host.coinTerminals.RevisionOf(5000) == 4097, "announcement-admission-reclaims-before-allocation");
            host.HandleCoinAnnounce(Announce(7), host.fixturePeers[1]);
            Check(host.nextCoinId == 5001 && host.worldCoins.Count == 1, "announcement-retry-after-cut-never-remints");

            foreach (int invalid in new[] { 0, 1, 2, 3, 4 })
            {
                host = CutHost(1, 1);
                if (invalid == 0) host.worldCoins[1].revision = 2;
                if (invalid == 1) host.worldCoins[1].floor = 2;
                if (invalid == 2) host.worldCoins[1].position = new Vector2(float.NaN, 0);
                if (invalid == 3) host.worldCoins.Remove(1);
                if (invalid == 4) host.coinBaselineSequence = ulong.MaxValue;
                host.QueueCoinBaseline(host.fixturePeers[1]);
                Check(host.coinTerminals.CutRevision == 0 && host.coinTerminals.Count == CoinTerminalLedger.Capacity,
                    "invalid-complete-proof-" + invalid + "-cannot-reclaim");
            }
            host = CutHost(0, 1); host.hosting = false;
            host.QueueCoinBaseline(host.fixturePeers[1]);
            Check(host.coinTerminals.CutRevision == 0 && host.coinBaselineDeliveries.Count == 0,
                "exception-client-cannot-produce-cut");
            host = CutHost(0, 1); host.sessionStarted = false;
            host.QueueCoinBaseline(host.fixturePeers[1]);
            Check(host.coinTerminals.CutRevision == 0, "exception-stopped-session-cannot-produce-cut");
            host = CutHost(0, 1);
            host.coinTerminals.InstallTerminal(4096, CoinTerminalState.Expired, 4096);
            host.QueueCoinBaseline(host.fixturePeers[1]); DrainCut(host, 1);
            host.coinTerminals.MarkGrounded(7000, 0);
            Check(host.coinTerminals.RevisionOf(7000) == 4097, "reclaimed-cut-never-restarts-revision-counter");
            host = CoinClient(); host.hosting = true; host.nextCoinId = uint.MaxValue;
            var last = new GameObject().AddCurrency();
            host.RegisterHostWorldCoin(last, new Vector2());
            var overflow = new GameObject().AddCurrency();
            host.RegisterHostWorldCoin(overflow, new Vector2());
            Check(host.coinIdByObject.ContainsKey(last.GetInstanceID()) && host.nextCoinId == 0u
                && !host.coinIdByObject.ContainsKey(overflow.GetInstanceID()) && host.worldCoins.Count == 1,
                "native-id-exhaustion-never-wraps-or-replaces");
            host = CoinClient(); host.hosting = true; host.nextCoinId = uint.MaxValue;
            var peer = new Peer { assignedSlot = 1, handle = new PeerHandle { id = 1 },
                participantId = Guid.NewGuid(), incarnationId = Guid.NewGuid() };
            host.fixturePeers[1] = peer;
            host.HandleCoinAnnounce(Announce(21), peer);
            host.HandleCoinAnnounce(Announce(22), peer);
            Check(host.worldCoins.ContainsKey(uint.MaxValue) && host.nextCoinId == 0u
                && host.worldCoins.Count == 1 && BitConverter.ToUInt32(host.sentAdoptions[1], 10) == 0u,
                "announcement-id-exhaustion-never-wraps-or-replaces");
            host = CutHost(1, 1); host.worldCoins.Remove(1);
            var refused = new GameObject().AddCurrency();
            host.RegisterHostWorldCoin(refused, new Vector2());
            Check(host.nextCoinId == 5000 && !host.coinIdByObject.ContainsKey(refused.GetInstanceID()),
                "native-refusal-does-not-consume-identity");
            host.HandleCoinAnnounce(Announce(23), host.fixturePeers[1]);
            Check(host.nextCoinId == 5000 && BitConverter.ToUInt32(host.sentAdoptions[0], 10) == 0u,
                "announcement-refusal-does-not-consume-identity");
            // An exhausted revision counter is independent of reclaimed storage.
            var exhausted = CoinClient(); exhausted.hosting = true;
            exhausted.coinTerminals.MarkGrounded(1, uint.MaxValue);
            exhausted.nextCoinId = 2;
            exhausted.RegisterHostWorldCoin(new GameObject().AddCurrency(), new Vector2());
            Check(exhausted.nextCoinId == 2 && exhausted.worldCoins.Count == 0,
                "revision-refusal-does-not-consume-identity");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class RecoveryCoinHostCutTests
    {
        private static int Main() { return EtgMultiplayerPlugin.RunHostCutCases(); }
    }
}
