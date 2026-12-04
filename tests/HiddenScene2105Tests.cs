namespace UnityEngine
{
    using System.Collections.Generic;
    using UnityEngine.SceneManagement;

    internal class Object
    {
        internal static int ActiveScans;
        public static T[] FindObjectsOfType<T>()
        {
            ActiveScans++;
            return Resources.Match<T>(true);
        }
    }

    internal static class Time { public static float unscaledTime; }
    internal static class Resources
    {
        internal static readonly List<Component> Loaded = new List<Component>();
        internal static int Scans;
        internal static T[] Match<T>(bool active)
        {
            var found = new List<T>();
            foreach (Component item in Loaded)
                if (item is T && (!active || item.gameObject.activeInHierarchy)) found.Add((T)(object)item);
            return found.ToArray();
        }
        public static T[] FindObjectsOfTypeAll<T>() { Scans++; return Match<T>(false); }
    }

    internal class GameObject
    {
        public static GameObject Find(string name) { return null; }
        public Scene scene;
        public bool activeSelf;
        public readonly List<Component> Children = new List<Component>();
        public readonly Transform transform;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public bool activeInHierarchy { get { return activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public void SetActive(bool value) { activeSelf = value; }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> items)
        {
            items.Clear();
            foreach (Component child in Children)
                if (child is T && (includeInactive || child.gameObject.activeInHierarchy)) items.Add((T)(object)child);
        }
    }

    internal class Transform { public GameObject gameObject; public Transform parent; public Vector2 position; }
    internal class Component : Object
    {
        public readonly GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
        public int id;
        public Dungeonator.RoomHandler Room;
        public object Attachment;
        public T GetComponent<T>() where T : class { return Attachment as T; }
        public Dungeonator.RoomHandler GetAbsoluteParentRoom() { return Room; }
    }
    internal class MonoBehaviour : Component { }
    internal struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
}
namespace UnityEngine.SceneManagement
{
    using System.Collections.Generic;
    internal class Scene
    {
        public static int Walks;
        public readonly GameObject Root = new GameObject();
        public bool IsValid() { return this != Invalid; }
        public static readonly Scene Invalid = new Scene();
        public void GetRootGameObjects(List<GameObject> roots) { Walks++; roots.Clear(); roots.Add(Root); }
    }
}
namespace Dungeonator
{
    using System.Collections.Generic;
    using UnityEngine;
    internal class RoomHandler
    {
        public int WakeCount;
        public bool SetRoomActive(bool active) { if (active) WakeCount++; return active; }
        public string GetRoomName() { return "fixture"; }
    }
    internal class Dungeon : MonoBehaviour { public readonly DungeonData data = new DungeonData(); }
    internal class DungeonData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
}
namespace EtgMultiplayer
{
    using System;
    using System.Collections.Generic;
    using Dungeonator;
    using UnityEngine;
    using UnityEngine.SceneManagement;

    internal class CrestDoorController : MonoBehaviour { }
    internal class SecretFloorInteractableController : MonoBehaviour { }
    internal class FireplaceController : MonoBehaviour { }
    internal class SellCellController : MonoBehaviour { }
    internal class HellDragZoneController : MonoBehaviour { }
    internal class ResourcefulRatMinesHiddenTrapdoor : MonoBehaviour { }
    internal class SimpleSecretRoomTrigger : MonoBehaviour { }
    internal class BabyDragunJailController : MonoBehaviour { }
    internal class DemonFaceController : MonoBehaviour { }
    internal class InteractableDoorController : MonoBehaviour { }
    internal class ComplexSecretRoomTrigger : MonoBehaviour { }
    internal class InvisibleBridgeMaker : MonoBehaviour { }
    internal class GungeonEggItem : MonoBehaviour { }
    internal class Chest : MonoBehaviour { }
    internal class BreakableColumn : MonoBehaviour { }
    internal class MineCartController : MonoBehaviour
    {
        public enum CartOccupationState { EMPTY, ENEMY, CARGO }
        public CartOccupationState occupation;
        public Transform attachTransform;
    }
    internal class PathMover { public int Key; public object Path = new object(); }
    internal class PlayerController { public MineCartController currentMineCart; }
    internal static class SeatRoomLookup { internal static RoomHandler Room; public static RoomHandler GetAbsoluteRoom(this Vector2 pos) { return Room; } }
    internal class AppliesGoopDoerModifier : MonoBehaviour
    {
        public bool IsSynergyContingent;
        public object goopDefinitionToUse;
        public float goopRadius;
    }
    internal class Gun { public ProjectileModule DefaultModule; public Volley Volley; }
    internal class Volley { public readonly List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
    internal class ProjectileModule { public readonly List<Projectile> projectiles = new List<Projectile>(); }
    internal class Projectile : MonoBehaviour { }
    internal class GameManager
    {
        public static bool HasInstance { get { return Instance != null; } }
        public static readonly GameManager Instance = new GameManager();
        public Dungeon Dungeon;
    }
    internal struct PeerHandle { }
#if !BASE_2105
    internal class MeduziStoneEyesBehavior
    {
        private float m_timer = 1f;
        public GameObject shootPoint = new GameObject();
        public float distortionIntensity = 1f, distortionThickness = 2f, distortionMaxRadius = 3f, distortionDuration = 4f;
        public void Stop() { m_timer = 0f; }
    }
    internal class tk2dSpriteAnimationClip
    {
        internal class Frame { public string eventInfo = "fire"; }
        public Frame[] frames = { new Frame() };
        public Frame GetFrame(int frame) { return frames[frame]; }
    }
    internal static class AccessTools
    {
        public static System.Reflection.FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        }
        public static Vector2 XY(this Vector2 value) { return value; }
    }
#endif

    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentTrap = 8, EnvironmentColumn = 12;
        private static EtgMultiplayerPlugin Instance;
        private bool hosting = true, sessionStarted = true, IsClient;
        private int hostFloorCounter = 1, myFloor = 1;
        private class Peer { internal int assignedSlot = 1; internal RoomHandler Room; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private static Gun pickupGun;
        private static object EnvironmentPickupPrefab(int sourceWire) { return sourceWire == 17 ? pickupGun : null; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static int EnvironmentId(byte kind, Component item) { return item.id; }
        private static bool scanAllowed = true;
        private static bool EnvironmentScanAllowed() { return scanAllowed; }
        private byte mySlot = 1;
        private readonly Dictionary<int, List<int>> cartSeatObserved = new Dictionary<int, List<int>>();
        private static bool IsRoomPrototypePath(RoomHandler room, object path) { return true; }
        private static bool RoomHasMineCartFactory(RoomHandler room) { return false; }
        private static int MineCartRoomKey(RoomHandler room) { return 1; }
        private int LocalCartKey() { return -1; }
        private void SendOrApplyCartLeave(int key, MineCartController cart) { throw new Exception("unexpected leave"); }
        private void SendOrApplyCartBoard(MineCartController cart, int key, PlayerController player) { }
        private static RoomHandler RemoteRoomAt(Peer peer, Dungeon dungeon) { return peer.Room; }
        private static RoomHandler ResolveHiddenFloorRoom(Component item, Dungeon dungeon) { return item.Room; }
        private static bool IsMineCartKeyed(MineCartController cart) { return cart.GetComponent<PathMover>() != null; }
        private static int MineCartKey(MineCartController cart) { return cart.GetComponent<PathMover>().Key; }
        private int cartUnresolved;
        private void MineCartLog(string category, string message) { }
        private int diagnostics;
        private void LogBoth(string message) { diagnostics++; }
#if !BASE_2105
        private int meduziCaptures;
        private bool verboseLogs;
        private void CaptureMeduziDistortion(MeduziStoneEyesBehavior behavior, Vector2 center,
            float intensity, float thickness, float radius, float duration) { meduziCaptures++; }
#endif

        private static void Check(bool value, string test) { if (!value) throw new Exception(test); }
        private static Dungeon OpenFloor()
        {
            var dungeon = new Dungeon();
            dungeon.gameObject.scene = new Scene();
            GameManager.Instance.Dungeon = dungeon;
            return dungeon;
        }

        private static T Place<T>(Scene scene, RoomHandler room, int id, float x, bool active) where T : Component, new()
        {
            var item = new T { id = id, Room = room };
            item.gameObject.scene = scene;
            item.gameObject.SetActive(active);
            item.transform.position = new Vector2(x, 0);
            scene.Root.Children.Add(item);
            Resources.Loaded.Add(item);
            return item;
        }

        private static SimpleSecretRoomTrigger CombinedSwitch(int id, Vector2 position)
        {
            SimpleSecretRoomTrigger found = FindSimpleSecretSwitch(id, position);
            FindSleepingSimpleSecretSwitchPostfix(id, position, ref found);
            return found;
        }

        private void PressureMisses(int frame)
        {
            var position = new Vector2(999, 0);
            Check(CombinedSwitch(9101, position) == null && FindChestByTrapIdOrPosition(9102, position) == null, "empty switch/chest");
            BreakableColumn column = FindColumn(9103, position);
            FindSleepingColumnPostfix(9103, position, ref column);
            Check(column == null, "empty column");
            var cart = FindMineCartHandle(10000 + frame, position);
            FindSleepingMineCartHandlePostfix(this, 10000 + frame, position, ref cart);
            Check(cart == null, "empty cart");
            WakeSellCellBeforePickupDropPrefix(this, new PeerHandle());
        }

        public static void RunHiddenScene2105()
        {
            var plugin = Instance = new EtgMultiplayerPlugin();
            Dungeon dungeon = OpenFloor();
            Scene scene = dungeon.gameObject.scene;
            var room = new RoomHandler();
            dungeon.data.rooms.Add(room);
            plugin.peers.Add(new PeerHandle(), new Peer { Room = room });
            for (int index = 0; index < 4096; index++) Place<MonoBehaviour>(scene, room, index, 0f, true);
            plugin.PressureMisses(20000);
            Time.unscaledTime = 10f;
            Scene.Walks = Resources.Scans = UnityEngine.Object.ActiveScans = 0;
            long initial = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 1200; frame++)
            {
                Time.unscaledTime = 10f + frame / 60f;
                plugin.PressureMisses(frame);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - initial;
            Console.WriteLine("1200 frames / 20 s · 4096 scene behaviours · global-all={0} global-active={1} scene-walks={2} managed-proxy={3} B",
                Resources.Scans, UnityEngine.Object.ActiveScans, Scene.Walks, allocated);
#if BASE_2105
            Check(Resources.Scans == 6000 && UnityEngine.Object.ActiveScans == 4800 && Scene.Walks == 0, "2957 discovery control");
#else
            Check(Resources.Scans == 0 && UnityEngine.Object.ActiveScans == 0 && Scene.Walks == 10, "one shared scene walk per two seconds");
            OpenFloor();
            scene = GameManager.Instance.Dungeon.gameObject.scene;
            var asset = Place<SimpleSecretRoomTrigger>(Scene.Invalid, room, 510, 1f, false);
            var otherScene = Place<SimpleSecretRoomTrigger>(new Scene(), room, 510, 1f, false);
            var sleep = Place<SimpleSecretRoomTrigger>(scene, room, 511, 40f, true);
            var inactiveParent = new GameObject();
            sleep.transform.parent = inactiveParent.transform;
            var near = Place<SimpleSecretRoomTrigger>(scene, room, 512, 1f, false);
            Check(CombinedSwitch(511, new Vector2()) == sleep && sleep.gameObject.activeInHierarchy && room.WakeCount == 1,
                "Host finds exact sleeping switch before nearer fallback and wakes parent");
            Check(!near.gameObject.activeSelf && !asset.gameObject.activeSelf && !otherScene.gameObject.activeSelf, "no unrelated wake");
            plugin.IsClient = true;
            Check(CombinedSwitch(510, new Vector2()) == near && !near.gameObject.activeSelf && room.WakeCount == 1,
                "client reads real inactive nearby switch without waking or finding foreign scene/asset");
            plugin.IsClient = false;

            var activeColumn = Place<BreakableColumn>(scene, room, 520, 8f, true);
            Check(FindColumn(520, new Vector2()) == null, "dynamic object not seen before refresh");
            var lateSell = Place<SellCellController>(scene, room, 521, 0f, false);
            int scans = Scene.Walks;
            Time.unscaledTime += 1.99f;
            WakeSellCellBeforePickupDropPrefix(plugin, new PeerHandle());
            Check(Scene.Walks == scans && !lateSell.gameObject.activeSelf, "room-local empty result stays cached through cooldown");
            Time.unscaledTime += .02f;
            WakeSellCellBeforePickupDropPrefix(plugin, new PeerHandle());
            Check(Scene.Walks == scans + 1 && lateSell.gameObject.activeSelf && FindColumn(520, new Vector2()) == activeColumn,
                "same-floor dynamic sell and column recover after one shared refresh");
            Check(FindColumn(520, new Vector2(-1, 0)) == null, "column range bound stays 8 units");
            activeColumn.gameObject.SetActive(false);
            BreakableColumn sleepingColumn = FindColumn(520, new Vector2());
            Check(sleepingColumn == null, "active finder excludes sleeping column");
            FindSleepingColumnPostfix(520, new Vector2(), ref sleepingColumn);
            Check(sleepingColumn == activeColumn && activeColumn.gameObject.activeSelf, "Host column postfix wakes exact hit");

            var chest = Place<Chest>(scene, room, 530, 40f, false);
            var otherChest = Place<Chest>(scene, room, 531, 1f, false);
            var cart = Place<MineCartController>(scene, room, 540, 90f, false);
            cart.Attachment = new PathMover { Key = 540 };
            var shrine = Place<MonoBehaviour>(scene, room, 550, 0f, false);
            GameManager.Instance.Dungeon.data.rooms.Add(new RoomHandler());
            Check(FindChestByTrapIdOrPosition(530, new Vector2()) == chest && FindChestByTrapIdOrPosition(999, new Vector2()) == otherChest,
                "room generation plus exact and fallback including inactive chest");
            int beforeCart = Scene.Walks;
            var handle = plugin.FindMineCartHandle(540, new Vector2(float.NaN, 0));
            FindSleepingMineCartHandlePostfix(plugin, 540, new Vector2(float.NaN, 0), ref handle);
            Check(handle != null && handle.cart == cart && handle.verified && cart.gameObject.activeSelf && Scene.Walks == beforeCart,
                "sleeping keyed cart exact hit (including nonfinite fallback position) shares the snapshot");
            var seen = Place<MineCartController>(scene, room, 541, 110f, true);
            seen.Attachment = new PathMover { Key = 541 };
            plugin.mineCartMissAt[541] = Time.unscaledTime;
            scanAllowed = false;
            Check(!plugin.TryLocalCartInteract(seen, new PlayerController()), "keyed cart uses network board");
            var known = plugin.FindMineCartHandle(541, new Vector2());
            plugin.RegisterKeyedCart(seen, 541);
            Check(known != null && known.cart == seen && known.verified && !plugin.mineCartMissAt.ContainsKey(541)
                && plugin.mineCartHandles[541] == known && Scene.Walks == beforeCart, "observed keyed cart replaces cooled miss once without scanning");
            var seat = Place<MineCartController>(scene, room, 542, 130f, true);
            seat.Attachment = new PathMover { Key = 542 };
            SeatRoomLookup.Room = room;
            plugin.ObserveSeatCandidates();
            Check(UnityEngine.Object.ActiveScans == 1 && plugin.cartSeatObserved[1].Contains(542) && plugin.mineCartHandles[542].cart == seat,
                "already observed cart supplies seat when no second scan budget remains");
            UnityEngine.Object.ActiveScans = 0;
            var unkeyed = Place<MineCartController>(scene, room, 543, 151f, true);
            Check(plugin.TryLocalCartInteract(unkeyed, new PlayerController()) && !plugin.mineCartHandles.ContainsKey(543),
                "unkeyed cart keeps native interaction");
            scanAllowed = true;
            plugin.IsClient = true;
            WakeSleepingShrinePostfix(plugin, shrine);
            Check(!shrine.gameObject.activeSelf, "client shrine return does not wake");
            plugin.IsClient = false;
            WakeSleepingShrinePostfix(plugin, shrine);
            Check(shrine.gameObject.activeSelf, "Host shrine finder result wakes in postfix");

            int beforeChange = Scene.Walks;
            plugin.hostFloorCounter++;
            Check(FindChestByTrapIdOrPosition(530, new Vector2()) == chest && Scene.Walks == beforeChange + 1,
                "floor generation refreshes before cooldown even with same dungeon and rooms");
            OpenFloor();
            Check(FindChestByTrapIdOrPosition(530, new Vector2()) == null && Scene.Walks == beforeChange + 2, "new dungeon drops old floor candidates");

            var goop = Place<AppliesGoopDoerModifier>(Scene.Invalid, null, 0, 0f, false);
            goop.goopDefinitionToUse = new object();
            goop.goopRadius = 2f;
            var synergy = Place<AppliesGoopDoerModifier>(Scene.Invalid, null, 0, 0f, false);
            synergy.IsSynergyContingent = true;
            synergy.goopDefinitionToUse = new object();
            pickupGun = new Gun { Volley = new Volley(), DefaultModule = new ProjectileModule() };
            var alternate = new ProjectileModule();
            alternate.projectiles.Add(new Projectile { Attachment = synergy });
            pickupGun.Volley.projectiles.Add(alternate);
            Check(plugin.ResolveAppliesGoopDoerModifier(17) == synergy && Resources.Scans == 0, "explicit gun volley does not query catalog");
            Check(plugin.ResolveAppliesGoopDoerModifier(-1) == goop && plugin.ResolveAppliesGoopDoerModifier(-1) == goop && Resources.Scans == 1,
                "source-less fallback includes prefabs, excludes synergy, and caches the exact loaded domain");
            var ambiguous = Place<AppliesGoopDoerModifier>(Scene.Invalid, null, 0, 0f, false);
            ambiguous.goopDefinitionToUse = goop.goopDefinitionToUse;
            ambiguous.goopRadius = 3f;
            Time.unscaledTime += 2f;
            Check(plugin.ResolveAppliesGoopDoerModifier(-1) == null && Resources.Scans == 2, "catalog refresh preserves radius ambiguity rejection");

            var eyes = new MeduziStoneEyesBehavior();
            var clip = new tk2dSpriteAnimationClip();
            MeduziStoneEyeEventPostfix(eyes, clip, 0);
            eyes.Stop();
            MeduziStoneEyeEventPostfix(eyes, clip, 0);
            Check(plugin.meduziCaptures == 1 && UnityEngine.Object.ActiveScans == 0, "Meduzi reads host Instance and respects native timer, no plugin scans");
            int diagnostics = plugin.diagnostics;
            plugin.hosting = false;
            MeduziDistortionExecutionPostfix();
            Check(plugin.diagnostics == diagnostics, "quiet client omits distortion diagnostics");
            plugin.verboseLogs = true;
            MeduziDistortionExecutionPostfix();
            Check(plugin.diagnostics == diagnostics + 1 && UnityEngine.Object.ActiveScans == 0, "verbose client diagnostics use Instance without enumeration");
#endif
            Console.WriteLine("PASS hidden scene #2105 product-method projection");
        }
    }
}
