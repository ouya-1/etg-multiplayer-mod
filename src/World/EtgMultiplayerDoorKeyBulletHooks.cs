using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class DoorKeyBulletCollision
    {
        internal static bool WasUnlockable(DungeonDoorController door)
        {
            return door != null && door.isLocked && !door.lockIsBusted && !door.IsSealed;
        }

        internal static void ReadProjectile(CollisionData collision, out bool hasKeyBullet, out bool hasKeyProjModifier)
        {
            hasKeyBullet = collision != null && collision.OtherRigidbody != null
                && collision.OtherRigidbody.GetComponent<KeyBullet>() != null;
            hasKeyProjModifier = collision != null && collision.OtherRigidbody != null
                && collision.OtherRigidbody.GetComponent<KeyProjModifier>() != null;
        }

        internal static bool ShouldSyncUnlock(DungeonDoorController door, bool sessionActive, bool replaying,
            bool wasLocked, bool hasKeyBullet, bool hasKeyProjModifier)
        {
            return MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(sessionActive, replaying, wasLocked,
                door != null && !door.isLocked, hasKeyBullet, hasKeyProjModifier);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static void DoorKeyBulletCollisionPrefix(DungeonDoorController __instance, out bool __state)
        {
            __state = DoorKeyBulletCollision.WasUnlockable(__instance);
        }

        private static void DoorKeyBulletCollisionPostfix(DungeonDoorController __instance,
            CollisionData __0, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            bool hasKeyBullet, hasKeyProjModifier;
            DoorKeyBulletCollision.ReadProjectile(__0, out hasKeyBullet, out hasKeyProjModifier);
            if (plugin != null && DoorKeyBulletCollision.ShouldSyncUnlock(__instance,
                plugin.sessionStarted, plugin.applyingDoorState, __state, hasKeyBullet, hasKeyProjModifier))
            {
                DoorLockUnlockedPostfix(__instance);
            }
        }
    }
}
