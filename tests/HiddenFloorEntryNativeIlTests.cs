using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Mono.Cecil;
using EtgMultiplayer;

internal static class HiddenFloorEntryNativeIlTests
{
    public static void Verify(string assemblyPath, Action<bool, string> check)
    {
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath))
        {
            TypeDefinition nativePlayer = assembly.MainModule.Types.Single(type => type.Name == "PlayerController");
            MethodDefinition fall = nativePlayer.Methods.Single(method => method.Name == "Fall");
            MethodDefinition fallDown = nativePlayer.NestedTypes.Single(type => type.Name == "<FallDownCR>c__Iterator14")
                .Methods.Single(method => method.Name == "MoveNext");
            MethodDefinition respawn = nativePlayer.NestedTypes.Single(type => type.Name == "<PitRespawn>c__Iterator13")
                .Methods.Single(method => method.Name == "MoveNext");
            MethodInfo fixtureRespawn = AccessTools.Method(typeof(PlayerController), "PitRespawn");
            MethodInfo fixtureMoveNext = AccessTools.EnumeratorMoveNext(fixtureRespawn);
            List<CodeInstruction> fixtureBody = PatchProcessor.GetOriginalInstructions(fixtureMoveNext,
                new DynamicMethod("FixtureRespawnIL", typeof(void), Type.EmptyTypes).GetILGenerator());
            int fixtureImmunity = fixtureBody.FindIndex(instruction => instruction.LoadsField(
                AccessTools.Field(typeof(PlayerController), "ImmuneToPits")));
            FieldInfo fixturePlayer = (FieldInfo)fixtureBody[fixtureImmunity - 1].operand;
            int nativeImmunity = respawn.Body.Instructions.ToList().FindIndex(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.DeclaringType.FullName == "PlayerController" && field.Name == "ImmuneToPits";
            });
            FieldReference nativeOwner = (FieldReference)respawn.Body.Instructions[nativeImmunity - 1].Operand;
            Dictionary<short, OpCode> opcodes = new Dictionary<short, OpCode>();
            foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                OpCode opcode = (OpCode)field.GetValue(null);
                opcodes[opcode.Value] = opcode;
            }
            Func<MethodDefinition, List<CodeInstruction>> project = method => method.Body.Instructions.Select(instruction => {
                object operand = instruction.Operand;
                FieldReference nativeField = operand as FieldReference;
                MethodReference nativeMethod = operand as MethodReference;
                if (nativeField != null && nativeField.DeclaringType.FullName == "PlayerController"
                    && (nativeField.Name == "LevelToLoadOnPitfall" || nativeField.Name == "m_cachedLevelToLoadOnPitfall"
                        || nativeField.Name == "ImmuneToPits"))
                    operand = AccessTools.Field(typeof(PlayerController), nativeField.Name);
                else if (nativeField != null && nativeField.FullName == nativeOwner.FullName)
                    operand = fixturePlayer;
                else if (nativeMethod != null && nativeMethod.DeclaringType.FullName == "PlayerController"
                    && nativeMethod.Name == "FallDownCR")
                    operand = AccessTools.Method(typeof(PlayerController), "FallDownCR");
                else if (nativeMethod != null && nativeMethod.DeclaringType.FullName == "OverridableBool"
                    && nativeMethod.Name == "get_Value")
                    operand = AccessTools.PropertyGetter(typeof(OverridableBool), "Value");
                return new CodeInstruction(opcodes[unchecked((short)instruction.OpCode.Value)], operand);
            }).ToList();

            List<CodeInstruction> originalFall = project(fall);
            FieldInfo destination = AccessTools.Field(typeof(PlayerController), "LevelToLoadOnPitfall");
            FieldInfo cache = AccessTools.Field(typeof(PlayerController), "m_cachedLevelToLoadOnPitfall");
            int nativeReads = originalFall.Count(instruction => instruction.LoadsField(destination));
            int cacheIndex = originalFall.FindIndex(instruction => instruction.StoresField(cache));
            check(nativeReads == 2 && cacheIndex > 0 && originalFall[cacheIndex - 1].LoadsField(destination),
                "original game IL has two destination reads and direct cache assignment at IL_" +
                fall.Body.Instructions[cacheIndex].Offset.ToString("x4"));
            DynamicMethod scratch = new DynamicMethod("SpecialPitProjection", typeof(void), Type.EmptyTypes);
            List<CodeInstruction> patchedFall = EtgMultiplayerPlugin.ClientPitfallRouteTranspiler(originalFall,
                scratch.GetILGenerator()).ToList();
            MethodInfo classify = AccessTools.Method(typeof(EtgMultiplayerPlugin), "IsClientSpecialPitDestination");
            MethodInfo filter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "FilterClientPitfallDestination");
            int captureIndex = patchedFall.FindIndex(instruction => instruction.Calls(classify));
            check(captureIndex >= 2 && patchedFall.Count(instruction => instruction.Calls(classify)) == 1
                && patchedFall[captureIndex - 2].LoadsField(destination) && patchedFall[captureIndex - 1].opcode == OpCodes.Dup
                && patchedFall[captureIndex + 1].opcode == OpCodes.Stloc
                && patchedFall[captureIndex + 2].Calls(filter) && patchedFall[captureIndex + 3].StoresField(cache)
                && patchedFall.Count(instruction => instruction.Calls(filter)) == nativeReads,
                "actual native IL projection captures raw special at cache before both route filters");
            int fallDownIndex = patchedFall.FindIndex(instruction => instruction.Calls(
                AccessTools.Method(typeof(PlayerController), "FallDownCR")));
            check(fallDownIndex >= 0 && patchedFall[fallDownIndex + 1].opcode == OpCodes.Ldloc
                && Equals(patchedFall[fallDownIndex + 1].operand, patchedFall[captureIndex + 1].operand)
                && patchedFall[fallDownIndex + 2].opcode == OpCodes.Ldarg_0
                && patchedFall[fallDownIndex + 3].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "BindClientSpecialPitFall"))
                && IsNativeCall(patchedFall[fallDownIndex + 4], "StartCoroutine"),
                "actual native IL binds classified fall enumerator before StartCoroutine");

            List<CodeInstruction> originalRespawn = project(respawn);
            FieldInfo immunity = AccessTools.Field(typeof(PlayerController), "ImmuneToPits");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(OverridableBool), "Value");
            int immuneIndex = originalRespawn.FindIndex(instruction => instruction.Calls(getter));
            check(immuneIndex > 0 && originalRespawn[immuneIndex - 1].LoadsField(immunity)
                && originalRespawn[immuneIndex + 1].opcode == OpCodes.Brtrue
                && originalRespawn.Count(instruction => instruction.Calls(getter)) == 1,
                "original game respawn IL exposes exact immunity gate at IL_" +
                respawn.Body.Instructions[immuneIndex].Offset.ToString("x4"));
            List<CodeInstruction> patchedRespawn = EtgMultiplayerPlugin.ClientSpecialPitImmunityTranspiler(
                originalRespawn).ToList();
            int scopedRead = patchedRespawn.FindIndex(instruction => instruction.Calls(
                AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReadClientSpecialPitImmunity")));
            check(scopedRead >= 3 && patchedRespawn[scopedRead - 3].Calls(getter)
                && patchedRespawn[scopedRead - 2].opcode == OpCodes.Ldarg_0
                && patchedRespawn[scopedRead - 1].LoadsField(fixturePlayer)
                && patchedRespawn[scopedRead + 1].opcode == OpCodes.Brtrue
                && patchedRespawn.Count == originalRespawn.Count + 3
                && patchedRespawn.Count(instruction => IsNativeCall(instruction, "ApplyDamage")) == 1,
                "actual native respawn IL projection alters only immunity read and retains native ApplyDamage for Ghost compatibility");
            List<CodeInstruction> originalFallDown = project(fallDown);
            int respawnCall = originalFallDown.FindIndex(instruction => IsNativeCall(instruction, "PitRespawn"));
            check(respawnCall >= 0 && IsNativeCall(originalFallDown[respawnCall + 1], "StartCoroutine")
                && originalRespawn[immuneIndex - 2].LoadsField(fixturePlayer)
                && respawn.DeclaringType.Fields.Count(field => field.FieldType.FullName == "PlayerController") == 2,
                "original game FallDownCR starts real PitRespawn whose immunity gate uses owner not cached otherPlayer field");
        }
    }

    private static bool IsNativeCall(CodeInstruction instruction, string name)
    {
        MethodReference method = instruction.operand as MethodReference;
        return (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
            && method != null && method.Name == name;
    }
}
