using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class TorchBeamCollision
    {
        internal static bool ShouldSubmit(bool sessionActive, Projectile projectile)
        {
            return MasteryHiddenFloorRules.ShouldRedirectTorchBeamCollision(sessionActive, projectile != null);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static bool TorchBeamCollisionPrefix(TorchController __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && __instance != null
                && TorchBeamCollision.ShouldSubmit(plugin.sessionStarted, __0))
            {
                SubmitTorchCollision(__instance, __0);
                return false;
            }
            return true;
        }
    }
}
