using System;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentDragunBridge = 7;
        private static readonly System.Reflection.FieldInfo DragunDeathBridge =
            AccessTools.Field(typeof(DraGunRoomPlaceable), "m_deathBridge");

        public static void DragunDeathBridgePostfix(DraGunRoomPlaceable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || __instance == null || !__instance.DraGunKilled) return;
            MovingPlatform bridge = DragunDeathBridge.GetValue(__instance) as MovingPlatform;
            if (bridge == null || bridge.specRigidbody == null || !bridge.specRigidbody.enabled) return;
            int id = EnvironmentId(EnvironmentDragunBridge, __instance);
            if (id <= 0) return;
            EnvironmentState state;
            if (plugin.environmentState.environmentStates.TryGetValue(id, out state))
            {
                if (state.kind != EnvironmentDragunBridge || state.terminalTrigger) return;
            }
            else
            {
                state = new EnvironmentState { id = id, kind = EnvironmentDragunBridge,
                    position = __instance.transform.position };
                plugin.environmentState.environmentStates[id] = state;
            }
            state.terminalTrigger = true;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            plugin.PublishEnvironmentState(state, EnvironmentTriggered);
            plugin.LogBoth("Dragun death bridge published: id=" + id + " revision=" + state.revision);
        }

        private bool TryReplayDragunBridge(EnvironmentState state)
        {
            if (!IsClient || state == null || state.kind != EnvironmentDragunBridge
                || state.lastStatus != EnvironmentTriggered) return false;
            if (state.terminalTrigger) return true;
            float now = Time.unscaledTime;
            if (now < state.dragunBridgeDiscoveryAt || !EnvironmentReplayAllowed()) return false;
            DraGunRoomPlaceable target = state.waitingDragunBridge;
            if (MatchesDragunBridge(target, state))
            {
                MovingPlatform waiting = DragunDeathBridge.GetValue(target) as MovingPlatform;
                if (waiting == null || waiting.specRigidbody == null) return false;
            }
            state.waitingDragunBridge = null;
            target = FindDragunBridge(state);
            if (target == null)
            {
                state.dragunBridgeDiscoveryAt = now + 0.5f;
                return false;
            }
            MovingPlatform bridge = DragunDeathBridge.GetValue(target) as MovingPlatform;
            if (bridge == null || bridge.specRigidbody == null)
            {
                state.waitingDragunBridge = target;
                return false;
            }
            try
            {
                target.ExtendDeathBridge();
                target.DraGunKilled = true;
                state.terminalTrigger = true;
                LogBoth("Dragun death bridge replayed: id=" + state.id + " revision=" + state.revision);
                return true;
            }
            catch (Exception error)
            {
                EnvironmentLogThrottled("dragun-bridge", "Dragun bridge replay deferred: " + error.Message);
                return false;
            }
        }

        private static bool MatchesDragunBridge(DraGunRoomPlaceable candidate, EnvironmentState state)
        {
            return candidate != null && candidate.gameObject.activeInHierarchy
                && ((Vector2)candidate.transform.position - state.position).sqrMagnitude <= 64f
                && EnvironmentId(EnvironmentDragunBridge, candidate) == state.id;
        }

        private static DraGunRoomPlaceable FindDragunBridge(EnvironmentState state)
        {
            DraGunRoomPlaceable target = null;
            foreach (DraGunRoomPlaceable candidate in UnityEngine.Object.FindObjectsOfType<DraGunRoomPlaceable>())
            {
                if (!MatchesDragunBridge(candidate, state)) continue;
                if (target != null) return null;
                target = candidate;
            }
            return target;
        }

        private void TickClientDragunBridge()
        {
            // Keep terminal state until the native placeable finishes Start; floor reset clears this ledger.
            foreach (KeyValuePair<int, EnvironmentState> entry in environmentState.environmentStates)
            {
                EnvironmentState state = entry.Value;
                if (state.kind == EnvironmentDragunBridge && !state.terminalTrigger)
                    TryReplayDragunBridge(state);
            }
        }
    }
}
