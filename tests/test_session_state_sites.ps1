#requires -Version 7.3
param([ValidateRange(0, [int]::MaxValue)][int]$ExpectWrites = 45)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$src = Join-Path $root 'src'
$names = 'sessionStarted','hosting','hostFloorCounter','mySlot','myFloor','sessionEpoch'

# Use the same C# 5 compilation for every partial. Identifier.ValueText includes escaped names;
# declarations, comments, strings, RHS reads and writes on unrelated objects are not sites.
function Find-SessionWrites($index) {
    $c = $index.Compilation
    $owner = $c.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
    if (!$owner) { throw 'Missing EtgMultiplayerPlugin' }
    $lookup = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@([string]))
    $targets = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($name in $names) {
        $members = @($lookup.Invoke($owner, [object[]]@($name)))
        if ($members.Count -ne 1 -or $members[0].IsStatic -or $members[0].Kind.ToString() -notin 'Field','Property') {
            throw "Expected one instance field or property: $name"
        }
        $targets.Add($name, $members[0])
    }
    foreach ($tree in $c.SyntaxTrees) {
        $model = $null
        foreach ($id in [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]($tree.GetRoot().DescendantNodes())) {
            $name = $id.Identifier.ValueText
            if (!$targets.ContainsKey($name)) { continue }
            $lhs = $id
            if ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                $lhs.Parent.Name -eq $lhs) { $lhs = $lhs.Parent }
            while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs = $lhs.Parent }
            $op = $lhs.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) {
                $kind = $op.OperatorToken.Text
            } elseif ($op.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression') {
                $kind = $op.Kind().ToString()
            } elseif ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and
                $op.Expression -eq $lhs -and $op.RefKindKeyword.Text -in 'ref','out') {
                $kind = $op.RefKindKeyword.Text
            } else { continue }

            if (!$model) { $model = $c.GetSemanticModel($tree) }
            $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $id).Symbol
            $line = 1 + $id.GetLocation().GetLineSpan().StartLinePosition.Line
            $file = [IO.Path]::GetRelativePath($src, $tree.FilePath).Replace('\','/')
            if (!$symbol) { throw "Unbound potential write: $file at $line ($name)" }
            if (![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($symbol, $targets[$name])) { continue }
            $caller = $model.GetEnclosingSymbol($id.SpanStart, [Threading.CancellationToken]::None).Name
            [pscustomobject]@{File=$file; Line=$line; Caller=$caller; Name=$name; Kind=$kind; Member=$symbol.Kind.ToString()}
        }
    }
}

# Exercise operators absent from the baseline, chained assignments, same-name locals and other owners.
$sample = New-TestInputIndex -VirtualSource @(@{ Path=(Join-Path $src 'Virtual.cs'); Text=@'
namespace EtgMultiplayer {
    class Other { public int myFloor; }
    partial class EtgMultiplayerPlugin {
        bool sessionStarted, hosting; int hostFloorCounter, myFloor; byte mySlot; uint sessionEpoch;
        void Update(int myFloor, Other lease) {
            hosting = this.sessionStarted = true; (this.myFloor) += 2; ++mySlot; this.mySlot--;
            hostFloorCounter++; --this.hostFloorCounter; Touch(ref this.sessionEpoch, out this.myFloor);
            myFloor = this.myFloor; lease.myFloor = myFloor; this.\u006dyFloor |= 1;
        }
        void Touch(ref uint epoch, out int floor) { floor = 0; }
    }
}
'@ })
$probe = @(Find-SessionWrites $sample | ForEach-Object { $_.Name + ':' + $_.Kind })
$want = 'hosting:=','sessionStarted:=','myFloor:+=','mySlot:PreIncrementExpression','mySlot:PostDecrementExpression',
    'hostFloorCounter:PostIncrementExpression','hostFloorCounter:PreDecrementExpression','sessionEpoch:ref','myFloor:out','myFloor:|='
if (($probe -join ',') -cne ($want -join ',')) { throw "Operator/symbol control failed: $probe" }

# 68f9f7f9: freeze file, method and ordered lvalues, not line numbers that move during extraction.
# After A3 only aliases remain. A4 and A5 migrate disjoint groups, in either order.
$run = [ordered]@{
    'Floors.BeginHostFloor' = 'hostFloorCounter'
    'Floors.ApplyRecoveryFloor' = 'sessionEpoch sessionStarted myFloor myFloor'
    'HostContinuation.BeginHostContinuation' = 'sessionEpoch hosting sessionStarted hostFloorCounter myFloor'
    'ModSessionFloorBridge.StartSession' = 'sessionEpoch hostFloorCounter sessionStarted myFloor'
    'ModSessionFloorBridge.ResetLocalSessionState' = 'hosting sessionStarted sessionEpoch hostFloorCounter myFloor mySlot'
    'Restart.RetireRunForFoyer' = 'sessionStarted sessionEpoch hostFloorCounter myFloor'
}
$connection = [ordered]@{
    'Menu.BeginClientConnection' = 'hosting sessionStarted'
    'Menu.StartHostSession' = 'sessionStarted hosting'
    'ModPresentationUi.DrawPanel' = 'mySlot'
    'Reconnect.ResetCurrentClientForReconnect' = 'mySlot'
    'Reconnect.ResetUnstartedClientForRebind' = 'mySlot'
    'Session.ApplyAdmittedSlot' = 'mySlot'
    'Session.ClearPeerState' = 'mySlot'
    'Session.DropConnection' = 'mySlot'
    'Session.AcceptSessionControl' = 'sessionEpoch sessionStarted myFloor myFloor'
    'SteamBridge.CompleteSteamClientBinding' = 'hosting sessionStarted'
    'SteamBridge.BeginSteamClientSession' = 'hosting sessionStarted'
    'SteamBridge.BeginSteamHostSession' = 'sessionStarted hosting'
}
$expected = @{}
if ($ExpectWrites -eq 45) { $expected['Mod.ParseArgs'] = 'hosting' }
if ($ExpectWrites -in 45,44,24) { $expected += $run }
if ($ExpectWrites -in 45,44,20) { $expected += $connection }
$rows = @(Find-SessionWrites (New-TestInputIndex -SourceDirectory $src))
$rows | Format-Table -AutoSize | Out-Host
if ($rows.Count -ne $ExpectWrites) { throw "Expected $ExpectWrites writes, found $($rows.Count)" }
$member = if ($ExpectWrites -eq 45) { 'Field' } else { 'Property' }
$actual = @{}
foreach ($row in $rows) {
    if ($row.File -cnotmatch '^EtgMultiplayer(\w+)\.cs$' -or $row.Kind -cne '=' -or $row.Member -cne $member) {
        throw "Unexpected write: $row"
    }
    $key = "$($Matches[1]).$($row.Caller)"
    if ($key -cnotin $expected.Keys) { throw "Unexpected caller: $row" }
    $actual[$key] = ("$($actual[$key]) " + $row.Name).Trim()
}
foreach ($key in $expected.Keys) {
    if ($actual[$key] -cne $expected[$key]) { throw "$key expected '$($expected[$key])', found '$($actual[$key])'" }
}
$files = @($rows.File | Sort-Object -Unique)
$lines = @($rows | Group-Object File,Line)
$counts = foreach ($name in $names) { "$name=$(@($rows | Where-Object Name -CEQ $name).Count)" }
"PASS session sites: writes=$($rows.Count) files=$($files.Count) callers=$($actual.Count) lines=$($lines.Count) control=$($probe.Count); $counts"
