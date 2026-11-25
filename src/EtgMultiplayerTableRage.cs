using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public struct TableFlipOrigin
        {
            public byte slot;
            public uint binding;
        }

        private readonly Dictionary<int, TableFlipOrigin> tableFlipOrigins = new Dictionary<int, TableFlipOrigin>();
        private static readonly FieldInfo TableNativeFlipper = AccessTools.Field(typeof(FlippableCover), "m_flipperPlayer");
        private TableFlipOrigin? tableChainOrigin;
        private FlippableCover tableRageSource;

        private void InstallTableRageHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(TableFlipItem), "DoEffect"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TableRageSourcePrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TableRageSourceFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(TableFlipItem), "HandleRageEffect"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TableRageEffectPrefix"));
        }

        private void CaptureTableFlipOrigin(FlippableCover cover)
        {
            if (cover.IsFlipped) return;
            int id = TableId(cover);
            if (tableFlipOrigins.ContainsKey(id)) return;
            TableFlipOrigin origin = tableChainOrigin ?? new TableFlipOrigin { slot = 255 };
            if (!tableChainOrigin.HasValue && ReferenceEquals(TableNativeFlipper.GetValue(cover), GameManager.Instance.PrimaryPlayer))
                origin = new TableFlipOrigin { slot = 0, binding = LocalOriginBinding() };
            tableFlipOrigins[id] = origin;
        }

        private void WriteTableFlipOrigin(byte[] packet, int id)
        {
            TableFlipOrigin origin;
            if (!tableFlipOrigins.TryGetValue(id, out origin)) origin.slot = 255;
            packet[27] = origin.slot;
            System.BitConverter.GetBytes(origin.binding).CopyTo(packet, 28);
        }

        public static bool TableFlockingPrefix(FlippableCover table, out TableFlipOrigin? __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null ? plugin.tableChainOrigin : null;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return false;
            TableFlipOrigin origin;
            if (!plugin.tableFlipOrigins.TryGetValue(TableId(table), out origin)) origin.slot = 255;
            plugin.tableChainOrigin = origin;
            return true;
        }

        public static void TableFlockingFinalizer(TableFlipOrigin? __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.tableChainOrigin = __state;
        }

        public static void TableRageSourcePrefix(FlippableCover obj, out FlippableCover __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null ? plugin.tableRageSource : null;
            if (plugin != null) plugin.tableRageSource = obj;
        }

        public static void TableRageSourceFinalizer(FlippableCover __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.tableRageSource = __state;
        }

        public static bool TableRageEffectPrefix(TableFlipItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            TableFlipOrigin origin;
            return __instance.Owner == GameManager.Instance.PrimaryPlayer
                && plugin.tableFlipOrigins.TryGetValue(TableId(plugin.tableRageSource), out origin)
                && origin.slot == (plugin.IsClient ? plugin.mySlot : 0)
                && origin.binding == plugin.LocalOriginBinding();
        }
    }
}
