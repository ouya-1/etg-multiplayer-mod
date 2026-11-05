using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        {
            return new Vector2(left.x - right.x, left.y - right.y);
        }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        {
            x = horizontal; y = vertical; z = depth;
        }
    }

    public struct Bounds
    {
        public Vector2 center, extents;
        public Bounds(Vector2 center, Vector2 extents) { this.center = center; this.extents = extents; }
    }

    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }

    public static class Time
    {
        public static float unscaledTime;
    }

    public class Component
    {
        private readonly Dictionary<Type, object> attached = new Dictionary<Type, object>();
        public Transform transform = new Transform();
        public void Attach<T>(T value) where T : class { attached[typeof(T)] = value; }
        public T GetComponent<T>() where T : class
        {
            object value;
            return attached.TryGetValue(typeof(T), out value) ? value as T : null;
        }
    }

    public class Transform
    {
        public Vector3 position;
        public Vector3 localScale = new Vector3(1f, 1f, 1f);
        public Vector3 eulerAngles;
    }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    }

    public class RoomArea
    {
        public IntVector2 basePosition;
    }

    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
    }
}

public enum CoreDamageTypes
{
    None = 0,
    Void = 1,
    Magic = 2,
    Fire = 4,
    Ice = 8,
    Poison = 0x10,
    Water = 0x20,
    Electric = 0x40,
    SpecialBossDamage = 0x80
}

public enum DamageCategory
{
    Normal,
    DamageOverTime,
    Collision,
    Environment,
    BlackBullet,
    Unstoppable
}

public enum CollisionLayer
{
    PlayerHitBox,
    PlayerCollider,
    EnemyHitBox,
    EnemyCollider,
    Projectile,
    LowObstacle,
    HighObstacle,
    Pickup,
    BulletBlocker,
    EnemyBlocker,
    PlayerBlocker,
    MovingPlatform,
    BulletBreakable,
    BeamBlocker,
    TileBlocker,
    EnemyBulletBlocker,
    Trap
}

public class PixelCollider
{
    public enum PixelColliderGeneration
    {
        Manual,
        Tk2dPolygon,
        BagelCollider,
        Circle,
        Line
    }

    public bool Enabled = true;
    public CollisionLayer CollisionLayer;
    public int CollisionLayerCollidableOverride { get; set; }
    public int CollisionLayerIgnoreOverride { get; set; }
    public bool IsTrigger;
    public PixelColliderGeneration ColliderGenerationMode;
    public bool BagleUseFirstFrameOnly;
    public string SpecifyBagelFrame;
    public int BagelColliderNumber;
    public int ManualOffsetX;
    public int ManualOffsetY;
    public int ManualWidth;
    public int ManualHeight;
    public int ManualDiameter;
    public int ManualLeftX;
    public int ManualLeftY;
    public int ManualRightX;
    public int ManualRightY;
    public tk2dBaseSprite Sprite;
    public Vector2 UnitBottomLeft;
    public Vector2 UnitTopRight;

    public void Regenerate(Transform transform, bool allowRotation, bool allowScale)
    {
        float width = (float)ManualWidth / 16f;
        float height = (float)ManualHeight / 16f;
        if (ColliderGenerationMode == PixelColliderGeneration.Circle)
            width = height = (float)ManualDiameter / 16f;
        UnitBottomLeft = new Vector2(transform.position.x + (float)ManualOffsetX / 16f,
            transform.position.y + (float)ManualOffsetY / 16f);
        UnitTopRight = new Vector2(UnitBottomLeft.x + width, UnitBottomLeft.y + height);
    }

    public bool Overlaps(PixelCollider other)
    {
        return UnitBottomLeft.x < other.UnitTopRight.x && UnitTopRight.x > other.UnitBottomLeft.x
            && UnitBottomLeft.y < other.UnitTopRight.y && UnitTopRight.y > other.UnitBottomLeft.y;
    }

    public bool CanCollideWith(PixelCollider other)
    {
        if (!Enabled || !other.Enabled) return false;
        int self = 1 << (int)CollisionLayer;
        int target = 1 << (int)other.CollisionLayer;
        if ((self & other.CollisionLayerCollidableOverride) != self
            && (target & CollisionLayerCollidableOverride) != target)
        {
            int otherMask = LayerMask(other.CollisionLayer) & ~other.CollisionLayerIgnoreOverride;
            if ((otherMask & self) != self) return false;
            int selfMask = LayerMask(CollisionLayer) & ~CollisionLayerIgnoreOverride;
            if ((selfMask & target) != target) return false;
        }
        return true;
    }

    private static int LayerMask(CollisionLayer layer)
    {
        if (layer == CollisionLayer.PlayerHitBox) return 1 << 0 | 1 << 2 | 1 << 4 | 1 << 7 | 1 << 16;
        if (layer == CollisionLayer.Projectile) return 1 << 0 | 1 << 2 | 1 << 6 | 1 << 8 | 1 << 12 | 1 << 15;
        if (layer == CollisionLayer.BulletBlocker) return 1 << 4;
        return 0;
    }
}

