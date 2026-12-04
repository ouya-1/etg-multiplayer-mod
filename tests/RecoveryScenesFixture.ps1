function Read-RecoveryScenesFixture([string]$Project, [switch]$NeedsSceneType) {
    $cache = [IO.File]::ReadAllText((Join-Path $Project 'src/EtgMultiplayerRecoveryScenes.cs'))
    $scenes = [IO.File]::ReadAllText((Join-Path $Project 'src/EtgMultiplayerFloorScenes.cs'))
    $scenes = $scenes.Substring($scenes.IndexOf('namespace EtgMultiplayer'))
    $cache = $cache.Substring($cache.IndexOf('namespace EtgMultiplayer'))
    $sceneType = if ($NeedsSceneType) { 'namespace UnityEngine.SceneManagement { public struct Scene {} }' } else { '' }
    'using System.Collections.Generic; using Dungeonator; using UnityEngine; using Scene = UnityEngine.SceneManagement.Scene; using UnityEngine.SceneManagement;' + $sceneType + $cache + $scenes + @'
namespace UnityEngine {
    public partial class GameObject {
        public static GameObject Find(string name) { return null; }
    }
    public static class RecoverySceneRootBoundary {
        public static void GetRootGameObjects<T>(this T scene, List<GameObject> roots) {
            roots.Clear();
        }
    }
}
namespace UnityEngine.SceneManagement {
    public enum LoadSceneMode { Single, Additive }
    public static class SceneManager {
        public static event System.Action<Scene, LoadSceneMode> sceneLoaded;
    }
}
'@
}
