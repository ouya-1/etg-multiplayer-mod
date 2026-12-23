using System;
using System.Collections.Generic;
using UnityEngine;
public static class BraveTime
{
#if DEATH_GAME_CLOCK
    public static float ScaledTimeSinceStartup;
#else
    public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } }
#endif
}
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public struct Vector2 { public static Vector2 zero; public float x, y; }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public class Renderer { public bool enabled = true; }
    public class GameObject { public bool destroyed; }
    public class Object { public static void Destroy(GameObject go) { go.destroyed = true; } }
}
public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
namespace Dungeonator {
    public class RoomHandler { }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData {
        public RoomHandler room;
        public bool valid = true;
        public int lookups;
        public bool CheckInBoundsAndValid(IntVector2 cell) { return valid && cell.x == 14 && cell.y == 22; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { lookups++; return room; }
    }
}
public class PlayerController { public Dungeonator.RoomHandler CurrentRoom; }
public class BashelliskHeadController { }
public class SpeculativeRigidbody
{ public Vector2 Velocity; public bool CollideWithOthers = true, CollideWithTileMap = true, enabled = true; }
public class AIActor
{
    public string EnemyGuid = "snake";
    public string name = "EtgmEnemy_stub";
    public bool snake = true;
    public GameObject gameObject = new GameObject();
    public Dungeonator.RoomHandler ParentRoom;
    public SpeculativeRigidbody body = new SpeculativeRigidbody();
    public Renderer renderer = new Renderer();
    public T GetComponent<T>() where T : class
    { return snake && typeof(T) == typeof(BashelliskHeadController) ? new BashelliskHeadController() as T : null; }
    public T[] GetComponentsInChildren<T>(bool inactive)
    { return typeof(T) == typeof(Renderer) ? new[] { (T)(object)renderer } : new[] { (T)(object)body }; }
}
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}
namespace EtgMultiplayer
{
    public class BashelliskDeathResources : IDisposable
    {
        public static BashelliskDeathResources last;
        public bool disposed;
        public BashelliskDeathResources(AIActor prefab)
        { if (prefab == null) throw new Exception("missing prefab"); last = this; }
        public void Dispose() { disposed = true; }
    }
    public class BashelliskDeathVisual : IDisposable
    {
        public bool disposed;
        public int applied;
        public static bool fail, failConstruct;
        public BashelliskDeathVisual(ushort id, BashelliskDeathResources resources)
        { if (failConstruct) throw new Exception("construct failure"); }
        public bool Apply(BashelliskDeathWire.Frame frame, bool assembled)
        { if (fail) throw new Exception("draw failure"); applied++; return true; }
        public void Dispose() { disposed = true; }
    }
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        bool IsClient, hosting = true, sessionStarted = true;
        sealed class EnemyState { public AIActor actor; public Vector2 net; }
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        AIActor Track(AIActor actor, int id = 0)
        {
            enemyStates[id] = new EnemyState { actor = actor, net = new Vector2 { x = 14.75f, y = 22.25f } };
            return actor;
        }
        sealed class BashelliskDeathCapture { public BashelliskDeathWire.Frame frame; public bool current = true; }
        bool BashelliskCaptureCurrent(BashelliskDeathCapture capture) { return capture != null && capture.current; }
        readonly List<byte[]> sent = new List<byte[]>();
        void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        AIActor ResolveEnemyResourcePrefab(string guid) { return guid == "snake" ? new AIActor() : null; }
        void LogBoth(string text) { }
        static int checks;
        static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
        static BashelliskDeathWire.Frame Frame(uint seq, ushort id = 0, bool end = false, int count = 0)
        {
            var parts = new BashelliskDeathWire.Part[count];
            for (int i = 0; i < count; i++) parts[i] = new BashelliskDeathWire.Part { Id = (ushort)i, Collection = 1 };
            return new BashelliskDeathWire.Frame { Enemy = id, Sequence = seq, Ended = end, Parts = parts };
        }
        static byte[] Packet(uint seq, ushort id = 0, bool end = false)
        { return BashelliskDeathWire.Encode(Frame(seq, id, end), ProtocolRevision)[0]; }
        static void Run()
        {
            var host = new EtgMultiplayerPlugin();
            var capture = new BashelliskDeathCapture { frame = Frame(1, 0, false, 22) };
            var packets = BashelliskDeathWire.Encode(capture.frame, ProtocolRevision);
            host.PublishBashelliskCapture(capture, packets);
            Check(object.ReferenceEquals(packets[0], host.sent[0]) && object.ReferenceEquals(packets[1], host.sent[1]), "sampled chunks published directly");
            Check(host.sent.Count == 2, "host publishes all complete-frame chunks");
            host.IsClient = true; host.PublishBashelliskCapture(capture, packets);
            Check(host.sent.Count == 2, "client cannot publish");
            host.IsClient = false; host.sessionStarted = false; host.PublishBashelliskCapture(capture, packets);
            Check(host.sent.Count == 2, "session required");
            host.sessionStarted = true; capture.current = false; host.PublishBashelliskCapture(capture, packets);
            Check(host.sent.Count == 2, "stale capture cannot publish");
            host.HandleBashelliskDeath(Packet(1));
            Check(host.bashelliskDeathStreams.Count == 0, "host cannot receive");
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.HandleBashelliskDeath(host.sent[0]);
            Check(client.bashelliskDeathStreams[0].frame == null, "partial snapshot not exposed");
            client.HandleBashelliskDeath(host.sent[1]);
            Check(client.bashelliskDeathStreams[0].frame.Parts.Length == 22, "complete snapshot exposed");
            client.HandleBashelliskDeath(Packet(1));
            Check(client.bashelliskDeathStreams[0].frame.Parts.Length == 22, "duplicate does not erase parts");
            Time.unscaledTime = 7;
            client.HandleBashelliskDeath(Packet(2));
            Check(client.bashelliskDeathStreams[0].expiresAt == 8, "new frames cannot extend lifetime");
            Time.unscaledTime = 8; client.TickBashelliskDeathStreams();
            Check(client.bashelliskDeathStreams[0].closed && client.bashelliskDeathStreams[0].frame == null,
                "deadline clears snapshot and closes owner");
            client.HandleBashelliskDeath(Packet(3));
            Check(client.bashelliskDeathStreams[0].frame == null, "late frame cannot reopen expired owner");
            client.ClearBashelliskDeathStreams(); Time.unscaledTime = 0;
            client.HandleBashelliskDeath(Packet(1, 0, true));
            client.HandleBashelliskDeath(Packet(2));
            Check(client.bashelliskDeathStreams[0].frame.Ended, "terminal cannot reopen");
            client.ClearBashelliskDeathStreams(); client.HandleBashelliskDeath(Packet(1));
            Check(!client.bashelliskDeathStreams[0].closed, "world reset allows new owner lifetime");
            GameManager.Instance.IsLoadingLevel = true; client.HandleBashelliskDeath(Packet(1, 1));
            Check(!client.bashelliskDeathStreams.ContainsKey(1), "loading rejects admission");
            GameManager.Instance.IsLoadingLevel = false;
            client.HandleBashelliskDeath(new byte[20]);
            Check(client.bashelliskDeathStreams.Count == 1, "invalid packet takes no capacity");
            for (ushort i = 1; i <= 32; i++) client.HandleBashelliskDeath(Packet(1, i));
            Check(client.bashelliskDeathStreams.Count == 32 && !client.bashelliskDeathStreams.ContainsKey(32),
                "bounded owner slots");
            client.ClearBashelliskDeathStreams();
            var room = new Dungeonator.RoomHandler();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            GameManager.Instance.Dungeon.data.room = room;
            var actor = client.Track(new AIActor());
            client.HandleBashelliskDeath(Packet(1));
            client.TickBashelliskDeathStreams();
            Check(client.bashelliskDeathStreams[0].view == null && !actor.gameObject.destroyed,
                "early packet alone cannot take live actor");
            Check(client.TryBeginBashelliskDeathView(0, actor) && actor.gameObject.destroyed
                && !actor.body.CollideWithOthers && !actor.body.CollideWithTileMap && !actor.body.enabled
                && !actor.renderer.enabled, "terminal retires only replica after provenance");
            Check(actor.ParentRoom == null && client.bashelliskDeathStreams[0].room == room,
                "unregistered replica uses authoritative room");
            var view = client.bashelliskDeathStreams[0].view;
            var resources = client.bashelliskDeathStreams[0].resources;
            client.TickBashelliskDeathStreams();
            Check(view.applied == 1, "early complete frame applied after terminal");
            client.HandleBashelliskDeath(Packet(2, 0, true)); client.TickBashelliskDeathStreams();
            Check(view.disposed && client.bashelliskDeathStreams[0].view == null, "end disposes view");
            Check(resources.disposed && client.bashelliskDeathStreams[0].resources == null, "end disposes resource catalog");
            client.ClearBashelliskDeathStreams();
            Check(client.TryBeginBashelliskDeathView(0, client.Track(new AIActor { ParentRoom = room })), "terminal before packet admitted");
            view = client.bashelliskDeathStreams[0].view;
            resources = client.bashelliskDeathStreams[0].resources;
            client.TickBashelliskDeathStreams();
            Check(view.applied == 0, "no inferred frame");
            client.HandleBashelliskDeath(Packet(1)); client.TickBashelliskDeathStreams();
            Check(view.applied == 1, "late frame applied");
            GameManager.Instance.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
            client.TickBashelliskDeathStreams();
            Check(view.disposed && client.bashelliskDeathStreams[0].closed, "departure closes view");
            Check(resources.disposed, "departure disposes resource catalog");
            client.ClearBashelliskDeathStreams(); GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            client.TryBeginBashelliskDeathView(0, client.Track(new AIActor { ParentRoom = room }));
            view = client.bashelliskDeathStreams[0].view;
            resources = client.bashelliskDeathStreams[0].resources;
            GameManager.Instance.Dungeon = new Dungeonator.Dungeon();
            client.TickBashelliskDeathStreams();
            Check(view.disposed, "world replacement closes view");
            Check(resources.disposed, "world replacement disposes resource catalog");
            client.ClearBashelliskDeathStreams();
            GameManager.Instance.Dungeon.data.room = room;
            client.TryBeginBashelliskDeathView(0, client.Track(new AIActor { ParentRoom = room }));
            view = client.bashelliskDeathStreams[0].view;
            resources = client.bashelliskDeathStreams[0].resources;
            client.HandleBashelliskDeath(Packet(1)); BashelliskDeathVisual.fail = true;
            client.TickBashelliskDeathStreams(); BashelliskDeathVisual.fail = false;
            Check(view.disposed && client.bashelliskDeathStreams[0].closed, "draw failure closes view");
            Check(resources.disposed, "draw failure disposes resource catalog");
            client.ClearBashelliskDeathStreams();
            actor = client.Track(new AIActor { ParentRoom = room, EnemyGuid = "invalid" });
            Check(!client.TryBeginBashelliskDeathView(0, actor) && !actor.gameObject.destroyed
                && actor.body.enabled && actor.renderer.enabled, "resource failure preserves ordinary fallback");
            Check(!client.TryBeginBashelliskDeathView(2, client.Track(new AIActor { ParentRoom = room, snake = false }, 2)),
                "other species not intercepted");
            client.ClearBashelliskDeathStreams();
            client.TryBeginBashelliskDeathView(0, client.Track(new AIActor { ParentRoom = room }));
            view = client.bashelliskDeathStreams[0].view;
            resources = client.bashelliskDeathStreams[0].resources;
            client.ClearBashelliskDeathStreams();
            Check(view.disposed, "reset disposes view");
            Check(resources.disposed, "reset disposes resource catalog");
            client.TryBeginBashelliskDeathView(0, client.Track(new AIActor { ParentRoom = room }));
            view = client.bashelliskDeathStreams[0].view;
            resources = client.bashelliskDeathStreams[0].resources;
            Time.unscaledTime = 8; client.TickBashelliskDeathStreams();
            Check(view.disposed && client.bashelliskDeathStreams[0].closed, "deadline disposes owned view");
            Check(resources.disposed, "deadline disposes resource catalog");
            client.ClearBashelliskDeathStreams(); Time.unscaledTime = 0;
            client.HandleBashelliskDeath(Packet(1, 0, true));
            actor = client.Track(new AIActor { ParentRoom = room });
            Check(client.TryBeginBashelliskDeathView(0, actor) && actor.gameObject.destroyed
                && client.bashelliskDeathStreams[0].view == null, "end before terminal never creates stale view");
            client.ClearBashelliskDeathStreams();
            client.TryBeginBashelliskDeathView(0, client.Track(new AIActor { ParentRoom = room }));
            view = client.bashelliskDeathStreams[0].view;
            resources = client.bashelliskDeathStreams[0].resources;
            client.sessionStarted = false; client.TickBashelliskDeathStreams();
            Check(view.disposed, "session end closes view");
            Check(resources.disposed, "session end disposes resource catalog");
            client.sessionStarted = true;
            client.ClearBashelliskDeathStreams();
            actor = client.Track(new AIActor { ParentRoom = new Dungeonator.RoomHandler() });
            Check(client.TryBeginBashelliskDeathView(0, actor)
                && client.bashelliskDeathStreams[0].room == room, "stale native room cannot override authority");
            client.ClearBashelliskDeathStreams();
            actor = client.Track(new AIActor { ParentRoom = room });
            var replacement = new AIActor { ParentRoom = room };
            Check(!client.TryBeginBashelliskDeathView(0, replacement) && !replacement.gameObject.destroyed
                && client.bashelliskDeathStreams.Count == 0, "replacement cannot borrow terminal provenance");
            client.enemyStates.Clear();
            Check(!client.TryBeginBashelliskDeathView(0, actor) && client.bashelliskDeathStreams.Count == 0,
                "unknown actor cannot allocate death view");
            client.Track(actor);
            GameManager.Instance.Dungeon.data.valid = false;
            int lookups = GameManager.Instance.Dungeon.data.lookups;
            Check(!client.TryBeginBashelliskDeathView(0, actor) && client.bashelliskDeathStreams.Count == 0
                && GameManager.Instance.Dungeon.data.lookups == lookups, "invalid cell cannot resolve room");
            GameManager.Instance.Dungeon.data.valid = true;
            client.enemyStates[0].net.x = -10;
            Check(!client.TryBeginBashelliskDeathView(0, actor), "out of bounds authoritative position rejected");
            client.Track(actor);
            GameManager.Instance.Dungeon.data.room = null;
            Check(!client.TryBeginBashelliskDeathView(0, actor) && !actor.gameObject.destroyed
                && actor.body.enabled && actor.renderer.enabled, "unresolved room preserves fallback");
            GameManager.Instance.Dungeon.data = null;
            Check(!client.TryBeginBashelliskDeathView(0, actor), "missing dungeon data rejected");
            client.ClearBashelliskDeathStreams();
            GameManager.Instance.Dungeon.data = new Dungeonator.DungeonData { room = room };
            actor = client.Track(new AIActor());
            BashelliskDeathVisual.failConstruct = true;
            Check(!client.TryBeginBashelliskDeathView(0, actor) && !actor.gameObject.destroyed,
                "constructor failure preserves ordinary fallback");
            BashelliskDeathVisual.failConstruct = false;
            Check(BashelliskDeathResources.last.disposed && client.bashelliskDeathStreams[0].resources == null,
                "constructor failure disposes catalog without view");
            Console.WriteLine("BASHELLISK-DEATH-TRANSPORT PASS checks=" + checks + " nativeNetworkExecution=False");
        }
        public static void Main()
        {
            try { Run(); }
            catch (Exception error) { Console.WriteLine("FAIL " + error.Message); Environment.Exit(1); }
        }
    }
}
