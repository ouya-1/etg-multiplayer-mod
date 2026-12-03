using System;
using System.Collections.Generic;
using System.Text;

namespace UnityEngine
{
    public struct Vector3
    {
        public static readonly Vector3 zero = new Vector3();
    }

    public static class Time
    {
        public static float unscaledTime = 10f;
        public static float realtimeSinceStartup = 10f;
        public static float timeScale = 1f;
    }

    public static class Mathf
    {
        public static int RoundToInt(float v) { return (int)Math.Round(v); }
        public static int FloorToInt(float v) { return (int)Math.Floor(v); }
        public static int Max(int a, int b) { return a > b ? a : b; }
        public static float Min(float a, float b) { return a < b ? a : b; }
    }
}

namespace Dungeonator
{
    public class RoomHandler
    {
        public string name = "StartRoom";
        public string GetRoomName() { return name; }
    }

    public class DungeonData
    {
        public enum Direction { NORTH = 0, EAST = 2, SOUTH = 4, WEST = 6 }
        public List<RoomHandler> rooms = new List<RoomHandler>();
    }

    public class Dungeon
    {
        public static bool IsGenerating;
        public DungeonData data = new DungeonData();
    }
}

public class DungeonFlowLevelEntry
{
    public bool forceUseIfAvailable;
    public string flowPath;
}

public class GameLevelDefinition
{
    public string dungeonSceneName;
    public string dungeonPrefabPath;
    public List<DungeonFlowLevelEntry> flowEntries = new List<DungeonFlowLevelEntry>();
}

public class HealthHaver
{
    public bool IsAlive = true;
}

public class SpeculativeRigidbody { }

public class PlayerController
{
    public Dungeonator.RoomHandler CurrentRoom;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool IsFalling;
    public bool IsGhost;
    public HealthHaver healthHaver = new HealthHaver();
    public readonly HashSet<string> InputOverrides = new HashSet<string>();

    public void SetInputOverride(string key) { InputOverrides.Add(key); }
    public void ClearInputOverride(string key) { InputOverrides.Remove(key); }
    public void ClearAllInputOverrides() { InputOverrides.Clear(); }
    public void ResetToFactorySettings(bool a, bool b) { }
    public bool CharacterUsesRandomGuns;
    public bool IsVisible = true;
}

public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public bool rainbowRunToggled;
}

public class GameManager
{
    public enum GameMode { NORMAL = 0, SHORTCUT = 1, BOSSRUSH = 2, SUPERBOSSRUSH = 3 }

    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool SKIP_FOYER;
    public static bool IsCoopPast;
    public static bool IsGunslingerPast;

    public List<GameLevelDefinition> dungeonFloors = new List<GameLevelDefinition>();
    public List<GameLevelDefinition> customFloors = new List<GameLevelDefinition>();
    public string InjectedLevelName;
    public bool IsLoadingLevel;
    public bool IsFoyer;
    public GameMode CurrentGameMode = GameMode.NORMAL;
    public int LastShortcutFloorLoaded;
    public bool IsLoadingFirstShortcutFloor;
    public PlayerController PrimaryPlayer;
    public Dungeonator.Dungeon Dungeon;

    private int nextLevelIndex;
    private GameLevelDefinition lastLoaded;

    public readonly List<string> LoadedScenes = new List<string>();
    public readonly List<string> LoadedFlows = new List<string>();

    public static Dungeonator.DungeonData.Direction[] RatSolution = new Dungeonator.DungeonData.Direction[] {
        Dungeonator.DungeonData.Direction.NORTH,
        Dungeonator.DungeonData.Direction.EAST,
        Dungeonator.DungeonData.Direction.SOUTH,
        Dungeonator.DungeonData.Direction.NORTH,
        Dungeonator.DungeonData.Direction.EAST,
        Dungeonator.DungeonData.Direction.SOUTH
    };

    public static Dungeonator.DungeonData.Direction[] GetResourcefulRatSolution() { return RatSolution; }

    public void SetNextLevelIndex(int index) { nextLevelIndex = index; }
    public int GetNextLevelIndex() { return nextLevelIndex; }

    public GameLevelDefinition GetLastLoadedLevelDefinition() { return lastLoaded; }

