using System;
using System.Collections;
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
        private sealed class NpcResponse
        {
            public DialogueBox action;
            public TalkDoerLite npc;
            public PlayerController player;
            public Fsm fsm;
            public FsmState state;
            public object dungeon;
            public GameUIRoot ui;
            public FsmEvent[] events;
            public IEnumerator routine;
            public uint epoch;
            public int floor, response = -1;
            public long generation;
            public string key;
            public bool input, closed, dispatched, finishPending;
        }

        private sealed class NpcResponsesTailState
        {
            internal readonly Dictionary<DialogueBox, NpcResponse> npcResponses = new Dictionary<DialogueBox, NpcResponse>();
            internal long npcResponseId;
            internal readonly List<NpcResponse> npcResponseTickSnapshot = new List<NpcResponse>();
            internal bool tickingNpcResponses;
        }

        private readonly NpcResponsesTailState npcResponsesTail = new NpcResponsesTailState();

        private static readonly FieldInfo NpcResponseTalker = AccessTools.Field(typeof(DialogueBox), "m_talkDoer");
        private static readonly FieldInfo NpcResponseText = AccessTools.Field(typeof(DialogueBox), "m_rawResponses");
        [ThreadStatic] private static NpcResponse openingNpcResponse;

        partial void InstallNpcResponseHooks(Harmony harmony)
        {
            if (NpcResponseTalker == null || NpcResponseText == null)
                throw new MissingMemberException("NPC response fields");
            harmony.Patch(AccessTools.DeclaredMethod(typeof(DialogueBox), "OnUpdate"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcResponseUpdatePrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcResponseTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcResponseUpdateFinalizer"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(DialogueBox), "OnEnter"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcResponseEnterPrefix"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(DialogueBox), "OnExit"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcResponseExitFinalizer"));
        }

        public static IEnumerable<CodeInstruction> NpcResponseTranspiler(IEnumerable<CodeInstruction> original,
            ILGenerator generator, MethodBase __originalMethod)
        {
            if (__originalMethod.GetMethodBody().ExceptionHandlingClauses.Count != 0)
                throw new InvalidOperationException("NPC response requires an unprotected native update.");
            MethodInfo show = AccessTools.DeclaredMethod(typeof(DialogueBox), "ShowResponses");
            MethodInfo read = AccessTools.Method(typeof(GameUIRoot), "GetPlayerConversationResponse");
            MethodInfo clear = AccessTools.Method(typeof(PlayerController), "ClearInputOverride");
            MethodInfo send = AccessTools.Method(typeof(Fsm), "Event", new Type[] { typeof(FsmEvent) });
            MethodInfo finish = AccessTools.Method(typeof(FsmStateAction), "Finish");
            int shows = 0, reads = 0, clears = 0, sends = 0, finishes = 0;
            List<CodeInstruction> body = new List<CodeInstruction>();
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                MethodBase target = copy.operand as MethodBase;
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && target != null)
                {
                    string wrapper = null;
                    bool addAction = false, guard = false;
                    if (SameNpcResponseMethod(target, show)) { wrapper = "TryShowNpcResponses"; shows++; guard = true; }
                    if (SameNpcResponseMethod(target, read)) { wrapper = "ReadNpcResponse"; reads++; addAction = true; }
                    if (SameNpcResponseMethod(target, clear)) { wrapper = "ClearNpcResponseInput"; clears++; addAction = true; guard = true; }
                    if (SameNpcResponseMethod(target, send)) { wrapper = "SendNpcResponse"; sends++; addAction = true; }
                    if (SameNpcResponseMethod(target, finish)) { wrapper = "FinishNpcResponse"; finishes++; }
                    if (wrapper != null)
                    {
                        if (addAction)
                        {
                            CodeInstruction arg = new CodeInstruction(OpCodes.Ldarg_0);
                            arg.labels.AddRange(copy.labels);
                            copy.labels.Clear();
                            body.Add(arg);
                        }
                        copy.opcode = OpCodes.Call;
                        copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), wrapper);
                        body.Add(copy);
                        if (guard)
                        {
                            Label proceed = generator.DefineLabel();
                            body.Add(new CodeInstruction(OpCodes.Brtrue, proceed));
                            body.Add(new CodeInstruction(OpCodes.Ret));
                            CodeInstruction next = new CodeInstruction(OpCodes.Nop);
                            next.labels.Add(proceed);
                            body.Add(next);
                        }
                        continue;
                    }
                }
                body.Add(copy);
            }
            if (shows != 1 || reads != 1 || clears != 1 || sends != 1 || finishes != 2)
                throw new InvalidOperationException("NPC response call sites: " + shows + "/" + reads + "/" + clears + "/" + sends + "/" + finishes);
            return body;
        }

        private static bool SameNpcResponseMethod(MethodBase a, MethodBase b)
        { return b != null && a.Module == b.Module && a.MetadataToken == b.MetadataToken; }

        private bool NpcResponseCurrent(NpcResponse scope)
        {
            return !scope.closed && ReferenceEquals(Instance, this) && CanUseLocalNpc(scope.player)
                && scope.epoch == sessionEpoch && scope.floor == (IsClient ? myFloor : hostFloorCounter)
                && ReferenceEquals(scope.dungeon, GameManager.Instance.Dungeon)
                && scope.npc != null && scope.npc.gameObject.activeInHierarchy
                && ReferenceEquals(scope.npc.TalkingPlayer, scope.player)
                && ReferenceEquals(scope.player.TalkPartner, scope.npc) && scope.player.IsTalking
                && ReferenceEquals(scope.action.Fsm, scope.fsm) && ReferenceEquals(scope.action.State, scope.state)
                && ReferenceEquals(scope.fsm.ActiveState, scope.state)
                && scope.fsm.Active && scope.action.Active && !scope.action.Finished
                && scope.ui != null && GameUIRoot.HasInstance && GameUIRoot.Instance == scope.ui;
        }

        public static bool TryShowNpcResponses(DialogueBox action)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted)
            {
                AccessTools.DeclaredMethod(typeof(DialogueBox), "ShowResponses").Invoke(action, null);
                return true;
            }
            NpcResponse scope;
            if (plugin.npcResponsesTail.npcResponses.TryGetValue(action, out scope)) return !scope.closed && scope.generation != 0;
            if (!plugin.crestConversationHooksReady || !GameUIRoot.HasInstance || openingNpcResponse != null) return false;
            GameUIRoot ui = GameUIRoot.Instance;
            // Busy is a retry, not a response. The native state remains ShowingResponses.
            if (ui.DisplayingConversationBar) return false;
            if (plugin.npcResponsesTail.npcResponses.Count >= 256)
            { plugin.ReportNpcInteractionError(new InvalidOperationException("NPC response capacity")); return false; }
            TalkDoerLite npc = NpcResponseTalker.GetValue(action) as TalkDoerLite;
            string[] texts = NpcResponseText.GetValue(action) as string[];
            scope = new NpcResponse { action = action, npc = npc, player = npc != null ? npc.TalkingPlayer : null,
                fsm = action.Fsm, state = action.State, ui = ui, epoch = plugin.sessionEpoch,
                floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter,
                dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null,
                key = "etgm-npc-response-" + (++plugin.npcResponsesTail.npcResponseId) };
            plugin.npcResponsesTail.npcResponses.Add(action, scope);
            try
            {
                if (scope.fsm == null || scope.state == null || !plugin.NpcResponseCurrent(scope)
                    || texts == null || texts.Length == 0 || action.events == null || action.events.Length != texts.Length)
                { plugin.CloseNpcResponse(scope); return false; }
                scope.events = (FsmEvent[])action.events.Clone();
                if (npc.echo1 != null) npc.echo1.IsDoingForcedSpeech = false;
                if (npc.echo2 != null) npc.echo2.IsDoingForcedSpeech = false;
                scope.input = true;
                scope.player.SetInputOverride(scope.key);
                if (!plugin.NpcResponseCurrent(scope)) { plugin.CloseNpcResponse(scope); return false; }
                openingNpcResponse = scope;
                bool displayed = ui.DisplayPlayerConversationOptions(scope.player, (string[])texts.Clone());
                if (!displayed || scope.generation == 0 || !plugin.NpcResponseCurrent(scope))
                { plugin.CloseNpcResponse(scope); return false; }
                return true;
            }
            catch { plugin.CloseNpcResponse(scope); throw; }
            finally { if (ReferenceEquals(openingNpcResponse, scope)) openingNpcResponse = null; }
        }

        partial void ObserveNpcResponseBarOpening(GameUIRoot ui, long generation)
        {
            NpcResponse scope = openingNpcResponse;
            if (scope != null && ReferenceEquals(scope.ui, ui)) scope.generation = generation;
        }

        partial void ObserveNpcResponseRoutine(GameUIRoot ui, ref IEnumerator routine)
        {
            NpcResponse scope = openingNpcResponse;
            if (scope != null && ReferenceEquals(scope.ui, ui) && scope.generation == conversationBarGeneration)
            {
                routine = new NpcResponseRoutine(this, scope, routine);
                scope.routine = routine;
            }
        }

        private sealed class NpcResponseRoutine : IEnumerator
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly NpcResponse scope;
            private readonly IEnumerator native;
            public NpcResponseRoutine(EtgMultiplayerPlugin plugin, NpcResponse scope, IEnumerator native)
            { this.plugin = plugin; this.scope = scope; this.native = native; }
            public object Current { get { return native.Current; } }
            public void Reset() { throw new NotSupportedException(); }
            public bool MoveNext()
            {
                if (scope.closed) return false;
                try { return native.MoveNext(); }
                catch { plugin.CloseNpcResponse(scope); throw; }
            }
        }

        public static bool ReadNpcResponse(GameUIRoot ui, out int response, DialogueBox action)
        {
            response = -1;
            EtgMultiplayerPlugin plugin = Instance;
            NpcResponse scope;
            if (plugin == null) return ui.GetPlayerConversationResponse(out response);
            if (!plugin.npcResponsesTail.npcResponses.TryGetValue(action, out scope))
                return !plugin.sessionStarted && ui.GetPlayerConversationResponse(out response);
            if (!plugin.NpcResponseCurrent(scope) || scope.generation != plugin.conversationBarGeneration
                || !ReferenceEquals(scope.ui, ui)) { plugin.CloseNpcResponse(scope); return false; }
            if (!ui.GetPlayerConversationResponse(out response)) return false;
            if (response < 0 || response >= scope.events.Length || action.events == null
                || action.events.Length != scope.events.Length
                || !ReferenceEquals(action.events[response], scope.events[response]))
            { plugin.CloseNpcResponse(scope); return false; }
            scope.response = response;
            return true;
        }

        public static bool ClearNpcResponseInput(PlayerController player, string reason, DialogueBox action)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcResponse scope;
            if (plugin != null && plugin.npcResponsesTail.npcResponses.TryGetValue(action, out scope))
            {
                if (scope.input)
                { scope.input = false; scope.player.ClearInputOverride(scope.key); }
                if (!plugin.NpcResponseCurrent(scope) || scope.generation != plugin.conversationBarGeneration)
                { plugin.CloseNpcResponse(scope); return false; }
                return true;
            }
            if (plugin == null || !plugin.sessionStarted) { player.ClearInputOverride(reason); return true; }
            return false;
        }

        public static void FinishNpcResponse(FsmStateAction action)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcResponse scope;
            DialogueBox dialogue = action as DialogueBox;
            if (plugin != null && dialogue != null && plugin.npcResponsesTail.npcResponses.TryGetValue(dialogue, out scope))
            {
                // Native Finish marks the action finished before animation callbacks.
                // Defer that state change until the selected event is still current.
                scope.finishPending = true;
                return;
            }
            action.Finish();
        }

        public static void SendNpcResponse(Fsm fsm, FsmEvent value, DialogueBox action)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcResponse scope;
            if (plugin == null) { fsm.Event(value); return; }
            if (!plugin.npcResponsesTail.npcResponses.TryGetValue(action, out scope))
            { if (!plugin.sessionStarted) fsm.Event(value); return; }
            try
            {
                // Clearing input/text and native animation callbacks run before Event.
                if (scope.dispatched || !scope.finishPending || !plugin.NpcResponseCurrent(scope)
                    || scope.generation != plugin.conversationBarGeneration || !ReferenceEquals(fsm, scope.fsm)
                    || scope.response < 0 || !ReferenceEquals(value, scope.events[scope.response])) return;
                scope.dispatched = true;
                action.Finish();
                fsm.Event(value);
            }
            finally { plugin.CloseNpcResponse(scope); }
        }

        public static bool NpcResponseUpdatePrefix(DialogueBox __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcResponse scope;
            if (plugin == null || !plugin.npcResponsesTail.npcResponses.TryGetValue(__instance, out scope)) return true;
            if (plugin.NpcResponseCurrent(scope) && scope.generation == plugin.conversationBarGeneration) return true;
            plugin.CloseNpcResponse(scope);
            return false;
        }

        public static Exception NpcResponseUpdateFinalizer(DialogueBox __instance, Exception __exception)
        {
            if (__exception != null) NpcResponseExitFinalizer(__instance, __exception);
            return __exception;
        }

        public static void NpcResponseEnterPrefix(DialogueBox __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcResponse scope;
            if (plugin != null && plugin.npcResponsesTail.npcResponses.TryGetValue(__instance, out scope))
            { plugin.CloseNpcResponse(scope); plugin.npcResponsesTail.npcResponses.Remove(__instance); }
        }

        public static Exception NpcResponseExitFinalizer(DialogueBox __instance, Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcResponse scope;
            if (plugin != null && plugin.npcResponsesTail.npcResponses.TryGetValue(__instance, out scope)) plugin.CloseNpcResponse(scope);
            return __exception;
        }

        private void CloseNpcResponse(NpcResponse scope)
        {
            if (scope.closed) return;
            scope.closed = true;
            if (scope.input)
            {
                scope.input = false;
                CrestCleanup(delegate { if (scope.player != null) scope.player.ClearInputOverride(scope.key); });
            }
            CloseOwnedConversationBar(scope.ui, scope.generation, scope.routine);
        }

        private void TickNpcResponses(bool closeAll)
        {
            // Keep closed actions quarantined until their next native OnEnter. No
            // Finish/Event/ForceEnd is synthesized after an unknown paid outcome.
            if (npcResponsesTail.tickingNpcResponses || npcResponsesTail.npcResponses.Count == 0) return;
            npcResponsesTail.tickingNpcResponses = true;
            try
            {
                npcResponsesTail.npcResponseTickSnapshot.AddRange(npcResponsesTail.npcResponses.Values);
                foreach (NpcResponse scope in npcResponsesTail.npcResponseTickSnapshot)
                {
                    if (closeAll || !NpcResponseCurrent(scope) || scope.generation != conversationBarGeneration)
                        CloseNpcResponse(scope);
                    NpcResponse current;
                    if (scope.npc == null && npcResponsesTail.npcResponses.TryGetValue(scope.action, out current)
                        && ReferenceEquals(current, scope)) npcResponsesTail.npcResponses.Remove(scope.action);
                }
            }
            finally { npcResponsesTail.npcResponseTickSnapshot.Clear(); npcResponsesTail.tickingNpcResponses = false; }
        }
    }
}
