using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public int GetInstanceID() { return instanceId; }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator +(Vector2 first, Vector2 second)
        { return new Vector2(first.x + second.x, first.y + second.y); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    }

    public class Transform { public Vector3 position; }

    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public readonly List<GameObject> children = new List<GameObject>();
        public readonly List<Component> components = new List<Component>();
        public GameObject parent;
        public bool activeInHierarchy = true;
        public void SetActive(bool value) { activeInHierarchy = value; }
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return component as T;
            return null;
        }
        public T GetComponentInChildren<T>() where T : class
        {
            T value = GetComponent<T>();
            if (value != null) return value;
            foreach (GameObject child in children)
            {
                value = child.GetComponentInChildren<T>();
                if (value != null) return value;
            }
            return null;
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponentInChildren<T>(); }
        public T GetComponentInParent<T>() where T : class
        {
            for (GameObject current = gameObject; current != null; current = current.parent)
            {
                T value = current.GetComponent<T>();
                if (value != null) return value;
            }
            return null;
        }
    }

    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum)
        { return Math.Min(maximum, Math.Max(minimum, value)); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
    }

    public static class Time { public static float unscaledTime; }
}

namespace Dungeonator
{
    public class RoomHandler
    {
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public bool IsRegistered(IPlayerInteractable value) { return unassignedInteractableObjects.Contains(value); }
        public void RegisterInteractable(IPlayerInteractable value) { unassignedInteractableObjects.Add(value); }
    }
    public class Dungeon { public int BossMasteryTokenItemId = 501; }
}

