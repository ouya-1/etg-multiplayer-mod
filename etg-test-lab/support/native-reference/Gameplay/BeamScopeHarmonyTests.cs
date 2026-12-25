using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.Utils;

internal static class BeamScopeHarmonyTests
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
        Assembly game = Assembly.LoadFrom(Path.Combine(args[1], "Assembly-CSharp.dll"));
        Type plugin = Assembly.LoadFrom(args[2]).GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        if (plugin.GetMethod("ShadowBeamEffectEnter") != null || plugin.GetMethod("ShadowBeamEffectExit") != null)
            throw new Exception("Shadow beam handlers still declared on the shared owner");
        int failed = 0;
        foreach (bool shadowFirst in new[] { false, true })
        foreach (string target in new[] { "BasicBeamController.HandleBeamFrame", "RaidenBeamController.HandleBeamFrame",
            "ReverseBeamController.HandleBeamFrame", "BasicBeamController.FrameUpdate" })
        {
            string[] parts = target.Split('.');
            MethodInfo original = game.GetType(parts[0], true).GetMethod(parts[1],
                BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            try { Compose(original, plugin, shadowFirst, false); }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL {0} shadowFirst={1}: {2}", target, shadowFirst, error);
                failed++;
            }
        }
        if (failed != 0) return 1;
        Console.WriteLine("PASS HarmonyX: four native targets, both orders, distinct typed locals");
        EtgMultiplayer.EtgMultiplayerPlugin.RunBeamCases();
        return 0;
    }

    private static int Slot(Instruction load, bool address)
    {
        if (address ? load.OpCode == OpCodes.Ldloca || load.OpCode == OpCodes.Ldloca_S
                    : load.OpCode == OpCodes.Ldloc || load.OpCode == OpCodes.Ldloc_S)
            return ((VariableDefinition)load.Operand).Index;
        if (!address && load.OpCode.Code >= Code.Ldloc_0 && load.OpCode.Code <= Code.Ldloc_3)
            return load.OpCode.Code - Code.Ldloc_0;
        throw new Exception("Expected state local at " + load);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static MethodInfo Compose(MethodInfo original, Type plugin, bool shadowFirst, bool execute)
    {
        const BindingFlags hooks = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Type shadow = plugin.GetNestedType("ShadowBeamHooks", BindingFlags.NonPublic);
        bool frame = original.Name == "FrameUpdate";
        bool basic = original.DeclaringType.Name == "BasicBeamController";
        MethodInfo[] prefixes = {
            plugin.GetMethod(frame ? "DevolverBeamPrefix" : basic ? "ClientBasicBeamHomingTargetsPrefix" : "ClientAutoLockBeamTargetsPrefix", hooks),
            shadow.GetMethod("ShadowBeamEffectEnter") };
        MethodInfo[] exits = {
            plugin.GetMethod(frame ? "DevolverScopeFinalizer" : "ClientProjectileTargetsScopeFinalizer", hooks),
            shadow.GetMethod("ShadowBeamEffectExit") };
        if (shadowFirst) { Array.Reverse(prefixes); Array.Reverse(exits); }
        PatchInfo patches = new PatchInfo();
        var defaults = new HarmonyMethod();
        for (int index = 0; index < 2; index++)
        {
            patches.AddPrefix(prefixes[index], "beam", defaults.priority, new string[0], new string[0], false);
            patches.AddFinalizer(exits[index], "beam", defaults.priority, new string[0], new string[0], false);
        }
        using (DynamicMethodDefinition copy = new DynamicMethodDefinition(original))
        using (ILContext context = new ILContext(copy.Definition))
        {
            context.Invoke(delegate(ILContext body) { HarmonyManipulator.Manipulate(original, patches, body); });
            var calls = copy.Definition.Body.Instructions.Where(ins => ins.OpCode == OpCodes.Call).ToList();
            int[] slots = new int[2];
            int previous = -1;
            for (int index = 0; index < 2; index++)
            {
                MethodInfo prefix = prefixes[index], exit = exits[index];
                var writer = calls.Single(ins => ((MethodReference)ins.Operand).Name == prefix.Name);
                if (calls.IndexOf(writer) <= previous) throw new Exception("Unexpected prefix order");
                previous = calls.IndexOf(writer);
                int slot = slots[index] = Slot(writer.Previous, true);
                var readers = calls.Where(ins => ((MethodReference)ins.Operand).Name == exit.Name).ToList();
                string type = copy.Definition.Body.Variables[slot].VariableType.FullName;
                Console.WriteLine("{0}.{1} {2} -> V_{3}:{4} -> {5} x{6}", original.DeclaringType.Name, original.Name,
                    prefix.Name, slot, type, exit.Name, readers.Count);
                if (readers.Count == 0 || readers.Any(ins => Slot(ins.Previous, false) != slot)
                    || prefix.GetParameters().Last().ParameterType.GetElementType().FullName != type
                    || exit.GetParameters().Single().ParameterType.FullName != type)
                    throw new Exception("Mismatched __state: " + prefix.Name + " / " + exit.Name);
            }
            if (slots[0] == slots[1]) throw new Exception("Shared __state local V_" + slots[0]);
            return execute ? copy.Generate() : null;
        }
    }
}
