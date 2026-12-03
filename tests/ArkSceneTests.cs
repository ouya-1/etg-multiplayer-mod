using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static int Scene;
        internal static readonly List<GameObject> Objects = new List<GameObject>();
        public static bool operator ==(Object left, Object right)
        {
            if (ReferenceEquals(left, null)) return ReferenceEquals(right, null) || right.Destroyed;
            if (ReferenceEquals(right, null)) return left.Destroyed;
            return ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
        public int GetInstanceID() { return GetHashCode(); }
        public static T[] FindObjectsOfType<T>() where T : Component
        {
            return Objects.Where(root => !root.Destroyed && root.SceneId == Scene && root.activeInHierarchy)
                .SelectMany(root => root.Components).OfType<T>().Where(item => !item.Destroyed).ToArray();
        }
        public static T FindObjectOfType<T>() where T : Component { return FindObjectsOfType<T>().FirstOrDefault(); }
        public static void Destroy(Object target)
        {
            if (target == null) return;
            target.Destroyed = true;
            GameObject root = target as GameObject;
            if (ReferenceEquals(root, null)) return;
            foreach (Transform child in root.transform.Children.ToArray()) Destroy(child.gameObject);
            foreach (Component component in root.Components) component.Destroyed = true;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public bool enabled = true;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public Renderer renderer { get { return GetComponent<Renderer>(); } }
        public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        { return gameObject.GetComponentsInChildren<T>(includeInactive); }
    }
    public class Behaviour : Component { }
    public class MonoBehaviour : Behaviour
    {
        public int Stops;
        public void StopAllCoroutines() { Stops++; }
    }
    public class GameObject : Object
    {
        public string name;
        public bool activeSelf = true;
        public int SceneId;
        internal readonly List<Component> Components = new List<Component>();
        public Transform transform;
        public GameObject(string value)
        {
            name = value; SceneId = Scene;
            transform = AddComponent<Transform>(); Objects.Add(this);
        }
        public bool activeInHierarchy { get { return activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T { gameObject = this }; Components.Add(component); return component; }
        public T GetComponent<T>() where T : class { return Components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            List<T> result = new List<T>();
            if (Destroyed || !includeInactive && !activeInHierarchy) return result.ToArray();
            result.AddRange(Components.OfType<T>().Where(component => !component.Destroyed));
            foreach (Transform child in transform.Children) result.AddRange(child.gameObject.GetComponentsInChildren<T>(includeInactive));
            return result.ToArray();
        }
        public void SetActive(bool value) { activeSelf = value; }
    }
    public class Transform : Component
    {
        private Transform owner;
        public readonly List<Transform> Children = new List<Transform>();
        public Vector3 position;
        public Transform parent
        {
            get { return owner; }
            set { if (owner != null) owner.Children.Remove(this); owner = value; if (owner != null) owner.Children.Add(this); }
        }
        public Transform root { get { return parent == null ? this : parent.root; } }
        public int GetSiblingIndex() { return parent == null ? 0 : parent.Children.IndexOf(this); }
        public Transform GetChild(int index) { return Children[index]; }
        public Transform Find(string path)
        {
            string[] parts = path.Split('/'); Transform current = this;
            foreach (string part in parts)
            {
                current = current.Children.FirstOrDefault(child => !child.Destroyed && child.name == part);
                if (current == null) return null;
            }
            return current;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public class RectOffset
    {
        public int top, bottom;
        public RectOffset(int left, int right, int upper, int lower) { top = upper; bottom = lower; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
    }
    public class Renderer : Component { }
    public class MeshRenderer : Renderer { }
    public class MeshFilter : Component { }
    public class ParticleSystem : Component { }
    public class Texture : Object { }
    public enum RenderTextureFormat { Default }
    public class RenderTexture : Texture
    {
        public bool Released;
        public int Width, Height;
        public static RenderTexture GetTemporary(int width, int height, int depth, RenderTextureFormat format)
        { return new RenderTexture { Width = width, Height = height }; }
        public static void ReleaseTemporary(RenderTexture target) { target.Released = true; }
    }
    public class Shader : Object
    {
        private static readonly Dictionary<string, float> Values = new Dictionary<string, float>();
        public static readonly Dictionary<string, Texture> Textures = new Dictionary<string, Texture>();
        public static float GetGlobalFloat(string name) { float value; Values.TryGetValue(name, out value); return value; }
        public static void SetGlobalFloat(string name, float value) { Values[name] = value; }
        public static void SetGlobalTexture(string name, Texture texture) { Textures[name] = texture; }
    }
    public class Material : Object
    {
        public readonly Dictionary<string, Texture> Textures = new Dictionary<string, Texture>();
        public Material(Shader shader) { }
        public void SetTexture(string name, Texture texture) { Textures[name] = texture; }
    }
    public class Camera : Component { public bool isTransitioning; public RenderTexture targetTexture; }
    public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        { return type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}
namespace Dungeonator
{
    public class CellData { public bool fallingPrevented; }
    public class DungeonData { public CellData this[IntVector2 point] { get { throw new NotSupportedException("Floor break is outside Ark tests."); } } }
    public class Dungeon : MonoBehaviour { public bool IsEndTimes; public DungeonData data = new DungeonData(); }
}
public struct IntVector2 { public int x, y; public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
namespace Kvant { public class Tunnel : Component { } }

public class tk2dSpriteCollectionData : UnityEngine.Object { }
public class tk2dSpriteAnimationClip
{
    public string name;
    public object[] frames = new object[8];
}
public class tk2dBaseSprite : Behaviour
{
    public float HeightOffGround;
    public void UpdateZDepth() { }
}
public class tk2dSpriteAnimator : Behaviour
{
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip { name = "idle" };
    public int CurrentFrame;
    public tk2dSpriteAnimationClip GetClipByName(string value) { return new tk2dSpriteAnimationClip { name = value }; }
    public void Play(tk2dSpriteAnimationClip clip) { CurrentClip = clip; }
    public void SetFrame(int frame, bool trigger) { CurrentFrame = frame; }
}
public class SpeculativeRigidbody : Component
{
    public Action OnTriggerCollision;
    public int Reinitializations;
    public void Reinitialize() { Reinitializations++; }
}
public enum PlayerInputState { AllInput, NoInput }
public class HealthHaver { public bool IsAlive = true; }
public class Gun : Component { }
public class PlayerHandController : Component { }
public class PlayerController : MonoBehaviour
{
    public void WarpToPoint(Vector2 position, bool first, bool second) { transform.position = new Vector3(position.x, position.y, 0f); specRigidbody.Reinitialize(); }
    public void DoSpinfallSpawn(float duration) { }
    private bool visible = true;
    public readonly HashSet<string> Input = new HashSet<string>();
    public readonly HashSet<string> GunHide = new HashSet<string>();
    public readonly HashSet<string> HandHide = new HashSet<string>();
    public Gun CurrentGun, CurrentSecondaryGun;
    public PlayerHandController primaryHand, secondaryHand;
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsFalling;
    public bool LastFollowerVisibilityState = true;
    public List<IPlayerOrbital> orbitals = new List<IPlayerOrbital>();
    public List<PlayerOrbitalFollower> trailOrbitals = new List<PlayerOrbitalFollower>();
    public List<AIActor> companions = new List<AIActor>();
    public tk2dSpriteAnimator spriteAnimator { get { return GetComponent<tk2dSpriteAnimator>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public PlayerInputState CurrentInputState { get { return Input.Count == 0 ? PlayerInputState.AllInput : PlayerInputState.NoInput; } }
    public bool IsVisible
    {
        get { return visible; }
        set { visible = value; renderer.enabled = value; DrawGuns(); DrawHands(); }
    }
    public void SetInputOverride(string key) { Input.Add(key); }
    public void ClearInputOverride(string key) { Input.Remove(key); }
    public void ToggleGunRenderers(bool value, string reason)
    { if (value) GunHide.Remove(reason); else GunHide.Add(reason); DrawGuns(); }
    public void ToggleHandRenderers(bool value, string reason)
    { if (value) HandHide.Remove(reason); else HandHide.Add(reason); DrawHands(); }
    private void DrawGuns()
    {
        if (CurrentGun != null) CurrentGun.renderer.enabled = visible && GunHide.Count == 0;
        if (CurrentSecondaryGun != null) CurrentSecondaryGun.renderer.enabled = visible && GunHide.Count == 0;
    }
    private void DrawHands()
    {
        if (primaryHand != null) primaryHand.renderer.enabled = visible && HandHide.Count == 0;
        if (secondaryHand != null) secondaryHand.renderer.enabled = visible && HandHide.Count == 0;
    }
    public void ToggleFollowerRenderers(bool value)
    {
        LastFollowerVisibilityState = value;
        foreach (IPlayerOrbital orbital in orbitals) orbital.ToggleRenderer(value);
        foreach (PlayerOrbitalFollower orbital in trailOrbitals) orbital.renderer.enabled = value;
        foreach (AIActor companion in companions)
        {
            foreach (Renderer renderer in companion.GetComponentsInChildren<Renderer>(true)) renderer.enabled = value;
            foreach (Behaviour behaviour in companion.GetComponentsInChildren<Behaviour>(true))
                if (behaviour is tk2dBaseSprite || behaviour is tk2dSpriteAnimator) behaviour.enabled = value;
        }
    }
}
public class CameraController : Component
{
    public bool ManualControl, LockToRoom;
    public Vector3 OverridePosition;
    public float OverrideZoomScale = 1f, CurrentZoomScale = 1f;
    public Camera controllerCamera;
    public void SetManualControl(bool value, bool recovery) { ManualControl = value; }
}
public class SENaturalBloomAndDirtyLens : Component { public float bloomIntensity; }
public class Pixelator : Component
{
    public static Pixelator Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public float fade, saturation = 1f;
    public int CurrentMacroResolutionX = 1280, CurrentMacroResolutionY = 720;
    public float m_gammaAdjustment;
    public Color FadeColor;
    public bool DoRenderGBuffer = true, DoFinalNonFadedLayer, DoOcclusionLayer = true, DoMinimap = true;
    public Material FadeMaterial = new Material(new Shader()), AdditionalCoreStackRenderPass;
    public Camera AdditionalPreBGCamera, AdditionalBGCamera;
    public void DeregisterAdditionalRenderPass(Material material) { }
}
public class GameManager
{
    public GameObject gameObject = new GameObject("manager");
    public void FlushMusicAudio() { }
    public void ForceUnpause() { IsPaused = false; }
    public enum LevelOverrideState { NONE, END_TIMES, CHARACTER_PAST }
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static GameOptions Options = new GameOptions();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel, PreventPausing;
    public LevelOverrideState CurrentLevelOverrideState;
    public GameType CurrentGameType;
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public PlayerController[] AllPlayers;
    public CameraController MainCameraController;
    public Dungeonator.Dungeon Dungeon;
    public bool IsPaused;
    public int PauseCalls;
    public void PauseRaw(bool prevent) { IsPaused = true; PreventPausing = prevent; PauseCalls++; }
}
public class GameOptions
{
    public enum GenericHighMedLowOption { LOW, MEDIUM, HIGH, VERY_LOW }
    public GenericHighMedLowOption ShaderQuality = GenericHighMedLowOption.HIGH;
}
public class Minimap
{
    public static Minimap Instance;
    public bool TemporarilyPreventMinimap, Fullscreen;
    public void ToggleMinimap(bool fullscreen) { Fullscreen = fullscreen; }
}
public class EndTimesNebulaController : MonoBehaviour
{
    public bool m_isActive;
    public RenderTexture m_partiallyActiveRenderTarget;
    public Material m_portalMaterial = new Material(new Shader());
    public bool Active { get { return m_isActive; } }
    public RenderTexture PartialTarget { get { return m_partiallyActiveRenderTarget; } }
    public Material PortalMaterial { get { return m_portalMaterial; } }
    public bool CloudsDestroyed;
    public Camera NebulaCamera;
    public int PartialCalls;
    public void BecomeActive()
    {
        m_isActive = true; NebulaCamera.enabled = true;
        if (m_partiallyActiveRenderTarget != null) RenderTexture.ReleaseTemporary(m_partiallyActiveRenderTarget);
        m_partiallyActiveRenderTarget = null;
        Pixelator.Instance.AdditionalBGCamera = NebulaCamera;
    }
    public void BecomePartiallyActive()
    {
        PartialCalls++;
        m_partiallyActiveRenderTarget = RenderTexture.GetTemporary(Pixelator.Instance.CurrentMacroResolutionX,
            Pixelator.Instance.CurrentMacroResolutionY, 0, RenderTextureFormat.Default);
        NebulaCamera.enabled = true;
        NebulaCamera.targetTexture = m_partiallyActiveRenderTarget;
        m_portalMaterial.SetTexture("_PortalTex", m_partiallyActiveRenderTarget);
        Shader.SetGlobalTexture("_EndTimesVortex", m_partiallyActiveRenderTarget);
        if (GameManager.Options.ShaderQuality == GameOptions.GenericHighMedLowOption.LOW
            || GameManager.Options.ShaderQuality == GameOptions.GenericHighMedLowOption.VERY_LOW)
        {
            if (CloudsDestroyed) throw new InvalidOperationException("Native repeated low-quality partial access to destroyed clouds");
            CloudsDestroyed = true;
        }
    }
    public void BecomeInactive(bool destroy)
    {
        m_isActive = false;
        if (Pixelator.Instance.AdditionalBGCamera == NebulaCamera) Pixelator.Instance.AdditionalBGCamera = null;
        if (destroy) UnityEngine.Object.Destroy(gameObject);
    }
}
public class dfControl : MonoBehaviour
{
    public dfGUIManager GetManager() { return GameUIRoot.Instance.Manager; }
    public bool IsVisible = true, IsInteractive;
    public float Width = 40f, Height = 20f, Opacity = 1f;
    public Vector3 RelativePosition;
    public int Fronts, Layouts;
    public void BringToFront() { Fronts++; }
    public void SendToBack() { }
    public void PerformLayout() { Layouts++; }
}
public class dfPanel : dfControl { }
public class dfLabel : dfControl { public string Text = ""; }
public class dfScrollPanel : dfPanel
{
    public Vector2 ScrollPosition;
    public RectOffset ScrollPadding = new RectOffset(0, 0, 0, 0);
}
public class dfGUIManager : MonoBehaviour
{
    public Camera RenderCamera;
    public dfControl AddPrefab(GameObject prefab)
    {
        GameObject clone = new GameObject(prefab.name + "(Clone)"); clone.transform.parent = transform;
        dfPanel panel = clone.AddComponent<dfPanel>();
        foreach (dfLabel label in prefab.GetComponentsInChildren<dfLabel>(true))
        {
            GameObject child = new GameObject(label.name); child.transform.parent = clone.transform;
            child.AddComponent<dfLabel>().Text = label.Text;
        }
        return panel;
    }
}
public static class BraveResources
{
    public static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();
    public static UnityEngine.Object Load(string path) { return Prefabs[path]; }
}
public static class TimeTubeCreditsController { public static bool IsTimeTubing; }
public class GameUIRoot
{
    public static GameUIRoot Instance;
    public dfGUIManager Manager;
    public readonly List<dfLabel> gunNameLabels = new List<dfLabel> { new dfLabel() };
    public readonly HashSet<string> Hidden = new HashSet<string>();
    public bool LowerPanels = true;
    public void ToggleLowerPanels(bool value, bool permanent, string reason) { LowerPanels = value; }
    public void HideCoreUI(string reason) { Hidden.Add(reason); }
    public void ShowCoreUI(string reason) { Hidden.Remove(reason); }
    public void ToggleUICamera(bool value) { Manager.RenderCamera.enabled = value; }
}
public class ArkController : MonoBehaviour
{
    public tk2dSpriteAnimator LidAnimator, ChestAnimator, PoofAnimator;
    public tk2dBaseSprite LightSpriteBeam, HellCrackSprite;
    public List<Transform> ParallaxTransforms = new List<Transform>();
    public GameObject GunPrefab, HeldGunPrefab;
    public Transform m_heldPastGun;
    public void SetHeld(Transform value) { m_heldPastGun = value; }
}
public class PilotPastController : MonoBehaviour
{
    public GameObject FriendTalker, HegemonyShip, TheRock, Quad;
    public GameObject[] AdditionalHegemonyShips, FloatingCrap;
    public PlayerController m_pilot, m_coop;
}
public class PastLabMarineController : MonoBehaviour { }
public class TitleDioramaController : MonoBehaviour { }
public class TunnelThatCanKillThePast : MonoBehaviour { }
public class RobotPastController : MonoBehaviour { public IDictionary m_extantRobots = new Hashtable(); }
public class DimensionFogController : Component { public float radius, targetRadius; public enum State { Idle } public State m_state; }
public class BulletPastRoomController : MonoBehaviour
{
    public enum BulletRoomCategory { ROOM_D }
    public BulletRoomCategory RoomIdentifier;
    public GameObject BulletmanEndingQuad;
    public SpeculativeRigidbody AgunimFlightCollider;
    public void TriggerAgumimFloorBreak() { throw new NotSupportedException("Floor break is outside Ark tests."); }
    public void HandleFlightCollider() { }
}
public class TalkDoerLite : MonoBehaviour { }
public class ClockhairController : MonoBehaviour { }
public class TerminatorPanelController : Component { public dfLabel leftLabel, rightLabel, bottomLabel; }
public class AIActor : Component { }
public interface IPlayerOrbital { Transform GetTransform(); void ToggleRenderer(bool value); }
public class PlayerOrbital : Component, IPlayerOrbital
{
    public Transform GetTransform() { return transform; }
    public void ToggleRenderer(bool value) { renderer.enabled = value; }
}
public class PlayerOrbitalFollower : Component { }
public static class ShaderCache { public static Shader Acquire(string name) { return new Shader(); } }
public static class SpriteOutlineManager
{
    public static int Removed;
    public static void RemoveOutlineFromSprite(tk2dBaseSprite sprite) { Removed++; }
}
public static class ResourceCache
{
    public static GameObject Pickup;
    public static UnityEngine.Object Acquire(string name) { return Pickup; }
}
public static class TextBoxManager { public static void ClearTextBoxImmediate(Transform parent) { } }

namespace EtgMultiplayer
{
    public enum RetiringVisualReason { Reset, ClipDone }
    public static class PastSceneCapture
    {
        public static PastSceneWire.MaterialState ReadMaterial(Material material) { return new PastSceneWire.MaterialState(); }
        public static void ApplyMaterial(Material target, PastSceneWire.MaterialState state, Func<string, Texture> resolve) { }
        public static PastSceneWire.Frame ReadRenderer(Renderer source, uint id, string identity)
        {
            return new PastSceneWire.Frame { Kind = PastSceneWire.Mesh, Id = id, Source = identity,
                Visible = source.enabled && source.gameObject.activeInHierarchy, Values = new float[9] };
        }
    }
    public sealed class PastSceneVisual
    {
        public static void ClearShaderCache() { }
        public static Shader FindLoadedShader(string name) { return new Shader(); }
        public bool Disposed, Visible;
        public readonly string Source;
        public PastSceneVisual(PastSceneWire.Frame frame, ParticleSystem particles, Func<string, Texture> resolve) { Source = frame.Source; }
        public bool IsAlive() { return !Disposed; }
        public void Apply(PastSceneWire.Frame frame) { Visible = frame.Visible; }
        public void Dispose() { Disposed = true; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private struct StatusLogSample { }
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, hosting;
        private bool settlementPending, settlementFinalized, nativeDeathPageOwnsSettlement;
        private int hostFloorCounter = 6, myFloor = 6;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private readonly List<byte[]> emitted = new List<byte[]>();
        private int clockPublishes, resultsFreezes;
        private bool pauseAtFreeze;
        private bool ghostPrimaryGun = true, ghostSecondaryGun = true;
        private class Peer { public int assignedSlot; public bool remotePetting; }
        private float sinceLastRx;
        private const float PeerTimeout = 8f;
        private uint sessionEpoch = 1;
        private bool bossMusicPlaying, bossMusicVictoryEnding, clientBossMusicPlaying, clientVictoryPageOpening;
        private string bossMusicTrack;
        private int bossMusicStops, guideEndingMoveNextDepth, convictEndingMoveNextDepth;
        private float bossMusicNextSendAt;
        private sealed class EndingEndpoint { public bool NativeVictoryReached; }
        private EndingEndpoint guideEndingReplay, convictEndingReplay;
        private void ClearClientPilotPastPlay() { }
        private void LogBoth(string text) { }
        private void StartCoroutine(IEnumerator routine) { }
        private IEnumerator HostEndingSettlementWatchdogCR(int floor, uint epoch) { throw new NotSupportedException("Ending timing is covered by terminal coordination tests."); }
        private bool TryAdvanceToNextQueuedPast() { return false; }
        private byte[][] hostVictoryOutcomePackets;
        private void RequestVictorySettlement(bool nativeVictoryPage) { }
        private void ReceiveHostVictoryOutcome() { throw new NotSupportedException("Victory outcome is covered by past outcome tests."); }
        private static void StampRogueBeamDamageFlag(Renderer renderer, string identity, PastSceneWire.Frame frame)
        { if (identity.IndexOf("rogue-", StringComparison.Ordinal) >= 0) throw new NotSupportedException("Pilot damage is outside Ark tests."); }
        private class CompanionProxy { public GameObject go; }
        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies = new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private bool BroadcastWorldPacket(byte[] packet) { emitted.Add((byte[])packet.Clone()); return true; }
        private void PublishPastClockhair() { clockPublishes++; }
        private void ApplyPastSceneDialogue(PastSceneWire.Frame frame) { throw new NotSupportedException(); }
        private void ApplyPastClockhair(PastSceneWire.Frame frame) { throw new NotSupportedException(); }
        private void ApplyPastSceneCamera(PastSceneWire.Frame frame) { throw new NotSupportedException(); }
        private void ApplyPastSceneTunnel(PastSceneWire.Frame frame) { throw new NotSupportedException(); }
        private void FreezeLocalRunControls()
        {
            resultsFreezes++; pauseAtFreeze = GameManager.Instance.PreventPausing;
            GameManager.Instance.PrimaryPlayer.SetInputOverride("results");
        }
        private Texture ResolvePastSceneTexture(string name) { return new Texture(); }
        private void ReleasePastSceneBody(int id, RetiringVisualReason reason)
        { throw new NotSupportedException("Boss retirement is outside this fixture"); }
        private bool SetRemoteGunVisualsVisible(Peer peer, GameObject ghost, bool visible)
        { bool changed = ghostPrimaryGun != visible || ghostSecondaryGun != visible; ghostPrimaryGun = ghostSecondaryGun = visible; return changed; }
        private static int nextScene;
        private sealed class World
        {
            public int Scene;
            public GameManager Manager;
            public Pixelator Pixelator;
            public GameUIRoot Ui;
            public Minimap Minimap;
            public GameOptions Options = new GameOptions();
        }
        private static GameObject Drawable(string name)
        {
            GameObject root = new GameObject(name);
            root.AddComponent<Renderer>(); root.AddComponent<MeshFilter>(); root.AddComponent<tk2dBaseSprite>();
            return root;
        }
        private static PlayerController Player(string name)
        {
            GameObject root = Drawable(name);
            PlayerController player = root.AddComponent<PlayerController>();
            root.AddComponent<tk2dSpriteAnimator>(); root.AddComponent<SpeculativeRigidbody>();
            player.CurrentGun = Drawable(name + "Gun").AddComponent<Gun>();
            player.CurrentSecondaryGun = Drawable(name + "SecondGun").AddComponent<Gun>();
            player.primaryHand = Drawable(name + "Hand").AddComponent<PlayerHandController>();
            player.secondaryHand = Drawable(name + "OtherHand").AddComponent<PlayerHandController>();
            return player;
        }
        private static World NewWorld()
        {
            UnityEngine.Object.Scene = ++nextScene;
            World world = new World { Scene = nextScene, Manager = new GameManager(), Ui = new GameUIRoot(), Minimap = new Minimap() };
            world.Manager.Dungeon = new GameObject("Dungeon").AddComponent<Dungeonator.Dungeon>();
            world.Manager.PrimaryPlayer = Player("Player");
            world.Manager.AllPlayers = new[] { world.Manager.PrimaryPlayer };
            world.Manager.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
            world.Manager.MainCameraController = new GameObject("Camera").AddComponent<CameraController>();
            world.Manager.MainCameraController.controllerCamera = new GameObject("ControllerCamera").AddComponent<Camera>();
            world.Pixelator = new GameObject("Pixelator").AddComponent<Pixelator>();
            world.Pixelator.gameObject.AddComponent<SENaturalBloomAndDirtyLens>();
            world.Ui.Manager = new GameObject("UIManager").AddComponent<dfGUIManager>();
            world.Ui.Manager.RenderCamera = new GameObject("UICamera").AddComponent<Camera>();
            ResourceCache.Pickup = new GameObject("ItemPickup"); ResourceCache.Pickup.SetActive(false);
            Use(world, 0f);
            return world;
        }
        private static void Use(World world, float time)
        {
            UnityEngine.Object.Scene = world.Scene; GameManager.Instance = world.Manager;
            Pixelator.Instance = world.Pixelator; GameUIRoot.Instance = world.Ui; Time.unscaledTime = time;
            Minimap.Instance = world.Minimap;
            GameManager.Options = world.Options;
        }
        private static ArkController Ark()
        {
            GameObject root = Drawable("Ark");
            ArkController ark = root.AddComponent<ArkController>();
            ark.ChestAnimator = root.AddComponent<tk2dSpriteAnimator>();
            ark.LidAnimator = Drawable("Lid").AddComponent<tk2dSpriteAnimator>();
            ark.PoofAnimator = Drawable("Poof").AddComponent<tk2dSpriteAnimator>();
            ark.PoofAnimator.renderer.enabled = false;
            ark.LightSpriteBeam = Drawable("Light").GetComponent<tk2dBaseSprite>();
            ark.LightSpriteBeam.renderer.enabled = false;
            GameObject quad = Drawable("Quad"); quad.transform.parent = root.transform;
            ark.ParallaxTransforms.Add(quad.transform);
            ark.GunPrefab = new GameObject("PastGun"); ark.GunPrefab.SetActive(false);
            ark.HeldGunPrefab = new GameObject("HeldPastGun"); ark.HeldGunPrefab.SetActive(false);
            return ark;
        }
        private static EtgMultiplayerPlugin Plugin(bool client)
        { Instance = new EtgMultiplayerPlugin { IsClient = client, hosting = !client }; return Instance; }
        private void Receive(PastSceneWire.Frame frame)
        {
            foreach (byte[] packet in PastSceneWire.Encode(frame, ProtocolRevision))
            {
                PastSceneTests.Check(PastSceneWire.ValidPacket(packet, ProtocolRevision), "fixture receive valid wire");
                HandlePastScene(packet);
            }
        }
        private static void Transfer(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client)
        {
            foreach (byte[] packet in host.emitted)
            {
                PastSceneTests.Check(PastSceneWire.ValidPacket(packet, ProtocolRevision), "product send valid wire");
                client.HandlePastScene(packet);
            }
            host.emitted.Clear();
        }

        public static void RunArkCases()
        {
            PastSceneTests.Case("uninteracted", Uninteracted);
            PastSceneTests.Case("discovery", ClientDiscovery);
            PastSceneTests.Case("visual lifecycle", VisualLifecycle);
            PastSceneTests.Case("view sampling", ViewSampling);
            PastSceneTests.Case("visibility cleanup", VisibilityCleanup);
            PastSceneTests.Case("Warp loading discard", WarpLoadingDiscard);
            PastSceneTests.Case("non Ark", NonArk);
            PastSceneTests.Case("scene activation", SceneActivation);
            PastSceneTests.Case("followers", Followers);
            PastSceneTests.Case("completion panels", CompletePanels);
            PastSceneTests.Case("world event", WorldEvents);
            PastSceneTests.Case("settlement", Settlement);
            PastSceneTests.Case("portal restoration", PortalRestoration);
        }

        private static void Uninteracted()
        {
            foreach (bool client in new[] { false, true })
            {
                World world = NewWorld(); ArkController ark = Ark(); EtgMultiplayerPlugin plugin = Plugin(client);
                world.Manager.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
                plugin.TickPastScene();
                PastSceneTests.Check(!plugin.pastSceneActive && ark.renderer.enabled
                    && world.Manager.PrimaryPlayer.CurrentInputState == PlayerInputState.AllInput
                    && !world.Manager.MainCameraController.ManualControl, "ordinary Forge stays interactive " + client);
                world.Manager.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
                Use(world, 1f); plugin.TickPastScene();
                PastSceneTests.Check(!plugin.pastSceneActive && plugin.pastSceneArk == null
                    && plugin.hostPastSceneSources.Count == 0 && plugin.localPastSceneSources.Count == 0,
                    "uninteracted END_TIMES stays inactive " + client);
                PastSceneTests.Check(!world.Manager.PreventPausing && plugin.emitted.Count == 0, "uninteracted no pause or network " + client);
            }
        }

        private static void ClientDiscovery()
        {
            World world = NewWorld(); ArkController ark = Ark(); EtgMultiplayerPlugin client = Plugin(true);
            client.TickPastScene();
            Use(world, 0.1f); client.Receive(PastSceneTests.View(1));
            PastSceneTests.Check(client.pastSceneActive && client.pastSceneDiscoverAt == 0f, "receive schedules immediate discovery");
            client.TickPastScene();
            PastSceneTests.Check(client.pastSceneArk == ark && client.localPastSceneSources.Count >= 5,
                "client discovers Ark without Interact");
            PastSceneTests.Check(!ark.renderer.enabled && !ark.LidAnimator.renderer.enabled
                && !ark.ParallaxTransforms[0].GetComponent<Renderer>().enabled, "client hides root lid and Quad originals");
            PastSceneTests.Check(ark.Stops == 1, "client stops local director once");
            int count = client.localArkSceneRenderers.Count;
            Use(world, 1f); client.TickPastScene();
            PastSceneTests.Check(client.localArkSceneRenderers.Count == count && ark.Stops == 1, "repeated discovery remains idempotent");
            client.ClearPastScene();
            PastSceneTests.Check(ark.renderer.enabled && ark.LidAnimator.renderer.enabled
                && ark.ParallaxTransforms[0].GetComponent<Renderer>().enabled && !ark.PoofAnimator.renderer.enabled
                && !ark.LightSpriteBeam.renderer.enabled, "cleanup restores original enabled and disabled renderers");
            PastSceneTests.Check(client.pastSceneArk == null && !client.pastSceneActive && client.localPastSceneSources.Count == 0,
                "cleanup clears discovery ownership");
            Use(world, 2f); client.TickPastScene();
            PastSceneTests.Check(!client.pastSceneActive && ark.renderer.enabled, "cleanup does not reactivate idle Ark");
            PastSceneWire.Frame wrongFloor = PastSceneTests.View(31); wrongFloor.Floor = 7;
            client.Receive(wrongFloor);
            PastSceneTests.Check(!client.pastSceneActive, "wrong floor cannot activate Ark");
        }

        private static void VisualLifecycle()
        {
            World hostWorld = NewWorld(); ArkController ark = Ark(); EtgMultiplayerPlugin host = Plugin(false);
            host.BeginArkScene(ark);
            PastSceneTests.Check(host.pastSceneActive && host.pastSceneArk == ark
                && host.hostPastSceneSources.ContainsKey(ark.renderer) && host.hostPastSceneSources.ContainsKey(ark.LidAnimator.renderer),
                "Begin registers root and external lid");
            int initial = host.hostPastSceneSources.Count;
            host.BeginArkScene(ark);
            PastSceneTests.Check(host.hostPastSceneSources.Count == initial, "Begin duplicate registration has stable sources");
            GameObject floating = new GameObject(ark.GunPrefab.name + "(Clone)");
            GameObject gunBody = Drawable("GunThatCanKillThePast"); gunBody.transform.parent = floating.transform;
            gunBody.AddComponent<tk2dSpriteAnimator>();
            GameObject burst = Drawable("GTCKTP_Burst"); burst.transform.parent = floating.transform; burst.SetActive(false);
            GameObject other = Drawable("UnrelatedGun(Clone)"); other.AddComponent<tk2dSpriteAnimator>();
            for (int frame = 0; frame < 5; frame++) { Use(hostWorld, frame * 0.06f); host.TickPastScene(); }
            PastSceneTests.Check(host.hostPastSceneSources.ContainsKey(gunBody.GetComponent<Renderer>())
                && host.hostPastSceneSources.ContainsKey(burst.GetComponent<Renderer>()), "floating gun and inactive burst discovered");
            PastSceneTests.Check(!host.hostPastSceneSources.ContainsKey(other.GetComponent<Renderer>()), "unrelated animator excluded");
            World clientWorld = NewWorld(); Ark(); EtgMultiplayerPlugin client = Plugin(true);
            Use(hostWorld, 0.24f); host.SendPastSceneStates();
            Use(clientWorld, 0.24f); Transfer(host, client); client.TickPastScene();
            PastSceneTests.Check(client.pastSceneViews.Values.Any(view => view.Source.Contains("/gun/")), "floating gun builds remote view");
            Use(hostWorld, 0.241f);
            GameObject held = Drawable("HeldPastGun(Clone)"); held.transform.parent = hostWorld.Manager.PrimaryPlayer.transform;
            ark.SetHeld(held.transform); burst.SetActive(true);
            host.TickPastScene();
            PastSceneTests.Check(!host.hostPastSceneSources.ContainsKey(held.GetComponent<Renderer>()), "sampling gate does not claim immediate discovery");
            Use(hostWorld, 0.51f); host.TickPastScene(); host.SendPastSceneStates();
            PastSceneTests.Check(host.hostPastSceneSources.ContainsKey(held.GetComponent<Renderer>()), "held gun discovered outside Ark root");
            Use(clientWorld, 0.51f); Transfer(host, client);
            PastSceneTests.Check(client.pastSceneViews.Values.Any(view => view.Source.Contains("/held-gun/")), "held gun builds remote view");
            PastSceneTests.Check(client.pastSceneViews.Values.Any(view => view.Source.Contains("GTCKTP_Burst") && view.Visible), "burst activation updates existing view");
            List<PastSceneVisual> gunViews = client.pastSceneViews.Values.Where(view => view.Source.Contains("/gun/") || view.Source.Contains("/held-gun/")).ToList();
            Use(hostWorld, 0.57f); UnityEngine.Object.Destroy(floating); UnityEngine.Object.Destroy(held);
            host.TickPastScene(); host.SendPastSceneStates();
            PastSceneTests.Check(!host.hostPastSceneSources.Keys.Any(renderer => renderer == null), "destroyed gun renderers retire from host");
            Use(clientWorld, 0.57f); Transfer(host, client);
            PastSceneTests.Check(gunViews.Count >= 3 && gunViews.All(view => view.Disposed)
                && !client.pastSceneViews.Values.Any(view => view.Source.Contains("/held-gun/") || view.Source.Contains("/gun/")),
                "gun destruction End disposes remote views");
            Use(hostWorld, 0.6f); Instance = host;
            ClockhairController clock = Drawable("Clockhair").AddComponent<ClockhairController>();
            PastSceneClockStartPrefix(clock);
            PastSceneTests.Check(host.hostPastClockhair == clock && host.hostPastSceneSources.ContainsKey(clock.renderer), "Clockhair uses existing registration");
            List<PastSceneVisual> remaining = client.pastSceneViews.Values.ToList();
            Use(clientWorld, 0.6f); client.ClearPastScene();
            PastSceneTests.Check(remaining.All(view => view.Disposed) && client.pastSceneViews.Count == 0, "Clear disposes remaining scene views");
            Use(hostWorld, 0.6f); host.ClearPastScene();
            PastSceneTests.Check(host.hostPastSceneSources.Count == 0 && host.hostPastClockhair == null
                && host.pastSceneControls.Count == 0 && host.pastSceneLatestStates.Count == 0 && host.pastSceneSends.Count == 0,
                "Clear drains scene state and transport queues");
        }

        private static void ViewSampling()
        {
            World world = NewWorld(); ArkController ark = Ark(); EtgMultiplayerPlugin host = Plugin(false);
            PlayerController player = world.Manager.PrimaryPlayer;
            host.BeginArkScene(ark); player.SetInputOverride("native-ark");
            player.ToggleGunRenderers(false, "native-ark"); player.ToggleHandRenderers(false, "native-ark");
            host.PublishPastSceneView(world.Manager); host.SendPastSceneStates();
            EtgMultiplayerPlugin client = Plugin(true); Transfer(host, client);
            PastSceneTests.Check(client.pastSceneViewFrame != null && client.pastSceneViewFrame.Values.Length == 26
                && client.pastSceneViewFrame.Values[11] == 1f, "View sampler transmits native input and 26 values");
            PastSceneTests.Check((client.pastSceneViewFlags & (PastSceneWire.ViewFlags.Ark | PastSceneWire.ViewFlags.GunsHidden | PastSceneWire.ViewFlags.HandsHidden))
                == (PastSceneWire.ViewFlags.Ark | PastSceneWire.ViewFlags.GunsHidden | PastSceneWire.ViewFlags.HandsHidden), "View sampler reads actual gun and hand visibility");
            player.CurrentSecondaryGun.renderer.enabled = true; player.secondaryHand.renderer.enabled = true;
            host.PublishPastSceneView(world.Manager); host.SendPastSceneStates(); Transfer(host, client);
            PastSceneTests.Check((client.pastSceneViewFlags & (PastSceneWire.ViewFlags.GunsHidden | PastSceneWire.ViewFlags.HandsHidden)) == 0,
                "visible secondary gun and hand prevent all-hidden flags");
            PlayerController second = Player("NativeSecond"); world.Manager.AllPlayers = new[] { player, second };
            player.IsVisible = false;
            host.PublishPastSceneView(world.Manager); host.SendPastSceneStates(); Transfer(host, client);
            PastSceneTests.Check((client.pastSceneViewFlags & PastSceneWire.ViewFlags.HostBodyHidden) != 0
                && (client.pastSceneViewFlags & PastSceneWire.ViewFlags.AllPlayersHidden) == 0, "visible native teammate prevents all-player hide");
            second.IsVisible = false;
            host.PublishPastSceneView(world.Manager); host.SendPastSceneStates(); Transfer(host, client);
            PastSceneTests.Check((client.pastSceneViewFlags & PastSceneWire.ViewFlags.AllPlayersHidden) != 0, "native AllPlayers hidden reaches wire");
            second.IsVisible = true; second.healthHaver.IsAlive = false;
            host.PublishPastSceneView(world.Manager); host.SendPastSceneStates(); Transfer(host, client);
            PastSceneTests.Check((client.pastSceneViewFlags & PastSceneWire.ViewFlags.AllPlayersHidden) != 0, "dead native player does not keep credits bodies visible");
        }

        private static void VisibilityCleanup()
        {
            World world = NewWorld(); EtgMultiplayerPlugin client = Plugin(true);
            PlayerController player = world.Manager.PrimaryPlayer;
            PlayerController second = Player("SecondLocal"); world.Manager.AllPlayers = new[] { player, second };
            player.transform.position = new Vector3(3f, 4f, 0f);
            second.IsVisible = false; second.SetInputOverride("other"); second.ToggleGunRenderers(false, "other");
            world.Manager.MainCameraController.OverridePosition = new Vector3(7f, 8f, -10f);
            world.Pixelator.fade = 0.2f;
            PastSceneWire.Frame view = PastSceneTests.View(7);
            client.Receive(view);
            client.Receive(new PastSceneWire.Frame { Kind = PastSceneWire.Player, Id = 10, Floor = 6, Sequence = 2,
                Visible = true, Text = "idle", Values = new[] { 100f, 200f, 0f, 3f, 1f } });
            client.ApplyPastSceneView(); client.ApplyPastScenePlayer();
            PastSceneTests.Check(player.transform.position.x == 3f && player.transform.position.y == 4f
                && player.specRigidbody.Reinitializations == 0, "Ark does not warp local player to host position");
            PastSceneTests.Check(player.Input.Contains(PastSceneInput) && second.Input.Contains(PastSceneInput), "Ark locks every local player");
            PastSceneTests.Check(!player.CurrentGun.renderer.enabled && !player.CurrentSecondaryGun.renderer.enabled
                && !player.primaryHand.renderer.enabled && !player.secondaryHand.renderer.enabled, "Ark hides both local guns and hands");
            PastSceneTests.Check(player.IsVisible && !second.IsVisible, "Ark preserves each local body before credits");
            PastSceneTests.Check(world.Manager.MainCameraController.ManualControl
                && world.Manager.MainCameraController.OverridePosition.x == 23f && world.Pixelator.fade == 0.4f
                && world.Manager.PreventPausing, "Ark applies received camera fade and pause");
            Peer hostPeer = new Peer { assignedSlot = 0 };
            client.SetRemoteGunVisible(hostPeer, null, true);
            PastSceneTests.Check(!client.ghostPrimaryGun && !client.ghostSecondaryGun, "ghost host ordinary guns hidden");
            Peer teammate = new Peer { assignedSlot = 2 };
            client.SetRemoteGunVisible(teammate, null, true);
            PastSceneTests.Check(!client.ghostPrimaryGun && !client.ghostSecondaryGun, "ghost teammate ordinary guns hidden");
            view.Sequence = 3; view.Values[25] = 15f; client.Receive(view);
            PastSceneTests.Check(!client.FixtureGhostBodyVisible(hostPeer, true)
                && client.FixtureGhostBodyVisible(teammate, true), "host-only body hiding leaves other ghost visible");
            view.Sequence = 4; view.Values[25] = 31f; view.Values[12] = 0f; client.Receive(view); client.ApplyPastSceneView();
            PastSceneTests.Check(!player.IsVisible && !second.IsVisible && !client.FixtureGhostBodyVisible(hostPeer, true)
                && !client.FixtureGhostBodyVisible(teammate, true), "credits hide all local and ghost bodies");
            Instance = client; IEnumerator credits = null;
            PastSceneTests.Check(!PastSceneCreditsPrefix(ref credits) && credits != null && !credits.MoveNext(), "client cannot run native credits director");
            client.ClearPastScene();
            PastSceneTests.Check(player.IsVisible && !second.IsVisible && !player.Input.Contains(PastSceneInput)
                && !second.Input.Contains(PastSceneInput) && second.Input.Contains("other"), "cleanup restores players and removes only scene input");
            PastSceneTests.Check(!player.GunHide.Contains(PastSceneInput) && !player.HandHide.Contains(PastSceneInput)
                && !second.GunHide.Contains(PastSceneInput) && !second.HandHide.Contains(PastSceneInput)
                && second.GunHide.Contains("other") && player.CurrentGun.renderer.enabled && player.CurrentSecondaryGun.renderer.enabled,
                "cleanup releases scene gun and hand overrides");
            PastSceneTests.Check(!world.Manager.MainCameraController.ManualControl
                && world.Manager.MainCameraController.OverridePosition.x == 7f && world.Pixelator.fade == 0.2f
                && !world.Manager.PreventPausing && !world.Ui.Hidden.Contains(PastSceneInput), "cleanup restores camera pause fade and UI");
            client.SetRemoteGunVisible(hostPeer, null, true);
            PastSceneTests.Check(client.ghostPrimaryGun && client.ghostSecondaryGun && client.FixtureGhostBodyVisible(hostPeer, true)
                && client.pastSceneViewFlags == PastSceneWire.ViewFlags.None && client.localArkScenePlayers.Count == 0,
                "cleanup releases ghost visibility masks");
            client.ClearPastScene();
            PastSceneTests.Check(player.IsVisible && second.Input.Contains("other"), "second cleanup is harmless");
        }

        private static void WarpLoadingDiscard()
        {
            World world = NewWorld(); EtgMultiplayerPlugin client = Plugin(true);
            PlayerController player = world.Manager.PrimaryPlayer;
            world.Manager.IsLoadingLevel = true;
            client.Receive(new PastSceneWire.Frame { Kind = PastSceneWire.Warp, Id = 20, Sequence = 1,
                Floor = 6, Values = new[] { 5f, 6f, 0f } });
            world.Manager.IsLoadingLevel = false;
            PastSceneTests.Check(!client.pastSceneApplyingControl,
                "Warp discarded during loading does not leave the control allowance");
            Instance = client;
            PastSceneTests.Check(!CoopVictoryPagePrefix(true, true) && client.emitted.Count == 0,
                "Warp discarded during loading cannot admit a later local native result");
            client.ClearPastScene();
            PastSceneTests.Check(player.IsVisible && !player.Input.Contains(PastSceneInput),
                "discarded Warp leaves the local scene untouched");
        }

        private static void NonArk()
        {
            World world = NewWorld(); EtgMultiplayerPlugin client = Plugin(true);
            world.Manager.CurrentLevelOverrideState = GameManager.LevelOverrideState.CHARACTER_PAST;
            GameObject root = Drawable("PilotPast"); PilotPastController pilot = root.AddComponent<PilotPastController>();
            pilot.Quad = Drawable("PilotBackground");
            client.TickPastScene();
            PastSceneTests.Check(client.pastSceneActive && client.pastSceneIsPilot && client.pastSceneArk == null
                && pilot.Stops == 1 && pilot.Quad.GetComponent<Renderer>().enabled, "legacy Pilot discover and background remain");
            client.Receive(PastSceneTests.View(0));
            client.Receive(new PastSceneWire.Frame { Kind = PastSceneWire.Player, Id = 10, Floor = 6, Sequence = 2,
                Visible = false, Text = "idle", Values = new[] { 100f, 200f, 0f, 3f, 1f } });
            client.ApplyPastSceneView(); client.ApplyPastScenePlayer();
            PastSceneTests.Check(world.Manager.PrimaryPlayer.transform.position.x == 100f
                && world.Manager.PrimaryPlayer.transform.position.y == 200f && world.Manager.PrimaryPlayer.specRigidbody.Reinitializations == 1
                && world.Manager.PrimaryPlayer.spriteAnimator.CurrentFrame == 3 && !world.Manager.PrimaryPlayer.IsVisible,
                "non-Ark retains legacy player positioning animation and visibility");
            client.SetRemoteGunVisible(new Peer(), null, true);
            PastSceneTests.Check(client.ghostPrimaryGun && client.ghostSecondaryGun, "non-Ark retains normal ghost guns");
            client.SetRemoteGunVisible(new Peer(), null, false);
            PastSceneTests.Check(!client.ghostPrimaryGun && !client.ghostSecondaryGun, "non-Ark respects existing hidden ghost decision");
            client.ClearPastScene();
            PastSceneTests.Check(!client.pastSceneIsPilot && world.Manager.PrimaryPlayer.IsVisible, "non-Ark cleanup restores existing state");
        }

        private static EndTimesNebulaController Nebula()
        {
            EndTimesNebulaController nebula = new GameObject("Nebula").AddComponent<EndTimesNebulaController>();
            nebula.NebulaCamera = new GameObject("NebulaCamera").AddComponent<Camera>();
            return nebula;
        }

        private static void SceneActivation()
        {
            World world = NewWorld(); world.Manager.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
            ArkController ark = Ark(); EndTimesNebulaController nebula = Nebula(); EtgMultiplayerPlugin client = Plugin(true);
            client.TickPastScene();
            PastSceneTests.Check(!world.Manager.Dungeon.IsEndTimes && !nebula.Active && ark.renderer.enabled,
                "Forge without host event keeps native scene inactive");
            client.Receive(new PastSceneWire.Frame { Kind = PastSceneWire.Mesh, Id = 50, Sequence = 1,
                Floor = 6, Source = "ArkController/Ark", Values = new float[9] });
            Use(world, 0.1f); client.TickPastScene();
            PastSceneTests.Check(client.pastSceneArk == null && !world.Manager.Dungeon.IsEndTimes, "mesh alone does not invent Ark scene state");
            client.Receive(PastSceneTests.View(7)); client.TickPastScene();
            PastSceneTests.Check(client.pastSceneArk == ark && !ark.renderer.enabled && !ark.LidAnimator.renderer.enabled,
                "Forge client discovers and hides Ark after host flag");
            PastSceneTests.Check(world.Manager.Dungeon.IsEndTimes && nebula.Active && world.Pixelator.AdditionalBGCamera == nebula.NebulaCamera
                && world.Minimap.TemporarilyPreventMinimap, "host Ark activates Forge scene without progression");
            client.ClearPastScene();
            PastSceneTests.Check(!world.Manager.Dungeon.IsEndTimes && !nebula.Active && nebula.PartialCalls == 1
                && world.Pixelator.AdditionalBGCamera == null && !world.Minimap.TemporarilyPreventMinimap,
                "scene cleanup restores prior Forge scene and background state");
            World already = NewWorld(); already.Manager.Dungeon.IsEndTimes = true; already.Minimap.TemporarilyPreventMinimap = true;
            EndTimesNebulaController active = Nebula(); active.BecomeActive(); EtgMultiplayerPlugin second = Plugin(true);
            second.Receive(PastSceneTests.View(1)); second.ApplyPastSceneView(); second.ClearPastScene();
            PastSceneTests.Check(already.Manager.Dungeon.IsEndTimes && active.Active && active.PartialCalls == 0
                && already.Pixelator.AdditionalBGCamera == active.NebulaCamera && already.Minimap.TemporarilyPreventMinimap,
                "already active local scene is preserved at cleanup");
        }

        private static void Followers()
        {
            World world = NewWorld(); EtgMultiplayerPlugin client = Plugin(true); PlayerController player = world.Manager.PrimaryPlayer;
            AIActor companion = Drawable("Companion").AddComponent<AIActor>();
            tk2dSpriteAnimator animation = companion.gameObject.AddComponent<tk2dSpriteAnimator>(); animation.enabled = false;
            companion.sprite.enabled = true;
            GameObject hiddenPart = Drawable("AlreadyHiddenPart"); hiddenPart.transform.parent = companion.transform;
            hiddenPart.GetComponent<Renderer>().enabled = false;
            PlayerOrbital orbital = Drawable("Orbital").AddComponent<PlayerOrbital>();
            PlayerOrbitalFollower trailing = Drawable("Trailing").AddComponent<PlayerOrbitalFollower>(); trailing.renderer.enabled = false;
            player.companions.Add(companion); player.orbitals.Add(orbital); player.trailOrbitals.Add(trailing);
            PlayerController second = Player("SecondWithFollowers"); second.LastFollowerVisibilityState = false;
            world.Manager.AllPlayers = new[] { player, second };
            CompanionProxy proxy = new CompanionProxy { go = Drawable("RemoteCompanion") };
            client.companionProxies[2] = new Dictionary<uint, CompanionProxy> { { 1, proxy } };
            client.Receive(PastSceneTests.View(63)); client.ApplyPastSceneView();
            PastSceneTests.Check(!companion.renderer.enabled && !companion.sprite.enabled && !animation.enabled
                && !orbital.renderer.enabled && !trailing.renderer.enabled && !proxy.go.GetComponent<Renderer>().enabled
                && !player.LastFollowerVisibilityState, "credits hide companions orbitals and proxies");
            proxy.go.GetComponent<Renderer>().enabled = true;
            client.ApplyPastSceneView();
            PastSceneTests.Check(!proxy.go.GetComponent<Renderer>().enabled, "scene reapplies proxy hiding after ordinary presentation");
            client.ClearPastScene();
            PastSceneTests.Check(player.LastFollowerVisibilityState && !second.LastFollowerVisibilityState
                && companion.renderer.enabled && companion.sprite.enabled && !animation.enabled
                && !hiddenPart.GetComponent<Renderer>().enabled && orbital.renderer.enabled && !trailing.renderer.enabled
                && proxy.go.GetComponent<Renderer>().enabled, "followers restore captured individual states without forced visible");
            PastSceneTests.Check(client.localArkFollowerVisibility.Count == 0 && client.localArkFollowerRenderers.Count == 0
                && client.localArkFollowerBehaviours.Count == 0, "follower ownership released");
            World hostWorld = NewWorld(); ArkController ark = Ark(); EtgMultiplayerPlugin host = Plugin(false);
            host.BeginArkScene(ark); hostWorld.Manager.PrimaryPlayer.ToggleFollowerRenderers(false);
            host.PublishPastSceneView(hostWorld.Manager); host.SendPastSceneStates(); EtgMultiplayerPlugin receiver = Plugin(true);
            Transfer(host, receiver);
            PastSceneTests.Check((receiver.pastSceneViewFlags & PastSceneWire.ViewFlags.FollowersHidden) != 0,
                "native follower action has independent View flag");
            hostWorld.Manager.PrimaryPlayer.LastFollowerVisibilityState = true;
            host.PublishPastSceneView(hostWorld.Manager); host.SendPastSceneStates(); Transfer(host, receiver);
            PastSceneTests.Check((receiver.pastSceneViewFlags & PastSceneWire.ViewFlags.FollowersHidden) == 0,
                "native follower visibility can clear flag");
        }

        private static void CompletePanels()
        {
            foreach (string name in new[] { "PastGameCompletePanel", "StandardGameCompletePanel" })
            {
                World hostWorld = NewWorld(); EtgMultiplayerPlugin host = Plugin(false); host.BeginArkScene(Ark());
                GameObject prefab = new GameObject(name); prefab.AddComponent<dfPanel>();
                GameObject child = new GameObject("Label (1)"); child.transform.parent = prefab.transform;
                child.AddComponent<dfLabel>().Text = "prefab text";
                prefab.SetActive(false); BraveResources.Prefabs["Global Prefabs/" + name] = prefab;
                dfPanel panel = (dfPanel)hostWorld.Ui.Manager.AddPrefab(prefab);
                panel.Width = 503f; panel.Height = 119f; panel.RelativePosition = new Vector3(11f, 19f, 0f); panel.Opacity = 0.25f;
                dfLabel actualLabel = panel.GetComponentsInChildren<dfLabel>(true)[0];
                actualLabel.Text = "native localized completion"; actualLabel.Width = 127f; actualLabel.RelativePosition = new Vector3(12f, 37f, 0f);
                Instance = host; PastSceneCompletePanelPostfix(prefab, panel);
                host.PublishPastSceneUi(); host.SendPastSceneStates();
                World clientWorld = NewWorld(); EtgMultiplayerPlugin client = Plugin(true); Transfer(host, client);
                dfPanel received;
                bool found = client.clientPastCompletePanels.TryGetValue(name, out received);
                PastSceneTests.Check(found && received.Opacity == 0.25f && received.Width == 503f && received.Height == 119f
                    && received.RelativePosition.y == 19f, "completion panel actual fade received " + name);
                if (!found) return;
                dfLabel label = received.GetComponentsInChildren<dfLabel>(true)[0];
                PastSceneTests.Check(label.Text == actualLabel.Text && label.Width == 127f && label.RelativePosition.y == 37f,
                    "completion panel localized child state received " + name);
                Use(hostWorld, 6f); panel.Opacity = 1f; host.PublishPastSceneUi(); host.SendPastSceneStates();
                Use(clientWorld, 6f); Transfer(host, client);
                PastSceneTests.Check(client.clientPastCompletePanels.Count == 1 && received.Opacity == 1f,
                    "completion panel follows later opacity without duplicate " + name);
                Use(hostWorld, 10f); UnityEngine.Object.Destroy(panel.gameObject); host.PublishPastSceneUi(); host.SendPastSceneStates();
                Use(clientWorld, 10f); Transfer(host, client);
                PastSceneTests.Check(!received.IsVisible && !received.gameObject.activeSelf, "destroyed completion panel hidden remotely " + name);
                client.ClearPastScene();
                PastSceneTests.Check(received == null && client.clientPastCompletePanels.Count == 0, "completion panel disposed by Clear " + name);
                host.ClearPastScene();
                PastSceneTests.Check(host.hostPastCompletePanel == null && host.hostPastCompletePanelSource == null, "completion panel host ownership cleared " + name);
            }
        }

        private static void WorldEvents()
        {
            World hostWorld = NewWorld(); EtgMultiplayerPlugin host = Plugin(false); host.BeginArkScene(Ark());
            World clientWorld = NewWorld(); EndTimesNebulaController nebula = Nebula(); nebula.BecomeActive(); EtgMultiplayerPlugin client = Plugin(true);
            Use(hostWorld, 0f); Instance = host; PastSceneWorldPostfix(false);
            Use(clientWorld, 0f); Transfer(host, client);
            PastSceneTests.Check(nebula != null && !nebula.Active && client.pastSceneWorldFrame.Values[1] == 0f,
                "Lich ModifyWorld false retains nebula");
            Use(hostWorld, 0f); Instance = host; PastSceneWorldPostfix(true);
            Use(clientWorld, 0f); Transfer(host, client);
            PastSceneTests.Check(nebula.Active, "Lich retained nebula can reactivate");
            Use(hostWorld, 0f); Instance = host; ArkSceneNebulaInactivePostfix(false);
            Use(clientWorld, 0f); Transfer(host, client);
            PastSceneTests.Check(nebula != null && !nebula.Active, "explicit Ark destroy false is retained");
            Use(hostWorld, 0f); Instance = host; ArkSceneNebulaInactivePostfix(true);
            Use(clientWorld, 0f); Transfer(host, client);
            PastSceneTests.Check(nebula == null && client.pastSceneWorldFrame.Values[1] == 1f, "Ark world destroy removes nebula");
            client.Receive(PastSceneTests.View(7)); client.ApplyPastSceneView();
            PastSceneTests.Check(client.arkSceneNebula == null && clientWorld.Pixelator.AdditionalBGCamera == null,
                "View after world destroy does not recreate nebula");
            World retainedWorld = NewWorld(); EndTimesNebulaController retained = Nebula(); EtgMultiplayerPlugin retainedClient = Plugin(true);
            retainedClient.Receive(new PastSceneWire.Frame { Kind = PastSceneWire.World, Id = 7, Sequence = 1,
                Floor = 6, Values = new[] { 0f, 0f } });
            retainedClient.Receive(PastSceneTests.View(1)); retainedClient.ApplyPastSceneView();
            PastSceneTests.Check(!retained.Active, "late Ark View respects retained inactive world state");
        }

        private static void Settlement()
        {
            foreach (bool clientRole in new[] { false, true })
                foreach (bool finalized in new[] { false, true })
                foreach (bool nativeOwns in new[] { false, true })
                {
                    World world = NewWorld(); EtgMultiplayerPlugin plugin = Plugin(clientRole); ArkController ark = Ark();
                    if (clientRole) { plugin.Receive(PastSceneTests.View(7)); plugin.ApplyPastSceneView(); }
                    else plugin.BeginArkScene(ark);
                    Instance = plugin;
                    int before = plugin.emitted.Count;
                    bool ordinary = CoopVictoryPagePrefix(false, false);
                    plugin.TickPastScene();
                    PastSceneTests.Check(ordinary && plugin.pastSceneActive && plugin.resultsFreezes == 0,
                        "ordinary bestiary keeps active scene " + clientRole + finalized);
                    if (!clientRole)
                    {
                        CoopVictoryPagePrefix(true, true);
                        PastSceneTests.Check(plugin.emitted.Skip(before).Any(packet => packet[4] == PastSceneWire.MsgPastSceneControl
                            && packet[5] == PastSceneWire.Outcome), "true result already broadcast before cleanup");
                    }
                    world.Manager.PauseRaw(true);
                    plugin.settlementPending = !finalized; plugin.settlementFinalized = finalized;
                    plugin.nativeDeathPageOwnsSettlement = nativeOwns;
                    plugin.TickPastScene();
                    PastSceneTests.Check(!plugin.pastSceneActive && plugin.pastSceneViewFrame == null && plugin.pastSceneControls.Count == 0
                        && plugin.resultsFreezes == (nativeOwns ? 0 : 1)
                        && world.Manager.PrimaryPlayer.Input.Contains("results") == !nativeOwns
                        && !world.Manager.PrimaryPlayer.Input.Contains(PastSceneInput),
                        "terminal clears scene and only the custom page freezes input "
                        + clientRole + finalized + nativeOwns);
                    PastSceneTests.Check(world.Manager.IsPaused && world.Manager.PauseCalls == (nativeOwns ? 1 : 2)
                        && (!clientRole || !plugin.pauseAtFreeze),
                        "native result keeps its pause; custom page reasserts pause "
                        + clientRole + finalized + nativeOwns);
                    foreach (PastSceneWire.Frame late in new[] { PastSceneTests.View(63),
                        new PastSceneWire.Frame { Kind = PastSceneWire.Mesh, Id = 40, Sequence = 5, Floor = 6,
                            Source = "ArkController/Ark", Values = new float[9] },
                        new PastSceneWire.Frame { Kind = PastSceneWire.World, Id = 7, Sequence = 5, Floor = 6, Values = new[] { 1f, 0f } } })
                        plugin.Receive(late);
                    PastSceneTests.Check(!plugin.pastSceneActive && plugin.pastSceneViewFrame == null && plugin.pastSceneViews.Count == 0,
                        "late frame cannot reactivate settled scene " + clientRole + finalized);
                    plugin.TickPastScene();
                    PastSceneTests.Check(plugin.resultsFreezes == (nativeOwns ? 0 : 1)
                        && world.Manager.PauseCalls == (nativeOwns ? 1 : 2),
                        "settlement cleanup runs once per active scene "
                        + clientRole + finalized + nativeOwns);
                }
        }

        private static void PortalRestoration()
        {
            foreach (GameOptions.GenericHighMedLowOption quality in new[] { GameOptions.GenericHighMedLowOption.LOW,
                GameOptions.GenericHighMedLowOption.VERY_LOW, GameOptions.GenericHighMedLowOption.MEDIUM, GameOptions.GenericHighMedLowOption.HIGH })
            {
                World world = NewWorld(); world.Options.ShaderQuality = quality;
                EndTimesNebulaController nebula = Nebula(); nebula.BecomePartiallyActive();
                RenderTexture original = nebula.PartialTarget;
                EtgMultiplayerPlugin client = Plugin(true); client.Receive(PastSceneTests.View(7)); client.ApplyPastSceneView();
                PastSceneTests.Check(original.Released && nebula.PartialTarget == null, "native activation releases partial target " + quality);
                client.ClearPastScene();
                RenderTexture restored = nebula.PartialTarget;
                PastSceneTests.Check(restored != null && restored != original && !restored.Released
                    && restored.Width == world.Pixelator.CurrentMacroResolutionX && restored.Height == world.Pixelator.CurrentMacroResolutionY
                    && nebula.NebulaCamera.targetTexture == restored && nebula.PortalMaterial.Textures["_PortalTex"] == restored
                    && Shader.Textures["_EndTimesVortex"] == restored, "portal restore registers live target with native owner " + quality);
                if (restored == null) continue;
                bool low = quality == GameOptions.GenericHighMedLowOption.LOW || quality == GameOptions.GenericHighMedLowOption.VERY_LOW;
                PastSceneTests.Check(low ? nebula.PartialCalls == 1 && nebula.CloudsDestroyed && nebula.NebulaCamera.enabled
                    : nebula.PartialCalls == 2 && nebula.NebulaCamera.enabled, "portal recovery follows actual quality path " + quality);
                client.ClearPastScene();
                PastSceneTests.Check(nebula.PartialTarget == restored && !restored.Released, "repeat clear does not replace portal target " + quality);
                nebula.BecomeActive();
                PastSceneTests.Check(restored != null && restored.Released && nebula.PartialTarget == null,
                    "native later activation owns release of restored target " + quality);
            }
            World retainedWorld = NewWorld(); retainedWorld.Options.ShaderQuality = GameOptions.GenericHighMedLowOption.LOW;
            EndTimesNebulaController retained = Nebula(); retained.BecomePartiallyActive(); RenderTexture retainedTarget = retained.PartialTarget;
            EtgMultiplayerPlugin second = Plugin(true);
            second.Receive(new PastSceneWire.Frame { Kind = PastSceneWire.World, Id = 7, Sequence = 1,
                Floor = 6, Values = new[] { 0f, 0f } });
            second.Receive(PastSceneTests.View(7)); second.ApplyPastSceneView(); second.ClearPastScene();
            PastSceneTests.Check(retained.PartialTarget == retainedTarget && !retainedTarget.Released && retained.PartialCalls == 1,
                "inactive World before View preserves existing partial target");
        }
    }
}

public static class ArkSceneTests
{
    public static int Main()
    {
        PastSceneTests.Case("codec", PastSceneTests.RunCodec);
        EtgMultiplayer.EtgMultiplayerPlugin.RunArkCases();
        Console.WriteLine("ARK_SCENE checks=" + PastSceneTests.Checks + " failures=" + PastSceneTests.Failures + " native=false");
        return PastSceneTests.Failures == 0 ? 0 : 1;
    }
}
