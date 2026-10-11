using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class KickableNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception("FAIL: " + name);
    }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static bool Calls(Instruction i, string type, string name)
    {
        var m = i.Operand as MethodReference;
        return (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
            && m != null && m.DeclaringType.Name == type && m.Name == name;
    }
    private static int At(MethodDefinition m, string type, string name)
    { return m.Body.Instructions.ToList().FindIndex(i => Calls(i, type, name)); }
    private static bool Field(MethodDefinition m, OpCode code, string name)
    {
        return m.Body.Instructions.Any(i => i.OpCode == code && i.Operand is FieldReference
            && ((FieldReference)i.Operand).Name == name);
    }
    private static bool Patch(MethodDefinition install, string target, string hook)
    {
        bool native = false, foundTarget = false, foundHook = false;
        foreach (var i in install.Body.Instructions)
        {
            if (i.OpCode == OpCodes.Ldtoken && i.Operand is TypeReference
                && ((TypeReference)i.Operand).Name == "KickableObject") native = true;
            if (i.OpCode == OpCodes.Ldstr && (string)i.Operand == target) foundTarget = true;
            if (i.OpCode == OpCodes.Ldstr && (string)i.Operand == hook) foundHook = true;
            if (Calls(i, "Harmony", "Patch"))
            {
                if (native && foundTarget && foundHook) return true;
                native = foundTarget = foundHook = false;
            }
        }
        return false;
    }
    private static void RejectRemoved(Instruction i, Func<bool> predicate, string name)
    {
        var saved = i.OpCode;
        try { i.OpCode = OpCodes.Nop; Check(!predicate(), name); }
        finally { i.OpCode = saved; }
    }
    public static int Main(string[] args)
    {
        try
        {
            using (var native = AssemblyDefinition.ReadAssembly(args[0]))
            using (var product = AssemblyDefinition.ReadAssembly(args[1]))
            {
                var item = native.MainModule.GetType("KickableObject");
                var minor = native.MainModule.GetType("MinorBreakable");
                var plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
                var start = Method(item, "Start");
                var interact = Method(item, "Interact");
                var kick = Method(item, "Kick");
                var direction = Method(item, "GetFlipDirection");
                var stop = Method(item, "StopRolling");
                var finish = Method(minor, "FinishBreak");
                File.WriteAllLines(args[2], new[] { start, interact, kick, direction, stop, finish,
                    Method(item, "Update"), Method(minor, "OnBreakAnimationComplete") }.SelectMany(m =>
                    new[] { m.FullName }.Concat(m.Body.Instructions.Select(i => i.ToString()))));
                Check(start.IsPrivate && start.Parameters.Count == 0
                    && start.ReturnType.FullName == "System.Void", "native Start is synchronous");
                Check(kick.IsPrivate && kick.Parameters.Count == 1
                    && kick.Parameters[0].ParameterType.Name == "SpeculativeRigidbody",
                    "native Kick signature");
                Check(direction.IsPublic && direction.Parameters.Count == 2
                    && direction.Parameters[1].IsOut
                    && direction.Parameters[1].ParameterType.FullName == "System.Int32&",
                    "native direction out-parameter matches patch");
                Check(stop.IsPrivate && stop.Parameters.Count == 1
                    && stop.Parameters[0].ParameterType.FullName == "System.Boolean",
                    "native StopRolling signature");
                Check(At(interact, "KickableObject", "Kick") >= 0, "native interaction reaches Kick");
                Check(At(direction, "BraveMathCollege", "VectorToQuadrant") >= 0
                    && At(direction, "IntVector2", "get_Cardinals") >= 0, "native direction uses quadrant and cardinals");
                Check(At(kick, "KickableObject", "GetFlipDirection") >= 0
                    && Field(kick, OpCodes.Stfld, "Velocity")
                    && Field(kick, OpCodes.Stfld, "isOccupied"),
                    "native Kick owns direction velocity and occupancy");
                Check(Field(kick, OpCodes.Stfld, "OnCollision")
                    && Field(kick, OpCodes.Stfld, "MovementRestrictor")
                    && At(kick, "KickableObject", "HandleBreakTimer") >= 0,
                    "native Kick owns collision and timer setup");
                Check(Field(stop, OpCodes.Stfld, "Velocity")
                    && Field(stop, OpCodes.Stfld, "onlyVulnerableToGunfire")
                    && Field(stop, OpCodes.Ldsfld, "unassignedInteractableObjects"),
                    "native stop restores velocity vulnerability and interaction membership");
                var update = Method(item, "Update");
                Check(Field(update, OpCodes.Ldflda, "Velocity")
                    && At(update, "DeadlyDeadlyGoopManager", "AddGoopCircle") >= 0,
                    "native motion update owns trail goop");
                Check(Field(finish, OpCodes.Ldfld, "goopsOnBreak")
                    && At(finish, "DeadlyDeadlyGoopManager", "TimedAddGoopCircle") >= 0,
                    "native FinishBreak creates goop from retained flag");
                var completed = Method(minor, "OnBreakAnimationComplete");
                Check(At(completed, "MinorBreakable", "FinishBreak") >= 0
                    && At(completed, "Exploder", "Explode") >= 0,
                    "native animation completion can defer finish through explosion");
                var install = Method(plugin, "InstallKickableHooks");
                Check(At(Method(plugin, "InstallEnvironmentHooks"), "EtgMultiplayerPlugin", "InstallKickableHooks") >= 0,
                    "product installs kickable adapter");
                Check(Patch(install, "Start", "KickableStartPostfix")
                    && Patch(install, "Interact", "KickableInteractPrefix")
                    && Patch(install, "Kick", "KickableKickPrefix")
                    && Patch(install, "StopRolling", "KickableMotionPostfix")
                    && Patch(install, "GetFlipDirection", "KickableDirectionPrefix"),
                    "product patches exact native lifecycle interaction motion and direction");
                var apply = Method(plugin, "ApplyKickableRequest");
                Check(At(apply, "KickableObject", "Interact") >= 0
                    && apply.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally),
                    "host request invokes native interaction with finally cleanup");
                var replay = Method(plugin, "ReplayKickable");
                Check(At(replay, "EtgMultiplayerPlugin", "PositionKickable") >= 0
                    && At(replay, "EtgMultiplayerPlugin", "TryReplayEnvironmentState") >= 0
                    && !replay.Body.Instructions.Any(i => Calls(i, "KickableObject", "Interact")
                        || Calls(i, "KickableObject", "Kick")), "replica applies pose and existing break without native Kick");
                var prepare = Method(plugin, "PrepareKickableBreak");
                Check(At(prepare, "EtgMultiplayerPlugin", "PositionKickable") >= 0
                    && Field(prepare, OpCodes.Stfld, "goopsOnBreak"),
                    "break preparation updates pose and persistent goop flag");
                Check(At(Method(plugin, "TryReplayEnvironmentState"), "EtgMultiplayerPlugin", "PrepareKickableBreak") >= 0
                    && At(Method(plugin, "MinorBreakPostfix"), "EtgMultiplayerPlugin", "CaptureKickableBreak") >= 0,
                    "generic break replay and native break publication integrated");
                Check(At(Method(plugin, "EnvironmentId"), "EtgMultiplayerPlugin", "KickableEnvironmentId") >= 0,
                    "generic environment identity uses authored kickable binding");
                Check(At(Method(plugin, "TickEnvironment"), "EtgMultiplayerPlugin", "TickKickables") >= 0
                    && At(Method(plugin, "ClearEnvironmentState"), "EtgMultiplayerPlugin", "ClearKickables") >= 0
                    && At(Method(plugin, "HandleEnvironmentState"), "EtgMultiplayerPlugin", "HandleKickableState") >= 0,
                    "product tick reset and dispatch integrated");
                RejectRemoved(prepare.Body.Instructions.First(i => Calls(i, "EtgMultiplayerPlugin", "PositionKickable")),
                    () => At(prepare, "EtgMultiplayerPlugin", "PositionKickable") >= 0,
                    "missing authoritative break position rejected");
                RejectRemoved(finish.Body.Instructions.First(i => Calls(i, "DeadlyDeadlyGoopManager", "TimedAddGoopCircle")),
                    () => At(finish, "DeadlyDeadlyGoopManager", "TimedAddGoopCircle") >= 0,
                    "missing native delayed goop path rejected");
                File.WriteAllLines(args[2], new[] { start, interact, kick, direction, stop, update, finish,
                    completed, install, apply, replay, prepare }.SelectMany(m =>
                    new[] { m.FullName }.Concat(m.Body.Instructions.Select(i => i.ToString()))));
            }
            Console.WriteLine("PASS native IL checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }
}
