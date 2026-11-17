using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallGhostEquipmentHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DualWieldSynergyProcessor), "CheckStatus"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostDualWieldPrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostCompanionLutePrefix"));
        }

        public static bool GhostDualWieldPrefix(Gun ___m_gun, PlayerController ___m_cachedPlayer)
        {
            PlayerController player = ___m_cachedPlayer;
            if (player == null && ___m_gun != null) player = ___m_gun.CurrentOwner as PlayerController;
            return player == null || !IsNetworkGhost(player);
        }

        public static void GhostCompanionLutePrefix(PlayerController ___m_owner,
            ref bool ___m_hasLuteBuff, ref GameObject ___m_luteOverheadVfx)
        {
            if (___m_owner == null || !IsNetworkGhost(___m_owner)) return;
            if (___m_luteOverheadVfx != null) UnityEngine.Object.Destroy(___m_luteOverheadVfx);
            ___m_luteOverheadVfx = null;
            ___m_hasLuteBuff = false;
        }
    }
}
