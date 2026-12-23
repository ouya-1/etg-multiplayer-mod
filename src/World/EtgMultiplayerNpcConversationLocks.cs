using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcConversationLock
        {
            public EtgMultiplayerPlugin plugin;
            public TalkDoerLite npc;
            public PlayerController player;
            public GameUIRoot ui;
            public Fsm fsm;
            public object dungeon;
            public uint epoch;
            public int floor;
            public string key;
            public bool closed, reassociated, ownsNativeLock, inputClean, lowerClean, coreClean;
        }

        private sealed class NpcConversationCall
        {
            public NpcConversationLock lease;
            public bool ending;
            public BeginConversation beginAction;
            public EndConversation endAction;
        }

        private sealed class NpcConversationLockWrite
        {
            public NpcConversationLock lease;
            public bool value;
        }

        [ThreadStatic] private static NpcConversationCall npcConversationCall;
        [ThreadStatic] private static NpcConversationLockWrite npcConversationLockWrite;
        partial void TickNpcCoopInteractionLeases(bool reset);
        private sealed class ConversationLockState
        {
            public readonly Dictionary<TalkDoerLite, NpcConversationLock> npcConversationLocks =
                new Dictionary<TalkDoerLite, NpcConversationLock>();
            public readonly List<NpcConversationLock> npcConversationLockSnapshot = new List<NpcConversationLock>();
            public bool tickingNpcConversationLocks;
        }

        private readonly ConversationLockState conversationLockState = new ConversationLockState();
        private static readonly FieldInfo NpcConversationLowerOverride =
            AccessTools.Field(typeof(GameUIRoot), "ForceLowerPanelsInvisibleOverride");
        private static readonly FieldInfo NpcConversationCoreOverride = AccessTools.Field(typeof(GameUIRoot), "CoreUIHidden");
        private static readonly FieldInfo NpcConversationInputOverride = AccessTools.Field(typeof(PlayerController), "m_disableInput");

        partial void InstallNpcConversationLockHooks(Harmony harmony)
        {
            if (NpcConversationLowerOverride == null || NpcConversationCoreOverride == null || NpcConversationInputOverride == null)
                throw new MissingMemberException("NPC conversation UI override fields");
            PatchNpcConversationLock(harmony, AccessTools.Method(typeof(BeginConversation), "OnEnter"), "NpcConversationBeginPrefix");
            PatchNpcConversationLock(harmony, AccessTools.Method(typeof(EndConversation), "OnEnter"), "NpcConversationEndPrefix");
            PatchNpcConversationLock(harmony, AccessTools.Method(typeof(EndConversation), "ForceEndConversation"), "NpcConversationForceEndPrefix");
            harmony.Patch(AccessTools.PropertySetter(typeof(TalkDoerLite), "TalkingPlayer"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcConversationAssociationPrefix"));
            harmony.Patch(AccessTools.PropertySetter(typeof(TalkDoerLite), "HasPlayerLocked"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcConversationNativeLockPrefix"));
        }

        private static void PatchNpcConversationLock(Harmony harmony, MethodInfo target, string prefix)
        {
            if (target == null) throw new MissingMemberException("NPC conversation lock entry");
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), prefix),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcConversationLockTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcConversationLockFinalizer"));
        }

        public static bool NpcConversationBeginPrefix(BeginConversation __instance, bool __runOriginal, out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (!__runOriginal || npcConversationCall != null) return RejectNpcConversationAction(__instance);
            if (plugin == null || !plugin.sessionStarted) return true;
            try
            {
                TalkDoerLite npc = __instance.Owner.GetComponent<TalkDoerLite>();
                if (npc == null || !npc.gameObject.activeInHierarchy || !__instance.Fsm.Active || __instance.Fsm.Finished
                    || !__instance.Active || __instance.Finished || !ReferenceEquals(__instance.Fsm.ActiveState, __instance.State))
                    return RejectNpcConversationAction(__instance);
                PlayerController player = npc.TalkingPlayer;
                bool needsAssociation = player == null;
                if (needsAssociation && GameManager.HasInstance) player = GameManager.Instance.PrimaryPlayer;
                if (!plugin.CanUseLocalNpc(player) || (needsAssociation
                    ? player.TalkPartner != null || player.IsTalking || npc.HasPlayerLocked
                    : !ReferenceEquals(player.TalkPartner, npc) || !player.IsTalking))
                    return RejectNpcConversationAction(__instance);
                GameUIRoot ui = GameUIRoot.Instance;
                if (ui == null) return RejectNpcConversationAction(__instance);
                bool locked = __instance.locked == BeginConversation.LockedConversation.Locked
                    || (__instance.locked == BeginConversation.LockedConversation.Default
                        && __instance.conversationType == BeginConversation.ConversationType.Normal);
                if (!locked) return true;
                NpcConversationLock lease;
                if (plugin.conversationLockState.npcConversationLocks.TryGetValue(npc, out lease) && lease.closed && lease.reassociated
                    && lease.inputClean && lease.lowerClean && lease.coreClean && !npc.HasPlayerLocked)
                    plugin.conversationLockState.npcConversationLocks.Remove(npc);
                if (plugin.conversationLockState.npcConversationLocks.TryGetValue(npc, out lease))
                {
                    if (!ReferenceEquals(__instance.Fsm, lease.fsm)) return RejectNpcConversationAction(__instance);
                    if (!NpcConversationLockCurrent(lease))
                    {
                        plugin.CloseNpcConversationLock(lease);
                        return RejectNpcConversationAction(__instance);
                    }
                }
                else
                {
                    if (npc.HasPlayerLocked) return true;
                    if (plugin.conversationLockState.npcConversationLocks.Count >= 256)
                        throw new InvalidOperationException("NPC conversation lock capacity reached");
                    lease = new NpcConversationLock { plugin = plugin, npc = npc, player = player,
                        ui = ui, fsm = __instance.Fsm, dungeon = GameManager.Instance.Dungeon,
                        epoch = plugin.sessionEpoch, floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter,
                        key = "etgm-npc-conversation-" + Guid.NewGuid().ToString("N") };
                    if (needsAssociation) npc.TalkingPlayer = player;
                    if (!NpcConversationLockCurrent(lease)) return RejectNpcConversationAction(__instance);
                    plugin.conversationLockState.npcConversationLocks.Add(npc, lease);
                }
                npcConversationCall = new NpcConversationCall { lease = lease, beginAction = __instance };
                __state = npcConversationCall;
                return true;
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); return RejectNpcConversationAction(__instance); }
        }

        private static bool RejectNpcConversationAction(FsmStateAction action)
        {
            NpcConversationCall running = npcConversationCall;
            if (action != null && !action.Finished && (running == null
                || (!ReferenceEquals(action, running.beginAction) && !ReferenceEquals(action, running.endAction))))
                action.Finish();
            return false;
        }

        public static bool NpcConversationEndPrefix(EndConversation __instance, bool __runOriginal, out object __state)
        {
            __state = null;
            if (!__runOriginal || npcConversationCall != null) return RejectNpcConversationAction(__instance);
            TalkDoerLite npc = __instance.Owner == null ? null : __instance.Owner.GetComponent<TalkDoerLite>();
            return BeginNpcConversationEnd(npc, __instance, out __state);
        }

        public static bool NpcConversationForceEndPrefix(TalkDoerLite __0, out object __state)
        {
            return BeginNpcConversationEnd(__0, null, out __state);
        }

        private static bool BeginNpcConversationEnd(TalkDoerLite npc, EndConversation action, out object state)
        {
            state = null;
            if (npcConversationCall != null) return RejectNpcConversationAction(action);
            EtgMultiplayerPlugin plugin = Instance;
            NpcConversationLock lease;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (npc == null) return action == null || RejectNpcConversationAction(action);
            if (!plugin.conversationLockState.npcConversationLocks.TryGetValue(npc, out lease)) return true;
            if (!NpcConversationLockCurrent(lease, true) || (action != null && (!ReferenceEquals(action.Fsm, lease.fsm)
                || !action.Active || action.Finished || !ReferenceEquals(action.Fsm.ActiveState, action.State))))
            {
                plugin.CloseNpcConversationLock(lease);
                plugin.ReleaseNpcConversationNativeLock(lease, false);
                return RejectNpcConversationAction(action);
            }
            npcConversationCall = new NpcConversationCall { lease = lease, ending = true, endAction = action };
            state = npcConversationCall;
            return true;
        }

        private static bool NpcConversationLockCurrent(NpcConversationLock lease, bool ending = false)
        {
            return (ending || !lease.closed) && !lease.reassociated && ReferenceEquals(Instance, lease.plugin)
                && lease.plugin.CanUseLocalNpc(lease.player) && lease.epoch == lease.plugin.sessionEpoch
                && lease.floor == (lease.plugin.IsClient ? lease.plugin.myFloor : lease.plugin.hostFloorCounter)
                && ReferenceEquals(lease.dungeon, GameManager.Instance.Dungeon)
                && ReferenceEquals(lease.ui, GameUIRoot.Instance) && lease.npc != null
                && (!lease.npc.HasPlayerLocked || lease.ownsNativeLock)
                && lease.npc.gameObject.activeInHierarchy && lease.fsm.Active && !lease.fsm.Finished
                && ReferenceEquals(lease.npc.TalkingPlayer, lease.player)
                && ReferenceEquals(lease.player.TalkPartner, lease.npc) && lease.player.IsTalking;
        }

        public static bool NpcConversationAssociationPrefix(TalkDoerLite __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcConversationLock lease;
            if (plugin != null && plugin.conversationLockState.npcConversationLocks.TryGetValue(__instance, out lease) && !lease.reassociated)
            {
                PlayerController previous = __instance.TalkingPlayer;
                lease.reassociated = true;
                // The native flag setter refreshes outlines and can reenter; relinquish first.
                if (lease.ownsNativeLock && ReferenceEquals(previous, lease.player))
                    plugin.ReleaseNpcConversationNativeLock(lease, false);
                plugin.CloseNpcConversationLock(lease);
                return ReferenceEquals(__instance.TalkingPlayer, previous);
            }
            return true;
        }

        public static void NpcConversationNativeLockPrefix(TalkDoerLite __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcConversationLock lease;
            if (plugin != null && plugin.conversationLockState.npcConversationLocks.TryGetValue(__instance, out lease))
            {
                NpcConversationLockWrite write = npcConversationLockWrite;
                npcConversationLockWrite = null;
                lease.ownsNativeLock = write != null && ReferenceEquals(write.lease, lease) && write.value;
            }
        }

        public static void SetNpcConversationNativeLock(TalkDoerLite npc, bool value)
        {
            // Only this exact native callsite can acquire the flag; even a same-value external write revokes it.
            NpcConversationCall call = npcConversationCall;
            NpcConversationLockWrite previous = npcConversationLockWrite;
            try
            {
                npcConversationLockWrite = call != null && ReferenceEquals(call.lease.npc, npc)
                    ? new NpcConversationLockWrite { lease = call.lease, value = value && !call.ending } : null;
                npc.HasPlayerLocked = value;
            }
            finally { npcConversationLockWrite = previous; }
        }

        public static string NpcConversationReason()
        {
            return npcConversationCall == null ? "conversation" : npcConversationCall.lease.key;
        }

        public static bool NpcConversationCanContinue()
        {
            return npcConversationCall == null
                || (NpcConversationLockCurrent(npcConversationCall.lease, npcConversationCall.ending)
                    && (npcConversationCall.endAction == null
                        || (npcConversationCall.endAction.Active && !npcConversationCall.endAction.Finished
                            && ReferenceEquals(npcConversationCall.endAction.Fsm.ActiveState, npcConversationCall.endAction.State))));
        }

        public static IEnumerable<CodeInstruction> NpcConversationLockTranspiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator, MethodBase __originalMethod)
        {
            if (__originalMethod.GetMethodBody().ExceptionHandlingClauses.Count != 0)
                throw new InvalidOperationException("NPC conversation locks require unprotected native methods");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int keys = 0, guards = 0, lockSetters = 0;
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction copy = new CodeInstruction(original);
                MethodInfo method = original.operand as MethodInfo;
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && method != null
                    && method.DeclaringType == typeof(TalkDoerLite) && method.Name == "set_HasPlayerLocked")
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetNpcConversationNativeLock");
                    lockSetters++;
                }
                if (copy.opcode == OpCodes.Ldstr && (string)copy.operand == "conversation")
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcConversationReason");
                    keys++;
                }
                body.Add(copy);
                if ((original.opcode != OpCodes.Call && original.opcode != OpCodes.Callvirt) || method == null
                    || method.ReturnType != typeof(void)) continue;
                Type type = method.DeclaringType;
                bool guard = __originalMethod.DeclaringType == typeof(BeginConversation)
                    || (type == typeof(PlayerController) && (method.Name == "SetInputOverride" || method.Name == "ClearInputOverride"))
                    || (type == typeof(GameUIRoot) && (method.Name == "HideCoreUI" || method.Name == "ShowCoreUI" || method.Name == "ToggleLowerPanels"))
                    || (type == typeof(Pixelator) && method.Name == "LerpToLetterbox")
                    || (type == typeof(CameraController) && method.Name == "SetManualControl")
                    || (type == typeof(TextBoxManager) && method.Name == "ClearTextBox")
                    || (type == typeof(PauseMenuController) && method.Name == "ForceRevealMetaCurrencyPanel")
                    || (type == typeof(EndConversation) && method.Name == "ClearAlternativeTalkerFromPrevious");
                if (!guard) continue;
                Label next = generator.DefineLabel();
                body.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcConversationCanContinue")));
                body.Add(new CodeInstruction(OpCodes.Brtrue, next));
                body.Add(new CodeInstruction(OpCodes.Ret));
                CodeInstruction resume = new CodeInstruction(OpCodes.Nop);
                resume.labels.Add(next);
                body.Add(resume);
                guards++;
            }
            if (keys != 3 || guards < 5 || lockSetters != 1)
                throw new InvalidOperationException("NPC conversation lock layout mismatch: " + keys + "/" + guards + "/" + lockSetters);
            return body;
        }

        public static Exception NpcConversationLockFinalizer(object __state, Exception __exception)
        {
            NpcConversationCall call = __state as NpcConversationCall;
            if (call == null) return __exception;
            try
            {
                if (call.ending || __exception != null || !NpcConversationLockCurrent(call.lease))
                    call.lease.plugin.CloseNpcConversationLock(call.lease);
                if (call.ending && __exception == null && call.lease.npc != null && call.lease.npc.TalkingPlayer == null)
                    call.lease.plugin.conversationLockState.npcConversationLocks.Remove(call.lease.npc);
            }
            catch (Exception e) { call.lease.plugin.ReportNpcInteractionError(e); }
            finally { if (ReferenceEquals(npcConversationCall, call)) npcConversationCall = null; }
            if (__exception == null) RejectNpcConversationAction((FsmStateAction)call.beginAction ?? call.endAction);
            return __exception;
        }

        private void CloseNpcConversationLock(NpcConversationLock lease)
        {
            lease.closed = true;
            // Only owned keys are released. Bare native camera/minimap fields have no ownership token.
            if (!lease.inputClean) lease.inputClean = NpcConversationCleanup(delegate {
                if (lease.player != null) ((OverridableBool)NpcConversationInputOverride.GetValue(lease.player)).RemoveOverride(lease.key);
            });
            if (!lease.lowerClean)
            {
                NpcConversationCleanup(delegate {
                    if (GameManager.HasInstance && lease.ui != null && ReferenceEquals(lease.ui, GameUIRoot.Instance))
                        lease.ui.ToggleLowerPanels(true, false, lease.key);
                });
                lease.lowerClean = NpcConversationCleanup(delegate {
                    if (lease.ui != null) ((OverridableBool)NpcConversationLowerOverride.GetValue(lease.ui)).RemoveOverride(lease.key);
                });
            }
            if (!lease.coreClean)
            {
                NpcConversationCleanup(delegate {
                    if (GameManager.HasInstance && lease.ui != null && ReferenceEquals(lease.ui, GameUIRoot.Instance))
                        lease.ui.ShowCoreUI(lease.key);
                });
                lease.coreClean = NpcConversationCleanup(delegate {
                    if (lease.ui != null) ((OverridableBool)NpcConversationCoreOverride.GetValue(lease.ui)).RemoveOverride(lease.key);
                });
            }
        }

        private bool NpcConversationCleanup(Action action)
        {
            try { action(); return true; } catch (Exception e) { ReportNpcInteractionError(e); return false; }
        }

        private static bool NpcConversationLockIrreversiblyEnded(NpcConversationLock lease, bool reset)
        {
            return reset || lease.npc == null || !lease.npc.gameObject.activeInHierarchy
                || lease.fsm == null || !lease.fsm.Active || lease.fsm.Finished;
        }

        private void ReleaseNpcConversationNativeLock(NpcConversationLock lease, bool allowFsmReset)
        {
            if (!lease.ownsNativeLock) return;
            bool aliveNpc = lease.npc != null;
            bool sameAssociation = aliveNpc
                ? ReferenceEquals(lease.npc.TalkingPlayer, lease.player)
                : (lease.player != null && object.ReferenceEquals(lease.player.TalkPartner, lease.npc));
            lease.ownsNativeLock = false;
            if (!sameAssociation) return;
            if (aliveNpc)
            {
                NpcConversationCleanup(delegate {
                    if (lease.player != null) TextBoxManager.ClearTextBox(lease.player.transform);
                });
                NpcConversationCleanup(delegate { lease.npc.HasPlayerLocked = false; });
                NpcConversationCleanup(delegate { lease.npc.IsTalking = false; });
                if (!lease.reassociated)
                {
                    NpcConversationCleanup(delegate {
                        if (ReferenceEquals(lease.npc.TalkingPlayer, lease.player)) lease.npc.TalkingPlayer = null;
                    });
                    NpcConversationCleanup(delegate { lease.npc.CloseTextBox(true); });
                    if (allowFsmReset)
                    {
                        NpcConversationCleanup(delegate {
                            if (lease.fsm != null && lease.fsm.Active
                                && !string.IsNullOrEmpty(lease.fsm.StartState))
                                lease.fsm.SetState(lease.fsm.StartState);
                        });
                    }
                }
            }
            else if (lease.player != null && object.ReferenceEquals(lease.player.TalkPartner, lease.npc))
            {
                NpcConversationCleanup(delegate {
                    TextBoxManager.ClearTextBox(lease.player.transform);
                    lease.player.TalkPartner = null;
                    lease.player.IsTalking = false;
                });
            }
            bool hasOtherOwnedLock = false;
            foreach (NpcConversationLock other in conversationLockState.npcConversationLocks.Values)
            {
                if (!ReferenceEquals(other, lease) && other.ownsNativeLock)
                {
                    hasOtherOwnedLock = true;
                    break;
                }
            }
            bool keepMinimap = hasOtherOwnedLock || clientBossIntro || pastSceneViewAcquired
                || (minigameView != null && minigameView.uiHidden);
            bool keepLetterbox = hasOtherOwnedLock || pastSceneViewAcquired || heroSacrificePlayer != null;
            bool keepCamera = hasOtherOwnedLock || clientBossIntro || bossDeathCamera != null
                || activeDrillTransition != null || pastSceneViewAcquired || coopPastDuelCameraManual
                || (minigameView != null && minigameView.cameraOwned);
            NpcConversationCleanup(delegate {
                if (GameManager.HasInstance
                    && GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.FOYER
                    && GameUIRoot.HasInstance && GameUIRoot.Instance.PauseMenuPanel != null)
                {
                    PauseMenuController pmc = GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>();
                    if (pmc != null) pmc.ForceRevealMetaCurrencyPanel();
                }
            });
            if (!keepMinimap)
            {
                NpcConversationCleanup(delegate {
                    if (Minimap.Instance != null) Minimap.Instance.TemporarilyPreventMinimap = false;
                });
            }
            if (!keepLetterbox)
            {
                NpcConversationCleanup(delegate {
                    if (Pixelator.Instance != null)
                    {
                        Pixelator.Instance.LerpToLetterbox(0.5f, 0.25f);
                        Pixelator.Instance.DoFinalNonFadedLayer = false;
                    }
                });
            }
            if (!keepCamera)
            {
                NpcConversationCleanup(delegate {
                    if (GameManager.HasInstance && !GameManager.Instance.IsPaused
                        && GameManager.Instance.MainCameraController != null)
                        GameManager.Instance.MainCameraController.SetManualControl(false);
                });
            }
        }

        private void TickNpcConversationLocks(bool reset)
        {
            if (conversationLockState.tickingNpcConversationLocks) return;
            conversationLockState.tickingNpcConversationLocks = true;
            try
            {
                bool forceRelease = reset || (IsClient && ClientRecoveryBlocked);
                TickNpcCoopInteractionLeases(forceRelease);
                conversationLockState.npcConversationLockSnapshot.Clear();
                conversationLockState.npcConversationLockSnapshot.AddRange(conversationLockState.npcConversationLocks.Values);
                foreach (NpcConversationLock lease in conversationLockState.npcConversationLockSnapshot)
                {
                    bool irreversible = NpcConversationLockIrreversiblyEnded(lease, forceRelease);
                    bool invalid = forceRelease || !NpcConversationLockCurrent(lease);
                    if (invalid) CloseNpcConversationLock(lease);
                    if (irreversible || invalid) ReleaseNpcConversationNativeLock(lease, true);
                    if ((irreversible || invalid) && !object.ReferenceEquals(lease.npc, null)) conversationLockState.npcConversationLocks.Remove(lease.npc);
                }
            }
            finally { conversationLockState.npcConversationLockSnapshot.Clear(); conversationLockState.tickingNpcConversationLocks = false; }
        }
    }
}
