#if !ETGM_DIFFICULTY_OFFLINE_TEST
using BepInEx.Configuration;

namespace EtgMultiplayer
{
    // Keep the live entries, not snapshots of their values. BindStartupConfig
    // assigns these in place, in the same order as the other startup settings.
    internal struct EtgMultiplayerRuntimeConfigState
    {
        internal ConfigEntry<bool> DebugMode;
        internal ConfigEntry<bool> ProfileFrameSeries;
        internal ConfigEntry<bool> GodMode;
        internal ConfigEntry<string> HostDifficultyV1;
        internal ConfigEntry<bool> ShrineAuthority;
        internal ConfigEntry<bool> HeartStorageAuthority;
        internal ConfigEntry<bool> DoorLockSync;
        internal ConfigEntry<bool> ChestCarryAuthority;
    }
}
#endif