    public GameLevelDefinition GetLevelDefinitionFromName(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        for (int i = 0; i < dungeonFloors.Count; i++)
            if (dungeonFloors[i] != null && dungeonFloors[i].dungeonSceneName == name) return dungeonFloors[i];
        for (int i = 0; i < customFloors.Count; i++)
            if (customFloors[i] != null && customFloors[i].dungeonSceneName == name) return customFloors[i];
        return null;
    }

    public void LoadCustomLevel(string scene)
    {
        LoadedScenes.Add(scene);
        GameLevelDefinition def = GetLevelDefinitionFromName(scene);
        lastLoaded = def;
        IsLoadingLevel = false;
        IsFoyer = false;
        Dungeonator.Dungeon.IsGenerating = false;
        Dungeon = new Dungeonator.Dungeon();
        Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
        Dungeon.data.rooms.Add(room);
        if (PrimaryPlayer == null) PrimaryPlayer = new PlayerController();
        PrimaryPlayer.CurrentRoom = room;
        PrimaryPlayer.IsFalling = false;
        if (string.Equals(scene, "tt_tutorial", StringComparison.Ordinal)) nextLevelIndex = 0;
        else
        {
            for (int i = 0; i < dungeonFloors.Count; i++)
                if (dungeonFloors[i] == def) { nextLevelIndex = i + 1; break; }
        }
    }

    public void LoadCustomFlowForDebug(string flow, string prefab, string scene)
    {
        LoadedFlows.Add(flow + "|" + prefab + "|" + scene);
        LoadCustomLevel(scene);
    }

    public void StandOn(string scene, int nextIdx)
    {
        lastLoaded = GetLevelDefinitionFromName(scene);
        nextLevelIndex = nextIdx;
        IsLoadingLevel = false;
        IsFoyer = false;
        Dungeonator.Dungeon.IsGenerating = false;
        Dungeon = new Dungeonator.Dungeon();
        Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
        Dungeon.data.rooms.Add(room);
        if (PrimaryPlayer == null) PrimaryPlayer = new PlayerController();
        PrimaryPlayer.CurrentRoom = room;
        PrimaryPlayer.IsFalling = false;
    }
}

namespace EtgMultiplayer
{
    internal static class FoyerLobbyRules
    {
        public static int Count(byte mask)
        {
            int c = 0;
            for (int i = 0; i < 8; i++) if ((mask & (1 << i)) != 0) c++;
            return c;
        }
    }

    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public bool Equals(PeerHandle other) { return id == other.id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4554474Du;
        private const int MaxPeers = 3;
        private const byte MsgRoomSeal = 0x0D;
        private const float GenAuthorityWaitSeconds = 30f;

        private bool hosting;
        private bool IsClient;
        private bool sessionStarted;
        private uint sessionEpoch = 1u;
        private int hostSeed = 123456;
        private int hostFloorCounter;
        private int myFloor;
        private byte mySlot = 1;
        private int lastFollowedFloor;
        private int sessionSeedCache;
        private float followLoadTimer = -1f;
        private bool pendingStartSeen;
        private bool followingHostLoad;
        private bool nextFloorRestartsRun;
        private byte teamCloneSlot;
        private bool clonePreparationPending;
        private bool clientRecoveryRequired;
        private bool clientRecoveryApplied;
        private bool clientHostResumeRequired;
        private bool clientHostResumePrepared;
        private bool clientRecoveryArkFactoryReset;
        private bool localDowned;
        private bool pendingFoyerRestart;
        private object pendingClientJournal;
        private Guid wireSessionId = Guid.NewGuid();
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private Guid runId;
        private Guid runBranchId;
        private string linkError;
        private bool generationAssemblyOpen;
        private bool RatMazeBaselineReady = true;
        private uint localLayoutHashValue = 0xCAFEBABEu;
        private int clientGenAuthorityWaitStartFloor = -1;
        private float clientGenAuthorityWaitStartAt;

        public readonly List<string> Logs = new List<string>();
        public readonly List<int> InitializedSeeds = new List<int>();
        public readonly List<byte[]> SentPackets = new List<byte[]>();
        public readonly HashSet<int> ReadyGenAuthorityFloors = new HashSet<int>();

        private static int DerivedSeed(int seed, int gen) { return seed + gen * 31; }
        private void LogBoth(string msg) { Logs.Add(msg); }
        private void LogCritical(string msg) { LogBoth(msg); }
        private void LogHostFloorTiming() { }
        private void InitializeSeed(int seed) { InitializedSeeds.Add(seed); }
        private void BroadcastSessionState() { }
        private void PrepareCoopFloorLoad(int gen) { }
        private void ResetLayoutForHostFloor() { }
        private void ClearEnemies() { }
        private void ResetHeartStorageFloor() { }
        private void ResetHeartStorageSession() { }
        private void ResetClientRecoveryForEpoch(uint epoch) { }
        private void ResetRemotePoseState(string reason) { }
        private void ResetCombatSession() { }
        private void ResetIncomeState() { }
        private void ReleaseClientCheckpoint() { }
        private void BeginBlankFloorNamespace(int oldFloor, int newFloor) { }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool v) { }
        private void ClearHeroSacrifice() { }
        private void ClearNativeGenerationTrace() { }
        private void ClearGenAuthority() { }
        private void CancelCheckpointTransactions() { }
        private void ClearDeferredFloorRequests(string reason) { }
        private void ConsumeDeferredFloorRequests(int gen, string reason) { }
        private void BeginFloorTransitionTrace(FloorDescriptor f) { }
        private void TraceFloorTransition(string stage, bool terminal = false) { }
        private void InvalidateRemoteFloorPosition() { }
        private void TickLayoutBarrier() { }
        private void TickLobbyLoadBarrier() { }
        private void LeaveMultiplayerToMainMenu() { }
        private void HandleRoomSeal(byte[] p) { }
        private void RepublishLocalDoctorPresentation() { }
        private string NativeGenerationTraceSummary() { return ""; }
        private void StartCoroutine(object o) { }
        private object PrepareLocalClone(int gen, byte slot) { return null; }
        private bool PrepareHostContinuationForFloorLoad(bool reload) { return true; }
        private bool PrepareRecoveryForFloorLoad() { return true; }
        private void InvokeNativeCoopRestart(FloorDescriptor f) { InvokeNativeFloorDestination(f); }
        private bool ClientGenAuthorityReadyForFloor(int gen) { return ReadyGenAuthorityFloors.Contains(gen); }
        private bool ClientGenAuthorityPendingForFloor(int gen) { return false; }
        private uint LocalLayoutHash() { return localLayoutHashValue; }
        private static bool NativePlayerInputReady(PlayerController p) { return p != null && p.InputOverrides.Count == 0; }

