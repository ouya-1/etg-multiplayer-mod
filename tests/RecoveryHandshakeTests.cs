using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public object GetAbsoluteRoom() { return null; }
    }
    public static class Time
    {
        public static float unscaledTime = 10f, unscaledDeltaTime = 0.02f;
    }
}

public sealed class HealthHaver
{
    public float health = 3f, Armor;
    public int writes;
    public bool IsDead { get { return health <= 0f; } }
    public void ForceSetCurrentHealth(float value) { writes++; health = value; }
}
public sealed class Transform { public Vector3 position; }
public sealed class PlayerController
{
    public Transform transform = new Transform();
    public object inventory = new object(), carriedConsumables = new object();
    public HealthHaver healthHaver = new HealthHaver();
    public int DeathsThisRun;
    public void Reinitialize() { }
    public void ForceChangeRoom(object room) { }
}
public sealed class Dungeon
{
    public object data = new object();
}
public sealed class CameraController { public void ForceToPlayerPosition(PlayerController player) { } }
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public Dungeon Dungeon = new Dungeon();
    public CameraController MainCameraController = new CameraController();
    public bool IsFoyer, IsLoadingLevel;
}

namespace EtgMultiplayer
{
    internal sealed class CompatPickupWireMap { }
    internal static class CompatEquipmentRefs
    {
        internal static string MapText(CompatPickupWireMap map, string text, bool toWire) { return text; }
    }

    public struct PeerHandle
    {
        public int value;
        public PeerHandle(int value) { this.value = value; }
        public bool IsValid { get { return value > 0; } }
    }

    public partial class EtgMultiplayerPlugin
    {
        private void ReplayDoctorPresentation(Peer peer) { }
        private void RepublishLocalDoctorPresentation() { }
        private readonly List<int> pendingEnemyHits = new List<int>();
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void ClearPingSnapshot() { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private bool personalPauseActive;
        private void EndPersonalBook() { }
        private void HandoffPersonalPause() { }
        private void ClearGhosts() { }
        private void ResetMidRunJoinState() { }
        private void ResetMapTeleportPending() { }
        private void ResetRatMazeRecoveryBaseline() { }
        private bool ApplyRatMazeBaseline() { return true; }
        private void SendHeartStorageFull() { }
        private void ReplayMeduziCorpseTerminals(PeerHandle target) { }
        private void TickRecoveryReceive() { }
        private void TickRecoveryFloor() { }
        private bool CompleteClientRecoveryWrite(bool wait) { return true; }
        private void TryLoadBufferedHostCheckpoint() { }
        private void TryLoadBufferedClientJournal() { }
        private bool TryMatchCrossTransportClientJournal() { return false; }
        private void TickClientRecoveryPersistence(float dt) { }
        private void BeginDrillRoomReplay(Peer peer) { }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void SetCoopChestMode(bool value) { }
        private void ClearHeroSacrifice() { }
        private Guid admissionAttemptId;
        private readonly List<object> pendingDrillRoomEvents = new List<object>();
        private object gunSoulReset, pendingTeleporterJournalPosition;
        private uint clientGunSoulRecoverySequence, gunSoulWorldOnlineStartSequence, drillRoomAppliedSequence;
        private sealed class GunSoulRecovery { public bool waiting; public uint personalSequence; }
        private static class GunSoulResetWire
        {
            public sealed class Frame
            { public uint sequence; public byte members; public Guid participant; public int deaths, cellX, cellY; }
        }
        private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults = new List<GunSoulResetWire.Frame>();
        private bool GunSoulPeerWorldRecoveryReady(Peer peer) { return true; }
        private bool GunSoulWorldRecoveryReady { get { return true; } }
        private uint? GunSoulWorldRecoveryTopologyCut { get { return null; } }
        private void TickGunSoulRecoveryWorld() { }
        private void TickGunSoulWorldRecovery(bool ready, bool topologyReady) { }
        private void BeginGunSoulWorldRecovery() { }
        private bool PrepareGunSoulRecoveryRevival(GunSoulRecovery saved, int deaths, int floor,
            uint requested, Vector3 position, out uint sequence)
        { sequence = 0; return true; }
        private bool NpcShopRecoveryReady(ClientRecoveryJournal journal) { return true; }
        private bool NpcWinchesterRecoveryReady(ClientRecoveryJournal journal) { return true; }
        private const float PeerTimeout = 10f;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, hosting, sessionStarted = true, recoveryRuntimeEnabled = true;
        private bool clientRecoveryRequired = true, clientRecoveryApplied = true, clientJournalRestoreActive;
        private bool clientRecoveryCompletionActive;
        private bool clientHostResumeRequired, clientHostResumeApplied, clientHostResumePrepared, clientHostSelectingCharacter;
        private bool hostFloorLoading, hostContinuationPending, hasRosterRevision, CheckpointLocalBlocked;
        private bool receiptCurrent = true, admitted = true, floorReady = true;
        private byte mySlot = 1;
        private int myFloor = 2, lastFollowedFloor = 2, hostFloorCounter = 2, nextDropId = 1;
        private uint sessionEpoch = 9, localOriginBinding = 4;
        private uint nextHitSequence, localRescueSequence, nextPlayerShotId, nextPlayerMeshId;
        private uint clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;
        private float recoveryHandshakeTimer, clientRecoveryTimer, vitalsSendTimer, clientHostResumeDiagTimer;
        private float recoveryHandshakeRejectTimer, sinceLastRx, helloTimer;
        private long clientRecoveryRestores;
        private string recoveryHandshakeRejectReason = "", linkError = "", error = "";
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), participantId = Guid.NewGuid();
        private Guid connectionProcessId = Guid.NewGuid(), hostIdentity = Guid.NewGuid(), clientHostTransfer;
        private PeerHandle manualPeer = new PeerHandle(17);
        private ClientRecoveryJournal pendingClientJournal;
        private HostCheckpoint clientHostCheckpoint;
        private object clientHostReceiver, checkpointGenerationContext, activeCheckpointNativeRestore;
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor(), clientLoadingFloor;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // No HUD signals in this fixture.
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly Dictionary<Peer, HitHistory> hitHistories = new Dictionary<Peer, HitHistory>();
        private readonly Dictionary<int, uint> rescueSequences = new Dictionary<int, uint>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private PlayerVitals localVitals = Vitals(1);
        private readonly StreamFixture blankStreams = new StreamFixture();
        private readonly LogFixture Log = new LogFixture();
        private LinkState link;
        private byte[] sent;
        private PeerHandle sentTo;
        private int sends, persists, releases, downings, revivals, replays;

