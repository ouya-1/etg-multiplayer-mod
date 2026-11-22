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
        public bool enabled = true;
        public bool CollideWithOthers;
        public bool CollideWithTileMap;
        public List<PixelCollider> PixelColliders;
        public Vector2 Velocity;
        public event PreCollision OnPreRigidbodyCollision;
        public PixelCollider PrimaryPixelCollider { get { return PixelColliders[0]; } }
        public void Initialize() { }
        public void ForceRegenerate() { }
        public void Reinitialize() { }
    }

    public class Peer
    {
        public bool hasPos;
        public int floor;
        public float lastPacketTime;
        public Vector2 netPos;
        public Vector2 velocity;
    }

    public class PlayerVitals
    {
        public Vector2 hitboxSize;
        public Vector2 hitboxOffset;
        public int flags;
        public float health;
        public float armor;
    }

    public class AIActor { }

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

        // __PRODUCTION_FIELDS__

        private bool LocalVitalsReady() { return true; }
        private void ClearRemoteTargets() { remoteTargetBodies.Clear(); }
        private void RemoteKickablePreCollision(SpeculativeRigidbody mine, SpeculativeRigidbody other) { }
        private void UpdateNetworkEnemyTarget(AIActor actor) { }
        private void RemoveRemoteTarget(int slot) { remoteTargetBodies.Remove(slot); }

        // __PRODUCTION_MEMBERS__

        public static long MeasureAllocations(int peerCount, int iterations)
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
            for (int index = 0; index < 64; index++) plugin.TickRemoteTargets(0.001f);
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int index = 0; index < iterations; index++) plugin.TickRemoteTargets(0.001f);
            return allocated() - before;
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
