using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using Dungeonator;
using HarmonyLib;
using EtgMultiplayer;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static T FindObjectOfType<T>() where T : class { return null; }
        public static T[] FindObjectsOfType<T>() where T : class { return new T[0]; }
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
        private Renderer componentRenderer;
        public Renderer renderer
        {
            get { if (componentRenderer == null) componentRenderer = new Renderer(); return componentRenderer; }
        }
        public T GetComponent<T>() where T : class
        {
            if (typeof(T) == typeof(SENaturalBloomAndDirtyLens)) return (T)(object)new SENaturalBloomAndDirtyLens();
            return null;
        }
    }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour { public void StopAllCoroutines() { } }
    public class GameObject : Object
    {
        public string name = "";
        public bool activeInHierarchy = true;
        public Transform transform = new Transform();
    }
    public class Transform
    {
        public Vector3 position;
        public Transform root { get { return this; } }
    }
    public class Renderer : Component { public bool enabled = true; }
    public class ParticleSystem : Component { }
    public class Material : Object
    {
        public Material(Shader shader) { }
    }
    public class Shader : Object
    {
        private static float globalTubiness;
        public static float GetGlobalFloat(string name) { return globalTubiness; }
        public static void SetGlobalFloat(string name, float value) { globalTubiness = value; }
    }
    public class Texture : Object { }
    public class Camera : Component { public bool isTransitioning; public bool enabled = true; }
    public static class ShaderCache
    {
        public static Shader Acquire(string name) { return new Shader(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float px, float py) { x = px; y = py; }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float s) { return new Vector2(a.x * s, a.y * s); }
        public static float Distance(Vector2 a, Vector2 b) { float dx = a.x - b.x, dy = a.y - b.y; return (float)Math.Sqrt(dx * dx + dy * dy); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float px, float py, float pz) { x = px; y = py; z = pz; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float pr, float pg, float pb, float pa) { r = pr; g = pg; b = pb; a = pa; }
    }
    public struct IntVector2
    {
        public static readonly IntVector2 Zero = new IntVector2(0, 0);
        public int x, y;
        public IntVector2(int px, int py) { x = px; y = py; }
        public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
        public override bool Equals(object o) { return o is IntVector2 && ((IntVector2)o) == this; }
        public override int GetHashCode() { return (x * 397) ^ y; }
    }
    public static class Mathf
    {
        public const float Rad2Deg = 57.29578f;
        public static float Abs(float v) { return v < 0f ? -v : v; }
        public static float Min(float a, float b) { return a < b ? a : b; }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static float Round(float v) { return (float)Math.Round(v); }
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
    }
    public static class Time
    {
        public static float unscaledTime;
    }
}

