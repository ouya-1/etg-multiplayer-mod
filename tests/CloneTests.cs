using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public static class Object
    {
        public static void DontDestroyOnLoad(object target) { }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public struct Color { }
    public static class Time { public static float unscaledTime = 10f; }
}

public enum PlayerInputState { AllInput, NoInput }
public enum PlayableCharacters { Pilot, Robot }

public sealed class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public static bool HasInstance { get { return Instance != null; } }
    public bool fadedToBlack;
    public int fadeOutCalls, fadeInCalls;
    public void FadeToBlack(float duration, bool reverse = false, float holdTime = 0f)
    {
        if (reverse) { fadedToBlack = false; fadeInCalls++; }
        else { fadedToBlack = true; fadeOutCalls++; }
    }
}

public sealed class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public bool cameraEnabled = true;
    public void ToggleUICamera(bool enabled) { cameraEnabled = enabled; }
}

public sealed class HealthHaver
{
    public float current, maximum = 10f, armor;
    public bool IsVulnerable, PreventAllDamage;
    public int fullHeals;
    public void FullHeal() { current = maximum; fullHeals++; }
}

public sealed class PlayerController
{
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly List<int> passiveItems = new List<int>();
    public PlayerInputState CurrentInputState = PlayerInputState.NoInput;
    public PlayableCharacters characterIdentity;
    public bool IsGhost;
    public int removals, effects, disposedEffects;
    public bool throwEffect, throwDispose;
    public int GetInstanceID() { return 1; }
    public void RemovePassiveItem(int id)
    {
        int index = passiveItems.IndexOf(id);
        if (index >= 0) { passiveItems.RemoveAt(index); removals++; }
    }
    private IEnumerator HandleCloneEffect()
    {
        try
        {
        effects++;
        Pixelator.Instance.FadeToBlack(0.5f);
        GameUIRoot.Instance.ToggleUICamera(false);
        healthHaver.FullHeal();
        if (characterIdentity == PlayableCharacters.Robot) healthHaver.armor = 6f;
        yield return "fake-native-first-wait";
        if (throwEffect) throw new InvalidOperationException("clone effect failed");
        GameManager manager = GameManager.Instance;
        int target = manager.CurrentGameMode == GameManager.GameMode.SHORTCUT ? 1 + manager.LastShortcutFloorLoaded : 1;
        EtgMultiplayerPlugin.CloneSetNextLevelIndex(manager, target);
        if (manager.CurrentGameMode == GameManager.GameMode.BOSSRUSH)
            EtgMultiplayerPlugin.CloneDelayedBossrushFloor(manager, 0.5f);
        else EtgMultiplayerPlugin.CloneDelayedNextLevel(manager, 0.5f);
        if (passiveItems.Contains(311)) EtgMultiplayerPlugin.CloneRemovePassiveItem(this, 311);
        yield return "fake-native-tail-wait";
        healthHaver.armor = 1f;
        healthHaver.FullHeal();
        if (characterIdentity == PlayableCharacters.Robot) healthHaver.armor = 6f;
        }
        finally
        {
            disposedEffects++;
            if (throwDispose) throw new InvalidOperationException("clone dispose failed");
        }
    }
}

public sealed class GameLevelDefinition
{
    public string dungeonSceneName, dungeonPrefabPath;
}

