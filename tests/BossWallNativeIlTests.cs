using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class BossWallNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { checks++; if (!value) throw new Exception("FAIL: " + label); }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static bool Call(Instruction i, string name)
    {
        return (i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt)
            && i.Operand is MethodReference && ((MethodReference)i.Operand).Name == name;
    }
    private static bool Field(Instruction i, Code code, string name)
    {
        return i.OpCode.Code == code && i.Operand is FieldReference
            && ((FieldReference)i.Operand).Name == name;
    }
    private static bool SubscribesWall(MethodDefinition start)
    {
        return start.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldftn
            && ((MethodReference)i.Operand).Name == "OnBossKill")
            && start.Body.Instructions.Any(i => Field(i, Code.Stfld, "OnEnemiesCleared"));
    }
    private static bool ReplaysWall(MethodDefinition tick)
    {
        return tick.Body.Instructions.Any(i => Field(i, Code.Ldsfld, "NativeBossWallClear"))
            && tick.Body.Instructions.Any(i => Call(i, "Invoke")
                && ((MethodReference)i.Operand).DeclaringType.FullName == "System.Reflection.MethodBase");
    }
    private static void Dump(StreamWriter writer, MethodDefinition method)
    { writer.WriteLine(method.FullName); foreach (var i in method.Body.Instructions) writer.WriteLine(i); }
    public static int Main(string[] args)
    {
        try
        {
            using (var native = AssemblyDefinition.ReadAssembly(args[0]))
            using (var product = AssemblyDefinition.ReadAssembly(args[1]))
            using (var dump = new StreamWriter(args[2]))
            {
                var wall = native.MainModule.Types.Single(t => t.Name == "BulletKingWallOpenDoer");
                var plugin = product.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
                var start = Method(wall, "Start");
                var clear = Method(wall, "OnBossKill");
                var bind = Method(plugin, "BossWallStartPostfix");
                var tick = Method(plugin, "TickBossWalls");
                foreach (var method in new[] { start, clear, bind, tick, Method(plugin, "BossWallClearPostfix"),
                    Method(plugin, "BuildRoomStatePacket"), Method(plugin, "ClearBossWalls") }) Dump(dump, method);
                Check(start.IsPrivate && clear.IsPrivate && clear.Parameters.Count == 0
                    && clear.ReturnType.FullName == "System.Void", "native callback signature");
                Check(SubscribesWall(start), "native Start subscribes its own wall handler");
                var nativeCode = clear.Body.Instructions;
                Check(nativeCode.Any(i => i.OpCode.Code == Code.Ldc_I4_4)
                    && nativeCode.Any(i => i.OpCode.Code == Code.Ldc_I4_5)
                    && nativeCode.Count(i => Call(i, "set_Enabled") || Field(i, Code.Stfld, "Enabled")) == 2,
                    "native callback changes the two wall colliders");
                Check(nativeCode.Any(i => Call(i, "Play")) && nativeCode.Any(i => Call(i, "ClearRectOfDecals")),
                    "native callback retains animation and decal cleanup");
                Check(!nativeCode.Any(i => Call(i, "LoadCustomLevel") || Call(i, "HandleBossClearReward")
                    || Call(i, "OnRoomCleared")), "native wall handler has no broad reward callback");
                var hook = Method(plugin, "InstallBossWallHooks").Body.Instructions;
                Check(new[] { "BossWallStartPostfix", "BossWallClearPrefix", "BossWallClearPostfix" }
                    .All(name => hook.Any(i => i.OpCode.Code == Code.Ldstr && (string)i.Operand == name)),
                    "compiled product installs lifecycle and authority hooks");
                Check(bind.Body.Instructions.Any(i => Call(i, "GetInvocationList"))
                    && bind.Body.Instructions.Any(i => Call(i, "get_Target"))
                    && bind.Body.Instructions.Any(i => Call(i, "get_Method")),
                    "binding checks the actual subscribed delegate");
                Check(ReplaysWall(tick), "compiled client invokes only the selected native method");
                Check(tick.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally)
                    && tick.Body.Instructions.Count(i => Field(i, Code.Stsfld, "bossWallReplay")) == 2,
                    "replay scope is restored in finally");
                Check(!tick.Body.Instructions.Any(i => Field(i, Code.Stfld, "Enabled")
                    || Call(i, "set_Enabled") || Call(i, "UnsealRoom") || Call(i, "WarpToPoint")
                    || Field(i, Code.Ldfld, "OnEnemiesCleared")),
                    "replay does not write collision or invoke the room multicast");
                Check(Method(plugin, "BuildRoomStatePacket").Body.Instructions.Any(i => Call(i, "BossWallRoomFlag"))
                    && Method(plugin, "BossWallClearPostfix").Body.Instructions.Any(i => Call(i, "PublishNetworkRoom")),
                    "native completion is wired to room publication");
                Check(Method(plugin, "TickNetworkRooms").Body.Instructions.Any(i => Call(i, "TickBossWalls"))
                    && Method(plugin, "ClearNetworkRooms").Body.Instructions.Any(i => Call(i, "ClearBossWalls")),
                    "compiled room lifecycle reaches replay and cleanup");

                var subscription = start.Body.Instructions.First(i => i.OpCode.Code == Code.Ldftn
                    && ((MethodReference)i.Operand).Name == "OnBossKill");
                subscription.OpCode = OpCodes.Nop; subscription.Operand = null;
                Check(!SubscribesWall(start), "missing native subscription mutation rejected");
                var invoke = tick.Body.Instructions.First(i => Call(i, "Invoke"));
                invoke.OpCode = OpCodes.Nop; invoke.Operand = null;
                Check(!ReplaysWall(tick), "missing native replay mutation rejected");
            }
            Console.WriteLine("PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
