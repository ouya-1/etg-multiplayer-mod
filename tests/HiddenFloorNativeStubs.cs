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
        public static implicit operator bool(Object value) { return value != null; }
    }
    public sealed class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public bool activeSelf;
        public tk2dBaseSprite effectSprite;
        public void SetActive(bool value) { activeSelf = value; }
        public T GetComponent<T>() where T : class { return effectSprite as T; }
    }
    public sealed class Transform : Object { public Vector3 position; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static float Distance(Vector2 left, Vector2 right)
        { return (float)Math.Sqrt((left.x - right.x) * (left.x - right.x) + (left.y - right.y) * (left.y - right.y)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public static class FixtureVectors
    {
        public static Vector2 PositionVector2(this Transform value) { return value.position.XY(); }
        public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 ToVector3ZisY(this Vector2 value) { return new Vector3(value.x, value.y, value.y); }
        public static Vector3 WithX(this Vector3 value, float horizontal) { value.x = horizontal; return value; }
        public static Vector3 WithY(this Vector3 value, float vertical) { value.y = vertical; return value; }
    }
    public sealed class Material
    {
        public object shader;
        public float holeSize;
        public void SetFloat(string property, float value) { holeSize = value; }
    }
    public sealed class Renderer { public Material material = new Material(); }
    public static class Mathf
    { public static float Lerp(float start, float end, float amount) { return start + (end - start) * Math.Min(1f, Math.Max(0f, amount)); } }
    public sealed class WaitForSeconds { public float seconds; public WaitForSeconds(float value) { seconds = value; } }
    public sealed class Coroutine { }
    public static class Debug { public static void Log(object value) { } }
}

namespace HutongGames.PlayMaker { public sealed class FsmBool { public bool Value; } }
namespace Dungeonator
{
    public sealed class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public RoomHandler TargetPitfallRoom;
        public Action OnTargetPitfallRoom;
    }
    public sealed class RoomArea
    {
        public IntVector2 basePosition;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        public PrototypeDungeonRoom.RoomSpecialSubCategory PrototypeRoomSpecialSubcategory;
    }
    public sealed class Dungeon { public TileIndices tileIndices = new TileIndices(); }
    public sealed class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
}
public struct IntVector2 { public int x, y; }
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
public static class BraveTime { public static float DeltaTime = 0.25f; }
public static class ShaderCache { public static object Acquire(string name) { return name; } }
public sealed class CollisionData { }
public sealed class SpeculativeRigidbody : UnityEngine.Object
{
    public delegate void OnTriggerDelegate(SpeculativeRigidbody body, SpeculativeRigidbody source, CollisionData collision);
    public OnTriggerDelegate OnEnterTrigger;
    public PlayerController player;
    public Vector2 Velocity = new Vector2(3f, 4f), MaxVelocity = new Vector2(8f, 8f);
    public bool CapVelocity;
    public T GetComponent<T>() where T : class { return player as T; }
}
public sealed class HealthHaver
{
    public float health = 6f;
    public bool IsVulnerable = true;
    public int flashEnds, damageCalls;
    public void EndFlashEffects() { flashEnds++; }
    public void FixturePitDamage() { damageCalls++; health -= 0.5f; }
}
public sealed class tk2dBaseSprite
{
    public Transform transform = new Transform();
    public Renderer renderer = new Renderer();
    public object attachParent = new object();
    public bool IsPerpendicular = true, usesOverrideMaterial;
    public float HeightOffGround;
    public int depthUpdates;
    public void UpdateZDepth() { depthUpdates++; }
}
public sealed class tk2dSpriteAnimator
{
    public string CurrentClip = "open";
    public bool playing;
    public bool IsPlaying(string clip) { return playing && clip == CurrentClip; }
}
public sealed class InteractableLock
{
    public bool IsLocked;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
}
public class BraveBehaviour : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public HealthHaver healthHaver = new HealthHaver();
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
            if (++steps > 100) throw new InvalidOperationException("Fixture coroutine exceeded finite step budget.");
            foreach (IEnumerator routine in routines.ToArray())
                if (!routine.MoveNext()) { routines.Remove(routine); ((IDisposable)routine).Dispose(); }
        }
    }
}
public class PlayerActor : BraveBehaviour
{
    protected bool m_isFalling;
    public int baseFallCalls;
    public bool IsFalling { get { return m_isFalling; } }
    protected virtual void Fall() { baseFallCalls++; m_isFalling = true; }
}
public partial class PlayerController : PlayerActor
{
    private enum DodgeRollState { OnGround, InAir }
    private DodgeRollState m_dodgeRollState;
    private PlayerInputState m_inputState;
    private string m_cachedLevelToLoadOnPitfall;
    public string LevelToLoadOnPitfall;
    public bool IsDodgeRolling, DodgeRollIsBlink, IsFlying, IsGhost, IsVisible = true;
    public RoomHandler CurrentRoom = new RoomHandler();
    public Action OnPitfall;
    public int effects, fixturePitReturns, fixtureRoomTransfers, fixtureFallRoutines;
    public GameObject lastEffect;
    public Vector3 SpriteBottomCenter { get { return transform.position; } }
    public PlayerInputState CurrentInputState { get { return m_inputState; } set { m_inputState = value; } }
    public string CachedDestination { get { return m_cachedLevelToLoadOnPitfall; } }
    public PlayerController() { specRigidbody.player = this; }
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset)
    { effects++; lastEffect = new GameObject { effectSprite = new tk2dBaseSprite() }; return lastEffect; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ExerciseFall() { Fall(); }
    public void SetAlreadyFalling(bool value) { m_isFalling = value; }
    private IEnumerator FallDownCR()
    {
        fixtureFallRoutines++;
        yield return null;
        if (!string.IsNullOrEmpty(m_cachedLevelToLoadOnPitfall))
        {
            if (m_cachedLevelToLoadOnPitfall != "midgamesave") GameManager.Instance.LoadCustomLevel(m_cachedLevelToLoadOnPitfall);
        }
        else if (CurrentRoom.TargetPitfallRoom != null)
        {
            RoomHandler source = CurrentRoom;
            CurrentRoom = source.TargetPitfallRoom; fixtureRoomTransfers++;
            if (source.OnTargetPitfallRoom != null) source.OnTargetPitfallRoom();
        }
        else
        {
            healthHaver.FixturePitDamage(); fixturePitReturns++;
        }
        CurrentInputState = PlayerInputState.AllInput;
        healthHaver.IsVulnerable = true; m_isFalling = false;
    }
}
public partial class HellDragZoneController : BraveBehaviour
{
    public HellDragZoneController(bool? cryo, bool active)
    {
        HoleObject = new GameObject(); HellDragVFX = new GameObject(); HoleMaterial = new Material();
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
    public enum LevelOverrideState { NONE, END_TIMES }
    public static GameManager Instance;
    public static int saves;
    public static GlobalDungeonData.ValidTilesets savedTileset;
    public GameType CurrentGameType;
    public LevelOverrideState CurrentLevelOverrideState;
    public bool IsLoadingLevel, InTutorial;
    public Dungeon Dungeon = new Dungeon();
    public PlatformInterface platformInterface = new PlatformInterface();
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
