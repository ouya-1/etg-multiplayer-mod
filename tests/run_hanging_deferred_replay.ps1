param(
    [Parameter(Mandatory)][string]$ReviewTool,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$Baseline = 'a3cf855f1efea9b1628e54c7c918e40182c8ba8b',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('Candidate', 'Baseline', 'WithoutHanging', 'FalseDispatchSuccess')][string]$Variant = 'Candidate',
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$repository = Split-Path -Parent $sourceRoot
$review = (Resolve-Path -LiteralPath $ReviewTool).Path
$parameters = (Get-Command -Name $review).Parameters
foreach ($parameter in @('SourceDirectory', 'OutputDirectory', 'PlanOnly', 'RetainCandidate')) {
    if (-not $parameters.ContainsKey($parameter)) { throw ('PR417_REVIEW_TOOL_REQUIRED_PARAMETER_' + $parameter) }
}
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) { throw 'FRESH_TEMP_OUTPUT_REQUIRED' }
$ancestor = $tempRoot
while ($ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_OUTPUT_ANCESTOR' }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$selection = [ordered]@{
    'EtgMultiplayerEnvironment.cs' = @('EnvironmentPacketSize', 'EnvironmentMinor', 'EnvironmentMajor', 'EnvironmentObject', 'EnvironmentTableSpawn', 'EnvironmentChest', 'EnvironmentTrap', 'EnvironmentAlive', 'EnvironmentBroken', 'EnvironmentSpawned', 'EnvironmentOpened', 'EnvironmentTriggered', 'EnvironmentColumn', 'EnvironmentColumnCracked', 'EnvironmentFlipDirectionOffset', 'EnvironmentIndexCapacity', 'EnvironmentReplaysPerFrame', 'EnvironmentReplayMaxAttempts', 'EnvironmentReplayGiveUpLogCap', 'EnvironmentReplayRetrySeconds', 'EnvironmentReplayAttemptWindowSeconds', 'EnvironmentTerminalReplayRetrySeconds', 'EnvironmentSourceState', 'EnvironmentState', 'EnvironmentReplayAllowed', 'DeferEnvironmentReplay', 'EnvironmentReplayEpisodeExhausted', 'EnvironmentReplayEpisodeClear', 'ClearPendingEnvironmentReplay', 'DrainEnvironmentReplays', 'HandleEnvironmentState', 'TryReplayEnvironmentState', 'CallHangingFall', 'FindHanging', 'FindTrap')
    'EtgMultiplayerEnvironmentColumns.cs' = @('IsColumnTerminalStatus')
    'EtgMultiplayerDragunBridge.cs' = @('EnvironmentDragunBridge')
}
$generated = [Collections.Generic.List[string]]::new()
$sourceMembers = [Collections.Generic.List[object]]::new()
foreach ($filename in $selection.Keys) {
    if ($Variant -eq 'Baseline') {
        $lines = @(& git -C $repository show ($Baseline + ':src/' + $filename))
        if ($LASTEXITCODE -ne 0) { throw ('BASELINE_SOURCE_UNREADABLE_' + $filename) }
        $text = $lines -join "`n"
    } else { $text = [IO.File]::ReadAllText((Join-Path $sourceRoot $filename)) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count -gt 0) { throw ('SOURCE_PARSE_ERROR_' + $filename) }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($name in $selection[$filename]) {
        $members = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -eq $name) -or ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -contains $name))
        })
        if ($members.Count -ne 1) { throw ('SOURCE_MEMBER_NOT_UNIQUE_' + $filename + '_' + $name) }
        $member = $members[0]
        $memberText = $member.ToString()
        if ($Variant -eq 'WithoutHanging' -and $name -eq 'TryReplayEnvironmentState') {
            $branch = @($member.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'kind == EnvironmentTrap' })
            if ($branch.Count -ne 1 -or -not $branch[0].Statement.ToString().Contains('FindHanging(id, position)')) { throw 'MUTATION_HANGING_BRANCH_UNAVAILABLE' }
            $memberText = $memberText.Replace($branch[0].Statement.ToString(), '{ BasicTrapController trap = FindTrap(id, position); if (trap == null) return false; try { replayingTrap = true; trap.Trigger(); return true; } finally { replayingTrap = false; } }')
        } elseif ($Variant -eq 'FalseDispatchSuccess' -and $name -eq 'CallHangingFall') {
            $needle = 'if (hanging == null) return false;'
            if (-not $memberText.Contains($needle)) { throw 'MUTATION_FALSE_DISPATCH_TARGET_UNAVAILABLE' }
            $memberText = $memberText.Replace($needle, 'if (hanging == null) return true;')
        }
        $declarations.Add($memberText)
        $sourceMembers.Add([ordered]@{ file = $filename; name = $name; line = $member.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    }
    $generated.Add("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nusing HarmonyLib;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($declarations -join "`n") + "`n} }`n")
}
$harness = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'HangingDeferredReplayTests.cs'))
$inputs = Join-Path $output 'inputs'
New-Item -ItemType Directory -Path $inputs | Out-Null
$fileIndex = 0
foreach ($projection in $generated) {
    [IO.File]::WriteAllText((Join-Path $inputs ('Projection' + $fileIndex + '.cs')), $projection, [Text.UTF8Encoding]::new($false))
    $fileIndex++
}
[IO.File]::WriteAllText((Join-Path $inputs 'HangingDeferredReplayTests.cs'), $harness, [Text.UTF8Encoding]::new($false))
$report = [ordered]@{ issue = 568; variant = $Variant; baseline = $Baseline; status = 'SOURCE_PREPARED_NOT_EXECUTED'; sourceMembers = $sourceMembers.ToArray(); compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false; retainedInputs = $inputs; limits = @('Exact selected product members and constants; Unity scene, identity derivation, engine time, native hanging fall and Harmony lookup are explicit test doubles.', 'No actual Harmony patch, transport, coroutine, movement, collision, damage, pixel visibility or native timing is executed.') }
if (-not $PrepareOnly) {
    if (@(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' }).Count -gt 0) { throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
    $plan = Join-Path $tempRoot ('etgm568-' + $Variant + '-plan-' + [guid]::NewGuid().ToString('N'))
    & $review -SourceDirectory $inputs -OutputDirectory $plan -PlanOnly
    $qualification = Get-Content -LiteralPath (Join-Path $plan 'result.json') -Raw | ConvertFrom-Json
    if (-not $qualification.ok) { throw 'CLR_INPUT_PLAN_FAILED' }
    if (@(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' }).Count -gt 0) { throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
    $build = Join-Path $tempRoot ('etgm568-' + $Variant + '-compile-' + [guid]::NewGuid().ToString('N'))
    & $review -SourceDirectory $inputs -OutputDirectory $build -RetainCandidate
    $qualification = Get-Content -LiteralPath (Join-Path $build 'result.json') -Raw | ConvertFrom-Json
    if (-not $qualification.ok) { throw 'CLR_FIXTURE_BUILD_FAILED' }
    $report.compilerInvoked = $true
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $build 'EtgMultiplayerMod.dll')))
    $entry = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run', [Reflection.BindingFlags]'Public,Static')
    $writer = [IO.StringWriter]::new()
    $original = [Console]::Out
    try { [Console]::SetOut($writer); $entry.Invoke($null, $null) | Out-Null }
    finally { [Console]::SetOut($original) }
    $report.clrProductExecuted = $true
    $report.transcript = $writer.ToString()
    $rows = @([regex]::Matches($report.transcript, '(?m)^CHECK ([a-z0-9-]+) (PASS|FAIL)\r?$'))
    $failed = @($rows | Where-Object { $_.Groups[2].Value -eq 'FAIL' } | ForEach-Object { $_.Groups[1].Value })
    $report.checks = $rows.Count
    $report.failures = $failed
    $report.planReport = Join-Path $plan 'result.json'
    $report.buildReport = Join-Path $build 'result.json'
    $report.retainedCandidate = Join-Path $build 'EtgMultiplayerMod.dll'
    $expectedNames = @('direct-original-entry', 'direct-dispatch-count', 'budget-parks-original-event', 'original-retry-deadline', 'budget-deferred-hanging-falls', 'deferred-retires-pending', 'same-revision-does-not-repeat', 'missing-target-keeps-pending', 'wrong-id-and-position-not-dispatched', 'unresolved-target-requeued', 'late-target-original-entry', 'late-target-clears-pending', 'ordinary-trap-original-trigger', 'ordinary-trap-original-scope', 'old-floor-keeps-native-idle', 'old-epoch-keeps-native-idle', 'unavailable-entry-not-confirmed', 'available-original-entry-retried', 'already-fallen-does-not-restart', 'normal-return-means-dispatch-only', 'original-episode-policy-unchanged')
    $expectedFailures = switch ($Variant) {
        'Baseline' { @('budget-deferred-hanging-falls', 'deferred-retires-pending', 'same-revision-does-not-repeat', 'late-target-original-entry', 'late-target-clears-pending', 'unavailable-entry-not-confirmed', 'available-original-entry-retried') }
        'WithoutHanging' { @('direct-original-entry', 'direct-dispatch-count', 'budget-deferred-hanging-falls', 'deferred-retires-pending', 'same-revision-does-not-repeat', 'late-target-original-entry', 'late-target-clears-pending', 'available-original-entry-retried', 'already-fallen-does-not-restart', 'normal-return-means-dispatch-only') }
        'FalseDispatchSuccess' { @('missing-target-keeps-pending', 'unresolved-target-requeued', 'late-target-original-entry', 'original-episode-policy-unchanged') }
        default { @() }
    }
    $names = @($rows | ForEach-Object { $_.Groups[1].Value })
    $matches = ($names -join '|') -ceq ($expectedNames -join '|') -and ($report.transcript -match ('SUMMARY checks=' + $expectedNames.Count + ' failures=' + $failed.Count))
    $accepted = $matches -and (($failed | Sort-Object) -join '|') -ceq (($expectedFailures | Sort-Object) -join '|')
    $report.expectedFailures = @($expectedFailures)
    $report.status = if ($accepted) { 'CLR_EXPECTED_RESULT_NOT_NATIVE' } else { 'CLR_RESULT_FAILED' }
    $report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output $report.transcript
    if (-not $accepted) { throw 'CLR_CHECKS_DID_NOT_MATCH' }
}
$report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
Write-Output ('RESULT ' + (Join-Path $output 'result.json') + ' ' + $report.status)
