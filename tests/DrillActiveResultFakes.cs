using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime;
    }
}

public sealed class ExplosionData
{
    public UnityEngine.GameObject effect;
}

public class HealPlayerItem : PlayerItem
{
}

public class TargetedAttackPlayerItem : PlayerItem
{
    public ExplosionData strikeExplosionData;
}

namespace EtgMultiplayer
{
    public sealed class FakeActiveItemReceipt
    {
        public byte[] Packet;
        public byte Kind;
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int ActiveItemUseDatagramSize = 28;
        private const int ActiveItemProfileOffset = 24;
        private const int ActiveItemRequestFlagsOffset = 26;
        private const byte MsgActiveItemUse = 0x5B;
        private const byte ActiveItemRequestFlagsReceipt = 0x80;
        private const byte ActiveProfileStrike = 1;
        private const byte ActiveProfileGoopCircle = 2;
        private const byte ActiveProfileGoopLine = 3;
        private const byte ActiveProfileRadialControl = 4;
        private const byte ActiveProfileShield = 5;
        private const byte ActiveProfileHeal = 6;
        private const byte ActiveProfileEscape = 7;
        private const byte ActiveProfileSummon = 8;
        private const byte ActiveProfileRoomObject = 9;
        private const byte ActiveProfileEscapeRope = 10;
        private const byte ActiveItemResultRejected = 0;
        private const byte ActiveItemResultExecuted = 1;
        private const byte ActiveItemReasonNone = 0;
        private const byte ActiveItemReasonUnknownItem = 1;
        private const byte ActiveItemReasonProfile = 5;
        private const byte ActiveItemReasonDeferred = 6;
        private const byte ActiveItemReasonIndeterminate = 7;
        private const byte ActiveItemReceiptRejected = 3;
        private const float ActiveItemRetryInterval = 0.15f;
        private const float ActiveItemGiveUpSeconds = 6f;

        private readonly List<PendingActiveItemRequest> activeItemPending =
            new List<PendingActiveItemRequest>();
        private readonly List<FakeActiveItemReceipt> fakeActiveItemReceipts =
            new List<FakeActiveItemReceipt>();
        private PeerHandle manualPeer = new PeerHandle(31);
        private uint fakeActiveItemOrdinal;
        private int fakeActiveItemContextKey = 100000;
        private int fakeUnrelatedProfileApplications;
        private long activeItemUseInvalid;
        private long activeItemUseDeferredAnswers;
        private long activeItemUseIndeterminateAnswers;
        private long activeItemAnswerReacks;
        private long activeItemPresentationFailed;
        private long activeItemStrikeSuppressed;
        private long activeItemPresentationPlayed;
        private long activeItemSummonAnnounced;
        private long activeItemRoomObjectAnnounced;
        private string activeItemUseLastAccepted = "none";

        private bool HasManualPeer
        {
            get { return true; }
        }

        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            if (packet[4] == DrillRoomWire.Message) DrillAcknowledgements.Add(packet);
        }

        private void SendActiveItemReceipt(PendingActiveItemRequest pending, byte kind)
        {
            fakeActiveItemReceipts.Add(new FakeActiveItemReceipt {
                Packet = BuildFakeActiveItemReceipt(pending, kind, mySlot, mySlot),
                Kind = kind
            });
        }

        private void SendActiveItemConsumerReceipt(PendingActiveItemRequest shared, int ownerSlot, byte kind)
        {
            fakeActiveItemReceipts.Add(new FakeActiveItemReceipt {
                Packet = BuildFakeActiveItemReceipt(shared, kind, mySlot, ownerSlot),
                Kind = kind
            });
        }

        private byte[] ActiveItemAckLookup(int ownerSlot, uint ordinal)
        {
            foreach (FakeActiveItemReceipt receipt in fakeActiveItemReceipts)
                if (receipt.Packet[25] == ownerSlot
                    && BitConverter.ToUInt32(receipt.Packet, 12) == ordinal) return receipt.Packet;
            return null;
        }

