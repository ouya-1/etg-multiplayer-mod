#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$fixture = Join-Path $project ('build\generation-log-analysis-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $fixture
$analyzer = Join-Path $PSScriptRoot 'analyze_generation_logs.ps1'
$clientLog = Join-Path $fixture 'client.log'

function Check([bool]$Condition, [string]$Label) {
    if (-not $Condition) { throw "FAIL $Label" }
}
function Window([string]$Role, [int]$Seed, [string]$Layout, [string]$Items = '') {
    $suffix = if ($Items) { '' } else { ' detail=omitted' }
    "[Info : fixture] FLOOR-FINGERPRINT end=$Role floor=$Seed scene=test seed=$Seed index=0 foyer=0 loading=0 rooms=8 layout=$Layout"
    "[Info : fixture] GEN-DIAG end=$Role floor=$Seed scene=test seed=$Seed closed=ready flow=test reads=4 distinct=2 seq=12345678 layout=$Layout inputs=[stats=test]$suffix"
    if ($Items) { "[Info : fixture] GEN-READS end=$Role floor=$Seed #0 $Items" }
}
function Analyze([string]$Name, [string[]]$HostLines) {
    $hostLog = Join-Path $fixture "$Name-host.log"
    $report = Join-Path $fixture $Name
    $HostLines | Set-Content -LiteralPath $hostLog -Encoding utf8
    & $analyzer -HostLog $hostLog -ClientLog $clientLog -OutputDirectory $report | Out-Null
    $report
}
function Reject([string]$Name, [string[]]$HostLines, [string]$Expected) {
    try { $null = Analyze $Name $HostLines }
    catch {
        if (-not $_.Exception.Message.StartsWith($Expected, [StringComparison]::Ordinal)) { throw }
        return
    }
    throw "FAIL $Name accepted invalid diagnostics"
}

$hostLines = @(
    Window 'host' 101 'AABBCC01'
    Window 'host' 102 'AABBCC02'
    Window 'host' 103 'AABBCC03' 'F:stable=1; P:FLAG:TEST=1=0'
)
@(
    Window 'client' 101 'DDEEFF01'
    Window 'client' 102 'AABBCC02' 'F:stable=1; P:FLAG:TEST=1=1'
    Window 'client' 103 'AABBCC03' 'F:stable=1; P:FLAG:TEST=1=1'
) | Set-Content -LiteralPath $clientLog -Encoding utf8

$profile = $env:USERPROFILE
try {
    $env:USERPROFILE = $fixture
    $report = Analyze 'valid' $hostLines
    $sessions = (Get-Content -LiteralPath (Join-Path $report 'comparison-summary.json') -Raw | ConvertFrom-Json).sessions
    Check ($sessions.Count -eq 3) 'all three seeds paired'
    $quiet, $mixed, $detailed = $sessions
    Check ($quiet.host.detailsOmitted -and $quiet.client.detailsOmitted -and -not $quiet.sameLayout -and
        $quiet.host.fingerprint.layout -eq 'AABBCC01' -and $quiet.client.fingerprint.layout -eq 'DDEEFF01') 'quiet still compares fingerprints'
    Check ($mixed.sameLayout -and $mixed.host.detailsOmitted -and $mixed.host.distinct -eq 2 -and
        -not $mixed.client.detailsOmitted -and $mixed.client.recordedItems -eq 2) 'mixed retains each side capture state'
    foreach ($session in @($quiet, $mixed)) {
        $rows = Get-Content -LiteralPath (Join-Path $report "$($session.seed)-read-comparison.json") -Raw
        Check (-not $session.readDetailsCompared -and $null -eq $session.differentPrerequisites -and
            $session.counts.Count -eq 0 -and $rows.Trim() -ceq '[]') 'omitted details do not become equal or one-sided differences'
    }
    $rows = Get-Content -LiteralPath (Join-Path $report '103-read-comparison.json') -Raw | ConvertFrom-Json
    Check ($detailed.sameLayout -and $detailed.readDetailsCompared -and $detailed.differentPrerequisites -eq 1 -and
        $rows[0].key -ceq 'F:stable' -and $rows[0].status -ceq 'same-observed-values' -and
        $rows[1].key -ceq 'P:FLAG:TEST=1' -and $rows[1].status -ceq 'different-observed-values') 'legacy detailed comparisons unchanged'

    Reject 'unmarked-missing' ($hostLines -replace ' detail=omitted$', '') 'Incomplete diagnostics:'
    Reject 'truncated-marker' ($hostLines -replace 'detail=omitted$', 'detail=omitte') 'Malformed generation summary'
    Reject 'truncated-details' ($hostLines -replace '; P:FLAG:TEST=1=0$', '') 'Incomplete diagnostics: host 103'
    Reject 'inconsistent-marker' ($hostLines -replace '(seed=103 .*inputs=\[stats=test\])$', '$1 detail=omitted') 'Unexpected GEN-READS'
    Reject 'quiet-fingerprint-mismatch' ($hostLines -replace 'layout=AABBCC01 inputs=', 'layout=00000001 inputs=') 'Missing/mismatched non-foyer fingerprint:'
} finally {
    $env:USERPROFILE = $profile
}
Write-Output "GENERATION-LOG-ANALYSIS PASS pairedSeeds=3 rejectedCases=5 $fixture"
