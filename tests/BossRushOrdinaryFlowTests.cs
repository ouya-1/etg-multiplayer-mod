using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

public enum GungeonFlags { NONE, TEST }
public enum TrackedStats { TEST }
public enum TrackedMaximums { TEST }
public enum CharacterSpecificGungeonFlags { NONE, TEST }
public class GameStats
{
    public HashSet<CharacterSpecificGungeonFlags> m_flags = new HashSet<CharacterSpecificGungeonFlags>();
    private float value, maximum;
    public float GetStatValue(TrackedStats key) { return value; }
    public float GetMaximumValue(TrackedMaximums key) { return maximum; }
    public void SetStat(TrackedStats key, float next) { value = next; }
    public void SetMax(TrackedMaximums key, float next) { maximum = next; }
}
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public bool isTurboMode, rainbowRunToggled;
    public HashSet<GungeonFlags> m_flags = new HashSet<GungeonFlags>();
    public float GetPlayerStatValue(TrackedStats key) { return 7f; }
}
public class RunData { public bool SpawnAngryToadie; public int[] AgdInjectionRunCounts = new int[0]; }
public class MidGameStaticShopData
{
    public float MainShopkeepStealChance;
    public int MainShopkeepItemsStolen;
    public bool EmptyFutureShops, HasDroppedSerJunkan;
}
public static class BaseShopController
{
    public static MidGameStaticShopData GetStaticShopDataForMidGameSave() { return new MidGameStaticShopData(); }
    public static void LoadFromMidGameSave(MidGameStaticShopData data) { }
}
public static class SaveManager
{
    public enum SaveSlot { A, B, C, D }
    public static SaveSlot CurrentSaveSlot;
}
namespace UnityEngine
{
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
    public sealed class WaitForSeconds { public WaitForSeconds(float delay) { } }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RecoveryPickupRefs
        {
            public bool Stamped { get { return false; } }
            public static RecoveryPickupRefs WriteHeader(BinaryWriter writer) { return new RecoveryPickupRefs(); }
            public static RecoveryPickupRefs ReadHeader(BinaryReader reader) { return new RecoveryPickupRefs(); }
            public string ReadText(string text) { return text; }
        }
        private sealed class CrestRecoverySnapshot { public List<CrestOfferingFrame> transactions = new List<CrestOfferingFrame>(); }
        private sealed class CrestOfferingFrame { public uint epoch; public int floor; }
        private sealed class CheckpointPlayer
        {
            public Guid identity;
            public byte slot;
            public SaveManager.SaveSlot nativeSaveSlot;
            public TestInventory inventory = new TestInventory();
            public CrestRecoverySnapshot crest;
            public object shop;
            public readonly FixtureVitals vitals = new FixtureVitals();
        }
        private sealed class FixtureVitals { public string equipText; }
        private sealed class TestInventory { public byte character; }
        private sealed class PlayerRunStats { public byte character; public string cardItemsText; }
        private sealed class CoopLife
        {
            public Guid identity;
            public int deaths, revivedDeaths, reviveFloor;
            public bool downed;
        }
        private sealed class ShrineMeta
        {
            public static void Write(BinaryWriter writer, ShrineMeta meta) { writer.Write((byte)0); }
            public static ShrineMeta Read(BinaryReader reader)
            { RequireRecovery(reader.ReadByte() == 0, "fixture shrine tag"); return new ShrineMeta(); }
        }
        private sealed class CheckpointReceiver { public byte[] bytes; }
        private CheckpointReceiver clientHostReceiver;
        private HostCheckpoint clientHostCheckpoint;
        private Guid clientHostTransfer, hostId;
        private CheckpointNativeContext checkpointGenerationContext;
        private byte[] receivedCheckpoint;
        private int recoveryErrors;
        private sealed class CheckpointNativeRestore
        {
            public PlayerController player;
            public bool failed, completed, floorLoadStarted;
        }
        private CheckpointNativeRestore activeCheckpointNativeRestore, hostCheckpointNativeRestore, clientCheckpointNativeRestore;
        private readonly Dictionary<PlayerController, CheckpointNativeRestore> checkpointNativeRestores =
            new Dictionary<PlayerController, CheckpointNativeRestore>();
        private HostCheckpoint continuingHostCheckpoint;
        private bool hostContinuationPending, hostContinuationPrepared, hostSelectingCharacter, recoveryRuntimeEnabled = true;
        private bool clientHostResumePrepared, clientRecoveryCompletionActive;
        private int hostContinuationRestores, clientHostResumeRestores;
        private float hostCheckpointNoticeUntil;
        private bool SelectCheckpointCharacter(byte character) { return true; }
        private void ProtectForRecovery() { }
        private CheckpointNativeRestore BeginCheckpointNativeRestore(HostCheckpoint checkpoint, byte slot)
        {
            activeCheckpointNativeRestore = new CheckpointNativeRestore { player = GameManager.Instance.PrimaryPlayer };
            return activeCheckpointNativeRestore;
        }
        private void RestoreCheckpointPlayer(CheckpointPlayer player) { }
        private void RestoreNpcShopPersonal(PlayerController player, object shop) { }
        private void RestoreNpcShopCheckpointFloor() { }
        private void RequireCheckpointNativeRestore(CheckpointNativeRestore restore, bool nativeContext) { }
        private bool CheckpointNativeRestoreMatches(CheckpointNativeRestore restore, bool nativeContext)
        { return restore != null && !restore.failed; }
        private string FailCheckpointNativeRestore(CheckpointNativeRestore restore, Exception error)
        { if (restore != null) restore.failed = true; return error.Message; }
        private uint CheckpointLayoutHash() { return 1; }
        private void ReleaseCheckpointRecoveryProtection(CheckpointNativeRestore restore) { }
        private void ApplyResumeFloorEntryEffects(PlayerController player) { }
        private const int MaxRecoveryBytes = 16 * 1024 * 1024, StatsRecordSize = 36;
        private sealed class TestIncomeLedger { public ulong CommitSeq; public long TotalCommitted; }
        private TestIncomeLedger incomeLedger = new TestIncomeLedger();
        private Guid CurrentBranchId() { return participantId; }
        private byte[] CaptureHostNpcTrades() { if (assemblyFails) throw new InvalidDataException("assembly"); return new byte[0]; }
        private PlayerRunStats GetRunStats(int slot) { return new PlayerRunStats(); }
        private PlayerRunStats CloneRunStats(PlayerRunStats stats) { return stats; }
        private CoopLife GetCoopLife(int slot) { return new CoopLife(); }
        private ShrineMeta ShrineMetaForCheckpoint() { return new ShrineMeta(); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static void RequireRecovery(bool condition, string message)
        { if (!condition) throw new InvalidDataException(message); }
        private static void ValidateNpcTradeCheckpoint(HostCheckpoint checkpoint) { }
        private static void ValidateNpcCheckpoint(CheckpointPlayer player, uint epoch, int generation) { }
        private static byte[] EncodeCheckpointPlayer(CheckpointPlayer player, RecoveryPickupRefs refs = null)
        {
            byte[] bytes = new byte[18]; Array.Copy(player.identity.ToByteArray(), bytes, 16);
            bytes[16] = player.slot; bytes[17] = (byte)player.nativeSaveSlot; return bytes;
        }
        private static CheckpointPlayer DecodeCheckpointPlayer(byte[] bytes, RecoveryPickupRefs refs = null)
        { return new CheckpointPlayer { identity = ReadParticipantId(bytes, 0), slot = bytes[16], nativeSaveSlot = (SaveManager.SaveSlot)bytes[17] }; }
        private void WriteRunStatsRecord(byte[] bytes, int offset, int slot, PlayerRunStats stats) { bytes[offset] = (byte)slot; }
        private string WriteRecoveryStatsRecord(byte[] bytes, int offset, int slot, PlayerRunStats stats, RecoveryPickupRefs refs)
        { WriteRunStatsRecord(bytes, offset, slot, stats); return stats.cardItemsText; }
        private static PlayerRunStats ReadRecoveryStatsRecord(byte[] bytes, int offset, RecoveryPickupRefs refs)
        { return ReadRunStatsRecord(bytes, offset); }
        private static void ApplyCardItemsText(PlayerRunStats stats, string text) { stats.cardItemsText = text; }
        private static void WriteNpcTradeJournal(BinaryWriter writer, byte[] bytes, RecoveryPickupRefs refs)
        {
            if (bytes != null && bytes.Length != 0) throw new InvalidDataException("Fixture expects an empty NPC journal.");
            writer.Write(0);
        }
        private static byte[] ReadNpcTradeJournal(BinaryReader reader, RecoveryPickupRefs refs)
        {
            RequireRecovery(reader.ReadInt32() == 0, "Fixture expects an empty NPC journal.");
            return new byte[0];
        }
        private static PlayerRunStats ReadRunStatsRecord(byte[] bytes, int offset)
        { return bytes[offset] <= MaxPeers ? new PlayerRunStats() : null; }
        private static class NpcTradeCodec
        {
            public static void WriteJournal(BinaryWriter writer, byte[] bytes) { writer.Write(bytes.Length); writer.Write(bytes); }
            public static byte[] ReadJournal(BinaryReader reader) { return ReadCheckpointBytes(reader, reader.ReadInt32()); }
        }
        private static Guid ReadParticipantId(byte[] bytes, int offset)
        { byte[] value = new byte[16]; Array.Copy(bytes, offset, value, 0, 16); return new Guid(value); }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? hostId : participantId; }
        private bool ReceiveCheckpointChunk(ref CheckpointReceiver receiver, byte[] packet)
        { receiver = new CheckpointReceiver { bytes = receivedCheckpoint }; return true; }
        private void SetRecoveryError(string message) { recoveryErrors++; }
        private static bool RatSolutionMatches(byte[] left, byte[] right) { return left.SequenceEqual(right); }

