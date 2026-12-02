using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public bool destroyed;
        public int GetInstanceID() { return id; }
        public static void Destroy(Object value) { value.destroyed = true; }
    }
    public class GameObject : Object { public PickupObject pickup; }
    public struct Vector2 { public float x, y; }
    public struct Vector3 { public static Vector3 zero { get { return new Vector3(); } } }
    public struct Color { public static Color white { get { return new Color(); } } }
    public static class Time { public static float unscaledTime = 10f, realtimeSinceStartup = 10f; }
    public static class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
}
public enum PlayableCharacters { Pilot, Robot }
public enum PlayerInputState { AllInput, NoInput }
public sealed class HealthHaver : UnityEngine.Object
{
    public float health = 1f, maximum = 6f, Armor;
    public bool PreventAllDamage, IsVulnerable;
    public bool IsAlive { get { return health > 0f || Armor > 0f; } }
    public bool IsDead { get { return !IsAlive; } }
    public float GetCurrentHealth() { return health; }
    public float GetMaxHealth() { return maximum; }
    public void FullHeal() { health = maximum; }
    public void ForceSetCurrentHealth(float value) { health = Math.Min(value, maximum); }
    public void TriggerInvulnerabilityPeriod(float seconds) { }
}
public class PickupObject : UnityEngine.Object
{
    public int PickupObjectId;
    public string name = "fixture-equipment";
    public GameObject gameObject;
    public bool PersistsOnDeath, PreventStartingOwnerFromDropping;
    public PickupObject() { gameObject = new GameObject { pickup = this }; }
}
public sealed class Gun : PickupObject { }
public sealed class PassiveItem : PickupObject
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Pickup(PlayerController player) { player.pickupSawReset |= ArkController.IsResettingPlayers; player.passiveItems.Add(this); }
}
public sealed class PlayerItem : PickupObject
{
    public bool consumable;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Pickup(PlayerController player) { player.pickupSawReset |= ArkController.IsResettingPlayers; player.activeItems.Add(this); }
}
public sealed class DebrisObject
{
    public PickupObject pickup;
    public GameObject gameObject = new GameObject();
    public bool Static, HasBeenTriggered;
    public event Action OnGrounded;
    public T GetComponentInChildren<T>() where T : class { return pickup as T; }
    public void Ground() { if (OnGrounded != null) OnGrounded(); }
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { return Items[id]; }
}
public static class LootEngine
{
    public static void GivePrefabToPlayer(GameObject prefab, PlayerController player) { ((PassiveItem)prefab.pickup).Pickup(player); }
}
public static class EncounterTrackable { public static bool SuppressNextNotification; }
public sealed class StatModifier { public bool PersistsOnCoopDeath; }
public sealed class PlayerStats { public void RecalculateStats(PlayerController player) { } }
public sealed class PlayerInventory
{
    public readonly List<Gun> guns = new List<Gun>();
    public int destroys;
    public void DestroyAllGuns() { destroys++; guns.Clear(); }
    public Gun AddGunToInventory(Gun gun, bool makeActive) { guns.Add(gun); return gun; }
}
public sealed class SpeculativeRigidbody : UnityEngine.Object { public bool CollideWithOthers = true; }
public sealed class Sprite : UnityEngine.Object { public Color color = Color.white; }
public class PlayerActor : UnityEngine.Object { public HealthHaver healthHaver = new HealthHaver(); }
public partial class PlayerController : PlayerActor
{
    public PlayerInventory inventory = new PlayerInventory();
    public object carriedConsumables = new object(), CurrentRoom = new object();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Sprite sprite = new Sprite();
    public PlayerStats stats = new PlayerStats();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public List<int> finalFightGunIds = new List<int> { 301 }, startingGunIds = new List<int> { 300 };
    public List<int> startingAlternateGunIds = new List<int>(), startingActiveItemIds = new List<int> { 401 };
    public List<int> startingPassiveItemIds = new List<int> { 501 };
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier> { new StatModifier() };
    public readonly HashSet<string> inputs = new HashSet<string>();
    public readonly List<DebrisObject> drops = new List<DebrisObject>();
    public bool CharacterUsesRandomGuns = true, IsVisible, IsGhost, IsDarkSoulsHollow, UsingAlternateStartingGuns;
    public bool ForceZeroHealthState, dropSawReset, pickupSawReset;
    public int DeathsThisRun;
    public PlayableCharacters characterIdentity;
    public PlayerInputState CurrentInputState;
    public void SetInputOverride(string key) { inputs.Add(key); }
    public void ClearInputOverride(string key) { inputs.Remove(key); }
    public void ClearAllInputOverrides() { inputs.Clear(); }
    public bool HasActiveItem(int id) { return activeItems.Exists(item => item.PickupObjectId == id); }
    public bool HasPassiveItem(int id) { return passiveItems.Exists(item => item.PickupObjectId == id); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public DebrisObject DropPassiveItem(PassiveItem item)
    {
        dropSawReset |= ArkController.IsResettingPlayers;
        passiveItems.Remove(item);
        DebrisObject debris = new DebrisObject { pickup = item }; drops.Add(debris); return debris;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public DebrisObject DropActiveItem(PlayerItem item, float force, bool isDeathDrop)
    {
        dropSawReset |= ArkController.IsResettingPlayers;
        activeItems.Remove(item);
        DebrisObject debris = new DebrisObject { pickup = item }; drops.Add(debris); return debris;
    }
}
public partial class ArkController
{
    public static bool IsResettingPlayers;
    public void NativeReset(bool keepEquipment) { ResetPlayers(keepEquipment); }
}
public sealed class DungeonFlowLevelEntry { public bool forceUseIfAvailable; public string flowPath; }
public sealed class GameLevelDefinition
{
    public string dungeonSceneName, dungeonPrefabPath;
    public List<DungeonFlowLevelEntry> flowEntries = new List<DungeonFlowLevelEntry>();
}
public sealed class RunData { public bool SpawnAngryToadie; public int[] AgdInjectionRunCounts = new int[0]; }
public static class BaseShopController { public static void LoadFromMidGameSave(object shop) { } }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public bool isTurboMode, rainbowRunToggled;
}
public sealed class GameManager
{
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool IsCoopPast, IsGunslingerPast, SKIP_FOYER;
    public GameMode CurrentGameMode;
    public GameType CurrentGameType;
    public bool IsLoadingLevel, IsFoyer, throwNextLoad, loadedCoop, loadedGunslinger, loadedRainbow;
    public bool IsLoadingFirstShortcutFloor, loadedFirstShortcutFloor, consumeShortcutFirst;
    public int LastShortcutFloorLoaded, loadedShortcutFloor;
    public GameMode loadedMode;
    public string InjectedLevelName, loadedScene, InjectedFlowPath;
    public RunData RunData = new RunData();
    public int loads, delayedNextLoads, delayedRushLoads, delayedNextIndex;
    public float delayedNextDelay;
    public Action onLoad;
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers;
    public List<GameLevelDefinition> dungeonFloors = new List<GameLevelDefinition>(), customFloors = new List<GameLevelDefinition>();
    private int nextLevelIndex = 2;
    public void SetNextLevelIndex(int value) { nextLevelIndex = value; }
    public PlayerController GetOtherPlayer(PlayerController player) { return AllPlayers[0] == player ? AllPlayers[1] : AllPlayers[0]; }
    public GameLevelDefinition GetLevelDefinitionFromName(string scene)
    { return dungeonFloors.Find(level => level.dungeonSceneName == scene) ?? customFloors.Find(level => level.dungeonSceneName == scene); }
    public void LoadCustomLevel(string scene)
    {
        loads++; loadedScene = scene; loadedCoop = IsCoopPast; loadedGunslinger = IsGunslingerPast;
        loadedMode = CurrentGameMode; loadedShortcutFloor = LastShortcutFloorLoaded;
        loadedFirstShortcutFloor = IsLoadingFirstShortcutFloor;
        loadedRainbow = EtgMultiplayer.EtgMultiplayerPlugin.ReadNpcRainbowMode(GameStatsManager.Instance.rainbowRunToggled);
        if (onLoad != null) onLoad();
        if (throwNextLoad) { throwNextLoad = false; throw new InvalidOperationException("fixture native load failure"); }
        if (consumeShortcutFirst) IsLoadingFirstShortcutFloor = false;
    }
    public void LoadCustomFlowForDebug(string flow, string prefab, string scene) { LoadCustomLevel(scene); }
    public void DelayedLoadNextLevel(float delay)
    { delayedNextLoads++; delayedNextDelay = delay; delayedNextIndex = nextLevelIndex; }
    public void DelayedLoadBossrushFloor(float delay) { delayedRushLoads++; }
}
public static class SaveManager { public enum SaveSlot { A, B, C, D } public static SaveSlot CurrentSaveSlot; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool RegisterNpcPersonalMimicDrop(PickupObject pickup) { return false; }
        private void RepublishLocalDoctorPresentation() { }
        private static EtgMultiplayerPlugin Instance;
        private const int Magic = 123, MaxPeers = 3, StatsRecordSize = 1;
        private const byte MsgFloorDescriptor = 11, MsgFloorReady = 12, MsgRoomSeal = 13;
        private static readonly FieldInfo NativeNextFloor = typeof(GameManager).GetField("nextLevelIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        private bool sessionStarted = true, hosting = true, IsClient, nextFloorRestartsRun, hostFloorLoading, followingHostLoad;
        private bool clientHostResumeRequired, clientHostResumePrepared, clientRecoveryRequired, networkRestartInputHeld;
        private bool lobbyGameplayBegun, lobbyGameplayBeginSeen, pendingStartSeen, hasPendingRoomSeal, pendingRoomSealed;
        private bool localDowned, clonePreparationPending, clientFloorWaitFailed, clientFloorNativeWaitStarted, generationAssemblyOpen;
        private bool pendingFoyerRestart, nativeReady, authorityReady = true, continuationReady = true;
        private bool checkNativeRoute;
        private int readySends;
        private int hostFloorCounter = 1, hostSeed = 50, myFloor = 1, lastFollowedFloor, sessionSeedCache, prepares, enemyClears;
        private uint sessionEpoch = 42, clientReadyAdvertisedEpoch;
        private int clientReadyAdvertisedFloor, clientGenAuthorityWaitStartFloor, clientNativeLoadErrors;
        private int floorTimingClientFloor = -1;
        private float floorTimingClientTimerAt = -1, floorTimingClientSnapshotAt = -1, floorTimingClientReadyAt = -1;
        private float floorTimingClientLoadStartAt, floorTimingClientLoadEndAt;
        private float lobbyLoadDeadline, lobbyLoadStartedAt, followLoadTimer = -1, floorReadySendTimer;
        private float clientFloorWaitStartedAt, clientNativeLoadStartedAt, clientNativeLoadLogAt, clientGenAuthorityWaitStartAt;
        private const float GenAuthorityWaitSeconds = 90;
        private string linkError;
        private long pastDestinations, pastEnterLogged, nativeDescriptorLoads;
        private FloorDescriptor currentFloorDescriptor, clientLoadingFloor, clientFloorWait;
        private PlayerController networkRestartLockedPlayer;
        private byte mySlot = 1, teamCloneSlot, lobbyLoadMembers;
        private object manualPeer = new object();
        private Action clearEnemiesAction;
        private readonly List<string> events = new List<string>();
        private static class FoyerLobbyRules
        {
            public static int Count(byte mask) { int count = 0; for (; mask != 0; mask >>= 1) count += mask & 1; return count; }
        }
        private static int DerivedSeed(int seed, int floor) { return seed + floor; }
        private void PrepareCoopFloorLoad(int floor) { prepares++; }
        private void ClearEnemies() { enemyClears++; if (clearEnemiesAction != null) clearEnemiesAction(); }
        private void ResetLayoutForHostFloor() { }
        private void InitializeSeed(int seed) { events.Add("seed"); }
        private void BroadcastSessionState() { events.Add("broadcast"); }
        private int CountAssigned() { return 1; }
        private void LogBoth(string value) { }
        private void LogCritical(string value) { LogBoth(value); }
        private void BeginHostFloorTiming(FloorDescriptor floor) { }
        private void BeginClientFloorTiming(FloorDescriptor floor) { }
        private void BeginFloorTransitionTrace(FloorDescriptor floor) { }
        private void TraceFloorTransition(string stage, bool terminal = false) { events.Add(stage); }
        private void BeginBlankFloorNamespace(int oldFloor, int nextFloor) { }
        private void ReleaseClientCheckpoint() { }
        private void ResetClientRecoveryForEpoch(uint epoch) { }
        private void ResetRemotePoseState(string reason) { }
        private void ResetCombatSession() { }
        private Guid runBranchId = Guid.NewGuid();
        private int incomeResets, fixtureWallet = 75;
        private void ResetIncomeState() { incomeResets++; fixtureWallet = 0; }
        private void ResetFloorDescriptors() { currentFloorDescriptor = clientFloorWait = null; clientArkReset = pendingArkReset = 0; }
        private object PrepareLocalClone(int floor, byte slot) { return null; }
        private void StartCoroutine(object routine) { }
        private void HoldLobbyLoadInput() { }
        private void ReleaseLobbyLoadInput() { }
        private void InvalidateRemoteFloorPosition() { }
        private void BeginClientFloorWait(FloorDescriptor floor) { clientFloorWait = floor; }
        private bool ClientFloorWaitMatches() { return true; }
        private bool ClientFloorWaitExpired() { return false; }
        private void FailClientFloorWait() { clientFloorWaitFailed = true; }
        private bool FloorAlreadyStandsHere(FloorDescriptor floor) { return NativeFloorReady(floor); }
        private bool NativeFloorReady(FloorDescriptor floor)
        { return nativeReady && (!checkNativeRoute || NativeFloorDestinationMatches(floor, GameManager.Instance,
            GameManager.Instance.GetLevelDefinitionFromName(GameManager.Instance.loadedScene))); }
        private void ReleaseNetworkRestartInput() { networkRestartInputHeld = false; }
        private void LogHostFloorTiming() { }
        private void TickLayoutBarrier() { }
        private void TickLobbyLoadBarrier() { }
        private string NativeGenerationTraceSummary() { return "fixture"; }
        private string NativeFloorReadyBreakdown(FloorDescriptor floor) { return "fixture"; }
        private void LogClientFloorTimingLoadEnd() { }
        private void LogClientFloorTimingReadySent() { }
        private uint LocalLayoutHash() { return 1; }
        private void ConsumeDeferredFloorRequests(int floor, string reason) { }
        private bool ExplicitFloorRecoveryReady() { return NativeFloorReady(currentFloorDescriptor); }
        private bool PrepareHostContinuationForFloorLoad(bool nativeLoadFollows) { events.Add("continuation"); return continuationReady; }
        private bool ClientGenAuthorityReadyForFloor(int floor) { return authorityReady; }
        private bool ClientGenAuthorityPendingForFloor(int floor) { return !authorityReady; }
        private byte[] BuildPacket(byte kind, byte slot, Vector3 position, byte flags = 0) { return new byte[32]; }
        private void HandleRoomSeal(byte[] packet) { }
        private void WriteLayoutHashToFloorReady(byte[] packet) { }
        private void SendTo(byte[] packet, object peer) { readySends++; }
        private void InvokeNativeCoopRestart(FloorDescriptor floor) { InvokeNativeFloorDestination(floor); }
        private FloorDescriptor capturedCloneFloor;
        private bool holdCloneCheckpoint, capturedCloneNext;
        private string capturedCloneCustom;
        private int cloneCheckpointCalls;
        private bool TryBeginHostCheckpoint(FloorDescriptor floor, bool next, string custom)
        {
            cloneCheckpointCalls++; capturedCloneFloor = floor;
            capturedCloneNext = next; capturedCloneCustom = custom;
            return holdCloneCheckpoint;
        }

        private bool droppingGunSoulIntoPile, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private bool shareKeyConsumed, spawningSharedPickup, applyingPickupGrant, allowPersistence = true, allowPickup = true;
        private int persisted, decisions, grounded;
        private long dropRejectedByGateTotal, dropGateLogCount, localDropsObserved, localDropLogCount;
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<int, object> netPickupsByObject = new Dictionary<int, object>();
        private bool ClientRecoveryBlocked { get { return IsClient && (clientRecoveryRequired || clientLoadingFloor != null); } }
        private static bool ReadShareKey(bool consume) { return false; }
        private object PrivatePickupToShare() { return null; }
        private static object CapturePickupState(PickupObject pickup) { return pickup; }
        private bool PersistClientRecovery() { persisted++; return allowPersistence && clientLoadingFloor == null; }
        private static byte EquipmentKind(PickupObject pickup) { return pickup is Gun ? (byte)1 : pickup is PassiveItem ? (byte)2 : (byte)3; }
        private void TraceNpcRewardOrigin(PickupObject pickup, string stage, DebrisObject debris) { }
        private void GroundedLocalDrop(int id, LocalDrop drop) { grounded++; }
        private void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted) { admitted = allowPickup; }
        private bool FilterEquipmentPickup(PickupObject pickup, PlayerController player) { return allowPickup && !ClientRecoveryBlocked; }
        private bool RecordNpcPickupDecision(PickupObject pickup, bool allowed) { decisions++; return allowed; }

