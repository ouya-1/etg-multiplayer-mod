using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerRageFacePoolReference : MonoBehaviour
    {
        internal EtgMultiplayerPlugin.RageFaceSource Source;

        private void OnDespawned()
        {
            if (Source == null) return;
            Source.Ended = true;
            Source.Plugin.SamplePlayerRageFace(Source);
            Source = null;
        }

        private void OnDestroy() { OnDespawned(); }
    }
}
