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

        public static MidRunCatchUpPackage GetFloorCatchUp(int floorNumber)
        {
            if (floorNumber <= 1)
                return new MidRunCatchUpPackage { Guns = 0, Passives = 0, GunQualityIndex = 0, PassiveQualityIndex = 0, Shells = 0, Keys = 0 };
            if (floorNumber == 2)
                return new MidRunCatchUpPackage { Guns = 1, Passives = 0, GunQualityIndex = 1, PassiveQualityIndex = 1, Shells = 35, Keys = 1 };
            if (floorNumber == 3)
                return new MidRunCatchUpPackage { Guns = 1, Passives = 1, GunQualityIndex = 2, PassiveQualityIndex = 1, Shells = 65, Keys = 1 };
            if (floorNumber == 4)
                return new MidRunCatchUpPackage { Guns = 1, Passives = 1, GunQualityIndex = 3, PassiveQualityIndex = 2, Shells = 100, Keys = 2 };
            return new MidRunCatchUpPackage { Guns = 1, Passives = 2, GunQualityIndex = 3, PassiveQualityIndex = 2, Shells = 140, Keys = 2 };
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // User-requested default: mid-run join enabled by default in host lobby.
        private bool allowMidRunJoin = true;
        private int lastPublishedInRunPeerCount = -1;
        private readonly HashSet<int> midRunGhostWaitSlots = new HashSet<int>();
        private readonly HashSet<int> midRunCatchUpPendingSlots = new HashSet<int>();
        private readonly HashSet<int> midRunCatchUpGrantedSlots = new HashSet<int>();

        internal bool AllowMidRunJoin
        {
            get { return allowMidRunJoin; }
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

        private void TickMidRunJoiners()
        {
            if (IsClient || !hosting || !sessionStarted || !LocalVitalsReady()
                || settlementPending || settlementFinalized) return;
            // Keep Steam SDK joinable flag in sync with combined (Steam + LAN) occupied seats during in_run.
            if (SteamHasLobby && SteamIsHostSide() && lastPublishedInRunPeerCount != peers.Count)
            {
                lastPublishedInRunPeerCount = peers.Count;
                SetSteamRoomJoinable(false, "in_run");
            }
            if (midRunCatchUpPendingSlots.Count == 0 && midRunGhostWaitSlots.Count == 0) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            if (host == null || gm.IsLoadingLevel) return;
            RoomHandler hostRoom = host.CurrentRoom;
            if (hostRoom == null) return;

            bool roomSealed = hostRoom.IsSealed;
            bool hasEnemies = hostRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            bool inBossRoom = hostRoom.area != null
                && hostRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;

            // 1. Newly arrived mid-run joiners: ghost-wait if host is in combat/boss, else grant catch-up immediately.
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
                        if (MidRunJoinRules.ShouldEnterGhostWait(roomSealed, hasEnemies, inBossRoom))
                        {
                            EnterMidRunGhostWait(slot, hostRoom);
                        }
                        else
                        {
                            GrantMidRunFloorCatchUp(slot, hostRoom, host.CenterPosition);
                        }
                    }
                }
            }

            // 2. Ghost-waiting mid-run joiners: auto-revive as soon as the current room/boss is cleared.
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
                    if (MidRunJoinRules.ShouldAutoReviveGhostWait(watchSealed, watchEnemies))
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
                        CoopLife life = GetCoopLife(slot);
                        if (life.downed)
                        {
                            CommitCoopRevival(slot, life.deaths, -1, hostFloorCounter, CoopRevivalKind.Boss);
                            LogBoth("MIDRUN-AUTO-REVIVE: slot=" + slot + " floor=" + hostFloorCounter);
                        }
                        GrantMidRunFloorCatchUp(slot, hostRoom, host.CenterPosition);
                    }
                }
            }
        }

        private void EnterMidRunGhostWait(int slot, RoomHandler hostRoom)
        {
            CoopLife life = GetCoopLife(slot);
            if (!life.downed)
            {
                life.deaths++;
                life.downed = true;
                life.anchor = hostRoom != null ? hostRoom.GetCenterCell().ToCenterVector2() : Vector2.zero;
                life.anchorFloor = hostFloorCounter;
                SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
                coopLifeSendTimer = 0f;
            }
            midRunGhostWaitSlots.Add(slot);
            LogBoth("MIDRUN-GHOST-WAIT: slot=" + slot + " floor=" + hostFloorCounter);
        }

        // Client-side: when the host authoritatively places a mid-run joiner into ghost spectating
        // mode (because the host is currently in a sealed combat/boss room), enter native ghost
        // presentation locally without requiring a lethal hit or recording an extra death.
        private void ApplyHostDirectedGhostWait()
        {
            if (!IsClient || !sessionStarted || localDowned || settlementFinalized || mySlot <= 0) return;
            CoopLife life;
            if (!coopLives.TryGetValue(mySlot, out life) || life == null || !life.downed) return;
            if (life.deaths <= localVitals.deaths || life.anchorFloor != myFloor) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || gm.IsFoyer || gm.IsLoadingLevel) return;
            RecoverCoopPitFall(player);
            localDownAnchor = life.anchor;
            ProtectCoopPlayer(player);
            localDowned = true;
            localVitals.deaths = life.deaths;
            localVitals.sequence++;
            vitalsSendTimer = 0f;
            ApplyCoopDowningNative(player, null);
            localLifePhase = LifePhaseDowned;
            LogBoth("MIDRUN-CLIENT-GHOST-WAIT: slot=" + mySlot + " death=" + localVitals.deaths + " floor=" + myFloor);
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
            if (midRunCatchUpGrantedSlots.Contains(slot)) return;
            midRunCatchUpGrantedSlots.Add(slot);

            int floorNumber = hostFloorCounter > 0 ? hostFloorCounter : 1;
            MidRunCatchUpPackage pkg = MidRunJoinRules.GetFloorCatchUp(floorNumber);
            if (!pkg.HasRewards) return;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            RewardManager rewards = gm != null ? gm.RewardManager : null;
            if (host == null || rewards == null) return;

            Vector2 spawnBase = anchorPos;
            if (room != null)
            {
                IntVector2? clearSpot = room.GetRandomVisibleClearSpot(2, 2);
                if (clearSpot.HasValue) spawnBase = clearSpot.Value.ToCenterVector2();
            }

            try
            {
                PickupObject.ItemQuality gunQuality = QualityFromIndex(pkg.GunQualityIndex);
                for (int i = 0; i < pkg.Guns; i++)
                {
                    GameObject gunObj = rewards.GetItemForPlayer(host, rewards.GunsLootTable, gunQuality, null);
                    if (gunObj != null)
                        LootEngine.SpawnItem(gunObj, spawnBase + new Vector2(-1.0f + i * 0.8f, 0.5f), Vector2.up, 1.5f, true, false, false);
                }
                PickupObject.ItemQuality passiveQuality = QualityFromIndex(pkg.PassiveQualityIndex);
                for (int i = 0; i < pkg.Passives; i++)
                {
                    GameObject itemObj = rewards.GetItemForPlayer(host, rewards.ItemsLootTable, passiveQuality, null);
                    if (itemObj != null)
                        LootEngine.SpawnItem(itemObj, spawnBase + new Vector2(1.0f + i * 0.8f, 0.5f), Vector2.up, 1.5f, true, false, false);
                }
                if (pkg.Shells > 0)
                {
                    LootEngine.SpawnCurrency(spawnBase + new Vector2(0f, -0.6f), pkg.Shells, false);
                }
                if (pkg.Keys > 0 && PickupObjectDatabase.HasInstance)
                {
                    PickupObject keyPrefab = PickupObjectDatabase.GetById(67);
                    if (keyPrefab != null)
                    {
                        for (int k = 0; k < pkg.Keys; k++)
                            LootEngine.SpawnItem(keyPrefab.gameObject, spawnBase + new Vector2(-0.4f + k * 0.8f, -0.9f), Vector2.down, 1.0f, true, false, false);
                    }
                }
                LogBoth("MIDRUN-CATCHUP: slot=" + slot + " floor=" + floorNumber
                    + " guns=" + pkg.Guns + " passives=" + pkg.Passives
                    + " shells=" + pkg.Shells + " keys=" + pkg.Keys);
            }
            catch (Exception error)
            {
                LogBoth("MIDRUN-CATCHUP-ERROR: slot=" + slot + " " + error.GetType().Name + ": " + error.Message);
            }
        }
    }
}
