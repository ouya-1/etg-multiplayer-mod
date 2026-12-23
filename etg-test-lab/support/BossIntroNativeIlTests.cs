using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class BossIntroNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { checks++; if (!value) throw new Exception("FAIL: " + label); }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static MethodDefinition CalledMethod(MethodDefinition caller, string name)
    {
        var call = caller.Body.Instructions.Single(instruction => Call(instruction, name));
        return ((MethodReference)call.Operand).Resolve();
    }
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
    private static bool NativeReadyAfterBindings(MethodDefinition method)
    {
        Instruction[] code = method.Body.Instructions.ToArray();
        int ready = Array.FindIndex(code, i => Field(i, Code.Stfld, "m_initialized"));
        return ready > 0 && code[ready - 1].OpCode.Code == Code.Ldc_I4_1
            && new[] { "m_smiley", "m_shades", "m_smileyShadow", "m_shadesShadow" }
                .All(name => code.Take(ready).Any(i => Field(i, Code.Stfld, name)));
    }
    private static bool ReadsReadiness(MethodDefinition method)
    {
        return method.Body.Instructions.Any(i => Field(i, Code.Ldfld, "m_initialized"));
    }
    private static void Dump(StreamWriter writer, MethodDefinition method)
    { writer.WriteLine(method.FullName); foreach (var i in method.Body.Instructions) writer.WriteLine(i); }
    private static IEnumerable<MethodDefinition> Methods(TypeDefinition type)
    { return type.Methods.Concat(type.NestedTypes.SelectMany(Methods)); }
    private static bool WritesMinimapFlag(TypeDefinition type, bool value)
    {
        return Methods(type).Where(m => m.HasBody).Any(m => m.Body.Instructions.Any(i =>
            Field(i, Code.Stfld, "TemporarilyPreventMinimap") && i.Previous != null
            && i.Previous.OpCode.Code == (value ? Code.Ldc_I4_1 : Code.Ldc_I4_0)));
    }

    public static int Main(string[] args)
    {
        try
        {
            using (var native = AssemblyDefinition.ReadAssembly(args[0]))
            using (var product = AssemblyDefinition.ReadAssembly(args[1]))
            using (var dump = new StreamWriter(args[2]))
            {
                var twins = native.MainModule.Types.Single(t => t.Name == "BulletBrosIntroDoer");
                var generic = native.MainModule.Types.Single(t => t.Name == "GenericIntroDoer");
                var plugin = product.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
                var update = Method(twins, "Update");
                var start = Method(twins, "StartIntro");
                var phase = Method(generic.NestedTypes.Single(t => t.Name.Contains("FrameDelayedTriggerSequence")), "MoveNext");
                var select = Method(plugin, "FindAssembledBossIntro");
                var commit = Method(plugin, "StartAssembledBossIntro");
                foreach (var method in new[] { update, start, phase, select, commit }) Dump(dump, method);
                var ready = twins.Fields.Single(f => f.Name == "m_initialized");
                Check(ready.IsPrivate && ready.FieldType.FullName == "System.Boolean",
                    "native readiness field is a private boolean");
                Check(NativeReadyAfterBindings(update), "native readiness follows both animator and shadow bindings");
                Check(update.Body.Instructions.Any(i => Field(i, Code.Ldfld, "ShadowObject")),
                    "native initialization depends on a shadow");
                Check(start.Body.Instructions.Any(i => Field(i, Code.Ldfld, "m_shades"))
                    && start.Body.Instructions.Any(i => Call(i, "get_spriteAnimator")),
                    "native intro consumes the sibling animator");
                var sequence = phase.Body.Instructions.ToArray();
                int lockInput = Array.FindIndex(sequence, i => Call(i, "SetInputOverride"));
                int specific = Array.FindIndex(sequence, i => Call(i, "PlayerWalkedIn"));
                Check(lockInput >= 0 && specific > lockInput,
                    "native sequence locks input before specific intro callback");
                var code = select.Body.Instructions.ToArray();
                Check(ReadsReadiness(select), "product reads native readiness");
                Check(Array.FindIndex(code, i => Call(i, "ChangeToVisibility")) >= 0
                    && Array.FindIndex(code, i => Call(i, "ChangeToVisibility"))
                        < Array.FindIndex(code, i => Field(i, Code.Ldfld, "m_initialized")),
                    "visibility preparation precedes readiness read in selector");
                Check(!code.Any(i => Call(i, "SetValue") || Call(i, "Update") || Call(i, "StartIntro")
                    || Field(i, Code.Stfld, "m_initialized")),
                    "selector does not manufacture native initialization");
                Check(!code.Any(i => Call(i, "TriggerSequence") || Call(i, "SetInputOverride")
                    || Call(i, "WarpToPoint")), "selector does not start or move the encounter");
                Check(code.Any(i => Call(i, "get_enabled")) && code.Any(i => Call(i, "get_activeInHierarchy")),
                    "selector retains component activity checks");
                var commitCode = commit.Body.Instructions.ToArray();
                int selected = Array.FindIndex(commitCode, i => Call(i, "FindAssembledBossIntro"));
                int trigger = Array.FindIndex(commitCode, i => Call(i, "TriggerSequence"));
                Check(selected >= 0 && trigger > selected
                    && commitCode.Skip(selected).Take(trigger - selected).Any(i => i.OpCode.Code == Code.Ret),
                    "commit can return after selection before native trigger");

                var gull = native.MainModule.Types.Single(t => t.Name == "GatlingGullIntroDoer");
                Check(WritesMinimapFlag(generic, true) && WritesMinimapFlag(generic, false),
                    "native generic intro hides and restores minimap");
                Check(WritesMinimapFlag(gull, true) && WritesMinimapFlag(gull, false),
                    "native Gull intro hides and restores minimap");
                var minimap = native.MainModule.Types.Single(t => t.Name == "Minimap");
                Check(minimap.Fields.Any(f => f.Name == "TemporarilyPreventMinimap"
                    && f.IsPublic && f.FieldType.FullName == "System.Boolean"), "native minimap flag contract");
                var begin = CalledMethod(Method(plugin, "BeginClientBossIntro"), "BeginIntroMinimap");
                var end = CalledMethod(Method(plugin, "EndClientBossIntro"), "EndIntroMinimap");
                var restore = CalledMethod(end, "RestoreIntroMinimapFlag");
                Dump(dump, begin); Dump(dump, end); Dump(dump, restore);
                Check(begin.Body.Instructions.Any(i => Call(i, "ToggleMinimap"))
                    && begin.Body.Instructions.Any(i => Field(i, Code.Stfld, "bossSavedPreventMinimap"))
                    && begin.Body.Instructions.Any(i => Field(i, Code.Stfld, "TemporarilyPreventMinimap")),
                    "compiled client intro saves collapses and hides minimap");
                Check(restore.Body.Instructions.Any(i => Field(i, Code.Ldfld, "bossSavedPreventMinimap"))
                    && restore.Body.Instructions.Any(i => Field(i, Code.Stfld, "TemporarilyPreventMinimap"))
                    && end.Body.Instructions.Any(i => Field(i, Code.Stfld, "bossIntroMinimap")),
                    "compiled client ending restores saved map and releases owner");
                var initialized = update.Body.Instructions.First(i => Field(i, Code.Stfld, "m_initialized"));
                initialized.OpCode = OpCodes.Nop; initialized.Operand = null;
                Check(!NativeReadyAfterBindings(update), "missing native readiness write mutation rejected");
                var read = select.Body.Instructions.First(i => Field(i, Code.Ldfld, "m_initialized"));
                read.OpCode = OpCodes.Nop; read.Operand = null;
                Check(!ReadsReadiness(select), "missing readiness read mutation rejected");
            }
            Console.WriteLine("PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
