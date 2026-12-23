#requires -Version 7.3
# #2579: check the production partials and run the actual latency core in memory.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.ReceiveLatencyCore'
$flowName = 'EtgMultiplayer.DatagramReceiveFlow'
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$core = Get-TestMember -Index $index -Id "T:$coreName"
$owner = Get-TestMember -Index $index -Id "F:$plugin.receiveLatencyCore"
$corePath = $core.Path
$storage = 'perfSlowReceiveFrames','perfWorstHandlerMs','perfWorstHandlerType'
$queries = @{ SlowFrames='long'; WorstMs='double'; WorstType='byte' }
$hostType = $index.Compilation.GetTypeByMetadataName($plugin)
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($hostType,@())
$owners = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and $_.Type.ToString() -ceq $coreName })
if ($owners.Count -ne 1 -or $owners[0].Name -cne $owner.Name -or $owners[0].IsStatic -or
    !$owners[0].IsReadOnly -or $owners[0].DeclaredAccessibility.ToString() -cne 'Private' -or
    $core.Node.Modifiers.Text -contains 'public') { throw 'Missing unique, private, readonly per-plugin latency owner' }
foreach ($name in $queries.Keys) {
    $p = (Get-TestMember -Index $index -Id "P:$coreName.$name").Node
    if ($p.Modifiers.Text -cnotcontains 'public' -or $p.Modifiers.Text -ccontains 'static' -or
        $p.Type.ToString() -cne $queries[$name] -or ($p.AccessorList -and
        ($p.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get')) { throw "Bad reflected query: $name" }
}

$contracts = @{
    PerfReset=@('perfReceiveTotalMs=0.0;', 'receiveLatencyCore.Reset();', 'slowHandlerSamples.Clear();')
    DrainDeferredDatagram=@('longbufferedStart=p.Ticks;', 'pendingDatagramDelay.RecordDeferred(p.ProfileSeconds(bufferedStart-bufferedReceived));',
        'p.HandlePacket(buffered,bufferedOffset,bufferedCount,bufferedFrom);', 'doublebufferedMs=p.ProfileSeconds(p.Ticks-bufferedStart)*1000.0;',
        'if(p.Profiling)p.ProfileDatagram(buffered,bufferedOffset,bufferedCount,bufferedStart,bufferedReceived);',
        'bytebufferedType=InnerTypeOf(buffered,bufferedOffset,bufferedCount);', 'p.ObserveHandler(bufferedMs,bufferedType);', 'p.PerfFrameItem(bufferedMs);')
    HandleImmediateDatagram=@('doublehandleStart=Time.realtimeSinceStartup;', 'pendingDatagramDelay.RecordImmediate(p.ProfileSeconds(p.Ticks-receivedTicks));',
        'longhandlerStartTicks=p.Ticks;', 'p.HandlePacket(data,offset,count,received.peer);', 'doublehandleMs=(Time.realtimeSinceStartup-handleStart)*1000.0;',
        'p.PerfFrameItem(handleMs);', 'if(p.Profiling)p.ProfileDatagram(data,offset,count,handlerStartTicks,receivedTicks);', 'p.ObserveHandler(handleMs,innerType);')
    FinishReceiveFrame=@('doubleframeReceiveMs=p.ProfileSeconds(p.Ticks-pumpStartTicks)*1000.0;', 'p.PerfReceive(frameReceiveMs);', 'p.ObserveFrame(frameReceiveMs);')
}
function Test-Order([string[]]$actual,[string[]]$required) {
    $last = -1
    foreach ($call in $required) {
        $at = [array]::IndexOf($actual,$call)
        if ($at -le $last -or [array]::LastIndexOf($actual,$call) -ne $at) { return $false }
        $last = $at
    }
    return $true
}
$allowed = @()
$reset = Get-TestMember -Index $index -Id "M:$plugin.PerfReset"
$allowed += @{ Site=$reset; Call='receiveLatencyCore.Reset();' }
foreach ($name in $contracts.Keys) {
    $method = if ($name -ceq 'PerfReset') { $reset } else { Get-TestMember -Index $index -TypeName $flowName -Kind Method -Name $name }
    $actual = [string[]]@($method.Node.Body.Statements | ForEach-Object { $_.DescendantTokens().Text -join '' })
    $required = $contracts[$name]
    if (!(Test-Order $actual $required)) { throw "Changed clock/dispatch/gate/order: $name" }
    $a = [array]::IndexOf($actual,$required[-2]); $b = [array]::IndexOf($actual,$required[-1])
    $actual[$a],$actual[$b] = $actual[$b],$actual[$a]
    if (Test-Order $actual $required) { throw "Missed reordered site: $name" }
    $actual[$a],$actual[$b] = $actual[$b],$actual[$a]; $actual[$b] = ''
    if (Test-Order $actual $required) { throw "Missed dropped site: $name" }
}
$flow = Get-TestMember -Index $index -Id "T:$flowName"
function Get-Observers($flowNode) {
    foreach ($m in $flowNode.Members) {
        if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { continue }
        foreach ($inv in $m.DescendantNodes()) {
            if ($inv -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                $inv.Expression -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                $inv.Expression.Name.Identifier.ValueText -cnotin 'ObserveHandler','ObserveFrame') { continue }
            $m.Identifier.ValueText + ':' + ($inv.DescendantTokens().Text -join '')
        }
    }
}
$expected = @('DrainDeferredDatagram:p.ObserveHandler(bufferedMs,bufferedType)',
    'HandleImmediateDatagram:p.ObserveHandler(handleMs,innerType)','FinishReceiveFrame:p.ObserveFrame(frameReceiveMs)') | Sort-Object
$observers = @(Get-Observers $flow.Node | Sort-Object)
if (($observers -join '|') -cne ($expected -join '|')) { throw "Unexpected latency observation: $observers" }
$extra = $flow.Source.Replace('p.ObserveFrame(frameReceiveMs);','p.ObserveFrame(frameReceiveMs); if (p.Profiling) p.ObserveFrame(frameReceiveMs);')
$extraTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($extra)
$duplicate = @(Get-Observers $extraTree.GetRoot().Members[0] | Sort-Object)
if ($duplicate.Count -ne $expected.Count + 1 -or ($duplicate | Where-Object { $_ -ceq 'FinishReceiveFrame:p.ObserveFrame(frameReceiveMs)' }).Count -ne 2) {
    throw 'Missed nested duplicate frame observation'
}
$finish = (Get-TestMember -Index $index -TypeName $flowName -Kind Method -Name FinishReceiveFrame).Node
$left = @($finish.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    ($_.Condition.DescendantTokens().Text -join '') -ceq 'left>0' })
if ($left.Count -ne 1 -or $left[0].Span.End -ge ($finish.Body.Statements | Where-Object {
    ($_.DescendantTokens().Text -join '') -ceq $contracts.FinishReceiveFrame[0] }).Span.Start -or
    !(Test-Order @($left[0].Statement.Statements | ForEach-Object { $_.DescendantTokens().Text -join '' }) @(
        'pumpFramesWithLeftover++;','receivePumpBacklogPeakCore.ObserveLeftover(left);','goopChunkPumpLeftover+=left;'))) {
    throw 'Changed leftover gate/accounting/observation order'
}

$iface = $index.Compilation.GetTypeByMetadataName("$flowName+IPort")
foreach ($pair in @(@('ObserveHandler','System.Double,System.Byte'),@('ObserveFrame','System.Double'))) {
    $sig = [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId(
        "M:$flowName.IPort.$($pair[0])($($pair[1]))",$index.Compilation)
    if ($sig.Length -ne 1 -or ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($sig[0].ContainingType,$iface)) {
        throw "Missing receive-flow interface member: $($pair[0])"
    }
    $impl = [Microsoft.CodeAnalysis.ITypeSymbol].GetMethod('FindImplementationForInterfaceMember').Invoke($hostType,@($sig[0]))
    if (!$impl) { throw "Missing production adapter: $($pair[0])" }
    $bridge = Get-TestMember -Index $index -Id ([Microsoft.CodeAnalysis.DocumentationCommentId]::CreateDeclarationId($impl))
    $argsText = $bridge.Node.ParameterList.Parameters.Identifier.ValueText -join ','
    $call = 'receiveLatencyCore.'+$pair[0]+'('+$argsText+');'
    if (($bridge.Node.Body.DescendantTokens().Text -join '') -cne ('{'+$call+'}')) { throw "Wrong owner or arguments: $($pair[0])" }
    $allowed += @{ Site=$bridge; Call=$call }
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
            if ($statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) {
                $calls = @($allowed | Where-Object { $tree.FilePath -eq $_.Site.Path -and $statement.Parent.Span.Equals($_.Site.Node.Body.Span) -and
                    $_.Call -ceq ($statement.DescendantTokens().Text -join '') })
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

$neighbors = New-TestProjection -Index $index -MemberIds @("T:$flowName.PendingDatagramDelayCore","T:$flowName.ReceivePumpBacklogPeakCore") -Prefix 'using System; namespace Q7_Adjacent {' -Suffix @'
public static class Probe {
    public static void Verify() {
        var delay = new PendingDatagramDelayCore();
        double value;
        delay.RecordDeferred(-0.25); delay.BeginPacket(out value);
        if (value != -0.25) throw new Exception("deferred must not clamp");
        delay.BeginPacket(out value); if (value != 0) throw new Exception("delay must be consumed");
        delay.RecordImmediate(-0.25); delay.BeginPacket(out value);
        if (value != 0) throw new Exception("negative immediate delay");
        delay.RecordImmediate(0.125); delay.BeginPacket(out value);
        if (value != 0.125) throw new Exception("positive immediate delay");
        var peak = new ReceivePumpBacklogPeakCore();
        peak.ObserveLeftover(-1); if (peak.EpochPeak != 0) throw new Exception("negative peak");
        peak.ObserveLeftover(8); peak.ObserveLeftover(2);
        if (peak.EpochPeak != 8) throw new Exception("epoch max");
        peak.ResetEpoch(); if (peak.EpochPeak != 0) throw new Exception("epoch reset");
    }
}
}
'@
Add-Type -TypeDefinition $neighbors.Code -CompilerOptions '/langversion:5'
[Q7_Adjacent.Probe]::Verify()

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
            var field = typeof(Probe).GetField("receiveLatencyCore", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field == null || !field.IsPrivate || !field.IsInitOnly) return "reflected owner";
            var c = (ReceiveLatencyCore)field.GetValue(p);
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
pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot '../Networking/test_receive_pump_trace.ps1') -Baseline e1154440
if ($LASTEXITCODE) { throw "Wave 1 pump trace failed: $LASTEXITCODE" }
"PASS Q7 latency ownership, four ordered timing sites and two production port bridges; scanner=$($controls.Count) order=8 nestedDuplicate=1 neighboringOwners=2 behavioral mutants=4 hotLoop=100000 alloc=0B"
