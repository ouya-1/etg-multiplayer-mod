using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class HangingInteractionPolicy
    {
        internal const byte RequestStatus = 9;
        private static readonly FieldInfo NativeHangingHasFallen =
            AccessTools.Field(typeof(HangingObjectController), "m_hasFallen");
        private static readonly FieldInfo NativeHangingSubsidiary =
            AccessTools.Field(typeof(HangingObjectController), "m_subsidiary");

        internal static bool Interact(EtgMultiplayerPlugin plugin, bool clientSession,
            HangingObjectController hanging, PlayerController player)
        {
            if (!clientSession || (bool)NativeHangingHasFallen.GetValue(hanging)
                || (bool)NativeHangingSubsidiary.GetValue(hanging)) return true;
            if (player != GameManager.Instance.PrimaryPlayer || !plugin.HangingRequestReady) return false;
            plugin.SendHangingInteractionRequest(hanging);
            return false;
        }

        internal static bool CanFall(HangingObjectController hanging, bool hasPlayerPosition, Vector2 playerPosition)
        {
            // Match the native rejection exactly, including an unordered distance.
            return hasPlayerPosition && !(hanging.GetDistanceToPoint(playerPosition) >= 1f);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        public static bool HangingObjectInteractPrefix(HangingObjectController __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || HangingInteractionPolicy.Interact(plugin, plugin.sessionStarted && plugin.IsClient,
                __instance, __0);
        }
    }
}