namespace Dungeonator
{
    public enum CellType { FLOOR, PIT }
    public sealed class CellData
    {
        public CellType type;
        public bool IsPlayerInaccessible;
        public bool fallingPrevented;
    }
    public sealed class DungeonData
    {
        public CellData[,] cells;
        public bool CheckInBoundsAndValid(int x, int y)
        {
            return cells != null && x >= 0 && y >= 0 && x < cells.GetLength(0) && y < cells.GetLength(1) && cells[x, y] != null;
        }
        public CellData this[int x, int y] { get { return cells[x, y]; } }
        public CellData this[IntVector2 p] { get { return cells[p.x, p.y]; } }
    }
    public sealed class Dungeon
    {
        public DungeonData data = new DungeonData();
        public bool IsEndTimes;
    }
    public sealed class RoomArea
    {
        public IntVector2 basePosition;
        public IntVector2 dimensions;
    }
    public sealed class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public readonly List<DraGunController> Draguns = new List<DraGunController>();
        public List<DraGunController> GetComponentsAbsoluteInRoom<T>() where T : class { return Draguns; }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

public enum PlayerInputState { AllInput, NoInput }
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal, BlackBullet }
public sealed class HealthHaver
{
    public bool IsAlive = true;
    public bool IsVulnerable = true;
    public int DamageApplications;
    public DamageCategory LastDamageCategory;
    public void ApplyDamage(float damage, Vector2 direction, string sourceName, CoreDamageTypes damageTypes,
        DamageCategory damageCategory, bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps)
    {
        DamageApplications++;
        LastDamageCategory = damageCategory;
    }
}
public sealed class PixelCollider { public int MinY; }
public sealed class Gun : Component { }
public sealed class PlayerHandController : Component { }
public sealed class tk2dBaseSprite : Component { public float HeightOffGround; public void UpdateZDepth() { } }
public sealed class tk2dSpriteAnimationClip { public string name = "idle"; }
public sealed class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
    public int CurrentFrame;
    public bool InvulnerabilityFrame;
    public bool QueryInvulnerabilityFrame() { return InvulnerabilityFrame; }
}
public sealed class SpeculativeRigidbody : Component
{
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public bool enabled = true;
    public bool CollideWithOthers = true;
    public bool CollideWithTileMap = true;
    public delegate void OnTriggerDelegate();
    public OnTriggerDelegate OnTriggerCollision;
    public void Reinitialize() { }
}
public sealed class WarpPointHandler : Component { public bool DISABLED_TEMPORARILY; }
public sealed class DungeonDoorController : Component
{
    public bool IsOpen, IsSealed;
    public void SetSealedSilently(bool v) { IsSealed = v; }
    public void Open() { IsOpen = true; }
    public void Close() { IsOpen = false; }
}
public sealed class BulletPastRoomController : Component
{
    public string RoomIdentifier = "ROOM_B";
    public SpeculativeRigidbody ThroneRoomDoorTrigger;
    public WarpPointHandler ExitWarp;
    public SpeculativeRigidbody AgunimFlightCollider;
    public void TriggerAgumimFloorBreak() { }
    public void HandleFlightCollider() { }
}
public sealed class AIActor : Component { public RoomHandler ParentRoom; public bool IsBlackPhantom; }
public sealed class DraGunController : Component
{
    public AIActor aiActor = new AIActor();
    public bool HasDoneIntro;
}
public sealed class DraGunRoomPlaceable : Component
{
    public const int HallHeight = 16;
    public bool DraGunKilled;
    public RoomHandler m_room;
    public DraGunController m_dragunController;
}
public sealed class DimensionFogController : Component { public bool enabled; public float radius, targetRadius; public enum State { Idle } public State m_state; }
public sealed class EndTimesNebulaController : Component
{
    public bool m_isActive;
    public object m_partiallyActiveRenderTarget;
    public Material m_portalMaterial;
    public void BecomeActive() { }
    public void BecomeInactive(bool d) { }
}
public sealed class ArkController : Component
{
    public Transform m_heldPastGun;
}
public sealed class SENaturalBloomAndDirtyLens : Component { public float bloomIntensity; }
public sealed class Pixelator : Component
{
    public static Pixelator Instance = new Pixelator();
    public static bool HasInstance { get { return Instance != null; } }
    public float fade, saturation = 1f;
    public float m_gammaAdjustment;
    public int FadeCalls;
    public float LastFadeTime;
    public bool LastFadeReverse;
    public Color FadeColor;
    public bool DoRenderGBuffer = true, DoFinalNonFadedLayer, DoOcclusionLayer = true, DoMinimap = true;
    public Material FadeMaterial = new Material(new Shader()), AdditionalCoreStackRenderPass;
    public Camera AdditionalPreBGCamera, AdditionalBGCamera;
    public void FadeToBlack(float time, bool reverse) { FadeCalls++; LastFadeTime = time; LastFadeReverse = reverse; }
}
public sealed class dfGUIManager { public Camera RenderCamera = new Camera(); }
public sealed class dfLabel { public dfGUIManager GetManager() { return GameUIRoot.Instance.Manager; } }
public sealed class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public dfGUIManager Manager = new dfGUIManager();
    public readonly List<dfLabel> gunNameLabels = new List<dfLabel> { new dfLabel() };
    public readonly HashSet<string> Hidden = new HashSet<string>();
    public bool LowerPanels = true;
    public void ToggleLowerPanels(bool v, bool perm, string r) { LowerPanels = v; }
    public void HideCoreUI(string r) { Hidden.Add(r); }
    public void ShowCoreUI(string r) { Hidden.Remove(r); }
    public void ToggleUICamera(bool v) { Manager.RenderCamera.enabled = v; }
}
public sealed class Minimap { public static Minimap Instance = new Minimap(); public bool TemporarilyPreventMinimap; public void ToggleMinimap(bool v) { } }
public sealed class PlayerController : Component
{
    public readonly HashSet<string> Input = new HashSet<string>();
    public Gun CurrentGun, CurrentSecondaryGun;
    public PlayerHandController primaryHand, secondaryHand;
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsFalling, IsVisible = true, IsEthereal, IsDodgeRolling;
    public bool LastFollowerVisibilityState = true;
    public RoomHandler CurrentRoom;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public PlayerInputState CurrentInputState { get { return Input.Count == 0 ? PlayerInputState.AllInput : PlayerInputState.NoInput; } }
    public void SetInputOverride(string k) { Input.Add(k); }
    public void ClearInputOverride(string k) { Input.Remove(k); }
    public void ToggleGunRenderers(bool v, string r) { }
    public void ToggleHandRenderers(bool v, string r) { }
    public void WarpToPoint(Vector2 p, bool a, bool b) { }
    public void DoSpinfallSpawn(float v) { }
}
public sealed class CameraController : Component
{
    public bool ManualControl, LockToRoom;
    public Vector3 OverridePosition;
    public float OverrideZoomScale = 1f, CurrentZoomScale = 1f;
    public Camera controllerCamera = new Camera();
    public void SetManualControl(bool value, bool recovery) { ManualControl = value; }
}
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel, IsPaused, PreventPausing;
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController[] AllPlayers = new PlayerController[0];
    public CameraController MainCameraController = new CameraController();
    public Dungeon Dungeon = new Dungeon();
}

namespace EtgMultiplayer
{
    public enum RetiringVisualReason { Reset, ClipDone }
    public static class PastSceneCapture
    {
        public static PastSceneWire.MaterialState ReadMaterial(Material m) { return new PastSceneWire.MaterialState(); }
        public static void ApplyMaterial(Material m, PastSceneWire.MaterialState s, Func<string, Texture> r) { }
    }
    public sealed class PastSceneVisual
    {
        public static Shader FindLoadedShader(string name) { return new Shader(); }
        public PastSceneVisual(PastSceneWire.Frame f, ParticleSystem p, Func<string, Texture> r) { }
        public bool IsAlive() { return true; }
        public void Apply(PastSceneWire.Frame f) { }
        public void Dispose() { }
    }

    public partial class EtgMultiplayerPlugin
    {
        static partial void OnPastSceneObstacleReinitialized(object obstacle);

