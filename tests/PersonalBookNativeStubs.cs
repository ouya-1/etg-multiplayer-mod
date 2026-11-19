using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second)
        { return ReferenceEquals(first, second) || (!(bool)first && !(bool)second); }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static readonly List<GameObject> created = new List<GameObject>();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Object Instantiate(Object original, Vector3 position, Quaternion rotation)
        {
            GameObject clone = new GameObject(); clone.transform.position = position;
            created.Add(clone); return clone;
        }
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static void DontDestroyOnLoad(Object value) { }
    }
    public class GameObject : Object
    {
        public bool activeSelf = true;
        private Transform cachedTransform;
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public Transform transform { get { return cachedTransform ?? (cachedTransform = new Transform { gameObject = this }); } }
        public T GetComponent<T>() where T : Component, new()
        {
            Component component;
            if (!components.TryGetValue(typeof(T), out component))
            { component = new T { gameObject = this }; components.Add(typeof(T), component); }
            return (T)component;
        }
        public T GetComponentInChildren<T>() where T : Component, new() { return GetComponent<T>(); }
        public void SetActive(bool active)
        {
            activeSelf = active;
            if (!active) foreach (Component component in components.Values)
            { MonoBehaviour behaviour = component as MonoBehaviour; if (behaviour != null) behaviour.StopAllCoroutines(); }
        }
    }
    public class Component : Object
    {
        private GameObject owner;
        public string name = "fixture";
        public GameObject gameObject { get { return owner ?? (owner = new GameObject()); } set { owner = value; } }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component, new() { return gameObject.GetComponent<T>(); }
    }
    public class Transform : Component
    {
        public Vector3 position;
        private readonly Dictionary<string, Transform> children = new Dictionary<string, Transform>();
        public Transform Find(string name)
        {
            Transform child;
            if (!children.TryGetValue(name, out child)) { child = new GameObject().transform; children.Add(name, child); }
            return child;
        }
    }
    public class Coroutine
    {
        public IEnumerator routine;
        public bool done;
    }
    public class MonoBehaviour : Component
    {
        public readonly List<Coroutine> routines = new List<Coroutine>();
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            Coroutine coroutine = new Coroutine { routine = routine };
            coroutine.done = !routine.MoveNext();
            if (!coroutine.done) routines.Add(coroutine);
            return coroutine;
        }
        public void StopAllCoroutines() { foreach (Coroutine routine in routines) routine.done = true; routines.Clear(); }
        public void Step()
        {
            if (!gameObject.activeSelf) return;
            foreach (Coroutine coroutine in routines.ToArray())
            {
                if (!routines.Contains(coroutine)) continue;
                Coroutine child = coroutine.routine.Current as Coroutine;
                if (child != null && !child.done) continue;
                if (!coroutine.routine.MoveNext()) { coroutine.done = true; routines.Remove(coroutine); }
            }
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public Vector3 WithY(float value) { return new Vector3(x, value, z); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public class AnimationCurve { public float Evaluate(float value) { return value; } }
    public class Camera { public bool enabled; public float depth; }
    public class Material { public object shader; }
    public class MeshRenderer { public bool enabled; public Material sharedMaterial = new Material(); }
    public static class Time { public static int frameCount = 1; }
    public static class Debug { public static void Log(object value) { } public static void LogError(object value) { } }
}
public static class Vector3Extensions
{
    public static Vector3 WithY(Vector3 vector, float y) { return vector.WithY(y); }
    public static Vector3 WithY(float y, Vector3 vector) { return vector.WithY(y); }
}
public static class ShaderCache { public static object Acquire(string key) { return key; } }
public static class BraveResources { public static UnityEngine.Object Load(string path) { return new GameObject(); } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject owner) { } }
public class dfControl : Component { public bool IsVisible = true, IsInteractive = true, IsEnabled = true; }
public class dfButton : dfControl { }
public class dfLabel : dfControl { }
public class dfPanel : dfControl
{
    public Vector3 RelativePosition;
    public dfGUIManager GUIManager { get { return GetComponent<dfGUIManager>(); } }
    public void BringToFront() { }
}
public class dfInputManager : Component { public bool enabled = true; }
public class dfGUIManager : Component
{
    public bool enabled = true;
    public Camera RenderCamera = new Camera { enabled = true };
    public static dfControl modal;
    public static dfControl GetModalControl() { return modal; }
    public static void PopModal() { modal = null; }
    public static void SetFocus(dfControl control) { }
}
public class EncounterTrackable : UnityEngine.Object { }
public class EncounterDatabaseEntry { public string name; }
public class AmmonomiconPokedexEntry : Component
{
    public object ChildSprite;
    public EncounterTrackable linkedEncounterTrackable;
    public void ForceFocus() { }
}
public class AmmonomiconFrameDefinition { public float frameTime = 0.1f; }
public class AmmonomiconBookmarkController
{
    public string TargetNewPageLeft = "left", TargetNewPageRight = "right";
    public AmmonomiconPageRenderer.PageType LeftPageType, RightPageType;
    public bool enabled, IsCurrentPage;
    public int appearances;
    public void TriggerAppearAnimation() { enabled = true; appearances++; }
    public void Disable() { enabled = false; }
}
public partial class AmmonomiconInstanceManager : MonoBehaviour
{
    public dfGUIManager GuiManager = new dfGUIManager { enabled = false, RenderCamera = new Camera { enabled = false } };
    public AmmonomiconBookmarkController[] bookmarks = {
        new AmmonomiconBookmarkController { LeftPageType = AmmonomiconPageRenderer.PageType.EQUIPMENT_LEFT,
            RightPageType = AmmonomiconPageRenderer.PageType.EQUIPMENT_RIGHT },
        new AmmonomiconBookmarkController { LeftPageType = AmmonomiconPageRenderer.PageType.ITEMS_LEFT,
            RightPageType = AmmonomiconPageRenderer.PageType.ITEMS_RIGHT },
        new AmmonomiconBookmarkController { LeftPageType = AmmonomiconPageRenderer.PageType.DEATH_LEFT,
            RightPageType = AmmonomiconPageRenderer.PageType.DEATH_RIGHT }
    };
    private int m_currentlySelectedBookmark;
}
public partial class AmmonomiconPageRenderer : MonoBehaviour
{
    public enum PageType { EQUIPMENT_LEFT, EQUIPMENT_RIGHT, ITEMS_LEFT, ITEMS_RIGHT, DEATH_LEFT, DEATH_RIGHT }
    public PageType pageType;
    public MeshRenderer targetRenderer = new MeshRenderer();
    public dfGUIManager guiManager;
    private Camera m_camera = new Camera();
    public dfControl LastFocusTarget;
    public void EnableRendering()
    { guiManager.gameObject.SetActive(true); m_camera.depth++; m_camera.enabled = targetRenderer.enabled = true; guiManager.GetComponent<dfInputManager>().enabled = true; }
    public void ForceUpdateLanguageFonts() { }
    public void SetRightDataPageTexts(object sprite, EncounterTrackable target) { }
    public void SetRightDataPageUnknown() { }
    public void UpdateOnBecameActive() { }
    public AmmonomiconPokedexEntry GetPokedexEntry(EncounterTrackable target) { return null; }
    private IEnumerator HandleFrameDelayedInactivation() { yield return null; guiManager.gameObject.SetActive(false); }
}
public partial class AmmonomiconController : MonoBehaviour
{
    public static AmmonomiconController Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static AmmonomiconController ForceInstance { get { return Instance; } }
    private bool m_isOpen, m_isOpening, m_isClosing, m_isPageTransitioning, m_transitionIsQueued, m_queuedNextPage;
    private bool m_applicationFocus = true;
    public bool HandlingQueuedUnlocks;
    private string m_queuedLeftPath, m_queuedRightPath;
    private AmmonomiconPageRenderer.PageType m_queuedLeftType, m_queuedRightType;
    private AmmonomiconPageRenderer m_CurrentLeftPageManager, m_CurrentRightPageManager, m_ImpendingLeftPageManager, m_ImpendingRightPageManager;
    private AmmonomiconInstanceManager m_AmmonomiconInstance = new AmmonomiconInstanceManager();
    private GameObject m_AmmonomiconBase = new GameObject();
    private float m_cachedCorePanelY = -1f, GLOBAL_ANIMATION_SCALE = 1f;
    public float TotalDepartureTime = 0.5f, DepartureYTotalDistance = 100;
    public AnimationCurve DepartureYCurve = new AnimationCurve();
    public List<AmmonomiconFrameDefinition> OpenAnimationFrames = Frames(24), CloseAnimationFrames = Frames(2),
        TurnPageLeftAnimationFrames = Frames(4), TurnPageRightAnimationFrames = Frames(4);
    public readonly Dictionary<AmmonomiconPageRenderer.PageType, AmmonomiconPageRenderer> cache =
        new Dictionary<AmmonomiconPageRenderer.PageType, AmmonomiconPageRenderer>();
    public int frameWrites;
    public bool IsOpen { get { return m_isOpen; } }
    public bool IsOpening { get { return m_isOpening; } }
    public bool IsClosing { get { return m_isClosing; } }
    public bool IsTurningPage { get { return m_isPageTransitioning; } }
    public bool Queued { get { return m_transitionIsQueued; } }
    public AmmonomiconInstanceManager Ammonomicon { get { return m_AmmonomiconInstance; } }
    public AmmonomiconPageRenderer CurrentLeftPageRenderer { get { return m_CurrentLeftPageManager; } }
    public AmmonomiconPageRenderer CurrentRightPageRenderer { get { return m_CurrentRightPageManager; } }
    public AmmonomiconPageRenderer ImpendingLeftPageRenderer { get { return m_ImpendingLeftPageManager; } }
    public AmmonomiconPageRenderer ImpendingRightPageRenderer { get { return m_ImpendingRightPageManager; } }
    public float CoreY { get { return m_AmmonomiconBase.transform.Find("Core").GetComponent<dfPanel>().RelativePosition.y; } }
    private static List<AmmonomiconFrameDefinition> Frames(int count)
    { List<AmmonomiconFrameDefinition> frames = new List<AmmonomiconFrameDefinition>(); for (int index = 0; index < count; index++) frames.Add(new AmmonomiconFrameDefinition()); return frames; }
    private void SetFrame(AmmonomiconFrameDefinition frame) { frameWrites++; }
    private float GetAnimationLength(List<AmmonomiconFrameDefinition> frames) { return frames.Count * 0.1f; }
    private AmmonomiconPageRenderer LoadPageUIAtPath(string path, AmmonomiconPageRenderer.PageType pageType, bool isPreCache, bool isVictory)
    { return LoadPageUIAtPath(path, pageType); }
    private AmmonomiconPageRenderer LoadPageUIAtPath(string path, AmmonomiconPageRenderer.PageType pageType)
    {
        AmmonomiconPageRenderer page;
        if (!cache.TryGetValue(pageType, out page))
        {
            GameObject root = new GameObject(); page = root.GetComponent<AmmonomiconPageRenderer>();
            page.pageType = pageType; page.guiManager = root.GetComponent<dfGUIManager>(); cache.Add(pageType, page);
        }
        page.EnableRendering(); return page;
    }
}
public class AppearedInTheGungeonController : MonoBehaviour
{
    public EncounterDatabaseEntry entry;
    public void Appear(EncounterDatabaseEntry value) { entry = value; StartCoroutine(Animation()); }
    public void ShwoopClosed() { StartCoroutine(Animation()); }
    private IEnumerator Animation() { yield return null; yield return null; }
}
public class GungeonActions { public bool pressed; public bool AnyActionPressed() { return pressed; } }
public class BraveInput : UnityEngine.Object
{
    public static BraveInput PrimaryPlayerInstance = new BraveInput(), SecondaryPlayerInstance = new BraveInput();
    public GungeonActions ActiveActions = new GungeonActions();
    public static BraveInput GetInstanceForPlayer(int index) { return PrimaryPlayerInstance; }
    public void Flush() { }
}
public class PlayerController : Component
{
    public int PlayerIDX;
    public readonly HashSet<string> locks = new HashSet<string>();
    public void ClearInputOverride(string source) { locks.Remove(source); }
}
public class GameOptions
{
    public enum FullscreenStyle { WINDOWED, BORDERLESS }
    public bool HasEverSeenAmmonomicon;
    public FullscreenStyle CurrentFullscreenStyle;
}
public class GameCursorController : Component { public bool clipped; public void ToggleClip(bool value) { clipped = value; } }
public class CameraController : Component
{
    public bool ManualControl;
    public Vector3 OverridePosition;
    public void SetManualControl(bool control, bool lerp) { ManualControl = control; }
}
public class LevelNameUI { public void BanishLevelNameText() { } }
public class GameUIRoot : Component
{
    public static GameUIRoot Instance;
    public LevelNameUI levelNameUI = new LevelNameUI();
    public bool menuVisible;
    public readonly HashSet<string> hidden = new HashSet<string>();
    [MethodImpl(MethodImplOptions.NoInlining)] public void HidePauseMenu()
    { menuVisible = false; if (AmmonomiconController.HasInstance && AmmonomiconController.Instance.IsOpen) AmmonomiconController.Instance.CloseAmmonomicon(); }
    public void ToggleLowerPanels(bool visible, bool permanent, string source) { if (visible) hidden.Remove(source); else hidden.Add(source); }
    public void ShowCoreUI(string source) { hidden.Remove(source); }
    public void HideCoreUI(string source) { hidden.Add(source); }
    public void ToggleAllDefaultLabels(bool visible, string source) { if (visible) hidden.Remove(source); else hidden.Add(source); }
    public void ForceClearReload() { }
}
public static class BraveTime
{
    public static readonly Dictionary<GameObject, float> multipliers = new Dictionary<GameObject, float>();
    public static void RegisterTimeScaleMultiplier(float value, GameObject source) { multipliers[source] = value; }
}
public partial class GameManager : MonoBehaviour
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static GameOptions Options = new GameOptions();
    public static float INVARIANT_DELTA_TIME = 0.1f;
    private bool m_paused, m_preventUnpausing, m_pauseLockedCamera;
    public bool IsSelectingCharacter;
    public GameType CurrentGameType;
    public bool IsPaused { get { return m_paused; } }
    public bool PreventPausing { get { return m_preventUnpausing; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public CameraController MainCameraController = new CameraController();
    public readonly List<EncounterDatabaseEntry> queued = new List<EncounterDatabaseEntry>();
    public readonly List<EncounterDatabaseEntry> confirmed = new List<EncounterDatabaseEntry>();
    public List<EncounterDatabaseEntry> GetQueuedTrackables() { return new List<EncounterDatabaseEntry>(queued); }
    public void AcknowledgeKnownTrackable(EncounterDatabaseEntry entry) { confirmed.Add(entry); queued.Remove(entry); }
    [MethodImpl(MethodImplOptions.NoInlining)] public void ClearPerLevelData()
    { GameUIRoot.Instance = null; AmmonomiconController.Instance = null; }
}
