#requires -Version 7.0
<#
.SYNOPSIS
    #281b F3' offline gate: extraction + 21-check truth table + wiring W1-W6 + KILL mutants.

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
    build/lane-281b-a1/offline/<label>/.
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
$patchPath = if ($PatchFile) { [IO.Path]::GetFullPath($PatchFile) } else { Join-Path $project 'build/lane-281-a1/patch-281/EtgMultiplayerEnemyBeamHold.cs' }

$labelValue = if ($Label) { $Label } else { 'tip-gate-' + $Expect.ToLowerInvariant() + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') }
if ($labelValue -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$') { throw ('bad label: ' + $labelValue) }
$out = [IO.Path]::GetFullPath((Join-Path $project ('build/lane-281b-a1/offline/' + $labelValue)))
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build/lane-281b-a1/offline')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw ('output escapes build/lane-281b-a1/offline: ' + $out) }
if (Test-Path -LiteralPath $out) { throw ('refusing to overwrite existing output: ' + $out) }
$null = New-Item -ItemType Directory -Path $out -Force

$caseIds = New-Object System.Collections.Generic.List[string]
for ($i = 0; $i -lt 112; $i++) { $caseIds.Add('A-side-' + $i.ToString('000')) }
foreach ($id in @(
    'R2-aim-tip1', 'R2-aim-tip5',
    'B-speed-ceiling-7.5', 'B-distance-floor-1.0', 'B-distance-ceiling-40.0',
    'R-speed-7.501', 'R-cruise-11', 'R-recent-2.0', 'R-speed-nan', 'R-recent-inf',
    'R-distance-0.999', 'R-distance-40.001', 'R-distance-nan'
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
        expect = @('R-distance-40.001') }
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
function Run-Exe([string]$name, [string]$exe) {
    $lines = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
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
$tipHead = 'internal static string EnemyBeamHoldTipSignature(float speed, float recent, float distance)'
function Get-TipMethod([string]$text) {
    $beginCount = ([regex]::Matches($text, [regex]::Escape($beginMarker))).Count
    $endCount = ([regex]::Matches($text, [regex]::Escape($endMarker))).Count
    if ($beginCount -eq 1 -and $endCount -eq 1) {
        $beginAt = $text.IndexOf($beginMarker, [StringComparison]::Ordinal)
        $endAt = $text.IndexOf($endMarker, $beginAt + $beginMarker.Length, [StringComparison]::Ordinal)
        if ($endAt -lt 0) { return [pscustomobject]@{ mode = 'markers'; text = $null; reason = 'marker-order' } }
        $inner = $text.Substring($beginAt + $beginMarker.Length, $endAt - ($beginAt + $beginMarker.Length))
        $method = Get-MethodByHead $inner $tipHead
        return [pscustomobject]@{ mode = 'markers'; text = $method; reason = $(if ($null -eq $method) { 'signature-inside-markers' } else { '' }) }
    }
    if ($beginCount -ne 0 -or $endCount -ne 0) { return [pscustomobject]@{ mode = 'markers'; text = $null; reason = ('marker-count=' + $beginCount + '/' + $endCount) } }
    $method = Get-MethodByHead $text $tipHead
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
function Invoke-Truth([string]$methodText, [string]$name) {
    $wrapper = New-WrapperSource $methodText $name
    $exe = Join-Path $out ('TipGate-' + $name + '.exe')
    $coreRefs = @( ('-r:' + (Join-Path $managed 'mscorlib.dll')), ('-r:' + (Join-Path $managed 'System.dll')) )
    $flags = @('-nologo', '-utf8output', '-codepage:65001', '-noconfig', '-nostdlib+', '-langversion:5', '-target:exe', ('-out:' + $exe))
    $compile = Compile-Response ('truth-' + $name) $flags (@($wrapper, $fixture) + $coreRefs)
    if ($compile.exit -ne 0) { return [pscustomobject]@{ compiled = $false; exit = -1; lines = $compile.log; passIds = @(); failIds = @(); summary = '' } }
    $run = Run-Exe ('truth-' + $name) $exe
    $passIds = New-Object System.Collections.Generic.List[string]
    $failIds = New-Object System.Collections.Generic.List[string]
    $summary = ''
    foreach ($line in $run.lines) {
        if ($line -match '^PASS (\S+)') { $passIds.Add($Matches[1]) }
        elseif ($line -match '^FAIL (\S+)') { $failIds.Add($Matches[1]) }
        elseif ($line -match $summaryPattern) { $summary = $line }
    }
    return [pscustomobject]@{ compiled = $true; exit = $run.exit; lines = $run.lines; passIds = @($passIds); failIds = @($failIds); summary = $summary }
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
    $r2Sem = '        internal static string EnemyBeamHoldTipSignature(float speed, float recent, float distance)' + $lf +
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
    $truth = Invoke-Truth $method.text 'red'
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
    @('W1-tipReject-call', 'string tipReject = EnemyBeamHoldTipSignature(velocity, recent, distance);'),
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

$truth = Invoke-Truth $method.text 'green'
Add-Wiring 'W5-extracted-compiles-alone' $truth.compiled ($(if ($truth.compiled) { 'csc PASS' } else { 'csc FAIL' }))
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
if ($null -eq ($truth.summary -match $summaryPattern)) { Stop-Gate ('missing or malformed summary line: ' + $truth.summary) 2 }
$expectedChecks = $caseIds.Count
if ([int]$Matches[1] -ne $expectedChecks -or [int]$Matches[2] -ne 0) { Stop-Gate ('truth table not clean: ' + $truth.summary) 2 }
if ($truth.failIds.Count -gt 0 -or $truth.passIds.Count -ne $expectedChecks) { Stop-Gate ('truth table failed or incomplete: ' + ($truth.failIds -join ',')) 2 }
# r2 patch copy must stay red (DESIGN 5.5 step 3): no markers and no F3 signature.
if ($result.inputsBefore['r2PatchCopy'].sha256 -eq 'ABSENT') { Stop-Gate ('r2 patch copy is missing: ' + $patchPath) 2 }
$r2Method = Get-TipMethod ([IO.File]::ReadAllText($patchPath))
$r2Red = ($null -eq $r2Method.text)
$result.wiring += [ordered]@{ id = 'R2-copy-red'; ok = $r2Red; detail = ('mode=' + $r2Method.mode + ' reason=' + $r2Method.reason + ' expect=no-signature') }
if (-not $r2Red) { Stop-Gate 'r2 patch copy unexpectedly carries the F3 signature' 2 }
# KILL mutants (DESIGN 5.4): single-point replacement on the extracted text only.
foreach ($mutant in $mutants) {
    try { $mutated = Replace-Once $method.text $mutant.pattern $mutant.replacement $mutant.name }
    catch { Stop-Gate $_.Exception.Message 2 }
    $mutantTruth = Invoke-Truth $mutated $mutant.name
    if (-not $mutantTruth.compiled) { Stop-Gate ('mutant does not compile: ' + $mutant.name) 2 }
    $missing = @($mutant.expect | Where-Object { -not ($mutantTruth.failIds -contains $_) })
    $caught = ($missing.Count -eq 0)
    $result.mutants += [ordered]@{ name = $mutant.name; caught = $caught; expected = @($mutant.expect); failIds = @($mutantTruth.failIds) }
    if (-not $caught) { Stop-Gate ('mutation not caught by a MISMATCH: ' + $mutant.name + ' missing=' + ($missing -join ',')) 2 }
}
$result.status = 'GREEN'
$code = Write-Result 0
Write-Output ('TIP-GATE-GREEN checks=' + $result.checks + ' wiring=' + @($wiring).Count + ' mutants=' + @($result.mutants).Count + ' label=' + $labelValue + ' out=' + $out)
exit $code
