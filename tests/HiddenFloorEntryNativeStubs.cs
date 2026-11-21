using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public static implicit operator bool(Object value) { return value != null; }
    }
    public sealed class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public bool activeSelf;
        public tk2dBaseSprite effectSprite;
        public Renderer renderer = new Renderer();
        public void SetActive(bool value) { activeSelf = value; }
        public T GetComponent<T>() where T : class { return (effectSprite as T) ?? (renderer as T); }
        public T GetComponentInChildren<T>() where T : class { return null; }
        public static GameObject Find(string name) { return null; }
    }
    public sealed class Transform : Object
    {
        public Vector3 position;
        public readonly List<Transform> children = new List<Transform>();
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        { return children.ConvertAll(child => child as T).ToArray(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static float Distance(Vector2 left, Vector2 right)
        { return (float)Math.Sqrt((left.x - right.x) * (left.x - right.x) + (left.y - right.y) * (left.y - right.y)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Bounds { public Vector3 center, extents; }
    public static class FixtureVectors
    {
        public static Vector2 PositionVector2(this Transform value) { return value.position.XY(); }
        public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 ToVector3ZisY(this Vector2 value) { return new Vector3(value.x, value.y, value.y); }
        public static Vector3 ToVector3ZUp(this Vector2 value, float depth = 0f) { return new Vector3(value.x, value.y, depth); }
        public static Vector3 WithX(this Vector3 value, float horizontal) { value.x = horizontal; return value; }
        public static Vector3 WithY(this Vector3 value, float vertical) { value.y = vertical; return value; }
        public static Vector3 WithZ(this Vector3 value, float depth) { value.z = depth; return value; }
        public static IntVector2 ToIntVector2(this Vector2 value, VectorConversions conversion)
        { return new IntVector2((int)Math.Floor(value.x), (int)Math.Floor(value.y)); }
        public static void SetLayerRecursively(this GameObject value, int layer) { }
        public static T GetOrAddComponent<T>(this GameObject value) where T : new() { return new T(); }
        public static T GetComponent<T>(this Transform value) where T : new() { return new T(); }
    }
    public sealed class Material
    {
        public object shader;
        public float holeSize;
        public void SetFloat(string property, float value) { holeSize = value; }
    }
    public sealed class Renderer { public Material material = new Material(); public bool enabled = true; }
    public static class Mathf
    { public static float Lerp(float start, float end, float amount) { return start + (end - start) * Math.Min(1f, Math.Max(0f, amount)); } }
    public sealed class WaitForSeconds { public float seconds; public WaitForSeconds(float value) { seconds = value; } }
    public sealed class Coroutine { }
    public static class Debug { public static void Log(object value) { } }
    public static class LayerMask { public static int NameToLayer(string name) { return 0; } }
}

namespace HutongGames.PlayMaker { public sealed class FsmBool { public bool Value; } }
namespace Dungeonator
{
    public enum CellTypes { FLOOR }
    public sealed class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public RoomHandler TargetPitfallRoom;
        public Action OnTargetPitfallRoom;
        public Action<PlayerController> OnPlayerReturnedFromPit;
        public bool maintenance;
        public Transform hierarchyParent = new Transform();
        public List<object> RoomMovingPlatforms = new List<object>();
        public int landingSearches;
        public bool RoomFallValidForMaintenance() { return maintenance; }
        public IntVector2? GetRandomAvailableCell(IntVector2 size, CellTypes type) { return new IntVector2(20, 20); }
        public IntVector2? GetNearestAvailableCell(Vector2 point, IntVector2 size, CellTypes type)
        { landingSearches++; return new IntVector2(12, 12); }
        public IntVector2 GetBestRewardLocation(IntVector2 size) { return new IntVector2(14, 14); }
    }
    public sealed class RoomArea
    {
        public IntVector2 basePosition;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        public PrototypeDungeonRoom.RoomSpecialSubCategory PrototypeRoomSpecialSubcategory;
    }
    public sealed class Dungeon
    {
        public TileIndices tileIndices = new TileIndices();
        public DungeonData data = new DungeonData();
        public bool CellSupportsFalling(Vector3 position) { return position.x < 2f || position.y < 2f; }
    }
    public sealed class DungeonData
    {
        public CellData cell = new CellData();
        public bool CheckInBoundsAndValid(IntVector2 position) { return true; }
        public CellData this[IntVector2 position] { get { return cell; } }
    }
    public sealed class CellData { public RoomHandler targetPitfallRoom; }
    public sealed class TileIndices
    {
        public GlobalDungeonData.ValidTilesets tilesetId;
        public void DoSplashAtPosition(Vector2 position) { }
    }
}
public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public static IntVector2 operator *(IntVector2 value, int scale) { return new IntVector2(value.x * scale, value.y * scale); }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public Vector2 ToCenterVector2() { return new Vector2(x + 0.5f, y + 0.5f); }
}
public static class PrototypeDungeonRoom
{
    public enum RoomCategory { NORMAL, SPECIAL }
    public enum RoomSpecialSubCategory { NONE, STANDARD_SHOP, WEIRD_SHOP }
}
public static class GlobalDungeonData
{ public enum ValidTilesets { CASTLEGEON, SEWERGEON, CATACOMBGEON, HELLGEON, OFFICEGEON, RATGEON } }
public enum PlayerInputState { AllInput, NoInput }
public enum TrackedStats { PITS_FALLEN_INTO }
public enum Achievement { FALL_IN_END_TIMES }
public enum CoreDamageTypes { None }
public enum DamageCategory { Environment }
public sealed class PixelCollider { }
public static class BraveTime { public static float DeltaTime = 0.25f; }
public static class ShaderCache { public static object Acquire(string name) { return name; } }
public sealed class CollisionData { }
public sealed class SpeculativeRigidbody : UnityEngine.Object
{
    public delegate void OnTriggerDelegate(SpeculativeRigidbody body, SpeculativeRigidbody source, CollisionData collision);
    public OnTriggerDelegate OnEnterTrigger;
    public PlayerController player;
    public Vector2 Velocity = new Vector2(3f, 4f), MaxVelocity = new Vector2(8f, 8f);
    public bool CapVelocity, CollideWithTileMap = true, CollideWithOthers = true;
    public int reinitializations;
    public T GetComponent<T>() where T : class { return player as T; }
    public void Reinitialize() { reinitializations++; }
    public void RegisterGhostCollisionException(SpeculativeRigidbody body) { }
}
public sealed class HealthHaver
{
    public float health = 6f, Armor;
    public bool IsVulnerable = true, HasCrest;
    public int flashEnds, damageCalls;
    public PlayerController player;
    public bool IsAlive { get { return health > 0f; } }
    public bool IsDead { get { return !IsAlive; } }
    public void EndFlashEffects() { flashEnds++; }
    public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types,
        DamageCategory category, bool ignoreInvulnerabilityFrames = false, PixelCollider collider = null,
        bool ignoreDamageCaps = false)
    {
        damageCalls++;
        if (Armor > 0f) Armor--; else health -= damage;
        if (player.OnReceivedDamage != null) player.OnReceivedDamage(player);
    }
}
public sealed class tk2dBaseSprite : UnityEngine.Object
{
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public Renderer renderer = new Renderer();
    public object attachParent = new object();
    public bool IsPerpendicular = true, usesOverrideMaterial;
    public float HeightOffGround;
    public Vector2 WorldCenter { get { return transform.position.XY(); } }
    public Vector2 WorldBottomCenter { get { return WorldCenter; } }
    public int depthUpdates;
    public Bounds GetBounds() { return new Bounds { extents = new Vector3(0.5f, 0.5f, 0f) }; }
    public void UpdateZDepth() { depthUpdates++; }
}
public sealed class tk2dSpriteAnimator
{
    public string CurrentClip = "open";
    public bool playing;
    public Action<string> onIsPlaying;
    public void Play(string clip) { CurrentClip = clip; playing = true; }
    public bool IsPlaying(string clip)
    {
        if (onIsPlaying != null) onIsPlaying(clip);
        bool result = playing && clip == CurrentClip; if (result) playing = false; return result;
    }
}
public sealed class InteractableLock
{
    public bool IsLocked;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
}
public sealed class OverridableBool
{
    public bool value;
    public Action onRead;
    public bool Value { get { if (onRead != null) onRead(); return value; } }
}
public struct Tribool
{
    private int value;
    public static Tribool Unready { get { return new Tribool(); } }
    public static Tribool Complete { get { return new Tribool { value = 2 }; } }
    public static implicit operator bool(Tribool value) { return value.value > 0; }
    public static Tribool operator ++(Tribool value) { value.value++; return value; }
    public static bool operator ==(Tribool left, Tribool right) { return left.value == right.value; }
    public static bool operator !=(Tribool left, Tribool right) { return left.value != right.value; }
    public override bool Equals(object other) { return other is Tribool && value == ((Tribool)other).value; }
    public override int GetHashCode() { return value; }
}
public sealed class TileSpriteClipper
{
    public enum ClipMode { PitBounds }
    public bool enabled, updateEveryFrame, doOptimize;
    public ClipMode clipMode;
}
public static class SpriteOutlineManager
{
    public static void ToggleOutlineRenderers(tk2dBaseSprite sprite, bool value) { }
    public static tk2dBaseSprite[] GetOutlineSprites(tk2dBaseSprite sprite) { return new tk2dBaseSprite[0]; }
}
public sealed class Gun : UnityEngine.Object { public string gunName; }
public sealed class UsableBasicWarp { public tk2dBaseSprite sprite = new tk2dBaseSprite(); }
public sealed class KnockbackDoer { public void TriggerTemporaryKnockbackInvulnerability(float duration) { } }
public sealed class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();
    public List<SpeculativeRigidbody> GetOverlappingRigidbodies(SpeculativeRigidbody body) { return new List<SpeculativeRigidbody>(); }
}
public static class StringTableManager { public static string GetEnemiesString(string key) { return key; } }
public static class FoyerPreloader { public static bool IsRatLoad; }
public class BraveBehaviour : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public HealthHaver healthHaver = new HealthHaver();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    public Transform transform { get { return gameObject.transform; } }
    public Vector2 CenterPosition { get { return transform.position.XY(); } }
    public readonly List<IEnumerator> routines = new List<IEnumerator>();
    public int coroutineStarts;
    public Coroutine StartCoroutine(IEnumerator routine)
    {
        coroutineStarts++;
        if (routine.MoveNext()) routines.Add(routine);
        return new Coroutine();
    }
    public void DrainFixtureCoroutines()
    {
        int steps = 0;
        while (routines.Count != 0)
        {
            if (++steps > 200) throw new InvalidOperationException("Fixture coroutine exceeded finite step budget.");
            foreach (IEnumerator routine in routines.ToArray())
                if (!routine.MoveNext()) { routines.Remove(routine); ((IDisposable)routine).Dispose(); }
        }
    }
}
public class PlayerActor : BraveBehaviour
{
    protected bool m_isFalling;
    protected Vector2 m_cachedPosition = new Vector2(10f, 10f);
    protected Renderer m_renderer;
    public float actorReflectionAdditionalOffset;
    public int baseFallCalls;
    public bool IsFalling { get { return m_isFalling; } }
    public PlayerActor() { m_renderer = sprite.renderer; sprite.transform = transform; }
    protected virtual void Fall() { baseFallCalls++; m_isFalling = true; }
    public void ToggleShadowVisiblity(bool value) { }
}
public partial class PlayerController : PlayerActor
{
    private enum DodgeRollState { OnGround, InAir }
    private DodgeRollState m_dodgeRollState;
    private PlayerInputState m_inputState;
    public string LevelToLoadOnPitfall;
    public bool IsDodgeRolling, DodgeRollIsBlink, IsFlying, IsGhost, IsVisible = true;
    public bool UseArmorlessAnim, IsInMinecart, IsGrounded = true, IgnoredByCamera;
    public RoomHandler CurrentRoom = new RoomHandler();
    public Gun CurrentGun;
    public object previousMineCart;
    public GameObject ShadowObject = new GameObject();
    public OverridableBool ImmuneToPits = new OverridableBool();
    public Action OnPitfall;
    public Action<PlayerController> OnReceivedDamage;
    public int effects, fixturePitReturns, fixtureRoomTransfers, fixtureFallRoutines;
    public int removedPassiveId = -1;
    public GameObject lastEffect;
    public Vector3 SpriteBottomCenter { get { return transform.position; } }
    public PlayerInputState CurrentInputState { get { return m_inputState; } set { m_inputState = value; } }
    public string CachedDestination { get { return m_cachedLevelToLoadOnPitfall; } }
    public bool FixtureInterrupted { get { return m_interruptingPitRespawn; } }
    public bool FixtureAnimating { get { return m_handlingQueuedAnimation; } }
    public PlayerController()
    {
        specRigidbody.player = this; healthHaver.player = this;
        transform.position = new Vector3(10f, 10f, 0f);
        CurrentRoom.OnPlayerReturnedFromPit = delegate { fixturePitReturns++; };
    }
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset)
    { effects++; lastEffect = new GameObject { effectSprite = new tk2dBaseSprite() }; return lastEffect; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ExerciseFall() { int before = coroutineStarts; Fall(); fixtureFallRoutines += coroutineStarts - before; }
    public void SetAlreadyFalling(bool value) { m_isFalling = value; }
    public void SetCachedPosition(Vector2 value) { m_cachedPosition = value; }
    public void WarpToPoint(Vector2 target)
    {
        RoomHandler room = GameManager.Instance.Dungeon.data.cell.targetPitfallRoom ?? CurrentRoom.TargetPitfallRoom;
        transform.position = target; fixtureRoomTransfers++;
        if (room != null) CurrentRoom = room;
    }
    public void ReuniteWithOtherPlayer(PlayerController player) { }
    public void TogglePitClipping(bool value) { }
    public void SetStencilVal(int value) { }
    public void ToggleGunRenderers(bool value, string reason) { }
    public void ToggleHandRenderers(bool value, string reason) { }
    public void ClearDodgeRollState() { IsDodgeRolling = false; }
    public void WarpFollowersToPlayer() { }
    public bool IsPositionObscuredByTopWall(Vector2 point) { return false; }
    public void DoVibration(Vibration.Time time, Vibration.Strength strength) { }
    public void RemovePassiveItem(int id) { removedPassiveId = id; }
}
public class PassiveItem : UnityEngine.Object
{
    protected bool m_pickedUp;
    public int PickupObjectId = 305;
    public virtual void Pickup(PlayerController player) { m_pickedUp = true; }
}
public partial class CathedralCrestItem : PassiveItem { }
public static class Vibration { public enum Time { Normal } public enum Strength { Medium } }
public partial class HellDragZoneController : BraveBehaviour
{
    public HellDragZoneController(bool? cryo, bool active)
    {
        HoleObject = new GameObject(); HellDragVFX = new GameObject(); HoleMaterial = new Material();
        HoleObject.transform.position = new Vector3(10f, 10f, 0f);
        m_holeIsActive = active;
        m_cryoBool = cryo.HasValue ? new FsmBool { Value = cryo.Value } : null;
        specRigidbody.OnEnterTrigger = ProcessTriggerEntered;
    }
    public bool HoleActive { get { return m_holeIsActive; } }
    public float HoleSize { get { return HoleMaterial.holeSize; } }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Enter(PlayerController player) { specRigidbody.OnEnterTrigger(player.specRigidbody, specRigidbody, new CollisionData()); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Frame(PlayerController player) { ProcessTriggerFrame(player.specRigidbody, specRigidbody, new CollisionData()); }
}
public partial class SecretFloorInteractableController : BraveBehaviour
{
    public SecretFloorInteractableController(string target, bool cryo)
    {
        targetLevelName = target; WorldLocks = new List<InteractableLock>();
        m_cryoBool = new FsmBool { Value = cryo };
    }
    public bool Loading { get { return m_isLoading; } }
    public float HoverTime { get { return m_timeHovering; } }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Flight(PlayerController player) { HandleFlightCollider(player.specRigidbody, specRigidbody, new CollisionData()); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Enter(PlayerController player) { HandleTriggerEntered(player.specRigidbody, specRigidbody, new CollisionData()); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Exit(PlayerController player) { HandleTriggerExited(player.specRigidbody, specRigidbody); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Remain(PlayerController player) { HandleTriggerRemain(player.specRigidbody, specRigidbody, new CollisionData()); }
}
public sealed class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public enum LevelOverrideState { NONE, END_TIMES, FOYER }
    public static GameManager Instance;
    public static bool PVP_ENABLED;
    public static int saves;
    public static GlobalDungeonData.ValidTilesets savedTileset;
    public GameType CurrentGameType;
    public LevelOverrideState CurrentLevelOverrideState;
    public bool IsLoadingLevel, InTutorial;
    public Dungeon Dungeon = new Dungeon();
    public PlatformInterface platformInterface = new PlatformInterface();
    public CameraController MainCameraController = new CameraController();
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public int customLoads, nextLoads, menuLoads;
    public string loadedScene;
    public float nextDelay, menuDelay;
    public bool menuUnload, menuMain;
    public PlayerController GetOtherPlayer(PlayerController player) { return player == PrimaryPlayer ? SecondaryPlayer : PrimaryPlayer; }
    public void LoadCustomLevel(string scene) { customLoads++; loadedScene = scene; }
    public void DelayedLoadNextLevel(float delay) { nextLoads++; nextDelay = delay; }
    public void DelayedLoadCharacterSelect(float delay, bool unloadGameData, bool doMainMenu)
    { menuLoads++; menuDelay = delay; menuUnload = unloadGameData; menuMain = doMainMenu; }
    public static void DoMidgameSave(GlobalDungeonData.ValidTilesets tileset) { saves++; savedTileset = tileset; }
    public static void BroadcastRoomTalkDoerFsmEvent(string name) { }
}
public sealed class CameraController
{
    public Transform transform = new Transform();
    public float CurrentZOffset;
    public bool PointIsVisible(Vector2 point) { return true; }
    public void ForceToPlayerPosition(PlayerController player, Vector3 point) { }
}
public sealed class PlatformInterface { public void AchievementUnlock(Achievement achievement) { } }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int pitStats;
    public void RegisterStatChange(TrackedStats stat, float amount) { pitStats += (int)amount; }
}
public sealed class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public int fades;
    public void FadeToBlack(float duration, bool reverse = false, float delay = 0f) { fades++; }
}
public sealed class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public int hides, lowerToggles;
    public void HideCoreUI(string reason) { hides++; }
    public void ToggleLowerPanels(bool targetVisible, bool permanent, string reason) { lowerToggles++; }
}
public static class AkSoundEngine
{
    public static int stops;
    public static void PostEvent(string name, GameObject source) { stops++; }
}