        private const byte ProtocolRevision = WireProtocol.Revision;
        private const string PastSceneInput = "etgm-host-past-scene";
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting = true, IsClient;
        private int hostFloorCounter = 6;
        private bool pastSceneActive, pastSceneApplyingControl, pastSceneLocked, pastSceneViewAcquired;
        private float pastSceneLastViewAt, pastSceneClientFogAt;
        private int pastSceneDiscoverStage;
        private Component[] pastSceneCachedFog = new Component[0];
        private bool pastSceneSavedManual, pastSceneSavedPause, pastSceneSavedVisible;
        private Vector3 pastSceneSavedPosition;
        private float pastSceneSavedZoom, pastSceneSavedCurrentZoom, pastSceneSavedFade;
        private Color pastSceneSavedFadeColor;
        private Material pastSceneSavedCorePass;
        private Camera pastSceneSavedPreCamera;
        private bool pastSceneSavedGBuffer, pastSceneSavedFinalLayer, pastSceneSavedOcclusion, pastSceneSavedMinimap;
        private bool pastSceneSavedUICamera, pastSceneSavedLockToRoom, pastSceneSavedTransitioning;
        private float pastSceneSavedTubiness, pastSceneSavedBloom, pastSceneSavedSaturation, pastSceneSavedGamma;
        private SENaturalBloomAndDirtyLens pastSceneBloom;
        private PlayerController pastScenePlayer;
        private CameraController pastSceneCamera;
        private Dungeon arkSceneDungeon;
        private bool arkSceneSavedEndTimes, arkSceneSavedMinimap, arkSceneSavedNebulaActive;
        private EndTimesNebulaController arkSceneNebula;
        private Camera arkSceneSavedBackgroundCamera;
        private ArkController pastSceneArk;
        private PastSceneWire.Frame pastSceneViewFrame, pastSceneWorldFrame, pastScenePlayerFrame;
        private PastSceneWire.ViewFlags pastSceneViewFlags;
        private uint pastSceneSequence;
        private float pastSceneDiscoverAt;
        private string pastBodyEndFirst;
        private long pastSceneSent, pastBodyPackets, pastBodyBlocked, pastBodyEndsClient, pastBodyEndsSynthetic, pastBodyEndsRenderer, pastBodyFramesClient;
        private readonly Dictionary<int, object> pastSceneBodies = new Dictionary<int, object>();
        private readonly Dictionary<uint, byte[][]> pastSceneControls = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, byte[][]> pastSceneLatestStates = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, PastSceneSend> pastSceneSends = new Dictionary<uint, PastSceneSend>();
        private readonly Dictionary<string, Component> localPastSceneTargets = new Dictionary<string, Component>();
        private readonly Dictionary<uint, PastSceneWire.Frame> pastSceneDeferredTargets = new Dictionary<uint, PastSceneWire.Frame>();
        private readonly Dictionary<uint, PastSceneVisual> pastSceneViews = new Dictionary<uint, PastSceneVisual>();
        private readonly Dictionary<string, UnityEngine.Renderer> localPastSceneSources = new Dictionary<string, UnityEngine.Renderer>();
        private readonly Dictionary<uint, Material> pastScenePasses = new Dictionary<uint, Material>();
        private readonly Dictionary<PlayerController, bool> localArkScenePlayers = new Dictionary<PlayerController, bool>();
        private readonly HashSet<uint> pastSceneEndedViews = new HashSet<uint>();
        private readonly HashSet<int> pastSceneEndedBodies = new HashSet<int>();
        private readonly List<byte[]> publishedPackets = new List<byte[]>();

        private sealed class PastSceneSend { public byte[][] Packets; public int Next; }

        public sealed class BossFrame
        {
            public IntVector2 room;
            public float zoomTarget = 1f;
        }
        public sealed class MinigameAuthorityStub { public bool IsActive; }

        private readonly MinigameAuthorityStub minigameAuthority = new MinigameAuthorityStub();
        private readonly Dictionary<int, BossFrame> bossFrames = new Dictionary<int, BossFrame>();
        private float bossReceivedAt = -100f;
        private bool clientBossIntro;
        private bool clientMechCameraApplied;
        private bool bossHostLockToRoom;
        private bool bossHostPitTilesBlocked;
        private bool hostBossPitTilesBlocked;
        private IntVector2 hostBossPitTilesRoom;
        private bool bossCombatViewLeaseApplied;
        private float bossCombatViewSavedZoom = 1f;
        private float bossCombatViewAppliedZoom = 1f;
        private bool bossCombatViewSavedLockToRoom;
        private bool bossCombatViewAppliedLockToRoom;
        private RoomHandler bossPitTilesAppliedRoom;

        public bool IsParallelPunchoutActive() { return false; }
        private bool BroadcastWorldPacket(byte[] packet) { publishedPackets.Add((byte[])packet.Clone()); return true; }
        private void PublishPastSceneSample(PastSceneWire.Frame frame, bool control) { PublishPastScene(frame, control); }
        private static string BossChildPath(Transform t, Transform r) { return ""; }
        private void ReleasePastSceneBody(int id, RetiringVisualReason reason) { }
        private void ReceiveHostVictoryOutcome() { }
        private Texture ResolvePastSceneTexture(string name) { return new Texture(); }
        private void ApplyPastSceneDialogue(PastSceneWire.Frame f) { }
        private void ApplyPastClockhair(PastSceneWire.Frame f) { }
        private void ApplyPastSceneLabel(PastSceneWire.Frame f) { }
        private void ApplyPastSceneCredits(PastSceneWire.Frame f) { }
        private void ApplyPastSceneCamera(PastSceneWire.Frame f) { }
        private void ApplyPastSceneTunnel(PastSceneWire.Frame f) { }
        private void ApplyArkSceneFollowers(bool hidden) { }
        private void LogBoth(string s) { }

        private static int checks, failures;
        private static void Check(bool cond, string name)
        {
            checks++;
            if (!cond) { failures++; Console.WriteLine("FAIL " + name); }
        }

