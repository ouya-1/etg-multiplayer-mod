using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Dungeonator;
public static class BraveTime { public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } } }
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
}
public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
namespace Dungeonator
{
    public class RoomHandler { }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public RoomHandler room;
        public bool CheckInBoundsAndValid(IntVector2 cell) { return cell.x == 14 && cell.y == 22; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return room; }
    }
}
public class PlayerController { public RoomHandler CurrentRoom; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsLoadingLevel;
}
public class SpeculativeRigidbody
{ public Vector2 Velocity; public bool CollideWithOthers = true, CollideWithTileMap = true, enabled = true; }
public partial class AIActor
{
    public string EnemyGuid = "snake";
    public string name { get { return gameObject.name; } }
    public RoomHandler ParentRoom;
    public T[] GetComponentsInChildren<T>(bool inactive) { return gameObject.GetComponentsInChildren<T>(inactive); }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        bool IsClient, hosting, sessionStarted = true;
        sealed class EnemyState { public AIActor actor; public Vector2 net; }
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        AIActor Track(AIActor actor)
        {
            enemyStates[0] = new EnemyState { actor = actor, net = new Vector2(14.75f, 22.25f) };
            return actor;
        }
        AIActor prefab;
        sealed class BashelliskDeathCapture { public BashelliskDeathWire.Frame frame; }
        bool BashelliskCaptureCurrent(BashelliskDeathCapture c) { return c != null; }
        readonly List<byte[]> sent = new List<byte[]>();
        void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        AIActor ResolveEnemyResourcePrefab(string guid) { return guid == "snake" ? prefab : null; }
        readonly List<string> logs = new List<string>();
        void LogBoth(string value) { logs.Add(value); }
        static int checks;
        static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
        static tk2dSprite Sprite(string name)
        {
            var s = new tk2dSprite { Collection = new tk2dSpriteCollectionData { name = name } };
            s.gameObject.components.Add(s); s.gameObject.components.Add(s.renderer); return s;
        }
        static VFXPool Pool(tk2dSprite s)
        { return new VFXPool { effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = s.gameObject } } } } }; }
        static AIActor Actor(RoomHandler room, tk2dSprite s)
        {
            s.gameObject.components.Add(new BashelliskHeadController());
            s.gameObject.components.Add(new BashelliskDeathController());
            s.gameObject.components.Add(new SpeculativeRigidbody());
            return new AIActor { ParentRoom = room, gameObject = s.gameObject };
        }
        static BashelliskDeathWire.Part Part(ushort id, string collection)
        { return new BashelliskDeathWire.Part { Id = id, Collection = BossChildrenWire.Key(collection),
            Flags = 1, X = id + 5, Y = 15, ScaleX = 1, ScaleY = 1, SpriteScaleX = 1, SpriteScaleY = 1, A = 255 }; }
        static BashelliskDeathWire.Frame Frame(uint seq, params BashelliskDeathWire.Part[] parts)
        { return new BashelliskDeathWire.Frame { Enemy = 0, Sequence = seq, Parts = parts }; }
        void Receive(BashelliskDeathWire.Frame f)
        { foreach (byte[] packet in BashelliskDeathWire.Encode(f, ProtocolRevision)) HandleBashelliskDeath(packet); }
        static void Run()
        {
            var room = new RoomHandler(); GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            GameManager.Instance.Dungeon.data.room = room;
            var head = Sprite("head"); var prefab = Actor(room, head);
            var tail = Sprite("tail"); var effect = Sprite("tail-effect");
            prefab.GetComponent<BashelliskHeadController>().segmentPrefabs.Add(new BashelliskSegment {
                gameObject = tail.gameObject, majorBreakable = new MajorBreakable { breakVfx = Pool(effect) } });
            var client = new EtgMultiplayerPlugin { IsClient = true, prefab = prefab };
            var host = new EtgMultiplayerPlugin { hosting = true };
            var frame = Frame(1, Part(0, "head"), Part(1, "tail"));
            host.PublishBashelliskCapture(new BashelliskDeathCapture { frame = frame }, BashelliskDeathWire.Encode(frame, ProtocolRevision));
            foreach (byte[] packet in host.sent) client.HandleBashelliskDeath(packet);
            client.TickBashelliskDeathStreams();
            Check(GameObject.created.Count == 0, "wire alone cannot draw");
            var actor = client.Track(Actor(null, Sprite("head")));
            Check(client.TryBeginBashelliskDeathView(0, actor), "native terminal provenance");
            Check(actor.ParentRoom == null && client.bashelliskDeathStreams[0].room == room,
                "unregistered replica admitted to authoritative room");
            client.TickBashelliskDeathStreams();
            Check(actor.gameObject.destroyed && !actor.gameObject.GetComponent<SpeculativeRigidbody>().enabled
                && !actor.gameObject.GetComponent<Renderer>().enabled, "ordinary actor retired");
            Check(GameObject.created.Count == 2 && GameObject.created.All(g => !g.destroyed), "actual view creates head and tail");
            var oldTail = GameObject.created[1];
            client.Receive(Frame(2, Part(0, "head"), Part(2, "tail-effect")));
            client.TickBashelliskDeathStreams();
            Check(oldTail.destroyed && GameObject.created.Count == 3
                && GameObject.created[2].GetComponent<tk2dSprite>().Collection == effect.Collection,
                "authored pool effect replaces destroyed segment");
            client.Receive(frame); client.TickBashelliskDeathStreams();
            Check(GameObject.created.Count == 3, "old pose cannot restore body");
            var end = Frame(3); end.Ended = true;
            client.Receive(end); client.TickBashelliskDeathStreams();
            Check(GameObject.created.All(g => g.destroyed), "terminal clears actual sprites");
            Check(!head.gameObject.destroyed && !effect.gameObject.destroyed && head.renderer.enabled,
                "native resources untouched");
            client.ClearBashelliskDeathStreams();
            Check(client.TryBeginBashelliskDeathView(0, client.Track(Actor(null, Sprite("head")))),
                "second unregistered replica admitted");
            client.Receive(Frame(1, Part(0, "head"))); client.TickBashelliskDeathStreams();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = new RoomHandler();
            client.TickBashelliskDeathStreams();
            Check(GameObject.created.All(g => g.destroyed), "room departure removes actual sprites");
            client.ClearBashelliskDeathStreams(); GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            Check(client.TryBeginBashelliskDeathView(0, client.Track(Actor(null, Sprite("head")))),
                "resource failure scenario admitted");
            client.Receive(Frame(1, Part(0, "head"))); client.TickBashelliskDeathStreams();
            int count = GameObject.created.Count;
            client.Receive(Frame(2, Part(0, "head"), Part(3, "not-declared"))); client.TickBashelliskDeathStreams();
            Check(GameObject.created.Count == count && GameObject.created.All(g => g.destroyed)
                && client.bashelliskDeathStreams[0].closed && client.logs.Count(message => message.Contains("Bashellisk death draw failed")) == 1,
                "bad resource closes whole actual view without partial creation");
            // Long-body receive side: independent of the capture fixture, using declared sprite resources.
            client.ClearBashelliskDeathStreams();
            GameObject.created.Clear();
            var longParts = Enumerable.Range(0, 102).Select(i => Part((ushort)i, i < 3 ? "head" : "tail")).ToArray();
            byte[][] chunks = BashelliskDeathWire.Encode(Frame(1, longParts), ProtocolRevision);
            Check(client.TryBeginBashelliskDeathView(0, client.Track(Actor(room, Sprite("head")))), "long-body terminal admitted");
            for (int i = chunks.Length - 1; i > 0; --i) client.HandleBashelliskDeath(chunks[i]);
            client.TickBashelliskDeathStreams();
            Check(GameObject.created.Count == 0, "partial long-body frame creates no sprite");
            client.HandleBashelliskDeath(chunks[0]); client.TickBashelliskDeathStreams();
            Check(GameObject.created.Count == 102 && GameObject.created.All(go => go.GetComponent<tk2dSprite>().renderer.enabled),
                "complete long-body frame creates all 102 visible sprite endpoints");
            client.ClearBashelliskDeathStreams();

            // Observe actual view results, independently of transport ticks and successful assembly.
            client.logs.Clear();
            client.Receive(new BashelliskDeathWire.Frame { Enemy = 0, Sequence = 1, Ended = true,
                Parts = new BashelliskDeathWire.Part[0] });
            actor = client.Track(Actor(room, Sprite("head")));
            Check(client.TryBeginBashelliskDeathView(0, actor) && actor.gameObject.destroyed
                && client.bashelliskDeathStreams[0].view == null, "early end still retires replica without view");
            int earlyCreates = client.logs.Count(line => line.StartsWith("Bashellisk death view created"));

            client.ClearBashelliskDeathStreams(); client.logs.Clear();
            Check(client.TryBeginBashelliskDeathView(0, client.Track(Actor(room, Sprite("head")))), "fresh diagnostic view admitted");
            client.TickBashelliskDeathStreams(); // admitted, no frame yet
            int creates = client.logs.Count(line => line.StartsWith("Bashellisk death view created"));
            for (uint seq = 1; seq <= 4; seq++)
            {
                var part = Part(0, "head"); part.X = seq;
                client.Receive(Frame(seq, part));
                for (int tick = 0; tick < 3; tick++) client.TickBashelliskDeathStreams();
            }
            float fourthX = GameObject.created.Last().GetComponent<tk2dSprite>().transform.position.x;
            Check(fourthX == 4f, "quota does not stop the fourth sprite pose: x=" + fourthX);
            string[] applied = client.logs.Where(line => line.StartsWith("Bashellisk death view apply")).ToArray();

            client.ClearBashelliskDeathStreams(); client.logs.Clear();
            Check(client.TryBeginBashelliskDeathView(0, client.Track(Actor(room, Sprite("head")))), "failure diagnostic view admitted");
            client.Receive(Frame(1, Part(0, "not-declared"))); client.TickBashelliskDeathStreams();
            int failedApplies = client.logs.Count(line => line.StartsWith("Bashellisk death view apply"));
            int errors = client.logs.Count(line => line.StartsWith("Bashellisk death draw failed"));
            Console.WriteLine("VIEW-LOG earlyCreates=" + earlyCreates + " creates=" + creates + " failedApplies=" + failedApplies
                + " drawErrors=" + errors + " applied=[" + string.Join("; ", applied) + "]");
            Check(earlyCreates == 0 && creates == 1, "creation logged only for a constructed view");
            Check(applied.Length == 3 && applied[0].Contains(" seq=1 ") && applied[1].Contains(" seq=2 ")
                && applied[2].Contains(" seq=3 "), "apply logs are the first three distinct accepted frames");
            Check(failedApplies == 0 && errors == 1 && client.bashelliskDeathStreams[0].view == null,
                "failed first draw logs only the failure and releases the view");
            Console.WriteLine("BASHELLISK-LIFECYCLE PASS checks=" + checks + " nativeUnityExecution=False");
        }
        public static void Main()
        { try { Run(); } catch (Exception e) { Console.WriteLine("FAIL " + e.Message); Environment.Exit(1); } }
    }
}