public sealed class GameManager
{
    public object gameObject = new object();
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool SKIP_FOYER, IsCoopPast, IsGunslingerPast;
    private int nextLevelIndex = 5;
    public int NativeNext { get { return nextLevelIndex; } }
    public string InjectedLevelName = "";
    public int LastShortcutFloorLoaded;
    public bool loading, IsLoadingFirstShortcutFloor;
    public int indexCalls, nextCalls, rushCalls, pauses;
    public GameMode CurrentGameMode;
    public PlayerController PrimaryPlayer = new PlayerController();
    public List<GameLevelDefinition> dungeonFloors = new List<GameLevelDefinition>();
    public void SetNextLevelIndex(int index) { indexCalls++; nextLevelIndex = index; }
    public void DelayedLoadNextLevel(float delay) { nextCalls++; loading = true; }
    public void DelayedLoadBossrushFloor(float delay) { rushCalls++; nextLevelIndex++; loading = true; }
    public void PauseRaw(bool preventUnpausing) { pauses++; }
    public void DoGameOver() { PauseRaw(true); }
    public GameLevelDefinition GetLevelDefinitionFromName(string scene)
    {
        foreach (GameLevelDefinition definition in dungeonFloors)
            if (definition.dungeonSceneName == scene) return definition;
        return null;
    }
}