        public static int Main()
        {
            TestBulletPastRoomBUnlockAndPitfall();
            TestLichPastSceneDeadHostAndStealthIsolation();
            TestBossCombatCameraLeaseAndDragunPits();
            TestClientBeamDamageRules();
            TestPilotPastShipRotationAndRogueBeamOverlap();
            TestMeduziStoneWaveAngleAndRadius();
            TestMimicBeamDamagingFlagRoundTrip();
            TestDemonWallCrushOverlap();
            TestBossArenaMoveBlocked();
            TestGunjurerCatchRadius();
            TestMovingHazardWireAndCorrection();
            TestRegularTrapChestFuseAndMineCartSwitch();
            Console.WriteLine("BOSS_CAMERA_AND_PAST checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static void TestMovingHazardWireAndCorrection()
        {
            byte rev = WireProtocol.Revision;
            MovingHazardWire.Record[] input = new[] {
                new MovingHazardWire.Record { Id = 101, Kind = MovingHazardWire.KindPathingTrap,
                    Flags = MovingHazardWire.FlagDeltaNegative, CurrentIndex = 2, X = 12.5f, Y = 8.25f, Value = 4f },
                new MovingHazardWire.Record { Id = 202, Kind = MovingHazardWire.KindMovingPlatform,
                    Flags = MovingHazardWire.FlagPaused | MovingHazardWire.FlagPathActive, CurrentIndex = 1, X = 30f, Y = 14f, Value = 3f },
                new MovingHazardWire.Record { Id = 303, Kind = MovingHazardWire.KindSpinningTrap,
                    Flags = 0, CurrentIndex = 0, X = 22f, Y = 18f, Value = 195.5f },
                new MovingHazardWire.Record { Id = 203, Kind = MovingHazardWire.KindMovingPlatform,
                    Flags = MovingHazardWire.FlagNodeDelay, CurrentIndex = 2, X = 31f, Y = 14f, Value = 3f,
                    WaitSeconds = 0.625f, WaitSequence = 19u },
            };
            byte[] encoded = MovingHazardWire.Encode(77u, rev, input);
            Check(encoded != null && encoded.Length == MovingHazardWire.HeaderSize + 4 * MovingHazardWire.RecordSize,
                "MovingHazardWire encodes bounded packet size");
            Check(MovingHazardWire.Valid(encoded, rev), "MovingHazardWire validates valid packet");
            uint seq; MovingHazardWire.Record[] decoded;
            Check(MovingHazardWire.TryRead(encoded, rev, out seq, out decoded)
                && seq == 77u && decoded != null && decoded.Length == 4
                && decoded[0].Id == 101 && decoded[1].Kind == MovingHazardWire.KindMovingPlatform
                && (decoded[1].Flags & MovingHazardWire.FlagPaused) != 0
                && (decoded[1].Flags & MovingHazardWire.FlagPathActive) != 0
                && (decoded[3].Flags & MovingHazardWire.FlagNodeDelay) != 0
                && decoded[3].WaitSeconds == 0.625f && decoded[3].WaitSequence == 19u
                && Math.Abs(decoded[2].Value - 195.5f) < 0.01f,
                "MovingHazardWire round-trip preserves all fields");

            byte[] badKind = (byte[])encoded.Clone(); badKind[MovingHazardWire.HeaderSize + 4] = 9;
            Check(!MovingHazardWire.Valid(badKind, rev), "MovingHazardWire rejects unknown kind");
            byte[] badFlags = (byte[])encoded.Clone(); badFlags[MovingHazardWire.HeaderSize + 5] = 16;
            Check(!MovingHazardWire.Valid(badFlags, rev), "MovingHazardWire rejects unknown flags");
            byte[] badCount = (byte[])encoded.Clone(); badCount[6] = 0;
            Check(!MovingHazardWire.Valid(badCount, rev), "MovingHazardWire rejects zero count");

            float ox, oy;
            Check(ComputeMovingHazardCorrection(10f, 10f, 10.2f, 10.1f, 2, 2, out ox, out oy) == 0,
                "MovingHazard ignores sub-threshold drift <= 0.35");
            Check(ComputeMovingHazardCorrection(10f, 10f, 11f, 10f, 2, 2, out ox, out oy) == 1
                && Math.Abs(ox - 10.5f) < 0.001f,
                "MovingHazard blends medium drift (0.35..2.5]");
            Check(ComputeMovingHazardCorrection(10f, 10f, 14f, 10f, 2, 2, out ox, out oy) == 2
                && Math.Abs(ox - 14f) < 0.001f,
                "MovingHazard snaps large drift > 2.5");
            Check(ComputeMovingHazardCorrection(10f, 10f, 10.1f, 10f, 1, 2, out ox, out oy) == 2,
                "MovingHazard snaps on node index mismatch");

            Check(!ShouldCorrectSpinningTrapAngle(359f, 2f), "SpinningTrap wraparound 359->2 deg stays within 5 deg");
            Check(ShouldCorrectSpinningTrapAngle(10f, 25f), "SpinningTrap corrects 15 deg drift");
        }

        private static void TestRegularTrapChestFuseAndMineCartSwitch()
        {
            Check(ClassifyBasicTrapReplayState(0, false) == 1, "Ready non-timer trap triggers directly");
            Check(ClassifyBasicTrapReplayState(3, false) == 0, "Resetting non-timer trap is ignored");
            Check(ClassifyBasicTrapReplayState(3, true) == 2, "Resetting timer trap snaps Resetting->Ready before trigger");
            Check(ClassifyBasicTrapReplayState(2, true) == 0, "Active timer trap is not double-triggered");

            Check(ShouldApplyChestFuseTransition(false, false, 0, 9), "Fresh chest accepts fuse lit");
            Check(!ShouldApplyChestFuseTransition(false, false, 9, 9), "Already lit chest deduplicates repeated lit");
            Check(ShouldApplyChestFuseTransition(false, false, 9, 10), "Lit chest accepts fuse extinguish");
            Check(!ShouldApplyChestFuseTransition(false, true, 9, 9), "Open chest rejects fuse lit");
            Check(ShouldApplyChestFuseTransition(false, false, 9, 11), "Lit chest accepts ExplodeInSadness");
            Check(!ShouldApplyChestFuseTransition(true, false, 11, 11), "Already broken chest rejects duplicate ExplodeInSadness");

            Check(EncodeMineCartSwitchDirection(false) == 1, "MineCartSwitch primary path encodes as 1");
            Check(EncodeMineCartSwitchDirection(true) == 2, "MineCartSwitch alternate path encodes as 2");
            bool alt;
            Check(TryDecodeMineCartSwitchDirection(1, out alt) && !alt, "MineCartSwitch decodes 1 -> false");
            Check(TryDecodeMineCartSwitchDirection(2, out alt) && alt, "MineCartSwitch decodes 2 -> true");
            Check(!TryDecodeMineCartSwitchDirection(0, out alt), "MineCartSwitch rejects 0");
            Check(!TryDecodeMineCartSwitchDirection(3, out alt), "MineCartSwitch rejects out-of-range 3");

            Check(EncodeBrazierFlipVector(0.1f, 0.9f) == BrazierActionFlipNorth, "Brazier North flip encodes as 11");
            Check(EncodeBrazierFlipVector(0.8f, 0.2f) == BrazierActionFlipEast, "Brazier East flip encodes as 12");
            Check(EncodeBrazierFlipVector(0.1f, -0.9f) == BrazierActionFlipSouth, "Brazier South flip encodes as 13");
            Check(EncodeBrazierFlipVector(-0.8f, 0.2f) == BrazierActionFlipWest, "Brazier West flip encodes as 14");

            bool isBreak; float dx, dy;
            Check(TryDecodeBrazierAction(11, out isBreak, out dx, out dy) && !isBreak && dx == 0f && dy == 1f, "Brazier decodes 11 -> North");
            Check(TryDecodeBrazierAction(12, out isBreak, out dx, out dy) && !isBreak && dx == 1f && dy == 0f, "Brazier decodes 12 -> East");
            Check(TryDecodeBrazierAction(13, out isBreak, out dx, out dy) && !isBreak && dx == 0f && dy == -1f, "Brazier decodes 13 -> South");
            Check(TryDecodeBrazierAction(14, out isBreak, out dx, out dy) && !isBreak && dx == -1f && dy == 0f, "Brazier decodes 14 -> West");
            Check(TryDecodeBrazierAction(15, out isBreak, out dx, out dy) && isBreak, "Brazier decodes 15 -> Break");
            foreach (byte bad in new byte[] { 0, 1, 2, 10, 16 })
                Check(!TryDecodeBrazierAction(bad, out isBreak, out dx, out dy), "Brazier rejects non-brazier action byte " + bad);

            Check(EncodeBabyDragunJailAction(0, false) == 20, "BabyDragun 0 eaten -> 20");
            Check(EncodeBabyDragunJailAction(2, false) == 22, "BabyDragun 2 eaten -> 22");
            Check(EncodeBabyDragunJailAction(9, false) == 24, "BabyDragun clamps eaten above 4 -> 24");
            Check(EncodeBabyDragunJailAction(-1, false) == 20, "BabyDragun clamps negative eaten -> 20");
            Check(EncodeBabyDragunJailAction(2, true) == 25, "BabyDragun released -> 25");

            int eaten; bool released;
            Check(TryDecodeBabyDragunJailAction(20, out eaten, out released) && eaten == 0 && !released, "BabyDragun decodes 20");
            Check(TryDecodeBabyDragunJailAction(22, out eaten, out released) && eaten == 2 && !released, "BabyDragun decodes 22");
            Check(TryDecodeBabyDragunJailAction(25, out eaten, out released) && eaten == 4 && released, "BabyDragun decodes 25 released");
            foreach (byte bad in new byte[] { 0, 1, 2, 11, 15, 19, 26 })
                Check(!TryDecodeBabyDragunJailAction(bad, out eaten, out released), "BabyDragun rejects " + bad);

            int seed1 = ComputeInvisibleBridgeSeed(12345, 40, 80, 0);
            int seed2 = ComputeInvisibleBridgeSeed(12345, 40, 80, 0);
            int seed3 = ComputeInvisibleBridgeSeed(12345, 40, 80, 1);
            int seed4 = ComputeInvisibleBridgeSeed(99999, 40, 80, 0);
            Check(seed1 != 0 && seed1 == seed2, "InvisibleBridge seed deterministic and non-zero");
            Check(seed1 != seed3 && seed1 != seed4, "InvisibleBridge seed varies across generations and floors");
            Check(EncodeInvisibleBridgeGeneration(0) == 30, "InvisibleBridge gen 0 encodes as 30");
            Check(EncodeInvisibleBridgeGeneration(29) == 59, "InvisibleBridge gen 29 encodes as 59");
            Check(EncodeInvisibleBridgeGeneration(30) == 30, "InvisibleBridge gen 30 wraps to 30");
            Check(EncodeInvisibleBridgeGeneration(-1) == 59, "InvisibleBridge negative gen wraps cleanly");
            int bridgeGen;
            Check(TryDecodeInvisibleBridgeGeneration(30, out bridgeGen) && bridgeGen == 0, "InvisibleBridge decodes 30 -> 0");
            Check(TryDecodeInvisibleBridgeGeneration(59, out bridgeGen) && bridgeGen == 29, "InvisibleBridge decodes 59 -> 29");
            foreach (byte bad in new byte[] { 0, 2, 15, 25, 29, 60 })
                Check(!TryDecodeInvisibleBridgeGeneration(bad, out bridgeGen), "InvisibleBridge rejects " + bad);
        }

        private static void TestGunjurerCatchRadius()
        {
            Vector2 shootPoint = new Vector2(10f, 10f);
            Check(IsWithinGunjurerCatchRadius(new Vector2(12.2f, 10f), shootPoint, 2.5f),
                "Gunjurer catch radius captures bullet inside orbital ring");
            Check(!IsWithinGunjurerCatchRadius(new Vector2(13.5f, 10f), shootPoint, 2.5f),
                "Gunjurer catch radius ignores bullet outside orbital ring");
        }

        private static void TestBossArenaMoveBlocked()
        {
            // DraGun: arena floor starts above HallHeight (minLimitY=500), top capped at maxLimitY=800
            Check(IsBossArenaMoveBlocked(0, -4, 502, 520, true, 500, true, 800),
                "DraGun arena blocks walking south back into hallway");
            Check(!IsBossArenaMoveBlocked(0, 4, 480, 498, true, 500, true, 800),
                "DraGun arena allows walking north out of hallway when below minLimitY");
            Check(IsBossArenaMoveBlocked(0, 4, 780, 798, true, 500, true, 800),
                "DraGun arena blocks walking past north edge");
            // HighPriest / Agunim: south floor/camera bound only
            Check(IsBossArenaMoveBlocked(0, -2, 300, 316, true, 300, false, 0),
                "HighPriest/Agunim south bound blocks walking below minLimitY");
            Check(!IsBossArenaMoveBlocked(0, 4, 300, 316, true, 300, false, 0),
                "HighPriest/Agunim allows moving north when at south bound");
        }

        private static void TestDemonWallCrushOverlap()
        {
            // Wall occupies x=[10, 26], wall bottom edge at y=20.0
            Check(ShouldDemonWallCrushHit(19.96f, 12f, 13f, 20f, 10f, 26f),
                "DemonWall crush triggers when player top reaches wall bottom inside room span");
            Check(!ShouldDemonWallCrushHit(18.5f, 12f, 13f, 20f, 10f, 26f),
                "DemonWall crush misses when player is well below wall bottom");
            Check(!ShouldDemonWallCrushHit(20.5f, 6f, 7f, 20f, 10f, 26f),
                "DemonWall crush misses when player X interval is outside wall span");
        }

        private static void TestMimicBeamDamagingFlagRoundTrip()
        {
            byte rev = WireProtocol.Revision;
            MimicBeamWire.Frame frame = new MimicBeamWire.Frame {
                EnemyId = 7, Sequence = 42, Flags = (byte)(MimicBeamWire.Visible | MimicBeamWire.Damaging),
                Collection = 999u, SpriteId = 1,
                X = 1f, Y = 2f, Z = 0f, Radius = 4f, ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f,
                Layer = 8, SortingLayerName = "Foreground", SortingOrder = 0,
                ColorR = 255, ColorG = 255, ColorB = 255, ColorA = 255,
                Vertices = new[] {
                    new MimicBeamVertex { X = 0f, Y = 0f, U = 0f, V = 0f, R = 255, G = 255, B = 255, A = 255 },
                    new MimicBeamVertex { X = 4f, Y = 0f, U = 1f, V = 0f, R = 255, G = 255, B = 255, A = 255 },
                    new MimicBeamVertex { X = 4f, Y = 1f, U = 1f, V = 1f, R = 255, G = 255, B = 255, A = 255 },
                    new MimicBeamVertex { X = 0f, Y = 1f, U = 0f, V = 1f, R = 255, G = 255, B = 255, A = 255 },
                },
                Indices = new ushort[] { 0, 1, 2, 2, 3, 0 },
            };
            Check(MimicBeamWire.ValidFrame(frame), "MimicBeamWire Damaging flag valid in frame");
            byte[] encoded = MimicBeamWire.Encode(frame, rev, 0);
            Check(encoded != null && MimicBeamWire.Valid(encoded, rev), "MimicBeamWire Damaging packet valid");
            MimicBeamWire.Frame decoded;
            Check(MimicBeamWire.TryRead(encoded, rev, out decoded)
                && (decoded.Flags & MimicBeamWire.Damaging) != 0,
                "MimicBeamWire Damaging flag survives encode/decode");
            byte[] unknownBit = (byte[])encoded.Clone();
            unknownBit[5] |= 0x20;
            Check(!MimicBeamWire.Valid(unknownBit, rev), "MimicBeamWire rejects bit5 above Damaging");
        }

        private static void TestMeduziStoneWaveAngleAndRadius()
        {
            // Gorgun at (10, 10), wave expanding from r=3..5
            Vector2 center = new Vector2(10f, 10f);
            Vector2 rightOfBoss = new Vector2(14f, 10f); // angleFromBossToPlayer = 0 deg
            // Player facing West (180 deg = facing toward Gorgun): |180 - 0| = 180 >= 45 => hit!
            Check(ShouldMeduziStoneWaveHit(rightOfBoss, 180f, center, 3f, 5f),
                "Gorgun stone wave hits client facing toward boss");
            // Player facing East (0 deg = facing away): |0 - 0| = 0 < 45 => spared!
            Check(!ShouldMeduziStoneWaveHit(rightOfBoss, 0f, center, 3f, 5f),
                "Gorgun stone wave spares client facing away");
            // Player outside wave front ring (dist = 8 > 5.25) => spared even if facing boss
            Check(!ShouldMeduziStoneWaveHit(new Vector2(18f, 10f), 180f, center, 3f, 5f),
                "Gorgun stone wave spares client outside wave ring");
        }

        private static void TestPilotPastShipRotationAndRogueBeamOverlap()
        {
            // At exact octant centers (0, 90, -90), delta=+90 => -90 + 90 = 0f rotation
            Check(Mathf.Abs(ComputeShipRotatePointZ(0f) - 0f) < 0.01f, "ship rotation East center (0)");
            // Off-center aim (+14 deg -> octant 2, base=-90, delta=104 -> quantized 100 -> -90+100=+10)
            Check(Mathf.Abs(ComputeShipRotatePointZ(14f) - 10f) < 0.01f, "ship rotation 14 deg quantizes to +10");
            float[] sampleAngles = new[] { 0f, 14f, 45f, 90f, 135f, 180f, -90f, -135f };
            for (int i = 0; i < sampleAngles.Length; i++)
            {
                float aim = sampleAngles[i];
                int expectedOct = (int)((472.5f - aim) / 45f) % 8;
                float expectedDelta = (float)Math.Round((aim - expectedOct * -45f) / 10f) * 10f;
                float expectedZ = -90f + expectedDelta;
                Check(Mathf.Abs(ComputeShipRotatePointZ(aim) - expectedZ) < 0.01f, "ship rotation matches vanilla formula for " + aim);
            }

            // Diagonal ribbon from (0,0)-(10,10) with half-width ~1: two triangles forming narrow diagonal strip
            Vector3[] verts = new[]
            {
                new Vector3(0f, -1f, 0f),
                new Vector3(0f, 1f, 0f),
                new Vector3(10f, 11f, 0f),
                new Vector3(10f, 9f, 0f)
            };
            int[] tris = new[] { 0, 1, 2, 0, 2, 3 };

            // Hit: player quad sits directly on middle of diagonal laser (5, 5)
            Check(RogueBeamMeshOverlapsLocalQuad(verts, tris,
                new Vector2(4.6f, 4.6f), new Vector2(5.4f, 4.6f), new Vector2(5.4f, 5.4f), new Vector2(4.6f, 5.4f)),
                "diagonal rogue beam overlaps player hitbox on beam path");

            // Non-hit: player quad is inside overall AABB [0..10 x -1..11] at top-left (1, 9), far off the diagonal strip
            Check(!RogueBeamMeshOverlapsLocalQuad(verts, tris,
                new Vector2(0.5f, 8.5f), new Vector2(1.5f, 8.5f), new Vector2(1.5f, 9.5f), new Vector2(0.5f, 9.5f)),
                "diagonal rogue beam does NOT false-hit AABB corner off beam");
        }

        private static void TestClientBeamDamageRules()
        {
            PlayerController player = new PlayerController();
            Check(CanClientBeHitByBeam(player), "ordinary vulnerable player can be hit by a beam");

            player.spriteAnimator.InvulnerabilityFrame = true;
            Check(!CanClientBeHitByBeam(player), "animation invulnerability frame prevents beam damage");
            player.spriteAnimator.InvulnerabilityFrame = false;

            player.IsDodgeRolling = true;
            Check(CanClientBeHitByBeam(player), "vulnerable dodge-roll recovery is not immune for the whole roll");
            player.IsDodgeRolling = false;

            player.IsEthereal = true;
            Check(!CanClientBeHitByBeam(player), "ethereal player cannot be hit by a beam");
            player.IsEthereal = false;
            player.healthHaver.IsVulnerable = false;
            Check(!CanClientBeHitByBeam(player), "health vulnerability state prevents beam damage");

            ApplyClientBeamDamage(player, null, new Vector2(1f, 0f), "Enemy Beam", null);
            Check(player.healthHaver.LastDamageCategory == DamageCategory.Normal,
                "ordinary enemy beam uses normal damage category");
            AIActor jammed = new AIActor { IsBlackPhantom = true };
            ApplyClientBeamDamage(player, null, new Vector2(1f, 0f), "Jammed Beam", jammed);
            Check(player.healthHaver.LastDamageCategory == DamageCategory.BlackBullet,
                "jammed enemy beam uses black-bullet damage category");
            Check(player.healthHaver.DamageApplications == 2,
                "both damage categories reach the HealthHaver boundary stub");
        }

        private static void TestBulletPastRoomBUnlockAndPitfall()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, sessionStarted = true };
            Instance = host;
            BulletPastRoomController hostRoomB = new BulletPastRoomController { RoomIdentifier = "ROOM_B" };
            PastSceneBulletRoomBClearedPostfix(hostRoomB);
            byte[][] doorPackets = null;
            Check(host.pastSceneLatestStates.TryGetValue(11, out doorPackets) && host.pastSceneControls.ContainsKey(11),
                "host publishes Room B unlock control frame");

            PastSceneWire.Assembler assembler = new PastSceneWire.Assembler();
            PastSceneWire.Frame decoded = null;
            if (doorPackets != null)
            {
                foreach (byte[] raw in doorPackets)
                {
                    PastSceneWire.Frame f = assembler.Accept(raw);
                    if (f != null) decoded = f;
                }
            }
            Check(decoded != null && decoded.Kind == PastSceneWire.Door && decoded.Source == "BulletPastRoomController/ROOM_B" && decoded.Values[0] == 1f,
                "Room B door frame decodes cleanly");

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionStarted = true };
            Instance = client;
            BulletPastRoomController clientRoomB = new BulletPastRoomController
            {
                RoomIdentifier = "ROOM_B",
                ThroneRoomDoorTrigger = new SpeculativeRigidbody { enabled = false },
                ExitWarp = new WarpPointHandler { DISABLED_TEMPORARILY = true }
            };
            client.localPastSceneTargets["BulletPastRoomController/ROOM_B"] = clientRoomB;
            if (decoded != null) client.ApplyPastSceneFrame(decoded);
            Check(clientRoomB.ThroneRoomDoorTrigger.enabled && !clientRoomB.ExitWarp.DISABLED_TEMPORARILY,
                "client unlocks ThroneRoomDoorTrigger and ExitWarp on Door frame");

