using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerCigarettePoolReference : MonoBehaviour
    {
        internal EtgMultiplayerPlugin.CigaretteSource Source;

        private void OnDespawned()
        {
            if (Source == null) return;
            Source.Smoke = null;
            Source = null;
        }
    }
}
