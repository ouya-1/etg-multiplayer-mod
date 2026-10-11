using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo quarantineBlockerCells =
            AccessTools.Field(typeof(PlacedBlockerConfigurable), "m_allOccupiedCells");
        private static readonly FieldInfo quarantineCellRoom =
            AccessTools.Field(typeof(OccupiedCells), "m_cachedRoom");

        private void InstallNativeEnemyObstacleHooks(Harmony harmony)
        {
            if (quarantineBlockerCells == null || quarantineCellRoom == null)
                throw new MissingFieldException("Native quarantine obstacle fields unavailable");
            harmony.Patch(AccessTools.Method(typeof(PlacedBlockerConfigurable), "ConfigureOnPlacement"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeQuarantineBlockerPrefix"));
        }

        public static bool NativeQuarantineBlockerPrefix(PlacedBlockerConfigurable __instance)
        {
            if (__instance == null) return true;
            // Placement invokes disabled behaviours directly, after the actor's OnEnable.
            for (Transform owner = __instance.transform; owner != null; owner = owner.parent)
                if (owner.GetComponent<NativeEnemyQuarantine>() != null) return false;
            return true;
        }

        internal static void ReleaseNativeQuarantineObstacles(NativeEnemyQuarantine quarantine)
        {
            if (quarantine == null) return;
            PlacedBlockerConfigurable[] blockers =
                quarantine.GetComponentsInChildren<PlacedBlockerConfigurable>(true);
            for (int i = 0; i < blockers.Length; i++)
            {
                PlacedBlockerConfigurable blocker = blockers[i];
                if (blocker == null) continue;
                List<OccupiedCells> cells = (List<OccupiedCells>)quarantineBlockerCells.GetValue(blocker);
                if (cells == null) continue;
                for (int j = 0; j < cells.Count; j++)
                {
                    if (cells[j] == null) continue;
                    RoomHandler room = (RoomHandler)quarantineCellRoom.GetValue(cells[j]);
                    // Clear() resolves the moved body's room; only the registration room owns this entry.
                    if (Pathfinder.HasInstance && room != null)
                        Pathfinder.Instance.DeregisterObstacle(cells[j], room);
                }
                cells.Clear();
                quarantineBlockerCells.SetValue(blocker, null);
            }
        }
    }
}
