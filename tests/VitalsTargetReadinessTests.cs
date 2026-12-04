using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static float Distance(Vector2 left, Vector2 right) { return (float)Math.Sqrt((left - right).sqrMagnitude); }
        public Vector2 XY() { return this; }
    }
    public class Transform { public Vector2 position; }
    public class GameObject
    {
        public bool activeInHierarchy = true;
        public bool destroyed;
        public Transform transform = new Transform();
        public static implicit operator bool(GameObject value) { return value != null; }
    }
    public static class Object { public static void Destroy(GameObject value) { value.destroyed = true; } }
    public static class Time { public static float unscaledTime = 10; }
}
namespace Dungeonator { public class RoomHandler { public string GetRoomName() { return "fixture"; } } }
public enum ColliderType { Ground, HitBox }
public enum CollisionLayer { EnemyCollider }
public class PixelCollider { public Vector2 UnitCenter; }
public partial class SpeculativeRigidbody
{
    public bool enabled = true, m_initialized = true, CollideWithOthers = true;
    public GameObject gameObject = new GameObject();
    public PixelCollider PrimaryPixelCollider = new PixelCollider(), GroundPixelCollider, HitboxPixelCollider = new PixelCollider();
    public Vector2 UnitCenter { get { return PrimaryPixelCollider.UnitCenter; } }
}
public class BraveBehaviour { public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
public class HealthHaver
{
    public bool IsDead, IsBoss;
    public float GetCurrentHealth() { return IsDead ? 0 : 3; }
}
public class TargetBehaviorBase { }
public class TargetPlayerBehavior : TargetBehaviorBase { public bool ObjectPermanence = true; }
public class BehaviorSpeculator
{
    public bool enabled = true;
    public PlayerController PlayerTarget;
    public List<TargetBehaviorBase> TargetBehaviors = new List<TargetBehaviorBase>();
}
public partial class AIActor : BraveBehaviour
{
    public GameObject gameObject = new GameObject(), LosPoint;
    public bool enabled = true, CanTargetPlayers = true, CanTargetEnemies, IsGone, SuppressTargetSwitch, HasBeenEngaged;
    public object CompanionOwner;
    public string name = "fixture", EnemyGuid = "fixture";
    public HealthHaver healthHaver = new HealthHaver();
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public SpeculativeRigidbody OverrideTarget;
    public RoomHandler room = new RoomHandler();
    private Func<SpeculativeRigidbody, bool> m_rigidbodyExcluder;
    public RoomHandler GetAbsoluteParentRoom() { return room; }
}
public class PlayerController : BraveBehaviour
{
    public bool IsStealthed;
    public HealthHaver healthHaver = new HealthHaver();
    public RoomHandler CurrentRoom;
}
public class GameManager { public static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer = new PlayerController(); }
public class RaycastResult
{
    public SpeculativeRigidbody SpeculativeRigidbody;
    public static readonly ResultPool Pool = new ResultPool();
    public class ResultPool { public void Free(ref RaycastResult result) { result = null; } }
}
public static class CollisionMask { public static int GetComplexEnemyVisibilityMask(bool players, bool enemies) { return players ? 1 : 2; } }
public class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public int calls;
    public Vector2 origin, direction;
    public float distance;
    public bool hit = true;
    public SpeculativeRigidbody target;
    public bool Raycast(Vector2 start, Vector2 delta, float length, out RaycastResult result,
        bool collideWithTiles, bool collideWithRigidbodies, int mask, CollisionLayer? layer, bool collideWithTriggers,
        Func<SpeculativeRigidbody, bool> excluder, SpeculativeRigidbody source)
    {
        calls++; origin = start; direction = delta; distance = length;
        result = new RaycastResult { SpeculativeRigidbody = hit ? target : null };
        return hit;
    }
}
namespace EtgMultiplayer
{
    public class Peer { public bool hasPos = true, remoteStealthed; public int floor = 1; public float lastPacketTime = 10; public RoomHandler room; }
    public class PlayerVitals { public int flags; public float health = 3, armor; }
    public partial class EtgMultiplayerPlugin
    {
        private int hostFloorCounter = 1;
        private bool canEngage = true;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<AIActor, SpeculativeRigidbody> networkEnemyTargets = new Dictionary<AIActor, SpeculativeRigidbody>();
        private readonly HashSet<AIActor> targetDropLogged = new HashSet<AIActor>();
        private readonly HashSet<RoomHandler> targetSelectionRooms = new HashSet<RoomHandler>();
        private float targetSelectionTimer;
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
        private bool CanEngageNetworkRoom(RoomHandler room) { return canEngage; }
        private bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null && !player.healthHaver.IsDead; }
        private void LogBoth(string text) { }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++; if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        }
        private static EtgMultiplayerPlugin Setup(out AIActor actor, out SpeculativeRigidbody target)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            actor = new AIActor();
            actor.behaviorSpeculator.PlayerTarget = new PlayerController();
            target = new SpeculativeRigidbody();
            target.PrimaryPixelCollider.UnitCenter = new Vector2(3, 4);
            target.HitboxPixelCollider.UnitCenter = new Vector2(120, 160);
            plugin.remoteTargetBodies[1] = target;
            plugin.remotePlayers[1] = new Peer { room = actor.room };
            plugin.playerVitals[1] = new PlayerVitals();
            GameManager.Instance.PrimaryPlayer = new PlayerController();
            PhysicsEngine.Instance.calls = 0; PhysicsEngine.Instance.hit = true; PhysicsEngine.Instance.target = target;
            return plugin;
        }
        private static void Readiness()
        {
            string[] reasons = { "actor-disabled", "actor-inactive", "ai-disabled", "body-missing", "body-disabled", "body-uninitialized" };
            foreach (string reason in reasons)
            {
                foreach (bool foreign in new[] { false, true })
                {
                    AIActor actor; SpeculativeRigidbody target;
                    EtgMultiplayerPlugin plugin = Setup(out actor, out target);
                    plugin.UpdateNetworkEnemyTarget(actor);
                    SpeculativeRigidbody native = new SpeculativeRigidbody();
                    if (foreign) actor.OverrideTarget = native;
                    SpeculativeRigidbody body = actor.specRigidbody;
                    if (reason == "actor-disabled") actor.enabled = false;
                    if (reason == "actor-inactive") actor.gameObject.activeInHierarchy = false;
                    if (reason == "ai-disabled") actor.behaviorSpeculator.enabled = false;
                    if (reason == "body-missing") actor.specRigidbody = null;
                    if (reason == "body-disabled") body.enabled = false;
                    if (reason == "body-uninitialized") body.m_initialized = false;
                    PhysicsEngine.Instance.calls = 0;
                    plugin.UpdateNetworkEnemyTarget(actor);
                    Check(PhysicsEngine.Instance.calls == 0, reason + " skips LOS");
                    Check(!plugin.networkEnemyTargets.ContainsKey(actor), reason + " releases owned tracking");
                    Check(actor.OverrideTarget == (foreign ? native : null), reason + (foreign ? " preserves native override" : " clears owned override"));
                    actor.enabled = true; actor.gameObject.activeInHierarchy = true; actor.behaviorSpeculator.enabled = true;
                    actor.specRigidbody = body; body.enabled = true; body.m_initialized = true;
                    if (foreign) actor.OverrideTarget = null;
                    plugin.UpdateNetworkEnemyTarget(actor);
                    Check(actor.OverrideTarget == target && PhysicsEngine.Instance.calls == 1, reason + " restored native selection");
                }
            }
        }
        private static void Gone()
        {
            foreach (string reason in new[] { "eligible", "stealth", "downed", "stale", "floor", "room", "disabled", "inactive", "uninitialized" })
            {
                AIActor actor; SpeculativeRigidbody target;
                EtgMultiplayerPlugin plugin = Setup(out actor, out target);
                plugin.UpdateNetworkEnemyTarget(actor);
                actor.IsGone = true;
                SpeculativeRigidbody alternative = new SpeculativeRigidbody();
                alternative.HitboxPixelCollider.UnitCenter = new Vector2(1, 0);
                plugin.remoteTargetBodies[2] = alternative; plugin.remotePlayers[2] = new Peer { room = actor.room };
                plugin.playerVitals[2] = new PlayerVitals(); PhysicsEngine.Instance.target = alternative;
                if (reason == "stealth") plugin.remotePlayers[1].remoteStealthed = true;
                if (reason == "downed") plugin.playerVitals[1].flags = 1;
                if (reason == "stale") plugin.remotePlayers[1].lastPacketTime = 0;
                if (reason == "floor") plugin.remotePlayers[1].floor = 2;
                if (reason == "room") plugin.remotePlayers[1].room = new RoomHandler();
                if (reason == "disabled") target.enabled = false;
                if (reason == "inactive") target.gameObject.activeInHierarchy = false;
                if (reason == "uninitialized") target.m_initialized = false;
                PhysicsEngine.Instance.calls = 0;
                plugin.UpdateNetworkEnemyTarget(actor);
                Check(PhysicsEngine.Instance.calls == 0 && actor.OverrideTarget == (reason == "eligible" ? target : null),
                    reason == "eligible" ? "gone retains eligible previous without LOS" : "gone rejects " + reason + " and does not switch");
            }
            AIActor fresh; SpeculativeRigidbody bodyTarget;
            EtgMultiplayerPlugin freshPlugin = Setup(out fresh, out bodyTarget);
            fresh.IsGone = true;
            freshPlugin.UpdateNetworkEnemyTarget(fresh);
            Check(fresh.OverrideTarget == null && PhysicsEngine.Instance.calls == 0 && !freshPlugin.networkEnemyTargets.ContainsKey(fresh),
                "gone without previous cannot acquire");
        }
        private static void NativeSight()
        {
            AIActor actor; SpeculativeRigidbody target;
            EtgMultiplayerPlugin plugin = Setup(out actor, out target);
            actor.specRigidbody.PrimaryPixelCollider.UnitCenter = new Vector2(20, 30);
            actor.specRigidbody.HitboxPixelCollider.UnitCenter = new Vector2(40, 50);
            plugin.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == target && PhysicsEngine.Instance.distance > 60, "long distance follows native LOS");
            Check(PhysicsEngine.Instance.origin.x == 20 && PhysicsEngine.Instance.origin.y == 30, "native fallback uses primary center");
            Check(PhysicsEngine.Instance.direction.x == 100 && PhysicsEngine.Instance.direction.y == 130, "native endpoint uses hitbox center");
            actor.LosPoint = new GameObject(); actor.LosPoint.transform.position = new Vector2(-100, -200);
            plugin.UpdateNetworkEnemyTarget(actor);
            Check(PhysicsEngine.Instance.origin.x == -100 && PhysicsEngine.Instance.direction.y == 360, "native LosPoint takes precedence without range clamp");
            PhysicsEngine.Instance.hit = false; plugin.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == null, "native occlusion rejects candidate");
            PhysicsEngine.Instance.hit = true; target.HitboxPixelCollider = null;
            plugin.UpdateNetworkEnemyTarget(actor);
            Check(actor.OverrideTarget == target && PhysicsEngine.Instance.direction.x == 103, "native target center falls back to primary collider");
            foreach (string reason in new[] { "disabled", "inactive", "uninitialized" })
            {
                plugin = Setup(out actor, out target);
                if (reason == "disabled") target.enabled = false;
                if (reason == "inactive") target.gameObject.activeInHierarchy = false;
                if (reason == "uninitialized") target.m_initialized = false;
                plugin.UpdateNetworkEnemyTarget(actor);
                Check(actor.OverrideTarget == null && PhysicsEngine.Instance.calls == 0, "remote-" + reason + " cannot be acquired");
            }
        }
        private static void AuthorityAndCleanup()
        {
            foreach (string reason in new[] { "stealth", "downed", "dead", "stale", "floor", "room" })
            {
                AIActor actor; SpeculativeRigidbody target;
                EtgMultiplayerPlugin plugin = Setup(out actor, out target);
                plugin.UpdateNetworkEnemyTarget(actor);
                if (reason == "stealth") plugin.remotePlayers[1].remoteStealthed = true;
                if (reason == "downed") plugin.playerVitals[1].flags = 1;
                if (reason == "dead") plugin.playerVitals[1].health = 0;
                if (reason == "stale") plugin.remotePlayers[1].lastPacketTime = 0;
                if (reason == "floor") plugin.remotePlayers[1].floor = 2;
                if (reason == "room") plugin.remotePlayers[1].room = new RoomHandler();
                PhysicsEngine.Instance.calls = 0;
                plugin.UpdateNetworkEnemyTarget(actor);
                Check(PhysicsEngine.Instance.calls == 0 && actor.OverrideTarget == null && !plugin.networkEnemyTargets.ContainsKey(actor),
                    "ordinary-" + reason + " skips LOS and releases target");
            }
            foreach (string reason in new[] { "no-players", "targets-enemies", "companion", "missing-health", "dead", "room-not-admitted", "gone", "remove", "teardown" })
            {
                foreach (bool foreign in new[] { false, true })
                {
                    AIActor actor; SpeculativeRigidbody target;
                    EtgMultiplayerPlugin plugin = Setup(out actor, out target);
                    plugin.UpdateNetworkEnemyTarget(actor);
                    SpeculativeRigidbody native = new SpeculativeRigidbody();
                    PlayerController nativePlayer = actor.behaviorSpeculator.PlayerTarget;
                    if (foreign) actor.OverrideTarget = native;
                    if (reason == "no-players") actor.CanTargetPlayers = false;
                    if (reason == "targets-enemies") actor.CanTargetEnemies = true;
                    if (reason == "companion") actor.CompanionOwner = new object();
                    if (reason == "missing-health") actor.healthHaver = null;
                    if (reason == "dead") actor.healthHaver.IsDead = true;
                    if (reason == "room-not-admitted") plugin.canEngage = false;
                    if (reason == "gone") { actor.IsGone = true; plugin.remotePlayers[1].remoteStealthed = true; }
                    PhysicsEngine.Instance.calls = 0;
                    if (reason == "remove") plugin.RemoveRemoteTarget(1);
                    else if (reason == "teardown") plugin.ClearRemoteTargets();
                    else plugin.UpdateNetworkEnemyTarget(actor);
                    Check(actor.OverrideTarget == (foreign ? native : null) && PhysicsEngine.Instance.calls == 0,
                        reason + (foreign ? " preserves native override" : " clears owned override"));
                    Check(actor.behaviorSpeculator.PlayerTarget == nativePlayer && !native.gameObject.destroyed,
                        reason + " preserves native target object");
                    if (reason == "remove" || reason == "teardown")
                        Check(target.gameObject.destroyed && !target.enabled && !target.CollideWithOthers
                            && plugin.networkEnemyTargets.Count == 0 && plugin.remoteTargetBodies.Count == 0,
                            reason + " retires only remote proxy");
                }
            }
            AIActor active; SpeculativeRigidbody remote;
            EtgMultiplayerPlugin selection = Setup(out active, out remote);
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            local.CurrentRoom = active.room;
            local.specRigidbody.HitboxPixelCollider.UnitCenter = new Vector2(1, 1);
            selection.UpdateNetworkEnemyTarget(active);
            Check(active.OverrideTarget == null && PhysicsEngine.Instance.calls == 0, "closer living local wins");
            local.IsStealthed = true; selection.UpdateNetworkEnemyTarget(active);
            Check(active.OverrideTarget == remote, "stealthed local does not displace visible remote");
            local.IsStealthed = false; local.healthHaver.IsDead = true; selection.UpdateNetworkEnemyTarget(active);
            Check(active.OverrideTarget == remote, "dead local does not displace living remote");
            selection = Setup(out active, out remote);
            selection.playerVitals[1].health = 0; selection.playerVitals[1].armor = 1;
            selection.UpdateNetworkEnemyTarget(active);
            Check(active.OverrideTarget == remote, "armor-only remote remains eligible");
        }
        public static int Main()
        {
            Readiness(); Gone(); NativeSight(); AuthorityAndCleanup();
            Console.WriteLine("VITALS-TARGET checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
