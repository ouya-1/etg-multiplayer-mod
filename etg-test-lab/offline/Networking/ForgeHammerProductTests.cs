using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 one { get { return new Vector2(1, 1); } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public Vector2 Quantize(float step) { return new Vector2((float)Math.Round(x / step) * step, (float)Math.Round(y / step) * step); }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Repeat(float value, float length) { return value - (float)Math.Floor(value / length) * length; }
    }
    public static class Random { public static int Pick; public static int Range(int min, int max) { return Pick % max; } }
    public static class Time { public static float unscaledTime; }
    public class Transform { public Vector3 position; }
    public class GameObject
    {
        public bool activeSelf = true;
        public Projectile projectile;
        public ForgeHammerController hammer;
        public void SetActive(bool value) { activeSelf = value; }
        public T GetComponent<T>() where T : class { return projectile as T ?? hammer as T; }
    }
    public class Renderer { public bool enabled; }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
    public class HarmonyMethod
    {
        public readonly MethodInfo Method;
        public HarmonyMethod(MethodInfo method) { Method = method; }
    }
    public class HarmonyPatch
    {
        public MethodInfo Target;
        public HarmonyMethod Prefix, Postfix;
    }
    public class Harmony
    {
        public readonly List<HarmonyPatch> Patches = new List<HarmonyPatch>();
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            Patches.Add(new HarmonyPatch { Target = method, Prefix = prefix, Postfix = postfix });
        }
    }
}

namespace Dungeonator
{
    public class RoomArea
    {
        public IntVector2 basePosition;
        public Vector2 UnitBottomLeft, UnitTopRight;
    }
    public class RoomHandler
    {
        public delegate void OnEnteredEventHandler(PlayerController player);
        public RoomArea area = new RoomArea();
        public event OnEnteredEventHandler Entered;
        public event Action OnEnemiesCleared;
        public void RaiseEntered(PlayerController player) { if (Entered != null) Entered(player); }
        public void RaiseEnemiesCleared() { if (OnEnemiesCleared != null) OnEnemiesCleared(); }
    }
    public class Dungeon
    {
        public TileIndices tileIndices = new TileIndices();
        public DungeonData data = new DungeonData();
    }
    public class DungeonData
    {
        public CellData this[IntVector2 cell]
        {
            get { return new CellData { type = cell.x <= 10 || cell.x >= 30 ? CellType.WALL : CellType.FLOOR }; }
        }
    }
}

