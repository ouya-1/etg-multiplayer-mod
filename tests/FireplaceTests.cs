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
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static explicit operator Vector3(Vector2 p) { return new Vector3 { x = p.x, y = p.y }; }
        public static explicit operator Vector2(Vector3 p) { return new Vector2(p.x, p.y); }
    }
    public struct Vector3 { public float x, y, z; }
    public class GameObject { public bool activeSelf = true, activeInHierarchy = true; }
    public class Transform { public Vector3 position; }
    public class Component { public GameObject gameObject = new GameObject(); public Transform transform = new Transform(); }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
    }
}
public sealed class MinorBreakable : Component
{
    public int breaks;
    public bool IsBroken;
    public void Break() { breaks++; IsBroken = true; }
}
public sealed class MajorBreakable : Component
{
    public float HitPoints;
    public bool IsDestroyed;
    public void ApplyDamage(float damage, Vector2 direction, bool enemy, bool explosion, bool force)
    { throw new NotSupportedException(); }
}
public sealed class BreakableObject : Component { public void Break() { throw new NotSupportedException(); } }
namespace Dungeonator
{
    public sealed class Dungeon { public DungeonData data = new DungeonData(); }
    public sealed class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public sealed class RoomHandler { public SecretRoomManager secretRoomManager; }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, Flags); }
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name, Flags); }
    }
    public sealed class HarmonyMethod { public HarmonyMethod(Type t, string n) { } }
    public sealed class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { } }
}
public static class NativeRoomLookup
{
    public static RoomHandler Room;
    public static RoomHandler GetAbsoluteRoom(this Vector3 p) { return Room; }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon;
    public PlayerController PrimaryPlayer = new PlayerController();
}
public sealed class HealthHaver { public bool IsDead; }
public sealed class PlayerController
{
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost, IsInputOverridden, IsFalling;
    public Vector2 CenterPosition;
}
public sealed class SpeculativeRigidbody { public bool enabled = true; }
public sealed class SecretRoomManager
{
    public enum SecretRoomRevealStyle { FireplacePuzzle, ShootToBreak }
    public SecretRoomRevealStyle revealStyle;
    public bool IsOpen, Throw, Defer;
    public int Calls;
    public void OpenDoor() { Calls++; if (Throw) throw new Exception("native open failure"); if (!Defer) IsOpen = true; }
}
public sealed class FireplaceController : Component
{
    public int Id = 123, Flips, Extinguishes;
    public bool FailStart, Disposed;
    public GameObject FireObject = new GameObject();
    public SpeculativeRigidbody GrateRigidbody = new SpeculativeRigidbody();
    private bool m_flipped;
    private Action OnInteract;
    public void Bind(SecretRoomManager door) { OnInteract += door.OpenDoor; }
    public IEnumerator Start()
    {
        try { yield return "native wait"; if (FailStart) throw new Exception("native start failure"); }
        finally { Disposed = true; }
    }
    public float GetDistanceToPoint(Vector2 p) { return (float)Math.Sqrt(p.x * p.x + p.y * p.y); }
    public void OnFireExtinguished()
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.FireplaceExtinguishPrefix()) return;
        Extinguishes++; FireObject.activeSelf = false; GrateRigidbody.enabled = false;
    }
    public void Interact(PlayerController p)
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.FireplaceInteractPrefix(this, p) || m_flipped) return;
        m_flipped = true; Flips++; if (OnInteract != null) OnInteract();
    }
}

namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Blockner requests are outside the fireplace fixture."); }
        private sealed class NpcPersonalVariant { public int source; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Personal NPC request is outside the fireplace fixture."); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid owner)
        { throw new NotSupportedException("Personal NPC execution is outside the fireplace fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = /*REVISION*/98;
        // QUEUE_CONSTANTS_SOURCE
        private bool IsClient, sessionStarted = true, hosting = true, localDowned;
        private bool ready = true, TransportReady = true, HasManualPeer = true, remoteFresh = true, remoteDown;
        private byte mySlot = 1;
        private uint environmentRequestCounter;
        private Vector2 remotePosition;
        private sealed class ClientEnvironmentRequest { public int id; public byte[] packet; }
        private readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
        private readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private readonly List<byte> acknowledgements = new List<byte>();
        private readonly List<string> diagnosticKeys = new List<string>(), diagnostics = new List<string>();
        private bool logThrows;
        private readonly System.Diagnostics.Stopwatch profileClock = System.Diagnostics.Stopwatch.StartNew();
        private uint sessionEpoch = 1;
        private int hostFloorCounter = 1, genericApplies, positionReads, environmentActorSlot;
        private float environmentActorExpiresAt;
        private struct PeerHandle { }
        private sealed class Peer
        {
            public Guid participantId;
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 1;
            public PeerHandle handle;
            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        // QUEUE_SOURCE
        private sealed class CrestOfferingTransaction { }
        private readonly Dictionary<Guid,CrestOfferingTransaction> crestOfferings = new Dictionary<Guid,CrestOfferingTransaction>();
        private static Exception OutsideFireplace(string lane) { return new NotSupportedException(lane + " is outside the fireplace fixture."); }
        private void RejectCrestOffering(CrestOfferingTransaction txn) { throw OutsideFireplace("crest rejection"); }
        private void BeginCrestOffering(CrestOfferingTransaction txn, int slot) { throw OutsideFireplace("crest execution"); }
        private void HandleRatMazeInput(byte[] packet, Peer connection) { throw OutsideFireplace("rat maze"); }
        private void HandleCursePotRequest(byte[] packet, Peer connection) { throw OutsideFireplace("curse pot"); }
        private byte ApplyBigShotgunRequest(byte[] packet, int slot) { throw OutsideFireplace("big shotgun"); }
        private byte ApplyRatTrapdoorRequest(RatTrapdoorMessage request) { throw OutsideFireplace("rat trapdoor"); }
        private byte ApplyTorchRequest(TorchEvent request) { throw OutsideFireplace("torch"); }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent request) { throw OutsideFireplace("demon face water"); }
        private byte ApplyHangingInteractionRequest(byte[] packet, int slot) { throw OutsideFireplace("hanging"); }
        private bool TryApplyQueuedEnvironmentTrapRequest(PendingEnvironmentRequest request, EnvironmentTransactionLedger ledger)
        { throw OutsideFireplace("generic trap"); }
        private void SendEnvironmentAck(PeerHandle source, byte status, uint txn, int id, float applied) { acknowledgements.Add(status); }
        private sealed class EnvironmentState
        {
            public int id;
            public byte kind, lastStatus;
            public Vector2 position;
            public bool destroyed;
            public uint revision;
        }
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
        private readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
        private long environmentNoWorkMissingCache, environmentUnknownReplies, environmentTerminalReplies,
            environmentResolveBusyReplies;
        private MinorBreakable lateMinor;
        private bool IsChestCarrySourceTerminal(int id) { throw OutsideFireplace("chest terminal"); }
        private byte OpenChestForClient(int id, Vector2 position) { throw OutsideFireplace("chest open"); }
        private byte ApplyEnvironmentFlipRequest(byte[] packet, int id, int slot, uint txn, PeerHandle source)
        { throw OutsideFireplace("table flip"); }
        private void PublishEnvironmentState(EnvironmentState state, byte status) { }
        private void LogBoth(string text) { }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source)
        {
            genericApplies++;
            if (lateMinor == null) RecordEnvironmentMiss(id);
            return lateMinor;
        }
        private byte ApplyKickableRequest(byte[] packet, int slot) { throw new Exception("wrong kickable dispatcher"); }
        private byte ApplyTruthChestRequest(int id)
        { throw new NotSupportedException("Truth chest requests are outside the fireplace fixture."); }
        private static bool IsEnvironmentDirection(byte direction) { return direction == 0 || direction == 2 || direction == 4 || direction == 6; }
        private static double ProfileSeconds(long ticks) { return 0; }
        private void PerfDeferredWork(double ms, string name) { }
        private void PerfBusinessApplied(float start, string name) { }
        private static int checks;
        private bool EnvironmentSceneReady() { return ready; }
        private static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        private bool IsCoopDown(int slot) { return remoteDown; }
        private bool TryCoopPosition(int slot, out Vector2 position) { positionReads++; position = remotePosition; return remoteFresh; }
        private static int EnvironmentId(byte kind, FireplaceController f) { return f.Id; }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private void EnvironmentLogThrottled(string k, string m)
        {
            if (logThrows) throw new Exception("log unavailable");
            diagnosticKeys.Add(k); diagnostics.Add(m);
        }
        private void DiscardDiagnostic(string k, string m) { }
        private void DispatchEnvironmentRequest(byte[] packet, int id, uint txn)
        {
            pendingEnvironmentRequests.Add(txn, new ClientEnvironmentRequest { id = id, packet = packet });
        }
        private static void Check(bool ok, string message)
        {
            checks++;
            if (!ok) throw new Exception("FAIL: " + message);
        }
        private static EtgMultiplayerPlugin Setup(bool client, out FireplaceController fire, out SecretRoomManager door)
        {
            fireplaceBindings.Clear();
            Instance = new EtgMultiplayerPlugin { IsClient = client };
            GameManager.Instance = new GameManager { Dungeon = new Dungeon() };
            NativeRoomLookup.Room = new RoomHandler();
            door = new SecretRoomManager();
            GameManager.Instance.Dungeon.data.rooms.Add(NativeRoomLookup.Room);
            GameManager.Instance.Dungeon.data.rooms.Add(new RoomHandler { secretRoomManager = door });
            fire = new FireplaceController();
            fire.Bind(door);
            return Instance;
        }
        private static void CompleteStart(FireplaceController fire)
        {
            IEnumerator original = fire.Start();
            FireplaceStartPostfix(fire, ref original);
            while (original.MoveNext()) { }
        }
        private static byte[] State(byte flags, uint sequence)
        {
            return FireplaceWire.Build(Magic, ProtocolRevision, false,
                new FireplaceEvent { Id = 123, Sequence = sequence, Flags = flags });
        }
        private static byte[] Request(byte slot)
        {
            return FireplaceWire.Build(Magic, ProtocolRevision, true,
                new FireplaceEvent { Id = 123, Sequence = 1, Slot = slot });
        }
        public static int Main()
        {
            try
            {
                WireTests();
                QueueTests();
                DiagnosticTests();
                FireplaceController fire;
                SecretRoomManager door;
                var p = Setup(true, out fire, out door);
                p.HandleFireplaceState(State(3, 1));
                p.TickFireplaces(1f);
                Check(fire.Flips == 0 && fire.Extinguishes == 0, "no replay before native initialization");
                Check(!FireplaceInteractPrefix(fire, GameManager.Instance.PrimaryPlayer), "early switch cannot consume one-shot");
                Check(p.pendingEnvironmentRequests.Count == 0, "early switch sends no request");
                IEnumerator start = fire.Start();
                FireplaceStartPostfix(fire, ref start);
                Check(start.MoveNext() && (string)start.Current == "native wait", "wrapper preserves native yield");
                p.TickFireplaces(1f);
                Check(fire.Flips == 0, "first yield is not native readiness");
                Check(!start.MoveNext() && fire.Disposed, "completion disposes original");
                p.TickFireplaces(1f);
                Check(fire.Extinguishes == 1 && fire.Flips == 1 && door.Calls == 1, "late binding replays both native transitions");
                Check(!fire.GrateRigidbody.enabled && !fire.FireObject.activeSelf && door.IsOpen, "native boundary updates grate fire and door");
                p.HandleFireplaceState(State(3, 1)); p.TickFireplaces(1f);
                p.HandleFireplaceState(State(3, 2)); p.TickFireplaces(1f);
                Check(fire.Flips == 1 && fire.Extinguishes == 1 && door.Calls == 1, "duplicates never repeat native side effects");
                Check(!p.replayingFireplace, "successful replay releases authority scope");
                p.HandleFireplaceState(State(1, 3));
                Check(p.fireplaceTerminals[0].value.Flags == 3, "newer partial terminal cannot roll back flipped");
                p.HandleFireplaceState(State(0, 1));
                Check(p.fireplaceTerminals[0].value.Sequence == 2, "stale state cannot replace terminal");
                p.ClearFireplaces();
                Check(p.fireplaceTerminals.Count == 0 && p.fireplaceSequence == 0, "floor reset discards old terminal and sequence");
                Check(FindFireplaceBinding(fire) != null, "network reset retains initialized same-world binding");
                p = Setup(true, out fire, out door);
                CompleteStart(fire);
                fire.OnFireExtinguished(); fire.Interact(GameManager.Instance.PrimaryPlayer);
                Check(fire.Flips == 0 && fire.Extinguishes == 0 && !door.IsOpen, "client native actions do not mutate authority");
                Check(p.pendingEnvironmentRequests.Count == 1, "eligible switch queues existing environment request");
                fire.Interact(GameManager.Instance.PrimaryPlayer);
                Check(p.pendingEnvironmentRequests.Count == 1, "pending switch not submitted twice");
                door.Throw = true; p.HandleFireplaceState(State(3, 1));
                p.TickFireplaces(1f);
                Check(!p.replayingFireplace, "native failure releases authority scope");
                Check(fire.Flips == 1 && door.Calls == 1 && !door.IsOpen
                    && (FireplaceNativeFlags(FindFireplaceBinding(fire)) & FireplaceWire.Flipped) == 0,
                    "consumed switch without successful door callback not completion");
                p = Setup(true, out fire, out door);
                fire.FailStart = true;
                bool threw = false;
                try { CompleteStart(fire); } catch { threw = true; }
                Check(threw && fire.Disposed && FindFireplaceBinding(fire) == null, "failed native start never marks ready");
                p = Setup(true, out fire, out door);
                start = fire.Start(); FireplaceStartPostfix(fire, ref start); start.MoveNext();
                ((IDisposable)start).Dispose();
                Check(fire.Disposed && FindFireplaceBinding(fire) == null, "cancelled native start never marks ready");
                p = Setup(true, out fire, out door);
                start = fire.Start(); FireplaceStartPostfix(fire, ref start); start.MoveNext();
                GameManager.Instance.Dungeon = new Dungeon();
                start.MoveNext();
                Check(FindFireplaceBinding(fire) == null, "old native start cannot bind into new dungeon");
                p = Setup(true, out fire, out door);
                CompleteStart(fire);
                var duplicate = new FireplaceController(); duplicate.Bind(door); CompleteStart(duplicate);
                Check(FindFireplaceBinding(new FireplaceEvent { Id = 123 }) == null, "ambiguous identity never selects first match");
                p.HandleFireplaceState(State(3, 1)); p.TickFireplaces(1f);
                Check(fire.Flips == 0 && duplicate.Flips == 0, "ambiguous replay remains pending");
                fireplaceBindings.RemoveAt(1);
                p.TickFireplaces(1f);
                Check(fire.Flips == 1, "retained terminal recovers after ambiguity removed");
                p = Setup(false, out fire, out door);
                CompleteStart(fire);
                p.remotePosition = new Vector2(1f, 0);
                Check(p.ApplyFireplaceRequest(Request(1), 1) == EnvironmentAckUnknown && fire.Flips == 0, "strict native range boundary");
                p.remotePosition = new Vector2(float.NaN, 0);
                Check(p.ApplyFireplaceRequest(Request(1), 1) == EnvironmentAckUnknown, "nonfinite requester rejected");
                p.remotePosition = new Vector2(0.5f, 0); p.remoteDown = true;
                Check(p.ApplyFireplaceRequest(Request(1), 1) == EnvironmentAckUnknown, "downed requester rejected");
                p.remoteDown = false; p.remoteFresh = false;
                Check(p.ApplyFireplaceRequest(Request(1), 1) == EnvironmentAckUnknown, "stale requester rejected");
                p.remoteFresh = true;
                Check(p.ApplyFireplaceRequest(Request(2), 1) == EnvironmentAckUnknown, "request slot must match transport");
                var savedRoom = NativeRoomLookup.Room; NativeRoomLookup.Room = new RoomHandler();
                Check(p.ApplyFireplaceRequest(Request(1), 1) == EnvironmentAckUnknown, "other room cannot interact through wall");
                NativeRoomLookup.Room = savedRoom;
                Check(p.ApplyFireplaceRequest(Request(1), 1) == EnvironmentAckApplied && door.Calls == 1, "host validates then invokes native switch");
                Check(p.ApplyFireplaceRequest(Request(1), 1) == EnvironmentAckApplied && door.Calls == 1, "host duplicate respects native one-shot");
                p.TickFireplaces(1f); p.TickFireplaces(1f);
                Check(p.broadcasts.Count == 4, "periodic snapshots repair lost terminal delivery");
                FireplaceEvent published;
                Check(FireplaceWire.TryRead(p.broadcasts[3], Magic, ProtocolRevision, false, out published)
                    && published.Flags == 2, "host snapshot reports observed state not invented extinguish");
                p = Setup(true, out fire, out door); CompleteStart(fire);
                p.ready = false; p.HandleFireplaceState(State(3, 1)); p.TickFireplaces(1f);
                Check(fire.Flips == 0, "loading cannot replay native transition");
                p.ready = true; GameManager.Instance.Dungeon = new Dungeon(); p.TickFireplaces(1f);
                Check(fire.Flips == 0, "old binding cannot execute in a new dungeon");
                p = Setup(true, out fire, out door); CompleteStart(fire);
                for (int i = 0; i < 65; i++)
                    p.HandleFireplaceState(FireplaceWire.Build(Magic, ProtocolRevision, false,
                        new FireplaceEvent { Id = i + 1, Sequence = 1 }));
                Check(p.fireplaceTerminals.Count == 64, "terminal retention bounded");
                p = Setup(false, out fire, out door);
                p.sessionStarted = false;
                Check(FireplaceInteractPrefix(fire, null) && FireplaceExtinguishPrefix(), "offline native behavior unchanged");
                PositionWaitTests();
                Console.WriteLine("PASS fireplace checks=" + checks + " nativeUnityExecution=false");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e); Console.WriteLine("Fireplace checks=" + checks + " failures=1"); return 1; }
        }
        private static void DiagnosticTests()
        {
            FireplaceController fire;
            SecretRoomManager door;
            var p = Setup(false, out fire, out door);
            CompleteStart(fire);
            var value = new FireplaceEvent { Id = 123, Sequence = 58, Slot = 1 };
            byte[] request = FireplaceWire.Build(Magic, ProtocolRevision, true, value);
            p.remotePosition = new Vector2(1.125f, 0.0625f);
            Check(p.ApplyFireplaceRequest(request, 1) == EnvironmentAckUnknown
                && fire.Flips == 0 && p.broadcasts.Count == 0, "diagnostic range rejection retains behavior");
            Check(p.diagnostics.Count == 1 && p.diagnostics[0].Contains("reason=range id=123 txn=58 slot=1 wireSlot=1")
                && p.diagnostics[0].Contains("position=1.125,0.0625")
                && p.diagnostics[0].Contains("flags=0 registeredBindings=1"), "diagnostic identifies exact rejected request");
            Check(p.diagnosticKeys[0] == "fireplace-reject-range", "diagnostic throttle key excludes transaction");
            p.logThrows = true;
            Check(p.ApplyFireplaceRequest(request, 1) == EnvironmentAckUnknown
                && fire.Flips == 0 && door.Calls == 0, "diagnostic log failure preserves rejection");
            p.logThrows = false;
            p.remotePosition = new Vector2(float.NaN, 0);
            Check(p.ApplyFireplaceRequest(request, 1) == EnvironmentAckUnknown
                && p.diagnostics[p.diagnostics.Count - 1].Contains("reason=position-nonfinite"), "diagnostic nonfinite position");
            p.remotePosition = new Vector2(0.5f, 0); p.remoteFresh = false;
            Check(p.ApplyFireplaceRequest(request, 1) == EnvironmentAckUnknown
                && p.diagnostics[p.diagnostics.Count - 1].Contains("reason=position-unavailable"), "diagnostic unavailable position");
            p.remoteFresh = true; p.remoteDown = true;
            Check(p.ApplyFireplaceRequest(request, 1) == EnvironmentAckUnknown
                && p.diagnostics[p.diagnostics.Count - 1].Contains("reason=down"), "diagnostic downed requester");
            p.remoteDown = false;
            Check(p.ApplyFireplaceRequest(request, 2) == EnvironmentAckUnknown
                && p.diagnostics[p.diagnostics.Count - 1].Contains("reason=slot"), "diagnostic transport slot mismatch");
            Check(p.ApplyFireplaceRequest(new byte[1], 1) == EnvironmentAckUnknown
                && p.diagnostics[p.diagnostics.Count - 1].Contains("reason=context-or-wire"), "diagnostic malformed request");
            var savedRoom = NativeRoomLookup.Room; NativeRoomLookup.Room = new RoomHandler();
            Check(p.ApplyFireplaceRequest(request, 1) == EnvironmentAckUnknown
                && p.diagnostics[p.diagnostics.Count - 1].Contains("reason=room"), "diagnostic wrong room");
            NativeRoomLookup.Room = savedRoom;
            value.Id = 124;
            Check(p.ApplyFireplaceRequest(FireplaceWire.Build(Magic, ProtocolRevision, true, value), 1) == EnvironmentAckUnknown
                && p.diagnostics[p.diagnostics.Count - 1].Contains("reason=binding"), "diagnostic missing binding");
            int logged = p.diagnostics.Count;
            Check(p.ApplyFireplaceRequest(request, 1) == EnvironmentAckApplied
                && p.diagnostics.Count == logged && door.Calls == 1, "accepted request emits no rejection diagnostic");
            p = Setup(false, out fire, out door); CompleteStart(fire); door.Defer = true;
            Check(p.ApplyFireplaceRequest(request, 1) == EnvironmentAckUnknown
                && p.diagnostics[0].Contains("reason=native-incomplete")
                && fire.Flips == 1 && door.Calls == 1 && !door.IsOpen
                && p.broadcasts.Count == 0, "diagnostic native callback remains incomplete");
        }
        private static void WireTests()
        {
            FireplaceEvent read;
            byte[] packet = State(3, 1);
            Check(FireplaceWire.TryRead(packet, Magic, ProtocolRevision, false, out read) && read.Flags == 3, "state wire roundtrip");
            Check(FireplaceWire.TryRead(Request(1), Magic, ProtocolRevision, true, out read), "request wire roundtrip");
            Check(!FireplaceWire.TryRead(null, Magic, ProtocolRevision, false, out read), "null packet rejected");
            Check(!FireplaceWire.TryRead(new byte[39], Magic, ProtocolRevision, false, out read), "short packet rejected");
            foreach (int offset in new int[] { 0, 4, 5, 6, 7, 24, 25, 26, 27, 28, 35, 39 })
            {
                byte[] bad = (byte[])packet.Clone();
                if (offset == 7) bad[offset] ^= 1;
                else bad[offset] = 255;
                Check(!FireplaceWire.TryRead(bad, Magic, ProtocolRevision, false, out read), "invalid wire field " + offset);
            }
            foreach (float n in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                byte[] bad = (byte[])packet.Clone(); Array.Copy(BitConverter.GetBytes(n), 0, bad, 16, 4);
                Check(!FireplaceWire.TryRead(bad, Magic, ProtocolRevision, false, out read), "nonfinite wire coordinate");
            }
            var previous = new FireplaceEvent { Id = 1, Sequence = uint.MaxValue, Flags = 1 };
            var next = new FireplaceEvent { Id = 1, Sequence = 1, Flags = 3 };
            Check(FireplaceWire.Supersedes(previous, next), "serial wrap accepted");
            next.X = 1;
            Check(!FireplaceWire.Supersedes(previous, next), "identity position cannot change");
            next.X = 0; next.Flags = 0;
            Check(!FireplaceWire.Supersedes(previous, next), "irreversible flags cannot regress");
            Check(!FireplaceWire.TryRead(Request(0), Magic, ProtocolRevision, true, out read), "host slot cannot send client request");
            Check(!FireplaceWire.TryRead(State(0, 1), Magic, ProtocolRevision, true, out read), "state cannot masquerade as request");
        }

        private static void PositionWaitTests()
        {
            FireplaceController fire;
            SecretRoomManager door;
            Time.unscaledTime = 10f;
            var p = Setup(false, out fire, out door); CompleteStart(fire);
            var peer = new Peer();
            byte[] request = Request(1);
            p.remotePosition = new Vector2(1.068f, 0);
            p.HandleEnvironmentRequest(request, peer);
            p.TickHostEnvironmentRequests();
            Check(p.pendingHostEnvironmentCount == 1 && peer.environmentInFlight == 1
                && peer.environmentLedger.StatusOf(1) == EnvironmentAckBusy
                && p.acknowledgements.Count == 0 && fire.Flips == 0 && door.Calls == 0,
                "outdated range retains original queued action without success");
            Check(p.positionReads == 1, "waiting request checked at most once per frame");
            p.HandleEnvironmentRequest(request, peer);
            Check(p.pendingHostEnvironmentCount == 1 && peer.environmentInFlight == 1
                && p.acknowledgements[0] == EnvironmentAckBusy, "waiting duplicate stays busy without extra queue entry");
            Time.unscaledTime = 10.2f;
            p.remotePosition = new Vector2(0.875f, 0);
            p.TickHostEnvironmentRequests();
            Check(p.pendingHostEnvironmentCount == 0 && peer.environmentInFlight == 0
                && p.acknowledgements[1] == EnvironmentAckApplied && door.Calls == 1,
                "later native-range pose executes original transaction");
            p.HandleEnvironmentRequest(request, peer);
            Check(p.acknowledgements[2] == EnvironmentAckApplied && door.Calls == 1,
                "pose-wait completion remains idempotent");

            foreach (string failure in new[] { "range", "boundary", "down", "stale", "nonfinite", "room",
                "world", "loading", "epoch", "floor", "generation" })
            {
                Time.unscaledTime = 20f;
                p = Setup(false, out fire, out door); CompleteStart(fire); peer = new Peer();
                p.remotePosition = new Vector2(1.068f, 0);
                p.HandleEnvironmentRequest(request, peer); p.TickHostEnvironmentRequests();
                Time.unscaledTime = 20.49f;
                p.HandleEnvironmentRequest(request, peer); p.TickHostEnvironmentRequests();
                Check(p.pendingHostEnvironmentCount == 1 && peer.environmentInFlight == 1,
                    "position retry does not release in-flight capacity " + failure);
                p.remotePosition = new Vector2(0.875f, 0);
                if (failure == "range" || failure == "boundary")
                {
                    Time.unscaledTime = 20.5f;
                    p.remotePosition = new Vector2(failure == "boundary" ? 1f : 1.068f, 0);
                }
                if (failure == "down") p.remoteDown = true;
                if (failure == "stale") p.remoteFresh = false;
                if (failure == "nonfinite") p.remotePosition.x = float.NaN;
                if (failure == "room") NativeRoomLookup.Room = new RoomHandler();
                if (failure == "world") GameManager.Instance.Dungeon = new Dungeon();
                if (failure == "loading") p.ready = false;
                if (failure == "epoch") p.sessionEpoch++;
                if (failure == "floor") p.hostFloorCounter++;
                if (failure == "generation") peer.connectionGeneration++;
                p.TickHostEnvironmentRequests();
                Check(p.pendingHostEnvironmentCount == 0 && peer.environmentInFlight == 0
                    && p.acknowledgements[p.acknowledgements.Count - 1] == EnvironmentAckUnknown
                    && peer.environmentLedger.StatusOf(1) == EnvironmentAckUnknown && door.Calls == 0,
                    "waiting action revalidates or expires " + failure);
                p.remotePosition = new Vector2(0.5f, 0);
                p.HandleEnvironmentRequest(request, peer);
                Check(p.pendingHostEnvironmentCount == 0 && door.Calls == 0
                    && p.acknowledgements[p.acknowledgements.Count - 1] == EnvironmentAckUnknown,
                    "expired waiting transaction cannot resurrect " + failure);
            }
            Time.unscaledTime = 30f;
            p = Setup(false, out fire, out door); CompleteStart(fire); peer = new Peer();
            p.remotePosition = new Vector2(1.068f, 0);
            p.HandleEnvironmentRequest(request, peer);
            var other = new Peer();
            var work = new PendingEnvironmentRequest { packet = new byte[40], slot = 1, txn = 2,
                floor = p.hostFloorCounter, epoch = p.sessionEpoch, connectionGeneration = other.connectionGeneration };
            p.HostEnvironmentQueueFor(other).requests.Enqueue(work);
            p.pendingHostEnvironmentCount++; other.environmentInFlight++;
            p.TickHostEnvironmentRequests();
            Check(p.genericApplies == 1 && other.environmentInFlight == 0 && peer.environmentInFlight == 1
                && p.pendingHostEnvironmentCount == 1 && p.positionReads == 1,
                "waiting fireplace does not monopolize another connection");
            Time.unscaledTime = 30.5f; p.logThrows = true;
            p.TickHostEnvironmentRequests();
            Check(p.pendingHostEnvironmentCount == 0 && peer.environmentInFlight == 0
                && peer.environmentLedger.StatusOf(1) == EnvironmentAckUnknown,
                "position expiry survives unavailable diagnostic logger");
            Time.unscaledTime = 0f;
        }

        private static void GenericLedgerRetry()
        {
            Time.unscaledTime = 10f;
            FireplaceController fire;
            SecretRoomManager door;
            var host = Setup(false, out fire, out door);
            var peer = new Peer();
            byte[] request = Request(1);
            request[24] = EnvironmentDamaged;
            request[25] = EnvironmentMinor;
            BitConverter.GetBytes(1f).CopyTo(request, 28);
            host.HandleEnvironmentRequest(request, peer);
            host.HandleEnvironmentRequest(request, peer);
            Check(host.pendingHostEnvironmentCount == 1 && peer.environmentInFlight == 1
                && host.acknowledgements.Count == 1 && host.acknowledgements[0] == EnvironmentAckBusy,
                "generic in-flight duplicate cannot requeue");
            host.TickHostEnvironmentRequests();
            Check(host.genericApplies == 1 && host.pendingHostEnvironmentCount == 0 && peer.environmentInFlight == 0
                && host.acknowledgements.Count == 2 && host.acknowledgements[1] == EnvironmentAckBusy
                && peer.environmentLedger.StatusOf(1) == EnvironmentLedgerRetryable,
                "generic miss returns wire Busy and stores only internal Retryable");

            int id = BitConverter.ToInt32(request, 8);
            Check(host.environmentIndexMissingUntil[id] == 10.5f, "index miss is cached for exactly 0.5s");
            host.lateMinor = new MinorBreakable();
            Time.unscaledTime = 10.49f;
            host.HandleEnvironmentRequest(request, peer);
            Check(host.genericApplies == 1 && host.pendingHostEnvironmentCount == 0 && host.environmentNoWorkMissingCache == 1
                && host.acknowledgements[2] == EnvironmentAckBusy && peer.environmentLedger.StatusOf(1) == EnvironmentLedgerRetryable,
                "cached miss does not queue another lookup or settle the serial");
            Time.unscaledTime = 10.5f;
            host.HandleEnvironmentRequest(request, peer);
            Check(host.pendingHostEnvironmentCount == 1 && peer.environmentInFlight == 1 && host.genericApplies == 1
                && peer.environmentLedger.StatusOf(1) == EnvironmentAckBusy && host.acknowledgements.Count == 3,
                "same retryable serial requeues after lookup can resolve it");
            host.HandleEnvironmentRequest(request, peer);
            Check(host.pendingHostEnvironmentCount == 1, "readmitted generic transaction is in flight again");
            host.TickHostEnvironmentRequests();
            host.HandleEnvironmentRequest(request, peer);
            Check(host.genericApplies == 2 && host.lateMinor.breaks == 1
                && host.pendingHostEnvironmentCount == 0 && peer.environmentInFlight == 0
                && host.acknowledgements[host.acknowledgements.Count - 1] == EnvironmentAckApplied
                && peer.environmentLedger.StatusOf(1) == EnvironmentAckApplied,
                "actual success is committed and replayed without native re-execution");

            request = Request(1);
            BitConverter.GetBytes(2u).CopyTo(request, 12);
            request[24] = EnvironmentDamaged;
            request[25] = EnvironmentMinor;
            BitConverter.GetBytes(1f).CopyTo(request, 28);
            host.HandleEnvironmentRequest(request, peer);
            host.TickHostEnvironmentRequests();
            host.HandleEnvironmentRequest(request, peer);
            Check(host.genericApplies == 3 && host.lateMinor.breaks == 1 && host.pendingHostEnvironmentCount == 0
                && peer.environmentLedger.StatusOf(2) == EnvironmentAckTerminal
                && host.acknowledgements[host.acknowledgements.Count - 1] == EnvironmentAckTerminal,
                "actual terminal response remains Terminal on duplicate");
            Check(host.acknowledgements.TrueForAll(status => status <= EnvironmentAckBusy),
                "retryable marker never appears in ACKs");
            Time.unscaledTime = 0f;
        }

        private static void QueueTests()
        {
            GenericLedgerRetry();
            FireplaceController fire;
            SecretRoomManager door;
            var p = Setup(false, out fire, out door);
            CompleteStart(fire);
            var peer = new Peer();
            var request = Request(1);
            p.HandleEnvironmentRequest(request, peer);
            Check(p.pendingHostEnvironmentCount == 1 && peer.environmentInFlight == 1 && fire.Flips == 0,
                "receive pump queues without running native switch");
            p.HandleEnvironmentRequest(request, peer);
            Check(p.pendingHostEnvironmentCount == 1 && p.acknowledgements[0] == EnvironmentAckBusy,
                "queued duplicate cannot acknowledge execution");
            p.TickHostEnvironmentRequests();
            Check(p.pendingHostEnvironmentCount == 0 && peer.environmentInFlight == 0 && door.Calls == 1
                && p.genericApplies == 0 && p.acknowledgements[1] == EnvironmentAckApplied,
                "queued request uses fireplace native dispatcher");
            p.HandleEnvironmentRequest(request, peer);
            Check(p.pendingHostEnvironmentCount == 0 && door.Calls == 1
                && p.acknowledgements[2] == EnvironmentAckApplied, "completed duplicate returns committed ledger result");
            foreach (string identity in new[] { "epoch", "floor", "generation" })
            {
                p = Setup(false, out fire, out door); CompleteStart(fire); peer = new Peer();
                p.HandleEnvironmentRequest(request, peer);
                if (identity == "epoch") p.sessionEpoch++;
                if (identity == "floor") p.hostFloorCounter++;
                if (identity == "generation") peer.connectionGeneration++;
                p.TickHostEnvironmentRequests();
                Check(fire.Flips == 0 && peer.environmentInFlight == 0 && p.pendingHostEnvironmentCount == 0
                    && p.acknowledgements[0] == EnvironmentAckUnknown, "queued stale identity rejected " + identity);
                p.HandleEnvironmentRequest(request, peer);
                Check(p.acknowledgements[1] == EnvironmentAckUnknown, "stale request duplicate remains terminal");
            }
            foreach (bool totalCapacity in new[] { false, true })
            {
                p = Setup(false, out fire, out door); CompleteStart(fire); peer = new Peer();
                if (totalCapacity) p.pendingHostEnvironmentCount = PendingHostRequestCapacity;
                else peer.environmentInFlight = PendingHostRequestPerConnection;
                p.HandleEnvironmentRequest(request, peer);
                Check(p.acknowledgements[0] == EnvironmentAckBusy && peer.environmentLedger.Count == 0,
                    "queue capacity rejection does not poison retry");
                peer.environmentInFlight = p.pendingHostEnvironmentCount = 0;
                p.HandleEnvironmentRequest(request, peer); p.TickHostEnvironmentRequests();
                Check(door.Calls == 1 && p.acknowledgements[1] == EnvironmentAckApplied, "queue capacity retry executes");
            }
            p = Setup(false, out fire, out door); CompleteStart(fire); peer = new Peer();
            for (uint i = 1; i <= 4; i++)
            {
                request = Request(1); Array.Copy(BitConverter.GetBytes(i), 0, request, 12, 4);
                p.HandleEnvironmentRequest(request, peer);
            }
            p.TickHostEnvironmentRequests();
            Check(p.pendingHostEnvironmentCount == 1 && p.acknowledgements.Count == HostEnvironmentRequestsPerFrame,
                "shared per-frame native budget retained");
            p.TickHostEnvironmentRequests();
            Check(p.pendingHostEnvironmentCount == 0 && door.Calls == 1, "queued distinct transactions preserve one native switch");
            p = Setup(false, out fire, out door); CompleteStart(fire); peer = new Peer(); door.Throw = true;
            request = Request(1);
            p.HandleEnvironmentRequest(request, peer); p.TickHostEnvironmentRequests();
            p.HandleEnvironmentRequest(request, peer);
            Check(p.acknowledgements[0] == EnvironmentAckUnknown && p.acknowledgements[1] == EnvironmentAckUnknown,
                "native failure commits no success and duplicates stay refused");
            p = Setup(false, out fire, out door); peer = new Peer();
            p.HandleEnvironmentRequest(null, peer);
            p.HandleEnvironmentRequest(new byte[1], peer);
            p.HandleEnvironmentRequest(Request(2), peer);
            request = Request(1); request[39] = 1; p.HandleEnvironmentRequest(request, peer);
            request = Request(1); request[7]--; p.HandleEnvironmentRequest(request, peer);
            Check(peer.environmentLedger.Count == 0 && p.pendingHostEnvironmentCount == 0,
                "malformed and spoofed requests never enter ledger or queue");
        }
    }
}
