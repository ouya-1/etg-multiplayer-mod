using System.Collections.Generic;
using System.Globalization;

namespace EtgMultiplayer
{
    /// <summary>
    /// Pure helper rules for per-player personal loot deduplication and encounter tracking.
    /// </summary>
    internal static class PersonalLootDedupRules
    {
        internal const int JunkId = 127;
        internal const int JunkTruthId = 148;
        internal const int GlassGuonStoneId = 565;
        internal const int GoldJunkId = 641;

        // Resourceful Rat chest exclusive 4-piece set (ss_resourcefulrat):
        // Elimentaler (626), Partially-Eaten Cheese (662), Resourceful Sack (663), Rat Boots (667).
        internal const int ElimentalerId = 626;
        internal const int PartiallyEatenCheeseId = 662;
        internal const int ResourcefulSackId = 663;
        internal const int RatBootsId = 667;

        /// <summary>
        /// Stackable passives such as Junk and Glass Guon Stone should be distributed as exact copies
        /// rather than rerolled or blocked as duplicates.
        /// </summary>
        internal static bool IsStackableExactCopyPassive(int pickupId)
        {
            return pickupId == JunkId || pickupId == JunkTruthId
                || pickupId == GlassGuonStoneId || pickupId == GoldJunkId;
        }

        /// <summary>
        /// Resourceful Rat chest items are a fixed 4-piece set earned by spending Rat Keys;
        /// each player must receive the exact set piece rather than a rerolled A/S pool item.
        /// </summary>
        internal static bool IsRatChestExactCopyItem(int pickupId)
        {
            return pickupId == ElimentalerId || pickupId == PartiallyEatenCheeseId
                || pickupId == ResourcefulSackId || pickupId == RatBootsId;
        }

        /// <summary>
        /// Parses a comma-separated equipment id string into destination without LINQ allocations.
        /// </summary>
        internal static void ParseEquipmentIds(string equipText, HashSet<int> destination)
        {
            if (string.IsNullOrEmpty(equipText) || destination == null) return;
            int length = equipText.Length;
            int index = 0;
            while (index < length)
            {
                while (index < length && (equipText[index] == ',' || char.IsWhiteSpace(equipText[index]))) index++;
                if (index >= length) break;
                int start = index;
                while (index < length && equipText[index] != ',') index++;
                int end = index;
                while (end > start && char.IsWhiteSpace(equipText[end - 1])) end--;
                int id;
                if (end > start && int.TryParse(equipText.Substring(start, end - start),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                    && id > 0 && id <= ushort.MaxValue)
                {
                    destination.Add(id);
                }
            }
        }

        /// <summary>
        /// Selects the highest-priority non-empty candidate pool:
        /// fresh+unseen+unowned -> fresh+unowned -> unseen+unowned -> unowned -> fresh -> full pool.
        /// </summary>
        internal static List<int> SelectCandidatePool(
            List<int> freshUnseenUnowned,
            List<int> freshUnowned,
            List<int> unseenUnowned,
            List<int> unowned,
            List<int> freshPool,
            List<int> pool)
        {
            if (freshUnseenUnowned != null && freshUnseenUnowned.Count > 0) return freshUnseenUnowned;
            if (freshUnowned != null && freshUnowned.Count > 0) return freshUnowned;
            if (unseenUnowned != null && unseenUnowned.Count > 0) return unseenUnowned;
            if (unowned != null && unowned.Count > 0) return unowned;
            if (freshPool != null && freshPool.Count > 0) return freshPool;
            return pool;
        }

        /// <summary>
        /// Returns true when an acquired piece of equipment should record an encounter differentiator
        /// so vanilla loot tables do not re-roll an already-held gun or item.
        /// </summary>
        internal static bool ShouldRecordEncounterDifferentiator(
            bool isEquipment,
            bool isSpice,
            bool isMasteryToken,
            bool ignoreDifferentiator,
            int currentDifferentiator)
        {
            return ShouldRecordEncounterDifferentiator(
                isEquipment, isSpice, isMasteryToken, false, ignoreDifferentiator, currentDifferentiator);
        }

        internal static bool ShouldRecordEncounterDifferentiator(
            bool isEquipment,
            bool isSpice,
            bool isMasteryToken,
            bool isStackablePassive,
            bool ignoreDifferentiator,
            int currentDifferentiator)
        {
            return isEquipment && !isSpice && !isMasteryToken && !isStackablePassive
                && !ignoreDifferentiator && currentDifferentiator < 1;
        }
    }
}
