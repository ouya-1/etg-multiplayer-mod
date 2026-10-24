#Requires -Version 7.0
# Offline gate for the #80 room-variant matcher. Extracts BossFixtureRoomNameAccepted() from the shared
# harness (single source of truth - no copy can drift) and drives it with positive/negative samples.
# Negative control: the same tests must FAIL when the method body is forced to return true.
param([string]$Out = '')
$ErrorActionPreference = 'Stop'
$fixtureDir = $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $fixtureDir '../../..')).Path
$source = [IO.File]::ReadAllText((Join-Path $repoRoot 'tests/RealPlayBossPresentationFixture.cs'))
$needle = 'private bool BossFixtureRoomNameAccepted(string actual)'
$index = $source.IndexOf($needle, [StringComparison]::Ordinal)
if ($index -lt 0) { throw 'ROOM-VARIANT-GATE: matcher-not-found' }
$braceStart = $source.IndexOf('{', $index)
$depth = 0
$end = -1
for ($p = $braceStart; $p -lt $source.Length; $p++) {
    if ($source[$p] -eq '{') { $depth++ }
    elseif ($source[$p] -eq '}') { $depth--; if ($depth -eq 0) { $end = $p; break } }
}
if ($end -lt 0) { throw 'ROOM-VARIANT-GATE: matcher-brace-unbalanced' }
$method = $source.Substring($index, $end - $index + 1)
$method = $method.Replace('private bool BossFixtureRoomNameAccepted', 'public bool BossFixtureRoomNameAccepted')
function Build-Wrapper([string]$methodText) {
    $lines = $methodText -split "`n" | ForEach-Object { '    ' + $_ }
    return (@(
        'using System;'
        'public sealed class MatcherExcerpt'
        '{'
        '    public string BossFixtureRoomName = "";'
        '    public string BossFixtureRoomAllowed = "";'
        '    public string BossFixtureRoomPattern = "";'
        $lines
        '}'
    ) -join "`n")
}
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testsPath = Join-Path $fixtureDir 'room-variant-tests.cs.txt'
$work = Join-Path $env:TEMP ('room-variant-gate-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work -Force
function Invoke-MatcherCases([string]$matcherText, [string]$tag) {
    $m = Join-Path $work ('matcher-' + $tag + '.cs')
    $t = Join-Path $work ('tests-' + $tag + '.cs')
    $exe = Join-Path $work ('tests-' + $tag + '.exe')
    [IO.File]::WriteAllText($m, $matcherText, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($t, [IO.File]::ReadAllText($testsPath), [Text.UTF8Encoding]::new($false))
    $log = & $csc /nologo ('/out:' + $exe) $m $t 2>&1
    if (-not (Test-Path -LiteralPath $exe)) { throw ('ROOM-VARIANT-GATE: csc-failed-' + $tag + ' ' + ($log -join ' | ')) }
    $output = & $exe 2>&1
    return [pscustomobject]@{ Exit = $LASTEXITCODE; Output = @($output) }
}
$positive = Invoke-MatcherCases (Build-Wrapper $method) 'real'
$positive.Output | ForEach-Object { Write-Output ('  ' + $_) }
if ($positive.Exit -ne 0) { throw 'ROOM-VARIANT-GATE: positive-control-failed' }
$forced = [regex]::new('\{').Replace($method, '{ return true;', 1)
$negative = Invoke-MatcherCases (Build-Wrapper $forced) 'always-true'
if ($negative.Exit -eq 0) { throw 'ROOM-VARIANT-GATE: negative-control-not-red' }
$checks = @($positive.Output | Where-Object { $_ -like 'ok *' }).Count
Write-Output ('  neg-ok matcher-always-true | exit=' + $negative.Exit + ' rejected')
Write-Output ('ROOM-VARIANT-GATE-PASS checks=' + ($checks + 1) + ' failed=[] (positive=' + $checks + ', negative=1)')
Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue