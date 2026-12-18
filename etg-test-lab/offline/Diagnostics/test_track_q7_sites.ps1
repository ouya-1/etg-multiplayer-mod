#requires -Version 7.3
# #2579: check the production partials and run the actual latency core in memory.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.ReceiveLatencyCore'
$paths = 'src/Diagnostics/EtgMultiplayerProfiler.cs','src/Networking/EtgMultiplayerModReceivePump.cs'
$corePath = Join-Path $root 'src/Diagnostics/EtgMultiplayerReceiveLatencyCore.cs'
$storage = 'perfSlowReceiveFrames','perfWorstHandlerMs','perfWorstHandlerType'
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$core = Get-TestMember -Index $index -Id "T:$coreName"
$owner = Get-TestMember -Index $index -Id "F:$plugin.receiveLatencyCore"
if ($core.Path -ne $corePath -or $core.Node.Modifiers.ToString() -cne 'internal sealed' -or
    $core.Node.Members.Count -ne 9 -or $core.Node.Parent.Members.Count -ne 1 -or
    $core.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $core.Node.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $core.Node.Parent.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax] -or
    $core.Node.Parent.Parent.Members.Count -ne 1 -or
    $owner.Path -ne (Join-Path $root $paths[0]) -or
    $owner.Node.ToString() -cne 'private readonly ReceiveLatencyCore receiveLatencyCore = new ReceiveLatencyCore();') {
    throw 'Expected one namespace-level internal sealed core, three fields, three queries, three commands and one readonly owner'
}
$queries = @{ SlowFrames='long'; WorstMs='double'; WorstType='byte' }
foreach ($name in $queries.Keys) {
    $p = (Get-TestMember -Index $index -Id "P:$coreName.$name").Node
    # FourPlayerScenario.NestedProperty uses GetProperty(name) on the private owner.
    if ($p.Modifiers.ToString() -cne 'public' -or $p.Type.ToString() -cne $queries[$name] -or
        ($p.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw "Bad read-only query: $name" }
}
foreach ($method in 'Reset','ObserveHandler(System.Double,System.Byte)','ObserveFrame(System.Double)') {
    $m = (Get-TestMember -Index $index -Id "M:$coreName.$method").Node
    if ($m.ReturnType.ToString() -cne 'void' -or $m.Modifiers.ToString() -cne 'internal') { throw "Command: $method" }
}

# Check this track's delta independently of any parallel edits elsewhere in src.
function Direct-Fields($idx) {
    $type = $idx.Compilation.GetTypeByMetadataName($plugin)
    $members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($type,@())
    $members | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared }
}
$original = foreach ($path in $paths) {
    $lines = git --no-optional-locks -C $root cat-file blob "e1154440:$path"
    if ($LASTEXITCODE) { throw "Missing baseline: $path" }
    @{Path=(Join-Path $root $path); Text=($lines -join [char]10)}
}
$baseline = New-TestInputIndex -VirtualSource $original
$before = @(Direct-Fields $baseline)
$after = @(Direct-Fields $index)
if (@($after | Where-Object { $_.Type.ToString() -ceq $coreName }).Count -ne 1 -or
    @($after | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $corePath }).Count) {
    throw 'Duplicate owner or new direct plugin field in core file'
}
foreach ($name in $storage) {
    $f = Get-TestMember -Index $index -Id "F:$coreName.$name"
    $prior = Get-TestMember -Index $baseline -Id "F:$plugin.$name"
    if ($f.Node.Modifiers.ToString() -cne 'private' -or $f.Node.ToString() -cne $prior.Node.ToString()) {
        throw "Changed or exposed storage: $name"
    }
}
foreach ($i in 0,1) {
    $path = $original[$i].Path
    $old = @($before | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $path })
    $new = @($after | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $path })
    $expected = foreach ($name in $old.Name) {
        if ($name -ceq $storage[0]) { 'receiveLatencyCore' }
        elseif ($name -ceq 'pendingDatagramQueueDelay') { 'pendingDatagramDelay' }
        elseif ($name -ceq 'pumpLeftoverEpochPeak') { 'receivePumpBacklogPeakCore' }
        elseif ($name -cnotin $storage) { $name }
    }
    if ($old.Count -ne @(101,32)[$i] -or $new.Count -ne @(99,32)[$i] -or
        ($new.Name -join ',') -cne ($expected -join ',')) { throw "Unexpected field inventory: $path" }
}

