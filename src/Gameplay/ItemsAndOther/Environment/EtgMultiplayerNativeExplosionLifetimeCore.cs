using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class NativeExplosionLifetimeCore
    {
        private int explosionGeneration;
        private readonly Dictionary<int, EnemyExplosionWire.Frame> nativeExplosionWarnings =
            new Dictionary<int, EnemyExplosionWire.Frame>();
        private readonly Dictionary<int, EnemyExplosionWire.Frame> nativeMechDeathEffects =
            new Dictionary<int, EnemyExplosionWire.Frame>();

        internal int Generation { get { return explosionGeneration; } }

        internal void Track(int instanceId, EnemyExplosionWire.Frame frame)
        {
            if (!EnemyExplosionWire.ValidFrame(frame)) return;
            if (frame.Kind == EnemyExplosionWire.Warning)
                nativeExplosionWarnings[instanceId] = frame;
            else if (frame.Kind == EnemyExplosionWire.MechDeath)
                nativeMechDeathEffects[instanceId] = frame;
        }

        internal bool TryTake(int instanceId, out EnemyExplosionWire.Frame start)
        {
            if (nativeExplosionWarnings.TryGetValue(instanceId, out start))
            {
                nativeExplosionWarnings.Remove(instanceId);
                return true;
            }
            if (!nativeMechDeathEffects.TryGetValue(instanceId, out start)) return false;
            nativeMechDeathEffects.Remove(instanceId);
            return true;
        }

        // Invalidate iterators before destroying views. Despawn callbacks still need the starts.
        internal void AdvanceGeneration()
        {
            explosionGeneration++;
        }

        internal void ClearTracked()
        {
            nativeExplosionWarnings.Clear();
            nativeMechDeathEffects.Clear();
        }
    }
}
