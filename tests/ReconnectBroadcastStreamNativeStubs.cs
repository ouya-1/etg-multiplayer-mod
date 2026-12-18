using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public static class Time { public static float unscaledTime; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int value;
        public PeerHandle(int number) { value = number; }
        public bool IsValid { get { return value != 0; } }
        public bool Equals(PeerHandle other) { return value == other.value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return value; }
    }
    public enum TransportKind { Udp, Steam }
    public enum SteamBackendKind { LegacyP2P, Sockets }

    internal static class BlankEffectProfiles
    {
        internal sealed class BlankEffectSpec { public bool reflectsEnemyBullets; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class EndpointLedger { public int clears; public void Clear() { clears++; } }
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot, loadedFloor, floorReplayedFloor, drillRoomReplayCursor, drillRoomAcknowledgedCursor;
            public int drillRoomReplayCut, layoutFloor, layoutJudgedFloor, environmentInFlight, rttEchoMisses;
            public uint originBinding, connectionGeneration, lastSentStamp, lastPeerStamp, layoutHash;
            public float lastRx, rttMs, lastRttSampleAt, nextPingAt, drillRoomRetryAt;
            public bool drillRoomReplayStarted, transportRecoveryPending;
            public object genAuthoritySend;
            public readonly EndpointLedger blankLedger = new EndpointLedger(), environmentLedger = new EndpointLedger();
        }
        private sealed class PortSetting { public int Value = 27015; }
        private sealed class UdpEndpoint
        {
            public PeerHandle result = new PeerHandle(1);
            public PeerHandle HandleFor(IPEndPoint target) { return result; }
        }
        private sealed class SocketsEndpoint
        {
            public bool connected = true;
            public ulong host = 9001;
            public int identityReads;
            public bool IsPeerConnected(PeerHandle peer) { return connected && peer.IsValid; }
            public bool TryGetSteamId(PeerHandle peer, out ulong identity) { identityReads++; identity = host; return connected; }
        }
        private sealed class BaselineEndpoint { public void AbandonPeer(PeerHandle peer) { } }
        private sealed class SentPacket { public byte[] packet; public PeerHandle target; }
        private sealed class BlankAckObservation { public uint transaction; public byte state; }
        private enum LinkState { Idle, Listening, Connecting, Connected }
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 8f;
        private static EtgMultiplayerPlugin activeFixture;
        private bool hosting, sessionStarted = true, recoveryRuntimeEnabled = true;
        private bool HasManualPeer = true, hasRosterRevision = true, listenFailed, clientTeamEntryGranted;
        private byte mySlot = 1;
        private int myFloor = 2, hostFloorCounter = 2;
        private uint sessionEpoch = 7, currentEnvelopeBinding = 47;
        private Guid wireSessionId = new Guid("11111111-2222-3333-4444-555555555555");
        private Guid runBranchId = new Guid("66666666-7777-8888-9999-aaaaaaaaaaaa");
        private Guid admissionAttemptId = Guid.NewGuid();
        private object clientRecoveryHandshake = new object();
        private readonly EndpointLedger coopSignals = new EndpointLedger(); // No HUD signals in this fixture.
        private readonly List<object> pendingDrillRoomEvents = new List<object>();
        private readonly List<object> pendingEnemyHits = new List<object>();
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
        private bool localDowned;
        private bool localMidRunGhostWaiting;
        private void ClearGhosts() { }
        private void ResetMidRunJoinState(bool preserveLocalGhostWait = false) { }
        private void EndClientBossIntro() { }
        private void ClearClientDisconnectExtras() { }
        private void ClearBossDeathView() { }
        private void ResetCameraZoomLeases() { }
        private void ClearBossMusicState() { }
        private void ClearTreadnaughtPresentation() { }
        private void ResetMapTeleportPending() { }
        private PeerHandle manualPeer = new PeerHandle(1), steamSocketsBoundPeer;
        private ulong steamSocketsBoundHost = 9001;
        private TransportKind activeTransportKind = TransportKind.Udp;
        private SteamBackendKind selectedBackend = SteamBackendKind.Sockets;
        private SocketsEndpoint steamSocketsTransport = new SocketsEndpoint();
        private readonly UdpEndpoint udpTransport = new UdpEndpoint();
        private readonly PortSetting cfgRemotePort = new PortSetting();
        private float sinceLastRx, helloTimer;
        private LinkState link = LinkState.Connected;
        private string linkError = "", ipField = "";
        private bool steamJoining;
        private string steamJoinLobbyTarget = "";
        private int persisted, protectedCalls, prepares, peerClears, effectCalls, hostExecutions;
        private readonly List<string> reconnectServices = new List<string>();
        private readonly List<SentPacket> sent = new List<SentPacket>();
        private readonly List<uint> deathsApplied = new List<uint>();
        private readonly List<BlankAckObservation> requestAcks = new List<BlankAckObservation>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly HashSet<PeerHandle> pendingTransportRecovery = new HashSet<PeerHandle>();
        private readonly BaselineEndpoint baselineTransfers = new BaselineEndpoint();
        private sealed class ReceivedPacket
        {
            public byte[] buffer;
            public PeerHandle peer;
            public int count;
            public bool released;
            public void Release() { released = true; }
        }
        private readonly Queue<DeferredDatagram> deferredDatagrams = new Queue<DeferredDatagram>();
        private long deferredQueueBytes;
        private readonly List<object> pendingEnemyRemovals = new List<object>(), recentEnemyRemovals = new List<object>();
        private readonly List<object> recentDeathDescriptors = new List<object>();
        private readonly Stopwatch profileClock = new Stopwatch();
        private uint blankTransactionCounter;
        private long blankRequestsDuplicate, blankQueueRejects, blankStaleRelays, blankInvalidDatagrams;
        private long blankFloorNamespacesDropped, blankCausalOrderDeferrals, blankRelayGapsAbandoned;
        private long blankStaleGenerationRejects, blankReplaySkips, blankReplayExpired;
        private long blankRequestsStale, blankRequestsAccepted, blankRelayOwnEchoes;
        private long blankReplays, blankLastSeqReplays, blankLastTxnExecutions, blanksBroadcastReceived;
        private uint blankLastReplayedSeq, blankLastExecutedTxn;
        private bool replayingBlank;
        private float blankCausalDiagAt, remoteTableFlipUntil;
        private readonly long[] blankRequestsBySlot = new long[4];
        private readonly float[] blankServiceAt = new float[4];
        private readonly Dictionary<uint, long> blankExecutionCounts = new Dictionary<uint, long>();
        private readonly List<uint> blankExecutionOrder = new List<uint>();

        private Guid CurrentBranchId() { return runBranchId; }
        private uint BindPeerOrigin(Peer peer) { return peer.originBinding = 81; }
        private static bool IsFinite(float number) { return !float.IsNaN(number) && !float.IsInfinity(number); }
        private void LogBoth(string message) { }
        private void MarkFrameEvent(string message) { }
        private void TickBlankRequests() { }
        private static double ProfileSeconds(long ticks) { return (double)ticks / Stopwatch.Frequency; }
        private void PerfDeferredWork(double duration, string source) { }
        private void PerfBusinessApplied(float time, string source) { }
        private BlankEffectProfiles.BlankEffectSpec ReadBlankCapability(byte[] packet, int slot) { return null; }
        private void SendBlankAck(byte slot, uint transaction, byte state, byte reason, PeerHandle target)
        { requestAcks.Add(new BlankAckObservation { transaction = transaction, state = state }); }
        private void ExecuteHostBlank(PendingBlankReplay pending) { hostExecutions++; }
        private sealed class StateCoalescerStub { public void RemovePeer(PeerHandle peer) { } public void Clear() { } }
        private readonly StateCoalescerStub stateCoalescer = new StateCoalescerStub();
        private static void ExecuteBlankEffect(Vector2 center, float radius, float duration, bool silent,
            bool walls, bool objects, bool authoritative)
        {
            if (authoritative || !activeFixture.replayingBlank) throw new InvalidOperationException("Invalid replay endpoint mode.");
            activeFixture.effectCalls++;
        }
        private static void ExecuteBlankEffect(Vector2 center, float radius, float duration, bool silent,
            bool walls, bool objects, bool authoritative, object unused1, object unused2)
        {
            ExecuteBlankEffect(center, radius, duration, silent, walls, objects, authoritative);
        }
        private void ParseDeathRecords(byte[] packet) { deathsApplied.Add(DeathStreamWire.ReadStreamSeq(packet)); }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        { sent.Add(new SentPacket { packet = (byte[])packet.Clone(), target = target }); }
        private void SendTo(byte[] packet, PeerHandle target) { SendWorldPacket(packet, target); }
        private void PersistClientRecovery() { persisted++; }
        private bool FlushRecoveryWrites() { PersistClientRecovery(); return true; }
        private bool IsCoopDown(int slot) { return false; }
        private void ClearCompanionPetSlot(int slot) { }
        private void ClearPlayerBurnBurstSlot(int slot) { }
        private void ClearPlayerCosmicSlot(int slot) { }
        private void ClearCompatPersistentVisualSlot(int slot) { }
        private void ClearCompatAttachedVfxSlot(int slot) { }
        private void ClearCompatWorldPointVfxSlot(int slot) { }
        private void ClearPlayerBattleStandardSlot(int slot) { }
        private void ClearPlayerRageFaceSlot(int slot) { }
        private void ClearPlayerJetpackSlot(int slot) { }
        private void ClearGunLightSlot(int slot) { }
        private void ClearTalkingGunSlot(int slot) { }
        private void ClearBlackHolePresentationSlot(int slot) { }
        private void ClearInstantSingleVisualSlot(int slot) { }
        private void ClearCompatProjectileImpactVfxSlot(int slot) { }
        private void ProtectForRecovery() { protectedCalls++; reconnectServices.Add("protect"); }
        private object gunSoulReset;
        private void BeginGunSoulWorldRecovery() { throw new NotSupportedException("Gun Soul recovery is outside the broadcast stream fixture."); }
        private void ResetRatMazeRecoveryBaseline() { reconnectServices.Add("rat-maze-baseline"); }
        private void ClearBossRevival() { reconnectServices.Add("boss"); }
        private void ClearAuthoredAudioPlayback() { }
        private void ClearClientInventoryPreparation() { }
        private void CancelLocalClone() { }
        private void ClearChestRevival() { reconnectServices.Add("chest"); }
        private void ClearCookieRevival() { reconnectServices.Add("cookie"); }
        private void SetCoopChestMode(bool enabled) { reconnectServices.Add("chest-mode"); }
        private void ClearHeroSacrifice() { reconnectServices.Add("hero"); }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private SteamBackendKind SelectedSteamBackendKind() { return selectedBackend; }
        private bool UseUdpTransport() { return activeTransportKind == TransportKind.Udp; }
        private static string MenuText(string english, string chinese) { return english; }
        private static string ConnectionText(PeerHandle peer) { return peer.value.ToString(); }
        private void PrepareClientRecovery(PeerHandle peer) { prepares++; }
        private void ClearPeerState() { peerClears++; peers.Clear(); remotePlayers.Clear(); }
        private void ResetLocalSessionState()
        {
            ClearEnemies();
            ClearPeerState();
            ClearManualPeer();
            hosting = sessionStarted = false;
            sessionEpoch = 0;
            hostFloorCounter = myFloor = 0;
        }
        private void SteamSessionTeardown(string reason) { }
        private void CaptureDrillParticipantPosition(Peer peer) { }
        private void DiscardHostHitQueue(Peer peer) { }
        private void DiscardHostEnvironmentQueue(Peer peer) { }
        private void ReleasePeerOrigin(Peer peer) { peer.originBinding = 0; }
        private void ReleasePeerPoseNamespace(Peer peer) { }
    }
}
