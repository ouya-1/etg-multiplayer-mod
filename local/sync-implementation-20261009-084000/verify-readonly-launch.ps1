param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$ledger = $PSScriptRoot
$project = Split-Path (Split-Path $ledger -Parent) -Parent
$out = Join-Path $ledger ('readonly-launch-verification-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$checks = [Collections.Generic.List[string]]::new()
$identities = [Collections.Generic.List[object]]::new()
function Check([bool]$ok, [string]$name) {
    if (-not $ok) { throw "VERIFICATION_FAILED: $name" }
    $checks.Add($name)
}
function Hash([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
function Read([string]$path) {
    $f = Get-Item -LiteralPath $path
    $identities.Add([ordered]@{ path=$f.FullName; size=$f.Length; sha256=(Hash $f.FullName) })
    Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
}
$report = [ordered]@{ status='FAIL'; nativeIsolationProven=$false; launched=0; productChanged=$false }
try {
    $before = Read (Join-Path $ledger 'readonly-launch-before-matched-20261010-190426-442/result.json')
    $after = Read (Join-Path $ledger 'readonly-launch-after-20261010-190506-790/result.json')
    Check ($before.checks -eq 8 -and $before.failures -eq 2 -and $after.checks -eq 8 -and $after.failures -eq 0) 'matched eight cases: two failures to zero'
    Check (($before.cases.name -join '|') -ceq ($after.cases.name -join '|')) 'matched case identities'
    $expectedFailures = @('call-requested-True-authorized-True', 'prelaunch-requested-True-authorized-True')
    Check ((@($before.cases | Where-Object { -not $_.pass }).name -join '|') -ceq ($expectedFailures -join '|')) 'only authorized live bypass fails before'
    foreach ($run in @($before, $after)) {
        Check ($run.launched -eq 0 -and -not $run.nativeUnityExecution -and -not $run.formalSaveAccess) 'fixture has no game or formal save access'
        Check ($run.inputs.Count -eq 4) 'four frozen fixture inputs'
        foreach ($input in $run.inputs) { Check ((Hash $input.frozen) -eq $input.sha256) "frozen input $($input.frozen)" }
    }
    foreach ($input in $after.inputs) { Check ((Hash $input.path) -eq $input.sha256) "current input $($input.path)" }
    Check (@($after.cases | Where-Object { $_.resourceReached -ne 0 }).Count -eq 0) 'all paths stop before resource allocation'
    $bypass = $before.cases | Where-Object name -eq 'prelaunch-requested-True-authorized-True'
    Check ($bypass.error -eq 'UNIT_RESOURCE_BOUNDARY_REACHED' -and $bypass.resourceReached -eq 1) 'before counterexample reaches resource boundary'
    $legacy = Read (Join-Path $project 'build/native-storage-launch-block-20261010-191205-754/summary.json')
    Check ($legacy.checks -eq 17 -and $legacy.failures -eq 0 -and $legacy.mutationCount -eq 3 -and ($legacy.mutations -join '|') -ceq 'missing-launch-call|inverted-launch-block|whole-tree-seeding' -and $legacy.launchedProcesses -eq 0 -and -not $legacy.realFormalSaveAccess) 'seventeen-case legacy gate regression and three mutants'
    $native = Join-Path $project 'build/real-play-20261010-190954-998'
    $compile = Read (Join-Path $native 'result.json')
    Check ($compile.status -eq 'COMPILE_ONLY' -and $compile.launched -eq 0 -and -not $compile.saveChangesAllowed -and -not $compile.failure) 'actual runner compile only with immutable formal saves'
    $formal = Read (Join-Path $native 'formal-files-after.json')
    Check ($formal.Count -eq 5 -and @($formal | Where-Object { -not $_.unchanged -or $_.before -ne $_.after }).Count -eq 0) 'five formal files unchanged'
    $save = Read (Join-Path $native 'save-after-audit.json')
    Check ($save.readOnly -and -not $save.error -and $save.failures.Count -eq 0 -and $save.changed.Count -eq 0 -and $save.missing.Count -eq 0 -and $save.added.Count -eq 0 -and $save.metadataChanged.Count -eq 0) 'formal save contents and observed metadata unchanged'
    $process = Read (Join-Path $native 'process-finalization.json')
    Check ($process.processes.Count -eq 0 -and $process.failures.Count -eq 0) 'no owned game process'
    $build = Read (Join-Path $ledger 'build-authored-audio-lifecycle-20261010-1810/result.json')
    Check ($build.sources.Count -eq 281 -and $build.compileExit -eq 0) 'V44 real API source set'
    foreach ($source in $build.sources) { Check ((Hash $source.path) -eq $source.sha256) "unchanged product $($source.path)" }
    Check ((Hash $build.artifact.path) -eq $build.artifact.sha256) 'V44 candidate DLL unchanged'
    $oldProtection = Read (Join-Path $ledger 'protection-checkpoint-v44-final.json')
    $protection = Read (Join-Path $ledger 'protection-readonly-launch-20261010-1913.json')
    Check ($protection.checked -eq 27275 -and $protection.violations.Count -eq 92) 'historical protection cardinality'
    Check ($oldProtection.violations.Count -eq 92 -and @(Compare-Object $oldProtection.violations $protection.violations -Property path,before,after -CaseSensitive).Count -eq 0) 'exact historical protection violations, no new violation'
    $report.status = 'PASS'
} catch {
    $report.error = $_.Exception.ToString()
} finally {
    $report.checks = @($checks)
    $report.identities = @($identities)
    Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'verify-readonly-launch.ps1')
    $report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    Write-Output "$($report.status) checks=$($checks.Count) $out"
}
if ($report.status -ne 'PASS') { throw $report.error }
