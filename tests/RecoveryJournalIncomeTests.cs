using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

// Native containers are stand-ins. The extracted inventory, journal, income
// installer and reconciliation methods are unmodified product members.
#if !RECOVERY_EQUIPMENT
namespace UnityEngine
{
    public class Object { public static void Destroy(object value) { } }
    public class GameObject
    {
        public bool activeSelf = true;
        public void SetActive(bool active) { activeSelf = active; }
        public T AddComponent<T>() where T : new() { return new T(); }
        public T GetComponent<T>() where T : class { return null; }
    }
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
}
namespace Dungeonator
{
    public enum CellType { FLOOR }
    public class Cell { public CellType type; }
    public class DungeonData
    {
        public bool CheckInBoundsAndValid(int x, int y) { return false; }
        public Cell this[int x, int y] { get { throw new NotSupportedException(); } }
    }
}
public sealed class Dungeon { public Dungeonator.DungeonData data = new Dungeonator.DungeonData(); }
public sealed partial class GameManager
{
    public Dungeon Dungeon = new Dungeon();
    public static bool HasInstance { get { return Instance != null; } }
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
    public PlayerStats.StatType statToBoost;
    public ModifyMethod modifyType;
    public float amount;
    public bool ignoredForSaveData;
}
public sealed class PlayerStats
{
    public enum StatType { Health }
    public void RecalculateStats(PlayerController player, bool a, bool b) { }
}
public sealed class HealthHaver
{
    public float Armor;
    public bool IsDead;
    public float GetCurrentHealth() { return 3; }
    public float GetMaxHealth() { return 3; }
    public void ForceSetCurrentHealth(float health) { }
}
public class PickupObject
{
    public bool PreventSaveSerialization;
    public GameObject gameObject = new GameObject();
}
public sealed class Gun : PickupObject
{
    public List<int> DuctTapeMergedGunIDs;
    public bool HasEverBeenAcquiredByPlayer;
    public void CeaseAttack(bool value) { }
}
public sealed class PassiveItem : PickupObject { }
public sealed class PlayerItem : PickupObject { }
public sealed class Inventory
{
    public List<Gun> AllGuns = new List<Gun>();
    public void DestroyAllGuns() { AllGuns.Clear(); }
    public Gun GetTargetGunWithChange(int change) { return null; }
    public void ChangeGun(int change, bool a, bool b) { }
}
public sealed partial class PlayerController
{
    public readonly List<PickupObject> additionalItems = new List<PickupObject>();
    private StatModifier m_turboSpeedModifier, m_turboRollSpeedModifier, m_turboEnemyBulletModifier;
    public Inventory inventory = new Inventory();
    public HealthHaver healthHaver = new HealthHaver();
    public PlayerStats stats = new PlayerStats();
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public Vector2 CenterPosition;
    public PlayableCharacters characterIdentity;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun,
        HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public int MasteryTokensCollectedThisRun, Blanks, DeathsThisRun;
    public Gun CurrentGun;
    public PlayerItem CurrentItem;
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public T GetComponent<T>() where T : class { return null; }
    public void RemoveAllPassiveItems() { passiveItems.Clear(); }
    public void RemoveAllActiveItems() { activeItems.Clear(); }
    public void ChangeToGunSlot(int index) { }
    public void ChangeToActiveItem(int index) { }
    public void SwapToAlternateCostume() { IsUsingAlternateCostume = !IsUsingAlternateCostume; }
    public void WarpToPoint(Vector2 position, bool a, bool b) { throw new NotSupportedException("No native movement in fixture"); }
}
public sealed class DebrisObject
{
    public GameObject gameObject = new GameObject();
    public T GetComponentInChildren<T>() where T : class { throw new NotSupportedException(); }
}
public static class LootEngine
{
    public static DebrisObject SpawnItem(GameObject obj, Vector2 position, Vector2 velocity, float force,
        bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost) { throw new NotSupportedException(); }
}
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int id) { throw new NotSupportedException("Equipment not exercised by this fixture"); }
}
#endif
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcGunslingTask { }
        private static List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController player)
        { return new List<NpcGunslingTask>(); }
        private static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> tasks)
        {
            if (tasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the income fixture.");
            writer.Write(0x47534b31); writer.Write(0);
        }
        private static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcGunslingTask>();
            if (reader.ReadInt32() != 0x47534b31) throw new InvalidDataException("Unexpected Gunsling section.");
            if (reader.ReadInt32() != 0) throw new NotSupportedException("Gunsling tasks are outside the income fixture.");
            return new List<NpcGunslingTask>();
        }
        private static bool NpcGunslingRecoveryReady(ClientRecoveryJournal journal)
        {
            if (journal.gunslingTasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the income fixture.");
            return true;
        }
        private sealed class NpcShopPersonal { }
        private sealed class NpcShopRecovery { public NpcShopPersonal personal; }
        private static NpcShopRecovery CaptureNpcShopRecovery(PlayerController player) { return null; }
        private static void WriteNpcShopRecovery(BinaryWriter writer, NpcShopRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("No shop state in income fixture");
            writer.Write(false);
        }
        private static NpcShopRecovery ReadNpcShopRecovery(BinaryReader reader)
        {
            if (reader.ReadByte() != 0) throw new NotSupportedException("No shop state in income fixture");
            return null;
        }
        private static void RestoreNpcShopPersonal(PlayerController player, NpcShopPersonal saved)
        { if (saved != null) throw new NotSupportedException("No personal shop state in income fixture"); }
        private static bool NpcShopRecoveryReady(ClientRecoveryJournal journal)
        {
            if (journal.shop != null) throw new NotSupportedException("No shop state in income fixture");
            return true;
        }
        private void RestoreNpcShopCheckpointFloor()
        { throw new NotSupportedException("No shop checkpoint in income fixture"); }
#if !RECOVERY_COMMIT
        private sealed class FixtureTeleporterPosition { public ClientRecoveryJournal snapshot; }
        private FixtureTeleporterPosition pendingTeleporterJournalPosition;
#endif
        private void TickTeleporterJournalPosition()
        { if (pendingTeleporterJournalPosition != null) throw new NotSupportedException("No teleporter position in income fixture"); }
        private sealed class NpcJailRecovery { }
        private static NpcJailRecovery CaptureNpcJailRecovery(PlayerController player) { return null; }
        private static void WriteNpcJailRecovery(BinaryWriter writer, NpcJailRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("No jail state in income fixture");
            writer.Write(false);
        }
        private static NpcJailRecovery ReadNpcJailRecovery(BinaryReader reader)
        {
            if (reader.ReadByte() != 0) throw new NotSupportedException("No jail state in income fixture");
            return null;
        }
        private static byte CaptureNpcOxItems(PlayerController player) { return 0; }
        private sealed class NpcOxProgress { }
        private static class NpcOxSourceWire
        {
            public static bool Valid(NpcOxProgress progress) { throw new NotSupportedException("Ox source state is outside this fixture"); }
        }
        private NpcOxProgress CaptureNpcOxProgress() { return null; }
        private void PrepareNpcOxRecovery(ClientRecoveryJournal journal) { }
        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress progress)
        { if (progress != null) throw new NotSupportedException("Ox source state is outside this fixture"); }
        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader) { return null; }
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3, VitalsRecordSize = 32, WorldEnvelopeSize = 16,
            PickupSpawnLength = 16, PickupStateMinimum = 1, MaxPickupStateBytes = 4096;
        private const byte MsgWorldEnvelope = 1, MsgPickupDrop = 2;
        private bool applyingPickupGrant, applyingPickupState, spawningSharedPickup,
            clientRecoveryInventoryPrepared, settlementFinalized, localDowned;
        private uint nextHitSequence = 1;
        private int nextDropId = 1;
        private PeerHandle manualPeer;
        private long incomeJournalLagging;
        private bool replacingCoinNamespace;
        private ulong installingCoinNamespace, coinNamespace;
        private readonly Dictionary<int, object> clientClaims = new Dictionary<int, object>();
        private sealed class AnnouncedCoin { public uint adoptedCoinId, adoptedRevision; }
        private sealed class CoinFlight { public object coin; }
        private readonly Dictionary<int, AnnouncedCoin> announcedCoins = new Dictionary<int, AnnouncedCoin>();
        private readonly List<CoinFlight> coinFlights = new List<CoinFlight>();
        private static void RetireCoinView(object coin) { throw new NotSupportedException(); }
        private Guid fixtureHost = Guid.NewGuid();
        private Action captureHook;
        private Action beforeInventoryHook;
        private byte[] readIncome;
        private bool unreadableIncome;
        private bool recoveryRuntimeEnabled = true, ClientRecoveryBlocked;
        // The real floor consumer (AcceptFloorDescriptor / BuildFloorDescriptor, extracted verbatim from
        // src/EtgMultiplayerFloors.cs by the floor-receipt runner) reads descriptor.generation and compares
        // descriptors by reference, so the fixture field is typed like the product field.
        private sealed class FloorDescriptor
        {
            public uint epoch;
            public int generation = 1, seed, nextIndex;
            public string scene = "tt_castle";
            public bool restart, resume;
            public byte lobbyMembers, bossRushMode;
        }
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
        private readonly List<object> pendingLocalDrops = new List<object>();
        private int lastFollowedFloor = 1;
        private byte[] lastClientJournalBytes;
        private long clientRecoveryWrites;
        private string clientRecoveryPath = "fixture-client-journal", recoveryError;
        private float clientRecoveryTimer;
        private ClientRecoveryJournal availableClientJournal;
        private static bool CanCreateEnemyDummies() { return true; }
        private static bool QuarantineInvalidEscrows() { return false; }
        private void SetRecoveryError(string message) { recoveryError = message; }
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private PlayerVitals localVitals = new PlayerVitals();
        private sealed class PlayerVitals
        {
            public uint sequence = 1;
            public float health, maximum, armor, lastPacket;
            public double damageTaken, armorLost;
            public byte flags, curse, statusBits;
            public int deaths;
            public Vector2 hitboxOffset, hitboxSize;
            public string equipText = "";
        }
        private sealed class PickupState
        {
            public byte kind, flags;
            public int pickupId;
#if RECOVERY_EQUIPMENT
            public readonly List<object> extra = new List<object>();
#endif
        }
        private sealed class PendingDrop
        {
            public byte[] packet;
            public bool rejected, durable;
            public PickupState state;
            public LocalDrop escrow;
            public float sentAt, retractAt;
            public int retractNetId, retractAttempts;
        }
        private sealed class LocalDrop { public PickupObject pickup; public DebrisObject debris; public uint epoch; public int floor; }
        private sealed class NpcContribution { }
        private static class NpcTradeCodec
        {
            internal static void ValidateOwner(byte[] data, Guid id, uint epoch, int floor) { if (data.Length != 0) throw new NotSupportedException(); }
            internal static void WriteJournal(BinaryWriter writer, byte[] data) { if (data.Length != 0) throw new NotSupportedException(); writer.Write(0); }
            internal static byte[] ReadJournal(BinaryReader reader) { if (reader.ReadInt32() != 0) throw new NotSupportedException(); return new byte[0]; }
        }
        private void AssertNpcTradeInventoryCapture()
        { if (beforeInventoryHook != null) beforeInventoryHook(); }
        private Guid ParticipantForSlot(int slot) { return fixtureHost; }
