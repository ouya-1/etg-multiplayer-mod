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
    public class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null) { } }
    public class HarmonyMethod { public HarmonyMethod(MethodInfo method) { } public HarmonyMethod(Type type, string name) { } }
    public static class AccessTools { public static MethodInfo Method(Type t, string n) { return t.GetMethod(n); } }
}
namespace UnityEngine
{
    public struct Vector3 { public static Vector3 zero { get { return new Vector3(); } } }
    public static class Time { public static float unscaledTime, realtimeSinceStartup, timeScale = 1f; public static int frameCount; }
    public static class Mathf
    {
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static int RoundToInt(float value) { return (int)Math.Round((double)value); }
    }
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
    public class DungeonData { public enum Direction { North = 0, East = 2, South = 4, West = 6 } public List<RoomHandler> rooms = new List<RoomHandler>(); }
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
    public static Dungeonator.DungeonData.Direction[] GetResourcefulRatSolution() { return null; }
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
        private void ReplayDoctorPresentation(Peer peer) { }
        private void RepublishLocalDoctorPresentation() { }
        private const uint Magic = 0x4D475445;
        private const byte MsgRoomSeal = 1, MsgLobbyGameplayBegin = 0xAA, MsgGenAuthority = 0xAE;
        private const int MaxPeers = 3, GenAuthorityHeaderSize = 56, GenAuthorityChunkBytes = 1100;
        private const float PeerTimeout = 15f, GenAuthorityWaitSeconds = 90f;
        private const string RecoveryInput = "etgm-reconnect", DungeonLayoutKey = "DL:1";
        private readonly ReconnectWait reconnectWait = new ReconnectWait(); // No in-run wait in this floor-load fixture.
        private sealed class ReconnectWait { public const string InputKey = "etgm-reconnect-wait"; public PlayerController LockedPlayer { get { return null; } } }
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true, hosting, followingHostLoad, nextFloorRestartsRun;
        // #237：boss 门集合是我们自己的输入锁，抽取的就绪探测读这个键；夹具默认「没有 boarding」。
        private int localBossBoardingKey;
        // #282：客机 DOWN 就绪回退读取的产品状态。夹具只声明字段，不放行逻辑仍由抽取的产品方法决定。
        private bool localDowned, settlementPending, settlementFinalized;
        // #237：描述符前移的三个门控来自别的 product 分片（Reconnect / CheckpointTransfer / HostContinuation），
        // 夹具按"没有屏障"给默认值，前移判定与产品同一份代码。
        private bool recoveryRuntimeEnabled = true, checkpointLoadBypass, hostContinuationPending;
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
            public bool hostResumeRequired;
            public uint layoutHash;
            // #12-D3：席位绑定的两个身份维度（产品里由 attach 流程写 handle / participantId）。
            public PeerHandle handle;
            public Guid participantId;
            // 连接命名空间（产品里由 BindPeerOrigin 发；同身份端点迁移会保留它）。
            public uint originBinding;
        }
        private PeerHandle manualPeer = new PeerHandle { id = 0 };
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        // 席位身份记录：产品里只有真实参与者才有条目（断线超时保留、显式离开才删）。
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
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
        private void LogCritical(string message) { LogBoth(message); }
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
        private void Accept(FloorDescriptor floor) { DispatchFixtureFloorDescriptor(BuildFloorDescriptor(floor)); }
        private Peer AddPeer(int slot)
        {
            // #12-D3：席位绑定要求连接句柄与参与者身份都可区分（产品里由 attach 流程写入）。
            Peer peer = new Peer { assignedSlot = slot, handle = new PeerHandle { id = slot },
                originBinding = (uint)(0x100 + slot),
                participantId = new Guid("0000000000000000000000000000000" + slot) };
            peers[peer.handle] = peer; participants[peer.participantId] = peer; return peer;
        }
        // P1 夹具动作（与产品语义一一对应，不是替代产品判定）：
        // 超时断线 = 摘掉连接条目、身份仍留在 participants（Session.DropConnection 的 expired 分支）。
        private void DisconnectButReserveSeat(int slot)
        {
            peers.Remove(new PeerHandle { id = slot });
        }
        // 原身份重连 = 新连接挂回同一 Peer；身份层在 attach 时把 loadedFloor 清零（Identity.cs:479）。
        private void ReconnectReservedSeat(int slot)
        {
            Peer seat = SeatForSlot(slot);
            seat.loadedFloor = 0;
            seat.handle = new PeerHandle { id = slot };
            peers[seat.handle] = seat;
            seat.lastRx = 0f;
        }
        // 同槽位换成新身份：旧 ready/ACK 一律不得继承。
        private void ReassignSeatIdentity(int slot, int seed)
        {
            Peer seat = SeatForSlot(slot);
            participants.Remove(seat.participantId);
            seat.participantId = new Guid("0000000000000000000000000000000" + seed);
            participants[seat.participantId] = seat;
        }
        private Peer SeatForSlot(int slot)
        {
            foreach (Peer candidate in participants.Values) if (candidate.assignedSlot == slot) return candidate;
            return null;
        }
        // 显式离开 = 身份真的释放（Session.ReleaseDepartedSeat）：连接与参与者记录一起消失。
        private void ReleaseSeatForever(int slot)
        {
            Peer seat = SeatForSlot(slot);
            if (seat != null) participants.Remove(seat.participantId);
            peers.Remove(new PeerHandle { id = slot });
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
            // #282：客机本地合作倒地会把原生输入锁成 NoInput。它不能读成“楼层未就绪”，否则客机
            // 在倒地期间不再确认已完成楼层（pendingStartSeen -> 0x30 记录只进 pending 不 materialize）。
            p = New(); p.Accept(D()); p.Snapshot(2); p.TickExplicitFloor(.1f);
            GameManager.Instance.FinishLoad();
            p.localDowned = true; p.settlementPending = false; p.settlementFinalized = false;
            GameManager.Instance.PrimaryPlayer.NativeInputBlocked = true;
            p.TickExplicitFloor(.1f);
            Check(p.sent.Count == 1, "client downing still acknowledges the completed floor");
            int downedSent = p.sent.Count;
            p.settlementPending = true; p.TickExplicitFloor(1f);
            Check(p.sent.Count == downedSent, "pending settlement keeps the downing fallback closed");
            p.settlementPending = false; p.settlementFinalized = true; p.TickExplicitFloor(1f);
            Check(p.sent.Count == downedSent, "finalized settlement keeps the downing fallback closed");
            p.settlementFinalized = false; GameManager.Instance.IsLoadingLevel = true; p.TickExplicitFloor(1f);
            Check(p.sent.Count == downedSent, "downing fallback never acknowledges while a native load is active");
            GameManager.Instance.IsLoadingLevel = false; p.localDowned = false;
            GameManager.Instance.PrimaryPlayer.NativeInputBlocked = false;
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
                client.DispatchFixtureFloorDescriptor(packet); client.Snapshot(descriptor.generation); client.TickExplicitFloor(2f);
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
        private static void LobbySeatReservation()
        {
            // 正控：三人全部就绪 ⇒ 真实首层屏障放行（不回归锚点）。
            EtgMultiplayerPlugin p = New(true);
            FloorDescriptor f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun && p.foyerReturns == 0, "one member still loading keeps the whole party in the barrier");
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.TickExplicitFloor(.1f);
            Check(p.lobbyGameplayBegun && p.foyerReturns == 0, "all three matching layouts release the real first-floor barrier");

            // P1 反例：槽 2 只是**超时断线**——连接条目被摘掉，身份记录仍保留等原身份重连。
            // 运行中的会话没有 30 秒保留窗口（TryHoldLobbySeat/UpdateLobbyHolds 在 sessionStarted 直接退出），
            // 座位靠 participants 里的身份记录留着。按**连通掩码**收缩就是把只是掉线的队友当成离开：
            // 要么提前放行，要么把不足两人的队伍直接判回家 —— 两条都违反运行会话的保留语义。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.DisconnectButReserveSeat(2);
            Time.unscaledTime = 30; p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun && p.foyerReturns == 0 && p.menuReturns == 0,
                "a timed-out seat that still holds its identity never releases the barrier early");
            Check(p.lobbyLoadMembers == 7, "a timed-out seat keeps its required bit while its identity is reserved");

            // 原身份重连：新连接挂回同一席位、身份层把 loadedFloor 清零 ⇒ 必须自己重新装载并重新上报。
            p.ReconnectReservedSeat(2);
            Time.unscaledTime = 31; p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun, "a reconnecting identity must load and report readiness again");
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.TickExplicitFloor(.1f);
            Check(p.lobbyGameplayBegun && p.foyerReturns == 0,
                "the returned identity releases the barrier only after its own new report");

            // 同槽位换新身份：旧 ready/ACK 一律不得继承。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.ReassignSeatIdentity(2, 9);
            p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun, "a new identity on the same slot never inherits the previous ready report");
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.TickExplicitFloor(.1f);
            Check(p.lobbyGameplayBegun, "the new identity releases the barrier after its own report");

            // 同身份换连接（端点迁移、旧 loadedFloor 仍为 1）：旧 ready 不得被新连接继承。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 3;
            p.lobbyLoadMembers = 3; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            Peer moved = p.SeatForSlot(1);
            p.peers.Remove(moved.handle);
            moved.handle = new PeerHandle { id = 11 };
            p.peers[moved.handle] = moved;
            p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun, "a stale ready never survives a new connection on the same identity");

            // 显式离开（身份真的释放）⇒ 收缩到仍持有身份的席位，剩余两人凭各自真实回执放行。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.ReleaseSeatForever(2);
            Time.unscaledTime = 5; p.TickExplicitFloor(.1f);
            Check(p.foyerReturns == 0 && p.menuReturns == 0, "a departed seat never resolves the barrier through the deadline path");
            Check(p.lobbyGameplayBegun, "two remaining ready members release the first-floor barrier after a seat left for good");
            Check(p.lobbyLoadMembers == 3, "barrier membership shrinks only to seats that still hold an identity");

            // 不足两人**不是**"立即回家"的新行为：沿用既有 120 秒有界期限合同，冻结语义不放宽。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.ReleaseSeatForever(1); p.ReleaseSeatForever(2);
            Time.unscaledTime = 5; p.TickExplicitFloor(.1f);
            Check(p.foyerReturns == 0 && p.menuReturns == 0 && p.lobbyLoadMembers == 1,
                "a party below two waits on the existing deadline contract instead of inventing an early return");
            Time.unscaledTime = 121; p.TickExplicitFloor(.1f);
            Check(p.foyerReturns == 1 && !p.lobbyGameplayBegun, "the existing bounded deadline still returns a party below two");

            // 只许收缩、不许长大：屏障期间出现的座位（不在出发集合里）不能替任何人作证。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 3;
            p.lobbyLoadMembers = 3; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            Time.unscaledTime = 5; p.TickExplicitFloor(.1f);
            Check(!p.lobbyGameplayBegun && p.lobbyLoadMembers == 3 && p.foyerReturns == 0,
                "a seat outside the departure set can never grow the barrier or vouch for it");

            // ===== Begin 之后（D4）：收缩与 ACK 失效必须在 !lobbyGameplayBegun 之外同样成立 =====
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.TickExplicitFloor(.1f);
            Check(p.lobbyGameplayBegun, "the real barrier begins before the post-begin controls");
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash, 1), new PeerHandle { id = 1 });
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash, 1), new PeerHandle { id = 2 });
            Check(p.lobbyLoadAcks == 7, "both members acknowledge the received begin");
            p.ReleaseSeatForever(2);
            Time.unscaledTime = 5; p.TickExplicitFloor(.1f);
            Check(p.lobbyLoadMembers == 3 && (p.lobbyLoadAcks & p.lobbyLoadMembers) == p.lobbyLoadMembers,
                "an explicit release after begin drops the seat and its acknowledgement together");
            Check(p.lobbyGameplayBegun && p.foyerReturns == 0 && p.menuReturns == 0,
                "releasing a seat after begin never re-locks the party");
            Check(p.currentFloorDescriptor.lobbyMembers == p.lobbyLoadMembers,
                "the frozen descriptor mask follows the host's real membership shrink");
            byte[] replayed = BuildFloorDescriptor(p.currentFloorDescriptor);
            Check(replayed[26] == 3, "a rebuilt descriptor carries the shrunk membership byte instead of the pre-shrink mask");
            // 重放消费者真实行为：已经持有首层描述符的客户端再收到**同代**描述符时，
            // 既有守卫（AcceptFloorDescriptor：`floor.generation <= currentFloorDescriptor.generation` ⇒ return）
            // 直接拒绝，所以旧掩码不可能把已释放的座位并回冻结集合。
            EtgMultiplayerPlugin replayer = LobbyClient();
            replayer.lobbyLoadMembers = 3;
            replayer.Accept(D(1, "tt_castle", 2));
            Check(replayer.lobbyLoadMembers == 3,
                "a same-generation replay cannot re-add a released seat on a client that already holds the floor");

            // 从未 ACK 的成员显式离开：不许让每 0.5 秒一次的 Begin 重播占满整层。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash, 1), new PeerHandle { id = 1 });
            Check((p.lobbyLoadAcks & p.lobbyLoadMembers) != p.lobbyLoadMembers,
                "a member that never acknowledged keeps the begin broadcast retrying");
            p.ReleaseSeatForever(2);
            Time.unscaledTime = 5; p.TickExplicitFloor(.1f);
            Check((p.lobbyLoadAcks & p.lobbyLoadMembers) == p.lobbyLoadMembers,
                "a never-acknowledged seat that leaves for good stops the begin rebroadcast");
            Check(p.lobbyGameplayBegun && p.foyerReturns == 0, "the remaining party keeps playing after the pending-ack seat leaves");

            // 暂断（身份保留）在 Begin 之后：只失效 ACK，不摘席位、不重锁。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash, 1), new PeerHandle { id = 2 });
            Check((p.lobbyLoadAcks & (1 << 2)) != 0, "the seat acknowledges before it times out");
            p.DisconnectButReserveSeat(2);
            p.TickExplicitFloor(.1f);
            Check(p.lobbyLoadMembers == 7, "a timed-out seat keeps its seat after begin while its identity is reserved");
            Check((p.lobbyLoadAcks & (1 << 2)) == 0, "a timed-out seat's acknowledgement stops counting while it is away");
            Check(p.lobbyGameplayBegun && p.foyerReturns == 0, "a timed-out seat after begin never re-locks the party");
            p.ReconnectReservedSeat(2);
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash, 1), new PeerHandle { id = 2 });
            Check((p.lobbyLoadAcks & (1 << 2)) != 0, "the returned identity re-acknowledges with its own new report");

            // 同槽位新身份（Begin 之后）：旧 ACK 必须主动失效，而不是等新回执来清。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash, 1), new PeerHandle { id = 2 });
            p.ReassignSeatIdentity(2, 9);
            p.TickExplicitFloor(.1f);
            Check((p.lobbyLoadAcks & (1 << 2)) == 0, "a new identity on the same slot invalidates the old acknowledgement proactively");
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash, 1), new PeerHandle { id = 2 });
            Check((p.lobbyLoadAcks & (1 << 2)) != 0, "the new identity re-acknowledges with its own report");

            // 同身份新连接（端点迁移，Begin 之后）：旧 ACK 同样必须失效。
            p = New(true); f = D(1, "tt_castle", 2); f.lobbyMembers = 7;
            p.lobbyLoadMembers = 7; p.lobbyLoadDeadline = 120; p.BeginHostFloor(f); p.Stand(f);
            p.AddPeer(1); p.AddPeer(2);
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(1, p.fixtureLayoutHash), new PeerHandle { id = 1 });
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash), new PeerHandle { id = 2 });
            p.TickExplicitFloor(.1f);
            p.HandleFloorReady(p.Ready(2, p.fixtureLayoutHash, 1), new PeerHandle { id = 2 });
            Peer movedAfterBegin = p.SeatForSlot(2);
            p.peers.Remove(movedAfterBegin.handle);
            movedAfterBegin.handle = new PeerHandle { id = 22 };
            p.peers[movedAfterBegin.handle] = movedAfterBegin;
            p.TickExplicitFloor(.1f);
            Check((p.lobbyLoadAcks & (1 << 2)) == 0, "a new connection on the same identity invalidates the old acknowledgement");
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
            FloorFixturePrefix prefix = delegate(ref bool entered) { return LoadCustomLevelHook("tt_sewer", ref entered); };
            Check(!SimulateNativeFloorLoad(prefix, delegate { throw new InvalidOperationException("checkpoint must skip native"); }, out state)
                && p.currentFloorDescriptor == null && p.checkpointBegins == 1, "host checkpoint transaction precedes custom floor mutation");
            p.fixtureCheckpoint = false;
            bool capturedBeforeNative = false;
            bool ran = SimulateNativeFloorLoad(prefix, delegate(bool entered) {
                capturedBeforeNative = entered && p.currentFloorDescriptor.scene == "tt_sewer" && p.nativeFloorLoadDepth == 1;
                GameManager.Instance.LoadCustomLevel("tt_sewer");
            }, out state);
            Check(ran && state && capturedBeforeNative, "host authorized custom load captures destination before native call");
            Check(p.nativeFloorLoadDepth == 0 && p.afterLoad == 1, "host custom load unwinds after postfix and finalizer dispatch");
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
        // #237 描述符前移：只在这里验证"产品的前移判定 + 发送形状 + 幂等"，不复制算法。
        private static void EarlyDescriptor()
        {
            // ① 检查点路径关闭 ⇒ 允许前移：一包，形状与 BroadcastSessionState 相同，且不动主机自身状态。
            EtgMultiplayerPlugin p = New(true); p.recoveryRuntimeEnabled = false;
            p.sessionEpoch = 42; p.hostFloorCounter = 1; p.hostSeed = 123; p.AddPeer(1);
            p.TryEarlyFloorDescriptor(false, "tt_sewer");
            Check(p.sent.Count == 1 && p.sent[0].Length == 36 && p.sent[0][4] == 0x0B
                && BitConverter.ToUInt32(p.sent[0], 8) == 42 && BitConverter.ToInt32(p.sent[0], 12) == 2
                && BitConverter.ToInt32(p.sent[0], 16) == 125 && BitConverter.ToInt32(p.sent[0], 20) == 2
                && Encoding.ASCII.GetString(p.sent[0], 28, p.sent[0][6]) == "tt_sewer",
                "early descriptor carries the same epoch/generation/seed/scene as BeginHostFloor would");
            Check(p.currentFloorDescriptor == null && p.hostFloorCounter == 1 && !p.hostFloorLoading,
                "early descriptor never mutates the host's own floor state");
            // ② 同一 epoch+generation 只前移一次（重复触发不再发包）。
            p.TryEarlyFloorDescriptor(false, "tt_sewer");
            Check(p.sent.Count == 1, "early descriptor is idempotent for the same epoch and generation");
            // ③ 检查点屏障可能会跑 ⇒ 拒绝前移，并且要留一条有界原因行。
            p = New(true); p.sessionEpoch = 42; p.hostFloorCounter = 1; p.hostSeed = 123; p.AddPeer(1);
            p.TryEarlyFloorDescriptor(false, "tt_sewer");
            Check(p.sent.Count == 0 && p.logs.Exists(delegate(string line) { return line.Contains("FLOOR-DESCRIPTOR-EARLY-SKIP"); }),
                "checkpoint barrier keeps the descriptor at BeginHostFloor and says why");
            // ④ 首层（世代 1）带着大厅冻结掩码，永远不前移。
            p = New(true); p.recoveryRuntimeEnabled = false; p.hostFloorCounter = 0; p.AddPeer(1);
            p.TryEarlyFloorDescriptor(true, null);
            Check(p.sent.Count == 0, "first floor or lobby descriptor is never moved ahead of BeginHostFloor");
            // ⑤ Boss Rush 的目的地不来自 dungeonFloors[nextLevelIndex]，不前移。
            p = New(true); p.recoveryRuntimeEnabled = false; p.hostFloorCounter = 1; p.AddPeer(1);
            GameManager.Instance.CurrentGameMode = (GameManager.GameMode)BossRushRoutes.Normal;
            p.TryEarlyFloorDescriptor(true, null);
            Check(p.sent.Count == 0, "boss rush route never uses the ordinary early descriptor");
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.NORMAL;
            // ⑥ 引擎已经在加载 ⇒ 这次请求根本不会走到 LoadNextLevel，不前移。
            p = New(true); p.recoveryRuntimeEnabled = false; p.hostFloorCounter = 1; p.AddPeer(1);
            GameManager.Instance.IsLoadingLevel = true;
            p.TryEarlyFloorDescriptor(true, null);
            Check(p.sent.Count == 0, "early descriptor is never sent while the engine is already loading");
            GameManager.Instance.IsLoadingLevel = false;
        }
        public static int Main()
        {
            Case("routes",Routes); Case("admission",Admission); Case("native-readiness",NativeReadiness);
            Case("loading",Loading); Case("supersession-resume",SupersessionAndResume); Case("route-chains",RouteChains);
            Case("peer-acks",PeerAcks); Case("chunk-faults",ChunkFaults); Case("lobby-locks",LobbyAndLocks);
            Case("early-descriptor",EarlyDescriptor);
            Case("client-lobby-barrier",ClientLobbyBarrier); Case("lobby-seat-reservation",LobbySeatReservation);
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
