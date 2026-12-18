using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // The registered targets stay on their original type and in their original file.
    public partial class EtgMultiplayerPlugin
    {
        private static void HostShopStealableSyncPostfix(BaseShopController __instance)
        {
            PublishShopStealableUpdate(Instance, __instance);
        }

        private static bool TryReplayShopStealableTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            return ReplayShopStealableTrap(__instance, packet, ref __result);
        }
    }

    internal sealed class ShopStealableCore
    {
        private readonly Dictionary<int, bool> hostShopStealableState = new Dictionary<int, bool>();
        private int hostShopStealableFloor = int.MinValue;
        private readonly Func<BaseShopController, int> trapId;

        internal ShopStealableCore(Func<BaseShopController, int> trapId)
        {
            this.trapId = trapId;
        }

        internal void EnterFloor(int floor)
        {
            if (hostShopStealableFloor == floor) return;
            hostShopStealableFloor = floor;
            hostShopStealableState.Clear();
        }

        internal bool TryRecordChange(int id, bool stealable)
        {
            bool previous;
            if (!hostShopStealableState.TryGetValue(id, out previous)) previous = false;
            if (previous == stealable) return false;
            hostShopStealableState[id] = stealable;
            return true;
        }

        internal BaseShopController FindShopByTrapIdOrPosition(List<BaseShopController> shops, int id, Vector2 position)
        {
            if (shops == null) return null;
            BaseShopController nearest = null;
            float best = 4f;
            bool finitePos = !float.IsNaN(position.x) && !float.IsInfinity(position.x)
                && !float.IsNaN(position.y) && !float.IsInfinity(position.y);
            for (int i = 0; i < shops.Count; i++)
            {
                BaseShopController candidate = shops[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (trapId(candidate) == id) return candidate;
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
    }
}
