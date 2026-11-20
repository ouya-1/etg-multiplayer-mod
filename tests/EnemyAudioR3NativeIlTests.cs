using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Emit = System.Reflection.Emit;

internal static class EnemyAudioR3NativeIlTests
{
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("enemy-r3-native-" + name);
        Console.WriteLine("PASS enemy-r3-native-" + name);
    }

    private static MethodDefinition Find(TypeDefinition type, string name, int parameters)
    {
        foreach (MethodDefinition method in type.Methods)
            if (method.Name == name && method.Parameters.Count == parameters) return method;
        throw new Exception(type.Name + "/" + name);
    }

    internal static void Run(ModuleDefinition game, ModuleDefinition firstpass, string fixturePath)
    {
        MethodDefinition dash = Find(game.GetType("DashBehavior"), "BeginState", 1);
        int posts = 0, postIndex = -1, shadowIndex = -1, eventIndex = -1, playerIndex = -1;
        for (int index = 0; index < dash.Body.Instructions.Count; index++)
        {
            Instruction instruction = dash.Body.Instructions[index];
            MemberReference member = instruction.Operand as MemberReference;
            if (member != null && member.Name == "enableShadowTrail") shadowIndex = index;
            if (member != null && member.Name == "get_PrimaryPlayer") playerIndex = index;
            if (Equals(instruction.Operand, "Play_ENM_highpriest_dash_01")) eventIndex = index;
            if (member != null && member.DeclaringType.Name == "AkSoundEngine" && member.Name == "PostEvent")
            { posts++; postIndex = index; }
        }
        Check(posts == 1 && shadowIndex >= 0 && eventIndex > shadowIndex && playerIndex > eventIndex
            && postIndex > playerIndex, "dash-real-call-and-player-emitter");
        Instruction gate = dash.Body.Instructions[shadowIndex + 1];
        Instruction skip = gate.Operand as Instruction;
        Check((gate.OpCode == OpCodes.Brfalse || gate.OpCode == OpCodes.Brfalse_S)
            && skip != null && skip.Offset > dash.Body.Instructions[postIndex].Offset,
            "dash-shadow-false-skips-post");
        bool dashState = false;
        foreach (FieldDefinition field in dash.Parameters[0].ParameterType.Resolve().Fields)
            if (field.Name == "Dash" && field.HasConstant && Convert.ToInt32(field.Constant) == 2) dashState = true;
        Check(dashState, "dash-state-enum");

        Assembly fixture = Assembly.LoadFrom(fixturePath);
        Type plugin = fixture.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        MethodInfo nativePost = fixture.GetType("AkSoundEngine", true).GetMethod("PostEvent");
        MethodInfo transpiler = plugin.GetMethod("EnemyDashAudioTranspiler");
        Dictionary<short, Emit.OpCode> opcodes = new Dictionary<short, Emit.OpCode>();
        foreach (FieldInfo field in typeof(Emit.OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            if (field.FieldType == typeof(Emit.OpCode))
            {
                Emit.OpCode opcode = (Emit.OpCode)field.GetValue(null);
                opcodes[opcode.Value] = opcode;
            }
        List<CodeInstruction> original = new List<CodeInstruction>();
        foreach (Instruction instruction in dash.Body.Instructions)
            original.Add(new CodeInstruction(opcodes[instruction.OpCode.Value],
                instruction == dash.Body.Instructions[postIndex] ? (object)nativePost : instruction.Operand));
        List<CodeInstruction> rewritten = transpiler == null ? original
            : new List<CodeInstruction>((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { original }));
        Check(rewritten.Count == original.Count + 3, "actual-transpiler-rewrites-native-dash-il");
        FieldInfo owner = rewritten[postIndex + 1].operand as FieldInfo;
        Check(rewritten[postIndex].opcode == Emit.OpCodes.Ldarg_0 && owner != null
            && owner.Name == "m_aiActor" && owner.DeclaringType.Name == "BehaviorBase"
            && rewritten[postIndex + 2].opcode == Emit.OpCodes.Ldc_I4_3
            && Equals(rewritten[postIndex + 3].operand, plugin.GetMethod("PostAuthoredAudio")),
            "actual-transpiler-keeps-source-and-site");
        for (int index = 0; index < original.Count; index++)
        {
            if (index == postIndex) continue;
            CodeInstruction actual = rewritten[index > postIndex ? index + 3 : index];
            if (actual.opcode != original[index].opcode || !Equals(actual.operand, original[index].operand))
                throw new Exception("Native Dash instruction changed at " + index);
        }
        Check(true, "native-dash-conditions-and-other-effects-preserved");

        using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(fixturePath))
        {
            MethodDefinition install = Find(product.MainModule.GetType(plugin.FullName), "InstallEnemyScriptAudio", 1);
            bool target = false, method = false, patch = false;
            foreach (Instruction instruction in install.Body.Instructions)
            {
                TypeReference type = instruction.Operand as TypeReference;
                target |= type != null && type.FullName == "DashBehavior";
                method |= Equals(instruction.Operand, "BeginState");
                patch |= Equals(instruction.Operand, "EnemyDashAudioTranspiler");
            }
            Check(target && method && patch, "actual-installer-connects-dash-transpiler");
        }

        foreach (string name in new[] { "CreateProjectileFromBank", "PostWwiseEvent" })
        {
            MethodDefinition method = Find(game.GetType("AIBulletBank") ?? firstpass.GetType("AIBulletBank"), name,
                name == "PostWwiseEvent" ? 2 : 7);
            int switchIndex = -1, eventCall = -1, switchCalls = 0;
            bool group = false, child = false;
            for (int index = 0; index < method.Body.Instructions.Count; index++)
            {
                Instruction instruction = method.Body.Instructions[index];
                MemberReference member = instruction.Operand as MemberReference;
                group |= Equals(instruction.Operand, "WPN_Guns");
                child |= member != null && member.Name == "get_SoundChild";
                MethodReference called = instruction.Operand as MethodReference;
                if (called == null || called.DeclaringType.Name != "AkSoundEngine") continue;
                if (called.Name == "SetSwitch") { switchIndex = index; switchCalls++; }
                if (called.Name == "PostEvent" && eventCall < 0) eventCall = index;
            }
            Check(group && child && switchCalls == 1 && switchIndex < eventCall,
                "bank-switch-before-event-" + name);
        }
    }
}
