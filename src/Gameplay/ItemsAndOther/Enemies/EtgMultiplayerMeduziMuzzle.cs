using UnityEngine;

namespace EtgMultiplayer
{
    internal static class MeduziMuzzle
    {
        internal const string Guid = "c367f00240a64d5d9f3c26484dc35833";
        // SpinAttackBehavior.spinVfx resolves through AIAnimator.OtherVFX, not AIBulletBank.
        // The animation channel calls the original PlayVfx/StopVfx; this only observes its real objects.
        internal static int LiveVfxCount(VFXPool pool)
        {
            int count = 0;
            if (pool != null) pool.ForEach(delegate(GameObject effect) {
                if (effect != null && effect.activeInHierarchy) count++;
            });
            return count;
        }
    }
}
