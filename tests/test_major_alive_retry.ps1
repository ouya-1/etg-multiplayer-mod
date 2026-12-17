param(
    [string]$Repository = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = '646808fe620a549cfff1ee36b60d5e9ea1789b71',
    [ValidateSet('Candidate', 'Baseline', 'WithoutMajorDispatch')][string]$Variant = 'Candidate',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $Repository).Path
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
if ($Variant -eq 'Baseline') {
    # Only the frozen pre-split control uses this top-level object path.
    $lines = @(& git --no-optional-locks -C $root show ($Baseline + ':src/EtgMultiplayerEnvironment.cs'))
    if ($LASTEXITCODE -ne 0) { throw 'BASELINE_SOURCE_UNREADABLE' }
    $source = $lines -join "`n"
} else { $source = & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source (Join-Path $root 'src') -Domain Environment }
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count -gt 0) { throw 'PRODUCT_SOURCE_SYNTAX_ERROR' }
function Method([string]$name) {
    $methods = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name })
    if ($methods.Count -ne 1) { throw ('SOURCE_METHOD_NOT_UNIQUE_' + $name) }
    return $methods[0]
}
$drain = Method 'DrainEnvironmentReplays'
$majorBranch = @($drain.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'status == EnvironmentAlive && kind == EnvironmentMajor' })
if ($majorBranch.Count -ne 1) { throw 'MAJOR_ALIVE_BRANCH_NOT_UNIQUE' }
$majorText = $majorBranch[0].Statement.ToString()
if ($Variant -eq 'WithoutMajorDispatch') { $majorText = 'done = true;' }
$retryBranches = @($drain.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Statement.ToString().Contains('EnvironmentReplayEpisodeExhausted(id)') })
if ($retryBranches.Count -ne 1) { throw 'RETRY_BRANCH_NOT_UNIQUE' }
$retry = $retryBranches[0]
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$condition, $method) {
    $status = if ($condition) { 'PASS' } else { 'FAIL' }
    $rows.Add([ordered]@{ name = $name; status = $status; line = $method.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    Write-Output ('CHECK ' + $name + ' ' + $status)
}
Check 'failed-major-alive-requeues' ($retry.Condition.ToString() -eq '!done' -and $retry.Statement.ToString().Contains('else DeferEnvironmentReplay(id, packet);')) $drain
Check 'major-alive-uses-existing-hp-dispatch' ($majorText.Contains('done = TryReplayMajorHitPoints(id,') -and $majorText.Contains('BitConverter.ToSingle(packet, 28)')) $drain
Check 'plain-alive-still-needs-no-dispatch' ($majorBranch[0].Else.Statement.ToString().Contains('status == EnvironmentAlive') -and $majorBranch[0].Else.Statement.ToString().Contains('done = true;')) $drain
Check 'original-episode-giveup-retained' ($retry.Statement.ToString().Contains('EnvironmentReplayEpisodeExhausted(id)') -and $retry.Statement.ToString().Contains('environmentReplaysGaveUp++;') -and $retry.Statement.ToString().Contains('EnvironmentReplayEpisodeClear(id);')) $drain
Check 'original-terminal-backoff-retained' ($retry.Statement.ToString().Contains('IsColumnTerminalStatus(kind, status)') -and $retry.Statement.ToString().Contains('pendingEnvironmentReplayAt[id] = Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds;')) $drain
Check 'successful-dispatch-clears-episode' ($retry.Else.Statement.ToString() -eq 'EnvironmentReplayEpisodeClear(id);') $drain
Check 'world-and-drain-budget-retained' ($drain.Body.ToString().Contains('pendingEpoch != sessionEpoch || pendingFloor != myFloor') -and $drain.Body.ToString().Contains('budget--;')) $drain
$defer = Method 'DeferEnvironmentReplay'
# The two-argument retry still uses the normal delay: readyForUpdate defaults to false.
$normalDelay = if ($Variant -eq 'Baseline') {
    $defer.Body.ToString().Contains('Time.unscaledTime + EnvironmentReplayRetrySeconds')
} else {
    $defer.ParameterList.ToString().Contains('bool readyForUpdate = false') -and
        $defer.Body.ToString().Contains('pendingEnvironmentReplayAt[id] = Time.unscaledTime + (readyForUpdate ? 0f : EnvironmentReplayRetrySeconds);')
}
Check 'original-retry-inputs-retained' ($defer.Body.ToString().Contains('pendingEnvironmentReplays[id] = (byte[])packet.Clone();') -and $normalDelay -and $defer.Body.ToString().Contains('pendingEnvironmentReplayAttempts[id] = replayAttempts + 1;') -and $defer.Body.ToString().Contains('pendingEnvironmentReplayFirstAt[id] = Time.unscaledTime;')) $defer
$hp = Method 'TryReplayMajorHitPoints'
Check 'hp-remains-original-native-path' ($hp.Body.ToString().Contains('if (target == null) return false;') -and $hp.Body.ToString().Contains('float delta = major.HitPoints - hitPoints;') -and $hp.Body.ToString().Contains('major.ApplyDamage(delta, Vector2.zero, false, false, true);')) $hp
$handler = Method 'HandleEnvironmentState'
Check 'new-revision-replaces-old-pending' ($handler.Body.ToString().Contains('ClearPendingEnvironmentReplay(id);') -and $handler.Body.ToString().Contains('if (unchecked((int)(revision - old.revision)) <= 0)')) $handler
$fixture = [IO.File]::ReadAllText((Join-Path $root 'tests/EnvironmentTerminalReplayTests.cs'))
$fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture)
if (@($fixtureTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count -gt 0) { throw 'FIXTURE_SOURCE_SYNTAX_ERROR' }
$focused = @($fixtureTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'TestMajorAliveRetry' })
$main = @($fixtureTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'Main' })
if ($focused.Count -ne 1 -or $main.Count -ne 1) { throw 'FOCUSED_FIXTURE_ENTRY_NOT_UNIQUE' }
Check 'focused-case-wired-to-main' ($main[0].Body.ToString().Contains('TestMajorAliveRetry();')) $focused[0]
Check 'focused-case-covers-failed-drain-and-late-target' ($focused[0].Body.ToString().Contains('test.DrainEnvironmentReplays(1);') -and $focused[0].Body.ToString().Contains('test.pendingEnvironmentReplayAttempts[1] == 2') -and $focused[0].Body.ToString().Contains('test.targetReady = true;') -and $focused[0].Body.ToString().Contains('test.appliedHp == 12') -and $focused[0].Body.ToString().Contains('plain.calls == 0') -and $focused[0].Body.ToString().Contains('Exhaust(EnvironmentMajor, EnvironmentAlive)')) $focused[0]
$failed = @($rows | Where-Object { $_.status -eq 'FAIL' })
$expected = switch ($Variant) { 'Baseline' { @('failed-major-alive-requeues') } 'WithoutMajorDispatch' { @('major-alive-uses-existing-hp-dispatch') } default { @() } }
$accepted = if ($ExpectRegression) { $Variant -ne 'Candidate' -and (($failed.name | Sort-Object) -join '|') -ceq (($expected | Sort-Object) -join '|') } else { $failed.Count -eq 0 }
[ordered]@{ issue = 576; variant = $Variant; baseline = $Baseline; checks = $rows.ToArray(); accepted = $accepted; expectRegression = [bool]$ExpectRegression; compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false; limits = @('AST/source checks and controlled source negatives only, not product behavior execution.', 'The prepared fixture has fake native lookup/HP boundaries; it has not run, and this checker does not execute it.', 'No Harmony installation, transport, actual scene objects, damage callbacks, rendering or native timing is tested.') } | ConvertTo-Json -Depth 7
if (-not $accepted) { throw 'MAJOR_ALIVE_STATIC_SOURCE_CHECK_FAILED' }
Write-Output ('PASS STATIC_ONLY checks=' + $rows.Count + ' failures=' + $failed.Count + ' variant=' + $Variant)
