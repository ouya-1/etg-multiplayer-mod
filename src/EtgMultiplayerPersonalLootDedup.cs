using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool personalLootDedupHooksInstalled;

        private void InstallPersonalLootDedupHooks(Harmony harmony)
        {
            if (personalLootDedupHooksInstalled || harmony == null) return;
            try
            {
                MethodInfo getItem = AccessTools.Method(typeof(LootData), "GetItemForPlayer",
                    new Type[]
                    {
                        typeof(PlayerController),
                        typeof(GenericLootTable),
                        typeof(List<GameObject>),
                        typeof(int),
                        typeof(bool),
                        typeof(PickupObject.ItemQuality?),
                        typeof(System.Random)
                    });
                if (getItem == null) getItem = AccessTools.Method(typeof(LootData), "GetItemForPlayer");
                if (getItem != null)
                {
                    harmony.Patch(getItem, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "LootDataGetItemForPlayerPrefix",
                        BindingFlags.Public | BindingFlags.Static)));
                    LogBoth("Personal loot dedup hook installed: LootData.GetItemForPlayer");
                }
                else
                {
                    LogBoth("Personal loot dedup hook skipped: LootData.GetItemForPlayer not found.");
                }
            }
            catch (Exception e)
            {
                LogBoth("Personal loot dedup hook failed: " + e.Message);
            }
            personalLootDedupHooksInstalled = true;
        }

        private void ResetPersonalLootRunHistory()
        {
            personalSlotSeenPickups.Clear();
        }

        private void RecordPersonalSlotEquipmentText(int slot, string equipText)
        {
            if (slot < 0 || slot > MaxPeers || string.IsNullOrEmpty(equipText)) return;
            HashSet<int> seen;
            if (!personalSlotSeenPickups.TryGetValue(slot, out seen))
            {
                seen = new HashSet<int>();
                personalSlotSeenPickups[slot] = seen;
            }
            if (seen.Count >= 1024) return;
            PersonalLootDedupRules.ParseEquipmentIds(equipText, seen);
        }

        private static void CollectLocalPlayerOwnedIds(PlayerController player, HashSet<int> owned)
        {
            if (player == null || owned == null) return;
            if (player.healthHaver != null && player.healthHaver.HasCrest && GlobalItemIds.CathedralCrest > 0)
                owned.Add(GlobalItemIds.CathedralCrest);
            if (player.inventory != null && player.inventory.AllGuns != null)
            {
                for (int i = 0; i < player.inventory.AllGuns.Count; i++)
                {
                    Gun gun = player.inventory.AllGuns[i];
                    if (gun != null && gun.PickupObjectId > 0) owned.Add(gun.PickupObjectId);
                }
            }
            if (player.activeItems != null)
            {
                for (int i = 0; i < player.activeItems.Count; i++)
                {
                    PlayerItem active = player.activeItems[i];
                    if (active != null && active.PickupObjectId > 0) owned.Add(active.PickupObjectId);
                }
            }
            if (player.passiveItems != null)
            {
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    PassiveItem passive = player.passiveItems[i];
                    if (passive != null && passive.PickupObjectId > 0) owned.Add(passive.PickupObjectId);
                }
            }
        }

        partial void CollectPersonalSlotOwnedIds(int slot, HashSet<int> owned)
        {
            if (owned == null || slot < 0 || slot > MaxPeers) return;
            if (slot == 0 && GameManager.HasInstance && GameManager.Instance != null)
                CollectLocalPlayerOwnedIds(GameManager.Instance.PrimaryPlayer, owned);
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null
                && !string.IsNullOrEmpty(vitals.equipText))
            {
                PersonalLootDedupRules.ParseEquipmentIds(vitals.equipText, owned);
            }
        }

        private static void MarkAcquiredEquipmentEncountered(PickupObject pickup)
        {
            if (pickup == null || !GameStatsManager.HasInstance || GameStatsManager.Instance == null) return;
            byte kind = EquipmentKind(pickup);
            if (kind != 1 && kind != 2 && kind != 3) return;
            bool isSpice = pickup is SpiceItem || pickup.PickupObjectId == GlobalItemIds.Spice;
            bool isMastery = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.Dungeon != null
                && pickup.PickupObjectId == GameManager.Instance.Dungeon.BossMasteryTokenItemId;
            EncounterTrackable trackable = pickup.encounterTrackable;
            if (trackable == null) trackable = pickup.GetComponent<EncounterTrackable>();
            if (trackable == null || string.IsNullOrEmpty(trackable.EncounterGuid)) return;
            int diff = GameStatsManager.Instance.QueryEncounterableDifferentiator(trackable);
            if (PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(
                true, isSpice, isMastery, trackable.IgnoreDifferentiator, diff))
            {
                GameStatsManager.Instance.SingleIncrementDifferentiator(trackable);
            }
        }

        private static void SyncPlayerOwnedEncounterDifferentiators(PlayerController player)
        {
            if (player == null || !GameStatsManager.HasInstance || GameStatsManager.Instance == null) return;
            if (player.inventory != null && player.inventory.AllGuns != null)
            {
                for (int i = 0; i < player.inventory.AllGuns.Count; i++)
                    MarkAcquiredEquipmentEncountered(player.inventory.AllGuns[i]);
            }
            if (player.passiveItems != null)
            {
                for (int i = 0; i < player.passiveItems.Count; i++)
                    MarkAcquiredEquipmentEncountered(player.passiveItems[i]);
            }
            if (player.activeItems != null)
            {
                for (int i = 0; i < player.activeItems.Count; i++)
                    MarkAcquiredEquipmentEncountered(player.activeItems[i]);
            }
        }

        public static void LootDataGetItemForPlayerPrefix(PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || player == null) return;
            try
            {
                SyncPlayerOwnedEncounterDifferentiators(player);
            }
            catch (Exception) { }
        }
    }
}
