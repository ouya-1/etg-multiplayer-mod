using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public struct Vector2 { public float x, y; public static Vector2 zero; }
    public struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public class Renderer { public bool enabled = true; }
    public class GameObject { public bool destroyed; public bool activeInHierarchy { get { return true; } } }
    public class Object { public static void Destroy(GameObject go) { go.destroyed = true; } }
}
public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
namespace Dungeonator
{
    public class RoomHandler { }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public RoomHandler room;
        public bool CheckInBoundsAndValid(IntVector2 cell) { return cell.x == 4 && cell.y == 5; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return room; }
    }
}
public class PlayerController { public Dungeonator.RoomHandler CurrentRoom; }
public class DraGunIntroDoer { }
public class DraGunController { }
public class AIActor
{
    public string EnemyGuid = "dragun";
    public GameObject gameObject = new GameObject();
    public Dungeonator.RoomHandler ParentRoom;
    public T GetComponent<T>() where T : class
    { return typeof(T) == typeof(DraGunIntroDoer) ? new DraGunIntroDoer() as T : null; }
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
    public class DragunIntroResources
    {
        public static bool fail;
        public readonly List<GameObject> DeclaredParticles = new List<GameObject>();
        public List<GameObject> LiveRoots() { return new List<GameObject> { new GameObject() }; }
        public DragunIntroResources(AIActor prefab) { if (prefab == null) throw new Exception("missing prefab"); }
    }
    public class DragunIntroSampler
    {
        uint sequence;
        public DragunIntroSampler(IEnumerable<GameObject> particles) { }
        public DragunIntroWire.Frame Sample(ushort id, IEnumerable<GameObject> roots, bool ended)
        {
            return Sample(id, roots, ended, null);
        }
        // #92 G1: the capture asks for the near-death screen snapshot and passes it with the
        // frame; the transport stub keeps the lane's shape without inventing screen records.
        public DragunIntroWire.Part[] SampleScreen(AIActor actor) { return null; }
        public DragunIntroWire.Frame Sample(ushort id, IEnumerable<GameObject> roots, bool ended,
            DragunIntroWire.Part[] screen)
        {
            byte[][] packets;
            return Sample(id, roots, ended, screen, out packets);
        }
        public DragunIntroWire.Frame Sample(ushort id, IEnumerable<GameObject> roots, bool ended,
            DragunIntroWire.Part[] screen, out byte[][] packets)
        {
            if (DragunIntroResources.fail && !ended) throw new InvalidOperationException("sample failure");
            var frame = new DragunIntroWire.Frame { Enemy = id, Sequence = ++sequence, Ended = ended,
                Parts = ended ? new DragunIntroWire.Part[0] : new[] { new DragunIntroWire.Part { Id = 1, Collection = 1 } } };
            packets = DragunIntroWire.Encode(frame, WireProtocol.Revision);
            return frame;
        }
    }
    public class DragunIntroVisual : IDisposable
    {
        public bool disposed;
        public int applied;
        public uint lastSequence;
        public Func<bool> YieldToDeathView;
        // #318/room-customAmbient: the transport hands the replica's room to the visual, which owns
        // no actor. The stub only has to accept the assignment.
        public Dungeonator.RoomHandler CurrentRoom { get; set; }
        public int RoomAmbientMirrors { get { return 0; } }
        public static bool fail;
        public DragunIntroVisual(ushort id, DragunIntroResources resources) { }
        public void Apply(DragunIntroWire.Frame frame, bool assembled)
        { if (fail) throw new InvalidOperationException("draw failure"); applied++; lastSequence = frame.Sequence; }
        public void Dispose() { disposed = true; }
    }
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        bool IsClient, hosting = true, sessionStarted = true;
        readonly List<byte[]> sent = new List<byte[]>();
        void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        AIActor ResolveEnemyResourcePrefab(string guid) { return guid == "dragun" ? new AIActor() : null; }
        readonly Dictionary<int, AIActor> stubActors = new Dictionary<int, AIActor>();
        class EnemyState { public AIActor actor; public string guid="dragun"; public int floor = 1; public Vector2 net = new Vector2 { x = 4, y = 5 }; }
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        Dictionary<int, EnemyState> hostBossCandidates { get { return enemyStates; } }
        bool HasLiveBosses { get { return hostBossCandidates.Count != 0; } }
        readonly HashSet<int> tombstones = new HashSet<int>();
        int hostFloorCounter = 1;
        bool canCreate = true;
        bool CanCreateEnemyDummies() { return canCreate; }
        bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        void Bind(int id, AIActor actor) { stubActors[id] = actor; enemyStates[id] = new EnemyState { actor = actor }; }
        bool TryGetBossChildrenActor(int id, out AIActor actor) { return stubActors.TryGetValue(id, out actor); }
        bool verboseLogs;
        readonly List<string> logs = new List<string>();
        void LogBoth(string text) { logs.Add(text); }
        // #92 G1: the near-death lane yields the fade while the 0xAF death view owns Pixelator.
        object bossDeathView;
        static int checks;
        static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
        static DragunIntroWire.Frame Frame(uint seq, ushort id = 0, bool end = false, int count = 0)
        {
            var parts = new DragunIntroWire.Part[count];
            for (int i = 0; i < count; i++) parts[i] = new DragunIntroWire.Part { Id = (ushort)(i + 1), Collection = 1 };
            return new DragunIntroWire.Frame { Enemy = id, Sequence = seq, Ended = end, Parts = parts };
        }
        static byte[] Packet(uint seq, ushort id = 0, bool end = false, int count = 0)
        { return DragunIntroWire.Encode(Frame(seq, id, end, count), ProtocolRevision)[0]; }
        static void RunLogDiagnostics()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            Time.unscaledTime = 0f;
            client.HandleDragunIntro(Packet(1));
            client.dragunIntroApplyOk++;
            client.LogDragunIntroApply();
            Check(client.logs.Count == 0, "quiet omits normal Dragun success detail");
            Time.unscaledTime = 1f;
            client.dragunIntroApplyActorMissing++;
            client.LogDragunIntroApply();
            Check(client.logs.Count == 1 && client.logs[0].Contains("actorMissing=1"), "quiet reports first missing actor promptly");
            Time.unscaledTime = 2f;
            client.dragunIntroApplyResourceMissing++;
            client.LogDragunIntroApply();
            Check(client.logs.Count == 2 && client.logs[1].Contains("resourceMissing=1"), "quiet reports a new unresolved resource despite existing cadence");
            client.dragunIntroApplyActorMissing++;
            Time.unscaledTime = 11f;
            client.LogDragunIntroApply();
            Check(client.logs.Count == 2, "recurring same-kind failures remain bounded");
            Time.unscaledTime = 12f;
            client.LogDragunIntroApply();
            Check(client.logs.Count == 3 && client.logs[2].Contains("actorMissing=2"), "changed failure totals are reported at the next window");
            Time.unscaledTime = 22f;
            client.LogDragunIntroApply();
            Check(client.logs.Count == 3, "unchanged faults and ordinary success do not repeat");
            client.ClearDragunIntroStreams();
            client.HandleDragunIntro(Packet(1));
            client.dragunIntroApplyActorMissing++;
            client.LogDragunIntroApply();
            Check(client.logs.Count == 4 && client.logs[3].Contains("actorMissing=1"), "new world reports first fault again");
            client.verboseLogs = true;
            Time.unscaledTime = 32f;
            client.LogDragunIntroApply();
            Check(client.logs.Count == 5, "verbose preserves periodic Dragun detail");
            Time.unscaledTime = 0f;
            Console.WriteLine("DRAGUN-QUIET checks=8 failures=0");
        }

        static void Run()
        {
            RunLogDiagnostics();
            var host = new EtgMultiplayerPlugin();
            var packets = DragunIntroWire.Encode(Frame(1, 0, false, 22), ProtocolRevision);
            host.PublishDragunIntroFrame(packets);
            Check(object.ReferenceEquals(packets[0], host.sent[0]) && object.ReferenceEquals(packets[1], host.sent[1]), "sampled chunks published directly");
            Check(host.sent.Count == 2, "host publishes all complete-frame chunks");
            host.IsClient = true; host.PublishDragunIntroFrame(packets);
            Check(host.sent.Count == 2, "client cannot publish");
            host.IsClient = false; host.sessionStarted = false; host.PublishDragunIntroFrame(packets);
            Check(host.sent.Count == 2, "session required");
            host.sessionStarted = true;
            host.HandleDragunIntro(Packet(1));
            Check(host.dragunIntroStreams.Count == 0, "host cannot receive");

            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.HandleDragunIntro(host.sent[0]);
            Check(client.dragunIntroStreams[0].Frame == null, "partial snapshot not exposed");
            client.HandleDragunIntro(host.sent[1]);
            Check(client.dragunIntroStreams[0].Frame.Parts.Length == 22, "complete snapshot exposed");

            // Freshness follows only complete, newer frames, never duplicate/partial input.
            Time.unscaledTime = .1f;
            client.HandleDragunIntro(Packet(2, 0, false, 5));
            float fresh = client.dragunIntroStreams[0].FreshUntil;
            Time.unscaledTime = .2f;
            client.HandleDragunIntro(Packet(2, 0, false, 5));
            client.HandleDragunIntro(Packet(1, 0, false, 5));
            client.HandleDragunIntro(Packet(3, 0, false, 22));
            Check(client.dragunIntroStreams[0].FreshUntil == fresh, "duplicate stale partial cannot refresh freshness");
            Time.unscaledTime = 1; client.TickDragunIntroStreams();
            Check(!client.dragunIntroStreams[0].Closed && client.dragunIntroStreams[0].View == null,
                "stale view hidden without resetting order");
            client.HandleDragunIntro(Packet(2, 0, false, 5));
            Check(client.dragunIntroStreams[0].FreshUntil == fresh, "stale packet cannot resume hidden view");
            Time.unscaledTime = 200;
            client.HandleDragunIntro(Packet(4, 0, false, 5));
            Check(client.dragunIntroStreams[0].FreshUntil > 200 && !client.dragunIntroStreams[0].Closed,
                "live actor effects are not truncated by arbitrary lifetime");

            // Terminal frame disposes immediately and cannot be reopened.
            client.ClearDragunIntroStreams(); Time.unscaledTime = 0;
            var terminalRoom = new Dungeonator.RoomHandler();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = terminalRoom;
            GameManager.Instance.Dungeon.data.room = terminalRoom;
            client.HandleDragunIntro(Packet(1, 0, false, 5));
            client.Bind(0, new AIActor());
            client.TryApplyDragunIntroFrame(0, client.dragunIntroStreams[0]);
            var terminalView = client.dragunIntroStreams[0].View;
            Check(terminalView != null && !terminalView.disposed, "owner had a live view before terminal");
            client.HandleDragunIntro(Packet(2, 0, true));
            Check(client.dragunIntroStreams[0].Closed, "terminal frame closes owner");
            Check(terminalView.disposed, "terminal frame disposes the live view immediately");
            Check(client.dragunIntroStreams[0].World == null && client.dragunIntroStreams[0].Room == null
                && client.dragunIntroStreams[0].Actor == null, "terminal releases closed world room actor references");
            client.HandleDragunIntro(Packet(3, 0, false, 5));
            Check(client.dragunIntroStreams[0].Closed && client.dragunIntroStreams[0].Frame.Ended,
                "terminal cannot reopen");

            // World reset drops retained history; a fresh owner is admitted.
            client.ClearDragunIntroStreams();
            Check(client.dragunIntroStreams.Count == 0, "world reset clears retained history");
            client.HandleDragunIntro(Packet(1, 0, false, 5));
            Check(client.dragunIntroStreams.ContainsKey(0) && !client.dragunIntroStreams[0].Closed,
                "world reset allows new owner lifetime");

            // Invalid/loading packets take no capacity; bounded owner slots.
            GameManager.Instance.IsLoadingLevel = true; client.HandleDragunIntro(Packet(1, 1));
            Check(!client.dragunIntroStreams.ContainsKey(1), "loading rejects admission");
            GameManager.Instance.IsLoadingLevel = false;
            int before = client.dragunIntroStreams.Count;
            client.HandleDragunIntro(new byte[20]);
            Check(client.dragunIntroStreams.Count == before, "invalid packet takes no capacity");
            for (ushort i = 1; i <= 33; i++) client.HandleDragunIntro(Packet(1, i));
            Check(client.dragunIntroStreams.Count == 32 && !client.dragunIntroStreams.ContainsKey(33),
                "bounded owner slots");

            // Apply gates: authoritative room, actor replacement, draw-once.
            client.ClearDragunIntroStreams();
            var room = new Dungeonator.RoomHandler();
            var other = new Dungeonator.RoomHandler();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            GameManager.Instance.Dungeon = new Dungeonator.Dungeon();
            GameManager.Instance.Dungeon.data.room = other;
            client.HandleDragunIntro(Packet(1, 0, false, 5));
            var actor = new AIActor { ParentRoom = room };
            client.Bind(0, actor);
            Check(!client.TryApplyDragunIntroFrame(0, client.dragunIntroStreams[0]),
                "actor outside authoritative room is rejected");
            actor = new AIActor();
            GameManager.Instance.Dungeon.data.room = room;
            client.Bind(0, actor);
            Check(client.TryApplyDragunIntroFrame(0, client.dragunIntroStreams[0]),
                "authoritative room admits the view");
            Check(!client.TryApplyDragunIntroFrame(0, client.dragunIntroStreams[0]),
                "accepted sequence is drawn only once");
            Check(client.dragunIntroStreams[0].View.applied == 1,
                "view applied exactly once for one sequence");
            var replacement = new AIActor { ParentRoom = room };
            var priorView = client.dragunIntroStreams[0].View;
            client.Bind(0, replacement);
            client.HandleDragunIntro(Packet(2, 0, false, 5));
            Check(client.TryApplyDragunIntroFrame(0, client.dragunIntroStreams[0]) == false,
                "actor replacement is rejected");
            Check(priorView.disposed && client.dragunIntroStreams[0].Closed,
                "replacement closes and disposes bound view");
            Check(client.dragunIntroStreams[0].World == null && client.dragunIntroStreams[0].Room == null
                && client.dragunIntroStreams[0].Actor == null, "replacement releases closed identity references");
            client.HandleDragunIntro(Packet(3, 0, false, 5));
            Check(client.dragunIntroStreams[0].Frame.Sequence == 2, "closed owner rejects newer packets");

            // Draw failure closes the owner and disposes the view.
            DragunIntroVisual.fail = true;
            client.ClearDragunIntroStreams(); client.Bind(0, new AIActor());
            client.HandleDragunIntro(Packet(1, 0, false, 5));
            var view = client.dragunIntroStreams[0].View;
            client.TryApplyDragunIntroFrame(0, client.dragunIntroStreams[0]);
            Check(client.dragunIntroStreams[0].Closed, "draw failure closes owner");
            Check(client.dragunIntroStreams[0].World == null && client.dragunIntroStreams[0].Room == null
                && client.dragunIntroStreams[0].Actor == null, "draw failure releases closed identity references");
            DragunIntroVisual.fail = false;

            // Departure (room change) closes the owner; world reset disposes views.
            client.ClearDragunIntroStreams();
            client.Bind(0, new AIActor());
            client.HandleDragunIntro(Packet(1, 0, false, 5));
            client.TryApplyDragunIntroFrame(0, client.dragunIntroStreams[0]);
            view = client.dragunIntroStreams[0].View;
            GameManager.Instance.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
            client.TickDragunIntroStreams();
            Check(view.disposed && client.dragunIntroStreams[0].Closed, "departure closes and disposes view");
            Check(client.dragunIntroStreams[0].World == null && client.dragunIntroStreams[0].Room == null
                && client.dragunIntroStreams[0].Actor == null, "room departure releases closed identity references");
            client.ClearDragunIntroStreams();
            Check(client.dragunIntroStreams.Count == 0, "reset disposes retained views");
            client.tombstones.Add(5);
            client.HandleDragunIntro(Packet(1, 5));
            Check(!client.dragunIntroStreams.ContainsKey(5), "tombstone takes no owner capacity");
            var freshClient = new EtgMultiplayerPlugin { IsClient = true };
            GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            GameManager.Instance.Dungeon.data.room = room;
            freshClient.Bind(0, new AIActor());
            Time.unscaledTime = 0;
            freshClient.HandleDragunIntro(Packet(1, 0, false, 5));
            freshClient.TickDragunIntroStreams();
            var staleView = freshClient.dragunIntroStreams[0].View;
            Time.unscaledTime = 1;
            freshClient.TickDragunIntroStreams();
            Check(staleView.disposed && freshClient.dragunIntroStreams[0].View == null,
                "freshness expiration disposes actual live view");
            Check(freshClient.dragunIntroStreams[0].World == GameManager.Instance.Dungeon
                && freshClient.dragunIntroStreams[0].Room == room
                && freshClient.dragunIntroStreams[0].Actor == freshClient.stubActors[0],
                "freshness expiration retains world room actor identity");
            freshClient.HandleDragunIntro(Packet(1, 0, false, 5));
            freshClient.TickDragunIntroStreams();
            Check(freshClient.dragunIntroStreams[0].View == null, "duplicate cannot redraw expired picture");
            freshClient.HandleDragunIntro(Packet(2, 0, false, 5));
            freshClient.TickDragunIntroStreams();
            Check(freshClient.dragunIntroStreams[0].View != null
                && !object.ReferenceEquals(staleView, freshClient.dragunIntroStreams[0].View),
                "newer authoritative frame recovers from packet loss");
            freshClient.tombstones.Add(0);
            freshClient.TickDragunIntroStreams();
            Check(freshClient.dragunIntroStreams[0].Closed && freshClient.dragunIntroStreams[0].View == null,
                "native tombstone disposes active view");
            Check(freshClient.dragunIntroStreams[0].World == null && freshClient.dragunIntroStreams[0].Room == null
                && freshClient.dragunIntroStreams[0].Actor == null, "native tombstone releases closed identity references");
            freshClient.ClearDragunIntroStreams(); freshClient.tombstones.Clear();
            Time.unscaledTime = 0;
            freshClient.HandleDragunIntro(Packet(1));
            var departedStream = freshClient.dragunIntroStreams[0];
            var departedAssembler = departedStream.Assembler;
            var departedFrame = departedStream.Frame;
            GameManager.Instance.Dungeon = new Dungeonator.Dungeon();
            freshClient.TickDragunIntroStreams();
            Check(departedStream.Closed && departedStream.World == null && departedStream.Room == null
                && departedStream.Actor == null, "unbound stream releases departed world");
            freshClient.HandleDragunIntro(Packet(2));
            Check(object.ReferenceEquals(freshClient.dragunIntroStreams[0], departedStream)
                && object.ReferenceEquals(departedStream.Assembler, departedAssembler)
                && object.ReferenceEquals(departedStream.Frame, departedFrame), "released world keeps same closed tombstone and ordering");
            freshClient.ClearDragunIntroStreams();
            GameManager.Instance.Dungeon.data.room = room;
            freshClient.Bind(0, new AIActor());
            freshClient.HandleDragunIntro(Packet(1, 0, false, 5));
            freshClient.TickDragunIntroStreams();
            var boundActor = freshClient.dragunIntroStreams[0].Actor;
            Time.unscaledTime = 1;
            freshClient.TickDragunIntroStreams();
            freshClient.Bind(0, new AIActor());
            freshClient.HandleDragunIntro(Packet(2, 0, false, 5));
            freshClient.TickDragunIntroStreams();
            Check(boundActor != null && freshClient.dragunIntroStreams[0].Closed
                && freshClient.dragunIntroStreams[0].View == null, "freshness-hidden actor replacement cannot rebind");
            RunCapture();

            Console.WriteLine("DRAGUN-INTRO-TRANSPORT PASS checks=" + checks + " nativeNetworkExecution=False");
        }
        static void RunCapture()
        {
            var host = new EtgMultiplayerPlugin();
            Time.unscaledTime = 0;
            host.Bind(2, new AIActor());
            host.TickDragunIntroCaptures();
            Check(host.sent.Count == 1 && host.dragunIntroCaptures.Count == 1, "capture emits native live roots");
            host.TickDragunIntroCaptures();
            Check(host.sent.Count == 1, "capture sample interval bounded");
            Time.unscaledTime = 200;
            host.TickDragunIntroCaptures();
            Check(host.sent.Count == 2 && !host.dragunIntroCaptures[2].closed, "capture survives long live boss");
            host.enemyStates[2].actor = new AIActor();
            host.TickDragunIntroCaptures();
            Check(host.dragunIntroCaptures[2].closed && host.sent.Count == 3
                && (host.sent[2][5] & DragunIntroWire.End) != 0, "capture replacement ends exactly once");
            host.TickDragunIntroCaptures();
            Check(host.sent.Count == 3, "closed capture cannot reopen on replacement");
            host.ClearDragunIntroCaptures();
            host.TickDragunIntroCaptures();
            Check(!host.dragunIntroCaptures[2].closed, "capture reset permits new world owner");
            host.tombstones.Add(2);
            host.TickDragunIntroCaptures();
            Check(host.dragunIntroCaptures[2].closed, "capture native tombstone ends stream");
            host.ClearDragunIntroCaptures(); host.tombstones.Clear();
            host.canCreate = false; host.TickDragunIntroCaptures();
            Check(host.dragunIntroCaptures.Count == 0, "unavailable world admits no capture");
            host.canCreate = true; host.IsClient = true; host.TickDragunIntroCaptures();
            Check(host.dragunIntroCaptures.Count == 0, "client never captures");
            host.IsClient = false; DragunIntroResources.fail = true;
            host.TickDragunIntroCaptures();
            Check(host.dragunIntroCaptures[2].closed && host.dragunIntroCaptureErrors == 1,
                "capture error publishes terminal and retains closed slot");
            DragunIntroResources.fail = false;
            int failedCount = host.sent.Count;
            Time.unscaledTime += 1;
            host.TickDragunIntroCaptures();
            Check(host.sent.Count == failedCount, "closed capture cannot reopen after failure");
            host.ClearDragunIntroCaptures();
            host.enemyStates.Clear();
            for (int i = 0; i < 40; i++) host.Bind(i, new AIActor());
            host.TickDragunIntroCaptures();
            Check(host.dragunIntroCaptures.Count == 32, "capture owner capacity bounded");
            host.hostFloorCounter++;
            host.TickDragunIntroCaptures();
            bool allClosed = true;
            foreach (var entry in host.dragunIntroCaptures.Values) allClosed &= entry.closed;
            Check(allClosed, "floor change closes all host captures");
        }
        public static void Main()
        {
            try { Run(); }
            catch (Exception error) { Console.WriteLine("FAIL " + error.Message); Environment.Exit(1); }
        }
    }
}
