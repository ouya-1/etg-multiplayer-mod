using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static GameObject Instantiate(GameObject source, Vector3 position, Quaternion rotation)
        { return ((PickupObject)source.component).Clone().gameObject; }
        public static void Destroy(Object target) { if (target != null) target.destroyed = true; }
    }
    public struct Vector3 { public static Vector3 zero; }
    public struct Vector2 { public float x, y; }
    public struct Quaternion { public static Quaternion identity; }
    public class Transform : Object { public Vector3 position; }
    public class GameObject : Object
    {
        public string name;
        public bool activeInHierarchy = true;
        public object component;
        public object extra;
        public T GetComponent<T>() where T : class { return component as T ?? extra as T; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Component() { gameObject = new GameObject { component = this }; }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
}
#if !NPC_RESPONSES
namespace HutongGames.PlayMaker
{
    public class FsmBool { public bool Value { get; set; } }
    public class FsmEvent { public string Name; }
    public class FsmState { public string Name; }
    public class Fsm
    {
        public string Name;
        public List<FsmEvent> events = new List<FsmEvent>();
        public void Event(FsmEvent value) { events.Add(value); }
    }
    public class FsmStateAction
    {
        public UnityEngine.GameObject Owner;
        public Fsm Fsm;
        public FsmState State;
        public int finishes;
        public void Finish() { finishes++; }
        public virtual void OnEnter() { }
    }
}
namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { } }
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string n)
        { return t.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
        public static MethodInfo Method(Type t, string n, Type[] args = null)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            return args == null ? t.GetMethod(n, flags) : t.GetMethod(n, flags, null, args, null);
        }
    }
}
#endif
namespace HutongGames.PlayMaker.Actions
{
    public class TestCoopMode : FsmStateAction
    {
        public FsmEvent isTrue, isFalse;
        public override void OnEnter() { }
    }
}
namespace Dungeonator
{
    public class Dungeon : UnityEngine.Object
    {
        public int starts;
        public void StartCoroutine(IEnumerator r) { starts++; r.MoveNext(); }
    }
    public class RoomHandler
    {
        public int deregisters;
        public void DeregisterInteractable(object o) { deregisters++; }
    }
}
public class HealthHaver { public bool IsDead, HasCrest; }
public enum PlayerInputState { AllInput, NoInput }
public class SpeculativeRigidbody : Component
{
    public Component gameActor;
    public Vector2 Velocity;
}
public class CollisionData { }
public static class BraveTime { public static float DeltaTime = 0.3f; }
public static class GlobalDungeonData { public enum ValidTilesets { CATHEDRALGEON } }
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public int fades;
    public void FadeToBlack(float duration) { fades++; }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public class PlayerController : Component
{
#if NPC_RESPONSES
    public TalkDoerLite TalkPartner;
    public bool IsTalking, SuppressThisClick;
    public int PlayerIDX;
    public Action afterSet;
#endif
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost;
    public bool IsDodgeRolling;
    public PlayerInputState CurrentInputState;
    public GunInventory inventory = new GunInventory();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public HashSet<string> keys = new HashSet<string>();
    public Action afterClear;
    public bool throwInput;
    public void SetInputOverride(string key)
    {
        keys.Add(key); if (throwInput) throw new Exception("input");
#if NPC_RESPONSES
        if (afterSet != null) afterSet();
#endif
    }
    public void ClearInputOverride(string key) { keys.Remove(key); if (afterClear != null) afterClear(); }
}
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public GameType CurrentGameType;
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsLoadingLevel;
    public int saves, loads, leaves;
    public static void DoMidgameSave(GlobalDungeonData.ValidTilesets tileset) { Instance.saves++; }
    public void DelayedLoadCustomLevel(float delay, string level)
    { if (!EtgMultiplayerPlugin.Instance.sessionStarted || !EtgMultiplayerPlugin.Instance.IsClient) loads++; }
    public void DelayedLoadCharacterSelect(float delay, bool unloadGameData, bool doMainMenu) { leaves++; }
}
public class GameUIItemController { public int dims; public void DimItemSprite() { dims++; } public void UndimItemSprite() { dims--; } }
public class GameUIAmmoController { public int dims; public void DimGunSprite() { dims++; } public void UndimGunSprite() { dims--; } }
public class TestBar { public int hides; public bool throwHide; public void HideBar() { hides++; if (throwHide) throw new Exception("hide"); } }
public partial class GameUIRoot : Component
{
    public static GameUIRoot Instance;
    public static bool HasInstance { get { return Instance != null; } }
    private bool m_displayingPlayerConversationOptions, hasSelectedOption;
    private int selectedResponse;
    public bool DisplayingConversationBar { get { return m_displayingPlayerConversationOptions; } }
    public List<GameUIItemController> itemControllers = new List<GameUIItemController> { new GameUIItemController() };
    public List<GameUIAmmoController> ammoControllers = new List<GameUIAmmoController> { new GameUIAmmoController() };
    public TestBar ConversationBar = new TestBar();
    public HashSet<string> panelKeys = new HashSet<string>();
    public IEnumerator running;
    public int stops;
    public bool throwDisplay, throwRoutine, throwStop;
#if NPC_RESPONSES
    public Action afterStop;
#endif
    public void HideCoreUI(string key) { }
    public void ToggleLowerPanels(bool targetVisible, bool permanent, string key)
    { if (targetVisible) panelKeys.Remove(key); else panelKeys.Add(key); }
    public void StartCoroutine(IEnumerator r) { running = r; }
    public void StopCoroutine(IEnumerator r)
    {
        if (throwStop) throw new Exception("stop"); if (running == r) { stops++; running = null; }
#if NPC_RESPONSES
        if (afterStop != null) afterStop();
#endif
    }
    public bool DisplayPlayerConversationOptions(PlayerController player, object module, string first, string second)
    { return DisplayPlayerConversationOptions(player, new string[] { first, second }); }
    public bool DisplayPlayerConversationOptions(PlayerController player, string[] responses)
    {
#if !NPC_RESPONSES
        EtgMultiplayerPlugin.CrestOptionsOpeningPrefix(this);
#endif
        if (throwDisplay) { m_displayingPlayerConversationOptions = true; throw new Exception("display"); }
        return NativeDisplay(player, responses);
    }
    private IEnumerator HandlePlayerConversationResponse(PlayerController interactingPlayer, string[] responses)
    {
        IEnumerator r = Response();
#if !NPC_RESPONSES
        EtgMultiplayerPlugin.CrestOptionsRoutinePostfix(this, ref r);
#endif
        return r;
    }
    private IEnumerator Response() { if (throwRoutine) throw new Exception("routine"); yield return null; }
    public void Select(int index) { selectedResponse = index; hasSelectedOption = true; }
    public void Replace() { m_displayingPlayerConversationOptions = false; DisplayPlayerConversationOptions(GameManager.Instance.PrimaryPlayer, new string[] { "other" }); }
}
public static partial class TextBoxManager
{
    private static IDictionary extantTextBoxMap = new Hashtable();
    public static bool throwShow, throwClear;
    public static bool HasTextBox(Transform point) { return extantTextBoxMap.Contains(point); }
    public static object At(Transform point) { return extantTextBoxMap[point]; }
    public static void Replace(Transform point) { extantTextBoxMap[point] = new object(); }
    public static void ShowStoneTablet(Vector3 pos, Transform point, float time, string text)
    { Replace(point); if (throwShow) throw new Exception("text"); }
    public static void ClearTextBox(Transform point) { if (throwClear) throw new Exception("clear"); extantTextBoxMap.Remove(point); }
    public static void Reset() { extantTextBoxMap.Clear(); throwShow = throwClear = false; }
}
public static class StringTableManager { public static string GetString(string s) { return s; } }
public partial class CrestDoorController : Component
{
    public Transform talkPoint = new Transform();
    public bool isActiveAndEnabled = true;
    public string displayTextKey = "text", acceptOptionKey = "yes", declineOptionKey = "no";
    private bool m_isOpen;
    private HutongGames.PlayMaker.FsmBool m_cryoBool;
    private float m_transitionTime, m_previousTransitionTime;
    public void SetTransition(bool opened, bool? cryo, float time)
    {
        m_isOpen = opened;
        m_cryoBool = cryo.HasValue ? new HutongGames.PlayMaker.FsmBool { Value = cryo.Value } : null;
        m_transitionTime = m_previousTransitionTime = time;
    }
    public bool TransitionReset { get { return m_transitionTime == 0f && m_previousTransitionTime == 0f; } }
    public float TransitionTime { get { return m_transitionTime; } }
    public void Trigger(SpeculativeRigidbody body)
    {
        if (EtgMultiplayerPlugin.CrestTransitionPrefix(this, body))
            HandleGoToCathedral(body, null, null);
    }
    public int opens;
    private IEnumerator Open() { opens++; m_isOpen = true; yield break; }
    private IEnumerator HandleShrineConversation(PlayerController interactor) { yield break; }
    public void Interact(PlayerController p) { }
}
public class PickupObject : Component
{
    public int PickupObjectId;
    public Action<PlayerController> beforePickup;
    public bool reject, throwBefore, throwAfter;
    public virtual PickupObject Clone()
    {
        PickupObject p = (PickupObject)Activator.CreateInstance(GetType());
        p.PickupObjectId = PickupObjectId; p.beforePickup = beforePickup;
        p.reject = reject; p.throwBefore = throwBefore; p.throwAfter = throwAfter;
        return p;
    }
    public virtual void Pickup(PlayerController player)
    {
        bool allowed = !reject && EtgMultiplayerPlugin.Instance.Allowed(player);
        if (!EtgMultiplayerPlugin.Instance.Decision(this, allowed)) return;
        if (beforePickup != null) beforePickup(player);
        if (throwBefore) throw new Exception("before");
        if (this is PassiveItem) player.passiveItems.Add((PassiveItem)this);
        if (this is PlayerItem) player.activeItems.Add((PlayerItem)this);
        if (throwAfter) throw new Exception("after");
    }
}
public class Gun : PickupObject { }
public class PassiveItem : PickupObject { }
public class CathedralCrestItem : PassiveItem { }
public class PlayerItem : PickupObject { public bool ForceAsExtant; }
public class GunInventory
{
    public List<Gun> AllGuns = new List<Gun>();
    public bool reject;
    public Gun AddGunToInventory(Gun g, bool active)
    { if (reject) return null; Gun clone = (Gun)g.Clone(); AllGuns.Add(clone); return clone; }
}
public class EncounterTrackable : Component
{
    public Action action;
    public void HandleEncounter() { if (action != null) action(); }
}
public static class PickupObjectDatabase
{
    public static PickupObject template;
    public static PickupObject GetById(int id) { return template != null && template.PickupObjectId == id ? template : null; }
}
public class BasicInteractItemGiver : Component
{
    private bool m_pickedUp;
    private Dungeonator.RoomHandler m_room = new Dungeonator.RoomHandler();
    public int pickupIdToGive = 1, flagToSetOnAcquisition = 1;
    public bool destroyThisOnAcquisition;
    public object sprite;
    public bool Picked { get { return m_pickedUp; } }
    public int Deregisters { get { return m_room.deregisters; } }
    public void Interact(PlayerController p) { }
}
public class ShopItemController { public void Interact(PlayerController p) { } }
public class GunberMuncherController { public void TossPlayerEquippedGun(PlayerController p) { } }
public class WitchCauldronController { public void TossPlayerEquippedGun(PlayerController p) { } }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int flags;
    public bool throwFlag;
    public void SetFlag(int flag, bool value) { if (throwFlag) throw new Exception("flag"); flags++; }
}
public static class SpriteOutlineManager { public static void RemoveOutlineFromSprite(object sprite) { } }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true, IsClient, localDowned, settlementPending, settlementFinalized;
        public bool ClientRecoveryBlocked, CheckpointLocalBlocked;
        public uint sessionEpoch = 10;
        public int myFloor = 1, hostFloorCounter = 1;
        public int persists;
        public void LogBoth(string s) { }
        public bool PersistClientRecovery() { persists++; return true; }
        public void Install()
        {
#if NPC_RESPONSES
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony("etgm.npc.response.fixture");
            InstallCrestConversationHooks(harmony); InstallNpcResponseHooks(harmony);
#else
            InstallCrestConversationHooks(new HarmonyLib.Harmony()); InstallNpcInteractionHooks(new HarmonyLib.Harmony());
#endif
        }
        public IEnumerator Begin(CrestDoorController d, PlayerController p)
        { IEnumerator r = null; CrestConversationPrefix(d, p, ref r); return r; }
        public void Tick() { TickCrestConversation(); }
        public void Close() { CloseCrestConversation(crestConversation); }
        public bool Allowed(PlayerController p) { return CanUseLocalNpc(p); }
        public bool Decision(PickupObject p, bool allowed) { return RecordNpcPickupDecision(p, allowed); }
        // Scheduling and consumption are exercised by the full CrestState source fixture.
        private bool ScheduleCrestDoorOffering(CrestDoorController door, PlayerController player, CathedralCrestItem item)
        {
            GameManager.Instance.Dungeon.StartCoroutine((IEnumerator)CrestOpen.Invoke(door, null));
            return true;
        }
    }
}
public static class NpcInteractionBatchTests
{
    private static int checks, failures;
    private static EtgMultiplayerPlugin plugin;
    private static PlayerController player;
    private static CrestDoorController door;
    private static GameUIRoot ui;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL: " + name); } }
    private static void Reset()
    {
        GameManager.Instance = new GameManager(); player = GameManager.Instance.PrimaryPlayer;
        GameUIRoot.Instance = ui = new GameUIRoot(); door = new CrestDoorController();
        plugin = EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin(); plugin.Install();
        TextBoxManager.Reset(); GameStatsManager.Instance = new GameStatsManager();
        Pixelator.Instance = new Pixelator();
        player.keys.Add("boss"); ui.panelKeys.Add("loading"); player.healthHaver.HasCrest = true;
        PickupObjectDatabase.template = new PassiveItem { PickupObjectId = 1 };
    }
    private static IEnumerator Open()
    {
        player.passiveItems.Add(new CathedralCrestItem { PickupObjectId = 305 });
        IEnumerator r = plugin.Begin(door, player); r.MoveNext(); r.MoveNext(); return r;
    }
    private static bool Released()
    { return player.keys.SetEquals(new string[] { "boss" }) && !ui.DisplayingConversationBar && ui.panelKeys.Contains("loading"); }
    private static void IgnoreThrow(Action a) { try { a(); } catch { } }
    public static int Main()
    {
        Reset(); plugin.sessionStarted = false;
        Check(EtgMultiplayerPlugin.NpcInteractionPrefix(null), "offline original admission");
        IEnumerator native = null;
        Check(EtgMultiplayerPlugin.CrestConversationPrefix(door, player, ref native) && native == null, "offline native conversation");
        Reset(); Check(plugin.Allowed(player), "valid local participant admitted");
        Action[] invalidate = {
            delegate { plugin.ClientRecoveryBlocked = true; }, delegate { plugin.CheckpointLocalBlocked = true; },
            delegate { plugin.localDowned = true; }, delegate { player.IsGhost = true; },
            delegate { player.healthHaver.IsDead = true; }, delegate { plugin.settlementPending = true; },
            delegate { plugin.settlementFinalized = true; }, delegate { GameManager.Instance.IsLoadingLevel = true; },
            delegate { GameManager.Instance.PrimaryPlayer = new PlayerController(); },
            delegate { GameManager.Instance.Dungeon = null; }
        };
        for (int i = 0; i < invalidate.Length; i++)
        {
            Reset(); invalidate[i](); BasicInteractItemGiver g = new BasicInteractItemGiver();
            Check(!EtgMultiplayerPlugin.NpcInteractionPrefix(player)
                && !EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(g, player) && !g.Picked
                && GameStatsManager.Instance.flags == 0, "entry rejection has no grant or flag " + i);
        }
        Reset(); ui.DisplayPlayerConversationOptions(player, new string[] { "other" });
        IEnumerator r0 = plugin.Begin(door, player);
        Check(!r0.MoveNext() && player.keys.Count == 1 && ui.DisplayingConversationBar, "busy UI not awaited or cleared");
        Reset(); TextBoxManager.Replace(door.talkPoint); object existing = TextBoxManager.At(door.talkPoint);
        Check(!plugin.Begin(door, player).MoveNext() && TextBoxManager.At(door.talkPoint) == existing, "foreign text preserved");
        Reset(); IEnumerator accepted = Open(); ui.Select(0); accepted.MoveNext();
        Check(Released() && door.opens == 1 && ui.stops == 1, "accept releases exact resources and invokes native open once");
        plugin.Close(); Check(door.opens == 1 && ui.stops == 1, "cleanup idempotent");
        Reset(); IEnumerator declined = Open(); ui.Select(1); declined.MoveNext();
        Check(Released() && door.opens == 0, "decline never opens");
        Reset(); IEnumerator lost = Open(); player.healthHaver.HasCrest = false; ui.Select(0); lost.MoveNext();
        Check(Released() && door.opens == 0, "crest loss before response revalidated");
        Reset(); IEnumerator replaced = Open();
        player.passiveItems.Clear(); player.passiveItems.Add(new CathedralCrestItem { PickupObjectId = 305 });
        ui.Select(0); replaced.MoveNext();
        Check(Released() && door.opens == 0, "replacement crest is not the confirmed offering");
        Reset(); IEnumerator replacedDuringCleanup = Open();
        player.afterClear = delegate {
            player.passiveItems.Clear(); player.passiveItems.Add(new CathedralCrestItem { PickupObjectId = 305 });
        };
        ui.Select(0); replacedDuringCleanup.MoveNext();
        Check(Released() && door.opens == 0, "cleanup cannot substitute the confirmed crest");
        Reset(); IEnumerator late = Open(); player.afterClear = delegate { player.healthHaver.IsDead = true; };
        ui.Select(0); late.MoveNext(); Check(door.opens == 0, "commit rechecks invalidation during cleanup");
        for (int i = 0; i < invalidate.Length; i++)
        {
            Reset(); IEnumerator r = Open(); invalidate[i](); plugin.Tick(); r.MoveNext();
            Check(Released() && door.opens == 0, "cancel releases resources " + i);
        }
        Reset(); Open(); plugin.sessionEpoch++; plugin.Tick(); Check(Released(), "epoch invalidation");
        Reset(); Open(); plugin.hostFloorCounter++; plugin.Tick(); Check(Released(), "floor invalidation");
        Reset(); Open(); door.isActiveAndEnabled = false; plugin.Tick(); Check(Released(), "disabled door");
        Reset(); Open(); GameManager.Instance = null; plugin.Tick(); Check(Released(), "destroyed game manager");
        Reset(); Open(); TextBoxManager.Replace(door.talkPoint); object other = TextBoxManager.At(door.talkPoint);
        plugin.Close(); Check(TextBoxManager.At(door.talkPoint) == other && Released(), "replacement text not cleared");
        Reset(); IEnumerator old = Open(); ui.Replace(); IEnumerator newer = ui.running; int hides = ui.ConversationBar.hides;
        plugin.Tick(); old.MoveNext();
        Check(ui.running == newer && ui.DisplayingConversationBar && ui.ConversationBar.hides == hides
            && player.keys.Count == 1, "later UI generation remains owned by later conversation");
        Reset(); player.throwInput = true; IgnoreThrow(delegate { plugin.Begin(door, player).MoveNext(); });
        Check(Released() && !TextBoxManager.HasTextBox(door.talkPoint), "input exception cleans partial ownership");
        Reset(); TextBoxManager.throwShow = true; IgnoreThrow(delegate { plugin.Begin(door, player).MoveNext(); });
        Check(Released() && !TextBoxManager.HasTextBox(door.talkPoint), "text creation exception cleans exact created box");
        Reset(); ui.throwDisplay = true; IEnumerator display = plugin.Begin(door, player); display.MoveNext();
        IgnoreThrow(delegate { display.MoveNext(); }); Check(Released(), "partial display exception");
        Reset(); Open(); ui.throwRoutine = true; IgnoreThrow(delegate { ui.running.MoveNext(); });
        Check(Released(), "native response iterator exception cannot strand lock");
        Reset(); Open(); TextBoxManager.throwClear = true; ui.ConversationBar.throwHide = true; ui.throwStop = true;
        plugin.Close(); Check(Released(), "independent cleanup continues after resource exceptions");
        Reset(); BasicInteractItemGiver giver = new BasicInteractItemGiver();
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(giver.Picked && giver.Deregisters == 1 && player.passiveItems.Count == 1
            && GameStatsManager.Instance.flags == 1, "equipment grant precedes one-shot metadata");
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(player.passiveItems.Count == 1 && giver.Deregisters == 1 && GameStatsManager.Instance.flags == 1, "giver repeated interact idempotent");
        Reset(); giver = new BasicInteractItemGiver(); PickupObjectDatabase.template.reject = true;
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(!giver.Picked && giver.Deregisters == 0 && GameStatsManager.Instance.flags == 0, "explicit filtered grant leaves giver available");
        PickupObjectDatabase.template.reject = false; EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(giver.Picked && player.passiveItems.Count == 1, "explicit rejection can retry without duplicate");
        Reset(); giver = new BasicInteractItemGiver();
        PickupObjectDatabase.template.beforePickup = delegate { EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player); };
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(player.passiveItems.Count == 1 && giver.Picked, "reentrant giver suppressed");
        Reset(); giver = new BasicInteractItemGiver(); PickupObjectDatabase.template.throwAfter = true;
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(player.passiveItems.Count == 1 && !giver.Picked, "post-acquisition exception retains exact receipt");
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(player.passiveItems.Count == 1 && giver.Picked, "metadata resumes without repeating successful grant");
        Reset(); giver = new BasicInteractItemGiver(); PickupObjectDatabase.template.throwBefore = true;
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player); PickupObjectDatabase.template.throwBefore = false;
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(player.passiveItems.Count == 0 && !giver.Picked, "unknown partial native failure not blindly retried");
        Reset(); giver = new BasicInteractItemGiver(); GameStatsManager.Instance.throwFlag = true;
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player); GameStatsManager.Instance.throwFlag = false;
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(giver.Picked && player.passiveItems.Count == 1 && giver.Deregisters == 1, "metadata failure retries only metadata");
        Reset(); giver = new BasicInteractItemGiver(); PickupObjectDatabase.template = new Gun { PickupObjectId = 1 };
        player.inventory.reject = true; EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(!giver.Picked && GameStatsManager.Instance.flags == 0, "null native gun result not reported as acquired");
        player.inventory.reject = false; EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(giver.Picked && player.inventory.AllGuns.Count == 1, "gun result retry uses actual returned inventory object");
        Reset(); giver = new BasicInteractItemGiver(); PickupObjectDatabase.template = new PlayerItem { PickupObjectId = 1 };
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(giver.Picked && player.activeItems.Count == 1 && player.activeItems[0].ForceAsExtant, "active-item native force flag and exact acquisition");
        Reset(); giver = new BasicInteractItemGiver(); PickupObjectDatabase.template = new PickupObject { PickupObjectId = 1 };
        Check(EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player) && !giver.Picked, "non-equipment original semantics retained");
        Reset(); giver = new BasicInteractItemGiver(); PickupObjectDatabase.template.reject = true;
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player); plugin.sessionEpoch++;
        PickupObjectDatabase.template.reject = false; EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(giver.Picked && player.passiveItems.Count == 1, "known rejection can rebind to a later epoch");
        Reset(); giver = new BasicInteractItemGiver();
        PickupObjectDatabase.template.beforePickup = delegate { plugin.sessionEpoch++; };
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
        Check(player.passiveItems.Count == 1 && !giver.Picked && GameStatsManager.Instance.flags == 0,
            "epoch change during native grant cannot commit into later session or repeat grant");
        TransitionCases();
        EncounterCases();
