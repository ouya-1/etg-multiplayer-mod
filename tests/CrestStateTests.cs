using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public class Transform { public Vector3 position; }
    public class Component { public Transform transform = new Transform(); public bool isActiveAndEnabled = true; }
    public class Renderer { public bool enabled; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Pow(float a, float b) { return (float)Math.Pow(a, b); }
    }
}
namespace Dungeonator
{
    public class Dungeon
    {
        public DungeonData data = new DungeonData();
        public List<IEnumerator> routines = new List<IEnumerator>();
        public bool FailSchedule;
        public void StartCoroutine(IEnumerator routine)
        {
            if (FailSchedule) throw new Exception("schedule failed");
            routines.Add(routine);
        }
    }
    public class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class RoomHandler { }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        public static FieldInfo Field(Type t, string n) { return t.GetField(n, Flags); }
        public static MethodInfo Method(Type t, string n, Type[] parameters = null)
        { return parameters == null ? t.GetMethod(n, Flags) : t.GetMethod(n, Flags, null, parameters, null); }
    }
    public class HarmonyMethod { public HarmonyMethod(Type t, string n) { } }
    public class Harmony
    {
        public int count;
        public void Patch(MethodInfo m, HarmonyMethod postfix = null, HarmonyMethod prefix = null)
        { if (m == null) throw new Exception("missing hook"); count++; }
    }
}
public static class RoomLookup
{
    public static RoomHandler room;
    public static RoomHandler GetAbsoluteRoom(this Vector3 p) { return room; }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon;
    public PlayerController[] AllPlayers = new PlayerController[0];
    public PlayerController PrimaryPlayer;
}
public class PassiveItem { public int PickupObjectId; }
public class CathedralCrestItem : PassiveItem { }
public static class GlobalItemIds { public const int CathedralCrest = 305; }
public class HealthHaver { public bool HasCrest = true; }
public class PlayerController
{
    public HealthHaver healthHaver = new HealthHaver();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public PlayerSprites playerSprites = new PlayerSprites();
    public int characterIdentity { get { return playerSprites.characterIdentity; } }
    public bool IsPrimaryPlayer;
        public bool isActiveAndEnabled = true;
    public int removals;
    public void RemovePassiveItem(int pickupId)
    {
        MethodInfo guard = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("CrestDoorRemovePassivePrefix");
        if (guard != null && !(bool)guard.Invoke(null, new object[] { this, pickupId })) return;
        int index = passiveItems.FindIndex(delegate(PassiveItem item) { return item.PickupObjectId == pickupId; });
        if (index >= 0)
        {
            if (passiveItems[index] is CathedralCrestItem) healthHaver.HasCrest = false;
            passiveItems.RemoveAt(index);
            removals++;
        }
    }
}
public class Peer
{
    public Vector3 netPos;
    public bool hasIdentity = true, hasPos = true;
    public byte charIdentity;
    public int floor = 1;
}
public enum TransactionAck : byte { Unknown = 0, Applied = 1, Terminal = 2, Busy = 3 }
public class SpeculativeRigidbody { public Vector2 Velocity; }
public class tk2dSprite { public Renderer renderer = new Renderer(); }
public class PlayerSprites { public int characterIdentity; }
public class NativeRoutine : IEnumerator, IDisposable
{
    public int Moves, Reads, Disposes, steps = 1;
    public readonly object token = new object();
    public Exception Fault;
    public bool FailCurrent, FailDispose;
    public Action first, finish;
    public object Current
    {
        get { Reads++; if (FailCurrent) throw Fault; return token; }
    }
    public bool MoveNext()
    {
        Moves++;
        if (Moves == 1 && first != null) first();
        if (Fault != null && !FailCurrent && !FailDispose) throw Fault;
        if (Moves <= steps) return true;
        if (finish != null) finish();
        return false;
    }
    public void Reset() { throw new NotSupportedException(); }
    public void Dispose() { Disposes++; if (FailDispose) throw Fault; }
}
public class CrestDoorController : Component
{
    public int Id = 123, nativeOpens, crestRemovals;
    public bool m_isOpen;
    public SpeculativeRigidbody SarcoRigidbody = new SpeculativeRigidbody();
    public tk2dSprite CrestSprite = new tk2dSprite();
    public NativeRoutine last;
    public IEnumerator Start() { return new NativeRoutine(); }
    public IEnumerator Open()
    {
        last = new NativeRoutine {
            first = delegate {
                nativeOpens++; crestRemovals++;
                m_isOpen = true;
                CrestSprite.renderer.enabled = true;
                foreach (PlayerController player in GameManager.Instance.AllPlayers)
                {
                    if (player == null || player.passiveItems == null) continue;
                    foreach (PassiveItem item in player.passiveItems)
                        if (item is CathedralCrestItem) { player.RemovePassiveItem(item.PickupObjectId); break; }
                }
                SarcoRigidbody.Velocity = new Vector2(0, -0.5f);
            },
            finish = delegate { SarcoRigidbody.Velocity = Vector2.zero; }
        };
        IEnumerator result = last;
        EtgMultiplayer.EtgMultiplayerPlugin.CrestDoorOpenPostfix(this, ref result);
        return result;
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = /*REVISION*/101;
        private static readonly FieldInfo CrestIsOpen = HarmonyLib.AccessTools.Field(typeof(CrestDoorController), "m_isOpen");
        private static readonly MethodInfo CrestOpen = HarmonyLib.AccessTools.Method(typeof(CrestDoorController), "Open");
        private bool sessionStarted = true, IsClient, hosting = true, ready = true;
        private readonly List<byte[]> packets = new List<byte[]>();
        private uint sessionEpoch = 1;
        private int myFloor = 1, hostFloorCounter = 1;
        private int mySlot = 1;
        private const int MaxPeers = 3;
        private const int EnvironmentPacketSize = 40;
        private const byte EnvironmentAckApplied = 1;
        private const byte EnvironmentAckTerminal = 2;
        private const byte EnvironmentAckUnknown = 3;
        private const byte EnvironmentAckBusy = 4;
        private const byte BigShotgunEnvironmentKind = 16;
        private long environmentRequestAcks, environmentRequestExpired;
        private long environmentRequestRetries;
        private int environmentRequestUnknown;
        private uint environmentRequestCounter;
        private readonly PeerHandle manualPeer = new PeerHandle { IsValid = true };
        private bool EnvironmentSceneReady() { return ready; }
        private static int EnvironmentId(byte kind, CrestDoorController door) { return door.Id; }
        private void BroadcastWorldPacket(byte[] value) { packets.Add(value); }
        private void EnvironmentLogThrottled(string key, string message) { }
        private void SendEnvironmentAck(PeerHandle source, byte status, uint txn, int id, float applied)
        { }
        private void SendWorldPacket(byte[] packet, PeerHandle destination) { sentPackets.Add(packet); }
        private void TickEnvironmentSends(byte onlyKind = 0) { }
        private void ProfileRetry() { }
        private const int EnvironmentRequestWait = 0;
        private const int EnvironmentRequestResend = 1;
        private const int EnvironmentRequestExpire = 2;
        private const float EnvironmentRequestTotalTimeout = 5f;
        private const float EnvironmentRequestRetryInterval = 0.35f;
        private static int ClassifyEnvironmentRequest(float now, float firstSentAt, float nextRetryAt)
        {
            if (now - firstSentAt >= EnvironmentRequestTotalTimeout) return EnvironmentRequestExpire;
            return now >= nextRetryAt ? EnvironmentRequestResend : EnvironmentRequestWait;
        }
        private sealed class PlayerVitals { public string equipText = ""; }
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private void NoteReportedCrest(int slot)
        {
            playerVitals[slot] = new PlayerVitals {
                equipText = GlobalItemIds.CathedralCrest.ToString()
            };
        }
        private byte ApplyCrestDoorRequestForTest(byte[] packet, int slot)
        {
            return ApplyCrestDoorRequest(packet, slot, BitConverter.ToUInt32(packet, 12), new PeerHandle());
        }
        private readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests =
            new Dictionary<uint, ClientEnvironmentRequest>();
        private readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private static readonly bool TransportReady = true;
        private bool HasManualPeer { get { return IsClient; } }
        private static bool IsFinite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void DispatchEnvironmentRequest(byte[] packet, int id, uint txn)
        {
            pendingEnvironmentRequests[txn] = new ClientEnvironmentRequest {
                packet = packet, id = id, txn = txn, firstSentAt = 0f, nextRetryAt = 1f, attempts = 1 };
            sentPackets.Add(packet);
        }
        private int SlotOfPlayer(PlayerController player)
        {
            if (player == null) return -1;
            if (player.IsPrimaryPlayer) return 0;
            int identity = player.characterIdentity;
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
                if (pair.Value != null && pair.Value.hasIdentity
                    && (byte)pair.Value.charIdentity == identity) return pair.Key;
            return -1;
        }
        private sealed class ClientEnvironmentRequest
        {
            public byte[] packet;
            public int id;
            public uint txn;
            public float firstSentAt, nextRetryAt;
            public int attempts;
        }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void CompleteBigShotgun(uint txn, byte status) { }
        private void CompleteNpcPersonalVariant(uint txn, byte status) { }
        private void ExpireCrestRequestForTest(uint txn)
        {
            ClientEnvironmentRequest request;
            if (!pendingEnvironmentRequests.TryGetValue(txn, out request)) return;
            pendingEnvironmentRequests.Remove(txn);
            CrestDoorRequestFailed(request.id, txn);
            environmentRequestExpired++;
        }
        /*ENVIRONMENT_TICK*/
        /*ENVIRONMENT_ACK*/
        private void HandleEnvironmentAckForTest(byte status, uint txn, int id)
        {
            byte[] packet = new byte[40];
            packet[4] = 0x85;
            packet[6] = status;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(txn), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 12, 4);
            HandleEnvironmentAck(packet);
        }
        public struct PeerHandle { public bool IsValid; }
        private static int checks;
        /*CONVERSATION_OFFERING*/
        private static void Check(bool pass, string detail)
        { checks++; if (!pass) throw new Exception("FAIL: " + detail); }
        private static EtgMultiplayerPlugin Setup(bool client, out CrestDoorController door)
        {
            crestDoorBindings.Clear();
            Instance = new EtgMultiplayerPlugin { IsClient = client };
            Instance.hosting = !client;
            GameManager.Instance = new GameManager { Dungeon = new Dungeon() };
            RoomLookup.room = new RoomHandler();
            GameManager.Instance.Dungeon.data.rooms.Add(RoomLookup.room);
            door = new CrestDoorController();
            return Instance;
        }
        private static byte[] Request(int id, uint txn, byte slot)
        {
            return CrestDoorWire.BuildRequest(Magic, ProtocolRevision, slot, id, txn, 0f, 0f);
        }
        private static void Bind(CrestDoorController door)
        {
            IEnumerator start = door.Start();
            CrestDoorStartPostfix(door, ref start);
            while (start.MoveNext()) { }
        }
        private static byte[] State(int id, uint seq)
        { return CrestDoorWire.Build(Magic, ProtocolRevision, new CrestDoorEvent { Id = id, Sequence = seq }); }
        private static void Drain(Dungeon dungeon)
        {
            foreach (IEnumerator r in dungeon.routines.ToArray())
            {
                while (r.MoveNext()) { object ignored = r.Current; }
                IDisposable d = r as IDisposable;
                if (d != null) d.Dispose();
                dungeon.routines.Remove(r);
            }
        }
        private static void WireChecks()
        {
            CrestDoorEvent value;
            byte[] valid = State(123, 1);
            Check(CrestDoorWire.TryRead(valid, Magic, ProtocolRevision, out value) && value.Id == 123, "state round trip");
            Check(!CrestDoorWire.TryRead(null, Magic, ProtocolRevision, out value), "null packet rejected");
            Check(!CrestDoorWire.TryRead(new byte[39], Magic, ProtocolRevision, out value), "short packet rejected");
            foreach (int offset in new int[] { 0, 4, 5, 6, 7, 24, 25, 26, 27, 39 })
            {
                byte[] invalid = (byte[])valid.Clone(); invalid[offset] ^= 64;
                Check(!CrestDoorWire.TryRead(invalid, Magic, ProtocolRevision, out value), "invalid wire field " + offset);
            }
            Check(!CrestDoorWire.TryRead(State(0, 1), Magic, ProtocolRevision, out value), "zero id rejected");
            Check(!CrestDoorWire.TryRead(State(1, 0), Magic, ProtocolRevision, out value), "zero sequence rejected");
            foreach (float n in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                Check(!CrestDoorWire.TryRead(CrestDoorWire.Build(Magic, ProtocolRevision,
                    new CrestDoorEvent { Id = 1, Sequence = 1, X = n }), Magic, ProtocolRevision, out value), "nonfinite position rejected");
            CrestDoorEvent old = new CrestDoorEvent { Id = 1, Sequence = uint.MaxValue };
            CrestDoorEvent next = new CrestDoorEvent { Id = 1, Sequence = 1 };
            Check(CrestDoorWire.Supersedes(old, next), "serial wrap accepted");
            Check(!CrestDoorWire.Supersedes(next, old) && !CrestDoorWire.Supersedes(next, next), "old and duplicate sequence rejected");
            old = next; old.X = 1;
            Check(!CrestDoorWire.Supersedes(old, next), "identity position immutable");
            byte[] request = Request(123, 7, 1);
            Check(CrestDoorWire.TryReadRequest(request, Magic, ProtocolRevision, 1, out value)
                && value.Id == 123 && value.Sequence == 7, "request round trip");
            Check(!CrestDoorWire.TryReadRequest(request, Magic, ProtocolRevision, 2, out value),
                "request sender slot must match its claim");
            foreach (int offset in new int[] { 0, 4, 5, 6, 7, 24, 25, 26, 27, 39 })
            {
                byte[] invalid = (byte[])request.Clone(); invalid[offset] ^= 64;
                Check(!CrestDoorWire.TryReadRequest(invalid, Magic, ProtocolRevision, 1, out value),
                    "invalid request field " + offset);
            }
            Check(!CrestDoorWire.TryReadRequest(Request(0, 1, 1), Magic, ProtocolRevision, 1, out value),
                "zero request id rejected");
            Check(!CrestDoorWire.TryReadRequest(Request(1, 0, 1), Magic, ProtocolRevision, 1, out value),
                "zero request txn rejected");
            Check(!CrestDoorWire.TryReadRequest(Request(1, 1, 4), Magic, ProtocolRevision, 4, out value),
                "request slot out of range rejected");
            Check(CrestDoorWire.IsCompletePacket(valid, Magic, ProtocolRevision)
                && CrestDoorWire.IsCompletePacket(request, Magic, ProtocolRevision),
                "envelope accepts state and request shapes only");
        }
        private static void LifecycleChecks()
        {
            CrestDoorController door;
            var p = Setup(false, out door);
            var hooks = new HarmonyLib.Harmony(); p.InstallCrestStateHooks(hooks);
            Check(hooks.count == 3, "native lifecycle and inventory guard hooks installed");
            var original = new NativeRoutine();
            IEnumerator start = original;
            CrestDoorStartPostfix(door, ref start);
            Check(start.MoveNext() && ReferenceEquals(start.Current, original.token), "start yield preserved");
            Check(FindCrestDoor(door) == null, "start first yield is not ready");
            Check(!start.MoveNext() && original.Moves == 2 && original.Disposes == 1 && FindCrestDoor(door) != null, "start completion registers once");
            Bind(door);
            Check(crestDoorBindings.Count == 1, "repeated start retains binding");
            IEnumerator open = door.Open();
            Check(open.MoveNext() && door.crestRemovals == 1, "native open first step consumes once");
            Check(ReferenceEquals(open.Current, door.last.token), "open yield preserved");
            p.TickCrestDoorStates(1);
            Check(p.packets.Count == 0 && !FindCrestDoor(door).completed, "early open bit is not completion");
            Check(!open.MoveNext() && FindCrestDoor(door).completed, "exhausted native open records completion");
            p.TickCrestDoorStates(1);
            Check(p.packets.Count == 1, "completed host publishes state");
            p.TickCrestDoorStates(0.1f);
            Check(p.packets.Count == 1, "host publication paced");
            IEnumerator duplicate = door.Open();
            Check(!duplicate.MoveNext() && door.crestRemovals == 1, "native duplicate never consumes twice");
            p.ClearCrestDoorStates();
            p.TickCrestDoorStates(1);
            Check(p.packets.Count == 2 && !door.Open().MoveNext(), "same dungeon reset retains native completion");

            p = Setup(false, out door);
            start = door.Start(); CrestDoorStartPostfix(door, ref start); start.MoveNext();
            ((IDisposable)start).Dispose();
            Check(FindCrestDoor(door) == null, "cancelled initialization never binds");
            original = new NativeRoutine { Fault = new Exception("start failed") };
            start = original; CrestDoorStartPostfix(door, ref start);
            try { start.MoveNext(); } catch (Exception e) { Check(e == original.Fault, "start fault identity preserved"); }
            Check(FindCrestDoor(door) == null && original.Disposes == 1, "faulted initialization never binds");
            start = door.Start(); CrestDoorStartPostfix(door, ref start); start.MoveNext();
            GameManager.Instance.Dungeon = new Dungeon(); start.MoveNext();
            Check(FindCrestDoor(door) == null, "old initialization cannot bind new world");
            p = Setup(false, out door); Bind(door);
            open = door.Open(); open.MoveNext();
            ((IDisposable)open).Dispose(); ((IDisposable)open).Dispose();
            p.TickCrestDoorStates(1);
            Check(FindCrestDoor(door).failed && p.packets.Count == 0 && door.last.Disposes == 1, "cancelled open never completes");
            Check(!door.Open().MoveNext() && door.crestRemovals == 1, "cancelled open not retried");
            p = Setup(false, out door); Bind(door);
            open = door.Open(); door.last.Fault = new Exception("open failed");
            try { open.MoveNext(); } catch (Exception e) { Check(e == door.last.Fault, "open fault identity preserved"); }
            p.TickCrestDoorStates(1);
            Check(FindCrestDoor(door).failed && p.packets.Count == 0 && !door.Open().MoveNext(), "faulted open cannot publish or retry");
            p = Setup(false, out door); Bind(door);
            open = door.Open(); open.MoveNext(); door.last.FailCurrent = true; door.last.Fault = new Exception("current failed");
            try { object ignored = open.Current; } catch (Exception e) { Check(e == door.last.Fault, "current fault identity preserved"); }
            open.MoveNext(); p.TickCrestDoorStates(1);
            Check(!FindCrestDoor(door).completed && p.packets.Count == 0, "current failure cannot commit");
            p = Setup(false, out door); Bind(door);
            open = door.Open(); open.MoveNext(); door.last.finish = delegate { };
            open.MoveNext(); p.TickCrestDoorStates(1);
            Check(p.packets.Count == 0 && FindCrestDoor(door).failed, "moving sarcophagus cannot complete");
        }
        private static void ReplayChecks()
        {
            CrestDoorController door;
            var p = Setup(true, out door);
            p.HandleCrestDoorState(State(123, 1)); p.TickCrestDoorStates(1);
            Check(GameManager.Instance.Dungeon.routines.Count == 0, "terminal waits for native initialization");
            Bind(door); p.TickCrestDoorStates(1);
            Check(GameManager.Instance.Dungeon.routines.Count == 1 && door.nativeOpens == 0, "replay schedules native coroutine");
            p.HandleCrestDoorState(State(123, 2)); p.TickCrestDoorStates(1);
            Check(GameManager.Instance.Dungeon.routines.Count == 1, "queued replay not scheduled twice");
            Drain(GameManager.Instance.Dungeon);
            p.HandleCrestDoorState(State(123, 3)); p.TickCrestDoorStates(1);
            Check(door.nativeOpens == 1 && door.crestRemovals == 1 && FindCrestDoor(door).completed, "duplicate terminal never repeats native work");
            p.HandleCrestDoorState(State(123, 1));
            Check(p.crestDoorTerminals[0].value.Sequence == 3, "stale terminal ignored");
            p.ClearCrestDoorStates(); p.HandleCrestDoorState(State(123, 1)); p.TickCrestDoorStates(1);
            Check(door.nativeOpens == 1 && GameManager.Instance.Dungeon.routines.Count == 0, "reset cannot consume native crest twice");
            p = Setup(true, out door); Bind(door);
            p.HandleCrestDoorState(State(123, 1));
            Dungeon oldDungeon = GameManager.Instance.Dungeon;
            var different = new Dungeon(); different.data.rooms.Add(RoomLookup.room);
            GameManager.Instance.Dungeon = different; p.TickCrestDoorStates(1);
            Check(different.routines.Count == 0 && oldDungeon.routines.Count == 0, "old binding cannot replay in new dungeon");
            p = Setup(true, out door); Bind(door);
            p.HandleCrestDoorState(State(123, 1)); p.ready = false; p.TickCrestDoorStates(1);
            Check(GameManager.Instance.Dungeon.routines.Count == 0, "loading suspends replay");
            p.ready = true; p.sessionStarted = false; p.TickCrestDoorStates(1);
            Check(GameManager.Instance.Dungeon.routines.Count == 0, "offline tick cannot replay");
            p = Setup(true, out door); Bind(door);
            Bind(new CrestDoorController()); p.HandleCrestDoorState(State(123, 1)); p.TickCrestDoorStates(1);
            Check(GameManager.Instance.Dungeon.routines.Count == 0, "ambiguous authored identity rejected");
            p = Setup(true, out door); Bind(door);
            GameManager.Instance.Dungeon.FailSchedule = true;
            p.HandleCrestDoorState(State(123, 1)); p.TickCrestDoorStates(1);
            GameManager.Instance.Dungeon.FailSchedule = false; p.TickCrestDoorStates(1);
            Check(FindCrestDoor(door).failed && GameManager.Instance.Dungeon.routines.Count == 0, "schedule failure not retried");
            p = Setup(true, out door);
            for (int i = 1; i <= 65; i++) p.HandleCrestDoorState(State(i, 1));
            p.HandleCrestDoorState(State(1, 2));
            Check(p.crestDoorTerminals.Count == 64 && p.crestDoorTerminals[0].value.Sequence == 2, "bounded ledger still replaces known terminal");
            p = Setup(true, out door);
            for (int i = 1; i <= 9; i++) { var d = new CrestDoorController { Id = i }; Bind(d); p.HandleCrestDoorState(State(i, 1)); }
            p.TickCrestDoorStates(1);
            Check(GameManager.Instance.Dungeon.routines.Count == 8, "per tick replay bound");
            p.TickCrestDoorStates(0.1f);
            Check(GameManager.Instance.Dungeon.routines.Count == 9, "cursor does not starve later terminals");
            p = Setup(false, out door); p.HandleCrestDoorState(State(123, 1));
            Check(p.crestDoorTerminals.Count == 0, "host never admits replica state");
        }
        private static void ScopeChecks()
        {
            foreach (string changed in new string[] { "epoch", "floor", "reset", "offline" })
            {
                CrestDoorController door;
                var p = Setup(false, out door); Bind(door);
                IEnumerator open = door.Open(); open.MoveNext();
                if (changed == "epoch") p.sessionEpoch++;
                if (changed == "floor") p.hostFloorCounter++;
                if (changed == "reset") p.ClearCrestDoorStates();
                if (changed == "offline") p.sessionStarted = false;
                Check(!open.MoveNext() && door.SarcoRigidbody.Velocity == Vector2.zero,
                    "already started native movement finishes after " + changed);
                p.sessionStarted = true; p.TickCrestDoorStates(1);
                Check(!FindCrestDoor(door).completed && p.packets.Count == 0,
                    "stale open cannot publish after " + changed);
            }
            CrestDoorController queued;
            var client = Setup(true, out queued); Bind(queued);
            client.HandleCrestDoorState(State(123, 1)); client.TickCrestDoorStates(1);
            client.ClearCrestDoorStates();
            Drain(GameManager.Instance.Dungeon);
            Check(queued.crestRemovals == 0, "reset before first step prevents stale consumption");
            client.HandleCrestDoorState(State(123, 1)); client.TickCrestDoorStates(1);
            Drain(GameManager.Instance.Dungeon);
            Check(queued.crestRemovals == 1 && FindCrestDoor(queued).completed, "fresh terminal can replace unstarted cancelled replay");
        }
        private static void InventoryChecks()
        {
            CrestDoorController door;
            var p = Setup(true, out door);
            var player = new PlayerController();
            var first = new CathedralCrestItem { PickupObjectId = 305 };
            player.passiveItems.Add(first);
            GameManager.Instance.AllPlayers = new[] { player };
            p.HandleCrestDoorState(State(123, 1));
            player.passiveItems.Remove(first);
            var replacement = new CathedralCrestItem { PickupObjectId = 305 };
            player.passiveItems.Add(replacement);
            Bind(door); p.TickCrestDoorStates(1);
            Drain(GameManager.Instance.Dungeon);
            Check(player.passiveItems.Contains(replacement) && player.removals == 0,
                "delayed replay cannot consume replacement crest");
            Check(FindCrestDoor(door).completed, "replacement protection does not skip native door completion");
            player.RemovePassiveItem(305);
            Check(player.passiveItems.Count == 0, "replay protection does not affect later ordinary removal");

            foreach (bool initiallyHeld in new[] { false, true })
            {
                p = Setup(true, out door); player = new PlayerController();
                first = new CathedralCrestItem { PickupObjectId = 305 };
                if (initiallyHeld) player.passiveItems.Add(first);
                GameManager.Instance.AllPlayers = new[] { player };
                p.HandleCrestDoorState(State(123, 1));
                player.passiveItems.Clear(); player.passiveItems.Add(replacement);
                p.HandleCrestDoorState(State(123, 1)); p.HandleCrestDoorState(State(123, 2));
                Bind(door); p.TickCrestDoorStates(1); Drain(GameManager.Instance.Dungeon);
                Check(player.passiveItems.Contains(replacement) && player.removals == 0,
                    "duplicate and newer terminal preserve first admitted inventory " + initiallyHeld);
            }

            p = Setup(true, out door); player = new PlayerController();
            first = new CathedralCrestItem { PickupObjectId = 305 }; player.passiveItems.Add(first);
            var secondPlayer = new PlayerController();
            var secondCrest = new CathedralCrestItem { PickupObjectId = 305 };
            secondPlayer.passiveItems.Add(secondCrest);
            GameManager.Instance.AllPlayers = new[] { player, null, secondPlayer };
            p.HandleCrestDoorState(State(123, 1));
            var extra = new CathedralCrestItem { PickupObjectId = 305 }; player.passiveItems.Add(extra);
            Bind(door); p.TickCrestDoorStates(1);
            IEnumerator step = GameManager.Instance.Dungeon.routines[0];
            Check(step.MoveNext() && player.removals == 1 && !player.passiveItems.Contains(first)
                && player.passiveItems.Contains(extra) && secondPlayer.removals == 1,
                "native replay consumes captured crest once per native player");
            Check(crestDoorOfferingScope == null, "inventory scope is absent while native coroutine yields");
            Check(!step.MoveNext() && FindCrestDoor(door).completed, "captured consumption retains completion");
            p.HandleCrestDoorState(State(123, 3)); p.TickCrestDoorStates(1);
            Check(player.removals == 1 && player.passiveItems.Contains(extra), "later state does not consume a second crest");

            p = Setup(true, out door); player = new PlayerController(); player.passiveItems.Add(first);
            GameManager.Instance.AllPlayers = new[] { player };
            p.HandleCrestDoorState(State(123, 1));
            secondPlayer = new PlayerController(); secondPlayer.passiveItems.Add(first);
            GameManager.Instance.AllPlayers = new[] { secondPlayer };
            Bind(door); p.TickCrestDoorStates(1); Drain(GameManager.Instance.Dungeon);
            Check(secondPlayer.removals == 0, "captured crest cannot be consumed from a replacement player");

            p = Setup(true, out door); player = new PlayerController(); player.passiveItems.Add(first);
            GameManager.Instance.AllPlayers = new[] { player };
            var snapshot = CaptureCrestDoorOffering();
            crestDoorOfferingScope = snapshot;
            try
            {
                player.RemovePassiveItem(305); player.passiveItems.Add(first); player.RemovePassiveItem(305);
                Check(player.removals == 1 && player.passiveItems.Contains(first), "captured inventory permission is single use");
                var other = new PassiveItem { PickupObjectId = 10 }; player.passiveItems.Add(other);
                player.RemovePassiveItem(10);
                Check(!player.passiveItems.Contains(other), "unrelated passive removal remains native");
            }
            finally { crestDoorOfferingScope = null; }

            p = Setup(true, out door); player = new PlayerController(); player.passiveItems.Add(first);
            GameManager.Instance.AllPlayers = new[] { player };
            p.HandleCrestDoorState(State(123, 1));
            var alias = new PassiveItem { PickupObjectId = 305 }; player.passiveItems.Insert(0, alias);
            Bind(door); p.TickCrestDoorStates(1); Drain(GameManager.Instance.Dungeon);
            Check(player.removals == 0 && player.passiveItems.Contains(alias),
                "guard matches native first-by-id removal target");

            p = Setup(true, out door); player = new PlayerController(); player.passiveItems.Add(first);
            GameManager.Instance.AllPlayers = new[] { player };
            p.HandleCrestDoorState(State(123, 1)); Bind(door); p.TickCrestDoorStates(1);
            step = GameManager.Instance.Dungeon.routines[0]; door.last.Fault = new Exception("inventory step failed");
            try { step.MoveNext(); } catch (Exception error) { Check(error == door.last.Fault, "inventory scope preserves native failure"); }
            Check(crestDoorOfferingScope == null, "inventory scope restored after native failure");
            Check(!FindCrestDoor(door).completed, "native failure after consumption never reports completion");

            foreach (bool localClient in new[] { false, true })
            {
                p = Setup(localClient, out door); player = new PlayerController(); player.passiveItems.Add(first);
                GameManager.Instance.AllPlayers = new[] { player }; Bind(door);
                step = door.Open(); step.MoveNext();
                Check(player.removals == 1, "local native offering remains unscoped " + localClient);
                Check(crestDoorOfferingScope == null, "local native offering restores scope " + localClient);
            }

            p = Setup(true, out door); player = new PlayerController(); player.passiveItems.Add(first);
            GameManager.Instance.AllPlayers = new[] { player };
            p.HandleCrestDoorState(State(123, 1)); Bind(door); p.TickCrestDoorStates(1);
            snapshot = new List<CrestDoorOffering>();
            crestDoorOfferingScope = snapshot;
            try
            {
                GameManager.Instance.Dungeon.routines[0].MoveNext();
                Check(ReferenceEquals(crestDoorOfferingScope, snapshot), "nested replay restores previous inventory scope");
            }
            finally { crestDoorOfferingScope = null; }
        }
        private static void ConfirmationChecks()
        {
            foreach (bool client in new[] { false })
            {
                CrestDoorController door;
                var p = Setup(client, out door);
                var player = new PlayerController();
                var first = new CathedralCrestItem { PickupObjectId = 305 };
                var replacement = new CathedralCrestItem { PickupObjectId = 305 };
                player.passiveItems.Add(first);
                GameManager.Instance.PrimaryPlayer = player;
                GameManager.Instance.AllPlayers = new[] { player };
                Check(!p.ScheduleCrestDoorOffering(door, player, first), "confirmation requires native binding " + client);
                Bind(door);
                Check(!p.ScheduleCrestDoorOffering(door, player, replacement), "unowned same-id offer rejected " + client);
                player.healthHaver.HasCrest = false;
                Check(!p.ScheduleCrestDoorOffering(door, player, first), "confirmation requires current crest flag " + client);
                player.healthHaver.HasCrest = true;
                Check(p.ScheduleCrestDoorOffering(door, player, first), "confirmed offering scheduled " + client);
                player.passiveItems.Clear(); player.passiveItems.Add(replacement);
                Drain(GameManager.Instance.Dungeon);
                Check(door.nativeOpens == 0 && player.removals == 0 && !FindCrestDoor(door).started,
                    "replacement after scheduling cannot open or pay " + client);
                Check(p.ScheduleCrestDoorOffering(door, player, replacement), "cancelled unstarted offer can be reconfirmed " + client);
                var later = new CathedralCrestItem { PickupObjectId = 305 }; player.passiveItems.Add(later);
                Drain(GameManager.Instance.Dungeon);
                Check(player.removals == 1 && !player.passiveItems.Contains(replacement) && player.passiveItems.Contains(later)
                    && FindCrestDoor(door).completed, "confirmed exact instance consumed once " + client);
                Check(crestDoorOfferingScope == null, "confirmation scope restored after completion " + client);
                Check(!p.ScheduleCrestDoorOffering(door, player, later), "completed door cannot consume later offer " + client);

                p = Setup(client, out door); Bind(door);
                player = new PlayerController(); player.passiveItems.Add(first);
                GameManager.Instance.PrimaryPlayer = player; GameManager.Instance.AllPlayers = new[] { player };
                var alias = new PassiveItem { PickupObjectId = 305 }; player.passiveItems.Insert(0, alias);
                Check(!p.ScheduleCrestDoorOffering(door, player, first), "native first-by-id alias cannot authorize confirmation " + client);
                player.passiveItems.Remove(alias);
                Check(p.ScheduleCrestDoorOffering(door, player, first), "player-bound offer scheduled " + client);
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                Drain(GameManager.Instance.Dungeon);
                Check(door.nativeOpens == 0 && player.removals == 0, "replacement primary player cannot inherit confirmation " + client);
                GameManager.Instance.PrimaryPlayer = player;
                GameManager.Instance.Dungeon.FailSchedule = true;
                bool threw = false;
                try { p.ScheduleCrestDoorOffering(door, player, first); } catch { threw = true; }
                Check(threw && door.last.Disposes == 1 && !FindCrestDoor(door).started && crestDoorOfferingScope == null,
                    "scheduling failure disposes without consuming or poisoning " + client);
                GameManager.Instance.Dungeon.FailSchedule = false;
                p.ScheduleCrestDoorOffering(door, player, first);
                p.ScheduleCrestDoorOffering(door, player, first);
                Drain(GameManager.Instance.Dungeon);
                Check(door.nativeOpens == 1 && player.removals == 1, "duplicate local schedules debit only once " + client);
            }
            ClientRequestChecks();
            HostRequestChecks();
        }
        private static void ClientRequestChecks()
        {
            CrestDoorController door;
            var p = Setup(true, out door); Bind(door);
            var player = new PlayerController { IsPrimaryPlayer = true };
            var crest = new CathedralCrestItem { PickupObjectId = 305 };
            player.passiveItems.Add(crest);
            GameManager.Instance.PrimaryPlayer = player;
            GameManager.Instance.AllPlayers = new[] { player };
            Check(p.ScheduleCrestDoorOffering(door, player, crest), "client sends a crest-door request");
            Check(p.sentPackets.Count == 1 && p.crestDoorRequests == 1,
                "client request is queued before the host answers");
            CrestDoorEvent request;
            Check(CrestDoorWire.TryReadRequest(p.sentPackets[0], Magic, ProtocolRevision, 1, out request)
                && request.Id == door.Id && request.Sequence != 0,
                "client request carries the door identity and transaction");
            Check(door.nativeOpens == 0 && player.removals == 0 && GameManager.Instance.Dungeon.routines.Count == 0,
                "client request does not open or consume locally");
            Check(!p.ScheduleCrestDoorOffering(door, player, crest), "a claimed door is not requested twice");

            var replacement = new CathedralCrestItem { PickupObjectId = 305 };
            player.passiveItems.Clear(); player.passiveItems.Add(replacement);
            p.HandleCrestDoorState(State(door.Id, 1));
            p.TickCrestDoorStates(1);
            Check(GameManager.Instance.Dungeon.routines.Count == 1 && door.nativeOpens == 0,
                "pending request does not block the host completion replay");
            IEnumerator step = GameManager.Instance.Dungeon.routines[0];
            Check(step.MoveNext() && player.passiveItems.Contains(replacement) && player.removals == 0,
                "pending request replays without consuming a replacement crest");
            Check(!step.MoveNext() && FindCrestDoor(door).completed, "completion replay finishes after a request");

            p = Setup(true, out door); Bind(door);
            player = new PlayerController { IsPrimaryPlayer = true };
            crest = new CathedralCrestItem { PickupObjectId = 305 };
            player.passiveItems.Add(crest);
            GameManager.Instance.PrimaryPlayer = player;
            GameManager.Instance.AllPlayers = new[] { player };
            Check(p.ScheduleCrestDoorOffering(door, player, crest), "client request for retry");
            uint txn = FindCrestDoor(door).requestTxn;
            p.CrestDoorRequestFailed(door.Id, txn);
            Check(!FindCrestDoor(door).requestPending
                && p.ScheduleCrestDoorOffering(door, player, crest)
                && FindCrestDoor(door).requestTxn != txn,
                "failed request releases the door for a fresh transaction");
            uint first = FindCrestDoor(door).requestTxn;
            p.ExpireCrestRequestForTest(first);
            Check(!FindCrestDoor(door).requestPending
                && p.ScheduleCrestDoorOffering(door, player, crest)
                && FindCrestDoor(door).requestTxn != first,
                "expired request releases the door for a fresh transaction");
            uint second = FindCrestDoor(door).requestTxn;
            p.HandleEnvironmentAckForTest(EnvironmentAckUnknown, second, door.Id);
            Check(p.environmentRequestUnknown == 1 && !FindCrestDoor(door).requestPending
                && p.ScheduleCrestDoorOffering(door, player, crest)
                && FindCrestDoor(door).requestTxn != second,
                "environment Unknown ACK releases the door for a fresh transaction");
            uint third = FindCrestDoor(door).requestTxn;
            long expired = p.environmentRequestExpired;
            ClientEnvironmentRequest pending;
            Check(p.pendingEnvironmentRequests.TryGetValue(third, out pending), "timeout uses the admitted request transaction");
            foreach (uint key in new List<uint>(p.pendingEnvironmentRequests.Keys))
                if (key != third) p.pendingEnvironmentRequests.Remove(key);
            pending.firstSentAt = 0f;
            Time.unscaledTime = 5f;
            p.TickEnvironmentRequests();
            Check(p.environmentRequestExpired == expired + 1 && !FindCrestDoor(door).requestPending
                && p.ScheduleCrestDoorOffering(door, player, crest)
                && FindCrestDoor(door).requestTxn != third,
                "environment request timeout releases the door for a fresh transaction");
        }
        private static void HostRequestChecks()
        {
            CrestDoorController door;
            var p = Setup(false, out door); Bind(door);
            var player = new PlayerController { IsPrimaryPlayer = true };
            var crest = new CathedralCrestItem { PickupObjectId = 305 };
            player.passiveItems.Add(crest);
            GameManager.Instance.PrimaryPlayer = player;
            GameManager.Instance.AllPlayers = new[] { player };
            p.hostFloorCounter = 1;
            p.remotePlayers[1] = new Peer { netPos = new Vector3(), floor = 1 };
            p.NoteReportedCrest(1);
            byte[] request = Request(door.Id, 41, 1);
            Check(p.ApplyCrestDoorRequestForTest(request, 1) == 1 && door.nativeOpens == 0 && player.removals == 0,
                "accepted request waits for the native coroutine");
            Drain(GameManager.Instance.Dungeon);
            Check(door.nativeOpens == 1 && player.removals == 1
                && player.passiveItems.Count == 0 && FindCrestDoor(door).completed,
                "host native open consumes its local canonical crest");
            p.TickCrestDoorStates(1);
            Check(p.packets.Count == 1, "host publishes the completed door state");
            CrestDoorEvent completion;
            Check(CrestDoorWire.TryRead(p.packets[0], Magic, ProtocolRevision, out completion)
                && completion.Id == door.Id, "completion broadcast uses the existing terminal shape");
            Check(p.ApplyCrestDoorRequestForTest(request, 1) != 1 && door.nativeOpens == 1
                && player.removals == 1, "a retransmitted request cannot reopen a completed door");

            p = Setup(false, out door); Bind(door);
            player = new PlayerController { IsPrimaryPlayer = true };
            GameManager.Instance.PrimaryPlayer = player;
            GameManager.Instance.AllPlayers = new[] { player };
            p.remotePlayers[1] = new Peer { netPos = new Vector3(), floor = 1 };
            Check(p.ApplyCrestDoorRequestForTest(Request(door.Id, 42, 1), 1) != 1 && door.nativeOpens == 0,
                "host rejects a request when the reported inventory lacks a crest");

            player.passiveItems.Add(new CathedralCrestItem { PickupObjectId = 305 });
            p.NoteReportedCrest(1);
            p.remotePlayers[1] = new Peer { netPos = new Vector3(20f, 0f, 0f), floor = 1 };
            Check(p.ApplyCrestDoorRequestForTest(Request(door.Id, 43, 1), 1) != 1 && door.nativeOpens == 0,
                "host rejects a request when the requester is away from the door");

            p.remotePlayers[1] = new Peer { netPos = new Vector3(), floor = 2 };
            Check(p.ApplyCrestDoorRequestForTest(Request(door.Id, 44, 1), 1) != 1 && door.nativeOpens == 0,
                "host rejects a request from another floor");

            p.remotePlayers[1] = new Peer { netPos = new Vector3(), floor = 1 };
            Check(p.ApplyCrestDoorRequestForTest(Request(999, 45, 1), 1) != 1 && door.nativeOpens == 0,
                "host rejects a request for an unknown door");

            p = Setup(false, out door); Bind(door);
            p.playerVitals[1] = new PlayerVitals { equipText = "12,45" };
            p.remotePlayers[1] = new Peer { netPos = new Vector3(), floor = 1 };
            Check(p.ApplyCrestDoorRequestForTest(Request(door.Id, 47, 1), 1) != 1 && door.nativeOpens == 0,
                "host rejects a reported inventory without the crest");

            var remoteOnly = new PlayerController();
            GameManager.Instance.PrimaryPlayer = remoteOnly;
            GameManager.Instance.AllPlayers = new PlayerController[0];
            p.playerVitals[1].equipText = "12," + GlobalItemIds.CathedralCrest;
            Check(p.ApplyCrestDoorRequestForTest(Request(door.Id, 46, 1), 1) == 1,
                "remote reported crest admits the request");
            Drain(GameManager.Instance.Dungeon);
            Check(door.nativeOpens == 1 && FindCrestDoor(door).completed,
                "host without any local player still completes the native open");
        }
        public static int Main()
        {
            try { WireChecks(); LifecycleChecks(); ReplayChecks(); ScopeChecks(); InventoryChecks(); ConfirmationChecks(); Console.WriteLine("CREST-STATE checks=" + checks + " failures=0"); return 0; }
            catch (Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