#if !RECOVERY_EQUIPMENT
        private ClientRecoveryJournal pendingClientJournal;
#endif
        private static string ConnectionText(int peer) { return "127.0.0.1:7777"; }
        private static bool ParseConnectTarget(string text, int port, out System.Net.IPEndPoint endpoint)
        { endpoint = null; return text == "127.0.0.1:7777"; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static void ValidateNpcContributionJournal(ClientRecoveryJournal journal)
        { if (journal.npcContributions.Count != 0) throw new NotSupportedException(); }
        private IEnumerable<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory)
        { if (captureHook != null) captureHook(); return new NpcContribution[0]; }
        private static byte[] CaptureLocalNpcTrades() { return new byte[0]; }
        private static void RestoreNpcContributions(ClientRecoveryJournal journal)
        {
            ValidateNpcContributionJournal(journal);
#if RECOVERY_POST_INVENTORY
            EquipmentNative.Step("npc-contributions");
#endif
        }
        private static void RestoreLocalNpcTrades(byte[] bytes)
        {
            if (bytes.Length != 0) throw new NotSupportedException();
#if RECOVERY_POST_INVENTORY
            EquipmentNative.Step("npc-trades");
#endif
        }
        private static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> rows)
        { if (rows.Count != 0) throw new NotSupportedException(); writer.Write(0); }
        private static List<NpcContribution> ReadNpcContributions(BinaryReader reader)
        { if (reader.ReadInt32() != 0) throw new NotSupportedException(); return new List<NpcContribution>(); }
        private static void WriteVitalsRecord(byte[] bytes, int offset, int slot, PlayerVitals vitals)
        { Array.Copy(BitConverter.GetBytes(vitals.sequence), 0, bytes, offset + 4, 4); }
        private static PlayerVitals ReadVitalsRecord(byte[] bytes, int offset)
        { return new PlayerVitals { sequence = BitConverter.ToUInt32(bytes, offset + 4) }; }
        private static bool IsCompletePacket(byte[] bytes)
        {
#if RECOVERY_POST_INVENTORY
            return bytes != null && bytes.Length == WorldEnvelopeSize + 45;
#else
            throw new NotSupportedException();
#endif
        }
        private static Guid ReadParticipantId(byte[] bytes, int offset)
        {
#if RECOVERY_POST_INVENTORY
            byte[] id = new byte[16]; Array.Copy(bytes, offset, id, 0, 16); return new Guid(id);
#else
            throw new NotSupportedException();
#endif
        }
        private static PickupState ReadPickupMessage(byte[] bytes, out int id, out Vector2 position)
        {
#if RECOVERY_POST_INVENTORY
            id = BitConverter.ToInt32(bytes, 8); position = Vector2.zero;
            return new PickupState { kind = bytes[40], pickupId = BitConverter.ToInt32(bytes, 41), flags = 1 };
#else
            throw new NotSupportedException();
#endif
        }