        private static byte[] BuildPacket(byte type, byte slot, UnityEngine.Vector3 pos, byte flag = 0)
        {
            byte[] p = new byte[28];
            Array.Copy(BitConverter.GetBytes(Magic), 0, p, 0, 4);
            p[4] = type;
            p[5] = slot;
            p[6] = flag;
            return p;
        }

        private void WriteLayoutHashToFloorReady(byte[] ready)
        {
            Array.Copy(BitConverter.GetBytes(localLayoutHashValue), 0, ready, 16, 4);
        }

        private void SendTo(byte[] packet, PeerHandle target)
        {
            byte[] copy = new byte[packet.Length];
            Array.Copy(packet, copy, packet.Length);
            SentPackets.Add(copy);
        }

        private static void ResetArkPlayer(PlayerController player, byte reset) { }

        public static int RunAllTests()
        {
            int checks = 0, failures = 0;
            Action<bool, string> Check = delegate(bool ok, string name)
            {
                checks++;
                if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
            };

            // === 1. Catalog & CompatApi Registration Tests ===
#if !BASELINE_CONTROL
            {
                CompatCustomFloorCatalog hostCat = new CompatCustomFloorCatalog();
                CompatCustomFloorCatalog clientCat = new CompatCustomFloorCatalog();

                Check(hostCat.Register("expand:west", "host_west_scene")
                    && hostCat.Register("expand:west", "host_west_scene"),
                    "catalog-register-idempotent");
                Check(clientCat.Register("expand:west", "client.west-v2"),
                    "catalog-client-different-local-scene-name");

                string k;
                Check(hostCat.TryGetKey("host_west_scene", out k) && k == "expand:west",
                    "catalog-host-reverse-lookup");
                string s;
                Check(clientCat.TryResolveKey("expand:west", out s) && s == "client.west-v2",
                    "catalog-client-exact-resolve");

                // Duplicate / conflict registration must fail without partial mutation
                Check(!clientCat.Register("expand:west", "other_scene"),
                    "catalog-reject-duplicate-key-rebind");
                Check(!clientCat.Register("other:alias", "client.west-v2"),
                    "catalog-reject-duplicate-scene-rebind");
                Check(clientCat.TryResolveKey("expand:west", out s) && s == "client.west-v2",
                    "catalog-conflict-no-partial-key-overwrite");
                Check(!clientCat.TryResolveKey("other:alias", out s) && s == null,
                    "catalog-conflict-no-partial-alias-insert");
                Check(!clientCat.TryGetKey("other_scene", out k) && k == null,
                    "catalog-conflict-no-partial-scene-insert");

                // Invalid / empty / overlong / path-injection keys
                string[] badKeys = new string[] {
                    null, "", "a", "a:", ":b", "a:b:c", "a:b c",
                    "a:b/c", "a:b\\c", "mod:../tt_castle", "..:floor", "mod:a..b",
                    "mod:floor\0", "mod:é", "mod:?",
                    "a:" + new string('z', CompatCustomFloorCatalog.MaxKeyBytes - 1) // 129 bytes
                };
                for (int i = 0; i < badKeys.Length; i++)
                    Check(!clientCat.Register(badKeys[i], "safe_scene_" + i),
                        "catalog-reject-bad-key-" + i);

                // Invalid / empty / overlong / path-injection local scene names
                string[] badScenes = new string[] {
                    null, "", "a/b", "a\\b", "../tt_castle", "a..b",
                    "a:b", "a b", "a\0b", "scene_é",
                    new string('x', CompatCustomFloorCatalog.MaxSceneBytes + 1) // 97 bytes
                };
                for (int i = 0; i < badScenes.Length; i++)
                    Check(!clientCat.Register("mod:badscene_" + i, badScenes[i]),
                        "catalog-reject-bad-scene-" + i);

                // Boundary length key (128 bytes) and scene (96 bytes)
                string maxKey = "a:" + new string('z', CompatCustomFloorCatalog.MaxKeyBytes - 2);
                string maxScene = new string('s', CompatCustomFloorCatalog.MaxSceneBytes);
                Check(clientCat.Register(maxKey, maxScene), "catalog-accept-max-length-key-and-scene");
                Check(clientCat.TryResolveKey(maxKey, out s) && s == maxScene, "catalog-resolve-max-length");

                // Unregistered key never guesses by case or suffix
                Check(!clientCat.TryResolveKey("Expand:West", out s) && s == null,
                    "catalog-ordinal-case-no-guess");
                Check(!clientCat.TryResolveKey("mod:tt_castle", out s) && s == null,
                    "catalog-unregistered-vanilla-suffix-no-guess");

                // Host wire selection rejects incompatible route flags on custom floor
                string wireDest;
                bool isCustom;
                Check(!CompatCustomFloorWire.TrySelectHostWireDestination("host_west_scene", "expand:west",
                    BossRushRoutes.Normal, 0, 0, 0, out wireDest, out isCustom),
                    "wire-host-reject-custom-with-bossrush");
                Check(!CompatCustomFloorWire.TrySelectHostWireDestination("host_west_scene", "expand:west",
                    0, 1, 0, 0, out wireDest, out isCustom),
                    "wire-host-reject-custom-with-pastmode");
                Check(!CompatCustomFloorWire.TrySelectHostWireDestination("host_west_scene", "expand:west",
                    0, 0, 1, 0, out wireDest, out isCustom),
                    "wire-host-reject-custom-with-arkreset");
                Check(!CompatCustomFloorWire.TrySelectHostWireDestination("host_west_scene", "expand:west",
                    0, 0, 0, 2, out wireDest, out isCustom),
                    "wire-host-reject-custom-with-shortcut");
                Check(!CompatCustomFloorWire.TrySelectHostWireDestination("host_west_scene", "mod:../bad",
                    0, 0, 0, 0, out wireDest, out isCustom),
                    "wire-host-reject-invalid-custom-key");
            }
#else
            Check(false, "baseline-lacks-CompatCustomFloorCatalog-and-CompatApi-RegisterCustomFloor");
#endif

            // === 2. End-to-End Host Select -> Wire -> Client Resolve -> Native Load -> Seed -> Ready Barrier ===
            {
                GameManager hostGm = CreateWorld(new string[] { "tt_castle", "tt5", "tt_mines" },
                    new string[] { "tt_sewer", "ss_resourcefulrat", "host_west_scene" });
                GameManager clientGm = CreateWorld(new string[] { "tt_castle", "tt5", "tt_mines" },
                    new string[] { "tt_sewer", "ss_resourcefulrat", "client.west-v2" });

                // Register custom floor on host and client with DIFFERENT local scene names
#if !BASELINE_CONTROL
                CompatApi.RegisterCustomFloor("expand:west", "host_west_scene");
#endif
                // Host selects custom floor
                GameManager.Instance = hostGm;
                hostGm.StandOn("tt_castle", 1);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.hosting = true;
                host.IsClient = false;
                host.sessionStarted = true;
                host.sessionEpoch = 7u;
                host.hostSeed = 424242;
                host.hostFloorCounter = 1;
                GameStatsManager.Instance.rainbowRunToggled = true;

                FloorDescriptor hostCustom = host.DescribeNativeDestination("host_west_scene", false);
                Check(hostCustom != null, "host-describe-custom-floor-non-null");
                hostCustom.rainbow = true;
                byte[] customPacket = BuildFloorDescriptor(hostCustom);
                Check(IsFloorDescriptorPacket(customPacket), "wire-custom-packet-complete");
                Check((customPacket[24] & 4) != 0, "wire-custom-packet-sets-custom-flag");
                Check((customPacket[24] & 2) != 0, "wire-custom-packet-preserves-rainbow-flag");
                string wirePayload = Encoding.ASCII.GetString(customPacket, 28, customPacket[6]);
                Check(wirePayload == "expand:west", "wire-custom-packet-carries-stable-key-not-host-scene");

                // Switch CompatApi registry to simulate client installation (different local scene name!)
#if !BASELINE_CONTROL
                ResetCustomFloorsForTest();
                CompatApi.RegisterCustomFloor("expand:west", "client.west-v2");
#endif
                GameManager.Instance = clientGm;
                clientGm.StandOn("tt_castle", 1);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                client.hosting = false;
                client.IsClient = true;
                client.sessionStarted = true;
                client.sessionEpoch = 7u;
                client.myFloor = 1;
                client.mySlot = 2;
                client.ReadyGenAuthorityFloors.Add(hostCustom.generation);

                client.AcceptFloorDescriptor(customPacket);
                Check(client.currentFloorDescriptor != null, "client-accepts-registered-custom-floor");
                Check(client.currentFloorDescriptor != null && client.currentFloorDescriptor.scene == "client.west-v2",
                    "client-resolves-to-own-local-scene");
                Check(client.currentFloorDescriptor != null && client.currentFloorDescriptor.seed == hostCustom.seed,
                    "client-preserves-shared-rng-seed");
                Check(client.currentFloorDescriptor != null && client.currentFloorDescriptor.nextIndex == hostCustom.nextIndex,
                    "client-preserves-native-nextIndex");
                Check(client.currentFloorDescriptor != null && client.currentFloorDescriptor.rainbow,
                    "client-preserves-rainbow-flag");
                Check(client.myFloor == hostCustom.generation, "client-advances-generation");

                // Tick 1: invokes native LoadCustomLevel("client.west-v2") with exact shared seed
                client.TickExplicitFloor(0.1f);
                Check(clientGm.LoadedScenes.Count == 1 && clientGm.LoadedScenes[0] == "client.west-v2",
                    "client-invokes-native-loader-with-local-scene");
                Check(client.InitializedSeeds.Count == 1 && client.InitializedSeeds[0] == hostCustom.seed,
                    "client-initializes-exact-host-seed");

                // Tick 2: NativeFloorReady passes -> ExplicitFloorRecoveryReady -> emits MsgFloorReady
                client.TickExplicitFloor(0.1f);
                Check(client.lastFollowedFloor == hostCustom.generation, "client-completes-native-ready");
                Check(client.SentPackets.Count == 1 && client.SentPackets[0][4] == MsgFloorReady,
                    "client-emits-MsgFloorReady-after-native-ready");
                if (client.SentPackets.Count == 1)
                {
                    byte[] rdy = client.SentPackets[0];
                    Check(BitConverter.ToUInt32(rdy, 8) == 7u
                        && BitConverter.ToInt32(rdy, 12) == hostCustom.generation
                        && BitConverter.ToUInt32(rdy, 16) == client.localLayoutHashValue,
                        "client-ready-packet-carries-epoch-gen-and-layout-hash");
                }
            }

            // === 3. Hard Red Line: Missing Custom Floor on Client MUST Explicitly Refuse ===
            {
                GameManager hostGm = CreateWorld(new string[] { "tt_castle", "tt5" },
                    new string[] { "host_west_scene", "host_trap_castle" });
                GameManager clientGm = CreateWorld(new string[] { "tt_castle", "tt5" },
                    new string[] { "west", "expand_west", "client_east_scene" });

#if !BASELINE_CONTROL
                ResetCustomFloorsForTest();
                CompatApi.RegisterCustomFloor("expand:west", "host_west_scene");
                CompatApi.RegisterCustomFloor("mod:tt_castle", "host_trap_castle");
#endif
                GameManager.Instance = hostGm;
                hostGm.StandOn("tt_castle", 1);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.hosting = true;
                host.sessionStarted = true;
                host.sessionEpoch = 9u;
                host.hostSeed = 999001;
                host.hostFloorCounter = 2;

                FloorDescriptor hostWest = host.DescribeNativeDestination("host_west_scene", false);
                byte[] westPacket = BuildFloorDescriptor(hostWest);
                FloorDescriptor hostTrap = host.DescribeNativeDestination("host_trap_castle", false);
                byte[] trapPacket = BuildFloorDescriptor(hostTrap);

                // Client ONLY has "expand:east", NOT "expand:west" and NOT "mod:tt_castle"
#if !BASELINE_CONTROL
                ResetCustomFloorsForTest();
                CompatApi.RegisterCustomFloor("expand:east", "client_east_scene");
#endif
                GameManager.Instance = clientGm;
                clientGm.StandOn("tt_castle", 1);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                client.IsClient = true;
                client.sessionStarted = true;
                client.sessionEpoch = 9u;
                client.myFloor = 2;
                client.lastFollowedFloor = 2;
                FloorDescriptor prior = new FloorDescriptor {
                    epoch = 9u, generation = 2, seed = 111, nextIndex = 1, scene = "tt_castle"
                };
                client.currentFloorDescriptor = prior;
                client.ReadyGenAuthorityFloors.Add(3);

                // Missing custom floor "expand:west" (despite client having local scenes "west" & "expand_west"!)
                client.AcceptFloorDescriptor(westPacket);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior),
                    "missing-custom-floor-keeps-prior-descriptor-no-fallback");
                Check(client.myFloor == 2 && client.clientLoadingFloor == null,
                    "missing-custom-floor-no-generation-advance-or-load-arm");
                Check(client.linkError != null && client.linkError.IndexOf("expand:west", StringComparison.Ordinal) >= 0,
                    "missing-custom-floor-records-explicit-linkError");
                Check(clientGm.LoadedScenes.Count == 0,
                    "missing-custom-floor-never-invokes-native-loader");
                Check(client.SentPackets.Count == 0,
                    "missing-custom-floor-never-sends-fake-ready");

