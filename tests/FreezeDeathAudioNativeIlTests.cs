using System;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class FreezeDeathAudioNativeIlTests
{
    private static readonly List<AssemblyDefinition> assemblies = new List<AssemblyDefinition>();
    private static int checks, failures, closureIl;
    private static TypeDefinition freezeType, closureType, candidatePlugin;
    private static MethodDefinition closureMethod;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Test(string name, Action body)
    {
        checks++;
        try { body(); Console.WriteLine("PASS " + name); }
        catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + " " + e.Message); }
    }

    private static MethodReference Method(MethodDefinition body, string type, string name,
        int parameters, int skip = 0)
    {
        MethodReference found = null;
        foreach (Instruction instruction in body.Body.Instructions)
        {
            var target = instruction.Operand as MethodReference;
            if (target == null || target.DeclaringType.FullName != type || target.Name != name
                || target.Parameters.Count != parameters) continue;
            if (skip-- > 0) continue;
            Require(found == null, "duplicate call " + name);
            found = target;
        }
        return found;
    }

    private static int Position(MethodDefinition body, string type, string name, int parameters)
    {
        int found = -1;
        for (int i = 0; i < body.Body.Instructions.Count; i++)
        {
            Instruction instruction = body.Body.Instructions[i];
            var target = instruction.Operand as MethodReference;
            if (target == null || target.DeclaringType.FullName != type || target.Name != name
                || target.Parameters.Count != parameters) continue;
            Require(found < 0, "duplicate call " + name);
            found = i;
        }
        return found;
    }

    private static void Load(string[] paths)
    {
        foreach (string path in paths) assemblies.Add(AssemblyDefinition.ReadAssembly(path));
        foreach (AssemblyDefinition assembly in assemblies)
            foreach (TypeDefinition type in assembly.MainModule.Types)
            {
                if (type.FullName == "GameActorFreezeEffect")
                    foreach (TypeDefinition nested in type.NestedTypes)
                        if (nested.Name == "<OnEffectApplied>c__AnonStorey0")
                        {
                            freezeType = type;
                            closureType = nested;
                        }
                if (type.FullName == "EtgMultiplayer.EtgMultiplayerPlugin") candidatePlugin = type;
            }
        Require(freezeType != null, "native freeze type missing");
        Require(closureType != null, "native freeze closure missing");
        foreach (MethodDefinition method in closureType.Methods)
            if (method.Name == "<>m__1") closureMethod = method;
        Require(closureMethod != null && closureMethod.HasBody, "native freeze closure method missing");
        closureIl = closureMethod.Body.Instructions.Count;
        Require(candidatePlugin != null, "candidate plugin type missing");
    }

    public static int Main(string[] paths)
    {
        try { Load(paths); }
        catch (Exception e)
        {
            checks++;
            failures++;
            Console.WriteLine("FAIL setup " + e.Message);
        }

        Test("native-freeze-closure-exact-name-and-45-il", delegate {
            Require(closureType != null && closureType.Name == "<OnEffectApplied>c__AnonStorey0",
                "closure name drift");
            Require(closureMethod != null && closureMethod.Name == "<>m__1"
                && !closureMethod.IsStatic && closureMethod.Parameters.Count == 1
                && closureMethod.Parameters[0].ParameterType.FullName == "UnityEngine.Vector2"
                && closureMethod.ReturnType.FullName == "System.Void", "closure signature drift");
            Require(closureIl == 45, "closure IL count " + closureIl);
            var actor = closureType.Fields[0];
            Require(actor.Name == "actor" && actor.FieldType.FullName == "GameActor", "actor field drift");
        });

        Test("native-freeze-event-and-primary-player-emitter", delegate {
            MethodReference post = Method(closureMethod, "AkSoundEngine", "PostEvent", 2);
            Require(post != null && post.HasThis == false && post.ReturnType.FullName == "System.UInt32"
                && post.Parameters[0].ParameterType.FullName == "System.String"
                && post.Parameters[1].ParameterType.FullName == "UnityEngine.GameObject",
                "PostEvent signature drift");
            int postAt = Position(closureMethod, "AkSoundEngine", "PostEvent", 2);
            int textAt = -1;
            for (int i = 0; i < closureMethod.Body.Instructions.Count; i++)
            {
                Instruction instruction = closureMethod.Body.Instructions[i];
                if (instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "Play_OBJ_crystal_shatter_01") textAt = i;
            }
            Require(textAt >= 0 && textAt < postAt, "event string missing before PostEvent");
            int instance = Position(closureMethod, "GameManager", "get_Instance", 0);
            int player = Position(closureMethod, "GameManager", "get_PrimaryPlayer", 0);
            int gameObject = -1;
            for (int i = player + 1; i < postAt; i++)
            {
                var call = closureMethod.Body.Instructions[i].Operand as MethodReference;
                if (call != null && call.DeclaringType.FullName == "UnityEngine.Component"
                    && call.Name == "get_gameObject" && call.Parameters.Count == 0)
                { gameObject = i; break; }
            }
            Require(instance >= 0 && instance < player && player < gameObject && gameObject < postAt,
                "PrimaryPlayer emitter order drift");
            Require(closureMethod.Body.Instructions[postAt + 1].OpCode == OpCodes.Pop,
                "PostEvent return not discarded");
        });

        Test("native-freeze-force-death-and-destroy-order", delegate {
            MethodReference force = Method(closureMethod, "AIActor", "ForceDeath", 2);
            Require(force != null && force.Parameters[0].ParameterType.FullName == "UnityEngine.Vector2"
                && force.Parameters[1].ParameterType.FullName == "System.Boolean", "ForceDeath signature drift");
            int forceAt = Position(closureMethod, "AIActor", "ForceDeath", 2);
            int postAt = Position(closureMethod, "AkSoundEngine", "PostEvent", 2);
            int destroyAt = Position(closureMethod, "UnityEngine.Object", "Destroy", 1);
            Require(postAt >= 0 && postAt < forceAt && forceAt < destroyAt, "death/destroy order drift");
            Require(closureMethod.Body.Instructions[forceAt - 1].OpCode == OpCodes.Ldc_I4_0,
                "allowCorpse no longer false");
            Require(closureMethod.Body.Instructions[destroyAt + 1].OpCode == OpCodes.Ret,
                "destroy no longer immediately before return");
        });

        Test("candidate-installer-real-nested-binding", delegate {
            MethodDefinition installer = null;
            foreach (MethodDefinition method in candidatePlugin.Methods)
                if (method.Name == "InstallEnemyScriptAudio") installer = method;
            Require(installer != null && installer.HasBody, "candidate installer missing");
            int nestedText = 0, closureText = 0, transpilerText = 0, typeToken = 0;
            int nestedCall = 0, accessCall = 0, patchCall = 0;
            foreach (Instruction instruction in installer.Body.Instructions)
            {
                if (instruction.OpCode == OpCodes.Ldstr)
                {
                    string text = (string)instruction.Operand;
                    if (text == "<OnEffectApplied>c__AnonStorey0") nestedText++;
                    if (text == "<>m__1") closureText++;
                    if (text == "FreezeDeathAudioTranspiler") transpilerText++;
                }
                var type = instruction.Operand as TypeReference;
                if (type != null && type.FullName == "GameActorFreezeEffect") typeToken++;
                var call = instruction.Operand as MethodReference;
                if (call != null && call.DeclaringType.FullName == "System.Type"
                    && call.Name == "GetNestedType") nestedCall++;
                if (call != null && call.DeclaringType.FullName == "HarmonyLib.AccessTools"
                    && call.Name == "Method") accessCall++;
                if (call != null && call.DeclaringType.FullName == "HarmonyLib.Harmony"
                    && call.Name == "Patch") patchCall++;
            }
            Require(nestedText == 1 && closureText == 1 && transpilerText == 1,
                "candidate installer binding text drift");
            Require(typeToken == 1 && nestedCall == 1 && accessCall >= 1 && patchCall >= 2,
                "candidate installer type/binding call drift");
        });

        Test("candidate-transpiler-and-post-contract", delegate {
            MethodDefinition transpiler = null, post = null;
            foreach (MethodDefinition method in candidatePlugin.Methods)
            {
                if (method.Name == "FreezeDeathAudioTranspiler") transpiler = method;
                if (method.Name == "PostAuthoredAudio") post = method;
            }
            Require(transpiler != null && transpiler.IsPublic && transpiler.IsStatic
                && transpiler.Parameters.Count == 2 && transpiler.HasBody, "candidate transpiler drift");
            Require(post != null && post.IsPublic && post.IsStatic && post.Parameters.Count == 4
                && post.Parameters[0].ParameterType.FullName == "System.String"
                && post.Parameters[1].ParameterType.FullName == "UnityEngine.GameObject"
                && post.Parameters[2].ParameterType.FullName == "UnityEngine.Object"
                && post.Parameters[3].ParameterType.FullName == "System.Int32",
                "candidate PostAuthoredAudio signature drift");
        });

        foreach (AssemblyDefinition assembly in assemblies) assembly.Dispose();
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " closureIl="
            + closureIl + " nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
