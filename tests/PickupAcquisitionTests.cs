using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static bool operator ==(Object a, Object b) { return (ReferenceEquals(a, null) || a.destroyed) ? (ReferenceEquals(b, null) || b.destroyed) : ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public static implicit operator bool(Object a) { return a != null; }
        public override bool Equals(object b) { return ReferenceEquals(this, b); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object o) { if (ReferenceEquals(o, null)) return; o.destroyed = true; GameObject go = o as GameObject; if (!ReferenceEquals(go, null) && !ReferenceEquals(go.item, null)) go.item.destroyed = true; }
        public static GameObject Instantiate(GameObject o, Vector3 p, Quaternion q)
        {
            PickupObject item = o.item is Gun ? (PickupObject)new Gun() : o.item is PlayerItem ? new PlayerItem() : (PickupObject)new PassiveItem();
            item.PickupObjectId = o.item.PickupObjectId;
            return item.gameObject;
        }
    }
    public class GameObject : Object
    {
        public PickupObject item;
        public readonly Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return item as T; }
        public void SetActive(bool active) { if (Fixture.activate != null) Fixture.activate(); }
    }
    public class Transform { public Transform parent; public Vector3 localPosition; public GameObject gameObject; }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
        public Component() { gameObject.transform.gameObject = gameObject; }
    }
    public struct Vector3 { public Vector3(float x, float y, float z) { } public static Vector3 zero { get { return new Vector3(); } } }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Mathf { public static int RoundToInt(float v) { return (int)Math.Round(v); } }
}
public static class Fixture
{
    public static Action stats, activate, beforePickup, afterPickup, gain, apply, count;
    public static bool suppressPickup, suppressAdd, suppressActive;
    public static Gun fakeReturn;
    public static int pickupCalls, addCalls;
    public static void Reset() { stats = activate = beforePickup = afterPickup = gain = apply = count = null; suppressPickup = suppressAdd = suppressActive = false; fakeReturn = null; pickupCalls = addCalls = 0; }
    public static bool PickupPrefix() { pickupCalls++; if (beforePickup != null) beforePickup(); return !suppressPickup; }
    public static bool AddPrefix(ref Gun __result) { addCalls++; if (!suppressAdd) return true; __result = fakeReturn; return false; }
    public static bool ActivePrefix() { return !suppressActive; }
}
public class PickupObject : Component
{
    public int PickupObjectId;
    public PickupObject() { gameObject.item = this; }
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual void Pickup(PlayerController p) { }
}
public partial class Gun : PickupObject
{
    public string name = "fixture";
    public bool HasBeenPickedUp, HasProcessedStatMods, HasEverBeenAcquiredByPlayer, reject, IsFiring;
    public bool m_isThrown, m_isBeingEyedByRat;
    public object m_alienPickupColor;
    public int ammo = 10, AdjustedMaxAmmo = 100;
    public bool ShouldBeDestroyedOnExistence(bool notPlayer = false) { return reject; }
    public void GainAmmo(Gun g) { ammo = Math.Min(AdjustedMaxAmmo, ammo + g.ammo); if (Fixture.gain != null) Fixture.gain(); }
    public void CopyStateFrom(Gun g) { ammo = g.ammo; }
    public void HandleSpriteFlip(bool value) { }
    public void DropGun() { }
    public void CeaseAttack() { }
    public void OnSharedPickup() { }
    public void HandleEncounterable(PlayerController p) { }
    public void GetRidOfMinimapIcon() { }
}
public class PassiveItem : PickupObject
{
    [MethodImpl(MethodImplOptions.NoInlining)] public override void Pickup(PlayerController p) { p.passiveItems.Add(this); if (Fixture.afterPickup != null) Fixture.afterPickup(); }
}
public class PlayerItem : PickupObject
{
    public bool ForceAsExtant, canStack;
    public int numberOfUses = 1;
    public StatModifier[] passiveStatModifiers = new StatModifier[0];
    [MethodImpl(MethodImplOptions.NoInlining)] public override void Pickup(PlayerController p) { p.GetEquippedWith(this); if (Fixture.afterPickup != null) Fixture.afterPickup(); }
}
public class TeleporterPrototypeItem : PlayerItem { }
public class ChestTeleporterItem : PlayerItem { }
public class StatModifier { public PlayerStats.StatType statToBoost; public float amount; }
public class PlayerStats
{
    public enum StatType { AdditionalItemCapacity }
    public float GetStatValue(StatType t) { return 0; }
    public void RecalculateStats(PlayerController p) { if (Fixture.stats != null) Fixture.stats(); }
}
public class BoolValue { public bool Value; }
public class GameActor : Component { public virtual Gun CurrentGun { get { return null; } } public bool SpriteFlipped; }
public partial class GunInventory
{
    public GameActor m_owner;
    public List<Gun> m_guns = new List<Gun>();
    public List<Gun> AllGuns { get { return m_guns; } }
    public List<float> m_perGunDrainData = new List<float>();
    public Dictionary<Gun, float> m_gunStowedTime = new Dictionary<Gun, float>();
    public Gun m_currentGun;
    public int maxGuns, GunCountModified;
    public BoolValue GunLocked = new BoolValue();
    private Gun GetOwnedCopy(Gun g) { return m_guns.Find(delegate(Gun candidate) { return candidate.PickupObjectId == g.PickupObjectId; }); }
    private Gun CreateGunForAdd(Gun g) { return new Gun { PickupObjectId = g.PickupObjectId }; }
    public void ChangeGun(int amt, bool newGun = false) { }
    public void RemoveGunFromInventory(Gun g) { m_guns.Remove(g); }
}
public partial class PlayerController : GameActor
{
    public GunInventory inventory;
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public PlayerStats stats = new PlayerStats();
    public bool CharacterUsesRandomGuns, IsGhost, HasReceivedNewGunThisFloor;
    public Vector3 CenterPosition { get { return Vector3.zero; } }
    public bool m_preventItemSwitching, m_suppressItemSwitchTo;
    public int m_selectedItemIndex, MAX_ITEMS_HELD = 10;
    public object m_currentActiveItemDestructionCoroutine;
    public float m_gunGameElapsed, m_gunGameDamageThreshold;
    public Transform GunPivot = new Transform();
    public override Gun CurrentGun { get { return inventory.m_currentGun; } }
    public PlayerItem CurrentItem { get { return activeItems.Count == 0 ? null : activeItems[0]; } }
    public PlayerController() { inventory = new GunInventory { m_owner = this }; }
    public void RemoveActiveItemAt(int i) { activeItems.RemoveAt(i); }
    public void StopCoroutine(object o) { }
    public void DropActiveItem(PlayerItem item) { activeItems.Remove(item); }
    public void PlayEffectOnActor(GameObject go, Vector3 offset) { }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public object Dungeon = new object();
    public bool InTutorial;
    public static bool AUDIO_ENABLED;
    public enum LevelOverrideState { NONE, END_TIMES, CHARACTER_PAST, TUTORIAL }
    public LevelOverrideState CurrentLevelOverrideState;
    public static void BroadcastRoomTalkDoerFsmEvent(string s) { }
}
public static class RoomHandler { public static List<PickupObject> unassignedInteractableObjects = new List<PickupObject>(); }
public enum TrackedStats { GUNS_PICKED_UP }
public class GameStatsManager { public static GameStatsManager Instance = new GameStatsManager(); public void RegisterStatChange(TrackedStats s, float f) { } }
public static class PileOfDarkSoulsPickup { public static bool IsPileOfDarkSoulsPickup; }
public static class ResourceCache { public static object Acquire(string s) { return null; } }
public static class AkSoundEngine { public static void PostEvent(string s, GameObject go) { } }
public static class PlatformInterface { public static void SetAlienFXColor(object c, float f) { } }
public static class PickupObjectDatabase
{
    public static PickupObject source;
    public static Gun random = new Gun { PickupObjectId = 99 };
    public static PickupObject GetById(int id) { return source; }
    public static Gun GetRandomGun() { return random; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, applyingPickupGrant;
        private uint sessionEpoch = 1;
        private int myFloor = 1, hostFloorCounter = 1, applied, counted;
        private bool throwApply;
        private sealed class PickupState { public int pickupId, kind, ammo = 7; }
        private static int EquipmentKind(PickupObject p) { return p is Gun ? 1 : p is PassiveItem ? 2 : 3; }
        private void ApplyPickupState(PickupObject p, PickupState s, bool inventory)
        {
            applied++;
            if (throwApply) throw new Exception("state");
            if (p is Gun) ((Gun)p).ammo = s.ammo;
            if (Fixture.apply != null) Fixture.apply();
        }
        private void CountMasteryTokenPickup(PlayerController p, PickupState s) { counted++; if (Fixture.count != null) Fixture.count(); }
        private void ReportNpcInteractionError(Exception e) { }
        private static int checks, failures;
        private static void Check(bool ok, string name) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
        private static EtgMultiplayerPlugin Fresh()
        {
            Fixture.Reset(); pickupAcquisition = null; GameManager.Instance = new GameManager();
            return Instance = new EtgMultiplayerPlugin { pickupAcquisitionReady = true };
        }
        private static PickupState State(PickupObject p) { return new PickupState { kind = EquipmentKind(p), pickupId = p.PickupObjectId }; }
        private static Gun Gun(int id = 1) { return new Gun { PickupObjectId = id }; }
        public static int Main()
        {
            try
            {
                Harmony h = new Harmony("etgm.fixture.acquisition");
                new EtgMultiplayerPlugin().InstallPickupAcquisitionHooks(h);
                h.Patch(AccessTools.Method(typeof(Gun), "Pickup"), prefix: new HarmonyMethod(typeof(Fixture), "PickupPrefix"));
                h.Patch(AccessTools.Method(typeof(PlayerItem), "Pickup"), prefix: new HarmonyMethod(typeof(Fixture), "PickupPrefix"));
                h.Patch(AccessTools.Method(typeof(GunInventory), "AddGunToInventory"), prefix: new HarmonyMethod(typeof(Fixture), "AddPrefix"));
                h.Patch(AccessTools.Method(typeof(PlayerController), "GetEquippedWith"), prefix: new HarmonyMethod(typeof(Fixture), "ActivePrefix"));
                Run();
            }
            catch (Exception e) { failures++; Console.WriteLine("UNHANDLED " + e); }
            Console.WriteLine("PICKUP-ACQUISITION checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
        private static void Run()
        {
            EtgMultiplayerPlugin p = Fresh(); PlayerController player = new PlayerController(); Gun input = Gun(); PickupState s = State(input);
            Check(p.TryAcquireSharedEquipment(s, input, player) && player.inventory.AllGuns.Count == 1 && player.inventory.AllGuns[0].ammo == 7, "new gun exact clone");
            Check(p.TryAcquireSharedEquipment(s, null, player) && Fixture.pickupCalls == 1, "completed receipt no duplicate");
            player.inventory.AllGuns.Clear();
            Check(p.TryAcquireSharedEquipment(s, null, player), "completed receipt survives later legitimate consumption");

            p = Fresh(); player = new PlayerController(); Gun owned = Gun(); owned.ammo = 90; player.inventory.AllGuns.Add(owned);
            input = Gun(); s = State(input);
            Check(p.TryAcquireSharedEquipment(s, input, player) && owned.ammo == 100 && p.applied == 0, "native duplicate ammo not overwritten");
            p = Fresh(); player = new PlayerController(); owned = Gun(); owned.ammo = 100; player.inventory.AllGuns.Add(owned);
            input = Gun(); s = State(input);
            Check(p.TryAcquireSharedEquipment(s, input, player) && owned.ammo == 100, "full ammo native consume needs no delta");
            p = Fresh(); player = new PlayerController(); player.inventory.AllGuns.Add(Gun()); Fixture.suppressPickup = true; input = Gun(); s = State(input);
            Check(!p.TryAcquireSharedEquipment(s, input, player), "existing id is not successful pickup");
            Check(!p.TryAcquireSharedEquipment(s, input, player) && Fixture.pickupCalls == 1, "unknown outcome not replayed");
            p = Fresh(); player = new PlayerController(); owned = Gun(); player.inventory.AllGuns.Add(owned);
            Fixture.suppressAdd = true; Fixture.fakeReturn = owned; input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "suppressed add fabricated result rejected");
            p = Fresh(); player = new PlayerController(); input = Gun(); input.reject = true;
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "native disallowed gun no receipt");

            p = Fresh(); player = new PlayerController(); Fixture.stats = delegate { throw new Exception("postinsert"); }; input = Gun(); s = State(input);
            Check(p.TryAcquireSharedEquipment(s, input, player) && player.inventory.AllGuns.Count == 1, "insert before native callback throw retained");
            Check(p.TryAcquireSharedEquipment(s, null, player) && Fixture.addCalls == 1, "postinsert fault no second add");
            p = Fresh(); player = new PlayerController(); p.throwApply = true; input = Gun(); s = State(input);
            Check(!p.TryAcquireSharedEquipment(s, input, player) && player.inventory.AllGuns.Count == 1, "state failure retains grant");
            p.throwApply = false;
            Check(p.TryAcquireSharedEquipment(s, null, player) && Fixture.pickupCalls == 1, "retry only state application");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.stats = delegate { player.inventory.AllGuns.Clear(); };
            Check(!p.TryAcquireSharedEquipment(s, input, player) && p.applied == 0, "callback removed clone is not owned receipt");
            Check(!p.TryAcquireSharedEquipment(s, null, player) && Fixture.pickupCalls == 1, "removed clone does not trigger another native grant");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.apply = delegate { player.inventory.AllGuns.Clear(); };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "state callback removal prevents completion");
            p = Fresh(); player = new PlayerController(); player.inventory.AllGuns.Add(Gun()); Fixture.gain = delegate { throw new Exception("postammo"); }; input = Gun(); s = State(input);
            Check(!p.TryAcquireSharedEquipment(s, input, player) && !p.TryAcquireSharedEquipment(s, input, player) && Fixture.addCalls == 1, "unreturned duplicate mutation quarantined");

            p = Fresh(); player = new PlayerController(); PlayerItem active = new PlayerItem { PickupObjectId = 4 }; s = State(active);
            Check(p.TryAcquireSharedEquipment(s, active, player) && ReferenceEquals(player.activeItems[0], active), "active exact instance");
            p = Fresh(); player = new PlayerController(); PlayerItem prior = new PlayerItem { PickupObjectId = 4, numberOfUses = 2 }; player.activeItems.Add(prior);
            active = new PlayerItem { PickupObjectId = 4, canStack = true, numberOfUses = 3 };
            Check(p.TryAcquireSharedEquipment(State(active), active, player) && prior.numberOfUses == 5, "duplicate active charges consumed");
            p = Fresh(); player = new PlayerController(); player.activeItems.Add(new PlayerItem { PickupObjectId = 4 }); active = new PlayerItem { PickupObjectId = 4 };
            Check(p.TryAcquireSharedEquipment(State(active), active, player), "nonstack duplicate native consumed");
            p = Fresh(); player = new PlayerController(); player.activeItems.Add(new PlayerItem { PickupObjectId = 4 }); active = new PlayerItem { PickupObjectId = 4 }; Fixture.suppressPickup = true;
            Check(!p.TryAcquireSharedEquipment(State(active), active, player), "suppressed duplicate active not receipt");
            p = Fresh(); player = new PlayerController(); player.activeItems.Add(new PlayerItem { PickupObjectId = 4 }); active = new PlayerItem { PickupObjectId = 4 }; Fixture.suppressActive = true;
            Check(!p.TryAcquireSharedEquipment(State(active), active, player), "suppressed native active branch not receipt");
            p = Fresh(); player = new PlayerController(); player.activeItems.Add(new PlayerItem { PickupObjectId = 4 }); active = new PlayerItem { PickupObjectId = 4 }; Fixture.stats = delegate { throw new Exception("afterdestroy"); };
            Check(p.TryAcquireSharedEquipment(State(active), active, player), "destroyed duplicate receipt before stats fault");
            p = Fresh(); player = new PlayerController(); active = new PlayerItem { PickupObjectId = 4 };
            Fixture.stats = delegate { player.activeItems.Clear(); };
            Check(!p.TryAcquireSharedEquipment(State(active), active, player) && p.applied == 0, "removed inserted active cannot be acknowledged");

            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; player.inventory.GunLocked.Value = true; input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "random flag with locked switch not success");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true, IsGhost = true }; input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "random ghost no grant");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; input = Gun();
            Check(p.TryAcquireSharedEquipment(State(input), input, player) && player.inventory.AllGuns[0].PickupObjectId == 99 && p.applied == 0, "random native branch actual selected gun");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; input = Gun(); Fixture.suppressAdd = true;
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "random suppressed add not success");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; input = Gun(); Fixture.suppressPickup = true;
            Fixture.activate = delegate { player.ChangeToRandomGun(); };
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "unrelated random callback not source branch");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; input = Gun();
            Fixture.stats = delegate { player.inventory.AllGuns.Clear(); };
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "removed random result is not a completed grant");

            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.beforePickup = delegate { p.sessionEpoch++; };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "epoch invalidation never completes");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.beforePickup = delegate { p.ClearPickupAcquisitions(); };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "reset generation invalidation");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.stats = delegate { p.hostFloorCounter++; };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "floor invalidation");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.stats = delegate { GameManager.Instance.Dungeon = new object(); };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "dungeon replacement invalidation");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.stats = delegate { player.inventory = new GunInventory { m_owner = player }; };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "inventory replacement invalidation");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input); bool nested = true;
            Fixture.beforePickup = delegate { Gun other = Gun(2); nested = p.TryAcquireSharedEquipment(State(other), other, player); };
            Check(p.TryAcquireSharedEquipment(s, input, player) && !nested && Fixture.pickupCalls == 1, "nested acquisition refused");
            Check(pickupAcquisition == null && !p.applyingPickupGrant, "scope unwound");
            p = Fresh(); player = new PlayerController(); input = Gun(); player.inventory.AllGuns.Add(input);
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "already owned exact object not new grant");
            p = Fresh(); player = new PlayerController(); PassiveItem passive = new PassiveItem { PickupObjectId = 8 }; Fixture.afterPickup = delegate { throw new Exception("passive"); }; s = State(passive);
            Check(p.TryAcquireSharedEquipment(s, passive, player) && p.counted == 1, "passive exact reference survives callback fault");
            Check(p.TryAcquireSharedEquipment(s, null, player) && p.counted == 1, "passive count once");
            p = Fresh(); player = new PlayerController(); passive = new PassiveItem { PickupObjectId = 8 }; s = State(passive);
            Fixture.count = delegate { throw new Exception("count log"); };
            Check(!p.TryAcquireSharedEquipment(s, passive, player) && p.counted == 1, "mastery callback failure is uncertain");
            Fixture.count = null;
            Check(!p.TryAcquireSharedEquipment(s, null, player) && p.counted == 1, "uncertain mastery count never repeated");
            p = Fresh(); player = new PlayerController(); PickupObjectDatabase.source = Gun(2); input = Gun(2); s = State(input);
            Check(p.TryAcquireSharedEquipment(s, null, player) && player.inventory.AllGuns.Count == 1, "missing ground object reconstructed once");
            p = Fresh(); player = new PlayerController(); p.pickupAcquisitionReady = false; input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player) && Fixture.pickupCalls == 0, "unready hooks refuse grant");
            p = Fresh(); player = new PlayerController(); Fixture.suppressPickup = true;
            for (int i = 0; i < 512; i++) { input = Gun(); p.TryAcquireSharedEquipment(State(input), input, player); }
            input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player) && p.pickupAcquisitions.Count == 512 && Fixture.pickupCalls == 512, "capacity retains unknown receipts");
            p.ClearPickupAcquisitions();
            Check(p.pickupAcquisitions.Count == 0, "floor reset clears runtime receipts");
            Fresh(); player = new PlayerController(); input = Gun();
            player.inventory.AddGunToInventory(input);
            Check(player.inventory.AllGuns.Count == 1 && pickupAcquisition == null, "unscoped native behavior preserved");
            ShapeTests();
        }
        private static void ShapeTests()
        {
            MethodInfo add = AccessTools.Method(typeof(List<Gun>), "Add");
            CodeInstruction call = new CodeInstruction(OpCodes.Callvirt, add);
            call.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            call.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
            List<CodeInstruction> output = new List<CodeInstruction>(PickupGunAcquisitionTranspiler(
                new CodeInstruction[] { call, new CodeInstruction(OpCodes.Ret) }));
            Check(call.blocks.Count == 2 && call.opcode == OpCodes.Callvirt && output[0].blocks.Count == 1 && output[2].blocks.Count == 1, "transpiler preserves input and exception boundary");
            bool refused = false;
            try { new List<CodeInstruction>(PickupGunAcquisitionTranspiler(new CodeInstruction[] { new CodeInstruction(OpCodes.Ret) })); } catch (InvalidOperationException) { refused = true; }
            Check(refused, "missing native insertion refuses install");
            refused = false;
            try { new List<CodeInstruction>(PickupGunAcquisitionTranspiler(new CodeInstruction[] { call, call, new CodeInstruction(OpCodes.Ret) })); } catch (InvalidOperationException) { refused = true; }
            Check(refused, "ambiguous native insertion refuses install");
        }
    }
}