                // Trap: custom floor key "mod:tt_castle" whose suffix matches vanilla "tt_castle"
                client.linkError = null;
                client.AcceptFloorDescriptor(trapPacket);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior) && client.myFloor == 2,
                    "missing-custom-floor-vanilla-suffix-trap-never-guesses-vanilla");
                Check(clientGm.LoadedScenes.Count == 0 && client.SentPackets.Count == 0,
                    "missing-custom-floor-vanilla-suffix-trap-no-load-no-ready");

                // Registered key whose local GameLevelDefinition is missing from GameManager
#if !BASELINE_CONTROL
                CompatApi.RegisterCustomFloor("expand:ghost", "unloaded_local_scene");
                byte[] ghostPacket = BuildCustomPacketDirect(9u, 3, 555, 1, "expand:ghost", 4, 0, 0);
                client.AcceptFloorDescriptor(ghostPacket);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior) && client.myFloor == 2,
                    "registered-key-missing-native-definition-still-refused");
                Check(clientGm.LoadedScenes.Count == 0 && client.SentPackets.Count == 0,
                    "registered-key-missing-native-definition-no-load-no-ready");
#endif
            }

            // === 4. Vanilla Floor Path Preserved Identically ===
            {
#if !BASELINE_CONTROL
                ResetCustomFloorsForTest();
#endif
                GameManager gm = CreateWorld(new string[] { "tt_castle", "tt5", "tt_mines" },
                    new string[] { "tt_sewer", "ss_resourcefulrat" });
                GameManager.Instance = gm;
                gm.StandOn("tt_castle", 1);

                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.hosting = true;
                host.sessionStarted = true;
                host.sessionEpoch = 11u;
                host.hostSeed = 777111;
                host.hostFloorCounter = 1;

                FloorDescriptor vanillaNext = host.DescribeNativeDestination(null, true);
                byte[] vanillaPacket = BuildFloorDescriptor(vanillaNext);
                Check((vanillaPacket[24] & 4) == 0, "vanilla-packet-custom-flag-clear");
                Check(vanillaPacket.Length == 28 + "tt5".Length, "vanilla-packet-exact-original-length");
                Check(IsFloorDescriptorPacket(vanillaPacket), "vanilla-packet-complete");

                FloorDescriptor ratFloor = host.DescribeNativeDestination("ss_resourcefulrat", false);
                byte[] ratPacket = BuildFloorDescriptor(ratFloor);
                Check((ratPacket[24] & 4) == 0 && ratPacket.Length == 28 + "ss_resourcefulrat".Length + 6,
                    "vanilla-rat-packet-exact-length-with-solution");
                Check(IsFloorDescriptorPacket(ratPacket), "vanilla-rat-packet-complete");

                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                client.IsClient = true;
                client.sessionStarted = true;
                client.sessionEpoch = 11u;
                client.myFloor = 1;
                client.ReadyGenAuthorityFloors.Add(vanillaNext.generation);

                client.AcceptFloorDescriptor(vanillaPacket);
                Check(client.currentFloorDescriptor != null && client.currentFloorDescriptor.scene == "tt5",
                    "vanilla-client-accepts-tt5");
                client.TickExplicitFloor(0.1f);
                client.TickExplicitFloor(0.1f);
                Check(gm.LoadedScenes.Count == 1 && gm.LoadedScenes[0] == "tt5", "vanilla-client-native-loads-tt5");
                Check(client.SentPackets.Count == 1 && client.SentPackets[0][4] == MsgFloorReady,
                    "vanilla-client-emits-MsgFloorReady");
            }

            // === 5. Truncated / Forged / Corrupted Wire Packets Rejected ===
            {
#if !BASELINE_CONTROL
                ResetCustomFloorsForTest();
                CompatApi.RegisterCustomFloor("expand:west", "client_west");
                GameManager gm = CreateWorld(new string[] { "tt_castle" }, new string[] { "client_west" });
                GameManager.Instance = gm;
                gm.StandOn("tt_castle", 1);

                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                client.IsClient = true;
                client.sessionStarted = true;
                client.sessionEpoch = 20u;
                client.myFloor = 1;
                FloorDescriptor prior = new FloorDescriptor {
                    epoch = 20u, generation = 1, seed = 10, nextIndex = 1, scene = "tt_castle"
                };
                client.currentFloorDescriptor = prior;

                byte[] validCustom = BuildCustomPacketDirect(20u, 2, 888, 1, "expand:west", 4, 0, 0);
                Check(IsFloorDescriptorPacket(validCustom), "forged-baseline-valid-custom-packet-complete");

                // Every truncation rejected
                for (int len = 0; len < validCustom.Length; len++)
                {
                    byte[] trunc = new byte[len];
                    Array.Copy(validCustom, trunc, len);
                    Check(!IsFloorDescriptorPacket(trunc), "reject-truncated-len-" + len);
                    client.AcceptFloorDescriptor(trunc);
                    Check(ReferenceEquals(client.currentFloorDescriptor, prior), "accept-reject-truncated-len-" + len);
                }
                Check(!IsFloorDescriptorPacket(null), "reject-null-packet");

                // Trailing bytes appended rejected
                byte[] padded = new byte[validCustom.Length + 1];
                Array.Copy(validCustom, padded, validCustom.Length);
                Check(!IsFloorDescriptorPacket(padded), "reject-trailing-byte-packet");
                client.AcceptFloorDescriptor(padded);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior), "accept-reject-trailing-byte");

                // Invalid high flags rejected (8, 12, 128, 255)
                byte[] badFlags = new byte[] { 8, 12, 128, 255 };
                for (int i = 0; i < badFlags.Length; i++)
                {
                    byte[] f = (byte[])validCustom.Clone();
                    f[24] = badFlags[i];
                    Check(!IsFloorDescriptorPacket(f), "reject-invalid-flags-" + badFlags[i]);
                    client.AcceptFloorDescriptor(f);
                    Check(ReferenceEquals(client.currentFloorDescriptor, prior), "accept-reject-invalid-flags-" + badFlags[i]);
                }

                // Custom flag with non-zero past/shortcut/bossRush route rejected
                byte[] withPast = BuildCustomPacketDirect(20u, 2, 888, 1, "expand:west", 4, 1, 0);
                client.AcceptFloorDescriptor(withPast);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior), "reject-custom-with-past-bits");

                byte[] withBossRush = BuildCustomPacketDirect(20u, 2, 888, 1, "expand:west", 4, 0, 2);
                client.AcceptFloorDescriptor(withBossRush);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior), "reject-custom-with-bossrush-mode");

                // Forged path-injection key in packet
                byte[] pathInj = BuildCustomPacketDirect(20u, 2, 888, 1, "mod:../tt_castle", 4, 0, 0);
                Check(!IsFloorDescriptorPacket(pathInj), "reject-path-injection-wire-packet");
                client.AcceptFloorDescriptor(pathInj);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior), "accept-reject-path-injection-wire");

                // Forged vanilla scene with custom flag set (no colon)
                byte[] noColon = BuildCustomPacketDirect(20u, 2, 888, 1, "tt_castle", 4, 0, 0);
                Check(!IsFloorDescriptorPacket(noColon), "reject-no-colon-with-custom-flag");
                client.AcceptFloorDescriptor(noColon);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior), "accept-reject-no-colon-custom-flag");

                // Forged non-ASCII byte in custom key
                byte[] nonAscii = (byte[])validCustom.Clone();
                nonAscii[30] = 0xFF;
                Check(!IsFloorDescriptorPacket(nonAscii), "reject-non-ascii-custom-key");
                client.AcceptFloorDescriptor(nonAscii);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior), "accept-reject-non-ascii-custom-key");

                // Overlong key length > 128 rejected
                byte[] overlong = BuildCustomPacketDirect(20u, 2, 888, 1, "a:" + new string('z', 127), 4, 0, 0);
                Check(!IsFloorDescriptorPacket(overlong), "reject-overlong-129-custom-key");
                client.AcceptFloorDescriptor(overlong);
                Check(ReferenceEquals(client.currentFloorDescriptor, prior), "accept-reject-overlong-129-custom-key");

                Check(gm.LoadedScenes.Count == 0 && client.SentPackets.Count == 0,
                    "all-forged-packets-never-load-or-ready");
