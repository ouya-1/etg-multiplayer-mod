using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Dungeonator;
using EtgMultiplayerMod;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        private static int nextInstance;
        private readonly int instance = ++nextInstance;
        public int GetInstanceID() { return instance; }
        public static readonly List<Object> Objects = new List<Object>();
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            List<T> found = new List<T>();
            foreach (Object item in Objects) if (item is T) found.Add((T)item);
            return found.ToArray();
        }
        public static void Destroy(Object value, float delay)
        {
            GameObject target = (GameObject)value;
            target.DestroyCalls++;
            target.DestroyDelay = delay;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public readonly List<Component> Components = new List<Component>();
        public bool activeSelf = true;
        public void SetActive(bool active) { activeSelf = active; }
        public int DestroyCalls;
        public float DestroyDelay;
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in Components) if (component is T) return component as T;
            return null;
        }
    }
    public class Transform { public Vector3 position; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator *(Vector2 vector, float scale) { return new Vector2(vector.x * scale, vector.y * scale); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Time { public static float unscaledTime; }
    public static class Random { public static float value = 0.75f; }
    public static class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Clamp(float value, float low, float high) { return Max(low, Min(high, value)); }
    }
}

namespace HarmonyLib
{
    public class Harmony
    {
        public readonly List<MethodInfo> Prefixes = new List<MethodInfo>();
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null, HarmonyMethod finalizer = null)
        {
            if (prefix != null) Prefixes.Add(prefix.Method);
        }
    }
    public class HarmonyMethod
    {
        public MethodInfo Method;
        public HarmonyMethod(MethodInfo method) { Method = method; }
    }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, (BindingFlags)60); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, (BindingFlags)60); }
        public static MethodInfo Method(Type type, string name, Type[] arguments)
        { return type.GetMethod(name, (BindingFlags)60, null, arguments, null); }
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public static IntVector2 operator +(IntVector2 left, IntVector2 right) { return new IntVector2(left.x + right.x, left.y + right.y); }
    public static IntVector2 operator *(IntVector2 value, int scale) { return new IntVector2(value.x * scale, value.y * scale); }
}
namespace Pathfinding { public enum CellTypes { FLOOR } }
public delegate bool CellValidator(IntVector2 cell);
namespace Dungeonator
{
    public enum CellType { FLOOR, PIT }
    public class Cell { public CellType type; public bool isOccupied; }
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public static RoomHandler Current;
        public readonly RoomArea area = new RoomArea();
        public readonly List<Chest> Deregistered = new List<Chest>();
        public Chest Selected;
        public int Selections;
        public bool CanPlace = true;
        public IntVector2 Placement = new IntVector2(30, 40);
        public readonly Queue<bool> PlacementOutcomes = new Queue<bool>();
        public int PlacementAttempts;
        public object GetNearestInteractable(Vector2 position, float range, PlayerController player) { Selections++; return Selected; }
        public void DeregisterInteractable(Chest chest) { Deregistered.Add(chest); }
        public bool IsRegistered(Chest chest) { return !Deregistered.Contains(chest); }
        public IntVector2? GetRandomAvailableCell(IntVector2 size, Pathfinding.CellTypes types,
            bool canPassOccupied, CellValidator cellValidator)
        {
            PlacementAttempts++;
            bool available = PlacementOutcomes.Count > 0 ? PlacementOutcomes.Dequeue() : CanPlace;
            return available ? new IntVector2?(Placement) : null;
        }
    }
    public class DungeonData
    {
        public RoomHandler Entrance;
        private readonly Cell cell = new Cell();
        public Cell this[IntVector2 position] { get { return cell; } }
        public bool CheckInBoundsAndValid(IntVector2 position) { return true; }
    }
    public class Dungeon { public static bool IsGenerating; public DungeonData data = new DungeonData(); }
    public static class RoomExtensions
    {
        public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return RoomHandler.Current; }
        public static RoomHandler GetAbsoluteRoom(this Vector2 position) { return RoomHandler.Current; }
    }
}
public enum CustomSynergyType { DOUBLE_TELEPORTERS }
public class PlayerController
{
    public readonly List<ChestTeleporterItem> activeItems = new List<ChestTeleporterItem>();
    public RoomHandler CurrentRoom;
    public Vector2 CenterPosition;
    public bool DoubleTeleporters;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return DoubleTeleporters; }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon;
    public enum LevelOverrideState { NONE, CHARACTER_PAST }
    public LevelOverrideState CurrentLevelOverrideState;
}
public static class BraveTime { public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } } }
public class Renderer { public bool enabled = true; }
public class Sprite { public Vector2 WorldCenter; public Renderer renderer; }
public class tk2dSpriteAnimationClip { public object[] frames; public float fps; }
public class tk2dSpriteAnimator
{
    public bool Playing;
    public void Stop() { Playing = false; }
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return false; }
    public tk2dSpriteAnimationClip GetClipByName(string name) { return null; }
    public void Play(tk2dSpriteAnimationClip clip) { throw new NotSupportedException("Native clip playback."); }
    public void Play() { throw new NotSupportedException("Special chest animation is outside this fixture."); }
}
class FlippableCover : Component { }
public class Chest : Component
{
    // Fixture model values, not native numeric identifiers; ordinary chests default to NONE.
    public enum SpecialChestIdentifier { NONE = 0, NORMAL = 0, RAT = 1, SECRET_RAINBOW = 2 }
    public SpecialChestIdentifier ChestIdentifier;
    public tk2dSpriteAnimator[] SubAnimators;
    public bool IsOpen, pickedUp, IsLocked, IsLockBroken, m_isGlitchChest;
    public bool IsBroken, IsSealed, TemporarilyUnopenable, IsRainbowChest, IsMirrorChest, m_isMimic;
    public bool IsMimic { get { return m_isMimic; } }
    public List<int> forceContentIds;
    public bool m_hasBeenCheckedForFuses;
    public object extantFuse;
    public Renderer specRigidbody;
    public string breakAnimName, overrideBreakAnimName;
    public void ForceKillFuse() { throw new NotSupportedException("Chest fuse."); }
    public void RevealSecretRainbow() { throw new NotSupportedException("Secret rainbow chest."); }
    public bool IsTruthChest { get { return false; } }
    public bool IsGlitched { get { return m_isGlitchChest; } }
    public ChestLockAnimator LockAnimator;
    public string LockOpenAnim;
    public void StartCoroutine(object routine) { throw new NotSupportedException("Chest exchange is outside this fixture."); }
    public string overrideOpenAnimName, openAnimName = "open";
    public int Quality = 2, IconRemovals, OpenCalls;
    public byte Flags;
    public RoomHandler Room;
    public Sprite sprite = new Sprite();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public MajorBreakable majorBreakable;
    public Chest(RoomHandler room, float horizontal, float vertical)
    {
        Room = room;
        gameObject = new GameObject();
        gameObject.transform.position = new Vector3(horizontal, vertical, 0);
        gameObject.Components.Add(this);
        majorBreakable = new MajorBreakable { gameObject = gameObject };
        gameObject.Components.Add(majorBreakable);
        sprite.WorldCenter = gameObject.transform.position;
    }
    public RoomHandler GetAbsoluteParentRoom() { return Room; }
    public void DeregisterChestOnMinimap() { IconRemovals++; }
    public void Unlock() { IsLocked = false; }
    public void Open(PlayerController player) { OpenCalls++; IsOpen = true; }
}
public class ChestTeleporterItem : Component
{
    private readonly List<CachedChestData> m_chestos = new List<CachedChestData>();
    private bool m_isSpawning;
    public PlayerController LastOwner;
    public GameObject TeleportVFX = new GameObject();
    public List<CachedChestData> Cache { get { return m_chestos; } }
    public ChestTeleporterItem() { gameObject = new GameObject(); }
    protected void DoEffect(PlayerController player) { throw new InvalidOperationException("Native DoEffect is not executed by CLR tests"); }
    private void HandleNewFloorLoaded(PlayerController player) {}
    public void MidGameDeserialize(List<object> data) {}
    public static RoomHandler FindBossFoyer() { return GameManager.Instance.Dungeon.data.Entrance; }
}
public class CachedChestData
{
    public static readonly List<CachedChestData> Spawned = new List<CachedChestData>();
    public static bool FailNextSpawn;
    public int Quality;
    public byte Flags;
    public IntVector2 Position;
    public CachedChestData(Chest chest) { Quality = chest.Quality; Flags = chest.Flags; }
    public CachedChestData(string text)
    {
        Deserialize(text);
    }
    public void Deserialize(string text)
    {
        EtgMultiplayer.ChestCarryWire.Record record;
        if (!EtgMultiplayer.ChestCarryWire.TryParseSerialized(text, out record)) throw new FormatException(text);
        Quality = record.quality; Flags = record.flags;
    }
    public string Serialize() { return EtgMultiplayer.ChestCarryWire.Serialize(Quality, Flags); }
    public void SpawnChest(IntVector2 position)
    {
        if (FailNextSpawn) { FailNextSpawn = false; throw new InvalidOperationException("World spawn port unavailable"); }
        Position = position; Spawned.Add(this);
    }
}
public static class StaticReferenceManager { public static List<Chest> AllChests = new List<Chest>(); }
public static class PickupObjectDatabase
{
    public static readonly ChestTeleporterItem Teleporter = new ChestTeleporterItem();
    public static object GetById(int id) { if (id != 573) throw new ArgumentOutOfRangeException("id"); return Teleporter; }
}
public static class AkSoundEngine
{
    public static readonly List<string> Events = new List<string>();
    public static void PostEvent(string name, GameObject target) { Events.Add(name); }
}
public static class SpawnManager
{
    public static readonly List<Vector2> VfxPositions = new List<Vector2>();
    public static void SpawnVFX(GameObject prefab, Vector2 position, Quaternion rotation, bool ignoresPools) { VfxPositions.Add(position); }
}
public class MajorBreakable : Component
{
    public bool TemporarilyInvulnerable, IsDestroyed, usesTemporaryZeroHitPointsState;
    public float HitPoints = 10;
    public int BreakCalls;
    public void ApplyDamage(float damage, Vector2 direction, bool enemy, bool explosion, bool force)
    { if (!TemporarilyInvulnerable) HitPoints -= damage; }
    public void Break(Vector2 direction) { BreakCalls++; IsDestroyed = true; }
}
public class MinorBreakable : Component
{
    public bool goopsOnBreak, canSpawnFairy, IsBroken;
    public void Break() { IsBroken = true; }
}
public class BreakableObject : Component { public void Break() {} }
public class BasicTrapController
{
    public enum TriggerMethod { Timer, Other }
    public TriggerMethod triggerMethod;
    public void Trigger() {}
}
public class HangingObjectController {}
public class BreakableColumn {}
public class ForgeCrushDoorController : Component { public void StartCoroutine(object routine) {} }
public class MineCartSwitch : Component { public RoomHandler GetAbsoluteParentRoom() { return RoomHandler.Current; } }
public class ChestLockAnimator : Component
{
    public Renderer renderer;
    public void PlayAndDestroyObject(string animation) {}
}
public class DraGunRoomPlaceable {}
public class PathingTrapController {}
public class ForgeFlamePipeController {}
public class BrazierController {}
public class AlarmMushroom {}
public class SimpleSecretRoomTrigger {}
public class InteractableDoorController {}
public class ComplexSecretRoomTrigger {}
public class BabyDragunJailController {}
public class InvisibleBridgeMaker {}
public class GungeonEggItem {}
public class RewardPedestal : Component {}
public class BashelliskBodyController : Component {}
public class PlayerConsumables { public int ResourcefulRatKeys; }