            Pixelator.Instance.FadeCalls = 0;
            Check(PastSceneBulletGunonPitfallPrefix(clientRoomB) == false, "client suppresses native PitfallIntoGunonRoom");
            Check(Pixelator.Instance.FadeCalls == 1 && Pixelator.Instance.LastFadeReverse, "client performs safe fade on pitfall");
            Instance = host;
            Check(PastSceneBulletGunonPitfallPrefix(hostRoomB) == true, "host preserves native PitfallIntoGunonRoom");
        }

        private static void TestLichPastSceneDeadHostAndStealthIsolation()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, sessionStarted = true, pastSceneActive = true };
            Instance = host;
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer.SetInputOverride("death");
            GameManager.Instance.PrimaryPlayer.IsVisible = false;
            GameManager.Instance.PrimaryPlayer.healthHaver.IsAlive = false;
            GameManager.Instance.MainCameraController.SetManualControl(true, false);

            host.PublishPastScenePlayer(GameManager.Instance);
            Check(host.pastSceneLatestStates.Count == 0, "dead non-Ark host skips PublishPastScenePlayer");

            host.PublishPastSceneView(GameManager.Instance);
            byte[][] viewPackets;
            Check(host.pastSceneLatestStates.TryGetValue(1, out viewPackets), "host publishes View state");
            PastSceneWire.Assembler assembler = new PastSceneWire.Assembler();
            PastSceneWire.Frame viewFrame = null;
            foreach (byte[] raw in viewPackets) { PastSceneWire.Frame f = assembler.Accept(raw); if (f != null) viewFrame = f; }
            Check(viewFrame != null && viewFrame.Values[10] == 0f && viewFrame.Values[11] == 0f && viewFrame.Values[12] == 1f,
                "dead host in Phase 2/3 clears manual/locked and sets visible=1");
            if (viewFrame == null) return;

            // Host alive + unlocked stealth/dodge (Values[12] == 0) must not hide live client
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionStarted = true, pastSceneActive = true };
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer.IsVisible = true;
            GameManager.Instance.PrimaryPlayer.healthHaver.IsAlive = true;

            PastSceneWire.Frame lockedHidden = new PastSceneWire.Frame { Kind = PastSceneWire.View, Id = 1, Values = (float[])viewFrame.Values.Clone() };
            lockedHidden.Values[11] = 1f;
            lockedHidden.Values[12] = 0f;
            client.pastSceneViewFrame = lockedHidden;
            client.ApplyPastSceneView();
            Check(client.pastSceneLocked && !GameManager.Instance.PrimaryPlayer.IsVisible, "cutscene lock can hide client");

            PastSceneWire.Frame unlockedHidden = new PastSceneWire.Frame { Kind = PastSceneWire.View, Id = 1, Values = (float[])viewFrame.Values.Clone() };
            unlockedHidden.Values[11] = 0f;
            unlockedHidden.Values[12] = 0f;
            client.pastSceneViewFrame = unlockedHidden;
            client.ApplyPastSceneView();
            Check(!client.pastSceneLocked && GameManager.Instance.PrimaryPlayer.IsVisible, "unlock restores client visibility even when host invisible");
        }

        private static void TestBossCombatCameraLeaseAndDragunPits()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, sessionStarted = true };
            Instance = host;
            RoomHandler dragunRoom = new RoomHandler();
            dragunRoom.area.basePosition = new IntVector2(10, 20);
            dragunRoom.area.dimensions = new IntVector2(4, 4);
            DraGunController hostDragun = new DraGunController();
            hostDragun.aiActor.ParentRoom = dragunRoom;
            HostDragunPitTilesPostfix(hostDragun, true);
            Check(host.hostBossPitTilesBlocked && host.hostBossPitTilesRoom == new IntVector2(10, 20), "host tracks blocked DraGun pit room");
            HostDragunPitTilesPostfix(hostDragun, false);
            Check(!host.hostBossPitTilesBlocked, "host clears pit block flag on destroy");

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionStarted = true };
            Instance = client;
            GameManager gm = new GameManager();
            GameManager.Instance = gm;
            gm.Dungeon.data.cells = new CellData[20, 30];
            for (int x = 10; x < 14; x++)
                for (int y = 20; y < 24; y++)
                    gm.Dungeon.data.cells[x, y] = new CellData { type = (x == 10 || x == 13) ? CellType.PIT : CellType.FLOOR };
            gm.PrimaryPlayer.CurrentRoom = dragunRoom;
            Time.unscaledTime = 50f;
            client.bossReceivedAt = 50f;
            client.bossFrames[1] = new BossFrame { room = new IntVector2(10, 20), zoomTarget = 0.75f };
            client.bossHostLockToRoom = true;
            client.bossHostPitTilesBlocked = true;

            client.TickBossCombatViewLease(gm);
            Check(client.bossCombatViewLeaseApplied && gm.MainCameraController.OverrideZoomScale == 0.75f && gm.MainCameraController.LockToRoom,
                "client acquires combat zoom and LockToRoom lease");
            Check(gm.Dungeon.data.cells[10, 21].IsPlayerInaccessible && !gm.Dungeon.data.cells[11, 21].IsPlayerInaccessible,
                "client blocks PIT cells in DraGun room without affecting FLOOR");

            DraGunController clientDragun = new DraGunController { HasDoneIntro = false };
            dragunRoom.Draguns.Add(clientDragun);
            DraGunRoomPlaceable placeable = new DraGunRoomPlaceable { m_room = dragunRoom };
            gm.PrimaryPlayer.specRigidbody.PixelColliders.Add(new PixelCollider { MinY = (20 + DraGunRoomPlaceable.HallHeight) * 16 + 8 });
            ClientDraGunRoomUpdatePrefix(placeable);
            Check(clientDragun.HasDoneIntro, "DraGunRoomPlaceable.Update prefix marks HasDoneIntro on client");

            // External owner (e.g. BossDeathView) changes zoom -> release must not clobber
            gm.MainCameraController.OverrideZoomScale = 1.25f;
            client.bossFrames.Clear();
            client.bossHostPitTilesBlocked = false;
            client.TickBossCombatViewLease(gm);
            Check(!client.bossCombatViewLeaseApplied && gm.MainCameraController.OverrideZoomScale == 1.25f && !gm.MainCameraController.LockToRoom,
                "release preserves external zoom while restoring LockToRoom");
            Check(!gm.Dungeon.data.cells[10, 21].IsPlayerInaccessible, "pit tiles restored when boss clears");
        }
    }
}
