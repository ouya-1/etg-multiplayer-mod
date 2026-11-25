using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentChestFuseLit = 9;
        private const byte EnvironmentChestFuseKilled = 10;
        private const byte EnvironmentChestFuseExploded = 11;

        internal static bool IsChestFuseStatus(byte status)
        {
            return status == EnvironmentChestFuseLit
                || status == EnvironmentChestFuseKilled
                || status == EnvironmentChestFuseExploded;
        }

        // Returns: 0 = ignore/already active, 1 = trigger directly, 2 = snap Resetting(3)->Ready(0) then trigger.
        internal static int ClassifyBasicTrapReplayState(int currentState, bool isTimerTrap)
        {
            if (currentState == 0) return 1;
            if (isTimerTrap && currentState == 3) return 2;
            return 0;
        }

        internal static bool ShouldApplyChestFuseTransition(bool chestBroken, bool chestOpen,
            byte currentFuseStatus, byte incomingStatus)
        {
            if (!IsChestFuseStatus(incomingStatus)) return false;
            if (incomingStatus == EnvironmentChestFuseExploded) return !chestBroken;
            if (chestBroken || chestOpen || currentFuseStatus == EnvironmentChestFuseExploded) return false;
            if (incomingStatus == EnvironmentChestFuseLit && currentFuseStatus == EnvironmentChestFuseLit) return false;
            return true;
        }

        internal static byte EncodeMineCartSwitchDirection(bool useAlternate)
        {
            return (byte)(useAlternate ? 2 : 1);
        }

        internal static bool TryDecodeMineCartSwitchDirection(byte direction, out bool useAlternate)
        {
            if (direction == 1) { useAlternate = false; return true; }
            if (direction == 2) { useAlternate = true; return true; }
            useAlternate = false;
            return false;
        }
    }
}
