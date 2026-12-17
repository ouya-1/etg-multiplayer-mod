using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void DoorKeyBulletCollisionPrefix(DungeonDoorController __instance, out bool __state)
        {
            __state = __instance != null && __instance.isLocked && !__instance.lockIsBusted && !__instance.IsSealed;
        }

        private static void DoorKeyBulletCollisionPostfix(DungeonDoorController __instance,
            CollisionData __0, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            bool hasKeyBullet = __0 != null && __0.OtherRigidbody != null
                && __0.OtherRigidbody.GetComponent<KeyBullet>() != null;
            bool hasKeyProjModifier = __0 != null && __0.OtherRigidbody != null
                && __0.OtherRigidbody.GetComponent<KeyProjModifier>() != null;
            if (plugin != null && MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(
                plugin.sessionStarted, plugin.applyingDoorState, __state,
                __instance != null && !__instance.isLocked, hasKeyBullet, hasKeyProjModifier))
            {
                DoorLockUnlockedPostfix(__instance);
            }
        }
    }
}
