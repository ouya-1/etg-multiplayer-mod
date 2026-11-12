using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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
}
public static class TextBoxManager
{
    public static void ShowInfoBox(Vector3 position, UnityEngine.Transform anchor, float duration, string text,
        bool instant = true, bool showContinueText = false) { }
}
namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix) { } }
    public class HarmonyMethod { public HarmonyMethod(MethodInfo m) { } }
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string n) { return t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type t, string n) { return t.GetMethod(n, BindingFlags.Instance | BindingFlags.NonPublic); }
    }
}
public enum GungeonFlags { NONE }
public class LongEnumAttribute : Attribute { }
public class Transform { public Vector2 position; }
public class Health { public bool IsDead; }
public class PlayerController
{
    public bool IsGhost;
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
    public static GameManager Instance;
    public bool IsFoyer = true, IsLoadingLevel, IsPaused;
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
    private List<ShortcutDefinition> availableShortcuts = new List<ShortcutDefinition>();
    private int m_selectedShortcutIndex;
    private bool m_bossRushValid, m_isRotating, m_isDeparting;
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public int nativeDepartures;
    public ShortcutElevatorController()
    {
        availableShortcuts.Add(new ShortcutDefinition { IsBossRush = true });
        availableShortcuts.Add(new ShortcutDefinition { IsSuperBossRush = true });
        availableShortcuts.Add(new ShortcutDefinition { targetLevelName = "tt5" });
    }
    public void Configure(int selection, bool paid, bool rotating, bool departing)
    { m_selectedShortcutIndex = selection; m_bossRushValid = paid; m_isRotating = rotating; m_isDeparting = departing; }
    private IEnumerator TriggerShortcut() { yield break; }
    private void StartCoroutine(IEnumerator routine) { nativeDepartures++; }
    public void Collide(SpeculativeRigidbody player, SpeculativeRigidbody floor, bool gated)
    {
        if (!gated || EtgMultiplayer.EtgMultiplayerPlugin.FoyerBossRushPrefix(this, player, floor))
            OnElevatorTriggerEnter(player, floor, new CollisionData());
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient, sessionStarted;
        private byte mySlot, lobbyMembers, lobbyFoyerMask, lobbyHoldMask, lobbyStage, lobbyLoadMembers;
        private byte lobbyReady, lobbyAcks;
        private uint lobbyRevision, lobbyStartId;
        private float lobbyPrepareAt;
        private bool SteamHasLobby;
        private float startLoadTimer;
        private FoyerGungeonDoor foyerPartyDoor;
        private const int MaxPeers = 3;
        private const float ExitGateRadius = 3;
        private sealed class Peer
        {
            public bool hasPos = true, hasIdentity = true;
            public int floor;
            public float lastPacketTime;
            public Vector2 netPos;
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private bool LocalFoyerReady() { return true; }
        private bool LobbyAdmissionsClear() { return true; }
        private bool LobbyCharactersKnown() { return true; }
        private bool LobbyExclusiveWorkClear() { return true; }
        private byte ConnectedLobbyMembers() { return lobbyMembers; }
        private bool SetSteamRoomJoinable(bool value, string reason) { return true; }
        private void SendLobbyState() { }
        private void NoteLobbyEvent(string text) { }
        private static void LogBoth(string text) { }
        private static string MenuText(string english, string chinese) { return english; }
        private static int checks;
        private static void Check(bool ok, string name)
        { checks++; if (!ok) throw new Exception("FAIL: " + name); }
        private static EtgMultiplayerPlugin New(int members)
        {
            Instance = new EtgMultiplayerPlugin();
            Time.unscaledTime = 10;
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(30, 30);
            Instance.lobbyMembers = Instance.lobbyFoyerMask = (byte)((1 << members) - 1);
            for (int slot = 1; slot < members; slot++)
                Instance.remotePlayers.Add(slot, new Peer { lastPacketTime = 10, netPos = new Vector2(30, 30) });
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
                    p.lobbyLoadMembers = p.lobbyMembers; p.sessionStarted = true; p.lobbyStage = 2;
                    p.SetStartTimer();
                    Check(p.startLoadTimer == -1, "native entry suppresses ordinary timer");
                    p.remotePlayers[1].netPos = new Vector2(10, 10);
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 0, "missing member cannot depart after commit");
                    p.remotePlayers[1].netPos = new Vector2(30, 30);
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 1, "shared commit permits original native collision");
                    elevator.Collide(body, new SpeculativeRigidbody(), true);
                    Check(elevator.nativeDepartures == 1, "wrong native floor refused");
                    elevator.Collide(new SpeculativeRigidbody { player = new PlayerController() }, floor, true);
                    Check(elevator.nativeDepartures == 1, "nonlocal collision refused");
                    GameManager.Instance.IsPaused = true;
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 1, "pause refuses departure");
                    GameManager.Instance.IsPaused = false;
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
            elevator.Collide(PlayerBody(), floor, true);
            Check(elevator.nativeDepartures == 2, "offline collision untouched");
            p.IsClient = true;
            for (int selection = 0; selection < 3; selection++)
            {
                elevator.Configure(selection, true, false, false);
                elevator.Collide(PlayerBody(), floor, true);
            }
            Check(elevator.nativeDepartures == 2, "client cannot independently depart even with another selection");
            p = New(2);
            elevator.Configure(2, true, false, false);
            elevator.Collide(PlayerBody(), floor, true);
            Check(elevator.nativeDepartures == 3, "ordinary host shortcut unchanged");
            elevator.Configure(0, true, false, false);
            elevator.Collide(PlayerBody(), floor, true);
            p.lobbyStage = 1;
            Check(!p.UseFoyerRushAssembly(), "front prepare cannot redirect to elevator");
            p.lobbyStage = 0;
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(10, 10);
            p.remotePlayers[1].netPos = new Vector2(10, 10);
            Check(p.FoyerAssemblyMask() == 3, "leaving elevator restores front door assembly");
            p.FreezeFoyerRushEntry(); p.SetStartTimer();
            Check(!p.foyerRushFrozen && p.startLoadTimer == 2, "front door retains ordinary timer");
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
                GateMatrix(); ScopeAndCounterexample();
                Console.WriteLine("FOYER_BOSSRUSH PASS checks=" + checks + " nativeUnityExecution=false");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.Message); return 1; }
        }
    }
}
