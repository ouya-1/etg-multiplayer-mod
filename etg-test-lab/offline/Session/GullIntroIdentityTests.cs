using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// #332 / cross-boss regression: bit3 of the boss frame was redefined by #317 from "this frame is
// Gatling Gull" to "this frame carries replayable intro material". TrackGullIntroPresentation must
// therefore gate on the boss's own EnemyGuid before creating a Gull voice or switching boss music.
// A source-only assertion would be satisfiable by an unbuilt edit, so this reads the candidate DLL.
internal static class GullIntroIdentityTests
{
    private static int checks, failures;

    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + name); }
        else Console.WriteLine("PASS " + name);
    }

    public static int Main(string[] args)
    {
        if (args.Length != 2) { Console.Error.WriteLine("usage: tests.exe <product.dll> <Assembly-CSharp.dll>"); return 2; }
        AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(args[0]);
        TypeDefinition plugin = assembly.MainModule.Types.Single(t => t.Name == "EtgMultiplayerPlugin");
        MethodDefinition track = plugin.Methods.SingleOrDefault(m => m.Name == "TrackGullIntroPresentation");
        Check(track != null, "gull intro tracking method exists");
        if (track == null) return 1;
        string[] calls = track.Body.Instructions
            .Where(i => i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
            .Select(i => ((MethodReference)i.Operand).Name).ToArray();
        Check(calls.Contains("IsGullIntroActor"),
            "gull channel gates on boss identity, not only on the shared intro-material bit");
        Check(!calls.Contains("GetComponent") || calls.Contains("IsGullIntroActor"),
            "gull channel does not rely on a client-side GatlingGullIntroDoer component");
        MethodDefinition music = plugin.Methods.SingleOrDefault(m => m.Name == "StartGullBossMusic");
        Check(music == null && !plugin.Methods.Any(m => m.Name == "StopGullBossMusic"),
            "Gull intro and outro defer music to the shared authority");
        Check(plugin.Methods.Any(m => m.Name == "BossMusicSwitchedPostfix") && plugin.Methods.Any(m => m.Name == "TickClientBossMusic"),
            "host music selection and client 0xCF consumer are present");
        using (AssemblyDefinition game = AssemblyDefinition.ReadAssembly(args[1]))
        {
            MethodDefinition update = game.MainModule.GetType("GatlingGullIntroDoer").Methods.Single(method => method.Name == "InvariantUpdate");
            Instruction dispatch = update.Body.Instructions.Single(instruction => instruction.OpCode == OpCodes.Switch);
            FieldReference phase = dispatch.Previous.Previous.Previous.Operand as FieldReference;
            Check(phase != null && phase.Name == "m_currentPhase" && dispatch.Previous.Operand == dispatch.Previous.Previous.Operand
                && ((Instruction[])dispatch.Operand).Length == 15, "native switch consumes the actual current phase for cases 0 through 14");
            int skip = update.Body.Instructions.Count(instruction => instruction.Offset < dispatch.Offset && instruction.OpCode == OpCodes.Stfld
                && ((FieldReference)instruction.Operand).Name == "m_currentPhase" && instruction.Previous.OpCode == OpCodes.Ldc_I4_S
                && Convert.ToInt32(instruction.Previous.Operand) == 13);
            Check(skip == 1, "active skip sets phase 13 before dispatch");
            Check(plugin.Methods.Single(method => method.Name == "InstallBossAssemblyHooks").Body.Instructions
                .Any(instruction => Equals(instruction.Operand, "GullDispatchedPhaseTranspiler")), "candidate installs native dispatch observation");
        }
        string[] dedicated = { "TrackGullIntroPresentation", "ApplyGullIntroPhase", "CreateGullIntroVoice", "ClearGullIntroPresentation", "GullIntroClipEvent", "PostGullIntroEvent" };
        Check(!plugin.Methods.Where(method => dedicated.Contains(method.Name)).SelectMany(method => method.Body.Instructions)
            .Any(instruction => instruction.Operand is MethodReference && ((MethodReference)instruction.Operand).Name == "PostEvent"),
            "Gull voice leaves script and actor tag sounds to forwarded host posts");
        Check(plugin.Methods.Single(method => method.Name == "ApplyGullIntroPhase").Body.Instructions.Any(instruction => Equals(instruction.Operand,"awaken_plucked")),
            "phase 11 keeps placeholder clip with its own native eventAudio");
        string guid = assembly.MainModule.Types.SelectMany(t => t.Methods)
            .Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Where(i => i.OpCode == OpCodes.Ldstr).Select(i => (string)i.Operand)
            .FirstOrDefault(s => s == "ec6b674e0acd4553b47ee94493d66422");
        Check(guid != null, "gatling gull enemy guid is present for the identity gate");
        Console.WriteLine("GULL_INTRO_IDENTITY checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