        private static void InstallOrdinaryLevels()
        {
            GameManager manager = GameManager.Instance;
            string[] scenes = { "tt_foyer", "tt_castle", "tt5", "tt_mines", "tt_catacombs", "tt_forge", "tt_bullethell" };
            string[] prefabs = { "Base_Foyer", "Base_Castle", "Base_Gungeon", "Base_Mines", "Base_Catacombs", "Base_Forge", "Base_BulletHell" };
            for (int index = 0; index < scenes.Length; index++)
                manager.dungeonFloors.Add(new GameLevelDefinition { dungeonSceneName = scenes[index], dungeonPrefabPath = prefabs[index] });
            manager.customFloors.Add(new GameLevelDefinition { dungeonSceneName = "tt_sewer", dungeonPrefabPath = "Base_Sewer" });
            manager.customFloors.Add(new GameLevelDefinition { dungeonSceneName = "fs_pilot", dungeonPrefabPath = "FinalScenario_Pilot" });
        }

        private static void CheckOrdinaryRush()
        {
            foreach (byte mode in new byte[] { 4, 5 })
            {
                Fresh(); InstallOrdinaryLevels();
                GameManager manager = GameManager.Instance;
                GameManager.GameMode nativeMode = mode == 4 ? GameManager.GameMode.BOSSRUSH : GameManager.GameMode.SUPERBOSSRUSH;
                manager.CurrentGameMode = nativeMode; manager.SetNextLevelIndex(2);
                Instance.hostFloorCounter = 1;
                FloorDescriptor next = Instance.DescribeNativeDestination(null, true);
                Check(next.bossRushMode == mode && next.scene == "tt5" && next.nextIndex == 3,
                    "ordinary Rush descriptor preserves mode and mainline cursor");
                manager.LoadNextLevel();
                Check(manager.CurrentGameMode == nativeMode && manager.calledScene == "tt5" && manager.calledFlow == null
                    && manager.nextIndex == 3 && NativeFloorReady(next), "host ordinary Next preserves Rush readiness");
                byte[] packet = BuildFloorDescriptor(next);
                Instance.IsClient = true;
                Instance.DispatchFixtureFloorDescriptor(packet);
                Check(Instance.currentFloorDescriptor != null && Instance.currentFloorDescriptor.bossRushMode == mode
                    && packet[27] == mode, "ordinary Rush descriptor codec");
                manager.CurrentGameMode = GameManager.GameMode.NORMAL; manager.SetNextLevelIndex(0);
                manager.calls = 0;
                InvokeNativeFloorDestination(Instance.currentFloorDescriptor);
                Check(manager.CurrentGameMode == nativeMode && manager.calls == 1 && manager.calledFlow == null
                    && manager.calledScene == "tt5" && manager.nextIndex == 3 && NativeFloorReady(next),
                    "ordinary Rush follow installs mode loader and cursor");
                manager.SetNextLevelIndex(4);
                Check(!NativeFloorReady(next), "ordinary Rush wrong cursor not ready");
                manager.SetNextLevelIndex(3); manager.CurrentGameMode = nativeMode == GameManager.GameMode.BOSSRUSH
                    ? GameManager.GameMode.SUPERBOSSRUSH : GameManager.GameMode.BOSSRUSH;
                Check(!NativeFloorReady(next), "ordinary Rush exact native mode required");
                manager.CurrentGameMode = nativeMode;
                manager.PrimaryPlayer.inputReady = false;
                Check(!NativeFloorReady(next) && FloorAlreadyStandsHere(next), "ordinary Rush input lock preserved");
                manager.PrimaryPlayer.inputReady = true;
                manager.DelayedLoadBossrushFloor(0.5f);
                Check(manager.CurrentGameMode == nativeMode && manager.nextIndex == 4
                    && manager.calledFlow == (mode == 4 ? "Bossrush_03_Mines" : "Bossrush_02_Gungeon"),
                    "natural Rush exit keeps specialized dispatcher and actual cursor");

                foreach (string scene in new[] { "tt_sewer", "fs_pilot", "tt_bullethell" })
                {
                    manager.SetNextLevelIndex(6); manager.CurrentGameMode = nativeMode;
                    GameManager.IsCoopPast = false; GameManager.IsGunslingerPast = scene == "tt_bullethell";
                    Instance.pendingArkReset = scene == "fs_pilot" ? (byte)1 : scene == "tt_bullethell" ? (byte)2 : (byte)0;
                    FloorDescriptor custom = Instance.DescribeNativeDestination(scene, false);
                    Check(custom.bossRushMode == mode && ValidPastRoute(custom) && FloorDestinationAvailable(custom, manager),
                        "ordinary Rush custom and Past route accepted");
                    manager.SetNextLevelIndex(0);
                    InvokeNativeFloorDestination(custom);
                    Check(manager.CurrentGameMode == nativeMode && manager.nextIndex == custom.nextIndex
                        && manager.calledFlow == null && NativeFloorReady(custom), "ordinary Rush custom and Past cursor restored");
                    if (scene == "fs_pilot")
                    {
                        manager.SetNextLevelIndex(5);
                        Check(NativeFloorReady(custom), "ordinary Rush Past retains existing cursor exception");
                    }
                    custom.shortcutFloor = 1;
                    Check(!ValidShortcutRoute(custom), "ordinary Rush cannot inherit Shortcut");
                }
                GameManager.IsGunslingerPast = false; Instance.pendingArkReset = 0;
                manager.CurrentGameMode = nativeMode; manager.SetNextLevelIndex(1);
                Instance.IsClient = false;
                Instance.teamCloneSlot = 1; Instance.checkpointIntercept = true;
                CloneDelayedNextLevel(manager, 0.5f);
                Check(Instance.captured != null && Instance.captured.bossRushMode == (mode == 4 ? (byte)4 : (byte)3)
                    && Instance.captured.cloneSlot == 1 && Instance.captured.nextIndex == 2,
                    "Clone preserves existing ordinary versus Super specialized branch");
                Instance.IsClient = true; int calls = manager.calls;
                CloneSetNextLevelIndex(manager, 4); CloneDelayedNextLevel(manager, 0.5f);
                Check(manager.nextIndex == 1 && manager.calls == calls, "Clone client does not independently load");
            }
        }

