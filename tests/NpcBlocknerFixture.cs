using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private byte ApplyBigShotgunRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Big Shotgun requests are outside the Blockner fixture."); }
        private void CompleteBigShotgun(uint transaction, byte status)
        { throw new NotSupportedException("Big Shotgun completion is outside the Blockner fixture."); }
        // Other channels share the Environment queue and receive prefix, but no Blockner case should dispatch them.
        private sealed class CrestOfferingTransaction { }
        private void RejectCrestOffering(CrestOfferingTransaction transaction) { throw Outside(); }
        private void BeginCrestOffering(CrestOfferingTransaction transaction, int slot) { throw Outside(); }
        private byte ApplyHangingInteractionRequest(byte[] packet, int slot) { throw Outside(); }
        private void HandleRatMazeInput(byte[] packet, Peer connection) { throw Outside(); }
        private void HandleRatMazeState(byte[] packet) { throw Outside(); }
        private void HandleRatBossRoomPacket(byte[] packet) { throw Outside(); }
        private byte ApplyRatTrapdoorRequest(object message) { throw Outside(); }
        private void HandleRatTrapdoorState(object message) { throw Outside(); }
        private void TickNpcTutorial() { }
    }
}

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        internal static readonly List<GameObject> pendingDestroy = new List<GameObject>();
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second)
        { return (!(bool)first && !(bool)second) || ReferenceEquals(first, second); }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(GameObject value) { pendingDestroy.Add(value); }
        public static T[] FindObjectsOfType<T>() where T : Behaviour
        { return StaticReferenceManager.AllNpcs.OfType<T>().Where(value => value && value.gameObject.activeInHierarchy).ToArray(); }
        internal static void FlushDestroy()
        {
            foreach (GameObject target in pendingDestroy)
            {
                target.destroyed = true;
                foreach (Component component in target.components) component.destroyed = true;
            }
            pendingDestroy.Clear();
        }
    }
    public class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        public bool activeInHierarchy = true;
        public GameObject gameObject { get { return this; } }
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponents<T>() { return components.OfType<T>().ToArray(); }
        public T GetInterface<T>() where T : class { return GetComponent<T>(); }
        public T[] GetInterfacesInChildren<T>() { return GetComponents<T>(); }
        public void Add(Component value) { value.gameObject = this; components.Add(value); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public string name;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() { return gameObject.GetComponents<T>(); }
    }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour { }
    public class Transform { public Vector3 position; public Transform parent; public Transform transform { get { return this; } } }
    public class Renderer : Behaviour { }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Vector2 normalized { get { float length = (float)Math.Sqrt(sqrMagnitude); return length == 0f ? zero : this / length; } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator /(Vector2 value, float divisor) { return new Vector2(value.x / divisor, value.y / divisor); }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
        public static float Distance(Vector2 first, Vector2 second)
        { Vector2 delta = first - second; return (float)Math.Sqrt(delta.x * delta.x + delta.y * delta.y); }
        public IntVector2 ToIntVector2(VectorConversions conversion = VectorConversions.Floor) { return new IntVector2((int)x, (int)y); }
        public Vector3 ToVector3ZUp(float depth = 0f) { return new Vector3(x, y, depth); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public Vector2 XY() { return this; }
        public IntVector2 IntXY(VectorConversions conversion) { return new IntVector2((int)x, (int)y); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.GetRoomFromPosition(new IntVector2((int)x, (int)y)); }
    }
    public struct Rect
    {
        public Rect(float horizontal, float vertical, float width, float height) { }
        public bool Contains(Vector2 point) { return true; }
    }
    public static class Time { public static float unscaledTime, deltaTime; }
    public static class Random { public static float value { get { return 0f; } } }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
    }
    public static class Debug
    {
        public static void LogError(string text) { throw new InvalidOperationException(text); }
        public static void LogWarningFormat(string format, params object[] values) { Console.WriteLine(format, values); }
    }
}

