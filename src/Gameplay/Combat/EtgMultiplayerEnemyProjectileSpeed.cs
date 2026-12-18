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

        private IEtgSessionRoleView enemyProjectileSpeedRole;

        public static void EnemyProjectileSpeedPostfix(ref float __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (plugin.enemyProjectileSpeedRole == null)
                plugin.enemyProjectileSpeedRole = plugin.CreateSessionRoleView();
            EnemyProjectileSpeed.Apply(plugin.enemyProjectileSpeedRole, new EnemyProjectileSpeedSeats(plugin), ref __result);
        }

        // A borrowed, unboxed view. The stats table and peer identities stay in their owners.
        internal struct EnemyProjectileSpeedSeats
        {
            private readonly EtgMultiplayerPlugin plugin;
            internal EnemyProjectileSpeedSeats(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }
            internal void RefreshFloor() { plugin.RefreshPlayerStatsFloor(); }
            internal bool Connected(int slot) { return plugin.CoopSlotConnected(slot); }
            internal bool HasCurrentReport(int slot)
            {
                Peer owner;
                return plugin.statsReportOwners.TryGetValue(slot, out owner) && owner == plugin.FindPeerBySlot(slot);
            }
            internal float Multiplier(int slot)
            {
                return plugin.statsTable.ValueFor(slot, PlayerStatsWire.EnemyProjectileSpeedPosition, 1f);
            }
        }
    }

    internal static class EnemyProjectileSpeed
    {
        internal static void Apply(IEtgSessionRoleView role, EtgMultiplayerPlugin.EnemyProjectileSpeedSeats seats,
            ref float result)
        {
            if (!role.SessionStarted || !role.Hosting || role.IsClient) return;
            seats.RefreshFloor();
            for (int slot = 1; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
                if (seats.Connected(slot) && seats.HasCurrentReport(slot))
                    result *= seats.Multiplier(slot);
        }
    }
}
