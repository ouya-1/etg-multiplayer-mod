using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcTalkAdmission
        {
            public EtgMultiplayerPlugin plugin;
            public TalkDoerLite npc;
            public PlayerController player;
            public object dungeon;
            public uint epoch;
            public int floor;
            public bool wasAssociated, associated, setting, invalidated, dispatched;
        }

        [ThreadStatic] private static NpcTalkAdmission npcTalkAdmission;
        [ThreadStatic] private static bool releasingPreviousTalkPartner;
        private bool npcTalkAdmissionReady;

        partial void LogNpcTalkAdmissionRejection(TalkDoerLite npc, PlayerController player, string reason);
        partial void LogNpcTalkAdmissionRecovery(TalkDoerLite target, TalkDoerLite stalePartner, string reason);

        partial void InstallNpcTalkAdmissionHooks(Harmony harmony)
        {
            MethodInfo interact = AccessTools.DeclaredMethod(typeof(TalkDoerLite), "Interact",
                new Type[] { typeof(PlayerController) });
            if (interact == null) throw new MissingMemberException("TalkDoerLite.Interact");
            MethodInfo onDisable = AccessTools.DeclaredMethod(typeof(TalkDoerLite), "OnDisable");
            if (onDisable == null) throw new MissingMemberException("TalkDoerLite.OnDisable");
            harmony.Patch(interact,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkAdmissionPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkAdmissionTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkAdmissionFinalizer"));
            harmony.Patch(onDisable,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkOnDisablePostfix"));
            harmony.Patch(AccessTools.PropertySetter(typeof(TalkDoerLite), "TalkingPlayer"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkAssociationPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "SendPlaymakerEvent", new Type[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcTalkEventPrefix"));
            npcTalkAdmissionReady = true;
        }

        public static void NpcTalkOnDisablePostfix(TalkDoerLite __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __instance.HasPlayerLocked) return;
            try
            {
                PlayerController talking = __instance.TalkingPlayer;
                if (talking == null) return;
                if (ReferenceEquals(talking.TalkPartner, __instance))
                {
                    __instance.TalkingPlayer = null;
                    plugin.LogNpcTalkAdmissionRecovery(null, __instance, "on-disable-unlocked");
                }
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
        }

        private static void ReleaseStaleTalkPartner(EtgMultiplayerPlugin plugin, TalkDoerLite target, PlayerController player)
        {
            if (player == null) return;
            TalkDoerLite partner = player.TalkPartner;
            if (object.ReferenceEquals(partner, null))
            {
                if (player.IsTalking)
                {
                    player.IsTalking = false;
                    plugin.LogNpcTalkAdmissionRecovery(target, null, "orphan-talking-flag");
                }
                return;
            }
            if (!(bool)partner)
            {
                player.TalkPartner = null;
                player.IsTalking = false;
                plugin.LogNpcTalkAdmissionRecovery(target, partner, "destroyed-partner");
                return;
            }
            if (ReferenceEquals(partner, target) || partner.HasPlayerLocked) return;
            bool inactive = partner.gameObject == null || !partner.gameObject.activeInHierarchy;
            bool samePlayerUnlocked = ReferenceEquals(partner.TalkingPlayer, player);
            bool nonConversation = samePlayerUnlocked && partner.State != TalkDoerLite.TalkingState.Conversation;
            if (!inactive && !nonConversation) return;
            string reason = inactive ? "inactive-partner"
                : partner.State == TalkDoerLite.TalkingState.Passive ? "passive-partner" : "idle-partner";
            if (ReferenceEquals(partner.TalkingPlayer, player)) partner.TalkingPlayer = null;
            if (ReferenceEquals(player.TalkPartner, partner))
            {
                player.TalkPartner = null;
                player.IsTalking = false;
            }
            plugin.LogNpcTalkAdmissionRecovery(target, partner, reason);
        }

        public static bool NpcTalkAdmissionPrefix(TalkDoerLite __instance, PlayerController __0, out object __state)
        {
            __state = null;
            if (npcTalkAdmission != null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            try
            {
                if (!plugin.npcTalkAdmissionReady)
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "hooks-not-ready");
                    return false;
                }
                if (!plugin.CanUseLocalNpc(__0) || __instance == null)
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0,
                        __instance == null ? "null-npc" : "local-npc-denied");
                    return false;
                }
                ReleaseStaleTalkPartner(plugin, __instance, __0);
                if (__instance.TalkingPlayer != null && !ReferenceEquals(__instance.TalkingPlayer, __0))
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "npc-busy-other-player");
                    return false;
                }
                if (__0.TalkPartner != null && !ReferenceEquals(__0.TalkPartner, __instance))
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "player-has-active-partner");
                    return false;
                }
                if (__0.IsTalking && __0.TalkPartner == null)
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "player-talking-no-partner");
                    return false;
                }
                NpcTalkAdmission entry = new NpcTalkAdmission { plugin = plugin, npc = __instance, player = __0,
                    dungeon = GameManager.Instance.Dungeon, epoch = plugin.sessionEpoch,
                    floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter,
                    wasAssociated = ReferenceEquals(__instance.TalkingPlayer, __0) };
                if (!NpcTalkAdmissionCurrent(entry))
                {
                    plugin.LogNpcTalkAdmissionRejection(__instance, __0, "admission-not-current");
                    return false;
                }
                npcTalkAdmission = entry;
                __state = entry;
                return true;
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); return false; }
        }

        private static bool NpcTalkAdmissionCurrent(NpcTalkAdmission entry)
        {
            return !entry.invalidated && ReferenceEquals(Instance, entry.plugin) && entry.plugin.CanUseLocalNpc(entry.player)
                && entry.epoch == entry.plugin.sessionEpoch
                && entry.floor == (entry.plugin.IsClient ? entry.plugin.myFloor : entry.plugin.hostFloorCounter)
                && ReferenceEquals(entry.dungeon, GameManager.Instance.Dungeon)
                && entry.npc != null && entry.npc.gameObject.activeInHierarchy
                && entry.npc.IsInteractable && !entry.npc.ForceNonInteractable && !entry.npc.PreventInteraction;
        }

        public static IEnumerable<CodeInstruction> NpcTalkAdmissionTranspiler(IEnumerable<CodeInstruction> original,
            ILGenerator generator, MethodBase __originalMethod)
        {
            if (__originalMethod.GetMethodBody().ExceptionHandlingClauses.Count != 0)
                throw new InvalidOperationException("NPC talk admission requires an unprotected native entry.");
            MethodInfo send = AccessTools.Method(typeof(TalkDoerLite), "SendPlaymakerEvent", new Type[] { typeof(string) });
            MethodInfo setter = AccessTools.PropertySetter(typeof(TalkDoerLite), "TalkingPlayer");
            if (send == null) throw new MissingMemberException("TalkDoerLite.SendPlaymakerEvent");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0, assignments = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                MethodBase target = copy.operand as MethodBase;
                bool isCall = copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt;
                bool isSetter = isCall && target != null && target.Module == setter.Module
                    && target.MetadataToken == setter.MetadataToken;
                if (isCall && target != null && target.Module == send.Module && target.MetadataToken == send.MetadataToken)
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcTalkAdmittedEvent");
                    calls++;
                }
                else if (isSetter)
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcTalkAssociate");
                    assignments++;
                }
                body.Add(copy);
                if (isSetter)
                {
                    Label proceed = generator.DefineLabel();
                    body.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    body.Add(new CodeInstruction(OpCodes.Ldarg_1));
                    body.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcTalkCanContinue")));
                    body.Add(new CodeInstruction(OpCodes.Brtrue, proceed));
                    body.Add(new CodeInstruction(OpCodes.Ret));
                    CodeInstruction next = new CodeInstruction(OpCodes.Nop);
                    next.labels.Add(proceed);
                    body.Add(next);
                }
            }
            if (calls != 1 || assignments != 1)
                throw new InvalidOperationException("NPC talk admission requires one native association and event call: "
                    + assignments + "/" + calls + ".");
            return body;
        }

        public static bool NpcTalkCanContinue(TalkDoerLite npc, PlayerController player)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry == null) return Instance == null || !Instance.sessionStarted;
            return ReferenceEquals(entry.npc, npc) && ReferenceEquals(entry.player, player)
                && NpcTalkAdmissionCurrent(entry) && ReferenceEquals(npc.TalkingPlayer, player)
                && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking;
        }

        public static void NpcTalkAssociate(TalkDoerLite npc, PlayerController player)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry == null) { npc.TalkingPlayer = player; return; }
            if (!ReferenceEquals(entry.npc, npc) || !ReferenceEquals(entry.player, player)
                || !NpcTalkAdmissionCurrent(entry)) return;
            entry.setting = true;
            entry.associated = true;
            try { npc.TalkingPlayer = player; }
            finally { entry.setting = false; }
        }

        public static void NpcTalkAssociationPrefix(TalkDoerLite __instance, PlayerController __0)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry == null && !releasingPreviousTalkPartner && __0 != null)
            {
                EtgMultiplayerPlugin plugin = Instance;
                TalkDoerLite previous = __0.TalkPartner;
                if (plugin != null && plugin.sessionStarted && !object.ReferenceEquals(previous, null)
                    && (bool)previous && !ReferenceEquals(previous, __instance)
                    && !previous.HasPlayerLocked && ReferenceEquals(previous.TalkingPlayer, __0))
                {
                    releasingPreviousTalkPartner = true;
                    try
                    {
                        previous.TalkingPlayer = null;
                        plugin.LogNpcTalkAdmissionRecovery(__instance, previous, "direct-reassociate-previous");
                    }
                    finally { releasingPreviousTalkPartner = false; }
                }
            }
            if (entry == null || entry.setting) return;
            if (ReferenceEquals(entry.npc, __instance) || ReferenceEquals(entry.player, __0))
            {
                entry.invalidated = true;
                entry.associated = false;
            }
        }

        public static void NpcTalkEventPrefix(BraveBehaviour __instance)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry != null && ReferenceEquals(entry.npc, __instance)) entry.dispatched = true;
        }

        public static void NpcTalkAdmittedEvent(TalkDoerLite npc, string eventName)
        {
            NpcTalkAdmission entry = npcTalkAdmission;
            if (entry == null)
            {
                if (Instance == null || !Instance.sessionStarted) npc.SendPlaymakerEvent(eventName);
                return;
            }
            if (entry.dispatched || !ReferenceEquals(entry.npc, npc) || eventName != "playerInteract"
                || !NpcTalkAdmissionCurrent(entry) || !ReferenceEquals(npc.TalkingPlayer, entry.player)
                || !ReferenceEquals(entry.player.TalkPartner, npc) || !entry.player.IsTalking) return;
            // The event may synchronously enter native payment/input code before it throws.
            entry.dispatched = true;
            npc.SendPlaymakerEvent(eventName);
        }

        public static Exception NpcTalkAdmissionFinalizer(object __state, Exception __exception)
        {
            NpcTalkAdmission entry = __state as NpcTalkAdmission;
            if (entry == null) return __exception;
            try
            {
                // Only undo the new association before ANY FSM event. Never force-end a later conversation.
                if (!entry.dispatched && entry.associated && !entry.wasAssociated && entry.npc != null && entry.player != null
                    && ReferenceEquals(entry.npc.TalkingPlayer, entry.player)
                    && ReferenceEquals(entry.player.TalkPartner, entry.npc))
                    entry.npc.TalkingPlayer = null;
            }
            catch (Exception e) { entry.plugin.ReportNpcInteractionError(e); }
            finally { if (ReferenceEquals(npcTalkAdmission, entry)) npcTalkAdmission = null; }
            return __exception;
        }
    }
}
