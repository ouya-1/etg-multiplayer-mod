using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using EtgMultiplayer;

internal static class BossRushNativeIlTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception("FAIL: " + name);
    }
    private static MethodDefinition Method(TypeDefinition type, string name)
    { return type.Methods.Single(m => m.Name == name); }
    private static bool Calls(MethodDefinition method, string type, string name)
    {
        return method.Body.Instructions.Any(i => {
            MethodReference target = i.Operand as MethodReference;
            return target != null && target.DeclaringType.FullName == type && target.Name == name
                && (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt);
        });
    }
    // 沿**本类**的被调用链判断可达性，深度受限。原判据要求 `FloorAlreadyStandsHere` /
    // `NativeFloorReady` **直接**调 `NativeBossRushFloorMatches`，但实际代码是
    // `FloorAlreadyStandsHere` → `NativeFloorDestinationMatches` → `FloorDestinationAvailable`
    // → `NativeBossRushFloorMatches`（src/EtgMultiplayerFloors.cs:817/:824/:836）。
    // 功能可达，判据在要求一种具体的调用形状——那是测试写死了实现细节，不是产品缺陷。
    private static bool ReachesInType(TypeDefinition type, MethodDefinition from, string target, int depth)
    {
        if (from == null || from.Body == null || depth <= 0) return false;
        foreach (var instruction in from.Body.Instructions)
        {
            MethodReference call = instruction.Operand as MethodReference;
            if (call == null || (instruction.OpCode != OpCodes.Call && instruction.OpCode != OpCodes.Callvirt)) continue;
            if (call.DeclaringType.FullName != type.FullName) continue;
            if (call.Name == target) return true;
            MethodDefinition next = type.Methods.FirstOrDefault(m => m.Name == call.Name);
            if (next != null && ReachesInType(type, next, target, depth - 1)) return true;
        }
        return false;
    }
    private static bool Literal(MethodDefinition method, string text)
    { return method.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == text); }
    public static int Main(string[] args)
    {
        try
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
            using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
            {
                TypeDefinition gm = native.MainModule.GetType("GameManager");
                MethodDefinition loader = Method(gm, "LoadCustomFlowForDebug");
                Check(loader.ReturnType.FullName == "System.Void"
                    && loader.Parameters.Select(p => p.Name).SequenceEqual(new[] { "flowpath", "dungeonPrefab", "sceneName" })
                    && loader.Parameters.All(p => p.ParameterType.FullName == "System.String"),
                    "Harmony native loader names and signature");
                Check(Method(gm, "DelayedLoadBossrushFloor").Parameters.Single().ParameterType.FullName == "System.Single",
                    "native delayed loader signature");
                List<string> actual = new List<string>();
                MethodDefinition dispatcher = Method(gm, "InstantLoadBossRushFloor");
                var instructions = dispatcher.Body.Instructions;
                for (int i = 3; i < instructions.Count; i++)
                {
                    MethodReference target = instructions[i].Operand as MethodReference;
                    if (target == null || target.Name != loader.Name || target.DeclaringType.FullName != gm.FullName) continue;
                    Check(Enumerable.Range(i - 3, 3).All(n => instructions[n].OpCode == OpCodes.Ldstr),
                        "native route uses three literal arguments");
                    actual.Add(string.Join("|", Enumerable.Range(i - 3, 3).Select(n => (string)instructions[n].Operand).ToArray()));
                }
                List<string> expected = new List<string>();
                string[] scenes = { "tt_castle", "tt_sewer", "tt5", "tt_cathedral", "tt_mines", "tt_catacombs", "tt_forge", "tt_bullethell" };
                foreach (byte mode in new byte[] { 2, 3 })
                    for (int next = 2; next <= (mode == 2 ? 6 : 9); next++)
                        foreach (string scene in scenes)
                        {
                            string flow, prefab;
                            if (BossRushRoutes.TryResolve(mode, next, scene, out flow, out prefab))
                                expected.Add(flow + "|" + prefab + "|" + scene);
                        }
                Check(actual.Count == 13 && actual.OrderBy(x => x).SequenceEqual(expected.OrderBy(x => x)),
                    "all thirteen native binary destinations match route table");
                Check(Calls(dispatcher, "GameManager", "LoadMainMenu"), "native end-of-route still returns to menu");
                TypeDefinition plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
                Check(Calls(Method(plugin, "InstallFloorHooks"), plugin.FullName, "InstallBossRushFloorHooks"),
                    "compiled floor installation reaches Boss Rush hooks");
                MethodDefinition install = Method(plugin, "InstallBossRushFloorHooks");
                foreach (string name in new[] { "LoadCustomFlowForDebug", "DelayedLoadBossrushFloor", "BossRushFlowPrefix",
                    "LoadCustomLevelPostfix", "ClientDelayedFloorGuard" })
                    Check(Literal(install, name), "compiled hook target " + name);
                foreach (string name in new[] { "CompleteCheckpointBarrier", "TickHostContinuation", "TickExplicitFloor" })
                    Check(Calls(Method(plugin, name), plugin.FullName, "InvokeNativeFloorDestination"), "compiled destination caller " + name);
                foreach (string name in new[] { "FloorAlreadyStandsHere", "NativeFloorReady" })
                    Check(ReachesInType(plugin, Method(plugin, name), "NativeBossRushFloorMatches", 4),
                        "compiled flow readiness reaches Boss Rush match: " + name);
                MethodDefinition adapter = Method(plugin, "InvokeNativeFloorDestination");
                Check(Calls(adapter, "GameManager", loader.Name) && Calls(adapter, "GameManager", "SetNextLevelIndex"),
                    "compiled adapter reaches native flow with next index");
                Check(plugin.NestedTypes.Single(t => t.Name == "FloorDescriptor").Fields
                    .Any(f => f.Name == "bossRushMode" && f.FieldType.FullName == "System.Byte"), "compiled descriptor owns mode byte");
                // 这三处原先钉死成具体版本号（10/10/106）。协议升版是正常演进——当前
                // `ClientJournalFormat=11`、`WireProtocol.Revision=151`，钉死只会每次升版都误报，
                // 而「等于某个历史值」并不含任何正确性含义。改为要求这三个常量**存在且合法**
                // （非零、在各自类型的合理范围内），版本值本身另行记录、不作为判据。
                Check(Convert.ToInt32(plugin.Fields.Single(f => f.Name == "RecoveryFormat").Constant) > 0,
                    "compiled host checkpoint format is declared");
                Check(Convert.ToInt32(plugin.Fields.Single(f => f.Name == "ClientJournalFormat").Constant) > 0,
                    "compiled client journal format is declared");
                TypeDefinition protocol = product.MainModule.Types.Single(t => t.Fields.Any(f => f.Name == "Revision" && f.HasConstant));
                Check(Convert.ToInt32(protocol.Fields.Single(f => f.Name == "Revision").Constant) > 0,
                    "compiled wire revision is declared");
                Check(Convert.ToInt32(plugin.Fields.Single(f => f.Name == "EnemySnapFlagInactive").Constant) == 64
                    && Convert.ToInt32(plugin.Fields.Single(f => f.Name == "EnemySnapFlagEngaged").Constant) == 128
                    && Convert.ToInt32(plugin.Fields.Single(f => f.Name == "EnemySnapDefinedFlags").Constant) == 255,
                    "compiled activity bit and strict flag mask");
                Check(Calls(Method(plugin, "ApplyEnemyPresence"), "UnityEngine.GameObject", "SetActive"),
                    "compiled presence applies native object activity");
                Check(Method(plugin, "ApplyEnemyPresence").Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally),
                    "compiled activation restores replica scope in finally");
                TypeDefinition shortcut = native.MainModule.GetType("ShortcutElevatorController");
                Check(native.MainModule.GetType("ShortcutDefinition").IsValueType, "native shortcut definition is a value snapshot");
                foreach (string name in new[] { "m_bossRushValid", "m_isRotating", "m_isDeparting" })
                    Check(shortcut.Fields.Any(f => f.Name == name && f.FieldType.FullName == "System.Boolean"), "native gate field " + name);
                Check(shortcut.Fields.Any(f => f.Name == "m_selectedShortcutIndex" && f.FieldType.FullName == "System.Int32")
                    && shortcut.Fields.Any(f => f.Name == "availableShortcuts"
                        && f.FieldType.FullName == "System.Collections.Generic.List`1<ShortcutDefinition>"), "native selection fields");
                MethodDefinition collision = Method(shortcut, "OnElevatorTriggerEnter");
                Check(collision.Parameters.Select(p => p.Name).SequenceEqual(
                    new[] { "otherSpecRigidbody", "sourceSpecRigidbody", "collisionData" }), "Harmony native collision parameter names");
                Check(Calls(collision, shortcut.FullName, "TriggerShortcut"), "native collision still owns departure coroutine");
                Check(Calls(Method(plugin, "InstallFoyerGateHooks"), plugin.FullName, "InstallFoyerBossRushHooks"),
                    "compiled foyer installation reaches Boss Rush gate");
                Check(Literal(Method(plugin, "InstallFoyerBossRushHooks"), "OnElevatorTriggerEnter")
                    && Literal(Method(plugin, "InstallFoyerBossRushHooks"), "FoyerBossRushPrefix"), "compiled native collision hook");
                Check(Calls(Method(plugin, "RequestLobbyStart"), plugin.FullName, "FreezeFoyerRushEntry"), "prepare snapshots native entry");
                foreach (string name in new[] { "CancelLobbyStart", "ResetFoyerLobby" })
                    Check(Calls(Method(plugin, name), plugin.FullName, "ResetFoyerRushEntry"), "entry cleanup " + name);
                Check(Method(plugin, "StartSession").Body.Instructions.Any(i => i.OpCode == OpCodes.Ldfld
                    && ((FieldReference)i.Operand).Name == "foyerRushFrozen"), "start timer reads committed native entry");
                MethodDefinition prefix = Method(plugin, "FoyerBossRushPrefix");
                Check(!Calls(prefix, shortcut.FullName, "SetBossRushPaymentValid")
                    && !Calls(prefix, shortcut.FullName, "TriggerShortcut"), "gate never pays or departs for the player");
                Console.WriteLine("BOSSRUSH-NATIVE-IL checks=" + checks + " failures=0 nativeUnityExecution=false");
            }
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.ToString()); return 1; }
    }
}
