#requires -Version 7.0
# V8-H6: the file printed by each child is the only result for that run.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
. (Join-Path $project 'tools/test_input_index.ps1')
$authority = Join-Path $PSScriptRoot 'test_active_item_authority.ps1'
$stress = Join-Path $PSScriptRoot 'test_r2_active_items_sync_stress.ps1'

function Invoke-H6([string]$path, [string]$label, [string[]]$childArgs = @()) {
    $started = [datetime]::UtcNow
    $lines = @(& pwsh -NoProfile -File $path @childArgs 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    $results = @($lines -cmatch '^\[result\] file=')
    if ($exitCode -ne 0 -or $results.Count -ne 1) {
        $lines | Select-Object -Last 18 | Write-Host
        throw "$label exit=$exitCode result markers=$($results.Count)"
    }
    $file = Get-TestInputPlainItem $results[0].Substring('[result] file='.Length)
    if ($file.Name -cne 'result.json' -or $file.Directory.Parent.FullName -ine $project -or
        $file.Directory.Name -cnotmatch "^active-authority-$label-\d{8}-\d{6}-\d{3}-[a-f0-9]{8}$" -or
        $file.LastWriteTimeUtc -lt $started) { throw "$label stale or unexpected result: $file" }

    $r = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    if ($r.label -cne $label -or $r.runner -ine $authority -or $r.project -ine $project -or
        $r.output.dir -ine $file.DirectoryName -or $r.output.planned -ine $file.DirectoryName -or
        $r.exitPolicy.exit -ne 0 -or $r.failure -or $r.inputs.unreadable.Count -or
        $null -eq $r.pinProblems -or $r.pinProblems.Count -or $r.cleanup.status -cne 'CLEANED' -or
        !$r.root.created -or $r.cleanup.root -cne $r.root.planned -or (Test-Path -LiteralPath $r.root.planned)) {
        throw "$label failed evidence, pin or cleanup check: $file"
    }
    Write-Host "[$label] exit=$exitCode cleanup=$($r.cleanup.status) result=$($file.FullName)"
    return $r
}

function Assert-Run($report, $case, [bool]$mutant) {
    $name = $case.name
    $state = @($report.inputs.before | Where-Object { $_.full -like '*\EtgMultiplayerActiveEffectsState.cs' })
    if ($state.Count -ne 1 -or $case.command -notcontains $state[0].full -or
        $case.command -notcontains '-langversion:5' -or $case.compileExit -ne 0 -or
        $case.completed -ne $true -or $case.runExit -ne [int]$mutant) {
        throw "$name did not compile and finish with the expected exit code"
    }
    $log = Get-Content -LiteralPath (Join-Path $report.output.dir "$name.run.log")
    $summary = @($log -cmatch '^SUMMARY ')
    if ($summary.Count -ne 1 -or $summary[0] -cne $case.summary -or ($log -cmatch '^CRASH ')) {
        throw "$name missing, duplicate or inconsistent SUMMARY, or crash"
    }
    if ($report.label -ceq 'sync-stress') {
        if ($case.summary -cne 'SUMMARY groups=5 failures=0 nativeUnityExecution=false failed=' -or
            ($log -cmatch '^FAIL ') -or @($log -cmatch '^PASS ').Count -ne 5) { throw 'R2 group failure' }
        foreach ($group in 'deferred','host','heal','eviction','compaction') {
            if (!($log -cmatch "^PASS $group[:]")) { throw "R2 missing group: $group" }
        }
        return
    }

    if ($case.summary -cnotmatch '^SUMMARY checks=([1-9]\d*) failures=(\d+) nativeUnityExecution=false realAnswerDatagram=true(?: failed=(.+))?$') {
        throw "$name incomplete SUMMARY: $($case.summary)"
    }
    $checks = [int]$Matches[1]
    $failures = [int]$Matches[2]
    $names = [string]$Matches[3]
    $failed = @($log -cmatch '^FAIL ' -creplace '^FAIL ', '')
    if (@($log -cmatch '^PASS ').Count + $failed.Count -ne $checks -or
        $failures -ne $failed.Count -or ($failures -gt 0) -ne $mutant -or
        $names -cne ($failed -join ',') -or $names -cne ($case.failedCases -join ',')) {
        throw "$name wrong check or failure count: $($case.summary)"
    }
    if ($mutant) {
        if (!$case.targets.Count) { throw "$name has no named targets" }
        foreach ($target in $case.targets) {
            if ($failed -cnotcontains $target) { throw "$name missed target $target" }
        }
    }
}

# Keep the children's standard GUID scratch and result directories in this worktree.
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TEMP = $env:TMP = $project
    $safety = Invoke-H6 $authority 'safety-path' @('-SafetyPath')
    if ($safety.outcome -cne 'SAFETY_PATH_OK' -or $safety.controls.Count -lt 30 -or
        @($safety.controls | Where-Object { $_.ok -ne $true }).Count) { throw 'Safety controls failed' }

    $full = Invoke-H6 $authority 'current'
    $expected = @(
        'prototype-receipt-fixed-delay', 'prototype-receipt-before-movement', 'prototype-unrelated-movement',
        'reverted-ownership-check', 'reverted-recorded-replay', 'reverted-unproven-silence',
        'reverted-indeterminate-claim', 'reverted-unconfirmed-reclaim', 'reverted-shared-half-consumer',
        'reverted-stale-identity-delivery', 'reverted-unresolved-drop', 'reverted-application-gate',
        'reverted-refusal-is-announced',
        'reverted-retirement-window', 'reverted-retired-bit-check', 'reverted-retirement-age63',
        'reverted-retirement-floor-clear', 'reverted-retirement-rebind-clear', 'reverted-retirement-age-limit'
    )
    if ($full.outcome -cne 'PASS' -or $full.pins.retirementPolicy -cne 'retired-bits-64' -or
        $full.cases.Count -ne 20 -or $full.cases[0].name -cne 'current' -or $full.mutation.Count -ne 19) {
        throw 'Expected one current and 13 + 6 mutation cases'
    }
    Assert-Run $full $full.cases[0] $false
    foreach ($name in $expected) {
        $caseRows = @($full.cases | Where-Object name -CEQ $name)
        $mutationRows = @($full.mutation | Where-Object name -CEQ $name)
        if ($caseRows.Count -ne 1 -or $mutationRows.Count -ne 1 -or
            $mutationRows[0].compileExit -ne 0 -or $mutationRows[0].runExit -ne 1 -or !$mutationRows[0].completed -or
            $mutationRows[0].summary -cne $caseRows[0].summary -or
            ($mutationRows[0].failedCases -join ',') -cne ($caseRows[0].failedCases -join ',') -or
            ($mutationRows[0].targets -join ',') -cne ($caseRows[0].targets -join ',')) { throw "Mutation evidence: $name" }
        Assert-Run $full $caseRows[0] $true
    }
    Write-Host "[current] $($full.cases[0].summary) mutations=$($full.mutation.Count)/19"

    $r2 = Invoke-H6 $stress 'sync-stress'
    if ($r2.outcome -cne 'PASS' -or $r2.cases.Count -ne 1 -or $r2.cases[0].name -cne 'current' -or
        $r2.mutation.Count) { throw 'Expected the R2 stress case' }
    Assert-Run $r2 $r2.cases[0] $false
    Write-Host "[sync-stress] $($r2.cases[0].summary)"
    Write-Host "PASS V8-H6 controls=$($safety.controls.Count) current=1 mutations=19 stress=5 failures=0"
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
}