#if !RECOVERY_EQUIPMENT
        private static byte EquipmentKind(PickupObject obj) { throw new NotSupportedException(); }
        private static PickupState CapturePickupStateCore(PickupObject obj, bool owned) { throw new NotSupportedException(); }
        private static byte[] EncodePickupState(PickupState state) { throw new NotSupportedException(); }
        private static PickupState DecodePickupState(byte[] bytes, int offset, int length) { throw new NotSupportedException(); }
        private static void ApplyPickupState(PickupObject obj, PickupState state, bool owned) { throw new NotSupportedException(); }
        private static void DetachPickupInteraction(PickupObject obj) { throw new NotSupportedException(); }
        private static PickupObject CreateRecoveryItem(RecoveryEquipment item, PlayerController player) { throw new NotSupportedException(); }
        private static bool RecoveryItemMounted(PickupObject obj, PlayerController player) { throw new NotSupportedException(); }
        private static bool MountRecoveryItem(PickupObject obj, RecoveryEquipment item, PlayerController player) { throw new NotSupportedException(); }
        private static Gun MountRecoveryGun(RecoveryEquipment item, PlayerController player) { throw new NotSupportedException(); }
        private static void DeserializeRecoveryItem(PickupObject obj, RecoveryEquipment item) { throw new NotSupportedException(); }
        private static void RestoreFallbackGun(PlayerController player) { }
