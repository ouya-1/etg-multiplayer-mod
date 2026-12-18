using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public struct MidRunCatchUpPackage
    {
        public int Guns;
        public int Passives;
        public int GunQualityIndex;     // 0=D, 1=C, 2=B, 3=A
        public int PassiveQualityIndex; // 0=D, 1=C, 2=B, 3=A
        public int Shells;
        public int Keys;

        public bool HasRewards
        {
            get { return Guns > 0 || Passives > 0 || Shells > 0 || Keys > 0; }
        }
    }

    // Pure, UnityEngine-free rules for mid-run join behavior:
    // 1) If the host's room is sealed / in combat / boss room, the late joiner enters ghost
    //    spectating mode and auto-revives once the room or boss is cleared.
    // 2) Once alive on the floor, grant a modest floor-scaled catch-up package so late joiners
    //    are not stuck with starter gear on deeper chambers.
    public static class MidRunJoinRules
    {
        public static bool ShouldEnterGhostWait(bool roomSealed, bool hasActiveEnemies, bool inBossRoom)
        {
            return roomSealed || hasActiveEnemies || inBossRoom;
        }

        public static bool ShouldAutoReviveGhostWait(bool roomSealed, bool hasActiveEnemies)
        {
            return !roomSealed && !hasActiveEnemies;
        }

        public static bool IsForbiddenMidRunScene(string scene, bool isPastScene, bool inArk,
            bool endingWatchdog, bool isTimeTubing, bool punchoutActive, bool floorLoading,
            bool settlementPending, bool settlementFinalized)
        {
            if (string.IsNullOrEmpty(scene) || isPastScene || inArk || endingWatchdog
                || isTimeTubing || punchoutActive || floorLoading
                || settlementPending || settlementFinalized)
                return true;
            if (string.Equals(scene, "tt_endtimes", StringComparison.OrdinalIgnoreCase))
                return true;
            return false;
        }

        public static MidRunCatchUpPackage GetFloorCatchUp(int floorNumber)
        {
            // Retroactive shells are granted via HandleCoinBaseline so Souls/Shells stays single-authority.
            if (floorNumber <= 1)
                return new MidRunCatchUpPackage { Guns = 0, Passives = 0, GunQualityIndex = 0, PassiveQualityIndex = 0, Shells = 0, Keys = 0 };
            if (floorNumber == 2)
                return new MidRunCatchUpPackage { Guns = 1, Passives = 0, GunQualityIndex = 1, PassiveQualityIndex = 1, Shells = 0, Keys = 0 };
            if (floorNumber == 3)
                return new MidRunCatchUpPackage { Guns = 1, Passives = 1, GunQualityIndex = 2, PassiveQualityIndex = 1, Shells = 0, Keys = 0 };
            if (floorNumber == 4)
                return new MidRunCatchUpPackage { Guns = 1, Passives = 1, GunQualityIndex = 3, PassiveQualityIndex = 2, Shells = 0, Keys = 0 };
            return new MidRunCatchUpPackage { Guns = 1, Passives = 2, GunQualityIndex = 3, PassiveQualityIndex = 2, Shells = 0, Keys = 0 };
        }
    }

    public partial class EtgMultiplayerPlugin
    {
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
                return PacketInput.Exact(data, offset, length);
            }

            internal static bool Identity(byte[] packet)
            {
                return IsCompleteIdentityPacket(packet);
            }

            internal static bool Checkpoint(byte[] packet)
            {
                return IsCompleteCheckpointPacket(packet);
            }

            internal static Guid ReadParticipantId(byte[] data, int offset)
            {
                return EtgMultiplayerPlugin.ReadParticipantId(data, offset);
            }
        }

        private enum ClientGameplayReadiness
        {
            Handshaking = 0,
            LoadingFloor = 1,
            RestoringState = 2,
            GhostWait = 3,
            Ready = 4
        }

        [Flags]
        private enum ReadinessBlockMask
        {
            None = 0,
            FloorMismatch = 1,
            RecoveryPending = 2,
            ExplicitFloorPending = 4,
            WarpPending = 8
        }

        private const string MidRunHydrateInput = "etgm-midrun-hydrate";
        // User-requested default: mid-run join enabled by default in host lobby.
        private bool allowMidRunJoin = true;
        private int lastPublishedInRunPeerCount = -1;
        private bool lastPublishedMidRunJoinAllowed;
        private sealed class MidRunGhostWaitFlagCore
        {
            private bool localMidRunGhostWaiting;
            internal bool Waiting { get { return localMidRunGhostWaiting; } }

            internal void BeginHostDirectedWait() { localMidRunGhostWaiting = true; }
            internal void EndWait() { localMidRunGhostWaiting = false; }

            internal void PublishDownedRecovery(CoopLife original, int floor)
            {
                localMidRunGhostWaiting = original.downed && original.reason == LifeReasonMidRunWait
                    && original.anchorFloor == floor;
            }

            internal void ResetJoinState(bool preserveLocalGhostWait)
            {
                if (!preserveLocalGhostWait) EndWait();
            }
        }

        private readonly MidRunGhostWaitFlagCore midRunGhostWait = new MidRunGhostWaitFlagCore();
        private bool localMidRunGhostWaiting { get { return midRunGhostWait.Waiting; } }
        private readonly MidRunJoinWarpIntentCore midRunJoinWarpIntent = new MidRunJoinWarpIntentCore();
        private ClientGameplayReadiness clientGameplayReadiness = ClientGameplayReadiness.Handshaking;
        private ReadinessBlockMask clientReadinessBlockMask = ReadinessBlockMask.None;
        private float midRunHydrateLockStartedAt;
        private PlayerController midRunHydrateLockedPlayer;
        private bool midRunHydrateInputHeld;
        private bool midRunHydrateSafeRoomReleased;
        private readonly HashSet<Guid> hostCommittedRecoveryJournals = new HashSet<Guid>();
        private readonly EtgMultiplayerMidRunCatchUpState midRunCatchUpState = new EtgMultiplayerMidRunCatchUpState();

        internal bool AllowMidRunJoin
        {
            get { return allowMidRunJoin; }
        }

        internal bool MidRunJoinAllowedInCurrentScene()
        {
            if (!allowMidRunJoin || !sessionStarted) return false;
            if (hostCheckpointBarrier != null || hostContinuationPending) return false;
            string scene = currentFloorDescriptor != null ? currentFloorDescriptor.scene : "";
            bool isPast = !string.IsNullOrEmpty(scene) && IsPastScene(scene);
            bool inArk = pastSceneArk != null;
            bool punchoutActive = IsParallelPunchoutActive()
                || (minigameAuthority != null && minigameAuthority.IsActive);
            return !MidRunJoinRules.IsForbiddenMidRunScene(scene, isPast, inArk,
                hostEndingWatchdogActive, TimeTubeCreditsController.IsTimeTubing,
                punchoutActive, hostFloorLoading, settlementPending, settlementFinalized);
        }

        private void ToggleAllowMidRunJoin()
        {
            bool preHostMenu = networkMenuView == NetworkMenuView.SteamCreate
                || networkMenuView == NetworkMenuView.Choose;
            if (IsClient || (!hosting && !SteamIsHostSide() && !preHostMenu)) return;
            allowMidRunJoin = !allowMidRunJoin;
            LogBoth("MIDRUN-TOGGLE: allowMidRunJoin=" + (allowMidRunJoin ? "1" : "0"));
            if (SteamHasLobby && SteamIsHostSide())
            {
                string phase = sessionStarted ? "in_run" : "lobby";
                SetSteamRoomJoinable(!sessionStarted, phase);
            }
            if (networkMenu != null && networkMenu.IsVisible) LayoutMenuPresentation();
        }

        private void ResetMidRunJoinState(bool preserveLocalGhostWait = false)
        {
            lastPublishedInRunPeerCount = -1;
            lastPublishedMidRunJoinAllowed = false;
            midRunGhostWait.ResetJoinState(preserveLocalGhostWait);
            midRunJoinWarpIntent.Reset();
            clientGameplayReadiness = ClientGameplayReadiness.Handshaking;
            clientReadinessBlockMask = ReadinessBlockMask.None;
            ReleaseMidRunHydrateInputLock();
            midRunCatchUpState.Reset(runId);
        }

        internal bool HostAllowsNoJournalFallback(Guid participant)
        {
            return participant != Guid.Empty && !hostCommittedRecoveryJournals.Contains(participant);
        }

        internal void MarkHostCommittedRecoveryJournal(Guid participant)
        {
            if (participant != Guid.Empty) hostCommittedRecoveryJournals.Add(participant);
        }

        private void ReleaseMidRunHydrateInputLock()
        {
            RunCleanupStepIsolated("midrun", "locked-player", delegate
            {
                if (midRunHydrateLockedPlayer != null)
                    midRunHydrateLockedPlayer.ClearInputOverride(MidRunHydrateInput);
            });
            midRunHydrateLockedPlayer = null;
            RunCleanupStepIsolated("midrun", "primary-player", delegate
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.PrimaryPlayer != null)
                    gm.PrimaryPlayer.ClearInputOverride(MidRunHydrateInput);
            });
            midRunHydrateInputHeld = false;
            midRunHydrateLockStartedAt = 0f;
            midRunHydrateSafeRoomReleased = false;
        }

        private ClientGameplayReadiness ComputeClientGameplayReadiness(out ReadinessBlockMask mask)
        {
            mask = ReadinessBlockMask.None;
            if (!IsClient || !sessionStarted || !TransportReady || !HasManualPeer
                || link != LinkState.Connected || mySlot == 0)
            {
                return ClientGameplayReadiness.Handshaking;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || clientLoadingFloor != null
                || currentFloorDescriptor == null || lastFollowedFloor != myFloor)
            {
                mask |= ReadinessBlockMask.FloorMismatch;
                return ClientGameplayReadiness.LoadingFloor;
            }
            if (clientRecoveryRequired || clientHostResumeRequired)
                mask |= ReadinessBlockMask.RecoveryPending;
            // #2293: 本层已确立（ClientFloorEstablished）后，不再因瞬时掉坑/小地图/NPC 输入锁退回 RestoringState，
            // 避免给客机套上 etgm-midrun-hydrate 硬锁并阻断 CanBeginLocalEquipmentDrop。
            if (!ExplicitFloorRecoveryReady() && !ClientFloorEstablished())
                mask |= ReadinessBlockMask.ExplicitFloorPending;
            if (midRunJoinWarpIntent.Pending)
                mask |= ReadinessBlockMask.WarpPending;
            if (mask != ReadinessBlockMask.None)
                return ClientGameplayReadiness.RestoringState;
            if (localMidRunGhostWaiting)
                return ClientGameplayReadiness.GhostWait;
            return ClientGameplayReadiness.Ready;
        }

        private void TickClientGameplayReadiness()
        {
            if (!IsClient)
            {
                if (midRunHydrateInputHeld) ReleaseMidRunHydrateInputLock();
                clientGameplayReadiness = sessionStarted ? ClientGameplayReadiness.Ready : ClientGameplayReadiness.Handshaking;
                clientReadinessBlockMask = ReadinessBlockMask.None;
                return;
            }
            ReadinessBlockMask nextMask;
            ClientGameplayReadiness next = ComputeClientGameplayReadiness(out nextMask);
            if (next != clientGameplayReadiness || nextMask != clientReadinessBlockMask)
            {
                LogBoth("CLIENT-READINESS: " + clientGameplayReadiness + " -> " + next + " mask=" + (int)nextMask);
                clientGameplayReadiness = next;
                clientReadinessBlockMask = nextMask;
            }
            bool shouldHoldLock = next == ClientGameplayReadiness.RestoringState;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (shouldHoldLock && player != null && gm != null && !gm.IsFoyer && !gm.IsLoadingLevel)
            {
                if (midRunHydrateSafeRoomReleased && midRunHydrateLockedPlayer == null)
                {
                    // Safe-room movement safeguard already released for this wait window.
                }
                else if (!midRunHydrateInputHeld || midRunHydrateLockedPlayer != player)
                {
                    if (midRunHydrateLockedPlayer != null && midRunHydrateLockedPlayer != player)
                        midRunHydrateLockedPlayer.ClearInputOverride(MidRunHydrateInput);
                    midRunHydrateSafeRoomReleased = false;
                    player.SetInputOverride(MidRunHydrateInput);
                    midRunHydrateLockedPlayer = player;
                    midRunHydrateInputHeld = true;
                    if (midRunHydrateLockStartedAt <= 0f) midRunHydrateLockStartedAt = Time.unscaledTime;
                }
                else if (Time.unscaledTime - midRunHydrateLockStartedAt >= 6.0f)
                {
                    // Safe-room movement safeguard: release movement input override after 6s while
                    // active-item and drop gates remain blocked until ClientGameplayReadiness.Ready.
                    RoomHandler room = player.CurrentRoom;
                    bool inSafeRoom = room != null && !room.IsSealed
                        && !room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
                    if (inSafeRoom)
                    {
                        player.ClearInputOverride(MidRunHydrateInput);
                        midRunHydrateLockedPlayer = null;
                        midRunHydrateSafeRoomReleased = true;
                    }
                }
            }
            else if (midRunHydrateInputHeld || midRunHydrateSafeRoomReleased)
            {
                ReleaseMidRunHydrateInputLock();
            }
        }

        private void EnsureMidRunCatchUpRun()
        {
            midRunCatchUpState.EnsureRun(runId);
        }

        private void PruneVacatedMidRunJoinSlots()
        {
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!midRunCatchUpState.IsPending(slot) && !midRunCatchUpState.IsWaiting(slot)) continue;
                midRunCatchUpState.BindOrPrune(slot, ParticipantForSlot(slot));
            }
        }

        private void NoteMidRunJoinAdmitted(int slot)
        {
            if (slot <= 0 || slot > MaxPeers) return;
            EnsureMidRunCatchUpRun();
            // Admission precedes participant registration. Bind the new owner on the next host tick.
            midRunCatchUpState.Admit(slot);
            // Only genuine admissions pass here. A reconnect keeps its original cut.
            if (activeEffectsState.damageCreditJoinWorld != activeEffectsState.activeItemAnswerGeneration)
            {
                Array.Clear(activeEffectsState.damageCreditJoinTotals, 0, activeEffectsState.damageCreditJoinTotals.Length);
                activeEffectsState.damageCreditJoinWorld = activeEffectsState.activeItemAnswerGeneration;
            }
            activeEffectsState.damageCreditJoinTotals[slot] = activeEffectsState.damageCreditLedgerTotal;
            activeEffectsState.activeUseLedger.RetireCredit(1 << slot);
            RetireActiveItemAnswersForRebind(slot, Guid.Empty);
            LogBoth("MIDRUN-ADMIT: slot=" + slot + " floor=" + hostFloorCounter);
        }

        private bool AnyTeamCombatOrBossRoomActive(PlayerController host, out RoomHandler activeRoom)
        {
            activeRoom = host != null ? host.CurrentRoom : null;
            if (activeRoom != null)
            {
                bool sealedRoom = activeRoom.IsSealed;
                bool activeEnemies = activeRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
                bool bossRoom = activeRoom.area != null
                    && activeRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
                bool bossActive = bossRoom && (sealedRoom || activeEnemies);
                if (MidRunJoinRules.ShouldEnterGhostWait(sealedRoom, activeEnemies, bossActive))
                    return true;
            }
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                Peer remote = pair.Value;
                if (remote == null || !remote.hasPos || remote.floor != hostFloorCounter) continue;
                CoopLife remoteLife;
                if (coopLives.TryGetValue(pair.Key, out remoteLife) && remoteLife.downed) continue;
                RoomHandler room = remote.netPos.GetAbsoluteRoom();
                if (room == null) continue;
                bool sealedRoom = room.IsSealed;
                bool activeEnemies = room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
                bool bossRoom = room.area != null
                    && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
                bool bossActive = bossRoom && (sealedRoom || activeEnemies);
                if (MidRunJoinRules.ShouldEnterGhostWait(sealedRoom, activeEnemies, bossActive))
                {
                    activeRoom = room;
                    return true;
                }
            }
            return false;
        }

        private void TickMidRunJoiners()
        {
            EnsureMidRunCatchUpRun();
            if (IsClient || !hosting || !sessionStarted || !LocalVitalsReady()
                || settlementPending || settlementFinalized) return;
            // Keep Steam SDK joinable flag in sync with combined (Steam + LAN) seats & scene rules during in_run.
            int currentSeats = OccupiedRunSeats();
            bool currentMidRunAllowed = MidRunJoinAllowedInCurrentScene();
            if (SteamHasLobby && SteamIsHostSide()
                && (lastPublishedInRunPeerCount != currentSeats || lastPublishedMidRunJoinAllowed != currentMidRunAllowed))
            {
                lastPublishedInRunPeerCount = currentSeats;
                lastPublishedMidRunJoinAllowed = currentMidRunAllowed;
                SetSteamRoomJoinable(false, "in_run");
            }
            if (!midRunCatchUpState.HasWork) return;
            PruneVacatedMidRunJoinSlots();
            if (!midRunCatchUpState.HasWork) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            if (host == null || gm.IsLoadingLevel) return;
            RoomHandler hostRoom = host.CurrentRoom;
            if (hostRoom == null) return;

            RoomHandler activeCombatRoom;
            bool teamCombatActive = AnyTeamCombatOrBossRoomActive(host, out activeCombatRoom);

            // 1. Newly arrived mid-run joiners: ghost-wait if any active team room is in combat/boss, else catch-up immediately.
            if (midRunCatchUpState.HasPending)
            {
                List<int> arrived = null;
                HashSet<int>.Enumerator pending = midRunCatchUpState.PendingSlots();
                while (pending.MoveNext())
                {
                    int slot = pending.Current;
                    if (!CoopSlotConnected(slot)) continue;
                    Peer remote;
                    if (!remotePlayers.TryGetValue(slot, out remote) || remote == null) continue;
                    if (!remote.hasPos || remote.floor != hostFloorCounter) continue;
                    if (arrived == null) arrived = new List<int>();
                    arrived.Add(slot);
                }
                if (arrived != null)
                {
                    for (int i = 0; i < arrived.Count; i++)
                    {
                        int slot = arrived[i];
                        midRunCatchUpState.Arrive(slot);
                        if (teamCombatActive)
                        {
                            EnterMidRunGhostWait(slot, activeCombatRoom ?? hostRoom, host);
                        }
                        else
                        {
                            GrantMidRunFloorCatchUp(slot, hostRoom, host.CenterPosition);
                        }
                    }
                }
            }

            // 2. Ghost-waiting mid-run joiners: auto-revive as soon as all active team combat/boss rooms are clear.
            if (midRunCatchUpState.HasWaiting)
            {
                List<int> readyToRevive = null;
                HashSet<int>.Enumerator waiting = midRunCatchUpState.WaitingSlots();
                while (waiting.MoveNext())
                {
                    int slot = waiting.Current;
                    CoopLife life = GetCoopLife(slot);
                    RoomHandler watchRoom = life.anchorFloor == hostFloorCounter
                        ? (life.anchor.GetAbsoluteRoom() ?? hostRoom) : hostRoom;
                    bool watchSealed = watchRoom.IsSealed;
                    bool watchEnemies = watchRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
                    if (!teamCombatActive && MidRunJoinRules.ShouldAutoReviveGhostWait(watchSealed, watchEnemies))
                    {
                        if (readyToRevive == null) readyToRevive = new List<int>();
                        readyToRevive.Add(slot);
                    }
                }
                if (readyToRevive != null)
                {
                    for (int i = 0; i < readyToRevive.Count; i++)
                    {
                        int slot = readyToRevive[i];
                        midRunCatchUpState.EndWait(slot);
                        ReleaseMidRunGhostWait(slot, hostFloorCounter);
                        if (!CoopSlotConnected(slot))
                        {
                            Guid participant = ParticipantForSlot(slot);
                            if (hostFloorCounter >= 2 && participant != Guid.Empty)
                            {
                                midRunCatchUpState.Defer(slot, participant);
                            }
                            else midRunCatchUpState.ClearSlot(slot);
                            continue;
                        }
                        CoopLife life = GetCoopLife(slot);
                        RoomHandler dropRoom = life.anchorFloor == hostFloorCounter
                            ? (life.anchor.GetAbsoluteRoom() ?? hostRoom) : hostRoom;
                        Vector2 dropPos = life.anchor != Vector2.zero ? life.anchor : host.CenterPosition;
                        GrantMidRunFloorCatchUp(slot, dropRoom, dropPos);
                    }
                }
            }
        }

        private static bool IsSafeBossAnchorCell(Dungeon dungeon, DungeonData data, RoomHandler watchRoom, IntVector2 cell)
        {
            if (!IsWalkableHotJoinCell(data, cell)) return false;
            Vector2 center = cell.ToCenterVector2();
            if (dungeon != null && dungeon.ShouldReallyFall(center)) return false;
            return center.GetAbsoluteRoom() == watchRoom;
        }

        private static Vector2 SelectMidRunGhostWaitAnchor(RoomHandler watchRoom, PlayerController host)
        {
            if (watchRoom == null)
                return host != null ? SafeHotJoinWarpPosition(host.CenterPosition) : Vector2.zero;
            bool isBossRoom = watchRoom.area != null
                && watchRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
            if (!isBossRoom)
            {
                Vector2 desired = host != null && host.CurrentRoom == watchRoom
                    ? host.CenterPosition : watchRoom.GetCenterCell().ToCenterVector2();
                return SafeHotJoinWarpPosition(desired);
            }

            IntVector2 rewardCell = watchRoom.GetCenterCell();
            if (watchRoom.OverrideBossPedestalLocation.HasValue)
                rewardCell = watchRoom.OverrideBossPedestalLocation.Value;
            else if (watchRoom.area != null && !watchRoom.area.IsProceduralRoom
                && watchRoom.area.runtimePrototypeData != null
                && watchRoom.area.runtimePrototypeData.rewardChestSpawnPosition != IntVector2.NegOne)
                rewardCell = watchRoom.area.basePosition + watchRoom.area.runtimePrototypeData.rewardChestSpawnPosition;
            Vector2 rewardCenter = rewardCell.ToCenterVector2();

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            DungeonData data = dungeon != null ? dungeon.data : null;
            if (data == null)
                return watchRoom.GetCenterCell().ToCenterVector2();

            Vector2 roomCenter = watchRoom.GetCenterCell().ToCenterVector2();
            if (watchRoom.connectedDoors != null)
            {
                for (int d = 0; d < watchRoom.connectedDoors.Count; d++)
                {
                    DungeonDoorController door = watchRoom.connectedDoors[d];
                    if (door == null) continue;
                    RoomHandler otherRoom = door.upstreamRoom == watchRoom ? door.downstreamRoom : door.upstreamRoom;
                    if (otherRoom != null && otherRoom.area != null
                        && otherRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.EXIT)
                        continue;
                    Vector2 doorPos = door.transform.position.XY();
                    Vector2 inward = roomCenter - doorPos;
                    if (inward.sqrMagnitude < 0.01f) continue;
                    inward.Normalize();
                    for (int step = 2; step <= 4; step++)
                    {
                        Vector2 probeWorld = doorPos + inward * step;
                        IntVector2 baseCell = new IntVector2(Mathf.FloorToInt(probeWorld.x), Mathf.FloorToInt(probeWorld.y));
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            for (int dy = -1; dy <= 1; dy++)
                            {
                                IntVector2 candidateCell = new IntVector2(baseCell.x + dx, baseCell.y + dy);
                                if (!IsSafeBossAnchorCell(dungeon, data, watchRoom, candidateCell)) continue;
                                Vector2 candidatePos = candidateCell.ToCenterVector2();
                                if (Vector2.Distance(candidatePos, rewardCenter) >= 5.0f)
                                    return candidatePos;
                            }
                        }
                    }
                }
            }

            if (watchRoom.Cells != null)
            {
                float bestScore = -1f;
                Vector2 bestPos = Vector2.zero;
                for (int i = 0; i < watchRoom.Cells.Count; i++)
                {
                    IntVector2 cell = watchRoom.Cells[i];
                    if (!IsSafeBossAnchorCell(dungeon, data, watchRoom, cell)) continue;
                    Vector2 pos = cell.ToCenterVector2();
                    float dist = Vector2.Distance(pos, rewardCenter);
                    bool openNeighbors = IsWalkableHotJoinCell(data, cell + IntVector2.Left)
                        && IsWalkableHotJoinCell(data, cell + IntVector2.Right)
                        && IsWalkableHotJoinCell(data, cell + IntVector2.Up)
                        && IsWalkableHotJoinCell(data, cell + IntVector2.Down);
                    float score = dist + (openNeighbors ? 100f : 0f);
                    if (dist >= 5.0f && score > bestScore)
                    {
                        bestScore = score;
                        bestPos = pos;
                    }
                    else if (bestScore < 100f && dist > bestScore)
                    {
                        bestScore = dist;
                        bestPos = pos;
                    }
                }
                if (bestPos != Vector2.zero) return bestPos;
            }

            return SafeHotJoinWarpPosition(roomCenter);
        }

        private void EnterMidRunGhostWait(int slot, RoomHandler watchRoom, PlayerController host = null)
        {
            CoopLife life = GetCoopLife(slot);
            if (!life.downed)
            {
                life.downed = true;
                life.anchor = SelectMidRunGhostWaitAnchor(watchRoom, host);
                life.anchorFloor = hostFloorCounter;
                if (!IsFinite(life.ghostSpeed) || life.ghostSpeed <= 0.01f)
                    life.ghostSpeed = 7f * GhostMovementMultiplier;
                SetLifePhase(life, LifePhaseDowned, LifeReasonMidRunWait);
                coopLifeReplication.RequestBroadcast();
            }
            midRunCatchUpState.BeginWait(slot);
            LogBoth("MIDRUN-GHOST-WAIT: slot=" + slot + " floor=" + hostFloorCounter + " anchor=" + life.anchor);
        }

        private void ReleaseMidRunGhostWait(int slot, int floor)
        {
            CoopLife life = GetCoopLife(slot);
            if (!life.downed || settlementPending || settlementFinalized) return;
            if (life.reason == LifeReasonMidRunWait)
            {
                life.downed = false;
                life.reviveFloor = floor;
                life.revival = CoopRevivalKind.Boss;
                life.progress = 0f;
                life.rescuer = -1;
                SetLifePhase(life, LifePhaseReviveCommitted, LifeReasonMidRunWait);
                life.committedPublished = false;
                BroadcastCoopLife();
                LogBoth("MIDRUN-AUTO-REVIVE: slot=" + slot + " floor=" + floor + " deaths=" + life.deaths);
                return;
            }
            if (CommitCoopRevival(slot, life.deaths, -1, floor, CoopRevivalKind.Boss))
                LogBoth("MIDRUN-AUTO-REVIVE: slot=" + slot + " floor=" + floor);
        }

        // Client-side: when the host authoritatively places a mid-run joiner into ghost spectating
        // mode (because the host/team is currently in a sealed combat/boss room), enter and exit
        // native ghost presentation locally without recording an extra death.
        private void ApplyHostDirectedGhostWait()
        {
            if (!IsClient || !sessionStarted || settlementFinalized || mySlot <= 0) return;
            CoopLife life;
            if (!coopLives.TryGetValue(mySlot, out life) || life == null || life.identity != participantId) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || gm.IsFoyer || gm.IsLoadingLevel
                || clientLoadingFloor != null || lastFollowedFloor != myFloor) return;

            if (!localDowned && life.downed && life.reason == LifeReasonMidRunWait && life.anchorFloor == myFloor)
            {
                RecoverCoopPitFall(player);
                coopLifeReplication.AnchorDownedPlayerAt(life.anchor);
                Vector2 spawnPos = SafeHotJoinWarpPosition(life.anchor);
                if (spawnPos != Vector2.zero && (spawnPos - player.CenterPosition).sqrMagnitude > 1f)
                    player.WarpToPoint(spawnPos, false, true);
                RoomHandler targetRoom = spawnPos != Vector2.zero ? spawnPos.GetAbsoluteRoom() : null;
                if (targetRoom != null)
                {
                    ghostExploredRooms.Add(targetRoom);
                    if (player.CurrentRoom != targetRoom) player.ForceChangeRoom(targetRoom);
                }
                if (gm.MainCameraController != null)
                    gm.MainCameraController.ForceToPlayerPosition(player);
                localRecoveryVitals.SampleGhostSpeed(player);
                midRunGhostWait.BeginHostDirectedWait();
                midRunJoinWarpIntent.RetirePending();
                ProtectCoopPlayer(player);
                SetLocalDowned(true);
                ApplyCoopDowningNative(player, null);
                if (targetRoom != null)
                {
                    ghostExploredRooms.Add(targetRoom);
                    ShowGhostRoom(targetRoom, player, true);
                }
                SetLocalLifePhase(LifePhaseDowned);
                LogBoth("MIDRUN-CLIENT-GHOST-WAIT: slot=" + mySlot + " death=" + localVitals.deaths + " floor=" + myFloor + " pos=" + player.CenterPosition);
                return;
            }

            if (localDowned && (localMidRunGhostWaiting || life.reason == LifeReasonMidRunWait) && !life.downed && life.reviveFloor == myFloor
                && (life.phase == LifePhaseReviveCommitted || life.phase == LifePhaseRecovering || life.phase == LifePhaseAlive))
            {
                Vector2 targetPos = SafeHotJoinWarpPosition(life.anchor);
                if (targetPos != Vector2.zero && (targetPos - player.CenterPosition).sqrMagnitude > 4f)
                    player.WarpToPoint(targetPos, false, true);
                RestoreCoopPlayer(false);
                if (!localDowned)
                {
                    midRunGhostWait.EndWait();
                    SetLocalAliveAndClearRecoveryStart();
                    LogBoth("MIDRUN-CLIENT-GHOST-EXIT: slot=" + mySlot + " death=" + localVitals.deaths + " floor=" + myFloor);
                }
            }
        }

        private void TickClientHotJoinAutoWarp()
        {
            if (!IsClient || !sessionStarted || !midRunJoinWarpIntent.Pending || localDowned || localMidRunGhostWaiting)
                return;
            if (clientLoadingFloor != null || lastFollowedFloor != myFloor || myFloor != midRunJoinWarpIntent.Floor)
                return;
            if (currentFloorDescriptor != null && currentFloorDescriptor.generation == 1
                && mySlot > 0 && (currentFloorDescriptor.lobbyMembers & (1 << mySlot)) != 0)
            {
                midRunJoinWarpIntent.RetirePending();
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || gm.IsFoyer || gm.IsLoadingLevel || !LocalVitalsReady()) return;
            Peer hostRemote;
            if (!remotePlayers.TryGetValue(0, out hostRemote) || hostRemote == null
                || !hostRemote.hasPos || hostRemote.floor != myFloor) return;
            RoomHandler hostRoom = hostRemote.netPos.GetAbsoluteRoom();
            if (hostRoom == null) return;
            if (networkRooms.Count == 0) return;
            NetworkRoom netRoomState;
            if (networkRooms.TryGetValue(NetworkRoomKey(hostRoom.area.basePosition), out netRoomState))
            {
                if ((netRoomState.flags & 1) != 0 || netRoomState.enemies > 0) return;
            }
            else if (hostRoom.IsSealed || hostRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
            {
                return;
            }
            Vector2 targetPos = SafeHotJoinWarpPosition(hostRemote.netPos);
            player.WarpToPoint(targetPos, false, true);
            if (player.CurrentRoom != hostRoom) player.ForceChangeRoom(hostRoom);
            if (gm.MainCameraController != null) gm.MainCameraController.ForceToPlayerPosition(player);
            midRunJoinWarpIntent.RetirePending();
            enemyReplicaAdmission.InvalidateDummyRoomFrame();
            LogBoth("MIDRUN-CLIENT-WARP: slot=" + mySlot + " floor=" + myFloor + " to=" + targetPos);
        }

        private static Vector2 SafeHotJoinWarpPosition(Vector2 desired)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon == null || dungeon.data == null) return desired;
            RoomHandler desiredRoom = desired.GetAbsoluteRoom();
            IntVector2 baseCell = new IntVector2(Mathf.FloorToInt(desired.x), Mathf.FloorToInt(desired.y));
            if (IsWalkableHotJoinCell(dungeon.data, baseCell, desiredRoom)) return desired;
            for (int radius = 1; radius <= 4; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Mathf.Abs(dx) != radius && Mathf.Abs(dy) != radius) continue;
                        IntVector2 probe = new IntVector2(baseCell.x + dx, baseCell.y + dy);
                        if (IsWalkableHotJoinCell(dungeon.data, probe, desiredRoom))
                            return probe.ToCenterVector2();
                    }
                }
            }
            if (desiredRoom != null)
            {
                IntVector2? clearSpot = desiredRoom.GetRandomVisibleClearSpot(1, 1);
                if (clearSpot.HasValue) return clearSpot.Value.ToCenterVector2();
            }
            return desired;
        }

        private static bool IsWalkableHotJoinCell(DungeonData data, IntVector2 cell)
        {
            return IsWalkableHotJoinCell(data, cell, null);
        }

        private static bool IsWalkableHotJoinCell(DungeonData data, IntVector2 cell, RoomHandler desiredRoom)
        {
            if (data == null || !data.CheckInBoundsAndValid(cell)) return false;
            CellData cd = data[cell];
            if (cd == null || cd.type != CellType.FLOOR || cd.isOccupied || cd.containsTrap) return false;
            return desiredRoom == null || cell.ToCenterVector2().GetAbsoluteRoom() == desiredRoom;
        }

        private static PickupObject.ItemQuality QualityFromIndex(int index)
        {
            if (index <= 0) return PickupObject.ItemQuality.D;
            if (index == 1) return PickupObject.ItemQuality.C;
            if (index == 2) return PickupObject.ItemQuality.B;
            return PickupObject.ItemQuality.A;
        }

        private void GrantMidRunFloorCatchUp(int slot, RoomHandler room, Vector2 anchorPos)
        {
            EnsureMidRunCatchUpRun();
            midRunCatchUpState.ReleaseOwner(slot);
            int floorNumber = hostFloorCounter > 0 ? hostFloorCounter : 1;
            MidRunCatchUpPackage pkg = MidRunJoinRules.GetFloorCatchUp(floorNumber);
            if (!pkg.HasRewards) return;

            Guid winner = ParticipantForSlot(slot);
            if (winner == Guid.Empty) return;
            if (midRunCatchUpState.HasGranted(winner, floorNumber))
                return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            RewardManager rewards = gm != null ? gm.RewardManager : null;
            if (host == null || rewards == null) return;

            int totalDirect = pkg.Guns + pkg.Passives;
            if (totalDirect > 0 && !HasHostPickupCapacity(totalDirect))
            {
                midRunCatchUpState.Defer(slot, winner);
                return;
            }
            midRunCatchUpState.RecordGrant(winner, floorNumber);

            try
            {
                int gunsGranted = 0;
                PickupObject.ItemQuality gunQuality = QualityFromIndex(pkg.GunQualityIndex);
                for (int i = 0; i < pkg.Guns; i++)
                {
                    GameObject gunObj = rewards.GetItemForPlayer(host, rewards.GunsLootTable, gunQuality, null);
                    Gun gunPrefab = gunObj != null ? gunObj.GetComponent<Gun>() : null;
                    if (gunPrefab != null && CommitDirectHostPickup(gunPrefab, (byte)slot, anchorPos))
                        gunsGranted++;
                }

                int passivesGranted = 0;
                PickupObject.ItemQuality passiveQuality = QualityFromIndex(pkg.PassiveQualityIndex);
                for (int i = 0; i < pkg.Passives; i++)
                {
                    PickupObject passivePrefab = null;
                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        GameObject itemObj = rewards.GetItemForPlayer(host, rewards.ItemsLootTable, passiveQuality, null);
                        if (itemObj == null) continue;
                        PassiveItem candidatePassive = itemObj.GetComponent<PassiveItem>();
                        if (candidatePassive != null)
                        {
                            passivePrefab = candidatePassive;
                            break;
                        }
                        if (passivePrefab == null) passivePrefab = itemObj.GetComponent<PickupObject>();
                    }
                    if (passivePrefab != null && CommitDirectHostPickup(passivePrefab, (byte)slot, anchorPos))
                        passivesGranted++;
                }


                LogBoth("MIDRUN-CATCHUP: slot=" + slot + " floor=" + floorNumber
                    + " guns=" + gunsGranted + "/" + pkg.Guns + " (direct)"
                    + " passives=" + passivesGranted + "/" + pkg.Passives + " (direct)"
                    + " keys=0 (shared)");
            }
            catch (Exception error)
            {
                LogBoth("MIDRUN-CATCHUP-ERROR: slot=" + slot + " " + error.GetType().Name + ": " + error.Message);
            }
        }
    }
}
