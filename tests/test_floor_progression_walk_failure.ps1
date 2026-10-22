#requires -Version 7.0
# #245 lane-245-a1 offline harness: extraction-compile of the walk-failure helpers from
# tests/RealPlayFloorProgressionInstance.cs, executed against fake IEnumerators and the frozen
# fixture lines. Follows tests/test_fullrun_navigation.ps1: regex extraction -> composite partial
# class -> Framework csc -langversion:5 -> assertions -> mutants must be rejected. No game launch.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith('G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lane-245-a1\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Out must be an explicit fresh child of the main-tree evidence root build/lane-245-a1/.'
}
if (Test-Path -LiteralPath $Out) { throw 'Out must be a fresh directory.' }
$null = New-Item -ItemType Directory -Path $Out
$inputs = Join-Path $Out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$newline = [string][char]10
$fpiPath = Join-Path $PSScriptRoot 'RealPlayFloorProgressionInstance.cs'
$testsPath = Join-Path $PSScriptRoot 'FloorProgressionWalkFailureTests.cs'
$fixtures = Join-Path $PSScriptRoot 'fixtures/floor-progression-failure'
foreach ($name in @('RealPlayFloorProgressionInstance.cs', 'FloorProgressionWalkFailureTests.cs')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputs $name)
}
foreach ($name in @('room-walk-1010.log.txt', 'room-walk-1310.log.txt', 'fallback-1230.log.txt')) {
    Copy-Item -LiteralPath (Join-Path $fixtures $name) -Destination (Join-Path $inputs $name)
}

$body = [IO.File]::ReadAllText($fpiPath)
$methodNames = @(
    'ProgressionWalkKind', 'ProgressionKeyAt', 'ProgressionValue', 'ProgressionReadLogTail',
    'ProgressionLastLogLine', 'ProgressionPumpStep', 'PumpProgression', 'ProgressionLastPosition'
)
$extracted = @()
foreach ($name in $methodNames) {
    $pattern = '(?ms)^    (?:private|public) [^\r\n]*\b' + [regex]::Escape($name) + '\([^)]*\).*?^    \}'
    $matches = [regex]::Matches($body, $pattern)
    if ($matches.Count -ne 1) { throw ("Method extraction mismatch: " + $name + " count=" + $matches.Count) }
    $extracted += $matches[0].Value
}
$header = 'using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Text; public partial class RealPlayProbe {'
$trailer = '}'
$composed = $header + $newline + ($extracted -join $newline) + $newline + $trailer
$composedPath = Join-Path $inputs 'Extracted-WalkFailure.cs'
[IO.File]::WriteAllText($composedPath, $composed, [Text.UTF8Encoding]::new($false))

# Static invariants that keep the extraction honest.
$failures = New-Object System.Collections.Generic.List[string]
function Assert-Check($condition, [string]$name) {
    if (-not $condition) { $failures.Add($name); Write-Host ('ASSERT-FAIL ' + $name) }
}
Assert-Check ($body.Contains('catch (TimeoutException timeout)')) 's0-catch-timeout-only'
Assert-Check ($body.Contains('throw;')) 's0-pump-rethrows'
Assert-Check (-not $body.Contains('catch (TimeoutException) { }')) 's0-no-swallow-catch'
Assert-Check ($body.Contains('FileShare.ReadWrite')) 's0-fileshare-readwrite'
Assert-Check ($body.Contains('yield return PumpProgression(WalkCombatRoute(')) 's0-approach-pump'
Assert-Check ($body.Contains('yield return PumpProgression(WalkFullRunBossExitRoute(')) 's0-exit-pump'

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) { throw 'Framework csc not found.' }
$exe = Join-Path $Out 'walk-failure-tests.exe'
$compileOutput = @(& $csc -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $composedPath $testsPath 2>&1)
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
    $compileOutput | Out-Host
    throw 'Baseline extraction compile failed.'
}
$runOutput = @(& $exe $inputs 2>&1)
$baselineExit = $LASTEXITCODE
$runOutput | Out-Host
Assert-Check ($baselineExit -eq 0) 's1-baseline-exit-zero'
Assert-Check (($runOutput -join $newline).Contains('PASS floor-progression walk failure assertions')) 's1-baseline-pass-line'

# ------------------------------------------------------------------ mutants (must be rejected)
$mutants = @(
    @{ name = 'm01-kind-room-walk'; old = 'StartsWith("Combat native room walk ", StringComparison.Ordinal)'; new = 'StartsWith("no-such-prefix", StringComparison.Ordinal)' },
    @{ name = 'm02-drop-nested-push'; old = 'if (nested != null) { stack.Push(nested); continue; }'; new = 'if (nested != null) { continue; }' },
    @{ name = 'm03-kind-detail'; old = 'return "walk-room-deadline";'; new = 'return "walk-room-deadline-mutated";' },
    @{ name = 'm04-drop-pop'; old = 'if (!moved) { stack.Pop(); continue; }'; new = 'if (!moved) { return false; }' },
    @{ name = 'm05-drop-value'; old = 'next = current;'; new = 'next = null;' },
    @{ name = 'm06-drop-callback'; old = 'if (onTimeout != null) onTimeout(timeout);'; new = 'if (false) onTimeout(timeout);' }
)
$mutantResults = @()
foreach ($mutation in $mutants) {
    if (-not $composed.Contains($mutation.old)) { $failures.Add('s2-mutant-pattern-missing:' + $mutation.name); continue }
    $mutantText = $composed.Replace($mutation.old, $mutation.new)
    if ($mutantText -eq $composed) { $failures.Add('s2-mutant-no-change:' + $mutation.name); continue }
    $mutantSource = Join-Path $Out ($mutation.name + '.cs')
    [IO.File]::WriteAllText($mutantSource, $mutantText, [Text.UTF8Encoding]::new($false))
    $mutantExe = Join-Path $Out ($mutation.name + '.exe')
    $mutantCompile = @(& $csc -nologo -utf8output -codepage:65001 -langversion:5 "-out:$mutantExe" $mutantSource $testsPath 2>&1)
    $compileExit = $LASTEXITCODE
    $mutantExit = -1
    if ($compileExit -eq 0 -and (Test-Path -LiteralPath $mutantExe)) {
        $mutantRun = @(& $mutantExe $inputs 2>&1)
        $mutantExit = $LASTEXITCODE
    }
    $rejected = ($compileExit -ne 0) -or ($mutantExit -ne 0)
    Assert-Check $rejected ('s2-mutant-rejected:' + $mutation.name)
    $mutantResults += [ordered]@{ name = $mutation.name; compileExit = $compileExit; runExit = $mutantExit; rejected = $rejected }
}

# ------------------------------------------------------------------ manifest + summary
$manifest = @()
foreach ($file in (Get-ChildItem -LiteralPath $inputs -File | Sort-Object Name)) {
    $manifest += [ordered]@{ name = $file.Name; bytes = $file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'source-manifest.json') -Encoding utf8NoBOM
$summary = [ordered]@{
    schema = 1
    mode = 'FloorProgressionWalkFailureOffline'
    nativeUnityExecution = $false
    methods = @($methodNames)
    baselineExit = $baselineExit
    mutants = @($mutantResults)
    failures = @($failures)
    passed = ($failures.Count -eq 0)
    completedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
}
$summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'summary.json') -Encoding utf8NoBOM
if ($failures.Count -gt 0) {
    Write-Host ('FAILED ' + $failures.Count + ' check(s); see ' + (Join-Path $Out 'summary.json'))
    exit 1
}
Write-Host ('PASS floor-progression walk failure offline; summary=' + (Join-Path $Out 'summary.json'))
exit 0
