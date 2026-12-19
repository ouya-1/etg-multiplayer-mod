#requires -Version 7.3
param([ValidateSet(0)][int]$ExpectWrites = 0)
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$src = Join-Path $root 'src'
$types = [ordered]@{sessionStarted='bool'; hosting='bool'; hostFloorCounter='int'; mySlot='byte'; myFloor='int'; sessionEpoch='uint'}
$names = @($types.Keys)

# A6: pin the storage, the two getter layers and the complete command surface.
# Compare C# tokens, not whitespace, comments, line numbers or command bodies.
function Assert-SessionSurface($index, $trusted) {
    $plugin = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
    $core = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.SessionAuthorityCore')
    if (!$plugin -or !$core.IsSealed -or $core.DeclaredAccessibility -ne 'Internal' -or $core.DeclaringSyntaxReferences.Length -ne 1) {
        throw 'SESSION_CORE expected one internal sealed core and the plugin'
    }
    $offline = $index.Defines -ccontains 'ETGM_DIFFICULTY_OFFLINE_TEST'
    $lookup = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@([string]))
    $field = @($lookup.Invoke($plugin, [object[]]@('sessionAuthority')))
    if ($field.Count -ne 1 -or $field[0].Kind -ne 'Field' -or
        ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($field[0].Type, $core)) {
        throw 'SESSION_OWNER expected exactly one authority field'
    }
    $access = @('private readonly SessionAuthorityCore sessionAuthority = new SessionAuthorityCore();')
    $ct = [Threading.CancellationToken]::None
    $accessNodes = @($field[0].DeclaringSyntaxReferences[0].GetSyntax($ct).Parent.Parent)
    $storage = foreach ($name in $names) {
        $type = $types[$name]
        $property = $name.Substring(0,1).ToUpperInvariant() + $name.Substring(1)
        "private $type $name;"
        "internal $type $property { get { return $name; } }"
        $members = @($lookup.Invoke($plugin, [object[]]@($name)))
        if ($offline -and $name -cne 'sessionEpoch') {
            if ($members.Count) { throw "SESSION_ALIAS offline guard lost: $name" }
            continue
        }
        if ($members.Count -ne 1 -or $members[0].Kind -ne 'Property' -or !$members[0].GetMethod -or $members[0].SetMethod) {
            throw "SESSION_ALIAS expected exactly one getter-only property and no field: $name"
        }
        $accessNodes += $members[0].DeclaringSyntaxReferences[0].GetSyntax($ct)
        $access += "private $type $name { get { return sessionAuthority.$property; } }"
    }
    $commands = 'EnableAutoHost()', 'OpenHostLobby()', 'PrepareJoin()', 'AssignSlot(byte slot)', 'ReleaseSlot()',
        'InstallEpoch(uint epoch)', 'ResetHostFloorCounter()', 'PublishSessionStart()', 'RestoreHost()',
        'RestoreHostFloors(int generation)', 'AcceptClientEpoch(uint epoch)', 'ResetLocalFloor()',
        'PublishHostFloor(int generation)', 'PublishClientFloor(int generation)', 'RetireRunFlags()', 'LeaveSessionFlags()', 'ClearFloors()'
    $expected = @{ Access=$access; Core=$storage + @($commands | ForEach-Object { "internal void $_" }) }
    foreach ($unit in 'Core','Access') {
        # Bind by symbol: other plugin responsibilities may share the same partial.
        $nodes = if ($unit -ceq 'Core') { $core.DeclaringSyntaxReferences[0].GetSyntax($ct).Members } else { $accessNodes }
        $actual = foreach ($member in $nodes) {
            if ($unit -ceq 'Access') {
                foreach ($id in [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.SimpleNameSyntax]($member.DescendantNodes())) {
                    if ($id.Identifier.ValueText -cin 'sessionAuthority','SessionAuthorityCore') {
                        [void]$trusted.Add("$($id.GetLocation().GetLineSpan().Path):$($id.SpanStart)")
                    }
                }
            }
            $tokens = $member.DescendantTokens().Text -join ''
            if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { $tokens.Split('{')[0] }
            else { $tokens }
        }
        $delta = @(Compare-Object ($expected[$unit] -replace '\s','') @($actual) -CaseSensitive)
        if ($delta.Count) { throw "SESSION_$unit unexpected or missing member: $($delta[0].InputObject)" }
    }
}

