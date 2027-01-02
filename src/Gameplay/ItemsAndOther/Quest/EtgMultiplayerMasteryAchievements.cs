using System;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BossFlawlessRoomState
        {
            public RoomHandler room;
            public readonly bool[] baselineRecorded = new bool[MaxPeers + 1];
            public readonly bool[] participated = new bool[MaxPeers + 1];
            public readonly bool[] damaged = new bool[MaxPeers + 1];
            public readonly double[] baseDamage = new double[MaxPeers + 1];
            public readonly double[] baseArmor = new double[MaxPeers + 1];
            public readonly int[] baseDeaths = new int[MaxPeers + 1];
            public bool cleared;
        }

        private readonly Dictionary<RoomHandler, BossFlawlessRoomState> bossFlawlessRooms =
            new Dictionary<RoomHandler, BossFlawlessRoomState>();
        private List<AIActor> bossFlawlessEnemiesScratch = new List<AIActor>();
        private readonly Dictionary<RoomHandler, bool[]> bossFlawlessEligibilityByRoom =
            new Dictionary<RoomHandler, bool[]>();
        private readonly Dictionary<string, bool[]> masteryTemplateEligibility =
            new Dictionary<string, bool[]>();
        private readonly HashSet<string> masteryTemplateTokens = new HashSet<string>();
        private readonly MasteryItemCreditLedger masteryItemCredits = new MasteryItemCreditLedger();
        private bool teamMasteryThisRun;
        private bool generationMastery;
        private const string GenerationMasteryKey = "P:Mastery";

        private static readonly GungeonFlags[] SecretBulletManFlags = new GungeonFlags[]
        {
            GungeonFlags.SECRET_BULLETMAN_SEEN_01,
            GungeonFlags.SECRET_BULLETMAN_SEEN_02,
            GungeonFlags.SECRET_BULLETMAN_SEEN_03,
            GungeonFlags.SECRET_BULLETMAN_SEEN_04,
            GungeonFlags.SECRET_BULLETMAN_SEEN_05
        };

        public static bool SuppressBroadcastMasteryStatPrefix(TrackedStats stat)
        {
            if (stat != TrackedStats.MASTERY_TOKENS_RECEIVED) return true;
            EtgMultiplayerPlugin plugin = Instance;
            return !MasteryHiddenFloorRules.ShouldSuppressBroadcastMasteryStat(plugin != null && plugin.sessionStarted);
        }

        public static void CountMasteryTokenPickupPrefix(EtgMultiplayerPlugin __instance, ref long __state)
        {
            __state = __instance != null ? __instance.masteryTokensCounted : 0L;
        }

        public static void CountMasteryTokenPickupPostfix(EtgMultiplayerPlugin __instance, PlayerController player, long __state)
        {
            if (__instance == null || __instance.masteryTokensCounted <= __state) return;
            __instance.OnLocalMasteryTokenPickedUp(player);
        }

        private void OnLocalMasteryTokenPickedUp(PlayerController player)
        {
            if (!sessionStarted || !IsClient || player == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer != player || gm.Dungeon == null || gm.Dungeon.tileIndices == null) return;
            if (!masteryItemCredits.TryCreditMastery(myFloor)) return;

            player.MasteryTokensCollectedThisRun++;
            if (GameStatsManager.HasInstance)
            {
                GameStatsManager.Instance.RegisterStatChange(TrackedStats.MASTERY_TOKENS_RECEIVED, 1f);
                GungeonFlags masteryFlag;
                if (TryGetMasteryAchievementFlag(gm.Dungeon.tileIndices.tilesetId, out masteryFlag))
                {
                    GameStatsManager.Instance.SetFlag(masteryFlag, true);
                }
            }
            LogBoth("MASTERY-CLIENT-CREDIT floor=" + myFloor + " count=" + player.MasteryTokensCollectedThisRun);
        }

        private static bool TryGetMasteryAchievementFlag(GlobalDungeonData.ValidTilesets tileset, out GungeonFlags flag)
        {
            switch (tileset)
            {
                case GlobalDungeonData.ValidTilesets.CASTLEGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_CASTLE;
                    return true;
                case GlobalDungeonData.ValidTilesets.GUNGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_GUNGEON;
                    return true;
                case GlobalDungeonData.ValidTilesets.MINEGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_MINES;
                    return true;
                case GlobalDungeonData.ValidTilesets.CATACOMBGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_HOLLOW;
                    return true;
                case GlobalDungeonData.ValidTilesets.FORGEGEON:
                    flag = GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_FORGE;
                    return true;
                default:
                    flag = (GungeonFlags)0;
                    return false;
            }
        }

        partial void ObserveBossFlawlessVitals(int slot, PlayerVitals previous, PlayerVitals incoming)
        {
            if (IsClient || !hosting || !sessionStarted) return;
            ReconcileRemoteMimicPassivesOnHost();
            ReconcileRemoteGlobalStatPassivesOnHost();
            if (incoming == null || bossFlawlessRooms.Count == 0) return;
            bool down = (incoming.flags & 1) != 0 || IsSlotDownOrDeadForMastery(slot);
            foreach (KeyValuePair<RoomHandler, BossFlawlessRoomState> entry in bossFlawlessRooms)
            {
                BossFlawlessRoomState state = entry.Value;
                if (state == null || state.cleared || slot < 0 || slot > MaxPeers) continue;
                if (!state.baselineRecorded[slot] || !state.participated[slot] || state.damaged[slot]) continue;
                bool hostDamaged = state.room != null && state.room.PlayerHasTakenDamageInThisRoom;
                if (MasteryHiddenFloorRules.HasSlotTakenBossDamage(
                    incoming.damageTaken, state.baseDamage[slot],
                    incoming.armorLost, state.baseArmor[slot],
                    incoming.deaths, state.baseDeaths[slot],
                    down, slot == 0, hostDamaged))
                {
                    state.damaged[slot] = true;
                }
            }
        }

        private static bool MaterializePersonalLootMasteryPrefix(EtgMultiplayerPlugin __instance,
            PersonalLootTemplate template, int slot)
        {
            if (__instance == null || template == null) return true;
            bool eligible = true;
            __instance.CheckMasterySlotEligibility(template, slot, ref eligible);
            if (eligible) return true;

            Guid owner = __instance.ParticipantForSlot(slot);
            if (owner == Guid.Empty || !template.materializedOwners.Add(owner)) return false;
            if (slot == 0 && template.pedestal != null)
            {
                RoomHandler room = template.position.GetAbsoluteRoom();
                if (room != null)
                {
                    room.DeregisterInteractable(template.pedestal);
                    UnityEngine.Object.Destroy(template.pedestal.gameObject);
                }
            }
            return false;
        }

        public static void ClearWorldLootMasteryPostfix(EtgMultiplayerPlugin __instance)
        {
            if (__instance == null) return;
            __instance.ClearMasteryTemplates();
            if (!__instance.sessionStarted || __instance.IsClient || !__instance.hosting)
            {
                __instance.ResetRemoteGlobalStatPassivesOnHost();
            }
        }

        private void CheckMasterySlotEligibility(PersonalLootTemplate template, int slot, ref bool eligible)
        {
            if (template == null || template.state == null || !sessionStarted || IsClient) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            bool isMasteryToken = masteryTemplateTokens.Contains(template.token)
                || (dungeon != null && dungeon.BossMasteryTokenItemId >= 0
                    && template.bossReward && template.state.pickupId == dungeon.BossMasteryTokenItemId);
            if (!isMasteryToken) return;
            masteryTemplateTokens.Add(template.token);
            bool[] eligibility;
            if (!masteryTemplateEligibility.TryGetValue(template.token, out eligibility))
            {
                RoomHandler room = template.position.GetAbsoluteRoom();
                if (room == null || !bossFlawlessEligibilityByRoom.TryGetValue(room, out eligibility))
                {
                    return;
                }
                masteryTemplateEligibility[template.token] = eligibility;
            }
            bool slotFlawless = slot >= 0 && slot < eligibility.Length && eligibility[slot];
            bool participated = slotFlawless;
            RoomHandler bossRoom = template.position.GetAbsoluteRoom();
            BossFlawlessRoomState tracked;
            if (bossRoom != null && bossFlawlessRooms.TryGetValue(bossRoom, out tracked) && slot >= 0 && slot <= MaxPeers)
            {
                participated = tracked.participated[slot];
            }
            eligible = MasteryHiddenFloorRules.ShouldGrantPersonalMasteryCopy(true, sessionStarted, participated, slotFlawless);
        }

        private void ClearMasteryTemplates()
        {
            bossFlawlessRooms.Clear();
            bossFlawlessEligibilityByRoom.Clear();
            masteryTemplateEligibility.Clear();
            masteryTemplateTokens.Clear();
            hiddenFloorWitness.ClearTemplateTransition();
            hiddenFloorEntryDwell.ClearAll();
        }

        public static void BossMasteryPerPlayerPrefix(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || __instance == null) return;
            if (__instance.PlayerHasTakenDamageInThisRoom) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (gm == null || dungeon == null || dungeon.data == null || dungeon.BossMasteryTokenItemId < 0) return;

            BossFlawlessRoomState state;
            plugin.bossFlawlessRooms.TryGetValue(__instance, out state);
            double dmg, armor;
            int deaths;
            bool hasVitals = plugin.TryReadSlotCumulativeVitals(0, out dmg, out armor, out deaths);
            bool down = plugin.IsSlotDownOrDeadForMastery(0);
            bool participated;
            bool damaged;
            if (state != null && state.baselineRecorded[0])
            {
                participated = state.participated[0];
                damaged = state.damaged[0];
                if (participated && !damaged && hasVitals
                    && MasteryHiddenFloorRules.HasSlotTakenBossDamage(
                        dmg, state.baseDamage[0],
                        armor, state.baseArmor[0],
                        deaths, state.baseDeaths[0],
                        down, true, __instance.PlayerHasTakenDamageInThisRoom))
                {
                    damaged = true;
                    state.damaged[0] = true;
                }
            }
            else
            {
                participated = plugin.IsSlotConnectedInRoom(0, __instance, dungeon) && !down;
                damaged = false;
            }
            bool hostFlawless = MasteryHiddenFloorRules.IsSlotFlawlessForMastery(
                participated, damaged, false, 0, down, __instance.PlayerHasTakenDamageInThisRoom, true);
            if (!hostFlawless)
                __instance.PlayerHasTakenDamageInThisRoom = true;
        }

        public static void BossMasteryPerPlayerPostfix(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || __instance == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (gm == null || dungeon == null || dungeon.data == null || dungeon.BossMasteryTokenItemId < 0) return;

            plugin.HandleBossMasteryCleared(__instance, dungeon);
            // Both the native pedestal and the remote-only template set this at generation, before pickup.
            plugin.teamMasteryThisRun |= dungeon.HasGivenMasteryToken;
        }

        private void HandleBossMasteryCleared(RoomHandler bossRoom, Dungeon dungeon)
        {
            BossFlawlessRoomState state;
            bossFlawlessRooms.TryGetValue(bossRoom, out state);
            if (state != null) state.cleared = true;

            bool[] flawless = new bool[MaxPeers + 1];
            bool anyRemoteFlawless = false;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                bool isHost = slot == 0;
                bool participated;
                bool damaged;
                double dmg, armor;
                int deaths;
                bool hasVitals = TryReadSlotCumulativeVitals(slot, out dmg, out armor, out deaths);
                bool down = IsSlotDownOrDeadForMastery(slot);
                if (state != null && state.baselineRecorded[slot])
                {
                    participated = state.participated[slot];
                    damaged = state.damaged[slot];
                    if (participated && !damaged && hasVitals)
                    {
                        if (MasteryHiddenFloorRules.HasSlotTakenBossDamage(
                            dmg, state.baseDamage[slot],
                            armor, state.baseArmor[slot],
                            deaths, state.baseDeaths[slot],
                            down, isHost, bossRoom.PlayerHasTakenDamageInThisRoom))
                        {
                            damaged = true;
                            state.damaged[slot] = true;
                        }
                    }
                }
                else
                {
                    participated = IsSlotConnectedInRoom(slot, bossRoom, dungeon) && !down;
                    damaged = isHost && bossRoom.PlayerHasTakenDamageInThisRoom;
                }
                flawless[slot] = MasteryHiddenFloorRules.IsSlotFlawlessForMastery(
                    participated, damaged, false, 0, down, bossRoom.PlayerHasTakenDamageInThisRoom, isHost);
                if (!isHost && flawless[slot]) anyRemoteFlawless = true;
            }

            bossFlawlessEligibilityByRoom[bossRoom] = flawless;

            int eligibleMask = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
                if (flawless[slot]) eligibleMask |= (1 << slot);
            LogBoth("MASTERY-PER-PLAYER room=" + (bossRoom.GetRoomName() ?? "boss")
                + " hostDamaged=" + bossRoom.PlayerHasTakenDamageInThisRoom
                + " mask=" + eligibleMask);

            bool hostFlawless = !bossRoom.PlayerHasTakenDamageInThisRoom && flawless[0];
            if (!MasteryHiddenFloorRules.ShouldSpawnRemoteOnlyMasteryTemplate(
                sessionStarted, hostFlawless, anyRemoteFlawless, dungeon.HasGivenMasteryToken))
            {
                return;
            }

            PickupObject masteryObj = PickupObjectDatabase.GetById(dungeon.BossMasteryTokenItemId);
            if (masteryObj == null) return;
            PickupState masteryState = CapturePickupState(masteryObj);
            if (masteryState == null) return;

            IntVector2 spot = ResolveMasteryPedestalSpot(bossRoom, dungeon);
            byte variant = ResolveBossPedestalVariant(dungeon);
            dungeon.HasGivenMasteryToken = true;

            string token = "mastery:" + hostFloorCounter + ":" + personalLootCounters.NextSequence();
            PersonalLootTemplate template = new PersonalLootTemplate
            {
                state = masteryState,
                token = token,
                position = spot.ToVector2() + new Vector2(0.5f, 0.5f),
                bossReward = true,
                pedestal = null,
                pedestalVariant = variant
            };
            masteryTemplateTokens.Add(token);
            masteryTemplateEligibility[token] = flawless;
            personalLootTemplates.Add(template);
            while (personalLootTemplates.Count > PersonalLootTemplateCapacity)
            {
                personalLootTemplates.RemoveAt(0);
                personalLootCounters.RecordTemplateDrop();
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (flawless[slot]) MaterializePersonalLoot(template, slot);
            }
            LogBoth("MASTERY-REMOTE-ONLY-SPAWN id=" + masteryState.pickupId + " at=" + template.position + " mask=" + eligibleMask);
        }

        private byte ResolveBossPedestalVariant(Dungeon dungeon)
        {
            try
            {
                if (dungeon != null && dungeon.sharedSettingsPrefab != null
                    && dungeon.sharedSettingsPrefab.ChestsForBosses != null)
                {
                    GameObject selected = dungeon.sharedSettingsPrefab.ChestsForBosses.SelectByWeight();
                    RewardPedestal prefab = selected != null ? selected.GetComponent<RewardPedestal>() : null;
                    if (prefab != null)
                    {
                        byte v = PedestalVariant(prefab);
                        if (v != 0) return v;
                    }
                }
            }
            catch (Exception) { }
            return 1;
        }

        private static IntVector2 ResolveMasteryPedestalSpot(RoomHandler bossRoom, Dungeon dungeon)
        {
            IntVector2 zero = IntVector2.Zero;
            if (bossRoom.OverrideBossPedestalLocation.HasValue)
            {
                zero = bossRoom.OverrideBossPedestalLocation.Value;
            }
            else if (!bossRoom.area.IsProceduralRoom && bossRoom.area.runtimePrototypeData != null
                && bossRoom.area.runtimePrototypeData.rewardChestSpawnPosition != IntVector2.NegOne)
            {
                zero = bossRoom.area.basePosition + bossRoom.area.runtimePrototypeData.rewardChestSpawnPosition;
            }
            else
            {
                zero = bossRoom.GetCenteredVisibleClearSpot(2, 2);
            }
            if (dungeon.tileIndices != null && dungeon.tileIndices.tilesetId != GlobalDungeonData.ValidTilesets.FORGEGEON)
            {
                IntVector2 shifted = zero + new IntVector2(1, 0);
                if (shifted.ToVector2().GetAbsoluteRoom() == bossRoom)
                {
                    return shifted;
                }
            }
            if (zero.ToVector2().GetAbsoluteRoom() != bossRoom)
            {
                return bossRoom.GetCenteredVisibleClearSpot(2, 2);
            }
            return zero;
        }

        private bool IsSlotDownOrDeadForMastery(int slot)
        {
            if (slot == 0)
            {
                PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                return primary == null || primary.IsGhost || primary.healthHaver == null || primary.healthHaver.IsDead;
            }
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || remote == null) return true;
            CoopLife life = GetCoopLife(slot);
            if (LifeIsDown(life.phase)) return true;
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null && (vitals.flags & 1) != 0) return true;
            return false;
        }

        private bool TryReadSlotCumulativeVitals(int slot, out double damageTaken, out double armorLost, out int deaths)
        {
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null)
            {
                damageTaken = vitals.damageTaken;
                armorLost = vitals.armorLost;
                deaths = vitals.deaths;
                return true;
            }
            damageTaken = 0d;
            armorLost = 0d;
            deaths = 0;
            return false;
        }

        private bool IsSlotConnectedInRoom(int slot, RoomHandler room, Dungeon dungeon)
        {
            if (room == null || dungeon == null || dungeon.data == null) return false;
            if (slot == 0)
            {
                PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                return primary != null && primary.CurrentRoom == room;
            }
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos || remote.floor != hostFloorCounter)
            {
                return false;
            }
            return RemoteRoomAt(remote, dungeon) == room;
        }

        private void TickBossFlawlessTracking(Dungeon dungeon)
        {
            if (dungeon == null || dungeon.data == null || dungeon.data.rooms == null) return;
            for (int i = 0; i < dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = dungeon.data.rooms[i];
                if (room == null) continue;
                byte remoteDoorRevision;
                if (!room.IsSealed && (!remoteEntryDoorRevisions.TryGetValue(room, out remoteDoorRevision)
                    || (remoteDoorRevision & 1) == 0)) continue;
                room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear, ref bossFlawlessEnemiesScratch);
                bool hasBoss = false;
                for (int enemyIndex = 0; enemyIndex < bossFlawlessEnemiesScratch.Count; enemyIndex++)
                {
                    AIActor actor = bossFlawlessEnemiesScratch[enemyIndex];
                    if (actor != null && actor.healthHaver != null && actor.healthHaver.IsBoss && actor.healthHaver.IsAlive)
                    {
                        hasBoss = true;
                        break;
                    }
                }
                if (!hasBoss) continue;

                BossFlawlessRoomState state;
                if (!bossFlawlessRooms.TryGetValue(room, out state))
                {
                    state = new BossFlawlessRoomState { room = room };
                    bossFlawlessRooms[room] = state;
                }
                if (state.cleared) continue;

                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    bool inRoom = IsSlotConnectedInRoom(slot, room, dungeon);
                    bool down = IsSlotDownOrDeadForMastery(slot);
                    double dmg, armor;
                    int deaths;
                    bool hasVitals = TryReadSlotCumulativeVitals(slot, out dmg, out armor, out deaths);
                    if (!state.baselineRecorded[slot])
                    {
                        if (inRoom && !down)
                        {
                            state.baselineRecorded[slot] = true;
                            state.participated[slot] = true;
                            state.baseDamage[slot] = hasVitals ? dmg : 0d;
                            state.baseArmor[slot] = hasVitals ? armor : 0d;
                            state.baseDeaths[slot] = hasVitals ? deaths : 0;
                            if (slot == 0 && room.PlayerHasTakenDamageInThisRoom)
                            {
                                state.damaged[slot] = true;
                            }
                        }
                    }
                    else if (state.participated[slot] && !state.damaged[slot])
                    {
                        if (hasVitals && MasteryHiddenFloorRules.HasSlotTakenBossDamage(
                            dmg, state.baseDamage[slot],
                            armor, state.baseArmor[slot],
                            deaths, state.baseDeaths[slot],
                            down, slot == 0, room.PlayerHasTakenDamageInThisRoom))
                        {
                            state.damaged[slot] = true;
                        }
                        else if (down || (slot == 0 && room.PlayerHasTakenDamageInThisRoom))
                        {
                            state.damaged[slot] = true;
                        }
                    }
                }
            }
            bossFlawlessEnemiesScratch.Clear();
        }

        private static bool ForgeClearBossFlagPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __state)
        {
            __state = false;
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted || packet == null || packet.Length < 20)
                return true;
            if (packet[5] != 0) return true;
            int rawFlag = BitConverter.ToInt32(packet, 16);
            if (MasteryHiddenFloorRules.IsSecretBulletManFlag(rawFlag))
            {
                __instance.RefreshBossFlagProgressRun();
                if (BitConverter.ToUInt32(packet, 12) == __instance.localOriginBinding)
                {
                    uint secretEventId = BitConverter.ToUInt32(packet, 8);
                    if (!__instance.appliedBossFlagProgress.Contains(secretEventId) && GameStatsManager.HasInstance)
                    {
                        GameStatsManager.Instance.SetNextFlag(
                            GungeonFlags.SECRET_BULLETMAN_SEEN_01,
                            GungeonFlags.SECRET_BULLETMAN_SEEN_02,
                            GungeonFlags.SECRET_BULLETMAN_SEEN_03,
                            GungeonFlags.SECRET_BULLETMAN_SEEN_04,
                            GungeonFlags.SECRET_BULLETMAN_SEEN_05);
                        __instance.appliedBossFlagProgress.Add(secretEventId);
                    }
                    byte[] acknowledgment = new byte[12];
                    Array.Copy(packet, 0, acknowledgment, 0, 12);
                    acknowledgment[4] = MsgBossFlagProgressAck;
                    __instance.SendWorldPacket(acknowledgment, __instance.manualPeer);
                }
                return false;
            }
            if (BitConverter.ToUInt32(packet, 12) != __instance.localOriginBinding) return true;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            __state = !__instance.appliedBossFlagProgress.Contains(eventId);
            return true;
        }

        private static void ForgeClearBossFlagPostfix(EtgMultiplayerPlugin __instance, byte[] packet, bool __state)
        {
            if (!__state || __instance == null || !__instance.IsClient || !__instance.sessionStarted || packet == null || packet.Length < 20)
                return;
            GungeonFlags flag = (GungeonFlags)BitConverter.ToInt32(packet, 16);
            bool isDragunKill = flag == GungeonFlags.BOSSKILLED_DRAGUN || flag == GungeonFlags.BOSSKILLED_HIGHDRAGUN;
            if (!isDragunKill) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null || !GameStatsManager.HasInstance) return;

            bool alreadyCredited = __instance.masteryItemCredits.HasForgeCredit(__instance.myFloor);
            bool creditedAny = false;
            if (MasteryHiddenFloorRules.ShouldAwardClientStartingGunFlag(
                true, true, isDragunKill, gm.PrimaryPlayer.HasFiredNonStartingGun, alreadyCredited))
            {
                GameStatsManager.Instance.SetFlag(GungeonFlags.ACHIEVEMENT_STARTING_GUN, true);
                creditedAny = true;
            }
            if (MasteryHiddenFloorRules.ShouldAwardClientEnchantedGunAchievement(
                true, true, isDragunKill, gm.PrimaryPlayer.CharacterUsesRandomGuns, alreadyCredited))
            {
                if (gm.platformInterface != null)
                    gm.platformInterface.AchievementUnlock(Achievement.COMPLETE_GAME_WITH_ENCHANTED_GUN);
                creditedAny = true;
            }
            if (MasteryHiddenFloorRules.ShouldAwardClientChallengeModeAchievement(
                true, true, isDragunKill, ChallengeManager.CHALLENGE_MODE_ACTIVE, alreadyCredited))
            {
                if (gm.platformInterface != null)
                    gm.platformInterface.AchievementUnlock(Achievement.COMPLETE_GAME_WITH_CHALLENGE_MODE);
                creditedAny = true;
            }

            bool hasActiveCompanion = false;
            bool hasSuperSpaceTurtle = false;
            if (gm.PrimaryPlayer.passiveItems != null)
            {
                for (int i = 0; i < gm.PrimaryPlayer.passiveItems.Count; i++)
                {
                    CompanionItem companionItem = gm.PrimaryPlayer.passiveItems[i] as CompanionItem;
                    if (companionItem == null || !companionItem.ExtantCompanion) continue;
                    hasActiveCompanion = true;
                    CompanionController cc = companionItem.ExtantCompanion.GetComponent<CompanionController>();
                    if (cc != null && cc.companionID == CompanionController.CompanionIdentifier.SUPER_SPACE_TURTLE)
                    {
                        hasSuperSpaceTurtle = true;
                    }
                }
            }
            if (MasteryHiddenFloorRules.ShouldAwardClientCompanionSunlightSpearFlag(
                true, true, isDragunKill, hasActiveCompanion, alreadyCredited))
            {
                GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);
                creditedAny = true;
            }
            if (MasteryHiddenFloorRules.ShouldAwardClientDragunWithTurtleFlag(
                true, true, isDragunKill, hasSuperSpaceTurtle, alreadyCredited))
            {
                GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_DRAGUN_WITH_TURTLE, true);
                creditedAny = true;
            }
            if (creditedAny)
            {
                __instance.masteryItemCredits.RecordForgeCredit(__instance.myFloor);
            }
        }

        private static int CountSecretBulletManFlags()
        {
            if (!GameStatsManager.HasInstance) return 0;
            int count = 0;
            for (int i = 0; i < SecretBulletManFlags.Length; i++)
            {
                if (GameStatsManager.Instance.GetFlag(SecretBulletManFlags[i])) count++;
            }
            return count;
        }

        private static void SecretBulletManUpdatePrefix(ref int __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || !GameStatsManager.HasInstance)
            {
                __state = -1;
                return;
            }
            __state = CountSecretBulletManFlags();
        }

        private static void SecretBulletManUpdatePostfix(int __state)
        {
            if (__state < 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !GameStatsManager.HasInstance) return;
            int after = CountSecretBulletManFlags();
            int unlocked = MasteryHiddenFloorRules.SelectNewlyUnlockedSecretBulletManFlagIndex(__state, after);
            if (MasteryHiddenFloorRules.ShouldPublishSparedSecretBulletMan(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, unlocked))
            {
                PublishSharedBossProgress(SecretBulletManFlags[unlocked - 1]);
            }
        }
    }
}
