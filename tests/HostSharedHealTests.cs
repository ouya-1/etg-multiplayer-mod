using System;
using UnityEngine;

namespace UnityEngine
{
    public partial struct Vector3
    {
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
    }
}

public partial class PlayerItem
{
    public PlayerController LastOwner;
    public GameObject gameObject = new GameObject();
}

public partial class HealPlayerItem
{
    public bool HealsBothPlayers;
    public bool HasHealingSynergy;
    public bool DoesRevive;
    public bool ProvidesTemporaryDamageBuff;
    public int HealingSynergyRequired;
    public float synergyHealingAmount;
    public GameObject healVFX;
}

public partial class PlayerController
{
    public bool HasActiveBonusSynergy(int synergy) { return false; }
    public void PlayEffectOnActor(GameObject effect, Vector3 offset) { }
}

public partial class GameManager
{
    public PlayerController[] AllPlayers { get { return new PlayerController[] { PrimaryPlayer }; } }
}

public partial class HealthHaver
{
    public float maximum = 3f;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private PlayerController reviewBody;
        private static int reviewChecks;
        private static int reviewFailures;

        private Guid EnsureLocalIncarnation()
        {
            return new Guid("00000000-0000-0000-0000-000000000099");
        }

        private static void ReviewCheck(string name, bool value)
        {
            reviewChecks++;
            if (value) Console.WriteLine("PASS " + name);
            else { reviewFailures++; Console.WriteLine("FAIL " + name); }
        }

