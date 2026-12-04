using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public struct PeerHandle { public int Slot; public bool IsValid { get { return Slot >= 0; } } }
    public struct TorchEvent { public bool Request; public int Slot, Id; public uint Revision; public float X, Y; }
    public struct DemonFaceWaterEvent { public bool Request; public int Slot, Id; public uint Sequence; public float X, Y; }
    public struct FireplaceEvent { public byte Slot; }
    public struct KickableEvent { public byte Slot; }
    public static class TorchWire
    {
        public const byte EnvironmentKind = 14;
        public static TorchEvent Read(byte[] packet) { throw new NotSupportedException("Torch not in Blockner fixture"); }
    }
    public static class DemonFaceWaterWire
    {
        public const byte EnvironmentKind = 15;
        public static DemonFaceWaterEvent Read(byte[] packet) { throw new NotSupportedException("Water not in Blockner fixture"); }
    }
    public static class FireplaceWire
    {
        public const byte EnvironmentKind = 9;
        public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out FireplaceEvent value)
        { throw new NotSupportedException("Fireplace not in Blockner fixture"); }
    }
    public static class KickableWire
    {
        public const byte EnvironmentKind = 10;
        public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out KickableEvent value)
        { throw new NotSupportedException("Kickable not in Blockner fixture"); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 1;
            public Guid participantId = Guid.NewGuid();
            public PeerHandle handle = new PeerHandle { Slot = 1 };
            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        private sealed class NpcPersonalVariant { public int source; }
        private sealed class EnemyState { public AIActor actor; }
        private sealed class Delivery { public byte[] Packet; public int Target; }
        private sealed class NetworkRoom { public byte flags; public int enemies; }
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private bool applyingBossBoarding;
        private float environmentSnapshotTimer;
        private sealed class FloorDescriptor { public string scene = "tt_mines"; }
        public static EtgMultiplayerPlugin Instance;
        private readonly GameManager manager = new GameManager();
        private readonly GameStatsManager stats = new GameStatsManager();
        private readonly GameUIRoot ui = new GameUIRoot();
        private readonly Pixelator pixelator = new Pixelator();
        private readonly Minimap minimap = new Minimap();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<Delivery> sent = new List<Delivery>();
        private readonly List<TalkDoerLite> npcs = new List<TalkDoerLite>();
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly Dictionary<int, Vector2> remotePositions = new Dictionary<int, Vector2>();
        private readonly HashSet<int> down = new HashSet<int>();
        private RoomHandler room, otherRoom;
        private TalkDoerLite npc;
        private PlayMakerFSM machine;
        private bool IsClient, hosting = true, sessionStarted = true, TransportReady = true, HasManualPeer = true;
        private bool generationAssemblyOpen, hostFloorLoading;
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor(), clientLoadingFloor;
        private readonly ReconnectWait reconnectWait = new ReconnectWait(); // No disconnect in this boss-readiness projection.
        private sealed class ReconnectWait { public const string InputKey = "etgm-reconnect-wait"; public PlayerController LockedPlayer { get { return null; } } }
        private PlayerController recoveryProtectedPlayer, lobbyLoadLockedPlayer, personalPausePlayer;
        private bool personalPauseActive, localDowned, settlementPending, settlementFinalized;
        private int localBossBoardingKey, environmentWorldTicks;
        private const string RecoveryInput = "recovery", LobbyLoadInput = "lobby", PersonalPauseSource = "pause", PastSceneInput = "past-scene";
        private byte mySlot;
        private uint sessionEpoch = 1;
        private int hostFloorCounter = 3, myFloor = 3, nextEnemyId;
        private PeerHandle manualPeer = new PeerHandle { Slot = 0 };
        private int bossFlagPublishes;
        private const byte EnvironmentCursePot = 13, EnvironmentTruthChestUnsealed = 8;
        private const float FireplacePositionWaitSeconds = 1f;
        partial void InstallNpcBlocknerHooks(Harmony harmony);
        partial void InstallNpcConversationLockHooks(Harmony harmony);
        partial void NoteNpcBlocknerReward(GungeonFlags flag);
        private bool CanUseLocalNpc(PlayerController player)
        { return sessionStarted && player != null && ReferenceEquals(player, manager.PrimaryPlayer); }
        private void ReportNpcInteractionError(Exception error)
        { throw new InvalidOperationException("Conversation hook failed", error); }

        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer peer) { throw Outside(); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant value, Guid owner) { throw Outside(); }
        private void CompleteNpcPersonalVariant(uint transaction, byte status) { throw Outside(); }
        private void HandleCursePotRequest(byte[] packet, Peer peer) { throw Outside(); }
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { throw Outside(); }
        private byte ReplyEnvironmentTerminalState(int id, uint transaction, PeerHandle source) { throw Outside(); }
        private static bool IsEnvironmentDirection(byte direction) { return direction < 4; }
        private byte ApplyTruthChestRequest(int id) { throw Outside(); }
        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool wait) { throw Outside(); }
        private byte ApplyKickableRequest(byte[] packet, int slot) { throw Outside(); }
        private byte ApplyTorchRequest(TorchEvent value) { throw Outside(); }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value) { throw Outside(); }
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint transaction, PeerHandle source) { throw Outside(); }
        private const byte EnvironmentLedgerRetryable = 5;
        private void SettleChestKey(uint txn, byte status) { }
        private void CancelUnsentChestKeys(float now) { }
        private readonly Dictionary<uint, int> chestKeyEscrows = new Dictionary<uint, int>();
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private static Exception Outside() { return new NotSupportedException("Unrelated Environment branch entered"); }
        private void EnvironmentLogThrottled(string key, string message) { }
        private void ProfileRetry() { }
        private double ProfileSeconds(long ticks) { return 0; }
        private void PerfDeferredWork(double elapsed, string name) { }
        private void PerfBusinessApplied(float received, string name) { }
        private void PublishBossFlagProgress(int flag, byte kind) { bossFlagPublishes++; }
        private bool IsPastSceneCutsceneScene() { return false; }
        private static bool NativeFloorDestinationMatches(FloorDescriptor floor, GameManager manager, GameLevelDefinition definition)
        { return floor != null && definition != null && floor.scene == definition.dungeonSceneName; }
        private bool IsCoopDown(int slot) { return down.Contains(slot); }
        private bool TryCoopPosition(int slot, out Vector2 position) { return remotePositions.TryGetValue(slot, out position); }
        private void SendWorldPacket(byte[] packet, PeerHandle destination)
        { sent.Add(new Delivery { Packet = (byte[])packet.Clone(), Target = destination.Slot }); }
        private void BroadcastWorldPacket(byte[] packet)
        { sent.Add(new Delivery { Packet = (byte[])packet.Clone(), Target = -1 }); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        public static void FixtureRegisterActor(AIActor actor)
        {
            if (Instance.IsClient) throw new InvalidOperationException("Client ran native enemy spawn");
            Instance.enemyStates.Add(Instance.nextEnemyId++, new EnemyState { actor = actor });
        }
        private void Use()
        {
            Instance = this; GameManager.Instance = manager; GameStatsManager.Instance = stats;
            GameUIRoot.Instance = ui; Pixelator.Instance = pixelator; Minimap.Instance = minimap;
            StaticReferenceManager.AllNpcs = npcs;
        }
        private static EtgMultiplayerPlugin World(bool client, bool localInRoom = true, bool createNpc = true, bool firstEntry = false)
        {
            EtgMultiplayerPlugin world = new EtgMultiplayerPlugin { IsClient = client, mySlot = client ? (byte)1 : (byte)0 };
            world.Use();
            world.room = new RoomHandler(); world.room.area.basePosition = new IntVector2(100, 100);
            world.otherRoom = new RoomHandler(); world.otherRoom.area.basePosition = new IntVector2(200, 100);
            world.otherRoom.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.NORMAL;
            world.room.connectedRooms.Add(world.otherRoom);
            GameObject doorway = new GameObject(); DungeonDoorController door = new DungeonDoorController(); doorway.Add(door);
            world.room.Entrance = new RuntimeExitDefinition { downstreamRoom = world.room, linkedDoor = door };
            world.manager.Dungeon.Rooms.Add(world.room); world.manager.Dungeon.Rooms.Add(world.otherRoom);
            world.manager.PrimaryPlayer = FixtureObjects.Body<PlayerController>();
            world.manager.PrimaryPlayer.CurrentRoom = localInRoom ? world.room : world.otherRoom;
            world.manager.PrimaryPlayer.transform.position = (localInRoom ? world.room : world.otherRoom).area.UnitBottomLeft + new Vector2(21, 5);
            world.remotePositions[1] = world.room.area.UnitBottomLeft + new Vector2(21, 5);
            Peer peer = new Peer(); world.peers.Add(peer.handle, peer);
            PrototypeRoomObjectLayer layer = new PrototypeRoomObjectLayer { reinforcementTriggerCondition = RoomEventTriggerCondition.NPC_TRIGGER_A };
            foreach (Vector2 position in new[] { new Vector2(29, 32), new Vector2(12, 32) })
            {
                layer.placedObjects.Add(new PrototypePlacedObjectData { enemyBehaviourGuid = EnemyDatabase.Knight });
                layer.placedObjectBasePositions.Add(position);
            }
            world.room.area.runtimePrototypeData.additionalObjectLayers.Add(layer);
            world.room.remainingReinforcementLayers.Add(layer);
            if (createNpc) world.CreateNpc(firstEntry);
            return world;
        }
        private void CreateNpc(bool firstEntry = false)
        {
            Use(); npc = FixtureObjects.Npc(room, firstEntry); npcs.Add(npc); machine = npc.GetComponent<PlayMakerFSM>();
        }
        private void Step(float delta = 0.2f)
        {
            Use(); Time.unscaledTime += delta; Time.deltaTime = delta;
            if (machine != null) machine.Fsm.Step(delta);
            FixtureEnvironmentTick(delta);
        }
        private void Steps(int count) { for (int index = 0; index < count; index++) Step(); }
        private void Confirm()
        {
            Use(); npc.SendPlaymakerEvent("playerInteract");
            machine.Fsm.Event("responseReady"); machine.Fsm.Event("responseReady"); machine.Fsm.Event("responseReady");
        }
        private void Approach()
        {
            Use();
            DwarfEventListener listener = new DwarfEventListener(); npc.gameObject.Add(listener);
            listener.events = new List<DwarfEventListener.Pair> { new DwarfEventListener.Pair { eventIndex = 0, playmakerEvent = "onAreaEntered" } };
            listener.Trigger(0);
        }
        private byte[] LastState()
        { return sent.Last(value => value.Packet[4] == 0x7D && value.Packet[24] == 5).Packet; }
        private byte[] LastRequest()
        { return sent.Last(value => value.Packet[4] == 0x7D && value.Packet[24] == 6).Packet; }
        private byte[] LastAck() { return sent.Last(value => value.Packet[4] == 0x85).Packet; }
        private void Receive(byte[] packet, int slot = 1)
        {
            Use();
            if (packet[4] == 0x7D)
            {
                if (!NpcBlocknerWire.Valid(packet, ProtocolRevision)) throw new InvalidOperationException("Invalid fixture datagram");
                if (IsClient) FixtureEnvironmentReceive(packet);
                else HandleEnvironmentRequest(packet, peers[new PeerHandle { Slot = slot }]);
            }
            else if (packet[4] == 0x85) HandleEnvironmentAck(packet);
            else throw new NotSupportedException("Envelope transport is modeled");
        }
        private AIActor Boss() { return room.activeEnemies.Single(actor => actor.EnemyGuid == EnemyDatabase.Boss); }
        private void Kill(AIActor actor)
        {
            Use(); actor.healthHaver.IsAlive = false; actor.ForceDeath(Vector2.zero);
            UnityEngine.Object.Destroy(actor.gameObject); UnityEngine.Object.FlushDestroy();
        }
        private byte Phase() { return npcBlockners[NetworkRoomKey(room.area.basePosition)].Phase; }
        private void CopyEnemyDefinitions(EtgMultiplayerPlugin host)
        {
            Use();
            foreach (KeyValuePair<int, EnemyState> entry in host.enemyStates)
                if (entry.Value.actor && !enemyStates.ContainsKey(entry.Key))
                    enemyStates.Add(entry.Key, new EnemyState { actor = FixtureObjects.Actor(entry.Value.actor.EnemyGuid, room, entry.Value.actor.transform.position) });
        }
        private static void ClientReachesApproach(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client)
        {
            host.Step(); client.Confirm(); client.Steps(22);
            host.Receive(client.LastRequest()); host.Step(); host.Steps(3);
            client.Receive(host.LastState()); client.Step(); client.Steps(18);
            Require(client.machine.Fsm.ActiveState.Name == "Wait For Player Approach", "client reaches authored approach wait");
        }
        private static void StartClientFight(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client)
        {
            ClientReachesApproach(host, client);
            client.Approach();
            Check(client.manager.PrimaryPlayer.Warps == 0, "requesting client does not warp before host intro");
            host.Receive(client.LastRequest()); host.Step(); host.Steps(14);
            client.Receive(host.LastState()); client.Steps(3);
        }
        private static void StartHostFight(EtgMultiplayerPlugin host)
        { host.Confirm(); host.Steps(40); host.Approach(); host.Steps(25); }
        private static void KillAll(EtgMultiplayerPlugin host)
        { foreach (AIActor actor in host.room.activeEnemies.ToArray()) host.Kill(actor); host.Steps(5); }

        private static int checks, failures, errors, cases;
        private static string selected;
        private sealed class CasePrerequisiteFailed : Exception { }
        private static void Check(bool condition, string name)
        { checks++; if (!condition) { failures++; Console.WriteLine("FAIL: " + name); } }
        private static void Require(bool condition, string name)
        { Check(condition, name); if (!condition) throw new CasePrerequisiteFailed(); }
        private static void Case(string name, Action body)
        {
            if (selected != "All" && selected != name) return;
            cases++; Time.unscaledTime = 20f; UnityEngine.Object.pendingDestroy.Clear();
            try { body(); }
            catch (CasePrerequisiteFailed) { }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + ": " + error); }
            Console.WriteLine("CASE " + name);
        }
        private static void ClientFightAndRemoteHost()
        {
            EtgMultiplayerPlugin host = World(false, false), client = World(true);
            StartClientFight(host, client);
            Check(host.room.PlacementCalls == 1 && host.room.activeEnemies.Count == 3, "real host actions create two knights and boss once");
            Check(host.Phase() == NpcBlocknerWire.Combat && client.Phase() == NpcBlocknerWire.Combat, "both endpoints reach host combat");
            Check(host.manager.PrimaryPlayer.Warps == 0 && host.manager.PrimaryPlayer.LockCalls == 0, "remote host remains outside conversation and warp");
            Check(client.room.activeEnemies.Count == 0 && !client.npc.renderer.enabled, "client skips native spawn and hides npc");
            client.CopyEnemyDefinitions(host); client.Step();
            Check(client.npc.HostileObject != null && client.npc.HostileObject.EnemyGuid == EnemyDatabase.Boss, "late enemy definition binds HostileObject");
            Check(client.manager.PrimaryPlayer.Warps == 1, "host-approved client uses authored room area");
        }
        private static void ConversationSkipBothHooks()
        {
            Patches installed = Harmony.GetPatchInfo(AccessTools.Method(typeof(BeginConversation), "OnEnter"));
            Check(installed.Prefixes.Any(patch => patch.PatchMethod.Name == "NpcBlocknerActionPrefix" && patch.priority == Priority.First)
                && installed.Prefixes.Any(patch => patch.PatchMethod.Name == "NpcConversationBeginPrefix"),
                "both real hook groups patch native BeginConversation together");
            foreach (bool hostInRoom in new[] { false, true })
            {
                EtgMultiplayerPlugin host = World(false, hostInRoom), client = World(true);
                ClientReachesApproach(host, client);
                int clientUiCalls = client.ui.Calls;
                client.Approach();
                Check(client.npc.TalkingPlayer == null && client.manager.PrimaryPlayer.TalkPartner == null
                    && !client.manager.PrimaryPlayer.IsTalking && client.npcConversationLocks.Count == 0,
                    "requesting client skipped Begin creates no association or lease");
                Check(client.ui.Calls == clientUiCalls && !client.manager.PrimaryPlayer.Locked,
                    "requesting client skipped Begin does not alter UI or input");
                int uiCalls = host.ui.Calls, cameraCalls = host.manager.MainCameraController.Calls, lerps = host.pixelator.Lerps;
                host.Receive(client.LastRequest()); host.Step();
                Require(host.machine.Fsm.ActiveState.Name == "Teleport to Center", "real request enters authored teleport delay");
                for (int sample = 0; sample < 4; sample++)
                {
                    Check(host.npc.TalkingPlayer == null && host.manager.PrimaryPlayer.TalkPartner == null
                        && !host.manager.PrimaryPlayer.IsTalking, "remote-driven skip leaves host unassociated during delay");
                    Check(host.npcConversationLocks.Count == 0 && npcConversationCall == null,
                        "remote-driven skip creates no conversation lease");
                    Check(!host.npc.HasPlayerLocked && !host.manager.PrimaryPlayer.Locked && host.manager.PrimaryPlayer.LockCalls == 0,
                        "remote-driven skip creates no native or input lock");
                    Check(host.ui.Calls == uiCalls && !host.ui.CoreHidden && !host.ui.LowerHidden
                        && host.manager.MainCameraController.Calls == cameraCalls && !host.manager.MainCameraController.Manual
                        && host.pixelator.Lerps == lerps && !host.pixelator.DoFinalNonFadedLayer
                        && !host.minimap.TemporarilyPreventMinimap, "remote-driven skip leaves UI camera and minimap unchanged");
                    host.Step();
                }
                host.Steps(15);
                Check(host.room.activeEnemies.Count == 3, "same-room and remote hosts both execute real requested fight");
            }
            EtgMultiplayerPlugin local = World(false);
            local.Confirm();
            Check(local.npc.TalkingPlayer == local.manager.PrimaryPlayer && local.manager.PrimaryPlayer.TalkPartner == local.npc
                && local.manager.PrimaryPlayer.IsTalking && local.npcConversationLocks.Count == 1,
                "host local choice preserves native association and real lease");
            Check(local.npc.HasPlayerLocked && local.manager.PrimaryPlayer.Locked && local.ui.CoreHidden && local.ui.LowerHidden,
                "host local choice preserves normal input and UI locks");
            local.Steps(40);
            Check(local.npc.TalkingPlayer == null && local.npcConversationLocks.Count == 0 && !local.manager.PrimaryPlayer.Locked,
                "host native path end releases association lease and input");
            local.Approach();
            Check(local.npc.TalkingPlayer == local.manager.PrimaryPlayer && local.npcConversationLocks.Count == 1
                && local.manager.PrimaryPlayer.Locked, "host self-selected teleport retains native locked conversation");
            local.Steps(25);
            Check(local.room.activeEnemies.Count == 3 && !local.manager.PrimaryPlayer.Locked
                && local.npcConversationLocks.Count == 0 && !local.ui.CoreHidden && !local.ui.LowerHidden,
                "host self-selected fight releases real conversation lease and UI");
        }
        private static void ConversationReadinessAndTimeout()
        {
            EtgMultiplayerPlugin client = World(true);
            client.Confirm(); client.Steps(20);
            Require(client.manager.PrimaryPlayer.CurrentInputState == PlayerInputState.NoInput
                && !client.EnvironmentSceneReady() && FloorAlreadyStandsHere(client.currentFloorDescriptor),
                "native conversation locks input on an already generated floor");
            Check(client.environmentWorldTicks == 0 && client.pendingEnvironmentRequests.Count == 1,
                "conversation does not open unrelated environment work");
            client.Steps(30);
            Check(client.machine.Fsm.ActiveState.Name == "Idle" && !client.manager.PrimaryPlayer.Locked
                && client.npcConversationLocks.Count == 0 && client.environmentRequestExpired == 1,
                "Blockner timeout progresses through native conversation input gate");
            EtgMultiplayerPlugin host = World(false, false);
            host.Step(); client = World(true);
            client.Confirm();
            for (int frame = 0; frame < 25 && client.sent.Count == 0; frame++) client.Step();
            Require(client.sent.Count != 0 && client.manager.PrimaryPlayer.Locked, "first request originates while actual conversation input is locked");
            byte[] lost = client.LastRequest(); int beforeRetry = client.sent.Count;
            for (int frame = 0; frame < 8 && client.sent.Count == beforeRetry; frame++) client.Step();
            Require(client.sent.Count > beforeRetry && client.manager.PrimaryPlayer.Locked
                && BitConverter.ToUInt32(client.LastRequest(), 12) == BitConverter.ToUInt32(lost, 12),
                "actual environment tick retries dropped first Blockner request during conversation lock");
            Check(client.environmentWorldTicks == 0, "locked Blockner retry does not open environment world work");
            byte[] retry = client.LastRequest();
            List<uint> otherTransactions = new List<uint>();
            for (int request = 0; request < 5; request++)
            {
                uint transaction = ++client.environmentRequestCounter;
                otherTransactions.Add(transaction);
                byte[] packet = client.BuildEnvironmentRequestPacket(700 + request, EnvironmentMinor, 1f, Vector2.zero, transaction);
                client.DispatchEnvironmentRequest(packet, 700 + request, transaction);
            }
            Require(client.pendingEnvironmentSends.Count == 1, "real dispatcher queues unrelated request after burst is exhausted");
            client.Step(0.4f);
            Check(otherTransactions.Take(4).All(transaction => client.pendingEnvironmentRequests[transaction].attempts == 1),
                "locked retry leaves other-kind in-flight requests untouched");
            Check(client.pendingEnvironmentSends.Count == 1 && !client.pendingEnvironmentRequests.ContainsKey(otherTransactions[4]),
                "locked retry leaves other-kind paced sends queued");
            Check(client.manager.PrimaryPlayer.Locked && client.environmentWorldTicks == 0,
                "filtered request work retains actual conversation and world gate");
            host.Receive(retry); host.Steps(4);
            client.Receive(host.LastState()); client.Step();
            Check(client.Phase() == NpcBlocknerWire.Approach && !client.manager.PrimaryPlayer.Locked
                && client.machine.Fsm.ActiveState.Name == "Wait For Path Complete",
                "host snapshot advances locked client through actual readiness entry");
            Check(client.pendingEnvironmentSends.Count == 0 && client.pendingEnvironmentRequests.ContainsKey(otherTransactions[4])
                && otherTransactions.Take(4).All(transaction => client.pendingEnvironmentRequests[transaction].attempts > 1),
                "original unlocked environment tick resumes other-kind paced sends and retries");
            host.Use(); int published = host.sent.Count, worldTicks = host.environmentWorldTicks;
            host.generationAssemblyOpen = true; host.FixtureEnvironmentTick();
            Check(host.sent.Count == published && host.environmentWorldTicks == worldTicks, "generation assembly blocks NPC and environment ticks");
            host.generationAssemblyOpen = false; Dungeon.IsGenerating = true; host.FixtureEnvironmentTick();
            Check(host.sent.Count == published, "native generation blocks NPC tick");
            Dungeon.IsGenerating = false; host.manager.IsLoadingLevel = true; host.FixtureEnvironmentTick();
            Check(host.sent.Count == published, "native load blocks NPC tick");
            host.manager.IsLoadingLevel = false; host.hostFloorLoading = true; host.FixtureEnvironmentTick();
            Check(host.sent.Count == published, "host floor transition blocks NPC tick");
            host.hostFloorLoading = false; host.currentFloorDescriptor.scene = "other"; host.FixtureEnvironmentTick();
            Check(host.sent.Count == published, "destination mismatch blocks NPC tick");
            host.currentFloorDescriptor.scene = "tt_mines"; host.manager.Dungeon.data.rooms.Remove(host.manager.PrimaryPlayer.CurrentRoom);
            host.FixtureEnvironmentTick(); Check(host.sent.Count == published, "player room outside live dungeon blocks NPC tick");
            host.manager.Dungeon.data.rooms.Add(host.manager.PrimaryPlayer.CurrentRoom);
            host.currentFloorDescriptor = null; host.FixtureEnvironmentTick();
            Check(host.sent.Count == published, "missing floor descriptor blocks NPC tick");
        }
        private static void BossAssemblyEntryAdmission()
        {
            foreach (bool isClient in new[] { false, true })
            {
                EtgMultiplayerPlugin world = World(isClient, false, true, true);
                world.Use();
                Require(world.manager.PrimaryPlayer.CurrentRoom == world.otherRoom && world.room.activeEnemies.Count == 0,
                    "Blockner entry starts outside NPC-only boss room");
                Check(world.room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                    && world.room.GetComponentsInRoom<GenericIntroDoer>().Count == 0, "bound boss room has no authored intro at entry");
                world.room.PlayerEnter(world.manager.PrimaryPlayer);
                Require(world.room.PlayerEntries == 1 && world.manager.PrimaryPlayer.CurrentRoom == world.room,
                    "real assembly prefix allows native entry before any Blockner confirmation");
                Check(!world.BossAssemblyHolding(world.room) && world.bossAssemblies.Count == 0
                    && BossAssemblyDoorPrefix(world.room.Entrance.linkedDoor)
                    && world.manager.PrimaryPlayer.Warps == 0 && !world.manager.PrimaryPlayer.Locked,
                    "Blockner admission creates no gather gate boarding warp or input lock");
                Check(world.machine.Fsm.ActiveState.Name == "First Speech" && world.npc.FirstSpeechCalls == 1
                    && world.npc.TalkingPlayer == world.manager.PrimaryPlayer,
                    "local native room entry retains passive first greeting without input lock");
                world.Confirm(); world.Steps(20);
                Check(world.machine.Fsm.Entries.Contains("Ready") && world.machine.Fsm.Entries.Contains("Ready 2")
                    && world.machine.Fsm.Entries.Contains("Move Up"), "outside entry reaches native three-answer NPC start");
            }
            EtgMultiplayerPlugin ordinary = World(false, false);
            ordinary.room.area.PrototypeRoomName = "OtherBossRoom";
            ordinary.Use(); ordinary.room.PlayerEnter(ordinary.manager.PrimaryPlayer);
            Check(ordinary.room.PlayerEntries == 0 && ordinary.manager.PrimaryPlayer.CurrentRoom == ordinary.otherRoom
                && ordinary.BossAssemblyHolding(ordinary.room) && ordinary.bossAssemblies.Count == 1,
                "ordinary boss room still requires real assembly admission");
        }
        private static void RemoteFirstSpeechPreservesConversation()
        {
            EtgMultiplayerPlugin host = World(false, false, true, true);
            host.Use();
            TalkDoerLite other = FixtureObjects.Npc(host.otherRoom);
            other.name = "NPC_Unrelated"; other.GetComponent<PlayMakerFSM>().Fsm.Name = "Unrelated";
            host.npcs.Add(other); other.SendPlaymakerEvent("playerInteract");
            PlayerController player = host.manager.PrimaryPlayer;
            Require(player.TalkPartner == other && player.IsTalking && player.Locked
                && host.npcConversationLocks.Count == 1, "other NPC owns a real conversation before remote room entry");
            int closes = other.CloseCalls, uiCalls = host.ui.Calls, locks = player.LockCalls;
            Vector3 position = player.transform.position;
            host.FixtureRemoteRoomEntered(host.room, player);
            Check(host.machine.Fsm.Entries.Contains("First Speech") && !host.npcBlockners[NetworkRoomKey(host.room.area.basePosition)].RemoteDriven,
                "native remote entry reaches first greeting before any remote fight request");
            Check(host.npc.TalkingPlayer == null && player.TalkPartner == other && other.TalkingPlayer == player
                && player.IsTalking && other.CloseCalls == closes && host.npc.FirstSpeechCalls == 0,
                "remote first greeting leaves existing host conversation and text untouched");
            Check(host.npcConversationLocks.Count == 1 && host.npcConversationLocks.ContainsKey(other)
                && host.ui.Calls == uiCalls && player.LockCalls == locks,
                "remote passive greeting adds no lease input or UI change");
            host.Step();
            Check(host.machine.Fsm.ActiveState.Name == "Idle" && player.TalkPartner == other
                && other.CloseCalls == closes && player.CurrentRoom == host.otherRoom
                && player.transform.position.x == position.x && player.transform.position.y == position.y,
                "first greeting completion preserves host conversation and remote entry leaves host outside");
        }
        private static void BossFirstAndLastKnight()
        {
            EtgMultiplayerPlugin host = World(false, false), client = World(true);
            StartClientFight(host, client);
            Require(host.room.activeEnemies.Any(actor => actor.EnemyGuid == EnemyDatabase.Boss), "native fight has a boss for death ordering");
            client.CopyEnemyDefinitions(host); client.Step();
            Require(client.npc.HostileObject != null, "client hostile reference exists before enemy retirement");
            AIActor replica = client.npc.HostileObject;
            AIActor boss = host.Boss(); boss.transform.position = new Vector3(125, 120, 0); boss.aiAnimator.FacingDirection = 135f;
            host.Kill(boss); host.Step();
            UnityEngine.Object.Destroy(replica.gameObject); UnityEngine.Object.FlushDestroy();
            Check(host.Phase() == NpcBlocknerWire.Combat && host.room.Clears == 0, "boss death alone does not win while knights remain");
            Check(host.stats.GetFlag(GungeonFlags.TUTORIAL_KILLED_MANFREDS_RIVAL) && host.bossFlagPublishes == 1, "native HandleRewards produces shared 2002");
            Check(host.npc.HostileObject == null, "frame-end destruction removes hostile object before last knight");
            Check(client.npc.HostileObject == null, "retired client enemy reference is Unity-null before success");
            host.Use(); host.manager.PrimaryPlayer.CurrentRoom = host.room;
            AIActor unrelated = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(EnemyDatabase.Knight), new IntVector2(220, 105), host.otherRoom);
            host.Kill(unrelated);
            Check(host.Phase() == NpcBlocknerWire.Combat, "other-room clear cannot complete Blockner");
            host.manager.PrimaryPlayer.CurrentRoom = host.otherRoom;
            host.machine.Fsm.SetRoomActive(false);
            KillAll(host);
            Check(host.room.Clears == 1 && host.Phase() == NpcBlocknerWire.Combat && host.npc.GhostCalls == 0,
                "real room clear while inactive waits for FSM activation");
            host.machine.Fsm.SetRoomActive(true); host.Steps(5);
            client.Receive(host.LastState()); client.Steps(6);
            Check(host.Phase() == NpcBlocknerWire.Won && host.room.Clears == 1, "last knight real room clear reaches success with remote host");
            Check(host.npc.renderer.enabled && client.npc.renderer.enabled && client.npc.GhostCalls == 1, "destroyed HostileObject still restores ghost npc");
            Check(client.npc.transform.position.x == 125 && client.npc.transform.position.y == 120, "authoritative corpse terminal becomes npc position");
            Check(client.npc.SuccessSpeechCalls == 1 && host.npc.SuccessSpeechCalls == 0, "success speech remains local to room occupant");
            client.Receive(host.LastState()); client.Steps(4);
            Check(client.npc.SuccessSpeechCalls == 1 && client.npc.GhostCalls == 1, "duplicate success does not replay speech or ghost conversion");
        }
        private static void HostStartAndLateClient()
        {
            EtgMultiplayerPlugin host = World(false);
            StartHostFight(host);
            Check(host.room.activeEnemies.Count == 3 && host.manager.PrimaryPlayer.LockCalls > 0, "host local confirmation preserves native start");
            Check(!host.npc.HasPlayerLocked && host.manager.PrimaryPlayer.Input.Count == 0, "native EndConversation releases combat input");
            KillAll(host);
            EtgMultiplayerPlugin late = World(true, false, false);
            late.Receive(host.LastState()); late.Step();
            Check(late.npcBlocknerFrames.Count == 1 && late.npcBlockners.Count == 0, "snapshot waits for missing npc binding");
            late.CreateNpc(); late.machine.Fsm.Started = false; late.Steps(6);
            Check(late.npc.GhostCalls == 0, "snapshot waits for native fsm startup");
            late.machine.Fsm.Started = true; late.Steps(7);
            Check(late.Phase() == NpcBlocknerWire.Won && late.npc.GhostCalls == 1, "late Won applies without any enemy definition");
            Check(late.stats.GetFlag(GungeonFlags.TUTORIAL_KILLED_MANFREDS_RIVAL) && late.stats.FlagWrites == 1, "late join receives actual reward flag once");
            Check(late.npc.SuccessSpeechCalls == 0, "off-room late join has no immediate success speech");
            late.manager.PrimaryPlayer.CurrentRoom = late.room; late.Use(); late.npc.SendPlaymakerEvent("playerInteract"); late.Steps(5);
            Check(late.npc.SuccessSpeechCalls == 1 && late.stats.FlagWrites == 1, "later local interaction uses success mode without duplicate reward");
        }
        private static void InactiveResetAndOldPackets()
        {
            EtgMultiplayerPlugin host = World(false, false), client = World(true);
            StartClientFight(host, client); byte[] combat = host.LastState(), oldRequest = client.LastRequest();
            Check(!host.machine.Fsm.RestartOnEnable, "network binding preserves state across room disable");
            host.Use(); host.machine.Fsm.SetRoomActive(false); host.machine.Fsm.SetRoomActive(true); host.Step();
            Require(host.machine.Fsm.ActiveState.Name == "Wait For Fight End" && host.room.activeEnemies.Count == 3,
                "room activation preserves fight wait without another confirmation");
            host.Use(); host.machine.Fsm.SetRoomActive(false);
            Check(host.room.GetComponentsInRoom<TalkDoerLite>().Count == 0, "native room query excludes inactive Blockner");
            host.room.visibility = RoomHandler.VisibilityStatus.OBSCURED;
            host.room.ResetPredefinedRoomLikeDarkSouls();
            Check(!host.npcBlockners[NetworkRoomKey(host.room.area.basePosition)].PendingReset && host.room.activeEnemies.Count == 3,
                "native refused room reset does not mark pending NPC reset");
            host.room.visibility = RoomHandler.VisibilityStatus.VISITED;
            host.room.ResetPredefinedRoomLikeDarkSouls(); UnityEngine.Object.FlushDestroy();
            Check(host.room.activeEnemies.Count == 0 && host.room.remainingReinforcementLayers.Count == 1, "native inactive reset retires actors and restores reinforcement layer");
            Check(host.npcBlockners[NetworkRoomKey(host.room.area.basePosition)].PendingReset
                && host.machine.Fsm.ActiveState.Name == "Wait For Fight End", "native room reset callback records inactive NPC without activating it");
            host.machine.Fsm.SetRoomActive(true); host.Steps(3);
            uint attempt = NpcBlocknerWire.Read(host.LastState()).Attempt;
            Require(host.Phase() == NpcBlocknerWire.Retry && attempt == 2 && host.npc.renderer.enabled, "inactive real reset is replayed after activation");
            client.Receive(host.LastState()); client.Steps(2); client.Receive(combat); client.Step();
            Require(client.Phase() == NpcBlocknerWire.Retry, "older combat snapshot cannot undo retry");
            host.Receive(oldRequest); host.Step();
            Check(host.room.PlacementCalls == 1 && host.Phase() == NpcBlocknerWire.Retry, "old attempt request cannot restart retired fight");
            client.Approach(); host.Receive(client.LastRequest()); host.Steps(15); client.Receive(host.LastState()); client.Steps(3);
            Check(host.room.PlacementCalls == 2 && host.room.activeEnemies.Count == 3, "reset can start real next reinforcement and boss cycle");
            host.Use(); host.FixtureEnvironmentClear();
            Check(host.npcBlockners.Count == 0 && host.machine.Fsm.RestartOnEnable, "floor clear releases Blockner state and restores original restart flag");
            Check(host.room.OnDarkSoulsReset == null, "floor clear releases native room reset subscription");
            EtgMultiplayerPlugin activeHost = World(false, false), activeClient = World(true);
            StartClientFight(activeHost, activeClient);
            activeHost.Use(); activeHost.room.ResetPredefinedRoomLikeDarkSouls(); UnityEngine.Object.FlushDestroy(); activeHost.Steps(3);
            Check(activeHost.Phase() == NpcBlocknerWire.Retry && NpcBlocknerWire.Read(activeHost.LastState()).Attempt == 2,
                "active native reset broadcast advances attempt exactly once");
        }
        private static void RetryTimeoutAndDuplicates()
        {
            EtgMultiplayerPlugin client = World(true);
            client.Confirm(); client.Steps(20); byte[] lost = client.LastRequest(); client.Steps(30);
            Check(client.environmentRequestExpired == 1 && client.machine.Fsm.ActiveState.Name == "Idle", "lost request expires without false acceptance and releases local wait");
            Check(!client.npc.HasPlayerLocked && client.Phase() == NpcBlocknerWire.Idle, "timeout returns to usable idle");
            client.Confirm(); client.Steps(20);
            Check(BitConverter.ToUInt32(client.LastRequest(), 12) > BitConverter.ToUInt32(lost, 12), "new confirmation after timeout gets new transaction");
            EtgMultiplayerPlugin host = World(false, false); host.Step(); byte[] request = client.LastRequest();
            host.Receive(request); host.Receive(request); host.Step();
            Check(host.environmentRequestDuplicates == 1 && host.machine.Fsm.Entries.Count(value => value == "Look Behind You") == 1,
                "real ledger suppresses duplicated confirmation");
            client.Receive(host.LastAck());
            Check(client.pendingEnvironmentRequests.Count == 0, "real ACK retires client transaction");
            host.Receive(request); host.Step();
            Check(host.machine.Fsm.Entries.Count(value => value == "Look Behind You") == 1, "completed transaction replay cannot repeat movement entry");
            EtgMultiplayerPlugin second = World(true); second.mySlot = 2;
            second.Confirm(); second.Steps(20);
            Peer peer = new Peer { assignedSlot = 2, handle = new PeerHandle { Slot = 2 } };
            host.peers.Add(peer.handle, peer); host.remotePositions[2] = host.room.area.UnitBottomLeft + new Vector2(21, 5);
            host.Receive(second.LastRequest(), 2); host.Step();
            Check(host.LastAck()[6] == EnvironmentAckTerminal
                && host.machine.Fsm.Entries.Count(value => value == "Look Behind You") == 1,
                "second client confirmation cannot repeat the host entry");
        }
        private static void AdmissionAndBoundaries()
        {
            EtgMultiplayerPlugin host = World(false, false), client = World(true);
            host.Step(); client.Confirm(); client.Steps(20); byte[] request = client.LastRequest();
            host.Receive(request); host.hostFloorCounter++; host.Step();
            Check(host.Phase() == NpcBlocknerWire.Idle && host.LastAck()[6] == EnvironmentAckUnknown, "queued old-floor command is discarded by real environment drain");
            byte[] invalid = (byte[])request.Clone(); invalid[27] = 1;
            Check(!NpcBlocknerWire.Valid(invalid, ProtocolRevision), "wire rejects reserved byte");
            invalid = (byte[])request.Clone(); invalid[26] = 1;
            Check(!NpcBlocknerWire.Valid(invalid, ProtocolRevision), "request cannot claim native reward");
            NpcBlocknerFrame frame = NpcBlocknerWire.Read(host.LastState());
            frame.Enemy = 0; Check(NpcBlocknerWire.Valid(NpcBlocknerWire.Write(frame, ProtocolRevision), ProtocolRevision), "wire retains real enemy id zero");
            frame.Enemy = 65535; Check(NpcBlocknerWire.Valid(NpcBlocknerWire.Write(frame, ProtocolRevision), ProtocolRevision), "wire retains highest live enemy id");
            frame.Enemy = -2; Check(!NpcBlocknerWire.Valid(NpcBlocknerWire.Write(frame, ProtocolRevision), ProtocolRevision), "wire rejects invalid negative enemy id");
            host.Use(); host.sessionStarted = false;
            StartPathMoving action = new StartPathMoving { DisableCollideWithOthers = true, Fsm = host.machine.Fsm, State = new FsmState { Name = "Move Up" } };
            action.OnEnter();
            Check(!host.npc.GetComponent<PathMover>().Paused && action.Finished, "no-session action preserves native behavior");
            EtgMultiplayerPlugin other = World(false);
            other.npc.name = "NPC_Unrelated"; other.machine.Fsm.Name = "Unrelated";
            other.Confirm(); other.Steps(40);
            Check(other.npcBlockners.Count == 0 && !other.npc.GetComponent<PathMover>().Paused,
                "unbound NPC retains native movement without Blockner state");
        }
        public static int Main(string[] arguments)
        {
            selected = arguments.Length == 0 ? "All" : arguments[0];
            try
            {
                Harmony harmony = new Harmony("etgm.npc.blockner.fixture");
                new EtgMultiplayerPlugin().InstallNpcConversationLockHooks(harmony);
                new EtgMultiplayerPlugin().InstallNpcBlocknerHooks(harmony);
                new EtgMultiplayerPlugin().FixtureInstallBossEntry(harmony);
                harmony.Patch(AccessTools.Method(typeof(AIActor), "HandleRewards"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
                Case("client-start-remote-host", ClientFightAndRemoteHost);
                Case("conversation-skip-both-hooks", ConversationSkipBothHooks);
                Case("conversation-readiness-timeout", ConversationReadinessAndTimeout);
                Case("boss-assembly-entry", BossAssemblyEntryAdmission);
                Case("remote-first-speech", RemoteFirstSpeechPreservesConversation);
                Case("boss-first-last-knight", BossFirstAndLastKnight);
                Case("host-start-late-client", HostStartAndLateClient);
                Case("inactive-reset-stale", InactiveResetAndOldPackets);
                Case("timeout-duplicates", RetryTimeoutAndDuplicates);
                Case("admission-boundaries", AdmissionAndBoundaries);
                if (cases == 0) throw new ArgumentException("Unknown case " + selected);
            }
            catch (Exception error) { errors++; Console.WriteLine("ERROR setup: " + error); }
            Console.WriteLine("NPC-BLOCKNER cases=" + cases + " checks=" + checks + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
