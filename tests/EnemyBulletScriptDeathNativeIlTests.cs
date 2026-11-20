using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class EnemyBulletScriptDeathNativeIlTests
{
    private static int checks;
    private static void Check(bool passed, string description)
    {
        checks++;
        if (!passed) throw new InvalidOperationException(description);
        Console.WriteLine("NATIVE-IL " + description);
    }
    private static bool Calls(Instruction instruction, string type, string name)
    {
        MethodReference method = instruction.Operand as MethodReference;
        return method != null && method.DeclaringType.Name == type && method.Name == name;
    }
    private static bool Field(Instruction instruction, string name)
    {
        FieldReference field = instruction.Operand as FieldReference;
        return field != null && field.Name == name;
    }
    public static int Main(string[] args)
    {
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(args[0]))
        {
            TypeDefinition health = assembly.MainModule.Types.Single(type => type.Name == "HealthHaver");
            var death = health.Methods.Single(method => method.Name == "Die").Body.Instructions.ToList();
            int selectedOverride = death.FindIndex(instruction => Field(instruction, "overrideDeathAnimBulletScript"));
            int play = death.FindIndex(selectedOverride, instruction => Calls(instruction, "AIAnimator", "PlayUntilCancelled"));
            int current = death.FindIndex(play, instruction => Calls(instruction, "tk2dSpriteAnimator", "get_CurrentClip"));
            int completedCallback = death.FindIndex(current, instruction => instruction.Operand is MethodReference
                && ((MethodReference)instruction.Operand).Name == "DeathAnimationComplete");
            Check(death.Any(instruction => Field(instruction, "spawnBulletScript"))
                && death.Any(instruction => Field(instruction, "chanceToSpawnBulletScript"))
                && death.Any(instruction => Calls(instruction, "Random", "get_value")), "native Die owns bullet-script random choice");
            Check(selectedOverride >= 0 && play > selectedOverride && current > play && completedCallback > current,
                "native override plays through AIAnimator and retains actual root clip before completion subscription");
            Check(death.Take(selectedOverride).Any(instruction => Field(instruction, "noCorpseWhenBulletScriptDeath")),
                "native selected bullet-script policy precedes death animation resolution");

            TypeDefinition animator = assembly.MainModule.Types.Single(type => type.Name == "tk2dSpriteAnimator");
            var update = animator.Methods.Single(method => method.Name == "UpdateAnimation").Body.Instructions.ToList();
            int completed = update.FindIndex(instruction => Calls(instruction, "tk2dSpriteAnimator", "OnAnimationCompleted"));
            int stateStore = update.FindLastIndex(completed, instruction => instruction.OpCode.Code == Code.Stfld && Field(instruction, "state"));
            Check(completed >= 0 && stateStore >= 0 && update.Skip(Math.Max(0, stateStore - 4)).Take(4)
                .Any(instruction => instruction.OpCode.Code == Code.And), "Once completion clears Playing before completion callback");
            Check(!update.Any(instruction => instruction.OpCode.Code == Code.Stfld && Field(instruction, "currentClip")),
                "native UpdateAnimation retains currentClip on completion");
            var callback = animator.Methods.Single(method => method.Name == "OnAnimationCompleted").Body.Instructions;
            Check(callback.Any(instruction => Field(instruction, "currentClip"))
                && !callback.Any(instruction => instruction.OpCode.Code == Code.Stfld && Field(instruction, "currentClip")),
                "completion callback receives retained currentClip");
            var finalize = health.Methods.Single(method => method.Name == "FinalizeDeath").Body.Instructions;
            Check(finalize.Any(instruction => Field(instruction, "OnDeath"))
                && finalize.Any(instruction => Calls(instruction, "Object", "Destroy"))
                && !finalize.Any(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).DeclaringType.Name == "tk2dSpriteAnimator"),
                "FinalizeDeath dispatches OnDeath and requests destruction without changing animator");

            TypeDefinition aiAnimator = assembly.MainModule.Types.Single(type => type.Name == "AIAnimator");
            var entry = aiAnimator.Methods.Single(method => method.Name == "PlayUntilCancelled").Body.Instructions;
            Check(entry.Any(instruction => Calls(instruction, "AIAnimator", "HasDirectionalAnimation"))
                && entry.Any(instruction => Calls(instruction, "AIAnimator", "GetDirectionalAnimation")),
                "AIAnimator override resolves authored directional binding");
        }
        Console.WriteLine("BULLET-SCRIPT-NATIVE-IL checks=" + checks + " nativeExecution=false");
        return 0;
    }
}
