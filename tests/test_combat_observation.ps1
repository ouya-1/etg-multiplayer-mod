#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw $errors[0] }
$gate = $ast.Find({param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
    $node.Name -eq 'Assert-CombatObservationEvidence' }, $true)
. ([scriptblock]::Create($gate.Extent.Text))

$run = Join-Path (Split-Path -Parent $PSScriptRoot) ('build\combat-observation-test-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$receiptPath = Join-Path $run 'combat-result.json'
$logDirectory = New-Item -ItemType Directory -Force -Path (Join-Path $run 'BepInEx\plugins\etgm_logs')
$log = Join-Path $logDirectory.FullName 'etgm_pid42.log'
$receipt = [ordered]@{passed=$true; observationSeconds=65; observationElapsedSeconds=65.01;
    observationFloor=1; observationRoomEntered=$true; shots=3; contacts=1}
$begin = '12:00:00.000 PROBE-COMBAT-OBSERVATION begin'
$end = '12:01:05.015 PROBE-COMBAT-OBSERVATION end'
$profile = '12:00:10.000 PROFILE window=10.0s frames=300 worst=35ms'
$allocation = '12:00:10.000 ALLOC-ATTR role=host t=60.0 win=10.0s frames=300 modKB/f=1.0'
$windows = @($profile, $allocation) * 4
$checks = 0

function Check-Evidence([string]$Name, [string[]]$Lines, [string]$ExpectedFailure = '', [string]$Role = 'A') {
    $receipt | ConvertTo-Json | Set-Content -LiteralPath $receiptPath
    $Lines | Set-Content -LiteralPath $log
    try { $result = Assert-CombatObservationEvidence -Runtime $run -Role $Role -ProcessId 42 -Seconds 65 }
    catch {
        if (-not $ExpectedFailure -or -not $_.Exception.Message.StartsWith($ExpectedFailure)) { throw }
        $script:checks++
        return
    }
    if ($ExpectedFailure -or $result -ne "COMBAT-OBSERVATION role=$Role fullProfileWindows=3 fullAllocWindows=3") { throw "FAIL $Name" }
    $script:checks++
}

$complete = @($profile, $allocation, $begin) + $windows + @($end, $profile, $allocation)
Check-Evidence 'real format, exactly three full host windows' $complete
Check-Evidence 'client attribution' ($complete -replace 'role=host ', 'role=client ') -Role 'B'
Check-Evidence 'ignore warmup and post-end reports, exclude first partial' (@($profile, $begin) + $windows[1..7] + @($end, $profile)) 'COMBAT_OBSERVATION_WINDOWS_MISSING'
Check-Evidence 'missing end is not success' (@($begin) + $windows) 'COMBAT_OBSERVATION_WINDOWS_MISSING'
Check-Evidence 'ALLOC-ATTR must be from the observing role' $complete 'COMBAT_OBSERVATION_WINDOWS_MISSING' 'B'
Check-Evidence 'unrelated allocation messages are not windows' ($complete -replace 'ALLOC-ATTR role=host', 'ALLOC-ATTR probe self-test:') 'COMBAT_OBSERVATION_WINDOWS_MISSING'
foreach ($field in @('observationFloor', 'observationRoomEntered', 'shots', 'contacts', 'observationElapsedSeconds', 'passed')) {
    $original = $receipt[$field]
    $receipt[$field] = 0
    Check-Evidence "reject missing $field" $complete 'COMBAT_OBSERVATION_INCOMPLETE'
    $receipt[$field] = $original
}

foreach ($case in @(
    @{options=@('-Combat', '-CombatObservationSeconds', '59'); expected='ValidateRange|less than'},
    @{options=@('-CombatObservationSeconds', '65'); expected='requires two-role Combat'},
    @{options=@('-Combat', '-CombatObservationSeconds', '65', '-RoleCount', '3'); expected='requires two-role Combat'},
    @{options=@('-Combat', '-CombatObservationSeconds', '65', '-FloorProgression'); expected='requires two-role Combat'},
    @{options=@('-Combat', '-CombatObservationSeconds', '65', '-TimeoutSeconds', '65'); expected='requires two-role Combat'}
)) {
    $options = $case.options
    $output = & pwsh -NoProfile -NonInteractive -File $runner -CompileOnly @options 2>&1
    if ($LASTEXITCODE -eq 0 -or ($output -join "`n") -notmatch $case.expected) { throw "FAIL admission: $options`n$output" }
    $checks++
}
Write-Output "COMBAT-OBSERVATION TEST PASS checks=$checks $run"
