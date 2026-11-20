using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

// Independent CLR harness for the #23/#25 empty-state (idle telegraph) hot paths.
//
// tests/test_telegraph_idle.ps1 extracts the real product members below by unique
// Roslyn member match (verbatim source spans; nothing here is hand-copied) and
// compiles them together with the real pure-managed wire/protocol sources:
//   TickEnemyExplosionVisuals, DestroyExplosionView, ExplosionSend/ExplosionView
//       (src/EtgMultiplayerEnemyExplosionVisuals.cs)
//   TickStatueTrailClient, StatueTrailAssembler, statueTrailPending/statueTrailReplay
//       (src/EtgMultiplayerStatueTrail.cs)
//   IsEnemyTombstoned                                   (src/EtgMultiplayerWorld.cs)
//   DrainAuthoredAudioPlaybackCleanup, AuthoredAudioPlaybackEmitter,
//   authoredAudioPlaybackCleanup/Busy/Cleaning/Failures
//       (src/EtgMultiplayerAuthoredAudioPlayback.cs)
//   ProtocolRevision                                    (src/EtgMultiplayerIdentity.cs)
//   AuthoredAudioDeliveryInbox/Wire, EnemyExplosionWire, StatueTrailWire,
//   TombstoneLedger, WireProtocol, ReliableStream*      (compiled verbatim)
//
// Unity (GameObject/Object/Time), Dungeonator (RoomHandler/RoomArea/IntVector2),
// Wwise (AkSoundEngine/AKRESULT), the StatueTrail draw/destroy/failure sink, the
// GameManager/PlayerController/AIActor accessors and the session/permission gates
// in this file are DOUBLES. This harness proves control flow and CLR thread
// allocations; it is not Unity rendering, audio playback, transport behaviour,
// native frame time or an in-game acceptance.

namespace UnityEngine
{
    public class Object
    {
        public string name = "";
        public static int destroyCalls;
        public static Object lastDestroyed;
        public static Action<Object> destroyHook;
        public static void Destroy(Object target)
        {
            destroyCalls++;
            lastDestroyed = target;
            TelegraphProbe.Ops.Add("destroy:" + target.name);
            Action<Object> hook = destroyHook;
            if (hook != null) hook(target);
        }
    }

    public class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public GameObject() { }
        public GameObject(string objectName) { name = objectName; }
        public void SetActive(bool value) { activeInHierarchy = value; }
    }

    public static class Time
    {
        public static float unscaledTime;
    }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int xValue, int yValue) { x = xValue; y = yValue; }
    }

    public sealed class RoomArea
    {
        public IntVector2 basePosition;
    }

    public sealed class RoomHandler
    {
        public RoomArea area = new RoomArea();
    }
}

public sealed class PlayerController
{
    public Dungeonator.RoomHandler CurrentRoom;
}

public sealed class HealthHaver
{
    public bool IsDead;
}

public sealed class AIActor
{
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public HealthHaver healthHaver = new HealthHaver();
}

public sealed class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
}

public static class BraveTime
{
    public static float ScaledTimeSinceStartup { get { return UnityEngine.Time.unscaledTime; } }
}

public enum AKRESULT
{
    AK_Success = 0,
    AK_Failure = 1
}

public static class AkSoundEngine
{
    public static AKRESULT unregisterResult = AKRESULT.AK_Success;
    public static void StopAll(UnityEngine.GameObject target)
    {
        TelegraphProbe.Ops.Add("stopall:" + target.name);
    }
    public static AKRESULT UnregisterGameObj(UnityEngine.GameObject target)
    {
        TelegraphProbe.Ops.Add("unregister:" + target.name);
        return unregisterResult;
    }
}

public static class TelegraphProbe
{
    public static readonly List<string> Ops = new List<string>();
    public static void Reset() { Ops.Clear(); }
    public static int Count(string prefix)
    {
        int total = 0;
        for (int i = 0; i < Ops.Count; i++) if (Ops[i].StartsWith(prefix, StringComparison.Ordinal)) total++;
        return total;
    }
    public static int IndexOf(string op)
    {
        for (int i = 0; i < Ops.Count; i++) if (string.Equals(Ops[i], op, StringComparison.Ordinal)) return i;
        return -1;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ---- fixture-owned state and gates (doubles, not extracted product code) ----
        private bool IsClient = true, hosting, sessionStarted = true;
        private bool canCreateDummies = true, replicaInRoom = true, drawThrows;
        private int myFloor = 3;
        private long explosionObserved, explosionWarningsObserved, explosionObservationErrors;
        private bool authoredAudioDeliveryNeedsBaseline;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, float> removedEnemyIds = new Dictionary<int, float>();
        private readonly TombstoneLedger exactDeadEnemyIds = new TombstoneLedger();
        private int packetsSent, logLines, statueTrailDrawn, statueTrailViewsDestroyed;
        private int statueTrailFailedCount, lastStatueTrailDrawnId;
        private string lastLogLine;

        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor;
        }

