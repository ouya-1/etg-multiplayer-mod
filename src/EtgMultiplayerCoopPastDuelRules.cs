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

        public static bool SegmentHitsBox(float startX, float startY, float endX, float endY,
            float centerX, float centerY, float halfWidth, float halfHeight)
        {
            if (!Finite(startX) || !Finite(startY) || !Finite(endX) || !Finite(endY)
                || !Finite(centerX) || !Finite(centerY) || !Finite(halfWidth) || !Finite(halfHeight)
                || halfWidth < 0f || halfHeight < 0f) return false;
            float minX = centerX - halfWidth;
            float maxX = centerX + halfWidth;
            float minY = centerY - halfHeight;
            float maxY = centerY + halfHeight;
            if (InsideBox(startX, startY, minX, maxX, minY, maxY)
                || InsideBox(endX, endY, minX, maxX, minY, maxY)) return true;
            float near = 0f;
            float far = 1f;
            if (!ClipAxis(startX, endX, minX, maxX, ref near, ref far)) return false;
            if (!ClipAxis(startY, endY, minY, maxY, ref near, ref far)) return false;
            return near <= far;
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