# The moved commands must still perform the assignment/clamp/peak test removed
# from the three pump methods. The trace below also checks the resulting behavior.
$neighbours = @{
    'PendingDatagramDelayCore.RecordDeferred(System.Double)' = '{pendingDatagramQueueDelay=elapsedSeconds;}'
    'PendingDatagramDelayCore.RecordImmediate(System.Double)' = '{pendingDatagramQueueDelay=Math.Max(0.0,elapsedSeconds);}'
    'ReceivePumpBacklogPeakCore.ObserveLeftover(System.Int32)' = '{if(left>pumpLeftoverEpochPeak)pumpLeftoverEpochPeak=left;}'
}
foreach ($key in $neighbours.Keys) {
    $command = Get-TestMember -Index $index -Id "M:$plugin.$key"
    if (($command.Node.Body.DescendantTokens().Text -join '') -cne $neighbours[$key]) { throw "Changed receive-pump owner: $key" }
}

# Compare affected method tokens with the original plus the four Q7 substitutions.
# This covers both clocks, profiling gates/order, samples, lane policy and the reset location.
function Method-Tokens($idx, $path, $name) {
    $tree = $idx.Compilation.SyntaxTrees | Where-Object FilePath -eq $path
    $method = @($tree.GetRoot().Members.Members.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($method.Count -ne 1) { throw "Missing or duplicate method: $name" }
    $method[0].DescendantTokens().Text -join ''
}
$sites = @(
    @(0,'PerfReset','perfSlowReceiveFrames=0;perfWorstHandlerMs=0.0;perfWorstHandlerType=0;', 'receiveLatencyCore.Reset();'),
    @(1,'DrainDeferredDatagram','if(bufferedMs>perfWorstHandlerMs){perfWorstHandlerMs=bufferedMs;perfWorstHandlerType=bufferedType;}',
        'receiveLatencyCore.ObserveHandler(bufferedMs,bufferedType);'),
    @(1,'HandleImmediateDatagram','if(handleMs>perfWorstHandlerMs){perfWorstHandlerMs=handleMs;perfWorstHandlerType=innerType;}',
        'receiveLatencyCore.ObserveHandler(handleMs,innerType);'),
    @(1,'FinishReceiveFrame','if(frameReceiveMs>2.5)perfSlowReceiveFrames++;','receiveLatencyCore.ObserveFrame(frameReceiveMs);')
)
foreach ($site in $sites) {
    $path = $original[$site[0]].Path
    $old = Method-Tokens $baseline $path $site[1]
    $new = Method-Tokens $index $path $site[1]
    # Preserve the complete method comparison, accounting only for the three Phase 2
    # calls that replaced writes to the separate queue-delay and backlog owners.
    $want = $old.Replace($site[2],$site[3]).
        Replace('pendingDatagramQueueDelay=ProfileSeconds(bufferedStart-bufferedReceived);','pendingDatagramDelay.RecordDeferred(ProfileSeconds(bufferedStart-bufferedReceived));').
        Replace('pendingDatagramQueueDelay=Math.Max(0.0,ProfileSeconds(profileClock.ElapsedTicks-receivedTicks));','pendingDatagramDelay.RecordImmediate(ProfileSeconds(profileClock.ElapsedTicks-receivedTicks));').
        Replace('if(left>pumpLeftoverEpochPeak)pumpLeftoverEpochPeak=left;','receivePumpBacklogPeakCore.ObserveLeftover(left);')
    if (!$old.Contains($site[2]) -or $want -cne $new) { throw "Changed timing site: $($site[1])" }
}

# ValueText handles escaped identifiers. No storage use outside the class; no alias,
# replacement, extra writer or direct mutation through a getter in any partial.
function Find-Violations($idx) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'perfSlowReceiveFrames|perfWorstHandler|[rR]eceiveLatencyCore|\\[uU]|\p{Cf}') { continue }
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -eq $corePath -and $core.Node.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -cin $storage) { "storage:$($t.ValueText)"; continue }
            if ($t.ValueText -cnotin 'receiveLatencyCore','ReceiveLatencyCore') { continue }
            if ($tree.FilePath -eq $owner.Path -and $owner.Node.Span.Contains($t.Span)) { continue }
            $expr = $t.Parent
            if ($expr.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                $expr.Parent.Name -eq $expr) { $expr = $expr.Parent }
            $access = $expr.Parent
            if ($access -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) { 'alias'; continue }
            if ($access.Name.Identifier.ValueText -cin $queries.Keys) {
                while ($access.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $access = $access.Parent }
                $op = $access.Parent
                if (($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $access) -or
                    $op.Kind().ToString() -match '(In|De)crementExpression' -or
                    ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out')) { 'write' }
                continue
            }
            $statement = $access.Parent.Parent
            $method = $statement.Parent.Parent
            if ($method -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
                $calls = @($sites | Where-Object { $_[1] -ceq $method.Identifier.ValueText -and
                    $tree.FilePath -eq $original[$_[0]].Path -and $_[3] -ceq ($statement.DescendantTokens().Text -join '') })
                if ($calls.Count -eq 1) { continue }
            }
            "unexpected:$($access.Name)"
        }
    }
}
$badSource = @'
class Bad {
    void Check() {
        perfSlowReceiveFr\u0061mes++; this.perfWorstHandlerMs = 3; F(out perfWorstHandlerType);
        var x = receiveLatencyCore; this.receiveLatencyCore = x; receiveLatencyCore.Reset();
        receiveLatencyCore.WorstMs = 1; (this.receiveLatencyCore.SlowFrames) += 2;
        ++receiveLatencyCore.WorstType; receiveLatencyCore.WorstMs--;
        F(ref receiveLatencyCore.SlowFrames, out receiveLatencyCore.WorstType);
        var allowedRead = receiveLatencyCore.WorstMs;
    }
}
'@
$bad = New-TestInputIndex -VirtualSource @(@{Path='Negative.cs';Text=$badSource})
$controls = @(Find-Violations $bad)
if (($controls -join ',') -cne 'storage:perfSlowReceiveFrames,storage:perfWorstHandlerMs,storage:perfWorstHandlerType,alias,alias,unexpected:Reset,write,write,write,write,write,write') {
    throw "Scanner controls: $controls"
}
$violations = @(Find-Violations $index)
if ($violations.Count) { throw "External access: $violations" }

