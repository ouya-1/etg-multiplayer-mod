using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class ActiveUseLedgerCore
    {
        private float hostCheeseLastEatAudioAt;
        private int activeItemRetryCursor;
        private HealPlayerItem activeItemReservedHeal;
        private long activeItemUseInvalid;
        private long activeItemStrikeSuppressed;
        private RoomHandler pendingEscapeFrom;
        private RoomHandler pendingEscapeTo;
        private GameObject pendingSummonPrefab;
        private RoomHandler pendingSummonRoom;
        private long activeItemSummonLive;
        private long activeItemRoomObjectRefused;
        private Vector2? pendingRoomObjectCell;
        private string activeItemRopeRule = "none";
        private RoomHandler pendingRopeFrom;
        private RoomHandler pendingRopeTo;
        private byte damageCreditAppliedGeneration;
        private int damageCreditDirtySlots;
        private uint damageCreditAppliedSequence;
        private long activeItemDamageCreditEvents;
        private float activeItemDamageCreditAmount;
        private float activeItemDamageCreditAppliedTotal;
        private float damageCreditAppliedTotal;
        private string activeItemUseLast = "none";
        private string activeItemUseLastAccepted = "none";
        private uint activeItemUseOrdinal;
        private uint activeItemFairyGrants;
        private byte[] lastActiveItemRequestPacket;
        private EtgMultiplayerPlugin.PendingActiveUseBatch activeItemUseInFlightBatch;

        internal float HostCheeseLastEatAudioAt { get { return hostCheeseLastEatAudioAt; } }
        internal int RetryCursor { get { return activeItemRetryCursor; } }
        internal HealPlayerItem ReservedHeal { get { return activeItemReservedHeal; } }
        internal long UseInvalid { get { return activeItemUseInvalid; } }
        internal long StrikeSuppressed { get { return activeItemStrikeSuppressed; } }
        internal RoomHandler PendingEscapeFrom { get { return pendingEscapeFrom; } }
        internal RoomHandler PendingEscapeTo { get { return pendingEscapeTo; } }
        internal GameObject PendingSummonPrefab { get { return pendingSummonPrefab; } }
        internal RoomHandler PendingSummonRoom { get { return pendingSummonRoom; } }
        internal long SummonLive { get { return activeItemSummonLive; } }
        internal long RoomObjectRefused { get { return activeItemRoomObjectRefused; } }
        internal Vector2? PendingRoomObjectCell { get { return pendingRoomObjectCell; } }
        internal string RopeRule { get { return activeItemRopeRule; } }
        internal RoomHandler PendingRopeFrom { get { return pendingRopeFrom; } }
        internal RoomHandler PendingRopeTo { get { return pendingRopeTo; } }
        internal byte DamageCreditAppliedGeneration { get { return damageCreditAppliedGeneration; } }
        internal int DamageCreditDirtySlots { get { return damageCreditDirtySlots; } }
        internal uint DamageCreditAppliedSequence { get { return damageCreditAppliedSequence; } }
        internal long DamageCreditEvents { get { return activeItemDamageCreditEvents; } }
        internal float DamageCreditAmount { get { return activeItemDamageCreditAmount; } }
        internal float NativeAppliedTotal { get { return activeItemDamageCreditAppliedTotal; } }
        internal float DamageCreditAppliedTotal { get { return damageCreditAppliedTotal; } }
        internal string UseLast { get { return activeItemUseLast; } }
        internal string UseLastAccepted { get { return activeItemUseLastAccepted; } }
        internal uint UseOrdinal { get { return activeItemUseOrdinal; } }
        internal uint FairyGrants { get { return activeItemFairyGrants; } }
        internal EtgMultiplayerPlugin.PendingActiveUseBatch UseInFlightBatch { get { return activeItemUseInFlightBatch; } }

        internal void BeginBatch(EtgMultiplayerPlugin.PendingActiveUseBatch batch) { activeItemUseInFlightBatch = batch; }
        internal void EndBatch() { activeItemUseInFlightBatch = null; }
        internal void ReserveHeal(HealPlayerItem heal) { activeItemReservedHeal = heal; }
        internal void ReleaseHeal() { activeItemReservedHeal = null; }
        internal uint NextOrdinal() { return ++activeItemUseOrdinal; }
        internal void RestoreOrdinal(uint reservedThrough) { activeItemUseOrdinal = Math.Max(activeItemUseOrdinal, reservedThrough); }
        internal void RebindOrdinal(bool wireChanged, bool resetOrdinal, bool recoveryRequired)
        {
            if ((wireChanged || resetOrdinal) && !recoveryRequired) activeItemUseOrdinal = 0u;
        }

        internal int NextRetryIndex(int count)
        {
            if (activeItemRetryCursor <= 0 || activeItemRetryCursor > count) activeItemRetryCursor = count;
            return --activeItemRetryCursor;
        }

        internal void DeferRetry() { activeItemRetryCursor++; }
        internal void ResetRetries() { activeItemRetryCursor = 0; }
        internal void GrantFairy() { activeItemFairyGrants++; }
        internal void ConsumeFairy() { activeItemFairyGrants--; }
        internal void ClearFairies() { activeItemFairyGrants = 0; }
        internal void RecordCheeseAudio(float now) { hostCheeseLastEatAudioAt = now; }
        internal void ResetCheeseAudio() { hostCheeseLastEatAudioAt = 0f; }

        // Snapshot the finished request or receipt, not the caller's writable send buffer.
        internal void RecordRequest(byte[] packet)
        {
            if (lastActiveItemRequestPacket == null || lastActiveItemRequestPacket.Length != packet.Length)
                lastActiveItemRequestPacket = new byte[packet.Length];
            Array.Copy(packet, lastActiveItemRequestPacket, packet.Length);
        }

        internal void ForgetRequest() { lastActiveItemRequestPacket = null; }
        internal void RecordInvalidUse() { activeItemUseInvalid++; }
        internal void RecordSuppressedStrike() { activeItemStrikeSuppressed++; }
        internal void RecordRoomObjectRefusal() { activeItemRoomObjectRefused++; }
        internal void RecordUse(string detail) { activeItemUseLast = detail; }
        internal void RecordAcceptance(string detail) { activeItemUseLastAccepted = detail; }
        internal void ClearUse() { activeItemUseLast = "none"; }
        internal void ClearAcceptance() { activeItemUseLastAccepted = "none"; }
        internal void BeginSummonCount() { activeItemSummonLive = 0; }
        internal void CountLiveSummon() { activeItemSummonLive++; }

        // Publish the origin before the native destination picker runs.
        internal void BeginEscape(RoomHandler from) { pendingEscapeFrom = from; }
        internal void ResolveEscape(RoomHandler to) { pendingEscapeTo = to; }
        internal void ClearEscape() { pendingEscapeFrom = null; pendingEscapeTo = null; }
        internal void PrepareSummon(GameObject prefab, RoomHandler room)
        {
            pendingSummonPrefab = prefab;
            pendingSummonRoom = room;
        }

        internal void ClearSummon() { pendingSummonPrefab = null; pendingSummonRoom = null; }
        internal void ReserveRoomObject(Vector2 cell) { pendingRoomObjectCell = cell; }
        internal void ClearRoomObject() { pendingRoomObjectCell = null; }
        internal void ChooseRopeRule(string rule) { activeItemRopeRule = rule; }
        internal void PrepareRope(RoomHandler from, RoomHandler to) { pendingRopeFrom = from; pendingRopeTo = to; }
        internal void ClearRopeRoute() { pendingRopeFrom = null; pendingRopeTo = null; }
        internal void ResetRope() { ClearRopeRoute(); activeItemRopeRule = "none"; }

        internal void RecordDamageEvents(long events) { activeItemDamageCreditEvents = events; }
        internal void RecordDamageFlush(long events, float delta)
        {
            activeItemDamageCreditEvents = events;
            activeItemDamageCreditAmount = delta;
        }

        internal void QueueCredit(int mask) { damageCreditDirtySlots |= mask; }
        internal void RetireCredit(int mask) { damageCreditDirtySlots &= ~mask; }
        internal void ClearCreditQueue() { damageCreditDirtySlots = 0; }
        internal void BeginGeneration(byte generation)
        {
            damageCreditAppliedGeneration = generation;
            damageCreditAppliedTotal = 0f;
            damageCreditAppliedSequence = 0;
        }

        // Ghosts advance the watermark without reporting a native cooldown application.
        internal void AdvanceWatermark(float total, uint sequence)
        {
            damageCreditAppliedTotal = total;
            damageCreditAppliedSequence = sequence;
        }

        internal void RecordAppliedCredit(float total, uint sequence)
        {
            AdvanceWatermark(total, sequence);
            activeItemDamageCreditAppliedTotal = total;
        }

        internal void RestoreCredit(byte generation, float total, uint sequence)
        {
            damageCreditAppliedGeneration = generation;
            damageCreditAppliedTotal = activeItemDamageCreditAppliedTotal = total;
            damageCreditAppliedSequence = sequence;
        }

        internal void ResetCredit()
        {
            activeItemDamageCreditEvents = 0;
            activeItemDamageCreditAmount = 0f;
            activeItemDamageCreditAppliedTotal = 0f;
            BeginGeneration(0);
        }
    }
}
