using System;
using System.Collections.Generic;

namespace TableTests
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(0, 0); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public class Transform
    {
        public Transform parent;
        private Vector3 local;
        public Vector3 position
        {
            get { return parent == null ? local : new Vector3(parent.position.x + local.x, parent.position.y + local.y, parent.position.z + local.z); }
            set { local = parent == null ? value : new Vector3(value.x - parent.position.x, value.y - parent.position.y, value.z - parent.position.z); }
        }
    }
    public class Body
    {
        public bool CanBePushed, fail;
        public Transform transform;
        public Vector2 Velocity;
        public Vector2 localBottomLeft, UnitDimensions = new Vector2(1, 1);
        public Vector2 UnitBottomLeft { get { return (Vector2)transform.position + localBottomLeft; } }
        public void Reinitialize() { if (fail) throw new InvalidOperationException("simulated native body failure"); }
    }
    public class Health { public bool IsDead; }
    public class PlayerController { public Vector2 CenterPosition; public Health healthHaver = new Health(); }
    public class GameManager
    {
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    public class DungeonData { public enum Direction { NORTH, NORTHEAST, EAST, SOUTHEAST, SOUTH, SOUTHWEST, WEST, NORTHWEST } }
    public class FlippableCover
    {
        public int instance, authoredId, flips;
        public bool IsFlipped;
        public bool DelayMoveable;
        public float MoveableDelay = 1f, moveableAt;
        public DungeonData.Direction DirectionFlipped;
        public Transform transform = new Transform();
        public Body specRigidbody = new Body();
        public int GetInstanceID() { return instance; }
        public void ForceSetFlipper(PlayerController player) { }
        public void Flip(DungeonData.Direction direction)
        {
            flips++; IsFlipped = true; DirectionFlipped = direction;
            if (DelayMoveable) moveableAt = Time.time + MoveableDelay;
            else specRigidbody.CanBePushed = true;
        }
        public void CompleteMoveabilityModel()
        {
            if (DelayMoveable && IsFlipped && Time.time >= moveableAt)
                specRigidbody.CanBePushed = true;
        }
    }
    public static class Time { public static float unscaledTime, time; }
    public class Peer { public int assignedSlot; public bool hasPos; public Vector3 netPos; }
    public partial class Product
    {
        public static Product Instance;
        static partial void OnTeleportedObstacleReinitialized(Body obstacle);
        private const int Magic = 123, TableFlipPacketSize = 32, EnvironmentTableSpawn = 1;
        private const byte MsgTableFlip = 0x7c, ProtocolRevision = 78;
        private const byte MaxPeers = 3;
        private const byte EnvironmentSourceState = 1, EnvironmentSourceDrain = 2, EnvironmentSourceReporter = 3, EnvironmentSourceHostPush = 4;
        private const float TablePushReportInterval = 0.1f, TablePushDistanceSq = 0.04f;
        private bool IsClient, replayingTableFlip, HasManualPeer = true;
        private byte mySlot = 1;
        private int manualPeer;
        private float tablePushReportTimer, hostTablePushTimer;
        private long tablePushReports;
        private readonly Dictionary<int, int> environmentTableIdByInstance = new Dictionary<int, int>();
        private readonly Dictionary<int, uint> tableRevisions = new Dictionary<int, uint>();
        private readonly Dictionary<int, byte> tableDirections = new Dictionary<int, byte>();
        private readonly Dictionary<int, Vector2> tableFlipPositions = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, byte> tablePushAuthors = new Dictionary<int, byte>();
        private readonly Dictionary<int, uint> tablePendingPushRevisions = new Dictionary<int, uint>();
        private readonly Dictionary<int, float> tableFlipSentAt = new Dictionary<int, float>();
        private readonly Dictionary<int, byte[]> pendingTableFlips = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly List<KeyValuePair<int, Vector2>> tablePushScratch = new List<KeyValuePair<int, Vector2>>();
        private readonly Dictionary<int, FlippableCover> tables = new Dictionary<int, FlippableCover>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private static bool IsFinite(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
        private static int ComputeEnvironmentId(int kind, FlippableCover cover) { return cover.authoredId; }
        private FlippableCover FindTable(int id, Vector2 position, byte source)
        { FlippableCover table; return tables.TryGetValue(id, out table) ? table : null; }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(packet); }
        private void ReindexTableAfterMove(FlippableCover table) { tables[TableId(table)] = table; }
        private void MarkRemoteTableFlip() { }
        private void EnvironmentTableFlipEpisodeStart(int id) { }
        private void EnvironmentTableFlipEpisodeClear(int id) { }
        private void EnvironmentLogThrottled(string key, string message) { }
        private static int checks;
        private static void Check(bool ok, string name)
        {
            checks++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (!ok) throw new Exception(name);
        }
        private static FlippableCover Table(int id)
        {
            FlippableCover table = new FlippableCover { instance = id, authoredId = id, transform = new Transform { position = new Vector3(1, 1, 0) } };
            table.specRigidbody.transform = table.transform;
            return table;
        }
        private static Product New(bool client, FlippableCover table)
        {
            Product p = new Product { IsClient = client };
            Instance = p;
            p.tables.Add(table.authoredId, table);
            TableId(table);
            return p;
        }
        private static byte[] Pose(int id, uint revision, float x, byte direction)
        {
            byte[] data = new byte[32]; data[7] = ProtocolRevision; data[24] = direction; data[25] = 1;
            Array.Copy(BitConverter.GetBytes(id), 0, data, 8, 4);
            Array.Copy(BitConverter.GetBytes(revision), 0, data, 12, 4);
            Array.Copy(BitConverter.GetBytes(x), 0, data, 16, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, data, 20, 4);
            return data;
        }
        private static void MoveabilityTests()
        {
            Time.time = Time.unscaledTime = 0f;
            FlippableCover immediate = Table(601);
            Product immediateClient = New(true, immediate);
            immediateClient.HandleTableFlip(Pose(601, 1, 5, 0));
            Check(immediate.specRigidbody.CanBePushed, "normal native flip model remains immediately pushable");
            FlippableCover delayed = Table(602);
            delayed.DelayMoveable = true;
            Product delayedClient = New(true, delayed);
            delayedClient.HandleTableFlip(Pose(602, 1, 5, 0));
            Check(delayed.flips == 1 && !delayed.specRigidbody.CanBePushed && delayed.moveableAt == 1f,
                "coffin native delay model is not overridden by initial replay");
            delayedClient.HandleTableFlip(Pose(602, 1, 8, 0));
            Check(delayed.flips == 1 && delayed.transform.position.x == 5,
                "duplicate pose does not replay flip or restart native wait");
            Time.time = Time.unscaledTime = .5f;
            delayedClient.HandleTableFlip(Pose(602, 2, 6, 0));
            Check(delayed.transform.position.x == 6 && delayed.flips == 1 && delayed.moveableAt == 1f
                && !delayed.specRigidbody.CanBePushed, "newer pose preserves in-progress native wait");
            Time.time = Time.unscaledTime = .999f;
            delayed.CompleteMoveabilityModel();
            Check(!delayed.specRigidbody.CanBePushed, "native coroutine model waits until authored delay");
            Time.time = Time.unscaledTime = 1f;
            delayed.CompleteMoveabilityModel();
            Check(delayed.specRigidbody.CanBePushed, "native coroutine model releases push at authored delay");
            GameManager.Instance.PrimaryPlayer.CenterPosition = new Vector2(6.5f, 1);
            delayed.transform.position = new Vector3(6.5f, 1, 0);
            delayedClient.TickClientTablePush(1);
            Check(delayedClient.sent.Count == 1 && BitConverter.ToSingle(delayedClient.sent[0], 16) == 6.5f,
                "completed native wait retains ordinary push reporting");
            Time.time = Time.unscaledTime = 5f;
            FlippableCover late = Table(603);
            late.DelayMoveable = true;
            Product lateClient = New(true, late);
            lateClient.HandleTableFlip(Pose(603, 9, 7, 0));
            Check(late.flips == 1 && late.moveableAt == 6f && !late.specRigidbody.CanBePushed,
                "late first pose still runs native flip model rather than inventing host time");
            Time.time = Time.unscaledTime = 6f;
            late.CompleteMoveabilityModel();
            Check(late.specRigidbody.CanBePushed, "late first pose native model completes its one wait");
        }
        public static void Main()
        {
            for (int direction = 0; direction <= byte.MaxValue; direction++)
                Check(IsEnvironmentDirection((byte)direction) == (direction == 0 || direction == 2 || direction == 4 || direction == 6),
                    "native cardinal direction validation " + direction);
            foreach (byte direction in new byte[] { 0, 2, 4, 6 })
            {
                FlippableCover native = Table(71);
                native.IsFlipped = true;
                native.DirectionFlipped = (DungeonData.Direction)direction;
                Product authority = New(false, native);
                authority.PublishTableFlip(native);
                Check(authority.sent.Count == 1 && authority.sent[0][24] == direction, "host publishes cardinal " + direction);
                FlippableCover replica = Table(71);
                Product receiver = New(true, replica);
                receiver.HandleTableFlip(authority.sent[0]);
                Check(replica.IsFlipped && (byte)replica.DirectionFlipped == direction, "client replays cardinal " + direction);
            }
            FlippableCover table = Table(10);
            Product client = New(true, table);
            table.authoredId = 20;
            Check(TableId(table) == 10, "table identity survives position-derived ID changes");
            client.HandleTableFlip(Pose(10, 3, 5, 0));
            Check(table.IsFlipped && table.flips == 1 && table.transform.position.x == 5,
                "lost initial flip: first newer pose both flips and aligns");
            Check(table.specRigidbody.CanBePushed, "replayed table remains pushable");
            client.HandleTableFlip(Pose(10, 2, 1, 0));
            Check(table.transform.position.x == 5 && client.tableRevisions[10] == 3, "stale pose rejected");
            client.HandleTableFlip(Pose(10, 3, 8, 0));
            Check(table.transform.position.x == 5 && table.flips == 1, "duplicate applied revision ignored");
            client.HandleTableFlip(Pose(10, 4, float.NaN, 0));
            Check(client.tableRevisions[10] == 3, "nonfinite pose rejected before revision update");
            client.HandleTableFlip(Pose(10, 4, 9, 1));
            Check(client.tableRevisions[10] == 3, "invalid direction rejected");
            table.specRigidbody.fail = true;
            client.HandleTableFlip(Pose(10, 4, 6, 0));
            Check(client.pendingTableFlips.ContainsKey(10) && !client.replayingTableFlip, "native apply failure remains pending and releases replay guard");
            table.specRigidbody.fail = false;
            client.HandleTableFlip(Pose(10, 4, 6, 0));
            Check(!client.pendingTableFlips.ContainsKey(10) && table.flips == 1, "same revision retries only when unapplied");
            client.HandleTableFlip(Pose(99, 1, 6, 0));
            Check(client.pendingTableFlips.ContainsKey(99) && table.transform.position.x == 6,
                "missing stable ID does not transfer state to nearby known table");
            FlippableCover late = Table(99);
            client.tables[99] = late;
            client.HandleTableFlip(Pose(99, 1, 7, 0));
            Check(late.IsFlipped && late.transform.position.x == 7 && !client.pendingTableFlips.ContainsKey(99),
                "late table can apply the pending revision");
            GameManager.Instance.PrimaryPlayer.CenterPosition = new Vector2(6, 1);
            table.transform.position = new Vector3(6.5f, 1, 0);
            client.sent.Clear();
            client.TickClientTablePush(1);
            client.TickClientTablePush(1);
            Check(client.sent.Count == 2 && client.tableFlipPositions[10].x == 6,
                "dropped client report retries without advancing authoritative baseline");
            Check(BitConverter.ToUInt32(client.sent[0], 12) == 4 && BitConverter.ToUInt32(client.sent[1], 12) == 4,
                "retry uses the last acknowledged revision");
            GameManager.Instance.PrimaryPlayer.CenterPosition = new Vector2(90, 90);
            client.TickClientTablePush(1);
            Check(client.sent.Count == 2, "distant local player cannot report table drift");
            FlippableCover hostTable = Table(10);
            hostTable.IsFlipped = true;
            Product host = New(false, hostTable);
            host.tableRevisions[10] = 4;
            Peer peer = new Peer { assignedSlot = 1, hasPos = true, netPos = new Vector3(6.5f, 1, 0) };
            host.remotePlayers[1] = peer;
            host.HandleClientTablePush(client.sent[0], peer);
            Check(host.tablePushReports == 1 && hostTable.transform.position.x == 6.5f
                && host.tableRevisions[10] == 5 && host.sent.Count == 1, "host accepts matching push and publishes next revision");
            host.HandleClientTablePush(client.sent[1], peer);
            Check(host.tablePushReports == 1 && host.sent.Count == 1, "duplicate client push cannot overwrite newer revision");
            Instance = client;
            client.HandleTableFlip(host.sent[0]);
            Check(client.tableRevisions[10] == 5 && client.tableFlipPositions[10].x == 6.5f,
                "authoritative reply acknowledges predicted motion");
            GameManager.Instance.PrimaryPlayer.CenterPosition = new Vector2(6.5f, 1);
            client.TickClientTablePush(1);
            Check(client.sent.Count == 2, "acknowledged client stops retrying");
            Instance = host;
            byte[] push = Pose(10, 5, 7, 1); push[6] = 1;
            host.HandleClientTablePush(push, peer);
            Check(host.tablePushReports == 1, "host rejects wrong flip direction");
            push[24] = 0; peer.netPos = new Vector3(90, 90, 0);
            host.HandleClientTablePush(push, peer);
            Check(host.tablePushReports == 1, "host rejects remote player far from claimed pose");
            peer.netPos = new Vector3(7, 1, 0); hostTable.specRigidbody.fail = true;
            host.HandleClientTablePush(push, peer);
            Check(host.sent.Count == 1 && host.tableRevisions[10] == 5 && !host.replayingTableFlip,
                "host native failure does not publish success");
            hostTable.specRigidbody.fail = false;
            host.HandleClientTablePush(push, peer);
            Check(host.tableRevisions[10] == 6, "host retries same base revision after failed apply");
            hostTable.transform.position = new Vector3(8, 1, 0);
            host.TickHostTablePush(1);
            Check(host.tableRevisions[10] == 7 && host.tableFlipPositions[10].x == 8,
                "host fast tick detects native motion without enumerator invalidation");
            host.tableRevisions[10] = uint.MaxValue;
            host.PublishTableFlip(hostTable);
            Check(host.tableRevisions[10] == 1, "host revision wrap avoids zero");
            Instance = client; client.tableRevisions[10] = uint.MaxValue;
            client.HandleTableFlip(Pose(10, 1, 8, 0));
            Check(client.tableRevisions[10] == 1, "client accepts serial-number wrap");
            FlippableCover childTable = Table(42);
            childTable.IsFlipped = true;
            childTable.specRigidbody.transform = new Transform { parent = childTable.transform, position = new Vector3(0.75f, 1, 0) };
            Product physicalHost = New(false, childTable);
            physicalHost.PublishTableFlip(childTable);
            childTable.specRigidbody.transform.position = new Vector3(3.75f, 1, 0);
            physicalHost.TickHostTablePush(1);
            Check(childTable.transform.position.x == 1 && physicalHost.tableFlipPositions[42].x == 3.75f
                && physicalHost.tableRevisions[42] == 2, "child-body motion is detected with a stationary root");
            MoveTableToWorldPosition(childTable, new Vector2(5.75f, 1));
            Check(childTable.specRigidbody.transform.position.x == 5.75f && childTable.transform.position.x == 3,
                "incoming body pose translates root by delta without doubling child displacement");
            Product physicalClient = New(true, childTable);
            physicalClient.HandleTableFlip(Pose(42, 3, 5.75f, 0));
            childTable.specRigidbody.transform.position = new Vector3(6.25f, 1, 0);
            GameManager.Instance.PrimaryPlayer.CenterPosition = new Vector2(6.25f, 1);
            physicalClient.TickClientTablePush(1);
            Check(physicalClient.sent.Count == 1 && BitConverter.ToSingle(physicalClient.sent[0], 16) == 6.25f,
                "client reports actual child-body position instead of stationary root");
            childTable.specRigidbody.transform.position = new Vector3(6.5f, 1, 0);
            byte[] ownAck = Pose(42, 4, 6.25f, 0); ownAck[26] = 1;
            physicalClient.HandleTableFlip(ownAck);
            Check(childTable.specRigidbody.transform.position.x == 6.5f && physicalClient.tableFlipPositions[42].x == 6.25f,
                "own accepted push updates baseline without rewinding live physics");
            physicalClient.HandleTableFlip(Pose(42, 5, 5.75f, 0));
            Check(childTable.specRigidbody.transform.position.x == 5.75f,
                "a different authority update still corrects the body position");
            FlippableCover large = Table(55);
            large.specRigidbody.localBottomLeft = new Vector2(3.75f, 1f);
            large.specRigidbody.UnitDimensions = new Vector2(0.4375f, 2.75f);
            Product largeClient = New(true, large);
            largeClient.HandleTableFlip(Pose(55, 1, 10, 0));
            large.specRigidbody.transform.position = new Vector3(9.5f, 1, 0);
            GameManager.Instance.PrimaryPlayer.CenterPosition = new Vector2(14.25f, 3.375f);
            largeClient.TickClientTablePush(1);
            Check(largeClient.sent.Count == 1,
                "preplaced large-table edge contact reports despite distant body origin");
            FlippableCover hostLarge = Table(55);
            hostLarge.IsFlipped = true;
            hostLarge.specRigidbody.localBottomLeft = large.specRigidbody.localBottomLeft;
            hostLarge.specRigidbody.UnitDimensions = large.specRigidbody.UnitDimensions;
            hostLarge.transform.position = new Vector3(10, 1, 0);
            Product largeHost = New(false, hostLarge);
            largeHost.PublishTableFlip(hostLarge);
            Peer edgePeer = new Peer { assignedSlot = 1, hasPos = true, netPos = new Vector3(14.25f, 3.375f, 0) };
            largeHost.remotePlayers[1] = edgePeer;
            largeHost.HandleClientTablePush(largeClient.sent[0], edgePeer);
            Check(largeHost.tablePushReports == 1 && hostLarge.transform.position.x == 9.5f,
                "host accepts contact against translated collision bounds");
            byte[] farReport = Pose(55, 2, 100, 0); farReport[6] = 1;
            largeHost.HandleClientTablePush(farReport, edgePeer);
            Check(largeHost.tablePushReports == 1, "old-position proximity cannot authorize a distant reported table");
            Instance = largeClient;
            large.specRigidbody.transform.position = new Vector3(9, 1, 0);
            GameManager.Instance.PrimaryPlayer.CenterPosition = new Vector2(90, 90);
            largeClient.TickClientTablePush(1);
            Check(largeClient.sent.Count == 1, "distant player still cannot report a large table");
            MoveabilityTests();
            Console.WriteLine("TABLE_SYNC checks=" + checks + " failures=0 runtime=stubbed-not-real-play");
        }
    }
}
