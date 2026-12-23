using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

// Offline harness: executes the extracted product hook installer and prefix.
// Door methods below model only the relevant native entry ordering, including
// FINAL's latch-before-UnsealInternal. This is not an animation or live-game test.
namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public readonly MethodInfo method;
        public HarmonyMethod(MethodInfo value)
        {
            if (value == null) throw new ArgumentNullException("value");
            method = value;
        }
        public HarmonyMethod(Type type, string name) : this(AccessTools.Method(type, name)) { }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static);
        }
        public static MethodInfo Method(Type type, string name, Type[] arguments)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static, null, arguments, null);
        }
    }
    public sealed class Harmony
    {
        public static Harmony Current;
        public readonly Dictionary<MethodInfo, HarmonyMethod> prefixes = new Dictionary<MethodInfo, HarmonyMethod>();
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null)
        {
            if (original == null) throw new ArgumentNullException("original");
            if (prefix != null) prefixes.Add(original, prefix);
        }
        public static bool Allows(DungeonDoorController door, string name)
        {
            HarmonyMethod prefix;
            if (Current == null || !Current.prefixes.TryGetValue(AccessTools.Method(typeof(DungeonDoorController), name), out prefix))
                return true;
            MethodInfo original = AccessTools.Method(typeof(DungeonDoorController), name);
            object[] arguments = prefix.method.GetParameters().Length == 1
                ? new object[] { door } : new object[] { door, original };
            return (bool)prefix.method.Invoke(null, arguments);
        }
    }
}

public struct Vector2 { }
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal }
public sealed class PixelCollider { }
public sealed class DraGunRoomPlaceable
{
    private void Start() { }
    private void Update() { }
    public void ExtendDeathBridge() { }
}
public sealed class DraGunController { private void PlayerMovementRestrictor() { } }
public sealed class DemonWallController { private void Update() { } private void PlayerEnteredRoom() { } }
public sealed class HelicopterSeekTargetBehavior { private void Update() { } }
public sealed class RoomHandler { public void PlayerEnter() { } }
public sealed class PlayerController { public RoomHandler CurrentRoom; }
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public sealed class GenericIntroDoer { public void TriggerSequence() { } private void EndSequence() { } }
public sealed class MetalGearRatIntroDoer { public void EndIntro() { } }
public sealed class MegalichIntroDoer { public void EndIntro() { } }
public sealed class InfinilichIntroDoer { public void EndIntro() { } }
public sealed class GatlingGullIntroDoer { public void TriggerSequence() { } private void InvariantUpdate() { } }
public sealed class BehaviorSpeculator { private void Update() { } }
public sealed class HealthHaver
{
    public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types,
        DamageCategory category, bool ignore, PixelCollider collider, bool ignoreInvulnerability) { }
}

public sealed class DungeonDoorController
{
    public enum DungeonDoorMode { Ordinary, BOSS_DOOR_ONLY_UNSEALS, FINAL_BOSS_DOOR }
    public DungeonDoorMode Mode = DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS;
    public bool IsSealed = true;
    public bool finalHasOpened;
    public bool roomCanUnseal = true;
    public bool KeepBossDoorSealed;
    public int updates, unseals, opens, seals;
    public void ProximityFrame() { Update(); }
    public void DirectUnseal() { UnsealInternal(); }
    private void Update()
    {
        if (!Harmony.Allows(this, "Update")) return;
        updates++;
        // DungeonDoorController.Update: finalHasOpened changes BEFORE calling
        // UnsealInternal. Guarding only UnsealInternal would consume this latch.
        if (!roomCanUnseal || !IsSealed) return;
        if (Mode == DungeonDoorMode.FINAL_BOSS_DOOR && !finalHasOpened)
        {
            finalHasOpened = true;
            UnsealInternal();
        }
        else if (Mode == DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS && !KeepBossDoorSealed) UnsealInternal();
    }
    private void UnsealInternal()
    {
        if (!Harmony.Allows(this, "UnsealInternal") || !IsSealed) return;
        IsSealed = false;
        unseals++;
    }
    public void DoUnseal(RoomHandler room)
    {
        if (!Harmony.Allows(this, "DoUnseal")) return;
        if (IsSealed) UnsealInternal();
    }
    public void Open(bool flipped = false)
    {
        if (!Harmony.Allows(this, "Open")) return;
        if (Mode == DungeonDoorMode.Ordinary && !IsSealed) opens++;
    }
    public void DoSeal(RoomHandler room) { IsSealed = true; seals++; }
    public void Close() { }
}

