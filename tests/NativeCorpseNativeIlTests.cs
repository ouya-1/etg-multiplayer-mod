using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class NativeCorpseNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { checks++; if (!value) throw new Exception("FAIL: " + label); }
    private static bool Call(Instruction i, string type, string name)
    {
        MethodReference m = i.Operand as MethodReference;
        return (i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt)
            && m != null && m.DeclaringType.Name == type && m.Name == name;
    }
    private static bool Field(Instruction i, string name)
    {
        FieldReference f = i.Operand as FieldReference;
        return f != null && f.Name == name;
    }
    private static MethodDefinition Method(TypeDefinition t, string name)
    { return t.Methods.Single(m => m.Name == name); }
    private static void Dump(StreamWriter writer, MethodDefinition m)
    { writer.WriteLine(m.FullName); foreach (Instruction i in m.Body.Instructions) writer.WriteLine(i); }
    private static bool ExactSpawn(MethodDefinition death)
    {
        return death.Body.Instructions.Any(i => Call(i, "SpawnManager", "SpawnDebris")
            && ((MethodReference)i.Operand).Parameters.Count == 3
            && ((MethodReference)i.Operand).Parameters[0].ParameterType.FullName == "UnityEngine.GameObject");
    }
    private static bool RegistersAfterSpawn(MethodDefinition death)
    {
        var code = death.Body.Instructions;
        int spawn = code.ToList().FindIndex(i => Call(i, "SpawnManager", "SpawnDebris"));
        int registry = code.ToList().FindIndex(i => Field(i, "AllCorpses"));
        return spawn >= 0 && registry > spawn && code.Skip(registry).Take(4).Any(i =>
            i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "Add");
    }
    public static int Main(string[] args)
    {
        try
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
            using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
            using (StreamWriter dump = new StreamWriter(args[2]))
            {
                TypeDefinition actor = native.MainModule.Types.Single(t => t.Name == "AIActor");
                MethodDefinition death = Method(actor, "ForceDeath");
                Check(death.ReturnType.FullName == "System.Void" && death.Parameters.Count == 2
                    && death.Parameters[0].ParameterType.FullName == "UnityEngine.Vector2"
                    && death.Parameters[1].ParameterType.FullName == "System.Boolean", "native death hook signature");
                Check(ExactSpawn(death), "native death uses exact three-argument debris overload");
                Check(RegistersAfterSpawn(death), "native registry insertion follows spawn");
                var nativeSpawn = native.MainModule.Types.Single(t => t.Name == "SpawnManager").Methods.Single(m =>
                    m.Name == "SpawnDebris" && m.Parameters.Count == 3
                    && m.Parameters[0].ParameterType.FullName == "UnityEngine.GameObject");
                Check(nativeSpawn.Parameters[0].Name == "prefab", "Harmony prefab argument matches native metadata");
                Check(death.Body.Instructions.Any(i => Field(i, "CorpseObject")), "native death uses actor-authored corpse");
                var debrisGuard = death.Body.Instructions.First(i => i.Operand is GenericInstanceMethod
                    && ((GenericInstanceMethod)i.Operand).Name == "GetComponent"
                    && ((GenericInstanceMethod)i.Operand).GenericArguments.Any(a => a.Name == "DebrisObject"));
                Check(debrisGuard != null && death.Body.Instructions.Any(i => Field(i, "IsCorpse")),
                    "optional native debris metadata exists");
                Dump(dump, death); Dump(dump, nativeSpawn);
                TypeDefinition plugin = product.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
                string[] names = { "InstallNativeCorpseHooks", "NativeCorpseDeathPrefix", "NativeCorpseSpawnPostfix",
                    "NativeCorpseDeathFinalizer", "BindNativeCorpse", "RememberNativeCorpseOwner", "ResetNativeCorpseCapture",
                    "FindNativeCorpseOwner", "NativeCorpseOwnerCurrent", "MakeNativeCorpseOwner" };
                foreach (string name in names)
                {
                    MethodDefinition m = Method(plugin, name);
                    Dump(dump, m);
                    Check(!m.Body.Instructions.Any(i => Call(i, "AIActor", "ForceDeath")
                        || Call(i, "SpawnManager", "SpawnDebris") || Call(i, "GatlingGullOutroDoer", "TriggerSequence")),
                        name + " observes without replaying native death or spawn");
                }
                MethodDefinition finalizer = Method(plugin, "NativeCorpseDeathFinalizer");
                Check(finalizer.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally),
                    "scope restoration compiled as finally");
                Check(finalizer.Body.Instructions.Any(i => Field(i, "AllCorpses")),
                    "finalizer consults actual native corpse registry");
                Check(Method(plugin, "NoteCorpseClaim").Body.Instructions.Any(i =>
                    Call(i, "EtgMultiplayerPlugin", "RememberNativeCorpseOwner")), "death descriptor retains exact owner");
                Check(Method(plugin, "ResetCorpseState").Body.Instructions.Any(i =>
                    Call(i, "EtgMultiplayerPlugin", "ResetNativeCorpseCapture")), "world reset invalidates in-flight provenance");
                var spawnCall = death.Body.Instructions.First(i => Call(i, "SpawnManager", "SpawnDebris"));
                object saved = spawnCall.Operand;
                spawnCall.Operand = native.MainModule.ImportReference(typeof(object).GetMethod("ToString"));
                Check(!ExactSpawn(death) && !RegistersAfterSpawn(death), "mutated native spawn contract rejected");
                spawnCall.Operand = saved;
                Check(ExactSpawn(death) && RegistersAfterSpawn(death), "native contract restored");
            }
            Console.WriteLine("PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error); return 1; }
    }
}
