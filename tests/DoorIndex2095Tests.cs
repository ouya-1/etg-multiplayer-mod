using System;
using System.Collections.Generic;
using PeerHandle = System.Int32;

#pragma warning disable 0414, 0649

namespace __TEST_NAMESPACE__
{
    internal static class WireProtocol
    {
        public const uint Magic = 0x4554474d;
        public const byte Revision = 255;
    }

    internal static class UnityEngine
    {
        internal class Object
        {
            public static int Searches;
            public static readonly List<DungeonDoorController> Controllers = new List<DungeonDoorController>();
            public static T[] FindObjectsOfType<T>() where T : Object
            {
                Searches++;
                int count = 0;
                foreach (DungeonDoorController door in Controllers)
                    if (door.gameObject.activeInHierarchy) count++;
                T[] matches = new T[count];
                int index = 0;
                foreach (DungeonDoorController door in Controllers)
                    if (door.gameObject.activeInHierarchy) matches[index++] = (T)(Object)door;
                return matches;
            }
        }
    }

    internal static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : BraveBehaviour
        {
            UnityEngine.Object.Searches++;
            return typeof(T) == typeof(DungeonDoorController)
                ? (T[])(object)UnityEngine.Object.Controllers.ToArray()
                : (T[])(object)StaticReferenceManager.WorldLocks.ToArray();
        }
    }

    internal static class MasteryHiddenFloorRules
    {
        // __MASTERY_RULES__
    }

    internal struct Vector2
    {
        public float x, y;
        public Vector2(float xValue, float yValue) { x = xValue; y = yValue; }
        public static Vector2 zero { get { return default(Vector2); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }

    internal struct IntVector2 { public int x, y; public static IntVector2 Zero; }
    internal class Area { public IntVector2 basePosition; }
    internal class RoomHandler { public Area area = new Area(); }
    internal static class RoomProbe
    {
        private static readonly RoomHandler Room = new RoomHandler { area = new Area { basePosition = new IntVector2 { x = 4, y = 8 } } };
        public static RoomHandler GetAbsoluteRoom(this Vector2 point) { return Room; }
    }
    internal static class Mathf { public static int RoundToInt(float value) { return (int)Math.Round(value); } }
    internal static class Time { public static float unscaledTime; }

    internal struct Scene
    {
        public static int RootReads;
        private int id;
        public static implicit operator Scene(int id) { return new Scene { id = id }; }
        public bool IsValid() { return id > 0; }
        public static bool operator ==(Scene left, Scene right) { return left.id == right.id; }
        public static bool operator !=(Scene left, Scene right) { return left.id != right.id; }
        public override bool Equals(object other) { return other is Scene scene && this == scene; }
        public override int GetHashCode() { return id; }
        public void GetRootGameObjects(List<GameObject> output)
        {
            RootReads++;
            output.Clear();
            foreach (DungeonDoorController door in UnityEngine.Object.Controllers)
                if (door.gameObject.scene == this) output.Add(door.gameObject);
            foreach (InteractableLock target in StaticReferenceManager.WorldLocks)
                if (target.gameObject.scene == this) output.Add(target.gameObject);
        }
    }
    internal class GameObject
    {
        public static GameObject RoomsRoot;
        public Scene scene = 1;
        public bool activeInHierarchy = true;
        public BraveBehaviour component;
        public static GameObject Find(string name) { return name == "_Rooms" ? RoomsRoot : null; }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> output) where T : BraveBehaviour
        {
            output.Clear();
            if ((includeInactive || activeInHierarchy) && component is T found) output.Add(found);
        }
    }
    internal class Transform { public Vector2 position; }
    internal class BraveBehaviour : UnityEngine.Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
    }
    internal class DungeonDoorController : BraveBehaviour { public bool isLocked, lockIsBusted; }
    internal class InteractableLock : BraveBehaviour
    {
        public enum InteractableLockMode { NORMAL, RESOURCEFUL_RAT, NPC_JAIL, RAT_REWARD }
        public InteractableLockMode lockMode;
        public bool locked = true;
    }
    internal static class StaticReferenceManager
    {
        public static readonly List<InteractableLock> AllLocks = new List<InteractableLock>();
        public static readonly List<InteractableLock> WorldLocks = new List<InteractableLock>();
    }
    internal class DungeonData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
    internal class Dungeon { public GameObject gameObject = new GameObject(); public readonly DungeonData data = new DungeonData(); }
    internal class GameManager
    {
        public static bool HasInstance { get { return true; } }
        public static readonly GameManager Instance = new GameManager();
        public Dungeon Dungeon = new Dungeon();
    }

    internal sealed class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true, ready = true, doorLockSyncEnabled = true;
        private int hostFloorCounter = 1, myFloor = 1;
        private uint sessionEpoch = 42;
        private long doorLockSnapshots;
        private int wakes;
        private Transform lastWake;
        private readonly Dictionary<int, byte> doorStateById = new Dictionary<int, byte>();
        private readonly Dictionary<int, byte> doorUnlockerById = new Dictionary<int, byte>();
        private readonly Dictionary<int, byte> doorRevisionById = new Dictionary<int, byte>();

        private bool DoorLockSceneReady() { return ready; }
        private void LogBoth(string message) { }
        private void WakeHiddenFloorRoom(RoomHandler room, Transform anchor) { wakes++; lastWake = anchor; }
        private static RoomHandler ResolveHiddenFloorRoom(BraveBehaviour door, Dungeon dungeon)
        { return door.transform.position.GetAbsoluteRoom(); }
        private static bool DoorIsBusted(object target) { return target is DungeonDoorController door && door.lockIsBusted; }
        private static bool DoorIsLocked(object target)
        {
            return target is DungeonDoorController door ? door.isLocked : ((InteractableLock)target).locked;
        }
        private void SendDoorStateTo(PeerHandle target, byte doorClass, byte mode, int id, Vector2 position, uint txn) { }

        // __PRODUCTION_FIELDS__
        // __PRODUCTION_MEMBERS__

        private static EtgMultiplayerPlugin Setup()
        {
            Time.unscaledTime = 0f;
            Instance = new EtgMultiplayerPlugin();
            GameObject.RoomsRoot = null;
            GameManager.Instance.Dungeon = new Dungeon();
            UnityEngine.Object.Controllers.Clear();
            StaticReferenceManager.AllLocks.Clear();
            StaticReferenceManager.WorldLocks.Clear();
            return Instance;
        }

        private static DungeonDoorController AddDoor(int x, bool locked, int scene = 1, bool active = true)
        {
            DungeonDoorController door = new DungeonDoorController { isLocked = locked };
            door.gameObject.scene = scene;
            door.gameObject.activeInHierarchy = active;
            door.gameObject.component = door;
            door.transform.position = new Vector2(x, 8f);
            UnityEngine.Object.Controllers.Add(door);
            if (active)
                typeof(EtgMultiplayerPlugin).GetMethod("DoorControllerStartPostfix", System.Reflection.BindingFlags.Static
                    | System.Reflection.BindingFlags.Public)?.Invoke(null, new object[] { door });
            return door;
        }

        private static InteractableLock AddLock(int x, InteractableLock.InteractableLockMode mode, bool active = true, int scene = 1)
        {
            InteractableLock target = new InteractableLock { lockMode = mode };
            target.gameObject.scene = scene;
            target.gameObject.component = target;
            target.gameObject.activeInHierarchy = active;
            target.transform.position = new Vector2(x, 8f);
            StaticReferenceManager.WorldLocks.Add(target);
            if (active)
            {
                StaticReferenceManager.AllLocks.Add(target);
                typeof(EtgMultiplayerPlugin).GetMethod("DoorLockAwakePostfix", System.Reflection.BindingFlags.Static
                    | System.Reflection.BindingFlags.Public)?.Invoke(null, new object[] { target });
            }
            return target;
        }

        private object Resolve(byte kind, byte mode, Vector2 position)
        {
            object result;
            int id = DoorIdFor(kind, mode, position);
            bool found = TryResolveDoorObject(kind, mode, id, position, out result);
            // __MASTERY_RESOLVE__
            return found ? result : null;
        }

        public static long[] Measure(int iterations)
        {
            EtgMultiplayerPlugin plugin = Setup();
            DungeonDoorController first = AddDoor(10, true);
            for (int index = 1; index < 80; index++) AddDoor(10 + index, index % 8 == 0, active: index % 2 != 0);
            for (int index = 0; index < 12; index++) AddLock(110 + index, InteractableLock.InteractableLockMode.NORMAL);
            PeerHandle peer = 1;
            for (int warm = 0; warm < 64; warm++)
            {
                plugin.ReplayDoorLockSnapshotsTo(peer);
                Check(plugin.Resolve(DoorLockWire.ClassDoorController, 0, first.transform.position) == first, "stable resolve");
            }
            Vector2 at = first.transform.position;
            plugin.doorLockSnapshots = 0;
            UnityEngine.Object.Searches = 0;
            Scene.RootReads = 0;
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < iterations; index++)
            {
                plugin.ReplayDoorLockSnapshotsTo(peer);
                plugin.Resolve(DoorLockWire.ClassDoorController, 0, at);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            return new long[] { UnityEngine.Object.Searches, plugin.doorLockSnapshots, bytes, Scene.RootReads };
        }

        public static int MeasureLookupSearches(int iterations)
        {
            EtgMultiplayerPlugin plugin = Setup();
            DungeonDoorController[] doors = new DungeonDoorController[80];
            for (int index = 0; index < doors.Length; index++)
                doors[index] = AddDoor(10 + index, true);
            foreach (DungeonDoorController door in doors)
                Check(plugin.Resolve(DoorLockWire.ClassDoorController, 0, door.transform.position) == door, "warm lookup");
            UnityEngine.Object.Searches = 0;
            for (int index = 0; index < iterations; index++)
            {
                DungeonDoorController door = doors[index % doors.Length];
                Check(plugin.Resolve(DoorLockWire.ClassDoorController, 0, door.transform.position) == door, "rotate through all indexed doors");
            }
            return UnityEngine.Object.Searches;
        }

        public static void VerifyChanges()
        {
            byte controller = DoorLockWire.ClassDoorController, interactable = DoorLockWire.ClassInteractableLock;
            EtgMultiplayerPlugin plugin = Setup();
            DungeonDoorController original = AddDoor(10, true);
            Vector2 oldPosition = original.transform.position;
            Check(plugin.Resolve(controller, 0, oldPosition) == original, "first floor indexed");
            plugin.ready = false;
            Check(plugin.Resolve(controller, 0, oldPosition) == null, "preload cannot reuse cached door");
            plugin.ready = true;

            plugin.hostFloorCounter++;
            plugin.sessionEpoch++;
            GameManager.Instance.Dungeon = new Dungeon { gameObject = new GameObject { scene = 2 } };
            Check(plugin.Resolve(controller, 0, oldPosition) == null, "live old-scene object is not in next floor");
            DungeonDoorController replacement = AddDoor(10, true, scene: 2);
            Check(plugin.Resolve(controller, 0, oldPosition) == replacement, "same id finds late controller in new floor");
            object resolved;
            int id = plugin.DoorIdFor(controller, 0, oldPosition);
            Check(!plugin.TryResolveDoorObject(controller, 0, id, new Vector2(50f, 8f), out resolved),
                "cached controller must still match the requested position");
            replacement.gameObject.activeInHierarchy = false;
            Check(plugin.Resolve(controller, 0, oldPosition) == replacement && plugin.lastWake == replacement.transform,
                "sleeping registered controller resolves and wakes for host");
            replacement.gameObject.activeInHierarchy = true;
            Check(plugin.Resolve(controller, 0, oldPosition) == replacement, "reenabled controller is found again");
            typeof(EtgMultiplayerPlugin).GetMethod("DoorControllerDestroyPostfix", System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public).Invoke(null, new object[] { replacement });
            UnityEngine.Object.Controllers.Remove(replacement);
            replacement.transform.position = new Vector2(19f, 8f);
            Check(plugin.Resolve(controller, 0, replacement.transform.position) == null, "destroy hook retires controller from registry");

            InteractableLock added = AddLock(30, InteractableLock.InteractableLockMode.NORMAL);
            added.gameObject.scene = 2;
            Vector2 previous = added.transform.position;
            Time.unscaledTime += 0.5f;
            Check(plugin.Resolve(interactable, DoorLockWire.LockModeNormal, previous) == added, "late native lock indexed");
            added.transform.position = new Vector2(32f, 8f);
            added.lockMode = InteractableLock.InteractableLockMode.RAT_REWARD;
            Check(plugin.Resolve(interactable, DoorLockWire.LockModeNormal, previous) == null, "moved lock evicts old id");
            Time.unscaledTime += 0.5f;
            Check(plugin.Resolve(interactable, DoorLockWire.LockModeRatReward, added.transform.position) == added,
                "moved lock indexed under new mode and position");
            added.locked = false;
            long snapshots = plugin.doorLockSnapshots;
            plugin.ReplayDoorLockSnapshotsTo(1);
            Check(plugin.doorLockSnapshots == snapshots + 1, "replay includes dynamic unlocked rat lock, not old-scene doors");

            DungeonDoorController sleeping = AddDoor(42, true, scene: 2, active: false);
            InteractableLock asleepLock = AddLock(44, InteractableLock.InteractableLockMode.NORMAL, active: false);
            asleepLock.gameObject.scene = 2;
            GameManager.Instance.Dungeon.data.rooms.Add(new RoomHandler());
            UnityEngine.Object.Searches = 0;
            Scene.RootReads = 0;
            int wakesBefore = plugin.wakes;
            snapshots = plugin.doorLockSnapshots;
            plugin.ReplayDoorLockSnapshotsTo(1);
            Check(plugin.doorLockSnapshots == snapshots + 3 && plugin.wakes == wakesBefore && Scene.RootReads == 1,
                "replay includes each dormant target once without waking, after one topology refresh");
            Check(plugin.Resolve(controller, 0, sleeping.transform.position) == sleeping && plugin.lastWake == sleeping.transform,
                "never-started inactive controller is an indexed host hit");
            Check(plugin.Resolve(interactable, DoorLockWire.LockModeNormal, asleepLock.transform.position) == asleepLock
                && plugin.lastWake == asleepLock.transform && plugin.wakes == wakesBefore + 2,
                "never-awakened native lock is an indexed host hit");
            plugin.IsClient = true;
            plugin.myFloor = plugin.hostFloorCounter;
            Check(plugin.Resolve(controller, 0, sleeping.transform.position) == sleeping && plugin.wakes == wakesBefore + 2,
                "client resolves dormant object without waking the room");
            Check(UnityEngine.Object.Searches == 0 && Scene.RootReads == 1,
                "Mastery sleeper hits require neither a global search nor a scene reseed");
        }

        public static void VerifyMissCooldown()
        {
            EtgMultiplayerPlugin plugin = Setup();
            byte kind = DoorLockWire.ClassDoorController;
            Scene.RootReads = 0;
            for (int index = 0; index < 64; index++)
                Check(plugin.Resolve(kind, 0, new Vector2(10 + index, 8f)) == null, "unknown id must not bind a neighbor");
            Check(Scene.RootReads == 1, "64 misses share one index rebuild");
            InteractableLock active = AddLock(90, InteractableLock.InteractableLockMode.NORMAL);
            Check(plugin.Resolve(DoorLockWire.ClassInteractableLock, DoorLockWire.LockModeNormal, active.transform.position) == active
                && Scene.RootReads == 1, "a registered late lock resolves without waiting for a scene rebuild");
            DungeonDoorController sleeping = AddDoor(10, true, active: false);
            Check(plugin.Resolve(kind, 0, sleeping.transform.position) == null && Scene.RootReads == 1,
                "a miss during cooldown does not scan even after a dormant door appears");
            Time.unscaledTime = 0.5f;
            Check(plugin.Resolve(kind, 0, sleeping.transform.position) == sleeping && Scene.RootReads == 2,
                "a late sleeping door becomes visible to the resolver without a topology change");
        }

        public static void VerifyAdditiveRoomsScene()
        {
            EtgMultiplayerPlugin plugin = Setup();
            byte interactable = DoorLockWire.ClassInteractableLock;
            GameManager.Instance.Dungeon = new Dungeon { gameObject = new GameObject { scene = 2 } };
            InteractableLock oldLock = AddLock(20, InteractableLock.InteractableLockMode.NORMAL, active: true, scene: 1);
            GameObject.RoomsRoot = new GameObject { scene = 3 };
            InteractableLock roomLock = AddLock(37, InteractableLock.InteractableLockMode.NORMAL, active: true, scene: 3);
            InteractableLock dormantRoomLock = AddLock(39, InteractableLock.InteractableLockMode.NORMAL, active: false, scene: 3);
            Scene.RootReads = 0;
            Check(plugin.Resolve(interactable, DoorLockWire.LockModeNormal, oldLock.transform.position) == null,
                "old-scene lock stays excluded when additive _Rooms scene is active");
            Check(Scene.RootReads == 2, "rebuild scans both dungeon scene and distinct _Rooms scene");
            Check(plugin.Resolve(interactable, DoorLockWire.LockModeNormal, roomLock.transform.position) == roomLock,
                "active lock in additive _Rooms scene resolves");
            Check(plugin.Resolve(interactable, DoorLockWire.LockModeNormal, dormantRoomLock.transform.position) == dormantRoomLock,
                "dormant lock in additive _Rooms scene resolves");
            InteractableLock lateRoomLock = AddLock(41, InteractableLock.InteractableLockMode.NORMAL, active: true, scene: 3);
            Check(plugin.Resolve(interactable, DoorLockWire.LockModeNormal, lateRoomLock.transform.position) == lateRoomLock,
                "late DoorLockAwakePostfix lock in additive _Rooms scene resolves immediately");
            Check(Scene.RootReads == 2, "late additive _Rooms lock does not trigger extra scene root reads");
            GameObject.RoomsRoot = null;
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
