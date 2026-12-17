using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ActiveItemRequestFlagsShieldEnded = 0x40;

        internal sealed class ActiveItemShieldWindow
        {
            public uint ordinal;
            public float until;
        }

        private readonly Dictionary<ActiveShieldItem, uint> activeItemLocalShields =
            new Dictionary<ActiveShieldItem, uint>();

        // These two local resets can run without the normal floor teardown.
        // Invalidate the map before an ordinal can be reused, even on the same slot.
        private static void InstallActiveShieldBindingHooks(Harmony harmony)
        {
            System.Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.DeclaredMethod(hooks, "ClearLocalActiveItemBinding"),
                prefix: new HarmonyMethod(hooks, "ClearLocalActiveShieldsPrefix"));
            harmony.Patch(AccessTools.DeclaredMethod(hooks, "RestoreActiveItemOrdinal"),
                prefix: new HarmonyMethod(hooks, "ClearLocalActiveShieldsPrefix"));
        }

        private static void ClearLocalActiveShieldsPrefix(EtgMultiplayerPlugin __instance)
        {
            __instance.activeItemLocalShields.Clear();
        }

        public static void ActiveItemShieldEndPostfix(ActiveShieldItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            uint ordinal;
            if (plugin == null || !plugin.activeItemLocalShields.TryGetValue(__instance, out ordinal)) return;
            plugin.activeItemLocalShields.Remove(__instance);
            if (!plugin.IsClient || !plugin.sessionStarted || ordinal > plugin.activeEffectsState.activeItemUseOrdinal
                || ordinal <= plugin.activeEffectsState.activeItemRestoredOrdinal) return;
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = __instance.PickupObjectId;
            pending.ordinal = ordinal;
            pending.profile = ActiveProfileShield;
            pending.flags = ActiveItemRequestFlagsShieldEnded;
            pending.deadline = Time.unscaledTime + ActiveItemGiveUpSeconds;
            plugin.activeEffectsState.activeItemPending.Add(pending);
            plugin.SendActiveItemRequest(pending);
        }

        private void ApplyActiveItemShieldWindow(int slot, uint ordinal, float until)
        {
            ActiveItemShieldWindow window;
            if (!activeEffectsState.activeItemShieldUntil.TryGetValue(slot, out window) || ordinal > window.ordinal)
            {
                activeEffectsState.activeItemShieldUntil[slot] = new ActiveItemShieldWindow { ordinal = ordinal, until = until };
            }
            else if (ordinal == window.ordinal && until == 0f)
            {
                window.until = 0f;
            }
        }

        private bool HandleActiveItemShieldEndRequest(int slot, PeerHandle source, PlayerItem item, uint ordinal,
            byte profile, byte flags, Vector2 point)
        {
            if (profile != ActiveProfileShield || flags != ActiveItemRequestFlagsShieldEnded) return false;
            if (!IsManagedActiveProfile(item, profile)) { activeEffectsState.activeUseLedger.RecordInvalidUse(); return true; }
            ApplyActiveItemShieldWindow(slot, ordinal, 0f);
            byte[] answer = BuildActiveItemUsedPacket(slot, item.PickupObjectId, ordinal, profile, point,
                ActiveItemResultExecuted, ActiveItemReasonNone);
            if (answer == null) return true;
            answer[ActiveItemRequestFlagsOffset] = ActiveItemRequestFlagsShieldEnded;
            SendWorldPacket(answer, source);
            return true;
        }

        private bool HandleActiveItemShieldEndResult(byte[] packet, int itemId, uint ordinal, byte profile)
        {
            if (profile != ActiveProfileShield
                || packet[ActiveItemRequestFlagsOffset] != ActiveItemRequestFlagsShieldEnded) return false;
            if (!IsClient || packet[25] != mySlot || packet[5] != ActiveItemResultExecuted) return true;
            for (int i = activeEffectsState.activeItemPending.Count - 1; i >= 0; i--)
            {
                PendingActiveItemRequest pending = activeEffectsState.activeItemPending[i];
                if (pending.itemId == itemId && pending.ordinal == ordinal && pending.profile == profile
                    && pending.flags == ActiveItemRequestFlagsShieldEnded)
                    activeEffectsState.activeItemPending.RemoveAt(i);
            }
            return true;
        }
    }
}
