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
            public EndConversation endAction;
        }

        private sealed class NpcConversationLockWrite
        {
            public NpcConversationLock lease;
            public bool value;
        }

        [ThreadStatic] private static NpcConversationCall npcConversationCall;
        [ThreadStatic] private static NpcConversationLockWrite npcConversationLockWrite;
        private readonly Dictionary<TalkDoerLite, NpcConversationLock> npcConversationLocks =
            new Dictionary<TalkDoerLite, NpcConversationLock>();
        private readonly List<NpcConversationLock> npcConversationLockSnapshot = new List<NpcConversationLock>();
        private bool tickingNpcConversationLocks;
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
            if (!__runOriginal) return false;
            if (npcConversationCall != null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            try
            {
                TalkDoerLite npc = __instance.Owner.GetComponent<TalkDoerLite>();
                PlayerController player = npc == null ? null : npc.TalkingPlayer;
                // Preserve native passive/explicitly unlocked conversations, without adopting their locks.
                bool locked = __instance.locked == BeginConversation.LockedConversation.Locked
                    || (__instance.locked == BeginConversation.LockedConversation.Default
                        && __instance.conversationType == BeginConversation.ConversationType.Normal);
                if (!locked) return true;
                if (player == null && GameManager.HasInstance) player = GameManager.Instance.PrimaryPlayer;
                if (!plugin.CanUseLocalNpc(player) || npc == null || !npc.gameObject.activeInHierarchy
                    || !__instance.Fsm.Active || !ReferenceEquals(__instance.Fsm.ActiveState, __instance.State)) return false;
                if (npc.TalkingPlayer == null)
                {
                    if (player.TalkPartner != null || player.IsTalking || npc.HasPlayerLocked) return false;
                    npc.TalkingPlayer = player;
                }
                if (!ReferenceEquals(npc.TalkingPlayer, player)
                    || !ReferenceEquals(player.TalkPartner, npc) || !player.IsTalking) return false;
                NpcConversationLock lease;
                if (plugin.npcConversationLocks.TryGetValue(npc, out lease) && lease.closed && lease.reassociated
                    && lease.inputClean && lease.lowerClean && lease.coreClean && !npc.HasPlayerLocked)
                    plugin.npcConversationLocks.Remove(npc);
                if (plugin.npcConversationLocks.TryGetValue(npc, out lease))
                {
                    if (!NpcConversationLockCurrent(lease)) { plugin.CloseNpcConversationLock(lease); return false; }
                }
                else
                {
                    if (npc.HasPlayerLocked) return true;
                    if (plugin.npcConversationLocks.Count >= 256)
                        throw new InvalidOperationException("NPC conversation lock capacity reached");
                    lease = new NpcConversationLock { plugin = plugin, npc = npc, player = player,
                        ui = GameUIRoot.Instance, fsm = __instance.Fsm, dungeon = GameManager.Instance.Dungeon,
                        epoch = plugin.sessionEpoch, floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter,
                        key = "etgm-npc-conversation-" + Guid.NewGuid().ToString("N") };
                    if (lease.ui == null) return false;
                    plugin.npcConversationLocks.Add(npc, lease);
                }
                npcConversationCall = new NpcConversationCall { lease = lease };
                __state = npcConversationCall;
                return true;
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); return false; }
        }

        public static bool NpcConversationEndPrefix(EndConversation __instance, out object __state)
        {
            return BeginNpcConversationEnd(__instance.Owner.GetComponent<TalkDoerLite>(), __instance, out __state);
        }

        public static bool NpcConversationForceEndPrefix(TalkDoerLite __0, out object __state)
        {
            return BeginNpcConversationEnd(__0, null, out __state);
        }

        private static bool BeginNpcConversationEnd(TalkDoerLite npc, EndConversation action, out object state)
        {
            state = null;
            if (npcConversationCall != null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            NpcConversationLock lease;
            if (plugin == null || npc == null || !plugin.npcConversationLocks.TryGetValue(npc, out lease)) return true;
            if (!NpcConversationLockCurrent(lease, true) || (action != null && (!ReferenceEquals(action.Fsm, lease.fsm)
                || !action.Active || action.Finished || !ReferenceEquals(action.Fsm.ActiveState, action.State))))
            {
                plugin.CloseNpcConversationLock(lease);
                return false;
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
            if (plugin != null && plugin.npcConversationLocks.TryGetValue(__instance, out lease) && !lease.reassociated)
            {
                PlayerController previous = __instance.TalkingPlayer;
                lease.reassociated = true;
                // The native flag setter refreshes outlines and can reenter; relinquish first.
                if (lease.ownsNativeLock && ReferenceEquals(previous, lease.player))
                    plugin.NpcConversationCleanup(delegate { __instance.HasPlayerLocked = false; });
                plugin.CloseNpcConversationLock(lease);
                return ReferenceEquals(__instance.TalkingPlayer, previous);
            }
            return true;
        }

        public static void NpcConversationNativeLockPrefix(TalkDoerLite __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcConversationLock lease;
            if (plugin != null && plugin.npcConversationLocks.TryGetValue(__instance, out lease))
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
                    call.lease.plugin.npcConversationLocks.Remove(call.lease.npc);
            }
            catch (Exception e) { call.lease.plugin.ReportNpcInteractionError(e); }
            finally { if (ReferenceEquals(npcConversationCall, call)) npcConversationCall = null; }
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

        private void TickNpcConversationLocks(bool reset)
        {
            if (tickingNpcConversationLocks) return;
            tickingNpcConversationLocks = true;
            try
            {
                npcConversationLockSnapshot.Clear();
                npcConversationLockSnapshot.AddRange(npcConversationLocks.Values);
                foreach (NpcConversationLock lease in npcConversationLockSnapshot)
                {
                    if (reset || !NpcConversationLockCurrent(lease)) CloseNpcConversationLock(lease);
                    if (reset || lease.npc == null) npcConversationLocks.Remove(lease.npc);
                }
            }
            finally { npcConversationLockSnapshot.Clear(); tickingNpcConversationLocks = false; }
        }
    }
}
