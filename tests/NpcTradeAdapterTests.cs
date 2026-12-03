using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using HutongGames.PlayMaker;

// Deliberately small native environment. Production transaction handlers, admission
// seams, claim application, persistence gate and acquisition body are extracted by the
// runner. Physics/FSM rendering, transport envelope, loot selection and storage codec
// wrappers below are fixtures, not evidence that Unity/Steam or real recovery passed.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public struct Quaternion { public static Quaternion identity; }
    public static class Time { public static float unscaledTime; }
    public class Transform { public Vector3 position; }
    public class Component : Object { public Transform transform = new Transform(); }
    public class GameObject
    {
        public PickupObject pickup;
        public T GetComponent<T>() where T : class { return pickup as T; }
        public void SetActive(bool value) { }
    }
    // Not static: the real production NpcRewardOrigin carries a UnityEngine.Object field, so the
    // stub must be instantiable as a field/variable type (UnityEngine.Object is not a static class).
    public class Object
    {
        public static void Destroy(GameObject source) { source.SetActive(false); }
        public static GameObject Instantiate(GameObject source, Vector2 position, Quaternion rotation)
        { return source.pickup.Clone().gameObject; }
    }
}
namespace HutongGames.PlayMaker
{
    public class FsmStateAction
    {
        public Action enter;
        public void OnEnter() { if (enter != null) enter(); }
    }
}
public class PickupObject : Component
{
    private static int sequence;
    private readonly int id = ++sequence;
    public int PickupObjectId;
    public bool IgnoredByRat;
    public GameObject gameObject;
    public PickupObject() { gameObject = new GameObject { pickup = this }; }
    public int GetInstanceID() { return id; }
    public virtual PickupObject Clone() { return new PickupObject { PickupObjectId = PickupObjectId }; }
    public virtual void Pickup(PlayerController player) { }
}
public class Gun : PickupObject
{
    public List<int> DuctTapeMergedGunIDs = new List<int>();
    public override PickupObject Clone()
    { return new Gun { PickupObjectId = PickupObjectId, DuctTapeMergedGunIDs = new List<int>(DuctTapeMergedGunIDs) }; }
    public override void Pickup(PlayerController player) { EtgMultiplayer.EtgMultiplayerPlugin.FixtureGunPickup(this, player); }
    // Real production reward materialisation drops the gun (src/EtgMultiplayerNpcTradeDelivery.cs:235).
    public DebrisObject DropGun(float force) { return new DebrisObject(); }
}
public class PlayerItem : PickupObject { public bool ForceAsExtant; }
public class PassiveItem : PickupObject { }
public class GunInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public static class ArkController { public static bool IsResettingPlayers; }
public sealed class GunberMuncherController : Component
{
    public Gun m_first, m_second;
    public bool IsProcessing, ShouldGiveReward;
}
public class PlayerController
{
    public object healthHaver = new object();
    public GunInventory inventory = new GunInventory();
    public Gun CurrentGun { get { return inventory.AllGuns.Count == 0 ? null : inventory.AllGuns[0]; } }
    public Vector2 CenterPosition;
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public object Dungeon;
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
}
public class DebrisObject { public EphemeralObject.EphemeralPriority Priority; }
public static class EphemeralObject { public enum EphemeralPriority { None, Low, Critical } }
public static class DuctTapeItem
{
    public static void DuctTapeGuns(Gun source, Gun target) { target.DuctTapeMergedGunIDs.Add(source.PickupObjectId); }
}
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int id) { return id > 0 ? new Gun { PickupObjectId = id } : null; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int value;
        public PeerHandle(int value) { this.value = value; }
        public bool Equals(PeerHandle other) { return value == other.value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return value; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        { public int assignedSlot; public Guid participantId; public uint originBinding; public bool recoveryRequired; }
        private sealed class Readiness { public bool GameplayAllowed = true; }
        private sealed class PickupState
        { public int pickupId; public byte kind = 1; public readonly List<int> mergedGunIds = new List<int>(); }
        private sealed class RecoveryPickupRefs { }
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private const int NoRemoteGun = ushort.MaxValue;
        private int ToWireGunId(int id) { int wire = pickupWireMap.ToWirePickupId(id, true); return wire < 0 ? NoRemoteGun : wire; }
        private int FromWireGunId(int id) { return ToWireGunId(id); }
        private sealed class RecoveryEquipment
        { public PickupState state = new PickupState(); public List<int> mergedGuns = new List<int>(); }
        private sealed class RecoveryInventory { public List<int> guns = new List<int>(); }
        private sealed class NpcHostJournal
        {
            public Guid host, branch; public uint epoch; public int floor;
            public RecoveryInventory inventory;
            public List<NpcContribution> records = new List<NpcContribution>();
            public byte[] transactions;
            public object crest;
        }
        private enum NpcDebitEvidence { Prepared, Removed, Uncertain }
        private enum NpcRewardEvidence { None, Returned }
        private sealed class NpcContribution
        {
            public Guid id, participant, operation; public uint epoch; public int inventoryIndex, floor; public NpcDebitEvidence debit;
            public RecoveryEquipment equipment;
            public NpcRewardEvidence rewardEvidence;
            public NpcGunPayment payment;
        }
        private sealed class NpcGunAction
        {
            public FsmStateAction action; public bool current = true;
            public PlayerController player; public object dungeon; public uint epoch; public int floor;
        }
        private static readonly System.Reflection.FieldInfo NpcMuncherFirst = typeof(GunberMuncherController).GetField("m_first");
        private static readonly System.Reflection.FieldInfo NpcMuncherSecond = typeof(GunberMuncherController).GetField("m_second");
        private sealed class NpcTradeAction
        {
            public NpcGunAction action; public Component service; public Gun gun; public GunInventory inventory;
            public Guid operation, payment; public bool rejected, nativeStarted, nativeDebitEntered, awaitingPriorAuthority;
            public float deadline = 100; public bool context = true;
        }
        // NpcRewardOrigin is the real production nested type, inlined by the runner (it carries the
        // epoch/floor/generation identity NpcRewardOriginCurrent keys on) -- never a fixture stub.
        private sealed class NpcRewardDelivery { public NpcRewardOrigin origin; public DebrisObject grounded; }
        // Real checkpoint envelope shapes (src/EtgMultiplayerHostCheckpointState.cs:21-65), so the
        // genuine floor-boundary consumer runs instead of a hand-written stage.
        private sealed class CheckpointPlayer { public byte[] npcTransactions = new byte[0]; }
        private sealed class CheckpointFloor { public int generation; }
        private sealed class HostCheckpoint
        {
            public readonly CheckpointFloor floor = new CheckpointFloor();
            public byte[] npcTransactions = new byte[0];
            public Guid incomeBranch;
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }
        private sealed class LocalDrop
        { public PickupObject pickup; public DebrisObject debris; public uint epoch; public int floor; }
        private readonly Dictionary<PickupObject, LocalDrop> npcTradeDeferredExports = new Dictionary<PickupObject, LocalDrop>();
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<NpcGunAction, NpcTradeAction> npcTradeActions = new Dictionary<NpcGunAction, NpcTradeAction>();
        private readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
        private readonly Dictionary<Guid, NpcTradeReward> npcTradeRewards = new Dictionary<Guid, NpcTradeReward>();
        private readonly Dictionary<PickupObject, NpcTradeReward> npcTradeRewardObjects = new Dictionary<PickupObject, NpcTradeReward>();
        private readonly Dictionary<PickupObject, NpcRewardOrigin> npcRewardOrigins = new Dictionary<PickupObject, NpcRewardOrigin>();
        // Fields the real production reward-origin/delivery code owns (src/EtgMultiplayerNpcRewardDelivery.cs:22,
        // src/EtgMultiplayerNpcRewardOrigin.cs:51). Declared here because the runner extracts methods,
        // not class fields.
        private readonly Dictionary<PickupObject, NpcRewardDelivery> npcRewardDeliveries = new Dictionary<PickupObject, NpcRewardDelivery>();
        private int npcRewardOriginGeneration;
        private NpcTradeAction npcTradeResume;
        private NpcGunAction npcGunActionCall;
        private NpcTradeReward npcTradeClaimInFlight, npcTradeMaterializing;
        private static PickupAcquisition pickupAcquisition;
        private readonly Dictionary<PickupState, PickupAcquisition> pickupAcquisitions = new Dictionary<PickupState, PickupAcquisition>();
        private uint pickupAcquisitionGeneration;
        private bool pickupAcquisitionReady = true, applyingPickupGrant, spawningSharedPickup;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted = true, recoveryRuntimeEnabled = true;
        private bool settlementPending, settlementFinalized, ClientRecoveryBlocked, CheckpointLocalBlocked;
        private object currentFloorDescriptor = new object();
        private Guid participantId, incomeBranchAuthority, branch;
        private uint sessionEpoch = 44, currentEnvelopeBinding = 7;
        private int myFloor = 3, hostFloorCounter = 3, nextPickupNetId = 200;
        // Declared by the production partial in a file this fixture does not extract, and needed
        // by the real TickNpcTransactions entry the older-floor controls drive.
        private float npcTradeMaintenanceAt;
        private int npcTradeTickCursor;
        private readonly Readiness recoveryReadiness = new Readiness();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private PeerHandle manualPeer = new PeerHandle(0);
        private string recoveryDirectory;
        private EtgMultiplayerPlugin other;
        private readonly GameManager world = new GameManager { Dungeon = new object(), PrimaryPlayer = new PlayerController() };
        private bool canUse = true, nativeAdmits = true, inReach = true, failWrite, recordReceipt = true;
        private Action duringGrant, afterWrite;
        private int nativeGrants, nativeDebits, nativeEntries, refusedEntries, writes, cleanups, errors;
        private int npcInteractionErrorCalls, npcInteractionErrorLogs;
        private byte[] clientDisk;
        private List<int> clientDiskGuns;
        private int clientDiskInventory;
        private static int checks;
        private static string fixtureRoot;
        private readonly List<byte[]> sent = new List<byte[]>();

        partial void ResumeAuthorizedNpcAction(FsmStateAction action, ref bool resuming, ref bool allowed);
        partial void AuthorizeNpcActionDebit(NpcGunAction entry, ref bool authorized);
        partial void RequireNpcPaymentAuthority(NpcGunPayment payment, ref bool admitted);
        partial void BindAuthorizedNpcContribution(NpcGunPayment payment, NpcContribution record, ref bool authorized);
        partial void EnterNpcPaymentNativeScope(NpcGunPayment payment);
        partial void CompleteNpcPaymentNativeScope(NpcGunPayment payment, bool uncertain);
        partial void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted);
        partial void ObserveNpcAcquisitionObject(PickupAcquisition attempt, PickupObject result);
        partial void HandleAuthorizedNpcGrounded(PickupObject pickup, DebrisObject debris, ref bool handled);
        partial void AuthorizedNpcRewardGate(PickupObject pickup, ref bool handled, ref bool blocked);
        partial void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled);

        private void Switch() { Instance = this; GameManager.Instance = world; }
        private Guid CurrentBranchId() { return branch; }
        private Guid ParticipantForSlot(int slot) { return IsClient ? other.participantId : participantId; }
        private static void RequireRecovery(bool value, string message) { if (!value) throw new InvalidDataException(message); }
        private bool CanUseLocalNpc(PlayerController player) { return canUse && ReferenceEquals(player, world.PrimaryPlayer); }
        private bool NpcGunActionCurrent(NpcGunAction action) { return action.current; }
        private bool NpcTradeActionCurrent(NpcTradeAction pending, bool requireGun)
        { return pending.context && pending.action.current && (!requireGun || world.PrimaryPlayer.inventory.AllGuns.Contains(pending.gun)); }
        private Component ResolveNpcService(NpcTrade trade)
        {
            NpcTradeAction pending = npcTradeActions.Values.LastOrDefault(a => a.operation == trade.id && !a.nativeStarted);
            return nativeAdmits ? pending == null ? new Component() : pending.service : null;
        }
        private bool ValidateNpcReservationNative(NpcTrade trade, NpcTradePayment ticket, int slot)
        { return nativeAdmits && inReach; } // Native component/pose validation remains a stated fixture boundary.
        private bool NpcRemoteInReach(int slot, Vector2 target, float maximum, out Peer remote)
        { remote = null; return inReach; }
        private void SendRunPacket(byte[] packet, PeerHandle destination) { sent.Add(packet); }