        private sealed class CheckpointPlayer { public Guid identity; public byte slot; public SaveManager.SaveSlot nativeSaveSlot; }
        private sealed class CheckpointNativeContext
        {
            public byte value, mode;
            public int shortcut;
            public string injectedFlow;
            public RunData run = new RunData();
            public object shop;
            public bool turbo, rainbow;
        }
        private CheckpointNativeContext checkpointGenerationContext;
        private sealed class PlayerRunStats { }
        private sealed class CoopLife
        {
            public Guid identity;
            public int deaths, revivedDeaths, reviveFloor;
            public bool downed;
            public byte phase, reason;
            public Vector2 anchor;
            public float ghostSpeed;
        }
        private static class NpcTradeCodec
        {
            public static void WriteJournal(BinaryWriter writer, byte[] bytes) { writer.Write(bytes.Length); writer.Write(bytes); }
            public static byte[] ReadJournal(BinaryReader reader) { return ReadCheckpointBytes(reader, reader.ReadInt32()); }
        }
        private static void ValidateNpcTradeCheckpoint(HostCheckpoint checkpoint) { }
        private static void ValidateNpcCheckpoint(CheckpointPlayer player, uint epoch, int floor) { }
        private static void RequireRecovery(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
        private static byte[] EncodeCheckpointPlayer(CheckpointPlayer player)
        {
            byte[] bytes = new byte[18]; Array.Copy(player.identity.ToByteArray(), bytes, 16);
            bytes[16] = player.slot; bytes[17] = (byte)player.nativeSaveSlot; return bytes;
        }
        private static CheckpointPlayer DecodeCheckpointPlayer(byte[] bytes)
        { return new CheckpointPlayer { identity = ReadParticipantId(bytes, 0), slot = bytes[16], nativeSaveSlot = (SaveManager.SaveSlot)bytes[17] }; }
        private static void WriteCheckpointNativeContext(BinaryWriter writer, CheckpointNativeContext context)
        { writer.Write(context.value); writer.Write(context.mode); writer.Write(context.shortcut); writer.Write(context.rainbow); }
        private static CheckpointNativeContext ReadCheckpointNativeContext(BinaryReader reader)
        { return new CheckpointNativeContext { value = reader.ReadByte(), mode = reader.ReadByte(), shortcut = reader.ReadInt32(), rainbow = ReadCheckpointBool(reader) }; }
        private void WriteRunStatsRecord(byte[] bytes, int offset, int slot, PlayerRunStats stats) { bytes[offset] = (byte)slot; }
        private static PlayerRunStats ReadRunStatsRecord(byte[] bytes, int offset) { return bytes[offset] <= MaxPeers ? new PlayerRunStats() : null; }
        private Guid participantId = Guid.NewGuid(), hostId = Guid.NewGuid(), clientHostTransfer, wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid();
        private HostCheckpoint clientHostCheckpoint;
        private sealed class CheckpointReceiver { public byte[] bytes; }
        private CheckpointReceiver clientHostReceiver;
        private byte[] receivedCheckpoint;
        private int recoveryErrors;
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? hostId : participantId; }
        private static Guid ReadParticipantId(byte[] bytes, int offset) { byte[] id = new byte[16]; Array.Copy(bytes, offset, id, 0, 16); return new Guid(id); }
        private bool ReceiveCheckpointChunk(ref CheckpointReceiver receiver, byte[] packet) { receiver = new CheckpointReceiver { bytes = receivedCheckpoint }; return true; }
        private void SetRecoveryError(string message) { recoveryErrors++; }

