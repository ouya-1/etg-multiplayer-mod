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
        private sealed class NpcGunAction
        {
            public EtgMultiplayerPlugin plugin;
            public FsmStateAction action;
            public Fsm fsm;
            public FsmState state;
            public object dungeon;
            public uint epoch;
            public int floor;
            public UnityEngine.Object owner;
            public PlayerController player;
            public NpcGunPayment payment;
            public bool invoked, completed, confirmed, closed;
        }

        private sealed class NpcGunActionsTailState
        {
            internal readonly Dictionary<FsmStateAction, NpcGunAction> npcGunActions =
                new Dictionary<FsmStateAction, NpcGunAction>();
            internal readonly List<FsmStateAction> npcGunActionPruneScratch = new List<FsmStateAction>();
            internal readonly List<WeakReference> retiredNpcGunActions = new List<WeakReference>();
            internal bool npcGunActionsReady;
        }

        private readonly NpcGunActionsTailState npcGunActionsTail = new NpcGunActionsTailState();

        [ThreadStatic] private static NpcGunAction npcGunActionCall;

        partial void InstallNpcGunActionHooks(Harmony harmony)
        {
            // GunberMuncherController (MunchCurrentGun) runs per-player locally without cross-player
            // NpcTrade locks; only WitchCauldronController (TossCurrentGunInPot) uses shared trade admission.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(TossCurrentGunInPot), "OnEnter", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunActionEnterPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunActionDebitTranspiler"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(TossCurrentGunInPot), "OnUpdate", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcWitchActionUpdatePrefix"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FsmStateAction), "OnExit", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunActionExitPrefix"));
            npcGunActionsTail.npcGunActionsReady = true;
        }

        public static bool NpcGunActionEnterPrefix(FsmStateAction __instance)
        {
            if (npcGunActionCall != null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            plugin.PruneNpcGunActions();
            plugin.NpcGunActionRetired(__instance, true);
            if (!plugin.sessionStarted) { plugin.npcGunActionsTail.npcGunActions.Remove(__instance); return true; }
            if (!plugin.npcGunActionsTail.npcGunActionsReady || !GameManager.HasInstance) return false;
            bool resuming = false, resumeAllowed = false;
            plugin.ResumeAuthorizedNpcAction(__instance, ref resuming, ref resumeAllowed);
            if (resuming) return resumeAllowed;
            NpcGunAction previous;
            if (plugin.npcGunActionsTail.npcGunActions.TryGetValue(__instance, out previous)) CloseNpcGunAction(previous);
            else if (plugin.npcGunActionsTail.npcGunActions.Count >= 256)
            {
                plugin.ReportNpcInteractionError(new InvalidOperationException("NPC action capacity reached."));
                return false;
            }
            Fsm fsm = __instance.Fsm;
            NpcGunAction entry = new NpcGunAction { plugin = plugin, action = __instance, fsm = fsm,
                state = fsm == null ? null : fsm.ActiveState, dungeon = GameManager.Instance.Dungeon,
                epoch = plugin.sessionEpoch, floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter };
            plugin.npcGunActionsTail.npcGunActions[__instance] = entry;
            bool run = NpcGunActionCurrent(entry);
            if (run) plugin.AdmitAuthorizedNpcAction(entry, ref run);
            return run;
        }

        private static bool NpcGunActionCurrent(NpcGunAction entry)
        {
            EtgMultiplayerPlugin plugin = entry.plugin;
            NpcGunAction current;
            return !entry.closed && Instance == plugin && plugin.sessionStarted && GameManager.HasInstance
                && entry.dungeon != null && ReferenceEquals(entry.dungeon, GameManager.Instance.Dungeon)
                && entry.epoch == plugin.sessionEpoch
                && entry.floor == (plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter)
                && entry.fsm != null && entry.fsm.Active && entry.state != null
                && ReferenceEquals(entry.action.Fsm, entry.fsm)
                && ReferenceEquals(entry.fsm.ActiveState, entry.state)
                && plugin.npcGunActionsTail.npcGunActions.TryGetValue(entry.action, out current) && ReferenceEquals(current, entry);
        }

        public static IEnumerable<CodeInstruction> NpcGunActionDebitTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            bool witch = __originalMethod.DeclaringType == typeof(TossCurrentGunInPot);
            if (!witch && __originalMethod.DeclaringType != typeof(MunchCurrentGun))
                throw new InvalidOperationException("Unexpected NPC action.");
            MethodInfo native = AccessTools.Method(witch ? typeof(WitchCauldronController) : typeof(GunberMuncherController),
                "TossPlayerEquippedGun", new Type[] { typeof(PlayerController) });
            MethodInfo wrapper = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                witch ? "NpcWitchActionDebit" : "NpcMuncherActionDebit");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && Equals(copy.operand, native))
                {
                    CodeInstruction action = new CodeInstruction(OpCodes.Ldarg_0);
                    action.labels.AddRange(copy.labels);
                    copy.labels.Clear();
                    for (int b = copy.blocks.Count - 1; b >= 0; b--)
                        if (copy.blocks[b].blockType != ExceptionBlockType.EndExceptionBlock)
                        {
                            action.blocks.Insert(0, copy.blocks[b]);
                            copy.blocks.RemoveAt(b);
                        }
                    body.Add(action);
                    copy.opcode = OpCodes.Call;
                    copy.operand = wrapper;
                    calls++;
                }
                body.Add(copy);
            }
            if (calls != 1) throw new InvalidOperationException("NPC action requires one native payment call.");
            return body;
        }

        public static void NpcMuncherActionDebit(GunberMuncherController owner, PlayerController player, FsmStateAction action)
        {
            if (Instance == null || (!Instance.sessionStarted && !Instance.npcGunActionsTail.npcGunActions.ContainsKey(action)
                && !Instance.NpcGunActionRetired(action, false)))
            { owner.TossPlayerEquippedGun(player); return; }
            Instance.InvokeNpcGunAction(owner, player, action);
        }

        public static bool NpcWitchActionDebit(WitchCauldronController owner, PlayerController player, FsmStateAction action)
        {
            if (Instance == null || (!Instance.sessionStarted && !Instance.npcGunActionsTail.npcGunActions.ContainsKey(action)
                && !Instance.NpcGunActionRetired(action, false)))
                return owner.TossPlayerEquippedGun(player);
            return Instance.InvokeNpcGunAction(owner, player, action);
        }

        private bool InvokeNpcGunAction(UnityEngine.Object owner, PlayerController player, FsmStateAction action)
        {
            NpcGunAction entry;
            if (npcGunActionCall != null || !npcGunActionsTail.npcGunActions.TryGetValue(action, out entry)
                || entry.invoked || !NpcGunActionCurrent(entry) || !CanUseLocalNpc(player)) return false;
            entry.invoked = true;
            entry.owner = owner;
            entry.player = player;
            bool authorized = true;
            AuthorizeNpcActionDebit(entry, ref authorized);
            if (!authorized) return false;
            npcGunActionCall = entry;
            try
            {
                WitchCauldronController witch = owner as WitchCauldronController;
                bool returned = true;
                if (witch != null) returned = witch.TossPlayerEquippedGun(player);
                else ((GunberMuncherController)owner).TossPlayerEquippedGun(player);
                entry.completed = returned && entry.confirmed && entry.payment != null
                    && NpcGunActionCurrent(entry) && NpcGunPaymentCurrent(entry.payment);
                return entry.completed;
            }
            finally { if (ReferenceEquals(npcGunActionCall, entry)) npcGunActionCall = null; }
        }

        partial void ObserveNpcActionPayment(NpcGunPayment payment, bool confirmed)
        {
            NpcGunAction entry = npcGunActionCall;
            if (entry == null || !ReferenceEquals(entry.plugin, this)
                || !ReferenceEquals(entry.owner, payment.owner) || !ReferenceEquals(entry.player, payment.player)) return;
            bool first = entry.payment == null;
            entry.payment = payment;
            entry.confirmed = first && confirmed;
        }

        public static bool NpcMuncherActionUpdatePrefix(MunchCurrentGun __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            NpcGunAction entry;
            if (!plugin.npcGunActionsTail.npcGunActions.TryGetValue(__instance, out entry))
                return !plugin.sessionStarted && !plugin.NpcGunActionRetired(__instance, false);
            if (!NpcGunActionCurrent(entry)) return false;
            bool waiting = false;
            plugin.WaitForNpcActionAuthority(entry, ref waiting);
            if (waiting) return false;
            // Rejected calls must not borrow a previous contribution's processing/reward flags.
            GunberMuncherController owner = entry.owner as GunberMuncherController;
            bool paid = entry.completed && entry.payment != null && owner != null
                && NpcGunPaymentCurrent(entry.payment);
            if (paid && owner.IsProcessing) return false;
            CloseNpcGunAction(entry);
            entry.fsm.Event(paid && owner.ShouldGiveReward ? __instance.rewardGivenEvent : __instance.noRewardEvent);
            return false;
        }

        public static bool NpcWitchActionUpdatePrefix(TossCurrentGunInPot __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            NpcGunAction entry;
            if (!plugin.npcGunActionsTail.npcGunActions.TryGetValue(__instance, out entry))
                return !plugin.sessionStarted && !plugin.NpcGunActionRetired(__instance, false);
            if (!NpcGunActionCurrent(entry)) return false;
            bool waiting = false;
            plugin.WaitForNpcActionAuthority(entry, ref waiting);
            return !waiting;
        }

        partial void ResumeAuthorizedNpcAction(FsmStateAction action, ref bool resuming, ref bool allowed);
        partial void AdmitAuthorizedNpcAction(NpcGunAction entry, ref bool run);
        partial void AuthorizeNpcActionDebit(NpcGunAction entry, ref bool authorized);
        partial void WaitForNpcActionAuthority(NpcGunAction entry, ref bool waiting);
        partial void AbandonAuthorizedNpcAction(NpcGunAction entry);

        public static void NpcGunActionExitPrefix(FsmStateAction __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcGunAction entry;
            if (plugin == null || !plugin.npcGunActionsTail.npcGunActions.TryGetValue(__instance, out entry)) return;
            plugin.AbandonAuthorizedNpcAction(entry);
            CloseNpcGunAction(entry);
            plugin.npcGunActionsTail.npcGunActions.Remove(__instance);
        }

        private void ResetNpcGunActions()
        {
            foreach (NpcGunAction entry in npcGunActionsTail.npcGunActions.Values) CloseNpcGunAction(entry);
            PruneNpcGunActions();
        }

        private static void CloseNpcGunAction(NpcGunAction entry)
        {
            entry.closed = true;
            entry.dungeon = null;
            entry.owner = null;
            entry.player = null;
            entry.payment = null;
        }

        private bool NpcGunActionRetired(FsmStateAction action, bool forget)
        {
            for (int index = npcGunActionsTail.retiredNpcGunActions.Count - 1; index >= 0; index--)
            {
                object target = npcGunActionsTail.retiredNpcGunActions[index].Target;
                if (target == null) npcGunActionsTail.retiredNpcGunActions.RemoveAt(index);
                else if (ReferenceEquals(target, action))
                {
                    if (forget) npcGunActionsTail.retiredNpcGunActions.RemoveAt(index);
                    return true;
                }
            }
            return false;
        }

        private void PruneNpcGunActions()
        {
            NpcGunActionRetired(null, false);
            npcGunActionsTail.npcGunActionPruneScratch.Clear();
            foreach (KeyValuePair<FsmStateAction, NpcGunAction> pair in npcGunActionsTail.npcGunActions)
            {
                NpcGunAction entry = pair.Value;
                if (!entry.closed && sessionStarted && entry.epoch == sessionEpoch
                    && entry.floor == (IsClient ? myFloor : hostFloorCounter)
                    && GameManager.HasInstance && ReferenceEquals(entry.dungeon, GameManager.Instance.Dungeon)) continue;
                AbandonAuthorizedNpcAction(entry);
                CloseNpcGunAction(entry);
                if (!NpcGunActionRetired(pair.Key, false)) npcGunActionsTail.retiredNpcGunActions.Add(new WeakReference(pair.Key));
                npcGunActionsTail.npcGunActionPruneScratch.Add(pair.Key);
            }
            for (int index = 0; index < npcGunActionsTail.npcGunActionPruneScratch.Count; index++)
                npcGunActionsTail.npcGunActions.Remove(npcGunActionsTail.npcGunActionPruneScratch[index]);
            npcGunActionsTail.npcGunActionPruneScratch.Clear();
        }
    }
}
