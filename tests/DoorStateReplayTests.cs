using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    internal static class Random { public const float value = 0.5f; }
    internal struct Scene
    {
        public void GetRootGameObjects(List<GameObject> output) { output.Clear(); }
        public static bool operator ==(Scene left, Scene right) { return true; }
        public static bool operator !=(Scene left, Scene right) { return false; }
        public override bool Equals(object other) { return other is Scene; }
        public override int GetHashCode() { return 0; }
    }
    internal class GameObject
    {
        public object component;
        public Scene scene;
        public static GameObject Find(string name) { return null; }
        public T GetComponent<T>() where T : class { return component as T; }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> output) { output.Clear(); }
    }
    internal static class Object
    {
        public static int instantiateCount, destroyCount;
        public static T[] FindObjectsOfType<T>() { return new T[0]; }
        public static GameObject Instantiate(GameObject original)
        {
            instantiateCount++;
            if (original == null) return null;
            EtgMultiplayer.SpecialKeyItem template = original.component as EtgMultiplayer.SpecialKeyItem;
            if (template == null) return new GameObject { component = original.component };
            EtgMultiplayer.SpecialKeyItem clone = new EtgMultiplayer.SpecialKeyItem
            {
                PickupObjectId = template.PickupObjectId,
                keyType = template.keyType
            };
            GameObject go = new GameObject { component = clone };
            clone.gameObject = go;
            return go;
        }
        public static void Destroy(object value) { destroyCount++; }
    }
}

namespace EtgMultiplayer
{
    internal static class WireProtocol
    {
        public const uint Magic = 0x4554474d;
        public const byte Revision = 104;
    }
    internal struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    internal static class Time { public static float unscaledTime; }
    internal static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Pow(float a, float b) { return (float)Math.Pow(a, b); }
    }
    internal class PeerHandle { }
    internal class Peer
    {
        public int assignedSlot;
        public PeerHandle handle = new PeerHandle();
        public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
    }
    internal class BraveBehaviour { public GameObject gameObject = new GameObject(); }
    internal struct Transform { public Vector2 position; }
    internal class DoorModel : BraveBehaviour
    {
        public int id = 1;
        public bool locked = true, busted;
        public Transform transform { get { return new Transform { position = new Vector2(id, 14f) }; } }
    }
    internal class DungeonDoorController : DoorModel { public bool isLocked = true, lockIsBusted; }
    internal class InteractableLock : DoorModel
    {
        public enum InteractableLockMode { NORMAL, RESOURCEFUL_RAT, NPC_JAIL, RAT_REWARD }
        public InteractableLockMode lockMode;
    }
    internal static class StaticReferenceManager
    {
        public static List<InteractableLock> AllLocks = new List<InteractableLock>();
    }
    internal class PlayerConsumables { public int KeyBullets = 5, ResourcefulRatKeys = 2; public bool InfiniteKeys; }
#if DOOR_KEY_NATIVE_CHEST
    internal sealed class Chest
    {
        public enum SpecialChestIdentifier { NORMAL, RAT }
        public enum GeneralChestType { WEAPON, ITEM }
        public SpecialChestIdentifier ChestIdentifier;
        public GeneralChestType ChestType;
        public bool IsSealed, IsLockBroken, pickedUp, IsLocked = true;
        public List<int> forceContentIds;
        public readonly ChestLootTable lootTable = new ChestLootTable();
        public readonly ChestAnimator LockAnimator = new ChestAnimator();
        public string LockNoKeyAnim;
        public int opened;
        private void Unlock() { IsLocked = false; }
        private void Open(PlayerController player) { opened++; }
        // NATIVE_CHEST_INTERACT
    }
    internal sealed class ChestLootTable { public object lootTable; }
    internal sealed class ChestAnimator
    {
        public readonly ChestRenderer renderer = new ChestRenderer();
        public void Play(string animation) { }
    }
    internal sealed class ChestRenderer { public bool enabled = true; }
    internal sealed class ChestRewards { public object GunsLootTable, ItemsLootTable; }
    internal enum TrackedStats { CHESTS_UNLOCKED_WITH_KEY_BULLETS }
    internal sealed class GameStatsManager
    {
        public static readonly GameStatsManager Instance = new GameStatsManager();
        public void RegisterStatChange(TrackedStats stat, float amount) { }
    }
#endif
    internal class PickupObject
    {
        public int PickupObjectId;
        public GameObject gameObject;
        public T GetComponent<T>() where T : class { return this as T; }
    }
    internal class PassiveItem : PickupObject
    {
        protected bool m_pickedUp;
        public bool PickedUp { get { return m_pickedUp; } }
    }
    internal class SpecialKeyItem : PassiveItem
    {
        public enum SpecialKeyType { RESOURCEFUL_RAT_LAIR }
        public SpecialKeyType keyType;
    }
    internal sealed class PickupObjectDatabaseInstance
    {
        public List<PickupObject> Objects = new List<PickupObject>();
    }
    internal static class PickupObjectDatabase
    {
        public static readonly Dictionary<int, PickupObject> Entries = new Dictionary<int, PickupObject>();
        public static bool HasInstance;
        public static PickupObjectDatabaseInstance Instance = new PickupObjectDatabaseInstance();
        public static void ResetDefault()
        {
            Entries.Clear();
            HasInstance = false;
            Instance = new PickupObjectDatabaseInstance();
            SpecialKeyItem ratKey = new SpecialKeyItem
            {
                PickupObjectId = 727,
                keyType = SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR
            };
            ratKey.gameObject = new GameObject { component = ratKey };
            Entries[727] = ratKey;
        }
        public static PickupObject GetById(int id)
        {
            PickupObject found;
            return Entries.TryGetValue(id, out found) ? found : null;
        }
    }
    internal class PlayerController
    {
        public PlayerConsumables carriedConsumables = new PlayerConsumables();
        public List<PassiveItem> passiveItems = new List<PassiveItem>();
        public int acquirePassiveCalls;
        public bool lastAcquiredPickedUp;
        public object specRigidbody = new object(), CurrentRoom = "room";
        public bool inputReady = true;
#if DOOR_KEY_NATIVE_CHEST
        public bool HasPickupID(int id) { return false; }
        public static implicit operator bool(PlayerController player) { return player != null; }
#endif
        public void AcquirePassiveItem(PassiveItem item)
        {
            acquirePassiveCalls++;
            lastAcquiredPickedUp = item != null && item.PickedUp;
            passiveItems.Add(item);
        }
    }
    internal class GameLevelDefinition { public string dungeonSceneName = "tt_mines"; }
    internal class FloorDescriptor { public uint epoch = 42; public int generation = 3; public string scene = "tt_mines"; }
    internal class Dungeon
    {
        public static bool IsGenerating;
        public DungeonData data = new DungeonData();
        public GameObject gameObject = new GameObject();
    }
    internal class DungeonData { public List<object> rooms = new List<object> { "room" }; }
    internal class GameManager
    {
#if DOOR_KEY_NATIVE_CHEST
        public PlayerController[] AllPlayers = new PlayerController[0];
        public ChestRewards RewardManager = new ChestRewards();
#endif
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
        public bool IsFoyer;
        public Dungeon Dungeon = new Dungeon();
        public GameLevelDefinition definition = new GameLevelDefinition();
        public GameLevelDefinition GetLastLoadedLevelDefinition() { return definition; }
    }
    internal class GameUIRoot
    {
        public static GameUIRoot Instance;
        public int updateConsumablesCalls;
        public void UpdatePlayerConsumables(PlayerConsumables value) { updateConsumablesCalls++; }
    }

    internal class EtgMultiplayerPlugin
    {
        // SOURCE_DECLARATIONS
        // SOURCE_METHODS

        private const int MaxPeers = 3;
        private bool IsClient = true, hosting = true, sessionStarted = true, sceneReady = true, pendingStartSeen;
        private byte mySlot = 1;
        private int myFloor = 3, hostFloorCounter = 3, lastFollowedFloor = 3;
        private uint sessionEpoch = 42;
        private float followLoadTimer = -1f;
        private object clientLoadingFloor;
        private bool generationAssemblyOpen;
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
        private PeerHandle manualPeer;
        private int lookups, writes, sends, fallbacks, hostTicks, throwWrites, validateRejects;
        private byte[] lastPublishedState, lastDirectState;
        private readonly Dictionary<int, DoorModel> targets = new Dictionary<int, DoorModel>();
        private int LocalDoorSlot { get { return IsClient ? mySlot : 0; } }
        private bool IsHostOrClientLoading() { return !sceneReady; }
        private bool hasCoopPosition = true;
        private Vector2 coopPosition = new Vector2(12f, 14f);
        private bool TryCoopPosition(int slot, out Vector2 position) { position = coopPosition; return hasCoopPosition; }
        private Vector2 DoorCentre(object target, Vector2 fallback) { return fallback; }
        private void PublishDoorState(byte doorClass, byte lockMode, byte state, int id, Vector2 position,
            byte unlockedBy, uint txn, int actorSlot)
        {
            byte rev;
            if (doorRevisionById.TryGetValue(id, out rev)) rev = (byte)(rev + 1);
            else rev = 1;
            if (rev == 0) rev = 1;
            doorRevisionById[id] = rev;
            doorStateById[id] = state;
            doorUnlockerById[id] = unlockedBy;
            lastPublishedState = DoorLockWire.BuildState(doorClass, state, id, txn, position.x, position.y,
                unlockedBy, lockMode, rev);
        }
        private void SendDoorStateTo(PeerHandle target, byte doorClass, byte lockMode, int id, Vector2 position,
            uint txn, byte flags = 0)
        {
            byte state, unlockedBy, rev;
            if (!doorStateById.TryGetValue(id, out state)) state = DoorLockWire.StateLocked;
            if (!doorUnlockerById.TryGetValue(id, out unlockedBy)) unlockedBy = DoorLockWire.NoUnlocker;
            if (!doorRevisionById.TryGetValue(id, out rev)) rev = 1;
            lastDirectState = DoorLockWire.BuildState(doorClass, state, id, txn, position.x, position.y,
                unlockedBy, lockMode, rev, flags);
        }
        private bool TryResolveDoorObject(byte kind, byte mode, int id, Vector2 position, out object target)
        {
            lookups++;
            DoorModel found;
            bool exists = targets.TryGetValue(id, out found);
            target = found;
            return exists;
        }
        private bool DescribeDoor(object target, out byte doorClass, out byte lockMode, out Vector2 position)
        {
            doorClass = 0; lockMode = 0; position = new Vector2(12f, 14f);
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null) { doorClass = DoorLockWire.ClassDoorController; position = new Vector2(door.id, 14f); return true; }
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null)
            {
                doorClass = DoorLockWire.ClassInteractableLock;
                lockMode = (byte)interactableLock.lockMode;
                position = new Vector2(interactableLock.id, 14f);
                return true;
            }
            return false;
        }
        private int DoorIdFor(byte doorClass, byte lockMode, Vector2 position) { return (int)position.x; }
        private static bool IsDoorObjectLive(object target) { return target != null; }
        private bool DoorIsLocked(object target) { return ((DoorModel)target).locked; }
        private bool DoorIsBusted(object target) { return ((DoorModel)target).busted; }
        private void BeforeWrite()
        {
            if (throwWrites > 0) { throwWrites--; throw new InvalidOperationException("native write blocked"); }
            writes++;
        }
        private void UnlockDoor(object target) { BeforeWrite(); ((DoorModel)target).locked = false; }
        private void BreakDoorLock(object target) { BeforeWrite(); ((DoorModel)target).busted = true; }
        private void RelockDoor(object target)
        {
            BeforeWrite(); ((DoorModel)target).locked = true; ((DoorModel)target).busted = false;
        }
        private bool verboseLogs = true;
        private void LogBoth(string message) { }
        private void DoorLog(string channel, string message) { }
        private void TickDoorLockApplies() { hostTicks++; }
        private void TickDoorSnapshots(float now) { hostTicks++; }
