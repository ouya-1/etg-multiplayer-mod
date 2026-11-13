using System;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static ulong NamespaceOf(EtgMultiplayerPlugin p)
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("coinNamespace",
                BindingFlags.NonPublic | BindingFlags.Instance);
            return field == null ? 1UL : (ulong)field.GetValue(p);
        }
        private static bool Rollover(EtgMultiplayerPlugin p)
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("TryRolloverHostCoins",
                BindingFlags.NonPublic | BindingFlags.Instance);
            return method != null && (bool)method.Invoke(p, null);
        }
        private static void ExhaustNamespace(EtgMultiplayerPlugin p)
        {
            p.coinTerminals.InstallTerminal(9000, CoinTerminalState.Expired, uint.MaxValue);
        }
        private static void DeliverNamespace(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, float now)
        {
            host.QueueCoinBaseline(host.fixturePeers[1]);
            for (int i = 0; i < 80 && host.coinBaselineDeliveries.Count != 0; i++)
                host.TickCoinBaselineTransfers(now + i);
            System.Collections.Generic.List<byte[]> packets;
            if (!host.fixturePackets.TryGetValue(1, out packets)) return;
            for (int i = packets.Count - 1; i >= 0; i--) client.HandleCoinBaselineChunk(Inner(packets[i]));
            packets.Clear();
            client.TickRecoveryBarrier();
        }
        private static void NamespaceReceiptCases()
        {
            var host = PickupHost(); var coin = ExpiryCoin(host); var peer = ExpiryPeer(host);
            host.GrantTeamIncome(coin, 0, 0, default(PeerHandle));
            byte[] grant = host.fixtureGrants.Count == 0 ? null : host.fixtureGrants[0];
            Check(grant != null && host.incomeLedger.CommitSeq == 1, "control-real-grant-before-rollover");
            ExhaustNamespace(host); Rollover(host);
            var client = CoinClient(); DeliverNamespace(host, client, 1);
            int money = GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency;
            int acks = client.acknowledgements;
            if (grant != null) { client.HandleCoinGrant(grant); client.HandleCoinGrant(grant); }
            Check(NamespaceOf(client) == 2 && money == 88
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == money
                && client.acknowledgements == acks + 2 && client.coinTerminals.Count == 0,
                "covered-old-grant-acks-without-terminal-or-wallet-replay");
            Check(grant != null && BitConverter.ToUInt64(grant, grant.Length - 8) == 1,
                "cached-old-grant-keeps-original-namespace");
            client.wallet.Reset(client.participantId, client.IncomeBranch());
            if (grant != null) client.HandleCoinGrant(grant);
            Check(!client.incomeBaselineInstalled && client.lastAckState == AckNeedBaseline
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == money,
                "uncovered-old-grant-requests-repair-without-credit");

            host = PickupHost(); peer = ExpiryPeer(host); client = CoinClient();
            var original = Announced(client, 7);
            byte[] request = client.BuildCoinAnnounce(client.announcedCoins[7], original);
            host.HandleCoinAnnounce(request, peer);
            byte[] reply = host.sentAdoptions.Count == 0 ? null : host.sentAdoptions[0];
            uint id = reply == null ? 0u : BitConverter.ToUInt32(reply, 10);
            Check(id != 0 && host.worldCoins.ContainsKey(id), "control-announcement-accepted");
            if (reply != null) client.HandleCoinAdopt(reply);
            if (host.worldCoins.ContainsKey(id)) host.FinishCoin(host.worldCoins[id], 0, 0);
            ExhaustNamespace(host); Rollover(host);
            uint next = host.nextCoinId;
            host.HandleCoinAnnounce(request, peer);
            Check(NamespaceOf(host) == 2 && host.nextCoinId == next && host.worldCoins.Count == 0,
                "old-announcement-cannot-remint-in-new-namespace");
            DeliverNamespace(host, client, 10);
            if (client.announcedCoins.ContainsKey(7))
            {
                request = client.BuildCoinAnnounce(client.announcedCoins[7], original);
                host.HandleCoinAnnounce(request, peer);
                if (host.sentAdoptions.Count > 0)
                    client.HandleCoinAdopt(host.sentAdoptions[host.sentAdoptions.Count - 1]);
            }
            Check(NamespaceOf(client) == 2 && original == null && !client.announcedCoins.ContainsKey(7)
                && host.nextCoinId == next && host.worldCoins.Count == 0,
                "new-namespace-announcement-retry-settles-retired-receipt");

            host = PickupHost(); peer = ExpiryPeer(host);
            for (int i = 0; i < 70; i++) ExpiryCoin(host);
            host.QueueCoinBaseline(peer);
            ulong previous = host.coinBaselineSequence;
            for (int slot = 2; slot <= 3; slot++)
            {
                host.fixturePeers[slot] = new Peer { assignedSlot = slot,
                    handle = new PeerHandle { id = slot } };
                host.QueueCoinBaseline(host.fixturePeers[slot]);
            }
            ExhaustNamespace(host); Rollover(host);
            Check(NamespaceOf(host) == 2 && host.coinBaselineDeliveries.Count == 3
                && host.coinBaselineDeliveries[1].snapshot.sequence > previous
                && ReferenceEquals(host.coinBaselineDeliveries[1].snapshot, host.coinBaselineDeliveries[3].snapshot),
                "rollover-supersedes-all-peers-with-one-immutable-snapshot");
            client = CoinClient();
            host.fixtureBlockedSlot = 1; host.TickCoinBaselineTransfers(1);
            Check(host.coinBaselineDeliveries[1].cursor == 0 && host.coinBaselineDeliveries[2].cursor == 1,
                "rollover-snapshot-backpressure-is-per-peer");
            host.fixtureBlockedSlot = 0;
            for (int i = 0; i < 10; i++) host.TickCoinBaselineTransfers(i + 2);
            var packets = host.fixturePackets[1];
            for (int i = packets.Count - 1; i >= 1; i--) client.HandleCoinBaselineChunk(Inner(packets[i]));
            Check(NamespaceOf(client) == 1 && client.worldCoins.Count == 0 && !client.liveCoinsInstalled,
                "partial-new-namespace-never-installs-prefix");
            client.HandleCoinBaselineChunk(Inner(packets[0])); client.TickRecoveryBarrier();
            Check(NamespaceOf(client) == 2 && client.worldCoins.Count == 70 && client.liveCoinsInstalled,
                "reverse-order-complete-namespace-installs-all-live-coins");

            MethodInfo validator = typeof(EtgMultiplayerPlugin).GetMethod("IsCompleteCoinPacket",
                BindingFlags.Static | BindingFlags.NonPublic);
            byte[] spawn = host.BuildCoinSpawn(host.worldCoins[1]);
            Check(validator != null && (bool)validator.Invoke(null, new object[] { spawn, CoinSpawnPacketSize })
                && spawn.Length == CoinSpawnPacketSize + 8, "wire-current-namespace-exact-size");
            foreach (int fault in new[] { 0, 1, 2, 3 })
            {
                byte[] bad = (byte[])spawn.Clone();
                if (fault == 0) bad[5]--;
                if (fault == 1) Array.Resize(ref bad, bad.Length - 1);
                if (fault == 2) Array.Resize(ref bad, bad.Length + 1);
                if (fault == 3) Array.Clear(bad, bad.Length - 8, 8);
                Check(validator != null && !(bool)validator.Invoke(null, new object[] { bad, CoinSpawnPacketSize }),
                    "wire-rejects-old-short-long-zero-" + fault);
            }
            byte[] baseline = host.BuildCoinBaseline();
            baseline[5]--;
            Check(!CoinBaselineWire.ValidPayload(baseline), "wire-baseline-rejects-old-protocol");
        }
        private static void NamespaceEntryCases()
        {
            foreach (int entry in new[] { 0, 1, 2, 3, 4 })
            {
                var host = PickupHost(); var coin = ExpiryCoin(host); var peer = ExpiryPeer(host);
                ExhaustNamespace(host);
                uint next = host.nextCoinId;
                if (entry == 0) host.QueueCoinBaseline(peer);
                if (entry == 1) host.TickCoinBaselineTransfers(1);
                if (entry == 2) host.GrantTeamIncome(coin, 0, 0, default(PeerHandle));
                if (entry == 3) host.RegisterHostWorldCoin(NativeCoin(), new Vector2(2, 3));
                if (entry == 4)
                {
                    var source = CoinClient(); var native = Announced(source, 7);
                    host.HandleCoinAnnounce(source.BuildCoinAnnounce(source.announcedCoins[7], native), peer);
                }
                Check(NamespaceOf(host) == 2 && host.coinTerminals.CutRevision == 1,
                    "actual-entry-" + entry + "-recovers-exhaustion");
                Check(entry == 2
                    ? host.incomeLedger.CommitSeq == 1 && host.coinTerminals.IsTerminal(coin.coinId)
                    : host.incomeLedger.CommitSeq == 0 && host.worldCoins.ContainsKey(coin.coinId)
                        && host.nextCoinId == next + (entry >= 3 ? 1u : 0u),
                    "actual-entry-" + entry + "-preserves-operation");
            }
            var pending = PickupHost(); var expired = ExpiryCoin(pending); ExpiryPeer(pending);
            ExhaustNamespace(pending); UnityEngine.Object.Destroy(expired.pickup.gameObject);
            pending.ExecuteExpiryScan(1); pending.hostFloorCounter = 2;
            pending.TickCoinBaselineTransfers(2);
            Check(NamespaceOf(pending) == 2 && pending.pendingCoinExpirations.Count == 0
                && pending.worldCoins.Count == 0 && pending.incomeLedger.CommitSeq == 0,
                "actual-transfer-tick-recovers-prior-floor-expiry");

            var hostForRetry = PickupHost(); ExpiryCoin(hostForRetry); ExpiryPeer(hostForRetry);
            ExhaustNamespace(hostForRetry); hostForRetry.QueueCoinBaseline(hostForRetry.fixturePeers[1]);
            var client = CoinClient(); PickupObjectDatabase.source = null;
            DeliverNamespace(hostForRetry, client, 1);
            Check(NamespaceOf(client) == 2 && !client.liveCoinsInstalled && !client.incomeBaselineInstalled,
                "replacement-native-failure-never-readies");
            PickupObjectDatabase.source = new GameObject().AddCurrency();
            DeliverNamespace(hostForRetry, client, 100);
            Check(NamespaceOf(client) == 2 && client.liveCoinsInstalled && client.worldCoins.Count == 1,
                "replacement-native-retry-completes-same-namespace");

            var retiredHost = PickupHost(); ExpiryCoin(retiredHost);
            var retired = ExpiryCoin(retiredHost); ExpiryPeer(retiredHost);
            byte[] lateSpawn = retiredHost.BuildCoinSpawn(retired);
            client = CoinClient(); client.HandleCoinBaseline(retiredHost.BuildCoinBaseline());
            retiredHost.FinishCoin(retired, 0, 0);
            ExhaustNamespace(retiredHost); retiredHost.QueueCoinBaseline(retiredHost.fixturePeers[1]);
            DeliverNamespace(retiredHost, client, 1);
            Check(NamespaceOf(client) == 2 && !client.worldCoins.ContainsKey(retired.coinId)
                && client.coinTerminals.RevisionOf(retired.coinId) == 0,
                "replacement-retires-absent-old-namespace-state");
            client.HandleCoinSpawn(lateSpawn);
            Check(NamespaceOf(client) == 2 && !client.worldCoins.ContainsKey(retired.coinId)
                && client.coinTerminals.RevisionOf(retired.coinId) == 0,
                "late-old-spawn-above-new-cut-cannot-resurrect");
        }
        internal static int RunNamespaceCases()
        {
            var host = PickupHost(); var coin = ExpiryCoin(host); uint id = coin.coinId;
            var native = coin.pickup; var peer = ExpiryPeer(host);
            byte[] oldSpawn = host.BuildCoinSpawn(coin);
            byte[] oldRemove = host.BuildCoinRemove(id, coin.revision + 1, CoinTerminalState.Expired);
            byte[] oldBaseline = host.BuildCoinBaseline();
            var client = CoinClient();
            client.HandleCoinBaseline(oldBaseline); client.TickRecoveryBarrier();
            WorldCoin replica; client.worldCoins.TryGetValue(id, out replica);
            object originalReplica = replica == null ? null : replica.pickup;
            Check(originalReplica != null, "control-initial-baseline-materializes");
            Guid branch = host.IncomeBranch();
            host.incomeLedger.CommitSeq = 7; host.incomeLedger.TotalCommitted = 50;
            host.pendingIncomeCommits[7] = new PendingIncomeCommit { commitSeq = 7, packet = new byte[] { 17 } };
            ExhaustNamespace(host);
            Check(Rollover(host), "exhausted-authority-rolls-over");
            Check(NamespaceOf(host) == 2 && host.coinTerminals.CutRevision == 1
                && host.coinTerminals.RevisionOf(id) == 2 && host.worldCoins[id].revision == 2,
                "rollover-live-revision-is-above-retired-cut");
            Check(ReferenceEquals(host.worldCoins[id].pickup, native) && native != null
                && host.coinIdByObject[native.GetInstanceID()] == id,
                "rollover-preserves-live-native-owner");
            Check(host.IncomeBranch() == branch && host.incomeLedger.CommitSeq == 7
                && host.incomeLedger.TotalCommitted == 50 && host.pendingIncomeCommits[7].packet[0] == 17,
                "rollover-preserves-income-and-pending-delivery");
            Check(!Rollover(host) && NamespaceOf(host) == 2, "ordinary-revision-does-not-roll");
            byte[] newSpawn = host.BuildCoinSpawn(host.worldCoins[id]);
            client.HandleCoinSpawn(newSpawn);
            Check(!client.incomeBaselineInstalled && !client.liveCoinsInstalled
                && NamespaceOf(client) == 1, "future-event-requires-complete-baseline");
            DeliverNamespace(host, client, 1);
            client.worldCoins.TryGetValue(id, out replica);
            Check(NamespaceOf(client) == 2 && replica != null && replica.revision == 2
                && ReferenceEquals(originalReplica, replica.pickup) && client.liveCoinsInstalled,
                "complete-baseline-installs-namespace-and-retains-replica");
            int money = GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency;
            Check(client.wallet.InMemoryAppliedCommit == 7 && client.wallet.InMemoryAppliedEarned == 50
                && money == 133, "replacement-baseline-applies-only-income-delta");
            client.HandleCoinRemove(oldRemove); client.HandleCoinSpawn(oldSpawn);
            client.HandleCoinBaseline(oldBaseline);
            Check(client.worldCoins.ContainsKey(id) && NamespaceOf(client) == 2
                && client.coinTerminals.RevisionOf(id) == 2
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == money,
                "old-events-and-baseline-cannot-contaminate-new-state");
            DeliverNamespace(host, client, 100);
            Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == money
                && client.wallet.InMemoryAppliedCommit == 7, "duplicate-replacement-never-recredits");
            Check(host.coinTerminals.MarkTerminal(id, CoinTerminalState.Expired, 0)
                && host.coinTerminals.RevisionOf(id) == 3, "new-namespace-can-mint-terminal");
            client.HandleCoinRemove(host.BuildCoinRemove(id, host.coinTerminals.RevisionOf(id), CoinTerminalState.Expired));
            Check(!client.worldCoins.ContainsKey(id) && client.coinTerminals.IsTerminal(id),
                "current-namespace-removal-still-applies");

            host = PickupHost(); coin = ExpiryCoin(host); id = coin.coinId; peer = ExpiryPeer(host);
            ExhaustNamespace(host);
            UnityEngine.Object.Destroy(coin.pickup.gameObject);
            host.ExecuteExpiryScan(1);
            Check(host.worldCoins.ContainsKey(id), "control-expiry-refusal-retains-identity");
            Check(Rollover(host) && host.worldCoins.Count == 0 && host.coinIdByObject.Count == 0
                && host.pendingCoinExpirations.Count == 0 && NamespaceOf(host) == 2,
                "rollover-resolves-pending-expiry-without-minting-income");
            Check(host.coinBaselineDeliveries.Count == 1 && host.incomeLedger.CommitSeq == 0,
                "resolved-expiry-publishes-replacement-not-income");
            native = NativeCoin(); host.RegisterHostWorldCoin(native, new Vector2(2, 3));
            Check(host.coinIdByObject.ContainsKey(native.GetInstanceID())
                && host.coinIdByObject[native.GetInstanceID()] != id,
                "post-rollover-registration-does-not-recycle-id");
            client = CoinClient(); DeliverNamespace(host, client, 200);
            WorldCoin nextCoin = null;
            uint nextId;
            if (host.coinIdByObject.TryGetValue(native.GetInstanceID(), out nextId))
                host.worldCoins.TryGetValue(nextId, out nextCoin);
            if (nextCoin != null) client.HandleCoinSpawn(host.BuildCoinSpawn(nextCoin));
            Check(nextCoin != null && nextCoin.revision > host.coinTerminals.CutRevision
                && client.worldCoins.ContainsKey(nextCoin.coinId),
                "empty-rollover-first-new-spawn-is-above-cut-and-materializes");

            foreach (int fault in new[] { 0, 1, 2, 3, 4, 5 })
            {
                host = PickupHost(); coin = ExpiryCoin(host); peer = ExpiryPeer(host);
                ExhaustNamespace(host);
                if (fault == 0) coin.revision++;
                if (fault == 1) coin.floor++;
                if (fault == 2) coin.position = new Vector2(float.NaN, 0);
                if (fault == 3) host.worldCoins.Remove(coin.coinId);
                if (fault == 4) host.hosting = false;
                if (fault == 5) host.sessionStarted = false;
                Check(!Rollover(host) && NamespaceOf(host) == 1 && host.coinBaselineDeliveries.Count == 0
                    && host.coinTerminals.RevisionOf(9000) == uint.MaxValue,
                    "invalid-proof-or-role-" + fault + "-cannot-reset-authority");
            }
            host = PickupHost(); coin = ExpiryCoin(host); peer = ExpiryPeer(host);
            ExhaustNamespace(host); host.coinBaselineSequence = ulong.MaxValue;
            Check(!Rollover(host) && NamespaceOf(host) == 1, "snapshot-sequence-exhaustion-does-not-wrap");
            host.coinBaselineSequence = 0;
            FieldInfo generationField = typeof(EtgMultiplayerPlugin).GetField("coinNamespace",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (generationField != null) generationField.SetValue(host, ulong.MaxValue);
            Check(!Rollover(host) && NamespaceOf(host) == ulong.MaxValue, "namespace-exhaustion-does-not-wrap");
            host.ResetIncomeState();
            Check(NamespaceOf(host) == 1 && host.coinTerminals.Count == 0, "new-branch-resets-coin-namespace");
            NamespaceReceiptCases();
            NamespaceEntryCases();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class RecoveryCoinNamespaceTests
    {
        private static int Main() { return EtgMultiplayerPlugin.RunNamespaceCases(); }
    }
}
