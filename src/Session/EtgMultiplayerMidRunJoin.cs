using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    using Port = EtgMultiplayerPlugin.MidRunJoinPort;
    using CoopLife = EtgMultiplayerPlugin.MidRunLife;
    using Peer = EtgMultiplayerPlugin.Peer;
    using NetworkRoom = EtgMultiplayerPlugin.NetworkRoom;
    using ClientGameplayReadiness = EtgMultiplayerPlugin.ClientGameplayReadiness;
    using ReadinessBlockMask = EtgMultiplayerPlugin.ReadinessBlockMask;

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

    // Per-session readiness, ghost presentation and catch-up orchestration. The port borrows
    // native/plugin-owned records only for the duration of the call.
    internal sealed class MidRunJoinFlow
    {
        internal const string MidRunHydrateInput = "etgm-midrun-hydrate";
        // Mid-run join is enabled by default in the host lobby.
        private bool allowMidRunJoin = true;
        private int lastPublishedInRunPeerCount = -1;
        private bool lastPublishedMidRunJoinAllowed;
        private bool localMidRunGhostWaiting;
        private readonly MidRunJoinWarpIntentCore midRunJoinWarpIntent = new MidRunJoinWarpIntentCore();
        private ClientGameplayReadiness clientGameplayReadiness = ClientGameplayReadiness.Handshaking;
        private ReadinessBlockMask clientReadinessBlockMask = ReadinessBlockMask.None;
        private float midRunHydrateLockStartedAt;
        private PlayerController midRunHydrateLockedPlayer;
        private bool midRunHydrateInputHeld;
        private bool midRunHydrateSafeRoomReleased;

        private readonly Action clearLockedPlayerInput;
        private static readonly Action clearPrimaryPlayerInput = ClearPrimaryPlayerInput;

        internal MidRunJoinFlow() { clearLockedPlayerInput = ClearLockedPlayerInput; }
        internal bool Waiting { get { return localMidRunGhostWaiting; } }
        internal MidRunJoinWarpIntentCore WarpIntent { get { return midRunJoinWarpIntent; } }
        internal ClientGameplayReadiness Readiness { get { return clientGameplayReadiness; } }
        internal ReadinessBlockMask BlockMask { get { return clientReadinessBlockMask; } }
        internal PlayerController LockedPlayer { get { return midRunHydrateLockedPlayer; } }
        internal void BeginHostDirectedWait() { localMidRunGhostWaiting = true; }
        internal void EndWait() { localMidRunGhostWaiting = false; }
        internal void PublishDownedRecovery(bool downed, byte reason, int anchorFloor, int floor)
        {
            localMidRunGhostWaiting = downed && reason == Port.LifeReasonMidRunWait && anchorFloor == floor;
        }
        internal void ResetJoinState(bool preserveLocalGhostWait)
        {
            if (!preserveLocalGhostWait) EndWait();
        }

        private void ClearLockedPlayerInput()
        {
            if (midRunHydrateLockedPlayer != null)
                midRunHydrateLockedPlayer.ClearInputOverride(MidRunHydrateInput);
        }

        private static void ClearPrimaryPlayerInput()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null)
                gm.PrimaryPlayer.ClearInputOverride(MidRunHydrateInput);
        }

        internal bool AllowMidRunJoin
        {
            get { return allowMidRunJoin; }
        }

        internal bool MidRunJoinAllowedInCurrentScene(Port port)
        {
            if (!allowMidRunJoin || !port.SessionStarted) return false;
            if (port.CheckpointPending) return false;
            string scene = port.CurrentFloor != null ? port.CurrentFloor.scene : "";
            bool isPast = !string.IsNullOrEmpty(scene) && EtgMultiplayerPlugin.IsPastScene(scene);
            bool inArk = port.InArk;
            bool punchoutActive = port.PunchoutActive;
            return !MidRunJoinRules.IsForbiddenMidRunScene(scene, isPast, inArk,
                port.Ending, TimeTubeCreditsController.IsTimeTubing,
                punchoutActive, port.FloorLoading, port.SettlementPending, port.SettlementFinalized);
        }

        internal void ToggleAllowMidRunJoin(Port port)
        {
            bool preHostMenu = port.PreHostMenu;
            if (port.IsClient || (!port.Hosting && !port.SteamIsHostSide() && !preHostMenu)) return;
            allowMidRunJoin = !allowMidRunJoin;
            port.LogBoth("MIDRUN-TOGGLE: allowMidRunJoin=" + (allowMidRunJoin ? "1" : "0"));
            if (port.SteamHasLobby && port.SteamIsHostSide())
            {
                string phase = port.SessionStarted ? "in_run" : "lobby";
                port.SetSteamRoomJoinable(!port.SessionStarted, phase);
            }
            if (port.MenuVisible) port.LayoutMenuPresentation();
        }

        internal void ResetMidRunJoinState(Port port, bool preserveLocalGhostWait = false)
        {
            lastPublishedInRunPeerCount = -1;
            lastPublishedMidRunJoinAllowed = false;
            ResetJoinState(preserveLocalGhostWait);
            midRunJoinWarpIntent.Reset();
            clientGameplayReadiness = ClientGameplayReadiness.Handshaking;
            clientReadinessBlockMask = ReadinessBlockMask.None;
            ReleaseMidRunHydrateInputLock(port);
            port.CatchUp.Reset(port.Run);
        }

        internal bool HostAllowsNoJournalFallback(Port port, Guid participant)
        {
            return participant != Guid.Empty && !port.Journals.Contains(participant);
        }

        internal void MarkHostCommittedRecoveryJournal(Port port, Guid participant)
        {
            if (participant != Guid.Empty) port.Journals.Add(participant);
        }

        internal void ReleaseMidRunHydrateInputLock(Port port)
        {
            port.Cleanup("locked-player", clearLockedPlayerInput);
            midRunHydrateLockedPlayer = null;
            port.Cleanup("primary-player", clearPrimaryPlayerInput);
            midRunHydrateInputHeld = false;
            midRunHydrateLockStartedAt = 0f;
            midRunHydrateSafeRoomReleased = false;
        }

        internal ClientGameplayReadiness ComputeClientGameplayReadiness(Port port, out ReadinessBlockMask mask)
        {
            mask = ReadinessBlockMask.None;
            if (!port.IsClient || !port.SessionStarted || !port.Connected || port.LocalSlot == 0)
            {
                return ClientGameplayReadiness.Handshaking;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || port.LoadingClientFloor
                || port.CurrentFloor == null || port.FollowedFloor != port.LocalFloor)
            {
                mask |= ReadinessBlockMask.FloorMismatch;
                return ClientGameplayReadiness.LoadingFloor;
            }
            if (port.RecoveryPending)
                mask |= ReadinessBlockMask.RecoveryPending;
            // #2293: 本层已确立（ClientFloorEstablished）后，不再因瞬时掉坑/小地图/NPC 输入锁退回 RestoringState，
            // 避免给客机套上 etgm-midrun-hydrate 硬锁并阻断 CanBeginLocalEquipmentDrop。
            if (port.ExplicitFloorPending)
                mask |= ReadinessBlockMask.ExplicitFloorPending;
            if (midRunJoinWarpIntent.Pending)
                mask |= ReadinessBlockMask.WarpPending;
            if (mask != ReadinessBlockMask.None)
                return ClientGameplayReadiness.RestoringState;
            if (localMidRunGhostWaiting)
                return ClientGameplayReadiness.GhostWait;
            return ClientGameplayReadiness.Ready;
        }

        internal void TickClientGameplayReadiness(Port port)
        {
            if (!port.IsClient)
            {
                if (midRunHydrateInputHeld) ReleaseMidRunHydrateInputLock(port);
                clientGameplayReadiness = port.SessionStarted ? ClientGameplayReadiness.Ready : ClientGameplayReadiness.Handshaking;
                clientReadinessBlockMask = ReadinessBlockMask.None;
                return;
            }
            ReadinessBlockMask nextMask;
            ClientGameplayReadiness next = ComputeClientGameplayReadiness(port, out nextMask);
            if (next != clientGameplayReadiness || nextMask != clientReadinessBlockMask)
            {
                port.LogBoth("CLIENT-READINESS: " + clientGameplayReadiness + " -> " + next + " mask=" + (int)nextMask);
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
                ReleaseMidRunHydrateInputLock(port);
            }
        }

        internal void EnsureMidRunCatchUpRun(Port port)
        {
            port.CatchUp.EnsureRun(port.Run);
        }

        internal void PruneVacatedMidRunJoinSlots(Port port)
        {
            for (int slot = 1; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
            {
                if (!port.CatchUp.IsPending(slot) && !port.CatchUp.IsWaiting(slot)) continue;
                port.CatchUp.BindOrPrune(slot, port.ParticipantForSlot(slot));
            }
        }

        internal void NoteMidRunJoinAdmitted(Port port, int slot)
        {
            if (slot <= 0 || slot > EtgMultiplayerPlugin.MaxPeers) return;
            EnsureMidRunCatchUpRun(port);
            // Admission precedes participant registration. Bind the new owner on the next host tick.
            port.CatchUp.Admit(slot);
            // Only genuine admissions pass here. A reconnect keeps its original cut.
            if (port.Effects.damageCreditJoinWorld != port.Effects.activeItemAnswerGeneration)
            {
                Array.Clear(port.Effects.damageCreditJoinTotals, 0, port.Effects.damageCreditJoinTotals.Length);
                port.Effects.damageCreditJoinWorld = port.Effects.activeItemAnswerGeneration;
            }
            port.Effects.damageCreditJoinTotals[slot] = port.Effects.damageCreditLedgerTotal;
            port.Effects.activeUseLedger.RetireCredit(1 << slot);
            port.RetireActiveItemAnswersForRebind(slot, Guid.Empty);
            port.LogBoth("MIDRUN-ADMIT: slot=" + slot + " floor=" + port.HostFloor);
        }

        internal bool AnyTeamCombatOrBossRoomActive(Port port, PlayerController host, out RoomHandler activeRoom)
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
            foreach (KeyValuePair<int, Peer> pair in port.Peers)
            {
                Peer remote = pair.Value;
                if (remote == null || !remote.hasPos || remote.floor != port.HostFloor) continue;
                CoopLife remoteLife;
                if (port.TryGetLife(pair.Key, out remoteLife) && remoteLife.downed) continue;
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

        internal void TickMidRunJoiners(Port port)
        {
            EnsureMidRunCatchUpRun(port);
            if (port.IsClient || !port.Hosting || !port.SessionStarted || !port.LocalVitalsReady()
                || port.SettlementPending || port.SettlementFinalized) return;
            // Keep Steam SDK joinable flag in sync with combined (Steam + LAN) seats & scene rules during in_run.
            int currentSeats = port.OccupiedRunSeats();
            bool currentMidRunAllowed = MidRunJoinAllowedInCurrentScene(port);
            if (port.SteamHasLobby && port.SteamIsHostSide()
                && (lastPublishedInRunPeerCount != currentSeats || lastPublishedMidRunJoinAllowed != currentMidRunAllowed))
            {
                lastPublishedInRunPeerCount = currentSeats;
                lastPublishedMidRunJoinAllowed = currentMidRunAllowed;
                port.SetSteamRoomJoinable(false, "in_run");
            }
            if (!port.CatchUp.HasWork) return;
            PruneVacatedMidRunJoinSlots(port);
            if (!port.CatchUp.HasWork) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            if (host == null || gm.IsLoadingLevel) return;
            RoomHandler hostRoom = host.CurrentRoom;
            if (hostRoom == null) return;

            RoomHandler activeCombatRoom;
            bool teamCombatActive = AnyTeamCombatOrBossRoomActive(port, host, out activeCombatRoom);

            // 1. Newly arrived mid-run joiners: ghost-wait if any active team room is in combat/boss, else catch-up immediately.
            if (port.CatchUp.HasPending)
            {
                List<int> arrived = null;
                HashSet<int>.Enumerator pending = port.CatchUp.PendingSlots();
                while (pending.MoveNext())
                {
                    int slot = pending.Current;
                    if (!port.CoopSlotConnected(slot)) continue;
                    Peer remote;
                    if (!port.Peers.TryGetValue(slot, out remote) || remote == null) continue;
                    if (!remote.hasPos || remote.floor != port.HostFloor) continue;
                    if (arrived == null) arrived = new List<int>();
                    arrived.Add(slot);
                }
                if (arrived != null)
                {
                    for (int i = 0; i < arrived.Count; i++)
                    {
                        int slot = arrived[i];
                        port.CatchUp.Arrive(slot);
                        if (teamCombatActive)
                        {
                            EnterMidRunGhostWait(port, slot, activeCombatRoom ?? hostRoom, host);
                        }
                        else
                        {
                            GrantMidRunFloorCatchUp(port, slot, hostRoom, host.CenterPosition);
                        }
                    }
                }
            }

            // 2. Ghost-waiting mid-run joiners: auto-revive as soon as all active team combat/boss rooms are clear.
            if (port.CatchUp.HasWaiting)
            {
                List<int> readyToRevive = null;
                HashSet<int>.Enumerator waiting = port.CatchUp.WaitingSlots();
                while (waiting.MoveNext())
                {
                    int slot = waiting.Current;
                    CoopLife life = port.GetLife(slot);
                    RoomHandler watchRoom = life.anchorFloor == port.HostFloor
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
                        port.CatchUp.EndWait(slot);
                        ReleaseMidRunGhostWait(port, slot, port.HostFloor);
                        if (!port.CoopSlotConnected(slot))
                        {
                            Guid participant = port.ParticipantForSlot(slot);
                            if (port.HostFloor >= 2 && participant != Guid.Empty)
                            {
                                port.CatchUp.Defer(slot, participant);
                            }
                            else port.CatchUp.ClearSlot(slot);
                            continue;
                        }
                        CoopLife life = port.GetLife(slot);
                        RoomHandler dropRoom = life.anchorFloor == port.HostFloor
                            ? (life.anchor.GetAbsoluteRoom() ?? hostRoom) : hostRoom;
                        Vector2 dropPos = life.anchor != Vector2.zero ? life.anchor : host.CenterPosition;
                        GrantMidRunFloorCatchUp(port, slot, dropRoom, dropPos);
                    }
                }
            }
        }

        internal static bool IsSafeBossAnchorCell(Dungeon dungeon, DungeonData data, RoomHandler watchRoom, IntVector2 cell)
        {
            if (!IsWalkableHotJoinCell(data, cell)) return false;
            Vector2 center = cell.ToCenterVector2();
            if (dungeon != null && dungeon.ShouldReallyFall(center)) return false;
            return center.GetAbsoluteRoom() == watchRoom;
        }

        internal static Vector2 SelectMidRunGhostWaitAnchor(RoomHandler watchRoom, PlayerController host)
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

        internal void EnterMidRunGhostWait(Port port, int slot, RoomHandler watchRoom, PlayerController host = null)
        {
            CoopLife life = port.GetLife(slot);
            if (!life.downed)
            {
                life.downed = true;
                life.anchor = SelectMidRunGhostWaitAnchor(watchRoom, host);
                life.anchorFloor = port.HostFloor;
                if (!Port.Finite(life.ghostSpeed) || life.ghostSpeed <= 0.01f)
                    life.ghostSpeed = 7f * Port.GhostMovementMultiplier;
                life.SetPhase(Port.LifePhaseDowned, Port.LifeReasonMidRunWait);
                port.RequestBroadcast();
            }
            port.CatchUp.BeginWait(slot);
            port.LogBoth("MIDRUN-GHOST-WAIT: slot=" + slot + " floor=" + port.HostFloor + " anchor=" + life.anchor);
        }

        internal void ReleaseMidRunGhostWait(Port port, int slot, int floor)
        {
            CoopLife life = port.GetLife(slot);
            if (!life.downed || port.SettlementPending || port.SettlementFinalized) return;
            if (life.reason == Port.LifeReasonMidRunWait)
            {
                life.downed = false;
                life.reviveFloor = floor;
                life.revival = CoopRevivalKind.Boss;
                life.progress = 0f;
                life.rescuer = -1;
                life.SetPhase(Port.LifePhaseReviveCommitted, Port.LifeReasonMidRunWait);
                life.committedPublished = false;
                port.BroadcastCoopLife();
                port.LogBoth("MIDRUN-AUTO-REVIVE: slot=" + slot + " floor=" + floor + " deaths=" + life.deaths);
                return;
            }
            if (port.CommitCoopRevival(slot, life.deaths, -1, floor, CoopRevivalKind.Boss))
                port.LogBoth("MIDRUN-AUTO-REVIVE: slot=" + slot + " floor=" + floor);
        }

        // Client-side: when the host authoritatively places a mid-run joiner into ghost spectating
        // mode (because the host/team is currently in a sealed combat/boss room), enter and exit
        // native ghost presentation locally without recording an extra death.
        internal void ApplyHostDirectedGhostWait(Port port)
        {
            if (!port.IsClient || !port.SessionStarted || port.SettlementFinalized || port.LocalSlot <= 0) return;
            CoopLife life;
            if (!port.TryGetLife(port.LocalSlot, out life) || life.Missing || life.identity != port.LocalId) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || gm.IsFoyer || gm.IsLoadingLevel
                || port.LoadingClientFloor || port.FollowedFloor != port.LocalFloor) return;

            if (!port.LocalDowned && life.downed && life.reason == Port.LifeReasonMidRunWait && life.anchorFloor == port.LocalFloor)
            {
                port.RecoverCoopPitFall(player);
                port.AnchorDownedPlayerAt(life.anchor);
                Vector2 spawnPos = SafeHotJoinWarpPosition(life.anchor);
                if (spawnPos != Vector2.zero && (spawnPos - player.CenterPosition).sqrMagnitude > 1f)
                    player.WarpToPoint(spawnPos, false, true);
                RoomHandler targetRoom = spawnPos != Vector2.zero ? spawnPos.GetAbsoluteRoom() : null;
                if (targetRoom != null)
                {
                    port.Explore(targetRoom);
                    if (player.CurrentRoom != targetRoom) player.ForceChangeRoom(targetRoom);
                }
                if (gm.MainCameraController != null)
                    gm.MainCameraController.ForceToPlayerPosition(player);
                port.SampleGhostSpeed(player);
                BeginHostDirectedWait();
                midRunJoinWarpIntent.RetirePending();
                port.ProtectCoopPlayer(player);
                port.SetLocalDowned(true);
                port.ApplyCoopDowningNative(player);
                if (targetRoom != null)
                {
                    port.Explore(targetRoom);
                    port.ShowGhostRoom(targetRoom, player, true);
                }
                port.SetLocalLifePhase(Port.LifePhaseDowned);
                port.LogBoth("MIDRUN-CLIENT-GHOST-WAIT: slot=" + port.LocalSlot + " death=" + port.Deaths + " floor=" + port.LocalFloor + " pos=" + player.CenterPosition);
                return;
            }

            if (port.LocalDowned && (localMidRunGhostWaiting || life.reason == Port.LifeReasonMidRunWait) && !life.downed && life.reviveFloor == port.LocalFloor
                && (life.phase == Port.LifePhaseReviveCommitted || life.phase == Port.LifePhaseRecovering || life.phase == Port.LifePhaseAlive))
            {
                Vector2 targetPos = SafeHotJoinWarpPosition(life.anchor);
                if (targetPos != Vector2.zero && (targetPos - player.CenterPosition).sqrMagnitude > 4f)
                    player.WarpToPoint(targetPos, false, true);
                port.RestoreCoopPlayer(false);
                if (!port.LocalDowned)
                {
                    EndWait();
                    port.SetLocalAliveAndClearRecoveryStart();
                    port.LogBoth("MIDRUN-CLIENT-GHOST-EXIT: slot=" + port.LocalSlot + " death=" + port.Deaths + " floor=" + port.LocalFloor);
                }
            }
        }

        internal void TickClientHotJoinAutoWarp(Port port)
        {
            if (!port.IsClient || !port.SessionStarted || !midRunJoinWarpIntent.Pending || port.LocalDowned || localMidRunGhostWaiting)
                return;
            if (port.LoadingClientFloor || port.FollowedFloor != port.LocalFloor || port.LocalFloor != midRunJoinWarpIntent.Floor)
                return;
            if (port.CurrentFloor != null && port.CurrentFloor.generation == 1
                && port.LocalSlot > 0 && (port.CurrentFloor.lobbyMembers & (1 << port.LocalSlot)) != 0)
            {
                midRunJoinWarpIntent.RetirePending();
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || gm.IsFoyer || gm.IsLoadingLevel || !port.LocalVitalsReady()) return;
            Peer hostRemote;
            if (!port.Peers.TryGetValue(0, out hostRemote) || hostRemote == null
                || !hostRemote.hasPos || hostRemote.floor != port.LocalFloor) return;
            RoomHandler hostRoom = hostRemote.netPos.GetAbsoluteRoom();
            if (hostRoom == null) return;
            if (port.Rooms.Count == 0) return;
            NetworkRoom netRoomState;
            if (port.Rooms.TryGetValue(Port.RoomKey(hostRoom.area.basePosition), out netRoomState))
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
            port.InvalidateDummyRoomFrame();
            port.LogBoth("MIDRUN-CLIENT-WARP: slot=" + port.LocalSlot + " floor=" + port.LocalFloor + " to=" + targetPos);
        }

        internal static Vector2 SafeHotJoinWarpPosition(Vector2 desired)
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

        internal static bool IsWalkableHotJoinCell(DungeonData data, IntVector2 cell)
        {
            return IsWalkableHotJoinCell(data, cell, null);
        }

        internal static bool IsWalkableHotJoinCell(DungeonData data, IntVector2 cell, RoomHandler desiredRoom)
        {
            if (data == null || !data.CheckInBoundsAndValid(cell)) return false;
            CellData cd = data[cell];
            if (cd == null || cd.type != CellType.FLOOR || cd.isOccupied || cd.containsTrap) return false;
            return desiredRoom == null || cell.ToCenterVector2().GetAbsoluteRoom() == desiredRoom;
        }

        internal static PickupObject.ItemQuality QualityFromIndex(int index)
        {
            if (index <= 0) return PickupObject.ItemQuality.D;
            if (index == 1) return PickupObject.ItemQuality.C;
            if (index == 2) return PickupObject.ItemQuality.B;
            return PickupObject.ItemQuality.A;
        }

        internal void GrantMidRunFloorCatchUp(Port port, int slot, RoomHandler room, Vector2 anchorPos)
        {
            EnsureMidRunCatchUpRun(port);
            port.CatchUp.ReleaseOwner(slot);
            int floorNumber = port.HostFloor > 0 ? port.HostFloor : 1;
            MidRunCatchUpPackage pkg = MidRunJoinRules.GetFloorCatchUp(floorNumber);
            if (!pkg.HasRewards) return;

            Guid winner = port.ParticipantForSlot(slot);
            if (winner == Guid.Empty) return;
            if (port.CatchUp.HasGranted(winner, floorNumber))
                return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            RewardManager rewards = gm != null ? gm.RewardManager : null;
            if (host == null || rewards == null) return;

            int totalDirect = pkg.Guns + pkg.Passives;
            if (totalDirect > 0 && !port.HasHostPickupCapacity(totalDirect))
            {
                port.CatchUp.Defer(slot, winner);
                return;
            }
            port.CatchUp.RecordGrant(winner, floorNumber);

            try
            {
                int gunsGranted = 0;
                PickupObject.ItemQuality gunQuality = QualityFromIndex(pkg.GunQualityIndex);
                for (int i = 0; i < pkg.Guns; i++)
                {
                    GameObject gunObj = rewards.GetItemForPlayer(host, rewards.GunsLootTable, gunQuality, null);
                    Gun gunPrefab = gunObj != null ? gunObj.GetComponent<Gun>() : null;
                    if (gunPrefab != null && port.CommitDirectHostPickup(gunPrefab, (byte)slot, anchorPos))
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
                    if (passivePrefab != null && port.CommitDirectHostPickup(passivePrefab, (byte)slot, anchorPos))
                        passivesGranted++;
                }


                port.LogBoth("MIDRUN-CATCHUP: slot=" + slot + " floor=" + floorNumber
                    + " guns=" + gunsGranted + "/" + pkg.Guns + " (direct)"
                    + " passives=" + passivesGranted + "/" + pkg.Passives + " (direct)"
                    + " keys=0 (shared)");
            }
            catch (Exception error)
            {
                port.LogBoth("MIDRUN-CATCHUP-ERROR: slot=" + slot + " " + error.GetType().Name + ": " + error.Message);
            }
        }
    }
}