#if NPC_DEFERRED_RECEIVE_FIXTURE
        private void QueueRecoveryReceive(byte[] packet, PeerHandle source)
        {
            switch (packet[4])
            {
                case MsgNpcTradeRequest: ProcessReceivedNpcTradeRequest(packet, source); break;
                case MsgNpcTradeReply: ProcessReceivedNpcTradeReply(packet); break;
                default: throw new InvalidOperationException("Unexpected NPC fixture message.");
            }
        }
#endif
        // The shipped reporter is a bounded budget (src/EtgMultiplayerNpcInteraction.cs:80-84:
        // `if (npcInteractionErrors++ < 8)`). Mirroring it here is what makes a routine
        // duplicate/late receipt distinguishable from a real invariant failure.
        private void ReportNpcInteractionError(Exception error) { errors++; if (npcInteractionErrorCalls++ < 8) npcInteractionErrorLogs++; }
        private void LogBoth(string message) { errors++; }
        private bool RecordNpcPickupDecision(PickupObject pickup, bool allowed) { return allowed; }
        private bool FilterEquipmentPickup(PickupObject pickup, PlayerController player)
        { return !npcTradeRewardObjects.ContainsKey(pickup); }
        private static byte EquipmentKind(PickupObject pickup)
        { return pickup is Gun ? (byte)1 : pickup is PlayerItem ? (byte)3 : (byte)2; }
        private static void ApplyPickupState(PickupObject pickup, PickupState state, bool owned, bool acquired = false)
        { if (pickup is Gun) ReconstructMergedVolley((Gun)pickup, state); }
        private void CountMasteryTokenPickup(PlayerController player, PickupState state) { }
        private static void MarkAcquiredEquipmentEncountered(PickupObject pickup) { }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player)
        { return TryAcquireSharedEquipment(state, pickup, player); }
        private PickupObject CreateRecoveryItem(RecoveryEquipment equipment, PlayerController player)
        {
            Gun gun = new Gun { PickupObjectId = equipment.state.pickupId };
            ApplyPickupState(gun, equipment.state, false); return gun;
        }
        private RecoveryEquipment CaptureRecoveryEquipment(PickupObject pickup)
        {
            RecoveryEquipment equipment = new RecoveryEquipment { state = new PickupState { pickupId = pickup.PickupObjectId },
                mergedGuns = pickup is Gun ? new List<int>(((Gun)pickup).DuctTapeMergedGunIDs) : new List<int>() };
            equipment.state.mergedGunIds.AddRange(equipment.mergedGuns); return equipment;
        }
        private static void WriteRecoveryEquipment(BinaryWriter writer, List<RecoveryEquipment> items, byte kind, RecoveryPickupRefs refs = null)
        {
            if (refs != null) throw new NotSupportedException("External recovery references are outside this fixture.");
            writer.Write((ushort)items.Count);
            foreach (RecoveryEquipment item in items)
            {
                writer.Write(item.state.pickupId); writer.Write((byte)item.state.mergedGunIds.Count);
                foreach (int id in item.state.mergedGunIds) writer.Write(id);
                writer.Write((byte)item.mergedGuns.Count); foreach (int id in item.mergedGuns) writer.Write(id);
            }
        }
        private static void ReadRecoveryEquipment(BinaryReader reader, List<RecoveryEquipment> items, byte kind, int max, RecoveryPickupRefs refs = null)
        {
            if (refs != null) throw new NotSupportedException("External recovery references are outside this fixture.");
            int count = reader.ReadUInt16(); RequireRecovery(count <= max, "fixture equipment count");
            for (int i = 0; i < count; i++)
            {
                RecoveryEquipment item = new RecoveryEquipment { state = new PickupState { pickupId = reader.ReadInt32(), kind = kind } };
                int n = reader.ReadByte(); for (int j = 0; j < n; j++) item.state.mergedGunIds.Add(reader.ReadInt32());
                n = reader.ReadByte(); for (int j = 0; j < n; j++) item.mergedGuns.Add(reader.ReadInt32()); items.Add(item);
            }
        }
        private RecoveryInventory CaptureRecoveryInventory(PlayerController player)
        { AssertNpcTradeInventoryCapture(); return new RecoveryInventory { guns = player.inventory.AllGuns.Select(g => g.PickupObjectId).ToList() }; }
        private static byte[] EncodeRecoveryInventory(RecoveryInventory inventory)
        {
            using (MemoryStream stream = new MemoryStream()) using (BinaryWriter writer = new BinaryWriter(stream))
            { writer.Write(inventory.guns.Count); foreach (int id in inventory.guns) writer.Write(id); return stream.ToArray(); }
        }
        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory) { return npcContributions; }
        private void RestoreNpcContributionRecords(List<NpcContribution> records)
        { npcContributions.Clear(); npcContributions.AddRange(records); }
        private void RestoreCrestTransactions(object crest)
        { if (crest != null) throw new NotSupportedException("Crest recovery is outside this fixture."); }
        private const byte RecoveryKindNpcHost = 4;
        private string NpcHostJournalPath(Guid host, Guid authorityBranch, uint epoch) { return Path.Combine(recoveryDirectory, "host.fixture"); }
        private static bool SameNpcHostPayload(byte[] a, byte[] b) { return NpcTradeCodec.Same(a, b); }
        private static byte[] ReadRecoveryFile(string path, byte kind) { return File.ReadAllBytes(path); }
        private static byte[] EncodeNpcHostJournal(NpcHostJournal journal)
        {
            using (MemoryStream stream = new MemoryStream()) using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(journal.host.ToByteArray()); writer.Write(journal.branch.ToByteArray()); writer.Write(journal.epoch); writer.Write(journal.floor);
                byte[] inventory = EncodeRecoveryInventory(journal.inventory); writer.Write(inventory.Length); writer.Write(inventory);
                writer.Write(journal.records.Count); foreach (NpcContribution record in journal.records)
                { writer.Write(record.id.ToByteArray()); writer.Write((int)record.debit); writer.Write(record.inventoryIndex); }
                writer.Write(journal.transactions.Length); writer.Write(journal.transactions); return stream.ToArray();
            }
        }
        private static NpcHostJournal DecodeNpcHostJournal(byte[] bytes)
        {
            using (MemoryStream stream = new MemoryStream(bytes)) using (BinaryReader reader = new BinaryReader(stream))
            {
                NpcHostJournal result = new NpcHostJournal { host = new Guid(reader.ReadBytes(16)), branch = new Guid(reader.ReadBytes(16)),
                    epoch = reader.ReadUInt32(), floor = reader.ReadInt32() };
                int inventoryLength = reader.ReadInt32();
                using (BinaryReader inv = new BinaryReader(new MemoryStream(reader.ReadBytes(inventoryLength))))
                { result.inventory = new RecoveryInventory(); int n = inv.ReadInt32(); for (int i = 0; i < n; i++) result.inventory.guns.Add(inv.ReadInt32()); }
                int records = reader.ReadInt32(); for (int i = 0; i < records; i++) result.records.Add(new NpcContribution {
                    id = new Guid(reader.ReadBytes(16)), debit = (NpcDebitEvidence)reader.ReadInt32(), inventoryIndex = reader.ReadInt32() });
                result.transactions = reader.ReadBytes(reader.ReadInt32()); RequireRecovery(stream.Position == stream.Length, "fixture journal suffix");
                return result;
            }
        }
        private bool PersistNpcContributionState()
        {
            AssertNpcTradeInventoryCapture(); if (failWrite) return false;
            NpcHostJournal journal = new NpcHostJournal { host = participantId, branch = branch, epoch = sessionEpoch,
                floor = hostFloorCounter, inventory = CaptureRecoveryInventory(world.PrimaryPlayer), records = npcContributions,
                transactions = NpcTradeCodec.Encode(npcTradeHostCandidate ?? npcTrades) };
            string path = NpcHostJournalPath(participantId, branch, sessionEpoch), temporary = path + ".tmp";
            File.WriteAllBytes(temporary, EncodeNpcHostJournal(journal));
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            writes++; if (afterWrite != null) afterWrite(); return true;
        }
        private bool PersistClientRecovery()
        {
            AssertNpcTradeInventoryCapture(); if (failWrite) return false;
            byte[] bytes = CaptureLocalNpcTrades(); int inventory = world.PrimaryPlayer.inventory.AllGuns.Count;
            clientDisk = bytes; clientDiskInventory = inventory;
            clientDiskGuns = world.PrimaryPlayer.inventory.AllGuns.Select(g => g.PickupObjectId).ToList(); writes++;
            if (afterWrite != null) afterWrite(); return true;
        }
        private void CleanupNpcTradeReward(NpcTradeReward runtime)
        {
            cleanups++;
            foreach (PickupObject pickup in npcTradeRewardObjects.Where(p => ReferenceEquals(p.Value, runtime)).Select(p => p.Key).ToList())
                npcTradeRewardObjects.Remove(pickup);
        }
        public static void FixtureGunPickup(Gun source, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!EquipmentPickupPrefix(source, player)) return;
            Gun acquired = (Gun)source.Clone(); plugin.nativeGrants++;
            if (plugin.recordReceipt) PickupGunInserted(player.inventory.AllGuns, acquired, player.inventory, source);
            else player.inventory.AllGuns.Add(acquired);
            if (plugin.duringGrant != null) plugin.duringGrant();
        }
        private static void Check(bool value, string reason)
        { if (!value) throw new Exception("ASSERT: " + reason); checks++; }
        private static void Refuses(Action action, string reason)
        { bool refused = false; try { action(); } catch (InvalidDataException) { refused = true; } Check(refused, reason); }
        private static EtgMultiplayerPlugin[] Pair()
        {
            Time.unscaledTime = 1; pickupAcquisition = null;
            Guid branch = Guid.NewGuid();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, participantId = Guid.NewGuid(), branch = branch };
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, participantId = Guid.NewGuid(), branch = Guid.NewGuid(), incomeBranchAuthority = branch };
            host.other = client; client.other = host;
            foreach (EtgMultiplayerPlugin plugin in new EtgMultiplayerPlugin[] { host, client })
            {
                plugin.recoveryDirectory = Path.Combine(fixtureRoot, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(plugin.recoveryDirectory);
                plugin.world.PrimaryPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = 10 });
                plugin.world.PrimaryPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = 20 });
            }
            host.peers.Add(new PeerHandle(1), new Peer { assignedSlot = 1, participantId = client.participantId, originBinding = 7 });
            client.Switch(); return new EtgMultiplayerPlugin[] { host, client };
        }
        private NpcTrade NewTrade(byte kind)
        {
            NpcTrade value = new NpcTrade { id = Guid.NewGuid(), host = other.participantId, branch = incomeBranchAuthority,
                participant = participantId, service = Guid.NewGuid(), epoch = sessionEpoch, floor = myFloor, kind = kind, reusable = kind == 3, x = 4, y = 5 };
            AddTicket(value); npcTrades.Add(value); npcTradeGeneration++; return value;
        }
        private void AddTicket(NpcTrade value)
        {
            value.payments.Add(new NpcTradePayment { id = Guid.NewGuid(), inventoryIndex = 0,
                equipment = EncodeNpcTradeEquipment(CaptureRecoveryEquipment(world.PrimaryPlayer.CurrentGun)),
                stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting });
        }
        private NpcTradeAction PrepareAction(NpcTrade trade, Guid payment)
        {
            NpcGunAction entry = new NpcGunAction { action = new FsmStateAction(), player = world.PrimaryPlayer,
                dungeon = world.Dungeon, epoch = sessionEpoch, floor = myFloor };
            NpcTradeAction previous = npcTradeActions.Values.FirstOrDefault(value => value.operation == trade.id);
            Component service = previous != null ? previous.service : trade.kind == 1 ? new GunberMuncherController() : new Component();
            NpcTradeAction pending = new NpcTradeAction { action = entry, service = service, gun = world.PrimaryPlayer.CurrentGun,
                inventory = world.PrimaryPlayer.inventory, operation = trade.id, payment = payment };
            npcTradeActions.Add(entry, pending);
            entry.action.enter = delegate
            {
                nativeEntries++;
                bool resumed = false, allowed = false; ResumeAuthorizedNpcAction(entry.action, ref resumed, ref allowed);
                bool authorized = false; if (resumed && allowed) AuthorizeNpcActionDebit(entry, ref authorized);
                if (!authorized) { refusedEntries++; return; }
                npcGunActionCall = entry;
                try
                {
                    NpcGunPayment debit = new NpcGunPayment { plugin = this, owner = pending.service, gun = pending.gun,
                        player = world.PrimaryPlayer, inventory = pending.inventory, dungeon = world.Dungeon, epoch = sessionEpoch, floor = myFloor };
                    bool admitted = true; RequireNpcPaymentAuthority(debit, ref admitted); if (!admitted) return;
                    NpcContribution record = new NpcContribution { inventoryIndex = 0, equipment = CaptureRecoveryEquipment(pending.gun),
                        participant = participantId, epoch = sessionEpoch, floor = myFloor, payment = debit };
                    BindAuthorizedNpcContribution(debit, record, ref admitted); if (!admitted) return;
                    npcContributions.Add(record); if (!PersistLocalNpcTrades()) return;
                    EnterNpcPaymentNativeScope(debit);
                    world.PrimaryPlayer.inventory.AllGuns.Remove(pending.gun); nativeDebits++; debit.removed = true;
                    CompleteNpcPaymentNativeScope(debit, false); record.debit = NpcDebitEvidence.Removed;
                    PersistLocalNpcTrades();
                }
                finally { npcGunActionCall = null; }
            };
            return pending;
        }
        private static void Pump(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client)
        {
            for (int round = 0; round < 24; round++)
            {
                bool moved = false;
                foreach (EtgMultiplayerPlugin source in new EtgMultiplayerPlugin[] { client, host })
                {
                    source.Switch(); source.TickNpcTradeNetwork();
                    List<byte[]> packets = new List<byte[]>(source.sent); source.sent.Clear();
                    foreach (byte[] packet in packets)
                    {
                        moved = true; source.other.Switch();
                        if (source.IsClient) host.HandleNpcTradeRequest(packet, new PeerHandle(1)); else client.HandleNpcTradeReply(packet);
                    }
                }
                if (!moved) break;
            }
            client.Switch();
        }
        private static NpcTrade Pay(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, NpcTrade trade)
        {
            client.Switch(); Guid id = trade.payments[trade.payments.Count - 1].id;
            NpcTradeAction action = client.PrepareAction(trade, id);
            client.TickNpcTradeActions(); Check(client.nativeEntries == client.nativeDebits, "waiting authorization never enters native OnEnter");
            Check(client.PersistLocalNpcTrades(), "waiting request has durable local identity");
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Reserve, id); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.Payment(id).authorized && trade.Payment(id).local == NpcTradeLocalPayment.Prepared, "host reserve admits client action");
            client.TickNpcTradeActions(); client.TickNpcTradeActions();
            Check(action.nativeDebitEntered && trade.Payment(id).local == NpcTradeLocalPayment.Paid, "native debit exactly once after durable preparation");
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Payment, id); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.Payment(id).stage == NpcTradePaymentStage.Paid, "host persists paid receipt"); return trade;
        }
        private static NpcTrade Offer(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, NpcTrade trade, bool merged)
        {
            RecoveryEquipment equipment = new RecoveryEquipment { state = new PickupState { pickupId = 30 } };
            if (merged) { equipment.mergedGuns.Add(40); equipment.state.mergedGunIds.Add(40); }
            trade.proposedResult = EncodeNpcTradeEquipment(equipment); trade.rewardX = 4; trade.rewardY = 5;
            client.npcTradeGeneration++; Check(client.PersistLocalNpcTrades(), "native result proposal is durable before send");
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Result, Guid.Empty); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.result != null && trade.pickupId == 200, "client obtains unique host result identity"); return trade;
        }
        private static NpcTrade CommitClaim(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, NpcTrade trade)
        {
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Claim, Guid.Empty); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.claim == NpcTradeClaim.Committed, "host commit arrives before native acquisition"); return trade;
        }
        private static void NormalAndDuplicateFlow()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = Pay(host, client, client.NewTrade(1));
            client.AddTicket(trade); client.npcTradeGeneration++; trade = Pay(host, client, trade);
            Check(client.nativeDebits == 2 && client.world.PrimaryPlayer.inventory.AllGuns.Count == 0, "normal client pays two exact guns once");
            trade = Offer(host, client, trade, false); NpcTrade result = NpcTradeCodec.Copy(trade);
            host.Switch(); NpcTrade repeat = host.ProcessNpcTradeCommand(result, NpcTradeCommand.Result, Guid.Empty, client.participantId, 1);
            Check(repeat != null && repeat.pickupId == 200 && host.nextPickupNetId == 201, "duplicate result has one stable identity");
            client.Switch(); trade = CommitClaim(host, client, trade);
            NpcTradeReward runtime = client.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
            client.npcTradeRewards.Add(trade.id, runtime);
            Check(client.FinishNpcTradeClaim(trade, runtime), "client receives committed result through actual acquisition body");
            Check(client.nativeGrants == 1 && client.clientDiskInventory == 1
                && NpcTradeCodec.Decode(client.clientDisk)[0].localClaim == NpcTradeLocalClaim.Applied,
                "inventory and applied marker share one durable recipient snapshot");
            Check(client.FinishNpcTradeClaim(trade, runtime) && client.nativeGrants == 1, "duplicate apply does not rerun native acquisition");
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Ack, Guid.Empty); Pump(host, client);
            Check(NpcTradeCodec.Find(client.npcTrades, trade.id).claim == NpcTradeClaim.Acknowledged, "ACK is durable at both peers");
            host.Switch(); host.npcTrades.Clear(); host.npcTradeLoadedBranch = Guid.Empty;
            Check(host.EnsureNpcHostTransactions() && host.npcTrades.Count == 1 && host.npcTrades[0].claim == NpcTradeClaim.Acknowledged,
                "actual within-branch reader consumes ACK before later decisions");
            Check(host.nextPickupNetId == 201, "reader restores pickup ID high watermark");
            host.world.PrimaryPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = 55 }); host.npcTradeLoadedBranch = Guid.Empty;
            Check(host.EnsureNpcHostTransactions() && host.npcTradeHostInventoryMismatch, "mixed-vintage inventory holds mutations without overlay");
            Check(host.ProcessNpcTradeCommand(result, NpcTradeCommand.Query, Guid.Empty, client.participantId, 1) != null,
                "durable query remains available despite inventory mismatch");
        }
        private static void ReusableServiceWithoutReceipt()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade first = Pay(host, client, client.NewTrade(3));
            NpcTrade next = client.NewTrade(3); next.service = first.service;
            Guid payment = next.payments[0].id;
            host.Switch();
            Check(host.ProcessNpcTradeCommand(next, NpcTradeCommand.Reserve, payment, client.participantId, 1) == null,
                "same payer cannot reserve again while its operation awaits a result");
            NpcTrade parallel = NpcTradeCodec.Copy(next);
            parallel.id = Guid.NewGuid(); parallel.participant = host.participantId;
            Guid parallelPayment = parallel.payments[0].id = Guid.NewGuid();
            NpcTrade independent = host.ProcessNpcTradeCommand(parallel, NpcTradeCommand.Reserve, parallelPayment, host.participantId, 0);
            Check(independent != null && independent.Payment(parallelPayment).authorized,
                "another payer can reserve a reusable service independently");
            client.Switch();
            first.proposedResult = EncodeNpcTradeEquipment(new RecoveryEquipment { state = new PickupState { pickupId = 30 } });
            first.rewardX = 4; first.rewardY = 5;
            host.Switch(); host.failWrite = true;
            Check(host.ProcessNpcTradeCommand(first, NpcTradeCommand.Result, Guid.Empty, client.participantId, 1) == null,
                "failed result persistence publishes no release");
            host.failWrite = false;
            Check(host.ProcessNpcTradeCommand(next, NpcTradeCommand.Reserve, payment, client.participantId, 1) == null,
                "uncommitted result retains this payer's service lock");
            NpcTrade committed = host.ProcessNpcTradeCommand(first, NpcTradeCommand.Result, Guid.Empty, client.participantId, 1);
            Check(committed != null && committed.claim == NpcTradeClaim.None, "result commits independently of a claim");
            host.npcTrades.Clear(); host.npcTradeLoadedBranch = Guid.Empty;
            Check(host.EnsureNpcHostTransactions(), "host reloads result without recipient activity");
            NpcTrade accepted = host.ProcessNpcTradeCommand(next, NpcTradeCommand.Reserve, payment, client.participantId, 1);
            Check(accepted != null && accepted.Payment(payment).authorized,
                "same payer can reserve again once its outcome is durable without claiming the prior reward");
            Check(host.ProcessNpcTradeCommand(committed, NpcTradeCommand.Claim, Guid.Empty, host.participantId, 0) == null,
                "service reuse does not transfer ownership of the previous reward");
            NpcTrade claimed = host.ProcessNpcTradeCommand(committed, NpcTradeCommand.Claim, Guid.Empty, client.participantId, 1);
            Check(claimed != null && claimed.claim == NpcTradeClaim.Committed,
                "original recipient can claim after another participant reserves");
            Check(host.ProcessNpcTradeCommand(claimed, NpcTradeCommand.Ack, Guid.Empty, client.participantId, 1) == null,
                "reuse does not waive the recipient applied-marker requirement");
            // This handler test models the returning recipient's applied receipt packet.
            claimed.localClaim = NpcTradeLocalClaim.Applied;
            NpcTrade acknowledged = host.ProcessNpcTradeCommand(claimed, NpcTradeCommand.Ack, Guid.Empty, client.participantId, 1);
            Check(acknowledged != null && acknowledged.claim == NpcTradeClaim.Acknowledged
                && NpcTradeCodec.HoldsService(NpcTradeCodec.Find(host.npcTrades, next.id))
                && NpcTradeCodec.HoldsService(NpcTradeCodec.Find(host.npcTrades, parallel.id)),
                "late ACK cannot release either independent active operation");
            Check(host.nextPickupNetId == 201 && host.nativeDebits == 0 && host.nativeGrants == 0,
                "reservation and late receipt do not duplicate results or enter native execution");
        }

        private static void RefusalsAndLostReplies()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = client.NewTrade(3); NpcTradeAction action = client.PrepareAction(trade, trade.payments[0].id);
            host.failWrite = true;
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Reserve, action.payment); Pump(host, client);
            client.TickNpcTradeActions();
            Check(client.nativeDebits == 0 && client.refusedEntries == 1 && host.npcTrades.Count == 0,
                "host write failure leads to native no-payment branch, no RAM authorization");
            pair = Pair(); host = pair[0]; client = pair[1]; trade = client.NewTrade(3);
            action = client.PrepareAction(trade, trade.payments[0].id); client.PersistLocalNpcTrades();
            host.Switch(); NpcTrade approved = host.ProcessNpcTradeCommand(NpcTradeCodec.Copy(trade), NpcTradeCommand.Reserve,
                action.payment, client.participantId, 1); Check(approved != null, "reserve reaches host before lost reply");
            client.Switch(); client.QueueNpcTradeRequest(trade, NpcTradeCommand.Query, action.payment); Pump(host, client);
            client.TickNpcTradeActions(); Check(client.nativeDebits == 1, "query recovers lost authorization without a second native debit");
            pair = Pair(); host = pair[0]; client = pair[1]; trade = client.NewTrade(3);
            action = client.PrepareAction(trade, trade.payments[0].id); client.CancelNpcTradeAction(action);
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Payment, action.payment); Pump(host, client);
            Check(client.npcTrades[0].payments[0].stage == NpcTradePaymentStage.Cancelled,
                "cancel before reserve creates durable no-native tombstone");
            pair = Pair(); host = pair[0]; client = pair[1]; trade = client.NewTrade(3);
            action = client.PrepareAction(trade, trade.payments[0].id); action.context = false;
            client.TickNpcTradeActions(); Check(client.nativeEntries == 0 && client.nativeDebits == 0, "stale FSM/UI context never resumes");
            host.Switch(); NpcTrade wrong = NpcTradeCodec.Copy(trade); wrong.participant = Guid.NewGuid();
            wrong.payments[0].local = NpcTradeLocalPayment.Waiting;
            Check(host.ProcessNpcTradeCommand(wrong, NpcTradeCommand.Reserve, action.payment, client.participantId, 1) == null,
                "authenticated participant cannot be replaced by payload field");
            host.nativeAdmits = false; bool deferred = false;
            NpcTrade missing = NpcTradeCodec.Copy(trade); missing.payments[0].local = NpcTradeLocalPayment.Waiting;
            try { host.ProcessNpcTradeCommand(missing, NpcTradeCommand.Reserve, action.payment, client.participantId, 1); }
            catch (NpcTradeNativeNotReadyException) { deferred = true; }
            Check(deferred && host.npcTrades.Count == 0, "missing native service defers without authorizing");
            client.Switch(); client.incomeBranchAuthority = Guid.Empty;
            Check(!client.NpcTradeStorageReady(), "locally generated branch is not a host authorization fallback");
        }
        private static void ArkResetPickupGate()
        {
            EtgMultiplayerPlugin client = Pair()[1];
            Gun reward = new Gun { PickupObjectId = 99 };
            client.npcTradeRewardObjects.Add(reward, new NpcTradeReward { pickup = reward });
            client.applyingPickupGrant = true;
            Check(!EquipmentPickupPrefix(reward, client.world.PrimaryPlayer),
                "actual pickup prefix refuses unrelated nested private reward outside Ark reset");
            try
            {
                ArkController.IsResettingPlayers = true;
                Check(EquipmentPickupPrefix(reward, client.world.PrimaryPlayer),
                    "actual pickup prefix permits Ark reset before nested private reward arbitration");
            }
            finally { ArkController.IsResettingPlayers = false; }
            Check(!EquipmentPickupPrefix(reward, client.world.PrimaryPlayer),
                "actual pickup prefix restores nested private reward refusal after Ark reset");
        }

        private static void ApplyFailureRecoveryAndNestedGrant()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = CommitClaim(host, client, Offer(host, client, Pay(host, client, client.NewTrade(3)), true));
            NpcTradeReward runtime = client.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
            client.npcTradeRewards.Add(trade.id, runtime);
            bool callbackSnapshotRefused = false;
            client.duringGrant = delegate
            {
                try { client.CaptureRecoveryInventory(client.world.PrimaryPlayer); }
                catch (InvalidDataException) { callbackSnapshotRefused = true; }
                client.failWrite = true;
            };
            Check(!client.FinishNpcTradeClaim(trade, runtime) && callbackSnapshotRefused && client.nativeGrants == 1,
                "insertion callback cannot persist new inventory with old prepared receipt");
            Check(trade.localClaim == NpcTradeLocalClaim.Applied && client.clientDiskInventory == 1
                && NpcTradeCodec.Decode(client.clientDisk)[0].localClaim == NpcTradeLocalClaim.Prepared,
                "failed final write leaves old inventory and prepared marker together on disk");
            client.failWrite = false; client.duringGrant = null;
            Check(client.FinishNpcTradeClaim(trade, runtime) && client.nativeGrants == 1 && client.clientDiskInventory == 2,
                "retry final persistence without another native call");
            Check(client.world.PrimaryPlayer.inventory.AllGuns.Last().DuctTapeMergedGunIDs.SequenceEqual(new int[] { 40 }),
                "recovered committed merged result reconstructs merged equipment before native pickup");
            client.RestoreLocalNpcTrades(client.clientDisk);
            Check(client.npcTrades[0].localClaim == NpcTradeLocalClaim.Applied, "restored applied marker survives missing runtime instance");
            pair = Pair(); host = pair[0]; client = pair[1];
            trade = CommitClaim(host, client, Offer(host, client, Pay(host, client, client.NewTrade(3)), false));
            runtime = client.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result)); client.recordReceipt = false;
            Check(!client.FinishNpcTradeClaim(trade, runtime) && client.nativeGrants == 1, "unknown post-insertion native outcome is held");
            Check(!client.FinishNpcTradeClaim(trade, runtime) && client.nativeGrants == 1, "unknown outcome never duplicates native acquisition");
            Refuses(delegate { client.CaptureLocalNpcTrades(); }, "unknown native outcome blocks mixed-image snapshot");
            pair = Pair(); host = pair[0]; client = pair[1];
            trade = CommitClaim(host, client, Offer(host, client, Pay(host, client, client.NewTrade(3)), false));
            runtime = client.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
            Gun otherReward = new Gun { PickupObjectId = 99 };
            client.npcTradeRewardObjects[otherReward] = client.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
            bool nestedRefused = false;
            client.duringGrant = delegate { nestedRefused = !EquipmentPickupPrefix(otherReward, client.world.PrimaryPlayer); };
            Check(client.FinishNpcTradeClaim(trade, runtime) && nestedRefused, "unrelated nested shared grant cannot steal a private NPC result");
        }
        private static void DelayedPredecessorAndPose()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = client.NewTrade(1); Guid first = trade.payments[0].id;
            client.PrepareAction(trade, first); client.PersistLocalNpcTrades();
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Reserve, first); Pump(host, client);
            client.TickNpcTradeActions(); trade = client.npcTrades[0];
            Check(client.nativeDebits == 1 && trade.payments[0].stage == NpcTradePaymentStage.Reserved,
                "first native debit can precede host payment receipt");
            NpcTradeAction second = client.PrepareAction(trade, Guid.Empty); second.awaitingPriorAuthority = true;
            client.TickNpcTradeActions();
            Check(second.payment == Guid.Empty && trade.payments.Count == 1 && client.nativeEntries == 1,
                "second action waits without a phantom nonce or premature native refusal");
            Time.unscaledTime += 2;
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Payment, first); Pump(host, client);
            client.TickNpcTradeActions();
            Check(second.payment != Guid.Empty && client.npcTrades[0].payments.Count == 2 && !second.nativeStarted,
                "prior payment receipt resumes submission of the same second action");
            host.nativeAdmits = false; Pump(host, client); client.TickNpcTradeActions();
            Check(!second.rejected && client.nativeDebits == 1 && client.npcTrades[0].Payment(second.payment).local == NpcTradeLocalPayment.Waiting,
                "stale realtime pose cannot turn a bulk request into a permanent cancellation");
            host.nativeAdmits = true; Time.unscaledTime += 1.1f;
            client.RetryNpcTradePayments(client.npcTrades[0]); Pump(host, client); client.TickNpcTradeActions();
            Check(client.nativeDebits == 2 && client.nativeEntries == 2 && client.refusedEntries == 0,
                "same nonce resumes exactly one second debit when the pose catches up");
            client.RetryNpcTradePayments(client.npcTrades[0]); Pump(host, client);
            trade = Offer(host, client, client.npcTrades[0], false);
            Check(trade.result != null, "delayed predecessor/pose still reaches native two-gun result");
            pair = Pair(); host = pair[0]; client = pair[1]; trade = client.NewTrade(2);
            trade.payments[0].authorized = true; trade.payments[0].local = NpcTradeLocalPayment.Paid;
            client.AddTicket(trade); trade.payments[1].authorized = true; trade.payments[1].local = NpcTradeLocalPayment.Paid;
            client.RetryNpcTradePayments(trade);
            Check(client.npcTradeOutgoing.Count == 2, "one unsettled receipt cannot starve another paid receipt");
        }

        private static void CrashPreimageAndEarlyDrop()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], crashed = pair[1];
            NpcTrade trade = CommitClaim(host, crashed, Offer(host, crashed, Pay(host, crashed, crashed.NewTrade(3)), false));
            NpcTradeReward runtime = crashed.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
            crashed.duringGrant = delegate { crashed.failWrite = true; };
            Check(!crashed.FinishNpcTradeClaim(trade, runtime) && crashed.nativeGrants == 1,
                "crash checkpoint is before application marker but after native insertion");
            EtgMultiplayerPlugin restored = new EtgMultiplayerPlugin { IsClient = true, participantId = crashed.participantId,
                branch = crashed.branch, incomeBranchAuthority = crashed.incomeBranchAuthority, other = host,
                recoveryDirectory = Path.Combine(fixtureRoot, Guid.NewGuid().ToString("N")) };
            Directory.CreateDirectory(restored.recoveryDirectory); host.other = restored; restored.Switch();
            foreach (int id in crashed.clientDiskGuns) restored.world.PrimaryPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = id });
            restored.RestoreLocalNpcTrades(crashed.clientDisk);
            trade = restored.npcTrades[0];
            Check(restored.npcTradeRecoveredClaims.Contains(trade.id) && trade.localClaim == NpcTradeLocalClaim.Prepared
                && !restored.world.PrimaryPlayer.inventory.AllGuns.Any(g => g.PickupObjectId == 30),
                "fresh process restores prepared marker AND its matching pre-grant inventory, not dead-process RAM");
            runtime = restored.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
            Check(restored.FinishNpcTradeClaim(trade, runtime)
                && restored.world.PrimaryPlayer.inventory.AllGuns.Count(g => g.PickupObjectId == 30) == 1,
                "coherent preimage replay leaves one reward, not two");
            pair = Pair(); host = pair[0]; EtgMultiplayerPlugin client = pair[1];
            trade = CommitClaim(host, client, Offer(host, client, Pay(host, client, client.NewTrade(3)), false));
            runtime = client.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
            bool heldBeforeFinalizer = false;
            client.duringGrant = delegate
            {
                Gun gun = client.world.PrimaryPlayer.inventory.AllGuns.Last(); bool handled = false;
                client.HandleAuthorizedNpcGrounded(gun, new DebrisObject(), ref handled);
                heldBeforeFinalizer = handled && client.npcTradeRewardObjects.ContainsKey(gun);
                client.world.PrimaryPlayer.inventory.AllGuns.Remove(gun);
            };
            Check(!client.FinishNpcTradeClaim(trade, runtime) && heldBeforeFinalizer,
                "exact native insertion is tagged before a callback can export the reward through F/drop");
            client.duringGrant = null;
            Check(!client.FinishNpcTradeClaim(trade, runtime) && client.nativeGrants == 1,
                "retry after a callback drops a receipted gun never re-enters native acquisition");
            Refuses(delegate { client.CaptureRecoveryInventory(client.world.PrimaryPlayer); },
                "unknown dropped-in-callback outcome remains quarantined rather than escaping its prepared image");
            pair = Pair(); client = pair[1]; trade = client.NewTrade(2);
            for (int i = 1; i < NpcTradeCodec.MaxPayments; i++) client.AddTicket(trade);
            foreach (NpcTradePayment payment in trade.payments)
            { payment.local = NpcTradeLocalPayment.Cancelled; payment.stage = NpcTradePaymentStage.Cancelled; }
            NpcTrade extra = NpcTradeCodec.Copy(trade); extra.id = Guid.NewGuid(); extra.service = Guid.NewGuid(); extra.kind = 3; extra.payments.Clear();
            NpcTradeAction pending = client.PrepareAction(extra, Guid.Empty);
            Refuses(delegate { client.SubmitNpcTradeAction(pending, extra); }, "global local capacity rejects before RAM publication");
            Check(client.npcTrades.Count == 1 && NpcTradeCodec.Decode(client.CaptureLocalNpcTrades())[0].payments.Count == NpcTradeCodec.MaxPayments,
                "local capacity refusal leaves the old complete journal valid");
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
        // QueueNpcTradeRequest records `operation:command:payment` in npcTradeNextSend only after a
        // message was really queued (Network:46-55), so the throttle table is the faithful
        // observable of "this command was sent on this call" once it has been cleared.
        private static int CountRequested(EtgMultiplayerPlugin peer, Guid operation, NpcTradeCommand command)
        {
            int found = 0;
            string prefix = operation.ToString("N") + ":" + (byte)command + ":";
            foreach (string key in peer.npcTradeNextSend.Keys) if (key.StartsWith(prefix, StringComparison.Ordinal)) found++;
            return found;
        }
        private static void ResetOutgoing(EtgMultiplayerPlugin peer)
        {
            peer.Switch(); peer.npcTradeOutgoing.Clear(); peer.npcTradeNextSend.Clear(); peer.sent.Clear();
        }
        private static byte[] AuthorityBytes(EtgMultiplayerPlugin host)
        {
            host.Switch(); return NpcTradeCodec.Encode(host.npcTrades);
        }

        // Gitea #10 / DSH task F. The ONLY producer of an authority-side `Uncertain` stage is the
        // floor-boundary reconciliation of a STRICTLY older floor
        // (src/EtgMultiplayerNpcTradeStorage.cs:298-312, gated by `trade.floor <
        // checkpoint.floor.generation` and re-homed to the new epoch/branch). The same-branch
        // consumer (Storage:222-228) only rewrites the payer's own `local`, never the authority
        // stage. The payer's durable `Paid` receipt is then the only evidence that the gun left
        // the inventory, so it must RECONCILE the unknown outcome. Treating it as a terminal
        // conflict throws the evidence away, logs a false failure against the bounded NPC
        // diagnostic budget (src/EtgMultiplayerNpcInteraction.cs:80-84) and leaves the
        // older-floor debit permanently unknown. This control drives real persistence
        // (CaptureHostNpcTrades) and the real consumer (RestoreHostNpcTrades); no stage is
        // hand-written anywhere.
        private static void Issue10OlderFloorReconciliation()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = client.NewTrade(3); Guid id = trade.payments[0].id;
            NpcTradeAction action = client.PrepareAction(trade, id);
            Check(client.PersistLocalNpcTrades(), "waiting request has durable local identity");
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Reserve, id); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.Payment(id).authorized && trade.Payment(id).local == NpcTradeLocalPayment.Prepared,
                "host reserve admits the payer's exact action");
            client.TickNpcTradeActions(); client.TickNpcTradeActions();
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(action.nativeDebitEntered && client.nativeDebits == 1
                && trade.Payment(id).local == NpcTradeLocalPayment.Paid
                && trade.Payment(id).stage == NpcTradePaymentStage.Reserved,
                "the payer's native debit happens exactly once, before any receipt is authoritative");
            // Real persistence of the outgoing floor, then the real floor-boundary consumer.
            host.Switch();
            byte[] carried = host.CaptureHostNpcTrades();
            int older = host.hostFloorCounter;
            HostCheckpoint checkpoint = new HostCheckpoint { npcTransactions = carried };
            checkpoint.players[1] = new CheckpointPlayer();
            checkpoint.floor.generation = older + 1;
            host.hostFloorCounter = checkpoint.floor.generation;
            host.npcTradeLoadedBranch = Guid.Empty; host.npcTradeLoadedEpoch = 0;
            host.RestoreHostNpcTrades(checkpoint);
            NpcTrade recovered = NpcTradeCodec.Find(host.npcTrades, trade.id);
            Check(recovered != null && recovered.floor == older && host.hostFloorCounter == older + 1
                && recovered.Payment(id).stage == NpcTradePaymentStage.Uncertain
                && recovered.epoch == host.sessionEpoch && recovered.branch == host.branch,
                "the real floor-boundary consumer re-homes the older-floor authorized debit as unknown");
            Check(NpcTradeCodec.HoldsService(recovered) && !NpcTradeCodec.CanAppendPayment(recovered)
                && !NpcTradeCodec.CanAwaitPaymentAuthority(recovered),
                "an unreconciled older-floor debit keeps holding its own transaction");
            // Accurate bound: the older-floor reward is NOT re-committed on the new floor, because
            // the Result command keys on the payer's current floor (Network:227).
            NpcTrade staleOffer = NpcTradeCodec.Copy(recovered);
            staleOffer.proposedResult = EncodeNpcTradeEquipment(new RecoveryEquipment { state = new PickupState { pickupId = 30 } });
            staleOffer.rewardX = staleOffer.x; staleOffer.rewardY = staleOffer.y;
            client.Switch();
            Check(host.ProcessNpcTradeCommand(staleOffer, NpcTradeCommand.Result, Guid.Empty, client.participantId, 1) == null,
                "an older-floor reward cannot be re-committed on the new floor");
            host.Switch();
            byte[] unknown = AuthorityBytes(host);
            int calls = host.npcInteractionErrorCalls, logs = host.npcInteractionErrorLogs;
            client.Switch();
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Payment, id); Pump(host, client);
            host.Switch();
            recovered = NpcTradeCodec.Find(host.npcTrades, trade.id);
            Check(recovered.Payment(id).stage == NpcTradePaymentStage.Paid,
                "the payer's durable receipt reconciles the older-floor unknown debit");
            Check(host.npcInteractionErrorCalls == calls && host.npcInteractionErrorLogs == logs,
                "an expected receipt never consumes the bounded NPC diagnostic budget");
            Check(!SameBytes(unknown, AuthorityBytes(host)) && NpcTradeCodec.Decode(AuthorityBytes(host))[0].Payment(id).stage
                == NpcTradePaymentStage.Paid, "reconciliation is a durable journal advance, not a cosmetic reply");
            // Duplicate/late controls on a same-floor flow that really closes its reward, so a
            // settled receipt is demonstrably terminal and free.
            pair = Pair(); host = pair[0]; client = pair[1];
            trade = Pay(host, client, client.NewTrade(3));
            Guid settledId = trade.payments[0].id;
            NpcTrade duplicate = NpcTradeCodec.Copy(trade);
            trade = Offer(host, client, trade, false);
            Check(trade.result != null && trade.pickupId == 200, "a same-floor flow still closes its reward recipe");
            host.Switch();
            Check(!NpcTradeCodec.HoldsService(NpcTradeCodec.Find(host.npcTrades, trade.id)),
                "the durable same-floor reward releases the recycled service for the next payer");
            byte[] settled = AuthorityBytes(host);
            int settledCalls = host.npcInteractionErrorCalls, settledLogs = host.npcInteractionErrorLogs;
            int pickup = host.nextPickupNetId;
            client.Switch();
            client.QueueNpcTradeRequest(duplicate, NpcTradeCommand.Payment, settledId); Pump(host, client);
            host.Switch();
            Check(SameBytes(settled, AuthorityBytes(host)) && host.nextPickupNetId == pickup
                && host.npcInteractionErrorCalls == settledCalls && host.npcInteractionErrorLogs == settledLogs,
                "a duplicate receipt at a terminal stage is idempotent and free");
            client.Switch();
            client.QueueNpcTradeRequest(duplicate, NpcTradeCommand.Payment, settledId); Pump(host, client);
            host.Switch();
            Check(SameBytes(settled, AuthorityBytes(host)) && host.nextPickupNetId == pickup
                && host.npcInteractionErrorCalls == settledCalls && host.npcInteractionErrorLogs == settledLogs,
                "a late receipt after the durable result cannot roll back or re-issue a pickup identity");
            // Negative control with a genuinely different setup: authority that was never
            // granted must stay ungranted, and the paid recipe must stay unproven.
            pair = Pair(); host = pair[0]; client = pair[1];
            NpcTrade open = client.NewTrade(3); Guid never = open.payments[0].id;
            Check(!open.Payment(never).authorized, "an unadmitted request starts with no host authority");
            host.Switch(); byte[] untouched = NpcTradeCodec.Encode(host.npcTrades);
            client.Switch();
            NpcTrade forged = NpcTradeCodec.Copy(open); forged.Payment(never).local = NpcTradeLocalPayment.Paid;
            Refuses(delegate { client.QueueNpcTradeRequest(forged, NpcTradeCommand.Payment, never); },
                "a paid claim for a request that never obtained host authority cannot even be encoded");
            host.Switch();
            Check(SameBytes(untouched, NpcTradeCodec.Encode(host.npcTrades)),
                "the refused claim never reaches the authority journal");
            // Third leg, different setup: BOTH peers advance to the new floor and the retry runs
            // through the REAL product entry RetryNpcTrade (Delivery:393), not the payment helper.
            // The identity gate at :395 precedes the payment lane at :396, so a durable Paid
            // receipt IS still sent for an older-floor trade; only the proposedResult lane
            // (:397-405) is keyed to the payer's current floor. That distinction is exactly what
            // the earlier report stated too broadly.
            pair = Pair(); host = pair[0]; client = pair[1];
            trade = client.NewTrade(3); id = trade.payments[0].id;
            action = client.PrepareAction(trade, id);
            client.PersistLocalNpcTrades();
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Reserve, id); Pump(host, client);
            client.TickNpcTradeActions(); client.TickNpcTradeActions();
            host.Switch();
            byte[] carriedUnknown = host.CaptureHostNpcTrades();
            int olderFloor = host.hostFloorCounter;
            HostCheckpoint second = new HostCheckpoint { npcTransactions = carriedUnknown };
            second.players[1] = new CheckpointPlayer();
            second.floor.generation = olderFloor + 1;
            host.hostFloorCounter = second.floor.generation;
            host.npcTradeLoadedBranch = Guid.Empty; host.npcTradeLoadedEpoch = 0;
            host.RestoreHostNpcTrades(second);
            Check(NpcTradeCodec.Find(host.npcTrades, trade.id).Payment(id).stage == NpcTradePaymentStage.Uncertain,
                "the real consumer produced the unknown outcome the payer must settle");
            client.Switch();
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Query, id); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.Payment(id).stage == NpcTradePaymentStage.Uncertain
                && trade.Payment(id).local == NpcTradeLocalPayment.Paid,
                "the payer learns the recovered unknown outcome without losing its own receipt");
            client.myFloor = olderFloor + 1;
            Check(trade.floor == olderFloor && trade.floor != client.myFloor,
                "the reconciled trade keeps the floor its decision was authorized on");
            int pickupBeforeReceipt = host.nextPickupNetId;
            ResetOutgoing(client); Time.unscaledTime += 1.1f;
            client.TickNpcTransactions();
            Check(CountRequested(client, trade.id, NpcTradeCommand.Payment) == 1
                && CountRequested(client, trade.id, NpcTradeCommand.Result) == 0
                && CountRequested(client, trade.id, NpcTradeCommand.Query) == 0,
                "the real tick and retry entries carry the payer's durable receipt for an older-floor trade");
            Pump(host, client);
            host.Switch();
            Check(NpcTradeCodec.Find(host.npcTrades, trade.id).Payment(id).stage == NpcTradePaymentStage.Paid,
                "the real retry entry settles the recovered outcome on the authority");
            Check(NpcTradeCodec.Find(host.npcTrades, trade.id).result == null
                && host.nextPickupNetId == pickupBeforeReceipt,
                "settling a receipt never by itself grants the older-floor reward");
            // The reward lane of the very same entry stays keyed to the payer's current floor.
            client.Switch();
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.Payment(id).stage == NpcTradePaymentStage.Paid,
                "the payer's own copy settles from the authority reply before the reward lane runs");
            trade.proposedResult = EncodeNpcTradeEquipment(new RecoveryEquipment { state = new PickupState { pickupId = 30 } });
            trade.rewardX = trade.x; trade.rewardY = trade.y;
            client.npcTradeGeneration++;
            ResetOutgoing(client); Time.unscaledTime += 1.1f;
            client.TickNpcTransactions();
            Check(CountRequested(client, trade.id, NpcTradeCommand.Query) == 1
                && CountRequested(client, trade.id, NpcTradeCommand.Result) == 0,
                "an older-floor reward is only queried, never re-committed by the retry entry");
            // Positive counterpart through the same entry: with the payer back on the trade's own
            // floor the reward command IS selected, so the lane is floor-keyed and not
            // permanently refused. The authority, already on the new floor, still refuses to
            // re-grant it.
            client.myFloor = trade.floor;
            ResetOutgoing(client); Time.unscaledTime += 1.1f;
            client.TickNpcTransactions();
            Check(CountRequested(client, trade.id, NpcTradeCommand.Result) == 1,
                "the reward lane is reachable through the same entry when the payer's floor matches");
            int pickupBeforeReward = host.nextPickupNetId;
            Pump(host, client);
            host.Switch();
            Check(NpcTradeCodec.Find(host.npcTrades, trade.id).result == null
                && host.nextPickupNetId == pickupBeforeReward,
                "the authority refuses to re-grant an older-floor reward on the new floor");
            // Fourth leg, different setup: a contradictory late refund claim against a gun the
            // authority already recorded as PAID must be a refused monotone no-op, never a ledger
            // exception that the request handler reports against the bounded diagnostic budget.
            pair = Pair(); host = pair[0]; client = pair[1];
            trade = Pay(host, client, client.NewTrade(3)); id = trade.payments[0].id;
            host.Switch();
            Check(NpcTradeCodec.Find(host.npcTrades, trade.id).Payment(id).stage == NpcTradePaymentStage.Paid,
                "the settled paid receipt is the authority record before the stale claim");
            byte[] settledPaid = AuthorityBytes(host);
            calls = host.npcInteractionErrorCalls; logs = host.npcInteractionErrorLogs;
            client.Switch();
            NpcTrade contradictory = NpcTradeCodec.Copy(NpcTradeCodec.Find(client.npcTrades, trade.id));
            contradictory.Payment(id).local = NpcTradeLocalPayment.Cancelled;
            host.Switch();
            bool threw = false; string detail = null; NpcTrade refusedClaim = null;
            try { refusedClaim = host.ProcessNpcTradeCommand(contradictory, NpcTradeCommand.Payment, id, client.participantId, 1); }
            catch (Exception error) { threw = true; detail = error.Message; }
            Check(!threw && refusedClaim == null && SameBytes(settledPaid, AuthorityBytes(host))
                && NpcTradeCodec.Find(host.npcTrades, trade.id).Payment(id).stage == NpcTradePaymentStage.Paid
                && host.npcInteractionErrorCalls == calls && host.npcInteractionErrorLogs == logs,
                "a late refund claim against a paid gun is a refused monotone no-op, not an exception: " + detail);
            // Fifth leg, different setup: a payer that was authorized but never entered its
            // native debit (local=Prepared, produced by the real Reserve reply) owns no receipt.
            // Its real retry must ask read-only, and the reward lane must stay closed while the
            // outcome is unknown even when the payer's floor DOES match the trade, so an
            // unproven debit can never be laundered into a paid recipe or a granted reward.
            pair = Pair(); host = pair[0]; client = pair[1];
            trade = client.NewTrade(3); id = trade.payments[0].id;
            action = client.PrepareAction(trade, id);
            client.PersistLocalNpcTrades();
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Reserve, id); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.Payment(id).authorized && trade.Payment(id).local == NpcTradeLocalPayment.Prepared
                && client.nativeDebits == 0,
                "an authorized payer that never ran the action keeps Prepared and no debit");
            host.Switch();
            byte[] unproven = host.CaptureHostNpcTrades();
            int unprovenFloor = host.hostFloorCounter;
            HostCheckpoint third = new HostCheckpoint { npcTransactions = unproven };
            third.players[1] = new CheckpointPlayer();
            third.floor.generation = unprovenFloor + 1;
            host.hostFloorCounter = third.floor.generation;
            host.npcTradeLoadedBranch = Guid.Empty; host.npcTradeLoadedEpoch = 0;
            host.RestoreHostNpcTrades(third);
            Check(NpcTradeCodec.Find(host.npcTrades, trade.id).Payment(id).stage == NpcTradePaymentStage.Uncertain,
                "the real consumer marks an authorized but unproven debit as unknown");
            client.Switch();
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Query, id); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.Payment(id).stage == NpcTradePaymentStage.Uncertain
                && trade.Payment(id).local == NpcTradeLocalPayment.Prepared,
                "the payer without a receipt keeps its unproven local state");
            trade.proposedResult = EncodeNpcTradeEquipment(new RecoveryEquipment { state = new PickupState { pickupId = 30 } });
            trade.rewardX = trade.x; trade.rewardY = trade.y;
            client.npcTradeGeneration++;
            client.myFloor = trade.floor;
            ResetOutgoing(client); Time.unscaledTime += 1.1f;
            client.TickNpcTransactions();
            Check(CountRequested(client, trade.id, NpcTradeCommand.Query) == 1
                && CountRequested(client, trade.id, NpcTradeCommand.Payment) == 0
                && CountRequested(client, trade.id, NpcTradeCommand.Result) == 0,
                "an unknown outcome without a durable Paid receipt is only queried, never claimed, even on its own floor");
            Pump(host, client);
            host.Switch();
            Check(NpcTradeCodec.Find(host.npcTrades, trade.id).Payment(id).stage == NpcTradePaymentStage.Uncertain
                && !NpcTradeCodec.CanAppendPayment(NpcTradeCodec.Find(host.npcTrades, trade.id)),
                "an unproven debit never becomes a paid recipe on the authority");
            // The narrow rule, stated exhaustively over every pair, so no later change can
            // widen it back into a general terminal-stage bypass.
            for (int a = 1; a <= 4; a++)
                for (int b = 1; b <= 4; b++)
                {
                    NpcTradePaymentStage from = (NpcTradePaymentStage)a, to = (NpcTradePaymentStage)b;
                    bool expected = from == to
                        || (from == NpcTradePaymentStage.Uncertain && to == NpcTradePaymentStage.Paid)
                        || (from == NpcTradePaymentStage.Reserved && to != NpcTradePaymentStage.Reserved);
                    Check(NpcTradeCodec.CanAdvancePayment(from, to) == expected,
                        "payment advance matrix " + a + "/" + b);
                }
        }

        private static void WriteThenContextChange()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = client.NewTrade(3); host.Switch(); host.EnsureNpcHostTransactions();
            host.afterWrite = delegate { host.npcTradeGeneration++; };
            Check(host.ProcessNpcTradeCommand(trade, NpcTradeCommand.Reserve, trade.payments[0].id, client.participantId, 1) == null
                && host.npcTrades.Count == 0 && host.npcTradeLoadedBranch == Guid.Empty,
                "post-write reentry does not publish candidate into stale RAM");
            host.afterWrite = null;
            Check(host.EnsureNpcHostTransactions() && host.npcTrades.Count == 1 && host.npcTrades[0].payments[0].authorized,
                "subsequent real read consumer recovers the possibly committed decision");
        }
        public static int Main(string[] args)
        {
            int testFailures = 0, testErrors = 0;
            try
            {
                fixtureRoot = args[0]; Directory.CreateDirectory(fixtureRoot);
                ArkResetPickupGate();
                NormalAndDuplicateFlow(); ReusableServiceWithoutReceipt(); RefusalsAndLostReplies(); ApplyFailureRecoveryAndNestedGrant();
                DelayedPredecessorAndPose(); CrashPreimageAndEarlyDrop(); WriteThenContextChange();
                Issue10OlderFloorReconciliation();
            }
            catch (Exception error)
            {
                if (error.Message.StartsWith("ASSERT: ", StringComparison.Ordinal)) testFailures++;
                else testErrors++;
                Console.Error.WriteLine(error);
            }
            Console.WriteLine("NPC_TRADE_ADAPTER checks=" + checks + " failures=" + testFailures + " errors=" + testErrors
                + " nativeUnity=false realTransport=false storageCodecFixture=true");
            return testErrors != 0 ? 2 : testFailures != 0 ? 1 : 0;
        }
    }
}
