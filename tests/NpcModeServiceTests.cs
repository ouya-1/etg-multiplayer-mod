using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static implicit operator bool(Object value) { return value != null; } }
    public class Transform {}
    public class GameObject : Object
    {
        public string name;
        public object component;
        public GameObject gameObject { get { return this; } }
        public T GetComponent<T>() where T : class { return component as T; }
    }
    public struct Vector2 { public static float Distance(Vector2 first, Vector2 second) { return 0f; } }
    public struct Vector3 { public Vector3(float horizontal, float vertical, float depth) {} }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public static class Debug { public static void LogError(string message) { throw new Exception(message); } }
}
public sealed class Sprite { public Vector2 WorldCenter; }
public sealed class Consumables { public int Currency = 80, KeyBullets = 3; }
public sealed class HealthHaver
{
    public float Armor, health = 3f, maximum = 3f;
    public float GetCurrentHealth() { return health; }
    public float GetMaxHealth() { return maximum; }
    public void ForceSetCurrentHealth(float value) { health = value; }
    public void SetHealthMaximum(float value) { maximum = value; }
}
public sealed class PlayerController : UnityEngine.Object
{
    public Consumables carriedConsumables = new Consumables();
    public HealthHaver healthHaver = new HealthHaver();
    public int Blanks = 2, effects, inputClears;
    public bool ForceZeroHealthState, IsTalking, inputLocked = true;
    public TalkDoerLite TalkPartner;
    public Sprite sprite = new Sprite();
    public Transform transform = new Transform();
    public void ClearInputOverride(string reason) { inputLocked = false; inputClears++; }
    public void PlayEffectOnActor(GameObject effect, Vector3 offset) { effects++; }
}
public enum TrackedStats { META_CURRENCY }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public float credits = 100f;
    public int clears, writes;
    public bool rainbowRunToggled, isTurboMode;
    public float GetPlayerStatValue(TrackedStats stat) { return credits; }
    public void ClearStatValueGlobal(TrackedStats stat) { clears++; credits = 0f; }
    public void SetStat(TrackedStats stat, float value) { writes++; credits = value; }
}
public static class BraveMathCollege { public static float QuantizeFloat(float value, float step) { return value; } }
public static class BraveResources { public static object Load(string path) { return new GameObject(); } }
public static class AkSoundEngine { public static void PostEvent(string name, object owner) {} }
public sealed class GameOptions
{
    public StringTableManager.GungeonSupportedLanguages CurrentLanguage;
    public static void Save() {}
}
public static class StringTableManager { public enum GungeonSupportedLanguages { ENGLISH } }
public sealed class GameManager
{
    public enum LevelOverrideState { NONE, FOYER }
    public static GameManager Instance = new GameManager();
    public static GameOptions Options = new GameOptions();
    public bool IsFoyer = true;
    public LevelOverrideState CurrentLevelOverrideState = LevelOverrideState.FOYER;
    public CameraController MainCameraController = new CameraController();
}
public sealed class CameraController
{
    public bool manual = true;
    public void SetManualControl(bool manualControl) { manual = manualControl; }
}
public sealed class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public bool DoFinalNonFadedLayer = true;
    public int lerps;
    public void LerpToLetterbox(float duration, float amount) { lerps++; }
}
public sealed class Minimap { public static Minimap Instance = new Minimap(); public bool TemporarilyPreventMinimap = true; }
public sealed class PauseMenuController
{
    public int reveals;
    public void ForceRevealMetaCurrencyPanel() { reveals++; }
}
public sealed class LocalizedLabel { public string ForceGetLocalizedValue(string key) { return key; } }
public sealed class UINotificationController
{
    public enum NotificationColor { SILVER }
    public int calls;
    public string header, description;
    public bool shownAfterEnd;
    public void DoCustomNotification(string title, string detail, object collection, int spriteId,
        NotificationColor notifyColor = NotificationColor.SILVER, bool allowQueueing = false, bool forceSingleLine = false)
    {
        calls++; header = title; description = detail;
        shownAfterEnd = GameUIRoot.Instance.coreVisible && !GameManager.Instance.MainCameraController.manual;
    }
}
public sealed class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public UINotificationController notificationController = new UINotificationController();
    public GameObject PauseMenuPanel = new GameObject { component = new PauseMenuController() };
    public LocalizedLabel FoyerAmmonomiconLabel = new LocalizedLabel();
    public bool lowerVisible, coreVisible;
    public void ToggleLowerPanels(bool targetVisible, bool permanent, string reason) { lowerVisible = targetVisible; }
    public void ShowCoreUI(string reason) { coreVisible = true; }
}
public static class TextBoxManager
{
    public static int clears;
    public static void ClearTextBox(Transform target) { clears++; }
}
public partial class TalkDoerLite : UnityEngine.Object
{
    public enum TalkingState { None, Conversation }
    public TalkingState State = TalkingState.Conversation;
    public Sprite sprite = new Sprite();
    public Transform speakPoint = new Transform();
    public float conversationBreakRadius = 5f;
    public bool HasPlayerLocked = true, IsTalking = true, SuppressReinteractDelay, ForceNonInteractable, SuppressClear;
    private PlayerController m_talkingPlayer;
    public PlayerController CompletedTalkingPlayer;
    public int closes;
    public void CloseTextBox(bool overrideZombieBoxes) { closes++; }
}
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }

namespace HutongGames.PlayMaker
{
    public sealed class FsmFloat { public float Value; }
    public sealed class FsmBool { public bool Value; }
    public sealed class FsmEvent
    {
        public string Name;
        public FsmEvent(string name) { Name = name; }
    }
    public sealed class FsmState
    {
        public string Name;
        public FsmStateAction[] Actions;
        public Dictionary<string, string> Transitions = new Dictionary<string, string>();
    }
    public sealed class Fsm
    {
        public string Name = "Foyer FSM";
        public GameObject Owner;
        public FsmState ActiveState, PreviousActiveState;
        public Dictionary<string, FsmState> States = new Dictionary<string, FsmState>();
        public List<string> Events = new List<string>();
        public List<string> Visited = new List<string>();
        public void Enter(string name)
        {
            PreviousActiveState = ActiveState;
            ActiveState = States[name];
            Visited.Add(name);
            foreach (FsmStateAction action in ActiveState.Actions)
            {
                action.Owner = Owner; action.Fsm = this; action.State = ActiveState;
                action.OnEnter();
            }
        }
        public void Event(FsmEvent value) { if (value != null) Event(value.Name); }
        public void Event(string name)
        {
            Events.Add(name);
            string target;
            if (name == "RESTART") Enter("Idle");
            else if (ActiveState.Transitions.TryGetValue(name, out target)) Enter(target);
        }
    }
    public class FsmStateAction
    {
        public GameObject Owner;
        public Fsm Fsm;
        public FsmState State;
        public int finishes;
        public virtual void OnEnter() {}
        public void Finish()
        {
            finishes++;
            if (ReferenceEquals(State, Fsm.ActiveState)) Fsm.Event("FINISHED");
        }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    public partial class TakeConsumable : FsmStateAction
    {
        public BravePlayMakerUtility.ConsumableType consumableType = BravePlayMakerUtility.ConsumableType.MetaCurrency;
        public FsmFloat amount = new FsmFloat { Value = 6f };
        public FsmEvent success = new FsmEvent("FINISHED"), failure = new FsmEvent("no");
    }
    public partial class EndConversation : FsmStateAction
    {
        public FsmBool killZombieTextBoxes = new FsmBool(), doNotLerpCamera = new FsmBool(),
            suppressReinteractDelay = new FsmBool(), suppressFurtherInteraction = new FsmBool();
    }
    public partial class SetExoticPlayerFlag : FsmStateAction
    {
        public FsmBool SetGunGameTrue = new FsmBool(), SetChallengeModTrue = new FsmBool(),
            SetMegaChallengeModeTrue = new FsmBool(), ToggleTurboMode = new FsmBool(), ToggleRainbowRun = new FsmBool();
        public static void SetGunGame(bool doEffects) { throw new NotSupportedException("Gun Game is outside this fixture"); }
    }
    public sealed class DialogueBox : FsmStateAction { public TalkDoerLite AlternativeTalker; }
    public sealed class TestCoopMode : FsmStateAction { [MethodImpl(MethodImplOptions.NoInlining)] public override void OnEnter() {} }
    public static partial class BravePlayMakerUtility {}
}
public class ShopItemController { [MethodImpl(MethodImplOptions.NoInlining)] public void Interact(PlayerController player) {} }
public class BasicInteractItemGiver
{
    public bool m_pickedUp;
    public object m_room;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Interact(PlayerController player) {}
}
public class CrestDoorController { [MethodImpl(MethodImplOptions.NoInlining)] public void Interact(PlayerController player) {} }
public class GunberMuncherController { [MethodImpl(MethodImplOptions.NoInlining)] public void TossPlayerEquippedGun(PlayerController player) {} }
public class WitchCauldronController { [MethodImpl(MethodImplOptions.NoInlining)] public void TossPlayerEquippedGun(PlayerController player) {} }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool HasManualPeer, sessionStarted, hosting;
        private static readonly FieldInfo NpcGiverPicked = AccessTools.Field(typeof(BasicInteractItemGiver), "m_pickedUp");
        private static readonly FieldInfo NpcGiverRoom = AccessTools.Field(typeof(BasicInteractItemGiver), "m_room");
        public void Install(Harmony harmony) { InstallNpcInteractionHooks(harmony); }
        public static bool NpcInteractionPrefix() { return true; }
        public static bool NpcEquipmentGiverPrefix() { return true; }
        public static bool NpcOldManCoopPrefix() { return true; }
    }
}
internal static class NpcModeServiceTests
{
    private sealed class CompleteDialogue : FsmStateAction { public override void OnEnter() { Finish(); } }
    private static int checks, failures;
    private static EtgMultiplayer.EtgMultiplayerPlugin plugin;
    private static PlayerController player;
    private static TalkDoerLite npc;
    private static Fsm fsm;
    private static TakeConsumable payment;
    private static string paymentState;

