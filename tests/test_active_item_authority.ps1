param(
    [switch]$ExpectRed,
    [switch]$NoMutation,
    [switch]$SafetyPath,
    # Control-only overrides, used by the -SafetyPath refusal control to force a taken result path in a
    # child run; they are recorded in the result and never used by a normal run.
    [string]$ResultPathOverride = '',
    [string]$ResultBaseOverride = '',
    [string]$Label = ''
)
# Issue #6 active-item authority regression (client-side answer ownership).
#
# The product members under test are extracted verbatim from src/EtgMultiplayerActiveEffects.cs by
# tools/extract_product_members.ps1 and compiled against tests/ActiveItemAuthorityTests.cs, so the
# suite runs the real answer datagram, the real send member, the real pending list, the real
# retransmission loop and the real heal path instead of a copy.  Native/Unity boundaries are fixture
# stubs and the result says which ones.
#
# Two modes:
#   * default / -ExpectRed : compile + run the suite in one GUID direct child of %TEMP%.
#   * -SafetyPath          : build nothing.  It proves the runner's own safety gates with real
#                            controls (planned root absent, reuse refused, a real junction refused as
#                            the root and in the subtree, a real child process detected by identity,
#                            a real child referencing the root detected, then the exact-root cleanup).
#                            Run this before the official red/green rounds; it takes seconds.
#
# Discipline this script keeps for its evidence to mean anything:
#   * the janitor can only ever address the exact GUID root planned and printed before creation; the
#     root itself, every ancestor and the whole subtree are checked for reparse points; a child
#     process that is not byte-identical (pid + creation time + image path + image hash) to the
#     snapshot taken before anything was created blocks the delete, and no process name is ever
#     exempted;
#   * these are point-in-time checks, not an exhaustive kernel-level proof: the exclusion is the
#     exclusive-handle open, and the run records exactly which checks ran and what they saw;
#   * every input (compiler, extractor, the Roslyn assemblies the extractor loads, the running pwsh,
#     both sources, the fixture and this script) is bound by size and SHA256 before the first build
#     and fenced again after the last one; an unreadable identity is recorded and fails the run;
#   * source fence, cleanup and result writing are three independent guarantees: a failure in one
#     never skips another, and the result is assembled only from values captured before the build;
#   * `-ExpectRed` is the pre-fix phase: the current tree must fail on the named behavioural cases -
#     a compile error, a crash or a missing SUMMARY is not red evidence;
#   * the result directory, its label and its files are never reused or overwritten.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if ($Label -and $Label -notmatch '^[a-z0-9][a-z0-9-]{0,31}$') {
    throw "LABEL: -Label must match ^[a-z0-9][a-z0-9-]{0,31}$ (got '$Label')."
}
$project = Split-Path $PSScriptRoot -Parent
$sourceRoot = Join-Path $project 'src'
$product = Join-Path $sourceRoot 'EtgMultiplayerActiveEffects.cs'
$modSource = Join-Path $sourceRoot 'EtgMultiplayerMod.cs'
$combatSource = Join-Path $sourceRoot 'EtgMultiplayerCombat.cs'
$identitySource = Join-Path $sourceRoot 'EtgMultiplayerIdentity.cs'
$protocolSource = Join-Path $sourceRoot 'EtgMultiplayerProtocol.cs'
$fixture = Join-Path $PSScriptRoot 'ActiveItemAuthorityTests.cs'
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$systemDll = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll"
$coreDll = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll"
$roslynDir = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$roslynDlls = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $roslynDir $_ }
$pwshHost = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
if (-not $pwshHost -or -not (Test-Path -LiteralPath $pwshHost)) { throw "PWSH_BINDING: cannot resolve the running pwsh: $pwshHost" }
if (-not (Test-Path -LiteralPath $compiler)) { throw "COMPILER_BINDING: not found: $compiler" }
if ($compiler -notmatch 'Framework64/v4\.0\.30319/csc\.exe$') {
    throw "COMPILER_BINDING: unexpected compiler path: $compiler"
}
foreach ($dll in $roslynDlls) {
    if (-not (Test-Path -LiteralPath $dll)) { throw "ROSLYN_BINDING: not found: $dll" }
}

# ---- early state: everything the finally block may need exists before anything can fail ---------
$cases = @()
$controls = @()
$beforeBytes = $null
$inputFence = $null
$identityBefore = @()
$unreadableInputs = @()
$extractIdentity = $null
$roslynUsed = @()
$pins = $null
$pinProblems = @()
$childBaseline = @()
$current = $null
$mutations = @()
$failure = $null
$result = $null
$resultWrite = [ordered]@{ ok = $false; error = '未写入' }
$fixtureRevisionAudit = $null
$generatedBefore = @()
$fixtureToCompile = $null
$generationFence = $null
$rootCreated = $false
$cleanup = [ordered]@{
    status = 'PENDING'; root = $null; root_planned = $null; deletedBytes = 0; afterBytes = $null
    checks = [ordered]@{}; child_gate = $null; baselineChildren = @(); currentChildren = @()
    reason = 'finally 未完成前的初值，不代表任何最终状态'
}

function Identity([string]$path) {
    try {
        $file = Get-Item -LiteralPath $path -ErrorAction Stop
        [ordered]@{ path = $path; full = $file.FullName; size = $file.Length; readable = $true
            sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
    } catch {
        [ordered]@{ path = $path; full = $null; size = -1; readable = $false; sha256 = 'unreadable' }
    }
}

function Get-TreeBytes([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return [ordered]@{ ok = $true; bytes = 0L; error = $null } }
    try {
        $sum = 0L
        foreach ($item in Get-ChildItem -LiteralPath $path -Recurse -File -Force -ErrorAction Stop) { $sum += $item.Length }
        [ordered]@{ ok = $true; bytes = $sum; error = $null }
    } catch {
        # A residue we cannot measure is UNKNOWN, never 0: "counted nothing" would read as "cleaned".
        [ordered]@{ ok = $false; bytes = $null; error = $_.Exception.Message }
    }
}

# ---- the runner's own janitor helpers (also exercised by -SafetyPath) ---------------------------
function Assert-NoReparseChain([string]$path) {
    $cursor = $path
    while ($cursor) {
        $item = Get-Item -LiteralPath $cursor -Force -ErrorAction Stop
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_CHAIN: $cursor" }
        $parent = Split-Path $cursor -Parent
        if (-not $parent -or $parent -eq $cursor) { break }
        $cursor = $parent
    }
}

function Assert-ScratchSelfIsPlainDirectory([string]$path) {
    $item = Get-Item -LiteralPath $path -Force -ErrorAction Stop
    if (-not $item.PSIsContainer) { throw "SCRATCH_SELF: not a directory: $path" }
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "SCRATCH_SELF: reparse point: $path" }
}

function Get-ReparseSubtree([string]$path) {
    @(Get-ChildItem -LiteralPath $path -Recurse -Force -ErrorAction Stop |
        Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint })
}

function Test-ScratchCreateGate([string]$path, [string]$base) {
    $problems = @()
    if (-not [IO.Path]::IsPathRooted($path)) { $problems += 'not-absolute' }
    if ((Split-Path $path -Parent) -cne $base) { $problems += 'not-a-direct-child' }
    if ((Split-Path $path -Leaf) -cnotmatch '^etgm-issue6-active-authority-[0-9a-f]{32}$') { $problems += 'unexpected-name' }
    if (Test-Path -LiteralPath $path) { $problems += 'already-exists' }
    try { Assert-NoReparseChain $base } catch { $problems += 'ancestor-reparse' }
    [ordered]@{ allowed = ($problems.Count -eq 0); problems = $problems }
}

# One process of this run's own child set, with the identity that decides whether the delete is safe.
# Every field is either read for real or recorded as missing/unreadable - never folded into a value
# that happens to compare equal (a missing command line is not "does not reference the root").
function Get-ProcessSnapshot([int]$parentPid, [string]$root) {
    $list = @()
    $records = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$parentPid" -ErrorAction Stop)
    foreach ($process in $records) {
        $problems = @()
        $childPid = $null
        $name = $null
        $creationUtc = $null
        $imagePath = $null
        $imageSha = $null
        $imageReadable = $false
        $commandLineReadable = $false
        $commandLine = $null
        $referencesRoot = $null
        try { $childPid = [int]$process.ProcessId } catch { $problems += 'pid-unreadable' }
        if (($childPid -isnot [int]) -or $childPid -le 0) { $problems += 'pid-invalid' }
        try { $name = [string]$process.Name } catch { $problems += 'name-unreadable' }
        try {
            if ($null -ne $process.CreationDate -and "$($process.CreationDate)".Length -gt 0) {
                $creationUtc = ([datetime]$process.CreationDate).ToUniversalTime().ToString('o')
                if ($creationUtc -notmatch '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}') { $problems += 'creation-invalid' }
            } else { $problems += 'creation-missing' }
        } catch { $problems += 'creation-unreadable' }
        try {
            if ($process.ExecutablePath -and "$($process.ExecutablePath)".Length -gt 0) {
                $imagePath = [string]$process.ExecutablePath
                $hash = (Get-FileHash -LiteralPath $imagePath -Algorithm SHA256 -ErrorAction Stop).Hash
                if ($hash -match '^[0-9A-Fa-f]{64}$') { $imageSha = $hash.ToUpperInvariant(); $imageReadable = $true }
                else { $problems += 'image-hash-invalid' }
            } else { $problems += 'image-path-missing' }
        } catch { $problems += 'image-unreadable' }
        try {
            if ($null -ne $process.CommandLine) {
                $commandLine = [string]$process.CommandLine
                $commandLineReadable = $true
                $referencesRoot = [bool]($commandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0)
            } else { $problems += 'commandline-missing' }
        } catch { $problems += 'commandline-unreadable' }
        $list += [ordered]@{
            pid = $childPid; name = $name; creationUtc = $creationUtc
            imagePath = $imagePath; imageReadable = $imageReadable; imageSha256 = $imageSha
            commandLineReadable = $commandLineReadable; commandLineLength = $(if ($null -eq $commandLine) { $null } else { $commandLine.Length })
            referencesRoot = $referencesRoot
            readable = ($problems.Count -eq 0); problems = $problems
        }
    }
    return @($list)
}

# Is this one record (a process entry, from either snapshot) fully known?  Every part has to be
# readable and of the right shape: a null, a missing key, a non-boolean flag or an unreadable
# creation/image/command line all count as unknown, and unknown is never safe.
function Test-ChildRecord([object]$record) {
    if ($null -eq $record) { return [ordered]@{ ok = $false; problems = @('record-null') } }
    $problems = @()
    if (-not (($record.pid -is [int]) -and $record.pid -gt 0)) { $problems += 'pid-not-a-positive-integer' }
    if (-not (($record.creationUtc -is [string]) -and ($record.creationUtc -match '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}'))) { $problems += 'creation-unreadable-or-missing' }
    if (-not (($record.imageReadable -is [bool]) -and $record.imageReadable)) { $problems += 'image-not-declared-readable' }
    if (-not (($record.imagePath -is [string]) -and $record.imagePath.Length -gt 0)) { $problems += 'image-path-missing' }
    if (-not (($record.imageSha256 -is [string]) -and $record.imageSha256 -match '^[0-9A-Fa-f]{64}$')) { $problems += 'image-hash-invalid' }
    if (-not (($record.commandLineReadable -is [bool]) -and $record.commandLineReadable)) { $problems += 'commandline-unreadable' }
    if (-not ($record.referencesRoot -is [bool])) { $problems += 'reference-flag-not-boolean' }
    if ($null -ne $record.readable -and -not (($record.readable -is [bool]) -and $record.readable)) { $problems += 'record-not-readable' }
    if ($null -ne $record.problems -and @($record.problems).Count -gt 0) { $problems += 'record-flags-problems' }
    [ordered]@{ ok = ($problems.Count -eq 0); problems = $problems }
}

