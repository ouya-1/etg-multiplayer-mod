using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 first, Vector2 second)
        {
            return new Vector2(first.x - second.x, first.y - second.y);
        }
    }
    public sealed class Transform { public Vector2 position; }
    public class Component { public int Identity; public Transform transform = new Transform(); }
    public static class Object
    {
        public static readonly List<object> Scene = new List<object>();
        public static T[] FindObjectsOfType<T>() { return Scene.OfType<T>().ToArray(); }
    }
    public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static bool MissingHangingMethod;
        public static MethodInfo Method(Type type, string name)
        {
            if (MissingHangingMethod && type == typeof(HangingObjectController)) return null;
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}
class FlippableCover { }
public sealed class BasicTrapController : Component
{
    public int Triggers;
    public bool SawReplayScope;
    public void Trigger()
    {
        Triggers++;
        SawReplayScope = EtgMultiplayer.EtgMultiplayerPlugin.CurrentReplayScope;
    }
}
public sealed class HangingObjectController : Component
{
    public bool HasFallen;
    public int EntryCalls, FallStarts, Deregistrations;
    private void TriggerFallInteracted()
    {
        EntryCalls++;
        if (HasFallen) return;
        HasFallen = true;
        Deregistrations++;
        FallStarts++;
    }
}
public sealed class MinorBreakable : Component
{
    public bool IsBroken, canSpawnFairy, goopsOnBreak;
    public void Break() { IsBroken = true; }
}
public sealed class MajorBreakable : Component
{
    public bool IsDestroyed;
    public void Break(Vector2 direction) { IsDestroyed = true; }
}
public sealed class BreakableObject : Component { public void Break() { } }
public sealed class BreakableColumn : Component { }
namespace EtgMultiplayer
{
    public static class PressureDoorWire { public const byte EnvironmentKind = 8; }
    public static class FireplaceWire { public const byte EnvironmentKind = 9; }
    public static class KickableWire { public const byte EnvironmentKind = 10; }
    public static class CrestDoorWire { public const byte EnvironmentKind = 11; }
    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the hanging replay fixture."); }
        private static EtgMultiplayerPlugin current;
        private const byte EnvironmentTruthChestUnsealed = 8;
        private static int checks, failures;
        private bool IsClient = true, replayingTrap, replayingEnvironment;
        private bool sceneReady = true;
        private byte ProtocolRevision = 151;
        private uint sessionEpoch = 1;
        private int myFloor = 1;
        private int environmentReplaysThisFrame, environmentReplaysDeferred, environmentReplaysStale;
        private int environmentReplaysGaveUp, environmentReplaysGiveUpLogged;
        private long environmentReplaysPendingMax, hangingTriggerReplays;
        private long environmentColumnRegressions;
        private static MethodInfo hangingFallInteracted;
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
        public static bool CurrentReplayScope { get { return current.replayingTrap; } }
        private bool EnvironmentSceneReady() { return sceneReady; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static int EnvironmentId(byte kind, Component component) { return component.Identity; }
        private void LogBoth(string text) { }
        private void EnvironmentLogThrottled(string channel, string text) { }
        private double ProfileSeconds(long ticks) { return 0; }
        private void PerfDeferredWork(double milliseconds, string name) { }
        private void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0) { }
        private bool TryReplayTruthChestUnseal(int id)
        { throw new NotSupportedException("Truth chest replay is outside the hanging fixture."); }
        private void HandlePressureDoorState(byte[] packet) { throw new NotSupportedException("Pressure door is outside this fixture."); }
        private void HandleFireplaceState(byte[] packet) { throw new NotSupportedException("Fireplace is outside this fixture."); }
        private void HandleKickableState(byte[] packet) { throw new NotSupportedException("Kickable is outside this fixture."); }
        private void HandleCrestDoorState(byte[] packet) { throw new NotSupportedException("Crest door is outside this fixture."); }
        private void TryReplayDragunBridge(EnvironmentState state) { throw new NotSupportedException("Dragun bridge is outside this fixture."); }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(object spawn) { throw new NotSupportedException("Table is outside this fixture."); }
        private bool TryReplayChestOpen(Vector2 position) { throw new NotSupportedException("Chest is outside this fixture."); }
        private bool TryReplayMajorHitPoints(int id, Vector2 position, float hp) { throw new NotSupportedException("Major HP is outside this fixture."); }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source)
        {
            throw new NotSupportedException("Breakable lookup is outside this fixture.");
        }
        private BreakableColumn FindColumn(int id, Vector2 position) { throw new NotSupportedException("Column lookup is outside this fixture."); }
        private bool ReplayColumnState(BreakableColumn column, byte status) { throw new NotSupportedException("Column replay is outside this fixture."); }
        private bool PrepareKickableBreak(Component minor, Vector2 position) { throw new NotSupportedException("Kickable break is outside this fixture."); }
        private static void Check(string name, bool condition)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine("CHECK " + name + " " + (condition ? "PASS" : "FAIL"));
        }
        private static EtgMultiplayerPlugin New()
        {
            UnityEngine.Object.Scene.Clear();
            Time.unscaledTime = 0;
            AccessTools.MissingHangingMethod = false;
            hangingFallInteracted = null;
            current = new EtgMultiplayerPlugin();
            return current;
        }
        private static HangingObjectController Hanging(int id, float horizontal, float vertical)
        {
            var hanging = new HangingObjectController { Identity = id };
            hanging.transform.position = new Vector2(horizontal, vertical);
            UnityEngine.Object.Scene.Add(hanging);
            return hanging;
        }
        private byte[] Packet(int id)
        {
            var packet = new byte[EnvironmentPacketSize];
            packet[7] = ProtocolRevision;
            Buffer.BlockCopy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(1u), 0, packet, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(13f), 0, packet, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(12f), 0, packet, 20, 4);
            packet[24] = EnvironmentTriggered;
            packet[25] = EnvironmentTrap;
            return packet;
        }
        public static void Run()
        {
            checks = failures = 0;
            var plugin = New();
            var hanging = Hanging(41, 13, 12);
            plugin.HandleEnvironmentState(plugin.Packet(41));
            Check("direct-original-entry", hanging.EntryCalls == 1 && hanging.FallStarts == 1);
            Check("direct-dispatch-count", plugin.hangingTriggerReplays == 1 && plugin.pendingEnvironmentReplays.Count == 0);
            plugin = New();
            hanging = Hanging(41, 13, 12);
            plugin.environmentReplaysThisFrame = EnvironmentReplaysPerFrame;
            plugin.HandleEnvironmentState(plugin.Packet(41));
            Check("budget-parks-original-event", plugin.pendingEnvironmentReplays.ContainsKey(41) && hanging.EntryCalls == 0);
            Time.unscaledTime = .249f;
            plugin.DrainEnvironmentReplays(1);
            Check("original-retry-deadline", hanging.EntryCalls == 0 && plugin.pendingEnvironmentReplays.ContainsKey(41));
            Time.unscaledTime = .25f;
            plugin.DrainEnvironmentReplays(1);
            Check("budget-deferred-hanging-falls", hanging.EntryCalls == 1 && hanging.FallStarts == 1 && hanging.Deregistrations == 1);
            Check("deferred-retires-pending", plugin.pendingEnvironmentReplays.Count == 0 && plugin.hangingTriggerReplays == 1);
            plugin.HandleEnvironmentState(plugin.Packet(41));
            Time.unscaledTime = .5f;
            plugin.DrainEnvironmentReplays(1);
            Check("same-revision-does-not-repeat", hanging.EntryCalls == 1 && plugin.hangingTriggerReplays == 1);
            plugin = New();
            plugin.HandleEnvironmentState(plugin.Packet(41));
            Check("missing-target-keeps-pending", plugin.pendingEnvironmentReplays.ContainsKey(41));
            var other = Hanging(42, 13, 12);
            var far = Hanging(41, 22, 12);
            Time.unscaledTime = .25f;
            plugin.DrainEnvironmentReplays(1);
            Check("wrong-id-and-position-not-dispatched", other.EntryCalls == 0 && far.EntryCalls == 0);
            Check("unresolved-target-requeued", plugin.pendingEnvironmentReplays.ContainsKey(41));
            hanging = Hanging(41, 13, 12);
            Time.unscaledTime = .5f;
            plugin.DrainEnvironmentReplays(1);
            Check("late-target-original-entry", hanging.EntryCalls == 1 && hanging.FallStarts == 1);
            Check("late-target-clears-pending", plugin.pendingEnvironmentReplays.Count == 0);
            plugin = New();
            var trap = new BasicTrapController { Identity = 41 };
            trap.transform.position = new Vector2(13, 12);
            UnityEngine.Object.Scene.Add(trap);
            hanging = Hanging(42, 13, 12);
            plugin.environmentReplaysThisFrame = EnvironmentReplaysPerFrame;
            plugin.HandleEnvironmentState(plugin.Packet(41));
            Time.unscaledTime = .25f;
            plugin.DrainEnvironmentReplays(1);
            Check("ordinary-trap-original-trigger", trap.Triggers == 1 && hanging.EntryCalls == 0);
            Check("ordinary-trap-original-scope", trap.SawReplayScope && !plugin.replayingTrap);
            plugin = New();
            hanging = Hanging(41, 13, 12);
            plugin.environmentReplaysThisFrame = EnvironmentReplaysPerFrame;
            plugin.HandleEnvironmentState(plugin.Packet(41));
            plugin.myFloor++;
            Time.unscaledTime = .25f;
            plugin.DrainEnvironmentReplays(1);
            Check("old-floor-keeps-native-idle", hanging.EntryCalls == 0 && plugin.environmentReplaysStale == 1);
            plugin = New();
            hanging = Hanging(41, 13, 12);
            plugin.environmentReplaysThisFrame = EnvironmentReplaysPerFrame;
            plugin.HandleEnvironmentState(plugin.Packet(41));
            plugin.sessionEpoch++;
            Time.unscaledTime = .25f;
            plugin.DrainEnvironmentReplays(1);
            Check("old-epoch-keeps-native-idle", hanging.EntryCalls == 0 && plugin.environmentReplaysStale == 1);
            plugin = New();
            hanging = Hanging(41, 13, 12);
            AccessTools.MissingHangingMethod = true;
            plugin.HandleEnvironmentState(plugin.Packet(41));
            Check("unavailable-entry-not-confirmed", hanging.EntryCalls == 0 && plugin.hangingTriggerReplays == 0 && plugin.pendingEnvironmentReplays.ContainsKey(41));
            AccessTools.MissingHangingMethod = false;
            Time.unscaledTime = .25f;
            plugin.DrainEnvironmentReplays(1);
            Check("available-original-entry-retried", hanging.EntryCalls == 1 && plugin.pendingEnvironmentReplays.Count == 0);
            plugin = New();
            hanging = Hanging(41, 13, 12);
            hanging.HasFallen = true;
            plugin.HandleEnvironmentState(plugin.Packet(41));
            Check("already-fallen-does-not-restart", hanging.EntryCalls == 1 && hanging.FallStarts == 0);
            Check("normal-return-means-dispatch-only", plugin.hangingTriggerReplays == 1 && plugin.pendingEnvironmentReplays.Count == 0);
            plugin = New();
            plugin.HandleEnvironmentState(plugin.Packet(41));
            for (int attempt = 1; attempt <= 8; attempt++)
            {
                Time.unscaledTime = attempt * .25f;
                plugin.DrainEnvironmentReplays(1);
            }
            Check("original-episode-policy-unchanged", plugin.pendingEnvironmentReplays.Count == 0 && plugin.environmentReplaysGaveUp == 1);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
        }
    }
}
