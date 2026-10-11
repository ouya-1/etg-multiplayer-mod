using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

// OFFLINE BOUNDARY FIXTURE, NOT NATIVE EXECUTION.
// The runner compiles verbatim product methods for admission/loading/layout/trace/chunks/input.
// Native scene/coroutine/player services, transport, checkpoint restore, and decoded-layout
// application are explicit seams; this file does not duplicate the floor decision algorithm.
namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { } }
    public class HarmonyMethod { public HarmonyMethod(MethodInfo method) { } }
    public static class AccessTools { public static MethodInfo Method(Type t, string n) { return t.GetMethod(n); } }
}
namespace UnityEngine
{
    public struct Vector3 { public static Vector3 zero { get { return new Vector3(); } } }
    public static class Time { public static float unscaledTime, realtimeSinceStartup, timeScale = 1f; public static int frameCount; }
    public static class Mathf { public static float Max(float a, float b) { return Math.Max(a, b); } }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene { public string name; }
    public static class SceneManager
    {
        public static Scene GetActiveScene() { return new Scene { name = "Foyer" }; }
        public static void LoadScene(string scene) { }
    }
}
namespace Dungeonator
{
    public class RoomHandler { public string GetRoomName() { return "boundary-room"; } }
    public class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class Dungeon { public static bool IsGenerating; public DungeonData data = new DungeonData(); }
}
public enum PlayerInputState { AllInput, FoyerInputOnly, NoInput }
public class PlayerController
{
    public object specRigidbody = new object();
    public bool IsFalling, NativeInputBlocked;
    public string characterIdentity = "Pilot";
    public Dungeonator.RoomHandler CurrentRoom;
    public readonly HashSet<string> Locks = new HashSet<string>();
    public PlayerInputState CurrentInputState { get { return NativeInputBlocked || Locks.Count > 0 ? PlayerInputState.NoInput : PlayerInputState.AllInput; } }
    public void SetInputOverride(string key) { Locks.Add(key); }
    public void ClearInputOverride(string key) { Locks.Remove(key); }
}
public class DungeonFlowLevelEntry { public bool forceUseIfAvailable; public string flowPath; }
public class GameLevelDefinition
{
    public string dungeonSceneName, dungeonPrefabPath;
    public List<DungeonFlowLevelEntry> flowEntries = new List<DungeonFlowLevelEntry>();
}
public partial class GameManager
{
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool SKIP_FOYER;
    public List<GameLevelDefinition> dungeonFloors = new List<GameLevelDefinition>();
    public List<GameLevelDefinition> customFloors = new List<GameLevelDefinition>();
    private int nextLevelIndex;
    private bool m_loadingLevel;
    public bool IsLoadingLevel { get { return m_loadingLevel; } set { m_loadingLevel = value; } }
    public bool IsFoyer, ThrowNextLoad;
    public PlayerController PrimaryPlayer = new PlayerController();
    public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    public string InjectedLevelName;
    public GameMode CurrentGameMode;
    public GameLevelDefinition last, queued;
    public int nativeLoads, localSaveReads, localPrerequisiteEvaluations;
    public void SetNextLevelIndex(int index) { nextLevelIndex = index; }
    public int ReadNext() { return nextLevelIndex; }
    public GameLevelDefinition GetLastLoadedLevelDefinition() { return last; }
    private object LoadNextLevelAsync_CR(GameLevelDefinition definition) { return definition; }
    private object LoadLevelByIndex(int index) { return dungeonFloors[index]; }
    private void StartCoroutine(object request)
    {
        if (ThrowNextLoad) { ThrowNextLoad = false; IsLoadingLevel = false; throw new InvalidOperationException("native boundary load fault"); }
        nativeLoads++; queued = request as GameLevelDefinition; IsLoadingLevel = true;
    }
    private void ClearPerLevelData() { }
    private void FlushAudio() { }
    private void LoadMainMenu() { IsLoadingLevel = false; }
    public void LoadCustomFlowForDebug(string flow, string prefab, string scene)
    {
        var definition = new GameLevelDefinition { dungeonSceneName = scene, dungeonPrefabPath = prefab };
        definition.flowEntries.Add(new DungeonFlowLevelEntry { flowPath = flow, forceUseIfAvailable = true });
        StartCoroutine(definition);
    }
    public void FinishLoad()
    {
        last = queued; queued = null; IsLoadingLevel = false; IsFoyer = false;
        PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
        Dungeon.data.rooms.Clear(); Dungeon.data.rooms.Add(PrimaryPlayer.CurrentRoom);
    }
}
namespace EtgMultiplayer
{
    internal static class WireSessionKey { internal static string ShortId(Guid id) { return id.ToString("N").Substring(0, 8); } }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte MsgRoomSeal = 1, MsgLobbyGameplayBegin = 0xAA, MsgGenAuthority = 0xAE;
        private const int MaxPeers = 3, GenAuthorityHeaderSize = 56, GenAuthorityChunkBytes = 1100;
        private const float PeerTimeout = 15f, GenAuthorityWaitSeconds = 90f;
        private const string RecoveryInput = "etgm-reconnect", DungeonLayoutKey = "DL:1";
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true, hosting, followingHostLoad, nextFloorRestartsRun;
        private uint sessionEpoch = 42;
        private int myFloor, hostFloorCounter, hostSeed = 123, sessionSeedCache, lastFollowedFloor;
        private byte mySlot = 1;
        private float followLoadTimer;
        private bool pendingStartSeen, clientHostResumeRequired, clientHostResumePrepared, clientRecoveryRequired;
        private bool generationAssemblyOpen, pendingFoyerRestart;
        private object pendingClientJournal;
#if RECOVERY_FLOOR_INTEGRATION
        // Namespace identity is an explicit boundary here, covered by the coordinator's
        // separate RecoveryReadiness tests. This probe targets only native floor admission.
        private sealed class RecoveryBaseline { }
        private bool RecoveryNamespaceMatches(RecoveryBaseline baseline) { return true; }
        private float sinceLastRx;
#endif
        private string linkError;
        private Guid wireSessionId = new Guid("00112233-4455-6677-8899-aabbccddeeff");
        private PlayerController recoveryProtectedPlayer;
        private struct PeerHandle { public int id; }
        private class Peer
        {
            public int assignedSlot, loadedFloor, layoutFloor, layoutJudgedFloor;
            public float lastRx;
            public bool recoveryRequired;
            public uint layoutHash;
        }
        private PeerHandle manualPeer = new PeerHandle { id = 0 };
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private class Config { public bool Value; }
        private Config cfgAllowLayoutMismatch;
        private int localLayoutFloor = -1, layoutMismatchFloor = -1;
        private uint localLayoutEpoch, localLayoutHash;
        private string layoutNoticeText;
        private float layoutNoticeUntil, layoutRestartAt = -1f;
        private long layoutMismatches;
        private readonly Dictionary<string, string> clientGenAuthority = new Dictionary<string, string>();
        private int clientGenAuthFloor = -1, clientGenAuthReceived, clientGenAuthorityWaitStartFloor = -1;
        private uint clientGenAuthEpoch;
        private bool clientGenAuthComplete;
        private byte[] clientGenAuthBytes, clientGenAuthDigest;
        private bool[] clientGenAuthChunks;
        private float clientGenAuthFirstChunkAt = -1f, clientGenAuthorityWaitStartAt;
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private uint fixtureLayoutHash = 0x12345678;
        private bool fixtureContinuationReady = true, fixtureRecoveryReady = true, fixtureCheckpoint;
        private bool lastContinuationNativeLoad;
        private int clearEnemies, preparedFloors, continuationPrepares, recoveryPrepares, seedInitializations, layoutReads, snapshotApplies;
        private int broadcasts, foyerReturns, menuReturns, roomSeals, checkpointBegins, afterLoad;
        private static int DerivedSeed(int seed, int floor) { return seed + floor; }
        private void InitializeSeed(int seed) { sessionSeedCache = seed; seedInitializations++; }
        private void PrepareCoopFloorLoad(int floor) { preparedFloors++; }
        private void ClearEnemies() { clearEnemies++; }
        private void BroadcastSessionState() { broadcasts++; }
        private int CountAssigned() { return peers.Count; }
        private void LogBoth(string message) { logs.Add(message); }
        private void BeginBlankFloorNamespace(int oldFloor, int floor) { }
        private void ReleaseClientCheckpoint() { }
        private void ResetClientRecoveryForEpoch(uint epoch) { clientHostResumeRequired = clientHostResumePrepared = clientRecoveryRequired = false; }
        private void ResetRemotePoseState(string cause) { }
        private void ResetCombatSession() { }
        private void InvalidateRemoteFloorPosition() { }
        private void ClearNativeGenerationTrace() { }
        private string NativeGenerationTraceSummary() { return "fixture-native-services"; }
        private void CancelCheckpointTransactions() { }
        private void ClearGenAuthority()
        {
            clientGenAuthority.Clear(); clientGenAuthComplete = false; clientGenAuthFloor = -1; clientGenAuthEpoch = 0;
            clientGenAuthBytes = clientGenAuthDigest = null; clientGenAuthChunks = null; clientGenAuthReceived = 0;
            clientGenAuthFirstChunkAt = -1f; clientGenAuthorityWaitStartFloor = -1; clientGenAuthorityWaitStartAt = 0;
        }
        private bool PrepareHostContinuationForFloorLoad(bool reload)
        {
            continuationPrepares++;
            lastContinuationNativeLoad = reload;
            if (fixtureContinuationReady && clientHostResumeRequired) clientHostResumePrepared = true;
            return fixtureContinuationReady;
        }
        private bool PrepareRecoveryForFloorLoad() { recoveryPrepares++; return fixtureRecoveryReady; }
        private void InvokeNativeCoopRestart(FloorDescriptor floor) { InvokeNativeFloorDestination(floor); }
        private void OnAfterLoadNextLevel() { afterLoad++; }
        private bool TryBeginHostCheckpoint(FloorDescriptor floor, bool next, string custom) { checkpointBegins++; return fixtureCheckpoint; }
        private void HandleRoomSeal(byte[] packet) { roomSeals++; }
        private uint CheckpointLayoutHash() { layoutReads++; return fixtureLayoutHash; }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void BroadcastPacket(byte[] packet) { sent.Add(packet); }
        private static byte[] BuildPacket(byte type, byte slot, Vector3 pos, byte flags = 0)
        {
            byte[] packet = new byte[24]; BitConverter.GetBytes(Magic).CopyTo(packet, 0);
            packet[4] = type; packet[5] = slot; packet[6] = flags; return packet;
        }
        private void LeaveMultiplayerToMainMenu()
        {
            menuReturns++;
#if FLOOR_DEADLINE_PROBE
            if (fixtureLeaveResets) { ResetFloorDescriptors(); sessionStarted = false; }
#endif
        }
        private void RestartToFoyer() { foyerReturns++; }
        private byte ConnectedLobbyMembers()
        {
            byte members = 1; foreach (Peer peer in peers.Values) if (peer.assignedSlot > 0) members |= (byte)(1 << peer.assignedSlot);
            return members;
        }
        private static string MenuText(string english, string chinese) { return english; }
        private void ApplyHostGenAuthoritySnapshot(int floor, uint epoch, string encoded)
        {
            // Explicit decoded-layout application seam; reassembly/digest above is real product code.
            snapshotApplies++; clientGenAuthority[DungeonLayoutKey] = encoded;
        }
        private static GameLevelDefinition Definition(string scene, string prefab)
        {
            return new GameLevelDefinition { dungeonSceneName = scene, dungeonPrefabPath = prefab };
        }
        private static GameManager World()
        {
            GameManager gm = new GameManager(); GameManager.Instance = gm; GameManager.SKIP_FOYER = false;
            Dungeonator.Dungeon.IsGenerating = false;
            string[] scenes = { "Foyer", "tt_castle", "tt5", "tt_mines", "tt_catacombs", "tt_forge", "tt_bullethell" };
            string[] prefabs = { "", "Base_Castle", "Base_Gungeon", "Base_Mines", "Base_Catacombs", "Base_Forge", "Base_BulletHell" };
            for (int i = 0; i < scenes.Length; i++) gm.dungeonFloors.Add(Definition(scenes[i], prefabs[i]));
            gm.customFloors.Add(Definition("tt_sewer", "Base_Sewer"));
            gm.customFloors.Add(Definition("tt_cathedral", "Base_Cathedral"));
            gm.customFloors.Add(Definition("tt_tutorial", "Base_Tutorial"));
            foreach (string past in PastSceneNames) gm.customFloors.Add(Definition(past, "Final_" + past));
            gm.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler(); gm.Dungeon.data.rooms.Add(gm.PrimaryPlayer.CurrentRoom);
            gm.last = gm.dungeonFloors[1]; gm.SetNextLevelIndex(2); return gm;
        }
        private static EtgMultiplayerPlugin New(bool host = false)
        {
            World(); Time.unscaledTime = Time.realtimeSinceStartup = 0; Time.frameCount = 0;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = !host, hosting = host }; Instance = p; return p;
        }
        private static FloorDescriptor D(int floor = 2, string scene = "tt5", int next = 3, uint epoch = 42)
        {
            return new FloorDescriptor { epoch = epoch, generation = floor, seed = 123 + floor, nextIndex = next, scene = scene };
        }
        private void Snapshot(int floor)
        {
            clientGenAuthFloor = floor; clientGenAuthEpoch = sessionEpoch; clientGenAuthComplete = true;
            clientGenAuthority[DungeonLayoutKey] = "fixture-host-layout";
        }
        private void Stand(FloorDescriptor floor)
        {
            GameManager gm = GameManager.Instance; gm.IsLoadingLevel = false; gm.IsFoyer = false;
            gm.last = gm.GetLevelDefinitionFromName(floor.scene); gm.SetNextLevelIndex(floor.nextIndex);
            gm.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler(); gm.Dungeon.data.rooms.Clear(); gm.Dungeon.data.rooms.Add(gm.PrimaryPlayer.CurrentRoom);
            if (floor.bossRushMode != 0)
            {
                string flow, prefab; BossRushRoutes.TryResolve(floor.bossRushMode, floor.nextIndex, floor.scene, out flow, out prefab);
                gm.CurrentGameMode = (GameManager.GameMode)floor.bossRushMode;
                gm.last.flowEntries.Add(new DungeonFlowLevelEntry { flowPath = flow, forceUseIfAvailable = true });
            }
        }
        private void Accept(FloorDescriptor floor) { AcceptFloorDescriptor(BuildFloorDescriptor(floor)); }
        private Peer AddPeer(int slot)
        {
            Peer peer = new Peer { assignedSlot = slot }; peers[new PeerHandle { id = slot }] = peer; return peer;
        }
        private byte[] Ready(int slot, uint hash, byte begin = 0)
        {
            byte[] packet = BuildPacket(MsgFloorReady, (byte)slot, Vector3.zero, begin);
            BitConverter.GetBytes(sessionEpoch).CopyTo(packet, 8); BitConverter.GetBytes(hostFloorCounter).CopyTo(packet, 12);
            BitConverter.GetBytes(hash).CopyTo(packet, 16); return packet;
        }
        private byte[] Chunk(byte[] body, int offset, uint epoch, int floor, byte[] digest = null)
        {
            int count = Math.Min(GenAuthorityChunkBytes, body.Length - offset);
            byte[] packet = new byte[GenAuthorityHeaderSize + count]; BitConverter.GetBytes(Magic).CopyTo(packet, 0);
            packet[4] = MsgGenAuthority; packet[7] = ProtocolRevision;
            BitConverter.GetBytes(floor).CopyTo(packet, 8); BitConverter.GetBytes(epoch).CopyTo(packet, 12);
            BitConverter.GetBytes(body.Length).CopyTo(packet, 16); BitConverter.GetBytes(offset).CopyTo(packet, 20);
            (digest ?? ComputeGenAuthSha256(body)).CopyTo(packet, 24); Array.Copy(body, offset, packet, GenAuthorityHeaderSize, count);
            return packet;
        }
        private static int checks, failures;
        private static void Check(bool condition, string label)
        {
            checks++; if (!condition) failures++; Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }
        private static void Case(string name, Action run)
        {
            try { run(); } catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + " threw " + e); }
        }
        private static void Routes()
        {
            EtgMultiplayerPlugin p = New(true); GameManager gm = GameManager.Instance;
            FloorDescriptor ordinary = p.DescribeNativeDestination(null, true);
            gm.LoadNextLevel(); Check(ordinary.scene == gm.queued.dungeonSceneName && ordinary.nextIndex == gm.ReadNext(), "ordinary host descriptor agrees with native next route");
            gm.FinishLoad(); gm.SetNextLevelIndex(0); GameManager.SKIP_FOYER = true;
            FloorDescriptor first = p.DescribeNativeDestination(null, true); gm.LoadNextLevel();
            Check(first.scene == "tt_castle" && first.nextIndex == gm.ReadNext(), "skip-foyer native first-floor route");
            gm.FinishLoad(); gm.SetNextLevelIndex(2); gm.InjectedLevelName = "tt_sewer";
            FloorDescriptor secret = p.DescribeNativeDestination(null, true); gm.LoadNextLevel();
            Check(secret.scene == "tt_sewer" && secret.nextIndex == 2 && gm.ReadNext() == 2, "host injected custom route retains mainline index");
            gm.FinishLoad(); FloorDescriptor exit = p.DescribeNativeDestination(null, true); gm.LoadNextLevel();
            Check(exit.scene == "tt5" && exit.nextIndex == gm.ReadNext(), "custom route returns to host-selected ordinary successor");
            gm.FinishLoad(); gm.SetNextLevelIndex(6);
            FloorDescriptor tutorial = p.DescribeNativeDestination("tt_tutorial", false); gm.LoadCustomLevel("tt_tutorial");
            Check(tutorial.nextIndex == gm.ReadNext() && tutorial.nextIndex == 0, "tutorial exception descriptor uses native reset-to-zero index");
            Check(p.DescribeNativeDestination("Foyer", false) == null, "foyer control scene is not a generated floor descriptor");
            Check(p.DescribeNativeDestination("missing_native_scene", false) == null, "missing destination never invented from client save");
            foreach (string scene in PastSceneNames)
            {
                gm.IsLoadingLevel = false; gm.SetNextLevelIndex(99); FloorDescriptor past = p.DescribeNativeDestination(scene, false);
                Check(past != null && past.scene == scene && past.nextIndex == gm.dungeonFloors.Count, "past host index clamp " + scene);
            }
            FloorDescriptor hell = p.DescribeNativeDestination("tt_bullethell", false);
            Check(!IsPastScene("tt_bullethell") && hell.nextIndex == 7, "bullet-hell is ordinary indexed route not past exception");
        }
        private static void Admission()
        {
            EtgMultiplayerPlugin p = New(); p.Accept(D(2, "tt5", 4));
            Check(p.currentFloorDescriptor == null && p.myFloor == 0 && p.clearEnemies == 0, "ordinary scene/index conflict rejected before state mutation");
            p = New(); p.Accept(D(2, "tt_tutorial", 3));
            Check(p.currentFloorDescriptor == null, "tutorial nonzero index rejected");
            p = New(); p.Accept(D(2, "tt_sewer", 2));
            Check(p.currentFloorDescriptor != null && p.currentFloorDescriptor.nextIndex == 2, "custom host next index admitted without local route lookup");
            p = New(); p.Accept(D(2, "tt5", 3)); int clears = p.clearEnemies; p.followLoadTimer = .25f;
            p.Accept(D(2, "tt5", 3)); FloorDescriptor conflict = D(2, "tt5", 3); conflict.seed++;
            p.Accept(conflict); p.Accept(D(1, "tt_castle", 2)); p.Accept(D(3, "tt_mines", 4, 41));
            Check(p.myFloor == 2 && p.followLoadTimer == .25f && p.clearEnemies == clears, "duplicate conflict old generation and old epoch leave admitted floor untouched");
            p.sessionEpoch = uint.MaxValue; p.currentFloorDescriptor = D(2, "tt5", 3, uint.MaxValue); p.myFloor = 2;
            p.Accept(D(1, "tt_castle", 2, 1));
            Check(p.sessionEpoch == 1 && p.myFloor == 1, "epoch unsigned wrap advances to fresh session");
            p.Accept(D(2, "tt5", 3, uint.MaxValue)); Check(p.sessionEpoch == 1 && p.myFloor == 1, "pre-wrap stale epoch rejected");
            foreach (FloorDescriptor bad in new[] { D(0), D(65536), D(2,"tt5",-1), D(2,"tt5",101), D(2,"bad-name",3), D(2,"tt5",3,0) })
            {
                p = New(); p.Accept(bad); Check(p.currentFloorDescriptor == null, "descriptor scalar or scene validation " + bad.generation + "/" + bad.nextIndex + "/" + bad.epoch + "/" + bad.scene);
            }
            p = New(); GameManager saved = GameManager.Instance; GameManager.Instance = null;
            p.Accept(D(2, "tt5", 4)); GameManager.Instance = saved; p.Snapshot(2); p.TickExplicitFloor(2f);
            Check(saved.nativeLoads == 0, "destination index revalidated after manager appears");
        }
        private static void NativeReadiness()
        {
            EtgMultiplayerPlugin p = New(); FloorDescriptor floor = D(); p.Stand(floor); GameManager gm = GameManager.Instance;
            Check(NativeFloorReady(floor), "valid native ordinary destination ready");
            gm.SetNextLevelIndex(4); Check(!NativeFloorReady(floor) && !FloorAlreadyStandsHere(floor), "native same-scene wrong index not ready or resumable");
            gm.SetNextLevelIndex(3); Dungeonator.Dungeon.IsGenerating = true;
            Check(!NativeFloorReady(floor), "generation-in-progress cannot be floor ready"); Dungeonator.Dungeon.IsGenerating = false;
            gm.IsLoadingLevel = true; Check(!NativeFloorReady(floor), "native loading gate"); gm.IsLoadingLevel = false;
            gm.last = gm.dungeonFloors[1]; Check(!NativeFloorReady(floor), "native scene gate"); gm.last = gm.dungeonFloors[2];
            gm.PrimaryPlayer.IsFalling = true; Check(!NativeFloorReady(floor), "native falling gate"); gm.PrimaryPlayer.IsFalling = false;
            gm.Dungeon.data.rooms.Clear(); Check(!NativeFloorReady(floor), "native room ownership gate"); gm.Dungeon.data.rooms.Add(gm.PrimaryPlayer.CurrentRoom);
            gm.PrimaryPlayer.specRigidbody = null; Check(!NativeFloorReady(floor), "native rigidbody gate"); gm.PrimaryPlayer.specRigidbody = new object();
            p.recoveryProtectedPlayer = gm.PrimaryPlayer; p.lobbyLoadLockedPlayer = gm.PrimaryPlayer;
            gm.PrimaryPlayer.SetInputOverride(RecoveryInput); gm.PrimaryPlayer.SetInputOverride(LobbyLoadInput);
            Check(NativeFloorReady(floor) && gm.PrimaryPlayer.Locks.Count == 2, "own input locks inspected and restored without native side effects");
            gm.PrimaryPlayer.SetInputOverride("elevator arrival");
            Check(!NativeFloorReady(floor) && gm.PrimaryPlayer.Locks.Contains("elevator arrival"), "native arrival lock never forcibly removed");
            gm.PrimaryPlayer.Locks.Clear(); gm.CurrentGameMode = GameManager.GameMode.BOSSRUSH;
            Check(!NativeFloorReady(floor), "ordinary floor cannot reuse same-scene boss-rush world");
            p = New(); FloorDescriptor boss = D(3, "tt5", 3); boss.bossRushMode = 2; p.Stand(boss);
            Check(NativeFloorReady(boss), "boss-rush native flow prerequisite satisfied");
            GameManager.Instance.last.flowEntries.Clear(); Check(!NativeFloorReady(boss), "boss-rush missing forced flow not ready");
        }
        private static void Loading()
        {
            EtgMultiplayerPlugin p = New(); p.Accept(D()); p.TickExplicitFloor(2f);
            Check(GameManager.Instance.nativeLoads == 0 && p.clientGenAuthorityWaitStartFloor == 2, "late join waits for host layout snapshot before native generation");
            p.Snapshot(2); p.TickExplicitFloor(.1f);
            Check(GameManager.Instance.nativeLoads == 1 && p.clientLoadingFloor != null && p.lastFollowedFloor == 0, "host snapshot permits exactly one native load but not ready acknowledgement");
            p.TickExplicitFloor(2f); Check(GameManager.Instance.nativeLoads == 1 && p.sent.Count == 0, "loading tick never duplicates native load or advertises ready");
            GameManager.Instance.FinishLoad(); p.TickExplicitFloor(.1f);
            Check(p.lastFollowedFloor == 2 && p.clientLoadingFloor == null && p.sent.Count == 1 && BitConverter.ToUInt32(p.sent[0],16) == p.fixtureLayoutHash, "completed native load sends real product layout fingerprint");
            int sent = p.sent.Count; p.TickExplicitFloor(.1f); Check(p.sent.Count == sent, "floor-ready retry is interval bounded");
            GameManager.Instance.PrimaryPlayer.NativeInputBlocked = true; p.TickExplicitFloor(1f);
            Check(p.sent.Count == sent && GameManager.Instance.nativeLoads == 1, "completed floor loses input readiness without ack or speculative reload");
            GameManager.Instance.PrimaryPlayer.NativeInputBlocked = false; GameManager.Instance.IsLoadingLevel = true; p.TickExplicitFloor(1f);
            Check(p.sent.Count == sent && GameManager.Instance.nativeLoads == 1, "completed floor cannot ack while a new native load is active");
            p.sent.Clear(); sent = 0;
            GameManager.Instance.IsLoadingLevel = false; GameManager.Instance.PrimaryPlayer = null; p.TickExplicitFloor(1f);
            Check(p.sent.Count == sent, "completed floor cannot ack after owner disappears");
            p = New(); p.Accept(D()); p.Snapshot(2); p.fixtureContinuationReady = false; p.TickExplicitFloor(2f);
            Check(GameManager.Instance.nativeLoads == 0, "host continuation restore prerequisite blocks load");
            p.fixtureContinuationReady = true; p.fixtureRecoveryReady = false; p.TickExplicitFloor(2f);
            Check(GameManager.Instance.nativeLoads == 0, "client recovery restore prerequisite blocks load");
            p.fixtureRecoveryReady = true; GameManager.Instance.ThrowNextLoad = true; p.TickExplicitFloor(2f);
            Check(p.clientLoadingFloor == null && !p.followingHostLoad && p.followLoadTimer == 1.5f, "native invocation failure clears in-flight state and installs bounded retry");
            p.TickExplicitFloor(2f); Check(GameManager.Instance.nativeLoads == 1, "native boundary failure can retry original authorized destination");
            p = New(); p.Accept(D()); p.TickExplicitFloor(2f); Time.unscaledTime = 91; p.TickExplicitFloor(2f);
            Check(p.pendingFoyerRestart && GameManager.Instance.nativeLoads == 0 && GameManager.Instance.localSaveReads == 0, "snapshot loss timeout cancels without local save generation fallback");
            p = New(); p.Accept(D()); p.lastFollowedFloor = 2; p.Stand(p.currentFloorDescriptor); p.fixtureLayoutHash = 0;
            p.TickExplicitFloor(2f); Check(p.sent.Count == 0, "zero layout fingerprint cannot advertise floor readiness");
        }
        private static void SupersessionAndResume()
        {
            EtgMultiplayerPlugin p = New(); p.Accept(D()); p.Snapshot(2); p.TickExplicitFloor(2f);
            FloorDescriptor next = D(3, "tt_mines", 4); p.Accept(next); p.Snapshot(3);
            p.TickExplicitFloor(2f); Check(GameManager.Instance.nativeLoads == 1, "superseding descriptor still waits for active native coroutine");
            GameManager.Instance.FinishLoad(); GameManager.Instance.last = GameManager.Instance.dungeonFloors[1];
            p.TickExplicitFloor(2f);
            Check(GameManager.Instance.nativeLoads == 2 && p.clientLoadingFloor != null && p.clientLoadingFloor.generation == 3, "superseded loading floor cannot permanently stall newer destination");
            p.Accept(D()); Check(p.myFloor == 3, "late older descriptor cannot replace superseding floor");
            p = New(); FloorDescriptor previous = D(); p.Accept(previous); p.Stand(previous); p.lastFollowedFloor = 2;
            FloorDescriptor resume = D(2, "tt5", 3, 43); resume.resume = true; p.Accept(resume);
            Check(p.clientHostResumeRequired && !p.clientHostResumePrepared,
                "checkpoint resume retains the host continuation prerequisite before native reload");
            Check(p.lastFollowedFloor == 0 && p.clientLoadingFloor == null, "checkpoint resume invalidates the previously followed mutable world");
            p.TickExplicitFloor(2f);
            Check(p.continuationPrepares == 0 && GameManager.Instance.nativeLoads == 0 && p.sent.Count == 0,
                "same destination and seed cannot publish ready or replace the resumed host snapshot");
            p.Snapshot(2); p.fixtureContinuationReady = false; p.TickExplicitFloor(2f);
            Check(GameManager.Instance.nativeLoads == 0 && p.sent.Count == 0,
                "checkpoint restore prerequisite still gates the resumed native reload");
            p.fixtureContinuationReady = true; p.TickExplicitFloor(2f);
            Check(p.lastContinuationNativeLoad && GameManager.Instance.nativeLoads == 1
                && p.clientLoadingFloor != null && p.lastFollowedFloor == 0 && p.sent.Count == 0,
                "checkpoint resume prepares native entry effects and invokes exactly one real load");
            p.TickExplicitFloor(2f);
            Check(GameManager.Instance.nativeLoads == 1 && p.sent.Count == 0,
                "resumed native coroutine is not duplicated or treated as ready");
            GameManager.Instance.FinishLoad();
            GameManager.Instance.PrimaryPlayer.SetInputOverride("elevator arrival");
            p.TickExplicitFloor(2f);
            Check(p.lastFollowedFloor == 0 && p.clientLoadingFloor != null && p.sent.Count == 0
                && GameManager.Instance.nativeLoads == 1
                && GameManager.Instance.PrimaryPlayer.Locks.Contains("elevator arrival"),
                "resumed world waits for native elevator input unlock without clearing its lock");
            GameManager.Instance.PrimaryPlayer.ClearInputOverride("elevator arrival");
            p.TickExplicitFloor(.1f);
            Check(p.lastFollowedFloor == 2 && p.clientLoadingFloor == null && p.sent.Count == 1
                && BitConverter.ToUInt32(p.sent[0], 16) == p.fixtureLayoutHash,
                "only completed native reload with input and layout ready publishes resumed floor");
            p.Accept(resume); p.TickExplicitFloor(.1f);
            Check(GameManager.Instance.nativeLoads == 1 && p.continuationPrepares == 2,
                "duplicate resumed descriptor cannot replay checkpoint restore or native generation");
            p = New(); previous = D(); p.Accept(previous); p.Stand(previous); p.lastFollowedFloor = 2;
            resume = D(2, "tt5", 3, 43); resume.resume = true; resume.seed++;
            p.Accept(resume); Check(p.lastFollowedFloor == 0, "same-scene different host seed also requires checkpoint world reload");
            p = New(); p.Stand(D()); resume = D(2, "tt5", 3, 43); resume.resume = true; p.Accept(resume);
            Check(p.lastFollowedFloor != 2, "cold late join cannot treat unrelated local scene as authorized host continuation");
        }
        private static void RouteChains()
        {
            foreach (string scene in new[] { "tt5", "tt_sewer", "tt_tutorial", "fs_pilot", "fs_coop", "tt_bullethell" })
            {
                EtgMultiplayerPlugin host = New(true); GameManager hostWorld = GameManager.Instance; hostWorld.SetNextLevelIndex(6);
                FloorDescriptor descriptor = host.DescribeNativeDestination(scene, false); host.BeginHostFloor(descriptor);
                hostWorld.LoadCustomLevel(scene); byte[] packet = BuildFloorDescriptor(descriptor);
                EtgMultiplayerPlugin client = New(); GameManager clientWorld = GameManager.Instance;
                clientWorld.InjectedLevelName = "tt_cathedral"; clientWorld.SetNextLevelIndex(1);
                client.AcceptFloorDescriptor(packet); client.Snapshot(descriptor.generation); client.TickExplicitFloor(2f);
                Check(clientWorld.queued != null && clientWorld.queued.dungeonSceneName == scene, "actual host descriptor to client native destination " + scene);
                if (IsPastScene(scene)) Check(clientWorld.ReadNext() == 1, "past does not invent next-floor authority " + scene);
                else Check(clientWorld.ReadNext() == descriptor.nextIndex, "client/native next index matches descriptor " + scene);
                clientWorld.FinishLoad(); client.TickExplicitFloor(1f);
                Check(client.lastFollowedFloor == descriptor.generation && client.sent.Count == 1 && clientWorld.localSaveReads == 0
                    && clientWorld.localPrerequisiteEvaluations == 0, "route chain readiness without local save/prerequisite authority " + scene);
            }
        }
        private static void PeerAcks()
        {
            EtgMultiplayerPlugin p = New(true); FloorDescriptor f = D(); p.currentFloorDescriptor = f; p.hostFloorCounter = 2; p.Stand(f);
            Peer peer = p.AddPeer(1); PeerHandle source = new PeerHandle { id = 1 };
            p.HandleFloorReady(p.Ready(1, 0), source); Check(peer.loadedFloor != 2, "missing layout ack does not mark peer loaded");
            p.HandleFloorReady(p.Ready(1, 7), source); Check(peer.loadedFloor != 2, "mismatched layout ack does not mark peer loaded");
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), source); Check(peer.loadedFloor == 2 && peer.layoutHash == p.fixtureLayoutHash, "matching layout and floor acknowledges loaded peer");
            peer.loadedFloor = 0; p.hostFloorLoading = true; p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), source);
            Check(peer.loadedFloor == 0, "host still loading cannot validate peer layout receipt");
            p.hostFloorLoading = false; peer.loadedFloor = 0;
            byte[] wrongEpoch = p.Ready(1,p.fixtureLayoutHash); BitConverter.GetBytes(41u).CopyTo(wrongEpoch,8);
            p.HandleFloorReady(wrongEpoch,source); Check(peer.loadedFloor == 0, "stale epoch ready rejected");
            byte[] wrongFloor = p.Ready(1,p.fixtureLayoutHash); BitConverter.GetBytes(1).CopyTo(wrongFloor,12);
            p.HandleFloorReady(wrongFloor,source); Check(peer.loadedFloor == 0, "stale floor ready rejected");
            peer.recoveryRequired = true; p.HandleFloorReady(p.Ready(1,p.fixtureLayoutHash),source);
            Check(peer.loadedFloor == 0, "peer recovery prerequisite blocks ready"); peer.recoveryRequired = false;
            p.HandleFloorReady(p.Ready(1,p.fixtureLayoutHash),new PeerHandle { id = 3 }); Check(peer.loadedFloor == 0, "unknown ready source rejected");
            p.HandleFloorReady(p.Ready(2,p.fixtureLayoutHash),source); Check(peer.loadedFloor == 0, "ready slot must match source binding");
            p.HandleFloorReady(p.Ready(1,p.fixtureLayoutHash),source); p.HandleFloorReady(p.Ready(1,7),source);
            Check(peer.loadedFloor != 2, "conflicting repeated layout receipt revokes ready claim");
            p.TickLayoutBarrier(); Time.unscaledTime = 5; p.TickLayoutBarrier(); Check(p.foyerReturns == 1, "layout conflict retains default whole-party abort barrier");
            p = New(true); p.currentFloorDescriptor = f; p.hostFloorCounter = 2; p.Stand(f); peer = p.AddPeer(1); p.cfgAllowLayoutMismatch = new Config { Value = true };
            p.HandleFloorReady(p.Ready(1,7),source); Check(peer.loadedFloor == 2, "explicit debug layout-mismatch exception remains observable");
        }
        private static void ChunkFaults()
        {
            EtgMultiplayerPlugin p = New(); p.Accept(D()); byte[] body = Encoding.UTF8.GetBytes(new string('x', 2501));
            byte[] middle = p.Chunk(body,1100,42,2), head = p.Chunk(body,0,42,2), tail = p.Chunk(body,2200,42,2);
            p.HandleGenAuthorityChunk(middle); p.HandleGenAuthorityChunk(middle);
            Check(p.clientGenAuthReceived == 1 && !p.ClientGenAuthorityReadyForFloor(2), "out-of-order and duplicate chunks stay incomplete until all offsets arrive");
            byte[] conflict = (byte[])middle.Clone(); conflict[56] ^= 1; p.HandleGenAuthorityChunk(conflict);
            Check(p.clientGenAuthReceived == 1 && p.clientGenAuthBytes[1100] == body[1100], "conflicting duplicate bytes cannot replace accepted host chunk");
            p.HandleGenAuthorityChunk(tail); p.TickExplicitFloor(2f);
            Check(GameManager.Instance.nativeLoads == 0, "lost first chunk keeps floor load gated");
            p.HandleGenAuthorityChunk(head); Check(p.ClientGenAuthorityReadyForFloor(2) && p.snapshotApplies == 1, "loss repair completes one digest-validated snapshot");
            p.HandleGenAuthorityChunk(head); Check(p.snapshotApplies == 1, "complete snapshot duplicate is idempotent");
            p = New(); p.Accept(D()); byte[] bad = p.Chunk(body,0,42,2); bad[56] ^= 1;
            p.HandleGenAuthorityChunk(bad); p.HandleGenAuthorityChunk(middle); p.HandleGenAuthorityChunk(tail);
            Check(!p.clientGenAuthComplete && p.clientGenAuthReceived == 0, "corrupt complete snapshot resets bitmap and remains unready");
            p.HandleGenAuthorityChunk(head); p.HandleGenAuthorityChunk(middle); p.HandleGenAuthorityChunk(tail);
            Check(p.clientGenAuthComplete && p.snapshotApplies == 1, "digest corruption repaired by authentic retransmission");
            p = New(); p.Accept(D()); p.HandleGenAuthorityChunk(p.Chunk(body,0,41,2)); p.HandleGenAuthorityChunk(p.Chunk(body,0,42,1));
            Check(p.clientGenAuthBytes == null, "stale epoch or floor snapshot rejected before allocation");
            byte[] over = p.Chunk(body,0,42,2); BitConverter.GetBytes((1 << 20) + 1).CopyTo(over,16); p.HandleGenAuthorityChunk(over);
            Check(p.clientGenAuthBytes == null, "snapshot byte budget limit enforced before allocation");
            byte[] revision = (byte[])head.Clone(); revision[7]--; p.HandleGenAuthorityChunk(revision);
            Check(p.clientGenAuthBytes == null, "incompatible generation protocol rejected");
            p.Snapshot(1); p.TickExplicitFloor(2f); Check(GameManager.Instance.nativeLoads == 0, "wrong-floor complete snapshot is not loading readiness");
            p.Snapshot(2); p.clientGenAuthEpoch = 41; p.TickExplicitFloor(2f); Check(GameManager.Instance.nativeLoads == 0, "wrong-epoch complete snapshot is not loading readiness");
            p.clientGenAuthEpoch = 42; p.clientGenAuthority.Clear(); p.TickExplicitFloor(2f);
            Check(GameManager.Instance.nativeLoads == 0, "complete snapshot without host layout is not readiness");
        }
        private static EtgMultiplayerPlugin LobbyClient()
        {
            EtgMultiplayerPlugin p = New(); p.sessionStarted = false;
            FloorDescriptor floor = D(1, "tt_castle", 2); floor.lobbyMembers = 3;
            p.Accept(floor); p.Stand(p.currentFloorDescriptor); p.lastFollowedFloor = 1;
            return p;
        }
        private static byte[] GameplayBegin(uint epoch = 42)
        {
            byte[] packet = BuildPacket(MsgLobbyGameplayBegin, 0, Vector3.zero);
            packet[7] = ProtocolRevision;
            BitConverter.GetBytes(epoch).CopyTo(packet, 8);
            BitConverter.GetBytes(1).CopyTo(packet, 12);
            return packet;
        }
        private static void ClientLobbyBarrier()
        {
            EtgMultiplayerPlugin p = LobbyClient();
            byte[] begin = GameplayBegin();
            Check(FoyerLobbyRules.ValidateShape(begin, ProtocolRevision), "first-floor begin fixture passes actual wire shape");
            p.fixtureLayoutHash = 0; p.AcceptLobbyGameplayBegin(begin); p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun && GameManager.Instance.PrimaryPlayer.Locks.Contains(LobbyLoadInput)
                && p.sent.Count == 0, "early begin cannot release client with missing layout fingerprint");
            p.fixtureLayoutHash = 0x12345678; p.TickExplicitFloor(.1f);
            Check(p.lobbyGameplayBegun && !GameManager.Instance.PrimaryPlayer.Locks.Contains(LobbyLoadInput),
                "buffered begin releases after layout becomes ready without retransmission");
            int begunLogs = p.logs.FindAll(s => s.StartsWith("LOBBY GAMEPLAY_BEGIN client")).Count;
            p.AcceptLobbyGameplayBegin(begin); p.TickExplicitFloor(.1f);
            Check(begunLogs == 1 && p.logs.FindAll(s => s.StartsWith("LOBBY GAMEPLAY_BEGIN client")).Count == 1,
                "duplicate begin is idempotent after release");

            p = LobbyClient(); p.clientLoadingFloor = p.currentFloorDescriptor;
            p.AcceptLobbyGameplayBegin(begin); p.TickLobbyLoadBarrier();
            Check(!p.lobbyGameplayBegun && GameManager.Instance.PrimaryPlayer.Locks.Contains(LobbyLoadInput),
                "begin waits for active floor completion waiter");
            p.TickExplicitFloor(.1f); p.TickExplicitFloor(.1f);
            Check(p.clientLoadingFloor == null && p.lobbyGameplayBegun,
                "floor completion clears waiter before eventual begin release");

            p = LobbyClient(); p.currentFloorDescriptor.epoch = 41; p.AcceptLobbyGameplayBegin(begin);
            p.TickLobbyLoadBarrier();
            Check(!p.lobbyGameplayBegun, "begin cannot release descriptor from stale epoch");
            p = LobbyClient(); p.AcceptLobbyGameplayBegin(begin); p.myFloor = 2; p.TickLobbyLoadBarrier();
            Check(!p.lobbyGameplayBegun, "begin cannot release descriptor from stale floor namespace");

            p = LobbyClient(); p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun && GameManager.Instance.PrimaryPlayer.Locks.Contains(LobbyLoadInput),
                "lost begin retains client input barrier despite local readiness");
            p.AcceptLobbyGameplayBegin(GameplayBegin(41)); p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun && !p.lobbyGameplayBeginSeen, "stale epoch begin cannot satisfy barrier");
            byte[] wrongFloor = (byte[])begin.Clone(); BitConverter.GetBytes(2).CopyTo(wrongFloor, 12);
            Check(!FoyerLobbyRules.ValidateShape(wrongFloor, ProtocolRevision), "non-first-floor begin rejected by actual wire gate");
            byte[] oldRevision = (byte[])begin.Clone(); oldRevision[7]--;
            Check(!FoyerLobbyRules.ValidateShape(oldRevision, ProtocolRevision), "old protocol begin rejected by actual wire gate");
            p.AcceptLobbyGameplayBegin(begin); GameManager.Instance.PrimaryPlayer.SetInputOverride("elevator arrival");
            p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun && GameManager.Instance.PrimaryPlayer.Locks.Contains("elevator arrival"),
                "begin never clears native arrival input ownership");
            GameManager.Instance.PrimaryPlayer.ClearInputOverride("elevator arrival"); p.clientRecoveryRequired = true;
            p.TickLobbyLoadBarrier(); Check(!p.lobbyGameplayBegun, "begin waits for client recovery prerequisite");
            p.clientRecoveryRequired = false; p.clientHostResumeRequired = true;
            p.TickLobbyLoadBarrier(); Check(!p.lobbyGameplayBegun, "begin waits for host continuation prerequisite");
            p.clientHostResumeRequired = false; p.TickLobbyLoadBarrier();
            Check(p.lobbyGameplayBegun, "repaired prerequisites release valid received begin");

            p = LobbyClient(); p.AcceptLobbyGameplayBegin(begin);
            FloorDescriptor replacement = D(1, "tt_castle", 2, 43); replacement.lobbyMembers = 3;
            p.Accept(replacement); p.Stand(p.currentFloorDescriptor); p.lastFollowedFloor = 1; p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBeginSeen && !p.lobbyGameplayBegun, "new run discards buffered previous-run begin");
            p.AcceptLobbyGameplayBegin(GameplayBegin(43)); p.TickExplicitFloor(.1f);
            Check(p.lobbyGameplayBegun, "new run requires its own host begin");
            p = LobbyClient(); Time.unscaledTime = 121; p.TickLobbyLoadBarrier();
            Check(p.menuReturns == 1 && !p.lobbyGameplayBegun, "permanently lost begin uses bounded session timeout");
        }
        private static void LobbyAndLocks()
        {
            EtgMultiplayerPlugin p = New(true); FloorDescriptor f = D(1,"tt_castle",2); f.lobbyMembers = 3;
            p.lobbyLoadMembers = 3; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f); Peer peer = p.AddPeer(1);
            p.TickExplicitFloor(.1f); Check(!p.lobbyGameplayBegun, "host first-floor barrier waits for every member");
            p.HandleFloorReady(p.Ready(1,p.fixtureLayoutHash),new PeerHandle { id = 1 }); p.TickExplicitFloor(.1f);
            Check(p.lobbyGameplayBegun && !GameManager.Instance.PrimaryPlayer.Locks.Contains(LobbyLoadInput), "all matching layouts release real first-floor barrier input lock");
            p = New(); p.sessionStarted = false; f = D(1,"tt_castle",2); f.restart = true; p.Accept(f); p.Stand(f); p.lastFollowedFloor = 1;
            p.TickExplicitFloor(2f); Check(!p.networkRestartInputHeld && !GameManager.Instance.PrimaryPlayer.Locks.Contains("etgm-network-restart"), "network restart releases only owned restart lock when floor stands");
            p = New(); p.sessionStarted = false; f = D(1,"tt_castle",2); f.restart = true; p.Accept(f); p.Stand(f); GameManager.Instance.SetNextLevelIndex(5);
            p.TickExplicitFloor(.1f); Check(p.networkRestartInputHeld, "restart lock not released for same-scene wrong native index");
            p = New(); p.sessionStarted = false; f = D(1,"tt_castle",2); f.restart = true; p.Accept(f);
            PlayerController cancelledPlayer = GameManager.Instance.PrimaryPlayer;
            p.ResetFloorDescriptors();
            Check(!p.networkRestartInputHeld && !cancelledPlayer.Locks.Contains("etgm-network-restart"), "descriptor cancellation releases owned restart lock");
            p = New(); p.sessionStarted = false; f = D(1,"tt_castle",2); f.restart = true; p.Accept(f);
            PlayerController priorPlayer = GameManager.Instance.PrimaryPlayer;
            GameManager.Instance.PrimaryPlayer = new PlayerController(); p.Stand(f); p.lastFollowedFloor = 1;
            GameManager.Instance.PrimaryPlayer.SetInputOverride("native-rebound-lock"); p.TickExplicitFloor(.1f);
            Check(!priorPlayer.Locks.Contains("etgm-network-restart")
                && GameManager.Instance.PrimaryPlayer.Locks.Contains("native-rebound-lock"), "player replacement releases restart tag on original owner only");
            p = New(); Check(!ClientDelayedFloorGuard(), "client cannot initiate delayed route locally"); p.followingHostLoad = true;
            Check(ClientDelayedFloorGuard(), "authorized following-host native route is permitted");
            p = New(true); p.fixtureCheckpoint = true; bool state = false;
            Check(!LoadCustomLevelHook("tt_sewer",ref state) && p.currentFloorDescriptor == null && p.checkpointBegins == 1, "host checkpoint transaction precedes custom floor mutation");
            p.fixtureCheckpoint = false; Check(LoadCustomLevelHook("tt_sewer",ref state) && state && p.currentFloorDescriptor.scene == "tt_sewer", "host authorized custom load captures destination before native call");
            LoadCustomLevelPostfix(state); Check(p.nativeFloorLoadDepth == 0 && p.afterLoad == 1, "host custom load depth unwinds at postfix");
        }
