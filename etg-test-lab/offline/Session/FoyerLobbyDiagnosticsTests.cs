using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// Real source: TickFoyerGate, RequestLobbyStart, AcceptLobbyReady, AcceptFoyerReady,
// AcceptLobbyState, ResetFoyerLobby; gate geometry/observation helpers and LobbyRules.
// Stubs: Unity objects/time/scanning; admission, character, exclusive-work and local
// readiness inputs; roster/assembly inputs to RequestLobbyStart; transport, Steam,
// Rush, UI and event side effects. No real connection, reload or game is simulated.
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public class Object
    {
        public static FoyerGungeonDoor[] Doors;
        public static int Scans;
        public static T[] FindObjectsOfType<T>() { Scans++; return (T[])(object)Doors; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0, 0, 0); } }
    }
}
public sealed class Transform { public Vector3 position; }
public sealed class HealthHaver { public bool IsDead; }
public sealed class PlayerController
{
    public bool IsGhost;
    public HealthHaver healthHaver = new HealthHaver();
    public Transform transform = new Transform();
}
public sealed class SpeculativeRigidbody { public Vector2 UnitCenter; }
public sealed class FoyerGungeonDoor
{
    public bool LoadsCustomLevel, LoadsCharacterSelect, ReturnToFoyerFromTutorial, southernDoor;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Transform transform = new Transform();
}
public sealed class GameManager
{
    public static GameManager Instance;
    public bool IsFoyer = true, IsLoadingLevel, IsPaused;
    public PlayerController PrimaryPlayer = new PlayerController();
}
namespace EtgMultiplayer
{
    public struct PeerHandle
    {
        public int Value;
        public PeerHandle(int value) { Value = value; }
    }
    public sealed class Peer
    {
        public int assignedSlot, floor;
        public bool contentVerified = true, hasPos = true, hasIdentity = true;
        public float lastRx, lastPacketTime;
        public Vector2 netPos;
    }
    public static class SteamRoomText { public static string Clean(string value, int limit) { return value; } }
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f;
        private FoyerGungeonDoor foyerPartyDoor;
        private float foyerGateScanTimer;
        private bool hosting = true, IsClient, sessionStarted, personalPauseActive;
        private int mySlot;
        private uint lobbyStartId = 10, lobbySeenRevision = 5, lobbyRequestId = 9, lobbyRetiredEpoch = 66;
        private byte lobbyConflictMask;
        private bool lobbyReturning, lobbyReadyDesired;
        private float lobbyBroadcastAt, lobbyPrepareAt;
#if HISTORIC
        private const byte ProtocolRevision = 1, MsgLobbyAck = 0xA7, ResetRules = 1;
        private uint lobbyEpoch = 77, lobbyRevision = 5;
        private byte lobbyMembers, lobbyReady, lobbyAcks, lobbyStage, lobbySeconds, lobbyFoyerMask, lobbyRules = 1;
        private bool lobbyReadyPending;
        private float lobbyHostLostAt = -1;
        private bool foyerLobbyCollapsed, teamEntryCommitted, clientTeamEntryGranted, teamRoomJoined;
        private float teamLeaveConfirmUntil;
        private int teamOwnSlot, foyerLanIndex;
        private void SetEpoch(uint epoch) { lobbyEpoch = epoch; }
        private void ReserveGate(float now) { foyerGateDiagnosticAt = now + 1; }
        private void CancelLobbyStart() { cancelCalls++; lobbyStage = 0; }
        private void SeedSeats(byte members = 3, byte ready = 3, byte stage = 0, byte foyer = 3)
        {
            lobbyMembers = members; lobbyReady = ready; lobbyStage = stage; lobbyFoyerMask = foyer;
        }
#else
        private const byte ResetRules = 3;
        private static class Foyer { internal static bool DoMainMenu; }
        private void ReturnTeamToLobbyForRuleEdit() { throw new Exception("unexpected rule edit"); }
        private void SendFoyerShortcutStateToPeer(Peer peer) { shortcutTarget = peer; }
        private Peer shortcutTarget;
        private void SetEpoch(uint epoch) { lobbyMembership.AcceptHostEpoch(epoch); }
        private void ReserveGate(float now)
        {
            if (!foyerGateDiagnostics.TryReserveRefusal(now)) throw new Exception("unexpected gate throttle");
        }
        private void CancelLobbyStart() { cancelCalls++; lobbyReadiness.CancelDeparture(); }
        private void SeedSeats(byte members = 3, byte ready = 3, byte stage = 0, byte foyer = 3)
        {
            lobbyMembership.ReconcileMembers(members);
            lobbyReadiness.AcceptHostSnapshot(ready, stage, 0, foyer);
        }
#endif
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly List<string> foyerLobbyEvents = new List<string>();
        private readonly Dictionary<int, float> lobbyHolds = new Dictionary<int, float>();
        private byte lobbyHoldMask;
        private readonly byte[] lobbyHoldSeconds = new byte[4];
        private readonly uint[] lobbyAcknowledgedRequests = new uint[4];
        private readonly float[] lobbyReadyRequestTimes = new float[4];
        private int foyerKickConfirmSlot = -1;
        private Guid foyerKickConfirmIdentity;
        private byte lobbyLocalCharacter = 255;
        private bool foyerLanScanned;
        private readonly List<string> foyerLanAddresses = new List<string>();
        private PeerHandle manualPeer = new PeerHandle(1);

