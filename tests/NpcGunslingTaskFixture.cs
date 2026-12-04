using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dungeonator;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static readonly List<Object> objects = new List<Object>();
        public bool destroyed;
        public Object() { objects.Add(this); }
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static T[] FindObjectsOfType<T>() where T : Object
        { return objects.OfType<T>().Where(value => !value.destroyed
            && (!(value is Component) || ((Component)(Object)value).gameObject.activeInHierarchy)).ToArray(); }
        public static GameObject Instantiate(GameObject source, Vector3 position, Quaternion rotation)
        {
            PickupObject original = source.GetComponent<PickupObject>();
            if (original == null) throw new NotSupportedException("Only pickup cloning is in this fixture.");
            GameObject clone = new GameObject(source.name);
            PickupObject pickup = original is Gun ? (PickupObject)clone.AddComponent<Gun>() : clone.AddComponent<PlayerItem>();
            pickup.PickupObjectId = original.PickupObjectId;
            pickup.encounterTrackable = original.encounterTrackable;
            clone.transform.position = position;
            return clone;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public partial class GameObject : Object
    {
        public string name;
        public bool activeInHierarchy = true;
        public SceneManagement.Scene scene = new SceneManagement.Scene { id = 1 };
        public Transform transform = new Transform();
        public readonly List<Component> components = new List<Component>();
        public GameObject(string value = "fixture") { name = value; }
        public T AddComponent<T>() where T : Component, new()
        { T value = new T(); value.gameObject = this; components.Add(value); return value; }
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
    }
    public class Transform { public Vector3 position; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float first, float second) { x = first; y = second; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float first, float second, float third = 0f) { x = first; y = second; z = third; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public static class Debug { public static void LogError(string value) { throw new InvalidOperationException(value); } }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        { return Object.objects.OfType<T>().Where(value => !value.destroyed).ToArray(); }
    }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int id;
        public bool IsValid() { return id != 0; }
        public static bool operator ==(Scene left, Scene right) { return left.id == right.id; }
        public static bool operator !=(Scene left, Scene right) { return !(left == right); }
        public override bool Equals(object value) { return value is Scene && this == (Scene)value; }
        public override int GetHashCode() { return id; }
    }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int first, int second) { x = first; y = second; }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public Vector2 ToVector2() { return new Vector2(x, y); }
}
namespace Dungeonator
{
    public enum CellType { FLOOR }
    public class CellData { public CellType type; }
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public enum RewardLocationStyle { Original }
        public enum VisibilityStatus { OBSCURED, VISITED, REOBSCURED }
        public RoomArea area = new RoomArea();
        public RoomHandler injectionTarget;
        public VisibilityStatus visibility;
        public int distanceFromEntrance;
        public bool EverHadEnemies = true;
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public bool enemies = true, IsGunslingKingChallengeRoom;
        public bool HasActiveEnemies(ActiveEnemyType type) { return enemies; }
        public List<T> GetComponentsAbsoluteInRoom<T>() where T : Component
        { return UnityEngine.Object.FindObjectsOfType<T>().Where(value => value.GetComponent<TalkDoerLite>().room == this).ToList(); }
        public IntVector2 GetBestRewardLocation(IntVector2 size, RewardLocationStyle style, bool giveChestBuffer) { return area.basePosition; }
    }
    public class DungeonData
    {
        public List<RoomHandler> rooms = new List<RoomHandler>();
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return true; }
        public CellData this[int horizontal, int vertical] { get { return new CellData(); } }
    }
    public class Dungeon { public GameObject gameObject = new GameObject("dungeon"); public DungeonData data = new DungeonData(); }
}
public class PlayMakerFSM : MonoBehaviour
{
    public Fsm Fsm;
    public string FsmName { get { return Fsm.Name; } }
    public FsmVariables FsmVariables { get { return Fsm.Variables; } }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void OnEnable() { Fsm.OnEnable(); }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void Start() { if (!Fsm.Started) Fsm.Start(); }
    public void OnDisable() { Fsm.Stop(); }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void OnDestroy() { Fsm.FsmComponent = null; }
    public void Frame(bool late)
    {
        if (!enabled || !gameObject.activeInHierarchy || Fsm.Finished) return;
        if (late) Fsm.LateUpdate(); else Fsm.Update();
    }
}
namespace HutongGames.PlayMaker
{
    public class FsmInt { public int Value; public static implicit operator FsmInt(int value) { return new FsmInt { Value = value }; } }
    public class FsmFloat { public float Value; public static implicit operator FsmFloat(float value) { return new FsmFloat { Value = value }; } }
    public class FsmBool { public bool Value; public static implicit operator FsmBool(bool value) { return new FsmBool { Value = value }; } }
    public class FsmString { public string Value; public static implicit operator FsmString(string value) { return new FsmString { Value = value }; } }
    public class FsmEvent { public string Name; public FsmEvent(string name) { Name = name; } }
    public class FsmVariables
    {
        private readonly Dictionary<string, FsmInt> integers = new Dictionary<string, FsmInt>();
        private readonly Dictionary<string, FsmString> strings = new Dictionary<string, FsmString>();
        public FsmInt GetFsmInt(string name)
        { if (!integers.ContainsKey(name)) integers.Add(name, new FsmInt()); return integers[name]; }
        public FsmString GetFsmString(string name)
        { if (!strings.ContainsKey(name)) strings.Add(name, new FsmString()); return strings[name]; }
        public FsmString FindFsmString(string name) { return GetFsmString(name); }
    }
    public class Fsm
    {
        public string Name = "Dungeon FSM";
        public PlayMakerFSM FsmComponent;
        public FsmVariables Variables = new FsmVariables();
        public FsmState[] States;
        public FsmState ActiveState;
        public Type pauseAfterAction;
        public bool Started = true, Initialized = true, Finished, RestartOnEnable = true, SuppressGlobalTransitions;
        private bool entered;
        public bool Active { get { return FsmComponent.enabled && FsmComponent.gameObject.activeInHierarchy && !Finished && ActiveState != null; } }
        public readonly Dictionary<string, string> transitions = new Dictionary<string, string>();
        public void Event(FsmEvent value) { if (value != null) Event(value.Name); }
        public void Event(string value)
        { string state; if (Active && transitions.TryGetValue(value, out state)) SetState(state); }
        public void Init(MonoBehaviour owner)
        {
            FsmComponent = (PlayMakerFSM)owner;
            if (Initialized) return;
            Initialized = true;
            foreach (FsmState state in States)
                foreach (FsmStateAction action in state.Actions) { action.Init(state); action.Awake(); }
        }
        public void Start() { Started = true; Finished = false; SetState(ActiveState == null ? "Idle" : ActiveState.Name); }
        public void OnEnable()
        {
            Finished = false;
            if (ActiveState == null || RestartOnEnable)
            {
                ActiveState = States.First(state => state.Name == "Idle"); entered = false;
                if (Started) Start();
            }
        }
        public void Stop()
        {
            if (RestartOnEnable) { Exit(); ActiveState = null; }
            Finished = true;
        }
        private void Exit()
        {
            if (ActiveState != null && entered)
                foreach (FsmStateAction action in ActiveState.Actions)
                    if (action.Entered) { action.OnExit(); action.Entered = false; }
            entered = false;
        }
        public void Update()
        {
            if (ActiveState == null) return;
            if (!entered) SetState(ActiveState.Name);
            FsmState current = ActiveState;
            foreach (FsmStateAction action in current.Actions)
            {
                if (action.Entered && !action.Finished) action.OnUpdate();
                if (ActiveState != current) break;
            }
        }
        public void LateUpdate()
        {
            if (ActiveState == null || !entered) return;
            FsmState current = ActiveState;
            foreach (FsmStateAction action in current.Actions)
            {
                if (action.Entered && !action.Finished) action.OnLateUpdate();
                if (ActiveState != current) break;
            }
        }
        public void AdvanceDialogue()
        {
            foreach (DialogueBox dialogue in ActiveState.Actions.OfType<DialogueBox>()) dialogue.Finish();
            if (ActiveState.Actions.All(action => action.Finished) && ActiveState.finishedTarget != null)
                SetState(ActiveState.finishedTarget);
        }
        public void SetState(string name)
        {
            Exit();
            ActiveState = States.First(state => state.Name == name);
            entered = true;
            foreach (FsmStateAction action in ActiveState.Actions) { action.Finished = false; action.Entered = false; }
            foreach (FsmStateAction action in ActiveState.Actions)
            {
                action.Init(ActiveState); action.Entered = true;
                action.OnEnter();
                if (action.State != ActiveState) break;
                if (pauseAfterAction != null && pauseAfterAction.IsInstanceOfType(action)) break;
                if (ActiveState.sequence && !action.Finished) break;
            }
        }
    }
    public class FsmState
    { public string Name, finishedTarget; public Fsm Fsm; public bool sequence; public FsmStateAction[] Actions; }
    public class FsmStateAction
    {
        public GameObject Owner;
        public Fsm Fsm;
        public FsmState State;
        public bool Finished, Entered;
        public void Init(FsmState state) { State = state; Fsm = state.Fsm; Owner = Fsm.FsmComponent.gameObject; }
        public virtual void Awake() { }
        public virtual void OnEnter() { }
        public virtual void OnExit() { }
        public virtual void OnUpdate() { }
        public virtual void OnLateUpdate() { }
        public void Finish() { Finished = true; }
    }
    public class BraveFsmStateAction : FsmStateAction
    {
        public T FindActionOfType<T>() where T : FsmStateAction
        { return Fsm.States.SelectMany(state => state.Actions).OfType<T>().First(); }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    public class SelectGunslingGun : FsmStateAction { public GameObject SelectedObject; }
    public partial class CheckTargetRoomComplete : FsmStateAction
    {
        private TalkDoerLite m_talkDoer;
        public override void Awake() { m_talkDoer = Owner.GetComponent<TalkDoerLite>(); }
    }
    public partial class TakeConsumable : FsmStateAction
    { public BravePlayMakerUtility.ConsumableType consumableType; public FsmFloat amount; public FsmEvent success, failure; }
    public partial class SpawnGunslingGun : BraveFsmStateAction { }
    public partial class SetMode : FsmStateAction { public FsmString mode; public FsmBool jumpToMode; }
    public partial class ModeSwitchboard : FsmStateAction { }
    public partial class SpawnPickup : FsmStateAction
    {
        public enum Mode { SpecifyPickup, LootTable, DaveStyleFloorReward }
        public enum SpawnLocation { GiveToPlayer, AtPlayer, AtTalkDoer, OffsetFromPlayer, OffsetFromTalkDoer, RoomSpawnPoint, GiveToBothPlayers }
        public Mode mode;
        public SpawnLocation spawnLocation;
        public FsmInt pickupId;
        public GenericLootTable lootTable;
        public Vector2 spawnOffset;
    }
    public partial class GiveConsumable : FsmStateAction { public BravePlayMakerUtility.ConsumableType consumableType; public FsmFloat amount; }
    public partial class ChangeSaveStat : FsmStateAction { public TrackedStats stat; public FsmFloat statChange; }
    public class BeginConversation : FsmStateAction
    {
        public override void OnEnter()
        {
            TalkDoerLite talker = Owner.GetComponent<TalkDoerLite>();
            if (talker.TalkingPlayer == null) talker.TalkingPlayer = GameManager.Instance.PrimaryPlayer;
            Finish();
        }
    }
    public class ResumeGlobalTransitions : FsmStateAction { }
    public interface INonFinishingState { }
    public partial class RestartWhenFinished : FsmStateAction, INonFinishingState { }
    public class EndConversation : FsmStateAction
    { public override void OnEnter() { Owner.GetComponent<TalkDoerLite>().TalkingPlayer = null; Finish(); } }
    public class DialogueBox : FsmStateAction { public override void OnEnter() { FixtureCounters.dialogues++; } }
    public static class BravePlayMakerUtility
    {
        public static bool AllOthersAreFinished(FsmStateAction action)
        { return action.State.Actions.All(other => ReferenceEquals(other, action) || other is INonFinishingState || other.Finished); }
        public enum ConsumableType { Currency, Hearts }
        public static float GetConsumableValue(PlayerController player, ConsumableType type)
        { if (type != ConsumableType.Currency) throw new NotSupportedException(); return player.carriedConsumables.Currency; }
        public static void SetConsumableValue(PlayerController player, ConsumableType type, float value)
        { if (type != ConsumableType.Currency) throw new NotSupportedException(); player.carriedConsumables.Currency = (int)value; }
    }
}
public static class FixtureCounters { public static int dialogues, gunGrants, rewardRolls, itemGrants, notes; }
public class JournalEntry { public string name; public string GetPrimaryDisplayName() { return name; } }
public class EncounterTrackable : UnityEngine.Object
{ public JournalEntry journalData = new JournalEntry(); public void HandleEncounter() { } }
public class PickupObject : Component
{
    public int PickupObjectId;
    public EncounterTrackable encounterTrackable = new EncounterTrackable();
    public bool acquired;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dSprite sprite = new tk2dSprite();
    public virtual void Pickup(PlayerController player) { acquired = true; player.items.Add(this); FixtureCounters.itemGrants++; }
}
public class Gun : PickupObject
{
    public bool IsMinusOneGun, CanBeDropped = true, CanBeSold = true, HasBeenPickedUp;
    public int CurrentAmmo = 10, AdjustedMaxAmmo = 10;
    public PlayerController CurrentOwner;
}
public class PlayerItem : PickupObject { public bool ForceAsExtant; }
public class DebrisObject : Component { }
public class SpeculativeRigidbody { public Vector2 UnitCenter; }
public class GunInventory
{
    public List<Gun> AllGuns = new List<Gun>();
    public int maxGuns = 10;
    public PlayerController player;
    public Gun AddGunToInventory(Gun source, bool makeActive)
    {
        Gun gun = UnityEngine.Object.Instantiate(source.gameObject, Vector3.zero, Quaternion.identity).GetComponent<Gun>();
        gun.CurrentOwner = player; gun.HasBeenPickedUp = true; AllGuns.Add(gun); player.CurrentGun = gun; FixtureCounters.gunGrants++; return gun;
    }
    public void DestroyGun(Gun gun) { AllGuns.Remove(gun); UnityEngine.Object.Destroy(gun); }
}
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal }
public class HealthHaver
{
    public bool IsAlive = true;
    public bool IsDead;
    public float Armor;
    public float GetCurrentHealth() { return 3f; }
    public float GetMaxHealth() { return 3f; }
    public event Action<float, float, CoreDamageTypes, DamageCategory, Vector2> OnDamaged;
    public void Damage() { if (OnDamaged != null) OnDamaged(2, 3, CoreDamageTypes.None, DamageCategory.Normal, Vector2.zero); }
}
public class PlayerController : Component
{
    public GunInventory inventory = new GunInventory();
    public Consumables carriedConsumables = new Consumables();
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public List<PickupObject> items = new List<PickupObject>(), additionalItems = new List<PickupObject>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public int maxActiveItemsHeld = 1, DeathsThisRun;
    public Gun CurrentGun;
    public RoomHandler CurrentRoom;
    public bool IsDodgeRolling;
    public Vector2 CenterPosition;
    public event Action<Projectile, float> PostProcessProjectile;
    public event Action<BeamController> PostProcessBeam;
    public void Fire(Gun gun, bool beam)
    {
        CurrentGun = gun;
        if (beam) { if (PostProcessBeam != null) PostProcessBeam(new BeamController { Gun = gun }); }
        else if (PostProcessProjectile != null) PostProcessProjectile(new Projectile { Owner = this }, 1f);
    }
    public void WarpToPoint(Vector2 point, bool first, bool second) { transform.position = point; }
    public void PlayEffectOnActor(GameObject effect, Vector3 point) { throw new NotSupportedException(); }
}
public class Consumables { public int Currency = 100; }
public class Projectile { public PlayerController Owner; }
public class BeamController : UnityEngine.Object { public Gun Gun; }
public class TalkDoerLite : Component
{
    public RoomHandler room;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dSprite sprite = new tk2dSprite();
    public PlayerController TalkingPlayer;
    public PlayMakerFSM[] playmakerFsms;
    public RoomHandler GetAbsoluteParentRoom() { return room; }
}
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public PlayerController[] AllPlayers;
    public Dungeon Dungeon = new Dungeon();
    public RewardManager RewardManager = new RewardManager();
    public GameType CurrentGameType;
}
public enum ChallengeModeType { None, GunslingKingTemporary }
public class ChallengeManager
{
    public static ChallengeManager Instance = new ChallengeManager();
    public static ChallengeModeType ChallengeModeType;
    public RoomHandler GunslingTargetRoom;
}
public class RewardManager
{
    public object BowlerNoteOtherSource;
    public GameObject GetRewardObjectDaveStyle(PlayerController player)
    { FixtureCounters.rewardRolls++; return PickupObjectDatabase.GetById(600).gameObject; }
}
public class GenericLootTable { public GameObject SelectByWeightWithoutDuplicatesFullPrereqs(object value) { throw new NotSupportedException(); } }
public class Chest { }
public class ArtfulDodgerRoomController { }
public class SynergraceGiveSelectedPickup { }
public class ThievingRatGrabby { }
public static class PickupObjectDatabase
{
    public static Dictionary<int, PickupObject> items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int identifier) { PickupObject value; return items.TryGetValue(identifier, out value) ? value : null; }
}
public static partial class LootEngine
{
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static DebrisObject SpewLoot(GameObject item, Vector3 position)
    { return SpawnItem(item, position, Vector2.zero, 0f); }
    public static DebrisObject SpawnItem(GameObject item, Vector3 position, Vector2 direction, float force,
        bool invalidUntilGrounded = true, bool doDefaultItemPoof = false, bool disableHeightBoost = false)
    {
        GameObject clone = UnityEngine.Object.Instantiate(item, position, Quaternion.identity);
        EtgMultiplayer.EtgMultiplayerPlugin.FixturePersonalClone(clone);
        return clone.AddComponent<DebrisObject>();
    }
    public static void SpawnBowlerNote(object prefab, Vector2 position, RoomHandler room, bool doPoof) { FixtureCounters.notes++; }
    public static void DoDefaultItemPoof(Vector2 point) { }
}
public class tk2dSprite : Component { public object Collection; public int spriteId; public Vector2 WorldCenter; }
public class Minimap
{
    public static Minimap Instance = new Minimap();
    public GameObject RegisterRoomIcon(RoomHandler room, GameObject prefab, bool forceActive) { return prefab; }
    public void DeregisterRoomIcon(RoomHandler room, GameObject icon) { }
}
public static class ResourceCache
{
    public static object Acquire(string name)
    { GameObject result = new GameObject(name); result.AddComponent<tk2dSprite>(); return result; }
}
public static class BraveResources { public static T Load<T>(string path) { throw new NotSupportedException(); } }
public static class StringTableManager { public static string GetString(string key) { return key; } }
public class UINotificationController
{
    public enum NotificationColor { GOLD }
    public void DoCustomNotification(string header, string body, object collection, int sprite,
        NotificationColor color = NotificationColor.GOLD) { }
}
public class GameUIRoot
{ public static GameUIRoot Instance = new GameUIRoot(); public UINotificationController notificationController = new UINotificationController(); }
public enum GungeonFlags
{
    GUNSLING_KING_CHALLENGE_TYPE_ONE_COMPLETE, GUNSLING_KING_CHALLENGE_TYPE_TWO_COMPLETE,
    GUNSLING_KING_CHALLENGE_TYPE_THREE_COMPLETE, GUNSLING_KING_CHALLENGE_TYPE_FOUR_COMPLETE, GUNSLING_KING_ACTIVE_IN_FOYER,
    FRIFLE_ACTIVE_IN_FOYER, LOST_ADVENTURER_RESCUED_FROM_CELL, SHOP_GOOP_ACTIVE, SHOP_HAS_MET_BEETLE,
    META_SHOP_ACTIVE_IN_FOYER, SHOP_KEY_ACTIVE, GUNSLING_KING_RESCUED_FROM_CELL, SHOP_BLANK_ACTIVE,
    SHOP_CURSE_ACTIVE, LEDGEGOBLIN_ACTIVE_IN_FOYER, LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON,
    LEDGEGOBLIN_COMPLETED_SECOND_DUNGEON, LEDGEGOBLIN_COMPLETED_THIRD_DUNGEON, VAMPIRE_RELEASED, SYNERGRACE_UNLOCKED
}
public enum TrackedStats { GUNSLING_KING_CHALLENGES_FAILED, GUNSLING_KING_CHALLENGES_COMPLETED }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public bool IsRainbowRun;
    public HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public Dictionary<TrackedStats, float> stats = new Dictionary<TrackedStats, float>();
    public void SetFlag(GungeonFlags flag, bool value) { if (value) flags.Add(flag); }
    public bool GetFlag(GungeonFlags flag) { return flags.Contains(flag); }
    public void RegisterStatChange(TrackedStats stat, float value) { stats[stat] = Stat(stat) + value; }
    public float Stat(TrackedStats stat) { float value; return stats.TryGetValue(stat, out value) ? value : 0; }
}
public static class SaveManager { public enum SaveSlot { A, B, C, D } public static SaveSlot CurrentSaveSlot; }

