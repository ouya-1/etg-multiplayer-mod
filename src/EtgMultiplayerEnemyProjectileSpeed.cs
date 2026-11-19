using System.Reflection;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo EnemyProjectileTurboModifier =
            AccessTools.Field(typeof(PlayerController), "m_turboEnemyBulletModifier");

        private void InstallEnemyProjectileSpeedHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerStats), "GetTotalEnemyProjectileSpeedMultiplier"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyProjectileSpeedPostfix"));
        }

        public static void EnemyProjectileSpeedPostfix(ref float __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient) return;
            plugin.RefreshPlayerStatsFloor();
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!plugin.CoopSlotConnected(slot)) continue;
                Peer owner;
                if (!plugin.statsReportOwners.TryGetValue(slot, out owner) || owner != plugin.FindPeerBySlot(slot)) continue;
                __result *= plugin.statsTable.ValueFor(slot, PlayerStatsWire.EnemyProjectileSpeedPosition, 1f);
            }
        }
    }
}