        private bool admissions = true, characters = true, work = true, local = true,
            rush, SteamHasLobby, steamJoinableResult = true;
        private byte observedMembers = 3, assemblyMask = 3, rushMask = 3;
        private int admissionReads, characterReads, workReads, freezeCalls, sendCalls,
            sendTargetCalls, cancelCalls, joinCalls, resetRushCalls, hideCalls;
        private readonly List<string> logs = new List<string>();
        private readonly List<string> events = new List<string>();
        private byte[] sentPacket;
        private bool LobbyAdmissionsClear() { admissionReads++; return admissions; }
        private bool LobbyCharactersKnown() { characterReads++; return characters; }
        private bool LobbyExclusiveWorkClear() { workReads++; return work; }
        private bool LocalFoyerReady() { return local; }
        private byte ConnectedLobbyMembers() { return observedMembers; }
        private byte FoyerAssemblyMask() { return assemblyMask; }
        private bool UseFoyerRushAssembly() { return rush; }
        private byte FoyerRushAssemblyMask() { return rushMask; }
        private void FreezeFoyerRushEntry() { freezeCalls++; }
        private void ResetFoyerRushEntry() { resetRushCalls++; }
        private void HideFoyerLobby() { hideCalls++; }
        private void SendLobbyState() { sendCalls++; }
        private void SendLobbyStateTo(PeerHandle target) { sendTargetCalls++; }
        private bool SetSteamRoomJoinable(bool value, string phase) { joinCalls++; return steamJoinableResult; }
        private void NoteLobbyEvent(string text) { events.Add(text); }
        private void NoteMemberMaskChange(byte previous, byte current) { events.Add("members"); }
        private string MenuText(string english, string chinese) { return english; }
        private byte[] BuildPacket(byte type, byte slot, Vector3 position)
        {
            byte[] packet = new byte[24]; packet[4] = type; packet[5] = slot; return packet;
        }
        private void SendTo(byte[] packet, PeerHandle target) { sentPacket = packet; sendTargetCalls++; }
        private void LogBoth(string value) { logs.Add(value); }

