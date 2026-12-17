#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$lease = 'src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerShotLease.cs'
$projectiles = 'src/Gameplay/Combat/EtgMultiplayerProjectiles.cs'
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$core = 'EtgMultiplayer.EtgMultiplayerSourceClockDiagnosticsCore'
$storage = 'sourceClockTraceRows','sourceClockTraceHead','sourceClockTraceCount','sourceClockDiagAt',
    'sourceClockExtrapFrames','sourceClockHoldFrames','sourceClockRecoverFrames'
$getters = 'ExtrapFrames','HoldFrames','RecoverFrames'
function Check($condition,$reason) { if (!$condition) { throw $reason } }
function Fields($idx,$owner) {
    $type = $idx.Compilation.GetTypeByMetadataName($owner)
    $members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($type,[object[]]@())
    $members | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared }
}
function Member($idx,$name) { (Get-TestMember -Index $idx -TypeName $plugin -Kind Method -Name $name).Source }
function LF($s) { $s.Replace([string][char]13,'') }

# Compare only M1 to the pinned baseline; other waves may move fields concurrently.
$oldInputs = foreach ($path in $lease,$projectiles) {
    $lines = git -C $root show "f505da08:$path"
    if ($LASTEXITCODE) { throw "git show $path" }
    @{ Path=$path; Text=($lines -join [char]10) }
}
$before = New-TestInputIndex -VirtualSource $oldInputs
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourcePath in $index.Sources.Keys) { $byLeaf.Add([IO.Path]::GetFileName($sourcePath), $sourcePath) }
$currentPaths = foreach ($key in $oldInputs.Path) { $byLeaf.get_Item([IO.Path]::GetFileName($key)) }
$old = @(Fields $before $plugin)
$all = @(Fields $index $plugin)
$new = @($all | Where-Object { $_.DeclaringSyntaxReferences.SyntaxTree.FilePath -cin $currentPaths })
$sourceClockType="$plugin.PlayerShotSourceClockCore"
$clockState=@(Fields $index ($plugin+'+PlayerShotSourceClockCore'))
$clockOwner=(Get-TestMember -Index $index -Id "F:$plugin.playerShotSourceClock").Source
Check ($old.Count -eq 15 -and $new.Count -eq 5 -and $clockState.Count -eq 5 -and
    $clockOwner -ceq 'private readonly PlayerShotSourceClockCore playerShotSourceClock = new PlayerShotSourceClockCore();') 'M1 owners and count'
