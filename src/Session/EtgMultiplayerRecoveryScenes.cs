namespace EtgMultiplayer
{
    using Dungeonator;
    using UnityEngine.SceneManagement;

    internal static class RecoveryScenes
    {
        private static Dungeon recoverySceneDungeon;
        private static bool recoverySceneEventsBound;
        private static FloorScenes recoveryScenes;

        internal static FloorScenes Current()
        {
            if (!recoverySceneEventsBound)
            {
                SceneManager.sceneLoaded += RecoveryScenesLoaded;
                recoverySceneEventsBound = true;
            }
            Dungeon dungeon = GameManager.Instance.Dungeon;
            if (recoverySceneDungeon != dungeon)
            {
                recoveryScenes = new FloorScenes(dungeon);
                recoverySceneDungeon = dungeon;
            }
            return recoveryScenes;
        }

        private static void RecoveryScenesLoaded(Scene scene, LoadSceneMode mode)
        {
            recoverySceneDungeon = null;
        }
    }
}