public class MinorBreakable
{
}

public class SpeculativeRigidbody
{
    public MinorBreakable minorBreakable;
    public PixelCollider HitboxPixelCollider;
    public List<PixelCollider> PixelColliders = new List<PixelCollider>();
}

public class Projectile : Component
{
    public object Owner;
    public float ModifiedDamage;
    internal int m_healthHaverHitCount;
    public int NumberHealthHaversHit { get { return m_healthHaverHitCount; } }
    public bool IsBlackBullet;
    public bool ignoreDamageCaps;
    public CoreDamageTypes damageTypes;
    public int DieInAirCalls;
    internal bool m_hasPierced;
    internal bool m_hasImpactedEnemy;
    public bool ImmuneToBlanks;
    public bool ForcePlayerBlankable;
    public tk2dSprite sprite;
    public BulletScriptSettings BulletScriptSettings = new BulletScriptSettings();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();

    public void DieInAir() { DieInAirCalls++; }
}

public class PierceProjModifier : Component
{
    public enum BeastModeStatus
    {
        NOT_BEAST_MODE,
        BEAST_MODE_LEVEL_ONE
    }

    public int penetration = 1;
    public bool penetratesBreakables;
    public bool preventPenetrationOfActors;
    public BeastModeStatus BeastModeLevel;
}

public class BulletScriptSettings
{
    public bool surviveRigidbodyCollisions;
}

public class BounceProjModifier : Component
{
}

public class ChallengeModifier
{
}

public class FriendlyFireChallengeModifier : ChallengeModifier
{
    private void OnFirstBounce(BounceProjModifier mod, SpeculativeRigidbody otherRigidbody)
    {
    }
}

public class tk2dBaseSprite : Component
{
}

public class tk2dSprite : tk2dBaseSprite
{
    public Vector2 WorldCenter;
    public Bounds spriteBounds;
    public Bounds GetBounds() { return spriteBounds; }
}

public class tk2dSpriteAnimator
{
    public bool InvulnerabilityFrame;
    public bool QueryInvulnerabilityFrame() { return InvulnerabilityFrame; }
}

public class HealthHaver
{
    public bool IsPlayer;
    public bool IsVulnerable = true;
    public bool IsDead;
    public float Health = 10f;
    public float AppliedDamage;
    public CoreDamageTypes AppliedTypes;
    public DamageCategory AppliedCategory;
    public bool AppliedIgnoreDamageCaps;
    public PixelCollider AppliedHitPixelCollider;

    public void ApplyDamage(float damage, Vector2 direction, string sourceName,
        CoreDamageTypes damageTypes = CoreDamageTypes.None, DamageCategory damageCategory = DamageCategory.Normal,
        bool ignoreInvulnerabilityFrames = false, PixelCollider hitPixelCollider = null,
        bool ignoreDamageCaps = false)
    {
        if (!IsVulnerable || damage <= 0f) return;
        if (IsPlayer && !ignoreInvulnerabilityFrames) damage = Math.Min(damage, 0.5f);
        if (IsPlayer && damageCategory == DamageCategory.BlackBullet) damage = 1f;
        AppliedDamage = damage;
        AppliedTypes = damageTypes;
        AppliedCategory = damageCategory;
        AppliedIgnoreDamageCaps = ignoreDamageCaps;
        AppliedHitPixelCollider = hitPixelCollider;
        Health -= damage;
        if (Health <= 0f) IsDead = true;
    }
}

public class PlayerController
{
    public RoomHandler CurrentRoom;
    public HealthHaver healthHaver = new HealthHaver { IsPlayer = true };
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool IsGhost;
    public bool IsEthereal;
}

public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public float[] PierceDamageScaling = new float[] { 1f, 0.5f, 0.25f };
}

public class SilencerInstance
{
    public static void DestroyBulletsInRange(Vector2 centerPoint, float radius, bool destroysEnemyBullets,
        bool destroysPlayerBullets, PlayerController user = null, bool reflectsBullets = false,
        float? previousRadius = null, bool useCallback = false, Action<Projectile> callback = null)
    {
    }
}

namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public MethodInfo Method;
        public HarmonyMethod(MethodInfo method) { Method = method; }
    }

    public struct HarmonyPatchRecord
    {
        public MethodInfo Original;
        public HarmonyMethod Prefix;
        public HarmonyMethod Postfix;
    }

    public class Harmony
    {
        public readonly List<HarmonyPatchRecord> Records = new List<HarmonyPatchRecord>();

        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null, HarmonyMethod finalizer = null)
        {
            Records.Add(new HarmonyPatchRecord { Original = original, Prefix = prefix, Postfix = postfix });
        }
    }

    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot;
        }

        private struct PeerHandle
        {
            public int id;
        }

        private sealed class NetworkProjectile
        {
            public uint id;
            public Vector2 velocity;
        }

        private sealed class PlayerShotOwnerLease
        {
            public int slot;
        }

        private sealed class PlayerShot
        {
            public NetworkProjectile frame;
            public PlayerShotOwnerLease ownerLease;
            public tk2dSprite visual;
        }

        private sealed class ChallengeParticipant
        {
            public int Slot;
        }

        private sealed class ChallengeBinding
        {
            public ChallengeRoomGroup Group;
            public ChallengeModifier Modifier;
            public PlayerController[] Subscribers = new PlayerController[0];
        }

        private sealed class ChallengeRoomGroup
        {
            public RoomHandler Room;
            public uint Generation;
            public bool LocalActive;
            public bool ForceStopped;
            public readonly List<ChallengeParticipant> Participants = new List<ChallengeParticipant>();
        }

        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 168;

        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted;
        private bool IsClient;
        private bool hosting;
        private byte mySlot;
        private PeerHandle manualPeer;
        private readonly Dictionary<Projectile, PlayerShot> localPlayerShots =
            new Dictionary<Projectile, PlayerShot>();
        private readonly Dictionary<ulong, PlayerShot> teammateShots =
            new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups =
            new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<ChallengeModifier, ChallengeBinding> challengeModifierBindings =
            new Dictionary<ChallengeModifier, ChallengeBinding>();
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private readonly List<byte[]> broadcastPackets = new List<byte[]>();
        private PlayerController testLocal;
        private ChallengeRoomGroup testGroup;
        private ChallengeBinding testBinding;
        private FriendlyFireChallengeModifier testModifier;
        private static Projectile testShotPrefab;
        private static int checks;
        private static int scenarios;

        private static ChallengeRoomGroup ChallengeGroupFor(ChallengeModifier modifier)
        {
            ChallengeBinding binding;
            return Instance != null && Instance.challengeModifierBindings.TryGetValue(modifier, out binding)
                ? binding.Group : null;
        }

        private static int NetworkRoomKey(IntVector2 origin) { return origin.x; }

        private static ulong PlayerShotKey(int slot, uint id)
        {
            return ((ulong)(uint)slot << 32) | id;
        }

        private static Projectile ResolvePlayerShotPrefab(NetworkProjectile description)
        {
            return testShotPrefab;
        }

        private bool IsLivingLocalRoomOccupant(PlayerController player)
        {
            return player != null && !player.IsGhost
                && player.healthHaver != null && !player.healthHaver.IsDead;
        }

        private void SendWorldPacket(byte[] packet, PeerHandle target) { sentPackets.Add(packet); }

        private bool BroadcastWorldPacket(byte[] packet)
        {
            broadcastPackets.Add(packet);
            return true;
        }

        private void DestroyTeammateShot(ulong key, PlayerShot expected = null)
        {
            PlayerShot shot;
            if (!teammateShots.TryGetValue(key, out shot)) return;
            if (expected != null && !ReferenceEquals(expected, shot)) return;
            teammateShots.Remove(key);
            ChallengeFriendlyFireVisualEnded(key);
        }

        private void ResetFriendlyFireFixture(bool client, byte slot, int roomKey)
        {
            Instance = this;
            sessionStarted = true;
            IsClient = client;
            hosting = !client;
            mySlot = slot;
            manualPeer = new PeerHandle { id = 99 };
            localPlayerShots.Clear();
            teammateShots.Clear();
            endedTeammateShots.Clear();
            challengeRoomGroups.Clear();
            challengeModifierBindings.Clear();
            sentPackets.Clear();
            broadcastPackets.Clear();
            ClearChallengeFriendlyFire();
            Time.unscaledTime = 0f;
            testLocal = new PlayerController();
            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(roomKey, 0);
            testLocal.CurrentRoom = room;
            testLocal.specRigidbody.HitboxPixelCollider = new PixelCollider
            {
                CollisionLayer = CollisionLayer.PlayerHitBox,
                UnitBottomLeft = new Vector2(-0.1f, -0.1f),
                UnitTopRight = new Vector2(0.1f, 0.1f)
            };
            testShotPrefab = new Projectile();
            testShotPrefab.specRigidbody.PixelColliders.Add(new PixelCollider
            {
                ColliderGenerationMode = PixelCollider.PixelColliderGeneration.Manual,
                CollisionLayer = CollisionLayer.Projectile,
                ManualWidth = 3,
                ManualHeight = 3
            });
            testShotPrefab.specRigidbody.PixelColliders.Add(new PixelCollider
            {
                ColliderGenerationMode = PixelCollider.PixelColliderGeneration.Manual,
                CollisionLayer = CollisionLayer.BulletBlocker,
                ManualOffsetX = 160,
                ManualWidth = 3,
                ManualHeight = 3
            });
            GameManager.Instance = new GameManager { PrimaryPlayer = testLocal };
            testGroup = new ChallengeRoomGroup
            {
                Room = room, Generation = 7, LocalActive = true, ForceStopped = false
            };
            testGroup.Participants.Add(new ChallengeParticipant { Slot = slot });
            challengeRoomGroups.Add(roomKey, testGroup);
            testModifier = new FriendlyFireChallengeModifier();
            testBinding = new ChallengeBinding
            {
                Group = testGroup, Modifier = testModifier,
                Subscribers = new PlayerController[] { testLocal }
            };
            challengeModifierBindings.Add(testModifier, testBinding);
        }

        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new Exception(message);
        }

        private void AddGhost(int owner, uint id, Vector2 center, float radius)
        {
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = id, velocity = new Vector2(1f, 0f) },
                ownerLease = new PlayerShotOwnerLease { slot = owner },
                visual = new tk2dSprite
                {
                    WorldCenter = center,
                    spriteBounds = new Bounds(Vector2.zero, new Vector2(radius, radius))
                }
            };
            shot.visual.transform.position = new Vector3(center.x, center.y, 0f);
            teammateShots[PlayerShotKey(owner, id)] = shot;
        }

        private static TestResult RunTest(string name, Action action)
        {
            scenarios++;
            try
            {
                action();
                return new TestResult { name = name, passed = true };
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL " + name + ": " + error.Message);
                return new TestResult { name = name, passed = false, error = error.Message };
            }
        }

        private struct TestResult
        {
            public string name;
            public bool passed;
            public string error;
        }

        private static List<TestResult> TestCases()
        {
            return new List<TestResult>
            {
                RunTest("wire", TestWire),
                RunTest("player-damage", TestPlayerDamage),
                RunTest("first-bounce-arm", TestFirstBounceArm),
                RunTest("client-arm-claim", TestClientArmClaim),
                RunTest("host-arbitration", TestHostArbitration),
                RunTest("survive-two-victims-queued", TestSurviveTwoVictimsQueued),
                RunTest("owner-stop", TestOwnerStop),
                RunTest("victim-damage", TestVictimDamage),
                RunTest("late-claim-after-0x78", TestLateClaimAfterVisualEnd),
                RunTest("host-owner-visual-ended-late-claim", TestHostOwnerVisualEndedLateClaim),
                RunTest("owner-blank-capture", TestOwnerBlankCapture),
                RunTest("pierce-survival", TestPierceSurvival),
                RunTest("owner-visual-ended-pierce-advance", TestOwnerVisualEndedPierceAdvance),
                RunTest("blank-stop", TestBlank),
                RunTest("install", TestInstall)
            };
        }

        private static void TestWire()
        {
            ChallengeFriendlyFireWire.Event value = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 123,
                Generation = 44, ShotId = 9, Damage = 7.5f,
                Flags = ChallengeFriendlyFireWire.BlackBullet | ChallengeFriendlyFireWire.IgnoreDamageCaps,
                DamageTypes = (byte)CoreDamageTypes.Fire, HitIndex = 3
            };
            byte[] packet = ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, value);
            ChallengeFriendlyFireWire.Event parsed;
            Check(packet.Length == 32, "E4 packet length changed");
            Check(ChallengeFriendlyFireWire.IsComplete(packet, 0x4D475445, ProtocolRevision),
                "E4 shape was rejected");
            Check(ChallengeFriendlyFireWire.TryRead(packet, out parsed),
                "valid E4 packet rejected");
            Check(parsed.OwnerSlot == 2 && parsed.Kind == ChallengeFriendlyFireWire.Arm
                && parsed.Room == 123 && parsed.Generation == 44 && parsed.ShotId == 9
                && Math.Abs(parsed.Damage - 7.5f) < 0.0001f
                && parsed.VictimSlot == 0
                && parsed.Flags == (ChallengeFriendlyFireWire.BlackBullet
                    | ChallengeFriendlyFireWire.IgnoreDamageCaps)
                && parsed.DamageTypes == (byte)CoreDamageTypes.Fire
                && parsed.HitIndex == 3, "wire fields changed");
            byte[] bad = (byte[])packet.Clone(); bad[31] = 1;
            Check(!ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "reserved byte accepted");
            bad = (byte[])packet.Clone(); bad[7] = (byte)(ProtocolRevision + 1);
            Check(!ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision),
                "revision mismatch accepted");
            bad = (byte[])packet.Clone(); bad[6] = 0;
            Check(ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision)
                && !ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "kind validation moved outside the handler");
            bad = (byte[])packet.Clone(); Array.Copy(BitConverter.GetBytes(1f), 0, bad, 20, 4); bad[6] = ChallengeFriendlyFireWire.Claim;
            Check(ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision),
                "shape validation consumed payload semantics");
            Check(!ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "claim with damage accepted");
            bad = (byte[])packet.Clone(); bad[6] = ChallengeFriendlyFireWire.Stop;
            Array.Clear(bad, 20, 4);
            Check(ChallengeFriendlyFireWire.TryRead(bad, out parsed)
                && parsed.Kind == ChallengeFriendlyFireWire.Stop && parsed.Damage == 0f,
                "zero-damage stop was rejected");
        }

        private static void TestPlayerDamage()
        {
            Check(Math.Abs(ChallengeFriendlyFireRules.PlayerHitDamage(4f, false, 2,
                new float[] { 1f, 0.5f }) - 4f) < 0.0001f,
                "unpierced shot was scaled");
            Check(Math.Abs(ChallengeFriendlyFireRules.PlayerHitDamage(4f, true, 2,
                new float[] { 1f, 0.5f }) - 2f) < 0.0001f,
                "native pierce scaling missing");
            HealthHaver health = new HealthHaver { IsPlayer = true, Health = 10f };
            health.ApplyDamage(9f, Vector2.zero, "test", CoreDamageTypes.Fire, DamageCategory.Normal);
            Check(Math.Abs(health.AppliedDamage - 0.5f) < 0.0001f
                && Math.Abs(health.Health - 9.5f) < 0.0001f, "player PVP cap was bypassed");
            health = new HealthHaver { IsPlayer = true, Health = 10f };
            health.ApplyDamage(9f, Vector2.zero, "test", CoreDamageTypes.Fire, DamageCategory.BlackBullet);
            Check(Math.Abs(health.AppliedDamage - 1f) < 0.0001f
                && Math.Abs(health.Health - 9f) < 0.0001f, "black bullet player rule changed");
        }

        private static void TestFirstBounceArm()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 10);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 6.5f,
                damageTypes = CoreDamageTypes.Fire,
                ignoreDamageCaps = true
            };
            projectile.m_healthHaverHitCount = 2;
            projectile.m_hasPierced = true;
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 55 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            BounceProjModifier bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            Check(plugin.sentPackets.Count == 1, "first bounce did not emit one arm packet");
            Check(plugin.challengeFriendlyFireArmed.Count == 1, "first bounce did not bind the exact shot");
            ChallengeFriendlyFireWire.Event parsed;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out parsed),
                "arm packet is not a valid E4 message");
            Check(parsed.Kind == ChallengeFriendlyFireWire.Arm && parsed.OwnerSlot == 1
                && parsed.Room == 10 && parsed.Generation == 7 && parsed.ShotId == 55
                && Math.Abs(parsed.Damage - 3.25f) < 0.0001f
                && (parsed.Flags & ChallengeFriendlyFireWire.IgnoreDamageCaps) != 0,
                "arm did not use the player branch damage");
            Time.unscaledTime = 0.3f;
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 2, "live armed shot was not replayed");
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[1], out parsed)
                && parsed.Kind == ChallengeFriendlyFireWire.Arm
                && parsed.ShotId == 55, "arm replay lost the shot identity");
        }

        private static void TestClientArmClaim()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 20);
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 20,
                Generation = 7, ShotId = 77, Damage = 3f
            };
            plugin.testGroup.LocalActive = false;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm));
            Check(plugin.challengeFriendlyFireArmed.Count == 0,
                "inactive group arm was accepted");
            plugin.testGroup.LocalActive = true;
            plugin.testLocal.healthHaver.IsVulnerable = false;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm));
            Check(plugin.challengeFriendlyFireArmed.Count == 1,
                "non-victim participant did not remember the armed shot");
            plugin.testLocal.healthHaver.IsVulnerable = true;
            PixelCollider mainCollider = EtgMultiplayerPlugin.testShotPrefab.specRigidbody.PixelColliders[0];
            PixelCollider auxiliaryCollider = EtgMultiplayerPlugin.testShotPrefab.specRigidbody.PixelColliders[1];
            mainCollider.ManualOffsetX = 160;
            auxiliaryCollider.ManualOffsetX = 0;
            plugin.AddGhost(2, 77, Vector2.zero, 10f);
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 0,
                "non-projectile auxiliary hitbox caused damage");
            foreach (ChallengeFriendlyFireArmedShot armed in plugin.challengeFriendlyFireArmed.Values)
                armed.ContactColliders = null;
            mainCollider.ManualOffsetX = 0;
            auxiliaryCollider.ManualOffsetX = 160;
            plugin.AddGhost(2, 77, new Vector2(2f, 0f), 10f);
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 0,
                "visual bounds were used instead of the prefab collider");
            plugin.AddGhost(2, 77, Vector2.zero, 10f);
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 1, "prefab collider contact did not claim");
            ChallengeFriendlyFireWire.Event claim;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out claim)
                && claim.Kind == ChallengeFriendlyFireWire.Claim
                && claim.OwnerSlot == 2 && claim.ShotId == 77, "claim did not preserve shot identity");
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm));
            Time.unscaledTime += 5f;
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 1,
                "duplicate arm cleared the reliable claim latch");

            plugin.ResetFriendlyFireFixture(true, 1, 20);
            arm.Room = 21;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm));
            Check(plugin.challengeFriendlyFireArmed.Count == 0, "other-room arm was accepted");
        }

        private static void TestHostArbitration()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 30);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 30,
                Generation = 7, ShotId = 5, Damage = 9f
            };
            Peer ownerPeer = new Peer { assignedSlot = 2 };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            Check(plugin.broadcastPackets.Count == 1, "host did not relay the armed shot");
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Claim, Room = 30,
                Generation = 7, ShotId = 5
            };
            Peer claimant = new Peer { assignedSlot = 1 };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), claimant);
            Check(plugin.broadcastPackets.Count == 2, "host did not arbitrate the first claim");
            ChallengeFriendlyFireWire.Event hit;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[1], out hit)
                && hit.Kind == ChallengeFriendlyFireWire.Hit && hit.VictimSlot == 1
                && hit.OwnerSlot == 2 && hit.ShotId == 5, "host hit did not carry victim identity");
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            Check(plugin.broadcastPackets.Count == 2,
                "arm after the terminal result re-armed the shot");
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), claimant);
            Check(plugin.broadcastPackets.Count == 2, "duplicate claim produced a second hit");
        }

        private static void TestSurviveTwoVictimsQueued()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 33);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 3 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 33,
                Generation = 7, ShotId = 6, Damage = 9f, Flags = ChallengeFriendlyFireWire.Survive
            };
            Peer ownerPeer = new Peer { assignedSlot = 2 };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            Peer firstVictim = new Peer { assignedSlot = 1 };
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Claim, Room = 33,
                Generation = 7, ShotId = 6
            };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), firstVictim);
            ChallengeFriendlyFireWire.Event firstHit;
            Check(plugin.broadcastPackets.Count == 2
                && ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[1], out firstHit)
                && firstHit.Kind == ChallengeFriendlyFireWire.Hit && firstHit.VictimSlot == 1,
                "first victim claim was not arbitrated");

            Peer secondVictim = new Peer { assignedSlot = 3 };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), secondVictim);
            arm.HitIndex = 1;
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            bool secondHit = false;
            for (int index = 2; index < plugin.broadcastPackets.Count; index++)
            {
                ChallengeFriendlyFireWire.Event value;
                if (ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[index], out value)
                    && value.Kind == ChallengeFriendlyFireWire.Hit && value.VictimSlot == 3)
                {
                    secondHit = true;
                    break;
                }
            }
            Check(secondHit, "second victim was not hit after owner Arm N+1");
        }

        private static void TestOwnerStop()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 40);
            Projectile projectile = new Projectile { Owner = plugin.testLocal };
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 9 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Arm, Room = 40,
                Generation = 7, ShotId = 9, Damage = 9f
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            plugin.AddGhost(1, 9, Vector2.zero, 0.1f);
            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(projectile.DieInAirCalls == 1, "owner source projectile was not stopped");
            Check(!plugin.teammateShots.ContainsKey(PlayerShotKey(1, 9))
                && plugin.endedTeammateShots.Contains(PlayerShotKey(1, 9)),
                "owner did not close the same-shot ghost");
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(projectile.DieInAirCalls == 1, "duplicate hit stopped the owner shot twice");
        }

        private static void TestVictimDamage()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 2, 50);
            plugin.AddGhost(1, 11, Vector2.zero, 0.1f);
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Arm, Room = 50,
                Generation = 7, ShotId = 11, Damage = 9f,
                Flags = ChallengeFriendlyFireWire.IgnoreDamageCaps,
                DamageTypes = (byte)CoreDamageTypes.Fire
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(Math.Abs(plugin.testLocal.healthHaver.AppliedDamage - 0.5f) < 0.0001f
                && Math.Abs(plugin.testLocal.healthHaver.Health - 9.5f) < 0.0001f,
                "victim did not apply native player PVP damage");
            Check(plugin.testLocal.healthHaver.AppliedTypes == CoreDamageTypes.Fire,
                "victim lost native damage types");
            Check(plugin.testLocal.healthHaver.AppliedIgnoreDamageCaps
                && ReferenceEquals(plugin.testLocal.healthHaver.AppliedHitPixelCollider,
                    plugin.testLocal.specRigidbody.HitboxPixelCollider),
                "victim lost native damage-call arguments");
            Check(!plugin.teammateShots.ContainsKey(PlayerShotKey(1, 11))
                && plugin.endedTeammateShots.Contains(PlayerShotKey(1, 11)),
                "victim did not close the same-shot ghost");

            plugin.ResetFriendlyFireFixture(true, 2, 50);
            arm.Kind = ChallengeFriendlyFireWire.Arm;
            arm.Damage = 9f;
            arm.Flags = ChallengeFriendlyFireWire.IgnoreDamageCaps;
            plugin.ChallengeFriendlyFireRemember(arm);
            plugin.AddGhost(1, 11, Vector2.zero, 0.1f);
            plugin.endedTeammateShots.Add(PlayerShotKey(1, 11));
            plugin.DestroyTeammateShot(PlayerShotKey(1, 11));
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(Math.Abs(plugin.testLocal.healthHaver.AppliedDamage - 0.5f) < 0.0001f
                && Math.Abs(plugin.testLocal.healthHaver.Health - 9.5f) < 0.0001f,
                "late hit was lost after the local 0x78 end");
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(Math.Abs(plugin.testLocal.healthHaver.Health - 9.5f) < 0.0001f,
                "duplicate hit applied victim damage twice");
        }

        private static void TestBlank()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 60);
            plugin.AddGhost(2, 12, Vector2.zero, 0.1f);
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 60,
                Generation = 7, ShotId = 12, Damage = 2f
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPrefix(Vector2.zero, 1f, true);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPostfix(Vector2.zero, 1f, true);
            ChallengeFriendlyFireWire.Event blank;
            Check(plugin.sentPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out blank)
                && blank.Kind == ChallengeFriendlyFireWire.Blank
                && plugin.teammateShots.Count == 1 && plugin.challengeFriendlyFireArmed.Count == 1,
                "client blank did not request host arbitration");

            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.ResetFriendlyFireFixture(false, 0, 60);
            host.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            host.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            host.ChallengeFriendlyFireRemember(arm);
            host.AddGhost(2, 12, Vector2.zero, 0.1f);
            host.HandleClientChallengeFriendlyFirePacket(plugin.sentPackets[0],
                new Peer { assignedSlot = 1 });
            ChallengeFriendlyFireWire.Event stop;
            Check(host.broadcastPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(host.broadcastPackets[0], out stop)
                && stop.Kind == ChallengeFriendlyFireWire.Stop
                && host.teammateShots.Count == 0,
                "host did not arbitrate blank into a stop");

            EtgMultiplayerPlugin owner = new EtgMultiplayerPlugin();
            owner.ResetFriendlyFireFixture(true, 2, 60);
            Projectile projectile = new Projectile { Owner = owner.testLocal };
            owner.localPlayerShots[projectile] = new PlayerShot
            {
                frame = new NetworkProjectile { id = 12 },
                ownerLease = new PlayerShotOwnerLease { slot = 2 }
            };
            owner.ChallengeFriendlyFireRemember(arm);
            owner.HandleChallengeFriendlyFirePacket(host.broadcastPackets[0]);
            Check(projectile.DieInAirCalls == 1, "stop did not end the owner projectile");
            Check(owner.testLocal.healthHaver.AppliedDamage == 0f,
                "stop applied victim damage");
            owner.HandleChallengeFriendlyFirePacket(host.broadcastPackets[0]);
            Check(projectile.DieInAirCalls == 1, "duplicate stop ended the owner projectile twice");

            plugin.ResetFriendlyFireFixture(true, 1, 60);
            plugin.AddGhost(2, 12, Vector2.zero, 0.1f);
            plugin.ChallengeFriendlyFireRemember(arm);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPostfix(Vector2.zero, 1f, false);
            Check(plugin.sentPackets.Count == 0 && plugin.challengeFriendlyFireArmed.Count == 1
                && plugin.teammateShots.Count == 1, "non-enemy blank requested a stop");
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPrefix(Vector2.zero, 1f, true, false, true);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPostfix(Vector2.zero, 1f, true);
            Check(plugin.sentPackets.Count == 0 && plugin.challengeFriendlyFireArmed.Count == 1
                && plugin.teammateShots.Count == 1, "reflected player bullet blank requested a stop or cleared ghost");
        }

        private static void TestLateClaimAfterVisualEnd()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 31);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 31,
                Generation = 7, ShotId = 5, Damage = 4f
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            plugin.AddGhost(2, 5, Vector2.zero, 0.1f);
            plugin.DestroyTeammateShot(PlayerShotKey(2, 5));
            Check(plugin.challengeFriendlyFireArmed.ContainsKey(PlayerShotKey(2, 5)),
                "0x78 removed arbitration metadata");
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Claim, Room = 31,
                Generation = 7, ShotId = 5
            };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim),
                new Peer { assignedSlot = 1 });
            ChallengeFriendlyFireWire.Event hit;
            Check(plugin.broadcastPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[0], out hit)
                && hit.Kind == ChallengeFriendlyFireWire.Hit && hit.VictimSlot == 1,
                "late claim after 0x78 was dropped");
        }

        private static void TestHostOwnerVisualEndedLateClaim()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 32);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 0, Kind = ChallengeFriendlyFireWire.Arm, Room = 32,
                Generation = 7, ShotId = 5, Damage = 4f
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            ulong key = PlayerShotKey(0, 5);
            plugin.ChallengeFriendlyFireVisualEnded(key);
            plugin.TickChallengeFriendlyFire(0.02f);
            Check(plugin.challengeFriendlyFireArmed.ContainsKey(key),
                "host-owner visual end removed arbitration before late claim");
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 0, Kind = ChallengeFriendlyFireWire.Claim, Room = 32,
                Generation = 7, ShotId = 5
            };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim),
                new Peer { assignedSlot = 1 });
            ChallengeFriendlyFireWire.Event hit;
            Check(plugin.broadcastPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[0], out hit)
                && hit.Kind == ChallengeFriendlyFireWire.Hit && hit.VictimSlot == 1
                && hit.OwnerSlot == 0 && hit.ShotId == 5,
                "host-owner late claim was not arbitrated after visual end");
        }

        private static void TestOwnerBlankCapture()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 61);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ForcePlayerBlankable = true,
                sprite = new tk2dSprite()
            };
            projectile.sprite.WorldCenter = Vector2.zero;
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 13 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Arm, Room = 61,
                Generation = 7, ShotId = 13, Damage = 2f
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            foreach (ChallengeFriendlyFireArmedShot armed in plugin.challengeFriendlyFireArmed.Values)
                armed.SourceProjectile = projectile;
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPrefix(Vector2.zero, 1f, true);
            plugin.localPlayerShots.Remove(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPostfix(Vector2.zero, 1f, true);
            ChallengeFriendlyFireWire.Event blank;
            Check(plugin.sentPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out blank)
                && blank.Kind == ChallengeFriendlyFireWire.Blank
                && blank.ShotId == 13, "owner blank was not captured before DieInAir");
        }

        private static void TestPierceSurvival()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 70);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 8f,
                damageTypes = CoreDamageTypes.Fire
            };
            PierceProjModifier pierce = new PierceProjModifier { penetration = 1 };
            projectile.Attach(pierce);
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 21 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            BounceProjModifier bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            ChallengeFriendlyFireWire.Event arm;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out arm)
                && (arm.Flags & ChallengeFriendlyFireWire.Survive) != 0,
                "pierce shot was not armed as survivable");
            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(projectile.m_hasImpactedEnemy, "impacted-enemy flag was not set");
            Check(projectile.DieInAirCalls == 0 && pierce.penetration == 0
                && projectile.m_hasPierced && projectile.m_healthHaverHitCount == 1,
                "native pierce state was not advanced");
            ChallengeFriendlyFireWire.Event next;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[1], out next)
                && next.HitIndex == 1 && (next.Flags & ChallengeFriendlyFireWire.Survive) == 0,
                "next hit did not carry the consumed pierce state");
            hit = next;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(projectile.DieInAirCalls == 1 && projectile.m_healthHaverHitCount == 2,
                "spent pierce shot did not die on the next hit");

            plugin.ResetFriendlyFireFixture(true, 1, 71);
            projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 8f,
                damageTypes = CoreDamageTypes.Fire
            };
            projectile.BulletScriptSettings.surviveRigidbodyCollisions = true;
            shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 22 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out arm);
            hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[1], out next);
            Check(projectile.DieInAirCalls == 0 && projectile.m_healthHaverHitCount == 1
                && next.HitIndex == 1 && (next.Flags & ChallengeFriendlyFireWire.Survive) != 0,
                "surviveRigidbodyCollisions was not preserved");
        }

        private static void TestOwnerVisualEndedPierceAdvance()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 72);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 8f,
                damageTypes = CoreDamageTypes.Fire
            };
            PierceProjModifier pierce = new PierceProjModifier { penetration = 2 };
            projectile.Attach(pierce);
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 23 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            BounceProjModifier bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            ChallengeFriendlyFireWire.Event arm;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out arm)
                && (arm.Flags & ChallengeFriendlyFireWire.Survive) != 0,
                "initial survivable arm missing");
            ulong key = PlayerShotKey(1, 23);
            plugin.ChallengeFriendlyFireVisualEnded(key);
            plugin.localPlayerShots.Remove(projectile);

            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            ChallengeFriendlyFireWire.Event next = new ChallengeFriendlyFireWire.Event();
            Check(plugin.sentPackets.Count == 3
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[2], out next)
                && next.Kind == ChallengeFriendlyFireWire.Arm && next.HitIndex == 1
                && Math.Abs(next.Damage - 8f) < 0.0001f
                && (next.Flags & ChallengeFriendlyFireWire.Survive) != 0,
                "visual-ended owner did not emit scaled next arm");

            hit = next;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(plugin.sentPackets.Count == 4
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[3], out next)
                && next.Kind == ChallengeFriendlyFireWire.Arm && next.HitIndex == 2
                && Math.Abs(next.Damage - 4f) < 0.0001f
                && (next.Flags & ChallengeFriendlyFireWire.Survive) == 0,
                "second hit did not emit terminal next arm");

            hit = next;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(plugin.sentPackets.Count == 4 && !plugin.challengeFriendlyFireArmed.ContainsKey(key),
                "terminal hit kept owner arbitration alive");
        }

        private static void TestInstall()
        {
            Harmony harmony = new Harmony();
            EtgMultiplayerPlugin.InstallRoomChallengeFriendlyFireHooks(harmony);
            Check(harmony.Records.Count == 2, "friendly-fire hook count changed");
            Check(harmony.Records[0].Original.Name == "OnFirstBounce"
                && harmony.Records[0].Postfix.Method.Name == "ChallengeFriendlyFireFirstBouncePostfix",
                "first-bounce hook target changed");
            Check(harmony.Records[1].Original.Name == "DestroyBulletsInRange"
                && harmony.Records[1].Prefix.Method.Name == "ChallengeFriendlyFireBlankPrefix"
                && harmony.Records[1].Postfix.Method.Name == "ChallengeFriendlyFireBlankPostfix",
                "blank hook target changed");
        }

        public static int Main()
        {
            List<TestResult> results = TestCases();
            bool pass = true;
            for (int index = 0; index < results.Count; index++)
                if (!results[index].passed) pass = false;
            Console.WriteLine("CHALLENGE_FRIENDLY_FIRE scenarios=" + scenarios
                + " checks=" + checks + " status=" + (pass ? "PASS" : "FAIL"));
            return pass ? 0 : 1;
        }
    }
}