        private enum LinkState { Connected, Connecting }
        private sealed class StreamFixture
        { public int DropAll() { return 1; } public string Describe() { return "fixture"; } }
        private sealed class LogFixture { public void LogInfo(string message) { } }
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot, lastDropOperation, loadedFloor;
            public uint originBinding, connectionGeneration, highestPlayerShotId, highestPlayerMeshId;
            public Guid participantId, processIdentity;
            public bool transportRecoveryPending, recoveryRequired, hostResumeRequired;
            public object hostResumeSender;
            public float lastRx;
        }
        private sealed class CoopLife { public Guid identity; public bool downed; public int deaths, revivedDeaths; }
        private sealed class PickupOutcome { public HashSet<Guid> acknowledged = new HashSet<Guid>(); }
        private sealed class HitHistory { public bool hasHighest; public uint highest; }
        private sealed class FloorDescriptor { public int generation = 2; public string scene = "test"; }
        private sealed class Inventory { public byte character; }
        private sealed class CheckpointPlayer { public Inventory inventory = new Inventory(); }
        private sealed class HostCheckpoint
        {
            public Guid id = Guid.NewGuid();
            public uint epoch = 8, layout = 99;
            public Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }
        private sealed class ClientRecoveryJournal
        {
            public uint epoch; public Guid identity, host; public int slot, floor;
            public PlayerVitals vitals = Vitals(5);
            public GunSoulRecovery gunSoul;
            public uint? gunSoulWorldSequence;
        }

