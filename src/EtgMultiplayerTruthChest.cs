using System;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentTruthChestUnsealed = 8;

        private void InstallTruthChestHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(OpenTruthChest), "OpenChest"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TruthChestOpenPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "OnBroken"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TruthChestBrokenPostfix"));
        }

        public static bool TruthChestOpenPrefix(OpenTruthChest __instance, ref bool ___m_opened)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (___m_opened) return false;
            RoomHandler room = GameManager.Instance.Dungeon.GetRoomFromPosition(
                __instance.Owner.transform.position.IntXY(VectorConversions.Floor));
            foreach (Chest chest in room.GetComponentsInRoom<Chest>())
            {
                if (!chest.IsTruthChest) continue;
                int id = EnvironmentId(EnvironmentChest, chest);
                if (plugin.IsClient)
                {
                    if (!plugin.TransportReady || !plugin.HasManualPeer) continue;
                    uint txn = ++plugin.environmentRequestCounter;
                    if (txn == 0) txn = ++plugin.environmentRequestCounter;
                    byte[] packet = plugin.BuildEnvironmentRequestPacket(id, EnvironmentChest, 0f,
                        chest.transform.position, txn);
                    packet[24] = EnvironmentTruthChestUnsealed;
                    plugin.DispatchEnvironmentRequest(packet, id, txn);
                }
                else plugin.ApplyTruthChestRequest(id);
            }
            ___m_opened = true;
            return false;
        }

        private static Chest FindTruthChest(int id)
        {
            foreach (Chest chest in StaticReferenceManager.AllChests)
                if (chest != null && chest.IsTruthChest && EnvironmentId(EnvironmentChest, chest) == id)
                    return chest;
            return null;
        }

        private byte ApplyTruthChestRequest(int id)
        {
            EnvironmentState state;
            if (environmentStates.TryGetValue(id, out state)
                && (state.destroyed || state.lastStatus == EnvironmentOpened
                    || state.lastStatus == EnvironmentChestCarried))
            {
                PublishEnvironmentState(state, state.lastStatus);
                return EnvironmentAckTerminal;
            }
            Chest chest = FindTruthChest(id);
            if (chest == null) return EnvironmentAckBusy;
            if (chest.IsBroken || chest.IsOpen)
            {
                PublishTruthChestState(chest, chest.IsBroken ? EnvironmentBroken : EnvironmentOpened);
                return EnvironmentAckTerminal;
            }
            ApplyTruthChestUnseal(chest);
            PublishTruthChestState(chest, EnvironmentTruthChestUnsealed);
            return EnvironmentAckApplied;
        }

        private void PublishTruthChestState(Chest chest, byte status)
        {
            int id = EnvironmentId(EnvironmentChest, chest);
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentChest, position = chest.transform.position };
                environmentStates[id] = state;
            }
            if (state.lastStatus == EnvironmentChestCarried) return;
            state.truthChest = true;
            state.destroyed = status == EnvironmentBroken;
            state.coopChest = (string)AccessTools.Field(typeof(Chest), "overrideOpenAnimName").GetValue(chest) == "coop_chest_open";
            if (state.lastStatus != status || state.revision == 0)
            {
                state.revision++;
                if (state.revision == 0) state.revision = 1;
            }
            PublishEnvironmentState(state, status);
        }

        public static void TruthChestBrokenPostfix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || !__instance.IsTruthChest || !__instance.IsBroken) return;
            plugin.PublishTruthChestState(__instance, EnvironmentBroken);
        }

        private static void ApplyTruthChestUnseal(Chest chest)
        {
            bool locked = chest.IsLocked || chest.IsSealed;
            chest.IsLocked = false;
            chest.IsSealed = false;
            if (!locked) return;
            Transform lockRoot = chest.transform.Find("lock");
            tk2dSpriteAnimator animator = lockRoot != null ? lockRoot.GetComponentInChildren<tk2dSpriteAnimator>() : null;
            if (animator == null) return;
            animator.StopAndResetFrame();
            animator.PlayAndDestroyObject("truth_lock_open");
        }

        private bool TryReplayTruthChestUnseal(int id)
        {
            if (IsChestCarrySourceTerminal(id)) return true;
            Chest chest = FindTruthChest(id);
            if (chest == null) return false;
            if (!chest.IsBroken) ApplyTruthChestUnseal(chest);
            return true;
        }

        private void RestoreTruthChestUnseal(Chest chest)
        {
            if (chest == null || !chest.IsTruthChest || chest.IsBroken) return;
            int id = EnvironmentId(EnvironmentChest, chest);
            EnvironmentState state;
            if (environmentStates.TryGetValue(id, out state)
                && (state.lastStatus == EnvironmentTruthChestUnsealed || state.lastStatus == EnvironmentOpened))
                ApplyTruthChestUnseal(chest);
        }
    }
}
