<#
.SYNOPSIS
    Controls for tools/build_review_candidate.ps1 (issue #4, rework F9).

.DESCRIPTION
    Proves with real different setups that the private candidate build refuses what it must:

      * full input identity: an equally-sized content change inside a source, a PNG resource,
        a reference, the build entry, the tool or the control runner all fail as DRIFT, and so
        does dropping a resource or a reference from the set (membership / missing);
      * AST parity: a build entry whose COMMENT still contains the old flags but whose real
        $compileArgs changed fails as PARITY_MISMATCH (a text search would have passed);
      * refusals: conflicting modes, no sources, a missing reference file, a missing compiler,
        a corrupted AST-resolved value, a genuine compiler error (with its literal CS
        diagnostics) and a bounded compile timeout;
      * retention is refused unless every fence and the cleanup confirmation passed;
      * the shared build output and the shared response file are never modified;
      * cleanup capacity is reported as real bytes/files before and after deletion.

    Fence controls run against a synthetic mirror inside this suite's own Temp fixture. Real
    sources and real game references are never modified. The real current product compile runs
    once at the end and reports a determinate verdict.
#>
param([switch]$SkipRealCompile, [switch]$SyntheticCleanupFailure, [switch]$SyntheticMeasureFailure, [switch]$SyntheticUnprovenChild, [switch]$SyntheticUndrainedChild, [switch]$SyntheticDrainFailure, [switch]$NestedControl)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = Split-Path -Parent $PSScriptRoot
$tool = Join-Path $project 'tools\build_review_candidate.ps1'
$runner = Join-Path $project 'tests\test_build_review_candidate.ps1'
$entry = Join-Path $project 'build_and_run.ps1'
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$stamp = Get-Date -Format 'yyyyMMdd-HHmmssfff'
$fixture = Join-Path $tempRoot ('issue4-controls-' + [guid]::NewGuid().ToString('N'))
$localDir = Join-Path $project ('local\issue4-controls-' + $stamp + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$sharedDll = Join-Path $project 'build\EtgMultiplayerMod.dll'
$sharedRsp = Join-Path $project 'build\product-compile.rsp'
$referenceNames = @(
    'managed\mscorlib.dll', 'managed\System.dll', 'managed\System.Core.dll',
    'managed\Assembly-CSharp.dll', 'managed\Assembly-CSharp-firstpass.dll', 'managed\PlayMaker.dll',
    'managed\UnityEngine.dll', 'managed\UnityEngine.CoreModule.dll', 'managed\UnityEngine.ImageConversionModule.dll',
    'managed\UnityEngine.PhysicsModule.dll', 'managed\UnityEngine.Physics2DModule.dll', 'managed\UnityEngine.IMGUIModule.dll',
    'managed\UnityEngine.ParticleSystemModule.dll', 'managed\UnityEngine.TextRenderingModule.dll',
    'managed\UnityEngine.JSONSerializeModule.dll', 'bepinex\core\BepInEx.dll', 'bepinex\core\0Harmony.dll'
)

function Assert-Under([string]$path, [string]$root, [string]$label) {
    $full = [IO.Path]::GetFullPath($path)
    $rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\')
    if (-not $full.StartsWith($rootFull + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "PATH_ESCAPES_ROOT($label): $full" }
    return $full
}
function Assert-NoReparseAncestors([string]$path) {
    $current = [IO.Path]::GetFullPath($path)
    while ($true) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_ANCESTOR: $current" }
        }
        $parent = [IO.Path]::GetDirectoryName($current)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $current) { break }
        $current = $parent
    }
}
function Get-TreeStat([string]$root) {
    if (-not (Test-Path -LiteralPath $root)) { return [ordered]@{ bytes = [long]0; files = 0 } }
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -Force -File)
    $sum = [long]0
    foreach ($file in $files) { $sum += $file.Length }
    return [ordered]@{ bytes = $sum; files = $files.Count }
}
function Get-FileIdentity([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return 'ABSENT' }
    return ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash + ':' + (Get-Item -LiteralPath $path).Length)
}
function Get-ResultPathFromOutput([string]$output) {
    # Every tool run prints the exact result path it wrote, so each sub-call is associated with its
    # own record. There is no directory-order guessing and no shared "latest result" lookup.
    $match = [regex]::Match($output, 'result=([^\r\n]+)')
    if (-not $match.Success) { return '' }
    $path = $match.Groups[1].Value.Trim()
    if (-not (Test-Path -LiteralPath $path)) { return '' }
    return $path
}
function Get-ResultFromOutput([string]$output) {
    $path = Get-ResultPathFromOutput $output
    if (-not $path) { return $null }
    return (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json)
}
function Get-TreeReparsePaths([string]$root) {
    # A reparse point below the fixture is an escape candidate: the round must never delete through
    # it, and an enumeration failure is UNKNOWN rather than "clean".
    if (-not (Test-Path -LiteralPath $root)) { return @() }
    $found = New-Object System.Collections.ArrayList
    foreach ($item in @(Get-ChildItem -LiteralPath $root -Recurse -Force -ErrorAction Stop)) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { [void]$found.Add($item.FullName) }
    }
    return @($found)
}
function Assert-AllChildrenExited {
    # The round may delete its own inputs only once every child it started has a proven terminal
    # state. An unproven child is UNKNOWN, and UNKNOWN is never a pass.
    $unproven = New-Object System.Collections.ArrayList
    foreach ($child in $script:roundChildren) {
        if ([int]$child.pid -le 0) { [void]$unproven.Add('ROUND_CHILD_PID_INVALID: ' + $child.name + ':' + $child.pid); continue }
        if (-not $child.exited) { [void]$unproven.Add('ROUND_CHILD_NOT_EXITED: ' + $child.name + ':' + $child.pid); continue }
        if ($null -eq $child.exit) { [void]$unproven.Add('ROUND_CHILD_EXIT_UNKNOWN: ' + $child.name + ':' + $child.pid); continue }
        if (-not $child.drained) { [void]$unproven.Add('ROUND_CHILD_DRAIN_UNKNOWN: ' + $child.name + ':' + $child.pid); continue }
    }
    if ($unproven.Count -gt 0) { throw (($unproven) -join ' | ') }
}
function Get-DescendantProcessIds([int]$parentPid) {
    # The parent PID exiting does not prove that what it started is gone. An OS query failure is
    # UNKNOWN (-1), never "no descendants".
    try {
        $ids = New-Object System.Collections.ArrayList
        foreach ($proc in @(Get-CimInstance -ClassName Win32_Process -Filter ("ParentProcessId=" + $parentPid) -ErrorAction Stop)) {
            [void]$ids.Add([int]$proc.ProcessId)
        }
        return @($ids)
    } catch { return @(-1) }
}
function Assert-NoLiveDescendants {
    foreach ($child in $script:roundChildren) {
        foreach ($descendant in @($child.descendants)) {
            if ([int]$descendant -lt 0) { throw ("DESCENDANT_UNKNOWN: " + $child.name + ':' + $child.pid) }
            if (Get-Process -Id ([int]$descendant) -ErrorAction SilentlyContinue) {
                throw ("DESCENDANT_ALIVE: " + $child.name + ':' + $descendant)
            }
        }
    }
}function Assert-CleanupAdmissible([string]$root, [string[]]$links) {
    # Refuses to recurse while a registered link or any unknown reparse point is still below the
    # fixture: link removal is per item and verified, never bypassed by deleting the whole root.
    $remaining = @()
    foreach ($link in $links) { if (Test-Path -LiteralPath $link) { $remaining += $link } }
    if ($remaining.Count -gt 0) { throw ("LINK_STILL_PRESENT: " + ($remaining -join ',')) }
    $reparse = @(Get-TreeReparsePaths $root)
    if ($reparse.Count -gt 0) { throw ("SUBTREE_REPARSE: " + ($reparse -join ',')) }
}
function New-Mirror([string]$dir, [string]$entryVariant) {
    foreach ($sub in @('src', 'docs\lobby-v1\assets\sprites', 'docs\lobby-v1\assets\browser-sprites', 'managed', 'bepinex\core')) {
        New-Item -ItemType Directory -Path (Join-Path $dir $sub) -Force | Out-Null
    }
    [IO.File]::WriteAllText((Join-Path $dir 'src\a.cs'), "public class A { }`r`n")
    [IO.File]::WriteAllText((Join-Path $dir 'src\b.cs'), "public class B { }`r`n")
    [IO.File]::WriteAllBytes((Join-Path $dir 'docs\lobby-v1\assets\sprites\a.png'), [byte[]](1, 2, 3, 4, 5, 6, 7, 8))
    [IO.File]::WriteAllBytes((Join-Path $dir 'docs\lobby-v1\assets\browser-sprites\b.png'), [byte[]](9, 10, 11, 12, 13, 14, 15, 16))
    foreach ($name in $referenceNames) {
        [IO.File]::WriteAllBytes((Join-Path $dir $name), [byte[]](77, 90, 0, 0, 1, 2, 3, 4))
    }
    $entryText = Get-Content -LiteralPath $entry -Raw
    if ($entryVariant -eq 'comment-only-tokens') {
        $entryText = ($entryText -replace "'-optimize\+'", "'-debug+'")
        $entryText = "# legacy flags for readers: -nologo -utf8output -codepage:65001 -nostdlib+ -target:library -langversion:5 -optimize+`r`n" + $entryText
    }
    if ($entryVariant -eq 'second-assignment') { $entryText = $entryText + "`r`n`$compileArgs = @('-nologo')`r`n" }
    if ($entryVariant -eq 'append-args') { $entryText = $entryText + "`r`n`$compileArgs += '-optimize-'`r`n" }
    if ($entryVariant -eq 'resource-logical-name') { $entryText = $entryText.Replace('EtgmSprites.$folder.$($_.Name)', 'EtgmSpritesX.$folder.$($_.Name)') }
    if ($entryVariant -eq 'sprite-suffix') { $entryText = $entryText.Replace('EtgmSprites.$folder.$($_.Name)"', 'EtgmSprites.$folder.$($_.Name)BAD"') }
    if ($entryVariant -eq 'index-assignment') { $entryText = $entryText + "`r`n`$compileArgs[0] = '-debug+'`r`n" }
    if ($entryVariant -eq 'extra-csc-arg') { $entryText = $entryText.Replace('& $csc -noconfig "@$response"', '& $csc -noconfig "@$response" -verbose') }
    [IO.File]::WriteAllText((Join-Path $dir 'build_and_run.ps1'), $entryText)
    Copy-Item -LiteralPath $tool -Destination (Join-Path $dir 'build_review_candidate.ps1')
    Copy-Item -LiteralPath $runner -Destination (Join-Path $dir 'test_build_review_candidate.ps1')
    return $dir
}

