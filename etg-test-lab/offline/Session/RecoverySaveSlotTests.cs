using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;

namespace UnityEngine
{
#if !RECOVERY_SAVE_SLOT_METADATA_CLOCK
    public static class Time { public static float unscaledTime; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static bool operator ==(Vector2 first, Vector2 second) { return (first - second).sqrMagnitude < 9.99999944e-11f; }
        public static bool operator !=(Vector2 first, Vector2 second) { return !(first == second); }
        public override bool Equals(object other) { return other is Vector2 && x.Equals(((Vector2)other).x) && y.Equals(((Vector2)other).y); }
        public override int GetHashCode() { return x.GetHashCode() ^ (y.GetHashCode() << 2); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
#endif
}

public static class SaveManager
{
    public enum SaveSlot { A, B, C, D }
    public static SaveSlot CurrentSaveSlot;
}

public sealed class GameStatsManager
{
    public static bool HasInstance;
    public bool isTurboMode, rainbowRunToggled;
    public readonly HashSet<GungeonFlags> m_flags = new HashSet<GungeonFlags>();
    public static SaveManager.SaveSlot SelectedSlot;
    public static readonly GameStatsManager Instance = new GameStatsManager();
    private GameStats m_sessionStats = new GameStats();
    private GameStats m_savedSessionStats = new GameStats();
    private HashSet<int> m_sessionSynergies = new HashSet<int>();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Load()
    {
        SaveManager.CurrentSaveSlot = SelectedSlot;
        HasInstance = true;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool GetFlag(GungeonFlags flag) { return false; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public float GetPlayerStatValue(TrackedStats stat) { return 0f; }
}

public enum GungeonFlags { None }
public enum TrackedStats { None }
public enum TrackedMaximums { None }
public enum CharacterSpecificGungeonFlags { NONE }
public sealed class GameStats
{
    public int value;
    public void AddStats(GameStats stats) { value = stats.value; }
    public float GetStatValue(TrackedStats stat) { return value; }
    public void SetStat(TrackedStats stat, float amount) { value = (int)amount; }
    private float maximum;
    public float GetMaximumValue(TrackedMaximums stat) { return maximum; }
    public void SetMax(TrackedMaximums stat, float amount) { maximum = amount; }
    public readonly HashSet<CharacterSpecificGungeonFlags> m_flags = new HashSet<CharacterSpecificGungeonFlags>();
}
public sealed class FixtureHealth
{
    public bool IsAlive { get { return !IsDead; } }
    public float Armor;
    public bool PreventAllDamage;
    public bool IsDead;
    public float GetCurrentHealth() { return 3f; }
    public float GetMaxHealth() { return 3f; }
}
public class FixtureCollider
{
    public UnityEngine.Vector2 UnitCenter = new UnityEngine.Vector2(1f, 1f);
    public UnityEngine.Vector2 UnitDimensions = new UnityEngine.Vector2(1f, 1f);
}
public sealed class FixtureBody { public PixelCollider HitboxPixelCollider = new PixelCollider(); }
public sealed class FixtureTransform { public UnityEngine.Vector2 position; }
public sealed class FixtureConsumables
{
    public int Currency;
#if RECOVERY_SAVE_SLOT_METADATA_CLOCK
    public int KeyBullets
    {
        get { throw new NotSupportedException("Native key mirror is not a compile-only operation."); }
        set { throw new NotSupportedException("Native key mirror is not a compile-only operation."); }
    }
#endif
}
public sealed class PlayerController
{
    public object inventory = new object();
    public FixtureHealth healthHaver = new FixtureHealth();
    public FixtureBody specRigidbody = new FixtureBody();
    public FixtureTransform transform = new FixtureTransform();
    public FixtureConsumables carriedConsumables = new FixtureConsumables();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public PlayableCharacters characterIdentity;
}
public sealed class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public enum GameMode { Normal = 0 }
    public GameMode CurrentGameMode;
#if RECOVERY_SAVE_SLOT_METADATA_CLOCK
    // Only game ABI surfaces needed by compilation; no foyer/scene behavior is simulated.
    public enum GameType { COOP_2_PLAYER }
    public GameType CurrentGameType { get { throw new NotSupportedException("Metadata-only GameManager"); } }
    public bool IsFoyer { get { throw new NotSupportedException("Metadata-only GameManager"); } }
    public bool IsLoadingLevel { get { throw new NotSupportedException("Metadata-only GameManager"); } }
    public bool IsSelectingCharacter { get { throw new NotSupportedException("Metadata-only GameManager"); } }
#endif
    public int LastShortcutFloorLoaded;
    public string InjectedFlowPath;
    public RunData RunData;
    public Dungeonator.Dungeon Dungeon;
    public static Dungeonator.DungeonData.Direction[] GetResourcefulRatSolution()
    {
        return new[] { Dungeonator.DungeonData.Direction.NORTH, Dungeonator.DungeonData.Direction.EAST,
            Dungeonator.DungeonData.Direction.SOUTH, Dungeonator.DungeonData.Direction.NORTH,
            Dungeonator.DungeonData.Direction.EAST, Dungeonator.DungeonData.Direction.WEST };
    }
}
namespace Dungeonator { public class DungeonData { public enum Direction { NORTH, NORTHEAST, EAST, SOUTHEAST, SOUTH, SOUTHWEST, WEST, NORTHWEST } } }
public sealed class PixelCollider : FixtureCollider { }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
}

namespace BepInEx
{
    public static class Paths { public static string ConfigPath; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private byte lobbyRules = 3;
        private static void ResetNpcWinchesterGames() { }
        private static List<NpcWinchesterGame> CaptureNpcWinchesterGames(PlayerController player)
        { return new List<NpcWinchesterGame>(); }
        private static List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController player)
        { return new List<NpcGunslingTask>(); }
        private static NpcShopPersonal CaptureNpcShopPersonal(PlayerController player) { return new NpcShopPersonal(); }
        private static NpcShopRecovery CaptureNpcShopRecovery(PlayerController player) { return null; }
        private static void RestoreNpcShopPersonal(PlayerController player, NpcShopPersonal saved)
        { if (saved != null) throw new NotSupportedException("No shop restore in save-slot fixture"); }
        private void ResetNpcShopRecovery() { }
        private sealed class FixtureTeleporterPosition { public ClientRecoveryJournal snapshot; }
        private FixtureTeleporterPosition pendingTeleporterJournalPosition;
        private void TickTeleporterJournalPosition()
        { if (pendingTeleporterJournalPosition != null) throw new NotSupportedException("No teleporter position in save-slot fixture"); }
        private sealed class NpcJailRecovery { }
        private static NpcJailRecovery CaptureNpcJailRecovery(PlayerController player) { return null; }
        private static void WriteNpcJailRecovery(BinaryWriter writer, NpcJailRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("No jail state in save-slot fixture");
            writer.Write(false);
        }
        private static NpcJailRecovery ReadNpcJailRecovery(BinaryReader reader)
        {
            if (reader.ReadByte() != 0) throw new NotSupportedException("No jail state in save-slot fixture");
            return null;
        }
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
        private const byte LifePhaseAlive = 0, LifePhaseDowned = 1;
        private const int PickupSpawnLength = 16;
        private const byte MsgPickupDrop = 2;
        private const int RecoveryHandshakeVitalsOffset = 40;
#if RECOVERY_SAVE_SLOT_METADATA_CLOCK
        private const int RecoveryHandshakeTailOffset = 96, RecoveryHandshakeSize = 124;
#else
        private const int RecoveryHandshakeTailOffset = 96, RecoveryHandshakeNonceOffset = 108, RecoveryHandshakeSize = 124;
#endif
        private bool recoveryRuntimeEnabled = true, IsClient, listenFailed, hosting, sessionStarted;
        private string recoveryDirectory, clientRecoveryPath, recoveryError = "";
        private SaveManager.SaveSlot? recoverySaveSlot;
#if RECOVERY_SAVE_SLOT_METADATA_CLOCK
        private Guid participantId = Guid.NewGuid(), runBranchId;
#else
        private Guid participantId = Guid.NewGuid(), runBranchId, clientHostTransfer;
#endif
        private Guid fixtureHost = Guid.NewGuid();
        private string hostCheckpointPath;
        private object crestConversation;
#if !RECOVERY_SAVE_SLOT_METADATA_CLOCK
        private bool localSessionLeftNatively;
#endif
        private bool nativeSessionExitTeardownPending;
        private bool clientHostResumeRequired, clientHostResumePrepared, clientHostResumeApplied, clientHostSelectingCharacter;
        private uint sessionEpoch;
        private int hostSeed, hostFloorCounter, myFloor = 1;
        private float startLoadTimer, followLoadTimer;
        private bool pendingStartSeen;
        private byte mySlot = 1;
        private CheckpointNativeContext checkpointGenerationContext;
        private CheckpointReceiver clientHostReceiver;
        private ClientRecoveryJournal availableClientJournal;
        private bool recoverySelectingCharacter, clientRecoveryInventoryPrepared;
        private bool clientRecoveryArkFactoryReset, localCloneWaiting;
        private uint clientGunSoulRecoverySequence;
        private bool clientRecoveryCompletionActive;
#if !RECOVERY_SAVE_SLOT_METADATA_CLOCK
        private bool clientJournalRestoreActive;
        private readonly Dictionary<PlayerController, object> clientJournalRestores = new Dictionary<PlayerController, object>();
#endif
        private readonly Dictionary<PlayerController, object> clientRecoveryCompletions = new Dictionary<PlayerController, object>();
        private bool HasManualPeer;
        private PeerHandle manualPeer = new PeerHandle {
            id = 1, endpoint = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 7777)
        };
        private FloorDescriptor currentFloorDescriptor;
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private uint statsRevision, vitalsRevision, coopLifeRevision;
        private bool localDowned, settlementFinalized;
        private PlayerVitals localVitals = FixtureVitals(3);
        private uint nextHitSequence = 1;
        private int nextDropId = 1;
        private Guid runId = Guid.NewGuid();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private WalletApplication fixtureWallet = new WalletApplication { BranchId = Guid.NewGuid() };
        private int inventoryApplications;
        private const float PeerTimeout = 12f;
        private int releases, applications, fileReads;
        private byte[] incomingCheckpoint;
        private string lastWritePath;
        private readonly Dictionary<string, byte[]> memoryFiles = new Dictionary<string, byte[]>();

