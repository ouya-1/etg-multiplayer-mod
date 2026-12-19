using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public static class Object
    {
        public static T FindObjectOfType<T>() { throw new InvalidOperationException("Unexpected world access"); }
        public static T[] FindObjectsOfType<T>() { throw new InvalidOperationException("Unexpected world access"); }
    }
}

namespace EtgMultiplayer
{
    public static class Time { public static float unscaledTime; }
    public struct Vector2 { public Vector2(float horizontal, float vertical) { } }
    public struct Vector3 { public Vector3(float horizontal, float vertical, float depth) { } }
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    }
    public class Transform { public Vector3 position; public Transform root; }
    public class Component { public Transform transform = new Transform(); }
    public class Renderer : Component { public T GetComponent<T>() { throw new InvalidOperationException(); } }
    public class ParticleSystem { }
    public class Texture { }
    public class BossNativePresentationDriver
    {
        public enum Exit { Completed }
        public Exit Result;
    }
    public class EndTimesNebulaController { public void BecomeActive() { } public void BecomeInactive(bool value) { } }
    public enum CellType { FLOOR, PIT }
    public class CellData { public CellType type; public bool IsPlayerInaccessible, fallingPrevented; }
    public class DungeonData
    {
        public CellData[,] grid;
        public bool CheckInBoundsAndValid(int x, int y)
        {
            return grid != null && x >= 0 && y >= 0 && x < grid.GetLength(0) && y < grid.GetLength(1) && grid[x, y] != null;
        }
        public CellData this[IntVector2 position]
        {
            get
            {
                if (grid == null) throw new InvalidOperationException();
                return grid[position.x, position.y];
            }
        }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonDoorController : Component
    {
        public bool IsOpen;
        public void SetSealedSilently(bool value) { }
        public void Open() { IsOpen = true; }
        public void Close() { IsOpen = false; }
    }
    public class SpeculativeRigidbody : Component
    {
        public delegate void OnTriggerDelegate();
        public OnTriggerDelegate OnTriggerCollision;
        public bool enabled, CollideWithOthers, CollideWithTileMap;
        public void Reinitialize() { }
    }
    public class WarpPointHandler : Component { public bool DISABLED_TEMPORARILY; }
    public class DimensionFogController : Component { public enum State { Active } public bool enabled; public float radius, targetRadius; public State m_state; }
    public class BulletPastRoomController : Component
    {
        public SpeculativeRigidbody ThroneRoomDoorTrigger;
        public WarpPointHandler ExitWarp;
        public SpeculativeRigidbody AgunimFlightCollider;
        public void TriggerAgumimFloorBreak() { }
        public void HandleFlightCollider() { }
    }
    public class PlayerController
    {
        public static int warps;
        public readonly HashSet<string> input = new HashSet<string>();
        public void ClearInputOverride(string key) { input.Remove(key); }
        public void WarpToPoint(Vector2 point, bool first, bool second) { warps++; }
        public void DoSpinfallSpawn(float value) { throw new InvalidOperationException(); }
    }
    public class GameManager
    {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public int Pauses;
        public void PauseRaw(bool preventUnpausing) { Pauses++; }
        public bool IsLoadingLevel;
        public PlayerController PrimaryPlayer;
        public PlayerController[] AllPlayers;
        public readonly CameraController MainCameraController = new CameraController();
        public Dungeon Dungeon = new Dungeon();
    }
    public class CameraController
    {
        public bool ManualControl;
        public int TrackingStarts;
        public void SetManualControl(bool manual, bool interpolate) { ManualControl = manual; }
        public void StartTrackingPlayer() { TrackingStarts++; }
    }
    public class AmmonomiconController
    {
        public static readonly AmmonomiconController Instance = new AmmonomiconController();
        public static AmmonomiconController ForceInstance = Instance;
        public static int opens;
        public static bool isDeath, isVictory;
        public bool IsOpen, IsOpening;
        public void OpenAmmonomicon(bool death, bool victory)
        {
            opens++;
            isDeath = death;
            isVictory = victory;
            IsOpen = IsOpening = true;
        }
    }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
    public enum RetiringVisualReason { ClipDone }
    public class PastSceneVisual
    {
        public PastSceneVisual(PastSceneWire.Frame frame, ParticleSystem particles, Func<string, Texture> resolve) { }
        public bool IsAlive() { return true; }
        public void Dispose() { }
        public void Apply(PastSceneWire.Frame frame) { throw new InvalidOperationException(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        static partial void OnPastSceneObstacleReinitialized(object obstacle);
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, pastSceneActive = true, IsClient, pastSceneApplyingControl;
        private bool victorySettlementRequested, settlementPending, settlementFinalized;
#if !TERMINAL_COORDINATION
        private bool clientVictoryPageOpening;
        private void ReceiveHostVictoryOutcome() { OpenClientPastVictoryPage(); }
#endif
        private byte[] finalSettlementPacket;
        private int guideEndingMoveNextDepth, convictEndingMoveNextDepth;
        private long guideEndingCompleted, convictEndingCompleted;
        private sealed class EndingReplayLease
        {
            public bool Finished, NativeVictoryReached;
            public BossNativePresentationDriver Driver;
        }
        private EndingReplayLease guideEndingReplay, convictEndingReplay;
#if VICTORY_COORDINATOR
        private sealed class EndingLease
        {
            public void ReleaseCurrent() { throw new InvalidOperationException("No ending replay in this fixture"); }
        }
        private readonly EndingLease guideEndingLease = new EndingLease(), convictEndingLease = new EndingLease();
        private sealed class SettlementDisplay { public bool HasPacket; }
        private readonly SettlementDisplay settlementDisplay = new SettlementDisplay();
#endif
        private sealed class FloorDescriptor { public string scene; }
        private FloorDescriptor currentFloorDescriptor;
        private readonly Dictionary<uint, byte[][]> pastSceneControls = new Dictionary<uint, byte[][]>();
        private int myFloor = 6;
        private bool TryAdvanceToNextQueuedPast() { return false; }
#if PAST_SCENE_SCOPED_CONTROL
        private const float PeerTimeout = 8f;
        private const string PastSceneInput = "past";
        private float sinceLastRx;
        private PlayerController pastScenePlayer;
        private bool nativeDeathPageOwnsSettlement;
        private int freezes;
        private void FreezeLocalRunControls() { freezes++; }
#endif
        private long pastSceneReceived, pastBodyFramesClient;
        private readonly PastSceneWire.Assembler pastSceneAssembler = new PastSceneWire.Assembler();
        private PastSceneWire.Frame pastSceneViewFrame, pastScenePlayerFrame, pastSceneWorldFrame;
        private float pastSceneDiscoverAt;
#if PAST_SCENE_VIEW_FLAGS
        private PastSceneWire.ViewFlags pastSceneViewFlags;
#endif
        private readonly HashSet<uint> pastSceneEndedViews = new HashSet<uint>();
        private readonly HashSet<int> pastSceneEndedBodies = new HashSet<int>();
        private readonly Dictionary<uint, PastSceneVisual> pastSceneViews = new Dictionary<uint, PastSceneVisual>();
        private readonly Dictionary<string, Renderer> localPastSceneSources = new Dictionary<string, Renderer>();
        private readonly Dictionary<string, Component> localPastSceneTargets = new Dictionary<string, Component>();
        private readonly Dictionary<uint, PastSceneWire.Frame> pastSceneDeferredTargets = new Dictionary<uint, PastSceneWire.Frame>();
        private readonly Dictionary<int, object> pastSceneBodies = new Dictionary<int, object>();
        private long pastBodyBlocked, pastBodyEndsClient, pastBodyEndsSynthetic, pastBodyEndsRenderer;
        private string pastBodyEndFirst;
        private int victoryRequests, releases;
        private bool nativeVictoryPage;
        private readonly List<byte[]> published = new List<byte[]>();
        private Texture ResolvePastSceneTexture(string name) { throw new InvalidOperationException(); }
        private static string BossChildPath(Transform child, Transform root) { throw new InvalidOperationException(); }
        private void ApplyPastSceneDialogue(PastSceneWire.Frame frame) { throw new InvalidOperationException(); }
        private void ApplyPastClockhair(PastSceneWire.Frame frame) { throw new InvalidOperationException(); }
        private void ApplyPastSceneLabel(PastSceneWire.Frame frame) { throw new InvalidOperationException(); }
        private void ApplyPastSceneCredits(PastSceneWire.Frame frame) { throw new InvalidOperationException(); }
        private void ApplyPastSceneCamera(PastSceneWire.Frame frame) { throw new InvalidOperationException(); }
        private void ApplyPastSceneTunnel(PastSceneWire.Frame frame) { throw new InvalidOperationException(); }
        private void RequestVictorySettlement(byte reason = 2, bool nativeVictoryPage = false)
        {
            victoryRequests++;
            this.nativeVictoryPage = nativeVictoryPage;
            victorySettlementRequested = true;
        }
        private void ReleasePastSceneBody(int id, RetiringVisualReason reason)
        {
            releases++;
            pastSceneBodies.Remove(id);
        }
        private void LogBoth(string value) { }
        private void ClearPastScene()
        {
#if PAST_SCENE_SCOPED_CONTROL
            ClearPastSceneViewForFixture();
            pastSceneAssembler.Clear();
#endif
            pastSceneActive = false;
            foreach (int id in new List<int>(pastSceneBodies.Keys)) ReleasePastSceneBody(id, RetiringVisualReason.ClipDone);
        }
        private void ClearBossDeathView() { }
        private void ApplyReceivedSettlement() { settlementFinalized = true; settlementPending = false; }
        private void PublishPastScene(PastSceneWire.Frame frame, bool control)
        {
            if (!control) throw new InvalidOperationException("Outcome must use control delivery");
            frame.Floor = 6;
            frame.Sequence = 1;
            byte[][] packets = PastSceneWire.Encode(frame, WireProtocol.Revision);
            pastSceneControls[frame.Id] = packets;
            published.AddRange(packets);
        }
        private static EtgMultiplayerPlugin Fresh(bool client)
        {
            Instance = new EtgMultiplayerPlugin { IsClient = client };
            Instance.pastSceneBodies[17] = new object();
            AmmonomiconController.opens = 0;
            AmmonomiconController.ForceInstance = AmmonomiconController.Instance;
            AmmonomiconController.ForceInstance.IsOpen = false;
            AmmonomiconController.ForceInstance.IsOpening = false;
            AmmonomiconController.isDeath = false;
            AmmonomiconController.isVictory = false;
            return Instance;
        }
        private void Receive(byte[][] packets)
        {
            foreach (byte[] packet in packets)
            {
                if (!PastSceneWire.ValidPacket(packet, WireProtocol.Revision)) throw new InvalidOperationException("Invalid frame");
                HandlePastScene(packet);
            }
        }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
            if (!condition) failures++;
        }
#if PAST_SCENE_SCOPED_CONTROL
        private void ViewAt(float now, uint sequence)
        {
            Time.unscaledTime = now;
            Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.View,
                Floor = 6, Id = 1, Sequence = sequence, Values = new float[26] }, WireProtocol.Revision));
        }

        private static void ViewSilence()
        {
            var client = Fresh(true);
            GameManager.Instance = new GameManager();
            PlayerController player = client.pastScenePlayer = new PlayerController();
            player.input.Add("unrelated"); player.input.Add(PastSceneInput);
            client.ViewAt(10f,1);
            client.ViewAt(14f,2);
            Time.unscaledTime = 18f;
            client.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.Player,
                Floor = 6, Id = 2, Sequence = 1, Values = new float[5] },WireProtocol.Revision));
            Time.unscaledTime = 19f; client.TickPastSceneViewLifetime();
            Check(client.pastSceneViewFrame != null && player.input.Contains(PastSceneInput), "exactly 5s from latest View keeps control");
            Time.unscaledTime = 19.5f; GameManager.Instance.IsLoadingLevel = true; client.TickPastSceneViewLifetime();
            Check(player.input.Contains(PastSceneInput), "loading gates View expiry");
            GameManager.Instance.IsLoadingLevel = false; client.TickPastSceneViewLifetime();
            Check(client.pastSceneViewFrame == null && client.pastSceneLastViewAt == 0f && !player.input.Contains(PastSceneInput)
                && player.input.Contains("unrelated") && client.freezes == 0, "non-View traffic does not retain input after timeout");
            client.ViewAt(20f,1); player.input.Add(PastSceneInput);
            client.sinceLastRx = PeerTimeout; client.TickPastSceneViewLifetime();
            Check(!player.input.Contains(PastSceneInput) && client.pastSceneViewFrame == null, "real link timeout releases a fresh View");
            client.sinceLastRx = 0f; client.ViewAt(21f,1); player.input.Add(PastSceneInput);
            client.sessionStarted = false; client.TickPastSceneViewLifetime();
            Check(!player.input.Contains(PastSceneInput) && client.pastSceneViewFrame == null, "session end releases before early return");
            client.sessionStarted = true; client.ViewAt(22f,1); player.input.Add(PastSceneInput);
            Time.unscaledTime = 28f; client.settlementPending = true; client.TickPastSceneViewLifetime();
            Check(client.freezes == 1 && GameManager.Instance.Pauses == 1 && !player.input.Contains(PastSceneInput),
                "settlement retains its own handoff even with stale View");
        }
