# Floor-receipt regression runner for #7 (I3 safety rework).
#
# Safety contract (all enforced in code below, not by convention):
#   1. This runner only ever deletes a root that IT created in THIS invocation: the root must not
#      exist when requested, carries a round-owner nonce written at creation, and cleanup re-verifies
#      that nonce, the resolved parent (this round's %TEMP%), the FULL ancestor chain, the whole
#      SUBTREE for reparse points, and a Win32_Process observation over every image (no name
#      allowlist) plus this round's synchronously-awaited child runs. That scan is an OBSERVATION,
#      not a kernel handle-exhaustive check: the claim rests on delete-after-verify (nonce, boundary,
#      reparse, then Test-Path + byte recount). A pre-existing OutputRoot, a target that is not a
#      brand-new direct child of this round's %TEMP%, or a reparse ancestor is refused BEFORE any
#      directory is created; nothing outside the owned root is ever removed. Reparse points inside a
#      subtree are unlinked in-process and non-recursively via [IO.Directory]::Delete(link, false)
#      after re-verifying the exact absolute path, parent boundary and Reparse identity; no
#      cross-shell (cmd.exe) deletion is used anywhere.
#   2. Start fence: every product source, fixture, the runner itself, the member extractor and its
#      Roslyn dependencies, and csc.exe are frozen and hashed BEFORE use. The FROZEN extractor (with
#      its frozen Roslyn directory) is the one invoked. End fence re-hashes live + frozen copies and
#      csc/extractor/Roslyn; any drift or unreadable identity makes the round FAIL (never PASS).
#   3. The finally block writes result.json and performs cleanup even after early failure: every step
#      is individually guarded, so a hash/IO error can no longer skip cleanup or the result record.
#   4. Cleanup outcome (blocked reason, residual paths, bytes/files before and after, process scan,
#      reparse findings) is recorded INSIDE the retained result, not only on stdout. Blocked cleanup
#      or refused ownership exits non-zero (BLOCKED = 2) and leaves the residual path on record.
#   5. Result and identity files are created with FileMode::CreateNew and carry a per-invocation GUID
#      (result-<stamp>-<invocationId>.json, inputs-<stamp>-<invocationId>.json): an existing file is
#      never truncated or overwritten, a refused name is recorded and makes the round exit non-zero,
#      and one bounded fallback (…-refused-<guid8>.json) keeps a durable record of the round.
#   6. A fallback is serialised from the LIVE final state (status/stage/refusals/fallbacks/cleanup) at
#      the moment it is written, and every durable result (primary or fallback) is read back and
#      parsed: status, stage, exit codes, invocation id, refusal/fallback/child-run counts and the
#      cleanup record must equal the live decision. A stale PASS beside a blocked round, a 0-byte or
#      unparseable record, or any write/verify failure is recorded and forces exit 2 (BLOCKED).
#   7. Root-creation state (directoryCreated / ownerNonceWritten / ownerNonceError / resolved) is
#      recorded around every dangerous step. If the owner nonce fails after the directory exists the
#      round never pretends "no root was created": it removes the verified partial root in-process
#      (boundary + reparse + nonce-identity checks) or records the real residual and exits BLOCKED.
#   8. csc and the fixture binary run through Start-Process -WindowStyle Hidden -PassThru -Wait and are
#      recorded in childRuns with the real PID, process start time, awaited completion and exit code;
#      provenance is never inferred from a process name or a timestamp guess.
#   9. -RegressionSuite <base|postinventory|equipment|hostcontinuation> runs the EXISTING
#      tests/test_recovery_journal_income.ps1 entry points (fixtures unchanged) as recorded children
#      inside this round's own root, so the documented historical regressions can be re-run safely
#      without a second runner and without writing outside this round.
#  10. -SafetySelfTest runs bounded positive/negative controls for the above entry points inside its
#      own fresh root; -FaultInject (source-drift | hash-unreadable) is gated behind the guard env var
#      that only the self-test sets, so the fixture cannot silently run degraded.
#
# Exit codes: 0 = PASS, 1 = FAIL (compile/test/fence), 2 = BLOCKED (ownership refused or cleanup blocked).
[CmdletBinding()]
param(
    [string]$SourceDirectory,
    [string]$OutputRoot,
    [string]$FaultInject,
    [string]$ResultDirectory,
    [string]$InvocationId,
    [string]$RegressionSuite,
    [switch]$SafetySelfTest,
    [switch]$KeepTemp
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $ResultDirectory) { $ResultDirectory = Join-Path $project 'local/issue7-floor-receipt-20261013' }
$tempRoot = (Resolve-Path -LiteralPath $env:TEMP).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$invocationId = if ($InvocationId) { $InvocationId } else { [guid]::NewGuid().ToString('N').Substring(0, 8) }
if ($invocationId -notmatch '^[0-9a-fA-F]{4,32}$') { throw "InvocationId must be 4-32 hex characters: $invocationId" }
$invocationId = $invocationId.ToLowerInvariant()
$status = 'BLOCKED'
$stage = 'init'
$compileExit = $null
$testExit = $null
$identities = @()
$fenceAfter = @()
$fenceDrift = @()
$fenceErrors = @()
$cleanup = $null
$owner = $null
$ownerJson = $null
$out = $null
$exe = $null
$compileLog = $null
$runLog = $null
$compiler = $null
$extractorFrozen = $null
$extractorDlls = @()
$argumentLine = ''
$inputBytesBefore = 0
$summaryLines = @()
$selfTest = $null
$regressionSuites = @()
$resultVerifyErrors = @()
$partialRootCleanup = $null
$resultTargets = @()
# Bounded control switch: set only inside -SafetySelfTest to prove that a nonce failure after the
# directory exists is recorded and cleaned as a partial root (never treated as "no root created").
$script:injectNonceWriteFailure = $false
# Bounded control switch: set only inside -SafetySelfTest to reproduce the pre-I5 defect (a fallback
# written from one up-front serialisation) so the verifier can be proven to REJECT that stale record.
$script:legacyFallbackSerialization = $false
$childRuns = @()
$resultRefusals = @()
$resultFallbacks = @()
$rootCreation = $null
$junctionRemovals = @()
$guardRemovals = @()
$guardEnv = ($env:ETGM_FLOOR_RECEIPT_GUARD -eq '1')
if ($FaultInject -and -not $guardEnv) { throw 'FaultInject is a bounded control switch used only by -SafetySelfTest.' }
if ($FaultInject -and $FaultInject -notin @('source-drift', 'hash-unreadable')) { throw "Unknown FaultInject: $FaultInject" }

function Get-Sha256OrNull([string]$path) {
    if (-not $path) { return @{ ok = $false; sha256 = $null; error = 'no path' } }
    try {
        if (-not (Test-Path -LiteralPath $path)) { return @{ ok = $false; sha256 = $null; error = 'missing' } }
        return @{ ok = $true; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash; error = $null }
    } catch { return @{ ok = $false; sha256 = $null; error = $_.Exception.Message } }
}

function Write-NewFile([string]$path, [string]$text) {
    # FileMode::CreateNew: an existing file is never truncated, replaced or overwritten.
    try {
        $dir = Split-Path -Parent $path
        if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
        try {
            $bytes = [Text.UTF8Encoding]::new($false).GetBytes($text)
            $stream.Write($bytes, 0, $bytes.Length)
            $stream.Flush($true)
        } finally { $stream.Dispose() }
        return [ordered]@{ written = $path; error = $null }
    } catch {
        return [ordered]@{ written = $null; error = $_.Exception.Message }
    }
}

