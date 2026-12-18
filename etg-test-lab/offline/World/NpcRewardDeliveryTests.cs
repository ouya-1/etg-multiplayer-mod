using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public struct Vector2 { public float x, y; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2 { x = value.x, y = value.y }; }
    }
    public class Transform { public Vector3 position; }
    public class GameObject { public void SetActive(bool value) { } }
    public static class Time { public static float unscaledTime; }
}
public class PlayerController : UnityEngine.Object
{
    public readonly List<Gun> guns = new List<Gun>();
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public object Dungeon = new object();
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
}
public class PickupObject : UnityEngine.Object
{
    private static int sequence;
    private readonly int instanceId = ++sequence;
    public int PickupObjectId = 478, ammo = 37, flags;
    public bool IgnoredByRat;
    public readonly Transform transform = new Transform();
    public readonly GameObject gameObject = new GameObject();
    public int GetInstanceID() { return instanceId; }
}
public class Gun : PickupObject
{
    public List<int> DuctTapeMergedGunIDs = new List<int>();
    public DebrisObject DropGun(float height) { return new DebrisObject { pickup = this }; }
}
public class DebrisObject : UnityEngine.Object
{
    public readonly GameObject gameObject = new GameObject();
    public PickupObject pickup;
    public EphemeralObject.EphemeralPriority Priority;
    public T[] GetComponentsInChildren<T>(bool inactive) where T : class { return new T[] { pickup as T }; }
}
public class EphemeralObject { public enum EphemeralPriority { Critical } }
public class GunberMuncherController : UnityEngine.Object { public int RequiredNumberOfGuns = 2, m_gunsTossed; }
public class WitchCauldronController : UnityEngine.Object { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class HealthPickup : PickupObject { }
public class AmmoPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { public bool IsRatKey; }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public static class PickupObjectDatabase
{
    // Supply only the fixture's stock gun. Production Build decides whether its slot is valid.
    public static List<PickupObject> RewardSlots()
    {
        Gun reward = new Gun();
        PickupObject[] slots = new PickupObject[reward.PickupObjectId + 1];
        slots[reward.PickupObjectId] = reward;
        return new List<PickupObject>(slots);
    }
    public static PickupObject GetById(int pickupId) { return new Gun { PickupObjectId = pickupId }; }
}
public static class DuctTapeItem
{
    public static void DuctTapeGuns(Gun source, Gun target) { target.DuctTapeMergedGunIDs.Add(source.PickupObjectId); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum NpcDebitEvidence { Prepared, Removed, Uncertain }
        private enum NpcRewardEvidence { None, Observed, Returned, Uncertain }
        private sealed class PickupState
        {
            public byte kind = 1;
            public int pickupId, ammo, flags, roomCooldown;
            public float timeCooldown;
            public readonly List<object> extra = new List<object>();
            public readonly List<int> mergedGunIds = new List<int>();
        }
        private sealed class RecoveryPickupRefs { }
        private sealed class RecoveryEquipment
        {
            public PickupState state;
            public readonly List<int> mergedGuns = new List<int>();
        }
        private sealed class NpcGunPayment
        {
            public UnityEngine.Object owner;
            public PlayerController player;
            public bool removed = true, current = true;
        }
        private sealed class NpcContribution
        {
            public Guid id, participant, operation;
            public uint epoch;
            public int floor, rewardId, requestedId = -1;
            public uint originEpoch;
            public byte service;
            public NpcDebitEvidence debit;
            public NpcRewardEvidence rewardEvidence;
            public RecoveryEquipment rewardEquipment;
            public PickupObject reward;
            public NpcGunPayment payment;
        }
        private sealed class NpcRewardOrigin
        {
            public EtgMultiplayerPlugin plugin;
            public UnityEngine.Object owner;
            public PlayerController player;
            public PickupObject pickup;
            public DebrisObject debris;
            public Guid operation;
            public uint epoch;
            public int floor, generation;
        }
        private sealed class NetPickup
        {
            public static int allocations;
            public int netId, pickupObjectId;
            public PickupObject pickup;
            public DebrisObject debris;
            public PickupState state;
            public Guid owner;
            public Vector2 position;
            public NetPickup() { allocations++; }
        }
        private long localDropsGrounded;
        private sealed class LocalDrop { public PickupObject pickup; public DebrisObject debris; public uint epoch, heartStorageTransaction; public int floor; }
        private sealed class PendingDrop { public PickupState state; public LocalDrop escrow; public byte[] packet; public bool durable; }
        private sealed class NpcGunAction { public object action; }
        private sealed class NpcTradeAction
        {
            public Guid operation, payment;
            public NpcGunAction action;
        }
        private sealed class PickupAcquisition
        {
            public bool completed, random, current = true;
            public PickupObject acquired;
        }
        private const byte MsgPickupDrop = 1;
        private static EtgMultiplayerPlugin Instance;
        private readonly Dictionary<PickupObject, NpcRewardOrigin> npcRewardOrigins = new Dictionary<PickupObject, NpcRewardOrigin>();
        private readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly List<NpcTrade> npcTrades = new List<NpcTrade>();
        private readonly Dictionary<Guid, NpcTradeReward> npcTradeRewards = new Dictionary<Guid, NpcTradeReward>();
        private readonly Dictionary<PickupObject, NpcTradeReward> npcTradeRewardObjects = new Dictionary<PickupObject, NpcTradeReward>();
        private readonly Dictionary<PickupObject, LocalDrop> npcTradeDeferredExports = new Dictionary<PickupObject, LocalDrop>();
        private readonly Dictionary<PickupState, PickupAcquisition> pickupAcquisitions = new Dictionary<PickupState, PickupAcquisition>();
        private readonly HashSet<NpcGunPayment> npcTradeNativePayments = new HashSet<NpcGunPayment>();
        private readonly HashSet<Guid> npcTradeRecoveredClaims = new HashSet<Guid>();
        private readonly Dictionary<object, NpcTradeAction> npcTradeActions = new Dictionary<object, NpcTradeAction>();
        private readonly List<NpcTradeCommand> npcTradeOutgoing = new List<NpcTradeCommand>();
        private readonly List<object> npcTradeInbox = new List<object>();
        private readonly Dictionary<Guid, float> npcTradeNextSend = new Dictionary<Guid, float>();
        private NpcTradeReward npcTradeClaimInFlight, npcTradeMaterializing;
        private object npcTradeResume;
        private bool npcTradeGrantActive, npcTradeHostInventoryMismatch;
        private float npcTradeMaintenanceAt;
        private int npcTradeTickCursor, npcTradeGeneration, npcTradePersistedGeneration = -1;
        private int nextPickupNetId = 100, nextDropId = 1, myFloor = 1, hostFloorCounter = 1, mySlot = 1, npcRewardOriginGeneration;
        private uint sessionEpoch = 7;
        private bool IsClient, sessionStarted = true, ready = true, writeOk = true;
        private readonly Guid participantId = Guid.NewGuid(), branch = Guid.NewGuid();
        private readonly PlayerController player = new PlayerController();
        private NpcRewardOrigin origin;
        private int writes, tracks, publishes, fanouts, owned, destroyed, sends, errors, captures, equipmentWrites, grants, recoveryCreations;
        private Action captureCallback, writeCallback, acquiredCallback;

        private bool CanUseLocalNpc(PlayerController value) { return sessionStarted && ready && ReferenceEquals(player, value); }
        private static bool NpcGunPaymentCurrent(NpcGunPayment payment) { return payment.current; }
        private Guid NpcAuthorityBranch() { return branch; }
        private bool NpcTradeStorageReady() { return sessionStarted && ready; }
        private bool EnsureNpcHostTransactions() { return true; }
        private void TickNpcTradeNetwork() { }
        private void TickNpcTradeActions() { }
        private static void RequireRecovery(bool value, string reason) { if (!value) throw new InvalidDataException(reason); }
        private RecoveryEquipment CaptureRecoveryEquipment(PickupObject pickup)
        {
            captures++;
            if (captureCallback != null) captureCallback();
            return Equipment(pickup);
        }
        private static RecoveryEquipment Equipment(PickupObject pickup)
        {
            RecoveryEquipment equipment = new RecoveryEquipment {
                state = new PickupState { pickupId = pickup.PickupObjectId, ammo = pickup.ammo, flags = pickup.flags } };
            Gun gun = pickup as Gun;
            if (gun != null && gun.DuctTapeMergedGunIDs != null)
            {
                equipment.mergedGuns.AddRange(gun.DuctTapeMergedGunIDs);
                equipment.state.mergedGunIds.AddRange(gun.DuctTapeMergedGunIDs);
            }
            return equipment;
        }
        private static void WriteRecoveryEquipment(BinaryWriter writer, List<RecoveryEquipment> values, byte kind, RecoveryPickupRefs refs = null)
        {
            Instance.equipmentWrites++;
            writer.Write(values.Count);
            foreach (RecoveryEquipment value in values)
            {
                writer.Write(value.state.kind); writer.Write(value.state.pickupId);
                writer.Write(value.state.ammo); writer.Write(value.state.flags); writer.Write(value.mergedGuns.Count);
                foreach (int pickupId in value.mergedGuns) writer.Write(pickupId);
            }
        }
        private static void ReadRecoveryEquipment(BinaryReader reader, List<RecoveryEquipment> values, byte kind, int maximum, RecoveryPickupRefs refs = null)
        {
            int count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= maximum, "fixture equipment count");
            for (int index = 0; index < count; index++)
            {
                RecoveryEquipment value = new RecoveryEquipment { state = new PickupState {
                    kind = reader.ReadByte(), pickupId = reader.ReadInt32(), ammo = reader.ReadInt32(), flags = reader.ReadInt32() } };
                int merged = reader.ReadInt32();
                for (int mergeIndex = 0; mergeIndex < merged; mergeIndex++)
                {
                    int pickupId = reader.ReadInt32();
                    value.mergedGuns.Add(pickupId); value.state.mergedGunIds.Add(pickupId);
                }
                values.Add(value);
            }
        }
        private bool PersistNpcContributionState()
        {
            writes++;
            if (writeCallback != null) writeCallback();
            return writeOk;
        }
        private bool PersistClientRecovery() { return pendingLocalDrops.Count == 0 && PersistNpcContributionState(); }
        private bool QueueNpcTradeRequest(NpcTrade trade, NpcTradeCommand command, Guid payment)
        { npcTradeOutgoing.Add(command); return true; }
        private NpcTrade ProcessNpcTradeCommand(NpcTrade trade, NpcTradeCommand command, Guid payment, Guid participant, int slot)
        {
            if (command == NpcTradeCommand.Result)
                NpcTradeCodec.CommitResult(trade, trade.pickupId == 0 ? nextPickupNetId++ : trade.pickupId,
                    trade.proposedResult, trade.rewardX, trade.rewardY);
            if (command == NpcTradeCommand.Claim) NpcTradeCodec.CommitClaim(trade, participant);
            if (command == NpcTradeCommand.Ack) NpcTradeCodec.Acknowledge(trade, participant);
            npcTradeGeneration++;
            return trade;
        }
        private PickupObject CreateRecoveryItem(RecoveryEquipment equipment, PlayerController recipient)
        {
            recoveryCreations++;
            Gun gun = new Gun { PickupObjectId = equipment.state.pickupId, ammo = equipment.state.ammo, flags = equipment.state.flags };
            gun.DuctTapeMergedGunIDs.AddRange(equipment.mergedGuns);
            return gun;
        }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject source, PlayerController recipient)
        {
            if (pickupAcquisitions.ContainsKey(state)) return true;
            Gun gun = source as Gun ?? new Gun { PickupObjectId = state.pickupId, ammo = state.ammo };
            gun.flags |= 1; recipient.guns.Add(gun); grants++;
            pickupAcquisitions.Add(state, new PickupAcquisition { acquired = gun, completed = true });
            if (acquiredCallback != null) acquiredCallback();
            return true;
        }
        private bool PickupAcquisitionCurrent(PickupAcquisition acquired) { return acquired.current; }
        private bool PickupAcquisitionOwned(PickupAcquisition acquired) { return player.guns.Contains(acquired.acquired as Gun); }
        private void TrackPickup(NetPickup entry) { tracks++; netPickupsById[entry.netId] = entry; netPickupsByObject[entry.pickup.GetInstanceID()] = entry; }
        private void PublishPickupDefinition(NetPickup entry) { publishes++; }
        private void ReportNpcInteractionError(Exception error) { errors++; }
        private void LogBoth(string value) { errors++; }
        private PickupState CapturePickupState(PickupObject pickup) { return Equipment(pickup).state; }
        private void TraceNpcRewardOrigin(PickupObject pickup, string stage, DebrisObject debris) { }
        private bool IsPersonalBossDrop(PickupObject pickup, PickupState state) { return false; }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool boss) { fanouts++; }
        private void RegisterOwnedHostPickup(int pickupId, PickupObject pickup, Guid owner) { owned++; }
        private void DestroyGroundPickup(PickupObject pickup, string reason) { destroyed++; }
        private byte[] BuildPickupMessage(byte type, int pickupId, PickupState state, Vector2 position, Guid owner, int slot) { return new byte[40]; }
        private byte[] WrapRunPacket(byte[] packet) { return packet; }
        private void DetachPickupInteraction(PickupObject pickup) { }
        private void SendPendingDrop(PendingDrop pending) { sends++; }
        partial void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled);
        partial void NpcRewardPickupGate(PickupObject pickup, ref bool blocked);
        partial void CommitNpcRewardPickup(PickupObject pickup);
        partial void TickNpcRewardDelivery();
        partial void QueueNpcRewardDelivery(NpcRewardOrigin origin);
        partial void ResetNpcRewardDelivery();
        partial void CompleteNpcContributionReward(NpcRewardOrigin origin, DebrisObject result, Exception failure);
        partial void CaptureAuthorizedNpcResult(NpcRewardOrigin origin, RecoveryEquipment equipment);
        partial void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled);

        // W11_POLICY_BEGIN
        private static void ReceiptPolicyContracts()
        {
            Guid op = Guid.NewGuid();
            Check((byte)NpcRewardEvidence.None == 0 && (byte)NpcRewardEvidence.Observed == 1 &&
                (byte)NpcRewardEvidence.Returned == 2 && (byte)NpcRewardEvidence.Uncertain == 3, "receipt evidence bytes");
            Check(NpcRewardReceiptPolicy.SerializationError(NpcRewardEvidence.None,-1,-1,Guid.Empty,false,false)==null,
                "empty receipt has no equipment");
            Check(NpcRewardReceiptPolicy.SerializationError(NpcRewardEvidence.Returned,3,3,op,false,false)!=null &&
                NpcRewardReceiptPolicy.SerializationError(NpcRewardEvidence.Returned,3,3,op,true,false)!=null &&
                NpcRewardReceiptPolicy.SerializationError(NpcRewardEvidence.Returned,3,3,op,true,true)==null, "returned equipment identity");
            Check(NpcRewardReceiptPolicy.SerializationError((NpcRewardEvidence)4,-1,-1,Guid.Empty,false,false)!=null &&
                NpcRewardReceiptPolicy.SerializationError(NpcRewardEvidence.Observed,3,3,Guid.Empty,false,false)!=null &&
                NpcRewardReceiptPolicy.SerializationError(NpcRewardEvidence.Observed,3,3,op,true,true)!=null, "invalid observation");
            var a = new NpcRewardReceiptPolicy.Operation {participant=op, service=2, originEpoch=1, floor=2, rewardId=3};
            var b = a;
            Check(NpcRewardReceiptPolicy.Consistent(a,b,true,true) && !NpcRewardReceiptPolicy.Consistent(a,b,true,false),"equipment presence");
            b.originEpoch++;
            Check(!NpcRewardReceiptPolicy.Consistent(a,b,true,true),"different origin epoch");
            var gun = new Gun {PickupObjectId=3}; var copy = new Gun {PickupObjectId=3};
            Check(NpcRewardReceiptPolicy.Observe(3,gun,copy,NpcRewardEvidence.Observed)==NpcRewardReceiptPolicy.Observation.Conflict &&
                NpcRewardReceiptPolicy.Observe(3,gun,gun,NpcRewardEvidence.Returned)==NpcRewardReceiptPolicy.Observation.Skip &&
                NpcRewardReceiptPolicy.Observe(-1,null,gun,NpcRewardEvidence.Uncertain)==NpcRewardReceiptPolicy.Observation.Skip &&
                NpcRewardReceiptPolicy.Observe(-1,null,gun,NpcRewardEvidence.None)==NpcRewardReceiptPolicy.Observation.Record,"first observation is sticky");
            var debris = new DebrisObject { pickup = copy };
            bool rejected=false;
            try { NpcRewardReceiptPolicy.RequireReturnedDebris(debris,debris,gun,null); } catch(InvalidOperationException) { rejected=true; }
            Check(rejected,"equal pickup ID on a different child is not evidence");
            Instance = new EtgMultiplayerPlugin();
            var written = new NpcContribution {operation=op, participant=op, floor=2, originEpoch=3, rewardId=3,
                service=2, rewardEquipment=Equipment(gun), rewardEvidence=NpcRewardEvidence.Returned};
            var read = new NpcContribution {operation=op, participant=op, floor=2, originEpoch=3, rewardId=3, service=2};
            using (var mem = new MemoryStream()) {
                WriteNpcRewardEvidence(new BinaryWriter(mem),written,null);
                Check(mem.ToArray()[0]==2,"wire evidence is one byte Returned");
                mem.Position=0;ReadNpcRewardEvidence(new BinaryReader(mem),read,null);
                Check(mem.Position==mem.Length && read.rewardEvidence==NpcRewardEvidence.Returned &&
                    read.rewardEquipment.state.pickupId==3 && !ReferenceEquals(read.rewardEquipment,written.rewardEquipment),
                    "detached equipment read back from the actual receipt adapter");
            }
            var pair = new List<NpcContribution> {written,read};
            ValidateNpcRewardGroups(pair);
            read.rewardEquipment.state.ammo++;
            rejected=false;
            try { ValidateNpcRewardGroups(pair); } catch(InvalidDataException) {rejected=true;}
            Check(rejected,"different equipment bytes within one operation rejected");
            read.rewardEquipment=null;
            using (var mem = new MemoryStream()) {
                rejected=false;
                try { WriteNpcRewardEvidence(new BinaryWriter(mem),read,null); } catch(InvalidDataException) {rejected=true;}
                Check(rejected && mem.Length==0,"invalid Returned fails before any bytes are written");
            }
        }
        // W11_POLICY_END
        private static int checks, failures;
        private static void Check(bool value, string name)
        {
            checks++; if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        private static void Run(string name, Action test)
        {
            Console.WriteLine("CASE " + name);
            try { test(); }
            catch (Exception error) { failures++; Console.WriteLine("ERROR " + name + " " + error); }
        }
        private static EtgMultiplayerPlugin Fresh(bool client, byte kind)
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin { IsClient = client };
            GameManager.Instance = new GameManager { PrimaryPlayer = plugin.player };
            plugin.origin = new NpcRewardOrigin { plugin = plugin, epoch = plugin.sessionEpoch, floor = 1,
                owner = kind == 3 ? (UnityEngine.Object)new WitchCauldronController()
                    : new GunberMuncherController { RequiredNumberOfGuns = kind == 2 ? 10 : 2, m_gunsTossed = kind == 2 ? 10 : 0 },
                player = plugin.player, operation = Guid.NewGuid(), pickup = new Gun() };
            plugin.origin.debris = new DebrisObject { pickup = plugin.origin.pickup };
            plugin.npcRewardOrigins.Add(plugin.origin.pickup, plugin.origin);
            NpcTrade trade = new NpcTrade { id = plugin.origin.operation, host = Guid.NewGuid(), service = Guid.NewGuid(),
                participant = plugin.participantId, branch = plugin.branch, epoch = plugin.sessionEpoch, floor = 1, kind = kind };
            plugin.npcTrades.Add(trade);
            for (int index = 0; index < (kind == 1 ? 2 : 1); index++)
            {
                Guid paymentId = Guid.NewGuid();
                trade.payments.Add(new NpcTradePayment { id = paymentId, inventoryIndex = index,
                    equipment = EncodeNpcTradeEquipment(Equipment(plugin.origin.pickup)), authorized = true,
                    stage = NpcTradePaymentStage.Paid, local = NpcTradeLocalPayment.Paid });
                plugin.npcContributions.Add(new NpcContribution { id = paymentId, participant = plugin.participantId,
                    operation = trade.id, epoch = plugin.sessionEpoch, floor = 1, debit = NpcDebitEvidence.Removed,
                    rewardEvidence = NpcRewardEvidence.Observed, rewardId = plugin.origin.pickup.PickupObjectId,
                    reward = plugin.origin.pickup, payment = new NpcGunPayment { owner = plugin.origin.owner, player = plugin.player } });
            }
            plugin.pendingLocalDrops[plugin.origin.pickup.GetInstanceID()] = plugin.Drop(plugin.origin.pickup, plugin.origin.debris);
            return plugin;
        }
        private LocalDrop Drop(PickupObject pickup, DebrisObject debris)
        { return new LocalDrop { pickup = pickup, debris = debris, epoch = sessionEpoch, floor = IsClient ? myFloor : hostFloorCounter }; }
        private void Ground(PickupObject pickup, DebrisObject debris)
        {
            LocalDrop drop = Drop(pickup, debris);
            pendingLocalDrops[pickup.GetInstanceID()] = drop;
            GroundedLocalDrop(pickup.GetInstanceID(), drop);
        }
        private void Ground() { Ground(origin.pickup, origin.debris); }
        private void ReturnReward() { CompleteNpcContributionReward(origin, origin.debris, null); }
        private NpcTrade Trade { get { return npcTrades[0]; } }
        private NpcRewardDelivery DeliveryFor(PickupObject pickup)
        {
            NpcRewardDelivery delivery;
            if (!npcRewardDeliveries.TryGetValue(pickup, out delivery)) throw new KeyNotFoundException();
            return delivery;
        }
        private NpcRewardDelivery Delivery { get { return DeliveryFor(origin.pickup); } }
        private NpcTradeReward Runtime { get { return npcTradeRewards[Trade.id]; } }
        private bool Blocked(PickupObject pickup) { bool blocked = false; NpcRewardPickupGate(pickup, ref blocked); return blocked; }
        private void TickRoute() { Time.unscaledTime += 0.6f; TickNpcRewardDelivery(); }
        private void TickTransactions()
        {
            Time.unscaledTime += 0.1f; TickNpcTransactions();
            NpcTradeCommand[] commands = npcTradeOutgoing.ToArray(); npcTradeOutgoing.Clear();
            foreach (NpcTradeCommand command in commands) ProcessNpcTradeCommand(Trade, command, Guid.Empty, participantId, 1);
        }
        private void Publish()
        {
            Ground(); ReturnReward(); TickRoute(); TickTransactions(); TickRoute();
        }
        private bool RequestClaim(PickupObject pickup)
        {
            bool handled = false;
            FilterAuthorizedNpcPickup(pickup, player, ref handled);
            return handled && Runtime.claimRequested;
        }

        private static void SuccessfulRoute(bool client, byte kind)
        {
            EtgMultiplayerPlugin plugin = Fresh(client, kind);
            Check(plugin.Blocked(plugin.origin.pickup), "unbound native reward blocks pickup");
            plugin.Publish();
            Check(plugin.Delivery.published && !plugin.Blocked(plugin.origin.pickup), "authorized route publishes on host/client kind=" + kind + " client=" + client);
            Check(ReferenceEquals(plugin.Runtime.pickup, plugin.origin.pickup)
                && plugin.Delivery.entry.netId == plugin.Trade.pickupId && plugin.Delivery.entry.owner == plugin.participantId,
                "authorized route retains original and committed identity");
            Check(plugin.tracks == 0 && plugin.publishes == 0 && plugin.fanouts == 0 && plugin.destroyed == 0 && plugin.sends == 0,
                "no legacy registration or ordinary escrow fallback");
            int capturesBefore = plugin.captures, encodingsBefore = plugin.equipmentWrites, allocationsBefore = NetPickup.allocations;
            NetPickup entry = plugin.Delivery.entry;
            for (int iteration = 0; iteration < 8; iteration++)
            {
                plugin.Ground(); plugin.QueueNpcRewardDelivery(plugin.origin); plugin.TickRoute();
            }
            string context = " kind=" + kind + " client=" + client;
            Check(plugin.captures == capturesBefore, "REGRESSION989 published route performs no capture" + context);
            Check(plugin.equipmentWrites == encodingsBefore, "REGRESSION989 published route performs no equipment encoding" + context);
            Check(NetPickup.allocations == allocationsBefore && ReferenceEquals(entry, plugin.Delivery.entry),
                "REGRESSION989 published route retains NetPickup" + context);
            Check(plugin.RequestClaim(plugin.origin.pickup), "published short circuit does not block claim request");
            plugin.TickTransactions(); plugin.TickTransactions(); plugin.TickTransactions();
            Check(plugin.Trade.localClaim == NpcTradeLocalClaim.Applied && plugin.Trade.claim == NpcTradeClaim.Acknowledged
                && plugin.grants == 1 && plugin.player.guns.Contains(plugin.origin.pickup as Gun), "actual claim consumer grants once");
            Check(plugin.npcRewardDeliveries.Values.Count == 0 && plugin.npcRewardOrigins.Count == 0, "claim cleanup releases native provenance");
            plugin.Ground(plugin.origin.pickup, new DebrisObject { pickup = plugin.origin.pickup });
            Check(client ? plugin.sends == 1 : plugin.owned == 1, "post-claim drop follows ordinary owned path");
            Check(plugin.grants == 1, "post-claim drop does not grant again");
        }

        private static void LandingOrder(bool client, byte kind, bool bindFirst)
        {
            EtgMultiplayerPlugin plugin = Fresh(client, kind);
            if (!bindFirst)
            {
                plugin.Ground();
                Check(!plugin.Delivery.published && plugin.Blocked(plugin.origin.pickup),
                    "grounded observation before native return is not authority");
            }
            plugin.ReturnReward(); plugin.TickTransactions(); plugin.TickTransactions();
            if (bindFirst && client)
            {
                Check(plugin.Trade.result == null && plugin.npcTradeRewards.Count == 0,
                    "client in-flight persistence boundary delays authority binding");
                plugin.Ground(); plugin.TickRoute(); plugin.TickTransactions(); plugin.TickRoute();
            }
            else if (bindFirst)
            {
                Check(ReferenceEquals(plugin.Runtime.native, plugin.Delivery) && plugin.Delivery.grounded == null,
                    "actual RetryNpcTrade binds original before landing");
                Check(!plugin.RequestClaim(plugin.origin.pickup), "airborne bound original cannot request claim");
                DebrisObject foreign = new DebrisObject { pickup = plugin.origin.pickup };
                plugin.Ground(plugin.origin.pickup, foreign);
                Check(plugin.Delivery.grounded == null && ReferenceEquals(plugin.Runtime.debris, plugin.origin.debris),
                    "REGRESSION991 foreign debris cannot certify or replace native landing");
                plugin.Ground();
                Check(ReferenceEquals(plugin.Delivery.grounded, plugin.origin.debris), "REGRESSION991 bound original records native landing");
                Check(plugin.RequestClaim(plugin.origin.pickup), "REGRESSION991 bound then landed original requests claim");
                plugin.Ground(plugin.origin.pickup, foreign);
                Check(ReferenceEquals(plugin.Delivery.grounded, plugin.origin.debris)
                    && ReferenceEquals(plugin.Runtime.debris, plugin.origin.debris), "REGRESSION991 later foreign debris cannot replace confirmed landing");
                plugin.Ground(); plugin.TickRoute();
            }
            else plugin.TickRoute();
            Check(plugin.Delivery.published && ReferenceEquals(plugin.Delivery.grounded, plugin.origin.debris),
                "landing and return ordering reaches one published original client=" + client + " bindFirst=" + bindFirst);
            Check(plugin.RequestClaim(plugin.origin.pickup), "ordered landing enables actual pickup filter");
            plugin.TickTransactions(); plugin.TickTransactions();
            Check(plugin.grants == 1 && plugin.Trade.localClaim == NpcTradeLocalClaim.Applied, "ordered landing reaches actual claim consumer");
        }

        private static void InvalidEvidence(bool client)
        {
            Action<EtgMultiplayerPlugin>[] invalidations = {
                value => value.npcContributions.RemoveAt(0),
                value => value.npcContributions.Add(value.npcContributions[0]),
                value => value.npcContributions[0].debit = NpcDebitEvidence.Uncertain,
                value => value.npcContributions[0].rewardEvidence = NpcRewardEvidence.Observed,
                value => value.npcContributions[0].rewardEquipment = null,
                value => value.npcContributions[0].reward = new Gun(),
                value => value.npcContributions[0].rewardId++,
                value => value.npcContributions[0].participant = Guid.NewGuid(),
                value => value.npcContributions[0].epoch++,
                value => value.npcContributions[0].floor++,
                value => value.npcContributions[0].payment = null,
                value => value.npcContributions[0].payment.current = false,
                value => value.npcContributions[0].payment.removed = false,
                value => value.npcContributions[0].payment.owner = new GunberMuncherController(),
                value => value.npcContributions[0].payment.player = new PlayerController(),
                value => value.Trade.payments[0].local = NpcTradeLocalPayment.Uncertain,
                value => value.Trade.payments.RemoveAt(0),
                value => value.Trade.branch = Guid.NewGuid(),
                value => value.Trade.participant = Guid.NewGuid(),
                value => value.Trade.epoch++,
                value => value.Trade.floor++,
                value => value.origin.owner.destroyed = true,
                value => value.origin.generation++,
                value => value.origin.debris = new DebrisObject { pickup = value.origin.pickup },
                value => value.origin.operation = Guid.NewGuid(),
                value => value.origin.pickup.ammo++,
                value => value.ready = false
            };
            for (int index = 0; index < invalidations.Length; index++)
            {
                EtgMultiplayerPlugin plugin = Fresh(client, 1);
                plugin.Ground(); plugin.ReturnReward();
                NpcRewardDelivery delivery = plugin.Delivery;
                invalidations[index](plugin); plugin.TickRoute();
                Check(plugin.npcTradeRewards.Count == 0 && !delivery.published && plugin.Blocked(plugin.origin.pickup),
                    "invalid authorization evidence remains blocked index=" + index + " client=" + client);
                Check(plugin.tracks == 0 && plugin.publishes == 0 && plugin.nextPickupNetId == 100,
                    "rejected route never falls back to legacy host grant");
            }
            EtgMultiplayerPlugin evil = Fresh(client, 2);
            evil.Ground(); evil.ReturnReward();
            ((GunberMuncherController)evil.origin.owner).m_gunsTossed = 9; evil.TickRoute();
            Check(!evil.Delivery.published && evil.npcTradeRewards.Count == 0, "evil quota remains required");
            ((GunberMuncherController)evil.origin.owner).m_gunsTossed = 10;
            evil.TickRoute(); evil.TickTransactions(); evil.TickRoute();
            Check(evil.Delivery.published, "valid evil quota can retry same original");
        }

        private static void LegitimateRetries(bool client)
        {
            EtgMultiplayerPlugin plugin = Fresh(client, 3);
            plugin.Ground(); plugin.ReturnReward(); plugin.writeOk = false; plugin.TickRoute();
            Check(plugin.npcTradeRewards.Count == 0 && !plugin.Delivery.published, "failed persistence keeps unpublished reward pending");
            plugin.writeOk = true; plugin.TickRoute();
            Check(plugin.npcTradeRewards.Count == 1 && !plugin.Delivery.published, "proposal without committed result still waits");
            int capturesBefore = plugin.captures;
            plugin.TickRoute();
            Check(plugin.captures > capturesBefore && !plugin.Delivery.published, "unpublished delivery retains retry work");
            plugin.TickTransactions(); plugin.TickRoute();
            Check(plugin.Delivery.published, "result reply after retry publishes original");

            plugin = Fresh(client, 3); plugin.Ground(); plugin.ReturnReward();
            EtgMultiplayerPlugin target = plugin;
            plugin.captureCallback = delegate { target.npcContributions[0].debit = NpcDebitEvidence.Uncertain; };
            plugin.TickRoute();
            Check(plugin.npcTradeRewards.Count == 0, "capture callback cannot bypass evidence revalidation");
            plugin.captureCallback = null; plugin.npcContributions[0].debit = NpcDebitEvidence.Removed;
            plugin.writeCallback = delegate { target.origin.generation++; };
            plugin.TickRoute();
            Check(plugin.npcTradeRewards.Count == 0, "write callback cannot publish stale result");

            plugin = Fresh(client, 3); plugin.Ground(); plugin.ReturnReward(); target = plugin;
            plugin.captureCallback = delegate { target.QueueNpcRewardDelivery(target.origin); };
            plugin.TickRoute(); plugin.captureCallback = null; plugin.TickTransactions(); plugin.TickRoute();
            Check(plugin.Delivery.published && plugin.npcTradeRewards.Count == 1, "reentrant queue keeps one operation");

            plugin = Fresh(client, 3); plugin.Ground();
            plugin.CompleteNpcContributionReward(plugin.origin, new DebrisObject { pickup = plugin.origin.pickup }, null);
            plugin.TickRoute();
            Check(plugin.npcContributions[0].rewardEvidence == NpcRewardEvidence.Uncertain && !plugin.Delivery.published,
                "foreign native return cannot publish");
        }

        private static void NativePickupGate(bool client)
        {
            EtgMultiplayerPlugin plugin = Fresh(client, 3);
            PickupObject pickup = plugin.origin.pickup;
            bool handled = true;
            plugin.HandleNpcRewardGrounded(pickup, plugin.origin.debris, ref handled);
            Check(handled && plugin.npcRewardDeliveries.Values.Count == 0, "already-handled landing does not enter provenance route");
            bool blocked = true;
            plugin.NpcRewardPickupGate(new Gun(), ref blocked);
            Check(blocked, "unrelated pickup gate preserves incoming blocked flag");
            plugin.QueueNpcRewardDelivery(new NpcRewardOrigin { pickup = pickup });
            Check(plugin.npcRewardDeliveries.Values.Count == 0, "another origin carrying the same pickup cannot queue it");

            plugin.Ground();
            NpcRewardDelivery delivery = plugin.Delivery;
            plugin.Ground(pickup, new DebrisObject { pickup = pickup });
            Check(ReferenceEquals(plugin.Delivery, delivery) && ReferenceEquals(delivery.grounded, plugin.origin.debris),
                "an unrelated debris with the same pickup cannot replace its landing");
            plugin.CommitNpcRewardPickup(pickup);
            Check(plugin.Blocked(pickup) && ReferenceEquals(plugin.Delivery, delivery)
                && ReferenceEquals(plugin.npcRewardOrigins[pickup], plugin.origin), "unpublished commit cannot retire the record or its origin");

            // Exercise the fallback gate on its own: no trade object overrides its answer.
            NetPickup entry = new NetPickup { pickup = pickup, netId = 101 };
            delivery.entry = entry; delivery.published = true;
            int key = pickup.GetInstanceID();
            Check(plugin.Blocked(pickup), "publication without a registered entry is not permission");
            plugin.netPickupsByObject[key] = new NetPickup { pickup = pickup, netId = entry.netId };
            Check(plugin.Blocked(pickup), "equal pickup and network IDs do not replace the exact registered entry");
            plugin.netPickupsByObject[key] = entry;
            Check(plugin.Blocked(pickup) == client, "only the authoritative endpoint admits the exact registered entry");
            plugin.origin.generation++;
            Check(plugin.Blocked(pickup), "the exact registered entry cannot revive a stale origin");
            plugin.origin.generation--;

            plugin.CommitNpcRewardPickup(pickup);
            Check(plugin.npcRewardDeliveries.Values.Count == 0 && !plugin.npcRewardOrigins.ContainsKey(pickup),
                "commit retires the published delivery and its origin together");
            pickup.flags |= 1;
            plugin.Ground(pickup, new DebrisObject { pickup = pickup });
            Check((client ? plugin.sends == 1 : plugin.owned == 1) && plugin.grants == 0,
                "dropping the committed object uses the ordinary owned path exactly once");
        }

        private static void ResetInsideTick(bool client)
        {
            EtgMultiplayerPlugin plugin = Fresh(client, 3);
            plugin.Ground(); plugin.ReturnReward();
            NpcRewardDelivery old = plugin.Delivery;
            NpcRewardOrigin next = new NpcRewardOrigin { plugin = plugin, epoch = plugin.sessionEpoch,
                floor = 1, owner = plugin.origin.owner, player = plugin.player, operation = Guid.NewGuid(), pickup = new Gun() };
            int callbacks = 0;
            NpcRewardDelivery replacement = null;
            plugin.captureCallback = delegate {
                callbacks++;
                plugin.captureCallback = null;
                plugin.ResetNpcRewardDelivery();
                plugin.npcRewardOrigins.Clear();
                next.generation = ++plugin.npcRewardOriginGeneration;
                plugin.npcRewardOrigins.Add(next.pickup, next);
                plugin.QueueNpcRewardDelivery(next);
                replacement = plugin.DeliveryFor(next.pickup);
                replacement.retryAt = -1f;
            };
            plugin.TickRoute();
            Check(callbacks == 1 && !old.published && plugin.npcTradeRewards.Count == 0,
                "reset during traversal cannot publish the stale native return");
            Check(plugin.npcRewardDeliveries.Values.Count == 1 && ReferenceEquals(plugin.DeliveryFor(next.pickup), replacement)
                && replacement.retryAt == -1f, "current pass does not visit a replacement queued inside its callback");
            plugin.TickRoute();
            Check(replacement.retryAt > Time.unscaledTime && !replacement.published && plugin.Blocked(next.pickup),
                "next pass visits the replacement but cannot grant the unpublished object");
            plugin.ResetNpcRewardDelivery();
            Check(plugin.npcRewardDeliveries.Values.Count == 0 && ReferenceEquals(plugin.npcRewardOrigins[next.pickup], next)
                && plugin.Blocked(next.pickup), "delivery reset clears only its ledger and cannot admit a surviving origin");
        }

        private static void RecoveryAndDeferredDrop(bool client)
        {
            EtgMultiplayerPlugin plugin = Fresh(client, 3); plugin.Publish();
            NetPickup entry = plugin.Delivery.entry;
            plugin.ResetNpcTradeRuntime(); plugin.TickRoute();
            Check(ReferenceEquals(plugin.Delivery.entry, entry), "REGRESSION989 published delivery survives runtime reset without re-registration");
            plugin.TickTransactions();
            Check(ReferenceEquals(plugin.Runtime.native, plugin.Delivery) && ReferenceEquals(plugin.Runtime.pickup, plugin.origin.pickup)
                && plugin.recoveryCreations == 0, "actual retry rebinds surviving published original");
            Check(plugin.RequestClaim(plugin.origin.pickup), "rebound original still admits claim");
            plugin.TickTransactions(); plugin.TickTransactions();
            Check(plugin.grants == 1, "rebound original acquired once");

            plugin = Fresh(client, 3); plugin.Publish();
            byte[] journal = NpcTradeCodec.Encode(plugin.npcTrades);
            plugin.ResetNpcTradeRuntime(); plugin.ResetNpcRewardDelivery(); plugin.npcRewardOrigins.Clear();
            plugin.npcContributions.Clear(); plugin.pendingLocalDrops.Clear(); plugin.npcTrades.Clear();
            plugin.npcTrades.AddRange(NpcTradeCodec.Decode(journal));
            plugin.TickTransactions();
            PickupObject recovered = plugin.Runtime.pickup;
            Check(recovered != null && !ReferenceEquals(recovered, plugin.origin.pickup) && plugin.Runtime.native == null
                && plugin.recoveryCreations == 1, "actual retry materializes fixed result without native delivery");
            plugin.Ground(recovered, plugin.Runtime.debris);
            Check(plugin.npcRewardDeliveries.Values.Count == 0 && plugin.Runtime.native == null,
                "recovery landing does not invent native provenance");
            Check(plugin.RequestClaim(recovered), "recovery item still requests claim");
            plugin.TickTransactions(); plugin.TickTransactions(); plugin.TickTransactions();
            Check(plugin.grants == 1 && plugin.recoveryCreations == 1, "recovery claim consumes one fixed result");

            plugin = Fresh(client, 3); plugin.Publish(); plugin.RequestClaim(plugin.origin.pickup); plugin.TickTransactions();
            EtgMultiplayerPlugin target = plugin;
            plugin.acquiredCallback = delegate { target.writeOk = false; };
            plugin.TickTransactions();
            Check(plugin.grants == 1 && plugin.Trade.localClaim == NpcTradeLocalClaim.Applied && !plugin.Runtime.durable,
                "claim applied before failed durable write is retained");
            DebrisObject exported = new DebrisObject { pickup = plugin.origin.pickup };
            plugin.Ground(plugin.origin.pickup, exported);
            Check(plugin.npcTradeDeferredExports.ContainsKey(plugin.origin.pickup)
                && ReferenceEquals(plugin.Delivery.grounded, plugin.origin.debris) && plugin.owned == 0 && plugin.sends == 0,
                "post-claim pending export does not overwrite original native landing");
            plugin.writeOk = true; plugin.acquiredCallback = null; plugin.TickTransactions();
            Check(plugin.grants == 1 && plugin.npcTradeDeferredExports.Count == 0 && plugin.npcRewardDeliveries.Values.Count == 0
                && (client ? plugin.sends == 1 : plugin.owned == 1), "durable claim retry releases one ordinary export");
        }

        public static int Main()
        {
            Run("W11 receipt policy", ReceiptPolicyContracts);
            Console.WriteLine("BOUNDARIES Unity/admission/payment context/inventory acquisition/equipment field codec/storage/host transport are simulated; product routing, receipt, retry and claim consumers execute.");
            foreach (bool client in new bool[] { false, true })
            {
                foreach (byte kind in new byte[] { 1, 2, 3 })
                {
                    bool selectedClient = client; byte selectedKind = kind;
                    string context = " client=" + selectedClient + " kind=" + selectedKind;
                    Run("successful-route" + context, delegate { SuccessfulRoute(selectedClient, selectedKind); });
                    Run("ground-before-binding" + context, delegate { LandingOrder(selectedClient, selectedKind, false); });
                    Run("binding-before-ground" + context, delegate { LandingOrder(selectedClient, selectedKind, true); });
                }
                bool endpoint = client;
                Run("invalid-evidence", delegate { InvalidEvidence(endpoint); });
                Run("legitimate-retries", delegate { LegitimateRetries(endpoint); });
                Run("native-pickup-gate", delegate { NativePickupGate(endpoint); });
                Run("reset-inside-tick", delegate { ResetInsideTick(endpoint); });
                Run("recovery-and-export", delegate { RecoveryAndDeferredDrop(endpoint); });
            }
            Console.WriteLine("NPC-DELIVERY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
