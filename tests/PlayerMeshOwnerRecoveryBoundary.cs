using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
#if MESH_OWNER_1089
    internal enum CoopRevivalKind : byte
    {
        Ordinary,
        FriendshipCookie,
        HeroSacrifice,
        Chest,
        ChestImmediate,
        Boss
    }
    internal static class VitalsEquipmentWire
    {
        internal sealed class Page { }
    }
#endif
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ClientRecoveryHandshake
        {
            public PlayerController player;
            public Guid nonce;
            public bool hostResume;
            public object journal;
        }
        private sealed class ClientJournalRestore
        { public bool completed, failed; public object journal; }
        private sealed class ClientInventoryPreparation { }
        private sealed class CoopLife
        {
            public Guid identity;
            public int deaths, revivedDeaths, reviveFloor, rescuer, anchorFloor;
            public bool downed, committedPublished;
            public float progress, ghostSpeed, episodeStart, episodeTicks, recoveryStart;
            public byte phase, reason, profile;
            public uint lifeRevision;
            public Vector2 anchor;
#if MESH_OWNER_1089
            public CoopRevivalKind revival;
#endif
        }
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores =
            new Dictionary<PlayerController, ClientJournalRestore>();
        private readonly Dictionary<PlayerController, ClientRecoveryCompletion> clientRecoveryCompletions =
            new Dictionary<PlayerController, ClientRecoveryCompletion>();
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private ClientRecoveryHandshake clientRecoveryHandshake;
        private ClientInventoryPreparation clientInventoryPreparation;
        private PlayerController recoveryProtectedPlayer, coopProtectedPlayer;
        private PlayerVitals localVitals = new PlayerVitals();
        private Guid connectionProcessId = Guid.NewGuid();
        private uint nextHitSequence, localRescueSequence, nextPlayerShotId, clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;
        private int nextDropId, coopProtectedPlayerId;
        private bool clientRecoveryRequired, clientRecoveryApplied, clientHostResumeRequired, clientHostResumeApplied;
        private bool clientRecoveryInventoryPrepared, recoverySavedPreventDamage, coopSavedPreventDamage, coopSavedCollisions;
        private bool localDowned, DebugModeEnabled, DebugGodModeSelected, suppressWipeDeathAnimation;
        private bool settlementPending, settlementFinalized, hostFloorLoading, hostContinuationPending;
        private object clientHostCheckpoint, pendingClientJournal;
        private Color coopSavedColor;
        private byte localLifePhase;
        private float localRecoveryStart, vitalsSendTimer, localGhostSpeed, recoveryHandshakeRejectTimer;
        private Vector2 localDownAnchor;
        private string recoveryHandshakeRejectReason;
        private const byte LifeReasonFloorLoad = 1, LifePhaseAlive = 0, LifePhaseRecovering = 1;
        private static void RequireRecovery(bool condition, string message) { Require(condition, message); }
        private bool ClientRecoveryHandshakeCurrent(ClientRecoveryHandshake handshake)
        { return handshake != null && ReferenceEquals(handshake, clientRecoveryHandshake) && handshake.player != null; }
        private bool ClientRecoveryHandshakeMatches(byte[] packet, PeerHandle source)
        { return source.Equals(manualPeer) && clientRecoveryHandshake != null && ReadParticipantId(packet, RecoveryHandshakeNonceOffset) == clientRecoveryHandshake.nonce; }
        private void CompleteClientRecoveryHandshake(byte[] packet, PeerHandle source)
        {
            ClientRecoveryCompletion completion = CaptureClientRecoveryCompletion(packet);
            PublishClientRecoveryCompletion(completion);
        }
        private static PlayerVitals ReadVitalsCoreRecord(byte[] packet, int offset) { return null; }
        private static void WriteVitalsCoreRecord(byte[] packet, int offset, int slot, PlayerVitals vitals)
        { throw new InvalidOperationException("Nonempty vitals are outside the mesh watermark fixture."); }
        private void ReplayRecentDeathDescriptors() { }
        private void BeginDrillRoomReplay(Peer peer) { }
        private void ClearClientInventoryPreparation() { clientInventoryPreparation = null; }
#if MESH_OWNER_1089
        private byte[] pendingRecoveryHandshakePacket;
        private PeerHandle pendingRecoveryHandshakePeer;
        private void SendHeartStorageFull() { }
        private void ReplayMeduziCorpseTerminals(PeerHandle handle) { }
#endif

        private byte[] MeshRecoveryAck(Peer peer)
        {
            byte[] request = BuildRecoveryHandshake(1, (byte)peer.assignedSlot, sessionEpoch, hostFloorCounter, peer.processIdentity);
            sent.Clear();
            HandleRecoveryHandshake(request, peer.handle);
            Require(sent.Count == 1 && sent[0].data[4] == MsgRecoveryHandshake && sent[0].data[6] == 2,
                "Actual host recovery handshake did not emit ACK.");
            return sent[0].data;
        }

        private void RestoreMeshWatermark(byte[] ack, Peer peer)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            participantId = peer.participantId;
            connectionProcessId = peer.processIdentity;
            clientHostResumeRequired = clientHostResumeApplied = true;
            clientRecoveryHandshake = new ClientRecoveryHandshake { player = player, hostResume = true,
                nonce = ReadParticipantId(ack, RecoveryHandshakeNonceOffset) };
            coopLives[mySlot] = new CoopLife { identity = participantId };
            recoveryProtectedPlayer = player;
            HandleRecoveryHandshake(ack, manualPeer);
            Require(clientRecoveryHandshake == null && clientRecoveryCompletedEpoch == sessionEpoch,
                "Actual recovery publication did not complete.");
        }
    }
}
