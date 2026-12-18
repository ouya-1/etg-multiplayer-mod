using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #250: seat-local generation, shot history and receive time; the play budget is shared across seats.
    internal static class PlayerImpactAudioRuntime
    {
        private const int PlayerImpactRecvBufferLimit = 128;
        private const int PlayerImpactPlayBudget = 32;
        internal const int PlayerImpactPlaybackEmitterLimit = 8;
        private const int PlayerImpactShotsPerSlot = 64;
        private const float PlayerImpactTtlSeconds = 0.5f;

        internal interface IPlayback
        {
            uint NowMillis { get; }
            bool Play(PlayerImpactAudioRecord entry);
        }

        // 自包含 sourceMillis offset 估计器（RF-3：不依赖 PlayerShotLease.SourceMillisNow /
        // ProjectileMotion.SourceOffsetEstimator）：前 8 个样本取最小 offset 后固定。
        internal sealed class PlayerImpactOffsetEstimator
        {
            private int samples;
            private int offsetMs;
            private bool seeded;

            internal void Observe(uint localNowMs, uint sourceMillis)
            {
                int delta = unchecked((int)(localNowMs - sourceMillis));
                if (!seeded)
                {
                    offsetMs = delta;
                    samples = 1;
                    seeded = true;
                    return;
                }
                if (samples < 8)
                {
                    if (delta < offsetMs) offsetMs = delta;
                    samples++;
                }
            }

            internal bool TryAgeMs(uint localNowMs, uint sourceMillis, out int ageMs)
            {
                ageMs = 0;
                if (!seeded) return false;
                ageMs = unchecked((int)(localNowMs - sourceMillis)) - offsetMs;
                if (ageMs < 0) ageMs = 0;
                return true;
            }

            internal void Reset()
            {
                samples = 0;
                offsetMs = 0;
                seeded = false;
            }
        }

        internal sealed class PlayerImpactReceiveSlot
        {
            internal ushort generation;
            internal bool generationKnown;
            internal readonly Queue<PlayerImpactAudioRecord> buffer = new Queue<PlayerImpactAudioRecord>();
            internal readonly Dictionary<uint, ushort> lastOrdinal = new Dictionary<uint, ushort>();
            internal readonly Queue<uint> shotOrder = new Queue<uint>();
            internal readonly PlayerImpactOffsetEstimator offset = new PlayerImpactOffsetEstimator();

            internal void Reset()
            {
                buffer.Clear();
                lastOrdinal.Clear();
                shotOrder.Clear();
                generationKnown = false;
                generation = 0;
                offset.Reset();
            }
        }

        internal sealed class State
        {
            internal readonly PlayerImpactReceiveSlot[] playerImpactSlots;

            internal State(int maxPeers)
            {
                playerImpactSlots = new PlayerImpactReceiveSlot[maxPeers + 1];
            }

            internal int playerImpactEmitterCursor;
            internal bool playerImpactEmittersAttempted;
            internal bool playerImpactRuntimeKnown, playerImpactRuntimeActive;
            internal Guid playerImpactRuntimeWire;
            internal uint playerImpactRuntimeEpoch;
            internal int playerImpactRuntimeFloor, playerImpactRuntimeSlot;
            internal float playerImpactDiagnosticAt = -1f;
            internal long playerImpactBytes;
            internal long playerImpactSendNotConnected, playerImpactSendWouldBlock;
            internal long playerImpactRecvRejected;
            internal long playerImpactRecvCapacity;
            internal long playerImpactFrameDrops, playerImpactPlayTicks, playerImpactPlayFailures;
            internal long playerImpactEmitterPoolExhausted;
        }

        internal static bool ScopeCurrent(State state, Guid wireSessionId, uint sessionEpoch, int floor, int slot)
        {
            if (!state.playerImpactRuntimeKnown || state.playerImpactRuntimeWire != wireSessionId
                || state.playerImpactRuntimeEpoch != sessionEpoch || state.playerImpactRuntimeFloor != floor
                || state.playerImpactRuntimeSlot != slot)
            {
                state.playerImpactRuntimeKnown = true;
                state.playerImpactRuntimeWire = wireSessionId;
                state.playerImpactRuntimeEpoch = sessionEpoch;
                state.playerImpactRuntimeFloor = floor;
                state.playerImpactRuntimeSlot = slot;
                return false;
            }
            return true;
        }

        internal static void Clear(State state)
        {
            for (int index = 0; index < state.playerImpactSlots.Length; index++)
            {
                PlayerImpactReceiveSlot slot = state.playerImpactSlots[index];
                if (slot == null) continue;
                if (slot.buffer.Count > 0) state.playerImpactFrameDrops += slot.buffer.Count;
                slot.Reset();
            }
            state.playerImpactRuntimeActive = false;
        }

        private static PlayerImpactReceiveSlot SlotFor(State runtime, int slot)
        {
            PlayerImpactReceiveSlot state = runtime.playerImpactSlots[slot];
            if (state == null)
            {
                state = new PlayerImpactReceiveSlot();
                runtime.playerImpactSlots[slot] = state;
            }
            return state;
        }

        internal static void Accept(State state, PlayerImpactAudioPacket packet, int slotIndex, IPlayback playback,
            ref long received, ref long duplicates, ref long outOfOrder, ref long oldBinding)
        {
            if (slotIndex < 0 || slotIndex >= state.playerImpactSlots.Length)
            {
                state.playerImpactRecvRejected += packet.records.Length;
                return;
            }
            PlayerImpactReceiveSlot slot = SlotFor(state, slotIndex);
            if (!ApplyGeneration(state, slot, packet.generation, ref oldBinding)) return;
            uint localNow = playback.NowMillis;
            for (int i = 0; i < packet.records.Length; i++)
            {
                PlayerImpactAudioRecord record = packet.records[i];
                ushort last;
                if (slot.lastOrdinal.TryGetValue(record.shotId, out last))
                {
                    int delta = unchecked((short)(record.ordinal - last));
                    if (delta <= 0)
                    {
                        if (delta == 0) duplicates++;
                        else outOfOrder++;
                        continue;
                    }
                    slot.lastOrdinal[record.shotId] = record.ordinal;
                }
                else
                {
                    if (slot.lastOrdinal.Count >= PlayerImpactShotsPerSlot) EvictShot(slot);
                    slot.lastOrdinal[record.shotId] = record.ordinal;
                    slot.shotOrder.Enqueue(record.shotId);
                }
                received++;
                slot.offset.Observe(localNow, record.sourceMillis);
                if (slot.buffer.Count >= PlayerImpactRecvBufferLimit)
                {
                    slot.buffer.Dequeue();
                    state.playerImpactRecvCapacity++;
                }
                slot.buffer.Enqueue(record);
            }
        }

        private static bool ApplyGeneration(State state, PlayerImpactReceiveSlot slot, ushort generation, ref long oldBinding)
        {
            if (!slot.generationKnown)
            {
                slot.generationKnown = true;
                slot.generation = generation;
                return true;
            }
            int delta = PlayerImpactAudioWire.SignedGenerationDelta(generation, slot.generation);
            if (delta < 0)
            {
                oldBinding++;
                return false;
            }
            if (delta > 0)
            {
                if (slot.buffer.Count > 0) state.playerImpactFrameDrops += slot.buffer.Count;
                slot.Reset();
                slot.generationKnown = true;
                slot.generation = generation;
            }
            return true;
        }

        private static void EvictShot(PlayerImpactReceiveSlot slot)
        {
            while (slot.shotOrder.Count > 0 && slot.lastOrdinal.Count >= PlayerImpactShotsPerSlot)
            {
                uint id = slot.shotOrder.Dequeue();
                if (slot.lastOrdinal.Remove(id) && slot.lastOrdinal.Count < PlayerImpactShotsPerSlot) return;
            }
            if (slot.lastOrdinal.Count >= PlayerImpactShotsPerSlot) slot.lastOrdinal.Clear();
        }

        internal static void TickPlayback(State state, IPlayback playback, ref long played, ref long stale)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int budget = PlayerImpactPlayBudget;
            for (int index = 0; index < state.playerImpactSlots.Length && budget > 0; index++)
            {
                PlayerImpactReceiveSlot slot = state.playerImpactSlots[index];
                if (slot == null) continue;
                uint localNow = playback.NowMillis;
                while (budget > 0 && slot.buffer.Count > 0)
                {
                    PlayerImpactAudioRecord entry = slot.buffer.Dequeue();
                    int ageMs;
                    if (slot.offset.TryAgeMs(localNow, entry.sourceMillis, out ageMs)
                        && ageMs > (int)(PlayerImpactTtlSeconds * 1000f))
                    {
                        stale++;
                        continue;
                    }
                    if (!playback.Play(entry))
                    {
                        state.playerImpactPlayFailures++;
                        continue;
                    }
                    played++;
                    budget--;
                }
            }
            state.playerImpactPlayTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }
    }
}
