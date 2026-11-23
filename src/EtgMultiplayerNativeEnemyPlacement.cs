using System;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #343: the client exiles locally generated actors inside Object.Instantiate (AIActor.OnEnable),
    // but DungeonPlaceableUtility.InstantiateDungeonPlaceable runs IPlaceConfigurable only after
    // Instantiate returns. WallMimicController.ConfigureOnPlacement derives its hideout cells from
    // transform.position and indexes Dungeon.data without a bounds check, so every client wall mimic
    // aborted Dungeon.Regenerate. Native configuration sees the pre-exile position; the actor itself
    // stays disabled, hidden and exiled.
    public partial class EtgMultiplayerPlugin
    {
        private static long quarantinedPlacements;

        private void InstallNativeEnemyPlacementHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(WallMimicController), "ConfigureOnPlacement"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "QuarantinedPlacementPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "QuarantinedPlacementFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "RegisterEnemy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "QuarantinedEnemyRegisterPrefix"));
            InstallBossLightHooks(harmony);
            InstallHelicopterSnowHooks(harmony);
        }

        public static bool QuarantinedEnemyRegisterPrefix(RoomHandler __instance, AIActor enemy)
        {
            // The client disables native local spawns in OnEnable, but placement registers them later.
            if (enemy.GetComponent<NativeEnemyQuarantine>() == null) return true;
            __instance.EverHadEnemies = true;
            return false;
        }

        private static NativeEnemyQuarantine ExiledPlacementOwner(Component placed)
        {
            if (placed == null) return null;
            for (Transform owner = placed.transform; owner != null; owner = owner.parent)
            {
                NativeEnemyQuarantine quarantine = owner.GetComponent<NativeEnemyQuarantine>();
                if (quarantine != null) return quarantine.ExileOffset == Vector3.zero ? null : quarantine;
            }
            return null;
        }

        public static void QuarantinedPlacementPrefix(WallMimicController __instance, ref NativeEnemyQuarantine __state)
        {
            __state = ExiledPlacementOwner(__instance);
            if (__state != null) __state.transform.position -= __state.ExileOffset;
        }

        public static Exception QuarantinedPlacementFinalizer(Exception __exception, NativeEnemyQuarantine __state)
        {
            if (__state == null) return __exception;
            __state.transform.position += __state.ExileOffset;
            quarantinedPlacements++;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
                plugin.LogBoth("QUARANTINE-PLACEMENT WallMimicController count=" + quarantinedPlacements
                    + (__exception == null ? " ok" : " error=" + __exception.GetType().Name));
            return __exception;
        }
    }
}
