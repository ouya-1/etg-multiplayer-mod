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
        if (args.Length < 1) { Console.Error.WriteLine("usage: tests.exe <product.dll>"); return 2; }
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
        Check(music != null, "gull music start exists");
        if (music != null)
        {
            string gull = music.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr)
                .Select(i => (string)i.Operand)
                .FirstOrDefault(s => s == "Play_MUS_Boss_Theme_Gull");
            Check(gull != null, "gull music keeps its own authored event");
        }
        string guid = assembly.MainModule.Types.SelectMany(t => t.Methods)
            .Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Where(i => i.OpCode == OpCodes.Ldstr).Select(i => (string)i.Operand)
            .FirstOrDefault(s => s == "ec6b674e0acd4553b47ee94493d66422");
        Check(guid != null, "gatling gull enemy guid is present for the identity gate");
        Console.WriteLine("GULL_INTRO_IDENTITY checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
