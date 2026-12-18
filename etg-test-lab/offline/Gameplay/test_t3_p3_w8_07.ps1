#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$revision = '20a51616a37a2ba39b9fbe31a8f0d0a2e3a7e96e'
$policyPath = 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerRainbowMode.cs'
$floorsPath = 'src/World/EtgMultiplayerFloors.cs'
function Original([string]$path) {
    $lines = git --no-optional-locks -C $root show ($revision + ':' + $path)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read pinned W8 source: $path" }
    $lines -join [char]10
}
function NamespaceMembers([string]$source) {
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join '; ') }
    $ns = $tree.GetRoot().Members
    if ($ns.Count -ne 1 -or $ns[0].Name.ToString() -cne 'EtgMultiplayer') { throw 'namespace changed' }
    $ns[0].Members
}
function Named($members, [string]$name) {
    $found = @($members | Where-Object { $_.Identifier.Text -ceq $name })
    if ($found.Count -ne 1) { throw "expected exactly one $name" }
    $found[0]
}
function Tokens($node) { ($node.DescendantTokens() | ForEach-Object Text) -join ' ' }
function Require($ok, [string]$why) { if (!$ok) { throw $why } }
$source = [IO.File]::ReadAllText((Join-Path $root $policyPath))
$types = @(NamespaceMembers $source)
$hostType = Named $types 'EtgMultiplayerPlugin'
$leaf = Named $types 'NpcRainbowModePolicy'
Require ($types.Count -eq 2 -and $leaf.Modifiers.ToString() -ceq 'internal static') 'policy is not a namespace leaf'
Require ($hostType.Modifiers.ToString() -ceq 'public partial' -and $hostType.Members.Count -eq 2) 'unexpected host members/fields'
$originalHost = Named @(NamespaceMembers (Original $policyPath)) 'EtgMultiplayerPlugin'
foreach ($name in 'NpcRainbowModeTranspiler','ReadNpcRainbowMode') {
    $old = Named $originalHost.Members $name
    $new = Named $hostType.Members $name
    Require ($old.Modifiers.ToString() -ceq $new.Modifiers.ToString() -and
        (Tokens $old.ReturnType) -ceq (Tokens $new.ReturnType) -and
        (Tokens $old.ParameterList) -ceq (Tokens $new.ParameterList)) "handler signature: $name"
}
Require ((Tokens (Named $hostType.Members 'NpcRainbowModeTranspiler').Body) -ceq
    '{ return NpcRainbowModePolicy . Rewrite ( instructions ) ; }') 'registered handler must delegate'
Require ($leaf.Members.Count -eq 2 -and $leaf.ToString() -cnotmatch '\b(?:Instance|IsClient|sessionStarted|currentFloorDescriptor)\b') 'leaf must not read live Plugin state'
$before = Named @(NamespaceMembers (Original $floorsPath)) 'EtgMultiplayerPlugin'
$after = Named @(NamespaceMembers ([IO.File]::ReadAllText((Join-Path $root $floorsPath)))) 'EtgMultiplayerPlugin'
foreach ($name in 'InstallFloorHooks','FloorDescriptor') {
    Require ((Tokens (Named $before.Members $name)) -ceq (Tokens (Named $after.Members $name))) "changed W8 baseline $name"
}

