using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class CompanionAdmissionNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { checks++; if (!value) throw new Exception("FAIL: " + label); }
    private static bool Call(Instruction i, string type, string name)
    {
        MethodReference method = i.Operand as MethodReference;
        return (i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt)
            && method != null && method.DeclaringType.Name == type && method.Name == name;
    }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static void Dump(StreamWriter writer, MethodDefinition method)
    { writer.WriteLine(method.FullName); foreach (Instruction i in method.Body.Instructions) writer.WriteLine(i); }
    private static bool ExactInstantiate(Instruction i)
    {
        GenericInstanceMethod method = i.Operand as GenericInstanceMethod;
        return i.OpCode.Code == Code.Call && method != null && method.DeclaringType.FullName == "UnityEngine.Object"
            && method.Name == "Instantiate" && method.GenericArguments.Count == 1
            && method.GenericArguments[0].FullName == "UnityEngine.GameObject"
            && method.Parameters.Count == 3 && method.Parameters[0].ParameterType is GenericParameter
            && method.Parameters[1].ParameterType.FullName == "UnityEngine.Vector3"
            && method.Parameters[2].ParameterType.FullName == "UnityEngine.Quaternion";
    }
    public static int Main(string[] args)
    {
        try
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
            using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
            using (StreamWriter dump = new StreamWriter(args[2]))
            {
                foreach (string name in new string[] { "CompanionItem", "ActiveSummonItem", "CompanionSynergyProcessor", "MulticompanionItem" })
                {
                    TypeDefinition owner = native.MainModule.Types.Single(t => t.Name == name);
                    MethodDefinition create = Method(owner, name == "MulticompanionItem" ? "CreateNewCompanion" : "CreateCompanion");
                    Check(create.Parameters.Count == 1 && create.Parameters[0].ParameterType.Name == "PlayerController",
                        name + " exact native owner signature");
                    int expected = name == "ActiveSummonItem" ? 2 : 1;
                    Check(create.Body.Instructions.Count(ExactInstantiate) == expected, name + " exact generic instantiate contract");
                    var instructions = create.Body.Instructions.ToList();
                    Check(instructions.FindIndex(i => Call(i, "CompanionController", "Initialize"))
                        > instructions.FindIndex(ExactInstantiate), name + " ownership initialized after synchronous Instantiate");
                    Instruction call = instructions.First(ExactInstantiate);
                    object saved = call.Operand;
                    call.Operand = native.MainModule.ImportReference(typeof(object).GetMethod("ToString"));
                    Check(create.Body.Instructions.Count(ExactInstantiate) != expected, name + " drift mutation rejected");
                    call.Operand = saved;
                    Dump(dump, create);
                }
                TypeDefinition plugin = product.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
                MethodDefinition wrapper = Method(plugin, "InstantiateCompanion");
                Check(wrapper.IsStatic && wrapper.ReturnType.FullName == "UnityEngine.GameObject" && wrapper.Parameters.Count == 3,
                    "compiled replacement preserves native stack signature");
                Check(wrapper.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally),
                    "compiled wrapper restores scope in finally");
                Check(wrapper.Body.Instructions.Count(ExactInstantiate) == 2, "native Instantiate retained in passthrough and scoped branches");
                Check(wrapper.Body.Instructions.Any(i => Call(i, "EtgMultiplayerPlugin", "OnEnemyEnabled")), "unrelated admissions flushed through product");
                MethodDefinition sweep = Method(plugin, "BroadcastEnemySnap");
                var code = sweep.Body.Instructions.ToList();
                Check(code.FindIndex(i => Call(i, "EtgMultiplayerPlugin", "TryRetireCompanionEnemy")) >= 0
                    && code.FindIndex(i => Call(i, "EtgMultiplayerPlugin", "TryRetireCompanionEnemy"))
                    < code.FindIndex(i => Call(i, "HealthHaver", "get_IsDead")), "compiled affiliation precedes native dead branch");
                Check(Method(plugin, "HandleEnemyRequest").Body.Instructions.Any(i =>
                    Call(i, "EtgMultiplayerPlugin", "TryRetireCompanionEnemy")), "compiled directed repair rejects conversion");
                MethodDefinition silent = Method(plugin, "SilentRetireCompanionReplica");
                Check(!silent.Body.Instructions.Any(i => Call(i, "EtgMultiplayerPlugin", "ReplayBossDeathShow")
                    || Call(i, "EtgMultiplayerPlugin", "ReplayEnemyDeathVisuals")
                    || Call(i, "EtgMultiplayerPlugin", "BeginCorpseGrace") || Call(i, "AIActor", "ForceDeath")),
                    "silent retirement does not execute death or corpse path");
                foreach (string name in new string[] { "InstantiateCompanion", "CompanionCreationTranspiler",
                    "InstallCompanionAdmissionHooks", "TryRetireCompanionEnemy", "SilentRetireCompanionReplica" })
                    Dump(dump, Method(plugin, name));
            }
            Console.WriteLine("PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error); return 1; }
    }
}
