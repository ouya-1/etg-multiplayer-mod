using System;

namespace EtgMultiplayer
{
    internal static class BossRushRoutes
    {
        // GameManager.GameMode values; the rows mirror InstantLoadBossRushFloor.
        internal const byte Normal = 2, Super = 3;
        internal const byte OrdinaryNormal = 4, OrdinarySuper = 5;
        private static readonly string[] Scenes = {
            "tt_castle", "tt_sewer", "tt5", "tt_cathedral",
            "tt_mines", "tt_catacombs", "tt_forge", "tt_bullethell" };
        private static readonly string[] Flows = {
            "Bossrush_01_Castle", "Bossrush_01a_Sewer", "Bossrush_02_Gungeon",
            "Bossrush_02a_Cathedral", "Bossrush_03_Mines", "Bossrush_04_Catacombs",
            "Bossrush_05_Forge", "Bossrush_06_BulletHell" };
        private static readonly string[] Prefabs = {
            "Base_Castle", "Base_Sewer", "Base_Gungeon", "Base_Cathedral",
            "Base_Mines", "Base_Catacombs", "Base_Forge", "Base_BulletHell" };
        private static readonly int[] Mainline = { 0, 2, 4, 5, 6 };

        internal static bool ValidMode(byte mode)
        {
            return UsesOrdinaryLoader(mode) || mode == Normal || mode == Super;
        }

        internal static bool UsesOrdinaryLoader(byte mode)
        {
            return mode == 0 || mode == OrdinaryNormal || mode == OrdinarySuper;
        }

        internal static bool ValidDestination(byte mode, int nextIndex, string scene)
        {
            if (UsesOrdinaryLoader(mode)) return nextIndex >= 0 && nextIndex <= 100;
            string flow, prefab;
            return TryResolve(mode, nextIndex, scene, out flow, out prefab);
        }

        internal static bool TryResolve(byte mode, int nextIndex, string scene,
            out string flow, out string prefab)
        {
            flow = prefab = null;
            int target = nextIndex - 1;
            int count = mode == Normal ? Mainline.Length : mode == Super ? Scenes.Length : 0;
            if (target < 1 || target > count) return false;
            int index = mode == Normal ? Mainline[target - 1] : target - 1;
            if (!string.Equals(scene, Scenes[index], StringComparison.Ordinal)) return false;
            flow = Flows[index];
            prefab = Prefabs[index];
            return true;
        }

        internal static bool TryDescribe(byte mode, string flow, string prefab, string scene,
            out int nextIndex)
        {
            nextIndex = 0;
            for (int next = 2; next <= 9; next++)
            {
                string expectedFlow, expectedPrefab;
                if (TryResolve(mode, next, scene, out expectedFlow, out expectedPrefab)
                    && string.Equals(flow, expectedFlow, StringComparison.Ordinal)
                    && string.Equals(prefab, expectedPrefab, StringComparison.Ordinal))
                {
                    nextIndex = next;
                    return true;
                }
            }
            return false;
        }
    }
}