public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) { return new IntVector2(first.x + second.x, first.y + second.y); }
    public static implicit operator Vector2(IntVector2 value) { return new Vector2(value.x, value.y); }
    public Vector2 ToCenterVector2() { return new Vector2(x + 0.5f, y + 0.5f); }
}
public enum ColliderType { HitBox }
public class Body : Behaviour
{
    public Vector2 Offset, Velocity;
    public bool CollideWithOthers = true;
    public Vector2 UnitBottomLeft { get { return (Vector2)transform.position + Offset; } }
    public Vector2 UnitCenter { get { return UnitBottomLeft + new Vector2(0.5f, 0.5f); } }
    public Vector2 GetUnitCenter(ColliderType kind) { return UnitCenter; }
    public void Initialize() { }
    public void Reinitialize() { }
}
public class AnimatorModel { public float FacingDirection; public bool LockFacingDirection; }
public class SpriteModel { public Vector2 WorldCenter; }
public partial class BraveBehaviour : MonoBehaviour
{
    public Body specRigidbody;
    public Renderer renderer;
    public AnimatorModel aiAnimator = new AnimatorModel();
    public SpriteModel sprite = new SpriteModel();
    public GameObject shadow;
    public Behaviour ultraFortunesFavor;
    public PlayMakerFSM[] playmakerFsms { get { return GetComponents<PlayMakerFSM>(); } }
    protected virtual void OnDestroy() { }
}
public partial class TalkDoerLite : BraveBehaviour, IPlayerInteractable
{
    public enum TalkingState { Conversation, Passive }
    public RoomHandler ParentRoom;
    private RoomHandler m_parentRoom { get { return ParentRoom; } }
    public AIActor HostileObject;
    private PlayerController m_talkingPlayer;
    private bool m_hasPlayerLocked;
    public PlayerController CompletedTalkingPlayer;
    public TalkingState State;
    public bool ShowOutlines, IsTalking, SuppressReinteractDelay, ForceNonInteractable, SuppressClear, SuppressRoomEnterExitEvents;
    public float conversationBreakRadius = 10f;
    public Transform speakPoint = new Transform();
    public int GhostCalls, SuccessSpeechCalls, FirstSpeechCalls, CloseCalls;
    private void UpdateOutlines() { }
    public void CloseTextBox(bool overrideZombieBoxes = false) { CloseCalls++; }
    public void ConvertToGhost() { GhostCalls++; }
}
public class PathMover : BraveBehaviour { public bool Paused = true; public object Path; public int PathStartNode; public RoomHandler RoomHandler; }
public partial class PlayerController : BraveBehaviour
{
    private OverridableBool m_disableInput = new OverridableBool(false);
    private PlayerInputState m_inputState = PlayerInputState.AllInput;
    public TalkDoerLite TalkPartner;
    public bool IsTalking, IsFalling, IsStealthed;
    public RoomHandler CurrentRoom;
    public int Warps, LockCalls;
    public PlayableCharacters characterIdentity;
    public bool CharacterUsesRandomGuns;
    public readonly HashSet<string> Input = new HashSet<string>();
    public void WarpToPoint(Vector2 point, bool useDefaultPoof) { transform.position = point; Warps++; }
    public bool Locked { get { return m_disableInput.Value; } }
    public void SetInputOverride(string reason) { m_disableInput.AddOverride(reason); Input.Add(reason); LockCalls++; }
    public void ClearInputOverride(string reason) { m_disableInput.RemoveOverride(reason); Input.Remove(reason); }
}
public enum PlayableCharacters { Pilot, Robot, Bullet, Eevee }
public static class BraveTime { public static float DeltaTime { get { return Time.deltaTime; } } }
public static class BraveMathCollege
{
    public static bool AABBContains(Vector2 minimum, Vector2 maximum, Vector2 point)
    { return point.x >= minimum.x && point.y >= minimum.y && point.x <= maximum.x && point.y <= maximum.y; }
    public static Vector2 ClosestPointOnRectangle(Vector2 point, Vector2 minimum, Vector2 size) { return point; }
}
public class CameraController
{
    public Transform transform = new Transform(); public Vector3 OverridePosition;
    public bool Manual; public int Calls;
    public void SetManualControl(bool manualControl) { Manual = manualControl; Calls++; }
    public static Vector2 CameraToWorld(float horizontal, float vertical) { return new Vector2(horizontal, vertical); }
}
public class Pixelator
{
    public static Pixelator Instance = new Pixelator(); public bool DoFinalNonFadedLayer;
    public int Lerps;
    public void LerpToLetterbox(float amount, float seconds) { Lerps++; }
    public void ProcessOcclusionChange(IntVector2 position, float amount, RoomHandler room, bool useFloodFill) { }
    public void ProcessRoomAdditionalExits(IntVector2 position, RoomHandler room, bool useFloodFill) { }
}
public class PauseMenuController
{
    public void ForceHideMetaCurrencyPanel() { }
    public void ForceRevealMetaCurrencyPanel() { }
}
public class Minimap { public static Minimap Instance = new Minimap(); public bool TemporarilyPreventMinimap; }
public static class TextBoxManager { public static void ClearTextBox(Transform point) { } }
public class GameUIRoot : UnityEngine.Object
{
    private OverridableBool CoreUIHidden = new OverridableBool(false);
    private OverridableBool ForceLowerPanelsInvisibleOverride = new OverridableBool(false);
    public bool CoreHidden { get { return CoreUIHidden.Value; } }
    public bool LowerHidden { get { return ForceLowerPanelsInvisibleOverride.Value; } }
    public int Calls;
    public bool MetalGearActive;
    public static GameUIRoot Instance = new GameUIRoot();
    public LevelName levelNameUI = new LevelName(); public BossBar bossController = new BossBar();
    public GameObject PauseMenuPanel = new GameObject();
    public class LevelName { public void BanishLevelNameText() { } }
    public class BossBar { public void ForceUpdateBossHealth(float current, float maximum, string name) { } }
    public void InitializeConversationPortrait(PlayerController player) { Calls++; }
    public void ToggleLowerPanels(bool targetVisible, bool permanent, string reason)
    { Calls++; ForceLowerPanelsInvisibleOverride.SetOverride(reason, !targetVisible); }
    public void HideCoreUI(string reason) { Calls++; CoreUIHidden.AddOverride(reason); }
    public void ShowCoreUI(string reason) { Calls++; CoreUIHidden.RemoveOverride(reason); }
}
public static class StringTableManager { public static string GetEnemiesString(string key) { return key; } }
public static class StaticReferenceManager { public static List<TalkDoerLite> AllNpcs = new List<TalkDoerLite>(); }
public class DungeonFloorMusicController
{
    public enum DungeonMusicState { ACTIVE_SIDE_A, ACTIVE_SIDE_B }
    public DungeonMusicState CurrentState; public bool MusicOverridden;
    public void SwitchToBossMusic(string cue, GameObject owner) { }
    public void NotifyRoomSuddenlyHasEnemies(RoomHandler room) { }
    public void NotifyCurrentRoomEnemiesCleared() { }
    public void NotifyEnteredNewRoom(RoomHandler room) { }
}
public partial class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public enum LevelOverrideState { NONE, FOYER, TUTORIAL, END_TIMES }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool IsTurboMode;
    public PlayerController PrimaryPlayer;
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public GameType CurrentGameType;
    public LevelOverrideState CurrentLevelOverrideState;
    public bool InTutorial, IsLoadingLevel, IsFoyer;
    public GameLevelDefinition LoadedLevel = new GameLevelDefinition { dungeonSceneName = "tt_mines" };
    public GameLevelDefinition GetLastLoadedLevelDefinition() { return LoadedLevel; }
    public Dungeon Dungeon = new Dungeon();
    public CameraController MainCameraController = new CameraController();
    public DungeonFloorMusicController DungeonMusicController = new DungeonFloorMusicController();
}
public class GameLevelDefinition { public string dungeonSceneName; }
namespace Dungeonator
{
    public class Dungeon
    {
        public static bool IsGenerating;
        public DungeonData data = new DungeonData();
        public List<RoomHandler> Rooms { get { return data.rooms; } }
        public RoomHandler GetRoomFromPosition(IntVector2 position)
        { return Rooms.FirstOrDefault(room => position.x >= room.area.basePosition.x && position.x < room.area.basePosition.x + 50); }
    }
    public class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
}
public class GameStatsManager
{
    public static GameStatsManager Instance;
    public readonly HashSet<GungeonFlags> Flags = new HashSet<GungeonFlags>();
    public Hunt huntProgress = new Hunt(); public int FlagWrites, Kills;
    public class Hunt { public void ProcessKill(AIActor actor) { } }
    public bool GetFlag(GungeonFlags flag) { return Flags.Contains(flag); }
    public void SetFlag(GungeonFlags flag, bool value) { FlagWrites++; if (value) Flags.Add(flag); else Flags.Remove(flag); }
    public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags flag, bool value) { }
    public void RegisterStatChange(TrackedStats stat, float amount) { Kills += (int)amount; }
    public int QueryRoomEncountered(string room) { return 3; }
}
public class BehaviourSpeculator : UnityEngine.Object { public void InterruptAndDisable() { } }
public class HealthModel : UnityEngine.Object
{
    public bool IsBoss, IsAlive = true;
    public void EndBossState(bool triggerKillCam) { }
}
public class GenericIntroDoer : Behaviour { public void TriggerSequence(PlayerController player) { throw new NotSupportedException("Asset has no GenericIntroDoer"); } }
public class DungeonPlaceableBehaviour : BraveBehaviour
{
    public GameObject InstantiateObjectOnlyActors(RoomHandler room, IntVector2 location) { return null; }
    public GameObject InstantiateObject(RoomHandler room, IntVector2 location) { return null; }
}
public partial class AIActor : DungeonPlaceableBehaviour
{
    public string EnemyGuid;
    public RoomHandler parentRoom;
    public bool HasBeenEngaged, HasDonePlayerEnterCheck, IgnoreForRoomClear, IsTransmogrified, SetsFlagOnDeath;
    public bool SetsCharacterSpecificFlagOnDeath;
    public CharacterSpecificGungeonFlags CharacterSpecificFlagToSetOnDeath;
    public GungeonFlags FlagToSetOnDeath;
    private bool m_hasGivenRewards;
    public Action OnHandleRewards;
    public BehaviourSpeculator behaviorSpeculator = new BehaviourSpeculator();
    public HealthModel healthHaver = new HealthModel();
    public static AIActor Spawn(AIActor prefab, IntVector2 position, RoomHandler room)
    {
        AIActor actor = FixtureObjects.Actor(prefab.EnemyGuid, room, position);
        room.activeEnemies.Add(actor);
        EtgMultiplayer.EtgMultiplayerPlugin.FixtureRegisterActor(actor);
        return actor;
    }
    private void HandleLootPinata(int additionalMetas) { }
}
public static class EnemyDatabase
{
    public const string Boss = "bb73eeeb9e584fbeaf35877ec176de28", Knight = "ec8ea75b557d4e7b8ceeaacdf6f8238c";
    public static AIActor GetOrLoadByGuid(string guid) { return new AIActor { EnemyGuid = guid }; }
}
public static class GlobalEnemyGuids { public const string GripMaster = "unused"; }
public interface IEventTriggerable { }
public interface IPlayerInteractable { }
public class Pathfinder
{
    public static bool HasInstance { get { return false; } }
    public static Pathfinder Instance;
    public void TryRecalculateRoomClearances(RoomHandler room) { }
}
public class DungeonDoorController : Behaviour
{
    public enum DungeonDoorMode { Ordinary, BOSS_DOOR_ONLY_UNSEALS, FINAL_BOSS_DOOR }
    public DungeonDoorMode Mode;
}
public class RuntimeExitDefinition
{
    public DungeonDoorController linkedDoor;
    public RoomHandler downstreamRoom;
    public IntVector2 GetUpstreamNearDoorPosition() { return new IntVector2(210, 105); }
    public IntVector2 GetDownstreamNearDoorPosition() { return new IntVector2(121, 105); }
}
public class DungeonPlaceable
{
    public GameObject InstantiateObject(RoomHandler room, IntVector2 location, bool onlyActors) { return null; }
}
public class PrototypePlacedObjectData
{
    public float spawnChance = 1f;
    public DungeonPlaceable placeableContents;
    public DungeonPlaceableBehaviour nonenemyBehaviour;
    public string enemyBehaviourGuid;
    public int xMPxOffset, yMPxOffset, assignedPathIDx = -1, assignedPathStartNode;
    public List<int> linkedTriggerAreaIDs;
}
public class PrototypeRoomObjectLayer
{
    public RoomEventTriggerCondition reinforcementTriggerCondition;
    public bool layerIsReinforcementLayer = true, shuffle, randomize, suppressPlayerChecks;
    public int numberTimesEncounteredRequired; public float probability = 1f;
    public List<PrototypePlacedObjectData> placedObjects = new List<PrototypePlacedObjectData>();
    public List<Vector2> placedObjectBasePositions = new List<Vector2>();
}
public class PrototypeDungeonRoom
{
    public enum RoomCategory { NORMAL, BOSS, EXIT }
    public string GUID = "BlocknerFixtureRoom";
    public List<PrototypeRoomObjectLayer> additionalObjectLayers = new List<PrototypeRoomObjectLayer>();
    public List<PrototypePlacedObjectData> placedObjects = new List<PrototypePlacedObjectData>();
    public List<Vector2> placedObjectPositions = new List<Vector2>();
    public List<RoomEventDefinition> roomEvents = new List<RoomEventDefinition>();
    public List<object> paths = new List<object>();
}
public class RoomEventDefinition { public RoomEventTriggerCondition condition; public RoomEventTriggerAction action; }
public enum RoomEventTriggerCondition { ON_ENTER_WITH_ENEMIES, ON_ENEMIES_CLEARED, NPC_TRIGGER_A = 60 }
public enum RoomEventTriggerAction { SEAL_ROOM, UNSEAL_ROOM }
namespace Dungeonator
{
    public class RoomArea
    {
        public IntVector2 basePosition;
        public Vector2 UnitBottomLeft { get { return basePosition; } }
        public Vector2 UnitCenter { get { return UnitBottomLeft + new Vector2(25, 25); } }
        public string PrototypeRoomName = "ManfredsRivalRoom01";
        public bool IsProceduralRoom;
        public object proceduralCells;
        public PrototypeDungeonRoom prototypeRoom;
        public PrototypeDungeonRoom runtimePrototypeData = new PrototypeDungeonRoom();
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.BOSS;
    }
    public partial class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public enum VisibilityStatus { OBSCURED, VISITED, REOBSCURED }
        public enum NPCSealState { SealNone, SealAll, SealNext, SealPrior }
        public RoomArea area = new RoomArea(); public bool IsSealed, m_hasGivenReward, PreventStandardRoomReward;
        public VisibilityStatus visibility = VisibilityStatus.VISITED; public NPCSealState npcSealState;
        public List<AIActor> activeEnemies = new List<AIActor>();
        public List<PrototypeRoomObjectLayer> remainingReinforcementLayers = new List<PrototypeRoomObjectLayer>();
        public List<TalkDoerLite> Npcs = new List<TalkDoerLite>();
        public List<RoomHandler> DarkSoulsRoomResetDependencies;
        public Action OnDarkSoulsReset;
        public Func<bool> PreEnemiesCleared;
        public List<TriggerArea> eventTriggerAreas = new List<TriggerArea>();
        public Dictionary<int, TriggerArea> eventTriggerMap;
        public List<Zone> bossTriggerZones; public List<Door> connectedDoors = new List<Door>();
        public List<IPlayerInteractable> interactableObjects = new List<IPlayerInteractable>();
        public Transform hierarchyParent = new Transform();
        private float m_activeDifficultyModifier = 1f;
        private int numberOfTimedWavesOnDeck;
        public int PlacementCalls, Clears;
        public int distanceFromEntrance, PlayerEntries;
        public bool FixtureRemoteEntry;
        public delegate void OnEnteredEventHandler(PlayerController player);
        public event OnEnteredEventHandler Entered;
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public RuntimeExitDefinition Entrance;
        public RuntimeExitDefinition GetExitDefinitionForConnectedRoom(RoomHandler room) { return Entrance; }
        public class TriggerArea { public List<IEventTriggerable> events = new List<IEventTriggerable>(); public void AddGameObject(GameObject target) { } }
        public class Zone { public bool HasTriggered; }
        public class Door { public void Close() { } }
        public void SealRoom() { IsSealed = true; }
        public void UnsealRoom() { IsSealed = false; }
        public void HandleRoomAction(RoomEventTriggerAction action) { if (action == RoomEventTriggerAction.SEAL_ROOM) SealRoom(); else UnsealRoom(); }
        public bool HasActiveEnemies(ActiveEnemyType kind) { return activeEnemies.Any(actor => actor && !actor.IgnoreForRoomClear); }
        private bool SpawnSequentialReinforcementWaves() { return false; }
        private void CheckEnemyHPPercentageEvents() { }
        private void DeregisterAutoAimTarget(AIActor actor) { }
        private void OnEnemiesCleared() { Clears++; m_hasGivenReward = true; }
        private void ResetEnemyHPPercentage() { }
        private void MakeRoomMoreDifficult(float factor, List<GameObject> objects) { throw new NotSupportedException("No difficulty override in bound room"); }
        public void DeregisterInteractable(IPlayerInteractable value) { }
        public void HandleFields(PrototypePlacedObjectData data, GameObject target) { }
        private List<GameObject> PlaceObjectsFromLayer(List<PrototypePlacedObjectData> objects, PrototypeRoomObjectLayer layer,
            List<Vector2> positions, object parent, bool reinforcement, bool shuffle, bool randomize,
            bool suppressChecks, bool disableDrops, int objectIndex, int objectCount)
        {
            PlacementCalls++;
            return objects.Select((entry, index) => AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(entry.enemyBehaviourGuid),
                (area.UnitBottomLeft + positions[index]).ToIntVector2(), this).gameObject).ToList();
        }
    }
}

