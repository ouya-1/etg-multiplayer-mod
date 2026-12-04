using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int next;
        private readonly int instance = ++next;
        public int GetInstanceID() { return instance; }
        public static implicit operator bool(Object value) { return value != null; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public string name { get { return gameObject.name; } }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : Component { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        public string name;
        public readonly Transform transform;
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public GameObject(string value = "object") { name = value; transform = new Transform { gameObject = this }; }
        public void Add(Component value) { value.gameObject = this; components[value.GetType()] = value; }
        public T GetComponent<T>() where T : Component
        {
            Component value;
            return components.TryGetValue(typeof(T), out value) ? (T)value : null;
        }
    }
    public class Transform : Component
    {
        public Vector3 position;
        public Transform lockRoot;
        public Transform Find(string value) { return value == "lock" ? lockRoot : null; }
    }
    public class MonoBehaviour : Component
    {
        public MajorBreakable majorBreakable;
        public tk2dSpriteAnimator spriteAnimator;
        public FixtureSprite sprite = new FixtureSprite();
        public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        public readonly List<IEnumerator> routines = new List<IEnumerator>();
        public void StartCoroutine(IEnumerator routine) { routines.Add(routine); }
        public void StopCoroutine(IEnumerator routine) { routines.Remove(routine); }
        public void Drain()
        {
            foreach (IEnumerator routine in new List<IEnumerator>(routines))
                if (!routine.MoveNext()) routines.Remove(routine);
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
    }
}
public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x ^ y; }
}
public static class WorldExtensions
{
    public static IntVector2 IntXY(this Vector3 value, VectorConversions mode) { return new IntVector2((int)value.x, (int)value.y); }
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return GameManager.Instance.Dungeon.room; }
}
namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public List<Chest> chests = new List<Chest>();
        public List<T> GetComponentsInRoom<T>() where T : Chest
        {
            List<T> found = new List<T>();
            foreach (Chest chest in chests) found.Add((T)chest);
            return found;
        }
        public bool IsRegistered(Chest chest) { return chests.Contains(chest); }
        public void DeregisterInteractable(Chest chest) { }
    }
    public class Dungeon : MonoBehaviour
    {
        public RoomHandler room = new RoomHandler();
        public RoomHandler GetRoomFromPosition(IntVector2 value) { return room; }
    }
}
public class PlayerConsumables { public bool InfiniteKeys; public int KeyBullets, ResourcefulRatKeys; }
public class PlayerController : MonoBehaviour { public PlayerConsumables carriedConsumables = new PlayerConsumables(); }
public enum TrackedStats { CHESTS_UNLOCKED_WITH_KEY_BULLETS }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public float keyOpens;
    public void RegisterStatChange(TrackedStats stat, float amount) { keyOpens += amount; }
}
public class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public static class BraveTime { public static float DeltaTime; }
namespace HutongGames.PlayMaker
{
    public class TooltipAttribute : Attribute { public TooltipAttribute(string value) { } }
    public class ActionCategoryAttribute : Attribute { public ActionCategoryAttribute(string value) { } }
    public class FsmFloat
    {
        public float Value;
        public static implicit operator FsmFloat(float value) { return new FsmFloat { Value = value }; }
    }
    public class FsmBool
    {
        public bool Value;
        public static implicit operator FsmBool(bool value) { return new FsmBool { Value = value }; }
    }
    public class FsmStateAction
    {
        public GameObject Owner;
        public int finishes;
        public virtual void Reset() { }
        public virtual void OnEnter() { }
        public virtual void OnUpdate() { }
        public virtual void OnExit() { }
        public void Finish() { finishes++; }
    }
}
public class FixtureRenderer { public bool enabled = true; }
public class FixtureSprite : UnityEngine.Object
{
    public int spriteId;
    public void SetSprite(string value) { }
    public void SetSprite(int value) { spriteId = value; }
}
public class tk2dSpriteAnimationClip
{
    public class Frame { public int spriteId; }
    public Frame[] frames = new Frame[] { new Frame() };
}
public class tk2dSpriteAnimator : Component
{
    public FixtureRenderer renderer = new FixtureRenderer();
    public bool block;
    public string played;
    public int unsealAnimations;
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return block; }
    public bool IsPlaying(string clip) { return played == clip; }
    public void StopAndResetFrame() { }
    public void PlayAndDestroyObject(string clip) { unsealAnimations++; played = clip; }
    public void Stop() { block = false; }
    public void ForceClearCurrentClip() { }
    public void Play(string clip) { played = clip; }
    public void Play() { }
    public tk2dSpriteAnimationClip GetClipByName(string clip) { return CurrentClip; }
}
public class PixelCollider { public int ManualOffsetX = 1, ManualOffsetY = 1, ManualWidth = 32, ManualHeight = 20; }
public class SpeculativeRigidbody { public PixelCollider PrimaryPixelCollider = new PixelCollider(); public void Reinitialize() { } }
public partial class Chest : MonoBehaviour
{
    public enum SpecialChestIdentifier { NORMAL, RAT }
    public bool IsLocked = true, IsSealed = true, IsOpen, IsBroken, pickedUp;
    public bool IsLockBroken, IsGlitched;
    public bool IsTruthChest { get { return name.Contains("TruthChest"); } }
    public string overrideOpenAnimName, overrideSpawnAnimName, overrideBreakAnimName;
    public string spawnAnimName = "", openAnimName = "open";
    public tk2dSpriteAnimator LockAnimator;
    public FixtureSprite ShadowSprite;
    public SpecialChestIdentifier ChestIdentifier;
    public tk2dSpriteAnimator[] SubAnimators = new tk2dSpriteAnimator[0];
    private bool m_cachedLockedState, m_temporarilyUnopenable;
    private int m_cachedShadowSpriteID = -1, m_cachedSpriteForCoop = -1;
    private IntVector2 m_cachedCoopManualOffset, m_cachedCoopManualDimensions;
    public int nativeOpens, nativeBreaks;
    public Chest(string value, float horizontal = 6, float vertical = 7)
    {
        gameObject = new GameObject(value);
        gameObject.Add(this);
        transform.position = new Vector3(horizontal, vertical, 0);
        majorBreakable = new MajorBreakable();
        gameObject.Add(majorBreakable);
        spriteAnimator = new tk2dSpriteAnimator();
        gameObject.Add(spriteAnimator);
        GameObject lockObject = new GameObject("lock");
        LockAnimator = new tk2dSpriteAnimator();
        lockObject.Add(LockAnimator);
        transform.lockRoot = lockObject.transform;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnBroken() { nativeBreaks++; IsBroken = pickedUp = true; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Open(PlayerController player) { nativeOpens++; IsOpen = pickedUp = true; }
    public void Unlock() { IsLocked = false; }
}
public class MajorBreakable : Component
{
    public bool IsDestroyed, usesTemporaryZeroHitPointsState;
    public float HitPoints = 40;
    public string overrideSpriteNameToUseAtZeroHP;
    public void Break(Vector2 direction)
    {
        if (IsDestroyed) return;
        IsDestroyed = true;
        GetComponent<Chest>().OnBroken();
    }
    public void ApplyDamage(float amount, Vector2 direction, bool source, bool explosion, bool force) { HitPoints -= amount; }
}
public class MinorBreakable : Component
{
    public bool IsBroken, goopsOnBreak, canSpawnFairy;
    public void Break() { IsBroken = true; }
}
public class BreakableObject : Component { public void Break() { } }
public class BasicTrapController { public void Trigger() { throw new NotSupportedException(); } }
public class HangingObjectController { }
public class BreakableColumn { }
public class FlippableCover : Component { }
public static class StaticReferenceManager { public static List<Chest> AllChests = new List<Chest>(); }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public struct TorchEvent { public int Id; public uint Revision; public float X, Y; public byte Slot; public bool Request; }
public struct DemonFaceWaterEvent { public int Id; public uint Sequence; public float X, Y; public byte Slot; public bool Request; }
public struct FireplaceEvent { public int Slot; }
public struct KickableEvent { public int Slot; }
public static class TorchWire
{
    public const byte EnvironmentKind = 14;
    public static TorchEvent Read(byte[] packet) { throw new NotSupportedException(); }
}
public static class DemonFaceWaterWire
{
    public const byte EnvironmentKind = 15;
    public static DemonFaceWaterEvent Read(byte[] packet) { throw new NotSupportedException(); }
}
public static class FireplaceWire
{
    public const byte EnvironmentKind = 9;
    public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out FireplaceEvent value) { throw new NotSupportedException(); }
}
public static class KickableWire
{
    public const byte EnvironmentKind = 10;
    public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out KickableEvent value) { throw new NotSupportedException(); }
}
public static class CrestDoorWire { public const byte EnvironmentKind = 11; }
public static class PressureDoorWire { public const byte EnvironmentKind = 8; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte BigShotgunEnvironmentKind = 18;
        private byte ApplyBigShotgunRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Big Shotgun requests are outside the Truth fixture."); }
        private void CompleteBigShotgun(uint request, byte outcome)
        { throw new NotSupportedException("Big Shotgun acknowledgements are outside the Truth fixture."); }
        private bool clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, gunSoulWorldRecoveryReady;
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Blockner requests are outside the Truth fixture."); }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the Truth fixture."); }
        private sealed class NpcPersonalVariant { public int source; }
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Personal NPC request is outside the Truth fixture."); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid owner)
        { throw new NotSupportedException("Personal NPC execution is outside the Truth fixture."); }
        private void CompleteNpcPersonalVariant(uint request, byte outcome)
        { throw new NotSupportedException("Personal NPC acknowledgement is outside the Truth fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting = true, IsClient, TransportReady = true, HasManualPeer = true;
        private enum LinkState { Connected, Connecting }
        private LinkState link = LinkState.Connected;
        private bool chestSendBlocked;
        private bool TrySendChestKeyRequest(byte[] packet)
        {
            if (chestSendBlocked) return false;
            SendWorldPacket(packet, manualPeer);
            return true;
        }
        private static bool drillOwnsChest;
        private static bool DrillChestInteractPrefix(Chest chest) { return !drillOwnsChest; }
        private bool replayingEnvironment, replayingTrap, replayingCoopChestBreak, coopChestMode;
        private uint sessionEpoch = 1;
        private int hostFloorCounter = 1, myFloor = 1;
        private byte mySlot = 1;
        private const byte EnvironmentSellPit = 16, EnvironmentCursePot = 13, EnvironmentDragunBridge = 7;
        private const float FireplacePositionWaitSeconds = 5;
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly List<byte[]> broadcasts = new List<byte[]>(), sends = new List<byte[]>();
        private struct PeerHandle { public bool IsValid { get { return true; } } }
        private PeerHandle manualPeer;
        private sealed class Peer
        {
            public Guid participantId;
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 1;
            public PeerHandle handle;
            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        private sealed class PendingChestCarry { public int sourceId; public bool sourceAccepted; }
        private readonly Dictionary<uint, PendingChestCarry> pendingChestCarries = new Dictionary<uint, PendingChestCarry>();
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sends.Add(packet); }
        private bool EnvironmentSceneReady() { return true; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void LogBoth(string text) { }
        private void EnvironmentLogThrottled(string name, string text) { }
        private void PerfDeferredWork(double duration, string name) { }
        private void PerfBusinessApplied(float received, string name) { }
        private double ProfileSeconds(long ticks) { return 0; }
        private void ProfileRetry() { }
        private static int KickableEnvironmentId(Component component) { return 0; }
        private static int TableId(FlippableCover table) { throw new NotSupportedException(); }
        private bool IsEnvironmentDirection(byte value) { return value <= 3; }
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { return false; }
        private byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle source) { throw new NotSupportedException(); }
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint txn, PeerHandle source) { throw new NotSupportedException(); }
        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool wait) { throw new NotSupportedException(); }
        private byte ApplyKickableRequest(byte[] packet, int slot) { throw new NotSupportedException(); }
        private byte ApplyTorchRequest(TorchEvent value) { throw new NotSupportedException(); }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value) { throw new NotSupportedException(); }
        private void HandleCursePotRequest(byte[] packet, Peer peer) { throw new NotSupportedException(); }
        private void HandleSellPitState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleCursePotState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleDemonFaceWaterState(DemonFaceWaterEvent value) { throw new NotSupportedException(); }
        private void HandleCrestDoorState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleKickableState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleFireplaceState(byte[] packet) { throw new NotSupportedException(); }
        private void HandlePressureDoorState(byte[] packet) { throw new NotSupportedException(); }
        private void HandleTorchState(TorchEvent value) { throw new NotSupportedException(); }
        private void TryReplayDragunBridge(EnvironmentState state) { throw new NotSupportedException(); }
        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet) { throw new NotSupportedException(); }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(object spawn) { throw new NotSupportedException(); }
        private bool TryReplayChestCarrySource(int id, Vector2 position) { return true; }
        private BasicTrapController FindTrap(int id, Vector2 position) { throw new NotSupportedException(); }
        private HangingObjectController FindHanging(int id, Vector2 position) { throw new NotSupportedException(); }
        private bool CallHangingFall(HangingObjectController value) { throw new NotSupportedException(); }
        private BreakableColumn FindColumn(int id, Vector2 position) { throw new NotSupportedException(); }
        private bool ReplayColumnState(BreakableColumn column, byte status) { throw new NotSupportedException(); }
        private bool PrepareKickableBreak(MinorBreakable minor, Vector2 position) { throw new NotSupportedException(); }
        private IEnumerator RunChestExchange(Chest chest, bool open) { throw new NotSupportedException(); }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source)
        {
            foreach (Chest chest in StaticReferenceManager.AllChests)
                if (kind == EnvironmentMajor && EnvironmentId(kind, chest.majorBreakable) == id) return chest.majorBreakable;
            return null;
        }
    }
}
