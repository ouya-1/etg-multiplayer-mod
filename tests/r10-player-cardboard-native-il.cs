using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

public static class R10CardboardNativeIl
{
    private static string[] directories;
    private static int checks, failures;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + label); }
    }

    private static List<CodeInstruction> Read(MethodBase method)
    {
        ILGenerator generator;
        return PatchProcessor.GetOriginalInstructions(method, out generator);
    }

    private static bool CallsNamed(MethodBase method, string owner, string name)
    {
        return Read(method).Any(instruction => instruction.operand is MethodInfo
            && ((MethodInfo)instruction.operand).DeclaringType.Name == owner && ((MethodInfo)instruction.operand).Name == name);
    }

    private static int Run(string productPath, string gameRoot)
    {
        Assembly product = Assembly.LoadFrom(productPath);
        Assembly native = Assembly.LoadFrom(Path.Combine(gameRoot, "EtG_Data/Managed/Assembly-CSharp.dll"));
        Assembly unity = Assembly.LoadFrom(Path.Combine(gameRoot, "EtG_Data/Managed/UnityEngine.CoreModule.dll"));
        Type plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        Type item = native.GetType("CardboardBoxItem", true);
        Type player = native.GetType("PlayerController", true);
        Type animator = native.GetType("tk2dSpriteAnimator", true);
        Type gameObject = unity.GetType("UnityEngine.GameObject", true);
        MethodInfo effect = AccessTools.Method(item, "DoEffect");
        MethodInfo register = AccessTools.Method(player, "RegisterAttachedObject", new[] { gameObject, typeof(string), typeof(float) });
        MethodInfo wrapper = AccessTools.Method(plugin, "SpawnPlayerCardboardSource");
        MethodInfo transpiler = AccessTools.Method(plugin, "PlayerCardboardSpawnTranspiler");
        List<CodeInstruction> input = Read(effect);
        Check(input.Count(instruction => instruction.Calls(register)) == 1, "shipping 216 effect has one real attached-object registration");
        Check(wrapper.IsStatic && wrapper.ReturnType == register.ReturnType
            && wrapper.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(
                new[] { player, gameObject, typeof(string), typeof(float) }),
            "static wrapper preserves exact native receiver, arguments and result stack");
        List<CodeInstruction> before = input.Select(instruction => new CodeInstruction(instruction.opcode, instruction.operand)
            { labels = new List<Label>(instruction.labels), blocks = new List<ExceptionBlock>(instruction.blocks) }).ToList();
        List<CodeInstruction> output = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { input })).ToList();
        Check(output.Count == before.Count && output.Count(instruction => instruction.Calls(wrapper)) == 1,
            "real product transpiler replaces exactly the shipping registration site");
        for (int index = 0; index < Math.Min(output.Count, before.Count); index++)
        {
            bool replaced = before[index].Calls(register);
            Check(output[index].opcode == (replaced ? OpCodes.Call : before[index].opcode)
                && Equals(output[index].operand, replaced ? wrapper : before[index].operand)
                && output[index].labels.SequenceEqual(before[index].labels)
                && output[index].blocks.SequenceEqual(before[index].blocks),
                "native instruction, branch label and exception block preserved " + index);
        }
        Check(Read(wrapper).Count(instruction => instruction.Calls(register)) == 1,
            "source wrapper invokes original registration once");
        Check(Read(AccessTools.Method(plugin, "InstallPlayerCardboardHooks")).Any(instruction => Equals(instruction.operand, "DoEffect"))
            && Read(AccessTools.Method(plugin, "InstallPlayerCardboardHooks")).Any(instruction => Equals(instruction.operand, "PlayerCardboardSpawnTranspiler")),
            "installation selects the actual effect and tested transpiler");
        MethodInfo exit = AccessTools.Method(item, "BreakStealth");
        List<CodeInstruction> exitIl = Read(exit);
        MethodInfo deregister = AccessTools.Method(player, "DeregisterAttachedObject", new[] { gameObject, typeof(bool) });
        MethodInfo playOff = AccessTools.Method(animator, "PlayAndDestroyObject", new[] { typeof(string), typeof(Action) });
        int unbind = exitIl.FindIndex(instruction => instruction.Calls(deregister));
        int off = exitIl.FindIndex(instruction => instruction.Calls(playOff));
        Check(unbind > 0 && exitIl[unbind - 1].opcode == OpCodes.Ldc_I4_0 && off > unbind
            && exitIl.Any(instruction => Equals(instruction.operand, "cardboard_off")),
            "shipping exit restores owner then unparents without destruction before off");
        Check(CallsNamed(deregister, "Transform", "set_parent") && CallsNamed(deregister, "Object", "Destroy"),
            "native deregistration retains false-unparent and true-destroy branches");
        Check(CallsNamed(AccessTools.Method(item, "OnPreDrop"), "CardboardBoxItem", "BreakStealth"), "real drop reaches native box exit");
        Check(CallsNamed(AccessTools.Method(item, "OnDamaged"), "CardboardBoxItem", "BreakStealth"), "real damage reaches native box exit");
        MethodInfo activeEffect = AccessTools.Method(item, "DoActiveEffect");
        Check(CallsNamed(activeEffect, "CardboardBoxItem", "BreakStealth"), "real repeated use reaches native box exit");
        Check(CallsNamed(AccessTools.Method(item, "OnItemSwitched"), "PlayerItem", "DoActiveEffect")
            && activeEffect.GetBaseDefinition().DeclaringType.Name == "PlayerItem",
            "shipping switch invokes PlayerItem virtual slot implemented by CardboardBoxItem exit");
        MethodInfo completion = AccessTools.Method(animator, "StopAndDestroyGameObject");
        Check(Read(playOff).Any(instruction => Equals(instruction.operand, completion))
            && CallsNamed(completion, "SpawnManager", "Despawn"),
            "real off completion is registered callback followed by native Despawn");
        Check(!Read(exit).Concat(Read(playOff)).Concat(Read(completion)).Any(instruction => instruction.operand is MethodInfo
            && ((MethodInfo)instruction.operand).Name.IndexOf("Debris", StringComparison.OrdinalIgnoreCase) >= 0),
            "this box exit chain does not invent a debris conversion");
        MethodInfo late = AccessTools.Method(item, "LateUpdate");
        Check(Read(late).Any(instruction => Equals(instruction.operand, "move_right_backwards"))
            && Read(late).Any(instruction => Equals(instruction.operand, "move_right_forward"))
            && Read(late).Any(instruction => Equals(instruction.operand, "idle_back"))
            && Read(late).Any(instruction => Equals(instruction.operand, "cardboard_on")),
            "shipping independent box animation uses exact native plural backwards clip");
        MethodInfo consumer = AccessTools.Method(plugin, "ApplyPlayerCardboard");
        Check(CallsNamed(consumer, "Transform", "SetParent") && CallsNamed(consumer, "Transform", "set_localPosition")
            && CallsNamed(consumer, "Transform", "get_position") && CallsNamed(consumer, "Transform", "set_position")
            && CallsNamed(consumer, "tk2dBaseSprite", "ForceRotationRebuild")
            && !CallsNamed(consumer, "tk2dSpriteAnimator", "Play")
            && !CallsNamed(consumer, "PlayerController", "RegisterAttachedObject")
            && !CallsNamed(consumer, "tk2dBaseSprite", "AttachRenderer"),
            "consumer applies local XY and evaluated world depth without native effects, animation events or body renderer registration");
        Check(Read(AccessTools.Method(plugin, "TickPlayerCardboard")).Count(instruction => instruction.operand is MethodInfo
            && ((MethodInfo)instruction.operand).DeclaringType.Name == "Transform"
            && ((MethodInfo)instruction.operand).Name == "get_position") >= 2,
            "source sampler reads world position separately from the conditional local-XY sample");
        Type spriteBase = native.GetType("tk2dBaseSprite", true);
        Check(CallsNamed(AccessTools.Method(native.GetType("PhysicsEngine", true), "LateUpdate"), "tk2dBaseSprite", "UpdateZDepth")
            && CallsNamed(AccessTools.Method(spriteBase, "UpdateZDepth"), "tk2dBaseSprite", "UpdateZDepthInternal")
            && CallsNamed(AccessTools.Method(spriteBase, "UpdateZDepthInternal"), "Transform", "set_position"),
            "shipping physical movement evaluates sprite depth and writes its world transform");
        Check(CallsNamed(AccessTools.Method(plugin, "Awake"), "EtgMultiplayerPlugin", "InstallPlayerCardboardHooks")
            && CallsNamed(AccessTools.Method(plugin, "Update"), "EtgMultiplayerPlugin", "TickPlayerCardboard")
            && CallsNamed(AccessTools.Method(plugin, "IsCompletePacket"), "PlayerCardboardWire", "Valid")
            && CallsNamed(AccessTools.Method(plugin, "HandleWorldPacket"), "EtgMultiplayerPlugin", "AcceptPlayerCardboard")
            && CallsNamed(AccessTools.Method(plugin, "HandleClientWorldPacket"), "EtgMultiplayerPlugin", "HandlePlayerCardboardUplink"),
            "compiled product installs, ticks, validates and routes both network directions");
        Check(CallsNamed(AccessTools.Method(plugin, "TickGhosts"), "EtgMultiplayerPlugin", "RetirePlayerCardboardGhost")
            && CallsNamed(AccessTools.Method(plugin, "ClearGhosts"), "EtgMultiplayerPlugin", "ClearPlayerCardboardGhosts"),
            "compiled ghost rebuild and reset paths retire attached and detached cardboard visuals");
        Console.WriteLine("R10_CARDBOARD_NATIVE_IL checks=" + checks + " failures=" + failures + " actualNativeIl=true nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }

    public static int Main(string[] arguments)
    {
        directories = new[] { Path.GetDirectoryName(arguments[0]), Path.Combine(arguments[1], "EtG_Data/Managed"),
            Path.Combine(arguments[1], "BepInEx/core") };
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            foreach (string directory in directories)
            {
                string path = Path.Combine(directory, new AssemblyName(request.Name).Name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        return Run(arguments[0], arguments[1]);
    }
}