namespace HutongGames.PlayMaker
{
    public class FsmBool { public bool Value; public static implicit operator FsmBool(bool value) { return new FsmBool { Value = value }; } }
    public class FsmFloat { public float Value; public static implicit operator FsmFloat(float value) { return new FsmFloat { Value = value }; } }
    public class FsmString
    {
        public string Value; public bool UseVariable;
        public static implicit operator FsmString(string value) { return new FsmString { Value = value }; }
    }
    public class FsmGameObject { public GameObject Value; public bool UseVariable; }
    public class FsmOwnerDefault { public int OwnerOption; public FsmGameObject GameObject = new FsmGameObject(); }
    public class FsmEvent
    {
        public string Name; public FsmEvent(string name) { Name = name; }
        public static implicit operator FsmEvent(string value) { return new FsmEvent(value); }
    }
    public interface INonFinishingState { }
    public class FsmVariables
    {
        private readonly Dictionary<string, FsmBool> bools = new Dictionary<string, FsmBool>();
        private readonly Dictionary<string, FsmString> strings = new Dictionary<string, FsmString>();
        public FsmBool FindFsmBool(string name) { if (!bools.ContainsKey(name)) bools[name] = false; return bools[name]; }
        public FsmString GetFsmString(string name) { if (!strings.ContainsKey(name)) strings[name] = "modeBegin"; return strings[name]; }
    }
    public class FsmStateAction
    {
        public Fsm Fsm; public FsmState State; public bool Finished, Active;
        public GameObject Owner { get { return Fsm.Owner; } }
        public virtual void OnEnter() { }
        public virtual void OnUpdate() { }
        public virtual void OnExit() { }
        public virtual void Reset() { }
        public virtual string ErrorCheck() { return ""; }
        public void Finish() { Finished = true; Active = false; }
    }
    public class FsmState
    {
        public string Name, Next;
        public FsmStateAction[] Actions;
        public bool Sequence;
    }
    public class Fsm
    {
        public string Name = "ManfredRival";
        public GameObject Owner;
        public bool Started = true, RestartOnEnable = true, SuppressGlobalTransitions, Finished;
        public bool Active { get { return Owner.activeInHierarchy && Started; } }
        public FsmState ActiveState, PreviousActiveState;
        public FsmVariables Variables = new FsmVariables();
        private int actionCursor;
        public readonly Dictionary<string, FsmState> States = new Dictionary<string, FsmState>();
        public readonly List<string> Entries = new List<string>();
        public GameObject GetOwnerDefaultTarget(FsmOwnerDefault value) { return Owner; }
        public FsmEvent GetEvent(string name) { return name; }
        public void SetRoomActive(bool active)
        {
            Owner.activeInHierarchy = active;
            Finished = !active;
            if (!active && RestartOnEnable) Started = false;
            if (active && !Started) { Started = true; SetState("Idle"); }
        }
        public void SetState(string name)
        {
            if (ActiveState != null) foreach (FsmStateAction action in ActiveState.Actions) action.OnExit();
            PreviousActiveState = ActiveState; ActiveState = States[name]; Entries.Add(name);
            FsmState entered = ActiveState;
            foreach (FsmStateAction action in entered.Actions) { action.Fsm = this; action.State = entered; action.Finished = false; action.Active = true; }
            actionCursor = 0;
            foreach (FsmStateAction action in entered.Actions)
            {
                action.OnEnter();
                if (!ReferenceEquals(ActiveState, entered)) break;
                if (entered.Sequence) break;
            }
        }
        public void Event(FsmEvent value) { if (value != null) Event(value.Name); }
        public void Event(string value)
        {
            if (!Active) return;
            string state = ActiveState.Name;
            if (value == "RESTART") SetState("Idle");
            else if (value == "modeSuccessWithoutShield") SetState("Success Speech Shiledless");
            else if (state == "have we already talked" && value == "yes") SetState("Wait For Player Approach");
            else if (state == "have we already talked" && value == "didWin") SetState("Success Speech Shiledless");
            else if (state == "have we already talked" && value == "FINISHED") SetState("Wait for Player to Enter");
            else if (state == "Wait for Player to Enter" && value == "playerEnteredRoom") SetState("First Speech");
            else if (value == "responseReady")
            {
                if (state == "Ready for Challenge?") SetState("Ready");
                else if (state == "Ready") SetState("Ready 2");
                else if (state == "Ready 2") SetState("Look Behind You");
            }
            else if (state == "Wait For Player Approach" && (value == "playerInteract" || value == "onAreaEntered")) SetState("Teleport to Center");
            else if (state == "Wait For Fight End" && value == "roomCleared") SetState("Success");
            else if (state == "Wait For Fight End" && value == "resetRoomLikeDarkSouls") SetState("Reset Room");
            else if ((state == "Idle" || state == "First Speech") && value == "playerInteract") SetState(Variables.GetFsmString("currentMode").Value == "modeSuccessWithoutShield" ? "Success Speech Shiledless" : "Ready for Challenge?");
        }
        public void Step(float delta)
        {
            if (!Active) return;
            Time.deltaTime = delta;
            FsmState state = ActiveState;
            if (state.Sequence)
            {
                if (actionCursor < state.Actions.Length && !state.Actions[actionCursor].Finished)
                    state.Actions[actionCursor].OnUpdate();
                while (actionCursor < state.Actions.Length && state.Actions[actionCursor].Finished)
                {
                    actionCursor++;
                    if (actionCursor < state.Actions.Length) state.Actions[actionCursor].OnEnter();
                    if (!ReferenceEquals(ActiveState, state)) return;
                }
                if (actionCursor == state.Actions.Length && state.Next != null) SetState(state.Next);
                return;
            }
            foreach (FsmStateAction action in state.Actions)
            {
                if (!action.Finished) action.OnUpdate();
                if (!ReferenceEquals(ActiveState, state)) return;
            }
            if (state.Next != null && state.Actions.All(action => action.Finished)) SetState(state.Next);
        }
    }
    public static class FsmTime { public static float RealtimeSinceStartup { get { return Time.unscaledTime; } } }
}
public class PlayMakerFSM : Behaviour
{
    public Fsm Fsm;
    public string FsmName { get { return Fsm.Name; } }
    public FsmVariables FsmVariables { get { return Fsm.Variables; } }
    public void SendEvent(string name) { Fsm.Event(name); }
}
public static class BravePlayMakerUtility
{
    public static string CheckCurrentModeVariable(Fsm fsm) { return ""; }
    public static string CheckEventExists(Fsm fsm, string name) { return ""; }
    public static string CheckGlobalTransitionExists(Fsm fsm, string name) { return ""; }
    public static bool AllOthersAreFinished(FsmStateAction current)
    { return current.State.Actions.All(action => ReferenceEquals(action, current) || action.Finished); }
}
namespace HutongGames.PlayMaker.Actions
{
    public class DialogueBox : FsmStateAction
    {
        public TalkDoerLite AlternativeTalker;
        private float remaining;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void OnEnter()
        {
            remaining = State.Name == "Look Behind You" ? 3f : State.Name == "Final Notice" ? 2f : 0.5f;
            if (State.Name == "Success Speech Shiledless") Owner.GetComponent<TalkDoerLite>().SuccessSpeechCalls++;
            if (State.Name == "First Speech") Owner.GetComponent<TalkDoerLite>().FirstSpeechCalls++;
        }
        public override void OnUpdate() { remaining -= Time.deltaTime; if (remaining <= 0f) Finish(); }
    }
    public class SendMessage : FsmStateAction
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public override void OnEnter() { Finish(); }
    }
    public class ResumeGlobalTransitions : FsmStateAction
    { public override void OnEnter() { Fsm.SuppressGlobalTransitions = false; Finish(); } }
}

