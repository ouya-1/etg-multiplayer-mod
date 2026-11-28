using System;
using System.Collections.Generic;
using System.Reflection;

// Lightweight Unity / Harmony / ETG stubs so the real product file
// src/EtgMultiplayerCompatProjectileImpactVfx.cs compiles and executes offline on .NET CLR.
namespace HarmonyLib
{
    public sealed class Harmony
    {
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { }
    }

    public sealed class HarmonyMethod
    {
        public HarmonyMethod(Type type, string name) { }
        public HarmonyMethod(MethodInfo method) { }
    }

    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters = null) { return null; }
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static readonly Vector2 zero = new Vector2(0f, 0f);
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector2 && this == (Vector2)o; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static readonly Vector3 zero = new Vector3(0f, 0f, 0f);
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public static readonly Quaternion identity = new Quaternion { w = 1f };
        public static Quaternion Euler(float x, float y, float z)
        {
            return new Quaternion { x = x, y = y, z = z, w = 1f };
        }
    }

    public static class Mathf
    {
        public static float Abs(float f) { return f < 0f ? -f : f; }
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
    }

    public class Object
    {
        private int id;
        public void SetInstanceIdForTest(int value) { id = value; }
        public int GetInstanceID() { return id; }
    }

    public class Transform : Object
    {
        public Vector3 position;
        public Vector3 eulerAngles;
    }

    public class Component : Object
    {
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return this as T; }
    }

    public class GameObject : Object
    {
        public BraveBehaviour Behaviour;
        public T GetComponent<T>() where T : class { return Behaviour as T; }
    }
}

public class tk2dBaseSprite
{
    public bool FlipX;
    public bool FlipY;
    public float HeightOffGround;
}

public class BraveBehaviour : UnityEngine.Component
{
    public tk2dBaseSprite sprite;
}

public class SpeculativeRigidbody : UnityEngine.Component
{
    public UnityEngine.Vector2 Velocity;
    public UnityEngine.Vector2 UnitCenter;
}

public class CollisionData
{
    public UnityEngine.Vector2 Contact;
    public UnityEngine.Vector2 Normal;
}

public class GameActor : UnityEngine.Component { }

public class PlayerController : GameActor { }

public class ProjectileImpactVFXPool
{
    public bool suppressHitEffectsIfOffscreen;
    public bool alwaysUseMidair;
    public bool suppressMidairDeathVfx;
    public bool midairInheritsRotation;
    public bool midairInheritsFlip;
    public float overrideMidairZHeight = -1f;
    public bool HasProjectileDeathVFX;
    public UnityEngine.GameObject overrideMidairDeathVFX;
    public UnityEngine.GameObject overrideEarlyDeathVfx;

    public int TileHorizontalCalls;
    public int TileVerticalCalls;
    public int EnemyImpactCalls;
    public int ProjectileDeathCalls;
    public bool SawShadowDepthDuringPlayback;
    public bool ThrowDuringPlayback;

    public void HandleTileMapImpactHorizontal(UnityEngine.Vector3 impact, float rotation,
        UnityEngine.Vector2 normal, UnityEngine.Vector2 velocity, bool playDeath)
    {
        CheckDepth();
        TileHorizontalCalls++;
        if (ThrowDuringPlayback) throw new InvalidOperationException("simulated vfx error");
    }

    public void HandleTileMapImpactVertical(UnityEngine.Vector3 impact, float zOffset, float rotation,
        UnityEngine.Vector2 normal, UnityEngine.Vector2 velocity, bool playDeath)
    {
        CheckDepth();
        TileVerticalCalls++;
    }

    public void HandleEnemyImpact(UnityEngine.Vector3 impact, float rotation, UnityEngine.Transform parent,
        UnityEngine.Vector2 normal, UnityEngine.Vector2 velocity, bool playDeath)
    {
        CheckDepth();
        EnemyImpactCalls++;
    }

