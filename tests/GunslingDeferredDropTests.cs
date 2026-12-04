using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { value.destroyed = true; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        public string name;
        public bool activeInHierarchy = true;
        public Scene scene;
        public readonly Transform transform = new Transform();
        private readonly List<Component> components = new List<Component>();
        public T AddComponent<T>() where T : Component, new()
        { T result = new T(); result.gameObject = this; components.Add(result); return result; }
        public T GetComponent<T>() where T : class
        { foreach (Component component in components) if (component is T) return component as T; return null; }
    }
    public struct Scene { public bool IsValid() { return true; } }
    public class Transform { public Vector3 position; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3 { x = value.x, y = value.y }; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public static class Time { public static float unscaledTime; }
    public static class Resources
    {
        public static PlayMakerFSM[] machines;
        public static T[] FindObjectsOfTypeAll<T>() where T : class { return machines as T[]; }
    }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}
namespace Dungeonator
{
    public enum CellType { WALL, PIT, FLOOR }
    public class CellData
    {
        public CellType type;
        public bool isOccupied, containsTrap, isExitCell;
        public RoomHandler parentRoom;
    }
    public class RoomArea { public IntVector2 basePosition, dimensions; }
    public class RoomHandler { public RoomArea area = new RoomArea(); public RoomHandler injectionTarget; }
    public class DungeonData
    {
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
        public readonly CellData[,] cells = new CellData[12, 12];
        public int reads;
        public bool CheckInBoundsAndValid(int horizontal, int vertical)
        { return horizontal >= 0 && horizontal < 12 && vertical >= 0 && vertical < 12 && cells[horizontal, vertical] != null; }
        public CellData this[int horizontal, int vertical] { get { reads++; return cells[horizontal, vertical]; } }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
}
namespace HutongGames.PlayMaker
{
    public class FsmInt { public int Value; }
    public class FsmString { public string Value; }
    public class FsmStateAction { }
    public class FsmState { public FsmStateAction[] Actions = new FsmStateAction[0]; }
    public class FsmVariables
    {
        private readonly Dictionary<string, FsmString> strings = new Dictionary<string, FsmString>();
        private readonly FsmInt integer = new FsmInt();
        public FsmInt GetFsmInt(string name) { return integer; }
        public FsmString GetFsmString(string name)
        { FsmString value; if (!strings.TryGetValue(name, out value)) strings.Add(name, value = new FsmString()); return value; }
    }
    public class Fsm
    {
        public bool Initialized = true, Started = true, RestartOnEnable = true;
        public readonly FsmVariables Variables = new FsmVariables();
        public FsmState[] States = new FsmState[0];
        public string state;
        public void Init(PlayMakerFSM machine) { Initialized = true; }
        public void Start() { Started = true; }
        public void Stop() { Started = false; }
        public void SetState(string value) { state = value; }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    public class CheckGunslingChallengeComplete : FsmStateAction { public Gun GunToUsePrefab, GunToUse; }
    public class SelectGunslingGun : FsmStateAction { public GameObject SelectedObject; }
}
public class PlayMakerFSM : Component
{
    public bool enabled = true;
    public string FsmName = "Dungeon FSM";
    public readonly Fsm Fsm = new Fsm();
}
public enum GunslingChallengeType { NO_DAMAGE, NO_DODGE_ROLL, SPECIFIC_GUN, DAISUKE_CHALLENGES }
public class TalkDoerLite : Component { public RoomHandler room; public RoomHandler GetAbsoluteParentRoom() { return room; } }
public class PickupObject : Component { public int PickupObjectId, restoredValue; public PlayerController owner; }
public class Gun : PickupObject { public EncounterTrackable encounterTrackable = new EncounterTrackable(); }
public class EncounterTrackable { public JournalData journalData = new JournalData(); }
public class JournalData { public string GetPrimaryDisplayName() { return "fixture gun"; } }
public class DebrisObject : Component { }
public class Inventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public class PlayerController : Component
{
    public RoomHandler CurrentRoom;
    public readonly Inventory inventory = new Inventory();
    public readonly List<PickupObject> additionalItems = new List<PickupObject>();
    public int DeathsThisRun, currency;
    public void WarpToPoint(Vector2 point, bool first, bool second) { transform.position = point; }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer;
}
public static class PickupObjectDatabase
{
    public static PickupObject item;
    public static PickupObject GetById(int identifier) { return item; }
}
public static class LootEngine
{
    public static readonly List<DebrisObject> spawned = new List<DebrisObject>();
    public static DebrisObject SpawnItem(GameObject prefab, Vector2 position, Vector2 direction,
        float force, bool invalid, bool poof, bool height)
    {
        GameObject result = new GameObject();
        result.transform.position = position;
        result.AddComponent<PickupObject>().PickupObjectId = prefab.GetComponent<PickupObject>().PickupObjectId;
        DebrisObject debris = result.AddComponent<DebrisObject>();
        spawned.Add(debris);
        EtgMultiplayer.EtgMultiplayerPlugin.MarkPersonal(result.GetComponent<PickupObject>());
        return debris;
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private sealed class FloorScenes { public bool Contains(GameObject value) { return true; } }
        private static FloorScenes CurrentRecoveryScenes() { return new FloorScenes(); }
        private static int NetworkRoomKey(IntVector2 position) { return position.x; }
        private sealed class PickupState { public int pickupId, value; }
        private sealed class RecoveryInventory { public int currency; }
        private sealed class GunSoulRecovery { public uint personalSequence; }
        private sealed class ShopRecovery { public object personal; }
        private sealed class PlayerVitals { public int deaths; }
        private sealed class ClientRecoveryJournal
        {
            public Guid identity, host, incomeBranch;
            public uint epoch, hitSequence, activeItemUseOrdinal;
            public uint? gunSoulWorldSequence;
            public byte slot;
            public int floor, nextDrop;
            public Vector2 position;
            public RecoveryInventory inventory;
            public GunSoulRecovery gunSoul;
            public ShopRecovery shop;
            public object crest;
            public readonly List<int> grants = new List<int>(), drops = new List<int>();
            public readonly List<NpcGunslingTask> gunslingTasks = new List<NpcGunslingTask>();
        }
        private sealed class WalletApplication { public Guid PendingBaselineId; }
        private sealed class PendingDrop { }
        private sealed class ClientJournalRestore
        {
            public ClientRecoveryJournal journal, snapshot;
            public PlayerController player;
            public object dungeon, contributions, trades;
            public int floor;
            public bool started, completed, failed, positionPending;
            public Vector2 positionBeforeRoomReplay;
            public readonly List<GameObject> created = new List<GameObject>();
            public readonly Dictionary<int, PendingDrop> drops = new Dictionary<int, PendingDrop>();
            public readonly WalletApplication wallet = new WalletApplication(), walletAfter = new WalletApplication();
            public readonly PlayerVitals vitals = new PlayerVitals { deaths = 2 };
        }
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController, ClientJournalRestore>();
        private const int ClientJournalRestoreCapacity = 8;
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private bool clientJournalRestoreActive, clientRecoveryInventoryPrepared, incomeBaselineInstalled, incomeWalletRestored;
        private object clientInventoryPreparation;
        private Guid participantId = Guid.NewGuid(), fixtureHost = Guid.NewGuid(), incomeBaselineId, incomeBranchAuthority;
        private byte mySlot = 1;
        private uint sessionEpoch = 1, nextHitSequence, gunSoulWorldOnlineStartSequence, installedOrdinal;
        private int myFloor = 1, nextDropId;
        private PlayerVitals localVitals;
        private ClientJournalRestore pendingTeleporterJournalPosition;
        private static PlayerController npcPersonalSpawnPlayer;
        private bool spawningSharedPickup, clientRecoveryDirty, failAfterTasks, failPickup;
        private readonly List<string> logs = new List<string>();
        private static bool IsNpcPersonalReward(PickupObject pickup) { return pickup.owner != null; }
        private static PickupState CapturePickupState(PickupObject pickup)
        { return new PickupState { pickupId = pickup.PickupObjectId, value = pickup.restoredValue }; }
        private void ApplyPickupState(PickupObject pickup, PickupState saved, bool inventory)
        { if (failPickup) throw new InvalidOperationException("injected pickup failure"); pickup.restoredValue = saved.value; }
        public static void MarkPersonal(PickupObject pickup)
        { pickup.owner = npcPersonalSpawnPlayer; if (pickup.owner != null) pickup.owner.additionalItems.Add(pickup); }
        private void LogBoth(string message) { logs.Add(message); }
        private Guid ParticipantForSlot(int slot) { return fixtureHost; }
        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore) { return restore.floor == myFloor; }
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { return false; }
        private void RenewClientJournalRestore(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { throw new NotSupportedException(); }
        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal, PlayerController player)
        { return new ClientJournalRestore { journal = journal, snapshot = journal, player = player, floor = myFloor, dungeon = GameManager.Instance.Dungeon }; }
        private void PrepareClientJournalCommit(ClientJournalRestore restore) { }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal, PlayerController player) { throw new NotSupportedException(); }
        private void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory, GunSoulRecovery gunSoul) { player.currency = inventory.currency; }
        private void RestoreCrestRecovery(object crest, PlayerController player) { }
        private void RestoreNpcShopPersonal(PlayerController player, object personal) { }
        private void RequireRecoveryManagedInputs(ClientJournalRestore restore) { }
        private void StageClientRecoveryDrops(ClientJournalRestore restore) { }
        private void RestoreGunSoulRecoveryAppearance(PlayerController player, GunSoulRecovery saved) { }
        private void RestoreNpcShopRecovery(ClientJournalRestore restore) { }
        private void RestoreNpcOxItems(ClientJournalRestore restore) { }
        private void RestoreNpcJailRecovery(ClientJournalRestore restore) { }
        private void RestoreNpcOxSources(ClientJournalRestore restore) { }
        private void RestoreGunSoulPersonalSequence(uint sequence) { }
        private void QueueGunSoulRecoveryWorld(GunSoulRecovery saved, int floor, PlayerController player) { }
        private void InstallNpcContributionRecords(object contributions) { }
        private void InstallLocalNpcTrades(object trades) { }
        private void InstallRecoveryWallet(WalletApplication wallet, WalletApplication after) { }
        private void RestoreNpcWinchesterGames(ClientJournalRestore restore)
        { if (failAfterTasks) throw new InvalidOperationException("injected later restore failure"); }
        private void RestoreActiveItemOrdinal(uint ordinal) { installedOrdinal = ordinal; }
        private void RetainMountedCrestBindings(PlayerController player) { }
        private void CleanupNpcWinchesterRestore(ClientJournalRestore restore) { }
        private void CancelNpcShopRecovery(ClientJournalRestore restore) { }

