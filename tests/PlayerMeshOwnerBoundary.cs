using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public partial class Object
    {
        public static Action<Object> destroyObserver;
        public int GetInstanceID() { return GetHashCode(); }
        static partial void ObserveDestroy(Object value)
        { if (destroyObserver != null) destroyObserver(value); }
    }
    public partial struct Vector2
    {
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public partial struct Vector3
    {
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public static partial class Time
    {
        public static float unscaledDeltaTime = 0.05f;
    }
}

public partial class PlayerController : UnityEngine.Object
{
    public HealthHaver healthHaver = new HealthHaver();
    public PlayerInventory inventory = new PlayerInventory();
    public UnityEngine.Object specRigidbody = new UnityEngine.Object();
    public UnityEngine.Object knockbackDoer, sprite, spriteAnimator, primaryHand, secondaryHand;
    public int DeathsThisRun;
    public bool ForceZeroHealthState;
}
public sealed class HealthHaver : UnityEngine.Object
{
    public bool PreventAllDamage = true;
    public float Armor;
    public float GetCurrentHealth() { return 6f; }
    public float GetMaxHealth() { return 6f; }
}
public sealed class PlayerInventory
{
    public UnityEngine.Object CurrentGun, CurrentSecondaryGun;
}
public class tk2dSprite : tk2dBaseSprite { }
public class ChainLightningModifier
{
    public Projectile projectile;
    public GameObject LinkVFXPrefab;
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int value) { id = value; }
        public bool IsValid { get { return id != 0; } }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const int MaxPeers = 3, WorldEnvelopeSize = WireProtocol.EnvelopeSize;
        private const float ProjectileSnapshotInterval = 0.05f;
        private bool IsClient, hosting, sessionStarted = true, ClientRecoveryBlocked, fixtureLocalVitals, perfP2Patched;
        private bool localGunSoulWaiting;
        private void CompleteGunSoulWorldRecovery() { }
        private bool GunSoulPeerWorldRecoveryReady(Peer peer) { return true; }
        private byte mySlot;
        private PeerHandle manualPeer = new PeerHandle(100);
        private int myFloor = 4, hostFloorCounter = 4;
        private Guid participantId = Guid.NewGuid(), wireSessionId = new Guid("dc6808d9-bb6d-4415-94e6-a773eb70c3fe");
        private uint sessionEpoch = 9, currentEnvelopeBinding, localBinding = 100;
        private long PerfP2MeshForgets, teammateShotsEnded, peerLeaveRequests, peerSeatsReleased;
        private Projectile fixturePrefab;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly List<Transmission> sent = new List<Transmission>();
        private sealed class Transmission { public byte[] data; public PeerHandle target; }
        private sealed partial class Peer
        {
            public PeerHandle handle;
            public int assignedSlot, lastDropOperation;
            public Guid participantId;
            public uint originBinding, highestPlayerMeshId, highestPlayerShotId, connectionGeneration = 1;
            public bool recoveryRequired, transportRecoveryPending;
            public object hostResumeSender;
        }
        private sealed class NetworkProjectile
        {
            public uint id, sequence;
            public int owner;
            public byte kind, module, variant;
            public ushort template, spriteId;
            public Vector3 position;
            public float lastPacket;
        }
        private sealed class PlayerShot
        {
            public PlayerShotOwnerLease ownerLease;
            public tk2dSprite visual;
            public AfterImageBoundary afterImage;
        }
        private sealed class AfterImageBoundary { public void Stop() { } }
        private struct OffsetBoundary { public void Reset() { } }
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly float[] lastCasingTime = new float[4];
        private readonly Vector2[] lastCasingPosition = new Vector2[4];
        private readonly OffsetBoundary[] playerShotSourceOffset = new OffsetBoundary[4];
        private static class PerfArms { public static bool Candidate(string name) { return false; } }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static ulong PlayerShotKey(int slot, uint id) { return ((ulong)slot << 32) | id; }
        private bool CanCreateEnemyDummies() { return true; }
        private bool LocalVitalsReady() { return fixtureLocalVitals; }
        private static tk2dBaseSprite PlayerShotSprite(Projectile projectile) { return projectile == null ? null : projectile.sprite; }
        private Projectile ResolveProjectilePrefab(NetworkProjectile description, object unused) { return fixturePrefab; }
        private NetworkProjectile DescribePlayerShot(Projectile projectile) { return new NetworkProjectile { kind = 1, template = 38 }; }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private int CountAssigned() { return peers.Count; }
        private void ApplyPlayerMeshVisual(RemotePlayerMesh remote)
        { remote.renderer = new MeshRenderer(); remote.material = new Material(); remote.mesh = new Mesh(); }
        private tk2dBaseSprite ResolvePlayerMeshSprite(PlayerMeshFrame frame) { return fixturePrefab.sprite; }
        private Peer FindPeerBySlot(int slot)
        { foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer; return null; }
        private void SendTo(byte[] packet, PeerHandle handle)
        { sent.Add(new Transmission { data = (byte[])packet.Clone(), target = handle }); }
        private void SendWorldPacket(byte[] packet, PeerHandle handle)
        { SendTo(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, (ushort)(IsClient ? myFloor : hostFloorCounter), sessionEpoch, wireSessionId, localBinding), handle); }
        private void BroadcastWorldPacket(byte[] packet)
        { foreach (Peer peer in peers.Values) SendWorldPacket(packet, peer.handle); }
        private void LogBoth(string text) { }
        private void PerfP2ForgetTrailSprites(Projectile projectile) { }
        private void ClearPlayerShotState()
        { playerShotOwners.Clear(); teammateShots.Clear(); endedTeammateShots.Clear(); ClearPlayerMeshState(); }
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason) { }
        private sealed class HitHistory { public bool hasHighest; public uint highest; }
        private readonly Dictionary<Peer, HitHistory> hitHistories = new Dictionary<Peer, HitHistory>();
        private readonly Dictionary<int, Guid> statsSlotOwners = new Dictionary<int, Guid>();
        private readonly Dictionary<Guid, uint> statsLastSentRevision = new Dictionary<Guid, uint>();
        private readonly Dictionary<int, int> statsTable = new Dictionary<int, int>(), curseBySlot = new Dictionary<int, int>();
        private readonly Dictionary<int, uint> rescueSequences = new Dictionary<int, uint>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>(), finalReadyVitals = new Dictionary<int, PlayerVitals>();
        private sealed class PickupOutcome
        {
            public readonly HashSet<Guid> acknowledged = new HashSet<Guid>();
#if MESH_OWNER_1089
            public readonly HashSet<Guid> beneficiaries = new HashSet<Guid>();
#endif
        }
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
#if MESH_OWNER_1089
        private sealed partial class Peer
        {
            public bool playerShotShell, stablePoof, checkpointDeflate, hasChestFriendship, hasBankBag;
        }
        private sealed class HybridTransportBoundary { public void ForgetPeer(PeerHandle handle) { } }
        private HybridTransportBoundary hybridHostTransport;
        private readonly Dictionary<Projectile, int> firedShotSources = new Dictionary<Projectile, int>();
        private readonly Dictionary<int, object> vitalsEquipment = new Dictionary<int, object>();
        private readonly Dictionary<int, object> coopSignals = new Dictionary<int, object>();
        private bool pickupOutcomeCapacityBlocked;
        private static bool IsSteamPeerHandle(PeerHandle handle) { return false; }
        private bool MidRunJoinAllowedInCurrentScene() { return true; }
        private void NoteMidRunJoinAdmitted(int slot) { }
        private void DropDeferredPacketsFrom(PeerHandle handle) { }
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void ClearRemotePlayers() { }
        private void ResetMidRunJoinState() { }
        private void ClearCompanionPetSlot(int slot) { }
        private void ClearPlayerBurnBurstSlot(int slot) { }
        private void ClearPlayerCosmicSlot(int slot) { }
        private void ClearCompatPersistentVisualSlot(int slot) { }
        private void ClearPlayerBattleStandardSlot(int slot) { }
        private void ClearPlayerRageFaceSlot(int slot) { }
        private void ClearPlayerJetpackSlot(int slot) { }
        private void ClearGunLightSlot(int slot) { }
        private void ClearTalkingGunSlot(int slot) { }
        private void ClearBlackHolePresentationSlot(int slot) { }
        private void ClearInstantSingleVisualSlot(int slot) { }
        private void ClearCompatProjectileImpactVfxSlot(int slot) { }
        private void RetireActiveItemAnswersForRebind(int slot, Guid incarnation) { }
        private void ResetHeartStorageSlot(int slot) { }
        private CoopLife GetCoopLife(int slot)
        {
            CoopLife life;
            if (!coopLives.TryGetValue(slot, out life)) coopLives[slot] = life = new CoopLife();
            return life;
        }
