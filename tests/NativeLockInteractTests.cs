using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace UnityEngine
{
    public static class Object { public static void Destroy(object value) { } }
}
public struct Vector2 { public int id; public static Vector2 zero { get { return new Vector2(); } } }
public sealed class Transform { public Vector2 position = new Vector2 { id = 1 }; }
public class Component { public Transform transform = new Transform(); }
public class BraveBehaviour : Component
{
    public Sprite sprite = new Sprite();
    public Animator spriteAnimator = new Animator();
}
public sealed class Sprite { public void UpdateZDepth() { } }
public static class SpriteOutlineManager { public static void RemoveOutlineFromSprite(Sprite sprite) { } }
public sealed class Animator
{
    public int unlockAnimations, noKeyAnimations;
    public void PlayAndDisableObject(string name) { unlockAnimations++; }
    public void Play(string name) { noKeyAnimations++; }
    public object GetClipByName(string name) { return null; }
    public void PlayForDuration(string name, float time, string next) { noKeyAnimations++; }
}
public sealed class Consumables
{
    public int KeyBullets = 2, ResourcefulRatKeys = 1;
    public bool InfiniteKeys;
}
public class PickupObject { public int PickupObjectId; public object gameObject = new object(); }
public class SpecialKeyItem : PickupObject
{
    public enum SpecialKeyType { RESOURCEFUL_RAT_LAIR }
    public SpecialKeyType keyType;
}
public class NPCCellKeyItem : PickupObject { }
public sealed class PlayerController
{
    public Consumables carriedConsumables = new Consumables();
    public List<PickupObject> passiveItems = new List<PickupObject>();
    public List<PickupObject> additionalItems = new List<PickupObject>();
    public void RemovePassiveItem(int id) { passiveItems.RemoveAll(x => x.PickupObjectId == id); }
}
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public static void BroadcastRoomFsmEvent(string name, object room) { }
}
public static class Rooms { public static object GetAbsoluteRoom(this Vector2 point) { return null; } }
public sealed class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public void UpdatePlayerConsumables(Consumables value) { }
}
public sealed class InteractableLock : BraveBehaviour
{
    public enum InteractableLockMode { NORMAL, RESOURCEFUL_RAT, NPC_JAIL, RAT_REWARD }
    public bool IsLocked = true, IsBusted, Suppress;
    public InteractableLockMode lockMode;
    public string UnlockAnimName = "unlock", NoKeyAnimName = "nokey", IdleAnimName, SpitAnimName;
    private bool m_lockHasSpit, m_lockHasLaughed;
    public Action OnUnlocked;
    public void OnExitRange(PlayerController player) { }
    public void BreakLock() { }
    // NATIVE_METHODS
}
public sealed class DungeonDoorController : BraveBehaviour
{
    public bool IsSealed, lockIsBusted, isLocked = true;
    public void Start() { }
    public void OnDestroy() { }
    public void Interact(PlayerController player) { }
    public void Unlock() { }
    public void BreakLock() { }
}
namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public MethodInfo method;
        public HarmonyMethod(MethodInfo value)
        {
            if (value == null) throw new Exception("FAIL: missing patch method");
            method = value;
        }
    }
    public sealed class PatchRecord
    {
        public MethodInfo target;
        public HarmonyMethod prefix, postfix;
    }
    public sealed class Harmony
    {
        public List<PatchRecord> records = new List<PatchRecord>();
        public void Patch(MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        { records.Add(new PatchRecord { target = target, prefix = prefix, postfix = postfix }); }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        { return type.GetMethod(name); }
        public static MethodInfo Method(Type type, string name, Type[] args)
        { return type.GetMethod(name, args); }
    }
}
public static class DoorLockWire
{
    public const byte ClassDoorController = 0, ClassInteractableLock = 1;
    public const byte LockModeNormal = 0, LockModeResourcefulRat = 1, LockModeRatReward = 3;
    public const byte StateLocked = 0, StateUnlocked = 1, StateBusted = 2;
    public const byte WantKey = 0, WantUnlocked = 1, WantBusted = 2, NoUnlocker = 255;
    public static bool IsRatLockMode(byte lockMode)
    { return lockMode == LockModeResourcefulRat || lockMode == LockModeRatReward; }
}
public partial class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    public bool sessionStarted = true, IsClient, applyingDoorState;
    public static bool doorLockSyncEnabled = true;
    public int mySlot = 1, ratLairSpecialKeyItemId = -1;
    private int LocalDoorSlot { get { return IsClient ? mySlot : 0; } }
    public readonly Dictionary<int, byte> doorStateById = new Dictionary<int, byte>();
    public long doorLockStateDuplicates, doorLockBustedApplied, doorLockUnlocksApplied;
    public int requests, publications;
    public byte lastState, lastUnlocker, lastWant, lastDoorClass, lastLockMode;
    public uint lastTxn;
    public readonly List<int> publishedIds = new List<int>();
    private void InstallPressureDoorBindingHooks(Harmony harmony) { }
    private void InstallPressureDoorStateHooks(Harmony harmony) { }
    public static void DoorControllerStartPostfix(DungeonDoorController door) { }
    public static void DoorControllerDestroyPostfix(DungeonDoorController door) { }
    private void LogBoth(string text) { }
    private int DoorIdFor(byte doorClass, byte lockMode, Vector2 position) { return position.id; }
    private void SendDoorLockRequest(byte doorClass, byte lockMode, byte want, int id, Vector2 position,
        Consumables payer = null)
    { requests++; lastDoorClass = doorClass; lastLockMode = lockMode; lastWant = want; }
    private void PublishDoorState(byte doorClass, byte lockMode, byte state, int id, Vector2 position,
        byte unlockedBy, uint txn, int target)
    {
        publications++;
        publishedIds.Add(id);
        lastDoorClass = doorClass;
        lastLockMode = lockMode;
        lastState = state;
        lastUnlocker = unlockedBy;
        lastTxn = txn;
    }
    public void Install(Harmony harmony) { InstallDoorLockHooks(harmony); }
    // SOURCE_METHODS
}

