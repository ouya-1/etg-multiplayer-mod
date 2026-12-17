using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public enum DeferredRewardDeliveryState : byte
    {
        None = 0,
        Pending = 1,
        Spawned = 2,
        Abandoned = 3
    }

    public enum DeferredRewardSourceKind : byte
    {
        None = 0,
        ParallelPunchout = 1,
        GunslingGround = 2,
        PitSweepCarryover = 3
    }

    public sealed class DeferredRewardEntry
    {
        public int floorGeneration;
        public DeferredRewardSourceKind sourceKind;
        public int sourceId;
        public uint sessionId;
        public byte teamKeys;
        public int[] rewardList;
        public uint deliveredMask;
        public DeferredRewardDeliveryState state;
        public float retryAt;
        public int attempts;
        public ulong sequence;
        public RoomHandler cachedRoom;
        public Vector3 cachedBasePos;
        public bool hasCachedAnchor;
        public object context;
        public bool allowCrossFloorCarryover;
        public Guid targetParticipantId;
        public int maxCarryoverFloor;

        public void Reset()
        {
            floorGeneration = 0;
            sourceKind = DeferredRewardSourceKind.None;
            sourceId = 0;
            sessionId = 0;
            teamKeys = 0;
            rewardList = null;
            deliveredMask = 0u;
            state = DeferredRewardDeliveryState.None;
            retryAt = 0f;
            attempts = 0;
            sequence = 0UL;
            cachedRoom = null;
            cachedBasePos = Vector3.zero;
            hasCachedAnchor = false;
            context = null;
            allowCrossFloorCarryover = false;
            targetParticipantId = Guid.Empty;
            maxCarryoverFloor = 0;
        }
    }

    public sealed class DeferredRewardLedger
    {
        public const int DefaultCapacity = 32;
        public const float FastRetrySeconds = 0.35f;
        public const float SlowRetrySeconds = 2.0f;
        public const int FastRetryThreshold = 5;

        private readonly DeferredRewardEntry[] entries;
        private int cursor;
        private int pendingCount;
        private ulong nextSequence;

        public DeferredRewardLedger()
            : this(DefaultCapacity)
        {
        }

        public DeferredRewardLedger(int capacity)
        {
            int size = capacity > 0 ? capacity : DefaultCapacity;
            entries = new DeferredRewardEntry[size];
            for (int index = 0; index < size; index++)
                entries[index] = new DeferredRewardEntry();
        }

        public int Capacity { get { return entries.Length; } }
        public int PendingCount { get { return pendingCount; } }

        public static float NextBackoffSeconds(int attemptsAfterFailure)
        {
            return attemptsAfterFailure >= FastRetryThreshold ? SlowRetrySeconds : FastRetrySeconds;
        }

        public DeferredRewardEntry FindPending(int floorGeneration, DeferredRewardSourceKind sourceKind,
            int sourceId, uint sessionId)
        {
            for (int index = 0; index < entries.Length; index++)
            {
                DeferredRewardEntry entry = entries[index];
                if (entry.state == DeferredRewardDeliveryState.Pending
                    && entry.floorGeneration == floorGeneration
                    && entry.sourceKind == sourceKind
                    && entry.sourceId == sourceId
                    && entry.sessionId == sessionId)
                    return entry;
            }
            return null;
        }

        public DeferredRewardEntry FindPendingBySource(DeferredRewardSourceKind sourceKind, int sourceId)
        {
            for (int index = 0; index < entries.Length; index++)
            {
                DeferredRewardEntry entry = entries[index];
                if (entry.state == DeferredRewardDeliveryState.Pending
                    && entry.sourceKind == sourceKind
                    && entry.sourceId == sourceId)
                    return entry;
            }
            return null;
        }

        public DeferredRewardEntry Enqueue(int floorGeneration, DeferredRewardSourceKind sourceKind,
            int sourceId, uint sessionId, byte teamKeys, int[] rewardList, float now,
            object context, Action<string> log)
        {
            DeferredRewardEntry existing = FindPending(floorGeneration, sourceKind, sourceId, sessionId);
            if (existing != null)
            {
                existing.teamKeys = teamKeys;
                existing.rewardList = rewardList;
                existing.context = context;
                return existing;
            }

            DeferredRewardEntry slot = null;
            for (int index = 0; index < entries.Length; index++)
            {
                if (entries[index].state != DeferredRewardDeliveryState.Pending)
                {
                    slot = entries[index];
                    break;
                }
            }

            if (slot == null)
            {
                // Full: evict oldest Pending entry that is already cross-floor first;
                // if none is cross-floor, evict oldest Pending with explicit warning (never silent drop).
                DeferredRewardEntry oldestCrossFloor = null;
                DeferredRewardEntry oldestAny = null;
                for (int index = 0; index < entries.Length; index++)
                {
                    DeferredRewardEntry candidate = entries[index];
                    if (candidate.state != DeferredRewardDeliveryState.Pending) continue;
                    if (oldestAny == null || candidate.sequence < oldestAny.sequence)
                        oldestAny = candidate;
                    if (candidate.floorGeneration != floorGeneration
                        && (oldestCrossFloor == null || candidate.sequence < oldestCrossFloor.sequence))
                        oldestCrossFloor = candidate;
                }
                slot = oldestCrossFloor != null ? oldestCrossFloor : oldestAny;
                if (slot != null)
                {
                    string reason = oldestCrossFloor != null ? "capacity-cross-floor-evict" : "capacity-same-floor-evict";
                    if (log != null)
                        log("DEFERRED-REWARD-ABANDONED: kind=" + slot.sourceKind
                            + " floor=" + slot.floorGeneration + " session=" + slot.sessionId
                            + " source=" + slot.sourceId + " reason=" + reason);
                    slot.state = DeferredRewardDeliveryState.Abandoned;
                    if (pendingCount > 0) pendingCount--;
                }
            }

            slot.Reset();
            slot.floorGeneration = floorGeneration;
            slot.sourceKind = sourceKind;
            slot.sourceId = sourceId;
            slot.sessionId = sessionId;
            slot.teamKeys = teamKeys;
            slot.rewardList = rewardList;
            slot.deliveredMask = 0u;
            slot.state = DeferredRewardDeliveryState.Pending;
            slot.retryAt = now;
            slot.attempts = 0;
            slot.sequence = ++nextSequence;
            slot.context = context;
            pendingCount++;
            return slot;
        }

        public void MarkSpawned(DeferredRewardEntry entry)
        {
            if (entry == null || entry.state != DeferredRewardDeliveryState.Pending) return;
            entry.state = DeferredRewardDeliveryState.Spawned;
            entry.cachedRoom = null;
            entry.hasCachedAnchor = false;
            entry.context = null;
            if (pendingCount > 0) pendingCount--;
        }

        public bool AbandonEntry(DeferredRewardEntry entry, string reason, Action<string> log)
        {
            if (entry == null || entry.state != DeferredRewardDeliveryState.Pending) return false;
            if (log != null)
                log("DEFERRED-REWARD-ABANDONED: kind=" + entry.sourceKind
                    + " floor=" + entry.floorGeneration + " session=" + entry.sessionId
                    + " source=" + entry.sourceId + " reason=" + reason);
            entry.state = DeferredRewardDeliveryState.Abandoned;
            entry.cachedRoom = null;
            entry.hasCachedAnchor = false;
            entry.context = null;
            if (pendingCount > 0) pendingCount--;
            return true;
        }

        public int AbandonByContext(object context, string reason, Action<string> log)
        {
            int count = 0;
            for (int index = 0; index < entries.Length; index++)
            {
                DeferredRewardEntry entry = entries[index];
                if (entry.state == DeferredRewardDeliveryState.Pending && ReferenceEquals(entry.context, context))
                {
                    AbandonEntry(entry, reason, log);
                    count++;
                }
            }
            return count;
        }

        public int AbandonOtherFloors(int currentFloorGeneration, string reason, Action<string> log)
        {
            if (pendingCount == 0) return 0;
            int abandoned = 0;
            for (int index = 0; index < entries.Length; index++)
            {
                DeferredRewardEntry entry = entries[index];
                if (entry.state == DeferredRewardDeliveryState.Pending
                    && entry.floorGeneration != currentFloorGeneration)
                {
                    AbandonEntry(entry, reason, log);
                    abandoned++;
                }
            }
            return abandoned;
        }

        public int ClearAll(string reason, Action<string> log)
        {
            int abandoned = 0;
            for (int index = 0; index < entries.Length; index++)
            {
                DeferredRewardEntry entry = entries[index];
                if (entry.state == DeferredRewardDeliveryState.Pending)
                {
                    AbandonEntry(entry, reason, log);
                    abandoned++;
                }
                entry.Reset();
            }
            pendingCount = 0;
            cursor = 0;
            return abandoned;
        }

        public void ForEachPending(int floorGeneration, Action<DeferredRewardEntry> visitor)
        {
            if (pendingCount == 0 || visitor == null) return;
            for (int index = 0; index < entries.Length; index++)
            {
                DeferredRewardEntry entry = entries[index];
                if (entry.state == DeferredRewardDeliveryState.Pending
                    && entry.floorGeneration == floorGeneration)
                    visitor(entry);
            }
        }

        public void WakeAll(float now)
        {
            if (pendingCount == 0) return;
            for (int index = 0; index < entries.Length; index++)
            {
                DeferredRewardEntry entry = entries[index];
                if (entry.state == DeferredRewardDeliveryState.Pending && entry.retryAt > now)
                    entry.retryAt = now;
            }
        }

        public void Tick(int currentFloorGeneration, float now, Func<DeferredRewardEntry, bool> deliver,
            Action<string> log)
        {
            if (pendingCount == 0 || deliver == null) return;
            int length = entries.Length;
            int start = cursor % length;
            for (int offset = 0; offset < length; offset++)
            {
                int index = (start + offset) % length;
                DeferredRewardEntry entry = entries[index];
                if (entry.state != DeferredRewardDeliveryState.Pending) continue;
                if (entry.floorGeneration != currentFloorGeneration)
                {
                    if (!entry.allowCrossFloorCarryover
                        || (entry.maxCarryoverFloor > 0 && currentFloorGeneration > entry.maxCarryoverFloor))
                    {
                        AbandonEntry(entry, "floor-exit", log);
                        continue;
                    }
                }
                if (now < entry.retryAt) continue;
                bool delivered = false;
                try
                {
                    delivered = deliver(entry);
                }
                catch (Exception ex)
                {
                    if (log != null)
                        log("DEFERRED-REWARD-DELIVER-ERROR: kind=" + entry.sourceKind
                            + " floor=" + entry.floorGeneration + " session=" + entry.sessionId
                            + " source=" + entry.sourceId + " error=" + ex.Message);
                    delivered = false;
                }
                if (entry.state != DeferredRewardDeliveryState.Pending) continue;
                if (delivered)
                {
                    MarkSpawned(entry);
                }
                else
                {
                    entry.attempts++;
                    entry.retryAt = now + NextBackoffSeconds(entry.attempts);
                }
            }
            cursor = (start + 1) % length;
        }
    }
}