        private static void PrepareCheckpointPlayers(HostCheckpointBarrier barrier)
        {
            Instance.participantId = Guid.NewGuid();
            for (byte slot = 0; slot <= 1; slot++)
                barrier.players.Add(slot, new CheckpointPlayer { identity = Instance.participantId, slot = slot });
            barrier.players[1].identity = Guid.NewGuid();
        }

        private static void CheckOrdinaryCheckpoints()
        {
            foreach (byte mode in new byte[] { 4, 5 })
                foreach (bool captured in new[] { false, true })
                {
                    Fresh(); InstallOrdinaryLevels();
                    GameManager manager = GameManager.Instance;
                    manager.CurrentGameMode = mode == 4 ? GameManager.GameMode.BOSSRUSH : GameManager.GameMode.SUPERBOSSRUSH;
                    manager.SetNextLevelIndex(2); Instance.hostFloorCounter = 1;
                    FloorDescriptor floor = Instance.DescribeNativeDestination(null, true);
                    HostCheckpointBarrier barrier = new HostCheckpointBarrier { id = Guid.NewGuid(), floor = floor, next = true };
                    PrepareCheckpointPlayers(barrier); Instance.hostCheckpointBarrier = barrier;
                    Instance.CompleteCheckpointBarrier(captured);
                    Check(manager.calledFlow == null && manager.calledScene == "tt5" && manager.nextIndex == 3
                        && (byte)manager.CurrentGameMode == mode - 2 && NativeFloorReady(floor),
                        "ordinary Rush checkpoint completion preserves loader and cursor");
                    if (!captured) continue;
                    Instance.pendingHostCheckpoint.layout = 1;
                    HostCheckpoint checkpoint = DecodeHostCheckpoint(EncodeHostCheckpoint(Instance.pendingHostCheckpoint));
                    byte[] recoveryFile = PackRecoveryFile(1, EncodeHostCheckpoint(checkpoint));
                    checkpoint = DecodeHostCheckpoint(UnpackRecoveryFile(1, recoveryFile));
                    Check(checkpoint != null && checkpoint.floor.bossRushMode == mode && checkpoint.floor.nextIndex == 3
                        && checkpoint.native.mode == mode - 2 && checkpoint.players.Count == 2,
                        "ordinary Rush real checkpoint codec preserves mode and cursor");
                    checkpoint.native.mode = (int)GameManager.GameMode.NORMAL;
                    Instance.continuingHostCheckpoint = checkpoint; Instance.hostContinuationPending = true;
                    Instance.currentFloorDescriptor = checkpoint.floor;
                    manager.CurrentGameMode = GameManager.GameMode.NORMAL; manager.SetNextLevelIndex(0);
                    Instance.TickHostContinuation();
                    Check(Instance.hostContinuationPrepared && (byte)manager.CurrentGameMode == mode - 2
                        && manager.nextIndex == 3 && manager.calledFlow == null && NativeFloorReady(checkpoint.floor),
                        "ordinary Rush real host continuation restores loader and cursor");
                    Instance.TickHostContinuation();
                    Check(!Instance.hostContinuationPending && Instance.hostContinuationRestores == 1,
                        "ordinary Rush host continuation completes original readiness gate");
                    Instance.IsClient = true; Instance.mySlot = 1; Instance.participantId = checkpoint.players[1].identity;
                    Instance.currentFloorDescriptor = floor; Instance.sessionEpoch = floor.epoch; Instance.myFloor = floor.generation;
                    Instance.hostId = checkpoint.host;
                    Instance.receivedCheckpoint = EncodeHostCheckpoint(checkpoint); Instance.clientHostResumeRequired = true;
                    byte[] packet = new byte[32]; Array.Copy(BitConverter.GetBytes(floor.epoch), 0, packet, 8, 4);
                    Array.Copy(BitConverter.GetBytes(floor.generation), 0, packet, 12, 4);
                    Array.Copy(checkpoint.id.ToByteArray(), 0, packet, 16, 16);
                    Instance.HandleHostRestoreChunk(packet);
                    Check(Instance.clientHostCheckpoint != null && Instance.recoveryErrors == 0,
                        "ordinary Rush matching host restore header accepted");
                    manager.CurrentGameMode = GameManager.GameMode.NORMAL; manager.SetNextLevelIndex(0);
                    Check(Instance.PrepareHostContinuationForFloorLoad(true), "ordinary Rush client prepares native context before load");
                    InvokeNativeFloorDestination(checkpoint.floor);
                    Check((byte)manager.CurrentGameMode == mode - 2 && manager.nextIndex == 3
                        && manager.calledFlow == null && NativeFloorReady(checkpoint.floor),
                        "ordinary Rush checkpoint restoration installs true native context and loader");
                    Instance.clientHostCheckpoint = null; Instance.clientHostTransfer = Guid.Empty;
                    checkpoint.floor = Floor(mode == 4 ? (byte)5 : (byte)4, 3, "tt5");
                    checkpoint.floor.seed = floor.seed;
                    Instance.receivedCheckpoint = EncodeHostCheckpoint(checkpoint);
                    Instance.HandleHostRestoreChunk(packet);
                    Check(Instance.clientHostCheckpoint == null && Instance.recoveryErrors == 1,
                        "ordinary Rush same scene different loader mode rejected");
                    Instance.clientHostTransfer = Guid.Empty; checkpoint.floor = Floor(mode, 4, "tt5");
                    checkpoint.floor.seed = floor.seed;
                    Instance.receivedCheckpoint = EncodeHostCheckpoint(checkpoint);
                    Instance.HandleHostRestoreChunk(packet);
                    Check(Instance.clientHostCheckpoint == null && Instance.recoveryErrors == 2,
                        "ordinary Rush same scene different checkpoint cursor rejected");
                    checkpoint.floor = Floor(6, 3, "tt5");
                    bool rejected = false;
                    try { EncodeHostCheckpoint(checkpoint); } catch (InvalidDataException) { rejected = true; }
                    Check(rejected, "ordinary Rush checkpoint unknown mode rejected");
                }
            foreach (byte mode in new byte[] { 4, 5 })
            {
                Fresh(); InstallOrdinaryLevels();
                GameManager manager = GameManager.Instance;
                manager.CurrentGameMode = mode == 4 ? GameManager.GameMode.BOSSRUSH : GameManager.GameMode.SUPERBOSSRUSH;
                manager.SetNextLevelIndex(2); manager.InjectedLevelName = "tt_sewer";
                manager.InjectedFlowPath = "Existing_Injected_Flow";
                FloorDescriptor floor = Instance.DescribeNativeDestination(null, true);
                HostCheckpointBarrier barrier = new HostCheckpointBarrier { id = Guid.NewGuid(), floor = floor, next = true };
                PrepareCheckpointPlayers(barrier); Instance.hostCheckpointBarrier = barrier;
                Instance.CompleteCheckpointBarrier(true);
                Check(manager.calledScene == "tt_sewer" && manager.calledFlow == "Existing_Injected_Flow"
                    && string.IsNullOrEmpty(manager.InjectedLevelName) && manager.InjectedFlowPath == null
                    && manager.nextIndex == 2 && (byte)manager.CurrentGameMode == mode - 2,
                    "ordinary checkpoint continues original injected Next semantics");
                HostCheckpoint checkpoint = DecodeHostCheckpoint(EncodeHostCheckpoint(Instance.pendingHostCheckpoint));
                manager.SetNextLevelIndex(0); Instance.ApplyCheckpointNativeContext(checkpoint.native);
                InvokeNativeFloorDestination(checkpoint.floor);
                Check(manager.nextIndex == 2 && manager.calledFlow == "Existing_Injected_Flow"
                    && manager.calledScene == "tt_sewer" && NativeFloorReady(checkpoint.floor),
                    "ordinary checkpoint restores existing injected flow context");
            }
        }

