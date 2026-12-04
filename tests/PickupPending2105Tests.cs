using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector2 { public float x, y; public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; } }
    public struct Vector3 { public static Vector2 zero { get { return new Vector2(); } } }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public class GameObject
    {
        public bool active;
        public void SetActive(bool value) { active = value; }
        public static GameObject FindGameObjectWithTag(string tag) { return null; }
        public T GetComponent<T>() where T : class { return null; }
    }
}
namespace Dungeonator
{
    public enum CellType { FLOOR, PIT }
    public class Cell { public CellType type; public bool fallingPrevented; }
    public class DungeonData
    {
        private readonly Cell cell = new Cell();
        public Cell this[int horizontal, int vertical] { get { return cell; } }
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return horizontal >= 0 && vertical >= 0; }
    }
    public class Dungeon { public readonly DungeonData data = new DungeonData(); }
}
public partial class PickupObject { public int id; public bool destroyed, reclaimed; public Vector2 transformPosition; public Transform transform { get { return new Transform { position = transformPosition }; } } }
public class Transform { public Vector2 position; }
public partial class Gun : PickupObject { public PlayerController CurrentOwner; }
public class PassiveItem : PickupObject { }
public partial class PlayerItem : PickupObject { }
public class HealthPickup : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public class RainbowLootGroup { }
public class RewardPedestal { }
public class MetronomeItem : PickupObject
{
    public void MidGameSerialize(List<object> data) { }
    public void MidGameDeserialize(List<object> data) { }
}
public class SellCellController { public void AttemptSellItem(PickupObject item) { throw new InvalidOperationException(); } }
public partial class DebrisObject
{
    public bool Static;
    public readonly GameObject gameObject = new GameObject();
}
public partial class GunInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public static class ArkController { public static bool IsResettingPlayers; }
public static class HeartDispenser { public static int CurrentHalfHeartsStored; }
public class HealthHaver { public float Health = 0.5f; public float GetCurrentHealthPercentage() { return Health; } }
public partial class PlayerController
{
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly GunInventory inventory = new GunInventory();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    private readonly List<PlayerItem> activeItemList = new List<PlayerItem>();
    public List<PlayerItem> activeItems
    {
        get
        {
#if NATIVE_DROP_ORDER
            WatchNativeActiveLoop();
#endif
            return activeItemList;
        }
    }
}
public partial class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public readonly PlayerController PrimaryPlayer = new PlayerController();
}
public static class PickupObjectDatabase { public static PickupObject GetById(int id) { return new Gun { id = id }; } }

namespace EtgMultiplayer
{
    using PeerHandle = System.Int32;

