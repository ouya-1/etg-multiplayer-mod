using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float first, float second) { x = first; y = second; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static bool operator ==(Vector2 first, Vector2 second) { return first.x == second.x && first.y == second.y; }
        public static bool operator !=(Vector2 first, Vector2 second) { return !(first == second); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public class Transform { public Vector3 position; }
    public class Component { public Transform transform = new Transform(); public bool isActiveAndEnabled = true; }
    public class Renderer { public bool enabled; }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator
{
    public class Dungeon
    {
        public DungeonData data = new DungeonData();
        public readonly List<IEnumerator> routines = new List<IEnumerator>();
        public void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) routines.Add(routine); }
        public void Finish()
        {
            foreach (IEnumerator routine in routines) while (routine.MoveNext()) { }
            routines.Clear();
        }
    }
    public partial class DungeonData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class RoomHandler { }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] arguments = null)
        {
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            return arguments == null ? type.GetMethod(name, flags) : type.GetMethod(name, flags, null, arguments, null);
        }
    }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public class Harmony { public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { } }
}
public static class RoomLookup
{
    public static RoomHandler room;
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return room; }
}
public partial class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers;
}
public class PassiveItem { public int PickupObjectId = 305; }
public class CathedralCrestItem : PassiveItem { }
public class HealthHaver { public bool HasCrest; }
public partial class PlayerController
{
    public HealthHaver healthHaver = new HealthHaver();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public int removals;
    public void RemovePassiveItem(int pickup)
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.CrestDoorRemovePassivePrefix(this, pickup)) return;
        int index = passiveItems.FindIndex(item => item.PickupObjectId == pickup);
        if (index < 0) return;
        passiveItems.RemoveAt(index);
        healthHaver.HasCrest = false;
        removals++;
    }
}
public class SpeculativeRigidbody { public Vector2 Velocity; }
public class tk2dSprite { public Renderer renderer = new Renderer(); }
public class CrestDoorController : Component
{
    public int Id = 123, nativeOpens;
    public bool m_isOpen;
    public SpeculativeRigidbody SarcoRigidbody = new SpeculativeRigidbody();
    public tk2dSprite CrestSprite = new tk2dSprite();
    public IEnumerator Start() { yield break; }
    public IEnumerator Open()
    {
        IEnumerator routine = NativeOpen();
        EtgMultiplayer.EtgMultiplayerPlugin.CrestDoorOpenPostfix(this, ref routine);
        return routine;
    }
    private IEnumerator NativeOpen()
    {
        nativeOpens++;
        m_isOpen = true;
        CrestSprite.renderer.enabled = true;
        foreach (PlayerController player in GameManager.Instance.AllPlayers)
        {
            PassiveItem crest = player.passiveItems.Find(item => item is CathedralCrestItem);
            if (crest != null) player.RemovePassiveItem(crest.PickupObjectId);
        }
        SarcoRigidbody.Velocity = new Vector2(0, -0.5f);
        yield return null;
        SarcoRigidbody.Velocity = Vector2.zero;
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; public bool IsValid { get { return id != 0; } } }
    public class Peer
    {
        public Guid participantId;
        public int assignedSlot, floor = 1, environmentInFlight;
        public float lastRx;
        public bool hasPos = true;
        public uint connectionGeneration = 1;
        public Vector3 netPos;
        public PeerHandle handle;
        public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
    }
    public struct TorchEvent { public int Id; }
    public struct DemonFaceWaterEvent { public int Id; }
    internal sealed class RatTrapdoorMessage { }
    internal static class RatTrapdoorWire
    {
        internal const byte EnvironmentKind = 19;
        internal static RatTrapdoorMessage Read(byte[] packet)
        { throw new InvalidOperationException("RatTrapdoor is outside the Crest fixture scenarios."); }
    }
    public static class FireplaceWire { public const byte EnvironmentKind = 9; }
    public static class KickableWire { public const byte EnvironmentKind = 10; }
    public static class TorchWire { public const byte EnvironmentKind = 14; }
    public static class DemonFaceWaterWire { public const byte EnvironmentKind = 15; }
    public static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcPersonalVariant { public int source; }
        private sealed partial class FloorDescriptor { }
        private sealed class Sent
        {
            public EtgMultiplayerPlugin sender;
            public PeerHandle destination;
            public byte[] packet;
        }
        public static EtgMultiplayerPlugin Instance;
        private static readonly Queue<Sent> network = new Queue<Sent>();
        private static readonly Dictionary<int, EtgMultiplayerPlugin> worlds = new Dictionary<int, EtgMultiplayerPlugin>();
        private static readonly FieldInfo CrestIsOpen = typeof(CrestDoorController).GetField("m_isOpen");
        private static readonly MethodInfo CrestOpen = typeof(CrestDoorController).GetMethod("Open");
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;
        private const float EnvironmentRequestTotalTimeout = 5f, PeerTimeout = 8f, FireplacePositionWaitSeconds = 1f;
        private const int HostEnvironmentRequestsPerFrame = 3, PendingHostRequestCapacity = 1024, PendingHostRequestPerConnection = 256;
        private const byte EnvironmentAckApplied = 1, EnvironmentAckUnknown = 3, EnvironmentAckBusy = 4;
        private const byte EnvironmentChest = 5, EnvironmentTruthChestUnsealed = 8, BigShotgunEnvironmentKind = 16;
        private const byte EnvironmentHangingRequest = 9;
        private bool sessionStarted = true, hosting, IsClient, applyingRecovery, clientJournalRestoreActive, dialog, generationAssemblyOpen, standing = true;
        private bool saveAvailable = true;
        private bool recoveryRuntimeEnabled = true;
        private byte mySlot;
        private uint sessionEpoch = 1, environmentRequestCounter;
        private int myFloor = 1, hostFloorCounter = 1;
        private Guid participantId = Guid.NewGuid();
        private PeerHandle handle, manualPeer;
        private bool TransportReady { get { return true; } }
        private bool HasManualPeer { get { return manualPeer.IsValid; } }
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly List<HostEnvironmentQueue> pendingHostEnvironmentRequests = new List<HostEnvironmentQueue>();
        private int pendingHostEnvironmentCount, pendingHostEnvironmentCursor;
        private long environmentRequestsStale;
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private GameManager game;
        private RoomHandler room;
        private CrestDoorController door;
        private readonly List<CrestDoorBinding> testBindings = new List<CrestDoorBinding>();
        private byte[] savedCrest;
        private List<PassiveItem> savedInventory;
        private int regularApplications, commitWrites;

