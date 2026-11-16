using System;
using System.Collections.Generic;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int RewardBits(Peer peer)
        {
            return (peer.hasClover ? 1 : 0) | (peer.hasChestFriendship ? 2 : 0) | (peer.hasBankBag ? 4 : 0);
        }

        private static PassiveItem RewardItem(int bit)
        {
            if (bit == 1) return new SevenLeafCloverItem();
            if (bit == 2) return new AmazingChestAheadItem();
            return new BankBagItem();
        }

        private static void RewardNativeLifecycle()
        {
            foreach (int bit in new[] { 1, 2, 4 })
            {
                EtgMultiplayerPlugin host = TeamEndpoint(false);
                Peer peer = host.AddTeamPeer(1);
                EtgMultiplayerPlugin client = TeamEndpoint(true);
                PassiveItem first = RewardItem(bit), second = RewardItem(bit);
                first.Pickup(client.fixturePlayer);
                byte[] firstReport = client.LatestReport();
                Check(firstReport[6] == bit && client.sentReports.Count == 1
                    && first.Owner == client.fixturePlayer && client.fixturePlayer.passiveItems.Contains(first),
                    "reward-native-pickup-report-bit-" + bit);
                if (bit == 4)
                    Check(client.fixturePlayer.AttachmentRegistrations == 1
                        && client.fixturePlayer.OnReceivedDamage.GetInvocationList().Length == 1,
                        "reward-bag-native-pickup-registers-attachment-and-damage");
                host.Deliver(firstReport, peer, peer.originBinding);
                Check(RewardBits(peer) == bit, "reward-pickup-to-peer-isolated-bit-" + bit);
                second.Pickup(client.fixturePlayer);
                int beforeCount = client.sentReports.Count;
                uint beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
                client.fixturePlayer.CallerDrop(first);
                Check(client.sentReports.Count == beforeCount + 1
                    && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                    && client.LatestReport()[6] == bit
                    && PassiveItem.ActiveFlagItems[client.fixturePlayer][first.GetType()] == 1,
                    "reward-two-copies-first-drop-retains-bit-" + bit);
                beforeCount = client.sentReports.Count;
                beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
                client.fixturePlayer.healthHaver.IsDead = true;
                client.TickCloverThroughUpdate(0.5f);
                Check(client.sentReports.Count == beforeCount + 1
                    && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                    && client.LatestReport()[6] == bit, "reward-dead-flag-does-not-block-held-report-" + bit);
                beforeCount = client.sentReports.Count;
                beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
                client.fixturePlayer.CallerDrop(second);
                if (bit == 4)
                    Check(client.fixturePlayer.AttachmentRemovals == 2 && client.fixturePlayer.OnReceivedDamage == null,
                        "reward-bag-native-drop-unregisters-attachment-and-damage");
                host.Deliver(client.LatestReport(), peer, peer.originBinding);
                Check(client.sentReports.Count == beforeCount + 1
                    && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                    && client.LatestReport()[6] == 0 && RewardBits(peer) == 0
                    && peer.cloverSequence == beforeSequence + 1,
                    "reward-last-drop-clears-bit-" + bit);
                host.Deliver(firstReport, peer, peer.originBinding);
                Check(RewardBits(peer) == 0, "reward-old-pickup-cannot-restore-dropped-bit-" + bit);
                if (bit != 4)
                {
                    PassiveItem destroyed = RewardItem(bit);
                    destroyed.Pickup(client.fixturePlayer);
                    beforeCount = client.sentReports.Count;
                    beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
                    client.fixturePlayer.RemoveAllPassiveItems();
                    Check(!PassiveItem.IsFlagSetForCharacter(client.fixturePlayer, destroyed.GetType())
                        && client.sentReports.Count == beforeCount + 1
                        && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                        && client.LatestReport()[6] == 0,
                        "reward-native-remove-destroy-clears-bit-" + bit);
                }
            }
        }

        private static void RewardBagRestore()
        {
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            Peer peer = host.AddTeamPeer(1);
            EtgMultiplayerPlugin client = TeamEndpoint(true);
            new SevenLeafCloverItem().Pickup(client.fixturePlayer);
            new AmazingChestAheadItem().Pickup(client.fixturePlayer);
            BankBagItem oldBag = new BankBagItem();
            oldBag.Pickup(client.fixturePlayer);
            Check(client.sentReports.Count == 3 && client.LatestReport()[6] == 7,
                "reward-three-native-holders-report-seven");
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(RewardBits(peer) == 7 && peer.cloverSequence == BitConverter.ToUInt32(client.LatestReport(), 8),
                "reward-bag-host-holds-seven-before-destroy");
            int beforeCount = client.sentReports.Count;
            uint beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
            client.fixturePlayer.RemoveAllPassiveItems();
            Check(PassiveItem.IsFlagSetForCharacter(client.fixturePlayer, typeof(BankBagItem))
                && client.fixturePlayer.passiveItems.Count == 0 && oldBag.Owner == null
                && oldBag.PickedUp && oldBag.OwnerAtDisable == client.fixturePlayer,
                "reward-bag-real-base-destroy-leaves-native-flag");
            Check(client.fixturePlayer.OnReceivedDamage != null && client.fixturePlayer.AttachmentRemovals == 0,
                "reward-bag-real-destroy-also-retains-native-registration-bug");
            Check(client.sentReports.Count == beforeCount + 3
                && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 3
                && client.LatestReport()[6] == 0, "reward-bag-destroy-without-live-inventory-reports-clear");
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(RewardBits(peer) == 0 && peer.cloverSequence == beforeSequence + 3,
                "reward-bag-destroy-clears-reported-peer-state");
            BankBagItem restored = new BankBagItem();
            beforeCount = client.sentReports.Count;
            beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
            restored.Pickup(client.fixturePlayer);
            Check(client.sentReports.Count == beforeCount + 1
                && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                && client.LatestReport()[6] == 4
                && PassiveItem.ActiveFlagItems[client.fixturePlayer][typeof(BankBagItem)] == 2,
                "reward-bag-same-player-restore-reports-live-bag-with-native-count-two");
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(RewardBits(peer) == 4 && peer.cloverSequence == beforeSequence + 1,
                "reward-bag-host-holds-four-before-restored-drop");
            beforeCount = client.sentReports.Count;
            beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
            client.fixturePlayer.CallerDrop(restored);
            Check(PassiveItem.IsFlagSetForCharacter(client.fixturePlayer, typeof(BankBagItem))
                && client.fixturePlayer.passiveItems.Count == 0,
                "reward-bag-restored-last-drop-leaves-native-count-one");
            Check(client.sentReports.Count == beforeCount + 1
                && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                && client.LatestReport()[6] == 0, "reward-bag-restored-last-drop-reports-clear");
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(RewardBits(peer) == 0 && peer.cloverSequence == beforeSequence + 1,
                "reward-bag-restored-drop-clears-reported-peer-state");
            beforeCount = client.sentReports.Count;
            beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
            client.TickCloverThroughUpdate(0.5f);
            Check(client.sentReports.Count == beforeCount + 1
                && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                && client.LatestReport()[6] == 0, "reward-bag-heartbeat-does-not-resurrect-stale-flag");
            PlayerController other = new PlayerController();
            BankBagItem otherBag = new BankBagItem();
            otherBag.Pickup(other);
            client.fixturePlayer.passiveItems.Add(otherBag);
            beforeCount = client.sentReports.Count;
            beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
            client.PublishCloverReport();
            Check(client.sentReports.Count == beforeCount + 1
                && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                && client.LatestReport()[6] == 0, "reward-bag-stale-flag-plus-other-owner-is-not-held");
            client.fixturePlayer.passiveItems.Remove(otherBag);
            new BankBagItem().Pickup(client.fixturePlayer);
            PassiveItem.ActiveFlagItems[client.fixturePlayer].Remove(typeof(BankBagItem));
            beforeCount = client.sentReports.Count;
            beforeSequence = BitConverter.ToUInt32(client.LatestReport(), 8);
            client.PublishCloverReport();
            Check(client.sentReports.Count == beforeCount + 1
                && BitConverter.ToUInt32(client.LatestReport(), 8) == beforeSequence + 1
                && client.LatestReport()[6] == 0, "reward-bag-inventory-alone-without-native-flag-is-not-held");
        }

        private static void RewardReportBoundaryAndOrder()
        {
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            Peer peer = host.AddTeamPeer(1);
            EtgMultiplayerPlugin client = TeamEndpoint(true);
            foreach (int mask in new[] { 0, 1, 2, 3, 4, 5, 6, 7 })
            {
                client.fixturePlayer.RemoveAllPassiveItems();
                foreach (int bit in new[] { 1, 2, 4 })
                    if ((mask & bit) != 0) RewardItem(bit).Pickup(client.fixturePlayer);
                client.PublishCloverReport();
                byte[] report = client.LatestReport();
                host.Deliver(report, peer, peer.originBinding);
                Check(IsCompletePacket(report) && report.Length == 12 && report[6] == mask
                    && RewardBits(peer) == mask, "reward-real-lifecycle-mask-to-peer-" + mask);
            }
            byte[] all = client.LatestReport();
            uint sequence = peer.cloverSequence;
            foreach (string fault in new[] { "length", "magic", "slot-zero", "slot-large", "flag", "revision", "sequence-zero" })
            {
                byte[] bad = (byte[])all.Clone();
                if (fault == "length") Array.Resize(ref bad, 13);
                if (fault == "magic") bad[0] ^= 1;
                if (fault == "slot-zero") bad[5] = 0;
                if (fault == "slot-large") bad[5] = 4;
                if (fault == "flag") bad[6] = 8;
                if (fault == "revision") bad[7]--;
                if (fault == "sequence-zero") Array.Clear(bad, 8, 4);
                host.Deliver(bad, peer, peer.originBinding);
                Check(!IsCompletePacket(bad) && RewardBits(peer) == 7 && peer.cloverSequence == sequence,
                    "reward-boundary-rejects-without-state-change-" + fault);
            }
            client.fixturePlayer.RemoveAllPassiveItems();
            byte[] clear = client.LatestReport();
            host.Deliver(clear, peer, peer.originBinding);
            host.Deliver(all, peer, peer.originBinding);
            byte[] duplicate = (byte[])clear.Clone();
            duplicate[6] = 7;
            host.Deliver(duplicate, peer, peer.originBinding);
            Check(RewardBits(peer) == 0 && peer.cloverSequence == BitConverter.ToUInt32(clear, 8),
                "reward-all-bits-reject-older-and-duplicate-sequence");
            client.cloverReportSequence = uint.MaxValue;
            client.PublishCloverReport();
            peer.cloverSequence = uint.MaxValue;
            host.Deliver(client.LatestReport(), peer, peer.originBinding);
            Check(peer.cloverSequence == 1 && RewardBits(peer) == 0, "reward-sequence-wrap-skips-zero");
        }

        private static void RewardOwnershipAndReset()
        {
            EtgMultiplayerPlugin host = TeamEndpoint(false);
            Peer peer = host.AddTeamPeer(1), other = host.AddTeamPeer(2);
            EtgMultiplayerPlugin client = TeamEndpoint(true);
            foreach (int bit in new[] { 1, 2, 4 }) RewardItem(bit).Pickup(client.fixturePlayer);
            byte[] report = client.LatestReport();
            host.Deliver(report, peer, peer.originBinding + 100);
            Check(RewardBits(peer) == 0 && peer.cloverSequence == 0, "reward-wrong-binding-rejects-all-bits");
            host.peers.Remove(peer.handle);
            host.Deliver(report, peer, peer.originBinding);
            Check(RewardBits(peer) == 0, "reward-unknown-connection-rejects-all-bits");
            host.peers.Add(peer.handle, peer);
            foreach (string gate in new[] { "not-host", "unassigned", "recovery", "barrier" })
            {
                host.hosting = gate != "not-host";
                peer.assignedSlot = gate == "unassigned" ? 0 : 1;
                peer.recoveryRequired = gate == "recovery";
                host.recoveryReadiness.ready = gate != "barrier";
                host.Deliver(report, peer, peer.originBinding);
                Check(RewardBits(peer) == 0 && peer.cloverSequence == 0, "reward-receive-gate-" + gate);
            }
            host.hosting = true;
            peer.assignedSlot = 1;
            peer.recoveryRequired = false;
            host.recoveryReadiness.ready = true;
            byte[] claimedOther = (byte[])report.Clone();
            claimedOther[5] = 2;
            host.Deliver(claimedOther, peer, peer.originBinding);
            Check(RewardBits(peer) == 7 && RewardBits(other) == 0, "reward-connection-owns-state-not-packet-slot");
            host.Deliver(report, other, other.originBinding);
            uint oldBinding = peer.originBinding;
            host.ReleasePeerOrigin(peer);
            Guid participant, incarnation;
            Check(RewardBits(peer) == 0 && peer.cloverSequence == 0 && peer.originBinding == 0
                && !host.originBindings.TryResolve(oldBinding, out participant, out incarnation)
                && RewardBits(other) == 7, "reward-release-one-holder-clears-only-its-state");
            peer.originBinding = host.originBindings.Bind(Guid.NewGuid(), Guid.NewGuid());
            host.Deliver(report, peer, oldBinding);
            Check(RewardBits(peer) == 0 && peer.cloverSequence == 0, "reward-rebound-slot-rejects-old-origin");
            host.peers.Remove(peer.handle);
            Peer fresh = host.AddTeamPeer(1);
            Check(RewardBits(fresh) == 0 && fresh.cloverSequence == 0, "reward-new-seat-has-no-holding-state");
            host.ReleasePeerOrigin(other);
            Check(RewardBits(other) == 0 && RewardBits(fresh) == 0, "reward-last-holder-exit-clears-state");
            host.Deliver(report, fresh, fresh.originBinding);
            host.cloverReportSequence = 90;
            host.cloverReportTimer = 0.4f;
            host.generationRemoteClover = true;
            host.ResetCombatSession();
            Check(RewardBits(fresh) == 0 && fresh.cloverSequence == 0 && host.cloverReportSequence == 0
                && host.cloverReportTimer == 0 && !host.generationRemoteClover, "reward-session-reset-clears-three-bits-and-sequences");
            Activate(client);
            client.ResetCombatSession();
            client.TickCloverThroughUpdate(0f);
            Check(client.LatestReport()[6] == 7 && BitConverter.ToUInt32(client.LatestReport(), 8) == 1,
                "reward-client-reset-reports-existing-three-native-holdings");
        }

        private static int RunRewardPassives(Harmony harmony, string variant)
        {
            foreach (Type item in new[] { typeof(SevenLeafCloverItem), typeof(AmazingChestAheadItem), typeof(BankBagItem) })
                foreach (string method in new[] { "Pickup", "Drop", "OnDestroy" })
                {
                    Patches patches = Harmony.GetPatchInfo(AccessTools.DeclaredMethod(item, method));
                    Check(patches != null && System.Linq.Enumerable.Any(patches.Postfixes,
                        patch => patch.PatchMethod.Name == "CloverHoldingChanged"),
                        "reward-real-installer-" + item.Name + "-" + method);
                }
            RewardNativeLifecycle();
            RewardBagRestore();
            RewardReportBoundaryAndOrder();
            RewardOwnershipAndReset();
            Console.WriteLine("REWARD_PASSIVES checks=" + checks + " failures=" + failures + " variant=" + variant);
            return failures == 0 ? 0 : 1;
        }
    }
}