#else
        private static void DetachPickupInteraction(PickupObject obj)
        {
#if RECOVERY_POST_INVENTORY
            EquipmentNative.Detaches++; EquipmentNative.Step("drop-detach");
#else
            throw new NotSupportedException();
#endif
        }
#endif
        private byte[] ReadRecoveryFile(string path, byte kind)
        { if (unreadableIncome) throw new IOException("injected unreadable journal"); return readIncome; }
        private static class SteamJoinTargets { public static bool IsSteamPeerAddress(string text) { return false; } }

        private static EtgMultiplayerPlugin JournalScene()
        {
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Instance = p; p.hosting = false;
            p.AdmitRecoveryFixtureHost();
            p.wallet.Reset(p.participantId, p.branch);
            p.wallet.AdoptBaseline(20, 20, Guid.NewGuid());
            p.incomeBranchAuthority = p.branch;
            GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = 100;
            p.InstallIncomeBaseline(25, 25, 0, new byte[0], 0, 0, 0, 0, p.branch);
            return p;
        }
        private static EtgMultiplayerPlugin Reload(EtgMultiplayerPlugin original, byte[] snapshot, int file)
        {
            EtgMultiplayerPlugin next = new EtgMultiplayerPlugin();
            Instance = next; next.hosting = false; next.participantId = original.participantId;
            next.fixtureHost = original.fixtureHost; next.branch = original.branch;
            next.AdmitRecoveryFixtureHost();
            if (file >= 0 && file <= 3)
            {
                next.readIncome = new byte[40];
                Guid branch = file == 3 ? Guid.NewGuid() : original.branch;
                Array.Copy(branch.ToByteArray(), next.readIncome, 16);
                ulong value = file == 0 ? 20UL : file == 1 ? 25UL : 30UL;
                Array.Copy(BitConverter.GetBytes(value), 0, next.readIncome, 16, 8);
                Array.Copy(BitConverter.GetBytes((long)value), 0, next.readIncome, 24, 8);
            }
            next.unreadableIncome = file == 5;
            GameManager.Instance = new GameManager();
            ClientRecoveryJournal journal = DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, snapshot)));
            if (journal == null) throw new Exception("Fixture generated an invalid journal");
            next.RestoreClientJournal(journal);
            return next;
        }
        public static int JournalIncomeCases()
        {
            string[] files = { "lagging", "equal", "ahead", "foreign", "missing", "unreadable" };
            for (int spend = 0; spend < 2; spend++)
                for (int file = 0; file < files.Length; file++)
                {
                    EtgMultiplayerPlugin p = JournalScene();
                    if (spend != 0) GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency -= 7;
                    int expected = spend == 0 ? 105 : 98;
                    ClientRecoveryJournal journal = p.CaptureClientJournal();
                    string label = files[file] + (spend == 0 ? "-earned" : "-spent");
                    Check(journal.inventory.currency == expected && journal.incomeCommit == 25
                        && journal.incomeCumulative == 25 && p.wallet.DurableAppliedEarned == 20
                        && p.journalCalls == 0, label + "-snapshot-memory-watermark-without-durable-promotion");
                    byte[] bytes = EncodeClientJournal(journal);
                    EtgMultiplayerPlugin q = Reload(p, bytes, file);
                    q.InstallIncomeBaseline(25, 25, 0, new byte[0], 0, 0, 0, 0, p.branch);
                    q.InstallIncomeBaseline(24, 24, 0, new byte[0], 0, 0, 0, 0, p.branch);
                    q.InstallIncomeBaseline(25, 25, 0, new byte[0], 0, 0, 0, 0, p.branch);
                    Console.WriteLine("TRACE " + label + " saved=" + journal.inventory.currency
                        + " watermark=" + journal.incomeCumulative + " restored="
                        + GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency);
                    Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == expected
                        && q.wallet.InMemoryAppliedEarned == 25, label + "-restore-duplicate-reorder-no-recredit");
                    q.InstallIncomeBaseline(30, 30, 0, new byte[0], 0, 0, 0, 0, p.branch);
                    Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == expected + 5,
                        label + "-only-unseen-income-credited");
                }
            string[] changes = { "income", "spend", "branch", "floor", "player", "consumables", "wire",
                "run", "epoch", "participant", "host", "slot", "stopped", "role", "instance", "revision-wrap" };
            for (int i = 0; i < changes.Length; i++)
            {
                EtgMultiplayerPlugin p = JournalScene();
                int change = i;
                p.captureHook = delegate {
                    if (change == 0) p.InstallIncomeBaseline(30, 30, 0, new byte[0], 0, 0, 0, 0, p.branch);
                    if (change == 1) GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency--;
                    if (change == 2) p.wallet.Reset(p.participantId, Guid.NewGuid());
                    if (change == 3) p.myFloor++;
                    if (change == 4) GameManager.Instance.PrimaryPlayer = new PlayerController();
                    if (change == 5) GameManager.Instance.PrimaryPlayer.carriedConsumables = new Consumables { Currency = 105 };
                    if (change == 6) p.wireSessionId = Guid.NewGuid();
                    if (change == 7) p.runId = Guid.NewGuid();
                    if (change == 8) p.sessionEpoch++;
                    if (change == 9) p.participantId = Guid.NewGuid();
                    if (change == 10) p.fixtureHost = Guid.NewGuid();
                    if (change == 11) p.mySlot++;
                    if (change == 12) p.sessionStarted = false;
                    if (change == 13) p.hosting = true;
                    if (change == 14) Instance = new EtgMultiplayerPlugin();
                    if (change == 15) p.wallet.WalletRevision = uint.MaxValue;
                };
                bool rejected = false;
                try { p.CaptureClientJournal(); } catch (InvalidDataException) { rejected = true; }
                Check(rejected, changes[i] + "-during-capture-rejects-mixed-snapshot");
            }
            EtgMultiplayerPlugin transient = JournalScene();
            transient.beforeInventoryHook = delegate { GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency--; };
            transient.captureHook = delegate { GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency++; };
            bool mixedInventory = false;
            try { transient.CaptureClientJournal(); } catch (InvalidDataException) { mixedInventory = true; }
            Check(mixedInventory && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 105,
                "transient-balance-change-rejects-captured-inventory-vintage");
            EtgMultiplayerPlugin saving = JournalScene();
            saving.captureHook = delegate { GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency--; };
            Check(!saving.PersistClientRecovery() && saving.journalCalls == 0
                && saving.availableClientJournal == null && saving.lastClientJournalBytes == null,
                "actual-persist-rejects-mixed-cut-before-write-or-publish");
            saving = JournalScene();
            GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = 104;
            saving.failJournal = true;
            Check(!saving.PersistClientRecovery() && saving.availableClientJournal == null
                && saving.lastClientJournalBytes == null && saving.wallet.DurableAppliedEarned == 20,
                "failed-client-write-does-not-publish-snapshot-or-income-durability");
            saving.failJournal = false;
            Check(saving.PersistClientRecovery() && saving.availableClientJournal.incomeCumulative == 25
                && saving.availableClientJournal.inventory.currency == 104 && saving.wallet.DurableAppliedEarned == 20,
                "actual-persist-retry-publishes-current-cut-without-promoting-income-file");
            int calls = saving.journalCalls;
            Check(saving.PersistClientRecovery() && saving.journalCalls == calls,
                "identical-client-snapshot-does-not-write-twice");
            byte[] encoded = PackRecoveryFile(2, saving.lastClientJournalBytes);
            Check(BitConverter.ToUInt16(encoded, 4) == 11 && UnpackRecoveryFile(2, encoded) != null,
                "client-format-eleven-roundtrip");
            byte[] old = (byte[])encoded.Clone();
            old[4] = 10; old[5] = 0;
            Check(UnpackRecoveryFile(2, old) == null, "ambiguous-format-ten-client-file-rejected");
            old[4] = 12;
            Check(UnpackRecoveryFile(2, old) == null, "future-client-format-rejected");
            encoded[encoded.Length - 1] ^= 1;
            Check(UnpackRecoveryFile(2, encoded) == null, "changed-client-payload-checksum-rejected");
            byte[] host = PackRecoveryFile(1, new byte[0]), income = PackRecoveryFile(3, new byte[0]);
            Check(BitConverter.ToUInt16(host, 4) == 10 && BitConverter.ToUInt16(income, 4) == 10,
                "host-and-income-file-formats-unchanged");
            ClientRecoveryJournal large = saving.CaptureClientJournal();
            for (int i = 1; i <= 100001; i++) large.grants.Add(i);
            bool overBudget = false;
            try { EncodeClientJournal(large); } catch (InvalidDataException) { overBudget = true; }
            Check(overBudget, "recovery-operation-budget-retained");
            EtgMultiplayerPlugin failedIncome = JournalScene();
            failedIncome.failJournal = true; failedIncome.TickIncomePersist(0);
            Check(failedIncome.CaptureClientJournal().incomeCumulative == 25
                && failedIncome.wallet.Persist == PersistState.Failed && failedIncome.wallet.DurableAppliedEarned == 20,
                "failed-income-file-still-captures-applied-not-durable-cut");
            EtgMultiplayerPlugin maximum = JournalScene();
            maximum.wallet.AdoptPendingBaseline(ulong.MaxValue, 25, Guid.NewGuid());
            ClientRecoveryJournal maximumJournal = DecodeClientJournal(EncodeClientJournal(maximum.CaptureClientJournal()));
            Check(maximumJournal.incomeCommit == ulong.MaxValue, "maximum-commit-roundtrip-without-wrap");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class RecoveryJournalIncomeTests
    {
        public static int Main() { return EtgMultiplayerPlugin.JournalIncomeCases(); }
    }
}