public static class FixtureObjects
{
    public static T Body<T>() where T : BraveBehaviour, new()
    {
        GameObject target = new GameObject(); T value = new T(); target.Add(value);
        value.specRigidbody = new Body(); target.Add(value.specRigidbody);
        value.renderer = new Renderer(); target.Add(value.renderer);
        return value;
    }
    public static AIActor Actor(string guid, RoomHandler room, Vector2 position)
    {
        AIActor actor = Body<AIActor>(); actor.EnemyGuid = guid; actor.parentRoom = room; actor.transform.position = position;
        actor.SetsFlagOnDeath = guid == EnemyDatabase.Boss;
        actor.FlagToSetOnDeath = GungeonFlags.TUTORIAL_KILLED_MANFREDS_RIVAL;
        actor.healthHaver.IsBoss = actor.SetsFlagOnDeath;
        return actor;
    }
    public static TalkDoerLite Npc(RoomHandler room, bool firstEntry = false)
    {
        TalkDoerLite npc = Body<TalkDoerLite>(); npc.name = "NPC_ManfredRival_001"; npc.ParentRoom = room;
        npc.transform.position = room.area.UnitBottomLeft + new Vector2(21, 4);
        npc.gameObject.Add(new PathMover { specRigidbody = npc.specRigidbody });
        PlayMakerFSM machine = new PlayMakerFSM(); npc.gameObject.Add(machine);
        machine.Fsm = new Fsm { Owner = npc.gameObject };
        Fsm fsm = machine.Fsm;
        Add(fsm, "have we already talked", "Wait for Player to Enter",
            new BoolTest { boolVariable = fsm.Variables.FindFsmBool("hasWon"), isTrue = "didWin" },
            new BoolTest { boolVariable = fsm.Variables.FindFsmBool("HasDoneIntroYet"), isTrue = "yes", isFalse = "FINISHED" });
        fsm.States["have we already talked"].Sequence = true;
        Add(fsm, "Wait for Player to Enter", null, new SetBoolValue { boolVariable = fsm.Variables.FindFsmBool("hasWon"), boolValue = false });
        Add(fsm, "First Speech", "Idle", new BeginConversation { conversationType = BeginConversation.ConversationType.Passive }, new DialogueBox());
        Add(fsm, "Idle", null, new EndConversation());
        Add(fsm, "Ready for Challenge?", null, new BeginConversation());
        Add(fsm, "Ready", null); Add(fsm, "Ready 2", null);
        Add(fsm, "Look Behind You", "Move Up", new DialogueBox(), new SetBoolValue { boolVariable = fsm.Variables.FindFsmBool("HasDoneIntroYet"), boolValue = true });
        Add(fsm, "Move Up", "Wait For Path Complete", new StartPathMoving { DisableCollideWithOthers = true });
        Add(fsm, "Wait For Path Complete", "Wait For Player Approach", new Wait { time = 3f }, new EndConversation());
        fsm.States["Wait For Path Complete"].Sequence = true;
        Add(fsm, "Wait For Player Approach", null);
        Add(fsm, "Teleport to Center", "Final Notice", new BeginConversation { locked = BeginConversation.LockedConversation.Locked },
            new Delay { time = 1f }, new StopPathMoving { ReenableCollideWithOthers = true }, Ensure());
        Add(fsm, "Final Notice", "Begin Fight", new SpawnEnemies { roomEventTrigger = RoomEventTriggerCondition.NPC_TRIGGER_A, InstantReinforcement = true },
            new SendMessage(), new PreloadBossBar(), new DialogueBox());
        Add(fsm, "Begin Fight", "Wait For Fight End", new HutongGames.PlayMaker.Actions.Room { seal = true }, new EndConversation(),
            new BecomeHostile { enemyGuid = EnemyDatabase.Boss }, Ensure());
        Add(fsm, "Wait For Fight End", null);
        Add(fsm, "Success", "Success Without Shield", new EndHositlity(), new HutongGames.PlayMaker.Actions.Room { unseal = true },
            new SetBoolValue { boolVariable = fsm.Variables.FindFsmBool("hasWon"), boolValue = true }, new BecomeGhost());
        Add(fsm, "Success Without Shield", null, new SetMode { mode = "modeSuccessWithoutShield", jumpToMode = true }, new ResumeGlobalTransitions());
        Add(fsm, "Success Speech Shiledless", null,
            new BeginConversation { conversationType = BeginConversation.ConversationType.Passive, locked = BeginConversation.LockedConversation.Unlocked },
            new DialogueBox(), new RestartWhenFinished());
        Add(fsm, "Reset Room", "Wait For Player Approach", new EndHositlity { DontMoveNPC = true }, new HutongGames.PlayMaker.Actions.Room { unseal = true });
        foreach (FsmState state in fsm.States.Values)
            foreach (FsmStateAction action in state.Actions)
            {
                foreach (FieldInfo field in action.GetType().GetFields())
                    if (field.FieldType == typeof(FsmBool) && field.GetValue(action) == null) field.SetValue(action, (FsmBool)false);
            }
        fsm.SetState(firstEntry ? "have we already talked" : "Idle");
        if (firstEntry) fsm.Step(0f);
        npc.FixtureSubscribeRoomEntry(); room.Npcs.Add(npc); return npc;
    }
    private static EnsurePlayersAreInRoomArea Ensure()
    { return new EnsurePlayersAreInRoomArea { lowerLeftRoomTile = new Vector2(18, 14), upperRightRoomTile = new Vector2(26, 18) }; }
    private static void Add(Fsm fsm, string name, string next, params FsmStateAction[] actions)
    { fsm.States.Add(name, new FsmState { Name = name, Next = next, Actions = actions }); }
}
