using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public Vector2 XY() { return this; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
    }
    public class Transform { public Vector3 position; }
    public static class Time { public static float unscaledTime; }
    public static class Object { public static T[] FindObjectsOfType<T>() { return new T[0]; } }
}
public static class TextBoxManager
{
    public static int notices;
    public static void ShowInfoBox(Vector3 position, UnityEngine.Transform anchor, float duration, string text,
        bool instant = true, bool showContinueText = false) { notices++; }
}
public enum GungeonFlags { NONE, SHERPA_UNLOCK1_COMPLETE, SHERPA_UNLOCK2_COMPLETE, SHERPA_UNLOCK3_COMPLETE, SHERPA_UNLOCK4_COMPLETE }
public class LongEnumAttribute : Attribute { }
public class Transform { public Vector2 position; }
public class Health { public bool IsDead; }
public class PlayerController
{
    public bool IsGhost;
    public byte characterIdentity;
    public object gameObject = new object(), CurrentRoom = new object();
    public PlayerInputState CurrentInputState;
    public int scenePreparations;
    public void PrepareForSceneTransition() { scenePreparations++; }
    public Transform transform = new Transform();
    public Health healthHaver = new Health();
    public Vector2 SpriteBottomCenter { get { return transform.position + new Vector2(0, 0.25f); } }
}
public class Renderer { public bool enabled = true; }
public class SpeculativeRigidbody
{
    public PlayerController player;
    public Renderer renderer = new Renderer();
    public Vector2 UnitCenter = new Vector2(30, 30);
    public T GetComponent<T>() where T : class { return player as T; }
    public bool ContainsPoint(Vector2 p, int mask, bool collideWithTriggers)
    { return Math.Abs(p.x - UnitCenter.x) <= 1 && Math.Abs(p.y - UnitCenter.y) <= 1; }
}
public class CollisionData { }
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public static GameManager Instance;
    public bool IsFoyer = true, IsLoadingLevel, IsPaused, IsSelectingCharacter, IsLoadingFirstShortcutFloor;
    public GameMode CurrentGameMode;
    public int CurrentRunSeed = 2345, LastShortcutFloorLoaded, nextLevelIndex, seedInitializations, delayedLoads;
    public int rushTargetIndex;
    public string loadedScene;
    public float loadDelay;
    public void SetNextLevelIndex(int value) { nextLevelIndex = value; }
    public void InitializeForRunWithSeed(int seed) { seedInitializations++; }
    public void DelayedLoadCustomLevel(float delay, string scene) { delayedLoads++; loadDelay = delay; loadedScene = scene; }
    public void DelayedLoadBossrushFloor(float delay)
    { rushTargetIndex = nextLevelIndex++; delayedLoads++; loadDelay = delay; loadedScene = "bossrush"; }
    public PlayerController PrimaryPlayer = new PlayerController();
    public GameType CurrentGameType;
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
}
public class FoyerGungeonDoor
{
    public bool LoadsCustomLevel, LoadsCharacterSelect, ReturnToFoyerFromTutorial, southernDoor;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Transform transform = new Transform();
}
public partial class ShortcutElevatorController
{
    public ShortcutDefinition[] definedShortcuts;
    private List<ShortcutDefinition> availableShortcuts = new List<ShortcutDefinition>();
    private int m_selectedShortcutIndex;
    private bool m_bossRushValid, m_isRotating, m_isDeparting;
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public int nativeDepartures;
    public NativeAnimator RotatorShells = new NativeAnimator(), Elevator = new NativeAnimator();
    public Renderer ElevatorFloor = new Renderer();
    private readonly Queue<IEnumerator> routines = new Queue<IEnumerator>();
    public ShortcutElevatorController()
    {
        availableShortcuts.Add(new ShortcutDefinition { IsBossRush = true });
        availableShortcuts.Add(new ShortcutDefinition { IsSuperBossRush = true });
        availableShortcuts.Add(new ShortcutDefinition { targetLevelName = "tt5" });
        availableShortcuts.Add(new ShortcutDefinition { targetLevelName = "tt_mines" });
        availableShortcuts.Add(new ShortcutDefinition { targetLevelName = "tt_catacombs" });
        availableShortcuts.Add(new ShortcutDefinition { targetLevelName = "tt_forge" });
        for (int index = 2; index < availableShortcuts.Count; index++)
        {
            ShortcutDefinition choice = availableShortcuts[index];
            choice.requiredFlag = (GungeonFlags)(index - 1);
            availableShortcuts[index] = choice;
        }
        definedShortcuts = availableShortcuts.ToArray();
    }
    public void Configure(int selection, bool paid, bool rotating, bool departing)
    { m_selectedShortcutIndex = selection; m_bossRushValid = paid; m_isRotating = rotating; m_isDeparting = departing; }
    public void RefreshUnlocked() { DetermineAvailableShortcuts(); }
    public void StartCoroutine(IEnumerator routine)
    { nativeDepartures++; if (routine.MoveNext()) routines.Enqueue(routine); }
    public void DrainDeparture()
    {
        while (routines.Count > 0)
        {
            IEnumerator routine = routines.Dequeue();
            int steps = 0;
            while (routine.MoveNext()) if (++steps > 10) throw new Exception("fixture coroutine did not finish");
        }
    }
    public void EnterPaymentZone(SpeculativeRigidbody player, SpeculativeRigidbody floor)
    { HandleRushTriggerEntered(player, floor, new CollisionData()); }
    public void Collide(SpeculativeRigidbody player, SpeculativeRigidbody floor, bool gated)
    {
        if (gated) OnElevatorTriggerEnter(player, floor, new CollisionData());
        else NativeUngatedCollision(player, floor, new CollisionData());
    }
}
public enum PlayerInputState { AllInput, NoInput }
public enum TrackedStats { NUMBER_ATTEMPTS }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public int attempts, writes;
    public bool GetFlag(GungeonFlags flag) { return flags.Contains(flag); }
    public void SetFlag(GungeonFlags flag, bool value) { writes++; if (value) flags.Add(flag); else flags.Remove(flag); }
    public void RegisterStatChange(TrackedStats stat, float value) { attempts += (int)value; }
}
public sealed class Foyer
{
    public static Foyer Instance = new Foyer();
    public static bool DoMainMenu;
    public int departures;
    public void OnDepartedFoyer() { departures++; GameManager.Instance.IsFoyer = false; }
}
public sealed class NativeSprite { public void SetSprite(string name) { } }
public sealed class NativeAnimator
{
    public NativeSprite sprite = new NativeSprite();
    public string CurrentClip;
    private int frames;
    public void Play(string clip) { CurrentClip = clip; frames = 2; }
    public bool IsPlaying(string clip) { return frames-- > 0; }
}
public static class BraveTime { public static float DeltaTime = 0.3f; }
public sealed class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public float fadeDuration;
    public void FadeToBlack(float duration) { fadeDuration = duration; }
}
public sealed class TalkDoerLite
{
    public object ParentRoom;
    public int announcements;
    public void SendPlaymakerEvent(string name) { if (name == "announceBossRush") announcements++; }
    public static implicit operator bool(TalkDoerLite speaker) { return speaker != null; }
}
public static class StaticReferenceManager { public static List<TalkDoerLite> AllNpcs = new List<TalkDoerLite>(); }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient, sessionStarted, personalPauseActive;
        private byte mySlot, lobbyMembers, lobbyFoyerMask, lobbyHoldMask, lobbyStage, lobbyLoadMembers;
        private byte lobbyReady, lobbyAcks;
        private uint lobbyRevision, lobbyStartId, lobbyEpoch = 1, lobbyRetiredEpoch;
        private float lobbyPrepareAt;
        private bool SteamHasLobby;
        private float startLoadTimer;
        private float foyerGateScanTimer, foyerGateDiagnosticAt, lobbyStartDiagnosticAt;
        private float lobbyCountdownAt, lobbyBroadcastAt, lobbyRequestAt, lobbyNameAt, lobbyFoyerAt, lobbyHostLostAt = -1f;
        private bool lobbyReturning, lobbyReadyPending;
        private byte lobbyLocalCharacter = 255, lobbyRules = FoyerLobbyRules.DefaultRules, lobbyConflictMask;
        private readonly byte[] lobbyCharacterMask = new byte[4];
        private const float LobbyReconnectHoldSeconds = 30f, PeerTimeout = 8f;
        private enum LinkState { Connected, Connecting }
        private LinkState link;
        private string linkError;
        private int hostSeed, hostFloorCounter, myFloor, sessionStarts, broadcasts;
        private uint sessionEpoch;
        private Guid runId, runBranchId;
        private float lobbyLoadDeadline, lobbyLoadStartedAt;
        private FoyerGungeonDoor foyerPartyDoor;
        private const int MaxPeers = 3;
        private const float ExitGateRadius = 3;
        private sealed class Peer
        {
            public bool hasPos = true, hasIdentity = true;
            public int floor;
            public float lastPacketTime;
            public Vector2 netPos;
            public int assignedSlot;
            public float lastRx;
        }
        private struct PeerHandle { public int slot; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private bool LobbyAdmissionsClear() { return true; }
        private bool LobbyExclusiveWorkClear() { return true; }
        private bool SetSteamRoomJoinable(bool value, string reason) { return true; }
        private void SendLobbyState() { }
        private void NoteLobbyEvent(string text) { }
        private void TickTeamRoom() { }
        private void HideFoyerLobby() { }
        private void SetOwnLobbyReady(bool value) { if (!value) lobbyReady &= (byte)~(1 << mySlot); }
        private void UpdateLobbyHolds() { }
        private void NoteMemberMaskChange(byte before, byte after) { }
        private void CollectLobbyCharacterMask() { }
        private int FirstConflictSlot(byte conflicts) { return 0; }
        private bool LobbyBindingsValid() { return true; }
        private void BroadcastSessionState() { broadcasts++; }
        private void SendLobbyReadyRequest() { }
        private void LeaveMultiplayerToMainMenu() { }
        private void SendOwnLobbyName() { }
        private void SendOwnFoyerReady() { }
        private void EndHostCheckpoint() { }
        private void EnsureHostDeathHooks() { }
        private void ClearHostChestCarries() { }
        private void EnsureWireSession() { }
        private void BeginRecoveryBarrier(string reason, int floor) { }
        private void TickRecoveryBarrier() { }
        private void ResetParticipantRun() { sessionStarts++; }
        private byte LobbySeatReservationMask() { return lobbyMembers; }
        private void ResetCombatSession() { }
        private void RetireFoyerRecovery() { }
        private void ResetFloorDescriptors() { lobbyLoadMembers = 0; }
        private void ResetIncomeState() { }
        private void InstallLocalIncomeBaseline(ulong commit, long cumulative) { }
        private static int DerivedSeed(int seed, int floor) { return seed + floor; }
        private static void LogBoth(string text) { }
        private static string MenuText(string english, string chinese) { return english; }
        private static int checks;
        private static void Check(bool ok, string name)
        { checks++; if (!ok) throw new Exception("FAIL: " + name); Console.WriteLine("PASS " + name); }
        private static EtgMultiplayerPlugin New(int members)
        {
            Instance = new EtgMultiplayerPlugin();
            Time.unscaledTime = 10;
            GameManager.Instance = new GameManager();
            GameStatsManager.Instance = new GameStatsManager(); Foyer.Instance = new Foyer(); Foyer.DoMainMenu = false;
            Pixelator.Instance = new Pixelator();
            StaticReferenceManager.AllNpcs.Clear(); TextBoxManager.notices = 0;
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(30, 30);
            Instance.lobbyMembers = Instance.lobbyFoyerMask = (byte)((1 << members) - 1);
            for (int slot = 1; slot < members; slot++)
            {
                Peer peer = new Peer { assignedSlot = slot, lastPacketTime = 10, netPos = new Vector2(30, 30) };
                Instance.remotePlayers.Add(slot, peer);
                Instance.peers.Add(new PeerHandle { slot = slot }, peer);
            }
            Instance.foyerPartyDoor = new FoyerGungeonDoor();
            Instance.foyerPartyDoor.specRigidbody.UnitCenter = new Vector2(10, 11.5f);
            return Instance;
        }
        private static SpeculativeRigidbody PlayerBody()
        { return new SpeculativeRigidbody { player = GameManager.Instance.PrimaryPlayer }; }
        private static void GateMatrix()
        {
            for (int members = 2; members <= 4; members++)
            {
                foreach (int selection in new[] { 0, 1 })
                {
                    EtgMultiplayerPlugin p = New(members);
                    var elevator = new ShortcutElevatorController();
                    var floor = new SpeculativeRigidbody();
                    var body = PlayerBody();
                    elevator.Configure(selection, false, false, false);
                    elevator.Collide(body, floor, true);
                    Check(!p.UseFoyerRushAssembly(), "unpaid cannot assemble");
                    elevator.Configure(selection, true, true, false);
                    Check(!p.UseFoyerRushAssembly(), "rotation cannot assemble");
                    elevator.Configure(selection, true, false, true);
                    Check(!p.UseFoyerRushAssembly(), "departing cannot assemble");
                    elevator.Configure(selection, true, false, false);
                    floor.renderer.enabled = false;
                    Check(!p.UseFoyerRushAssembly(), "hidden native floor cannot assemble");
                    floor.renderer.enabled = true;
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 0, "no native departure before shared commit");
                    Check(p.UseFoyerRushAssembly() && p.FoyerAssemblyMask() == p.lobbyMembers, "full party at native floor");
                    p.lobbyReady = p.FoyerAssemblyMask();
                    p.RequestLobbyStart();
                    Check(p.lobbyStage == 1 && p.lobbyAcks == 1, "actual prepare waits for remote acknowledgements");
                    Check(p.foyerRushFrozen && p.FoyerAssemblyMask() == p.lobbyMembers, "frozen selection survives value copy");
                    p.lobbyLoadMembers = p.lobbyMembers;
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 0, "no native departure before shared commit");
                    elevator.Configure(1 - selection, true, false, false);
                    Check(p.FoyerAssemblyMask() == 0, "selection change cancels assembly");
                    elevator.Configure(selection, true, false, false);
                    p.remotePlayers[1].netPos = new Vector2(10, 10);
                    Check(p.FoyerAssemblyMask() != p.lobbyMembers, "missing member cannot commit");
                    p.remotePlayers[1].netPos = new Vector2(30, 30);
                    p.remotePlayers[1].floor = 1;
                    Check(p.FoyerAssemblyMask() != p.lobbyMembers, "other floor cannot commit");
                    p.remotePlayers[1].floor = 0;
                    Time.unscaledTime = 11.51f;
                    Check(p.FoyerAssemblyMask() == 1, "expired pose cannot commit");
                    Time.unscaledTime = 10;
                    p.lobbyHoldMask = 2;
                    Check(p.FoyerAssemblyMask() != p.lobbyMembers, "held seat cannot commit");
                    p.lobbyHoldMask = 0;
                    foreach (PeerHandle handle in p.peers.Keys)
                    {
                        byte[] ack = new byte[24];
                        Array.Copy(BitConverter.GetBytes(p.lobbyEpoch), 0, ack, 8, 4);
                        Array.Copy(BitConverter.GetBytes(p.lobbyStartId), 0, ack, 12, 4);
                        p.AcceptLobbyAck(ack, handle);
                    }
                    p.TickFoyerLobby(0.1f);
                    Time.unscaledTime = p.lobbyCountdownAt;
                    foreach (Peer peer in p.remotePlayers.Values) peer.lastPacketTime = Time.unscaledTime;
                    p.TickFoyerLobby(0.1f);
                    Check(p.sessionStarted && p.startLoadTimer == -1, "native entry suppresses ordinary timer");
                    Check(p.foyerRushFrozen && elevator.nativeDepartures == 1 && GameManager.Instance.delayedLoads == 0,
                        "shared commit starts one native elevator coroutine before load");
                    p.remotePlayers[1].netPos = new Vector2(10, 10);
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 1, "missing member cannot start another departure");
                    p.remotePlayers[1].netPos = new Vector2(30, 30);
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 1, "repeat collision cannot start a second departure");
                    elevator.Collide(body, new SpeculativeRigidbody(), true);
                    Check(elevator.nativeDepartures == 1, "wrong native floor refused");
                    elevator.Collide(new SpeculativeRigidbody { player = new PlayerController() }, floor, true);
                    Check(elevator.nativeDepartures == 1, "nonlocal collision refused");
                    GameManager.Instance.IsPaused = true;
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 1, "pause refuses departure");
                    GameManager.Instance.IsPaused = false;
                    elevator.DrainDeparture();
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 1 && GameManager.Instance.delayedLoads == 1
                        && GameManager.Instance.rushTargetIndex == 1 && GameManager.Instance.nextLevelIndex == 2,
                        "native departure schedules only Rush floor one and preserves advanced cursor");
                    p.ResetFoyerRushEntry();
                    Check(!p.foyerRushFrozen && p.foyerRushElevator == null && p.foyerRushFloor == null
                        && !p.foyerRushSelection.HasValue, "reset clears native references and snapshot");
                }
            }
        }
        private static void ScopeAndCounterexample()
        {
            var p = New(2);
            var elevator = new ShortcutElevatorController();
            var floor = new SpeculativeRigidbody();
            elevator.Configure(0, true, false, false);
            elevator.Collide(PlayerBody(), floor, false);
            Check(elevator.nativeDepartures == 1, "original native collision leaves without remote party prepare");
            p.hosting = false;
            elevator.Configure(0, true, false, false);
            elevator.Collide(PlayerBody(), floor, true);
            Check(elevator.nativeDepartures == 2, "offline collision untouched");
            p.IsClient = true;
            for (int selection = 0; selection < 3; selection++)
            {
                elevator.Configure(selection, true, false, false);
                elevator.Collide(PlayerBody(), floor, true);
            }
            Check(elevator.nativeDepartures == 2, "client cannot independently depart even with another selection");
            {
                p = New(1);
                var singleElevator = new ShortcutElevatorController();
                var singleFloor = new SpeculativeRigidbody();
                singleElevator.Configure(0, true, false, false);
                singleElevator.Collide(PlayerBody(), singleFloor, true);
                p.TickFoyerLobby(0.1f); p.TickFoyerGate(0.1f);
                Check(!p.sessionStarted && singleElevator.nativeDepartures == 0 && GameManager.Instance.delayedLoads == 0,
                    "single hosted seat cannot commit a shared Rush departure");
            }
            p = New(2);
            elevator.Configure(2, true, false, false);
            elevator.Collide(PlayerBody(), floor, true);
            Check(elevator.nativeDepartures == 2 && !p.sessionStarted, "ordinary host shortcut waits for shared commit");
            elevator.Configure(0, true, false, false);
            elevator.Collide(PlayerBody(), floor, true);
            p.lobbyStage = 1;
            Check(!p.UseFoyerRushAssembly(), "front prepare cannot redirect to elevator");
            p.lobbyStage = 0;
            p.foyerRushElevator = null;
            p.foyerRushFloor = null;
            p.foyerRushSelection = null;
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(10, 10);
            p.remotePlayers[1].netPos = new Vector2(10, 10);
            Check(p.FoyerAssemblyMask() == 3, "leaving elevator restores front door assembly");
            p.FreezeFoyerRushEntry(); p.StartSession();
            Check(!p.foyerRushFrozen && p.startLoadTimer == 2 && GameManager.Instance.delayedLoads == 0,
                "front door retains ordinary timer without Rush load");
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(30, 31);
            Check(!p.UseFoyerRushAssembly(), "local native foot position used");
            p = New(2);
            elevator.Collide(PlayerBody(), floor, true);
            p.lobbyReady = p.FoyerAssemblyMask();
            p.RequestLobbyStart();
            p.CancelLobbyStart();
            Check(p.lobbyStage == 0 && p.lobbyAcks == 0 && !p.foyerRushFrozen
                && p.foyerRushElevator == null, "actual cancellation clears frozen entrance");
        }
        public static int Main()
        {
            try
            {
                var installer = New(2);
                installer.InstallFoyerBossRushHooks(new Harmony("etgm.1034.foyer-entry"));
                GateMatrix(); ScopeAndCounterexample(); TestShortcutEntries();
                Console.WriteLine("FOYER_BOSSRUSH PASS checks=" + checks + " nativeUnityExecution=false");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.Message); return 1; }
        }
    }
}