#if RECOVERY_FLOOR_INTEGRATION
        private static void RecoveryProjection()
        {
            EtgMultiplayerPlugin p = New(); p.Accept(D()); p.Stand(p.currentFloorDescriptor);
            p.lastFollowedFloor = 2; p.followLoadTimer = -1; p.pendingStartSeen = false;
            RecoveryBaseline baseline = new RecoveryBaseline();
            Check(p.RecoveryBaselineReady(baseline), "recovery handshake admits matching native floor with nonzero layout");
            GameManager.Instance.SetNextLevelIndex(4);
            Check(!p.RecoveryBaselineReady(baseline), "recovery handshake rejects same scene with wrong native cursor before floor tick");
            GameManager.Instance.SetNextLevelIndex(3); Dungeonator.Dungeon.IsGenerating = true;
            Check(!p.RecoveryBaselineReady(baseline), "recovery handshake rejects active native generation before floor tick");
            Dungeonator.Dungeon.IsGenerating = false; PlayerController player = GameManager.Instance.PrimaryPlayer;
            GameManager.Instance.PrimaryPlayer = null;
            Check(!p.RecoveryBaselineReady(baseline), "recovery handshake rejects absent player before floor tick");
            GameManager.Instance.PrimaryPlayer = player; p.fixtureLayoutHash = 0; p.localLayoutHash = 0;
            Check(!p.RecoveryBaselineReady(baseline), "recovery handshake rejects missing layout fingerprint before floor tick");
        }
#endif
        public static int Main()
        {
            Case("routes",Routes); Case("admission",Admission); Case("native-readiness",NativeReadiness);
            Case("loading",Loading); Case("supersession-resume",SupersessionAndResume); Case("route-chains",RouteChains);
            Case("peer-acks",PeerAcks); Case("chunk-faults",ChunkFaults); Case("lobby-locks",LobbyAndLocks);
            Case("client-lobby-barrier",ClientLobbyBarrier);
#if RECOVERY_FLOOR_INTEGRATION
            Case("recovery-projection",RecoveryProjection);
#endif
#if FLOOR_DEADLINE_PROBE
            Case("floor-deadlines",FloorDeadlines);
#endif
            Console.WriteLine("FLOOR-READINESS checks=" + checks + " failures=" + failures + " protocol=" + ProtocolRevision
                + " actual-product-paths=true nativeUnityExecution=false boundary-fixtures=true");
            return failures == 0 ? 0 : 1;
        }
    }
}
