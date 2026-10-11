using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class BossBarNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { checks++; if (!value) throw new Exception("FAIL: " + label); }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static bool Call(Instruction instruction, string name)
    {
        return (instruction.OpCode.Code == Code.Call || instruction.OpCode.Code == Code.Callvirt)
            && instruction.Operand is MethodReference && ((MethodReference)instruction.Operand).Name == name;
    }
    private static bool Calls(MethodDefinition method, string name)
    { return method.Body.Instructions.Any(i => Call(i, name)); }
    private static bool Field(Instruction instruction, string name)
    { return instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == name; }
    private static void Dump(StreamWriter writer, MethodDefinition method)
    { writer.WriteLine(method.FullName); foreach (Instruction i in method.Body.Instructions) writer.WriteLine(i); }
    private static bool NativeFraction(MethodDefinition method)
    {
        Instruction[] code = method.Body.Instructions.ToArray();
        int current = Array.FindIndex(code, i => Call(i, "GetCurrentHealth"));
        int maximum = Array.FindIndex(code, i => Call(i, "GetMaxHealth"));
        int update = Array.FindIndex(code, i => Call(i, "UpdateBossHealth"));
        if (current < 0 || maximum <= current || update <= maximum) return false;
        Instruction[] fraction = code.Skip(current).Take(update - current).ToArray();
        return fraction.Count(i => i.OpCode.Code == Code.Div) == 2
            && fraction.Any(i => Field(i, "barSprites")) && fraction.Any(i => Call(i, "get_Count"));
    }
    private static bool PerActorHealth(MethodDefinition method)
    { return Calls(method, "SetHealthMaximum") && Calls(method, "ForceSetCurrentHealth") && Calls(method, "UpdateClientBossBars"); }

    public static int Main(string[] args)
    {
        try
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
            using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
            using (StreamWriter dump = new StreamWriter(args[2]))
            {
                TypeDefinition ui = native.MainModule.Types.Single(t => t.Name == "GameUIBossHealthController");
                TypeDefinition plugin = product.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
                MethodDefinition late = Method(ui, "LateUpdate");
                MethodDefinition register = Method(ui, "RegisterBossHealthHaver");
                MethodDefinition deregister = Method(ui, "DeregisterBossHealthHaver");
                MethodDefinition disable = Method(ui, "DisableBossHealth");
                MethodDefinition update = Method(plugin, "UpdateClientBossBars");
                MethodDefinition tick = Method(plugin, "TickBossSync");
                MethodDefinition clear = Method(plugin, "ClearBossState");
                foreach (MethodDefinition method in new[] { late, register, deregister, disable, update, tick, clear })
                    Dump(dump, method);

                Check(NativeFraction(late), "native fraction divides member health by bar count");
                Check(Calls(register, "Contains") && Calls(register, "AddPrefab"), "native registration deduplicates and creates segments");
                Check(Calls(deregister, "IndexOf") && Calls(deregister, "UpdateBossHealth") && Calls(deregister, "set_Item"),
                    "native deregistration updates a member slot");
                Instruction slot = deregister.Body.Instructions.First(i => Call(i, "set_Item"));
                Check(slot.Previous != null && slot.Previous.OpCode.Code == Code.Ldnull, "native deregistration leaves a null member slot");
                Instruction[] death = deregister.Body.Instructions.ToArray();
                int live = Array.FindIndex(death, i => Call(i, "get_IsAlive"));
                int clean = Array.FindIndex(death, i => Call(i, "ClearExtraBarData"));
                Check(live >= 0 && clean > live && death.Skip(live).Take(clean - live).Any(i => i.OpCode.Code == Code.Ret),
                    "native live-member branch can return before clearing segments");
                Check(Calls(disable, "ClearExtraBarData") && Calls(disable, "Clear"), "native disable resets encounter membership");
                Check(PerActorHealth(tick), "product updates per-actor health before bar reconciliation");
                Check(Calls(update, "DeregisterBossHealthHaver") && Calls(update, "RegisterBossHealthHaver")
                    && Calls(update, "ClearBossBars"), "product retains native removal and rebuild paths");
                Check(!Calls(update, "ForceSetCurrentHealth") && !Calls(update, "SetHealthMaximum"),
                    "membership reconciliation does not alter health");
                Check(update.Body.Instructions.Any(i => Field(i, "bossBarRoom"))
                    && update.Body.Instructions.Any(i => Field(i, "bossBarHealth"))
                    && Calls(update, "BossController"), "reconciliation includes room and controller ownership");
                Check(clear.Body.Instructions.Any(i => Field(i, "bossBarHealth"))
                    && clear.Body.Instructions.Any(i => Field(i, "bossBarRoom"))
                    && Calls(clear, "ClearBossBars"), "world reset clears mirrored bar ownership");
                Check(!Calls(tick, "ForceUpdateBossHealth"), "product does not overwrite a combined bar with a single aggregate");

                Instruction divide = late.Body.Instructions.First(i => i.OpCode.Code == Code.Div);
                divide.OpCode = OpCodes.Nop;
                Check(!NativeFraction(late), "missing fraction division mutation rejected");
                Instruction health = tick.Body.Instructions.First(i => Call(i, "ForceSetCurrentHealth"));
                health.OpCode = OpCodes.Nop; health.Operand = null;
                Check(!PerActorHealth(tick), "missing per-actor health update mutation rejected");
            }
            Console.WriteLine("PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
