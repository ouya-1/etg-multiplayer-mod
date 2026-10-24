using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Dungeonator;
using HarmonyLib;

namespace UnityEngine
{
    public class Object
    {
        public static int destroyed;
        public static void Destroy(Object value) { if (value != null) destroyed++; }
    }
    public class GameObject : Object
    {
        public Component component;
        public bool activeInHierarchy = true;
        public T GetComponent<T>() where T : class { return component as T; }
    }
    public class Component : Object
    {
        public string name;
        public GameObject gameObject;
        public Transform transform = new Transform();
        public Component() { gameObject = new GameObject { component = this }; }
    }
    public class Transform { public Vector3 position; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
    }
    public static class Vector3Extensions
    {
        public static IntVector2 IntXY(this Vector3 v)
        {
            return new IntVector2((int)Math.Floor(v.x), (int)Math.Floor(v.y));
        }
    }
    // Faithful stub of the native read (decompiled/DungeonPlaceableBehaviour.cs:69-72):
    // no null checks, so any product call that still uses it crashes on a torn-down graph.
    public static class NativeRoomReadExtensions
    {
        public static RoomHandler GetAbsoluteParentRoom(this Component p)
        {
            return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(p.transform.position.IntXY());
        }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string n)
        {
            FieldInfo f = t.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            if (f == null) throw new Exception("FAIL: missing reflected field " + n);
            return f;
        }
    }
}

public struct IntVector2 { public int x, y; public IntVector2(int a, int b) { x = a; y = b; } }
public interface IPlayerInteractable { }

namespace Dungeonator
{
    public class RoomHandler
    {
        public static List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public HashSet<IPlayerInteractable> registered = new HashSet<IPlayerInteractable>();
        public int deregistrations;
        public void RegisterInteractable(IPlayerInteractable p) { registered.Add(p); }
        public void DeregisterInteractable(IPlayerInteractable p)
        {
            if (!registered.Contains(p)) throw new Exception("FAIL: deregistered an unregistered view");
            registered.Remove(p);
            deregistrations++;
        }
        public bool IsRegistered(IPlayerInteractable p) { return registered.Contains(p); }
    }
    public class DungeonData
    {
        public static bool ReturnNullRoom;
        public RoomHandler first = new RoomHandler();
        public RoomHandler second = new RoomHandler();
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 c)
        {
            if (ReturnNullRoom) return null;
            return c.x < 11 ? first : second;
        }
    }
    public class Dungeon
    {
        public DungeonData data = new DungeonData();
    }
}

public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
}

public class Minimap
{
    public static bool HasInstance = true;
    public static Minimap Instance = new Minimap();
    public int deregistered;
    public void DeregisterRoomIcon(RoomHandler room, GameObject icon) { deregistered++; }
}

public class tk2dBaseSprite : Component { }

public class RewardPedestal : Component, IPlayerInteractable
{
    public bool pickedUp;
    public tk2dBaseSprite m_itemDisplaySprite;
    public RoomHandler m_registeredIconRoom;
    public GameObject minimapIconInstance;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private Dictionary<RewardPedestal, NetPickup> pedestalPickups = new Dictionary<RewardPedestal, NetPickup>();
        private List<RewardPedestal> replicaPedestals = new List<RewardPedestal>();
        private bool configuringPedestalView;
        private float pedestalViewAt;
        private int pedestalViewCursor;
        private int pedestalRetireRoomMissing;
        private List<string> logs = new List<string>();
        private void LogBoth(string message) { logs.Add(message); }
        private sealed class NetPickup { public int netId; public RewardPedestal pedestal; }

        /* METHODS */

