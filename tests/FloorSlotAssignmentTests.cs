using System;
using System.Collections.Generic;
using UnityEngine;

// Offline source-slice fixture, not Unity execution. The runner supplies the actual
// SlotAssign branch, wire acceptance, descriptor admission, waiter, Tick and reset.
// Native load/completion, host snapshot, layout hash, recovery, trace and transport
// are explicit boundaries below. Only the product Tick can publish FloorReady.
namespace UnityEngine
{
    public struct Vector3 { public static Vector3 zero { get { return new Vector3(); } } }
    public static class Time { public static float realtimeSinceStartup, unscaledTime; }
}
public class PlayerController
{
    public sealed class Health { public bool IsAlive = true; }
    public Health healthHaver = new Health();
    public bool IsGhost;
    public readonly HashSet<string> Locks = new HashSet<string>();
    public void SetInputOverride(string key) { Locks.Add(key); }
    public void ClearInputOverride(string key) { Locks.Remove(key); }
}
public class GameLevelDefinition
{
    public string dungeonSceneName, dungeonPrefabPath;
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public static bool IsCoopPast, IsGunslingerPast;
    public PlayerController PrimaryPlayer = new PlayerController();
    public readonly List<GameLevelDefinition> dungeonFloors = new List<GameLevelDefinition>();
    public string InjectedLevelName;
    public GameMode CurrentGameMode;
    public byte LastShortcutFloorLoaded;
    public bool IsLoadingFirstShortcutFloor;
    private int nextLevelIndex;
    public bool IsLoadingLevel, IsFoyer, InputReady;
    public string QueuedScene, LoadedScene;
    public int QueuedNext, LoadedNext, NativeLoads;
    public void SetNextLevelIndex(int index) { nextLevelIndex = index; }
    public int ReadNextLevelIndex() { return nextLevelIndex; }
    public GameLevelDefinition GetLevelDefinitionFromName(string scene)
    {
        return new GameLevelDefinition { dungeonSceneName = scene, dungeonPrefabPath = "fixture-prefab" };
    }
    public static Dungeonator.DungeonData.Direction[] RatNative = { Dungeonator.DungeonData.Direction.NORTH,
        Dungeonator.DungeonData.Direction.EAST, Dungeonator.DungeonData.Direction.SOUTH,
        Dungeonator.DungeonData.Direction.NORTH, Dungeonator.DungeonData.Direction.EAST,
        Dungeonator.DungeonData.Direction.WEST };
    public static Dungeonator.DungeonData.Direction[] GetResourcefulRatSolution() { return RatNative; }
    public void BeginLoad(string scene)
    {
        NativeLoads++; IsLoadingLevel = true; InputReady = false;
        QueuedScene = scene; QueuedNext = nextLevelIndex;
    }
    public void FinishLoad()
    {
        LoadedScene = QueuedScene; LoadedNext = QueuedNext;
        QueuedScene = null; IsLoadingLevel = false;
        // The native input gate remains closed until the case explicitly opens it.
    }
}
namespace Dungeonator
{
    public class DungeonData
    {
        public enum Direction { NORTH, NORTHEAST, EAST, SOUTHEAST, SOUTH, SOUTHWEST, WEST, NORTHWEST }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void RepublishLocalDoctorPresentation() { }
        private const uint Magic = 0x4D475445;
        private const int MaxPeers = 3, PacketSize = 24;
        private const byte MsgSlotAssign = 0x03, MsgRoomSeal = 0x20;
        private const float GenAuthorityWaitSeconds = 90f;
        private struct PeerHandle : IEquatable<PeerHandle>
        {
            public int id;
            public bool Equals(PeerHandle other) { return id == other.id; }
        }
        private bool IsClient = true, sessionStarted, hosting, clonePreparationPending;
        private static EtgMultiplayerPlugin FixtureInstance;
        private static EtgMultiplayerPlugin Instance { get { return FixtureInstance; } }
        private bool followingHostLoad, pendingStartSeen, pendingFoyerRestart, generationAssemblyOpen;
        private long pastEnterLogged;
        private bool clientTeamEntryGranted, clientHostResumeRequired, clientHostResumePrepared, clientRecoveryRequired;
        private uint clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch, sessionEpoch;
        private int myFloor, lastFollowedFloor, sessionSeedCache, blankTransactionCounter, hostFloorCounter;
        private bool RatMazeBaselineReady { get { return true; } }
        private int ratMazeRecoveryResets;
        private void ResetRatMazeRecoveryBaseline() { ratMazeRecoveryResets++; }
        private byte mySlot, lastSentIdentity;
        private Guid participantId = new Guid("11111111-2222-3333-4444-555555555555");
        private Guid wireSessionId, localIncarnationId;
        private uint localOriginBinding, connectionNonce;
        private readonly List<int> originBindings = new List<int>();
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private object pendingClientJournal;
        private float followLoadTimer;
        private bool clientRecoveryApplied;
        private bool localDowned, clientRecoveryArkFactoryReset;
        private Guid runId, runBranchId;
        private void ResetIncomeState() { }
        private int clientGenAuthorityWaitStartFloor = -1;
        private float clientGenAuthorityWaitStartAt;
        private string linkError;
        private bool fixtureSnapshotReady, fixtureRecoveryReady = true, fixtureContinuationReady = true;
        private bool fixtureLeaveCompletes;
        private uint fixtureLayoutHash = 0x12345678;
        private int clearEnemies, revivalClears, recoveryBarriers, rotations, crystalClears, remoteRemovals;
        private int menuReturns, layoutReads;
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private static readonly Guid WireA = new Guid("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        private static readonly Guid WireB = new Guid("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");

        // Packet shape and configured-host dispatch are outside this branch slice.
        // All test SlotAssign packets have the current complete 45-byte shape.
        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] bytes = new byte[16]; Array.Copy(packet, offset, bytes, 0, bytes.Length);
            return new Guid(bytes);
        }
        private void RotateLocalIncarnation(string reason) { rotations++; }
        private void ClearStatusCrystals() { crystalClears++; }
        private void ResetRemotePoseState(string reason) { }
        private void BeginRecoveryBarrier(string reason, ushort floor) { recoveryBarriers++; }
        private void RemoveRemotePlayer(int slot) { remoteRemovals++; }
        private void LogBoth(string text) { logs.Add(text); }
        private void LogCritical(string text) { LogBoth(text); }
        private void ClearBossRevival() { revivalClears++; }
        private void ClearChestRevival() { revivalClears++; }
        private void ClearCookieRevival() { revivalClears++; }
        private void SetCoopChestMode(bool enabled) { revivalClears++; }
        private void ClearHeroSacrifice() { revivalClears++; }
        private void ClearEnemies() { clearEnemies++; }
        private void BeginBlankFloorNamespace(int previous, int next) { }
        private void ReleaseClientCheckpoint() { }
        private void ResetClientRecoveryForEpoch(uint epoch)
        {
            clientHostResumeRequired = clientHostResumePrepared = clientRecoveryRequired = false;
        }
        private void ResetCombatSession() { }
        private void PrepareCoopFloorLoad(int generation) { }
        private object PrepareLocalClone(int generation, byte slot) { return new object(); }
        private void StartCoroutine(object request) { }
        private void InvalidateRemoteFloorPosition() { }
        private void BeginClientFloorTiming(FloorDescriptor floor) { }
        private void BeginFloorTransitionTrace(FloorDescriptor floor) { }
        private void TraceFloorTransition(string stage, bool force = false) { logs.Add("trace=" + stage); }
        private void ClearNativeGenerationTrace() { }
        private string NativeGenerationTraceSummary() { return "offline-native-boundary"; }
        private void ClearGenAuthority() { fixtureSnapshotReady = false; clientGenAuthorityWaitStartFloor = -1; }
        private void CancelCheckpointTransactions() { }
        private void ClearDeferredFloorRequests(string reason) { }
        private void ConsumeDeferredFloorRequests(int generation, string reason) { }
        private void TickLayoutBarrier() { }
        private void TickLobbyLoadBarrier() { }
        private void LogHostFloorTiming() { }
        private void LogClientFloorTimingLoadEnd() { }
        private void LogClientFloorTimingReadySent() { }
        private static bool FloorDestinationAvailable(FloorDescriptor floor, GameManager gm) { return true; }
        private static class BossRushRoutes
        {
            public static bool ValidDestination(byte mode, int next, string scene) { return true; }
        }
        private static class FoyerLobbyRules
        {
            public static int Count(byte mask) { return 2; }
        }
        private static readonly string[] PastSceneNames = { };
        private static void ResetArkPlayer(PlayerController player, byte reset) { }
        private static bool FloorAlreadyStandsHere(FloorDescriptor floor)
        {
            GameManager gm = GameManager.Instance;
            return gm != null && !gm.IsLoadingLevel && gm.LoadedScene == floor.scene && gm.LoadedNext == floor.nextIndex;
        }
        private static bool NativeFloorReady(FloorDescriptor floor)
        {
            return FloorAlreadyStandsHere(floor) && GameManager.Instance.InputReady;
        }
        private static string NativeFloorReadyBreakdown(FloorDescriptor floor) { return "offline-native-boundary"; }
        private bool ClientGenAuthorityReadyForFloor(int generation) { return fixtureSnapshotReady; }
        private bool ClientGenAuthorityPendingForFloor(int generation) { return false; }
        private bool PrepareHostContinuationForFloorLoad(bool loading) { return fixtureContinuationReady; }
        private bool PrepareRecoveryForFloorLoad() { return fixtureRecoveryReady; }
        private void InitializeSeed(int seed) { sessionSeedCache = seed; }
        private void InvokeNativeFloorDestination(FloorDescriptor floor) { GameManager.Instance.BeginLoad(floor.scene); }
        private void InvokeNativeCoopRestart(FloorDescriptor floor) { InvokeNativeFloorDestination(floor); }
        private uint LocalLayoutHash() { layoutReads++; return fixtureLayoutHash; }
        private void WriteLayoutHashToFloorReady(byte[] packet) { BitConverter.GetBytes(LocalLayoutHash()).CopyTo(packet, 16); }
        private void HandleRoomSeal(byte[] packet) { }
        private static byte[] BuildPacket(byte type, byte slot, Vector3 position, byte flags = 0)
        {
            byte[] packet = new byte[24]; BitConverter.GetBytes(Magic).CopyTo(packet, 0);
            packet[4] = type; packet[5] = slot; packet[6] = flags; return packet;
        }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void LeaveMultiplayerToMainMenu()
        {
            menuReturns++;
            // Teardown completion is an external native boundary. Failure-latch cases
            // keep it pending; the completed-leave case invokes the actual reset.
            if (fixtureLeaveCompletes) { ResetFloorDescriptors(); sessionStarted = false; mySlot = 0; }
        }