    public void HandleProjectileDeathVFX(UnityEngine.Vector3 impact, float rotation, UnityEngine.Transform parent,
        UnityEngine.Vector2 normal, UnityEngine.Vector2 velocity)
    {
        CheckDepth();
        ProjectileDeathCalls++;
    }

    private void CheckDepth()
    {
        if (EtgMultiplayer.EtgMultiplayerPlugin.TestShadowEffectDepth > 0)
            SawShadowDepthDuringPlayback = true;
    }
}

public class Projectile : UnityEngine.Component
{
    public GameActor Owner;
    public ProjectileImpactVFXPool hitEffects;
    public SpeculativeRigidbody specRigidbody;
    public tk2dBaseSprite sprite;
    public Gun PossibleSourceGun;
    public bool SuppressHitEffects;

    public static int ForbiddenCombatCalls;
    public void DieInAir(bool a = false, bool b = false, bool c = false, bool d = false) { ForbiddenCombatCalls++; }
    public void ForceDestruction() { ForbiddenCombatCalls++; }
}

public class ProjectileModule
{
    public Projectile Current;
    public Projectile GetCurrentProjectile() { return Current; }
}

public class ProjectileVolleyData
{
    public List<ProjectileModule> projectiles = new List<ProjectileModule>();
}

public class Gun
{
    public int PickupObjectId;
    public ProjectileModule DefaultModule;
    public ProjectileVolleyData Volley;
}

public static class SpawnManager
{
    public static int SpawnVfxCalls;
    public static bool SawShadowDepthDuringSpawn;

    public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject prefab,
        UnityEngine.Vector3 position, UnityEngine.Quaternion rotation)
    {
        SpawnVfxCalls++;
        if (EtgMultiplayer.EtgMultiplayerPlugin.TestShadowEffectDepth > 0)
            SawShadowDepthDuringSpawn = true;
        return prefab;
    }
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
}

namespace EtgMultiplayer
{
    internal static class WireProtocol
    {
        internal const uint Magic = 0x4754454Du;
    }

    public struct PeerHandle { }

    public sealed class Peer
    {
        public byte assignedSlot;
        public uint originBinding;
        public PeerHandle handle;
    }

    public partial class EtgMultiplayerPlugin
    {
        internal const ushort NoRemoteGun = 65535;
        internal const byte ProtocolRevision = 255;

        public static EtgMultiplayerPlugin Instance;
        internal bool IsClient = false;
        internal bool hosting = false;
        internal bool sessionStarted = false;
        internal bool settlementPending = false;
        internal bool settlementFinalized = false;
        internal bool CheckpointLocalBlocked = false;
        internal byte mySlot = 0;
        internal uint currentEnvelopeBinding = 0u;
        internal int hostFloorCounter = 0;
        internal PeerHandle manualPeer = default(PeerHandle);
        internal readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();

        internal static int shadowActionDepth;
        internal static int shadowEffectDepth;
        internal static int TestShadowEffectDepth { get { return shadowEffectDepth; } }

        internal static readonly HashSet<Projectile> testShadowProjectiles = new HashSet<Projectile>();
        internal static readonly HashSet<GameActor> testShadowPlayers = new HashSet<GameActor>();
        internal bool testShadowDrawsShot;
        internal readonly Dictionary<ushort, Gun> testWireGuns = new Dictionary<ushort, Gun>();
        internal readonly Dictionary<int, Peer> testPeersBySlot = new Dictionary<int, Peer>();
        internal readonly List<byte[]> sentWorldPackets = new List<byte[]>();
        internal readonly List<byte[]> broadcastWorldPackets = new List<byte[]>();
        internal readonly List<byte[]> relayedPackets = new List<byte[]>();
        internal int testDamageCalls;
        internal int testExplosionCalls;