        // Admission, restored inventory, lifecycle and transport are explicit fixture boundaries.
        private bool ClientRecoveryBlocked { get { return clientRecoveryRequired; } }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? hostIdentity : participantId; }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer identity)
        {
            Peer mapped;
            return admitted && slot == 0 && binding != 0 && remotePlayers.TryGetValue(slot, out mapped)
                && ReferenceEquals(mapped, identity) && binding == identity.originBinding
                && identity.participantId == hostIdentity;
        }
        private bool ClientJournalRestoreCommitted(ClientRecoveryJournal journal)
        { return receiptCurrent && ReferenceEquals(journal, pendingClientJournal); }
        private void RestoreClientJournal(ClientRecoveryJournal journal) { }
        private bool NpcGunslingRecoveryReady(ClientRecoveryJournal journal) { return true; }
        private void TickNpcHostJournal(float dt) { }
        private void SelectRecoveredCharacter() { }
        private bool SelectCheckpointCharacter(byte character) { return true; }
        private bool NativeFloorReady(FloorDescriptor descriptor) { return floorReady && descriptor != null; }
        private string NativeFloorReadyBreakdown(FloorDescriptor descriptor) { return "fixture"; }
        private uint CheckpointLayoutHash() { return 99; }
        private void ProtectForRecovery() { }
        private void ReleaseRecoveryProtection() { releases++; }
        private void ApplyLocalDowning(PlayerController player, bool record) { downings++; }
        private void RestoreCoopPlayer(bool heal) { revivals++; }
        private void CompleteClientRecoveryHandshake(byte[] packet, PeerHandle source)
        {
            // This suite exercises nonce admission; terminal native work has its own suite.
            nextHitSequence = Math.Max(nextHitSequence, BitConverter.ToUInt32(packet, 32));
            nextDropId = Math.Max(nextDropId, BitConverter.ToInt32(packet, 36));
            localRescueSequence = Math.Max(localRescueSequence, BitConverter.ToUInt32(packet, 96));
            nextPlayerShotId = Math.Max(nextPlayerShotId, BitConverter.ToUInt32(packet, 100));
            nextPlayerMeshId = Math.Max(nextPlayerMeshId, BitConverter.ToUInt32(packet, 104));
            PlayerVitals authoritative = ReadVitalsCoreRecord(packet, RecoveryHandshakeVitalsOffset);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (authoritative != null)
            {
                if (unchecked((int)(authoritative.sequence - localVitals.sequence)) > 0)
                {
                    player.healthHaver.ForceSetCurrentHealth(authoritative.health);
                    player.healthHaver.Armor = authoritative.armor;
                }
                localVitals.sequence = Math.Max(localVitals.sequence, authoritative.sequence);
                localVitals.damageTaken = Math.Max(localVitals.damageTaken, authoritative.damageTaken);
                localVitals.armorLost = Math.Max(localVitals.armorLost, authoritative.armorLost);
                localVitals.deaths = Math.Max(localVitals.deaths, authoritative.deaths);
            }
            localVitals.sequence++;
            player.DeathsThisRun = localVitals.deaths;
            ReleaseRecoveryProtection();
            clientRecoveryRequired = false;
            if (clientHostResumeRequired)
            {
                clientHostResumeRequired = false;
                clientHostResumeCompletedEpoch = sessionEpoch;
                clientHostCheckpoint = null;
            }
            clientRecoveryCompletedEpoch = sessionEpoch;
            pendingClientJournal = null;
#if RECOVERY_NONCE
            clientRecoveryHandshake = null;
#endif
            vitalsSendTimer = 0f;
            PersistClientRecovery();
        }
        private CoopLife GetCoopLife(int slot) { return coopLives[slot]; }
        private void PersistClientRecovery() { persists++; }
        private void ReplayRecentDeathDescriptors() { replays++; }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void SetRecoveryError(string message) { error = message; }
        private void LogBoth(string message) { }
        private void SendTo(byte[] packet, PeerHandle target) { sent = (byte[])packet.Clone(); sentTo = target; sends++; }
        private static void RequireRecovery(bool valid, string message) { if (!valid) throw new InvalidDataException(message); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { byte[] value = new byte[16]; Array.Copy(packet, offset, value, 0, 16); return new Guid(value); }
#if !RECOVERY_NONCE
        private void SendClientRecoveryHandshake()
        { SendTo(BuildRecoveryHandshake(1, mySlot, sessionEpoch, myFloor, connectionProcessId), manualPeer); }
#endif

        private static PlayerVitals Vitals(uint sequence)
        {
            return new PlayerVitals { sequence = sequence, health = 2f, maximum = 4f, armor = 1f,
                damageTaken = 4d, armorLost = 2d, deaths = 2, hitboxSize = new Vector2(1f, 1f) };
        }
        private static Peer CopyPeer(Peer peer)
        {
            return new Peer { handle = peer.handle, assignedSlot = peer.assignedSlot,
                originBinding = peer.originBinding, connectionGeneration = peer.connectionGeneration,
                participantId = peer.participantId, processIdentity = peer.processIdentity };
        }
        private static EtgMultiplayerPlugin Scene(bool resume)
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Instance = p; GameManager.Instance = new GameManager();
            p.peers.Add(p.manualPeer, new Peer { handle = p.manualPeer, assignedSlot = 0,
                connectionGeneration = 7, originBinding = 8 });
            p.remotePlayers.Add(0, new Peer { handle = p.manualPeer, assignedSlot = 0,
                connectionGeneration = 3, originBinding = 10, participantId = p.hostIdentity });
            p.coopLives.Add(p.mySlot, new CoopLife { identity = p.participantId, revivedDeaths = 2 });
            p.pendingClientJournal = new ClientRecoveryJournal { epoch = p.sessionEpoch,
                identity = p.participantId, host = p.hostIdentity, slot = p.mySlot, floor = p.myFloor };
            if (resume)
            {
                p.clientRecoveryRequired = p.clientRecoveryApplied = false;
                p.pendingClientJournal = null;
                p.clientHostResumeRequired = p.clientHostResumeApplied = p.clientHostResumePrepared = true;
                p.clientHostCheckpoint = new HostCheckpoint();
                p.clientHostCheckpoint.players.Add(p.mySlot, new CheckpointPlayer());
                p.clientHostTransfer = Guid.NewGuid();
            }
            return p;
        }
        private static Guid Nonce(byte[] packet)
        { return packet != null && packet.Length >= 124 ? ReadParticipantId(packet, 108) : Guid.Empty; }
        private static byte[] Request(EtgMultiplayerPlugin p)
        {
            p.sent = null; p.SendClientRecoveryHandshake();
            Check(p.sent != null, "No recovery request was sent.");
            return (byte[])p.sent.Clone();
        }
        private static byte[] Ack(EtgMultiplayerPlugin p, byte[] request)
        {
            byte[] ack = BuildRecoveryHandshake(2, p.mySlot, p.sessionEpoch, p.myFloor, p.connectionProcessId);
            if (ack.Length >= 124)
                Array.Copy((request == null ? Guid.NewGuid() : Nonce(request)).ToByteArray(), 0, ack, 108, 16);
            Array.Copy(BitConverter.GetBytes(21u), 0, ack, 32, 4);
            Array.Copy(BitConverter.GetBytes(31), 0, ack, 36, 4);
            Array.Copy(BitConverter.GetBytes(41u), 0, ack, 96, 4);
            Array.Copy(BitConverter.GetBytes(51u), 0, ack, 100, 4);
            Array.Copy(BitConverter.GetBytes(61u), 0, ack, 104, 4);
            WriteVitalsCoreRecord(ack, 40, p.mySlot, Vitals(5));
            return ack;
        }
        private static string State(EtgMultiplayerPlugin p)
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            return p.nextHitSequence + ":" + p.nextDropId + ":" + p.localRescueSequence + ":" + p.nextPlayerShotId
                + ":" + p.nextPlayerMeshId + ":" + p.localVitals.sequence + ":" + p.localVitals.deaths
                + ":" + p.clientRecoveryRequired + ":" + p.clientHostResumeRequired
                + ":" + p.clientRecoveryCompletedEpoch + ":" + p.clientHostResumeCompletedEpoch
                + ":" + p.persists + ":" + p.releases + ":" + p.downings + ":" + p.revivals
                + ":" + (player == null || player.healthHaver == null ? "none"
                    : player.healthHaver.writes + "/" + player.healthHaver.health + "/" + player.healthHaver.Armor)
                + ":" + (p.pendingClientJournal == null) + ":" + (p.clientHostCheckpoint == null);
        }
        private static void Rejected(EtgMultiplayerPlugin p, byte[] ack, PeerHandle source)
        {
            string before = State(p);
            p.HandleRecoveryHandshake(ack, source);
            p.TickPendingRecoveryHandshake();
            Check(State(p) == before, "Rejected acknowledgement mutated client state.");
        }
        private static void Completed(EtgMultiplayerPlugin p)
        {
            Check(!p.clientRecoveryRequired && !p.clientHostResumeRequired && p.pendingClientJournal == null
                && p.clientHostCheckpoint == null && p.clientRecoveryCompletedEpoch == p.sessionEpoch,
                "Current recovery did not complete.");
            Check(p.nextHitSequence == 21 && p.nextDropId == 31 && p.localRescueSequence == 41
                && p.nextPlayerShotId == 51 && p.nextPlayerMeshId == 61 && p.persists == 1,
                "Current acknowledgement did not publish its counters exactly once.");
        }
        private static int checks, failures;
        private static void Check(bool valid, string message) { if (!valid) throw new Exception(message); }
        private static void Case(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures++; Console.WriteLine("FAIL " + name + " " + exception.Message); }
        }
        private static void Retire(string name, bool resume, Action<EtgMultiplayerPlugin> change)
        {
            Case("nonce-retire-" + name, delegate {
                EtgMultiplayerPlugin p = Scene(resume);
                byte[] ack = Ack(p, Request(p));
                PeerHandle source = p.manualPeer;
                change(p);
                Rejected(p, ack, source);
            });
        }

        public static int RunRecoveryHandshakeCases()
        {
            foreach (byte flags in new byte[] { 0, 1, 2, 3 })
            {
                byte expected = flags;
                Case("vitals-core-death-falling-flags-" + flags, delegate {
                    PlayerVitals vitals = Vitals(7); vitals.flags = expected;
                    byte[] packet = new byte[VitalsCoreSize + 8];
                    WriteVitalsCoreRecord(packet, 8, 1, vitals);
                    PlayerVitals decoded = ReadVitalsCoreRecord(packet, 8);
                    Check(decoded != null && packet[9] == expected && decoded.flags == expected
                        && decoded.sequence == 7 && decoded.health == 2f,
                        "Death/falling flags did not survive the real core codec.");
                });
            }
            foreach (byte flags in new byte[] { 4, 128 })
            {
                byte invalid = flags;
                Case("vitals-core-rejects-unknown-flags-" + flags, delegate {
                    byte[] packet = new byte[VitalsCoreSize];
                    WriteVitalsCoreRecord(packet, 0, 1, Vitals(7)); packet[1] = invalid;
                    Check(ReadVitalsCoreRecord(packet, 0) == null, "Unknown flags accepted.");
                });
            }
            Case("nonce-wire-layout", delegate {
                EtgMultiplayerPlugin p = Scene(false); byte[] request = Request(p);
                Check(request.Length == 124 && Nonce(request) != Guid.Empty, "Missing 124-byte nonce layout.");
                Check(ReadParticipantId(request, 16) == p.connectionProcessId && request[5] == p.mySlot
                    && request[6] == 1 && request[7] == ProtocolRevision, "Original header changed.");
            });
            Case("nonce-retry-stable", delegate {
                EtgMultiplayerPlugin p = Scene(false); Guid nonce = Nonce(Request(p));
                for (int i = 0; i < 100; i++) Check(Nonce(Request(p)) == nonce, "Loss retry changed the attempt.");
                Check(nonce != Guid.Empty, "No attempt nonce.");
            });
            foreach (bool resume in new[] { false, true })
            {
                bool mode = resume;
                Case("nonce-client-empty-run-id-" + (mode ? "checkpoint" : "journal"), delegate {
                    EtgMultiplayerPlugin p = Scene(mode);
                    p.runId = Guid.Empty;
                    byte[] request = Request(p);
                    Check(Nonce(request) != Guid.Empty && Nonce(Request(p)) == Nonce(request),
                        "An empty host-local run ID prevented a stable client attempt.");
                    p.HandleRecoveryHandshake(Ack(p, request), p.manualPeer); p.TickPendingRecoveryHandshake(); Completed(p);
                });
            }
            foreach (bool resume in new[] { false, true })
            {
                bool mode = resume;
                Case("nonce-current-" + (mode ? "checkpoint" : "journal"), delegate {
                    EtgMultiplayerPlugin p = Scene(mode); byte[] ack = Ack(p, Request(p));
                    p.HandleRecoveryHandshake(ack, p.manualPeer); p.TickPendingRecoveryHandshake(); Completed(p);
                    Check(GameManager.Instance.PrimaryPlayer.healthHaver.writes == 1, "Current vitals not applied once.");
                    Rejected(p, ack, p.manualPeer);
                });
                Case("nonce-tick-" + (mode ? "checkpoint" : "journal"), delegate {
                    EtgMultiplayerPlugin p = Scene(mode);
                    if (mode) p.TickClientHostContinuation(0.1f); else p.TickClientRecovery(0.1f);
                    Check(p.sent != null && Nonce(p.sent) != Guid.Empty, "Tick did not open a nonce-bound request.");
                    p.HandleRecoveryHandshake(Ack(p, p.sent), p.manualPeer); p.TickPendingRecoveryHandshake(); Completed(p);
                });
            }
            foreach (bool nativeRestore in new[] { false, true })
            {
                bool native = nativeRestore;
                Case("nonce-host-tick-active-" + (native ? "native-restore" : "completion"), delegate {
                    EtgMultiplayerPlugin p = Scene(true);
                    object context = p.checkpointGenerationContext = new object();
                    if (native) p.activeCheckpointNativeRestore = new object();
                    else p.clientRecoveryCompletionActive = true;
                    string before = State(p);
                    float timer = p.recoveryHandshakeTimer;
                    p.TickClientHostContinuation(0.1f);
                    Check(p.sent == null && p.clientRecoveryHandshake == null && p.sends == 0
                        && p.recoveryHandshakeTimer == timer && State(p) == before
                        && object.ReferenceEquals(p.checkpointGenerationContext, context),
                        "An active native restore or completion allowed a host continuation tick.");
                    p.activeCheckpointNativeRestore = null;
                    p.clientRecoveryCompletionActive = false;
                    p.TickClientHostContinuation(0.1f);
                    Check(p.sent != null && Nonce(p.sent) != Guid.Empty,
                        "The settled restore could not open its current nonce-bound request.");
                    p.HandleRecoveryHandshake(Ack(p, p.sent), p.manualPeer); p.TickPendingRecoveryHandshake(); Completed(p);
                });
            }
            Case("nonce-unsolicited", delegate {
                EtgMultiplayerPlugin p = Scene(false); Rejected(p, Ack(p, null), p.manualPeer);
            });
            Case("nonce-reset-same-player", delegate {
                EtgMultiplayerPlugin p = Scene(false); byte[] old = Ack(p, Request(p));
                Guid prior = Nonce(old); p.ResetClientHostContinuation(); byte[] current = Request(p);
                Check(Nonce(current) != Guid.Empty && Nonce(current) != prior, "Explicit reset reused an old attempt.");
                Rejected(p, old, p.manualPeer); p.HandleRecoveryHandshake(Ack(p, current), p.manualPeer); p.TickPendingRecoveryHandshake(); Completed(p);
            });
            Case("nonce-reconnect-same-handles", delegate {
                EtgMultiplayerPlugin p = Scene(false); byte[] old = Ack(p, Request(p));
                Peer transport = p.peers[p.manualPeer], identity = p.remotePlayers[0];
                p.ResetCurrentClientForReconnect();
                p.mySlot = 1; p.peers.Add(p.manualPeer, transport); p.remotePlayers.Add(0, identity);
                byte[] current = Request(p);
                Check(Nonce(current) != Nonce(old), "Reconnect reused an old nonce with the same objects.");
                Rejected(p, old, p.manualPeer); p.HandleRecoveryHandshake(Ack(p, current), p.manualPeer); p.TickPendingRecoveryHandshake(); Completed(p);
            });
            Case("nonce-context-rotation", delegate {
                EtgMultiplayerPlugin p = Scene(false); byte[] old = Ack(p, Request(p));
                p.wireSessionId = Guid.NewGuid(); byte[] current = Request(p);
                Check(Nonce(current) != Nonce(old), "Changed wire session reused an old attempt.");
                Rejected(p, old, p.manualPeer); p.HandleRecoveryHandshake(Ack(p, current), p.manualPeer); p.TickPendingRecoveryHandshake(); Completed(p);
            });
            Case("nonce-empty-vitals-control", delegate {
                EtgMultiplayerPlugin p = Scene(false); byte[] ack = Ack(p, Request(p));
                Array.Clear(ack, 40, 56); p.HandleRecoveryHandshake(ack, p.manualPeer); p.TickPendingRecoveryHandshake(); Completed(p);
                Check(GameManager.Instance.PrimaryPlayer.healthHaver.writes == 0, "Absent core fabricated a vitals update.");
            });
            Case("nonce-wrong-nonce", delegate {
                EtgMultiplayerPlugin p = Scene(false); byte[] ack = Ack(p, Request(p));
                if (ack.Length >= 124) Array.Copy(Guid.NewGuid().ToByteArray(), 0, ack, 108, 16);
                Rejected(p, ack, p.manualPeer);
            });
            Case("nonce-empty-nonce", delegate {
                EtgMultiplayerPlugin p = Scene(false); byte[] ack = Ack(p, Request(p));
                if (ack.Length >= 124) Array.Clear(ack, 108, 16);
                Rejected(p, ack, p.manualPeer);
            });
            foreach (int offset in new[] { 0, 4, 5, 6, 7, 8, 12, 16 })
            {
                int field = offset;
                Case("nonce-invalid-header-" + field, delegate {
                    EtgMultiplayerPlugin p = Scene(false); byte[] ack = Ack(p, Request(p));
                    ack[field] ^= 0x40; Rejected(p, ack, p.manualPeer);
                });
            }
            foreach (int length in new[] { 0, 31, 107, 108, 123, 125 })
            {
                int size = length;
                Case("nonce-invalid-length-" + size, delegate {
                    EtgMultiplayerPlugin p = Scene(false); byte[] valid = Ack(p, Request(p)), ack = new byte[size];
                    Array.Copy(valid, ack, Math.Min(size, valid.Length)); Rejected(p, ack, p.manualPeer);
                });
            }
            Case("nonce-null-packet", delegate {
                EtgMultiplayerPlugin p = Scene(false); Request(p); Rejected(p, null, p.manualPeer);
            });
            Case("nonce-wrong-source", delegate {
                EtgMultiplayerPlugin p = Scene(false); Rejected(p, Ack(p, Request(p)), new PeerHandle(99));
            });
            Case("nonce-invalid-source", delegate {
                EtgMultiplayerPlugin p = Scene(false); Rejected(p, Ack(p, Request(p)), new PeerHandle());
            });
            Retire("instance", false, p => Instance = new EtgMultiplayerPlugin());
            Retire("session", false, p => p.sessionStarted = false);
            Retire("runtime", false, p => p.recoveryRuntimeEnabled = false);
            Retire("wire", false, p => p.wireSessionId = Guid.NewGuid());
            Retire("run", false, p => p.runId = Guid.NewGuid());
            Retire("participant", false, p => { p.participantId = Guid.NewGuid(); p.coopLives[p.mySlot].identity = p.participantId; });
            Retire("binding", false, p => p.localOriginBinding++);
            Retire("host", false, p => { p.hostIdentity = Guid.NewGuid(); p.remotePlayers[0].participantId = p.hostIdentity; });
            Retire("connection", false, p => p.manualPeer = new PeerHandle(99));
            Retire("transport-object", false, p => p.peers[p.manualPeer] = CopyPeer(p.peers[p.manualPeer]));
            Retire("transport-generation", false, p => p.peers[p.manualPeer].connectionGeneration++);
            Retire("transport-binding", false, p => p.peers[p.manualPeer].originBinding++);
            Retire("transport-participant", false, p => p.peers[p.manualPeer].participantId = Guid.NewGuid());
            Retire("transport-handle", false, p => p.peers[p.manualPeer].handle = new PeerHandle(99));
            Retire("transport-slot", false, p => p.peers[p.manualPeer].assignedSlot = 2);
            Retire("transport-pending", false, p => p.peers[p.manualPeer].transportRecoveryPending = true);
            Retire("identity-object", false, p => p.remotePlayers[0] = CopyPeer(p.remotePlayers[0]));
            Retire("identity-generation", false, p => p.remotePlayers[0].connectionGeneration++);
            Retire("identity-binding", false, p => p.remotePlayers[0].originBinding++);
            Retire("identity-handle", false, p => p.remotePlayers[0].handle = new PeerHandle(99));
            Retire("identity-slot", false, p => p.remotePlayers[0].assignedSlot = 2);
            Retire("admission", false, p => p.admitted = false);
            Retire("manager", false, p => GameManager.Instance = new GameManager {
                PrimaryPlayer = GameManager.Instance.PrimaryPlayer, Dungeon = GameManager.Instance.Dungeon });
            Retire("player", false, p => GameManager.Instance.PrimaryPlayer = new PlayerController());
            Retire("inventory", false, p => GameManager.Instance.PrimaryPlayer.inventory = new object());
            Retire("consumables", false, p => GameManager.Instance.PrimaryPlayer.carriedConsumables = new object());
            Retire("health", false, p => GameManager.Instance.PrimaryPlayer.healthHaver = new HealthHaver());
            Retire("dungeon", false, p => GameManager.Instance.Dungeon = new Dungeon {
                data = GameManager.Instance.Dungeon.data });
            Retire("data", false, p => GameManager.Instance.Dungeon.data = new object());
            Retire("descriptor", false, p => p.currentFloorDescriptor = new FloorDescriptor());
            Retire("foyer", false, p => GameManager.Instance.IsFoyer = true);
            Retire("native-loading", false, p => GameManager.Instance.IsLoadingLevel = true);
            Retire("loading", false, p => p.clientLoadingFloor = new FloorDescriptor());
            Retire("followed-floor", false, p => p.lastFollowedFloor++);
            Retire("life", false, p => p.coopLives.Remove(p.mySlot));
            Retire("journal", false, p => p.pendingClientJournal = new ClientRecoveryJournal());
            Retire("receipt", false, p => p.receiptCurrent = false);
            Retire("restore-active", false, p => p.clientJournalRestoreActive = true);
            Retire("applied", false, p => p.clientRecoveryApplied = false);
            Retire("checkpoint", true, p => p.clientHostCheckpoint = new HostCheckpoint());
            Retire("checkpoint-id", true, p => p.clientHostCheckpoint.id = Guid.NewGuid());
            Retire("checkpoint-epoch", true, p => p.clientHostCheckpoint.epoch++);
            Retire("checkpoint-layout", true, p => p.clientHostCheckpoint.layout++);
            Retire("checkpoint-transfer", true, p => p.clientHostTransfer = Guid.NewGuid());
            Retire("checkpoint-prepared", true, p => p.clientHostResumePrepared = false);
            Case("nonce-host-echo", delegate {
                EtgMultiplayerPlugin p = Scene(false); byte[] request = Request(p);
                Peer client = new Peer { handle = p.manualPeer, assignedSlot = 1, processIdentity = p.connectionProcessId,
                    participantId = p.participantId, recoveryRequired = true, hostResumeRequired = true,
                    lastDropOperation = 30, highestPlayerShotId = 51, highestPlayerMeshId = 61 };
                p.peers[p.manualPeer] = client; p.IsClient = false; p.hosting = true; p.sent = null;
                p.hitHistories.Add(client, new HitHistory { hasHighest = true, highest = 21 });
                p.rescueSequences.Add(1, 41); p.playerVitals.Add(1, Vitals(5));
                p.HandleRecoveryHandshake(request, p.manualPeer);
                Check(p.sent != null && p.sent.Length == 124 && Nonce(p.sent) == Nonce(request)
                    && Nonce(p.sent) != Guid.Empty, "Host did not echo the exact attempt.");
                Check(p.sent[6] == 2 && BitConverter.ToUInt32(p.sent, 32) == 21
                    && BitConverter.ToInt32(p.sent, 36) == 31 && BitConverter.ToUInt32(p.sent, 96) == 41
                    && BitConverter.ToUInt32(p.sent, 100) == 51 && BitConverter.ToUInt32(p.sent, 104) == 61
                    && ReadVitalsCoreRecord(p.sent, 40).sequence == 5, "Nonce overlapped existing payload.");
            });
            foreach (string fault in new[] { "slot", "nonce", "transport", "process", "unknown" })
            {
                string field = fault;
                Case("nonce-host-reject-" + field, delegate {
                    EtgMultiplayerPlugin p = Scene(false); byte[] request = Request(p);
                    Peer client = new Peer { handle = p.manualPeer, assignedSlot = 1,
                        processIdentity = p.connectionProcessId, recoveryRequired = true, hostResumeRequired = true };
                    p.peers[p.manualPeer] = client; p.IsClient = false; p.hosting = true; p.sent = null;
                    if (field == "slot") request[5] = 2;
                    if (field == "nonce" && request.Length >= 124) Array.Clear(request, 108, 16);
                    if (field == "transport") client.transportRecoveryPending = true;
                    if (field == "process") client.processIdentity = Guid.NewGuid();
                    if (field == "unknown") p.peers.Clear();
                    p.HandleRecoveryHandshake(request, p.manualPeer);
                    Check(p.sent == null && client.recoveryRequired && client.hostResumeRequired && p.replays == 0,
                        "Invalid host request changed recovery state.");
                });
            }
            Console.WriteLine("RECOVERY-HANDSHAKE checks=" + checks + " failures=" + failures
                + " native=fixture unity=0 admission=fixture journal=boundary lifecycle=boundary");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class RecoveryHandshakeTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunRecoveryHandshakeCases(); }
}
