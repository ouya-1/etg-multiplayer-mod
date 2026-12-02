using System;
using System.Reflection;
namespace UnityEngine
{
    public struct Vector2
    {
        public Vector2(float x, float y) { }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return a; }
    }
    public class Transform { public Vector2 position; }
    public class Component { public Transform transform = new Transform(); }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
}
class MinorBreakable : UnityEngine.Component
{
    public bool canSpawnFairy = true, goopsOnBreak = true, IsBroken, Block, Throw;
    public void Break()
    {
        if (Throw) throw new Exception("break failed");
        if (!Block) IsBroken = true;
    }
}
class MajorBreakable : UnityEngine.Component
{
    public bool IsDestroyed, Block;
    public void Break(UnityEngine.Vector2 direction) { if (!Block) IsDestroyed = true; }
}
class BreakableObject : UnityEngine.Component { public void Break() { } }
class BasicTrapController { public void Trigger() { } }
class HangingObjectController { }
class BreakableColumn { }
class Harness
{
    const byte EnvironmentMinor = 1, EnvironmentMajor = 2, EnvironmentObject = 3,
        EnvironmentTrap = 6, EnvironmentSourceState = 1;
    const byte EnvironmentChest = 5, EnvironmentChestCarried = 7;
    bool replayingTrap, replayingEnvironment;
    UnityEngine.Component target;
    BasicTrapController FindTrap(int id, UnityEngine.Vector2 position) { return null; }
    HangingObjectController FindHanging(int id, UnityEngine.Vector2 position) { return null; }
    bool CallHangingFall(HangingObjectController hanging)
    {
        throw new NotSupportedException("Hanging replay is outside the minor/major completion fixture.");
    }
    bool TryReplayChestCarrySource(int id, UnityEngine.Vector2 position)
    {
        throw new NotSupportedException("Chest source replay is outside the minor/major completion fixture.");
    }
    BreakableColumn FindColumn(int id, UnityEngine.Vector2 position)
    {
        throw new NotSupportedException("Column lookup is outside the minor/major completion fixture.");
    }
    bool ReplayColumnState(BreakableColumn column, byte status)
    {
        throw new NotSupportedException("Column replay is outside the minor/major completion fixture.");
    }
    UnityEngine.Component FindEnvironmentObject(int id, byte kind, UnityEngine.Vector2 p, byte source, bool indexedOnly = false) { return target; }
    void EnvironmentLogThrottled(string key, string text) { }
    void LogBoth(string text) { }
    bool PrepareKickableBreak(UnityEngine.Component component, UnityEngine.Vector2 position) { return true; }
    // SOURCE_METHODS
    static int checks;
    static void Check(bool value, string name)
    {
        checks++;
        if (!value) { Console.WriteLine("FAIL: " + name); Environment.Exit(1); }
    }
    static void Main()
    {
        var h = new Harness();
        var packet = new byte[40];
        packet[25] = EnvironmentMajor;
        var major = new MajorBreakable { Block = true };
        h.target = major;
        Check(!h.TryReplayEnvironmentState(packet), "blocked major remains pending");
        Check(!h.replayingEnvironment, "major guard scope restored");
        major.Block = false;
        Check(h.TryReplayEnvironmentState(packet) && major.IsDestroyed, "major retry completes");
        major.Block = true;
        Check(h.TryReplayEnvironmentState(packet), "already broken major completes");
        packet[25] = EnvironmentMinor;
        var minor = new MinorBreakable { Block = true };
        h.target = minor;
        Check(!h.TryReplayEnvironmentState(packet), "blocked minor remains pending");
        Check(minor.canSpawnFairy && !h.replayingEnvironment, "blocked minor scopes restored");
        minor.Block = false;
        Check(h.TryReplayEnvironmentState(packet) && minor.IsBroken, "minor retry completes");
        minor.Throw = true;
        Check(!h.TryReplayEnvironmentState(packet), "exception remains pending");
        Check(minor.canSpawnFairy && !h.replayingEnvironment, "exception scopes restored");
        h.target = null;
        Check(!h.TryReplayEnvironmentState(packet), "missing remains pending");
        Console.WriteLine("checks=" + checks + " failures=0 nativeUnityExecution=false");
    }
}
