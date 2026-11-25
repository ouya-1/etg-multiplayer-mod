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
                    camera.OverrideZoomScale = 1f;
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
            bool completed = false;
            try
            {
                while (true)
                {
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
                completed = true;
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                if (!completed) CleanupAbortedDoctorSmash(tent, player);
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
            bool completed = false;
            try
            {
                while (true)
                {
                    bool tentAlive = tent != null && tent.gameObject.activeInHierarchy;
                    bool canUse = ReferenceEquals(Instance, plugin) && plugin.CanUseLocalNpc(player);
                    bool bossBoarding = plugin.localBossBoardingKey != 0;
                    if (NpcCoopRules.ShouldAbortDoctorSmash(
                            plugin.sessionStarted, canUse, bossBoarding, tentAlive, false))
                        yield break;
                    if (!native.MoveNext()) break;
                    yield return native.Current;
                }
                completed = true;
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                if (!completed && player != null) player.usingForcedInput = false;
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
            long capturedBarGen = 0;
            bool exitedNormally = false;
            bool abortedForRule = false;
            try
            {
                while (true)
                {
                    bool shrineAlive = shrine != null && shrine.gameObject.activeInHierarchy;
                    bool canUse = ReferenceEquals(Instance, plugin) && plugin.CanUseLocalNpc(interactor);
                    bool bossBoarding = plugin.localBossBoardingKey != 0;
                    if (NpcCoopRules.ShouldAbortShrineConversation(
                            plugin.sessionStarted, canUse, bossBoarding, shrineAlive))
                    {
                        abortedForRule = true;
                        break;
                    }
                    if (!native.MoveNext())
                    {
                        exitedNormally = true;
                        break;
                    }
                    if (capturedBarGen == 0 && GameUIRoot.HasInstance && GameUIRoot.Instance != null
                        && GameUIRoot.Instance.DisplayingConversationBar)
                    {
                        capturedBarGen = plugin.conversationBarGeneration;
                    }
                    yield return native.Current;
                }
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                if (!exitedNormally)
                {
                    if (interactor != null) interactor.ClearInputOverride("shrineConversation");
                    if (talkPoint != null) TextBoxManager.ClearTextBox(talkPoint);
                    if (capturedBarGen != 0 && GameUIRoot.HasInstance && GameUIRoot.Instance != null)
                        plugin.CloseOwnedConversationBar(GameUIRoot.Instance, capturedBarGen, null);
                    if (restoreOnAbort && abortedForRule && shrine != null)
                    {
                        if (useCountField != null)
                        {
                            int count = (int)useCountField.GetValue(shrine);
                            if (count > 0) useCountField.SetValue(shrine, count - 1);
                        }
                        if (parentRoomField != null)
                        {
                            RoomHandler parentRoom = parentRoomField.GetValue(shrine) as RoomHandler;
                            IPlayerInteractable interactable = shrine as IPlayerInteractable;
                            if (parentRoom != null && interactable != null && !parentRoom.IsRegistered(interactable))
                                parentRoom.RegisterInteractable(interactable);
                        }
                    }
                }
            }
        }
    }
}
