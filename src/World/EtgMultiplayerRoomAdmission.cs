using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo NativeVisibilityRenderers =
            AccessTools.Field(typeof(ObjectVisibilityManager), "m_renderers");
        private static readonly FieldInfo NativeVisibilityOwner =
            AccessTools.Field(typeof(ObjectVisibilityManager), "m_object");
        private readonly HashSet<RoomHandler> admittedCombatRooms = new HashSet<RoomHandler>();
        private readonly HashSet<AIActor> deferredRoomEngagement = new HashSet<AIActor>();
        private readonly List<AIActor> finishedRoomEngagement = new List<AIActor>();

        private void ResetRemoteRoomState(Peer player)
        {
            player.roomFootprint = new RoomFootprint();
            player.remoteOccupiedRoom = null;
            player.remoteOccupiedFloor = -1;
            // Keep the prior observation until the observer can emit OnExited
            // after checking whether another player still occupies that room.
            activatedPlayerRooms.Remove(player.assignedSlot);
        }

        private static RoomFootprint SampleRoomFootprint(PlayerController player)
        {
            if (player == null || player.specRigidbody == null
                || player.specRigidbody.PrimaryPixelCollider == null) return new RoomFootprint();
            PixelCollider collider = player.specRigidbody.PrimaryPixelCollider;
            IntVector2 min = collider.LowerLeft, max = collider.UpperRight;
            return new RoomFootprint { Present = true, MinX = min.x, MinY = min.y, MaxX = max.x, MaxY = max.y };
        }

        private void WriteRoomFootprint(byte[] packet)
        {
            GameManager gm = GameManager.Instance;
            RoomFootprintWire.Write(packet, SampleRoomFootprint(gm == null ? null : gm.PrimaryPlayer));
        }

        private static CellData FootprintCell(DungeonData data, int x, int y)
        {
            return data.GetCellSafe(PhysicsEngine.PixelToUnit(new IntVector2(x, y))
                .ToIntVector2(VectorConversions.Floor));
        }

        private static RoomHandler InteriorRoom(CellData cell)
        {
            // nearestRoom includes corridors; neither it nor a doorframe is admission.
            return cell == null || cell.isExitCell || cell.isDoorFrameCell ? null : cell.parentRoom;
        }

        private RoomHandler ResolveFootprintRoom(RoomFootprint footprint, RoomHandler previous)
        {
            GameManager gm = GameManager.Instance;
            if (!RoomFootprintWire.Valid(footprint) || gm == null || gm.Dungeon == null
                || gm.Dungeon.data == null) return null;
            DungeonData data = gm.Dungeon.data;
            CellData a = FootprintCell(data, footprint.MinX, footprint.MinY);
            CellData b = FootprintCell(data, footprint.MaxX, footprint.MinY);
            CellData c = FootprintCell(data, footprint.MinX, footprint.MaxY);
            CellData d = FootprintCell(data, footprint.MaxX, footprint.MaxY);
            if (a == null || b == null || c == null || d == null) return null;
            RoomHandler room = InteriorRoom(a);
            if (room != null && InteriorRoom(b) == room && InteriorRoom(c) == room && InteriorRoom(d) == room)
                return room;
            // Crossing the doorway does not repeatedly exit/re-enter the old room.
            // This retention is occupancy only; first admission always passes null.
            if (previous != null && (TouchesRoom(a, previous) || TouchesRoom(b, previous)
                || TouchesRoom(c, previous) || TouchesRoom(d, previous))) return previous;
            return null;
        }

        private static bool TouchesRoom(CellData cell, RoomHandler room)
        {
            return cell.parentRoom == room || (cell.isExitCell
                && (cell.connectedRoom1 == room || cell.connectedRoom2 == room));
        }

        private bool IsLivingLocalRoomOccupant(PlayerController player)
        {
            return !localDowned && player != null && !player.IsGhost
                && player.healthHaver != null && !player.healthHaver.IsDead;
        }

        // A real local OnEntered arms the entry. A blocked footprint or missing snapshot can
        // delay its first application; reading the same accepted snapshot is not a new event.
        private readonly ClientRoomEntryDoorStateCore clientRoomEntryDoors = new ClientRoomEntryDoorStateCore();

        private void SealClientEnteredRoom(RoomHandler room, NetworkRoom state)
        {
            ClientRoomEntryDoorStateCore.Baseline previous;
            if (!clientRoomEntryDoors.TryGetBaseline(room, state, out previous)) return;
            bool onEntry = previous.OnEntry;
            bool hostSealed = (state.flags & 1) != 0;
            // Bits 1..7 count releases: even if we missed 2 and only saw 1 -> 3, the
            // prior occupant's door was released. Another player's entry (2 -> 3) isn't ours.
            // A release known before this entry is its baseline, not a new action.
            bool mirrorOpened = (state.remoteDoorRevision >> 1) != previous.Releases;
            bool hostOpened = !hostSealed && (mirrorOpened || previous.WasSealed);
            bool live = state.enemies > 0 || (state.flags & TimedWavePending) != 0;
            bool lateEnemies = live && previous.Enemies == 0;
            // The host deliberately doesn't seal its own doors on a synthetic remote entry.
            // Repair a late first wave, but don't replay ON_ENTER on periodic broadcasts.
            bool shouldSeal = hostSealed || (!hostOpened && (onEntry || lateEnemies)
                && RoomEntrySealRules.WillSealOnEntry(room, live, onEntry));
            if (shouldSeal)
            {
                GameManager gm = GameManager.Instance;
                PlayerController local = gm == null ? null : gm.PrimaryPlayer;
                if (!IsLivingLocalRoomOccupant(local) || local.CurrentRoom != room
                    || BossAssemblyHolding(room)
                    || ResolveFootprintRoom(SampleRoomFootprint(local), null) != room) return;
            }
            clientRoomEntryDoors.AcceptDoorState(state);
            // Clear/unseal remains available even while the occupant is standing in a doorway.
            bool combatCleared = state.remoteDoorRevision == 0 && !live && previous.Enemies > 0;
            bool hostClearAndOpen = !hostSealed && !live && (state.remoteDoorRevision & 1) == 0;
            if (room.IsSealed == shouldSeal || (!shouldSeal && !hostOpened && !combatCleared && !hostClearAndOpen)) return;

            bool wasApplying = networkRoomLedger.BeginApply();
            try
            {
                if (shouldSeal) room.SealRoom(); else room.UnsealRoom();
                currentRoomSealSnapshot.ReadBackNativeRoom(room);
                LogBoth("Client " + (shouldSeal ? "sealed" : "unsealed") + " own room " + room.GetRoomName()
                    + " (entry=" + onEntry + ", hostSealed=" + hostSealed + ", live=" + state.enemies + ")");
            }
            finally { networkRoomLedger.RestoreApply(wasApplying); }
        }

        private bool CanEngageNetworkRoom(RoomHandler room)
        {
            if (room == null || BossAssemblyHolding(room)) return false;
            if (admittedCombatRooms.Contains(room)) return true;
            GameManager gm = GameManager.Instance;
            PlayerController local = gm == null ? null : gm.PrimaryPlayer;
            if (IsLivingLocalRoomOccupant(local)
                && ResolveFootprintRoom(SampleRoomFootprint(local), null) == room)
            {
                admittedCombatRooms.Add(room);
                return true;
            }
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
                if (IsRemoteTargetEligible(pair.Key, pair.Value)
                    && ResolveFootprintRoom(pair.Value.roomFootprint, null) == room)
                {
                    admittedCombatRooms.Add(room);
                    return true;
                }
            return false;
        }

        public static void NativeRoomVisibilityEngagementGuard(ObjectVisibilityManager __instance,
            bool simpleEnabled, ref bool allowEngagement)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient
                || !simpleEnabled || !allowEngagement
                || plugin.CanEngageNetworkRoom(__instance.parentRoom)) return;
            allowEngagement = false;
            List<Component> renderers = NativeVisibilityRenderers.GetValue(__instance) as List<Component>;
            if (renderers == null) return;
            foreach (Component component in renderers)
            {
                AIActor actor = component as AIActor;
                if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsBoss && !actor.HasBeenEngaged)
                    plugin.deferredRoomEngagement.Add(actor);
            }
        }

        // #111 Convict Past: ConvictPastController.HandleBossStart reveals every boss by calling
        // ObjectVisibilityManager.ChangeToVisibility directly (ConvictPastController.cs:288). A client
        // replica reaches that call with its own Start() not yet run - the replica is built inactive and
        // the native scene coroutine never waits for it - so `m_object` is still null and AcquireRenderers
        // throws NullReferenceException out of the native coroutine, ending the whole boss start on this
        // end. Restore the owner the way Start() would, and only when there is none to read.
        public static void NativeRoomVisibilityOwnerPrefix(ObjectVisibilityManager __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient) return;
            GameObject owner = NativeVisibilityOwner.GetValue(__instance) as GameObject;
            if (owner != null) return;
            NativeVisibilityOwner.SetValue(__instance, __instance.gameObject);
        }

        private void ReplayDeferredRoomEngagement()
        {
            finishedRoomEngagement.Clear();
            foreach (AIActor actor in deferredRoomEngagement)
            {
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead || actor.HasBeenEngaged)
                    finishedRoomEngagement.Add(actor);
                else if (actor.enabled && actor.gameObject.activeInHierarchy
                    && CanEngageNetworkRoom(actor.GetAbsoluteParentRoom()))
                {
                    actor.HasBeenEngaged = true;
                    finishedRoomEngagement.Add(actor);
                }
            }
            foreach (AIActor actor in finishedRoomEngagement) deferredRoomEngagement.Remove(actor);
        }

        // Checkpoint callers and save integration retain their original plugin/nested identities.
        private const byte MsgCheckpoint = CheckpointTransferFlow.MsgCheckpoint;
        private const byte CheckpointPrepare = CheckpointTransferFlow.CheckpointPrepare, CheckpointQuiet = CheckpointTransferFlow.CheckpointQuiet,
            CheckpointCapture = CheckpointTransferFlow.CheckpointCapture, CheckpointUpload = CheckpointTransferFlow.CheckpointUpload,
            CheckpointReceipt = CheckpointTransferFlow.CheckpointReceipt, CheckpointRelease = CheckpointTransferFlow.CheckpointRelease,
            CheckpointRestore = CheckpointTransferFlow.CheckpointRestore, CheckpointCancel = CheckpointTransferFlow.CheckpointCancel;
        private const int CheckpointHeaderSize = CheckpointDeflate.HeaderBytes, CheckpointChunkBytes = CheckpointDeflate.ChunkBytes;

        internal sealed class CheckpointReceiver
        {
            public byte[] stored, digest, bytes; // bytes is the verified plaintext; stored is kept for duplicate receipts.
            public bool[] chunks;
            public int received, rawLength;
        }

        internal sealed class CheckpointSender
        {
            public byte[] bytes, digest;
            public int rawLength; // zero keeps the original header and payload
            public int cursor;
            public float nextSend;
            // P4（方案 §10.5）：`passes` = 已把整份数据完整交给传输层的趟数（游标折回 0 算一趟），
            // `passCompletedAt` = 最近一趟完成的时刻，供 `CheckpointRetryPolicy` 判断该不该重复。
            public int passes;
            // -1f = 还没完成过任何一趟。0f 是合法时刻（`Time.unscaledTime` 从 0 起），不能被当成
            // "没完成过"，否则在 0 时刻完成的那一趟会让 `CheckpointRetryPolicy` 的安全间隔永远不生效。
            public float passCompletedAt = -1f;

            public CheckpointSender(byte[] payload) : this(payload, false, 0) { }

            public CheckpointSender(byte[] payload, bool allowDeflate, int maximum)
                : this(payload, allowDeflate ? (CheckpointDeflate.TryCompress(payload, maximum) ?? payload) : payload, PlaintextDigest(payload)) { }

            public CheckpointSender(byte[] payload, byte[] stored, byte[] plaintextDigest)
            {
                bytes = stored;
                rawLength = ReferenceEquals(stored, payload) ? 0 : payload.Length;
                digest = plaintextDigest;
            }

            public static byte[] PlaintextDigest(byte[] payload)
            {
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create()) return sha.ComputeHash(payload);
            }
        }

        private sealed class HostCheckpointBarrier : CheckpointTransferFlow.HostBarrier
        {
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
            internal override int PlayerCount { get { return players.Count; } }
        }

        internal sealed class ClientCheckpointBarrier
        {
            public System.Guid id, host;
            public uint epoch;
            public int floor;
            public byte slot;
            public bool capture, acknowledged;
            public float lastSeen, lastSend;
            public CheckpointSender sender;
        }

        private sealed class CheckpointBarrierReleaseCore
        {
            private HostCheckpointBarrier hostCheckpointBarrier;
            private System.Guid lastClientCheckpoint;

            public HostCheckpointBarrier HostBarrier { get { return hostCheckpointBarrier; } }

            public void BeginHostBarrier(HostCheckpointBarrier barrier) { hostCheckpointBarrier = barrier; }
            public void ReleaseHostBarrier() { hostCheckpointBarrier = null; }
            public bool IsReleasedClientCheckpoint(System.Guid id) { return id == lastClientCheckpoint; }
            public void RememberClientRelease(ClientCheckpointBarrier barrier)
            {
                if (barrier != null) lastClientCheckpoint = barrier.id;
            }
            public void ForgetPreviousSlot() { lastClientCheckpoint = System.Guid.Empty; }
        }

        private readonly CheckpointBarrierReleaseCore checkpointRelease = new CheckpointBarrierReleaseCore();
        private HostCheckpointBarrier hostCheckpointBarrier { get { return checkpointRelease.HostBarrier; } }
        private ClientCheckpointBarrier clientCheckpointBarrier;
        private bool checkpointLoadBypass;
        private long checkpointSenderPasses;
        private long checkpointSenderPassSuppressed;
        private CheckpointTransferAccess CheckpointPort { get { return new CheckpointTransferAccess(this); } }
        private bool CheckpointLocalBlocked { get { return CheckpointTransferFlow.LocalBlocked(CheckpointPort); } }

        private static bool IsCompleteCheckpointPacket(byte[] packet) { return CheckpointTransferFlow.IsCompleteCheckpointPacket(packet); }

        private static byte[] BuildCheckpointPacket(byte kind, byte slot, uint epoch, int floor,
            System.Guid id, System.Guid host, System.Guid process, CheckpointSender sender, int offset, byte cloneSlot = 0)
        {
            return CheckpointTransferFlow.BuildCheckpointPacket(kind, slot, epoch, floor, id, host, process, sender, offset, cloneSlot);
        }

        private static bool ReceiveCheckpointChunk(ref CheckpointReceiver receiver, byte[] packet)
        {
            return CheckpointTransferFlow.ReceiveCheckpointChunk(ref receiver, packet);
        }

        private void SendCheckpointChunks(CheckpointSender sender, byte kind, byte slot, uint epoch, int floor,
            System.Guid id, System.Guid host, System.Guid process, PeerHandle endpoint)
        {
            CheckpointTransferFlow.SendCheckpointChunks(CheckpointPort, sender, kind, slot, epoch, floor, id, host, process, endpoint);
        }

        private bool LocalCheckpointQuiet() { return CheckpointTransferFlow.LocalCheckpointQuiet(CheckpointPort); }
        private bool HostCheckpointQuiet(HostCheckpointBarrier barrier) { return CheckpointTransferFlow.HostCheckpointQuiet(CheckpointPort, barrier); }
        private bool TryBeginHostCheckpoint(FloorDescriptor floor, bool next, string custom)
        {
            return CheckpointTransferFlow.TryBeginHostCheckpoint(CheckpointPort, floor, next, custom);
        }
        private void HandleCheckpointPacket(byte[] packet, PeerHandle source) { CheckpointTransferFlow.HandleCheckpointPacket(CheckpointPort, packet, source); }
        private void ReleaseClientCheckpoint() { CheckpointTransferFlow.ReleaseClientCheckpoint(CheckpointPort); }
        private void TickCheckpointBarrier() { CheckpointTransferFlow.TickCheckpointBarrier(CheckpointPort); }
        private void CancelCheckpointTransactions() { CheckpointTransferFlow.CancelCheckpointTransactions(CheckpointPort); }
        private void CompleteCheckpointBarrier(bool captured) { CheckpointTransferFlow.CompleteCheckpointBarrier(CheckpointPort, captured); }

        // A value port carries no per-tick allocation. Only this side knows native save records,
        // Unity player state and the transport. No writable peer/participant maps escape.
        internal struct CheckpointTransferAccess
        {
            private readonly EtgMultiplayerPlugin owner;
            internal CheckpointTransferAccess(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal const int PlayerLimit = MaxCheckpointPlayerBytes, RestoreLimit = MaxRecoveryBytes;
            internal static void Require(bool valid, string message) { RequireRecovery(valid, message); }

            internal float Now { get { return Time.unscaledTime; } }
            internal bool Enabled { get { return owner.recoveryRuntimeEnabled; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool Started { get { return owner.sessionStarted; } }
            internal uint Epoch { get { return owner.sessionEpoch; } }
            internal byte Slot { get { return owner.mySlot; } }
            internal int Floor { get { return owner.myFloor; } }
            internal System.Guid Identity { get { return owner.participantId; } }
            internal System.Guid Process { get { return owner.connectionProcessId; } }
            internal PeerHandle Endpoint { get { return owner.manualPeer; } }
            internal System.Guid HostIdentity { get { return owner.ParticipantForSlot(0); } }
            internal Peer HostPeer { get { return owner.PeerForSlot(0); } }
            internal bool ContinuationPending { get { return owner.hostContinuationPending; } }
            internal bool ResumeRequired { get { return owner.clientHostResumeRequired; } }
            internal bool RecoveryRequired { get { return owner.clientRecoveryRequired; } }
            internal bool RecoveryBlocked { get { return owner.ClientRecoveryBlocked; } }
            internal bool SequentialPastLocked { get { return owner.IsSequentialPastTransitionLocked(); } }
            internal bool LoadBypass { get { return owner.checkpointLoadBypass; } set { owner.checkpointLoadBypass = value; } }
            internal CheckpointTransferFlow.HostBarrier Host { get { return owner.hostCheckpointBarrier; } }
            internal ClientCheckpointBarrier Client { get { return owner.clientCheckpointBarrier; } set { owner.clientCheckpointBarrier = value; } }
            internal void BeginHost(CheckpointTransferFlow.HostBarrier host) { owner.checkpointRelease.BeginHostBarrier((HostCheckpointBarrier)host); }
            internal void ReleaseHost() { owner.checkpointRelease.ReleaseHostBarrier(); }
            internal bool WasReleased(System.Guid id) { return owner.checkpointRelease.IsReleasedClientCheckpoint(id); }
            internal void RememberRelease(ClientCheckpointBarrier client) { owner.checkpointRelease.RememberClientRelease(client); }

            internal static CheckpointTransferFlow.HostBarrier NewHost(FloorDescriptor floor, bool next, string custom)
            {
                return new HostCheckpointBarrier {
                    id = System.Guid.NewGuid(), floor = floor, next = next, custom = custom, started = Time.unscaledTime
                };
            }

            internal Dictionary<System.Guid, Peer>.ValueCollection Participants { get { return owner.participants.Values; } }
            internal Dictionary<PeerHandle, Peer>.ValueCollection Peers { get { return owner.peers.Values; } }
            internal bool TryGetPeer(PeerHandle handle, out Peer peer) { return owner.peers.TryGetValue(handle, out peer); }
            internal float Timeout(Peer peer) { return owner.EffectivePeerTimeout(peer); }
            internal IPeerCongestionProbe CongestionProbe { get { return owner.activeTransport as IPeerCongestionProbe; } }
            internal bool IsSteam(PeerHandle handle) { return owner.IsSteamPeerHandle(handle); }
            internal SendResult TrySend(byte[] packet, PeerHandle handle) { return owner.TrySendTo(packet, handle); }
            internal void Send(byte[] packet, PeerHandle handle) { owner.SendTo(packet, handle); }
            internal void CountPass() { owner.checkpointSenderPasses++; }
            internal void CountSuppressed() { owner.checkpointSenderPassSuppressed++; }
            internal void Log(string text) { owner.LogBoth(text); }
            internal void HostError(string text) { owner.SetHostCheckpointError(text); }
            internal void ClientError(string text) { owner.SetRecoveryError(text); }
            internal void Protect() { owner.ProtectForRecovery(); }
            internal void Unprotect() { owner.ReleaseRecoveryProtection(); }
            internal void ClearRescues() { owner.rescueChannels.Clear(); }
            internal void ClearRescueTarget() { owner.coopRecoveryInteraction.ClearRescueTarget(); }
            internal void BeginClone(int floor, byte slot) { owner.BeginLocalClone(floor, slot); }
            internal void RestoreChunk(byte[] packet) { owner.HandleHostRestoreChunk(packet); }

            internal bool ClonePending { get { return owner.clonePreparationPending; } }
            internal bool LocalPlayerReady
            {
                get
                {
                    if (!GameManager.HasInstance) return false;
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    return !(player == null || player.inventory == null || player.specRigidbody == null
                        || player.healthHaver == null || player.IsFalling);
                }
            }
            internal bool PendingTransactions
            {
                get { return owner.pendingLocalDrops.Count > 0 || owner.pendingDrops.Count > 0
                    || owner.pendingEnemyHits.Count > 0 || owner.pendingProjectileContacts.Count > 0; }
            }
            internal bool PickupInFlight
            {
                get
                {
                    foreach (NetPickup pickup in owner.netPickupsById.Values)
                        if (pickup.pendingClaim || pickup.pendingShare) return true;
                    return false;
                }
            }
            internal bool AllLocalGrantsCompleted
            {
                get
                {
                    foreach (int id in owner.pickupOutcomes.Keys)
                        if (!owner.completedPickupGrants.Contains(id)) return false;
                    return true;
                }
            }
            internal bool AllPickupsAcknowledged(Dictionary<System.Guid, Peer> roster)
            {
                foreach (PickupOutcome outcome in owner.pickupOutcomes.Values)
                    foreach (System.Guid identity in roster.Keys)
                        if (!outcome.acknowledged.Contains(identity)) return false;
                return true;
            }

            internal bool AcceptUpload(CheckpointTransferFlow.HostBarrier barrier, Peer peer, uint epoch, int floor, byte[] bytes)
            {
                HostCheckpointBarrier host = (HostCheckpointBarrier)barrier;
                if (host.players.ContainsKey(peer.assignedSlot)) return true;
                CheckpointPlayer player = DecodeCheckpointPlayer(bytes);
                if (!NpcCheckpointMatches(player, peer.participantId, (byte)peer.assignedSlot, epoch, floor)) return false;
                host.players.Add(player.slot, player);
                owner.AcceptPlayerVitals(player.slot, player.vitals);
                return true;
            }

            internal CheckpointSender CaptureClient(ClientCheckpointBarrier client)
            {
                CheckpointPlayer player = owner.CaptureCheckpointPlayer(client.floor == 1);
                ValidateNpcCheckpoint(player, client.epoch, client.floor);
                Peer peer = HostPeer;
                return new CheckpointSender(EncodeCheckpointPlayer(player), peer != null && peer.checkpointDeflate, PlayerLimit);
            }

            internal void CaptureHost(CheckpointTransferFlow.HostBarrier barrier)
            {
                HostCheckpointBarrier host = (HostCheckpointBarrier)barrier;
                CheckpointPlayer player = owner.CaptureCheckpointPlayer(host.floor.generation == 1);
                host.players.Add(0, player);
                owner.AcceptPlayerVitals(0, player.vitals);
            }

            internal void StageHost(CheckpointTransferFlow.HostBarrier barrier)
            {
                owner.checkpointHandoff.StageCheckpoint(owner.AssembleHostCheckpoint((HostCheckpointBarrier)barrier));
            }
            internal void FinishCapture() { owner.checkpointHandoff.FinishCapture(); }
            internal void DiscardPending() { owner.checkpointHandoff.DiscardPending(); }
            internal void LoadNative(CheckpointTransferFlow.HostBarrier barrier)
            {
                if (!BossRushRoutes.UsesOrdinaryLoader(barrier.floor.bossRushMode)) InvokeNativeFloorDestination(barrier.floor);
                else if (barrier.next) GameManager.Instance.LoadNextLevel();
                else GameManager.Instance.LoadCustomLevel(barrier.custom);
            }
        }

        private sealed class CheckpointNativeRecords : CheckpointTransferFlow.INpcRecords<CheckpointPlayer, NpcContribution>
        {
            public System.Guid Identity(CheckpointPlayer player) { return player.identity; }
            public byte Slot(CheckpointPlayer player) { return player.slot; }
            public byte[] Journal(CheckpointPlayer player) { return player.npcTransactions; }
            public List<NpcContribution> Records(CheckpointPlayer player) { return player.npcContributions; }
            public uint Epoch(NpcContribution record) { return record.epoch; }
            public int Floor(NpcContribution record) { return record.floor; }
            public void ValidateInventory(CheckpointPlayer player) { ValidateNpcContributionInventory(player.npcContributions, player.identity, player.inventory); }
            public NpcContribution CopyAtEpoch(NpcContribution source, uint epoch)
            {
                NpcContribution copy = CopyNpcContribution(source);
                copy.epoch = epoch;
                return copy;
            }
            public void SetJournalAndCrestEpoch(CheckpointPlayer player, byte[] journal, uint epoch)
            {
                player.npcTransactions = journal;
                if (player.crest != null)
                    foreach (CrestOfferingFrame frame in player.crest.transactions) frame.epoch = epoch;
            }
        }
        private static readonly CheckpointNativeRecords npcTransferRecords = new CheckpointNativeRecords();

        private static void ValidateNpcCheckpoint(CheckpointPlayer player, uint epoch, int destinationFloor)
        {
            CheckpointTransferFlow.ValidateNpcCheckpoint(npcTransferRecords, player, epoch, destinationFloor);
        }
        private static bool NpcCheckpointMatches(CheckpointPlayer player, System.Guid participant, byte slot, uint epoch, int destinationFloor)
        {
            return CheckpointTransferFlow.NpcCheckpointMatches(npcTransferRecords, player, participant, slot, epoch, destinationFloor);
        }
        private static void RebaseNpcCheckpoint(HostCheckpoint checkpoint, uint epoch)
        {
            RequireRecovery(epoch != 0, "Invalid NPC continuation epoch.");
            List<NpcTrade> authority = NpcTradeCodec.DecodeOptional(checkpoint.npcTransactions);
            ValidateNpcTradeCheckpoint(checkpoint);
            checkpoint.npcTransactions = CheckpointTransferFlow.RebaseRoster(npcTransferRecords, checkpoint.players.Values, authority,
                checkpoint.epoch, checkpoint.floor.generation, epoch);
        }
        private static bool HarmlessUnreservedNpcTrade(NpcTrade trade) { return NpcCheckpointTrades.HarmlessUnreserved(trade); }
        private static void ValidateNpcTradeCheckpoint(HostCheckpoint checkpoint)
        {
            RequireRecovery(checkpoint != null && checkpoint.floor != null, "Missing NPC checkpoint authority.");
            List<NpcTrade> authority = NpcCheckpointTrades.ReadAuthority(checkpoint.npcTransactions,
                checkpoint.host, checkpoint.incomeBranch, checkpoint.epoch, checkpoint.floor.generation);
            CheckpointTransferFlow.ValidateNpcRecipients(npcTransferRecords, authority, checkpoint.players.Values);
        }
        private void ValidateNpcCheckpointRestore(CheckpointPlayer player)
        {
            CheckpointTransferFlow.ValidateNpcRestore(npcTransferRecords, player, CheckpointPort);
        }
        private void RestoreNpcCheckpoint(CheckpointPlayer player)
        {
            ValidateNpcCheckpointRestore(player);
            RestoreNpcContributionRecords(player.npcContributions);
            RestoreNpcTradeCheckpoint(player);
        }

        partial void RestoreNpcTradeCheckpoint(CheckpointPlayer player);
    }
}
