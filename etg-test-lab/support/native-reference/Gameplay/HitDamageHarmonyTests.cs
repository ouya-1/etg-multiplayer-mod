using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.Utils;

internal static class HitDamageHarmonyTests
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string leaf = new AssemblyName(request.Name).Name + ".dll";
            foreach (string directory in new[] { args[0], args[1] })
            {
                string path = Path.Combine(directory, leaf);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try
        {
            Type health = Assembly.LoadFrom(Path.Combine(args[1], "Assembly-CSharp.dll")).GetType("HealthHaver", true);
            Type plugin = Assembly.LoadFrom(args[2]).GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
            Probe(health.GetMethod("ApplyDamageDirectional", BindingFlags.NonPublic | BindingFlags.Instance),
                plugin.GetMethod("RemoteHitDamagePostfix", BindingFlags.NonPublic | BindingFlags.Static));
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Probe(MethodInfo original, MethodInfo postfix)
    {
        PatchInfo patches = new PatchInfo();
        patches.AddPostfix(postfix, "damage-observation", Priority.Normal, new string[0], new string[0], false);
        using (DynamicMethodDefinition copy = new DynamicMethodDefinition(original))
        using (ILContext context = new ILContext(copy.Definition))
        {
            context.Invoke(delegate(ILContext body) { HarmonyManipulator.Manipulate(original, patches, body); });
            ParameterDefinition damage = copy.Definition.Parameters[copy.Definition.HasThis ? 0 : 1];
            if (damage.Name != original.GetParameters()[0].Name || damage.ParameterType.FullName != "System.Single")
                throw new Exception("Wrong original parameter: " + damage);
            int writes = 0, consumers = 0, calls = 0;
            foreach (Instruction instruction in copy.Definition.Body.Instructions)
            {
                if ((instruction.OpCode == OpCodes.Starg_S || instruction.OpCode == OpCodes.Starg)
                    && instruction.Operand == damage) writes++;
                MethodReference method = instruction.Operand as MethodReference;
                if (method == null) continue;
                if (method.Name == "OnDidDamage" && writes > 0) consumers++;
                if (method.Name != postfix.Name) continue;
                Instruction load = instruction.Previous;
                if (load.OpCode != OpCodes.Ldarg_1 && !((load.OpCode == OpCodes.Ldarg || load.OpCode == OpCodes.Ldarg_S)
                    && load.Operand == damage)) throw new Exception("Not the mutated damage argument: " + load);
                calls++;
                Console.WriteLine("HarmonyX {0}: {1} -> {2}", typeof(PatchInfo).Assembly.GetName().Version, load, method.Name);
            }
            if (writes == 0 || consumers == 0 || calls != 1) throw new Exception("Native damage IL or postfix not reached");
            Console.WriteLine("PASS managed IL only: damage writes={0}, native personal consumers={1}, postfix={2}", writes, consumers, calls);
        }
    }
}
