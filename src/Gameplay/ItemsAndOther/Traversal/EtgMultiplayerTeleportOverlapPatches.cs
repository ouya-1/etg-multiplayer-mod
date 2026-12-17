using System;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallTeleportOverlapGhostPatches(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(PlayerController), "WarpToPoint",
                    new[] { typeof(Vector2), typeof(bool), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerWarpToPointGhostPostfix"));
            h.Patch(AccessTools.Method(typeof(PlayerController), "Reinitialize", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerReinitializeGhostPostfix"));
        }

        public static void PlayerWarpToPointGhostPostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            RegisterTeleportedPlayerObstacleGhost(__instance.specRigidbody);
        }

        public static void PlayerReinitializeGhostPostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            RegisterTeleportedPlayerObstacleGhost(__instance.specRigidbody);
        }
    }
}