        private sealed class RecoveryInventory { public float health = 1f, armor; }
        private sealed class NpcShopPersonal { }
        private sealed class GunSoulRecovery { public bool waiting; }
        private uint clientGunSoulRecoverySequence;
        private bool localCloneWaiting, localGunSoulWaiting;
        private int npcShopPurchasing;
        private void CompleteGunSoulWorldRecovery() { }
        private sealed class NpcShopRecovery { public NpcShopPersonal personal; }
        private static void RestoreNpcShopPersonal(PlayerController player, NpcShopPersonal saved)
        { if (saved != null) throw new NotSupportedException("No personal shop state in Ark fixture"); }
        private sealed class ClientRecoveryJournal
        {
            public Guid identity, host;
            public uint epoch;
            public byte slot;
            public int floor;
            public RecoveryInventory inventory = new RecoveryInventory();
            public NpcShopRecovery shop;
            public GunSoulRecovery gunSoul;
            public PlayerVitals vitals = new PlayerVitals();
        }
        private ClientRecoveryJournal pendingClientJournal;
        private ClientInventoryPreparation clientInventoryPreparation;
        private bool recoveryRuntimeEnabled = true, clientRecoveryApplied;
        private int inventoryRestores;
        private static bool NativePlayerInputReady(PlayerController player) { return player.CurrentInputState == PlayerInputState.AllInput; }
        private static void ValidateClientRecoveryAssets(ClientRecoveryJournal journal) { }
        private void PrepareNpcOxRecovery(ClientRecoveryJournal journal) { }
        private static byte[] EncodeClientJournal(ClientRecoveryJournal journal) { return BitConverter.GetBytes(journal.floor); }
        private void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory, GunSoulRecovery gunSoul = null)
        {
            inventoryRestores++; events.Add("restore-inventory");
            player.healthHaver.health = inventory.health; player.healthHaver.Armor = inventory.armor;
            SeedEquipment(player);
        }
        private sealed class ClientRecoveryHandshake { public bool hostResume; public ClientRecoveryJournal journal; public int floor; }
        private sealed class ClientJournalRestore { }
        private ClientRecoveryHandshake clientRecoveryHandshake;
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController, ClientJournalRestore>();
        private readonly Dictionary<PlayerController, ClientRecoveryCompletion> clientRecoveryCompletions = new Dictionary<PlayerController, ClientRecoveryCompletion>();
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private PlayerController coopProtectedPlayer, recoveryProtectedPlayer;
        private int coopProtectedPlayerId, nextDropId;
        private bool coopSavedPreventDamage, coopSavedCollisions;
        private Color coopSavedColor;
        private Vector2 localDownAnchor;
        private float localGhostSpeed, localRecoveryStart, vitalsSendTimer;
        private byte localLifePhase;
        private const byte LifeReasonFloorLoad = 1, LifePhaseAlive = 0, LifePhaseRecovering = 2;
        private const string RecoveryInput = "etgm-recovery";
        private uint nextHitSequence, localRescueSequence, nextPlayerShotId, nextPlayerMeshId, clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch;
        private PlayerVitals localVitals = new PlayerVitals();
        private static void RequireClientRecoveryCompletion(ClientRecoveryCompletion completion)
        { RequireRecovery(completion.player != null && completion.health == completion.player.healthHaver, "fixture completion owner"); }
        private void RecoverCoopPitFall(PlayerController player) { }
        private void ApplyCoopDowningNative(PlayerController player, Action validate) { validate(); player.IsGhost = true; }
        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool owned, bool damage, bool collisions, Color color, Action validate)
        { validate(); player.IsGhost = false; }

        private static int checks;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }
        private static bool Rejects(Action action)
        { try { action(); return false; } catch (InvalidDataException) { return true; } }
        private static void SeedEquipment(PlayerController player)
        {
            player.inventory.guns.Clear(); player.inventory.guns.Add(new Gun { PickupObjectId = 901 });
            player.passiveItems.Clear(); player.passiveItems.Add(new PassiveItem { PickupObjectId = 902 });
            player.activeItems.Clear(); player.activeItems.Add(new PlayerItem { PickupObjectId = 903 });
            player.CharacterUsesRandomGuns = true; player.IsVisible = false;
            player.SetInputOverride("ark"); player.SetInputOverride("other");
        }
        private static void Fresh(bool client)
        {
            Instance = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            PickupObjectDatabase.Items.Clear();
            foreach (PickupObject item in new PickupObject[] { new Gun { PickupObjectId = 300 }, new Gun { PickupObjectId = 301 },
                new PlayerItem { PickupObjectId = 401 }, new PassiveItem { PickupObjectId = 501 } }) PickupObjectDatabase.Items[item.PickupObjectId] = item;
            PlayerController player = new PlayerController(); SeedEquipment(player);
            GameManager.Instance = new GameManager { PrimaryPlayer = player, AllPlayers = new[] { player } };
            GameStatsManager.Instance = new GameStatsManager();
            GameManager.IsCoopPast = GameManager.IsGunslingerPast = ArkController.IsResettingPlayers = false;
            foreach (string scene in new[] { "tt_castle", "tt_forge", "tt_bullethell" })
                GameManager.Instance.dungeonFloors.Add(new GameLevelDefinition { dungeonSceneName = scene, dungeonPrefabPath = "Base_" + scene });
            foreach (string scene in new[] { "fs_pilot", "fs_coop", "fs_robot", "tt_tutorial" })
                GameManager.Instance.customFloors.Add(new GameLevelDefinition { dungeonSceneName = scene, dungeonPrefabPath = "Base_" + scene });
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.A;
        }
        private static FloorDescriptor Floor(string scene, byte mode, byte reset)
        {
            return new FloorDescriptor { epoch = 42, generation = 2, seed = 52, scene = scene, pastMode = mode, arkReset = reset,
                nextIndex = scene == "tt_bullethell" ? 3 : scene == "tt_castle" ? 1 : 2 };
        }
        private static void CheckFactory(PlayerController player, string label)
        {
            Check(player.inventory.guns.Count == 1 && player.inventory.guns[0].PickupObjectId == 301, label + " final fight gun");
            Check(player.passiveItems.Count == 1 && player.passiveItems[0].PickupObjectId == 501
                && player.activeItems.Count == 1 && player.activeItems[0].PickupObjectId == 401, label + " native item replacement crosses pickup hooks");
            Check(player.healthHaver.health == 6f && !player.CharacterUsesRandomGuns && player.IsVisible && player.inputs.Count == 0,
                label + " heals and releases Ark presentation");
            Check(player.drops.Count == 2 && player.drops.TrueForAll(debris => debris.gameObject.destroyed)
                && player.dropSawReset && player.pickupSawReset, label + " temporary native drops destroyed under reset flag");
        }
        private static void InstallEquipmentHooks(Harmony harmony)
        {
            foreach (string name in new[] { "DropPassiveItem", "DropActiveItem" })
                harmony.Patch(typeof(PlayerController).GetMethod(name),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EquipmentDropAllowedPrefix")),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EquipmentDroppedPostfix")));
            foreach (Type type in new[] { typeof(PassiveItem), typeof(PlayerItem) })
                harmony.Patch(type.GetMethod("Pickup"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EquipmentPickupPrefix")));
        }
        private static void TestEntryReset()
        {
            Fresh(false);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            new ArkController().NativeReset(false);
            CheckFactory(player, "native factory");
            Check(Instance.pendingArkReset == 1 && !ArkController.IsResettingPlayers, "host native reset hook records factory action");
            Check(Instance.pendingLocalDrops.Count == 0 && Instance.localDropsObserved == 0,
                "host factory temporary debris never becomes network drop");
            GameManager.IsCoopPast = true;
            FloorDescriptor first = Instance.DescribeNativeDestination("fs_coop", false);
            FloorDescriptor again = Instance.DescribeNativeDestination("fs_coop", false);
            Check(first.pastMode == 1 && first.arkReset == 1 && again.arkReset == 1 && Instance.pendingArkReset == 1,
                "description captures coop mode without consuming pending reset");
            Instance.BeginHostFloor(first);
            Check(Instance.pendingArkReset == 0 && Instance.currentFloorDescriptor.arkReset == 1
                && Instance.DescribeNativeDestination("fs_coop", false).arkReset == 0, "host commit consumes pending reset once");
            Fresh(false); player = GameManager.Instance.PrimaryPlayer;
            new ArkController().NativeReset(true);
            Check(Instance.pendingArkReset == 2 && player.inventory.destroys == 0 && player.inventory.guns[0].PickupObjectId == 901
                && player.healthHaver.health == 1f && player.CharacterUsesRandomGuns && player.IsVisible && player.inputs.Count == 0,
                "native gunslinger reset keeps equipment health and random guns");
            GameManager.IsGunslingerPast = true;
            first = Instance.DescribeNativeDestination("tt_bullethell", false);
            Check(first.pastMode == 2 && first.arkReset == 2, "description separates gunslinger hell from ordinary hell");
            Instance.BeginHostFloor(first);
            Instance.hostFloorCounter = 0; Instance.nextFloorRestartsRun = true; Instance.teamCloneSlot = 1;
            first = Instance.DescribeNativeDestination("tt_castle", false);
            Check(first.pastMode == 2 && first.arkReset == 0 && first.restart && first.cloneSlot == 1,
                "Clone description retains persistent gunslinger mode outside hell");
            Fresh(true); ArkResetPlayersPrefix(false);
            Check(Instance.pendingArkReset == 0, "client reset prefix cannot record host route action");
            Instance.IsClient = false; Instance.hosting = false; ArkResetPlayersPrefix(true);
            Check(Instance.pendingArkReset == 0, "nonhost reset prefix cannot record route action");
            Instance.hosting = true; Instance.sessionStarted = false; ArkResetPlayersPrefix(false);
            Check(Instance.pendingArkReset == 0, "inactive reset prefix leaves pending action empty");
            Fresh(true); player = GameManager.Instance.PrimaryPlayer;
            PassiveItem ordinary = player.passiveItems[0];
            Check(player.DropPassiveItem(ordinary) != null && Instance.persisted == 1 && Instance.pendingLocalDrops.Count == 1,
                "ordinary drop retains persistence and shared observation");
            Instance.allowPersistence = false;
            Check(player.DropActiveItem(player.activeItems[0], 4f, true) == null && player.activeItems.Count == 1,
                "ordinary failed persistence retains item");
            Instance.allowPickup = false;
            new PassiveItem { PickupObjectId = 999 }.Pickup(player);
            Check(!player.HasPassiveItem(999) && Instance.decisions == 1, "ordinary pickup still uses arbitration");
            Instance.allowPickup = true;
            new PassiveItem { PickupObjectId = 999 }.Pickup(player);
            Check(player.HasPassiveItem(999) && Instance.decisions == 2, "ordinary permitted pickup reaches native endpoint");
        }

        private static void TestDescriptors()
        {
            for (byte mode = 0; mode <= 3; mode++)
            {
                foreach (byte reset in new byte[] { 0, 1, 2 })
                {
                    if (reset == 2 && (mode & 2) == 0) continue;
                    Fresh(true);
                    FloorDescriptor floor = Floor(reset == 1 ? "fs_coop" : "tt_bullethell", mode, reset);
                    byte[] packet = BuildFloorDescriptor(floor);
                    Check(packet[7] == (byte)(mode | (reset << 2)), "wire packs mode and reset " + mode + "/" + reset);
                    Instance.AcceptFloorDescriptor(packet);
                    Check(Instance.currentFloorDescriptor != null && Instance.currentFloorDescriptor.pastMode == mode
                        && Instance.currentFloorDescriptor.arkReset == reset, "receiver preserves route fields " + mode + "/" + reset);
                    FloorDescriptor accepted = Instance.currentFloorDescriptor;
                    int clears = Instance.enemyClears;
                    Instance.AcceptFloorDescriptor(packet);
                    Check(ReferenceEquals(accepted, Instance.currentFloorDescriptor) && Instance.enemyClears == clears,
                        "same generation descriptor does not repeat admission " + mode + "/" + reset);
                    GameManager.IsCoopPast = (mode & 1) == 0; GameManager.IsGunslingerPast = (mode & 2) == 0;
                    InvokeNativeFloorDestination(accepted);
                    Check(GameManager.Instance.loadedCoop == ((mode & 1) != 0)
                        && GameManager.Instance.loadedGunslinger == ((mode & 2) != 0), "loader applies mode before native call " + mode + "/" + reset);
                }
            }
            Fresh(true);
            FloorDescriptor ordinary = Floor("tt_bullethell", 0, 0);
            GameManager.IsGunslingerPast = true;
            GameManager.Instance.SetNextLevelIndex(3);
            Check(!NativeFloorDestinationMatches(ordinary, GameManager.Instance, GameManager.Instance.GetLevelDefinitionFromName(ordinary.scene)),
                "same hell scene with stale gunslinger mode is not ready");
            InvokeNativeFloorDestination(ordinary);
            GameManager.Instance.SetNextLevelIndex(3);
            Check(!GameManager.IsGunslingerPast && NativeFloorDestinationMatches(ordinary, GameManager.Instance,
                GameManager.Instance.GetLevelDefinitionFromName(ordinary.scene)), "ordinary hell clears stale mode and matches destination");
            FloorDescriptor clone = Floor("tt_castle", 2, 0);
            InvokeNativeFloorDestination(clone);
            Check(GameManager.Instance.loadedScene == "tt_castle" && GameManager.Instance.loadedGunslinger,
                "loader preserves gunslinger mode on Clone castle");
            foreach (FloorDescriptor invalid in new[] { Floor("tt_castle", 0, 1), Floor("tt_bullethell", 0, 2), Floor("fs_pilot", 2, 2) })
            {
                Fresh(true); Instance.AcceptFloorDescriptor(BuildFloorDescriptor(invalid));
                Check(Instance.currentFloorDescriptor == null, "invalid reset destination rejected " + invalid.scene + "/" + invalid.arkReset);
            }
            Fresh(true);
            byte[] reserved = BuildFloorDescriptor(ordinary); reserved[7] = 12;
            Instance.AcceptFloorDescriptor(reserved);
            Check(Instance.currentFloorDescriptor == null, "unknown reset action rejected by decoder");
        }

        private static void TestClientLoad()
        {
            Fresh(true);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            byte[] packet = BuildFloorDescriptor(Floor("fs_pilot", 0, 1));
            Instance.clearEnemiesAction = delegate { Instance.clientArkReset = 0; };
            Instance.AcceptFloorDescriptor(packet);
            Check(Instance.clientArkReset == 1 && player.inventory.destroys == 0, "admission records reset after cleanup without resetting player");
            Instance.authorityReady = false; Instance.TickExplicitFloor(0.1f);
            Check(player.inventory.destroys == 0 && Instance.clientArkReset == 1, "snapshot wait retains deferred reset");
            Instance.authorityReady = true; Instance.continuationReady = false; Instance.TickExplicitFloor(0.1f);
            Check(player.inventory.destroys == 0 && Instance.clientArkReset == 1, "continuation preparation precedes reset");
            Instance.continuationReady = true;
            GameManager.Instance.throwNextLoad = true;
            bool resetBeforeLoad = false;
            GameManager.Instance.onLoad = delegate { resetBeforeLoad = player.inventory.guns[0].PickupObjectId == 301 && !ArkController.IsResettingPlayers; };
            Instance.TickExplicitFloor(0.1f);
            Check(resetBeforeLoad, "factory reset finishes before native loader");
            CheckFactory(player, "client factory");
            Check(Instance.clientArkReset == 0 && Instance.clientLoadingFloor == null && !Instance.followingHostLoad,
                "failed native load consumes reset and closes follow window");
            Instance.AcceptFloorDescriptor(packet);
            Instance.TickExplicitFloor(2f);
            Check(player.inventory.destroys == 1 && player.drops.Count == 2 && GameManager.Instance.loads == 2,
                "duplicate descriptor and native retry do not repeat factory reset");
            Check(Instance.pendingLocalDrops.Count == 0 && Instance.decisions == 0 && Instance.persisted == 0,
                "client factory bypasses recovery gates without creating payment or network drops");
            Fresh(true); player = GameManager.Instance.PrimaryPlayer;
            Instance.AcceptFloorDescriptor(BuildFloorDescriptor(Floor("tt_bullethell", 2, 2)));
            Instance.TickExplicitFloor(0.1f);
            Check(player.inventory.destroys == 0 && player.inventory.guns[0].PickupObjectId == 901 && player.HasActiveItem(903)
                && player.HasPassiveItem(902) && player.healthHaver.health == 1f && player.IsVisible && player.inputs.Count == 0,
                "client gunslinger keeps equipment and health while releasing Ark input");
            foreach (string condition in new[] { "downed", "ghost", "dead", "resume", "new-session" })
            {
                Fresh(true); player = GameManager.Instance.PrimaryPlayer;
                FloorDescriptor floor = Floor("fs_pilot", 0, 1);
                if (condition == "downed") Instance.localDowned = true;
                if (condition == "ghost") player.IsGhost = true;
                if (condition == "dead") player.healthHaver.health = 0f;
                if (condition == "resume") floor.resume = true;
                if (condition == "new-session") floor.epoch++;
                Instance.AcceptFloorDescriptor(BuildFloorDescriptor(floor));
                Check(Instance.clientArkReset == 0, "ineligible arrival does not arm normal reset " + condition);
                Instance.localDowned = player.IsGhost = false; player.healthHaver.health = 1f;
                Instance.TickExplicitFloor(0.1f);
                Check(player.inventory.destroys == 0, "load never rechecks an initially ineligible arrival into reset " + condition);
            }
        }

        private static HostCheckpoint Checkpoint(FloorDescriptor floor)
        {
            HostCheckpoint checkpoint = new HostCheckpoint { id = Guid.NewGuid(), host = Instance.hostId, created = DateTime.UtcNow.Ticks,
                epoch = floor.epoch, floor = floor, layout = 1, incomeBranch = Guid.NewGuid(), native = new CheckpointNativeContext { value = 71, rainbow = floor.rainbow } };
            for (byte slot = 0; slot <= 1; slot++)
            {
                Guid identity = Instance.ParticipantForSlot(slot);
                checkpoint.players.Add(slot, new CheckpointPlayer { identity = identity, slot = slot });
                checkpoint.stats.Add(slot, new PlayerRunStats());
                checkpoint.lives.Add(slot, new CoopLife { identity = identity });
            }
            return checkpoint;
        }
        private static void DeliverCheckpoint(HostCheckpoint checkpoint)
        {
            Instance.clientHostCheckpoint = null; Instance.clientHostTransfer = Guid.Empty; Instance.clientHostReceiver = null;
            Instance.receivedCheckpoint = EncodeHostCheckpoint(checkpoint);
            byte[] packet = new byte[32];
            Array.Copy(BitConverter.GetBytes(Instance.sessionEpoch), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(Instance.myFloor), 0, packet, 12, 4);
            Array.Copy(checkpoint.id.ToByteArray(), 0, packet, 16, 16);
            Instance.HandleHostRestoreChunk(packet);
        }
        private static void TestCheckpoint()
        {
            Fresh(true);
            Check(HostCheckpointFormat == 16 && CompatibilityRevision >= 322, "route layout uses host format 16 and rat-compatible revision");
            foreach (FloorDescriptor floor in new[] { Floor("tt_bullethell", 0, 0), Floor("tt_bullethell", 2, 2),
                Floor("fs_coop", 1, 1), Floor("tt_castle", 2, 0) })
            {
                HostCheckpoint checkpoint = Checkpoint(floor);
                byte[] packed = PackRecoveryFile(1, EncodeHostCheckpoint(checkpoint));
                HostCheckpoint decoded = DecodeHostCheckpoint(UnpackRecoveryFile(1, packed));
                Check(decoded != null && decoded.floor.scene == floor.scene && decoded.floor.pastMode == floor.pastMode
                    && decoded.floor.arkReset == floor.arkReset && decoded.native.value == 71 && decoded.players.Count == 2,
                    "checkpoint envelope preserves route and following sections " + floor.scene + "/" + floor.arkReset);
                packed[4] = 13; packed[5] = 0;
                Check(UnpackRecoveryFile(1, packed) == null, "old host format rejected before decoding route layout");
            }
            HostCheckpoint invalid = Checkpoint(Floor("tt_bullethell", 0, 2));
            Check(Rejects(delegate { EncodeHostCheckpoint(invalid); }), "checkpoint encoder rejects impossible keep-equipment route");
            Fresh(true);
            Instance.clientHostResumeRequired = true; Instance.myFloor = 2;
            Instance.currentFloorDescriptor = Floor("tt_bullethell", 2, 0);
            Instance.currentFloorDescriptor.resume = true;
            HostCheckpoint matching = Checkpoint(Floor("tt_bullethell", 2, 0));
            DeliverCheckpoint(matching);
            Check(Instance.clientHostCheckpoint != null && Instance.recoveryErrors == 0, "restore accepts matching persistent route mode");
            matching.floor.arkReset = 2; DeliverCheckpoint(matching);
            Check(Instance.clientHostCheckpoint != null && Instance.clientHostCheckpoint.floor.arkReset == 2
                && Instance.currentFloorDescriptor.arkReset == 0 && Instance.recoveryErrors == 0,
                "host resume accepts historical checkpoint reset action with action-free descriptor");
            matching.floor.arkReset = 0; matching.floor.pastMode = 0; DeliverCheckpoint(matching);
            Check(Instance.clientHostCheckpoint == null && Instance.recoveryErrors == 1, "restore rejects same-scene different Past mode");
        }

        private static void RecoveryArrival(string scene, byte mode, byte reset, int savedFloor, byte flags)
        {
            Fresh(true);
            Instance.clientRecoveryRequired = true;
            Instance.pendingClientJournal = new ClientRecoveryJournal { identity = Instance.participantId, host = Instance.hostId,
                epoch = Instance.sessionEpoch, slot = Instance.mySlot, floor = savedFloor, vitals = new PlayerVitals { flags = flags } };
            Instance.AcceptFloorDescriptor(BuildFloorDescriptor(Floor(scene, mode, reset)));
        }
        private static ClientRecoveryCompletion Completion(PlayerController player, bool hostDown)
        {
            return new ClientRecoveryCompletion { player = player, health = player.healthHaver, playerId = player.GetInstanceID(),
                handshake = new ClientRecoveryHandshake(), before = new PlayerVitals { sequence = 2 },
                after = new PlayerVitals { sequence = 6, damageTaken = 12, armorLost = 3, deaths = 4 },
                lifeBefore = new CoopLife { downed = hostDown, deaths = 4, revivedDeaths = hostDown ? 3 : 4 },
                nativeHealth = player.healthHaver.health, nativeArmor = player.healthHaver.Armor, nativeMaximum = player.healthHaver.maximum,
                forceZero = player.ForceZeroHealthState, nextHit = 8, nextDrop = 9, nextRescue = 10, nextShot = 11, nextMesh = 12 };
        }
        private static void TestRecovery()
        {
            RecoveryArrival("fs_pilot", 0, 1, 1, 0);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GameManager.Instance.throwNextLoad = true;
            Instance.TickExplicitFloor(0.1f);
            CheckFactory(player, "cross-floor recovery factory");
            Check(Instance.inventoryRestores == 1 && Instance.clientInventoryPreparation.completed
                && Instance.clientRecoveryArkFactoryReset, "cross-floor restore records completed factory preparation");
            Instance.TickExplicitFloor(2f);
            Check(Instance.inventoryRestores == 1 && player.inventory.destroys == 1 && GameManager.Instance.loads == 2,
                "cross-floor retry never reapplies saved inventory or factory reset");
            ClientRecoveryCompletion completion = Completion(player, false);
            Instance.ApplyClientRecoveryCompletion(completion, new PlayerVitals { sequence = 5, health = 1f, armor = 0f });
            Instance.PublishClientRecoveryCompletion(completion);
            Check(player.healthHaver.health == 6f && Instance.localVitals.health == 6f && Instance.localVitals.maximum == 6f,
                "newer ACK old health cannot overwrite factory full health and published vitals");
            Check(Instance.localVitals.damageTaken == 12 && Instance.localVitals.armorLost == 3 && Instance.localVitals.deaths == 4
                && player.DeathsThisRun == 4 && Instance.nextHitSequence == 8 && Instance.nextDropId == 9,
                "factory ACK retains captured statistics deaths and recovery counters");
            Check(!Instance.clientRecoveryRequired && Instance.clientInventoryPreparation == null
                && !Instance.clientRecoveryArkFactoryReset && completion.completed,
                "factory ACK publishes and clears preparation");
            RecoveryArrival("fs_robot", 0, 1, 1, 0); player = GameManager.Instance.PrimaryPlayer;
            player.characterIdentity = PlayableCharacters.Robot; player.ForceZeroHealthState = true;
            player.healthHaver.maximum = 0f; Instance.pendingClientJournal.inventory.armor = 1f;
            Instance.TickExplicitFloor(0.1f);
            completion = Completion(player, false);
            Instance.ApplyClientRecoveryCompletion(completion, new PlayerVitals { sequence = 5, armor = 1f });
            Instance.PublishClientRecoveryCompletion(completion);
            Check(player.healthHaver.Armor == 6f && Instance.localVitals.armor == 6f,
                "factory robot armor survives newer ACK old armor");
            RecoveryArrival("fs_pilot", 0, 1, 1, 0); player = GameManager.Instance.PrimaryPlayer;
            Instance.TickExplicitFloor(0.1f); completion = Completion(player, true);
            Instance.ApplyClientRecoveryCompletion(completion, new PlayerVitals { sequence = 5, health = 1f });
            Instance.PublishClientRecoveryCompletion(completion);
            Check(player.healthHaver.IsDead && Instance.localDowned && (Instance.localVitals.flags & 1) != 0,
                "host outstanding death still overrides factory heal");
            foreach (string scenario in new[] { "same-floor", "downed-journal", "dead-body", "host-resume", "gunslinger", "ordinary" })
            {
                RecoveryArrival(scenario == "gunslinger" || scenario == "ordinary" ? "tt_bullethell" : "fs_pilot",
                    scenario == "gunslinger" ? (byte)2 : (byte)0,
                    scenario == "gunslinger" ? (byte)2 : scenario == "ordinary" ? (byte)0 : (byte)1,
                    scenario == "same-floor" ? 2 : 1, scenario == "downed-journal" ? (byte)1 : (byte)0);
                player = GameManager.Instance.PrimaryPlayer;
                if (scenario == "dead-body") Instance.pendingClientJournal.inventory.health = 0f;
                if (scenario == "host-resume") Instance.clientHostResumeRequired = true;
                Instance.TickExplicitFloor(0.1f);
                Check(player.inventory.destroys == 0 && !Instance.clientRecoveryArkFactoryReset,
                    "recovery avoids factory reset " + scenario);
                if (scenario == "same-floor")
                {
                    Check(Instance.inventoryRestores == 0 && Instance.clientInventoryPreparation == null,
                        "same-floor journal bypasses pre-load inventory restore and factory reset");
                    Instance.clientLoadingFloor = null;
                    Instance.TickExplicitFloor(0.1f);
                    Check(Instance.inventoryRestores == 0 && player.inventory.destroys == 0,
                        "same-floor journal load retry does not replay inventory or factory reset");
                }
                if (scenario == "gunslinger")
                {
                    Check(player.IsVisible && player.inputs.Count == 0 && player.HasActiveItem(903), "gunslinger recovery releases Ark with saved equipment");
                    completion = Completion(player, false);
                    Instance.ApplyClientRecoveryCompletion(completion, new PlayerVitals { sequence = 5, health = 2f, armor = 3f });
                    Instance.PublishClientRecoveryCompletion(completion);
                    Check(player.healthHaver.health == 2f && player.healthHaver.Armor == 3f && Instance.localVitals.health == 2f,
                        "nonfactory recovery still applies newer authoritative health and armor");
                }
            }
        }

        private static void TestAppliedRecoveryTransition()
        {
            foreach (byte reset in new byte[] { 1, 2 })
            {
                RecoveryArrival("tt_bullethell", 0, 0, 1, 0);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                ClientRecoveryJournal oldJournal = Instance.pendingClientJournal;
                Instance.TickExplicitFloor(0.1f);
                Check(Instance.inventoryRestores == 1 && Instance.clientInventoryPreparation != null
                    && Instance.clientInventoryPreparation.completed && player.HasPassiveItem(902)
                    && player.HasActiveItem(903) && player.healthHaver.health == oldJournal.inventory.health,
                    "old journal inventory installed before pending-ACK transition " + reset);
                Instance.nativeReady = true;
                Instance.TickExplicitFloor(0.1f);
                Check(Instance.lastFollowedFloor == 2 && Instance.clientLoadingFloor == null,
                    "restored previous floor completes native load before next Ark " + reset);
                Instance.clientRecoveryApplied = true;
                Instance.nativeReady = false;
                Gun currentGun = new Gun { PickupObjectId = 911 };
                PassiveItem currentPassive = new PassiveItem { PickupObjectId = 912 };
                PlayerItem currentActive = new PlayerItem { PickupObjectId = 913 };
                player.inventory.guns.Clear(); player.inventory.guns.Add(currentGun);
                player.passiveItems.Clear(); player.passiveItems.Add(currentPassive);
                player.activeItems.Clear(); player.activeItems.Add(currentActive);
                player.healthHaver.health = 2f;
                player.IsVisible = false; player.SetInputOverride("ark");
                FloorDescriptor next = Floor(reset == 1 ? "fs_pilot" : "tt_bullethell", reset == 1 ? (byte)0 : (byte)2, reset);
                next.generation = 3;
                byte[] packet = BuildFloorDescriptor(next);
                Instance.AcceptFloorDescriptor(packet);
                Check(Instance.clientRecoveryRequired && Instance.clientRecoveryApplied && Instance.clientArkReset == reset
                    && Instance.myFloor == 3 && Instance.inventoryRestores == 1
                    && ReferenceEquals(Instance.pendingClientJournal, oldJournal),
                    "applied recovery awaiting ACK admits next-floor Ark action " + reset);
                GameManager.Instance.throwNextLoad = true;
                Instance.TickExplicitFloor(0.1f);
                Check(Instance.inventoryRestores == 1 && Instance.clientArkReset == 0 && Instance.clientLoadingFloor == null
                    && Instance.recoveryErrors == 0, "applied next-floor reset does not reinstall old journal before load retry " + reset);
                if (reset == 1) CheckFactory(player, "applied recovery next-floor factory");
                else Check(player.inventory.destroys == 0 && ReferenceEquals(player.inventory.guns[0], currentGun)
                    && ReferenceEquals(player.passiveItems[0], currentPassive) && ReferenceEquals(player.activeItems[0], currentActive)
                    && player.healthHaver.health == 2f && player.CharacterUsesRandomGuns && player.IsVisible && player.inputs.Count == 0,
                    "applied recovery next-floor keep preserves progressed equipment and health");
                Check(Instance.clientRecoveryArkFactoryReset == (reset == 1), "next-floor action records pending-ACK factory protection " + reset);
                Instance.AcceptFloorDescriptor(packet);
                Instance.TickExplicitFloor(2f);
                Check(Instance.inventoryRestores == 1 && player.inventory.destroys == (reset == 1 ? 1 : 0)
                    && player.drops.Count == (reset == 1 ? 2 : 0) && GameManager.Instance.loads == 3,
                    "applied recovery duplicate descriptor and retry never repeat reset or journal install " + reset);
                ClientRecoveryCompletion completion = Completion(player, false);
                Instance.ApplyClientRecoveryCompletion(completion, new PlayerVitals { sequence = 5, health = 1f, armor = 2f });
                Instance.PublishClientRecoveryCompletion(completion);
                Check(player.healthHaver.health == (reset == 1 ? 6f : 1f)
                    && player.healthHaver.Armor == (reset == 1 ? 0f : 2f)
                    && Instance.localVitals.health == player.healthHaver.health && Instance.localVitals.armor == player.healthHaver.Armor,
                    "applied next-floor ACK preserves factory body or applies keep-route authority " + reset);
                Check(!Instance.clientRecoveryArkFactoryReset && Instance.clientInventoryPreparation == null
                    && !Instance.clientRecoveryRequired && completion.completed,
                    "applied next-floor ACK clears factory protection and preparation " + reset);
            }

            RecoveryArrival("tt_bullethell", 0, 0, 1, 0);
            PlayerController sameFloorPlayer = GameManager.Instance.PrimaryPlayer;
            Instance.TickExplicitFloor(0.1f);
            Instance.nativeReady = true; Instance.TickExplicitFloor(0.1f);
            Check(Instance.inventoryRestores == 1 && Instance.lastFollowedFloor == 2,
                "same-floor replay probe starts with installed journal and completed floor");
            Instance.clientRecoveryApplied = true;
            Instance.currentFloorDescriptor = null;
            sameFloorPlayer.IsVisible = false; sameFloorPlayer.SetInputOverride("ark");
            Instance.AcceptFloorDescriptor(BuildFloorDescriptor(Floor("tt_bullethell", 2, 2)));
            Check(Instance.currentFloorDescriptor != null && Instance.clientArkReset == 0,
                "same-floor applied journal does not arm historical Ark action");
            Instance.TickExplicitFloor(0.1f);
            Check(Instance.inventoryRestores == 1 && sameFloorPlayer.inventory.destroys == 0
                && !sameFloorPlayer.IsVisible && sameFloorPlayer.inputs.Contains("ark") && GameManager.Instance.loads == 1,
                "same-floor applied journal does not replay input release reset or inventory");
        }

        public static int Main()
        {
            try
            {
                Fresh(false);
                Harmony harmony = new Harmony("etgm.1018.ark.route");
                Instance.InstallArkResetTestHook(harmony); InstallEquipmentHooks(harmony);
                TestEntryReset(); TestDescriptors(); TestClientLoad(); TestCheckpoint(); TestRecovery(); TestAppliedRecoveryTransition();
                TestShortcutRoutes();
                Console.WriteLine("ARK_ROUTE checks=" + checks + " failures=0 boundary=EXTRACTED_METHODS_ENGINE_STANDINS");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
        }
    }
}
