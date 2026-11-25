using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Faults are at native boundaries, not replacement recovery algorithms.
public static class EquipmentNative
{
    public static string Fault;
    public static int Mounts, Clears, Fallbacks, Commands;
    public static Action Hook;
    public static Action<string> OnStep;
    public static readonly List<GameObject> Clones = new List<GameObject>();
    public static readonly List<DebrisObject> Drops = new List<DebrisObject>();
    public static int DropAttempts, DropStates, Detaches, Warps;
    public static bool FloorCell;
    // Unity is not running in this fixture: the native floor-ready gate is fixture-controlled so a
    // caller can model "the floor is still loading" instead of assuming readiness. Defaults to ready,
    // which keeps every earlier recovery compile set on its original behaviour.
    public static bool FloorReady = true;
    public static void Step(string step)
    {
        Commands++;
        if (OnStep != null) OnStep(step);
        if (Hook != null) { Action hook = Hook; Hook = null; hook(); }
        if (Fault == step) throw new InvalidOperationException("native-fault:" + step);
    }
    public static void Reset()
    {
        Fault = null; Mounts = Clears = Fallbacks = Commands = 0; Hook = null; OnStep = null;
        Clones.Clear(); Drops.Clear(); DropAttempts = DropStates = Detaches = Warps = 0; FloorCell = false;
        FloorReady = true;
    }
}
namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool a = ReferenceEquals(left, null) || left.destroyed;
            bool b = ReferenceEquals(right, null) || right.destroyed;
            return a || b ? a == b : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object obj) { return ReferenceEquals(this, obj); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(object value)
        { Object obj = value as Object; if (obj != null) obj.destroyed = true; }
        public static GameObject Instantiate(GameObject obj, Vector2 position, Quaternion rotation)
        {
            EquipmentNative.Step("instantiate");
            PickupObject copy = obj.pickup is PassiveItem ? (PickupObject)new PassiveItem() : new PlayerItem();
            copy.Id = obj.pickup.Id;
            EquipmentNative.Clones.Add(copy.gameObject);
            return copy.gameObject;
        }
    }
    public class GameObject : Object
    {
        public PickupObject pickup;
        public bool activeSelf = true;
        public void SetActive(bool active)
        {
            activeSelf = active;
#if RECOVERY_POST_INVENTORY
            EquipmentNative.Step("drop-active");
#endif
        }
        public T GetComponent<T>() where T : class { return pickup as T; }
        public T AddComponent<T>() where T : new() { return new T(); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public class Transform { public Vector2 position; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator
{
    public enum CellType { FLOOR }
    public class Cell { public CellType type; }
    public class DungeonData
    {
        public bool CheckInBoundsAndValid(int x, int y) { return EquipmentNative.FloorCell; }
        public Cell this[int x, int y] { get { return new Cell { type = CellType.FLOOR }; } }
    }
}
public sealed class Dungeon { public Dungeonator.DungeonData data = new Dungeonator.DungeonData(); }
public sealed partial class GameManager
{
    public Dungeon Dungeon = new Dungeon();
    public static bool HasInstance { get { return Instance != null; } }
    public void SetNextLevelIndex(int index) { EquipmentNative.Step("next-level"); }
}
public sealed partial class Consumables { public int KeyBullets; }
public enum PlayableCharacters { Pilot }
public enum ChallengeModeType { None }
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
public static class MidGameSaveData { public static bool IsInitializingPlayerData; }
public static class EncounterTrackable { public static bool SuppressNextNotification; }
public sealed class Bloodthirst { }
public sealed class StatModifier
{
    public enum ModifyMethod { Additive }
    public PlayerStats.StatType statToBoost; public ModifyMethod modifyType;
    public float amount; public bool ignoredForSaveData;
    public bool isMeatBunBuff;
}
public sealed class PlayerStats
{
    public enum StatType { Health }
    public void RecalculateStats(PlayerController player, bool a, bool b) { EquipmentNative.Step("stats"); }
}
public sealed class HealthHaver
{
    public float Armor; public bool IsDead;
    public bool damageProtected;
    public bool PreventAllDamage
    {
        get { return damageProtected; }
        set
        {
            damageProtected = value;
#if RECOVERY_HOST_CONTINUATION
            EquipmentNative.Step("damage-protection");
#endif
        }
    }
    public float GetCurrentHealth() { return 3; }
    public float GetMaxHealth() { return 3; }
    public void ForceSetCurrentHealth(float health) { EquipmentNative.Step("health"); }
}
public class PickupObject : UnityEngine.Object
{
    public int Id;
    public bool PreventSaveSerialization;
    public GameObject gameObject;
    public PickupObject() { gameObject = new GameObject { pickup = this }; }
    public virtual void Pickup(PlayerController player)
    {
        EquipmentNative.Step("pickup-before");
        EquipmentNative.Mounts++;
        if (this is PassiveItem) player.passiveItems.Add((PassiveItem)this);
        else player.activeItems.Add((PlayerItem)this);
        EquipmentNative.Step("pickup-after");
    }
    public void MidGameDeserialize(List<object> extra)
    { EquipmentNative.Step(this is Gun ? "gun-deserialize" : "item-deserialize"); }
}
public sealed class Gun : PickupObject
{
    public List<int> DuctTapeMergedGunIDs; public bool HasEverBeenAcquiredByPlayer;
    public void CeaseAttack(bool value) { EquipmentNative.Step("cease"); }
}
public sealed class PassiveItem : PickupObject { }
public sealed class PlayerItem : PickupObject { public bool ForceAsExtant; }
public static class DuctTapeItem
{ public static void DuctTapeGuns(Gun source, Gun target) { EquipmentNative.Step("duct-tape"); } }
public sealed class Inventory
{
    public List<Gun> AllGuns = new List<Gun>();
    public void DestroyAllGuns() { EquipmentNative.Clears++; AllGuns.Clear(); EquipmentNative.Step("clear-guns"); }
    public Gun GetTargetGunWithChange(int change) { return AllGuns.Count == 0 ? null : AllGuns[0]; }
    public void ChangeGun(int change, bool a, bool b) { EquipmentNative.Step("select-gun"); }
    public Gun AddGunToInventory(Gun source, bool makeActive)
    {
        EquipmentNative.Step("gun-before");
        if (EquipmentNative.Fault == "gun-rejected") return null;
        Gun gun = new Gun { Id = source.Id };
        AllGuns.Add(gun); EquipmentNative.Mounts++;
        if (source.Id == 99) EquipmentNative.Fallbacks++;
        EquipmentNative.Step("gun-after");
        return gun;
    }
}
public sealed partial class PlayerController : UnityEngine.Object
{
    public readonly List<PickupObject> additionalItems = new List<PickupObject>();
    private StatModifier m_turboSpeedModifier, m_turboRollSpeedModifier, m_turboEnemyBulletModifier;
    public bool inputOverridden;
    public void SetInputOverride(string reason)
    {
        inputOverridden = true;
#if RECOVERY_HOST_CONTINUATION
        EquipmentNative.Step("protect-input");
#endif
    }
    public void ClearInputOverride(string reason)
    {
        inputOverridden = false;
#if RECOVERY_HOST_CONTINUATION
        EquipmentNative.Step("release-protection");
#endif
    }
    public Inventory inventory = new Inventory();
    public HealthHaver healthHaver = new HealthHaver();
    public PlayerStats stats = new PlayerStats();
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public Vector2 CenterPosition;
    public PlayableCharacters characterIdentity;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun,
        HasFiredNonStartingGun, IsTemporaryEeveeForUnlock, UsingAlternateStartingGuns;
    public int MasteryTokensCollectedThisRun, Blanks, DeathsThisRun;
    public Gun CurrentGun; public PlayerItem CurrentItem;
    public List<int> startingGunIds = new List<int> { 99 }, startingAlternateGunIds = new List<int>();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public T GetComponent<T>() where T : class { return null; }
    public void RemoveAllPassiveItems() { passiveItems.Clear(); EquipmentNative.Step("clear-passives"); }
    public void RemoveAllActiveItems() { activeItems.Clear(); EquipmentNative.Step("clear-actives"); }
    public void ChangeToGunSlot(int index) { }
    public void ChangeToActiveItem(int index) { }
    public void SwapToAlternateCostume() { IsUsingAlternateCostume = !IsUsingAlternateCostume; }
    public void WarpToPoint(Vector2 point, bool a, bool b)
    {
        EquipmentNative.Warps++;
        EquipmentNative.Step("warp");
        CenterPosition = point;
    }
}
public sealed class DebrisObject : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public T GetComponentInChildren<T>() where T : class { return gameObject.pickup as T; }
}
public static class LootEngine
{
    public static DebrisObject SpawnItem(GameObject obj, Vector2 position, Vector2 velocity, float force,
        bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost)
    {
#if RECOVERY_POST_INVENTORY
        EquipmentNative.DropAttempts++;
        EquipmentNative.Step("drop-spawn");
        if (EquipmentNative.Fault == "drop-null") return null;
        PickupObject pickup = obj.pickup is Gun ? (PickupObject)new Gun() :
            obj.pickup is PassiveItem ? (PickupObject)new PassiveItem() : new PlayerItem();
        pickup.Id = obj.pickup.Id;
        DebrisObject debris = new DebrisObject { gameObject = pickup.gameObject };
        EquipmentNative.Drops.Add(debris);
        return debris;
#else
        throw new NotSupportedException();
#endif
    }
}
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int id)
    {
        if (EquipmentNative.Fault == "asset-missing") return null;
        if (id == 2) return new PassiveItem { Id = id };
        if (id == 3) return new PlayerItem { Id = id };
        return new Gun { Id = id };
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static byte EquipmentKind(PickupObject obj) { return (byte)(obj is Gun ? 1 : obj is PassiveItem ? 2 : 3); }
        private static PickupState CapturePickupStateCore(PickupObject obj)
        { return new PickupState { kind = EquipmentKind(obj), pickupId = obj.Id }; }
        private static byte[] EncodePickupState(PickupState state)
        { byte[] bytes = new byte[5]; bytes[0] = state.kind; Array.Copy(BitConverter.GetBytes(state.pickupId), 0, bytes, 1, 4); return bytes; }
        private static PickupState DecodePickupState(byte[] bytes, int offset, int length)
        { return new PickupState { kind = bytes[offset], pickupId = BitConverter.ToInt32(bytes, offset + 1) }; }
        private static void ApplyPickupState(PickupObject obj, PickupState state, bool owned)
        {
#if RECOVERY_POST_INVENTORY
            bool drop = EquipmentNative.Drops.Exists(value => ReferenceEquals(value.gameObject, obj.gameObject));
            if (drop)
            {
                EquipmentNative.DropStates++; EquipmentNative.Step("drop-state"); return;
            }
#endif
            EquipmentNative.Step(!owned ? "ground-state" : obj is Gun ? "gun-state" : "item-state");
        }
        private ClientRecoveryJournal pendingClientJournal;
        private bool clientRecoveryCompletionActive;
        private bool clientRecoveryApplied, CheckpointLocalBlocked, hostContinuationPending,
            hostContinuationPrepared, hostSelectingCharacter;
        private int clientRecoveryRestores, hostContinuationRestores, handshakes, receiptRestores, protection;
        private float recoveryHandshakeTimer, hostCheckpointNoticeUntil;
        private readonly Guid connectionProcessId = Guid.NewGuid();
        private readonly Dictionary<byte, CoopLife> coopLives = new Dictionary<byte, CoopLife>();
        private sealed class CoopLife { public Guid identity; }
        private sealed class CheckpointPlayer
        {
            public NpcShopPersonal shop;
            public RecoveryInventory inventory; public PlayerVitals vitals = new PlayerVitals();
            public Guid identity; public byte slot;
        }
        private sealed class FloorFixture { public int nextIndex; }
        private sealed class HostCheckpoint
        {
            public readonly Dictionary<byte, CheckpointPlayer> players = new Dictionary<byte, CheckpointPlayer>();
            public Guid id = Guid.NewGuid(), host; public uint epoch; public bool ended;
            public object native = new object(); public readonly FloorFixture floor = new FloorFixture(); public uint layout;
        }
        private HostCheckpoint continuingHostCheckpoint, clientHostCheckpoint;
        private bool clientHostResumePrepared;
        private int clientHostResumeRestores;
        private object checkpointGenerationContext;
        private const string RecoveryInput = "etgm-reconnect";
        private PlayerController recoveryProtectedPlayer, coopProtectedPlayer;
        private bool recoverySavedPreventDamage, DebugModeEnabled, DebugGodModeSelected;
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private static void ValidateHostCheckpointAssets(HostCheckpoint checkpoint)
        {
            foreach (CheckpointPlayer player in checkpoint.players.Values) ValidateRecoveryAssets(player.inventory);
        }
        // The full checkpoint codec and native context are explicit fixture boundaries.
        private static byte[] EncodeHostCheckpoint(HostCheckpoint checkpoint)
        {
            using (MemoryStream memory = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(memory))
            {
                writer.Write(checkpoint.id.ToByteArray()); writer.Write(checkpoint.host.ToByteArray());
                writer.Write(checkpoint.epoch); writer.Write(checkpoint.ended); writer.Write(checkpoint.layout);
                writer.Write(checkpoint.floor.nextIndex);
                List<byte> slots = new List<byte>(checkpoint.players.Keys); slots.Sort();
                foreach (byte slot in slots)
                {
                    CheckpointPlayer player = checkpoint.players[slot];
                    writer.Write(slot); writer.Write(player.slot); writer.Write(player.identity.ToByteArray());
                    writer.Write(EncodeRecoveryInventory(player.inventory));
                }
                return memory.ToArray();
            }
        }
        private static void TickNpcHostJournal(float dt) { }
        private void ProtectForRecovery()
        {
            protection++;
            recoveryProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            recoveryProtectedPlayer.inputOverridden = true;
            recoveryProtectedPlayer.healthHaver.damageProtected = true;
        }
        private void ReleaseRecoveryProtection()
        {
            protection--;
            recoveryProtectedPlayer.ClearInputOverride(RecoveryInput);
            recoveryProtectedPlayer.healthHaver.PreventAllDamage = recoverySavedPreventDamage;
            recoveryProtectedPlayer = null;
        }
        private static bool NativePlayerInputReady(PlayerController player) { return true; }
        private static bool NativeFloorReady(object floor) { return EquipmentNative.FloorReady; }
        private static void SelectRecoveredCharacter() { }
        private static bool SelectCheckpointCharacter(byte character) { return true; }
        private void SetHostCheckpointError(string message) { recoveryError = message; }
        private static uint CheckpointLayoutHash() { return 0; }
        private static void ApplyCheckpointNativeContext(object context)
        {
#if RECOVERY_HOST_CONTINUATION
            EquipmentNative.Step("checkpoint-context");
#endif
        }
        private static void InvokeNativeFloorDestination(object floor) { EquipmentNative.Step("floor-load"); }
        private static void ValidateNpcCheckpointRestore(CheckpointPlayer player) { }
        private void RestoreNpcCheckpoint(CheckpointPlayer player) { receiptRestores++; }
        private static void RestoreCheckpointNativeStats(CheckpointPlayer player)
        {
#if RECOVERY_HOST_CONTINUATION
            EquipmentNative.Step("checkpoint-stats");
#endif
        }
        private static void ApplyResumeFloorEntryEffects(PlayerController player)
        {
#if RECOVERY_HOST_CONTINUATION
            EquipmentNative.Step("floor-entry");
#endif
        }
        private static void PrepareCoopFloorLoad(int floor)
        {
#if RECOVERY_HOST_CONTINUATION
            EquipmentNative.Step("coop-floor");
#endif
        }
        private static void ApplyLocalDowning(PlayerController player, bool value) { }
        private static byte[] BuildRecoveryHandshake(byte kind, byte slot, uint epoch, int floor, Guid process) { return new byte[1]; }
        private void SendClientRecoveryHandshake()
        { SendTo(BuildRecoveryHandshake(1, mySlot, sessionEpoch, myFloor, connectionProcessId), manualPeer); }
        private void SendTo(byte[] bytes, int peer) { handshakes++; }

        private static EtgMultiplayerPlugin EquipmentScene(byte kind, string route)
        {
            EquipmentNative.Reset();
            EtgMultiplayerPlugin p = JournalScene();
            ClientRecoveryJournal journal = p.CaptureClientJournal();
            RecoveryEquipment item = new RecoveryEquipment { state = new PickupState { kind = kind, pickupId = kind } };
            if (kind == 1) { item.mergedGuns.Add(4); journal.inventory.guns.Add(item); }
            else if (kind == 2) journal.inventory.passives.Add(item);
            else journal.inventory.actives.Add(item);
            journal.grants.Add(77);
            p.completedPickupGrants.Clear();
            p.pendingClientJournal = journal;
            p.clientRecoveryRequired = p.ClientRecoveryBlocked = true;
            p.coopLives[p.mySlot] = new CoopLife { identity = p.participantId };
            if (route == "preload") p.myFloor++;
            if (route == "host")
            {
                p.hosting = true; p.hostContinuationPending = true; p.mySlot = 0;
                p.continuingHostCheckpoint = new HostCheckpoint { host = p.participantId, epoch = p.sessionEpoch };
                p.continuingHostCheckpoint.players[0] = new CheckpointPlayer {
                    inventory = journal.inventory, identity = p.participantId, slot = 0 };
            }
            GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Add(new Gun { Id = 99 });
            EquipmentNative.Reset();
            return p;
        }
        private void ExerciseEquipment(string route)
        {
            if (route == "preload") PrepareRecoveryForFloorLoad();
            else if (route == "host") TickHostContinuation();
            else TickClientRecovery(0.1f);
        }
        public static int EquipmentCases()
        {
            string[] routes = { "client", "preload", "host" };
            for (byte kind = 1; kind <= 3; kind++)
            {
                string[] faults = kind == 1
                    ? new[] { "gun-before", "gun-after", "gun-rejected", "duct-tape", "gun-state", "gun-deserialize",
                        "clear-guns", "clear-passives", "clear-actives", "stats", "health" }
                    : new[] { "pickup-before", "pickup-after", "item-state", "item-deserialize",
                        "instantiate", "ground-state", "clear-guns", "clear-passives", "clear-actives", "stats", "health" };
                foreach (string route in routes)
                    foreach (string fault in faults)
                    {
                        EtgMultiplayerPlugin p = EquipmentScene(kind, route);
                        EquipmentNative.Fault = fault;
                        p.ExerciseEquipment(route);
                        string label = "equipment-" + kind + "-" + route + "-" + fault;
                        Check(!p.clientRecoveryApplied && !p.clientRecoveryInventoryPrepared && !p.hostContinuationPrepared
                            && !p.completedPickupGrants.Contains(77) && p.handshakes == 0 && p.receiptRestores == 0
                            && p.recoveryError != null, label + "-cannot-commit");
                        int commands = EquipmentNative.Commands;
                        EquipmentNative.Fault = null;
                        p.ExerciseEquipment(route);
                        Check(EquipmentNative.Commands == commands && !p.clientRecoveryApplied
                            && !p.clientRecoveryInventoryPrepared && !p.hostContinuationPrepared
                            && p.handshakes == 0, label + "-does-not-replay-uncertain-native");
                        Check(!p.applyingRecovery && !p.applyingPickupState && !p.applyingPickupGrant
                            && !p.spawningSharedPickup && !MidGameSaveData.IsInitializingPlayerData
                            && !EncounterTrackable.SuppressNextNotification, label + "-guards-restored");
                        bool cleaned = true;
                        foreach (GameObject clone in EquipmentNative.Clones)
                            if (!RecoveryItemMounted(clone.pickup, GameManager.Instance.PrimaryPlayer) && !clone.destroyed) cleaned = false;
                        Check(cleaned, label + "-unmounted-clones-cleaned");
                    }
                foreach (string route in routes)
                {
                    EtgMultiplayerPlugin p = EquipmentScene(kind, route);
                    p.ExerciseEquipment(route);
                    Check((route == "client" ? p.clientRecoveryApplied && p.completedPickupGrants.Contains(77) && p.handshakes == 1
                        : route == "preload" ? p.clientRecoveryInventoryPrepared : p.hostContinuationPrepared && p.receiptRestores == 1)
                        && EquipmentNative.Mounts == 1 && EquipmentNative.Fallbacks == 0, "equipment-" + kind + "-" + route + "-success");
                }
            }
            foreach (string route in routes)
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, route);
                PlayerController uncertain = GameManager.Instance.PrimaryPlayer;
                EquipmentNative.Fault = "pickup-after";
                p.ExerciseEquipment(route);
                EquipmentNative.Fault = null;
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                p.ExerciseEquipment(route);
                Check(route == "client" ? p.clientRecoveryApplied : route == "preload"
                    ? p.clientRecoveryInventoryPrepared : p.hostContinuationPrepared, "equipment-" + route + "-fresh-player-can-restore");
                GameManager.Instance.PrimaryPlayer = uncertain;
                int commands = EquipmentNative.Commands;
                bool rejected = false;
                try { p.ApplyRecoveryInventory(uncertain, p.pendingClientJournal.inventory); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected && commands == EquipmentNative.Commands, "equipment-" + route + "-old-player-stays-quarantined");
            }
            string[] boundaries = { "floor", "wire", "run", "epoch", "slot", "participant", "role",
                "player", "instance", "passive-identity" };
            foreach (string boundary in boundaries)
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "client");
                EquipmentNative.OnStep = step => {
                    if (step != "health") return;
                    EquipmentNative.OnStep = null;
                    switch (boundary)
                    {
                        case "floor": p.myFloor++; break;
                        case "wire": p.wireSessionId = Guid.NewGuid(); break;
                        case "run": p.runId = Guid.NewGuid(); break;
                        case "epoch": p.sessionEpoch++; break;
                        case "slot": p.mySlot++; break;
                        case "participant": p.participantId = Guid.NewGuid(); break;
                        case "role": p.hosting = true; break;
                        case "player": GameManager.Instance.PrimaryPlayer = new PlayerController(); break;
                        case "instance": Instance = new EtgMultiplayerPlugin(); break;
                        case "passive-identity":
                            GameManager.Instance.PrimaryPlayer.passiveItems[0] = new PassiveItem { Id = 2 }; break;
                    }
                };
                p.ExerciseEquipment("client");
                Check(!p.clientRecoveryApplied && p.handshakes == 0 && !p.completedPickupGrants.Contains(77)
                    && p.recoveryError != null, "equipment-native-finalization-" + boundary + "-cannot-commit");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "client");
                bool rejected = false;
                EquipmentNative.Hook = () => {
                    try { p.ApplyRecoveryInventory(GameManager.Instance.PrimaryPlayer, p.pendingClientJournal.inventory); }
                    catch (InvalidDataException) { rejected = true; }
                };
                p.ExerciseEquipment("client");
                Check(rejected && p.clientRecoveryApplied && EquipmentNative.Mounts == 1 && EquipmentNative.Clears == 1,
                    "equipment-native-reentry-rejected-before-mutation");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "client");
                List<PlayerController> failed = new List<PlayerController>();
                EquipmentNative.Fault = "pickup-after";
                for (int i = 0; i < 8; i++)
                {
                    PlayerController player = new PlayerController();
                    failed.Add(player); GameManager.Instance.PrimaryPlayer = player;
                    try { p.ApplyRecoveryInventory(player, p.pendingClientJournal.inventory); }
                    catch (InvalidDataException) { }
                }
                int commands = EquipmentNative.Commands;
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                try { p.ApplyRecoveryInventory(GameManager.Instance.PrimaryPlayer, p.pendingClientJournal.inventory); }
                catch (InvalidDataException) { }
                Check(commands == EquipmentNative.Commands, "equipment-quarantine-bounded-at-eight-before-native");
                foreach (PlayerController player in failed) UnityEngine.Object.Destroy(player);
                EquipmentNative.Fault = null;
                p.ExerciseEquipment("client");
                Check(p.clientRecoveryApplied, "equipment-destroyed-players-release-quarantine-capacity");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "client");
                EquipmentNative.Fault = "asset-missing";
                p.ExerciseEquipment("client");
                int commands = EquipmentNative.Commands;
                EquipmentNative.Fault = null;
                p.ExerciseEquipment("client");
                Check(commands == 0 && p.clientRecoveryApplied, "equipment-pure-preflight-failure-retries-with-original-player");
            }
            PreparedInventoryCases();
            Console.WriteLine("CHECKS " + checks + " FAILURES " + failures);
            return failures == 0 ? 0 : 1;
        }

        private static void PreparedInventoryCases()
        {
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "preload");
                bool first = p.PrepareRecoveryForFloorLoad();
                int commands = EquipmentNative.Commands;
                bool repeat = p.PrepareRecoveryForFloorLoad();
                Check(first && repeat && commands == EquipmentNative.Commands,
                    "equipment-prepared-repeat-does-not-mount-again");
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.carriedConsumables.Currency = 98;
                player.passiveItems.Add(new PassiveItem { Id = 2 });
                p.lastFollowedFloor = p.myFloor;
                p.TickClientRecovery(0.1f);
                Check(p.clientRecoveryApplied && p.handshakes == 1 && EquipmentNative.Mounts == 1
                    && player.passiveItems.Count == 2 && player.carriedConsumables.Currency == 98,
                    "equipment-prepared-preserves-native-floor-callback-results");
            }
            string[] boundaries = { "player", "destroyed-player", "inventory", "consumables", "wire",
                "run", "epoch", "host", "slot", "participant", "floor", "stopped", "role", "instance",
                "journal", "journal-currency", "journal-income", "journal-grants",
                "journal-position", "journal-null", "game-manager", "journal-slot", "player-shared-containers" };
            foreach (string boundary in boundaries)
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "preload");
                p.PrepareRecoveryForFloorLoad();
                int commands = EquipmentNative.Commands;
                ClientRecoveryJournal originalJournal = p.pendingClientJournal;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                switch (boundary)
                {
                    case "player": GameManager.Instance.PrimaryPlayer = new PlayerController(); break;
                    case "player-shared-containers":
                        GameManager.Instance.PrimaryPlayer = new PlayerController {
                            inventory = player.inventory, carriedConsumables = player.carriedConsumables };
                        break;
                    case "destroyed-player": UnityEngine.Object.Destroy(player); break;
                    case "inventory": player.inventory = new Inventory(); break;
                    case "consumables": player.carriedConsumables = new Consumables(); break;
                    case "wire": p.wireSessionId = Guid.NewGuid(); break;
                    case "run": p.runId = Guid.NewGuid(); break;
                    case "epoch": p.sessionEpoch++; break;
                    case "host": p.fixtureHost = Guid.NewGuid(); break;
                    case "slot": p.mySlot++; break;
                    case "participant": p.participantId = Guid.NewGuid(); break;
                    case "floor": p.myFloor++; break;
                    case "stopped": p.sessionStarted = false; break;
                    case "role": p.hosting = true; break;
                    case "instance": Instance = new EtgMultiplayerPlugin(); break;
                    case "journal": p.pendingClientJournal = DecodeClientJournal(EncodeClientJournal(p.pendingClientJournal)); break;
                    case "journal-currency": p.pendingClientJournal.inventory.currency--; break;
                    case "journal-income": p.pendingClientJournal.incomeCumulative--; break;
                    case "journal-grants": p.pendingClientJournal.grants.Add(88); break;
                    case "journal-position": p.pendingClientJournal.position.x += 1; break;
                    case "journal-null": p.pendingClientJournal = null; break;
                    case "game-manager": GameManager.Instance = new GameManager(); break;
                    case "journal-slot": p.pendingClientJournal.slot++; break;
                }
                Check(!p.PrepareRecoveryForFloorLoad() && commands == EquipmentNative.Commands,
                    "equipment-prepared-" + boundary + "-preload-refuses");
                bool rejected = false;
                try { p.RestoreClientJournal(p.pendingClientJournal ?? originalJournal); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected && !p.completedPickupGrants.Contains(77) && commands == EquipmentNative.Commands,
                    "equipment-prepared-" + boundary + "-restore-refuses");
            }
            foreach (string boundary in new[] { "journal", "journal-currency" })
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "preload");
                EquipmentNative.OnStep = step => {
                    if (step != "health") return;
                    EquipmentNative.OnStep = null;
                    if (boundary == "journal")
                        p.pendingClientJournal = DecodeClientJournal(EncodeClientJournal(p.pendingClientJournal));
                    else p.pendingClientJournal.inventory.currency--;
                };
                bool first = p.PrepareRecoveryForFloorLoad();
                int commands = EquipmentNative.Commands;
                bool second = p.PrepareRecoveryForFloorLoad();
                Check(!first && !second && !p.clientRecoveryInventoryPrepared
                    && commands == EquipmentNative.Commands,
                    "equipment-prepared-during-native-" + boundary + "-cannot-replay-or-commit");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "preload");
                int currency = p.pendingClientJournal.inventory.currency;
                EquipmentNative.OnStep = step => {
                    if (step != "health") return;
                    EquipmentNative.OnStep = null;
                    p.pendingClientJournal.inventory.currency--;
                };
                bool first = p.PrepareRecoveryForFloorLoad();
                p.pendingClientJournal.inventory.currency = currency;
                int commands = EquipmentNative.Commands;
                bool second = p.PrepareRecoveryForFloorLoad();
                Check(!first && !second && commands == EquipmentNative.Commands,
                    "equipment-prepared-incomplete-attempt-stays-invalid-after-content-restored");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "preload");
                p.PrepareRecoveryForFloorLoad();
                var clear = typeof(EtgMultiplayerPlugin).GetMethod("ClearClientInventoryPreparation",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (clear != null) clear.Invoke(p, null);
                else p.clientRecoveryInventoryPrepared = false;
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                Check(p.PrepareRecoveryForFloorLoad() && EquipmentNative.Mounts == 2,
                    "equipment-prepared-explicit-reset-allows-new-player");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "preload");
                p.PrepareRecoveryForFloorLoad();
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                p.lastFollowedFloor = p.myFloor;
                p.TickClientRecovery(0.1f);
                Check(!p.clientRecoveryApplied && p.handshakes == 0 && !p.completedPickupGrants.Contains(77),
                    "equipment-prepared-replacement-player-cannot-handshake");
            }
            {
                EtgMultiplayerPlugin p = EquipmentScene(2, "preload");
                p.clientRecoveryInventoryPrepared = true;
                Check(!p.PrepareRecoveryForFloorLoad() && EquipmentNative.Commands == 0,
                    "equipment-prepared-bare-boolean-is-not-proof");
            }
        }
    }
    public static class RecoveryInventoryFailureTests
    { public static int Main() { return EtgMultiplayerPlugin.EquipmentCases(); } }
}
