#requires -Version 7.0
<#
.SYNOPSIS
    #267 offline regression: GoopBaselineRoomId must not call the null-dereferencing
    DungeonData.GetRoomFromPosition path with a cell that has no room, must keep every
    resolvable cell's room id byte-identical, and must keep its fallback warning/计数 bounded
    (at most one line per cut, parentRoom==null stays silent).

.DESCRIPTION
    The runner extracts GoopBaselineRoomId from the product source verbatim and compiles it
    against tests/GoopBaselineRoomGuardTests.cs, whose DungeonData doubles mirror the
    decompiled bodies: GetRoomFromPosition is "this[pos].parentRoom" (NullReferenceException
    on the generator's null void-band cells, IndexOutOfRange outside the grid) and
    CheckInBounds is the decompiled bounds check.  No Unity reference, no native execution,
    no game process.

    Default is the fixed expectation and is only valid for the H1+H2(+H3) candidate:
    behaviour checks pass (including the per-cut warning throttle and parentRoom==null being
    silent), static assertions pass, four text-level negative controls are caught, and
    GoopWire.cs/Protocol.cs blobs (plus Revision=138) are unchanged; Goop.cs is re-anchored
    positively by tests/test_goop_host_request_budget.ps1 since #256 owns it.  A source
    without the bounded-warning fields is refused as a final green (H1-only is an
    intermediate control at most).

    -ExpectUnfixed runs the same fixture against a frozen pre-fix source: the void-band and
    out-of-bounds cases must reproduce NullReferenceException / IndexOutOfRangeException and
    the static guard assertions must fail.

.EXAMPLE
    pwsh -NoProfile -File tests/test_goop_baseline_room_guard.ps1
    pwsh -NoProfile -File tests/test_goop_baseline_room_guard.ps1 -SourceFile <d704767 冻结副本> -ExpectUnfixed
    pwsh -NoProfile -File tests/test_goop_baseline_room_guard.ps1 -SourceFile <candidate.cs> -Fixture <fixture.cs> -OutputDirectory <dir>
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$SourceFile = '',
    [string]$Fixture = '',
    [string]$OutputDirectory = '',
    [string]$BaseCommit = 'd7047677b4fc4f1eca3db2ebc2a18b82acbf93c7',
    [switch]$ExpectUnfixed,
    [int]$ExpectedChecks = 34
)

$ErrorActionPreference = 'Stop'
$nl = [Environment]::NewLine

function Resolve-RepoRoot([string]$given) {
    if ($given) { return (Resolve-Path -LiteralPath $given).Path }
    $parent = Split-Path -Parent $PSScriptRoot
    foreach ($candidate in @($parent, $PSScriptRoot)) {
        if (Test-Path -LiteralPath (Join-Path $candidate 'src/EtgMultiplayerGoopBaseline.cs')) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }
    throw 'Repo root not found (pass -RepoRoot)'
}

$repo = Resolve-RepoRoot $RepoRoot
$source = if ($SourceFile) { (Resolve-Path -LiteralPath $SourceFile).Path }
    else { Join-Path $repo 'src/EtgMultiplayerGoopBaseline.cs' }
$fixture = if ($Fixture) { (Resolve-Path -LiteralPath $Fixture).Path }
    else {
        $direct = Join-Path $PSScriptRoot 'GoopBaselineRoomGuardTests.cs'
        if (Test-Path -LiteralPath $direct) { $direct }
        else {
            $found = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*GoopBaselineRoomGuardTests.cs' -File)
            if ($found.Count -ne 1) { throw 'Fixture not found (pass -Fixture)' }
            $found[0].FullName
        }
    }