public partial class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    private bool sessionStarted;
    private bool IsClient;
    private void InstallBossSilentIntroHooks(Harmony harmony) { }
    private sealed class BossAssembly
    {
        public int key;
        public RoomHandler room;
        public bool bound;
        public byte phase;
        public DungeonDoorController door;
    }
    private sealed class NetworkRoom { public byte flags; public int enemies; }
    private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
    private readonly Dictionary<int, BossAssembly> bossAssemblies = new Dictionary<int, BossAssembly>();
    private static void LogBoth(string text) { }
    public static void ClientDraGunRoomStart() { }
    public static void ClientDraGunRoomUpdatePrefix() { }
    public static void DragunMovementRestrictorPrefix() { }
    public static void DragunDeathBridgePostfix() { }
    public static void DemonWallUpdatePrefix() { }
    public static void DemonWallPlayerEnteredPrefix() { }
    public static void BossRoomEntryPrefix() { }
    public static void BossAssemblyIntroPrefix() { }
    public static void GullDispatchedPhaseTranspiler() { }
    public static void BossAssemblyBehaviorPrefix() { }
    public static void HostSpecificIntroEndPostfix() { }
    public static void HostHelicopterIntroEndPostfix() { }
    public static void HelicopterSeekTargetUpdatePrefix() { }
    public static void BossAssemblyDamagePrefix() { }
    private static int checks, failures;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) failures++;
        Console.WriteLine((value ? "PASS " : "FAIL ") + name);
    }
    private static void CheckEntryPolicy(DungeonDoorController door, bool allowed, string state)
    {
        foreach (string method in new[] { "DoUnseal", "Update", "UnsealInternal", "Open" })
            Check(Harmony.Allows(door, method) == allowed,
                state + (allowed ? " allows native " : " blocks native ") + method);
    }
    public static int Main()
    {
        var plugin = new EtgMultiplayerPlugin { sessionStarted = true };
        Instance = plugin;
        Harmony.Current = new Harmony();
        plugin.InstallBossAssemblyHooks(Harmony.Current);
        foreach (string method in new[] { "DoUnseal", "Update", "UnsealInternal", "Open" })
        {
            HarmonyMethod prefix;
            Check(Harmony.Current.prefixes.TryGetValue(AccessTools.Method(typeof(DungeonDoorController), method), out prefix)
                && prefix.method == AccessTools.Method(typeof(EtgMultiplayerPlugin), "BossAssemblyDoorPrefix"),
                "installs phase guard on " + method);
        }
        Check(!Harmony.Current.prefixes.ContainsKey(AccessTools.Method(typeof(DungeonDoorController), "DoSeal"))
            && !Harmony.Current.prefixes.ContainsKey(AccessTools.Method(typeof(DungeonDoorController), "Close")),
            "native combat sealing and closing are not patched");
        var door = new DungeonDoorController();
        var gate = new BossAssembly { bound = true, door = door };
        plugin.bossAssemblies.Add(1, gate);
        CheckEntryPolicy(door, false, "gathering");
        gate.phase = 1;
        CheckEntryPolicy(door, false, "boarding");
        gate.phase = 2;
        CheckEntryPolicy(door, true, "committed");
        gate.phase = 0;
        Check(BossAssemblyDoorPrefix(new DungeonDoorController()), "unrelated door is not held");
        Check(BossAssemblyDoorPrefix(null), "null door is not held");
        gate.bound = false;
        Check(BossAssemblyDoorPrefix(door), "unbound door is not held");
        gate.bound = true;
        plugin.sessionStarted = false;
        CheckEntryPolicy(door, true, "offline");
        plugin.sessionStarted = true;
        Instance = null;
        CheckEntryPolicy(door, true, "no plugin");
        Instance = plugin;

        foreach (DungeonDoorController.DungeonDoorMode mode in new[] {
            DungeonDoorController.DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS,
            DungeonDoorController.DungeonDoorMode.FINAL_BOSS_DOOR })
        {
            gate.phase = 0;
            door = new DungeonDoorController { Mode = mode };
            gate.door = door;
            for (int frame = 0; frame < 300; frame++)
            {
                gate.phase = (byte)(frame < 150 ? 0 : 1);
                door.ProximityFrame();
                door.DoUnseal(new RoomHandler());
                door.DirectUnseal();
            }
            Check(door.IsSealed && door.updates == 0 && door.unseals == 0,
                mode + " repeated proximity and unseal attempts stay closed before commit");
            Check(!door.finalHasOpened, mode + " first-open latch is not consumed while held");
            gate.phase = 2;
            door.ProximityFrame();
            Check(!door.IsSealed && door.updates == 1 && door.unseals == 1,
                mode + " native proximity resumes after commit");
            Check(mode != DungeonDoorController.DungeonDoorMode.FINAL_BOSS_DOOR || door.finalHasOpened,
                mode + " native first-open latch resumes after commit");
            door.roomCanUnseal = false;
            door.DoSeal(new RoomHandler());
            door.ProximityFrame();
            Check(door.IsSealed && door.seals == 1 && door.unseals == 1,
                mode + " combat room conditions still keep the door sealed");
            door.roomCanUnseal = true;
            door.DoUnseal(new RoomHandler());
            Check(!door.IsSealed && door.unseals == 2,
                mode + " native postcombat unseal remains available");
        }
        door = new DungeonDoorController { KeepBossDoorSealed = true };
        gate.door = door;
        gate.phase = 2;
        door.ProximityFrame();
        Check(door.IsSealed && door.unseals == 0, "committed policy preserves native KeepBossDoorSealed");

        door = new DungeonDoorController { Mode = DungeonDoorController.DungeonDoorMode.Ordinary, IsSealed = false };
        gate.door = door;
        gate.phase = 0;
        door.Open();
        Check(door.opens == 0, "ordinary entrance open entry is guarded even before native sealing");
        gate.phase = 2;
        door.Open();
        Check(door.opens == 1, "ordinary entrance open entry resumes after commit");
        gate.phase = 0;
        plugin.bossAssemblies.Add(2, new BossAssembly { bound = true, phase = 2, door = new DungeonDoorController() });
        Check(!BossAssemblyDoorPrefix(door), "another committed assembly cannot release a held door");

        // The client has no native enemies: roomCanUnseal deliberately remains
        // true. Only the authoritative room state can withhold proximity opening.
        var combatRoom = new RoomHandler();
        var player = new PlayerController { CurrentRoom = combatRoom };
        GameManager.Instance = new GameManager { PrimaryPlayer = player };
        gate.room = combatRoom; gate.key = 71; gate.phase = 2;
        plugin.IsClient = true;
        foreach (DungeonDoorController.DungeonDoorMode mode in new[] {
            DungeonDoorController.DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS,
            DungeonDoorController.DungeonDoorMode.FINAL_BOSS_DOOR })
        {
            door = new DungeonDoorController { Mode = mode };
            gate.door = door;
            var state = new NetworkRoom { flags = 1, enemies = 4 };
            plugin.networkRooms[gate.key] = state;
            for (int frame = 0; frame < 120; frame++) door.ProximityFrame();
            Check(door.IsSealed && door.unseals == 0 && !door.finalHasOpened,
                mode + " client combat cannot auto-open from an empty native enemy list");
            state.flags = 0;
            Check(!Harmony.Allows(door, "Update"), "client live enemy count alone blocks proximity");
            state.flags = 1; state.enemies = 0;
            Check(!Harmony.Allows(door, "Update"), "client authoritative seal alone blocks proximity");
            plugin.networkRooms.Clear();
            Check(!Harmony.Allows(door, "Update"), "client missing room authority cannot auto-open");
            plugin.networkRooms[gate.key] = state;
            player.CurrentRoom = new RoomHandler();
            Check(Harmony.Allows(door, "Update"), "remote combat does not seize an outside player's door");
            player.CurrentRoom = combatRoom;
            plugin.IsClient = false;
            Check(Harmony.Allows(door, "Update"), "host committed proximity remains native");
            plugin.IsClient = true;
            foreach (string method in new[] { "DoUnseal", "UnsealInternal", "Open" })
                Check(Harmony.Allows(door, method), "committed client native clear entry remains available " + method);
            state.flags = 0;
            Check(Harmony.Allows(door, "Update"), "authoritative empty unsealed room releases proximity");
            door.DoUnseal(combatRoom);
            Check(!door.IsSealed && door.unseals == 1, "authoritative room clear can unseal after combat");
        }
        door = new DungeonDoorController { Mode = DungeonDoorController.DungeonDoorMode.Ordinary };
        gate.door = door;
        plugin.networkRooms[gate.key] = new NetworkRoom { flags = 1, enemies = 4 };
        Check(Harmony.Allows(door, "Update"), "ordinary committed door retains native update maintenance");
        plugin.IsClient = false;
        GameManager.Instance = null;
        plugin.bossAssemblies.Clear();
        CheckEntryPolicy(door, true, "cleared assembly ledger");
        Console.WriteLine("checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
