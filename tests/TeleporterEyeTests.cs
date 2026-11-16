using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public enum SendResult { Sent, BufferConsumed, WouldBlock }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = 255, EnvironmentChest = 5;
        private const float PeerTimeout = 8f;
        private bool sessionStarted = true, hosting = true, IsClient, recoveryRuntimeEnabled = true;
        private bool hostContinuationPending, clientHostResumeRequired;
        private bool localCloneWaiting, localGunSoulWaiting;
        private bool gunSoulWorldRecovering;
        private uint gunSoulCompletedSequence, gunSoulWorldOnlineStartSequence;
        private bool GunSoulPeerWorldRecoveryReady(Peer peer) { return true; }
        private void CompleteGunSoulPeerWorldRecovery(Peer peer) { }
        private sealed class GunSoulRecovery { public bool waiting; public uint personalSequence; }
        private void RestoreNpcOxSources(object saved) { }
        private void RestoreGunSoulPersonalSequence(uint sequence) { }
        private void QueueGunSoulRecoveryWorld(GunSoulRecovery saved, int floor, PlayerController player) { }
        private GunSoulRecovery CaptureGunSoulRecovery(PlayerController player, uint sequence) { return new GunSoulRecovery(); }
        private uint CaptureGunSoulPersonalSequence() { return 0; }
        private object CaptureNpcOxProgress() { return null; }
        private object CaptureNpcWinchesterGames(PlayerController player) { return null; }
        private object hostCheckpointBarrier, clientCheckpointBarrier;
        private int hostFloorCounter = 1, manualPeer = 1, myFloor = 1;
        private uint sessionEpoch = 42;
        private byte mySlot = 1;
        private Guid participantId = Guid.NewGuid();
        private sealed class Peer
        {
            public int assignedSlot = 1, loadedFloor = 1, handle = 1;
            public Guid participantId = Guid.NewGuid();
            public Guid drillRoomRecoveryAttempt;
            public Guid admissionAttempt;
            public bool recoveryRequired, drillRoomReplayStarted;
            public float lastRx, drillRoomRetryAt;
            public int drillRoomReplayCursor, drillRoomAcknowledgedCursor;
            public uint drillRoomReplayCut;
        }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<byte[]> sent = new List<byte[]>(), acknowledgements = new List<byte[]>();
        private readonly List<int> pathfinderCallsAtAcknowledgement = new List<int>();
        private readonly List<IntVector2> pathfinderOriginsAtAcknowledgement = new List<IntVector2>();
        private SendResult nextSend = SendResult.Sent;
        private int participantApplications;
        private SendResult TrySendWorldPacketToPeer(byte[] packet, int peer)
        { if (nextSend != SendResult.WouldBlock) sent.Add(packet); return nextSend; }
        private void SendWorldPacket(byte[] packet, int peer)
        {
            acknowledgements.Add(packet);
            pathfinderCallsAtAcknowledgement.Add(Pathfinder.Instance.calls);
            pathfinderOriginsAtAcknowledgement.Add(Pathfinder.Instance.origin);
        }
        private static int NetworkRoomKey(IntVector2 point) { return (point.x << 16) ^ point.y; }
        private static int EnvironmentId(byte kind, Chest chest) { return chest.id; }
        private void ApplyDrillParticipant(DrillRoomEvent value, DrillTransitionContext context) { participantApplications++; }
        private void RestoreNpcOxItems(ClientJournalRestore restore) { }
        private void RestoreNpcJailRecovery(ClientJournalRestore restore) { }
        private sealed class NpcShopRecovery { }
        private NpcShopRecovery CaptureNpcShopRecovery(PlayerController player) { return null; }
        private void RestoreNpcShopRecovery(ClientJournalRestore restore)
        { if (restore.snapshot.shop != null) throw new NotSupportedException("No shop state in teleporter fixture"); }
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid();
        private readonly Guid hostIdentity = Guid.NewGuid();
        private bool settlementFinalized, localDowned, clientRecoveryRequired;
        private uint nextHitSequence;
        private int nextDropId;
        private ClientRecoveryJournal pendingClientJournal, lastPersistedJournal;
        private int persistenceCalls;
        private int journalCaptureCalls, journalCurrentCalls, journalRenewCalls;
        private ClientJournalRestore capturedJournalRestore;
        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore) { journalCurrentCalls++; return true; }
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { return false; }
        private void RenewClientJournalRestore(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { journalRenewCalls++; }
        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal, PlayerController player)
        {
            Check(pendingTeleporterJournalPosition == null, "new transaction clears deferred position before capture endpoint");
            journalCaptureCalls++;
            capturedJournalRestore = new ClientJournalRestore { player = player, data = GameManager.Instance.Dungeon.data,
                epoch = sessionEpoch, floor = myFloor, journal = journal, snapshot = journal };
            return capturedJournalRestore;
        }
        private readonly List<Coroutine> recoveryRoutines = new List<Coroutine>();
        private sealed class WalletApplication
        {
            public Guid BranchId = Guid.NewGuid();
            public ulong InMemoryAppliedCommit;
            public long InMemoryAppliedEarned;
            public uint WalletRevision;
        }
        private sealed class RecoveryInventory { public int currency; }
        private sealed class PlayerVitals
        {
            public uint sequence = 1;
            public float health, maximum, armor;
            public byte flags;
        }
        private sealed class RecoveryDrop { public int operation; public byte[] packet; public bool rejected; }
        private sealed class PendingDrop { public byte[] packet; public bool rejected; }
        private sealed class NpcJailRecovery { }
        private sealed class NpcGunslingTask { }
        private sealed class ClientRecoveryJournal
        {
            public Guid identity, host, incomeBranch;
            public byte slot;
            public uint epoch, hitSequence;
            public uint? gunSoulWorldSequence;
            public int floor, nativeSaveSlot, nextDrop;
            public string address;
            public Vector2 position;
            public RecoveryInventory inventory;
            public NpcJailRecovery jail;
            public List<NpcGunslingTask> gunslingTasks = new List<NpcGunslingTask>();
            public NpcShopRecovery shop;
            public GunSoulRecovery gunSoul;
            public object ox, npcWinchesterGames;
            public readonly List<int> npcContributions = new List<int>(), grants = new List<int>();
            public object npcTransactions;
            public bool ended;
            public ulong incomeCommit;
            public long incomeCumulative;
            public PlayerVitals vitals;
            public readonly List<RecoveryDrop> drops = new List<RecoveryDrop>();
        }
        private sealed class ClientRecoveryCompletion { public ClientJournalRestore journalReceipt; public PlayerController player; public PlayerVitals after = new PlayerVitals(); }
        private readonly WalletApplication wallet = new WalletApplication();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly PlayerVitals localVitals = new PlayerVitals();
        private const int VitalsRecordSize = 16;
        private WalletApplication LocalWallet() { return wallet; }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? hostIdentity : participantId; }
        private string ConnectionText(int peer) { return "fixture-peer"; }
        private static void RequireRecovery(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private RecoveryInventory CaptureRecoveryInventory(PlayerController player) { return new RecoveryInventory { currency = player.carriedConsumables.Currency }; }
        private NpcJailRecovery CaptureNpcJailRecovery(PlayerController player) { return null; }
        private List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController player)
        { return new List<NpcGunslingTask>(); }
        private List<int> CaptureNpcContributions(RecoveryInventory inventory) { return new List<int>(); }
        private object CaptureLocalNpcTrades() { return null; }
        private void WriteVitalsRecord(byte[] record, int offset, byte slot, PlayerVitals vitals) { }
        private PlayerVitals ReadVitalsRecord(byte[] record, int offset) { return new PlayerVitals(); }
        private Coroutine StartCoroutine(IEnumerator routine)
        {
            Coroutine started = new Coroutine { routine = routine };
            routine.MoveNext(); recoveryRoutines.Add(started); return started;
        }
        private void PersistClientRecovery() { persistenceCalls++; lastPersistedJournal = CaptureClientJournal(); }
        private static int checks;
        private static void Check(bool success, string name)
        { checks++; if (!success) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }
        private static EtgMultiplayerPlugin Fresh(bool client, int width = 64, int height = 64)
        {
            Instance = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            GameManager.Instance = new GameManager();
            GameManager.Instance.Dungeon.data = new DungeonData(width, height);
            GameStatsManager.Instance = new GameStatsManager();
            Minimap.Instance = new Minimap(); Pathfinder.Instance = new Pathfinder();
            PickupObjectDatabase.drill = new PaydayDrillItem();
            StaticReferenceManager.AllChests.Clear(); UnityEngine.Object.Instances.Clear();
            Time.unscaledTime = 0f; DeadlyDeadlyGoopManager.resets = 0;
            return Instance;
        }
        private static DrillRoomEvent Eye(uint sequence, int horizontal = 180, int vertical = 90)
        { return new DrillRoomEvent { Operation = DrillRoomOperation.CreepyEye, Sequence = sequence,
            TargetX = horizontal, TargetY = vertical, Width = 24, Height = 24 }; }
        private static void Deliver(EtgMultiplayerPlugin client, byte[] packet)
        {
            Instance = client;
            Check(DrillRoomWire.Valid(packet, ProtocolRevision), "received event crosses real codec boundary");
            client.HandleDrillRoomEvent(packet);
        }
        private static byte[] Alter(byte[] packet, Action<byte[]> change)
        { byte[] result = (byte[])packet.Clone(); change(result); return result; }
        private static void Put(byte[] packet, int offset, int value)
        { Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4); }
        private static RoomHandler Room(int horizontal, int vertical, int width = 8, int height = 8)
        { return new RoomHandler(new CellArea(new IntVector2(horizontal, vertical), new IntVector2(width, height))); }

        private static void Codec()
        {
            byte[] packet = DrillRoomWire.Build(Eye(7), ProtocolRevision);
            DrillRoomEvent read = DrillRoomWire.Read(packet);
            Check(packet.Length == 80 && DrillRoomWire.Valid(packet, ProtocolRevision)
                && read.Operation == DrillRoomOperation.CreepyEye && read.Sequence == 7 && read.TargetX == 180
                && read.TargetY == 90 && read.Width == 24 && read.Height == 24 && read.ChestId == 0
                && read.Participant == Guid.Empty, "eye codec roundtrip has geometry without chest or participant");
            foreach (int offset in new[] { 0, 4, 5, 6, 7, 12, 16, 36, 40, 44, 48, 52, 53, 54, 55, 56, 72, 76 })
                Check(!DrillRoomWire.Valid(Alter(packet, bytes => bytes[offset] ^= 1), ProtocolRevision), "eye rejects malformed field at " + offset);
            foreach (int offset in new[] { 20, 24 })
                foreach (int value in new[] { -1, 32768 })
                    Check(!DrillRoomWire.Valid(Alter(packet, bytes => Put(bytes, offset, value)), ProtocolRevision), "eye rejects coordinate " + offset + "/" + value);
            foreach (int offset in new[] { 28, 32 })
                Check(!DrillRoomWire.Valid(Alter(packet, bytes => Put(bytes, offset, 23)), ProtocolRevision), "eye rejects nonnative dimensions " + offset);
            Check(!DrillRoomWire.Valid(Alter(packet, bytes => Put(bytes, 8, 0)), ProtocolRevision)
                && !DrillRoomWire.Valid(null, ProtocolRevision) && !DrillRoomWire.Valid(new byte[79], ProtocolRevision), "eye rejects zero sequence and bad length");
            byte[] ack = DrillRoomWire.BuildAcknowledgement(7, ProtocolRevision);
            Check(ack.Length == 12 && DrillRoomWire.Valid(ack, ProtocolRevision) && BitConverter.ToUInt32(ack, 8) == 7
                && !DrillRoomWire.Valid(Alter(ack, bytes => bytes[6] = 1), ProtocolRevision), "real cumulative ACK codec remains distinct");
            foreach (DrillRoomOperation operation in new[] { DrillRoomOperation.Duplicate, DrillRoomOperation.Fallback,
                DrillRoomOperation.Expand, DrillRoomOperation.Shrink, DrillRoomOperation.ChestState,
                DrillRoomOperation.ParticipantEnter, DrillRoomOperation.ParticipantReturn, DrillRoomOperation.ParticipantRestore })
            {
                DrillRoomEvent legacy = Eye(1); legacy.Operation = operation; legacy.ChestId = 41;
                legacy.Participant = Guid.NewGuid(); legacy.Width = 8; legacy.Height = 7;
                if (operation == DrillRoomOperation.ParticipantRestore) legacy.ParticipantState = DrillParticipantState.Entered;
                byte[] legacyPacket = DrillRoomWire.Build(legacy, ProtocolRevision);
                Check(DrillRoomWire.Valid(legacyPacket, ProtocolRevision)
                    && !DrillRoomWire.Valid(Alter(legacyPacket, bytes => Put(bytes, 36, 0)), ProtocolRevision), "legacy chest requirement retained " + operation);
            }
        }

        private static void NativeCreation()
        {
            Fresh(false);
            IEnumerator nativeWarp = new TeleporterPrototypeItem().FixtureEyeWarp(GameManager.Instance.PrimaryPlayer);
            Check(nativeWarp.MoveNext() && nativeWarp.Current is WaitForSeconds
                && ((WaitForSeconds)nativeWarp.Current).duration == 0.25f, "native item creates room before quarter second wait");
            Dungeon dungeon = GameManager.Instance.Dungeon;
            Check(Instance.drillRoomHistory.Count == 1 && Instance.drillRoomSentSequence == 1
                && Instance.drillRoomHistory[0].Operation == DrillRoomOperation.CreepyEye
                && Instance.drillRoomHistory[0].TargetX == 74 && Instance.drillRoomHistory[0].TargetY == 10,
                "real Harmony postfix registers native AddRuntimeRoom once");
            RoomHandler room = dungeon.data.rooms[0];
            Check(room.area.IsProceduralRoom && room.stamped == 576 && dungeon.data.Width == 98 && dungeon.data.Height == 64
                && dungeon.data[74, 10].parentRoom == room && dungeon.data[97, 33].type == CellType.FLOOR
                && dungeon.data.clearedCaches == 1 && DeadlyDeadlyGoopManager.resets == 1
                && UnityEngine.Object.Instances.Count == 1 && UnityEngine.Object.Instances[0].transform.position.x == 74,
                "full native factory writes geometry caches prefab placement and goop reset endpoints");
            Check(GameManager.Instance.PrimaryPlayer.warps == 0 && GameStatsManager.Instance.yellowChamber,
                "native item flag precedes warp without moving other seats");
            Check(!nativeWarp.MoveNext() && GameManager.Instance.PrimaryPlayer.warps == 1
                && GameManager.Instance.PrimaryPlayer.transform.position.x == 86 && GameManager.Instance.PrimaryPlayer.transform.position.y == 14
                && Pathfinder.Instance.calls == 1, "native item resumes with pathfinder and origin plus12 plus4 warp");
            Instance.CreateTeleporterEyeRoom();
            Check(Instance.drillRoomHistory.Count == 2 && dungeon.data.rooms.Count == 2
                && Instance.drillRoomHistory[1].TargetX == 108, "helper registers exactly once through same native hook");
            foreach (string role in new[] { "client", "offline", "nonhosting", "absent" })
            {
                EtgMultiplayerPlugin plugin = Fresh(role == "client");
                if (role == "offline") plugin.sessionStarted = false;
                if (role == "nonhosting") plugin.hosting = false;
                if (role == "absent") Instance = null;
                GameManager.Instance.Dungeon.AddRuntimeRoom(new IntVector2(24, 24), (GameObject)BraveResources.Load("Global Prefabs/CreepyEye_Room"));
                Check(plugin.drillRoomHistory.Count == 0 && GameManager.Instance.Dungeon.data.rooms.Count == 1,
                    "native construction has no authority publication for " + role);
            }
        }

        private static void CreationReplay()
        {
            EtgMultiplayerPlugin client = Fresh(true, 12, 14);
            Dungeon dungeon = GameManager.Instance.Dungeon;
            CellData retained = new CellData(new IntVector2(1, 1), CellType.FLOOR); dungeon.data.cellData[1][1] = retained;
            client.drillReplayCreation = Eye(1);
            CellData[][] resized = DrillResizeCells(dungeon.data.cellData, 12, 14, 46, 34);
            Check(resized.Length == 204 && resized[0].Length == 114 && ReferenceEquals(resized[1][1], retained), "eye resize covers authoritative origin without drill padding");
            client.drillReplayCreation = null;
            byte[] first = DrillRoomWire.Build(Eye(1), ProtocolRevision), second = DrillRoomWire.Build(Eye(2, 214, 10), ProtocolRevision);
            Deliver(client, second); client.TickDrillRooms();
            Check(dungeon.data.rooms.Count == 0 && client.acknowledgements.Count == 0, "out of order eye waits for preceding shared sequence");
            Deliver(client, first); client.TickDrillRooms();
            Check(dungeon.data.rooms.Count == 1 && dungeon.data.rooms[0].area.basePosition.x == 180
                && dungeon.data.rooms[0].area.basePosition.y == 90 && dungeon.data.Width == 204 && dungeon.data.Height == 114
                && ReferenceEquals(dungeon.data[1, 1], retained) && dungeon.data[203, 113].parentRoom == dungeon.data.rooms[0],
                "real Harmony applies host coordinates and preserves existing cells on smaller client grid");
            Check(client.drillRoomHistory.Count == 0 && client.drillClientRooms.Count == 0 && client.drillRoomAppliedSequence == 1
                && client.participantApplications == 0 && GameManager.Instance.PrimaryPlayer.warps == 0,
                "eye replay bypasses chest participant and local warp paths");
            Check(Pathfinder.Instance.calls == 1 && Pathfinder.Instance.origin.x == 180 && !client.drillReplayCreation.HasValue
                && client.acknowledgements.Count == 1 && BitConverter.ToUInt32(client.acknowledgements[0], 8) == 1
                && client.pathfinderCallsAtAcknowledgement[0] == 1
                && client.pathfinderOriginsAtAcknowledgement[0].x == 180 && client.pathfinderOriginsAtAcknowledgement[0].y == 90,
                "eye initialization completes before ACK and replay scope clears");
            client.TickDrillRooms();
            Check(dungeon.data.rooms.Count == 2 && client.drillRoomAppliedSequence == 2 && dungeon.data.Height == 114,
                "next ordered creation preserves taller prior allocation");
            Check(client.acknowledgements.Count == 2 && BitConverter.ToUInt32(client.acknowledgements[1], 8) == 2
                && client.pathfinderCallsAtAcknowledgement[1] == 2
                && client.pathfinderOriginsAtAcknowledgement[1].x == 214 && client.pathfinderOriginsAtAcknowledgement[1].y == 10,
                "second eye ACK observes its own initialization rather than prior room initialization");
            Deliver(client, first); Deliver(client, second); client.TickDrillRooms();
            Check(dungeon.data.rooms.Count == 2 && UnityEngine.Object.Instances.Count == 2
                && BitConverter.ToUInt32(client.acknowledgements.Last(), 8) == 2,
                "retried applied packets reACK cumulative sequence without duplicate prefab");
        }

        private static void DeliveryAndLegacy()
        {
            ConstructorInfo vector = typeof(IntVector2).GetConstructor(new[] { typeof(int), typeof(int) });
            foreach (MethodInfo factory in new[] { AccessTools.Method(typeof(Dungeon), "RuntimeDuplicateChunk"),
                AccessTools.Method(typeof(Dungeon), "AddRuntimeRoom", new[] { typeof(PrototypeDungeonRoom),
                    typeof(Action<RoomHandler>), typeof(DungeonData.LightGenerationStyle) }) })
            {
                List<CodeInstruction> transformed = DrillRuntimeRoomTranspiler(new[] {
                    new CodeInstruction(OpCodes.Call, vector), new CodeInstruction(OpCodes.Call, vector),
                    new CodeInstruction(OpCodes.Newobj, vector) }, factory).ToList();
                int originIndex = factory.Name == "RuntimeDuplicateChunk" ? 0 : 1;
                Check(Equals(transformed[originIndex].operand, AccessTools.Method(typeof(EtgMultiplayerPlugin), "DrillInitializeDestination"))
                    && Equals(transformed[1 - originIndex].operand, vector) && Equals(transformed[2].operand, vector),
                    "legacy transpiler retains original origin versus dimension selection " + factory.Name);
            }
            EtgMultiplayerPlugin host = Fresh(false);
            host.CreateTeleporterEyeRoom();
            DrillRoomEvent historic = Eye(2, 120, 10); historic.Operation = DrillRoomOperation.ParticipantEnter;
            historic.ChestId = 41; historic.Participant = Guid.NewGuid(); historic.Slot = 1;
            host.drillRoomHistory.Add(historic); host.drillRoomSentSequence = 2;
            Peer peer = new Peer(); host.peers.Add(1, peer); host.BeginDrillRoomReplay(peer);
            host.nextSend = SendResult.WouldBlock; host.TickDrillRooms();
            Check(peer.drillRoomReplayCursor == 0, "refused transport send keeps history cursor");
            host.nextSend = SendResult.Sent; host.TickDrillRooms();
            Check(host.sent.Count == 2 && DrillRoomWire.Read(host.sent[0]).Operation == DrillRoomOperation.CreepyEye
                && DrillRoomWire.Read(host.sent[1]).Operation == DrillRoomOperation.ChestState,
                "replay cut preserves eye creation and suppresses only old participant action");
            host.TickDrillRooms(); Check(host.sent.Count == 2, "history waits for retry deadline before retransmit");
            Time.unscaledTime = 0.36f; host.TickDrillRooms();
            Check(host.sent.Count == 4 && peer.drillRoomAcknowledgedCursor == 0, "lost ACK retries ordered history");
            host.HandleDrillRoomAcknowledgement(DrillRoomWire.BuildAcknowledgement(3, ProtocolRevision), peer);
            Check(peer.drillRoomAcknowledgedCursor == 0, "ACK beyond published history cannot retire events");
            host.HandleDrillRoomAcknowledgement(DrillRoomWire.BuildAcknowledgement(2, ProtocolRevision), peer);
            Time.unscaledTime = 1f; host.TickDrillRooms();
            Check(peer.drillRoomAcknowledgedCursor == 2 && host.sent.Count == 4, "cumulative ACK stops retransmission");

            foreach (DrillRoomOperation creation in new[] { DrillRoomOperation.Duplicate, DrillRoomOperation.Fallback })
            {
                EtgMultiplayerPlugin client = Fresh(true);
                RoomHandler source = Room(2, 2); GameManager.Instance.Dungeon.data.rooms.Add(source);
                Chest chest = new Chest { id = 41, name = "Chest", IsLocked = true }; StaticReferenceManager.AllChests.Add(chest);
                DrillRoomEvent legacy = Eye(1, 130, 20); legacy.Operation = creation; legacy.SourceX = 2; legacy.SourceY = 2;
                legacy.ChestId = 41; legacy.Width = creation == DrillRoomOperation.Fallback ? 8 : 11; legacy.Height = 7;
                legacy.ChestFlags = DrillChestFlags.TargetParent | DrillChestFlags.TargetRegistered | DrillChestFlags.Locked;
                Deliver(client, DrillRoomWire.Build(legacy, ProtocolRevision)); client.TickDrillRooms();
                Check(client.drillClientRooms.Count == 1 && GameManager.Instance.Dungeon.legacyCreates == 1
                    && GameManager.Instance.Dungeon.data.Width == 130 + legacy.Width + (creation == DrillRoomOperation.Duplicate ? 16 : 6)
                    && client.drillRoomAppliedSequence == 1, "legacy consumer and padding remain intact " + creation);
                DrillTransitionContext context = client.drillClientRooms.Values.First();
                Check(context.Target.IsRegistered(chest) && chest.transform.parent == context.Target.hierarchyParent
                    && context.Target.CompletelyPreventLeaving, "legacy chest binding stays exclusive " + creation);
                legacy.Sequence = 2; legacy.Operation = DrillRoomOperation.Expand;
                Deliver(client, DrillRoomWire.Build(legacy, ProtocolRevision)); client.TickDrillRooms();
                legacy.Sequence = 3; legacy.Operation = DrillRoomOperation.Shrink;
                Deliver(client, DrillRoomWire.Build(legacy, ProtocolRevision)); client.TickDrillRooms();
                legacy.Sequence = 4; legacy.Operation = DrillRoomOperation.ChestState;
                legacy.ChestFlags = DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered;
                Deliver(client, DrillRoomWire.Build(legacy, ProtocolRevision)); client.TickDrillRooms();
                Check(PickupObjectDatabase.drill.expands == 1 && PickupObjectDatabase.drill.shrinks == 1
                    && chest.unlocks == 1 && source.IsRegistered(chest) && context.Completed,
                    "legacy expand shrink and chest return apply through full product Tick " + creation);
                Deliver(client, DrillRoomWire.Build(Eye(5, 200, 10), ProtocolRevision)); client.TickDrillRooms();
                Check(client.drillRoomAppliedSequence == 5 && GameManager.Instance.Dungeon.data.rooms.Count == 3,
                    "eye shares sequence after legacy chest events " + creation);
                client.ClearDrillRooms();
                Check(client.drillRoomAppliedSequence == 0 && client.pendingDrillRoomEvents.Count == 0
                    && client.drillClientRooms.Count == 0 && !client.drillReplayCreation.HasValue,
                    "existing lifecycle clears mixed replay state " + creation);
            }
        }

        private static void NativeReturn()
        {
            foreach (bool inside in new[] { true, false })
                foreach (bool hierarchy in new[] { true, false })
                {
                    Fresh(true);
                    RoomHandler eyeRoom = Instance.CreateTeleporterEyeRoom();
                    CreepyEyeController eye = UnityEngine.Object.Instances[0].GetComponent<CreepyEyeController>();
                    eye.FixtureStart();
                    RoomHandler destination = Room(2, 2); destination.TeleportersActive = true;
                    TeleporterController teleporter = new TeleporterController();
                    tk2dBaseSprite sprite = new tk2dBaseSprite { WorldCenter = new Vector2(20f, 30f) };
                    teleporter.gameObject.Attach(sprite);
                    if (hierarchy) destination.hierarchyParent = teleporter.transform;
                    else { destination.hierarchyParent = null; destination.teleporters.Add(teleporter); }
                    Minimap.Instance.roomsContainingTeleporters.Add(Room(0, 0));
                    Minimap.Instance.roomsContainingTeleporters.Add(destination);
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    player.CurrentRoom = inside ? eyeRoom : destination;
                    eyeRoom.Enter(player); eyeRoom.Enter(player);
                    Check(eye.routines.Count == 1 && eye.routines[0].routine.Current is WaitForSeconds
                        && ((WaitForSeconds)eye.routines[0].routine.Current).duration == 15f && player.teleports == 0,
                        "real eye starts one fifteen second wait without early teleport " + inside + "/" + hierarchy);
                    Check(!eye.routines[0].routine.MoveNext() && player.teleports == (inside ? 1 : 0),
                        "real eye return only teleports local player still inside " + inside + "/" + hierarchy);
                    if (inside) Check(player.transform.position.x == 19f && player.transform.position.y == 30f && player.defaultVfx,
                        "real eye selects active native teleporter and subtracts sprite half width " + hierarchy);
                    eye.baseSprite = new tk2dSprite { extent = 8f }; eye.poopil = new tk2dSprite { extent = 1f }.transform;
                    eye.layers = new[] { new CreepyEyeLayer { xform = new tk2dSprite { extent = 3f }.transform },
                        new CreepyEyeLayer { xform = new tk2dSprite { extent = 2f }.transform } };
                    player.CenterPosition = eye.transform.position.XY() + new Vector2(3f, 0f); eye.FixtureLateUpdate();
                    Check(eye.poopil.localPosition.x > 0f && eye.poopil.GetComponent<tk2dSprite>().HeightOffGround == 1f
                        && eye.layers[0].sprite.depthUpdates == 1, "native eye local visual arithmetic runs with sprite endpoints");
                }
        }

        private static ClientRecoveryJournal Journal(Vector2 target)
        {
            return new ClientRecoveryJournal { identity = Instance.participantId, epoch = Instance.sessionEpoch,
                slot = Instance.mySlot, host = Instance.hostIdentity, floor = Instance.myFloor, position = target };
        }

        private static ClientJournalRestore PendingJournal(Vector2 target)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.transform.position = new Vector3(4f, 5f, 0f);
            ClientRecoveryJournal journal = Journal(target);
            Instance.pendingClientJournal = journal;
            Instance.clientRecoveryRequired = true;
            int capturesBefore = Instance.journalCaptureCalls;
            Instance.FixtureBeginJournalRestore(journal);
            Check(Instance.journalCaptureCalls == capturesBefore + 1 && !Instance.clientJournalRestoreActive,
                "actual new transaction entry reaches capture and releases active flag");
            ClientJournalRestore restore = Instance.capturedJournalRestore;
            Instance.FixtureRestorePosition(restore, player);
            Check(restore.positionPending && restore.positionBeforeRoomReplay == player.transform.position.XY()
                && Instance.pendingTeleporterJournalPosition == null && player.warps == 0,
                "actual position block records missing geometry without installing unfinished transaction");
            Instance.clientJournalRestores[player] = restore;
            Instance.FixtureCommitJournalRestore(restore);
            Check(restore.completed && ReferenceEquals(Instance.pendingTeleporterJournalPosition, restore),
                "actual success statements retain completed transaction for room replay");
            return restore;
        }

        private static Coroutine ExpectJournalWait()
        {
            Check(Instance.recoveryRoutines.Count == 1 && Instance.recoveryRoutines[0].routine.Current is WaitForSeconds
                && ((WaitForSeconds)Instance.recoveryRoutines[0].routine.Current).duration == 0.25f
                && GameManager.Instance.PrimaryPlayer.warps == 0,
                "matching created room starts actual quarter second recovery coroutine before warp");
            return Instance.recoveryRoutines[0];
        }

        private static void RecoveryBoundary()
        {
            EtgMultiplayerPlugin host = Fresh(false); host.CreateTeleporterEyeRoom();
            Peer peer = new Peer { recoveryRequired = true }; host.peers.Add(1, peer); host.BeginDrillRoomReplay(peer);
            host.TickDrillRooms(); Check(host.sent.Count == 0, "history waits while peer recoveryRequired is set");
            peer.recoveryRequired = false; host.TickDrillRooms();
            Check(host.sent.Count == 1, "history can send after simulated recovery completion");
            byte[] packet = host.sent[0];
            EtgMultiplayerPlugin client = Fresh(true);
            ClientJournalRestore restore = PendingJournal(new Vector2(86f, 14f));
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            ClientRecoveryJournal saved = client.CaptureClientJournal();
            Check(saved.position.x == 86f && saved.position.y == 14f && saved.inventory.currency == 37
                && player.transform.position.x == 4f, "full CaptureClientJournal preserves deferred target while body remains at initial position");
            client.FixtureAcknowledgeJournal(new ClientRecoveryCompletion { journalReceipt = restore, player = player });
            Check(client.pendingClientJournal == null && !client.clientRecoveryRequired && client.clientJournalRestores.Count == 0
                && ReferenceEquals(client.pendingTeleporterJournalPosition, restore),
                "actual ACK cleanup projection removes journal and dictionary without losing retained eye transaction");
            client.PersistClientRecovery();
            Check(client.lastPersistedJournal.position.x == 86f && client.lastPersistedJournal.position.y == 14f,
                "ACK immediate persistence endpoint captures deferred target instead of spawn position");
            Deliver(client, packet); client.clientHostResumeRequired = true; client.TickDrillRooms();
            Check(GameManager.Instance.Dungeon.data.rooms.Count == 0 && client.acknowledgements.Count == 0,
                "actual checkpoint blocked property defers eye replay during host resume");
            client.clientHostResumeRequired = false; client.TickDrillRooms();
            Coroutine delayed = ExpectJournalWait();
            CreepyEyeController eye = UnityEngine.Object.Instances[0].GetComponent<CreepyEyeController>();
            eye.FixtureStart();
            player.afterWarp = delegate { player.CurrentRoom.Enter(player); };
            Check(!delayed.routine.MoveNext() && player.warps == 1 && player.transform.position.x == 86f
                && player.transform.position.y == 14f && client.pendingTeleporterJournalPosition == null
                && client.persistenceCalls == 2 && client.lastPersistedJournal.position.x == 86f,
                "actual delayed recovery survives ACK clearing and persists actual warp once");
            Check(eye.routines.Count == 1 && ((WaitForSeconds)eye.routines[0].routine.Current).duration == 15f,
                "explicit warp-entry endpoint invokes real Start subscription after lifecycle wait");
            Deliver(client, packet); client.TickDrillRooms();
            Check(player.warps == 1 && client.recoveryRoutines.Count == 1,
                "duplicate room packet cannot replay journal warp");
            ClientJournalRestore present = new ClientJournalRestore { floor = 1,
                snapshot = new ClientRecoveryJournal { floor = 1, position = new Vector2(87f, 15f) } };
            client.FixtureRestorePosition(present, player);
            Check(player.warps == 2 && !present.positionPending, "already present native cell keeps immediate journal warp path");
            present.snapshot.floor = 0; client.FixtureRestorePosition(present, player);
            Check(player.warps == 2 && !present.positionPending, "journal position projection does not warp across floors");
        }

        private static void RecoveryMovement()
        {
            foreach (bool roomCreated in new[] { false, true })
            {
                EtgMultiplayerPlugin client = Fresh(true);
                PendingJournal(new Vector2(192f, 94f));
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                Coroutine delayed = null;
                if (roomCreated)
                {
                    Deliver(client, DrillRoomWire.Build(Eye(1), ProtocolRevision)); client.TickDrillRooms();
                    delayed = ExpectJournalWait();
                }
                player.transform.position = new Vector3(6f, 5f, 0f);
                client.clientHostResumeRequired = true; client.TickDrillRooms();
                Check(client.pendingTeleporterJournalPosition == null,
                    "per-tick movement invalidates journal even while checkpoint gate blocks replay " + roomCreated);
                player.transform.position = new Vector3(4f, 5f, 0f);
                client.clientHostResumeRequired = false;
                if (roomCreated) delayed.routine.MoveNext();
                else { Deliver(client, DrillRoomWire.Build(Eye(1), ProtocolRevision)); client.TickDrillRooms(); }
                Check(player.warps == 0 && client.pendingTeleporterJournalPosition == null && client.persistenceCalls == 0,
                    "moving away then returning never revives cancelled eye recovery " + roomCreated);
                Check(client.CaptureClientJournal().position.x == 4f, "cancelled recovery capture saves actual returned position " + roomCreated);
            }
            EtgMultiplayerPlugin waiting = Fresh(true);
            PendingJournal(new Vector2(192f, 94f));
            Deliver(waiting, DrillRoomWire.Build(Eye(1), ProtocolRevision)); waiting.TickDrillRooms();
            Coroutine recheck = ExpectJournalWait();
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(7f, 5f, 0f);
            recheck.routine.MoveNext();
            Check(GameManager.Instance.PrimaryPlayer.warps == 0 && waiting.pendingTeleporterJournalPosition == null,
                "coroutine rechecks movement after wait without requiring an intervening room tick");
            EtgMultiplayerPlugin capture = Fresh(true);
            PendingJournal(new Vector2(192f, 94f));
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(8f, 5f, 0f);
            ClientRecoveryJournal moved = capture.CaptureClientJournal();
            Check(capture.pendingTeleporterJournalPosition == null && moved.position.x == 8f && moved.position.y == 5f,
                "full CaptureClientJournal invalidates movement before selecting saved position");
        }

        private static void RecoveryDepthOnly()
        {
            EtgMultiplayerPlugin client = Fresh(true);
            ClientJournalRestore restore = PendingJournal(new Vector2(192f, 94f));
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.transform.position = new Vector3(4f, 5f, 9f);
            client.TickDrillRooms();
            ClientRecoveryJournal saved = client.CaptureClientJournal();
            Check(ReferenceEquals(client.pendingTeleporterJournalPosition, restore) && saved.position == restore.snapshot.position
                && player.warps == 0, "depth-only body change preserves deferred target through tick and capture");
            Deliver(client, DrillRoomWire.Build(Eye(1), ProtocolRevision)); client.TickDrillRooms();
            Coroutine delayed = ExpectJournalWait();
            player.transform.position = new Vector3(4f, 5f, -7f);
            Check(!delayed.routine.MoveNext() && player.warps == 1 && player.transform.position.XY() == restore.snapshot.position
                && client.pendingTeleporterJournalPosition == null && client.persistenceCalls == 1,
                "depth-only change during delay still restores target exactly once");
        }

        private static void RecoveryDuplicateTransaction()
        {
            foreach (bool roomCreated in new[] { false, true })
            {
                EtgMultiplayerPlugin client = Fresh(true);
                ClientJournalRestore restore = PendingJournal(new Vector2(192f, 94f));
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                Coroutine delayed = null;
                if (roomCreated)
                {
                    Deliver(client, DrillRoomWire.Build(Eye(1), ProtocolRevision)); client.TickDrillRooms();
                    delayed = ExpectJournalWait();
                }
                client.FixtureBeginJournalRestore(restore.journal);
                Check(ReferenceEquals(client.pendingTeleporterJournalPosition, restore)
                    && ReferenceEquals(client.clientJournalRestores[player], restore)
                    && client.journalCaptureCalls == 1 && client.journalCurrentCalls == 1 && client.journalRenewCalls == 0
                    && !client.clientJournalRestoreActive && player.warps == 0 && client.persistenceCalls == 0,
                    "actual same-transaction dictionary branch returns without clearing or recapturing pending position " + roomCreated);
                Check(client.CaptureClientJournal().position == restore.snapshot.position,
                    "same-transaction retry still captures saved eye destination " + roomCreated);
                if (!roomCreated)
                {
                    Deliver(client, DrillRoomWire.Build(Eye(1), ProtocolRevision)); client.TickDrillRooms();
                    delayed = ExpectJournalWait();
                }
                Check(!delayed.routine.MoveNext() && player.warps == 1 && player.transform.position.XY() == restore.snapshot.position
                    && client.pendingTeleporterJournalPosition == null && client.persistenceCalls == 1,
                    "same-transaction retry preserves eventual eye-room restoration " + roomCreated);
            }
        }

        private static void RecoveryOwnership()
        {
            foreach (string change in new[] { "epoch", "floor", "data", "player", "session", "clear", "new-restore" })
            {
                EtgMultiplayerPlugin client = Fresh(true);
                PendingJournal(new Vector2(192f, 94f));
                PlayerController original = GameManager.Instance.PrimaryPlayer;
                Deliver(client, DrillRoomWire.Build(Eye(1), ProtocolRevision)); client.TickDrillRooms();
                Coroutine delayed = ExpectJournalWait();
                if (change == "epoch") client.sessionEpoch++;
                else if (change == "floor") client.myFloor++;
                else if (change == "data") GameManager.Instance.Dungeon.data = new DungeonData(64, 64);
                else if (change == "player") GameManager.Instance.PrimaryPlayer = new PlayerController();
                else if (change == "session") client.sessionStarted = false;
                else if (change == "clear") client.ClearDrillRooms();
                else
                {
                    client.FixtureAcknowledgeJournal(new ClientRecoveryCompletion {
                        journalReceipt = client.clientJournalRestores[original], player = original });
                    client.FixtureBeginJournalRestore(Journal(new Vector2(226f, 14f)));
                    Check(client.journalCaptureCalls == 2, "new transaction after ACK reaches actual capture call");
                }
                client.TickDrillRooms(); delayed.routine.MoveNext();
                Check(client.pendingTeleporterJournalPosition == null && original.warps == 0 && client.persistenceCalls == 0,
                    "actual ownership or lifecycle cancellation retires pending coroutine " + change);
            }
            EtgMultiplayerPlugin replacement = Fresh(true);
            PendingJournal(new Vector2(192f, 94f));
            Deliver(replacement, DrillRoomWire.Build(Eye(1), ProtocolRevision)); replacement.TickDrillRooms();
            Coroutine old = ExpectJournalWait();
            replacement.FixtureAcknowledgeJournal(new ClientRecoveryCompletion {
                journalReceipt = replacement.clientJournalRestores[GameManager.Instance.PrimaryPlayer],
                player = GameManager.Instance.PrimaryPlayer });
            ClientJournalRestore current = PendingJournal(new Vector2(226f, 14f));
            old.routine.MoveNext();
            Check(ReferenceEquals(replacement.pendingTeleporterJournalPosition, current)
                && GameManager.Instance.PrimaryPlayer.warps == 0, "old coroutine cannot consume a newer successful recovery transaction");
            Deliver(replacement, DrillRoomWire.Build(Eye(2, 214, 10), ProtocolRevision)); replacement.TickDrillRooms();
            Check(replacement.recoveryRoutines.Count == 2, "new recovery only schedules against its matching eye room");
            replacement.recoveryRoutines[1].routine.MoveNext();
            Check(GameManager.Instance.PrimaryPlayer.warps == 1 && GameManager.Instance.PrimaryPlayer.transform.position.x == 226f,
                "new transaction receives its own replay destination");
        }

        private static void RecoveryRoomMatch()
        {
            EtgMultiplayerPlugin client = Fresh(true);
            ClientJournalRestore restore = PendingJournal(new Vector2(192f, 94f));
            DungeonData data = GameManager.Instance.Dungeon.data;
            data.cellData = BraveUtility.MultidimensionalArrayResize(data.cellData, data.Width, data.Height, 300, 160);
            RoomHandler unrelated = Room(190, 92);
            data.cellData[192][94] = new CellData(new IntVector2(192, 94), CellType.FLOOR) { parentRoom = unrelated };
            Deliver(client, DrillRoomWire.Build(Eye(1, 214, 10), ProtocolRevision)); client.TickDrillRooms();
            Check(client.recoveryRoutines.Count == 0 && ReferenceEquals(client.pendingTeleporterJournalPosition, restore),
                "valid floor cell belonging to another room cannot trigger eye recovery");
            Deliver(client, DrillRoomWire.Build(Eye(2), ProtocolRevision)); client.TickDrillRooms();
            Coroutine matching = ExpectJournalWait(); matching.routine.MoveNext();
            Check(GameManager.Instance.PrimaryPlayer.warps == 1 && GameManager.Instance.PrimaryPlayer.CurrentRoom.area.basePosition.x == 180,
                "pending recovery waits for exact parentRoom created by replay");
        }

        public static int Main()
        {
            try
            {
                Fresh(false); Instance.InstallEyeFixture(new Harmony("etgm.1063.eye"));
                Codec(); NativeCreation(); CreationReplay(); DeliveryAndLegacy(); NativeReturn(); RecoveryBoundary();
                RecoveryMovement(); RecoveryDepthOnly(); RecoveryDuplicateTransaction(); RecoveryOwnership(); RecoveryRoomMatch();
                Console.WriteLine("TELEPORTER_EYE checks=" + checks + " failures=0 boundary=NATIVE_METHODS_ENGINE_ENDPOINTS");
                return 0;
            }
            catch (Exception error)
            { Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error); return error.Message.StartsWith("FAIL ") ? 1 : 2; }
        }
    }
}
