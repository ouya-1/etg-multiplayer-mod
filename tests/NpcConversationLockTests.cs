using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static implicit operator bool(Object o) { return o != null; } }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public object component;
        public T GetComponent<T>() where T : class { return component as T; }
    }
    public class Transform { public Vector3 position; public Transform transform { get { return this; } } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return a; }
        public static float Distance(Vector2 a, Vector2 b) { return 0; }
        public static implicit operator Vector3(Vector2 a) { return new Vector3(); }
    }
    public struct Vector3
    {
        public static Vector3 operator +(Vector3 a, Vector3 b) { return a; }
        public Vector2 XY() { return new Vector2(); }
    }
    public struct Rect { public Rect(float a, float b, float c, float d) {} public bool Contains(Vector2 v) { return true; } }
    public static class Debug { public static void LogWarningFormat(string format, params object[] args) {} }
    public static class Mathf { public static float Max(float a, float b) { return Math.Max(a, b); } }
}
public sealed class Sprite { public Vector2 WorldCenter; }
public sealed class PlayerController : Component
{
    private OverridableBool m_disableInput = new OverridableBool(false);
    public bool IsTalking;
    public TalkDoerLite TalkPartner;
    public Sprite sprite = new Sprite();
    public Action afterSet, afterClear;
    public bool Locked { get { return m_disableInput.Value; } }
    public bool Has(string key) { return m_disableInput.HasOverride(key); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetInputOverride(string reason) { m_disableInput.AddOverride(reason); if (afterSet != null) afterSet(); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ClearInputOverride(string reason) { m_disableInput.RemoveOverride(reason); if (afterClear != null) afterClear(); }
}
public sealed class GameManager
{
    public enum LevelOverrideState { NONE, FOYER, END_TIMES }
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public object Dungeon = new object();
    public PlayerController PrimaryPlayer;
    public LevelOverrideState CurrentLevelOverrideState;
    public CameraController MainCameraController = new CameraController();
}
public sealed class CameraController : Component
{
    public bool manual;
    public int calls;
    public Vector3 OverridePosition;
    public Action callback;
    public static Vector2 CameraToWorld(float a, float b) { return new Vector2(); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetManualControl(bool manualControl, bool shouldLerp = true) { manual = manualControl; calls++; if (callback != null) callback(); }
}
public sealed class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public bool DoFinalNonFadedLayer;
    public int lerps;
    public Action callback;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LerpToLetterbox(float a, float b) { lerps++; if (callback != null) callback(); }
}
public sealed class Minimap { public static Minimap Instance = new Minimap(); public bool TemporarilyPreventMinimap; }
public sealed class LevelNameUIManager { public void BanishLevelNameText() {} }
public sealed class PauseMenuController { public void ForceHideMetaCurrencyPanel() {} public void ForceRevealMetaCurrencyPanel() {} }
public sealed class GameUIRoot : UnityEngine.Object
{
    public static GameUIRoot Instance = new GameUIRoot();
    private OverridableBool CoreUIHidden = new OverridableBool(false);
    private OverridableBool ForceLowerPanelsInvisibleOverride = new OverridableBool(false);
    public GameObject PauseMenuPanel = new GameObject { component = new PauseMenuController() };
    public LevelNameUIManager levelNameUI = new LevelNameUIManager();
    public Action portrait, hide, show, lower;
    public int calls, shows;
    public bool CoreHidden { get { return CoreUIHidden.Value; } }
    public bool LowerHidden { get { return ForceLowerPanelsInvisibleOverride.Value; } }
    public bool LegacyKey { get { return CoreUIHidden.HasOverride("conversation") || ForceLowerPanelsInvisibleOverride.HasOverride("conversation"); } }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void InitializeConversationPortrait(PlayerController p) { if (portrait != null) portrait(); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ToggleLowerPanels(bool targetVisible, bool permanent, string source)
    {
        calls++;
        if (targetVisible && GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES) return;
        ForceLowerPanelsInvisibleOverride.SetOverride(source, !targetVisible);
        if (lower != null) lower();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void HideCoreUI(string reason) { calls++; CoreUIHidden.SetOverride(reason, true); if (hide != null) hide(); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ShowCoreUI(string reason) { calls++; shows++; CoreUIHidden.SetOverride(reason, false); if (show != null) show(); }
}
public static class StaticReferenceManager { public static List<TalkDoerLite> AllNpcs = new List<TalkDoerLite>(); }
public static class BraveMathCollege { public static Vector2 ClosestPointOnRectangle(Vector2 a, Vector2 b, Vector2 c) { return a; } }
public static class TextBoxManager
{
    public static int clears;
    public static Action callback;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ClearTextBox(Transform t) { clears++; if (callback != null) callback(); }
}
public partial class TalkDoerLite : Component
{
    public enum TalkingState { None, Conversation, Passive }
    public Sprite sprite = new Sprite();
    public Transform speakPoint = new Transform();
    public float conversationBreakRadius = 5;
    private bool m_hasPlayerLocked;
    public Action outlines;
    private void UpdateOutlines() { if (outlines != null) outlines(); }
    public bool IsTalking, SuppressReinteractDelay, ForceNonInteractable, SuppressClear;
    public TalkingState State { get; set; }
    public PlayerController CompletedTalkingPlayer;
    private PlayerController m_talkingPlayer;
    public int closes;
    public void CloseTextBox(bool overrideZombieBoxes) { closes++; }
}
namespace HutongGames.PlayMaker
{
    public sealed class FsmBool
    {
        public bool Value { get; set; }
        public static implicit operator FsmBool(bool value) { return new FsmBool { Value = value }; }
    }
    public sealed class FsmFloat
    {
        public float Value { get; set; }
        public static implicit operator FsmFloat(float value) { return new FsmFloat { Value = value }; }
    }
    public sealed class FsmState { public FsmStateAction[] Actions = new FsmStateAction[0]; }
    public sealed class Fsm { public bool Active = true, Finished; public FsmState ActiveState, PreviousActiveState; }
    public class FsmStateAction
    {
        public GameObject Owner;
        public Fsm Fsm;
        public FsmState State;
        public bool Active = true, Finished;
        public int FinishCalls;
        public virtual void OnEnter() {}
        public void Finish() { FinishCalls++; Finished = true; Active = false; }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    public partial class BeginConversation : FsmStateAction
    {
        public enum LockedConversation { Default, Locked, Unlocked }
        public enum ConversationType { Normal, Passive }
        public LockedConversation locked;
        public ConversationType conversationType;
        public FsmFloat overrideNpcScreenHeight = -1;
        public bool UsesCustomScreenBuffer;
        public Vector2 CustomScreenBuffer;
        public static Vector2 NpcScreenBuffer = new Vector2(.3f, .3f);
    }
    public partial class EndConversation : FsmStateAction
    {
        public FsmBool doNotLerpCamera = false, suppressReinteractDelay = false,
            suppressFurtherInteraction = false, killZombieTextBoxes = false;
    }
    public sealed class DialogueBox : FsmStateAction { public TalkDoerLite AlternativeTalker; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true, IsClient, admitted = true;
        public int myFloor = 2, hostFloorCounter = 2, errors;
        public uint sessionEpoch = 9;
        public PlayerController player;
        private bool CanUseLocalNpc(PlayerController p) { return sessionStarted && admitted && p != null && ReferenceEquals(p, player) && GameManager.HasInstance && GameManager.Instance.Dungeon != null; }
        private void ReportNpcInteractionError(Exception e) { errors++; }
        partial void InstallNpcConversationLockHooks(Harmony harmony);
        public void Install(Harmony h) { InstallNpcConversationLockHooks(h); }
        public void Tick(bool reset = false) { TickNpcConversationLocks(reset); }
        public static bool ContextClear { get { return npcConversationCall == null; } }
    }
}
internal static class NpcConversationLockTests
{
    private static int checks, failures;
    private static EtgMultiplayer.EtgMultiplayerPlugin plugin;
    private static PlayerController player;
    private static TalkDoerLite npc;
    private static BeginConversation begin;
    private static EndConversation end;
    private static void Check(bool value, string name) { checks++; if (!value) failures++; Console.WriteLine((value ? "PASS " : "FAIL ") + name); }
    private static void Fresh()
    {
        GameManager.Instance = new GameManager(); GameUIRoot.Instance = new GameUIRoot();
        Pixelator.Instance = new Pixelator(); Minimap.Instance = new Minimap();
        StaticReferenceManager.AllNpcs.Clear(); TextBoxManager.clears = 0; TextBoxManager.callback = null;
        player = new PlayerController(); GameManager.Instance.PrimaryPlayer = player;
        npc = new TalkDoerLite { gameObject = new GameObject() }; npc.gameObject.component = npc;
        npc.TalkingPlayer = player;
        plugin = new EtgMultiplayer.EtgMultiplayerPlugin { player = player };
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = plugin;
        Fsm fsm = new Fsm { ActiveState = new FsmState() };
        begin = new BeginConversation { Fsm = fsm, State = fsm.ActiveState, Owner = npc.gameObject };
        end = new EndConversation { Fsm = fsm, State = fsm.ActiveState, Owner = npc.gameObject };
    }
    private static void Foreign()
    {
        player.SetInputOverride("conversation"); player.SetInputOverride("death");
        GameUIRoot.Instance.HideCoreUI("conversation"); GameUIRoot.Instance.HideCoreUI("death");
        GameUIRoot.Instance.ToggleLowerPanels(false, false, "conversation");
    }
    private static bool Clean() { return !player.Locked && !GameUIRoot.Instance.CoreHidden && !GameUIRoot.Instance.LowerHidden; }
    public static int Main()
    {
        try { return Run(); }
        catch (Exception e) { for (; e != null; e = e.InnerException) Console.WriteLine("TEST-ERROR " + e.GetType().FullName + ": " + e.Message + "\n" + e.StackTrace); return 2; }
    }
    private static int Run()
    {
        Fresh(); plugin.Install(new Harmony("etgm.npc.conversation.locks.test"));
        begin.OnEnter();
        Check(player.Locked && !player.Has("conversation") && !GameUIRoot.Instance.LegacyKey, "three unique input/HUD reasons");
        Check(npc.HasPlayerLocked && GameManager.Instance.MainCameraController.manual && begin.Finished, "native begin camera and Finish preserved");
        end.OnEnter();
        Check(Clean() && !npc.HasPlayerLocked && npc.TalkingPlayer == null && end.Finished && !GameManager.Instance.MainCameraController.manual, "native normal end and own keys restored");
        Check(EtgMultiplayer.EtgMultiplayerPlugin.ContextClear, "thread context released");
        Fresh(); Foreign(); begin.OnEnter(); end.OnEnter();
        Check(player.Has("conversation") && player.Has("death") && GameUIRoot.Instance.LegacyKey && GameUIRoot.Instance.CoreHidden, "same literal and other owners retained");
        Fresh(); plugin.sessionStarted = false; begin.OnEnter();
        Check(player.Has("conversation") && GameUIRoot.Instance.LegacyKey, "offline native literal unchanged");
        end.OnEnter(); Check(Clean(), "offline native normal end");
        Fresh(); begin.conversationType = BeginConversation.ConversationType.Passive; begin.OnEnter();
        Check(Clean() && begin.Finished && npc.State == TalkDoerLite.TalkingState.Passive, "passive native no lock");
        Fresh(); begin.locked = BeginConversation.LockedConversation.Unlocked; begin.OnEnter();
        Check(Clean() && begin.Finished, "explicit unlocked normal native behavior");
        Fresh(); npc.TalkingPlayer = null; begin.conversationType = BeginConversation.ConversationType.Passive; begin.OnEnter();
        Check(Clean() && begin.Finished && npc.TalkingPlayer == player, "scripted passive conversation retains native primary fallback");
        Fresh(); npc.TalkingPlayer = null; begin.locked = BeginConversation.LockedConversation.Unlocked; begin.OnEnter();
        Check(Clean() && begin.Finished && npc.TalkingPlayer == player, "scripted unlocked conversation retains native primary fallback");
        Fresh(); npc.TalkingPlayer = null; npc.outlines = delegate { plugin.Tick(); }; begin.OnEnter();
        Check(npc.TalkingPlayer == player && player.TalkPartner == npc && player.IsTalking && begin.Finished,
            "scripted normal default conversation establishes native primary association and finishes");
        Check(player.Locked && !player.Has("conversation") && npc.HasPlayerLocked && GameUIRoot.Instance.CoreHidden
            && GameUIRoot.Instance.LowerHidden && !GameUIRoot.Instance.LegacyKey && GameManager.Instance.MainCameraController.manual,
            "scripted normal default conversation owns input and HUD keys through native outline callbacks");
        plugin.Tick();
        Check(player.Locked && EtgMultiplayer.EtgMultiplayerPlugin.ContextClear,
            "scripted association does not revoke the newly registered lease");
        end.OnEnter();
        Check(Clean() && end.Finished && npc.TalkingPlayer == null && player.TalkPartner == null && !player.IsTalking
            && !npc.HasPlayerLocked && !GameManager.Instance.MainCameraController.manual,
            "scripted normal end releases keys and both sides of the native association");
        Fresh(); npc.TalkingPlayer = null; begin.conversationType = BeginConversation.ConversationType.Passive;
        begin.locked = BeginConversation.LockedConversation.Locked; begin.OnEnter();
        Check(begin.Finished && npc.TalkingPlayer == player && player.TalkPartner == npc && player.IsTalking
            && npc.State == TalkDoerLite.TalkingState.Passive && npc.HasPlayerLocked && player.Locked
            && !player.Has("conversation") && GameUIRoot.Instance.CoreHidden && GameUIRoot.Instance.LowerHidden
            && !GameUIRoot.Instance.LegacyKey, "scripted explicit Locked conversation uses the same owned lock path");
        EndConversation.ForceEndConversation(npc);
        Check(Clean() && npc.TalkingPlayer == null && player.TalkPartner == null && !npc.HasPlayerLocked,
            "scripted explicit Locked force-end releases the native association and owned keys");
        Fresh(); begin.OnEnter();
        BeginConversation scriptedRestart = new BeginConversation { Fsm = begin.Fsm, State = begin.State, Owner = npc.gameObject };
        begin.State.Actions = new FsmStateAction[] { end, scriptedRestart };
        end.OnEnter();
        Check(end.Finished && Clean() && npc.TalkingPlayer == null && player.TalkPartner == null,
            "same-state End clears the previous conversation before scripted Begin");
        scriptedRestart.OnEnter();
        Check(scriptedRestart.Finished && npc.TalkingPlayer == player && player.TalkPartner == npc && player.IsTalking
            && player.Locked && !player.Has("conversation") && npc.HasPlayerLocked && GameUIRoot.Instance.CoreHidden
            && GameUIRoot.Instance.LowerHidden && !GameUIRoot.Instance.LegacyKey,
            "same FSM state End then Begin reacquires the native association and owned locks");
        end.Active = true; end.Finished = false; end.OnEnter();
        Check(end.Finished && Clean() && npc.TalkingPlayer == null && !npc.HasPlayerLocked,
            "same-state restarted conversation can end normally");
        Fresh(); npc.TalkingPlayer = null; plugin.admitted = false; begin.OnEnter();
        Check(Clean() && begin.FinishCalls == 1 && npc.TalkingPlayer == null && player.TalkPartner == null && !player.IsTalking,
            "scripted fallback rejects invalid local admission before changing association");
        Fresh(); npc.TalkingPlayer = null; PlayerController remotePrimary = new PlayerController();
        GameManager.Instance.PrimaryPlayer = remotePrimary; begin.OnEnter();
        Check(Clean() && begin.FinishCalls == 1 && npc.TalkingPlayer == null && remotePrimary.TalkPartner == null && !remotePrimary.IsTalking,
            "scripted fallback cannot associate a player rejected by local admission");
        Fresh(); PlayerController remoteTalker = new PlayerController(); npc.TalkingPlayer = remoteTalker; begin.OnEnter();
        Check(Clean() && begin.FinishCalls == 1 && npc.TalkingPlayer == remoteTalker && remoteTalker.TalkPartner == npc
            && remoteTalker.IsTalking && !remoteTalker.Locked && player.TalkPartner == null,
            "scripted begin does not replace an existing remote association");
        Fresh(); npc.TalkingPlayer = null; TalkDoerLite otherNpc = new TalkDoerLite(); otherNpc.TalkingPlayer = player;
        begin.OnEnter();
        Check(Clean() && begin.FinishCalls == 1 && npc.TalkingPlayer == null && otherNpc.TalkingPlayer == player
            && player.TalkPartner == otherNpc && player.IsTalking,
            "scripted fallback does not steal the primary player from another NPC");
        Fresh(); npc.TalkingPlayer = null; player.IsTalking = true; begin.OnEnter();
        Check(Clean() && begin.FinishCalls == 1 && npc.TalkingPlayer == null && player.TalkPartner == null && player.IsTalking,
            "scripted fallback preserves an unmatched existing talking state");
        Fresh(); npc.TalkingPlayer = null; npc.HasPlayerLocked = true; begin.OnEnter();
        Check(Clean() && begin.FinishCalls == 1 && npc.TalkingPlayer == null && player.TalkPartner == null && npc.HasPlayerLocked,
            "scripted fallback cannot adopt an unrelated native lock flag");
        Action[] scriptedInvalidations = {
            delegate { npc.gameObject.activeInHierarchy = false; }, delegate { begin.Fsm.Active = false; },
            delegate { begin.Fsm.ActiveState = new FsmState(); }
        };
        for (int invalidation = 0; invalidation < scriptedInvalidations.Length; invalidation++)
        {
            Fresh(); npc.TalkingPlayer = null; scriptedInvalidations[invalidation](); begin.OnEnter();
            Check(Clean() && begin.FinishCalls == 1 && npc.TalkingPlayer == null && player.TalkPartner == null && !player.IsTalking,
                "inactive scripted entry leaves association unchanged " + invalidation);
        }
        Fresh(); npc.TalkingPlayer = null; GameUIRoot.Instance.portrait = delegate { plugin.sessionEpoch++; }; begin.OnEnter();
        Check(Clean() && begin.FinishCalls == 1 && !npc.HasPlayerLocked && Pixelator.Instance.lerps == 0
            && EtgMultiplayer.EtgMultiplayerPlugin.ContextClear,
            "scripted fallback retains callback invalidation before native global writes");
        Fresh(); npc.HasPlayerLocked = true; player.SetInputOverride("conversation"); begin.OnEnter(); end.OnEnter();
        Check(Clean() && end.Finished, "preexisting native lock not adopted");
        Fresh(); plugin.admitted = false; begin.OnEnter(); Check(Clean() && begin.FinishCalls == 1, "invalid admission finishes once without conversation effects");
        Fresh(); GameUIRoot.Instance.portrait = delegate { plugin.sessionEpoch++; }; begin.OnEnter();
        Check(Clean() && !npc.HasPlayerLocked && Pixelator.Instance.lerps == 0, "early native portrait callback invalidation");
        Fresh(); player.afterSet = delegate { plugin.sessionEpoch++; }; begin.OnEnter();
        Check(Clean() && Pixelator.Instance.lerps == 0 && begin.FinishCalls == 1, "input callback invalidation before global writes");
        Fresh(); GameUIRoot.Instance.hide = delegate { throw new InvalidOperationException("native-fault"); };
        bool thrown = false; try { begin.OnEnter(); } catch (InvalidOperationException e) { thrown = e.Message == "native-fault"; }
        Check(thrown && Clean() && EtgMultiplayer.EtgMultiplayerPlugin.ContextClear, "partial native exception preserves exception and releases keys");
        Action[] invalidations = {
            delegate { plugin.sessionEpoch++; }, delegate { plugin.hostFloorCounter++; },
            delegate { GameManager.Instance.Dungeon = new object(); }, delegate { plugin.admitted = false; },
            delegate { plugin.sessionStarted = false; }, delegate { npc.gameObject.activeInHierarchy = false; },
            delegate { begin.Fsm.Active = false; }, delegate { begin.Fsm.Finished = true; },
            delegate { player.IsTalking = false; }, delegate { player.TalkPartner = new TalkDoerLite(); }
        };
        for (int i = 0; i < invalidations.Length; i++)
        {
            Fresh(); begin.OnEnter(); invalidations[i](); plugin.Tick();
            Check(Clean(), "invalidation releases exact keys " + i);
        }
        Fresh(); begin.OnEnter(); plugin.Tick(true); Check(Clean(), "session reset cleans own keys");
        Fresh(); begin.OnEnter(); GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
        plugin.Tick(true); Check(Clean(), "END_TIMES native lower early return cannot retain own key");
        Fresh(); begin.OnEnter(); GameUIRoot.Instance.lower = delegate { throw new InvalidOperationException(); };
        GameUIRoot.Instance.show = delegate { throw new InvalidOperationException(); }; plugin.Tick(true);
        Check(Clean() && plugin.errors >= 2, "independent fallback removal after render faults");
        Fresh(); begin.OnEnter(); GameUIRoot old = GameUIRoot.Instance; GameUIRoot.Instance = new GameUIRoot();
        GameUIRoot.Instance.HideCoreUI("new-world"); plugin.Tick();
        Check(!player.Locked && !old.CoreHidden && !old.LowerHidden && GameUIRoot.Instance.CoreHidden && GameUIRoot.Instance.shows == 0, "UI replacement never refreshed by old cleanup");
        Fresh(); begin.OnEnter(); GameUIRoot replacement = new GameUIRoot();
        GameUIRoot.Instance.lower = delegate { GameUIRoot.Instance = replacement; }; plugin.Tick(true);
        Check(replacement.calls == 0 && !player.Locked, "cleanup callback UI replacement revalidated");
        Fresh(); begin.OnEnter(); plugin.admitted = false; plugin.Tick();
        Check(GameManager.Instance.MainCameraController.manual && Minimap.Instance.TemporarilyPreventMinimap, "no unowned global reset on invalidation");
        plugin.admitted = true; end.OnEnter();
        Check(Clean() && !GameManager.Instance.MainCameraController.manual && end.Finished, "native end remains usable after temporary interruption");
        Fresh(); begin.OnEnter(); player.afterClear = delegate { plugin.sessionEpoch++; }; end.OnEnter();
        Check(Clean() && GameManager.Instance.MainCameraController.manual && end.FinishCalls == 1, "end callback invalidation prevents remaining global writes");
        Fresh(); begin.OnEnter(); PlayerController replacementPlayer = new PlayerController();
        TextBoxManager.callback = delegate { npc.TalkingPlayer = replacementPlayer; }; end.OnEnter();
        Check(Clean() && npc.TalkingPlayer == replacementPlayer && end.FinishCalls == 1 && npc.closes == 0,
            "end text callback cannot erase replacement association");
        Fresh(); begin.OnEnter(); TextBoxManager.callback = delegate { plugin.sessionEpoch++; };
        EndConversation.ForceEndConversation(npc);
        Check(Clean() && npc.TalkingPlayer == player && npc.closes == 0, "force-end text callback revalidates world");
        Fresh(); begin.OnEnter(); player.afterClear = delegate { end.Fsm.ActiveState = new FsmState(); }; end.OnEnter();
        Check(Clean() && end.FinishCalls == 1 && GameManager.Instance.MainCameraController.manual,
            "end input callback changing state prevents obsolete continuation");
        Fresh(); begin.OnEnter(); end.doNotLerpCamera = true; end.OnEnter();
        Check(Clean() && GameManager.Instance.MainCameraController.manual && end.Finished, "native doNotLerpCamera preserved");
        Fresh(); begin.OnEnter(); EndConversation.ForceEndConversation(npc);
        Check(Clean() && npc.TalkingPlayer == null && !GameManager.Instance.MainCameraController.manual, "native force-end maps own keys only");
        Fresh(); begin.OnEnter(); PlayerController next = new PlayerController(); npc.TalkingPlayer = next;
        Check(!player.Locked && !npc.HasPlayerLocked && !GameUIRoot.Instance.CoreHidden, "association setter hands off previous lock");
        plugin.player = next; begin.Active = true; begin.Finished = false; begin.OnEnter();
        Check(next.Locked && !next.Has("conversation") && begin.Finished, "new association acquires distinct lease");
        Fresh(); begin.OnEnter(); npc.HasPlayerLocked = true; end.OnEnter();
        Check(Clean() && npc.HasPlayerLocked && npc.TalkingPlayer == player && end.FinishCalls == 1
            && GameManager.Instance.MainCameraController.manual, "same-value foreign flag write revokes native end ownership");
        Fresh(); begin.OnEnter(); npc.HasPlayerLocked = true; npc.TalkingPlayer = new PlayerController();
        Check(Clean() && npc.HasPlayerLocked, "handoff preserves a foreign reacquired flag");
        Fresh(); GameUIRoot.Instance.portrait = delegate { npc.HasPlayerLocked = true; };
        begin.OnEnter(); npc.TalkingPlayer = new PlayerController();
        Check(Clean() && npc.HasPlayerLocked && Pixelator.Instance.lerps == 0,
            "pre-acquisition callback cannot be adopted as an owned flag");
        Fresh(); npc.outlines = delegate { plugin.Tick(); }; begin.OnEnter();
        Check(player.Locked && begin.Finished, "native flag outline callback sees the acquired ownership");
        Fresh(); npc.outlines = delegate { npc.outlines = null; npc.HasPlayerLocked = true; }; begin.OnEnter();
        Check(Clean() && begin.FinishCalls == 1 && npc.HasPlayerLocked && Pixelator.Instance.lerps == 0,
            "nested same-value outline write revokes rather than reacquires ownership");
        Fresh(); begin.OnEnter(); PlayerController outlinePlayer = new PlayerController();
        npc.outlines = delegate { npc.outlines = null; npc.TalkingPlayer = outlinePlayer; };
        npc.TalkingPlayer = new PlayerController();
        Check(Clean() && npc.TalkingPlayer == outlinePlayer, "handoff outline callback replacement is not overwritten");
        Fresh(); begin.OnEnter(); npc.outlines = delegate { throw new InvalidOperationException("outline"); };
        npc.TalkingPlayer = new PlayerController();
        Check(Clean() && plugin.errors > 0 && npc.TalkingPlayer != player,
            "handoff outline failure does not suppress native reassociation or key cleanup");
        Fresh(); begin.OnEnter(); end.Fsm = new Fsm { ActiveState = end.State }; end.OnEnter();
        Check(end.FinishCalls == 1 && npc.TalkingPlayer == player && Clean(), "foreign FSM cannot execute native end");
        Fresh(); GameUIRoot.Instance.portrait = delegate { begin.OnEnter(); }; begin.OnEnter();
        Check(begin.FinishCalls == 1 && player.Locked && EtgMultiplayer.EtgMultiplayerPlugin.ContextClear, "same-action recursive entry finishes only through the owner");
        Fresh(); BeginConversation nested = new BeginConversation { Fsm = begin.Fsm, State = begin.State, Owner = npc.gameObject };
        GameUIRoot.Instance.portrait = delegate { nested.OnEnter(); nested.OnEnter(); }; begin.OnEnter();
        Check(nested.FinishCalls == 1 && begin.FinishCalls == 1 && player.Locked,
            "distinct rejected nested action finishes once without taking outer lock");
        Fresh(); npc.TalkingPlayer = null; GameUIRoot.Instance = null; begin.OnEnter();
        Check(begin.FinishCalls == 1 && npc.TalkingPlayer == null && player.TalkPartner == null && !player.IsTalking,
            "automatic begin without UI finishes without dirty association");
        Fresh(); npc.TalkingPlayer = null; otherNpc = new TalkDoerLite(); otherNpc.TalkingPlayer = player;
        begin.conversationType = BeginConversation.ConversationType.Passive; begin.OnEnter();
        Check(begin.FinishCalls == 1 && npc.TalkingPlayer == null && player.TalkPartner == otherNpc && Clean(),
            "passive automatic begin cannot steal an existing primary association");
        Fresh(); begin.OnEnter(); int calls = GameUIRoot.Instance.calls; plugin.Tick(); plugin.Tick();
        Check(GameUIRoot.Instance.calls == calls && player.Locked, "healthy ticks leave native lock untouched");
        plugin.admitted = false; plugin.Tick(); calls = GameUIRoot.Instance.calls; plugin.Tick(); plugin.Tick();
        Check(GameUIRoot.Instance.calls == calls && Clean(), "closed cleanup does not animate HUD every frame");
        Fresh(); begin.OnEnter(); npc.gameObject.activeInHierarchy = false; plugin.Tick();
        Check(Clean() && !npc.HasPlayerLocked && npc.TalkingPlayer == null && player.TalkPartner == null
            && !player.IsTalking && !Minimap.Instance.TemporarilyPreventMinimap && !GameManager.Instance.MainCameraController.manual,
            "inactive locked NPC cleanup releases native lock, talk association, minimap, and camera");
        TalkDoerLite secondNpc = new TalkDoerLite { gameObject = new GameObject() }; secondNpc.gameObject.component = secondNpc;
        Fsm secondFsm = new Fsm { ActiveState = new FsmState() };
        BeginConversation secondBegin = new BeginConversation { Fsm = secondFsm, State = secondFsm.ActiveState, Owner = secondNpc.gameObject };
        secondBegin.OnEnter();
        Check(secondBegin.Finished && secondNpc.HasPlayerLocked && ReferenceEquals(secondNpc.TalkingPlayer, player)
            && ReferenceEquals(player.TalkPartner, secondNpc) && player.Locked,
            "second NPC can lock player after deactivated NPC lock cleanup");
        Fresh(); begin.OnEnter(); begin.Fsm.Finished = true; plugin.Tick();
        Check(Clean() && !npc.HasPlayerLocked && npc.TalkingPlayer == null && player.TalkPartner == null
            && !player.IsTalking && !Minimap.Instance.TemporarilyPreventMinimap && !GameManager.Instance.MainCameraController.manual,
            "finished FSM releases locked NPC association and native globals");
        Fresh(); begin.OnEnter(); plugin.Tick(true);
        Check(Clean() && !npc.HasPlayerLocked && npc.TalkingPlayer == null && player.TalkPartner == null
            && !player.IsTalking && !Minimap.Instance.TemporarilyPreventMinimap && !GameManager.Instance.MainCameraController.manual,
            "session reset releases locked NPC association and native globals");
        Console.WriteLine("NPC-LOCKS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
