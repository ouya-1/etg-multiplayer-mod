using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class LocalShrineConversationLease
        {
            public MonoBehaviour shrine;
            public PlayerController interactor;
            public Transform talkPoint;
            public FieldInfo useCountField;
            public FieldInfo parentRoomField;
            public bool restoreOnAbort, completed, closed;
            public GameUIRoot ui;
            public long capturedBarGen;
            public IEnumerator optionsRoutine;
        }

        private sealed class LocalDoctorActionLease
        {
            public SmashTentController tent;
            public PlayerController player;
            public bool isSmash, completed, closed;
        }

        private readonly List<LocalShrineConversationLease> localShrineLeases = new List<LocalShrineConversationLease>();
        private readonly List<LocalDoctorActionLease> localDoctorLeases = new List<LocalDoctorActionLease>();
        [ThreadStatic] private static LocalShrineConversationLease activeLocalShrineLease;

        private static readonly FieldInfo NpcFoyerFlagActiveField =
            AccessTools.Field(typeof(FoyerCharacterSelectFlag), "m_active");
        private static readonly MethodInfo NpcFoyerToggleSelfMethod =
            AccessTools.Method(typeof(FoyerCharacterSelectFlag), "ToggleSelf", new Type[] { typeof(bool) });
        private static readonly FieldInfo NpcGunslingCheckTalkDoer =
            AccessTools.Field(typeof(CheckTargetRoomComplete), "m_talkDoer");
        private static readonly FieldInfo NpcWinchesterCameraTriggeredField =
            AccessTools.Field(typeof(ArtfulDodgerCameraManipulator), "m_triggered");
        private static readonly FieldInfo NpcSmashTentHasSmashedField =
            AccessTools.Field(typeof(SmashTentController), "HasSmashed");
        private static readonly MethodInfo NpcSmashTentHandleEventMethod =
            AccessTools.Method(typeof(SmashTentController), "HandleSmashEvent",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip), typeof(int) });
        private static readonly FieldInfo NpcShrineUseCountField =
            AccessTools.Field(typeof(ShrineController), "m_useCount");
        private static readonly FieldInfo NpcShrineParentRoomField =
            AccessTools.Field(typeof(ShrineController), "m_parentRoom");
        private static readonly FieldInfo NpcChallengeShrineUseCountField =
            AccessTools.Field(typeof(ChallengeShrineController), "m_useCount");
        private static readonly FieldInfo NpcChallengeShrineParentRoomField =
            AccessTools.Field(typeof(ChallengeShrineController), "m_parentRoom");
        private static readonly FieldInfo NpcAdvancedShrineUseCountField =
            AccessTools.Field(typeof(AdvancedShrineController), "m_useCount");
        private static readonly FieldInfo NpcBeholsterShrineUseCountField =
            AccessTools.Field(typeof(BeholsterShrineController), "m_useCount");

        /// <summary>
        /// Installs Harmony hooks for online NPC co-op safety: foyer Cultist disablement, Lost Adventurer
        /// teammate map reveal callbacks, Gunsling King teammate-cleared target detection, synthetic room
        /// event suppression on NPCs/Winchester/shops, ShopItemController.ForceSteal gating, Winchester camera
        /// leak cleanup, Sherpa Boss Rush client block, Doctor/Shrine input-lock cleanup, and local Interact gates.
        /// </summary>
        private void InstallNpcCoopFixesHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(FoyerCharacterSelectFlag), "Update"),
                prefix: new HarmonyMethod(hooks, "NpcCoopCultistUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChangeCoopMode), "OnEnter"),
                prefix: new HarmonyMethod(hooks, "NpcChangeCoopModePrefix"));
            harmony.Patch(AccessTools.Method(typeof(Minimap), "RevealMinimapRoom",
                    new Type[] { typeof(RoomHandler), typeof(bool), typeof(bool), typeof(bool) }),
                prefix: new HarmonyMethod(hooks, "NpcMinimapRevealPrefix"),
                postfix: new HarmonyMethod(hooks, "NpcMinimapRevealPostfix"));
            harmony.Patch(AccessTools.Method(typeof(CheckTargetRoomComplete), "CheckRoom", new Type[] { typeof(bool) }),
                prefix: new HarmonyMethod(hooks, "NpcGunslingCheckRoomPrefix"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CheckGunslingChallengeComplete), "OnLateUpdate"),
                prefix: new HarmonyMethod(hooks, "NpcGunslingLateUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "PlayerEnteredRoom", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "PlayerExitedRoom", Type.EmptyTypes),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ShopItemController), "ForceSteal", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcShopForceStealPrefix"));

            harmony.Patch(AccessTools.Method(typeof(ArtfulDodgerRoomController), "HandleArcadeMusicEvents",
                    new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));
            harmony.Patch(AccessTools.Method(typeof(BaseShopController), "HandleEnter",
                    new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ShopController), "OnRoomEnter",
                    new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ShopController), "OnRoomExit", Type.EmptyTypes),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));
            harmony.Patch(AccessTools.Method(typeof(MetaShopController), "OnRoomEnter",
                    new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));

            harmony.Patch(AccessTools.Method(typeof(ArtfulDodgerCameraManipulator), "OnDestroy", Type.EmptyTypes),
                prefix: new HarmonyMethod(hooks, "NpcWinchesterCameraDestroyPrefix"));

            harmony.Patch(AccessTools.DeclaredMethod(typeof(TakeConsumable), "OnEnter"),
                prefix: new HarmonyMethod(hooks, "NpcClientBossRushTakePrefix"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ActivateBossRushElevator), "OnEnter"),
                prefix: new HarmonyMethod(hooks, "NpcClientActivateBossRushPrefix"));

            harmony.Patch(AccessTools.Method(typeof(SmashTentController), "HandleSmash",
                    new Type[] { typeof(PlayerController) }),
                postfix: new HarmonyMethod(hooks, "NpcDoctorSmashSafetyPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SmashTentController), "WaitForPlayerPosition",
                    new Type[] { typeof(PlayerController) }),
                postfix: new HarmonyMethod(hooks, "NpcDoctorWaitPositionPostfix"));

            Type[] playerArg = new Type[] { typeof(PlayerController) };
            harmony.Patch(AccessTools.Method(typeof(ShrineController), "Interact", playerArg),
                prefix: new HarmonyMethod(hooks, "NpcLocalInteractGatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(AdvancedShrineController), "Interact", playerArg),
                prefix: new HarmonyMethod(hooks, "NpcLocalInteractGatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(BeholsterShrineController), "Interact", playerArg),
                prefix: new HarmonyMethod(hooks, "NpcLocalInteractGatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeShrineController), "Interact", playerArg),
                prefix: new HarmonyMethod(hooks, "NpcLocalInteractGatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(HeartDispenser), "Interact", playerArg),
                prefix: new HarmonyMethod(hooks, "NpcLocalInteractGatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(LedgeGoblinHelmetController), "Interact", playerArg),
                prefix: new HarmonyMethod(hooks, "NpcLocalInteractGatePrefix"));

            harmony.Patch(AccessTools.Method(typeof(ShrineController), "HandleShrineConversation", playerArg),
                postfix: new HarmonyMethod(hooks, "NpcSimpleShrineConversationPostfix"));
            harmony.Patch(AccessTools.Method(typeof(ChallengeShrineController), "HandleShrineConversation", playerArg),
                postfix: new HarmonyMethod(hooks, "NpcChallengeShrineConversationPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AdvancedShrineController), "HandleShrineConversation", playerArg),
                postfix: new HarmonyMethod(hooks, "NpcAdvancedShrineConversationPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AdvancedShrineController), "HandleSpentText", playerArg),
                postfix: new HarmonyMethod(hooks, "NpcAdvancedShrineSpentPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BeholsterShrineController), "HandleShrineConversation", playerArg),
                postfix: new HarmonyMethod(hooks, "NpcBeholsterShrineConversationPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BeholsterShrineController), "HandleSpentText", playerArg),
                postfix: new HarmonyMethod(hooks, "NpcBeholsterShrineSpentPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "WarpToPoint",
                    new Type[] { typeof(Vector2), typeof(bool), typeof(bool) }),
                prefix: new HarmonyMethod(hooks, "NpcBeforeLocalWarpPrefix"));
        }

        public static bool NpcCoopCultistUpdatePrefix(FoyerCharacterSelectFlag __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.IsCoopCharacter) return true;
            bool isLocalCoop = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            if (!NpcCoopRules.ShouldDisableLocalCoopCultist(
                    plugin.hosting, plugin.IsClient, plugin.sessionStarted, __instance.IsCoopCharacter, isLocalCoop))
                return true;
            if (NpcFoyerFlagActiveField != null && NpcFoyerToggleSelfMethod != null)
            {
                bool active = (bool)NpcFoyerFlagActiveField.GetValue(__instance);
                if (active) NpcFoyerToggleSelfMethod.Invoke(__instance, new object[] { false });
            }
            return false;
        }

        public static bool NpcChangeCoopModePrefix(ChangeCoopMode __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            if (!NpcCoopRules.ShouldBlockChangeCoopMode(
                    plugin.hosting, plugin.IsClient, plugin.sessionStarted,
                    __instance.IsTestCoopValid, __instance.TargetCoopMode))
                return true;
            if (!__instance.IsTestCoopValid && __instance.TargetCoopMode
                && GameUIRoot.HasInstance && GameUIRoot.Instance != null
                && GameUIRoot.Instance.notificationController != null)
            {
                GameUIRoot.Instance.notificationController.DoCustomNotification(
                    MenuText("Local Co-op Unavailable", "联机房间中无法开启本地双人"),
                    MenuText("Leave the online room before starting local co-op.", "请先退出联机房间后再开启本地双人模式。"),
                    null, -1);
            }
            __instance.Finish();
            return false;
        }

        public static void NpcMinimapRevealPrefix(RoomHandler __0, out bool __state)
        {
            __state = __0 != null && !__0.RevealedOnMap;
        }

        public static void NpcMinimapRevealPostfix(RoomHandler __0, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null) return;
            bool newlyRevealed = __state && __0.RevealedOnMap;
            bool obscured = __0.visibility == RoomHandler.VisibilityStatus.OBSCURED;
            if (!NpcCoopRules.ShouldFireLostAdventurerRoomVisited(plugin.sessionStarted, newlyRevealed, obscured))
                return;
            if (!GameManager.HasInstance || GameManager.Instance == null || GameManager.Instance.Dungeon == null)
                return;
            Action callback = GameManager.Instance.Dungeon.OnAnyRoomVisited;
            if (callback == null) return;
            try { callback(); }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
        }

        private bool IsRoomExploredByParty(RoomHandler room)
        {
            if (room == null) return false;
            if (ghostExploredRooms.Contains(room)) return true;
            NetworkRoom net;
            return IsClient && networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out net)
                && (net.flags & 18) != 0;
        }

        partial void CheckNpcRoomExplored(RoomHandler room, ref bool explored)
        {
            if (room != null && IsRoomExploredByParty(room)) explored = true;
        }

        public static bool NpcGunslingCheckRoomPrefix(CheckTargetRoomComplete __instance, bool __0, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || NpcGunslingCheckTalkDoer == null)
                return true;
            TalkDoerLite talkDoer = NpcGunslingCheckTalkDoer.GetValue(__instance) as TalkDoerLite;
            if (talkDoer == null) return true;
            RoomHandler parent = talkDoer.GetAbsoluteParentRoom();
            RoomHandler target = parent == null ? null : parent.injectionTarget;
            if (parent == null || target == null) return true;
            __result = EvaluateGunslingTargetRoom(plugin, parent, target, __0);
            return false;
        }

        private static bool EvaluateGunslingTargetRoom(
            EtgMultiplayerPlugin plugin, RoomHandler parent, RoomHandler target, bool canFallback)
        {
            if (parent == null || target == null) return false;
            bool locallyVisible = target.visibility != RoomHandler.VisibilityStatus.OBSCURED
                && target.visibility != RoomHandler.VisibilityStatus.REOBSCURED;
            bool exploredByParty = plugin.IsRoomExploredByParty(target);
            bool hasEnemies = target.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            if (NpcCoopRules.IsGunslingTargetAlreadyCleared(locallyVisible, exploredByParty, hasEnemies))
            {
                if (!canFallback) return false;
                if (parent.distanceFromEntrance > target.distanceFromEntrance)
                {
                    for (int i = 0; i < parent.connectedRooms.Count; i++)
                    {
                        RoomHandler candidate = parent.connectedRooms[i];
                        if (candidate != null && candidate.distanceFromEntrance > parent.distanceFromEntrance
                            && candidate.EverHadEnemies)
                        {
                            parent.injectionTarget = candidate;
                            break;
                        }
                    }
                }
                return EvaluateGunslingTargetRoom(plugin, parent, parent.injectionTarget, false);
            }
            return true;
        }

        private static bool remoteRoomEntryPhysicsReady;
        private readonly RemoteRoomEntryScopeCore remoteRoomEntryScope = new RemoteRoomEntryScopeCore();

        private void InvokeRemoteRoomEntered(RoomHandler room, PlayerController player)
        {
            remoteRoomEntryScope.InvokeRemoteRoomEntered(room, player, NativeRoomEntered, networkRoomLedger, remoteRoomEntryPhysicsReady);
        }

        private bool IsSyntheticRemoteRoomEvent()
        {
            return remoteRoomEntryScope.IsSyntheticRemoteRoomEvent(networkRoomLedger);
        }

        public static bool ShouldSkipRemoteRoomEntryPhysics(RoomHandler room, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.remoteRoomEntryScope.ShouldSkipPhysics(room, player);
        }

        public static bool NpcSyntheticRoomEventPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            return !NpcCoopRules.ShouldSuppressSyntheticNpcRoomEvent(
                plugin.sessionStarted, plugin.IsSyntheticRemoteRoomEvent());
        }

        public static bool NpcShopForceStealPrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            return NpcCoopRules.ShouldAllowLocalShopForceSteal(plugin.sessionStarted, plugin.CanUseLocalNpc(__0));
        }

        public static void NpcWinchesterCameraDestroyPrefix(ArtfulDodgerCameraManipulator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || NpcWinchesterCameraTriggeredField == null) return;
            bool triggered = (bool)NpcWinchesterCameraTriggeredField.GetValue(__instance);
            if (!NpcCoopRules.ShouldReleaseWinchesterCameraOnDestroy(plugin.sessionStarted, triggered)) return;
            NpcWinchesterCameraTriggeredField.SetValue(__instance, false);
            if (Minimap.HasInstance && Minimap.Instance != null)
                Minimap.Instance.TemporarilyPreventMinimap = false;
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.MainCameraController != null)
            {
                CameraController camera = GameManager.Instance.MainCameraController;
                camera.SetManualControl(false);
                if (Mathf.Abs(camera.OverrideZoomScale - __instance.OverrideZoomScale) < 0.001f)
                    camera.OverrideZoomScale = plugin.LocalZoomBaselineTarget();
            }
        }

        private static bool StateContainsActivateBossRush(FsmState state)
        {
            if (state == null || state.Actions == null) return false;
            for (int i = 0; i < state.Actions.Length; i++)
                if (state.Actions[i] is ActivateBossRushElevator) return true;
            return false;
        }

        private static bool TakeConsumableLeadsToBossRushActivation(TakeConsumable action)
        {
            if (action == null || action.State == null || action.Fsm == null) return false;
            if (StateContainsActivateBossRush(action.State)) return true;
            if (action.State.Transitions == null) return false;
            Queue<FsmState> pending = new Queue<FsmState>();
            Queue<int> depths = new Queue<int>();
            HashSet<FsmState> visited = new HashSet<FsmState>();
            visited.Add(action.State);
            for (int i = 0; i < action.State.Transitions.Length; i++)
            {
                FsmTransition transition = action.State.Transitions[i];
                if (transition == null || string.IsNullOrEmpty(transition.ToState)) continue;
                if (action.success != null && transition.FsmEvent != null
                    && transition.FsmEvent != action.success && transition.FsmEvent.Name != action.success.Name)
                    continue;
                FsmState target = action.Fsm.GetState(transition.ToState);
                if (target != null && visited.Add(target))
                {
                    pending.Enqueue(target);
                    depths.Enqueue(1);
                }
            }
            while (pending.Count > 0)
            {
                FsmState current = pending.Dequeue();
                int depth = depths.Dequeue();
                if (StateContainsActivateBossRush(current)) return true;
                if (depth >= 2 || current.Transitions == null) continue;
                for (int i = 0; i < current.Transitions.Length; i++)
                {
                    FsmTransition transition = current.Transitions[i];
                    if (transition == null || string.IsNullOrEmpty(transition.ToState)) continue;
                    FsmState next = action.Fsm.GetState(transition.ToState);
                    if (next != null && visited.Add(next))
                    {
                        pending.Enqueue(next);
                        depths.Enqueue(depth + 1);
                    }
                }
            }
            return false;
        }

        public static bool NpcClientBossRushTakePrefix(TakeConsumable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            bool isFoyer = GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsFoyer;
            bool isMeta = __instance.consumableType == BravePlayMakerUtility.ConsumableType.MetaCurrency;
            if (!plugin.IsClient || !isFoyer || !isMeta) return true;
            if (!NpcCoopRules.ShouldBlockClientBossRushPayment(
                    plugin.IsClient, isFoyer, isMeta, TakeConsumableLeadsToBossRushActivation(__instance)))
                return true;
            if (__instance.Fsm != null) __instance.Fsm.Event("RESTART");
            if (GameUIRoot.HasInstance && GameUIRoot.Instance != null && GameUIRoot.Instance.notificationController != null)
            {
                GameUIRoot.Instance.notificationController.DoCustomNotification(
                    MenuText("Ask the host to start Boss Rush", "请由房主发起 Boss Rush"),
                    MenuText("Clients do not need to pay Hegemony Credits.", "客机无需支付霸权币。"), null, -1);
            }
            __instance.Finish();
            return false;
        }

        public static bool NpcClientActivateBossRushPrefix(ActivateBossRushElevator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            bool isFoyer = GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsFoyer;
            if (!NpcCoopRules.ShouldBlockClientActivateBossRush(plugin.IsClient, isFoyer)) return true;
            __instance.Finish();
            return false;
        }

        public static void NpcBeforeLocalWarpPrefix(PlayerController __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            bool isPrimary = GameManager.HasInstance && GameManager.Instance != null
                && ReferenceEquals(__instance, GameManager.Instance.PrimaryPlayer);
            bool bossBoarding = plugin.applyingBossBoarding || plugin.localBossBoardingKey != 0;
            bool leavingRoom = false;
            if (isPrimary && !bossBoarding && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null)
            {
                DungeonData data = GameManager.Instance.Dungeon.data;
                IntVector2 cell = __0.ToIntVector2(VectorConversions.Floor);
                if (data.CheckInBoundsAndValid(cell))
                    leavingRoom = !ReferenceEquals(data.GetAbsoluteRoomFromPosition(cell), __instance.CurrentRoom);
            }
            if (!NpcCoopRules.ShouldCleanupBeforeLocalWarp(plugin.sessionStarted, isPrimary, bossBoarding, leavingRoom))
                return;
            plugin.AbortNpcCoopLeasesForWarp();
            TalkDoerLite partner = __instance.TalkPartner;
            if (!object.ReferenceEquals(partner, null))
            {
                if (!(bool)partner)
                {
                    __instance.TalkPartner = null;
                    __instance.IsTalking = false;
                }
                else if (ReferenceEquals(partner.TalkingPlayer, __instance))
                {
                    try { EndConversation.ForceEndConversation(partner); }
                    catch (Exception e) { plugin.ReportNpcInteractionError(e); }
                    TalkDoerLite remaining = __instance.TalkPartner;
                    if (!object.ReferenceEquals(remaining, null) && (bool)remaining
                        && !remaining.HasPlayerLocked && ReferenceEquals(remaining.TalkingPlayer, __instance))
                    {
                        remaining.TalkingPlayer = null;
                    }
                }
            }
        }

        partial void ObserveNpcCoopBarOpening(GameUIRoot ui, long generation)
        {
            LocalShrineConversationLease lease = activeLocalShrineLease;
            if (lease != null && !lease.closed && generation != 0)
            {
                lease.ui = ui;
                lease.capturedBarGen = generation;
            }
        }

        partial void ObserveNpcCoopBarRoutine(GameUIRoot ui, ref IEnumerator routine)
        {
            LocalShrineConversationLease lease = activeLocalShrineLease;
            if (lease != null && !lease.closed && lease.ui == ui && lease.capturedBarGen == conversationBarGeneration)
                lease.optionsRoutine = routine;
        }

        partial void TickNpcCoopInteractionLeases(bool reset)
        {
            if (localShrineLeases.Count > 0)
            {
                List<LocalShrineConversationLease> snapshot = new List<LocalShrineConversationLease>(localShrineLeases);
                for (int i = 0; i < snapshot.Count; i++)
                {
                    LocalShrineConversationLease lease = snapshot[i];
                    bool shrineAlive = lease.shrine != null && lease.shrine.gameObject.activeInHierarchy;
                    bool canUse = CanUseLocalNpc(lease.interactor);
                    bool bossBoarding = localBossBoardingKey != 0 || applyingBossBoarding;
                    if (reset || NpcCoopRules.ShouldAbortShrineConversation(
                            sessionStarted, canUse, bossBoarding, shrineAlive))
                    {
                        CloseLocalShrineLease(lease, !reset && shrineAlive);
                    }
                }
            }
            if (localDoctorLeases.Count > 0)
            {
                List<LocalDoctorActionLease> snapshot = new List<LocalDoctorActionLease>(localDoctorLeases);
                for (int i = 0; i < snapshot.Count; i++)
                {
                    LocalDoctorActionLease lease = snapshot[i];
                    bool tentAlive = lease.tent != null && lease.tent.gameObject.activeInHierarchy;
                    bool canUse = CanUseLocalNpc(lease.player);
                    bool bossBoarding = localBossBoardingKey != 0 || applyingBossBoarding;
                    bool hasSmashed = lease.isSmash && lease.tent != null && NpcSmashTentHasSmashedField != null
                        && (bool)NpcSmashTentHasSmashedField.GetValue(lease.tent);
                    if (reset || NpcCoopRules.ShouldAbortDoctorSmash(
                            sessionStarted, canUse, bossBoarding, tentAlive, hasSmashed))
                    {
                        CloseLocalDoctorLease(lease);
                    }
                }
            }
        }

        private void AbortNpcCoopLeasesForWarp()
        {
            if (localShrineLeases.Count > 0)
            {
                List<LocalShrineConversationLease> snapshot = new List<LocalShrineConversationLease>(localShrineLeases);
                for (int i = 0; i < snapshot.Count; i++)
                {
                    LocalShrineConversationLease lease = snapshot[i];
                    bool shrineAlive = lease.shrine != null && lease.shrine.gameObject.activeInHierarchy;
                    CloseLocalShrineLease(lease, shrineAlive);
                }
            }
            if (localDoctorLeases.Count > 0)
            {
                List<LocalDoctorActionLease> snapshot = new List<LocalDoctorActionLease>(localDoctorLeases);
                for (int i = 0; i < snapshot.Count; i++)
                {
                    LocalDoctorActionLease lease = snapshot[i];
                    bool tentAlive = lease.tent != null && lease.tent.gameObject.activeInHierarchy;
                    bool hasSmashed = lease.isSmash && lease.tent != null && NpcSmashTentHasSmashedField != null
                        && (bool)NpcSmashTentHasSmashedField.GetValue(lease.tent);
                    if (!hasSmashed || !tentAlive)
                        CloseLocalDoctorLease(lease);
                }
            }
        }

        private void CloseLocalShrineLease(LocalShrineConversationLease lease, bool restoreIfEligible)
        {
            if (lease == null || lease.closed) return;
            lease.closed = true;
            localShrineLeases.Remove(lease);
            if (!lease.completed)
            {
                try { if (lease.interactor != null) lease.interactor.ClearInputOverride("shrineConversation"); }
                catch (Exception e) { ReportNpcInteractionError(e); }
                try { if (lease.talkPoint != null) TextBoxManager.ClearTextBox(lease.talkPoint); }
                catch (Exception e) { ReportNpcInteractionError(e); }
                GameUIRoot ui = lease.ui != null ? lease.ui : (GameUIRoot.HasInstance ? GameUIRoot.Instance : null);
                if (lease.capturedBarGen != 0 && ui != null)
                    CloseOwnedConversationBar(ui, lease.capturedBarGen, lease.optionsRoutine);
                if (restoreIfEligible && lease.restoreOnAbort && lease.shrine != null)
                {
                    try
                    {
                        if (lease.useCountField != null)
                        {
                            int count = (int)lease.useCountField.GetValue(lease.shrine);
                            if (count > 0) lease.useCountField.SetValue(lease.shrine, count - 1);
                        }
                        if (lease.parentRoomField != null)
                        {
                            RoomHandler parentRoom = lease.parentRoomField.GetValue(lease.shrine) as RoomHandler;
                            IPlayerInteractable interactable = lease.shrine as IPlayerInteractable;
                            if (parentRoom != null && interactable != null && !parentRoom.IsRegistered(interactable))
                                parentRoom.RegisterInteractable(interactable);
                        }
                    }
                    catch (Exception e) { ReportNpcInteractionError(e); }
                }
            }
        }

        private void CloseLocalDoctorLease(LocalDoctorActionLease lease)
        {
            if (lease == null || lease.closed) return;
            lease.closed = true;
            localDoctorLeases.Remove(lease);
            if (!lease.completed)
            {
                try
                {
                    if (lease.isSmash) CleanupAbortedDoctorSmash(lease.tent, lease.player);
                    else if (lease.player != null) lease.player.usingForcedInput = false;
                }
                catch (Exception e) { ReportNpcInteractionError(e); }
            }
        }

        public static void NpcDoctorSmashSafetyPostfix(
            SmashTentController __instance, PlayerController targetPlayer, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __result == null || !GameManager.HasInstance
                || GameManager.Instance == null || targetPlayer != GameManager.Instance.PrimaryPlayer)
                return;
            __result = ObserveDoctorSmashSafety(plugin, __result, __instance, targetPlayer);
        }

        private static IEnumerator ObserveDoctorSmashSafety(
            EtgMultiplayerPlugin plugin, IEnumerator native, SmashTentController tent, PlayerController player)
        {
            LocalDoctorActionLease lease = new LocalDoctorActionLease { tent = tent, player = player, isSmash = true };
            plugin.localDoctorLeases.Add(lease);
            try
            {
                while (true)
                {
                    if (lease.closed) yield break;
                    bool hasSmashed = tent != null && NpcSmashTentHasSmashedField != null
                        && (bool)NpcSmashTentHasSmashedField.GetValue(tent);
                    bool tentAlive = tent != null && tent.gameObject.activeInHierarchy;
                    bool canUse = ReferenceEquals(Instance, plugin) && plugin.CanUseLocalNpc(player);
                    bool bossBoarding = plugin.localBossBoardingKey != 0;
                    if (NpcCoopRules.ShouldAbortDoctorSmash(
                            plugin.sessionStarted, canUse, bossBoarding, tentAlive, hasSmashed))
                        yield break;
                    if (!native.MoveNext()) break;
                    yield return native.Current;
                }
                lease.completed = true;
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                plugin.CloseLocalDoctorLease(lease);
            }
        }

        private static void CleanupAbortedDoctorSmash(SmashTentController tent, PlayerController player)
        {
            if (player != null)
            {
                player.ClearInputOverride("smash test");
                player.usingForcedInput = false;
            }
            if (tent == null) return;
            tent.IsProcessing = false;
            if (tent.DrSmash != null && tent.DrSmash.spriteAnimator != null && NpcSmashTentHandleEventMethod != null)
            {
                Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> handler =
                    Delegate.CreateDelegate(
                        typeof(Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int>),
                        tent, NpcSmashTentHandleEventMethod, false)
                    as Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int>;
                if (handler != null)
                {
                    tent.DrSmash.spriteAnimator.AnimationEventTriggered =
                        (Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int>)Delegate.Remove(
                            tent.DrSmash.spriteAnimator.AnimationEventTriggered, handler);
                }
            }
            ResetTalkDoerGlobalTransitions(tent.DrGreet);
            ResetTalkDoerGlobalTransitions(tent.DrSmash);
        }

        private static void ResetTalkDoerGlobalTransitions(TalkDoerLite npc)
        {
            if (npc == null) return;
            PlayMakerFSM fsm = npc.GetDungeonFSM();
            if (fsm != null && fsm.Fsm != null) fsm.Fsm.SuppressGlobalTransitions = false;
        }

        public static void NpcDoctorWaitPositionPostfix(
            SmashTentController __instance, PlayerController targetPlayer, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __result == null || !GameManager.HasInstance
                || GameManager.Instance == null || targetPlayer != GameManager.Instance.PrimaryPlayer)
                return;
            __result = ObserveDoctorWaitPosition(plugin, __result, __instance, targetPlayer);
        }

        private static IEnumerator ObserveDoctorWaitPosition(
            EtgMultiplayerPlugin plugin, IEnumerator native, SmashTentController tent, PlayerController player)
        {
            LocalDoctorActionLease lease = new LocalDoctorActionLease { tent = tent, player = player, isSmash = false };
            plugin.localDoctorLeases.Add(lease);
            try
            {
                while (true)
                {
                    if (lease.closed) yield break;
                    bool tentAlive = tent != null && tent.gameObject.activeInHierarchy;
                    bool canUse = ReferenceEquals(Instance, plugin) && plugin.CanUseLocalNpc(player);
                    bool bossBoarding = plugin.localBossBoardingKey != 0;
                    if (NpcCoopRules.ShouldAbortDoctorSmash(
                            plugin.sessionStarted, canUse, bossBoarding, tentAlive, false))
                        yield break;
                    if (!native.MoveNext()) break;
                    yield return native.Current;
                }
                lease.completed = true;
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                plugin.CloseLocalDoctorLease(lease);
            }
        }

        public static bool NpcLocalInteractGatePrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            return NpcCoopRules.ShouldAllowLocalNpcInteract(plugin.sessionStarted, plugin.CanUseLocalNpc(__0));
        }

        public static void NpcSimpleShrineConversationPostfix(
            ShrineController __instance, PlayerController interactor, ref IEnumerator __result)
        {
            WrapShrineConversation(__instance, interactor, __instance == null ? null : __instance.talkPoint,
                NpcShrineUseCountField, NpcShrineParentRoomField, true, ref __result);
        }

        public static void NpcChallengeShrineConversationPostfix(
            ChallengeShrineController __instance, PlayerController interactor, ref IEnumerator __result)
        {
            WrapShrineConversation(__instance, interactor, __instance == null ? null : __instance.talkPoint,
                NpcChallengeShrineUseCountField, NpcChallengeShrineParentRoomField, true, ref __result);
        }

        public static void NpcAdvancedShrineConversationPostfix(
            AdvancedShrineController __instance, PlayerController interactor, ref IEnumerator __result)
        {
            WrapShrineConversation(__instance, interactor, __instance == null ? null : __instance.talkPoint,
                NpcAdvancedShrineUseCountField, null, true, ref __result);
        }

        public static void NpcAdvancedShrineSpentPostfix(
            AdvancedShrineController __instance, PlayerController interactor, ref IEnumerator __result)
        {
            WrapShrineConversation(__instance, interactor, __instance == null ? null : __instance.talkPoint,
                null, null, false, ref __result);
        }

        public static void NpcBeholsterShrineConversationPostfix(
            BeholsterShrineController __instance, PlayerController interactor, ref IEnumerator __result)
        {
            WrapShrineConversation(__instance, interactor, __instance == null ? null : __instance.talkPoint,
                NpcBeholsterShrineUseCountField, null, true, ref __result);
        }

        public static void NpcBeholsterShrineSpentPostfix(
            BeholsterShrineController __instance, PlayerController interactor, ref IEnumerator __result)
        {
            WrapShrineConversation(__instance, interactor, __instance == null ? null : __instance.talkPoint,
                null, null, false, ref __result);
        }

        private static void WrapShrineConversation(
            MonoBehaviour shrine, PlayerController interactor, Transform talkPoint,
            FieldInfo useCountField, FieldInfo parentRoomField, bool restoreOnAbort, ref IEnumerator routine)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || routine == null || !GameManager.HasInstance
                || GameManager.Instance == null || interactor != GameManager.Instance.PrimaryPlayer)
                return;
            routine = ObserveLocalShrineConversation(
                plugin, routine, shrine, interactor, talkPoint, useCountField, parentRoomField, restoreOnAbort);
        }

        private static IEnumerator ObserveLocalShrineConversation(
            EtgMultiplayerPlugin plugin, IEnumerator native, MonoBehaviour shrine, PlayerController interactor,
            Transform talkPoint, FieldInfo useCountField, FieldInfo parentRoomField, bool restoreOnAbort)
        {
            LocalShrineConversationLease lease = new LocalShrineConversationLease
            {
                shrine = shrine,
                interactor = interactor,
                talkPoint = talkPoint,
                useCountField = useCountField,
                parentRoomField = parentRoomField,
                restoreOnAbort = restoreOnAbort
            };
            plugin.localShrineLeases.Add(lease);
            bool restoreEligible = false;
            try
            {
                while (true)
                {
                    if (lease.closed) yield break;
                    bool shrineAlive = shrine != null && shrine.gameObject.activeInHierarchy;
                    bool canUse = ReferenceEquals(Instance, plugin) && plugin.CanUseLocalNpc(interactor);
                    bool bossBoarding = plugin.localBossBoardingKey != 0;
                    if (NpcCoopRules.ShouldAbortShrineConversation(
                            plugin.sessionStarted, canUse, bossBoarding, shrineAlive))
                    {
                        restoreEligible = shrineAlive;
                        yield break;
                    }
                    LocalShrineConversationLease previousLease = activeLocalShrineLease;
                    activeLocalShrineLease = lease;
                    bool running;
                    try { running = native.MoveNext(); }
                    finally { activeLocalShrineLease = previousLease; }
                    if (!running) break;
                    if (lease.capturedBarGen == 0 && GameUIRoot.HasInstance && GameUIRoot.Instance != null
                        && GameUIRoot.Instance.DisplayingConversationBar)
                    {
                        lease.ui = GameUIRoot.Instance;
                        lease.capturedBarGen = plugin.conversationBarGeneration;
                    }
                    yield return native.Current;
                }
                lease.completed = true;
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                plugin.CloseLocalShrineLease(lease, restoreEligible);
            }
        }

        // The coin receiver, pending deliveries and native install flags are scoped to this plugin.
        private sealed class CoinBaselineDelivery
        {
            internal Peer peer;
            internal Guid incarnation, wire;
            internal uint epoch, binding;
            internal CoinBaselineWire.Snapshot snapshot;
            internal int cursor;
            internal float nextAt;
        }

        private readonly CoinBaselineSnapshotStateCore coinBaselineSnapshots = new CoinBaselineSnapshotStateCore();
        private readonly Dictionary<int, CoinBaselineDelivery> coinBaselineDeliveries =
            new Dictionary<int, CoinBaselineDelivery>();
        private CoinBaselineWire.Receiver coinBaselineReceiver = new CoinBaselineWire.Receiver();
        private bool coinSnapshotApplying;
        private uint coinSnapshotRevisionBoundary;

        // A stack-only adapter over this plugin. No snapshot or delivery state lives in the pump.
        internal struct CoinBaselinePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal CoinBaselinePort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal bool PrepareHost()
            {
                owner.TryRolloverHostCoins();
                return owner.currencyState.pendingCoinExpirations.Count == 0 && owner.hosting && owner.sessionStarted;
            }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal const byte GroundedPhase = CoinPhaseGrounded;
            internal bool AtSequenceLimit { get { return owner.coinBaselineSnapshots.AtSequenceLimit; } }
            internal ulong PreparedSequence { get { return owner.coinBaselineSnapshots.PreparedSequence; } }
            internal ulong CommitSequence() { return owner.coinBaselineSnapshots.CommitNextSequence(); }
            internal byte[] BuildPayload() { return owner.BuildCoinBaseline(); }
            internal Peer PeerAt(int slot) { return owner.FindPeerBySlot(slot); }

            internal void ClearDeliveries() { owner.coinBaselineDeliveries.Clear(); }
            internal void RemoveDelivery(int slot) { owner.coinBaselineDeliveries.Remove(slot); }
            internal void QueueRequest(Peer peer, byte[] payload, uint frontier)
            {
                Enqueue(peer.assignedSlot, peer, owner.coinBaselineSnapshots.ForRequest(peer.assignedSlot,
                    owner.wireSessionId, owner.sessionEpoch, peer.incarnationId, peer.originBinding, HostFloor, frontier, payload));
            }
            internal void Enqueue(int slot, Peer peer, CoinBaselineWire.Snapshot snapshot)
            {
                owner.coinBaselineDeliveries[slot] = new CoinBaselineDelivery {
                    peer = peer, incarnation = peer.incarnationId, wire = owner.wireSessionId,
                    epoch = owner.sessionEpoch, binding = peer.originBinding, snapshot = snapshot
                };
            }

            // Keep the selected delivery across the send, just as the original loop did.
            // Neither the dictionary nor the private delivery is exposed.
            internal struct Seat
            {
                private readonly CoinBaselineDelivery delivery;
                internal Seat(EtgMultiplayerPlugin owner, int slot)
                {
                    owner.coinBaselineDeliveries.TryGetValue(slot, out delivery);
                }
                internal bool Exists { get { return delivery != null; } }
                internal bool Matches(CoinBaselinePort port, Peer current)
                {
                    return delivery != null && current != null && delivery.peer == current
                        && delivery.binding == current.originBinding
                        && delivery.incarnation == current.incarnationId && delivery.epoch == port.owner.sessionEpoch
                        && delivery.wire == port.owner.wireSessionId && delivery.snapshot.floor == port.owner.hostFloorCounter;
                }
                internal float NextAt { get { return delivery.nextAt; } }
                internal byte[] Packet(float retryAt)
                {
                    delivery.nextAt = retryAt;
                    return delivery.snapshot.Packet(delivery.cursor);
                }
                internal bool Advance() { return ++delivery.cursor == delivery.snapshot.Count; }
            }

            internal Seat DeliveryAt(int slot) { return new Seat(owner, slot); }
            internal SendResult Send(byte[] packet, Peer peer)
            { return owner.TrySendTo(owner.WrapRunPacket(packet), peer.handle); }

            internal bool ClientStarted { get { return owner.IsClient && owner.sessionStarted; } }
            internal bool HasLocalSeat { get { return owner.mySlot > 0; } }
            internal int LocalFloor { get { return owner.myFloor; } }
            internal CoinBaselineWire.Result Accept(byte[] packet, out byte[] payload)
            {
                ExpireStaleWindow();
                CoinBaselineWire.Result result = owner.coinBaselineReceiver.Accept(packet, owner.wireSessionId, owner.sessionEpoch, owner.myFloor, out payload);
                if (result == CoinBaselineWire.Result.Ignored && owner.coinBaselineSnapshots.RetryFailedInstall(owner, packet, out payload))
                    return CoinBaselineWire.Result.Complete;
                return result;
            }
            private void ExpireStaleWindow()
            {
                if (owner.coinBaselineSnapshots.ExpireStale(owner)) owner.coinBaselineReceiver = new CoinBaselineWire.Receiver();
            }
            internal bool HasCurrentWindow()
            {
                ExpireStaleWindow();
                return owner.coinBaselineSnapshots.HasPending;
            }
            internal bool HasPayload { get { return owner.coinBaselineSnapshots.HasPayload; } }
            internal bool RetryDue(float now) { return owner.coinBaselineSnapshots.RetryDue(now); }
            internal void BeginOrKeep(ulong sequence) { owner.BeginOrKeepCoinBaselineSnapshot(sequence); }
            internal bool MarkNewChunk(byte[] packet) { return owner.coinBaselineSnapshots.MarkNewChunk(packet); }
            internal const float RequestSeconds = CoinBaselineRequestSeconds;
            internal void DeferRetry(float nextRetry)
            {
                owner.coinBaselineSnapshots.DeferPendingRetry(nextRetry);
                owner.currencyState.coinIncomeProgress.DeferBaselineRequest(nextRetry);
            }
            internal void Complete(byte[] payload) { owner.coinBaselineSnapshots.CompletePending(payload); }
            internal void Release() { owner.coinBaselineSnapshots.ReleasePending(); }
            internal void CancelInstallIfAllowed()
            {
                if (owner.recoveryReadiness.GameplayAllowed) owner.recoveryReadiness.CancelInstall("coin-snapshot-pending");
            }
            internal void Request(string reason)
            {
                owner.coinBaselineSnapshots.RequestRetry();
                owner.RequestIncomeBaseline(reason);
            }
            internal void ApplyIfReady()
            {
                if (owner.IncomeApplicationReady(true)) owner.coinBaselineSnapshots.ApplyPending(owner, owner.currencyState);
            }
        }

        private bool TryAdvanceHostCoinCut()
        { return CoinBaselineTransferPump.TryAdvanceHostCoinCut(new CoinBaselinePort(this), currencyState); }
        private void QueueCoinBaseline(Peer peer)
        { CoinBaselineTransferPump.QueueCoinBaseline(new CoinBaselinePort(this), currencyState, peer); }
        private void TickCoinBaselineTransfers(float now)
        { CoinBaselineTransferPump.TickCoinBaselineTransfers(new CoinBaselinePort(this), now); }
        private void TickCoinBaselineRecovery(float now)
        { CoinBaselineTransferPump.TickCoinBaselineRecovery(new CoinBaselinePort(this), currencyState, now); }
        private void HandleCoinBaselineChunk(byte[] packet)
        { CoinBaselineTransferPump.HandleCoinBaselineChunk(new CoinBaselinePort(this), currencyState, packet); }

        internal bool MatchesCoinBaselineSnapshot(CoinBaselineWire.Receiver receiver, Guid wire, uint epoch,
            uint binding, int floor, Guid branch)
        {
            return receiver == coinBaselineReceiver && wire == wireSessionId && epoch == sessionEpoch
                && binding == localOriginBinding && floor == myFloor && branch == IncomeBranch();
        }

        private void BeginOrKeepCoinBaselineSnapshot(ulong sequence)
        {
            if (!coinBaselineSnapshots.IsCurrentSequence(this, sequence))
                coinBaselineSnapshots.Begin(coinBaselineReceiver, wireSessionId, sessionEpoch, myFloor,
                    localOriginBinding, IncomeBranch(), sequence);
        }

        internal void ApplyPendingCoinSnapshot(byte[] payload)
        {
            // Recheck namespace, branch, watermark and terminal evidence at
            // install time; the transfer frontier is not a coin generation.
            coinSnapshotApplying = true;
            coinSnapshotRevisionBoundary = coinBaselineReceiver.Frontier;
            try { HandleCoinBaseline(payload); }
            finally { coinSnapshotApplying = false; }
        }

        private void ResetCoinBaselineTransfers()
        {
            coinBaselineDeliveries.Clear();
            coinBaselineReceiver = new CoinBaselineWire.Receiver();
            coinBaselineSnapshots.ResetSequence();
            coinSnapshotApplying = false;
            coinSnapshotRevisionBoundary = 0;
        }

        private const byte MsgNpcTradeRequest = NpcTradeWire.Request;
        private const byte MsgNpcTradeReply = NpcTradeWire.Reply;
        private readonly NpcTradeInbox npcTradeInbox = new NpcTradeInbox();
        private readonly List<NpcTradeMessageFlow.Outbound> npcTradeOutgoing = new List<NpcTradeMessageFlow.Outbound>();
        private readonly Dictionary<string, float> npcTradeNextSend = new Dictionary<string, float>();
        private Func<byte[], bool, byte[]> npcTradeEquipmentProjection;
        private Func<byte[], bool, byte[]> NpcTradeEquipmentProjection
        {
            get { return npcTradeEquipmentProjection ?? (npcTradeEquipmentProjection = MapNpcTradeEquipment); }
        }

        private byte[] MapNpcTradeEquipment(byte[] bytes, bool toWire)
        {
            byte[] result = TryMapNpcTradeEquipment(bytes, toWire);
            NpcTradeCodec.Require(result != null, "unknown gun in equipment receipt");
            return result;
        }

        private byte[] TryMapNpcTradeEquipment(byte[] bytes, bool toWire)
        { return NpcTradeMessageFlow.TryMapNpcTradeEquipment(new NpcTradeMessagePort(this), bytes, toWire); }

        private bool QueueNpcTradeMessage(NpcTrade trade, NpcTradeCommand command, Guid payment, PeerHandle destination, byte type)
        { return NpcTradeMessageFlow.QueueNpcTradeMessage(new NpcTradeMessagePort(this), trade, command, payment, destination, type); }

        private bool QueueNpcTradeRequest(NpcTrade trade, NpcTradeCommand command, Guid payment)
        { return NpcTradeMessageFlow.QueueNpcTradeRequest(new NpcTradeMessagePort(this), trade, command, payment); }

        private void TickNpcTradeNetwork()
        { NpcTradeMessageFlow.TickNpcTradeNetwork(new NpcTradeMessagePort(this)); }

        private static bool SameNpcRequestPayments(NpcTrade current, NpcTrade request, bool allowOneNew)
        { return NpcTradeMessageFlow.SameNpcRequestPayments(current, request, allowOneNew); }

        private NpcTrade ProcessNpcTradeCommand(NpcTrade request, NpcTradeCommand command, Guid payment,
            Guid participant, int slot)
        { return NpcTradeMessageFlow.ProcessNpcTradeCommand(new NpcTradeMessagePort(this), request, command, payment, participant, slot); }

        private void HandleNpcTradeRequest(byte[] packet, PeerHandle source)
        {
            QueueRecoveryReceive(packet, source);
        }

        private void ProcessReceivedNpcTradeRequest(byte[] packet, PeerHandle source)
        { NpcTradeMessageFlow.ProcessReceivedNpcTradeRequest(new NpcTradeMessagePort(this), packet, source); }

        private void HandleNpcTradeReply(byte[] packet)
        {
            QueueRecoveryReceive(packet, manualPeer);
        }

        private void ProcessReceivedNpcTradeReply(byte[] packet)
        { NpcTradeMessageFlow.ProcessReceivedNpcTradeReply(new NpcTradeMessagePort(this), packet); }

        private bool NpcRemoteInReach(int slot, Vector2 target, float maximum, out Peer remote)
        {
            remote = null;
            if (slot == 0)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                return CanUseLocalNpc(player) && ((Vector2)player.CenterPosition - target).sqrMagnitude <= maximum * maximum;
            }
            PlayerVitals vitals;
            if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos || remote.floor != hostFloorCounter
                || Time.unscaledTime < remote.lastPacketTime || Time.unscaledTime - remote.lastPacketTime > 1.5f
                || !playerVitals.TryGetValue(slot, out vitals) || (vitals.flags & 1) != 0) return false;
            return ((Vector2)remote.netPos + vitals.hitboxOffset - target).sqrMagnitude <= maximum * maximum;
        }

        private bool ValidateNpcReservationNative(NpcTrade request, NpcTradePayment ticket, int slot)
        {
            Component service = ResolveNpcService(request);
            if (service == null) return false;
            TalkDoerLite talk = service.GetComponent<TalkDoerLite>();
            if (talk == null && service is WitchCauldronController)
            {
                TalkDoerLite[] candidates = service.GetComponentsInChildren<TalkDoerLite>();
                if (candidates.Length == 1)
                {
                    talk = candidates[0];
                }
                else
                {
                    for (int i = 0; i < candidates.Length && talk == null; i++)
                    {
                        TalkDoerLite candidate = candidates[i];
                        if (candidate == null) continue;
                        PlayMakerFSM fsm = candidate.GetComponent<PlayMakerFSM>();
                        if (fsm == null || fsm.FsmStates == null) continue;
                        for (int s = 0; s < fsm.FsmStates.Length && talk == null; s++)
                        {
                            HutongGames.PlayMaker.FsmStateAction[] actions = fsm.FsmStates[s].Actions;
                            if (actions == null) continue;
                            for (int a = 0; a < actions.Length; a++)
                                if (actions[a] is HutongGames.PlayMaker.Actions.TossCurrentGunInPot) { talk = candidate; break; }
                        }
                    }
                }
            }
            if (talk == null) return false;
            RecoveryEquipment equipment = DecodeNpcTradeEquipment(ticket.equipment);
            Peer remote;
            float radius = talk.GetOverrideMaxDistance();
            if (radius < 0f) radius = 3f;
            if (!IsFinite(radius) || radius <= 0f || !NpcRemoteInReach(slot, service.transform.position, float.MaxValue, out remote)) return false;
            // Peer poses advertise transform position; native interaction uses the
            // hitbox center on both ends. NpcRemoteInReach already checked this vitals entry.
            Vector2 point = slot == 0 ? GameManager.Instance.PrimaryPlayer.CenterPosition
                : (Vector2)remote.netPos + playerVitals[slot].hitboxOffset;
            // Do not run GetDistanceToPoint's BestActivePlayer/IsInteractable test for a
            // remote participant (or for the local payer already INSIDE the conversation).
            // Those are host-local flags. The native interaction geometry is shared.
            if (!IsFinite(point.x) || !IsFinite(point.y) || !talk.gameObject.activeSelf
                || !(NpcServiceDistance(talk, point) <= radius)) return false;
            if (slot != 0) return remote.remoteGunId == equipment.state.pickupId;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            return ReferenceEquals(talk.TalkingPlayer, player) && ticket.inventoryIndex < player.inventory.AllGuns.Count
                && ReferenceEquals(player.inventory.AllGuns[ticket.inventoryIndex], player.CurrentGun)
                && NpcTradeCodec.Same(ticket.equipment, EncodeNpcTradeEquipment(CaptureRecoveryEquipment(player.CurrentGun)));
        }

        private static float NpcServiceDistance(TalkDoerLite talk, Vector2 point)
        { return NpcTradeMessageFlow.NpcServiceDistance(talk, point); }

        // Stack-only access to the session, native actions and existing per-plugin queues.
        internal struct NpcTradeMessagePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal NpcTradeMessagePort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal NpcTradeJournalManager Journal { get { return owner.npcTradeJournal; } }
            internal CompatPickupWireMap Map { get { return owner.pickupWireMap; } }
            internal Func<byte[], bool, byte[]> EquipmentProjection { get { return owner.NpcTradeEquipmentProjection; } }
            internal List<NpcTradeMessageFlow.Outbound> Outgoing { get { return owner.npcTradeOutgoing; } }
            internal Dictionary<string, float> NextSend { get { return owner.npcTradeNextSend; } }
            internal NpcTradeInbox Inbox { get { return owner.npcTradeInbox; } }

            internal bool Hosting { get { return owner.hosting; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Started { get { return owner.sessionStarted; } }
            internal bool GameplayAllowed { get { return owner.recoveryReadiness.GameplayAllowed; } }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal int LocalFloor { get { return owner.myFloor; } }
            internal uint Epoch { get { return owner.sessionEpoch; } }
            internal uint Binding { get { return owner.currentEnvelopeBinding; } }
            internal Guid Participant { get { return owner.participantId; } }
            internal Guid Host { get { return owner.ParticipantForSlot(0); } }
            internal Guid Branch { get { return owner.CurrentBranchId(); } }
            internal Guid AuthorityBranch { get { return owner.NpcAuthorityBranch(); } }
            internal PeerHandle ManualPeer { get { return owner.manualPeer; } }
            internal bool TryPeer(PeerHandle source, out Peer peer) { return owner.peers.TryGetValue(source, out peer); }
            internal void Send(byte[] packet, PeerHandle destination) { owner.SendRunPacket(packet, destination); }

            // RecoveryEquipment and PickupState stay private. Decode verifies merged ID order.
            internal byte[] ProjectReceipt(byte[] bytes, bool toWire, out byte[] source)
            {
                source = null;
                RecoveryEquipment equipment = DecodeNpcTradeEquipment(bytes);
                PickupState state = equipment.state;
                int id = toWire ? owner.ToWireGunId(state.pickupId) : owner.FromWireGunId(state.pickupId);
                if (id == NoRemoteGun) return null;
                bool changed = id != state.pickupId;
                state.pickupId = id;
                // Decode verified that both merged lists have the same length and order.
                for (int i = 0; i < equipment.mergedGuns.Count; i++)
                {
                    int merged = equipment.mergedGuns[i];
                    id = toWire ? owner.ToWireGunId(merged) : owner.FromWireGunId(merged);
                    if (id == NoRemoteGun) return null;
                    changed |= id != merged;
                    state.mergedGunIds[i] = equipment.mergedGuns[i] = id;
                }
                // Keep private snapshots: neither the caller's journal nor the receive buffer
                // (which takes the local IDs after projection) is an immutable cache key.
                source = (byte[])bytes.Clone();
                return changed ? EncodeNpcTradeEquipment(equipment) : source;
            }

            internal bool PrepareHost() { return owner.EnsureNpcHostTransactions(); }
            internal bool InventoryMismatch { get { return owner.npcTradeHostInventoryMismatch; } }
            internal bool ReserveNative(NpcTrade request, NpcTradePayment ticket, int slot)
            { return owner.ValidateNpcReservationNative(request, ticket, slot); }
            internal bool ServiceExists(NpcTrade request) { return owner.ResolveNpcService(request) != null; }
            internal bool IsGun(byte[] receipt)
            { return PickupObjectDatabase.GetById(DecodeNpcTradeEquipment(receipt).state.pickupId) is Gun; }
            internal int NextPickupId { get { return owner.nextPickupNetId; } }
            internal bool InClaimReach(int slot, Vector2 target)
            {
                Peer remote;
                return owner.NpcRemoteInReach(slot, target, 3f, out remote);
            }
            internal bool Commit(List<NpcTrade> next) { return owner.CommitNpcHostTransactions(next); }
            internal void ObservePickup(int id) { owner.pickupGrantAndIdentity.ObserveTradePickup(id); }
            internal void Report(Exception error) { owner.ReportNpcInteractionError(error); }
            internal void CancelUnentered(Guid operation, Guid payment)
            {
                foreach (NpcTradeAction pending in owner.npcTradeActions.Values)
                    if (pending.operation == operation && pending.payment == payment && !pending.nativeDebitEntered)
                        owner.CancelNpcTradeAction(pending);
            }
            internal void ApplyAdmission(Guid operation, Guid payment, NpcTradeCommand command, NpcTrade merged)
            {
                foreach (NpcTradeAction pending in owner.npcTradeActions.Values)
                    if (pending.operation == operation && pending.payment == payment && !pending.nativeStarted
                        && !pending.rejected && (command == NpcTradeCommand.Reserve || command == NpcTradeCommand.Query))
                        owner.SetNpcTradeAdmission(pending, merged);
            }
            internal void PersistLocal() { owner.PersistLocalNpcTrades(); }
        }
    }
}