        private static int checks, failures;
        private static void Check(string name, bool value)
        {
            checks++; if (!value) failures++;
            Console.WriteLine("CHECK|" + name + "|" + (value ? "PASS" : "FAIL"));
        }
        private static EtgMultiplayerPlugin NewHost(float time)
        {
            Time.unscaledTime = time;
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
#if !HISTORIC
            p.lobbyMembership.BeginHostEpoch(77, 66);
            for (int revision = 1; revision < 5; revision++) p.lobbyMembership.AdvanceRevision();
#endif
            p.SeedSeats();
            p.foyerPartyDoor = new FoyerGungeonDoor();
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(0, -1.5f, 0);
            Peer peer = new Peer { assignedSlot = 1, lastPacketTime = time, netPos = new Vector2(0, -1.5f) };
            p.peers.Add(new PeerHandle(1), peer); p.remotePlayers.Add(1, peer);
            UnityEngine.Object.Doors = new FoyerGungeonDoor[] { p.foyerPartyDoor };
            UnityEngine.Object.Scans = 0;
            return p;
        }
        private string State()
        {
            return lobbyEpoch + ":" + lobbyRevision + ":" + lobbyStartId + ":" + lobbySeenRevision + ":"
                + lobbyMembers + ":" + lobbyReady + ":" + lobbyAcks + ":" + lobbyStage + ":"
                + lobbySeconds + ":" + lobbyFoyerMask + ":" + lobbyRules + ":" + lobbyHoldMask + ":"
                + lobbyReadyPending + ":" + lobbyPrepareAt + ":" + lobbyBroadcastAt + ":"
                + string.Join(",", lobbyAcknowledgedRequests) + ":" + string.Join(",", lobbyReadyRequestTimes)
                + ":" + string.Join(",", lobbyHoldSeconds) + ":" + lobbyNames.Count + ":"
                + freezeCalls + ":" + sendCalls + ":" + sendTargetCalls + ":" + cancelCalls + ":"
                + joinCalls + ":" + events.Count;
        }
        private static byte[] Packet(uint epoch, uint request)
        {
            byte[] packet = new byte[24];
            Array.Copy(BitConverter.GetBytes(epoch), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(request), 0, packet, 12, 4);
            packet[6] = 1; return packet;
        }
        private static void Reject(EtgMultiplayerPlugin p, int entry)
        {
            if (entry == 0) p.TickFoyerGate(0);
            else if (entry == 1 || entry == 2) p.RequestLobbyStart();
            else if (entry == 3) p.AcceptLobbyReady(Packet(76, 1), new PeerHandle(1));
            else if (entry == 4) p.AcceptFoyerReady(Packet(76, 1), new PeerHandle(1));
            else p.AcceptLobbyState(Snapshot(76, 1));
        }
        private static void SetRejection(EtgMultiplayerPlugin p, int entry)
        {
            if (entry == 0) p.remotePlayers[1].netPos = new Vector2(10, 10);
            if (entry == 1) p.admissions = false;
            if (entry == 2) p.observedMembers = 7;
            if (entry == 5) { p.IsClient = true; p.mySlot = 1; }
        }
        private static void Diagnostics()
        {
            string[] names = { "gate", "start.can", "start.members", "epoch.ready", "epoch.foyer", "epoch.state" };
            string[] details = {
                "Foyer gate refused: present=1 required=2 admissions=True chars=True foyer=3 members=3 epoch=77 stage=0 ready=3 work=True",
                "Lobby depart refused: host=True session=False local=True admissions=False chars=True foyer=3 members=3 epoch=77 stage=0 ready=3 work=True",
                "Lobby depart members changed: observed=7 current=3 epoch=77 stage=0 ready=3",
                "Lobby epoch refused: source=AcceptLobbyReady received=76 current=77",
                "Lobby epoch refused: source=AcceptFoyerReady received=76 current=77",
                "Lobby epoch refused: source=AcceptLobbyState received=76 current=77 retired=66"
            };
            float[] times = { 0, .2f, .99f, 1f };
            string[] suffixes = { "t0", "t02", "t099", "t1" };
            for (int entry = 0; entry < names.Length; entry++)
            {
                EtgMultiplayerPlugin p = NewHost(0); SetRejection(p, entry); string before = p.State();
                for (int i = 0; i < times.Length; i++)
                {
                    Time.unscaledTime = times[i]; Reject(p, entry);
                    Check("log." + names[entry] + "." + suffixes[i], p.logs.Count == (i == 3 ? 2 : 1));
                    Check("state." + names[entry] + "." + suffixes[i], p.State() == before);
                    if (entry == 0) Check("log.gate." + suffixes[i] + ".reads", p.admissionReads == (i == 3 ? 2 : 1)
                        && p.characterReads == (i == 3 ? 2 : 1) && p.workReads == (i == 3 ? 2 : 1));
                }
                Check("log." + names[entry] + ".detail", p.logs.Count > 0 && p.logs[0] == details[entry]);
            }
            EtgMultiplayerPlugin shared = NewHost(0); shared.admissions = false; shared.RequestLobbyStart();
            shared.admissions = true; shared.observedMembers = 7; Time.unscaledTime = .2f; shared.RequestLobbyStart();
            Check("log.start.shared.t02", shared.logs.Count == 1);
            Time.unscaledTime = 1; shared.RequestLobbyStart();
            Check("log.start.shared.t1", shared.logs.Count == 2 && shared.logs[1] == details[2]);
            EtgMultiplayerPlugin independent = NewHost(0); string independentBefore = independent.State();
            independent.AcceptLobbyReady(Packet(76, 1), new PeerHandle(1));
            Check("log.epoch.independent.ready", independent.logs.Count == 1);
            independent.AcceptFoyerReady(Packet(76, 1), new PeerHandle(1));
            Check("log.epoch.independent.foyer", independent.logs.Count == 2);
            independent.IsClient = true; independent.mySlot = 1;
            independent.AcceptLobbyState(Snapshot(76, 1));
            Check("log.epoch.independent.state", independent.logs.Count == 3);
            Check("epoch.independent.state", independent.State() == independentBefore);
        }
        private static void GateCriteria()
        {
            string[] names = { "position", "required", "admissions", "characters", "foyer", "work" };
            int[] expectedAdmissions = { 0, 0, 1, 1, 1, 1 };
            int[] expectedCharacters = { 0, 0, 0, 1, 1, 1 };
            int[] expectedWork = { 0, 0, 0, 0, 0, 1 };
            for (int i = 0; i < names.Length; i++)
            {
                EtgMultiplayerPlugin p = NewHost(10); p.ReserveGate(10);
                if (i == 0) p.remotePlayers[1].netPos = new Vector2(10, 10);
                if (i == 1) p.remotePlayers.Clear();
                if (i == 2) p.admissions = false;
                if (i == 3) p.characters = false;
                if (i == 4) p.SeedSeats(foyer: 1);
                if (i == 5) p.work = false;
                string before = p.State(); p.TickFoyerGate(0);
                Check("gate." + names[i] + ".state", p.State() == before);
                Check("gate." + names[i] + ".shortcircuit", p.admissionReads == expectedAdmissions[i]
                    && p.characterReads == expectedCharacters[i] && p.workReads == expectedWork[i]);
            }
            for (int i = 0; i < 9; i++)
            {
                EtgMultiplayerPlugin p = NewHost(10);
                if (i == 0) GameManager.Instance = null;
                if (i == 1) GameManager.Instance.IsFoyer = false;
                if (i == 2) GameManager.Instance.IsLoadingLevel = true;
                if (i == 3) GameManager.Instance.PrimaryPlayer = null;
                if (i == 4) p.hosting = false;
                if (i == 5) p.IsClient = true;
                if (i == 6) p.sessionStarted = true;
                if (i == 7) p.SeedSeats(stage: 1);
                if (i == 8) GameManager.Instance.IsPaused = true;
                string before = p.State(); p.TickFoyerGate(0);
                Check("gate.early." + i + ".state", p.State() == before);
                Check("gate.early." + i + ".silent", p.logs.Count == 0 && p.admissionReads == 0
                    && p.characterReads == 0 && p.workReads == 0);
            }
            EtgMultiplayerPlugin scan = NewHost(10); scan.foyerPartyDoor = null; scan.SeedSeats(stage: 1);
            FoyerGungeonDoor custom = new FoyerGungeonDoor { LoadsCustomLevel = true };
            FoyerGungeonDoor main = new FoyerGungeonDoor();
            UnityEngine.Object.Doors = new FoyerGungeonDoor[] { custom, main };
            scan.TickFoyerGate(0);
            Check("gate.scan.main", scan.foyerPartyDoor == main && UnityEngine.Object.Scans == 1);
            scan.foyerPartyDoor = null; scan.TickFoyerGate(.2f);
            Check("gate.scan.02", UnityEngine.Object.Scans == 1 && scan.foyerPartyDoor == null);
            scan.TickFoyerGate(.3f);
            Check("gate.scan.05", UnityEngine.Object.Scans == 2 && scan.foyerPartyDoor == main);
            EtgMultiplayerPlugin rush = NewHost(10); rush.rush = true; rush.rushMask = 1;
            string rushBefore = rush.State(); rush.TickFoyerGate(0);
            Check("gate.rush.wait", rush.State() == rushBefore && rush.logs.Count == 0);
            rush.rushMask = 3; rush.TickFoyerGate(0);
            Check("gate.rush.start", rush.lobbyStage == 1 && rush.freezeCalls == 1 && rush.sendCalls == 1);
            EtgMultiplayerPlugin one = NewHost(10); one.rush = true; one.SeedSeats(members: 1);
            string oneBefore = one.State(); one.TickFoyerGate(0);
            Check("gate.rush.minimum", one.State() == oneBefore && one.logs.Count == 0);
            EtgMultiplayerPlugin success = NewHost(10); success.TickFoyerGate(0);
            CheckStart("gate.success", success);
        }
        private static void Geometry()
        {
            EtgMultiplayerPlugin p = NewHost(10); int present, required;
            Check("geometry.all", p.EvaluateFoyerGate(p.foyerPartyDoor, out present, out required) && present == 2 && required == 2);
            p.remotePlayers[1].netPos = new Vector2(2.5f, -1.5f);
            Check("geometry.radius", p.EvaluateFoyerGate(p.foyerPartyDoor, out present, out required) && present == 2);
            p.remotePlayers[1].netPos = new Vector2(2.51f, -1.5f);
            Check("geometry.outside", !p.EvaluateFoyerGate(p.foyerPartyDoor, out present, out required) && present == 1 && required == 2);
            for (int i = 0; i < 4; i++)
            {
                p = NewHost(10);
                if (i == 0) p.remotePlayers[1].hasPos = false;
                if (i == 1) p.remotePlayers[1].hasIdentity = false;
                if (i == 2) p.remotePlayers[1].floor = 1;
                if (i == 3) p.remotePlayers[1].lastPacketTime = 8;
                Check("geometry.remote." + i, !p.EvaluateFoyerGate(p.foyerPartyDoor, out present, out required) && present == 1 && required == 2);
            }
            for (int i = 0; i < 3; i++)
            {
                p = NewHost(10);
                if (i == 0) GameManager.Instance.PrimaryPlayer.IsGhost = true;
                if (i == 1) GameManager.Instance.PrimaryPlayer.healthHaver = null;
                if (i == 2) GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
                Check("geometry.local." + i, !p.EvaluateFoyerGate(p.foyerPartyDoor, out present, out required) && present == 1 && required == 2);
            }
            for (int i = 0; i < 5; i++)
            {
                FoyerGungeonDoor door = i == 0 ? null : new FoyerGungeonDoor();
                if (i == 1) door.LoadsCustomLevel = true;
                if (i == 2) door.LoadsCharacterSelect = true;
                if (i == 3) door.ReturnToFoyerFromTutorial = true;
                if (i == 4) door.southernDoor = true;
                Check("geometry.door." + i, !p.EvaluateFoyerGate(door, out present, out required) && present == 0 && required == 0);
            }
            FoyerGungeonDoor fallback = new FoyerGungeonDoor { specRigidbody = null };
            fallback.transform.position = new Vector3(2, 4, 0);
            Vector2 point = FoyerAssemblyPoint(fallback);
            Check("geometry.transform", point.x == 2 && point.y == 2.5f);
        }
        private static void CheckStart(string name, EtgMultiplayerPlugin p)
        {
            Check(name + ".prepare", p.lobbyStage == 1 && p.lobbyAcks == 1 && p.lobbyPrepareAt == 10);
            Check(name + ".revision", p.lobbyStartId == 11 && p.lobbyRevision == 6 && p.lobbyEpoch == 77);
            Check(name + ".members", p.lobbyMembers == 3 && p.lobbyReady == 3 && p.lobbyFoyerMask == 3);
            Check(name + ".effects", p.freezeCalls == 1 && p.sendCalls == 1 && p.events.Count == 1
                && p.events[0] == "Depart requested" && p.logs.Count == 0);
        }
        private static void StartCriteria()
        {
            string[] names = { "host", "client", "session", "local", "admissions", "characters", "foyer",
                "work", "assembly", "stage", "hostbit", "highbits", "minimum", "ready" };
            for (int i = 0; i < names.Length; i++)
            {
                EtgMultiplayerPlugin p = NewHost(10);
                if (i == 0) p.hosting = false;
                if (i == 1) p.IsClient = true;
                if (i == 2) p.sessionStarted = true;
                if (i == 3) p.local = false;
                if (i == 4) p.admissions = false;
                if (i == 5) p.characters = false;
                if (i == 6) p.SeedSeats(foyer: 1);
                if (i == 7) p.work = false;
                if (i == 8) p.assemblyMask = 1;
                if (i == 9) p.SeedSeats(stage: 1);
                if (i == 10) p.SeedSeats(members: 6);
                if (i == 11) p.SeedSeats(members: 19);
                if (i == 12) p.SeedSeats(members: 1);
                if (i == 13) p.SeedSeats(ready: 1);
                string before = p.State(); p.RequestLobbyStart();
                Check("start." + names[i] + ".state", p.State() == before);
            }
            EtgMultiplayerPlugin steam = NewHost(10); steam.SteamHasLobby = true; steam.steamJoinableResult = false;
            steam.RequestLobbyStart();
            Check("start.steam.refused", steam.joinCalls == 1 && steam.lobbyStage == 0 && steam.lobbyRevision == 5
                && steam.lobbyStartId == 10 && steam.freezeCalls == 0 && steam.sendCalls == 0);
            EtgMultiplayerPlugin success = NewHost(10); success.RequestLobbyStart(); CheckStart("start.success", success);
            EtgMultiplayerPlugin wrap = NewHost(10); wrap.lobbyStartId = uint.MaxValue; wrap.RequestLobbyStart();
            Check("start.wrap", wrap.lobbyStartId == 1 && wrap.lobbyStage == 1);
        }
        private static void ReadyPaths()
        {
            for (int i = 0; i < 13; i++)
            {
                EtgMultiplayerPlugin p = NewHost(10); byte[] packet = Packet(i <= 3 ? 76u : 77u, 1);
                if (i == 0) p.hosting = false;
                if (i == 1) p.IsClient = true;
                if (i == 2) p.sessionStarted = true;
                if (i == 3) p.local = false;
                if (i == 4) p.peers.Clear();
                if (i == 5) p.peers[new PeerHandle(1)].assignedSlot = 0;
                if (i == 6) p.peers[new PeerHandle(1)].assignedSlot = 4;
                if (i == 7) p.peers[new PeerHandle(1)].contentVerified = false;
                if (i == 8) p.peers[new PeerHandle(1)].lastRx = 8;
                if (i == 9) p.SeedSeats(members: 1);
                if (i == 10) p.SeedSeats(foyer: 1);
                if (i == 11) p.lobbyAcknowledgedRequests[1] = 2;
                if (i == 12) p.lobbyReadyRequestTimes[1] = 9.95f;
                string before = p.State(); p.AcceptLobbyReady(packet, new PeerHandle(1));
                Check("ready.guard." + i, p.State() == before && p.logs.Count == 0);
            }
            EtgMultiplayerPlugin success = NewHost(10); success.SeedSeats(ready: 1);
            byte[] ready = Packet(77, 1);
#if !HISTORIC
            success.lobbyConfigRevision = 4;
            string beforeConfig = success.State(); success.AcceptLobbyReady(ready, new PeerHandle(1));
            if (success.State() != beforeConfig) throw new Exception("stale config accepted a ready vote");
            ready[16] = 4;
#endif
            success.AcceptLobbyReady(ready, new PeerHandle(1));
            Check("ready.success.mask", success.lobbyReady == 3 && success.lobbyAcknowledgedRequests[1] == 1);
            Check("ready.success.effects", success.lobbyRevision == 6 && success.sendCalls == 1
                && success.lobbyReadyRequestTimes[1] == 10 && success.logs.Count == 0);
            EtgMultiplayerPlugin duplicate = NewHost(10); duplicate.lobbyAcknowledgedRequests[1] = 1;
            duplicate.AcceptLobbyReady(Packet(77, 1), new PeerHandle(1));
            Check("ready.duplicate", duplicate.sendTargetCalls == 1 && duplicate.sendCalls == 0
                && duplicate.lobbyRevision == 5 && duplicate.lobbyReady == 3 && duplicate.lobbyReadyRequestTimes[1] == 10);
            EtgMultiplayerPlugin cancel = NewHost(10); cancel.SeedSeats(stage: 2); byte[] clear = Packet(77, 1); clear[6] = 0;
            cancel.AcceptLobbyReady(clear, new PeerHandle(1));
            Check("ready.cancel", cancel.cancelCalls == 1 && cancel.lobbyStage == 0 && cancel.lobbyReady == 1
                && cancel.lobbyAcknowledgedRequests[1] == 1 && cancel.lobbyRevision == 6 && cancel.sendCalls == 1);
        }
        private static void FoyerPaths()
        {
            for (int i = 0; i < 10; i++)
            {
                EtgMultiplayerPlugin p = NewHost(10); p.SeedSeats(foyer: 1);
                if (i == 0) p.hosting = false;
                if (i == 1) p.IsClient = true;
                if (i == 2) p.sessionStarted = true;
                if (i == 3) p.peers.Clear();
                if (i == 4) p.peers[new PeerHandle(1)].assignedSlot = 0;
                if (i == 5) p.peers[new PeerHandle(1)].assignedSlot = 4;
                if (i == 6) p.peers[new PeerHandle(1)].contentVerified = false;
                if (i == 7) p.peers[new PeerHandle(1)].lastRx = 8;
                if (i == 8) p.SeedSeats(members: 1, foyer: 1);
                if (i == 9) p.SeedSeats();
                string before = p.State(); p.AcceptFoyerReady(Packet(i <= 2 ? 76u : 77u, 1), new PeerHandle(1));
                Check("foyer.guard." + i, p.State() == before && p.logs.Count == 0);
            }
            EtgMultiplayerPlugin success = NewHost(10); success.SeedSeats(foyer: 1);
            success.AcceptFoyerReady(Packet(77, 1), new PeerHandle(1));
            Check("foyer.success", success.lobbyFoyerMask == 3 && success.lobbyRevision == 6
#if !HISTORIC
                && success.shortcutTarget == success.peers[new PeerHandle(1)]
#endif
                && success.sendCalls == 1 && success.lobbyReady == 3 && success.logs.Count == 0);
        }
        private static byte[] Snapshot(uint epoch, uint revision)
        {
            byte[] packet = Packet(epoch, revision);
#if HISTORIC
            Array.Resize(ref packet, 148);
#else
            Array.Resize(ref packet, 184);
            DifficultyRulesWire.Write(packet, 148, RunDifficultyRules.CreateNormal());
            packet[180] = 4;
#endif
            packet[4] = 0xA6; packet[7] = ProtocolRevision;
            packet[6] = 7; packet[16] = 3; packet[17] = 1;
            packet[18] = 2; packet[19] = 7; packet[140] = 4; packet[142] = 12; packet[144] = 0;
            Array.Copy(BitConverter.GetBytes((uint)11), 0, packet, 20, 4);
            packet[49] = 3; packet[50] = (byte)'B'; packet[51] = (byte)'o'; packet[52] = (byte)'b';
            Array.Copy(BitConverter.GetBytes((uint)9), 0, packet, 128, 4);
#if !HISTORIC
            if (!FoyerLobbyRules.ValidateShape(packet, ProtocolRevision)) throw new Exception("invalid snapshot fixture");
#endif
            return packet;
        }
        private static void StatePaths()
        {
            for (int i = 0; i < 4; i++)
            {
                EtgMultiplayerPlugin p = NewHost(10); p.IsClient = true; p.mySlot = 1;
                if (i == 0) p.IsClient = false;
                if (i == 1) p.sessionStarted = true;
                if (i == 2) p.mySlot = 0;
                string before = p.State(); p.AcceptLobbyState(Snapshot(i <= 2 ? 76u : 77u, i == 3 ? 4u : 6u));
                Check("state.guard." + i, p.State() == before && p.logs.Count == 0);
            }
            EtgMultiplayerPlugin retired = NewHost(10); retired.IsClient = true; retired.mySlot = 1; retired.SetEpoch(0);
            string retiredBefore = retired.State(); retired.AcceptLobbyState(Snapshot(66, 6));
            Check("state.retired", retired.State() == retiredBefore);
            Check("log.state.retired.detail", retired.logs.Count == 1
                && retired.logs[0] == "Lobby epoch refused: source=AcceptLobbyState received=66 current=0 retired=66");
            EtgMultiplayerPlugin fresh = NewHost(10); fresh.IsClient = true; fresh.mySlot = 1; fresh.SetEpoch(0);
            fresh.AcceptLobbyState(Snapshot(88, 6));
            Check("state.new.epoch", fresh.lobbyEpoch == 88 && fresh.lobbySeenRevision == 6 && fresh.logs.Count == 0);
            Check("state.new.members", fresh.lobbyMembers == 7 && fresh.lobbyReady == 3 && fresh.lobbyStage == 1);
            EtgMultiplayerPlugin current = NewHost(10); current.IsClient = true; current.mySlot = 1;
#if HISTORIC
            current.lobbyReadyPending = true;
#else
            current.lobbyReadiness.RequestReadyChange();
            byte[] invalid = Snapshot(77, 6); invalid[154] = invalid[155] = 0;
            if (!FoyerLobbyRules.ValidateShape(invalid, ProtocolRevision)) throw new Exception("expected a framed invalid difficulty");
            string beforeInvalid = current.State(); current.AcceptLobbyState(invalid);
            if (current.State() != beforeInvalid || current.lobbyDifficultyKnown || current.lobbyConfigRevision != 0)
                throw new Exception("invalid difficulty changed state");
#endif
            current.lobbyReadyDesired = true; current.lobbyNames[0] = "old";
            current.AcceptLobbyState(Snapshot(77, 6));
            Check("state.current.fields", current.lobbyEpoch == 77 && current.lobbySeenRevision == 6
#if !HISTORIC
                && current.lobbyDifficultyKnown && current.lobbyConfigRevision == 4
#endif
                && current.lobbyMembers == 7 && current.lobbyReady == 3 && current.lobbyStage == 1
                && current.lobbySeconds == 2 && current.lobbyFoyerMask == 7 && current.lobbyStartId == 11);
            Check("state.current.holds", current.lobbyHoldMask == 4 && current.lobbyHoldSeconds[2] == 12 && current.lobbyRules == 0);
            Check("state.current.names", current.lobbyNames.Count == 1 && current.lobbyNames[1] == "Bob");
            Check("state.current.pending", !current.lobbyReadyPending);
            Check("state.current.ack", current.sendTargetCalls == 1 && current.sentPacket != null
                && current.sentPacket[4] == 0xA7 && current.sentPacket[5] == 1
#if !HISTORIC
                && current.sentPacket[7] == 255 && FoyerLobbyRules.ValidateShape(current.sentPacket, ProtocolRevision)
#endif
                && BitConverter.ToUInt32(current.sentPacket, 8) == 77 && BitConverter.ToUInt32(current.sentPacket, 12) == 11);
            EtgMultiplayerPlugin offline = NewHost(10); offline.IsClient = true; offline.mySlot = 1; offline.local = false;
            offline.AcceptLobbyState(Snapshot(77, 6));
            Check("state.noack", offline.lobbySeenRevision == 6 && offline.sendTargetCalls == 0);
        }
        private static void ResetPaths()
        {
            int[] entries = { 0, 2, 3, 4, 5 };
            string[] names = { "gate", "start", "ready", "foyer", "state" };
            for (int i = 0; i < entries.Length; i++)
            {
                EtgMultiplayerPlugin p = NewHost(0);
                p.ReserveGate(99);
                p.lobbyStartDiagnosticAt = p.lobbyReadyEpochDiagnosticAt =
                    p.foyerReadyEpochDiagnosticAt = p.lobbyStateEpochDiagnosticAt = 100;
                p.lobbyNames[1] = "old"; p.foyerLobbyEvents.Add("old"); p.lobbyHolds[1] = 30;
                p.lobbyHoldMask = 2; p.lobbyHoldSeconds[1] = 30; p.lobbyAcknowledgedRequests[1] = 1;
#if !HISTORIC
                p.lobbyRuleSnapshot.ApplySnapshot(0);
                p.sessionAdmission.ObserveTeamEntryGrant(1); p.teamEntry.CommitEntry(); p.teamEntry.JoinRoom(1);
#endif
                p.ResetFoyerLobby();
#if HISTORIC
                bool gateReset = p.foyerGateDiagnosticAt == 0;
#else
                bool gateReset = !p.foyerGateDiagnostics.TryReserveRefusal(-float.Epsilon)
                    && (entries[i] == 0 || p.foyerGateDiagnostics.TryReserveRefusal(0));
#endif
                Check("log.reset." + names[i] + ".timers", gateReset && p.lobbyStartDiagnosticAt == 0
                    && p.lobbyReadyEpochDiagnosticAt == 0 && p.foyerReadyEpochDiagnosticAt == 0 && p.lobbyStateEpochDiagnosticAt == 0);
                Check("reset." + names[i] + ".fields", p.lobbyEpoch == 0 && p.lobbyRevision == 0 && p.lobbyStartId == 0
                    && p.lobbySeenRevision == 0 && p.lobbyMembers == 0 && p.lobbyReady == 0 && p.lobbyAcks == 0
                    && p.lobbyStage == 0 && p.lobbyFoyerMask == 0 && p.lobbyRules == ResetRules && p.lobbyHoldMask == 0
#if !HISTORIC
                    && !p.sessionAdmission.ClientTeamEntryGranted && !p.teamEntry.Committed && !p.teamEntry.RoomJoined
#endif
                    && p.lobbyHostLostAt == -1 && p.foyerLobbyCollapsed);
                Check("reset." + names[i] + ".collections", p.lobbyNames.Count == 0 && p.foyerLobbyEvents.Count == 0
                    && p.lobbyHolds.Count == 0 && p.lobbyHoldSeconds[1] == 0 && p.lobbyAcknowledgedRequests[1] == 0);
                Check("reset." + names[i] + ".effects", p.resetRushCalls == 1 && p.hideCalls == 1 && p.lobbyRetiredEpoch == 66);
                p.SetEpoch(77); p.SeedSeats();
                SetRejection(p, entries[i]); Reject(p, entries[i]);
                Check("log.reset." + names[i] + ".first", p.logs.Count == 1);
            }
        }
        public static int Main()
        {
            Diagnostics(); GateCriteria(); Geometry(); StartCriteria(); ReadyPaths(); FoyerPaths(); StatePaths(); ResetPaths();
            Console.WriteLine("SUMMARY|" + checks + "|" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
