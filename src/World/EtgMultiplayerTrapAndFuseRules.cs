using System;

namespace EtgMultiplayer
{
    internal static class TrapAndFuseRules
    {
        internal const byte EnvironmentChestFuseLit = 9;
        internal const byte EnvironmentChestFuseKilled = 10;
        internal const byte EnvironmentChestFuseExploded = 11;
        internal const byte EnvironmentChestMimicTransformed = 12;
        internal const byte BrazierActionFlipNorth = 11;
        internal const byte BrazierActionFlipEast = 12;
        internal const byte BrazierActionFlipSouth = 13;
        internal const byte BrazierActionFlipWest = 14;
        internal const byte BrazierActionBreak = 15;
        internal const byte BabyDragunActionBase = 20;
        internal const byte BabyDragunActionReleased = 25;
        internal const byte InvisibleBridgeActionBase = 30;
        internal const int InvisibleBridgeGenMod = 30;
        internal const byte GungeonEggActionHatch = 60;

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

        internal static byte EncodeBrazierFlipVector(float dx, float dy)
        {
            if (Math.Abs(dx) >= Math.Abs(dy))
                return dx >= 0f ? BrazierActionFlipEast : BrazierActionFlipWest;
            return dy >= 0f ? BrazierActionFlipNorth : BrazierActionFlipSouth;
        }

        internal static bool TryDecodeBrazierAction(byte action, out bool isBreak, out float dirX, out float dirY)
        {
            if (action == BrazierActionFlipNorth) { isBreak = false; dirX = 0f; dirY = 1f; return true; }
            if (action == BrazierActionFlipEast) { isBreak = false; dirX = 1f; dirY = 0f; return true; }
            if (action == BrazierActionFlipSouth) { isBreak = false; dirX = 0f; dirY = -1f; return true; }
            if (action == BrazierActionFlipWest) { isBreak = false; dirX = -1f; dirY = 0f; return true; }
            if (action == BrazierActionBreak) { isBreak = true; dirX = 0f; dirY = 0f; return true; }
            isBreak = false;
            dirX = 0f;
            dirY = 0f;
            return false;
        }

        internal static byte EncodeBabyDragunJailAction(int itemsEaten, bool released)
        {
            if (released) return BabyDragunActionReleased;
            int clamped = itemsEaten < 0 ? 0 : (itemsEaten > 4 ? 4 : itemsEaten);
            return (byte)(BabyDragunActionBase + clamped);
        }

        internal static bool TryDecodeBabyDragunJailAction(byte action, out int itemsEaten, out bool released)
        {
            if (action == BabyDragunActionReleased)
            {
                itemsEaten = 4;
                released = true;
                return true;
            }
            if (action >= BabyDragunActionBase && action <= BabyDragunActionBase + 4)
            {
                itemsEaten = action - BabyDragunActionBase;
                released = false;
                return true;
            }
            itemsEaten = 0;
            released = false;
            return false;
        }

        internal static int ComputeInvisibleBridgeSeed(int floorSeed, int baseX, int baseY, int generation)
        {
            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ (uint)floorSeed) * 16777619u;
                h = (h ^ (uint)baseX) * 16777619u;
                h = (h ^ (uint)baseY) * 16777619u;
                h = (h ^ (uint)generation) * 16777619u;
                int seed = (int)(h & 0x7FFFFFFFu);
                return seed == 0 ? 1 : seed;
            }
        }

        internal static byte EncodeInvisibleBridgeGeneration(int generation)
        {
            int wrapped = ((generation % InvisibleBridgeGenMod) + InvisibleBridgeGenMod) % InvisibleBridgeGenMod;
            return (byte)(InvisibleBridgeActionBase + wrapped);
        }

        internal static bool TryDecodeInvisibleBridgeGeneration(byte action, out int generation)
        {
            if (action >= InvisibleBridgeActionBase && action < InvisibleBridgeActionBase + InvisibleBridgeGenMod)
            {
                generation = action - InvisibleBridgeActionBase;
                return true;
            }
            generation = 0;
            return false;
        }
    }
}
