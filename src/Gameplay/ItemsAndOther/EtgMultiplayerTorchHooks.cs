using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool TorchBeamCollisionPrefix(TorchController __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && __instance != null
                && MasteryHiddenFloorRules.ShouldRedirectTorchBeamCollision(plugin.sessionStarted, __0 != null))
            {
                SubmitTorchCollision(__instance, __0);
                return false;
            }
            return true;
        }
    }
}
