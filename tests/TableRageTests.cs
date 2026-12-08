using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using UnityEngine;
using EtgMultiplayer;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public IntVector2 IntXY() { return new IntVector2(); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.room; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public Color WithAlpha(float alpha) { return new Color(r, g, b, alpha); }
    }
    public class Transform { public Vector3 position = new Vector3(2f, 3f, 0f); public Transform parent; }
    public class Component : Object
    {
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : new() { return new T(); }
    }
    public class GameObject : Component { }
    public class WaitForSeconds { public WaitForSeconds(float seconds) { } }
    public class Coroutine { }
    public static class Time { public static float unscaledTime = 10f; }
    public static class Random
    {
        public static float value = 0.75f;
        public static int Range(int minimum, int maximum) { return minimum; }
    }
    public static class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
        public static float Clamp01(float value) { return Math.Min(1f, Math.Max(0f, value)); }
        public static float Lerp(float start, float end, float fraction) { return start + (end - start) * Clamp01(fraction); }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static); }
    }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public class Harmony
    {
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod finalizer = null) { }
    }
}

public struct IntVector2 { }
public interface IPlayerInteractable { }
public class RoomHandler
{
    private readonly List<IPlayerInteractable> interactables = new List<IPlayerInteractable>();
    public enum ActiveEnemyType { RoomClear }
    public void Add(IPlayerInteractable value) { interactables.Add(value); }
    public void DeregisterInteractable(IPlayerInteractable value) { interactables.Remove(value); }
    public bool IsRegistered(IPlayerInteractable value) { return interactables.Contains(value); }
    public ReadOnlyCollection<IPlayerInteractable> GetRoomInteractables() { return new List<IPlayerInteractable>(interactables).AsReadOnly(); }
    public List<AIActor> GetActiveEnemies(ActiveEnemyType kind) { return new List<AIActor>(); }
}
public class Dungeon { public RoomHandler GetRoomFromPosition(IntVector2 position) { return GameManager.Instance.room; } }
public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public bool InTutorial;
    public Dungeon Dungeon = new Dungeon();
    public RoomHandler room;
    public static void BroadcastRoomTalkDoerFsmEvent(string name) { }
}
public class BraveBehaviour : Component
{
    public GameObject gameObject = new GameObject();
    public tk2dSprite sprite = new tk2dSprite();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public SpeculativeRigidbody specRigidbody;
    private readonly List<IEnumerator> routines = new List<IEnumerator>();
    public Coroutine StartCoroutine(IEnumerator routine)
    {
        if (routine.MoveNext()) routines.Add(routine);
        return new Coroutine();
    }
    public void Advance(float seconds)
    {
        BraveTime.DeltaTime = seconds;
        foreach (IEnumerator routine in new List<IEnumerator>(routines))
            if (!routine.MoveNext()) routines.Remove(routine);
    }
}
public class GameActor : BraveBehaviour { }
public class AIActor : GameActor { public bool IsNormalEnemy; public int AssignedCurrencyToDrop; }
public class HealthHaver { public bool IsDead; public int invulnerability; public void TriggerInvulnerabilityPeriod() { invulnerability++; } }
public class PlayerController : GameActor
{
    public Action<FlippableCover> OnTableFlipped, OnTableFlipCompleted;
    public RoomHandler CurrentRoom;
    public Vector2 CenterPosition = new Vector2(2f, 3f);
    public HealthHaver healthHaver = new HealthHaver();
    public bool angrySynergy;
    public int vfx;
    public Color baseFlatColorOverride;
    public readonly List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public PlayerStats stats = new PlayerStats();
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return angrySynergy; }
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached, bool alreadyMiddleCenter) { vfx++; return new GameObject(); }
    public void DoVibration(Vibration.Time time, Vibration.Strength strength) { }
    public PlayerController() { specRigidbody = new SpeculativeRigidbody { gameActor = this }; }
}
public enum CustomSynergyType { ANGRIER_BULLETS }
public class StatModifier
{
    public enum ModifyMethod { MULTIPLICATIVE }
    public float amount;
    public ModifyMethod modifyType;
    public PlayerStats.StatType statToBoost;
}
public class PlayerStats
{
    public enum StatType { Damage }
    public float Damage = 1f;
    public int recalculations;
    public void RecalculateStats(PlayerController owner)
    {
        recalculations++;
        Damage = 1f;
        foreach (StatModifier modifier in owner.ownerlessStatModifiers) Damage *= modifier.amount;
    }
}
public class PassiveItem : BraveBehaviour
{
    protected PlayerController m_owner;
    protected bool m_pickedUp;
    public PlayerController Owner { get { return m_owner; } }
    public virtual void Pickup(PlayerController player) { m_owner = player; m_pickedUp = true; }
}
public static class BraveTime { public static float DeltaTime; }
public class RadialSlowInterface { public void DoRadialSlow(Vector2 position, RoomHandler room) { } }
public class PixelCollider { public bool Enabled; }
public class SpeculativeRigidbody : Component
{
    public GameActor gameActor;
    public bool CanBePushed;
    public List<PixelCollider> PixelColliders = new List<PixelCollider> { new PixelCollider(), new PixelCollider() };
    public Vector2 UnitDimensions = new Vector2(1f, 1f), Velocity;
    public Vector2 UnitBottomLeft { get { return transform.position; } }
    public void Reinitialize() { }
}
public class tk2dSprite : Component
{
    public bool IsPerpendicular;
    public float HeightOffGround;
    public void UpdateZDepth() { }
}
public class tk2dSpriteAnimationClip { public float BaseClipLength = 1f; }
public class tk2dSpriteAnimator : Component
{
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> AnimationCompleted;
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
    public void Play(string name) { }
    public void PlayAndDestroyObject(string name) { }
    public void Complete()
    {
        Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> callback = AnimationCompleted;
        if (callback != null) callback(this, CurrentClip);
    }
}
public class SurfaceDecorator { public void Destabilize(Vector2 direction) { } }
public class OccupiedCells { public void UpdateCells() { } }
public class FlippableSubElement
{
    public bool isMandatory, requiresDirection, onlyOneOfThese;
    public float spawnChance = 1f, flipDelay;
    public DungeonData.Direction requiredDirection;
}
public class MinorBreakable : Component { public bool IsBroken; }
public class MajorBreakable : Component { public bool IsDestroyed; public void TriggerTemporaryDestructibleVFXClear() { } }
public class Chest : Component { public bool IsOpen, IsBroken; }
public class DraGunRoomPlaceable : Component { }
public class ShrineChestResult
{
    public byte prefab, lootKind, chestType, identifier;
    public ushort flags;
    public float z;
}
public class DungeonData
{
    public enum Direction { NORTH, NORTHEAST, EAST, SOUTHEAST, SOUTH, SOUTHWEST, WEST, NORTHWEST }
    public static DirectionVector GetIntVector2FromDirection(Direction direction) { return new DirectionVector(); }
    public struct DirectionVector { public Vector2 ToVector2() { return Vector2.zero; } }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public void RegisterStatChange(TrackedStats stat, float amount) { }
}
public enum TrackedStats { TABLES_FLIPPED }
public static class WireProtocol
{
    public const byte Revision = TABLE_REVISION;
    public const int CompatibilityRevision = TABLE_COMPATIBILITY;
}
public static class Vibration
{
    public enum Time { Quick }
    public enum Strength { Light, UltraLight }
}