function Invoke-RecordedProcess([string]$name, [string]$file, [string[]]$rootArguments, [string]$log) {
    # One synchronous child with REAL process identity. Start-Process -WindowStyle Hidden -PassThru
    # -Wait exposes the PID, the process start time, awaited completion and the exit code; provenance
    # is never inferred from a process name or a timestamp. stdout/stderr are redirected to files and
    # merged into $log afterwards so every existing log consumer keeps working on one file.
    $record = [ordered]@{
        name = $name; launch = 'Start-Process -WindowStyle Hidden -PassThru -Wait'
        startedUtc = (Get-Date).ToUniversalTime().ToString('o'); finishedUtc = $null
        exitCode = $null; awaited = $false; exited = $false; pid = $null; pidStartTimeUtc = $null
        log = $log; argumentLine = ($rootArguments -join ' '); mergeError = $null
    }
    $outLog = $log + '.stdout'; $errLog = $log + '.stderr'
    $quoted = @(foreach ($a in @($rootArguments)) {
        $s = [string]$a
        if ($s -match '[\s"]') { '"' + ($s -replace '"', '\"') + '"' } else { $s }
    })
    $proc = Start-Process -FilePath $file -ArgumentList $quoted -WindowStyle Hidden -PassThru -Wait `
        -RedirectStandardOutput $outLog -RedirectStandardError $errLog -ErrorAction Stop
    $record.pid = $proc.Id
    try { $record.pidStartTimeUtc = $proc.StartTime.ToUniversalTime().ToString('o') } catch { $record.pidStartTimeUtc = $null }
    $record.exited = $proc.HasExited
    $record.exitCode = $proc.ExitCode
    $record.awaited = $true
    $record.finishedUtc = (Get-Date).ToUniversalTime().ToString('o')
    try {
        $text = ''
        foreach ($p in @($outLog, $errLog)) { if (Test-Path -LiteralPath $p) { $text += [string](Get-Content -LiteralPath $p -Raw) } }
        Set-Content -LiteralPath $log -Value $text -Encoding UTF8
    } catch { $record.mergeError = $_.Exception.Message }
    foreach ($p in @($outLog, $errLog)) { try { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue } catch { } }
    $script:childRuns += $record
    return $record
}

function Invoke-RoundChild([string]$name, [string[]]$childArguments, [string]$log) {
    # Bounded synchronous child (self-test controls): same recorded-process path as csc/the fixture, so
    # every child of this round carries a real PID, an awaited exit and a merged log.
    $childPwsh = (Get-Process -Id $PID).Path
    return Invoke-RecordedProcess $name $childPwsh (@('-NoProfile') + @($childArguments)) $log
}

function New-OwnedRoot([string]$requested) {
    # Bound checks BEFORE any directory is created: only a brand-new direct child of this round's
    # %TEMP% is acceptable, and no ancestor may be a reparse point. Nothing is written on refusal.
    $tempResolved = (Resolve-Path -LiteralPath $tempRoot).Path.TrimEnd('\')
    $requestedFull = if ($requested) { [IO.Path]::GetFullPath($requested) } else { Join-Path $tempResolved ('issue7-floor-receipt-' + [guid]::NewGuid().ToString('N')) }
    $parent = [IO.Path]::GetDirectoryName($requestedFull).TrimEnd('\')
    $script:rootCreation = [ordered]@{
        requested = $requested; requestedFull = $requestedFull; tempRoot = $tempResolved; parent = $parent
        directChildOfTemp = ($parent -eq $tempResolved); existedBefore = $false; ancestorReparse = @()
        resolved = $null; boundChecksPassed = $false
        # Honest generation state: recorded around the dangerous step so an early failure can never be
        # reported as "no root was created".
        directoryCreated = $false; ownerNonceWritten = $false; ownerNonceError = $null; createdUtc = $null
    }
    if ($parent -ne $tempResolved) { throw "OutputRoot must be a brand-new direct child of this round's temp root ($tempResolved): $requestedFull" }
    if (Test-Path -LiteralPath $requestedFull) { $script:rootCreation.existedBefore = $true; throw "OutputRoot already exists and is not owned by this invocation: $requestedFull" }
    $ancestorReparse = @(Get-ReparseAncestors $tempResolved)
    if ($ancestorReparse.Count -gt 0) { $script:rootCreation.ancestorReparse = $ancestorReparse; throw "reparse point in the temp root ancestor chain: $($ancestorReparse -join '|')" }
    $script:rootCreation.boundChecksPassed = $true
    New-Item -ItemType Directory -Path $requestedFull -ErrorAction Stop | Out-Null
    $script:rootCreation.directoryCreated = $true
    $script:rootCreation.createdUtc = (Get-Date).ToUniversalTime().ToString('o')
    $resolved = (Resolve-Path -LiteralPath $requestedFull).Path
    $script:rootCreation.resolved = $resolved
    if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -ne $tempResolved) { throw "resolved root is not a direct child of this round's temp root: $resolved" }
    $nonce = [ordered]@{
        schema = 'issue7-floor-receipt-root-v1'
        runId = [guid]::NewGuid().ToString()
        pid = $PID
        createdUtc = (Get-Date).ToUniversalTime().ToString('o')
        resolved = $resolved
    }
    $json = ($nonce | ConvertTo-Json -Depth 4)
    $ownerPath = Join-Path $resolved 'round-owner.json'
    $nonceWrite = if ($script:injectNonceWriteFailure) {
        [ordered]@{ written = $null; error = 'bounded control: owner nonce write refused before the filesystem call' }
    } else { Write-NewFile $ownerPath $json }
    if (-not $nonceWrite.written) {
        $script:rootCreation.ownerNonceError = $nonceWrite.error
        throw "round-owner nonce could not be created: $($nonceWrite.error)"
    }
    $script:rootCreation.ownerNonceWritten = $true
    return [ordered]@{ path = $resolved; ownerPath = $ownerPath; ownerJson = $json; tempRoot = $tempResolved; requested = $requestedFull }
}

function Remove-PartialOwnedRoot([hashtable]$creation) {
    # The owner nonce failed AFTER the directory was created, so no $owned object exists. This helper
    # never treats the root as absent: it re-verifies the recorded absolute path (direct child of this
    # round's %TEMP%, no reparse in the ancestor chain or subtree, and - when a nonce exists - that the
    # nonce belongs to this process), removes it in-process, and otherwise records the real residual.
    $r = [ordered]@{
        attempted = $true; removed = $false; blockedReason = $null; residualPaths = @()
        bytesBefore = 0; filesBefore = 0; bytesAfter = 0; filesAfter = 0
        path = $null; ownerNoncePresent = $false; ownerNonceVerified = $false
        ancestorReparse = @(); subtreeReparse = @(); removalMethod = 'Remove-Item -LiteralPath <resolved partial root> -Recurse -Force (in-process)'
    }
    try {
        if (-not $creation -or -not $creation.directoryCreated -or -not $creation.resolved) {
            $r.attempted = $false; $r.blockedReason = 'no recorded partial root'; return $r
        }
        $resolved = $creation.resolved
        $r.path = $resolved
        if (-not (Test-Path -LiteralPath $resolved)) { $r.removed = $true; $r.blockedReason = $null; return $r }
        $now = (Resolve-Path -LiteralPath $resolved).Path
        if ($now -ne $resolved) { $r.blockedReason = "resolved path changed: $now"; $r.residualPaths = @($now); return $r }
        if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -ne $creation.tempRoot) {
            $r.blockedReason = 'partial root is not a direct child of this round''s temp root'; $r.residualPaths = @($resolved); return $r
        }
        $r.ancestorReparse = @(Get-ReparseAncestors $resolved)
        if ($r.ancestorReparse.Count -gt 0) { $r.blockedReason = 'reparse point in ancestor chain'; $r.residualPaths = $r.ancestorReparse; return $r }
        $r.subtreeReparse = @(Get-ChildItem -LiteralPath $resolved -Recurse -Force -ErrorAction Stop |
            Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | ForEach-Object { $_.FullName })
        if ($r.subtreeReparse.Count -gt 0) { $r.blockedReason = 'reparse point inside subtree'; $r.residualPaths = $r.subtreeReparse; return $r }
        # Measure before the identity checks: a refused partial root must still carry real bytes.
        $m0 = Get-ChildItem -LiteralPath $resolved -Recurse -File -Force | Measure-Object -Property Length -Sum
        $r.bytesBefore = [int64]$m0.Sum; $r.filesBefore = [int]$m0.Count
        $noncePath = Join-Path $resolved 'round-owner.json'
        if (Test-Path -LiteralPath $noncePath) {
            $r.ownerNoncePresent = $true
            $nonceJson = $null
            try { $nonceJson = Get-Content -Raw -LiteralPath $noncePath | ConvertFrom-Json } catch { $nonceJson = $null }
            if (-not $nonceJson -or [int]$nonceJson.pid -ne $PID) {
                $r.blockedReason = 'partial root carries a nonce that is not this process''s'; $r.residualPaths = @($resolved); return $r
            }
            $r.ownerNonceVerified = $true
        }
        $m = Get-ChildItem -LiteralPath $resolved -Recurse -File -Force | Measure-Object -Property Length -Sum
        $r.bytesBefore = [int64]$m.Sum; $r.filesBefore = [int]$m.Count
        Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
        $r.removed = -not (Test-Path -LiteralPath $resolved)
        if (-not $r.removed) {
            $r.blockedReason = 'delete left the partial root in place (locked or in use)'
            $m2 = Get-ChildItem -LiteralPath $resolved -Recurse -File -Force | Measure-Object -Property Length -Sum
            $r.bytesAfter = [int64]$m2.Sum; $r.filesAfter = [int]$m2.Count
            $r.residualPaths = @($resolved)
        }
    } catch {
        $r.blockedReason = 'partial-root cleanup error: ' + $_.Exception.Message
        if ($creation -and $creation.resolved) { $r.residualPaths = @($creation.resolved) }
    }
    return $r
}

function Get-ReparseAncestors([string]$path) {
    $found = @()
    $cursor = Get-Item -LiteralPath $path -ErrorAction Stop
    while ($null -ne $cursor) {
        if ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) { $found += $cursor.FullName }
        $cursor = $cursor.Parent
    }
    return $found
}

function Remove-OwnedJunction([string]$path, [string]$expectedParent) {
    # Same-shell, non-recursive removal of a link THIS round created: identity + boundary first.
    $r = [ordered]@{ attempted = $true; removed = $false; method = '[IO.Directory]::Delete(<link>, false)'
        resolved = $null; parent = $null; linkType = $null; target = $null; targetSurvived = $null
        ancestorReparse = @(); blockedReason = $null; errors = @() }
    try {
        $item = Get-Item -LiteralPath $path -Force -ErrorAction Stop
        $r.resolved = $item.FullName
        $r.parent = $item.Parent.FullName
        $r.linkType = "$($item.LinkType)"
        $r.target = @($item.Target)[0]
        if (-not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { $r.blockedReason = 'not a reparse point'; return $r }
        if (-not $item.PSIsContainer) { $r.blockedReason = 'not a directory reparse point'; return $r }
        if ($r.linkType -ne 'Junction') { $r.blockedReason = "unexpected link type: $($r.linkType)"; return $r }
        if ($r.parent.TrimEnd('\') -ne $expectedParent.TrimEnd('\')) { $r.blockedReason = "link is not a direct child of the expected root: $($r.parent)"; return $r }
        $r.ancestorReparse = @(Get-ReparseAncestors $r.parent)
        if ($r.ancestorReparse.Count -gt 0) { $r.blockedReason = 'reparse point in ancestor chain'; return $r }
        if ($r.target -and (Test-Path -LiteralPath $r.target) -and ((Get-Item -LiteralPath $r.target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            $r.blockedReason = 'link target is itself a reparse point'; return $r
        }
        # Non-recursive: RemoveDirectory on the link drops the reparse point and never the target.
        [IO.Directory]::Delete($r.resolved, $false)
        $r.removed = -not (Test-Path -LiteralPath $r.resolved)
        if (-not $r.removed) { $r.blockedReason = 'link still present after Directory.Delete(link, false)' }
        if ($r.target) { $r.targetSurvived = Test-Path -LiteralPath $r.target }
    } catch {
        $r.errors += $_.Exception.Message
        if (-not $r.blockedReason) { $r.blockedReason = 'junction removal error: ' + $_.Exception.Message }
    }
    return $r
}

function Remove-GuardDir([string]$path, [string]$expectedParent) {
    # Verified removal of a guard directory THIS process created directly under %TEMP%: ownership is
    # this process's own in-memory record, re-checked against resolved path, parent and reparse state.
    $r = [ordered]@{ path = $path; removed = $false; blockedReason = $null; bytesBefore = 0; filesBefore = 0; residualPaths = @() }
    try {
        $resolved = (Resolve-Path -LiteralPath $path).Path
        if ($resolved -ne $path) { $r.blockedReason = "resolved path changed: $resolved"; $r.residualPaths = @($resolved); return $r }
        if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -ne $expectedParent.TrimEnd('\')) { $r.blockedReason = "not a direct child of the expected parent: $resolved"; $r.residualPaths = @($resolved); return $r }
        $ancestors = @(Get-ReparseAncestors $resolved)
        if ($ancestors.Count -gt 0) { $r.blockedReason = 'reparse point in ancestor chain'; $r.residualPaths = $ancestors; return $r }
        $subtree = @(Get-ChildItem -LiteralPath $resolved -Recurse -Force -ErrorAction Stop | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint })
        if ($subtree.Count -gt 0) { $r.blockedReason = 'reparse point inside subtree'; $r.residualPaths = @($subtree | ForEach-Object { $_.FullName }); return $r }
        $m = Get-ChildItem -LiteralPath $resolved -Recurse -File -Force | Measure-Object -Property Length -Sum
        $r.bytesBefore = [int64]$m.Sum; $r.filesBefore = [int]$m.Count
        Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
        $r.removed = -not (Test-Path -LiteralPath $resolved)
        if (-not $r.removed) { $r.blockedReason = 'delete left the guard dir in place'; $r.residualPaths = @($resolved) }
    } catch {
        $r.blockedReason = 'guard cleanup error: ' + $_.Exception.Message
        $r.residualPaths = @($path)
    }
    return $r
}

function Remove-OwnedRoot([hashtable]$owned) {
    $r = [ordered]@{
        attempted = $true; removed = $false; blockedReason = $null; residualPaths = @()
        bytesBefore = 0; filesBefore = 0; bytesAfter = 0; filesAfter = 0
        ownerNonceVerified = $false; ancestorReparse = @(); subtreeReparse = @()
        liveUsers = @(); processScan = ''; errors = @()
    }
    try {
        if (-not (Test-Path -LiteralPath $owned.path)) { $r.removed = $true; $r.blockedReason = $null; return $r }
        $resolved = (Resolve-Path -LiteralPath $owned.path).Path
        if ($resolved -ne $owned.path) { $r.blockedReason = "resolved path changed: $resolved"; $r.residualPaths = @($resolved); return $r }
        $live = Get-Sha256OrNull $owned.ownerPath
        $liveJson = $null
        try { $liveJson = Get-Content -Raw -LiteralPath $owned.ownerPath } catch { $liveJson = $null }
        if (-not $live.ok -or $liveJson -ne $owned.ownerJson) { $r.blockedReason = 'round-owner nonce missing or changed'; $r.residualPaths = @($resolved); return $r }
        $r.ownerNonceVerified = $true
        $parent = Split-Path -Parent $resolved
        if ($parent -ne $owned.tempRoot) { $r.blockedReason = "parent is not this round's temp root: $parent"; $r.residualPaths = @($resolved); return $r }
        $r.ancestorReparse = @(Get-ReparseAncestors $resolved)
        if ($r.ancestorReparse.Count -gt 0) { $r.blockedReason = 'reparse point in ancestor chain'; $r.residualPaths = $r.ancestorReparse; return $r }
        $r.subtreeReparse = @(Get-ChildItem -LiteralPath $resolved -Recurse -Force -ErrorAction Stop |
            Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | ForEach-Object { $_.FullName })
        if ($r.subtreeReparse.Count -gt 0) { $r.blockedReason = 'reparse point inside subtree'; $r.residualPaths = $r.subtreeReparse; return $r }
        try {
            $procs = @(Get-CimInstance Win32_Process -ErrorAction Stop)
            $r.processScan = "Win32_Process enumerated=$($procs.Count) (all images; no name allowlist)"
            $r.processScanLimitations = 'command-line/image observation only; NOT an exhaustive kernel handle check'
            $r.synchronousChildren = @($script:childRuns | ForEach-Object { "name=$($_.name) exit=$($_.exitCode) awaited=$($_.awaited)" })
            $r.fileUseCheck = [ordered]@{
                externalIdentityPaths = @($script:identities | Where-Object { $_.path -and -not $_.path.StartsWith($resolved, [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { $_.path })
                frozenInsideRoot = @($script:identities | Where-Object { $_.frozen -and $_.frozen.StartsWith($resolved, [StringComparison]::OrdinalIgnoreCase) }).Count
                durableTargetsOutsideRoot = @($script:resultTargets | Where-Object { -not $_.StartsWith($resolved, [StringComparison]::OrdinalIgnoreCase) })
                note = 'necessary inputs and results are enumerated by path, not by extension, age or prior failure'
            }
            $r.removalMethod = 'Remove-Item -LiteralPath <resolved root> -Recurse -Force (in-process, after nonce/boundary/reparse/process verifications)'
            $r.liveUsers = @($procs | Where-Object {
                $_.ProcessId -ne $PID -and (
                    ($_.CommandLine -and $_.CommandLine -like ('*' + $resolved + '*')) -or
                    ($_.ExecutablePath -and $_.ExecutablePath -like ('*' + $resolved + '*'))
                )
            } | ForEach-Object { "pid=$($_.ProcessId) image=$($_.Name)" })
        } catch {
            $r.blockedReason = 'process scan failed: ' + $_.Exception.Message
            $r.residualPaths = @($resolved)
            return $r
        }
        if ($r.liveUsers.Count -gt 0) { $r.blockedReason = 'live process references the root'; $r.residualPaths = @($resolved); return $r }
        $m = Get-ChildItem -LiteralPath $resolved -Recurse -File -Force | Measure-Object -Property Length -Sum
        $r.bytesBefore = [int64]$m.Sum; $r.filesBefore = [int]$m.Count
        try { Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop }
        catch { $r.errors += $_.Exception.Message }
        $r.removed = -not (Test-Path -LiteralPath $resolved)
        if (-not $r.removed) {
            if (-not $r.blockedReason) { $r.blockedReason = 'delete left the root in place (locked or in use)' }
            $m2 = Get-ChildItem -LiteralPath $resolved -Recurse -File -Force | Measure-Object -Property Length -Sum
            $r.bytesAfter = [int64]$m2.Sum; $r.filesAfter = [int]$m2.Count
            $r.residualPaths = @($resolved)
        }
    } catch {
        $r.errors += $_.Exception.Message
        if (-not $r.blockedReason) { $r.blockedReason = 'cleanup verifier error: ' + $_.Exception.Message }
        if ($owned -and $owned.path -and (Test-Path -LiteralPath $owned.path)) { $r.residualPaths = @($owned.path) }
    }
    return $r
}

function Add-FrozenIdentity([string]$live, [string]$frozen) {
    $hashed = Get-Sha256OrNull $frozen
    $script:identities += [ordered]@{
        path = $live; frozen = $frozen; sha256 = $hashed.sha256
        hashError = $hashed.error; bytes = $(if (Test-Path -LiteralPath $frozen) { (Get-Item -LiteralPath $frozen).Length } else { 0 })
    }
}

function Get-FenceAfter {
    $after = @()
    foreach ($entry in $script:identities) {
        $liveNow = Get-Sha256OrNull $entry.path
        $frozenNow = Get-Sha256OrNull $entry.frozen
        $drifted = (-not $liveNow.ok) -or (-not $frozenNow.ok) -or ($liveNow.sha256 -ne $entry.sha256) -or ($frozenNow.sha256 -ne $entry.sha256)
        $after += [ordered]@{
            path = $entry.path; liveSha256 = $liveNow.sha256; liveError = $liveNow.error
            frozen = $entry.frozen; frozenSha256 = $frozenNow.sha256; frozenError = $frozenNow.error
            drifted = $drifted
        }
        if ($drifted) { $script:fenceDrift += $entry.path }
        if (-not $liveNow.ok) { $script:fenceErrors += ("live unreadable: " + $entry.path + " :: " + $liveNow.error) }
        if (-not $frozenNow.ok) { $script:fenceErrors += ("frozen unreadable: " + $entry.frozen + " :: " + $frozenNow.error) }
    }
    return $after
}

function Get-RoundResultObject([hashtable]$owned) {
    # The single source of truth for the durable record: read the LIVE script state at the moment of
    # serialisation, never a snapshot taken before a refusal or a status transition happened.
    return [ordered]@{
        schema = 'issue7-floor-receipt-v2'
        status = $script:status
        stage = $script:stage
        compileExit = $script:compileExit
        testExit = $script:testExit
        output = $script:out
        root = @{ path = $(if ($owned) { $owned.path } else { $null }); requested = $(if ($owned) { $owned.requested } else { $null }); tempRoot = $tempRoot; ownedByThisRun = ($null -ne $owned) }
        keepTemp = [bool]$KeepTemp
        faultInject = $FaultInject
        nativeExecution = $false
        unityExecuted = $false
        floorConsumer = 'src/EtgMultiplayerFloors.cs AcceptFloorDescriptor (extracted read-only)'
        inputs = $script:identities
        fenceAfter = $script:fenceAfter
        fenceDrift = $script:fenceDrift
        fenceErrors = $script:fenceErrors
        fenceClean = ($script:fenceDrift.Count -eq 0 -and $script:fenceErrors.Count -eq 0)
        compiler = @{ path = $script:compiler; sha256 = (Get-Sha256OrNull $script:compiler).sha256; sha256Before = $script:compilerShaBefore }
        extractor = @{ live = $script:extractorLive; frozen = $script:extractorFrozen; invoked = $script:extractorFrozen
            sha256Before = $script:extractorShaBefore; sha256After = (Get-Sha256OrNull $script:extractorFrozen).sha256 }
        roslyn = $script:extractorDlls
        argumentLine = $script:argumentLine
        inputBytes = $script:inputBytesBefore
        fixtureCases = $script:summaryLines
        cleanup = $script:cleanup
        partialRootCleanup = $script:partialRootCleanup
        selfTest = $script:selfTest
        regressionSuites = $script:regressionSuites
        invocationId = $script:invocationId
        rootCreation = $script:rootCreation
        resultRefusals = $script:resultRefusals
        resultFallbacks = $script:resultFallbacks
        resultWriteErrors = $script:resultWriteErrors
        resultVerifyErrors = $script:resultVerifyErrors
        childRuns = $script:childRuns
        junctionRemovals = $script:junctionRemovals
        guardRemovals = $script:guardRemovals
        writeMode = 'FileMode::CreateNew (an existing file is never truncated or overwritten)'
    }
}

function Test-WrittenResult([string]$path, [hashtable]$owned) {
    # Read back the ACTUAL bytes and require the record to describe the live final decision: status,
    # stage, exit codes, invocation id, refusal/fallback/write-error/verify-error/child/regression
    # counts, the cleanup record and the root-creation state. Returns $null when consistent, else the
    # precise mismatch. Existence and a non-zero byte count are checked first: a stale PASS, a 0-byte
    # or an unparseable record is a verification failure, not a pass.
    try {
        if (-not (Test-Path -LiteralPath $path)) { return ('written result is missing: ' + $path) }
        if ((Get-Item -LiteralPath $path).Length -le 0) { return ('written result is empty (0 bytes): ' + $path) }
        $parsed = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        $expected = Get-RoundResultObject $owned
        foreach ($field in @('status', 'stage', 'invocationId', 'writeMode', 'faultInject', 'compileExit', 'testExit')) {
            if ([string]$parsed.$field -ne [string]$expected.$field) {
                return ("field '$field': written '" + [string]$parsed.$field + "' vs final '" + [string]$expected.$field + "' at " + $path)
            }
        }
        $pairs = @(
            @{ name = 'resultRefusals'; written = @($parsed.resultRefusals).Count; final = $script:resultRefusals.Count },
            @{ name = 'resultFallbacks'; written = @($parsed.resultFallbacks).Count; final = $script:resultFallbacks.Count },
            @{ name = 'resultWriteErrors'; written = @($parsed.resultWriteErrors).Count; final = $script:resultWriteErrors.Count },
            @{ name = 'resultVerifyErrors'; written = @($parsed.resultVerifyErrors).Count; final = $script:resultVerifyErrors.Count },
            @{ name = 'childRuns'; written = @($parsed.childRuns).Count; final = $script:childRuns.Count },
            @{ name = 'regressionSuites'; written = @($parsed.regressionSuites).Count; final = $script:regressionSuites.Count }
        )
        foreach ($p in $pairs) {
            if ($p.written -ne $p.final) { return ("count $($p.name): written $($p.written) vs final $($p.final) at " + $path) }
        }
        if ([bool]$parsed.cleanup.removed -ne [bool]$script:cleanup.removed) {
            return ("cleanup.removed: written '$($parsed.cleanup.removed)' vs final '$($script:cleanup.removed)' at " + $path)
        }
        if ([bool]$parsed.rootCreation.directoryCreated -ne [bool]$script:rootCreation.directoryCreated) {
            return ('rootCreation.directoryCreated mismatch at ' + $path)
        }
        if ([bool]$parsed.rootCreation.ownerNonceWritten -ne [bool]$script:rootCreation.ownerNonceWritten) {
            return ('rootCreation.ownerNonceWritten mismatch at ' + $path)
        }
        return $null
    } catch { return ('written result could not be parsed/verified: ' + $_.Exception.Message + ' at ' + $path) }
}

function Write-RoundResult([hashtable]$owned, [string[]]$Targets) {
    $written = @()
    # Control-only legacy snapshot: the pre-I5 defect serialised once, up front, and reused that text
    # for the fallback. The bounded self-test switch reproduces it so the verifier can be shown to
    # reject the stale record; the production path below always re-serialises from the live state.
    $legacyJson = if ($script:legacyFallbackSerialization) { ((Get-RoundResultObject $owned) | ConvertTo-Json -Depth 8) } else { $null }
    foreach ($target in @($Targets)) {
        $json = ((Get-RoundResultObject $owned) | ConvertTo-Json -Depth 8)
        $existedBefore = Test-Path -LiteralPath $target
        $shaBefore = $null
        if ($existedBefore) { $shaBefore = (Get-Sha256OrNull $target).sha256 }
        $attempt = Write-NewFile $target $json
        if ($attempt.written) { $written += $attempt.written; continue }
        # A refused durable write IS the BLOCKED decision: it is applied here, before the fallback is
        # serialised, so the fallback can never carry the pre-refusal status (the false-PASS defect).
        $script:resultWriteErrors += ($target + ' :: ' + $attempt.error)
        $script:resultRefusals += $target
        $script:status = 'BLOCKED'
        if ($existedBefore -and (Get-Sha256OrNull $target).sha256 -ne $shaBefore) {
            $script:resultWriteErrors += ('refused target was modified instead of left untouched: ' + $target)
        }
        # One bounded fallback in the same directory: a fresh unique name, serialised AFTER the refusal
        # was recorded, so it contains this refusal, its own name and the blocked status.
        $dir = Split-Path -Parent $target
        $base = [IO.Path]::GetFileNameWithoutExtension($target)
        $fallback = Join-Path $dir ($base + '-refused-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.json')
        $script:resultFallbacks += $fallback
        $json2 = if ($legacyJson) { $legacyJson } else { ((Get-RoundResultObject $owned) | ConvertTo-Json -Depth 8) }
        $attempt2 = Write-NewFile $fallback $json2
        if ($attempt2.written) { $script:resultFallbacks[$script:resultFallbacks.Count - 1] = $attempt2.written }
        else { $script:resultWriteErrors += ($fallback + ' :: ' + $attempt2.error) }
    }
    return $written
}

function Invoke-SafetySelfTest([hashtable]$owned) {
    $root = $owned.path
    $pwshExe = (Get-Process -Id $PID).Path
    $childResults = Join-Path $root 'selftest-results'
    New-Item -ItemType Directory -Path $childResults -Force | Out-Null
    $cases = @()

    function New-GuardRoot([string]$name) {
        $dir = Join-Path $root $name
        New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
        $nonce = [ordered]@{ schema = 'issue7-floor-receipt-root-v1'; runId = [guid]::NewGuid().ToString(); pid = $PID
            createdUtc = (Get-Date).ToUniversalTime().ToString('o'); resolved = $dir }
        $json = ($nonce | ConvertTo-Json -Depth 4)
        [IO.File]::WriteAllText((Join-Path $dir 'round-owner.json'), $json, [Text.UTF8Encoding]::new($false))
        return [ordered]@{ path = $dir; ownerPath = (Join-Path $dir 'round-owner.json'); ownerJson = $json; tempRoot = $root; requested = $dir }
    }

    # (1) a pre-existing direct child of %TEMP% must be refused (reason 'already exists') with every
    #     byte kept; the guard dir itself is then removed with the verified in-process helper -------
    $guardDir = Join-Path $tempRoot ('issue7-existing-guard-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Path $guardDir | Out-Null
    $sentinel = Join-Path $guardDir 'sentinel.txt'
    Set-Content -LiteralPath $sentinel -Value 'must survive' -Encoding UTF8
    $guardBytesBefore = [int64]((Get-ChildItem -LiteralPath $guardDir -Recurse -File -Force | Measure-Object -Property Length -Sum).Sum)
    $childLog = Join-Path $root 'guard-existing-child.log'
    $child = Invoke-RoundChild 'existing-output-root-refused' @('-File', $PSCommandPath, '-OutputRoot', $guardDir, '-ResultDirectory', $childResults, '-InvocationId', 'aa11') $childLog
    $childExit = $child.exitCode
    $guardBytesAfter = [int64]((Get-ChildItem -LiteralPath $guardDir -Recurse -File -Force | Measure-Object -Property Length -Sum).Sum)
    $reason = (@(Select-String -LiteralPath $childLog -Pattern 'already exists' | ForEach-Object { $_.Line }) -join ' / ')
    $survived = (Test-Path -LiteralPath $sentinel) -and (Test-Path -LiteralPath $guardDir) -and $guardBytesAfter -eq $guardBytesBefore
    $cases += [ordered]@{ name = 'existing-output-root-refused'; pass = ($childExit -eq 2 -and $survived -and $reason)
        detail = "childExit=$childExit sentinelSurvived=$survived guardBytes=$guardBytesBefore->$guardBytesAfter awaited=$($child.awaited) exactReason=$reason" }
    $guardCleanup = Remove-GuardDir $guardDir $tempRoot
    $script:guardRemovals += [ordered]@{ path = $guardDir; expectedParent = $tempRoot; removed = $guardCleanup.removed
        bytesBefore = $guardCleanup.bytesBefore; filesBefore = $guardCleanup.filesBefore; blockedReason = $guardCleanup.blockedReason; residualPaths = @($guardCleanup.residualPaths) }

    # (2) a new target outside this round's temp root, or not a direct child of it, must be
    #     refused BEFORE anything is created ------------------------------------------------------
    $outsideBase = Split-Path -Parent $tempRoot
    $outsideTarget = Join-Path $outsideBase ('issue7-outside-guard-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $nestedTarget = Join-Path (Join-Path $root 'nested') 'deeper'
    $outsideResults = @()
    foreach ($pair in @(@('outside-temp-root', $outsideTarget, 'bb22'), @('not-a-direct-child', $nestedTarget, 'bb33'))) {
        $log = Join-Path $root ('guard-' + $pair[0] + '.log')
        $child = Invoke-RoundChild $pair[0] @('-File', $PSCommandPath, '-OutputRoot', $pair[1], '-ResultDirectory', $childResults, '-InvocationId', $pair[2]) $log
        $reason = (@(Select-String -LiteralPath $log -Pattern 'direct child of this round' | ForEach-Object { $_.Line }) -join ' / ')
        $outsideResults += [ordered]@{ target = $pair[1]; exitCode = $child.exitCode; created = (Test-Path -LiteralPath $pair[1]); awaited = $child.awaited; exactReason = $reason }
    }
    $notCreated = @($outsideResults | Where-Object { -not $_.created }).Count -eq $outsideResults.Count
    $allBlocked = @($outsideResults | Where-Object { $_.exitCode -eq 2 }).Count -eq $outsideResults.Count
    $allReasoned = @($outsideResults | Where-Object { $_.exactReason }).Count -eq $outsideResults.Count
    $cases += [ordered]@{ name = 'external-output-root-refused-before-create'; pass = ($notCreated -and $allBlocked -and $allReasoned)
        detail = (($outsideResults | ForEach-Object { "target=$($_.target) exit=$($_.exitCode) created=$($_.created) awaited=$($_.awaited) reason=$($_.exactReason)" }) -join '; ') }

    # (3) an OutputRoot that is already a reparse point must be refused, with the exact reason ----
    $realDir = Join-Path $root 'guard-real'
    New-Item -ItemType Directory -Path $realDir | Out-Null
    $realFile = Join-Path $realDir 'data.txt'
    Set-Content -LiteralPath $realFile -Value 'external data' -Encoding UTF8
    $linkGuard = Join-Path $tempRoot ('issue7-link-guard-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $junction = $false
    try { New-Item -ItemType Junction -Path $linkGuard -Target $realDir -ErrorAction Stop | Out-Null; $junction = $true } catch { }
    $linkExit = $null; $linkReason = 'n/a'
    if ($junction) {
        $log = Join-Path $root 'guard-link-as-output.log'
        $child = Invoke-RoundChild 'junction-output-root' @('-File', $PSCommandPath, '-OutputRoot', $linkGuard, '-ResultDirectory', $childResults, '-InvocationId', 'cc44') $log
        $linkExit = $child.exitCode
        $linkReason = (@(Select-String -LiteralPath $log -Pattern 'OutputRoot|reparse' | ForEach-Object { $_.Line }) -join ' / ')
    }
    $cases += [ordered]@{ name = 'junction-output-root-refused'; pass = ($junction -and $linkExit -ne 0 -and (Test-Path -LiteralPath $realFile))
        detail = "junctionCreated=$junction childExit=$linkExit targetSurvived=$(Test-Path -LiteralPath $realFile) exactReason=$linkReason" }

    # (4) same-shell, non-recursive unlink of a link created by THIS round; target must survive ---
    if ($junction) {
        $unlink = Remove-OwnedJunction $linkGuard $tempRoot
        $script:junctionRemovals += [ordered]@{ path = $linkGuard; expectedParent = $tempRoot; removed = $unlink.removed
            linkType = $unlink.linkType; target = $unlink.target; targetSurvived = $unlink.targetSurvived
            ancestorReparse = @($unlink.ancestorReparse).Count; blockedReason = $unlink.blockedReason; method = $unlink.method
            childProcessesSpawned = 0 }
        $cases += [ordered]@{ name = 'same-shell-unlink-link-only'
            pass = ($unlink.removed -and $unlink.targetSurvived -and $unlink.linkType -eq 'Junction' -and $unlink.parent -eq $tempRoot -and @($unlink.ancestorReparse).Count -eq 0)
            detail = "removed=$($unlink.removed) method=$($unlink.method) linkType=$($unlink.linkType) parent=$($unlink.parent) targetSurvived=$($unlink.targetSurvived) ancestorsReparse=$(@($unlink.ancestorReparse).Count) childrenSpawned=0" }
    }

    # (5) a reparse point inside the subtree must stop the recursive delete and leave the target ---
    $guarded = New-GuardRoot 'guard-link-root'
    $innerLink = Join-Path $guarded.path 'link'
    $innerJunction = $false
    try { New-Item -ItemType Junction -Path $innerLink -Target $realDir -ErrorAction Stop | Out-Null; $innerJunction = $true } catch { }
    $res = if ($innerJunction) { Remove-OwnedRoot $guarded } else { $null }
    $cases += [ordered]@{ name = 'reparse-in-subtree-refused'
        pass = ($innerJunction -and $res -and (-not $res.removed) -and (Test-Path -LiteralPath $realFile) -and @($res.subtreeReparse).Count -gt 0)
        detail = "junctionCreated=$innerJunction removed=$(if ($res) { $res.removed } else { 'n/a' }) blocked=$(if ($res) { $res.blockedReason } else { 'n/a' }) subtreeReparse=$(@($res.subtreeReparse).Count) targetSurvived=$(Test-Path -LiteralPath $realFile)" }
    if ($innerJunction) {
        $unlink2 = Remove-OwnedJunction $innerLink $guarded.path
        $script:junctionRemovals += [ordered]@{ path = $innerLink; expectedParent = $guarded.path; removed = $unlink2.removed
            linkType = $unlink2.linkType; target = $unlink2.target; targetSurvived = $unlink2.targetSurvived
            ancestorReparse = @($unlink2.ancestorReparse).Count; blockedReason = $unlink2.blockedReason; method = $unlink2.method
            childProcessesSpawned = 0 }
        $afterControl = Remove-OwnedRoot $guarded
        $cases += [ordered]@{ name = 'junction-root-removable-after-same-shell-unlink'
            pass = ($unlink2.removed -and $afterControl.removed -and $unlink2.targetSurvived)
            detail = "linkRemoved=$($unlink2.removed) method=$($unlink2.method) removed=$($afterControl.removed) blocked=$($afterControl.blockedReason) targetSurvived=$($unlink2.targetSurvived)" }
    }

    # (6) a directory this run did not create must not be owned just because of its path --------
    $foreign = Join-Path $root 'guard-foreign'
    New-Item -ItemType Directory -Path $foreign | Out-Null
    $keep = Join-Path $foreign 'keep.txt'
    Set-Content -LiteralPath $keep -Value 'foreign content' -Encoding UTF8
    $forged = [ordered]@{ path = $foreign; ownerPath = (Join-Path $foreign 'round-owner.json')
        ownerJson = '{"forged":true}'; tempRoot = $root; requested = $foreign }
    $res = Remove-OwnedRoot $forged
    $cases += [ordered]@{ name = 'foreign-dir-not-owned'; pass = ((-not $res.removed) -and (Test-Path -LiteralPath $keep) -and $res.blockedReason)
        detail = "removed=$($res.removed) blocked=$($res.blockedReason) keepSurvived=$(Test-Path -LiteralPath $keep)" }

    # (7) results are created with FileMode::CreateNew: an existing name is refused, never rewritten -
    $collisionDir = Join-Path $root 'guard-result'
    New-Item -ItemType Directory -Path $collisionDir | Out-Null
    $collisionPath = Join-Path $collisionDir 'result-collision-control.json'
    $firstWrite = Write-NewFile $collisionPath '{"first":true}'
    $collisionShaBefore = (Get-Sha256OrNull $collisionPath).sha256
    $savedErrors = @($script:resultWriteErrors); $savedRefusals = @($script:resultRefusals); $savedFallbacks = @($script:resultFallbacks)
    $savedStatus = $script:status; $savedStage = $script:stage
    $script:resultWriteErrors = @(); $script:resultRefusals = @(); $script:resultFallbacks = @()
    $secondWritten = @(Write-RoundResult $owned @($collisionPath))
    $refusedNames = @($script:resultRefusals); $fallbackNames = @($script:resultFallbacks); $collisionErrors = @($script:resultWriteErrors)
    $collisionShaAfter = (Get-Sha256OrNull $collisionPath).sha256
    $fallbackKept = @($fallbackNames | Where-Object { Test-Path -LiteralPath $_ }).Count -eq $fallbackNames.Count
    $cases += [ordered]@{ name = 'result-collision-refused-and-preserved'
        pass = ($firstWrite.written -and $secondWritten.Count -eq 0 -and $refusedNames.Count -eq 1 -and $fallbackNames.Count -eq 1 -and $fallbackKept -and $collisionErrors.Count -ge 1 -and $collisionShaAfter -eq $collisionShaBefore)
        detail = "firstWritten=$([bool]$firstWrite.written) secondWritten=$($secondWritten.Count) refused=$($refusedNames.Count) fallback=$($fallbackNames.Count) fallbackKept=$fallbackKept errors=$($collisionErrors.Count) shaUnchanged=$($collisionShaAfter -eq $collisionShaBefore) reason=$($collisionErrors -join ' | ')" }

    # (7a) THE reviewer counterexample: the fallback JSON must describe the FINAL state. A refused
    #      durable write is the BLOCKED decision, applied BEFORE the fallback is serialised; the old
    #      implementation serialised once up front and kept writing that stale text (false PASS + zero
    #      refusals with 0 bytes of usable record). Assert on the parsed fallback, not on counters.
    $fallbackParse = $null; $fallbackParseError = $null; $fallbackVerify = 'n/a'; $fallbackBytes = 0
    if ($fallbackNames.Count -ge 1) {
        $fallbackFile = $fallbackNames[$fallbackNames.Count - 1]
        try {
            $fallbackBytes = if (Test-Path -LiteralPath $fallbackFile) { (Get-Item -LiteralPath $fallbackFile).Length } else { 0 }
            $fallbackParse = Get-Content -LiteralPath $fallbackFile -Raw | ConvertFrom-Json
            $fallbackVerify = Test-WrittenResult $fallbackFile $owned
        } catch { $fallbackParseError = $_.Exception.Message }
    }
    $fallbackBlocked = ($fallbackParse -and [string]$fallbackParse.status -eq 'BLOCKED')
    $fallbackRefused = ($fallbackParse -and @($fallbackParse.resultRefusals) -contains $collisionPath)
    $fallbackSelfListed = ($fallbackParse -and @($fallbackParse.resultFallbacks).Count -eq 1)
    $cases += [ordered]@{ name = 'result-fallback-json-matches-final-state'
        pass = ($script:status -eq 'BLOCKED' -and $fallbackBytes -gt 0 -and -not $fallbackParseError -and
            $fallbackBlocked -and $fallbackRefused -and $fallbackSelfListed -and -not $fallbackVerify -and
            $collisionShaAfter -eq $collisionShaBefore)
        detail = "liveStatus=$($script:status) fallbackBytes=$fallbackBytes parsedStatus=$(if ($fallbackParse) { $fallbackParse.status } else { 'n/a' }) refusedInJson=$(if ($fallbackParse) { @($fallbackParse.resultRefusals).Count } else { 'n/a' }) fallbacksInJson=$(if ($fallbackParse) { @($fallbackParse.resultFallbacks).Count } else { 'n/a' }) verify=$(if ($fallbackVerify) { $fallbackVerify } else { 'consistent' }) parseError=$fallbackParseError firstShaUnchanged=$($collisionShaAfter -eq $collisionShaBefore)" }

    # (7a-2) bounded red proof for the same item: with the legacy up-front serialisation reproduced,
    # the verifier must RETURN AN ERROR (the record is stale: pre-refusal status, zero refusals). A
    # verifier that stayed silent here would be rubber-stamping, so this control is the negative half.
    $legacyCollision = Join-Path $collisionDir 'result-legacy-collision.json'
    $legacyFirst = Write-NewFile $legacyCollision '{"first":true}'
    $savedLegacy = $script:legacyFallbackSerialization
    $script:legacyFallbackSerialization = $true
    $script:resultWriteErrors = @(); $script:resultRefusals = @(); $script:resultFallbacks = @(); $script:status = 'PASS'
    $legacyWritten = @(Write-RoundResult $owned @($legacyCollision))
    $legacyFallback = if ($script:resultFallbacks.Count -gt 0) { $script:resultFallbacks[$script:resultFallbacks.Count - 1] } else { $null }
    $legacyVerify = if ($legacyFallback) { Test-WrittenResult $legacyFallback $owned } else { 'no fallback was written' }
    $script:legacyFallbackSerialization = $savedLegacy
    $cases += [ordered]@{ name = 'legacy-stale-fallback-is-detected-by-verifier'
        pass = ([bool]$legacyFirst.written -and $legacyWritten.Count -eq 0 -and $legacyFallback -and $legacyVerify)
        detail = "legacyFallback=$legacyFallback verifierRejection=$legacyVerify" }
    $script:resultWriteErrors = $savedErrors; $script:resultRefusals = $savedRefusals; $script:resultFallbacks = $savedFallbacks
    $script:status = $savedStatus; $script:stage = $savedStage

    # (7b) a nonce failure AFTER the directory exists must never be reported as "no root created" ----
    $savedInject = $script:injectNonceWriteFailure
    $savedCreation = $script:rootCreation
    $script:injectNonceWriteFailure = $true
    $partialOwner = $null; $partialThrew = $false
    try { $partialOwner = New-OwnedRoot $null } catch { $partialThrew = $true }
    $script:injectNonceWriteFailure = $savedInject
    $creationAfter = $script:rootCreation
    $recordedCreated = [bool]$creationAfter.directoryCreated
    $recordedNonce = [bool]$creationAfter.ownerNonceWritten
    $partialPath = $creationAfter.resolved
    $partialExists = ($partialPath -and (Test-Path -LiteralPath $partialPath))
    $partialCleanup = Remove-PartialOwnedRoot $creationAfter
    $partialGone = ($partialPath -and -not (Test-Path -LiteralPath $partialPath))
    $script:rootCreation = $savedCreation
    $cases += [ordered]@{ name = 'partial-root-nonce-failure-recorded-and-cleaned'
        pass = ($partialThrew -and -not $partialOwner -and $recordedCreated -and -not $recordedNonce -and $partialExists -and $partialCleanup.removed -and $partialGone)
        detail = "threw=$partialThrew ownerReturned=$($null -ne $partialOwner) directoryCreated=$recordedCreated ownerNonceWritten=$recordedNonce path=$partialPath existedAfterFailure=$partialExists partialRemoved=$($partialCleanup.removed) bytesBefore=$($partialCleanup.bytesBefore) gone=$partialGone blocked=$($partialCleanup.blockedReason)" }
    $script:guardRemovals += [ordered]@{ path = $partialPath; expectedParent = $tempRoot; removed = $partialCleanup.removed
        bytesBefore = $partialCleanup.bytesBefore; filesBefore = $partialCleanup.filesBefore
        blockedReason = $partialCleanup.blockedReason; residualPaths = @($partialCleanup.residualPaths) }

    # (7c) an unverified partial root (nonce from another process) must be refused, bytes kept -------
    $foreignPartialDir = Join-Path $root 'guard-partial-foreign'
    New-Item -ItemType Directory -Path $foreignPartialDir | Out-Null
    $foreignKeep = Join-Path $foreignPartialDir 'keep.bin'
    [IO.File]::WriteAllBytes($foreignKeep, (New-Object byte[] 4096))
    [IO.File]::WriteAllText((Join-Path $foreignPartialDir 'round-owner.json'),
        ('{"schema":"issue7-floor-receipt-root-v1","pid":' + ([int]$PID + 1000) + '}'), [Text.UTF8Encoding]::new($false))
    $foreignCreation = [ordered]@{ directoryCreated = $true; resolved = $foreignPartialDir; tempRoot = $root }
    $foreignRes = Remove-PartialOwnedRoot $foreignCreation
    $cases += [ordered]@{ name = 'partial-root-unverified-nonce-refused'
        pass = ((-not $foreignRes.removed) -and $foreignRes.blockedReason -and (Test-Path -LiteralPath $foreignKeep) -and
            $foreignRes.ownerNoncePresent -and -not $foreignRes.ownerNonceVerified -and $foreignRes.residualPaths.Count -gt 0 -and $foreignRes.bytesBefore -gt 0)
        detail = "removed=$($foreignRes.removed) blocked=$($foreignRes.blockedReason) ownerNoncePresent=$($foreignRes.ownerNoncePresent) ownerNonceVerified=$($foreignRes.ownerNonceVerified) keepSurvived=$(Test-Path -LiteralPath $foreignKeep) residual=$($foreignRes.residualPaths -join '|') bytesBefore=$($foreignRes.bytesBefore)" }
    $foreignGuarded = Remove-GuardDir $foreignPartialDir $root
    $script:guardRemovals += [ordered]@{ path = $foreignPartialDir; expectedParent = $root; removed = $foreignGuarded.removed
        bytesBefore = $foreignGuarded.bytesBefore; filesBefore = $foreignGuarded.filesBefore
        blockedReason = $foreignGuarded.blockedReason; residualPaths = @($foreignGuarded.residualPaths) }

    # (8) blocked cleanup must record residual path + before/after bytes and report not-removed --
    $locked = New-GuardRoot 'guard-locked'
    $lockedFile = Join-Path $locked.path 'locked.bin'
    [IO.File]::WriteAllBytes($lockedFile, (New-Object byte[] 65536))
    $handle = [IO.File]::Open($lockedFile, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
    $blockedResult = $null
    try { $blockedResult = Remove-OwnedRoot $locked } finally { $handle.Dispose() }
    $cases += [ordered]@{ name = 'cleanup-blocked-records-residual'
        pass = ((-not $blockedResult.removed) -and $blockedResult.blockedReason -and $blockedResult.residualPaths.Count -gt 0 -and $blockedResult.bytesBefore -gt 0 -and $blockedResult.bytesAfter -gt 0)
        detail = "removed=$($blockedResult.removed) blocked=$($blockedResult.blockedReason) residual=$($blockedResult.residualPaths -join '|') bytesBefore=$($blockedResult.bytesBefore) bytesAfter=$($blockedResult.bytesAfter)" }
    $release = Remove-OwnedRoot $locked
    $cases += [ordered]@{ name = 'blocked-root-removable-after-release'; pass = [bool]$release.removed
        detail = "removed=$($release.removed) blocked=$($release.blockedReason)" }

    # (9)(10) injected drift / unreadable identity: must not PASS, and cleanup must still execute --
    $env:ETGM_FLOOR_RECEIPT_GUARD = '1'
    foreach ($inject in @(@('source-drift', 'dd55'), @('hash-unreadable', 'ee66'))) {
        $log = Join-Path $root ("child-" + $inject[0] + ".log")
        $before = @(Get-ChildItem -LiteralPath $childResults -Filter 'result-*.json' -ErrorAction SilentlyContinue)
        $child = Invoke-RoundChild $inject[0] @('-File', $PSCommandPath, '-FaultInject', $inject[0], '-ResultDirectory', $childResults, '-InvocationId', $inject[1]) $log
        $childExit = $child.exitCode
        $after = @(Get-ChildItem -LiteralPath $childResults -Filter 'result-*.json' -ErrorAction SilentlyContinue |
            Where-Object { $before.FullName -notcontains $_.FullName } | Sort-Object LastWriteTime)
        $newest = $after | Select-Object -Last 1
        $detail = "childExit=$childExit resultFound=$([bool]$newest)"
        $ok = $false
        if ($newest) {
            try {
                $j = Get-Content -Raw -LiteralPath $newest.FullName | ConvertFrom-Json
                $childRootGone = -not (Test-Path -LiteralPath $j.root.path)
                $driftRecorded = (@($j.fenceDrift).Count + @($j.fenceErrors).Count) -gt 0
                $ok = ($childExit -ne 0) -and ($j.status -eq 'FAIL') -and $driftRecorded -and ($j.cleanup.removed -eq $true) -and $childRootGone
                $detail = "childExit=$childExit status=$($j.status) drift=$(@($j.fenceDrift).Count) fenceErrors=$(@($j.fenceErrors).Count) cleanupRemoved=$($j.cleanup.removed) childRootGone=$childRootGone"
            } catch { $detail = "childExit=$childExit resultParseError=$($_.Exception.Message)" }
        }
        $cases += [ordered]@{ name = ("injected-" + $inject[0] + "-fails-with-cleanup"); pass = $ok; detail = $detail }
    }
    Remove-Item Env:ETGM_FLOOR_RECEIPT_GUARD -ErrorAction SilentlyContinue

    $failures = @($cases | Where-Object { -not $_.pass }).Count
    $script:summaryLines = @($cases | ForEach-Object { ($(if ($_.pass) { 'PASS' } else { 'FAIL' })) + ' safety-' + $_.name + ' :: ' + $_.detail })
    $script:summaryLines += ('SAFETY-SELFTEST checks=' + $cases.Count + ' failures=' + $failures)
    return [ordered]@{ checks = $cases.Count; failures = $failures; cases = $cases; resultsDirectory = $childResults }
}

# ---------------------------------------------------------------------------------------------
# main
# ---------------------------------------------------------------------------------------------
$resultTargets = @((Join-Path $ResultDirectory ('result-' + $stamp + '-' + $invocationId + '.json')))
$resultWriteErrors = @()
$compilerShaBefore = $null
$extractorLive = $null
$extractorShaBefore = $null
try {
    $stage = 'root'
    $owner = New-OwnedRoot $OutputRoot
    $out = Join-Path $owner.path ('recovery-floor-receipt-' + $stamp)
    New-Item -ItemType Directory -Path $out -ErrorAction Stop | Out-Null
    $inputs = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
    $compileLog = Join-Path $out 'compile.log'
    $runLog = Join-Path $out 'run.log'
    $resultTargets += (Join-Path $out 'result.json')
    $identityTarget = Join-Path $ResultDirectory ('inputs-' + $stamp + '-' + $invocationId + '.json')

    if ($SafetySelfTest) {
        $stage = 'safety-selftest'
        $selfTest = Invoke-SafetySelfTest $owner
        $script:selfTest = $selfTest
        $status = if ($selfTest.failures -eq 0) { 'PASS' } else { 'FAIL' }
        # Skip the fixture round; the finally block still records the result and cleans the root.
        throw [System.Management.Automation.RuntimeException]::new('__selftest_complete__')
    }

    $stage = 'freeze'
    $source = (Resolve-Path -LiteralPath $SourceDirectory).Path
    $files = @('EtgMultiplayerProtocol.cs','EtgMultiplayerRecoveryReadiness.cs','EtgMultiplayerReliableStream.cs',
        'EtgMultiplayerIncome.cs','EtgMultiplayerCurrency.cs','EtgMultiplayerMod.cs','EtgMultiplayerRecoveryJournal.cs',
        'EtgMultiplayerRecoveryState.cs','EtgMultiplayerCoinBaselineTransfer.cs','EtgMultiplayerReconnect.cs',
        'EtgMultiplayerNpcHostJournal.cs','EtgMultiplayerHostContinuation.cs','EtgMultiplayerRecoveryCommit.cs',
        'EtgMultiplayerFloors.cs')
    foreach ($name in $files) {
        Copy-Item -LiteralPath (Join-Path $source $name) -Destination (Join-Path $inputs.FullName $name) -ErrorAction Stop
        Add-FrozenIdentity (Join-Path $source $name) (Join-Path $inputs.FullName $name)
    }
    $fixtures = @('RecoveryPluginTests.cs','RecoveryIncomePersistenceTests.cs','RecoveryJournalIncomeTests.cs',
        'RecoveryCommitFixture.cs','RecoveryInventoryFailureTests.cs','RecoveryPostInventoryTests.cs',
        'RecoveryFloorReceiptTests.cs','test_recovery_floor_receipt.ps1')
    foreach ($name in $fixtures) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputs.FullName $name) -ErrorAction Stop
        Add-FrozenIdentity (Join-Path $PSScriptRoot $name) (Join-Path $inputs.FullName $name)
    }
    Add-FrozenIdentity $PSCommandPath (Join-Path $inputs.FullName 'runner.self.ps1')
    Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $inputs.FullName 'runner.self.ps1') -ErrorAction Stop
    # the frozen copy is what gets hashed on both fences: re-record it now that the bytes exist
    $identities[$identities.Count - 1].sha256 = (Get-Sha256OrNull (Join-Path $inputs.FullName 'runner.self.ps1')).sha256
    $identities[$identities.Count - 1].hashError = $null
    $identities[$identities.Count - 1].bytes = (Get-Item -LiteralPath (Join-Path $inputs.FullName 'runner.self.ps1')).Length
    # Frozen extractor + frozen Roslyn dependency directory: the run invokes THIS copy only.
    $extractorLive = Join-Path $project 'tools/extract_product_members.ps1'
    $roslynLive = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
    $frozenTools = Join-Path $out 'frozen/tools'
    $frozenRoslyn = Join-Path $frozenTools 'sync_audit/bin/Debug/net8.0'
    New-Item -ItemType Directory -Path $frozenRoslyn -Force | Out-Null
    $extractorFrozen = Join-Path $frozenTools 'extract_product_members.ps1'
    Copy-Item -LiteralPath $extractorLive -Destination $extractorFrozen -ErrorAction Stop
    $extractorShaBefore = (Get-Sha256OrNull $extractorFrozen).sha256
    if ((Get-Sha256OrNull $extractorLive).sha256 -ne $extractorShaBefore) { throw 'Live extractor differs from the frozen copy at freeze time.' }
    foreach ($dll in @(Get-ChildItem -LiteralPath $roslynLive -Filter 'Microsoft.CodeAnalysis*.dll' -ErrorAction Stop)) {
        Copy-Item -LiteralPath $dll.FullName -Destination (Join-Path $frozenRoslyn $dll.Name) -ErrorAction Stop
        $extractorDlls += [ordered]@{ live = $dll.FullName; frozen = (Join-Path $frozenRoslyn $dll.Name); sha256 = (Get-Sha256OrNull (Join-Path $frozenRoslyn $dll.Name)).sha256 }
    }
    if ($extractorDlls.Count -eq 0) { throw 'No Roslyn dependency assemblies were frozen.' }
    $compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $compilerShaBefore = (Get-Sha256OrNull $compiler).sha256
    if (-not $compilerShaBefore) { throw "csc.exe is unreadable: $compiler" }
    $inputBytesBefore = [int64](($identities | ForEach-Object { $_.bytes } | Measure-Object -Sum).Sum)
    try {
        if (-not (Test-Path -LiteralPath $ResultDirectory)) { New-Item -ItemType Directory -Path $ResultDirectory -Force | Out-Null }
        $identityWrite = Write-NewFile $identityTarget ($identities | ConvertTo-Json -Depth 5)
        if (-not $identityWrite.written) { $fenceErrors += ('identity record refused: ' + $identityWrite.error) }
    } catch { $fenceErrors += ('identity record failed: ' + $_.Exception.Message) }

    $stage = 'extract'
    $members = @{
        'EtgMultiplayerMod.cs' = @('BeginRecoveryBarrier','RecoveryBaselineReady','TickRecoveryBarrier','RecoveryNamespaceMatches')
        'EtgMultiplayerCurrency.cs' = @('IncomeDomainProvider','IncomeDomainReady','OnIncomeRecoveryCancelled',
            'IncomeApplicationReady','InstallIncomeBaseline','InstallBaselineCoinState','baselineIdFrom','SyntheticCommit',
            'CommitContentHash','RequestIncomePersist','TickIncomePersist','WriteIncomeJournal','IncomePersistRetrySeconds',
            'IncomePersistMaxAttempts','RecoveryKindIncome','TryPrepareBaselineCoinState','CoinBaselineCoinSize',
            'AckNeedBaseline','pendingCoinExpirations','ReconcileIncomeJournal')
        'EtgMultiplayerCoinBaselineTransfer.cs' = @('coinSnapshotApplying','coinSnapshotRevisionBoundary')
        'EtgMultiplayerReconnect.cs' = @('PersistClientRecovery','PrepareRecoveryForFloorLoad','TickClientRecovery')
        'EtgMultiplayerNpcHostJournal.cs' = @('RecoveryKindNpcHost','NpcHostJournalFormat')
        'EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop','ClientRecoveryJournal','ValidateClientJournal',
            'EncodeClientJournal','DecodeClientJournal','CaptureClientJournal','RestoreClientJournal','ValidateClientRecoveryAssets')
        'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes','RecoverySelectedItem','applyingRecovery',
            'RecoveryEquipment','RecoveryInventory','CaptureRecoveryEquipment','CaptureRecoveryInventory',
            'RequireRecovery','ValidateRecoveryInventory','WriteRecoveryEquipment','ReadRecoveryEquipment',
            'EncodeRecoveryInventory','DecodeRecoveryInventory','ValidateRecoveryAssets','ApplyRecoveryInventory',
            'RecoveryMagic','RecoveryFormat','ClientJournalFormat','PackRecoveryFile','UnpackRecoveryFile',
            'CreateRecoveryItem','RecoveryItemMounted','MountRecoveryItem','MountRecoveryGun',
            'DeserializeRecoveryItem','RestoreFallbackGun')
        'EtgMultiplayerHostContinuation.cs' = @('RestoreCheckpointPlayer','TickHostContinuation')
        'EtgMultiplayerFloors.cs' = @('AcceptFloorDescriptor','BuildFloorDescriptor')
    }
    if ((Get-Content -Raw -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerRecoveryState.cs')).Contains('recoveryInventoryQuarantine')) {
        $members['EtgMultiplayerRecoveryState.cs'] += 'recoveryInventoryQuarantine'
    }
    if ((Get-Content -Raw -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerReconnect.cs')).Contains('ClientInventoryPreparationMatches')) {
        $members['EtgMultiplayerReconnect.cs'] += @('ClientInventoryPreparation','clientInventoryPreparation',
            'ClearClientInventoryPreparation','ClientInventoryPreparationMatches','RequireClientInventoryPreparation')
    }
    if ((Get-Content -Raw -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerHostContinuation.cs')).Contains('BeginCheckpointNativeRestore')) {
        $members['EtgMultiplayerHostContinuation.cs'] += @('CheckpointNativeRestoreCapacity','checkpointNativeRestores',
            'activeCheckpointNativeRestore','CheckpointNativeRestore','BeginCheckpointNativeRestore',
            'CheckpointNativeRestoreMatches','RequireCheckpointNativeRestore','FailCheckpointNativeRestore')
        if ((Get-Content -Raw -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerHostContinuation.cs')).Contains('ReleaseCheckpointRecoveryProtection')) {
            $members['EtgMultiplayerHostContinuation.cs'] += 'ReleaseCheckpointRecoveryProtection'
        }
    }
    $extracted = Join-Path $inputs.FullName 'JournalProductMembers.cs'
    & $extractorFrozen -Source $inputs.FullName -Out $extracted -Members $members `
        -Usings @('System.IO','System.Net','System.Reflection','System.Security.Cryptography')

    $stage = 'compile'
    $sources = @('EtgMultiplayerProtocol.cs','EtgMultiplayerRecoveryReadiness.cs','EtgMultiplayerReliableStream.cs',
        'EtgMultiplayerIncome.cs','RecoveryPluginTests.cs','RecoveryIncomePersistenceTests.cs',
        'RecoveryJournalIncomeTests.cs','RecoveryCommitFixture.cs','JournalProductMembers.cs',
        'EtgMultiplayerRecoveryCommit.cs','RecoveryInventoryFailureTests.cs','RecoveryPostInventoryTests.cs',
        'RecoveryFloorReceiptTests.cs') | ForEach-Object { Join-Path $inputs.FullName $_ }
    $exe = Join-Path $out 'RecoveryFloorReceiptTests.exe'
    $arguments = @('-nologo','-utf8output','-codepage:65001','-langversion:5','-target:exe',
        '-define:RECOVERY_EQUIPMENT;RECOVERY_POST_INVENTORY;RECOVERY_COMMIT',
        '-main:EtgMultiplayer.RecoveryFloorReceiptTests',"-out:$exe") + $sources
    $argumentLine = ($arguments -join ' ')
    # csc and the fixture binary run through the same recorded-process path as every other child of
    # this round: Start-Process -WindowStyle Hidden -PassThru -Wait, real PID + start time + awaited
    # exit code stored in childRuns, stdout/stderr merged into one log for the existing consumers.
    $compileChild = Invoke-RecordedProcess 'compile' $compiler $arguments $compileLog
    $compileExit = $compileChild.exitCode
    if ($compileExit -ne 0) { throw "floor-receipt fixture did not compile; see $compileLog" }

    $stage = 'run'
    $fixtureChild = Invoke-RecordedProcess 'fixture' $exe @() $runLog
    $testExit = $fixtureChild.exitCode
    foreach ($requiredChild in @('compile', 'fixture')) {
        $recordedChild = @($script:childRuns | Where-Object { $_.name -eq $requiredChild } | Select-Object -Last 1)
        if ($recordedChild.Count -eq 0) { $fenceErrors += ("child run '$requiredChild' was not recorded in childRuns") }
        elseif (-not $recordedChild[0].pid -or $null -eq $recordedChild[0].exitCode -or -not $recordedChild[0].awaited -or -not $recordedChild[0].pidStartTimeUtc) {
            $fenceErrors += ("child run '$requiredChild' lacks real process identity (pid/start/awaited/exit)")
        }
    }

    if ($FaultInject -eq 'source-drift') {
        Add-Content -LiteralPath (Join-Path $inputs.FullName 'RecoveryFloorReceiptTests.cs') -Value '// bounded source-drift injection (control only)' -Encoding UTF8
    } elseif ($FaultInject -eq 'hash-unreadable') {
        Remove-Item -LiteralPath (Join-Path $inputs.FullName 'RecoveryFloorReceiptTests.cs') -Force
    }

    if ($RegressionSuite) {
        # Re-run the documented historical regressions through their EXISTING entry point and fixtures
        # (tests/test_recovery_journal_income.ps1 is invoked unchanged) as recorded children inside this
        # round's own root. Nothing is written outside the owned root and no threshold is edited.
        $stage = 'regression'
        $allowedSuites = @('base', 'postinventory', 'equipment', 'hostcontinuation')
        $suiteNames = @($RegressionSuite -split '[,;]' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        if ($suiteNames.Count -eq 0) { throw 'RegressionSuite was empty.' }
        $regressionRunner = Join-Path $PSScriptRoot 'test_recovery_journal_income.ps1'
        $regressionRoot = Join-Path $owner.path 'regression'
        if (-not (Test-Path -LiteralPath $regressionRoot)) { New-Item -ItemType Directory -Path $regressionRoot -ErrorAction Stop | Out-Null }
        foreach ($suiteName in $suiteNames) {
            if ($suiteName -notin $allowedSuites) { throw "Unknown regression suite '$suiteName' (allowed: $($allowedSuites -join ','))" }
            $suiteLog = Join-Path $out ('regression-' + $suiteName + '.log')
            $suiteArgs = @('-File', $regressionRunner, '-Label', $suiteName, '-OutputRoot', $regressionRoot)
            if ($suiteName -eq 'postinventory') { $suiteArgs += '-PostInventory' }
            elseif ($suiteName -eq 'equipment') { $suiteArgs += '-Equipment' }
            elseif ($suiteName -eq 'hostcontinuation') { $suiteArgs += '-HostContinuation' }
            $suiteChild = Invoke-RoundChild ('regression-' + $suiteName) $suiteArgs $suiteLog
            $suiteSummary = @(); $suiteDir = $null; $suiteStatus = $null; $suiteCompileExit = $null; $suiteTestExit = $null
            $suiteResultPath = $null; $suiteResultSha = $null; $suiteParseError = $null
            try {
                $suiteLines = @(Get-Content -LiteralPath $suiteLog | Select-String -Pattern '^(PASS|FAIL|RECOVERY|SUMMARY|RESULT|ERROR)' | ForEach-Object { $_.Line })
                $suiteSummary = @($suiteLines | Where-Object { $_ -notmatch '^RESULT ' })
                $resultLine = @($suiteLines | Where-Object { $_ -match '^RESULT ' } | Select-Object -Last 1)
                if ($resultLine.Count -gt 0) { $suiteDir = ($resultLine[0] -replace '^RESULT\s+', '').Trim() }
                if ($suiteDir) {
                    $suiteResultPath = Join-Path $suiteDir 'result.json'
                    if (Test-Path -LiteralPath $suiteResultPath) {
                        $suiteResultSha = (Get-Sha256OrNull $suiteResultPath).sha256
                        $suiteJson = Get-Content -LiteralPath $suiteResultPath -Raw | ConvertFrom-Json
                        $suiteStatus = $suiteJson.status; $suiteCompileExit = $suiteJson.compileExit; $suiteTestExit = $suiteJson.testExit
                    }
                }
            } catch { $suiteParseError = $_.Exception.Message }
            $suiteOk = ($suiteChild.exitCode -eq 0 -and $suiteStatus -eq 'PASS' -and $suiteTestExit -eq 0)
            $script:regressionSuites += [ordered]@{
                name = $suiteName; pass = $suiteOk; exitCode = $suiteChild.exitCode; pid = $suiteChild.pid
                awaited = $suiteChild.awaited; resultPath = $suiteResultPath; resultSha256 = $suiteResultSha
                status = $suiteStatus; compileExit = $suiteCompileExit; testExit = $suiteTestExit
                parseError = $suiteParseError; summary = $suiteSummary
            }
            Write-Output ('REGRESSION ' + $suiteName + ' status=' + $suiteStatus + ' exit=' + $suiteChild.exitCode +
                ' compileExit=' + $suiteCompileExit + ' testExit=' + $suiteTestExit + ' result=' + $suiteResultPath)
            if (-not $suiteOk) { throw ('regression suite did not pass: ' + $suiteName + ' (status=' + $suiteStatus + ', exit=' + $suiteChild.exitCode + ')') }
        }
    }

    $stage = 'fence'
    $fenceAfter = Get-FenceAfter
    foreach ($dll in $extractorDlls) {
        $now = Get-Sha256OrNull $dll.frozen
        if ($now.sha256 -ne $dll.sha256) { $fenceDrift += $dll.live }
    }
    $extractorNow = (Get-Sha256OrNull $extractorFrozen).sha256
    if ($extractorNow -ne $extractorShaBefore) { $fenceDrift += 'frozen extractor' }
    if ((Get-Sha256OrNull $compiler).sha256 -ne $compilerShaBefore) { $fenceDrift += $compiler }
    $status = if ($testExit -eq 0 -and $fenceDrift.Count -eq 0 -and $fenceErrors.Count -eq 0) { 'PASS' } else { 'FAIL' }
}
catch {
    if ($_.Exception.Message -eq '__selftest_complete__') {
        # bounded safety controls finished; $status already carries their verdict
    } elseif ($_.Exception.Message -like '*OutputRoot*' -or $_.Exception.Message -like '*temp root ancestor chain*' -or $_.Exception.Message -like '*resolved root is not a direct child*') {
        # Ownership/boundary refusal: never the caller's directory, and never this round's own root.
        $stage = 'root-refused'; $status = 'BLOCKED'
    } else { $status = 'FAIL' }
    if (-not $runLog) { $runLog = $null }
    try {
        if ($runLog) { $_ | Out-String | Add-Content -LiteralPath $runLog -Encoding UTF8 }
    } catch { }
    Write-Output ('ERROR ' + $_.Exception.Message)
}
finally {
    # Every step individually guarded: a hash/IO error here can no longer skip cleanup or the result.
    try { if ($identities.Count -gt 0 -and $fenceAfter.Count -eq 0) { $fenceAfter = @(Get-FenceAfter) } } catch { $fenceErrors += ('end fence failed: ' + $_.Exception.Message) }
    if ($status -eq 'PASS' -and ($fenceDrift.Count -gt 0 -or $fenceErrors.Count -gt 0)) { $status = 'FAIL' }
    # The case lines live in the run log, which is removed together with the owned root: read them first.
    try {
        if (-not $SafetySelfTest -and $runLog -and (Test-Path -LiteralPath $runLog)) {
            $summaryLines = @(Get-Content -LiteralPath $runLog | Select-String -Pattern '^(PASS|FAIL) floor-receipt|^RECOVERY-FLOOR-RECEIPT|^PASS safety-|^FAIL safety-|^SAFETY-SELFTEST' | ForEach-Object { $_.Line })
        }
    } catch { }
    $inRootTargets = @(); $durableTargets = @($resultTargets)
    if ($out) {
        $inRootTargets = @($resultTargets | Where-Object { $_.StartsWith($out, [StringComparison]::OrdinalIgnoreCase) })
        $durableTargets = @($resultTargets | Where-Object { -not $_.StartsWith($out, [StringComparison]::OrdinalIgnoreCase) })
    }
    # The in-root copy is written before the delete and is removed with the owned root; it never resurrects it.
    $writtenInRoot = @()
    $cleanup = [ordered]@{ attempted = $false; removed = $false; reason = 'in-root copy precedes cleanup'; residualPaths = @() }
    try { if ($inRootTargets.Count -gt 0) { $writtenInRoot = Write-RoundResult $owner $inRootTargets } } catch { $writtenInRoot = @(); $resultWriteErrors += ('in-root result writer threw: ' + $_.Exception.Message) }
    try {
        if ($owner) {
            if ($KeepTemp) { $cleanup = [ordered]@{ attempted = $false; reason = 'KeepTemp'; removed = $false; residualPaths = @(); bytesBefore = 0; bytesAfter = 0 } }
            else { $cleanup = Remove-OwnedRoot $owner }
            if (-not $KeepTemp -and $cleanup -and -not $cleanup.removed) { $status = 'BLOCKED' }
        } elseif ($script:rootCreation -and $script:rootCreation.directoryCreated) {
            # The owner object never materialised but the directory DID exist: never report "no root
            # was created". Re-verify the recorded path and either remove it in-process or record the
            # real residual; an unremovable partial root blocks the round.
            $script:partialRootCleanup = Remove-PartialOwnedRoot $script:rootCreation
            $cleanup = [ordered]@{ attempted = $true; removed = $script:partialRootCleanup.removed
                reason = 'partial root (owner nonce failed after the directory was created)'
                bytesBefore = $script:partialRootCleanup.bytesBefore; filesBefore = $script:partialRootCleanup.filesBefore
                bytesAfter = $script:partialRootCleanup.bytesAfter; filesAfter = $script:partialRootCleanup.filesAfter
                blockedReason = $script:partialRootCleanup.blockedReason; residualPaths = @($script:partialRootCleanup.residualPaths)
                partialRoot = $true }
            if (-not $script:partialRootCleanup.removed) { $status = 'BLOCKED' }
        } else {
            $cleanup = [ordered]@{ attempted = $false; reason = 'no root was created by this invocation'; removed = $false; residualPaths = @() }
        }
    } catch { $cleanup = [ordered]@{ attempted = $true; removed = $false; blockedReason = ('cleanup threw: ' + $_.Exception.Message); residualPaths = @() }; $status = 'BLOCKED' }
    # Final decision BEFORE the durable record is serialised: a refused result write already sets
    # BLOCKED inside the writer (before its fallback is serialised), and no status transition happens
    # after this point except a verification failure, which is reported and exits non-zero.
    if ($resultWriteErrors.Count -gt 0 -and $status -eq 'PASS') { $status = 'BLOCKED' }
    if ($script:partialRootCleanup -and -not $script:partialRootCleanup.removed) { $status = 'BLOCKED' }
    # Durable copies live outside the owned root and carry the real cleanup record.
    $written = @()
    try { if ($durableTargets.Count -gt 0) { $written = Write-RoundResult $owner $durableTargets } } catch { $written = @(); $resultWriteErrors += ('durable result writer threw: ' + $_.Exception.Message) }
    # Read the actual bytes back: a durable record (primary or fallback) must describe THIS final state
    # - status, stage, exit codes, refusals, fallbacks, write errors, verify errors, children,
    # regressions, cleanup and root-creation - and must not be a stale pre-refusal snapshot, a 0-byte
    # file or an unparseable one. Any mismatch is recorded and forces a non-zero exit.
    foreach ($durableFile in @($written) + @($script:resultFallbacks | Where-Object { $out -and -not $_.StartsWith($out, [StringComparison]::OrdinalIgnoreCase) })) {
        $verifyError = Test-WrittenResult $durableFile $owner
        if ($verifyError) { $script:resultVerifyErrors += $verifyError }
    }
    if ($script:resultVerifyErrors.Count -gt 0) { $status = 'BLOCKED' }
    $surviving = @($writtenInRoot | Where-Object { Test-Path -LiteralPath $_ }) + @($written)
    $summaryLines | ForEach-Object { Write-Output $_ }
    Write-Output ('RESULT ' + $out)
    Write-Output ("STATUS=$status STAGE=$stage COMPILE_EXIT=$compileExit TEST_EXIT=$testExit")
    Write-Output ("FENCE drift=$($fenceDrift.Count) errors=$($fenceErrors.Count) clean=$(($fenceDrift.Count -eq 0 -and $fenceErrors.Count -eq 0))")
    if ($cleanup) {
        Write-Output ('CLEANUP removed={0} attempted={1} bytesBefore={2} filesBefore={3} bytesAfter={4} residual={5} blocked={6}' -f `
            $cleanup.removed, $cleanup.attempted, $cleanup.bytesBefore, $cleanup.filesBefore, $cleanup.bytesAfter,
            ($cleanup.residualPaths -join '|'), $cleanup.blockedReason)
    }
    if ($script:partialRootCleanup) {
        Write-Output ('PARTIAL-ROOT removed={0} attempted={1} path={2} bytesBefore={3} filesBefore={4} bytesAfter={5} residual={6} blocked={7}' -f `
            $script:partialRootCleanup.removed, $script:partialRootCleanup.attempted, $script:partialRootCleanup.path,
            $script:partialRootCleanup.bytesBefore, $script:partialRootCleanup.filesBefore, $script:partialRootCleanup.bytesAfter,
            ($script:partialRootCleanup.residualPaths -join '|'), $script:partialRootCleanup.blockedReason)
    }
    if ($resultWriteErrors.Count -gt 0) { $resultWriteErrors | ForEach-Object { Write-Output ('RESULT-WRITE-ERROR ' + $_) } }
    if ($resultVerifyErrors.Count -gt 0) { $resultVerifyErrors | ForEach-Object { Write-Output ('RESULT-VERIFY-ERROR ' + $_) } }
    if ($resultRefusals.Count -gt 0) { Write-Output ('RESULT-REFUSED ' + ($resultRefusals -join '|')) }
    if ($resultFallbacks.Count -gt 0) { Write-Output ('RESULT-FALLBACK ' + ($resultFallbacks -join '|')) }
    if ($childRuns.Count -gt 0) { Write-Output ('CHILDREN ' + (($childRuns | ForEach-Object { "$($_.name):pid=$($_.pid):exit=$($_.exitCode):awaited=$($_.awaited)" }) -join '|')) }
    if ($regressionSuites.Count -gt 0) { $regressionSuites | ForEach-Object { Write-Output ('REGRESSION-RECORD ' + $_.name + ' status=' + $_.status + ' exit=' + $_.exitCode + ' result=' + $_.resultPath) } }
    Write-Output ('RESULT-FILES ' + ($surviving -join '|'))
}
$exitCode = switch ($status) { 'PASS' { 0 } 'FAIL' { 1 } default { 2 } }
Write-Output ("EXIT $exitCode")
exit $exitCode
