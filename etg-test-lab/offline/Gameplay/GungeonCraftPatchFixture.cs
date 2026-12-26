using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

public static partial class Entry
{
    public static int Main(string[] args)
    {
        try
        {
#if HARMONY_X
            var libraries = new Dictionary<string, Assembly>();
            foreach (var reference in new Dictionary<string, string> {
                { "Mono.Cecil", "0.10.4.0" }, { "MonoMod.Utils", "22.1.29.1" },
                { "MonoMod.RuntimeDetour", "22.1.29.1" }, { "0Harmony", "2.9.0.0" } })
            {
                string path = Path.Combine(args[0], reference.Key + ".dll");
                AssemblyName identity = AssemblyName.GetAssemblyName(path);
                if (identity.Name != reference.Key || identity.Version.ToString() != reference.Value)
                    throw new InvalidOperationException("Unexpected framework reference: " + identity);
                libraries.Add(identity.Name, Assembly.LoadFrom(path));
            }
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request)
            {
                Assembly library;
                return libraries.TryGetValue(new AssemblyName(request.Name).Name, out library) ? library : null;
            };
            Console.WriteLine("HarmonyX + MonoMod: both registration orders");
#else
            Console.WriteLine("Managed CLR: production transpiler + emitted delegate; HarmonyX registration requires -CoreDir");
#endif
            return RunFixture();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}

#if !HARMONY_X
namespace HarmonyLib
{
    public enum ExceptionBlockType { BeginExceptionBlock, BeginFinallyBlock, BeginCatchBlock, EndExceptionBlock }

    public struct ExceptionBlock
    {
        public readonly ExceptionBlockType blockType;
        public readonly Type catchType;
        public ExceptionBlock(ExceptionBlockType kind, Type exception = null)
        {
            blockType = kind;
            catchType = exception;
        }
    }

    public sealed class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public readonly List<Label> labels = new List<Label>();
        public readonly List<ExceptionBlock> blocks = new List<ExceptionBlock>();

        public CodeInstruction(OpCode operation, object argument = null)
        {
            opcode = operation;
            operand = argument;
        }

        public CodeInstruction(CodeInstruction original) : this(original.opcode, original.operand)
        {
            labels.AddRange(original.labels);
            blocks.AddRange(original.blocks);
        }

        public bool Calls(MethodInfo method)
        {
            return (opcode == OpCodes.Call || opcode == OpCodes.Callvirt) && Equals(operand, method);
        }

        public bool IsLdarg(int? index)
        {
            if (opcode == OpCodes.Ldarg || opcode == OpCodes.Ldarg_S)
                return !index.HasValue || Convert.ToInt32(operand) == index;
            return opcode.Value >= OpCodes.Ldarg_0.Value && opcode.Value <= OpCodes.Ldarg_3.Value
                && (!index.HasValue || opcode.Value - OpCodes.Ldarg_0.Value == index);
        }

        public bool IsLdloc(int? index)
        {
            if (opcode == OpCodes.Ldloc || opcode == OpCodes.Ldloc_S)
                return !index.HasValue || (operand is LocalBuilder ? ((LocalBuilder)operand).LocalIndex : Convert.ToInt32(operand)) == index;
            return opcode.Value >= OpCodes.Ldloc_0.Value && opcode.Value <= OpCodes.Ldloc_3.Value
                && (!index.HasValue || opcode.Value - OpCodes.Ldloc_0.Value == index);
        }
    }

    static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] arguments = null)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            return arguments == null ? type.GetMethod(name, flags) : type.GetMethod(name, flags, null, arguments, null);
        }

        public static FieldInfo Field(Type type, string name) { return type.GetField(name); }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name).GetGetMethod(); }
    }

    static class GungeonCraftPatchBody
    {
        public static DynamicMethod Apply(MethodInfo target, Func<List<CodeInstruction>, ILGenerator, IEnumerable<CodeInstruction>> patch)
        {
            var parameters = target.GetParameters().Select(parameter => parameter.ParameterType).ToList();
            if (!target.IsStatic) parameters.Insert(0, target.DeclaringType);
            var method = new DynamicMethod(target.Name, target.ReturnType, parameters.ToArray(), target.Module, true);
            var generator = method.GetILGenerator();
            MethodBody body = target.GetMethodBody();
            foreach (var local in body.LocalVariables) generator.DeclareLocal(local.LocalType);
            var opcodes = typeof(OpCodes).GetFields().Select(field => (OpCode)field.GetValue(null)).ToDictionary(op => op.Value);
            var instructions = new List<CodeInstruction>();
            var offsets = new Dictionary<long, CodeInstruction>();
            var branches = new Dictionary<long, Label>();
            using (var reader = new BinaryReader(new MemoryStream(body.GetILAsByteArray())))
            {
                while (reader.BaseStream.Position < reader.BaseStream.Length)
                {
                    long offset = reader.BaseStream.Position;
                    short value = reader.ReadByte();
                    if (value == 0xfe) value = (short)(0xfe00 | reader.ReadByte());
                    var instruction = new CodeInstruction(opcodes[value]);
                    switch (instruction.opcode.OperandType)
                    {
                        case OperandType.InlineNone: break;
                        case OperandType.InlineString: instruction.operand = target.Module.ResolveString(reader.ReadInt32()); break;
                        case OperandType.InlineField: instruction.operand = target.Module.ResolveField(reader.ReadInt32()); break;
                        case OperandType.InlineMethod: instruction.operand = target.Module.ResolveMethod(reader.ReadInt32()); break;
                        case OperandType.ShortInlineR: instruction.operand = reader.ReadSingle(); break;
                        case OperandType.ShortInlineVar: instruction.operand = reader.ReadByte(); break;
                        case OperandType.InlineBrTarget:
                        case OperandType.ShortInlineBrTarget:
                            int delta = instruction.opcode.OperandType == OperandType.InlineBrTarget ? reader.ReadInt32() : reader.ReadSByte();
                            long destination = reader.BaseStream.Position + delta;
                            if (!branches.ContainsKey(destination)) branches.Add(destination, generator.DefineLabel());
                            instruction.operand = branches[destination];
                            break;
                        default: throw new NotSupportedException(instruction.opcode.Name);
                    }
                    instructions.Add(instruction);
                    offsets.Add(offset, instruction);
                }
            }
            foreach (var branch in branches) offsets[branch.Key].labels.Add(branch.Value);
            foreach (var instruction in patch(instructions, generator))
            {
                foreach (var label in instruction.labels) generator.MarkLabel(label);
                OpCode opcode = instruction.opcode;
                object operand = instruction.operand;
                if (operand == null) generator.Emit(opcode);
                else if (operand is MethodInfo) generator.Emit(opcode, (MethodInfo)operand);
                else if (operand is FieldInfo) generator.Emit(opcode, (FieldInfo)operand);
                else if (operand is LocalBuilder) generator.Emit(opcode, (LocalBuilder)operand);
                else if (operand is Label) generator.Emit(opcode, (Label)operand);
                else if (operand is string) generator.Emit(opcode, (string)operand);
                else if (operand is byte) generator.Emit(opcode, (byte)operand);
                else if (operand is float) generator.Emit(opcode, (float)operand);
                else throw new NotSupportedException(opcode.Name);
            }
            return method;
        }
    }
}
#endif