# Compile the real file, not a surrogate selector. Stubs are only host inputs
# and Harmony's instruction/reflection surface. No game launch or disk fixture.
$fixture = @'
public class GameStatsManager { public bool rainbowRunToggled; public bool other; }
public class OtherStats { public bool rainbowRunToggled; }
namespace HarmonyLib
{
    public sealed class CodeInstruction
    {
        public OpCode opcode; public object operand;
        public readonly List<int> labels = new List<int>();
        public CodeInstruction(OpCode opcode, object operand) { this.opcode = opcode; this.operand = operand; }
    }
    public static class AccessTools
    {
        public static FieldInfo Field(System.Type owner, string name) { return owner.GetField(name); }
        public static MethodInfo Method(System.Type owner, string name) { return owner.GetMethod(name); }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class FloorDescriptor { internal bool rainbow; }
        internal static EtgMultiplayerPlugin Instance;
        internal bool Client, Started;
        internal FloorDescriptor Floor;
        private bool IsClient { get { return Client; } }
        private bool sessionStarted { get { if (!Client) throw new System.Exception("host session read"); return Started; } }
        private FloorDescriptor currentFloorDescriptor { get {
            if (!Client || !Started) throw new System.Exception("inactive floor read"); return Floor;
        } }
    }
    public static class W807RainbowProbe
    {
        static void Check(bool ok, string why) { if (!ok) throw new System.Exception(why); }
        public static string Run()
        {
            FieldInfo target = typeof(GameStatsManager).GetField("rainbowRunToggled");
            MethodInfo reader = typeof(EtgMultiplayerPlugin).GetMethod("ReadNpcRainbowMode", new System.Type[] { typeof(bool) });
            var input = new CodeInstruction[] {
                new CodeInstruction(OpCodes.Nop, null),
                new CodeInstruction(OpCodes.Ldfld, target),
                new CodeInstruction(OpCodes.Stfld, target),
                new CodeInstruction(OpCodes.Ldfld, typeof(GameStatsManager).GetField("other")),
                new CodeInstruction(OpCodes.Ldflda, target),
                new CodeInstruction(OpCodes.Ldsfld, target),
                new CodeInstruction(OpCodes.Ldfld, typeof(OtherStats).GetField("rainbowRunToggled")),
                new CodeInstruction(OpCodes.Ldfld, null),
                new CodeInstruction(OpCodes.Ldfld, target),
                new CodeInstruction(OpCodes.Ret, null)
            };
            var opcodes = new OpCode[input.Length]; var operands = new object[input.Length];
            for (int i = 0; i < input.Length; ++i) {
                opcodes[i] = input[i].opcode; operands[i] = input[i].operand; input[i].labels.Add(i);
            }
            var output = new List<CodeInstruction>(EtgMultiplayerPlugin.NpcRainbowModeTranspiler(input));
            int cursor = 0, calls = 0;
            for (int i = 0; i < input.Length; ++i) {
                var kept = output[cursor++];
                Check(object.ReferenceEquals(kept, input[i]) && kept.opcode == opcodes[i] &&
                    object.ReferenceEquals(kept.operand, operands[i]) && kept.labels.Count == 1 &&
                    kept.labels[0] == i, "original instruction or metadata changed at " + i);
                if (i == 1 || i == 8) {
                    var added = output[cursor++];
                    Check(reader != null && added.opcode == OpCodes.Call && object.Equals(added.operand, reader) &&
                        added.labels.Count == 0, "wrong injection at " + i);
                    ++calls;
                }
            }
            Check(cursor == output.Count && calls == 2, "unexpected injection count");
            int native = 0, truth = 0;
            foreach (bool local in new bool[] {false,true}) {
                EtgMultiplayerPlugin.Instance = null;
                Check(EtgMultiplayerPlugin.ReadNpcRainbowMode(local) == local, "no plugin"); ++native;
                foreach (bool client in new bool[] {false,true})
                foreach (bool started in new bool[] {false,true})
                foreach (bool? rainbow in new bool?[] {null,false,true}) {
                    var p = new EtgMultiplayerPlugin();
                    p.Client = client; p.Started = started;
                    if (rainbow.HasValue) p.Floor = new EtgMultiplayerPlugin.FloorDescriptor { rainbow = rainbow.Value };
                    EtgMultiplayerPlugin.Instance = p;
                    bool expected = client && started && rainbow.HasValue ? rainbow.Value : local;
                    Check(EtgMultiplayerPlugin.ReadNpcRainbowMode(local) == expected, "registered reader"); ++native;
                    Check(NpcRainbowModePolicy.Select(local, client, started, rainbow) == expected, "leaf selector"); ++truth;
                }
            }
            EtgMultiplayerPlugin.Instance = null;
            return "W8-07 PASS: C#5; pinned installer/descriptor unchanged; originals " + input.Length +
                ", calls " + calls + "; host cases " + native + ", selector cases " + truth;
        }
    }
}
'@
Add-Type -TypeDefinition ($source + [char]10 + $fixture) -CompilerOptions '/langversion:5'
[EtgMultiplayer.W807RainbowProbe]::Run()