#else
                Check(false, "baseline-lacks-custom-wire-packet-validation");
#endif
            }

            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static GameManager CreateWorld(string[] mainFloors, string[] extraFloors)
        {
            GameManager gm = new GameManager();
            for (int i = 0; i < mainFloors.Length; i++)
                gm.dungeonFloors.Add(new GameLevelDefinition {
                    dungeonSceneName = mainFloors[i], dungeonPrefabPath = "Base_" + mainFloors[i]
                });
            for (int i = 0; i < extraFloors.Length; i++)
                gm.customFloors.Add(new GameLevelDefinition {
                    dungeonSceneName = extraFloors[i], dungeonPrefabPath = "Custom_" + extraFloors[i]
                });
            gm.PrimaryPlayer = new PlayerController();
            return gm;
        }

        private static byte[] BuildCustomPacketDirect(uint epoch, int gen, int seed, int nextIndex,
            string payload, byte flags, byte pastShortcut, byte bossRush)
        {
            byte[] keyBytes = Encoding.ASCII.GetBytes(payload);
            byte[] packet = new byte[28 + keyBytes.Length];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgFloorDescriptor;
            packet[6] = (byte)keyBytes.Length;
            packet[7] = pastShortcut;
            Array.Copy(BitConverter.GetBytes(epoch), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(gen), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(seed), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(nextIndex), 0, packet, 20, 4);
            packet[24] = flags;
            packet[27] = bossRush;
            Array.Copy(keyBytes, 0, packet, 28, keyBytes.Length);
            return packet;
        }

#if !BASELINE_CONTROL
        private static void ResetCustomFloorsForTest()
        {
            System.Reflection.FieldInfo byKey = typeof(CompatCustomFloorCatalog).GetField("byKey",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo byScene = typeof(CompatCustomFloorCatalog).GetField("byScene",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            ((Dictionary<string, string>)byKey.GetValue(CompatApi.CustomFloors)).Clear();
            ((Dictionary<string, string>)byScene.GetValue(CompatApi.CustomFloors)).Clear();
        }
#endif
    }

    internal static class CompatCustomFloorTestsMain
    {
        private static int Main()
        {
            return EtgMultiplayerPlugin.RunAllTests();
        }
    }
}