        private sealed class PickupState { public int pickupId; public byte kind = 2, flags; }
        private sealed class RecoveryEquipment { public PickupState state; }
        private sealed class RecoveryInventory
        {
            public readonly List<RecoveryEquipment> passives = new List<RecoveryEquipment>();
        }
        private static Action inventoryCaptureCallback;
        private static RecoveryInventory CaptureRecoveryInventory(PlayerController player)
        {
            var result = new RecoveryInventory();
            foreach (PassiveItem item in player.passiveItems)
                result.passives.Add(new RecoveryEquipment { state = new PickupState { pickupId = item.PickupObjectId } });
            if (inventoryCaptureCallback != null) inventoryCaptureCallback();
            return result;
        }
        private static void RequireRecovery(bool valid, string message)
        { if (!valid) throw new InvalidDataException(message); }

        /*PENDING_REQUEST*/
        /*HOST_QUEUE*/
        /*QUEUE_FOR*/
        /*HOST_TICK*/
        /*CONVERSATION_OFFERING*/

        private bool EnvironmentSceneReady() { return standing && !dialog; }
        private bool IsHostOrClientLoading() { return !standing; }
        private static bool FloorAlreadyStandsHere(FloorDescriptor descriptor) { return Instance.standing; }
        private bool CanUseLocalNpc(PlayerController player) { return standing && player == game.PrimaryPlayer; }
        private bool EnsureNpcHostTransactions() { return true; }
        private static int EnvironmentId(byte kind, Component component) { return ((CrestDoorController)component).Id; }
        private static double ProfileSeconds(long ticks) { return 0; }
        private void PerfDeferredWork(double time, string section) { }
        private void PerfBusinessApplied(float receivedAt, string section) { }
        private void EnvironmentLogThrottled(string key, string text) { }
        private byte ApplyTruthChestRequest(int id) { return 1; }
        private byte ApplyBigShotgunRequest(byte[] packet, int slot) { return 1; }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot) { return 1; }
        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool wait) { return 1; }
        private byte ApplyKickableRequest(byte[] packet, int slot) { return 1; }
        private byte ApplyTorchRequest(TorchEvent value) { return 1; }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value) { return 1; }
        private byte ApplyRatTrapdoorRequest(RatTrapdoorMessage value)
        { throw new InvalidOperationException("RatTrapdoor is outside the Crest fixture scenarios."); }
        private byte ApplyHangingInteractionRequest(byte[] packet, int slot)
        { throw new InvalidOperationException("Hanging interaction is outside the Crest fixture scenarios."); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant value, Guid owner) { return 1; }
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint request, PeerHandle source) { regularApplications++; return EnvironmentAckApplied; }
        private const byte EnvironmentLedgerRetryable = 5;
        private const byte EnvironmentTrapRequest = 6;
        private bool TryApplyQueuedEnvironmentTrapRequest(PendingEnvironmentRequest request, EnvironmentTransactionLedger ledger)
        { throw new NotSupportedException(); }
        private void QueueRecoveryReceive(byte[] packet, PeerHandle source) { ProcessReceivedCrestOffering(packet, source); }
        private void SendEnvironmentAck(PeerHandle source, byte answer, uint request, int id, float applied) { }
        private void BroadcastWorldPacket(byte[] packet)
        {
            foreach (EtgMultiplayerPlugin peer in worlds.Values)
                if (peer.IsClient) network.Enqueue(new Sent { sender = this, destination = peer.handle, packet = packet });
        }
        private void SendRunPacket(byte[] packet, PeerHandle destination)
        { network.Enqueue(new Sent { sender = this, destination = destination, packet = packet }); }
        private bool PersistNpcContributionState()
        {
            if (!saveAvailable) return false;
            using (var stream = new MemoryStream())
            {
                WriteCrestRecovery(new BinaryWriter(stream), CaptureCrestRecovery(game.PrimaryPlayer));
                savedCrest = stream.ToArray();
            }
            savedInventory = new List<PassiveItem>(game.PrimaryPlayer.passiveItems);
            foreach (var transaction in crestOfferings.Values)
                if (transaction.committed) { commitWrites++; break; }
            return true;
        }

        private void Activate()
        {
            Instance = this;
            GameManager.Instance = game;
            RoomLookup.room = room;
            crestDoorBindings.Clear();
            crestDoorBindings.AddRange(testBindings);
        }
        private static EtgMultiplayerPlugin Create(byte slot, bool crest)
        {
            var plugin = new EtgMultiplayerPlugin { mySlot = slot, IsClient = slot != 0, hosting = slot == 0,
                handle = new PeerHandle { id = slot + 1 }, manualPeer = new PeerHandle { id = 1 } };
            plugin.game = new GameManager { PrimaryPlayer = new PlayerController() };
            plugin.game.AllPlayers = new[] { plugin.game.PrimaryPlayer };
            plugin.room = new RoomHandler();
            plugin.game.Dungeon.data.rooms.Add(plugin.room);
            plugin.door = new CrestDoorController();
            plugin.Activate();
            RegisterCrestDoor(plugin.door, plugin.game.Dungeon);
            plugin.testBindings.AddRange(crestDoorBindings);
            if (crest) plugin.GiveCrest();
            worlds.Add(plugin.handle.id, plugin);
            return plugin;
        }
        private CathedralCrestItem GiveCrest()
        {
            var item = new CathedralCrestItem();
            game.PrimaryPlayer.passiveItems.Add(item);
            game.PrimaryPlayer.healthHaver.HasCrest = true;
            return item;
        }
        private void Confirm()
        {
            Activate();
            var item = game.PrimaryPlayer.passiveItems.Find(value => value is CathedralCrestItem) as CathedralCrestItem;
            Check(ScheduleCrestDoorOffering(door, game.PrimaryPlayer, item), "confirmation admitted");
        }
        private static EtgMultiplayerPlugin[] Setup(params bool[] held)
        {
            network.Clear(); worlds.Clear(); Time.unscaledTime = 0;
            var result = new EtgMultiplayerPlugin[held.Length];
            for (byte slot = 0; slot < held.Length; slot++) result[slot] = Create(slot, held[slot]);
            for (int slot = 1; slot < result.Length; slot++)
            {
                var connection = new Peer { assignedSlot = slot, participantId = result[slot].participantId, handle = result[slot].handle };
                result[0].peers.Add(connection.handle, connection);
                result[0].remotePlayers.Add(slot, connection);
            }
            return result;
        }
        private static void Pump()
        {
            int remaining = 200;
            while (network.Count > 0)
            {
                Check(remaining-- > 0, "finite protocol exchange");
                Sent sent = network.Dequeue();
                EtgMultiplayerPlugin target = worlds[sent.destination.id];
                target.Activate();
                if (sent.packet[4] == CrestOfferingWire.Message) target.HandleCrestOfferingPacket(sent.packet, sent.sender.handle);
                else target.HandleCrestDoorState(sent.packet);
            }
        }
        private void Tick()
        {
            Activate();
            TickCrestOfferings(0.1f);
            if (EnvironmentSceneReady()) TickHostEnvironmentRequests();
        }
        private CrestOfferingTransaction Committed()
        {
            foreach (var transaction in crestOfferings.Values) if (transaction.committed) return transaction;
            return null;
        }
        private static int checks;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) throw new Exception("FAIL: " + name); }

        private static void HoldersAndDuplicates()
        {
            foreach (bool hostHeld in new[] { false, true })
            {
                var team = Setup(hostHeld, true, true);
                team[1].Confirm(); Pump(); team[0].Tick(); Pump();
                Check(team[0].door.nativeOpens == 1 && !team[0].testBindings[0].completed, "host starts before visual completion");
                Check(team[1].game.PrimaryPlayer.removals == 1 && team[2].game.PrimaryPlayer.removals == 1,
                    "requester and nonrequester consume at commit");
                Check(team[0].game.PrimaryPlayer.removals == (hostHeld ? 1 : 0), "host inventory follows native holder rule");
                Check(team[0].commitWrites > 0, "host commit is persisted before native open");
                var committed = team[0].Committed();
                team[0].Activate(); team[0].SendCrestOffering(committed, team[1].participantId, CrestOfferingCommand.Commit);
                Pump();
                Check(team[1].game.PrimaryPlayer.removals == 1 && committed.acknowledged.Contains(team[1].participantId),
                    "duplicate commit acknowledges without another debit");
                team[0].Activate(); team[0].game.Dungeon.Finish(); team[0].TickCrestDoorStates(1f); Pump();
                team[1].Activate(); team[1].TickCrestDoorStates(1f);
                Check(team[1].game.PrimaryPlayer.removals == 1, "door terminal has no inventory side effect");
            }
            var hostTeam = Setup(true, true);
            hostTeam[0].Confirm(); Pump();
            Check(hostTeam[0].door.nativeOpens == 1 && hostTeam[1].game.PrimaryPlayer.removals == 1,
                "host confirmation commits all holders");
        }

        private static void ConcurrencyAndReplacement()
        {
            var team = Setup(false, true, true);
            team[1].Confirm(); team[2].Confirm(); Pump();
            team[0].Tick();
            while (network.Count > 0)
            {
                Sent sent = network.Dequeue();
                var target = worlds[sent.destination.id];
                target.Activate();
                target.HandleCrestOfferingPacket(sent.packet, sent.sender.handle);
                if (sent.packet[6] == (byte)CrestOfferingCommand.Prepare && target == team[2]) break;
            }
            team[2].game.PrimaryPlayer.passiveItems.Clear();
            CathedralCrestItem replacement = team[2].GiveCrest();
            Pump();
            Check(team[0].door.nativeOpens == 1, "concurrent confirmations open once");
            Check(team[2].game.PrimaryPlayer.passiveItems.Contains(replacement) && team[2].game.PrimaryPlayer.removals == 0,
                "concurrent rejection never recaptures replacement");
            team[0].Activate(); team[0].game.Dungeon.Finish(); team[0].TickCrestDoorStates(1f); Pump();
            team[2].Activate(); team[2].TickCrestDoorStates(1f);
            Check(team[2].game.PrimaryPlayer.passiveItems.Contains(replacement), "late terminal leaves replacement intact");
        }

        private static void QueueAndDeadline()
        {
            var team = Setup(false, true);
            team[0].dialog = true;
            Peer connection = team[0].peers[team[1].handle];
            team[0].HostEnvironmentQueueFor(connection).requests.Enqueue(new PendingEnvironmentRequest {
                packet = new byte[40], slot = 1, epoch = 1, floor = 1, connectionGeneration = 1, source = connection.handle });
            team[0].pendingHostEnvironmentCount++;
            connection.environmentInFlight++;
            team[1].Confirm(); Pump(); team[0].Tick(); Pump();
            Check(team[0].door.nativeOpens == 1, "host dialog does not block crest queue");
            Check(team[0].regularApplications == 0 && team[0].pendingHostEnvironmentCount == 1,
                "dialog exception leaves regular requests queued");
            team[0].dialog = false; team[0].Tick();
            Check(team[0].regularApplications == 1, "regular queue resumes normally");

            team = Setup(false, true);
            team[1].Confirm(); Pump(); Time.unscaledTime = 5f;
            team[0].Activate(); team[0].TickHostEnvironmentRequests(); Pump();
            foreach (var transaction in team[0].crestOfferings.Values)
                Check(transaction.members.Count == 0, "expired queued request never begins collection");
            Check(team[0].door.nativeOpens == 0 && team[1].game.PrimaryPlayer.removals == 0,
                "expired queued request never starts open");

            team = Setup(false, true);
            team[1].Confirm(); Pump(); team[0].Tick();
            Sent prepare = network.Dequeue(); team[1].Activate();
            team[1].HandleCrestOfferingPacket(prepare.packet, team[0].handle);
            Time.unscaledTime = 5f; Pump();
            Check(team[0].door.nativeOpens == 0, "collection deadline does not renew");
        }

        private static void FloorAndRecovery()
        {
            var team = Setup(false, true);
            team[1].Confirm(); Pump(); team[0].Tick();
            Sent prepare = network.Dequeue(); team[1].Activate();
            team[1].HandleCrestOfferingPacket(prepare.packet, team[0].handle);
            byte[] preparedSnapshot = team[1].savedCrest;
            Sent offer = network.Dequeue(); team[0].Activate();
            team[0].HandleCrestOfferingPacket(offer.packet, team[1].handle);
            Check(team[0].door.nativeOpens == 1 && network.Count == 1, "commit emitted at native start");
            var committed = team[0].Committed();
            team[1].Activate(); team[1].ClearCrestDoorStates(); team[1].myFloor = 2; team[1].standing = false;
            team[1].saveAvailable = false; Pump();
            Check(team[1].game.PrimaryPlayer.removals == 0 && team[1].Committed() != null,
                "loading retains undurable pending consumption");
            team[1].saveAvailable = true; team[1].standing = true; team[1].Tick(); Pump();
            Check(team[1].game.PrimaryPlayer.removals == 1, "commit survives floor teardown");

            team[1].Activate();
            team[1].game.PrimaryPlayer = new PlayerController();
            team[1].game.AllPlayers = new[] { team[1].game.PrimaryPlayer };
            CathedralCrestItem restored = team[1].GiveCrest();
            CrestRecoverySnapshot snapshot = ReadCrestRecovery(new BinaryReader(new MemoryStream(preparedSnapshot)));
            team[1].RestoreCrestRecovery(snapshot, team[1].game.PrimaryPlayer);
            team[1].Tick(); Pump();
            Check(!team[1].game.PrimaryPlayer.passiveItems.Contains(restored) && team[1].game.PrimaryPlayer.removals == 1,
                "recovery binds old token to restored exact inventory");
            CathedralCrestItem replacement = team[1].GiveCrest();
            team[0].Activate(); team[0].SendCrestOffering(committed, team[1].participantId, CrestOfferingCommand.Commit); Pump();
            Check(team[1].game.PrimaryPlayer.passiveItems.Contains(replacement), "recovered duplicate preserves later crest");
        }

        private static void QualificationAndPersistence()
        {
            var team = Setup(false, true);
            team[1].Confirm(); Pump();
            team[1].game.PrimaryPlayer.passiveItems.Clear(); team[1].GiveCrest();
            team[0].Tick(); Pump();
            Check(team[0].door.nativeOpens == 0, "replacement cannot qualify original confirmation");

            team = Setup(false, true);
            team[1].Confirm(); Pump(); team[0].Tick();
            Sent prepare = network.Dequeue(); team[1].Activate();
            team[1].HandleCrestOfferingPacket(prepare.packet, team[0].handle);
            team[0].saveAvailable = false; Pump();
            Check(team[0].door.nativeOpens == 0 && team[1].game.PrimaryPlayer.removals == 0,
                "failed host journal cannot authorize open");
            team[0].saveAvailable = true; Time.unscaledTime = 1f; team[0].Tick(); Pump();
            Check(team[0].door.nativeOpens == 1, "journal retry within deadline commits once");

            team = Setup(false, true);
            team[1].Confirm(); Pump(); team[0].Tick(); Pump();
            Check(team[0].door.nativeOpens == 1, "qualification needs no asynchronous equipment report");
            byte[] valid = CrestOfferingWire.Build(team[0].Committed().frame);
            valid[6] = 255;
            CrestOfferingFrame invalid;
            Check(!CrestOfferingWire.TryRead(valid, out invalid), "wire rejects unknown command at boundary");
        }

        public static int Main()
        {
            try
            {
                HoldersAndDuplicates(); ConcurrencyAndReplacement(); QueueAndDeadline(); FloorAndRecovery(); QualificationAndPersistence(); NativeLifecycle();
                Console.WriteLine("CREST-OFFERING checks=" + checks + " failures=0 nativeUnityExecution=false");
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error); return 1; }
        }

        private static void NativeLifecycle()
        {
            var team = Setup(true);
            team[0].Confirm();
            Check(team[0].door.nativeOpens == 1 && !team[0].testBindings[0].completed,
                "native first yield is not completion");
            Check(!team[0].door.Open().MoveNext(), "native duplicate cannot restart open");
            team[0].game.Dungeon.Finish();
            Check(team[0].testBindings[0].completed, "native finish records completion");
            team[0].ClearCrestDoorStates();
            Check(team[0].testBindings[0].completed && !team[0].door.Open().MoveNext(),
                "same dungeon reset preserves native one shot");

            team = Setup(true);
            team[0].Confirm();
            team[0].sessionEpoch++;
            team[0].game.Dungeon.Finish();
            Check(team[0].testBindings[0].failed && !team[0].testBindings[0].completed,
                "stale native open cannot publish completion");

            team = Setup(true);
            team[0].Confirm();
            var routine = (IDisposable)team[0].game.Dungeon.routines[0];
            routine.Dispose(); routine.Dispose();
            Check(team[0].testBindings[0].failed && !team[0].door.Open().MoveNext(),
                "cancelled native open cannot retry");

            team = Setup(false, true);
            team[1].Activate();
            byte[] terminal = CrestDoorWire.Build(Magic, ProtocolRevision, new CrestDoorEvent { Id = 123, Sequence = 1 });
            CrestDoorEvent value;
            Check(CrestDoorWire.TryRead(terminal, Magic, ProtocolRevision, out value), "legacy terminal wire retained");
            team[1].HandleCrestDoorState(terminal); team[1].HandleCrestDoorState(terminal);
            team[1].TickCrestDoorStates(1f);
            Check(team[1].door.nativeOpens == 1 && team[1].game.PrimaryPlayer.removals == 0,
                "duplicate visual replay opens once without consuming unrelated crest");
            Check(!CrestDoorWire.Supersedes(value, value), "equal terminal sequence does not supersede");
            terminal[39] = 1;
            Check(!CrestDoorWire.TryRead(terminal, Magic, ProtocolRevision, out value), "terminal malformed field rejected");
        }
    }
}
