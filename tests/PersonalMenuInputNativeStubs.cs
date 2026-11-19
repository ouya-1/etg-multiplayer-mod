using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
        public bool destroyed;
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation)
        { GameObject result = new GameObject(); result.transform.position = position; return result; }
        public static Object Instantiate(Object original, Vector3 position, Quaternion rotation)
        { return Instantiate((GameObject)original, position, rotation); }
    }
    public class GameObject : Object
    {
        public void SetActive(bool value) { }
        public int layer;
        private Transform cachedTransform;
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public Transform transform { get { return cachedTransform ?? (cachedTransform = new Transform { gameObject = this }); } }
        public T GetComponent<T>() where T : Component, new()
        {
            Component value;
            if (!components.TryGetValue(typeof(T), out value)) { value = new T { gameObject = this }; components.Add(typeof(T), value); }
            return (T)value;
        }
        public T GetComponentInChildren<T>() where T : Component, new() { return GetComponent<T>(); }
    }
    public class Component : Object
    {
        private GameObject owner;
        public string name;
        public GameObject gameObject { get { return owner ?? (owner = new GameObject()); } set { owner = value; } }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component, new() { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : Component, new() { return GetComponent<T>(); }
    }
    public class Transform : Component
    {
        public Vector3 position, localScale = new Vector3(1, 1, 1);
        public Transform parent;
        public Transform GetChild(int index) { return new GameObject().transform; }
        public Transform Find(string child) { return GetChild(0); }
    }
    public class MonoBehaviour : Component
    {
        public Coroutine StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } return new Coroutine(); }
        public void StopAllCoroutines() { }
    }
    public class Coroutine { }
    public class WaitForSeconds { public float seconds; public WaitForSeconds(float value) { seconds = value; } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public Vector2 WithX(float value) { return new Vector2(value, y); }
        public Vector3 ToVector3ZUp() { return new Vector3(x, y, 0); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public Vector2 XY() { return new Vector2(x, y); }
        public IntVector2 IntXY() { return new IntVector2((int)x, (int)y); }
        public Vector3 WithX(float value) { return new Vector3(value, y, z); }
        public Vector3 WithY(float value) { return new Vector3(x, value, z); }
        public Vector3 Quantize(float step) { return this; }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static Vector3 operator *(Vector3 value, float factor) { return new Vector3(value.x * factor, value.y * factor, value.z * factor); }
        public static Vector3 Lerp(Vector3 first, Vector3 last, float amount) { return first + (last - first) * amount; }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public struct Color { public static Color black { get { return new Color(); } } }
    public static class Mathf
    {
        public static int Abs(int value) { return Math.Abs(value); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static int Min(int first, int second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Sign(float value) { return Math.Sign(value); }
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
        public static float SmoothStep(float first, float last, float value) { return first + (last - first) * Clamp01(value); }
    }
    public static class Time { public static int frameCount; public static float timeSinceLevelLoad = 20f; }
    public enum KeyCode { Return, KeypadEnter, Space }
    public static class Input
    {
        public static Vector3 mousePosition;
        public static bool key, mouse;
        public static int reads;
        public static bool GetKeyDown(KeyCode code) { reads++; return key; }
        public static bool GetMouseButtonDown(int button) { reads++; return mouse; }
    }
    public class Camera
    {
        public Vector3 ScreenToWorldPoint(Vector3 value) { return value; }
        public Vector3 WorldToViewportPoint(Vector3 value) { return value; }
    }
    public class Renderer { public Material material = new Material(); public Material sharedMaterial = new Material(); }
    public class Material { public object shader; public void SetFloat(string key, float value) { } }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x ^ y; }
}
public class dfControl : Component
{
    public Vector2 Size = new Vector2(10, 10);
    public Vector3 RelativePosition;
    public bool IsVisible = true, IsInteractive = true, IsEnabled = true;
    public dfControl Parent;
    public dfControl() { Parent = this; }
    public T AddControl<T>() where T : dfControl, new() { return new T(); }
    public void AddControl(dfControl control) { }
}
public class dfPanel : dfControl { public void BringToFront() { } }
public class dfLabel : dfControl
{
    public object Font, ShadowOffset, TextAlignment, Pivot;
    public Color Color, ShadowColor;
    public bool AutoSize, WordWrap, ProcessMarkup, Shadow, CanFocus;
    public string Text;
    public float TextScale = 1;
}
public class dfButton : dfLabel
{
    public Color TextColor;
    public int focuses;
    public void Focus() { focuses++; }
}
public class dfMouseEventArgs { }
public class dfGUIManager
{
    public Camera RenderCamera = new Camera();
    public static readonly List<dfControl> modals = new List<dfControl>();
    public static int pushes, pops;
    public static dfControl GetModalControl() { return modals.Count == 0 ? null : modals[modals.Count - 1]; }
    public static void PushModal(dfControl control) { pushes++; modals.Add(control); }
    public static void PopModal() { pops++; modals.RemoveAt(modals.Count - 1); }
    public static void PopModalToControl(dfControl control, bool includeControl)
    {
        while (GetModalControl() != null && GetModalControl() != control) PopModal();
        if (includeControl && GetModalControl() == control) PopModal();
    }
}
public class dfSprite : dfControl
{
    public dfGUIManager GUIManager = new dfGUIManager();
    public float PixelsToUnits() { return 1; }
    public Vector3 GetCenter() { return transform.position; }
    public void Invalidate() { }
}
public class tk2dBaseSprite : Component
{
    public enum SpriteMaterialOverrideMode { OVERRIDE_MATERIAL_SIMPLE }
    public Vector2 WorldCenter;
    public Vector3 scale = new Vector3(1, 1, 1);
    public Renderer renderer = new Renderer();
    public float HeightOffGround;
    public SpriteMaterialOverrideMode OverrideMaterialMode;
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dClippedSprite : tk2dSprite { }
public class tk2dSpriteAnimationClip { public object[] frames = new object[1]; public float fps = 1; }
public class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip GetClipByName(string name) { return null; }
    public void Play(tk2dSpriteAnimationClip clip) { }
}
public static class ShaderCache { public static object Acquire(string key) { return null; } }
public static class BraveMathCollege
{ public static Vector3 LShapedMoveTowards(Vector3 start, Vector3 target, float horizontal, float vertical) { return target; } }
public class InputAction
{
    public bool pressed;
    public float raw;
    public int reads;
    public bool WasPressed { get { reads++; return pressed; } }
    public bool WasPressedAsDpadRepeating { get { reads++; return pressed; } }
    public bool WasPressedRepeating { get { reads++; return pressed; } }
    public bool IsPressed { get { reads++; return pressed; } }
    public float RawValue { get { reads++; return raw; } }
}
public class InputDevice
{
    public InputAction DPadRight = new InputAction(), DPadUp = new InputAction(), DPadLeft = new InputAction(), DPadDown = new InputAction();
    public InputAction LeftStickDown = new InputAction(), LeftStickUp = new InputAction(), LeftStickLeft = new InputAction(), LeftStickRight = new InputAction();
}
public class GungeonActions
{
    public InputAction EquipmentMenuAction = new InputAction(), PauseAction = new InputAction(), SelectLeft = new InputAction(), SelectRight = new InputAction();
    public InputAction CancelAction = new InputAction();
    public InputAction MenuSelectAction = new InputAction(), InteractAction = new InputAction(), GunQuickEquipAction = new InputAction();
    public InputAction GunUpAction = new InputAction(), GunDownAction = new InputAction(), Down = new InputAction(), Up = new InputAction(), Left = new InputAction(), Right = new InputAction();
    public InputDevice Device;
    public bool AnyActionPressed() { return EquipmentMenuAction.pressed || PauseAction.pressed || CancelAction.pressed || MenuSelectAction.pressed; }
}
public class BraveInput
{
    public static BraveInput instance = new BraveInput();
    public static BraveInput PlayerlessInstance { get { return instance; } }
    public static BraveInput PrimaryPlayerInstance { get { return instance; } }
    public static BraveInput SecondaryPlayerInstance { get { return instance; } }
    public GungeonActions ActiveActions = new GungeonActions();
    public bool keyboard = true;
    public int flushes;
    public static BraveInput GetInstanceForPlayer(int index) { return instance; }
    public bool IsKeyboardAndMouse(bool includeNone) { return keyboard; }
    public void Flush() { flushes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public bool WasAdvanceDialoguePressed(out bool suppress) { suppress = false; return true; }
}
public class Gun { public int CurrentAmmo = 10; }
public class GunInventory
{
    public List<Gun> AllGuns = new List<Gun> { new Gun(), new Gun(), new Gun() };
    public Gun CurrentGun { get { return AllGuns[0]; } }
}
public class PlayerController : Component
{
    public bool IsPrimaryPlayer = true, ForceMetalGearMenu;
    public int PlayerIDX, quickEquips, changes, shift, cachedGuns;
    public GunInventory inventory = new GunInventory();
    public readonly HashSet<string> locks = new HashSet<string>();
    public void SetInputOverride(string source) { locks.Add(source); }
    public void ClearInputOverride(string source) { locks.Remove(source); }
    public void DoQuickEquip() { quickEquips++; }
    public void CacheQuickEquipGun() { cachedGuns++; }
    public void ChangeGun(int direction, bool forceEmptySelect) { changes++; shift = direction; }
}
public class RoomHandler
{
    public enum VisibilityStatus { CURRENT }
    public VisibilityStatus visibility;
    public void OnBecameVisible(object source) { }
}
public class DungeonData { public RoomHandler Entrance = new RoomHandler(); }
public class Dungeon { public DungeonData data = new DungeonData(); }
public class CameraController
{
    public float OverrideZoomScale, CurrentZoomScale;
    public Vector3 OverridePosition;
    public Camera Camera = new Camera();
    public void SetManualControl(bool manualControl, bool shouldLerp) { }
}
public class GameOptions
{
    public enum FullscreenStyle { WINDOWED, BORDERLESS }
    public FullscreenStyle CurrentFullscreenStyle;
    public bool AllowMoveKeysToChangeGuns;
}
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int sessionReads;
    public bool IsInSession { get { sessionReads++; return false; } }
}
public partial class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public enum LevelOverrideState { NONE, FOYER }
    public static GameManager Instance = new GameManager();
    public static GameOptions Options = new GameOptions();
    public static bool IsBossIntro;
    public static float INVARIANT_DELTA_TIME = 0.02f;
    public bool m_paused, m_preventUnpausing, IsSelectingCharacter, IsLoadingLevel, IsFoyer;
    private bool m_bgChecksActive;
    public int LastPausingPlayerID, pauses, unpauses;
    public GameType CurrentGameType;
    public LevelOverrideState CurrentLevelOverrideState;
    private Dungeon m_dungeon = new Dungeon();
    public Dungeon Dungeon { get { return m_dungeon; } }
    public CameraController MainCameraController = new CameraController();
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController[] AllPlayers { get { return PrimaryPlayer == null ? new PlayerController[0] : new[] { PrimaryPlayer }; } }
    public bool IsPaused { [MethodImpl(MethodImplOptions.NoInlining)] get { return m_paused; } }
    public bool PreventPausing { get { return m_preventUnpausing; } }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Pause() { pauses++; m_paused = true; GameUIRoot.Instance.ShowPauseMenu(); }
    [MethodImpl(MethodImplOptions.NoInlining)] public void PauseRaw(bool preventUnpausing = false)
    { m_paused = true; if (preventUnpausing) m_preventUnpausing = true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Unpause() { unpauses++; m_paused = false; GameUIRoot.Instance.HidePauseMenu(); }
    public void FixtureInvariantUpdate() { InvariantUpdate(INVARIANT_DELTA_TIME); }
    private void StartEncounterableUnlockedChecks() { m_bgChecksActive = true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void ClearPerLevelData() { }
}
public static class BraveTime
{
    public static int registrations, clears;
    public static readonly Dictionary<GameObject, float> multipliers = new Dictionary<GameObject, float>();
    [MethodImpl(MethodImplOptions.NoInlining)] public static void RegisterTimeScaleMultiplier(float value, GameObject source) { registrations++; multipliers[source] = value; }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void ClearMultiplier(GameObject source) { clears++; multipliers.Remove(source); }
}
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public float fade = 1;
    public Color FadeColor;
    public void ProcessOcclusionChange(IntVector2 point, float size, RoomHandler room, bool useFloodFill) { }
    public void SetOcclusionDirty() { }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject source) { } }
public class Minimap
{
    public static Minimap Instance = new Minimap();
    public static bool HasInstance { get { return Instance != null; } }
    public bool HeldOpen;
    public int toggles;
    public void ToggleMinimap(bool value) { toggles++; HeldOpen = value; }
}
public class EncounterTrackable : UnityEngine.Object { public JournalEntry journalData = new JournalEntry(); }
public class JournalEntry { public bool SuppressInAmmonomicon; }
public class PassiveItem { public EncounterTrackable encounterTrackable; }
public class DockItem { public PassiveItem Second; }
public partial class MinimapUIController
{
    public int m_selectedDockItemIndex = -1;
    public List<DockItem> SelectedDockItems = new List<DockItem>();
}
public class OptionsMenu : dfControl
{
    public dfControl PreOptionsMenu = new dfControl { IsVisible = false }, ModalKeyBindingDialog = new dfControl { IsVisible = false };
    public int closeRequests;
    public OptionsMenu() { IsVisible = false; }
    public void CloseAndMaybeApplyChangesWithPrompt() { closeRequests++; IsVisible = false; }
}
public partial class PauseMenuController : MonoBehaviour
{
    public dfButton ReturnToGameButton = new dfButton();
    public OptionsMenu OptionsMenu = new OptionsMenu();
    public dfPanel metaCurrencyPanel = new dfPanel();
    public dfSprite PauseBGSprite = new dfSprite();
    public List<GameObject> AdditionalMenuElementsToClear = new List<GameObject>();
    private dfPanel m_panel;
    public int reverts, materialReveals;
    public void FixtureBindPanel(dfPanel panel) { m_panel = panel; }
    public void FixtureReturnToGame() { DoReturnToGame(null, null); }
    public void FixtureShowOptions() { DoShowOptions(null, null); }
    private void HandleBGs() { reverts++; }
    public void ForceMaterialVisibility() { materialReveals++; }
    public void ShwoopClosed() { m_panel.IsVisible = m_panel.IsInteractive = m_panel.IsEnabled = false; }
}
public class InControlInputAdapter { [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { } }
public class GameCursorController : Component
{ [MethodImpl(MethodImplOptions.NoInlining)] public void DrawCursor() { } public void ToggleClip(bool value) { } }
public class ConversationBarController
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void LateUpdate() { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void HandleOptionHover() { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void HandleOptionClick() { }
}
public partial class AmmonomiconController : MonoBehaviour
{
    public static AmmonomiconController Instance = new AmmonomiconController();
    private bool m_isOpen, m_isOpening, m_isClosing, m_isPageTransitioning;
    public bool IsOpen { get { return m_isOpen; } set { m_isOpen = value; } }
    public bool IsOpening { get { return m_isOpening; } set { m_isOpening = value; } }
    public bool IsClosing { get { return m_isClosing; } set { m_isClosing = value; } }
    public bool IsTurningPage { get { return m_isPageTransitioning; } set { m_isPageTransitioning = value; } }
    public bool BookmarkHasFocus = true;
    public int opens, targetOpens, closes, bookmarkReturns;
    public EncounterTrackable target;
    private void OpenInternal(bool isDeath, bool isVictory, EncounterTrackable targetTrackable = null)
    { if (targetTrackable == null) opens++; else { targetOpens++; target = targetTrackable; } }
    private IEnumerator HandleCloseAmmonomicon(bool doDestroy)
    { closes++; m_isOpen = m_isClosing = m_isPageTransitioning = false; yield break; }
    public void ReturnFocusToBookmark() { bookmarkReturns++; BookmarkHasFocus = true; }
}
public class CharacterSelectIdleDoer : Component
{
    public bool enabled = true, IsEevee;
    public string onSelectedAnimation;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
}
public static class FoyerInfoPanelController { public static bool IsTransitioning; }
public class FoyerCharacterSelectFlag : Component
{
    public bool IsAlternateCostume, overhead;
    public int selectionsChecked;
    public bool CanBeSelected() { selectionsChecked++; return true; }
    public void CreateOverheadElement() { overhead = true; }
    public void ToggleOverheadElementVisibility(bool value) { overhead = value; }
}
public partial class Foyer : MonoBehaviour
{
    public static bool DoMainMenu, IsCurrentlyPlayingCharacterSelect;
    public FoyerCharacterSelectFlag CurrentSelectedCharacterFlag;
    public List<FoyerCharacterSelectFlag> flags = new List<FoyerCharacterSelectFlag> { new FoyerCharacterSelectFlag(), new FoyerCharacterSelectFlag() };
    public int selected;
    public IEnumerator FixtureSelect() { return HandleCharacterSelect(); }
    private List<FoyerCharacterSelectFlag> SetUpCharacterCallbacks() { return flags; }
    private IEnumerator HandleAmmonomiconLabel() { yield break; }
    private IEnumerator OnSelectedCharacter(float delay, FoyerCharacterSelectFlag flag) { selected++; yield break; }
}
public class GameUIAmmoController
{
    public bool IsFlipping, SuppressNextGunFlip;
    public dfSprite GunBoxSprite = new dfSprite();
    public dfLabel GunAmmoCountLabel = new dfLabel();
}
public enum Tribool { Unready, Ready }
public partial class GameUIRoot : MonoBehaviour
{
    public static GameUIRoot Instance = new GameUIRoot();
    private bool m_metalGearGunSelectActive;
    private PauseMenuController m_pmc;
    private float m_deltaTime = 1f;
    public bool GunventoryFolded = true, itemPanels = true, KeepMetasIsVisible;
    public bool menuVisible { get { return PauseMenuPanel.IsVisible; } }
    public int folds, unfolds, names;
    public dfPanel PauseMenuPanel = new dfPanel { IsVisible = false, IsInteractive = false };
    public dfPanel AreYouSurePanel = new dfPanel { IsVisible = false };
    public GameUIAmmoController[] ammoControllers = { new GameUIAmmoController(), new GameUIAmmoController() };
    private List<dfSprite> additionalGunBoxes = new List<dfSprite> { new dfSprite(), new dfSprite(), new dfSprite() };
    private List<dfSprite> additionalGunBoxesSecondary = new List<dfSprite> { new dfSprite(), new dfSprite(), new dfSprite() };
    public bool MetalGearActive { get { return m_metalGearGunSelectActive; } }
    public float GameUIScalar { [MethodImpl(MethodImplOptions.NoInlining)] get { return GameManager.Instance.IsPaused ? 0 : 1; } }
    public IEnumerator FixtureWheel(PlayerController player) { return HandleMetalGearGunSelect(player, -1); }
    private IEnumerator HandlePauseInventoryFolding(PlayerController player, bool doGuns, bool doItems, float duration, int numToL, bool forceUseExistingList = false)
    { if (forceUseExistingList) folds++; else unfolds++; yield break; }
    public IEnumerator HandlePlayerConversationResponse() { yield return null; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void ShowPauseMenu()
    { PauseMenuPanel.IsVisible = true; PauseMenuPanel.IsInteractive = true; PauseMenuPanel.IsEnabled = true; HideCoreUI("gm_pause"); dfGUIManager.PushModal(PauseMenuPanel); }
    public void ToggleItemPanels(bool targetVisible) { itemPanels = targetVisible; }
    public void ClearGunName(bool primary) { }
    public void TemporarilyShowGunName(bool primary) { names++; }
    public void HideCoreUI(string source) { }
    public void ShowCoreUI(string source) { }
    public void ToggleLowerPanels(bool targetVisible, bool permanent, string source) { }
    public void ToggleAllDefaultLabels(bool value, string source) { }
    private void SetFadeMaterials(dfSprite sprite, bool aligned) { }
    private void SetFadeFractions(dfSprite sprite, float left, float right, float top, bool aligned) { }
    private void AssignClippedSpriteFadeFractions(tk2dClippedSprite sprite, float top, float left, float right, bool aligned) { }
}
