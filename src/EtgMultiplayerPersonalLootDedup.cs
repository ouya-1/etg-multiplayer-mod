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
        private static bool seededDedupBypass;
        private sealed class SeededDedupState { public List<GameObject> original; }

        private void InstallDedupPatch(Harmony harmony, string label, MethodInfo target, string prefixName,
            string postfixName = null)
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
                MethodInfo postfix = string.IsNullOrEmpty(postfixName) ? null
                    : typeof(EtgMultiplayerPlugin).GetMethod(postfixName, BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(target, prefix: new HarmonyMethod(prefix),
                    postfix: postfix != null ? new HarmonyMethod(postfix) : null);
                LogBoth("Personal loot dedup hook installed: " + label);
            }
            catch (Exception e)
            {
                LogBoth("Personal loot dedup hook failed (" + label + "): " + e.Message);
            }
        }

        private void InstallDedupPrefix(Harmony harmony, string label, MethodInfo target, string prefixName)
        {
            InstallDedupPatch(harmony, label, target, prefixName);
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
            InstallDedupPatch(harmony, "LootData.GetItemForPlayer", lootDataGetItem,
                "LootDataGetItemForPlayerPrefix", "LootDataGetItemForPlayerPostfix");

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
            InstallDedupPatch(harmony, "RewardManager.GetItemForPlayer", rewardManagerGetItem,
                "RewardManagerGetItemForPlayerPrefix", "RewardManagerGetItemForPlayerPostfix");

            MethodInfo rewardManagerGetRaw = AccessTools.Method(typeof(RewardManager), "GetRawItem",
                new Type[]
                {
                    typeof(GenericLootTable),
                    typeof(PickupObject.ItemQuality),
                    typeof(List<GameObject>),
                    typeof(bool),
                    typeof(System.Random)
                }) ?? AccessTools.Method(typeof(RewardManager), "GetRawItem");
            InstallDedupPatch(harmony, "RewardManager.GetRawItem", rewardManagerGetRaw,
                "RewardManagerGetRawItemPrefix", "RewardManagerGetRawItemPostfix");

            MethodInfo weightedSelect = AccessTools.Method(typeof(WeightedGameObjectCollection),
                "SelectByWeightWithoutDuplicatesFullPrereqs",
                new Type[] { typeof(List<GameObject>), typeof(Func<GameObject, float, float>), typeof(bool) });
            InstallDedupPatch(harmony, "WeightedGameObjectCollection.SelectByWeightWithoutDuplicatesFullPrereqs",
                weightedSelect, "WeightedCollectionSelectPrefix", "WeightedCollectionSelectPostfix");

            MethodInfo weightedSubshop = AccessTools.Method(typeof(WeightedGameObjectCollection),
                "SubshopStyleSelectByWeightWithoutDuplicatesFullPrereqs",
                new Type[] { typeof(List<GameObject>), typeof(Func<GameObject, float, float>), typeof(int), typeof(bool) });
            InstallDedupPatch(harmony, "WeightedGameObjectCollection.SubshopStyleSelectByWeightWithoutDuplicatesFullPrereqs",
                weightedSubshop, "WeightedCollectionSubshopSelectPrefix", "WeightedCollectionSubshopSelectPostfix");

            MethodInfo muncherGetItem = AccessTools.Method(typeof(GunberMuncherController), "GetItemForPlayer",
                new Type[] { typeof(PlayerController) });
            InstallDedupPrefix(harmony, "GunberMuncherController.GetItemForPlayer", muncherGetItem,
                "MuncherGetItemForPlayerPrefix");

            MethodInfo pedestalContents = AccessTools.Method(typeof(RewardPedestal), "DetermineContents",
                new Type[] { typeof(PlayerController) });
            InstallDedupPrefix(harmony, "RewardPedestal.DetermineContents", pedestalContents,
                "RewardPedestalDetermineContentsPrefix");

            MethodInfo manifestNextBoss = AccessTools.Method(typeof(FloorRewardManifest), "GetNextBossReward",
                new Type[] { typeof(bool) });
            InstallDedupPrefix(harmony, "FloorRewardManifest.GetNextBossReward", manifestNextBoss,
                "FloorRewardManifestGetNextBossRewardPrefix");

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

            InstallBossRushDropHooks(harmony);
            personalLootDedupHooksInstalled = true;
        }

        private readonly string[] recordedSlotEquipment = new string[MaxPeers + 1];

        private void ResetPersonalLootRunHistory()
        {
            personalSlotSeenPickups.Clear();
            Array.Clear(recordedSlotEquipment, 0, recordedSlotEquipment.Length);
        }

        // 只在席位释放时清理，断线重连仍沿用原来的去重记录和已掷出的奖励。
        private void ReleasePersonalLootSlot(int slot)
        {
            personalSlotSeenPickups.Remove(slot);
            foreach (Dictionary<int, int> rolled in personalRewardRolls.Values)
                rolled.Remove(slot);
        }

        private void RecordPersonalSlotEquipmentText(int slot, string equipText)
        {
            if (slot < 0 || slot > MaxPeers || string.IsNullOrEmpty(equipText)) return;
            if (recordedSlotEquipment[slot] == equipText) return;
            HashSet<int> seen;
            if (!personalSlotSeenPickups.TryGetValue(slot, out seen))
            {
                seen = new HashSet<int>();
                personalSlotSeenPickups[slot] = seen;
            }
            if (seen.Count >= 1024) return;
            PersonalLootDedupRules.ParseEquipmentIds(equipText, seen);
            recordedSlotEquipment[slot] = equipText;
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

        private static void CollectTeamOwnedPickupIds(EtgMultiplayerPlugin plugin, PlayerController player,
            HashSet<int> teamIds)
        {
            if (plugin == null || teamIds == null) return;
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (player != null) CollectLocalPlayerOwnedIds(player, teamIds);
            if (primary != null && primary != player) CollectLocalPlayerOwnedIds(primary, teamIds);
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
        }

        private static bool ShouldTeamDedupExclude(PickupObject pickup, HashSet<int> teamIds)
        {
            if (pickup == null || pickup.PickupObjectId <= 0) return false;
            byte kind = EquipmentKind(pickup);
            if (kind != 1 && kind != 2 && kind != 3) return false;
            if (pickup is SpiceItem || pickup.PickupObjectId == GlobalItemIds.Spice) return false;
            if (PersonalLootDedupRules.IsStackableExactCopyPassive(pickup.PickupObjectId)) return false;
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.Dungeon != null
                && pickup.PickupObjectId == GameManager.Instance.Dungeon.BossMasteryTokenItemId) return false;
            if (teamIds.Contains(pickup.PickupObjectId)) return true;
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.ExtantShopTrackableGuids != null)
            {
                EncounterTrackable et = pickup.encounterTrackable ?? pickup.GetComponent<EncounterTrackable>();
                if (et != null && !string.IsNullOrEmpty(et.EncounterGuid)
                    && GameManager.Instance.ExtantShopTrackableGuids.Contains(et.EncounterGuid))
                    return true;
            }
            return false;
        }

        private static bool TryBuildSeededExclusionList(List<WeightedGameObject> elements,
            List<GameObject> originalExcluded, PlayerController player, out List<GameObject> filtered)
        {
            filtered = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || seededDedupBypass || elements == null) return false;
            if (!GameManager.HasInstance || GameManager.Instance == null || !GameManager.Instance.IsSeeded) return false;
            HashSet<int> teamIds = new HashSet<int>();
            CollectTeamOwnedPickupIds(plugin, player, teamIds);
            if (teamIds.Count == 0 && (GameManager.Instance.ExtantShopTrackableGuids == null
                || GameManager.Instance.ExtantShopTrackableGuids.Count == 0)) return false;
            List<GameObject> copy = originalExcluded != null
                ? new List<GameObject>(originalExcluded) : new List<GameObject>();
            Dictionary<PickupObject.ItemQuality, int> remainingAtTier = new Dictionary<PickupObject.ItemQuality, int>();
            for (int i = 0; i < elements.Count; i++)
            {
                WeightedGameObject wgo = elements[i];
                if (wgo == null || wgo.gameObject == null) continue;
                PickupObject po = wgo.gameObject.GetComponent<PickupObject>();
                if (po == null || copy.Contains(wgo.gameObject)) continue;
                int count = 0;
                remainingAtTier.TryGetValue(po.quality, out count);
                remainingAtTier[po.quality] = count + 1;
            }
            bool added = false;
            for (int i = 0; i < elements.Count; i++)
            {
                WeightedGameObject wgo = elements[i];
                if (wgo == null || wgo.gameObject == null || wgo.forceDuplicatesPossible) continue;
                PickupObject po = wgo.gameObject.GetComponent<PickupObject>();
                if (ShouldTeamDedupExclude(po, teamIds) && !copy.Contains(wgo.gameObject))
                {
                    int left = 0;
                    remainingAtTier.TryGetValue(po.quality, out left);
                    if (left <= 1) continue;
                    remainingAtTier[po.quality] = left - 1;
                    copy.Add(wgo.gameObject);
                    added = true;
                }
            }
            if (!added) return false;
            filtered = copy;
            return true;
        }

        public static void LootDataGetItemForPlayerPrefix(LootData __instance, PlayerController player,
            GenericLootTable tableToUse, ref List<GameObject> excludedObjects, out object __state)
        {
            __state = null;
            SyncHostLootPlayerDifferentiators(player);
            if (__instance != null && __instance.CompletesSynergy) return;
            List<GameObject> filtered;
            if (tableToUse != null && TryBuildSeededExclusionList(tableToUse.GetCompiledRawItems(),
                excludedObjects, player, out filtered))
            {
                __state = new SeededDedupState { original = excludedObjects };
                excludedObjects = filtered;
            }
        }

        public static void LootDataGetItemForPlayerPostfix(LootData __instance, PlayerController player,
            GenericLootTable tableToUse, int tierShift, bool excludeGuns, PickupObject.ItemQuality? overrideQuality,
            System.Random generatorRandom, object __state, ref GameObject __result)
        {
            SeededDedupState state = __state as SeededDedupState;
            if (__result != null || state == null || seededDedupBypass || __instance == null) return;
            seededDedupBypass = true;
            try { __result = __instance.GetItemForPlayer(player, tableToUse, state.original, tierShift, excludeGuns, overrideQuality, generatorRandom); }
            finally { seededDedupBypass = false; }
        }

        public static void RewardManagerGetItemForPlayerPrefix(PlayerController player, GenericLootTable tableToUse,
            ref List<GameObject> excludedObjects, bool forceSynergyCompletion, out object __state)
        {
            __state = null;
            SyncHostLootPlayerDifferentiators(player);
            if (forceSynergyCompletion || tableToUse == null) return;
            List<GameObject> filtered;
            if (TryBuildSeededExclusionList(tableToUse.GetCompiledRawItems(), excludedObjects, player, out filtered))
            {
                __state = new SeededDedupState { original = excludedObjects };
                excludedObjects = filtered;
            }
        }

        public static void RewardManagerGetItemForPlayerPostfix(RewardManager __instance, PlayerController player,
            GenericLootTable tableToUse, PickupObject.ItemQuality targetQuality, bool ignorePlayerTraits,
            System.Random safeRandom, bool bossStyle, List<GameObject> additionalExcludedObjects,
            bool forceSynergyCompletion, RewardManager.RewardSource rewardSource,
            object __state, ref GameObject __result)
        {
            SeededDedupState state = __state as SeededDedupState;
            if (__result != null || state == null || seededDedupBypass || __instance == null) return;
            seededDedupBypass = true;
            try
            {
                __result = __instance.GetItemForPlayer(player, tableToUse, targetQuality, state.original,
                    ignorePlayerTraits, safeRandom, bossStyle, additionalExcludedObjects, forceSynergyCompletion, rewardSource);
            }
            finally { seededDedupBypass = false; }
        }

        public static void RewardManagerGetRawItemPrefix(GenericLootTable tableToUse,
            ref List<GameObject> excludedObjects, out object __state)
        {
            __state = null;
            SyncHostLootPlayerDifferentiators(null);
            if (tableToUse == null) return;
            List<GameObject> filtered;
            if (TryBuildSeededExclusionList(tableToUse.GetCompiledRawItems(), excludedObjects, null, out filtered))
            {
                __state = new SeededDedupState { original = excludedObjects };
                excludedObjects = filtered;
            }
        }

        public static void RewardManagerGetRawItemPostfix(RewardManager __instance, GenericLootTable tableToUse,
            PickupObject.ItemQuality targetQuality, bool ignorePlayerTraits, System.Random safeRandom,
            object __state, ref GameObject __result)
        {
            SeededDedupState state = __state as SeededDedupState;
            if (__result != null || state == null || seededDedupBypass || __instance == null) return;
            seededDedupBypass = true;
            try { __result = __instance.GetRawItem(tableToUse, targetQuality, state.original, ignorePlayerTraits, safeRandom); }
            finally { seededDedupBypass = false; }
        }

        public static void WeightedCollectionSelectPrefix(WeightedGameObjectCollection __instance,
            ref List<GameObject> extant, out object __state)
        {
            __state = null;
            SyncHostLootPlayerDifferentiators(null);
            if (__instance == null) return;
            List<GameObject> filtered;
            if (TryBuildSeededExclusionList(__instance.elements, extant, null, out filtered))
            {
                __state = new SeededDedupState { original = extant };
                extant = filtered;
            }
        }

        public static void WeightedCollectionSelectPostfix(WeightedGameObjectCollection __instance,
            Func<GameObject, float, float> weightModifier, bool useSeedRandom,
            object __state, ref GameObject __result)
        {
            SeededDedupState state = __state as SeededDedupState;
            if (__result != null || state == null || seededDedupBypass || __instance == null) return;
            seededDedupBypass = true;
            try { __result = __instance.SelectByWeightWithoutDuplicatesFullPrereqs(state.original, weightModifier, useSeedRandom); }
            finally { seededDedupBypass = false; }
        }

        public static void WeightedCollectionSubshopSelectPrefix(WeightedGameObjectCollection __instance,
            ref List<GameObject> extant, out object __state)
        {
            __state = null;
            SyncHostLootPlayerDifferentiators(null);
            if (__instance == null) return;
            List<GameObject> filtered;
            if (TryBuildSeededExclusionList(__instance.elements, extant, null, out filtered))
            {
                __state = new SeededDedupState { original = extant };
                extant = filtered;
            }
        }

        public static void WeightedCollectionSubshopSelectPostfix(WeightedGameObjectCollection __instance,
            Func<GameObject, float, float> weightModifier, int minElements, bool useSeedRandom,
            object __state, ref GameObject __result)
        {
            SeededDedupState state = __state as SeededDedupState;
            if (__result != null || state == null || seededDedupBypass || __instance == null) return;
            seededDedupBypass = true;
            try { __result = __instance.SubshopStyleSelectByWeightWithoutDuplicatesFullPrereqs(state.original, weightModifier, minElements, useSeedRandom); }
            finally { seededDedupBypass = false; }
        }

        public static void MuncherGetItemForPlayerPrefix(PlayerController player)
        {
            SyncHostLootPlayerDifferentiators(player);
        }

        private static readonly FieldInfo ManifestBossGunIndexField =
            AccessTools.Field(typeof(FloorRewardManifest), "m_bossGunIndex");
        private static readonly FieldInfo ManifestBossIndexField =
            AccessTools.Field(typeof(FloorRewardManifest), "m_bossIndex");

        public static bool FloorRewardManifestGetNextBossRewardPrefix(
            FloorRewardManifest __instance, bool forceGun, ref PickupObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || __instance == null) return true;
            if (IsBossRushGameMode()) return true;
            if (forceGun)
            {
                if (__instance.PregeneratedBossRewardsGunsOnly == null || ManifestBossGunIndexField == null) return true;
                int idx = (int)ManifestBossGunIndexField.GetValue(__instance);
                if (idx < 0 || idx >= __instance.PregeneratedBossRewardsGunsOnly.Count)
                {
                    __result = null;
                    return false;
                }
            }
            else
            {
                if (__instance.PregeneratedBossRewards == null || ManifestBossIndexField == null) return true;
                int idx = (int)ManifestBossIndexField.GetValue(__instance);
                if (idx < 0 || idx >= __instance.PregeneratedBossRewards.Count)
                {
                    __result = null;
                    return false;
                }
            }
            return true;
        }

        public static void RewardPedestalDetermineContentsPrefix(RewardPedestal __instance, PlayerController player)
        {
            SyncHostLootPlayerDifferentiators(player);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || __instance == null) return;
            if (!__instance.IsBossRewardPedestal || __instance.contents != null || __instance.UsesSpecificItem) return;
            if (!IsBossRushGameMode()) return;
            if (!GameManager.HasInstance || GameManager.Instance == null || GameManager.Instance.Dungeon == null
                || GameManager.Instance.RewardManager == null) return;
            if (GameStatsManager.HasInstance && GameStatsManager.Instance != null
                && GameStatsManager.Instance.IsRainbowRun) return;
            if (__instance.lootTable != null && __instance.lootTable.lootTable != null) return;

            bool hadBossrushGunBefore = GameManager.Instance.Dungeon.HasGivenBossrushGun;
            GameObject rewardObj = GameManager.Instance.RewardManager.GetRewardObjectBossStyle(player);
            if (rewardObj != null)
            {
                PickupObject picked = rewardObj.GetComponent<PickupObject>();
                if (picked != null) __instance.contents = picked;
            }
            if (!hadBossrushGunBefore && GameManager.Instance.Dungeon.HasGivenBossrushGun)
                plugin.bossRushGunGivenBySlot[0] = true;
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
