using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 operator +(Vector3 first, Vector3 second)
        { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public Vector3 ToVector3ZisY() { return new Vector3(x, y, y); }
    }
    public sealed class Transform { public Vector3 position; }
    public static class Time { public static float unscaledTime = 10f; }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second)
    { return new IntVector2(first.x + second.x, first.y + second.y); }
    public Vector2 ToVector2() { return new Vector2(x, y); }
}
public sealed class TeleporterController { public readonly Transform transform = new Transform(); }
public sealed class Chest
{
    public static readonly List<Chest> spawned = new List<Chest>();
    public bool IsRainbowChest, noMimic;
    public int rainbowConversions;
    public Chest prefab;
    public Dungeonator.RoomHandler room;
    public static Chest Spawn(Chest prefab, Vector3 position, Dungeonator.RoomHandler room, bool ForceNoMimic)
    {
        Chest result = new Chest { prefab = prefab, room = room, noMimic = ForceNoMimic };
        spawned.Add(result);
        return result;
    }
    public void BecomeRainbowChest() { rainbowConversions++; }
}
namespace Dungeonator
{
    public sealed class RoomHandler
    {
        public readonly List<TeleporterController> teleporters = new List<TeleporterController>();
        public bool clearSpot = true;
        public List<Teleporter> GetComponentsAbsoluteInRoom<Teleporter>() where Teleporter : class
        {
            List<Teleporter> result = new List<Teleporter>();
            foreach (TeleporterController teleporter in teleporters) result.Add(teleporter as Teleporter);
            return result;
        }
        public IntVector2 GetCenteredVisibleClearSpot(int width, int height, out bool success, bool restrictive)
        { success = clearSpot; return new IntVector2(10, 20); }
    }
    public sealed class DungeonData { public readonly RoomHandler Entrance = new RoomHandler(); }
    public partial class Dungeon { public readonly DungeonData data = new DungeonData(); }
}
public sealed class HealthHaver { public bool IsAlive = true; }
public sealed class PlayerController
{
    public int characterIdentity;
    public bool IsGhost, CharacterUsesRandomGuns, IsVisible;
    public int factoryResets;
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly List<string> inputReasons = new List<string>();
    public void SetInputOverride(string reason) { inputReasons.Add(reason); }
    public void ResetToFactorySettings(bool includeFullHeal, bool useFinalFightGuns) { factoryResets++; }
    public void ClearInputOverride(string reason) { inputReasons.Remove(reason); }
    public void ClearAllInputOverrides() { inputReasons.Clear(); }
}
public sealed class GameLevelDefinition { public string dungeonSceneName, dungeonPrefabPath; }
public sealed class RewardManager { public readonly Chest A_Chest = new Chest(); }
public sealed class RunData
{
    public bool SpawnAngryToadie;
    public int[] AgdInjectionRunCounts;
}
public sealed class MidGameStaticShopData { }
public sealed class GameStats { }
public enum GungeonFlags { NONE }
public static class BaseShopController
{
    public static MidGameStaticShopData restored;
    public static void LoadFromMidGameSave(MidGameStaticShopData data) { restored = data; }
}
public partial class GameStatsManager
{
    public static GameStatsManager Instance;
    public bool rainbowRunToggled, isTurboMode;
}
public sealed class GameManager
{
    public enum LevelOverrideState { NONE, FOYER, TUTORIAL, CHARACTER_PAST, END_TIMES }
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public static GameManager Instance;
    public LevelOverrideState CurrentLevelOverrideState;
    public GameMode CurrentGameMode;
    public int LastShortcutFloorLoaded;
    public string InjectedFlowPath;
    public RunData RunData;
    public bool IsLoadingLevel;
    public readonly PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public readonly RewardManager RewardManager = new RewardManager();
    public readonly List<GameLevelDefinition> dungeonFloors = new List<GameLevelDefinition> {
        new GameLevelDefinition { dungeonSceneName = "tt_castle", dungeonPrefabPath = "Base_Castle" },
        new GameLevelDefinition { dungeonSceneName = "tt5", dungeonPrefabPath = "Base_Gungeon" },
        new GameLevelDefinition { dungeonSceneName = "tt_bullethell", dungeonPrefabPath = "Base_BulletHell" }
    };
    public readonly List<GameLevelDefinition> customFloors = new List<GameLevelDefinition> {
        new GameLevelDefinition { dungeonSceneName = "fs_coop", dungeonPrefabPath = "fixture_coop_past" }
    };
    public GameLevelDefinition GetLevelDefinitionFromName(string scene)
    {
        return dungeonFloors.Find(delegate(GameLevelDefinition level) { return level.dungeonSceneName == scene; })
            ?? customFloors.Find(delegate(GameLevelDefinition level) { return level.dungeonSceneName == scene; });
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public void LoadCustomLevel(string scene) { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void DelayedLoadNextLevel(float delay) { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void DelayedLoadCustomLevel(float delay, string scene) { }
}
public sealed partial class ArkController
{
    public static bool IsResettingPlayers;
    public void RunNativeResetPlayers(bool gunslinger) { ResetPlayers(gunslinger); }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Interact(PlayerController player) { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnEnteredRange(PlayerController player) { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool HasManualPeer, hosting, sessionStarted;
        private uint sessionEpoch;
        private Guid runId, runBranchId;
        private int myFloor, hostFloorCounter, lastFollowedFloor, sessionSeedCache;
        private FloorDescriptor currentFloorDescriptor, clientLoadingFloor;
        private bool nextFloorRestartsRun, hostFloorLoading, clientHostResumeRequired, clientRecoveryRequired;
        private bool clientRecoveryApplied, localDowned;
        private object pendingClientJournal;
        private PlayerController networkRestartLockedPlayer;
        private bool networkRestartInputHeld, lobbyGameplayBegun, lobbyGameplayBeginSeen, pendingStartSeen, hasPendingRoomSeal;
        private byte teamCloneSlot, lobbyLoadMembers;
        private float lobbyLoadDeadline, lobbyLoadStartedAt, followLoadTimer, floorReadySendTimer;
        private long pastDestinations;
        private readonly GameManager world = new GameManager();
        private readonly GameStatsManager preferences = new GameStatsManager();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<SentPacket> sent = new List<SentPacket>();
        private int clonePreparations, preparedCloneFloor;
        private byte preparedCloneSlot;
        private sealed class Peer { public int assignedSlot, handle; public float lastRx; public bool hostResumeRequired; }
        private sealed class SentPacket { public int peer; public byte[] bytes; }
        private sealed class ShrineMeta { }
        private CheckpointNativeContext checkpointGenerationContext;

        private void SendTo(byte[] packet, int handle) { sent.Add(new SentPacket { peer = handle, bytes = packet }); }
        private void BroadcastSessionState() { sent.Add(new SentPacket { bytes = BuildFloorDescriptor(currentFloorDescriptor) }); }
        private void PrepareCoopFloorLoad(int generation) { }
        private void ResetLayoutForHostFloor() { }
        private void ClearEnemies() { }
        private void HoldLobbyLoadInput() { }
        private void ReleaseLobbyLoadInput() { }
        private void InitializeSeed(int seed) { }
        private void BeginHostFloorTiming(FloorDescriptor floor) { }
        private void BeginClientFloorTiming(FloorDescriptor floor) { }
        private void TraceFloorTransition(string stage, bool terminal) { }
        private void BeginBlankFloorNamespace(int before, int after) { }
        private void ReleaseClientCheckpoint() { }
        private void ResetClientRecoveryForEpoch(uint epoch) { }
        private void ResetRemotePoseState(string reason) { }
        private void ResetCombatSession() { }
        private void ResetIncomeState() { }
        private void ResetFloorDescriptors() { currentFloorDescriptor = null; clientLoadingFloor = null; }
        private void BeginClientFloorWait(FloorDescriptor floor) { }
        private void InvalidateRemoteFloorPosition() { }
        private void BeginFloorTransitionTrace(FloorDescriptor floor) { }
        private void LogBoth(string message) { }
        private int CountAssigned() { return peers.Count; }
        private IEnumerator PrepareLocalClone(int generation, byte slot)
        { clonePreparations++; preparedCloneFloor = generation; preparedCloneSlot = slot; yield break; }
        private void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } }
        private void InstallBossRushFloorHooks(Harmony harmony) { }
        private void InstallHiddenFloorEntryHooks(Harmony harmony) { }
        private void InstallGunslingerRelayHooks(Harmony harmony) { }
        private void InstallHostCheckpointHooks(Harmony harmony) { }
        private void InstallRecoveryChallengeHooks(Harmony harmony) { }
        public static bool LoadCustomLevelHook() { return true; }
        public static void LoadCustomLevelPostfix() { }
        public static bool ClientDelayedFloorNextGuard() { return true; }
        public static bool ClientDelayedFloorCustomGuard() { return true; }
        public static bool ArkInteractPrefix() { return true; }
        public static void ArkEnteredRangePostfix() { }

        private static int checks, failures, errors, cases;
        private static readonly FieldInfo RainbowField = typeof(FloorDescriptor).GetField("rainbow");
        private const string HarmonyOwner = "etgm.tests.npc.rainbow";

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static void RunCase(string name, Action action)
        {
            cases++;
            int beforeChecks = checks, beforeFailures = failures;
            try { action(); }
            catch (Exception error) { errors++; Console.Error.WriteLine("ERROR case=" + name + " " + error); }
            Console.WriteLine("CASE " + name + " checks=" + (checks - beforeChecks) + " failures=" + (failures - beforeFailures));
        }
        private static EtgMultiplayerPlugin Endpoint(bool client, bool local)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { HasManualPeer = client, hosting = !client };
            plugin.preferences.rainbowRunToggled = local;
            plugin.Switch();
            return plugin;
        }
        private void Switch()
        { Instance = this; GameManager.Instance = world; GameStatsManager.Instance = preferences; }
        private static FloorDescriptor Floor(uint epoch, int generation)
        { return new FloorDescriptor { epoch = epoch, generation = generation, seed = 1234, nextIndex = 1, scene = "tt_castle" }; }
        private static void SetRainbow(FloorDescriptor floor, bool value)
        { if (RainbowField != null) RainbowField.SetValue(floor, value); }
        private static bool Rainbow(FloorDescriptor floor)
        { return floor != null && RainbowField != null && (bool)RainbowField.GetValue(floor); }
        private static int EntryChests(bool teleporter, bool clearSpot)
        {
            Chest.spawned.Clear();
            Dungeonator.Dungeon dungeon = new Dungeonator.Dungeon();
            dungeon.data.Entrance.clearSpot = clearSpot;
            if (teleporter) dungeon.data.Entrance.teleporters.Add(new TeleporterController());
            dungeon.RunNativeRainbowEntryBranch();
            foreach (Chest chest in Chest.spawned)
                Check(chest.IsRainbowChest && chest.rainbowConversions == 1 && chest.noMimic
                    && ReferenceEquals(chest.prefab, GameManager.Instance.RewardManager.A_Chest)
                    && ReferenceEquals(chest.room, dungeon.data.Entrance), "native entry branch marks its actual spawned chest");
            return Chest.spawned.Count;
        }

        private static void OppositePreferences(bool hostRainbow)
        {
            EtgMultiplayerPlugin host = Endpoint(false, hostRainbow);
            host.sessionStarted = true; host.sessionEpoch = 20;
            FloorDescriptor previous = Floor(20, 1);
            SetRainbow(previous, !hostRainbow);
            host.currentFloorDescriptor = previous;
            host.peers.Add(1, new Peer { handle = 1, assignedSlot = 1 });
            host.peers.Add(2, new Peer { handle = 2, assignedSlot = 2, hostResumeRequired = true });
            host.peers.Add(3, new Peer { handle = 3, assignedSlot = 0 });
            host.peers.Add(4, new Peer { handle = 4, assignedSlot = 3, lastRx = PeerTimeout });
            FloorDescriptor early = Floor(20, 2); early.cloneSlot = 2;
            SetRainbow(early, !hostRainbow);
            Check(host.SendEarlyFloorDescriptor(early) == 2 && host.sent.Count == 2,
                "early capture sends only to assigned live peers");
            Check(ReferenceEquals(host.currentFloorDescriptor, previous), "early send preserves host current descriptor");
            Check(Rainbow(early) == hostRainbow, "early capture uses host raw preference");
            int hostCount = EntryChests(true, false);
            Check(hostCount == (hostRainbow ? 1 : 0), "host native getter controls entry branch");
            foreach (SentPacket message in host.sent)
            {
                Check(message.bytes[24] == (hostRainbow ? 2 : 0) && message.bytes[25] == (message.peer == 2 ? 1 : 0),
                    "early wire preserves rainbow and per-peer resume");
                EtgMultiplayerPlugin client = Endpoint(true, !hostRainbow);
                Check(client.SendEarlyFloorDescriptor(Floor(20, 2)) == 0 && client.sent.Count == 0,
                    "client cannot originate early host descriptor");
                client.AcceptFloorDescriptor(message.bytes);
                Check(client.currentFloorDescriptor != null, "client admits early descriptor");
                Check(GameStatsManager.Instance.IsRainbowRun == hostRainbow,
                    "opposite local preference follows accepted host rainbow=" + hostRainbow);
                Check(EntryChests(true, false) == hostCount, "opposite peers select matching native entrance chest existence");
                Check(client.preferences.rainbowRunToggled == !hostRainbow, "descriptor leaves local saved preference unchanged");
                if (client.currentFloorDescriptor == null) continue;
                Check(client.currentFloorDescriptor.cloneSlot == 2 && client.clientHostResumeRequired == (message.peer == 2),
                    "early receive retains clone and resume fields");
                FloorDescriptor accepted = client.currentFloorDescriptor;
                byte[] conflicting = (byte[])message.bytes.Clone(); conflicting[24] ^= 2;
                client.AcceptFloorDescriptor(conflicting);
                Check(ReferenceEquals(accepted, client.currentFloorDescriptor) && GameStatsManager.Instance.IsRainbowRun == hostRainbow,
                    "duplicate generation cannot replace rainbow selection");
                FloorDescriptor stale = Floor(20, 1); SetRainbow(stale, !hostRainbow);
                client.AcceptFloorDescriptor(BuildFloorDescriptor(stale));
                stale = Floor(19, 9); SetRainbow(stale, !hostRainbow);
                client.AcceptFloorDescriptor(BuildFloorDescriptor(stale));
                Check(ReferenceEquals(accepted, client.currentFloorDescriptor), "old generation and old epoch cannot roll back selection");
                FloorDescriptor next = Floor(20, 3); next.cloneSlot = 3; SetRainbow(next, !hostRainbow);
                client.AcceptFloorDescriptor(BuildFloorDescriptor(next));
                Check(GameStatsManager.Instance.IsRainbowRun == !hostRainbow && client.clonePreparations == 1
                    && client.preparedCloneFloor == 3 && client.preparedCloneSlot == 3,
                    "new descriptor updates mode and retains clone preparation");
            }
        }

        private static void RawCaptureAndBegin()
        {
            EtgMultiplayerPlugin host = Endpoint(false, true);
            host.sessionStarted = true; host.sessionEpoch = 31;
            host.world.CurrentLevelOverrideState = GameManager.LevelOverrideState.FOYER;
            host.peers.Add(1, new Peer { assignedSlot = 1, handle = 1 });
            Check(!GameStatsManager.Instance.IsRainbowRun, "native foyer getter excludes rainbow before capture");
            FloorDescriptor early = Floor(31, 1);
            host.SendEarlyFloorDescriptor(early);
            Check(host.sent.Count == 1 && (host.sent[0].bytes[24] & 2) != 0,
                "early capture uses raw toggle even while native foyer getter is false");
            host.sent.Clear(); host.lobbyLoadMembers = 3; host.teamCloneSlot = 4; host.nextFloorRestartsRun = true;
            FloorDescriptor begin = Floor(31, 1); begin.restart = true; begin.cloneSlot = 4;
            host.BeginHostFloor(begin);
            Check(ReferenceEquals(host.currentFloorDescriptor, begin) && Rainbow(begin)
                && host.hostFloorCounter == 1 && host.hostFloorLoading && host.teamCloneSlot == 0,
                "formal begin captures raw rainbow and retains host floor state");
            Check(host.sent.Count == 1 && host.sent[0].bytes[24] == 3 && host.sent[0].bytes[26] == 3
                && host.sent[0].bytes[5] == 4 && !host.nextFloorRestartsRun,
                "formal begin broadcast preserves restart lobby and clone bits");
            EtgMultiplayerPlugin client = Endpoint(true, false);
            client.AcceptFloorDescriptor(host.sent[0].bytes);
            Check(client.currentFloorDescriptor != null && client.currentFloorDescriptor.restart
                && client.lobbyLoadMembers == 3 && client.networkRestartInputHeld
                && client.world.PrimaryPlayer.inputReasons.Contains("etgm-network-restart"),
                "restart rainbow descriptor retains native restart input gate");
            host.Switch(); host.preferences.rainbowRunToggled = false;
            FloorDescriptor next = Floor(31, 2); SetRainbow(next, true);
            host.BeginHostFloor(next);
            Check(!Rainbow(next) && host.sent[host.sent.Count - 1].bytes[24] == 0,
                "formal begin recaptures false raw toggle instead of stale descriptor value");
        }

        private static void NativeExclusionsAndLocalFallback()
        {
            EtgMultiplayerPlugin client = Endpoint(true, false);
            client.sessionStarted = true; client.currentFloorDescriptor = Floor(40, 2);
            SetRainbow(client.currentFloorDescriptor, true);
            foreach (GameManager.LevelOverrideState state in new[] { GameManager.LevelOverrideState.FOYER,
                GameManager.LevelOverrideState.TUTORIAL, GameManager.LevelOverrideState.CHARACTER_PAST })
            {
                client.world.CurrentLevelOverrideState = state;
                Check(!GameStatsManager.Instance.IsRainbowRun && EntryChests(true, false) == 0,
                    "native getter exclusion retained " + state);
            }
            client.world.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
            Check(GameStatsManager.Instance.IsRainbowRun, "normal floor reaches authoritative getter override");
            Check(EntryChests(false, true) == 1 && EntryChests(false, false) == 0,
                "extracted native entry branch retains fallback placement and no-position refusal");
            client.sessionStarted = false;
            Check(!GameStatsManager.Instance.IsRainbowRun && !client.preferences.rainbowRunToggled,
                "leaving session restores false local preference even with stale descriptor");
            client.preferences.rainbowRunToggled = true; SetRainbow(client.currentFloorDescriptor, false);
            Check(GameStatsManager.Instance.IsRainbowRun, "leaving session restores true local preference");
            client.sessionStarted = true; client.currentFloorDescriptor = null;
            Check(GameStatsManager.Instance.IsRainbowRun, "client without descriptor uses local preference");
            client.currentFloorDescriptor = Floor(40, 2); SetRainbow(client.currentFloorDescriptor, false);
            client.HasManualPeer = false;
            Check(GameStatsManager.Instance.IsRainbowRun, "host role retains its local preference");
            Instance = null;
            Check(GameStatsManager.Instance.IsRainbowRun, "absent plugin retains native local preference");
        }

        private static void WireCompatibility()
        {
            foreach (bool rainbow in new[] { false, true })
            foreach (bool restart in new[] { false, true })
            {
                EtgMultiplayerPlugin client = Endpoint(true, !rainbow);
                FloorDescriptor floor = Floor(50, restart ? 1 : 2);
                floor.restart = restart; floor.cloneSlot = 4;
                SetRainbow(floor, rainbow);
                byte[] packet = BuildFloorDescriptor(floor);
                Check(packet[24] == ((rainbow ? 2 : 0) | (restart ? 1 : 0)) && packet.Length == 28 + floor.scene.Length,
                    "wire flags combine rainbow and restart without changing packet layout");
                client.AcceptFloorDescriptor(packet);
                FloorDescriptor accepted = client.currentFloorDescriptor;
                Check(accepted != null && accepted.epoch == floor.epoch && accepted.generation == floor.generation
                    && accepted.seed == floor.seed && accepted.nextIndex == floor.nextIndex && accepted.scene == floor.scene
                    && accepted.restart == restart && !accepted.resume && accepted.cloneSlot == 4 && Rainbow(accepted) == rainbow,
                    "actual Build and Accept preserve descriptor fields");
            }
            foreach (byte mode in new byte[] { 0, 2, 3 })
            {
                EtgMultiplayerPlugin client = Endpoint(true, false);
                FloorDescriptor floor = Floor(51, 4); floor.bossRushMode = mode;
                floor.nextIndex = mode == 0 ? 1 : 2; floor.resume = true; floor.lobbyMembers = 3;
                SetRainbow(floor, true);
                byte[] packet = BuildFloorDescriptor(floor);
                client.AcceptFloorDescriptor(packet);
                Check(packet[25] == 1 && packet[26] == 0 && packet[27] == mode,
                    "resume serialization suppresses lobby while retaining boss mode " + mode);
                Check(client.currentFloorDescriptor != null && client.currentFloorDescriptor.resume
                    && client.currentFloorDescriptor.bossRushMode == mode && client.clientHostResumeRequired
                    && GameStatsManager.Instance.IsRainbowRun, "resume rainbow admission retains route " + mode);
            }
        }

        private static void CheckpointNativeContextPreferences()
        {
            foreach (bool checkpointRainbow in new[] { false, true })
            {
                CheckpointNativeContext context = new CheckpointNativeContext {
                    mode = (int)GameManager.GameMode.BOSSRUSH, shortcut = 2, injectedFlow = "Bossrush_01_Castle",
                    turbo = true, rainbow = checkpointRainbow, shop = new MidGameStaticShopData(),
                    run = new RunData { SpawnAngryToadie = true, AgdInjectionRunCounts = new[] { 3, 7 } }
                };
                EtgMultiplayerPlugin host = Endpoint(false, !checkpointRainbow);
                host.sessionStarted = true; host.sessionEpoch = 70;
                host.ApplyCheckpointNativeContext(context);
                Check(host.preferences.rainbowRunToggled == checkpointRainbow && GameStatsManager.Instance.IsRainbowRun == checkpointRainbow,
                    "host actual context application restores raw rainbow=" + checkpointRainbow);
                Check(ReferenceEquals(host.checkpointGenerationContext, context) && host.preferences.isTurboMode
                    && host.world.CurrentGameMode == GameManager.GameMode.BOSSRUSH && host.world.LastShortcutFloorLoaded == 2
                    && host.world.InjectedFlowPath == context.injectedFlow && ReferenceEquals(BaseShopController.restored, context.shop),
                    "host complete context application retains other native context effects");
                Check(!ReferenceEquals(host.world.RunData, context.run) && host.world.RunData.SpawnAngryToadie
                    && !ReferenceEquals(host.world.RunData.AgdInjectionRunCounts, context.run.AgdInjectionRunCounts)
                    && host.world.RunData.AgdInjectionRunCounts[0] == 3 && host.world.RunData.AgdInjectionRunCounts[1] == 7,
                    "actual context application clones RunData counters");
                FloorDescriptor resumed = Floor(70, 3);
                resumed.resume = true; resumed.bossRushMode = (byte)GameManager.GameMode.BOSSRUSH; resumed.nextIndex = 2;
                host.BeginHostFloor(resumed);
                byte[] packet = host.sent[host.sent.Count - 1].bytes;
                Check((packet[24] & 2) == (checkpointRainbow ? 2 : 0) && packet[25] == 1,
                    "host formal begin publishes actual restored raw mode");

                EtgMultiplayerPlugin client = Endpoint(true, !checkpointRainbow);
                client.AcceptFloorDescriptor(packet);
                Check(client.currentFloorDescriptor != null && client.clientHostResumeRequired
                    && Rainbow(client.currentFloorDescriptor) == checkpointRainbow,
                    "actual descriptor admission precedes fixture context application");
                FloorDescriptor accepted = client.currentFloorDescriptor;
                client.ApplyCheckpointNativeContext(context);
                Check(client.preferences.rainbowRunToggled == !checkpointRainbow,
                    "client actual context application preserves opposite raw preference=" + !checkpointRainbow);
                Check(ReferenceEquals(client.currentFloorDescriptor, accepted) && GameStatsManager.Instance.IsRainbowRun == checkpointRainbow,
                    "client resumed getter uses accepted descriptor after actual context application");
                Check(ReferenceEquals(client.checkpointGenerationContext, context) && client.preferences.isTurboMode
                    && client.world.CurrentGameMode == GameManager.GameMode.BOSSRUSH && client.world.LastShortcutFloorLoaded == 2
                    && client.world.InjectedFlowPath == context.injectedFlow && ReferenceEquals(BaseShopController.restored, context.shop)
                    && client.world.RunData.SpawnAngryToadie && client.world.RunData.AgdInjectionRunCounts[1] == 7,
                    "client retains non-rainbow native context restoration");
                client.sessionStarted = false;
                Check(client.preferences.rainbowRunToggled == !checkpointRainbow && GameStatsManager.Instance.IsRainbowRun == !checkpointRainbow,
                    "client leaves resumed session and recovers original local preference=" + !checkpointRainbow);
                client.ResetFloorDescriptors(); client.HasManualPeer = false;
                Check(GameStatsManager.Instance.IsRainbowRun == !checkpointRainbow,
                    "client local preference survives descriptor and connection teardown after resume");
                host.Switch(); host.sessionStarted = false;
                Check(host.preferences.rainbowRunToggled == checkpointRainbow && GameStatsManager.Instance.IsRainbowRun == checkpointRainbow,
                    "host retains restored checkpoint preference after session departure");
            }
        }

        private static void InvalidFlags()
        {
            EtgMultiplayerPlugin client = Endpoint(true, false);
            FloorDescriptor first = Floor(61, 2);
            client.AcceptFloorDescriptor(BuildFloorDescriptor(first));
            FloorDescriptor accepted = client.currentFloorDescriptor;
            Check(accepted != null, "invalid flag fixture starts from admitted ordinary descriptor");
            foreach (byte invalid in new byte[] { 4, 128, 255 })
            {
                byte[] packet = BuildFloorDescriptor(Floor(61, 3)); packet[24] = invalid;
                client.AcceptFloorDescriptor(packet);
                Check(ReferenceEquals(accepted, client.currentFloorDescriptor), "unknown rainbow/restart flag rejected " + invalid);
            }
            foreach (int field in new[] { 25, 5, 27 })
            {
                byte[] packet = BuildFloorDescriptor(Floor(61, 3));
                packet[field] = field == 25 ? (byte)2 : field == 5 ? (byte)5 : (byte)1;
                client.AcceptFloorDescriptor(packet);
                Check(ReferenceEquals(accepted, client.currentFloorDescriptor), "existing resume/clone/boss validation retained byte " + field);
            }
            FloorDescriptor invalidRestart = Floor(62, 2); invalidRestart.restart = true; SetRainbow(invalidRestart, true);
            client.AcceptFloorDescriptor(BuildFloorDescriptor(invalidRestart));
            invalidRestart = Floor(62, 1); invalidRestart.restart = invalidRestart.resume = true;
            SetRainbow(invalidRestart, true); client.AcceptFloorDescriptor(BuildFloorDescriptor(invalidRestart));
            Check(ReferenceEquals(accepted, client.currentFloorDescriptor), "restart generation and restart/resume exclusions retained");
        }

#if NPC_RAINBOW_ARK
        private static void ArkRainbowFlagCoexistence()
        {
            foreach (bool gunslinger in new[] { false, true })
            foreach (bool rainbow in new[] { false, true })
            foreach (bool restart in new[] { false, true })
            {
                byte expectedMode = gunslinger ? (byte)2 : (byte)1;
                byte expectedReset = gunslinger ? (byte)2 : (byte)1;
                EtgMultiplayerPlugin host = Endpoint(false, rainbow);
                host.sessionStarted = true; host.sessionEpoch = 80;
                host.world.PrimaryPlayer.CharacterUsesRandomGuns = true;
                host.world.PrimaryPlayer.SetInputOverride("ark");
                new ArkController().RunNativeResetPlayers(gunslinger);
                Check(host.pendingArkReset == expectedReset && !ArkController.IsResettingPlayers
                    && host.world.PrimaryPlayer.factoryResets == (gunslinger ? 0 : 1)
                    && host.world.PrimaryPlayer.CharacterUsesRandomGuns == gunslinger
                    && host.world.PrimaryPlayer.IsVisible && host.world.PrimaryPlayer.inputReasons.Count == 0,
                    "actual Ark reset prefix observes native reset before floor commit");
                FloorDescriptor floor = Floor(80, restart ? 1 : 2);
                floor.scene = gunslinger ? "tt_bullethell" : "fs_coop";
                floor.nextIndex = gunslinger ? 3 : 2;
                floor.pastMode = expectedMode; floor.arkReset = host.pendingArkReset; floor.restart = restart;
                SetRainbow(floor, !rainbow);
                Check(ValidPastRoute(floor) && FloorDestinationAvailable(floor, host.world),
                    "actual route validators admit named native Ark destination " + floor.scene);
                host.BeginHostFloor(floor);
                byte[] packet = host.sent[host.sent.Count - 1].bytes;
                Check(host.pendingArkReset == 0 && Rainbow(floor) == rainbow && floor.arkReset == expectedReset,
                    "merged BeginHostFloor captures rainbow and consumes pending Ark reset");
                Check(packet[7] == (expectedMode | (expectedReset << 2))
                    && packet[24] == ((rainbow ? 2 : 0) | (restart ? 1 : 0)),
                    "packet7 past/reset and packet24 rainbow/restart coexist " + floor.scene + "/" + rainbow + "/" + restart);
                EtgMultiplayerPlugin client = Endpoint(true, !rainbow);
                if (!restart) client.AcceptFloorDescriptor(BuildFloorDescriptor(Floor(80, 1)));
                client.AcceptFloorDescriptor(packet);
                FloorDescriptor accepted = client.currentFloorDescriptor;
                Check(accepted != null && accepted.scene == floor.scene && accepted.generation == floor.generation
                    && accepted.pastMode == expectedMode && accepted.arkReset == expectedReset
                    && accepted.restart == restart && Rainbow(accepted) == rainbow
                    && client.clientArkReset == (restart ? 0 : expectedReset),
                    "actual Accept preserves both flag bytes and schedules only continuing live-player reset");
                Check(client.preferences.rainbowRunToggled == !rainbow,
                    "Ark flag admission does not overwrite local rainbow preference");
                if (accepted != null)
                {
                    byte[] repeated = BuildFloorDescriptor(accepted);
                    Check(repeated[7] == packet[7] && repeated[24] == packet[24],
                        "accepted Ark and rainbow flags serialize independently");
                }
                FloorDescriptor invalid = Floor(81, 1);
                invalid.pastMode = expectedMode; invalid.arkReset = expectedReset; invalid.restart = true;
                SetRainbow(invalid, rainbow);
                client.AcceptFloorDescriptor(BuildFloorDescriptor(invalid));
                Check(!ValidPastRoute(invalid) && ReferenceEquals(accepted, client.currentFloorDescriptor),
                    "real Ark route validation rejects reset into ordinary castle despite legal rainbow flags");
            }
        }
#endif

        public static int Main(string[] arguments)
        {
            bool contextOnly = arguments.Length == 1 && arguments[0] == "CheckpointContext";
            if (arguments.Length > 1 || (arguments.Length == 1 && arguments[0] != "All" && !contextOnly))
            {
                Console.Error.WriteLine("ERROR unknown rainbow fixture case selection");
                return 2;
            }
            RunCase("real-floor-installer", delegate {
                EtgMultiplayerPlugin plugin = Endpoint(false, false);
                plugin.InstallFloorHooks(new Harmony(HarmonyOwner));
                Patches patches = Harmony.GetPatchInfo(AccessTools.PropertyGetter(typeof(GameStatsManager), "IsRainbowRun"));
                bool installed = false;
                if (patches != null)
                    foreach (Patch patch in patches.Transpilers)
                        if (patch.owner == HarmonyOwner && patch.PatchMethod.Name == "NpcRainbowModeTranspiler") installed = true;
                Check(installed, "real InstallFloorHooks installs rainbow getter transpiler");
            });
            if (errors == 0)
            {
                if (!contextOnly)
                {
                    RunCase("host-rainbow-client-ordinary", delegate { OppositePreferences(true); });
                    RunCase("host-ordinary-client-rainbow", delegate { OppositePreferences(false); });
                    RunCase("raw-early-and-formal-capture", RawCaptureAndBegin);
                    RunCase("native-exclusions-local-fallback-and-placement", NativeExclusionsAndLocalFallback);
                    RunCase("restart-resume-boss-clone-wire", WireCompatibility);
                    RunCase("invalid-flags-and-restart", InvalidFlags);
#if NPC_RAINBOW_ARK
                    RunCase("ark-rainbow-flag-coexistence", ArkRainbowFlagCoexistence);
#else
                    Console.WriteLine("NOT_APPLICABLE ark-rainbow-flag-coexistence selected source predates Ark route fields");
#endif
                }
                RunCase("checkpoint-native-context-local-preferences", CheckpointNativeContextPreferences);
            }
            Console.WriteLine("NPC-RAINBOW cases=" + cases + " checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnityExecution=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
