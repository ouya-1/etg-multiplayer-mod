using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.room; }
    }
    public struct Color { }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject { }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    { public static float Min(float left, float right) { return Math.Min(left, right); } }
}

namespace Dungeonator
{
    public sealed class RoomHandler { }
    public sealed class DungeonData { public readonly RoomHandler room = new RoomHandler(); }
    public sealed class Dungeon
    {
        public readonly DungeonData data = new DungeonData();
        public NativeWorldEndpoint WorldEndpoint;
        private IEnumerator HandleDarkSoulsReset_CR(PlayerController player, bool dropItems, int cap)
        {
            WorldEndpoint = new NativeWorldEndpoint(player);
            return WorldEndpoint;
        }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type owner, string name)
        {
            return owner.GetMethod(name, BindingFlags.Instance | BindingFlags.Static
                | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

public enum PlayableCharacters { Marine, Robot }
public enum PlayerInputState { NoInput, AllInput }

public sealed class HealthHaver
{
    public float CursedMaximum = 6f, Armor;
    public int FullHealCalls;
    public void FullHeal() { FullHealCalls++; }
}

public sealed class NativeYieldEndpoint : IEnumerator, IDisposable
{
    private readonly PlayerController owner;
    private readonly string stage;
    public readonly object YieldToken = new object();
    public int Moves, CompletedBodies, Disposals;
    public bool GhostAtNativeFlagWrite;
    public float NativeFlagValue;

    public NativeYieldEndpoint(PlayerController owner, string stage)
    { this.owner = owner; this.stage = stage; }

    public object Current { get { return YieldToken; } }

    public bool MoveNext()
    {
        owner.ObserveScope();
        Moves++;
        if (Moves == 1 && !(stage == "resurrection" && owner.SynchronousResurrection)) return true;
        if (owner.ThrowStage == stage) throw new InvalidOperationException("native-" + stage + "-failure");
        if (stage == "resurrection")
        {
            GhostAtNativeFlagWrite = owner.IsGhost;
            owner.ChangeSpecialShaderFlag(0, 0f);
            NativeFlagValue = owner.SpecialShaderFlag;
            owner.IsGhost = false;
        }
        CompletedBodies++;
        return false;
    }

    public void Reset() { throw new NotSupportedException(); }
    public void Dispose() { owner.ObserveScope(); Disposals++; }
}

public sealed class NativeWorldEndpoint : IEnumerator, IDisposable
{
    private readonly PlayerController player;
    public int Moves, Disposals, FallDispatches;
    public NativeWorldEndpoint(PlayerController player) { this.player = player; }
    public object Current { get { return null; } }
    public bool MoveNext()
    {
        Moves++;
        if (Moves == 1) return true;
        FallDispatches++;
        EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetFallSpawn(player, 0f);
        return false;
    }
    public void Reset() { throw new NotSupportedException(); }
    public void Dispose() { Disposals++; }
}

public sealed class PlayerController
{
    public readonly Transform transform = new Transform();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly List<IEnumerator> Scheduled = new List<IEnumerator>();
    public readonly List<bool> ScopeObservations = new List<bool>();
    public NativeYieldEndpoint ResurrectionEndpoint, LandingEndpoint;
    public IEnumerator ResurrectionWrapper;
    public PlayableCharacters characterIdentity = PlayableCharacters.Robot;
    public bool IsDarkSoulsHollow;
    public bool IsGhost;
    public float SpecialShaderFlag;
    public int ShaderFlagWrites;
    public bool SynchronousResurrection;
    public PlayerInputState CurrentInputState;
    public RoomHandler CurrentRoom;
    public string ThrowStage;
    public int ContinueCalls, LandingCalls, Reinitializations, Stops, DirectFallCalls;

    public int GetInstanceID() { return 17; }
    public void Reinitialize() { Reinitializations++; }
    public void ForceChangeRoom(RoomHandler room) { CurrentRoom = room; }
    public void HandleDarkSoulsHollowTransition(bool hollow) { IsDarkSoulsHollow = hollow; }
    public void ChangeSpecialShaderFlag(int flagIndex, float value)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GhostSpecialFlagPrefix(this, flagIndex, ref value);
        if (flagIndex == 0) { SpecialShaderFlag = value; ShaderFlagWrites++; }
    }

    public void ObserveScope()
    {
        ScopeObservations.Add(ReferenceEquals(EtgMultiplayer.EtgMultiplayerPlugin.ObservedRevivingPlayer, this));
    }

    private void ContinueDarkSoulResetCoop()
    {
        ContinueCalls++;
        ObserveScope();
        ResurrectionEndpoint = new NativeYieldEndpoint(this, "resurrection");
        IEnumerator routine = ResurrectionEndpoint;
        EtgMultiplayer.EtgMultiplayerPlugin.GunSoulRecoveryResurrectionPostfix(this, ref routine);
        ResurrectionWrapper = routine;
        StartCoroutine(routine);
        healthHaver.FullHeal();
    }

    private IEnumerator HandleFallSpawn(float delay)
    {
        LandingCalls++;
        LandingEndpoint = new NativeYieldEndpoint(this, "landing");
        return LandingEndpoint;
    }

    public void DoInitialFallSpawn(float delay)
    {
        DirectFallCalls++;
        StartCoroutine(HandleFallSpawn(delay));
    }

    public void StartCoroutine(IEnumerator routine)
    {
        Scheduled.Add(routine);
        if (!routine.MoveNext()) Scheduled.Remove(routine);
    }

    public void StopCoroutine(IEnumerator routine) { Stops++; Scheduled.Remove(routine); }

    public void Advance()
    {
        foreach (IEnumerator routine in new List<IEnumerator>(Scheduled))
            if (!routine.MoveNext()) Scheduled.Remove(routine);
    }
}

public sealed class MainCameraController
{
    public int Forces;
    public void ForceToPlayerPosition(PlayerController player) { Forces++; }
}

public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public bool PreventPausing;
    public int Unpauses;
    public PlayerController PrimaryPlayer = new PlayerController();
    public readonly Dungeon Dungeon = new Dungeon();
    public readonly MainCameraController MainCameraController = new MainCameraController();
    public void ForceUnpause() { Unpauses++; }
}

public sealed class Pixelator
{
    public static readonly Pixelator Instance = new Pixelator();
    public void FadeToBlack(float duration, bool reverse) { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulRecovery
        {
            public int pendingCursedMaximum;
            public bool hollow;
            public uint personalSequence;
        }

        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private uint sessionEpoch = 7;
        private int myFloor = 3;
        private GunSoulRecoveryRevival gunSoulRecoveryRevival, startingGunSoulRecoveryRevival;
        private PlayerController cookieRevivingPlayer, coopProtectedPlayer;
        private int coopProtectedPlayerId;
        private bool coopSavedCollisions = true;
        private Color coopSavedColor;
        private object pendingTeleporterJournalPosition = new object();
        private uint sequenceValue = 4;
        private int sequenceWrites;
        private readonly List<string> errors = new List<string>();
        private readonly PlayerController previousScope = new PlayerController();
        private bool IsClient = true, gunSoulWorldRecovering, gunSoulWorldRecoveryReady;
        private byte mySlot = 1;
        private int localGunSoulCursedMaximum = 2;
        private readonly Guid participantId = new Guid("10000000-0000-0000-0000-000000000001");
        private GunSoulResetPlan gunSoulReset;
        private IEnumerator gunSoulRoutine;
        private byte[] pendingGunSoulBonfire;
        private float gunSoulWorldRequestAt, gunSoulSendAt;
        private uint gunSoulCompletedSequence = 4, gunSoulWorldOnlineStartSequence;
        private GunSoulRecovery gunSoulOnlineRevival;
        private GunSoulResetWire.Frame gunSoulWorldEnd;
        private readonly HashSet<uint> gunSoulWorldAppliedPlans = new HashSet<uint>();
        private readonly List<IEnumerator> worldScheduled = new List<IEnumerator>();
        private int worldStops;
        private sealed class Peer
        {
            public int assignedSlot;
            public Guid participantId;
        }
        private readonly PeerHandle manualPeer = new PeerHandle { id = 41 };
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<Peer, object> hitHistories = new Dictionary<Peer, object>();
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // No HUD signals in this fixture.
        private readonly List<object> pendingDrillRoomEvents = new List<object>(), pendingEnemyHits = new List<object>();
        private object clientRecoveryHandshake;
        private Guid admissionAttemptId = new Guid("20000000-0000-0000-0000-000000000002");
        private readonly Guid connectionProcessId = new Guid("30000000-0000-0000-0000-000000000003");
        private bool hosting, hasRosterRevision = true, clientRecoveryRequired;
        private bool TransportReady = true, peerSendable = true, contentHelloHeld;
        private byte lobbyFoyerMask;
        private uint rosterRevision;
        private float sinceLastRx, helloTimer, connectionRetryTimer;
        private int connectionRetryCount;
        private long contentManifestHeldBack;
        private LinkState link = LinkState.Connected;
        private string linkError = "";
        private const uint FixtureContent = 11171118u;
        private readonly List<byte[]> helloPackets = new List<byte[]>();
        private readonly List<PeerHandle> helloTargets = new List<PeerHandle>();
        private readonly List<byte> protectedSlots = new List<byte>();

        private uint gunSoulPersonalSequence
        {
            get { return sequenceValue; }
            set { sequenceValue = value; sequenceWrites++; }
        }

        public static PlayerController ObservedRevivingPlayer { get { return Instance.cookieRevivingPlayer; } }

        private void ProtectForRecovery() { protectedSlots.Add(mySlot); }
        private void RecoverCoopPitFall(PlayerController player) { }
        private void RestoreCoopStatusLayer(PlayerController player) { }
        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool ownsSnapshot,
            bool damage, bool collisions, Color color, Action validate) { }
        private void SetRecoveryError(string error) { errors.Add(error); }
        private void RequireRecovery(bool condition, string message)
        { if (!condition) throw new InvalidDataException(message); }
        private void ClearBossRevival() { }
        private void ResetRatMazeRecoveryBaseline() { }
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void CancelLocalClone() { }
        private void ResetMidRunJoinState() { }
        private void ResetMapTeleportPending() { }
        private void ClearRemotePlayers() { remotePlayers.Clear(); }
        private sealed class FixtureHybridTransport
        {
            public void ForgetPeer(PeerHandle peer) { throw new NotSupportedException("Host transport is outside client revival tests."); }
        }
        private FixtureHybridTransport hybridHostTransport;
        private object activeTransport;
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool enabled) { }
        private void ClearHeroSacrifice() { }
        private void ResetLobbyReadiness() { }
        private void DiscardConnectionWork(Peer peer) { }
        private void ClearPingSnapshot() { }
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason) { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private bool personalPauseActive;
        private void EndPersonalBook() { }
        private void HandoffPersonalPause() { }
        private void RemoveDoctorParticipant(int slot) { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void ClearGhosts() { }
        private void DumpLinkLedger(Peer peer, string reason) { }
        private void LogBoth(string message) { }
        private void NoteContentDeferral(string side) { }
        private bool PeerSendable(PeerHandle peer) { return peerSendable; }
        private uint LocalContentFingerprint() { return FixtureContent; }
        private void SendTo(byte[] packet, PeerHandle target)
        {
            helloPackets.Add((byte[])packet.Clone());
            helloTargets.Add(target);
        }

        private void StartCoroutine(IEnumerator routine)
        {
            worldScheduled.Add(routine);
            if (!routine.MoveNext()) worldScheduled.Remove(routine);
        }

        private void StopCoroutine(IEnumerator routine) { worldStops++; worldScheduled.Remove(routine); }

        private void AdvanceWorld()
        {
            foreach (IEnumerator routine in new List<IEnumerator>(worldScheduled))
                if (!routine.MoveNext()) worldScheduled.Remove(routine);
        }

        private static int cases, checks, failures, infrastructure;
        private static string activeCase;
        private sealed class AssertionFailure : Exception { }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + activeCase + " :: " + name);
            throw new AssertionFailure();
        }

        private static void Run(string name, Action<EtgMultiplayerPlugin> body)
        {
            cases++;
            activeCase = name;
            Console.WriteLine("CASE " + name);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            GameManager.Instance = new GameManager();
            plugin.cookieRevivingPlayer = plugin.previousScope;
            plugin.coopProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            plugin.coopProtectedPlayerId = plugin.coopProtectedPlayer.GetInstanceID();
            int failuresBefore = failures, errorsBefore = infrastructure, checksBefore = checks;
            try
            {
                body(plugin);
                if (checks == checksBefore) throw new InvalidOperationException("Scenario reached no assertion.");
            }
            catch (AssertionFailure) { }
            catch (Exception error)
            {
                infrastructure++;
                Console.WriteLine("ERROR " + name + " :: " + error);
            }
            finally
            {
                try
                {
                    plugin.ClearGunSoulRecoveryRevival();
                    foreach (IEnumerator routine in plugin.worldScheduled) ((IDisposable)routine).Dispose();
                    plugin.worldScheduled.Clear();
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    foreach (IEnumerator routine in player.Scheduled) ((IDisposable)routine).Dispose();
                    player.Scheduled.Clear();
                }
                catch (Exception error)
                {
                    infrastructure++;
                    Console.WriteLine("ERROR " + name + " :: cleanup " + error);
                }
            }
            Console.WriteLine("CASE_RESULT " + name + " checks=" + (checks - checksBefore)
                + " failures=" + (failures - failuresBefore) + " errors=" + (infrastructure - errorsBefore));
            if (failures == failuresBefore && infrastructure == errorsBefore) Console.WriteLine("PASS " + name);
        }

        private bool Prepare(GunSoulRecovery saved, uint requested, out uint applied)
        {
            return PrepareGunSoulRecoveryRevival(saved, 2, 3, requested,
                new Vector3(10.5f, 20.5f, -0.1f), out applied);
        }

        private static GunSoulRecovery Snapshot()
        { return new GunSoulRecovery { personalSequence = 4, pendingCursedMaximum = 2, hollow = true }; }

        private void CheckScopes(PlayerController player)
        {
            Check(player.ScopeObservations.Count > 0 && player.ScopeObservations.TrueForAll(value => value),
                "native move and dispose use the revival player scope");
            Check(ReferenceEquals(cookieRevivingPlayer, previousScope) && startingGunSoulRecoveryRevival == null,
                "native calls restore the previous scope");
        }

        private void StagedCompletion()
        {
            GunSoulRecovery saved = Snapshot();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            uint applied;
            bool ready = Prepare(saved, 5, out applied);
            Check(!ready && applied == 0 && sequenceWrites == 0 && sequenceValue == 4,
                "resurrection yield cannot commit");
            Check(gunSoulRecoveryRevival.resurrection != null
                && ReferenceEquals(player.ResurrectionWrapper, gunSoulRecoveryRevival.resurrection)
                && !ReferenceEquals(player.ResurrectionWrapper, player.ResurrectionEndpoint),
                "Continue uses the actual postfix wrapper");
            Check(!gunSoulRecoveryRevival.resurrection.completed && player.ResurrectionEndpoint.Moves == 1
                && ReferenceEquals(player.ResurrectionWrapper.Current, player.ResurrectionEndpoint.YieldToken)
                && player.LandingCalls == 0, "resurrection forwards its yield before landing starts");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && player.ContinueCalls == 1 && player.healthHaver.FullHealCalls == 1
                && player.ResurrectionEndpoint.Moves == 1, "pending resurrection does not restart native work");
            CheckScopes(player);

            player.Advance();
            Check(gunSoulRecoveryRevival.resurrection.completed && player.ResurrectionEndpoint.CompletedBodies == 1
                && player.ResurrectionEndpoint.Disposals == 1 && sequenceWrites == 0,
                "resurrection exhaustion alone does not commit");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && applied == 0 && sequenceWrites == 0 && sequenceValue == 4,
                "landing yield cannot commit");
            Check(gunSoulRecoveryRevival.landing != null && !gunSoulRecoveryRevival.landing.completed
                && player.LandingEndpoint.Moves == 1 && player.LandingCalls == 1
                && ReferenceEquals(gunSoulRecoveryRevival.landing.Current, player.LandingEndpoint.YieldToken),
                "landing wrapper forwards its native yield");
            Check(player.transform.position.x == 10.5f && player.transform.position.y == 20.5f
                && player.transform.position.z == -0.1f && player.CurrentRoom == GameManager.Instance.Dungeon.data.room
                && player.healthHaver.CursedMaximum == 2f && player.IsDarkSoulsHollow && player.healthHaver.Armor == 2f
                && pendingTeleporterJournalPosition == null, "helper installs the requested position cap hollow and robot armor");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && sequenceWrites == 0 && player.ContinueCalls == 1 && player.LandingCalls == 1,
                "pending landing does not restart native work");
            player.Advance();
            Check(gunSoulRecoveryRevival.landing.completed && player.LandingEndpoint.CompletedBodies == 1
                && player.LandingEndpoint.Disposals == 1 && sequenceWrites == 0,
                "landing exhaustion waits for the completion call");
            ready = Prepare(saved, 5, out applied);
            Check(ready && applied == 5 && sequenceValue == 5 && sequenceWrites == 1
                && gunSoulRecoveryRevival.completed, "both completed stages commit exactly once");
            for (int repeat = 0; repeat < 3; repeat++)
            {
                ready = Prepare(saved, 5, out applied);
                Check(ready && applied == 5 && sequenceWrites == 1 && player.ContinueCalls == 1
                    && player.LandingCalls == 1 && player.healthHaver.FullHealCalls == 1,
                    "completed calls preserve sequence and do not repeat native work");
            }
            Check(errors.Count == 0 && player.Scheduled.Count == 0, "successful completion has no error or pending routine");
            CheckScopes(player);
        }

        private void NativeFailure(string stage)
        {
            GunSoulRecovery saved = Snapshot();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.ThrowStage = stage;
            uint applied;
            Prepare(saved, 5, out applied);
            if (stage == "landing")
            {
                player.Advance();
                Prepare(saved, 5, out applied);
            }
            NativeYieldEndpoint endpoint = stage == "landing" ? player.LandingEndpoint : player.ResurrectionEndpoint;
            Check(endpoint != null && endpoint.Moves == 1, "failing stage reached its native yield");
            player.Advance();
            Check(endpoint.Moves == 2 && endpoint.CompletedBodies == 0 && endpoint.Disposals == 1
                && gunSoulRecoveryRevival.failed, "native exception fails and disposes the actual wrapper");
            bool ready = Prepare(saved, 5, out applied);
            Check(!ready && applied == 0 && sequenceWrites == 0 && sequenceValue == 4,
                "native exception cannot commit");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && player.ContinueCalls == 1 && player.LandingCalls == (stage == "landing" ? 1 : 0)
                && player.healthHaver.FullHealCalls == 1 && sequenceWrites == 0,
                "failed attempt does not retry native work");
            Check(errors.Count == 1 && errors[0].Contains("native-" + stage + "-failure")
                && player.Scheduled.Count == 0, "native exception remains visible without a scheduled routine");
            CheckScopes(player);
        }

        private void Retire(string identity, bool landing)
        {
            GunSoulRecovery saved = Snapshot();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            uint applied;
            Prepare(saved, 5, out applied);
            if (landing)
            {
                player.Advance();
                Prepare(saved, 5, out applied);
            }
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            NativeYieldEndpoint endpoint = landing ? player.LandingEndpoint : player.ResurrectionEndpoint;
            Check(endpoint != null && endpoint.Moves == 1, "retirement starts from a pending native yield");
            if (identity == "player") GameManager.Instance.PrimaryPlayer = new PlayerController();
            else sessionEpoch++;
            player.Advance();
            Check(attempt.failed && endpoint.Moves == 1 && endpoint.CompletedBodies == 0 && endpoint.Disposals == 1,
                "retired wrapper stops before another native move");
            Check(sequenceWrites == 0 && sequenceValue == 4 && player.Scheduled.Count == 0,
                "retired attempt cannot commit");
            ClearGunSoulRecoveryRevival();
            Check(gunSoulRecoveryRevival == null && endpoint.Disposals == 1 && player.ContinueCalls == 1,
                "retirement cleanup releases the attempt without replay");
            CheckScopes(player);
        }

        private void ClearPending(bool landing)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            uint applied;
            GunSoulRecovery saved = Snapshot();
            Prepare(saved, 5, out applied);
            if (landing)
            {
                player.Advance();
                Prepare(saved, 5, out applied);
            }
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            NativeYieldEndpoint endpoint = landing ? player.LandingEndpoint : player.ResurrectionEndpoint;
            ClearGunSoulRecoveryRevival();
            player.Advance();
            Check(gunSoulRecoveryRevival == null && attempt.failed && endpoint.Moves == 1
                && endpoint.Disposals == 1 && player.Scheduled.Count == 0 && sequenceWrites == 0,
                "clear cancels pending native work without committing");
            int stops = player.Stops;
            ClearGunSoulRecoveryRevival();
            Check(player.Stops == stops && endpoint.Disposals == 1, "clear is idempotent");
            CheckScopes(player);
        }

        private void SavedSequence(uint requested)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulRecovery saved = Snapshot();
            saved.personalSequence = sequenceValue = 5;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                uint applied;
                bool ready = Prepare(saved, requested, out applied);
                Check(ready && applied == 0 && sequenceValue == 5 && sequenceWrites == 0
                    && gunSoulRecoveryRevival == null && player.ContinueCalls == 0 && player.LandingCalls == 0
                    && player.healthHaver.FullHealCalls == 0 && player.Scheduled.Count == 0,
                    "saved personal sequence suppresses already committed native work");
            }
        }

        private GunSoulResetPlan StartLive(bool synchronous)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.IsGhost = true;
            player.SynchronousResurrection = synchronous;
            gunSoulReset = new GunSoulResetPlan { frame = new GunSoulResetWire.Frame {
                sequence = 5, phase = 1, selected = 1, members = 3, participant = participantId,
                deaths = 2, cellX = 10, cellY = 20 } };
            PrepareGunSoulPlayer();
            return gunSoulReset;
        }

        private void StartLiveWorld()
        {
            gunSoulReset.frame.phase = 2;
            gunSoulRoutine = RunGunSoulWorld();
            StartCoroutine(gunSoulRoutine);
        }

        private void LiveResurrectionHandoff(bool synchronous)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulResetPlan plan = StartLive(synchronous);
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            Check(attempt != null && attempt.saved == null && attempt.resurrection != null
                && ReferenceEquals(player.ResurrectionWrapper, attempt.resurrection)
                && attempt.resurrection.completed == synchronous && plan.localReady && plan.receipts[1] == 1,
                "live prepare captures the actual resurrection wrapper with no saved snapshot");
            Check(player.ContinueCalls == 1 && player.healthHaver.FullHealCalls == 1 && player.LandingCalls == 0,
                "phase one performs one native Continue and no landing");
            BeginGunSoulWorldRecovery();
            Check(gunSoulWorldRecovering && gunSoulReset == null && ReferenceEquals(gunSoulRecoveryRevival, attempt)
                && gunSoulWorldOnlineStartSequence == 4 && player.ResurrectionEndpoint.Disposals == (synchronous ? 1 : 0),
                "Begin preserves the live revival attempt while retiring its reset plan");
            GunSoulRecovery saved = Snapshot();
            uint applied;
            bool ready = Prepare(saved, 5, out applied);
            Check(player.ContinueCalls == 1 && player.healthHaver.FullHealCalls == 1
                && ReferenceEquals(gunSoulRecoveryRevival, attempt), "live handoff must not repeat Continue or FullHeal");
            Check(!ready && applied == 0 && sequenceWrites == 0 && ReferenceEquals(attempt.saved, saved)
                && attempt.position.x == 10.5f && attempt.position.y == 20.5f,
                "helper adopts the live attempt and requested recovery result");
            if (!synchronous)
            {
                Check(player.LandingCalls == 0 && !attempt.resurrection.completed,
                    "yielding resurrection handoff waits before starting landing");
                player.Advance();
                ready = Prepare(saved, 5, out applied);
            }
            Check(!ready && attempt.resurrection.completed && attempt.landing != null && !attempt.landing.completed
                && player.LandingCalls == 1 && sequenceWrites == 0, "handoff starts its only landing after resurrection completes");
            int reinitializations = player.Reinitializations;
            ready = Prepare(saved, 5, out applied);
            Check(!ready && player.ContinueCalls == 1 && player.LandingCalls == 1
                && player.Reinitializations == reinitializations && sequenceWrites == 0,
                "pending handoff repeats neither native action nor result preparation");
            player.Advance();
            Check(attempt.landing.completed && sequenceWrites == 0, "native landing completion alone does not commit the handoff");
            ready = Prepare(saved, 5, out applied);
            Check(ready && applied == 5 && sequenceWrites == 1 && sequenceValue == 5,
                "handoff commits once after both native actions complete");
            ready = Prepare(saved, 5, out applied);
            Check(ready && applied == 5 && sequenceWrites == 1 && player.ContinueCalls == 1
                && player.LandingCalls == 1 && player.healthHaver.FullHealCalls == 1,
                "completed handoff never repeats native actions or its commit");
            CheckScopes(player);
        }

        private void LiveLandingHandoff(bool completedBeforeBegin, bool failLanding)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulResetPlan plan = StartLive(true);
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            StartLiveWorld();
            AdvanceWorld();
            NativeYieldEndpoint landing = player.LandingEndpoint;
            Check(plan.localDone && !plan.running && gunSoulRoutine == null && gunSoulWorldAppliedPlans.Contains(5)
                && landing != null && landing.Moves == 1 && player.LandingCalls == 1,
                "real world iterator dispatches a live landing before its own completion");
            Check(player.Scheduled.Count == 1 && landing.CompletedBodies == 0,
                "live landing is still pending when the world iterator completes");
            if (completedBeforeBegin) player.Advance();
            BeginGunSoulWorldRecovery();
            Check(gunSoulReset == null && ReferenceEquals(gunSoulRecoveryRevival, attempt)
                && landing.CompletedBodies == (completedBeforeBegin ? 1 : 0)
                && player.Scheduled.Count == (completedBeforeBegin ? 0 : 1) && gunSoulWorldAppliedPlans.Contains(5),
                "Begin preserves live landing ownership and completion state");
            player.transform.position = new Vector3(-5f, -6f, 0f);
            player.healthHaver.CursedMaximum = 6f;
            player.healthHaver.Armor = 6f;
            player.IsDarkSoulsHollow = false;
            GunSoulRecovery saved = Snapshot();
            uint applied;
            int previousReinitializations = player.Reinitializations;
            int previousCameraForces = GameManager.Instance.MainCameraController.Forces;
            bool ready = Prepare(saved, 5, out applied);
            Check(player.ContinueCalls == 1 && player.healthHaver.FullHealCalls == 1 && player.LandingCalls == 1
                && ReferenceEquals(player.LandingEndpoint, landing) && ReferenceEquals(gunSoulRecoveryRevival, attempt),
                "live landing handoff must not start a second native action");
            Check(player.transform.position.x == 10.5f && player.transform.position.y == 20.5f
                && player.transform.position.z == -0.1f && player.healthHaver.CursedMaximum == 2f
                && player.IsDarkSoulsHollow && player.healthHaver.Armor == 2f
                && player.CurrentRoom == GameManager.Instance.Dungeon.data.room && pendingTeleporterJournalPosition == null
                && player.Reinitializations == previousReinitializations + 1
                && GameManager.Instance.MainCameraController.Forces == previousCameraForces + 1,
                "live landing handoff restores rolled back position cap hollow armor and camera");
            Check(ready == completedBeforeBegin && applied == (completedBeforeBegin ? 5u : 0u)
                && sequenceWrites == (completedBeforeBegin ? 1 : 0),
                "recovery commit waits for the retained live landing to finish");
            int preparedReinitializations = player.Reinitializations;
            int preparedCameraForces = GameManager.Instance.MainCameraController.Forces;
            ready = Prepare(saved, 5, out applied);
            Check(ready == completedBeforeBegin && player.Reinitializations == preparedReinitializations
                && GameManager.Instance.MainCameraController.Forces == preparedCameraForces
                && player.LandingCalls == 1 && player.ContinueCalls == 1,
                "pending handoff does not reinitialize or reinstall the recovery result");
            if (!completedBeforeBegin)
            {
                if (failLanding) player.ThrowStage = "landing";
                player.Advance();
                Check(landing.Disposals == 1 && sequenceWrites == 0,
                    "retained landing exhausts or fails without committing by itself");
            }
            ready = Prepare(saved, 5, out applied);
            if (failLanding)
            {
                Check(!ready && applied == 0 && sequenceWrites == 0 && attempt.failed
                    && errors.Count == 1 && errors[0].Contains("native-landing-failure"),
                    "failed retained landing cannot commit or disappear as success");
            }
            else
            {
                Check(ready && applied == 5 && sequenceWrites == 1 && sequenceValue == 5 && errors.Count == 0,
                    "completed retained landing commits exactly one recovery result");
            }
            ready = Prepare(saved, 5, out applied);
            Check(ready == !failLanding && sequenceWrites == (failLanding ? 0 : 1)
                && player.ContinueCalls == 1 && player.LandingCalls == 1 && player.healthHaver.FullHealCalls == 1
                && player.Reinitializations == preparedReinitializations && player.Scheduled.Count == 0,
                "settled live landing handoff never replays native work or preparation");
            CheckScopes(player);
        }

        private void LiveWorldInterrupted()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulResetPlan plan = StartLive(true);
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            StartLiveWorld();
            NativeWorldEndpoint world = GameManager.Instance.Dungeon.WorldEndpoint;
            Check(plan.running && !plan.localDone && world.Moves == 1 && player.LandingCalls == 0,
                "world interruption starts before native landing dispatch");
            BeginGunSoulWorldRecovery();
            Check(worldStops == 1 && world.Disposals == 1 && !plan.running && !plan.localDone
                && gunSoulRoutine == null && worldScheduled.Count == 0 && !gunSoulWorldAppliedPlans.Contains(5)
                && ReferenceEquals(gunSoulRecoveryRevival, attempt),
                "Begin disposes the interrupted world while preserving the player's revival");
            BeginGunSoulWorldRecovery();
            AdvanceWorld();
            Check(worldStops == 1 && world.Disposals == 1 && world.FallDispatches == 0,
                "repeated Begin cannot resume or redispose the retired world iterator");
            GunSoulRecovery saved = Snapshot();
            uint applied;
            bool ready = Prepare(saved, 5, out applied);
            Check(!ready && player.ContinueCalls == 1 && player.healthHaver.FullHealCalls == 1
                && player.LandingCalls == 1 && sequenceWrites == 0,
                "recovery starts only the landing missing from the interrupted world");
            player.Advance();
            ready = Prepare(saved, 5, out applied);
            Check(ready && applied == 5 && sequenceWrites == 1 && world.FallDispatches == 0
                && player.ContinueCalls == 1 && player.LandingCalls == 1,
                "interrupted world handoff commits once after the missing landing finishes");
            CheckScopes(player);
        }

        private static Guid PacketGuid(byte[] packet, int offset)
        {
            byte[] value = new byte[16];
            Array.Copy(packet, offset, value, 0, value.Length);
            return new Guid(value);
        }

        private void LiveGhostFlagHandoff(bool phaseTwo)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            StartLive(true);
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            NativeYieldEndpoint resurrection = player.ResurrectionEndpoint;
            Check(attempt.resurrection.completed && resurrection.GhostAtNativeFlagWrite
                && resurrection.NativeFlagValue == 1f && !player.IsGhost && player.SpecialShaderFlag == 1f,
                "native flag-before-IsGhost endpoint order leaves the real ghost prefix value behind");
            if (phaseTwo)
            {
                StartLiveWorld();
                AdvanceWorld();
            }
            BeginGunSoulWorldRecovery();
            Check(ReferenceEquals(gunSoulRecoveryRevival, attempt) && player.SpecialShaderFlag == 1f
                && !player.IsGhost && player.LandingCalls == (phaseTwo ? 1 : 0),
                "Begin retains the live revival and its residual shader flag");
            GunSoulRecovery saved = Snapshot();
            int flagWrites = player.ShaderFlagWrites;
            uint applied;
            bool ready = Prepare(saved, 5, out applied);
            Check(!player.IsGhost && player.SpecialShaderFlag == 0f && player.ShaderFlagWrites == flagWrites + 1,
                "live reuse must clear the residual ghost shader flag after resurrection");
            Check(!ready && applied == 0 && sequenceWrites == 0 && player.ContinueCalls == 1
                && player.healthHaver.FullHealCalls == 1 && player.LandingCalls == 1
                && ReferenceEquals(gunSoulRecoveryRevival, attempt),
                "shader cleanup neither restarts native work nor commits pending landing");
            ready = Prepare(saved, 5, out applied);
            Check(!ready && player.SpecialShaderFlag == 0f && player.ShaderFlagWrites == flagWrites + 1
                && player.Reinitializations == 1 && sequenceWrites == 0,
                "pending helper does not repeat shader cleanup or result preparation");
            player.Advance();
            ready = Prepare(saved, 5, out applied);
            Check(ready && applied == 5 && sequenceWrites == 1 && player.SpecialShaderFlag == 0f
                && player.ShaderFlagWrites == flagWrites + 1 && player.ContinueCalls == 1 && player.LandingCalls == 1,
                "live recovery commits with the ghost shader flag cleared and native actions performed once");
            CheckScopes(player);
        }

        private void DisconnectHello(bool dropConnection, bool phaseTwo)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulResetPlan plan = StartLive(true);
            GunSoulRecoveryRevival attempt = gunSoulRecoveryRevival;
            if (phaseTwo)
            {
                StartLiveWorld();
                AdvanceWorld();
            }
            NativeYieldEndpoint landing = player.LandingEndpoint;
            Peer host = new Peer { assignedSlot = 0,
                participantId = new Guid("40000000-0000-0000-0000-000000000004") };
            peers.Add(manualPeer, host);
            remotePlayers.Add(2, new Peer { assignedSlot = 2, participantId = host.participantId });
            pendingDrillRoomEvents.Add(new object());
            clientRecoveryHandshake = new object();
            sinceLastRx = PeerTimeout;
            Guid previousAdmission = admissionAttemptId;
            Check(plan.frame.phase == (phaseTwo ? 2 : 1) && mySlot == 1 && !clientRecoveryRequired
                && attempt.resurrection.completed && player.ContinueCalls == 1
                && player.LandingCalls == (phaseTwo ? 1 : 0),
                "disconnect starts from the real live phase without client recovery being required");
            Check(GunSoulMainTickBlocksHello(), "the extracted main Tick condition blocks Hello during the live phase");
            TickHelloThroughGunSoulGate(0.1f);
            Check(helloPackets.Count == 0, "live phase early return prevents the real Hello tick from sending");
            if (dropConnection) DropConnection(manualPeer, host, "expired");
            else ResetCurrentClientForReconnect();
            TickHelloThroughGunSoulGate(0.1f);
            Check(helloPackets.Count == 1, "disconnect must release the Gun Soul gate and send a slot-zero Hello");
            Check(gunSoulReset == null && !GunSoulMainTickBlocksHello() && mySlot == 0
                && !clientRecoveryRequired && link == LinkState.Connecting && gunSoulWorldRecovering,
                "disconnect clears the live plan and leaves unassigned client Hello scheduling available");
            Check(ReferenceEquals(gunSoulRecoveryRevival, attempt) && !attempt.failed && attempt.saved == null
                && player.ContinueCalls == 1 && player.healthHaver.FullHealCalls == 1
                && player.LandingCalls == (phaseTwo ? 1 : 0) && sequenceWrites == 0
                && (!phaseTwo || (ReferenceEquals(player.LandingEndpoint, landing)
                    && !attempt.landing.completed && landing.Disposals == 0)),
                "disconnect preserves the revival and any pending landing without replay or commit");
            Check(protectedSlots.Count > 0 && protectedSlots[0] == 1,
                "disconnect begins world recovery before clearing the client slot");
            byte[] hello = helloPackets[0];
            Check(helloTargets[0].Equals(manualPeer) && hello.Length == ContentManifest.HelloSize + CompatCatalogHello.TrailerBytes
                && BitConverter.ToUInt64(hello, ContentManifest.HelloSize) == pickupWireMap.CatalogStamp
                && BitConverter.ToUInt64(hello, ContentManifest.HelloSize + 8) == pickupWireMap.LayoutStamp
                && BitConverter.ToUInt32(hello, 0) == Magic && hello[4] == MsgHello && hello[5] == 0
                && hello[6] == ProtocolRevision, "real Hello serializes the unassigned slot for the same host");
            Check(PacketGuid(hello, 8) == participantId && PacketGuid(hello, 24) == connectionProcessId
                && PacketGuid(hello, ContentManifest.HelloAttemptOffset) == admissionAttemptId
                && BitConverter.ToUInt32(hello, ContentManifest.HelloFingerprintOffset) == FixtureContent
                && BitConverter.ToInt32(hello, ContentManifest.HelloCompatibilityOffset) == WireProtocol.CompatibilityRevision,
                "real Hello carries preserved identity current admission and fixed endpoint content");
            Check(dropConnection ? admissionAttemptId == previousAdmission : admissionAttemptId != previousAdmission,
                "Hello uses the admission identity assigned by its actual disconnect entry");
            TickHelloThroughGunSoulGate(0.1f);
            Check(helloPackets.Count == 1, "real Hello timer throttles consecutive reconnect ticks");
            TickHelloThroughGunSoulGate(1f);
            Check(helloPackets.Count == 2 && helloPackets[1][5] == 0 && sequenceWrites == 0,
                "slot-zero Hello remains schedulable while native recovery is pending");
            mySlot = 1;
            GunSoulRecovery saved = Snapshot();
            uint applied;
            bool ready = Prepare(saved, 5, out applied);
            Check(!ready && applied == 0 && sequenceWrites == 0 && ReferenceEquals(gunSoulRecoveryRevival, attempt)
                && player.ContinueCalls == 1 && player.healthHaver.FullHealCalls == 1 && player.LandingCalls == 1,
                "after reassignment the helper reuses the disconnected live attempt and waits for landing");
            player.Advance();
            ready = Prepare(saved, 5, out applied);
            Check(ready && applied == 5 && sequenceWrites == 1 && player.ContinueCalls == 1 && player.LandingCalls == 1,
                "reconnected attempt commits once after its retained or missing landing finishes");
            CheckScopes(player);
        }

        public static int Main()
        {
            Run("staged-completion", plugin => plugin.StagedCompletion());
            Run("resurrection-exception", plugin => plugin.NativeFailure("resurrection"));
            Run("landing-exception", plugin => plugin.NativeFailure("landing"));
            Run("player-retired-resurrection", plugin => plugin.Retire("player", false));
            Run("player-retired-landing", plugin => plugin.Retire("player", true));
            Run("epoch-retired-resurrection", plugin => plugin.Retire("epoch", false));
            Run("epoch-retired-landing", plugin => plugin.Retire("epoch", true));
            Run("clear-resurrection", plugin => plugin.ClearPending(false));
            Run("clear-landing", plugin => plugin.ClearPending(true));
            Run("saved-sequence-equal", plugin => plugin.SavedSequence(5));
            Run("saved-sequence-newer", plugin => plugin.SavedSequence(4));
            Console.WriteLine("GUNSOUL-REVIVAL-LEGACY cases=" + cases + " checks=" + checks
                + " failures=" + failures + " errors=" + infrastructure);
            Run("live-phase1-yield-handoff", plugin => plugin.LiveResurrectionHandoff(false));
            Run("live-phase1-sync-handoff", plugin => plugin.LiveResurrectionHandoff(true));
            Run("live-landing-handoff", plugin => plugin.LiveLandingHandoff(false, false));
            Run("live-landing-complete-handoff", plugin => plugin.LiveLandingHandoff(true, false));
            Run("live-landing-failure-handoff", plugin => plugin.LiveLandingHandoff(false, true));
            Run("live-world-interrupted", plugin => plugin.LiveWorldInterrupted());
            Console.WriteLine("GUNSOUL-REVIVAL-HANDOFF cases=" + cases + " checks=" + checks
                + " failures=" + failures + " errors=" + infrastructure);
            Run("reset-phase1-hello", plugin => plugin.DisconnectHello(false, false));
            Run("reset-phase2-hello", plugin => plugin.DisconnectHello(false, true));
            Run("drop-phase1-hello", plugin => plugin.DisconnectHello(true, false));
            Run("drop-phase2-hello", plugin => plugin.DisconnectHello(true, true));
            Run("live-ghost-phase1", plugin => plugin.LiveGhostFlagHandoff(false));
            Run("live-ghost-phase2", plugin => plugin.LiveGhostFlagHandoff(true));
            Console.WriteLine("GUNSOUL-REVIVAL cases=" + cases + " checks=" + checks
                + " failures=" + failures + " errors=" + infrastructure);
            return infrastructure != 0 || checks == 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
