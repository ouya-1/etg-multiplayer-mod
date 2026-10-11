using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class AuthoredAudioEmitterLease : MonoBehaviour
    {
        private object lease = new object();

        internal object CurrentLease { get { return isActiveAndEnabled ? lease : null; } }

        private void OnEnable() { lease = new object(); }
        private void OnDisable() { lease = new object(); }
        private void OnDestroy() { lease = new object(); }
        private void OnTransformParentChanged() { lease = new object(); }
    }
}