$controls = New-Object System.Collections.ArrayList
$checks = 0
function Check([bool]$condition, [string]$label) {
    if (-not $condition) { throw ("FAILED: " + $label) }
    $script:checks++
}
$script:roundChildren = New-Object System.Collections.ArrayList
$nestedObservations = New-Object System.Collections.ArrayList
$script:createdLinks = New-Object System.Collections.ArrayList
function Invoke-Control([string]$name, [string[]]$toolArgs, [bool]$expectZeroExit, [string]$expectToken, [int]$timeoutSeconds = 600, [string]$file = '', [string]$exitMode = '') {
    if (-not $file) { $file = $tool }
    $outPath = Join-Path $fixture ('.ctl-' + [guid]::NewGuid().ToString('N') + '.out')
    $errPath = Join-Path $fixture ('.ctl-' + [guid]::NewGuid().ToString('N') + '.err')
    $quoted = @('-NoProfile', '-File', ('"' + $file + '"'))
    foreach ($arg in $toolArgs) { $quoted += $(if ($arg -match '\s') { '"' + $arg + '"' } else { $arg }) }
    $started = Get-Date
    $proc = Start-Process -FilePath $pwsh -ArgumentList ($quoted -join ' ') -WindowStyle Hidden -PassThru -RedirectStandardOutput $outPath -RedirectStandardError $errPath
    # Registered the instant Start returned: this round owns the PID from here on, even if the
    # control throws, the token assertion fails, or the terminal is interrupted.
    $entry = [ordered]@{ name = $name; pid = $proc.Id; startedUtc = $started.ToUniversalTime().ToString('o')
        exited = $false; exit = $null; timedOut = $false; waitedMs = 0; file = (Split-Path -Leaf $file)
        descendants = @(); drained = $false; logsRetained = $false }
    [void]$script:roundChildren.Add($entry)
    try {
        if (-not $proc.WaitForExit($timeoutSeconds * 1000)) {
            $entry.timedOut = $true
            try { $proc.Kill() } catch { }
            $proc.WaitForExit(30000) | Out-Null
        }
        $entry.exited = [bool]$proc.HasExited
        if ($entry.exited) { $entry.exit = $proc.ExitCode }
    } finally {
        $entry.waitedMs = [int]((Get-Date) - $started).TotalMilliseconds
    }
    $entry.descendants = @(Get-DescendantProcessIds $entry.pid)
    if ($SyntheticDrainFailure -and $script:roundChildren.Count -eq 1) {
        # A real child with a real terminal state whose log is genuinely unreadable: the drain path
        # below must fail for real, retain the evidence and refuse the round. Applied to exactly one
        # child so the rest of the round is unaffected.
        if (Test-Path -LiteralPath $outPath) { Remove-Item -LiteralPath $outPath -Force }
        New-Item -ItemType Directory -Path $outPath -Force | Out-Null
    }
    $output = ''
    if ($entry.exited) {
        # Bounded drain: only a child with a proven terminal state has finished writing its logs.
        # The log size must be stable across two consecutive polls first, otherwise the parent can
        # read a truncated file and mistake a real verdict for an empty one.
        $stable = 0
        $lastSize = -2
        for ($poll = 0; $poll -lt 10 -and $stable -lt 2; $poll++) {
            $size = -1
            try { if (Test-Path -LiteralPath $outPath) { $size = [long](Get-Item -LiteralPath $outPath).Length } } catch { $size = -1 }
            if ($size -eq $lastSize) { $stable++ } else { $stable = 0; $lastSize = $size }
            if ($stable -lt 2) { Start-Sleep -Milliseconds 100 }
        }
        $entry.drainStable = ($stable -ge 2)
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try {
                $output = ''
                if (Test-Path -LiteralPath $outPath) { $output += [IO.File]::ReadAllText($outPath) }
                if (Test-Path -LiteralPath $errPath) { $output += [IO.File]::ReadAllText($errPath) }
                $entry.drained = $true
                break
            } catch { $entry.drained = $false; $entry.drainError = [string]$_.Exception.Message; Start-Sleep -Milliseconds 200 }
        }
        if (-not $entry.drainStable) {
            # The log never stopped growing inside the bounded window: nothing about it is proven.
            $entry.drained = $false
            $entry.drainError = 'log size never stabilised'
        }
        if ($entry.drained) {
            Remove-Item -LiteralPath $outPath, $errPath -Force -ErrorAction SilentlyContinue
        } else {
            # A read failure is not a licence to delete. The logs stay as evidence, the reason is
            # recorded, and the drain gate refuses the round.
            $entry.logsRetained = $true
        }
    } else {
        # An unproven child may still be writing: its logs are neither read nor deleted.
        $entry.logsRetained = $true
    }
    $script:lastResultPath = Get-ResultPathFromOutput $output
    $script:lastControlOutput = $output
    $exit = $(if ($null -eq $entry.exit) { -1 } else { [int]$entry.exit })
    # The record is written before the token assertion so a failing control is still diagnosable.
    [void]$controls.Add([ordered]@{ name = $name; args = ($toolArgs -join ' '); exit = $exit; pid = $entry.pid
        exited = $entry.exited; timedOut = $entry.timedOut; waitedMs = $entry.waitedMs
        expected = $(if ($expectZeroExit) { 'zero' } else { 'non-zero' }); token = $expectToken
        output = ((@($output -split "\r?\n" | Where-Object { $_.Trim() -ne '' }) | Select-Object -Last 2) -join ' | ') })
    if ($exitMode -eq 'any') {
        Check ($null -ne $entry.exit) ("$name recorded a determinate exit=$exit (either verdict accepted)")
    } else {
        $ok = if ($expectZeroExit) { $exit -eq 0 } else { $exit -ne 0 }
        Check $ok ("$name exit=$exit (expected $(if ($expectZeroExit) { '0' } else { 'non-zero' }))")
    }
    if ($expectToken) { Check ($output.Contains($expectToken)) ("$name output mentions $expectToken") }
    return (Get-ResultFromOutput $output)
}