        private static PlayerVitals FixtureVitals(float health)
        {
            return new PlayerVitals { sequence = 1, health = health, maximum = health, hitboxSize = new UnityEngine.Vector2(1f, 1f) };
        }
#if !RECOVERY_SAVE_SLOT_METADATA_CLOCK
        private sealed class PendingDrop { public byte[] packet; public bool rejected; }
#endif
#if !RECOVERY_SAVE_SLOT_METADATA_CLOCK
        private sealed class WalletApplication
        {
            public Guid BranchId;
            public ulong InMemoryAppliedCommit;
            public long InMemoryAppliedEarned;
            public uint WalletRevision;
        }
#endif
        private sealed class CoopLife
        {
            public Guid identity;
            public int deaths, revivedDeaths, reviveFloor;
            public byte phase;
            public bool downed;
        }
        internal sealed partial class Peer
        {
            public Guid participantId;
            public int assignedSlot;
            public float lastRx;
            public byte charIdentity;
            public bool hasIdentity, recoveryRequired, hostResumeRequired;
            public object hostResumeSender;
        }
#if !RECOVERY_SAVE_SLOT_METADATA_CLOCK
        private static class SteamJoinTargets
        {
            public static bool IsSteamPeerAddress(string address) { return address.StartsWith("steam:"); }
        }
#endif

        private void LogBoth(string message) { }
        private void SetRecoveryError(string message) { recoveryError = message; }
        private void ReleaseRecoveryProtection() { releases++; }
        private bool ClientRecoveryBlocked { get { return clientRecoveryRequired || clientHostResumeRequired; } }
        private static bool ConnectionMatches(PeerHandle first, string second) { return first.ToString() == second; }
        private static string ConnectionText(PeerHandle handle) { return handle.ToString(); }
        private WalletApplication LocalWallet() { return fixtureWallet; }
        private RecoveryInventory CaptureRecoveryInventory(PlayerController player) { return new RecoveryInventory(); }
        private static IEnumerable<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory)
        {
            return new NpcContribution[0];
        }
        private static byte[] CaptureLocalNpcTrades() { return new byte[0]; }
        private bool NativePlayerInputReady(PlayerController player) { return true; }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void ClearAuthoredAudioPlayback() { }
        private void DiscardConnectionWork(Peer peer) { }
        private void SetCoopChestMode(bool enabled) { }
        private void ClearHeroSacrifice() { }
        private void ValidateClientRecoveryAssets(ClientRecoveryJournal journal) { applications++; }
        private void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory,
            GunSoulRecovery gunSoul = null) { inventoryApplications++; }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal, PlayerController player) { }
        private bool ClientInventoryPreparationMatches(ClientInventoryPreparation prepared, ClientRecoveryJournal journal,
            PlayerController player) { return true; }
        private static bool ParseConnectTarget(string text, int port, out System.Net.IPEndPoint endpoint)
        {
            endpoint = null;
            return text == "127.0.0.1:7777";
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsCompletePacket(byte[] packet) { return false; }
        private static PickupState ReadPickupMessage(byte[] bytes, out int id, out UnityEngine.Vector2 position)
        {
            id = 0; position = new UnityEngine.Vector2(); return new PickupState();
        }
#if !RECOVERY_SAVE_SLOT_METADATA_CLOCK
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? fixtureHost : participantId; }
#endif
        private bool ReceiveCheckpointChunk(ref CheckpointReceiver receiver, byte[] packet)
        {
            receiver = new CheckpointReceiver { bytes = incomingCheckpoint }; return true;
        }
        private static void WriteCheckpointStats(BinaryWriter writer, GameStats stats) { writer.Write(stats.value); }
        private static GameStats ReadCheckpointStats(BinaryReader reader) { return new GameStats { value = reader.ReadInt32() }; }
        private static void ValidateNpcTradeCheckpoint(HostCheckpoint checkpoint) { }
        private static void ValidateNpcCheckpoint(CheckpointPlayer player, uint epoch, int floor) { }
        private static void ValidateNpcContributionInventory(List<NpcContribution> items, Guid owner, RecoveryInventory inventory) { }
        private static void ValidateNpcContributionJournal(ClientRecoveryJournal journal) { }
        private static byte[] ReadRecoveryFile(string path, byte kind)
        {
            ushort version;
            return ReadVersionedRecoveryFile(path, kind, out version);
        }
        // Same in-memory fixture file port, with framing and validation still provided by production.
        private static byte[] ReadVersionedRecoveryFile(string path, byte kind, out ushort version)
        {
            Instance.fileReads++;
            version = 0;
            byte[] packed;
            if (!Instance.memoryFiles.TryGetValue(path, out packed)) return null;
            byte[] payload = UnpackRecoveryFile(kind, packed);
            if (payload != null) version = BitConverter.ToUInt16(packed, 4);
            return payload;
        }
        private static void WriteRecoveryFile(string path, byte kind, byte[] bytes)
        {
            Instance.lastWritePath = path;
            Instance.memoryFiles[path] = PackRecoveryFile(kind, bytes);
        }
        private void ValidateHostCheckpointAssets(HostCheckpoint checkpoint) { applications++; }
        private void EnsureHostDeathHooks() { }
        private void RebaseNpcCheckpoint(HostCheckpoint checkpoint, uint epoch) { }
        private void ClearPeerState() { }
        private void CloseCrestConversation(object conversation) { }
        private void TickNpcResponses(bool clear) { }
        private void TickNpcConversationLocks(bool clear) { }
        private void ResetNpcContributions() { }
        private void ResetNpcGunActions() { }
        private void ResetCoopSession() { }
        private void ResetRoomCapacityState() { }
        private void RefreshHuntProgressRun() { }
        private void RefreshEnemyKillProgressRun() { }
        private void RefreshBossFlagProgressRun() { }
        private void ClearEnemies() { }
        private void ClearHostChestCarries() { }
        private void ResetIncomeState() { }
        private void ResetCombatSession() { }
        private void ResetFloorDescriptors() { }
        private void ClearManualPeer() { HasManualPeer = false; }
        private void AdoptIncomeContinuation(Guid branch, ulong commit, long cumulative) { }
        private void RestoreHostNpcTrades(HostCheckpoint checkpoint) { }
        private static void ResetArkPlayer(PlayerController player, byte reset)
        { throw new NotSupportedException("Ark reset is outside the save-slot fixture."); }
        private static uint CaptureGunSoulPersonalSequence() { return 0; }
        private uint gunSoulCompletedSequence;
        private static GunSoulRecovery CaptureGunSoulRecovery(PlayerController player, uint personalSequence)
        {
            return new GunSoulRecovery { personalSequence = personalSequence };
        }

        private static EtgMultiplayerPlugin CreateFixture(string root)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            plugin.wireAdmission.BeginHost(Guid.NewGuid());
            BepInEx.Paths.ConfigPath = Path.Combine(root, "fixture-config");
            plugin.recoveryDirectory = BepInEx.Paths.ConfigPath;
            return plugin;
        }
        private CheckpointPlayer SavedPlayer(Guid owner, byte seat, SaveManager.SaveSlot saveSlot)
        {
            return new CheckpointPlayer { identity = owner, slot = seat, nativeSaveSlot = saveSlot,
                inventory = new RecoveryInventory(), vitals = FixtureVitals(3),
                sessionStats = new GameStats { value = 7 }, savedStats = new GameStats { value = 9 } };
        }
        private HostCheckpoint SavedCheckpoint(SaveManager.SaveSlot hostSlot, SaveManager.SaveSlot clientSlot, bool remote)
        {
            Guid host = remote ? fixtureHost : participantId;
            HostCheckpoint checkpoint = new HostCheckpoint { id = Guid.NewGuid(), host = host, epoch = 100,
                hostSeed = 42, created = DateTime.UtcNow.Ticks, layout = 1,
                incomeBranch = Guid.NewGuid(), native = new CheckpointNativeContext { run = new RunData(), shop = new MidGameStaticShopData(), generationStats = new GameStats() },
                floor = new FloorDescriptor { epoch = 100, generation = 1, seed = 42, nextIndex = 1, scene = "tt_castle" } };
            checkpoint.players[0] = SavedPlayer(host, 0, hostSlot);
            checkpoint.stats[0] = new PlayerRunStats { participantId = host };
            checkpoint.lives[0] = new CoopLife { identity = host };
            if (remote)
            {
                checkpoint.players[1] = SavedPlayer(participantId, 1, clientSlot);
                checkpoint.stats[1] = new PlayerRunStats { participantId = participantId, slot = 1 };
                checkpoint.lives[1] = new CoopLife { identity = participantId };
            }
            return checkpoint;
        }
        private HostCheckpoint RatCheckpoint(SaveManager.SaveSlot saveSlot)
        {
            HostCheckpoint checkpoint = SavedCheckpoint(saveSlot, saveSlot, false);
            checkpoint.floor.scene = ResourcefulRatScene;
            checkpoint.floor.ratSolution = new byte[] { 0, 2, 4, 0, 2, 6 };
            return checkpoint;
        }
        private HostCheckpoint RatRemoteCheckpoint(SaveManager.SaveSlot hostSlot, SaveManager.SaveSlot clientSlot)
        {
            HostCheckpoint checkpoint = SavedCheckpoint(hostSlot, clientSlot, true);
            checkpoint.floor.scene = ResourcefulRatScene;
            checkpoint.floor.ratSolution = new byte[] { 0, 2, 4, 0, 2, 6 };
            return checkpoint;
        }
        private ClientRecoveryJournal SavedJournal(SaveManager.SaveSlot saveSlot)
        {
            return new ClientRecoveryJournal { identity = participantId, host = fixtureHost, slot = 1,
                nativeSaveSlot = saveSlot, epoch = 100, floor = 1, nextDrop = 1,
                address = manualPeer.ToString(), inventory = new RecoveryInventory(), vitals = FixtureVitals(2),
                incomeBranch = Guid.NewGuid() };
        }
        private void SeedCurrent(SaveManager.SaveSlot saveSlot)
        {
            memoryFiles[RecoverySlotPath("host", saveSlot)] = PackRecoveryFile(1,
                EncodeHostCheckpoint(SavedCheckpoint(saveSlot, saveSlot, false)));
            memoryFiles[RecoverySlotPath("client", saveSlot)] = PackRecoveryFile(2,
                EncodeClientJournal(SavedJournal(saveSlot)));
        }
        private byte[] RestorePacket(HostCheckpoint checkpoint)
        {
            byte[] packet = new byte[104];
            Array.Copy(BitConverter.GetBytes(checkpoint.epoch), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(checkpoint.floor.generation), 0, packet, 12, 4);
            Array.Copy(checkpoint.id.ToByteArray(), 0, packet, 16, 16);
            return packet;
        }
        private static int checks, failures;
        private static readonly HashSet<string> caseNames = new HashSet<string>();
        private static void Check(bool value, string name)
        {
            checks++;
            if (!value) failures++;
            if (!caseNames.Add(name)) throw new InvalidOperationException("Duplicate fixture case: " + name);
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        private static bool RejectsHostCheckpoint(Action encode)
        {
            try { encode(); return false; }
            catch (InvalidDataException) { return true; }
        }

        private static void CheckRecoveryFraming(byte[] payload)
        {
            Check(BitConverter.ToUInt16(PackRecoveryFile(1, payload), 4) == 19, "host-file-format-nineteen");
            Check(BitConverter.ToUInt16(PackRecoveryFile(2, payload), 4) == 20, "client-file-format-twenty");
            Check(BitConverter.ToUInt16(PackRecoveryFile(RecoveryKindIncome, payload), 4) == 10, "income-file-format-ten-unchanged");
            Check(BitConverter.ToUInt16(PackRecoveryFile(RecoveryKindNpcHost, payload), 4) == 2, "npc-file-format-two-unchanged");
            byte[] oldHost = PackRecoveryFile(1, payload); oldHost[4] = 10;
            byte[] originalPrHost = PackRecoveryFile(1, payload); originalPrHost[4] = 11;
            byte[] oldClient = PackRecoveryFile(2, payload); oldClient[4] = 11;
            Check(UnpackRecoveryFile(1, oldHost) == null && UnpackRecoveryFile(1, originalPrHost) == null
                && UnpackRecoveryFile(2, oldClient) == null,
                "old-unscoped-formats-are-not-inferred-or-migrated");
            byte[] clientTwelve = PackRecoveryFile(2, payload); clientTwelve[4] = 12;
            byte[] clientThirteen = PackRecoveryFile(2, payload); clientThirteen[4] = 13;
            byte[] clientFourteen = PackRecoveryFile(2, payload); clientFourteen[4] = 14;
            byte[] clientFifteen = PackRecoveryFile(2, payload); clientFifteen[4] = 15;
            byte[] hostFourteen = PackRecoveryFile(1, payload); hostFourteen[4] = 14;
            Check(UnpackRecoveryFile(2, clientTwelve) != null && UnpackRecoveryFile(2, clientThirteen) != null
                && UnpackRecoveryFile(2, clientFourteen) != null && UnpackRecoveryFile(2, clientFifteen) == null
                && UnpackRecoveryFile(1, hostFourteen) == null,
                "framing-only-cj12-through14-admitted-cj15-and-hcp14-refused");
            byte[] hcp16 = PackRecoveryFile(1, payload); hcp16[4] = 16;
            byte[] hcp17 = PackRecoveryFile(1, payload); hcp17[4] = 17;
            Check(UnpackRecoveryFile(1, hcp16) != null && UnpackRecoveryFile(1, hcp17) != null,
                "framing-only-hcp16-and17-remain-readable");
            byte[] cj18 = PackRecoveryFile(2, payload); cj18[4] = 18;
            byte[] cj19 = PackRecoveryFile(2, payload); cj19[4] = 19;
            Check(UnpackRecoveryFile(2, cj18) != null && UnpackRecoveryFile(2, cj19) == null,
                "framing-legacy-version-must-match-stock-or-catalog-body-kind");
            byte[] wrongKind = PackRecoveryFile(2, payload);
            Check(UnpackRecoveryFile(1, wrongKind) == null, "recovery-frame-rejects-wrong-kind");
        }

        public static int RunRecoveryFramingOnly()
        {
            CheckRecoveryFraming(new byte[] { 7, 8, 9 });
            if (checks != 9 || failures != 0) return 1;
            Console.WriteLine("SAVE_SLOT_FRAMING checks=" + checks + " failures=" + failures
                + " Harmony=false saveIO=false C#5=true");
            return 0;
        }

#if ETGM_SAVE_SLOT_MANAGED_PROJECTION
        public static int RunCheckpointReleaseOnly()
        {
            int before = checks, errors = failures;
            var plugin = new EtgMultiplayerPlugin();
            var sessionId = Guid.NewGuid();
            plugin.clientCheckpointBarrier = new ClientCheckpointBarrier { id = sessionId };
            plugin.ClientRecoveryBlocked = true;
            plugin.ReleaseClientCheckpoint();
            Check(plugin.clientCheckpointBarrier == null
                && plugin.checkpointRelease.IsReleasedClientCheckpoint(sessionId)
                && plugin.releasedProtection == 0, "checkpoint-release-retires-barrier-but-keeps-recovery-protection");
            plugin.ClientRecoveryBlocked = false;
            plugin.checkpointRelease.BeginHostBarrier(new HostCheckpointBarrier());
            plugin.ReleaseClientCheckpoint();
            Check(plugin.releasedProtection == 0, "checkpoint-release-keeps-protection-for-live-host-barrier");
            plugin.checkpointRelease.ReleaseHostBarrier();
            plugin.hostContinuationPending = true;
            plugin.ReleaseClientCheckpoint();
            Check(plugin.releasedProtection == 0, "checkpoint-release-keeps-protection-for-host-continuation");
            plugin.hostContinuationPending = false;
            plugin.clientHostResumeRequired = true;
            plugin.ReleaseClientCheckpoint();
            Check(plugin.releasedProtection == 0, "checkpoint-release-keeps-protection-for-client-resume");
            plugin.clientHostResumeRequired = false;
            plugin.ReleaseClientCheckpoint();
            Check(plugin.releasedProtection == 1
                && plugin.checkpointRelease.IsReleasedClientCheckpoint(sessionId),
                "checkpoint-release-unprotects-when-clear-and-retains-last-real-id");
            plugin.checkpointRelease.ForgetPreviousSlot();
            Check(!plugin.checkpointRelease.IsReleasedClientCheckpoint(sessionId),
                "checkpoint-release-forgets-previous-native-slot");
            Console.WriteLine("SAVE_SLOT_RELEASE checks=" + (checks - before) + " failures=" + (failures - errors));
            return checks - before == 6 && failures == errors ? 0 : 1;
        }
#endif

        public static int RunSaveSlotCases(string root)
        {
            EtgMultiplayerPlugin plugin = CreateFixture(root);
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.A;
            GameStatsManager.HasInstance = false;
            plugin.InitializeRecovery();
            Check(plugin.fileReads == 0 && plugin.recoverySaveSlot == null, "initialization-waits-for-native-load");
            plugin.SeedCurrent(SaveManager.SaveSlot.B);
            Harmony harmony = new Harmony("etgm.tests.save-slot");
            plugin.InstallHostCheckpointHooks(harmony);
            GameStatsManager.SelectedSlot = SaveManager.SaveSlot.B;
            GameStatsManager.Load();
            Check(plugin.recoverySaveSlot == SaveManager.SaveSlot.B && plugin.availableHostCheckpoint != null
                && plugin.availableClientJournal != null, "load-postfix-selects-initial-b-slot");
            int reads = plugin.fileReads, releases = plugin.releases;
            plugin.clientRecoveryGate.StageJournal(plugin.availableClientJournal);
            plugin.checkpointHandoff.BeginContinuation(plugin.availableHostCheckpoint);
            plugin.clientRecoveryGate.RequireJournalRecovery();
            plugin.clientInventoryPreparation = new ClientInventoryPreparation();
            GameStatsManager.Load();
            Check(plugin.fileReads == reads && plugin.releases == releases && plugin.hostContinuationPending
                && plugin.clientRecoveryRequired && plugin.pendingClientJournal != null
                && plugin.clientInventoryPreparation != null, "same-slot-load-preserves-active-recovery");
            plugin.checkpointHandoff.StageCheckpoint(plugin.availableHostCheckpoint);
            plugin.checkpointHandoff.AcceptClientCheckpoint(plugin.availableHostCheckpoint);
            plugin.checkpointRelease.BeginHostBarrier(new HostCheckpointBarrier());
            Guid releasedClientId = Guid.NewGuid();
            plugin.clientCheckpointBarrier = new ClientCheckpointBarrier { id = releasedClientId };
            plugin.checkpointRelease.RememberClientRelease(plugin.clientCheckpointBarrier);
            var restoredNative = new CheckpointNativeRestore();
            plugin.checkpointHandoff.EnterRestore(restoredNative);
            plugin.checkpointHandoff.HoldHostRestore(restoredNative);
            plugin.checkpointHandoff.HoldClientRestore(restoredNative);
            PlayerController native = new PlayerController();
            plugin.checkpointNativeRestores[native] = plugin.activeCheckpointNativeRestore;
#if RECOVERY_SAVE_SLOT_METADATA_CLOCK
            var attemptsField = plugin.clientJournalRestores.GetType().GetField("attempts",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            ((Dictionary<PlayerController, ClientJournalRestore>)attemptsField.GetValue(plugin.clientJournalRestores))
                .Add(native, new ClientJournalRestore());
#else
            plugin.clientJournalRestores[native] = new object();
#endif
            plugin.clientRecoveryCompletions[native] = new object();
            plugin.lastClientJournalBytes = new byte[] { 1 };
            plugin.clientRecoveryGate.BindValidatedHandshake(new ClientRecoveryHandshake());
            GameStatsManager.SelectedSlot = SaveManager.SaveSlot.C;
            GameStatsManager.Load();
            Check(plugin.availableHostCheckpoint == null && plugin.pendingHostCheckpoint == null
                && plugin.continuingHostCheckpoint == null && plugin.clientHostCheckpoint == null
                && plugin.availableClientJournal == null && plugin.pendingClientJournal == null,
                "changed-slot-removes-old-available-and-pending-records");
#if RECOVERY_SAVE_SLOT_METADATA_CLOCK
            ClientJournalRestore retiredJournal;
#endif
            Check(plugin.hostCheckpointBarrier == null && plugin.clientCheckpointBarrier == null
                && plugin.activeCheckpointNativeRestore == null && plugin.hostCheckpointNativeRestore == null
                && plugin.clientCheckpointNativeRestore == null && plugin.checkpointNativeRestores.Count == 0
#if RECOVERY_SAVE_SLOT_METADATA_CLOCK
                && !plugin.clientJournalRestores.TryGetValue(native, out retiredJournal)
#else
                && plugin.clientJournalRestores.Count == 0
#endif
                && plugin.clientRecoveryCompletions.Count == 0
                && plugin.lastClientJournalBytes == null && plugin.clientInventoryPreparation == null
                && plugin.clientRecoveryHandshake == null && !plugin.checkpointRelease.IsReleasedClientCheckpoint(releasedClientId),
                "changed-slot-releases-old-preparation-and-completion-caches");
            Check(plugin.clientRecoveryPath.EndsWith("-slot-C.bin") && plugin.hostCheckpointPath.EndsWith("-slot-C.bin"),
                "host-and-client-paths-scope-to-current-slot");
            GameStatsManager.SelectedSlot = SaveManager.SaveSlot.B;
            GameStatsManager.Load();
            HostCheckpoint retainedHost = plugin.availableHostCheckpoint;
            ClientRecoveryJournal retainedClient = plugin.availableClientJournal;
            plugin.ResetLocalSessionState();
            Check(retainedHost != null && retainedClient != null && plugin.availableHostCheckpoint == retainedHost
                && plugin.availableClientJournal == retainedClient,
                "returning-to-original-slot-retains-own-continue-records");
            plugin.PrepareClientRecovery(plugin.manualPeer);
            Check(plugin.pendingClientJournal == plugin.availableClientJournal,
                "same-slot-journal-admitted-for-current-host-connection");
            plugin.clientRecoveryGate.RequireJournalRecovery();
            plugin.sessionEpoch = 100;
            plugin.myFloor = 2;
            plugin.currentFloorDescriptor = new FloorDescriptor { epoch = 100, generation = 1, seed = 42, nextIndex = 1, scene = "tt_castle" };
            Check(plugin.PrepareRecoveryForFloorLoad() && plugin.inventoryApplications == 1
                && plugin.clientRecoveryInventoryPrepared, "same-slot-journal-prepares-inventory-before-floor-load");
            harmony.UnpatchSelf();

            plugin = CreateFixture(root);
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.D;
            GameStatsManager.HasInstance = true;
            plugin.InitializeRecovery();
            Check(plugin.recoverySaveSlot == SaveManager.SaveSlot.D && plugin.fileReads == 2,
                "initialization-after-native-load-uses-ready-slot");
            Check(plugin.RecoverySlotPath("host", SaveManager.SaveSlot.A) != plugin.RecoverySlotPath("host", SaveManager.SaveSlot.B)
                && plugin.RecoverySlotPath("host", SaveManager.SaveSlot.A) != plugin.RecoverySlotPath("client", SaveManager.SaveSlot.A),
                "role-and-native-slot-form-distinct-paths");

            foreach (SaveManager.SaveSlot saveSlot in Enum.GetValues(typeof(SaveManager.SaveSlot)))
            {
                SaveManager.CurrentSaveSlot = saveSlot;
                CheckpointPlayer captured = plugin.CaptureCheckpointPlayer(false);
                Check(captured.nativeSaveSlot == saveSlot && captured.slot == 0,
                    "production-checkpoint-capture-uses-current-native-slot-" + saveSlot);
                plugin.IsClient = plugin.sessionStarted = true;
                ClientRecoveryJournal capturedJournal = plugin.CaptureClientJournal();
                Check(capturedJournal.nativeSaveSlot == saveSlot && capturedJournal.slot == 1,
                    "production-client-capture-uses-current-native-slot-" + saveSlot);
                plugin.IsClient = plugin.sessionStarted = false;
                CheckpointPlayer saved = plugin.SavedPlayer(plugin.participantId, 2, saveSlot);
                CheckpointPlayer decoded = DecodeCheckpointPlayer(EncodeCheckpointPlayer(saved));
                Check(decoded != null && decoded.slot == 2 && decoded.identity == plugin.participantId
                    && decoded.nativeSaveSlot == saveSlot && decoded.sessionStats.value == 7 && decoded.savedStats.value == 9,
                    "checkpoint-player-codec-retains-native-slot-" + saveSlot);
                ClientRecoveryJournal journal = plugin.SavedJournal(saveSlot);
                ClientRecoveryJournal restored = DecodeClientJournal(EncodeClientJournal(journal));
                Check(restored != null && restored.slot == 1 && restored.nativeSaveSlot == saveSlot
                    && restored.identity == plugin.participantId, "client-journal-codec-retains-native-slot-" + saveSlot);
            }
            byte[] badPlayer = EncodeCheckpointPlayer(plugin.SavedPlayer(plugin.participantId, 1, SaveManager.SaveSlot.A));
            badPlayer[17] = 4;
            Check(DecodeCheckpointPlayer(badPlayer) == null, "checkpoint-player-rejects-out-of-range-native-slot");
            byte[] badJournal = EncodeClientJournal(plugin.SavedJournal(SaveManager.SaveSlot.A));
            badJournal[33] = 4;
            Check(DecodeClientJournal(badJournal) == null, "client-journal-rejects-out-of-range-native-slot");

            byte[] payload = new byte[] { 7, 8, 9 };
            CheckRecoveryFraming(payload);
            HostCheckpoint rat = plugin.RatCheckpoint(SaveManager.SaveSlot.A);
            byte[] ratBytes = EncodeHostCheckpoint(rat);
            HostCheckpoint ratRoundTrip = DecodeHostCheckpoint(ratBytes);
            Check(ratRoundTrip != null && ratRoundTrip.floor.scene == ResourcefulRatScene
                && ratRoundTrip.floor.ratSolution != null && ratRoundTrip.floor.ratSolution.Length == 6
                && ratRoundTrip.floor.ratSolution[0] == 0 && ratRoundTrip.floor.ratSolution[5] == 6,
                "checkpoint-roundtrip-retains-rat-solution");
            rat.floor.ratSolution = null;
            Check(RejectsHostCheckpoint(delegate { EncodeHostCheckpoint(rat); }),
                "checkpoint-encode-rejects-missing-rat-solution");
            rat = plugin.RatCheckpoint(SaveManager.SaveSlot.A); rat.floor.ratSolution[2] = 1;
            Check(RejectsHostCheckpoint(delegate { EncodeHostCheckpoint(rat); }),
                "checkpoint-encode-rejects-invalid-rat-solution");
            rat = plugin.RatCheckpoint(SaveManager.SaveSlot.A); ratBytes = EncodeHostCheckpoint(rat);
            int answerOffset = 0;
            using (MemoryStream stream = new MemoryStream(ratBytes))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                reader.ReadBytes(16); reader.ReadBytes(16); reader.ReadInt64();
                reader.ReadByte(); reader.ReadUInt32(); reader.ReadInt32(); reader.ReadUInt32();
                reader.ReadBytes(16); reader.ReadUInt64(); reader.ReadInt64();
                reader.ReadInt32(); reader.ReadInt32(); reader.ReadInt32();
                int sceneLength = reader.ReadUInt16(); reader.ReadBytes(sceneLength);
                reader.ReadByte(); reader.ReadByte(); reader.ReadByte(); reader.ReadByte(); reader.ReadByte();
                answerOffset = (int)stream.Position;
            }
            byte[] truncated = new byte[answerOffset + 3]; Array.Copy(ratBytes, truncated, truncated.Length);
            Check(DecodeHostCheckpoint(truncated) == null, "checkpoint-decode-rejects-truncated-rat-solution");
            byte[] invalid = (byte[])ratBytes.Clone(); invalid[answerOffset + 1] = 3;
            Check(DecodeHostCheckpoint(invalid) == null, "checkpoint-decode-rejects-invalid-rat-solution");


            plugin = CreateFixture(root);
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.C;
            plugin.memoryFiles[plugin.RecoverySlotPath("client", SaveManager.SaveSlot.C)] =
                PackRecoveryFile(2, EncodeClientJournal(plugin.SavedJournal(SaveManager.SaveSlot.B)));
            plugin.RefreshRecoverySaveSlot();
            Check(plugin.availableClientJournal == null && plugin.recoveryError.Contains("原槽") && plugin.applications == 0,
                "client-file-mismatched-slot-rejected-before-admission");
            plugin.PrepareClientRecovery(plugin.manualPeer);
            plugin.clientRecoveryGate.RequireJournalRecovery();
            Check(!plugin.PrepareRecoveryForFloorLoad() && plugin.inventoryApplications == 0
                && plugin.pendingClientJournal == null, "mismatched-client-record-cannot-reach-inventory-preparation");
            plugin.checkpointHandoff.OfferCheckpoint(plugin.SavedCheckpoint(SaveManager.SaveSlot.A, SaveManager.SaveSlot.A, false));
            plugin.memoryFiles[plugin.hostCheckpointPath] = PackRecoveryFile(1, EncodeHostCheckpoint(plugin.availableHostCheckpoint));
            Check(!plugin.BeginHostContinuation() && plugin.hostCheckpointError.Contains("原槽") && plugin.applications == 0,
                "host-continue-mismatched-slot-rejected-before-assets-or-write");
            plugin.EndHostCheckpoint();
            Check(plugin.lastWritePath == plugin.RecoverySlotPath("host", SaveManager.SaveSlot.A)
                && DecodeHostCheckpoint(UnpackRecoveryFile(1, plugin.memoryFiles[plugin.lastWritePath])).ended,
                "ending-old-host-checkpoint-writes-its-original-slot");

            plugin = CreateFixture(root);
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.A;
            plugin.SeedCurrent(SaveManager.SaveSlot.A);
            plugin.RefreshRecoverySaveSlot();
            Check(plugin.BeginHostContinuation() && plugin.hostContinuationPending && plugin.applications == 1,
                "same-slot-host-continue-keeps-existing-continuation");

            plugin = CreateFixture(root);
            HostCheckpoint remote = plugin.SavedCheckpoint(SaveManager.SaveSlot.A, SaveManager.SaveSlot.B, true);
            plugin.currentFloorDescriptor = remote.floor;
            plugin.sessionEpoch = remote.epoch;
            plugin.clientHostResumeRequired = true;
            plugin.incomingCheckpoint = EncodeHostCheckpoint(remote);
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.B;
            plugin.HandleHostRestoreChunk(plugin.RestorePacket(remote));
            Check(plugin.clientHostCheckpoint != null && plugin.clientHostCheckpoint.players[0].nativeSaveSlot == SaveManager.SaveSlot.A
                && plugin.clientHostCheckpoint.players[1].nativeSaveSlot == SaveManager.SaveSlot.B,
                "host-a-client-b-is-legal-and-preserves-both-native-slots");
            plugin.checkpointHandoff.DiscardClientCheckpoint();
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.C;
            plugin.HandleHostRestoreChunk(plugin.RestorePacket(remote));
            Check(plugin.clientHostCheckpoint == null && plugin.recoveryError.Contains("B") && plugin.applications == 0,
                "client-c-rejects-authoritative-b-record-before-restore");
            plugin = CreateFixture(root);
            HostCheckpoint ratRemote = plugin.RatRemoteCheckpoint(SaveManager.SaveSlot.A, SaveManager.SaveSlot.B);
            plugin.currentFloorDescriptor = ratRemote.floor;
            plugin.sessionEpoch = ratRemote.epoch;
            plugin.clientHostResumeRequired = true;
            plugin.incomingCheckpoint = EncodeHostCheckpoint(ratRemote);
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.B;
            plugin.HandleHostRestoreChunk(plugin.RestorePacket(ratRemote));
            Check(plugin.clientHostCheckpoint != null && RatSolutionMatches(ratRemote.floor.ratSolution,
                plugin.clientHostCheckpoint.floor.ratSolution),
                "reconnect-checkpoint-restores-the-same-rat-solution");
            plugin.checkpointHandoff.DiscardClientCheckpoint();
            plugin.incomingCheckpoint = EncodeHostCheckpoint(ratRemote);
            plugin.currentFloorDescriptor = plugin.RatCheckpoint(SaveManager.SaveSlot.B).floor;
            plugin.currentFloorDescriptor.ratSolution[4] = 4;
            plugin.HandleHostRestoreChunk(plugin.RestorePacket(ratRemote));
            Check(plugin.clientHostCheckpoint == null && plugin.recoveryError.Contains("match"),
                "reconnect-checkpoint-rejects-a-different-rat-solution");
            plugin = CreateFixture(root);
            string recoveryRoot = Path.Combine(root, "fixture-config", "EtgMultiplayerRecovery");
            Directory.CreateDirectory(recoveryRoot);
            string oldHostPath = Path.Combine(recoveryRoot, "host-" + plugin.participantId.ToString("N") + ".bin");
            string oldClientPath = Path.Combine(recoveryRoot, "client-" + plugin.participantId.ToString("N") + ".bin");
            File.WriteAllBytes(oldHostPath, payload);
            File.WriteAllBytes(oldClientPath, payload);
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.C;
            plugin.InitializeRecovery();
            Check(plugin.availableHostCheckpoint == null && plugin.availableClientJournal == null
                && plugin.hostCheckpointError.Contains("不会自动迁移") && plugin.recoveryError.Contains("不会自动迁移"),
                "old-unscoped-paths-explain-no-migration-without-admission");
            Check(File.ReadAllBytes(oldHostPath).Length == payload.Length
                && File.ReadAllBytes(oldClientPath).Length == payload.Length && plugin.memoryFiles.Count == 0,
                "old-unscoped-fixture-files-are-not-rewritten-or-copied");
            Console.WriteLine("SAVE-SLOT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class RecoverySaveSlotTests
{
    public static int Main(string[] args) { return EtgMultiplayer.EtgMultiplayerPlugin.RunSaveSlotCases(args[0]); }
}
