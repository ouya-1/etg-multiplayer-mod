using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class OwnedAudioEmitter : MonoBehaviour
    {
        private void OnDestroy()
        {
            if (AkSoundEngine.IsInitialized()) AkSoundEngine.UnregisterGameObj(gameObject);
        }

        internal static void DestroyPools(GameObject[] impact, GameObject[] kick)
        {
            foreach (GameObject emitter in impact)
                if (emitter != null) UnityEngine.Object.Destroy(emitter);
            foreach (GameObject emitter in kick)
                if (emitter != null) UnityEngine.Object.Destroy(emitter);
        }
    }
}
