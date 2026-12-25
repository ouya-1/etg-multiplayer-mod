using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;

namespace UnityEngine
{
    static class Time { internal static float unscaledTime; }
    struct Vector3 { public static readonly Vector3 zero = new Vector3(); }
    static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
    struct Vector2
    {
        public float x, y;
        public Vector2(float left, float top) { x = left; y = top; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
    }
}

namespace EtgMultiplayer
{
    static class AccessTools
    {
        const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, Flags); }
        public static MethodInfo Method(Type type, string name, Type[] args = null) { return type.GetMethod(name, Flags); }
    }
    class Transform
    {
        public Transform parent;
        public int childCount, searches;
        public TeleporterController child;
        public T GetComponentInChildren<T>(bool inactive) where T : class { searches++; return child as T; }
    }
    class GameObject
    {
        public bool activeSelf;
        public void SetActive(bool value) { activeSelf = value; }
    }
    class TeleporterController
    {
        RoomHandler m_room;
        bool m_activated;
        public Transform transform = new Transform();
        public int activations;
        public bool dormant;
        public void Bind(RoomHandler room, bool active) { m_room = room; m_activated = active; }
        void Activate() { activations++; if (!dormant) m_activated = true; }
    }
    struct IntVector2 { public int x, y; }
    class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public class Area { public IntVector2 basePosition; }
        public Area area = new Area();
        public Transform hierarchyParent = new Transform();
        public bool IsSecretRoom, IsSealed, enemies, RevealedOnMap = true, forceTeleportersActive;
        public bool TeleportersActive { get { return forceTeleportersActive; } }
        public object OverrideTilemap;
        public int scans;
        public bool HasActiveEnemies(ActiveEnemyType type) { return enemies; }
        public List<T> GetComponentsInRoom<T>() { scans++; return null; }
    }
    class Minimap
    {
        public static Minimap Instance = new Minimap();
        public Dictionary<RoomHandler,GameObject> RoomToTeleportMap = new Dictionary<RoomHandler,GameObject>();
        public bool TemporarilyPreventMinimap;
        public int updates;
        public void RevealMinimapRoom(RoomHandler room, bool first, bool second, bool third) { room.RevealedOnMap = true; }
        void UpdateTeleporterIconForRoom(RoomHandler room) { updates++; }
    }
    class GameUIRoot { public static GameUIRoot Instance; public bool DisplayingConversationBar; }
    class PlayerController { public bool IsInCombat, PreventAllDamage; public PlayerController healthHaver { get { return this; } } }
    class GameManager
    {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController[] AllPlayers = { new PlayerController() };
        public PlayerController PrimaryPlayer { get { return AllPlayers[0]; } }
        public bool IsLoadingLevel;
        public GameManager Dungeon { get { return this; } }
        public GameManager data { get { return this; } }
    }
    static class SaveManager { internal enum SaveSlot { A, B, C, D } }
    class RecoveryPickupRefs
    {
        static readonly RecoveryPickupRefs stock = new RecoveryPickupRefs();
        public static RecoveryPickupRefs WriteHeader(BinaryWriter writer) { return stock; }
        public static RecoveryPickupRefs ReadHeader(BinaryReader reader) { return stock; }
        public string WriteText(string text) { return text; }
        public int WriteId(int id, int kind) { return id; }
        public int ReadId(int id, int kind) { return id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        internal const int MaxPeers = WireProtocol.MaxPeers;
        static readonly Guid Identity = new Guid("12345678-4321-8765-1020-304050607080");
        static readonly Guid HostId = new Guid("34567891-2345-6789-0000-000000000002");
        static readonly Guid ProcessId = new Guid("34567891-2345-6789-0000-000000000003");
        internal sealed class FloorDescriptor { public uint epoch = 4; public int generation = 3; public byte cloneSlot; }
        internal sealed class Peer
        {
            public Guid participantId = Identity, processIdentity = ProcessId;
            public int assignedSlot = 1;
            public float lastRx;
            public bool checkpointDeflate;
            public bool recoveryRequired;
            public PeerHandle handle = new PeerHandle { id = 2 };
        }
        sealed class Barrier : CheckpointTransferFlow.HostBarrier { internal override int PlayerCount { get { return 1; } } }
        internal class CheckpointTransferAccess
        {
            internal const int PlayerLimit = MaxCheckpointPlayerBytes, RestoreLimit = MaxRecoveryBytes;
            internal PeerHandle Endpoint = new PeerHandle { id = 2 };
            internal bool Enabled = true, Started = true, Hosting, IsClient, Steam, ContinuationPending, ResumeRequired, RecoveryRequired, RecoveryBlocked;
            internal int Floor = 2, clones, restored, sent, passes, suppressed, rejectAt = -1, observed;
            internal byte Slot = 1;
            internal uint Epoch = 4;
            internal Guid Identity = HostId, Process = ProcessId, HostIdentity = HostId;
            internal ClientCheckpointBarrier Client;
            internal CheckpointTransferFlow.HostBarrier Host;
            internal Peer HostPeer = new Peer();
            internal float Now;
            internal IPeerCongestionProbe CongestionProbe;
            internal Action<byte[]> inspect;
            internal SendResult result = SendResult.Sent;
            internal SendResult TrySend(byte[] packet, PeerHandle handle)
            {
                if (inspect != null) inspect(packet);
                observed += packet[5] + packet[packet.Length - 1];
                return sent++ == rejectAt ? SendResult.NotConnected : result;
            }
            internal void Send(byte[] packet, PeerHandle handle) { TrySend(packet, handle); }
            internal bool TryGetPeer(PeerHandle handle, out Peer peer)
            {
                if (Host != null)
                    foreach (Peer current in Host.roster.Values)
                        if (current.handle.Equals(handle)) { peer = current; return true; }
                peer = HostPeer; return handle.Equals(Endpoint);
            }
            internal bool IsSteam(PeerHandle handle) { return Steam; }
            internal void CountPass() { passes++; }
            internal void CountSuppressed() { suppressed++; }
            internal void RestoreChunk(byte[] packet) { restored++; }
            internal bool WasReleased(Guid id) { return false; }
            internal void ClearRescueTarget() { }
            internal void BeginClone(int floor, byte slot) { clones = slot; }
            internal void Protect() { }
            internal void Unprotect() { }
            internal bool AcceptUpload(CheckpointTransferFlow.HostBarrier host, Peer peer, uint epoch, int floor, byte[] bytes) { return true; }
            internal void RememberRelease(ClientCheckpointBarrier barrier) { }
            internal void ReleaseHost() { Host = null; }
            internal void DiscardPending() { }
            internal bool ClonePending, LocalPlayerReady = true, PendingTransactions, PickupInFlight, AllLocalGrantsCompleted = true, LoadBypass;
            internal bool AllPickupsAcknowledged(Dictionary<Guid,Peer> roster) { return true; }
            internal float Timeout(Peer peer) { return 20; }
            internal void CaptureHost(CheckpointTransferFlow.HostBarrier host) { throw new NotSupportedException(); }
            internal CheckpointSender CaptureClient(ClientCheckpointBarrier client) { throw new NotSupportedException(); }
            internal void StageHost(CheckpointTransferFlow.HostBarrier host) { throw new NotSupportedException(); }
            internal void LoadNative(CheckpointTransferFlow.HostBarrier host) { throw new NotSupportedException(); }
            internal void FinishCapture() { }
            internal void ClientError(string message) { throw new Exception(message); }
            internal void HostError(string message) { throw new Exception(message); }
        }

        bool sessionStarted = true, IsClient = true, hosting, profileEnabled, gunSoulWorldRecovering, ClientRecoveryBlocked;
        object gunSoulReset;
        readonly Dictionary<int,NetworkRoom> networkRooms = new Dictionary<int,NetworkRoom>();
        readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        readonly Stopwatch profileClock = Stopwatch.StartNew();
        sealed class Log { public bool TryLogTeleporterReconcile() { return true; } }
        readonly Log networkRoomLedger = new Log();
        static bool IsPermanentSecretRoom(RoomHandler room) { return room.IsSecretRoom; }
        static void LogBoth(string text) { }
        sealed class NpcShopBelloState { }
        sealed class NpcShopRuntime { public object shop = new object(); public bool started; public NpcShopState pending, initial; }
        sealed class NpcShopRecoveryState { public NpcShopRecovery npcShopRestored; }
        readonly NpcShopRecoveryState npcShopRecoveryState = new NpcShopRecoveryState();
        readonly Dictionary<int,NpcShopRuntime> npcShopRuntimes = new Dictionary<int,NpcShopRuntime>();
        void RefreshNpcShopDungeon() { }
        NpcShopPersonal CaptureNpcShopPersonal(PlayerController player) { return null; }
        NpcShopState CaptureNpcShopState(NpcShopRuntime runtime) { return runtime.initial; }

        enum PlayableCharacters { Pilot }
        enum ChallengeModeType { None }
        class PlayerStats { public enum StatType { Damage } }
        class StatModifier { public enum ModifyMethod { Add } public PlayerStats.StatType statToBoost; public ModifyMethod modifyType; public float amount; public bool isMeatBunBuff; }
        const int PickupStateMinimum = 1, MaxPickupStateBytes = 1024;
        class PickupState { public byte kind; public int pickupId; public List<object> extra; }
        class RecoveryEquipment { public PickupState state; public List<int> mergedGuns = new List<int>(); }
        static byte[] EncodeRecoveryPickupState(PickupState value, RecoveryPickupRefs refs) { throw new NotSupportedException(); }
        static PickupState DecodeRecoveryPickupState(byte[] value, RecoveryPickupRefs refs) { throw new NotSupportedException(); }
        static bool IsFinite(float value) { return float.IsFinite(value); }
        class CrestRecoverySnapshot { } class VitalsEquipmentWire { public class Page { } } class NpcContribution { }
        class NpcJailRecovery { } class NpcOxProgress { } class GunSoulRecovery { } class NpcGunslingTask { } class NpcWinchesterGame { }
        const int WorldEnvelopeSize = 36, PickupSpawnLength = 32;
        static PlayerVitals ReadRecoveryVitals(byte[] data, int offset, RecoveryPickupRefs refs) { return new PlayerVitals { sequence = BitConverter.ToUInt32(data, offset + 4) }; }
        static string ReadRecoveryEquipmentText(BinaryReader reader, RecoveryInventory inventory, RecoveryPickupRefs refs) { return reader.ReadString(); }
        static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> list, RecoveryPickupRefs refs) { }
        static Action nestedEncode;
        static void WriteNpcTradeJournal(BinaryWriter writer, byte[] data, RecoveryPickupRefs refs)
        {
            if (nestedEncode != null) nestedEncode();
            writer.Write(data.Length); writer.Write(data);
        }
        static void WriteNpcJailRecovery(BinaryWriter writer, NpcJailRecovery jail) { }
        static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> tasks, RecoveryPickupRefs refs) { }
        static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress progress) { }
        static void WriteGunSoulRecovery(BinaryWriter writer, GunSoulRecovery soul, RecoveryPickupRefs refs) { }
        static void WriteNpcShopRecovery(BinaryWriter writer, NpcShopRecovery shop, RecoveryPickupRefs refs) { }
        static void WriteNpcWinchesterGames(BinaryWriter writer, List<NpcWinchesterGame> games, RecoveryPickupRefs refs) { }
        static void WriteCrestRecovery(BinaryWriter writer, CrestRecoverySnapshot crest) { }
        static List<NpcContribution> ReadNpcContributions(BinaryReader reader, RecoveryPickupRefs refs) { return new List<NpcContribution>(); }
        static byte[] ReadNpcTradeJournal(BinaryReader reader, RecoveryPickupRefs refs) { return reader.ReadBytes(reader.ReadInt32()); }
        static NpcJailRecovery ReadNpcJailRecovery(BinaryReader reader) { return null; }
        static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory, RecoveryPickupRefs refs) { return null; }
        static NpcOxProgress ReadNpcOxProgress(BinaryReader reader) { return null; }
        static GunSoulRecovery ReadGunSoulRecovery(BinaryReader reader, RecoveryPickupRefs refs) { return null; }
        static NpcShopRecovery ReadNpcShopRecovery(BinaryReader reader, RecoveryPickupRefs refs) { return null; }
        static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader reader, RecoveryInventory inventory, RecoveryPickupRefs refs) { return null; }
        static CrestRecoverySnapshot ReadCrestRecovery(BinaryReader reader) { return null; }
        class State { public bool applyingDamageCredit; public int sequence = 1, walletPersistAfterLocalChange; }
        readonly State activeEffectsState = new State(), localVitals = new State(), currencyState = new State();
        readonly ClientRecoveryProgressCore clientRecoveryProgress = new ClientRecoveryProgressCore();
        readonly Dictionary<string,byte[]> failedClientRecoveryWrites = new Dictionary<string,byte[]>();
        readonly List<int> pendingLocalDrops = new List<int>();
        bool recoveryRuntimeEnabled = true, applyingRecovery, npcWinchesterRewardAdvancing, clientRecoveryRequired, clientHostResumeRequired, clientRecoveryDirty, clientRecoveryReloadRequired;
        int npcShopPurchasing, myFloor = 2, lastFollowedFloor = 2, clientRecoveryWrites, captures;
        byte mySlot = 1;
        float sinceLastRx;
        Guid participantId = Identity;
        uint sessionEpoch = 4;
        FloorDescriptor currentFloorDescriptor = new FloorDescriptor(), clientLoadingFloor;
        string clientRecoveryPath = "client", recoveryError;
        byte[] lastClientJournalBytes;
        ClientRecoveryJournal availableClientJournal;
        ClientRecoveryJournal snapshot = new ClientRecoveryJournal { identity = Identity, host = HostId, slot = 1, epoch = 4, floor = 2,
            damageWire = ProcessId, damageGeneration = 1, incomeBranch = HostId, nextDrop = 1, address = "10.0.0.1:7",
            inventory = new RecoveryInventory { currency = 99 }, npcTransactions = new byte[4096], vitals = new PlayerVitals { sequence = 1, equipText = "12,45,101" } };
        static void ValidateClientJournal(ClientRecoveryJournal journal)
        {
            ClientJournalCodecPolicy.ValidateWorld(journal, MaxPeers);
            ClientJournalCodecPolicy.ValidateWatermarks(journal);
        }
        ClientRecoveryJournal CaptureClientJournal() { captures++; return snapshot; }
        bool CanCreateEnemyDummies() { return true; }
        Guid ParticipantForSlot(int slot) { return HostId; }
        readonly PeerHandle manualPeer = new PeerHandle { id = 5 };
        readonly HashSet<int> pickupOutcomes = new HashSet<int>();
        readonly List<int> acks = new List<int>();
        static byte[] BuildPacket(byte type, byte slot, Vector3 position)
        {
            byte[] packet = new byte[16]; packet[4] = type; return packet;
        }
        void SendRunPacket(byte[] packet, PeerHandle endpoint)
        {
            int id = BitConverter.ToInt32(packet, 8);
            Check(endpoint.Equals(manualPeer) && packet[4] == 0x55 && !pendingRecoveryPickupAcks.Contains(id)
                && !pickupOutcomes.Contains(id), "run ACK routing and retirement");
            acks.Add(id);
        }
        void ReportClientSaveFailure(string stage, Exception error) { recoveryError = stage; }
        bool QuarantineInvalidEscrows() { return false; }
        internal void ForwardPendingRecoveryHandshake(byte[] packet) { }

        const byte RecoveryKindNpcHost = 4;
        const ushort NpcHostJournalFormat = 2;
        static RecoveryFileWriter recoveryFileWriter;
        class HostCheckpointBarrier { public FloorDescriptor floor; }
        class HostCheckpoint
        {
            public uint epoch = 4;
            public FloorDescriptor floor = new FloorDescriptor();
            public List<ClientRecoveryJournal> players = new List<ClientRecoveryJournal> { new ClientRecoveryJournal() };
            public int layout;
        }
        readonly HostCheckpointHandoffCore<HostCheckpoint,object> checkpointHandoff = new HostCheckpointHandoffCore<HostCheckpoint,object>(delegate {}, delegate(HostCheckpoint checkpoint) { checkpoint.layout++; });
        HostCheckpointBarrier hostCheckpointBarrier;
        bool hasPendingFloorDifficulty, settlementFinalized;
        uint pendingFloorDiffEpoch, pendingFloorDiffGen;
        int hostFloorCounter = 3, hostCheckpointWrites, bufferedHostCheckpointVersion;
        string hostCheckpointPath;
        static void TickCheckpointBarrier() { }
        static void ClearPendingFloorDifficulty() { }
        static void TickHostContinuation() { }
        static void TickHostRestoreTransfers() { }
        static void TickClientHostContinuation(float dt) { }
        static void EndHostCheckpoint() { }
        static bool CheckpointLayoutReady(FloorDescriptor floor) { return true; }
        static string HostCheckpointSlotPath(SaveManager.SaveSlot slot, bool legacy) { return "host"; }
        static byte[] EncodeHostCheckpoint(HostCheckpoint checkpoint) { return BitConverter.GetBytes(checkpoint.layout); }
        void SetHostCheckpointError(string error) { checkpointHandoff.ReportError(error); }
    }
}