    internal sealed class CompatPickupWireMap
    {
        internal const int FirstExternal = 32768;
        internal const byte GroundExternalIdFlag = 128, GroundExternalGunLinkFlag = 64;
        internal readonly ulong CatalogStamp = 42;
        internal int ToWirePickupId(int id, bool gun = false) { return id; }
        internal int FromWirePickupId(int id, bool gun = false) { return id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255, MaxPeers = 3;
        private const int MaxInnerPayload = 1164, NpcJailKeyId = 392;
        private const float PeerTimeout = 8f;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted = true, shareKeyConsumed, verboseLogs;
        private bool localDowned, settlementPending, settlementFinalized, ready = true, allowCreation = true;
        private bool persist = true, acquire = true;
        private bool droppingGunSoulIntoPile, CheckpointLocalBlocked, ClientRecoveryBlocked;
        private uint sessionEpoch = 2;
        private int myFloor = 4, hostFloorCounter = 4, createAt = 1, creations, nativeGrants, stateRetries, dirty, logs;
        private long pickupRetractConfirmed, pickupRetractRejected, pickupRetractMissing, pickupRetracted, dropAckKeptLocal, dropRetractsSent;
        private long pickupRetractResends, pickupRetractTimeouts;
        private long localDropsGrounded;
        private int npcShopPurchasing;
        private byte mySlot;
        private Guid participantId = Guid.NewGuid();
        private PeerHandle manualPeer;
        private object hostCheckpointBarrier;
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private readonly GameManager manager = new GameManager();
        private readonly List<byte[]> outbound = new List<byte[]>();
        private readonly List<int> targets = new List<int>();
        private readonly HashSet<int> publishedPickupIds = new HashSet<int>();
        private readonly Dictionary<int, byte[]> sellPickupRemovals = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> baselineRetryAt = new Dictionary<int, float>();
        private sealed class Peer { public int assignedSlot = 1, lastDropOperation, handle; public float lastRx; public Guid participantId; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private sealed class ClientRecoveryJournal { public readonly List<int> grants = new List<int>(); }

        private static EtgMultiplayerPlugin New(bool client = true)
        {
            Time.unscaledTime = 0;
            var endpoint = new EtgMultiplayerPlugin { IsClient = client, hosting = !client, mySlot = (byte)(client ? 1 : 0) };
            endpoint.Activate();
            return endpoint;
        }
        private void Activate() { Instance = this; GameManager.Instance = manager; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { byte[] bytes = new byte[16]; Array.Copy(packet, offset, bytes, 0, 16); return new Guid(bytes); }
        private static byte[] BuildPacket(byte type, int value, Vector2 position)
        {
            byte[] data = new byte[24]; data[4] = type; data[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(value), 0, data, 8, 4);
            return data;
        }
        private void LogBoth(string message) { logs++; }
        private bool PersistClientRecovery() { return persist; }
        private void MarkClientRecoveryDirty() { dirty++; }
        private bool LocalVitalsReady() { return ready; }
        private bool CanCreateEnemyDummies() { return allowCreation; }
        private bool HeartStorageOn() { return true; }
        private static bool ReadShareKey(bool consume) { return false; }
        private PickupObject PrivatePickupToShare() { return null; }
        private static PickupState CapturePickupState(PickupObject pickup) { return Item(); }
        private void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled) { }
        private void TraceNpcRewardOrigin(PickupObject pickup, string phase, DebrisObject debris = null) { }
        private void FlushNpcRewardReceipt(PickupObject pickup) { }
        private void CommitNpcRewardPickup(PickupObject pickup) { }
        private void CommitRainbowChoice(NetPickup entry) { }
        private bool IsPersonalBossDrop(PickupObject pickup, PickupState state) { return false; }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool boss) { throw new InvalidOperationException(); }
        private void RegisterOwnedHostPickup(int id, PickupObject pickup, Guid owner) { throw new InvalidOperationException(); }
        private static void DetachPickupInteraction(PickupObject pickup) { }
        private byte[] WrapRunPacket(byte[] packet) { return packet; }
        private Guid ParticipantForSlot(int slot)
        {
            if (slot == 0) return participantId;
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer.participantId;
            return Guid.Empty;
        }
        private static byte EquipmentKind(PickupObject pickup) { return 1; }
        private static bool LocalGameReclaimed(PickupObject pickup) { return pickup != null && pickup.reclaimed; }
        private static void DestroyGroundPickup(PickupObject pickup, string reason)
        { if (pickup != null && !pickup.reclaimed) pickup.destroyed = true; }
        private void SendTo(byte[] packet, PeerHandle peer) { outbound.Add(packet); targets.Add(peer); }
        private void SendRunPacket(byte[] packet, PeerHandle peer) { SendTo(packet, peer); }
        private void SendPickupOutcomePacket(byte[] packet, Peer peer) { SendRunPacket(packet, peer.handle); }
        private void AlignSharedPickup(NetPickup entry) { }
        private void ShowPublishedPickup(NetPickup entry) { entry.owner = Guid.Empty; }
        private void PublishPickupDefinition(NetPickup entry) { }
        private NetPickup CreateOwnedSharedPickup(int id, PickupState state, Vector2 position, Guid owner)
        {
            creations++;
            if (id < createAt) return null;
            var entry = new NetPickup { netId = id, state = state, pickupObjectId = state.pickupId,
                pickup = new Gun { id = state.pickupId }, position = position, owner = owner };
            netPickupsById.Add(id, entry);
            return entry;
        }
        private NetPickup CreatePedestalPickup(int id, PickupState state, Vector2 position, Guid owner, byte variant, RainbowLootGroup group)
        { return CreateOwnedSharedPickup(id, state, position, owner); }
        private bool DeferSellPickupRemoval(int id, byte[] packet) { return false; }
        private void UnregisterPickup(NetPickup entry, bool keep) { netPickupsById.Remove(entry.netId); }
        private bool TryAcquireSharedEquipment(PickupState state, PickupObject pickup, PlayerController player)
        {
            PickupAcquisition previous;
            if (pickupAcquisitions.TryGetValue(state, out previous) && (previous.attempted || previous.rejected))
            {
                stateRetries++;
                return PickupAcquisitionCurrent(previous) && previous.consumed && PickupAcquisitionOwned(previous);
            }
            if (!acquire) return false;
            nativeGrants++;
            return true;
        }
        private bool TryAcquireWorldConsumable(PickupState state, PickupObject pickup, PlayerController player)
        { return TryAcquireSharedEquipment(state, pickup, player); }
        private void ClearPedestalViews() { }
        private void ClearWorldLootState() { }
        private void ResetNpcRewardOrigins() { }
        private void ResetPersonalLootRunHistory() { }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static PickupState Item() { return new PickupState { pickupId = 15, kind = 1, flags = 1 }; }
        private byte[] Packet(byte type, int id, Guid owner, int floor = 4, float horizontal = 1f)
        {
            byte[] packet = BuildPickupMessage(type, id, Item(), new Vector2(horizontal, 2f), owner, 1);
            packet[5] = (byte)floor;
            return packet;
        }
        private int LastReceipt() { return BitConverter.ToInt32(outbound[outbound.Count - 1], 12); }

        private static void SpawnWait()
        {
            var client = New(); client.createAt = 5;
            for (int id = 1; id <= 6; id++) client.HandlePickupSpawn(client.Packet(MsgPickupSpawn, id, client.participantId));
            client.DrainPendingPickupSpawns();
            Check(client.creations == 4 && client.pendingPickupSpawns.Count == 6, "spawn budget skips no attempt at start");
            client.DrainPendingPickupSpawns();
            Check(client.creations == 6 && client.netPickupsById.ContainsKey(5) && client.netPickupsById.ContainsKey(6), "ready tail passes sleeping head");
            Time.unscaledTime = 0.4f; client.DrainPendingPickupSpawns();
            int before = client.creations;
            Time.unscaledTime = 0.8f; client.DrainPendingPickupSpawns();
            Check(before == 10 && client.creations == before && client.logs == 6, "retry backoff and quiet failure logs");
            Time.unscaledTime = 11f;
            byte[] refreshed = client.Packet(MsgPickupSpawn, 1, client.participantId);
            client.HandlePickupSpawn(refreshed);
            Check(client.pickupSpawnRetryAt[1].until == PickupWaitTtl, "duplicate definition does not renew TTL");
            Time.unscaledTime = 12.5f; client.DrainPendingPickupSpawns();
            Check(client.pendingPickupSpawns.Count == 0 && client.pickupSpawnRetryAt.Count == 0 && client.creations == before, "expiry retires only unmaterialized views");
            client.createAt = 1; client.HandlePickupSpawn(refreshed); client.DrainPendingPickupSpawns();
            Check(client.netPickupsById.ContainsKey(1), "fresh authority snapshot recreates expired view");
            for (int id = 10; id < 523; id++) client.HandlePickupSpawn(client.Packet(MsgPickupSpawn, id, client.participantId));
            refreshed = client.Packet(MsgPickupSpawn, 10, client.participantId, 4, 3);
            client.HandlePickupSpawn(refreshed);
            Check(client.pendingPickupSpawns.Count == PickupSpawnCapacity && ReferenceEquals(client.pendingPickupSpawns[10], refreshed)
                && !client.pendingPickupSpawns.ContainsKey(522), "full views refresh existing without eviction");
            client.ClearPickupState();
            Check(client.pendingPickupSpawns.Count == 0 && client.pickupSpawnRetryAt.Count == 0, "clear retires view timers");
        }

        private static void OutcomeWaitAndFloor()
        {
            var client = New(); client.ready = false;
            byte[] first = client.Packet(MsgPickupRemove, 1, client.participantId);
            PickupObject oldObject = client.CreateOwnedSharedPickup(1, Item(), new Vector2(), client.participantId).pickup;
            client.HandlePickupRemove(first);
            for (int id = 2; id <= 70; id++) client.HandlePickupRemove(client.Packet(MsgPickupRemove, id, client.participantId));
            client.HandlePickupRemove(first);
            Check(client.deferredPickupOutcomes.Count == 64 && client.pickupOutcomeRecovery.Count == 6 && client.pickupOutcomes.Count == 70,
                "hot capacity defers overflow once without discarding authority");
            Time.unscaledTime = 1f; client.DrainDeferredPickupOutcomes(2);
            Check(client.pickupOutcomeWaits == 2 && client.pickupOutcomeRecovery.Peek().Key == 66 && client.nativeGrants == 0,
                "recovering and hot queues both receive budget");
            Time.unscaledTime = 13f; client.DrainDeferredPickupOutcomes(2); client.DrainDeferredPickupOutcomes(2);
            Check(client.deferredPickupOutcomes.Count == 0 && client.pickupOutcomeRecovery.Count == 70 && client.pendingRecoveryPickupAcks.Count == 0,
                "TTL moves blocked wins without falsely acknowledging them");
            client.ClearPickupState(); client.myFloor++;
            Check(client.deferredPickupOutcomes.Count == 0 && client.pickupOutcomeRecovery.Count == 70 && oldObject.destroyed,
                "floor clears visuals but retains all entitlements");
            client.ready = true;
            for (int frame = 0; frame < 35; frame++) { Time.unscaledTime += 1f; client.DrainDeferredPickupOutcomes(2); }
            Check(client.nativeGrants == 70 && client.completedPickupGrants.Count == 70 && client.pickupOutcomeRecovery.Count == 0 && client.outbound.Count == 0,
                "recovery drains each win once without redelivery or premature ACK");
            var journal = new ClientRecoveryJournal(); journal.grants.AddRange(client.completedPickupGrants);
            client.AcknowledgeDurablePickupGrants(journal);
            client.HandlePickupRemove(first); client.DrainDeferredPickupOutcomes(2);
            Check(client.outbound.Count == 71 && client.pendingRecoveryPickupAcks.Count == 0 && client.pickupOutcomes.Count == 0 && client.nativeGrants == 70,
                "durable ACK and completed duplicate never grant twice");
            client.ResetPickupSession();
            Check(client.pickupOutcomes.Count == 0 && client.completedPickupGrants.Count == 0 && client.pendingRecoveryPickupAcks.Count == 0,
                "new session clears terminal state");
        }

        private static void SettlingReceipt()
        {
            var client = New();
            for (int id = 1; id <= 2; id++) client.HandlePickupRemove(client.Packet(MsgPickupRemove, id, client.participantId));
            var player = client.manager.PrimaryPlayer;
            var owned = new Gun { id = 15 };
            player.inventory.AllGuns.Add(owned);
            foreach (int id in new[] {1, 2})
            {
                PickupState state = client.pickupOutcomes[id].state;
                client.pickupAcquisitions.Add(state, new PickupAcquisition { state = state, plugin = client,
                    player = player, inventory = player.inventory, dungeon = client.manager.Dungeon, epoch = client.sessionEpoch,
                    floor = client.myFloor, attempted = true, consumed = id == 1, inserted = id == 1, acquired = id == 1 ? owned : null });
            }
            client.ClearPickupState(); client.myFloor++; client.manager.Dungeon = new Dungeon();
            Time.unscaledTime = 1; client.DrainDeferredPickupOutcomes(2);
            Check(client.completedPickupGrants.Contains(1) && client.stateRetries == 2 && client.nativeGrants == 0,
                "only settled native receipt is rebound to new scene");
            Check(!client.completedPickupGrants.Contains(2) && client.pickupOutcomeRecovery.Count == 1
                && client.pickupAcquisitions.Count == 1 && client.pickupAcquisitions.ContainsKey(client.pickupOutcomes[2].state),
                "unknown attempted native result is not replayed or acknowledged");
        }

        private static void RejectedOutcomes()
        {
            var host = New(false);
            var client = New();
            var peer = new Peer { handle = 9, participantId = client.participantId };
            host.peers.Add(peer.handle, peer);
            var rejected = client.CreateOwnedSharedPickup(1, Item(), new Vector2(), client.participantId).pickup;
            var owned = (Gun)client.CreateOwnedSharedPickup(2, Item(), new Vector2(), client.participantId).pickup;
            client.manager.PrimaryPlayer.inventory.AllGuns.Add(owned);
            for (int id = 1; id <= 2; id++)
            {
                host.Activate();
                HasCapacityAndCommit(host, peer);
                client.Activate();
                client.HandlePickupRemove(host.outbound[id - 1]);
                var state = client.pickupOutcomes[id].state;
                client.pickupAcquisitions.Add(state, new PickupAcquisition { state = state,
                    attempted = id == 1, rejected = true });
            }
            Time.unscaledTime = 1f;
            client.DrainDeferredPickupOutcomes(2);
            Check(client.completedPickupGrants.Count == 2 && client.deferredPickupOutcomes.Count == 0
                && client.pickupOutcomeRecovery.Count == 0 && client.pickupAcquisitions.Count == 0,
                "known rejections settle instead of blocking the client checkpoint");
            Check(rejected.destroyed && !owned.destroyed && client.nativeGrants == 0,
                "rejected ground copy retires while already owned equipment is untouched");
            Check(client.pendingRecoveryPickupAcks.Count == 2 && client.outbound.Count == 0 && client.dirty == 2,
                "terminal rejection queues ACK without bypassing recovery durability");
            var journal = new ClientRecoveryJournal();
            journal.grants.AddRange(client.completedPickupGrants);
            client.AcknowledgeDurablePickupGrants(journal);
            host.Activate();
            foreach (byte[] packet in client.outbound) host.HandlePickupAck(packet, peer.handle);
            Check(client.pickupOutcomes.Count == 0 && client.outbound.Count == 2
                && host.pickupOutcomes[1].acknowledged.Contains(client.participantId)
                && host.pickupOutcomes[2].acknowledged.Contains(client.participantId),
                "durable rejection ACK releases the host outcome wait");
            client.Activate(); client.ClearPickupState(); client.myFloor++;
            client.HandlePickupRemove(host.outbound[0]); client.DrainDeferredPickupOutcomes(2);
            Check(client.outbound.Count == 3 && client.pickupOutcomes.Count == 0 && client.nativeGrants == 0,
                "settled rejection across floors resends ACK without a grant");
        }

        private static void DropWaitAndReconnect()
        {
            var host = New(false);
            var client = New(); client.manualPeer = 11;
            host.peers.Add(8, new Peer { participantId = client.participantId });
            for (int id = 1; id <= 6; id++)
                client.pendingDrops.Add(id, new PendingDrop { state = Item(), durable = true,
                    packet = client.Packet(MsgPickupDrop, id, client.participantId), escrow = new LocalDrop { pickup = new Gun(), debris = new DebrisObject() } });
            Time.unscaledTime = 0.4f; client.TickPendingDrops();
            Check(client.outbound.Count == 4, "drop budget four");
            client.TickPendingDrops();
            Check(client.outbound.Count == 6 && BitConverter.ToInt32(client.outbound[5], 8) == 6, "drop cursor reaches tail");
            byte[] request = client.outbound[0];
            host.Activate(); host.HandlePickupDrop(request, 8);
            int firstReceipt = host.LastReceipt();
            Check(firstReceipt > 0 && host.creations == 1, "host commits drop and stalled ACK leaves escrow");
            for (int id = 30; id <= 512; id++)
            {
                host.netPickupsById.Clear();
                host.HandlePickupDrop(host.Packet(MsgPickupDrop, id, client.participantId), 8);
            }
            Check(host.dropReceiptWindows.Count == 1 && host.dropReceiptWindows[client.participantId].highest == 512,
                "host reaches edge of one stable identity window");
            client.Activate(); Time.unscaledTime = 13f; client.TickPendingDrops(); client.TickPendingDrops();
            int sent = client.outbound.Count;
            Time.unscaledTime = 14f; client.TickPendingDrops();
            PickupObject escrow = client.pendingDrops[1].escrow.pickup;
            Check(client.outbound.Count == sent && !escrow.destroyed && !client.pendingDrops[1].escrow.debris.gameObject.active, "TTL slows retries, never restores unknown escrow");
            client.ClearPickupState(); client.myFloor++; client.manualPeer = 17;
            host.Activate(); host.peers.Remove(8); host.peers.Add(9, new Peer { participantId = client.participantId });
            host.hostFloorCounter++;
            client.Activate(); Time.unscaledTime = 17.1f; client.TickPendingDrops();
            Check(client.targets[client.targets.Count - 1] == 17 && client.pendingDrops.ContainsKey(1), "cold escrow retries through current link after floor clear");
            host.Activate(); int creates = host.creations;
            host.HandlePickupDrop(request, 9);
            Check(host.LastReceipt() == firstReceipt && host.creations == creates && host.targets[host.targets.Count - 1] == 9,
                "late retry at the window edge returns the original success across reconnect");
            byte[] positive = host.outbound[host.outbound.Count - 1];
            client.Activate(); client.HandlePickupDropAck(positive); client.HandlePickupDropAck(positive);
            Check(escrow.destroyed && !client.pendingDrops.ContainsKey(1) && client.dirty == 1 && client.nativeGrants == 0,
                "late success destroys escrow once with no reconstructed copy");
            byte[] rejection = BuildPickupControl(MsgPickupDropAck, 2);
            client.HandlePickupDropAck(rejection); client.ready = false;
            Time.unscaledTime = 30f; client.TickPendingDrops(); client.TickPendingDrops();
            Check(client.pendingDrops.ContainsKey(2) && client.nativeGrants == 0, "definitive rejection waits for ready inventory");
            client.ready = true; Time.unscaledTime = 35f; client.TickPendingDrops(); client.TickPendingDrops();
            Check(!client.pendingDrops.ContainsKey(2) && client.nativeGrants == 1, "definitive rejection recovers once");
        }

        private static void Allocation()
        {
            var client = New();
            for (int id = 1; id <= 32; id++)
            {
                client.HandlePickupSpawn(client.Packet(MsgPickupSpawn, id, client.participantId));
                client.pickupSpawnRetryAt[id] = new PickupWait { due = 5f, until = 12f };
                client.baselineRetryAt.Add(id, 5f);
                client.pendingDrops.Add(id, new PendingDrop { retryAt = 5f, retryUntil = 12f });
            }
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            for (int index = 0; index < 64; index++)
            {
                client.DrainPendingPickupSpawns();
                client.DrainPendingPickupSpawnsBaseline();
                client.TickPendingDrops();
            }
            const int loops = 4096;
            long before = allocated();
            for (int index = 0; index < loops; index++) client.DrainPendingPickupSpawnsBaseline();
            long legacy = allocated() - before;
            before = allocated();
            for (int index = 0; index < loops; index++) client.DrainPendingPickupSpawns();
            long candidate = allocated() - before;
            before = allocated();
            for (int index = 0; index < loops; index++) client.TickPendingDrops();
            long drops = allocated() - before;
            Check(legacy > 0 && candidate == 0 && client.creations == 0 && client.pendingPickupSpawns.Count == 32, "sleeping drain allocation control");
            Check(drops == 0 && client.outbound.Count == 0 && client.pendingDrops.Count == 32, "sleeping escrow scan allocation control");
            Console.WriteLine("PICKUP_2105_ALLOC drains={0} sleeping=32 baselineBytes={1} candidateBytes={2} escrowBytes={3}", loops, legacy, candidate, drops);
        }

        private static void RetractDuplicates()
        {
            var host = New(false);
            var client = New();
            host.peers.Add(9, new Peer { participantId = client.participantId });
            byte[] drop = client.Packet(MsgPickupDrop, 1, client.participantId);
            var reclaimed = new Gun { reclaimed = true };
            client.pendingDrops.Add(1, new PendingDrop { state = Item(), durable = true, packet = drop,
                escrow = new LocalDrop { pickup = reclaimed } });
            host.Activate(); host.HandlePickupDrop(drop, 9);
            byte[] receipt = host.outbound[0]; int netId = host.LastReceipt();
            client.Activate(); client.HandlePickupDropAck(receipt); client.HandlePickupDropAck(receipt);
            Check(client.outbound.Count == 1 && client.pendingDrops[1].retractAttempts == 1, "duplicate ACK does not restart retract budget");
            host.Activate(); host.HandlePickupRetract(client.outbound[0], 9); host.HandlePickupDrop(drop, 9);
            Check(netId > 0 && host.LastReceipt() == netId && host.creations == 1 && host.netPickupsById.Count == 0,
                "late duplicate drop after retraction cannot recreate host phantom");
            client.Activate(); Time.unscaledTime = 1f; client.TickPendingDropRetracts();
            client.HandlePickupRemove(client.Packet(MsgPickupRemove, netId, Guid.Empty));
            Check(!client.pendingDrops.ContainsKey(1) && !reclaimed.destroyed && client.pickupRetractResends == 1,
                "terminal retires retract while preserving locally reclaimed item");
        }

        private static void ReceiptFlood()
        {
            var host = New(false);
            var identity = Guid.NewGuid();
            host.peers.Add(1, new Peer { participantId = identity });
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 1, identity), 1);
            Check(host.LastReceipt() > 0, "original positive receipt exists before receipt flood");
            for (int operation = 2; operation <= 2049; operation++)
                host.HandlePickupDrop(host.Packet(MsgPickupDrop, operation, identity, 3), 1);
            DropReceiptWindow window = host.dropReceiptWindows[identity];
            int stored = 0, result;
            for (int operation = 1; operation <= 2049; operation++)
                if (window.TryGet(operation, out result) && result == 0) stored++;
            Check(stored == 512 && host.outbound.Count == 2049 && host.creations == 1
                && host.dropReceiptWindows.Count == 1, "2048 rejects leave exactly 512 receipt slots and no new objects");
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 1, identity), 1);
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 2, identity), 1);
            Check(host.outbound.Count == 2049 && host.creations == 1, "stale success and stale rejection neither recreate nor emit false rejection");
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 1600, identity), 1);
            Check(host.outbound.Count == 2050 && host.LastReceipt() == 0 && host.creations == 1, "windowed rejection stays negative even after inputs become valid");
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 2052, identity), 1);
            int newer = host.LastReceipt();
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 2051, identity), 1);
            int older = host.LastReceipt();
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 2051, identity), 1);
            Check(newer > 0 && older > newer && host.LastReceipt() == older && host.creations == 3, "unseen in-window reorder commits once");
            for (int index = 1; index < DropReceiptPeerCapacity; index++)
            {
                host.peers[1] = new Peer { participantId = Guid.NewGuid() };
                host.HandlePickupDrop(host.Packet(MsgPickupDrop, 1, host.peers[1].participantId, 3), 1);
            }
            var additional = Guid.NewGuid(); host.peers[1] = new Peer { participantId = additional };
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 1, additional), 1);
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 1, additional), 1);
            Check(host.dropReceiptWindows.Count == 64 && host.LastReceipt() == 0 && host.creations == 3,
                "identity limit permanently refuses new producer rather than evicting old identity");
            Console.WriteLine("PICKUP_2105_RECEIPTS rejected=2048 retained={0} createsDuringRejects=0 identityLimit={1}", stored, host.dropReceiptWindows.Count);
        }

        private static void OutcomeCapacity()
        {
            var host = New(false);
            var client = New(); client.ready = false;
            var peer = new Peer { participantId = client.participantId, handle = 8 };
            host.peers.Add(8, peer); host.participants.Add(peer.participantId, peer);
            host.Activate();
            for (int index = 0; index < 1024; index++)
            {
                if (!HasCapacityAndCommit(host, peer)) break;
            }
            Check(host.pickupOutcomes.Count == 1024 && host.netPickupsById.Count == 0 && !host.HasHostPickupCapacity(),
                "1024 shared wins consume producer slots until durable ACK");
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 1, client.participantId), 8);
            Check(host.LastReceipt() == 0 && host.creations == 1024, "full authoritative result ledger rejects ordinary drop before creation");
            host.peers.Remove(8);
            Check(!host.HasHostPickupCapacity(), "disconnection does not forfeit reserved winner's unacknowledged benefits");
            host.peers.Add(9, peer);
            client.Activate();
            for (int index = 0; index < 1024; index++) client.HandlePickupRemove(host.outbound[index]);
            PickupObject extraCopy = client.CreateOwnedSharedPickup(1025, Item(), new Vector2(), client.participantId).pickup;
            byte[] extraTerminal = client.Packet(MsgPickupRemove, 1025, client.participantId);
            client.HandlePickupRemove(extraTerminal);
            Time.unscaledTime = 13f; client.DrainDeferredPickupOutcomes(2); client.ClearPickupState(); client.myFloor++;
            Check(client.pickupOutcomeRecovery.Count == 1024 && client.outbound.Count == 0 && !client.pickupOutcomes.ContainsKey(1025)
                && extraCopy.destroyed, "overflow stays with authority while floor clear retains exactly 1024 cold wins");
            client.ready = true;
            for (int frame = 0; frame < 512; frame++) { Time.unscaledTime += 1f; client.DrainDeferredPickupOutcomes(2); }
            client.HandlePickupRemove(extraTerminal);
            Check(client.nativeGrants == 1024 && client.pickupOutcomes.Count == 1024 && client.outbound.Count == 0
                && client.pendingRecoveryPickupAcks.Count == 1024, "materialized wins hold slots until persisted and receive no early ACK");
            var journal = new ClientRecoveryJournal(); journal.grants.AddRange(client.completedPickupGrants);
            client.AcknowledgeDurablePickupGrants(journal);
            Check(client.pickupOutcomes.Count == 0 && client.outbound.Count == 1024, "durable journal releases all cold slots and ACKs all wins");
            host.Activate();
            host.peers.Add(10, new Peer { assignedSlot = 2, participantId = Guid.NewGuid() });
            host.HandlePickupAck(client.outbound[0], 10);
            Check(!host.HasHostPickupCapacity(), "unrelated participant ACK cannot evict the retained winner outcome");
            host.peers.Remove(10);
            host.HandlePickupAck(client.outbound[0], 9);
            Check(HasCapacityAndCommit(host, peer) && host.pickupOutcomes.Count == 1024,
                "one authenticated durable ACK allows one new host commit without evicting unfinished results");
            host.HandlePickupDrop(host.Packet(MsgPickupDrop, 1, client.participantId), 9);
            Check(host.LastReceipt() == 0 && host.creations == 1025, "retry of capacity rejection never becomes a fresh drop");
            client.Activate(); client.HandlePickupRemove(host.outbound[host.outbound.Count - 2]);
            Time.unscaledTime += 1f; client.DrainDeferredPickupOutcomes(2);
            Check(client.nativeGrants == 1025 && client.completedPickupGrants.Count == 1025, "new authoritative retry is granted once after recovery space opens");
            Console.WriteLine("PICKUP_2105_OUTCOMES cold=1024 nativeGrants={0} firstDurableAcks={1} authorityRetained={2}",
                client.nativeGrants, client.outbound.Count, host.pickupOutcomes.Count);
        }

        private static bool HasCapacityAndCommit(EtgMultiplayerPlugin host, Peer peer)
        {
            if (!host.HasHostPickupCapacity()) return false;
            NetPickup entry = host.CreateOwnedSharedPickup(host.nextPickupNetId++, Item(), new Vector2(), peer.participantId);
            host.CommitHostPickup(entry, (byte)peer.assignedSlot);
            return true;
        }

        private static void EscrowCapacity()
        {
            var client = New();
            var pickup = new Gun { CurrentOwner = client.manager.PrimaryPlayer };
            for (int index = 1; index < 256; index++) client.pendingDrops.Add(index, new PendingDrop());
            client.nextDropId = 256;
            Check(EquipmentDropAllowedPrefix(pickup), "native drop admits operation 256");
            var last = new LocalDrop { pickup = pickup, debris = new DebrisObject(), epoch = client.sessionEpoch, floor = client.myFloor };
            last.debris.gameObject.active = true;
            client.pendingLocalDrops.Add(256, last);
            HeartDispenser.CurrentHalfHeartsStored = 2;
            Check(EquipmentDropAllowedPrefix(pickup) && !client.CanAdmitLocalPickupDrop()
                && !HeartStorageWithdrawCapacityPrefix(pickup.CurrentOwner), "one grounded reservation blocks sharing and heart withdrawal, not native equipment drops");
            client.GroundedLocalDrop(256, last);
            Check(client.pendingDrops.Count == 256 && client.outbound.Count == 1 && !last.debris.gameObject.active
                && client.pendingDrops[256].durable, "slot 256 promotes to durable non-retract escrow and sends once");
            var overflow = new LocalDrop { pickup = new Gun(), debris = new DebrisObject(), epoch = client.sessionEpoch, floor = client.myFloor };
            overflow.debris.gameObject.active = true;
            client.pendingLocalDrops.Add(257, overflow); client.GroundedLocalDrop(257, overflow);
            Check(overflow.debris.gameObject.active && !overflow.pickup.destroyed && client.pendingDrops.Count == 256
                && client.outbound.Count == 1, "oversubscribed native fallback keeps original live and never sends");
            byte[] ack = BuildPickupControl(MsgPickupDropAck, 256);
            Array.Copy(BitConverter.GetBytes(999), 0, ack, 12, 4);
            client.HandlePickupDropAck(ack);
            Check(client.pendingDrops.Count == 255 && EquipmentDropAllowedPrefix(pickup), "real receipt releases escrow capacity for the next drop");
            client.pendingDrops.Clear(); client.pendingDrops.Add(1, new PendingDrop()); client.nextDropId = 512;
            Check(client.CanAdmitLocalPickupDrop(), "oldest unresolved may stay one inside window edge");
            client.nextDropId++;
            Check(!client.CanAdmitLocalPickupDrop(), "sparse operation IDs stop at same window edge even with only one pending drop");
            Console.WriteLine("PICKUP_2105_ESCROW populated=256 overflowSent=0 afterAck=255 window={0}", DropReceiptWindowSize);
        }

        public static int Main()
        {
            SpawnWait(); OutcomeWaitAndFloor(); SettlingReceipt(); RejectedOutcomes(); DropWaitAndReconnect(); RetractDuplicates(); Allocation();
            ReceiptFlood(); OutcomeCapacity(); EscrowCapacity();
#if NATIVE_DROP_ORDER
            NativeDropOrder();
#endif
            Console.WriteLine("PICKUP_2105 checks={0} failures={1} nativeUnityExecution=false", checks, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
