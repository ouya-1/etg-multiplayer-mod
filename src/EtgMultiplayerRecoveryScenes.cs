using Dungeonator;
using UnityEngine.SceneManagement;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static Dungeon recoverySceneDungeon;
        private static bool recoverySceneEventsBound;
        private static FloorScenes recoveryScenes;

        private static FloorScenes CurrentRecoveryScenes()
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
