using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly bool[] bossRushGunGivenBySlot = new bool[MaxPeers + 1];
        private sealed class BossRushDropsState
        {
            public readonly Dictionary<int, HashSet<int>> hostCommittedGunsBySlot = new Dictionary<int, HashSet<int>>();
            public PersonalLootTemplate activeBossPedestalRollTemplate;
            public bool bossRushDropHooksInstalled;
        }

        private readonly BossRushDropsState bossRushDrops = new BossRushDropsState();

        private void InstallBossRushDropHooks(Harmony harmony)
        {
            if (bossRushDrops.bossRushDropHooksInstalled || harmony == null) return;
            Type hooks = typeof(EtgMultiplayerPlugin);
            MethodInfo beginFloor = AccessTools.Method(hooks, "BeginHostFloor", new Type[] { typeof(FloorDescriptor) });
            if (beginFloor != null)
                harmony.Patch(beginFloor, postfix: new HarmonyMethod(hooks, "BeginHostFloorBossRushPostfix"));

            MethodInfo commitPickup = AccessTools.Method(hooks, "CommitHostPickup", new Type[] { typeof(NetPickup), typeof(byte) });
            if (commitPickup != null)
                harmony.Patch(commitPickup, postfix: new HarmonyMethod(hooks, "CommitHostPickupBossRushPostfix"));

            MethodInfo materialize = AccessTools.Method(hooks, "MaterializePersonalLoot", new Type[] { typeof(PersonalLootTemplate), typeof(int) });
            if (materialize != null)
                harmony.Patch(materialize,
                    prefix: new HarmonyMethod(hooks, "MaterializePersonalLootBossRushPrefix"),
                    finalizer: new HarmonyMethod(hooks, "MaterializePersonalLootBossRushFinalizer"));

            MethodInfo rollPersonal = AccessTools.Method(hooks, "RollPersonalRewardState",
                new Type[] { typeof(PickupState), typeof(int), typeof(string) });
            if (rollPersonal != null)
                harmony.Patch(rollPersonal, prefix: new HarmonyMethod(hooks, "RollPersonalRewardStateBossRushPrefix"));

            MethodInfo clearWorldLoot = AccessTools.Method(hooks, "ClearWorldLootState", Type.EmptyTypes);
            if (clearWorldLoot != null)
                harmony.Patch(clearWorldLoot, postfix: new HarmonyMethod(hooks, "ClearWorldLootBossRushPostfix"));

            bossRushDrops.bossRushDropHooksInstalled = true;
            LogBoth("Boss Rush personal drop hooks installed.");
        }

        internal static bool IsBossRushGameMode()
        {
            if (!GameManager.HasInstance || GameManager.Instance == null) return false;
            GameManager.GameMode mode = GameManager.Instance.CurrentGameMode;
            return mode == GameManager.GameMode.BOSSRUSH || mode == GameManager.GameMode.SUPERBOSSRUSH;
        }

        private static void BeginHostFloorBossRushPostfix(EtgMultiplayerPlugin __instance)
        {
            if (__instance == null) return;
            __instance.ResetHostFloorBossRushDrops();
        }

        private static void ClearWorldLootBossRushPostfix(EtgMultiplayerPlugin __instance)
        {
            if (__instance == null) return;
            Array.Clear(__instance.bossRushGunGivenBySlot, 0, __instance.bossRushGunGivenBySlot.Length);
            __instance.bossRushDrops.activeBossPedestalRollTemplate = null;
        }

        private static void CommitHostPickupBossRushPostfix(EtgMultiplayerPlugin __instance, NetPickup entry, byte slot)
        {
            if (__instance == null || entry == null || !entry.claimed || slot > MaxPeers) return;
            __instance.RecordHostPickupCommittedBossRush(slot, entry.state);
        }

        private static void MaterializePersonalLootBossRushPrefix(EtgMultiplayerPlugin __instance, PersonalLootTemplate template)
        {
            if (__instance != null) __instance.bossRushDrops.activeBossPedestalRollTemplate = template;
        }

        private static void MaterializePersonalLootBossRushFinalizer(EtgMultiplayerPlugin __instance)
        {
            if (__instance != null) __instance.bossRushDrops.activeBossPedestalRollTemplate = null;
        }

        private static bool RollPersonalRewardStateBossRushPrefix(EtgMultiplayerPlugin __instance,
            PickupState original, int slot, string token, ref PickupState __result)
        {
            if (__instance == null || slot <= 0 || slot > MaxPeers) return true;
            PersonalLootTemplate template = __instance.bossRushDrops.activeBossPedestalRollTemplate;
            if (!ShouldUseBossStyleIndependentRoll(template, original)) return true;
            PickupState rolled = __instance.RollBossPedestalPersonalState(original, slot, token);
            if (rolled == null) return true;
            __result = rolled;
            return false;
        }

        internal void ResetHostFloorBossRushDrops()
        {
            Array.Clear(bossRushGunGivenBySlot, 0, bossRushGunGivenBySlot.Length);
            if (hostFloorCounter <= 1)
                bossRushDrops.hostCommittedGunsBySlot.Clear();
        }

        private void RecordHostPickupCommittedBossRush(byte slot, PickupState state)
        {
            if (slot > MaxPeers || state == null || state.kind != 1 || state.pickupId < 0) return;
            HashSet<int> guns;
            if (!bossRushDrops.hostCommittedGunsBySlot.TryGetValue(slot, out guns))
            {
                guns = new HashSet<int>();
                bossRushDrops.hostCommittedGunsBySlot[slot] = guns;
            }
            if (guns.Count < 256) guns.Add(state.pickupId);
        }

        private static bool ShouldUseBossStyleIndependentRoll(PersonalLootTemplate template, PickupState original)
        {
            if (template == null || original == null) return false;
            if (!template.bossReward || template.pedestalVariant == 0 || template.pedestal == null) return false;
            RewardPedestal pedestal = template.pedestal;
            if (!pedestal.IsBossRewardPedestal || pedestal.UsesSpecificItem) return false;
            if (pedestal.lootTable != null && pedestal.lootTable.lootTable != null) return false;
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.Dungeon != null
                && original.pickupId == GameManager.Instance.Dungeon.BossMasteryTokenItemId) return false;
            return IsBossRushGameMode();
        }

        internal int EstimateSlotGunCountModified(int slot)
        {
            HashSet<int> gunIds = new HashSet<int>();
            HashSet<int> owned = new HashSet<int>();
            CollectPersonalSlotOwnedIds(slot, owned);
            foreach (int id in owned)
            {
                if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.GetById(id) is Gun)
                    gunIds.Add(id);
            }
            HashSet<int> committed;
            if (bossRushDrops.hostCommittedGunsBySlot.TryGetValue(slot, out committed) && committed != null)
            {
                foreach (int id in committed)
                    gunIds.Add(id);
            }
            return gunIds.Count > 1 ? gunIds.Count : 1;
        }

        private static PickupObject.ItemQuality RollBossRushDaveQuality(System.Random random)
        {
            double value = random.NextDouble();
            if (value <= 0.1) return PickupObject.ItemQuality.D;
            if (value <= 0.4) return PickupObject.ItemQuality.C;
            if (value <= 0.7) return PickupObject.ItemQuality.B;
            if (value <= 0.95) return PickupObject.ItemQuality.A;
            return PickupObject.ItemQuality.S;
        }

        private PickupState RollBossPedestalPersonalState(PickupState original, int slot, string token)
        {
            if (original == null || slot <= 0 || slot > MaxPeers) return original;
            if (original.kind == 4) return original;
            if (original.pickupId == GlobalItemIds.Spice) return original;
            if (PersonalLootDedupRules.IsStackableExactCopyPassive(original.pickupId)) return original;
            if (PersonalLootDedupRules.IsRatChestExactCopyItem(original.pickupId)) return original;
            if (GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && original.pickupId == GameManager.Instance.Dungeon.BossMasteryTokenItemId) return original;

            Dictionary<int, int> rolled;
            if (!personalRewardRolls.TryGetValue(token, out rolled))
            {
                rolled = new Dictionary<int, int>();
                personalRewardRolls[token] = rolled;
            }
            int pickupId;
            if (!rolled.TryGetValue(slot, out pickupId))
            {
                unchecked
                {
                    uint seed = sessionEpoch * 31u + (uint)slot * 7919u + (uint)Math.Abs(token.GetHashCode()) + 0x51A7u;
                    System.Random random = new System.Random((int)(seed & 0x7fffffff));
                    bool wantGun = false;
                    if (slot < bossRushGunGivenBySlot.Length && !bossRushGunGivenBySlot[slot])
                    {
                        wantGun = true;
                        bossRushGunGivenBySlot[slot] = true;
                    }
                    else
                    {
                        int gunCount = EstimateSlotGunCountModified(slot);
                        bool isCastle = GameManager.HasInstance && GameManager.Instance != null
                            && GameManager.Instance.BestGenerationDungeonPrefab != null
                            && GameManager.Instance.BestGenerationDungeonPrefab.tileIndices != null
                            && GameManager.Instance.BestGenerationDungeonPrefab.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.CASTLEGEON;
                        double itemVsGun = GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.RewardManager != null
                            ? GameManager.Instance.RewardManager.ItemVsGunChanceBossReward
                            : 0.625;
                        if (isCastle && gunCount <= 3) wantGun = random.NextDouble() > 0.2;
                        else if (gunCount <= 2) wantGun = random.NextDouble() > 0.3;
                        else wantGun = random.NextDouble() > itemVsGun;
                    }

                    PickupObject.ItemQuality targetQuality = RollBossRushDaveQuality(random);
                    if (wantGun && GameManager.HasInstance && GameManager.Instance != null
                        && GameManager.Instance.RewardManager != null
                        && GameManager.Instance.RewardManager.CurrentRewardData != null)
                    {
                        try { targetQuality = GameManager.Instance.RewardManager.CurrentRewardData.GetRandomBossTargetQuality(); }
                        catch (Exception) { }
                    }
                    pickupId = RollBossRushPickupId(wantGun, targetQuality, original.pickupId, slot, random, rolled);
                }
                rolled[slot] = pickupId;
            }
            if (pickupId > 0)
            {
                HashSet<int> seenBySlot;
                if (!personalSlotSeenPickups.TryGetValue(slot, out seenBySlot))
                {
                    seenBySlot = new HashSet<int>();
                    personalSlotSeenPickups[slot] = seenBySlot;
                }
                if (seenBySlot.Count < 1024) seenBySlot.Add(pickupId);
            }
            if (pickupId == original.pickupId) return original;
            PickupObject template = PickupObjectDatabase.GetById(pickupId);
            if (template == null) return original;
            try
            {
                PickupState fresh = CapturePickupState(template);
                return fresh != null ? fresh : original;
            }
            catch (Exception e)
            {
                LogBoth("Boss Rush personal reward roll fell back to original: " + e.Message);
                return original;
            }
        }

        private int RollBossRushPickupId(bool wantGun, PickupObject.ItemQuality targetQuality,
            int fallbackPickupId, int slot, System.Random random, Dictionary<int, int> rolled)
        {
            if (!PickupObjectDatabase.HasInstance || !GameManager.HasInstance
                || GameManager.Instance == null || GameManager.Instance.RewardManager == null)
                return fallbackPickupId;
            int activeQuality = Mathf.Clamp((int)targetQuality, (int)PickupObject.ItemQuality.D,
                (int)PickupObject.ItemQuality.S);
            RewardManager rewards = GameManager.Instance.RewardManager;
            GenericLootTable table = wantGun ? rewards.GunsLootTable : rewards.ItemsLootTable;
            if (table == null) return fallbackPickupId;
            List<WeightedGameObject> compiled = table.GetCompiledRawItems();
            if (compiled == null || compiled.Count == 0) return fallbackPickupId;

            HashSet<int> owned = new HashSet<int>();
            CollectPersonalSlotOwnedIds(slot, owned);
            HashSet<int> committed;
            if (wantGun && bossRushDrops.hostCommittedGunsBySlot.TryGetValue(slot, out committed) && committed != null)
            {
                foreach (int id in committed) owned.Add(id);
            }
            HashSet<int> seenBySlot;
            personalSlotSeenPickups.TryGetValue(slot, out seenBySlot);

            List<int> pool = new List<int>();
            List<int> freshPool = new List<int>();
            List<int> unowned = new List<int>();
            List<int> freshUnowned = new List<int>();
            List<int> unseenUnowned = new List<int>();
            List<int> freshUnseenUnowned = new List<int>();

            for (int pass = 0; pass < 2; pass++)
            {
                bool matchQuality = pass == 0;
                for (int i = 0; i < compiled.Count; i++)
                {
                    WeightedGameObject entry = compiled[i];
                    if (entry == null || entry.weight <= 0f || entry.gameObject == null) continue;
                    PickupObject candidate = entry.gameObject.GetComponent<PickupObject>();
                    if (candidate == null || candidate.PickupObjectId < 0
                        || candidate.PickupObjectId > ushort.MaxValue) continue;
                    if (candidate.contentSource == ContentSource.EXCLUDED
                        || candidate is ContentTeaserGun || candidate is ContentTeaserItem) continue;
                    if (candidate.PickupObjectId == GlobalItemIds.UnfinishedGun
                        && GameStatsManager.HasInstance && GameStatsManager.Instance != null
                        && GameStatsManager.Instance.GetFlag(GungeonFlags.ITEMSPECIFIC_AMMONOMICON_COMPLETE))
                    {
                        PickupObject finished = PickupObjectDatabase.GetById(GlobalItemIds.FinishedGun);
                        if (finished != null) candidate = finished;
                        else continue;
                    }
                    byte kind = EquipmentKind(candidate);
                    if (wantGun ? kind != 1 : (kind != 2 && kind != 3)) continue;
                    if (candidate is SpiceItem) continue;
                    if (candidate.quality == PickupObject.ItemQuality.EXCLUDED
                        || candidate.quality == PickupObject.ItemQuality.SPECIAL) continue;
                    if (matchQuality && (int)candidate.quality != activeQuality) continue;
                    EncounterTrackable trackable = candidate.GetComponent<EncounterTrackable>();
                    if (trackable != null && !trackable.PrerequisitesMet()) continue;
                    bool prerequisitesMet = true;
                    if (entry.additionalPrerequisites != null)
                        foreach (DungeonPrerequisite prerequisite in entry.additionalPrerequisites)
                            if (!prerequisite.CheckConditionsFulfilled())
                            {
                                prerequisitesMet = false;
                                break;
                            }
                    if (!prerequisitesMet) continue;

                    int candidateId = candidate.PickupObjectId;
                    bool stackable = PersonalLootDedupRules.IsStackableExactCopyPassive(candidateId);
                    bool isFresh = !RolledForAnySlot(rolled, candidateId);
                    bool isUnowned = stackable || !owned.Contains(candidateId);
                    bool isUnseen = stackable || seenBySlot == null || !seenBySlot.Contains(candidateId);
                    pool.Add(candidateId);
                    if (isFresh) freshPool.Add(candidateId);
                    if (isUnowned)
                    {
                        unowned.Add(candidateId);
                        if (isFresh) freshUnowned.Add(candidateId);
                        if (isUnseen)
                        {
                            unseenUnowned.Add(candidateId);
                            if (isFresh) freshUnseenUnowned.Add(candidateId);
                        }
                    }
                }
                if (pool.Count > 0) break;
            }

            List<int> selection = PersonalLootDedupRules.SelectCandidatePool(
                freshUnseenUnowned, freshUnowned, unseenUnowned, unowned, freshPool, pool);
            if (selection == null || selection.Count == 0) return fallbackPickupId;
            return selection[random.Next(selection.Count)];
        }
    }
}