public enum VectorConversions { Floor }
public enum CellType { FLOOR, WALL }
public enum CoreDamageTypes { None, Fire }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Left { get { return new IntVector2(-1, 0); } }
    public static IntVector2 Right { get { return new IntVector2(1, 0); } }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) { return new IntVector2(first.x + second.x, first.y + second.y); }
    public static IntVector2 operator *(IntVector2 value, int count) { return new IntVector2(value.x * count, value.y * count); }
}
public class CellData { public CellType type; }
public static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON, FORGEGEON } }
public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId = GlobalDungeonData.ValidTilesets.FORGEGEON; }
public static class BraveMathCollege
{
    public static Vector2 ClampToBounds(Vector2 value, Vector2 min, Vector2 max)
    { return new Vector2(Math.Max(min.x, Math.Min(max.x, value.x)), Math.Max(min.y, Math.Min(max.y, value.y))); }
}
public static class BraveTime { public static float DeltaTime; }
public static class StringTableManager { public static string GetEnemiesString(string key) { return key; } }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class PlayerController
{
    public Vector2 CenterPosition;
    public RoomHandler CurrentRoom;
    public bool DodgeRollIsBlink, IsDodgeRolling;
}
public class HealthHaver
{
    public int Calls;
    public float Damage;
    public void ApplyDamage(float damage, Vector2 direction, string source) { Calls++; Damage += damage; }
}
public class KnockbackDoer
{
    public int Calls;
    public float Force;
    public void ApplyKnockback(Vector2 direction, float force) { Calls++; Force = force; }
}
public class PixelCollider { public int ManualOffsetX; }
public class SpeculativeRigidbody
{
    public bool enabled, CollideWithOthers = true;
    public object gameActor;
    public Vector2 UnitCenter;
    public HealthHaver healthHaver = new HealthHaver();
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    public List<PixelCollider> PixelColliders = new List<PixelCollider> { new PixelCollider(), new PixelCollider() };
    public int Reinitializations;
    public void ForceRegenerate() { }
    public void Reinitialize() { Reinitializations++; }
}
public class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();
    public event Action OnPostRigidbodyMovement;
    public List<SpeculativeRigidbody> Overlaps = new List<SpeculativeRigidbody>();
    public int GhostRegistrations;
    public List<SpeculativeRigidbody> GetOverlappingRigidbodies(SpeculativeRigidbody body) { return Overlaps; }
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { GhostRegistrations++; }
    public void RaisePostRigidbodyMovement() { if (OnPostRigidbodyMovement != null) OnPostRigidbodyMovement(); }
}
public static class StaticReferenceManager { public static List<ForgeHammerController> AllForgeHammers = new List<ForgeHammerController>(); }
public class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[32]; }
public class tk2dBaseSprite
{
    public int spriteId;
    public float HeightOffGround;
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public void SetSprite(int id) { spriteId = id; }
    public void UpdateZDepth() { }
}
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip
{
    public float fps = 12;
    public tk2dSpriteAnimationFrame[] frames;
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator
{
    public bool enabled = true, Playing;
    public float clipTime;
    public int CurrentFrame { get { return (int)clipTime; } }
    public tk2dSpriteAnimationClip CurrentClip;
    public tk2dSpriteAnimation Library = new tk2dSpriteAnimation();
    public tk2dBaseSprite Sprite = new tk2dBaseSprite();
    public tk2dBaseSprite sprite { get { return Sprite; } }
    public Renderer renderer = new Renderer();
    public GameObject gameObject = new GameObject();
    public int Events;
    public string LastName;
    public tk2dSpriteAnimator()
    {
        tk2dSpriteAnimationClip clip = new tk2dSpriteAnimationClip { frames = new tk2dSpriteAnimationFrame[8] };
        for (int index = 0; index < clip.frames.Length; index++) clip.frames[index] = new tk2dSpriteAnimationFrame { spriteCollection = Sprite.Collection };
        Library.clips = new[] { clip };
        CurrentClip = clip;
    }
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps, bool skipEvents)
    { CurrentClip = clip; clipTime = start * fps; Playing = true; if (!skipEvents) Events++; }
    public void Stop() { Playing = false; }
    public void StopAndResetFrame() { Playing = false; clipTime = 0; }
    public void ForceClearCurrentClip() { CurrentClip = null; }
    public void PlayAndDisableRenderer(string name) { LastName = name; Playing = true; }
}
public class ForgeHammerController
{
    public enum HammerState { InitialDelay, PreSwing, Swing, Grounded, UpSwing, Gone }
    public HammerState m_state = HammerState.Gone;
    public RoomHandler m_room;
    public bool m_isActive, m_attackIsLeft;
    public float m_timer, m_additionalTrackTimer;
    public Vector2 m_targetOffset;
    public string m_inAnim, m_outAnim;
    public bool TracksPlayer = true, ForceLeft, ForceRight;
    public float LocalTimeScale = 1, FlashDurationBeforeAttack = 0.5f, KnockbackForcePlayers = 50;
    public string Hammer_Anim_In_Left = "left", Hammer_Anim_In_Right = "right", Hammer_Anim_Out_Left = "out-left", Hammer_Anim_Out_Right = "out-right";
    public Transform transform = new Transform();
    public IntVector2 PlacedPosition;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public tk2dSpriteAnimator TargetAnimator = new tk2dSpriteAnimator(), ShadowAnimator = new tk2dSpriteAnimator(), HitEffectAnimator = new tk2dSpriteAnimator();
    public tk2dBaseSprite sprite { get { return spriteAnimator.Sprite; } }
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public AIBulletBank bulletBank;
    public int WorldImpacts, NativeUpdates, ForceStops, PostMovementCalls, EnteredCalls, ActivateCalls, DeactivateCalls;
    public int Phase { get { return (int)m_state; } }
    public bool Active { get { return m_isActive; } }
    public ForgeHammerController(RoomHandler room) { m_room = room; bulletBank = new AIBulletBank { Hammer = this }; }
    public void ConfigureOnPlacement(RoomHandler room) { m_room = room; }
    public void Start()
    {
        PhysicsEngine.Instance.OnPostRigidbodyMovement += OnPostRigidbodyMovement;
        m_room.Entered += OnEntered;
        m_room.OnEnemiesCleared += Deactivate;
    }
    public int OnDestroyCalls;
    public void OnDestroy() { OnDestroyCalls++; }
    public void Update() { }
    public void BeginState(HammerStateUnused state) { }
    public enum HammerStateUnused { None }
    public void UpdateState(HammerState state) { NativeUpdates++; }
    public void OnPostRigidbodyMovement() { PostMovementCalls++; }
    private void OnEntered(PlayerController player) { EnteredCalls++; Activate(); }
    public void Activate() { m_isActive = true; ActivateCalls++; }
    public void Deactivate() { m_isActive = false; DeactivateCalls++; }
    public void ForceStop() { ForceStops++; m_state = HammerState.Gone; specRigidbody.enabled = false; }
    private void HandleAnimationEvent() { WorldImpacts++; }
}
public class Projectile { public GameObject gameObject; public bool Physics = true; public object Owner; }
public class AIBulletBank
{
    public class Entry { public string Name; public GameObject BulletObject; }
    public List<Entry> Bullets = new List<Entry>();
    public ForgeHammerController Hammer;
    public T GetComponent<T>() where T : class { return Hammer as T; }
    public Entry GetBullet(string name) { return Bullets.Find(delegate(Entry entry) { return entry.Name == name; }); }
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public struct ProjectileResourceKey { }
    public partial class EtgMultiplayerPlugin
    {
        private const int TrapOwnerFamily = 65535;
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, hosting = true;
        private byte mySlot;
        private sealed class Peer { internal Vector2 netPos; internal RoomHandler Room; }
        private sealed class PlayerVitals { internal Vector2 hitboxOffset; }
        internal sealed class NetworkProjectile
        {
            internal uint id;
            internal int owner;
            internal byte kind, module, variant;
            internal ushort template;
            internal byte flags = 2;
            internal Vector3 position = new Vector3(20, 20, -1);
            internal Vector2 velocity = new Vector2(8, 0), scale = new Vector2(1, 1);
            internal float damage = 0.5f, angle, stoppingTrailLifetime;
            internal CoreDamageTypes damageTypes;
            internal ushort spriteId;
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly HashSet<int> downedSlots = new HashSet<int>();
        private sealed class ProjectileState
        {
            internal readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        }
        private readonly ProjectileState projectilesState = new ProjectileState();
        private readonly List<byte[]> Sent = new List<byte[]>();
        private readonly List<NetworkProjectile> Shots = new List<NetworkProjectile>();
        private bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null && player.CurrentRoom != null; }
        private bool IsCoopDown(int slot) { return downedSlots.Contains(slot); }
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Room; }
        private bool IsPointNearDownedTeammate(Vector2 point) { return false; }
        private bool TryCoopPosition(int slot, out Vector2 position)
        {
            Peer peer;
            position = new Vector2();
            if (!remotePlayers.TryGetValue(slot, out peer)) return false;
            position = peer.netPos;
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals)) position += vitals.hitboxOffset;
            return true;
        }
        private uint SourceMillisNow() { return 12345; }
        private void BroadcastWorldPacket(byte[] packet) { Sent.Add(packet); }
        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template, byte module, byte variant)
        {
            uint id = (uint)Shots.Count + 1;
            Shots.Add(new NetworkProjectile { id = id, owner = owner, kind = kind, template = template, module = module, variant = variant });
            projectilesState.hostProjectileIds[projectile] = id;
        }
        private static int Checks, Failures;
        private static void Check(bool value, string label)
        {
            Checks++;
            if (!value) { Failures++; Console.WriteLine("FAIL " + label); }
        }
        private static RoomHandler Room(int origin)
        {
            return new RoomHandler { area = new RoomArea { basePosition = new IntVector2(origin, 10),
                UnitBottomLeft = new Vector2(10, 10), UnitTopRight = new Vector2(30, 30) } };
        }
        private static ForgeHammerFrame Frame(ForgeHammerBinding binding, ForgeHammerPhase phase, uint sequence, uint impact)
        {
            ForgeHammerFrame frame = new ForgeHammerFrame { HammerId = 1, RoomX = binding.Room.area.basePosition.x,
                RoomY = binding.Room.area.basePosition.y, PlacedX = binding.PlacedPosition.x, PlacedY = binding.PlacedPosition.y,
                Phase = phase, Sequence = sequence, SourceMillis = 4000 + sequence, Impact = impact,
                TargetSlot = 2, PositionX = 18.0625f, PositionY = 17.25f, PositionZ = -1, TargetX = 20, TargetY = 20,
                Flags = (byte)(ForgeHammerWire.Active | ForgeHammerWire.Left
                    | (phase == ForgeHammerPhase.Grounded ? ForgeHammerWire.BodyEnabled : 0)) };
            for (int index = 0; index < 4; index++)
                frame.Animations[index] = new ForgeHammerAnimation { Clip = 0, Frame = (ushort)(index + 1),
                    Sprite = (ushort)(index + 2), Height = index - 2.5f,
                    Flags = (byte)(ForgeHammerWire.ObjectActive | (index != 2 ? ForgeHammerWire.Visible : 0)) };
            return frame;
        }
        private static void WireTests(ForgeHammerBinding binding)
        {
            for (int phase = 0; phase < 6; phase++)
            {
                ForgeHammerFrame input = Frame(binding, (ForgeHammerPhase)phase, (uint)phase + 1, 3);
                input.Projectiles = new uint[] { 11, 12, 13 };
                ForgeHammerFrame output;
                byte[] packet = ForgeHammerWire.Encode(input, ProtocolRevision);
                Check(ForgeHammerWire.TryRead(packet, ProtocolRevision, out output)
                    && output.Phase == input.Phase && output.SourceMillis == input.SourceMillis
                    && output.Projectiles.Length == 3 && output.Projectiles[2] == 13
                    && output.Animations[3].Frame == 4 && output.PositionX == input.PositionX,
                    "wire six phases exact pose source tick animation and impact IDs " + phase);
            }
            byte[] baseline = ForgeHammerWire.Encode(Frame(binding, ForgeHammerPhase.Grounded, 1, 1), ProtocolRevision);
            foreach (int length in new[] { 0, 7, 107, 109 })
            {
                byte[] packet = new byte[length];
                Array.Copy(baseline, packet, Math.Min(baseline.Length, packet.Length));
                ForgeHammerFrame output;
                Check(!ForgeHammerWire.TryRead(packet, ProtocolRevision, out output), "wire rejects truncated or trailing " + length);
            }
            foreach (int offset in new[] { 4, 5, 6, 7, 36, 37, 66, 67 })
            {
                byte[] packet = (byte[])baseline.Clone(); packet[offset] = 200;
                ForgeHammerFrame output;
                Check(!ForgeHammerWire.TryRead(packet, ProtocolRevision, out output), "wire rejects malformed field " + offset);
            }
            byte[] nan = (byte[])baseline.Clone(); Array.Copy(BitConverter.GetBytes(float.NaN), 0, nan, 40, 4);
            ForgeHammerFrame rejected;
            Check(!ForgeHammerWire.TryRead(nan, ProtocolRevision, out rejected), "wire rejects nonfinite pose at boundary");
            Check(ForgeHammerWire.Size + ForgeHammerWire.MaxImpactProjectiles * 4 <= 1164, "wire fits floor datagram budget");
        }
        private static void ClientTests(RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            ForgeHammerController hammer = new ForgeHammerController(room);
            hammer.ConfigureOnPlacement(room);
            hammer.PlacedPosition = new IntVector2(21, 19);
            ForgeHammerStartPostfix(hammer);
            ForgeHammerBinding binding = plugin.forgeHammers[hammer];
            Check(binding.PlacedPosition.x == 21 && binding.PlacedPosition.y == 19,
                "start captures placement after native room assignment, not configure's default position");
            WireTests(binding);
            for (int phase = 0; phase < 6; phase++)
            {
                ForgeHammerFrame frame = Frame(binding, (ForgeHammerPhase)phase, (uint)phase + 1, 1);
                plugin.HandleForgeHammer(ForgeHammerWire.Encode(frame, ProtocolRevision));
                Check(hammer.Phase == phase && hammer.transform.position.x == frame.PositionX && hammer.transform.position.y == frame.PositionY,
                    "client mirrors phase and quantized landing " + phase);
            }
            Check(!ForgeHammerUpdatePrefix(hammer) && !ForgeHammerMovementPrefix(hammer)
                && !ForgeHammerLocalCyclePrefix(hammer) && !ForgeHammerStatePrefix(hammer, ForgeHammerController.HammerState.Grounded),
                "client rejects independent selection movement animation impact and cycle");
            Check(hammer.WorldImpacts == 0 && hammer.NativeUpdates == 0 && plugin.Shots.Count == 0,
                "client replay does not execute native world impact or bank");
            Check(hammer.TargetAnimator.Sprite.spriteId == 3 && hammer.HitEffectAnimator.CurrentFrame == 4
                && !hammer.ShadowAnimator.renderer.enabled && hammer.TargetAnimator.renderer.enabled
                && hammer.spriteAnimator.Events == 0, "all four exact animation sprite visibility without events");
            ForgeHammerFrame impact = Frame(binding, ForgeHammerPhase.Grounded, 7, 2);
            SpeculativeRigidbody owner = new SpeculativeRigidbody { gameActor = new PlayerController(), UnitCenter = new Vector2(20, 20) };
            SpeculativeRigidbody enemy = new SpeculativeRigidbody { gameActor = new object() };
            SpeculativeRigidbody blink = new SpeculativeRigidbody { gameActor = new PlayerController { DodgeRollIsBlink = true, IsDodgeRolling = true } };
            PhysicsEngine.Instance.Overlaps = new List<SpeculativeRigidbody> { owner, enemy, blink };
            plugin.HandleForgeHammer(ForgeHammerWire.Encode(impact, ProtocolRevision));
            plugin.HandleForgeHammer(ForgeHammerWire.Encode(impact, ProtocolRevision));
            impact.Sequence++; plugin.HandleForgeHammer(ForgeHammerWire.Encode(impact, ProtocolRevision));
            Check(owner.healthHaver.Calls == 1 && owner.healthHaver.Damage == 0.5f && owner.knockbackDoer.Force == 50,
                "same impact preserves once only owner damage and native knockback");
            Check(enemy.healthHaver.Calls == 0 && blink.healthHaver.Calls == 0 && hammer.specRigidbody.enabled,
                "client no enemy damage blink exemption real danger body retained");
            Check(hammer.specRigidbody.PixelColliders[0].ManualOffsetX == 16, "left native collider offset preserved");
            impact.Sequence++; impact.Flags = (byte)(impact.Flags & ~ForgeHammerWire.Left);
            plugin.HandleForgeHammer(ForgeHammerWire.Encode(impact, ProtocolRevision));
            Check(hammer.specRigidbody.PixelColliders[1].ManualOffsetX == 59, "right native collider offset preserved");
            impact.Sequence--; impact.PositionX = 999; plugin.HandleForgeHammer(ForgeHammerWire.Encode(impact, ProtocolRevision));
            Check(hammer.transform.position.x != 999, "stale frame cannot rewind current pose");
            impact.Sequence += 2; impact.Animations[2].Clip = 90;
            plugin.HandleForgeHammer(ForgeHammerWire.Encode(impact, ProtocolRevision));
            Check(binding.Latest.Sequence == impact.Sequence - 1, "resource clip validation prevents partial application");
            Check(plugin.TryCaptureForgeHammerProjectile(hammer.bulletBank, "default", new GameObject()) && plugin.Shots.Count == 0,
                "client bank cannot register second ring");
            ForgeHammerController other = new ForgeHammerController(room);
            other.ConfigureOnPlacement(room);
            other.PlacedPosition = new IntVector2(27, 19);
            ForgeHammerStartPostfix(other);
            ForgeHammerFrame otherFrame = Frame(plugin.forgeHammers[other], ForgeHammerPhase.Gone, 1, 0);
            otherFrame.HammerId = 2;
            plugin.HandleForgeHammer(ForgeHammerWire.Encode(otherFrame, ProtocolRevision));
            Check(plugin.forgeHammerIds[2].Hammer == other && plugin.forgeHammerIds[1].Hammer == hammer,
                "two hammers in one room keep distinct completed placement identities");
            plugin.ClearForgeHammers();
            Check(plugin.forgeHammers.Count == 0 && plugin.forgeHammerIds.Count == 0 && !hammer.specRigidbody.enabled
                && hammer.spriteAnimator.enabled && !hammer.TargetAnimator.renderer.enabled, "clear releases projection and animator ownership");
            plugin.sessionStarted = false;
            Check(ForgeHammerLocalCyclePrefix(hammer) && ForgeHammerUpdatePrefix(hammer), "offline native routes unchanged");
        }
        private static void HostTests(RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = Room(80);
            GameManager.Instance.PrimaryPlayer.CenterPosition = new Vector2(80, 80);
            plugin.remotePlayers[2] = new Peer { Room = room, netPos = new Vector2(19.7f, 18.4f) };
            plugin.playerVitals[2] = new PlayerVitals { hitboxOffset = new Vector2(0.3f, 0.6f) };
            ForgeHammerController hammer = new ForgeHammerController(room) { PlacedPosition = new IntVector2(21, 19) };
            plugin.RegisterForgeHammer(hammer, room);
            ForgeHammerBinding binding = plugin.forgeHammers[hammer];
            hammer.Activate();
            hammer.m_state = ForgeHammerController.HammerState.PreSwing;
            Check(!ForgeHammerStatePrefix(hammer, ForgeHammerController.HammerState.PreSwing) && binding.TargetSlot == 2
                && Math.Abs(binding.TargetPosition.x - 20) < 0.001f, "host chooses actual remote room occupant not primary");
            Check(hammer.TargetAnimator.LastName == "hammer_right_target"
                && Math.Abs(hammer.transform.position.x / 0.0625f - Math.Round(hammer.transform.position.x / 0.0625f)) < 0.001f,
                "host native side warning and pixel quantization");
            hammer.m_state = ForgeHammerController.HammerState.Gone;
            Check(!ForgeHammerUpdatePrefix(hammer) && hammer.Active && hammer.NativeUpdates == 1,
                "remote-only occupant keeps host native phase progression active");
            hammer.m_state = ForgeHammerController.HammerState.Grounded;
            Check(ForgeHammerStatePrefix(hammer, ForgeHammerController.HammerState.Grounded) && binding.Impact == 1, "host native world impact remains enabled");
            Projectile prefab = new Projectile { Owner = hammer };
            GameObject prefabObject = new GameObject { projectile = prefab }; prefab.gameObject = prefabObject;
            hammer.bulletBank.Bullets.Add(new AIBulletBank.Entry { Name = "default", BulletObject = prefabObject });
            for (int index = 0; index < 12; index++)
            {
                Projectile shot = new Projectile { Owner = hammer };
                GameObject created = new GameObject { projectile = shot }; shot.gameObject = created;
                Check(plugin.TryCaptureForgeHammerProjectile(hammer.bulletBank, "default", created)
                    && shot.Physics && shot.Owner == hammer, "native impact projectile preserves owner physics " + index);
            }
            ForgeHammerStatePostfix(hammer);
            ForgeHammerFrame impact;
            Check(ForgeHammerWire.TryRead(plugin.Sent[plugin.Sent.Count - 1], ProtocolRevision, out impact)
                && impact.Phase == ForgeHammerPhase.Grounded && impact.Impact == 1
                && impact.Projectiles.Length == 12 && impact.Projectiles[11] == 12,
                "same impact carries exact twelve 0x30 projectile identities");
            NetworkProjectile captured = plugin.Shots[0];
            byte[] record = new byte[52];
            WriteRecord(record, 0, captured);
            Check(BitConverter.ToUInt32(record, 0) == captured.id && BitConverter.ToUInt16(record, 4) == TrapOwnerFamily
                && record[6] == ForgeHammerProjectileKind && record[7] == 2 && record[10] == captured.module
                && record[11] == captured.variant && BitConverter.ToSingle(record, 28) == 0.5f
                && BitConverter.ToSingle(record, 48) == 0f,
                "actual 0x30 writer retains hammer identity movement and normal player damage");
            Check(captured.owner == TrapOwnerFamily && captured.kind == ForgeHammerProjectileKind && captured.template == 0
                && plugin.ResolveForgeHammerProjectilePrefab(captured) == prefab, "hammer named bank kind resolves independent of turret content index");
            Check(!plugin.TryCaptureForgeHammerProjectile(new AIBulletBank(), "default", new GameObject()),
                "unrelated bank preserves existing projectile route");
            Check(!plugin.TryCaptureForgeHammerProjectile(new AIBulletBank { Hammer = hammer }, "default", new GameObject()),
                "only controller own serialized bank owns impact ring");
            plugin.remotePlayers[2].Room = Room(80);
            hammer.m_state = ForgeHammerController.HammerState.Gone;
            ForgeHammerUpdatePrefix(hammer);
            Check(!hammer.Active, "host gone room with no occupants deactivates");
            GameManager.Instance.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.CASTLEGEON;
            ForgeHammerController challenge = new ForgeHammerController(room);
            plugin.RegisterForgeHammer(challenge, room);
            Check(!plugin.forgeHammers.ContainsKey(challenge) && ForgeHammerLocalCyclePrefix(challenge),
                "other floor Challenge HammerTime not expanded");
            GameManager.Instance.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.FORGEGEON;
            hammer.Activate();
            hammer.m_state = ForgeHammerController.HammerState.Swing;
            plugin.ClearForgeHammers();
            Check(hammer.ForceStops == 1 && hammer.Phase == (int)ForgeHammerPhase.Gone
                && !hammer.specRigidbody.enabled && ForgeHammerMovementPrefix(hammer),
                "host releases an in-flight network target through native ForceStop before offline tracking resumes");

            // BUG-036 & BUG-037 regressions: missing playerVitals and downed remote teammates
            plugin = Instance = new EtgMultiplayerPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = Room(80);
            ForgeHammerController edgeHammer = new ForgeHammerController(room) { PlacedPosition = new IntVector2(21, 19) };
            plugin.RegisterForgeHammer(edgeHammer, room);
            ForgeHammerBinding edgeBinding = plugin.forgeHammers[edgeHammer];
            plugin.remotePlayers[2] = new Peer { Room = room, netPos = new Vector2(18f, 18f) };
            edgeHammer.Activate();
            edgeHammer.m_state = ForgeHammerController.HammerState.PreSwing;
            Check(!ForgeHammerStatePrefix(edgeHammer, ForgeHammerController.HammerState.PreSwing)
                && !edgeHammer.Active && edgeHammer.m_state == ForgeHammerController.HammerState.Gone
                && edgeBinding.TargetSlot == byte.MaxValue,
                "remote occupant without playerVitals is skipped and deactivates instead of throwing KeyNotFoundException");
            plugin.playerVitals[2] = new PlayerVitals { hitboxOffset = new Vector2(0.3f, 0.6f) };
            edgeHammer.Activate();
            edgeHammer.m_state = ForgeHammerController.HammerState.PreSwing;
            Check(!ForgeHammerStatePrefix(edgeHammer, ForgeHammerController.HammerState.PreSwing)
                && edgeBinding.TargetSlot == 2 && edgeHammer.Active,
                "remote occupant with vitals can be targeted");
            plugin.playerVitals.Remove(2);
            edgeHammer.m_state = ForgeHammerController.HammerState.Swing;
            edgeHammer.m_additionalTrackTimer = 0.5f;
            ForgeHammerMovementPrefix(edgeHammer);
            Check(Math.Abs(edgeBinding.TargetPosition.x - 18.3f) < 0.001f,
                "TrackForgeHammer preserves prior target position instead of crashing when vitals disappear mid-swing");
            plugin.playerVitals[2] = new PlayerVitals { hitboxOffset = new Vector2(0.3f, 0.6f) };
            plugin.downedSlots.Add(2);
            edgeHammer.m_state = ForgeHammerController.HammerState.Gone;
            Check(!ForgeHammerUpdatePrefix(edgeHammer) && !edgeHammer.Active,
                "downed remote occupant stops being targeted and allows hammer deactivation");
        }
        private static void LifecycleTests(RoomHandler room)
        {
            EtgMultiplayerPlugin hookPlugin = Instance = new EtgMultiplayerPlugin();
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            hookPlugin.InstallForgeHammerHooks(harmony);
            MethodInfo postfix = typeof(EtgMultiplayerPlugin).GetMethod("ForgeHammerDestroyPostfix",
                BindingFlags.Public | BindingFlags.Static);
            HarmonyLib.HarmonyPatch destroyPatch = harmony.Patches.Find(
                delegate(HarmonyLib.HarmonyPatch patch)
                {
                    return patch.Target != null && patch.Target.DeclaringType == typeof(ForgeHammerController)
                        && patch.Target.Name == "OnDestroy";
                });
            Check(destroyPatch != null && destroyPatch.Postfix != null
                && destroyPatch.Postfix.Method == postfix,
                "OnDestroy installs the actual forge hammer destroy postfix");

            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            GameManager.Instance.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.FORGEGEON;
            PhysicsEngine.Instance = new PhysicsEngine();
            ForgeHammerController removed = new ForgeHammerController(room)
                { PlacedPosition = new IntVector2(21, 19) };
            ForgeHammerController retained = new ForgeHammerController(room)
                { PlacedPosition = new IntVector2(27, 19) };
            plugin.RegisterForgeHammer(removed, room);
            plugin.RegisterForgeHammer(retained, room);
            removed.Start();
            retained.Start();
            ForgeHammerBinding removedBinding = plugin.forgeHammers[removed];
            ForgeHammerBinding retainedBinding = plugin.forgeHammers[retained];
            removedBinding.Id = 4;
            retainedBinding.Id = 5;
            plugin.forgeHammerIds[4] = removedBinding;
            plugin.forgeHammerIds[5] = retainedBinding;
            removed.OnDestroy();
            ForgeHammerDestroyPostfix(removed);
            PhysicsEngine.Instance.RaisePostRigidbodyMovement();
            room.RaiseEntered(new PlayerController());
            room.RaiseEnemiesCleared();
            Check(removed.OnDestroyCalls == 1 && !plugin.forgeHammers.ContainsKey(removed)
                && !plugin.forgeHammerIds.ContainsKey(4) && plugin.forgeHammers.ContainsKey(retained)
                && plugin.forgeHammerIds[5] == retainedBinding
                && retained.PostMovementCalls == 1 && retained.EnteredCalls == 1
                && retained.ActivateCalls == 1 && retained.DeactivateCalls == 1
                && removed.PostMovementCalls == 0 && removed.EnteredCalls == 0
                && removed.ActivateCalls == 0 && removed.DeactivateCalls == 0,
                "OnDestroy postfix removes both maps and subscriptions without disturbing another hammer");

            plugin = Instance = new EtgMultiplayerPlugin();
            ForgeHammerController oldHammer = new ForgeHammerController(room)
                { PlacedPosition = new IntVector2(21, 19) };
            ForgeHammerController newHammer = new ForgeHammerController(room)
                { PlacedPosition = new IntVector2(21, 19) };
            plugin.RegisterForgeHammer(oldHammer, room);
            plugin.RegisterForgeHammer(newHammer, room);
            ForgeHammerBinding oldBinding = plugin.forgeHammers[oldHammer];
            ForgeHammerBinding newBinding = plugin.forgeHammers[newHammer];
            oldBinding.Id = 1;
            plugin.forgeHammerIds[1] = oldBinding;
            ForgeHammerFrame frame = Frame(newBinding, ForgeHammerPhase.Gone, 1, 0);
            frame.HammerId = 2;
            plugin.HandleForgeHammer(ForgeHammerWire.Encode(frame, ProtocolRevision));
            Check(newBinding.Id == 2 && oldBinding.Id == 1 && newBinding.Latest != null
                && newBinding.Latest.HammerId == 2 && oldBinding.Latest == null
                && plugin.forgeHammerIds[1] == oldBinding && plugin.forgeHammerIds[2] == newBinding,
                "same-position unbound hammer receives the new ID without matching the old ID");
        }
        public static int Main()
        {
            RoomHandler room = Room(10);
            ClientTests(room);
            HostTests(room);
            LifecycleTests(room);
            Console.WriteLine("checks=" + Checks + " failures=" + Failures);
            return Failures == 0 ? 0 : 1;
        }
    }
}
