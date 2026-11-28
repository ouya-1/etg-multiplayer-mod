using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public int GetInstanceID() { return instanceId; }
        public static implicit operator bool(Object value) { return value != null; }
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            return ChestFixture.Clone(prefab.GetComponent<Chest>(), position).gameObject;
        }
        public static void Destroy(GameObject target, float delay)
        {
            Chest chest = target.GetComponent<Chest>();
            StaticReferenceManager.AllChests.Remove(chest);
            chest.retired = true;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        public MajorBreakable majorBreakable;
        public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
        public FixtureSprite sprite = new FixtureSprite();
        public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        private readonly List<IEnumerator> routines = new List<IEnumerator>();
        public void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) routines.Add(routine); }
        public void StopCoroutine(IEnumerator routine) { routines.Remove(routine); }
    }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        public Transform transform = new Transform();
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public void Add(Component component) { component.gameObject = this; components[component.GetType()] = component; }
        public T GetComponent<T>() where T : class
        {
            Component component;
            return components.TryGetValue(typeof(T), out component) ? component as T : null;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public struct Quaternion { public static Quaternion identity; }
    public static class Mathf { public static int RoundToInt(float value) { return (int)Math.Round(value); } }
    public static class Time { public static float unscaledTime; }
    public static class Random
    {
        public static int reads;
        public static float value { [MethodImpl(MethodImplOptions.NoInlining)] get { reads++; return 0.5f; } }
    }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero;
    public Vector3 ToVector3() { return new Vector3(x, y, 0); }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x ^ y; }
}
public static class RoomExtensions
{
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return GameManager.Instance.Dungeon.room; }
    public static RoomHandler GetAbsoluteRoom(this Vector2 position) { return GameManager.Instance.Dungeon.room; }
}
namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition = new IntVector2(4, 8); }
    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public HashSet<Chest> interactables = new HashSet<Chest>();
        public bool IsRegistered(Chest chest) { return interactables.Contains(chest); }
        public void DeregisterInteractable(Chest chest) { interactables.Remove(chest); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Chest Reward(bool synergy, Chest prefab, IntVector2 position)
        {
            if (synergy) return Chest.Spawn(prefab, position);
            return Chest.Spawn(prefab, position, this, true);
        }
    }
    public class Dungeon : MonoBehaviour
    {
        public RoomHandler room = new RoomHandler();
        public RoomHandler GetRoomFromPosition(IntVector2 position) { return room; }
    }
}
public class GenericLootTable { }
public class LootTable
{
    public GenericLootTable lootTable;
    public bool canDropMultipleItems = true;
    public List<GenericLootTable> overrideItemLootTables = new List<GenericLootTable> { new GenericLootTable() };
}
public class RewardManager
{
    public Chest D_Chest, C_Chest, B_Chest, A_Chest, S_Chest, Rainbow_Chest, Synergy_Chest;
    public GenericLootTable GunsLootTable = new GenericLootTable(), ItemsLootTable = new GenericLootTable();
    public RewardManager()
    {
        D_Chest = new Chest { prefabKind = 1 }; C_Chest = new Chest { prefabKind = 2 };
        B_Chest = new Chest { prefabKind = 3 }; A_Chest = new Chest { prefabKind = 4 };
        S_Chest = new Chest { prefabKind = 5 }; Rainbow_Chest = new Chest { prefabKind = 6 };
        Synergy_Chest = new Chest { prefabKind = 7 };
    }
}
public class GameManager
{
    public static GameManager Instance;
    public RewardManager RewardManager = new RewardManager();
    public Dungeon Dungeon = new Dungeon();
}
public class Renderer { public bool enabled; }
public class tk2dSpriteAnimator
{
    public Renderer renderer = new Renderer();
    public int plays;
    public string played;
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return false; }
    public bool IsPlaying(string clip) { return played == clip; }
    public void Stop() { }
    public void ForceClearCurrentClip() { }
    public tk2dSpriteAnimationClip GetClipByName(string name) { return CurrentClip; }
    public void Play(string name = null) { plays++; played = name; }
}
public class tk2dSpriteAnimationClip
{
    public class Frame { public int spriteId; }
    public Frame[] frames = { new Frame() };
}
public class FixtureSprite : UnityEngine.Object
{
    public Vector2 WorldCenter;
    public int spriteId;
    public void SetSprite(string name) { }
    public void SetSprite(int value) { spriteId = value; }
}
public class PixelCollider { public int ManualOffsetX = 1, ManualOffsetY = 1, ManualWidth = 32, ManualHeight = 20; }
public class SpeculativeRigidbody { public PixelCollider PrimaryPixelCollider = new PixelCollider(); public void Reinitialize() { } }
public partial class Chest : MonoBehaviour
{
    public byte prefabKind;
    public GeneralChestType ChestType;
    public SpecialChestIdentifier ChestIdentifier;
    public bool IsRainbowChest, IsLocked, IsLockBroken, IsSealed, PreventFuse, IsOpen, pickedUp, IsTruthChest, retired, TemporarilyUnopenable;
    private bool m_isMimic, m_isGlitchChest;
    public bool IsMimic { get { return m_isMimic; } }
    public bool IsGlitched { get { return m_isGlitchChest; } }
    public bool IsBroken { get { return majorBreakable.IsDestroyed; } }
    public string MimicGuid = "fixture-mimic", overrideOpenAnimName, openAnimName = "open", overrideSpawnAnimName, overrideBreakAnimName, spawnAnimName = "";
    private bool m_cachedLockedState;
    private bool m_temporarilyUnopenable { get { return TemporarilyUnopenable; } }
    private int m_cachedShadowSpriteID = -1, m_cachedSpriteForCoop = -1;
    private IntVector2 m_cachedCoopManualOffset, m_cachedCoopManualDimensions;
    public FixtureSprite ShadowSprite;
    public LootTable lootTable = new LootTable();
    public tk2dSpriteAnimator LockAnimator = new tk2dSpriteAnimator();
    public tk2dSpriteAnimator[] SubAnimators = new tk2dSpriteAnimator[0];
    private RoomHandler m_room;
    public bool minimap;
    public int physicalInitializations, mimicRoutines;
    public Chest()
    {
        GameObject root = new GameObject(); root.Add(this);
        majorBreakable = new MajorBreakable(); root.Add(majorBreakable);
    }
    public RoomHandler GetAbsoluteParentRoom() { return m_room; }
    public void HandleSpawnBehavior()
    {
        Initialize(); StaticReferenceManager.AllChests.Add(this);
        EtgMultiplayer.EtgMultiplayerPlugin.FixtureFreezeSpawn(this);
        if (ChestFixture.shiftOnSpawn) transform.position = new Vector3(transform.position.x + 0.75f, transform.position.y + 0.5f, -2);
        TemporarilyUnopenable = ChestFixture.delayBirth;
        if (ChestFixture.coopAtSpawn) StartCoroutine(HandleCoopChestTransform());
        if (!TemporarilyUnopenable) FinishBirth();
    }
    public void FinishBirth() { TemporarilyUnopenable = false; if (m_room != null) m_room.interactables.Add(this); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Initialize()
    {
        physicalInitializations++;
        float draw = UnityEngine.Random.value;
        ChestFixture.HostInitialize(this, draw);
    }
    public void BecomeRainbowChest() { IsRainbowChest = true; }
    public void BecomeGlitchChest() { m_isGlitchChest = true; }
    public void SetMimic(bool value) { m_isMimic = value; }
    private IEnumerator MimicIdleAnimCR() { mimicRoutines++; yield break; }
    public void RegisterChestOnMinimap(RoomHandler room) { minimap = true; }
    public void DeregisterChestOnMinimap() { minimap = false; }
}
public class MajorBreakable : Component
{
    public float HitPoints = 100;
    public bool IsDestroyed, usesTemporaryZeroHitPointsState = true, TemporarilyInvulnerable;
    public int breaks;
    public string overrideSpriteNameToUseAtZeroHP;
    public void Break(Vector2 direction) { IsDestroyed = true; breaks++; }
    public void ApplyDamage(float damage, Vector2 direction, bool first, bool second, bool third) { HitPoints -= damage; }
}
public class MinorBreakable : Component
{
    public bool goopsOnBreak, canSpawnFairy, IsBroken;
    public void Break() { throw new NotSupportedException(); }
}
public class BreakableObject : Component { }
public class FlippableCover : Component { }
public class BasicTrapController { public void Trigger() { throw new NotSupportedException(); } }
public class HangingObjectController { }
public class BreakableColumn { }
public class PlayerController { }
public class ChestTeleporterItem { public GameObject TeleportVFX = new GameObject(); }
public static class PickupObjectDatabase { public static object GetById(int id) { return new ChestTeleporterItem(); } }
public static class SpawnManager { public static void SpawnVFX(GameObject prefab, Vector2 position, Quaternion rotation, bool active) { } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public static class StaticReferenceManager { public static List<Chest> AllChests = new List<Chest>(); }
public static class ChestCarryWire { public struct Record { public int sourceId; public float x, y; } }
public static class ChestFixture
{
    public static bool client, delayBirth, shiftOnSpawn, coopAtSpawn;
    public static int spawns;
    public static ushort flags;
    public static byte chestType, identifier, lootKind;
    public static Chest Clone(Chest prefab, Vector3 position)
    {
        spawns++;
        Chest chest = new Chest { prefabKind = prefab.prefabKind };
        chest.transform.position = position;
        return chest;
    }
    public static void HostInitialize(Chest chest, float draw)
    {
        if (client) throw new InvalidOperationException("client-random-reroll");
        chest.ChestType = (Chest.GeneralChestType)chestType;
        chest.ChestIdentifier = (Chest.SpecialChestIdentifier)identifier;
        chest.lootTable.lootTable = lootKind == 1 ? GameManager.Instance.RewardManager.GunsLootTable : GameManager.Instance.RewardManager.ItemsLootTable;
        chest.IsRainbowChest = (flags & 1) != 0;
        if ((flags & 2) != 0) chest.BecomeGlitchChest();
        chest.SetMimic((flags & 4) != 0 && chest.MimicGuid != null);
        chest.IsLocked = (flags & 8) != 0; chest.IsLockBroken = (flags & 16) != 0;
        chest.IsSealed = (flags & 32) != 0; chest.PreventFuse = (flags & 64) != 0;
    }
}
public static class RatTrapdoorWire { public const int Header = 52; public const byte EnvironmentKind = 17, State = 1; public static object Read(byte[] packet) { throw new NotSupportedException(); } public static bool Valid(byte[] packet, byte revision) { throw new NotSupportedException(); } }
public static class RatMazeWire { public const byte EnvironmentKind = 18; }
public static class NpcBlocknerWire { public const byte EnvironmentKind = 19; public static bool Valid(byte[] packet, byte revision) { throw new NotSupportedException(); } }
public static class DemonFaceWaterWire { public const byte EnvironmentKind = 20; public static object Read(byte[] packet) { throw new NotSupportedException(); } public static bool Valid(byte[] packet, byte revision) { throw new NotSupportedException(); } }
public static class CrestDoorWire { public const byte EnvironmentKind = 21; public static bool IsCompletePacket(byte[] packet, uint magic, byte revision) { throw new NotSupportedException(); } }
public static class KickableWire { public const byte EnvironmentKind = 22; }
public static class FireplaceWire { public const byte EnvironmentKind = 23; }
public static class PressureDoorWire { public const byte EnvironmentKind = 24; }
public static class TorchWire { public const byte EnvironmentKind = 25; public static object Read(byte[] packet) { throw new NotSupportedException(); } public static bool Valid(byte[] packet, byte revision) { throw new NotSupportedException(); } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public static void FixtureFreezeSpawn(Chest chest)
        {
            if (Instance == null) return;
            Instance.FreezeEnvironmentId(EnvironmentChest, chest);
            Instance.FreezeEnvironmentId(EnvironmentMajor, chest.majorBreakable);
        }
        private bool IsClient, sessionStarted = true, ready = true;
        private bool clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, gunSoulWorldRecoveryReady;
        private bool replayingEnvironment, replayingTrap, replayingCoopChestBreak;
        private int mySlot = 2, myFloor = 1;
        private uint sessionEpoch = 1;
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private readonly HashSet<RoomHandler> bossRewardRooms = new HashSet<RoomHandler>();
        private const byte EnvironmentSellPit = 30, EnvironmentCursePot = 31, EnvironmentDragunBridge = 32;
        private const byte BigShotgunEnvironmentKind = 33;
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private static bool ValidNpcPersonalVariantPacket(byte[] packet) { throw new NotSupportedException(); }
        private static bool ValidBigShotgunRequest(byte[] packet, byte revision) { throw new NotSupportedException(); }
        private sealed class PendingChestCarry { public int sourceId; public bool sourceAccepted; }
        private readonly Dictionary<uint, PendingChestCarry> pendingChestCarries = new Dictionary<uint, PendingChestCarry>();
        private void AcceptChestCarrySource(PendingChestCarry pending) { throw new NotSupportedException(); }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private bool EnvironmentSceneReady() { return ready; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsNpcPersonalReward(Component value) { return false; }
        private static int KickableEnvironmentId(Component value) { throw new NotSupportedException(); }
        private static int TableId(FlippableCover value) { throw new NotSupportedException(); }
        private void LogBoth(string text) { }
        private void EnvironmentLogThrottled(string name, string text) { }
        private void PerfDeferredWork(double duration, string name) { }
        private double ProfileSeconds(long ticks) { return 0; }
        private void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0) { }
        private void HandleRatTrapdoorState(object value) { throw new NotSupportedException(); }
        private void HandleRatMazeState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleNpcBlocknerState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleSellPitState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleCursePotState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleDemonFaceWaterState(object value) { throw new NotSupportedException(); }
        private void HandleCrestDoorState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleKickableState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleFireplaceState(byte[] packet) { throw new NotSupportedException(); }
        private void HandlePressureDoorState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleTorchState(object value) { throw new NotSupportedException(); }
        private void TryReplayDragunBridge(EnvironmentState state) { throw new NotSupportedException(); }
        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet) { throw new NotSupportedException(); }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(object spawn) { throw new NotSupportedException(); }
        private BasicTrapController FindTrap(int id, Vector2 position) { throw new NotSupportedException(); }
        private HangingObjectController FindHanging(int id, Vector2 position) { throw new NotSupportedException(); }
        private bool CallHangingFall(HangingObjectController value) { throw new NotSupportedException(); }
        private BreakableColumn FindColumn(int id, Vector2 position) { throw new NotSupportedException(); }
        private bool ReplayColumnState(BreakableColumn column, byte status) { throw new NotSupportedException(); }
        private bool PrepareKickableBreak(MinorBreakable minor, Vector2 position) { throw new NotSupportedException(); }
        private IEnumerator RunChestExchange(Chest chest, bool open) { throw new NotSupportedException(); }
        private Chest FindTruthChest(int id) { return null; }
        private void ApplyTruthChestUnseal(Chest chest) { throw new NotSupportedException(); }
        private bool TryReplayTruthChestUnseal(int id) { throw new NotSupportedException(); }
        private void RestoreTruthChestUnseal(Chest chest) { if (chest.IsTruthChest) throw new NotSupportedException(); }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source)
        {
            if (kind != EnvironmentMajor) throw new NotSupportedException();
            foreach (Chest chest in StaticReferenceManager.AllChests)
                if (EnvironmentId(kind, chest.majorBreakable) == id) return chest.majorBreakable;
            return null;
        }
    }
}