        internal static bool IsShadowProjectile(Projectile p) { return p != null && testShadowProjectiles.Contains(p); }
        internal static bool IsShadowPlayer(GameActor a) { return a != null && testShadowPlayers.Contains(a); }
        private int PlayerShotSourceId(Projectile p) { return p != null && p.PossibleSourceGun != null ? p.PossibleSourceGun.PickupObjectId : -1; }
        private bool ShadowDrawsPlayerShot(PlayerController player, Projectile p) { return testShadowDrawsShot; }
        private ushort ToWireGunId(int localId) { return (ushort)localId; }
        private Gun ResolveWireGun(int wireId)
        {
            Gun g;
            return testWireGuns.TryGetValue((ushort)wireId, out g) ? g : null;
        }
        private Peer PlayerShotPeer(int slot)
        {
            Peer p;
            return testPeersBySlot.TryGetValue(slot, out p) ? p : null;
        }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sentWorldPackets.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcastWorldPackets.Add(packet); }
        private byte[] WrapPoseForOrigin(byte[] inner, ushort floor, uint binding) { return inner; }
        private void SendTo(byte[] packet, PeerHandle target) { relayedPackets.Add(packet); }

        internal void TestClearAll()
        {
            ClearCompatProjectileImpactVfx();
            sentWorldPackets.Clear();
            broadcastWorldPackets.Clear();
            relayedPackets.Clear();
            testShadowProjectiles.Clear();
            testShadowPlayers.Clear();
            shadowActionDepth = 0;
            shadowEffectDepth = 0;
            testShadowDrawsShot = false;
            testDamageCalls = 0;
            testExplosionCalls = 0;
            Projectile.ForbiddenCombatCalls = 0;
            SpawnManager.SpawnVfxCalls = 0;
            SpawnManager.SawShadowDepthDuringSpawn = false;
        }

