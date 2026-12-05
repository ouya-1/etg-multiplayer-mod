using System;

namespace EtgMultiplayer
{
    public static class CoopPastDuelRules
    {
        public static int[] ConnectedSlots(byte mask)
        {
            int count = 0;
            for (int slot = 0; slot < 4; slot++)
                if ((mask & (1 << slot)) != 0) count++;
            int[] result = new int[count];
            int at = 0;
            for (int slot = 0; slot < 4; slot++)
                if ((mask & (1 << slot)) != 0) result[at++] = slot;
            return result;
        }

        public static byte MaskOf(int[] slots)
        {
            byte mask = 0;
            if (slots == null) return mask;
            for (int index = 0; index < slots.Length; index++)
            {
                int slot = slots[index];
                if (slot < 0 || slot > 3) continue;
                mask = (byte)(mask | (1 << slot));
            }
            return mask;
        }

        public static int BitCount(byte mask)
        {
            int count = 0;
            for (int slot = 0; slot < 4; slot++)
                if ((mask & (1 << slot)) != 0) count++;
            return count;
        }

        public static bool ChoosePair(int[] aliveSlots, int[] matchCounts, out int slotA, out int slotB)
        {
            slotA = -1;
            slotB = -1;
            if (aliveSlots == null || matchCounts == null) return false;
            int first = -1;
            for (int index = 0; index < aliveSlots.Length; index++)
            {
                int slot = aliveSlots[index];
                if (slot < 0 || slot > 3) continue;
                if (first < 0 || PairCandidateBefore(slot, first, matchCounts)) first = slot;
            }
            if (first < 0) return false;
            int second = -1;
            for (int index = 0; index < aliveSlots.Length; index++)
            {
                int slot = aliveSlots[index];
                if (slot < 0 || slot > 3 || slot == first) continue;
                if (second < 0 || PairCandidateBefore(slot, second, matchCounts)) second = slot;
            }
            if (second < 0) return false;
            slotA = first < second ? first : second;
            slotB = first < second ? second : first;
            return true;
        }

        private static bool PairCandidateBefore(int slot, int current, int[] matchCounts)
        {
            int slotCount = matchCounts[slot];
            int currentCount = matchCounts[current];
            return slotCount < currentCount || (slotCount == currentCount && slot < current);
        }

        public static int ChooseWinner(int slotA, int slotB, bool deadA, bool deadB,
            int lastAttacker, int lastTarget)
        {
            if (slotA < 0 || slotB < 0 || slotA == slotB) return -1;
            if (deadA && !deadB) return slotB;
            if (deadB && !deadA) return slotA;
            if (!deadA && !deadB) return -1;
            return -1;
        }

        public struct SequentialPastCandidate
        {
            public int Slot;
            public int CharacterIdentity;
            public bool HoldsPastBullet;
            public bool IsCoopPast;
            public bool IsGunslingerPast;
            public string Scene;
        }

        public enum DuelBatchDecision
        {
            ContinueFight = 0,
            EnterTerminalCandidate = 1,
            DeclareWinner = 2,
            StartOvertime = 3,
            AbortNoParticipants = 4
        }

        public static bool SegmentHitsBox(float startX, float startY, float endX, float endY,
            float centerX, float centerY, float halfWidth, float halfHeight)
        {
            float hitT;
            return SegmentHitsBoxT(startX, startY, endX, endY, centerX, centerY, halfWidth, halfHeight, out hitT);
        }

        public static bool SegmentHitsBoxT(float startX, float startY, float endX, float endY,
            float centerX, float centerY, float halfWidth, float halfHeight, out float hitT)
        {
            hitT = float.PositiveInfinity;
            if (!Finite(startX) || !Finite(startY) || !Finite(endX) || !Finite(endY)
                || !Finite(centerX) || !Finite(centerY) || !Finite(halfWidth) || !Finite(halfHeight)
                || halfWidth < 0f || halfHeight < 0f) return false;
            float minX = centerX - halfWidth;
            float maxX = centerX + halfWidth;
            float minY = centerY - halfHeight;
            float maxY = centerY + halfHeight;
            if (InsideBox(startX, startY, minX, maxX, minY, maxY))
            {
                hitT = 0f;
                return true;
            }
            float near = 0f;
            float far = 1f;
            if (!ClipAxis(startX, endX, minX, maxX, ref near, ref far)) return false;
            if (!ClipAxis(startY, endY, minY, maxY, ref near, ref far)) return false;
            if (near > far) return false;
            hitT = near < 0f ? 0f : near;
            return true;
        }

        public static bool IsSlotInMask(byte mask, int slot)
        {
            return slot >= 0 && slot <= 3 && (mask & (1 << slot)) != 0;
        }

        public static byte RemoveSlot(byte mask, int slot)
        {
            if (slot < 0 || slot > 3) return mask;
            return (byte)(mask & ~(1 << slot));
        }

        public static int LowestSlot(byte mask)
        {
            for (int slot = 0; slot < 4; slot++)
                if ((mask & (1 << slot)) != 0) return slot;
            return -1;
        }

        public static bool ShouldSuppressNumberTwoTeamWipe(bool duelActive)
        {
            return duelActive;
        }

