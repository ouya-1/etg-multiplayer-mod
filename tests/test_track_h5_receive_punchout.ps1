#requires -Version 7.2
# The two in-memory C# fixtures must each start with a fresh type table.
$ErrorActionPreference = 'Stop'
$cases = [ordered]@{
    'test_plan_2363_udp_recv_backlog.ps1' = '^PASS #2363 C#5 75ms x260: peak pending \d+ -> \d+; max modeled heartbeat RTT \d+ -> \d+ms; reliable=260 ACK=260 handshake=20 heartbeat=20 missing=0; overflow=0 maxWork=\d+us maxReads=\d+$'
    'test_plan_2366_punchout_timing.ps1' = '^PASS #2366 C# 5: input/timing, skipped-frame replacement, >50ms, bounds, cleanup, protocol 255/410; 4800 quiet stub ticks \(reused args, no details, summaries or logging\): 0 current-thread managed bytes allocated$'
}
$passed = 0
foreach ($case in $cases.GetEnumerator()) {
    $lines = @(pwsh -NoProfile -File (Join-Path $PSScriptRoot $case.Key))
    $code = $LASTEXITCODE
    $lines
    if ($code -eq 0 -and $lines.Count -eq 1 -and $lines[0] -cmatch $case.Value) {
        ++$passed
    } else {
        Write-Warning "$($case.Key) exited $code; expected one complete PASS summary."
    }
}
if ($passed -ne 2) { throw "Track H5: $passed/2 PASS" }
"Track H5 receive/punchout: $passed/2 PASS"