#endif
#if PAST_ENDING_START_DEADLINE
        private static void MissingEndingReplay()
        {
            GameManager.Instance = new GameManager();
            var host = Fresh(false);
            CoopVictoryPagePrefix(true, true);
            var client = Fresh(true);
            client.currentFloorDescriptor = new FloorDescriptor { scene = "fs_guide" };
            GameManager manager = GameManager.Instance;
            var player = new PlayerController();
            var secondary = new PlayerController();
            manager.PrimaryPlayer = player;
            manager.AllPlayers = new[] { player, null, secondary };
            player.input.UnionWith(new[] { "past", "time tube", "unrelated" });
            secondary.input.Add("time tube");
            manager.MainCameraController.SetManualControl(true, false);
            Time.unscaledTime = 20f;
            client.TickTerminalCoordination();
            Check(client.victoryRequests == 0, "missing local ending cannot authorize a victory");
            client.Receive(host.published.ToArray());
            Time.unscaledTime = 24.9f;
            client.TickTerminalCoordination();
            Check(client.victoryRequests == 0 && manager.MainCameraController.ManualControl && player.input.Contains("past"),
                "wire Outcome waits before clearing local ending controls");
            Time.unscaledTime = 25f;
            client.TickTerminalCoordination();
            Check(client.victoryRequests == 1 && AmmonomiconController.opens == 0 && !manager.MainCameraController.ManualControl
                && manager.MainCameraController.TrackingStarts == 1 && player.input.SetEquals(new[] { "unrelated" })
                && secondary.input.Count == 0, "wire Outcome deadline releases cameras and both players before custom settlement");
            client.Receive(host.published.ToArray());
            client.TickTerminalCoordination();
            Check(client.victoryRequests == 1 && AmmonomiconController.opens == 0, "wire Outcome fallback stays single-shot");
        }