        private static byte[] BuildFakeActiveItemReceipt(PendingActiveItemRequest pending,
            byte kind, int senderSlot, int ownerSlot)
        {
            byte[] packet = new byte[ActiveItemUseDatagramSize];
            packet[0] = 0x45;
            packet[1] = 0x54;
            packet[2] = 0x47;
            packet[3] = 0x4D;
            packet[4] = MsgActiveItemUse;
            packet[5] = (byte)senderSlot;
            packet[6] = kind;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(pending.itemId), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(pending.ordinal), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(pending.point.x), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(pending.point.y), 0, packet, 20, 4);
            packet[ActiveItemProfileOffset] = pending.profile;
            packet[25] = (byte)ownerSlot;
            packet[ActiveItemRequestFlagsOffset] =
                (byte)(pending.flags | ActiveItemRequestFlagsReceipt);
            return packet;
        }

        private static bool ActiveProfileHasSharedHalf(byte profile)
        {
            return profile == ActiveProfileHeal || profile == ActiveProfileStrike;
        }

        private bool ApplyHealOnThisProcess(HealPlayerItem heal, int initiatorSlot, uint ordinal)
        {
            fakeUnrelatedProfileApplications++;
            return true;
        }

        private bool ApplyEscapeOnThisProcess(Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            fakeUnrelatedProfileApplications++;
            return true;
        }

        private bool ApplyEscapeRopeOnThisProcess(Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            fakeUnrelatedProfileApplications++;
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private void LogBoth(string message)
        {
        }

        public void TestHandleActiveItemUsed(byte[] packet)
        {
            HandleActiveItemUsed(packet);
        }

        public void TestQueueActiveItemPending(int itemId, uint ordinal, byte profile, Vector2 point)
        {
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = itemId;
            pending.ordinal = ordinal;
            pending.profile = profile;
            pending.point = point;
            pending.attempts = 1;
            pending.nextAttemptAt = Time.unscaledTime + ActiveItemRetryInterval;
            pending.deadline = Time.unscaledTime + ActiveItemGiveUpSeconds;
            activeItemPending.Add(pending);
        }

        public int TestActiveItemPendingCount
        {
            get { return activeItemPending.Count; }
        }

        public int TestActiveItemPendingItemId(int index)
        {
            return index >= 0 && index < activeItemPending.Count
                ? activeItemPending[index].itemId : -1;
        }

        public uint TestActiveItemPendingOrdinal(int index)
        {
            return index >= 0 && index < activeItemPending.Count
                ? activeItemPending[index].ordinal : 0u;
        }

        public bool TestActiveItemPendingDeferred(int index)
        {
            return index >= 0 && index < activeItemPending.Count
                && activeItemPending[index].deferred;
        }

        public int TestActiveItemReceiptCount
        {
            get { return fakeActiveItemReceipts.Count; }
        }

        public byte[] TestActiveItemReceiptPacket(int index)
        {
            return index >= 0 && index < fakeActiveItemReceipts.Count
                ? fakeActiveItemReceipts[index].Packet : null;
        }

        public byte TestActiveItemReceiptKind(int index)
        {
            return index >= 0 && index < fakeActiveItemReceipts.Count
                ? fakeActiveItemReceipts[index].Kind : (byte)0;
        }

        public long TestActiveItemDeferredAnswers
        {
            get { return activeItemUseDeferredAnswers; }
        }

        public int TestUnrelatedProfileApplications
        {
            get { return fakeUnrelatedProfileApplications; }
        }

        public void TestAddActiveItemDrillContext(Chest chest, Vector2 original,
            bool localEntered, bool completed)
        {
            drillClientRooms[fakeActiveItemContextKey++] = new DrillTransitionContext {
                Chest = chest,
                OriginalChestPosition = original,
                LocalEntered = localEntered,
                Completed = completed
            };
        }

        public void TestSetActiveItemDrillContextState(bool localEntered, bool completed)
        {
            foreach (DrillTransitionContext context in drillClientRooms.Values)
            {
                context.LocalEntered = localEntered;
                context.Completed = completed;
            }
        }

        public void TestClearActiveItemDrillContexts()
        {
            drillClientRooms.Clear();
        }

        public void TestClearActiveItemResultState()
        {
            activeItemPending.Clear();
            fakeActiveItemReceipts.Clear();
            fakeActiveItemOrdinal = 0u;
            fakeUnrelatedProfileApplications = 0;
            activeItemUseInvalid = 0;
            activeItemUseDeferredAnswers = 0;
            activeItemUseIndeterminateAnswers = 0;
            activeItemAnswerReacks = 0;
            activeItemPresentationFailed = 0;
            activeItemStrikeSuppressed = 0;
            activeItemPresentationPlayed = 0;
            activeItemSummonAnnounced = 0;
            activeItemRoomObjectAnnounced = 0;
            activeItemUseLastAccepted = "none";
        }
    }
}
