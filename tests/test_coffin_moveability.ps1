param(
    [string]$Repository = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = 'fe515614a98d29f1636325e33a665c80d39f85dd',
    [ValidateSet('Candidate', 'Baseline', 'WithReplayOverride', 'WithTickOverride')][string]$Variant = 'Candidate',
    [switch]$ExpectRegression,
    [switch]$PrepareOnly,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-coffin-moveability-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $Repository).Path
$output = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_UNDER_TEMP' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_ALREADY_EXISTS' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$source = if ($Variant -eq 'Baseline') {
    (@(& git -C $root show ($Baseline + ':src/EtgMultiplayerEnvironment.cs'))) -join "`n"
} else { [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerEnvironment.cs')) }
if ($Variant -eq 'Baseline' -and $LASTEXITCODE -ne 0) { throw 'BASELINE_UNREADABLE' }
if ($Variant -eq 'WithReplayOverride') {
    $needle = 'MoveTableToWorldPosition(target, position);'
    if (-not $source.Contains($needle)) { throw 'REPLAY_MUTATION_TARGET_MISSING' }
    $source = $source.Replace($needle, "target.specRigidbody.CanBePushed = true;`n                " + $needle)
} elseif ($Variant -eq 'WithTickOverride') {
    $needle = 'TickClientDragunBridge();'
    if (-not $source.Contains($needle)) { throw 'TICK_MUTATION_TARGET_MISSING' }
    $source = $source.Replace($needle, $needle + @'

                foreach (KeyValuePair<int, Vector2> flip in tableFlipPositions)
                {
                    FlippableCover pushed = FindTable(flip.Key, flip.Value, EnvironmentSourceDrain);
                    if (pushed != null && pushed.IsFlipped && pushed.specRigidbody != null
                        && !pushed.specRigidbody.CanBePushed)
                        pushed.specRigidbody.CanBePushed = true;
                }
'@)
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PRODUCT_SYNTAX_ERROR' }
$fixture = [IO.File]::ReadAllText((Join-Path $root 'tests/TableSyncTests.cs'))
$fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture)
if (@($fixtureTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'FIXTURE_SYNTAX_ERROR' }
function Method($syntaxTree, [string]$name) {
    $matches = @($syntaxTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($matches.Count -ne 1) { throw ('METHOD_NOT_UNIQUE_' + $name) }
    return $matches[0]
}
function PushAssignments($method) {
    return @($method.Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $_.Left.ToString().EndsWith('.CanBePushed')
    })
}
$replay = Method $tree 'TryApplyTableFlip'
$tick = Method $tree 'TickEnvironment'
$move = Method $tree 'MoveTableToWorldPosition'
$handler = Method $tree 'HandleTableFlip'
$clientPush = Method $tree 'TickClientTablePush'
$hostPush = Method $tree 'HandleClientTablePush'
$nativeModel = Method $fixtureTree 'Flip'
$completionModel = Method $fixtureTree 'CompleteMoveabilityModel'
$focused = Method $fixtureTree 'MoveabilityTests'
$main = Method $fixtureTree 'Main'
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$condition, $method) {
    $status = if ($condition) { 'PASS' } else { 'FAIL' }
    $rows.Add([ordered]@{ name = $name; status = $status; line = $method.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    Write-Output ('CHECK ' + $name + ' ' + $status)
}
Check 'replay-leaves-native-moveability-owned' ((PushAssignments $replay).Count -eq 0) $replay
Check 'tick-does-not-force-moveability' ((PushAssignments $tick).Count -eq 0) $tick
Check 'initial-replay-still-runs-native-flip' ($replay.Body.ToString().Contains('if (!target.IsFlipped)') -and $replay.Body.ToString().Contains('target.Flip((DungeonData.Direction)direction);')) $replay
Check 'replay-keeps-pose-and-index' ($replay.Body.ToString().Contains('MoveTableToWorldPosition(target, position);') -and $replay.Body.ToString().Contains('ReindexTableAfterMove(target);')) $replay
Check 'pose-reinitialize-preserves-moveability-ownership' ((PushAssignments $move).Count -eq 0 -and $move.Body.ToString().Contains('cover.specRigidbody.Reinitialize();')) $move
Check 'duplicate-and-own-push-ack-retained' ($handler.Body.ToString().Contains('revision == previous && !pendingTableFlips.ContainsKey(id)') -and $handler.Body.ToString().Contains('!ownPushAck && !TryApplyTableFlip(target, position, direction)')) $handler
Check 'normal-push-reporting-retained' ($clientPush.Body.ToString().Contains('SendTablePushReport(flip.Key, direction, revision, now);') -and $tick.Body.ToString().Contains('if (IsClient) TickClientTablePush(dt);')) $clientPush
Check 'host-push-pose-consumer-retained' ($hostPush.Body.ToString().Contains('MoveTableToWorldPosition(table, position);') -and $hostPush.Body.ToString().Contains('PublishTableFlip(table, (byte)connection.assignedSlot);')) $hostPush
Check 'fake-native-immediate-and-delay-branches' ($nativeModel.Body.ToString().Contains('if (DelayMoveable) moveableAt = Time.time + MoveableDelay;') -and $nativeModel.Body.ToString().Contains('else specRigidbody.CanBePushed = true;')) $nativeModel
Check 'fake-native-completion-uses-authored-delay' ($completionModel.Body.ToString().Contains('Time.time >= moveableAt') -and $completionModel.Body.ToString().Contains('specRigidbody.CanBePushed = true;')) $completionModel
Check 'focused-fixture-connected-to-main' ($main.Body.ToString().Contains('MoveabilityTests();')) $main
Check 'focused-fixture-covers-delay-and-newer-pose' ($focused.Body.ToString().Contains('delayed.DelayMoveable = true;') -and $focused.Body.ToString().Contains('Time.time = Time.unscaledTime = .999f;') -and $focused.Body.ToString().Contains('Pose(602, 2, 6, 0)')) $focused
Check 'focused-fixture-covers-late-first-pose-and-release' ($focused.Body.ToString().Contains('Pose(603, 9, 7, 0)') -and $focused.Body.ToString().Contains('late.moveableAt == 6f') -and $focused.Body.ToString().Contains('delayedClient.TickClientTablePush(1);')) $focused
Check 'existing-normal-pushability-assertion-retained' ($main.Body.ToString().Contains('Check(table.specRigidbody.CanBePushed, "replayed table remains pushable");')) $main
$methodNames = @('TableId', 'IsEnvironmentDirection', 'PublishTableFlip', 'HandleTableFlip', 'TryApplyTableFlip', 'TableWorldPosition', 'TablePushInReach', 'MoveTableToWorldPosition', 'TickHostTablePush', 'TickClientTablePush', 'SendTablePushReport', 'HandleClientTablePush')
$members = foreach ($name in $methodNames) { (Method $tree $name).ToString().Replace('EtgMultiplayerPlugin', 'Product') }
$prepared = $fixture + "`nnamespace TableTests { public partial class Product {`n" + ($members -join "`n") + "`n} }`n"
$preparedTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($prepared)
if (@($preparedTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PREPARED_SOURCE_SYNTAX_ERROR' }
$failed = @($rows | Where-Object { $_.status -eq 'FAIL' })
$expected = switch ($Variant) {
    'Baseline' { @('replay-leaves-native-moveability-owned', 'tick-does-not-force-moveability') }
    'WithReplayOverride' { @('replay-leaves-native-moveability-owned') }
    'WithTickOverride' { @('tick-does-not-force-moveability') }
    default { @() }
}
$accepted = if ($ExpectRegression) { $Variant -ne 'Candidate' -and (($failed.name | Sort-Object) -join '|') -ceq (($expected | Sort-Object) -join '|') } else { $failed.Count -eq 0 }
$null = New-Item -ItemType Directory -Path $output
if ($PrepareOnly) { [IO.File]::WriteAllText((Join-Path $output 'PreparedSource.cs'), $prepared) }
[ordered]@{
    issue = 587; variant = $Variant; baseline = $Baseline; checks = $rows.ToArray(); accepted = $accepted
    expectRegression = [bool]$ExpectRegression; preparedOnly = [bool]$PrepareOnly; extractedMethods = $methodNames.Count
    compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false
    limits = @('AST checks with exact controlled source negatives; no type binding or CLR execution.', 'Prepared source uses real table consumer and pose/report methods with existing explicit game/transport/native coroutine models.', 'TickEnvironment ownership is checked in its full AST, not run in the prepared table slice.', 'No Harmony, physics, native scheduler, transport timing, rendered pixels or dual-peer acceptance.')
} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
if (-not $accepted) { throw 'COFFIN_MOVEABILITY_STATIC_CHECK_FAILED' }
Write-Output ('PASS STATIC_ONLY checks=' + $rows.Count + ' failures=' + $failed.Count + ' variant=' + $Variant + ' output=' + $output)
