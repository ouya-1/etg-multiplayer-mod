using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class SewerNativeIlTests
{
    private static int checks;
    private static void Check(bool ok, string name)
    { checks++; if (!ok) throw new Exception("FAIL: " + name); }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static bool Field(Instruction i, OpCode code, string name)
    {
        var field = i.Operand as FieldReference;
        return i.OpCode == code && field != null && field.Name == name;
    }
    private static bool Call(Instruction i, string type, string name)
    {
        var method = i.Operand as MethodReference;
        return (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
            && method != null && method.DeclaringType.Name == type && method.Name == name;
    }
    private static bool CacheThenClear(MethodDefinition fall)
    {
        var il = fall.Body.Instructions.ToList();
        int cache = il.FindIndex(i => Field(i, OpCodes.Stfld, "m_cachedLevelToLoadOnPitfall"));
        int clear = il.FindIndex(i => Field(i, OpCodes.Stfld, "LevelToLoadOnPitfall")
            && Field(i.Previous, OpCodes.Ldsfld, "Empty"));
        int start = il.FindIndex(i => Call(i, "PlayerController", "FallDownCR"));
        return cache > 0 && Field(il[cache - 1], OpCodes.Ldfld, "LevelToLoadOnPitfall")
            && clear > cache && start > clear;
    }
    private static void RejectRemoved(Instruction i, Func<bool> contract, string name)
    {
        var opcode = i.OpCode;
        try { i.OpCode = OpCodes.Nop; Check(!contract(), name); }
        finally { i.OpCode = opcode; }
    }
    public static int Main(string[] args)
    {
        try
        {
            using (var native = AssemblyDefinition.ReadAssembly(args[0]))
            {
                var player = native.MainModule.GetType("PlayerController");
                var entrance = native.MainModule.GetType("SecretFloorInteractableController");
                var cache = player.Fields.Single(f => f.Name == "m_cachedLevelToLoadOnPitfall");
                Check(cache.IsPrivate && !cache.IsStatic && cache.FieldType.FullName == "System.String",
                    "native private destination cache matches read-only reflection");
                var entered = Method(entrance, "HandleTriggerEntered");
                var exited = Method(entrance, "HandleTriggerExited");
                Check(entered.Body.Instructions.Any(i => Field(i, OpCodes.Stfld, "LevelToLoadOnPitfall")
                    && Field(i.Previous, OpCodes.Ldfld, "targetLevelName")),
                    "native trigger assigns authored destination");
                Check(exited.Body.Instructions.Any(i => Field(i, OpCodes.Stfld, "LevelToLoadOnPitfall")
                    && Field(i.Previous, OpCodes.Ldsfld, "Empty"))
                    && !exited.Body.Instructions.Any(i => Field(i, OpCodes.Stfld, cache.Name)),
                    "native trigger exit clears public destination only");
                var fall = Method(player, "Fall");
                Check(CacheThenClear(fall), "native Fall caches then clears before starting fall coroutine");
                var factory = Method(player, "PitRespawn");
                var ctor = factory.Body.Instructions.Single(i => i.OpCode == OpCodes.Newobj);
                var spawn = Method(((MethodReference)ctor.Operand).DeclaringType.Resolve(), "MoveNext");
                File.WriteAllLines(args[1], new[] { entered, exited, fall, spawn }
                    .SelectMany(m => new[] { m.FullName }.Concat(m.Body.Instructions.Select(i => i.ToString()))));
                Func<bool> loadsCache = () => spawn.Body.Instructions.Any(i => Call(i, "GameManager", "LoadCustomLevel")
                    && Field(i.Previous, OpCodes.Ldfld, cache.Name));
                Check(loadsCache(), "native fall completion loads the cached destination");
                RejectRemoved(fall.Body.Instructions.First(i => Field(i, OpCodes.Stfld, cache.Name)),
                    () => CacheThenClear(fall), "missing cache copy rejected");
                RejectRemoved(fall.Body.Instructions.First(i => Field(i, OpCodes.Stfld, "LevelToLoadOnPitfall")
                    && Field(i.Previous, OpCodes.Ldsfld, "Empty")),
                    () => CacheThenClear(fall), "missing public clear rejected");
                RejectRemoved(spawn.Body.Instructions.First(i => Call(i, "GameManager", "LoadCustomLevel")),
                    loadsCache, "missing cached native load rejected");
            }
            Console.WriteLine("PASS native IL checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }
}