namespace HarmonyLib
{
    public sealed class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public CodeInstruction(OpCode operation, object target) { opcode = operation; operand = target; }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type owner, string name)
        {
            return owner.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3, CheckpointHeaderSize = 104, CheckpointChunkBytes = 896;
        private const int MaxCheckpointPlayerBytes = 256 * 1024, MaxRecoveryBytes = 1024 * 1024;
        private const byte CheckpointPrepare = 1, CheckpointQuiet = 2, CheckpointCapture = 3, CheckpointUpload = 4,
            CheckpointReceipt = 5, CheckpointRelease = 6, CheckpointRestore = 7, CheckpointCancel = 8;
        private const byte MsgCheckpoint = 0x0E, MsgFloorDescriptor = 0x0B;
        private const uint Magic = 0x4D475445;
        private const float PeerTimeout = 8f;
        private static readonly FieldInfo NativeNextFloor = typeof(GameManager).GetField("nextLevelIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        private bool IsClient, sessionStarted = true, hosting = true, localDowned = true;
        private bool settlementPending, settlementFinalized, gameOverRequested, hostFloorLoading, nextFloorRestartsRun;
        private bool nativeDeathPageOwnsSettlement, settlementVisible, panelOpen;
        private int gameOverRequests, gameOverRequestFailures, hostFloorCounter = 3, hostSeed = 123;
        private string deathSummaryOpenReport;
        private uint sessionEpoch = 17;
        private enum LinkState { Connecting, Connected }
        private LinkState link = LinkState.Connected;
        private byte mySlot;
        private PlayerController coopProtectedPlayer, cookieRevivingPlayer, heroSacrificePlayer;
        private bool localHeroEligible, heroEntryPending, localGunSoulWaiting;
        private bool TryBeginGunSoulReset() { return false; }
        private IEnumerator heroSacrificeRoutine, cookieRevival;
        private int coopProtectedPlayerId = 1;
        private bool coopSavedPreventDamage, coopSavedCollisions = true;
        private Color coopSavedColor;
        private readonly PlayerVitals localVitals = new PlayerVitals();
        private float vitalsSendTimer;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly List<IEnumerator> routines = new List<IEnumerator>();
        private bool checkpointEnabled = true, checkpointLoading;
        private FloorDescriptor checkpointFloor;
        private bool restoreHeal;
        private int restores;
        private struct PeerHandle
        {
            public int id;
            public bool IsValid { get { return id > 0; } }
        }
        private enum TransportKind { Udp, Steam }
        private enum SteamBackendKind { LegacyP2P, Sockets }
        private sealed class SteamSocketsTransportStub
        {
            public bool connected = true;
            public ulong steamId = 9001UL;
            public bool IsPeerConnected(PeerHandle peer) { return connected; }
            public bool TryGetSteamId(PeerHandle peer, out ulong host) { host = steamId; return true; }
            public void ForgetPeer(PeerHandle peer) { }
        }
        private byte lobbyFoyerMask;
        private readonly Dictionary<Peer, object> hitHistories = new Dictionary<Peer, object>();
        private object gunSoulReset, clientRecoveryHandshake;
        private readonly List<object> pendingDrillRoomEvents = new List<object>();
        private readonly List<object> pendingEnemyHits = new List<object>();
        private readonly List<object> coopSignals = new List<object>();
        private bool hasRosterRevision, recoveryRuntimeEnabled = true, hasManualPeer = true;
        private bool HasManualPeer { get { return hasManualPeer; } }
        private string linkError = "";
        private SteamSocketsTransportStub hybridHostTransport, activeTransport, steamSocketsTransport;
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private uint rosterRevision;
        private Guid admissionAttemptId;
        private float sinceLastRx, helloTimer;
        private TransportKind activeTransportKind = TransportKind.Udp;
        private SteamBackendKind steamBackendKind = SteamBackendKind.Sockets;
        private ulong steamSocketsBoundHost;
        private PeerHandle manualPeer, steamSocketsBoundPeer;
        private void ResetLobbyReadiness() { }
        private void DiscardConnectionWork(Peer old) { }
        private void BeginGunSoulWorldRecovery() { }
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void ClearPingSnapshot() { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void RemoveDoctorParticipant(int slot) { }
        private void ClearRemotePlayers() { remotePlayers.Clear(); }
        private void ResetMidRunJoinState() { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void DumpLinkLedger(Peer old, string reason) { }
        private void ResetRatMazeRecoveryBaseline() { }
        private void SetCoopChestMode(bool active) { }
        private void ClearHeroSacrifice() { }
        private void ProtectForRecovery() { }
        private SteamBackendKind SelectedSteamBackendKind() { return steamBackendKind; }
        private void FlushRecoveryWrites() { }
        private void SetManualPeer(PeerHandle target) { manualPeer = target; }
        private void DropDeferredPacketsFrom(PeerHandle old) { }
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason) { }

        private sealed class Peer { public int assignedSlot; public float lastRx; public bool recoveryRequired; public Guid participantId; }
        private sealed class CoopLife { public int deaths = 1; public bool downed = true; public byte reason; public CoopRevivalKind revival; }
        private sealed class PlayerVitals
        {
            public uint sequence;
            public byte flags, curse, statusBits;
            public float health, maximum, armor, lastPacket;
            public double damageTaken, armorLost;
            public int deaths;
            public Vector2 hitboxOffset, hitboxSize;
            public string equipText;
        }
        private sealed class FloorDescriptor
        {
            public byte[] ratSolution;
            public uint epoch;
            public int generation, seed, nextIndex;
            public string scene, customFloorKey;
            public bool restart, resume, rainbow, firstShortcutFloor;
            public byte lobbyMembers, bossRushMode, cloneSlot, pastMode, arkReset, shortcutFloor;
        }
        private sealed class CheckpointSender { public byte[] bytes, digest; public int rawLength; }
        private static class MeterWire
        {
            public const int StatusOffsetInCore = 3;
            public static byte Read(byte value) { return (byte)(value & 31); }
        }
        private void StartCoroutine(IEnumerator routine)
        {
            if (routine.MoveNext()) routines.Add(routine);
        }
        // Unprojected revival subsystems do not run in this Clone fixture.
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private bool TryBeginHeroSacrifice() { return heroEntryPending; }
        private void StopCoroutine(IEnumerator routine) { routines.Remove(routine); }
        private void Advance()
        {
            foreach (IEnumerator routine in new List<IEnumerator>(routines))
                if (!routine.MoveNext()) routines.Remove(routine);
        }
        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool ownsSnapshot,
            bool savedPreventDamage, bool savedCollisions, Color savedColor, Action validate)
        {
            restores++;
            restoreHeal = heal;
            if (ownsSnapshot) player.healthHaver.PreventAllDamage = savedPreventDamage;
        }
        private bool TryBeginHostCheckpoint(FloorDescriptor floor, bool next, string custom)
        {
            checkpointLoading = GameManager.Instance.loading;
            if (checkpointEnabled) checkpointFloor = floor;
            return checkpointEnabled;
        }
        private byte pendingArkReset;
        private static int DerivedSeed(int seed, int generation) { return seed + generation; }
        private static bool IsPastScene(string scene)
        {
            return scene == "tt_past" || scene == "tt_bullethell";
        }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] bytes = new byte[16];
            Array.Copy(packet, offset, bytes, 0, bytes.Length);
            return new Guid(bytes);
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void CaptureSettlementPortraits() { }
        private void CaptureRuntimeWeaponIcons() { }
        private void ClearGhostShots(int slot = -1) { }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private void ReleaseGhostCorpse(int slot) { }
        private void ReleaseMinimapMarkers() { }
        private void ClearGhostExploration() { }
        private void ClearGhosts() { }
        private void ResetMapTeleportPending() { }
        private void EndPersonalBook() { }
        private void FreezeLocalRunControls() { }
        private void BeginSettlement(byte reason) { settlementPending = true; }
        private const string ResourcefulRatScene = "ss_resourcefulrat";
        private const int RatSolutionBytes = 6;
        private static byte[] CaptureRatSolution()
        { throw new NotSupportedException("Rat maze is outside the Clone fixture."); }
        private static void RequireRatSolution(FloorDescriptor floor)
        {
            if (floor.scene == ResourcefulRatScene)
                throw new NotSupportedException("Rat maze is outside the Clone fixture.");
        }
        private void LogBoth(string message) { }
        private bool personalPauseActive;
        private void HandoffPersonalPause() { personalPauseActive = false; }

        private static EtgMultiplayerPlugin Setup(int slot, byte waitingMask)
        {
            GameManager.Instance = new GameManager();
            GameUIRoot.Instance = new GameUIRoot();
            Pixelator.Instance = new Pixelator();
            string[] scenes = { "Foyer", "tt_castle", "tt5", "tt_mines", "tt_catacombs", "tt_forge" };
            foreach (string scene in scenes)
                GameManager.Instance.dungeonFloors.Add(new GameLevelDefinition { dungeonSceneName = scene, dungeonPrefabPath = "Base" });
            GameManager.Instance.PrimaryPlayer.passiveItems.AddRange(new[] { 311, 311, 120 });
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = slot != 0, mySlot = (byte)slot };
            Instance = plugin;
            plugin.coopProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            for (int member = 0; member <= MaxPeers; member++)
            {
                Peer peer = new Peer { assignedSlot = member };
                if (member != slot) plugin.remotePlayers[member] = peer;
                if (member > 0) plugin.peers[member] = peer;
                plugin.coopLives[member] = new CoopLife();
                plugin.playerVitals[member] = new PlayerVitals { flags = (byte)((waitingMask & (1 << member)) != 0 ? 5 : 1) };
            }
            plugin.localCloneWaiting = (waitingMask & (1 << slot)) != 0;
            return plugin;
        }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        public static int Main()
        {
            CloneAbortCases();
            EtgMultiplayerPlugin plugin = Setup(0, 0);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            plugin.sessionStarted = false;
            Check(NetworkClonePrefix(player), "offline native Clone entry remains");
            plugin.sessionStarted = true;
            Check(NetworkClonePrefix(new PlayerController()), "foreign native owner remains");
            Check(!NetworkClonePrefix(player) && plugin.localCloneWaiting, "network Clone records wait only");
            Check(player.effects == 0 && player.removals == 0 && player.healthHaver.fullHeals == 0, "entry neither heals nor consumes");

            plugin = Setup(0, 2);
            plugin.heroEntryPending = true;
            plugin.RequestCoopGameOver();
            Check(plugin.teamCloneSlot == 0 && !plugin.gameOverRequested
                && GameManager.Instance.PrimaryPlayer.effects == 0,
                "pending Hero boundary keeps current priority before Clone");

            plugin = Setup(0, 2);
            plugin.coopLives[3].downed = false;
            Check(!plugin.CoopTeamWiped(-1), "live remote teammate prevents team wipe regardless room");
            plugin.coopLives[3].downed = true;
            Check(plugin.CoopTeamWiped(-1), "all four connected down is team wipe");
            plugin.RequestCoopGameOver();
            Check(plugin.teamCloneSlot == 2 && !plugin.gameOverRequested, "host selects waiting slot1 instead of settlement");
            Check(plugin.clonePreparationPending && GameManager.Instance.pauses == 0, "native effect starts without pausing world");
            Check(plugin.restores == 1 && !plugin.restoreHeal, "Clone exits down without ordinary rescue healing");
            plugin.Advance();
            Check(plugin.checkpointFloor.cloneSlot == 2 && plugin.checkpointFloor.generation == 4, "checkpoint receives chosen slot and next world generation");
            Check(!plugin.checkpointLoading && !GameManager.Instance.loading && GameManager.Instance.nextCalls == 0, "checkpoint begins before native delayed loading");
            Check(plugin.clonePreparationPending, "consumption phase does not end native tail wait");
            Check(GameManager.Instance.PrimaryPlayer.removals == 0, "nonselected host keeps both local Clones");
            plugin.Advance();
            Check(!plugin.clonePreparationPending, "complete native tail releases capture wait");
            Check(!GameUIRoot.Instance.cameraEnabled && Pixelator.Instance.fadedToBlack
                && Pixelator.Instance.fadeInCalls == 0 && plugin.preparedCloneFloor == 4
                && plugin.teamCloneSlot == 2 && plugin.clonePreparationRoutine == null,
                "normal Clone transition retains hidden UI and prepared floor");

            for (int selected = 0; selected <= MaxPeers; selected++)
            {
                plugin = Setup(0, (byte)(1 << selected));
                plugin.RequestCoopGameOver();
                Check(plugin.teamCloneSlot == selected + 1, "host selects actual waiting slot " + selected);
            }
            plugin = Setup(0, 14);
            plugin.peers[1].lastRx = 8f;
            plugin.RequestCoopGameOver();
            Check(plugin.teamCloneSlot == 3, "timeout slot is not selected");
            plugin = Setup(0, 14);
            plugin.peers[1].recoveryRequired = true;
            plugin.RequestCoopGameOver();
            Check(plugin.teamCloneSlot == 3, "recovering slot is not selected");

            plugin = Setup(2, 4);
            player = GameManager.Instance.PrimaryPlayer;
            player.characterIdentity = PlayableCharacters.Robot;
            plugin.RequestCoopGameOver();
            Check(!plugin.gameOverRequested && player.effects == 0, "client waits for explicit host decision");
            plugin.BeginLocalClone(4, 3);
            plugin.BeginLocalClone(4, 3);
            Check(player.effects == 1, "duplicate prepare generation starts one native effect");
            plugin.Advance();
            Check(player.removals == 1 && player.passiveItems.Count == 2 && player.passiveItems.Contains(311), "selected player consumes one of two Clones");
            Check(GameManager.Instance.indexCalls == 0 && GameManager.Instance.nextCalls == 0, "client effect does not set cursor or independently load");
            Check(plugin.clonePreparationPending && player.CurrentInputState == PlayerInputState.NoInput, "client preserves authored input and tail wait");
            plugin.Advance();
            Check(player.healthHaver.fullHeals == 2 && player.healthHaver.armor == 6f, "fake native consumer final full heal and Robot six armor");
            plugin.BeginLocalClone(4, 3);
            Check(player.effects == 1 && player.removals == 1, "descriptor duplicate after tail cannot consume again");
            plugin.localCloneWaiting = true;
            plugin.coopProtectedPlayer = player;
            plugin.RestoreCoopPlayer(false);
            Check(!plugin.localCloneWaiting, "ordinary body restore cancels pending Clone wait");
            PlayerController foreign = new PlayerController();
            foreign.passiveItems.Add(311);
            CloneRemovePassiveItem(foreign, 311);
            Check(foreign.removals == 1, "unrelated native owner removal remains");

            plugin = Setup(0, 0);
            plugin.RequestCoopGameOver();
            Check(plugin.gameOverRequested && GameManager.Instance.pauses == 1, "no Clone retains ordinary host settlement");
            plugin = Setup(1, 0);
            plugin.RequestCoopGameOver();
            Check(!plugin.gameOverRequested, "client cannot invent early failure");
            plugin.settlementPending = true;
            plugin.RequestCoopGameOver();
            Check(plugin.gameOverRequested && GameManager.Instance.pauses == 1, "host announced failure enables client settlement");
            plugin = Setup(0, 2);
            plugin.hostFloorLoading = true;
            plugin.RequestCoopGameOver();
            Check(!plugin.gameOverRequested && GameManager.Instance.PrimaryPlayer.effects == 0, "loading world cannot start another failure or Clone");

            plugin = Setup(0, 1);
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.SHORTCUT;
            GameManager.Instance.LastShortcutFloorLoaded = 2;
            plugin.RequestCoopGameOver();
            plugin.Advance();
            Check(plugin.checkpointFloor.scene == "tt_mines" && plugin.checkpointFloor.nextIndex == 4, "Shortcut retains native starting destination");
            foreach (GameManager.GameMode mode in new[] { GameManager.GameMode.BOSSRUSH, GameManager.GameMode.SUPERBOSSRUSH })
            {
                plugin = Setup(0, 1);
                GameManager.Instance.CurrentGameMode = mode;
                plugin.RequestCoopGameOver();
                plugin.Advance();
                Check(plugin.checkpointFloor.scene == "tt_castle" && plugin.checkpointFloor.nextIndex == 2, "rush target1 maps to Castle cursor2 " + mode);
                Check(plugin.checkpointFloor.bossRushMode == (byte)mode, "rush mode remains " + mode);
            }
            plugin = Setup(0, 1);
            plugin.checkpointEnabled = false;
            plugin.RequestCoopGameOver();
            plugin.Advance();
            Check(GameManager.Instance.nextCalls == 1 && GameManager.Instance.loading, "without checkpoint native delayed call remains");

            byte[] vitals = new byte[56];
            BitConverter.GetBytes(1u).CopyTo(vitals, 4);
            BitConverter.GetBytes(1f).CopyTo(vitals, 8);
            BitConverter.GetBytes(10f).CopyTo(vitals, 12);
            BitConverter.GetBytes(1f).CopyTo(vitals, 48);
            BitConverter.GetBytes(1f).CopyTo(vitals, 52);
            for (int flags = 0; flags <= byte.MaxValue; flags++)
            {
                vitals[1] = (byte)flags;
                int lifeFlags = flags & ~(2 | 32);
                bool valid = (lifeFlags == 0 || lifeFlags == 1 || lifeFlags == 5 || lifeFlags == 9
                    || lifeFlags == 13 || lifeFlags == 17 || lifeFlags == 21)
                    && ((flags & 32) == 0 || (flags & 1) != 0);
                Check((ReadVitalsCore(vitals, 0, "") != null) == valid, "vitals boundary flags " + flags);
            }
            for (byte selected = 0; selected <= 4; selected++)
            {
                byte[] floor = BuildFloorDescriptor(new FloorDescriptor { epoch = 17, generation = 4, seed = 127, nextIndex = 2, scene = "tt_castle", cloneSlot = selected });
                Check(floor[5] == selected && floor.Length == 37, "floor descriptor chosen slot without length change " + selected);
                foreach (byte kind in new[] { CheckpointPrepare, CheckpointCapture })
                {
                    byte[] control = BuildCheckpointPacket(kind, 2, 17, 4, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, 0, selected);
                    Check(control[72] == selected && IsCompleteCheckpointPacket(control), "checkpoint control chosen slot " + selected + " kind " + kind);
                    control[72] = 5;
                    Check(!IsCompleteCheckpointPacket(control), "checkpoint control rejects out of range slot kind " + kind);
                }
            }
            CheckpointSender sender = new CheckpointSender { bytes = new byte[16], digest = new byte[32] };
            sender.digest[0] = 9;
            byte[] upload = BuildCheckpointPacket(CheckpointUpload, 2, 17, 4, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), sender, 0, 4);
            Check(upload[72] == 9 && IsCompleteCheckpointPacket(upload), "upload digest area not overwritten by Clone control field");

            MethodInfo heal = typeof(HealthHaver).GetMethod("FullHeal");
            List<CodeInstruction> instructions = new List<CodeInstruction>();
            foreach (MethodInfo target in new[] { typeof(GameManager).GetMethod("SetNextLevelIndex"), typeof(GameManager).GetMethod("DelayedLoadNextLevel"), typeof(GameManager).GetMethod("DelayedLoadBossrushFloor"), typeof(PlayerController).GetMethod("RemovePassiveItem"), heal })
                instructions.Add(new CodeInstruction(OpCodes.Callvirt, target));
            List<CodeInstruction> rewritten = new List<CodeInstruction>(NetworkCloneTranspiler(instructions));
            Check(rewritten.Count == 5 && ReferenceEquals(rewritten[4], instructions[4]) && Equals(rewritten[4].operand, heal), "synthetic IL retains native FullHeal and instruction identity");
            string[] expected = { "CloneSetNextLevelIndex", "CloneDelayedNextLevel", "CloneDelayedBossrushFloor", "CloneRemovePassiveItem" };
            for (int index = 0; index < expected.Length; index++)
                Check(rewritten[index].opcode == OpCodes.Call && ((MethodInfo)rewritten[index].operand).Name == expected[index], "synthetic IL replaces only " + expected[index]);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static void CloneAbortCases()
        {
            foreach (GameManager.GameMode mode in new[] { GameManager.GameMode.BOSSRUSH, GameManager.GameMode.SUPERBOSSRUSH })
            {
                EtgMultiplayerPlugin plugin = Setup(1, 2);
                GameManager manager = GameManager.Instance;
                manager.CurrentGameMode = mode;
                plugin.BeginLocalClone(4, 2);
                plugin.link = LinkState.Connecting;
                plugin.Advance();
                Check(manager.rushCalls == 0 && manager.nextCalls == 0 && manager.indexCalls == 0
                    && manager.PrimaryPlayer.removals == 0 && manager.PrimaryPlayer.disposedEffects == 1
                    && !plugin.clonePreparationPending && GameUIRoot.Instance.cameraEnabled,
                    "disconnected Clone never resumes nested bossrush route " + mode);
                Check(!Pixelator.Instance.fadedToBlack && Pixelator.Instance.fadeInCalls >= 1,
                    "disconnected Clone reveals faded screen " + mode);
            }
            foreach (string cause in new[] { "disconnect", "epoch", "link", "cancel", "exception", "dispose" })
            {
                EtgMultiplayerPlugin plugin = Setup(1, 2);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                plugin.teamCloneSlot = 2;
                plugin.BeginLocalClone(4, 2);
                Check(plugin.clonePreparationRoutine != null && plugin.clonePreparationPending,
                    "Clone stores owned coroutine " + cause);
                if (cause == "disconnect") plugin.sessionStarted = false;
                if (cause == "epoch") plugin.sessionEpoch++;
                if (cause == "link") plugin.link = LinkState.Connecting;
                if (cause == "exception") player.throwEffect = true;
                if (cause == "dispose") player.throwDispose = true;
                bool threw = false;
                try
                {
                    if (cause == "cancel" || cause == "dispose") plugin.CancelLocalClone();
                    else plugin.Advance();
                }
                catch (InvalidOperationException) { threw = true; }
                Check(threw == (cause == "exception" || cause == "dispose"), "Clone exception surface " + cause);
                Check(!plugin.clonePreparationPending && plugin.clonePreparationRoutine == null
                    && plugin.teamCloneSlot == 0 && plugin.localCloneSlot == 0 && plugin.preparedCloneFloor == -1,
                    "Clone abort releases ownership and retry floor " + cause);
                Check(GameUIRoot.Instance.cameraEnabled && player.disposedEffects == 1,
                    "Clone abort restores UI and disposes native effect " + cause);
                Check(!Pixelator.Instance.fadedToBlack && Pixelator.Instance.fadeInCalls >= 1,
                    "Clone abort reveals faded screen " + cause);
                Check(player.removals == 0 && GameManager.Instance.nextCalls == 0 && GameManager.Instance.rushCalls == 0,
                    "Clone abort does not consume or load " + cause);
                if (cause == "cancel") Check(plugin.routines.Count == 0, "Clone reset stops scheduled routine");
                plugin.routines.Clear();
                plugin.sessionStarted = true; plugin.link = LinkState.Connected;
                player.throwEffect = player.throwDispose = false;
                plugin.BeginLocalClone(4, 2);
                Check(player.effects == 2 && plugin.clonePreparationPending, "Clone same-floor retry after abort " + cause);
                plugin.CancelLocalClone();
            }
            foreach (string path in new[] { "drop", "reconnect-reset", "sockets-rebind-no-recovery" })
            {
                EtgMultiplayerPlugin plugin = Setup(1, 2);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                plugin.teamCloneSlot = 2;
                plugin.BeginLocalClone(4, 2);
                Check(plugin.clonePreparationRoutine != null && plugin.clonePreparationPending && player.effects == 1,
                    "Clone active before fast reconnect " + path);
                if (path == "drop") plugin.DropConnection(new PeerHandle { id = 1 }, new Peer(), "expired");
                else if (path == "reconnect-reset") plugin.ResetCurrentClientForReconnect();
                else
                {
                    plugin.recoveryRuntimeEnabled = false;
                    plugin.activeTransportKind = TransportKind.Steam;
                    plugin.steamSocketsBoundHost = 9001UL;
                    plugin.steamSocketsTransport = new SteamSocketsTransportStub();
                    plugin.manualPeer = new PeerHandle { id = 1 };
                    Check(plugin.RebindSteamClientForReconnect(new PeerHandle { id = 2 }, 9001UL),
                        "Sockets recovery-disabled rebind accepted");
                }
                Check(!plugin.clonePreparationPending && plugin.clonePreparationRoutine == null
                    && plugin.teamCloneSlot == 0 && plugin.localCloneSlot == 0 && plugin.preparedCloneFloor == -1,
                    "Clone canceled immediately on " + path);
                Check(GameUIRoot.Instance.cameraEnabled && player.disposedEffects == 1 && plugin.routines.Count == 0,
                    "Clone UI and native effect disposed on " + path);
                Check(!Pixelator.Instance.fadedToBlack && Pixelator.Instance.fadeInCalls >= 1,
                    "Clone abort reveals faded screen on " + path);
                // Simulate fast same-epoch reconnect before next coroutine MoveNext.
                plugin.link = LinkState.Connected;
                plugin.Advance();
                Check(player.removals == 0 && GameManager.Instance.nextCalls == 0 && GameManager.Instance.rushCalls == 0 && player.effects == 1,
                    "fast same-epoch reconnect does not resume stale Clone " + path);
                plugin.BeginLocalClone(4, 2);
                Check(player.effects == 2 && plugin.clonePreparationPending,
                    "Clone same-floor retry succeeds after fast reconnect " + path);
                plugin.CancelLocalClone();
            }
        }
    }
}