        // Spec §7.1: Cultist exempt from Past Bullet, max one fs_coop entry strictly at queue tail.
        public static SequentialPastCandidate[] OrderSequentialPastQueue(SequentialPastCandidate[] rawCandidates)
        {
            if (rawCandidates == null || rawCandidates.Length == 0)
                return new SequentialPastCandidate[0];
            System.Collections.Generic.List<SequentialPastCandidate> ordered =
                new System.Collections.Generic.List<SequentialPastCandidate>();
            bool hasCoopPast = false;
            SequentialPastCandidate coopTail = new SequentialPastCandidate();
            for (int i = 0; i < rawCandidates.Length; i++)
            {
                SequentialPastCandidate c = rawCandidates[i];
                if (c.IsCoopPast)
                {
                    if (!hasCoopPast)
                    {
                        hasCoopPast = true;
                        coopTail = c;
                    }
                    continue;
                }
                if (!c.HoldsPastBullet) continue;
                ordered.Add(c);
            }
            if (hasCoopPast) ordered.Add(coopTail);
            return ordered.ToArray();
        }

        // Spec §7.3: Bullet's finalFightGunIds=[-1] leaves 0 guns in fs_coop; fall back to 417 / 813 ONLY in fs_coop.
        public static int ResolveBulletCoopPastFallbackGunId(bool isCoopPast, int characterIdentity,
            int currentGunCount, bool usingAlternateStartingGuns, int[] startingGunIds, int[] startingAlternateGunIds)
        {
            const int BulletIdentity = 8; // PlayableCharacters.Bullet (0=Pilot..6=Guide,7=CoopCultist,8=Bullet)
            const int BlasphemyDefaultId = 417;
            const int BlasphemyAltId = 813;
            if (!isCoopPast || characterIdentity != BulletIdentity || currentGunCount > 0) return -1;
            if (usingAlternateStartingGuns)
            {
                if (startingAlternateGunIds != null && startingAlternateGunIds.Length > 0 && startingAlternateGunIds[0] >= 0)
                    return startingAlternateGunIds[0];
                return BlasphemyAltId;
            }
            if (startingGunIds != null && startingGunIds.Length > 0 && startingGunIds[0] >= 0)
                return startingGunIds[0];
            return BlasphemyDefaultId;
        }

        // Spec §7.5: Evaluate FFA combat batch outcome after applying hits/departures to batch-start alive set.
        public static DuelBatchDecision EvaluateDuelBatchOutcome(
            byte batchStartAliveMask, byte aliveAfterHitsAndLeavesMask, bool allRemainingDeparted,
            out int winnerSlot, out byte overtimeResetMask)
        {
            winnerSlot = -1;
            overtimeResetMask = 0;
            int aliveCount = BitCount(aliveAfterHitsAndLeavesMask);
            if (aliveCount >= 2) return DuelBatchDecision.ContinueFight;
            if (aliveCount == 1)
            {
                winnerSlot = LowestSlot(aliveAfterHitsAndLeavesMask);
                return DuelBatchDecision.DeclareWinner;
            }
            // aliveCount == 0:
            // If everyone left/disconnected rather than dying together, abort with no winner.
            if (allRemainingDeparted || BitCount(batchStartAliveMask) == 0)
                return DuelBatchDecision.AbortNoParticipants;
            // All-dead in same batch -> overtime resets ONLY the last-alive batch players.
            overtimeResetMask = batchStartAliveMask;
            return DuelBatchDecision.StartOvertime;
        }

        // Spec §7.5: Terminal-candidate hard timeout (300-500ms, never extended by new packets).
        public static bool TerminalCandidateExpired(float now, float hardDeadline)
        {
            return hardDeadline >= 0f && now >= hardDeadline;
        }

        // Spec §7.6: Dialogue speaker confirmation priority & 20s unscaled host manual continue.
        public static bool CanAdvanceDialogue(int senderSlot, int speakerSlot, bool speakerConnected,
            float lineElapsedUnscaled, float hostFallbackSeconds)
        {
            if (senderSlot < 0 || senderSlot > 3) return false;
            if (speakerConnected && senderSlot == speakerSlot) return true;
            if (!speakerConnected && senderSlot == 0) return true;
            if (senderSlot == 0 && lineElapsedUnscaled >= hostFallbackSeconds) return true;
            return false;
        }

        // Spec §7.7: Cultist Past completion reward eligibility (locked on legal champion).
        public static bool ShouldGrantCultistAltCostume(bool isWinner, bool isCultistCharacter)
        {
            return isWinner && isCultistCharacter;
        }

        private static bool InsideBox(float positionX, float positionY, float minX, float maxX,
            float minY, float maxY)
        {
            return positionX >= minX && positionX <= maxX && positionY >= minY && positionY <= maxY;
        }

        private static bool ClipAxis(float start, float end, float min, float max,
            ref float near, ref float far)
        {
            float delta = end - start;
            if (Math.Abs(delta) < 0.000001f) return start >= min && start <= max;
            float first = (min - start) / delta;
            float second = (max - start) / delta;
            if (first > second)
            {
                float swap = first;
                first = second;
                second = swap;
            }
            if (first > near) near = first;
            if (second < far) far = second;
            return near <= far;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
