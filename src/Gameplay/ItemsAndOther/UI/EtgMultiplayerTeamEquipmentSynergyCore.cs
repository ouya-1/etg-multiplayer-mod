using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Pure, Unity-free synergy matching and layout helper for the Tab-map team equipment overlay
    // and the minimap dock tooltip teammate-synergy hints.
    // Read-only analysis only: never triggers native PlayerStats recalculation.
    internal enum TeamEquipmentExchangeDirection
    {
        Either = 0,
        GiveToPartner = 1,
        ReceiveFromPartner = 2,
        Blocked = 3
    }

    internal sealed class TeamEquipmentSynergyRule
    {
        public int SynergyIndex;
        public string Name = "";
        public int[] MandatoryGunIds = EmptyIds;
        public int[] MandatoryItemIds = EmptyIds;
        public int[] OptionalGunIds = EmptyIds;
        public int[] OptionalItemIds = EmptyIds;
        public int NumberObjectsRequired = 2;
        public bool RequiresAtLeastOneGunAndOneItem;
        public bool IgnoreLichEyeBullets;

        internal static readonly int[] EmptyIds = new int[0];

        public bool ContainsPickup(int pickupId)
        {
            return ContainsId(MandatoryGunIds, pickupId)
                || ContainsId(MandatoryItemIds, pickupId)
                || ContainsId(OptionalGunIds, pickupId)
                || ContainsId(OptionalItemIds, pickupId);
        }

        private static bool ContainsId(int[] ids, int pickupId)
        {
            if (ids == null) return false;
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] == pickupId) return true;
            return false;
        }
    }

    internal sealed class TeamEquipmentMember
    {
        public int Slot;
        public string DisplayName = "";
        public bool IsLocal;
        public bool IsDowned;
        public bool HasSynergyCompletionItem;
        public bool EverHadMap;
        public readonly List<int> ItemIds = new List<int>();
        public readonly HashSet<int> ItemIdSet = new HashSet<int>();
        public readonly HashSet<int> UndroppableIds = new HashSet<int>();
    }

    internal sealed class TeamEquipmentExchangeMatch
    {
        public int SynergyIndex;
        public string SynergyName = "";
        public int PartnerSlot;
        public string PartnerName = "";
        public readonly List<int> PartnerItemIds = new List<int>();
        public TeamEquipmentExchangeDirection Direction;

        public bool IsActionable
        {
            get { return Direction != TeamEquipmentExchangeDirection.Blocked; }
        }
    }

    internal sealed class TeamEquipmentActiveMatch
    {
        public int SynergyIndex;
        public string SynergyName = "";
        public readonly List<int> PairedItemIds = new List<int>();
    }

    internal sealed class TeamEquipmentItemAnalysis
    {
        public int OwnerSlot;
        public int PickupId;
        public readonly List<TeamEquipmentExchangeMatch> ExchangeMatches = new List<TeamEquipmentExchangeMatch>();
        public readonly List<TeamEquipmentActiveMatch> ActiveMatches = new List<TeamEquipmentActiveMatch>();
        public bool HasActionableExchange;
    }

    internal sealed class TeamEquipmentPartyAnalysis
    {
        public readonly List<TeamEquipmentMember> Members = new List<TeamEquipmentMember>();
        public readonly Dictionary<long, TeamEquipmentItemAnalysis> BySlotAndItem =
            new Dictionary<long, TeamEquipmentItemAnalysis>();
        public int TotalActionableSynergyPairs;

        public TeamEquipmentItemAnalysis Find(int slot, int pickupId)
        {
            TeamEquipmentItemAnalysis result;
            return BySlotAndItem.TryGetValue(TeamEquipmentSynergyCore.MakeItemKey(slot, pickupId), out result)
                ? result
                : null;
        }

        public void CollectLinkedHighlights(int ownerSlot, int pickupId, HashSet<long> destination)
        {
            if (destination == null) return;
            destination.Clear();
            TeamEquipmentItemAnalysis analysis = Find(ownerSlot, pickupId);
            if (analysis == null) return;
            for (int i = 0; i < analysis.ExchangeMatches.Count; i++)
            {
                TeamEquipmentExchangeMatch match = analysis.ExchangeMatches[i];
                for (int j = 0; j < match.PartnerItemIds.Count; j++)
                    destination.Add(TeamEquipmentSynergyCore.MakeItemKey(match.PartnerSlot, match.PartnerItemIds[j]));
            }
        }
    }

    internal static class TeamEquipmentSynergyCore
    {
        internal const int DefaultMapItemId = 137;

        internal static long MakeItemKey(int slot, int pickupId)
        {
            return ((long)slot << 32) | (uint)pickupId;
        }

        internal static void ParseEquipmentIds(string equipText, List<int> orderedDestination, HashSet<int> setDestination)
        {
            if (orderedDestination != null) orderedDestination.Clear();
            if (setDestination != null) setDestination.Clear();
            if (string.IsNullOrEmpty(equipText)) return;

            int length = equipText.Length;
            int index = 0;
            while (index < length)
            {
                while (index < length && (equipText[index] == ',' || char.IsWhiteSpace(equipText[index])))
                    index++;
                int start = index;
                while (index < length && equipText[index] != ',')
                    index++;
                int end = index;
                while (end > start && char.IsWhiteSpace(equipText[end - 1]))
                    end--;
                if (end > start)
                {
                    int id;
                    if (int.TryParse(equipText.Substring(start, end - start), out id) && id > 0)
                    {
                        bool added = setDestination == null
                            ? (orderedDestination == null || !orderedDestination.Contains(id))
                            : setDestination.Add(id);
                        if (added && orderedDestination != null)
                            orderedDestination.Add(id);
                    }
                }
            }
        }

        internal static TeamEquipmentPartyAnalysis Analyze(
            IList<TeamEquipmentMember> members,
            IList<TeamEquipmentSynergyRule> rules,
            int mapItemId)
        {
            TeamEquipmentPartyAnalysis party = new TeamEquipmentPartyAnalysis();
            if (members == null || members.Count == 0) return party;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i] != null) party.Members.Add(members[i]);
            }
            if (rules == null || rules.Count == 0) return party;

            // Index rules by pickupId so we only evaluate rules relevant to items actually held by the party.
            Dictionary<int, List<TeamEquipmentSynergyRule>> rulesByPickup =
                new Dictionary<int, List<TeamEquipmentSynergyRule>>();
            HashSet<int> partyPickups = new HashSet<int>();
            for (int m = 0; m < party.Members.Count; m++)
            {
                List<int> items = party.Members[m].ItemIds;
                for (int i = 0; i < items.Count; i++)
                    partyPickups.Add(items[i]);
            }
            for (int r = 0; r < rules.Count; r++)
            {
                TeamEquipmentSynergyRule rule = rules[r];
                if (rule == null) continue;
                IndexRuleIds(rulesByPickup, partyPickups, rule, rule.MandatoryGunIds);
                IndexRuleIds(rulesByPickup, partyPickups, rule, rule.MandatoryItemIds);
                IndexRuleIds(rulesByPickup, partyPickups, rule, rule.OptionalGunIds);
                IndexRuleIds(rulesByPickup, partyPickups, rule, rule.OptionalItemIds);
            }

            HashSet<string> distinctActionablePairs = new HashSet<string>();
            HashSet<int> combinedScratch = new HashSet<int>();
            List<int> partnerRelevantScratch = new List<int>();

            for (int m = 0; m < party.Members.Count; m++)
            {
                TeamEquipmentMember owner = party.Members[m];
                for (int i = 0; i < owner.ItemIds.Count; i++)
                {
                    int pickupId = owner.ItemIds[i];
                    List<TeamEquipmentSynergyRule> candidateRules;
                    if (!rulesByPickup.TryGetValue(pickupId, out candidateRules) || candidateRules.Count == 0)
                        continue;

                    TeamEquipmentItemAnalysis itemAnalysis = new TeamEquipmentItemAnalysis
                    {
                        OwnerSlot = owner.Slot,
                        PickupId = pickupId
                    };
                    bool ownerCanDrop = !owner.UndroppableIds.Contains(pickupId);

                    for (int r = 0; r < candidateRules.Count; r++)
                    {
                        TeamEquipmentSynergyRule rule = candidateRules[r];
                        bool ownerHasNow = SatisfiesRule(owner.ItemIdSet, owner.HasSynergyCompletionItem, owner.EverHadMap, mapItemId, rule);
                        if (ownerHasNow)
                        {
                            TeamEquipmentActiveMatch activeMatch = new TeamEquipmentActiveMatch
                            {
                                SynergyIndex = rule.SynergyIndex,
                                SynergyName = rule.Name ?? ""
                            };
                            CollectMemberRuleItems(owner, rule, pickupId, activeMatch.PairedItemIds);
                            itemAnalysis.ActiveMatches.Add(activeMatch);
                            continue;
                        }

                        // Evaluate item-to-item exchange opportunities with every other member.
                        // Intentionally passes applyLichEye=false so Gunslinger/Lich's Eye Bullets
                        // does not produce false "every gun synergizes with Gunslinger" noise.
                        for (int p = 0; p < party.Members.Count; p++)
                        {
                            if (p == m) continue;
                            TeamEquipmentMember partner = party.Members[p];

                            // Skip if partner already completes this synergy on their own (without Lich Eye).
                            if (SatisfiesRule(partner.ItemIdSet, false, partner.EverHadMap, mapItemId, rule))
                                continue;

                            partnerRelevantScratch.Clear();
                            CollectMemberRuleItems(partner, rule, pickupId, partnerRelevantScratch);
                            if (partnerRelevantScratch.Count == 0)
                                continue;

                            // Direction A: owner drops pickupId for partner to pick up.
                            bool dirA = false;
                            if (!partner.ItemIdSet.Contains(pickupId))
                            {
                                combinedScratch.Clear();
                                foreach (int id in partner.ItemIdSet) combinedScratch.Add(id);
                                combinedScratch.Add(pickupId);
                                dirA = SatisfiesRule(combinedScratch, false, partner.EverHadMap, mapItemId, rule);
                            }

                            // Direction B: partner drops their relevant item(s) for owner to pick up.
                            bool dirB = false;
                            combinedScratch.Clear();
                            foreach (int id in owner.ItemIdSet) combinedScratch.Add(id);
                            bool addedAny = false;
                            for (int k = 0; k < partnerRelevantScratch.Count; k++)
                                if (combinedScratch.Add(partnerRelevantScratch[k])) addedAny = true;
                            if (addedAny)
                                dirB = SatisfiesRule(combinedScratch, false, owner.EverHadMap, mapItemId, rule);

                            if (!dirA && !dirB) continue;

                            bool partnerCanDropAll = true;
                            for (int k = 0; k < partnerRelevantScratch.Count; k++)
                            {
                                if (partner.UndroppableIds.Contains(partnerRelevantScratch[k]))
                                {
                                    partnerCanDropAll = false;
                                    break;
                                }
                            }

                            bool canGive = dirA && ownerCanDrop;
                            bool canReceive = dirB && partnerCanDropAll;
                            TeamEquipmentExchangeDirection direction;
                            if (canGive && canReceive) direction = TeamEquipmentExchangeDirection.Either;
                            else if (canGive) direction = TeamEquipmentExchangeDirection.GiveToPartner;
                            else if (canReceive) direction = TeamEquipmentExchangeDirection.ReceiveFromPartner;
                            else direction = TeamEquipmentExchangeDirection.Blocked;

                            TeamEquipmentExchangeMatch match = new TeamEquipmentExchangeMatch
                            {
                                SynergyIndex = rule.SynergyIndex,
                                SynergyName = rule.Name ?? "",
                                PartnerSlot = partner.Slot,
                                PartnerName = partner.DisplayName ?? "",
                                Direction = direction
                            };
                            for (int k = 0; k < partnerRelevantScratch.Count; k++)
                                match.PartnerItemIds.Add(partnerRelevantScratch[k]);

                            itemAnalysis.ExchangeMatches.Add(match);
                            if (match.IsActionable)
                            {
                                itemAnalysis.HasActionableExchange = true;
                                int lo = owner.Slot < partner.Slot ? owner.Slot : partner.Slot;
                                int hi = owner.Slot < partner.Slot ? partner.Slot : owner.Slot;
                                distinctActionablePairs.Add(rule.SynergyIndex + ":" + lo + ":" + hi);
                            }
                        }
                    }

                    if (itemAnalysis.ExchangeMatches.Count > 0 || itemAnalysis.ActiveMatches.Count > 0)
                        party.BySlotAndItem[MakeItemKey(owner.Slot, pickupId)] = itemAnalysis;
                }
            }

            party.TotalActionableSynergyPairs = distinctActionablePairs.Count;
            return party;
        }

        // Evaluates a ground/shop pickup not yet held by a teammate: returns synergies that a remote
        // teammate would immediately complete by picking up (or being dropped) this pickup.
        // Uses applyLichEye=false to avoid false positives on Gunslinger / Lich's Eye Bullets.
        internal static List<TeamEquipmentExchangeMatch> FindGroundPickupSynergies(
            int pickupId,
            IList<TeamEquipmentMember> members,
            IList<TeamEquipmentSynergyRule> rules,
            int mapItemId)
        {
            List<TeamEquipmentExchangeMatch> matches = new List<TeamEquipmentExchangeMatch>();
            if (pickupId <= 0 || members == null || members.Count == 0 || rules == null || rules.Count == 0)
                return matches;

            List<TeamEquipmentSynergyRule> candidateRules = null;
            for (int r = 0; r < rules.Count; r++)
            {
                TeamEquipmentSynergyRule rule = rules[r];
                if (rule == null || !rule.ContainsPickup(pickupId)) continue;
                if (candidateRules == null) candidateRules = new List<TeamEquipmentSynergyRule>();
                candidateRules.Add(rule);
            }
            if (candidateRules == null || candidateRules.Count == 0)
                return matches;

            HashSet<int> combinedScratch = new HashSet<int>();
            List<int> partnerRelevantScratch = new List<int>();

            for (int m = 0; m < members.Count; m++)
            {
                TeamEquipmentMember member = members[m];
                if (member == null || member.IsLocal) continue;
                if (member.ItemIdSet.Contains(pickupId)) continue;

                for (int r = 0; r < candidateRules.Count; r++)
                {
                    TeamEquipmentSynergyRule rule = candidateRules[r];
                    if (SatisfiesRule(member.ItemIdSet, false, member.EverHadMap, mapItemId, rule))
                        continue;

                    partnerRelevantScratch.Clear();
                    CollectMemberRuleItems(member, rule, pickupId, partnerRelevantScratch);
                    if (partnerRelevantScratch.Count == 0)
                        continue;

                    combinedScratch.Clear();
                    foreach (int id in member.ItemIdSet) combinedScratch.Add(id);
                    combinedScratch.Add(pickupId);
                    if (!SatisfiesRule(combinedScratch, false, member.EverHadMap, mapItemId, rule))
                        continue;

                    TeamEquipmentExchangeMatch match = new TeamEquipmentExchangeMatch
                    {
                        SynergyIndex = rule.SynergyIndex,
                        SynergyName = rule.Name ?? "",
                        PartnerSlot = member.Slot,
                        PartnerName = member.DisplayName ?? "",
                        Direction = TeamEquipmentExchangeDirection.GiveToPartner
                    };
                    for (int k = 0; k < partnerRelevantScratch.Count; k++)
                        match.PartnerItemIds.Add(partnerRelevantScratch[k]);
                    matches.Add(match);
                }
            }

            return matches;
        }

        private static void IndexRuleIds(
            Dictionary<int, List<TeamEquipmentSynergyRule>> index,
            HashSet<int> partyPickups,
            TeamEquipmentSynergyRule rule,
            int[] ids)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Length; i++)
            {
                int id = ids[i];
                if (!partyPickups.Contains(id)) continue;
                List<TeamEquipmentSynergyRule> list;
                if (!index.TryGetValue(id, out list))
                {
                    list = new List<TeamEquipmentSynergyRule>();
                    index[id] = list;
                }
                if (!list.Contains(rule)) list.Add(rule);
            }
        }

        private static void CollectMemberRuleItems(
            TeamEquipmentMember member,
            TeamEquipmentSynergyRule rule,
            int excludePickupId,
            List<int> destination)
        {
            for (int i = 0; i < member.ItemIds.Count; i++)
            {
                int id = member.ItemIds[i];
                if (id == excludePickupId) continue;
                if (rule.ContainsPickup(id) && !destination.Contains(id))
                    destination.Add(id);
            }
        }

        internal static bool SatisfiesRule(
            HashSet<int> owned,
            bool applyLichEye,
            bool everHadMap,
            int mapItemId,
            TeamEquipmentSynergyRule rule)
        {
            if (owned == null || rule == null) return false;
            bool lich = applyLichEye && !rule.IgnoreLichEyeBullets;

            int mandGunHave = CountOwned(owned, everHadMap, mapItemId, rule.MandatoryGunIds);
            int mandItemHave = CountOwned(owned, everHadMap, mapItemId, rule.MandatoryItemIds);
            int optGunHave = CountOwned(owned, everHadMap, mapItemId, rule.OptionalGunIds);
            int optItemHave = CountOwned(owned, everHadMap, mapItemId, rule.OptionalItemIds);

            int mandGunTotal = rule.MandatoryGunIds != null ? rule.MandatoryGunIds.Length : 0;
            int mandItemTotal = rule.MandatoryItemIds != null ? rule.MandatoryItemIds.Length : 0;
            int optGunTotal = rule.OptionalGunIds != null ? rule.OptionalGunIds.Length : 0;
            int optItemTotal = rule.OptionalItemIds != null ? rule.OptionalItemIds.Length : 0;

            bool singleMandatoryItemWithOptGun = mandItemTotal > 0 && mandGunTotal == 0
                && optGunTotal > 0 && optItemTotal == 0;
            if (((mandGunTotal > 0 && mandGunHave > 0) || (singleMandatoryItemWithOptGun && optGunHave > 0)) && lich)
            {
                mandGunHave++;
                mandItemHave++;
            }
            if (mandGunHave < mandGunTotal || mandItemHave < mandItemTotal)
                return false;

            int totalObjects = mandItemTotal + mandGunTotal + optGunHave + optItemHave;
            int gunObjects = mandGunTotal + optGunHave;
            int itemObjects = mandItemTotal + optItemHave;

            if (gunObjects > 0
                && (mandGunTotal > 0 || singleMandatoryItemWithOptGun || (rule.RequiresAtLeastOneGunAndOneItem && gunObjects > 0))
                && lich)
            {
                itemObjects++;
                gunObjects++;
                totalObjects += 2;
            }

            if (rule.RequiresAtLeastOneGunAndOneItem
                && (optGunTotal + mandGunTotal > 0)
                && (optItemTotal + mandItemTotal > 0)
                && (gunObjects < 1 || itemObjects < 1))
            {
                return false;
            }

            int required = rule.NumberObjectsRequired > 2 ? rule.NumberObjectsRequired : 2;
            return totalObjects >= required;
        }

        private static int CountOwned(HashSet<int> owned, bool everHadMap, int mapItemId, int[] ids)
        {
            if (ids == null || ids.Length == 0) return 0;
            int count = 0;
            for (int i = 0; i < ids.Length; i++)
            {
                int id = ids[i];
                if (owned.Contains(id) || (mapItemId > 0 && id == mapItemId && everHadMap))
                    count++;
            }
            return count;
        }

        // ---------- Pure UI Geometry Helpers ----------

        internal static void ComputeTopButtonBounds(
            float screenWidth,
            float screenHeight,
            float scale,
            float desiredWidth,
            out float x,
            out float y,
            out float width,
            out float height)
        {
            float s = scale > 0.25f ? scale : 1f;
            height = 28f * s;
            width = desiredWidth > 0f ? desiredWidth : 156f * s;
            float maxW = screenWidth - 24f * s;
            if (width > maxW && maxW > 60f) width = maxW;
            x = (screenWidth - width) * 0.5f;
            float topMargin = 14f * s;
            float safeMaxY = screenHeight * 0.11f - height;
            y = safeMaxY > topMargin ? Math.Min(topMargin + 4f * s, safeMaxY) : topMargin;
        }

        internal static void ComputeOverlayPanelBounds(
            float screenWidth,
            float screenHeight,
            float scale,
            float topButtonBottom,
            out float x,
            out float y,
            out float width,
            out float height)
        {
            float s = scale > 0.25f ? scale : 1f;
            float padX = Math.Max(20f * s, screenWidth * 0.08f);
            width = Math.Min(920f * s, Math.Max(360f * s, screenWidth - padX * 2f));
            if (width > screenWidth - 24f * s) width = Math.Max(220f, screenWidth - 24f * s);

            float topStart = Math.Max(topButtonBottom + 10f * s, screenHeight * 0.10f);
            float bottomMargin = Math.Max(24f * s, screenHeight * 0.09f);
            float maxHeight = Math.Max(200f, screenHeight - topStart - bottomMargin);
            height = Math.Min(620f * s, maxHeight);

            x = (screenWidth - width) * 0.5f;
            y = topStart + Math.Max(0f, (maxHeight - height) * 0.35f);
        }

        internal static void ComputeFloatingTooltipBounds(
            float anchorX,
            float anchorY,
            float anchorW,
            float anchorH,
            float tipW,
            float tipH,
            float screenW,
            float screenH,
            float margin,
            float gap,
            out float x,
            out float y)
        {
            // Prefer right of the hovered tile; flip to left if it overflows right edge.
            float rightX = anchorX + anchorW + gap;
            float leftX = anchorX - gap - tipW;
            if (rightX + tipW + margin <= screenW)
                x = rightX;
            else if (leftX >= margin)
                x = leftX;
            else
                x = Math.Max(margin, Math.Min(screenW - margin - tipW, anchorX + (anchorW - tipW) * 0.5f));

            // Align top with tile, clamped inside screen.
            y = anchorY - 4f;
            if (y + tipH + margin > screenH)
                y = screenH - margin - tipH;
            if (y < margin)
                y = margin;
        }
    }
}
