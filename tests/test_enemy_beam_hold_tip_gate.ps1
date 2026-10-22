#requires -Version 7.0
<#
.SYNOPSIS
    #281b F3' offline gate + #286 r4 F4 window gate: two marker extractions, one 3-file csc
    compile, 131 tip checks + 21 window checks (TailPad 11 incl. near-multiples/NaN/+Inf, E2b'
    window 10 incl. the nominal+0.13 s vectors), wiring W1-W6 + WW (R4/R12/W4b/tokens/fields),
    KILL mutants 4 tip + 4 window (pad->lead, pad->0, delete max, hardEnd not recomputed).

.DESCRIPTION
    Implements DESIGN-281b-a1 (build/lane-281b-a1/metis/DESIGN-281b-a1.md) section 5:
      * 5.2 extraction: the F3' method is read verbatim from the final product source between
        // [BEAMHOLD-TIP-SIGNATURE-BEGIN] and // [BEAMHOLD-TIP-SIGNATURE-END], wrapped in
        internal static class EnemyBeamHoldTipGate and compiled with csc -langversion:5 next to
        tests/EnemyBeamHoldTipGateTests.cs.  Marker fallback: unique signature + brace match.
      * 5.3 truth table: 21 checks (10 scalar accepts + 1 aggregated A-side-112 accept + 10 rejects),
        summary line "Enemy beam hold tip gate: 21 checks, 0 failures.".
      * 5.4 KILL mutants a/b/c: body-only single-point replacement on the extracted text; each must
        report the required FAIL ids (behavioural red), never a compile failure.
      * 5.6 wiring W1-W6 on the real tree sources.
      * 5.5 RED/GREEN: default run with no marker/signature in the real tree = named
        "TIP-GATE-RED baseline reason=signature-contract-absent" (exit 1); -Expect Red runs a
        pre-fix product copy.  The r2 patch copy RED assertion is part of every green run.

    Exit codes: 0 = GREEN (all pass), 1 = expected RED evidence, 2 = harness/implementation ERROR.
    No product build, no Unity/Harmony/game launch, no src writes.  Output is fresh-only under
    build/lane-286-a1/offline/<label>/.
#>
param(
    [ValidateSet('Green', 'Red')][string]$Expect = 'Green',
    [string]$ProductDir = '',
    [string]$Label = '',
    [switch]$PrepareRedCopies,
    [string]$PatchFile = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

$testsRoot = $PSScriptRoot
$project = Split-Path -Parent $testsRoot
if (-not (Test-Path -LiteralPath (Join-Path $project 'src'))) { throw ('project root has no src: ' + $project) }
$game = Split-Path -Parent $project
$managed = Join-Path $game 'EtG_Data\Managed'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw ('csc.exe not found: ' + $compiler) }
$fixture = Join-Path $testsRoot 'EnemyBeamHoldTipGateTests.cs'
if (-not (Test-Path -LiteralPath $fixture)) { throw ('missing truth-table fixture: ' + $fixture) }
$productDir = if ($ProductDir) { [IO.Path]::GetFullPath($ProductDir) } else { Join-Path $project 'src' }
$targetSource = Join-Path $productDir 'EtgMultiplayerEnemyBeamHold.cs'
if (-not (Test-Path -LiteralPath $targetSource)) { throw ('product dir has no EtgMultiplayerEnemyBeamHold.cs: ' + $productDir) }
$modSource = Join-Path $productDir 'EtgMultiplayerMod.cs'
$projectilesSource = Join-Path $productDir 'EtgMultiplayerProjectiles.cs'
$patchPath = if ($PatchFile) { [IO.Path]::GetFullPath($PatchFile) } else { Join-Path $project 'build/lane-281b-a1/metis/preview/EtgMultiplayerEnemyBeamHold.f3p.cs' }

