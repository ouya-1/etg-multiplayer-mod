using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed class GunslingFixtureWorld
{
    public static GunslingFixtureWorld Current;
    public readonly List<UnityEngine.Object> objects = new List<UnityEngine.Object>();
    public readonly List<GameObject> pendingDestroy = new List<GameObject>();
    public readonly GameManager game = new GameManager();
    public ChallengeManager root;
    public float clock;
    public int selections, rootCreates, rootDestroys;
    public void FlushDestroy()
    {
        while (pendingDestroy.Count != 0)
        {
            GameObject instance = pendingDestroy[0];
            pendingDestroy.RemoveAt(0);
            foreach (UnityEngine.Component component in new List<UnityEngine.Component>(instance.components))
            {
                MethodInfo callback = AccessTools.Method(component.GetType(), "OnDestroy");
                if (callback != null) callback.Invoke(component, null);
                component.destroyed = true;
            }
            if (instance.fixtureRoot) rootDestroys++;
            instance.destroyed = true;
        }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            List<T> found = new List<T>();
            foreach (Object value in GunslingFixtureWorld.Current.objects)
                if (value is T && value) found.Add((T)value);
            return found.ToArray();
        }
        public static T FindObjectOfType<T>() where T : Object
        { T[] found = FindObjectsOfType<T>(); return found.Length == 0 ? null : found[0]; }
        public static GameObject Instantiate(GameObject prefab)
        {
            GameObject clone = new GameObject(prefab.name);
            ChallengeManager manager = prefab.GetComponent<ChallengeManager>();
            if (manager != null)
            {
                ChallengeManager created = clone.AddComponent<ChallengeManager>();
                created.ChallengeMode = manager.ChallengeMode;
                created.FloorData = manager.FloorData;
                created.PossibleChallenges = manager.PossibleChallenges;
                created.BossChallenges = manager.BossChallenges;
                clone.fixtureRoot = true;
                created.FixtureRegisterRoot();
                GunslingFixtureWorld.Current.rootCreates++;
                return clone;
            }
            ChallengeModifier modifier = prefab.GetComponent<ChallengeModifier>();
            if (modifier == null) throw new InvalidOperationException("Unexpected Instantiate boundary.");
            clone.Add((Component)Activator.CreateInstance(modifier.GetType()));
            return clone;
        }
        public static void Destroy(GameObject instance)
        {
            if (instance != null && !instance.destroyed && !GunslingFixtureWorld.Current.pendingDestroy.Contains(instance))
                GunslingFixtureWorld.Current.pendingDestroy.Add(instance);
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        public string name;
        public bool fixtureRoot;
        public readonly List<Component> components = new List<Component>();
        public GameObject(string value = "object", bool register = true)
        {
            name = value;
            if (register && GunslingFixtureWorld.Current != null) GunslingFixtureWorld.Current.objects.Add(this);
        }
        public T AddComponent<T>() where T : Component, new() { T value = new T(); Add(value); return value; }
        public void Add(Component value)
        {
            value.gameObject = this;
            components.Add(value);
            if (GunslingFixtureWorld.Current != null) GunslingFixtureWorld.Current.objects.Add(value);
        }
        public T GetComponent<T>() where T : class
        { foreach (Component value in components) if (value is T) return value as T; return null; }
    }
    public class MonoBehaviour : Component
    {
        public Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine(); }
        public void StopCoroutine(Coroutine routine) { }
        public void StopAllCoroutines() { }
    }
    public class Coroutine { }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public RoomHandler GetAbsoluteRoom()
        { float pointX = x; return GameManager.Instance.Dungeon.data.rooms.Find(room => room.area.basePosition.x == pointX); }
    }
}
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal }
public class HealthHaver
{
    public bool IsAlive = true;
    public Action<float, float, CoreDamageTypes, DamageCategory, Vector2> OnDamaged;
}
public class GameActor : UnityEngine.Object { public Gun CurrentGun; }
public class PlayerController : GameActor
{
    public RoomHandler CurrentRoom;
    public bool Living = true, IsDodgeRolling, CharacterUsesRandomGuns, IsGunLocked;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Inventory inventory = new Inventory();
    public HealthHaver healthHaver = new HealthHaver();
    public float RealtimeEnteredCurrentRoom;
    public Action<Projectile, float> PostProcessProjectile;
    public Action<BeamController> PostProcessBeam;
    public Action OnEnteredCombat;
}
public class PickupObject : UnityEngine.Component { public int PickupObjectId; }
public class Gun : PickupObject
{
    public bool IsMinusOneGun;
    public GameActor CurrentOwner;
    public EncounterTrackable encounterTrackable;
}
public class EncounterTrackable : UnityEngine.Object { public JournalEntry journalData = new JournalEntry(); }
public class JournalEntry { public string GetPrimaryDisplayName() { return "fixture"; } }
public class Projectile { public GameActor Owner; }
public class BeamController : UnityEngine.Object { public Gun Gun; }
public class Inventory
{
    public readonly List<Gun> AllGuns = new List<Gun> { new Gun(), new Gun() };
    public void DestroyGun(Gun gun) { AllGuns.Remove(gun); }
}
public class ChallengeDataEntry { public ChallengeModifier challenge; }
public class BossChallengeData { public readonly List<ChallengeModifier> Modifiers = new List<ChallengeModifier>(); }
public class ChallengeModifier : UnityEngine.MonoBehaviour
{
    public bool enabled, IconShattered;
    public object IconLabel, IconSprite;
    public void ShatterIcon(object clip) { }
}
public class BooRoomChallengeModifier : ChallengeModifier { }
public class GunQueueChallengeModifier : ChallengeModifier { }
public class HighStressChallengeModifier : ChallengeModifier { }
public class FriendlyFireChallengeModifier : ChallengeModifier { }
public class DodgeRollGameSpeedChallengeModifier : ChallengeModifier { }
public class DarknessChallengeModifier : ChallengeModifier { }
public class GunOverheatChallengeModifier : ChallengeModifier { }
public class BlobulinAmmoChallengeModifier : ChallengeModifier { }
public class ZoneControlChallengeModifier : ChallengeModifier { }
public class FloorShockwaveChallengeModifier : ChallengeModifier { }
public partial class ChallengeManager : UnityEngine.MonoBehaviour
{
    public bool SuppressChallengeStart;
    public ChallengeModeType ChallengeMode = ChallengeModeType.ChallengeMode;
    public RoomHandler GunslingTargetRoom;
    public List<ChallengeFloorData> FloorData = new List<ChallengeFloorData>();
    public List<ChallengeDataEntry> PossibleChallenges = new List<ChallengeDataEntry>();
    public List<BossChallengeData> BossChallenges = new List<BossChallengeData>();
    public object ChallengeBurstClip, ChallengeInSFX;
    public readonly List<ChallengeModifier> ActiveChallenges = new List<ChallengeModifier>();
    public int Draws, LastCount;
    private void TriggerNewChallenges(int count)
    {
        Draws++;
        LastCount = count;
        GunslingFixtureWorld.Current.selections++;
        EtgMultiplayer.EtgMultiplayerPlugin.FixtureSelect(this);
    }
    private IEnumerator HandleNewChallengeAnnouncements() { yield break; }
    private void CleanupChallenges() { }
    public void EnteredCombat() { throw new InvalidOperationException("Native combat dispatch is outside this fixture."); }
    public void FixtureRegisterRoot() { m_instance = this; }
    public static ChallengeManager FixtureCachedRoot { get { return m_instance; } set { m_instance = value; } }
}
public static class BraveResources
{
    public static object Load(string path)
    {
        GameObject prefab = new GameObject(path, false);
        ChallengeManager manager = new ChallengeManager { gameObject = prefab,
            ChallengeMode = path.Contains("Mega") ? ChallengeModeType.ChallengeMegaMode : ChallengeModeType.ChallengeMode };
        prefab.components.Add(manager);
        GameObject selection = new GameObject("fixture challenge prefab", false);
        ChallengeModifier modifier = new ChallengeModifier { gameObject = selection };
        selection.components.Add(modifier);
        manager.PossibleChallenges.Add(new ChallengeDataEntry { challenge = modifier });
        return prefab;
    }
}
public class GameManager
{
    public enum LevelOverrideState { NORMAL, CHARACTER_PAST }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public PlayerController[] AllPlayers;
    public Dungeon Dungeon = new Dungeon();
    public LevelOverrideState CurrentLevelOverrideState;
    public bool InTutorial, IsFoyer;
}
namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public enum VisibilityStatus { OBSCURED, REOBSCURED, VISITED }
        public RoomArea area = new RoomArea();
        public bool Enemies = true, AssemblyHolding, EverHadEnemies = true, IsGunslingKingChallengeRoom;
        public VisibilityStatus visibility;
        public int distanceFromEntrance;
        public RoomHandler injectionTarget;
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public readonly List<IntVector2> Cells = new List<IntVector2>();
        public bool HasActiveEnemies(ActiveEnemyType type) { return Enemies; }
        public List<T> GetComponentsAbsoluteInRoom<T>() where T : UnityEngine.Component
        { return new List<T>(UnityEngine.Object.FindObjectsOfType<T>()); }
    }
    public enum CellType { FLOOR, PIT }
    public class CellData { public CellType type; }
    public class DungeonData
    {
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
        public bool CheckInBoundsAndValid(IntVector2 point) { return true; }
        public CellData this[IntVector2 point] { get { return new CellData(); } }
    }
    public class Dungeon { public TileIndices tileIndices = new TileIndices(); public DungeonData data = new DungeonData(); }
    public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
}
public class TalkDoerLite : UnityEngine.Component
{
    public RoomHandler room;
    public FixturePlaymaker[] playmakerFsms = new FixturePlaymaker[0];
    public RoomHandler GetAbsoluteParentRoom() { return room; }
}
public class FixturePlaymaker
{
    public string FsmName;
    public HutongGames.PlayMaker.FsmVariables FsmVariables = new HutongGames.PlayMaker.FsmVariables();
}
public class Minimap
{
    public static readonly Minimap Instance = new Minimap();
    public GameObject RegisterRoomIcon(RoomHandler room, GameObject icon, bool forceActive) { return icon; }
    public void DeregisterRoomIcon(RoomHandler room, GameObject icon) { }
}
public static class ResourceCache
{
    public static object Acquire(string name)
    { GameObject value = new GameObject(name); value.AddComponent<tk2dSprite>(); return value; }
}
public class tk2dSprite : UnityEngine.Component { public object Collection; public int spriteId; }
public static class StringTableManager { public static string GetString(string key) { return key; } }
public enum GungeonFlags
{
    DAISUKE_ACTIVE_IN_FOYER, GUNSLING_KING_CHALLENGE_TYPE_ONE_COMPLETE,
    GUNSLING_KING_CHALLENGE_TYPE_TWO_COMPLETE, GUNSLING_KING_CHALLENGE_TYPE_THREE_COMPLETE,
    GUNSLING_KING_CHALLENGE_TYPE_FOUR_COMPLETE, GUNSLING_KING_ACTIVE_IN_FOYER
}
public enum TrackedStats { GUNSLING_KING_CHALLENGES_FAILED }
public class GameStatsManager
{
    public static readonly GameStatsManager Instance = new GameStatsManager();
    public bool GetFlag(GungeonFlags flag) { return flag == GungeonFlags.DAISUKE_ACTIVE_IN_FOYER; }
    public void SetFlag(GungeonFlags flag, bool value) { }
    public void RegisterStatChange(TrackedStats stat, float amount) { }
}
public static class BraveUtility
{
    public static T RandomElement<T>(List<T> values)
    { return values.Contains((T)(object)GunslingChallengeType.DAISUKE_CHALLENGES) ? (T)(object)GunslingChallengeType.DAISUKE_CHALLENGES : values[0]; }
}
public class UINotificationController
{
    public enum NotificationColor { GOLD }
    public void DoCustomNotification(string header, string body, object collection, int sprite,
        NotificationColor color = NotificationColor.GOLD) { }
}
public class GameUIRoot
{
    public static readonly GameUIRoot Instance = new GameUIRoot();
    public readonly UINotificationController notificationController = new UINotificationController();
}
namespace HutongGames.PlayMaker
{
    public class FsmInt { public int Value; }
    public class FsmString { public string Value; }
    public class FsmEvent { }
    public class FsmVariables
    {
        private readonly FsmInt challenge = new FsmInt();
        public FsmInt GetFsmInt(string name) { return challenge; }
        public FsmString FindFsmString(string name) { return new FsmString(); }
    }
    public class Fsm
    {
        public string Name;
        public readonly FsmVariables Variables = new FsmVariables();
        public void Event(FsmEvent value) { }
        public void Event(string value) { }
    }
    public class FsmState { public string Name; }
    public class FsmStateAction
    {
        public GameObject Owner;
        public Fsm Fsm = new Fsm();
        public FsmState State = new FsmState();
        public virtual void Awake() { }
        public virtual void OnEnter() { }
        public virtual void OnExit() { }
        public virtual void OnUpdate() { }
        public virtual void OnLateUpdate() { }
        public void Finish() { }
    }
    public class BraveFsmStateAction : FsmStateAction
    { public T FindActionOfType<T>() where T : new() { return new T(); } }
}
namespace HutongGames.PlayMaker.Actions
{
    public class SelectGunslingGun { public GameObject SelectedObject; }
    public class TakeConsumable : BraveFsmStateAction
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public override void OnEnter() { }
    }
}

namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; internal const int MaxInnerPayload = 1164; }
    internal static class ChallengePlaceableWire { internal const byte Kind = 10; }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcGunslingTask { public object king; }
        private readonly List<NpcGunslingTask> npcGunslingTasks = new List<NpcGunslingTask>();
        private static void NpcGunslingFsmDestroyed(object king)
        { throw new NotSupportedException("Task FSM cleanup is outside the challenge transport fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private sealed class Peer { public RoomHandler Room; public byte assignedSlot; }
        private sealed class ChallengeParticipant
        {
            public int Slot, ReportedGunCount;
            public PlayerController Player;
            public Peer Peer;
            public SpeculativeRigidbody Body;
            public float ReportedEntryAge, ReportedAt;
        }
        private sealed class ChallengeBinding
        {
            public ChallengeRoomGroup Group;
            public ChallengeModifier Modifier, Prefab;
            public ushort CatalogId;
            public float BlobCooldown;
            public PlayerController[] Subscribers;
            public bool Started;
        }
        private sealed partial class ChallengeRoomGroup
        {
            public float ZoneProgress;
            public Vector2[] ZonePositions = new Vector2[0];
            public bool[] ZoneOccupied = new bool[0];
        }
        private readonly GunslingFixtureWorld world = new GunslingFixtureWorld();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        private bool sessionStarted = true, IsClient;
        private byte mySlot;
        private object manualPeer = new object();
        private readonly List<byte[]> sentProfiles = new List<byte[]>(), sentSnapshots = new List<byte[]>();
        private readonly HashSet<int> ghostExploredRooms = new HashSet<int>(), networkRooms = new HashSet<int>(),
            publishedRoomSignatures = new HashSet<int>(), observedPlayerRooms = new HashSet<int>(),
            activatedPlayerRooms = new HashSet<int>(), occupiedNetworkRooms = new HashSet<int>(),
            awakeNetworkRooms = new HashSet<int>(), revealedMapRooms = new HashSet<int>(),
            admittedCombatRooms = new HashSet<int>(), deferredRoomEngagement = new HashSet<int>(),
            finishedRoomEngagement = new HashSet<int>(), ownRoomClearArmed = new HashSet<int>(),
            ownRoomClearsApplied = new HashSet<int>();
        private uint roomStateSequence;
        private float roomStateTimer, roomObservationTimer;
        partial void InstallNpcModeServiceHooks(Harmony harmony);
        private static string MenuText(string english, string chinese) { return english; }
        // This fixture switches model worlds; test the current native mode, not the recovery cache.
        private static int CaptureRecoveryChallengeMode() { return (int)ChallengeManager.ChallengeModeType; }
        private bool CanCreateEnemyDummies() { return true; }
        private bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null && player.Living; }
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Room; }
        private static int NetworkRoomKey(IntVector2 origin) { return origin.x; }
        private bool BossAssemblyHolding(RoomHandler room) { return room.AssemblyHolding; }
        private void StartBoundRoomChallenge(ChallengeBinding binding) { binding.Started = true; binding.Modifier.enabled = true; }
        private void StopBoundRoomChallenge(ChallengeBinding binding) { binding.Started = false; binding.Modifier.enabled = false; }
        private void SendWorldPacket(byte[] packet, object peer) { sentProfiles.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sentSnapshots.Add(packet); }
        private void StopRoomChallengePlaceables(ChallengeRoomGroup group) { }
        private void ClearCircleBurstChallenge(ChallengeRoomGroup group) { }
        private void ReleaseRoomChallengeConsumerLocalState(ChallengeRoomGroup group) { }
        private void ClearNetworkAdrenaline() { }
        private void ClearAllCircleBurstChallenge() { }
        private void ClearChallengeFriendlyFire() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearNpcOxSources() { }
        private void ClearForgeHammers() { }
        private void ClearGripMasterBanish() { }
        private void ClearBelloReactions() { }
        private void ClearDoctorPresentation() { }
        private void ClearGhostExploration() { }
        private void ResetNpcWinchesterGames() { }
        private void ClearDrillRooms() { }
        private void ClearRoomLightingObservation() { }
        private void ClearBossWalls() { }
        private void ClearClientRoomMusic() { }
        private void ResetRemotePoseSpatialState(Peer peer) { }
        private void HandleRoomChallengePlaceables(byte[] packet) { throw new InvalidOperationException("Placeable boundary."); }
        private readonly List<byte> receivedOwnerEffects = new List<byte>();
        private void ApplyOwnerRoomChallengeEvent(ChallengeBinding binding, byte kind, Vector2 point)
        { receivedOwnerEffects.Add(kind); }
        private void ApplyRoomChallengeConsumerState(ChallengeRoomGroup group, ChallengeRoomWire.GroupRecord record)
        { if (record.ZonePositions.Length != 0) throw new InvalidOperationException("Zone effect boundary."); }
        public static void FixtureSelect(ChallengeManager manager)
        {
            ChallengeModifier prefab = manager.PossibleChallenges[0].challenge;
            GameObject instance = InstantiateRoomChallenge(prefab.gameObject, manager);
            manager.ActiveChallenges.Add(instance.GetComponent<ChallengeModifier>());
        }
        private void Use()
        {
            if (Instance != null && GunslingFixtureWorld.Current != null)
            {
                Instance.world.root = ChallengeManager.FixtureCachedRoot;
                Instance.world.clock = Time.realtimeSinceStartup;
            }
            Instance = this;
            GunslingFixtureWorld.Current = world;
            GameManager.Instance = world.game;
            ChallengeManager.FixtureCachedRoot = world.root;
            ChallengeManager.CHALLENGE_MODE_ACTIVE = world.root != null
                && world.root.ChallengeMode != ChallengeModeType.GunslingKingTemporary;
            Time.realtimeSinceStartup = world.clock;
        }
        private void Tick(float delta)
        {
            Use();
            Time.realtimeSinceStartup += delta;
            TickNetworkChallengeRooms(delta);
            world.FlushDestroy();
        }
    }
}
