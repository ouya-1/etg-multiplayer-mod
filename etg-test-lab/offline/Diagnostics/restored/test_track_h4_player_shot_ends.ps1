#requires -Version 7.0
# Each process compiles and measures its own production projection in memory.
$ErrorActionPreference = 'Stop'
$cases = [ordered]@{
    R37A = 'test_r37_a_playershots.ps1'
    R39B = 'test_r39_b_playershots.ps1'
    R40B = 'test_r40_b_playershots.ps1'
}
$expected = 'failures=0 wire=255 compat=410 maxRows=240 admitted=235'
$passed = 0
foreach ($case in $cases.GetEnumerator()) {
    $path = Join-Path $PSScriptRoot ('../../Gameplay/' + $case.Value)
    $lines = @(& pwsh -NoProfile -File $path)
    $code = $LASTEXITCODE
    $lines
    if ($code -ne 0) { throw "$($case.Key) exited with code $code" }
    $summaries = @($lines -cmatch 'failures=')
    if ($summaries.Count -ne 1 -or $summaries[0] -cne "$($case.Key) $expected") {
        throw "$($case.Key) did not emit exactly one matching summary"
    }
    $passed++
}
if ($passed -ne 3) { throw "H4 player shot ends: $passed/3 passed" }
"H4 player shot ends: $passed/3 PASS"