Check (@($all | Where-Object { $_.Type.ToString() -ceq $core }).Count -eq 1) 'Single owner'
$holder = (Get-TestMember -Index $index -Id "F:$plugin.sourceClockDiagnostics").Source
Check (($holder -replace '\s','') -ceq 'privatereadonlyEtgMultiplayerSourceClockDiagnosticsCoresourceClockDiagnostics=newEtgMultiplayerSourceClockDiagnosticsCore(SourceClockTraceCapacity);') 'Holder layout'
$decl = Get-TestMember -Index $index -Id "T:$core"
Check (($decl.Node.Modifiers.Text -join ' ') -ceq 'internal sealed') 'Core visibility'
$state = @(Fields $index $core)
Check ($state.Count -eq 7) 'Seven fields'
foreach ($f in $old) {
    $match = if ($f.Name -cin $storage) { $state } elseif ($f.Name -cin 'localPlayerShotOwner','sourceClockNetGaps','sourceClockSourceStalls','sourceClockAnomalies','sourceClockRelocations') { $clockState } else { $new }
    $found = @($match | Where-Object Name -CEQ $f.Name)
    Check ($found.Count -eq 1 -and $found[0].DeclaredAccessibility.ToString() -eq 'Private' -and
        $found[0].Type.Name -ceq $f.Type.Name) "Changed variable $($f.Name)"
}
foreach ($p in $getters) {
    $property = (Get-TestMember -Index $index -Id "P:$core.$p").Node
    Check ($property.Type.ToString() -ceq 'long' -and ($property.AccessorList.Accessors.Keyword.Text -join ',') -ceq 'get') "Getter $p"
}
# The ring is never passed, returned or assigned to an alias, even inside the core.
function RingUsages($type) {
    foreach ($token in $type.DescendantTokens()) {
        if ($token.ValueText -cne 'sourceClockTraceRows') { continue }
        $id = $token.Parent
        $op = $id.Parent
        if ($id.Kind().ToString() -eq 'VariableDeclarator') { 'field' }
        elseif ($op.Kind().ToString() -eq 'SimpleAssignmentExpression' -and $op.Left -eq $id -and
            $op.Right.Kind().ToString() -eq 'ArrayCreationExpression') { 'allocate' }
        elseif ($op.Kind().ToString() -eq 'ElementAccessExpression' -and $op.Expression -eq $id) { 'index' }
        elseif ($op.Kind().ToString() -eq 'SimpleMemberAccessExpression' -and $op.Expression -eq $id -and
            $op.Name.Identifier.ValueText -ceq 'Length') { 'length' }
        else { 'escape' }
    }
}
$ring = Get-TestMember -Index $index -Id "F:$core.sourceClockTraceRows"
Check (($ring.Node.Modifiers.Text -join ' ') -ceq 'private readonly') 'Readonly ring'
Check (((RingUsages $decl.Node) -join ',') -ceq 'field,allocate,index,length,length') 'Ring access or escape'
$escapeProbe = New-TestInputIndex -VirtualSource @(@{ Path='escape.cs'; Text=@'
class Leak {
    private int[] sourceClockTraceRows;
    internal object Get() { var alias = sourceClockTraceRows; return sourceClockTrace\u0052ows; }
}
'@ })
$leak = Get-TestMember -Index $escapeProbe -Id 'T:Leak'
Check (((RingUsages $leak.Node) -join ',') -ceq 'field,escape,escape') 'Alias and return controls'
$cap = Get-TestMember -Index $index -Id "F:$plugin.SourceClockTraceCapacity"
Check ($cap.Path -ceq $currentPaths[0] -and $cap.Source -ceq 'private const int SourceClockTraceCapacity = 512;') 'Projection anchor'

# Token.ValueText normalizes Unicode escapes. Private storage names are forbidden
# outside the core even for failed binding (including array accesses and escapes).
function Violations($idx) {
    $def = Get-TestMember -Index $idx -Id "T:$core"
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        $text = $tree.ToString()
        if ($text -cnotmatch 'sourceClock|ExtrapFrames|HoldFrames|RecoverFrames|\\[uU]') { continue }
        $node = $tree.GetRoot()
        $model = $null
        $tokens = if ($text -cmatch '\\[uU]') {
            foreach ($t in $node.DescendantTokens()) { if ($t.ValueText -cin ($storage + $getters)) { $t } }
        } else {
            foreach ($m in [regex]::Matches($text,'sourceClock\w+|\b(?:Extrap|Hold|Recover)Frames\b')) { $node.FindToken($m.Index,$false) }
        }
        foreach ($t in $tokens) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -ceq $def.Path -and $def.Node.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -cin $storage) { 'storage'; continue }
            if ($t.ValueText -cnotin $getters) { continue }
            $id = $t.Parent
            if ($id.Kind().ToString() -ne 'IdentifierName') { continue }
            $lhs = $id
            if ($id.Parent.Kind().ToString() -eq 'SimpleMemberAccessExpression' -and $id.Parent.Name -eq $id) { $lhs = $id.Parent }
            while ($lhs.Parent.Kind().ToString() -eq 'ParenthesizedExpression') { $lhs = $lhs.Parent }
            $op = $lhs.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) { $kind = $op.OperatorToken.Text }
            elseif ($op.Kind().ToString() -match '(Increment|Decrement)Expression') { $kind = $op.OperatorToken.Text }
            elseif ($op.Kind().ToString() -eq 'Argument' -and $op.RefKindKeyword.Text -in 'ref','out') { $kind = $op.RefKindKeyword.Text }
            else { continue }
            if (!$model) { $model = $idx.Compilation.GetSemanticModel($tree) }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id)
            $sym = $info.Symbol
            if (!$sym -and $info.CandidateSymbols.Length -eq 1) { $sym = $info.CandidateSymbols[0] }
            if ($sym -and $sym.ContainingType.ToString() -ceq $core) { $kind }
        }
    }
}
$probe = New-TestInputIndex -VirtualSource @(@{Path='core.cs';Text=[IO.File]::ReadAllText($decl.Path)},@{Path='probe.cs';Text=@'
using C = EtgMultiplayer.EtgMultiplayerSourceClockDiagnosticsCore;
class Probe {
    public long HoldFrames;
    void Use(ref long x, out long y) { y = 0; }
    void Check(C c) {
        var a = c;
        var escaped = a.sourceClockTraceRows;
        a.sourceClockTraceRows[0] = escaped[1];
        ++a.sourceClockTrace\u0048ead;
        a.\u0045xtrapFrames = 0; (a.HoldFrames) += 1;
        ++a.RecoverFrames; a.HoldFrames--;
        Use(ref a.HoldFrames, out a.RecoverFrames);
        HoldFrames = a.HoldFrames;
    }
}
'@})
$bad = @(Violations $probe)
Check (($bad -join ',') -ceq 'storage,storage,storage,=,+=,++,--,ref,out') "Negative controls: $bad"
$sites = @(Violations $index)
Check ($sites.Count -eq 0) "External writes/stale names: $sites"

$clear = LF (Member $index ClearProjectileState)
$expected = (LF (Member $before ClearProjectileState)).Replace(@'
            sourceClockRelocations = sourceClockExtrapFrames = sourceClockHoldFrames = sourceClockRecoverFrames = 0;
            sourceClockTraceHead = sourceClockTraceCount = 0;
            sourceClockDiagAt = 0f;
'@.Replace([string][char]13,''), @'
            sourceClockRelocations = 0;
            sourceClockDiagnostics.Reset();
'@.Replace([string][char]13,''))
# Expand only the Phase 2 reset commands for the historical ordering check. Resolve each
# facade against live source; missing or reordered assignments in its Core still fail.
function Expand-Reset($call,[string]$prefix) {
    $tree=[Microsoft.CodeAnalysis.SyntaxNode].GetProperty('SyntaxTree').GetValue($call)
    $model=$index.Compilation.GetSemanticModel($tree)
    $sym=[Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$call).Symbol
    if (!$sym -or $sym.DeclaringSyntaxReferences.Length -ne 1 -or $sym.Parameters.Length) { throw "Unresolved reset: $call" }
    $method=$sym.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None)
    foreach ($st in $method.Body.Statements) {
        $expr=$st.Expression
        if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) {
            Expand-Reset $expr $prefix
        } elseif ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]) {
            $s=$st.ToString()
            if ($prefix) {
                $identifiers=@($st.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] })
                for ($i=$identifiers.Count-1;$i -ge 0;$i--) {$s=$s.Insert($identifiers[$i].SpanStart-$st.SpanStart,$prefix)}
            }
            $s
        } else {throw "Unexpected reset operation: $st"}
    }
}
$expanded=$clear
$clearNode=(Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name ClearProjectileState).Node
foreach ($st in $clearNode.Body.Statements) {
    if ($st.ToString() -cmatch '^(projectilesState\.(captureLedger\.)?(ResetCorpseScan|ResetEnemyRescan|ResetTombstoneSkips|ResetShapeRejections|ResetRemovalEvents|ResetLateCreateAttempts|ResetLateCreateEvents|ResetOwnerIndex|ResetTrapIndex|ResetTrapAuthority|EndTrapShot|ClearSuppressedLogs|ResetTemplates)|projectileCatalogAssembly\.ResetFloor|playerShotSourceClock\.ResetCounters)\(\);$') {
        $prefix=if ($st.ToString().StartsWith('projectilesState.')) {'projectilesState.'} else {''}
        $expanded=$expanded.Replace($st.ToString(),((Expand-Reset $st.Expression $prefix) -join ([char]10+'            ')))
    }
}
Check ($expanded -ceq $expected) 'ClearProjectileState ordering'
$start = $clear.IndexOf('playerShotSourceClock.ResetCounters();')
$end = $clear.IndexOf('projectilesState.ResetRemovalEvents();',$start)
$reset = $clear.Substring($start,$end-$start)
$trace = Member $index SourceClockTraceRecord
Check ((LF $trace.Split('{')[0]) -ceq (LF (Member $before SourceClockTraceRecord).Split('{')[0])) 'Harmony probe signature'
$count = Member $index SourceClockCountMode
$log = Member $index SourceClockDiagLog
$row = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.SourceClockTraceRow').Source
$modes = (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.SourceSampleClock.ModeInterp').Source
$clock=(Get-TestMember -Index $index -Id "T:$sourceClockType").Node
$counterMembers=@($clock.Members | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq 'long') -or
    $_.Identifier.ValueText -cin 'NetGaps','SourceStalls','Anomalies','Relocations','RecordGap','RecordAnomaly','RecordRelocation','ResetCounters'
})
$fixture = @"
using System;
using System.Reflection;
namespace EtgMultiplayer {
$($decl.Source)
$row
internal struct SourceSampleClock { $modes }
internal static class SourceClock {
    internal static bool Trace, Diag, Legacy, DiagSeeded, DiagFallback;
    internal static int DiagRejectedAges, FrozenFrames, AdvanceFrames;
    internal static float DiagOffset;
    internal static float FrozenRatio() { return 0f; }
}
internal static class Time { internal static float unscaledTime; }
public class M1Fixture {
    $($cap.Source)
    $holder
    $clockOwner
    sealed class PlayerShotSourceClockCore { $($counterMembers -join [Environment]::NewLine) }
    class State { internal int projectileSnapshotShapeRejected; }
    State projectilesState = new State();
    int logs;
    string last;
    void LogBoth(string line) { logs++; last = line; }
    $trace
    $count
    $log
    void ResetExcerpt() { $reset }
    T Read<T>(string name) {
        return (T)sourceClockDiagnostics.GetType().GetField("sourceClock" + name,
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sourceClockDiagnostics);
    }
    static void Assert(bool ok, string label) { if (!ok) throw new Exception(label); }
    void Push(uint id) { SourceClockTraceRecord(1,2,id,id+3,1.25f,2.5f,3,4); }
    public static void Run() {
        M1Fixture a = new M1Fixture(), b = new M1Fixture();
        var c = a.sourceClockDiagnostics;
        var rows = a.Read<SourceClockTraceRow[]>("TraceRows");
        Assert(rows.Length == 512 && rows != b.Read<SourceClockTraceRow[]>("TraceRows"), "separate rings");
        SourceClock.Trace = true;
        SourceClock.Diag = false;
        Time.unscaledTime = 5f;
        a.SourceClockDiagLog();
        a.SourceClockCountMode(1);
        Assert(a.logs == 0 && c.ExtrapFrames == 0, "trace only");
        b.Push(99);
        for (uint i=1; i<=513; i++) {
            a.Push(i);
            if (i>=511) {
                Assert(a.Read<int>("TraceHead") == i%512 && a.Read<int>("TraceCount") == Math.Min(i,512u), "wrap/count");
                Assert(rows[0].id == (i==513 ? 513u : 1u) && rows[510].id == 511, "overwrite");
            }
        }
        var r = rows[0];
        Assert(r.channel==1 && r.slot==2 && r.sourceMillis==516 && r.receivedAt==1.25f &&
            r.displayTime==2.5f && r.mode==3 && r.flags==4 && rows[511].id==512, "trace payload");
        SourceClock.Trace = false;
        SourceClock.Diag = true;
        a.Push(999);
        for (int i=0; i<256; i++) a.SourceClockCountMode((byte)i);
        a.SourceClockCountMode(2);
        b.SourceClockCountMode(4);
        Assert(a.Read<int>("TraceHead")==1 && rows[1].id==2 && c.ExtrapFrames==1 && c.HoldFrames==2 &&
            c.RecoverFrames==1, "diag only and ignored modes");
        Time.unscaledTime = 4.999f; a.SourceClockDiagLog();
        Assert(a.logs==0, "early");
        Time.unscaledTime = 5f; a.SourceClockDiagLog(); a.SourceClockDiagLog(); b.SourceClockDiagLog();
        Assert(a.logs==1 && b.logs==1 && a.last.Contains("extrapFrames=1 holdFrames=2 recoverFrames=1"), "boundary");
        Time.unscaledTime = 9.999f; a.SourceClockDiagLog();
        Assert(a.logs==1, "throttled");
        Time.unscaledTime = 10f; a.SourceClockDiagLog();
        Assert(a.logs==2, "second period");
        for (int i=0; i<7; i++) {
            a.playerShotSourceClock.RecordGap(1); a.playerShotSourceClock.RecordGap(2);
            a.playerShotSourceClock.RecordAnomaly(); a.playerShotSourceClock.RecordRelocation();
        }
        Assert(a.playerShotSourceClock.NetGaps==7 && a.playerShotSourceClock.SourceStalls==7 &&
            a.playerShotSourceClock.Anomalies==7 && a.playerShotSourceClock.Relocations==7, "seed live counters");
        a.ResetExcerpt(); a.ResetExcerpt();
        Assert(a.Read<int>("TraceHead")==0 && a.Read<int>("TraceCount")==0 && a.Read<float>("DiagAt")==0f &&
            a.Read<SourceClockTraceRow[]>("TraceRows")==rows && rows[0].id==513 && rows[511].id==512 &&
            c.ExtrapFrames==0 && c.HoldFrames==0 && c.RecoverFrames==0 &&
            a.playerShotSourceClock.NetGaps+a.playerShotSourceClock.Anomalies+a.playerShotSourceClock.SourceStalls+a.playerShotSourceClock.Relocations==0, "session reset");
        Assert(b.Read<int>("TraceCount")==1 && b.Read<SourceClockTraceRow[]>("TraceRows")[0].id==99 &&
            b.sourceClockDiagnostics.RecoverFrames==1 && b.Read<float>("DiagAt")==5f, "instance isolation");
    }
}
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.M1Fixture]::Run()
Write-Host "PASS M1 f505da08 15->5 (M1 -6, source-clock owner -4); current shared tree $($all.Count); external writes=0 controls=$($bad.Count); C#5 two instances"

