$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\beholster-observer-selfcheck-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$observer = Join-Path $PSScriptRoot 'fixtures\boss-presentation-beholster-room\RealPlayBossPresentationBeholster.cs'
$fixture = Join-Path $PSScriptRoot 'beholster-observer-selfcheck\BeholsterObserverSelfCheck.cs'
if (-not (Test-Path -LiteralPath $observer -PathType Leaf)) { throw 'Observer source is missing.' }
if (-not (Test-Path -LiteralPath $fixture -PathType Leaf)) { throw 'Observer self-check fixture is missing.' }
$text = [IO.File]::ReadAllText($observer)
$begin = '// BEGIN BEHOLSTER OBSERVATION SUMMARY CONTRACT'
$end = '// END BEHOLSTER OBSERVATION SUMMARY CONTRACT'
$start = $text.IndexOf($begin, [StringComparison]::Ordinal)
$finish = $text.IndexOf($end, [StringComparison]::Ordinal)
if ($start -lt 0 -or $finish -le $start) { throw 'Observer summary contract markers are missing.' }
$contract = $text.Substring($start, $finish - $start + $end.Length)
$extracted = Join-Path $run 'BeholsterObservationSummaryContract.cs'
[IO.File]::WriteAllText($extracted, "using System;`r`n`r`n" + $contract + "`r`n")
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'csc.exe is missing.' }
$exe = Join-Path $run 'BeholsterObserverSelfCheck.exe'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw 'Observer self-check compilation failed.' }
$output = & $exe 2>&1 | Out-String
[IO.File]::WriteAllText((Join-Path $run 'result.log'), $output)
Write-Output $output.Trim()
if ($LASTEXITCODE -ne 0) { throw 'Observer self-check exited nonzero.' }
if (-not $output.Contains('OBSERVER_SELFCHECK PASS')) { throw 'Observer self-check did not PASS.' }
if (-not $output.Contains('failed=[]')) { throw 'Observer self-check reported failures.' }
if (-not $text.Contains('BeholsterObservationSummary.Build(values)')) { throw 'Observer summary is not wired to the contract.' }
foreach ($assignment in @('BeholsterObservation.N1 = summary[0]', 'BeholsterObservation.N2 = summary[1]', 'BeholsterObservation.N3 = summary[2]', 'BeholsterObservation.N4 = summary[3]', 'BeholsterObservation.N5 = summary[4]')) {
    if (-not $text.Contains($assignment)) { throw ("Observer summary assignment is missing: " + $assignment) }
}
$summaryLine = (($text.Substring(0, $text.IndexOf('private void SummarizeBeholsterObservation', [StringComparison]::Ordinal)) -split "`n").Count)
$contractLine = (($text.Substring(0, $text.IndexOf($begin, [StringComparison]::Ordinal)) -split "`n").Count)
Write-Output ("OBSERVER_OFFLINE PASS checked=" + ((Select-String -InputObject $output -Pattern 'checked=(\d+)').Matches[0].Groups[1].Value) + " failed=[]")
Write-Output ("OBSERVER_SOURCE location=tests/fixtures/boss-presentation-beholster-room/RealPlayBossPresentationBeholster.cs:" + $summaryLine + " contract:" + $contractLine)
@($observer, $fixture, $extracted, $PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
Write-Output ("OBSERVER_OFFLINE_EVIDENCE " + $run)