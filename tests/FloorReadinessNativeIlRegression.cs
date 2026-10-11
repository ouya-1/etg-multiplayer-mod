using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using EtgMultiplayer;

// Metadata-only executable: never Assembly.Loads or invokes Unity/game code.
internal static class FloorReadinessNativeIlRegression
{
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++; Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        if (!value) throw new InvalidOperationException(name);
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
    private static bool Literal(MethodDefinition method, string value)
    { return method.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == value); }
    private static IEnumerable<TypeDefinition> Descendants(TypeDefinition type)
    {
        yield return type;
        foreach (TypeDefinition nested in type.NestedTypes)
            foreach (TypeDefinition child in Descendants(nested)) yield return child;
    }
    private static bool TutorialResetsCursor(MethodDefinition method)
    {
        var code = method.Body.Instructions;
        for (int i = 0; i < code.Count; i++)
        {
            if (code[i].OpCode != OpCodes.Ldstr || (string)code[i].Operand != "tt_tutorial") continue;
            for (int j = i + 1; j < Math.Min(code.Count - 2, i + 12); j++)
            {
                if (code[j].OpCode.FlowControl == FlowControl.Cond_Branch
                    && code[j + 1].OpCode == OpCodes.Ldc_I4_0
                    && code[j + 2].OpCode.Name.StartsWith("stloc", StringComparison.Ordinal)) return true;
            }
        }
        return false;
    }
    public static int Main(string[] args)
    {
        try
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
            using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
            {
                TypeDefinition gm = native.MainModule.GetType("GameManager");
                Check(gm.Fields.Any(f => f.Name == "nextLevelIndex" && f.IsPrivate && f.FieldType.FullName == "System.Int32"),
                    "native private cursor reflection contract exists");
                MethodDefinition custom = Method(gm,"LoadCustomLevel");
                Check(custom.Parameters.Count == 1 && custom.Parameters[0].Name == "custom"
                    && custom.Parameters[0].ParameterType.FullName == "System.String", "native custom Harmony signature");
                Check(TutorialResetsCursor(custom), "native binary tutorial branch stores zero cursor");
                Check(Calls(Method(gm,"LoadNextLevel"),"GameManager","LoadCustomLevel"), "native injected next route invokes custom dispatcher");
                MethodDefinition loadFlow = Method(gm,"LoadCustomFlowForDebug");
                Check(loadFlow.Parameters.Select(p => p.Name).SequenceEqual(new[] { "flowpath", "dungeonPrefab", "sceneName" })
                    && loadFlow.Parameters.All(p => p.ParameterType.FullName == "System.String"), "native boss flow Harmony argument contract");
                List<string> actual = new List<string>();
                MethodDefinition dispatcher = Method(gm,"InstantLoadBossRushFloor");
                var instructions = dispatcher.Body.Instructions;
                for (int i = 3; i < instructions.Count; i++)
                {
                    MethodReference call = instructions[i].Operand as MethodReference;
                    if (call == null || call.DeclaringType.FullName != "GameManager" || call.Name != loadFlow.Name) continue;
                    Check(Enumerable.Range(i - 3,3).All(n => instructions[n].OpCode == OpCodes.Ldstr), "native boss route literal triple");
                    actual.Add(string.Join("|", Enumerable.Range(i - 3,3).Select(n => (string)instructions[n].Operand).ToArray()));
                }
                List<string> expected = new List<string>();
                string[] scenes = { "tt_castle", "tt_sewer", "tt5", "tt_cathedral", "tt_mines", "tt_catacombs", "tt_forge", "tt_bullethell" };
                foreach (byte mode in new byte[] { 2, 3 })
                    for (int next = 2; next <= (mode == 2 ? 6 : 9); next++)
                        foreach (string scene in scenes)
                        {
                            string flow, prefab;
                            if (BossRushRoutes.TryResolve(mode,next,scene,out flow,out prefab)) expected.Add(flow + "|" + prefab + "|" + scene);
                        }
                Check(actual.Count == 13 && actual.OrderBy(x => x).SequenceEqual(expected.OrderBy(x => x)), "all thirteen boss routes match installed native binary");
                Check(Calls(dispatcher,"GameManager","LoadMainMenu"), "native boss ending remains menu exception");
                TypeDefinition ark = native.MainModule.GetType("ArkController");
                MethodDefinition[] arkMethods = Descendants(ark).SelectMany(t => t.Methods).Where(m => m.HasBody).ToArray();
                foreach (string past in new[] { "fs_convict", "fs_pilot", "fs_guide", "fs_soldier", "fs_robot", "fs_bullet", "fs_coop", "tt_bullethell" })
                    Check(arkMethods.Any(m => Literal(m,past)), "native Ark destination literal " + past);
                TypeDefinition plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
                string owner = plugin.FullName;
                Check(Calls(Method(plugin,"InstallFloorHooks"),owner,"InstallBossRushFloorHooks"), "compiled floor hook installation reaches boss adapter");
                foreach (string method in new[] { "NativeFloorReady", "FloorAlreadyStandsHere" })
                    Check(Calls(Method(plugin,method),owner,"NativeFloorDestinationMatches"), "compiled native destination gate " + method);
                MethodDefinition gate = Method(plugin,"NativeFloorDestinationMatches");
                Check(Calls(gate,owner,"NativeBossRushFloorMatches") && Calls(gate,owner,"FloorDestinationAvailable"), "compiled scene/index/native-flow gate composes validated routes");
                Instruction[] followedWrites = Method(plugin,"AcceptFloorDescriptor").Body.Instructions.Where(i =>
                    i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).DeclaringType.FullName == owner
                    && ((FieldReference)i.Operand).Name == "lastFollowedFloor").ToArray();
                Check(followedWrites.Length == 1 && followedWrites[0].Previous.OpCode == OpCodes.Ldc_I4_0,
                    "compiled descriptor invalidates the followed world instead of retaining checkpoint-era mutations");
                Check(Calls(Method(plugin,"TickExplicitFloor"),owner,"ExplicitFloorRecoveryReady"), "compiled ready sender cannot bypass native/layout gate");
                Check(Calls(Method(plugin,"TickLobbyLoadBarrier"),owner,"ExplicitFloorRecoveryReady"), "compiled client begin cannot bypass native/layout gate");
                foreach (string method in new[] { "ResetFloorDescriptors", "TickExplicitFloor" })
                    Check(Calls(Method(plugin,method),owner,"ReleaseNetworkRestartInput"), "compiled owned restart cleanup " + method);
                foreach (string method in new[] { "NativeFloorReady", "PeerLayoutAllowsBegin", "AcceptPeerLayoutHash" })
                    Check(Calls(Method(plugin,"HandleFloorReady"),owner,method), "compiled peer ready admission calls " + method);
                foreach (string method in new[] { "TickExplicitFloor", "TickHostContinuation", "CompleteCheckpointBarrier" })
                    Check(Calls(Method(plugin,method),owner,"InvokeNativeFloorDestination"), "compiled route adapter reachable from " + method);
                Check(Calls(Method(plugin,"InvokeNativeFloorDestination"),"GameManager","LoadCustomLevel")
                    && Calls(Method(plugin,"InvokeNativeFloorDestination"),"GameManager","LoadCustomFlowForDebug"), "compiled actual native ordinary and boss entry points");
                Check(Calls(Method(plugin,"LoadCustomLevelHook"),owner,"DescribeNativeDestination")
                    && Calls(Method(plugin,"LoadCustomLevelHook"),owner,"TryBeginHostCheckpoint"), "compiled host capture and checkpoint prerequisite gate");
                Check(Literal(Method(plugin,"DescribeNativeDestination"),"tt_tutorial"), "compiled tutorial route exception present");
                TypeDefinition protocol = product.MainModule.Types.Single(t => t.Fields.Any(f => f.Name == "Revision" && f.HasConstant));
                Check(Convert.ToInt32(protocol.Fields.Single(f => f.Name == "Revision").Constant) == int.Parse(args[2]), "compiled wire revision matches frozen source");
                bool integrated = Calls(Method(plugin,"RecoveryBaselineReady"),owner,"ExplicitFloorRecoveryReady");
                if (args.Length > 3 && args[3] == "require-recovery") Check(integrated, "compiled recovery provider consumes explicit native floor gate");
                Console.WriteLine("FLOOR-READINESS-NATIVE-IL checks=" + checks + " failures=0 protocol=" + args[2]
                    + " recoveryIntegration=" + integrated + " nativeUnityExecution=false metadataOnly=true");
            }
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL " + error); return 1; }
    }
}