#if !NPC_RESPONSES
        OldManCases();
#endif
        Console.WriteLine("NPC-BATCH checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
    private static void TransitionCases()
    {
        Reset(); plugin.sessionStarted = false;
        Check(EtgMultiplayerPlugin.CrestTransitionPrefix(null, null), "offline transition remains native");
        Reset(); EtgMultiplayerPlugin.Instance = null;
        Check(EtgMultiplayerPlugin.CrestTransitionPrefix(null, null), "no-plugin transition remains native");
        foreach (bool? cryo in new bool?[] { null, false, true })
        {
            Reset(); plugin.IsClient = true; door.SetTransition(true, cryo, 0.6f);
            SpeculativeRigidbody body = new SpeculativeRigidbody { gameActor = player, Velocity = new Vector2 { x = 3f } };
            door.Trigger(body);
            bool exits = cryo == true;
            Check(exits ? GameManager.Instance.leaves == 1 && GameManager.Instance.saves == 1 && Pixelator.Instance.fades == 1
                : GameManager.Instance.leaves == 0 && GameManager.Instance.saves == 0 && Pixelator.Instance.fades == 0,
                "client distinguishes Cathedral precommit from cryo leave " + cryo);
            Check(exits ? player.CurrentInputState == PlayerInputState.NoInput && body.Velocity.x == 0f
                : player.CurrentInputState == PlayerInputState.AllInput && body.Velocity.x == 3f
                    && door.TransitionReset, "client refused transition owns no input or velocity " + cryo);
        }
        Reset(); plugin.IsClient = true; door.SetTransition(true, false, 0.6f);
        player.CurrentInputState = PlayerInputState.NoInput;
        door.Trigger(new SpeculativeRigidbody { gameActor = player });
        Check(player.CurrentInputState == PlayerInputState.NoInput && player.keys.Contains("boss")
            && Pixelator.Instance.fades == 0, "client rejection does not clear another input owner");
        Reset(); plugin.CheckpointLocalBlocked = true; door.SetTransition(true, false, 0.6f);
        door.Trigger(new SpeculativeRigidbody { gameActor = player });
        Check(GameManager.Instance.loads == 1 && GameManager.Instance.saves == 1,
            "host transition is not reinterpreted as NPC admission or checkpoint refusal");
        Reset(); plugin.IsClient = true; plugin.ClientRecoveryBlocked = true;
        door.SetTransition(true, true, 0.6f); door.Trigger(new SpeculativeRigidbody { gameActor = player });
        Check(GameManager.Instance.leaves == 1, "client recovery gate does not strand deliberate save-and-exit");
        Reset(); door.SetTransition(false, false, 0.6f); door.Trigger(new SpeculativeRigidbody { gameActor = player });
        Check(GameManager.Instance.loads == 0 && Pixelator.Instance.fades == 0, "closed native altar never loads");
        Reset(); door.SetTransition(true, false, 0.6f); GameManager.Instance.IsLoadingLevel = true;
        door.Trigger(new SpeculativeRigidbody { gameActor = player });
        Check(GameManager.Instance.loads == 0 && Pixelator.Instance.fades == 0, "native in-flight load gate retained");
        Reset(); door.SetTransition(true, false, 0.6f); player.IsDodgeRolling = true;
        door.Trigger(new SpeculativeRigidbody { gameActor = player });
        Check(door.TransitionTime == 0f && Pixelator.Instance.fades == 0, "native dodge timer reset retained");
        Reset(); door.SetTransition(true, false, 0f);
        SpeculativeRigidbody local = new SpeculativeRigidbody { gameActor = player };
        door.Trigger(local); Check(Pixelator.Instance.fades == 0, "native half-second dwell retained");
        door.Trigger(local); Check(GameManager.Instance.loads == 1, "native dwell completion loads");
        Reset(); plugin.IsClient = true;
        Check(!EtgMultiplayerPlugin.CrestTransitionPrefix(null, null), "missing client door cannot authorize transition");
    }
    private static void EncounterCases()
    {
        Action[] invalidations = {
            delegate { plugin.sessionEpoch++; },
            delegate { GameManager.Instance.PrimaryPlayer = new PlayerController(); },
            delegate { player.inventory = null; }
        };
        for (int i = 0; i < invalidations.Length; i++)
        {
            Reset(); BasicInteractItemGiver giver = new BasicInteractItemGiver();
            GunInventory original = player.inventory;
            Gun gun = new Gun { PickupObjectId = 1 };
            gun.gameObject.extra = new EncounterTrackable { action = invalidations[i] };
            PickupObjectDatabase.template = gun;
            EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
            Check(original.AllGuns.Count == 0 && !giver.Picked && GameStatsManager.Instance.flags == 0,
                "encounter callback cannot grant into invalidated ownership " + i);
            gun.gameObject.extra = null; player.inventory = original; GameManager.Instance.PrimaryPlayer = player;
            EtgMultiplayerPlugin.NpcEquipmentGiverPrefix(giver, player);
            Check(original.AllGuns.Count == 1 && giver.Picked,
                "known pre-insertion rejection remains retryable " + i);
        }
    }
#if !NPC_RESPONSES
    private static void OldManCases()
    {
        foreach (bool client in new bool[] { false, true })
        {
            foreach (string owner in new string[] { "NPC_Old_Man", "NPC_Old_Man(Clone)" })
            {
                Reset(); plugin.IsClient = client;
                HutongGames.PlayMaker.Actions.TestCoopMode action = OldManAction(owner);
                Check(!EtgMultiplayerPlugin.NpcOldManCoopPrefix(action)
                    && action.Fsm.events.Count == 1 && action.Fsm.events[0] == action.isTrue
                    && action.finishes == 1, "network Old Man enters native refusal " + client + " " + owner);
                Check(GameManager.Instance.CurrentGameType == GameManager.GameType.SINGLE_PLAYER
                    && player.inventory.AllGuns.Count == 0 && player.passiveItems.Count == 0
                    && GameStatsManager.Instance.flags == 0, "Old Man decision changes no topology, inventory or flags");
            }
        }
        foreach (GameManager.GameType gameType in new GameManager.GameType[] {
            GameManager.GameType.SINGLE_PLAYER, GameManager.GameType.COOP_2_PLAYER })
        {
            Reset(); plugin.sessionStarted = false; GameManager.Instance.CurrentGameType = gameType;
            HutongGames.PlayMaker.Actions.TestCoopMode action = OldManAction("NPC_Old_Man(Clone)");
            Check(EtgMultiplayerPlugin.NpcOldManCoopPrefix(action)
                && action.Fsm.events.Count == 0 && action.finishes == 0,
                "offline game type retains native decision " + gameType);
        }
        Reset(); EtgMultiplayerPlugin.Instance = null;
        Check(EtgMultiplayerPlugin.NpcOldManCoopPrefix(null), "no plugin retains original action");
        foreach (string owner in new string[] { "NPC_Truth_Knower", "NPC_Old_Man_Other" })
        {
            Reset(); HutongGames.PlayMaker.Actions.TestCoopMode action = OldManAction(owner);
            Check(EtgMultiplayerPlugin.NpcOldManCoopPrefix(action) && action.Fsm.events.Count == 0,
                "other NPC keeps its native coop decision " + owner);
        }
        Reset(); HutongGames.PlayMaker.Actions.TestCoopMode unrelated = OldManAction("NPC_Old_Man");
        unrelated.Fsm.Name = "Other";
        Check(EtgMultiplayerPlugin.NpcOldManCoopPrefix(unrelated) && unrelated.finishes == 0,
            "other Old Man FSM unchanged");
        unrelated.Fsm.Name = "Main"; unrelated.State.Name = "Other";
        Check(EtgMultiplayerPlugin.NpcOldManCoopPrefix(unrelated) && unrelated.finishes == 0,
            "other Old Man state unchanged");
    }

    private static HutongGames.PlayMaker.Actions.TestCoopMode OldManAction(string owner)
    {
        return new HutongGames.PlayMaker.Actions.TestCoopMode {
            Owner = new GameObject { name = owner },
            Fsm = new HutongGames.PlayMaker.Fsm { Name = "Main" },
            State = new HutongGames.PlayMaker.FsmState { Name = "Check if Coop Mode" },
            isTrue = new HutongGames.PlayMaker.FsmEvent { Name = "isCoop" },
            isFalse = new HutongGames.PlayMaker.FsmEvent { Name = "SinglePlayer" }
        };
    }
#endif
}