public partial class FlippableCover : BraveBehaviour, IPlayerInteractable
{
    public enum FlipStyle { ANY, ONLY_FLIPS_UP_DOWN, ONLY_FLIPS_LEFT_RIGHT, NO_FLIPS }
    public int id, blanks, directionCalls;
    public FlipStyle flipStyle;
    public string flipAnimation = "flip", shadowFlipAnimation;
    public bool UsesCustomHeightsOffGround, DelayMoveable;
    public float CustomSouthFlippedHeightOffGround = -1.5f, CustomNorthFlippedHeightOffGround = -1.5f,
        CustomWestFlippedHeightOffGround = -1f, CustomEastFlippedHeightOffGround = -1f;
    public bool IsFlipped { get { return m_flipped; } }
    public bool IsGilded { get { return m_isGilded; } }
    public DungeonData.Direction DirectionFlipped { get { return m_flipDirection; } }
    private PlayerController m_flipperPlayer;
    private bool m_flipped, m_isGilded, m_shouldDisplayOutline;
    private DungeonData.Direction m_flipDirection;
    private MajorBreakable m_breakable;
    private OccupiedCells m_occupiedCells = new OccupiedCells();
    private tk2dSprite shadowSprite;
    private tk2dSpriteAnimator m_shadowSpriteAnimator;
    private readonly List<FlippableSubElement> flipSubElements = new List<FlippableSubElement>();
    public FlippableCover() { specRigidbody = new SpeculativeRigidbody(); specRigidbody.transform = transform; }
    public int GetInstanceID() { return id; }
    public void ForceBlank(float radius) { blanks++; }
    public void ForceSetFlipper(PlayerController player) { m_flipperPlayer = player; }
    private DungeonData.Direction GetFlipDirection(SpeculativeRigidbody body) { return DungeonData.Direction.EAST; }
    private void RemoveFromRoomHierarchy() { }
    private void ClearOutlines() { }
    private void MakePerpendicularOnFlipped(tk2dSpriteAnimator animator, tk2dSpriteAnimationClip clip) { }
    private string GetAnimName(string name, DungeonData.Direction direction) { return name; }
    private void BreakBreakablesFlippedUpon(DungeonData.Direction direction) { }
    private IEnumerator DelayedMakePerpendicular(float duration) { yield break; }
    private IEnumerator DelayedBreakBreakables(float duration) { yield break; }
    private IEnumerator ProcessSubElement(FlippableSubElement element, DungeonData.Direction direction) { yield break; }
    private IEnumerator HandleDelayedMoveability() { yield break; }
    private IEnumerator HandleDelayedVibration(PlayerController player) { yield break; }
    NATIVE_FLIPPABLE_MEMBERS
    public void Flip(SpeculativeRigidbody body)
    {
        FlippableCover previous;
        EtgMultiplayerPlugin.TablePlayerFlipPrefix(this, body, out previous);
        try { NativeFlip(body); }
        finally { EtgMultiplayerPlugin.TablePlayerFlipFinalizer(previous); }
    }
    public void Flip(DungeonData.Direction direction)
    {
        if (EtgMultiplayerPlugin.TableFlipPrefix(this, direction))
        {
            directionCalls++;
            NativeFlip(direction);
        }
        EtgMultiplayerPlugin.TableFlipPostfix(this);
    }
}

