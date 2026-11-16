using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace UnityEngine { public static class Mathf { public static float Max(float a, float b) { return Math.Max(a, b); } } }
namespace HutongGames.PlayMaker
{
    public class FsmBool { public bool Value { get; set; } }
    public class FsmFloat { public float Value; }
    public class FsmEvent { public string Name; }
    public class FsmString { public string Value; }
    public class FsmState
    {
        public string Name;
        public List<FsmStateAction> finishedActions = new List<FsmStateAction>();
        public FsmStateAction[] actions = new FsmStateAction[0];
        public int actionIndex;
    }
    public class Fsm
    {
        public string Name;
        public bool Active = true;
        public FsmState ActiveState;
        public List<FsmEvent> events = new List<FsmEvent>();
        public List<string> trace = new List<string>();
        public Action onEvent;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Event(FsmEvent value)
        {
            trace.Add(value == null ? "Event(null)" : "Event(" + value.Name + ")");
            if (value == null) return;
            events.Add(value);
            if (onEvent != null) onEvent();
        }
        public void UpdateSequence()
        {
            FsmState state = ActiveState;
            if (state.actionIndex >= state.actions.Length) return;
            FsmStateAction current = state.actions[state.actionIndex];
            current.OnUpdate();
            if (ReferenceEquals(ActiveState, state) && current.Finished)
            {
                state.actionIndex++;
                if (state.actionIndex < state.actions.Length) state.actions[state.actionIndex].OnEnter();
            }
        }
    }
    public class FsmStateAction
    {
        public GameObject Owner;
        public Fsm Fsm;
        public FsmState State;
        public bool Active = true, Finished;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Finish()
        {
            Fsm.trace.Add("Finish");
            Active = false; Finished = true; State.finishedActions.Add(this);
        }
        public virtual void OnEnter() { }
        public virtual void OnUpdate() { }
        public virtual void OnExit() { }
    }
}
public class AIAnimator
{
    public Action onEnd;
    public void PlayUntilFinished(string text) { }
    public void EndAnimationIf(string text) { if (onEnd != null) onEnd(); }
}
public class TalkDoerLite : Component
{
    public enum TalkingState { Conversation }
    public TalkingState State;
    public PlayerController TalkingPlayer;
    public TalkDoerLite echo1, echo2;
    public bool IsDoingForcedSpeech, AllowWalkAways;
    public Transform speakPoint = new Transform();
    public AIAnimator aiAnimator = new AIAnimator();
    public int closes;
    public Action afterClose;
    public void CloseTextBox(bool overrideZombieBoxes) { closes++; if (afterClose != null) afterClose(); }
    public void SetZombieBoxTimer(float duration, string animation) { }
}
public class BraveInput
{
    public static bool advance;
    public static BraveInput GetInstanceForPlayer(int index) { return new BraveInput(); }
    public bool WasAdvanceDialoguePressed(out bool suppress) { suppress = false; return advance; }
}
public static partial class TextBoxManager
{
    public static float ZombieBoxMultiplier = 1f;
    public static bool TextBoxCanBeAdvanced(Transform point) { return false; }
    public static void AdvanceTextBox(Transform point) { }
    public static float GetEstimatedReadingTime(string text) { return 1f; }
}
namespace HutongGames.PlayMaker.Actions
{
    public partial class DialogueBox : FsmStateAction
    {
        private enum DialogueState { ShowNextDialogue, ShowingDialogue, ShowingResponses, WaitingForResponse }
        public enum DialogueSequence { Default, PersistentSequential }
        private TalkDoerLite m_talkDoer;
        private DialogueState m_dialogueState;
        private string[] m_rawResponses;
        private int m_textIndex = 1, m_numDialogues = 1;
        private float m_forceCloseTimer;
        private string m_currentDialogueText = "";
        public string[] responses = { "yes", "no" };
        public FsmEvent[] events = { new FsmEvent { Name = "yes" }, new FsmEvent { Name = "no" } };
        public FsmBool SuppressDefaultAnims = new FsmBool(), skipWalkAwayEvent = new FsmBool();
        public FsmFloat forceCloseTime = new FsmFloat(), zombieTime = new FsmFloat();
        public TalkDoerLite AlternativeTalker;
        public DialogueSequence sequence;
        private string TalkAnimName { get { return "talk"; } }
        private void NextDialogue() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void OnEnter() { m_dialogueState = DialogueState.ShowingResponses; Active = true; Finished = false; }
        public void Prepare(TalkDoerLite npc)
        {
            m_talkDoer = npc; m_rawResponses = (string[])responses.Clone();
            Fsm = new Fsm(); State = Fsm.ActiveState = new FsmState(); OnEnter();
        }
        public bool Waiting { get { return m_dialogueState == DialogueState.WaitingForResponse; } }
        public void WithoutResponses() { responses = new string[0]; m_dialogueState = DialogueState.ShowingDialogue; }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallNpcWinchesterChestRecoveryHooks(HarmonyLib.Harmony harmony) { }
        public void ResponseTick(bool closeAll) { TickNpcResponses(closeAll); }
        public int ResponseCount { get { return npcResponses.Count; } }
        public void ResponseReady() { crestConversationHooksReady = true; }
    }
}
public static class NpcResponseTests
{
    private static int checks, failures;
    private static EtgMultiplayerPlugin plugin;
    private static PlayerController player;
    private static TalkDoerLite npc;
    private static DialogueBox action;
    private static GameUIRoot ui;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL: " + name); } }
    private static void Reset()
    {
        GameManager.Instance = new GameManager(); player = GameManager.Instance.PrimaryPlayer;
        GameUIRoot.Instance = ui = new GameUIRoot();
        plugin = EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin();
        plugin.ResponseReady();
        npc = new TalkDoerLite { TalkingPlayer = player }; player.TalkPartner = npc; player.IsTalking = true;
        action = new DialogueBox(); action.Prepare(npc);
        player.keys.Add("conversation"); player.keys.Add("other"); ui.panelKeys.Add("loading");
        BraveInput.advance = false;
    }
    private static bool Released()
    { return player.keys.SetEquals(new string[] { "conversation", "other" }) && !ui.DisplayingConversationBar && ui.panelKeys.Contains("loading"); }
    private static void IgnoreThrow(Action code) { try { code(); } catch { } }
    private static void Select() { ui.Select(0); action.OnUpdate(); }
    private sealed class SequenceContinuation : FsmStateAction
    {
        public int entries;
        public override void OnEnter()
        {
            entries++;
            Fsm.trace.Add("continuation");
            Finish();
        }
    }
    private static void NullEventSequenceCases()
    {
        foreach (bool client in new bool[] { false, true })
        {
            Reset(); plugin.IsClient = client;
            action.events[0] = null;
            FsmState delivery = action.State;
            delivery.Name = "Give Blanks";
            SequenceContinuation continuation = new SequenceContinuation { Fsm = action.Fsm, State = delivery };
            delivery.actions = new FsmStateAction[] { action, continuation };
            action.Fsm.UpdateSequence();
            Check(action.Waiting && ui.DisplayingConversationBar && continuation.entries == 0,
                "Tinker null/no choices displayed before continuation client=" + client);
            ui.Select(0); action.Fsm.UpdateSequence();
            Check(string.Join(",", action.Fsm.trace.ToArray()) == "Finish,Event(null),continuation,Finish"
                && continuation.entries == 1 && action.Fsm.events.Count == 0 && Released(),
                "Tinker Finish then Event(null) continues the sequence client=" + client);
            action.Fsm.UpdateSequence(); action.Fsm.UpdateSequence(); plugin.ResponseTick(true);
            Check(continuation.entries == 1 && delivery.finishedActions.Count == 2,
                "completed null response does not repeat the continuation client=" + client);

            Reset(); plugin.IsClient = client;
            action.events[0] = null;
            delivery = action.State;
            delivery.Name = "Give Blanks";
            continuation = new SequenceContinuation { Fsm = action.Fsm, State = delivery };
            delivery.actions = new FsmStateAction[] { action, continuation };
            FsmState refusal = new FsmState { Name = "Disappointed 2" };
            action.Fsm.onEvent = delegate { action.OnExit(); action.Fsm.ActiveState = refusal; };
            action.Fsm.UpdateSequence(); ui.Select(1); action.Fsm.UpdateSequence();
            Check(string.Join(",", action.Fsm.trace.ToArray()) == "Finish,Event(no)"
                && action.Fsm.ActiveState == refusal && continuation.entries == 0
                && action.Fsm.events.Count == 1 && action.Fsm.events[0].Name == "no" && Released(),
                "Tinker no transitions before any continuation client=" + client);
            action.Fsm.trace.Clear(); action.Fsm.ActiveState = delivery;
            delivery.actionIndex = 0; action.OnEnter(); action.Fsm.UpdateSequence();
            Check(action.Waiting && ui.DisplayingConversationBar && continuation.entries == 0,
                "Tinker declined action can reenter with null/no choices client=" + client);
            ui.Select(0); action.Fsm.UpdateSequence();
            Check(string.Join(",", action.Fsm.trace.ToArray()) == "Finish,Event(null),continuation,Finish"
                && action.Fsm.ActiveState == delivery && continuation.entries == 1
                && action.Fsm.events.Count == 1 && Released(),
                "Tinker retry accepts without repeating the previous no event client=" + client);
        }
    }
    public static int Main()
    {
        try { return Run(); }
        catch (Exception error)
        {
            Console.WriteLine("FIXTURE_EXCEPTION " + error.GetType().FullName + ": " + error.Message);
            for (Exception inner = error.InnerException; inner != null; inner = inner.InnerException)
                Console.WriteLine("INNER " + inner.GetType().FullName + ": " + inner.Message);
            Console.WriteLine(error.StackTrace); return 2;
        }
    }
    private static int Run()
    {
        Reset(); plugin.Install();
        action.OnUpdate(); Check(action.Waiting && ui.DisplayingConversationBar && player.keys.Count == 3, "owned options acquired");
        Select(); Check(action.Fsm.events.Count == 1 && action.Finished && Released(), "selected native event exactly once");
        action.OnUpdate(); plugin.ResponseTick(true);
        Check(action.Fsm.events.Count == 1 && action.State.finishedActions.Count == 1, "closed action cannot replay or finish twice");
        Reset(); plugin.sessionStarted = false; action.OnUpdate(); Select();
        Check(action.Fsm.events.Count == 1 && action.Finished && !player.keys.Contains("dialogueResponse"), "offline native flow");
        Reset(); action.WithoutResponses(); BraveInput.advance = true; action.OnUpdate();
        Check(action.Finished && action.Fsm.events.Count == 0, "non-response Finish unchanged");
        NullEventSequenceCases();
        Reset(); ui.DisplayPlayerConversationOptions(player, new string[] { "foreign" }); IEnumerator foreign = ui.running;
        action.OnUpdate(); ui.Select(0); action.OnUpdate();
        Check(!action.Waiting && action.Fsm.events.Count == 0 && !action.Finished && ui.running == foreign
            && player.keys.Count == 2, "busy options neither claimed nor consumed");
        ui.Replace(); plugin.ResponseTick(true);
        Check(ui.DisplayingConversationBar, "busy bar never owned by rejected action");
        Reset(); action.events = new FsmEvent[1]; action.OnUpdate();
        Check(Released() && !action.Waiting, "mismatched event and response arrays refused");
        Reset(); action.events = null; action.OnUpdate();
        Check(Released() && !action.Waiting, "missing event array refused before display");
        Reset(); action.events[0] = null; action.OnUpdate();
        action.events[0] = new FsmEvent { Name = "changed" }; Select();
        Check(Released() && !action.Finished && action.Fsm.events.Count == 0 && npc.closes == 0,
            "null selection changed to a named event is rejected");
        Reset(); action.OnUpdate(); action.events[0] = null; Select();
        Check(Released() && !action.Finished && action.Fsm.events.Count == 0 && npc.closes == 0,
            "named selection changed to null is rejected");
        Reset(); action.OnUpdate(); action.events[0] = new FsmEvent { Name = "other" }; Select();
        Check(Released() && !action.Finished && action.Fsm.events.Count == 0 && npc.closes == 0, "mutated event identity rejected");
        Reset(); action.OnUpdate(); ui.Select(9); action.OnUpdate();
        Check(Released() && !action.Finished && action.Fsm.events.Count == 0, "out-of-range response rejected");
        Reset(); action.events[0] = null; action.OnUpdate(); ui.Select(-1); action.OnUpdate();
        Check(Released() && !action.Finished && action.Fsm.events.Count == 0, "negative null-response index rejected");
        Reset(); action.OnUpdate(); ui.Replace(); foreign = ui.running; Select();
        Check(action.Fsm.events.Count == 0 && ui.running == foreign && ui.DisplayingConversationBar
            && player.keys.Count == 2, "replacement UI generation untouched");
        Action[] invalidations = {
            delegate { plugin.sessionEpoch++; }, delegate { plugin.hostFloorCounter++; },
            delegate { GameManager.Instance.Dungeon = new Dungeonator.Dungeon(); },
            delegate { GameManager.Instance.PrimaryPlayer = new PlayerController(); },
            delegate { plugin.ClientRecoveryBlocked = true; }, delegate { plugin.CheckpointLocalBlocked = true; },
            delegate { plugin.localDowned = true; }, delegate { player.IsGhost = true; },
            delegate { player.healthHaver.IsDead = true; }, delegate { plugin.settlementPending = true; },
            delegate { GameManager.Instance.IsLoadingLevel = true; }, delegate { npc.gameObject.activeInHierarchy = false; },
            delegate { npc.TalkingPlayer = new PlayerController(); }, delegate { player.TalkPartner = new TalkDoerLite(); },
            delegate { player.IsTalking = false; }, delegate { action.Fsm.ActiveState = new FsmState(); },
            delegate { GameUIRoot.Instance = new GameUIRoot(); }, delegate { plugin.sessionStarted = false; },
            delegate { action.Fsm.Active = false; }, delegate { action.Active = false; },
            delegate { action.Finished = true; }
        };
        for (int i = 0; i < invalidations.Length; i++)
        {
            Reset(); action.OnUpdate(); invalidations[i](); plugin.ResponseTick(false);
            Check(Released() && action.State.finishedActions.Count == 0 && action.Fsm.events.Count == 0, "tick invalidation " + i);
        }
        Action[] callbacks = {
            delegate { player.afterClear = delegate { plugin.sessionEpoch++; }; },
            delegate { npc.afterClose = delegate { plugin.sessionEpoch++; }; },
            delegate { npc.aiAnimator.onEnd = delegate { plugin.sessionEpoch++; }; },
            delegate { npc.aiAnimator.onEnd = delegate { ui.Replace(); }; },
            delegate { npc.aiAnimator.onEnd = delegate { action.Fsm.Active = false; }; }
        };
        for (int i = 0; i < callbacks.Length; i++)
        {
            Reset(); action.OnUpdate(); callbacks[i](); Select();
            Check(!action.Finished && action.State.finishedActions.Count == 0 && action.Fsm.events.Count == 0,
                "callbacks cannot finish or dispatch stale action " + i);
        }
        Reset(); player.afterSet = delegate { plugin.sessionEpoch++; }; action.OnUpdate();
        Check(Released() && !action.Waiting && ui.running == null, "input callback revalidated before UI allocation");
        Reset(); player.afterSet = delegate { ui.DisplayPlayerConversationOptions(player, new string[] { "other" }); };
        action.OnUpdate();
        Check(ui.DisplayingConversationBar && ui.running != null && player.keys.Count == 2 && !action.Waiting,
            "input callback's foreign display is not claimed or cleared");
        Reset(); action.OnUpdate(); ui.afterStop = delegate { ui.Replace(); };
        plugin.ResponseTick(true);
        Check(ui.DisplayingConversationBar && ui.running != null && ui.ConversationBar.hides == 0,
            "cleanup callback's newer bar survives remaining cleanup");
        Reset(); player.throwInput = true; IgnoreThrow(delegate { action.OnUpdate(); });
        Check(Released() && !action.Waiting, "partial input exception cleanup");
        Reset(); ui.throwDisplay = true; IgnoreThrow(delegate { action.OnUpdate(); });
        Check(Released() && !action.Waiting, "partial display exception cleanup");
        Reset(); action.OnUpdate(); ui.throwRoutine = true; IgnoreThrow(delegate { ui.running.MoveNext(); });
        Check(Released(), "native iterator fault cleanup");
        Reset(); action.OnUpdate(); npc.afterClose = delegate { throw new Exception("text"); };
        IgnoreThrow(Select); Check(Released() && !action.Finished && action.Fsm.events.Count == 0, "native text fault before Finish");
        Reset(); action.OnUpdate(); action.Fsm.onEvent = delegate { throw new Exception("paid"); };
        IgnoreThrow(Select); action.OnUpdate();
        Check(Released() && action.Fsm.events.Count == 1 && action.Finished, "post-payment exception never replayed");
        Reset(); action.OnUpdate(); action.OnExit();
        Check(Released() && !action.Finished, "native OnExit releases only owned options");
        action.OnEnter(); action.OnUpdate(); Select();
        Check(action.Fsm.events.Count == 1 && Released(), "new OnEnter admits new native attempt");
        Reset(); action.OnUpdate(); ui.throwStop = true; ui.ConversationBar.throwHide = true; plugin.ResponseTick(true);
        Check(Released(), "independent cleanup despite stop and hide faults");
        Reset(); action.OnUpdate(); plugin.IsClient = true; plugin.myFloor++; plugin.ResponseTick(false);
        Check(Released(), "client floor invalidates");
        Console.WriteLine("NPC-RESPONSES checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
