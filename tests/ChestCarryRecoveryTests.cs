using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static GameObject Instantiate(GameObject source, Vector2 position, Quaternion rotation)
        {
            PickupObject pickup = (PickupObject)Activator.CreateInstance(source.pickup.GetType());
            pickup.PickupObjectId = source.pickup.PickupObjectId;
            return pickup.gameObject;
        }
        public static void Destroy(GameObject target) { target.destroyed = true; }
    }
    public class GameObject
    {
        public PickupObject pickup;
        public bool destroyed;
        public T GetComponent<T>() where T : class { return pickup as T; }
    }
    public struct Vector2 { public float x, y; }
    public struct Vector3 { public float x, y; }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Time { public static float unscaledTime; }
    public static class Random { public static float value = 0.75f; }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second)
    { return new IntVector2(first.x + second.x, first.y + second.y); }
    public static IntVector2 operator *(IntVector2 cell, int scale)
    { return new IntVector2(cell.x * scale, cell.y * scale); }
}
public delegate bool CellValidator(IntVector2 cell);
namespace Pathfinding { public enum CellTypes { FLOOR } }
namespace Dungeonator
{
    public enum CellType { FLOOR, PIT }
    public class Cell { public CellType type; public bool isOccupied; }
    public class RoomHandler
    {
        public bool CanPlace = true;
        public IntVector2? GetRandomAvailableCell(IntVector2 size, Pathfinding.CellTypes types,
            bool canPassOccupied, CellValidator cellValidator)
        { return CanPlace ? new IntVector2?(new IntVector2(10, 20)) : null; }
    }
    public class DungeonData
    {
        public RoomHandler Entrance = new RoomHandler();
        public Cell this[IntVector2 cell] { get { return new Cell(); } }
        public bool CheckInBoundsAndValid(IntVector2 cell) { return true; }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
}
public enum CustomSynergyType { DOUBLE_TELEPORTERS }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public enum LevelOverrideState { NONE, CHARACTER_PAST }
    public LevelOverrideState CurrentLevelOverrideState;
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon = new Dungeon();
}
public class PlayerController
{
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public Vector2 CenterPosition;
    public bool DoubleTeleporters;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return DoubleTeleporters; }
}
public class PickupObject
{
    public enum ItemQuality { COMMON, D, C, B, A, S }
    public int PickupObjectId;
    public bool HasBeenStatProcessed, HasProcessedStatMods;
    public readonly GameObject gameObject;
    public PickupObject() { gameObject = new GameObject { pickup = this }; }
    public virtual void Pickup(PlayerController player) { }
    public virtual void MidGameDeserialize(List<object> data) { }
}
public class PassiveItem : PickupObject { private bool m_pickedUpThisRun; }
public class PlayerItem : PickupObject
{
    private bool m_pickedUpThisRun;
    public bool ForceAsExtant;
    public PlayerController LastOwner;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown, numberOfUses;
    public override void Pickup(PlayerController player)
    {
        LastOwner = player;
        m_pickedUpThisRun = true;
        player.activeItems.Add(this);
    }
}
public class MetronomeItem : PassiveItem { }
public class Gun : PickupObject
{
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, IsMinusOneGun, CanBeDropped, CanBeSold;
    public int ammo, ClipShotsRemaining, ClipCapacity;
    public readonly List<int> DuctTapeMergedGunIDs = new List<int>();
}
public class CurrencyPickup : PickupObject { public int currencyValue; }
public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { Full, Half, Spread } public AmmoPickupMode mode; }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public static class DuctTapeItem
{
    public static void DuctTapeGuns(Gun source, Gun target) { target.DuctTapeMergedGunIDs.Add(source.PickupObjectId); }
}
public static class PickupObjectDatabase
{
    public static readonly ChestTeleporterItem Template = new ChestTeleporterItem { PickupObjectId = 573 };
    public static PickupObject GetById(int identifier) { return identifier == 573 ? Template : null; }
}
public class Chest
{
    public readonly Transform transform = new Transform();
    public class Transform { public Vector3 position; }
}
public partial class CachedChestData
{
    public static int SpawnCalls;
    public void SpawnChest(IntVector2 cell) { SpawnCalls++; }
}
public partial class ChestTeleporterItem : PlayerItem
{
    private readonly List<CachedChestData> m_chestos = new List<CachedChestData>();
    private bool m_isSpawning;
    public static int NativeLaunches;
    public List<CachedChestData> Cached { get { return m_chestos; } }
    public bool IsSpawning { get { return m_isSpawning; } }
    private IEnumerator LaunchChestSpawns()
    {
        if (m_isSpawning) yield break;
        NativeLaunches++;
        foreach (CachedChestData chest in m_chestos) chest.SpawnChest(IntVector2.Zero);
        m_chestos.Clear();
        yield break;
    }
    public void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } }
    public static RoomHandler FindBossFoyer() { return GameManager.Instance.Dungeon.data.Entrance; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { public int assignedSlot; public PeerHandle handle; }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool IsClient;
        private byte mySlot;
        private int myFloor = 5, hostFloorCounter = 5;
        private uint chestCarryRequestCounter;
        private const byte EnvironmentChest = 5;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly PeerHandle manualPeer = new PeerHandle();
        private bool HasManualPeer { get { return true; } }
        private sealed class NpcPersonalChestData : CachedChestData
        { public NpcPersonalChestData(string value) : base(value) { } }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private static int EnvironmentId(byte kind, Chest chest) { return 1; }
        private void PublishChestCarrySource(Chest chest, ChestCarryWire.Record record, int slot,
            uint token, ChestTeleporterItem item)
        { throw new NotSupportedException("Source retirement is outside recovery scope."); }
        private void LogBoth(string message) { }
        private static void RequireRecovery(bool condition, string message)
        { if (!condition) throw new InvalidDataException(message); }
        private static int checks, failures, errors;

        private static void Check(bool condition, string label)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + label);
        }

        private static EtgMultiplayerPlugin Scene(bool client)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, mySlot = client ? (byte)1 : (byte)0 };
            Instance = plugin;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            CachedChestData.SpawnCalls = ChestTeleporterItem.NativeLaunches = 0;
            Time.unscaledTime = 10;
            chestCarryAuthorityEnabled = true;
            return plugin;
        }

        private static RecoveryEquipment Saved(int count)
        {
            PickupState state = new PickupState { pickupId = 573, kind = 3, flags = 1 };
            state.extra.Add(count);
            for (int index = 0; index < count; index++) state.extra.Add("D|False|False|False|False");
            return new RecoveryEquipment { state = state };
        }

        private int RegisteredChests()
        {
            int count = 0;
            foreach (HostChestCarry entry in hostChestCarries.Values) count += entry.localData.Count;
            return count;
        }

        private int AnnouncedChests()
        {
            int count = 0;
            foreach (PendingChestCarry entry in pendingChestCarries.Values) count += entry.chests.Count;
            return count;
        }

        private void ProcessRegistered()
        {
            int budget = ChestCarrySpawnsPerFrame;
            foreach (HostChestCarry entry in hostChestCarries.Values)
            {
                int used = ProcessHostCarry(entry, budget);
                budget -= used;
                if (budget == 0) break;
            }
        }

        private static void TwoStageRecovery(bool client, int count)
        {
            EtgMultiplayerPlugin plugin = Scene(client);
            RecoveryEquipment saved = Saved(count);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            plugin.applyingPickupState = true;
            ChestTeleporterItem restored = (ChestTeleporterItem)plugin.CreateRecoveryItem(saved, player);
            CachedChestData first = restored.Cached[0];
            Check(restored.Cached.Count == count, "two-stage creation restores cache data");
            Check(plugin.RegisteredChests() == 0 && plugin.AnnouncedChests() == 0,
                "two-stage creation has no carry registration");
            Check(plugin.MountRecoveryItem(restored, saved, player), "two-stage mount completes");
            Check(ReferenceEquals(restored.LastOwner, player) && player.activeItems.Contains(restored),
                "real MountRecoveryItem gives final deserialize an actually held carrier");
            Check(plugin.RegisteredChests() == 0 && plugin.AnnouncedChests() == 0,
                "two-stage mount waits for final deserialize");
            plugin.DeserializeRecoveryItem(restored, saved);
            plugin.applyingPickupState = false;
            Check(restored.Cached.Count == count && !ReferenceEquals(first, restored.Cached[0]),
                "native second deserialize clears and recreates cache references");
            Check(ChestTeleporterItem.NativeLaunches == 0 && !restored.IsSpawning,
                "two-stage native immediate launch suppressed and flag restored");
            if (client)
            {
                Check(plugin.pendingChestCarries.Count == 1 && plugin.AnnouncedChests() == count,
                    "two-stage client announces final data once");
                foreach (PendingChestCarry entry in plugin.pendingChestCarries.Values)
                    Check(ReferenceEquals(entry.chests[0], restored.Cached[0]),
                        "two-stage pending owns final cache reference");
            }
            else
            {
                Check(plugin.RegisteredChests() == count, "two-stage host registers final data once");
                List<CachedChestData> finalData = new List<CachedChestData>(restored.Cached);
                foreach (HostChestCarry entry in plugin.hostChestCarries.Values)
                    Check(finalData.Contains(entry.localData[0]), "two-stage registry owns final cache references");
                plugin.ProcessRegistered();
                Check(CachedChestData.SpawnCalls == count && plugin.chestCarrySpawned == count,
                    "two-stage real ProcessHostCarry spawns exact cache count");
                Check(restored.Cached.Count == 0 && plugin.chestCarryResolvesSent == count,
                    "two-stage processing consumes final cache and publishes each result once");
                plugin.ProcessRegistered();
                Check(CachedChestData.SpawnCalls == count, "resolved host entries do not spawn twice");
            }
        }

        private static void GroundTransfer(bool client)
        {
            EtgMultiplayerPlugin plugin = Scene(client);
            RecoveryEquipment saved = Saved(2);
            ChestTeleporterItem ground = new ChestTeleporterItem { PickupObjectId = 573, ForceAsExtant = true };
            plugin.ApplyPickupState(ground, saved.state, false);
            CachedChestData data = ground.Cached[0];
            Check(plugin.RegisteredChests() == 0 && plugin.AnnouncedChests() == 0,
                "network ground cache application has no carry registration");
            ground.Pickup(GameManager.Instance.PrimaryPlayer);
            Check(ReferenceEquals(ground.LastOwner, GameManager.Instance.PrimaryPlayer)
                && GameManager.Instance.PrimaryPlayer.activeItems.Contains(ground),
                "network ground acquisition establishes actual holder before inventory state");
            plugin.ApplyPickupState(ground, saved.state, true, acquired: true);
            Check(ReferenceEquals(data, ground.Cached[0]), "network acquisition retains deserialized ground cache");
            Check(client ? plugin.AnnouncedChests() == 2 : plugin.RegisteredChests() == 2,
                "network ground recipient takes over both identical chests");
            plugin.ApplyPickupState(ground, saved.state, true, acquired: true);
            Check(client ? plugin.AnnouncedChests() == 2 && plugin.pendingChestCarries.Count == 1
                : plugin.RegisteredChests() == 2, "repeat inventory state does not duplicate carry ownership");
            if (!client)
            {
                plugin.ProcessRegistered();
                Check(CachedChestData.SpawnCalls == 2 && ground.Cached.Count == 0,
                    "network recipient real processing consumes exactly two caches");
            }
        }

        private static void NativeLoad(bool client)
        {
            EtgMultiplayerPlugin plugin = Scene(client);
            ChestTeleporterItem held = new ChestTeleporterItem();
            held.Pickup(GameManager.Instance.PrimaryPlayer);
            held.MidGameDeserialize(new List<object>(Saved(2).state.extra));
            Check(client ? plugin.AnnouncedChests() == 2 : plugin.RegisteredChests() == 2,
                "native held load keeps carry takeover");
            Check(ChestTeleporterItem.NativeLaunches == 0 && !held.IsSpawning,
                "native held load defers original spawning");
            if (!client)
            {
                plugin.ProcessRegistered();
                Check(CachedChestData.SpawnCalls == 2 && held.Cached.Count == 0,
                    "native held load processes two identical caches");
            }
        }

        private static void DistinctItems()
        {
            EtgMultiplayerPlugin plugin = Scene(false);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            for (int index = 0; index < 2; index++)
            {
                ChestTeleporterItem item = new ChestTeleporterItem { ForceAsExtant = true };
                plugin.ApplyPickupState(item, Saved(1).state, false);
                item.Pickup(player);
                plugin.ApplyPickupState(item, Saved(1).state, true, acquired: true);
            }
            Check(plugin.RegisteredChests() == 2, "separate identical carriers both register");
            plugin.ProcessRegistered();
            Check(CachedChestData.SpawnCalls == 2, "separate identical carriers both spawn");
        }

        private static void PlacementFailure()
        {
            EtgMultiplayerPlugin plugin = Scene(false);
            RecoveryEquipment saved = Saved(1);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            plugin.applyingPickupState = true;
            ChestTeleporterItem item = (ChestTeleporterItem)plugin.CreateRecoveryItem(saved, player);
            plugin.MountRecoveryItem(item, saved, player);
            plugin.DeserializeRecoveryItem(item, saved);
            plugin.applyingPickupState = false;
            GameManager.Instance.Dungeon.data.Entrance.CanPlace = false;
            plugin.ProcessRegistered();
            Check(CachedChestData.SpawnCalls == 0 && item.Cached.Count == 1 && plugin.chestCarryFailed == 1,
                "failed placement retains exactly one final cache");
        }

        private static void FailedDeserialize()
        {
            EtgMultiplayerPlugin plugin = Scene(false);
            RecoveryEquipment saved = Saved(1);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            plugin.applyingPickupState = true;
            ChestTeleporterItem item = (ChestTeleporterItem)plugin.CreateRecoveryItem(saved, player);
            plugin.MountRecoveryItem(item, saved, player);
            saved.state.extra[1] = "invalid-cache";
            bool rejected = false;
            try { plugin.DeserializeRecoveryItem(item, saved); }
            catch (InvalidDataException) { rejected = true; }
            plugin.applyingPickupState = false;
            Check(rejected && plugin.RegisteredChests() == 0,
                "failed final deserialize leaves no provisional carry entry");
        }

        private static void NativePassthrough()
        {
            EtgMultiplayerPlugin plugin = Scene(false);
            plugin.sessionStarted = false;
            ChestTeleporterItem item = new ChestTeleporterItem();
            item.Pickup(GameManager.Instance.PrimaryPlayer);
            item.MidGameDeserialize(new List<object>(Saved(1).state.extra));
            Check(ChestTeleporterItem.NativeLaunches == 1 && CachedChestData.SpawnCalls == 1,
                "offline native deserialize retains its original launch");
            plugin = Scene(false);
            chestCarryAuthorityEnabled = false;
            item = new ChestTeleporterItem();
            item.Pickup(GameManager.Instance.PrimaryPlayer);
            item.MidGameDeserialize(new List<object>(Saved(1).state.extra));
            Check(ChestTeleporterItem.NativeLaunches == 1 && CachedChestData.SpawnCalls == 1,
                "disabled carry authority retains native launch");
            chestCarryAuthorityEnabled = true;
        }

        private static void Run(Action action, string label)
        {
            try { action(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + label + " " + error); }
        }

        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.tests.chest-carry-recovery");
            harmony.Patch(AccessTools.Method(typeof(ChestTeleporterItem), "MidGameDeserialize"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ChestCarryMidGamePrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ChestCarryMidGamePostfix"));
            Run(delegate { TwoStageRecovery(false, 1); }, "host-single");
            Run(delegate { TwoStageRecovery(false, 2); }, "host-identical-pair");
            Run(delegate { TwoStageRecovery(true, 2); }, "client-identical-pair");
            Run(delegate { GroundTransfer(false); }, "host-ground-transfer");
            Run(delegate { GroundTransfer(true); }, "client-ground-transfer");
            Run(delegate { NativeLoad(false); }, "host-native-load");
            Run(delegate { NativeLoad(true); }, "client-native-load");
            Run(DistinctItems, "distinct-carriers");
            Run(PlacementFailure, "placement-failure");
            Run(FailedDeserialize, "deserialize-failure");
            Run(NativePassthrough, "native-passthrough");
            Console.WriteLine("CHEST_CARRY_RECOVERY checks=" + checks + " failures=" + failures + " errors=" + errors);
            return failures == 0 && errors == 0 ? 0 : 1;
        }
    }
}