        internal bool TestReceive(byte[] packet) { return ReceiveCompatProjectileImpactVfx(packet); }
        internal void TestUplink(byte[] packet, Peer peer) { HandleCompatProjectileImpactVfxUplink(packet, peer); }
        internal void TestClearSlot(int slot) { ClearCompatProjectileImpactVfxSlot(slot); }
        internal int TestReplayDepth { get { return compatProjectileImpactReplayDepth; } }
    }

    internal static class CompatProjectileImpactVfxTests
    {
        private static int passed;
        private static int failed;

        private static void Assert(bool condition, string name)
        {
            if (condition)
            {
                passed++;
            }
            else
            {
                failed++;
                Console.WriteLine("FAIL: " + name);
            }
        }

        private static CompatProjectileImpactVfxEvent SampleEvent(byte kind, byte flags, uint seq, uint key)
        {
            return new CompatProjectileImpactVfxEvent
            {
                Slot = 1,
                Kind = kind,
                Sequence = seq,
                ProjectileEventKey = key,
                WireGunId = 824,
                Flags = flags,
                PosX = 12.5f,
                PosY = -4.25f,
                NormalX = 0f,
                NormalY = 1f,
                VelX = 18.75f,
                VelY = -3.5f,
                RotationDeg = 90f
            };
        }

        private static void TestWireRoundTripAndZeroAllocWrite()
        {
            byte[] reusable = new byte[CompatProjectileImpactVfxWire.PacketSize];
            for (byte kind = CompatProjectileImpactVfxKind.TileHorizontal;
                 kind <= CompatProjectileImpactVfxKind.ProjectileDeath; kind++)
            {
                CompatProjectileImpactVfxEvent input = SampleEvent(kind,
                    (byte)(CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx | CompatProjectileImpactVfxRules.FlagFlipX),
                    10u + kind, 100u + kind);
                bool wrote = CompatProjectileImpactVfxWire.TryWrite(reusable, 0, ref input, 255);
                Assert(wrote, "wire.trywrite.kind_" + kind);

                CompatProjectileImpactVfxEvent output;
                bool read = CompatProjectileImpactVfxWire.TryRead(reusable, 255, out output);
                Assert(read, "wire.tryread.kind_" + kind);
                Assert(output.Slot == input.Slot
                    && output.Kind == input.Kind
                    && output.Sequence == input.Sequence
                    && output.ProjectileEventKey == input.ProjectileEventKey
                    && output.WireGunId == input.WireGunId
                    && output.Flags == input.Flags
                    && output.PosX == input.PosX
                    && output.PosY == input.PosY
                    && output.NormalX == input.NormalX
                    && output.NormalY == input.NormalY
                    && output.VelX == input.VelX
                    && output.VelY == input.VelY
                    && output.RotationDeg == input.RotationDeg,
                    "wire.roundtrip.exact.kind_" + kind);
            }
            Assert(CompatProjectileImpactVfxWire.Message == 0x3C, "wire.opcode.is_0x3C");
            Assert(CompatProjectileImpactVfxWire.Message < 0x38 || CompatProjectileImpactVfxWire.Message > 0x3A,
                "wire.opcode.not_reserved_0x38_0x3A");
            Assert(CompatProjectileImpactVfxWire.Message != 0xC5, "wire.opcode.not_reserved_0xC5");
        }

        private static void TestWireNegativeControls()
        {
            CompatProjectileImpactVfxEvent ev = SampleEvent(CompatProjectileImpactVfxKind.Enemy, 0, 1u, 1u);
            byte[] valid = CompatProjectileImpactVfxWire.Build(ref ev, 255);
            Assert(valid != null && CompatProjectileImpactVfxWire.Valid(valid, 255), "wire.neg.baseline_valid");

            // Truncated & oversized
            byte[] truncated = new byte[CompatProjectileImpactVfxWire.PacketSize - 1];
            Array.Copy(valid, truncated, truncated.Length);
            Assert(!CompatProjectileImpactVfxWire.Valid(truncated, 255), "wire.neg.truncated_rejected");

            byte[] oversized = new byte[CompatProjectileImpactVfxWire.PacketSize + 1];
            Array.Copy(valid, oversized, valid.Length);
            Assert(!CompatProjectileImpactVfxWire.Valid(oversized, 255), "wire.neg.oversized_rejected");
            Assert(!CompatProjectileImpactVfxWire.Valid(null, 255), "wire.neg.null_rejected");

            // Bad magic, opcode (including 0x38-0x3A), revision, reserved byte
            byte[] badMagic = (byte[])valid.Clone(); badMagic[0] ^= 0xFF;
            Assert(!CompatProjectileImpactVfxWire.Valid(badMagic, 255), "wire.neg.bad_magic_rejected");

            byte[] badOp = (byte[])valid.Clone(); badOp[4] = 0x38;
            Assert(!CompatProjectileImpactVfxWire.Valid(badOp, 255), "wire.neg.reserved_opcode_rejected");

            Assert(!CompatProjectileImpactVfxWire.Valid(valid, 254), "wire.neg.bad_revision_rejected");

            byte[] badReserved = (byte[])valid.Clone(); badReserved[19] = 1;
            Assert(!CompatProjectileImpactVfxWire.Valid(badReserved, 255), "wire.neg.nonzero_reserved_rejected");

            // Invalid slot, kind, sequence=0, key=0, unknown flags
            byte[] badSlot = (byte[])valid.Clone(); badSlot[5] = 4;
            Assert(!CompatProjectileImpactVfxWire.Valid(badSlot, 255), "wire.neg.slot_gt_3_rejected");

            byte[] badKind0 = (byte[])valid.Clone(); badKind0[6] = 0;
            Assert(!CompatProjectileImpactVfxWire.Valid(badKind0, 255), "wire.neg.kind_0_rejected");

            byte[] badKind8 = (byte[])valid.Clone(); badKind8[6] = 8;
            Assert(!CompatProjectileImpactVfxWire.Valid(badKind8, 255), "wire.neg.kind_8_rejected");

            byte[] zeroSeq = (byte[])valid.Clone(); zeroSeq[8] = zeroSeq[9] = zeroSeq[10] = zeroSeq[11] = 0;
            Assert(!CompatProjectileImpactVfxWire.Valid(zeroSeq, 255), "wire.neg.zero_seq_rejected");

            byte[] zeroKey = (byte[])valid.Clone(); zeroKey[12] = zeroKey[13] = zeroKey[14] = zeroKey[15] = 0;
            Assert(!CompatProjectileImpactVfxWire.Valid(zeroKey, 255), "wire.neg.zero_key_rejected");

            byte[] badFlags = (byte[])valid.Clone(); badFlags[18] = 0x10;
            Assert(!CompatProjectileImpactVfxWire.Valid(badFlags, 255), "wire.neg.unknown_flags_rejected");

            // NaN, Infinity, out-of-range coordinates / normal / velocity / rotation
            CompatProjectileImpactVfxEvent nanPos = ev; nanPos.PosX = float.NaN;
            Assert(CompatProjectileImpactVfxWire.Build(ref nanPos, 255) == null, "wire.neg.nan_pos_rejected");

            CompatProjectileImpactVfxEvent infPos = ev; infPos.PosY = float.PositiveInfinity;
            Assert(CompatProjectileImpactVfxWire.Build(ref infPos, 255) == null, "wire.neg.inf_pos_rejected");

            CompatProjectileImpactVfxEvent hugePos = ev; hugePos.PosX = 10001f;
            Assert(CompatProjectileImpactVfxWire.Build(ref hugePos, 255) == null, "wire.neg.oob_pos_rejected");

            CompatProjectileImpactVfxEvent hugeNormal = ev; hugeNormal.NormalX = 2.5f;
            Assert(CompatProjectileImpactVfxWire.Build(ref hugeNormal, 255) == null, "wire.neg.oob_normal_rejected");

            CompatProjectileImpactVfxEvent hugeVel = ev; hugeVel.VelY = -1001f;
            Assert(CompatProjectileImpactVfxWire.Build(ref hugeVel, 255) == null, "wire.neg.oob_vel_rejected");

            CompatProjectileImpactVfxEvent hugeRot = ev; hugeRot.RotationDeg = 721f;
            Assert(CompatProjectileImpactVfxWire.Build(ref hugeRot, 255) == null, "wire.neg.oob_rot_rejected");
        }

        private static void TestStrictDedupeStateMachine()
        {
            CompatProjectileImpactVfxSenderState sender = new CompatProjectileImpactVfxSenderState();
            uint key1, seq1, key2, seq2;

            // 1. Non-piercing projectile: TileHorizontal with FlagPlayProjectileDeathVfx -> subsequent DieInAir & HandleDestruction suppressed!
            Assert(sender.TryRecord(1001, CompatProjectileImpactVfxKind.TileHorizontal,
                CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx, out key1, out seq1),
                "dedupe.sender.terminal_tile_first_ok");
            Assert(!sender.TryRecord(1001, CompatProjectileImpactVfxKind.TileHorizontal,
                CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx, out key2, out seq2),
                "dedupe.sender.same_tile_blocked");
            Assert(!sender.TryRecord(1001, CompatProjectileImpactVfxKind.DieInAir, 0, out key2, out seq2),
                "dedupe.sender.die_in_air_after_terminal_impact_blocked");
            Assert(!sender.TryRecord(1001, CompatProjectileImpactVfxKind.ProjectileDeath, 0, out key2, out seq2),
                "dedupe.sender.destruction_after_terminal_impact_blocked");

            // 2. Piercing projectile: Enemy (non-terminal) -> duplicate Enemy blocked -> DieInAir ok -> HandleDestruction blocked
            Assert(sender.TryRecord(1002, CompatProjectileImpactVfxKind.Enemy, 0, out key1, out seq1),
                "dedupe.sender.pierce_enemy_first_ok");
            Assert(!sender.TryRecord(1002, CompatProjectileImpactVfxKind.Enemy, 0, out key2, out seq2),
                "dedupe.sender.pierce_enemy_second_blocked");
            Assert(sender.TryRecord(1002, CompatProjectileImpactVfxKind.DieInAir, 0, out key2, out seq2),
                "dedupe.sender.pierce_die_in_air_ok");
            Assert(key1 == key2 && seq2 == seq1 + 1u, "dedupe.sender.pierce_same_key_monotonic_seq");
            Assert(!sender.TryRecord(1002, CompatProjectileImpactVfxKind.DieInAirEarly, 0, out key2, out seq2),
                "dedupe.sender.die_early_after_die_blocked");
            Assert(!sender.TryRecord(1002, CompatProjectileImpactVfxKind.ProjectileDeath, 0, out key2, out seq2),
                "dedupe.sender.destruction_after_die_blocked");

            // 3. Pooled reuse: ForgetProjectile assigns a fresh event key
            sender.ForgetProjectile(1001);
            Assert(sender.TryRecord(1001, CompatProjectileImpactVfxKind.DieInAir, 0, out key2, out seq2),
                "dedupe.sender.pooled_reuse_ok");
            Assert(key2 != key1, "dedupe.sender.pooled_reuse_fresh_key");

            // 4. Bounded capacity eviction (512)
            for (int i = 0; i < 600; i++)
                sender.TryRecord(2000 + i, CompatProjectileImpactVfxKind.Object, 0, out key2, out seq2);
            Assert(sender.TrackedCount <= CompatProjectileImpactVfxSenderState.MaxTrackedProjectiles,
                "dedupe.sender.bounded_capacity");

            // 5. Receiver strict dedupe even across different sequence numbers for the same projectile key
            CompatProjectileImpactVfxReceiverState recv = new CompatProjectileImpactVfxReceiverState();
            CompatProjectileImpactVfxEvent e1 = SampleEvent(CompatProjectileImpactVfxKind.TileVertical,
                CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx, 1u, 55u);
            Assert(recv.TryAccept(0, 777u, ref e1), "dedupe.recv.first_ok");

            // Duplicate sequence rejected
            Assert(!recv.TryAccept(0, 777u, ref e1), "dedupe.recv.dup_seq_blocked");

            // Higher sequence, SAME projectile key + SAME kind -> STILL rejected!
            CompatProjectileImpactVfxEvent e2 = e1; e2.Sequence = 2u;
            Assert(!recv.TryAccept(0, 777u, ref e2), "dedupe.recv.same_key_same_kind_higher_seq_blocked");

            // Higher sequence, SAME projectile key + DieInAir after terminal impact -> STILL rejected!
            CompatProjectileImpactVfxEvent e3 = e1; e3.Sequence = 3u; e3.Kind = CompatProjectileImpactVfxKind.DieInAir; e3.Flags = 0;
            Assert(!recv.TryAccept(0, 777u, ref e3), "dedupe.recv.die_after_terminal_impact_blocked");

            // Own slot rejected
            CompatProjectileImpactVfxEvent own = SampleEvent(CompatProjectileImpactVfxKind.Enemy, 0, 4u, 56u);
            own.Slot = 0;
            Assert(!recv.TryAccept(0, 777u, ref own), "dedupe.recv.own_slot_blocked");

            // ClearSlot resets slot state cleanly
            recv.ClearSlot(1);
            CompatProjectileImpactVfxEvent fresh = SampleEvent(CompatProjectileImpactVfxKind.Enemy, 0, 1u, 55u);
            Assert(recv.TryAccept(0, 778u, ref fresh), "dedupe.recv.after_clear_slot_ok");
        }

        private static void TestShadowAndDepthGuards()
        {
            Assert(CompatProjectileImpactVfxGuard.ShouldCapture(true, true, false, false, 0, 0, 0, false, false),
                "guard.valid_local_non_shadow_allowed");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(false, true, false, false, 0, 0, 0, false, false),
                "guard.inactive_session_blocked");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(true, false, false, false, 0, 0, 0, false, false),
                "guard.non_primary_owner_blocked");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(true, true, true, false, 0, 0, 0, false, false),
                "guard.shadow_projectile_blocked");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(true, true, false, true, 0, 0, 0, false, false),
                "guard.shadow_player_blocked");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(true, true, false, false, 1, 0, 0, false, false),
                "guard.shadow_action_depth_blocked");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(true, true, false, false, 0, 1, 0, false, false),
                "guard.shadow_effect_depth_blocked");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(true, true, false, false, 0, 0, 1, false, false),
                "guard.replay_depth_blocked");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(true, true, false, false, 0, 0, 0, true, false),
                "guard.shadow_draws_gun_blocked");
            Assert(!CompatProjectileImpactVfxGuard.ShouldCapture(true, true, false, false, 0, 0, 0, false, true),
                "guard.suppress_hit_effects_blocked");
        }

        private static void TestEndToEndCaptureAndVisualOnlyReplay()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin.Instance = plugin;
            plugin.TestClearAll();
            plugin.IsClient = true;
            plugin.sessionStarted = true;
            plugin.mySlot = 1;
            plugin.currentEnvelopeBinding = 9001u;

            PlayerController localPlayer = new PlayerController();
            GameManager.Instance.PrimaryPlayer = localPlayer;
            GameManager.Instance.IsLoadingLevel = false;

            ProjectileImpactVFXPool gunPool = new ProjectileImpactVFXPool();
            gunPool.HasProjectileDeathVFX = true;
            gunPool.overrideMidairDeathVFX = new UnityEngine.GameObject();
            Projectile gunPrefab = new Projectile { hitEffects = gunPool };
            Gun customGun = new Gun { PickupObjectId = 824, DefaultModule = new ProjectileModule { Current = gunPrefab } };
            plugin.testWireGuns[824] = customGun;

            // 1. Shadow projectile must NOT emit anything
            Projectile shadowProj = new Projectile
            {
                Owner = localPlayer,
                hitEffects = gunPool,
                specRigidbody = new SpeculativeRigidbody { Velocity = new UnityEngine.Vector2(10f, 0f) },
                PossibleSourceGun = customGun
            };
            shadowProj.SetInstanceIdForTest(501);
            EtgMultiplayerPlugin.testShadowProjectiles.Add(shadowProj);
            CollisionData cd = new CollisionData { Contact = new UnityEngine.Vector2(3f, 4f), Normal = new UnityEngine.Vector2(1f, 0f) };
            EtgMultiplayerPlugin.CompatProjectileImpactTilePostfix(shadowProj, cd, true);
            EtgMultiplayerPlugin.CompatProjectileDieInAirPrefix(shadowProj, false, false);
            Assert(plugin.sentWorldPackets.Count == 0, "e2e.shadow_projectile_zero_packets");

            // 2. Shadow player owner must NOT emit anything
            Projectile shadowOwnerProj = new Projectile
            {
                Owner = localPlayer,
                hitEffects = gunPool,
                specRigidbody = new SpeculativeRigidbody { Velocity = new UnityEngine.Vector2(10f, 0f) },
                PossibleSourceGun = customGun
            };
            shadowOwnerProj.SetInstanceIdForTest(502);
            EtgMultiplayerPlugin.testShadowPlayers.Add(localPlayer);
            EtgMultiplayerPlugin.CompatProjectileImpactEnemyPostfix(shadowOwnerProj, cd, false);
            Assert(plugin.sentWorldPackets.Count == 0, "e2e.shadow_player_zero_packets");
            EtgMultiplayerPlugin.testShadowPlayers.Clear();

            // 3. shadowActionDepth / shadowEffectDepth > 0 must NOT emit anything
            EtgMultiplayerPlugin.shadowActionDepth = 1;
            EtgMultiplayerPlugin.CompatProjectileImpactEnemyPostfix(shadowOwnerProj, cd, false);
            EtgMultiplayerPlugin.shadowActionDepth = 0;
            EtgMultiplayerPlugin.shadowEffectDepth = 1;
            EtgMultiplayerPlugin.CompatProjectileDieInAirPrefix(shadowOwnerProj, false, false);
            EtgMultiplayerPlugin.shadowEffectDepth = 0;
            Assert(plugin.sentWorldPackets.Count == 0, "e2e.shadow_depth_zero_packets");

            // 4. Real local non-shadow projectile: terminal tile hit emits ONCE; follow-up DieInAir & HandleDestruction suppressed!
            Projectile realProj = new Projectile
            {
                Owner = localPlayer,
                hitEffects = gunPool,
                specRigidbody = new SpeculativeRigidbody { Velocity = new UnityEngine.Vector2(12f, 0f) },
                PossibleSourceGun = customGun
            };
            realProj.SetInstanceIdForTest(503);
            EtgMultiplayerPlugin.CompatProjectileImpactTilePostfix(realProj, cd, true);
            EtgMultiplayerPlugin.CompatProjectileImpactTilePostfix(realProj, cd, true);
            EtgMultiplayerPlugin.CompatProjectileDieInAirPrefix(realProj, false, false);
            EtgMultiplayerPlugin.CompatProjectileDestructionPrefix(realProj);
            Assert(plugin.sentWorldPackets.Count == 1, "e2e.real_terminal_tile_emits_once");

            // 5. Remote receiver replays pure visual VFX inside shadowEffectDepth > 0 with ZERO combat/explosion calls
            byte[] packet = plugin.sentWorldPackets[0];
            plugin.mySlot = 2; // act as peer 2 receiving peer 1's packet
            plugin.testPeersBySlot[1] = new Peer { assignedSlot = 1, originBinding = 9001u };
            Assert(plugin.TestReceive(packet), "e2e.receiver.accepts_first");
            Assert(!plugin.TestReceive(packet), "e2e.receiver.blocks_duplicate_replay");
            Assert(gunPool.TileHorizontalCalls == 1, "e2e.receiver.tile_horizontal_played_once");
            Assert(gunPool.SawShadowDepthDuringPlayback, "e2e.receiver.playback_protected_by_shadow_depth");
            Assert(EtgMultiplayerPlugin.TestShadowEffectDepth == 0 && plugin.TestReplayDepth == 0,
                "e2e.receiver.depths_restored_to_zero");
            Assert(Projectile.ForbiddenCombatCalls == 0 && plugin.testDamageCalls == 0 && plugin.testExplosionCalls == 0,
                "e2e.receiver.zero_damage_zero_explosion");

            // 6. Exception safety: if VFX playback throws, shadowEffectDepth & replayDepth STILL unwind cleanly
            gunPool.ThrowDuringPlayback = true;
            CompatProjectileImpactVfxEvent throwEv = SampleEvent(CompatProjectileImpactVfxKind.TileHorizontal, 0, 99u, 999u);
            byte[] throwPacket = CompatProjectileImpactVfxWire.Build(ref throwEv, 255);
            bool threw = false;
            try { plugin.TestReceive(throwPacket); }
            catch (InvalidOperationException) { threw = true; }
            gunPool.ThrowDuringPlayback = false;
            Assert(threw, "e2e.exception_propagates_in_test");
            Assert(EtgMultiplayerPlugin.TestShadowEffectDepth == 0 && plugin.TestReplayDepth == 0,
                "e2e.exception_still_unwinds_depths");

            // 7. Midair death VFX visual replay uses SpawnManager.SpawnVFX under shadowEffectDepth
            CompatProjectileImpactVfxEvent airEv = SampleEvent(CompatProjectileImpactVfxKind.DieInAir, 0, 100u, 1000u);
            byte[] airPacket = CompatProjectileImpactVfxWire.Build(ref airEv, 255);
            Assert(plugin.TestReceive(airPacket), "e2e.receiver.die_in_air_accepted");
            Assert(SpawnManager.SpawnVfxCalls == 1 && SpawnManager.SawShadowDepthDuringSpawn,
                "e2e.receiver.die_in_air_visual_spawned_under_shadow_depth");
            Assert(Projectile.ForbiddenCombatCalls == 0, "e2e.receiver.die_in_air_zero_combat_calls");
        }

        public static int Main(string[] args)
        {
            TestWireRoundTripAndZeroAllocWrite();
            TestWireNegativeControls();
            TestStrictDedupeStateMachine();
            TestShadowAndDepthGuards();
            TestEndToEndCaptureAndVisualOnlyReplay();

            Console.WriteLine("CLR_TESTS_SUMMARY passed=" + passed + " failed=" + failed);
            return failed == 0 ? 0 : 1;
        }
    }
}
