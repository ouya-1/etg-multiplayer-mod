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
                return new MidRunCatchUpPackage { Guns = 1, Passives = 0, GunQualityIndex = 1, PassiveQualityIndex = 1, Shells = 0, Keys = 1 };
            if (floorNumber == 3)
                return new MidRunCatchUpPackage { Guns = 1, Passives = 1, GunQualityIndex = 2, PassiveQualityIndex = 1, Shells = 0, Keys = 1 };
            if (floorNumber == 4)
                return new MidRunCatchUpPackage { Guns = 1, Passives = 1, GunQualityIndex = 3, PassiveQualityIndex = 2, Shells = 0, Keys = 2 };
            return new MidRunCatchUpPackage { Guns = 1, Passives = 2, GunQualityIndex = 3, PassiveQualityIndex = 2, Shells = 0, Keys = 2 };
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // User-requested default: mid-run join enabled by default in host lobby.
        private bool allowMidRunJoin = true;
        private int lastPublishedInRunPeerCount = -1;
        private bool lastPublishedMidRunJoinAllowed;
        private bool localMidRunGhostWaiting;
        private bool clientHotJoinWarpPending;
        private int clientHotJoinWarpFloor;
        private readonly HashSet<int> midRunGhostWaitSlots = new HashSet<int>();
        private readonly HashSet<int> midRunCatchUpPendingSlots = new HashSet<int>();
        private readonly HashSet<int> midRunCatchUpGrantedSlots = new HashSet<int>();

        internal bool AllowMidRunJoin
        {
            get { return allowMidRunJoin; }
        }

        internal bool MidRunJoinAllowedInCurrentScene()
        {
            if (!allowMidRunJoin || !sessionStarted) return false;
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

        private void ResetMidRunJoinState()
        {
            lastPublishedInRunPeerCount = -1;
            lastPublishedMidRunJoinAllowed = false;
            localMidRunGhostWaiting = false;
            clientHotJoinWarpPending = false;
            clientHotJoinWarpFloor = 0;
            midRunGhostWaitSlots.Clear();
            midRunCatchUpPendingSlots.Clear();
            midRunCatchUpGrantedSlots.Clear();
        }

        private void NoteMidRunJoinAdmitted(int slot)
        {
            if (slot <= 0 || slot > MaxPeers) return;
            midRunCatchUpGrantedSlots.Remove(slot);
            midRunGhostWaitSlots.Remove(slot);
            midRunCatchUpPendingSlots.Add(slot);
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
                if (MidRunJoinRules.ShouldEnterGhostWait(sealedRoom, activeEnemies, bossRoom))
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
                if (MidRunJoinRules.ShouldEnterGhostWait(sealedRoom, activeEnemies, bossRoom))
                {
                    activeRoom = room;
                    return true;
                }
            }
            return false;
        }

        private void TickMidRunJoiners()
        {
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
            if (midRunCatchUpPendingSlots.Count == 0 && midRunGhostWaitSlots.Count == 0) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            if (host == null || gm.IsLoadingLevel) return;
            RoomHandler hostRoom = host.CurrentRoom;
            if (hostRoom == null) return;

            RoomHandler activeCombatRoom;
            bool teamCombatActive = AnyTeamCombatOrBossRoomActive(host, out activeCombatRoom);

            // 1. Newly arrived mid-run joiners: ghost-wait if any active team room is in combat/boss, else catch-up immediately.
            if (midRunCatchUpPendingSlots.Count > 0)
            {
                List<int> arrived = null;
                foreach (int slot in midRunCatchUpPendingSlots)
                {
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
                        midRunCatchUpPendingSlots.Remove(slot);
                        if (teamCombatActive)
                        {
                            EnterMidRunGhostWait(slot, activeCombatRoom ?? hostRoom);
                        }
                        else
                        {
                            GrantMidRunFloorCatchUp(slot, hostRoom, host.CenterPosition);
                        }
                    }
                }
            }

            // 2. Ghost-waiting mid-run joiners: auto-revive as soon as all active team combat/boss rooms are clear.
            if (midRunGhostWaitSlots.Count > 0)
            {
                List<int> readyToRevive = null;
                foreach (int slot in midRunGhostWaitSlots)
                {
                    if (!CoopSlotConnected(slot))
                    {
                        if (readyToRevive == null) readyToRevive = new List<int>();
                        readyToRevive.Add(slot);
                        continue;
                    }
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
                        midRunGhostWaitSlots.Remove(slot);
                        if (!CoopSlotConnected(slot)) continue;
                        ReleaseMidRunGhostWait(slot, hostFloorCounter);
                        CoopLife life = GetCoopLife(slot);
                        RoomHandler dropRoom = life.anchorFloor == hostFloorCounter
                            ? (life.anchor.GetAbsoluteRoom() ?? hostRoom) : hostRoom;
                        Vector2 dropPos = life.anchor != Vector2.zero ? life.anchor : host.CenterPosition;
                        GrantMidRunFloorCatchUp(slot, dropRoom, dropPos);
                    }
                }
            }
        }

        private void EnterMidRunGhostWait(int slot, RoomHandler watchRoom)
        {
            CoopLife life = GetCoopLife(slot);
            if (!life.downed)
            {
                life.downed = true;
                life.anchor = watchRoom != null ? watchRoom.GetCenterCell().ToCenterVector2() : Vector2.zero;
                life.anchorFloor = hostFloorCounter;
                SetLifePhase(life, LifePhaseDowned, LifeReasonMidRunWait);
                coopLifeSendTimer = 0f;
            }
            midRunGhostWaitSlots.Add(slot);
            LogBoth("MIDRUN-GHOST-WAIT: slot=" + slot + " floor=" + hostFloorCounter);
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
                localDownAnchor = life.anchor;
                localMidRunGhostWaiting = true;
                clientHotJoinWarpPending = false;
                ProtectCoopPlayer(player);
                localDowned = true;
                ApplyCoopDowningNative(player, null);
                localLifePhase = LifePhaseDowned;
                LogBoth("MIDRUN-CLIENT-GHOST-WAIT: slot=" + mySlot + " death=" + localVitals.deaths + " floor=" + myFloor);
                return;
            }

            if (localDowned && localMidRunGhostWaiting && !life.downed && life.reviveFloor == myFloor
                && (life.phase == LifePhaseReviveCommitted || life.phase == LifePhaseRecovering || life.phase == LifePhaseAlive))
            {
                Vector2 targetPos = SafeHotJoinWarpPosition(life.anchor);
                if (targetPos != Vector2.zero && (targetPos - player.CenterPosition).sqrMagnitude > 4f)
                    player.WarpToPoint(targetPos, false, true);
                RestoreCoopPlayer(true);
                if (!localDowned)
                {
                    localMidRunGhostWaiting = false;
                    localLifePhase = LifePhaseAlive;
                    localRecoveryStart = 0f;
                    LogBoth("MIDRUN-CLIENT-GHOST-EXIT: slot=" + mySlot + " death=" + localVitals.deaths + " floor=" + myFloor);
                }
            }
        }

        private void TickClientHotJoinAutoWarp()
        {
            if (!IsClient || !sessionStarted || !clientHotJoinWarpPending || localDowned || localMidRunGhostWaiting)
                return;
            if (clientLoadingFloor != null || lastFollowedFloor != myFloor || myFloor != clientHotJoinWarpFloor)
                return;
            if (currentFloorDescriptor != null && currentFloorDescriptor.generation == 1
                && mySlot > 0 && (currentFloorDescriptor.lobbyMembers & (1 << mySlot)) != 0)
            {
                clientHotJoinWarpPending = false;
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
            if (hostRoom.IsSealed || hostRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
                return;
            Vector2 targetPos = SafeHotJoinWarpPosition(hostRemote.netPos);
            player.WarpToPoint(targetPos, false, true);
            clientHotJoinWarpPending = false;
            LogBoth("MIDRUN-CLIENT-WARP: slot=" + mySlot + " floor=" + myFloor + " to=" + targetPos);
        }

        private static Vector2 SafeHotJoinWarpPosition(Vector2 desired)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon == null || dungeon.data == null) return desired;
            IntVector2 baseCell = new IntVector2(Mathf.FloorToInt(desired.x), Mathf.FloorToInt(desired.y));
            if (IsWalkableHotJoinCell(dungeon.data, baseCell)) return desired;
            for (int radius = 1; radius <= 4; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Mathf.Abs(dx) != radius && Mathf.Abs(dy) != radius) continue;
                        IntVector2 probe = new IntVector2(baseCell.x + dx, baseCell.y + dy);
                        if (IsWalkableHotJoinCell(dungeon.data, probe))
                            return probe.ToCenterVector2();
                    }
                }
            }
            RoomHandler room = desired.GetAbsoluteRoom();
            if (room != null)
            {
                IntVector2? clearSpot = room.GetRandomVisibleClearSpot(1, 1);
                if (clearSpot.HasValue) return clearSpot.Value.ToCenterVector2();
            }
            return desired;
        }

        private static bool IsWalkableHotJoinCell(DungeonData data, IntVector2 cell)
        {
            if (data == null || !data.CheckInBoundsAndValid(cell)) return false;
            CellData cd = data[cell];
            return cd != null && cd.type == CellType.FLOOR && !cd.isOccupied && !cd.containsTrap;
        }

        private static PickupObject.ItemQuality QualityFromIndex(int index)
        {
            if (index <= 0) return PickupObject.ItemQuality.D;
            if (index == 1) return PickupObject.ItemQuality.C;
            if (index == 2) return PickupObject.ItemQuality.B;
            return PickupObject.ItemQuality.A;
        }

        private readonly Vector2[] midRunCatchUpPositions = new Vector2[6];

        private void GrantMidRunFloorCatchUp(int slot, RoomHandler room, Vector2 anchorPos)
        {
            if (midRunCatchUpGrantedSlots.Contains(slot)) return;

            int floorNumber = hostFloorCounter > 0 ? hostFloorCounter : 1;
            MidRunCatchUpPackage pkg = MidRunJoinRules.GetFloorCatchUp(floorNumber);
            if (!pkg.HasRewards) return;

            Guid winner = ParticipantForSlot(slot);
            if (winner == Guid.Empty) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            RewardManager rewards = gm != null ? gm.RewardManager : null;
            if (host == null || rewards == null) return;

            if (pkg.Guns > 0 && !HasHostPickupCapacity())
            {
                midRunCatchUpPendingSlots.Add(slot);
                return;
            }

            Vector2 spawnBase = anchorPos;
            if (room != null)
            {
                IntVector2? clearSpot = room.GetRandomVisibleClearSpot(2, 2);
                if (clearSpot.HasValue) spawnBase = clearSpot.Value.ToCenterVector2();
            }

            int groundTotal = pkg.Passives + pkg.Keys + (pkg.Shells > 0 ? 1 : 0);
            for (int index = 0; index < groundTotal; index++)
            {
                Vector2 requested;
                if (index < pkg.Passives)
                    requested = spawnBase + new Vector2(1f + index * 0.8f, 0.5f);
                else if (index < pkg.Passives + pkg.Keys)
                    requested = spawnBase + new Vector2(-0.4f + (index - pkg.Passives) * 0.8f, -0.9f);
                else requested = spawnBase + new Vector2(0f, -0.6f);
                if (!GroundDropPosition.TryResolve(room, requested, false, out midRunCatchUpPositions[index]))
                {
                    midRunCatchUpPendingSlots.Add(slot);
                    return;
                }
            }
            midRunCatchUpGrantedSlots.Add(slot);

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
                PickupObject.ItemQuality passiveQuality = QualityFromIndex(pkg.PassiveQualityIndex);
                for (int i = 0; i < pkg.Passives; i++)
                {
                    GameObject itemObj = rewards.GetItemForPlayer(host, rewards.ItemsLootTable, passiveQuality, null);
                    if (itemObj != null)
                        LootEngine.SpawnItem(itemObj, midRunCatchUpPositions[i], Vector2.zero, 0f, true, false, false);
                }
                if (pkg.Shells > 0)
                {
                    LootEngine.SpawnCurrency(midRunCatchUpPositions[groundTotal - 1], pkg.Shells, false);
                }
                if (pkg.Keys > 0 && PickupObjectDatabase.HasInstance)
                {
                    PickupObject keyPrefab = PickupObjectDatabase.GetById(67);
                    if (keyPrefab != null)
                    {
                        for (int k = 0; k < pkg.Keys; k++)
                            LootEngine.SpawnItem(keyPrefab.gameObject, midRunCatchUpPositions[pkg.Passives + k], Vector2.zero, 0f, true, false, false);
                    }
                }
                LogBoth("MIDRUN-CATCHUP: slot=" + slot + " floor=" + floorNumber
                    + " guns=" + gunsGranted + "/" + pkg.Guns + " (direct)"
                    + " passives=" + pkg.Passives
                    + " shells=" + pkg.Shells + " keys=" + pkg.Keys);
            }
            catch (Exception error)
            {
                LogBoth("MIDRUN-CATCHUP-ERROR: slot=" + slot + " " + error.GetType().Name + ": " + error.Message);
            }
        }
    }
}