#if DOOR_KEY_RESERVATION
        private bool HasManualPeer = true;
        private uint environmentRequestCounter;
#else
        private void ApplyLocalDoorFallback(PendingDoorLockRequest pending) { fallbacks++; }
        private byte[] BuildDoorRequest(uint txn, int id, byte kind, byte mode, byte want, Vector2 pos)
        { return new byte[0]; }
#endif
        private byte[] lastRequest;
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sends++; lastRequest = packet; }
        private static int checks;
        private static void Check(bool value, string message)
        {
            checks++;
            if (!value) throw new InvalidOperationException(message);
        }
        private static EtgMultiplayerPlugin Fresh()
        {
            Time.unscaledTime = 10f;
            GameManager.Instance = new GameManager();
            GameManager.HasInstance = true; Dungeon.IsGenerating = false;
            GameUIRoot.Instance = new GameUIRoot();
            PickupObjectDatabase.ResetDefault();
            UnityEngine.Object.instantiateCount = 0;
            UnityEngine.Object.destroyCount = 0;
            doorLockSyncEnabled = true;
            return new EtgMultiplayerPlugin();
        }
        private static byte[] Packet(int id, byte revision, byte state, byte opener)
        {
            return DoorLockWire.BuildState(0, state, id, 91, 12, 14, opener, 0, revision);
        }
        private void Receive(byte[] packet)
        {
            if (!DoorLockWire.ValidateState(packet))
            {
                validateRejects++;
                return;
            }
            HandleDoorLockState(packet);
        }
        private void Receive(int id, byte revision, byte state, byte opener)
        { Receive(Packet(id, revision, state, opener)); }
        private void Request(int id, byte want) { Request(id, want, 91u); }
        private void Request(int id, byte want, uint txn) { Request(id, want, txn, 0, 0); }
        private void Request(int id, byte want, uint txn, byte doorClass, byte lockMode)
        {
#if DOOR_KEY_RESERVATION
            environmentRequestCounter = txn - 1;
            int previousSends = sends;
            SendDoorLockRequest(doorClass, lockMode, want, id, new Vector2(12f, 14f),
                GameManager.Instance.PrimaryPlayer.carriedConsumables);
            sends = previousSends;
#else
            PendingDoorLockRequest request = new PendingDoorLockRequest();
            request.id = id; request.txn = txn; request.want = want;
            request.doorClass = doorClass; request.lockMode = lockMode;
            request.position = new Vector2(12f, 14f);
            request.firstSentAt = Time.unscaledTime;
            pendingDoorRequests.Add(request); pendingDoorRequestsByTxn[request.txn] = request;
#endif
        }
        private void Tick() { Time.unscaledTime += 1f; TickDoorLock(1f); }
        private void Clear()
        {
            MethodInfo method = GetType().GetMethod("ClearDoorLockState", BindingFlags.NonPublic | BindingFlags.Instance);
            Check(method != null, "world clear exists");
            method.Invoke(this, null);
        }
        private int PendingCount()
        {
            FieldInfo field = GetType().GetField("pendingDoorStates", BindingFlags.NonPublic | BindingFlags.Instance);
            Check(field != null, "bounded state queue exists");
            return ((System.Collections.IDictionary)field.GetValue(this)).Count;
        }
        private static void MainTests()
        {
            EtgMultiplayerPlugin p = Fresh();
            p.targets[1] = new DoorModel(); p.sceneReady = false;
            p.Receive(1, 1, DoorLockWire.StateUnlocked, 0);
            Check(p.lookups == 0 && p.writes == 0, "preload does not resolve or mutate old scene");
            p.Tick();
            Check(p.lookups == 0 && p.hostTicks == 0, "preload tick stays inert");
            p.sceneReady = true; p.Tick();
            Check(!p.targets[1].locked && p.writes == 1, "preload state applies when ready");

            LockedRefusalRevisionTests();
            LockedRefusalPreservesNewerWorldTests();
            LockedRefusalPreservesOtherRequestsTests();
            LockedSnapshotPendingRequestTests();

            p = Fresh(); p.Receive(1, 1, 1, 0);
            p.targets[1] = new DoorModel(); p.Tick();
            Check(!p.targets[1].locked, "unresolved state retries without another packet");
            p.Receive(1, 1, 1, 0); p.Tick();
            Check(p.writes == 1, "duplicates apply once");

            for (int gate = 0; gate < 4; gate++)
            {
                p = Fresh(); p.targets[1] = new DoorModel();
                if (gate == 0) p.pendingStartSeen = true;
                if (gate == 1) p.followLoadTimer = 0f;
                if (gate == 2) p.clientLoadingFloor = new object();
                if (gate == 3) p.lastFollowedFloor = 2;
                p.Receive(1, 1, 1, 0); p.Tick();
                Check(p.lookups == 0, "client floor readiness gate " + gate);
            }
            p = Fresh(); p.IsClient = false; p.sceneReady = false; p.Tick();
            Check(p.hostTicks == 0, "host loading does not snapshot old scene");
            p.sceneReady = true; p.Tick();
            Check(p.hostTicks == 2, "ready host retains native queues");
            for (int gate = 0; gate < 13; gate++)
            {
                p = Fresh(); p.targets[1] = new DoorModel();
                if (gate == 0) p.generationAssemblyOpen = true;
                if (gate == 1) p.currentFloorDescriptor = null;
                if (gate == 2) Dungeon.IsGenerating = true;
                if (gate == 3) p.currentFloorDescriptor.epoch++;
                if (gate == 4) p.currentFloorDescriptor.generation++;
                if (gate == 5) GameManager.HasInstance = false;
                if (gate == 6) GameManager.Instance.IsFoyer = true;
                if (gate == 7) GameManager.Instance.Dungeon = null;
                if (gate == 8) GameManager.Instance.Dungeon.data = null;
                if (gate == 9) GameManager.Instance.PrimaryPlayer = null;
                if (gate == 10) GameManager.Instance.definition.dungeonSceneName = "tt5";
                if (gate == 11) GameManager.Instance.PrimaryPlayer.specRigidbody = null;
                if (gate == 12) GameManager.Instance.Dungeon.data.rooms.Clear();
                p.Receive(1, 1, 1, 0); p.Tick();
                Check(p.lookups == 0, "structural scene gate " + gate);
            }
            p = Fresh(); p.targets[1] = new DoorModel();
            GameManager.Instance.PrimaryPlayer.inputReady = false;
            p.Receive(1, 1, 1, 0);
            Check(!p.targets[1].locked, "loaded scene replays while input is locked");
            p.IsClient = false; p.Tick();
            Check(p.hostTicks == 2, "loaded host services doors while input is locked");
            p = Fresh(); p.IsClient = false; p.Receive(1, 1, 1, 0);
            Check(p.doorRevisionById.Count == 0, "host rejects client state lane");
            p = Fresh(); p.sessionStarted = false; p.Receive(1, 1, 1, 0); p.Tick();
            Check(p.doorRevisionById.Count == 0 && p.lookups == 0, "inactive session rejects state");
            p = Fresh(); doorLockSyncEnabled = false; p.Receive(1, 1, 1, 0);
            Check(p.doorRevisionById.Count == 0, "disabled sync does not admit state");
            doorLockSyncEnabled = true;

            p = Fresh(); p.sceneReady = false;
            p.Receive(1, 10, 1, 0); p.Receive(1, 11, 0, 255); p.Receive(1, 10, 1, 0);
            p.targets[1] = new DoorModel(); p.sceneReady = true; p.Tick();
            Check(p.targets[1].locked && p.doorRevisionById[1] == 11, "latest state wins before replay");
            p.Receive(1, 12, 2, 255);
            Check(p.targets[1].busted, "busted state native replay");
            p.Receive(1, 13, 0, 255);
            Check(p.targets[1].locked && !p.targets[1].busted, "authoritative relock retained");
            p = Fresh(); p.Receive(1, 255, 0, 255); p.Receive(1, 1, 1, 0);
            p.targets[1] = new DoorModel(); p.Tick();
            Check(!p.targets[1].locked, "revision wrap retained");

            p = Fresh(); p.Request(1, DoorLockWire.WantKey); p.Receive(1, 1, 1, 1);
            Time.unscaledTime += 8f; p.Tick();
#if DOOR_KEY_RESERVATION
            Check(p.sends == 0 && p.pendingDoorRequests.Count == 0 && p.doorLockKeysCharged == 1,
                "accepted own grant settles before native replay");
#else
            Check(p.fallbacks == 0 && p.sends == 0 && p.pendingDoorRequests.Count == 1,
                "accepted state suppresses request timeout fallback");
#endif
            p.targets[1] = new InteractableLock(); p.Tick();
            Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 4,
                "delayed requester pays exactly one key");
            p.Receive(1, 2, 1, 1); p.Tick();
            Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 4 && p.writes == 1,
                "newer snapshot does not repay");
            for (int payment = 0; payment < 3; payment++)
            {
                p = Fresh(); p.targets[1] = new DoorModel();
                if (payment == 2) GameManager.Instance.PrimaryPlayer.carriedConsumables.InfiniteKeys = true;
                p.Request(1, payment == 1 ? DoorLockWire.WantUnlocked : DoorLockWire.WantKey);
                p.Receive(1, 1, 1, payment == 0 ? (byte)0 : (byte)1);
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5,
                    "nonpaying state " + payment);
            }
            p = Fresh(); p.Request(1, 0); p.targets[1] = new DoorModel(); p.throwWrites = 1;
            p.Receive(1, 1, 1, 1); p.Tick();
            Check(!p.targets[1].locked && !p.applyingDoorState, "native exception retries and resets replay flag");
            Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 4, "retry does not repay");

            for (int identity = 0; identity < 2; identity++)
            {
                p = Fresh(); p.Receive(1, 1, 1, 0); p.targets[1] = new DoorModel();
                if (identity == 0) { p.sessionEpoch++; p.currentFloorDescriptor.epoch++; }
                else { p.myFloor++; p.lastFollowedFloor++; p.currentFloorDescriptor.generation++; }
                p.Tick();
                Check(p.writes == 0 && p.PendingCount() == 0, "stale replay identity " + identity);
            }
            p = Fresh(); p.Receive(1, 99, 1, 0); p.Request(1, 0);
            p.doorObjectById[1] = new DoorModel();
            p.pendingDoorApplies.Add(new PendingDoorLockApply());
            p.doorSnapshotTargets.Add(new DoorModel()); p.doorSnapshotFloor = 3;
            p.Clear();
            Check(p.doorRevisionById.Count == 0 && p.doorStateById.Count == 0 && p.doorUnlockerById.Count == 0,
                "world clear drops state revisions");
            Check(p.pendingDoorRequests.Count == 0 && p.pendingDoorRequestsByTxn.Count == 0
                && p.pendingDoorApplies.Count == 0 && p.PendingCount() == 0, "world clear drops pending work");
            Check(p.doorObjectById.Count == 0 && p.doorSnapshotTargets.Count == 0 && p.doorSnapshotFloor == -1,
                "world clear drops native references");
            p.targets[1] = new DoorModel(); p.Receive(1, 1, 1, 0);
            Check(!p.targets[1].locked, "same id next floor accepts reset revision");

            p = Fresh(); p.sceneReady = false;
            for (int i = 1; i <= 65; i++) p.Receive(i, 1, 1, 0);
            Check(p.PendingCount() == 64 && !p.doorRevisionById.ContainsKey(65), "queue cap does not consume rejected revision");
            p.Receive(1, 2, 0, 255);
            Check(p.PendingCount() == 64 && p.doorRevisionById[1] == 2, "full queue admits replacement");
            p = Fresh(); p.sceneReady = false;
            for (int i = 1; i <= 5; i++) { p.targets[i] = new DoorModel(); p.Receive(i, 1, 1, 0); }
            p.sceneReady = true; p.Tick();
            Check(p.writes == 2, "drain native work bounded per frame");
            p.Tick(); p.Tick();
            Check(p.writes == 5 && p.PendingCount() == 0, "bounded drain eventually completes");
            p = Fresh(); byte[] packet = Packet(1, 1, 1, 0); p.sceneReady = false;
            p.Receive(packet); packet[6] = 0;
            p.targets[1] = new DoorModel(); p.sceneReady = true; p.Tick();
            Check(!p.targets[1].locked, "queued state owns decoded payload");

            RatLockWireAndReplayTests();
            ValidateStateGateAndNoUnlockerRegressionTests();
            RatLockRefundTests();
            RatLockRejectRelockTests();
        }

        private static void LockedRefusalRevisionTests()
        {
            foreach (byte doorClass in new byte[] { DoorLockWire.ClassDoorController, DoorLockWire.ClassInteractableLock })
            {
                foreach (bool deferred in new bool[] { false, true })
                {
                    byte[] revisions = { 1, 2, 1, 1 };
                    string[] orders = { "without snapshot", "newer", "same", "older" };
                    for (int order = 0; order < revisions.Length; order++)
                    {
                        EtgMultiplayerPlugin client = Fresh();
                        client.targets[84] = new DoorModel { id = 84 };
                        client.sceneReady = !deferred;
                        client.Request(84, DoorLockWire.WantKey, 411u, doorClass, DoorLockWire.LockModeNormal);
                        byte snapshotRevision = order == 3 ? (byte)2 : (byte)1;
                        if (order != 0)
                            client.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                                84, 0u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, snapshotRevision));
                        Check(client.pendingDoorRequests.Count == 1 && client.pendingDoorRequestsByTxn.ContainsKey(411u),
                            "refusal setup preserves pending request class=" + doorClass + " order=" + orders[order]);
                        byte[] refusal = DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                            84, 411u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, revisions[order]);
                        client.Receive(refusal);
                        string label = "ordinary locked refusal class=" + doorClass + " order=" + orders[order]
                            + " deferred=" + deferred;
                        Check(client.pendingDoorRequests.Count == 0 && !client.pendingDoorRequestsByTxn.ContainsKey(411u),
                            label + " retires matching request before revision filtering or scene replay");
                        byte expectedRevision = order == 0 ? (byte)1 : order == 1 ? (byte)2 : snapshotRevision;
                        Check(client.doorRevisionById[84] == expectedRevision
                            && client.doorStateById[84] == DoorLockWire.StateLocked
                            && client.doorUnlockerById[84] == DoorLockWire.NoUnlocker,
                            label + " keeps newest world revision");
                        long received = client.doorLockStatesReceived;
                        client.Receive(refusal);
                        Check(client.pendingDoorRequests.Count == 0 && client.pendingDoorRequestsByTxn.Count == 0
                            && client.doorLockStatesReceived == received && client.doorRevisionById[84] == expectedRevision,
                            label + " duplicate neither settles again nor admits stale world state");
                        Time.unscaledTime += DoorLockTotalTimeout + 1f;
                        client.sceneReady = true;
                        client.Tick();
                        Check(client.targets[84].locked && client.PendingCount() == 0
                            && client.fallbacks == 0 && client.sends == 0 && client.doorLockKeysCharged == 0
                            && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5,
                            label + " never retries falls back or charges after refusal");
                    }
                }
            }
        }

        private static void LockedRefusalPreservesNewerWorldTests()
        {
            foreach (byte doorClass in new byte[] { DoorLockWire.ClassDoorController, DoorLockWire.ClassInteractableLock })
            {
                foreach (bool deferred in new bool[] { false, true })
                {
                    foreach (byte newerState in new byte[] { DoorLockWire.StateUnlocked, DoorLockWire.StateBusted })
                    {
                        EtgMultiplayerPlugin client = Fresh();
                        client.targets[85] = new DoorModel { id = 85 };
                        client.sceneReady = !deferred;
                        byte opener = newerState == DoorLockWire.StateUnlocked ? (byte)2 : DoorLockWire.NoUnlocker;
                        client.Receive(DoorLockWire.BuildState(doorClass, newerState, 85, 0u,
                            12f, 14f, opener, DoorLockWire.LockModeNormal, 4));
                        PendingDoorLockState queued = deferred ? client.pendingDoorStates[85] : null;
                        client.Request(85, DoorLockWire.WantKey, 412u, doorClass, DoorLockWire.LockModeNormal);
                        byte[] refusal = DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                            85, 412u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 3);
                        int writes = client.writes;
                        client.Receive(refusal);
                        client.Receive(refusal);
                        string label = "older refusal class=" + doorClass + " state=" + newerState + " deferred=" + deferred;
                        Check(client.pendingDoorRequests.Count == 0 && client.pendingDoorRequestsByTxn.Count == 0,
                            label + " settles matching transaction independently");
                        Check(client.doorRevisionById[85] == 4 && client.doorStateById[85] == newerState
                            && client.doorUnlockerById[85] == opener && client.writes == writes,
                            label + " does not roll back mirror or native state");
                        Check(!deferred || (ReferenceEquals(client.pendingDoorStates[85], queued)
                            && client.doorStateOrder.Count == 1),
                            label + " leaves newer deferred state intact");
                        Time.unscaledTime += DoorLockTotalTimeout + 1f;
                        client.sceneReady = true;
                        client.Tick();
                        Check((newerState == DoorLockWire.StateUnlocked ? !client.targets[85].locked : client.targets[85].busted)
                            && client.PendingCount() == 0 && client.doorLockRelocks == 0
                            && client.fallbacks == 0 && client.doorLockKeysCharged == 0,
                            label + " replays newer world state without fallback or charge");
                    }
                }
            }
        }

        private static void LockedRefusalPreservesOtherRequestsTests()
        {
            foreach (byte doorClass in new byte[] { DoorLockWire.ClassDoorController, DoorLockWire.ClassInteractableLock })
            {
                foreach (bool deferred in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin client = Fresh();
                    client.targets[86] = new DoorModel { id = 86 };
                    client.sceneReady = !deferred;
                    client.Request(86, DoorLockWire.WantKey, 413u, doorClass, DoorLockWire.LockModeNormal);
                    byte[] oldRefusal = DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                        86, 413u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 1);
                    client.Receive(oldRefusal);
                    Check(client.pendingDoorRequests.Count == 0, "first refusal settles before new request deferred=" + deferred);
                    client.Request(86, DoorLockWire.WantKey, 414u, doorClass, DoorLockWire.LockModeNormal);
                    PendingDoorLockRequest renewed = client.pendingDoorRequestsByTxn[414u];
                    client.Receive(oldRefusal);
                    client.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                        86, 999u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 2));
                    Check(client.pendingDoorRequests.Count == 1 && ReferenceEquals(client.pendingDoorRequests[0], renewed)
                        && client.pendingDoorRequestsByTxn.ContainsKey(414u),
                        "duplicate or unmatched refusal preserves renewed request class=" + doorClass + " deferred=" + deferred);
                    client.sceneReady = true;
                    client.Tick();
                    Check(client.pendingDoorRequests.Count == 1 && client.pendingDoorRequestsByTxn.ContainsKey(414u)
                        && client.targets[86].locked && client.sends > 0,
                        "deferred locked replay preserves renewed request and retry class=" + doorClass + " deferred=" + deferred);
                    client.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                        86, 413u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 3));
                    Check(client.pendingDoorRequests.Count == 1 && client.pendingDoorRequestsByTxn.ContainsKey(414u),
                        "newer world revision with ended transaction cannot cancel renewed request class=" + doorClass);
                    client.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateUnlocked,
                        86, 414u, 12f, 14f, 1, DoorLockWire.LockModeNormal, 4));
                    Check(!client.targets[86].locked && client.pendingDoorRequests.Count == 0
                        && client.pendingDoorRequestsByTxn.Count == 0 && client.doorLockKeysCharged == 1
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 4,
                        "renewed transaction still pays exactly once on grant class=" + doorClass + " deferred=" + deferred);
                }
                EtgMultiplayerPlugin otherDoor = Fresh();
                otherDoor.targets[87] = new DoorModel { id = 87 };
                otherDoor.targets[88] = new DoorModel { id = 88 };
                otherDoor.Request(87, DoorLockWire.WantKey, 415u, doorClass, DoorLockWire.LockModeNormal);
                otherDoor.Request(88, DoorLockWire.WantKey, 416u, doorClass, DoorLockWire.LockModeNormal);
                otherDoor.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                    87, 416u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 1));
                Check(otherDoor.pendingDoorRequests.Count == 2 && otherDoor.pendingDoorRequestsByTxn.Count == 2,
                    "transaction for another door settles neither request class=" + doorClass);
                otherDoor.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                    87, 415u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 1));
                Check(otherDoor.pendingDoorRequests.Count == 1 && otherDoor.pendingDoorRequestsByTxn.ContainsKey(416u)
                    && !otherDoor.pendingDoorRequestsByTxn.ContainsKey(415u),
                    "matched refusal settles only its own door class=" + doorClass);
            }
        }

        private static void LockedSnapshotPendingRequestTests()
        {
            foreach (byte doorClass in new byte[] { DoorLockWire.ClassDoorController, DoorLockWire.ClassInteractableLock })
            {
                foreach (bool deferred in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin client = Fresh();
                    client.targets[81] = new DoorModel { id = 81 };
                    client.Request(81, DoorLockWire.WantKey, 401u, doorClass, DoorLockWire.LockModeNormal);
                    client.sceneReady = !deferred;
                    byte[] snapshot = DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                        81, 0u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 1);
                    client.Receive(snapshot);
                    client.sceneReady = true;
                    if (deferred) client.Tick();
                    Check(client.targets[81].locked && client.pendingDoorRequests.Count == 1
                        && client.pendingDoorRequestsByTxn.ContainsKey(401u),
                        "locked snapshot retains pending key request class=" + doorClass + " deferred=" + deferred);
#if DOOR_KEY_RESERVATION
                    const int expectedAvailable = 4;
#else
                    const int expectedAvailable = 5;
#endif
                    Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == expectedAvailable
                        && client.doorLockKeysCharged == 0,
                        "locked snapshot does not commit a key before authorization class=" + doorClass + " deferred=" + deferred);
                    client.Tick();
                    Check(client.sends > 0 && client.pendingDoorRequests.Count == 1,
                        "locked snapshot preserves key request retry class=" + doorClass + " deferred=" + deferred);
                    byte[] granted = DoorLockWire.BuildState(doorClass, DoorLockWire.StateUnlocked,
                        81, 401u, 12f, 14f, 1, DoorLockWire.LockModeNormal, 2);
                    client.Receive(granted);
                    Check(!client.targets[81].locked && client.pendingDoorRequests.Count == 0
                        && !client.pendingDoorRequestsByTxn.ContainsKey(401u)
                        && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 4
                        && client.doorLockKeysCharged == 1,
                        "grant after locked snapshot charges opener exactly once class=" + doorClass + " deferred=" + deferred);
                    client.Receive(granted);
                    client.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateUnlocked,
                        81, 0u, 12f, 14f, 1, DoorLockWire.LockModeNormal, 3));
                    Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 4
                        && client.doorLockKeysCharged == 1,
                        "duplicate grant and newer snapshot do not charge twice class=" + doorClass + " deferred=" + deferred);
                }
                EtgMultiplayerPlugin rejected = Fresh();
                rejected.targets[82] = new DoorModel { id = 82 };
                rejected.Request(82, DoorLockWire.WantKey, 402u, doorClass, DoorLockWire.LockModeNormal);
                rejected.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                    82, 402u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 1));
                Check(rejected.targets[82].locked && rejected.pendingDoorRequests.Count == 0
                    && !rejected.pendingDoorRequestsByTxn.ContainsKey(402u)
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5,
                    "explicit locked reply still completes refusal class=" + doorClass);

                EtgMultiplayerPlugin other = Fresh();
                other.targets[83] = new DoorModel { id = 83 };
                other.Request(83, DoorLockWire.WantKey, 403u, doorClass, DoorLockWire.LockModeNormal);
                other.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateLocked,
                    83, 0u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 1));
                other.Receive(DoorLockWire.BuildState(doorClass, DoorLockWire.StateUnlocked,
                    83, 404u, 12f, 14f, 2, DoorLockWire.LockModeNormal, 2));
                Check(!other.targets[83].locked && other.pendingDoorRequests.Count == 0
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5,
                    "other opener after locked snapshot cancels request without charging class=" + doorClass);
            }
        }

        private static void RatLockWireAndReplayTests()
        {
            // 1. Wire shape validation: ClassInteractableLock allows NORMAL(0), RESOURCEFUL_RAT(1), RAT_REWARD(3)
            //    and rejects NPC_JAIL(2) and unknown modes in both Request and State.
            foreach (byte validMode in new byte[] {
                DoorLockWire.LockModeNormal, DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                byte[] req = DoorLockWire.BuildRequest(7u, 1, DoorLockWire.ClassInteractableLock, 42, 12f, 14f, validMode);
                req[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                Check(DoorLockWire.ValidateRequest(req), "rat wire accepts request lockMode=" + validMode);
                byte[] stNoUnlocker = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                    DoorLockWire.StateUnlocked, 42, 7u, 12f, 14f, DoorLockWire.NoUnlocker, validMode, 1);
                Check(DoorLockWire.ValidateState(stNoUnlocker), "rat wire accepts StateUnlocked with NoUnlocker lockMode=" + validMode);
                byte[] stHost = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                    DoorLockWire.StateUnlocked, 42, 0u, 12f, 14f, 0, validMode, 1);
                Check(DoorLockWire.ValidateState(stHost), "rat wire accepts StateUnlocked with host slot lockMode=" + validMode);
            }
            foreach (byte badMode in new byte[] { 2, 4, 255 })
            {
                byte[] req = DoorLockWire.BuildRequest(7u, 1, DoorLockWire.ClassInteractableLock, 42, 12f, 14f, badMode);
                req[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                Check(!DoorLockWire.ValidateRequest(req), "rat wire rejects request lockMode=" + badMode);
                byte[] st = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                    DoorLockWire.StateUnlocked, 42, 7u, 12f, 14f, DoorLockWire.NoUnlocker, badMode, 1);
                Check(!DoorLockWire.ValidateState(st), "rat wire rejects state lockMode=" + badMode);
            }
            byte[] badUnlocker = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                DoorLockWire.StateUnlocked, 42, 7u, 12f, 14f, 4, DoorLockWire.LockModeResourcefulRat, 1);
            Check(!DoorLockWire.ValidateState(badUnlocker), "rat wire rejects out-of-range unlockedBy slot");
            byte[] badLockedUnlocker = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                DoorLockWire.StateLocked, 42, 0u, 12f, 14f, 0, DoorLockWire.LockModeResourcefulRat, 1);
            Check(!DoorLockWire.ValidateState(badLockedUnlocker), "rat wire rejects locked state with non-NoUnlocker");

            // 2. End-to-end WantUnlocked for both rat modes: host unlocks without charging, broadcasts unlockedBy=NoUnlocker;
            //    payer client clears pending request without double-unlock or extra debit; peer client opens without debit.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                InteractableLock hostLock = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode };
                host.targets[55] = hostLock;
                PendingDoorLockApply apply = new PendingDoorLockApply
                {
                    txn = 91u, id = 55, doorClass = DoorLockWire.ClassInteractableLock, lockMode = ratMode,
                    want = DoorLockWire.WantUnlocked, slot = 1, position = new Vector2(12f, 14f),
                    source = new PeerHandle(), epoch = host.sessionEpoch, floor = host.hostFloorCounter
                };
                host.ApplyDoorLockRequest(apply);
                Check(!hostLock.locked && host.writes == 1 && host.lastPublishedState != null,
                    "host ApplyDoorLockRequest unlocks rat lock mode=" + ratMode);
                Check(host.lastPublishedState[DoorLockWire.StateUnlockedByOffset] == DoorLockWire.NoUnlocker
                    && DoorLockWire.ValidateState(host.lastPublishedState),
                    "host broadcasts valid StateUnlocked with NoUnlocker for WantUnlocked mode=" + ratMode);

                // Payer client A (slot 1): already unlocked locally, has pending WantUnlocked request.
                EtgMultiplayerPlugin payer = Fresh();
                payer.mySlot = 1;
                InteractableLock payerLock = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                payer.targets[55] = payerLock;
                payer.Request(55, DoorLockWire.WantUnlocked);
                payer.Receive(host.lastPublishedState);
                Check(!payerLock.locked && payer.writes == 0 && payer.pendingDoorRequests.Count == 0
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2,
                    "payer client absorbs host state without re-unlocking or recharging mode=" + ratMode);

                // Non-payer peer client B (slot 2): still locked, receives same broadcast and opens with zero debit.
                EtgMultiplayerPlugin peer = Fresh();
                peer.mySlot = 2;
                InteractableLock peerLock = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = true };
                peer.targets[55] = peerLock;
                peer.Receive(host.lastPublishedState);
                Check(!peerLock.locked && peer.writes == 1
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2,
                    "non-payer peer client unlocks rat lock with zero debit mode=" + ratMode);

                // Late-joining client receives snapshot (txn=0, unlockedBy=NoUnlocker) and converges to unlocked.
                EtgMultiplayerPlugin late = Fresh();
                late.mySlot = 3;
                InteractableLock lateLock = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = true };
                late.targets[55] = lateLock;
                byte[] snapshot = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                    DoorLockWire.StateUnlocked, 55, 0u, 12f, 14f, DoorLockWire.NoUnlocker, ratMode, 2);
                late.Receive(snapshot);
                Check(!lateLock.locked && late.writes == 1
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2,
                    "late client converges rat lock from snapshot without charging mode=" + ratMode);

                // Authoritative LOCKED does not relock an unlocked rat lock, cancel in-flight WantUnlocked, or poison revision.
                EtgMultiplayerPlugin raceClient = Fresh();
                raceClient.mySlot = 1;
                InteractableLock raceLock = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                raceClient.targets[55] = raceLock;
                raceClient.Request(55, DoorLockWire.WantUnlocked);
                byte[] lockedSnap = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                    DoorLockWire.StateLocked, 55, 0u, 12f, 14f, DoorLockWire.NoUnlocker, ratMode, 1);
                raceClient.Receive(lockedSnap);
                raceClient.Tick();
                Check(!raceLock.locked && raceClient.writes == 0 && raceClient.doorLockRelocks == 0
                    && raceClient.pendingDoorRequests.Count == 1 && !raceClient.doorRevisionById.ContainsKey(55),
                    "rat lock ignores authoritative LOCKED without relocking mode=" + ratMode);
                // Subsequent StateUnlocked at revision 1 still admits and clears pending WantUnlocked.
                byte[] unlockRev1 = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                    DoorLockWire.StateUnlocked, 55, 91u, 12f, 14f, DoorLockWire.NoUnlocker, ratMode, 1);
                raceClient.Receive(unlockRev1);
                Check(!raceLock.locked && raceClient.pendingDoorRequests.Count == 0
                    && raceClient.doorStateById[55] == DoorLockWire.StateUnlocked,
                    "rat lock accepts StateUnlocked after ignored LOCKED mode=" + ratMode);

                // PublishSnapshotFor skips LOCKED for rat locks but still publishes UNLOCKED for late joiners.
                EtgMultiplayerPlugin snapPub = Fresh();
                snapPub.IsClient = false;
                InteractableLock lockedRat = new InteractableLock { id = 61, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = true };
                snapPub.PublishSnapshotFor(lockedRat);
                Check(snapPub.lastPublishedState == null && snapPub.doorLockSnapshots == 0,
                    "snapshot skips LOCKED for rat lock mode=" + ratMode);
                InteractableLock unlockedRat = new InteractableLock { id = 62, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                snapPub.PublishSnapshotFor(unlockedRat);
                Check(snapPub.lastPublishedState != null && snapPub.doorLockSnapshots == 1
                    && snapPub.lastPublishedState[DoorLockWire.StateOffset] == DoorLockWire.StateUnlocked
                    && DoorLockWire.ValidateState(snapPub.lastPublishedState),
                    "snapshot publishes UNLOCKED for rat lock mode=" + ratMode);
            }

            // Regression: NORMAL InteractableLock still relocks on authoritative LOCKED and publishes LOCKED snapshots.
            EtgMultiplayerPlugin normalClient = Fresh();
            InteractableLock normalClientLock = new InteractableLock { id = 70, lockMode = InteractableLock.InteractableLockMode.NORMAL, locked = false };
            normalClient.targets[70] = normalClientLock;
            byte[] normalLocked = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                DoorLockWire.StateLocked, 70, 0u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeNormal, 1);
            normalClient.Receive(normalLocked);
            Check(normalClientLock.locked && !normalClientLock.busted
                && normalClient.writes == 1 && normalClient.doorLockRelocks == 1,
                "normal InteractableLock still relocks on authoritative LOCKED");

            EtgMultiplayerPlugin normalSnapHost = Fresh();
            normalSnapHost.IsClient = false;
            InteractableLock normalLockedTarget = new InteractableLock { id = 71, lockMode = InteractableLock.InteractableLockMode.NORMAL, locked = true };
            normalSnapHost.PublishSnapshotFor(normalLockedTarget);
            Check(normalSnapHost.lastPublishedState != null && normalSnapHost.doorLockSnapshots == 1
                && normalSnapHost.lastPublishedState[DoorLockWire.StateOffset] == DoorLockWire.StateLocked,
                "snapshot still publishes LOCKED for normal InteractableLock");

            // 3. CollectDoorSnapshotTargets includes NORMAL, RESOURCEFUL_RAT, RAT_REWARD and excludes NPC_JAIL.
            EtgMultiplayerPlugin snapHost = Fresh();
            snapHost.IsClient = false;
            StaticReferenceManager.AllLocks.Clear();
            InteractableLock normalLock = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.NORMAL };
            InteractableLock ratLairLock = new InteractableLock { id = 2, lockMode = InteractableLock.InteractableLockMode.RESOURCEFUL_RAT };
            InteractableLock jailLock = new InteractableLock { id = 3, lockMode = InteractableLock.InteractableLockMode.NPC_JAIL };
            InteractableLock ratRewardLock = new InteractableLock { id = 4, lockMode = InteractableLock.InteractableLockMode.RAT_REWARD };
            StaticReferenceManager.AllLocks.Add(normalLock);
            StaticReferenceManager.AllLocks.Add(ratLairLock);
            StaticReferenceManager.AllLocks.Add(jailLock);
            StaticReferenceManager.AllLocks.Add(ratRewardLock);
            snapHost.CollectDoorSnapshotTargets();
            Check(snapHost.doorSnapshotTargets.Count == 3
                && snapHost.doorSnapshotTargets.Contains(normalLock)
                && snapHost.doorSnapshotTargets.Contains(ratLairLock)
                && snapHost.doorSnapshotTargets.Contains(ratRewardLock)
                && !snapHost.doorSnapshotTargets.Contains(jailLock),
                "snapshot collector includes NORMAL and both rat lock modes and excludes NPC_JAIL");
            StaticReferenceManager.AllLocks.Clear();
        }

        private static void ValidateStateGateAndNoUnlockerRegressionTests()
        {
            // 1. ValidateState gate drops invalid state packets before HandleDoorLockState.
            EtgMultiplayerPlugin rejectBadSlot = Fresh();
            rejectBadSlot.targets[1] = new DoorModel();
            byte[] badSlotPacket = DoorLockWire.BuildState(DoorLockWire.ClassDoorController,
                DoorLockWire.StateUnlocked, 1, 91u, 12f, 14f, 4, DoorLockWire.LockModeNormal, 1);
            rejectBadSlot.Receive(badSlotPacket);
            rejectBadSlot.Tick();
            Check(rejectBadSlot.validateRejects == 1
                && rejectBadSlot.doorRevisionById.Count == 0
                && rejectBadSlot.doorLockStatesReceived == 0
                && rejectBadSlot.writes == 0
                && rejectBadSlot.lookups == 0
                && rejectBadSlot.targets[1].locked,
                "ValidateState gate drops illegal unlockedBy=4 without mutating state");

            EtgMultiplayerPlugin rejectNpcJail = Fresh();
            InteractableLock jailTarget = new InteractableLock { id = 2, lockMode = InteractableLock.InteractableLockMode.NPC_JAIL };
            rejectNpcJail.targets[2] = jailTarget;
            byte[] badModePacket = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                DoorLockWire.StateUnlocked, 2, 91u, 12f, 14f, DoorLockWire.NoUnlocker,
                (byte)InteractableLock.InteractableLockMode.NPC_JAIL, 1);
            rejectNpcJail.Receive(badModePacket);
            rejectNpcJail.Tick();
            Check(rejectNpcJail.validateRejects == 1
                && rejectNpcJail.doorRevisionById.Count == 0
                && rejectNpcJail.doorLockStatesReceived == 0
                && rejectNpcJail.writes == 0
                && rejectNpcJail.lookups == 0
                && jailTarget.locked,
                "ValidateState gate drops NPC_JAIL lockMode=2 without mutating state");

            // 2. Regression #1496: StateUnlocked + NoUnlocker(255) (e.g. lockpicks WantUnlocked)
            //    passes ValidateState and applies to non-paying clients with zero key debit.
            EtgMultiplayerPlugin lockpickDoorClient = Fresh();
            lockpickDoorClient.targets[1] = new DoorModel();
            lockpickDoorClient.Receive(1, 1, DoorLockWire.StateUnlocked, DoorLockWire.NoUnlocker);
            Check(lockpickDoorClient.validateRejects == 0
                && lockpickDoorClient.doorRevisionById[1] == 1
                && lockpickDoorClient.doorStateById[1] == DoorLockWire.StateUnlocked
                && lockpickDoorClient.doorUnlockerById[1] == DoorLockWire.NoUnlocker
                && !lockpickDoorClient.targets[1].locked
                && lockpickDoorClient.writes == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5,
                "regression #1496: StateUnlocked + NoUnlocker(255) passes ValidateState and unlocks door");

            EtgMultiplayerPlugin lockpickHost = Fresh();
            lockpickHost.IsClient = false;
            DoorModel hostDoor = new DoorModel { id = 88, locked = true };
            lockpickHost.targets[88] = hostDoor;
            lockpickHost.ApplyDoorLockRequest(new PendingDoorLockApply
            {
                txn = 92u, id = 88, doorClass = DoorLockWire.ClassDoorController,
                lockMode = DoorLockWire.LockModeNormal, want = DoorLockWire.WantUnlocked,
                slot = 1, position = new Vector2(12f, 14f), source = new PeerHandle(),
                epoch = lockpickHost.sessionEpoch, floor = lockpickHost.hostFloorCounter
            });
            Check(!hostDoor.locked && lockpickHost.lastPublishedState != null
                && lockpickHost.lastPublishedState[DoorLockWire.StateUnlockedByOffset] == DoorLockWire.NoUnlocker
                && DoorLockWire.ValidateState(lockpickHost.lastPublishedState),
                "regression #1496: host WantUnlocked broadcasts valid StateUnlocked + NoUnlocker(255)");

            EtgMultiplayerPlugin lockpickPeer = Fresh();
            lockpickPeer.mySlot = 2;
            lockpickPeer.targets[88] = new DoorModel { id = 88, locked = true };
            lockpickPeer.Receive(lockpickHost.lastPublishedState);
            Check(lockpickPeer.validateRejects == 0
                && !lockpickPeer.targets[88].locked
                && lockpickPeer.doorRevisionById[88] == 1
                && lockpickPeer.doorStateById[88] == DoorLockWire.StateUnlocked
                && lockpickPeer.writes == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5,
                "regression #1496: peer client receives host WantUnlocked broadcast through ValidateState");

            EtgMultiplayerPlugin lockpickNormalLock = Fresh();
            InteractableLock normalLockTarget = new InteractableLock { id = 89, lockMode = InteractableLock.InteractableLockMode.NORMAL };
            lockpickNormalLock.targets[89] = normalLockTarget;
            byte[] normalNoUnlocker = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock,
                DoorLockWire.StateUnlocked, 89, 93u, 12f, 14f, DoorLockWire.NoUnlocker,
                DoorLockWire.LockModeNormal, 1);
            lockpickNormalLock.Receive(normalNoUnlocker);
            Check(lockpickNormalLock.validateRejects == 0
                && !normalLockTarget.locked
                && lockpickNormalLock.doorRevisionById[89] == 1
                && lockpickNormalLock.doorStateById[89] == DoorLockWire.StateUnlocked
                && lockpickNormalLock.writes == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5,
                "regression #1496: normal InteractableLock StateUnlocked + NoUnlocker(255) passes ValidateState");
        }

        private static void RatLockRefundTests()
        {
            // 1. Wire flag roundtrip and backward-compatible ValidateState.
            byte[] flagged = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                55, 92u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeRatReward, 1,
                DoorLockWire.StateFlagRefund);
            byte dc, st, ub, lm, rev, fl;
            int did;
            uint rtxn;
            float rx, ry;
            Check(DoorLockWire.ValidateState(flagged)
                && DoorLockWire.ReadState(flagged, out dc, out st, out did, out rtxn, out rx, out ry,
                    out ub, out lm, out rev, out fl)
                && fl == DoorLockWire.StateFlagRefund
                && flagged[DoorLockWire.StateFlagsOffset] == DoorLockWire.StateFlagRefund,
                "rat_refund_wire_flags_roundtrip");

            // 2. Host marks late client WantUnlocked on already-unlocked rat lock with StateFlagRefund;
            //    normal lockpick / WantKey / host slot do not get StateFlagRefund.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                InteractableLock hostLock = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode };
                host.targets[55] = hostLock;
                // Client A opens first
                host.ApplyDoorLockRequest(new PendingDoorLockApply
                {
                    txn = 91u, id = 55, doorClass = DoorLockWire.ClassInteractableLock, lockMode = ratMode,
                    want = DoorLockWire.WantUnlocked, slot = 1, position = new Vector2(12f, 14f),
                    source = new PeerHandle(), epoch = host.sessionEpoch, floor = host.hostFloorCounter
                });
                Check(host.lastPublishedState != null
                    && host.lastPublishedState[DoorLockWire.StateFlagsOffset] == 0,
                    "rat_refund_host_normal_open_no_flag mode=" + ratMode);
                // Client B arrives late on already-open rat lock
                host.lastDirectState = null;
                host.ApplyDoorLockRequest(new PendingDoorLockApply
                {
                    txn = 92u, id = 55, doorClass = DoorLockWire.ClassInteractableLock, lockMode = ratMode,
                    want = DoorLockWire.WantUnlocked, slot = 2, position = new Vector2(12f, 14f),
                    source = new PeerHandle(), epoch = host.sessionEpoch, floor = host.hostFloorCounter
                });
                Check(host.lastDirectState != null
                    && DoorLockWire.ReadState(host.lastDirectState, out dc, out st, out did, out rtxn, out rx, out ry,
                        out ub, out lm, out rev, out fl)
                    && st == DoorLockWire.StateUnlocked && did == 55 && rtxn == 92u
                    && fl == DoorLockWire.StateFlagRefund,
                    "rat_refund_host_marks_late_client_want_unlocked mode=" + ratMode);
            }
            // Normal lockpick late WantUnlocked does not get StateFlagRefund.
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                InteractableLock normalLock = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.NORMAL, locked = false };
                host.targets[56] = normalLock;
                host.doorStateById[56] = DoorLockWire.StateUnlocked;
                host.ApplyDoorLockRequest(new PendingDoorLockApply
                {
                    txn = 93u, id = 56, doorClass = DoorLockWire.ClassInteractableLock, lockMode = DoorLockWire.LockModeNormal,
                    want = DoorLockWire.WantUnlocked, slot = 2, position = new Vector2(12f, 14f),
                    source = new PeerHandle(), epoch = host.sessionEpoch, floor = host.hostFloorCounter
                });
                Check(host.lastDirectState != null && host.lastDirectState[DoorLockWire.StateFlagsOffset] == 0,
                    "rat_refund_host_normal_lock_no_flag");
            }

            // 3. RAT_REWARD refund: increments ResourcefulRatKeys once, clears pending, duplicate refund ignored.
            {
                EtgMultiplayerPlugin client = Fresh();
                client.mySlot = 2;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                client.targets[55] = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RAT_REWARD, locked = false };
                client.Request(55, DoorLockWire.WantUnlocked, 92u);
                byte[] refundPkt = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 92u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeRatReward, 1,
                    DoorLockWire.StateFlagRefund);
                client.Receive(refundPkt);
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                    && client.doorLockRatRefunds == 1
                    && client.pendingDoorRequests.Count == 0
                    && client.pendingDoorRequestsByTxn.Count == 0,
                    "rat_refund_rat_reward_key_once");
                // Duplicate refund packet (same rev and newer rev) does not refund a second time.
                client.Receive(refundPkt);
                byte[] refundRev2 = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 92u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeRatReward, 2,
                    DoorLockWire.StateFlagRefund);
                client.Receive(refundRev2);
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                    && client.doorLockRatRefunds == 1,
                    "rat_refund_rat_reward_duplicate_ignored");
            }

            // 4. RESOURCEFUL_RAT refund: instantiates SpecialKeyItem(727) and calls AcquirePassiveItem once.
            {
                EtgMultiplayerPlugin client = Fresh();
                client.mySlot = 2;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                PickupObject prefab = PickupObjectDatabase.GetById(727);
                client.targets[55] = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RESOURCEFUL_RAT, locked = false };
                client.Request(55, DoorLockWire.WantUnlocked, 95u);
                byte[] refundPkt = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 95u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeResourcefulRat, 1,
                    DoorLockWire.StateFlagRefund);
                client.Receive(refundPkt);
                Check(player.acquirePassiveCalls == 1
                    && player.passiveItems.Count == 1
                    && player.passiveItems[0] is SpecialKeyItem
                    && player.passiveItems[0] != prefab
                    && player.passiveItems[0].PickupObjectId == 727
                    && ((SpecialKeyItem)player.passiveItems[0]).keyType == SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR
                    && GameUIRoot.Instance.updateConsumablesCalls == 1
                    && client.doorLockRatRefunds == 1
                    && client.pendingDoorRequests.Count == 0,
                    "rat_refund_special_key_item_via_acquire_passive");
                FieldInfo pickedUpField = typeof(PassiveItem).GetField(
                    "m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic);
                Check(pickedUpField != null
                    && (bool)pickedUpField.GetValue(player.passiveItems[0])
                    && player.passiveItems[0].PickedUp
                    && player.lastAcquiredPickedUp
                    && !((PassiveItem)prefab).PickedUp,
                    "rat_refund_special_key_item_sets_picked_up_before_acquire");
                // Duplicate refund does not add a second SpecialKeyItem.
                client.Receive(refundPkt);
                Check(player.acquirePassiveCalls == 1 && player.passiveItems.Count == 1
                    && client.doorLockRatRefunds == 1,
                    "rat_refund_special_key_item_duplicate_ignored");
            }

            // 5. Real-world race ordering (ORDER 2): opener broadcast arrives BEFORE unicast refund (even with same txn & same rev).
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                InteractableLock hostLock = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode };
                host.targets[55] = hostLock;
                host.ApplyDoorLockRequest(new PendingDoorLockApply
                {
                    txn = 1u, id = 55, doorClass = DoorLockWire.ClassInteractableLock, lockMode = ratMode,
                    want = DoorLockWire.WantUnlocked, slot = 1, position = new Vector2(12f, 14f),
                    source = new PeerHandle(), epoch = host.sessionEpoch, floor = host.hostFloorCounter
                });
                byte[] broadcastA = host.lastPublishedState;
                host.ApplyDoorLockRequest(new PendingDoorLockApply
                {
                    txn = 1u, id = 55, doorClass = DoorLockWire.ClassInteractableLock, lockMode = ratMode,
                    want = DoorLockWire.WantUnlocked, slot = 2, position = new Vector2(12f, 14f),
                    source = new PeerHandle(), epoch = host.sessionEpoch, floor = host.hostFloorCounter
                });
                byte[] directRefundB = host.lastDirectState;

                EtgMultiplayerPlugin clientB = Fresh();
                clientB.mySlot = 2;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                clientB.targets[55] = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                clientB.Request(55, DoorLockWire.WantUnlocked, 1u);
                // Broadcast from A arrives FIRST -> no refund yet, pending request cleared.
                clientB.Receive(broadcastA);
                Check(clientB.pendingDoorRequests.Count == 0
                    && clientB.doorLockRatRefunds == 0
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 1
                    && GameManager.Instance.PrimaryPlayer.passiveItems.Count == 0,
                    "rat_refund_order2_broadcast_first_no_early_refund mode=" + ratMode);
                // Direct refund for B arrives SECOND at same rev=1 -> refunds once.
                clientB.Receive(directRefundB);
                bool refunded = ratMode == DoorLockWire.LockModeRatReward
                    ? GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                    : (GameManager.Instance.PrimaryPlayer.passiveItems.Count == 1
                        && GameManager.Instance.PrimaryPlayer.acquirePassiveCalls == 1);
                Check(refunded && clientB.doorLockRatRefunds == 1,
                    "rat_refund_order2_direct_after_broadcast_refunds_once mode=" + ratMode);
                // Repeated direct refund is ignored.
                clientB.Receive(directRefundB);
                Check(clientB.doorLockRatRefunds == 1
                    && (ratMode == DoorLockWire.LockModeRatReward
                        ? GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                        : GameManager.Instance.PrimaryPlayer.passiveItems.Count == 1),
                    "rat_refund_order2_duplicate_ignored mode=" + ratMode);
            }

            // 6. Normal unlock receipt where unlockedBy == LocalDoorSlot does NOT refund.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin client = Fresh();
                client.mySlot = 2;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                client.targets[55] = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                client.Request(55, DoorLockWire.WantUnlocked, 96u);
                byte[] ownReceipt = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 96u, 12f, 14f, 2, ratMode, 1, DoorLockWire.StateFlagRefund);
                client.Receive(ownReceipt);
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 1
                    && GameManager.Instance.PrimaryPlayer.passiveItems.Count == 0
                    && GameManager.Instance.PrimaryPlayer.acquirePassiveCalls == 0
                    && client.doorLockRatRefunds == 0
                    && client.pendingDoorRequests.Count == 0,
                    "rat_refund_skipped_when_unlocked_by_local_slot mode=" + ratMode);
            }

            // 7. Refund packet without matching pending request (none / wrong txn / wrong id / WantKey) does NOT refund.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin observer = Fresh();
                observer.mySlot = 3;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                observer.targets[55] = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = true };
                byte[] strayRefund = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 97u, 12f, 14f, DoorLockWire.NoUnlocker, ratMode, 1, DoorLockWire.StateFlagRefund);
                observer.Receive(strayRefund);
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 1
                    && GameManager.Instance.PrimaryPlayer.passiveItems.Count == 0
                    && observer.doorLockRatRefunds == 0
                    && !((InteractableLock)observer.targets[55]).locked,
                    "rat_refund_skipped_without_pending_request mode=" + ratMode);

                // Wrong txn / WantKey pending request does not match refund.
                EtgMultiplayerPlugin mismatch = Fresh();
                mismatch.mySlot = 2;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                mismatch.targets[55] = new InteractableLock { lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                mismatch.Request(55, DoorLockWire.WantUnlocked, 100u);
                mismatch.Receive(strayRefund);
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 1
                    && GameManager.Instance.PrimaryPlayer.passiveItems.Count == 0
                    && mismatch.doorLockRatRefunds == 0,
                    "rat_refund_skipped_on_txn_mismatch mode=" + ratMode);
            }

            // 8. ClearDoorLockState clears ratRefundPendingById so stale refund after floor reset is ignored.
            {
                EtgMultiplayerPlugin client = Fresh();
                client.mySlot = 2;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                client.targets[55] = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RAT_REWARD, locked = false };
                client.Request(55, DoorLockWire.WantUnlocked, 98u);
                byte[] broadcast = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 91u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeRatReward, 1);
                client.Receive(broadcast);
                client.Clear();
                byte[] lateRefund = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 98u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeRatReward, 1,
                    DoorLockWire.StateFlagRefund);
                client.Receive(lateRefund);
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 1
                    && client.doorLockRatRefunds == 0,
                    "rat_refund_world_clear_drops_pending_refund");
            }

            // 9. Ledger dedup branch resends StateFlagRefund on dropped refund retry and refunds once (idempotent via ratRefundPendingById).
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                InteractableLock hostLock = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = true };
                host.targets[55] = hostLock;
                Peer peerA = new Peer { assignedSlot = 1 };
                Peer peerB = new Peer { assignedSlot = 2 };

                // Client A opens first via HandleDoorLockRequest -> ApplyDoorLockRequest.
                byte[] reqA = DoorLockWire.BuildRequest(91u, 1, DoorLockWire.ClassInteractableLock, 55, 12f, 14f, ratMode);
                reqA[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                host.HandleDoorLockRequest(reqA, peerA);
                Check(host.pendingDoorApplies.Count == 1, "rat_refund_ledger_dedup_enqueues_first_opener mode=" + ratMode);
                PendingDoorLockApply applyA = host.pendingDoorApplies[0];
                host.pendingDoorApplies.RemoveAt(0);
                host.ApplyDoorLockRequest(applyA);
                byte[] broadcastA = host.lastPublishedState;

                // First opener retry hitting ledger dedup must NOT carry StateFlagRefund.
                host.lastDirectState = null;
                host.HandleDoorLockRequest(reqA, peerA);
                Check(host.lastDirectState != null
                    && DoorLockWire.ValidateState(host.lastDirectState)
                    && host.lastDirectState[DoorLockWire.StateFlagsOffset] == 0
                    && host.pendingDoorApplies.Count == 0,
                    "rat_refund_ledger_dedup_first_opener_no_flag mode=" + ratMode);

                // Client B arrives late on already-unlocked rat lock; initial refund unicast is dropped.
                byte[] reqB = DoorLockWire.BuildRequest(92u, 2, DoorLockWire.ClassInteractableLock, 55, 12f, 14f, ratMode);
                reqB[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                host.HandleDoorLockRequest(reqB, peerB);
                Check(host.pendingDoorApplies.Count == 1, "rat_refund_ledger_dedup_enqueues_late_client mode=" + ratMode);
                PendingDoorLockApply applyB = host.pendingDoorApplies[0];
                host.pendingDoorApplies.RemoveAt(0);
                host.ApplyDoorLockRequest(applyB);
                Check(host.lastDirectState != null
                    && host.lastDirectState[DoorLockWire.StateFlagsOffset] == DoorLockWire.StateFlagRefund,
                    "rat_refund_ledger_dedup_initial_refund_sent mode=" + ratMode);
                // Simulate initial unicast refund dropped on network.
                host.lastDirectState = null;

                // Client B already absorbed A's broadcast -> pending cleared, ratRefundPendingById[55] = 92u.
                EtgMultiplayerPlugin clientB = Fresh();
                clientB.mySlot = 2;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                clientB.targets[55] = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                clientB.Request(55, DoorLockWire.WantUnlocked, 92u);
                clientB.Receive(broadcastA);
                Check(clientB.pendingDoorRequests.Count == 0 && clientB.doorLockRatRefunds == 0,
                    "rat_refund_ledger_dedup_client_waiting_for_refund mode=" + ratMode);

                // Client B retries reqB -> host hits connection.environmentLedger dedup and resends StateFlagRefund.
                long dupBefore = host.doorLockDuplicates;
                host.HandleDoorLockRequest(reqB, peerB);
                Check(host.doorLockDuplicates == dupBefore + 1
                    && host.pendingDoorApplies.Count == 0
                    && host.lastDirectState != null
                    && DoorLockWire.ValidateState(host.lastDirectState)
                    && DoorLockWire.ReadState(host.lastDirectState, out dc, out st, out did, out rtxn, out rx, out ry,
                        out ub, out lm, out rev, out fl)
                    && st == DoorLockWire.StateUnlocked && did == 55 && rtxn == 92u
                    && fl == DoorLockWire.StateFlagRefund,
                    "rat_refund_ledger_dedup_resends_flag_and_refunds_once mode=" + ratMode);

                // Deliver retried refund through ValidateState -> refunds once.
                clientB.Receive(host.lastDirectState);
                bool refundedOnce = ratMode == DoorLockWire.LockModeRatReward
                    ? GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                    : (GameManager.Instance.PrimaryPlayer.passiveItems.Count == 1
                        && GameManager.Instance.PrimaryPlayer.acquirePassiveCalls == 1
                        && GameManager.Instance.PrimaryPlayer.passiveItems[0].PickedUp
                        && GameManager.Instance.PrimaryPlayer.lastAcquiredPickedUp);
                Check(clientB.validateRejects == 0 && refundedOnce && clientB.doorLockRatRefunds == 1,
                    "rat_refund_ledger_dedup_retry_refunds_client_once mode=" + ratMode);

                // Another retry hitting ledger dedup still carries flag, but ratRefundPendingById prevents second refund.
                host.lastDirectState = null;
                host.HandleDoorLockRequest(reqB, peerB);
                Check(host.lastDirectState != null
                    && host.lastDirectState[DoorLockWire.StateFlagsOffset] == DoorLockWire.StateFlagRefund,
                    "rat_refund_ledger_dedup_second_retry_has_flag mode=" + ratMode);
                clientB.Receive(host.lastDirectState);
                Check(clientB.doorLockRatRefunds == 1
                    && (ratMode == DoorLockWire.LockModeRatReward
                        ? GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                        : GameManager.Instance.PrimaryPlayer.passiveItems.Count == 1),
                    "rat_refund_ledger_dedup_duplicate_retry_ignored mode=" + ratMode);
            }

            // 10. Refused request (lookup miss) does not gain StateFlagRefund on later ledger dedup retry.
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                Peer peerC = new Peer { assignedSlot = 3 };
                byte[] reqMissing = DoorLockWire.BuildRequest(99u, 3, DoorLockWire.ClassInteractableLock, 59, 12f, 14f,
                    DoorLockWire.LockModeResourcefulRat);
                reqMissing[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                host.HandleDoorLockRequest(reqMissing, peerC);
                PendingDoorLockApply applyMissing = host.pendingDoorApplies[0];
                host.pendingDoorApplies.RemoveAt(0);
                host.ApplyDoorLockRequest(applyMissing);
                host.doorStateById[59] = DoorLockWire.StateUnlocked;
                host.lastDirectState = null;
                host.HandleDoorLockRequest(reqMissing, peerC);
                Check(host.lastDirectState != null
                    && DoorLockWire.ValidateState(host.lastDirectState)
                    && host.lastDirectState[DoorLockWire.StateFlagsOffset] == 0,
                    "rat_refund_ledger_dedup_refused_request_no_flag");
            }

            // 11. Real Gnawed Key vs KeyBulletPickup 727 + ReplayDoorLockSnapshotsTo runtime rat locks.
            {
                EtgMultiplayerPlugin clientDb = Fresh();
                clientDb.mySlot = 2;
                PickupObject wrongKey = new PickupObject { PickupObjectId = 727 };
                wrongKey.gameObject = new GameObject { component = wrongKey };
                PickupObjectDatabase.Entries[727] = wrongKey;
                SpecialKeyItem realGnawedKey = new SpecialKeyItem
                {
                    PickupObjectId = 316,
                    keyType = SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR
                };
                realGnawedKey.gameObject = new GameObject { component = realGnawedKey };
                PickupObjectDatabase.Entries[316] = realGnawedKey;
                PickupObjectDatabase.HasInstance = true;
                PickupObjectDatabase.Instance.Objects.Add(wrongKey);
                PickupObjectDatabase.Instance.Objects.Add(realGnawedKey);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                clientDb.targets[55] = new InteractableLock { id = 55, lockMode = InteractableLock.InteractableLockMode.RESOURCEFUL_RAT, locked = false };
                clientDb.Request(55, DoorLockWire.WantUnlocked, 301u, DoorLockWire.ClassInteractableLock, DoorLockWire.LockModeResourcefulRat);
                byte[] refundDbPkt = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 301u, 12f, 14f, DoorLockWire.NoUnlocker, DoorLockWire.LockModeResourcefulRat, 1, DoorLockWire.StateFlagRefund);
                clientDb.Receive(refundDbPkt);
                Check(player.passiveItems.Count == 1
                    && player.passiveItems[0] is SpecialKeyItem
                    && player.passiveItems[0].PickupObjectId == 316
                    && clientDb.ratLairSpecialKeyItemId == 316
                    && clientDb.doorLockRatRefunds == 1,
                    "rat_refund_resolves_real_special_key_when_727_is_not_special_key");
            }
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                StaticReferenceManager.AllLocks.Clear();
                InteractableLock unlockedRatLock = new InteractableLock
                {
                    id = 64,
                    lockMode = InteractableLock.InteractableLockMode.RESOURCEFUL_RAT,
                    locked = false
                };
                StaticReferenceManager.AllLocks.Add(unlockedRatLock);
                host.ReplayDoorLockSnapshotsTo(new PeerHandle());
                StaticReferenceManager.AllLocks.Clear();
                Check(host.doorLockSnapshots == 1
                    && host.lastDirectState != null
                    && DoorLockWire.ValidateState(host.lastDirectState)
                    && host.lastDirectState[DoorLockWire.StateOffset] == DoorLockWire.StateUnlocked
                    && host.lastDirectState[DoorLockWire.StateLockModeOffset] == DoorLockWire.LockModeResourcefulRat,
                    "replay_door_lock_snapshots_replays_unlocked_rat_lock");
            }
        }

        private static void RatLockRejectRelockTests()
        {
            byte dc, st, ub, lm, rev, fl;
            int did;
            uint rtxn;
            float rx, ry;

            // 1. Out-of-range rejection on host -> client relocks, refunds key once, clears pending,
            //    does not poison revision, and accepts a later in-range unlock at rev=1.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                host.coopPosition = new Vector2(100f, 100f);
                InteractableLock hostLock = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = true };
                host.targets[55] = hostLock;
                Peer peerA = new Peer { assignedSlot = 1 };

                byte[] reqFar = DoorLockWire.BuildRequest(201u, 1, DoorLockWire.ClassInteractableLock, 55, 12f, 14f, ratMode);
                reqFar[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                host.HandleDoorLockRequest(reqFar, peerA);
                PendingDoorLockApply applyFar = host.pendingDoorApplies[0];
                host.pendingDoorApplies.RemoveAt(0);
                host.ApplyDoorLockRequest(applyFar);
                Check(hostLock.locked && host.doorLockRejects == 1 && host.lastDirectState != null
                    && DoorLockWire.ValidateState(host.lastDirectState)
                    && DoorLockWire.ReadState(host.lastDirectState, out dc, out st, out did, out rtxn, out rx, out ry,
                        out ub, out lm, out rev, out fl)
                    && st == DoorLockWire.StateLocked && did == 55 && rtxn == 201u
                    && fl == DoorLockWire.StateFlagRefund,
                    "rat_reject_out_of_range_host_sends_locked_refund mode=" + ratMode);

                EtgMultiplayerPlugin clientA = Fresh();
                clientA.mySlot = 1;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                InteractableLock clientLock = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                clientA.targets[55] = clientLock;
                clientA.Request(55, DoorLockWire.WantUnlocked, 201u, DoorLockWire.ClassInteractableLock, ratMode);
                clientA.Receive(host.lastDirectState);
                bool refunded = ratMode == DoorLockWire.LockModeRatReward
                    ? GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                    : (GameManager.Instance.PrimaryPlayer.passiveItems.Count == 1
                        && GameManager.Instance.PrimaryPlayer.acquirePassiveCalls == 1
                        && GameManager.Instance.PrimaryPlayer.passiveItems[0].PickedUp
                        && GameManager.Instance.PrimaryPlayer.lastAcquiredPickedUp);
                Check(clientLock.locked && clientA.doorLockRelocks == 1 && clientA.writes == 1
                    && clientA.pendingDoorRequests.Count == 0 && clientA.pendingDoorRequestsByTxn.Count == 0
                    && !clientA.doorRevisionById.ContainsKey(55)
                    && refunded && clientA.doorLockRatRefunds == 1,
                    "rat_reject_out_of_range_relocks_and_refunds mode=" + ratMode);

                // Duplicate rejection packet is ignored (no second relock or second refund).
                clientA.Receive(host.lastDirectState);
                Check(clientA.doorLockRelocks == 1 && clientA.writes == 1 && clientA.doorLockRatRefunds == 1
                    && (ratMode == DoorLockWire.LockModeRatReward
                        ? GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                        : GameManager.Instance.PrimaryPlayer.passiveItems.Count == 1),
                    "rat_reject_out_of_range_duplicate_ignored mode=" + ratMode);

                // Client moves into range and retries with new txn -> host unlocks at rev=1, client admits cleanly.
                host.coopPosition = new Vector2(12f, 14f);
                byte[] reqNear = DoorLockWire.BuildRequest(202u, 1, DoorLockWire.ClassInteractableLock, 55, 12f, 14f, ratMode);
                reqNear[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                host.HandleDoorLockRequest(reqNear, peerA);
                PendingDoorLockApply applyNear = host.pendingDoorApplies[0];
                host.pendingDoorApplies.RemoveAt(0);
                host.ApplyDoorLockRequest(applyNear);
                Check(!hostLock.locked && host.lastPublishedState != null,
                    "rat_reject_retry_in_range_host_unlocks mode=" + ratMode);

                clientLock.locked = false;
                clientA.Request(55, DoorLockWire.WantUnlocked, 202u, DoorLockWire.ClassInteractableLock, ratMode);
                clientA.Receive(host.lastPublishedState);
                Check(!clientLock.locked && clientA.pendingDoorRequests.Count == 0
                    && clientA.doorStateById[55] == DoorLockWire.StateUnlocked
                    && clientA.doorRevisionById[55] == 1
                    && clientA.doorLockRatRefunds == 1,
                    "rat_reject_follow_up_unlock_rev1_admitted mode=" + ratMode);
            }

            // 2. Lookup miss rejection on host -> client relocks and refunds; ledger dedup retry resends refund while still locked.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                Peer peerA = new Peer { assignedSlot = 1 };
                byte[] reqMiss = DoorLockWire.BuildRequest(203u, 1, DoorLockWire.ClassInteractableLock, 58, 12f, 14f, ratMode);
                reqMiss[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                host.HandleDoorLockRequest(reqMiss, peerA);
                PendingDoorLockApply applyMiss = host.pendingDoorApplies[0];
                host.pendingDoorApplies.RemoveAt(0);
                host.ApplyDoorLockRequest(applyMiss);
                Check(host.doorLockLookupMisses == 1 && host.lastDirectState != null
                    && DoorLockWire.ValidateState(host.lastDirectState)
                    && DoorLockWire.ReadState(host.lastDirectState, out dc, out st, out did, out rtxn, out rx, out ry,
                        out ub, out lm, out rev, out fl)
                    && st == DoorLockWire.StateLocked && did == 58 && rtxn == 203u
                    && fl == DoorLockWire.StateFlagRefund,
                    "rat_reject_lookup_miss_host_sends_locked_refund mode=" + ratMode);

                // Initial rejection lost -> client retries and host ledger dedup resends StateLocked + StateFlagRefund.
                host.lastDirectState = null;
                host.HandleDoorLockRequest(reqMiss, peerA);
                Check(host.lastDirectState != null
                    && DoorLockWire.ValidateState(host.lastDirectState)
                    && host.lastDirectState[DoorLockWire.StateOffset] == DoorLockWire.StateLocked
                    && host.lastDirectState[DoorLockWire.StateFlagsOffset] == DoorLockWire.StateFlagRefund,
                    "rat_reject_lookup_miss_ledger_dedup_resends_refund mode=" + ratMode);

                EtgMultiplayerPlugin clientA = Fresh();
                clientA.mySlot = 1;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                InteractableLock clientLock = new InteractableLock { id = 58, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                clientA.targets[58] = clientLock;
                clientA.Request(58, DoorLockWire.WantUnlocked, 203u, DoorLockWire.ClassInteractableLock, ratMode);
                clientA.Receive(host.lastDirectState);
                bool refunded = ratMode == DoorLockWire.LockModeRatReward
                    ? GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                    : (GameManager.Instance.PrimaryPlayer.passiveItems.Count == 1
                        && GameManager.Instance.PrimaryPlayer.acquirePassiveCalls == 1);
                Check(clientLock.locked && clientA.doorLockRelocks == 1 && clientA.pendingDoorRequests.Count == 0
                    && refunded && clientA.doorLockRatRefunds == 1,
                    "rat_reject_lookup_miss_relocks_and_refunds mode=" + ratMode);
            }

            // 3. Missing requester position rejection on host -> client relocks and refunds.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                host.hasCoopPosition = false;
                host.targets[57] = new InteractableLock { id = 57, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = true };
                Peer peerA = new Peer { assignedSlot = 1 };
                byte[] reqNoPos = DoorLockWire.BuildRequest(204u, 1, DoorLockWire.ClassInteractableLock, 57, 12f, 14f, ratMode);
                reqNoPos[DoorLockWire.WantOffset] = DoorLockWire.WantUnlocked;
                host.HandleDoorLockRequest(reqNoPos, peerA);
                PendingDoorLockApply applyNoPos = host.pendingDoorApplies[0];
                host.pendingDoorApplies.RemoveAt(0);
                host.ApplyDoorLockRequest(applyNoPos);
                Check(host.doorLockRejects == 1 && host.lastDirectState != null
                    && host.lastDirectState[DoorLockWire.StateOffset] == DoorLockWire.StateLocked
                    && host.lastDirectState[DoorLockWire.StateFlagsOffset] == DoorLockWire.StateFlagRefund,
                    "rat_reject_no_coop_position_host_sends_locked_refund mode=" + ratMode);

                EtgMultiplayerPlugin clientA = Fresh();
                clientA.mySlot = 1;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                InteractableLock clientLock = new InteractableLock { id = 57, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                clientA.targets[57] = clientLock;
                clientA.Request(57, DoorLockWire.WantUnlocked, 204u, DoorLockWire.ClassInteractableLock, ratMode);
                clientA.Receive(host.lastDirectState);
                Check(clientLock.locked && clientA.doorLockRelocks == 1 && clientA.doorLockRatRefunds == 1,
                    "rat_reject_no_coop_position_relocks_and_refunds mode=" + ratMode);
            }

            // 4. Snapshot LOCKED (txn == 0) still ignored (#1495 regression protection) & foreign non-zero txn ignored.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin clientA = Fresh();
                clientA.mySlot = 1;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                InteractableLock clientLock = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                clientA.targets[55] = clientLock;
                clientA.Request(55, DoorLockWire.WantUnlocked, 205u, DoorLockWire.ClassInteractableLock, ratMode);

                byte[] snapLocked = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateLocked,
                    55, 0u, 12f, 14f, DoorLockWire.NoUnlocker, ratMode, 1, DoorLockWire.StateFlagRefund);
                clientA.Receive(snapLocked);
                Check(!clientLock.locked && clientA.doorLockRelocks == 0 && clientA.doorLockRatRefunds == 0
                    && clientA.pendingDoorRequests.Count == 1 && !clientA.doorRevisionById.ContainsKey(55),
                    "rat_reject_snapshot_txn_zero_still_ignored mode=" + ratMode);

                byte[] foreignReject = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateLocked,
                    55, 999u, 12f, 14f, DoorLockWire.NoUnlocker, ratMode, 1, DoorLockWire.StateFlagRefund);
                clientA.Receive(foreignReject);
                Check(!clientLock.locked && clientA.doorLockRelocks == 0 && clientA.doorLockRatRefunds == 0
                    && clientA.pendingDoorRequests.Count == 1,
                    "rat_reject_other_client_txn_ignored mode=" + ratMode);
            }

            // 5. Epoch/floor mismatch silently dropped on host -> client relocks on WantUnlocked timeout (without key refund);
            //    NORMAL WantUnlocked (lockpick) does not relock on timeout.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin host = Fresh();
                host.IsClient = false;
                host.targets[55] = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = true };
                host.ApplyDoorLockRequest(new PendingDoorLockApply
                {
                    txn = 207u, id = 55, doorClass = DoorLockWire.ClassInteractableLock, lockMode = ratMode,
                    want = DoorLockWire.WantUnlocked, slot = 1, position = new Vector2(12f, 14f),
                    source = new PeerHandle(), epoch = host.sessionEpoch, floor = host.hostFloorCounter - 1
                });
                Check(host.doorLockRejects == 1 && host.lastDirectState == null && host.lastPublishedState == null,
                    "rat_reject_floor_mismatch_host_drops_silently mode=" + ratMode);

                EtgMultiplayerPlugin clientA = Fresh();
                clientA.mySlot = 1;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                InteractableLock clientLock = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                clientA.targets[55] = clientLock;
                clientA.Request(55, DoorLockWire.WantUnlocked, 207u, DoorLockWire.ClassInteractableLock, ratMode);
                Time.unscaledTime += 6f;
                clientA.Tick();
                Check(clientLock.locked && clientA.doorLockRelocks == 1 && clientA.doorLockRequestExpired == 1
                    && clientA.pendingDoorRequests.Count == 0 && clientA.doorLockRatRefunds == 0
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 1
                    && GameManager.Instance.PrimaryPlayer.passiveItems.Count == 0,
                    "rat_reject_timeout_after_epoch_floor_drop_relocks mode=" + ratMode);
            }
            {
                EtgMultiplayerPlugin normalClient = Fresh();
                InteractableLock normalLock = new InteractableLock { id = 75, lockMode = InteractableLock.InteractableLockMode.NORMAL, locked = false };
                normalClient.targets[75] = normalLock;
                normalClient.Request(75, DoorLockWire.WantUnlocked, 208u, DoorLockWire.ClassInteractableLock, DoorLockWire.LockModeNormal);
                Time.unscaledTime += 6f;
                normalClient.Tick();
                Check(!normalLock.locked && normalClient.doorLockRelocks == 0 && normalClient.doorLockRequestExpired == 1,
                    "normal_want_unlocked_timeout_does_not_relock");
            }

            // 6. Out-of-order race: peer UNLOCKED broadcast arrives before delayed host rejection LOCKED ->
            //    door stays unlocked, delayed rejection still refunds once via ratRefundPendingById.
            foreach (byte ratMode in new byte[] { DoorLockWire.LockModeResourcefulRat, DoorLockWire.LockModeRatReward })
            {
                EtgMultiplayerPlugin clientA = Fresh();
                clientA.mySlot = 1;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys = 1;
                InteractableLock clientLock = new InteractableLock { id = 55, lockMode = (InteractableLock.InteractableLockMode)ratMode, locked = false };
                clientA.targets[55] = clientLock;
                clientA.Request(55, DoorLockWire.WantUnlocked, 209u, DoorLockWire.ClassInteractableLock, ratMode);

                byte[] peerBroadcast = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateUnlocked,
                    55, 100u, 12f, 14f, DoorLockWire.NoUnlocker, ratMode, 1);
                clientA.Receive(peerBroadcast);
                Check(!clientLock.locked && clientA.doorStateById[55] == DoorLockWire.StateUnlocked
                    && clientA.pendingDoorRequests.Count == 0 && clientA.doorLockRatRefunds == 0,
                    "rat_reject_delayed_after_unlock_broadcast_first mode=" + ratMode);

                byte[] delayedReject = DoorLockWire.BuildState(DoorLockWire.ClassInteractableLock, DoorLockWire.StateLocked,
                    55, 209u, 12f, 14f, DoorLockWire.NoUnlocker, ratMode, 1, DoorLockWire.StateFlagRefund);
                clientA.Receive(delayedReject);
                bool refunded = ratMode == DoorLockWire.LockModeRatReward
                    ? GameManager.Instance.PrimaryPlayer.carriedConsumables.ResourcefulRatKeys == 2
                    : GameManager.Instance.PrimaryPlayer.passiveItems.Count == 1;
                Check(!clientLock.locked && clientA.doorLockRelocks == 0 && refunded && clientA.doorLockRatRefunds == 1,
                    "rat_reject_delayed_locked_after_unlock_no_relock_still_refunds mode=" + ratMode);

                clientA.Receive(delayedReject);
                Check(!clientLock.locked && clientA.doorLockRelocks == 0 && clientA.doorLockRatRefunds == 1,
                    "rat_reject_delayed_locked_duplicate_ignored mode=" + ratMode);
            }
        }
