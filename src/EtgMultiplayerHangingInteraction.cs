using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentHangingRequest = 9;
        private static readonly FieldInfo NativeHangingSubsidiary =
            AccessTools.Field(typeof(HangingObjectController), "m_subsidiary");

        public static bool HangingObjectInteractPrefix(HangingObjectController __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if ((bool)NativeHangingHasFallen.GetValue(__instance)
                || (bool)NativeHangingSubsidiary.GetValue(__instance)) return true;
            if (__0 != GameManager.Instance.PrimaryPlayer || !plugin.EnvironmentSceneReady()
                || !plugin.TransportReady || !plugin.HasManualPeer) return false;
            int id = EnvironmentId(EnvironmentTrap, __instance);
            uint transaction = ++plugin.environmentRequestCounter;
            if (transaction == 0) transaction = ++plugin.environmentRequestCounter;
            byte[] packet = plugin.BuildEnvironmentTrapRequestPacket(id, __instance.transform.position, transaction);
            packet[24] = EnvironmentHangingRequest;
            plugin.DispatchEnvironmentRequest(packet, id, transaction);
            return false;
        }

        private byte ApplyHangingInteractionRequest(byte[] packet, int slot)
        {
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            EnvironmentState state;
            if (environmentStates.TryGetValue(id, out state) && state.terminalTrigger)
                return EnvironmentAckApplied;
            HangingObjectController hanging = FindHanging(id, position);
            if (hanging == null) return EnvironmentAckUnknown;
            Vector2 playerPosition;
            if (!TryCoopPosition(slot, out playerPosition)
                || hanging.GetDistanceToPoint(playerPosition) >= 1f) return EnvironmentAckUnknown;
            return CallHangingFall(hanging) ? EnvironmentAckApplied : EnvironmentAckUnknown;
        }
    }
}
