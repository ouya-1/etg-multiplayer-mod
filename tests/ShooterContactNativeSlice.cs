using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using OpCode = System.Reflection.Emit.OpCode;
using OpCodes = System.Reflection.Emit.OpCodes;

// Read the installed method, not a hand-written collision driver. Execute only through the
// first damage result: the game types/methods used by that prefix are observable CLR doubles.
internal static class ShooterContactNativeSlice
{
    private static Type BoundaryType(TypeReference native)
    {
        return typeof(Projectile).Assembly.GetType(native.FullName.Replace('/', '+'))
            ?? typeof(object).Assembly.GetType(native.FullName, true);
    }

    internal static Action<Projectile, CollisionData> Compile(string gameAssembly,
        Func<IEnumerable<CodeInstruction>, IEnumerable<CodeInstruction>> transpile)
    {
        using (var module = ModuleDefinition.ReadModule(gameAssembly))
        {
            var method = module.GetType("Projectile").Methods.Single(m => m.Name == "OnRigidbodyCollision"
                && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "CollisionData");
            var body = method.Body.Instructions;
            var damage = body.Single(i => i.OpCode.Code == Code.Callvirt && i.Operand is MethodReference m
                && m.DeclaringType.FullName == "Projectile" && m.Name == "HandleDamage");
            var dm = new DynamicMethod("InstalledCollisionPrefix", typeof(void),
                new[] { typeof(Projectile), typeof(CollisionData) }, typeof(ShooterContactNativeSlice), true);
            var il = dm.GetILGenerator();
            var locals = method.Body.Variables.Take(4).Select(v => il.DeclareLocal(BoundaryType(v.VariableType))).ToArray();
            var opcodes = typeof(OpCodes).GetFields().Where(f => f.FieldType == typeof(OpCode))
                .Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Name);
            var labels = new Dictionary<Instruction, Label>();
            var input = new List<CodeInstruction>();
            foreach (var inst in body)
            {
                object operand = inst.Operand;
                if (operand is Instruction branch) operand = labels[branch] = il.DefineLabel();
                else if (operand is VariableDefinition local) operand = locals[local.Index];
                else if (operand is FieldReference field) operand = BoundaryType(field.DeclaringType).GetField(field.Name);
                else if (operand is MethodReference call)
                {
                    var m = BoundaryType(call.DeclaringType).GetMethod(call.Name,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (inst == damage && !m.GetParameters().Select(p => p.ParameterType.FullName)
                        .SequenceEqual(call.Parameters.Select(p => p.ParameterType.FullName.Replace('/', '+'))))
                        throw new InvalidOperationException("Installed HandleDamage signature differs from fixture");
                    operand = call is GenericInstanceMethod g ? m.MakeGenericMethod(BoundaryType(g.GenericArguments.Single())) : m;
                }
                var mapped = new CodeInstruction(opcodes[inst.OpCode.Name], operand);
                if (labels.TryGetValue(inst, out var label)) mapped.labels.Add(label);
                input.Add(mapped);
                if (inst == damage) break;
            }
            foreach (var i in transpile(input))
            {
                foreach (var label in i.labels) il.MarkLabel(label);
                if (i.operand is MethodInfo m) il.Emit(i.opcode, m);
                else if (i.operand is FieldInfo f) il.Emit(i.opcode, f);
                else if (i.operand is LocalBuilder local) il.Emit(i.opcode, local);
                else if (i.operand is Label branch) il.Emit(i.opcode, branch);
                else il.Emit(i.opcode);
            }
            il.Emit(OpCodes.Pop); // End at HandleDamage's result, without running the collision tail.
            il.Emit(OpCodes.Ret);
            return (Action<Projectile, CollisionData>)dm.CreateDelegate(typeof(Action<Projectile, CollisionData>));
        }
    }
}