public partial class TableFlipItem : PassiveItem
{
    public bool TableGivesRage = true, TableFlocking, UsesTimeSlowSynergy;
    public float RageDuration = 5f, RageDamageMultiplier = 2f;
    public Color RageFlatColor = new Color(.5f, 0f, 0f, .75f);
    public GameObject RageOverheadVFX = new GameObject();
    public CustomSynergyType TimeSlowRequiredSynergy;
    public RadialSlowInterface RadialSlow = new RadialSlowInterface();
    private float m_rageElapsed;
    private GameObject rageInstanceVFX;
    public float RageElapsed { get { return m_rageElapsed; } }
    public int blank, stun, volley, temporal, heat, money, projectile;
    public Action<FlippableCover> duringBlank;
    private void HandleBlankEffect(FlippableCover obj) { blank++; if (duringBlank != null) duringBlank(obj); }
    private void HandleStunEffect() { stun++; }
    private void HandleVolleyEffect() { volley++; }
    private void HandleTemporalEffects() { temporal++; }
    private void HandleHeatEffects(FlippableCover obj) { heat++; }
    private void HandleMoneyEffect(FlippableCover obj) { money++; }
    private void HandleProjectileEffect(FlippableCover obj) { projectile++; }
    private void HandleTableVolley(FlippableCover obj) { }
    private IEnumerator HandleDelayedEffect(float delay, Action<FlippableCover> effect, FlippableCover table)
    { yield return new WaitForSeconds(delay); effect(table); }
    private void DoEffect(FlippableCover obj)
    {
        EtgMultiplayerPlugin.TableRageScopeState previous;
        bool allowed = EtgMultiplayerPlugin.TableDoEffectPrefix(this, obj, out previous);
        try { if (allowed) NativeDoEffect(obj); }
        finally { EtgMultiplayerPlugin.TableRageSourceFinalizer(previous); }
    }
    private void HandleRageEffect()
    {
        if (EtgMultiplayerPlugin.TableRageEffectPrefix(this)) NativeHandleRageEffect();
    }
    private void DoEffectCompleted(FlippableCover table) { NativeDoEffectCompleted(table); }
    private void HandleTableFlocking(FlippableCover table)
    {
        EtgMultiplayerPlugin.TableFlipOrigin? previous;
        bool allowed = EtgMultiplayerPlugin.TableFlockingPrefix(table, out previous);
        try { if (allowed) NativeHandleTableFlocking(table); }
        finally { EtgMultiplayerPlugin.TableFlockingFinalizer(previous); }
    }
    NATIVE_TABLE_ITEM_MEMBERS
    public void EffectForNestedScope(FlippableCover table) { DoEffect(table); }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; public bool IsValid { get { return id > 0; } } }
    public partial class EtgMultiplayerPlugin
    {
        NATIVE_ENVIRONMENT_MEMBERS
        private const uint Magic = TABLE_MAGIC;
        private const byte ProtocolRevision = TABLE_REVISION, MsgTableFlip = 0x7C, MsgEnvironmentState = 0x7D;
        private const int TableFlipPacketSize = 32, EnvironmentPacketSize = 40, EnvironmentFlipDirectionOffset = 26;
        private const int BossRewardChestPacketSize = 50;
        private const int MaxPeers = TABLE_MAX_PEERS;
        private const byte EnvironmentTableSpawn = 4, EnvironmentFlipRequest = 5,
            EnvironmentSourceHostRequest = 4, EnvironmentSourceState = 0,
            EnvironmentSourceHostPush = 3,
            EnvironmentAckApplied = 1, EnvironmentAckUnknown = 3;
        private const byte EnvironmentChestCarried = 7, EnvironmentTruthChestUnsealed = 8,
            EnvironmentChestFuseLit = 9, EnvironmentChestFuseKilled = 10, EnvironmentSellPit = 16;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, sessionStarted = true, replayingTableFlip;
        private bool TransportReady = true, HasManualPeer = true;
        private byte mySlot;
        private uint environmentRequestCounter, localOriginBinding;
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private FlippableCover playerTableFlipSource;
        private long environmentFlipRejects, environmentFlipsApplied, tablePushReports;
        private int environmentFlipRequests;
        private readonly Dictionary<int, int> environmentTableIdByInstance = new Dictionary<int, int>();
        private const byte ClientTableFlockingTrapAction = 0xB7;
        private void SendCustomEnvironmentTrapRequest(int id, UnityEngine.Vector2 position, byte direction) { }
        private readonly Dictionary<int, FlippableCover> tables = new Dictionary<int, FlippableCover>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, uint> tableRevisions = new Dictionary<int, uint>();
        private readonly Dictionary<int, byte> tableDirections = new Dictionary<int, byte>();
        private readonly Dictionary<int, Vector2> tableFlipPositions = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, byte> tablePushAuthors = new Dictionary<int, byte>();
        private readonly Dictionary<int, uint> tablePendingPushRevisions = new Dictionary<int, uint>();
        private readonly Dictionary<int, float> tableFlipSentAt = new Dictionary<int, float>();
        private readonly Dictionary<int, byte[]> pendingTableFlips = new Dictionary<int, byte[]>();
        private readonly List<byte[]> wire = new List<byte[]>();
        private sealed class Peer
        {
            public int assignedSlot = 1;
            public uint originBinding = 101;
            public bool hasPos = true;
            public Vector3 netPos = new Vector3(2f, 3f, 0f);
            public PeerHandle handle = new PeerHandle { id = 1 };
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static int ComputeEnvironmentId(byte kind, FlippableCover table) { return table.id; }
        private uint LocalOriginBinding() { return localOriginBinding; }
        private void DispatchEnvironmentRequest(byte[] packet, int id, uint txn) { wire.Add((byte[])packet.Clone()); }
        private void SendEnvironmentAck(PeerHandle peer, byte status, uint transaction, int id, float value) { }
        private static bool IsCompletePacket(byte[] data)
        {
            if (data == null || data.Length < 8 || BitConverter.ToUInt32(data, 0) != Magic) return false;
            switch (data[4])
            {
                case MsgTableFlip: return TABLE_FLIP_VALIDATION;
                default: return false;
            }
        }
        private FlippableCover FindTable(int id, Vector2 position, byte source)
        { FlippableCover table; return tables.TryGetValue(id, out table) ? table : null; }
        private void BroadcastWorldPacket(byte[] packet) { wire.Add((byte[])packet.Clone()); }
        private void SendWorldPacket(byte[] packet, PeerHandle destination) { wire.Add((byte[])packet.Clone()); }
        private byte ReplyEnvironmentTerminalState(int id, uint transaction, PeerHandle source)
        { SendEnvironmentAck(source, EnvironmentAckUnknown, transaction, id, 0f); return EnvironmentAckUnknown; }
        private void MarkRemoteTableFlip() { }
        private void ReindexTableAfterMove(FlippableCover table) { }
        private static void OnTeleportedObstacleReinitialized(SpeculativeRigidbody body) { }
        private bool HasCapturedKickableBreak(int id) { throw new NotSupportedException("Expected a table, not a barrel"); }
        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet) { throw new NotSupportedException("Expected a table, not a sell pit"); }
        private void EnvironmentLogThrottled(string key, string text) { }
        private void LogBoth(string text) { }

        private sealed class World
        {
            public EtgMultiplayerPlugin plugin;
            public PlayerController owner;
            public RoomHandler room;
            public TableFlipItem item;
            public void Activate()
            {
                Instance = plugin;
                GameManager.Instance.PrimaryPlayer = owner;
                GameManager.Instance.room = room;
            }
            public FlippableCover Add(int id)
            {
                FlippableCover table = new FlippableCover { id = id };
                plugin.tables.Add(id, table);
                room.Add(table);
                return table;
            }
        }
        private static World New(bool client, byte slot, uint binding)
        {
            World world = new World { room = new RoomHandler(), owner = new PlayerController() };
            world.owner.CurrentRoom = world.room;
            world.plugin = new EtgMultiplayerPlugin { IsClient = client, mySlot = slot, localOriginBinding = binding };
            world.Activate();
            world.item = new TableFlipItem();
            world.item.Pickup(world.owner);
            return world;
        }
        private static byte[] LastState(World world)
        {
            for (int index = world.plugin.wire.Count - 1; index >= 0; index--)
                if (world.plugin.wire[index][4] == MsgTableFlip) return world.plugin.wire[index];
            throw new InvalidOperationException("No production table publication");
        }
        private static void Replay(World world, byte[] packet)
        {
            world.Activate();
            bool valid = IsCompletePacket(packet);
            Check(valid, "replay-enters-production-packet-validator");
            if (valid) world.plugin.HandleTableFlip(packet);
        }
        private static Peer Admit(World host, byte[] request, byte slot, uint binding)
        {
            host.Activate();
            Peer peer = new Peer { assignedSlot = slot, originBinding = binding };
            host.plugin.remotePlayers[slot] = peer;
            host.plugin.ApplyEnvironmentFlipRequest(request, BitConverter.ToInt32(request, 8), slot,
                BitConverter.ToUInt32(request, 12), peer.handle);
            return peer;
        }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static void PacketValidation()
        {
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 390, "compat390-wire255");
            byte[] packet = new byte[32];
            BitConverter.GetBytes(Magic).CopyTo(packet, 0);
            packet[4] = MsgTableFlip;
            packet[7] = ProtocolRevision;
            packet[27] = 255;
            Check(IsCompletePacket(packet), "state-author255-binding0");
            for (byte slot = 0; slot <= 3; slot++)
            {
                packet[27] = slot;
                BitConverter.GetBytes(101u).CopyTo(packet, 28);
                Check(IsCompletePacket(packet), "state-slot-nonzero-binding-" + slot);
                Array.Clear(packet, 28, 4);
                Check(!IsCompletePacket(packet), "state-slot-zero-binding-" + slot);
            }
            foreach (byte slot in new byte[] { 4, 254, 255 })
            {
                packet[27] = slot;
                BitConverter.GetBytes(101u).CopyTo(packet, 28);
                Check(!IsCompletePacket(packet), "state-invalid-origin-" + slot);
            }
            packet[6] = 1;
            packet[27] = 4;
            Array.Clear(packet, 28, 4);
            Check(IsCompletePacket(packet), "push-kind1-no-first-origin-required");
            packet[6] = 2;
            Check(!IsCompletePacket(packet), "kind2-rejected");
            packet[6] = 1;
            packet[7] = 254;
            Check(!IsCompletePacket(packet), "wrong-wire-rejected");
            packet[7] = ProtocolRevision;
            Array.Resize(ref packet, 31);
            Check(!IsCompletePacket(packet), "short-packet-rejected");
        }
        private static void OwnAndOther()
        {
            World host = New(false, 0, 51);
            FlippableCover table = host.Add(10);
            table.Interact(host.owner);
            byte[] state = LastState(host);
            Check(host.item.RageElapsed == 5f && host.owner.stats.Damage == 2f && host.owner.vfx == 1
                && host.owner.baseFlatColorOverride.a == .75f, "native-host-interact-rage-stat-color-vfx");
            Check(state[27] == 0 && BitConverter.ToUInt32(state, 28) == 51 && host.plugin.tableRageSource == null,
                "native-body-sets-flipper-before-direction-capture");
            World other = New(true, 1, 101);
            other.Add(10);
            Replay(other, state);
            Check(other.item.RageElapsed == 0 && other.owner.stats.Damage == 1 && other.item.blank == 0
                && other.item.stun == 0 && other.item.volley == 0 && other.item.temporal == 0 && other.item.heat == 0,
                "other-client399-no-buff-other-doeffect-calls-preserved");
            World client = New(true, 1, 101);
            FlippableCover local = client.Add(11);
            local.Interact(client.owner);
            byte[] request = client.plugin.wire[0];
            Check(request[27] == 1 && request[28] == 1 && !local.IsFlipped && client.item.RageElapsed == 0,
                "native-client-body-microblank-and-player-origin-separate");
            host = New(false, 0, 51);
            host.Add(11);
            Admit(host, request, 1, 101);
            Check(host.item.RageElapsed == 0 && host.owner.stats.Damage == 1 && host.item.blank == 0,
                "nonflipping-host399-not-buffed-by-client-request");
            bool originInCallback = false;
            client.owner.OnTableFlipped += delegate(FlippableCover flipped) {
                TableFlipOrigin origin;
                originInCallback = client.plugin.tableFlipOrigins.TryGetValue(flipped.id, out origin)
                    && origin.slot == 1 && origin.binding == 101;
            };
            Replay(client, LastState(host));
            Check(client.item.RageElapsed == 5 && client.owner.stats.Damage == 2 && client.owner.vfx == 1,
                "true-client-owner-executes-native-rage");
            Check(originInCallback, "production-origin-is-visible-in-native-flip-callback");
            World unattributed = New(false, 0, 51);
            FlippableCover noPlayer = unattributed.Add(12);
            noPlayer.Flip(DungeonData.Direction.EAST);
            byte[] noOrigin = LastState(unattributed);
            Check(noOrigin[27] == 255 && BitConverter.ToUInt32(noOrigin, 28) == 0, "no-native-flipper-publishes-no-author");
            World stale = New(true, 1, 101);
            FlippableCover foreign = stale.Add(13);
            foreign.ForceSetFlipper(new PlayerController());
            foreign.Flip(DungeonData.Direction.EAST);
            Check(stale.plugin.wire[0][27] == 0 && stale.plugin.wire[0][28] == 0, "foreign-native-player-not-local-origin");
            World direct = New(true, 1, 101);
            FlippableCover directTable = direct.Add(14);
            directTable.ForceSetFlipper(direct.owner);
            directTable.Flip(DungeonData.Direction.EAST);
            Check(direct.plugin.wire[0][27] == 0 && direct.plugin.wire[0][28] == 1,
                "direct-real-player-origin-without-body-microblank");
        }
        private static void LossPushAndReuse()
        {
            World client = New(true, 1, 101);
            FlippableCover local = client.Add(20);
            local.Interact(client.owner);
            World host = New(false, 0, 51);
            host.Add(20);
            Admit(host, client.plugin.wire[0], 1, 101);
            byte[] initial = LastState(host);
            World pusher = New(true, 2, 202);
            pusher.Add(20);
            Replay(pusher, initial);
            pusher.plugin.SendTablePushReport(20, initial[24], BitConverter.ToUInt32(initial, 12), new Vector2(2.5f, 3f));
            Peer pushPeer = new Peer { assignedSlot = 2, originBinding = 202, netPos = new Vector3(2.5f, 3f, 0f) };
            host.Activate();
            host.plugin.remotePlayers[2] = pushPeer;
            byte[] push = pusher.plugin.wire[pusher.plugin.wire.Count - 1];
            Check(IsCompletePacket(push), "actual-push-report-enters-without-origin");
            host.plugin.HandleClientTablePush(push, pushPeer);
            byte[] moved = LastState(host);
            Check(moved[26] == 2 && moved[27] == 1 && BitConverter.ToUInt32(moved, 28) == 101,
                "dropped-first-flip-other-push-keeps-first-source");
            Replay(client, moved);
            client.owner.Advance(1f);
            Replay(client, moved);
            Check(client.item.RageElapsed == 4 && client.owner.vfx == 1 && client.owner.ownerlessStatModifiers.Count == 1,
                "duplicate-state-does-not-refresh-native-rage");
            host.Activate();
            Time.unscaledTime += 1f;
            int beforeResend = host.plugin.wire.Count;
            host.plugin.TickEnvironmentConvergence();
            byte[] repeated = LastState(host);
            Check(host.plugin.wire.Count == beforeResend + 1 && BitConverter.ToUInt32(repeated, 12) == BitConverter.ToUInt32(moved, 12)
                && repeated[26] == 2 && repeated[27] == 1 && BitConverter.ToUInt32(repeated, 28) == 101,
                "actual-periodic-publisher-retains-origin");
            Replay(client, repeated);
            Check(client.item.RageElapsed == 4, "periodic-state-does-not-refresh-rage");
            World reused = New(true, 1, 303);
            reused.Add(20);
            Replay(reused, repeated);
            Check(reused.item.RageElapsed == 0 && reused.owner.stats.Damage == 1, "reused-slot-new-binding-no-old-rage");
            client.Activate();
            for (int second = 0; second < 4; second++) client.owner.Advance(1f);
            Check(client.item.RageElapsed == 0 && client.owner.stats.Damage == 1 && client.owner.ownerlessStatModifiers.Count == 0,
                "native-five-second-cooldown-removes-multiplier");
        }
        private static void FlockingAndNestedScopes()
        {
            World client = New(true, 1, 101);
            client.Add(30).Interact(client.owner);
            World host = New(false, 0, 51);
            FlippableCover parent = host.Add(30);
            FlippableCover child = host.Add(31);
            TableFlipItem flock = new TableFlipItem { TableGivesRage = false, TableFlocking = true };
            flock.Pickup(host.owner);
            Admit(host, client.plugin.wire[0], 1, 101);
            parent.spriteAnimator.Complete();
            Check(child.IsFlipped && host.plugin.tableFlipOrigins[31].slot == 1
                && host.plugin.tableFlipOrigins[31].binding == 101 && !host.plugin.tableChainOrigin.HasValue,
                "native-animated-parent-flocking-child-inherits-remote-origin");
            child.spriteAnimator.Complete();
            Check(!host.plugin.tableChainOrigin.HasValue && host.item.RageElapsed == 0 && flock.money == 2 && flock.projectile == 2,
                "native-child-completion-restores-chain-other-completion-effects");
            client.Add(31);
            Replay(client, LastState(host));
            Check(client.item.RageElapsed == 5 && client.owner.stats.Damage == 2, "native-flocking-child-buffs-true-client-owner");
            host.Activate();
            FlippableCover outer = host.Add(32);
            FlippableCover inner = host.Add(33);
            host.plugin.tableFlipOrigins[32] = new TableFlipOrigin { slot = 0, binding = 51 };
            host.plugin.tableFlipOrigins[33] = new TableFlipOrigin { slot = 1, binding = 101 };
            host.item.duringBlank = delegate(FlippableCover table) {
                if (table == outer) host.item.EffectForNestedScope(inner);
            };
            host.item.EffectForNestedScope(outer);
            Check(host.item.RageElapsed == 5 && host.plugin.tableRageSource == null,
                "native-nested-doeffect-restores-outer-rage-source");
            host.item.duringBlank = delegate(FlippableCover table) { throw new InvalidOperationException("fixture boundary exception"); };
            bool caught = false;
            try { host.item.EffectForNestedScope(outer); }
            catch (InvalidOperationException) { caught = true; }
            Check(caught && host.plugin.tableRageSource == null, "exception-finalizer-restores-rage-source");
            World synchronous = New(false, 0, 51);
            FlippableCover immediate = synchronous.Add(34);
            FlippableCover animatedChild = synchronous.Add(35);
            immediate.flipAnimation = null;
            TableFlipItem synchronousFlock = new TableFlipItem { TableGivesRage = false, TableFlocking = true };
            synchronousFlock.Pickup(synchronous.owner);
            bool sawUnflipped = false;
            synchronous.owner.OnTableFlipCompleted += delegate(FlippableCover table) { if (table == immediate) sawUnflipped = !table.IsFlipped; };
            bool nativeNullAnimator = false;
            try { immediate.Interact(synchronous.owner); }
            catch (NullReferenceException) { nativeNullAnimator = true; }
            Check(sawUnflipped && animatedChild.IsFlipped && synchronous.plugin.tableFlipOrigins[35].binding == 51
                && synchronous.plugin.tableRageSource == null && !synchronous.plugin.tableChainOrigin.HasValue,
                "native-no-animation-completion-before-flipped-restores-nested-context");
            Check(nativeNullAnimator && !immediate.IsFlipped,
                "native-null-completion-animator-exception-preserved-not-normalized");
        }
        private static void SynergyAndClear()
        {
            World world = New(false, 0, 51);
            world.owner.angrySynergy = true;
            world.Add(40).Interact(world.owner);
            Check(world.item.RageElapsed == 15 && world.owner.stats.Damage == 2, "native-angrier-bullets-triples-duration");
            world.owner.Advance(1f);
            world.Add(41).Interact(world.owner);
            Check(world.item.RageElapsed == 15 && world.owner.ownerlessStatModifiers.Count == 1,
                "new-legitimate-flip-refreshes-without-duplicate-modifier");
            world.plugin.tableChainOrigin = new TableFlipOrigin { slot = 0, binding = 51 };
            world.plugin.tableRageSource = world.plugin.tables[40];
            world.plugin.FixtureClearTables();
            Check(world.plugin.tableFlipOrigins.Count == 0 && world.plugin.tableRevisions.Count == 0
                && world.plugin.tableFlipPositions.Count == 0 && world.plugin.pendingTableFlips.Count == 0
                && !world.plugin.tableChainOrigin.HasValue && world.plugin.tableRageSource == null,
                "production-clear-table-statements-drop-origins-and-context");
        }
        private static void FullQueueAndLateFoldingTable()
        {
            World host = New(false, 0, 51);
            FlippableCover folding = host.Add(60);
            const int foldingSource = 321;
            host.plugin.PublishFoldingTable(folding, foldingSource);
            byte[] initialBirth = host.plugin.wire[0];
            folding.Interact(host.owner);
            byte[] initialFlip = LastState(host);

            World full = New(true, 1, 101);
            for (int index = 0; index < EnvironmentIndexCapacity; index++)
                full.plugin.pendingTableFlips.Add(1000 + index, initialFlip);
            Replay(full, initialFlip);
            Check(!full.plugin.tableRevisions.ContainsKey(60) && !full.plugin.tableFlipOrigins.ContainsKey(60)
                && full.plugin.pendingTableFlips.Count == EnvironmentIndexCapacity, "full-table-queue-does-not-stamp-revision");
            full.plugin.pendingTableFlips.Clear();
            Replay(full, initialFlip);
            Check(full.plugin.pendingTableFlips.ContainsKey(60), "same-revision-retransmit-after-capacity-recovers");
            FlippableCover bound = full.Add(60);
            full.plugin.DrainPendingTableFlips(1);
            Check(bound.IsFlipped && bound.directionCalls == 1 && !full.plugin.pendingTableFlips.ContainsKey(60),
                "real-drain-applies-pending-flip-when-binding-appears");

            World late = New(true, 1, 101);
            Replay(late, initialFlip);
            for (int retry = 1; retry < EnvironmentTableFlipMaxAttempts; retry++)
            {
                Time.unscaledTime += 0.75f;
                late.plugin.DrainPendingTableFlips(1);
            }
            Check(late.plugin.tableFlipsGaveUp == 1 && !late.plugin.pendingTableFlips.ContainsKey(60),
                "missing-table-attempts-are-bounded");
            Replay(late, initialFlip);
            Check(!late.plugin.pendingTableFlips.ContainsKey(60), "same-revision-does-not-bypass-table-cooldown");
            Time.unscaledTime += EnvironmentTerminalReplayRetrySeconds + 0.1f;
            host.Activate();
            int before = host.plugin.wire.Count;
            host.plugin.TickEnvironmentConvergence();
            int birthIndex = host.plugin.wire.FindIndex(before, packet => packet[4] == MsgEnvironmentState);
            byte[] birth = birthIndex >= 0 ? host.plugin.wire[birthIndex] : null;
            Check(birth != null && birth[24] == EnvironmentSpawned && birth[25] == EnvironmentTableSpawn
                && BitConverter.ToInt32(birth, 8) == 60 && BitConverter.ToInt32(birth, 32) == foldingSource
                && BitConverter.ToSingle(birth, 16) == folding.transform.position.x
                && BitConverter.ToSingle(birth, 20) == folding.transform.position.y
                && BitConverter.ToUInt32(birth, 12) == BitConverter.ToUInt32(initialBirth, 12),
                "late-join-folding-birth-keeps-authoritative-id-source-position-and-revision");
            if (birth == null) return;
            late.Activate();
            FlippableCover lateTable = late.Add(BitConverter.ToInt32(birth, 8));
            Replay(late, LastState(host));
            Check(lateTable.IsFlipped && lateTable.directionCalls == 1 && late.item.RageElapsed == 0
                && !late.plugin.pendingTableFlipRetryAt.ContainsKey(60), "late-folding-table-applies-authoritative-flip-once-after-cooldown");
        }
        public static int Main()
        {
            PacketValidation();
            OwnAndOther();
            LossPushAndReuse();
            FlockingAndNestedScopes();
            SynergyAndClear();
            FullQueueAndLateFoldingTable();
            Console.WriteLine("TABLE_RAGE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
