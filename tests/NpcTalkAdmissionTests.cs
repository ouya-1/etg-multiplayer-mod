using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static Action beforeDestroy;
        public static void Destroy(Object value) { if (beforeDestroy != null) beforeDestroy(); value.destroyed = true; }
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
    }
    public class GameObject : Object { public bool activeInHierarchy = true; }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Dictionary<Type, object> components = new Dictionary<Type, object>();
        public T GetComponent<T>() where T : class { object value; return components.TryGetValue(typeof(T), out value) ? value as T : null; }
    }
}
public class BraveBehaviour : UnityEngine.Component
{
    public int events;
    public string lastEvent;
    public Action onEvent;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SendPlaymakerEvent(string name) { events++; lastEvent = name; if (onEvent != null) onEvent(); }
}
public sealed class PlayerController
{
    public bool IsPrimaryPlayer = true, WasTalkingThisFrame, IsTalking;
    public int PlayerIDX;
    public TalkDoerLite TalkPartner;
}
public sealed class GameManager
{
    public enum LevelOverrideState { NONE, FOYER }
    public static GameManager Instance = new GameManager();
    public object Dungeon = new object(), LastUsedInputDeviceForConversation;
    public bool IsFoyer;
    public LevelOverrideState CurrentLevelOverrideState;
}
public sealed class FoyerCharacterSelectFlag : UnityEngine.Component
{
    public bool selected = true;
    public Action callback;
    public bool CanBeSelected() { if (callback != null) callback(); return selected; }
}
public sealed class EncounterTrackable : UnityEngine.Component {}
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int encounters;
    public Action callback;
    public void HandleEncounteredObject(EncounterTrackable value) { encounters++; if (callback != null) callback(); }
}
public sealed class BraveInput
{
    public sealed class Actions { public object Device = new object(); }
    public Actions ActiveActions = new Actions();
    public static BraveInput instance = new BraveInput();
    public static BraveInput GetInstanceForPlayer(int index) { return instance; }
}
public static class AkSoundEngine { public static int calls; public static void PostEvent(string name, object value) { calls++; } }
public partial class TalkDoerLite : BraveBehaviour
{
    public enum TalkingState { None, Passive, Conversation }
    public bool PreventCoopInteraction, IsInteractable = true, ForceNonInteractable, PreventInteraction, HasPlayerLocked;
    public TalkingState m_talkingState;
    public UnityEngine.Component m_extantOverheadUIElement;
    public int m_numTimesSpokenTo;
    private PlayerController m_talkingPlayer;
    public TalkingState State { get { return m_talkingState; } set { m_talkingState = value; } }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnDisable() {}
    public void SimulateDisable() { gameObject.activeInHierarchy = false; OnDisable(); }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true, IsClient, admitted = true;
        public uint sessionEpoch = 3;
        public int myFloor = 2, hostFloorCounter = 2, errors;
        public PlayerController localPlayer;
        private bool CanUseLocalNpc(PlayerController player) { return sessionStarted && admitted && player != null && ReferenceEquals(player, localPlayer) && GameManager.Instance != null && GameManager.Instance.Dungeon != null; }
        private void ReportNpcInteractionError(Exception e) { errors++; }
        partial void InstallNpcTalkAdmissionHooks(Harmony harmony);
        public void Install(Harmony harmony) { InstallNpcTalkAdmissionHooks(harmony); }
        public void Ready() { npcTalkAdmissionReady = true; }
        public void NotReady() { npcTalkAdmissionReady = false; }
        public static bool ContextClear() { return npcTalkAdmission == null; }
    }
}
internal static class NpcTalkAdmissionTests
{
    private static int checks, failures;
    private static EtgMultiplayer.EtgMultiplayerPlugin plugin;
    private static PlayerController player;
    private static TalkDoerLite npc;
    private static void Check(bool value, string name)
    {
        checks++; if (!value) failures++;
        Console.WriteLine((value ? "PASS " : "FAIL ") + name);
    }
    private static void Fresh()
    {
        GameManager.Instance = new GameManager();
        GameStatsManager.Instance = new GameStatsManager();
        UnityEngine.Object.beforeDestroy = null;
        player = new PlayerController();
        npc = new TalkDoerLite();
        plugin = new EtgMultiplayer.EtgMultiplayerPlugin { localPlayer = player };
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = plugin;
        plugin.Ready();
        Check(EtgMultiplayer.EtgMultiplayerPlugin.ContextClear(), "previous call released exact thread context");
    }
    private static void Encounter(Action callback)
    {
        npc.components[typeof(EncounterTrackable)] = new EncounterTrackable();
        GameStatsManager.Instance.callback = callback;
    }
    private static void ThrowingCall(string name)
    {
        bool thrown = false;
        try { npc.Interact(player); } catch (InvalidOperationException e) { thrown = e.Message == "native-fault"; }
        Check(thrown, name + " preserves native exception");
    }
    private static void Rejected(Action action, string name)
    {
        Fresh(); action(); npc.Interact(player);
        Check(npc.events == 0 && npc.TalkingPlayer == null && !player.IsTalking, name);
    }
    public static int Main()
    {
        try { return Run(); }
        catch (Exception e)
        {
            for (int depth = 0; e != null && depth < 8; depth++, e = e.InnerException)
            {
                Console.WriteLine("TEST-ERROR " + e.GetType().FullName + ": " + e.Message);
                Console.WriteLine(e.StackTrace);
            }
            return 2;
        }
    }
    private static int Run()
    {
        Fresh();
        plugin.Install(new Harmony("etgm.npc-talk-admission.fixture"));
        npc.Interact(player);
        Check(npc.events == 1 && npc.lastEvent == "playerInteract" && ReferenceEquals(npc.TalkingPlayer, player)
            && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking, "normal native entry remains associated and emits one event");
        Fresh(); plugin.sessionStarted = false; plugin.admitted = false; npc.Interact(player);
        Check(npc.events == 1, "offline native behavior unchanged");
        Fresh(); EtgMultiplayer.EtgMultiplayerPlugin.Instance = null; npc.Interact(player);
        Check(npc.events == 1, "absent plugin native behavior unchanged");
        Rejected(delegate { plugin.admitted = false; }, "shared local admission denial precedes native side effects");
        Rejected(delegate { plugin.NotReady(); }, "incomplete hook installation refuses active entry");
        Rejected(delegate { plugin.localPlayer = new PlayerController(); }, "foreign player denied");
        Rejected(delegate { GameManager.Instance.Dungeon = null; }, "missing dungeon denied");
        Rejected(delegate { npc.gameObject.activeInHierarchy = false; }, "inactive NPC denied");
        Rejected(delegate { npc.ForceNonInteractable = true; }, "forced unavailable NPC denied");
        Rejected(delegate { npc.PreventInteraction = true; }, "prevent-interaction NPC denied");
        Rejected(delegate { npc.IsInteractable = false; }, "native unavailable NPC unchanged");
        Rejected(delegate { npc.m_talkingState = TalkDoerLite.TalkingState.Conversation; }, "native conversation state unchanged");
        Rejected(delegate { GameManager.Instance.IsFoyer = true; player.WasTalkingThisFrame = true; }, "native foyer same-frame gate unchanged");
        Rejected(delegate { npc.PreventCoopInteraction = true; player.IsPrimaryPlayer = false; }, "native coop restriction unchanged");
        Fresh(); player.TalkPartner = new TalkDoerLite(); player.IsTalking = true; npc.Interact(player);
        Check(npc.events == 0 && player.TalkPartner != npc && player.IsTalking, "foreign conversation association retained");
        Fresh(); TalkDoerLite oldNpc = new TalkDoerLite(); oldNpc.TalkingPlayer = player; oldNpc.m_talkingState = TalkDoerLite.TalkingState.Passive;
        oldNpc.SimulateDisable();
        Check(oldNpc.TalkingPlayer == null && player.TalkPartner == null && !player.IsTalking, "deactivated unlocked NPC releases player talk partner on OnDisable");
        npc.Interact(player);
        Check(npc.events == 1 && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking, "player can interact with new NPC after old unlocked NPC disabled");
        Fresh(); oldNpc = new TalkDoerLite(); oldNpc.TalkingPlayer = player; oldNpc.HasPlayerLocked = true; oldNpc.SimulateDisable();
        Check(ReferenceEquals(oldNpc.TalkingPlayer, player) && ReferenceEquals(player.TalkPartner, oldNpc), "OnDisable leaves locked conversation to conversation lock owner");
        npc.Interact(player);
        Check(npc.events == 0 && ReferenceEquals(player.TalkPartner, oldNpc), "locked foreign talk partner still blocks unrelated NPC interaction");
        Fresh(); oldNpc = new TalkDoerLite(); oldNpc.TalkingPlayer = player; oldNpc.m_talkingState = TalkDoerLite.TalkingState.Conversation;
        oldNpc.gameObject.activeInHierarchy = false; npc.Interact(player);
        Check(npc.events == 1 && oldNpc.TalkingPlayer == null && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking,
            "inactive unlocked stale talk partner self-heals on new NPC interaction");
        Fresh(); oldNpc = new TalkDoerLite(); oldNpc.TalkingPlayer = player; oldNpc.m_talkingState = TalkDoerLite.TalkingState.Passive;
        npc.Interact(player);
        Check(npc.events == 1 && oldNpc.TalkingPlayer == null && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking,
            "active unlocked passive talk partner yields to new NPC interaction");
        Fresh(); oldNpc = new TalkDoerLite(); player.TalkPartner = oldNpc; player.IsTalking = true; oldNpc.destroyed = true;
        npc.Interact(player);
        Check(npc.events == 1 && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking,
            "destroyed stale talk partner self-heals on new NPC interaction");
        Fresh(); oldNpc = new TalkDoerLite(); oldNpc.TalkingPlayer = player; oldNpc.HasPlayerLocked = true; oldNpc.m_talkingState = TalkDoerLite.TalkingState.Passive;
        npc.Interact(player);
        Check(npc.events == 0 && ReferenceEquals(oldNpc.TalkingPlayer, player) && ReferenceEquals(player.TalkPartner, oldNpc),
            "active locked foreign partner remains protected");
        Fresh(); player.IsTalking = true; npc.Interact(player);
        Check(npc.events == 1 && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking,
            "orphan player IsTalking without TalkPartner self-heals on NPC interaction");
        Fresh(); oldNpc = new TalkDoerLite(); oldNpc.TalkingPlayer = player; oldNpc.m_talkingState = TalkDoerLite.TalkingState.None;
        npc.Interact(player);
        Check(npc.events == 1 && oldNpc.TalkingPlayer == null && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking,
            "active unlocked idle talk partner yields to new NPC interaction");
        Fresh(); oldNpc = new TalkDoerLite(); oldNpc.TalkingPlayer = player; npc.TalkingPlayer = player;
        Check(oldNpc.TalkingPlayer == null && ReferenceEquals(npc.TalkingPlayer, player) && ReferenceEquals(player.TalkPartner, npc) && player.IsTalking,
            "direct TalkingPlayer assignment releases previous unlocked partner");
        Fresh(); PlayerController other = new PlayerController(); npc.TalkingPlayer = other; npc.Interact(player);
        Check(npc.events == 0 && ReferenceEquals(npc.TalkingPlayer, other) && other.IsTalking, "another player cannot lose NPC association");
        Fresh(); npc.TalkingPlayer = player; npc.m_talkingState = TalkDoerLite.TalkingState.Passive; npc.Interact(player);
        Check(npc.events == 1 && player.IsTalking, "same-pair passive conversation can enter native interaction");
        Fresh(); GameManager.Instance.IsFoyer = true;
        npc.components[typeof(FoyerCharacterSelectFlag)] = new FoyerCharacterSelectFlag { selected = false };
        npc.Interact(player); Check(npc.events == 0 && npc.TalkingPlayer == null, "native unselectable foyer character unchanged");
        Fresh(); GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.FOYER;
        npc.Interact(player); Check(ReferenceEquals(GameManager.Instance.LastUsedInputDeviceForConversation, BraveInput.instance.ActiveActions.Device), "native foyer input-device record unchanged");
        Action[] invalidations = {
            delegate { plugin.admitted = false; }, delegate { plugin.sessionEpoch++; },
            delegate { plugin.hostFloorCounter++; }, delegate { GameManager.Instance.Dungeon = new object(); },
            delegate { plugin.localPlayer = new PlayerController(); }, delegate { plugin.sessionStarted = false; },
            delegate { EtgMultiplayer.EtgMultiplayerPlugin.Instance = new EtgMultiplayer.EtgMultiplayerPlugin { localPlayer = player }; },
            delegate { npc.IsInteractable = false; }, delegate { npc.gameObject.activeInHierarchy = false; }
        };
        for (int i = 0; i < invalidations.Length; i++)
        {
            Fresh(); Encounter(invalidations[i]); npc.Interact(player);
            Check(npc.events == 0 && npc.TalkingPlayer == null && player.TalkPartner == null && !player.IsTalking,
                "encounter callback invalidation cancels before event and releases new association " + i);
        }
        Fresh(); plugin.IsClient = true; Encounter(delegate { plugin.myFloor++; }); npc.Interact(player);
        Check(npc.events == 0 && !player.IsTalking, "client floor also revalidated");
        Fresh(); GameManager.Instance.IsFoyer = true;
        npc.components[typeof(FoyerCharacterSelectFlag)] = new FoyerCharacterSelectFlag { callback = delegate { plugin.sessionEpoch++; } };
        Encounter(delegate {}); npc.Interact(player);
        Check(npc.events == 0 && GameStatsManager.Instance.encounters == 0 && npc.m_numTimesSpokenTo == 0,
            "pre-association callback invalidation returns before encounter and marker");
        Fresh(); npc.m_extantOverheadUIElement = new UnityEngine.Component();
        UnityEngine.Object.beforeDestroy = delegate { plugin.sessionEpoch++; };
        Encounter(delegate {}); npc.Interact(player);
        Check(npc.events == 0 && GameStatsManager.Instance.encounters == 0 && !player.IsTalking, "overhead cleanup callback invalidation cannot run encounter");
        Fresh(); Encounter(delegate { if (GameStatsManager.Instance.encounters == 1) npc.Interact(player); }); npc.Interact(player);
        Check(npc.events == 1 && GameStatsManager.Instance.encounters == 1, "recursive native interaction cannot duplicate event or encounter");
        Fresh(); TalkDoerLite nested = new TalkDoerLite(); Encounter(delegate { nested.Interact(player); }); npc.Interact(player);
        Check(npc.events == 1 && nested.events == 0 && ReferenceEquals(player.TalkPartner, npc), "different NPC reentry cannot steal player");
        Fresh(); Encounter(delegate { throw new InvalidOperationException("native-fault"); });
        ThrowingCall("pre-event encounter fault");
        Check(npc.events == 0 && !player.IsTalking && npc.TalkingPlayer == null, "pre-event fault releases owned association");
        Fresh(); npc.TalkingPlayer = player; Encounter(delegate { throw new InvalidOperationException("native-fault"); });
        ThrowingCall("existing association encounter fault");
        Check(player.IsTalking && ReferenceEquals(npc.TalkingPlayer, player), "existing same-pair association not cleared on fault");
        Fresh(); npc.onEvent = delegate { throw new InvalidOperationException("native-fault"); };
        ThrowingCall("event fault");
        Check(npc.events == 1 && player.IsTalking && ReferenceEquals(player.TalkPartner, npc), "event fault never force-ends or retries possible payment");
        Fresh(); Encounter(delegate { npc.SendPlaymakerEvent("external-conversation"); }); npc.Interact(player);
        Check(npc.events == 1 && npc.lastEvent == "external-conversation" && player.IsTalking, "callback direct native event takes ownership without duplicate continuation");
        Fresh(); Encounter(delegate { player.IsTalking = false; }); npc.Interact(player);
        Check(npc.events == 0 && npc.TalkingPlayer == null, "callback-cleared native talking flag cannot dispatch continuation");
        Fresh(); Encounter(delegate { npc.SendPlaymakerEvent("external-conversation"); throw new InvalidOperationException("native-fault"); });
        ThrowingCall("external event then fault");
        Check(player.IsTalking && npc.events == 1, "external event ownership survives callback fault");
        Fresh(); Encounter(delegate { npc.TalkingPlayer = player; plugin.sessionEpoch++; }); npc.Interact(player);
        Check(npc.events == 0 && player.IsTalking && ReferenceEquals(npc.TalkingPlayer, player), "same-pair setter replacement relinquishes cleanup ownership");
        Fresh(); other = new PlayerController(); Encounter(delegate { npc.TalkingPlayer = other; }); npc.Interact(player);
        Check(npc.events == 0 && ReferenceEquals(npc.TalkingPlayer, other) && other.IsTalking, "replacement player association retained");
        Fresh(); nested = new TalkDoerLite(); Encounter(delegate { nested.TalkingPlayer = player; }); npc.Interact(player);
        Check(npc.events == 0 && ReferenceEquals(player.TalkPartner, nested), "new NPC association retained without continuation");
        Fresh(); Encounter(delegate { npc.onEvent = delegate { plugin.admitted = false; }; }); npc.Interact(player);
        Check(npc.events == 1 && player.IsTalking, "post-dispatch invalidation does not clear native conversation");
        Fresh(); npc.m_numTimesSpokenTo = 1; Encounter(delegate { throw new Exception("not-called"); }); npc.Interact(player);
        Check(npc.events == 1 && GameStatsManager.Instance.encounters == 0 && npc.m_numTimesSpokenTo == 2, "native first-encounter count semantics unchanged");
        Fresh(); npc.m_extantOverheadUIElement = new UnityEngine.Component();
        UnityEngine.GameObject overhead = npc.m_extantOverheadUIElement.gameObject; npc.Interact(player);
        Check(overhead.destroyed && npc.m_extantOverheadUIElement == null && npc.events == 1, "native overhead cleanup preserved");
        Fresh();
        MethodInfo send = AccessTools.Method(typeof(TalkDoerLite), "SendPlaymakerEvent", new[] { typeof(string) });
        MethodInfo setter = AccessTools.PropertySetter(typeof(TalkDoerLite), "TalkingPlayer");
        var malformed = new[] { new CodeInstruction(OpCodes.Callvirt, send), new CodeInstruction(OpCodes.Callvirt, send),
            new CodeInstruction(OpCodes.Callvirt, setter) };
        bool rejected = false;
        try { EtgMultiplayer.EtgMultiplayerPlugin.NpcTalkAdmissionTranspiler(malformed,
            new DynamicMethod("probe", typeof(void), Type.EmptyTypes).GetILGenerator(), AccessTools.Method(typeof(TalkDoerLite), "Interact")); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "ambiguous native event call layout rejected");
        Check(EtgMultiplayer.EtgMultiplayerPlugin.ContextClear(), "last context cleared");
        Console.WriteLine("NPC-TALK checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
