using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ShopStealableOnTrapAction = 0xB5;
        private const byte ShopStealableOffTrapAction = 0xB4;
        private readonly Dictionary<int, bool> hostShopStealableState = new Dictionary<int, bool>();
        private int hostShopStealableFloor = int.MinValue;

        private static BaseShopController FindShopByTrapIdOrPosition(int id, Vector2 position)
        {
            List<BaseShopController> shops = StaticReferenceManager.AllShops;
            if (shops == null) return null;
            BaseShopController nearest = null;
            float best = 4f;
            bool finitePos = IsFinite(position.x) && IsFinite(position.y);
            for (int i = 0; i < shops.Count; i++)
            {
                BaseShopController candidate = shops[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, candidate) == id) return candidate;
                if (finitePos)
                {
                    float sq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = candidate;
                    }
                }
            }
            return nearest;
        }

        private static void HostShopStealableSyncPostfix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __instance == null) return;
            if (plugin.hostShopStealableFloor != plugin.hostFloorCounter)
            {
                plugin.hostShopStealableFloor = plugin.hostFloorCounter;
                plugin.hostShopStealableState.Clear();
            }
            int id = EnvironmentId(EnvironmentTrap, __instance);
            if (id <= 0) return;
            bool stealable = __instance.IsCapableOfBeingStolenFrom;
            bool prev;
            if (!plugin.hostShopStealableState.TryGetValue(id, out prev)) prev = false;
            if (prev == stealable) return;
            plugin.hostShopStealableState[id] = stealable;
            byte action = stealable ? ShopStealableOnTrapAction : ShopStealableOffTrapAction;
            EnvironmentState state;
            if (!plugin.environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = __instance.transform.position };
                plugin.environmentState.environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = __instance.transform.position;
            state.switchDirection = action;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            plugin.PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private static bool TryReplayShopStealableTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted
                || packet == null || packet.Length < EnvironmentPacketSize || packet[25] != EnvironmentTrap)
                return true;
            byte action = packet[EnvironmentFlipDirectionOffset];
            if (action != ShopStealableOnTrapAction && action != ShopStealableOffTrapAction) return true;
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            BaseShopController shop = FindShopByTrapIdOrPosition(id, position);
            if (shop == null)
            {
                __result = false;
                return false;
            }
            shop.SetCapableOfBeingStolenFrom(action == ShopStealableOnTrapAction, "HostShopStealSync");
            __result = true;
            return false;
        }
    }
}
