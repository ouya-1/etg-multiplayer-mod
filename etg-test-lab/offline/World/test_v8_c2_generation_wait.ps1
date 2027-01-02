#requires -Version 7.3
# C2: compile the real snapshot gate and clear path, never load the game.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$type = 'EtgMultiplayer.EtgMultiplayerGenerationWaitCore'
$src = Join-Path $root 'src'
$index = New-TestInputIndex -SourceDirectory $src
function Resolve-Source([string]$leaf) {
    $found = $index.Sources.Keys.Where({ [IO.Path]::GetFileName($_) -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $src, found $($found.Count)" }
    $found[0]
}
$core = Get-TestMember -Index $index -Id "T:$type"
$owner = Get-TestMember -Index $index -Id "F:$plugin.generationWait"
if ($core.Path -cne (Resolve-Source 'EtgMultiplayerGenerationWaitCore.cs') -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed' -or
    $owner.Path -cne (Resolve-Source 'EtgMultiplayerGenerationAuthority.cs') -or
    $owner.Source -cne 'private readonly EtgMultiplayerGenerationWaitCore generationWait = new EtgMultiplayerGenerationWaitCore();') {
    throw 'C2 owner or Core'
}
$symbol = $index.Compilation.GetTypeByMetadataName($plugin)
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($symbol,[object[]]@())
$fields = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsImplicitlyDeclared })
if (@($fields | Where-Object { $_.Type.ToString() -ceq $type }).Count -ne 1) { throw 'C2 duplicate owner' }
$vars = @($core.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
if ($core.Node.Members.Count -ne 5 -or ($vars -join '|') -cne 'private int waitStartFloor = -1;|private float waitStartAt;') {
    throw 'C2 storage or extra member'
}
$writes = foreach ($n in $core.Node.DescendantNodes()) {
    if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]) { $n.ToString() }
    if ($n.Kind().ToString() -match 'Increment|Decrement' -or $n.RefKindKeyword.Text -in 'ref','out') { throw "C2 escape/write: $n" }
}
if (($writes -join '|') -cne 'waitStartFloor = floor|waitStartAt = now|waitStartFloor = -1|waitStartAt = 0f') { throw "C2 writes: $writes" }

