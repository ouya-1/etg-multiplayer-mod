using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public sealed class ParallelPunchoutSlotRecord
    {
        public byte Slot;
        public bool Present;
        public bool Reported;
        public bool Finished;
        public bool Skipped;
        public byte StateCode;
        public MinigameOutcome Outcome;
        public byte Phase;
        public byte HealthPct;
        public byte KeysDropped;
        public int[] Rewards;
        public float ReportSilenceSeconds;
    }

    public sealed class ParallelPunchoutState
    {
        private readonly ParallelPunchoutSlotRecord[] slots =
            new ParallelPunchoutSlotRecord[MinigameAuthorityWire.MaxSlots];
        private byte sessionId;
        private byte participantMask;
        private bool active;
        private bool settled;
        private float elapsedSeconds;
        private float sinceFirstFinishSeconds;
        private bool anyFinishedSeen;

        public ParallelPunchoutState()
        {
            for (int index = 0; index < slots.Length; index++)
                slots[index] = new ParallelPunchoutSlotRecord { Slot = (byte)index };
        }

        public bool IsActive { get { return active; } }
        public bool IsSettled { get { return settled; } }
        public byte SessionId { get { return sessionId; } }
        public byte ParticipantMask { get { return participantMask; } }
        public float ElapsedSeconds { get { return elapsedSeconds; } }

        public void Reset()
        {
            sessionId = 0;
            participantMask = 0;
            active = false;
            settled = false;
            elapsedSeconds = 0f;
            sinceFirstFinishSeconds = 0f;
            anyFinishedSeen = false;
            for (int index = 0; index < slots.Length; index++)
            {
                ParallelPunchoutSlotRecord record = slots[index];
                record.Present = false;
                record.Reported = false;
                record.Finished = false;
                record.Skipped = false;
                record.StateCode = MinigameAuthorityWire.ParallelSlotAbsent;
                record.Outcome = MinigameOutcome.None;
                record.Phase = 0;
                record.HealthPct = 0;
                record.KeysDropped = 0;
                record.Rewards = null;
                record.ReportSilenceSeconds = 0f;
            }
        }

        public bool Begin(byte newSessionId, byte[] connectedSlots, int count)
        {
            if (newSessionId == 0 || connectedSlots == null || count <= 0
                || count > MinigameAuthorityWire.MaxSlots)
                return false;
            Reset();
            sessionId = newSessionId;
            for (int index = 0; index < count; index++)
            {
                byte slot = connectedSlots[index];
                if (slot >= MinigameAuthorityWire.MaxSlots) continue;
                participantMask |= (byte)(1 << slot);
                ParallelPunchoutSlotRecord record = slots[slot];
                record.Present = true;
                record.StateCode = MinigameAuthorityWire.ParallelSlotFighting;
                record.HealthPct = 100;
            }
            if (participantMask == 0)
            {
                Reset();
                return false;
            }
            active = true;
            return true;
        }

        public bool AllDone
        {
            get
            {
                if (!active || participantMask == 0) return false;
                for (int index = 0; index < slots.Length; index++)
                {
                    if (slots[index].Present && !slots[index].Finished) return false;
                }
                return true;
            }
        }

        public bool AllReported
        {
            get
            {
                if (!active || participantMask == 0) return false;
                for (int index = 0; index < slots.Length; index++)
                {
                    if (slots[index].Present && !slots[index].Reported) return false;
                }
                return true;
            }
        }

        public bool ApplyReport(byte slot, byte reportSessionId, bool finished, bool skipped,
            MinigameOutcome outcome, byte phase, byte healthPct, byte keys, int[] rewards)
        {
            if (!active || reportSessionId != sessionId || slot >= MinigameAuthorityWire.MaxSlots)
                return false;
            ParallelPunchoutSlotRecord record = slots[slot];
            if (!record.Present) return false;
            if (record.Finished) return true;
            record.Reported = true;
            record.ReportSilenceSeconds = 0f;
            byte clampedPhase = phase > 2 ? (byte)2 : phase;
            byte clampedHealth = healthPct > 100 ? (byte)100 : healthPct;
            byte clampedKeys = keys > MinigameAuthorityWire.MaxParallelKeys
                ? MinigameAuthorityWire.MaxParallelKeys : keys;
            if (!finished)
            {
                record.Phase = clampedPhase;
                record.HealthPct = clampedHealth;
                if (clampedKeys > record.KeysDropped) record.KeysDropped = clampedKeys;
                record.StateCode = MinigameAuthorityWire.ParallelSlotFighting;
                return true;
            }
            record.Finished = true;
            record.Skipped = skipped;
            MinigameOutcome resolvedOutcome = outcome == MinigameOutcome.None
                ? MinigameOutcome.Aborted : outcome;
            record.Outcome = resolvedOutcome;
            record.StateCode = StateCodeForOutcome(resolvedOutcome);
            record.Phase = clampedPhase;
            record.HealthPct = clampedHealth;
            record.KeysDropped = skipped ? (byte)0 : clampedKeys;
            record.Rewards = skipped ? null : SanitizeRewards(rewards);
            if (!anyFinishedSeen) anyFinishedSeen = true;
            return true;
        }

        public bool PruneDisconnected(byte connectedMask)
        {
            if (!active) return false;
            bool changed = false;
            for (int index = 0; index < slots.Length; index++)
            {
                ParallelPunchoutSlotRecord record = slots[index];
                if (!record.Present || record.Finished) continue;
                if ((connectedMask & (1 << index)) != 0) continue;
                record.Finished = true;
                record.Skipped = true;
                record.Outcome = MinigameOutcome.Aborted;
                record.StateCode = MinigameAuthorityWire.ParallelSlotAborted;
                record.HealthPct = 0;
                record.KeysDropped = 0;
                record.Rewards = null;
                changed = true;
            }
            return changed;
        }

        public bool ExpireTimedOut(float dt, float maxTotalSeconds, float maxWaitAfterFirstDoneSeconds)
        {
            if (!active || settled) return false;
            if (dt > 0f)
            {
                elapsedSeconds += dt;
                if (anyFinishedSeen) sinceFirstFinishSeconds += dt;
            }
            bool changed = false;
            for (int index = 0; index < slots.Length; index++)
            {
                ParallelPunchoutSlotRecord record = slots[index];
                if (!record.Present || record.Finished) continue;
                if (dt > 0f) record.ReportSilenceSeconds += dt;
                bool expiredTotal = maxTotalSeconds > 0f && record.ReportSilenceSeconds >= maxTotalSeconds;
                bool expiredAfterFirst = anyFinishedSeen && maxWaitAfterFirstDoneSeconds > 0f
                    && record.ReportSilenceSeconds >= maxWaitAfterFirstDoneSeconds
                    && sinceFirstFinishSeconds >= maxWaitAfterFirstDoneSeconds;
                if (!expiredTotal && !expiredAfterFirst) continue;
                record.Finished = true;
                record.Skipped = true;
                record.Outcome = MinigameOutcome.Aborted;
                record.StateCode = MinigameAuthorityWire.ParallelSlotAborted;
                changed = true;
            }
            return changed;
        }

        public void MarkSettled()
        {
            settled = true;
            active = false;
        }

        public ParallelPunchoutStatus BuildStatus()
        {
            ParallelPunchoutStatus status = new ParallelPunchoutStatus();
            status.SessionId = sessionId;
            status.ParticipantsMask = participantMask;
            status.Slots = new ParallelPunchoutSlotStatus[MinigameAuthorityWire.MaxSlots];
            byte doneMask = 0;
            byte bestKeys = 0;
            byte bestSlot = 255;
            int bestWin = -1;
            for (int index = 0; index < slots.Length; index++)
            {
                ParallelPunchoutSlotRecord record = slots[index];
                status.Slots[index] = new ParallelPunchoutSlotStatus
                {
                    State = record.StateCode,
                    Phase = record.Phase,
                    HealthPct = record.HealthPct,
                    Keys = record.KeysDropped,
                };
                if (!record.Present) continue;
                if (record.Finished)
                {
                    doneMask |= (byte)(1 << index);
                    int winScore = record.Outcome == MinigameOutcome.PunchoutWin ? 1 : 0;
                    if ((record.KeysDropped > 0 || winScore > 0)
                        && (bestSlot == 255
                            || record.KeysDropped > bestKeys
                            || (record.KeysDropped == bestKeys && winScore > bestWin)))
                    {
                        bestKeys = record.KeysDropped;
                        bestWin = winScore;
                        bestSlot = (byte)index;
                    }
                }
            }
            status.DoneMask = doneMask;
            status.BestKeys = bestKeys > MinigameAuthorityWire.MaxParallelKeys
                ? MinigameAuthorityWire.MaxParallelKeys : bestKeys;
            status.BestSlot = bestSlot;
            return status;
        }

        public ParallelPunchoutTerminal ComputeTerminal()
        {
            ParallelPunchoutTerminal terminal = new ParallelPunchoutTerminal();
            terminal.SessionId = sessionId;
            terminal.ParticipantsMask = participantMask;
            bool anyWin = false;
            bool anyLose = false;
            bool anyEscape = false;
            byte doneMask = 0;
            byte winMask = 0;
            byte bestKeys = 0;
            byte bestSlot = 255;
            int bestWin = -1;
            for (int index = 0; index < slots.Length; index++)
            {
                ParallelPunchoutSlotRecord record = slots[index];
                if (!record.Present) continue;
                if (record.Finished) doneMask |= (byte)(1 << index);
                int winScore = 0;
                if (record.Outcome == MinigameOutcome.PunchoutWin)
                {
                    anyWin = true;
                    winMask |= (byte)(1 << index);
                    winScore = 1;
                }
                else if (record.Outcome == MinigameOutcome.PunchoutLose)
                    anyLose = true;
                else if (record.Outcome == MinigameOutcome.PunchoutEscape)
                    anyEscape = true;
                if ((record.KeysDropped > 0 || winScore > 0)
                    && (bestSlot == 255
                        || record.KeysDropped > bestKeys
                        || (record.KeysDropped == bestKeys && winScore > bestWin)))
                {
                    bestKeys = record.KeysDropped;
                    bestWin = winScore;
                    bestSlot = (byte)index;
                }
            }
            if (anyWin) terminal.TeamOutcome = MinigameOutcome.PunchoutWin;
            else if (anyLose) terminal.TeamOutcome = MinigameOutcome.PunchoutLose;
            else if (anyEscape) terminal.TeamOutcome = MinigameOutcome.PunchoutEscape;
            else terminal.TeamOutcome = MinigameOutcome.Aborted;

            terminal.WinnerSlot = bestSlot;
            terminal.TeamKeys = bestKeys > MinigameAuthorityWire.MaxParallelKeys
                ? MinigameAuthorityWire.MaxParallelKeys : bestKeys;
            terminal.DoneMask = doneMask;
            terminal.WinMask = winMask;
            if (terminal.TeamOutcome == MinigameOutcome.PunchoutWin)
                terminal.Flags = MinigameAuthorityWire.TerminalFlagPlaceWonNpc;
            else if (terminal.TeamOutcome == MinigameOutcome.PunchoutLose)
                terminal.Flags = MinigameAuthorityWire.TerminalFlagPlaceLostNote;

            terminal.Rewards = BuildPooledRewards(bestSlot, anyWin);
            return terminal;
        }

        private int[] BuildPooledRewards(byte bestSlot, bool anyWin)
        {
            List<int> pooled = new List<int>();
            int glassCount = 0;
            if (bestSlot < slots.Length)
                AppendSlotRewards(slots[bestSlot].Rewards, pooled, MinigameAuthorityWire.MaxParallelRewards,
                    false, ref glassCount);
            if (anyWin && pooled.Count < 4)
            {
                for (int index = 0; index < slots.Length && pooled.Count < 4; index++)
                {
                    if (index == bestSlot || !slots[index].Present
                        || slots[index].Outcome != MinigameOutcome.PunchoutWin)
                        continue;
                    AppendSlotRewards(slots[index].Rewards, pooled, 4, true, ref glassCount);
                }
            }
            return pooled.ToArray();
        }

        private static void AppendSlotRewards(int[] source, List<int> dest, int maxTotal,
            bool skipDuplicates, ref int glassCount)
        {
            if (source == null) return;
            for (int index = 0; index < source.Length && dest.Count < maxTotal; index++)
            {
                int id = source[index];
                if (id < 0) continue;
                if (id == MinigameAuthorityWire.GlassGuonStoneId)
                {
                    if (glassCount >= MinigameAuthorityWire.ParallelGlassGuonCap) continue;
                    glassCount++;
                }
                if (skipDuplicates && dest.Contains(id)) continue;
                dest.Add(id);
            }
        }

        private static int[] SanitizeRewards(int[] rewards)
        {
            if (rewards == null || rewards.Length == 0) return null;
            List<int> clean = new List<int>();
            int glassCount = 0;
            for (int index = 0; index < rewards.Length && clean.Count < MinigameAuthorityWire.MaxParallelRewards; index++)
            {
                int id = rewards[index];
                if (id < 0) continue;
                if (id == MinigameAuthorityWire.GlassGuonStoneId)
                {
                    if (glassCount >= MinigameAuthorityWire.ParallelGlassGuonCap) continue;
                    glassCount++;
                }
                clean.Add(id);
            }
            return clean.ToArray();
        }

        private static byte StateCodeForOutcome(MinigameOutcome outcome)
        {
            switch (outcome)
            {
                case MinigameOutcome.PunchoutWin: return MinigameAuthorityWire.ParallelSlotWin;
                case MinigameOutcome.PunchoutLose: return MinigameAuthorityWire.ParallelSlotLose;
                case MinigameOutcome.PunchoutEscape: return MinigameAuthorityWire.ParallelSlotEscape;
                default: return MinigameAuthorityWire.ParallelSlotAborted;
            }
        }
    }
}