# A child may count as this run's own known company only when its record is fully known and it is
# byte-identical (pid + creation time + image path + image hash) to a baseline record that is itself
# fully known and explicitly says it does not reference this run's root.  Everything else - a child
# that is new, changed, referencing the root, or unknown in any field - blocks.  No process name is
# ever exempted.
function Test-ChildGate([object[]]$Baseline, [object[]]$Current) {
    $byPid = @{}
    foreach ($entry in $Baseline) {
        if ($null -ne $entry -and $null -ne $entry.pid) { $byPid[[string]$entry.pid] = $entry }
    }
    $newOrChanged = @()
    $matched = @()
    $referencing = @()
    $unknown = @()
    foreach ($child in $Current) {
        $verdict = Test-ChildRecord $child
        if (-not $verdict.ok) { $unknown += $child; continue }
        if ($child.referencesRoot) { $referencing += $child; continue }
        $baselineEntry = $byPid[[string]$child.pid]
        $baselineVerdict = if ($null -ne $baselineEntry) { Test-ChildRecord $baselineEntry }
            else { [ordered]@{ ok = $false; problems = @('no-baseline-entry') } }
        $same = $false
        if ($baselineVerdict.ok -and -not $baselineEntry.referencesRoot) {
            $same = ($baselineEntry.creationUtc -ceq $child.creationUtc) -and
                ($baselineEntry.imagePath -ceq $child.imagePath) -and
                ($baselineEntry.imageSha256 -ceq $child.imageSha256)
        }
        if ($same) { $matched += $child } else { $newOrChanged += $child }
    }
    [ordered]@{
        allowed = ($newOrChanged.Count -eq 0 -and $referencing.Count -eq 0 -and $unknown.Count -eq 0)
        matchedBaseline = $matched; newOrChanged = $newOrChanged; referencingRoot = $referencing; unknown = $unknown
    }
}

# The single decision that turns the run's guarantees into an exit code: every failed guarantee is a
# non-zero run, and the safety path re-checks this table directly.
function Get-RunExitDisposition([bool]$hasFailure, [string]$cleanupStatus, [int]$unreadableCount,
    [bool]$fenceStable, [bool]$resultWritten, [bool]$safetyFailed) {
    $reasons = @()
    if ($hasFailure) { $reasons += 'failure' }
    if ($cleanupStatus -ne 'CLEANED') { $reasons += ('cleanup-' + $cleanupStatus) }
    if ($unreadableCount -gt 0) { $reasons += 'input-identity-unreadable' }
    if (-not $fenceStable) { $reasons += 'source-drift' }
    if (-not $resultWritten) { $reasons += 'result-unwritten' }
    if ($safetyFailed) { $reasons += 'safety-path-failed' }
    [ordered]@{ exit = $(if ($reasons.Count -eq 0) { 0 } else { 1 }); reasons = $reasons }
}

# A result file is written once and never overwritten: CreateNew + its own handle, flushed to disk.
function Write-NewTextFile([string]$path, [object]$content) {
    $text = if ($content -is [string]) { $content } else { (@($content) -join [Environment]::NewLine) }
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes($text)
    $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
}

