using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo MasteryChestSecretRainbowRevealedField =
            AccessTools.Field(typeof(Chest), "m_secretRainbowRevealed");

        private static readonly FieldInfo WallMimicHiddenField =
            AccessTools.Field(typeof(WallMimicController), "m_isHidden");

        private static readonly FieldInfo WallMimicFacingField =
            AccessTools.Field(typeof(WallMimicController), "m_facingDirection");

        private static readonly FieldInfo WallMimicGoopDoerField =
            AccessTools.Field(typeof(WallMimicController), "m_goopDoer");

        private static readonly MethodInfo WallMimicBecomeMimicMethod =
            AccessTools.Method(typeof(WallMimicController), "BecomeMimic", Type.EmptyTypes);

        private static readonly FieldInfo GunDepletionGunField =
            AccessTools.Field(typeof(SpawnItemOnGunDepletion), "m_gun");

        private static readonly FieldInfo ChestIsMimicField =
            AccessTools.Field(typeof(Chest), "m_isMimic");

        private static readonly FieldInfo ChestIsGlitchChestField =
            AccessTools.Field(typeof(Chest), "m_isGlitchChest");

        private const byte ChestLockUnlockTrapAction = 0xFA;

        private const byte ChestLockBreakTrapAction = 0xF9;

        private const byte ChestSecretRainbowRevealTrapAction = 0xF8;

        private int remoteMimicPassiveTrackedFloor = int.MinValue;

        private bool remoteMimicRingHeldOnFloor;

        private bool remoteMimicToothHeldOnFloor;

        private int clientMimicChestBrokenFloor = int.MinValue;

        private readonly HashSet<int> clientMimicChestBrokenIds = new HashSet<int>();

        private int clientLocalGunDepletionChestFloor = int.MinValue;

        private readonly HashSet<int> clientLocalGunDepletionChestIds = new HashSet<int>();

        private static void HostChestMimicPrefirePrefix(Chest __instance, out bool __state)
        {
            __state = __instance != null && __instance.IsMimic && !__instance.IsMirrorChest
                && !__instance.pickedUp && !IsNpcPersonalReward(__instance);
        }

        private static void HostChestMimicPrefirePostfix(Chest __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted,
                __state, __instance != null && __instance.pickedUp))
            {
                plugin.PublishBossFlagProgress((int)Achievement.PREFIRE_ON_MIMIC, 1);
            }
        }

        private static void HostPedestalMimicPrefirePrefix(RewardPedestal __instance, out bool __state)
        {
            __state = __instance != null && __instance.IsMimic && !__instance.pickedUp;
        }

        private static void HostPedestalMimicPrefirePostfix(RewardPedestal __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted,
                __state, __instance != null && __instance.pickedUp))
            {
                plugin.PublishBossFlagProgress((int)Achievement.PREFIRE_ON_MIMIC, 1);
            }
        }

        private static bool ClientBlockPedestalMimicPrefix(RewardPedestal __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return false;
            if (__instance != null && !IsNpcPersonalReward(__instance) && !plugin.IsReplicaOrConvertedPedestal(__instance))
            {
                plugin.FreezeEnvironmentId(EnvironmentPedestal, __instance);
                int id = EnvironmentId(EnvironmentPedestal, __instance);
                if (id > 0)
                {
                    EnvironmentState state;
                    if (!plugin.environmentState.environmentStates.TryGetValue(id, out state))
                    {
                        state = new EnvironmentState { id = id, kind = EnvironmentPedestal,
                            position = __instance.transform.position };
                        plugin.environmentState.environmentStates[id] = state;
                    }
                    state.kind = EnvironmentPedestal;
                    state.revision++;
                    if (state.revision == 0) state.revision = 1;
                    state.destroyed = true;
                    state.coopChest = false;
                    state.chestRevival = false;
                    state.truthChest = false;
                    state.bossRewardChest = null;
                    plugin.PublishEnvironmentState(state, EnvironmentBroken);
                }
            }
            return true;
        }

        private static void HostPedestalMimicFlagPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldPublishPedestalMimicUnlockFlag(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted,
                GameStatsManager.HasInstance && GameStatsManager.Instance.GetFlag(
                    GungeonFlags.ITEMSPECIFIC_HAS_BEEN_PEDESTAL_MIMICKED)))
            {
                plugin.PublishBossFlagProgress((int)GungeonFlags.ITEMSPECIFIC_HAS_BEEN_PEDESTAL_MIMICKED, 0);
            }
        }

        private static Chest FindChestByTrapIdOrPosition(int id, Vector2 position)
        {
            Chest[] chests = HiddenFloorCandidates<Chest>();
            Chest nearest = null;
            float best = 4f;
            bool finitePos = IsFinite(position.x) && IsFinite(position.y);
            for (int i = 0; i < chests.Length; i++)
            {
                Chest candidate = chests[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, candidate) == id) return candidate;
                if (finitePos)
                {
                    float sq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = candidate;
                    }
                }
            }
            return nearest;
        }

        private void PublishChestStateTrap(Chest chest, byte action)
        {
            if (chest == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, chest);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = chest.transform.position };
                environmentState.environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = chest.transform.position;
            state.switchDirection = action;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private static bool ChestForceUnlockSyncPrefix(Chest __instance, out bool __state)
        {
            __state = __instance != null && __instance.IsLocked && !__instance.IsLockBroken
                && !__instance.pickedUp && !IsNpcPersonalReward(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null && plugin.IsClient && plugin.sessionStarted
                && !plugin.environmentState.replayingTrap && !plugin.environmentState.replayingEnvironment
                && GameManager.HasInstance && GameManager.Instance != null
                && !GameManager.Instance.IsLoadingLevel && !Dungeon.IsGenerating)
            {
                plugin.SendEnvironmentTrapRequest(__instance, ChestLockUnlockTrapAction);
                return false;
            }
            return true;
        }

        private static void ChestForceUnlockSyncPostfix(Chest __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !plugin.IsClient && MasteryHiddenFloorRules.ShouldSyncChestStateTrap(
                plugin.sessionStarted, plugin.environmentState.replayingTrap, plugin.environmentState.replayingEnvironment,
                __state, __instance != null && !__instance.IsLocked && !__instance.IsLockBroken))
            {
                plugin.PublishChestStateTrap(__instance, ChestLockUnlockTrapAction);
            }
        }

        private static bool ChestBreakLockSyncPrefix(Chest __instance, out bool __state)
        {
            __state = __instance != null && __instance.IsLocked && !__instance.IsLockBroken
                && !__instance.pickedUp && !IsNpcPersonalReward(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null && plugin.IsClient && plugin.sessionStarted
                && !plugin.environmentState.replayingTrap && !plugin.environmentState.replayingEnvironment
                && GameManager.HasInstance && GameManager.Instance != null
                && !GameManager.Instance.IsLoadingLevel && !Dungeon.IsGenerating)
            {
                plugin.SendEnvironmentTrapRequest(__instance, ChestLockBreakTrapAction);
                return false;
            }
            return true;
        }

        private static void ChestBreakLockSyncPostfix(Chest __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !plugin.IsClient && MasteryHiddenFloorRules.ShouldSyncChestStateTrap(
                plugin.sessionStarted, plugin.environmentState.replayingTrap, plugin.environmentState.replayingEnvironment,
                __state, __instance != null && __instance.IsLockBroken))
            {
                plugin.PublishChestStateTrap(__instance, ChestLockBreakTrapAction);
            }
        }

        private static void ChestRevealRainbowSyncPrefix(Chest __instance, out bool __state)
        {
            bool revealed = __instance != null && MasteryChestSecretRainbowRevealedField != null
                && (bool)MasteryChestSecretRainbowRevealedField.GetValue(__instance);
            __state = __instance != null && __instance.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW
                && !__instance.pickedUp && !__instance.IsOpen && !__instance.IsBroken
                && !IsNpcPersonalReward(__instance) && !revealed;
        }

        private static void ChestRevealRainbowSyncPostfix(Chest __instance, bool __state)
        {
            bool nowRevealed = __instance != null && MasteryChestSecretRainbowRevealedField != null
                && (bool)MasteryChestSecretRainbowRevealedField.GetValue(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldSyncChestStateTrap(
                plugin.sessionStarted, plugin.environmentState.replayingTrap, plugin.environmentState.replayingEnvironment,
                __state, nowRevealed))
            {
                if (plugin.IsClient) plugin.SendEnvironmentTrapRequest(__instance, ChestSecretRainbowRevealTrapAction);
                else plugin.PublishChestStateTrap(__instance, ChestSecretRainbowRevealTrapAction);
            }
        }

        private static bool ApplyChestStateTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            int action = __instance != null
                ? MasteryHiddenFloorRules.ClassifyChestStateTrapAction(
                    !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                    direction, ChestLockUnlockTrapAction, ChestLockBreakTrapAction, ChestSecretRainbowRevealTrapAction)
                : 0;
            if (action == 0) return true;
            Chest chest = FindChestByTrapIdOrPosition(id, position);
            if (chest == null)
            {
                __instance.ReplyEnvironmentTerminalState(id, txn, source);
                return false;
            }
            Peer remote;
            float maxDistSq = (action == 1 || action == 3) ? 1600f : 64f;
            if (__instance.IsCoopDown(slot)
                || !__instance.remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)chest.transform.position).sqrMagnitude > maxDistSq)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            {
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(chest, gm.Dungeon), chest.transform);
            }
            if (!chest.pickedUp && !chest.IsOpen && !chest.IsBroken)
            {
                if (action == 1 && chest.IsLocked && !chest.IsLockBroken)
                {
                    chest.ForceUnlock();
                }
                else if (action == 2 && chest.IsLocked && !chest.IsLockBroken)
                {
                    chest.BreakLock();
                }
                else if (action == 3 && chest.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW)
                {
                    chest.RevealSecretRainbow();
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool TryReplayChestStateTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            if (__instance == null || packet == null || packet.Length < EnvironmentPacketSize
                || packet[25] != EnvironmentTrap)
            {
                return true;
            }
            int action = MasteryHiddenFloorRules.ClassifyChestStateTrapAction(
                __instance.IsClient, __instance.sessionStarted, packet[EnvironmentFlipDirectionOffset],
                ChestLockUnlockTrapAction, ChestLockBreakTrapAction, ChestSecretRainbowRevealTrapAction);
            if (action == 0) return true;
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            Chest chest = FindChestByTrapIdOrPosition(id, position);
            if (chest == null)
            {
                __result = false;
                return false;
            }
            bool prev = __instance.environmentState.replayingTrap;
            __instance.environmentState.replayingTrap = true;
            try
            {
                if (action == 1 && (chest.IsLocked || chest.IsLockBroken || chest.IsSealed))
                {
                    if (chest.IsLockBroken) chest.IsLockBroken = false;
                    if (chest.IsSealed) chest.IsSealed = false;
                    chest.ForceUnlock();
                }
                else if (action == 2 && !chest.IsLockBroken)
                {
                    chest.BreakLock();
                }
                else if (action == 3 && chest.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW)
                {
                    chest.RevealSecretRainbow();
                }
            }
            finally
            {
                __instance.environmentState.replayingTrap = prev;
            }
            __result = true;
            return false;
        }

        private static int WallMimicDirectionToCardinal(DungeonData.Direction dir)
        {
            switch (dir)
            {
                case DungeonData.Direction.NORTH: return 0;
                case DungeonData.Direction.EAST: return 1;
                case DungeonData.Direction.SOUTH: return 2;
                case DungeonData.Direction.WEST: return 3;
                default: return -1;
            }
        }

        private static void WallMimicUpdatePostfix(WallMimicController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted)
                return;
            if (WallMimicHiddenField == null || WallMimicFacingField == null || WallMimicBecomeMimicMethod == null)
                return;
            bool isHidden = (bool)WallMimicHiddenField.GetValue(__instance);
            if (!isHidden) return;
            if (PassiveItem.IsFlagSetAtAll(typeof(MimicRingItem))) return;
            if (__instance.specRigidbody == null || __instance.specRigidbody.PixelColliders == null
                || __instance.specRigidbody.PixelColliders.Count <= 2)
            {
                return;
            }
            DungeonData.Direction dir = (DungeonData.Direction)WallMimicFacingField.GetValue(__instance);
            int cardinal = WallMimicDirectionToCardinal(dir);
            Vector2 colliderOrigin = __instance.specRigidbody.PixelColliders[2].UnitBottomLeft;
            float minX, minY, maxX, maxY;
            if (!MasteryHiddenFloorRules.TryGetWallMimicWakeBounds(
                colliderOrigin.x, colliderOrigin.y, cardinal, out minX, out minY, out maxX, out maxY))
            {
                return;
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos)
                    continue;
                bool aliveOnFloor = plugin.CoopSlotConnected(slot) && !plugin.IsSlotDownOrDeadForMastery(slot)
                    && remote.floor == plugin.hostFloorCounter;
                if (!MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(
                    true, true, true, false, aliveOnFloor,
                    remote.netPos.x, remote.netPos.y, minX, minY, maxX, maxY))
                {
                    continue;
                }
                GoopDoer goopDoer = WallMimicGoopDoerField != null
                    ? WallMimicGoopDoerField.GetValue(__instance) as GoopDoer : null;
                if (goopDoer != null)
                {
                    Vector2 goopCenter = __instance.specRigidbody.PixelColliders[2].UnitCenter;
                    if (dir == DungeonData.Direction.NORTH)
                    {
                        goopCenter += Vector2.up;
                    }
                    DeadlyDeadlyGoopManager goopManager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(goopDoer.goopDefinition);
                    if (goopManager != null)
                    {
                        goopManager.TimedAddGoopArc(goopCenter, 3f, 90f,
                            DungeonData.GetIntVector2FromDirection(dir).ToVector2(), 0.2f);
                    }
                }
                __instance.StartCoroutine((System.Collections.IEnumerator)WallMimicBecomeMimicMethod.Invoke(__instance, null));
                break;
            }
        }

        private void ReconcileRemoteMimicPassivesOnHost()
        {
            if (IsClient || !hosting || !sessionStarted) return;
            bool isGenerating = Dungeon.IsGenerating || generationAssemblyOpen;
            if (isGenerating) return;
            if (remoteMimicPassiveTrackedFloor != hostFloorCounter)
            {
                remoteMimicPassiveTrackedFloor = hostFloorCounter;
                remoteMimicRingHeldOnFloor = false;
                remoteMimicToothHeldOnFloor = false;
            }
            bool ringNow = RemoteTeamHoldsSharedPassiveType(typeof(MimicRingItem));
            bool toothNow = RemoteTeamHoldsSharedPassiveType(typeof(MimicToothNecklaceItem));
            bool triggerRing = MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(
                true, sessionStarted, isGenerating, remoteMimicRingHeldOnFloor, ringNow);
            bool triggerTooth = MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(
                true, sessionStarted, isGenerating, remoteMimicToothHeldOnFloor, toothNow);
            remoteMimicRingHeldOnFloor = ringNow;
            remoteMimicToothHeldOnFloor = toothNow;
            if (!triggerRing && !triggerTooth) return;
            if (StaticReferenceManager.AllChests == null) return;
            for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
            {
                Chest chest = StaticReferenceManager.AllChests[i];
                if (chest == null || chest.IsOpen || chest.IsBroken) continue;
                bool wasLocked = chest.IsLocked && !chest.IsLockBroken;
                chest.MaybeBecomeMimic();
                if (wasLocked && !chest.IsLocked && !chest.IsLockBroken)
                {
                    PublishChestStateTrap(chest, ChestLockUnlockTrapAction);
                }
            }
        }

        private static void ClientMimicDeathChestBrokenPostfix(EtgMultiplayerPlugin __instance, EnemyState st)
        {
            if (__instance != null) __instance.HandleClientMimicDeathCleanup(st);
        }

        private void HandleClientMimicDeathCleanup(EnemyState st)
        {
            if (!IsClient || !sessionStarted || st == null || st.actor == null)
                return;
            if (clientMimicChestBrokenFloor != myFloor)
            {
                clientMimicChestBrokenFloor = myFloor;
                clientMimicChestBrokenIds.Clear();
            }
            int actorId = st.actor.GetInstanceID();
            bool already = clientMimicChestBrokenIds.Contains(actorId);
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(
                IsClient, sessionStarted, st.actor.IsMimicEnemy,
                primary != null, primary != null && primary.OnChestBroken != null, already))
            {
                clientMimicChestBrokenIds.Add(actorId);
                primary.OnChestBroken(primary, null);
            }
            if (st.actor.IsMimicEnemy)
            {
                // Restore out-of-combat speed (PlayerController.cs:1735 checks StaticReferenceManager.AllEnemies
                // for IsMimicEnemy && !IsGone) and remove any un-transformed client Chest/Pedestal replica.
                st.actor.IsGone = true;
                try
                {
                    if (StaticReferenceManager.AllEnemies != null)
                        StaticReferenceManager.AllEnemies.Remove(st.actor);
                }
                catch (Exception) { }
            }
        }

        private static bool ClientGunDepletionChestPrefix(SpawnItemOnGunDepletion __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.enabled || __instance.UsesSpecificItem)
            {
                return true;
            }
            Gun gun = GunDepletionGunField != null ? GunDepletionGunField.GetValue(__instance) as Gun : null;
            if (gun == null) return true;
            PlayerController owner = gun.CurrentOwner as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            bool synergyOk = !__instance.IsSynergyContingent
                || (owner != null && owner.HasActiveBonusSynergy(__instance.SynergyToCheck));
            RoomHandler room = owner != null ? owner.CurrentRoom : null;
            if (!MasteryHiddenFloorRules.ShouldHandleClientGunDepletionChest(
                plugin.IsClient,
                plugin.sessionStarted,
                __instance.enabled,
                __instance.UsesSpecificItem,
                gun.ammo <= 0,
                isLocal,
                synergyOk,
                room != null))
            {
                return true;
            }
            if (!GameManager.HasInstance || GameManager.Instance.RewardManager == null) return true;
            if (plugin.clientLocalGunDepletionChestFloor != plugin.myFloor)
            {
                plugin.clientLocalGunDepletionChestFloor = plugin.myFloor;
                plugin.clientLocalGunDepletionChestIds.Clear();
            }
            IntVector2 cell = room.GetBestRewardLocation(IntVector2.One * 3, RoomHandler.RewardLocationStyle.PlayerCenter);
            Chest chest = GameManager.Instance.RewardManager.SpawnTotallyRandomChest(cell);
            if (chest != null)
            {
                chest.IsLocked = false;
                if (ChestIsMimicField != null) ChestIsMimicField.SetValue(chest, false);
                if (ChestIsGlitchChestField != null) ChestIsGlitchChestField.SetValue(chest, false);
                NpcPersonalRewardSource personal = chest.GetComponent<NpcPersonalRewardSource>();
                if (personal == null) personal = chest.gameObject.AddComponent<NpcPersonalRewardSource>();
                personal.player = owner;
                personal.owner = Guid.Empty;
                plugin.clientLocalGunDepletionChestIds.Add(chest.GetInstanceID());
            }
            if (owner.inventory != null) owner.inventory.RemoveGunFromInventory(gun);
            UnityEngine.Object.Destroy(gun.gameObject);
            return false;
        }

        private static void ClientLocalGunDepletionChestOpenPrefix(Chest __instance, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (plugin.clientLocalGunDepletionChestFloor != plugin.myFloor)
            {
                plugin.clientLocalGunDepletionChestFloor = plugin.myFloor;
                plugin.clientLocalGunDepletionChestIds.Clear();
            }
            int chestInstanceId = __instance.GetInstanceID();
            if (!MasteryHiddenFloorRules.ShouldBypassHostChestOpenForClientLocalChest(
                plugin.IsClient,
                plugin.sessionStarted,
                plugin.environmentState.replayingEnvironment,
                plugin.clientLocalGunDepletionChestIds.Contains(chestInstanceId)))
            {
                return;
            }
            plugin.environmentState.replayingEnvironment = true;
            __state = true;
        }

        private static void ClientLocalGunDepletionChestOpenFinalizer(Chest __instance, bool __state)
        {
            if (!__state) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.environmentState.replayingEnvironment = false;
            if (__instance != null)
            {
                plugin.clientLocalGunDepletionChestIds.Remove(__instance.GetInstanceID());
            }
        }
    }
}
