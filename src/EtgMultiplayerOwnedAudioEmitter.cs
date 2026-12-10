using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class OwnedAudioEmitter : MonoBehaviour
    {
        internal bool registered = true;

        private void OnDestroy()
        {
            if (!registered) return;
            registered = false;
            if (AkSoundEngine.IsInitialized())
            {
                AkSoundEngine.StopAll(gameObject);
                AkSoundEngine.UnregisterGameObj(gameObject);
            }
        }

        internal static void DestroyPools(GameObject[] impact, GameObject[] kick)
        {
            foreach (GameObject emitter in impact)
                if (emitter != null) UnityEngine.Object.Destroy(emitter);
            foreach (GameObject emitter in kick)
                if (emitter != null) UnityEngine.Object.Destroy(emitter);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        partial void MarkOwnedAudioEmitterRegistered(GameObject target, bool value)
        {
            if (target == null) return;
            OwnedAudioEmitter owned = target.GetComponent<OwnedAudioEmitter>();
            if (value)
            {
                if (owned == null) owned = target.AddComponent<OwnedAudioEmitter>();
                owned.registered = true;
            }
            else if (owned != null)
            {
                owned.registered = false;
            }
        }
    }
}
