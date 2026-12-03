param(
    [string]$Repository = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = '61ef437afaf32cb2b76213d1fa1c7e898d865c1e',
    [ValidateSet('Candidate', 'Baseline', 'OnlyConsumer', 'OnlyRetry')][string]$Variant = 'Candidate',
    [switch]$ExpectRegression,
    [switch]$PrepareOnly,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-major-hp-completion-' + [guid]::NewGuid().ToString('N')))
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
$trees = @{}
foreach ($relative in @('EtgMultiplayerEnvironment.cs', 'EtgMultiplayerEnvironmentColumns.cs', 'EtgMultiplayerDragunBridge.cs')) {
    $source = if ($Variant -eq 'Baseline') {
        (@(& git -C $root show ($Baseline + ':src/' + $relative))) -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $root ('src/' + $relative))) }
    if ($Variant -eq 'Baseline' -and $LASTEXITCODE -ne 0) { throw 'BASELINE_SOURCE_UNREADABLE' }
    if ($relative -eq 'EtgMultiplayerEnvironment.cs') {
        if ($Variant -eq 'OnlyConsumer') {
            if (-not $source.Contains('if (!done)')) { throw 'RETRY_MUTATION_TARGET_MISSING' }
            $source = $source.Replace('if (!done)', 'if (!done && status != EnvironmentAlive)')
        } elseif ($Variant -eq 'OnlyRetry') {
            if (-not $source.Contains('return major.IsDestroyed || major.HitPoints <= hitPoints;')) { throw 'COMPLETION_MUTATION_TARGET_MISSING' }
            $source = $source.Replace('return major.IsDestroyed || major.HitPoints <= hitPoints;', 'return true;')
        }
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PRODUCT_SYNTAX_ERROR' }
    $trees[$relative] = $tree
}
function Method([string]$file, [string]$name) {
    $matches = @($trees[$file].GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($matches.Count -ne 1) { throw ('METHOD_NOT_UNIQUE_' + $name) }
    return $matches[0]
}
$consumer = Method 'EtgMultiplayerEnvironment.cs' 'TryReplayMajorHitPoints'
$handler = Method 'EtgMultiplayerEnvironment.cs' 'HandleEnvironmentState'
$drain = Method 'EtgMultiplayerEnvironment.cs' 'DrainEnvironmentReplays'
$defer = Method 'EtgMultiplayerEnvironment.cs' 'DeferEnvironmentReplay'
$episode = Method 'EtgMultiplayerEnvironment.cs' 'EnvironmentReplayEpisodeExhausted'
$body = $consumer.Body.ToString()
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$condition, $method) {
    $status = if ($condition) { 'PASS' } else { 'FAIL' }
    $rows.Add([ordered]@{ name = $name; status = $status; line = $method.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    Write-Output ('CHECK ' + $name + ' ' + $status)
}
Check 'hp-completion-after-native-damage' ($body.Contains('return major.IsDestroyed || major.HitPoints <= hitPoints;') -and $body.IndexOf('major.ApplyDamage(') -lt $body.IndexOf('return major.IsDestroyed || major.HitPoints <= hitPoints;')) $consumer
Check 'native-five-arguments-preserved' ($body.Contains('major.ApplyDamage(delta, Vector2.zero, false, false, true);')) $consumer
Check 'missing-and-destroyed-semantics-preserved' ($body.Contains('if (target == null) return false;') -and $body.Contains('if (major.IsDestroyed) return true;')) $consumer
Check 'already-reached-hp-does-no-work' ($body.Contains('float delta = major.HitPoints - hitPoints;') -and $body.Contains('if (delta <= 0f) return true;')) $consumer
Check 'replay-flag-finally-preserved' ($body.Contains('replayingEnvironment = true;') -and $body.Contains('finally') -and $body.Contains('replayingEnvironment = false;')) $consumer
Check 'initial-hp-failure-is-enqueued' ($handler.Body.ToString() -match 'if \(!TryReplayMajorHitPoints\(id, position, hitPoints(?:, indexed)?\)\) DeferEnvironmentReplay\(id, packet\);') $handler
Check 'failed-major-alive-drain-requeues' ($drain.Body.ToString().Contains('if (!done)') -and $drain.Body.ToString().Contains('else DeferEnvironmentReplay(id, packet);') -and $drain.Body.ToString().Contains('done = TryReplayMajorHitPoints(id,')) $drain
Check 'ordinary-alive-has-no-work' ($drain.Body.ToString().Contains('else if (status == EnvironmentAlive) done = true;')) $drain
$revisionGate = @($handler.Body.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'unchecked((int)(revision - old.revision)) <= 0'
})
Check 'duplicate-returns-before-pending-clear' ($revisionGate.Count -eq 1 -and $revisionGate[0].Statement.ToString().Contains('return;') -and $handler.Body.ToString().IndexOf('revision - old.revision') -lt $handler.Body.ToString().IndexOf('ClearPendingEnvironmentReplay(id);')) $handler
Check 'defer-copies-packet-and-scope' ($defer.Body.ToString().Contains('pendingEnvironmentReplays[id] = (byte[])packet.Clone();') -and $defer.Body.ToString().Contains('pendingEnvironmentReplayEpoch[id] = sessionEpoch;') -and $defer.Body.ToString().Contains('pendingEnvironmentReplayFloor[id] = myFloor;')) $defer
$elapsedGate = if ($Variant -eq 'Baseline') { '<=' } else { '>=' }
Check 'existing-episode-and-terminal-backoff-preserved' ($episode.Body.ToString().Contains('if (attempts < EnvironmentReplayMaxAttempts) return false;') -and $episode.Body.ToString().Contains("return Time.unscaledTime - first $elapsedGate EnvironmentReplayAttemptWindowSeconds;") -and $drain.Body.ToString().Contains('Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds')) $episode
$fixtureSource = [IO.File]::ReadAllText((Join-Path $root 'tests/MajorHitPointsCompletionTests.cs'))
$fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixtureSource)
if (@($fixtureTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'FIXTURE_SYNTAX_ERROR' }
$trees['fixture'] = $fixtureTree
$main = Method 'fixture' 'Main'
$boundaryCases = Method 'fixture' 'TestNativeBoundaryCompletion'
$spawnCases = Method 'fixture' 'TestSpawnDelayAndDuplicates'
$policyCases = Method 'fixture' 'TestSupersessionAndPolicy'
Check 'focused-cases-connected-to-main' ($main.Body.ToString().Contains('TestNativeBoundaryCompletion();') -and $main.Body.ToString().Contains('TestSpawnDelayAndDuplicates();') -and $main.Body.ToString().Contains('TestSupersessionAndPolicy();')) $main
Check 'fixture-models-noop-and-target-threshold' ($boundaryCases.Body.ToString().Contains('!test.TryReplayMajorHitPoints(1, Vector2.zero, 0)') -and $boundaryCases.Body.ToString().Contains('test.target.enabled = false;') -and $boundaryCases.Body.ToString().Contains('partial model change does not reach target')) $boundaryCases
Check 'fixture-models-real-chest-sprite-values' ($spawnCases.Body.ToString().Contains('new int[] { 2, 22, 47 }') -and $spawnCases.Body.ToString().Contains('new int[] { 17, 38, 58 }')) $spawnCases
Check 'fixture-covers-duplicates-and-original-policy' ($spawnCases.Body.ToString().Contains('Object.ReferenceEquals(queued, test.pendingEnvironmentReplays[1])') -and $policyCases.Body.ToString().Contains('test.sessionEpoch++') -and $policyCases.Body.ToString().Contains('test.myFloor++') -and $policyCases.Body.ToString().Contains('exhausted ordinary episode stops after the minimum time')) $policyCases
$methods = @('TryReplayMajorHitPoints', 'EnvironmentReplayAllowed', 'DeferEnvironmentReplay', 'EnvironmentReplayEpisodeExhausted', 'EnvironmentReplayEpisodeClear', 'ClearPendingEnvironmentReplay', 'DrainEnvironmentReplays', 'HandleEnvironmentState')
$fieldNames = @('EnvironmentPacketSize', 'EnvironmentMinor', 'EnvironmentMajor', 'EnvironmentObject', 'EnvironmentTableSpawn', 'EnvironmentChest', 'EnvironmentTrap', 'EnvironmentAlive', 'EnvironmentBroken', 'EnvironmentSpawned', 'EnvironmentOpened', 'EnvironmentTriggered', 'EnvironmentColumn', 'EnvironmentColumnCracked', 'EnvironmentFlipDirectionOffset', 'EnvironmentSourceState', 'EnvironmentIndexCapacity', 'EnvironmentReplayMaxAttempts', 'EnvironmentTerminalReplayRetrySeconds', 'EnvironmentReplayAttemptWindowSeconds', 'EnvironmentReplayGiveUpLogCap', 'EnvironmentReplaysPerFrame', 'EnvironmentReplayRetrySeconds')
$members = [Collections.Generic.List[string]]::new()
foreach ($name in $fieldNames + @('EnvironmentDragunBridge')) {
    $file = if ($name -eq 'EnvironmentDragunBridge') { 'EtgMultiplayerDragunBridge.cs' } else { 'EtgMultiplayerEnvironment.cs' }
    $fields = @($trees[$file].GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -gt 0
    })
    if ($fields.Count -ne 1) { throw ('FIELD_NOT_UNIQUE_' + $name) }
    $members.Add($fields[0].ToString())
}
foreach ($name in $methods) { $members.Add((Method 'EtgMultiplayerEnvironment.cs' $name).ToString()) }
$members.Add((Method 'EtgMultiplayerEnvironmentColumns.cs' 'IsColumnTerminalStatus').ToString())
$fixtureMethods = @($fixtureTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] } | ForEach-Object { $_.Identifier.ValueText })
Check 'prepared-fixture-extracts-real-consumer-and-dispatchers' (@($fixtureMethods | Where-Object { $methods -contains $_ }).Count -eq 0 -and $members.Count -eq 33) $consumer
$prepared = $fixtureSource + "`npartial class MajorHitPointsCompletionTests {`n" + ($members -join "`n") + "`n}`n"
$preparedTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($prepared)
if (@($preparedTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PREPARED_SOURCE_SYNTAX_ERROR' }
$failed = @($rows | Where-Object { $_.status -eq 'FAIL' })
$expected = switch ($Variant) {
    'Baseline' { @('hp-completion-after-native-damage', 'failed-major-alive-drain-requeues') }
    'OnlyConsumer' { @('failed-major-alive-drain-requeues') }
    'OnlyRetry' { @('hp-completion-after-native-damage') }
    default { @() }
}
$accepted = if ($ExpectRegression) { $Variant -ne 'Candidate' -and (($failed.name | Sort-Object) -join '|') -ceq (($expected | Sort-Object) -join '|') } else { $failed.Count -eq 0 }
$null = New-Item -ItemType Directory -Path $output
if ($PrepareOnly) { [IO.File]::WriteAllText((Join-Path $output 'PreparedSource.cs'), $prepared) }
[ordered]@{
    issue = 585; variant = $Variant; baseline = $Baseline; checks = $rows.ToArray(); accepted = $accepted
    expectRegression = [bool]$ExpectRegression; preparedOnly = [bool]$PrepareOnly; extractedMembers = $members.Count
    compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false
    limits = @('AST/source checks and exact controlled source negatives only.', 'Prepared source extracts real consumer, handler and drain; native object/lookup/scene/time and unrelated consumers are explicit models.', 'No compiler, CLR execution, Harmony installation, transport, native spawn, damage, rendering or timing acceptance.')
} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
if (-not $accepted) { throw 'MAJOR_HP_COMPLETION_STATIC_CHECK_FAILED' }
Write-Output ('PASS STATIC_ONLY checks=' + $rows.Count + ' failures=' + $failed.Count + ' variant=' + $Variant + ' output=' + $output)
