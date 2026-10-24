#Requires -Version 7.0
# Offline self-check for the #93 Advanced Dragun room observer (no game, no native, no deployment).
# 1) statically verifies the driver binds N1..N5 into the shared observation, keeps status INCOMPLETE,
#    has no PASS branch, no not-implemented marker and no spawn/warp/teleport tokens;
# 2) extracts the Unity-free observer block, compiles it with csc together with observation-harness.cs.txt,
#    and runs synthetic fact sets so every field has a minimum case plus missing-field negative controls.
param([string]$Out = '')
$ErrorActionPreference = 'Stop'
$fixtureDir = $PSScriptRoot
$driverPath = Join-Path $fixtureDir 'RealPlayBossPresentationAdvancedDragun.cs'
$harnessPath = Join-Path $fixtureDir 'observation-harness.cs.txt'
$config = Get-Content -LiteralPath (Join-Path $fixtureDir 'fixture.json') -Raw | ConvertFrom-Json
$driver = [IO.File]::ReadAllText($driverPath)
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
foreach ($field in @('N1', 'N2', 'N3', 'N4', 'N5')) {
    Check ('binds-' + $field) ($driver -match ('AdvancedDragunObservation\.' + $field + '\s*=')) 'observer assignment present'
}
Check 'status-never-pass' (-not ($driver -match 'AdvancedDragunObservation\.status\s*=\s*"PASS')) 'no PASS status assignment'
Check 'status-incomplete' ($driver -match 'INCOMPLETE\(') 'status stays INCOMPLETE'
Check 'logs-each-field' ((@('N1', 'N2', 'N3', 'N4', 'N5') | Where-Object { $driver -match ('"ADVDRAGUN-' + $_ + ' "') }).Count -eq 5) 'per-field log lines'
Check 'no-not-implemented-marker' (-not ($driver -match 'not-implemented|not implemented')) 'no not-implemented marker (harness-level assertion)'
Check 'no-direct-spawn-tokens' (-not ($driver -match 'AIActor\s*\.\s*Spawn\s*\(') -and -not ($driver -match '\.\s*WarpToPoint\s*\(') -and -not ($driver -match 'Teleport\s*\(')) 'read-only driver'
Check 'identity-testId' ($driver.Contains('"' + [string]$config.testId + '"')) 'driver binds fixture testId'
Check 'identity-issue' ($driver.Contains('issue = ' + [int]$config.issue)) 'driver binds issue'
Check 'identity-guid' ($driver.Contains([string]$config.bossGuid)) 'driver binds bossGuid'
Check 'identity-floor' ($driver.Contains('targetFloor = ' + [int]$config.targetFloor)) 'driver binds target floor'
Check 'identity-room' ($driver.Contains([string]$config.expectedRoom.name)) 'driver binds expected room'
$begin = $driver.IndexOf('// ================= pure-observer:begin')
$end = $driver.IndexOf('// ================= pure-observer:end')
Check 'block-markers' ($begin -ge 0 -and $end -gt $begin) ('begin=' + $begin + ' end=' + $end)
if ($begin -lt 0 -or $end -le $begin) { throw 'pure-observer markers missing' }
$block = $driver.Substring($begin, $end - $begin)
$blockCode = (($block -split "`r?`n") | Where-Object { $_ -notmatch '^\s*//' }) -join "`n"
foreach ($forbidden in @('UnityEngine', 'Dungeonator', 'AIActor', 'MonoBehaviour', 'GameObject')) {
    Check ('block-pure-' + $forbidden) (-not $blockCode.Contains($forbidden)) 'no engine types inside the pure block (comments ignored)'
}
if (-not $Out) { $Out = Join-Path ([IO.Path]::GetTempPath()) ('advanced-dragun-observation-gate-' + [guid]::NewGuid().ToString('N')) }
$outDir = [IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$source = Join-Path $outDir 'gate.cs'
$exe = Join-Path $outDir 'gate.exe'
$parts = @('using System;', 'using System.Collections.Generic;', '', 'public sealed class RealPlayProbeStub', '{', $block, '}', [IO.File]::ReadAllText($harnessPath))
[IO.File]::WriteAllText($source, ($parts -join [Environment]::NewLine), [Text.UTF8Encoding]::new($false))
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Check 'csc-present' (Test-Path -LiteralPath $csc -PathType Leaf) $csc
$compileLog = Join-Path $outDir 'compile.log'
& $csc /nologo /nowarn:1591 /target:exe /out:$exe $source > $compileLog 2>&1
$compileCode = $LASTEXITCODE
$compileText = (Get-Content -LiteralPath $compileLog -Raw) -as [string]
Check 'compile' ($compileCode -eq 0) ('exit=' + $compileCode + ' log=' + ($compileText -replace '\s+', ' ').Trim())
$runText = ''
$runCode = -1
if ($compileCode -eq 0) { $runText = (& $exe 2>&1 | Out-String); $runCode = $LASTEXITCODE }
$passLine = ($runText -split "`n" | Where-Object { $_ -match '^OBSERVATION-GATE-(PASS|FAIL)' } | Select-Object -First 1)
$passText = if ($null -eq $passLine) { '' } else { ([string]$passLine).Trim() }
$checked = 0; $fieldFailures = -1
if ($passLine -match 'checked=(\d+)') { $checked = [int]$Matches[1] }
if ($passLine -match 'failed=(\[\]|\d+)') { $fieldFailures = if ($Matches[1] -eq '[]') { 0 } else { [int]$Matches[1] } }
Check 'harness-ran' ($runCode -eq 0) ('exit=' + $runCode)
Check 'harness-pass-line' ($passText -match '^OBSERVATION-GATE-PASS') $passText
Check 'harness-no-failures' ($fieldFailures -eq 0) ('failed=' + $fieldFailures)
Check 'harness-min-checks' ($checked -ge 12) ('checked=' + $checked)
$status = if ($failed.Count) { 'FAIL' } else { 'PASS' }
$result = [ordered]@{ schema = 1; status = $status; driver = 'tests/fixtures/boss-presentation-advanced-dragun-room/RealPlayBossPresentationAdvancedDragun.cs'; harness = 'tests/fixtures/boss-presentation-advanced-dragun-room/observation-harness.cs.txt'; checks = $checks.Count; failedChecks = @($failed); harnessChecked = $checked; harnessFailures = $fieldFailures; harnessPassLine = $passText; rows = $checks }
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $outDir 'observation-gate.json') -Encoding utf8NoBOM
Write-Output ('OBSERVATION-GATE-CHECKS checked=' + $checks.Count + ' failed=[' + ($failed -join ',') + ']')
if ($compileText) { Write-Output ('OBSERVATION-GATE-COMPILE ' + ($compileText -replace '\s+', ' ').Trim()) }
if ($runText) { Write-Output $runText.Trim() } else { Write-Output 'OBSERVATION-GATE-HARNESS-OUTPUT-EMPTY' }
if ($failed.Count) { exit 1 }
exit 0