        private static EtgMultiplayerPlugin ReviewPlayer(byte slot)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.mySlot = slot;
            plugin.clientMode = slot != 0;
            plugin.hosting = slot == 0;
            plugin.reviewBody = new PlayerController();
            plugin.reviewBody.healthHaver.Health = 1f;
            plugin.reviewBody.CenterPosition = new Vector2(3f, 4f);
            return plugin;
        }

        private void ReviewContext()
        {
            Instance = this;
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer = reviewBody;
            GameManager.worldNotReadyOnce = false;
        }

        private void ReviewPeer(int slot)
        {
            peers[new PeerHandle(slot + 10)] = new Peer {
                assignedSlot = slot,
                incarnationId = new Guid("00000000-0000-0000-0000-" + slot.ToString("D12"))
            };
            coopPositions[slot] = new Vector2(3f, 4f);
        }

        private HealPlayerItem ReviewUse(bool both, bool orange = false)
        {
            ReviewContext();
            HealPlayerItem item = new HealPlayerItem {
                PickupObjectId = orange ? 485 : 447, healingAmount = orange ? 1000f : 1f,
                HealsBothPlayers = both, IsOrange = orange, LastOwner = reviewBody
            };
            PickupObjectDatabase.Items[item.PickupObjectId] = item;
            bool native = ActiveItemHealPrefix(item, reviewBody);
            ReviewCheck("native-healing-preserved-" + mySlot, native);
            if (native) item.ReviewNativeHeal(reviewBody);
            return item;
        }

        private void ReviewReceive(byte[] packet)
        {
            ReviewContext();
            HandleActiveItemUsed(packet);
        }

        private void ReviewReceipt(EtgMultiplayerPlugin client)
        {
            ReviewContext();
            foreach (byte[] packet in client.sentReceipts)
                HandleActiveItemUse(packet, new PeerHandle(client.mySlot + 10));
        }

        private byte[] ReviewHostPacket()
        {
            return broadcastAnswers.Count > 0 ? broadcastAnswers[0]
                : BuildActiveItemUsedPacket(0, 447, 1, ActiveProfileHeal, new Vector2(3f, 4f),
                    ActiveItemResultExecuted, ActiveItemReasonNone);
        }

        private static void ReviewHostUse()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin host = ReviewPlayer(0);
            EtgMultiplayerPlugin first = ReviewPlayer(1);
            EtgMultiplayerPlugin second = ReviewPlayer(2);
            host.ReviewPeer(1);
            host.ReviewPeer(2);
            host.ReviewUse(true);
            ReviewCheck("host-use-notifies-both-clients", host.broadcastAnswers.Count == 2);
            ReviewCheck("host-native-self-heal-once", host.reviewBody.healthHaver.Health == 2f);
            ReviewCheck("host-does-not-submit-client-request", host.sentWorldPackets.Count == 0);
            byte[] packet = host.ReviewHostPacket();
            first.ReviewReceive(packet);
            second.ReviewReceive(packet);
            ReviewCheck("host-heals-first-client-once", first.reviewBody.healthHaver.Health == 2f);
            ReviewCheck("host-heals-second-client-once", second.reviewBody.healthHaver.Health == 2f);
            ReviewCheck("host-result-receipted", first.sentReceipts.Count == 1 && second.sentReceipts.Count == 1);
            first.ReviewReceive(packet);
            ReviewCheck("host-result-duplicate-does-not-heal-twice", first.reviewBody.healthHaver.Health == 2f);
            ReviewCheck("host-lost-receipt-repeated", first.sentReceipts.Count == 2 && first.activeItemAnswerReacks == 1);
            host.ReviewReceipt(first);
            host.ReviewReceipt(second);
            host.ReviewContext();
            int before = host.broadcastAnswers.Count;
            Time.unscaledTime = 2f;
            host.TickActiveItemRequests(.016f);
            ReviewCheck("host-consumer-receipts-accepted", host.activeItemAnswerAcknowledgements == 2);
            ReviewCheck("host-answer-settles-after-consumers", host.activeItemAnswerConfirmed == 1);
            ReviewCheck("host-confirmed-result-not-replayed", host.broadcastAnswers.Count == before);
            ReviewCheck("host-self-heal-still-once", host.reviewBody.healthHaver.Health == 2f);
        }

        private static void ReviewDelayedDelivery()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin host = ReviewPlayer(0);
            EtgMultiplayerPlugin client = ReviewPlayer(1);
            host.ReviewPeer(1);
            host.wouldBlockSlots.Add(1);
            host.ReviewUse(true);
            ReviewCheck("host-refused-send-recorded", host.activeItemAnswerWouldBlock == 1);
            ReviewCheck("refused-first-send-not-delivered", host.broadcastAnswers.Count == 0);
            host.ReviewContext();
            Time.unscaledTime = 2f;
            host.TickActiveItemRequests(.016f);
            ReviewCheck("host-retries-refused-result", host.broadcastAnswers.Count == 1);
            byte[] packet = host.ReviewHostPacket();
            client.reviewBody.healthHaver.IsAlive = false;
            client.ReviewReceive(packet);
            ReviewCheck("unready-client-neither-heals-nor-acks", client.reviewBody.healthHaver.Health == 1f
                && client.sentReceipts.Count == 0);
            client.reviewBody.healthHaver.IsAlive = true;
            client.ReviewReceive(packet);
            ReviewCheck("ready-client-retry-heals-once", client.reviewBody.healthHaver.Health == 2f);
            host.ReviewReceipt(client);
            host.ReviewContext();
            int before = host.broadcastAnswers.Count;
            Time.unscaledTime = 4f;
            host.TickActiveItemRequests(.016f);
            ReviewCheck("recovered-host-result-stops-retry", host.activeItemAnswerConfirmed == 1
                && host.broadcastAnswers.Count == before);
        }

        private static void ReviewClientUse()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin host = ReviewPlayer(0);
            EtgMultiplayerPlugin first = ReviewPlayer(1);
            EtgMultiplayerPlugin second = ReviewPlayer(2);
            host.ReviewPeer(1);
            host.ReviewPeer(2);
            first.ReviewUse(true);
            ReviewCheck("client-use-submits-once", first.sentWorldPackets.Count == 1);
            if (first.sentWorldPackets.Count != 1) return;
            host.ReviewContext();
            host.HandleActiveItemUse(first.sentWorldPackets[0], new PeerHandle(11));
            ReviewCheck("client-use-heals-host-once", host.reviewBody.healthHaver.Health == 2f);
            ReviewCheck("client-use-notifies-both-clients", host.broadcastAnswers.Count == 2);
            if (host.broadcastAnswers.Count == 0) return;
            byte[] packet = host.broadcastAnswers[0];
            first.ReviewReceive(packet);
            second.ReviewReceive(packet);
            first.ReviewReceive(packet);
            ReviewCheck("client-owner-not-double-healed", first.reviewBody.healthHaver.Health == 2f);
            ReviewCheck("client-use-heals-other-client-once", second.reviewBody.healthHaver.Health == 2f);
            ReviewCheck("client-use-pending-cleared", first.activeItemPending.Count == 0);
            host.ReviewReceipt(first);
            host.ReviewReceipt(second);
            ReviewCheck("client-use-consumer-receipts-accepted", host.activeItemAnswerAcknowledgements == 2);
            ReviewCheck("client-use-answer-settled", host.activeItemAnswerConfirmed == 1);
        }

        private static void ReviewControls()
        {
            foreach (byte slot in new byte[] { 0, 1 })
            {
                EtgMultiplayerPlugin plugin = ReviewPlayer(slot);
                plugin.ReviewPeer(2);
                plugin.ReviewUse(false);
                ReviewCheck("single-player-heal-stays-local-" + slot,
                    plugin.reviewBody.healthHaver.Health == 2f && plugin.broadcastAnswers.Count == 0
                    && plugin.sentWorldPackets.Count == 0);
                plugin = ReviewPlayer(slot);
                plugin.sessionStarted = false;
                plugin.ReviewUse(true);
                ReviewCheck("non-session-heal-stays-native-" + slot,
                    plugin.reviewBody.healthHaver.Health == 2f && plugin.broadcastAnswers.Count == 0
                    && plugin.sentWorldPackets.Count == 0);
            }
            EtgMultiplayerPlugin host = ReviewPlayer(0);
            host.ReviewPeer(1);
            host.ReviewContext();
            HealPlayerItem excluded = new HealPlayerItem {
                PickupObjectId = 447, healingAmount = 1f, HealsBothPlayers = true, HasHealingSynergy = true
            };
            ActiveItemHealPrefix(excluded, host.reviewBody);
            excluded.HasHealingSynergy = false;
            excluded.DoesRevive = true;
            ActiveItemHealPrefix(excluded, host.reviewBody);
            excluded.DoesRevive = false;
            excluded.ProvidesTemporaryDamageBuff = true;
            ActiveItemHealPrefix(excluded, host.reviewBody);
            ReviewCheck("excluded-native-families-do-not-broadcast", host.broadcastAnswers.Count == 0);
            excluded.ProvidesTemporaryDamageBuff = false;
            ActiveItemHealPrefix(excluded, new PlayerController());
            ReviewCheck("other-local-body-does-not-broadcast", host.broadcastAnswers.Count == 0);
            PendingActiveItemRequest foreign = new PendingActiveItemRequest {
                itemId = 449, ordinal = 1, profile = ActiveProfileStrike
            };
            byte[] receipt = host.BuildActiveItemRequest(foreign);
            receipt[6] = 1;
            receipt[25] = 0;
            receipt[ActiveItemRequestFlagsOffset] = ActiveItemRequestFlagsReceipt;
            host.HandleActiveItemUse(receipt, new PeerHandle(11));
            ReviewCheck("owner-zero-non-heal-receipt-still-rejected", host.activeItemAckRejected == 1);
            EtgMultiplayerPlugin client = ReviewPlayer(1);
            TargetedAttackPlayerItem strike = new TargetedAttackPlayerItem { PickupObjectId = 449 };
            PickupObjectDatabase.Items[449] = strike;
            client.ReviewReceive(host.BuildActiveItemUsedPacket(0, 449, 1, ActiveProfileStrike,
                Vector2.zero, ActiveItemResultExecuted, ActiveItemReasonNone));
            ReviewCheck("owner-zero-non-heal-does-not-gain-consumer-ack", client.sentReceipts.Count == 0);
        }

        private static void ReviewOrange(byte ownerSlot)
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin host = ReviewPlayer(0);
            EtgMultiplayerPlugin first = ReviewPlayer(1);
            EtgMultiplayerPlugin second = ReviewPlayer(2);
            host.ReviewPeer(1);
            host.ReviewPeer(2);
            EtgMultiplayerPlugin user = ownerSlot == 0 ? host : first;
            user.ReviewUse(true, true);
            if (ownerSlot != 0 && first.sentWorldPackets.Count > 0)
            {
                host.ReviewContext();
                host.HandleActiveItemUse(first.sentWorldPackets[0], new PeerHandle(11));
            }
            ReviewCheck("orange-sends-result-owner-" + ownerSlot, host.broadcastAnswers.Count == 2);
            byte[] packet = host.broadcastAnswers.Count > 0 ? host.broadcastAnswers[0]
                : host.BuildActiveItemUsedPacket(ownerSlot, 485, 1, ActiveProfileHeal, new Vector2(3f, 4f),
                    ActiveItemResultExecuted, ActiveItemReasonNone);
            first.ReviewReceive(packet);
            second.ReviewReceive(packet);
            first.ReviewReceive(packet);
            second.ReviewReceive(packet);
            foreach (EtgMultiplayerPlugin participant in new EtgMultiplayerPlugin[] { host, first, second })
            {
                bool initiator = participant.mySlot == ownerSlot;
                string suffix = "-owner-" + ownerSlot + "-body-" + participant.mySlot;
                ReviewCheck("orange-current-health-restored" + suffix,
                    participant.reviewBody.healthHaver.Health == (initiator ? 4f : 3f));
                ReviewCheck("orange-maximum-only-user" + suffix,
                    participant.reviewBody.healthHaver.maximum == (initiator ? 4f : 3f));
                ReviewCheck("orange-modifier-only-once-for-user" + suffix,
                    participant.reviewBody.ownerlessStatModifiers.Count == (initiator ? 1 : 0));
                ReviewCheck("orange-recalculation-only-user" + suffix,
                    participant.reviewBody.stats.recalculations == (initiator ? 1 : 0));
            }
            host.ReviewReceipt(first);
            host.ReviewReceipt(second);
            ReviewCheck("orange-result-acknowledged-owner-" + ownerSlot,
                host.activeItemAnswerAcknowledgements == 2 && host.activeItemAnswerConfirmed == 1);
        }

        public static int RunHostSharedHealReview()
        {
            PickupObjectDatabase.Items.Clear();
            ReviewHostUse();
            ReviewDelayedDelivery();
            ReviewClientUse();
            ReviewControls();
            ReviewOrange(0);
            ReviewOrange(1);
            Console.WriteLine("RESULT checks=" + reviewChecks + " failures=" + reviewFailures);
            return reviewFailures == 0 ? 0 : 1;
        }
    }
}

public static class HostSharedHealEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunHostSharedHealReview(); }
}