namespace EtgMultiplayer
{
    public struct PeerHandle
    {
        public int id;
        public PeerHandle(int value) { id = value; }
        public bool IsValid { get { return id != 0; } }
    }
    public class Peer
    {
        public int assignedSlot;
        public int loadedFloor;
        public PeerHandle handle;
        public TransactionLedger environmentLedger = new TransactionLedger();
    }
    internal sealed class CrestOfferingFrame {}
    internal struct DemonFaceWaterEvent {}
    internal static class CompatChestReconnectApplier
    {
        internal static bool ApplyStaticFrame(Chest target, tk2dSpriteAnimationClip clip, bool useLastFrame)
        { throw new NotSupportedException("Custom chest graphics are outside this fixture."); }
    }
    public static class PressureDoorWire { public const byte EnvironmentKind = 8; }
    public static class FireplaceWire { public const byte EnvironmentKind = 9; }
    public static class KickableWire { public const byte EnvironmentKind = 10; }
    public static class CrestDoorWire { public const byte EnvironmentKind = 11; }
    public static class DemonFaceWaterWire
    {
        public const byte EnvironmentKind = 15;
        public static object Read(byte[] packet) { throw new NotSupportedException("Demon face water is outside this fixture."); }
    }
    public static class RatTrapdoorWire
    {
        public const byte EnvironmentKind = 19;
        public const byte State = 1;
        public const int Header = 40;
        public static object Read(byte[] packet) { throw new NotSupportedException("Rat trapdoor is outside this fixture."); }
    }
    public static class RatMazeWire { public const byte EnvironmentKind = 20; }
    public static class RatBossRoomWire { public const byte EnvironmentKind = 21; }

    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo ChallengeTrapPhase = null;
        private static readonly MethodInfo ChallengeTrapSetState = null;
        private static readonly FieldInfo CrushDoorIsCrushingField = null;
        private static readonly MethodInfo CrushDoorHandleCrushMethod = null;
        private bool HandleRatBossRoomPacket(byte[] packet) { throw new NotSupportedException("Rat boss-room replay is outside the chest source fixture."); }
        private bool TryReplayChestFuse(int id, Vector2 position, byte status) { throw new NotSupportedException("Chest fuse replay is outside the chest source fixture."); }
        private static ForgeCrushDoorController FindCrushDoor(int id, Vector2 position, float lookupRefreshAt = float.NaN) { return null; }
        private static bool TryStartCrushDoor(ForgeCrushDoorController door) { throw new NotSupportedException("Crush-door replay is outside the chest source fixture."); }
        private static MineCartSwitch FindMineCartSwitch(int id, Vector2 position, float lookupRefreshAt = float.NaN) { return null; }
        private static bool ApplyMineCartSwitchRoomState(MineCartSwitch sw, bool useAlternate) { throw new NotSupportedException("Mine-cart switch replay is outside the chest source fixture."); }
        private bool BossRewardChestSpawning(Chest chest) { return false; }
        private bool TryReplayBossRewardChestBirth(int id)
        {
            if (environmentStates[id].bossRewardChest != null)
                throw new NotSupportedException("Boss reward birth is outside the source retirement fixture.");
            return true;
        }
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the chest source fixture."); }
        private sealed class NpcPersonalRewardSource
        { public PlayerController player; public uint variantRequest; public bool variantApplying; }
        private sealed class NpcPersonalChestData : CachedChestData
        { public NpcPersonalChestData(Chest chest) : base(chest) { } }
        private static NpcPersonalRewardSource NpcPersonalSource(Component component) { return null; }
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private void StartNpcPersonalChestCarry(ChestTeleporterItem item) { }
        private bool CanUseLocalNpc(PlayerController player) { throw new NotSupportedException("Personal NPC chest is outside the source retirement fixture."); }
        private bool RequestNpcPersonalVariant(Chest chest, object contents, bool glitch)
        { throw new NotSupportedException("Personal NPC variant is outside the source retirement fixture."); }
        private const int MaxPeers = 3, EnvironmentPacketSize = 40, EnvironmentFlipDirectionOffset = 26;
        private const int EnvironmentIndexCapacity = 4096;
        private const int EnvironmentReplayMaxAttempts = 8, EnvironmentReplayGiveUpLogCap = 8;
        private const float EnvironmentReplayRetrySeconds = 0.25f, EnvironmentReplayAttemptWindowSeconds = 2f;
        private const float EnvironmentTerminalReplayRetrySeconds = 5f;
        private const byte MsgEnvironmentState = 0x7D, EnvironmentMinor = 1, EnvironmentMajor = 2, EnvironmentObject = 3;
        private const byte EnvironmentTableSpawn = 4, EnvironmentChest = 5, EnvironmentTrap = 6, EnvironmentDragunBridge = 7;
        private const byte EnvironmentTruthChestUnsealed = 8;
        private const byte EnvironmentColumn = 12, EnvironmentColumnCracked = 6, EnvironmentAlive = 0, EnvironmentBroken = 1;
        private const byte EnvironmentSpawned = 2, EnvironmentOpened = 3, EnvironmentDamaged = 4, EnvironmentTriggered = 5;
        private const byte EnvironmentFlipRequest = 5, EnvironmentTrapRequest = 6;
        private const byte EnvironmentAckApplied = 1, EnvironmentAckTerminal = 2, EnvironmentAckUnknown = 3, EnvironmentAckBusy = 4;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, HasManualPeer = true, verboseLogs;
        // Fixture input setters drive the same authority that StartSession and leave mutate.
        private bool hosting
        {
            get { return sessionAuthority.Hosting; }
            set { if (value) sessionAuthority.EnableAutoHost(); else sessionAuthority.PrepareJoin(); }
        }
        private bool sessionStarted
        {
            get { return sessionAuthority.SessionStarted; }
            set { if (value) sessionAuthority.PublishSessionStart(); else sessionAuthority.RetireRunFlags(); }
        }
        private int hostFloorCounter
        {
            get { return sessionAuthority.HostFloorCounter; }
            set { sessionAuthority.PublishHostFloor(value); }
        }
        private int myFloor
        {
            get { return sessionAuthority.MyFloor; }
            set { sessionAuthority.PublishClientFloor(value); }
        }
        private bool coopChestMode, replayingCoopChestBreak;
        private const byte EnvironmentSellPit = 16;
        private void HandleSellPitState(byte[] packet) { }
        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet) { }
        private class ChestChange { public object routine; }
        private ChestChange ChangeCoopChest(Chest chest, bool mode) { return new ChestChange(); }
        private void UpdateCoopChestMode() { }
        private object RunChestExchange(Chest chest, bool open) { throw new NotSupportedException("Chest exchange is outside this fixture."); }
        private void HandleDemonFaceWaterState(object state) { throw new NotSupportedException("Demon face water is outside this fixture."); }
        private readonly EnvironmentAttributionCore environmentAttribution = new EnvironmentAttributionCore();
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private EnvironmentLedger environmentStates { get { return environmentState.environmentStates; } }
        private Dictionary<int, byte[]> pendingEnvironmentReplays { get { return environmentState.pendingEnvironmentReplays; } }

        // Unrelated session services: no saves, graphics, network, or native operations.
        private byte lobbyStage, lobbyAcks, lobbyReady, lobbySeconds;
        private bool TransportReady { get { return false; } }
        private static class PastSceneVisual { internal static void ClearShaderCache() {} }
        private void ClearTimedOutFloorGate() {}
        private void ResetSharedKeysForNewRun() {}
        private void ResetBlankBossCapForNewRun() {}
        private void ResetHeartStorageSession() {}
        private void ResetSequentialPastQueue(bool preservePastFlags = false) {}
        private void ResetGoopWireSession() {}
        private void ResetIdentityAnnouncements() {}
        internal void OnCultistSessionLeftInFoyer() {}
        private void RotateConnectionProcessId(string reason) {}

        internal sealed class NpcPersonalVariant {}
        internal bool HandleCustomChestVisualState(byte[] packet) { throw new NotSupportedException("Custom chest."); }
        internal bool HandleCompatChestReconnectSnapshot(byte[] packet) { throw new NotSupportedException("Chest reconnect."); }
        internal bool NotifyCustomChestOpenChanged(int id, bool open) { throw new NotSupportedException("Custom chest."); }
        internal bool NotifyCompatChestReconnectOpenChanged(int id, bool open) { throw new NotSupportedException("Chest reconnect."); }
        internal bool TryApplyCustomChestOpenVisual(int id, Chest chest, out string animation)
        { throw new NotSupportedException("Custom chest."); }
        private bool TryCoopPosition(int slot, out Vector2 position) { throw new NotSupportedException("Key purchase."); }
        private bool ReserveSharedKeys(int slot, long target, int cost, SharedKeyCategory kind,
            bool allowInfinite, out SharedKeyTxOutcome reservation) { throw new NotSupportedException("Key purchase."); }
        private void SettleSharedKeys(SharedKeyTxOutcome reservation, bool success)
        { throw new NotSupportedException("Key settlement."); }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly PeerHandle manualPeer = new PeerHandle(9);
        private sealed class Sent { public byte[] Packet; public PeerHandle Target; }
        private readonly List<Sent> sent = new List<Sent>();
        private readonly RoomHandler room = new RoomHandler();
        private readonly List<Chest> scene = new List<Chest>();
        private readonly ChestTeleporterItem item = new ChestTeleporterItem();
        private readonly PlayerController player;
        private readonly GameManager manager;

        private EtgMultiplayerPlugin(byte slot)
        {
            IsClient = slot != 0;
            sessionAuthority.AssignSlot(slot);
            if (IsClient) sessionAuthority.AcceptClientEpoch(1);
            else { sessionAuthority.RestoreHost(); sessionAuthority.InstallEpoch(1); }
            hostFloorCounter = myFloor = 5;
            player = new PlayerController { CurrentRoom = room };
            item.LastOwner = player;
            player.activeItems.Add(item);
            manager = new GameManager { PrimaryPlayer = player, Dungeon = new Dungeon() };
            manager.Dungeon.data.Entrance = room;
            UseScene();
        }
        private void UseScene()
        {
            Instance = this; GameManager.Instance = manager; RoomHandler.Current = room;
            StaticReferenceManager.AllChests = scene; ResetEnvironmentScanBudget();
            UnityEngine.Object.Objects.Clear(); UnityEngine.Object.Objects.Add(item);
        }
        private Chest AddChest(float horizontal, float vertical)
        {
            Chest chest = new Chest(room, horizontal, vertical);
            FreezeEnvironmentId(EnvironmentChest, chest);
            scene.Add(chest);
            return chest;
        }
        private byte[] LastPacket(byte type)
        {
            for (int index = sent.Count - 1; index >= 0; index--) if (sent[index].Packet[4] == type) return sent[index].Packet;
            return null;
        }
        private void Receive(byte[] packet)
        {
            UseScene();
            if (packet[4] == MsgEnvironmentState)
            {
                HandleEnvironmentState(packet);
                // Receipt parks general replays; TickEnvironment drains these separately.
                DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame);
            }
            else if (packet[4] == ChestCarryWire.MsgChestCarryAck) HandleChestCarryAck(packet);
            else if (packet[4] == ChestCarryWire.MsgChestCarryRemove) HandleChestCarryRemove(packet);
            else throw new InvalidOperationException("Unexpected client packet");
        }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sent.Add(new Sent { Packet = packet, Target = target }); }
        private void BroadcastWorldPacket(byte[] packet) { SendWorldPacket(packet, new PeerHandle(-1)); }
        private static int KickableEnvironmentId(Component component)
        { throw new NotSupportedException("Kickable identity is outside the chest fixture."); }
        private bool EnvironmentSceneReady() { return true; }
        private bool ClientRecoveryEnvironmentHeld() { return false; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsColumnTerminalStatus(byte kind, byte status)
        { return kind == EnvironmentColumn ? status == EnvironmentColumnCracked || status == EnvironmentBroken : status == EnvironmentBroken && kind <= EnvironmentObject; }
        private void LogBoth(string value) {}
        private void EnvironmentLogThrottled(string key, string value) {}
        private static double ProfileSeconds(long ticks) { return 0; }
        private void PerfDeferredWork(double milliseconds, string name) {}
        private void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0, byte trapAction = 0) {}
        private static Chest FindTruthChest(int id) { return null; }
        private static void ApplyTruthChestUnseal(Chest chest)
        { throw new NotSupportedException("Truth chest unseal is outside the chest source fixture."); }
        private bool TryReplayTruthChestUnseal(int id)
        { throw new NotSupportedException("Truth chest replay is outside the chest source fixture."); }
        private void HandleCursePotState(byte[] packet)
        { throw new NotSupportedException("Curse pot replay is outside the chest source fixture."); }
        private void HandleTorchState(TorchEvent state)
        { throw new NotSupportedException("Torch replay is outside the chest source fixture."); }
        private void HandleCrestDoorState(byte[] packet) {}
        private void HandleKickableState(byte[] packet) {}
        private void HandleFireplaceState(byte[] packet) {}
        private void HandlePressureDoorState(byte[] packet) {}
        private void HandleRatTrapdoorState(object value) {}
        private void HandleRatMazeState(byte[] packet) {}
        private void HandleRatMazeInput(byte[] packet, Peer connection) {}
        private bool ClientEndingReplayRequired { get { return false; } }
        private bool RosterAllDead() { return false; }
        private bool victorySettlementRequested;
        private void TryReplayDragunBridge(EnvironmentState state) {}
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(object spawn) { return false; }
        private bool TryReplayMajorHitPoints(int id, Vector2 position, float hp, Component target = null) { return false; }
        private BasicTrapController FindTrap(int id, Vector2 position) { return null; }
        private HangingObjectController FindHanging(int id, Vector2 position) { return null; }
        private bool CallHangingFall(HangingObjectController hanging)
        { throw new NotSupportedException("Hanging replay is outside the chest source fixture."); }
        private BreakableColumn FindColumn(int id, Vector2 position) { return null; }
        private bool ReplayColumnState(BreakableColumn column, byte status) { return false; }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source, bool indexedOnly = false) { return null; }
        private bool PrepareKickableBreak(Component component, Vector2 position)
        { throw new NotSupportedException("Kickable replay is outside the chest source fixture."); }
        private void SendEnvironmentRequest(Component component, byte kind, float damage,
            Vector2 sourceDirection = default(Vector2), bool isSourceEnemy = false, bool isExplosion = false,
            bool forceDamageOverride = false) {}
        private void PublishBreakable(Component component, byte kind, bool destroyed, float hp, Vector2? majorBreakDirection = null)
        { throw new InvalidOperationException("Carried chest must not publish Break"); }
        private byte ApplyEnvironmentFlipRequest(byte[] packet, int id, int slot, uint token, PeerHandle source) { return EnvironmentAckUnknown; }
        private void ApplyEnvironmentTrapRequest(int id, int slot, uint token, PeerHandle source, Vector2 position) {}
        private bool EnvironmentIndexedTerminal(Component component) { return false; }
        private void SendEnvironmentAck(PeerHandle source, byte status, uint token, int id, float applied,
            byte rejectReason = 0, int resolvedId = 0) {}

        private static int checks, failures;
        private static void Check(bool actual, string name)
        {
            checks++;
            if (actual) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }
        private static void RetiredOnce(Chest source, string name)
        {
            Check(source.gameObject.DestroyCalls == 1 && source.gameObject.DestroyDelay == 0.8f, name + " schedules one native-delay retirement");
            Check(source.IconRemovals == 1 && source.Room.Deregistered.Contains(source), name + " removes interaction and map icon");
            Check(source.majorBreakable.TemporarilyInvulnerable, name + " retains native temporary invulnerability");
            Check(source.OpenCalls == 0 && source.majorBreakable.BreakCalls == 0, name + " does not Open or Break");
        }
        private static void TestClientSource(bool ackFirst)
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(1);
            Chest source = client.AddChest(10.125f, 12.1875f);
            Chest neighbor = client.AddChest(11f, 12f);
            client.room.Selected = source;
            Check(!ChestCarryEffectPrefix(client.item, client.player), "network DoEffect waits for host");
            Check(client.room.Selections == 1 && client.item.Cache.Count == 0 && source.gameObject.DestroyCalls == 0,
                "one original selection; no cache or retirement before approval");
            byte[] announce = client.LastPacket(ChestCarryWire.MsgChestCarry);
            byte slot; uint token; List<ChestCarryWire.Record> records;
            Check(ChestCarryWire.ReadCarry(announce, out slot, out token, out records) && records[0].sourceId == EnvironmentId(EnvironmentChest, source)
                && records[0].sourceFloor == 5 && records[0].x == 10.125f && records[0].y == 12.1875f, "source identity and fractional position stay bound to the cache token");
            client.TickChestCarryAnnounces();
            Check(client.pendingChestCarries.Count == 1, "pending survives before approval");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Chest hostSource = host.AddChest(10.125f, 12.1875f);
            host.AddChest(11, 12);
            Peer peer = new Peer { assignedSlot = 1, handle = new PeerHandle(1) };
            peer.environmentLedger.Admit(900, TransactionLedger.Accepted);
            host.HandleChestCarry(announce, peer);
            Check(host.hostChestCarries.Count == 1, "unrelated environment sequence does not reject source carry");
            RetiredOnce(hostSource, "host remote source");
            byte[] state = host.LastPacket(MsgEnvironmentState);
            byte[] ack = host.LastPacket(ChestCarryWire.MsgChestCarryAck);
            Check(state != null && state[24] == EnvironmentChestCarried && state[26] == 1
                && BitConverter.ToUInt32(state, 32) == token, "host source result carries owner and token");
            client.Receive(ackFirst ? ack : state);
            client.Receive(ackFirst ? state : ack);
            RetiredOnce(source, "actor source");
            Check(client.item.Cache.Count == 1 && client.pendingChestCarries.ContainsKey(token), "approval materializes one held cache");
            Check(neighbor.gameObject.DestroyCalls == 0, "actor neighbor remains");
            Check(!ChestOpenPrefix(source) && !MajorBreakPrefix(source.majorBreakable, Vector2.zero), "actor cannot reopen or break carried source");
            EtgMultiplayerPlugin observer = new EtgMultiplayerPlugin(2);
            Chest observerSource = observer.AddChest(10.125f, 12.1875f);
            Chest observerNeighbor = observer.AddChest(11, 12);
            observer.Receive(state);
            observer.Receive(state);
            RetiredOnce(observerSource, "observer source");
            Check(observer.item.Cache.Count == 0 && observerNeighbor.gameObject.DestroyCalls == 0, "observer gains no owner cache or neighbor retirement");
            host.UseScene();
            host.HandleChestCarry(announce, peer);
            Check(host.hostChestCarries.Count == 1 && hostSource.gameObject.DestroyCalls == 1, "duplicate source transaction neither registers nor retires twice");
            Check(!ChestOpenPrefix(hostSource) && !MajorBreakPrefix(hostSource.majorBreakable, Vector2.zero), "host cannot reopen or break carried source");
            MajorBreakPostfix(hostSource.majorBreakable, Vector2.zero);
            Check(host.EnvironmentRequestAnswersWithoutWork(EnvironmentId(EnvironmentChest, hostSource), EnvironmentChest), "admission classifies carried source as terminal");
            byte[] lateOpen = (byte[])state.Clone();
            lateOpen[24] = EnvironmentDamaged;
            host.scene.Remove(hostSource);
            host.ApplyEnvironmentRequest(lateOpen, 1, 55, peer.handle);
            Check(host.scene[0].OpenCalls == 0, "queued source open cannot substitute neighbor after removal");
            byte[] reopened = (byte[])state.Clone();
            reopened[24] = EnvironmentOpened;
            Array.Copy(BitConverter.GetBytes(100u), 0, reopened, 12, 4);
            observer.Receive(reopened);
            Check(observer.environmentStates[EnvironmentId(EnvironmentChest, observerSource)].lastStatus == EnvironmentChestCarried,
                "source terminal cannot regress to an opened state");
            client.UseScene();
            client.ClearChestCarrySources();
            PendingChestCarry held;
            if (client.pendingChestCarries.TryGetValue(token, out held))
            {
                Check(held.source == null && held.sourceId == 0 && held.records[0].sourceId == 0 && held.records[0].sourceFloor == 0,
                    "floor clear detaches accepted source identity");
                Check(held.chests.Count == 1 && client.item.Cache.Count == 1, "floor clear retains approved cache and token");
            }
            else Check(false, "approved pending remains across floor");
        }
        private static void TestRejectionAndNeighbor()
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(1);
            Chest source = client.AddChest(10.125f, 12.1875f);
            client.room.Selected = source;
            ChestCarryEffectPrefix(client.item, client.player);
            byte[] packet = client.LastPacket(ChestCarryWire.MsgChestCarry);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Chest neighbor = host.AddChest(10.2f, 12.1875f);
            host.HandleChestCarry(packet, new Peer { assignedSlot = 1, handle = new PeerHandle(1) });
            byte[] ack = host.LastPacket(ChestCarryWire.MsgChestCarryAck);
            Check(ack[12] == ChestCarryWire.AckRejected && ack[13] == ChestCarryWire.ReasonSource, "missing exact source is rejected, including same half-cell neighbor");
            Check(host.hostChestCarries.Count == 0 && neighbor.gameObject.DestroyCalls == 0, "source rejection does not register or retire neighbor");
            client.Receive(ack);
            Check(client.item.Cache.Count == 0 && source.gameObject.DestroyCalls == 0 && client.pendingChestCarries.Count == 0,
                "rejection leaves actor source and cache unchanged");
            client.UseScene(); ChestCarryEffectPrefix(client.item, client.player);
            client.myFloor = 6;
            client.ClearChestCarrySources();
            Check(client.pendingChestCarries.Count == 1 && client.item.Cache.Count == 0,
                "floor clear retains unanswered source token without accepting speculative cache");
            host.hostFloorCounter = 6;
            host.UseScene();
            host.HandleChestCarry(client.pendingChestCarries[client.pendingChestCarryOrder[0]].packet,
                new Peer { assignedSlot = 1, handle = new PeerHandle(1) });
            client.Receive(host.LastPacket(ChestCarryWire.MsgChestCarryAck));
            Check(client.pendingChestCarries.Count == 0 && client.item.Cache.Count == 0,
                "unadmitted old-floor source is explicitly rejected after retry");
        }
        private static void TestHostAndFloor()
        {
            Time.unscaledTime = 0; CachedChestData.Spawned.Clear();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Chest source = host.AddChest(10.125f, 12.1875f);
            host.room.Selected = source;
            ChestCarryEffectPrefix(host.item, host.player);
            RetiredOnce(source, "host local source");
            Check(host.item.Cache.Count == 1 && host.LastPacket(MsgEnvironmentState)[26] == 0, "host local cache is held and published through source result");
            host.TickChestCarryPlan(); Time.unscaledTime = 2; host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 0 && host.LastPacket(ChestCarryWire.MsgChestCarryRemove) == null,
                "new carry is not placed in same-floor plan window");
            host.hostFloorCounter = 6;
            Peer waiting = new Peer { assignedSlot = 1, loadedFloor = 5, handle = new PeerHandle(1) };
            host.peers.Add(waiting.handle, waiting);
            host.ClearChestCarrySources(); host.environmentStates.Clear();
            ChestCarryFloorPrefix(host.item);
            Check(host.hostChestCarries.Count == 1, "floor hook does not register host held cache twice");
            Time.unscaledTime = 4; host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 0, "placement waits for the receiving peer floor-ready signal");
            waiting.loadedFloor = 6;
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 1 && host.item.Cache.Count == 0 && host.hostChestCarries.Count == 0,
                "next-floor placement consumes one approved host cache");
            byte[] placed = host.LastPacket(ChestCarryWire.MsgChestCarryRemove);
            Check(placed != null && placed[ChestCarryWire.SlotOffset] == 0, "next-floor result retains explicit owner slot");
            EtgMultiplayerPlugin solo = new EtgMultiplayerPlugin(0);
            solo.sessionStarted = false;
            Check(ChestCarryEffectPrefix(solo.item, solo.player), "offline use still runs native DoEffect");
        }
        private static void TestDeferredSource()
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            host.room.Selected = host.AddChest(10.125f, 12.1875f);
            ChestCarryEffectPrefix(host.item, host.player);
            byte[] packet = host.LastPacket(MsgEnvironmentState);
            int id = BitConverter.ToInt32(packet, 8);
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(2);
            Chest neighbor = client.AddChest(11, 12);
            client.Receive(packet);
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Time.unscaledTime += 0.25f;
                client.DrainEnvironmentReplays(2);
            }
            Check(client.pendingEnvironmentReplays.ContainsKey(id) && neighbor.gameObject.DestroyCalls == 0,
                "missing terminal stays deferred beyond ordinary retry budget, never substituting neighbor");
            Chest appeared = client.AddChest(10.125f, 12.1875f);
            Time.unscaledTime = 30;
            client.DrainEnvironmentReplays(2);
            RetiredOnce(appeared, "deferred source");
            Check(client.pendingEnvironmentReplays.Count == 0 && client.environmentStates[id].chestCarryApplied,
                "same source appearing later completes retained terminal");
            client.Receive(packet);
            Check(appeared.gameObject.DestroyCalls == 1, "same revision after deferred completion does not replay effects");
        }
        private static void TestOwnerSlotsAndWire()
        {
            CachedChestData.Spawned.Clear(); Time.unscaledTime = 0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(1);
            CachedChestData held = new CachedChestData("C|False|False|True|False");
            client.item.Cache.Add(held);
            client.AnnounceChestCarry(client.item, new List<CachedChestData> { held }, false);
            uint token = client.pendingChestCarryOrder[0];
            List<ChestCarryWire.RemoveRecord> records = new List<ChestCarryWire.RemoveRecord> {
                new ChestCarryWire.RemoveRecord { ordinal = 0, floor = 5, x = 40, y = 50, quality = 2 } };
            byte[] other = ChestCarryWire.BuildRemove(token, records, 2);
            client.Receive(other);
            Check(client.item.Cache.Count == 1 && client.pendingChestCarries.Count == 1, "same token from other slot does not remove owner cache");
            byte[] own = ChestCarryWire.BuildRemove(token, records, 1);
            CachedChestData.FailNextSpawn = true;
            client.Receive(own);
            Check(client.item.Cache.Count == 1 && client.pendingChestCarries.Count == 1, "failed placement retains owned cache and retry eligibility");
            client.Receive(own);
            client.Receive(other);
            Check(client.item.Cache.Count == 0 && CachedChestData.Spawned.Count == 2, "slot-token-ordinal dedup keeps both owners, ignores actual duplicate");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            host.RememberHostCarryResolve(token, other);
            host.RememberHostCarryResolve(token, ChestCarryWire.BuildRemove(token, records, 1));
            host.ResendHostCarryResolve(new PeerHandle(2), token, 2);
            Check(host.LastPacket(ChestCarryWire.MsgChestCarryRemove)[5] == 2 && host.hostCarryResolvePackets.Count == 2,
                "host resolve history also separates same token from different slots");
            ChestCarryWire.Record sourceRecord = new ChestCarryWire.Record { quality = 2, sourceId = 100, sourceFloor = 5, x = 10.125f, y = 12.1875f };
            byte[] wire = ChestCarryWire.BuildCarry(1, 1, new List<ChestCarryWire.Record> { sourceRecord });
            Check(wire.Length == 31 && ChestCarryWire.ValidateCarry(wire), "19-byte source record is valid");
            sourceRecord.sourceFloor = -1;
            Check(!ChestCarryWire.ValidateCarry(ChestCarryWire.BuildCarry(1, 1, new List<ChestCarryWire.Record> { sourceRecord })), "negative source floor rejected at wire boundary");
            sourceRecord.sourceFloor = 5;
            Check(!ChestCarryWire.ValidateCarry(ChestCarryWire.BuildCarry(1, 1, new List<ChestCarryWire.Record> { sourceRecord, sourceRecord })), "one effect cannot announce multiple source entities");
            other[5] = 4;
            Check(!ChestCarryWire.ValidateCarryRemove(other), "invalid resolve owner rejected at wire boundary");
        }
        private static void TestMissedPlacementAcrossFloors()
        {
            Time.unscaledTime = 0; CachedChestData.Spawned.Clear();
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(1);
            CachedChestData cached = new CachedChestData("C|False|False|True|False");
            client.item.Cache.Add(cached);
            client.AnnounceChestCarry(client.item, new List<CachedChestData> { cached }, false);
            uint token = client.pendingChestCarryOrder[0];
            byte[] announce = client.LastPacket(ChestCarryWire.MsgChestCarry);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Peer peer = new Peer { assignedSlot = 1, handle = new PeerHandle(1), loadedFloor = 5 };
            host.peers.Add(peer.handle, peer);
            host.HandleChestCarry(announce, peer);
            client.Receive(host.LastPacket(ChestCarryWire.MsgChestCarryAck));
            host.UseScene(); host.TickChestCarryPlan(); Time.unscaledTime = 2; host.TickChestCarryPlan();
            Check(host.hostCarryResolvePackets.Count == 1 && CachedChestData.Spawned.Count == 1,
                "cache-only restoration produces a result on its current floor");
            client.myFloor = 6; client.ClearChestCarrySources(); client.environmentStates.Clear();
            host.hostFloorCounter = 6; peer.loadedFloor = 6;
            host.ClearChestCarrySources(); host.environmentStates.Clear();
            int before = host.sent.Count;
            host.ResendHostCarryResolve(peer.handle, token, 1);
            Check(host.sent.Count == before + 1 && host.hostCarryResolvePackets.Count == 1 && host.hostCarryResolvedTokens.Count == 1,
                "floor clear retains host placement fact despite missing owner receipt");
            client.UseScene(); Time.unscaledTime = 3; client.TickChestCarryAnnounces();
            host.UseScene(); host.room.Placement = new IntVector2(70, 80);
            host.HandleChestCarry(client.LastPacket(ChestCarryWire.MsgChestCarry), peer);
            host.TickChestCarryPlan(); Time.unscaledTime = 5; host.TickChestCarryPlan();
            byte[] settlement = host.LastPacket(ChestCarryWire.MsgChestCarryRemove);
            uint resolvedToken; List<ChestCarryWire.RemoveRecord> placed;
            Check(ChestCarryWire.ReadRemove(settlement, out resolvedToken, out placed) && resolvedToken == token
                && placed[0].floor == 5 && placed[0].x == 31 && placed[0].y == 41,
                "late result retains the actual placed floor rather than granting a second placement");
            Check(CachedChestData.Spawned.Count == 1 && host.hostChestCarries.Count == 0,
                "owner receipt loss cannot create a second host chest on the next floor");
            client.Receive(settlement);
            Check(CachedChestData.Spawned.Count == 1, "past-floor result never spawns into the current client world");
            Check(client.item.Cache.Count == 0 && client.pendingChestCarries.Count == 0,
                "past-floor result only settles the retained owner cache");
        }
        private static void TestPartialResultsAcrossFloors()
        {
            CachedChestData.Spawned.Clear(); Time.unscaledTime = 0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(1);
            CachedChestData first = new CachedChestData("C|False|False|False|False");
            CachedChestData second = new CachedChestData("B|False|False|False|False");
            client.item.Cache.Add(first); client.item.Cache.Add(second);
            client.AnnounceChestCarry(client.item, new List<CachedChestData> { first, second }, false);
            uint token = client.pendingChestCarryOrder[0];
            byte[] announce = client.LastPacket(ChestCarryWire.MsgChestCarry);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Peer peer = new Peer { assignedSlot = 1, handle = new PeerHandle(1), loadedFloor = 5 };
            host.peers.Add(peer.handle, peer);
            host.room.PlacementOutcomes.Enqueue(true);
            host.room.PlacementOutcomes.Enqueue(false);
            host.room.CanPlace = false;
            host.HandleChestCarry(announce, peer);
            client.Receive(host.LastPacket(ChestCarryWire.MsgChestCarryAck));
            host.UseScene();
            host.TickChestCarryPlan(); Time.unscaledTime = 2; host.TickChestCarryPlan();
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 1 && host.hostChestCarries.Count == 1,
                "real plan publishes one successful ordinal and retains the failed ordinal");
            uint resultToken; List<ChestCarryWire.RemoveRecord> partial;
            Check(ChestCarryWire.ReadRemove(host.LastPacket(ChestCarryWire.MsgChestCarryRemove), out resultToken, out partial)
                && partial.Count == 1 && partial[0].ordinal == 0 && partial[0].floor == 5,
                "first real placement records its own floor without deciding the failed ordinal");
            client.UseScene(); client.myFloor = 6; client.ClearChestCarrySources(); client.environmentStates.Clear();
            host.UseScene(); host.hostFloorCounter = 6; peer.loadedFloor = 6;
            host.ClearChestCarrySources(); host.environmentStates.Clear();
            host.room.Placement = new IntVector2(70, 80); host.room.CanPlace = true;
            host.TickChestCarryPlan(); Time.unscaledTime = 4; host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 2 && host.hostChestCarries.Count == 0,
                "next real plan places only the previously failed ordinal");
            host.ResendHostCarryResolve(peer.handle, token, 1);
            byte[] combined = host.LastPacket(ChestCarryWire.MsgChestCarryRemove);
            List<ChestCarryWire.RemoveRecord> merged;
            Check(ChestCarryWire.ReadRemove(combined, out resultToken, out merged) && merged.Count == 2
                && merged[0].floor == 5 && merged[1].floor == 6 && merged[1].ordinal == 1,
                "actual host result merge preserves each ordinal's placement floor");
            int beforeClient = CachedChestData.Spawned.Count;
            client.Receive(combined);
            client.Receive(combined);
            Check(CachedChestData.Spawned.Count == beforeClient + 1
                && CachedChestData.Spawned[beforeClient].Position.x == 71,
                "mixed-floor ordinal results spawn only the current-floor chest once");
            Check(client.item.Cache.Count == 0 && client.pendingChestCarries.Count == 0,
                "old and current ordinal completions both settle their original cache references");
        }

        private static void RegisterRemoteCarry(EtgMultiplayerPlugin host, Peer peer, uint token,
            int quality, byte pad = 0)
        {
            ChestCarryWire.Record record = new ChestCarryWire.Record { quality = (sbyte)quality, pad = pad };
            host.UseScene();
            host.HandleChestCarry(ChestCarryWire.BuildCarry(token, (byte)peer.assignedSlot,
                new List<ChestCarryWire.Record> { record }), peer);
        }

        private static void TestCarryPlanBudgetAndFailureRetry()
        {
            Time.unscaledTime = 0;
            CachedChestData.Spawned.Clear();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Peer peer = new Peer { assignedSlot = 1, handle = new PeerHandle(1), loadedFloor = 5 };
            host.peers.Add(peer.handle, peer);
            host.TickChestCarryPlan();
            RegisterRemoteCarry(host, peer, 71, ChestCarryWire.QualityB, ChestCarryWire.PadDoubleTeleporters);
            RegisterRemoteCarry(host, peer, 72, ChestCarryWire.QualityB);
            RegisterRemoteCarry(host, peer, 73, ChestCarryWire.QualityB);
            host.UseScene();
            host.room.PlacementOutcomes.Enqueue(false);
            host.room.PlacementOutcomes.Enqueue(true);
            host.room.PlacementOutcomes.Enqueue(true);
            Time.unscaledTime = 2;
            host.TickChestCarryPlan();
            HostChestCarry failed = host.hostChestCarries[ChestCarryKey(1, 71)];
            Check(CachedChestData.Spawned.Count == 1 && host.chestCarryFailed == 1
                && failed.records[0].quality == ChestCarryWire.QualityA && failed.lastAttemptedFloor[0] == 5,
                "failed remote carry retains its upgrade while sharing the two-spawn frame budget");

            int attemptsAfterFirstFrame = host.room.PlacementAttempts;
            Time.unscaledTime += 0.016f;
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 2 && host.room.PlacementAttempts == attemptsAfterFirstFrame + 1
                && host.hostChestCarries.Count == 1 && failed.lastAttemptedFloor[0] == 5,
                "next frame advances to another carry without retrying the failed chest on this floor");

            host.hostFloorCounter = 6;
            peer.loadedFloor = 6;
            host.TickChestCarryPlan();
            Time.unscaledTime = 4;
            host.TickChestCarryPlan();
            uint resultToken;
            List<ChestCarryWire.RemoveRecord> resolved;
            Check(CachedChestData.Spawned.Count == 3 && CachedChestData.Spawned[2].Quality == ChestCarryWire.QualityS
                && host.hostChestCarries.Count == 0
                && ChestCarryWire.ReadRemove(host.LastPacket(ChestCarryWire.MsgChestCarryRemove), out resultToken, out resolved)
                && resolved.Count == 1 && resolved[0].ordinal == 0 && resolved[0].quality == ChestCarryWire.QualityS,
                "remote failed cache upgrades cumulatively once per floor and publishes the final quality");
        }

        private static void TestLocalCarryQualitySurvivesFailedFloor()
        {
            Time.unscaledTime = 0;
            CachedChestData.Spawned.Clear();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            host.player.DoubleTeleporters = true;
            CachedChestData cache = new CachedChestData(ChestCarryWire.Serialize(ChestCarryWire.QualityB, 0));
            host.item.Cache.Add(cache);
            host.hostFloorCounter = 6;
            host.room.CanPlace = false;
            host.UseScene();
            ChestCarryFloorPrefix(host.item);
            host.TickChestCarryPlan();
            Time.unscaledTime = 2;
            host.TickChestCarryPlan();
            int attemptsAfterFailure = host.room.PlacementAttempts;
            Check(host.item.Cache.Count == 1 && cache.Quality == ChestCarryWire.QualityA
                && host.hostChestCarries.Count == 0 && host.chestCarryFailed == 1,
                "failed local cache persists its native double-teleporter upgrade");
            host.TickChestCarryPlan();
            Check(host.room.PlacementAttempts == attemptsAfterFailure && cache.Quality == ChestCarryWire.QualityA,
                "local failed cache waits for the next floor without another same-floor attempt");

            host.hostFloorCounter = 7;
            host.room.CanPlace = true;
            host.UseScene();
            ChestCarryFloorPrefix(host.item);
            host.TickChestCarryPlan();
            Time.unscaledTime = 4;
            host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 1 && CachedChestData.Spawned[0].Quality == ChestCarryWire.QualityS
                && host.item.Cache.Count == 0,
                "local cache advances one more quality tier on the next floor before placement");
        }

        private static void TestRemoteFailedQualityAfterRetryWindow()
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(1);
            CachedChestData cache = new CachedChestData(ChestCarryWire.Serialize(ChestCarryWire.QualityB, 0));
            client.item.Cache.Add(cache);
            client.AnnounceChestCarry(client.item, new List<CachedChestData> { cache }, true);
            byte[] request = client.LastPacket(ChestCarryWire.MsgChestCarry);
            uint token = client.pendingChestCarryOrder[0];
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Peer peer = new Peer { assignedSlot = 1, handle = new PeerHandle(1), loadedFloor = 4 };
            host.peers.Add(peer.handle, peer);
            host.HandleChestCarry(request, peer);
            client.Receive(host.LastPacket(ChestCarryWire.MsgChestCarryAck));
            Time.unscaledTime = 40f;
            client.TickChestCarryAnnounces();
            Check(client.pendingChestCarries.ContainsKey(token) && cache.Quality == ChestCarryWire.QualityB,
                "remote pending cache survives the acknowledged retry window without a placement");
            host.UseScene();
            host.room.CanPlace = false;
            host.TickChestCarryPlan();
            peer.loadedFloor = 5;
            Time.unscaledTime = 42f;
            host.TickChestCarryPlan();
            byte[] update = host.LastPacket(ChestCarryWire.MsgChestCarryAck);
            client.Receive(update);
            Check(cache.Quality == ChestCarryWire.QualityA
                && client.pendingChestCarries[token].records[0].quality == ChestCarryWire.QualityA,
                "failed upgrade proactively updates remote cached quality after retries expire");
            CachedChestData saved = new CachedChestData(cache.Serialize());
            Check(saved.Quality == ChestCarryWire.QualityA && client.item.Cache.Count == 1,
                "remote saved cache retains failed upgrade without consuming the chest");
        }
        private static void TestAuthoritativeCache(bool ackFirst)
        {
            Time.unscaledTime = 0;
            int hostQuality = ackFirst ? ChestCarryWire.QualityA : ChestCarryWire.QualityD;
            byte hostFlags = ackFirst ? ChestCarryWire.FlagMask : (byte)0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(1);
            Chest source = client.AddChest(10.125f, 12.1875f);
            source.Quality = ackFirst ? ChestCarryWire.QualityD : ChestCarryWire.QualityS;
            source.Flags = ackFirst ? (byte)0 : ChestCarryWire.FlagMask;
            client.room.Selected = source;
            client.chestCarryScratch.Add(new CachedChestData(source));
            client.AnnounceChestCarry(client.item, client.chestCarryScratch, true, source);
            uint token = client.pendingChestCarryOrder[0];
            PendingChestCarry pending = client.pendingChestCarries[token];
            CachedChestData originalCache = pending.chests[0];
            byte[] request = client.LastPacket(ChestCarryWire.MsgChestCarry);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Chest hostSource = host.AddChest(10.125f, 12.1875f);
            hostSource.Quality = hostQuality;
            hostSource.Flags = hostFlags;
            Peer peer = new Peer { assignedSlot = 1, handle = new PeerHandle(1), loadedFloor = 5 };
            host.peers.Add(peer.handle, peer);
            host.HandleChestCarry(request, peer);
            HostChestCarry entry = host.hostChestCarries[ChestCarryKey(1, token)];
            Check(entry.records[0].quality == hostQuality && entry.records[0].flags == hostFlags
                && entry.doubleTeleporters, "resolved host entity supplies quality and all four flags while retaining remote synergy");
            byte[] ack = host.LastPacket(ChestCarryWire.MsgChestCarryAck);
            byte[] state = host.LastPacket(MsgEnvironmentState);
            if (!ackFirst)
            {
                client.Receive(state);
                Check(client.item.Cache.Count == 0 && !pending.authorityReceived && !pending.sourceAccepted,
                    "retirement arriving before authority cannot persist the client quality");
            }
            client.Receive(ack);
            if (ackFirst) client.Receive(state);
            Check(pending.authorityReceived && pending.sourceAccepted && client.item.Cache.Count == 1
                && ReferenceEquals(client.item.Cache[0], originalCache) && originalCache.Quality == hostQuality
                && originalCache.Flags == hostFlags, "ACK updates held cache in place before acceptance");
            byte slot; uint retryToken; List<ChestCarryWire.Record> retryRecords;
            Check(ChestCarryWire.ReadCarry(pending.packet, out slot, out retryToken, out retryRecords)
                && retryToken == token && retryRecords[0].quality == hostQuality
                && retryRecords[0].flags == hostFlags && retryRecords[0].DoubleTeleporters,
                "retry packet carries the accepted authority and unchanged token");
            host.UseScene();
            host.HandleChestCarry(request, peer);
            client.Receive(host.LastPacket(ChestCarryWire.MsgChestCarryAck));
            Check(client.item.Cache.Count == 1 && originalCache.Quality == hostQuality
                && host.hostChestCarries.Count == 1 && source.gameObject.DestroyCalls == 1 && hostSource.gameObject.DestroyCalls == 1,
                "duplicate original request replays host authority without repeated cache or retirement");
            string saved = originalCache.Serialize();
            EtgMultiplayerPlugin rejoined = new EtgMultiplayerPlugin(1);
            rejoined.item.Cache.Add(new CachedChestData(saved));
            ChestCarryMidGamePostfix(rejoined.item);
            byte[] restored = rejoined.LastPacket(ChestCarryWire.MsgChestCarry);
            List<ChestCarryWire.Record> restoredRecords;
            Check(ChestCarryWire.ReadCarry(restored, out slot, out retryToken, out restoredRecords)
                && restoredRecords[0].sourceId == 0 && restoredRecords[0].quality == hostQuality
                && restoredRecords[0].flags == hostFlags, "saved accepted cache reannounces authority through native no-source restore branch");
            client.UseScene(); client.myFloor = 6; client.ClearChestCarrySources();
            Check(pending.sourceId == 0 && pending.records[0].quality == hostQuality
                && pending.chests[0].Quality == hostQuality, "next floor retains authority after detaching source");
            host.UseScene(); host.hostFloorCounter = 6; peer.loadedFloor = 6;
            CachedChestData.Spawned.Clear();
            host.TickChestCarryPlan(); Time.unscaledTime = 2; host.TickChestCarryPlan();
            Check(CachedChestData.Spawned.Count == 1 && CachedChestData.Spawned[0].Quality == (ackFirst ? ChestCarryWire.QualityS : ChestCarryWire.QualityC)
                && CachedChestData.Spawned[0].Flags == hostFlags,
                "next-floor double teleporter upgrades host A to S or D to C with authoritative special flags");
            client.Receive(host.LastPacket(ChestCarryWire.MsgChestCarryRemove));
            Check(client.item.Cache.Count == 0 && client.pendingChestCarries.Count == 0,
                "authoritative placement settles the same cached reference");
        }

        private static void TestLostAuthorityAcrossFloor(bool placedBeforeRetry)
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(1);
            Chest source = client.AddChest(10, 12);
            source.Quality = ChestCarryWire.QualityD;
            client.room.Selected = source;
            ChestCarryEffectPrefix(client.item, client.player);
            uint token = client.pendingChestCarryOrder[0];
            byte[] request = client.LastPacket(ChestCarryWire.MsgChestCarry);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(0);
            Chest hostSource = host.AddChest(10, 12);
            hostSource.Quality = ChestCarryWire.QualityS;
            Peer peer = new Peer { assignedSlot = 1, handle = new PeerHandle(1) };
            host.HandleChestCarry(request, peer);
            client.Receive(host.LastPacket(MsgEnvironmentState));
            client.myFloor = 6; client.ClearChestCarrySources(); client.scene.Clear(); client.environmentStates.Clear();
            Time.unscaledTime = 1;
            client.TickChestCarryAnnounces();
            Check(client.pendingChestCarries.ContainsKey(token) && client.item.Cache.Count == 0,
                "lost authority remains retryable across floor with no speculative persisted value");
            host.UseScene(); host.hostFloorCounter = 6;
            if (placedBeforeRetry)
            {
                host.TickChestCarryPlan(); Time.unscaledTime = 3; host.TickChestCarryPlan();
            }
            host.HandleChestCarry(client.LastPacket(ChestCarryWire.MsgChestCarry), peer);
            client.Receive(host.LastPacket(ChestCarryWire.MsgChestCarryAck));
            if (placedBeforeRetry)
            {
                PendingChestCarry awaiting;
                Check(client.item.Cache.Count == 0 && client.pendingChestCarries.TryGetValue(token, out awaiting)
                    && !awaiting.authorityReceived,
                    "already placed duplicate with zero authority records never accepts speculative cache");
                byte[] settlement = host.LastPacket(ChestCarryWire.MsgChestCarryRemove);
                client.Receive(settlement);
                client.Receive(settlement);
                Check(client.item.Cache.Count == 0 && client.pendingChestCarries.Count == 0,
                    "placement before ACK settles original token without resurrecting carried cache");
                return;
            }
            Check(client.item.Cache.Count == 1 && client.item.Cache[0].Quality == ChestCarryWire.QualityS
                && client.pendingChestCarries[token].records[0].quality == ChestCarryWire.QualityS,
                "cross-floor duplicate recovers original host authority after source retirement");
        }

        private static void TestAuthorityAckWire()
        {
            var records = new List<ChestCarryWire.Record> { new ChestCarryWire.Record { quality = 5, flags = 15, pad = 1 } };
            byte[] ack = ChestCarryWire.BuildAck(9, ChestCarryWire.AckRegistered, 0, records);
            uint token; byte status, reason; List<ChestCarryWire.Record> accepted;
            Check(ack.Length == 17 && ChestCarryWire.ReadAck(ack, out token, out status, out reason, out accepted)
                && accepted.Count == 1 && accepted[0].quality == 5 && accepted[0].flags == 15 && accepted[0].DoubleTeleporters,
                "authoritative ACK roundtrips quality flags and synergy");
            byte[] truncated = new byte[16]; Array.Copy(ack, truncated, 16);
            Check(!ChestCarryWire.ValidateCarryAck(truncated), "truncated authority ACK rejected");
            byte[] trailing = new byte[18]; Array.Copy(ack, trailing, ack.Length);
            Check(!ChestCarryWire.ValidateCarryAck(trailing), "trailing authority ACK rejected");
            ack[14] = 255;
            Check(!ChestCarryWire.ValidateCarryAck(ack), "unknown authority quality rejected at wire boundary");
            Check(!ChestCarryWire.ValidateCarryAck(ChestCarryWire.BuildAck(9, ChestCarryWire.AckRegistered, 0)),
                "registered ACK cannot omit authority");
            Check(ChestCarryWire.ValidateCarryAck(ChestCarryWire.BuildAck(9, ChestCarryWire.AckDuplicate, 0))
                && ChestCarryWire.ValidateCarryAck(ChestCarryWire.BuildAck(9, ChestCarryWire.AckRejected, ChestCarryWire.ReasonSource)),
                "terminal duplicate and rejection retain empty ACK format");
        }

        public static int Main()
        {
            TestClientSource(false);
            TestClientSource(true);
            TestRejectionAndNeighbor();
            TestHostAndFloor();
            TestDeferredSource();
            TestOwnerSlotsAndWire();
            TestMissedPlacementAcrossFloors();
            TestPartialResultsAcrossFloors();
            TestCarryPlanBudgetAndFailureRetry();
            TestLocalCarryQualitySurvivesFailedFloor();
            TestRemoteFailedQualityAfterRetryWindow();
            TestAuthoritativeCache(false);
            TestAuthoritativeCache(true);
            TestLostAuthorityAcrossFloor(false);
            TestLostAuthorityAcrossFloor(true);
            TestAuthorityAckWire();
            Check(AkSoundEngine.Events.Count > 0 && SpawnManager.VfxPositions.Count > 0, "native event and teleport VFX ports are actually called");
            Console.WriteLine("CHEST_SOURCE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
