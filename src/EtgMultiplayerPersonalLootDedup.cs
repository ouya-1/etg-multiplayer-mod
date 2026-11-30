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

        private void InstallDedupPrefix(Harmony harmony, string label, MethodInfo target, string prefixName)
        {
            try
            {
                if (target == null)
                {
                    LogBoth("Personal loot dedup hook skipped: " + label + " not found.");
                    return;
                }
                MethodInfo prefix = typeof(EtgMultiplayerPlugin).GetMethod(prefixName,
                    BindingFlags.Public | BindingFlags.Static);
                if (prefix == null)
                {
                    LogBoth("Personal loot dedup hook skipped: " + prefixName + " not found.");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(prefix));
                LogBoth("Personal loot dedup hook installed: " + label);
            }
            catch (Exception e)
            {
                LogBoth("Personal loot dedup hook failed (" + label + "): " + e.Message);
            }
        }

        private void InstallPersonalLootDedupHooks(Harmony harmony)
        {
            if (personalLootDedupHooksInstalled || harmony == null) return;
            MethodInfo lootDataGetItem = AccessTools.Method(typeof(LootData), "GetItemForPlayer",
                new Type[]
                {
                    typeof(PlayerController),
                    typeof(GenericLootTable),
                    typeof(List<GameObject>),
                    typeof(int),
                    typeof(bool),
                    typeof(PickupObject.ItemQuality?),
                    typeof(System.Random)
                }) ?? AccessTools.Method(typeof(LootData), "GetItemForPlayer");
            InstallDedupPrefix(harmony, "LootData.GetItemForPlayer", lootDataGetItem, "LootDataGetItemForPlayerPrefix");

            MethodInfo rewardManagerGetItem = AccessTools.Method(typeof(RewardManager), "GetItemForPlayer",
                new Type[]
                {
                    typeof(PlayerController),
                    typeof(GenericLootTable),
                    typeof(PickupObject.ItemQuality),
                    typeof(List<GameObject>),
                    typeof(bool),
                    typeof(System.Random),
                    typeof(bool),
                    typeof(List<GameObject>),
                    typeof(bool),
                    typeof(RewardManager.RewardSource)
                }) ?? AccessTools.Method(typeof(RewardManager), "GetItemForPlayer");
            InstallDedupPrefix(harmony, "RewardManager.GetItemForPlayer", rewardManagerGetItem,
                "RewardManagerGetItemForPlayerPrefix");

            MethodInfo weightedSelect = AccessTools.Method(typeof(WeightedGameObjectCollection),
                "SelectByWeightWithoutDuplicatesFullPrereqs",
                new Type[] { typeof(List<GameObject>), typeof(Func<GameObject, float, float>), typeof(bool) });
            InstallDedupPrefix(harmony, "WeightedGameObjectCollection.SelectByWeightWithoutDuplicatesFullPrereqs",
                weightedSelect, "WeightedCollectionSelectPrefix");

            MethodInfo weightedSubshop = AccessTools.Method(typeof(WeightedGameObjectCollection),
                "SubshopStyleSelectByWeightWithoutDuplicatesFullPrereqs",
                new Type[] { typeof(List<GameObject>), typeof(Func<GameObject, float, float>), typeof(int), typeof(bool) });
            InstallDedupPrefix(harmony, "WeightedGameObjectCollection.SubshopStyleSelectByWeightWithoutDuplicatesFullPrereqs",
                weightedSubshop, "WeightedCollectionSelectPrefix");

            MethodInfo muncherGetItem = AccessTools.Method(typeof(GunberMuncherController), "GetItemForPlayer",
                new Type[] { typeof(PlayerController) });
            InstallDedupPrefix(harmony, "GunberMuncherController.GetItemForPlayer", muncherGetItem,
                "MuncherGetItemForPlayerPrefix");

            MethodInfo pedestalContents = AccessTools.Method(typeof(RewardPedestal), "DetermineContents",
                new Type[] { typeof(PlayerController) });
            InstallDedupPrefix(harmony, "RewardPedestal.DetermineContents", pedestalContents,
                "RewardPedestalDetermineContentsPrefix");

            MethodInfo gungeonEgg = AccessTools.Method(typeof(GungeonEggItem), "CreateRewardItem", Type.EmptyTypes);
            InstallDedupPrefix(harmony, "GungeonEggItem.CreateRewardItem", gungeonEgg, "HostPrimaryPlayerLootPrefix");

            MethodInfo cauldronToss = AccessTools.Method(typeof(WitchCauldronController), "TossPlayerEquippedGun",
                new Type[] { typeof(PlayerController) });
            InstallDedupPrefix(harmony, "WitchCauldronController.TossPlayerEquippedGun", cauldronToss,
                "WitchCauldronLootPrefix");

            MethodInfo shrineBenefit = AccessTools.Method(typeof(ShrineBenefit), "ApplyBenefit",
                new Type[] { typeof(PlayerController) });
            InstallDedupPrefix(harmony, "ShrineBenefit.ApplyBenefit", shrineBenefit, "ShrineBenefitLootPrefix");

            MethodInfo wallMimic = AccessTools.Method(typeof(WallMimicController), "BecomeMimic", Type.EmptyTypes);
            InstallDedupPrefix(harmony, "WallMimicController.BecomeMimic", wallMimic, "HostPrimaryPlayerLootPrefix");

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
            bool isStackable = PersonalLootDedupRules.IsStackableExactCopyPassive(pickup.PickupObjectId);
            EncounterTrackable trackable = pickup.encounterTrackable;
            if (trackable == null) trackable = pickup.GetComponent<EncounterTrackable>();
            if (trackable == null || string.IsNullOrEmpty(trackable.EncounterGuid)) return;
            int diff = GameStatsManager.Instance.QueryEncounterableDifferentiator(trackable);
            if (PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(
                true, isSpice, isMastery, isStackable, trackable.IgnoreDifferentiator, diff))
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

        private static void MarkPickupIdEncountered(int pickupId)
        {
            if (pickupId <= 0) return;
            PickupObject pickup = PickupObjectDatabase.GetById(pickupId);
            if (pickup != null) MarkAcquiredEquipmentEncountered(pickup);
        }

        private static void SyncTeamOwnedEncounterDifferentiators(EtgMultiplayerPlugin plugin)
        {
            if (plugin == null || !GameStatsManager.HasInstance || GameStatsManager.Instance == null) return;
            HashSet<int> teamIds = new HashSet<int>();
            foreach (KeyValuePair<int, PlayerVitals> kv in plugin.playerVitals)
            {
                PlayerVitals vitals = kv.Value;
                if (vitals != null && !string.IsNullOrEmpty(vitals.equipText))
                    PersonalLootDedupRules.ParseEquipmentIds(vitals.equipText, teamIds);
            }
            foreach (KeyValuePair<int, HashSet<int>> kv in plugin.personalSlotSeenPickups)
            {
                HashSet<int> seen = kv.Value;
                if (seen == null) continue;
                foreach (int id in seen) teamIds.Add(id);
            }
            foreach (int id in teamIds) MarkPickupIdEncountered(id);
        }

        private static void SyncHostLootPlayerDifferentiators(PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            PlayerController target = player;
            if (target == null && GameManager.HasInstance && GameManager.Instance != null)
                target = GameManager.Instance.PrimaryPlayer;
            try
            {
                if (target != null) SyncPlayerOwnedEncounterDifferentiators(target);
                SyncTeamOwnedEncounterDifferentiators(plugin);
            }
            catch (Exception) { }
        }

        public static void LootDataGetItemForPlayerPrefix(PlayerController player)
        {
            SyncHostLootPlayerDifferentiators(player);
        }

        public static void RewardManagerGetItemForPlayerPrefix(PlayerController player)
        {
            SyncHostLootPlayerDifferentiators(player);
        }

        public static void WeightedCollectionSelectPrefix()
        {
            SyncHostLootPlayerDifferentiators(null);
        }

        public static void MuncherGetItemForPlayerPrefix(PlayerController player)
        {
            SyncHostLootPlayerDifferentiators(player);
        }

        public static void RewardPedestalDetermineContentsPrefix(PlayerController player)
        {
            SyncHostLootPlayerDifferentiators(player);
        }

        public static void HostPrimaryPlayerLootPrefix()
        {
            SyncHostLootPlayerDifferentiators(null);
        }

        public static void WitchCauldronLootPrefix(PlayerController player)
        {
            SyncHostLootPlayerDifferentiators(player);
        }

        public static void ShrineBenefitLootPrefix(PlayerController interactor)
        {
            SyncHostLootPlayerDifferentiators(interactor);
        }
    }
}
