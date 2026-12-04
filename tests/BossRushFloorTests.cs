using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public readonly MethodInfo Method;
        public HarmonyMethod(MethodInfo method) { if (method == null) throw new Exception("Missing hook"); Method = method; }
        public HarmonyMethod(Type type, string name) : this(type.GetMethod(name)) { }
    }
    public static class AccessTools { public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); } }
    public sealed class Harmony
    {
        public readonly List<string> targets = new List<string>();
        public readonly Dictionary<string, MethodInfo> finalizers = new Dictionary<string, MethodInfo>();
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null)
        { targets.Add(method.Name); if (finalizer != null) finalizers.Add(method.Name, finalizer.Method); }
    }
}
public class DungeonFlowLevelEntry { public bool forceUseIfAvailable; public string flowPath; }
public class GameLevelDefinition
{
    public string dungeonPrefabPath, dungeonSceneName;
    public List<DungeonFlowLevelEntry> flowEntries = new List<DungeonFlowLevelEntry>();
}
public class DungeonData { public List<object> rooms = new List<object>(); }
public class Dungeon { public DungeonData data = new DungeonData(); }
namespace Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
public class PlayerController
{
    public object CurrentRoom = new object(), specRigidbody = new object();
    public bool IsFalling, inputReady = true;
    public bool IsGhost;
    public HealthHaver healthHaver = new HealthHaver();
    public void SetInputOverride(string value) { inputReady = false; }
}
public class HealthHaver { public bool IsAlive = true; }
public static class SceneManager { public static void LoadScene(string scene) { } public static Scene GetActiveScene() { return new Scene(); } }
public class Scene { public string name = "tt_castle"; }
public class Pixelator { public static Pixelator Instance = new Pixelator(); public void FadeToBlack(float delay) { } }
public partial class GameManager
{
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public static GameManager Instance;
    public GameMode CurrentGameMode;
    public bool IsLoadingLevel, IsFoyer, m_loadingLevel;
    public int LastShortcutFloorLoaded;
    public bool IsLoadingFirstShortcutFloor;
    public PlayerController PrimaryPlayer = new PlayerController();
    public Dungeon Dungeon = new Dungeon();
    public List<GameLevelDefinition> dungeonFloors = new List<GameLevelDefinition>();
    public List<GameLevelDefinition> customFloors = new List<GameLevelDefinition>();
    public GameLevelDefinition last = new GameLevelDefinition();
    public string calledFlow, calledPrefab, calledScene;
    public int calls;
    public int nextIndex { get { return nextLevelIndex; } }
    private int nextLevelIndex;
    public Action onLoad;
    public GameLevelDefinition GetLastLoadedLevelDefinition() { return last; }
    public static bool SKIP_FOYER, IsCoopPast, IsGunslingerPast;
    public static bool HasInstance { get { return Instance != null; } }
    public string InjectedLevelName, InjectedFlowPath;
    public RunData RunData = new RunData();
    public GameLevelDefinition GetLevelDefinitionFromName(string scene)
    { return dungeonFloors.Find(level => level.dungeonSceneName == scene) ?? customFloors.Find(level => level.dungeonSceneName == scene); }
    public void SetNextLevelIndex(int value) { nextLevelIndex = value; }
    public void LoadCustomFlowForDebug(string flowpath, string dungeonPrefab, string sceneName)
    { calls++; calledFlow = flowpath; calledPrefab = dungeonPrefab; calledScene = sceneName; if (onLoad != null) onLoad(); }
    public void DelayedLoadNextLevel(float delay) { LoadNextLevel(); }
    public void LoadMainMenu() { calls++; calledFlow = calledScene = null; }
    public void NativeTarget(int target) { InstantLoadBossRushFloor(target); }
    public void FlushAudio() { }
    public void ClearPerLevelData() { }
    public void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } }
    public IEnumerator LoadNextLevelAsync_CR(GameLevelDefinition definition)
    {
        calls++; calledFlow = string.IsNullOrEmpty(InjectedFlowPath) ? null : InjectedFlowPath; InjectedFlowPath = null;
        calledScene = definition.dungeonSceneName; calledPrefab = definition.dungeonPrefabPath;
        last = definition; if (onLoad != null) onLoad(); IsLoadingLevel = m_loadingLevel = false;
        yield break;
    }
    public IEnumerator LoadLevelByIndex(int target) { SetNextLevelIndex(target); yield break; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int Magic = 123;
        private const byte MsgFloorDescriptor = 11;
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted, IsClient, followingHostLoad, hosting, hostFloorLoading, nextFloorRestartsRun;
        private int nativeFloorLoadDepth, hostFloorCounter, hostSeed = 50, myFloor, lastFollowedFloor, sessionSeedCache;
        private uint sessionEpoch = 42;
        private FloorDescriptor currentFloorDescriptor, captured, clientLoadingFloor;
        private PlayerController networkRestartLockedPlayer;
        private static readonly FieldInfo NativeNextFloor = typeof(GameManager).GetField("nextLevelIndex",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private bool checkpointIntercept, clientHostResumeRequired, clientRecoveryRequired, networkRestartInputHeld;
        private bool lobbyGameplayBegun, lobbyGameplayBeginSeen, pendingStartSeen, hasPendingRoomSeal;
        private bool clientHotJoinWarpPending;
        private int clientHotJoinWarpFloor;
        private string linkError;
        private object pendingClientJournal;
        private byte lobbyLoadMembers;
        private float lobbyLoadDeadline, lobbyLoadStartedAt, followLoadTimer, floorReadySendTimer;
        private int mutations, checkpointCalls, beginCalls, afterLoad;
        // Route-only fixture identities; the extracted admission initializer still executes.
        private struct PeerHandle { }
        private PeerHandle manualPeer, clientFloorWaitHost;
        private Guid wireSessionId, clientFloorWaitWire;
        private byte mySlot, clientFloorWaitSlot;
        private FloorDescriptor clientFloorWait;
        private Guid runId, runBranchId;
        private byte clientArkReset, pendingArkReset, teamCloneSlot;
        private bool clientRecoveryApplied, localDowned;
        private float clientFloorWaitStartedAt;
        private bool clientFloorNativeWaitStarted, clientFloorWaitFailed;
        private static class Time { public static float unscaledTime = 10f, realtimeSinceStartup = 10f; }
        private static class FoyerLobbyRules { public static int Count(byte mask) { int n = 0; for (; mask != 0; mask >>= 1) n += mask & 1; return n; } }
        private static int DerivedSeed(int seed, int floor) { return seed + floor; }
        private bool TryBeginHostCheckpoint(FloorDescriptor floor, bool next, string custom)
        { checkpointCalls++; captured = floor; return checkpointIntercept; }
        private void BeginHostFloor(FloorDescriptor floor) { beginCalls++; captured = floor; }
        private static bool NativePlayerInputReady(PlayerController player) { return player.inputReady; }
        private void OnAfterLoadNextLevel() { afterLoad++; }
        public static bool ClientDelayedFloorGuard() { return true; }
        private void TraceFloorTransition(string stage, bool terminal) { }
        private void BeginBlankFloorNamespace(int oldFloor, int newFloor) { }
        private void ReleaseClientCheckpoint() { }
        private void ResetClientRecoveryForEpoch(uint epoch) { }
        private void ResetRemotePoseState(string reason) { }
        private void ResetCombatSession() { }
        private void ResetFloorDescriptors() { currentFloorDescriptor = null; }
        private void LogBoth(string value) { }
        private void PrepareCoopFloorLoad(int floor) { }
        private void ClearEnemies() { mutations++; }
        private void HoldLobbyLoadInput() { }
        private void InvalidateRemoteFloorPosition() { }
        private void BeginFloorTransitionTrace(FloorDescriptor floor) { }
        private void BeginClientFloorTiming(FloorDescriptor floor) { }
        private void ReleaseLobbyLoadInput() { }
        private void ResetIncomeState() { }
        private bool FlushRecoveryWrites(bool captureClient = true) { return true; }
        private void ResetHeartStorageFloor() { }
        private void ResetHeartStorageSession() { }
        private void ResetSequentialPastQueue() { }
        private static string MenuText(string english, string chinese) { return english; }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool value) { }
        private void ClearHeroSacrifice() { }
        private void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } }
        private IEnumerator PrepareLocalClone(int generation, byte slot) { yield break; }
        private void BeginLocalClone(int floor, byte selected) { }
        private const int MaxPeers = 3;
        private const string ResourcefulRatScene = "ss_resourcefulrat";
        private const int RatSolutionBytes = 6;
        private static bool ValidRatSolution(byte[] solution) { return solution != null && solution.Length == RatSolutionBytes; }
        private static byte[] CaptureRatSolution() { return new byte[RatSolutionBytes]; }
        private static void RequireRatSolution(FloorDescriptor floor) { }
        private sealed class Peer { public int assignedSlot; public Guid processIdentity; public object handle; }
        private sealed class HostCheckpointBarrier
        {
            public FloorDescriptor floor;
            public bool next;
            public string custom;
            public Guid id;
            public Dictionary<int, Peer> roster = new Dictionary<int, Peer>();
            public Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }
        private HostCheckpointBarrier hostCheckpointBarrier;
        private HostCheckpoint pendingHostCheckpoint;
        private bool checkpointLoadBypass, CheckpointLocalBlocked, assemblyFails;
        private int protectionReleases, checkpointErrors;
        private Guid participantId;
        private const byte CheckpointRelease = 1, CheckpointCancel = 2;
        private readonly List<byte> releases = new List<byte>();
        private void SetHostCheckpointError(string error) { checkpointErrors++; }
        private void ReleaseRecoveryProtection() { protectionReleases++; }
        private byte[] BuildCheckpointPacket(byte kind, byte slot, uint epoch, int floor, Guid id,
            Guid participant, Guid process, byte[] payload, int offset) { return new byte[] { kind }; }
        private void SendTo(byte[] packet, object handle) { releases.Add(packet[0]); }

        private static int checks;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) throw new Exception("FAIL: " + name); }
        private static void Fresh()
        {
            Instance = new EtgMultiplayerPlugin { sessionStarted = true, hosting = true };
            GameManager.Instance = new GameManager();
            GameManager.IsCoopPast = GameManager.IsGunslingerPast = false;
            GameStatsManager.Instance = new GameStatsManager();
            GameManager.Instance.Dungeon.data.rooms.Add(GameManager.Instance.PrimaryPlayer.CurrentRoom);
        }
        private static FloorDescriptor Floor(byte mode, int next, string scene)
        { return new FloorDescriptor { epoch = 42, generation = 2, seed = 100, nextIndex = next, scene = scene, bossRushMode = mode }; }

        public static int Main(string[] args)
        {
            try
            {
                Fresh();
                HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
                Instance.InstallBossRushFloorHooks(harmony);
                Check(harmony.targets.Contains("LoadCustomFlowForDebug")
                    && harmony.targets.Contains("DelayedLoadBossrushFloor")
#if NATIVE_FLOOR_FINALIZER
                    && harmony.finalizers.ContainsKey("LoadCustomFlowForDebug")
                    && harmony.finalizers["LoadCustomFlowForDebug"].Name == "NativeFloorLoadFinalizer"
#endif
                    , "native Boss Rush hooks installed");
                foreach (byte mode in new byte[] { 2, 3 })
                {
                    int count = mode == 2 ? 5 : 8;
                    for (int target = 1; target <= count; target++)
                    {
                        Fresh();
                        GameManager gm = GameManager.Instance;
                        gm.CurrentGameMode = (GameManager.GameMode)mode;
                        // Execute the decompiled native dispatcher as the independent route oracle.
                        gm.NativeTarget(target);
                        string scene = gm.calledScene, flow = gm.calledFlow, prefab = gm.calledPrefab;
                        int next;
                        Check(BossRushRoutes.TryDescribe(mode, flow, prefab, scene, out next)
                            && next == target + 1, "native route mapping " + mode + "/" + target);
                        FloorDescriptor floor = Floor(mode, next, scene);
                        gm.dungeonFloors.Add(new GameLevelDefinition { dungeonSceneName = scene, dungeonPrefabPath = prefab });
                        Check(FloorDestinationAvailable(floor, gm), "native destination available including super final");
                        Check(!BossRushRoutes.TryDescribe(mode, "untrusted/" + flow, prefab, scene, out next), "arbitrary flow rejected");
                        byte[] packet = BuildFloorDescriptor(floor);
                        Check(packet[27] == mode, "wire preserves mode");
                        Instance.IsClient = true;
                        Instance.DispatchFixtureFloorDescriptor(packet);
                        Check(Instance.currentFloorDescriptor != null
                            && Instance.currentFloorDescriptor.bossRushMode == mode
                            && Instance.currentFloorDescriptor.nextIndex == target + 1
                            && Instance.currentFloorDescriptor.scene == scene, "receiver preserves native destination");
                        gm.CurrentGameMode = GameManager.GameMode.NORMAL;
                        gm.calls = 0;
                        InvokeNativeFloorDestination(floor);
                        Check(gm.calls == 1 && gm.calledFlow == flow && gm.calledPrefab == prefab && gm.calledScene == scene
                            && gm.nextIndex == target + 1 && (byte)gm.CurrentGameMode == mode, "follow uses native flow not ordinary scene");
                        gm.last = gm.dungeonFloors[0];
                        Check(!NativeFloorReady(floor) && !FloorAlreadyStandsHere(floor), "ordinary same scene is not Boss Rush ready");
                        gm.last.flowEntries.Add(new DungeonFlowLevelEntry { forceUseIfAvailable = true, flowPath = flow });
                        Check(NativeFloorReady(floor) && FloorAlreadyStandsHere(floor), "forced native flow ready");
                        gm.last.flowEntries[0].forceUseIfAvailable = false;
                        Check(!NativeFloorReady(floor), "unforced flow is not ready");
                        gm.last.flowEntries[0].forceUseIfAvailable = true;
                        gm.last.flowEntries[0].flowPath = "other";
                        Check(!NativeFloorReady(floor), "wrong flow is not ready");
                        gm.last.flowEntries[0].flowPath = flow;
                        gm.CurrentGameMode = GameManager.GameMode.NORMAL;
                        Check(!NativeFloorReady(floor), "wrong native mode is not ready");
                        gm.CurrentGameMode = (GameManager.GameMode)mode;
                        gm.PrimaryPlayer.inputReady = false;
                        Check(!NativeFloorReady(floor) && FloorAlreadyStandsHere(floor), "resume preserves native input lock semantics");
                    }
                }
                foreach (byte mode in new byte[] { 1, 6, 255 })
                    Reject(Floor(mode, 2, "tt_castle"), "unknown mode rejected before state change");
                Reject(Floor(2, 3, "tt_castle"), "wrong scene index rejected before state change");
                Reject(Floor(2, 7, "tt_forge"), "normal out of range rejected before state change");
                Reject(Floor(3, 10, "tt_bullethell"), "super out of range rejected before state change");
                Fresh();
                GameManager.Instance = null;
                Instance.IsClient = true;
                Instance.DispatchFixtureFloorDescriptor(BuildFloorDescriptor(Floor(2, 9, "tt_castle")));
                Check(Instance.mutations == 0, "invalid route rejected without GameManager");
                Fresh();
                FloorDescriptor ordinary = Floor(0, 1, "tt5");
                GameManager.Instance.last = new GameLevelDefinition { dungeonSceneName = "tt5", dungeonPrefabPath = "Base_Gungeon" };
                GameManager.Instance.dungeonFloors.Add(GameManager.Instance.last);
                GameManager.Instance.SetNextLevelIndex(1);
                Check(NativeFloorReady(ordinary), "ordinary readiness unchanged");
                InvokeNativeFloorDestination(ordinary);
                Check(GameManager.Instance.calledScene == "tt5" && GameManager.Instance.calledFlow == null,
                    "ordinary follow unchanged");
                CheckHook();
                CheckBarrier();
                CheckOrdinaryRush();
                CheckOrdinaryCheckpoints();
                CheckOrdinaryPastCheckpoints();
                CheckNativeLoaderIl(args[0]);
                Console.WriteLine("BOSSRUSH-FLOORS checks=" + checks + " failures=0 nativeUnityExecution=false");
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
        }
        private static void Reject(FloorDescriptor floor, string name)
        {
            Fresh();
            Instance.IsClient = true;
            Instance.DispatchFixtureFloorDescriptor(BuildFloorDescriptor(floor));
            Check(Instance.currentFloorDescriptor == null && Instance.mutations == 0, name);
        }
        private static bool SimulateBossRushFlow(GameManager manager, string flow, string prefab, string scene, out bool state)
        {
            return SimulateNativeFloorLoad(delegate(ref bool entered) {
                return BossRushFlowPrefix(manager, flow, prefab, scene, ref entered);
            }, delegate { manager.LoadCustomFlowForDebug(flow, prefab, scene); }, out state);
        }
        private static void CheckHook()
        {
            Fresh();
            GameManager gm = GameManager.Instance;
            gm.CurrentGameMode = GameManager.GameMode.BOSSRUSH;
            bool state = false;
            bool capturedBeforeNative = false;
            gm.onLoad = delegate { capturedBeforeNative = Instance.nativeFloorLoadDepth == 1 && Instance.captured != null; };
            Check(SimulateBossRushFlow(gm, "Bossrush_01_Castle", "Base_Castle", "tt_castle", out state)
                && state && Instance.beginCalls == 1 && Instance.captured.bossRushMode == 2
                && Instance.captured.nextIndex == 2 && Instance.captured.epoch == 42
                && Instance.captured.generation == 1 && Instance.captured.seed == 51 && capturedBeforeNative
                && Instance.nativeFloorLoadDepth == 0 && Instance.afterLoad == 1, "host authorizes native Boss Rush before generation");
            Fresh(); gm = GameManager.Instance; gm.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
            Instance.checkpointIntercept = true; state = false;
            Check(!SimulateBossRushFlow(gm, "Bossrush_06_BulletHell", "Base_BulletHell", "tt_bullethell", out state)
                && !state && Instance.beginCalls == 0 && Instance.captured.bossRushMode == 3
                && Instance.captured.nextIndex == 9 && gm.calls == 0 && Instance.afterLoad == 0, "checkpoint retains super destination before defer");
            Fresh(); gm = GameManager.Instance; Instance.IsClient = true;
            Check(!SimulateBossRushFlow(gm, "", "", "", out state) && Instance.checkpointCalls == 0 && gm.calls == 0,
                "client cannot start independent native flow");
            Instance.followingHostLoad = true;
            Check(SimulateBossRushFlow(gm, "", "", "", out state) && !state && Instance.afterLoad == 1
                && gm.calls == 1 && Instance.nativeFloorLoadDepth == 0, "authorized client follows");
            Fresh(); gm = GameManager.Instance; gm.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
            Instance.hostFloorLoading = true;
            Check(!SimulateBossRushFlow(gm, "Bossrush_06_BulletHell", "Base_BulletHell", "tt_bullethell", out state),
                "duplicate host load refused");
            Fresh(); gm = GameManager.Instance;
            Check(SimulateBossRushFlow(gm, "other", "", "", out state) && Instance.beginCalls == 0,
                "unrelated native flow is not misclassified");
            Instance.sessionStarted = false;
            Check(SimulateBossRushFlow(gm, "", "", "", out state), "offline game unchanged");
        }
        private static void CheckBarrier()
        {
            foreach (bool captured in new bool[] { false, true })
                foreach (bool assembleFail in new bool[] { false, true })
                    foreach (bool loadFail in new bool[] { false, true })
                    {
                        Fresh();
                        EtgMultiplayerPlugin p = Instance;
                        p.assemblyFails = assembleFail;
                        p.hostCheckpointBarrier = new HostCheckpointBarrier { floor = Floor(3, 9, "tt_bullethell"), custom = "tt_bullethell", id = Guid.NewGuid() };
                        PrepareCheckpointPlayers(p.hostCheckpointBarrier);
                        p.hostCheckpointBarrier.roster[1] = new Peer { assignedSlot = 1 };
                        bool bypassObserved = false;
                        GameManager.Instance.onLoad = delegate {
                            bypassObserved = p.checkpointLoadBypass && p.hostCheckpointBarrier == null;
                            if (loadFail) throw new Exception("native");
                        };
                        p.CompleteCheckpointBarrier(captured);
                        Check(GameManager.Instance.calls == 1 && GameManager.Instance.calledFlow == "Bossrush_06_BulletHell",
                            "checkpoint completion preserves Boss Rush on every outcome");
                        Check(bypassObserved && !p.checkpointLoadBypass && p.protectionReleases == 1,
                            "checkpoint bypass unwinds on every outcome");
                        bool saved = captured && !assembleFail;
                        Check((p.pendingHostCheckpoint != null) == saved && p.releases.Count == 1
                            && p.releases[0] == (saved ? CheckpointRelease : CheckpointCancel),
                            "checkpoint receipt matches actual capture");
                        Check(p.checkpointErrors == ((captured && assembleFail ? 1 : 0) + (loadFail ? 1 : 0)),
                            "checkpoint failures stay visible");
                    }
            foreach (bool next in new bool[] { false, true })
            {
                Fresh();
                InstallOrdinaryLevels();
                GameManager.Instance.SetNextLevelIndex(2);
                Instance.hostCheckpointBarrier = new HostCheckpointBarrier { floor = Floor(0, 3, "tt5"), next = next, custom = "tt5" };
                Instance.CompleteCheckpointBarrier(false);
                Check(GameManager.Instance.calledScene == "tt5" && GameManager.Instance.nextIndex == 3,
                    "ordinary checkpoint completion unchanged");
            }
        }
    }
}