#endif
        public static int Main()
        {
#if PAST_SCENE_SCOPED_CONTROL
            ViewSilence();
#endif
            foreach (bool client in new[] { false, true })
            foreach (bool active in new[] { false, true })
            foreach (bool session in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Fresh(client);
                plugin.pastSceneActive = active;
                plugin.sessionStarted = session;
                bool allowed = CoopVictoryPagePrefix(false, false);
                Check(allowed && plugin.published.Count == 0 && plugin.victoryRequests == 0
                    && plugin.pastSceneBodies.Count == 1 && !plugin.pastSceneApplyingControl,
                    "ordinary bestiary stays local client=" + client + " active=" + active + " session=" + session);
            }
            foreach (bool isDeath in new[] { false, true })
            foreach (bool isVictory in new[] { false, true })
            {
                EtgMultiplayerPlugin host = Fresh(false);
                bool actualVictory = isDeath && isVictory;
                Check(CoopVictoryPagePrefix(isDeath, isVictory) == !actualVictory,
                    "host native book suppressed on real victory " + isDeath + "/" + isVictory);
                Check((host.published.Count > 0) == actualVictory,
                    "only real ending publishes result " + isDeath + "/" + isVictory);
                EtgMultiplayerPlugin client = Fresh(true);
                client.Receive(host.published.ToArray());
                Check(client.victoryRequests == (actualVictory ? 1 : 0) && client.releases == (actualVictory ? 1 : 0)
                    && client.nativeVictoryPage == false
                    && AmmonomiconController.opens == 0
                    && AmmonomiconController.isDeath == false && AmmonomiconController.isVictory == false
                    && !client.pastSceneApplyingControl,
                    "host event reaches custom settlement consumer " + isDeath + "/" + isVictory);

                client = Fresh(true);
                PastSceneWire.Frame legacy = new PastSceneWire.Frame { Kind = PastSceneWire.Outcome, Id = 4,
                    Sequence = 2, Floor = 6, Values = new[] { 0f, isDeath ? 1f : 0f, isVictory ? 1f : 0f, 0f, 0f, 0f } };
                client.Receive(PastSceneWire.Encode(legacy, WireProtocol.Revision));
                Check(client.victoryRequests == (actualVictory ? 1 : 0)
                    && client.pastSceneBodies.Count == (actualVictory ? 0 : 1)
                    && AmmonomiconController.opens == 0 && !client.pastSceneApplyingControl,
                    "encoded legacy nonvictory cannot retire or settle " + isDeath + "/" + isVictory);
            }
            EtgMultiplayerPlugin remote = Fresh(true);
            Check(!CoopVictoryPagePrefix(true, true) && remote.published.Count == 0,
                "client native victory waits for authority");
            remote = Fresh(true);
            Check(!CoopVictoryPagePrefix(true, true) && AmmonomiconController.opens == 0
                && remote.victoryRequests == 0,
                "client without an authoritative outcome neither opens nor settles");
            remote = Fresh(true);
#if VICTORY_COORDINATOR
            typeof(TerminalVictoryCoordinator).GetProperty("PageOpening", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(remote.terminalReplaySettlement, true, null);
#elif TERMINAL_COORDINATION
            remote.clientVictoryPageOpening = true;
#else
            remote.pastSceneApplyingControl = true;
#endif
            Check(CoopVictoryPagePrefix(true, true) && remote.published.Count == 0,
                "client reentrant book open is the only local native allowance");
            remote = Fresh(true);
            AmmonomiconController.ForceInstance = null;
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.Outcome,
                Id = 4, Sequence = 5, Floor = 6, Values = new[] { 0f, 1f, 1f, 0f, 0f, 0f } }, WireProtocol.Revision));
            Check(remote.victoryRequests == 1 && remote.nativeVictoryPage == false
                && !remote.pastSceneApplyingControl,
                "client falls back to the custom page when no native book exists");
            AmmonomiconController.ForceInstance = AmmonomiconController.Instance;
            foreach (bool finalized in new[] { false, true })
            {
                remote = Fresh(true);
                remote.settlementPending = !finalized;
                remote.settlementFinalized = finalized;
                byte[][] outcome = PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.Outcome,
                    Id = 4, Sequence = 9, Floor = 6, Values = new[] { 0f, 1f, 1f, 0f, 0f, 0f } }, WireProtocol.Revision);
                remote.Receive(outcome);
                remote.Receive(outcome);
                Check(remote.victoryRequests == 1 && !remote.nativeVictoryPage && AmmonomiconController.opens == 0,
                    "real Outcome receiver enters custom settlement finalized=" + finalized);
                PlayerController.warps = 0;
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.Warp,
                    Id = 9, Sequence = 10, Floor = 6, Values = new[] { 5f, 6f, -1f } }, WireProtocol.Revision));
                Check(PlayerController.warps == 0, "settled receiver still rejects world controls finalized=" + finalized);
            }
            remote = Fresh(true);
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.Outcome,
                Id = 4, Sequence = 3, Floor = 6, Values = new[] { 1f, 0f, 0f, 0f, 0f, 0f } }, WireProtocol.Revision));
            Check(remote.victoryRequests == 0 && remote.releases == 1 && !remote.pastSceneApplyingControl,
                "restart retains separate existing outcome semantics");
            remote = Fresh(true);
            GameManager.Instance.PrimaryPlayer = new PlayerController();
            PlayerController.warps = 0;
            GameManager.Instance.IsLoadingLevel = true;
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.Warp,
                Id = 9, Sequence = 6, Floor = 6, Values = new[] { 5f, 6f, 0f } }, WireProtocol.Revision));
            GameManager.Instance.IsLoadingLevel = false;
            Check(!remote.pastSceneApplyingControl,
                "discarded Warp during loading releases the control allowance");
            Check(PlayerController.warps == 0,
                "discarded Warp during loading never teleports the local player");
            Check(!CoopVictoryPagePrefix(true, true) && remote.published.Count == 0,
                "discarded Warp cannot admit a later local victory");