#endif
        private void ReleaseSteamParticipant(Guid identity) { }
        private void InvalidatePingSlot(int slot) { }
        private bool localCloneWaiting;
        private void RepublishLocalDoctorPresentation() { }
        private void ReplayDoctorPresentation(Peer peer) { }

        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope, MsgPlayerState = 0x01;
        private const byte MsgGoopChunk = 0x4E, MsgGoopBaselineBegin = 0x4D, MsgGoopBaselineEnd = 0x4F;
        private const byte MsgEnemyDeath = 0x1A, MsgEnemyRemove = 0x11, MsgGoopOps = 0x48, MsgPlayerViewport = 0x7B;
        private long envelopeRejects, envelopeSessionRejects, wireSessionRejects, envelopeFloorRejects;
        private long envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver;
        private long envDeathEpochRejectsEver, envRemoveEpochRejectsEver, envSessionGoopOpRejects;
        private long envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver;
        private long envFloorRejectsChunk, envChunkFloorRejectsEver, envBeginFloorRejectsEver, envEndFloorRejectsEver;
        private long envFloorGoopOpRejects, envSrcMismatch, envSrcMismatchChunk, envChunkToDispatch;
        private enum FloorPacketTraceGate { Epoch, Wire, Floor, PoseRoute, Source, Dispatch }
        private void ProfileInvalidPacket(byte type) { }
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        private void ViewportGateRejected(string name, string detail) { }
        private void ApplyEnvelopedRemotePose(byte[] packet, PeerHandle source, WireEnvelope envelope)
        { throw new InvalidOperationException("Pose is outside this fixture."); }
        private void HandleClientWorldPacket(byte[] packet, PeerHandle source)
        { RelayPlayerMeshPacket(packet, source, packet[4] == MsgPlayerMeshEnds); }
        private void HandleWorldPacket(byte[] packet, PeerHandle source)
        {
            if (packet[4] == MsgPlayerMesh) ReceiveMesh(packet);
            else if (packet[4] == MsgPlayerMeshEnds) ReceiveMeshEnd(packet);
            else throw new InvalidOperationException("Unexpected fixture dispatch.");
        }
        private bool ReceiveMesh(byte[] packet)
        {
#if MESH_OWNER_1089
            PlayerShotOwnerLease lease;
            return HandlePlayerMesh(packet, out lease);
#else
            return HandlePlayerMesh(packet);
#endif
        }
        private bool ReceiveMeshEnd(byte[] packet)
        {
#if MESH_OWNER_1089
            PlayerShotOwnerLease lease;
            return HandlePlayerMeshEnds(packet, out lease);
#else
            HandlePlayerMeshEnds(packet);
            return true;
#endif
        }
    }
}
