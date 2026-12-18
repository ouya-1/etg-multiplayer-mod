using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallGhostEquipmentHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DualWieldSynergyProcessor), "CheckStatus"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostDualWieldPrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostCompanionLutePrefix"));
        }

        public static bool GhostDualWieldPrefix(Gun ___m_gun, PlayerController ___m_cachedPlayer)
        {
            PlayerController player = ___m_cachedPlayer;
            if (player == null && ___m_gun != null) player = ___m_gun.CurrentOwner as PlayerController;
            return player == null || !IsNetworkGhost(player);
        }

        public static void GhostCompanionLutePrefix(PlayerController ___m_owner,
            ref bool ___m_hasLuteBuff, ref GameObject ___m_luteOverheadVfx)
        {
            if (___m_owner == null || !IsNetworkGhost(___m_owner)) return;
            if (___m_luteOverheadVfx != null) UnityEngine.Object.Destroy(___m_luteOverheadVfx);
            ___m_luteOverheadVfx = null;
            ___m_hasLuteBuff = false;
        }

        // Supply the session domain with host-owned wire definitions and exact-array readers.
        internal static class SessionPacketAccess
        {
            internal const byte MsgHeartbeat = EtgMultiplayerPlugin.MsgHeartbeat;
            internal const byte MsgLeaveSession = EtgMultiplayerPlugin.MsgLeaveSession;
            internal const byte MsgRestartFoyer = EtgMultiplayerPlugin.MsgRestartFoyer;
            internal const byte MsgSlotAssign = EtgMultiplayerPlugin.MsgSlotAssign;
            internal const byte MsgSessionStart = EtgMultiplayerPlugin.MsgSessionStart;
            internal const byte MsgFloorSync = EtgMultiplayerPlugin.MsgFloorSync;
            internal const byte MsgIdentity = EtgMultiplayerPlugin.MsgIdentity;
            internal const byte MsgRoster = EtgMultiplayerPlugin.MsgRoster;
            internal const byte MsgReject = EtgMultiplayerPlugin.MsgReject;
            internal const byte MsgHello = EtgMultiplayerPlugin.MsgHello;
            internal const byte MsgRecoveryHandshake = EtgMultiplayerPlugin.MsgRecoveryHandshake;
            internal const byte MsgCheckpoint = EtgMultiplayerPlugin.MsgCheckpoint;
            internal const byte MsgLobbyReady = EtgMultiplayerPlugin.MsgLobbyReady;
            internal const byte MsgLobbyState = EtgMultiplayerPlugin.MsgLobbyState;
            internal const byte MsgLobbyAck = EtgMultiplayerPlugin.MsgLobbyAck;
            internal const byte MsgLobbyName = EtgMultiplayerPlugin.MsgLobbyName;
            internal const byte MsgLobbyFoyerReady = EtgMultiplayerPlugin.MsgLobbyFoyerReady;
            internal const byte MsgLobbyGameplayBegin = EtgMultiplayerPlugin.MsgLobbyGameplayBegin;
            internal const byte MsgLobbyKick = EtgMultiplayerPlugin.MsgLobbyKick;
            internal const byte MsgSettlement = EtgMultiplayerPlugin.MsgSettlement;
            internal const byte MsgSettlementAck = EtgMultiplayerPlugin.MsgSettlementAck;
            internal const byte MsgFinalStatsReady = EtgMultiplayerPlugin.MsgFinalStatsReady;
            internal const byte MsgFoyerShortcutSync = EtgMultiplayerPlugin.MsgFoyerShortcutSync;
            internal const byte RejectReasonRemoved = EtgMultiplayerPlugin.RejectReasonRemoved;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int RecoveryHandshakeSize = EtgMultiplayerPlugin.RecoveryHandshakeSize;
            internal const int SettlementHeaderSize = EtgMultiplayerPlugin.SettlementHeaderSize;
            internal const int SettlementRecordSize = EtgMultiplayerPlugin.SettlementRecordSize;
            internal const int SettlementProtocolOffset = EtgMultiplayerPlugin.SettlementProtocolOffset;
            internal const int SettlementAckSize = EtgMultiplayerPlugin.SettlementAckSize;

            internal static byte[] Exact(byte[] data, int offset, int length)
            {
                return EtgMultiplayer.PacketInput.Exact(data, offset, length);
            }

            internal static bool Identity(byte[] packet)
            {
                return IsCompleteIdentityPacket(packet);
            }

            internal static bool Checkpoint(byte[] packet)
            {
                return IsCompleteCheckpointPacket(packet);
            }

            internal static System.Guid ReadParticipantId(byte[] data, int offset)
            {
                return EtgMultiplayerPlugin.ReadParticipantId(data, offset);
            }
        }

        internal enum ClientGameplayReadiness
        {
            Handshaking = 0,
            LoadingFloor = 1,
            RestoringState = 2,
            GhostWait = 3,
            Ready = 4
        }

        [System.Flags]
        internal enum ReadinessBlockMask
        {
            None = 0,
            FloorMismatch = 1,
            RecoveryPending = 2,
            ExplicitFloorPending = 4,
            WarpPending = 8
        }

        private const string MidRunHydrateInput = EtgMultiplayer.MidRunJoinFlow.MidRunHydrateInput;

        // Preserve the recovery bridge's native CoopLife signature. Each plugin owns exactly one flow.
        private sealed class MidRunGhostWaitFlagCore
        {
            internal readonly EtgMultiplayer.MidRunJoinFlow Flow = new EtgMultiplayer.MidRunJoinFlow();
            internal bool Waiting { get { return Flow.Waiting; } }
            internal void BeginHostDirectedWait() { Flow.BeginHostDirectedWait(); }
            internal void EndWait() { Flow.EndWait(); }
            internal void PublishDownedRecovery(CoopLife original, int floor)
            {
                Flow.PublishDownedRecovery(original.downed, original.reason, original.anchorFloor, floor);
            }
            internal void ResetJoinState(bool preserveLocalGhostWait) { Flow.ResetJoinState(preserveLocalGhostWait); }
        }

        private readonly MidRunGhostWaitFlagCore midRunGhostWait = new MidRunGhostWaitFlagCore();
        private EtgMultiplayer.MidRunJoinFlow MidRunJoin { get { return midRunGhostWait.Flow; } }
        private bool localMidRunGhostWaiting { get { return midRunGhostWait.Waiting; } }
        private EtgMultiplayer.MidRunJoinWarpIntentCore midRunJoinWarpIntent { get { return MidRunJoin.WarpIntent; } }
        private bool allowMidRunJoin { get { return MidRunJoin.AllowMidRunJoin; } }
        private ClientGameplayReadiness clientGameplayReadiness { get { return MidRunJoin.Readiness; } }
        private ReadinessBlockMask clientReadinessBlockMask { get { return MidRunJoin.BlockMask; } }
        private PlayerController midRunHydrateLockedPlayer { get { return MidRunJoin.LockedPlayer; } }

        // CacheCensus enumerates these fields by reflection. The flow uses these very same ledgers.
        private readonly System.Collections.Generic.HashSet<System.Guid> hostCommittedRecoveryJournals = new System.Collections.Generic.HashSet<System.Guid>();
        private readonly EtgMultiplayer.EtgMultiplayerMidRunCatchUpState midRunCatchUpState = new EtgMultiplayer.EtgMultiplayerMidRunCatchUpState();

        // Non-allocating handle to the private lifecycle row; reads/writes go to the original instance.
        internal struct MidRunLife
        {
            private readonly CoopLife life;
            private MidRunLife(CoopLife value) { life = value; }
            internal static MidRunLife Get(EtgMultiplayerPlugin owner, int slot) { return new MidRunLife(owner.GetCoopLife(slot)); }
            internal static bool TryGet(EtgMultiplayerPlugin owner, int slot, out MidRunLife result)
            {
                CoopLife value;
                bool found = owner.coopLives.TryGetValue(slot, out value);
                result = new MidRunLife(value);
                return found;
            }
            internal bool Missing { get { return life == null; } }
            internal System.Guid identity { get { return life.identity; } }
            internal int deaths { get { return life.deaths; } }
            internal bool downed { get { return life.downed; } set { life.downed = value; } }
            internal UnityEngine.Vector2 anchor { get { return life.anchor; } set { life.anchor = value; } }
            internal int anchorFloor { get { return life.anchorFloor; } set { life.anchorFloor = value; } }
            internal float ghostSpeed { get { return life.ghostSpeed; } set { life.ghostSpeed = value; } }
            internal int reviveFloor { get { return life.reviveFloor; } set { life.reviveFloor = value; } }
            internal EtgMultiplayer.CoopRevivalKind revival { get { return life.revival; } set { life.revival = value; } }
            internal float progress { get { return life.progress; } set { life.progress = value; } }
            internal int rescuer { get { return life.rescuer; } set { life.rescuer = value; } }
            internal byte reason { get { return life.reason; } }
            internal byte phase { get { return life.phase; } }
            internal bool committedPublished { get { return life.committedPublished; } set { life.committedPublished = value; } }
            internal void SetPhase(byte phase, byte reason) { EtgMultiplayerPlugin.SetLifePhase(life, phase, reason); }
        }

        internal struct MidRunJoinPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal MidRunJoinPort(EtgMultiplayerPlugin plugin) { owner = plugin; }
            internal const byte LifeReasonMidRunWait = EtgMultiplayerPlugin.LifeReasonMidRunWait;
            internal const byte LifePhaseDowned = EtgMultiplayerPlugin.LifePhaseDowned;
            internal const byte LifePhaseReviveCommitted = EtgMultiplayerPlugin.LifePhaseReviveCommitted;
            internal const byte LifePhaseRecovering = EtgMultiplayerPlugin.LifePhaseRecovering;
            internal const byte LifePhaseAlive = EtgMultiplayerPlugin.LifePhaseAlive;
            internal const float GhostMovementMultiplier = EtgMultiplayerPlugin.GhostMovementMultiplier;
            internal static bool Finite(float value) { return EtgMultiplayerPlugin.IsFinite(value); }
            internal static int RoomKey(IntVector2 origin) { return EtgMultiplayerPlugin.NetworkRoomKey(origin); }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool CheckpointPending { get { return owner.hostCheckpointBarrier != null || owner.hostContinuationPending; } }
            internal EtgMultiplayerPlugin.FloorDescriptor CurrentFloor { get { return owner.currentFloorDescriptor; } }
            internal bool InArk { get { return owner.pastSceneArk != null; } }
            internal bool PunchoutActive { get { return owner.IsParallelPunchoutActive() || (owner.minigameAuthority != null && owner.minigameAuthority.IsActive); } }
            internal bool Ending { get { return owner.hostEndingWatchdogActive; } }
            internal bool FloorLoading { get { return owner.hostFloorLoading; } }
            internal bool SettlementPending { get { return owner.settlementPending; } }
            internal bool SettlementFinalized { get { return owner.settlementFinalized; } }
            internal bool PreHostMenu { get { return owner.networkMenuView == NetworkMenuView.SteamCreate || owner.networkMenuView == NetworkMenuView.Choose; } }
            internal bool SteamHasLobby { get { return owner.SteamHasLobby; } }
            internal bool MenuVisible { get { return owner.networkMenu != null && owner.networkMenu.IsVisible; } }
            internal System.Guid Run { get { return owner.runId; } }
            internal System.Collections.Generic.HashSet<System.Guid> Journals { get { return owner.hostCommittedRecoveryJournals; } }
            internal EtgMultiplayer.EtgMultiplayerMidRunCatchUpState CatchUp { get { return owner.midRunCatchUpState; } }
            internal bool Connected { get { return owner.TransportReady && owner.HasManualPeer && owner.link == EtgMultiplayer.LinkState.Connected; } }
            internal byte LocalSlot { get { return owner.mySlot; } }
            internal bool LoadingClientFloor { get { return owner.clientLoadingFloor != null; } }
            internal int FollowedFloor { get { return owner.lastFollowedFloor; } }
            internal int LocalFloor { get { return owner.myFloor; } }
            internal bool RecoveryPending { get { return owner.clientRecoveryRequired || owner.clientHostResumeRequired; } }
            internal bool ExplicitFloorPending { get { return !owner.ExplicitFloorRecoveryReady() && !owner.ClientFloorEstablished(); } }
            internal EtgMultiplayer.EtgMultiplayerActiveEffectsState Effects { get { return owner.activeEffectsState; } }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal System.Collections.Generic.Dictionary<int, EtgMultiplayerPlugin.Peer> Peers { get { return owner.remotePlayers; } }
            internal System.Guid LocalId { get { return owner.participantId; } }
            internal bool LocalDowned { get { return owner.localDowned; } }
            internal int Deaths { get { return owner.localVitals.deaths; } }
            internal System.Collections.Generic.Dictionary<int, EtgMultiplayerPlugin.NetworkRoom> Rooms { get { return owner.networkRooms; } }

            internal bool SteamIsHostSide() { return owner.SteamIsHostSide(); }
            internal void SetSteamRoomJoinable(bool joinable, string phase) { owner.SetSteamRoomJoinable(joinable, phase); }
            internal void LayoutMenuPresentation() { owner.LayoutMenuPresentation(); }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal void Cleanup(string domain, System.Action action) { owner.RunCleanupStepIsolated("midrun", domain, action); }
            internal System.Guid ParticipantForSlot(int slot) { return owner.ParticipantForSlot(slot); }
            internal void RetireActiveItemAnswersForRebind(int slot, System.Guid participant) { owner.RetireActiveItemAnswersForRebind(slot, participant); }
            internal bool LocalVitalsReady() { return owner.LocalVitalsReady(); }
            internal int OccupiedRunSeats() { return owner.OccupiedRunSeats(); }
            internal bool CoopSlotConnected(int slot) { return owner.CoopSlotConnected(slot); }
            internal MidRunLife GetLife(int slot) { return MidRunLife.Get(owner, slot); }
            internal bool TryGetLife(int slot, out MidRunLife life) { return MidRunLife.TryGet(owner, slot, out life); }
            internal void RequestBroadcast() { owner.coopLifeReplication.RequestBroadcast(); }
            internal void BroadcastCoopLife() { owner.BroadcastCoopLife(); }
            internal bool CommitCoopRevival(int slot, int deaths, int rescuer, int floor, EtgMultiplayer.CoopRevivalKind kind) { return owner.CommitCoopRevival(slot, deaths, rescuer, floor, kind); }
            internal void RecoverCoopPitFall(PlayerController player) { owner.RecoverCoopPitFall(player); }
            internal void AnchorDownedPlayerAt(UnityEngine.Vector2 anchor) { owner.coopLifeReplication.AnchorDownedPlayerAt(anchor); }
            internal void Explore(Dungeonator.RoomHandler room) { owner.ghostExploredRooms.Add(room); }
            internal void SampleGhostSpeed(PlayerController player) { owner.localRecoveryVitals.SampleGhostSpeed(player); }
            internal void ProtectCoopPlayer(PlayerController player) { owner.ProtectCoopPlayer(player); }
            internal void SetLocalDowned(bool downed) { owner.SetLocalDowned(downed); }
            internal void ApplyCoopDowningNative(PlayerController player) { owner.ApplyCoopDowningNative(player, null); }
            internal void ShowGhostRoom(Dungeonator.RoomHandler room, PlayerController player, bool restoring) { owner.ShowGhostRoom(room, player, restoring); }
            internal void SetLocalLifePhase(byte phase) { owner.SetLocalLifePhase(phase); }
            internal void RestoreCoopPlayer(bool heal) { owner.RestoreCoopPlayer(heal); }
            internal void SetLocalAliveAndClearRecoveryStart() { owner.SetLocalAliveAndClearRecoveryStart(); }
            internal void InvalidateDummyRoomFrame() { owner.enemyReplicaAdmission.InvalidateDummyRoomFrame(); }
            internal bool HasHostPickupCapacity(int needed) { return owner.HasHostPickupCapacity(needed); }
            internal bool CommitDirectHostPickup(PickupObject prefab, byte slot, UnityEngine.Vector2 pos) { return owner.CommitDirectHostPickup(prefab, slot, pos); }
        }

        private EtgMultiplayerPlugin.MidRunJoinPort MidRunPort { get { return new EtgMultiplayerPlugin.MidRunJoinPort(this); } }
        internal bool AllowMidRunJoin { get { return MidRunJoin.AllowMidRunJoin; } }
        internal bool MidRunJoinAllowedInCurrentScene() { return MidRunJoin.MidRunJoinAllowedInCurrentScene(MidRunPort); }
        private void ToggleAllowMidRunJoin() { MidRunJoin.ToggleAllowMidRunJoin(MidRunPort); }
        private void ResetMidRunJoinState(bool preserveLocalGhostWait = false) { MidRunJoin.ResetMidRunJoinState(MidRunPort, preserveLocalGhostWait); }
        internal bool HostAllowsNoJournalFallback(System.Guid participant) { return MidRunJoin.HostAllowsNoJournalFallback(MidRunPort, participant); }
        internal void MarkHostCommittedRecoveryJournal(System.Guid participant) { MidRunJoin.MarkHostCommittedRecoveryJournal(MidRunPort, participant); }
        private void ReleaseMidRunHydrateInputLock() { MidRunJoin.ReleaseMidRunHydrateInputLock(MidRunPort); }
        private ClientGameplayReadiness ComputeClientGameplayReadiness(out ReadinessBlockMask mask) { return MidRunJoin.ComputeClientGameplayReadiness(MidRunPort, out mask); }
        private void TickClientGameplayReadiness() { MidRunJoin.TickClientGameplayReadiness(MidRunPort); }
        private void EnsureMidRunCatchUpRun() { MidRunJoin.EnsureMidRunCatchUpRun(MidRunPort); }
        private void PruneVacatedMidRunJoinSlots() { MidRunJoin.PruneVacatedMidRunJoinSlots(MidRunPort); }
        private void NoteMidRunJoinAdmitted(int slot) { MidRunJoin.NoteMidRunJoinAdmitted(MidRunPort, slot); }
        private bool AnyTeamCombatOrBossRoomActive(PlayerController host, out Dungeonator.RoomHandler activeRoom) { return MidRunJoin.AnyTeamCombatOrBossRoomActive(MidRunPort, host, out activeRoom); }
        private void TickMidRunJoiners() { MidRunJoin.TickMidRunJoiners(MidRunPort); }
        private static bool IsSafeBossAnchorCell(Dungeonator.Dungeon dungeon, Dungeonator.DungeonData data, Dungeonator.RoomHandler watchRoom, IntVector2 cell) { return EtgMultiplayer.MidRunJoinFlow.IsSafeBossAnchorCell(dungeon, data, watchRoom, cell); }
        private static UnityEngine.Vector2 SelectMidRunGhostWaitAnchor(Dungeonator.RoomHandler watchRoom, PlayerController host) { return EtgMultiplayer.MidRunJoinFlow.SelectMidRunGhostWaitAnchor(watchRoom, host); }
        private void EnterMidRunGhostWait(int slot, Dungeonator.RoomHandler watchRoom, PlayerController host = null) { MidRunJoin.EnterMidRunGhostWait(MidRunPort, slot, watchRoom, host); }
        private void ReleaseMidRunGhostWait(int slot, int floor) { MidRunJoin.ReleaseMidRunGhostWait(MidRunPort, slot, floor); }
        private void ApplyHostDirectedGhostWait() { MidRunJoin.ApplyHostDirectedGhostWait(MidRunPort); }
        private void TickClientHotJoinAutoWarp() { MidRunJoin.TickClientHotJoinAutoWarp(MidRunPort); }
        private static UnityEngine.Vector2 SafeHotJoinWarpPosition(UnityEngine.Vector2 desired) { return EtgMultiplayer.MidRunJoinFlow.SafeHotJoinWarpPosition(desired); }
        private static bool IsWalkableHotJoinCell(Dungeonator.DungeonData data, IntVector2 cell) { return EtgMultiplayer.MidRunJoinFlow.IsWalkableHotJoinCell(data, cell); }
        private static bool IsWalkableHotJoinCell(Dungeonator.DungeonData data, IntVector2 cell, Dungeonator.RoomHandler desiredRoom) { return EtgMultiplayer.MidRunJoinFlow.IsWalkableHotJoinCell(data, cell, desiredRoom); }
        private static PickupObject.ItemQuality QualityFromIndex(int index) { return EtgMultiplayer.MidRunJoinFlow.QualityFromIndex(index); }
        private void GrantMidRunFloorCatchUp(int slot, Dungeonator.RoomHandler room, UnityEngine.Vector2 anchorPos) { MidRunJoin.GrantMidRunFloorCatchUp(MidRunPort, slot, room, anchorPos); }

        private const byte MsgPlayerCosmic = PlayerCosmicWire.Message;

        internal sealed class PlayerCosmicView
        {
            internal Peer Owner;
            internal uint Binding;
            internal PlayerCosmicWire.Frame Frame;
            internal readonly PlayerCosmicVisual Visual = new PlayerCosmicVisual();
        }

        internal sealed class PlayerCosmicTailState
        {
            public readonly System.Collections.Generic.Dictionary<int, PlayerCosmicView> playerCosmicViews = new System.Collections.Generic.Dictionary<int, PlayerCosmicView>();
            public PlayerCosmicWire.Frame playerCosmicLast;
            public uint playerCosmicSequence;
            public float playerCosmicNextSend;
        }

        private readonly PlayerCosmicTailState playerCosmicTailState = new PlayerCosmicTailState();
        private Texture2D playerCosmicTexture;

        internal struct PlayerCosmicPort
        {
            private readonly EtgMultiplayerPlugin p;
            internal PlayerCosmicPort(EtgMultiplayerPlugin owner) { p = owner; }
            internal PlayerCosmicTailState State { get { return p.playerCosmicTailState; } }
            internal Texture2D Texture { get { return p.playerCosmicTexture; } set { p.playerCosmicTexture = value; } }
            internal bool Ready { get { return p.sessionStarted && p.LocalVitalsReady(); } }
            internal byte LocalSlot { get { return p.IsClient ? p.mySlot : (byte)0; } }
            internal uint Binding { get { return p.currentEnvelopeBinding; } }
            internal byte Revision { get { return ProtocolRevision; } }
            internal float Heartbeat { get { return GameplayHeartbeatInterval; } }
            internal Peer FindPeer(int slot) { return p.PlayerShotPeer(slot); }
            internal void Send(byte[] data) { if (p.IsClient) p.SendWorldPacket(data, p.manualPeer); else p.BroadcastWorldPacket(data); }
            internal void Relay(byte[] data, Peer peer) { p.RelayWrappedPoseForOrigin(data, (ushort)p.hostFloorCounter, peer); }
            internal tk2dBaseSprite Body(int slot)
            {
                GameObject ghost;
                return p.ghosts.TryGetValue(slot, out ghost) && ghost != null ? p.BodySpriteFor(slot, ghost) : null;
            }
            internal void RestoreShader(int slot, PlayerCosmicVisual visual)
            {
                Shader cached;
                if (p.metalSkinOriginalShader.TryGetValue(slot, out cached) && cached == visual.AppliedShader)
                    p.metalSkinOriginalShader[slot] = visual.OriginalShader;
            }
            internal bool GhostShip(int slot) { return p.ghostShips.Contains(slot); }
        }

        private Texture2D ResolvePlayerCosmicTexture() { return PlayerCosmicReplication.ResolvePlayerCosmicTexture(new PlayerCosmicPort(this)); }
        private PlayerCosmicWire.Frame CapturePlayerCosmic(PlayerController player) { return PlayerCosmicReplication.CapturePlayerCosmic(new PlayerCosmicPort(this), player); }
        private void TickPlayerCosmicSource() { PlayerCosmicReplication.TickPlayerCosmicSource(new PlayerCosmicPort(this)); }
        private void HandlePlayerCosmicUplink(byte[] packet, Peer connection) { PlayerCosmicReplication.HandlePlayerCosmicUplink(new PlayerCosmicPort(this), packet, connection); }
        private void ReceivePlayerCosmic(byte[] packet) { PlayerCosmicReplication.ReceivePlayerCosmic(new PlayerCosmicPort(this), packet); }
        private void TickPlayerCosmicBodies() { PlayerCosmicReplication.TickPlayerCosmicBodies(new PlayerCosmicPort(this)); }
        private void ReleasePlayerCosmicBody(int slot) { PlayerCosmicReplication.ReleasePlayerCosmicBody(new PlayerCosmicPort(this), slot); }
        private void ClearPlayerCosmicSlot(int slot) { PlayerCosmicReplication.ClearPlayerCosmicSlot(new PlayerCosmicPort(this), slot); }
        private void ClearPlayerCosmic() { PlayerCosmicReplication.ClearPlayerCosmic(new PlayerCosmicPort(this)); }
    }
}
