using System;
using System.Collections.Generic;
using System.Reflection;

#pragma warning disable 0067, 0649, 0414

namespace __TEST_NAMESPACE__
{
    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float xValue, float yValue)
        {
            x = xValue;
            y = yValue;
        }
    }

    public struct Position
    {
        public Vector2 UnitPosition;
        public Position(Vector2 position) { UnitPosition = position; }
    }

    public class Transform
    {
        public Vector2 position;
    }

    public class Component
    {
        public GameObject gameObject;
        public Transform transform;
    }

    public class GameObject
    {
        public Transform transform = new Transform();

        public GameObject(string name) { }

        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.gameObject = this;
            component.transform = transform;
            return component;
        }
    }

    public enum CollisionLayer { PlayerHitBox, PlayerCollider, LowObstacle, HighObstacle }

    public static class CollisionMask
    {
        public static int LayerToMask(params CollisionLayer[] layers)
        {
            int mask = 0;
            foreach (CollisionLayer layer in layers) mask |= 1 << (int)layer;
            return mask;
        }
    }

    public class PixelCollider
    {
        public enum PixelColliderGeneration { Manual }

        public CollisionLayer CollisionLayer;
        public PixelColliderGeneration ColliderGenerationMode;
        public int CollisionLayerIgnoreOverride;
        public int ManualWidth;
        public int ManualHeight;
        public int ManualOffsetX;
        public int ManualOffsetY;
        public bool Enabled;
    }

    public delegate void PreCollision(SpeculativeRigidbody mine, SpeculativeRigidbody other);

    public class SpeculativeRigidbody : Component
    {
        public static int initializeCalls, reinitializeCalls, regenerateCalls, positionWrites;
        private Position position;
        private bool initialized;
        public bool enabled = true;
        public bool CollideWithOthers;
        public bool CollideWithTileMap;
        public List<PixelCollider> PixelColliders;
        public Vector2 Velocity;
        public event PreCollision OnPreRigidbodyCollision;
        public PixelCollider PrimaryPixelCollider { get { return PixelColliders[0]; } }
        public Position Position { get { return position; } set { positionWrites++; position = value; } }
        public void Initialize()
        {
            initializeCalls++;
            if (initialized) return;
            initialized = true;
            position = new Position(transform.position);
        }
        public void ForceRegenerate() { regenerateCalls++; }
        public void Reinitialize() { reinitializeCalls++; position = new Position(transform.position); }
    }

    public class Peer
    {
        public bool hasPos;
        public int floor;
        public float lastPacketTime;
        public Vector2 netPos;
        public Vector2 velocity;
        public RoomHandler room;
    }

    public class PlayerVitals
    {
        public Vector2 hitboxSize;
        public Vector2 hitboxOffset;
        public int flags;
        public float health;
        public float armor;
    }

    public class RoomHandler
    {
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
    }

    public class PlayerController { public RoomHandler CurrentRoom; }

    public class GameManager
    {
        public static readonly GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer;
    }

    public class AIActor
    {
        public RoomHandler room;
        public SpeculativeRigidbody OverrideTarget;
        public int visits;
        public RoomHandler GetAbsoluteParentRoom() { return room; }
    }

    public class EnemyState
    {
        public AIActor actor;
        public int floor;
    }

    public static class Time
    {
        public static float unscaledTime;
    }

    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient;
        private bool hosting = true;
        private int hostFloorCounter = 1;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies =
            new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<AIActor, SpeculativeRigidbody> networkEnemyTargets =
            new Dictionary<AIActor, SpeculativeRigidbody>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private float targetSelectionTimer;
        private int targetUpdates, roomResolutions;

        // __PRODUCTION_FIELDS__

        private bool LocalVitalsReady() { return true; }
        private bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null; }
        private RoomHandler ResolveRemoteRoom(Peer peer) { roomResolutions++; return peer.room; }
        private void ClearRemoteTargets() { remoteTargetBodies.Clear(); }
        private void RemoteKickablePreCollision(SpeculativeRigidbody mine, SpeculativeRigidbody other) { }
        private void UpdateNetworkEnemyTarget(AIActor actor) { targetUpdates++; actor.visits++; }
        private void RemoveRemoteTarget(int slot) { remoteTargetBodies.Remove(slot); }

        // __PRODUCTION_MEMBERS__

        private static EtgMultiplayerPlugin Setup(int peerCount)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            for (int slot = 1; slot <= peerCount; slot++)
            {
                plugin.remotePlayers.Add(slot, new Peer { hasPos = true, floor = 1, lastPacketTime = 0f,
                    netPos = new Vector2(slot, slot), velocity = new Vector2(1f, -1f) });
                plugin.playerVitals.Add(slot, new PlayerVitals { hitboxSize = new Vector2(1f, 2f),
                    hitboxOffset = new Vector2(0f, 0.5f), health = 3f });
            }
            Time.unscaledTime = 0f;
            GameManager.Instance.PrimaryPlayer = null;
            return plugin;
        }

        public static long MeasureAllocations(int peerCount, int iterations)
        {
            EtgMultiplayerPlugin plugin = Setup(peerCount);
            for (int index = 0; index < 64; index++) plugin.TickRemoteTargets(0.001f);
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int index = 0; index < iterations; index++) plugin.TickRemoteTargets(0.001f);
            return allocated() - before;
        }

        public static int[] MeasureWork(int iterations, bool moving)
        {
            EtgMultiplayerPlugin plugin = Setup(3);
            RoomHandler same = new RoomHandler(), neighbor = new RoomHandler();
            same.connectedRooms.Add(neighbor);
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = same };
            foreach (Peer peer in plugin.remotePlayers.Values) peer.room = same;
            for (int roomIndex = 0; roomIndex < 6; roomIndex++)
            {
                RoomHandler room = roomIndex == 0 ? same : (roomIndex == 1 ? neighbor : new RoomHandler());
                for (int actorIndex = 0; actorIndex < 20; actorIndex++)
                    plugin.enemyStates.Add(plugin.enemyStates.Count, new EnemyState { floor = 1, actor = new AIActor { room = room } });
            }
            plugin.TickRemoteTargets(0.25f);
            plugin.targetUpdates = plugin.roomResolutions = 0;
            SpeculativeRigidbody.initializeCalls = SpeculativeRigidbody.reinitializeCalls = 0;
            SpeculativeRigidbody.regenerateCalls = SpeculativeRigidbody.positionWrites = 0;
            for (int index = 0; index < iterations; index++)
            {
                if (moving)
                    foreach (Peer peer in plugin.remotePlayers.Values) peer.netPos = new Vector2(index + 4, peer.netPos.y);
                plugin.TickRemoteTargets(0.25f);
            }
            return new int[] { SpeculativeRigidbody.initializeCalls, SpeculativeRigidbody.reinitializeCalls,
                SpeculativeRigidbody.regenerateCalls, SpeculativeRigidbody.positionWrites, plugin.targetUpdates };
        }

        public static void VerifyMovementAndRoomRetirement()
        {
            EtgMultiplayerPlugin plugin = Setup(1);
            Peer peer = plugin.remotePlayers[1];
            RoomHandler same = new RoomHandler(), neighbor = new RoomHandler(), far = new RoomHandler();
            same.connectedRooms.Add(neighbor);
            neighbor.connectedRooms.Add(far);
            peer.room = same;
            AIActor nearActor = new AIActor { room = same }, adjacentActor = new AIActor { room = neighbor };
            AIActor departed = new AIActor { room = far }, nativeDecoy = new AIActor { room = far };
            AIActor staleFloor = new AIActor { room = same };
            foreach (AIActor actor in new AIActor[] { nearActor, adjacentActor, departed, nativeDecoy })
                plugin.enemyStates.Add(plugin.enemyStates.Count, new EnemyState { actor = actor, floor = 1 });
            plugin.enemyStates.Add(plugin.enemyStates.Count, new EnemyState { actor = staleFloor, floor = 0 });
            plugin.TickRemoteTargets(0.25f);
            SpeculativeRigidbody body = plugin.remoteTargetBodies[1];
            SpeculativeRigidbody decoy = new SpeculativeRigidbody();
            departed.OverrideTarget = body;
            nativeDecoy.OverrideTarget = decoy;
            plugin.networkEnemyTargets[departed] = body;
            plugin.networkEnemyTargets[nativeDecoy] = body;
            peer.netPos = new Vector2(7.25f, 9.125f);
            peer.velocity = new Vector2(-2f, 4f);
            PlayerVitals vitals = plugin.playerVitals[1];
            vitals.hitboxSize = new Vector2(1.5f, 0.5f);
            vitals.hitboxOffset = new Vector2(0.25f, 0.5f);
            vitals.flags = 2;
            plugin.TickRemoteTargets(0.25f);
            if (nearActor.visits != 2 || adjacentActor.visits != 2 || departed.visits != 0 || staleFloor.visits != 0
                || departed.OverrideTarget != null || nativeDecoy.OverrideTarget != decoy || plugin.networkEnemyTargets.Count != 0)
                throw new Exception("neighbor scope, old floor filter or owned-target release changed");
            if (!body.CollideWithOthers || body.CollideWithTileMap || body.PixelColliders[0].CollisionLayer != CollisionLayer.PlayerHitBox
                || body.PixelColliders[1].CollisionLayer != CollisionLayer.PlayerCollider || body.PixelColliders[1].Enabled
                || body.PrimaryPixelCollider.ManualWidth != 24 || body.PixelColliders[1].ManualHeight != 8
                || body.PixelColliders[1].ManualOffsetX != -8 || body.PrimaryPixelCollider.ManualOffsetY != 4
                || body.Position.UnitPosition.x != 7.25f || body.transform.position.y != 9.125f || body.Velocity.x != -2f)
                throw new Exception("proxy move, resized geometry, roll flag or collision/velocity semantics changed");
            peer.room = far;
            vitals.flags = 0;
            plugin.TickRemoteTargets(0.25f);
            if (!body.PixelColliders[1].Enabled || nearActor.visits != 2 || departed.visits != 1)
                throw new Exception("room scope or roll recovery did not follow the current peer");
        }

        public static void VerifyInvalidPeerRemoval()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            for (int slot = 1; slot <= 3; slot++)
            {
                plugin.remotePlayers.Add(slot, new Peer { hasPos = true, floor = 1, lastPacketTime = 0f,
                    netPos = new Vector2(slot, slot) });
                plugin.playerVitals.Add(slot, new PlayerVitals { hitboxSize = new Vector2(1f, 1f), health = 3f });
            }
            Time.unscaledTime = 0f;
            plugin.TickRemoteTargets(0.001f);
            if (plugin.remoteTargetBodies.Count != 3) throw new Exception("all eligible proxies should be created");
            plugin.remotePlayers[2].floor = 2;
            plugin.TickRemoteTargets(0.001f);
            if (plugin.remoteTargetBodies.ContainsKey(2) || plugin.remoteTargetBodies.Count != 2)
                throw new Exception("a peer on another floor should be retired");
            plugin.remotePlayers[1].hasPos = false;
            plugin.TickRemoteTargets(0.001f);
            if (plugin.remoteTargetBodies.ContainsKey(1) || plugin.remoteTargetBodies.Count != 1)
                throw new Exception("a peer without a current position should be retired");
        }
    }
}