namespace EtgMultiplayer
{
    public class NpcPersonalRewardSource : Component { public PlayerController player; }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true, spawningSharedPickup;
        private static PlayerController npcPersonalSpawnPlayer;
        private readonly Guid participantId = new Guid("11111111-1111-1111-1111-111111111111");
        private readonly Guid fixtureHost = new Guid("22222222-2222-2222-2222-222222222222");
        private readonly Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid();
        private uint sessionEpoch = 3;
        private byte mySlot = 1;
        private int myFloor = 4;
        private readonly Dictionary<int, object> networkRooms = new Dictionary<int, object>();
        private static int NetworkRoomKey(IntVector2 position) { return position.x; }
        private static void RequireRecovery(bool valid, string reason) { if (!valid) throw new InvalidDataException(reason); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static PlayerController NpcPersonalServicePlayer(PlayerController player)
        { return player == GameManager.Instance.PrimaryPlayer ? player : null; }
        public static void FixturePersonalClone(GameObject clone)
        { if (npcPersonalSpawnPlayer != null) clone.AddComponent<NpcPersonalRewardSource>().player = npcPersonalSpawnPlayer; }
        private static bool IsNpcPersonalReward(PickupObject pickup)
        { return pickup.GetComponent<NpcPersonalRewardSource>() != null && !pickup.acquired; }
        private const int MaxPickupStateBytes = 900, VitalsRecordSize = 8;
        private const int WorldEnvelopeSize = 36, PickupSpawnLength = 40;
        private sealed class PickupState { public int pickupId; public byte flags; }
        private sealed class RecoveryEquipment { public PickupState state; }
        private sealed class RecoveryInventory
        { public int currency; public List<RecoveryEquipment> guns = new List<RecoveryEquipment>(); public List<int> items = new List<int>(); }
        private sealed class PlayerVitals
        { public int deaths; public uint sequence; public float health, maximum, armor; public byte flags; }
        private sealed class NpcContribution { }
        private static PickupState CapturePickupState(PickupObject pickup)
        { return new PickupState { pickupId = pickup.PickupObjectId, flags = (byte)(pickup is Gun && ((Gun)pickup).IsMinusOneGun ? 16 : 0) }; }
        private static byte[] EncodePickupState(PickupState state)
        { return new[] { (byte)state.pickupId, (byte)(state.pickupId >> 8), state.flags }; }
        private static PickupState DecodePickupState(byte[] data, int offset, int length)
        { return length != 3 ? null : new PickupState { pickupId = data[offset] | data[offset + 1] << 8, flags = data[offset + 2] }; }
        private static void ApplyPickupState(PickupObject pickup, PickupState state, bool inventory)
        { Gun gun = pickup as Gun; if (gun != null) { gun.IsMinusOneGun = (state.flags & 16) != 0; gun.CanBeDropped = gun.CanBeSold = !gun.IsMinusOneGun; } }
        private static RecoveryInventory CaptureRecoveryInventory(PlayerController player)
        {
            RecoveryInventory inventory = new RecoveryInventory { currency = player.carriedConsumables.Currency };
            foreach (Gun gun in player.inventory.AllGuns) inventory.guns.Add(new RecoveryEquipment { state = CapturePickupState(gun) });
            inventory.items.AddRange(player.items.Select(item => item.PickupObjectId));
            return inventory;
        }
        private static byte[] EncodeRecoveryInventory(RecoveryInventory inventory)
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(inventory.currency); writer.Write(inventory.guns.Count);
                foreach (RecoveryEquipment gun in inventory.guns) writer.Write(EncodePickupState(gun.state));
                writer.Write(inventory.items.Count); foreach (int item in inventory.items) writer.Write(item);
                return stream.ToArray();
            }
        }
        private static RecoveryInventory DecodeRecoveryInventory(byte[] bytes)
        {
            using (BinaryReader reader = new BinaryReader(new MemoryStream(bytes)))
            {
                RecoveryInventory inventory = new RecoveryInventory { currency = reader.ReadInt32() };
                int count = reader.ReadInt32();
                for (int index = 0; index < count; index++) inventory.guns.Add(new RecoveryEquipment { state = DecodePickupState(reader.ReadBytes(3), 0, 3) });
                count = reader.ReadInt32();
                for (int index = 0; index < count; index++) inventory.items.Add(reader.ReadInt32());
                return inventory;
            }
        }
        private static void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory, GunSoulRecovery gunSoul = null)
        {
            RequireEmptyGunSoul(gunSoul);
            player.inventory.AllGuns.Clear(); player.items.Clear();
            foreach (RecoveryEquipment entry in inventory.guns)
            {
                Gun gun = player.inventory.AddGunToInventory((Gun)PickupObjectDatabase.GetById(entry.state.pickupId), false);
                ApplyPickupState(gun, entry.state, true);
            }
            foreach (int item in inventory.items)
            {
                PickupObject restored = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(item).gameObject,
                    Vector3.zero, Quaternion.identity).GetComponent<PickupObject>();
                restored.acquired = true; player.items.Add(restored);
            }
            player.carriedConsumables.Currency = inventory.currency;
        }
        private static void ValidateClientJournal(ClientRecoveryJournal journal) { }
        private static void WriteRecoveryEquipment(BinaryWriter writer, List<RecoveryEquipment> items, byte kind)
        { throw new NotSupportedException("Gun Soul pile equipment is outside the Gunsling behavior fixture."); }
        private static void ReadRecoveryEquipment(BinaryReader reader, List<RecoveryEquipment> items, byte kind, int maximum)
        { throw new NotSupportedException("Gun Soul pile equipment is outside the Gunsling behavior fixture."); }
        private static void WriteVitalsRecord(byte[] bytes, int offset, byte slot, PlayerVitals vitals)
        { bytes[offset] = slot; BitConverter.GetBytes(vitals.sequence).CopyTo(bytes, offset + 4); }
        private static PlayerVitals ReadVitalsRecord(byte[] bytes, int offset)
        { return new PlayerVitals { sequence = BitConverter.ToUInt32(bytes, offset + 4) }; }
        private static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> entries)
        { if (entries.Count != 0) throw new NotSupportedException(); writer.Write((ushort)0); }
        private static List<NpcContribution> ReadNpcContributions(BinaryReader reader)
        { if (reader.ReadUInt16() != 0) throw new NotSupportedException(); return new List<NpcContribution>(); }
        private sealed class WalletApplication
        {
            public Guid BranchId = new Guid("33333333-3333-3333-3333-333333333333"), PendingBaselineId;
            public uint WalletRevision;
            public ulong InMemoryAppliedCommit;
            public long InMemoryAppliedEarned;
        }
        private WalletApplication fixtureWallet = new WalletApplication();
        private WalletApplication LocalWallet() { return fixtureWallet; }
        private sealed class PendingDrop { public byte[] packet; public bool rejected; }
        private sealed class ClientJournalRestore
        {
            public PlayerController player;
            public ClientRecoveryJournal snapshot, journal;
            public int floor;
            public bool started, completed, failed, positionPending;
            public Vector2 positionBeforeRoomReplay;
            public readonly List<GameObject> created = new List<GameObject>();
            public readonly Dictionary<int, PendingDrop> drops = new Dictionary<int, PendingDrop>();
            public object contributions, trades;
            public WalletApplication wallet = new WalletApplication(), walletAfter = new WalletApplication();
            public PlayerVitals vitals = new PlayerVitals();
        }
        private const int ClientJournalRestoreCapacity = 8;
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController, ClientJournalRestore>();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private bool clientJournalRestoreActive, clientRecoveryInventoryPrepared, incomeBaselineInstalled, incomeWalletRestored;
        private bool settlementFinalized, localDowned, localCloneWaiting;
        private object clientInventoryPreparation, manualPeer;
        private int nextDropId = 1;
        private uint nextHitSequence;
        private Guid incomeBaselineId, incomeBranchAuthority;
        private PlayerVitals localVitals = new PlayerVitals { sequence = 1 };
        private byte[] saved;
        private ClientJournalRestore pendingTeleporterJournalPosition;
        private void TickTeleporterJournalPosition()
        { if (pendingTeleporterJournalPosition != null) throw new NotSupportedException("Teleporter room replay is outside this fixture."); }
        private Guid ParticipantForSlot(int slot) { return fixtureHost; }
        private string ConnectionText(object peer) { return "fixture"; }
        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory) { return new List<NpcContribution>(); }
        private byte[] CaptureLocalNpcTrades() { return new byte[0]; }
        private bool PersistClientRecovery()
        { if (!clientJournalRestoreActive) saved = EncodeClientJournal(CaptureClientJournal()); return true; }
        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal, PlayerController player)
        {
            if (NpcTradeCodec.DecodeOptional(journal.npcTransactions).Count != 0)
                throw new NotSupportedException("Other NPC trade restoration is outside this fixture.");
            return new ClientJournalRestore { journal = journal, snapshot = DecodeClientJournal(EncodeClientJournal(journal)), player = player, floor = myFloor };
        }
        private void PrepareClientJournalCommit(ClientJournalRestore restore) { }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal, PlayerController player) { throw new NotSupportedException(); }
        private void RequireRecoveryManagedInputs(ClientJournalRestore restore) { }
        private void StageClientRecoveryDrops(ClientJournalRestore restore)
        { if (restore.snapshot.drops.Count != 0) throw new NotSupportedException(); }
        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore) { return restore.floor == myFloor; }
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { return false; }
        private void RenewClientJournalRestore(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { throw new NotSupportedException(); }
        private void InstallNpcContributionRecords(object records) { }
        private void InstallLocalNpcTrades(object records) { }
        private static void InstallRecoveryWallet(WalletApplication wallet, WalletApplication after) { }
        private void RestoreNpcOxItems(ClientJournalRestore restore) { }
        private sealed class NpcOxProgress { }
        private NpcOxProgress CaptureNpcOxProgress() { return null; }
        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress progress)
        {
            if (progress != null) throw new NotSupportedException("Ox progress is outside the Gunsling behavior fixture.");
            writer.Write(0x31584F); writer.Write(false);
        }
        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return null;
            if (reader.ReadInt32() != 0x31584F) throw new InvalidDataException("Unexpected Ox section.");
            if (reader.ReadByte() != 0) throw new NotSupportedException("Ox progress is outside the Gunsling behavior fixture.");
            return null;
        }
        private void RestoreNpcOxSources(ClientJournalRestore restore)
        {
            if (restore.snapshot.ox != null) throw new NotSupportedException("Ox restoration is outside the Gunsling behavior fixture.");
        }
        private NpcJailRecovery CaptureNpcJailRecovery(PlayerController player) { return null; }
        private void RestoreNpcJailRecovery(ClientJournalRestore restore)
        { if (restore.snapshot.jail != null) throw new NotSupportedException("Jail gameplay is outside this fixture."); }
        private void LogBoth(string message) { Console.WriteLine("PRODUCT " + message); }
        public static DebrisObject NpcBlacksmithSpawnItem(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalid, bool poof, bool height, SpawnPickup action)
        { throw new NotSupportedException("Blacksmith action is outside this fixture."); }
        partial void InstallNpcGunslingTaskHooks(HarmonyLib.Harmony harmony);
    }
}
