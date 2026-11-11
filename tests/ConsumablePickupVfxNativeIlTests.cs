using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class ConsumablePickupVfxNativeIlTests
{
    private static int checks, failures;
    private static void Check(bool passed, string label)
    { checks++; if (!passed) failures++; Console.WriteLine((passed ? "PASS " : "FAIL ") + label); }
    public static int Main(string[] args)
    {
        int unexpected = 0;
        try
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
            using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(args[1]))
            {
                TypeDefinition actor = native.MainModule.Types.Single(type => type.FullName == "GameActor");
                MethodDefinition effect = actor.Methods.Single(method => method.Name == "PlayEffectOnActor"
                    && method.Parameters.Count == 5);
                Check(effect.ReturnType.FullName == "UnityEngine.GameObject" && effect.Parameters[0].ParameterType.FullName
                    == "UnityEngine.GameObject" && effect.Parameters[1].ParameterType.FullName == "UnityEngine.Vector3"
                    && effect.Parameters.Skip(2).All(parameter => parameter.ParameterType.FullName == "System.Boolean"),
                    "native-five-parameter-effect-signature");
                Check((bool)effect.Parameters[2].Constant && !(bool)effect.Parameters[3].Constant
                    && !(bool)effect.Parameters[4].Constant, "native-attached-defaults");
                foreach (string name in new[] { "HealthPickup", "AmmoPickup" })
                {
                    MethodDefinition pickup = native.MainModule.Types.Single(type => type.FullName == name)
                        .Methods.Single(method => method.Name == "Pickup" && method.Parameters.Count == 1);
                    int calls = pickup.Body.Instructions.Count(instruction => {
                        MethodReference method = instruction.Operand as MethodReference;
                        return method != null && method.FullName == effect.FullName
                            && (instruction.OpCode.Code == Code.Call || instruction.OpCode.Code == Code.Callvirt);
                    });
                    Check(calls == (name == "HealthPickup" ? 5 : 1), "native-original-call-sites-" + name);
                }
                TypeDefinition plugin = candidate.MainModule.Types.Single(type => type.FullName == "EtgMultiplayer.EtgMultiplayerPlugin");
                MethodDefinition wrapper = plugin.Methods.Single(method => method.Name == "PlayConsumablePickupVfx");
                Check(wrapper.IsStatic && wrapper.Parameters.Count == 7
                    && wrapper.Parameters[0].ParameterType.FullName == "GameActor"
                    && wrapper.Parameters[6].ParameterType.FullName == "PickupObject"
                    && wrapper.ReturnType.FullName == "UnityEngine.GameObject", "candidate-receiver-five-args-plus-pickup");
                Check(wrapper.Body.Instructions.Count(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).FullName == effect.FullName) == 1,
                    "candidate-original-call-once");
                MethodDefinition killer = native.MainModule.Types.Single(type => type.FullName == "SpriteAnimatorKiller")
                    .Methods.Single(method => method.Name == "FinishDeath");
                Check(killer.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "Despawn"
                    && ((MethodReference)instruction.Operand).DeclaringType.FullName == "SpawnManager"),
                    "native-killer-uses-despawn-not-executed");
                string mod = File.ReadAllText(Path.Combine(args[2], "EtgMultiplayerMod.cs"));
                int clearStart = mod.IndexOf("private void ClearEnemies()", StringComparison.Ordinal);
                int clearEnd = mod.IndexOf("private readonly Dictionary<int, float> peerFloorMismatchSince", clearStart, StringComparison.Ordinal);
                Check(clearStart >= 0 && clearEnd > clearStart
                    && mod.Substring(clearStart, clearEnd - clearStart).Contains("hasConsumablePickupVfxSeen = false;"),
                    "source-static-clear-receiver-not-runtime");
                Check(mod.Contains("InstallConsumablePickupVfxHooks(h);")
                    && mod.Contains("return ConsumablePickupVfxWire.Valid(data, ProtocolRevision);")
                    && mod.Contains("if (IsClient) HandleConsumablePickupVfx(data);"), "source-static-install-shape-downlink");
                string world = File.ReadAllText(Path.Combine(args[2], "EtgMultiplayerWorld.cs"));
                Check(world.Contains("|| type == ConsumablePickupVfxWire.Message")
                    && world.Contains("HandleConsumablePickupVfxUplink(packet, connection);"), "source-static-world-uplink");
            }
        }
        catch (Exception error) { unexpected++; Console.WriteLine("UNEXPECTED " + error); }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " unexpected=" + unexpected
            + " nativeUnityExecution=false cecilReadOnly=true");
        return failures == 0 && unexpected == 0 ? 0 : 1;
    }
}
