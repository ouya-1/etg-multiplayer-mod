using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo PickupRatTheftAttemptsField =
            AccessTools.Field(typeof(PickupObject), "m_numberTimesRatTheftAttempted");

        private static readonly Type[] SharedTeamPassiveFlagTypes = new Type[]
        {
            typeof(MimicRingItem),
            typeof(MimicToothNecklaceItem),
            typeof(ChestBrokenImprovementItem),
            typeof(BattleStandardItem),
            typeof(CorpseExplodeActiveItem),
            typeof(RingOfResourcefulRatItem)
        };

        private static readonly Dictionary<Type, int[]> SharedTeamPassiveFlagIds = new Dictionary<Type, int[]>();

        private static bool sharedTeamPassiveFlagIdsBuilt;

        private static readonly FieldInfo BelloTimeSinceLastHitField =
            AccessTools.Field(typeof(BaseShopController), "m_timeSinceLastHit");

        private static readonly FieldInfo BelloPreTeleportTimerField =
            AccessTools.Field(typeof(BaseShopController), "m_preTeleportTimer");

        private static readonly FieldInfo BelloCapableOfBeingStolenField =
            AccessTools.Field(typeof(BaseShopController), "m_capableOfBeingStolenFrom");

        private static readonly FieldInfo PotFairyHasDoneCheckField =
            AccessTools.Field(typeof(PotFairyEngageDoer), "m_hasDonePotCheck");

        private static GundromedaStrain cachedGundromedaPrefab;

        private static EnemyBulletSpeedItem cachedEnemyBulletSpeedPrefab;

        private static int[] cachedGundromedaPickupIds;

        private static int[] cachedEnemyBulletSpeedPickupIds;

        private float appliedRemoteGundromedaFactor = 1f;

        private float appliedRemoteEnemyBulletSpeedFactor = 1f;

        private static void WakeBelloBeforeFiringPrefix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            if (__instance == null || packet == null || __instance.IsClient
                || !__instance.hosting || !__instance.sessionStarted)
            {
                return;
            }
            int targetShopId = 0;
            bool shouldWake = false;
            BelloFiringFact fact;
            BelloStealFailedFact stealFact;
            if (BelloReactionWire.TryReadFiring(packet, ProtocolRevision, out fact))
            {
                targetShopId = fact.Shop;
                shouldWake = fact.IsFiring;
            }
            else if (BelloReactionWire.TryReadStealFailed(packet, ProtocolRevision, out stealFact))
            {
                targetShopId = stealFact.Shop;
                shouldWake = true;
            }
            else
            {
                return;
            }
            bool loaded = false;
            if (StaticReferenceManager.AllShops != null)
            {
                for (int i = 0; i < StaticReferenceManager.AllShops.Count; i++)
                {
                    BaseShopController s = StaticReferenceManager.AllShops[i];
                    if (s == null || s.cat == null || s.baseShopType != BaseShopController.AdditionalShopType.NONE) continue;
                    if (EnvironmentId(0, s) == targetShopId)
                    {
                        loaded = true;
                        break;
                    }
                }
            }
            if (!MasteryHiddenFloorRules.ShouldWakeBelloForRemoteFiring(
                true, __instance.sessionStarted, shouldWake, targetShopId, loaded))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            BaseShopController[] shops = HiddenFloorCandidates<BaseShopController>();
            for (int i = 0; i < shops.Length; i++)
            {
                BaseShopController shop = shops[i];
                if (shop == null || !shop.gameObject.scene.IsValid() || shop.cat == null
                    || shop.baseShopType != BaseShopController.AdditionalShopType.NONE)
                {
                    continue;
                }
                if (EnvironmentId(0, shop) != targetShopId) continue;
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(shop, gm.Dungeon), shop.transform);
                return;
            }
        }

        private static bool IsSupportedSharedTeamPassiveType(Type flagType)
        {
            for (int i = 0; i < SharedTeamPassiveFlagTypes.Length; i++)
            {
                if (flagType == SharedTeamPassiveFlagTypes[i]) return true;
            }
            return false;
        }

        private static void EnsureSharedTeamPassiveFlagIds()
        {
            if (sharedTeamPassiveFlagIdsBuilt) return;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db == null || db.Objects == null || db.Objects.Count == 0) return;
            List<int>[] buckets = new List<int>[SharedTeamPassiveFlagTypes.Length];
            for (int t = 0; t < SharedTeamPassiveFlagTypes.Length; t++) buckets[t] = new List<int>();
            for (int i = 0; i < db.Objects.Count; i++)
            {
                PickupObject obj = db.Objects[i];
                if (obj == null || obj.PickupObjectId <= 0) continue;
                for (int t = 0; t < SharedTeamPassiveFlagTypes.Length; t++)
                {
                    if (SharedTeamPassiveFlagTypes[t].IsInstanceOfType(obj))
                    {
                        buckets[t].Add(obj.PickupObjectId);
                    }
                }
            }
            SharedTeamPassiveFlagIds.Clear();
            for (int t = 0; t < SharedTeamPassiveFlagTypes.Length; t++)
            {
                SharedTeamPassiveFlagIds[SharedTeamPassiveFlagTypes[t]] = buckets[t].ToArray();
            }
            sharedTeamPassiveFlagIdsBuilt = true;
        }

        private bool RemoteTeamHoldsSharedPassiveType(Type flagType)
        {
            if (flagType == null) return false;
            EnsureSharedTeamPassiveFlagIds();
            int[] ids;
            if (!SharedTeamPassiveFlagIds.TryGetValue(flagType, out ids) || ids == null || ids.Length == 0)
                return false;
            int localSlot = IsClient ? mySlot : 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot) continue;
                if (!IsClient)
                {
                    if (!CoopSlotConnected(slot)) continue;
                }
                else if (slot != 0)
                {
                    Peer remote;
                    if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || remote.lastRx >= PeerTimeout)
                        continue;
                }
                PlayerVitals vitals;
                if (!playerVitals.TryGetValue(slot, out vitals) || vitals == null || string.IsNullOrEmpty(vitals.equipText))
                    continue;
                for (int k = 0; k < ids.Length; k++)
                {
                    if (MasteryHiddenFloorRules.EquipTextContainsPickupId(vitals.equipText, ids[k]))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static void SharedTeamPassiveFlagPostfix(Type __0, ref bool __result)
        {
            if (__result || __0 == null || !IsSupportedSharedTeamPassiveType(__0)) return;
            if (!MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName(__0.Name)) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            bool isGenerating = Dungeon.IsGenerating || (!plugin.IsClient && plugin.generationAssemblyOpen);
            if (isGenerating) return;
            bool anyRemoteHolds = plugin.RemoteTeamHoldsSharedPassiveType(__0);
            if (__0 == typeof(RingOfResourcefulRatItem) && !plugin.HasUnusedRatRingChargeOnFloor())
                return;
            if (MasteryHiddenFloorRules.ShouldOverrideTeamPassiveFlag(
                plugin.sessionStarted, isGenerating, __result, true, anyRemoteHolds))
            {
                __result = true;
            }
        }

        private bool IsRemoteSlotDownForRatTheft(int slot)
        {
            if (!IsClient) return !CoopSlotConnected(slot) || IsSlotDownOrDeadForMastery(slot);
            if (slot != 0)
            {
                Peer remote;
                if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || remote.lastRx >= PeerTimeout)
                    return true;
            }
            if (LifeIsDown(GetCoopLife(slot).phase)) return true;
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null && (vitals.flags & 1) != 0) return true;
            return false;
        }

        private static void PickupShouldBeTakenByRatPostfix(PickupObject __instance, Vector2 __0, ref bool __result)
        {
            if (!__result || __instance == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;

            IntVector2 itemCell = __instance.transform.position.IntXY();
            RoomHandler itemRoom = gm.Dungeon.data.CheckInBoundsAndValid(itemCell.x, itemCell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(itemCell) : null;
            int attempts = PickupRatTheftAttemptsField != null
                ? (int)PickupRatTheftAttemptsField.GetValue(__instance) : 0;
            bool isTv = __instance is RobotUnlockTelevisionItem;
            int expectedFloor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter;

            foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
            {
                int slot = kv.Key;
                Peer remote = kv.Value;
                bool aliveOnFloor = remote != null && remote.hasPos && remote.floor == expectedFloor
                    && !plugin.IsRemoteSlotDownForRatTheft(slot);
                if (!aliveOnFloor) continue;
                float sqrDist = ((Vector2)remote.netPos - __0).sqrMagnitude;
                RoomHandler peerRoom = RemoteRoomAt(remote, gm.Dungeon);
                bool sameRoom = itemRoom != null && peerRoom == itemRoom;
                bool connectedRoom = itemRoom != null && peerRoom != null
                    && peerRoom.connectedRooms != null && peerRoom.connectedRooms.Contains(itemRoom);
                if (MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(
                    plugin.sessionStarted, __result, true, sqrDist, sameRoom, connectedRoom, attempts, isTv))
                {
                    __result = false;
                    return;
                }
            }
        }

        private static bool KeepBelloActiveForRemotePlayerPrefix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted)
                return true;
            if (belloStateField == null || belloRoomField == null || belloStateSetter == null) return true;
            int stateVal = Convert.ToInt32(belloStateField.GetValue(__instance));
            if (stateVal != 2 && stateVal != 6) return true;
            RoomHandler shopRoom = belloRoomField.GetValue(__instance) as RoomHandler;
            if (shopRoom == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return true;
            PlayerController local = gm.PrimaryPlayer;
            bool hostAliveInRoom = local != null && local.healthHaver != null && local.healthHaver.IsAlive
                && local.CurrentRoom == shopRoom;
            if (hostAliveInRoom) return true;
            bool anyRemoteAliveInRoom = false;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!plugin.CoopSlotConnected(slot) || plugin.IsSlotDownOrDeadForMastery(slot)) continue;
                if (!plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos
                    || remote.floor != plugin.hostFloorCounter)
                {
                    continue;
                }
                if (RemoteRoomAt(remote, gm.Dungeon) == shopRoom)
                {
                    anyRemoteAliveInRoom = true;
                    break;
                }
            }
            if (!MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(
                true, plugin.sessionStarted, stateVal, hostAliveInRoom, anyRemoteAliveInRoom))
            {
                return true;
            }
            float dt = BraveTime.DeltaTime;
            if (BelloTimeSinceLastHitField != null)
            {
                float sinceHit = (float)BelloTimeSinceLastHitField.GetValue(__instance);
                BelloTimeSinceLastHitField.SetValue(__instance, sinceHit + dt);
            }
            if (stateVal == 2 && BelloPreTeleportTimerField != null)
            {
                float timer = (float)BelloPreTeleportTimerField.GetValue(__instance) + dt;
                BelloPreTeleportTimerField.SetValue(__instance, timer);
                if (timer > 10f)
                {
                    belloStateSetter.Invoke(__instance, new object[] { Enum.ToObject(belloStateField.FieldType, 4) });
                }
            }
            OverridableBool stealable = BelloCapableOfBeingStolenField != null
                ? BelloCapableOfBeingStolenField.GetValue(__instance) as OverridableBool : null;
            if (stealable != null && stealable.UpdateTimers(dt) && local != null)
            {
                local.ForceRefreshInteractable = true;
            }
            return false;
        }

        private static bool PotFairyPreventLonelySuicidePrefix(PotFairyEngageDoer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted)
                return true;
            bool hasDoneCheck = PotFairyHasDoneCheckField != null && (bool)PotFairyHasDoneCheckField.GetValue(__instance);
            bool bodyEnabled = __instance.specRigidbody != null && __instance.specRigidbody.enabled;
            if (!hasDoneCheck || !bodyEnabled) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return true;
            IntVector2 cell = __instance.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor);
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) return true;
            RoomHandler fairyRoom = gm.Dungeon.GetRoomFromPosition(cell);
            if (fairyRoom == null) return true;
            bool anyRemoteAliveInRoom = false;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!plugin.CoopSlotConnected(slot) || plugin.IsSlotDownOrDeadForMastery(slot)) continue;
                if (!plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos
                    || remote.floor != plugin.hostFloorCounter)
                {
                    continue;
                }
                if (RemoteRoomAt(remote, gm.Dungeon) == fairyRoom)
                {
                    anyRemoteAliveInRoom = true;
                    break;
                }
            }
            return !MasteryHiddenFloorRules.ShouldPreventPotFairyLonelySuicide(
                true, plugin.sessionStarted, hasDoneCheck, bodyEnabled, anyRemoteAliveInRoom);
        }

        private static void EnsureGlobalStatPassiveCaches()
        {
            if (cachedGundromedaPickupIds != null && cachedEnemyBulletSpeedPickupIds != null) return;
            List<int> gundromedaIds = new List<int>();
            List<int> speedIds = new List<int>();
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    PickupObject obj = db.Objects[i];
                    if (obj == null || obj.PickupObjectId <= 0) continue;
                    GundromedaStrain g = obj as GundromedaStrain;
                    if (g != null)
                    {
                        if (cachedGundromedaPrefab == null) cachedGundromedaPrefab = g;
                        gundromedaIds.Add(obj.PickupObjectId);
                    }
                    EnemyBulletSpeedItem s = obj as EnemyBulletSpeedItem;
                    if (s != null)
                    {
                        if (cachedEnemyBulletSpeedPrefab == null) cachedEnemyBulletSpeedPrefab = s;
                        speedIds.Add(obj.PickupObjectId);
                    }
                }
            }
            if (cachedGundromedaPrefab == null)
            {
                GundromedaStrain[] loadedG = Resources.FindObjectsOfTypeAll<GundromedaStrain>();
                for (int i = 0; i < loadedG.Length; i++)
                {
                    if (loadedG[i] != null)
                    {
                        cachedGundromedaPrefab = loadedG[i];
                        break;
                    }
                }
            }
            if (cachedEnemyBulletSpeedPrefab == null)
            {
                EnemyBulletSpeedItem[] loadedS = Resources.FindObjectsOfTypeAll<EnemyBulletSpeedItem>();
                for (int i = 0; i < loadedS.Length; i++)
                {
                    if (loadedS[i] != null)
                    {
                        cachedEnemyBulletSpeedPrefab = loadedS[i];
                        break;
                    }
                }
            }
            cachedGundromedaPickupIds = gundromedaIds.ToArray();
            cachedEnemyBulletSpeedPickupIds = speedIds.ToArray();
        }

        private int CountRemotePeersHoldingAnyPickupId(int[] pickupIds)
        {
            if (pickupIds == null || pickupIds.Length == 0) return 0;
            int count = 0;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                PlayerVitals vitals;
                if (!playerVitals.TryGetValue(slot, out vitals) || vitals == null || string.IsNullOrEmpty(vitals.equipText))
                {
                    continue;
                }
                for (int k = 0; k < pickupIds.Length; k++)
                {
                    if (MasteryHiddenFloorRules.EquipTextContainsPickupId(vitals.equipText, pickupIds[k]))
                    {
                        count++;
                        break;
                    }
                }
            }
            return count;
        }

        private void ResetRemoteGlobalStatPassivesOnHost()
        {
            float nextHealth;
            float healthDelta = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(
                1f, appliedRemoteGundromedaFactor, out nextHealth);
            if (healthDelta != 1f)
            {
                AIActor.HealthModifier *= healthDelta;
                appliedRemoteGundromedaFactor = nextHealth;
            }
            float nextSpeed;
            float speedDelta = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(
                1f, appliedRemoteEnemyBulletSpeedFactor, out nextSpeed);
            if (speedDelta != 1f)
            {
                Projectile.BaseEnemyBulletSpeedMultiplier *= speedDelta;
                appliedRemoteEnemyBulletSpeedFactor = nextSpeed;
            }
        }

        private void ReconcileRemoteGlobalStatPassivesOnHost()
        {
            if (IsClient || !hosting || !sessionStarted)
            {
                ResetRemoteGlobalStatPassivesOnHost();
                return;
            }
            EnsureGlobalStatPassiveCaches();
            int gundromedaCount = CountRemotePeersHoldingAnyPickupId(cachedGundromedaPickupIds);
            float gundromedaPct = cachedGundromedaPrefab != null ? cachedGundromedaPrefab.percentageHealthReduction : 0.1f;
            float desiredHealthFactor = MasteryHiddenFloorRules.ComputeStackedReductionFactor(gundromedaCount, gundromedaPct);
            float nextHealth;
            float healthDelta = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(
                desiredHealthFactor, appliedRemoteGundromedaFactor, out nextHealth);
            if (healthDelta != 1f)
            {
                AIActor.HealthModifier *= healthDelta;
                appliedRemoteGundromedaFactor = nextHealth;
            }
            int speedCount = CountRemotePeersHoldingAnyPickupId(cachedEnemyBulletSpeedPickupIds);
            float speedPct = cachedEnemyBulletSpeedPrefab != null ? cachedEnemyBulletSpeedPrefab.percentageSpeedReduction : 0.25f;
            float desiredSpeedFactor = MasteryHiddenFloorRules.ComputeStackedReductionFactor(speedCount, speedPct);
            float nextSpeed;
            float speedDelta = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(
                desiredSpeedFactor, appliedRemoteEnemyBulletSpeedFactor, out nextSpeed);
            if (speedDelta != 1f)
            {
                Projectile.BaseEnemyBulletSpeedMultiplier *= speedDelta;
                appliedRemoteEnemyBulletSpeedFactor = nextSpeed;
            }
        }
    }
}