$sharedDllBefore = Get-FileIdentity $sharedDll
$sharedRspBefore = Get-FileIdentity $sharedRsp
$tempBefore = @(Get-ChildItem -LiteralPath $tempRoot -Directory -Filter 'issue4-candidate-build-*' -ErrorAction SilentlyContinue).Count

if (Test-Path -LiteralPath $fixture) { throw "FIXTURE_ROOT_NOT_FRESH: $fixture" }
$fixture = Assert-Under $fixture $tempRoot 'fixture'
Assert-NoReparseAncestors $fixture
try {
    # Every creation of this round happens inside the try so the finally always owns it.
    New-Item -ItemType Directory -Path $fixture | Out-Null
    # ---- mirror-based full-identity fence controls (PlanOnly, no compiler) ----
    $clean = New-Mirror (Join-Path $fixture 'issue4-mirror-clean') 'real'
    [void](Invoke-Control 'mirror-plan-only' @('-PlanOnly', '-SyntheticInputRoot', $clean) $true 'PASS stage=plan-only')
    foreach ($kind in @('source', 'resource', 'reference', 'entry', 'tool', 'runner')) {
        $mirror = New-Mirror (Join-Path $fixture ('issue4-mirror-' + $kind)) 'real'
        [void](Invoke-Control ('equal-length-' + $kind + '-change') @('-PlanOnly', '-SyntheticInputRoot', $mirror, '-SyntheticMutateAfterPre', $kind) $false 'DRIFT')
    }
    $dropRes = New-Mirror (Join-Path $fixture 'issue4-mirror-drop-resource') 'real'
    [void](Invoke-Control 'resource-membership-drop' @('-PlanOnly', '-SyntheticInputRoot', $dropRes, '-SyntheticDropResource') $false 'DRIFT')
    $dropRef = New-Mirror (Join-Path $fixture 'issue4-mirror-drop-reference') 'real'
    [void](Invoke-Control 'reference-membership-drop' @('-PlanOnly', '-SyntheticInputRoot', $dropRef, '-SyntheticDropReference') $false 'DRIFT')
    $emptySrc = New-Mirror (Join-Path $fixture 'issue4-mirror-empty-src') 'real'
    Remove-Item -LiteralPath (Join-Path $emptySrc 'src\a.cs'), (Join-Path $emptySrc 'src\b.cs') -Force
    [void](Invoke-Control 'no-sources' @('-PlanOnly', '-SyntheticInputRoot', $emptySrc) $false 'NO_SOURCES')
    $commentEntry = New-Mirror (Join-Path $fixture 'issue4-mirror-comment-entry') 'comment-only-tokens'
    [void](Invoke-Control 'ast-parity-comment-decoy' @('-PlanOnly', '-SyntheticInputRoot', $commentEntry) $false 'PARITY_MISMATCH')
    $driftEntry = New-Mirror (Join-Path $fixture 'issue4-mirror-drift-entry') 'real'
    [void](Invoke-Control 'ast-value-drift' @('-PlanOnly', '-SyntheticInputRoot', $driftEntry, '-SyntheticEntryDrift') $false 'PARITY_MISMATCH')
    $secondAssign = New-Mirror (Join-Path $fixture 'issue4-mirror-second-assignment') 'second-assignment'
    [void](Invoke-Control 'ast-second-assignment-refused' @('-PlanOnly', '-SyntheticInputRoot', $secondAssign) $false 'PARITY_UNSUPPORTED')
    $appendArgs = New-Mirror (Join-Path $fixture 'issue4-mirror-append-args') 'append-args'
    [void](Invoke-Control 'ast-append-assignment-refused' @('-PlanOnly', '-SyntheticInputRoot', $appendArgs) $false 'PARITY_UNSUPPORTED')
    $logicalName = New-Mirror (Join-Path $fixture 'issue4-mirror-resource-logical-name') 'resource-logical-name'
    [void](Invoke-Control 'resource-logical-name-drift-refused' @('-PlanOnly', '-SyntheticInputRoot', $logicalName) $false 'PARITY_UNSUPPORTED')
    $suffixEntry = New-Mirror (Join-Path $fixture 'issue4-mirror-sprite-suffix') 'sprite-suffix'
    [void](Invoke-Control 'resource-suffix-decoy-refused' @('-PlanOnly', '-SyntheticInputRoot', $suffixEntry) $false 'PARITY_UNSUPPORTED')
    $indexEntry = New-Mirror (Join-Path $fixture 'issue4-mirror-index-assignment') 'index-assignment'
    [void](Invoke-Control 'index-assignment-refused' @('-PlanOnly', '-SyntheticInputRoot', $indexEntry) $false 'PARITY_UNSUPPORTED')
    $extraArgEntry = New-Mirror (Join-Path $fixture 'issue4-mirror-extra-csc-arg') 'extra-csc-arg'
    [void](Invoke-Control 'extra-csc-argument-refused' @('-PlanOnly', '-SyntheticInputRoot', $extraArgEntry) $false 'PARITY_UNSUPPORTED')

    # ---- destructive switches are refused before anything is created or changed ----
    $realRef = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed\Assembly-CSharp.dll'
    $realRefBefore = Get-FileIdentity $realRef
    [void](Invoke-Control 'destructive-drop-reference-without-mirror' @('-PlanOnly', '-SyntheticDropReference') $false 'DESTRUCTIVE_SYNTHETIC_WITHOUT_MIRROR')
    [void](Invoke-Control 'destructive-mutate-without-mirror' @('-PlanOnly', '-SyntheticMutateAfterPre', 'source') $false 'DESTRUCTIVE_SYNTHETIC_WITHOUT_MIRROR')
    [void](Invoke-Control 'destructive-drop-resource-without-mirror' @('-PlanOnly', '-SyntheticDropResource') $false 'DESTRUCTIVE_SYNTHETIC_WITHOUT_MIRROR')
    Check ((Get-FileIdentity $realRef) -eq $realRefBefore) 'the real game reference file was untouched by the refused destructive controls'
    [void](Invoke-Control 'mirror-outside-temp-refused' @('-PlanOnly', '-SyntheticInputRoot', (Join-Path $project 'src')) $false 'SYNTHETIC_MIRROR_NOT_UNDER_TEMP')
    $junction = Join-Path $fixture 'issue4-mirror-link'
    New-Item -ItemType Junction -Path $junction -Target (Join-Path $project 'src') | Out-Null
    [void]$script:createdLinks.Add($junction)
    [void](Invoke-Control 'mirror-reparse-escape-refused' @('-PlanOnly', '-SyntheticInputRoot', $junction, '-SyntheticDropReference') $false 'SYNTHETIC_MIRROR_REPARSE_ANCESTOR')
    # The cleanup gate must refuse while the link is still below the fixture and accept only once
    # the link itself is gone: a recursive delete of the root is never the way out.
    $refused = $false
    try { Assert-CleanupAdmissible $fixture @($junction) } catch { $refused = $true }
    Check $refused 'the cleanup gate refuses to recurse while the registered link is present'
    Check (@(Get-TreeReparsePaths $fixture).Count -eq 1) 'the subtree reparse scan finds the synthetic link'
    Remove-Item -LiteralPath $junction -Force
    Check (-not (Test-Path -LiteralPath $junction)) 'the synthetic junction was removed'
    Check (@(Get-TreeReparsePaths $fixture).Count -eq 0) 'the subtree reparse scan is clean after link removal'
    $refused = $false
    try { Assert-CleanupAdmissible $fixture @($junction) } catch { $refused = $true }
    Check (-not $refused) 'the cleanup gate accepts once the link is gone'

    # ---- bounded negative controls for this round's own failure semantics ----
    $refused = $false
    try { Assert-AllChildrenExited } catch { $refused = $true }
    Check (-not $refused) 'the child gate passes while every recorded child has exited'
    [void]$script:roundChildren.Add([ordered]@{ name = 'synthetic-live'; pid = 1; exited = $false })
    $refused = $false
    try { Assert-AllChildrenExited } catch { $refused = $true }
    Check $refused 'the child gate refuses while any recorded child has no proven exit'
    $script:roundChildren.RemoveAt($script:roundChildren.Count - 1)
    [void](Invoke-Control 'bounded-child-timeout' @('-PlanOnly') $false '' 0)
    $killed = @($script:roundChildren | Where-Object { $_.name -eq 'bounded-child-timeout' })
    Check ($killed.Count -eq 1 -and [int]$killed[0].pid -gt 0) 'the bounded child recorded a real PID the moment Start returned'
    Check ($killed[0].timedOut -eq $true) 'the bounded child was recorded as timed out'
    Check ($killed[0].exited -eq $true) 'the bounded child reached a proven terminal state after the kill'
    if (-not $SyntheticCleanupFailure -and -not $SyntheticMeasureFailure -and -not $SyntheticUnprovenChild -and -not $SyntheticUndrainedChild -and -not $SyntheticDrainFailure -and -not $NestedControl) {
        $cleanupNegative = Invoke-Control 'suite-cleanup-failure-is-nonzero' @('-SkipRealCompile', '-NestedControl', '-SyntheticCleanupFailure') $false 'SUITE_CLEANUP_NOT_CLEAN' 600 $runner
        Check ($null -ne $cleanupNegative -and $cleanupNegative.ok -eq $false) 'the cleanup-failure control recorded ok=false'
        Check (@($cleanupNegative.fixtureCleanup.residual).Count -gt 0) 'the cleanup-failure control recorded a residual reason'
        Check ($cleanupNegative.fixtureCleanup.ok -eq $false) 'the cleanup-failure control did not claim a clean fixture'
        $measureNegative = Invoke-Control 'suite-measure-failure-is-nonzero' @('-SkipRealCompile', '-NestedControl', '-SyntheticMeasureFailure') $false 'SUITE_CLEANUP_NOT_CLEAN' 600 $runner
        Check ($null -ne $measureNegative -and $measureNegative.ok -eq $false) 'the measurement-failure control recorded ok=false'
        Check (((@($measureNegative.fixtureCleanup.residual) -join ',') -match 'measure')) 'the measurement-failure control recorded a measurement residual'
        # The real deletion entry: an unproven child must forbid every destructive action, and a
        # legal terminal state must still delete for real.
        $unproven = Invoke-Control 'suite-unproven-child-blocks-deletion' @('-SkipRealCompile', '-NestedControl', '-SyntheticUnprovenChild') $false 'SUITE_CLEANUP_NOT_CLEAN' 600 $runner
        Check ($null -ne $unproven -and $unproven.ok -eq $false) 'the unproven-child control recorded ok=false'
        Check ([int]$unproven.deletionAdmission.performed -eq 0) 'an unproven child forbids every deletion (zero performed)'
        Check (((@($unproven.deletionAdmission.blocked) -join ',') -match 'ROUND_CHILD_NOT_EXITED')) 'the unproven child is named as the blocking reason'
        Check (Test-Path -LiteralPath ([string]$unproven.fixtureCleanup.root)) 'the unproven-child control left a real residual fixture'
        Check (@(@($unproven.roundChildren) | Where-Object { $_.synthetic -eq $true }).Count -eq 1) 'the unproven record is marked synthetic rather than asserted as an OS fact'
        # Reviewer counterexample: exited=true with NO drain evidence used to delete. It must now
        # refuse every destructive action and leave a real residual.
        $undrained = Invoke-Control 'suite-undrained-child-blocks-deletion' @('-SkipRealCompile', '-NestedControl', '-SyntheticUndrainedChild') $false 'SUITE_CLEANUP_NOT_CLEAN' 600 $runner
        Check ($null -ne $undrained -and $undrained.ok -eq $false) 'the undrained-child control recorded ok=false'
        Check ([int]$undrained.deletionAdmission.performed -eq 0) 'an exited child without drain evidence forbids every deletion (zero performed)'
        Check (((@($undrained.deletionAdmission.blocked) -join ',') -match 'ROUND_CHILD_DRAIN_UNKNOWN')) 'the missing drain evidence is the named blocking reason'
        Check (Test-Path -LiteralPath ([string]$undrained.fixtureCleanup.root)) 'the undrained-child control left a real residual fixture'
        Check (@(@($undrained.roundChildren) | Where-Object { $_.name -eq 'synthetic-undrained' -and $_.exited -eq $true -and $_.drained -eq $false }).Count -eq 1) 'the undrained record keeps exited=true with drained=false, exactly the reviewer counterexample'
        # The same gate on a real child whose log is genuinely unreadable: the real drain path fails,
        # the logs are retained and nothing is deleted.
        $drainFail = Invoke-Control 'suite-real-drain-failure-blocks-deletion' @('-SkipRealCompile', '-NestedControl', '-SyntheticDrainFailure') $false '' 600 $runner
        Check ($null -ne $drainFail -and $drainFail.ok -eq $false) 'the real drain-failure control recorded ok=false'
        Check ([int]$drainFail.deletionAdmission.performed -eq 0) 'a real drain failure forbids every deletion (zero performed)'
        Check (((@($drainFail.deletionAdmission.blocked) -join ',') -match 'ROUND_CHILD_DRAIN_UNKNOWN')) 'the real read failure is the named blocking reason'
        Check (Test-Path -LiteralPath ([string]$drainFail.fixtureCleanup.root)) 'the real drain-failure control left a real residual fixture'
        $drainEntry = @(@($drainFail.roundChildren) | Where-Object { $_.drained -eq $false -and $_.logsRetained -eq $true })[0]
        Check ($null -ne $drainEntry -and $drainEntry.exited -eq $true -and [int]$drainEntry.pid -gt 0) 'the failed drain belongs to a real child with a valid pid and a proven terminal state'
        Check ([bool]$drainEntry.synthetic -eq $false) 'the failed drain is a real child, not a declared synthetic record'
        $positive = Invoke-Control 'suite-legal-terminal-deletes-fixture' @('-SkipRealCompile', '-NestedControl') $true '' 600 $runner
        Check ($null -ne $positive -and $positive.ok -eq $true) 'the legal-terminal control passed'
        Check ([int]$positive.deletionAdmission.performed -ge 1) 'a legal terminal state performs the deletion'
        Check (-not (Test-Path -LiteralPath ([string]$positive.fixtureCleanup.root))) 'the legal-terminal control really removed its fixture'
        $nestedRecords = @(
            [ordered]@{ name = 'suite-cleanup-failure-is-nonzero'; record = $cleanupNegative },
            [ordered]@{ name = 'suite-measure-failure-is-nonzero'; record = $measureNegative },
            [ordered]@{ name = 'suite-unproven-child-blocks-deletion'; record = $unproven },
            [ordered]@{ name = 'suite-undrained-child-blocks-deletion'; record = $undrained },
            [ordered]@{ name = 'suite-real-drain-failure-blocks-deletion'; record = $drainFail; expectUnproven = $true })
        foreach ($item in $nestedRecords) {
            $entry = @($script:roundChildren | Where-Object { $_.name -eq $item.name })[0]
            Check ($null -ne $entry -and $entry.exited -eq $true) ("the nested control " + $item.name + " recorded a real terminal child of this round")
            Check (@($entry.descendants).Count -eq 0) ("the nested control " + $item.name + " recorded no live descendant")
            $record = $item.record
            if ($null -eq $record) { continue }
            $nestedRoot = [string]$record.fixtureCleanup.root
            if (-not $nestedRoot) { continue }
            if (-not (Test-Path -LiteralPath $nestedRoot)) { continue }
            # The nested run's OWN record decides, not just this round's outer entry: every real child
            # it started must have a valid pid, a proven terminal state and drain evidence. Only a
            # record explicitly marked synthetic may be excluded here, and even that is recorded. A
            # real unknown is never excluded and never deleted through.
            $nestedChildren = @($record.roundChildren)
            $nestedUnknown = @()
            $nestedSynthetic = @()
            foreach ($child in $nestedChildren) {
                if ([bool]$child.synthetic -eq $true) { $nestedSynthetic += ($child.name + ':' + $child.pid); continue }
                if ([int]$child.pid -le 0 -or -not $child.exited -or $null -eq $child.exit -or -not $child.drained) {
                    $nestedUnknown += ($child.name + ':' + $child.pid)
                }
            }
            if ($item.expectUnproven) {
                # This control exists to prove the refusal: a real unproven child must still be there.
                Check ($nestedUnknown.Count -ge 1) ("the nested control " + $item.name + " kept a real unproven child, so the gate had something to refuse")
            } else {
                Check ($nestedUnknown.Count -eq 0) ("the nested control " + $item.name + " has no unproven real child before recursive removal")
            }
            [void]$nestedObservations.Add([ordered]@{ name = $item.name; root = $nestedRoot; children = $nestedChildren.Count
                syntheticExcluded = @($nestedSynthetic); unproven = @($nestedUnknown); removed = ($nestedUnknown.Count -eq 0) })
            if ($nestedUnknown.Count -gt 0) { continue }
            # Independent proof before any recursive removal: this round's own ledger entry for that
            # exact child is terminal, its descendant query came back empty, and the boundaries hold.
            Assert-Under $nestedRoot $tempRoot 'nested-fixture'
            Assert-NoReparseAncestors $nestedRoot
            Check (@(Get-TreeReparsePaths $nestedRoot).Count -eq 0) 'the nested failure fixture has no reparse point before removal'
            Remove-Item -LiteralPath $nestedRoot -Recurse -Force
            Check (-not (Test-Path -LiteralPath $nestedRoot)) 'the nested failure fixture was removed item by item'
        }
    }
    Check (Test-Path -LiteralPath (Join-Path $project 'src')) 'the real source tree still exists after the refused mirror controls'

    # ---- real-tree refusals ----
    [void](Invoke-Control 'conflicting-modes' @('-PlanOnly', '-RetainCandidate') $false 'CONFLICTING_MODES')
    [void](Invoke-Control 'missing-reference-file' @('-SyntheticMissingReferenceFile') $false 'REFERENCE_MISSING')
    [void](Invoke-Control 'csc-missing' @('-SyntheticCsc', (Join-Path $tempRoot 'no-such-csc.exe')) $false 'COMPILER_MISSING')
    $errorResult = Invoke-Control 'compiler-error-visible' @('-SyntheticExtraSource') $false 'PRODUCT_COMPILE_FAILED'
    Check ($null -ne $errorResult) 'the compiler-error control wrote a result record'
    $errorLines = @($errorResult.diagnostics | Where-Object { $_ -match 'error CS\d+' })
    Check ($errorLines.Count -ge 1) 'the compiler-error control recorded literal CS diagnostics'
    # The synthetic source must be among the diagnostics with file, line and column. It is not
    # necessarily first: another owner's work in progress can leave real errors in src/, and the
    # control must still prove its own evidence instead of depending on the tree being clean.
    $syntheticLines = @($errorLines | Where-Object { $_ -match 'synthetic-broken\.cs\(\d+,\d+\)' })
    Check ($syntheticLines.Count -ge 1) 'the recorded diagnostic carries file, line and column'
    Check ([long]$errorResult.fixture.cleanup.beforeDelete.bytes -gt 0) 'cleanup capacity records real bytes before deletion'
    Check ($errorResult.fixture.cleanup.afterDelete.bytes -eq 0 -and $errorResult.fixture.cleanup.state -eq 'DELETED') 'cleanup removed the fixture and recorded zero afterwards'
    Check ($errorResult.cases[0].terminal -eq 'EXITED') 'the compile child reached a recorded terminal state'

    # ---- retention must be refused when the run is not clean ----
    $refuseResult = Invoke-Control 'retention-refused-on-failure' @('-SyntheticExtraSource', '-RetainCandidate') $false 'REFUSED'
    Check ($null -ne $refuseResult) 'the refused retention run wrote a result record'
    Check ($refuseResult.retained.state -eq 'REFUSED') 'retention is recorded as refused'
    Check ($null -ne $refuseResult.retained.reason) 'the refusal names its reason'
    $refuseDir = Split-Path -Parent $script:lastResultPath
    $refuseDlls = @(Get-ChildItem -LiteralPath $refuseDir -File -Filter '*.dll' -ErrorAction SilentlyContinue)
    Check ($refuseDlls.Count -eq 0) 'the refused retention left no candidate DLL in its own result directory'

    # ---- a final-fence failure must also refuse retention, with no new retained file ----
    $fenceResult = Invoke-Control 'final-fence-drift-refuses-retention' @('-SyntheticFenceDrift', '-RetainCandidate') $false 'DRIFT'
    Check ($null -ne $fenceResult) 'the final-fence drift run wrote a result record'
    Check ($fenceResult.retained.state -eq 'REFUSED') 'a final-fence drift run refuses retention'
    $fenceDir = Split-Path -Parent $script:lastResultPath
    $fenceDlls = @(Get-ChildItem -LiteralPath $fenceDir -File -Filter '*.dll' -ErrorAction SilentlyContinue)
    Check ($fenceDlls.Count -eq 0) 'a final-fence drift run leaves no retained candidate file'

    # ---- bounded compile timeout ----
    $timeoutResult = Invoke-Control 'compile-timeout' @('-CompileTimeoutSeconds', '0') $false 'COMPILE_TIMEOUT'
    Check ($null -ne $timeoutResult) 'the timeout control wrote a result record'
    Check ($timeoutResult.cases[0].waited -eq $false) 'the timeout control recorded that the bounded wait expired'
    Check ($timeoutResult.cases[0].terminal -ne 'EXITED') 'the timeout control recorded a non-terminal child'
    Check ($null -eq (Get-Process -Id $timeoutResult.cases[0].pid -ErrorAction SilentlyContinue)) 'the timed-out compiler child is gone'

    # ---- the real current product compile ----
    # The live tree may legitimately fail or drift while other workers edit it; either verdict
    # is accepted, but it must be determinate and carry its own evidence.
    $verdict = 'not-run'
    if (-not $SkipRealCompile) {
        $real = Invoke-Control 'real-current-product-compile' @() $false '' 600 '' 'any'
        $realEntry = @($script:roundChildren | Where-Object { $_.name -eq 'real-current-product-compile' })[0]
        $realExit = [int]$realEntry.exit
        $realEntry.expected = 'determinate (0 = compiled, non-zero = reported reason)'
        Check ($null -ne $real) 'the real compile wrote a result record'
        Check ([long]$real.fixture.cleanup.beforeDelete.bytes -gt 0) 'the real compile recorded real pre-delete fixture bytes'
        Check ($real.fixture.cleanup.state -eq 'DELETED' -and [long]$real.fixture.cleanup.afterDelete.bytes -eq 0) 'the real compile cleaned its fixture and recorded zero afterwards'
        if ($realExit -eq 0) {
            Check ($script:lastControlOutput.Contains('PASS stage=compiled')) 'the real compile reports stage=compiled'
            Check ($real.drift -eq $false) 'the real compile reported no drift'
            Check ($real.candidate.sha256 -match '^[0-9A-F]{64}$') 'the real compile recorded a candidate SHA256'
            Check ($real.identityBefore.sources.count -ge 1) 'the real compile recorded its source set'
            $verdict = 'COMPILED ' + $real.candidate.sha256
        } else {
            Check ($real.drift -or $real.failure) 'the real compile failure carries a reason'
            $verdict = 'FAILED drift=' + $real.drift + ' diagnostics=' + @($real.diagnostics).Count + ' reason=' + $real.failure
        }
    }

    Check ((Get-FileIdentity $sharedDll) -eq $sharedDllBefore) 'the shared build\EtgMultiplayerMod.dll was never modified'
    Check ((Get-FileIdentity $sharedRsp) -eq $sharedRspBefore) 'the shared build\product-compile.rsp was never modified'
    Check (@(Get-ChildItem -LiteralPath $tempRoot -Directory -Filter 'issue4-candidate-build-*' -ErrorAction SilentlyContinue).Count -eq $tempBefore) 'no private Temp fixture survived the controls'

    $suiteFailure = $null
} catch {
    $suiteFailure = $_.Exception.Message
} finally {
    # The verdict is decided only here, after the fixture cleanup, and it is written once.
    # ---- deletion admission: one decision, and nothing destructive happens before it ----
    $deletionsPerformed = 0
    $deletionsRefused = $true
    $blocked = @()
    $cleanupBefore = 'UNKNOWN'; $cleanupAfter = 'UNKNOWN'
    if ($SyntheticUnprovenChild) {
        # A declared unproven child: no OS claim is made about it, and no deletion may follow.
        [void]$script:roundChildren.Add([ordered]@{ name = 'synthetic-unproven'; synthetic = $true; pid = 12345; exited = $false
            timedOut = $false; waitedMs = 0; file = 'none'; descendants = @(); drained = $false; logsRetained = $false })
    }
    if ($SyntheticUndrainedChild) {
        # The reviewer's AST counterexample: exited=true with NO drain evidence used to delete.
        [void]$script:roundChildren.Add([ordered]@{ name = 'synthetic-undrained'; synthetic = $true; pid = 54321; exited = $true
            exit = 0; timedOut = $false; waitedMs = 0; file = 'none'; descendants = @(); drained = $false; logsRetained = $true
            drainError = 'synthetic read failure' })
    }
    try { Assert-AllChildrenExited } catch { $blocked += ('children:' + $_.Exception.Message) }
    try { Assert-NoLiveDescendants } catch { $blocked += ('descendants:' + $_.Exception.Message) }
    try { $cleanupBefore = Get-TreeStat $fixture } catch { $blocked += ('measure-before:' + $_.Exception.Message) }
    if ($SyntheticMeasureFailure) { $blocked += 'synthetic-measure-suppressed' }
    if ($SyntheticCleanupFailure) { $blocked += 'synthetic-cleanup-suppressed' }
    if ($blocked.Count -eq 0) {
        try {
            Assert-Under $fixture $tempRoot 'suite-cleanup'
            Assert-NoReparseAncestors $fixture
            Assert-CleanupAdmissible $fixture @($script:createdLinks)
        } catch { $blocked += ('admission:' + $_.Exception.Message) }
    }
    if ($blocked.Count -eq 0) {
        # Admitted: links are removed per item and verified before the root is recursed.
        try {
            foreach ($link in @($script:createdLinks)) { if (Test-Path -LiteralPath $link) { Remove-Item -LiteralPath $link -Force; $deletionsPerformed++ } }
            if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force; $deletionsPerformed++ }
            $deletionsRefused = $false
        } catch { $blocked += ('delete:' + $_.Exception.Message) }
    }
    try { $cleanupAfter = Get-TreeStat $fixture } catch { $blocked += ('measure-after:' + $_.Exception.Message) }
    if ($cleanupAfter -eq 'UNKNOWN') { $blocked += 'cleanup-after-unknown' }
    elseif ($cleanupAfter.bytes -ne 0 -or $cleanupAfter.files -ne 0) { $blocked += 'fixture-not-empty' }
    $cleanupOk = ($blocked.Count -eq 0)
    $residual = $blocked