        private bool CanCreateEnemyDummies() { return canCreateDummies; }
        private bool BroadcastWorldPacket(byte[] packet) { packetsSent++; return true; }
        private void LogBoth(string message) { logLines++; lastLogLine = message; }
        private bool StatueEyeReplicaInRoom(EnemyState state, Dungeonator.RoomHandler room) { return replicaInRoom; }
        private void DrawStatueTrail(int id, AIActor actor, StatueTrailWire.Frame frame)
        {
            statueTrailDrawn++;
            lastStatueTrailDrawnId = id;
            if (drawThrows) throw new InvalidOperationException("fixture draw sink failed");
        }
        private void DestroyStatueTrailView(int id) { statueTrailViewsDestroyed++; }
        private void StatueTrailFailed(Exception error) { statueTrailFailedCount++; }

        // ---- harness ----
        private static int checks, failures;
        private static Func<long> allocatedBytes;
        private static uint[] arraySink;
        private static List<uint> listSink;
        private static byte[] byteSink;
        private static int intSink;

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }

        private static void Case(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }

        private static long Measure(string name, int iterations, Action action)
        {
            Require(allocatedBytes != null, "CLR per-thread allocation counter unavailable.");
            for (int i = 0; i < 128; i++) action();
            long started = Stopwatch.GetTimestamp();
            long before = allocatedBytes();
            for (int i = 0; i < iterations; i++) action();
            long bytes = allocatedBytes() - before;
            double ms = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
            Console.WriteLine("PERF " + name + " iterations=" + iterations + " allocatedBytes=" + bytes
                + " elapsedMs=" + ms.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));
            return bytes;
        }

        private static void ResetDoubles()
        {
            UnityEngine.Object.destroyCalls = 0;
            UnityEngine.Object.lastDestroyed = null;
            UnityEngine.Object.destroyHook = null;
            TelegraphProbe.Reset();
            AkSoundEngine.unregisterResult = AKRESULT.AK_Success;
            GameManager.HasInstance = false;
            GameManager.Instance = null;
            UnityEngine.Time.unscaledTime = 100f;
        }

        private static Dungeonator.RoomHandler RoomAt(int x, int y)
        {
            Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
            room.area.basePosition = new Dungeonator.IntVector2(x, y);
            return room;
        }

        private static EnemyExplosionWire.Frame ExplosionFrame(uint sequence, byte kind, int roomX, int roomY)
        {
            uint tick = unchecked((uint)Environment.TickCount);
            return new EnemyExplosionWire.Frame {
                Kind = kind, Sequence = sequence, Enemy = new Guid("01234567-89ab-cdef-1020-304050607080"),
                Component = 0, RoomX = roomX, RoomY = roomY, CreatedMs = tick, SentMs = tick,
                ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f };
        }

        private static bool TickNear(uint value)
        {
            return Math.Abs(unchecked((int)(value - unchecked((uint)Environment.TickCount)))) <= 2000;
        }

        private static byte[] DeliveryPacket(ulong stream, ulong sequence, string label)
        {
            AuthoredAudioDeliveryWire.Frame frame = new AuthoredAudioDeliveryWire.Frame();
            frame.Kind = AuthoredAudioDeliveryWire.Event;
            frame.Site = 1;
            frame.Stream = stream;
            frame.Sequence = sequence;
            frame.CaptureSequence = sequence;
            frame.OwnerLease = 7;
            frame.EmitterLease = 9;
            frame.OwnerId = 3;
            frame.CreatedMs = 5;
            frame.X = 1f; frame.Y = 2f; frame.Z = 3f;
            frame.Guid = "guid-" + label;
            frame.Name = "event-" + label;
            return AuthoredAudioDeliveryWire.Encode(frame, WireProtocol.Revision);
        }

        private static byte[] OpenPacket(ulong stream)
        {
            AuthoredAudioDeliveryWire.Frame frame = new AuthoredAudioDeliveryWire.Frame();
            frame.Kind = AuthoredAudioDeliveryWire.Open;
            frame.Stream = stream;
            return AuthoredAudioDeliveryWire.Encode(frame, WireProtocol.Revision);
        }

        private static AuthoredAudioPlaybackEmitter Emitter(string label, bool nativeFlags)
        {
            return new AuthoredAudioPlaybackEmitter {
                gameObject = new UnityEngine.GameObject(label),
                registrationAttempted = nativeFlags,
                registered = nativeFlags,
                postAttempted = nativeFlags };
        }

        // One replay entry with an EMPTY pending table: the guard under test only skips
        // the pending snapshot copy, so the replay pass must still run.
        private static EtgMultiplayerPlugin TrailPlugin(AIActor actor, int floor, int enemyId, float at)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { myFloor = floor };
            plugin.enemyStates[enemyId] = new EnemyState { actor = actor, floor = floor };
            plugin.statueTrailReplay[(ushort)enemyId] = new StatueTrailWire.Replay.Entry {
                Sequence = (uint)enemyId + 1, At = at,
                Frame = new StatueTrailWire.Frame { Enemy = (ushort)enemyId, Sequence = (uint)enemyId + 1, Level = 1 } };
            return plugin;
        }

        private static bool OpBefore(string first, string second)
        {
            int left = TelegraphProbe.IndexOf(first), right = TelegraphProbe.IndexOf(second);
            return left >= 0 && right >= 0 && left < right;
        }

        public static int Main()
        {
            MethodInfo counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            if (counter != null) allocatedBytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);

            Case("allocation-counter-and-zero-length-array-calibration", delegate {
                Dictionary<uint, int> empty = new Dictionary<uint, int>();
                List<uint> emptyList = new List<uint>();
                long emptyKeys = Measure("calib-newlist-from-empty-keys", 5000,
                    delegate { listSink = new List<uint>(empty.Keys); });
                long emptyToArray = Measure("calib-empty-list-toarray", 5000,
                    delegate { arraySink = emptyList.ToArray(); });
                long zeroArray = Measure("calib-zero-length-uint-array", 5000,
                    delegate { arraySink = new uint[0]; });
                long listShell = Measure("calib-bare-list-shell", 5000,
                    delegate { listSink = new List<uint>(); });
                SortedDictionary<ulong, byte[]> sorted = new SortedDictionary<ulong, byte[]>();
                long sortedScan = Measure("calib-empty-sorted-values-scan", 5000, delegate {
                    int seen = 0;
                    foreach (byte[] item in sorted.Values) seen++;
                    intSink = seen;
                });
                Console.WriteLine("CALIB newlist-from-empty-keys=" + emptyKeys
                    + " empty-list-toarray=" + emptyToArray + " zero-length-array=" + zeroArray
                    + " bare-list-shell=" + listShell + " empty-sorted-values-scan=" + sortedScan);
                EtgMultiplayerPlugin probe = new EtgMultiplayerPlugin();
                long dummyGate = Measure("calib-fixture-gate-double", 5000, delegate {
                    bool allowed = probe.CanCreateEnemyDummies();
                    if (allowed) intSink++;
                });
                long dummySink = Measure("calib-fixture-sink-doubles", 5000, delegate {
                    bool replica = probe.StatueEyeReplicaInRoom(null, null);
                    probe.BroadcastWorldPacket(null);
                    probe.LogBoth("fixture probe");
                    probe.DrawStatueTrail(1, null, null);
                    probe.DestroyStatueTrailView(1);
                    probe.StatueTrailFailed(null);
                    if (replica) intSink++;
                });
                Console.WriteLine("CALIB doubles gate-double=" + dummyGate + " sink-doubles=" + dummySink);
                Require(zeroArray > 0, "A fresh zero-length array must allocate; the counter looks blind: " + zeroArray);
                Require(listShell > 0, "A fresh List shell must allocate; the counter looks blind: " + listShell);
                Require(dummyGate == 0 && dummySink == 0,
                    "Fixture doubles allocate, so measured bytes cannot be attributed to product text: "
                    + dummyGate + "/" + dummySink);
                GC.KeepAlive(listSink); GC.KeepAlive(arraySink); GC.KeepAlive(intSink);
            });

            // ---- TickEnemyExplosionVisuals ----
            Case("explosion-empty-client-tick-allocates-nothing", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin {
                    IsClient = true, sessionStarted = true, canCreateDummies = true, explosionDiagAt = float.MaxValue };
                long bytes = Measure("explosion-empty-tick-client", 5000,
                    delegate { plugin.TickEnemyExplosionVisuals(); });
                Require(plugin.explosionViews.Count == 0 && plugin.explosionSends.Count == 0,
                    "Fixture expected empty explosion tables.");
                Require(plugin.packetsSent == 0 && plugin.logLines == 0, "Empty client tick produced traffic or logs.");
                Require(bytes == 0, "Empty client explosion tick allocated " + bytes + " bytes over 5000 calls.");
            });

            Case("explosion-empty-host-tick-allocates-nothing", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin {
                    IsClient = false, hosting = true, sessionStarted = true, canCreateDummies = true,
                    explosionPulseAt = float.MaxValue, explosionDiagAt = float.MaxValue };
                long bytes = Measure("explosion-empty-tick-host-pulse-suppressed", 5000,
                    delegate { plugin.TickEnemyExplosionVisuals(); });
                Require(plugin.explosionViews.Count == 0 && plugin.explosionSends.Count == 0,
                    "Fixture expected empty explosion tables.");
                Require(bytes == 0, "Empty host explosion tick allocated " + bytes + " bytes over 5000 calls.");
            });

            Case("explosion-empty-table-still-pulses-and-logs", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin {
                    IsClient = false, hosting = true, sessionStarted = true, canCreateDummies = true,
                    explosionPulseAt = 0f, explosionDiagAt = float.MaxValue };
                host.TickEnemyExplosionVisuals();
                Require(host.packetsSent == 1, "Empty view/send tables suppressed the host pulse.");
                Require(host.explosionPulseAt == 100f + 0.2f, "Pulse cadence changed: " + host.explosionPulseAt);
                host.TickEnemyExplosionVisuals();
                Require(host.packetsSent == 1, "Pulse repeated inside its cadence.");
                UnityEngine.Time.unscaledTime = 100.25f;
                host.TickEnemyExplosionVisuals();
                Require(host.packetsSent == 2, "Pulse did not resume after its cadence elapsed.");

                EtgMultiplayerPlugin logger = new EtgMultiplayerPlugin {
                    IsClient = true, sessionStarted = true, explosionDiagAt = 0f, explosionReceived = 1 };
                UnityEngine.Time.unscaledTime = 100f;
                logger.TickEnemyExplosionVisuals();
                Require(logger.logLines == 1 && logger.lastLogLine != null && logger.lastLogLine.Contains("views=0"),
                    "Empty view table blocked the native explosion diagnostics log.");
                Require(logger.explosionDiagAt == 110f, "Diagnostics cadence changed: " + logger.explosionDiagAt);
                logger.TickEnemyExplosionVisuals();
                Require(logger.logLines == 1, "Diagnostics logged again inside its cadence.");
            });

            Case("explosion-retransmit-expire-and-pulse-with-non-empty-sends", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin {
                    IsClient = false, hosting = true, sessionStarted = true, canCreateDummies = true,
                    explosionPulseAt = float.MaxValue, explosionDiagAt = float.MaxValue };
                ExplosionSend due = new ExplosionSend {
                    frame = ExplosionFrame(7, EnemyExplosionWire.Blast, 1, 2), next = 99f, expires = 200f };
                ExplosionSend waiting = new ExplosionSend {
                    frame = ExplosionFrame(8, EnemyExplosionWire.Blast, 1, 2), next = 100.5f, expires = 200f };
                ExplosionSend stale = new ExplosionSend {
                    frame = ExplosionFrame(9, EnemyExplosionWire.Blast, 1, 2), next = 99f, expires = 99f };
                due.frame.SentMs = unchecked((uint)(Environment.TickCount - 10000));
                waiting.frame.SentMs = 17;
                plugin.explosionSends.Add(due);
                plugin.explosionSends.Add(waiting);
                plugin.explosionSends.Add(stale);
                plugin.TickEnemyExplosionVisuals();
                Require(plugin.explosionSends.Count == 2 && plugin.explosionSends[0] == due && plugin.explosionSends[1] == waiting,
                    "Send table order or expiry changed: count=" + plugin.explosionSends.Count);
                Require(plugin.packetsSent == 1, "Retransmit of one due send changed: packets=" + plugin.packetsSent);
                Require(due.next == 100f + 0.20f, "Retransmit next-at changed: " + due.next);
                Require(TickNear(due.frame.SentMs) && waiting.frame.SentMs == 17,
                    "Retransmit did not refresh SentMs, or refreshed an undue send.");
                plugin.explosionPulseAt = 99f;
                plugin.TickEnemyExplosionVisuals();
                Require(plugin.packetsSent == 2, "Pulse did not fire with a non-empty send table: " + plugin.packetsSent);
                Require(plugin.explosionSends.Count == 2, "Second tick mutated the send table unexpectedly.");
            });

            Case("explosion-view-scan-room-permission-and-lifetime-preserved", delegate {
                ResetDoubles();
                Dungeonator.RoomHandler room = RoomAt(5, 6);
                GameManager.HasInstance = true;
                GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { CurrentRoom = room } };
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin {
                    IsClient = true, sessionStarted = true, canCreateDummies = true, explosionDiagAt = float.MaxValue };
                UnityEngine.GameObject keptGo = new UnityEngine.GameObject("kept-go");
                UnityEngine.GameObject ownedChild = new UnityEngine.GameObject("owned-child");
                plugin.explosionViews[1] = new ExplosionView {
                    go = keptGo, owned = new UnityEngine.GameObject[] { ownedChild, null },
                    roomX = 5, roomY = 6, expires = 200f };
                plugin.explosionViews[2] = new ExplosionView { go = null, roomX = 5, roomY = 6, expires = 200f };
                plugin.explosionViews[3] = new ExplosionView {
                    go = new UnityEngine.GameObject("wrong-room"), roomX = 7, roomY = 6, expires = 200f };
                plugin.explosionViews[4] = new ExplosionView {
                    go = new UnityEngine.GameObject("expired"), roomX = 5, roomY = 6, expires = 50f };
                plugin.TickEnemyExplosionVisuals();
                Require(plugin.explosionViews.Count == 1 && plugin.explosionViews.ContainsKey(1),
                    "View lifetime gates changed: count=" + plugin.explosionViews.Count);
                Require(UnityEngine.Object.destroyCalls == 2,
                    "Invalid views were not destroyed once each: " + UnityEngine.Object.destroyCalls);

                plugin.TickEnemyExplosionVisuals();
                Require(plugin.explosionViews.Count == 1 && UnityEngine.Object.destroyCalls == 2,
                    "A live in-room view was destroyed by a repeated tick.");

                plugin.canCreateDummies = false;
                plugin.TickEnemyExplosionVisuals();
                Require(plugin.explosionViews.Count == 0 && UnityEngine.Object.destroyCalls == 4,
                    "Permission loss did not destroy the owned view tree: " + UnityEngine.Object.destroyCalls);
                Require(!keptGo.activeInHierarchy && !ownedChild.activeInHierarchy,
                    "Owned view objects were left active after destruction.");

                EtgMultiplayerPlugin sessions = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = false };
                sessions.explosionViews[9] = new ExplosionView {
                    go = new UnityEngine.GameObject("session-off"), roomX = 5, roomY = 6, expires = 200f };
                sessions.TickEnemyExplosionVisuals();
                Require(sessions.explosionViews.Count == 0, "Inactive session kept an explosion view.");

                GameManager.HasInstance = false;
                EtgMultiplayerPlugin noPlayer = new EtgMultiplayerPlugin {
                    IsClient = true, sessionStarted = true, canCreateDummies = true };
                noPlayer.explosionViews[9] = new ExplosionView {
                    go = new UnityEngine.GameObject("no-player"), roomX = 5, roomY = 6, expires = 200f };
                noPlayer.TickEnemyExplosionVisuals();
                Require(noPlayer.explosionViews.Count == 0, "Missing player room kept an explosion view.");
            });

            // ---- TickStatueTrailClient ----
            Case("statue-trail-empty-pending-and-replay-allocates-nothing", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Dungeonator.RoomHandler room = RoomAt(5, 6);
                long bytes = Measure("statue-trail-empty-tick", 5000,
                    delegate { plugin.TickStatueTrailClient(100f, room); });
                Require(plugin.statueTrailPending.Count == 0 && plugin.statueTrailReplay.Count == 0,
                    "Fixture expected empty trail tables.");
                Require(plugin.statueTrailDrawn == 0 && plugin.statueTrailViewsDestroyed == 0,
                    "Empty trail tick drew or destroyed views.");
                AIActor actor = new AIActor();
                actor.gameObject.activeInHierarchy = true;
                EtgMultiplayerPlugin replayOnly = TrailPlugin(actor, 3, 21, 99.9f);
                long replayBytes = Measure("statue-trail-empty-pending-replay-live-tick", 5000,
                    delegate { replayOnly.TickStatueTrailClient(100f, room); });
                Require(replayOnly.statueTrailPending.Count == 0 && replayOnly.statueTrailDrawn == 5000 + 128,
                    "Replay did not keep drawing with an empty pending table: drawn=" + replayOnly.statueTrailDrawn);
                Require(bytes == 0, "Empty trail client tick allocated " + bytes + " bytes over 5000 calls.");
                Require(replayBytes == 0, "Replay-only trail tick allocated " + replayBytes + " bytes over 5000 calls.");
            });

            Case("statue-trail-replay-draws-and-clears-with-empty-pending", delegate {
                ResetDoubles();
                Dungeonator.RoomHandler room = RoomAt(5, 6);
                AIActor actor = new AIActor();
                actor.gameObject.activeInHierarchy = true;
                actor.healthHaver.IsDead = false;

                EtgMultiplayerPlugin live = TrailPlugin(actor, 3, 11, 99.9f);
                live.TickStatueTrailClient(100f, room);
                Require(live.statueTrailDrawn == 1 && live.lastStatueTrailDrawnId == 11 && live.statueTrailViewsDestroyed == 0,
                    "Empty pending table suppressed replay drawing: drawn=" + live.statueTrailDrawn);

                EtgMultiplayerPlugin stale = TrailPlugin(actor, 3, 11, 99.0f);
                stale.TickStatueTrailClient(100f, room);
                Require(stale.statueTrailDrawn == 0 && stale.statueTrailViewsDestroyed == 1,
                    "Stale replay entry was drawn or not cleared: drawn=" + stale.statueTrailDrawn
                    + " destroyed=" + stale.statueTrailViewsDestroyed);

                EtgMultiplayerPlugin gone = TrailPlugin(null, 3, 12, 99.9f);
                gone.TickStatueTrailClient(100f, room);
                Require(gone.statueTrailDrawn == 0 && gone.statueTrailViewsDestroyed == 1,
                    "Missing actor no longer cleared the trail view.");

                AIActor dead = new AIActor();
                dead.healthHaver.IsDead = true;
                EtgMultiplayerPlugin corpse = TrailPlugin(dead, 3, 13, 99.9f);
                corpse.TickStatueTrailClient(100f, room);
                Require(corpse.statueTrailDrawn == 0 && corpse.statueTrailViewsDestroyed == 1,
                    "Dead actor no longer cleared the trail view.");

                AIActor inactive = new AIActor();
                inactive.gameObject.activeInHierarchy = false;
                EtgMultiplayerPlugin hidden = TrailPlugin(inactive, 3, 14, 99.9f);
                hidden.TickStatueTrailClient(100f, room);
                Require(hidden.statueTrailDrawn == 0 && hidden.statueTrailViewsDestroyed == 1,
                    "Inactive actor replica no longer cleared the trail view.");

                EtgMultiplayerPlugin otherFloor = TrailPlugin(new AIActor(), 3, 15, 99.9f);
                otherFloor.myFloor = 4;
                otherFloor.TickStatueTrailClient(100f, room);
                Require(otherFloor.statueTrailDrawn == 0 && otherFloor.statueTrailViewsDestroyed == 1,
                    "Floor gate changed: drawn=" + otherFloor.statueTrailDrawn);

                EtgMultiplayerPlugin otherRoom = TrailPlugin(actor, 3, 16, 99.9f);
                otherRoom.replicaInRoom = false;
                otherRoom.TickStatueTrailClient(100f, room);
                Require(otherRoom.statueTrailDrawn == 0 && otherRoom.statueTrailViewsDestroyed == 1,
                    "Replica-in-room gate changed: drawn=" + otherRoom.statueTrailDrawn);

                EtgMultiplayerPlugin failing = TrailPlugin(actor, 3, 17, 99.9f);
                failing.drawThrows = true;
                failing.TickStatueTrailClient(100f, room);
                Require(failing.statueTrailDrawn == 1 && failing.statueTrailViewsDestroyed == 1
                    && failing.statueTrailFailedCount == 1,
                    "Draw failure no longer destroys the view and reports once: destroyed="
                    + failing.statueTrailViewsDestroyed + " failed=" + failing.statueTrailFailedCount);
            });

            Case("statue-trail-pending-stale-and-tombstone-cleanup-preserved", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Dungeonator.RoomHandler room = RoomAt(5, 6);
                plugin.statueTrailPending[1] = new StatueTrailAssembler { startedAt = 99.9f };
                plugin.statueTrailPending[2] = new StatueTrailAssembler { startedAt = 99.0f };
                plugin.statueTrailPending[3] = new StatueTrailAssembler { startedAt = 99.9f };
                plugin.statueTrailPending[4] = new StatueTrailAssembler { startedAt = 99.9f };
                plugin.exactDeadEnemyIds.Add(3);
                plugin.removedEnemyIds[4] = 100f;
                plugin.TickStatueTrailClient(100f, room);
                Require(plugin.statueTrailPending.Count == 1 && plugin.statueTrailPending.ContainsKey(1),
                    "Pending freshness/tombstone cleanup changed: count=" + plugin.statueTrailPending.Count);
                Require(plugin.statueTrailPending[1].startedAt == 99.9f, "Surviving pending chunk was replaced.");
            });

            // ---- DrainAuthoredAudioPlaybackCleanup ----
            Case("audio-cleanup-empty-drain-allocates-nothing", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                long bytes = Measure("audio-cleanup-empty-drain", 5000,
                    delegate { plugin.DrainAuthoredAudioPlaybackCleanup(); });
                Require(plugin.authoredAudioPlaybackCleanup.Count == 0, "Empty drain left entries behind.");
                Require(plugin.authoredAudioPlaybackFailures == 0, "Empty drain counted failures.");
                Require(bytes == 0, "Empty audio cleanup drain allocated " + bytes + " bytes over 5000 calls.");
            });

            Case("audio-cleanup-order-and-successful-retire-preserved", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                AuthoredAudioPlaybackEmitter ordered = Emitter("ordered", true);
                AuthoredAudioPlaybackEmitter plain = Emitter("plain", false);
                AuthoredAudioPlaybackEmitter orphan = new AuthoredAudioPlaybackEmitter { gameObject = null };
                plugin.authoredAudioPlaybackCleanup.Add(ordered);
                plugin.authoredAudioPlaybackCleanup.Add(plain);
                plugin.authoredAudioPlaybackCleanup.Add(orphan);
                plugin.DrainAuthoredAudioPlaybackCleanup();
                Require(plugin.authoredAudioPlaybackCleanup.Count == 0, "Successful cleanup did not retire every emitter.");
                Require(ordered.stopped && ordered.unregistered, "Terminal emitter flags not set: stopped="
                    + ordered.stopped + " unregistered=" + ordered.unregistered);
                Require(TelegraphProbe.Count("stopall:ordered") == 1 && TelegraphProbe.Count("unregister:ordered") == 1
                    && TelegraphProbe.Count("destroy:ordered") == 1,
                    "Native call counts changed: " + string.Join("|", TelegraphProbe.Ops.ToArray()));
                Require(OpBefore("stopall:ordered", "unregister:ordered")
                    && OpBefore("unregister:ordered", "destroy:ordered"),
                    "Native cleanup order changed: " + string.Join("|", TelegraphProbe.Ops.ToArray()));
                Require(TelegraphProbe.Count("stopall:plain") == 0 && TelegraphProbe.Count("unregister:plain") == 0
                    && TelegraphProbe.Count("destroy:plain") == 1,
                    "Unregistered emitter native calls changed: " + string.Join("|", TelegraphProbe.Ops.ToArray()));
                Require(UnityEngine.Object.lastDestroyed != null && UnityEngine.Object.lastDestroyed.name == "plain",
                    "Wrong destroy target: " + (UnityEngine.Object.lastDestroyed == null ? "null" : UnityEngine.Object.lastDestroyed.name));
                Require(!plugin.authoredAudioPlaybackCleaning, "Cleaning flag stuck after a successful drain.");
                Require(plugin.authoredAudioPlaybackFailures == 0, "Successful drain counted failures.");
            });

            Case("audio-cleanup-unregister-failure-retains-ownership-and-retries", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                AuthoredAudioPlaybackEmitter emitter = Emitter("retry", true);
                plugin.authoredAudioPlaybackCleanup.Add(emitter);
                AkSoundEngine.unregisterResult = AKRESULT.AK_Failure;
                plugin.DrainAuthoredAudioPlaybackCleanup();
                Require(plugin.authoredAudioPlaybackCleanup.Count == 1 && plugin.authoredAudioPlaybackCleanup[0] == emitter,
                    "Failed unregister lost ownership of the emitter.");
                Require(emitter.stopped && !emitter.unregistered, "Retry state changed: stopped=" + emitter.stopped
                    + " unregistered=" + emitter.unregistered);
                Require(TelegraphProbe.Count("destroy:retry") == 0, "Emitter destroyed despite a failed unregister.");
                Require(plugin.authoredAudioPlaybackFailures == 0, "A refused unregister must not count as a failure.");

                AkSoundEngine.unregisterResult = AKRESULT.AK_Success;
                plugin.DrainAuthoredAudioPlaybackCleanup();
                Require(plugin.authoredAudioPlaybackCleanup.Count == 0 && emitter.unregistered,
                    "Retry did not finish the cleanup.");
                Require(TelegraphProbe.Count("stopall:retry") == 1, "StopAll repeated after it was already recorded: "
                    + TelegraphProbe.Count("stopall:retry"));
                Require(TelegraphProbe.Count("unregister:retry") == 2 && TelegraphProbe.Count("destroy:retry") == 1,
                    "Retry native call counts changed: " + string.Join("|", TelegraphProbe.Ops.ToArray()));
            });

            Case("audio-cleanup-exception-retains-ownership-and-retries", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                AuthoredAudioPlaybackEmitter emitter = Emitter("throwing", true);
                plugin.authoredAudioPlaybackCleanup.Add(emitter);
                UnityEngine.Object.destroyHook = delegate(UnityEngine.Object target) {
                    throw new InvalidOperationException("fixture native destroy failure");
                };
                plugin.DrainAuthoredAudioPlaybackCleanup();
                Require(plugin.authoredAudioPlaybackCleanup.Count == 1 && plugin.authoredAudioPlaybackCleanup[0] == emitter,
                    "A native exception lost ownership of the emitter.");
                Require(plugin.authoredAudioPlaybackFailures == 1, "Native exception was not counted: "
                    + plugin.authoredAudioPlaybackFailures);
                Require(plugin.authoredAudioDeliveryNeedsBaseline, "Native exception did not request a baseline refresh.");
                Require(!plugin.authoredAudioPlaybackCleaning, "Cleaning flag stuck after an exception.");
                Require(emitter.unregistered, "Non-native flags were not kept before the failing destroy.");

                UnityEngine.Object.destroyHook = null;
                plugin.DrainAuthoredAudioPlaybackCleanup();
                Require(plugin.authoredAudioPlaybackCleanup.Count == 0 && TelegraphProbe.Count("destroy:throwing") == 2,
                    "Retry after a native exception did not retire the emitter.");
                Require(plugin.authoredAudioPlaybackFailures == 1, "Successful retry changed the failure count.");
            });

            Case("audio-cleanup-reentrant-append-and-busy-guard", delegate {
                ResetDoubles();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                AuthoredAudioPlaybackEmitter first = Emitter("first", false);
                AuthoredAudioPlaybackEmitter appended = Emitter("appended", false);
                plugin.authoredAudioPlaybackCleanup.Add(first);
                bool reentered = false;
                UnityEngine.Object.destroyHook = delegate(UnityEngine.Object target) {
                    if (reentered) return;
                    reentered = true;
                    plugin.authoredAudioPlaybackCleanup.Add(appended);
                    plugin.DrainAuthoredAudioPlaybackCleanup();
                };
                plugin.DrainAuthoredAudioPlaybackCleanup();
                Require(reentered, "Fixture reentry hook never ran.");
                Require(plugin.authoredAudioPlaybackCleanup.Count == 1 && plugin.authoredAudioPlaybackCleanup[0] == appended,
                    "Reentrant append was lost or reordered: count=" + plugin.authoredAudioPlaybackCleanup.Count);
                Require(TelegraphProbe.Count("destroy:first") == 1 && TelegraphProbe.Count("destroy:appended") == 0,
                    "Reentrant drain double-processed an emitter: " + string.Join("|", TelegraphProbe.Ops.ToArray()));
                Require(!plugin.authoredAudioPlaybackCleaning, "Cleaning flag stuck after reentry.");

                UnityEngine.Object.destroyHook = null;
                plugin.DrainAuthoredAudioPlaybackCleanup();
                Require(plugin.authoredAudioPlaybackCleanup.Count == 0 && TelegraphProbe.Count("destroy:appended") == 1,
                    "Deferred reentrant emitter was not cleaned on the next drain.");

                plugin.authoredAudioPlaybackBusy = true;
                plugin.authoredAudioPlaybackCleanup.Add(Emitter("busy", false));
                plugin.DrainAuthoredAudioPlaybackCleanup();
                Require(plugin.authoredAudioPlaybackCleanup.Count == 1 && TelegraphProbe.Count("destroy:busy") == 0,
                    "Busy guard was bypassed.");
                plugin.authoredAudioPlaybackBusy = false;
            });

            // ---- AuthoredAudioDeliveryInbox ----
            Case("inbox-peek-order-and-independent-copy", delegate {
                ResetDoubles();
                AuthoredAudioDeliveryInbox inbox = new AuthoredAudioDeliveryInbox();
                byte[] ack;
                byte[] first = DeliveryPacket(3, 1, "one");
                byte[] second = DeliveryPacket(3, 2, "two");
                byte[] third = DeliveryPacket(3, 3, "three");
                byte[] opened = OpenPacket(3);
                Require(opened != null && first != null && second != null && third != null,
                    "Fixture could not encode delivery frames.");
                Require(inbox.Receive(opened, WireProtocol.Revision, out ack) && ack != null,
                    "Fixture open frame was refused.");
                Require(inbox.Receive(first, WireProtocol.Revision, out ack) && ack != null
                    && inbox.Receive(second, WireProtocol.Revision, out ack)
                    && inbox.Receive(third, WireProtocol.Revision, out ack),
                    "Ordered delivery frames were refused.");
                Require(!inbox.Receive(DeliveryPacket(3, 9, "gap"), WireProtocol.Revision, out ack),
                    "A gapped sequence was accepted.");
                Require(inbox.Count == 3, "Inbox count changed: " + inbox.Count);
                byte[] peeked;
                Require(inbox.TryPeek(out peeked) && peeked != null && AuthoredAudioDeliveryWire.Equal(peeked, first),
                    "Peek did not answer the first-inserted frame.");
                Require(inbox.Count == 3, "Peek retired a frame.");
                peeked[peeked.Length - 1] ^= 0x5A;
                byte[] again;
                Require(inbox.TryPeek(out again) && !ReferenceEquals(peeked, again)
                    && AuthoredAudioDeliveryWire.Equal(again, first),
                    "Peek did not return an independent copy of the stored packet.");
                Require(inbox.Retire(3, 1) && inbox.Count == 2, "Head retire refused.");
                byte[] next;
                Require(inbox.TryPeek(out next) && AuthoredAudioDeliveryWire.Equal(next, second),
                    "Peek did not advance to the next in-order frame.");
            });

            Case("inbox-empty-peek-null-and-allocates-nothing", delegate {
                ResetDoubles();
                AuthoredAudioDeliveryInbox inbox = new AuthoredAudioDeliveryInbox();
                byte[] value = new byte[7];
                Require(!inbox.TryPeek(out value) && value == null,
                    "Empty inbox peek did not answer false/null.");
                long bytes = Measure("inbox-empty-peek", 5000, delegate {
                    byte[] local;
                    if (inbox.TryPeek(out local)) byteSink = local;
                });
                Require(inbox.Count == 0, "Empty inbox gained entries.");
                Require(bytes == 0, "Empty inbox peek allocated " + bytes + " bytes over 5000 calls.");
                GC.KeepAlive(arraySink);
                GC.KeepAlive(byteSink);
            });

            Case("inbox-retire-then-empty-preserved", delegate {
                ResetDoubles();
                AuthoredAudioDeliveryInbox inbox = new AuthoredAudioDeliveryInbox();
                byte[] ack;
                byte[] opened = OpenPacket(4);
                Require(opened != null && inbox.Receive(opened, WireProtocol.Revision, out ack) && ack != null,
                    "Fixture open frame was refused.");
                Require(inbox.Receive(DeliveryPacket(4, 1, "a"), WireProtocol.Revision, out ack)
                    && inbox.Receive(DeliveryPacket(4, 2, "b"), WireProtocol.Revision, out ack)
                    && inbox.Receive(DeliveryPacket(4, 3, "c"), WireProtocol.Revision, out ack),
                    "Ordered delivery frames were refused.");
                Require(inbox.Retire(4, 1) && inbox.Retire(4, 2) && inbox.Retire(4, 3),
                    "In-order retirement refused.");
                Require(inbox.Count == 0, "Retired inbox is not empty: " + inbox.Count);
                Require(!inbox.Retire(4, 4), "Retire past the end was accepted.");
                byte[] value;
                Require(!inbox.TryPeek(out value) && value == null, "Fully retired inbox still peeked a packet.");
            });

            Console.WriteLine("TELEGRAPH_IDLE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