        private static void CheckNativeLoaderIl(string assemblyPath)
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath))
            {
                TypeDefinition item = assembly.MainModule.GetType("TeleporterPrototypeItem");
                MethodDefinition effect = item.Methods.Single(method => method.Name == "DoEffect");
                MethodReference[] calls = effect.Body.Instructions.Where(instruction => instruction.OpCode.Code == Code.Call
                    || instruction.OpCode.Code == Code.Callvirt).Select(instruction => instruction.Operand as MethodReference)
                    .Where(method => method != null).ToArray();
                Check(calls.Any(method => method.DeclaringType.Name == "GameManager" && method.Name == "DelayedLoadNextLevel")
                    && !calls.Any(method => method.Name == "DelayedLoadBossrushFloor"), "original prototype IL keeps ordinary Next loader");
            }
        }

        private static void CheckOrdinaryPastCheckpoints()
        {
            foreach (byte mode in new byte[] { 0, 4, 5 })
                foreach (string scene in new[] { "fs_pilot", "tt_bullethell" })
                {
                    Fresh(); InstallOrdinaryLevels();
                    GameManager manager = GameManager.Instance;
                    manager.CurrentGameMode = mode == 4 ? GameManager.GameMode.BOSSRUSH
                        : mode == 5 ? GameManager.GameMode.SUPERBOSSRUSH : GameManager.GameMode.NORMAL;
                    manager.SetNextLevelIndex(6);
                    GameManager.IsGunslingerPast = scene == "tt_bullethell";
                    Instance.pendingArkReset = scene == "fs_pilot" ? (byte)1 : (byte)2;
                    FloorDescriptor floor = Instance.DescribeNativeDestination(scene, false);
                    HostCheckpointBarrier barrier = new HostCheckpointBarrier { id = Guid.NewGuid(), floor = floor, custom = scene };
                    PrepareCheckpointPlayers(barrier);
                    HostCheckpoint checkpoint = DecodeHostCheckpoint(EncodeHostCheckpoint(Instance.AssembleHostCheckpoint(barrier)));
                    Check(checkpoint != null && checkpoint.floor.bossRushMode == mode && checkpoint.floor.arkReset == floor.arkReset
                        && checkpoint.floor.pastMode == floor.pastMode && checkpoint.floor.nextIndex == floor.nextIndex,
                        "ordinary loader Past checkpoint preserves existing reset and mode");
                    Instance.ApplyCheckpointNativeContext(checkpoint.native);
                    InvokeNativeFloorDestination(checkpoint.floor);
                    Check(manager.calledScene == scene && manager.calledFlow == null && NativeFloorReady(checkpoint.floor),
                        "ordinary loader Past checkpoint restores correct native destination");
                    floor.bossRushMode = 2;
                    Check(!ValidPastRoute(floor), "specialized Rush cannot inherit ordinary Ark reset");
                    floor.bossRushMode = mode; floor.arkReset = 3;
                    Check(!ValidPastRoute(floor), "ordinary loader invalid Ark reset remains rejected");
                }
            Fresh(); InstallOrdinaryLevels();
            FloorDescriptor shortcut = Floor(0, 3, "tt5"); shortcut.shortcutFloor = 1; shortcut.firstShortcutFloor = true;
            InvokeNativeFloorDestination(shortcut);
            Check(GameManager.Instance.CurrentGameMode == GameManager.GameMode.SHORTCUT
                && GameManager.Instance.LastShortcutFloorLoaded == 1 && GameManager.Instance.IsLoadingFirstShortcutFloor
                && NativeFloorReady(shortcut), "zero mode retains Shortcut and first-floor semantics");
            FloorDescriptor ordinary = Floor(4, 3, "tt5");
            InvokeNativeFloorDestination(ordinary);
            Check(GameManager.Instance.CurrentGameMode == GameManager.GameMode.BOSSRUSH
                && GameManager.Instance.LastShortcutFloorLoaded == 0 && !GameManager.Instance.IsLoadingFirstShortcutFloor,
                "ordinary Rush does not inherit Shortcut first-floor inputs");
        }
    }
}
