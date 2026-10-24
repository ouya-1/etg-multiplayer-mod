#Requires -Version 7.0
# Offline self-check for the Bashellisk observation state machine (issue 85).
# Extracts the Unity-free block between the selfcheck-state markers from the observer file,
# compiles it with a synthetic frame-sequence driver and asserts that all five groups produce
# real values, plus negative controls where one key input is removed (must be reported, not 0).
param([string]$Out = '', [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$fixture = $PSScriptRoot
$observer = Join-Path $fixture 'RealPlayBossPresentationBashellisk.cs'
$driver = Join-Path $fixture 'BashelliskSelfCheck.cs'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ($Out) { $work = [IO.Path]::GetFullPath($Out) } else { $work = Join-Path $root ('build/lane-85-a2/offline-gates/selfcheck-' + $stamp) }
if (Test-Path -LiteralPath $work) { throw 'Self-check work directory must be fresh.' }
$null = New-Item -ItemType Directory -Path $work
$text = [IO.File]::ReadAllText($observer)
$start = $text.IndexOf('// >>> selfcheck-state')
$end = $text.IndexOf('// <<< selfcheck-state')
if ($start -lt 0 -or $end -lt 0 -or $end -le $start) { throw 'selfcheck-state markers missing from the observer.' }
$block = $text.Substring($start, $end - $start)
$stateFile = Join-Path $work 'state.g.cs'
$header = 'using System;' + [Environment]::NewLine + 'using System.Collections.Generic;' + [Environment]::NewLine + 'using System.Globalization;' + [Environment]::NewLine
[IO.File]::WriteAllText($stateFile, $header + 'public sealed partial class RealPlayProbe' + [Environment]::NewLine + '{' + [Environment]::NewLine + $block + [Environment]::NewLine + '}' + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath $driver -Destination (Join-Path $work 'BashelliskSelfCheck.cs')
$game = $null
$probe = $root
for ($i = 0; $i -lt 6 -and $probe; $i++) { if (Test-Path -LiteralPath (Join-Path $probe 'EtG_Data')) { $game = $probe; break }; $probe = Split-Path -Parent $probe }
if (-not $game) { throw 'Cannot locate the game root (EtG_Data).' }
$managed = Join-Path (Join-Path $game 'EtG_Data') 'Managed'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $work 'BashelliskSelfCheck.exe'
$args = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:exe', ('-out:' + $exe),
    ('-r:' + (Join-Path $managed 'mscorlib.dll')), ('-r:' + (Join-Path $managed 'System.dll')), ('-r:' + (Join-Path $managed 'System.Core.dll')),
    $stateFile, (Join-Path $work 'BashelliskSelfCheck.cs'))
$compile = (& $csc @args 2>&1 | Out-String)
$compileExit = $LASTEXITCODE
$positive = ''
$negative = ''
$positiveExit = 127
$negativeExit = 127
if ($compileExit -eq 0) {
    $positive = (& $exe 2>&1 | Out-String)
    $positiveExit = $LASTEXITCODE
    $negative = ''
    $negativeExit = 0
    foreach ($mode in @('--omit-pickups','--omit-segments','--omit-streams','--omit-fixture-health','--simulate-kill')) {
        $one = (& $exe $mode 2>&1 | Out-String)
        if ($LASTEXITCODE -ne 0) { $negativeExit = $LASTEXITCODE }
        $negative += ('[' + $mode + ']' + [Environment]::NewLine + $one)
    }
}
# --- mutation controls (minos): every clause of the death-evidence guard must be load-bearing ------
# Each mutant is generated on the fly from the SAME extracted state block (never committed, so there is
# exactly one source of truth), compiled into a throw-away exe, run, then the mutants are discarded.
#   M1-drop-health-conjunct : remove `HpAtLastSample > 0f &&` -> a run with NO health data is wrongly
#                             accepted (expect=reject, got hostDeath=0)        => CAUGHT when it turns 1
#   M2-force-true           : force the disjunction to true -> an evidence-free disappearance is
#                             wrongly accepted (expect=reject)                  => CAUGHT when it turns 1
#   M3-room-cleared-false   : neutralise the room branch -> the room-only case (health flat) is
#                             wrongly rejected (expect=accept)                   => CAUGHT when it turns 0
#   M4-health-drop-false    : neutralise the health-drop branch -> the hp-only case is wrongly
#                             rejected (expect=accept)                           => CAUGHT when it turns 0
$evidenceLine = 'bool evidence = HpAtLastSample > 0f && (roomCleared || healthDrop);'
$mutants = @(
    @{ id = 'M1-drop-health-conjunct'; expect = 'reject'; scenario = 'NOHEALTH'; replace = @($evidenceLine, 'bool evidence = (roomCleared || healthDrop);') },
    @{ id = 'M2-force-true';           expect = 'reject'; scenario = 'NOEV';     replace = @($evidenceLine, 'bool evidence = HpAtLastSample > 0f && (true);') },
    @{ id = 'M3-room-cleared-false';   expect = 'accept'; scenario = 'HOLDONLY'; replace = @('(roomCleared || healthDrop)', '(false || healthDrop)') },
    @{ id = 'M4-health-drop-false';    expect = 'accept'; scenario = 'HPONLY';   replace = @('(roomCleared || healthDrop)', '(roomCleared || false)') },
    @{ id = 'M5-accept-hijack';        expect = 'reject'; scenario = 'FULL';     breaks = $true; replace = @('if (!sample.Alive || sample.Hp <= 0f)', 'if (false)') },
    @{ id = 'M6-close-without-edge';   expect = 'reject'; scenario = 'NOEV';     replace = @('(DeathClosed ? "closed-by-death-edge" : "pending")', '"closed-by-death-edge"') },
    @{ id = 'M7-death-seconds-zero';   expect = 'accept'; scenario = 'FULL';     replace = @('DeathSeconds = ((HostRetired && RetireAt >= 0f) ? RetireAt : Now) - DeathEdgeAt;', 'DeathSeconds = 0f;') }
)
$mutantLines = @()
$mutantResults = @()
$caught = 0
$compiledCount = 0
$acceptIntact = 0
foreach ($mutant in $mutants) {
    $text = $block.Replace($mutant.replace[0], $mutant.replace[1])
    $changed = $text -ne $block
    $compiled = $false
    $verdict = $false
    $got = 'n/a'
    if ($compileExit -eq 0 -and $changed) {
        $mutantState = Join-Path $work ('state.' + $mutant.id + '.cs')
        $mutantExe = Join-Path $work ('selfcheck.' + $mutant.id + '.exe')
        [IO.File]::WriteAllText($mutantState, $header + 'public sealed partial class RealPlayProbe' + [Environment]::NewLine + '{' + [Environment]::NewLine + $text + [Environment]::NewLine + '}' + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
        $mutantArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:exe', ('-out:' + $mutantExe), ('-r:' + (Join-Path $managed 'mscorlib.dll')), ('-r:' + (Join-Path $managed 'System.dll')), ('-r:' + (Join-Path $managed 'System.Core.dll')), $mutantState, (Join-Path $work 'BashelliskSelfCheck.cs'))
        $compileText = (& $csc @mutantArgs 2>&1 | Out-String)
        $compiled = $LASTEXITCODE -eq 0
        if ($compiled) {
            $compiledCount++
            $out = (& $mutantExe 2>&1 | Out-String)
            $line = ($out -split [Environment]::NewLine | Where-Object { $_ -match ('SELFCHECK-' + $mutant.scenario + '-N4') } | Select-Object -First 1)
            if ($line -match 'hostDeath=1') { $got = 'hostDeath=1' } else { $got = 'hostDeath=0' }
            if (-not $mutant.breaks -and $out -match 'SELFCHECK-N4 hostDeath=1') { $acceptIntact++ }
            if ($mutant.id -eq 'M5-accept-hijack') { $verdict = $out -match 'SELFCHECK-N4 hostDeath=0' }
            elseif ($mutant.id -eq 'M7-death-seconds-zero') { $verdict = -not ($out -match 'SELFCHECK-NOTES .*death=4\.0') }
            elseif ($mutant.id -eq 'M6-close-without-edge') { $verdict = $out -match 'SELFCHECK-NOEV-NOTES .*deathChain=closed-by-death-edge' }
            elseif ($mutant.expect -eq 'reject') { $verdict = $got -eq 'hostDeath=1' } else { $verdict = $got -eq 'hostDeath=0' }
        } else { $got = 'compile-failed' }
    }
    if ($verdict) { $caught++ }
    $verdictText = if ($verdict) { 'CAUGHT' } else { 'NOT-CAUGHT' }
    $compiledText = if ($compiled) { 'true' } else { 'false' }
    $mutantLines += ('MUTANT ' + $mutant.id + ' compiled=' + $compiledText + ' verdict=' + $verdictText + ' expect=' + $mutant.expect + ' got=' + $got)
    $mutantResults += [ordered]@{ id = $mutant.id; compiled = $compiled; verdict = $verdictText; expect = $mutant.expect; got = $got; scenario = $mutant.scenario }
}
foreach ($line in $mutantLines) { Write-Output $line }
Write-Output ('OBSERVATION-GATE-MUTANTS checked=' + $mutants.Count + ' caught=' + $caught + ' compiled=' + $compiledCount)
$acceptRequired = $mutants.Count - @($mutants | Where-Object { $_.breaks }).Count
$mutantsPassed = ($caught -eq $mutants.Count) -and ($compiledCount -eq $mutants.Count) -and ($acceptIntact -eq $acceptRequired)
$status = 'FAIL'
if ($compileExit -eq 0 -and $positiveExit -eq 0 -and $negativeExit -eq 0 -and $positive -match 'SELFCHECK-PASS' -and $negative -match 'SELFCHECK-NEG-PASS' -and $mutantsPassed) { $status = 'PASS' }
function Find-StateLine([string]$text, [string]$needle) { $i = $text.IndexOf($needle); if ($i -lt 0) { return -1 }; return (($text.Substring(0, $i) -split "`n").Count) }
$stateFile = 'tests/fixtures/boss-presentation-ammoconda-room/RealPlayBossPresentationBashellisk.cs'
$edgeLine = Find-StateLine $block 'bool evidence = HpAtLastSample > 0f'
$closeLine = Find-StateLine $block 'if (ClosedStages) return;'
$stageLine = Find-StateLine $block 'DeathClosed = HostDeath;'
$assertions = @(
    [ordered]@{ token = 'hp-only-accepted';            kind = 'boolean'; expect = 'death edge accepted with health drop only'; source = ($stateFile + ':' + $edgeLine) },
    [ordered]@{ token = 'hold-only-accepted';          kind = 'boolean'; expect = 'death edge accepted with room-cleared only'; source = ($stateFile + ':' + $edgeLine) },
    [ordered]@{ token = 'no-evidence-rejected';        kind = 'boolean'; expect = 'no death edge without health or room evidence'; source = ($stateFile + ':' + $edgeLine) },
    [ordered]@{ token = 'no-health-data-rejected';     kind = 'boolean'; expect = 'no death edge when no health was ever sampled'; source = ($stateFile + ':' + $edgeLine) },
    [ordered]@{ token = 'death-closed-by-edge';        kind = 'boolean'; expect = 'death stage closes on the accepted edge'; source = ($stateFile + ':' + $stageLine) },
    [ordered]@{ token = 'death-pending-without-edge';  kind = 'boolean'; expect = 'death stage stays pending without an edge'; source = ($stateFile + ':' + $stageLine) },
    [ordered]@{ token = 'close-reason-loop-exit';      kind = 'boolean'; expect = 'normal close records closeReason=loop-exit'; source = ($stateFile + ':' + $closeLine) },
    [ordered]@{ token = 'fallback-labelled';           kind = 'boolean'; expect = 'fallback close records closeReason=wallclock-fallback'; source = ($stateFile + ':' + $closeLine) },
    [ordered]@{ token = 'killed-window-not-closed';    kind = 'boolean'; expect = 'torn-down window reports stageSeconds=null and MISSING(close)'; source = ($stateFile + ':' + $closeLine) },
    [ordered]@{ token = 'OBSERVATION-GATE-MUTANTS';    kind = 'count';   expect = 'checked==caught==compiled==acceptIntact'; source = 'selfcheck.ps1:mutants' }
)
$result = [ordered]@{
    schema = 1
    gate = 'observer-selfcheck'
    status = $status
    compileExit = $compileExit
    compileOutput = ($compile -split [Environment]::NewLine | Where-Object { $_ -match 'error CS' })
    positiveExit = $positiveExit
    positiveOutput = ($positive -split [Environment]::NewLine | Where-Object { $_ -match 'SELFCHECK-|OBSERVATION-GATE-CHECKS' })
    negativeExit = $negativeExit
    negativeOutput = ($negative -split [Environment]::NewLine | Where-Object { $_ -match 'SELFCHECK-|OBSERVATION-GATE-CHECKS' })
    assertions = $assertions
    mutants = [ordered]@{ checked = $mutants.Count; caught = $caught; compiled = $compiledCount; acceptIntact = $acceptIntact; acceptRequired = $acceptRequired; results = $mutantResults }
    workDirectory = $work
    nativeExecution = $false
    builtAt = (Get-Date -Format 'o')
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $work 'selfcheck.json') -Encoding utf8NoBOM
[pscustomobject]$result | ConvertTo-Json -Depth 5
if ($status -ne 'PASS') { Write-Output $compile; Write-Output $positive; Write-Output $negative; exit 1 }
exit 0
