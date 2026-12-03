using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using UnityEngine;
using HarmonyLib;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public IntVector2 ToIntVector2() { return new IntVector2((int)x, (int)y); }
        public static bool operator ==(Vector2 first, Vector2 second) { return first.x == second.x && first.y == second.y; }
        public static bool operator !=(Vector2 first, Vector2 second) { return !(first == second); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y;
        public Vector3(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public class Transform { public Vector3 position; }
    public static class Time { public static float unscaledTime; }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}
public static class RoomPosition
{
    public static RoomHandler GetAbsoluteRoom(this Vector2 position) { return World.RoomAt(position.x); }
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return World.RoomAt(position.x); }
}
namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public string name;
        public bool EverHadEnemies = true, enemies = true, reward = true;
        public int resets;
        public Action afterReset;
        public List<RoomHandler> DarkSoulsRoomResetDependencies;
        public bool HasActiveEnemies(ActiveEnemyType type) { return enemies; }
        public void ResetPredefinedRoomLikeDarkSouls()
        {
            resets++;
            World.events.Add("reset:" + name);
            if (afterReset != null) afterReset();
            if (DarkSoulsRoomResetDependencies != null)
                foreach (RoomHandler dependency in DarkSoulsRoomResetDependencies)
                {
                    dependency.reward = false;
                    dependency.ResetPredefinedRoomLikeDarkSouls();
                }
        }
    }
    public class DungeonData
    {
        public RoomHandler Entrance;
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return World.RoomAt(position.x); }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}
public class PlayerController
{
    public enum EscapeSealedRoomStyle { NONE, DEATH_SEQUENCE, ESCAPE_SPIN, GRIP_MASTER, TELEPORTER }
}
public class SpeculativeRigidbody { public Vector2 UnitCenter; }
public class Projectile
{
    public Transform transform = new Transform();
    public SpeculativeRigidbody specRigidbody;
    public int deaths;
    public void DieInAir()
    {
        deaths++;
        World.events.Add("die");
        StaticReferenceManager.live.Remove(this);
    }
}
public static class StaticReferenceManager
{
    public static readonly List<Projectile> live = new List<Projectile>();
    private static readonly ReadOnlyCollection<Projectile> view = live.AsReadOnly();
    public static ReadOnlyCollection<Projectile> AllProjectiles
    {
        get { World.events.Add("get"); return view; }
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, Flags); }
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, Flags); }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name, Flags).GetGetMethod(true); }
    }
    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public List<Label> labels = new List<Label>();
        public List<string> blocks = new List<string>();
        public CodeInstruction(OpCode code, object value = null) { opcode = code; operand = value; }
        public CodeInstruction(CodeInstruction other)
        {
            opcode = other.opcode; operand = other.operand;
            labels.AddRange(other.labels); blocks.AddRange(other.blocks);
        }
        public bool Calls(MethodInfo method)
        {
            return (opcode == OpCodes.Call || opcode == OpCodes.Callvirt) && Equals(operand, method);
        }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        public bool sessionStarted = true, IsClient;
        public int activeItemAnswerGeneration;
        public uint sessionEpoch = 1;
        public readonly bool[] present = new bool[4], down = new bool[4];
        public readonly Vector2[] positions = new Vector2[4];
        private long activeItemEscapeWorldHalves, activeItemEscapeProjectilesCleared, activeItemRopeWorldHalves;
        private bool IsCoopDown(int slot) { return down[slot]; }
        private sealed class Peer { public Guid incarnationId = Guid.NewGuid(); }
        private sealed class ActiveItemAnswer { public bool ownerAcked = true, escapeWorldPending = true; }
        private readonly Peer fixturePeer = new Peer();
        private readonly Dictionary<Guid, Dictionary<uint, ActiveItemAnswer>> activeItemAnswers =
            new Dictionary<Guid, Dictionary<uint, ActiveItemAnswer>>();
        private bool TryPeerBySlot(int slot, out Peer peer) { peer = fixturePeer; return present[slot]; }
        private bool IsRoomOccupiedForReset(RoomHandler room, bool dependencies)
        { return EscapeRoomOccupied(room, dependencies); }
        public int gripDeferrals;
        private void DeferGripMasterRoomReset(RoomHandler room, bool force) { gripDeferrals++; }
        public Action positionObserved;
        private bool TryCoopPosition(int slot, out Vector2 position)
        {
            position = positions[slot];
            if (positionObserved != null) positionObserved();
            return present[slot];
        }
        private static string RoomName(RoomHandler room) { return room == null ? "none" : room.name; }
        private void LogBoth(string value) { }
        public IEnumerator Run(bool rope, RoomHandler from, RoomHandler to, int slot)
        {
            activeItemAnswers[fixturePeer.incarnationId] = new Dictionary<uint, ActiveItemAnswer> {
                { 1, new ActiveItemAnswer() } };
            return rope ? HostRopeWorldHalf(from, to, slot, 1) : HostEscapeWorldHalf(from, to, slot, 1);
        }
        public long Halves { get { return activeItemEscapeWorldHalves + activeItemRopeWorldHalves; } }
        public long Cleared { get { return activeItemEscapeProjectilesCleared; } }
    }
}
public static class World
{
    public static RoomHandler source, destination, dependency, grandchild;
    public static readonly List<string> events = new List<string>();
    public static RoomHandler RoomAt(float horizontal)
    {
        if (horizontal < 10) return source;
        if (horizontal < 20) return destination;
        return horizontal < 30 ? dependency : grandchild;
    }
    public static EtgMultiplayer.EtgMultiplayerPlugin Reset()
    {
        source = new RoomHandler { name = "source" };
        destination = new RoomHandler { name = "destination" };
        dependency = new RoomHandler { name = "dependency" };
        grandchild = new RoomHandler { name = "grandchild" };
        events.Clear(); StaticReferenceManager.live.Clear(); Time.unscaledTime = 0;
        GameManager.Instance = new GameManager();
        GameManager.Instance.Dungeon.data.Entrance = destination;
        var plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = plugin;
        Place(plugin, 0, 15);
        return plugin;
    }
    public static void Place(EtgMultiplayer.EtgMultiplayerPlugin plugin, int slot, float horizontal)
    {
        plugin.present[slot] = true;
        plugin.positions[slot] = new Vector2(horizontal, 2);
    }
    public static Projectile Shot(float horizontal, bool beam = false)
    {
        var shot = new Projectile { specRigidbody = beam ? null : new SpeculativeRigidbody { UnitCenter = new Vector2(horizontal, 2) } };
        shot.transform.position = new Vector3(horizontal, 2);
        StaticReferenceManager.live.Add(shot);
        return shot;
    }
}
public static class EscapeWorldTests
{
    private static int checks, failures;
    private static void Check(string name, bool value)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static void Ownership()
    {
        foreach (PlayerController.EscapeSealedRoomStyle style in new[] {
            PlayerController.EscapeSealedRoomStyle.TELEPORTER, PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN })
        {
            var plugin = World.Reset();
            World.Place(plugin, 1, 5);
            EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, style);
            Check("occupied-source-" + style, World.source.resets == 0);
            plugin.down[1] = true;
            EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, style);
            Check("downed-not-live-" + style, World.source.resets == 1);
            plugin.down[1] = false; plugin.present[1] = false;
            EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, style);
            Check("disconnected-not-occupant-" + style, World.source.resets == 2);
            plugin.IsClient = true;
            EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, style);
            Check("client-no-world-reset-" + style, World.source.resets == 2);
        }
        var host = World.Reset();
        World.Place(host, 0, 5);
        EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, PlayerController.EscapeSealedRoomStyle.TELEPORTER);
        Check("initiator-still-source-is-not-excluded", World.source.resets == 0);
        host.sessionStarted = false;
        EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, PlayerController.EscapeSealedRoomStyle.TELEPORTER);
        Check("offline-original-reset", World.source.resets == 1);
        host.sessionStarted = true;
        foreach (PlayerController.EscapeSealedRoomStyle style in new[] {
            PlayerController.EscapeSealedRoomStyle.NONE, PlayerController.EscapeSealedRoomStyle.DEATH_SEQUENCE })
        {
            int before = World.source.resets;
            EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, style);
            Check("other-style-original-reset-" + style, World.source.resets == before + 1);
            Check("other-style-original-live-view-" + style,
                ReferenceEquals(StaticReferenceManager.AllProjectiles,
                    EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldProjectiles(World.source, style)));
        }
        host = World.Reset();
        World.Place(host, 1, 5);
        EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, PlayerController.EscapeSealedRoomStyle.GRIP_MASTER);
        Check("occupied-grip-master-defers", World.source.resets == 0 && host.gripDeferrals == 1);
        host = World.Reset();
        World.source.DarkSoulsRoomResetDependencies = new List<RoomHandler> { World.dependency };
        World.dependency.DarkSoulsRoomResetDependencies = new List<RoomHandler> { World.grandchild };
        World.Place(host, 3, 35);
        EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN);
        Check("grandchild-preserves-whole-reset-and-reward", World.source.resets == 0
            && World.dependency.resets == 0 && World.grandchild.resets == 0
            && World.dependency.reward && World.grandchild.reward);
        World.Shot(5);
        Check("dependency-occupancy-does-not-expand-projectile-scope",
            EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldProjectiles(World.source, PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN).Count == 1);
        host.present[3] = false;
        EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldReset(World.source, PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN);
        Check("empty-chain-keeps-native-recursion", World.source.resets == 1
            && World.dependency.resets == 1 && World.grandchild.resets == 1 && !World.grandchild.reward);
    }
    private static void Projectiles()
    {
        var plugin = World.Reset();
        var source = World.Shot(5);
        var other = World.Shot(15);
        var beam = World.Shot(6, true);
        var otherBeam = World.Shot(16, true);
        var chosen = EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldProjectiles(World.source, PlayerController.EscapeSealedRoomStyle.TELEPORTER);
        Check("only-source-including-beam-without-body", chosen.Count == 2 && chosen.Contains(source) && chosen.Contains(beam));
        for (int index = chosen.Count - 1; index >= 0; index--) chosen[index].DieInAir();
        Check("snapshot-reverse-clear-once", source.deaths == 1 && beam.deaths == 1 && other.deaths == 0 && otherBeam.deaths == 0);
        var snapshot = EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldProjectiles(World.source, PlayerController.EscapeSealedRoomStyle.TELEPORTER);
        World.Shot(5);
        Check("snapshot-does-not-grow", snapshot.Count == 0);
        World.Place(plugin, 2, 5);
        Check("live-source-preserves-projectiles",
            EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldProjectiles(World.source, PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN).Count == 0);
        plugin.present[2] = false; plugin.IsClient = true;
        Check("client-does-not-clear-world", EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldProjectiles(
            World.source, PlayerController.EscapeSealedRoomStyle.TELEPORTER).Count == 0);
        plugin.sessionStarted = false;
        Check("offline-original-live-view", ReferenceEquals(StaticReferenceManager.AllProjectiles,
            EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldProjectiles(World.source, PlayerController.EscapeSealedRoomStyle.TELEPORTER)));
    }
    private static void Arrival()
    {
        foreach (bool rope in new[] { false, true })
        {
            var plugin = World.Reset();
            World.Place(plugin, 1, 5);
            var old = World.Shot(5);
            var other = World.Shot(15);
            Projectile added = null;
            World.source.afterReset = delegate { added = World.Shot(6, true); };
            IEnumerator routine = plugin.Run(rope, World.source, World.destination, 1);
            Check("wait-before-arrival-" + rope, routine.MoveNext() && World.source.resets == 0 && old.deaths == 0);
            World.Place(plugin, 1, 15);
            Check("arrive-completes-" + rope, !routine.MoveNext() && plugin.Halves == 1);
            Check("reset-before-current-projectile-snapshot-" + rope, World.source.resets == 1
                && added != null && added.deaths == 1 && old.deaths == 1 && other.deaths == 0
                && World.events.IndexOf("reset:source") < World.events.IndexOf("get"));
            plugin = World.Reset();
            World.Place(plugin, 1, 15); World.Place(plugin, 2, 5);
            var retained = World.Shot(5);
            Check("arrival-does-not-interrupt-stayer-" + rope, !plugin.Run(rope, World.source, World.destination, 1).MoveNext()
                && World.source.resets == 0 && retained.deaths == 0);
            foreach (float expired in new[] { 6f, 6.1f })
            {
                plugin = World.Reset(); World.Place(plugin, 1, 5);
                var shot = World.Shot(5);
                routine = plugin.Run(rope, World.source, World.destination, 1);
                routine.MoveNext(); Time.unscaledTime = expired;
                Check("deadline-is-not-arrival-" + rope + "-" + expired, !routine.MoveNext()
                    && plugin.Halves == 0 && World.source.resets == 0 && shot.deaths == 0 && World.events.Count == 0);
            }
            plugin = World.Reset(); World.Place(plugin, 1, 15);
            World.source.EverHadEnemies = true; World.source.enemies = false;
            var leftover = World.Shot(5);
            plugin.Run(rope, World.source, World.destination, 1).MoveNext();
            Check("cleared-room-keeps-no-reset-but-clears-source-" + rope, World.source.resets == 0 && leftover.deaths == 1);
            plugin = World.Reset(); World.Place(plugin, 1, 15);
            World.source.EverHadEnemies = false; World.source.enemies = false;
            plugin.Run(rope, World.source, World.destination, 1).MoveNext();
            Check("never-enemy-room-keeps-original-reset-" + rope, World.source.resets == 1);
        }
        var entrance = World.Reset(); World.Place(entrance, 1, 15);
        GameManager.Instance.Dungeon.data.Entrance = World.source;
        var entranceShot = World.Shot(5);
        entrance.Run(true, World.source, World.destination, 1).MoveNext();
        Check("rope-entrance-skips-reset-not-clear", World.source.resets == 0 && entranceShot.deaths == 1);
    }
    private static void Transpiler()
    {
        var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("EscapeWorldFakeIterators"), AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule("main");
        foreach (bool delayed in new[] { true, false })
        {
            var builder = module.DefineType(delayed ? "<DelayedRoomReset>Fixture" : "<HandleResetAndRespawn_CR>Fixture");
            builder.DefineField(delayed ? "targetRoom" : "roomToReset", typeof(RoomHandler), FieldAttributes.Public);
            builder.DefineField("allProjectiles", typeof(ReadOnlyCollection<Projectile>), FieldAttributes.Public);
            if (!delayed) builder.DefineField("escapeStyle", typeof(PlayerController.EscapeSealedRoomStyle), FieldAttributes.Public);
            var method = builder.DefineMethod("MoveNext", MethodAttributes.Public, typeof(bool), Type.EmptyTypes);
            method.GetILGenerator().Emit(OpCodes.Ldc_I4_0); method.GetILGenerator().Emit(OpCodes.Ret);
            Type type = builder.CreateType();
            FieldInfo room = type.GetField(delayed ? "targetRoom" : "roomToReset");
            var original = new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, room),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(RoomHandler), "ResetPredefinedRoomLikeDarkSouls")),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Call, AccessTools.PropertyGetter(typeof(StaticReferenceManager), "AllProjectiles")),
                new CodeInstruction(OpCodes.Stfld, type.GetField("allProjectiles")), new CodeInstruction(OpCodes.Ret) };
            var generator = new DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator();
            Label resetLabel = generator.DefineLabel(), getterLabel = generator.DefineLabel();
            original[2].labels.Add(resetLabel); original[4].labels.Add(getterLabel); original[4].blocks.Add("begin");
            var patched = new List<CodeInstruction>(EtgMultiplayer.EtgMultiplayerPlugin.EscapeWorldTranspiler(original, type.GetMethod("MoveNext")));
            int added = delayed ? 4 : 6;
            Check("synthetic-only-two-sites-change-" + delayed, patched.Count == original.Count + added
                && patched[0].opcode == OpCodes.Ldarg_0 && Equals(patched[1].operand, room)
                && patched[patched.Count - 2].opcode == OpCodes.Stfld && patched[patched.Count - 1].opcode == OpCodes.Ret);
            int resetCall = delayed ? 3 : 4, getterStart = resetCall + 2, getterCall = getterStart + (delayed ? 3 : 4);
            Check("synthetic-stack-and-return-signatures-" + delayed,
                patched[resetCall].opcode == OpCodes.Call
                && Equals(patched[resetCall].operand, AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "EscapeWorldReset"))
                && Equals(patched[getterCall].operand, AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "EscapeWorldProjectiles"))
                && patched[getterStart].opcode == OpCodes.Ldarg_0 && Equals(patched[getterStart + 1].operand, room));
            Check("synthetic-labels-blocks-go-to-first-injection-" + delayed,
                patched[2].labels.Contains(resetLabel) && patched[getterStart].labels.Contains(getterLabel)
                && patched[getterStart].blocks.Count == 1 && patched[resetCall].labels.Count == 0);
            Check("synthetic-input-metadata-not-mutated-" + delayed,
                original[2].labels.Count == 1 && original[4].labels.Count == 1 && original[4].blocks.Count == 1);
            Check("synthetic-style-loaded-correctly-" + delayed, delayed
                ? patched[2].opcode == OpCodes.Ldc_I4 && (int)patched[2].operand == (int)PlayerController.EscapeSealedRoomStyle.TELEPORTER
                : patched[2].opcode == OpCodes.Ldarg_0 && Equals(patched[3].operand, type.GetField("escapeStyle")));
        }
    }
    private static void RopeLifetime()
    {
        for (int invalidation = 0; invalidation < 6; invalidation++)
        {
            var plugin = World.Reset();
            World.Place(plugin, 1, 5);
            Projectile shot = World.Shot(5);
            IEnumerator routine = plugin.Run(true, World.source, World.destination, 1);
            Check("rope-lifetime-start-" + invalidation, routine.MoveNext());
            if (invalidation == 0) plugin.activeItemAnswerGeneration++;
            if (invalidation == 1) plugin.sessionEpoch++;
            if (invalidation == 2) plugin.sessionStarted = false;
            if (invalidation == 3) GameManager.Instance = null;
            if (invalidation == 4) GameManager.Instance.Dungeon = null;
            if (invalidation == 5) GameManager.Instance.Dungeon.data = null;
            World.Place(plugin, 1, 15);
            Check("rope-invalidated-never-resets-" + invalidation, !routine.MoveNext()
                && plugin.Halves == 0 && World.source.resets == 0 && shot.deaths == 0);
        }
        var landing = World.Reset();
        World.Place(landing, 1, 15);
        landing.positionObserved = delegate { landing.activeItemAnswerGeneration++; };
        Check("rope-generation-changed-at-arrival", !landing.Run(true, World.source, World.destination, 1).MoveNext()
            && landing.Halves == 0 && World.source.resets == 0);
        World.Reset();
    }
    public static int Main()
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        foreach (Action scenario in new Action[] { Ownership, Projectiles, Arrival, Transpiler, RopeLifetime })
            try { scenario(); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + scenario.Method.Name + " " + error.GetType().Name + ":" + error.Message); }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