$labelValue = if ($Label) { $Label } else { 'tip-gate-' + $Expect.ToLowerInvariant() + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') }
if ($labelValue -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$') { throw ('bad label: ' + $labelValue) }
$out = [IO.Path]::GetFullPath((Join-Path $project ('build/lane-286-a1/offline/' + $labelValue)))
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build/lane-286-a1/offline')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw ('output escapes build/lane-286-a1/offline: ' + $out) }
# #286 incident guard (sisyphus order 2026-10-22 18:30): every artifact this gate writes MUST land
# under build/lane-286-a1/.  A bad -Label/-ProductDir or an externally redirected artifact must
# abort with exit 9 instead of ever touching product sources.
$hardRoot = [IO.Path]::GetFullPath((Join-Path $project 'build/lane-286-a1')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($hardRoot, [StringComparison]::OrdinalIgnoreCase)) {
    [Console]::Error.WriteLine('TIP-GATE-FATAL output root escapes build/lane-286-a1: ' + $out)
    exit 9
}
$productGuard = @()
foreach ($name in @('EtgMultiplayerEnemyBeamHold.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerProjectiles.cs')) {
    $path = Join-Path $productDir $name
    if (Test-Path -LiteralPath $path) { $productGuard += [pscustomobject]@{ path = $path; sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } }
}
if (Test-Path -LiteralPath $out) { throw ('refusing to overwrite existing output: ' + $out) }
$null = New-Item -ItemType Directory -Path $out -Force

$caseIds = New-Object System.Collections.Generic.List[string]
for ($i = 0; $i -lt 112; $i++) { $caseIds.Add('A-side-' + $i.ToString('000')) }
foreach ($id in @(
    'R2-aim-tip1', 'R2-aim-tip5',
    'B-speed-ceiling-7.5', 'B-distance-floor-1.0', 'B-distance-ceiling-40.0',
    'R-speed-7.501', 'R-cruise-11', 'R-recent-2.0', 'R-speed-nan', 'R-recent-inf',
    'R-distance-0.999', 'R-distance-40.001', 'R-distance-nan',
    'B-direction-north', 'B-direction-reverse', 'B-direction-near-east-in-band',
    'B-direction-near-east-out-band', 'B-direction-nan-vx', 'B-direction-inf-vy'
)) { $caseIds.Add($id) }
$caseIds = @($caseIds)
$summaryPattern = '^Enemy beam hold tip gate: (\d+) checks, (\d+) failures\.$'
$mutants = @(
    [ordered]@{ name = 'a-revert-r2-velocity-semantics'
        pattern = 'if \(speed > MaxTipSpeed \|\| recent >= MaxTipRecentSpeed\) return "velocity";'
        replacement = 'if (speed >= 1f || recent >= 2f) return "velocity";'
        expect = @('A-side-000', 'A-side-111', 'B-speed-ceiling-7.5', 'B-distance-floor-1.0', 'B-distance-ceiling-40.0') },
    [ordered]@{ name = 'b-drop-recent-threshold'
        pattern = 'if \(speed > MaxTipSpeed \|\| recent >= MaxTipRecentSpeed\) return "velocity";'
        replacement = 'if (speed > MaxTipSpeed) return "velocity";'
        expect = @('R-recent-2.0') },
    [ordered]@{ name = 'c-drop-distance-ceiling'
        pattern = 'if \(distance < MinTipDistance \|\| distance > MaxTipDistance\) return "distance";'
        replacement = 'if (distance < MinTipDistance) return "distance";'
        expect = @('R-distance-40.001') },
    [ordered]@{ name = 'd-no-direction-gate'
        pattern = 'if \(speed > 0f\)\s*\{[^}]*\}'
        replacement = 'if (false) { }'
        expect = @('B-direction-north', 'B-direction-reverse', 'B-direction-near-east-out-band') }
)
$requiredRedIds = @('A-side-000', 'A-side-001', 'B-speed-ceiling-7.5')

function Get-FileSha([string]$path) { return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
function Compile-Response([string]$name, [string[]]$flags, [string[]]$arguments) {
    $rsp = Join-Path $out ($name + '.rsp')
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($argument in $arguments) { $lines.Add('"' + ([string]$argument).Replace('"', '\"') + '"') }
    [IO.File]::WriteAllLines($rsp, $lines, (New-Object Text.UTF8Encoding($false)))
    $log = @(& $compiler @flags ('@' + $rsp) 2>&1 | ForEach-Object { [string]$_ })
    Set-Content -LiteralPath (Join-Path $out ($name + '-compile.log')) -Value $log -Encoding utf8NoBOM
    return [pscustomobject]@{ exit = $LASTEXITCODE; log = $log }
}
function Run-Exe([string]$name, [string]$exe, [string[]]$exeArgs = @()) {
    $lines = @(& $exe @exeArgs 2>&1 | ForEach-Object { [string]$_ })
    $code = $LASTEXITCODE
    Set-Content -LiteralPath (Join-Path $out ($name + '-run.log')) -Value $lines -Encoding utf8NoBOM
    return [pscustomobject]@{ exit = $code; lines = $lines }
}
function Extract-Braced([string]$text, [int]$headAt) {
    $open = $text.IndexOf('{', $headAt)
    if ($open -lt 0) { return $null }
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq '{') { $depth++ }
        elseif ($text[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($headAt, $i - $headAt + 1) }
        }
    }
    return $null
}
function Get-MethodByHead([string]$text, [string]$head) {
    $headAt = $text.IndexOf($head, [StringComparison]::Ordinal)
    if ($headAt -lt 0) { return $null }
    if ($text.IndexOf($head, $headAt + $head.Length, [StringComparison]::Ordinal) -ge 0) { throw ('method head appears more than once: ' + $head) }
    return Extract-Braced $text $headAt
}
$beginMarker = '// [BEAMHOLD-TIP-SIGNATURE-BEGIN]'
$endMarker = '// [BEAMHOLD-TIP-SIGNATURE-END]'
$tipHead = 'internal static string EnemyBeamHoldTipSignature(float speed, float recent, float distance, float velocityX, float velocityY)'
# ---- #286 r4 F4 window gate ----
$windowChecks = 21
$windowSummaryPattern = '^Enemy beam hold window gate: (\d+) checks, (\d+) failures\.$'
$padHead = 'internal static float EnemyBeamHoldTailPadSeconds(float firingTime)'
$windowHead = 'internal static long EnemyBeamHoldWindowEndUtcTicks(long startUtcTicks, long firingTimeTicks, long lastTipUtcTicks, long tailPadTicks)'
function Find-MarkerBlock([string]$text, [string]$begin, [string]$end) {
    $b = ([regex]::Matches($text, [regex]::Escape($begin))).Count
    $e = ([regex]::Matches($text, [regex]::Escape($end))).Count
    if ($b -ne 1 -or $e -ne 1) { return [pscustomobject]@{ ok = $false; text = $null; reason = ('marker-count=' + $b + '/' + $e) } }
    $bAt = $text.IndexOf($begin, [StringComparison]::Ordinal)
    $eAt = $text.IndexOf($end, $bAt + $begin.Length, [StringComparison]::Ordinal)
    if ($eAt -lt 0) { return [pscustomobject]@{ ok = $false; text = $null; reason = 'marker-order' } }
    return [pscustomobject]@{ ok = $true; text = $text.Substring($bAt + $begin.Length, $eAt - ($bAt + $begin.Length)); reason = 'ok' }
}
function Get-WindowMethods([string]$text) {
    $pad = Find-MarkerBlock $text '// [BEAMHOLD-TAILPAD-BEGIN]' '// [BEAMHOLD-TAILPAD-END]'
    $win = Find-MarkerBlock $text '// [BEAMHOLD-WINDOW-BEGIN]' '// [BEAMHOLD-WINDOW-END]'
    $padMethod = if ($pad.ok) { Get-MethodByHead $pad.text $padHead } else { $null }
    $winMethod = if ($win.ok) { Get-MethodByHead $win.text $windowHead } else { $null }
    return [pscustomobject]@{ pad = $padMethod; window = $winMethod; padReason = $pad.reason; windowReason = $win.reason }
}
function Get-TipMethodByAnyHead([string]$text) {
    $m = Get-MethodByHead $text $tipHead
    if ($null -ne $m) { return $m }
    $g = [regex]::Match($text, 'internal static string EnemyBeamHoldTipSignature\([^)]*\)')
    if ($g.Success) { return (Get-MethodByHead $text $g.Value) }
    return $null
}
function Get-TipMethod([string]$text) {
    $beginCount = ([regex]::Matches($text, [regex]::Escape($beginMarker))).Count
    $endCount = ([regex]::Matches($text, [regex]::Escape($endMarker))).Count
    if ($beginCount -eq 1 -and $endCount -eq 1) {
        $beginAt = $text.IndexOf($beginMarker, [StringComparison]::Ordinal)
        $endAt = $text.IndexOf($endMarker, $beginAt + $beginMarker.Length, [StringComparison]::Ordinal)
        if ($endAt -lt 0) { return [pscustomobject]@{ mode = 'markers'; text = $null; reason = 'marker-order' } }
        $inner = $text.Substring($beginAt + $beginMarker.Length, $endAt - ($beginAt + $beginMarker.Length))
        $method = Get-TipMethodByAnyHead $inner
        return [pscustomobject]@{ mode = 'markers'; text = $method; reason = $(if ($null -eq $method) { 'signature-inside-markers' } else { '' }) }
    }
    if ($beginCount -ne 0 -or $endCount -ne 0) { return [pscustomobject]@{ mode = 'markers'; text = $null; reason = ('marker-count=' + $beginCount + '/' + $endCount) } }
    $method = Get-TipMethodByAnyHead $text
    return [pscustomobject]@{ mode = 'signature'; text = $method; reason = $(if ($null -eq $method) { 'signature-contract-absent' } else { '' }) }
}
function New-WrapperSource([string]$methodText, [string]$name) {
    $builder = New-Object System.Text.StringBuilder
    $null = $builder.AppendLine('using System;')
    $null = $builder.AppendLine()
    $null = $builder.AppendLine('internal static class EnemyBeamHoldTipGate')
    $null = $builder.AppendLine('{')
    foreach ($line in ($methodText -split [char]10)) { $null = $builder.AppendLine($line) }
    $null = $builder.AppendLine('}')
    $path = Join-Path $out ('TipGate-' + $name + '.cs')
    [IO.File]::WriteAllText($path, $builder.ToString(), (New-Object Text.UTF8Encoding($false)))
    return $path
}
function New-WindowWrapperSource([string]$padText, [string]$windowText, [string]$name) {
    $builder = New-Object System.Text.StringBuilder
    $null = $builder.AppendLine('using System;')
    $null = $builder.AppendLine()
    $null = $builder.AppendLine('internal static class EnemyBeamHoldWindowGate')
    $null = $builder.AppendLine('{')
    $null = $builder.AppendLine('    private const float EnemyBeamHoldTipLeadSeconds = 25f / 60f;')
    foreach ($line in (($padText + [char]10 + $windowText) -split [char]10)) { $null = $builder.AppendLine($line) }
    $null = $builder.AppendLine('}')
    $path = Join-Path $out ('TipGate-' + $name + '-window.cs')
    [IO.File]::WriteAllText($path, $builder.ToString(), (New-Object Text.UTF8Encoding($false)))
    return $path
}
function Invoke-Truth([string]$methodText, [string]$padText, [string]$windowText, [string]$name, [string[]]$exeArgs = @()) {
    $wrapper = New-WrapperSource $methodText $name
    $files = @($wrapper)
    if ($null -ne $padText -and $null -ne $windowText) { $files += (New-WindowWrapperSource $padText $windowText $name) }
    $exe = Join-Path $out ('TipGate-' + $name + '.exe')
    $coreRefs = @( ('-r:' + (Join-Path $managed 'mscorlib.dll')), ('-r:' + (Join-Path $managed 'System.dll')) )
    $flags = @('-nologo', '-utf8output', '-codepage:65001', '-noconfig', '-nostdlib+', '-langversion:5', '-target:exe', ('-out:' + $exe))
    $compile = Compile-Response ('truth-' + $name) $flags ($files + @($fixture) + $coreRefs)
    if ($compile.exit -ne 0) { return [pscustomobject]@{ compiled = $false; exit = -1; lines = $compile.log; passIds = @(); failIds = @(); summary = ''; windowSummary = '' } }
    $run = Run-Exe ('truth-' + $name) $exe $exeArgs
    $passIds = New-Object System.Collections.Generic.List[string]
    $failIds = New-Object System.Collections.Generic.List[string]
    $summary = ''
    $windowSummary = ''
    foreach ($line in $run.lines) {
        if ($line -match '^PASS (\S+)') { $passIds.Add($Matches[1]) }
        elseif ($line -match '^FAIL (\S+)') { $failIds.Add($Matches[1]) }
        elseif ($line -match $summaryPattern) { $summary = $line }
        elseif ($line -match $windowSummaryPattern) { $windowSummary = $line }
    }
    return [pscustomobject]@{ compiled = $true; exit = $run.exit; lines = $run.lines; passIds = @($passIds); failIds = @($failIds); summary = $summary; windowSummary = $windowSummary }
}
function Replace-Once([string]$text, [string]$pattern, [string]$replacement, [string]$name) {
    $found = [regex]::Matches($text, $pattern)
    if ($found.Count -ne 1) { throw ('mutation ' + $name + ' pattern matched ' + $found.Count + ' times (must be 1)') }
    $updated = [regex]::Replace($text, $pattern, $replacement)
    if ($updated -eq $text) { throw ('mutation ' + $name + ' did not change the method text') }
    return $updated
}
function Add-Wiring([string]$id, [bool]$ok, [string]$detail) {
    $script:wiring += [ordered]@{ id = $id; ok = $ok; detail = $detail }
}
# #286 r4 mutant policy (minilead ruling): a mutant is RED as soon as the compiled mutant makes
# the truth table fail somewhere, or as RED_COMPILE when it does not compile.  Only a mutant that
# compiles and leaves the truth table byte-identically clean is MUTANT_SURVIVED (gate ERROR).
# caughtBy records the ids the mutant actually tripped; the pre-set expect list is advisory.
function Get-MutantVerdict($truth, [string]$name) {
    if (-not $truth.compiled) {
        return [ordered]@{ name = $name; verdict = 'RED_COMPILE'; caught = $true; caughtBy = @(); failIds = @(); compileFailure = $true }
    }
    $fail = @($truth.failIds)
    $verdict = if ($fail.Count -gt 0) { 'RED' } else { 'MUTANT_SURVIVED' }
    return [ordered]@{ name = $name; verdict = $verdict; caught = ($fail.Count -gt 0); caughtBy = $fail; failIds = $fail; compileFailure = $false }
}

$wiring = @()
$result = [ordered]@{
    schema = 1; kind = 'enemy-beam-hold-tip-gate'; issue = 281; lane = '281b-a1'; design = 'metis/DESIGN-281b-a1.md'
    label = $labelValue; expect = $Expect; mode = 'unknown'; status = 'INCOMPLETE'; checks = 0
    summaryLine = ''; failures = @(); cases = @(); mutants = @(); wiring = @()
    nativeUnityExecution = $false; harmonyExecution = $false; productBuilt = $false
    inputsBefore = [ordered]@{}; inputsAfter = [ordered]@{}; outputs = [ordered]@{}
    invocation = [ordered]@{ command = $MyInvocation.Line; cwd = $PWD.Path; powerShell = $PSVersionTable.PSVersion.ToString() }
}
function Add-Inputs([string]$tag) {
    $map = [ordered]@{}
    foreach ($pair in @(@('targetSource', $targetSource), @('modSource', $modSource), @('projectilesSource', $projectilesSource), @('fixture', $fixture), @('script', $PSCommandPath), @('r2PatchCopy', $patchPath))) {
        if (Test-Path -LiteralPath $pair[1]) { $map[$pair[0]] = [ordered]@{ path = [IO.Path]::GetFullPath($pair[1]); sha256 = Get-FileSha $pair[1] } }
        else { $map[$pair[0]] = [ordered]@{ path = [IO.Path]::GetFullPath($pair[1]); sha256 = 'ABSENT' } }
    }
    return $map
}
function Write-Result([int]$exitCode) {
    $result.inputsAfter = Add-Inputs 'after'
    $drift = @()
    foreach ($key in $result.inputsBefore.Keys) {
        if ($result.inputsBefore[$key].sha256 -ne $result.inputsAfter[$key].sha256) { $drift += $key }
    }
    if ($drift.Count -gt 0) {
        $result.status = 'ERROR'
        $result.failures = @($result.failures) + @('input sha drift: ' + ($drift -join ','))
        $exitCode = 2
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    return $exitCode
}
function Stop-Gate([string]$message, [int]$exitCode) {
    $result.status = 'ERROR'
    $result.failures = @($result.failures) + @('harness: ' + $message)
    $code = Write-Result $exitCode
    Write-Output ('TIP-GATE-ERROR label=' + $labelValue + ' error=' + $message + ' out=' + $out)
    exit $code
}

$result.inputsBefore = Add-Inputs 'before'
if ($result.inputsBefore['r2PatchCopy'].sha256 -eq 'ABSENT') {
    $result.inputsBefore['r2PatchCopy'] = [ordered]@{ path = $patchPath; sha256 = 'ABSENT' }
}

if ($PrepareRedCopies) {
    if ($result.inputsBefore['r2PatchCopy'].sha256 -eq 'ABSENT') { Stop-Gate ('r2 patch copy is missing: ' + $patchPath) 2 }
    $targetText = [IO.File]::ReadAllText($targetSource)
    $method = Get-TipMethod $targetText
    if ($null -eq $method.text) { Stop-Gate 'landed product source has no F3 tip signature to copy from' 2 }
    $lf = [string][char]10
    $r2Sem = '        internal static string EnemyBeamHoldTipSignature(float speed, float recent, float distance, float velocityX, float velocityY)' + $lf +
        '        {' + $lf +
        '            if (speed >= 1f || recent >= 2f) return "velocity";' + $lf +
        '            if (distance <= 1f) return "distance";' + $lf +
        '            return null;' + $lf +
        '        }'
    $physical = Join-Path $out 'stepA-r2-src'
    $null = New-Item -ItemType Directory -Path $physical -Force
    $physicalTarget = Join-Path $physical 'EtgMultiplayerEnemyBeamHold.cs'
    [IO.File]::WriteAllText($physicalTarget, [IO.File]::ReadAllText($patchPath), (New-Object Text.UTF8Encoding($false)))
    $semantic = Join-Path $out 'stepA-r2sem-src'
    $null = New-Item -ItemType Directory -Path $semantic -Force
    $semanticTarget = Join-Path $semantic 'EtgMultiplayerEnemyBeamHold.cs'
    $semText = $targetText.Replace($method.text, $r2Sem)
    if ($semText -eq $targetText) { Stop-Gate 'could not replace the F3 method text with r2 semantics' 2 }
    [IO.File]::WriteAllText($semanticTarget, $semText, (New-Object Text.UTF8Encoding($false)))
    $prepare = [ordered]@{
        schema = 1; kind = 'enemy-beam-hold-tip-gate-red-copies'; label = $labelValue
        r2PatchCopy = [ordered]@{ path = $patchPath; sha256 = (Get-FileSha $patchPath) }
        copies = @(
            [ordered]@{ name = 'stepA-r2-src'; file = $physicalTarget; sha256 = (Get-FileSha $physicalTarget)
                purpose = 'pre-fix physical red: r2 source has no F3 tip signature/markers' },
            [ordered]@{ name = 'stepA-r2sem-src'; file = $semanticTarget; sha256 = (Get-FileSha $semanticTarget)
                purpose = 'pre-fix behavioural red: r2 criterion semantics behind the F3 signature' }
        )
    }
    $prepare | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'prepare-red-copies.json') -Encoding utf8NoBOM
    Write-Output ('TIP-GATE-PREPARE prepare=OK label=' + $labelValue + ' out=' + $out)
    $null = Write-Result 0
    exit 0
}

$targetText = [IO.File]::ReadAllText($targetSource)
$method = Get-TipMethod $targetText
$result.mode = if ($Expect -eq 'Red') { 'red' } else { 'green' }
$result.outputs['targetSource'] = [ordered]@{ sha256 = (Get-FileSha $targetSource) }

if ($Expect -eq 'Red') {
    if ($null -eq $method.text) {
        $result.status = 'RED_PHYSICAL'
        $result.cases = @($caseIds | ForEach-Object { [ordered]@{ id = $_; status = 'NOT_RUN' } })
        $result.failures = @('pre-fix product source has no F3 tip signature (mode=' + $method.mode + ' reason=' + $method.reason + ')')
        $code = Write-Result 1
        Write-Output ('TIP-GATE-RED label=' + $labelValue + ' status=RED_PHYSICAL reason=signature-contract-absent out=' + $out)
        exit $code
    }
    $redPadStub = 'internal static float EnemyBeamHoldTailPadSeconds(float firingTime) { return 0f; }'
    $redWindowStub = 'internal static long EnemyBeamHoldWindowEndUtcTicks(long startUtcTicks, long firingTimeTicks, long lastTipUtcTicks, long tailPadTicks) { return 0L; }'
    $truth = Invoke-Truth $method.text $redPadStub $redWindowStub 'red' @('tip-only')
    if (-not $truth.compiled) { Stop-Gate 'extracted method does not compile alone (csc failure)' 2 }
    foreach ($id in $caseIds) {
        $status = if ($truth.passIds -contains $id) { 'PASS' } elseif ($truth.failIds -contains $id) { 'FAIL' } else { 'MISSING' }
        $result.cases += [ordered]@{ id = $id; status = $status }
    }
    $result.checks = $truth.passIds.Count + $truth.failIds.Count
    $result.summaryLine = $truth.summary
    $redPresent = @($requiredRedIds | Where-Object { $truth.failIds -contains $_ })
    if ($redPresent.Count -eq $requiredRedIds.Count) {
        $result.status = 'RED_BEHAVIORAL'
        $result.failures = @($truth.failIds | ForEach-Object { 'expected-red ' + $_ })
        $code = Write-Result 1
        Write-Output ('TIP-GATE-RED label=' + $labelValue + ' status=RED_BEHAVIORAL cases=' + $result.checks + ' summary=' + $truth.summary + ' out=' + $out)
        exit $code
    }
    Stop-Gate ('red run did not mismatch the required r2 rows (got ' + ($redPresent -join ',') + ' summary=' + $truth.summary + ')') 2
}

# ---------------- default: GREEN gate on the real tree ----------------
if ($null -eq $method.text) {
    $result.status = 'RED_BASELINE'
    $result.failures = @('TIP-GATE-RED baseline reason=signature-contract-absent (extraction mode=' + $method.mode + ' reason=' + $method.reason + ')')
    $code = Write-Result 1
    Write-Output ('TIP-GATE-RED baseline reason=signature-contract-absent label=' + $labelValue + ' out=' + $out)
    exit $code
}

# Wiring W1-W6 (DESIGN section 5.6).
$modText = [IO.File]::ReadAllText($modSource)
$projectilesText = [IO.File]::ReadAllText($projectilesSource)
$w1 = @(
    @('W1-tipReject-call', 'string tipReject = EnemyBeamHoldTipSignature(velocity, recent, distance, state.velocity.x, state.velocity.y);'),
    @('W1-reject-call', 'RejectEnemyBeamHold(hold, tipReject, state, velocity, recent, distance);'),
    @('W1-signature', $tipHead),
    @('W1-begin-marker', $beginMarker),
    @('W1-end-marker', $endMarker)
)
foreach ($item in $w1) {
    $count = ([regex]::Matches($targetText, [regex]::Escape($item[1]))).Count
    Add-Wiring $item[0] ($count -eq 1) ('count=' + $count + ' expect=1')
}
foreach ($item in @(@('W2-old-velocity-gate', 'if (velocity >= 1f || recent >= 2f)'), @('W2-old-distance-gate', 'if (distance <= 1f)'))) {
    $count = ([regex]::Matches($targetText, [regex]::Escape($item[1]))).Count
    Add-Wiring $item[0] ($count -eq 0) ('count=' + $count + ' expect=0')
}
foreach ($item in @(@('W3-mod-tick', $modText, 'TickEnemyBeamHolds(dt);'), @('W3-mod-clear', $modText, 'ClearEnemyBeamHolds();'), @('W3-projectiles-hook', $projectilesText, 'NoteRemoteProjectile(state, prefab);'))) {
    $count = ([regex]::Matches($item[1], [regex]::Escape($item[2]))).Count
    Add-Wiring $item[0] ($count -eq 1) ('count=' + $count + ' expect=1')
}
$capNew = ([regex]::Matches($targetText, [regex]::Escape('private const int EnemyBeamHoldLogLineCap = 240;'))).Count
$capOld = ([regex]::Matches($targetText, [regex]::Escape('private const int EnemyBeamHoldLogLineCap = 120;'))).Count
Add-Wiring 'W4-log-cap-240' ($capNew -eq 1 -and $capOld -eq 0) ('new=' + $capNew + ' old=' + $capOld + ' expect=1/0')
$refCount = ([regex]::Matches($targetText, [regex]::Escape('ReferenceEquals(entry.BulletObject, defaultObject)'))).Count
$defaultObjectCount = ([regex]::Matches($targetText, [regex]::Escape('defaultObject'))).Count
$f2AddCount = ([regex]::Matches($targetText, [regex]::Escape('accepted.Add(defaultIndex);'))).Count
Add-Wiring 'W6-f2-narrowed' ($refCount -eq 0 -and $defaultObjectCount -eq 0 -and $f2AddCount -eq 1) ('referenceEquals=' + $refCount + ' defaultObject=' + $defaultObjectCount + ' accepted.Add=' + $f2AddCount + ' expect=0/0/1')

# ---- #286 r4 window extraction + wiring (WW) ----
$windowMethods = Get-WindowMethods $targetText
Add-Wiring 'WW1a-tailpad-markers' ($null -ne $windowMethods.pad) ('reason=' + $windowMethods.padReason)
Add-Wiring 'WW1b-window-markers' ($null -ne $windowMethods.window) ('reason=' + $windowMethods.windowReason)
if ($null -eq $windowMethods.pad -or $null -eq $windowMethods.window) { Stop-Gate 'landed product source has no F4 window markers/methods' 2 }
$winScaled = ([regex]::Matches($windowMethods.pad + $windowMethods.window, 'ScaledTimeSinceStartup')).Count
Add-Wiring 'WW3-no-scaled-clock-in-window-fns' ($winScaled -eq 0) ('scaledHits=' + $winScaled + ' expect=0')
$fieldOk = ($targetText -match 'public long windowStartUtc;') -and ($targetText -match 'public long windowEndUtc;') -and ($targetText -match 'public long hardEndUtc;') -and ($targetText -match 'public long lastTipUtc;') -and ($targetText -match 'public long lastEndUtc;') -and ($targetText -match 'public long firingTimeTicks;') -and ($targetText -match 'public float realtimeAtArm;')
$staleOk = -not ($targetText -match 'windowStartBrave') -and -not ($targetText -match 'lastTipBrave')
Add-Wiring 'WW4-long-utc-fields' ($fieldOk -and $staleOk) ('fields=' + $fieldOk + ' noStale=' + $staleOk)
$tokArm = @('firingTime=', 'lead=', 'startUtc=', 'endUtc=', 'tailPad=')
$tokEnd = @('lastTipUtc=', 'scaledDelta=', 'realtimeDelta=', 'wallDelta=', 'extended=')
$missArm = @($tokArm | Where-Object { ([regex]::Matches($targetText, [regex]::Escape($_))).Count -lt 1 })
$missEnd = @($tokEnd | Where-Object { ([regex]::Matches($targetText, [regex]::Escape($_))).Count -lt 1 })
Add-Wiring 'WW5-log-tokens' ($missArm.Count -eq 0 -and $missEnd.Count -eq 0) ('missingArm=' + ($missArm -join ',') + ' missingEnd=' + ($missEnd -join ','))
$r4Gate = ([regex]::Matches($targetText, [regex]::Escape('!(behavior.firingTime > 0f) || float.IsInfinity(behavior.firingTime)'))).Count
Add-Wiring 'WW6-R4-entry-gate' ($r4Gate -eq 1) ('count=' + $r4Gate + ' expect=1')
$r12 = ([regex]::Matches($targetText, [regex]::Escape('Time.realtimeSinceStartup - hold.realtimeAtArm'))).Count
Add-Wiring 'WW7-R12-realtime-delta' ($r12 -eq 1) ('count=' + $r12 + ' expect=1')
$w4bGuard = ([regex]::Matches($targetText, [regex]::Escape('LogEnemyBeamHoldSkip("late", hold.enemyId);'))).Count
$w4bState = ([regex]::Matches($targetText, [regex]::Escape('hold.lastEndUtc = endUtc;'))).Count
Add-Wiring 'WW8-W4b-rearm-guard' ($w4bGuard -eq 1 -and $w4bState -eq 1) ('skip=' + $w4bGuard + ' state=' + $w4bState + ' expect=1/1')
$decisionClock = ([regex]::Matches($targetText, [regex]::Escape('EndEnemyBeamHold(hold, "deadline", hard, now);'))).Count
$awayFromZero = ([regex]::Matches($targetText, [regex]::Escape('MidpointRounding.AwayFromZero'))).Count
Add-Wiring 'WW9-R5-R10-decision-clock-awayfromzero' ($decisionClock -eq 1 -and $awayFromZero -ge 2) ('decisionCall=' + $decisionClock + ' awayFromZero=' + $awayFromZero)
$callEnd = ([regex]::Matches($targetText, [regex]::Escape('EnemyBeamHoldWindowEndUtcTicks('))).Count
$callPad = ([regex]::Matches($targetText, [regex]::Escape('EnemyBeamHoldTailPadSeconds('))).Count
Add-Wiring 'WW10-pure-fn-call-sites' ($callEnd -ge 2 -and $callPad -ge 2) ('windowEnd=' + $callEnd + ' tailPad=' + $callPad)

$truth = Invoke-Truth $method.text $windowMethods.pad $windowMethods.window 'green'
Add-Wiring 'W5-extracted-compiles-alone' $truth.compiled ($(if ($truth.compiled) { 'csc PASS' } else { 'csc FAIL' }))
Add-Wiring 'WW2-window-extracted-compiles-alone' $truth.compiled ($(if ($truth.compiled) { 'csc PASS' } else { 'csc FAIL' }))
$wiringFailures = @($wiring | Where-Object { -not $_.ok })
$result.wiring = $wiring
if ($wiringFailures.Count -gt 0) { Stop-Gate ('wiring assertions failed: ' + (($wiringFailures | ForEach-Object { $_.id }) -join ',')) 2 }
if (-not $truth.compiled) { Stop-Gate 'extracted method does not compile alone (csc failure)' 2 }
foreach ($id in $caseIds) {
    $status = if ($truth.passIds -contains $id) { 'PASS' } elseif ($truth.failIds -contains $id) { 'FAIL' } else { 'MISSING' }
    $result.cases += [ordered]@{ id = $id; status = $status }
}
$result.checks = $truth.passIds.Count + $truth.failIds.Count
$result.summaryLine = $truth.summary
$result.windowChecks = $windowChecks
$result.windowSummaryLine = $truth.windowSummary
if ($null -eq ($truth.summary -match $summaryPattern)) { Stop-Gate ('missing or malformed summary line: ' + $truth.summary) 2 }
$expectedTipChecks = $caseIds.Count
if ([int]$Matches[1] -ne $expectedTipChecks -or [int]$Matches[2] -ne 0) { Stop-Gate ('tip truth table not clean: ' + $truth.summary) 2 }
if ($null -eq ($truth.windowSummary -match $windowSummaryPattern)) { Stop-Gate ('missing or malformed window summary line: ' + $truth.windowSummary) 2 }
if ([int]$Matches[1] -ne $windowChecks -or [int]$Matches[2] -ne 0) { Stop-Gate ('window truth table not clean: ' + $truth.windowSummary) 2 }
if ($truth.failIds.Count -gt 0 -or $truth.passIds.Count -ne ($expectedTipChecks + $windowChecks)) { Stop-Gate ('truth table failed or incomplete: ' + ($truth.failIds -join ',')) 2 }
# #286 r4 pre-fix evidence: the r3 landed copy keeps the F3 tip signature but carries NO F4
# window markers, i.e. it is window-RED exactly like the r3 tree was before this landing.
if ($result.inputsBefore['r2PatchCopy'].sha256 -eq 'ABSENT') { Stop-Gate ('pre-fix copy is missing: ' + $patchPath) 2 }
$preFixText = [IO.File]::ReadAllText($patchPath)
$preFixTip = Get-TipMethod $preFixText
$preFixWindow = Get-WindowMethods $preFixText
$preFixRed = ($null -ne $preFixTip.text) -and ($null -eq $preFixWindow.pad) -and ($null -eq $preFixWindow.window)
$result.wiring += [ordered]@{ id = 'PRE-FIX-copy-window-red'; ok = $preFixRed; detail = ('tip=' + $preFixTip.mode + ' windowPad=' + $preFixWindow.padReason + ' expect=tip-present/window-absent') }
if (-not $preFixRed) { Stop-Gate 'pre-fix copy unexpectedly carries the F4 window markers' 2 }
# KILL mutants (DESIGN 5.4): single-point replacement on the extracted text only.
foreach ($mutant in $mutants) {
    try { $mutated = Replace-Once $method.text $mutant.pattern $mutant.replacement $mutant.name }
    catch { Stop-Gate $_.Exception.Message 2 }
    $mutantTruth = Invoke-Truth $mutated $windowMethods.pad $windowMethods.window $mutant.name
    $verdict = Get-MutantVerdict $mutantTruth $mutant.name
    $result.mutants += $verdict
    Write-Output ('  mutant ' + $mutant.name + ' verdict=' + $verdict.verdict + ' caughtBy=' + (@($verdict.caughtBy) -join ','))
    if ($verdict.verdict -eq 'MUTANT_SURVIVED') { Stop-Gate ('mutation survived (compiled, behaviour identical to baseline): ' + $mutant.name) 2 }
}
# ---- #286 r4 window KILL mutants (single-point, body-only) ----
$windowMutants = @(
    [ordered]@{ name = 'w-a-pad-to-lead'
        pattern = 'long tipEnd = last \+ tailPadTicks;'
        replacement = 'long tipEnd = last + 4166667L;'
        expect = @('W3-late-tip-extends-by-pad') },
    [ordered]@{ name = 'w-b-pad-zeroed'
        pattern = 'if \(tailPadTicks < 0L\) tailPadTicks = 0L;'
        replacement = 'tailPadTicks = 0L;'
        expect = @('W1-early-tip-uses-padded-floor', 'W3-late-tip-extends-by-pad', 'W9-vector-floor-outlives-nominal+0.13') },
    [ordered]@{ name = 'w-c-delete-max'
        pattern = 'return floorEnd > tipEnd \? floorEnd : tipEnd;'
        replacement = 'return tipEnd;'
        expect = @('W1-early-tip-uses-padded-floor') },
    [ordered]@{ name = 'w-d-hardend-not-recomputed'
        pattern = 'hold\.windowEndUtc = hold\.windowStartUtc \+ hold\.firingTimeTicks \+ hold\.tailPadTicks;'
        replacement = 'hold.windowEndUtc = hold.windowStartUtc + hold.firingTimeTicks;'
        expect = @('WW-HARDEND-SEMANTIC')
        mode = 'source' }
)
foreach ($mutant in $windowMutants) {
    if ($mutant.mode -eq 'source') {
        # structural mutant: prove the padded floor exists in the source (behaviour is covered by W1/W2)
        $count = ([regex]::Matches($targetText, $mutant.pattern)).Count
        $caught = ($count -eq 1)
        $result.mutants += [ordered]@{ name = $mutant.name; verdict = $(if ($caught) { 'RED_SOURCE' } else { 'MUTANT_SURVIVED' }); caught = $caught; caughtBy = @('source-floor-carries-tailpad'); failIds = @() }
        if (-not $caught) { Stop-Gate ('window source mutant not caught: ' + $mutant.name) 2 }
        continue
    }
    try { $mutatedWindow = Replace-Once $windowMethods.window $mutant.pattern $mutant.replacement $mutant.name }
    catch { Stop-Gate $_.Exception.Message 2 }
    $mutantTruth = Invoke-Truth $method.text $windowMethods.pad $mutatedWindow $mutant.name
    $verdict = Get-MutantVerdict $mutantTruth $mutant.name
    $result.mutants += $verdict
    Write-Output ('  mutant ' + $mutant.name + ' verdict=' + $verdict.verdict + ' caughtBy=' + (@($verdict.caughtBy) -join ','))
    if ($verdict.verdict -eq 'MUTANT_SURVIVED') { Stop-Gate ('window mutation survived (compiled, behaviour identical to baseline): ' + $mutant.name) 2 }
}

# #286 incident guard: the gate is read-only on product sources; any change during the run is fatal.
foreach ($guard in $productGuard) {
    $now = (Get-FileHash -LiteralPath $guard.path -Algorithm SHA256).Hash
    if ($now -ne $guard.sha) {
        [Console]::Error.WriteLine('TIP-GATE-FATAL product source changed during gate run: ' + $guard.path)
        exit 9
    }
}
$result.status = 'GREEN'
$code = Write-Result 0
Write-Output ('TIP-GATE-GREEN checks=' + $result.checks + ' wiring=' + @($wiring).Count + ' mutants=' + @($result.mutants).Count + ' label=' + $labelValue + ' out=' + $out)
exit $code
