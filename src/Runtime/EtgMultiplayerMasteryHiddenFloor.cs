using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // Attached only to the local client's spawned jar, never to the pickup prefab.
    internal sealed class ClientBeeJar : MonoBehaviour
    {
        internal bool Burst;
    }

    public partial class EtgMultiplayerPlugin : IMasteryWorldResetPort
    {
        private static readonly FieldInfo MasteryCrestOpenField =
            AccessTools.Field(typeof(CrestDoorController), "m_isOpen");
        private static readonly FieldInfo MasteryCrestCryoField =
            AccessTools.Field(typeof(CrestDoorController), "m_cryoBool");
        private static readonly FieldInfo MasterySecretOpenedField =
            AccessTools.Field(typeof(SecretFloorInteractableController), "m_hasOpened");
        private static readonly FieldInfo MasterySecretLoadingField =
            AccessTools.Field(typeof(SecretFloorInteractableController), "m_isLoading");
        private static readonly FieldInfo MasterySecretCryoField =
            AccessTools.Field(typeof(SecretFloorInteractableController), "m_cryoBool");
        private static readonly MethodInfo MasterySecretValidMethod =
            AccessTools.Method(typeof(SecretFloorInteractableController), "IsValidForUse");
        private static readonly FieldInfo MasteryHellHoleActiveField =
            AccessTools.Field(typeof(HellDragZoneController), "m_holeIsActive");
        private static readonly FieldInfo MasteryHellCryoField =
            AccessTools.Field(typeof(HellDragZoneController), "m_cryoBool");
        private static readonly FieldInfo MasterySellExplodedField =
            AccessTools.Field(typeof(SellCellController), "m_isExploded");
        private static readonly MethodInfo MasterySellWidthMethod =
            AccessTools.Method(typeof(SellCellController), "GetWidth");
        private static readonly MethodInfo MasterySellHeightMethod =
            AccessTools.Method(typeof(SellCellController), "GetHeight");
        private static readonly FieldInfo DemonFaceContainedPlayersField =
            AccessTools.Field(typeof(DemonFaceController), "m_containedPlayers");
        private static readonly MethodInfo DemonFaceHandleEjectionMethod =
            AccessTools.Method(typeof(DemonFaceController), "HandleEjection",
                new Type[] { typeof(PlayerController), typeof(bool) });

        private readonly HiddenFloorSceneCache hiddenFloorCache = HiddenFloorSceneCache.Shared;
        private readonly HiddenFloorTransitionWitnessCore hiddenFloorWitness = new HiddenFloorTransitionWitnessCore();
        private readonly HiddenFloorEntryDwell hiddenFloorEntryDwell = new HiddenFloorEntryDwell(MaxPeers + 1);

        private void InstallMasteryAndHiddenFloorHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            TryInstallStartupHook("InstallActiveShieldBindingHooks", () => InstallActiveShieldBindingHooks(harmony));
            MethodInfo bossClear = AccessTools.Method(typeof(RoomHandler), "HandleBossClearReward");
            if (bossClear != null)
            {
                harmony.Patch(bossClear,
                    prefix: new HarmonyMethod(hooks, "BossMasteryPerPlayerPrefix"),
                    postfix: new HarmonyMethod(hooks, "BossMasteryPerPlayerPostfix"));
            }
            MethodInfo statRecorded = AccessTools.Method(hooks, "EnemyKillStatRecorded", new Type[] { typeof(TrackedStats) });
            if (statRecorded != null)
            {
                harmony.Patch(statRecorded, prefix: new HarmonyMethod(hooks, "SuppressBroadcastMasteryStatPrefix"));
            }
            InstallMasterySceneHooks(harmony, hooks);
            MethodInfo applyTrap = AccessTools.Method(hooks, "ApplyEnvironmentTrapRequest");
            InstallMasteryTrapAndReplayHooks(harmony, hooks, statRecorded, applyTrap);
            InstallMasteryActiveItemHooks(harmony, hooks);
            InstallMasteryOrbitalAndHitHooks(harmony, hooks);
            InstallMasteryStatusAndCollisionHooks(harmony, hooks, applyTrap);
            InstallMasteryTargetingAndCompanionHooks(harmony, hooks);
            InstallMasteryCaptureAndStunHooks(harmony, hooks, applyTrap);
        }

        private static void PatchSleepingEnvFinder(Harmony harmony, Type hooks, string targetName, string postfixName)
        {
            MethodInfo method = AccessTools.Method(hooks, targetName);
            if (method != null)
            {
                harmony.Patch(method, postfix: new HarmonyMethod(hooks, postfixName));
            }
        }

        private readonly ClientBleedCore clientBleed = new ClientBleedCore();

        private void TickClientBleed(float now)
        {
            if (!clientBleed.HasPending) return;
            if (!IsClient || !sessionStarted || clientStatusEffectFloor != myFloor) clientBleed.Clear();
            else clientBleed.Flush(this, now);
        }

        private void TickMasteryAndHiddenFloor()
        {
            if (IsClient && sessionStarted && activeEffectsState.activeItemFairyGrants != 0)
                CompleteFairyCapture(null);
            TickClientBleed(Time.unscaledTime);
            if (!hosting || !sessionStarted || IsClient) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null) return;

            TickBossFlawlessTracking(gm.Dungeon);
            // Reconnect wait freezes the world, but stair dwell uses unscaled time and falls can trigger immediately.
            if (reconnectWait.Slot == 0) TickHiddenFloorForLivingRemotes(gm);
            TickRemoteYellowChamberCharmed();
            ReconcileRemoteGlobalStatPassivesOnHost();
        }

        // #2293: 切层竞态下 TeleporterController.portalVFX 可能已随旧层销毁，防止 HandleTeleport 协程抛出空引用异常。
        private static bool TeleporterSetReturnActivePrefix(TeleporterController __instance)
        {
            if (__instance == null || __instance.portalVFX == null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.IsLoadingLevel) return false;
            return true;
        }

        void IMasteryWorldResetPort.ClearSleepingGunslingCache()
        {
            sleepingGunslingCacheDungeon = null;
            sleepingGunslingCache = null;
            sleepingGunslingNextEmptyScanAt = 0f;
        }

        void IMasteryWorldResetPort.ClearNpcGunslingCache()
        {
            ClearGunslingNpcCache();
        }

        void IMasteryWorldResetPort.ClearPendingWorldRequests()
        {
            fireplaceExtinguishRequestAt.Clear();
            clientChestFuseTimedOut.Clear();
            gungeonEggRequestAt.Clear();
        }

        void IMasteryWorldResetPort.ResetMimicPassives()
        {
            chestMimicFloor.ResetMimics();
        }

        void IMasteryWorldResetPort.ResetYellowChamberReplicas()
        {
            roomItemFloors.ResetYellowChamberFloor();
            remoteYellowChamberCharmed.Clear();
            remoteYellowChamberSlotsScratch.Clear();
        }

        void IMasteryWorldResetPort.ResetClientAura()
        {
            roomItemFloors.ResetClientAuraFloor();
            clientAuraPendingDamage.Clear();
            clientAuraLastFlushAt.Clear();
        }

        void IMasteryWorldResetPort.ClearItemReplicaTargets()
        {
            clientItemReplicaTargets.Clear();
        }

        void IMasteryWorldResetPort.ResetLocalGunChests()
        {
            chestMimicFloor.ResetLocalChests();
        }

        void IMasteryWorldResetPort.ResetEmergencyCrateGate()
        {
            emergencyCrateSendGate.Reset();
        }

        private void ClearMasteryAndHiddenFloorState()
        {
            MasteryWorldReset.ClearMasteryGunslingCaches(this);
            MasteryCombatReset.ClearBlinkIterators(ownedClientBlinkIterators);
            ClearMasteryTemplates();
            masteryItemCredits.Reset();
            hiddenFloorCache.Clear();
            hiddenFloorWitness.EndLivingRemotePeriod();
            MasteryWorldReset.ClearMasteryWorldRequestsAndMimics(this);
            MasteryCombatReset.ClearMagazineRacks(magazineRackReplay);
            MasteryWorldReset.ClearMasteryWorldReplicas(this);
            hostRelodestoneTokens.Clear();
            hostFortuneFavorTokens.Clear();
            MasteryWorldReset.ClearMasteryGunDepletionChests(this);
            ClearMasteryOrbitalDotState();
            ClearMasteryBloodthirstState();
            ClearMasteryDirectStunState();
            ClearMasteryTrailGoopState();
            ClearMasteryStatusState();
            MasteryWorldReset.ClearMasteryEmergencyCrate(this);
            ClearMasteryStatusEnemyState();
        }
    }
}