        private static int checks;
        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) throw new Exception("FAIL: " + label);
        }
        private static bool HasDiag(List<string> logs)
        {
            for (int i = 0; i < logs.Count; i++) if (logs[i].IndexOf("[diag] pedestal-retire") >= 0) return true;
            return false;
        }
        private static string DiagLine(List<string> logs)
        {
            for (int i = 0; i < logs.Count; i++) if (logs[i].IndexOf("[diag] pedestal-retire") >= 0) return logs[i];
            return "";
        }
        private static void ResetWorld()
        {
            UnityEngine.Object.destroyed = 0;
            Minimap.HasInstance = true;
            Minimap.Instance = new Minimap();
            RoomHandler.unassignedInteractableObjects.Clear();
            DungeonData.ReturnNullRoom = false;
            GameManager.Instance = new GameManager();
        }
        private static RewardPedestal NewView(NetPickup entry, RoomHandler room, int id)
        {
            RewardPedestal view = new RewardPedestal();
            view.transform.position = new Vector3(10f, 10f, 0f);
            if (room != null) room.RegisterInteractable(view);
            entry.netId = id;
            entry.pedestal = view;
            view.m_itemDisplaySprite = new tk2dBaseSprite();
            view.m_registeredIconRoom = room;
            view.minimapIconInstance = new GameObject();
            return view;
        }
        private static void CheckCommonCleanup(EtgMultiplayerPlugin plugin, RewardPedestal view, NetPickup entry,
            RoomHandler room, int expectedDeregistrations, int expectedRoomMissing, int expectedMinimap)
        {
            Check(entry.pedestal == null, "entry.pedestal cleared");
            Check(view.pickedUp, "view.pickedUp set");
            Check(plugin.pedestalPickups.Count == 0, "pedestalPickups cleared");
            Check(view.m_itemDisplaySprite == null, "display sprite field cleared");
            Check(UnityEngine.Object.destroyed == 1, "display sprite destroyed exactly once");
            Check(!RoomHandler.unassignedInteractableObjects.Contains(view), "unassigned list cleaned");
            Check(Minimap.Instance.deregistered == expectedMinimap, "minimap icon deregistered exactly once");
            Check(plugin.pedestalRetireRoomMissing == expectedRoomMissing, "room-miss counter");
            if (room != null) Check(room.deregistrations == expectedDeregistrations, "room deregistration count");
        }

        private static void CaseA_RoomValid()
        {
            ResetWorld();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            NetPickup entry = new NetPickup();
            RoomHandler room = GameManager.Instance.Dungeon.data.first;
            RewardPedestal view = NewView(entry, room, 71);
            plugin.pedestalPickups[view] = entry;
            RoomHandler.unassignedInteractableObjects.Add(view);

            // Hard requirement (a): when the graph is alive the checked read must return the
            // SAME RoomHandler instance as the old native read, not merely "a room".
            int stage;
            RoomHandler checkedRoom = EtgMultiplayerPlugin.PedestalViewParentRoom(view, out stage);
            RoomHandler nativeRoom = view.GetAbsoluteParentRoom();
            Check(stage == 0, "equivalence stage is 0");
            Check(object.ReferenceEquals(checkedRoom, nativeRoom), "equivalence same instance as native read");
            Check(object.ReferenceEquals(checkedRoom, room), "equivalence same registered room");
            Check(!HasDiag(plugin.logs), "normal path emits no room-missing diag");

            plugin.RetirePedestalView(entry);

            Check(room.IsRegistered(view) == false, "normal path deregisters native view");
            CheckCommonCleanup(plugin, view, entry, room, 1, 0, 1);
            Check(!HasDiag(plugin.logs), "normal path keeps diagnostics silent");
            Check(plugin.logs.Count == 0, "normal path writes no teardown log");
        }

        private static void CaseB_RoomNull()
        {
            ResetWorld();
            DungeonData.ReturnNullRoom = true;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            NetPickup entry = new NetPickup();
            RoomHandler room = GameManager.Instance.Dungeon.data.first;
            RewardPedestal view = NewView(entry, room, 72);
            plugin.pedestalPickups[view] = entry;
            RoomHandler.unassignedInteractableObjects.Add(view);

            plugin.RetirePedestalView(entry);

            Check(plugin.pedestalRetireRoomMissing == 1, "room-null path records diag count");
            string line = DiagLine(plugin.logs);
            Check(line.IndexOf("[diag] pedestal-retire room=missing stage=6 count=1 net=72") >= 0,
                "room-null path records stage=6 token");
            Check(room.IsRegistered(view), "room-null path skips room deregistration");
            CheckCommonCleanup(plugin, view, entry, room, 0, 1, 1);
        }

        private static void CaseC_TransformBroken()
        {
            ResetWorld();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            NetPickup entry = new NetPickup();
            RoomHandler room = GameManager.Instance.Dungeon.data.first;
            RewardPedestal view = NewView(entry, room, 73);
            plugin.pedestalPickups[view] = entry;
            RoomHandler.unassignedInteractableObjects.Add(view);
            view.transform = null;

            plugin.RetirePedestalView(entry);

            Check(plugin.pedestalRetireRoomMissing == 1, "transform-broken path records diag count");
            string line = DiagLine(plugin.logs);
            Check(line.IndexOf("[diag] pedestal-retire room=missing stage=5 count=1 net=73") >= 0,
                "transform-broken path records stage=5 token");
            Check(room.IsRegistered(view), "transform-broken path skips room deregistration");
            CheckCommonCleanup(plugin, view, entry, room, 0, 1, 1);
        }

        private static void CaseD_TeardownGraphMissing()
        {
            ResetWorld();
            GameManager.Instance = null;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            NetPickup entry = new NetPickup();
            RoomHandler room = new RoomHandler();
            RewardPedestal view = NewView(entry, room, 74);
            plugin.pedestalPickups[view] = entry;
            RoomHandler.unassignedInteractableObjects.Add(view);

            plugin.RetirePedestalView(entry);

            Check(plugin.pedestalRetireRoomMissing == 1, "teardown path records diag count");
            string line = DiagLine(plugin.logs);
            Check(line.IndexOf("[diag] pedestal-retire room=missing stage=2 count=1 net=74") >= 0,
                "teardown path records stage=2 token");
            Check(room.IsRegistered(view), "teardown path skips room deregistration");
            CheckCommonCleanup(plugin, view, entry, room, 0, 1, 1);
        }

        private static void CaseE_SweepResetsAndAccumulates()
        {
            ResetWorld();
            GameManager.Instance = null;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.pedestalRetireRoomMissing = 9;
            NetPickup e1 = new NetPickup();
            NetPickup e2 = new NetPickup();
            RewardPedestal v1 = NewView(e1, null, 75);
            RewardPedestal v2 = NewView(e2, null, 76);
            plugin.pedestalPickups[v1] = e1;
            plugin.pedestalPickups[v2] = e2;
            plugin.replicaPedestals.Add(v1);
            plugin.replicaPedestals.Add(v2);
            v1.m_itemDisplaySprite = null;
            v2.m_itemDisplaySprite = null;

            plugin.ClearPedestalViews();

            Check(plugin.pedestalRetireRoomMissing == 2, "sweep resets counter then accumulates");
            Check(plugin.logs.Count == 2, "sweep emits one diag line per miss");
            Check(plugin.logs[0].IndexOf("count=1") >= 0, "sweep first line count=1");
            Check(plugin.logs[1].IndexOf("count=2") >= 0, "sweep second line count=2");
            Check(plugin.replicaPedestals.Count == 0, "sweep clears replica list");
            Check(UnityEngine.Object.destroyed == 2, "sweep destroys both replica gameobjects");
        }

        public static int Main(string[] args)
        {
            try
            {
                CaseA_RoomValid();
                Console.WriteLine("CASE A room-valid pass");
                CaseD_TeardownGraphMissing();
                Console.WriteLine("CASE D teardown-graph-missing pass");
                CaseB_RoomNull();
                Console.WriteLine("CASE B room-null pass");
                CaseC_TransformBroken();
                Console.WriteLine("CASE C transform-broken pass");
                CaseE_SweepResetsAndAccumulates();
                Console.WriteLine("CASE E sweep-reset pass");
            }
            catch (Exception e)
            {
                Console.WriteLine(e.GetType().Name + ": " + e.Message);
                return 1;
            }
            Console.WriteLine("PEDESTAL-TEARDOWN PASS checks=" + checks);
            return 0;
        }
    }
}