$out = if ($OutputDirectory) { $OutputDirectory }
    else { Join-Path $repo ('build/goop-baseline-roomguard-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
New-Item -ItemType Directory -Force -Path $out | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$text = [IO.File]::ReadAllText($source)
$methodMatches = [regex]::Matches($text, '(?ms)^        private int GoopBaselineRoomId\(IntVector2 cell\).*?^        \}')
if ($methodMatches.Count -ne 1) { throw "GoopBaselineRoomId extraction mismatch ($($methodMatches.Count))" }
$method = $methodMatches[0].Value
$hasBoundedWarning = $method.Contains('goopBaselineRoomFallbackLoggedCut')

function Get-Method([string]$sourceText) {
    $found = [regex]::Matches($sourceText, '(?ms)^        private int GoopBaselineRoomId\(IntVector2 cell\).*?^        \}')
    if ($found.Count -ne 1) { throw "mutant extraction mismatch ($($found.Count))" }
    return $found[0].Value
}

function Get-StaticFailures([string]$sourceText) {
    $failures = New-Object System.Collections.Generic.List[string]
    $methodText = Get-Method $sourceText
    $guardAt = $methodText.IndexOf('CheckInBounds(')
    $lookupAt = $methodText.IndexOf('data[position]')
    if ($guardAt -lt 0) { $failures.Add('guard-missing') }
    if ($lookupAt -lt 0) { $failures.Add('safe-lookup-missing') }
    if ($guardAt -ge 0 -and $lookupAt -ge 0 -and $guardAt -gt $lookupAt) { $failures.Add('guard-after-lookup') }
    if ($methodText -notmatch 'bool inBounds = gm\.Dungeon\.data\.CheckInBounds\(position\);') { $failures.Add('guard-not-bound-to-position') }
    if ($methodText -notmatch 'if \(roomCell == null\)') { $failures.Add('cell-null-fallback-missing') }
    if ($methodText -match 'if \(roomCell == null \|\| roomCell\.parentRoom == null\)') { $failures.Add('counts-parentroom-null') }
    if ($methodText -notmatch 'if \(room == null\) return 0;') { $failures.Add('room-null-fallback-missing') }
    if ($methodText -notmatch 'return \(coords\.x << 16\) \^ \(coords\.y & 0xFFFF\);') { $failures.Add('room-id-formula-changed') }
    if ($sourceText.Contains('GetRoomFromPosition(')) { $failures.Add('nre-prone-lookup-still-called') }
    if ([regex]::Matches($sourceText, 'int roomId = GoopBaselineRoomId\(cell\);').Count -ne 1) { $failures.Add('cut-call-site-changed') }
    if (-not $sourceText.Contains('private long goopBaselineRoomFallbacks;')) { $failures.Add('fallback-counter-field-missing') }
    if (-not $sourceText.Contains('private uint goopBaselineRoomFallbackLoggedCut = uint.MaxValue;')) { $failures.Add('per-cut-dedupe-field-missing') }
    if (-not $sourceText.Contains('+ ":rrf" + goopBaselineRoomFallbacks')) { $failures.Add('rrf-diag-missing') }
    return $failures.ToArray()
}

function Get-IdentityFailures([string]$repoRoot, [string]$commit) {
    $failures = New-Object System.Collections.Generic.List[string]
    # #256 (2026-10-21): src/EtgMultiplayerGoop.cs is this lane's write domain (request outbox,
    # definition-table cache, staged replay/settle build) and left this identity pin; the #267
    # room-id rule it enforces is asserted positively by the static checks above and by
    # tests/test_goop_host_request_budget.ps1.
    foreach ($relative in @('src/EtgMultiplayerGoopWire.cs', 'src/EtgMultiplayerProtocol.cs')) {
        $baseBlob = (& git -C $repoRoot rev-parse ($commit + ':' + $relative) 2>$null | Out-String).Trim()
        $workBlob = (& git -C $repoRoot hash-object --no-filters -- (Join-Path $repoRoot $relative) 2>$null | Out-String).Trim()
        if (-not $baseBlob -or -not $workBlob -or $baseBlob -ne $workBlob) {
            $failures.Add('blob-changed-' + (Split-Path -Leaf $relative))
        }
    }
    $protocol = [IO.File]::ReadAllText((Join-Path $repoRoot 'src/EtgMultiplayerProtocol.cs'))
    if ($protocol -notmatch 'Revision\s*=\s*138') { $failures.Add('protocol-revision-not-138') }
    return $failures.ToArray()
}

# ---- wrapper + compile ----
# #256: the #267 warning line (added by #253) reads the host transfer-floor tag; the witness only
# compiles GoopBaselineRoomId, so the tag is a constant here.  Its product value is asserted by the
# #252b/#256 source gates, not by this fixture.
$floorStub = 'private int GoopTransferFloor { get { return myFloor; } }' + $nl
$wrapper = 'using System;' + $nl + 'using Dungeonator;' + $nl + 'using UnityEngine;' + $nl +
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $nl +
    $method + $nl + $floorStub + '} }' + $nl
$wrapperPath = Join-Path $out 'ProductMethod.cs'
[IO.File]::WriteAllText($wrapperPath, $wrapper)
$exe = Join-Path $out 'GoopBaselineRoomGuardTests.exe'
$compileArgs = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe', "-out:$exe")
if ($hasBoundedWarning) { $compileArgs += '-define:H2_WARNING' }
$compileLog = Join-Path $out 'compile.log'
& $csc @compileArgs $wrapperPath $fixture 2>&1 | Tee-Object -FilePath $compileLog
if ($LASTEXITCODE -ne 0) { throw "Compile failed (exit $LASTEXITCODE); see $compileLog" }

# ---- run ----
$runLog = Join-Path $out 'run.log'
& $exe 2>&1 | Tee-Object -FilePath $runLog
$runExit = $LASTEXITCODE
$summary = Select-String -LiteralPath $runLog -Pattern '^ROOMGUARD checks=(\d+) failures=(\d+)' | Select-Object -Last 1
if (-not $summary) { throw "ROOMGUARD summary missing from $runLog" }
$checks = [int]$summary.Matches[0].Groups[1].Value
$behaviourFailures = [int]$summary.Matches[0].Groups[2].Value
$logText = Get-Content -Raw -LiteralPath $runLog

$staticFailures = @(Get-StaticFailures $text)
$identityFailures = @(Get-IdentityFailures $repo $BaseCommit)
$negativeControls = @()
if (-not $ExpectUnfixed) {
    $guardLine = 'bool inBounds = gm.Dungeon.data.CheckInBounds(position);'
    $lookupLine = 'CellData roomCell = inBounds ? gm.Dungeon.data[position] : null;'
    $pair = '            ' + $guardLine + "`n" + '            ' + $lookupLine
    if (-not $method.Contains($pair)) { throw 'Guard/lookup pair not found for negative controls' }
    $mutants = @(
        @{ name = 'guard-removed'; source = $text.Replace($method, $method.Replace('            ' + $guardLine + "`n", '')) },
        @{ name = 'formula-changed'; source = $text.Replace($method, $method.Replace('(coords.x << 16) ^ (coords.y & 0xFFFF)', 'coords.x ^ coords.y')) },
        @{ name = 'guard-after-lookup'; source = $text.Replace($method, $method.Replace($pair, '            ' + $lookupLine + "`n" + '            ' + $guardLine)) },
        @{ name = 'counts-parentroom'; source = $text.Replace($method, $method.Replace('if (roomCell == null)', 'if (roomCell == null || roomCell.parentRoom == null)')) }
    )
    foreach ($mutant in $mutants) {
        $mutantFailures = @(Get-StaticFailures $mutant.source)
        $caught = $mutantFailures.Count -gt 0
        $negativeControls += [ordered]@{ name = $mutant.name; caught = $caught; failures = $mutantFailures }
        if (-not $caught) { throw "Negative control escaped: $($mutant.name)" }
    }
}

$verdict = $null
if ($ExpectUnfixed) {
    $hasGuardFailure = ($staticFailures -contains 'guard-missing')
    $hasLookupFailure = ($staticFailures -contains 'nre-prone-lookup-still-called')
    $nreReproduced = $logText -match 'EXCEPTION void-band-null-cell type=NullReferenceException'
    $oobReproduced = $logText -match 'EXCEPTION oob-negative type=IndexOutOfRangeException'
    if ($runExit -eq 0 -or $behaviourFailures -lt 6 -or -not $hasGuardFailure -or -not $hasLookupFailure -or -not $nreReproduced -or -not $oobReproduced) {
        throw "Expected unfixed red proof missing (exit=$runExit failures=$behaviourFailures guard=$hasGuardFailure lookup=$hasLookupFailure nre=$nreReproduced oob=$oobReproduced)"
    }
    if ($identityFailures.Count -ne 0) { throw ('Identity changed in red run: ' + ($identityFailures -join ',')) }
    $verdict = 'EXPECTED_RED'
} else {
    if (-not $hasBoundedWarning) { throw 'Final green requires the H1+H2 bounded-warning shape (H1-only is an intermediate control only)' }
    if ($runExit -ne 0 -or $behaviourFailures -ne 0) { throw "Behaviour checks failed (exit=$runExit failures=$behaviourFailures); see $runLog" }
    if ($staticFailures.Count -ne 0) { throw ('Static assertions failed: ' + ($staticFailures -join ',')) }
    if ($identityFailures.Count -ne 0) { throw ('Identity assertions failed: ' + ($identityFailures -join ',')) }
    if ($checks -ne $ExpectedChecks) { throw "Checks count drifted: $checks != $ExpectedChecks (update intentionally and re-freeze)" }
    $verdict = 'PASS'
}

$result = [ordered]@{
    schema = 1
    status = $verdict
    expectUnfixed = [bool]$ExpectUnfixed
    nativeUnityExecution = $false
    source = [ordered]@{
        path = $source
        sha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $source).Hash
        head = (& git -C $repo rev-parse HEAD 2>$null | Out-String).Trim()
        boundedWarningDetected = $hasBoundedWarning
    }
    fixture = [ordered]@{
        path = $fixture
        sha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $fixture).Hash
        runnerSha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $PSCommandPath).Hash
    }
    compile = [ordered]@{ csc = $csc; exit = 0; log = $compileLog; wrapper = $wrapperPath }
    run = [ordered]@{ exit = $runExit; checks = $checks; failures = $behaviourFailures; log = $runLog }
    staticFailures = $staticFailures
    identityFailures = $identityFailures
    negativeControls = $negativeControls
    baseCommit = $BaseCommit
    output = $out
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "ROOMGUARD_RESULT $verdict checks=$checks failures=$behaviourFailures static=$($staticFailures.Count) identity=$($identityFailures.Count) bounded=$hasBoundedWarning output=$out"
exit 0