# This run's result directory: always a fresh identity, never an existing one.  If the preferred path
# is already taken (a name collision, or a deliberate -ExplicitPath control) the run does NOT touch it:
# it refuses, records the refusal, and writes its evidence into a new fallback identity instead.
function New-RunResultDirectory([string]$base, [string]$label, [string]$stamp, [string]$ExplicitPath = '') {
    $planned = if ($ExplicitPath) { $ExplicitPath }
        else { Join-Path $base ("active-authority-$label-$stamp-" + [guid]::NewGuid().ToString('N').Substring(0, 8)) }
    $refused = $false
    if (Test-Path -LiteralPath $planned) {
        $refused = $true
    } else {
        try { New-Item -ItemType Directory -Path $planned -ErrorAction Stop | Out-Null }
        catch { $refused = $true }
    }
    if (-not $refused) {
        return [ordered]@{ planned = $planned; dir = $planned; owned = $true; refused = $false
            refusedPath = $null; fallback = $false }
    }
    $fallback = Join-Path $base ("active-authority-refused-$label-$stamp-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $created = $false
    for ($attempt = 0; $attempt -lt 5 -and -not $created; $attempt++) {
        try { New-Item -ItemType Directory -Path $fallback -ErrorAction Stop | Out-Null; $created = $true }
        catch {
            $fallback = Join-Path $base ("active-authority-refused-$label-$stamp-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
        }
    }
    if (-not $created) { throw "OUTPUT_REUSE: could not create a fallback result directory under $base" }
    [ordered]@{ planned = $planned; dir = $fallback; owned = $true; refused = $true
        refusedPath = $planned; fallback = $true }
}

$label = if ($Label) { $Label } elseif ($ExpectRed) { 'prefix-red' } elseif ($SafetyPath) { 'safety-path' } else { 'current' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$localRoot = if ($ResultBaseOverride) { $ResultBaseOverride } else { Join-Path $project 'local/issue6-active-authority-20261013' }
$out = $null
$outInfo = $null
$outRefusal = $null
$emergencyDir = $false

# The run's exclusive root: one GUID direct child of %TEMP%, decided (and printed) before it exists.
$tempBase = [IO.Path]::GetTempPath().TrimEnd('\')
$rootName = 'etgm-issue6-active-authority-' + [guid]::NewGuid().ToString('N')
$scratch = Join-Path $tempBase $rootName
$cleanup.root = $scratch
$cleanup.root_planned = Join-Path $tempBase $rootName

$inputPaths = @($product, $modSource, $combatSource, $identitySource, $protocolSource, $fixture,
    (Join-Path $sourceRoot 'EtgMultiplayerFriendshipCookie.cs'),
    $PSCommandPath, $extractor, $pwshHost, $compiler, $systemDll, $coreDll) + $roslynDlls

try {
    # The result directory is this run's own new identity.  A refused path is never entered, never
    # created and never written to - the evidence goes to the fallback instead, and the run is non-zero.
    $outInfo = New-RunResultDirectory -base $localRoot -label $label -stamp $stamp -ExplicitPath $ResultPathOverride
    $out = $outInfo.dir
    if ($outInfo.refused) {
        $outRefusal = [ordered]@{
            planned = $outInfo.planned; refused = $outInfo.refusedPath; fallback = $outInfo.dir
            reason = 'the preferred result directory already existed; it was not entered or written to'
        }
        throw ("OUTPUT_REUSE: this run's result directory already exists: " + $outInfo.refusedPath)
    }

    # Every input identity is captured once, here, and reused by the report - the finally block must
    # never have to read a file to describe what ran.
    $identityBefore = @($inputPaths | ForEach-Object { Identity $_ })
    $unreadableInputs = @($identityBefore | Where-Object { -not $_.readable } | ForEach-Object { $_.path })
    $extractIdentity = Identity $extractor
    Write-NewTextFile (Join-Path $out 'input-sha256.before.json') ($identityBefore | ConvertTo-Json -Depth 6)

    # The known company: nothing of ours exists yet, so this is the honest baseline for the janitor.
    $childBaseline = Get-ProcessSnapshot -parentPid $PID -root $scratch
    Write-NewTextFile (Join-Path $out 'child-baseline.json') ($childBaseline | ConvertTo-Json -Depth 6)

    $createGate = Test-ScratchCreateGate -path $scratch -base $tempBase
    if (-not $createGate.allowed) {
        throw ('SCRATCH_CREATE_GATE: ' + ($createGate.problems -join ', '))
    }
    Write-Host ("[root] planned={0} (direct child of {1}; created only after this line)" -f $scratch, $tempBase)

    if ($SafetyPath) {
        # ---- safety path: no build, no compiler, no extraction - just the janitor's own gates -----
        # Every control carries the real observation it was decided from; `ok` is what the run checks.
        $payload = Join-Path $scratch 'payload'
        New-Item -ItemType Directory -Path $scratch | Out-Null
        $rootCreated = $true
        New-Item -ItemType Directory -Path $payload | Out-Null
        Set-Content -LiteralPath (Join-Path $payload 'keep.txt') -Value 'payload' -Encoding utf8

        $controls += [ordered]@{ name = 'scratch-precreate-gate-allows-a-fresh-root'; ok = [bool]$createGate.allowed
            expected = 'no problems'; actual = ('problems=' + (@($createGate.problems) -join ','))
            detail = 'planned path absent, direct child of %TEMP%, ancestors free of reparse points' }

        $reuse = Test-ScratchCreateGate -path $scratch -base $tempBase
        $controls += [ordered]@{ name = 'scratch-reuse-gate-refuses-an-existing-root'
            ok = [bool]($reuse.problems -contains 'already-exists')
            expected = 'already-exists'; actual = ('problems=' + (@($reuse.problems) -join ','))
            detail = 'the same path now exists; the gate must refuse it instead of overwriting' }

        $linkInside = Join-Path $scratch 'subtree-link'
        $linkAsRoot = Join-Path $scratch 'root-link'
        cmd /c "mklink /J `"$linkInside`" `"$payload`"" | Out-Null
        cmd /c "mklink /J `"$linkAsRoot`" `"$payload`"" | Out-Null
        $selfRejected = 'not-rejected'
        try { Assert-ScratchSelfIsPlainDirectory $linkAsRoot } catch { $selfRejected = $_.Exception.Message }
        $controls += [ordered]@{ name = 'scratch-self-gate-refuses-a-real-junction-as-root'
            ok = [bool]($selfRejected -like 'SCRATCH_SELF*')
            expected = 'SCRATCH_SELF: reparse point'; actual = $selfRejected
            detail = "real junction created with mklink /J at $linkAsRoot" }

        $subtreeLinks = Get-ReparseSubtree $scratch
        $controls += [ordered]@{ name = 'scratch-subtree-scan-finds-real-junctions-inside'
            ok = [bool]($subtreeLinks.Count -eq 2)
            expected = '2 reparse points'; actual = "$($subtreeLinks.Count) reparse point(s)"
            detail = (@($subtreeLinks | ForEach-Object { $_.FullName }) -join '; ') }

        cmd /c "rmdir `"$linkInside`"" | Out-Null
        cmd /c "rmdir `"$linkAsRoot`"" | Out-Null
        $afterLinks = @(Get-ReparseSubtree $scratch)
        $payloadKept = Test-Path -LiteralPath (Join-Path $payload 'keep.txt')
        $controls += [ordered]@{ name = 'junction-removal-keeps-the-target-and-clears-the-scan'
            ok = [bool]($afterLinks.Count -eq 0 -and $payloadKept)
            expected = '0 links, target intact'; actual = "$($afterLinks.Count) link(s), target-intact=$payloadKept"
            detail = 'removing a junction must not delete what it pointed at' }

        # A real process of ours, born after the baseline snapshot: identity must catch it.
        $sleeper = Start-Process -FilePath $pwshHost -ArgumentList @('-NoProfile', '-Command', 'Start-Sleep -Seconds 45') -PassThru
        $sleeperSeen = $false
        for ($i = 0; $i -lt 40 -and -not $sleeperSeen; $i++) {
            Start-Sleep -Milliseconds 100
            $sleeperSeen = @((Get-ProcessSnapshot -parentPid $PID -root $scratch) | Where-Object { $_.pid -eq $sleeper.Id }).Count -eq 1
        }
        $withChild = Get-ProcessSnapshot -parentPid $PID -root $scratch
        $gateWithChild = Test-ChildGate -Baseline $childBaseline -Current $withChild
        $blockedEntry = @($gateWithChild.newOrChanged | Where-Object { $_.pid -eq $sleeper.Id })
        $controls += [ordered]@{ name = 'child-gate-blocks-a-real-new-child-by-identity'
            ok = [bool]($sleeperSeen -and -not $gateWithChild.allowed -and $blockedEntry.Count -eq 1)
            expected = 'blocked, new-or-changed lists its pid'; actual = "seen=$sleeperSeen blocked=$(-not $gateWithChild.allowed) listed=$($blockedEntry.Count -eq 1)"
            detail = "spawned pid=$($sleeper.Id) after the baseline; matched by pid+creation+image hash, no name rule" }
        if (-not $sleeper.HasExited) { $sleeper.Kill(); $sleeper.WaitForExit(5000) | Out-Null }
        $gateAfterKill = $false
        for ($i = 0; $i -lt 40 -and -not $gateAfterKill; $i++) {
            Start-Sleep -Milliseconds 100
            $gateAfterKill = (Test-ChildGate -Baseline $childBaseline -Current (Get-ProcessSnapshot -parentPid $PID -root $scratch)).allowed
        }
        $controls += [ordered]@{ name = 'child-gate-allows-again-once-the-extra-child-ended'
            ok = [bool]$gateAfterKill; expected = 'allowed'; actual = "allowed=$gateAfterKill"
            detail = 'the spawned child was killed and the snapshot re-taken' }

        # A real child of ours whose command line names this run's root: the janitor must see it.
        $referencing = Start-Process -FilePath $pwshHost -ArgumentList @('-NoProfile', '-Command', "Start-Sleep -Seconds 45; # $scratch") -PassThru
        $refSeen = $false
        for ($i = 0; $i -lt 40 -and -not $refSeen; $i++) {
            Start-Sleep -Milliseconds 100
            $refSeen = @((Get-ProcessSnapshot -parentPid $PID -root $scratch) | Where-Object { $_.referencesRoot -and $_.pid -eq $referencing.Id }).Count -eq 1
        }
        $gateReferenced = Test-ChildGate -Baseline $childBaseline -Current (Get-ProcessSnapshot -parentPid $PID -root $scratch)
        $controls += [ordered]@{ name = 'child-gate-blocks-a-real-child-that-references-the-root'
            ok = [bool]($refSeen -and -not $gateReferenced.allowed -and @($gateReferenced.referencingRoot).Count -ge 1)
            expected = 'blocked, referencing lists it'; actual = "seen=$refSeen blocked=$(-not $gateReferenced.allowed) referencing=$(@($gateReferenced.referencingRoot).Count)"
            detail = "child pid=$($referencing.Id) carries the root path in its command line" }
        if (-not $referencing.HasExited) { $referencing.Kill(); $referencing.WaitForExit(5000) | Out-Null }

        # A changed identity for a known pid must not pass: record-level control on a copy of the
        # snapshot taken with our child in it (no file is touched), which is what a recycled pid or a
        # replaced binary looks like to the gate.
        $tampered = @($withChild | ForEach-Object {
            if ($_.pid -eq $sleeper.Id) {
                $clone = [ordered]@{}
                foreach ($key in $_.Keys) { $clone[$key] = $_.$key }
                $clone.creationUtc = 'tampered'
                $clone
            } else { $_ }
        })
        $tamperGate = Test-ChildGate -Baseline $tampered -Current $withChild
        $controls += [ordered]@{ name = 'child-gate-blocks-a-changed-identity-for-a-known-pid'
            ok = [bool]($sleeperSeen -and -not $tamperGate.allowed -and
                @($tamperGate.newOrChanged | Where-Object { $_.pid -eq $sleeper.Id }).Count -eq 1)
            expected = 'blocked on that pid'
            actual = "blocked=$(-not $tamperGate.allowed) listed=$(@($tamperGate.newOrChanged | Where-Object { $_.pid -eq $sleeper.Id }).Count)"
            detail = 'the snapshot copy carries a different creation time for a pid that was known' }

        $gateFinal = $false
        for ($i = 0; $i -lt 40 -and -not $gateFinal; $i++) {
            Start-Sleep -Milliseconds 100
            $gateFinal = (Test-ChildGate -Baseline $childBaseline -Current (Get-ProcessSnapshot -parentPid $PID -root $scratch)).allowed
        }
        $controls += [ordered]@{ name = 'child-gate-allows-again-after-both-children-ended'
            ok = [bool]$gateFinal; expected = 'allowed'; actual = "allowed=$gateFinal"
            detail = 'both spawned children ended and the snapshot was re-taken' }

        # ---- record-level controls for "unknown is not safe" --------------------------------------
        # These build the exact shapes the reviewer's pure-memory probe fed to Test-ChildGate; each one
        # that cannot be read for real must block, and only the fully readable explicit non-consumer
        # may pass.
        $goodIdentity = [ordered]@{ pid = 4242; name = 'pwsh'; creationUtc = '2026-10-12T12:00:00.0000000Z'
            imagePath = 'C:\fake\pwsh.exe'; imageReadable = $true; imageSha256 = ('A' * 64)
            commandLineReadable = $true; commandLine = 'pwsh -NoProfile'; referencesRoot = $false
            readable = $true; problems = @() }
        $gatePositive = Test-ChildGate -Baseline @($goodIdentity) -Current @($goodIdentity)
        $controls += [ordered]@{ name = 'unknown-gate-allows-readable-explicit-non-consumer'
            ok = [bool]($gatePositive.allowed -and $gatePositive.matchedBaseline.Count -eq 1)
            expected = 'allowed, matched=1'; actual = "allowed=$($gatePositive.allowed) matched=$($gatePositive.matchedBaseline.Count) unknown=$($gatePositive.unknown.Count)"
            detail = 'four-way identical identity, command line readable, referencesRoot explicitly false' }

        $unreadable = [ordered]@{ pid = 4242; name = 'conhost'; creationUtc = $null; imagePath = $null
            imageReadable = $false; imageSha256 = $null; commandLineReadable = $false; commandLine = $null
            referencesRoot = $null; readable = $false
            problems = @('creation-missing', 'image-path-missing', 'commandline-missing') }
        $gateUnreadable = Test-ChildGate -Baseline @($unreadable) -Current @($unreadable)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-unreadable-identity'
            ok = [bool](-not $gateUnreadable.allowed -and $gateUnreadable.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateUnreadable.allowed) unknown=$($gateUnreadable.unknown.Count)"
            detail = 'reviewer counterexample 1: same pid but creation/image/hash unreadable and command line unreadable' }

        $cliUnreadable = [ordered]@{ pid = 4242; name = 'pwsh'; creationUtc = '2026-10-12T12:00:00.0000000Z'
            imagePath = 'C:\fake\pwsh.exe'; imageReadable = $true; imageSha256 = ('A' * 64)
            commandLineReadable = $false; commandLine = $null; referencesRoot = $null; readable = $false
            problems = @('commandline-missing') }
        $gateCli = Test-ChildGate -Baseline @($cliUnreadable) -Current @($cliUnreadable)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-unreadable-commandline'
            ok = [bool](-not $gateCli.allowed -and $gateCli.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateCli.allowed) unknown=$($gateCli.unknown.Count)"
            detail = 'reviewer counterexample 2: readable identity but the command line was never read' }

        $missingFields = [ordered]@{ pid = 4242 }
        $gateMissing = Test-ChildGate -Baseline @($missingFields) -Current @($missingFields)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-missing-fields'
            ok = [bool](-not $gateMissing.allowed -and $gateMissing.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateMissing.allowed) unknown=$($gateMissing.unknown.Count)"
            detail = 'entry carries only pid: no readable flag, no creation, no image, no reference flag' }

        $nullFields = [ordered]@{ pid = 4242; name = 'pwsh'; creationUtc = $null; imagePath = $null
            imageReadable = $false; imageSha256 = $null; commandLineReadable = $true; commandLine = 'pwsh'
            referencesRoot = $null; readable = $true; problems = @() }
        $gateNull = Test-ChildGate -Baseline @($nullFields) -Current @($nullFields)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-null-reference-flag'
            ok = [bool](-not $gateNull.allowed -and $gateNull.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateNull.allowed) unknown=$($gateNull.unknown.Count)"
            detail = 'referencesRoot is null, i.e. unknown, even though readable is claimed true' }

        $nonBoolean = [ordered]@{ pid = 4242; name = 'pwsh'; creationUtc = '2026-10-12T12:00:00.0000000Z'
            imagePath = 'C:\fake\pwsh.exe'; imageReadable = $true; imageSha256 = ('A' * 64)
            commandLineReadable = $true; commandLine = 'pwsh'; referencesRoot = 'false'; readable = $true; problems = @() }
        $gateNonBool = Test-ChildGate -Baseline @($nonBoolean) -Current @($nonBoolean)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-non-boolean-reference-flag'
            ok = [bool](-not $gateNonBool.allowed -and $gateNonBool.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateNonBool.allowed) unknown=$($gateNonBool.unknown.Count)"
            detail = 'referencesRoot is the string "false", not a boolean' }

        $unreadableBaseline = [ordered]@{}
        foreach ($key in $goodIdentity.Keys) { $unreadableBaseline[$key] = $goodIdentity[$key] }
        $unreadableBaseline.readable = $false
        $unreadableBaseline.problems = @('commandline-missing')
        $gateBadBaseline = Test-ChildGate -Baseline @($unreadableBaseline) -Current @($goodIdentity)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-an-unreadable-baseline-authorizer'
            ok = [bool](-not $gateBadBaseline.allowed -and $gateBadBaseline.newOrChanged.Count -eq 1)
            expected = 'blocked, newOrChanged=1'; actual = "allowed=$($gateBadBaseline.allowed) newOrChanged=$($gateBadBaseline.newOrChanged.Count)"
            detail = 'the current child is readable, but the baseline entry that would authorize it is not' }

        # The exit policy itself: every failed guarantee is a non-zero run.
        $dispositionCases = @(
            @{ name = 'exit-policy-clean-is-zero'; failure = $false; cleanup = 'CLEANED'; unreadable = 0; fence = $true; written = $true; safety = $false; want = 0; reason = '' },
            @{ name = 'exit-policy-failure-is-nonzero'; failure = $true; cleanup = 'CLEANED'; unreadable = 0; fence = $true; written = $true; safety = $false; want = 1; reason = 'failure' },
            @{ name = 'exit-policy-blocked-cleanup-is-nonzero'; failure = $false; cleanup = 'BLOCKED'; unreadable = 0; fence = $true; written = $true; safety = $false; want = 1; reason = 'cleanup-BLOCKED' },
            @{ name = 'exit-policy-not-created-cleanup-is-nonzero'; failure = $false; cleanup = 'NOT_CREATED'; unreadable = 0; fence = $true; written = $true; safety = $false; want = 1; reason = 'cleanup-NOT_CREATED' },
            @{ name = 'exit-policy-unreadable-input-is-nonzero'; failure = $false; cleanup = 'CLEANED'; unreadable = 1; fence = $true; written = $true; safety = $false; want = 1; reason = 'input-identity-unreadable' },
            @{ name = 'exit-policy-drift-is-nonzero'; failure = $false; cleanup = 'CLEANED'; unreadable = 0; fence = $false; written = $true; safety = $false; want = 1; reason = 'source-drift' },
            @{ name = 'exit-policy-unwritten-result-is-nonzero'; failure = $false; cleanup = 'CLEANED'; unreadable = 0; fence = $true; written = $false; safety = $false; want = 1; reason = 'result-unwritten' },
            @{ name = 'exit-policy-safety-failure-is-nonzero'; failure = $false; cleanup = 'CLEANED'; unreadable = 0; fence = $true; written = $true; safety = $true; want = 1; reason = 'safety-path-failed' }
        )
        foreach ($case in $dispositionCases) {
            $decision = Get-RunExitDisposition -hasFailure $case.failure -cleanupStatus $case.cleanup `
                -unreadableCount $case.unreadable -fenceStable $case.fence -resultWritten $case.written -safetyFailed $case.safety
            $ok = ($decision.exit -eq $case.want) -and (($case.reason -eq '') -or ($decision.reasons -contains $case.reason))
            $controls += [ordered]@{ name = $case.name; ok = [bool]$ok
                expected = "exit=$($case.want) reason=$($case.reason)"
                actual = "exit=$($decision.exit) reasons=$($decision.reasons -join '+')"
                detail = 'the same decision function the runner exits with' }
        }

        # ---- result-directory contract: a refused path is never entered, and every file is new -----
        $writeProbe = Join-Path $scratch 'result-contract'
        New-Item -ItemType Directory -Path $writeProbe | Out-Null
        $probeFile = Join-Path $writeProbe 'sentinel.json'
        Write-NewTextFile $probeFile '{"sentinel":"first"}'
        $sentinelHash = (Get-FileHash -LiteralPath $probeFile -Algorithm SHA256).Hash
        $secondWriteRejected = $false
        try { Write-NewTextFile $probeFile '{"sentinel":"second"}' } catch { $secondWriteRejected = $true }
        $sentinelAfter = (Get-FileHash -LiteralPath $probeFile -Algorithm SHA256).Hash
        $controls += [ordered]@{ name = 'result-writes-are-createnew-and-never-overwrite'
            ok = [bool]($secondWriteRejected -and $sentinelAfter -ceq $sentinelHash)
            expected = 'second write refused, sentinel unchanged'
            actual = "refused=$secondWriteRejected unchanged=$($sentinelAfter -ceq $sentinelHash)"
            detail = 'CreateNew + exclusive handle: a repeat write to the same path must throw and change nothing' }

        $taken = Join-Path $scratch 'taken-run'
        New-Item -ItemType Directory -Path $taken | Out-Null
        Write-NewTextFile (Join-Path $taken 'result.json') '{"sentinel":"taken"}'
        $takenHashBefore = (Get-FileHash -LiteralPath (Join-Path $taken 'result.json') -Algorithm SHA256).Hash
        $takenTreeBefore = Get-TreeBytes $taken
        $takenFilesBefore = @(Get-ChildItem -LiteralPath $taken -Recurse -File -Force).Count
        $decision = New-RunResultDirectory -base $scratch -label 'control' -stamp '00000000-000000-000' -ExplicitPath $taken
        Write-NewTextFile (Join-Path $decision.dir 'result.json') '{"outcome":"refused-fallback"}'
        $takenHashAfter = (Get-FileHash -LiteralPath (Join-Path $taken 'result.json') -Algorithm SHA256).Hash
        $takenTreeAfter = Get-TreeBytes $taken
        $takenFilesAfter = @(Get-ChildItem -LiteralPath $taken -Recurse -File -Force).Count
        $controls += [ordered]@{ name = 'result-refusal-does-not-write-into-the-taken-root'
            ok = [bool]($decision.refused -and $takenHashAfter -ceq $takenHashBefore -and
                $takenTreeAfter.bytes -eq $takenTreeBefore.bytes -and $takenFilesAfter -eq $takenFilesBefore)
            expected = 'refused, taken root byte-identical'
            actual = "refused=$($decision.refused) hashSame=$($takenHashAfter -ceq $takenHashBefore) files=$takenFilesBefore->$takenFilesAfter bytes=$($takenTreeBefore.bytes)->$($takenTreeAfter.bytes)"
            detail = 'the refusal writes zero bytes into the existing root and its sentinel keeps its hash' }
        $controls += [ordered]@{ name = 'result-refusal-falls-back-to-a-new-identity'
            ok = [bool]($decision.refused -and $decision.dir -cne $taken -and
                $decision.dir.StartsWith($scratch, [StringComparison]::OrdinalIgnoreCase) -and
                (Test-Path -LiteralPath (Join-Path $decision.dir 'result.json')))
            expected = 'new fallback directory with its own result'
            actual = "newIdentity=$($decision.dir -cne $taken) resultWritten=$(Test-Path -LiteralPath (Join-Path $decision.dir 'result.json'))"
            detail = 'the evidence goes to a brand new GUID identity, never to the refused path' }
        $refusalIsNonZero = Get-RunExitDisposition -hasFailure $true -cleanupStatus 'CLEANED' -unreadableCount 0 `
            -fenceStable $true -resultWritten $true -safetyFailed $false
        $controls += [ordered]@{ name = 'result-refusal-is-a-failed-run'
            ok = [bool]($refusalIsNonZero.exit -eq 1 -and ($refusalIsNonZero.reasons -contains 'failure'))
            expected = 'exit=1 reason=failure'; actual = "exit=$($refusalIsNonZero.exit) reasons=$($refusalIsNonZero.reasons -join '+')"
            detail = 'OUTPUT_REUSE raises a failure, and a failure is never a passing run' }
        if (-not $ResultPathOverride) {
            $controls += [ordered]@{ name = 'result-normal-run-gets-a-fresh-owned-directory'
                ok = [bool](-not $outInfo.refused -and $outInfo.owned -and $outInfo.dir -ceq $outInfo.planned -and
                    $outInfo.dir.StartsWith($localRoot, [StringComparison]::OrdinalIgnoreCase))
                expected = 'owned, planned=dir'; actual = "refused=$($outInfo.refused) owned=$($outInfo.owned) same=$($outInfo.dir -ceq $outInfo.planned)"
                detail = 'the ordinary path is a new GUID-suffixed directory under the issue evidence root' }

            # End to end, through a real child run: a run whose preferred result path is taken must
            # refuse it, leave that path byte-identical, and put its own evidence under a new identity.
            $subTaken = Join-Path $scratch 'subrun-taken'
            New-Item -ItemType Directory -Path $subTaken -ErrorAction Stop | Out-Null
            $subSentinel = Join-Path $subTaken 'result.json'
            Write-NewTextFile $subSentinel '{"sentinel":"subrun"}'
            $subHashBefore = (Get-FileHash -LiteralPath $subSentinel -Algorithm SHA256).Hash
            $subTreeBefore = Get-TreeBytes $subTaken
            $subFilesBefore = @(Get-ChildItem -LiteralPath $subTaken -Recurse -File -Force).Count
            $subBase = Join-Path $scratch 'subrun-base'
            New-Item -ItemType Directory -Path $subBase -ErrorAction Stop | Out-Null
            $subOutput = (& $pwshHost -NoProfile -File $PSCommandPath -NoMutation `
                -ResultPathOverride $subTaken -ResultBaseOverride $subBase 2>&1 | Out-String)
            $subExit = $LASTEXITCODE
            $subHashAfter = (Get-FileHash -LiteralPath $subSentinel -Algorithm SHA256).Hash
            $subTreeAfter = Get-TreeBytes $subTaken
            $subFilesAfter = @(Get-ChildItem -LiteralPath $subTaken -Recurse -File -Force).Count
            $subResultFile = @(Get-ChildItem -LiteralPath $subBase -Recurse -File -Filter 'result.json' -Force) | Select-Object -First 1
            $subResult = $null
            if ($null -ne $subResultFile) { $subResult = Get-Content -LiteralPath $subResultFile.FullName -Raw | ConvertFrom-Json }
            $subRefusalMatches = $false
            $subFallbackHasResult = $false
            $subExitPolicy = -1
            if ($null -ne $subResult) {
                $subRefusalMatches = ($subResult.output.refused.planned -ceq $subTaken) -and ($subResult.output.refused.refused -ceq $subTaken)
                $subFallbackHasResult = Test-Path -LiteralPath (Join-Path $subResult.output.dir 'result.json')
                $subExitPolicy = [int]$subResult.exitPolicy.exit
            }
            $controls += [ordered]@{ name = 'result-refusal-end-to-end-keeps-the-taken-root-untouched'
                ok = [bool]($subExit -ne 0 -and $subHashAfter -ceq $subHashBefore -and
                    $subTreeAfter.bytes -eq $subTreeBefore.bytes -and $subFilesAfter -eq $subFilesBefore -and
                    $subRefusalMatches -and $subFallbackHasResult -and $subExitPolicy -eq 1)
                expected = 'child exit!=0, taken root byte-identical, refusal recorded, fallback written, exit policy 1'
                actual = "childExit=$subExit hashSame=$($subHashAfter -ceq $subHashBefore) files=$subFilesBefore->$subFilesAfter bytes=$($subTreeBefore.bytes)->$($subTreeAfter.bytes) refusalRecorded=$subRefusalMatches fallbackResult=$subFallbackHasResult exitPolicy=$subExitPolicy"
                detail = ('real child run with -ResultPathOverride; its tail was: ' + ($subOutput.Trim() -split "`n" | Select-Object -Last 1)) }
        }

        $failedControls = @($controls | Where-Object { -not $_.ok })
        if ($failedControls.Count -gt 0) {
            throw ('SAFETY_PATH: ' + (($failedControls | ForEach-Object { $_.name + ' expected=' + $_.expected + ' actual=' + $_.actual }) -join ' | '))
        }
        Write-Host ('[safety] {0} controls behaved as required' -f $controls.Count)
    } else {
        New-Item -ItemType Directory -Path $scratch | Out-Null
        $rootCreated = $true
        $buildRoot = Join-Path $scratch 'build'
        New-Item -ItemType Directory -Path $buildRoot | Out-Null

        # ---- extract the real product members -------------------------------------------------
        $members = Join-Path $buildRoot 'active-item.ProductMembers.cs'
        $extract = & $extractor -Source $sourceRoot -Out $members -Usings @() -Members @{
            'EtgMultiplayerActiveEffects.cs' = @(
                'MsgActiveItemUse', 'MsgActiveItemUsed', 'ActiveItemUseDatagramSize', 'ActiveItemProfileOffset',
                'ActiveItemRequestFlagsOffset', 'ActiveProfileStrike', 'ActiveProfileHeal',
                'ActiveProfileEscape', 'ActiveProfileSummon', 'ActiveProfileRoomObject',
                'ActiveProfileEscapeRope', 'ActiveItemResultRejected', 'ActiveItemResultExecuted',
                'ActiveItemReasonNone', 'ActiveItemHealKeyCapacity', 'ActiveItemMaxAttempts',
                'ActiveItemRetryInterval', 'ActiveItemGiveUpSeconds',
                'activeItemPending', 'activeItemUseSent', 'activeItemUseInvalid', 'activeItemUseAbandoned',
                'activeItemUseLast', 'activeItemUseLastAccepted', 'activeItemHealAppliedKeys',
                'activeItemHealApplied', 'activeItemHealAmountLast', 'activeItemSummonAnnounced',
                'activeItemRoomObjectAnnounced',
                'lastActiveItemRequestPacket', 'lastActiveItemRequestByProfile',
                'PendingActiveItemRequest', 'HandleActiveItemUse', 'HandleActiveItemUsed', 'SendActiveItemUsed',
                'SendActiveItemRequest', 'BuildActiveItemRequest', 'TickActiveItemRequests',
                'ApplyHealOnThisProcess', 'MarkActiveItemHealApplied', 'ActiveItemHealKey',
                # The answer record: the outcome of an activation, keyed by the connection incarnation.
                # Only the first name of each multi-variable declaration is listed - the extractor takes
                # the whole declaration node, and listing a second name of the same line would emit the
                # line twice and fail with CS0102 (measured in C4).
                'activeItemEscapeAccepted', 'activeItemEscapeAuthorityRoom', 'activeItemEscapeDestination',
                'activeItemWatermarks', 'activeItemNextAllowed',
                'activeItemUseReplays', 'activeItemUseUnknown',
                'activeItemUseLastReplay', 'activeItemUseLastUnknown',
                'ActiveItemAnswerCapacityPerSlot', 'activeItemAnswers', 'activeItemAnswerOrder',
                'activeItemAnswerIncarnation', 'ActiveItemAnswer', 'ActiveItemAnswerTable',
                'RememberActiveItemAnswer', 'AnswerActiveItemUse', 'BuildActiveItemUsedPacket',
                'RejectActiveItemUse',
                # The authority's preflight state the real handler resolves before it accepts a use: the
                # escape destination is picked once (the pick consumes randomness), and the profile-8/9/10
                # sites are resolved from the authority's own world.  The world halves themselves stay
                # fixture stand-ins (recorded as a boundary in the result).
                'pendingEscapeFrom', 'pendingEscapeTo', 'pendingSummonPrefab', 'pendingSummonRoom',
                'activeItemSummonAccepted', 'pendingRoomObjectCell', 'activeItemRopeAccepted',
                'pendingRopeFrom', 'pendingRopeTo', 'PickEscapeDestination', 'RoomName',
                'ActiveItemReasonRange', 'ActiveItemReasonAbsentUser', 'ActiveItemReasonBusy',
                'ActiveItemReasonProfile', 'ActiveItemMinInterval', 'ActiveItemRateKey', 'activeItemRopeRule',
                # R11 result contract: the two non-outcome answers, the receipt subtype, the generation
                # counter, and the admission / re-send / receipt members.
                'ActiveItemReasonDeferred', 'ActiveItemReasonIndeterminate', 'ActiveItemRequestFlagsReceipt',
                'ActiveItemAnswerResendInterval', 'activeItemUseDeferred', 'activeItemUseConflicts',
                'activeItemUseDeferredAnswers',
                'activeItemAnswerGeneration', 'EnsureActiveItemAnswerRoom',
                'ResendUnconfirmedActiveItemAnswers', 'AnswerActiveItemDeferred',
                'AnswerActiveItemIndeterminate', 'SendActiveItemReceipt',
                # C11 delivery/confirmation contract: a recorded outcome is delivered per consumer, its
                # confirmation is verified against the record and only releases it when every consumer
                # that still exists has confirmed, and the initiator keeps its own receipts so a lost one
                # can be repeated without applying anything twice.
                'HandleActiveItemAnswerConfirmation', 'SendActiveItemAnswerToConsumers',
                'IsActiveItemAnswerSettled', 'TryPeerBySlot', 'ActiveItemAckCapacityPerSlot',
                'activeItemAckPackets', 'activeItemAckOrder', 'ActiveItemAckLookup',
                'RememberActiveItemAck', 'SendActiveItemConsumerReceipt', 'activeItemAnswerWouldBlock',
                'activeItemAnswerReacks',
                # C13: the shared half of a profile (heal and the strike's local presentation), the real
                # roster the retirement rule reads, and the counters that prove stale-identity deliveries
                # and failed local applications are recorded rather than silently confirmed.
                'ActiveProfileHasSharedHalf', 'ParticipantStillHoldsSlot', 'activeItemAnswerStaleIdentity',
                # C14: the three local application halves are run *for real* (no constant stand-in), and
                # so is the authority's own execution entry point - the fixture only stands in for the
                # native actions they call (TeleportToPoint, the cover spawn, the world halves).  Only the
                # first name of each declaration line is listed: the extractor takes the whole node.
                'ApplyEscapeOnThisProcess', 'ApplyEscapeRopeOnThisProcess', 'ExecuteAuthoritativeActiveProfile',
                'activeItemEscapeAppliedRoom', 'activeItemEscapeAppliedKeys',
                'activeItemRopeAppliedKeys', 'activeItemRopeAppliedRoom', 'activeItemRopeDestination',
                'activeItemRopeAuthorityRoom',
                'activeItemRoomObjectSlot', 'activeItemRoomObjectAt', 'activeItemRoomObjectFacts',
                # The real execution entry point touches every profile's own bookkeeping, so the state it
                # reads is extracted too (one name per declaration line again).
                'ActiveProfileGoopCircle', 'ActiveProfileGoopLine', 'ActiveProfileRadialControl',
                'ActiveProfileShield', 'ActiveProfileCorpseBlast',
                'activeItemGoopCircleAccepted', 'activeItemRadialControlAccepted', 'activeItemShieldAccepted',
                'activeItemCorpseBlastAccepted', 'activeItemShieldUntil',
                'activeItemSummonGuid', 'activeItemSummonAt', 'activeItemSummonSlot',
                'activeItemSummonLifetime', 'summonedEntities',
                # C14: one place reports a spent activation that applied nothing, and the authority's own
                # execution entry point tells the caller whether any effect ran at all (`out bool applied`).
                'ReportActiveItemUnknown')
            'EtgMultiplayerFriendshipCookie.cs' = @('ActiveProfileRevive')
            'EtgMultiplayerMod.cs' = @('Magic')
            'EtgMultiplayerCombat.cs' = @('IsFinite')
        }
        $extractIdentity = Identity $members
        if (-not $extractIdentity.readable) { throw "EXTRACTION: the member tree was not written: $members" }
        $roslynUsed = @([AppDomain]::CurrentDomain.GetAssemblies() |
            Where-Object { $_.Location -and $_.Location.StartsWith($roslynDir, [StringComparison]::OrdinalIgnoreCase) } |
            ForEach-Object { Identity $_.Location })

        # ---- pins: the fixture's stubs must describe the same wire the product uses -------------
        $productText = [IO.File]::ReadAllText($product)
        $memberText = [IO.File]::ReadAllText($members)
        $fixtureText = [IO.File]::ReadAllText($fixture)
        $protocolText = [IO.File]::ReadAllText($protocolSource)
        $identityText = [IO.File]::ReadAllText($identitySource)
        $modText = [IO.File]::ReadAllText($modSource)
        $admissionIndex = $memberText.IndexOf('EnsureActiveItemAnswerRoom(connection.incarnationId, answers)')
        $executionIndex = $memberText.IndexOf('ExecuteAuthoritativeActiveProfile(connection.assignedSlot')
        $admissionBeforeExecution = [bool]($admissionIndex -ge 0 -and $executionIndex -gt $admissionIndex)
        $pins = [ordered]@{
            msgActiveItemUsed = if ($productText -match 'const byte MsgActiveItemUsed = (0x[0-9A-Fa-f]+)') { $Matches[1] } else { 'MISSING' }
            msgActiveItemUse = if ($productText -match 'const byte MsgActiveItemUse = (0x[0-9A-Fa-f]+)') { $Matches[1] } else { 'MISSING' }
            datagramSize = if ($productText -match 'const int ActiveItemUseDatagramSize = (\d+)') { [int]$Matches[1] } else { -1 }
            profileOffset = if ($productText -match 'const int ActiveItemProfileOffset = (\d+)') { [int]$Matches[1] } else { -1 }
            profileHeal = if ($productText -match 'const byte ActiveProfileHeal = (\d+)') { [int]$Matches[1] } else { -1 }
            profileEscape = if ($productText -match 'const byte ActiveProfileEscape = (\d+)') { [int]$Matches[1] } else { -1 }
            resultExecuted = if ($productText -match 'const byte ActiveItemResultExecuted = (\d+)') { [int]$Matches[1] } else { -1 }
            magic = if ($modText -match 'const uint Magic = (0x[0-9A-Fa-f]+)') { $Matches[1] } else { 'MISSING' }
            protocolRevision = if ($protocolText -match 'Revision = (\d+)') { [int]$Matches[1] } else { -1 }
            # #260: fixture 不再写当前值；锚点计数/令牌与注入后值都由下面的注入块补齐（$pins 只存标量）。
            revisionAnchorCount = ([regex]::Matches($fixtureText, '/\*REVISION\*/\d+')).Count
            revisionAnchorToken = ''
            fixtureRevision = -1
            revisionComesFromWireProtocol = [bool]($identityText -match 'const byte ProtocolRevision = WireProtocol\.Revision')
            # The ownership check itself: the client must only retire a pending request when the answer
            # names this process's own slot (the initiator byte, packet[25]).
            clientRetiresOnlyOwnAnswers = [bool]($memberText -match 'packet\[25\]\s*(==|!=)\s*\(byte\)mySlot')
            ownerSlotIsWrittenFromTheActivationSlot = [bool]($productText -match 'packet\[25\] = \(byte\)slot;')
            # The controls must drive the real send member and the real retransmission loop, not only
            # a fabricated list entry: the fixture queues through SendActiveItemRequest, whose packet
            # is the product's own BuildActiveItemRequest output.
            fixtureDrivesRealSend = [bool]($fixtureText -match 'TestQueuePendingViaRealSend[\s\S]{0,900}SendActiveItemRequest\(pending\)')
            fixtureDrivesRealTick = [bool]($fixtureText -match 'TickActiveItemRequests\(')
            # C10: the answer is the outcome the authority actually recorded - its own applied point,
            # replayed byte for byte - and a watermark never stands in for an outcome that was not
            # recorded.  A failed execution is recorded as unknown and is never announced as executed.
            answerReplaysTheRecordedBytes = [bool]($memberText -match 'SendActiveItemAnswerToConsumers\(recorded, ordinal\);')
            answerCarriesTheAppliedPoint = [bool]($memberText -match 'applied, ActiveItemResultExecuted, ActiveItemReasonNone\);')
            unrecordedOrdinalIsNeverAnswered = [bool]($memberText -match 'ordinal <= watermark' -and
                $memberText -match 'activeItemUseUnprovenReplay\+\+')
            failedExecutionIsNeverAnnounced = [bool]($memberText -match 'if \(!appliedOk\)[\s\S]{0,1200}ReportActiveItemUnknown\(' -and
                $memberText -match 'ActiveItemResultExecuted, ActiveItemReasonNone, true\)')
            answerCapacity = if ($productText -match 'const int ActiveItemAnswerCapacityPerSlot = (\d+)') { [int]$Matches[1] } else { -1 }
            answerCapacityIsEnforcedAtAdmission = [bool]($memberText -match 'table\.Count < ActiveItemAnswerCapacityPerSlot')
            answerRecordIsKeyedByIncarnation = [bool]($memberText -match 'Dictionary<Guid, Dictionary<uint, ActiveItemAnswer>>' -and
                $memberText -match 'activeItemAnswerIncarnation')
            answerRecordIsClearedWithTheWorld = [bool]($productText -match 'private void ClearActiveItemState\(\)[\s\S]{0,400}activeItemAnswers\.Clear\(\);')
            fixtureDrivesTheRealAuthorityHandler = [bool]($fixtureText -match 'TestHostRequest[\s\S]{0,400}HandleActiveItemUse\(packet, new PeerHandle\(handle\)\)')
            # R11 result contract: a result slot is reserved before anything is resolved or executed, a
            # receipt only confirms, a full record defers instead of executing, an unconfirmed result is
            # never reclaimed, an unknown outcome is answered terminally, and a rebind drops the watermark.
            admissionReservesBeforeExecuting = $admissionBeforeExecution
            # C12: the oldest *confirmed* record is the only thing that may be reclaimed - an unconfirmed
            # or terminal-unknown result is never dropped to make room.
            onlyConfirmedRecordsAreReclaimed = [bool]($memberText -match 'if \(!pair\.Value\.confirmed\) continue;' -and
                $memberText -match 'activeItemAnswerEvicted\+\+')
            receiptOnlyConfirms = [bool]($memberText -match 'ActiveItemRequestFlagsReceipt\) != 0[\s\S]{0,700}return;')
            deferredIsNotAnOutcome = [bool]($memberText -match 'ActiveItemReasonDeferred' -and
                $memberText -match 'packet\[6\] == ActiveItemReasonDeferred')
            unknownIsAnsweredTerminally = [bool]($memberText -match 'activeItemUseUnknown\+\+[\s\S]{0,1800}AnswerActiveItemIndeterminate\(')
            # C14: a profile whose own preflight refused applied nothing, and the caller must not announce
            # the request point as the point an effect used.  The entry point reports it through `out
            # applied`; the refusal sites set it false, and the caller routes that to the unknown contract.
            refusalIsNotAnExecutedAnswer = [bool]($memberText -match 'out bool applied' -and
                $memberText -match 'applied = false;' -and
                $memberText -match 'if \(!appliedOk\)')
            indeterminateIsTerminalForTheClient = [bool]($memberText -match 'packet\[6\] == ActiveItemReasonIndeterminate' -and
                $memberText -match 'activeItemUseIndeterminateAnswers\+\+')
            rebindDropsTheWatermark = [bool]($memberText -match 'activeItemWatermarks\.Remove\(slot\);')
            worldGenerationGuardsTheRecords = [bool]($productText -match 'activeItemAnswerGeneration\+\+' -and
                $memberText -match 'recorded\.generation != activeItemAnswerGeneration')
            # C11 delivery/confirmation contract: a recorded outcome is delivered to every consumer that
            # has not confirmed it, a receipt names the result's owner and is verified against the record
            # before it releases anything, a result is settled only when every consumer that still exists
            # has confirmed, a refused delivery is counted and recovered, and the initiator repeats its own
            # recorded receipt bytes - before anything is confirmed, since nothing may be confirmed early.
            receiptNamesTheResultOwner = [bool]($memberText -match 'packet\[25\] = \(byte\)mySlot;')
            answerGoesToEveryUnconfirmedConsumer = [bool]($memberText -match 'TrySendWorldPacketToPeer\(entry\.packet, pair\.Key\)' -and
                $memberText -match 'entry\.acked\.Contains\(peer\.assignedSlot\)')
            settledNeedsEveryExistingConsumer = [bool]($memberText -match 'foreach \(int slot in entry\.consumers\)' -and
                $memberText -match 'if \(TryPeerBySlot\(slot, out peer\)\)' -and
                $memberText -match 'peer\.incarnationId != bound' -and
                $memberText -match 'if \(ParticipantStillHoldsSlot\(slot\)\) return false;')
            receiptIsVerifiedBeforeItReleases = [bool]($memberText -match 'entry\.itemId != itemId' -and
                $memberText -match 'activeItemAckRejected\+\+')
            refusedDeliveryIsRecoverable = [bool]($memberText -match 'activeItemAnswerWouldBlock\+\+')
            lostReceiptIsRepeatedFromTheInitiatorsOwnBytes = [bool]($memberText -match 'activeItemAnswerReacks\+\+')
            unknownIsConfirmedTerminally = [bool]($memberText -match 'SendActiveItemReceipt\(pending, 2\);')
            # C12: the same per-frame tick drives the recovery (no pressure path required), a result is
            # confirmed only after the apply section dealt with it, a deferral restarts the bounded retry
            # instead of expiring, and only the two defined receipt kinds may release anything.
            hostTickDrivesTheRecovery = [bool]($memberText -match 'ResendUnconfirmedActiveItemAnswers\(table, hostNow\);')
            confirmationFollowsApplication = [bool]($memberText -match 'applied:' -and
                $memberText -match 'if \(ackPending && ackFrom != null && HasManualPeer\)')
            deferralRestartsTheBoundedRetry = [bool]($memberText -match 'pending\.deadline = Time\.unscaledTime \+ ActiveItemGiveUpSeconds;')
            # C12-D: a deferral is backpressure, not an outcome - the request must outlive the ordinary
            # abandon window instead of expiring with the native consumption lost.
            deferralOutlivesTheAbandonWindow = [bool]($memberText -match 'if \(!pending\.deferred' -and
                $memberText -match 'pending\.deferred = true;')
            onlyDefinedReceiptKindsRelease = [bool]($memberText -match 'unknown kind ' -and
                $memberText -match 'else if \(kind == 1\)')
            # C13-A: every profile with a local presentation half on the receiving processes is a consumer
            # of the result - the heal's own body change and the strike's local VFX - so filtering by the
            # owner alone (or by heal alone) would drop the strike presentation on every non-owner.
            sharedHalfIncludesTheStrikePresentation = [bool]($memberText -match 'profile == ActiveProfileHeal \|\| profile == ActiveProfileStrike' -and
                $memberText -match '!ActiveProfileHasSharedHalf\(profile\)')
            # C13-B: delivery and confirmation both verify the consumer's bound process incarnation, so a
            # process that reuses the seat cannot receive or confirm a result that belongs to the old one.
            deliveryIsBoundToTheConsumerIdentity = [bool]($memberText -match 'consumerIncarnations\.TryGetValue\(peer\.assignedSlot, out boundConsumer\)' -and
                $memberText -match 'peer\.incarnationId != boundConsumer' -and
                $memberText -match 'activeItemAnswerStaleIdentity\+\+')
            confirmationIsBoundToTheConsumerIdentity = [bool]($memberText -match 'consumerIncarnations\.TryGetValue\(connection\.assignedSlot, out boundConsumer\)' -and
                $memberText -match 'connection\.incarnationId != boundConsumer')
            # C13-C: a seat is only retired when the real roster proves the participant is gone - a socket
            # that dropped while the participant is still seated keeps the result unsettled.
            retirementNeedsAProvableDeparture = [bool]($memberText -match 'if \(ParticipantStillHoldsSlot\(slot\)\) return false;')
            # C13-D: an accepted activation whose answer never arrived is not silently dropped once the
            # fast retry budget runs out: it keeps retrying slowly instead of expiring.
            unresolvedRequestOutlivesTheFastBudget = [bool]($memberText -match 'activeItemUseUnresolved\+\+' -and
                $memberText -match 'kept pending')
            # C13-E: the local apply half reports whether it really dealt with the result, and a process
            # that could not do so refuses to confirm (so the authority's re-send tries again).
            applicationResultGatesConfirmation = [bool]($memberText -match 'if \(!ApplyHealOnThisProcess\(' -and
                $memberText -match 'activeItemPresentationFailed\+\+')
        }
        # ---- #260 ProtocolRevision single source: inject the real revision into a derived fixture -------
        # 顺序 fail-closed：读 pins -> 只在锚恰 1 时生成派生副本（回读+round-trip）-> $fixtureToCompile
        # （异常为 $null）-> 下面的 pinProblems -> :924 WIRE_PIN -> 编译只用 $fixtureToCompile。
        $revisionFixture = $null
        if ($pins.revisionAnchorCount -eq 1 -and $pins.protocolRevision -gt 0) {
            $anchorMatches = @([regex]::Matches($fixtureText, '/\*REVISION\*/\d+'))
            $anchorToken = $anchorMatches[0].Value
            $pins.revisionAnchorToken = $anchorToken
            $rewrittenFixtureText = $fixtureText.Replace($anchorToken, [string]$pins.protocolRevision)
            $revisionFixture = Join-Path $buildRoot 'ActiveItemAuthorityTests.revision.cs'
            $utf8 = New-Object Text.UTF8Encoding($false)
            $expectedBytes = $utf8.GetBytes($rewrittenFixtureText)
            [IO.File]::WriteAllText($revisionFixture, $rewrittenFixtureText, $utf8)
            $actualBytes = [IO.File]::ReadAllBytes($revisionFixture)
            if ($actualBytes.Length -ne $expectedBytes.Length) { throw 'REVISION_FIXTURE: injected fixture read-back length mismatch' }
            for ($i = 0; $i -lt $expectedBytes.Length; $i++) {
                if ($actualBytes[$i] -ne $expectedBytes[$i]) { throw ('REVISION_FIXTURE: injected fixture read-back mismatch at byte ' + $i) }
            }
            $roundTrip = $rewrittenFixtureText.Replace('const byte ProtocolRevision = ' + $pins.protocolRevision + ';',
                'const byte ProtocolRevision = ' + $anchorToken + ';')
            if ($roundTrip -cne $fixtureText) { throw 'REVISION_FIXTURE: revision rewrite round-trip is not byte-identical to the live fixture' }
            $pins.fixtureRevision = if ($rewrittenFixtureText -match 'const byte ProtocolRevision = (\d+)') { [int]$Matches[1] } else { -1 }
            $fixtureRevisionAudit = [ordered]@{
                live = (Identity $fixture); anchorCount = 1; revision = $pins.protocolRevision
                roundTripExact = $true; rewrittenPath = $revisionFixture; rewritten = (Identity $revisionFixture)
            }
            $pins.fixtureRevisionAudit = $fixtureRevisionAudit
            $generatedBefore = @(Identity $revisionFixture)
        }
        # 锚异常时绝不回退编译 live fixture（其占位值会以错误 pin 编译）：$fixtureToCompile 保持 $null。
        $fixtureToCompile = if ($null -ne $revisionFixture) { $revisionFixture } else { $null }
        $pinProblems = @()
        if ($pins.msgActiveItemUsed -ne '0x5E') { $pinProblems += 'MsgActiveItemUsed' }
        if ($pins.msgActiveItemUse -ne '0x5B') { $pinProblems += 'MsgActiveItemUse' }
        if ($pins.datagramSize -ne 28) { $pinProblems += 'ActiveItemUseDatagramSize' }
        if ($pins.profileOffset -ne 24) { $pinProblems += 'ActiveItemProfileOffset' }
        if ($pins.profileHeal -ne 6) { $pinProblems += 'ActiveProfileHeal' }
        if ($pins.profileEscape -ne 7) { $pinProblems += 'ActiveProfileEscape' }
        if ($pins.resultExecuted -ne 1) { $pinProblems += 'ActiveItemResultExecuted' }
        if ($pins.magic -ne '0x4D475445') { $pinProblems += 'Magic' }
        if ($pins.fixtureRevision -ne $pins.protocolRevision) { $pinProblems += 'ProtocolRevision' }
        if (-not $pins.revisionComesFromWireProtocol) { $pinProblems += 'ProtocolRevision-source' }
        if ($pins.revisionAnchorCount -ne 1) { $pinProblems += 'ProtocolRevision-anchor' }
        if ($null -eq $pins.fixtureRevisionAudit) { $pinProblems += 'ProtocolRevision-rewrite-missing' }
        if ($null -ne $pins.fixtureRevisionAudit -and -not $pins.fixtureRevisionAudit.roundTripExact) { $pinProblems += 'ProtocolRevision-rewrite-exact' }
        if (-not $pins.ownerSlotIsWrittenFromTheActivationSlot) { $pinProblems += 'packet[25]-writer' }
        if (-not $pins.fixtureDrivesRealSend) { $pinProblems += 'fixture-real-send' }
        if (-not $pins.fixtureDrivesRealTick) { $pinProblems += 'fixture-real-tick' }
        if (-not $pins.answerReplaysTheRecordedBytes) { $pinProblems += 'answer-replays-recorded-bytes' }
        if (-not $pins.answerCarriesTheAppliedPoint) { $pinProblems += 'answer-carries-applied-point' }
        if (-not $pins.unrecordedOrdinalIsNeverAnswered) { $pinProblems += 'unrecorded-ordinal-silence' }
        if (-not $pins.failedExecutionIsNeverAnnounced) { $pinProblems += 'failed-execution-unknown' }
        if ($pins.answerCapacity -ne 32) { $pinProblems += 'ActiveItemAnswerCapacityPerSlot' }
        if (-not $pins.answerCapacityIsEnforcedAtAdmission) { $pinProblems += 'answer-capacity-admission' }
        if (-not $pins.answerRecordIsKeyedByIncarnation) { $pinProblems += 'answer-keyed-by-incarnation' }
        if (-not $pins.answerRecordIsClearedWithTheWorld) { $pinProblems += 'answer-cleared-with-world' }
        if (-not $pins.fixtureDrivesTheRealAuthorityHandler) { $pinProblems += 'fixture-real-handler' }
        if (-not $pins.admissionReservesBeforeExecuting) { $pinProblems += 'admission-before-execution' }
        if (-not $pins.onlyConfirmedRecordsAreReclaimed) { $pinProblems += 'confirmed-only-reclaim' }
        if (-not $pins.receiptOnlyConfirms) { $pinProblems += 'receipt-only-confirms' }
        if (-not $pins.deferredIsNotAnOutcome) { $pinProblems += 'deferred-is-not-an-outcome' }
        if (-not $pins.unknownIsAnsweredTerminally) { $pinProblems += 'unknown-answered-terminally' }
        if (-not $pins.refusalIsNotAnExecutedAnswer) { $pinProblems += 'refusal-is-not-an-executed-answer' }
        if (-not $pins.indeterminateIsTerminalForTheClient) { $pinProblems += 'indeterminate-terminal' }
        if (-not $pins.rebindDropsTheWatermark) { $pinProblems += 'rebind-drops-watermark' }
        if (-not $pins.worldGenerationGuardsTheRecords) { $pinProblems += 'world-generation-guard' }
        if (-not $pins.receiptNamesTheResultOwner) { $pinProblems += 'receipt-names-the-owner' }
        if (-not $pins.answerGoesToEveryUnconfirmedConsumer) { $pinProblems += 'answer-per-consumer' }
        if (-not $pins.settledNeedsEveryExistingConsumer) { $pinProblems += 'settled-needs-consumers' }
        if (-not $pins.receiptIsVerifiedBeforeItReleases) { $pinProblems += 'receipt-verified' }
        if (-not $pins.refusedDeliveryIsRecoverable) { $pinProblems += 'refused-delivery-recoverable' }
        if (-not $pins.lostReceiptIsRepeatedFromTheInitiatorsOwnBytes) { $pinProblems += 'lost-receipt-repeated' }
        if (-not $pins.unknownIsConfirmedTerminally) { $pinProblems += 'unknown-confirmed-terminally' }
        if (-not $pins.hostTickDrivesTheRecovery) { $pinProblems += 'host-tick-drives-recovery' }
        if (-not $pins.confirmationFollowsApplication) { $pinProblems += 'confirmation-after-application' }
        if (-not $pins.deferralRestartsTheBoundedRetry) { $pinProblems += 'deferral-restarts-retry' }
        if (-not $pins.deferralOutlivesTheAbandonWindow) { $pinProblems += 'deferral-outlives-abandon-window' }
        if (-not $pins.onlyDefinedReceiptKindsRelease) { $pinProblems += 'defined-receipt-kinds' }
        if (-not $pins.sharedHalfIncludesTheStrikePresentation) { $pinProblems += 'shared-half-strike' }
        if (-not $pins.deliveryIsBoundToTheConsumerIdentity) { $pinProblems += 'delivery-bound-identity' }
        if (-not $pins.confirmationIsBoundToTheConsumerIdentity) { $pinProblems += 'confirmation-bound-identity' }
        if (-not $pins.retirementNeedsAProvableDeparture) { $pinProblems += 'provable-departure' }
        if (-not $pins.unresolvedRequestOutlivesTheFastBudget) { $pinProblems += 'unresolved-outlives-budget' }
        if (-not $pins.applicationResultGatesConfirmation) { $pinProblems += 'application-gates-confirmation' }
        if ($pinProblems.Count -gt 0) {
            throw ('WIRE_PIN: the fixture no longer describes the product wire: ' + ($pinProblems -join ', '))
        }

        # ---- one build of one member tree -----------------------------------------------------
        function Build-And-Run([string]$name, [string]$memberFile) {
            # 双保险：注入失败时绝不拿 live fixture（占位值）兜底编译。
            if ($null -eq $fixtureToCompile) { throw 'REVISION_FIXTURE: no injected fixture copy to compile' }
            $exe = Join-Path $buildRoot ($name + '.exe')
            $arguments = @('-nologo', '-noconfig', '-utf8output', '-langversion:5', '-optimize+',
                "-out:$exe", "-r:$systemDll", "-r:$coreDll", $memberFile, $fixtureToCompile)
            $log = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
            $compileExit = $LASTEXITCODE
            Write-NewTextFile (Join-Path $out ($name + '.compile.log')) $log
            $runExit = $null
            $completed = $false
            $summary = ''
            $failedCases = @()
            if ($compileExit -eq 0) {
                $log = @(& $exe 2>&1 | ForEach-Object { "$_" })
                $runExit = $LASTEXITCODE
                Write-NewTextFile (Join-Path $out ($name + '.run.log')) $log
                $summaryLines = @($log | Where-Object { $_ -match '^SUMMARY ' })
                $completed = $summaryLines.Count -eq 1
                if ($completed) {
                    $summary = $summaryLines[0]
                    if ($summary -match ' failed=(.*)$') {
                        $failedCases = @($Matches[1] -split ',' | Where-Object { $_ })
                    }
                }
            }
            $log | Where-Object { $_ -match '^(PASS|FAIL|SUMMARY|CRASH)' -or $compileExit -ne 0 } | Write-Host
            return [ordered]@{
                name = $name; compileExit = $compileExit; runExit = $runExit; completed = $completed
                summary = $summary; failedCases = $failedCases
                command = @($compiler) + $arguments
            }
        }

        $current = Build-And-Run 'current' $members

        # ---- mutation controls: each one reinstates one pre-fix behaviour in the extracted members ---
        # Two fixes are protected this way: the ownership gate (every answer must name this process's own
        # slot) and the recorded answer (the outcome the authority really produced, replayed byte for
        # byte).  A literal pre-fix tree cannot host this fixture - the extractor takes members by name and
        # the pre-fix sources do not declare the C10 members at all, which is a compile error rather than
        # the behavioural red this runner requires - so the pre-fix behaviour is reinstated line by line
        # inside the extracted tree, and the named cases have to fail on it.
        $mutationDefs = @(
            [ordered]@{
                name = 'reverted-ownership-check'
                from = [regex]::Escape('packet[25] != (byte)mySlot')
                to = 'false'
                targets = @('other-slot-answer-keeps-this-pending', 'other-slot-answer-keeps-retransmitting',
                    'other-slot-rejection-keeps-pending', 'other-slot-rejection-keeps-retransmitting',
                    'real-tick-still-retransmits-after-a-foreign-answer')
            }
            [ordered]@{
                name = 'reverted-recorded-replay'
                from = [regex]::Escape('SendActiveItemAnswerToConsumers(recorded, ordinal);')
                to = 'SendActiveItemUsed(connection.assignedSlot, itemId, ordinal, profile, point, ActiveItemResultExecuted, ActiveItemReasonNone);'
                targets = @('c10-replayed-answer-is-byte-identical',
                    'c10-client-destination-is-the-applied-point-not-the-request')
            }
            [ordered]@{
                name = 'reverted-unproven-silence'
                from = 'answered as executed"\);\s*return;'
                to = 'answered as executed"); AnswerActiveItemUse(connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile, requestFlags, point, point, ActiveItemResultExecuted, ActiveItemReasonNone); return;'
                targets = @('c10-unrecorded-old-ordinal-produces-no-answer',
                    'c10-no-executed-answer-ever-names-the-unrecorded-ordinal')
            }
            [ordered]@{
                name = 'reverted-indeterminate-claim'
                from = 'unknown \? ActiveItemResultRejected : result,\s*unknown \? ActiveItemReasonIndeterminate : reason\)'
                to = 'ActiveItemResultExecuted, ActiveItemReasonNone)'
                targets = @('c10-failed-execution-is-answered-as-terminal-indeterminate',
                    'c10-unknown-ordinal-retransmit-is-answered-indeterminate',
                    'r11-an-effect-that-threw-is-answered-as-a-terminal-indeterminate')
            }
            [ordered]@{
                name = 'reverted-unconfirmed-reclaim'
                from = [regex]::Escape('if (!pair.Value.confirmed) continue;')
                to = 'if (false) continue;'
                targets = @('c10-no-unconfirmed-result-was-ever-dropped',
                    'r11-nothing-was-reclaimed-to-make-room',
                    'r11-a-full-record-defers-instead-of-executing')
            }
            # C13-A: the shared half is what makes a profile's result matter to processes other than its
            # initiator; reverting to "heal only" drops the strike's local presentation on every other
            # process even though each of them shows it natively.
            [ordered]@{
                name = 'reverted-shared-half-consumer'
                from = [regex]::Escape('!ActiveProfileHasSharedHalf(profile)')
                to = 'profile != ActiveProfileHeal'
                targets = @('c13-every-presenting-process-is-a-consumer-of-the-strike-result',
                    'c13-the-refused-presentation-delivery-is-counted',
                    'c13-the-owners-receipt-alone-does-not-settle-the-strike',
                    'c13-the-tick-re-sends-the-strike-to-the-process-that-missed-it')
            }
            # C13-B: delivery verifies the consumer's bound process incarnation; without it a process
            # that reused the seat receives an effect that belongs to the process before it.
            [ordered]@{
                name = 'reverted-stale-identity-delivery'
                from = [regex]::Escape('peer.incarnationId != boundConsumer')
                to = 'false'
                targets = @('c13-a-stale-identity-is-not-delivered-the-old-result')
            }
            # C13-D: an activation whose answer never arrived must outlive the fast retry budget; the
            # reverted form drops it, losing an effect the item already consumed natively.
            [ordered]@{
                name = 'reverted-unresolved-drop'
                from = [regex]::Escape('activeItemUseUnresolved++;')
                to = 'activeItemPending.RemoveAt(i);'
                targets = @('c13-a-request-past-the-fast-budget-stays-pending',
                    'c13-the-unresolved-request-goes-on-retrying')
            }
            # C13-E: the local half gates the confirmation; without that gate a process that could not
            # apply the outcome confirms it anyway and the authority stops re-sending it.
            [ordered]@{
                name = 'reverted-application-gate'
                from = [regex]::Escape('if (!ApplyEscapeOnThisProcess(new Vector2(x, y), initiatorSlot, ordinal))')
                to = 'if (false)'
                targets = @('c13-an-outcome-that-could-not-be-applied-is-not-confirmed',
                    'c13-the-re-sent-outcome-is-applied-exactly-once-on-retry')
            }
            # C14: the authority's own entry point reports whether any effect ran; a profile whose
            # preflight refused applied nothing, and reverting that report announces the request point
            # as if an effect had used it.
            [ordered]@{
                name = 'reverted-refusal-is-announced'
                from = 'has no cell or prefab; not applied"\);\s*applied = false;'
                to = 'has no cell or prefab; not applied");'
                targets = @('c14-a-refused-room-object-is-not-announced-as-executed',
                    'c14-the-refusal-is-recorded-as-unknown-and-never-executed')
            }
        )
        $mutations = @()
        if (-not $NoMutation -and -not $ExpectRed -and $current.compileExit -eq 0) {
            foreach ($definition in $mutationDefs) {
                $mutant = Join-Path $buildRoot ('active-item.ProductMembers.' + $definition.name + '.cs')
                $reverted = $memberText -replace $definition.from, $definition.to
                if ($reverted -ceq $memberText) {
                    throw ('MUTATION: the ' + $definition.name + ' pattern was not found in the extracted members; nothing to revert.')
                }
                [IO.File]::WriteAllText($mutant, $reverted, [Text.UTF8Encoding]::new($false))
                $built = Build-And-Run $definition.name $mutant
                $killed = ($built.compileExit -eq 0) -and $built.completed -and ($built.runExit -ne 0) -and
                    (@($definition.targets | Where-Object { $built.failedCases -contains $_ }).Count -eq $definition.targets.Count)
                if (-not $killed) {
                    $detail = "compileExit=$($built.compileExit) runExit=$($built.runExit) completed=$($built.completed) failed=$($built.failedCases -join ',')"
                    throw ("MUTATION: reverting $($definition.name) did not reproduce the failure ($detail).")
                }
                Write-Host ('[mutation] {0} failed on {1} behavioural cases' -f $definition.name, $built.failedCases.Count)
                $mutations += [ordered]@{ name = $definition.name; targets = $definition.targets; build = $built }
            }
        }

        # ---- expectations ---------------------------------------------------------------------
        $targetCases = @('other-slot-answer-keeps-this-pending', 'other-slot-answer-keeps-retransmitting',
            'other-slot-rejection-keeps-pending', 'other-slot-rejection-keeps-retransmitting',
            'real-tick-still-retransmits-after-a-foreign-answer')
        if ($ExpectRed) {
            $redProved = ($current.compileExit -eq 0) -and $current.completed -and ($current.runExit -ne 0) -and
                (@($targetCases | Where-Object { $current.failedCases -contains $_ }).Count -eq $targetCases.Count)
            if (-not $redProved) {
                $detail = "compileExit=$($current.compileExit) runExit=$($current.runExit) completed=$($current.completed) failed=$($current.failedCases -join ',')"
                throw ("RED_PHASE: the pre-fix tree did not fail on the named behavioural cases ($detail).")
            }
            Write-Host ('[red] current tree failed on {0} behavioural cases' -f $current.failedCases.Count)
        } else {
            if ($current.compileExit -ne 0 -or -not $current.completed -or $current.runExit -ne 0) {
                $detail = "compileExit=$($current.compileExit) runExit=$($current.runExit) completed=$($current.completed)"
                throw ("CURRENT_BUILD: expected the current tree to pass ($detail).")
            }
            if (-not $pins.clientRetiresOnlyOwnAnswers) {
                throw 'PIN: the ownership check is not present in the extracted product members; the green run would not prove it.'
            }
        }

        $cases += [ordered]@{
            name = 'current'; expectPass = (-not $ExpectRed)
            compileExit = $current.compileExit; runExit = $current.runExit; completed = $current.completed
            summary = $current.summary; failedCases = $current.failedCases; command = $current.command
        }
        foreach ($entry in $mutations) {
            $cases += [ordered]@{
                name = $entry.name; expectPass = $false; targets = $entry.targets
                compileExit = $entry.build.compileExit; runExit = $entry.build.runExit
                completed = $entry.build.completed; summary = $entry.build.summary
                failedCases = $entry.build.failedCases; command = $entry.build.command
            }
        }
    }
}
catch {
    $failure = $_
}
finally {
    # ---- source identity fence (independent guarantee #1) ------------------------------------
    try {
        if ($identityBefore.Count -eq 0) {
            $inputFence = [ordered]@{ stable = $false; drifted = @('identity-before-was-never-captured'); after = @(); generated = $null }
        } else {
            $identityAfter = @($inputPaths | ForEach-Object { Identity $_ })
            $drifted = @()
            for ($i = 0; $i -lt $identityBefore.Count; $i++) {
                if ($identityBefore[$i].sha256 -cne $identityAfter[$i].sha256 -or
                    $identityBefore[$i].size -ne $identityAfter[$i].size -or
                    $identityBefore[$i].readable -ne $identityAfter[$i].readable) { $drifted += $identityAfter[$i].path }
            }
            # 生成物围栏（派生 revision fixture）：本轮派生副本跑完后仍须与创建时身份一致。
            $generatedAfter = @($generatedBefore | ForEach-Object { Identity $_.path })
            for ($i = 0; $i -lt $generatedBefore.Count; $i++) {
                if ($generatedBefore[$i].sha256 -cne $generatedAfter[$i].sha256 -or
                    $generatedBefore[$i].size -ne $generatedAfter[$i].size -or
                    $generatedBefore[$i].readable -ne $generatedAfter[$i].readable) { $drifted += $generatedAfter[$i].path }
            }
            $generationFence = [ordered]@{ stable = ($drifted.Count -eq 0); before = $generatedBefore; after = $generatedAfter }
            $inputFence = [ordered]@{ stable = ($drifted.Count -eq 0); drifted = $drifted; after = $identityAfter; generated = $generationFence }
        }
    } catch { $inputFence = [ordered]@{ stable = $false; drifted = @('identity-fence-failed'); after = @(); generated = $null } }

    # ---- cleanup of this run's own root, and only of it (independent guarantee #2) ------------
    try {
        if (-not $rootCreated) {
            $cleanup.status = 'NOT_CREATED'
            $cleanup.reason = '构建根从未创建'
        } else {
            # (a) absolute identity of the target
            $expected = Join-Path $tempBase $rootName
            if ($scratch -cne $expected -or -not $scratch.StartsWith($tempBase + '\', [StringComparison]::OrdinalIgnoreCase) -or
                (Split-Path $scratch -Parent) -cne $tempBase -or
                $rootName -cnotmatch '^etgm-issue6-active-authority-[0-9a-f]{32}$') {
                throw "CLEANUP_BOUNDARY: $scratch is not this run's planned root"
            }
            $cleanup.checks.boundary = 'pass'
            # (b) the root itself, its ancestors up to the volume root, and the whole subtree
            Assert-ScratchSelfIsPlainDirectory $scratch
            $cleanup.checks.self = 'pass'
            Assert-NoReparseChain $tempBase
            $links = Get-ReparseSubtree $scratch
            if ($links.Count -gt 0) { throw "CLEANUP_REPARSE: $($links.Count) reparse point(s) inside the root" }
            $cleanup.checks.ancestors_and_subtree = 'pass'
            # (c) this run's own children really ended: identity against the pre-create snapshot
            $currentChildren = @(Get-ProcessSnapshot -parentPid $PID -root $scratch)
            $childGate = Test-ChildGate -Baseline $childBaseline -Current $currentChildren
            $cleanup.baselineChildren = $childBaseline
            $cleanup.currentChildren = $currentChildren
            $cleanup.child_gate = $childGate
            if (-not $childGate.allowed) {
                $detail = @()
                foreach ($entry in @($childGate.newOrChanged)) { $detail += ("new-or-changed pid=" + $entry.pid + " name=" + $entry.name + " created=" + $entry.creationUtc) }
                foreach ($entry in @($childGate.referencingRoot)) { $detail += ("references-root pid=" + $entry.pid + " name=" + $entry.name) }
                foreach ($entry in @($childGate.unknown)) { $detail += ("unknown pid=" + $entry.pid + " name=" + $entry.name + " problems=" + (@($entry.problems) -join ',')) }
                throw ("CLEANUP_CHILDREN: " + ($detail -join '; '))
            }
            $cleanup.checks.processes = 'pass'
            # (d) nothing holds the files: exclusive open of every file under the root
            $held = @()
            foreach ($file in Get-ChildItem -LiteralPath $scratch -Recurse -File -Force) {
                try { $stream = [IO.File]::Open($file.FullName, 'Open', 'ReadWrite', 'None'); $stream.Dispose() }
                catch { $held += $file.FullName }
            }
            if ($held.Count -gt 0) { throw "CLEANUP_HELD: $($held.Count) file(s) could not be opened exclusively" }
            $cleanup.checks.exclusive_handles = 'pass'
            $before = Get-TreeBytes $scratch
            if (-not $before.ok) { throw ("CLEANUP_MEASURE_BEFORE: " + $before.error) }
            $beforeBytes = $before.bytes
            [IO.Directory]::Delete($scratch, $true)
            if (Test-Path -LiteralPath $scratch) { throw 'CLEANUP_VERIFY: the root still exists after deletion' }
            $after = Get-TreeBytes $scratch
            if (-not $after.ok) { throw ("CLEANUP_MEASURE_AFTER: " + $after.error) }
            $cleanup.status = 'CLEANED'
            $cleanup.deletedBytes = $beforeBytes
            $cleanup.afterBytes = $after.bytes
            $cleanup.reason = '同一 pwsh 在 finally 内按精确 root 核验（root 自身/祖先/子树 reparse、身份化子进程、排他句柄）后删除'
        }
    } catch {
        $cleanup.status = 'BLOCKED'
        $cleanup.reason = $_.Exception.Message
        $residue = Get-TreeBytes $scratch
        if ($residue.ok) {
            $cleanup.afterBytes = $residue.bytes
            $cleanup.residue = 'measured'
        } else {
            $cleanup.afterBytes = 'UNKNOWN'
            $cleanup.residue = ('unreadable: ' + $residue.error)
        }
    }

    # ---- result writing (independent guarantee #3): only values captured earlier are used -----
    try {
        # The result directory was created by this run at the top; the refused path is never entered.
        # If even that directory is gone (someone removed it), a brand new identity is created - the
        # refused path is never recreated or written to.
        if (-not $out -or -not (Test-Path -LiteralPath $out)) {
            if ($outInfo -and $outInfo.owned -and $outInfo.dir -and (Test-Path -LiteralPath $outInfo.dir)) {
                $out = $outInfo.dir
            } else {
                $out = Join-Path $localRoot ("active-authority-emergency-$label-$stamp-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
                New-Item -ItemType Directory -Path $out -ErrorAction Stop | Out-Null
                $emergencyDir = $true
            }
        }
        $failedControls = @($controls | Where-Object { -not $_.ok })
        $outcome = if ($null -ne $failure) { 'FAILED' }
            elseif ($cleanup.status -ne 'CLEANED') { 'BLOCKED' }
            elseif ($unreadableInputs.Count -gt 0) { 'INPUT_IDENTITY_UNREADABLE' }
            elseif (-not $inputFence.stable) { 'SOURCE_DRIFT' }
            elseif ($failedControls.Count -gt 0) { 'SAFETY_PATH_FAILED' }
            elseif ($SafetyPath) { 'SAFETY_PATH_OK' }
            elseif ($ExpectRed) { 'RED_CONFIRMED' }
            else { 'PASS' }
        $disposition = Get-RunExitDisposition -hasFailure ($null -ne $failure) -cleanupStatus $cleanup.status `
            -unreadableCount $unreadableInputs.Count -fenceStable ([bool]($null -ne $inputFence -and $inputFence.stable)) `
            -resultWritten $true -safetyFailed ($failedControls.Count -gt 0)
        $result = [ordered]@{
            schema = 'issue6-active-item-authority-v2'
            label = $label; mode = if ($SafetyPath) { 'safety-path' } else { 'suite' }
            expectRed = [bool]$ExpectRed; utc = (Get-Date).ToUniversalTime().ToString('o')
            ps = $PSVersionTable.PSVersion.ToString()
            project = $project
            runner = $PSCommandPath
            inputs = [ordered]@{ before = $identityBefore; fence = $inputFence; unreadable = $unreadableInputs
                generated = $(if ($null -ne $inputFence) { $inputFence.generated } else { $null }) }
            extractor = $extractIdentity
            roslynUsed = $roslynUsed
            pins = $pins
            root = [ordered]@{ planned = $cleanup.root_planned; created = $rootCreated }
            baselineChildren = $childBaseline
            controls = $controls
            cases = $cases
            mutation = @($mutations | ForEach-Object {
                [ordered]@{ name = $_.name; targets = $_.targets; compileExit = $_.build.compileExit
                    runExit = $_.build.runExit; completed = $_.build.completed
                    summary = $_.build.summary; failedCases = $_.build.failedCases } })
            cleanup = $cleanup
            output = [ordered]@{
                planned = $(if ($null -ne $outInfo) { $outInfo.planned } else { $null })
                dir = $out; fallback = [bool]($null -ne $outInfo -and $outInfo.fallback)
                emergency = [bool]$emergencyDir; refused = $outRefusal
            }
            exitPolicy = $disposition
            coverageGaps = @(
                'SubmitActiveProfile 有三个同名重载，共享抽取器按名字提取会拒绝（found 3）；夹具改用 TestQueuePendingViaRealSend 供 ordinal，首包/重传/答案/治疗都走产品成员，但本回归不覆盖该入口的 ordinal 分配与提交前校验。'
                '原生 Unity/ETG 世界半场是夹具桩：没有执行任何原生 body，也没有跑游戏内场景。但权威入口本身是真实成员：真实 ExecuteAuthoritativeActiveProfile 在进程内执行（profile 7 与 9 的真实分支），它调用的原生动作由桩替代（TeleportToPoint、Exploder/DeadlyDeadlyGoopManager、SpawnFoldingTableAuthoritative、ExplodeCorpsesInRoom、两个 Host*WorldHalf 协程），PickEscapeDestination 亦为真实成员（洗牌由夹具 Random.Range 固定）。'
                'ClearActiveItemState 引用大量与答案无关的字段，未被抽取执行：夹具以 TestClearAnswerRecord 清答案三表，runner 另以源码钉证明产品的 ClearActiveItemState 确实清空 activeItemAnswers。'
                '本轮实跑 profile 7（Escape）与 9（RoomObject）的真实权威分支与全部 profile 共用的应答/重传机制；profile 10（EscapeRope）只走同一答案路径的源码钉与既有控制，profile 1-6/8/11 的 applied 语义未逐 profile 实跑（其分支在抽取树里编译通过、原生动作由桩替代）。'
                '三个本地应用 helper（heal/escape/rope）与权威入口都是抽取的真实成员，不ready→重播→ready 的恰一次、失败前不确认、已完成后重播不二次应用、未应用即不宣告均由真实代码判定；未注入真实 UDP 丢包，"首答不下发"仍由测试侧不投递复现。'
            )
            outcome = $outcome
            failure = if ($null -ne $failure) { $failure.Exception.Message } else { $null }
            retained = [ordered]@{ files = @('result.json', 'input-sha256.before.json', 'child-baseline.json') + @($cases | ForEach-Object { $_.name + '.compile.log'; $_.name + '.run.log' })
                note = 'local 只留轻量结果、源身份与编译/运行日志；构建树在同一次 pwsh 的 finally 内按精确 GUID Temp 根清理。' }
        }
        Write-NewTextFile (Join-Path $out 'result.json') ($result | ConvertTo-Json -Depth 10)
        $resultWrite = [ordered]@{ ok = $true; error = $null; path = (Join-Path $out 'result.json') }
        Write-Host ("[result] outcome={0} cleanup={1} deleted={2} cases={3} controls={4}" -f
            $outcome, $cleanup.status, $cleanup.deletedBytes, $cases.Count, $controls.Count)
        Write-Host ("[result] file={0}" -f (Join-Path $out 'result.json'))
    } catch {
        $resultWrite = [ordered]@{ ok = $false; error = $_.Exception.Message; path = $null }
        Write-Host ("[result] WRITE FAILED: {0}" -f $_.Exception.Message)
    }
}

$failedControls = @($controls | Where-Object { -not $_.ok })
$finalDisposition = Get-RunExitDisposition -hasFailure ($null -ne $failure) -cleanupStatus $cleanup.status `
    -unreadableCount $unreadableInputs.Count -fenceStable ([bool]($null -ne $inputFence -and $inputFence.stable)) `
    -resultWritten $resultWrite.ok -safetyFailed ($failedControls.Count -gt 0)
if ($finalDisposition.exit -ne 0) {
    if ($null -ne $failure) { throw $failure }
    if ($cleanup.status -ne 'CLEANED') { throw "CLEANUP $($cleanup.status): $($cleanup.reason)" }
    if ($unreadableInputs.Count -gt 0) { throw ("INPUT_IDENTITY_UNREADABLE: " + ($unreadableInputs -join ', ')) }
    if ($null -eq $inputFence -or -not $inputFence.stable) {
        throw ("SOURCE_DRIFT: " + (@($inputFence.drifted) -join ', '))
    }
    if (-not $resultWrite.ok) { throw ("RESULT_WRITE: " + $resultWrite.error) }
    throw ("RUN NOT ACCEPTED: " + ($finalDisposition.reasons -join ', '))
}
exit 0
