using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

public static class R9CheeseNativeIl
{
    private static string[] directories;
    private static int checks, failures;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
    }

    private static bool SameLabels(CodeInstruction left, CodeInstruction right)
    {
        if (left.labels.Count != right.labels.Count) return false;
        for (int index = 0; index < left.labels.Count; index++)
            if (!left.labels[index].Equals(right.labels[index])) return false;
        return true;
    }

    private static int Run(string productPath, string gameRoot)
    {
        Assembly product = Assembly.LoadFrom(productPath);
        Assembly native = Assembly.LoadFrom(Path.Combine(gameRoot, "EtG_Data/Managed/Assembly-CSharp.dll"));
        Assembly unity = Assembly.LoadFrom(Path.Combine(gameRoot, "EtG_Data/Managed/UnityEngine.CoreModule.dll"));
        Type gameObject = unity.GetType("UnityEngine.GameObject", true);
        Type vector = unity.GetType("UnityEngine.Vector3", true);
        Type cheese = native.GetType("CheeseWheelItem", true);
        Type actor = native.GetType("GameActor", true);
        Type spriteBase = native.GetType("tk2dBaseSprite", true);
        Type spriteType = native.GetType("tk2dSprite", true);
        Type collectionType = native.GetType("tk2dSpriteCollectionData", true);
        Type spawnManager = native.GetType("SpawnManager", true);
        Type plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        MethodInfo duration = AccessTools.Method(cheese, "HandleDuration");
        MethodInfo moveNext = AccessTools.EnumeratorMoveNext(duration);
        MethodInfo play = AccessTools.Method(actor, "PlayEffectOnActor",
            new[] { gameObject, vector, typeof(bool), typeof(bool), typeof(bool) });
        MethodInfo despawn = AccessTools.Method(spawnManager, "Despawn", new[] { gameObject });
        MethodInfo capture = AccessTools.Method(plugin, "SpawnPlayerCheeseSource");
        MethodInfo retire = AccessTools.Method(plugin, "DespawnPlayerCheeseSource");
        ILGenerator generator;
        List<CodeInstruction> nativeIl = PatchProcessor.GetOriginalInstructions(moveNext, out generator);
        int nativePlayCalls = nativeIl.Count(instruction => instruction.Calls(play));
        int nativeDespawnCalls = nativeIl.Count(instruction => instruction.Calls(despawn));
        Check(nativePlayCalls == 1 && nativeDespawnCalls == 1,
            "shipping CheeseWheelItem.HandleDuration has one attached spawn call and its matching Despawn");
        Check(capture.IsStatic && capture.ReturnType == play.ReturnType
            && capture.GetParameters().Select(parameter => parameter.ParameterType)
                .SequenceEqual(new[] { actor, play.GetParameters()[0].ParameterType, play.GetParameters()[1].ParameterType,
                    typeof(bool), typeof(bool), typeof(bool) }),
            "spawn wrapper static stack signature matches native receiver plus all five arguments and result");
        Check(retire.IsStatic && retire.ReturnType == despawn.ReturnType
            && retire.GetParameters().Select(parameter => parameter.ParameterType)
                .SequenceEqual(despawn.GetParameters().Select(parameter => parameter.ParameterType)),
            "Despawn wrapper static stack signature and result match native call");
        MethodInfo attach = AccessTools.Method(spriteBase, "AttachRenderer");
        MethodInfo height = AccessTools.Method(spriteBase, "set_HeightOffGround");
        List<CodeInstruction> attachIl = PatchProcessor.GetOriginalInstructions(play, out generator);
        Check(attachIl.Any(instruction => instruction.Calls(attach)) && attachIl.Any(instruction => instruction.Calls(height)),
            "native attached-effect path attaches renderer and applies HeightOffGround");
        MethodInfo depth = AccessTools.Method(spriteBase, "UpdateZDepthAttached");
        MethodInfo writeDepth = AccessTools.Method(spriteBase, "UpdateZDepthInternal");
        List<CodeInstruction> depthIl = PatchProcessor.GetOriginalInstructions(depth, out generator);
        List<CodeInstruction> writeDepthIl = PatchProcessor.GetOriginalInstructions(writeDepth, out generator);
        Check(depthIl.Any(instruction => instruction.Calls(AccessTools.Method(spriteBase, "get_HeightOffGround")))
            && depthIl.Any(instruction => instruction.Calls(writeDepth))
            && writeDepthIl.Any(instruction => instruction.operand is MethodInfo
                && ((MethodInfo)instruction.operand).Name == "set_position"),
            "native attached depth derives world z from parent depth, height and relative y");
        MethodInfo rotation = AccessTools.Method(spriteBase, "ForceRotationRebuild");
        List<CodeInstruction> rotationIl = PatchProcessor.GetOriginalInstructions(rotation, out generator);
        Check(!rotationIl.Any(instruction => instruction.operand is MethodInfo
                && ((MethodInfo)instruction.operand).Name == "set_position")
            && !rotationIl.Any(instruction => instruction.operand is MethodInfo
                && ((MethodInfo)instruction.operand).Name == "set_localPosition"),
            "ForceRotationRebuild does not write transform position or depth");
        MethodInfo updateMaterial = AccessTools.Method(spriteType, "UpdateMaterial");
        List<CodeInstruction> materialIl = PatchProcessor.GetOriginalInstructions(updateMaterial, out generator);
        MethodInfo collectionInit = AccessTools.Method(collectionType, "Init");
        List<CodeInstruction> collectionIl = PatchProcessor.GetOriginalInstructions(collectionInit, out generator);
        Check(materialIl.Any(instruction => instruction.operand is FieldInfo
                && ((FieldInfo)instruction.operand).Name == "materialInst")
            && materialIl.Any(instruction => instruction.operand is MethodInfo
                && ((MethodInfo)instruction.operand).Name == "set_material")
            && collectionIl.Any(instruction => instruction.operand is FieldInfo
                && ((FieldInfo)instruction.operand).Name == "materialInsts")
            && collectionIl.Any(instruction => instruction.operand is FieldInfo
                && ((FieldInfo)instruction.operand).Name == "materialId"),
            "native collection materialId populates materialInsts and tk2dSprite assigns that material instance");
        MethodInfo transpiler = AccessTools.Method(plugin, "PlayerCheeseDurationTranspiler");
        List<CodeInstruction> before = nativeIl.Select(instruction => new CodeInstruction(instruction.opcode, instruction.operand)
            { labels = new List<Label>(instruction.labels) }).ToList();
        List<CodeInstruction> output = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null,
            new object[] { nativeIl })).ToList();
        int captures = output.Count(instruction => instruction.Calls(capture));
        int retires = output.Count(instruction => instruction.Calls(retire));
        Check(captures == 1 && retires == 1, "transpiler binds exactly the real native spawn and terminal Despawn sites");
        Check(output.Count == before.Count, "transpiler preserves native instruction count");
        if (output.Count == before.Count)
        {
            for (int index = 0; index < before.Count; index++)
            {
                bool spawnSite = before[index].Calls(play), despawnSite = before[index].Calls(despawn);
                bool same = output[index].opcode == (spawnSite || despawnSite ? OpCodes.Call : before[index].opcode)
                    && Equals(output[index].operand, spawnSite ? capture : despawnSite ? retire : before[index].operand)
                    && SameLabels(output[index], before[index]);
                Check(same, "native IL site/label mapping preserved at instruction " + index);
            }
        }
        MethodInfo install = AccessTools.Method(plugin, "InstallPlayerCheeseHooks");
        List<CodeInstruction> installIl = PatchProcessor.GetOriginalInstructions(install, out generator);
        Check(installIl.Any(instruction => instruction.opcode == OpCodes.Ldstr
            && Equals(instruction.operand, "PlayerCheeseDurationTranspiler")),
            "product hook installation registers the tested transpiler");
        MethodInfo consumer = AccessTools.Method(plugin, "ApplyPlayerCheese");
        List<CodeInstruction> consumerIl = PatchProcessor.GetOriginalInstructions(consumer, out generator);
        Check(consumerIl.Any(instruction => instruction.operand is MethodInfo
                && ((MethodInfo)instruction.operand).Name == "set_localPosition")
            && consumerIl.Any(instruction => instruction.Calls(AccessTools.Method(spriteBase, "ForceRotationRebuild")))
            && !consumerIl.Any(instruction => instruction.Calls(attach)),
            "consumer applies evaluated source local depth without registering a second depth attachment");
        Console.WriteLine("R9_CHEESE_NATIVE_IL checks=" + checks + " failures=" + failures
            + " actualNativeIl=true nativeUnityExecution=false");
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
