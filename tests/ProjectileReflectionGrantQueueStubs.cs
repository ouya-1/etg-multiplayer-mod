using System;
using System.Collections.Generic;
using UnityEngine;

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
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
    }
    public class GameObject { public bool activeInHierarchy = true; }
    public class Transform { public Vector3 position, eulerAngles; }
    public static class Time { public static float unscaledTime = 10; }
    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
    }
}
public class GameActor : UnityEngine.Object
{
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public sealed class AIActor : GameActor { }
public sealed class PlayerController : GameActor { }
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public sealed class SpeculativeRigidbody : UnityEngine.Object
{
    public bool enabled = true;
    public Vector2 Velocity = new Vector2(10, 0);
}
public sealed class Projectile : UnityEngine.Object
{
    private bool active = true;
    public int suspensions;
    public bool enabled
    {
        get { return active; }
        set { if (active && !value) suspensions++; active = value; }
    }
    public readonly GameObject gameObject = new GameObject();
    public readonly Transform transform = new Transform();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly ProjectileData baseData = new ProjectileData();
    public readonly tk2dSprite sprite = new tk2dSprite();
    public readonly tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public GameActor Owner;
    public SpeculativeRigidbody Shooter;
    public Vector2 Direction = new Vector2(1, 0), LastVelocity = new Vector2(10, 0);
    public float Speed = 10, AdditionalScaleMultiplier = 1;
    public CoreDamageTypes damageTypes;
    public bool collidesWithPlayer = true, collidesWithEnemies, collidesWithProjectiles, IsBlackBullet;
    public T[] GetComponents<T>() { return new T[0]; }
}
public sealed class ProjectileData { public float damage = 17; }
public sealed class tk2dSprite { public Vector3 scale = Vector3.one; public int spriteId = 2; }
public sealed class tk2dSpriteAnimator { public float OverrideTimeScale = -1; }
public sealed class AgunimReflectProjectile
{
    public int[] NumBounces;
    public float[] SpeedIncreases, AnimSpeedMultipliers, BossReflectSpreads, PlayerReflectFriction, BossReflectFriction;
}
public enum CoreDamageTypes { None }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient, sessionStarted = true, TransportReady = true;
        private bool localSessionLeftNatively, gameOverRequested, settlementFinalized, ClientRecoveryBlocked;
        private uint sessionEpoch = 1, binding = 7, currentEnvelopeBinding, projectileSequence = 9;
        private int hostFloorCounter = 1, myFloor = 1;
        private byte mySlot;
        private const int MaxPeers = 3;
        private const float PeerTimeout = 10;
        private Guid wireSessionId = Guid.NewGuid(), incarnation = Guid.NewGuid();
        private Guid branch = Guid.NewGuid(), participantId = Guid.NewGuid();
        private PeerHandle manualPeer;
        private readonly Readiness recoveryReadiness = new Readiness();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Queue<byte[]> sentPackets = new Queue<byte[]>();
        private NativeReflectionCallerScope nativeReflectionCaller;
        private sealed class NativeReflectionCallerScope { }
        private sealed class ClientReflectionPending { }
        private sealed class PendingReflectionLeaseQuery { }
        private sealed class Readiness { public bool AllowGameplayRequest() { return true; } }
        private sealed class Peer
        {
            public PeerHandle handle;
            public Guid participantId, incarnationId;
            public uint originBinding, connectionGeneration;
            public byte assignedSlot;
            public int loadedFloor = 1;
            public float lastRx;
            public bool recoveryRequired, transportRecoveryPending, contentVerified = true;
        }
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private sealed class NetworkProjectile { public Projectile projectile; }
        private uint LocalOriginBinding() { return binding; }
        private Guid EnsureLocalIncarnation() { return incarnation; }
        private Guid CurrentBranchId() { return branch; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void LogBoth(string text) { }
        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer;
            return null;
        }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (ReferenceEquals(pair.Value.actor, actor)) { id = pair.Key; return true; }
            id = 0; return false;
        }
        private bool RemoteIdentityAdmitted(int slot, uint generation, Peer peer)
        { throw new InvalidOperationException("Client identity is outside host queue fixture."); }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle handle)
        { sentPackets.Enqueue((byte[])packet.Clone()); return SendResult.Sent; }
        private void ApplyPendingProjectileReflectionSnapshots(ReflectionTransportPeer peer) { }
        private void QueueProjectileReflectionLeaseQueries(ReflectionTransportPeer peer, float now) { }
        private void PublishProjectileReflectionSnapshots(ProjectileReflectionMessageDelivery channel,
            Dictionary<uint, ulong> published) { }
        private bool HandleProjectileReflectionSnapshot(ReflectionTransportPeer peer, ProjectileReflectionReplicaState snapshot)
        { throw new InvalidOperationException("Replica snapshot is outside host queue fixture."); }
        private bool HandleProjectileReflectionLeaseLookup(ReflectionTransportPeer peer, ProjectileReflectionMessage message)
        { return false; }
        private bool HandleInboundProjectileReflectionClient(ReflectionTransportPeer peer, ProjectileReflectionMessage message)
        { return false; }
        private void RetryClientReflectionReports(ReflectionTransportPeer peer, float now) { }
        private void ReadHostProjectile(NetworkProjectile state) { }
    }
}
