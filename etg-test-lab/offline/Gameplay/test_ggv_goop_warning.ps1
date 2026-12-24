#requires -Version 7.0
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$compatPath = Join-Path $SourceRoot 'src/Runtime/EtgMultiplayerThirdPartyCompatibility.cs'
$modPath = Join-Path $SourceRoot 'src/Runtime/EtgMultiplayerMod.cs'
$index = New-TestInputIndex -SourceFiles $compatPath,$modPath
$methods = $index.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
} | ForEach-Object { $_.Identifier.ValueText }
if ($methods -ccontains 'Update') { throw 'Diagnostics added a per-frame Update entry point.' }
$awake = (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EtgMultiplayerPlugin.Awake').Node
$startup = $awake.Body.Statements | Where-Object { [string]$_.Expression.Expression -cin $methods }

$fixture = @"
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
$($index.Compilation.SyntaxTrees[0].ToString())
namespace BepInEx
{
    class PluginInfo { public object Instance; }
    namespace Bootstrap
    {
        static class Chainloader
        {
            public static readonly Dictionary<string, PluginInfo> Loaded = new Dictionary<string, PluginInfo>();
            public static int Reads;
            public static Dictionary<string, PluginInfo> PluginInfos { get { Reads++; return Loaded; } }
        }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const string Ggv = "pretzel.etg.ggv", Online = "gungeononline.multiplayer", OnlineCoop = "gungeononline";
        const string GoopWarning = "GGV Optimize Goop Updates is enabled; disable it on the host and every client for multiplayer. EtG Multiplayer does not change GGV configuration.";
        readonly List<string> warnings = new List<string>();
        EtgMultiplayerPlugin Log { get { return this; } }
        void LogWarning(string text) { warnings.Add(text); }
        IEnumerator pending;
        void Awake() { $($startup -join "`n") }
        void StartCoroutine(IEnumerator routine)
        {
            if (pending != null || !routine.MoveNext() || routine.Current != null)
                throw new Exception("Expected a single coroutine yielding one frame");
            pending = routine;
        }

        static BepInEx.PluginInfo Config(object value, bool isStatic = true, string field = "OPT_GOOP")
        {
            var name = new AssemblyName("GgvConfigFixture" + Guid.NewGuid().ToString("N"));
            var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
            var config = assembly.DefineDynamicModule(name.Name).DefineType("GGV.GGVConfig", TypeAttributes.Public);
            config.DefineField(field, value.GetType(), FieldAttributes.Public | (isStatic ? FieldAttributes.Static : 0));
            var instance = Activator.CreateInstance(config.CreateType());
            instance.GetType().GetField(field).SetValue(instance, value);
            return new BepInEx.PluginInfo { Instance = instance };
        }

        public static void Run()
        {
            var loaded = Chainloader.Loaded;
            var enabled = Config(true);
            var disabled = Config(false);
            var online = new BepInEx.PluginInfo { Instance = new object() };
            var failed = new List<string>();
            void Check(string label, Action nextFrame, int goop, int engine, Action beforeAwake = null)
            {
                loaded.Clear();
                Chainloader.Reads = 0;
                var plugin = new EtgMultiplayerPlugin();
                beforeAwake?.Invoke();
                plugin.Awake();
                int awakeReads = Chainloader.Reads;
                if (plugin.warnings.Count != 0) throw new Exception(label + ": premature warning");
                nextFrame();
                if (plugin.pending != null && plugin.pending.MoveNext()) throw new Exception(label + ": polling");
                int actualGoop = plugin.warnings.Count(text => text == GoopWarning);
                var engineWarnings = plugin.warnings.Where(text => text.Contains("Gungeon Online") && text.Contains("loaded")).ToList();
                int actualEngine = engineWarnings.Count;
                bool ok = actualGoop == goop && actualEngine == engine && plugin.warnings.Count == goop + engine
                    && new[] { Online, OnlineCoop }.All(id => engineWarnings.Count(text => text.Contains("(" + id + ")"))
                        == (loaded.TryGetValue(id, out var entry) && entry?.Instance != null ? 1 : 0))
                    && awakeReads == 0 && Chainloader.Reads == 1;
                Console.WriteLine((ok ? "PASS " : "FAIL ") + label + ": GGV=" + actualGoop + "/" + goop
                    + " online=" + actualEngine + "/" + engine + " reads(awake,total)=" + awakeReads + "," + Chainloader.Reads);
                if (!ok) failed.Add(label);
            }
            Check("late GGV", () => loaded[Ggv] = enabled, 1, 0);
            Check("late Gungeon Online", () => loaded[Online] = online, 0, 1);
            void LoadCoop() { loaded[OnlineCoop] = new BepInEx.PluginInfo { Instance = new object() }; }
            Check("early Online Co-Op", () => {}, 0, 1, LoadCoop);
            Check("late Online Co-Op", LoadCoop, 0, 1);
            void Both() { loaded[Ggv] = enabled; loaded[Online] = online; }
            Check("Co-Op before Online and GGV", Both, 1, 2, LoadCoop);
            Check("Co-Op after Online and GGV", LoadCoop, 1, 2, Both);
            Check("Co-Op removed before report", loaded.Clear, 0, 0, LoadCoop);
            Check("Co-Op missing instance", () => loaded[OnlineCoop] = new BepInEx.PluginInfo(), 0, 1, () => loaded[Online] = online);
            Check("Co-Op null entry", () => loaded[OnlineCoop] = null, 0, 0);
            Check("similar Co-Op identifiers", () => { loaded[OnlineCoop + ".extra"] = online;
                loaded[OnlineCoop.ToUpperInvariant()] = online; }, 0, 0);
            Check("both early", () => {}, 1, 1, Both);
            Check("both late", Both, 1, 1);
            Check("removed during startup", loaded.Clear, 0, 0, Both);
            Check("disabled GGV", () => { loaded[Ggv] = disabled; loaded[Online] = online; }, 0, 1);
            Check("wrong field type", () => { loaded[Ggv] = Config(1); loaded[Online] = online; }, 0, 1);
            Check("missing field", () => { loaded[Ggv] = Config(true, field: "OPT_GOOP_EXTRA"); loaded[Online] = online; }, 0, 1);
            Check("instance field", () => loaded[Ggv] = Config(true, false), 0, 0);
            Check("unrelated assembly", () => loaded[Ggv] = online, 0, 0);
            Check("no plugins", () => {}, 0, 0);
            Check("null entries", () => { loaded[Ggv] = null; loaded[Online] = null; }, 0, 0);
            Check("missing instances", () => { loaded[Ggv] = new BepInEx.PluginInfo(); loaded[Online] = new BepInEx.PluginInfo(); }, 0, 0);
            Check("near GUIDs", () => { loaded[Ggv + ".extra"] = enabled; loaded[Online + ".extra"] = online;
                loaded[Online.ToUpperInvariant()] = online; }, 0, 0);
            if (!true.Equals(enabled.Instance.GetType().GetField("OPT_GOOP").GetValue(null))
                || !false.Equals(disabled.Instance.GetType().GetField("OPT_GOOP").GetValue(null)))
                throw new Exception("GGV configuration changed");
            if (failed.Count != 0) throw new Exception("Failed diagnostics: " + string.Join(", ", failed));
        }
    }
}
"@
Add-Type -TypeDefinition $fixture
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
