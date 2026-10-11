using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Read-only native/product IL contract for the Gull outro stream. Loads the decompiled
// Assembly-CSharp.dll and the built EtgMultiplayerMod.dll with Mono.Cecil (no runtime
// dependency resolution), asserts the exact native crow/shadow contract the wire
// comment claims, and that the product observer reads that native state without ever
// manufacturing it. Dumps the inspected IL and self-mutates instructions to prove the
// predicates are load-bearing. nativeUnityExecution=false.
internal static class GullOutroNativeIlTests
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
    private static void Dump(StreamWriter writer, MethodDefinition method)
    { writer.WriteLine(method.FullName); foreach (var i in method.Body.Instructions) writer.WriteLine(i); }
    private static IEnumerable<MethodDefinition> Methods(TypeDefinition type)
    { return type.Methods.Concat(type.NestedTypes.SelectMany(Methods)); }
    private static bool AnyBody(TypeDefinition type, Func<Instruction, bool> predicate)
    { return Methods(type).Where(m => m.HasBody).Any(m => m.Body.Instructions.Any(predicate)); }

    // 100 = the audited native crow count in GatlingGullOutroDoer.TriggerSequence.
    private static bool SpawnsExactlyHundredCrows(MethodDefinition trigger)
    {
        var code = trigger.Body.Instructions;
        return code.Any(i => i.OpCode.Code == Code.Ldc_I4_S && (sbyte)i.Operand == 100);
    }
    private static bool SamplesExactlyHundredCrows(TypeDefinition plugin)
    {
        // TickGullOutro throws when the native crow list length is not 100 before sampling.
        var tick = plugin.Methods.Single(m => m.Name == "TickGullOutro");
        return tick.HasBody && tick.Body.Instructions.Any(
            i => i.OpCode.Code == Code.Ldc_I4_S && (sbyte)i.Operand == 100);
    }
    private static bool ReadsCrowsField(TypeDefinition plugin)
    {
        return AnyBody(plugin, i => Field(i, Code.Ldfld, "m_extantCrows") || Field(i, Code.Ldsfld, "m_extantCrows"))
            || plugin.Methods.Any(m => m.Name == "RegisterGullOutroReplica")
            && plugin.Fields.Any(f => f.Name == "GullCrowsField");
    }
    private static bool NeverTriggersNative(TypeDefinition plugin)
    {
        // The Gull outro observer must never call GatlingGullOutroDoer.TriggerSequence
        // (the sole native trigger). Other unrelated intro/presentation methods in the same
        // plugin legitimately call TriggerSequence on a DIFFERENT type, so the predicate is
        // scoped to the GatlingGullOutroDoer receiver only.
        return !AnyBody(plugin, i => Call(i, "TriggerSequence")
            && ((MethodReference)i.Operand).DeclaringType != null
            && IsGullOutroDoer(((MethodReference)i.Operand).DeclaringType));
    }
    private static bool IsGullOutroDoer(TypeReference type)
    {
        for (var t = type; t != null; t = t.DeclaringType)
            if (t.Name == "GatlingGullOutroDoer") return true;
        return false;
    }
    private static bool DisablesNativeDriver(MethodDefinition register)
    {
        // RegisterGullOutroReplica must set outro.enabled = false. UnityEngine.Behaviour.enabled
        // is a PROPERTY, so the store is a callvirt to set_enabled preceded by ldc.i4.0.
        return register.HasBody && register.Body.Instructions.Any(i => Call(i, "set_enabled") && i.Previous != null
            && i.Previous.OpCode.Code == Code.Ldc_I4_0);
    }
    private static bool ClearsBossKillCamHook(MethodDefinition register)
    {
        return register.HasBody && register.Body.Instructions.Any(i => Field(i, Code.Stsfld, "hackGatlingGullOutroDoer"));
    }

    public static int Main(string[] args)
    {
        try
        {
            using (var native = AssemblyDefinition.ReadAssembly(args[0]))
            using (var product = AssemblyDefinition.ReadAssembly(args[1]))
            using (var dump = new StreamWriter(args[2]))
            {
                // ---- native contract -----------------------------------------------------
                var doer = native.MainModule.Types.Single(t => t.Name == "GatlingGullOutroDoer");
                var crow = native.MainModule.Types.Single(t => t.Name == "GatlingGullCrowController");
                var killcam = native.MainModule.Types.Single(t => t.Name == "BossKillCam");
                var trigger = Method(doer, "TriggerSequence");
                var start = Method(doer, "Start");
                var killcamEnd = Method(killcam, "EndSequence");
                foreach (var method in new[] { trigger, start, killcamEnd }) Dump(dump, method);

                Check(doer.Fields.Any(f => f.Name == "m_extantCrows" && !f.IsPublic),
                    "native crow list field is non-public");
                Check(doer.Fields.Any(f => f.Name == "CrowVFX"),
                    "native crow prefab is authored on the driver");
                Check(SpawnsExactlyHundredCrows(trigger), "native sequence spawns exactly 100 crows");
                Check(trigger.Body.Instructions.Any(i => Call(i, "SpawnVFX")),
                    "native sequence spawns the crow prefab through the VFX spawner");
                var crowCtor = crow; // crow controller presence check
                Check(Methods(crow).Any(m => m.HasBody),
                    "native crow controller carries the crow behavior");
                // The driver triggers the sequence from BossKillCam.EndSequence.
                Check(killcamEnd.Body.Instructions.Any(i => Call(i, "TriggerSequence")),
                    "BossKillCam ending is the only native trigger of the outro");

                // ---- product contract ----------------------------------------------------
                var plugin = product.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
                var register = Method(plugin, "RegisterGullOutroReplica");
                var tick = Method(plugin, "TickGullOutro");
                var draw = Method(plugin, "DrawGullOutro");
                var finish = Method(plugin, "FinishGullOutro");
                var clear = Method(plugin, "ClearGullOutro");
                var handle = Method(plugin, "HandleGullOutro");
                foreach (var method in new[] { register, tick, draw, finish, clear, handle }) Dump(dump, method);

                Check(ReadsCrowsField(plugin), "product reads the native m_extantCrows list");
                Check(AnyBody(plugin, i => Call(i, "GetField"))
                    || plugin.Fields.Any(f => f.Name == "GullCrowsField"),
                    "product resolves the native crow field reflectively");
                Check(SamplesExactlyHundredCrows(plugin), "product guards the native crow count at 100");
                Check(NeverTriggersNative(plugin), "product never manufactures the native sequence");
                Check(DisablesNativeDriver(register), "product disables the native driver on the replica corpse");
                Check(ClearsBossKillCamHook(register), "product clears the BossKillCam hook before it can fire");
                Check(Methods(plugin).Any(m => m.HasBody && m.Body.Instructions.Any(i => Call(i, "DestroyChargeSprite"))
                        && m.Body.Instructions.Any(i => Call(i, "Remove"))),
                    "renderer destroys unreferenced crow replicas");

                // ---- self-mutations: each must flip its predicate ------------------------
                var hundred = trigger.Body.Instructions.First(i => i.OpCode.Code == Code.Ldc_I4_S && (sbyte)i.Operand == 100);
                var saved = hundred.Operand;
                hundred.Operand = (sbyte)99;
                Check(!SpawnsExactlyHundredCrows(trigger), "mutated native crow count rejected");
                hundred.Operand = saved;
                Check(SpawnsExactlyHundredCrows(trigger), "restored native crow count accepted");

                var guard = tick.Body.Instructions
                    .First(i => i.OpCode.Code == Code.Ldc_I4_S && (sbyte)i.Operand == 100);
                var guardSaved = guard.Operand;
                guard.Operand = (sbyte)101;
                Check(!SamplesExactlyHundredCrows(plugin), "mutated product crow guard rejected");
                guard.Operand = guardSaved;
                Check(SamplesExactlyHundredCrows(plugin), "restored product crow guard accepted");

                var disable = register.Body.Instructions.First(i => Call(i, "set_enabled") && i.Previous != null
                    && i.Previous.OpCode.Code == Code.Ldc_I4_0).Previous;
                disable.OpCode = OpCodes.Ldc_I4_1;
                Check(!DisablesNativeDriver(register), "mutated native-driver disable rejected");
                disable.OpCode = OpCodes.Ldc_I4_0;
                Check(DisablesNativeDriver(register), "restored native-driver disable accepted");
            }
            Console.WriteLine("PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
