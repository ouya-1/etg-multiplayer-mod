using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public partial class Object
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public bool destroyed;
        public int GetInstanceID() { return instanceId; }
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second)
        { return (!first && !second) || ReferenceEquals(first, second); }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return instanceId; }
        public static void Destroy(Object value)
        {
            if (!value) return;
            value.destroyed = true;
            GameObject root = value as GameObject;
            if (ReferenceEquals(root, null)) return;
            foreach (Component component in root.components) component.destroyed = true;
            foreach (Transform child in root.transform.children) Destroy(child.gameObject);
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public IntVector2 ToIntVector2(VectorConversions conversion)
        { return new IntVector2 { x = (int)Math.Floor(x), y = (int)Math.Floor(y) }; }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 Lerp(Vector2 first, Vector2 second, float amount) { return new Vector2(first.x + (second.x - first.x) * amount, first.y + (second.y - first.y) * amount); }
    }
    public partial struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public RoomHandler GetAbsoluteRoom()
        { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(((Vector2)this).ToIntVector2(VectorConversions.Floor)); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static Vector3 operator -(Vector3 first, Vector3 second) { return new Vector3(first.x - second.x, first.y - second.y, first.z - second.z); }
        public static Vector3 Lerp(Vector3 first, Vector3 second, float amount)
        { return new Vector3(first.x + (second.x - first.x) * amount, first.y + (second.y - first.y) * amount, first.z + (second.z - first.z) * amount); }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 localPosition, localScale = Vector3.one;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 position
        {
            get { return parent == null ? localPosition : parent.position + localPosition; }
            set { localPosition = parent == null ? value : value - parent.position; }
        }
    }
    public class GameObject : Object
    {
        public static GameObject sellObject;
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public bool activeInHierarchy = true;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public void SetActive(bool value) { activeInHierarchy = value; }
        public T Add<T>() where T : Component, new()
        { T value = new T { gameObject = this }; components.Add(value); return value; }
        public T GetComponent<T>() where T : class
        { foreach (Component value in components) if (value is T) return value as T; return null; }
        public static GameObject FindGameObjectWithTag(string tag) { return sellObject; }
    }
    public partial class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class
        {
            T own = GetComponent<T>();
            if (own != null) return own;
            foreach (Transform child in transform.children)
            { T value = child.gameObject.GetComponent<T>(); if (value != null) return value; }
            return null;
        }
        public T GetComponentInParent<T>() where T : class
        {
            for (Transform current = transform; current != null; current = current.parent)
            { T value = current.gameObject.GetComponent<T>(); if (value != null) return value; }
            return null;
        }
    }
    public struct Bounds { public Vector3 extents; }
    public static class Mathf
    {
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float MoveTowards(float current, float target, float distance) { return current > target ? Math.Max(target, current - distance) : Math.Min(target, current + distance); }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
}
namespace Dungeonator
{
    public enum CellType { FLOOR, PIT, WALL }
    public sealed class CellData { public CellType type; public bool fallingPrevented; }
    public sealed partial class DungeonData
    {
        public readonly CellData cell = new CellData();
        private readonly RoomHandler room = new RoomHandler();
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return horizontal >= 0 && vertical >= 0 && horizontal < 100 && vertical < 100; }
        public bool CheckInBoundsAndValid(IntVector2 position) { return CheckInBoundsAndValid(position.x, position.y); }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return room; }
        public CellData this[int horizontal, int vertical] { get {
#if SELL_PRESENTATION
            return this[new IntVector2(horizontal, vertical)];
#else
            return cell;
#endif
        } }
    }
    public sealed partial class Dungeon { public readonly DungeonData data = new DungeonData(); }
    public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SECRET } }
    public class RoomArea { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
    public class SecretRoomManager { public bool IsOpen; }
    public sealed class RoomHandler
    {
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public bool WasEverSecretRoom;
        public SecretRoomManager secretRoomManager;
        public RoomArea area;
    }
}
public partial struct IntVector2 { public int x, y; }
public enum VectorConversions { Floor }
public interface IPlayerInteractable { }
public class tk2dBaseSprite : Component
{
    public Vector2 WorldCenter { get { return (Vector2)transform.position + new Vector2(0.25f, 0.25f); } }
    public Bounds GetBounds() { return new Bounds { extents = new Vector3(0.25f, 0.25f, 0) }; }
    public void UpdateZDepth() { }
}
public class PickupObject : Component
{
    public enum ItemQuality { COMMON, SPECIAL, EXCLUDED }
    public int PickupObjectId = 38, PurchasePrice = 100;
    public bool CanBeSold = true, IsBeingSold, IgnoredByRat, ClearIgnoredByRatFlagOnPickup;
    public string name = "fixture";
    public ItemQuality quality;
    public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
    public void GetRidOfMinimapIcon() { }
}
public class Gun : PickupObject, IPlayerInteractable { }
public class PassiveItem : PickupObject, IPlayerInteractable { }
public class PlayerItem : PickupObject, IPlayerInteractable { }
public class CurrencyPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { public bool IsRatKey; }
public class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
public class HealthPickup : PickupObject { }
public class DebrisObject : Component
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public void ClearVelocity() { }
    public void ForceReinitializePosition() { }
}
public class SpeculativeRigidbody
{
    public bool ContainsPoint(Vector2 point, int mask, bool collideWithTriggers)
    { return point.x >= 10 && point.x < 13 && point.y >= 10 && point.y < 13; }
    public void Reinitialize() { }
}
public class HealthHaver { public bool IsDead; }
public partial class PlayerController
{
    public bool IsGhost;
    public readonly HealthHaver healthHaver = new HealthHaver();
    public void RemoveBrokenInteractable(IPlayerInteractable target) { }
}
public partial class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly Dungeon Dungeon = new Dungeon();
    public readonly PlayerController PrimaryPlayer = new PlayerController();
}
public partial class TalkDoerLite
{
    public int events;
    public string lastEvent;
    public void SendPlaymakerEvent(string name) { events++; lastEvent = name; }
}
public static class BraveTime { public static float DeltaTime { get { return 0.25f; } } }
public static class GlobalItemIds
{
    public const int MasteryToken_Castle = 467, MasteryToken_Catacombs = 468, MasteryToken_Gungeon = 469,
        MasteryToken_Forge = 470, MasteryToken_Mines = 471;
}
public static class LootEngine
{
    public static int currency, calls;
    public static void SpawnCurrency(Vector2 position, int amount) { currency += amount; calls++; }
}
public static class PickupObjectDatabase
{
    public static readonly Gun template = new Gun();
    public static PickupObject GetById(int id) { return template; }
}
public partial class DungeonPlaceableBehaviour : Component
{
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public partial class SellCellController : DungeonPlaceableBehaviour
{
    public float SellValueModifier = 0.1f;
    public readonly TalkDoerLite SellPitDweller = new TalkDoerLite();
    public bool m_isExploded;
    private int m_thingsSold, m_masteryRoundsSold;
    private bool m_currentlySellingAnItem;
    private readonly List<IEnumerator> coroutines = new List<IEnumerator>();
    public int openings;
    public int Sold { get { return m_thingsSold; } }
    public int Pending { get { return coroutines.Count; } }
    public void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) coroutines.Add(routine); }