#if DOOR_KEY_RESERVATION
        private static void DoorKeyReservations()
        {
            EtgMultiplayerPlugin client = Fresh();
            client.targets[101] = new DoorModel();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            PlayerConsumables purse = player.carriedConsumables;
            purse.KeyBullets = 1;
            client.SendDoorLockRequest(0, 0, DoorLockWire.WantKey, 101, new Vector2(12, 14), purse);
            byte[] request = client.lastRequest;
            client.SendDoorLockRequest(1, 0, DoorLockWire.WantKey, 102, new Vector2(12, 14), purse);
#if DOOR_KEY_NATIVE_CHEST
            Chest chest = new Chest();
            chest.Interact(player);
            bool chestLocked = chest.IsLocked;
#else
            bool chestLocked = true;
#endif
            Check(purse.KeyBullets == 0 && client.pendingDoorRequests.Count == 1 && client.sends == 1 && chestLocked,
                "one key reserved before a second door or chest can spend it");
            Time.unscaledTime += 5f;
            client.TickDoorLockRequests();
            Check(purse.KeyBullets == 1 && client.targets[101].locked && client.pendingDoorRequests.Count == 0,
                "timeout returns the key without opening locally");
#if DOOR_KEY_NATIVE_CHEST
            chest.Interact(player);
            Check(!chest.IsLocked && chest.opened == 1 && purse.KeyBullets == 0, "native chest can spend the refunded key once");
#endif
            EtgMultiplayerPlugin host = Fresh(); host.IsClient = false; host.hosting = true;
            host.targets[101] = new DoorModel();
            Peer peer = new Peer { assignedSlot = 1, environmentLedger = new EnvironmentTransactionLedger() };
            host.HandleDoorLockRequest(request, peer);
            host.HandleDoorLockRequest(request, peer);
            Check(host.pendingDoorApplies.Count == 1 && host.lastDirectState == null,
                "queued duplicate cannot send an early locked refusal");
            host.ApplyDoorLockRequest(host.pendingDoorApplies[0]);
            Check(!host.targets[101].locked && host.lastPublishedState != null, "queued door request opens on authoritative apply");

            client = Fresh(); purse = GameManager.Instance.PrimaryPlayer.carriedConsumables;
            client.Request(101, DoorLockWire.WantKey);
            client.Request(102, DoorLockWire.WantKey);
            GameManager.Instance.PrimaryPlayer = new PlayerController();
            client.Clear();
            Check(purse.KeyBullets == 5 && GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets == 5
                && client.pendingDoorRequests.Count == 0, "floor clear refunds the original consumables owner");

            client = Fresh(); client.sceneReady = false;
            client.Request(101, DoorLockWire.WantUnlocked);
            client.Receive(101, 1, DoorLockWire.StateUnlocked, 1);
            Time.unscaledTime += 8f; client.TickDoorLockRequests();
            Check(client.pendingDoorRequests.Count == 1 && client.sends == 0, "accepted state suppresses request timeout fallback");
        }
#endif
        public static int Main()
        {
            try
            {
#if DOOR_KEY_RESERVATION
                DoorKeyReservations();
#endif
                MainTests(); Console.WriteLine("PASS checks=" + checks); return 0;
            }
            catch (Exception error) { Console.WriteLine("FAIL: " + error.Message); return 1; }
        }
    }
}