# Compile the real holder and namespace-level core in isolated probes. Each mutant must
# trigger its own failure rather than merely failing compilation or an earlier case.
$template = @'
namespace Q7_VARIANT {
    using System;
    /* CORE */
    public sealed class Probe {
        /* OWNER */
        private static long Exercise(ReceiveLatencyCore c, int iterations) {
            long result = 0;
            for (int i = 0; i < iterations; i++) {
                c.Reset();
                c.ObserveFrame(2.5);
                c.ObserveFrame(2.51);
                c.ObserveHandler(1.0, 3);
                c.ObserveHandler(4.0, 5);
                c.ObserveHandler(4.0, 7);
                result += c.SlowFrames + (long)c.WorstMs + c.WorstType;
            }
            return result;
        }
        public static string Verify() {
            var p = new Probe();
            var c = p.receiveLatencyCore;
            if (c.SlowFrames != 0 || c.WorstMs != 0.0 || c.WorstType != 0) return "defaults";
            c.ObserveHandler(0, 12);
            c.ObserveHandler(double.NaN, 34);
            if (c.WorstType != 0 || c.WorstMs != 0) return "nonpeak";
            c.ObserveHandler(3.25, 255);
            c.ObserveHandler(3.25, 1);
            if (c.WorstType != 255 || c.WorstMs != 3.25) return "tie";
            c.ObserveHandler(2.0, 4);
            if (c.WorstType != 255 || c.WorstMs != 3.25) return "lower";
            c.ObserveHandler(3.250001, 37);
            if (c.WorstType != 37 || c.WorstMs != 3.250001) return "pair";
            c.ObserveFrame(2.499999);
            c.ObserveFrame(2.5);
            c.ObserveFrame(double.NaN);
            if (c.SlowFrames != 0) return "threshold";
            c.ObserveFrame(2.500001);
            c.ObserveFrame(7.0);
            if (c.SlowFrames != 2 || c.WorstType != 37 || c.WorstMs != 3.250001) return "independent";
            if ((long)c.GetType().GetProperty("SlowFrames").GetValue(c, null) != 2 ||
                (double)c.GetType().GetProperty("WorstMs").GetValue(c, null) != 3.250001 ||
                (byte)c.GetType().GetProperty("WorstType").GetValue(c, null) != 37) return "reflection";
            var other = new Probe().receiveLatencyCore;
            if (other.SlowFrames != 0 || other.WorstMs != 0 || other.WorstType != 0) return "isolation";
            c.Reset();
            if (c.SlowFrames != 0 || c.WorstMs != 0 || c.WorstType != 0) return "reset";
            c.Reset();
            c.ObserveHandler(0.125, 8);
            if (c.SlowFrames != 0 || c.WorstMs != 0.125 || c.WorstType != 8) return "restart";
            Exercise(c, 4096);
            long start = GC.GetAllocatedBytesForCurrentThread();
            long result = Exercise(c, 100000);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            if (result != 1000000) return "hot loop";
            return bytes == 0 ? "PASS" : "allocation";
        }
    }
}
'@
$probes = @(
    @('Base','', '', 'PASS'),
    @('Tie','ms > perfWorstHandlerMs','ms >= perfWorstHandlerMs && ms > 0.0','tie'),
    @('Threshold','ms > 2.5','ms >= 2.5','threshold'),
    @('Reset','perfWorstHandlerType = 0;', '', 'reset'),
    @('Alloc','perfSlowReceiveFrames++;','{ perfSlowReceiveFrames++; System.GC.KeepAlive(new object()); }','allocation')
)
$program = foreach ($case in $probes) {
    $body = $core.Node.ToString()
    if ($case[1]) {
        if (!$body.Contains($case[1])) { throw "Missing mutation anchor: $($case[0])" }
        $body = $body.Replace($case[1],$case[2])
    }
    $template.Replace('VARIANT',$case[0]).Replace('/* CORE */',$body).Replace('/* OWNER */',$owner.Node.ToString())
}
Add-Type -TypeDefinition ($program -join [Environment]::NewLine) -CompilerOptions '/langversion:5'
foreach ($case in $probes) {
    $type = "Q7_$($case[0]).Probe" -as [type]
    $result = $type::Verify()
    if ($result -cne $case[3]) { throw "Probe $($case[0]): $result; expected $($case[3])" }
}
# Compare immediate and deferred pump results, including profiling disabled, to Wave 1.
pwsh -NoProfile -File (Join-Path $PSScriptRoot '../Networking/test_receive_pump_trace.ps1') -Baseline e1154440
if ($LASTEXITCODE) { throw "Wave 1 pump trace failed: $LASTEXITCODE" }
"PASS Q7 C#5 sources=$($index.Sources.Count) Profiler=101->99 Pump=32->32 Core=0->0 directDelta=-2 externalWrites=$($violations.Count) sites=4 controls=$($controls.Count)+4 hotLoop=100000 alloc=0B"