$suiteOk = ($null -eq $suiteFailure) -and $cleanupOk
    if (-not $suiteOk -and -not $suiteFailure) { $suiteFailure = 'SUITE_CLEANUP_NOT_CLEAN' }
    $invocation = 'pwsh -NoProfile -File tests/test_build_review_candidate.ps1'
    if ($SkipRealCompile) { $invocation += ' -SkipRealCompile' }
    if ($SyntheticCleanupFailure) { $invocation += ' -SyntheticCleanupFailure' }
    if ($SyntheticMeasureFailure) { $invocation += ' -SyntheticMeasureFailure' }
    if ($SyntheticUnprovenChild) { $invocation += ' -SyntheticUnprovenChild' }
    if ($SyntheticUndrainedChild) { $invocation += ' -SyntheticUndrainedChild' }
    if ($SyntheticDrainFailure) { $invocation += ' -SyntheticDrainFailure' }
    if ($NestedControl) { $invocation += ' -NestedControl' }
    $report = [ordered]@{
        task = 'issue4-dsh-candidate-build-review-20261013'
        suite = 'controls for tools/build_review_candidate.ps1'
        command = 'pwsh -NoProfile -File tests/test_build_review_candidate.ps1'
        implementationProvenance = [ordered]@{ tool = (Get-FileIdentity $tool); runner = (Get-FileIdentity $runner); entry = (Get-FileIdentity $entry) }
        run = [ordered]@{ utc = (Get-Date).ToUniversalTime().ToString('o'); pid = $PID
            powershell = $PSVersionTable.PSVersion.ToString(); edition = $PSVersionTable.PSEdition
            executable = (Get-Process -Id $PID).Path
            invocation = $invocation
            user = [Environment]::UserName; machine = [Environment]::MachineName }
        roundChildren = @($script:roundChildren)
        createdLinks = @($script:createdLinks)
        controls = $controls
        checks = $checks
        realCompileVerdict = $verdict
        sharedOutputUnchanged = [ordered]@{ dll = $sharedDllBefore; rsp = $sharedRspBefore }
        tempFixtureCount = [ordered]@{ before = $tempBefore; after = @(Get-ChildItem -LiteralPath $tempRoot -Directory -Filter 'issue4-candidate-build-*' -ErrorAction SilentlyContinue).Count }
        fixtureCleanup = [ordered]@{ before = $cleanupBefore; after = $cleanupAfter; ok = $cleanupOk; residual = $residual; root = $fixture }
        deletionAdmission = [ordered]@{ performed = $deletionsPerformed; refused = $deletionsRefused; blocked = $blocked }
        nestedObservations = @($nestedObservations)
        ok = $suiteOk
        failure = $suiteFailure
    }
    try {
        if (-not (Test-Path -LiteralPath $localDir)) { New-Item -ItemType Directory -Path $localDir | Out-Null }
        $stream = [IO.File]::Open((Join-Path $localDir 'result.json'), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        $writer = New-Object IO.StreamWriter($stream, [Text.UTF8Encoding]::new($false))
        try { $writer.Write(($report | ConvertTo-Json -Depth 8)) } finally { $writer.Dispose(); $stream.Dispose() }
    } catch {
        $suiteOk = $false
        Write-Host ("FAIL result-write: " + $_.Exception.Message)
    }
    if ($suiteOk) {
        Write-Host ("PASS controls=" + $controls.Count + " checks=" + $checks + " verdict=" + $verdict + " result=" + (Join-Path $localDir 'result.json'))
        exit 0
    }
    Write-Host ("FAIL checks=" + $checks + " reason=" + $suiteFailure + " result=" + (Join-Path $localDir 'result.json'))
    exit 1
}