    private static void Check(bool passed, string name)
    {
        checks++;
        if (!passed) failures++;
        Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
    }
    private static void AddState(string name, FsmStateAction action, string finishedTarget)
    {
        FsmState state = new FsmState { Name = name, Actions = new FsmStateAction[] { action } };
        if (finishedTarget != null) state.Transitions.Add("FINISHED", finishedTarget);
        fsm.States.Add(name, state);
    }
    private static void Fresh(bool mega)
    {
        GameManager.Instance = new GameManager();
        GameStatsManager.Instance = new GameStatsManager();
        GameUIRoot.Instance = new GameUIRoot();
        Pixelator.Instance = new Pixelator();
        Minimap.Instance = new Minimap();
        TextBoxManager.clears = 0;
        ChallengeManager.ChallengeModeType = mega ? ChallengeModeType.ChallengeMode : ChallengeModeType.None;
        plugin = new EtgMultiplayer.EtgMultiplayerPlugin { HasManualPeer = true, sessionStarted = false };
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = plugin;
        player = new PlayerController();
        npc = new TalkDoerLite { TalkingPlayer = player };
        fsm = new Fsm { Owner = new GameObject { name = "NPC_Daisuke", component = npc } };
        paymentState = mega ? "Take Metas 2" : "Take Metas";
        string suffix = mega ? " 2" : "";
        payment = new TakeConsumable();
        AddState(paymentState, payment, "Be Blessed" + suffix);
        fsm.States[paymentState].Transitions.Add("no", "Not Enough minerals");
        AddState("Be Blessed" + suffix, new CompleteDialogue(), "Cast" + suffix);
        AddState("Cast" + suffix, new CompleteDialogue(), "Set Gun Mode" + suffix);
        AddState("Set Gun Mode" + suffix, new SetExoticPlayerFlag {
            SetChallengeModTrue = new FsmBool { Value = !mega }, SetMegaChallengeModeTrue = new FsmBool { Value = mega } }, null);
        AddState("Not Enough minerals", new DialogueBox(), null);
        AddState("Greeting", new DialogueBox(), null);
        AddState("Idle", new EndConversation(), null);
    }
    private static void CheckBlocked(string name)
    {
        float credits = GameStatsManager.Instance.credits;
        ChallengeModeType mode = ChallengeManager.ChallengeModeType;
        fsm.Enter(paymentState);
        Check(GameStatsManager.Instance.credits == credits && GameStatsManager.Instance.writes == 0
            && GameStatsManager.Instance.clears == 0, name + " no debit or refund");
        Check(ChallengeManager.ChallengeModeType == mode && player.effects == 0
            && !fsm.Visited.Contains("Be Blessed") && !fsm.Visited.Contains("Be Blessed 2"), name + " no success chain or local mode change");
        Check(fsm.ActiveState.Name == "Idle" && fsm.Events[0] == "RESTART" && payment.finishes == 0,
            name + " RESTART enters Idle without finishing payment");
        Check(npc.TalkingPlayer == null && !npc.IsTalking && !npc.HasPlayerLocked && npc.CompletedTalkingPlayer == player
            && player.TalkPartner == null && !player.IsTalking && !player.inputLocked && player.inputClears == 1,
            name + " extracted EndConversation releases native conversation association and input");
        Check(GameUIRoot.Instance.coreVisible && GameUIRoot.Instance.lowerVisible && npc.closes == 1
            && !Minimap.Instance.TemporarilyPreventMinimap && !GameManager.Instance.MainCameraController.manual
            && !Pixelator.Instance.DoFinalNonFadedLayer && TextBoxManager.clears == 1,
            name + " extracted EndConversation restores UI camera and text");
        UINotificationController notice = GameUIRoot.Instance.notificationController;
        Check(notice.calls == 1 && notice.header.Contains("房主") && notice.description.Contains("无需支付")
            && notice.shownAfterEnd, name + " host prompt after conversation cleanup");
    }
    private static void CheckAllowed(string name, bool mega)
    {
        fsm.Enter(paymentState);
        Check(GameStatsManager.Instance.credits == 100f - payment.amount.Value && GameStatsManager.Instance.writes == 1
            && GameStatsManager.Instance.clears == 1, name + " native payment executes once");
        Check(ChallengeManager.ChallengeModeType == (mega ? ChallengeModeType.ChallengeMegaMode : ChallengeModeType.ChallengeMode)
            && player.effects == 1 && payment.finishes == 1, name + " extracted native success action executes");
        Check(GameUIRoot.Instance.notificationController.calls == 0 && !fsm.Events.Contains("RESTART"), name + " no client cancellation");
    }
    public static int Main()
    {
        try { return Run(); }
        catch (Exception error) { Console.WriteLine("TEST-ERROR " + error); return 2; }
    }
    private static int Run()
    {
        Fresh(false);
        plugin.Install(new Harmony("etgm.npc-mode-services.fixture"));
        Patches patches = Harmony.GetPatchInfo(AccessTools.DeclaredMethod(typeof(TakeConsumable), "OnEnter"));
        Check(patches != null && patches.Prefixes.Count == 1, "actual NPC installer attaches payment prefix");
        foreach (bool mega in new bool[] { false, true })
        {
            string mode = mega ? "mega" : "normal";
            foreach (bool started in new bool[] { false, true })
            {
                Fresh(mega); plugin.sessionStarted = started;
                CheckBlocked(mode + " client sessionStarted=" + started);
            }
            Fresh(mega); fsm.Owner.name += "(Clone)"; payment.amount.Value = 1f;
            CheckBlocked(mode + " cloned NPC discounted price");
            Fresh(mega); GameStatsManager.Instance.credits = 0f;
            CheckBlocked(mode + " client with no credits");
            Fresh(mega); plugin.HasManualPeer = false; plugin.hosting = true;
            CheckAllowed(mode + " host before session", mega);
            Fresh(mega); plugin.HasManualPeer = false; plugin.hosting = true; plugin.sessionStarted = true;
            CheckAllowed(mode + " host during session", mega);
            Fresh(mega); plugin.HasManualPeer = false;
            CheckAllowed(mode + " single player", mega);
            Fresh(mega); EtgMultiplayer.EtgMultiplayerPlugin.Instance = null;
            CheckAllowed(mode + " absent plugin", mega);
            Fresh(mega); fsm.Owner.name = "NPC_Sorceress";
            CheckAllowed(mode + " other personal NPC payment", mega);
            Fresh(mega); fsm.Owner.name = "NPC_Daisuke_Visitor";
            CheckAllowed(mode + " similar owner name", mega);
            Fresh(mega); fsm.Name = "Dungeon FSM";
            CheckAllowed(mode + " other FSM", mega);
            Fresh(mega); GameManager.Instance.IsFoyer = false;
            CheckAllowed(mode + " outside foyer", mega);
            Fresh(mega);
            FsmState otherState = fsm.States[paymentState];
            fsm.States.Remove(paymentState); paymentState = "Other Payment";
            otherState.Name = paymentState; fsm.States.Add(paymentState, otherState);
            CheckAllowed(mode + " other state", mega);
            Fresh(mega); plugin.HasManualPeer = false; GameStatsManager.Instance.credits = 0f;
            fsm.Enter(paymentState);
            Check(fsm.ActiveState.Name == "Not Enough minerals" && GameStatsManager.Instance.writes == 0
                && player.effects == 0 && GameUIRoot.Instance.notificationController.calls == 0,
                mode + " original insufficient funds branch preserved");
        }
        Fresh(false); fsm.Enter("Greeting");
        Check(fsm.ActiveState.Name == "Greeting" && npc.TalkingPlayer == player && GameStatsManager.Instance.writes == 0
            && GameUIRoot.Instance.notificationController.calls == 0, "ordinary explanation is not globally blocked");
        Fresh(false); plugin.HasManualPeer = false; fsm.Enter(paymentState);
        float earlierCredits = GameStatsManager.Instance.credits;
        ChallengeModeType earlierMode = ChallengeManager.ChallengeModeType;
        Fresh(false);
        GameStatsManager.Instance.credits = earlierCredits;
        ChallengeManager.ChallengeModeType = earlierMode;
        CheckBlocked("joining after earlier single-player payment preserves prior debit and mode");
        Console.WriteLine("NPC-MODE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