public interface IPlayerInteractable { }
public class PickupObject : Component, IPlayerInteractable
{
    public enum ItemQuality { EXCLUDED = -100, SPECIAL = -50, COMMON = 0, D = 1, C, B, A, S }
    public int PickupObjectId;
    public ItemQuality quality;
    public string name = "fake pickup";
    public bool HasBeenStatProcessed, HasProcessedStatMods, destroyed;
    public bool IgnoredByRat, ClearIgnoredByRatFlagOnPickup;
    public bool IsBeingSold;
    public readonly List<object> primitives = new List<object>();
    public virtual void MidGameSerialize(List<object> values) { values.AddRange(primitives); }
}
public class Gun : PickupObject
{
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer;
    public bool IsMinusOneGun;
    public int ammo = 25, ClipShotsRemaining = 3;
    public List<int> DuctTapeMergedGunIDs;
}
public class PassiveItem : PickupObject { protected bool m_pickedUpThisRun; }
public class SpiceItem : PassiveItem { }
public static class GlobalItemIds { public const int Spice = 276; }
public class PlayerItem : PickupObject
{
    protected bool m_pickedUpThisRun;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown, numberOfUses;
}
public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { Full, Spread, Other } public AmmoPickupMode mode; }
public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
public class CurrencyPickup : PickupObject { public int currencyValue; }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
public class EncounterTrackable : Component { public bool PrerequisitesMet() { return true; } }
public class DebrisObject : Component { }
public class MajorBreakable { public int breaks; public void Break(Vector2 direction) { breaks++; } }
public class Chest : Component { public readonly MajorBreakable majorBreakable = new MajorBreakable(); }
public class RewardPedestal : Component
{
    public PickupObject contents;
    public bool pickedUp, IsBossRewardPedestal = true;
    public string name = "fake boss pedestal";
    public byte variant = 1;
}
public class HealthHaver { public bool IsDead; }
public class PlayerController { public readonly HealthHaver healthHaver = new HealthHaver(); public bool IsGhost; }
public class DungeonPrerequisite { public bool CheckConditionsFulfilled() { return true; } }
public class WeightedGameObject
{
    public GameObject gameObject;
    public float weight = 1f;
    public DungeonPrerequisite[] additionalPrerequisites;
}
public class GenericLootTable
{
    public readonly List<WeightedGameObject> items = new List<WeightedGameObject>();
    public List<WeightedGameObject> GetCompiledRawItems() { return items; }
}
public class RewardManager
{
    public readonly GameObject BowlerNotePostRainbow = new GameObject();
    public readonly GenericLootTable GunsLootTable = new GenericLootTable(), ItemsLootTable = new GenericLootTable();
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public readonly RewardManager RewardManager = new RewardManager();
    public readonly PlayerController PrimaryPlayer = new PlayerController();
}
public static class PositionExtensions
{
    private static readonly RoomHandler room = new RoomHandler();
    public static Vector2 XY(this Vector3 value) { return value; }
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return room; }
    public static RoomHandler GetAbsoluteRoom(this Vector2 value) { return room; }
    public static RoomHandler GetAbsoluteParentRoom(this Component value) { return room; }
}
public static class LootEngine
{
    public static int notes;
    public static void SpawnBowlerNote(GameObject prefab, Vector2 position, RoomHandler room, bool doPoof)
    { notes++; }
}
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly List<PickupObject> Objects = new List<PickupObject>();
    public readonly Dictionary<int, PickupObject> byId = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id)
    { PickupObject value; return Instance.byId.TryGetValue(id, out value) ? value : null; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcPersonalRewardSource { public Guid owner; public PlayerController player; }
        private static NpcPersonalRewardSource NpcPersonalSource(PickupObject pickup) { return null; }
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private bool CanUseLocalNpc(PlayerController player) { throw new NotSupportedException("Personal NPC pickup is outside the rainbow fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3, PacketSize = 24;
        private const int NpcJailKeyId = 392;
        private int myFloor = 1;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 151;
        private int nextPickupNetId = 1, nextDropId = 1, hostFloorCounter = 1;
        private uint sessionEpoch = 4;
        private bool sessionStarted = true, hosting = true, client;
        private bool ClientRecoveryBlocked, CheckpointLocalBlocked, localDowned, settlementPending, settlementFinalized;
        private int mySlot = 1;
        private bool canAcquire = true, reachable = true;
        private int fakeAcquisitions, fakeDefinitions, fakeRejects, fakeResends;
        private long pickupUnregisterIndexed, pickupUnregisterEntriesAvoided, pickupUnregisterFallbacks, pickupUnregisterEntriesScanned;
        private long pickupSharesCommitted;
        private readonly Guid participantId = new Guid("00000000-0000-0000-0000-000000000001");
        private readonly Dictionary<int, Guid> slots = new Dictionary<int, Guid>();
        private readonly List<byte[]> fakeBroadcasts = new List<byte[]>();
        private readonly Dictionary<byte[], HashSet<Guid>> fakeOutcomeRecipients = new Dictionary<byte[], HashSet<Guid>>();
        private readonly HashSet<Guid> fakeCreationFailures = new HashSet<Guid>();
        private readonly List<Guid> fakeCreationOwners = new List<Guid>();
        private readonly List<int> fakeCreationPickupIds = new List<int>();
        private bool fakePedestalPositionAvailable = true;
        private bool configuringPedestalView;
        private int fakePedestalPositionAttempts;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private bool IsClient { get { return client; } }
        private struct PeerHandle { public int value; }
        private sealed class Peer { public int assignedSlot; public Guid participantId; public float lastRx; }
        private const float PeerTimeout = 8f;
        private readonly Dictionary<int, object> sellPickupPresentations = new Dictionary<int, object>();
        private void SendPickupOutcomePacket(byte[] packet, Peer peer)
        {
            HashSet<Guid> recipients;
            if (!fakeOutcomeRecipients.TryGetValue(packet, out recipients))
            {
                recipients = new HashSet<Guid>();
                fakeOutcomeRecipients.Add(packet, recipients);
                fakeBroadcasts.Add(packet);
            }
            if (!recipients.Add(peer.participantId)) fakeResends++;
        }

        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private Guid ParticipantForSlot(int slot)
        { Guid owner; return slots.TryGetValue(slot, out owner) ? owner : Guid.Empty; }
        private string ParticipantSlots() { return "fake connected slots"; }
        private void LogBoth(string message) { }
        private void AlignSharedPickup(NetPickup entry) { }
        private static void DetachPickupInteraction(PickupObject pickup) { }
        private void RetirePedestalView(NetPickup entry) { }
        private void EnsurePedestalView(NetPickup entry) { }
        private void CommitNpcRewardPickup(PickupObject pickup) { }
        private void ApplySpreadAmmoToTeammate(PickupState state, byte slot) { }
        private void PublishPickupDefinition(NetPickup entry) { fakeDefinitions++; }
        private void BroadcastRunPacket(byte[] packet)
        {
            fakeBroadcasts.Add(packet);
            HashSet<Guid> recipients = new HashSet<Guid>();
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout) recipients.Add(peer.participantId);
            fakeOutcomeRecipients[packet] = recipients;
        }
        private bool CanCollectWorldConsumable(PickupObject pickup, PlayerController player) { return true; }
        private void ResetCoinPickupLatch(CurrencyPickup pickup) { }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player)
        { if (!canAcquire) return false; fakeAcquisitions++; return true; }
        private void NpcRewardPickupGate(PickupObject pickup, ref bool blocked) { }
        private void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled) { }
        private bool ClaimIsInReach(int slot, NetPickup entry) { return reachable; }
        private void TracePedestalClaim(int slot, NetPickup entry, string reason) { }
        private void SendWorldPacket(byte[] packet, PeerHandle source) { fakeRejects++; }
        private void SendRunPacket(byte[] packet, PeerHandle source) { fakeResends++; }
        private void SendPickupClaim(NetPickup entry) { }
        private static byte[] BuildPacket(byte type, byte slot, Vector3 position)
        { byte[] packet = new byte[PacketSize]; packet[4] = type; return packet; }
        private void ClearPedestalViews() { }
        private void ClearPickupAcquisitions() { }
        private void ResetNpcRewardOrigins() { }
        private static void DestroyGroundPickup(PickupObject pickup, string reason)
        { if (pickup != null) { pickup.destroyed = true; pickup.gameObject.SetActive(false); } }
        private bool TryPersonalPedestalPosition(PersonalLootTemplate template, out Vector2 position)
        { fakePedestalPositionAttempts++; position = template.position; return fakePedestalPositionAvailable; }
        private byte PedestalVariant(RewardPedestal pedestal) { return pedestal.variant; }
        private NetPickup CreatePedestalPickup(int id, PickupState state, Vector2 position, Guid owner,
            byte variant, RewardPedestal pedestal)
        {
            NetPickup entry = CreateOwnedSharedPickup(id, state, position, owner);
            if (entry != null) { entry.pedestalVariant = variant; entry.pedestal = pedestal; }
            return entry;
        }
        private NetPickup CreateOwnedSharedPickup(int id, PickupState state, Vector2 position, Guid owner)
        {
            fakeCreationOwners.Add(owner);
            fakeCreationPickupIds.Add(state.pickupId);
            if (fakeCreationFailures.Contains(owner)) return null;
            PickupObject pickup = FakePickup(state.pickupId, state.kind, PickupObjectDatabase.GetById(state.pickupId).quality);
            pickup.transform.position = position;
            NetPickup entry = new NetPickup { netId = id, pickupObjectId = state.pickupId,
                state = state, pickup = pickup, debris = pickup.GetComponentInParent<DebrisObject>(), owner = owner, position = position };
            TrackPickup(entry);
            return entry;
        }

        private static PickupObject FakePickup(int id, byte kind, PickupObject.ItemQuality quality)
        {
            PickupObject pickup = kind == 1 ? (PickupObject)new Gun()
                : kind == 2 ? (PickupObject)new PassiveItem() : new PlayerItem();
            pickup.PickupObjectId = id;
            pickup.quality = quality;
            pickup.HasBeenStatProcessed = true;
            pickup.HasProcessedStatMods = true;
            pickup.primitives.Add(id);
            pickup.primitives.Add("native-extra-model");
            GameObject root = new GameObject();
            root.Attach(new DebrisObject());
            if (kind == 1)
            {
                GameObject child = new GameObject { parent = root };
                root.children.Add(child);
                child.Attach(pickup);
            }
            else root.Attach(pickup);
            return pickup;
        }

        private static EtgMultiplayerPlugin Fresh(int count)
        {
            LootEngine.notes = 0;
            Time.unscaledTime = 0;
            GameManager.Instance = new GameManager();
            PickupObjectDatabase.Instance = new PickupObjectDatabase();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            for (int slot = 0; slot < count; slot++)
            {
                Guid owner = new Guid("00000000-0000-0000-0000-" + (slot + 1).ToString("000000000000"));
                plugin.slots[slot] = owner;
                if (slot > 0)
                {
                    Peer peer = new Peer { assignedSlot = slot, participantId = owner };
                    plugin.peers[new PeerHandle { value = slot }] = peer;
                    plugin.participants[owner] = peer;
                }
            }
            for (byte kind = 1; kind <= 3; kind++)
                for (int quality = 0; quality <= 5; quality++)
                {
                    int id = 2000 + kind * 100 + quality;
                    PickupObject alternate = FakePickup(id, kind, (PickupObject.ItemQuality)quality);
                    PickupObjectDatabase.Instance.Objects.Add(alternate);
                    PickupObjectDatabase.Instance.byId[id] = alternate;
                    GenericLootTable table = kind == 1 ? GameManager.Instance.RewardManager.GunsLootTable
                        : GameManager.Instance.RewardManager.ItemsLootTable;
                    table.items.Add(new WeightedGameObject { gameObject = alternate.gameObject });
                }
            return plugin;
        }

        private static Chest AddMenu(EtgMultiplayerPlugin plugin, int offset)
        {
            Chest chest = new Chest();
            new GameObject().Attach(chest);
            chest.transform.position = new Vector3(offset, 0, 0);
            List<DebrisObject> items = new List<DebrisObject>();
            for (int index = 0; index < 8; index++)
            {
                byte kind = index % 2 == 0 ? (byte)1 : index % 4 == 1 ? (byte)2 : (byte)3;
                PickupObject pickup = FakePickup(1000 + offset + index, kind,
                    index == 0 ? PickupObject.ItemQuality.S : index == 1 ? PickupObject.ItemQuality.A : PickupObject.ItemQuality.B);
                pickup.transform.position = new Vector3(offset + index, 0, 0);
                PickupObjectDatabase.Instance.byId[pickup.PickupObjectId] = pickup;
                plugin.pendingLocalDrops[pickup.GetInstanceID()] = new LocalDrop { pickup = pickup };
                items.Add(pickup.GetComponentInParent<DebrisObject>());
            }
            IEnumerator result = null;
            Check(!RainbowLootProcessingPrefix(chest, items, ref result), "host substitutes native list iterator");
            Check(result != null && !result.MoveNext(), "replacement runs to terminal without a polling loop");
            Check(chest.majorBreakable.breaks == 1, "native break runs exactly once");
            Check(plugin.pendingLocalDrops.Count == 0, "original grounded callbacks cannot register menu again");
            return chest;
        }

        private static NetPickup Entry(EtgMultiplayerPlugin plugin, int slot, int id)
        {
            foreach (NetPickup entry in plugin.netPickupsById.Values)
                if (entry.owner == plugin.slots[slot] && entry.pickupObjectId == id) return entry;
            return null;
        }
        private static int CountOwner(EtgMultiplayerPlugin plugin, int slot)
        { return CountOwner(plugin, plugin.slots[slot]); }
        private static int CountOwner(EtgMultiplayerPlugin plugin, Guid owner)
        {
            int count = 0;
            foreach (NetPickup entry in plugin.netPickupsById.Values) if (entry.owner == owner) count++;
            return count;
        }
        private static bool MaterializedContains(PersonalLootTemplate template, Guid owner, int legacySlot)
        {
#if LEGACY_OWNER_TRACKING
            return template.materializedSlots.Contains(legacySlot);
#else
            return template.materializedOwners.Contains(owner);
#endif
        }
        private static int MaterializedCount(PersonalLootTemplate template)
        {
#if LEGACY_OWNER_TRACKING
            return template.materializedSlots.Count;
#else
            return template.materializedOwners.Count;
#endif
        }
        private static void ForgetMaterialized(PersonalLootTemplate template, Guid owner, int legacySlot)
        {
#if LEGACY_OWNER_TRACKING
            template.materializedSlots.Remove(legacySlot);
#else
            template.materializedOwners.Remove(owner);
#endif
        }
        private static void RemoteClaim(EtgMultiplayerPlugin plugin, int slot, NetPickup entry)
        { plugin.HandlePickupClaim(BuildPickupControl(MsgPickupClaim, entry.netId), new PeerHandle { value = slot }); }
        private static int checks, failures;
        private static void Check(bool condition, string message)
        { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + message); } }

        private static void RunPersonalLootRetryTests()
        {
            int initialChecks = checks, initialFailures = failures;
            for (byte kind = 1; kind <= 3; kind++)
            {
                string label = "personal retry kind=" + kind + " ";
                EtgMultiplayerPlugin plugin = Fresh(4);
                PickupObject source = FakePickup(6010 + kind, kind, PickupObject.ItemQuality.A);
                PickupObjectDatabase.Instance.byId[source.PickupObjectId] = source;
                plugin.fakeCreationFailures.Add(plugin.slots[1]);
                bool aborted = false;
                try { plugin.RegisterPersonalWorldLoot(source, CapturePickupState(source), kind == 3); }
                catch (InvalidOperationException error)
                {
                    aborted = true;
                    Console.WriteLine("OBSERVED " + label + error.Message);
                }
                Check(!aborted, label + "null creation does not abort later slots");
                PersonalLootTemplate template = plugin.personalLootTemplates[0];
                Dictionary<int, int> rolls = plugin.personalRewardRolls[template.token];
                int cachedId = rolls[1];
                Check(!MaterializedContains(template, plugin.slots[1], 1), label + "failed slot remains eligible for backfill");
                Check(CountOwner(plugin, 1) == 0, label + "failed creation publishes no owned pickup");
                Check(CountOwner(plugin, 2) == 1 && CountOwner(plugin, 3) == 1,
                    label + "later slots receive their copies in the same registration");
                NetPickup host = Entry(plugin, 0, source.PickupObjectId);
                Check(host != null && host.pickup == source, label + "host keeps original live pickup");
                Check(plugin.fakeCreationOwners.Count == 3 && plugin.fakeDefinitions == 3,
                    label + "only successful host and remote copies are published");
                Check(MaterializedCount(template) == 3, label + "only successful slots are marked");
                Check(plugin.personalWorldLootCreated + plugin.personalBossLootCreated == 3,
                    label + "failed creation is excluded from created totals");
                Check(plugin.personalRewardRolls.Count == 1 && rolls.Count == 3 && cachedId != source.PickupObjectId,
                    label + "one token caches independent equipment rolls including failed slot");
                Check(plugin.fakeCreationPickupIds[0] == cachedId, label + "factory first receives the cached roll");

                PickupObjectDatabase.Instance.Objects.Clear();
                GameManager.Instance.RewardManager.GunsLootTable.items.Clear();
                GameManager.Instance.RewardManager.ItemsLootTable.items.Clear();
                for (int quality = 0; quality <= 5; quality++)
                {
                    PickupObject replacement = FakePickup(7000 + kind * 10 + quality, kind, (PickupObject.ItemQuality)quality);
                    PickupObjectDatabase.Instance.Objects.Add(replacement);
                    PickupObjectDatabase.Instance.byId[replacement.PickupObjectId] = replacement;
                    GenericLootTable table = kind == 1 ? GameManager.Instance.RewardManager.GunsLootTable
                        : GameManager.Instance.RewardManager.ItemsLootTable;
                    table.items.Add(new WeightedGameObject { gameObject = replacement.gameObject });
                }
                aborted = false;
                try { plugin.BackfillPersonalLootForLateJoins(); }
                catch (InvalidOperationException error)
                {
                    aborted = true;
                    Console.WriteLine("OBSERVED " + label + "backfill " + error.Message);
                }
                Check(!aborted, label + "persistent creation failure does not abort backfill");
                Check(plugin.fakeCreationOwners.Count == 4 && !MaterializedContains(template, plugin.slots[1], 1),
                    label + "persistent failure is retried and stays eligible");
                Check(CountOwner(plugin, 2) == 1 && CountOwner(plugin, 3) == 1 && plugin.fakeDefinitions == 3,
                    label + "failed backfill never republishes successful owners");
                plugin.fakeCreationFailures.Clear();
                plugin.BackfillPersonalLootForLateJoins();
                NetPickup recovered = Entry(plugin, 1, cachedId);
                Check(recovered != null && CountOwner(plugin, 1) == 1,
                    label + "failed owner receives exactly one copy after recovery");
                Check(recovered != null && recovered.state.kind == kind && recovered.rainbowGroup == null,
                    label + "recovered equipment retains its kind and ordinary ownership");
                Check(plugin.fakeCreationOwners.Count == 5 && plugin.fakeCreationPickupIds[4] == cachedId,
                    label + "recovery reuses cached roll despite changed available pool");
                Check(object.ReferenceEquals(rolls, plugin.personalRewardRolls[template.token])
                    && rolls.Count == 3 && rolls[1] == cachedId,
                    label + "original token and failed-slot roll remain cached");
                Check(MaterializedCount(template) == 4 && plugin.fakeDefinitions == 4,
                    label + "recovery marks and publishes only the missing owner");
                Check((kind == 3 ? plugin.personalBossLootCreated : plugin.personalWorldLootCreated) == 4,
                    label + "recovery completes the correct reward total");
                int attempts = plugin.fakeCreationOwners.Count;
                for (int repeat = 0; repeat < 3; repeat++) plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.fakeCreationOwners.Count == attempts && plugin.fakeDefinitions == 4
                    && plugin.netPickupsById.Count == 4, label + "repeated backfill never recreates or republishes copies");
            }

            EtgMultiplayerPlugin late = Fresh(1);
            PickupObject lateSource = PickupObjectDatabase.GetById(2104);
            late.RegisterPersonalWorldLoot(lateSource, CapturePickupState(lateSource), false);
            PersonalLootTemplate lateTemplate = late.personalLootTemplates[0];
            Check(MaterializedCount(lateTemplate) == 1 && MaterializedContains(lateTemplate, late.slots[0], 0)
                && late.fakeCreationOwners.Count == 0 && late.personalRewardRolls.Count == 0,
                "personal unregistered owners neither materialize nor consume rolls");
            late.slots[2] = new Guid("00000000-0000-0000-0000-000000000003");
            late.BackfillPersonalLootForLateJoins();
            Check(CountOwner(late, 2) == 1 && MaterializedCount(lateTemplate) == 2
                && MaterializedContains(lateTemplate, late.slots[0], 0) && MaterializedContains(lateTemplate, late.slots[2], 2),
                "personal newly registered owner receives the missing copy");
            late.BackfillPersonalLootForLateJoins();
            Check(late.fakeCreationOwners.Count == 1 && late.fakeDefinitions == 2,
                "personal repeated late-join backfill remains idempotent");

            EtgMultiplayerPlugin rainbow = Fresh(2);
            AddMenu(rainbow, 800);
            NetPickup selected = Entry(rainbow, 1, 1800);
            RainbowLootGroup selectedGroup = selected.rainbowGroup;
            RemoteClaim(rainbow, 1, selected);
            foreach (PersonalLootTemplate template in rainbow.personalLootTemplates) ForgetMaterialized(template, rainbow.slots[1], 1);
            int rainbowAttempts = rainbow.fakeCreationOwners.Count;
            rainbow.fakeCreationFailures.Add(rainbow.slots[1]);
            rainbow.BackfillPersonalLootForLateJoins();
            rainbow.fakeCreationFailures.Clear();
            rainbow.BackfillPersonalLootForLateJoins();
            Check(selectedGroup.selectedOwners.Contains(rainbow.slots[1]) && CountOwner(rainbow, 1) == 0,
                "personal selected rainbow owner never regains a menu during failure recovery");
            Check(rainbow.fakeCreationOwners.Count == rainbowAttempts && rainbow.personalRewardRolls.Count == 0,
                "personal selected rainbow owner bypasses both factory and independent rolls");

            EtgMultiplayerPlugin pedestal = Fresh(4);
            PersonalLootTemplate pedestalTemplate = new PersonalLootTemplate {
                state = CapturePickupState(PickupObjectDatabase.GetById(2104)), token = "pedestal-retry",
                pedestalVariant = 1, bossReward = true
            };
            pedestal.personalLootTemplates.Add(pedestalTemplate);
            pedestal.fakeCreationFailures.Add(pedestal.slots[1]);
            pedestal.BackfillPersonalLootForLateJoins();
            int pedestalRoll = pedestal.personalRewardRolls[pedestalTemplate.token][1];
            Check(!MaterializedContains(pedestalTemplate, pedestal.slots[1], 1) && CountOwner(pedestal, 1) == 0,
                "personal pedestal null creation leaves failed slot eligible");
            Check(CountOwner(pedestal, 0) == 1 && CountOwner(pedestal, 2) == 1 && CountOwner(pedestal, 3) == 1,
                "personal pedestal failure preserves host and later slots");
            Check(pedestal.fakeDefinitions == 3 && pedestal.personalBossLootCreated == 3,
                "personal pedestal failure is neither published nor counted as created");
            pedestal.fakeCreationFailures.Clear();
            pedestal.BackfillPersonalLootForLateJoins();
            NetPickup pedestalCopy = Entry(pedestal, 1, pedestalRoll);
            Check(pedestalCopy != null && pedestalCopy.pedestalVariant == 1 && CountOwner(pedestal, 1) == 1,
                "personal pedestal recovery preserves cached item and pedestal variant");
            pedestal.BackfillPersonalLootForLateJoins();
            Check(pedestal.fakeCreationOwners.Count == 5 && pedestal.fakeDefinitions == 4
                && pedestal.personalBossLootCreated == 4, "personal pedestal recovery publishes each owner once");

            pedestal = Fresh(2);
            pedestalTemplate = new PersonalLootTemplate {
                state = CapturePickupState(PickupObjectDatabase.GetById(2104)), token = "pedestal-placement",
                pedestalVariant = 1, bossReward = true
            };
            pedestal.personalLootTemplates.Add(pedestalTemplate);
            pedestal.fakePedestalPositionAvailable = false;
            Time.unscaledTime = 10f;
            pedestal.BackfillPersonalLootForLateJoins();
            Check(CountOwner(pedestal, 0) == 1 && !MaterializedContains(pedestalTemplate, pedestal.slots[1], 1)
                && pedestalTemplate.pedestalPlacementRetryAt == 11f, "personal pedestal placement failure preserves retry deadline");
            pedestal.fakePedestalPositionAvailable = true;
            Time.unscaledTime = 10.5f;
            pedestal.BackfillPersonalLootForLateJoins();
            Check(pedestal.fakePedestalPositionAttempts == 1 && pedestal.fakeCreationOwners.Count == 1,
                "personal pedestal placement waits until the existing deadline");
            Time.unscaledTime = 11f;
            pedestal.BackfillPersonalLootForLateJoins();
            Check(pedestal.fakePedestalPositionAttempts == 2 && pedestal.fakeCreationOwners.Count == 2
                && CountOwner(pedestal, 1) == 1, "personal pedestal placement resumes at its deadline");
            Console.WriteLine("PERSONAL_LOOT checks=" + (checks - initialChecks) + " failures=" + (failures - initialFailures));
        }

        private static void RunPersonalLootOwnerTests()
        {
            int initialChecks = checks, initialFailures = failures;
            for (int disposition = 0; disposition < 3; disposition++)
            {
                string label = "owner tracking " + new string[] { "live", "claimed", "shared" }[disposition] + " ";
                EtgMultiplayerPlugin plugin = Fresh(2);
                PickupObject source = PickupObjectDatabase.GetById(2104);
                plugin.RegisterPersonalWorldLoot(source, CapturePickupState(source), false);
                PersonalLootTemplate template = plugin.personalLootTemplates[0];
                Guid oldOwner = plugin.slots[1];
                NetPickup original = Entry(plugin, 1, plugin.personalRewardRolls[template.token][1]);
                if (disposition == 1) RemoteClaim(plugin, 1, original);
                if (disposition == 2) plugin.CommitPickupSharing(original);
                Check(MaterializedContains(template, oldOwner, 1), label + "successful owner mark survives disposition");
                int attempts = plugin.fakeCreationOwners.Count, definitions = plugin.fakeDefinitions;
                int nextId = plugin.nextPickupNetId, total = plugin.netPickupsById.Count;
                plugin.slots.Remove(1);
                plugin.peers.Remove(new PeerHandle { value = 1 });
                plugin.BackfillPersonalLootForLateJoins();
                plugin.slots[1] = oldOwner;
                plugin.peers[new PeerHandle { value = 1 }] = new Peer { assignedSlot = 1, participantId = oldOwner };
                plugin.BackfillPersonalLootForLateJoins();
                plugin.MaterializePersonalLoot(template, 1);
                Check(plugin.fakeCreationOwners.Count == attempts && plugin.fakeDefinitions == definitions
                    && plugin.nextPickupNetId == nextId && plugin.netPickupsById.Count == total,
                    label + "ordinary same-owner reconnect is idempotent");

                plugin.slots.Remove(1);
                plugin.peers.Remove(new PeerHandle { value = 1 });
                plugin.slots[2] = oldOwner;
                plugin.peers[new PeerHandle { value = 2 }] = new Peer { assignedSlot = 2, participantId = oldOwner };
                plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.fakeCreationOwners.Count == attempts && plugin.fakeDefinitions == definitions
                    && plugin.nextPickupNetId == nextId && plugin.netPickupsById.Count == total,
                    label + "old identity moving slots is not materialized again");
                Check(CountOwner(plugin, oldOwner) == (disposition == 0 ? 1 : 0)
                    && MaterializedCount(template) == 2 && MaterializedContains(template, oldOwner, 1),
                    label + "moving slots retains the original identity mark");
                NetPickup retained;
                Check(disposition == 1 ? !plugin.netPickupsById.ContainsKey(original.netId)
                    && plugin.pickupOutcomes[original.netId].winner == oldOwner
                    : plugin.netPickupsById.TryGetValue(original.netId, out retained) && ReferenceEquals(retained, original)
                        && !original.pickup.destroyed && original.owner == (disposition == 2 ? Guid.Empty : oldOwner),
                    label + "moving slots preserves the original object or committed outcome");

                Guid newOwner = new Guid("00000000-0000-0000-0000-000000000009");
                plugin.slots[1] = newOwner;
                plugin.peers[new PeerHandle { value = 1 }] = new Peer { assignedSlot = 1, participantId = newOwner };
                attempts = plugin.fakeCreationOwners.Count;
                definitions = plugin.fakeDefinitions;
                plugin.BackfillPersonalLootForLateJoins();
                Check(CountOwner(plugin, newOwner) == 1 && plugin.fakeCreationOwners.Count == attempts + 1
                    && plugin.fakeDefinitions == definitions + 1,
                    label + "new identity reusing the old slot receives its own copy");
                Check(MaterializedCount(template) == 3 && MaterializedContains(template, oldOwner, 2)
                    && MaterializedContains(template, newOwner, 1), label + "both identities retain independent marks");
                attempts = plugin.fakeCreationOwners.Count;
                definitions = plugin.fakeDefinitions;
                plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.fakeCreationOwners.Count == attempts && plugin.fakeDefinitions == definitions,
                    label + "replacement backfill remains idempotent");
            }

            EtgMultiplayerPlugin direct = Fresh(2);
            PickupObject directSource = PickupObjectDatabase.GetById(2104);
            direct.RegisterPersonalWorldLoot(directSource, CapturePickupState(directSource), false);
            PersonalLootTemplate directTemplate = direct.personalLootTemplates[0];
            Guid directOwner = direct.slots[1];
            NetPickup directOriginal = Entry(direct, 1, direct.personalRewardRolls[directTemplate.token][1]);
            direct.slots.Remove(1);
            direct.slots[2] = directOwner;
            direct.MaterializePersonalLoot(directTemplate, 2);
            Check(CountOwner(direct, directOwner) == 1 && direct.fakeCreationOwners.Count == 1
                && direct.netPickupsById[directOriginal.netId] == directOriginal,
                "owner tracking direct materialize rejects an already served identity at another slot");
            Guid directNewOwner = new Guid("00000000-0000-0000-0000-000000000008");
            direct.slots[1] = directNewOwner;
            int directAttempts = direct.fakeCreationOwners.Count;
            direct.MaterializePersonalLoot(directTemplate, 1);
            Check(CountOwner(direct, directNewOwner) == 1 && direct.fakeCreationOwners.Count == directAttempts + 1,
                "owner tracking direct materialize serves a new identity at an already used slot");

            EtgMultiplayerPlugin empty = Fresh(1);
            PickupObject emptySource = PickupObjectDatabase.GetById(2104);
            empty.RegisterPersonalWorldLoot(emptySource, CapturePickupState(emptySource), false);
            PersonalLootTemplate emptyTemplate = empty.personalLootTemplates[0];
            int emptyNextId = empty.nextPickupNetId;
            empty.slots[1] = Guid.Empty;
            empty.MaterializePersonalLoot(emptyTemplate, 1);
            empty.BackfillPersonalLootForLateJoins();
            Check(MaterializedCount(emptyTemplate) == 1 && !MaterializedContains(emptyTemplate, Guid.Empty, 1)
                && empty.fakeCreationOwners.Count == 0 && empty.fakeDefinitions == 1
                && empty.nextPickupNetId == emptyNextId && empty.personalRewardRolls.Count == 0,
                "owner tracking empty identity consumes no mark roll factory call or publication");
            empty.slots[1] = directNewOwner;
            empty.BackfillPersonalLootForLateJoins();
            Check(CountOwner(empty, directNewOwner) == 1 && MaterializedCount(emptyTemplate) == 2,
                "owner tracking empty slot later serves its registered identity");

            for (int pedestal = 0; pedestal < 2; pedestal++)
            {
                string label = "owner tracking " + (pedestal == 0 ? "ground" : "pedestal") + " failure ";
                EtgMultiplayerPlugin plugin = Fresh(2);
                Guid failedOwner = plugin.slots[1];
                plugin.fakeCreationFailures.Add(failedOwner);
                PersonalLootTemplate template;
                try
                {
                    if (pedestal == 0)
                    {
                        PickupObject source = PickupObjectDatabase.GetById(2104);
                        plugin.RegisterPersonalWorldLoot(source, CapturePickupState(source), false);
                        template = plugin.personalLootTemplates[0];
                    }
                    else
                    {
                        template = new PersonalLootTemplate { state = CapturePickupState(PickupObjectDatabase.GetById(2104)),
                            token = "owner-pedestal-failure", pedestalVariant = 1, bossReward = true };
                        plugin.personalLootTemplates.Add(template);
                        plugin.BackfillPersonalLootForLateJoins();
                    }
                }
                catch (InvalidOperationException error)
                {
                    Check(false, label + "null creation must not abort registration: " + error.Message);
                    continue;
                }
                Check(!MaterializedContains(template, failedOwner, 1) && CountOwner(plugin, failedOwner) == 0,
                    label + "failed identity remains unmarked");
                Guid replacement = directNewOwner;
                plugin.slots[1] = replacement;
                plugin.BackfillPersonalLootForLateJoins();
                Check(CountOwner(plugin, replacement) == 1 && CountOwner(plugin, failedOwner) == 0
                    && MaterializedCount(template) == 2 && plugin.fakeDefinitions == 2,
                    label + "replacement identity receives the failed slot copy");
                plugin.fakeCreationFailures.Clear();
                plugin.slots[2] = failedOwner;
                plugin.BackfillPersonalLootForLateJoins();
                Check(CountOwner(plugin, failedOwner) == 1 && CountOwner(plugin, replacement) == 1
                    && MaterializedCount(template) == 3 && plugin.fakeDefinitions == 3,
                    label + "previously failed identity can succeed at another slot");
                int attempts = plugin.fakeCreationOwners.Count;
                plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.fakeCreationOwners.Count == attempts && plugin.fakeDefinitions == 3,
                    label + "both recovered identities materialize only once");
            }

            EtgMultiplayerPlugin waiting = Fresh(2);
            PersonalLootTemplate waitingTemplate = new PersonalLootTemplate {
                state = CapturePickupState(PickupObjectDatabase.GetById(2104)), token = "owner-placement-wait",
                pedestalVariant = 1, bossReward = true };
            waiting.personalLootTemplates.Add(waitingTemplate);
            Guid waitingOwner = waiting.slots[1];
            waiting.fakePedestalPositionAvailable = false;
            Time.unscaledTime = 10f;
            waiting.BackfillPersonalLootForLateJoins();
            Check(!MaterializedContains(waitingTemplate, waitingOwner, 1) && MaterializedCount(waitingTemplate) == 1,
                "owner tracking placement failure releases the waiting identity mark");
            waiting.slots[1] = directNewOwner;
            waiting.fakePedestalPositionAvailable = true;
            Time.unscaledTime = 10.5f;
            waiting.BackfillPersonalLootForLateJoins();
            Check(!MaterializedContains(waitingTemplate, directNewOwner, 1) && MaterializedCount(waitingTemplate) == 1
                && waiting.fakePedestalPositionAttempts == 1 && waiting.fakeCreationOwners.Count == 1
                && waitingTemplate.pedestalPlacementRetryAt == 11f,
                "owner tracking replacement during placement wait remains unmarked until deadline");
            Time.unscaledTime = 11f;
            waiting.BackfillPersonalLootForLateJoins();
            Check(CountOwner(waiting, directNewOwner) == 1 && CountOwner(waiting, waitingOwner) == 0
                && MaterializedContains(waitingTemplate, directNewOwner, 1) && waiting.fakeDefinitions == 2,
                "owner tracking replacement pedestal materializes at the existing deadline");
            waiting.slots[2] = waitingOwner;
            waiting.BackfillPersonalLootForLateJoins();
            Check(CountOwner(waiting, waitingOwner) == 1 && MaterializedCount(waitingTemplate) == 3,
                "owner tracking previous placement failure does not spend that identity entitlement");

            for (int share = 0; share < 2; share++)
            {
                string label = "owner tracking rainbow " + (share == 0 ? "claimed" : "shared") + " ";
                EtgMultiplayerPlugin rainbow = Fresh(2);
                AddMenu(rainbow, 900);
                Guid selectedOwner = rainbow.slots[1];
                NetPickup selected = Entry(rainbow, 1, 1900);
                RainbowLootGroup group = selected.rainbowGroup;
                if (share == 0) RemoteClaim(rainbow, 1, selected);
                else rainbow.CommitPickupSharing(selected);
                foreach (PersonalLootTemplate template in rainbow.personalLootTemplates)
                    Check(MaterializedContains(template, selectedOwner, 1), label + "selection preserves each template mark");
                rainbow.slots[1] = directNewOwner;
                rainbow.slots[2] = selectedOwner;
                int attempts = rainbow.fakeCreationOwners.Count, definitions = rainbow.fakeDefinitions;
                rainbow.BackfillPersonalLootForLateJoins();
                Check(CountOwner(rainbow, directNewOwner) == 8 && rainbow.fakeCreationOwners.Count == attempts + 8
                    && rainbow.fakeDefinitions == definitions + 8,
                    label + "new identity at selected slot receives all eight choices");
                Check(CountOwner(rainbow, selectedOwner) == 0 && group.selectedOwners.Contains(selectedOwner)
                    && !group.selectedOwners.Contains(directNewOwner) && CountOwner(rainbow, 0) == 8,
                    label + "selected old identity moving slots does not regain its menu");
                for (int index = 0; index < 8; index++)
                {
                    NetPickup choice = Entry(rainbow, 1, 1900 + index);
                    Check(choice != null && choice.rainbowGroup == group && choice.state.pickupId == 1900 + index,
                        label + "replacement retains exact menu item=" + index);
                }
                Check(rainbow.personalRewardRolls.Count == 0,
                    label + "identity replacement never uses independent reward rolls");
                attempts = rainbow.fakeCreationOwners.Count;
                rainbow.BackfillPersonalLootForLateJoins();
                Check(rainbow.fakeCreationOwners.Count == attempts,
                    label + "replacement and selected identities remain idempotent");
                if (share != 0)
                    Check(rainbow.netPickupsById[selected.netId] == selected && selected.owner == Guid.Empty
                        && !selected.pickup.destroyed, label + "original shared choice survives identity replacement");
            }
            Console.WriteLine("OWNER_TRACKING checks=" + (checks - initialChecks) + " failures=" + (failures - initialFailures));
        }

        private static void RunPersonalLootTokenTests()
        {
            int initialChecks = checks, initialFailures = failures;
            for (int rewardKind = 0; rewardKind < 3; rewardKind++)
            {
                string prefix = new string[] { "world:", "boss:", "pedestal:" }[rewardKind];
                string label = "reward token " + prefix + " ";
                EtgMultiplayerPlugin plugin = Fresh(2);
                plugin.hostFloorCounter = 7;
                PickupObject first = FakePickup(6104, 2, PickupObject.ItemQuality.A);
                PickupObject second = FakePickup(6104, 2, PickupObject.ItemQuality.A);
                first.transform.position = new Vector3(4.1f, 6.1f, 0);
                second.transform.position = new Vector3(4.2f, 6.2f, 0);
                PickupObjectDatabase.Instance.byId[6104] = first;
                RewardPedestal firstPedestal = new RewardPedestal { contents = first };
                RewardPedestal secondPedestal = new RewardPedestal { contents = second };
                new GameObject().Attach(firstPedestal);
                new GameObject().Attach(secondPedestal);
                firstPedestal.transform.position = first.transform.position;
                secondPedestal.transform.position = second.transform.position;
                if (rewardKind == 2) BossPedestalContentsPostfix(firstPedestal);
                else plugin.RegisterPersonalWorldLoot(first, CapturePickupState(first), rewardKind == 1);
                PersonalLootTemplate firstTemplate = plugin.personalLootTemplates[0];
                Dictionary<int, int> firstRolls = plugin.personalRewardRolls[firstTemplate.token];
                string firstToken = firstTemplate.token;
                Check(plugin.personalLootSequence == 1 && firstToken == prefix + "7:1",
                    label + "first admitted template consumes one floor-scoped sequence");
                if (rewardKind == 2) BossPedestalContentsPostfix(secondPedestal);
                else plugin.RegisterPersonalWorldLoot(second, CapturePickupState(second), rewardKind == 1);
                PersonalLootTemplate secondTemplate = plugin.personalLootTemplates[1];
                Dictionary<int, int> secondRolls = plugin.personalRewardRolls[secondTemplate.token];
                Check(firstTemplate.token != secondTemplate.token && plugin.personalRewardRolls.Count == 2
                    && !ReferenceEquals(firstRolls, secondRolls),
                    label + "distinct same-half-cell same-item objects have independent tokens and caches");
                Check(plugin.personalLootSequence == 2 && secondTemplate.token == prefix + "7:2",
                    label + "second distinct template advances the shared sequence");
                Check(firstRolls.Count == 1 && secondRolls.Count == 1
                    && firstRolls.ContainsKey(1) && secondRolls.ContainsKey(1),
                    label + "each reward caches its own per-slot draw without requiring different item results");
                Check(CountOwner(plugin, 0) == 2 && CountOwner(plugin, 1) == 2 && plugin.fakeDefinitions == 4,
                    label + "both objects produce their own host and remote rewards");
                if (rewardKind == 2)
                    Check(plugin.convertedBossPedestals.Count == 2 && firstTemplate.pedestal == firstPedestal
                        && secondTemplate.pedestal == secondPedestal && firstTemplate.pedestalVariant == 1
                        && secondTemplate.pedestalVariant == 1,
                        label + "real boss postfix records both distinct native pedestals");
                int sequence = plugin.personalLootSequence, attempts = plugin.fakeCreationOwners.Count;
                int nextId = plugin.nextPickupNetId;
                if (rewardKind == 2) BossPedestalContentsPostfix(firstPedestal);
                else plugin.RegisterPersonalWorldLoot(first, CapturePickupState(first), rewardKind == 1);
                Check(plugin.personalLootSequence == sequence && plugin.personalLootTemplates.Count == 2
                    && plugin.fakeCreationOwners.Count == attempts && plugin.fakeDefinitions == 4
                    && plugin.nextPickupNetId == nextId && plugin.personalRewardRolls.Count == 2,
                    label + "successful object registration repeated does not consume another sequence");

                plugin.slots[2] = new Guid("00000000-0000-0000-0000-000000000003");
                plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.personalLootSequence == sequence && plugin.personalLootTemplates.Count == 2
                    && firstTemplate.token == firstToken && plugin.personalRewardRolls[firstToken] == firstRolls
                    && plugin.personalRewardRolls[secondTemplate.token] == secondRolls
                    && firstRolls.ContainsKey(2) && secondRolls.ContainsKey(2) && CountOwner(plugin, 2) == 2,
                    label + "late join fills each existing token without authoring another reward");
                plugin.ClearPickupState();
                Check(plugin.personalLootSequence == 0 && plugin.personalLootTemplates.Count == 0
                    && plugin.personalRewardRolls.Count == 0 && plugin.convertedBossPedestals.Count == 0,
                    label + "floor teardown clears sequence templates and reward caches");
                plugin.hostFloorCounter = 8;
                first = FakePickup(6104, 2, PickupObject.ItemQuality.A);
                first.transform.position = new Vector3(4.1f, 6.1f, 0);
                firstPedestal = new RewardPedestal { contents = first };
                new GameObject().Attach(firstPedestal);
                firstPedestal.transform.position = first.transform.position;
                if (rewardKind == 2) BossPedestalContentsPostfix(firstPedestal);
                else plugin.RegisterPersonalWorldLoot(first, CapturePickupState(first), rewardKind == 1);
                PersonalLootTemplate nextFloor = plugin.personalLootTemplates[0];
                Check(plugin.personalLootSequence == 1 && nextFloor.token == prefix + "8:1"
                    && nextFloor.token != firstToken,
                    label + "new floor changes the draw token after sequence reset at the same position");
                Check(plugin.personalRewardRolls.Count == 1
                    && !ReferenceEquals(plugin.personalRewardRolls[nextFloor.token], firstRolls),
                    label + "new floor owns a fresh cache rather than the previous reward cache");

                plugin = Fresh(2);
                PickupObject failingSource = PickupObjectDatabase.GetById(2204);
                RewardPedestal failingPedestal = new RewardPedestal { contents = failingSource };
                new GameObject().Attach(failingPedestal);
                plugin.fakeCreationFailures.Add(plugin.slots[1]);
                try
                {
                    if (rewardKind == 2) BossPedestalContentsPostfix(failingPedestal);
                    else plugin.RegisterPersonalWorldLoot(failingSource, CapturePickupState(failingSource), rewardKind == 1);
                }
                catch (InvalidOperationException error)
                {
                    Check(false, label + "failed creation must retain a retryable template: " + error.Message);
                    continue;
                }
                PersonalLootTemplate failedTemplate = plugin.personalLootTemplates[0];
                string failedToken = failedTemplate.token;
                Dictionary<int, int> failedRolls = plugin.personalRewardRolls[failedToken];
                int failedPickupId = failedRolls[1];
                sequence = plugin.personalLootSequence;
                plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.personalLootSequence == sequence && plugin.personalLootTemplates.Count == 1
                    && failedTemplate.token == failedToken && plugin.personalRewardRolls[failedToken] == failedRolls
                    && failedRolls[1] == failedPickupId && plugin.fakeCreationPickupIds[plugin.fakeCreationPickupIds.Count - 1] == failedPickupId
                    && CountOwner(plugin, 1) == 0 && plugin.fakeDefinitions == 1,
                    label + "persistent factory failure reuses the original token cache and item id");
                plugin.fakeCreationFailures.Clear();
                plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.personalLootSequence == sequence && plugin.personalLootTemplates.Count == 1
                    && failedTemplate.token == failedToken && plugin.personalRewardRolls[failedToken] == failedRolls
                    && Entry(plugin, 1, failedPickupId) != null && CountOwner(plugin, 1) == 1
                    && plugin.fakeDefinitions == 2,
                    label + "recovery materializes the cached item without a new reward token");
                attempts = plugin.fakeCreationOwners.Count;
                plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.personalLootSequence == sequence && plugin.fakeCreationOwners.Count == attempts
                    && plugin.fakeDefinitions == 2, label + "completed retry is idempotent");
            }

            EtgMultiplayerPlugin mixed = Fresh(2);
            mixed.hostFloorCounter = 12;
            for (int index = 0; index < 4; index++)
            {
                PickupObject source = FakePickup(6204, 2, PickupObject.ItemQuality.A);
                PickupObjectDatabase.Instance.byId[6204] = source;
                source.transform.position = new Vector3(3.1f, 5.1f, 0);
                if (index % 2 == 0) mixed.RegisterPersonalWorldLoot(source, CapturePickupState(source), index == 2);
                else
                {
                    RewardPedestal pedestal = new RewardPedestal { contents = source };
                    new GameObject().Attach(pedestal);
                    pedestal.transform.position = source.transform.position;
                    BossPedestalContentsPostfix(pedestal);
                }
            }
            Check(mixed.personalLootSequence == 4 && mixed.personalLootTemplates.Count == 4
                && mixed.personalLootTemplates[0].token == "world:12:1"
                && mixed.personalLootTemplates[1].token == "pedestal:12:2"
                && mixed.personalLootTemplates[2].token == "boss:12:3"
                && mixed.personalLootTemplates[3].token == "pedestal:12:4",
                "reward token ground and two interleaved pedestals share one monotonic authoring sequence");
            Check(mixed.personalRewardRolls.Count == 4 && mixed.convertedBossPedestals.Count == 2
                && CountOwner(mixed, 0) == 4 && CountOwner(mixed, 1) == 4,
                "reward token mixed authoring keeps four independent caches and owner rewards");
            Console.WriteLine("REWARD_TOKEN checks=" + (checks - initialChecks) + " failures=" + (failures - initialFailures));
        }

        public static int RunRainbowTests()
        {
            EtgMultiplayerPlugin plugin = Fresh(4);
            AddMenu(plugin, 0);
            Check(plugin.netPickupsById.Count == 32, "four owners receive eight choices each");
            for (int slot = 0; slot < 4; slot++)
                for (int index = 0; index < 8; index++)
                {
                    NetPickup entry = Entry(plugin, slot, 1000 + index);
                    Check(entry != null, "exact menu ID owner=" + slot + " item=" + index);
                    if (entry == null) continue;
                    Check(entry.state.pickupId == 1000 + index && entry.state.flags == 6
                        && (int)entry.state.extra[0] == 1000 + index, "source flags and extra travel unchanged");
                    byte expectedKind = index % 2 == 0 ? (byte)1 : index % 4 == 1 ? (byte)2 : (byte)3;
                    Check(entry.state.kind == expectedKind, "source kind remains gun or native item");
                    Check(entry.rainbowGroup != null, "every choice links to the original group");
                }
            if (failures != 0)
            {
                Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
                return 1;
            }
            NetPickup original = Entry(plugin, 0, 1000);
            plugin.canAcquire = false;
            plugin.FilterEquipmentPickup(original.pickup, GameManager.Instance.PrimaryPlayer);
            Check(CountOwner(plugin, 0) == 8 && plugin.fakeAcquisitions == 0, "failed native acquisition spends no budget");
            plugin.canAcquire = true;
            for (int slotIndex = 0; slotIndex < 4; slotIndex++)
            {
                int slot = new int[] { 2, 0, 3, 1 }[slotIndex];
                NetPickup choice = Entry(plugin, slot, 1000 + slot);
                if (choice == null) { Check(false, "choice remains available until its owner selects"); continue; }
                int before = plugin.fakeBroadcasts.Count;
                if (slot == 0) plugin.FilterEquipmentPickup(choice.pickup, GameManager.Instance.PrimaryPlayer);
                else RemoteClaim(plugin, slot, choice);
                Check(CountOwner(plugin, slot) == 0, "one successful choice retires only this owner menu");
                Check(plugin.fakeBroadcasts.Count - before == 8, "one winner and seven no-grantee terminals");
                int winners = 0, removals = 0;
                for (int packetIndex = before; packetIndex < plugin.fakeBroadcasts.Count; packetIndex++)
                {
                    byte[] packet = plugin.fakeBroadcasts[packetIndex];
                    if (packet[22] == slot) winners++;
                    if (packet[22] == 255) removals++;
                    Check(DecodePickupState(packet, PickupHeaderSize, packet.Length - PickupHeaderSize) != null,
                        "existing terminal payload still decodes");
                }
                Check(winners == 1 && removals == 7, "withdrawals never grant another item");
                if (slot == 0) plugin.FilterEquipmentPickup(choice.pickup, GameManager.Instance.PrimaryPlayer);
                else RemoteClaim(plugin, slot, choice);
                Check(plugin.fakeBroadcasts.Count == before + 8, "duplicate choice sends no new terminal");
                Check(plugin.netPickupsById.Count == (3 - slotIndex) * 8, "other owners remain untouched");
            }
            Check(plugin.fakeAcquisitions == 1 && LootEngine.notes == 1, "host acquires once and makes one native note model");

            plugin = Fresh(4);
            AddMenu(plugin, 600);
            for (int slot = 0; slot < 4; slot++)
            {
                NetPickup sameChoice = Entry(plugin, slot, 1600);
                if (slot == 0) plugin.FilterEquipmentPickup(sameChoice.pickup, GameManager.Instance.PrimaryPlayer);
                else RemoteClaim(plugin, slot, sameChoice);
                Check(CountOwner(plugin, slot) == 0, "different owners may select the same original item");
                Check(plugin.netPickupsById.Count == (3 - slot) * 8, "same item choices do not affect later owners");
            }

            plugin = Fresh(2);
            AddMenu(plugin, 100);
            NetPickup removed = Entry(plugin, 1, 1100);
            plugin.CommitHostPickup(removed, 255);
            Check(CountOwner(plugin, 1) == 7 && removed.rainbowGroup.selectedOwners.Count == 0,
                "ambient withdrawal is not a player choice");
            NetPickup share = Entry(plugin, 1, 1101);
            int beforeShare = plugin.fakeBroadcasts.Count;
            plugin.CommitPickupSharing(share);
            Check(share.owner == Guid.Empty && share.rainbowGroup == null, "chosen item can become shared");
            Check(CountOwner(plugin, 1) == 0 && CountOwner(plugin, 0) == 8, "sharing consumes only original owner's budget");
            Check(plugin.fakeBroadcasts.Count == beforeShare + 6, "sharing retires remaining six after an ambient removal");
            plugin.CommitPickupSharing(share);
            RemoteClaim(plugin, 1, share);
            Check(CountOwner(plugin, 0) == 8, "subsequent shared claim cannot spend another menu");
            Check(plugin.fakeBroadcasts.Count == beforeShare + 7, "shared item has only its own later winner terminal");
            plugin.slots[2] = new Guid("00000000-0000-0000-0000-000000000003");
            plugin.BackfillPersonalLootForLateJoins();
            Check(CountOwner(plugin, 2) == 8, "new late-registered owner receives the same original menu");
            foreach (PersonalLootTemplate template in plugin.personalLootTemplates) ForgetMaterialized(template, plugin.slots[1], 1);
            plugin.BackfillPersonalLootForLateJoins();
            Check(CountOwner(plugin, 1) == 0 && CountOwner(plugin, 2) == 8, "already-selected owner is not given a second menu");

            plugin = Fresh(2);
            AddMenu(plugin, 400);
            NetPickup rejected = Entry(plugin, 1, 1400);
            int beforeRejects = plugin.fakeRejects;
            RemoteClaim(plugin, 1, Entry(plugin, 0, 1401));
            Check(plugin.fakeRejects == beforeRejects + 1 && CountOwner(plugin, 0) == 8,
                "a remote cannot select another owner's private candidate");
            plugin.reachable = false;
            RemoteClaim(plugin, 1, rejected);
            Check(plugin.fakeRejects == beforeRejects + 2 && CountOwner(plugin, 1) == 8,
                "an unreachable claim preserves the entire choice budget");
            plugin.reachable = true;
            RemoteClaim(plugin, 1, rejected);
            RemoteClaim(plugin, 1, rejected);
            Check(plugin.fakeResends == 1 && CountOwner(plugin, 1) == 0,
                "accepted duplicate uses the existing outcome resend");

            plugin = Fresh(2);
            AddMenu(plugin, 500);
            NetPickup hostShare = Entry(plugin, 0, 1500);
            plugin.CommitPickupSharing(hostShare);
            Check(CountOwner(plugin, 0) == 0 && CountOwner(plugin, 1) == 8 && LootEngine.notes == 1,
                "host sharing selects one item and leaves the other menu intact");
            RemoteClaim(plugin, 1, hostShare);
            Check(CountOwner(plugin, 1) == 8 && LootEngine.notes == 1,
                "receiving a teammate's chosen gift does not consume the recipient's own choice");

            plugin = Fresh(2);
            AddMenu(plugin, 200);
            AddMenu(plugin, 300);
            NetPickup oneGroup = Entry(plugin, 1, 1200);
            RemoteClaim(plugin, 1, oneGroup);
            Check(CountOwner(plugin, 1) == 8 && Entry(plugin, 1, 1300) != null, "distinct rainbow groups do not share budgets");
            Check(CountOwner(plugin, 0) == 16, "other owner keeps both menus");
            plugin.ClearPickupState();
            Check(plugin.netPickupsById.Count == 0 && plugin.personalLootTemplates.Count == 0,
                "floor teardown releases live entries and group-bearing templates");

            plugin = Fresh(2);
            PickupObject ordinary = FakePickup(5010, 1, PickupObject.ItemQuality.A);
            PickupObjectDatabase.Instance.byId[5010] = ordinary;
            plugin.RegisterPersonalWorldLoot(ordinary, CapturePickupState(ordinary), false);
            NetPickup ordinaryCopy = null;
            foreach (NetPickup entry in plugin.netPickupsById.Values) if (entry.owner == plugin.slots[1]) ordinaryCopy = entry;
            Check(ordinaryCopy != null && ordinaryCopy.pickupObjectId != 5010 && ordinaryCopy.rainbowGroup == null,
                "ordinary rewards retain independent per-kind rerolls");
            plugin.ResetPickupSession();
            Check(plugin.pickupOutcomes.Count == 0 && plugin.retiredPickupObjects.Count == 0,
                "session reset retains original terminal lifecycle");
            IEnumerator marker = new object[0].GetEnumerator(), unchanged = marker;
            plugin.sessionStarted = false;
            Check(RainbowLootProcessingPrefix(null, null, ref unchanged) && unchanged == marker, "offline factory remains native");
            plugin.sessionStarted = true;
            plugin.client = true;
            Check(RainbowLootProcessingPrefix(null, null, ref unchanged) && unchanged == marker, "client factory remains native");
            Instance = null;
            Check(RainbowLootProcessingPrefix(null, null, ref unchanged), "absent plugin remains native");
            RunPersonalLootRetryTests();
            RunPersonalLootOwnerTests();
            RunPersonalLootTokenTests();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class RainbowLootTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunRainbowTests(); }
}
