using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class LobbyChallengeLayoutTests
{
    private static object owner;
    private static string calls = "";

    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string file = new AssemblyName(request.Name).Name + ".dll";
            foreach (string dir in new[] { args[0], args[1] })
            {
                string path = Path.Combine(dir, file);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try
        {
            string target;
            Assembly mod = LoadOffline(args, out target);
            Run(mod, target);
        }
        catch (Exception error)
        {
            for (; error != null; error = error.InnerException)
                Console.Error.WriteLine(error.GetType().Name + ": " + error.Message);
            Environment.ExitCode = 1;
        }
    }

    // The plugin type initializer calls native Unity APIs outside this test.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Assembly LoadOffline(string[] args, out string target)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(args[0]);
        resolver.AddSearchDirectory(args[1]);
        using (var mod = AssemblyDefinition.ReadAssembly(args[2], new ReaderParameters { AssemblyResolver = resolver }))
        using (var buffer = new MemoryStream())
        {
            var plugin = mod.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            // The paired method names come from the production registration.
            // The offline difficulty contract checks the patch kind and order.
            var register = plugin.Methods.Single(m => m.Name == "RegisterDifficultyModesPatches");
            var names = register.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr)
                .Select(i => (string)i.Operand).ToArray();
            int postfix = Array.IndexOf(names, "LayoutLobbyChallengeChoices");
            if (postfix < 1) throw new Exception("Missing challenge registration");
            target = names[postfix - 1];

            var board = mod.MainModule.GetType("EtgMultiplayer.LobbyBoardPresentation");
            var init = plugin.Methods.Single(m => m.Name == ".cctor");
            init.Body = new Mono.Cecil.Cil.MethodBody(init);
            init.Body.GetILProcessor().Emit(OpCodes.Ret);
            var draw = board.Methods.Single(m => m.Name == "LayoutSteamBoard");
            draw.Body = new Mono.Cecil.Cil.MethodBody(draw);
            var il = draw.Body.GetILProcessor();
            il.Emit(OpCodes.Call, mod.MainModule.ImportReference(typeof(LobbyChallengeLayoutTests).GetMethod("DrawBoard")));
            il.Emit(OpCodes.Ret);
            var choices = plugin.Methods.Single(m => m.Name == "LayoutLobbyChallengeChoices");
            choices.Body = new Mono.Cecil.Cil.MethodBody(choices);
            il = choices.Body.GetILProcessor();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, mod.MainModule.ImportReference(typeof(LobbyChallengeLayoutTests).GetMethod("DrawChoices")));
            il.Emit(OpCodes.Ret);
            mod.Write(buffer);
            return Assembly.Load(buffer.ToArray());
        }
    }

    // Stop at the two Unity drawing boundaries. Exercise the compiled port,
    // plugin dispatch and HarmonyX postfix binding on the same plugin instance.
    public static void DrawBoard()
    {
        calls += "board ";
    }

    public static void DrawChoices(object instance)
    {
        if (!ReferenceEquals(instance, owner)) throw new Exception("Wrong challenge owner");
        calls += "choices ";
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(Assembly mod, string target)
    {
        Type plugin = mod.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        owner = FormatterServices.GetUninitializedObject(plugin);
        var panel = AccessTools.Field(plugin, "lobbyPanelState");
        panel.SetValue(owner, Activator.CreateInstance(panel.FieldType, true));
        var choices = AccessTools.DeclaredMethod(plugin, "LayoutLobbyChallengeChoices");
        var harmony = new Harmony("etgm.tests.lobby-choices");
        harmony.Patch(AccessTools.DeclaredMethod(plugin, target), postfix: new HarmonyMethod(choices));

        var port = AccessTools.Inner(plugin, "LobbyChromePort");
        var host = AccessTools.Constructor(port, new[] { plugin }).Invoke(new[] { owner });
        var layout = AccessTools.DeclaredMethod(port, "LayoutBoard");
        layout.Invoke(host, new object[] { null, 1280f, null, 1f });
        if (calls != "board choices ") throw new Exception("Challenge hook on " + target + ": " + calls);
        Console.WriteLine("PASS LobbyChromePort.LayoutBoard -> " + calls);
    }
}