# Outside the Core not even a read of private storage is legal. Match Roslyn
# identifiers (including escaped names), never a comment or string literal.
function OutsideNames($idx, $allowed) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'clientGenAuthorityWaitStart|waitStartFloor|waitStartAt|\\[uU]') { continue }
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($token.ValueText -cin 'clientGenAuthorityWaitStartFloor','clientGenAuthorityWaitStartAt') { $token.ValueText }
            if ($token.ValueText -cin 'waitStartFloor','waitStartAt' -and
                !($allowed -and $tree.FilePath -ceq $allowed.Path -and $allowed.Node.Span.Contains($token.Span))) { $token.ValueText }
        }
    }
}
$probe = New-TestInputIndex -VirtualSource @(@{Path='Probe.cs'; Text=@'
class Probe {
    int clientGenAuthorityWaitStartFloor;
    void Test(dynamic alias) {
        clientGenAuthorityWaitStart\u0041t = 0;
        alias.waitStartFloor++; alias.waitStartAt += 1;
        Escape(ref alias.waitStart\u0046loor, out alias.waitStartAt);
        string s = "waitStartFloor";
    }
}
'@})
$controls = @(OutsideNames $probe $null)
if (($controls -join ',') -cne 'clientGenAuthorityWaitStartFloor,clientGenAuthorityWaitStartAt,waitStartFloor,waitStartAt,waitStartFloor,waitStartAt') {
    throw "C2 negative controls: $controls"
}
$outside = @(OutsideNames $index $core)
if ($outside.Count) { throw "C2 stale or external storage: $outside" }

function Method($name) { Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name }
$tick = Method TickExplicitFloor
$gate = @($tick.Node.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq '!ClientGenAuthorityReadyForFloor(currentFloorDescriptor.generation)'
})
if ($tick.Path -cne (Resolve-Source 'EtgMultiplayerFloors.cs') -or $gate.Count -ne 1) { throw 'C2 snapshot gate' }
$declarations = foreach ($name in 'generationWait','GenAuthorityWaitSeconds','DungeonLayoutKey','hostLayoutStamp',
    'hostLayoutSnapshot','generationAssemblyWindow','teamMasteryThisRun','generationMastery',
    'clientGenAuthority','clientGenAuthorityFloor','clientGenAuthorityEpoch','genAuthorityMissLogged','clientGenAuthBytes',
    'clientGenAuthDigest','clientGenAuthChunks','clientGenAuthReceived','clientGenAuthFloor','clientGenAuthEpoch',
    'clientGenAuthComplete','clientGenAuthFirstChunkAt','generationAuthorityTailState','hostGenAuthorityBytes',
    'hostGenAuthorityDigest','hostGenAuthorityFloor','hostGenAuthorityEpoch') {
    (Get-TestMember -Index $index -Id "F:$plugin.$name").Source
}
$fixture = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
    namespace Dungeonator { public class Dungeon {} }
    $($core.Source)
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerHostDungeonLayoutStampCore').Source)
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CoordinatedRestartFlagsCore').Source)
    internal static class FoyerRestartCoordinator {
        $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.FoyerRestartCoordinator.State').Source)
    }
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.FoyerGateDiagnosticCadenceCore').Source)
    public class EtgMultiplayerPlugin {
        $($declarations -join [char]10)
        $((Get-TestMember -Index $index -Id "T:$plugin.GenerationAssemblyWindowCore").Source)
        private sealed class HostDungeonLayoutSnapshotCore {
            $((Get-TestMember -Index $index -Id "F:$plugin.HostDungeonLayoutSnapshotCore.hostDungeonLayout").Source)
            $((Get-TestMember -Index $index -Id "M:$plugin.HostDungeonLayoutSnapshotCore.Clear").Source)
        }
        $((Get-TestMember -Index $index -Id "T:$plugin.GenerationAuthorityTailState").Source)
        $((Method ClearGenAuthority).Source)
        $((Method ClientGenAuthorityReadyForFloor).Source)
        $((Method ClientGenAuthorityPendingForFloor).Source)
        class Descriptor { public int generation; }
        Descriptor currentFloorDescriptor = new Descriptor();
        uint sessionEpoch = 3;
        $((Get-TestMember -Index $index -Id "F:$plugin.foyerGateDiagnostics").Source)
        $((Get-TestMember -Index $index -Id "P:$plugin.foyerRestartState").Source)
        $((Get-TestMember -Index $index -Id "P:$plugin.restartFlags").Source)
        $((Get-TestMember -Index $index -Id "P:$plugin.pendingFoyerRestart").Source)
        int starts, timeouts, armed, continued;
        string trace;
        static class Time {
            public static float first, second;
            public static int reads;
            public static float unscaledTime { get { return reads++ == 0 ? first : second; } }
        }
        void LogBoth(string line) {
            if (line == "GENAUTH-WAIT floor=" + currentFloorDescriptor.generation) starts++;
            else if (line.StartsWith("GENAUTH-WAIT-TIMEOUT floor=")) timeouts++;
            else throw new Exception(line);
        }
        void TraceFloorTransition(string stage, bool terminal = false) {
            if (terminal && (!pendingFoyerRestart || armed != 1)) throw new Exception("timeout order");
            trace = stage;
        }
        void ArmTimedOutFloorGate(Descriptor d, string reason) {
            if (pendingFoyerRestart || d != currentFloorDescriptor || reason != "genauth-timeout") throw new Exception("arm");
            armed++;
        }
        void Tick(int floor, float first, float second) {
            currentFloorDescriptor.generation = floor;
            Time.first = first; Time.second = second; Time.reads = 0;
            trace = null;
            $($gate[0].ToString())
            continued++;
        }
        static int checks;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
        public static int Run() {
            var a = new EtgMultiplayerPlugin();
            var b = new EtgMultiplayerPlugin();
            Check(!Object.ReferenceEquals(a.generationWait,b.generationWait), "instance isolation");
            Check(Object.ReferenceEquals(a.restartFlags, a.foyerGateDiagnostics.Restart.restartFlags)
                && !Object.ReferenceEquals(a.restartFlags, b.restartFlags), "restart owner and instance isolation");
            Check(!a.generationWait.BeginIfChanged(-1, 9f) && a.generationWait.Elapsed(1f) == 1f, "initial sentinel");
            a.Tick(4, 0f, 0.25f);
            Check(Time.reads == 2 && a.starts == 1 && a.trace == "snapshot-wait", "first wait");
            Check(a.generationWait.Elapsed(-1f) == -1f, "first sample, raw subtraction");
            a.Tick(4, 89f, 89.999f);
            Check(a.starts == 1 && a.continued == 0 && a.armed == 0 && !a.pendingFoyerRestart, "89.999s");
            a.Tick(4, 89.999f, 90f);
            Check(Time.reads == 2 && a.starts == 1 && a.timeouts == 1 && a.armed == 1, "second sample at 90s");
            Check(a.trace == "snapshot-timeout" && a.pendingFoyerRestart && a.continued == 0, "no local generation");
            b.Tick(4, 10f, 10f);
            b.Tick(5, 100f, 101f);
            Check(b.starts == 2 && b.generationWait.Elapsed(101f) == 1f && b.armed == 0, "change floor");
            Check(a.generationWait.Elapsed(101f) == 101f, "other instance unchanged");
            b.clientGenAuthFloor = 5; b.clientGenAuthEpoch = b.sessionEpoch;
            b.clientGenAuthComplete = true;
            b.Tick(5, 105f, 105f);
            Check(b.continued == 0 && b.starts == 2, "layout key required");
            b.clientGenAuthority[DungeonLayoutKey] = "layout";
            b.Tick(5, 190f, 190f);
            Check(Time.reads == 0 && b.continued == 1 && b.trace == null && b.armed == 0, "ready bypass");
            Check(b.generationWait.Elapsed(191f) == 91f, "ready does not reset");
            b.ClearGenAuthority(); b.ClearGenAuthority();
            Check(b.generationWait.Elapsed(191f) == 191f && !b.generationWait.BeginIfChanged(-1, 5f), "clear");
            b.Tick(5, 191f, 192f);
            Check(b.starts == 3 && b.continued == 1 && b.armed == 0, "restart same floor after reset");
            b.clientGenAuthFloor = 5; b.clientGenAuthEpoch = b.sessionEpoch; b.clientGenAuthFirstChunkAt = 200f;
            b.Tick(5, 280f, 281f);
            Check(b.pendingFoyerRestart && b.armed == 1 && b.continued == 1, "partial snapshot does not extend deadline");
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS C2: sources=$($index.Sources.Count) owners=1 writes=$($writes.Count) externalWrites=0 staleNames=0 controls=$($controls.Count) checks=$checks C#5"