        private static void Clock(float time) { Time.realtimeSinceStartup = Time.unscaledTime = time; }
        private static EtgMultiplayerPlugin NewClient()
        {
            Clock(0); GameManager.Instance = new GameManager();
            FixtureInstance = new EtgMultiplayerPlugin();
            return FixtureInstance;
        }
        private static FloorDescriptor Descriptor(int generation = 1, uint epoch = 42)
        {
            return new FloorDescriptor { epoch = epoch, generation = generation, seed = 123 + generation,
                nextIndex = generation + 1, scene = generation == 1 ? "tt_castle" : generation == 2 ? "tt5" : "tt_mines" };
        }
        private static byte[] RatSolution()
        {
            return new byte[] { 0, 2, 4, 0, 2, 6 };
        }
        private static FloorDescriptor RatDescriptor(int generation = 2, uint epoch = 42, byte[] solution = null)
        {
            return new FloorDescriptor { epoch = epoch, generation = generation, seed = 123 + generation,
                nextIndex = 3, scene = ResourcefulRatScene, ratSolution = solution ?? RatSolution() };
        }
        private void ReceiveDescriptor(FloorDescriptor floor) { AcceptFloorDescriptor(BuildFloorDescriptor(floor)); }
        private byte[] Slot(byte slot = 1, Guid? wire = null, uint binding = 7, Guid? identity = null)
        {
            byte[] packet = new byte[45]; packet[4] = MsgSlotAssign; packet[5] = slot; packet[44] = 1;
            (identity ?? participantId).ToByteArray().CopyTo(packet, 8);
            (wire ?? WireA).ToByteArray().CopyTo(packet, 24); BitConverter.GetBytes(binding).CopyTo(packet, 40);
            return packet;
        }
        private static int checks, failures;
        private static void Check(bool value, string label)
        {
            checks++; if (!value) failures++; Console.WriteLine((value ? "PASS " : "FAIL ") + label);
        }
        private static void Case(string name, Action action)
        {
            try { action(); } catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " threw " + error); }
        }
        private static void CompleteThroughTick(EtgMultiplayerPlugin p, string label)
        {
            GameManager gm = GameManager.Instance;
            p.TickExplicitFloor(0);
            Check(gm.NativeLoads == 1 && p.nativeDescriptorLoads == 1 && p.clientLoadingFloor != null && p.sent.Count == 0,
                label + " actual Tick invokes one native boundary, no premature Ready");
            p.TickExplicitFloor(0);
            Check(gm.NativeLoads == 1 && p.sent.Count == 0, label + " active native load does not repeat or send");
            gm.FinishLoad(); p.TickExplicitFloor(0);
            Check(p.sent.Count == 0 && p.clientLoadingFloor != null, label + " native input boundary still blocks Ready");
            gm.InputReady = true; p.fixtureLayoutHash = 0; p.TickExplicitFloor(0);
            Check(p.sent.Count == 0, label + " zero layout boundary blocks Ready");
            p.fixtureLayoutHash = 0x12345678; p.TickExplicitFloor(0);
            Check(p.lastFollowedFloor == p.myFloor && p.clientLoadingFloor == null && p.clientFloorWait == null
                && p.sent.Count == 1 && p.sent[0][4] == MsgFloorReady && p.sent[0][5] == p.mySlot
                && BitConverter.ToUInt32(p.sent[0], 8) == p.sessionEpoch
                && BitConverter.ToInt32(p.sent[0], 12) == p.myFloor
                && BitConverter.ToUInt32(p.sent[0], 16) == p.fixtureLayoutHash,
                label + " only actual completed Tick publishes current slot/epoch/floor/layout");
        }
        private static void NormalOrder()
        {
            EtgMultiplayerPlugin p = NewClient(); Clock(5); p.AcceptSlotAssignment(p.Slot());
            Check(p.mySlot == 1 && p.wireSessionId == WireA && p.clientFloorWait == null && p.clientTeamEntryGranted,
                "normal SlotAssign first does not invent a waiter");
            Check(p.ratMazeRecoveryResets == 1, "first SlotAssign requests one fresh maze baseline");
            Clock(10); p.ReceiveDescriptor(Descriptor()); FloorDescriptor waiter = p.clientFloorWait;
            Check(p.ClientFloorWaitMatches() && p.clientFloorWaitStartedAt == 10 && p.revivalClears == 5,
                "normal descriptor captures assigned identity exactly once");
            Clock(11); p.ReceiveDescriptor(Descriptor()); p.AcceptSlotAssignment(p.Slot());
            Check(p.clientFloorWait == waiter && p.clientFloorWaitStartedAt == 10 && p.revivalClears == 5,
                "normal same-generation and SlotAssign repeats do not restart waiter");
            Check(p.ratMazeRecoveryResets == 1, "ordinary SlotAssign repeats do not reset maze baseline");
            p.TickExplicitFloor(0); Check(GameManager.Instance.NativeLoads == 0 && p.sent.Count == 0,
                "normal missing host snapshot cannot load or publish Ready");
            p.fixtureSnapshotReady = true; CompleteThroughTick(p, "normal order");
        }
        private static void DescriptorFirst()
        {
            EtgMultiplayerPlugin p = NewClient(); Clock(10); p.ReceiveDescriptor(Descriptor());
            FloorDescriptor waiter = p.clientFloorWait;
            Check(p.clientFloorWaitSlot == 0 && p.clientFloorWaitWire == Guid.Empty && p.ClientFloorWaitMatches(),
                "descriptor-first captures the real preassignment identity");
            Clock(50); p.AcceptSlotAssignment(p.Slot());
            Check(p.clientFloorWait == waiter && p.currentFloorDescriptor == waiter && p.ClientFloorWaitMatches()
                && p.clientFloorWaitWire == WireA && p.clientFloorWaitSlot == 1 && p.clientFloorWaitStartedAt == 10
                && !p.clientFloorNativeWaitStarted && !p.clientFloorWaitFailed && p.revivalClears == 5,
                "descriptor-first legal assignment continues only wire/slot without resetting admission");
            Check(p.recoveryBarriers == 1 && p.rotations == 1 && p.crystalClears == 1 && p.remoteRemovals == 1,
                "descriptor-first preserves existing wire/binding/slot side effects");
            Clock(51); p.ReceiveDescriptor(Descriptor()); p.AcceptSlotAssignment(p.Slot());
            Check(p.clientFloorWait == waiter && p.ClientFloorWaitMatches() && p.clientFloorWaitStartedAt == 10
                && p.clearEnemies == 1 && p.revivalClears == 5 && p.recoveryBarriers == 1,
                "Descriptor SlotAssign same-generation Descriptor and repeated slot stay idempotent");
            p.fixtureRecoveryReady = false; p.fixtureSnapshotReady = true; p.TickExplicitFloor(0);
            Check(GameManager.Instance.NativeLoads == 0 && p.sent.Count == 0,
                "continued waiter does not bypass recovery boundary");
            p.fixtureRecoveryReady = true; CompleteThroughTick(p, "descriptor-first");
        }
        private static void AdmissionDeadline()
        {
            EtgMultiplayerPlugin p = NewClient(); Clock(10); p.ReceiveDescriptor(Descriptor());
            Clock(189.99f); p.AcceptSlotAssignment(p.Slot()); p.TickExplicitFloor(0);
            Check(p.menuReturns == 0 && !p.ClientFloorWaitExpired() && p.clientFloorWaitStartedAt == 10,
                "late first assignment leaves the original admission budget intact before expiry");
            Clock(190); p.TickExplicitFloor(0);
            Check(p.menuReturns == 1 && p.clientFloorWaitFailed && p.ClientFloorWaitExpired()
                && !p.ClientFloorWaitAllowsReady() && p.sent.Count == 0 && GameManager.Instance.NativeLoads == 0,
                "descriptor-first admission expires at original boundary rather than mismatch return");
            p.ReceiveDescriptor(Descriptor()); p.AcceptSlotAssignment(p.Slot());
            Check(p.clientFloorWaitFailed && p.clientFloorWaitStartedAt == 10 && p.revivalClears == 5,
                "retransmissions cannot revive failed admission");
        }
        private static void NativeInProgress()
        {
            EtgMultiplayerPlugin p = NewClient(); Clock(10); p.ReceiveDescriptor(Descriptor());
            p.fixtureSnapshotReady = true; Clock(20); p.TickExplicitFloor(0);
            FloorDescriptor loading = p.clientLoadingFloor; float logAt = p.clientNativeLoadLogAt;
            Check(loading != null && p.clientFloorNativeWaitStarted && p.clientFloorWaitStartedAt == 20,
                "descriptor-first native phase is started by actual preassignment Tick");
            p.clientNativeLoadErrors = 2; Clock(180); p.AcceptSlotAssignment(p.Slot());
            Check(p.ClientFloorWaitMatches() && p.clientLoadingFloor == loading && p.currentFloorDescriptor == loading
                && p.clientFloorNativeWaitStarted && !p.clientFloorWaitFailed && p.clientFloorWaitStartedAt == 20
                && p.clientNativeLoadStartedAt == 20 && p.clientNativeLoadLogAt == logAt && p.clientNativeLoadErrors == 2,
                "first assignment preserves the active native waiter and native timing/error fields");
            p.ReceiveDescriptor(Descriptor()); p.AcceptSlotAssignment(p.Slot()); p.TickExplicitFloor(0);
            Check(GameManager.Instance.NativeLoads == 1 && p.nativeDescriptorLoads == 1 && p.sent.Count == 0
                && p.clientFloorWaitStartedAt == 20 && p.revivalClears == 5,
                "in-flight repeats do not reload, renew native budget or clear revival");
            Clock(199.99f); p.TickExplicitFloor(0); Check(p.menuReturns == 0, "native original budget remains open before 200");
            Clock(200); p.TickExplicitFloor(0);
            Check(p.menuReturns == 1 && p.clientFloorWaitFailed && p.sent.Count == 0,
                "native original budget expires at 200 after late assignment");
            GameManager.Instance.FinishLoad(); GameManager.Instance.InputReady = true; p.TickExplicitFloor(1);
            Check(p.sent.Count == 0 && p.lastFollowedFloor == 0, "late native completion cannot bypass failure latch");
        }
        private static void FailedBeforeAssignment()
        {
            EtgMultiplayerPlugin p = NewClient(); Clock(10); p.ReceiveDescriptor(Descriptor());
            Clock(190); p.TickExplicitFloor(0); FloorDescriptor waiter = p.clientFloorWait;
            Check(p.clientFloorWaitFailed && p.menuReturns == 1, "preassignment admission can fail through actual Tick");
            Clock(191); p.AcceptSlotAssignment(p.Slot());
            Check(p.ClientFloorWaitMatches() && p.clientFloorWait == waiter && p.clientFloorWaitStartedAt == 10
                && p.clientFloorWaitFailed && !p.clientFloorNativeWaitStarted && p.revivalClears == 5
                && !p.ClientFloorWaitAllowsReady(), "first assignment never restarts a failed waiter");
            p.fixtureSnapshotReady = true; p.TickExplicitFloor(1);
            Check(GameManager.Instance.NativeLoads == 0 && p.sent.Count == 0, "failed waiter remains unable to load or Ready");
        }
        private static void LaterAssignments()
        {
            EtgMultiplayerPlugin p = NewClient(); p.AcceptSlotAssignment(p.Slot()); Clock(10); p.ReceiveDescriptor(Descriptor());
            FloorDescriptor waiter = p.clientFloorWait;
            Clock(20); p.AcceptSlotAssignment(p.Slot(1, WireA, 8));
            Check(p.ratMazeRecoveryResets == 2, "changed binding requests another fresh maze baseline");
            Check(p.localOriginBinding == 8 && p.recoveryBarriers == 2 && p.rotations == 2
                && p.clientFloorWait == waiter && p.clientFloorWaitWire == WireA && p.clientFloorWaitSlot == 1
                && p.clientFloorWaitStartedAt == 10 && p.revivalClears == 5,
                "later same-wire binding change keeps its existing recovery side effects, not a new continuation");
            Clock(30); p.AcceptSlotAssignment(p.Slot(1, WireB, 9)); p.ReceiveDescriptor(Descriptor());
            Check(p.ratMazeRecoveryResets == 3, "changed wire requests another fresh maze baseline");
            Check(p.wireSessionId == WireB && p.clientFloorWaitWire == WireA && !p.ClientFloorWaitMatches()
                && !p.ClientFloorWaitAllowsReady() && p.clientFloorWait == waiter && p.clientFloorWaitStartedAt == 10,
                "later wire/binding change cannot heal an old waiter or same-generation descriptor");
            p.fixtureSnapshotReady = true; Clock(200); p.TickExplicitFloor(0);
            Check(p.menuReturns == 0 && p.sent.Count == 0 && GameManager.Instance.NativeLoads == 0,
                "later incarnation retains the original mismatch-before-expiry semantics");
            p = NewClient(); p.AcceptSlotAssignment(p.Slot()); Clock(10); p.ReceiveDescriptor(Descriptor());
            p.AcceptSlotAssignment(p.Slot(2));
            Check(p.mySlot == 2 && p.clientFloorWaitSlot == 1 && !p.ClientFloorWaitMatches()
                && !p.ClientFloorWaitAllowsReady(), "later slot reassignment does not rebind an existing waiter");
        }
        private static void ExistingIdentityGates()
        {
            foreach (byte slot in new byte[] { 0, 4 })
            {
                EtgMultiplayerPlugin p = NewClient(); Clock(10); p.ReceiveDescriptor(Descriptor());
                p.AcceptSlotAssignment(p.Slot(slot));
                Check(p.mySlot == 0 && p.wireSessionId == Guid.Empty && p.clientFloorWaitSlot == 0
                    && p.clientFloorWaitWire == Guid.Empty && p.recoveryBarriers == 0,
                    "invalid assigned slot rejected before all assignment and waiter writes " + slot);
            }
            EtgMultiplayerPlugin q = NewClient(); Clock(10); q.ReceiveDescriptor(Descriptor());
            q.AcceptSlotAssignment(q.Slot(1, WireA, 7, WireB));
            Check(q.mySlot == 0 && q.wireSessionId == Guid.Empty && q.clientFloorWaitStartedAt == 10
                && q.clientFloorWaitWire == Guid.Empty && q.clientFloorWaitSlot == 0 && q.recoveryBarriers == 0,
                "wrong participant identity retains the original early-return gate");
            q.AcceptSlotAssignment(q.Slot(1, WireA, 7, Guid.Empty));
            Check(q.ClientFloorWaitMatches() && q.mySlot == 1, "legacy empty participant identity remains accepted");
            foreach (string identity in new[] { "host", "epoch", "generation", "descriptor" })
            {
                EtgMultiplayerPlugin p = NewClient(); Clock(10); p.ReceiveDescriptor(Descriptor());
                if (identity == "host") p.manualPeer = new PeerHandle { id = 2 };
                if (identity == "epoch") p.sessionEpoch++;
                if (identity == "generation") p.myFloor++;
                if (identity == "descriptor") p.currentFloorDescriptor = Descriptor();
                p.AcceptSlotAssignment(p.Slot()); p.fixtureSnapshotReady = true; Clock(200); p.TickExplicitFloor(0);
                Check(!p.ClientFloorWaitMatches() && !p.ClientFloorWaitAllowsReady() && p.menuReturns == 0
                    && p.sent.Count == 0 && GameManager.Instance.NativeLoads == 0,
                    "first assignment never rewrites the existing waiter identity gate " + identity);
            }
        }
        private static void ResetAndNewFloor()
        {
            EtgMultiplayerPlugin p = NewClient(); Clock(10); p.ReceiveDescriptor(Descriptor());
            p.fixtureLeaveCompletes = true; Clock(190); p.TickExplicitFloor(0);
            Check(p.menuReturns == 1 && !p.sessionStarted && p.clientFloorWait == null && p.currentFloorDescriptor == null
                && !p.clientFloorWaitFailed && !p.clientFloorNativeWaitStarted && p.clientFloorWaitStartedAt == 0,
                "completed leave uses the actual reset to cancel old waiter state");
            p.AcceptSlotAssignment(p.Slot()); p.TickExplicitFloor(0);
            Check(p.clientFloorWait == null && p.sent.Count == 0, "assignment after reset does not resurrect the old floor");
            Clock(200); p.ReceiveDescriptor(Descriptor());
            Check(p.ClientFloorWaitMatches() && p.clientFloorWaitStartedAt == 200 && p.revivalClears == 10,
                "new session after leave owns a fresh descriptor budget");
            p = NewClient(); p.AcceptSlotAssignment(p.Slot()); Clock(10); p.ReceiveDescriptor(Descriptor());
            Clock(190); p.TickExplicitFloor(0); FloorDescriptor old = p.clientFloorWait;
            Clock(200); p.ReceiveDescriptor(Descriptor(2));
            Check(p.clientFloorWait != old && p.clientFloorWait == p.currentFloorDescriptor && p.ClientFloorWaitMatches()
                && p.myFloor == 2 && p.clientFloorWaitStartedAt == 200 && !p.clientFloorWaitFailed
                && !p.clientFloorNativeWaitStarted && p.revivalClears == 10,
                "new generation retains existing supersession and failure reset semantics");
            p.AcceptSlotAssignment(p.Slot(1, WireB, 8)); Check(!p.ClientFloorWaitMatches(), "later wire remains unmatched before newer descriptor");
            Clock(210); p.ReceiveDescriptor(Descriptor(3));
            Check(p.ClientFloorWaitMatches() && p.clientFloorWaitWire == WireB && p.clientFloorWaitStartedAt == 210,
                "newer descriptor, not later assignment, owns the replacement wire identity");
            Clock(220); p.ReceiveDescriptor(Descriptor(1, 43));
            Check(p.ClientFloorWaitMatches() && p.sessionEpoch == 43 && p.myFloor == 1 && p.clientFloorWaitStartedAt == 220,
                "new epoch keeps its actual reset and new waiter semantics");
        }
        private static void RatSolutionRouting()
        {
            GameManager manager = GameManager.Instance;
            manager.dungeonFloors.Add(new GameLevelDefinition { dungeonSceneName = "tt_castle", dungeonPrefabPath = "p" });
            manager.dungeonFloors.Add(new GameLevelDefinition { dungeonSceneName = ResourcefulRatScene, dungeonPrefabPath = "p" });
            byte[] captured = CaptureRatSolution();
            Check(captured != null && RatSolutionMatches(captured, RatSolution())
                && captured.Length == RatSolutionBytes, "host capture accepts the native six directions");
            byte[] packet = BuildFloorDescriptor(RatDescriptor());
            Check(packet.Length == 28 + ResourcefulRatScene.Length + RatSolutionBytes
                && IsFloorDescriptorPacket(packet) && BitConverter.ToUInt32(packet, 0) == Magic
                && packet[4] == MsgFloorDescriptor, "rat descriptor carries exactly six appended answer bytes");
            Check(IsFloorDescriptorPacket(BuildFloorDescriptor(Descriptor())) && BuildFloorDescriptor(Descriptor()).Length == 28 + "tt_castle".Length,
                "ordinary descriptor keeps its original length and admission");
            byte[] truncated = new byte[packet.Length - 1]; Array.Copy(packet, truncated, truncated.Length);
            byte[] padded = new byte[packet.Length + 1]; Array.Copy(packet, padded, packet.Length);
            Check(!IsFloorDescriptorPacket(truncated) && !IsFloorDescriptorPacket(padded),
                "rat descriptor rejects truncated and padded answers");
            for (int length = 28; length < 28 + ResourcefulRatScene.Length; length++)
            {
                byte[] shortScene = new byte[length]; Array.Copy(packet, shortScene, length);
                Check(!IsFloorDescriptorPacket(shortScene), "truncated scene rejects before decoding");
            }
            byte[] old = new byte[packet.Length - RatSolutionBytes]; Array.Copy(packet, old, old.Length);
            Check(!IsFloorDescriptorPacket(old), "legacy 28+scene rat descriptor is not silently accepted");
            foreach (byte[] invalid in new[] { new byte[] { 1, 0, 0, 0, 0, 0 }, new byte[] { 3, 2, 4, 0, 2, 6 },
                new byte[] { 6, 0, 0, 0, 0, 0 }, new byte[5], new byte[7] })
                Check(!ValidRatSolution(invalid), "invalid maze solution rejected: " + string.Join(",", invalid));
            EtgMultiplayerPlugin client = NewClient();
            client.sessionStarted = true; client.myFloor = 2;
            client.currentFloorDescriptor = RatDescriptor();
            Dungeonator.DungeonData.Direction[] result = null;
            Check(!ResourcefulRatSolutionPrefix(ref result) && result != null
                && result.Length == RatSolutionBytes && (byte)result[0] == 0 && (byte)result[5] == 6,
                "client prefix publishes the host's answer for the current rat floor");
            client.myFloor = 1;
            result = null;
            Check(ResourcefulRatSolutionPrefix(ref result) && result == null,
                "client prefix leaves the native answer outside the current rat floor");
            client.myFloor = 2;
            GameManager.Instance.IsLoadingLevel = true;
            result = null;
            Check(!ResourcefulRatSolutionPrefix(ref result) && result != null
                && result.Length == RatSolutionBytes, "client prefix still publishes during native generation");
            client.IsClient = false; client.hostFloorCounter = 2; result = null;
            Check(!ResourcefulRatSolutionPrefix(ref result) && result != null && result.Length == RatSolutionBytes,
                "host also uses the saved descriptor answer during continuation generation");
            client = NewClient(); client.sessionStarted = true;
            client.currentFloorDescriptor = Descriptor();
            result = null;
            Check(ResourcefulRatSolutionPrefix(ref result) && result == null,
                "client prefix leaves ordinary floors untouched");
            Check(RatSolutionMatches(RatSolution(), RatSolution()) && !RatSolutionMatches(RatSolution(), null)
                && !RatSolutionMatches(RatSolution(), new byte[5]), "solution identity comparison is exact");
        }
        public static int Main()
        {
            Case("normal", NormalOrder); Case("descriptor-first", DescriptorFirst); Case("admission-deadline", AdmissionDeadline);
            Case("native-in-progress", NativeInProgress); Case("failed-before-assignment", FailedBeforeAssignment);
            Case("later-assignments", LaterAssignments); Case("identity-gates", ExistingIdentityGates); Case("reset-new-floor", ResetAndNewFloor);
            Case("rat-solution", RatSolutionRouting);
            Console.WriteLine("FLOOR-SLOT checks=" + checks + " failures=" + failures
                + " actualSlotAssignBranch=true actualFloorWaitTick=true nativeUnityExecution=false boundaryStubs=true");
            return failures == 0 ? 0 : 1;
        }
    }
}
