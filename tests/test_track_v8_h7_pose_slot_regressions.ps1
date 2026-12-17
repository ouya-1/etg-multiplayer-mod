#requires -Version 7.0
# Each fixture owns its compiler scratch and process (R12A also uses Add-Type).
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../tools/test_input_index.ps1')
$cases = @(
    @{ File='test_r7_blanks_sync.ps1'; Label='R7_BLANKS_SYNC'
       Summary='native=false network=false'
       Warm='PASS warm stream + blocked host/client schedulers: 16000 cycles, 0 B' }
    @{ File='test_r9_b_session.ps1'; Label='R9_B_SESSION'
       Summary='warm=10000 allocatedBytes=0 wire=255 compat=410 native=false network=false' }
    @{ File='test_r11_a_world.ps1'; Label='R11A'
       Summary='warm=8192 allocatedBytes=0 wire=255 compat=410 slotBytes=68 nativeUnityExecution=false network=false' }
    @{ File='test_r12_a_babydragun.ps1'; Label='PASS R12A'
       Summary='wire=255 compat=410 offline=true'
       Warm='warm iterations=8192 allocatedBytes=0 (21 parts, retries/ACK, 466+626 B definitions)' }
    @{ File='test_r12_b_blanks.ps1'; Label='R12_B_BLANKS'
       Summary='old=6c75d684 mixedRejected=2/2 warm=10000 allocatedBytes=0 wire=255 sharedFixtureCompat=410 native=false network=false' }
)
$passed = 0
foreach ($case in $cases) {
    $path = (Get-TestInputPlainItem (Join-Path $PSScriptRoot $case.File)).FullName
    $lines = @(pwsh -NoProfile -File $path)
    $exitCode = $LASTEXITCODE
    $lines
    if ($exitCode -ne 0) { throw "$($case.File) exit=$exitCode" }
    $summary = '^' + [regex]::Escape($case.Label) + ' checks=[1-9][0-9]* failures=0 ' + [regex]::Escape($case.Summary) + '$'
    $dual = $case.Label -eq 'PASS R12A'
    $expected = if ($dual) { 2 } else { 1 }
    $reports = @($lines -cmatch '\bchecks=')
    if ($reports.Count -ne $expected -or @($reports -cnotmatch $summary).Count) {
        throw "$($case.File) missing or invalid result"
    }
    if ($case.Warm) {
        $warm = [array]::IndexOf($lines, $case.Warm)
        if ($warm -lt 0 -or @($lines -ceq $case.Warm).Count -ne 1) { throw "$($case.File) warm allocation check" }
        if ($dual -and ($warm -eq 0 -or $lines[$warm-1] -cne $reports[0] -or $lines[$warm+1] -cne $reports[1])) {
            throw 'Expected Framework pass, CoreCLR measurement, CoreCLR pass'
        }
    }
    $passed++
}
"V8-H7 PASS $passed/5 failures=0 allocatedBytes=0"
