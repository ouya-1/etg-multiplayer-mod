using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Component
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject
    {
        public bool active = true;
        public readonly Transform transform;
        public readonly List<Component> components = new List<Component>();
        public GameObject() { transform = new Transform { gameObject = this }; }
        public T Add<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return component as T;
            return null;
        }
    }
    public class Transform
    {
        public GameObject gameObject;
        public Vector3 position;
        public readonly List<Transform> children = new List<Transform>();
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> values = new List<T>();
            if (!includeInactive && !gameObject.active) return values.ToArray();
            T own = gameObject.GetComponent<T>();
            if (own != null) values.Add(own);
            foreach (Transform child in children) values.AddRange(child.GetComponentsInChildren<T>(includeInactive));
            return values.ToArray();
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static explicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3 { public float x, y, z; }
    public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
    }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator
{
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler { public RoomArea area = new RoomArea(); public Transform hierarchyParent = new GameObject().transform; }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
}
public class SerializedPathNode { public Vector2 RoomPosition; }
public class SerializedPath { public List<SerializedPathNode> nodes = new List<SerializedPathNode>(); }
public class SpeculativeRigidbody : Component { }
public class PathMover : Component
{
    public SerializedPath Path = new SerializedPath();
    public int PathStartNode;
    public Vector2 nodeOffset;
    public SpeculativeRigidbody specRigidbody;
}
public class PathingTrapController : Component { }
public class MovingPlatform : Component { public bool StaticForPitfall; public IntVector2 Size; }
public class SpinningTrapController : Component { public GameObject spinningObject; }
namespace EtgMultiplayer
{
    public static class MovingHazardWire
    {
        public const byte KindPathingTrap = 1, KindMovingPlatform = 2, KindSpinningTrap = 3;
    }
    public partial class EtgMultiplayerPlugin
    {
        // PRODUCT_MEMBERS
        private readonly List<MovingPathHazardEntry> movingPathHazards = new List<MovingPathHazardEntry>();
        private readonly Dictionary<int, MovingPathHazardEntry> movingPathById = new Dictionary<int, MovingPathHazardEntry>();
        private readonly List<MovingSpinHazardEntry> movingSpinHazards = new List<MovingSpinHazardEntry>();
        private readonly Dictionary<int, MovingSpinHazardEntry> movingSpinById = new Dictionary<int, MovingSpinHazardEntry>();
        private int movingHazardCacheFloor = -1, movingHazardCacheRoomCount = -1, myFloor = 4;
        private float movingHazardRebuildAt = -10f;
        private static int checks;
        private static void Check(bool value, string name)
        {
            if (!value) throw new Exception(name);
            checks++;
        }
        private static PathMover AddMover(RoomHandler room, bool platform, bool active, int anchor)
        {
            GameObject gameObject = new GameObject { active = active };
            room.hierarchyParent.children.Add(gameObject.transform);
            PathMover mover = gameObject.Add<PathMover>();
            mover.Path.nodes.Add(new SerializedPathNode { RoomPosition = new Vector2(anchor, 0) });
            mover.Path.nodes.Add(new SerializedPathNode { RoomPosition = new Vector2(anchor + 2, 0) });
            mover.specRigidbody = gameObject.Add<SpeculativeRigidbody>();
            if (platform) gameObject.Add<MovingPlatform>(); else gameObject.Add<PathingTrapController>();
            return mover;
        }
        public static void Run()
        {
            GameManager.Instance = new GameManager();
            DungeonData data = GameManager.Instance.Dungeon.data;
            RoomHandler room = new RoomHandler();
            room.hierarchyParent.gameObject.active = false;
            data.rooms.Add(room);
            PathMover platform = AddMover(room, true, false, 1);
            PathMover trap = AddMover(room, false, false, 4);
            GameObject spinObject = new GameObject { active = false };
            room.hierarchyParent.children.Add(spinObject.transform);
            SpinningTrapController spin = spinObject.Add<SpinningTrapController>();
            spin.spinningObject = new GameObject();
            AddMover(new RoomHandler(), true, true, 8);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.EnsureMovingHazardCache(false);
            Check(plugin.movingPathHazards.Count == 2 && plugin.movingPathById.Count == 2, "inactive platform and saw retained; detached instance excluded");
            Check(plugin.movingSpinHazards.Count == 1 && plugin.movingSpinHazards[0].spin == spin, "inactive spinning trap retained");
            Check(plugin.movingPathHazards[0].mover == platform && plugin.movingPathHazards[1].mover == trap, "actual instances retained");
            room.hierarchyParent.gameObject.active = true;
            platform.gameObject.active = trap.gameObject.active = spinObject.active = true;
            plugin.EnsureMovingHazardCache(false);
            Check(plugin.movingPathHazards.Count == 2 && plugin.movingSpinHazards.Count == 1, "room wake keeps cached instances");
            RoomHandler second = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(20, 20) } };
            data.rooms.Add(second);
            PathMover added = AddMover(second, false, true, 1);
            plugin.EnsureMovingHazardCache(false);
            Check(plugin.movingPathHazards.Count == 3 && plugin.movingPathHazards[2].mover == added, "new room invalidates cache without force");
            data.rooms.Add(new RoomHandler { area = null });
            plugin.EnsureMovingHazardCache(false);
            Check(plugin.movingPathHazards.Count == 3, "room with missing area skipped");
            data.rooms.Remove(second);
            plugin.EnsureMovingHazardCache(false);
            Check(plugin.movingPathHazards.Count == 2 && plugin.movingPathById.Count == 2, "removed room retires cached entries");
            Console.WriteLine("MOVING_CACHE checks=" + checks + " failures=0 nativeUnity=false physicsExecuted=false");
        }
    }
}
