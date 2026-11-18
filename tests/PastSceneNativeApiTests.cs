using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

public static class PastSceneNativeApiTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }
    public static int Main(string[] arguments)
    {
        try
        {
            using (AssemblyDefinition game = AssemblyDefinition.ReadAssembly(arguments[0]))
            {
                string[] deaths = { "LichDeathController", "MegalichDeathController", "InfinilichDeathController",
                    "BossFinalRogueDeathController", "BossFinalMarineDeathController", "BossFinalRobotDeathController", "AgunimDeathController" };
                foreach (string name in deaths) Check(game.MainModule.Types.Single(type => type.Name == name)
                    .Methods.Any(method => method.Name == "OnBossDeath" && method.Parameters.Count == 1), name + " native death hook");
                string[] controllers = { "PilotPastController", "PastLabMarineController", "RobotPastController", "BulletPastRoomController" };
                foreach (string name in controllers) Check(game.MainModule.Types.Single(type => type.Name == name)
                    .Methods.Any(method => method.Name == "Start"), name + " scene start");
                foreach (string name in controllers.Take(3)) Check(game.MainModule.Types.Single(type => type.Name == name)
                    .Methods.Any(method => method.Name == "OnBossKilled"), name + " ending hook");
                Check(game.MainModule.Types.Single(type => type.Name == "BulletPastRoomController").Methods
                    .Any(method => method.Name == "TriggerAgumimFloorBreak"), "floor break native hook");
                Check(game.MainModule.Types.Single(type => type.Name == "GameActor").Methods
                    .Any(method => method.Name == "PlayEffectOnActor" && method.Parameters.Count == 5), "HellDrag effect hook");
                Check(game.MainModule.Types.Single(type => type.Name == "SpawnManager").Methods
                    .Any(method => method.Name == "SpawnVFX" && method.Parameters.Count == 4), "death effects hook");
                TypeDefinition spawnManager = game.MainModule.Types.Single(type => type.Name == "SpawnManager");
                MethodDefinition three = spawnManager.Methods.Single(method => method.Name == "SpawnVFX"
                    && method.Parameters.Count == 3 && method.Parameters[0].ParameterType.Name == "GameObject"
                    && method.Parameters[1].ParameterType.Name == "Vector3" && method.Parameters[2].ParameterType.Name == "Quaternion");
                Check(three.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "Spawn"), "three-param overload calls Spawn directly");
                Check(!three.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "SpawnVFX"), "three-param overload does not delegate to four-param hook");
                foreach (string name in new[] { "BossFinalRogueDeathController", "BossFinalMarineDeathController" })
                {
                    TypeDefinition controller = game.MainModule.Types.Single(type => type.Name == name);
                    int calls = controller.NestedTypes.SelectMany(type => type.Methods).Where(method => method.HasBody)
                        .SelectMany(method => method.Body.Instructions).Count(instruction => instruction.Operand is MethodReference
                            && ((MethodReference)instruction.Operand).DeclaringType.Name == "SpawnManager"
                            && ((MethodReference)instruction.Operand).Name == "SpawnVFX"
                            && ((MethodReference)instruction.Operand).Parameters.Count == 3);
                    Check(calls == (name == "BossFinalRogueDeathController" ? 3 : 2), name + " actual death iterator three-param sites");
                }
                Check(game.MainModule.Types.Single(type => type.Name == "SpawnManager").Methods
                    .Any(method => method.Name == "SpawnDebris" && method.Parameters.Count == 3), "native shell casings hook");
                foreach (string name in new[] { "m_shouldDesat", "m_desatRadius", "m_distortIntensity", "m_distortRadius", "m_edgeRadius" })
                    Check(game.MainModule.Types.Single(type => type.Name == "ClockhairController").Fields.Any(field => field.Name == name), "Clockhair field " + name);
                Check(game.MainModule.Types.Single(type => type.Name == "RobotPastController").Fields
                    .Any(field => field.Name == "m_extantRobots"), "host background robots");
                Check(game.MainModule.Types.Single(type => type.Name == "DimensionFogController").Fields
                    .Any(field => field.Name == "m_state"), "actual portal state");
                Check(game.MainModule.Types.Single(type => type.Name == "Pixelator").Fields
                    .Any(field => field.Name == "m_gammaAdjustment"), "robot gamma effect");
                Check(game.MainModule.Types.Single(type => type.Name == "PlayerController").Methods
                    .Any(method => method.Name == "DoSpinfallSpawn" && method.Parameters.Count == 1), "network local spinfall display");
            }
            Console.WriteLine("PastSceneNativeApiTests PASS " + checks + " nativeExecution=false");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine("PastSceneNativeApiTests FAIL " + checks + ": " + error.Message); return 1; }
    }
}
