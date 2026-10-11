$ErrorActionPreference = 'Stop'
$run = Join-Path $PSScriptRoot ('..\build\next-round\stutter-summary-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path (Join-Path $run 'A') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $run 'B') -Force | Out-Null
[IO.File]::WriteAllLines((Join-Path $run 'A\player.log'), @(
    'FRAME-STATS tag=A frames=1515 avgMs=68.45 p95Ms=20 maxMs=82435.78',
    'FRAME-STATS tag=A frames=100 avgMs=9 p95Ms=10 maxMs=40',
    'FRAME-STATS tag=D frames=100 avgMs=999 p95Ms=999 maxMs=999999'))
[IO.File]::WriteAllText((Join-Path $run 'B\player.log'), 'no frame statistics')
$out = Join-Path $run 'audited.csv'
$lines = @(& (Join-Path $PSScriptRoot 'summarize_stutter.ps1') -Run $run -OutputPath $out)
$rows = @(Import-Csv -LiteralPath $out)
$checks = [ordered]@{
    'single-known-end' = $rows.Count -eq 1 -and $rows[0].role -eq 'A'
    'pre-reset-peak-preserved' = [double]$rows[0].max -eq 82435.78
    'worst-window-not-last-window' = [double]$rows[0].p95 -eq 20
    'latest-fields-explicit' = $rows[0].frames -eq '100' -and [double]$rows[0].latestMax -eq 40
    'foreign-tag-rejected' = $rows[0].samples -eq '2'
    'missing-channel-disclosed' = @($lines | Where-Object { $_ -like '*role=B (no FRAME-STATS*' }).Count -eq 1
    'window-scope-disclosed' = $rows[0].scope -eq 'max-reported-windows;frames-and-avg-latest'
    'historical-summary-not-overwritten' = -not (Test-Path -LiteralPath (Join-Path $run 'stutter-summary.csv'))
}
foreach ($entry in $checks.GetEnumerator()) {
    if (-not $entry.Value) { throw "FAIL $($entry.Key)" }
    Write-Output "PASS $($entry.Key)"
}
Write-Output "STUTTER-SUMMARY-TEST $($checks.Count)/$($checks.Count) $run"