public static class NativeLockInteractTests
{
    private static int checks;
    private static Harmony harmony;
    private static void Check(bool value, string text)
    {
        checks++;
        if (!value) throw new Exception("FAIL: " + text);
    }
    private static EtgMultiplayerPlugin Reset()
    {
        GameManager.Instance = new GameManager();
        EtgMultiplayerPlugin.doorLockSyncEnabled = true;
        var plugin = EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin();
        harmony = new Harmony();
        plugin.Install(harmony);
        return plugin;
    }
    private static PatchRecord Patch(Type type, string method)
    {
        return harmony.records.Find(x => x.target.DeclaringType == type && x.target.Name == method);
    }
    private static void Interact(InteractableLock target, PlayerController player)
    {
        PatchRecord patch = Patch(typeof(InteractableLock), "Interact");
        object[] args = patch.prefix.method.GetParameters().Length == 3
            ? new object[] { target, player, false } : new object[] { target, player };
        bool run = (bool)patch.prefix.method.Invoke(null, args);
        if (run) target.Interact(player);
        if (patch.postfix != null) patch.postfix.method.Invoke(null, new object[] { target, args[2] });
    }
    private static void Run()
    {
        var plugin = Reset();
        var player = GameManager.Instance.PrimaryPlayer;
        var target = new InteractableLock();
        int callbacks = 0;
        target.OnUnlocked = delegate {
            callbacks++;
            Check(plugin.publications == 0, "publication follows native unlock callback");
        };
        Interact(target, player);
        Check(!target.IsLocked && callbacks == 1 && target.spriteAnimator.unlockAnimations == 1,
            "native interaction completes unlock callback and animation");
        Check(player.carriedConsumables.KeyBullets == 1, "native opener pays exactly one key");
        Check(plugin.publications == 1 && plugin.requests == 0 && plugin.lastState == DoorLockWire.StateUnlocked
            && plugin.lastUnlocker == 0 && plugin.lastTxn == 0, "host native interaction publishes once");
        Interact(target, player);
        Check(plugin.publications == 1 && player.carriedConsumables.KeyBullets == 1 && callbacks == 1,
            "already unlocked interaction neither republishes nor pays");
        var second = new InteractableLock();
        second.transform.position.id = 2;
        Interact(second, player);
        Check(plugin.publications == 2 && plugin.publishedIds[0] == 1 && plugin.publishedIds[1] == 2
            && player.carriedConsumables.KeyBullets == 0, "two independent native locks each publish and cost one");
        Check(Patch(typeof(DungeonDoorController), "Interact").prefix.method.Name == "DoorLockInteractPrefix"
            && Patch(typeof(DungeonDoorController), "Unlock").postfix.method.Name == "DoorLockUnlockedPostfix"
            && Patch(typeof(InteractableLock), "ForceUnlock").postfix.method.Name == "DoorLockUnlockedPostfix",
            "existing door and forced-unlock hooks retained");

        plugin = Reset();
        player = GameManager.Instance.PrimaryPlayer;
        player.carriedConsumables.KeyBullets = 0;
        target = new InteractableLock();
        Interact(target, player);
        Check(target.IsLocked && target.spriteAnimator.noKeyAnimations == 1 && plugin.publications == 0
            && plugin.requests == 0, "no key retains native feedback without publishing");
        player.carriedConsumables.InfiniteKeys = true;
        Interact(target, player);
        Check(!target.IsLocked && player.carriedConsumables.KeyBullets == 0 && plugin.publications == 1,
            "infinite key native unlock publishes without debit");
        // NPC_JAIL stays isolated from DoorLock on both host and client.
        foreach (bool asClient in new[] { false, true })
        {
            plugin = Reset();
            plugin.IsClient = asClient;
            player = GameManager.Instance.PrimaryPlayer;
            player.additionalItems.Add(new NPCCellKeyItem());
            target = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.NPC_JAIL };
            Interact(target, player);
            Check(!target.IsLocked && plugin.publications == 0 && plugin.requests == 0
                && player.carriedConsumables.KeyBullets == 2,
                asClient ? "npc jail mode not published or requested on client"
                         : "npc jail mode not published or requested on host");
        }
        // RESOURCEFUL_RAT: host pays its own SpecialKeyItem and publishes lockMode=1; client pays locally and sends WantUnlocked.
        plugin = Reset();
        player = GameManager.Instance.PrimaryPlayer;
        player.passiveItems.Add(new SpecialKeyItem { PickupObjectId = 727, keyType = SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR });
        target = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RESOURCEFUL_RAT };
        Interact(target, player);
        Check(!target.IsLocked && player.passiveItems.Count == 0 && player.carriedConsumables.KeyBullets == 2
            && plugin.publications == 1 && plugin.requests == 0
            && plugin.lastDoorClass == DoorLockWire.ClassInteractableLock
            && plugin.lastLockMode == (byte)InteractableLock.InteractableLockMode.RESOURCEFUL_RAT
            && plugin.lastState == DoorLockWire.StateUnlocked && plugin.lastUnlocker == 0,
            "host rat lair native unlock consumes gnawed key once and publishes");
        Interact(target, player);
        Check(plugin.publications == 1 && plugin.requests == 0,
            "already unlocked rat lair lock does not republish");

        plugin = Reset();
        plugin.IsClient = true;
        player = GameManager.Instance.PrimaryPlayer;
        player.passiveItems.Add(new SpecialKeyItem { PickupObjectId = 727, keyType = SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR });
        target = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RESOURCEFUL_RAT };
        Interact(target, player);
        Check(!target.IsLocked && player.passiveItems.Count == 0 && player.carriedConsumables.KeyBullets == 2
            && plugin.requests == 1 && plugin.publications == 0
            && plugin.lastDoorClass == DoorLockWire.ClassInteractableLock
            && plugin.lastLockMode == (byte)InteractableLock.InteractableLockMode.RESOURCEFUL_RAT
            && plugin.lastWant == DoorLockWire.WantUnlocked,
            "client rat lair native unlock sends WantUnlocked without charging normal key");

        plugin = Reset();
        plugin.IsClient = true;
        player = GameManager.Instance.PrimaryPlayer;
        target = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RESOURCEFUL_RAT };
        Interact(target, player);
        Check(target.IsLocked && target.spriteAnimator.noKeyAnimations == 1
            && plugin.requests == 0 && plugin.publications == 0,
            "client rat lair without gnawed key keeps native feedback without sending");

        // RAT_REWARD: host pays 1 ResourcefulRatKeys and publishes lockMode=3; client pays locally and sends WantUnlocked.
        plugin = Reset();
        player = GameManager.Instance.PrimaryPlayer;
        target = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RAT_REWARD };
        Interact(target, player);
        Check(!target.IsLocked && player.carriedConsumables.ResourcefulRatKeys == 0
            && player.carriedConsumables.KeyBullets == 2
            && plugin.publications == 1 && plugin.requests == 0
            && plugin.lastLockMode == (byte)InteractableLock.InteractableLockMode.RAT_REWARD
            && plugin.lastState == DoorLockWire.StateUnlocked && plugin.lastUnlocker == 0,
            "host rat reward native unlock spends one rat key and publishes");

        plugin = Reset();
        plugin.IsClient = true;
        player = GameManager.Instance.PrimaryPlayer;
        target = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RAT_REWARD };
        Interact(target, player);
        Check(!target.IsLocked && player.carriedConsumables.ResourcefulRatKeys == 0
            && player.carriedConsumables.KeyBullets == 2
            && plugin.requests == 1 && plugin.publications == 0
            && plugin.lastLockMode == (byte)InteractableLock.InteractableLockMode.RAT_REWARD
            && plugin.lastWant == DoorLockWire.WantUnlocked,
            "client rat reward native unlock spends one rat key and sends WantUnlocked");

        plugin = Reset();
        plugin.IsClient = true;
        player = GameManager.Instance.PrimaryPlayer;
        player.carriedConsumables.ResourcefulRatKeys = 0;
        target = new InteractableLock { lockMode = InteractableLock.InteractableLockMode.RAT_REWARD };
        Interact(target, player);
        Check(target.IsLocked && target.spriteAnimator.noKeyAnimations == 1
            && plugin.requests == 0 && plugin.publications == 0,
            "client rat reward without rat key keeps native feedback without sending");

        // Known-open rat locks in doorStateById skip native Interact so a second player does not waste a rare key.
        foreach (InteractableLock.InteractableLockMode ratMode in new[] {
            InteractableLock.InteractableLockMode.RESOURCEFUL_RAT,
            InteractableLock.InteractableLockMode.RAT_REWARD })
        {
            plugin = Reset();
            plugin.IsClient = true;
            player = GameManager.Instance.PrimaryPlayer;
            player.passiveItems.Add(new SpecialKeyItem { PickupObjectId = 727, keyType = SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR });
            target = new InteractableLock { lockMode = ratMode };
            plugin.doorStateById[target.transform.position.id] = DoorLockWire.StateUnlocked;
            bool knownOpenCaptured;
            bool allowNative = EtgMultiplayerPlugin.NativeLockInteractPrefix(target, player, out knownOpenCaptured);
            Check(!allowNative && !knownOpenCaptured && plugin.doorLockStateDuplicates == 1,
                "known-open rat lock prefix blocks native and clears postfix state " + ratMode);
            Interact(target, player);
            Check(target.IsLocked && player.passiveItems.Count == 1
                && player.carriedConsumables.ResourcefulRatKeys == 1
                && player.carriedConsumables.KeyBullets == 2
                && target.spriteAnimator.unlockAnimations == 0 && target.spriteAnimator.noKeyAnimations == 0
                && plugin.requests == 0 && plugin.publications == 0 && plugin.doorLockStateDuplicates == 2,
                "known-open rat lock skips native debit and request " + ratMode);

            // StateLocked in doorStateById still allows native unlock and WantUnlocked.
            plugin = Reset();
            plugin.IsClient = true;
            player = GameManager.Instance.PrimaryPlayer;
            player.passiveItems.Add(new SpecialKeyItem { PickupObjectId = 727, keyType = SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR });
            target = new InteractableLock { lockMode = ratMode };
            plugin.doorStateById[target.transform.position.id] = DoorLockWire.StateLocked;
            Interact(target, player);
            Check(!target.IsLocked && plugin.requests == 1 && plugin.lastWant == DoorLockWire.WantUnlocked
                && plugin.doorLockStateDuplicates == 0,
                "locked rat lock entry in doorStateById still allows native unlock " + ratMode);
        }

        // Non-paying peer replay via ForceUnlock opens both rat locks with unlock animation and zero debit.
        foreach (InteractableLock.InteractableLockMode ratMode in new[] {
            InteractableLock.InteractableLockMode.RESOURCEFUL_RAT,
            InteractableLock.InteractableLockMode.RAT_REWARD })
        {
            plugin = Reset();
            plugin.IsClient = true;
            player = GameManager.Instance.PrimaryPlayer;
            player.passiveItems.Add(new SpecialKeyItem { PickupObjectId = 727, keyType = SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR });
            target = new InteractableLock { lockMode = ratMode };
            plugin.applyingDoorState = true;
            target.ForceUnlock();
            EtgMultiplayerPlugin.DoorLockUnlockedPostfix(target);
            Check(!target.IsLocked && target.spriteAnimator.unlockAnimations == 1
                && player.passiveItems.Count == 1 && player.carriedConsumables.ResourcefulRatKeys == 1
                && player.carriedConsumables.KeyBullets == 2
                && plugin.requests == 0 && plugin.publications == 0,
                "rat replay ForceUnlock opens with animation without charging peer " + ratMode);
        }
        foreach (int mode in new[] { 0, 1, 2, 3, 4, 5, 6, 7 })
        {
            plugin = Reset();
            player = GameManager.Instance.PrimaryPlayer;
            target = new InteractableLock();
            if (mode == 0) plugin.sessionStarted = false;
            if (mode == 1) plugin.applyingDoorState = true;
            if (mode == 2) EtgMultiplayerPlugin.doorLockSyncEnabled = false;
            if (mode == 3) EtgMultiplayerPlugin.Instance = null;
            if (mode == 4) player = new PlayerController();
            if (mode == 5) GameManager.Instance = null;
            if (mode == 6) target.Suppress = true;
            if (mode == 7) target.IsBusted = true;
            Interact(target, player);
            Check(plugin.publications == 0 && plugin.requests == 0, "ineligible host interaction not published " + mode);
        }
        plugin = Reset();
        plugin.IsClient = true;
        player = GameManager.Instance.PrimaryPlayer;
        target = new InteractableLock();
        Interact(target, player);
        Check(target.IsLocked && player.carriedConsumables.KeyBullets == 2 && plugin.requests == 1
            && plugin.lastWant == DoorLockWire.WantKey && plugin.publications == 0,
            "client still requests before native unlock and debit");
        plugin.applyingDoorState = true;
        target.ForceUnlock();
        EtgMultiplayerPlugin.DoorLockUnlockedPostfix(target);
        Check(!target.IsLocked && player.carriedConsumables.KeyBullets == 2 && plugin.requests == 1,
            "state replay unlock does not request again or charge observer");
        plugin = Reset();
        plugin.IsClient = true;
        player = GameManager.Instance.PrimaryPlayer;
        player.carriedConsumables.KeyBullets = 0;
        target = new InteractableLock();
        Interact(target, player);
        Check(target.IsLocked && target.spriteAnimator.noKeyAnimations == 1 && plugin.requests == 0,
            "client without key keeps native feedback");

        plugin = Reset();
        player = GameManager.Instance.PrimaryPlayer;
        target = new InteractableLock();
        bool captured;
        Check(EtgMultiplayerPlugin.NativeLockInteractPrefix(target, player, out captured) && captured,
            "host prefix captures eligible locked state and allows native");
        EtgMultiplayerPlugin.NativeLockInteractPostfix(target, captured);
        Check(plugin.publications == 0, "skipped native unlock is not success");
        target.IsLocked = false;
        target.IsBusted = true;
        EtgMultiplayerPlugin.NativeLockInteractPostfix(target, captured);
        Check(plugin.publications == 0, "busted outcome not reported as unlock");
        target.IsBusted = false;
        plugin.IsClient = true;
        EtgMultiplayerPlugin.NativeLockInteractPostfix(target, captured);
        Check(plugin.publications == 0 && plugin.requests == 0, "role change before postfix does not publish");
        plugin.IsClient = false;
        plugin.sessionStarted = false;
        EtgMultiplayerPlugin.NativeLockInteractPostfix(target, captured);
        Check(plugin.publications == 0, "ended session does not publish captured transition");
        plugin.sessionStarted = true;
        plugin.applyingDoorState = true;
        EtgMultiplayerPlugin.NativeLockInteractPostfix(target, captured);
        Check(plugin.publications == 0, "replay before postfix suppresses publication");
        plugin.applyingDoorState = false;
        EtgMultiplayerPlugin.doorLockSyncEnabled = false;
        EtgMultiplayerPlugin.NativeLockInteractPostfix(target, captured);
        Check(plugin.publications == 0, "disabled sync before postfix suppresses publication");
        EtgMultiplayerPlugin.NativeLockInteractPrefix(null, null, out captured);
        Check(!captured, "null inputs not eligible");
        EtgMultiplayerPlugin.NativeLockInteractPostfix(null, true);
    }
    public static int Main()
    {
        try { Run(); Console.WriteLine("PASS checks=" + checks); return 0; }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); return 1; }
    }
}
