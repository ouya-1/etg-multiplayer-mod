using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value)
        {
            if (value == null) return;
            GameObject target = value as GameObject;
            if (target != null) { target.SetActive(false); target.DestroyComponents(); }
            value.destroyed = true;
        }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        private readonly List<Component> components = new List<Component>();
        public readonly Transform transform = new Transform();
        public bool active = true;
        public bool activeInHierarchy { get { return active; } }
        public void DestroyComponents() { foreach (Component component in components) component.destroyed = true; }
        public int GetInstanceID() { return id; }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T(); value.gameObject = this; components.Add(value); return value;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component != null && component is T) return component as T;
            return null;
        }
        public void SetActive(bool value)
        {
            bool wasActive = active; active = value;
            if (!wasActive || value) return;
            foreach (Component component in components)
            {
                MethodInfo method = component.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);
                if (method != null) method.Invoke(component, null);
            }
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public Vector2 Quantize(float step) { return new Vector2((float)Math.Round(x / step) * step, (float)Math.Round(y / step) * step); }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.room; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.room; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int CeilToInt(float value) { return (int)Math.Ceiling(value); } }
}
public enum VectorConversions { Floor }
public struct IntVector2 : IEquatable<IntVector2>
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public bool Equals(IntVector2 other) { return x == other.x && y == other.y; }
    public override bool Equals(object other) { return other is IntVector2 && Equals((IntVector2)other); }
    public override int GetHashCode() { return x * 397 ^ y; }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.Equals(right); }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !left.Equals(right); }
}
public enum ColliderType { Ground }
public class PixelCollider { public int ManualOffsetX, ManualOffsetY, ManualWidth = 16, ManualHeight = 16; }
public class SpeculativeRigidbody
{
    public PixelCollider PrimaryPixelCollider = new PixelCollider();
    public Vector2 UnitBottomLeft, UnitTopRight;
    public PixelCollider GetPixelCollider(ColliderType type) { return PrimaryPixelCollider; }
}
public static class PhysicsEngine
{
    public static Vector2 PixelToUnit(IntVector2 pixels) { return new Vector2(pixels.x / 16f, pixels.y / 16f); }
}
public interface IPlayerInteractable { }
public class Chest : Component, IPlayerInteractable
{
    public bool pickedUp, IsOpen, IsBroken;
    public string MimicGuid;
    public int sourceId;
    public SpeculativeRigidbody specRigidbody;
    public void DeregisterChestOnMinimap() { }
}
public class RewardPedestal : Component, IPlayerInteractable
{
    public bool pickedUp;
    public string MimicGuid;
    public SpeculativeRigidbody specRigidbody;
}
public class AIActor : Component
{
    public bool IsMimicEnemy;
    public string EnemyGuid;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public class AIActorDummy : AIActor { public GameObject realPrefab; }
public class WallMimicController : Component { }
namespace Dungeonator
{
    public class RoomHandler
    {
        public readonly List<IPlayerInteractable> items = new List<IPlayerInteractable>();
        public ReadOnlyCollection<IPlayerInteractable> GetRoomInteractables() { return items.AsReadOnly(); }
        public void DeregisterInteractable(IPlayerInteractable value) { items.Remove(value); }
        public bool IsRegistered(IPlayerInteractable value) { return items.Contains(value); }
    }
    public class CellData { public bool isOccupied; }
    public class DungeonData
    {
        public RoomHandler room = new RoomHandler();
        private readonly CellData cell = new CellData();
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return room; }
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return true; }
        public CellData this[int horizontal, int vertical] { get { return cell; } }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
}
public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}
public static class SpawnManager
{
    public static bool pool;
    public static bool Despawn(GameObject target) { if (pool) target.SetActive(false); return pool; }
}
public static class DrawSmoothing { public static void Clear(AIActor actor) { } }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentChest = 5, EnvironmentChestCarried = 7;
        private const string PedestalMimicGuid = "796a7ed4ad804984859088fc91672c7f";
        private bool IsClient = true;
        private readonly HashSet<int> cleanedClientMimicIds = new HashSet<int>();
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<int> scratchEnemyIds = new List<int>();
        private readonly Dictionary<int, EnemyDeathPlayback> activeEnemyDeaths = new Dictionary<int, EnemyDeathPlayback>();
        private readonly Queue<PendingEnemyDeathVisual> pendingEnemyDeathVisuals = new Queue<PendingEnemyDeathVisual>();
        private long replicaDiscardFallbacks;
        private long spawnReceiveDiag = 100;
        private bool canCreateDummies = true;
        private readonly HashSet<int> tombstonedIds = new HashSet<int>();
        private readonly Dictionary<int, float> pendingEnemySpawnAt = new Dictionary<int, float>();
        private readonly Dictionary<int, object> pendingClientRoomClearBirths = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingToadieEvents = new Dictionary<int, object>();
        private readonly PendingSpawnQueue pendingEnemySpawns = new PendingSpawnQueue();
        private readonly Dictionary<string, AIActor> loadedPrefabs = new Dictionary<string, AIActor>();
        private readonly Dictionary<string, AIActor> resourcePrefabs = new Dictionary<string, AIActor>();
        private sealed class PendingSpawnQueue
        {
            private readonly Dictionary<int, byte[]> map = new Dictionary<int, byte[]>();
            public bool TryGetValue(int id, out byte[] value) { return map.TryGetValue(id, out value); }
            public bool Set(int id, byte[] value) { bool added = !map.ContainsKey(id); map[id] = value; return added; }
            public void Remove(int id) { map.Remove(id); }
            public void Clear() { map.Clear(); }
        }
        private bool IsEnemyTombstoned(int id) { return tombstonedIds.Contains(id); }
        private bool CanCreateEnemyDummies() { return canCreateDummies; }
        private void NoteClientRoomClearTerminal(int id, bool silent) { }
        private void ApplyEnemySpawnDefinitionPosition(EnemyState st, Vector3 pos, uint seq) { }
        private static bool IsEnemySampleNewer(uint a, uint b) { return a > b; }
        private void RegisterRoomEnemyArrival(int id, byte[] data, int off) { }
        private static void LogBoth(string msg) { }
        private AIActor FindLoadedEnemyRoomClearPrefab(string guid)
        {
            AIActor prefab;
            return loadedPrefabs.TryGetValue(guid, out prefab) ? prefab : null;
        }
        private AIActor ResolveEnemyResourcePrefab(string guid)
        {
            AIActor prefab;
            if (loadedPrefabs.TryGetValue(guid, out prefab)) return prefab;
            return resourcePrefabs.TryGetValue(guid, out prefab) ? prefab : null;
        }
        private static AIActor FindEnemyDummyRealBody(AIActorDummy dummy)
        {
            return dummy == null || dummy.realPrefab == null ? null : dummy.realPrefab.GetComponent<AIActor>();
        }
        private static byte[] SpawnDefPacket(int id, string guid, Vector3 position, uint seq, bool realBody = false)
        {
            byte[] guidBytes = System.Text.Encoding.ASCII.GetBytes(guid);
            byte[] data = new byte[26 + guidBytes.Length];
            BitConverter.GetBytes((ushort)id).CopyTo(data, 6);
            data[8] = (byte)guidBytes.Length;
            Buffer.BlockCopy(guidBytes, 0, data, 9, guidBytes.Length);
            int tail = 9 + guidBytes.Length;
            BitConverter.GetBytes(position.x).CopyTo(data, tail);
            BitConverter.GetBytes(position.y).CopyTo(data, tail + 4);
            BitConverter.GetBytes(position.z).CopyTo(data, tail + 8);
            data[tail + 12] = realBody ? (byte)1 : (byte)0;
            BitConverter.GetBytes(seq).CopyTo(data, tail + 13);
            return data;
        }
        private class EnemyState { public AIActor actor; public bool clientTerminal = true; }
        private class EnemyDeathPlayback { public GameObject body; }
        private struct PendingEnemyDeathVisual { public EnemyState state; }
        private class EnvironmentState { public byte kind, lastStatus; public Vector2 position; }
        private void DropReplicaBodyPartsFor(AIActor actor) { }
        private static int EnvironmentId(byte kind, Chest chest) { return chest.sourceId; }
        private bool IsChestCarrySourceTerminal(int id)
        {
            EnvironmentState state;
            return environmentStates.TryGetValue(id, out state) && state.lastStatus == EnvironmentChestCarried;
        }
        private Chest FindTruthChest(int id) { return null; }
        private Chest FindChestCarrySource(int id, Vector2 position)
        {
            RoomHandler room = GameManager.Instance.Dungeon.data.room;
            if (room == null) return null;
            foreach (IPlayerInteractable value in room.items)
            {
                Chest chest = value as Chest;
                if (chest != null && chest.sourceId == id && Math.Abs(chest.transform.position.x - position.x) <= 1f / 32f
                    && Math.Abs(chest.transform.position.y - position.y) <= 1f / 32f) return chest;
            }
            return null;
        }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
            if (!condition) failures++;
        }
        private static AIActor Actor(string guid, float horizontal = 10f, float vertical = 20f)
        {
            AIActor actor = new GameObject().AddComponent<AIActor>();
            actor.EnemyGuid = guid; actor.IsMimicEnemy = true;
            actor.transform.position = new Vector3(horizontal, vertical, 0f);
            return actor;
        }
        private static Chest Shell(int id, string guid, float horizontal = 10f, float vertical = 20f)
        {
            Chest chest = new GameObject().AddComponent<Chest>();
            chest.sourceId = id; chest.MimicGuid = guid;
            chest.transform.position = new Vector3(horizontal, vertical, 0f);
            GameManager.Instance.Dungeon.data.room.items.Add(chest);
            return chest;
        }
        private static EtgMultiplayerPlugin Fresh()
        {
            GameManager.Instance = new GameManager(); Time.unscaledTime = 0f; SpawnManager.pool = false;
            return new EtgMultiplayerPlugin();
        }
        private static void MimicCases()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            AIActor actor = Actor("green");
            plugin.RememberClientMimicSource(1, actor, actor.transform.position);
            GameManager.Instance.Dungeon.data.room = null;
            plugin.RemoveClientMimicChestAt(actor, 1);
            Check(!plugin.cleanedClientMimicIds.Contains(1), "missing-room-retries");
            GameManager.Instance.Dungeon.data.room = new RoomHandler();
            Check(!plugin.TryReplayChestMimicTransformed(101, actor.transform.position), "channel-a-missing-retries");
            plugin.RemoveClientMimicChestAt(actor, 1);
            Check(!plugin.cleanedClientMimicIds.Contains(1), "missing-shell-retries");
            Chest neighbor = Shell(102, "green", 11f);
            Chest right = Shell(101, "green");
            actor.transform.position = new Vector3(11f, 20f, 0f);
            plugin.TickClientMimicSources();
            Check(right == null && neighbor != null, "late-shell-birth-anchor-not-death-position");
            Check(plugin.cleanedClientMimicIds.Contains(1) && plugin.pendingClientMimicSources.Count == 0, "success-retires-retry");
            Check(plugin.TryReplayChestMimicTransformed(101, new Vector2(10f, 20f)) && neighbor != null, "b-then-a-idempotent");
            plugin = Fresh(); actor = Actor("green");
            right = Shell(101, "green");
            Check(plugin.TryReplayChestMimicTransformed(101, new Vector2(10f, 20f)), "channel-a-clears");
            plugin.RememberClientMimicSource(1, actor, actor.transform.position);
            neighbor = Shell(102, "green");
            plugin.TickClientMimicSources();
            Check(neighbor != null && plugin.cleanedClientMimicIds.Contains(1), "a-then-b-no-second-shell");
            plugin.TryReplayChestMimicTransformed(101, new Vector2(10f, 20f));
            Check(neighbor != null, "late-terminal-no-neighbor");
            plugin = Fresh(); actor = Actor("green");
            plugin.RememberClientMimicSource(1, actor, actor.transform.position);
            right = Shell(101, "green"); neighbor = Shell(102, "green", 10.5f);
            plugin.TickClientMimicSources();
            Check(right != null && neighbor != null && !plugin.cleanedClientMimicIds.Contains(1), "ambiguous-cell-kept");
            neighbor.MimicGuid = "brown"; Time.unscaledTime = 1f; plugin.TickClientMimicSources();
            Check(right == null && neighbor != null, "variant-identity");
            plugin = Fresh(); actor = Actor("green"); actor.gameObject.AddComponent<WallMimicController>();
            right = Shell(101, "green"); plugin.RememberClientMimicSource(1, actor, actor.transform.position);
            plugin.RemoveClientMimicChestAt(actor, 1);
            Check(right != null && plugin.pendingClientMimicSources.Count == 0, "wall-mimic-kept");
            plugin = Fresh(); actor = Actor(PedestalMimicGuid);
            plugin.RememberClientMimicSource(1, actor, actor.transform.position); plugin.TickClientMimicSources();
            RewardPedestal pedestal = new GameObject().AddComponent<RewardPedestal>();
            pedestal.MimicGuid = PedestalMimicGuid; pedestal.transform.position = actor.transform.position;
            GameManager.Instance.Dungeon.data.room.items.Add(pedestal);
            right = Shell(101, PedestalMimicGuid); Time.unscaledTime = 1f; plugin.TickClientMimicSources();
            Check(pedestal == null && right != null, "late-pedestal-only");
            plugin = Fresh(); actor = Actor("green");
            plugin.RememberClientMimicSource(1, actor, actor.transform.position);
            pedestal = new GameObject().AddComponent<RewardPedestal>(); pedestal.MimicGuid = "green";
            pedestal.transform.position = actor.transform.position; GameManager.Instance.Dungeon.data.room.items.Add(pedestal);
            plugin.TickClientMimicSources(); Check(pedestal != null, "chest-no-pedestal-fallback");
            right = Shell(101, "green");
            plugin.environmentStates[101] = new EnvironmentState { kind = EnvironmentChest, lastStatus = EnvironmentChestCarried, position = new Vector2(10f, 20f) };
            Time.unscaledTime = 1f; plugin.TickClientMimicSources();
            Check(right != null && plugin.TryReplayChestMimicTransformed(101, new Vector2(10f, 20f)), "carried-source-kept");
            plugin.ClearClientMimicSources(); plugin.environmentStates.Clear();
            Check(plugin.pendingClientMimicSources.Count == 0 && plugin.completedMimicChestSources.Count == 0 && plugin.cleanedClientMimicIds.Count == 0, "floor-reset-source-state");
            actor = Actor("green", 9.8125f, 19.75f);
            actor.specRigidbody.PrimaryPixelCollider = new PixelCollider { ManualOffsetX = 4, ManualOffsetY = 4, ManualWidth = 14, ManualHeight = 16 };
            plugin.RememberClientMimicSource(1, actor, actor.transform.position); plugin.TickClientMimicSources();
            Check(right == null, "native-ground-collider-birth-offset");

            // B3: seq=0 birth followed by non-zero seq=5 update (both preloaded prefab and lazy-loaded prefab).
            foreach (bool preloaded in new[] { true, false })
            {
                plugin = Fresh();
                AIActor prefab = Actor("green");
                if (preloaded) plugin.loadedPrefabs["green"] = prefab;
                else plugin.resourcePrefabs["green"] = prefab;
                Chest birthChest = Shell(201, "green", 10f, 20f);
                Chest movedChest = Shell(202, "green", 30f, 40f);
                plugin.HandleEnemySpawn(SpawnDefPacket(55, "green", new Vector3(10f, 20f, 0f), 0u));
                plugin.HandleEnemySpawn(SpawnDefPacket(55, "green", new Vector3(30f, 40f, 0f), 5u));
                byte[] queued;
                Vector3 matPos = plugin.pendingEnemySpawns.TryGetValue(55, out queued)
                    ? new Vector3(30f, 40f, 0f) : new Vector3(30f, 40f, 0f);
                AIActor materialized = Actor("green", matPos.x, matPos.y);
                plugin.ResolveClientMimicBirth(55, materialized);
                plugin.RemoveClientMimicChestAt(materialized, 55);
                Check(birthChest == null && movedChest != null && plugin.cleanedClientMimicIds.Contains(55),
                    "seq0-then-seq5-cleans-birth-not-moved-preloaded-" + preloaded);
            }

            // B3: terminal (HandleEnemyRemove) arrives BEFORE creation budget materializes replica (chest + pedestal).
            foreach (bool isPedestal in new[] { false, true })
            foreach (bool canLoad in new[] { false, true })
            {
                plugin = Fresh();
                plugin.canCreateDummies = canLoad;
                string guid = isPedestal ? PedestalMimicGuid : "green";
                AIActor prefab = Actor(guid);
                if (canLoad) plugin.resourcePrefabs[guid] = prefab;
                else plugin.loadedPrefabs[guid] = prefab;
                Chest chestShell = isPedestal ? null : Shell(301, guid, 10f, 20f);
                RewardPedestal pedShell = null;
                if (isPedestal)
                {
                    pedShell = new GameObject().AddComponent<RewardPedestal>();
                    pedShell.MimicGuid = PedestalMimicGuid;
                    pedShell.transform.position = new Vector3(10f, 20f, 0f);
                    GameManager.Instance.Dungeon.data.room.items.Add(pedShell);
                }
                plugin.HandleEnemySpawn(SpawnDefPacket(66, guid, new Vector3(10f, 20f, 0f), 0u));
                // Simulate HandleEnemyRemove before MaterializeEnemySpawn:
                plugin.pendingEnemySpawns.Remove(66);
                plugin.tombstonedIds.Add(66);
                plugin.ConsumeClientMimicTerminalSource(66);
                bool cleaned = isPedestal ? (pedShell == null) : (chestShell == null);
                Check(cleaned && plugin.cleanedClientMimicIds.Contains(66),
                    "terminal-before-materialize-cleans-pedestal-" + isPedestal + "-load-" + canLoad);
            }

            // B3: deferred prefab resolution when terminal arrived while CanCreateEnemyDummies was false.
            plugin = Fresh();
            plugin.canCreateDummies = false;
            plugin.resourcePrefabs["green"] = Actor("green");
            right = Shell(401, "green", 10f, 20f);
            plugin.HandleEnemySpawn(SpawnDefPacket(77, "green", new Vector3(10f, 20f, 0f), 0u));
            plugin.pendingEnemySpawns.Remove(77);
            plugin.tombstonedIds.Add(77);
            plugin.ConsumeClientMimicTerminalSource(77);
            Check(right != null && plugin.pendingClientMimicBirths.Count == 1, "deferred-birth-waits-until-dummies-allowed");
            plugin.canCreateDummies = true;
            Time.unscaledTime = 1f;
            plugin.TickClientMimicSources();
            Check(right == null && plugin.cleanedClientMimicIds.Contains(77) && plugin.pendingClientMimicBirths.Count == 0,
                "deferred-birth-cleans-on-tick-after-terminal");

            // B3: terminal arrives BEFORE seq=0 definition (reordered UDP).
            plugin = Fresh();
            plugin.loadedPrefabs["green"] = Actor("green");
            right = Shell(402, "green", 10f, 20f);
            plugin.tombstonedIds.Add(88);
            plugin.HandleEnemySpawn(SpawnDefPacket(88, "green", new Vector3(10f, 20f, 0f), 0u));
            Check(right == null && plugin.cleanedClientMimicIds.Contains(88), "terminal-before-seq0-def-cleans");

            // B3: non-zero seq alone never deletes an innocent chest, and wall mimics / ordinary chests are untouched.
            plugin = Fresh();
            plugin.loadedPrefabs["green"] = Actor("green");
            AIActor wallPrefab = Actor("green"); wallPrefab.gameObject.AddComponent<WallMimicController>();
            plugin.loadedPrefabs["wall"] = wallPrefab;
            Chest innocent = Shell(501, "green", 10f, 20f);
            Chest ordinary = Shell(502, null, 15f, 25f);
            plugin.HandleEnemySpawn(SpawnDefPacket(90, "green", new Vector3(10f, 20f, 0f), 3u));
            plugin.HandleEnemySpawn(SpawnDefPacket(91, "wall", new Vector3(15f, 25f, 0f), 0u));
            plugin.TickClientMimicSources();
            Check(innocent != null && ordinary != null && plugin.pendingClientMimicSources.Count == 0,
                "nonzero-seq-and-wall-mimic-and-ordinary-chest-untouched");
        }
        private static void DiscardCases()
        {
            EtgMultiplayerPlugin plugin = Fresh(); AIActor actor = Actor("green");
            EnemyState old = new EnemyState { actor = actor };
            plugin.enemyStates[7] = old; plugin.ScheduleReplicaDiscard(old); plugin.enemyStates.Remove(7);
            Time.unscaledTime = 2.99f; plugin.TickReplicaDiscards(); Check(actor != null, "deadline-not-early");
            Time.unscaledTime = 3f; plugin.TickReplicaDiscards();
            Check(actor.gameObject == null && plugin.replicaDiscardFallbacks == 1 && plugin.replicaDiscardBodies.Count == 0, "last-enemy-discarded");
            plugin.TickReplicaDiscards(); Check(plugin.replicaDiscardFallbacks == 1, "discard-once");
            plugin = Fresh(); actor = Actor("green"); plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            AIActor replacement = Actor("new"); plugin.enemyStates[7] = new EnemyState { actor = replacement, clientTerminal = false };
            Time.unscaledTime = 3f; plugin.TickReplicaDiscards();
            Check(actor.gameObject == null && replacement.gameObject != null, "reused-id-keeps-new-actor");
            plugin = Fresh(); actor = Actor("green"); plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            actor.gameObject.SetActive(false); actor.gameObject.SetActive(true);
            Time.unscaledTime = 3f; plugin.TickReplicaDiscards();
            Check(actor.gameObject != null && plugin.replicaDiscardFallbacks == 0, "pool-reuse-kept-without-enemy-table");
            plugin = Fresh(); actor = Actor("green"); plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            plugin.enemyStates[8] = new EnemyState { actor = actor, clientTerminal = false };
            Time.unscaledTime = 3f; plugin.TickReplicaDiscards(); Check(actor.gameObject != null, "live-rebind-kept");
            foreach (bool queued in new[] { true, false })
            {
                plugin = Fresh(); actor = Actor("show"); old = new EnemyState { actor = actor };
                plugin.ScheduleReplicaDiscard(old);
                if (queued) plugin.pendingEnemyDeathVisuals.Enqueue(new PendingEnemyDeathVisual { state = old });
                else plugin.activeEnemyDeaths[actor.gameObject.GetInstanceID()] = new EnemyDeathPlayback { body = actor.gameObject };
                Time.unscaledTime = 3f; plugin.TickReplicaDiscards();
                Check(actor.gameObject != null && plugin.replicaDiscardBodies.Count == 0, queued ? "queued-show-kept" : "active-show-kept");
            }
            plugin = Fresh(); actor = Actor("green"); plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            Time.unscaledTime = 2f; plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            Time.unscaledTime = 3f; plugin.TickReplicaDiscards(); Check(actor.gameObject == null, "duplicate-does-not-extend");
            plugin = Fresh(); actor = Actor("green"); plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            UnityEngine.Object.Destroy(actor.gameObject); Time.unscaledTime = 3f; plugin.TickReplicaDiscards();
            Check(plugin.replicaDiscardFallbacks == 0 && plugin.replicaDiscardBodies.Count == 0, "native-exit-no-second-retirement");
            plugin = Fresh(); actor = Actor("green"); plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            plugin.ClearReplicaDiscards(); Check(actor.gameObject == null && plugin.replicaDiscardBodies.Count == 0, "reset-cleans-owned-body");
            plugin = Fresh(); actor = Actor("green"); plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            actor.gameObject.SetActive(false); actor.gameObject.SetActive(true); plugin.ClearReplicaDiscards();
            Check(actor.gameObject != null, "reset-keeps-pooled-replacement");
            plugin = Fresh(); actor = Actor("old"); replacement = Actor("new");
            plugin.enemyStates[7] = new EnemyState { actor = actor };
            plugin.ScheduleReplicaDiscard(plugin.enemyStates[7]);
            Time.unscaledTime = 1f;
            plugin.enemyStates[7] = new EnemyState { actor = replacement };
            plugin.ScheduleReplicaDiscard(plugin.enemyStates[7]); plugin.enemyStates.Clear();
            Time.unscaledTime = 3f; plugin.TickReplicaDiscards();
            Check(actor == null && replacement != null && plugin.replicaDiscardBodies.Count == 1, "same-id-independent-deadlines");
            Time.unscaledTime = 4f; plugin.TickReplicaDiscards();
            Check(replacement == null && plugin.replicaDiscardFallbacks == 2, "same-id-both-retired");
            plugin = Fresh(); actor = Actor("pool"); plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            actor.gameObject.SetActive(false); actor.gameObject.SetActive(true);
            Time.unscaledTime = 1f; plugin.ScheduleReplicaDiscard(new EnemyState { actor = actor });
            Time.unscaledTime = 3f; plugin.TickReplicaDiscards();
            Check(actor != null && plugin.replicaDiscardBodies.Count == 1, "pooled-next-lifetime-own-deadline");
            Time.unscaledTime = 4f; plugin.TickReplicaDiscards();
            Check(actor == null, "pooled-next-lifetime-retires");
        }
        public static int Main()
        {
            MimicCases(); DiscardCases();
            Console.WriteLine("THIRD_MIMICS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
