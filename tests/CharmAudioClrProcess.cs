using System;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

public static class CharmAudioClrProcess
{
    public static int Main(string[] args)
    {
        // Run the existing game Harmony on the Framework CLR, not inside PowerShell's CLR.
        // Cecil keeps the game assembly passive; only the fake-boundary candidate is loaded.
        try
        {
            using (ModuleDefinition module = ModuleDefinition.ReadModule(args[1]))
            {
                MethodDefinition method = module.GetType("GameActorCharmEffect").Methods
                    .Single(value => value.Name == "OnEffectApplied");
                var instructions = method.Body.Instructions;
                string[] opcodes = new string[instructions.Count];
                object[] operands = new object[instructions.Count];
                bool[] nativePosts = new bool[instructions.Count];
                for (int index = 0; index < instructions.Count; index++)
                {
                    var instruction = instructions[index];
                    MethodReference called = instruction.Operand as MethodReference;
                    opcodes[index] = instruction.OpCode.Name;
                    operands[index] = instruction.Operand;
                    nativePosts[index] = called != null && called.DeclaringType.FullName == "AkSoundEngine"
                        && called.Name == "PostEvent";
                }
                Assembly candidate = Assembly.Load(System.IO.File.ReadAllBytes(args[0]));
                MethodInfo entry = candidate.GetType("EtgMultiplayer.EtgMultiplayerPlugin")
                    .GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
                entry.Invoke(null, new object[] { opcodes, operands, nativePosts });
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