#if PAST_SCENE_SCOPED_CONTROL
            foreach (bool alreadyApplying in new[] { false, true })
            {
                remote = Fresh(true);
                remote.pastSceneApplyingControl = alreadyApplying;
                GameManager.Instance.PrimaryPlayer = new PlayerController();
                PlayerController.warps = 0;
                bool threw = false;
                try
                {
                    remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.Warp,
                        Id = 9, Sequence = 6, Floor = 6, Values = new[] { 5f, 6f, 0f } }, WireProtocol.Revision));
                }
                catch (InvalidOperationException) { threw = true; }
                Check(threw && PlayerController.warps == 1, "unexpected native control failure reaches caller");
                Check(alreadyApplying == remote.pastSceneApplyingControl, "exception restores prior control allowance " + alreadyApplying);
                if (!alreadyApplying) Check(!CoopVictoryPagePrefix(true, true), "failed Warp cannot admit later local victory");
            }
#endif
            // P5 (#1468): PitTiles bounds validation (out-of-bounds, negative/zero, huge dims, valid frame).
            remote = Fresh(true);
            CellData[,] grid = new CellData[8, 8];
            for (int gx = 0; gx < 8; gx++)
                for (int gy = 0; gy < 8; gy++)
                    grid[gx, gy] = new CellData { type = (gx == 3 && gy == 3) || (gx == 7 && gy == 7) ? CellType.PIT : CellType.FLOOR };
            GameManager.Instance.Dungeon.data.grid = grid;
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles,
                Id = 9, Sequence = 1, Floor = 6, Values = new[] { 500f, 500f, 4f, 4f, 1f } }, WireProtocol.Revision));
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles,
                Id = 9, Sequence = 2, Floor = 6, Values = new[] { 1e20f, 1e20f, 4f, 4f, 1f } }, WireProtocol.Revision));
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles,
                Id = 9, Sequence = 3, Floor = 6, Values = new[] { 0f, 0f, -4f, 4f, 1f } }, WireProtocol.Revision));
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles,
                Id = 9, Sequence = 4, Floor = 6, Values = new[] { 0f, 0f, 0f, 0f, 1f } }, WireProtocol.Revision));
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles,
                Id = 9, Sequence = 5, Floor = 6, Values = new[] { 0f, 0f, 1000000f, 1000000f, 1f } }, WireProtocol.Revision));
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles,
                Id = 9, Sequence = 6, Floor = 6, Values = new[] { 0f, 0f, 257f, 2f, 1f } }, WireProtocol.Revision));
            Check(!grid[3, 3].IsPlayerInaccessible && !grid[7, 7].IsPlayerInaccessible,
                "invalid PitTiles frames (OOB, negative/zero, huge dims) do not throw, hang, or mutate cells");
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles,
                Id = 9, Sequence = 7, Floor = 6, Values = new[] { -2f, -2f, 6f, 6f, 1f } }, WireProtocol.Revision));
            Check(grid[3, 3].IsPlayerInaccessible && !grid[2, 2].IsPlayerInaccessible && !grid[7, 7].IsPlayerInaccessible,
                "partial-OOB PitTiles frame skips OOB cells and updates in-bounds PIT only");
            remote.Receive(PastSceneWire.Encode(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles,
                Id = 9, Sequence = 8, Floor = 6, Values = new[] { 2f, 2f, 3f, 3f, 0f } }, WireProtocol.Revision));
            Check(!grid[3, 3].IsPlayerInaccessible, "valid PitTiles frame clears IsPlayerInaccessible");
            GameManager.Instance.Dungeon.data.grid = null;
#if PAST_ENDING_START_DEADLINE
            MissingEndingReplay();
#endif
            Console.WriteLine("PAST_OUTCOME checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