# Every production use of the instance outside the six getters must be a direct
# business command. No copied references, replacements, helpers or reflection targets.
function Find-SessionWrites($index, $calls, $trusted, $violations) {
    $c = $index.Compilation
    $owner = $c.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
    if (!$owner) { throw 'Missing EtgMultiplayerPlugin' }
    $targets = [Collections.Generic.HashSet[string]]::new([string[]]$names, [StringComparer]::Ordinal)
    $reflectionKeys = $names + @('SessionAuthorityCore','sessionAuthority') + @($names | ForEach-Object { "set_$_" })
    foreach ($tree in $c.SyntaxTrees) {
        $file = [IO.Path]::GetFileName($tree.FilePath)
        $model = $null
        foreach ($id in [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.SimpleNameSyntax]($tree.GetRoot().DescendantNodes())) {
            $name = $id.Identifier.ValueText
            if ($name -cin 'sessionAuthority','SessionAuthorityCore' -and $null -ne $trusted -and
                $trusted.Contains("$($tree.FilePath):$($id.SpanStart)")) { continue }
            if ($name -ceq 'sessionAuthority') {
                $receiver = $id
                if ($id.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $id.Parent.Name -eq $id) {
                    $receiver = $id.Parent
                }
                $member = $receiver.Parent
                $invoke = $member.Parent
                if ($member.Expression -ne $receiver -or $invoke -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                    $invoke.Expression -ne $member -or $invoke.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) {
                    $violations.Add("SESSION_ESCAPE $($id.GetLocation().GetLineSpan()): $($id.Parent)")
                    continue
                }
                if (!$model) { $model = $c.GetSemanticModel($tree) }
                # A qualified receiver still has to bind to this plugin's field, not a port exposing the core.
                if ($receiver -ne $id) {
                    $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $id).Symbol
                    if ($symbol.Kind -ne 'Field' -or ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($symbol.ContainingType, $owner)) {
                        $violations.Add("SESSION_ESCAPE $($id.GetLocation().GetLineSpan()): $receiver")
                    }
                }
                $caller = $model.GetEnclosingSymbol($id.SpanStart, [Threading.CancellationToken]::None).Name
                $key = ([IO.Path]::GetFileNameWithoutExtension($file) -creplace '^EtgMultiplayer','') + '.' + $caller
                $calls[$key] = ("$($calls[$key]) " + $member.Name.Identifier.ValueText).Trim()
                continue
            }
            if ($name -ceq 'SessionAuthorityCore') {
                $violations.Add("SESSION_ESCAPE core type $($id.GetLocation().GetLineSpan())")
                continue
            }
            # Fold const identifiers, escaped literals and concatenations at reflection call sites.
            if ($name -match 'Field|Property|Member|Method|SetValue|GetType|TypeByName') {
                $callee = $id
                if ($id.Parent.Name -eq $id) { $callee = $id.Parent }
                $call = $callee.Parent
                if ($call -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $call.Expression -eq $callee) {
                    if (!$model) { $model = $c.GetSemanticModel($tree) }
                    foreach ($arg in $call.ArgumentList.Arguments) {
                        $key = $model.GetConstantValue($arg.Expression, [Threading.CancellationToken]::None).Value
                        if ($key -is [string] -and ($key -replace '^.*[.:]','') -in $reflectionKeys) {
                            throw "SESSION_REFLECTION $file $key"
                        }
                    }
                }
            }
            if (!$targets.Contains($name)) { continue }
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
            if (!$symbol) { throw "SESSION_WRITE unbound: $file at $line ($name)" }
            if ($symbol.Kind.ToString() -notin 'Field','Property' -or
                ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($symbol.ContainingType, $owner)) { continue }
            [pscustomobject]@{File=$file; Line=$line; Name=$name; Kind=$kind}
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

# Replace the migration-era lvalue allowlist with the 31 actual command sites.
$expectedCalls = @{
    'Mod.ParseArgs' = 'EnableAutoHost'
    'Floors.BeginHostFloor' = 'PublishHostFloor'
    'Floors.ApplyRecoveryFloor' = 'AcceptClientEpoch ResetLocalFloor PublishClientFloor'
    'HostContinuation.BeginHostContinuation' = 'InstallEpoch RestoreHost RestoreHostFloors'
    'ModSessionFloorBridge.StartSession' = 'InstallEpoch ResetHostFloorCounter PublishSessionStart ResetLocalFloor'
    'ModSessionFloorBridge.ResetLocalSessionState' = 'LeaveSessionFlags ClearFloors ReleaseSlot'
    'FoyerGate.RetireRunForFoyer' = 'RetireRunFlags ClearFloors'
    'Menu.BeginClientConnection' = 'PrepareJoin'
    'Menu.StartHostSession' = 'OpenHostLobby'
    'ModPresentationUi.DrawPanel' = 'ReleaseSlot'
    'Reconnect.ResetCurrentClientForReconnect' = 'ReleaseSlot'
    'Reconnect.ResetUnstartedClientForRebind' = 'ReleaseSlot'
    'Session.ApplyAdmittedSlot' = 'AssignSlot'
    'Session.ClearPeerState' = 'ReleaseSlot'
    'Session.DropConnection' = 'ReleaseSlot'
    'Session.AcceptSessionControl' = 'AcceptClientEpoch ResetLocalFloor PublishClientFloor'
    'SteamBridge.CompleteSteamClientBinding' = 'PrepareJoin'
    'SteamBridge.BeginSteamClientSession' = 'PrepareJoin'
    'SteamBridge.BeginSteamHostSession' = 'OpenHostLobby'
}

function Assert-SessionSites($index, $expected, $violations) {
    $trusted = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    Assert-SessionSurface $index $trusted
    $actual = @{}
    $rows = @(Find-SessionWrites $index $actual $trusted $violations)
    if ($rows.Count -ne $ExpectWrites) { throw "SESSION_WRITE found $($rows.Count): $($rows[0])" }
    foreach ($key in @($expected.Keys) + @($actual.Keys.Where({ !$expected.ContainsKey($_) }))) {
        if ($actual[$key] -cne $expected[$key]) { throw "SESSION_COMMAND $key expected '$($expected[$key])', found '$($actual[$key])'" }
    }
    Write-Host "Session sites checked: defines=[$($index.Defines -join ',')] writes=$($rows.Count) commands=$(($actual.Values -split ' ').Count) callers=$($actual.Count) control=$($probe.Count)"
}

$violations = [Collections.Generic.List[string]]::new()
Assert-SessionSites (New-TestInputIndex -SourceDirectory $src) $expectedCalls $violations
$offlineCalls = $expectedCalls.Clone()
foreach ($key in $expectedCalls.Keys) { if ($key -clike 'Mod*') { $offlineCalls.Remove($key) } }
Assert-SessionSites (New-TestInputIndex -SourceDirectory $src -Defines ETGM_DIFFICULTY_OFFLINE_TEST) $offlineCalls $violations
if ($violations.Count) { throw ($violations -join [Environment]::NewLine) }
$count = ($expectedCalls.Values -split ' ').Count
"PASS session sites: fields=0 readOnlyAliases=$($names.Count) offlineAliases=1 writes=0 bridges=0 commands=$count callers=$($expectedCalls.Count) control=$($probe.Count)"
