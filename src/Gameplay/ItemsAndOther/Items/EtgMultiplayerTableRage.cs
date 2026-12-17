using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct TableRageBits
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write(byte[] packet, int offset)
            {
                if (offset > packet.Length - 4) throw new System.ArgumentException();
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        public struct TableFlipOrigin
        {
            public byte slot;
            public uint binding;
        }

        public struct TableRageScopeState
        {
            public bool active;
            public FlippableCover previous;
        }

        private sealed class TableEffectSourceScopeCore
        {
            private TableFlipOrigin? tableChainOrigin;
            private FlippableCover tableRageSource;

            public TableFlipOrigin? ChainOrigin { get { return tableChainOrigin; } }
            public FlippableCover ItemSource { get { return tableRageSource; } }

            public TableFlipOrigin? EnterChain(TableFlipOrigin origin)
            {
                TableFlipOrigin? previous = tableChainOrigin;
                tableChainOrigin = origin;
                return previous;
            }

            public void LeaveChain(TableFlipOrigin? previous)
            {
                tableChainOrigin = previous;
            }

            public TableRageScopeState EnterItemEffect(FlippableCover table)
            {
                TableRageScopeState scope = new TableRageScopeState { previous = tableRageSource, active = true };
                tableRageSource = table;
                return scope;
            }

            public void LeaveItemEffect(TableRageScopeState scope)
            {
                if (scope.active) tableRageSource = scope.previous;
            }

            public void ClearEnvironment()
            {
                tableChainOrigin = null;
                tableRageSource = null;
            }
        }

        private readonly Dictionary<int, TableFlipOrigin> tableFlipOrigins = new Dictionary<int, TableFlipOrigin>();
        private static readonly FieldInfo TableNativeFlipper = AccessTools.Field(typeof(FlippableCover), "m_flipperPlayer");
        private readonly TableEffectSourceScopeCore tableEffectSources = new TableEffectSourceScopeCore();

        private void InstallTableRageHooks(Harmony harmony)
        {
            MethodInfo doEffect = AccessTools.Method(typeof(TableFlipItem), "DoEffect");
            if (doEffect != null)
            {
                harmony.Patch(doEffect,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TableDoEffectPrefix"),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TableRageSourceFinalizer"));
            }
            MethodInfo doEffectCompleted = AccessTools.Method(typeof(TableFlipItem), "DoEffectCompleted");
            if (doEffectCompleted != null)
                harmony.Patch(doEffectCompleted,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TableFlipOwnerPrefix"));
            MethodInfo handleRage = AccessTools.Method(typeof(TableFlipItem), "HandleRageEffect");
            if (handleRage != null)
                harmony.Patch(handleRage,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TableRageEffectPrefix"));
        }

        private void CaptureTableFlipOrigin(FlippableCover cover)
        {
            if (cover.IsFlipped) return;
            int id = TableId(cover);
            if (tableFlipOrigins.ContainsKey(id)) return;
            TableFlipOrigin? chain = tableEffectSources.ChainOrigin;
            TableFlipOrigin origin = chain ?? new TableFlipOrigin { slot = 255 };
            if (!chain.HasValue && ReferenceEquals(TableNativeFlipper.GetValue(cover), GameManager.Instance.PrimaryPlayer))
                origin = new TableFlipOrigin { slot = 0, binding = LocalOriginBinding() };
            tableFlipOrigins[id] = origin;
        }

        private void WriteTableFlipOrigin(byte[] packet, int id)
        {
            TableFlipOrigin origin;
            if (!tableFlipOrigins.TryGetValue(id, out origin)) origin.slot = 255;
            packet[27] = origin.slot;
            new TableRageBits { Word = origin.binding }.Write(packet, 28);
        }

        public static bool TableFlockingPrefix(TableFlipItem __instance, FlippableCover table, out TableFlipOrigin? __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            // The finalizer also runs on skipped flips; save the enclosing origin before any guard.
            __state = plugin != null ? plugin.tableEffectSources.ChainOrigin : null;
            if (__instance == null || !__instance.TableFlocking) return true;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient)
            {
                if (table != null)
                {
                    int tableId = TableId(table);
                    if (tableId > 0)
                    {
                        UnityEngine.Vector2 pos = table.transform != null ? (UnityEngine.Vector2)table.transform.position : UnityEngine.Vector2.zero;
                        plugin.SendCustomEnvironmentTrapRequest(tableId, pos, ClientTableFlockingTrapAction);
                    }
                }
                return false;
            }
            TableFlipOrigin origin;
            if (!plugin.tableFlipOrigins.TryGetValue(TableId(table), out origin)) origin.slot = 255;
            plugin.tableEffectSources.EnterChain(origin);
            return true;
        }

        public static void TableFlockingFinalizer(TableFlipOrigin? __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.tableEffectSources.LeaveChain(__state);
        }

        public static bool TableDoEffectPrefix(TableFlipItem __instance, FlippableCover obj, out TableRageScopeState __state)
        {
            __state = default(TableRageScopeState);
            if (!TableFlipOwnerPrefix(__instance, obj)) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) __state = plugin.tableEffectSources.EnterItemEffect(obj);
            return true;
        }

        public static void TableRageSourceFinalizer(TableRageScopeState __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.tableEffectSources.LeaveItemEffect(__state);
        }

        public static bool TableFlipOwnerPrefix(TableFlipItem __instance, FlippableCover obj)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (__instance == null || obj == null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || __instance.Owner != gm.PrimaryPlayer) return false;
            TableFlipOrigin origin;
            return plugin.tableFlipOrigins.TryGetValue(TableId(obj), out origin)
                && origin.slot == (plugin.IsClient ? plugin.mySlot : 0)
                && origin.binding == plugin.LocalOriginBinding();
        }

        public static bool TableRageEffectPrefix(TableFlipItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            TableFlipOrigin origin;
            return __instance.Owner == GameManager.Instance.PrimaryPlayer
                && plugin.tableFlipOrigins.TryGetValue(TableId(plugin.tableEffectSources.ItemSource), out origin)
                && origin.slot == (plugin.IsClient ? plugin.mySlot : 0)
                && origin.binding == plugin.LocalOriginBinding();
        }
    }
}