        private ClientRecoveryJournal fixtureJournal;
        private RoomHandler fixtureRoom;
        private static int checks, failures;
        private static void Assert(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        private static void Run(string name, Action action)
        { try { action(); Console.WriteLine("PASS " + name); } catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error.Message); } }
        private static EtgMultiplayerPlugin Fresh(CellType type)
        {
            Time.unscaledTime = 10f;
            LootEngine.spawned.Clear();
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer = new GameObject().AddComponent<PlayerController>();
            PickupObjectDatabase.item = new GameObject().AddComponent<PickupObject>();
            PickupObjectDatabase.item.PickupObjectId = 600;
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            plugin.fixtureRoom = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(2, 2), dimensions = new IntVector2(8, 8) } };
            DungeonData data = GameManager.Instance.Dungeon.data;
            data.rooms.Add(plugin.fixtureRoom);
            for (int column = 0; column < 12; column++)
                for (int row = 0; row < 12; row++) data.cells[column, row] = new CellData { type = type, parentRoom = plugin.fixtureRoom };
            Resources.machines = new PlayMakerFSM[2];
            for (int index = 0; index < 2; index++)
            {
                GameObject owner = new GameObject { name = index == 0 ? "NPC_GunslingKing" : "NPC_Manservantes" };
                owner.AddComponent<TalkDoerLite>().room = plugin.fixtureRoom;
                Resources.machines[index] = owner.AddComponent<PlayMakerFSM>();
            }
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.CurrentRoom = plugin.fixtureRoom;
            player.transform.position = new Vector2(5.5f, 5.5f);
            plugin.fixtureJournal = new ClientRecoveryJournal { identity = plugin.participantId, host = plugin.fixtureHost,
                epoch = plugin.sessionEpoch, slot = plugin.mySlot, floor = plugin.myFloor, nextDrop = 27,
                hitSequence = 31, activeItemUseOrdinal = 45, inventory = new RecoveryInventory { currency = 123 },
                position = new Vector2(4.5f, 4.5f) };
            plugin.fixtureJournal.grants.Add(91);
            plugin.fixtureJournal.gunslingTasks.Add(new NpcGunslingTask { source = 2, target = 2,
                phase = NpcGunslingPhase.Succeeded, kingMode = "modeComplete", rewardSteps = 7,
                groundPosition = new Vector2(4.5f, 4.5f), groundState = new PickupState { pickupId = 600, value = 83 } });
            return plugin;
        }
        private NpcGunslingTask Task { get { return fixtureJournal.gunslingTasks[0]; } }
        private ClientJournalRestore Restore { get { return clientJournalRestores[GameManager.Instance.PrimaryPlayer]; } }
        private void Install() { RestoreClientJournalTransaction(fixtureJournal); }
        private void TickDrops() { TickNpcGunslingGroundRecovery(); }
        private int AbandonedCount(string reason)
        { int count = 0; foreach (string log in logs) if (log.Contains("NPC-GUNSLING-RECOVERY-DROP-ABANDONED:") && log.Contains(reason)) count++; return count; }
        private void ValidCell(int horizontal, int vertical) { GameManager.Instance.Dungeon.data.cells[horizontal, vertical].type = CellType.FLOOR; }
        private void AssertGround()
        {
            Assert(LootEngine.spawned.Count == 1 && Task.ground != null && Task.groundDeliveryState == DeferredRewardDeliveryState.Spawned, "one completed ground reward");
            Vector2 position = LootEngine.spawned[0].transform.position;
            CellData cell = GameManager.Instance.Dungeon.data[Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y)];
            Assert(cell.type == CellType.FLOOR && cell.parentRoom == fixtureRoom, "spawn cell FLOOR in source room");
            Assert(Task.ground.restoredValue == 83 && Task.ground.owner == GameManager.Instance.PrimaryPlayer, "saved pickup state and personal owner");
            Assert(!spawningSharedPickup && npcPersonalSpawnPlayer == null, "temporary spawn scopes released");
        }
        private static void NoFloor()
        {
            foreach (CellType type in new[] { CellType.PIT, CellType.WALL })
            {
                EtgMultiplayerPlugin plugin = Fresh(type); plugin.Install();
                Assert(LootEngine.spawned.Count == 0 && plugin.Restore.created.Count == 0, "no inaccessible spawn");
                Assert(plugin.Task.groundDeliveryState == DeferredRewardDeliveryState.Pending && plugin.Task.ground == null, "ground stays pending");
                Assert(plugin.Restore.completed && !plugin.Restore.failed && !plugin.clientJournalRestoreActive, "transaction committed");
                Assert(GameManager.Instance.PrimaryPlayer.currency == 123 && GameManager.Instance.PrimaryPlayer.DeathsThisRun == 2
                    && plugin.nextDropId == 27 && plugin.nextHitSequence == 31 && plugin.installedOrdinal == 45
                    && plugin.completedPickupGrants.Contains(91) && plugin.incomeWalletRestored, "other recovery states installed including tail after Gunsling");
                Assert(plugin.Task.recovered && plugin.Task.kingInstalled && plugin.Task.servantInstalled
                    && plugin.Task.servant.Fsm.Variables.GetFsmString("currentMode").Value == "modeComplete", "NPC lifecycle completed");
            }
        }
        private static void RetryOnce()
        {
            EtgMultiplayerPlugin plugin = Fresh(CellType.PIT); plugin.Install();
            plugin.ValidCell(6, 6); Time.unscaledTime = 10.34f; plugin.TickDrops();
            Assert(LootEngine.spawned.Count == 0, "retry waits for throttle interval");
            Time.unscaledTime = 10.35f; plugin.TickDrops(); plugin.AssertGround();
            Assert(plugin.Restore.created.Count == 0, "committed retry leaves transaction rollback list untouched");
            plugin.TickDrops(); plugin.AssertGround();
            plugin.Install(); plugin.AssertGround();
        }
        private static void Throttle()
        {
            EtgMultiplayerPlugin plugin = Fresh(CellType.WALL); plugin.Install();
            plugin.npcGunslingLastWakeRoom = plugin.fixtureRoom;
            int reads = GameManager.Instance.Dungeon.data.reads;
            plugin.ValidCell(6, 6);
            for (int index = 0; index < 100; index++) plugin.TickDrops();
            Assert(LootEngine.spawned.Count == 0 && GameManager.Instance.Dungeon.data.reads == reads, "no cell search on throttled frames");
            Time.unscaledTime += 0.35f; plugin.TickDrops(); plugin.AssertGround();
        }
        private static void CapturePending()
        {
            EtgMultiplayerPlugin plugin = Fresh(CellType.WALL); plugin.Install();
            plugin.TickDrops();
            List<NpcGunslingTask> saved = plugin.CaptureNpcGunslingTasks(GameManager.Instance.PrimaryPlayer);
            Assert(saved[0].groundState != null && saved[0].groundState.value == 83
                && saved[0].groundPosition.x == 4.5f && saved[0].rewardSteps == 7, "pending survives journal recapture");
        }
        private static void ThirtySecondsPreservesJournal()
        {
            EtgMultiplayerPlugin plugin = Fresh(CellType.WALL); plugin.Install();
            Time.unscaledTime = 45f;
            plugin.TickDrops();
            Assert(plugin.Task.groundDeliveryState == DeferredRewardDeliveryState.Pending && LootEngine.spawned.Count == 0,
                "B-5: gunsling ground reward must stay Pending after 30s on same floor");
            List<NpcGunslingTask> saved = plugin.CaptureNpcGunslingTasks(GameManager.Instance.PrimaryPlayer);
            Assert(saved[0].groundState != null && saved[0].groundState.pickupId == 600 && saved[0].groundState.value == 83,
                "B-5: gunsling groundState must remain in journal after 30s");
            plugin.ValidCell(6, 6);
            Time.unscaledTime = 48f;
            plugin.TickDrops();
            plugin.AssertGround();
        }
        private static void Abandon(string reason)
        {
            EtgMultiplayerPlugin plugin = Fresh(CellType.WALL); plugin.Install();
            if (reason == "floor-exit") plugin.myFloor++;
            else GameManager.Instance.Dungeon = new Dungeon { data = GameManager.Instance.Dungeon.data };
            plugin.ValidCell(6, 6); plugin.TickDrops(); plugin.TickDrops();
            Assert(plugin.Task.groundDeliveryState == DeferredRewardDeliveryState.Abandoned && LootEngine.spawned.Count == 0 && plugin.Restore.completed,
                "abandoned without spawning or undoing recovery");
            Assert(plugin.AbandonedCount(reason == "dungeon-exit" ? "floor-exit" : reason) == 1, "one abandonment warning");
            Assert(plugin.CaptureNpcGunslingTasks(GameManager.Instance.PrimaryPlayer)[0].groundState == null, "abandonment retained on next save");
        }
        private static void Rollback(bool immediate)
        {
            EtgMultiplayerPlugin plugin = Fresh(immediate ? CellType.FLOOR : CellType.WALL); plugin.failAfterTasks = true;
            bool threw = false;
            try { plugin.Install(); } catch (InvalidOperationException) { threw = true; }
            Assert(threw && plugin.Restore.failed && !plugin.Restore.completed && !plugin.clientJournalRestoreActive, "existing failure rolls back");
            Assert(plugin.npcGunslingTasks.Count == 0 && plugin.Task.groundDeliveryState != DeferredRewardDeliveryState.Pending, "no pending task after rollback");
            if (immediate) Assert(LootEngine.spawned.Count == 1 && LootEngine.spawned[0].gameObject.destroyed
                && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0, "spawn tracked and destroyed by original rollback");
            else Assert(plugin.AbandonedCount("rollback") == 1, "rollback pending warning");
            plugin.ValidCell(6, 6); plugin.TickDrops();
            Assert(LootEngine.spawned.Count == (immediate ? 1 : 0), "rollback never retries");
        }
        private static void WaitForCommit()
        {
            EtgMultiplayerPlugin plugin = Fresh(CellType.WALL);
            ClientJournalRestore restore = plugin.CaptureClientJournalRestore(plugin.fixtureJournal, GameManager.Instance.PrimaryPlayer);
            plugin.RestoreNpcGunslingTasks(restore); plugin.ValidCell(6, 6);
            Time.unscaledTime = 10.35f; plugin.TickDrops();
            Assert(LootEngine.spawned.Count == 0 && plugin.Task.groundDeliveryState == DeferredRewardDeliveryState.Pending, "uncommitted pending cannot spawn");
            restore.completed = true; restore.failed = true; plugin.TickDrops();
            Assert(LootEngine.spawned.Count == 0, "failed pending cannot spawn");
        }
        public static int Main()
        {
            Run("no_floor_commits_other_state", NoFloor);
            Run("valid_floor_spawns_once", RetryOnce);
            Run("retry_uses_existing_throttle", Throttle);
            Run("pending_capture_preserves_reward", CapturePending);
            Run("thirty_seconds_preserves_journal_b5", ThirtySecondsPreservesJournal);
            Run("floor_exit_abandons", delegate { Abandon("floor-exit"); });
            Run("dungeon_exit_abandons", delegate { Abandon("dungeon-exit"); });
            Run("rollback_removes_pending", delegate { Rollback(false); });
            Run("rollback_destroys_immediate_spawn", delegate { Rollback(true); });
            Run("pending_waits_for_commit", WaitForCommit);
            Run("immediate_floor_restores_state", delegate { EtgMultiplayerPlugin plugin = Fresh(CellType.FLOOR); plugin.Install(); plugin.AssertGround(); Assert(plugin.Restore.created.Count == 1, "transaction tracks initial spawn"); });
            Run("npc_destroy_warns_once", delegate { EtgMultiplayerPlugin plugin = Fresh(CellType.WALL); plugin.Install(); NpcGunslingFsmDestroyed(plugin.Task.king); NpcGunslingFsmDestroyed(plugin.Task.king); Assert(plugin.AbandonedCount("npc-removed") == 1 && plugin.Task.groundDeliveryState == DeferredRewardDeliveryState.Abandoned, "NPC exit warning"); });
            Run("initial_apply_failure_preserves_transaction", delegate {
                EtgMultiplayerPlugin plugin = Fresh(CellType.FLOOR); plugin.failPickup = true;
                bool threw = false;
                try { plugin.Install(); } catch (InvalidOperationException) { threw = true; }
                Assert(threw && plugin.Restore.failed && LootEngine.spawned.Count == 1 && LootEngine.spawned[0].gameObject.destroyed,
                    "original recovery rollback cleans initial apply failure");
                Assert(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0 && !plugin.spawningSharedPickup && npcPersonalSpawnPlayer == null,
                    "original finally releases scopes");
            });
            Run("deferred_apply_failure_retires_and_cleans_spawn", delegate {
                EtgMultiplayerPlugin plugin = Fresh(CellType.WALL); plugin.Install();
                plugin.ValidCell(6, 6); plugin.failPickup = true; Time.unscaledTime = 10.35f;
                plugin.TickDrops();
                Assert(plugin.Restore.completed && !plugin.Restore.failed,
                    "deferred apply isolates exception without undoing completed recovery");
                Assert(plugin.Task.groundDeliveryState == DeferredRewardDeliveryState.Abandoned && plugin.Task.ground == null
                    && LootEngine.spawned.Count == 1 && LootEngine.spawned[0].gameObject.destroyed
                    && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0,
                    "failed deferred reward must leave no live spawn or pending retry");
                Assert(plugin.AbandonedCount("apply-failed") == 1 && !plugin.spawningSharedPickup
                    && npcPersonalSpawnPlayer == null, "failed deferred reward warns and releases source scope");
                plugin.failPickup = false; Time.unscaledTime = 11f; plugin.TickDrops();
                Assert(LootEngine.spawned.Count == 1 && plugin.AbandonedCount("apply-failed") == 1,
                    "failed deferred reward must never duplicate on later ticks");
            });
            Console.WriteLine("GUNSLING-DEFERRED checks=" + checks + " failures=" + failures + " nativeUnity=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