#if !SELL_PRESENTATION
    private IEnumerator HandleSellPitOpening() { openings++; yield break; }
#endif
    public void Step()
    {
        foreach (IEnumerator routine in new List<IEnumerator>(coroutines))
            if (!routine.MoveNext()) coroutines.Remove(routine);
    }
    public void Drain() { for (int frame = 0; frame < 32 && coroutines.Count > 0; frame++) Step(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private sealed class PickupState
        {
            public int pickupId = 38;
            public float timeCooldown;
            public int roomCooldown;
            public byte kind = 1, flags = 1;
            public readonly List<object> extra = new List<object>();
        }
        private sealed class Peer
        {
            public int assignedSlot = 1, lastDropOperation, floor = 1;
            public Guid participantId = Guid.NewGuid();
            public uint originBinding = 1;
            public PeerHandle handle;
            public float lastRx;
            public bool hasPos = true;
            public Vector3 netPos = new Vector3(11, 11, 0);
            public float lastPacketTime;
        }
        private sealed class PlayerVitals { public int flags; public Vector2 hitboxOffset; }
        private struct PeerHandle { public int value; }
        private const byte MsgPickupDropAck = 0x56;
        private bool hosting = true, IsClient, sessionStarted = true;
        private bool ClientRecoveryBlocked, CheckpointLocalBlocked, localDowned, settlementPending, settlementFinalized;
        private object hostCheckpointBarrier;
        private int hostFloorCounter = 1, mySlot = 1, nextPickupNetId = 1;
        private readonly Guid participantId = Guid.NewGuid();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private bool HasHostPickupCapacity() { return netPickupsById.Count < 512; }
        private bool IsPendingPersonalLoot(PickupObject pickup) { return false; }
        private bool HeartStorageOn() { return false; }
        private readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
        private int definitions, grants, claims, creations, lastAck, receipts;
        private int shareCommits, shareRequests, lastShareResponse = -1;
        private NetPickup lastCreated;
        private static int checks, failures;
        private bool CanCreateEnemyDummies() {
#if SELL_PRESENTATION
            return sceneReady;
#else
            return true;
#endif
        }
        private static byte EquipmentKind(PickupObject pickup) { return pickup is Gun ? (byte)1 : (byte)2; }
        private Guid ParticipantForSlot(int slot)
        {
            Peer remote;
            return remotePlayers.TryGetValue(slot, out remote) ? remote.participantId : Guid.Empty;
        }
        private static PickupState CapturePickupState(PickupObject pickup)
        { throw new NotSupportedException("No jail source in sell fixture"); }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool bossReward)
        { throw new NotSupportedException("No jail source in sell fixture"); }
#if !SELL_PRESENTATION
        private static PickupState ReadPickupMessage(byte[] packet, out int operation, out Vector2 position)
        {
            operation = BitConverter.ToInt32(packet, 8);
            position = new Vector2(BitConverter.ToSingle(packet, 12), BitConverter.ToSingle(packet, 16));
            return new PickupState();
        }
        private static byte[] BuildPickupControl(byte type, int operation) { return new byte[24]; }
#endif
        private void SendRunPacket(byte[] packet, PeerHandle target) {
            receipts++;
            lastAck = BitConverter.ToInt32(packet, 12);
#if SELL_PRESENTATION
            sent.Add(packet);
#endif
        }
        private void PublishPickupDefinition(NetPickup pickup) { definitions++; }
        private NetPickup CreateOwnedSharedPickup(int id, PickupState state, Vector2 position, Guid owner)
        {
            Gun gun = MakeGun(position, PickupObjectDatabase.template.PurchasePrice);
            gun.CanBeSold = PickupObjectDatabase.template.CanBeSold;
            NetPickup entry = new NetPickup { netId = id, pickupObjectId = state.pickupId, pickup = gun,
                debris = gun.GetComponentInParent<DebrisObject>(), state = state, owner = owner, position = position };
            gun.transform.position += new Vector3(0.5f, 0.5f, 0);
            TrackPickup(entry);
            lastCreated = entry;
            creations++;
            return entry;
        }
        private static void DetachPickupInteraction(PickupObject pickup) { RoomHandler.unassignedInteractableObjects.Remove(pickup as IPlayerInteractable); }
        private void ResetCoinPickupLatch(CurrencyPickup coin) { }
        private void NpcRewardPickupGate(PickupObject pickup, ref bool blocked) { }
        private void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled) { }
        private bool CanCollectWorldConsumable(PickupObject pickup, PlayerController player) { return true; }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player) { grants++; return true; }
        private void CommitHostPickup(NetPickup entry, byte slot) {
#if SELL_PRESENTATION
            entry.claimed = true;
            PickupOutcome outcome = new PickupOutcome { slot = slot, state = entry.state,
                packet = BuildPickupMessage(MsgPickupRemove, entry.netId, entry.state, entry.position, Guid.Empty, slot) };
            pickupOutcomes[entry.netId] = outcome;
            removals++;
            foreach (Peer peer in peers.Values) SendPickupOutcomePacket(outcome.packet, peer);
#endif
        }
        private void SendPickupClaim(NetPickup entry) { claims++; }
        private bool PedestalClaimInReach(int slot, NetPickup entry) { return true; }
        private bool CanUsePickupSharing() { return true; }
        private bool IsCoopDown(int slot) { return false; }
        private bool TryCoopPosition(int slot, out Vector2 position)
        { position = slot == 0 ? new Vector2(11, 11) : (Vector2)remotePlayers[slot].netPos; return true; }
        private void SendPickupShare(NetPickup entry) { shareRequests++; }
        private void SendWorldPacket(byte[] packet, PeerHandle target) {
            lastShareResponse = packet[12];
#if SELL_PRESENTATION
            sent.Add(packet);
#endif
        }
        private void CommitPickupSharing(NetPickup entry)
        { shareCommits++; entry.owner = Guid.Empty; PublishPickupDefinition(entry); }
        private static void Check(bool accepted, string label)
        {
            checks++;
            if (!accepted) { failures++; Console.WriteLine("FAIL " + label); }
        }
        private static Gun MakeGun(Vector2 position, int price)
        {
            GameObject root = new GameObject();
            root.Add<DebrisObject>();
            GameObject child = new GameObject();
            child.transform.parent = root.transform;
            root.transform.children.Add(child.transform);
            Gun gun = child.Add<Gun>();
            child.Add<tk2dBaseSprite>();
            gun.transform.position = position;
            gun.PurchasePrice = price;
            RoomHandler.unassignedInteractableObjects.Add(gun);
            return gun;
        }
        private static byte[] Drop(int operation, Vector2 position)
        {
            byte[] packet = new byte[40];
            Array.Copy(BitConverter.GetBytes((ushort)1), 0, packet, 5, 2);
            Array.Copy(BitConverter.GetBytes(operation), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(position.x), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(position.y), 0, packet, 16, 4);
            return packet;
        }
        private static EtgMultiplayerPlugin NewHost(CellType type, bool protectedPit)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            GameManager.Instance = new GameManager();
            GameManager.Instance.Dungeon.data.cell.type = type;
            GameManager.Instance.Dungeon.data.cell.fallingPrevented = protectedPit;
            Peer peer = new Peer();
            plugin.peers.Add(new PeerHandle(), peer);
            plugin.remotePlayers.Add(1, peer);
            LootEngine.calls = LootEngine.currency = 0;
            RoomHandler.unassignedInteractableObjects.Clear();
            PickupObjectDatabase.template.CanBeSold = true;
            GameObject.sellObject = new GameObject();
            GameObject.sellObject.Add<SellCellController>();
            return plugin;
        }
        private static SellCellController Seller { get { return GameObject.sellObject.GetComponent<SellCellController>(); } }

        public static int Main()
        {
#if SELL_PRESENTATION
            return RunSellPresentation();
#else
            Harmony harmony = new Harmony("etgm.sell-creep-drop.regression");
            InstallSellHook(harmony);
            foreach (CellType type in new[] { CellType.FLOOR, CellType.PIT, CellType.WALL })
            foreach (bool protectedPit in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = NewHost(type, protectedPit);
                byte[] request = Drop(1, new Vector2(11, 11));
                plugin.HandlePickupDrop(request, new PeerHandle());
                bool accepted = type == CellType.FLOOR || (type == CellType.PIT && protectedPit);
                Check((plugin.lastAck > 0) == accepted, "native landing admission " + type + "/" + protectedPit);
                if (plugin.lastAck <= 0)
                {
                    Check(plugin.creations == 0 && Seller.Pending == 0, "illegal ground has no sale " + type);
                    continue;
                }
                NetPickup entry = plugin.lastCreated;
                Check(entry.pickup.IsBeingSold && !entry.debris.gameObject.activeInHierarchy,
                    "remote private drop begins sale while host replica is inactive");
                Check(((Vector2)entry.pickup.transform.position - new Vector2(11, 11)).sqrMagnitude < 0.1f,
                    "host replica alignment preserves seller landing coordinates");
                Check(!plugin.ClaimIsInReach(1, entry), "selling item rejects remote claims in reach");
                entry.owner = plugin.participantId;
                Check(!plugin.FilterEquipmentPickup(entry.pickup, GameManager.Instance.PrimaryPlayer) && plugin.grants == 0,
                    "selling item rejects host acquisition");
                plugin.IsClient = true;
                Check(!plugin.FilterEquipmentPickup(entry.pickup, GameManager.Instance.PrimaryPlayer) && plugin.claims == 0,
                    "selling item rejects client claim emission");
                plugin.IsClient = false;
                plugin.HandlePickupDrop(request, new PeerHandle());
                Check(plugin.creations == 1 && plugin.definitions == 1 && Seller.Pending == 1,
                    "duplicate drop keeps original acknowledgement and one sale");
                Seller.Drain();
                Check(Seller.Sold == 1 && LootEngine.calls == 1 && LootEngine.currency == 10 && entry.pickup == null,
                    "native sale pays once and destroys gun debris hierarchy");
                plugin.HandlePickupDrop(request, new PeerHandle());
                Check(plugin.creations == 1 && plugin.lastAck == entry.netId && LootEngine.calls == 1,
                    "post-sale retry does not recreate or repay weapon");
            }
            EtgMultiplayerPlugin authority = NewHost(CellType.PIT, true);
            Gun clientDrop = MakeGun(new Vector2(11, 11), 100);
            authority.IsClient = true;
            Seller.AttemptSellItem(clientDrop);
            Check(!clientDrop.IsBeingSold && Seller.Pending == 0, "client original cannot independently sell escrow");
            authority.IsClient = false;
            Seller.AttemptSellItem(clientDrop);
            Check(clientDrop.IsBeingSold, "host original keeps native sale path");
            Seller.Drain();
            Check(LootEngine.calls == 1 && clientDrop == null, "host original pays and retires natively");
            authority = NewHost(CellType.PIT, true);
            authority.IsClient = true;
            authority.sessionStarted = false;
            Gun offline = MakeGun(new Vector2(11, 11), 100);
            Seller.AttemptSellItem(offline);
            Seller.Drain();
            Check(offline == null && LootEngine.calls == 1, "offline native sale stays available");
            authority = NewHost(CellType.FLOOR, false);
            authority.HandlePickupDrop(Drop(1, new Vector2(20, 20)), new PeerHandle());
            Check(authority.lastAck > 0 && !authority.lastCreated.pickup.IsBeingSold && Seller.Pending == 0,
                "ordinary floor drop outside sell collider remains collectible");
            authority.lastCreated.owner = authority.participantId;
            authority.FilterEquipmentPickup(authority.lastCreated.pickup, GameManager.Instance.PrimaryPlayer);
            Check(authority.grants == 1, "ordinary drop retains normal acquisition");
            authority = NewHost(CellType.PIT, true);
            PickupObjectDatabase.template.CanBeSold = false;
            authority.HandlePickupDrop(Drop(1, new Vector2(11, 11)), new PeerHandle());
            Check(authority.lastAck > 0 && !authority.lastCreated.pickup.IsBeingSold && Seller.Pending == 0,
                "native unsellable item policy remains authoritative");
            authority = NewHost(CellType.PIT, true);
            Seller.m_isExploded = true;
            authority.HandlePickupDrop(Drop(1, new Vector2(11, 11)), new PeerHandle());
            Check(authority.lastCreated != null && !authority.lastCreated.pickup.IsBeingSold && Seller.Pending == 0,
                "exploded seller does not buy another drop");
            authority = NewHost(CellType.FLOOR, false);
            GameObject.sellObject = null;
            authority.HandlePickupDrop(Drop(1, new Vector2(11, 11)), new PeerHandle());
            Check(authority.lastAck > 0 && authority.definitions == 1, "floor without seller keeps ordinary drop protocol");
            authority = NewHost(CellType.PIT, true);
            for (int index = 0; index < 3; index++)
            {
                Gun queued = MakeGun(new Vector2(11, 11), index == 0 ? 4000 : 100);
                if (index == 1) queued.PickupObjectId = GlobalItemIds.MasteryToken_Castle;
                if (index == 2) queued.quality = PickupObject.ItemQuality.SPECIAL;
                Seller.AttemptSellItem(queued);
                Check(queued.IsBeingSold, "queued sales lock item before waiting " + index);
            }
            Seller.Drain();
            Check(Seller.Sold == 3 && Seller.Pending == 0 && LootEngine.calls == 3 && LootEngine.currency == 213,
                "native queue preserves price cap and special item pricing");
            Check(Seller.openings == 1, "native three sales and mastery token request pit opening once");
            foreach (string requester in new[] { "host", "client", "remote" })
            foreach (string shape in new[] { "sale", "ground", "pedestal" })
            {
                EtgMultiplayerPlugin sharing = NewHost(CellType.PIT, true);
                Guid owner = requester == "remote" ? sharing.peers[new PeerHandle()].participantId : sharing.participantId;
                NetPickup entry = new NetPickup { netId = 73, owner = owner, position = new Vector2(11, 11),
                    state = new PickupState(), pedestalVariant = shape == "pedestal" ? (byte)1 : (byte)0 };
                if (shape == "pedestal") sharing.netPickupsById.Add(entry.netId, entry);
                else
                {
                    entry.pickup = MakeGun(entry.position, 100);
                    entry.debris = entry.pickup.GetComponentInParent<DebrisObject>();
                    sharing.TrackPickup(entry);
                    if (shape == "sale") Seller.AttemptSellItem(entry.pickup);
                }
                Vector2 before = entry.pickup != null ? (Vector2)entry.pickup.transform.position : entry.position;
                bool wasActive = entry.debris != null && entry.debris.gameObject.activeInHierarchy;
                bool wasListed = entry.pickup != null && RoomHandler.unassignedInteractableObjects.Contains(entry.pickup as IPlayerInteractable);
                sharing.IsClient = requester == "client";
                bool accepted;
                if (requester == "remote")
                {
                    sharing.HandlePickupShare(Drop(entry.netId, entry.position), new PeerHandle());
                    accepted = sharing.lastShareResponse == 1;
                    Check(sharing.lastShareResponse == (shape == "sale" ? 0 : 1), "remote share reply matches admission " + shape);
                }
                else accepted = sharing.RequestPickupSharing(entry.netId);
                if (shape == "sale")
                {
                    Check(entry.pickup.IsBeingSold && !accepted && sharing.shareCommits == 0
                        && sharing.shareRequests == 0 && !entry.pendingShare,
                        "selling item rejects " + requester + " share");
                    Check(entry.owner == owner && sharing.definitions == 0,
                        "selling item share leaves owner and definitions unchanged " + requester);
                    Check(((Vector2)entry.pickup.transform.position - before).sqrMagnitude == 0
                        && entry.debris.gameObject.activeInHierarchy == wasActive
                        && RoomHandler.unassignedInteractableObjects.Contains(entry.pickup as IPlayerInteractable) == wasListed,
                        "selling item share leaves native sale presentation unchanged " + requester);
                }
                else if (requester == "client")
                {
                    Check(accepted && sharing.shareRequests == 1 && entry.pendingShare,
                        "client sends normal share request " + shape);
                    Check(entry.owner == owner && sharing.shareCommits == 0 && sharing.definitions == 0,
                        "client waits for authoritative share " + shape);
                }
                else
                {
                    Check(accepted && sharing.shareCommits == 1 && sharing.shareRequests == 0,
                        requester + " ordinary share commits once " + shape);
                    Check(entry.owner == Guid.Empty && sharing.definitions == 1,
                        requester + " ordinary share publishes once " + shape);
                }
            }
            // P4 (#1468): current receipt window persists across floors.
            EtgMultiplayerPlugin bounded = NewHost(CellType.FLOOR, false);
            GameObject.sellObject = null;
            bounded.HandlePickupDrop(Drop(1, new Vector2(20, 20)), new PeerHandle());
            int firstNetId = bounded.lastAck;
            bounded.HandlePickupDrop(Drop(1, new Vector2(20, 20)), new PeerHandle());
            Check(firstNetId > 0 && bounded.lastAck == firstNetId && bounded.creations == 1,
                "duplicate same-floor drop remains idempotent");
            bounded.hostFloorCounter = 2;
            bounded.netPickupsById.Clear();
            bounded.netPickupsByObject.Clear();
            bounded.HandlePickupDrop(Drop(1, new Vector2(20, 20)), new PeerHandle());
            Check(bounded.lastAck == firstNetId && bounded.creations == 1,
                "cross-floor replay of acknowledged drop still returns original netId");
            int opSeq = 2;
            for (int floor = 2; floor <= 7; floor++)
            {
                bounded.hostFloorCounter = floor;
                bounded.netPickupsById.Clear();
                bounded.netPickupsByObject.Clear();
                for (int k = 0; k < 100; k++)
                {
                    byte[] req = Drop(opSeq++, new Vector2(20, 20));
                    Array.Copy(BitConverter.GetBytes((ushort)floor), 0, req, 5, 2);
                    bounded.HandlePickupDrop(req, new PeerHandle());
                }
            }
            DropReceiptWindow boundedWindow = bounded.dropReceiptWindows[bounded.peers[new PeerHandle()].participantId];
            int stored = 0, result;
            for (int operation = 1; operation < opSeq; operation++)
                if (boundedWindow.TryGet(operation, out result)) stored++;
            Check(stored == 512, "receipt window stays capped at 512 across floors");
            int receiptsBeforeReplay = bounded.receipts;
            bounded.HandlePickupDrop(Drop(1, new Vector2(20, 20)), new PeerHandle());
            Check(!boundedWindow.TryGet(1, out result) && boundedWindow.TryGet(opSeq - 1, out result)
                && bounded.receipts == receiptsBeforeReplay, "oldest unknown replays cannot recreate or falsely reject, latest receipts remain cached");
            int latestAck = bounded.lastAck;
            int creationsBeforeReplay = bounded.creations;
            byte[] latestReq = Drop(opSeq - 1, new Vector2(20, 20));
            Array.Copy(BitConverter.GetBytes((ushort)7), 0, latestReq, 5, 2);
            bounded.HandlePickupDrop(latestReq, new PeerHandle());
            Check(bounded.lastAck == latestAck && bounded.creations == creationsBeforeReplay,
                "latest drop replay stays idempotent after eviction");
            EtgMultiplayerPlugin rejectedFlood = NewHost(CellType.FLOOR, false);
            GameObject.sellObject = null;
            rejectedFlood.hostFloorCounter = 2;
            for (int op = 1; op <= 600; op++)
                rejectedFlood.HandlePickupDrop(Drop(op, new Vector2(20, 20)), new PeerHandle());
            DropReceiptWindow rejectedWindow = rejectedFlood.dropReceiptWindows[rejectedFlood.peers[new PeerHandle()].participantId];
            stored = 0;
            for (int operation = 1; operation <= 600; operation++)
                if (rejectedWindow.TryGet(operation, out result) && result == 0) stored++;
            Check(stored == 512, "rejected drops (netId=0) also respect 512 cap");
            Console.WriteLine("SELL-CREEP checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
#endif
        }
    }
    public class RewardPedestal { }
    public class RainbowLootGroup { }
}
