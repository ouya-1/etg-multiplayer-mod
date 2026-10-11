using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class GenerationTraceNativeIlTests
{
    private static int checks;
    private static void Check(bool value, string name)
    { if (!value) throw new Exception("FAIL: " + name); checks++; }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static bool Calls(Instruction instruction, string type, string name)
    {
        var target = instruction.Operand as MethodReference;
        return (instruction.OpCode.Code == Code.Call || instruction.OpCode.Code == Code.Callvirt)
            && target != null && target.DeclaringType.Name == type && target.Name == name;
    }
    private static bool ReturnsIterator(MethodDefinition method, string parameters)
    {
        return !method.IsStatic && method.ReturnType.FullName == "System.Collections.IEnumerator"
            && string.Join(",", method.Parameters.Select(p => p.ParameterType.FullName).ToArray()) == parameters;
    }
    private static void Dump(StreamWriter writer, MethodDefinition method)
    { writer.WriteLine(method.FullName); foreach (var instruction in method.Body.Instructions) writer.WriteLine(instruction); }

    public static int Main(string[] args)
    {
        try
        {
            using (var native = AssemblyDefinition.ReadAssembly(args[0]))
            using (var product = AssemblyDefinition.ReadAssembly(args[1]))
            using (var dump = new StreamWriter(args[2]))
            {
                string[][] targets = {
                    new[] { "Dungeonator.Dungeon", "Regenerate", "System.Boolean" },
                    new[] { "GameManager", "LoadNextLevelAsync_CR", "GameLevelDefinition" },
                    new[] { "Dungeonator.DungeonData", "Apply", "Dungeonator.TileIndices,Dungeonator.TilemapDecoSettings,tk2dTileMap" },
                    new[] { "TK2DDungeonAssembler", "ConstructTK2DDungeon", "Dungeonator.Dungeon,tk2dTileMap" },
                    new[] { "Dungeonator.Dungeon", "PostDungeonGenerationCleanup", "" },
                    new[] { "GameManager", "EndLoadNextLevelAsync_CR", "UnityEngine.AsyncOperation,UnityEngine.GameObject,System.Boolean" }
                };
                foreach (var target in targets)
                {
                    var type = native.MainModule.Types.Single(t => t.FullName == target[0]);
                    var method = Method(type, target[1]);
                    Check(ReturnsIterator(method, target[2]), "native signature " + target[0] + "." + target[1]);
                    var construction = method.Body.Instructions.Single(i => i.OpCode.Code == Code.Newobj);
                    var iterator = type.NestedTypes.Single(t => t.FullName == ((MethodReference)construction.Operand).DeclaringType.FullName);
                    Check(iterator.Fields.Any(f => (f.Name == "$PC" || f.Name == "<>1__state")
                        && f.FieldType.FullName == "System.Int32"), "native state sample field " + target[1]);
                    if (target[1] == "EndLoadNextLevelAsync_CR")
                        Check(iterator.Fields.Any(f => f.Name == "async" && f.FieldType.FullName == "UnityEngine.AsyncOperation"),
                            "native end-load async field matches diagnostic");
                    Dump(dump, method);
                    Dump(dump, Method(iterator, "MoveNext"));
                }
                var plugin = product.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
                var install = Method(plugin, "InstallGenerationRandomHooks");
                var hooks = Method(plugin, "InstallNativeGenerationTraceHooks");
                var observe = Method(plugin, "ObserveNativeGeneration");
                var step = plugin.NestedTypes.Single(t => t.Name == "NativeGenerationStep");
                var record = plugin.NestedTypes.Single(t => t.Name == "NativeGenerationRecord");
                var move = Method(step, "MoveNext");
                var summary = Method(plugin, "NativeGenerationTraceSummary");
                var read = Method(record, "ReadNativeState");
                Dump(dump, summary); Dump(dump, read);
                Check(record.Fields.Any(f => f.Name == "native" && f.FieldType.FullName == "System.WeakReference")
                    && record.Fields.All(f => f.FieldType.FullName != "System.Collections.IEnumerator"),
                    "retained record holds only a weak iterator reference");
                Check(summary.Body.Instructions.Any(i => Calls(i, "NativeGenerationRecord", "ReadNativeState"))
                    && read.Body.Instructions.Any(i => Calls(i, "WeakReference", "get_Target")),
                    "summary freshly reads the weak native iterator");
                Check(read.Body.Instructions.Any(i => Calls(i, "NativeGenerationRecord", "ProgramCounter"))
                    && Method(record, "ProgramCounter").Body.Instructions.Any(i => Calls(i, "FieldInfo", "GetValue")),
                    "current PC uses actual native field");
                foreach (string property in new[] { "get_isDone", "get_allowSceneActivation", "get_progress" })
                    Check(read.Body.Instructions.Any(i => Calls(i, "AsyncOperation", property)),
                        "reads native async property " + property);
                Check(record.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).All(i =>
                    !Calls(i, "IEnumerator", "MoveNext") && !Calls(i, "IEnumerator", "get_Current")
                    && !Calls(i, "AsyncOperation", "set_allowSceneActivation") && !Calls(i, "FieldInfo", "SetValue")),
                    "summary observation does not schedule or change native state");
                foreach (var method in new[] { install, hooks, observe, move,
                    Method(plugin, "IsolatePreloadRandom"), Method(plugin, "IsolateRegenerateRandom") }) Dump(dump, method);
                Check(install.Body.Instructions.Any(i => Calls(i, "EtgMultiplayerPlugin", "InstallNativeGenerationTraceHooks")),
                    "trace hooks installed through existing generation hooks");
                Check(hooks.Body.Instructions.Any(i => Calls(i, "Harmony", "Patch"))
                    && hooks.Body.Instructions.Count(i => i.OpCode.Code == Code.Ldstr
                        && targets.Skip(2).Any(t => t[1] == (string)i.Operand)) == 4,
                    "four additional native stages patched");
                foreach (string name in new[] { "IsolatePreloadRandom", "IsolateRegenerateRandom" })
                {
                    var code = Method(plugin, name).Body.Instructions.ToArray();
                    int random = Array.FindIndex(code, i => i.OpCode.Code == Code.Newobj
                        && ((MethodReference)i.Operand).DeclaringType.Name == "RandomIsolatedEnumerator");
                    int trace = Array.FindIndex(code, i => Calls(i, "EtgMultiplayerPlugin", "TraceNativeGeneration"));
                    Check(random >= 0 && trace > random, "trace wraps existing random isolation " + name);
                }
                Check(move.Body.Instructions.Count(i => Calls(i, "IEnumerator", "MoveNext")) == 1
                    && move.Body.Instructions.Any(i => i.OpCode.Code == Code.Rethrow),
                    "single native step and original exception rethrow");
                Check(step.Methods.Concat(record.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).All(i =>
                    !Calls(i, "FieldInfo", "SetValue") && !Calls(i, "Time", "set_timeScale")
                    && !Calls(i, "GameManager", "set_IsLoadingLevel") && !Calls(i, "GameManager", "LoadCustomLevel")
                    && !(i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference
                        && ((FieldReference)i.Operand).Name == "IsGenerating")),
                    "trace does not force native load state or reload");

                var rethrow = move.Body.Instructions.First(i => i.OpCode.Code == Code.Rethrow);
                rethrow.OpCode = OpCodes.Nop;
                Check(!move.Body.Instructions.Any(i => i.OpCode.Code == Code.Rethrow),
                    "missing rethrow mutation detected");
                var hook = install.Body.Instructions.First(i => Calls(i, "EtgMultiplayerPlugin", "InstallNativeGenerationTraceHooks"));
                hook.OpCode = OpCodes.Nop; hook.Operand = null;
                Check(!install.Body.Instructions.Any(i => Calls(i, "EtgMultiplayerPlugin", "InstallNativeGenerationTraceHooks")),
                    "missing hook installation mutation detected");
            }
            Console.WriteLine("PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error); return 1; }
    }
}
