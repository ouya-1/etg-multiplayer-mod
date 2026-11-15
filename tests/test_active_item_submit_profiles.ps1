param(
    [switch]$ExpectRed,
    [switch]$NoMutation,
    [switch]$SafetyPath,
    [string]$ResultPathOverride,
    [string]$ResultBaseOverride,
    [string]$Label = 'c15-submit',
    [int]$ExtractTimeoutMs = 180000,
    [int]$CompileTimeoutMs = 300000,
    [int]$RunTimeoutMs = 120000,
    [int]$DrainMs = 15000
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# =============================================================================================
# C15 / issue #6: source-bound audit of the real submission entry (SubmitActiveProfile) and the
# eleven profile prefixes that call it.  The runner reuses the audited C14 skeleton (GUID Temp gate,
# child gate, three independent guarantees, CreateNew result, fence, verified cleanup) plus arity
# selection for the three same-named overloads, which the shared extractor refuses by design.
#
# This revision audits the runner's OWN execution path.  Four hard defects made the candidate unable
# to ever report success; each is fixed narrowly instead of rewriting the skeleton:
#   D1  `$pinProblems += (<bool>)` appended an element even when the boolean was false, so the wire
#       pin threw `WIRE_PIN: ... False` on every non-SafetyPath run.
#   D2  `$hasFailure`, `$extractIdentity` and other cross-branch values were never initialised.  Under
#       `Set-StrictMode -Version Latest` the finally block threw on -SafetyPath and on every failure
#       before the case loop: no receipt was written, and the exit was an unhandled StrictMode error
#       instead of `RUN: <disposition>`.
#   D3  The shared extractor writes its identity to `<Out>.identity.json` and prints nothing, so
#       `| ConvertFrom-Json` produced `$null`: the member-span evidence never reached the receipt.
#   D4  Cleanup called `Get-TreeBytes` after `Directory.Delete`; a missing path makes Get-ChildItem
#       throw, so a fully cleaned run was always recorded as `cleanup-PARTIAL` and could never pass.
#
# Child processes are no longer launched with `&`.  Every child (extractor host, csc, case binary) is
# started through .NET Process, registered at Start with PID + StartTime + launched-image hash, waited
# on with a bound, and re-checked by identity.  A timeout, an output-drain timeout, a still-running
# child, an unreadable child record or an unreadable pre-existing baseline is a fence failure: it
# forbids deletion and forbids a clean exit.  A vanished PID is never accepted as proof on its own.
#
# Usage (do not run without the coordinator's permission):
#   & tests\test_active_item_submit_profiles.ps1 -Label c15-audit
#   & tests\test_active_item_submit_profiles.ps1 -SafetyPath -Label c15-safety
#   & tests\test_active_item_submit_profiles.ps1 -NoMutation -Label c15-current
# =============================================================================================

if ($PSVersionTable.PSVersion.Major -lt 7) {
    throw ("HOST: PowerShell 7 is required (running {0}); ProcessStartInfo.ArgumentList and the" +
        " byte-exact receipt contract are not available on Windows PowerShell 5.1." -f $PSVersionTable.PSVersion)
}
if ($Label -cnotmatch '^[a-z0-9][a-z0-9-]{0,31}$') {
    throw "LABEL: '$Label' is not a safe label; the result directory name is built from it."
}
foreach ($pair in @(@('ExtractTimeoutMs', $ExtractTimeoutMs), @('CompileTimeoutMs', $CompileTimeoutMs),
    @('RunTimeoutMs', $RunTimeoutMs), @('DrainMs', $DrainMs))) {
    if ($pair[1] -le 0 -or $pair[1] -gt 3600000) { throw ("TIMEOUT: {0}={1} is out of range" -f $pair[0], $pair[1]) }
}

$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$product = Join-Path $project 'src\EtgMultiplayerActiveEffects.cs'
$fixture = Join-Path $project 'tests\ActiveItemSubmitProfileTests.cs'
$extractor = Join-Path $project 'tools\extract_product_members.ps1'
$roslynDir = Join-Path $project 'tools\sync_audit\bin\Debug\net8.0'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$systemDll = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll'
$systemCore = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Core.dll'
$pwshHost = (Get-Process -Id $PID).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP)
$localRoot = Join-Path $project 'local\issue6-active-submit-20261013'
$scratchPattern = '^etgm-issue6-active-submit-[0-9a-f]{32}$'

# ---- state: every value the finally block reads exists before the try --------------------------
$registeredChildren = @()
$childTimeouts = 0
$childDrainTimeouts = 0
$childKillFailures = 0
$childIdentityFailures = @()
$childStateProblems = @()
$snapshotIdentityFence = @()

function Get-Identity([string]$path) {
    $item = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
    if ($null -eq $item) { return [ordered]@{ path = $path; exists = $false; sha256 = $null; bytes = $null } }
    return [ordered]@{ path = $path; exists = $true; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash; bytes = $item.Length }
}

function Write-NewTextFile([string]$path, [string]$text) {
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes($text)
    $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None, 4096, [IO.FileOptions]::WriteThrough)
    try {
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
}

function Test-PlainAncestors([string]$path) {
    $problems = @()
    # The path itself is part of the chain: a reparse point at the target is the same refusal as a
    # reparse ancestor (defect F5 of the review).
    $self = [IO.DirectoryInfo]::new([IO.Path]::GetFullPath($path))
    if ($self.Exists -and (($self.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)) { $problems += "reparse-self: $($self.FullName)" }
    $current = [IO.Path]::GetFullPath($path)
    while ($true) {
        $parent = [IO.Directory]::GetParent($current)
        if ($null -eq $parent) { break }
        $current = $parent.FullName
        $info = [IO.DirectoryInfo]::new($current)
        if ($info.Exists -and (($info.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)) {
            $problems += "reparse-ancestor: $current"
        }
    }
    return $problems
}

function Test-SubtreePlain([string]$path) {
    $problems = @()
    if (-not (Test-Path -LiteralPath $path)) { return $problems }
    $root = [IO.DirectoryInfo]::new($path)
    if (($root.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { $problems += "reparse-self: $path" }
    foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($path, '*', [IO.SearchOption]::AllDirectories)) {
        $info = [IO.FileInfo]::new($entry)
        $attributes = if ($info.Exists) { $info.Attributes } else { ([IO.DirectoryInfo]::new($entry)).Attributes }
        if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { $problems += "reparse-child: $entry" }
    }
    return $problems
}

function Test-NoLiveConsumers([string]$path) {
    # A recursive delete is refused unless the live process table can be read and shows no consumer
    # of this path.  A failed scan is BLOCKED, never "no consumers" (defect F4b).
    try { $table = @(Get-CimInstance Win32_Process -ErrorAction Stop) }
    catch { return [ordered]@{ ok = $false; reason = 'scan-failed: ' + $_.Exception.Message } }
    $hits = @($table | Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
    if ($hits.Count -gt 0) {
        $names = @($hits | ForEach-Object { "$($_.ProcessId):$($_.Name)" })
        return [ordered]@{ ok = $false; reason = 'consumers: ' + ($names -join ',') }
    }
    return [ordered]@{ ok = $true; reason = $null }
}

# Zero-write identity of a refused target: a file is hashed, a directory is described by a listing
# digest, and a path that did not exist must still not exist at the end of the run (defect F5).
function Get-PathIdentity([string]$path) {
    $full = [IO.Path]::GetFullPath($path)
    if (-not (Test-Path -LiteralPath $full)) { return [ordered]@{ path = $full; existed = $false; sha256 = $null; bytes = $null; entries = $null } }
    $item = Get-Item -LiteralPath $full -Force
    if (-not $item.PSIsContainer) {
        return [ordered]@{ path = $full; existed = $true; sha256 = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash; bytes = $item.Length; entries = $null }
    }
    $files = @(Get-ChildItem -LiteralPath $full -Recurse -File -ErrorAction Stop)
    $listing = (($files | ForEach-Object { $_.FullName.Substring($full.Length) + ':' + $_.Length } | Sort-Object) -join '|')
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $digest = [BitConverter]::ToString($sha.ComputeHash([Text.UTF8Encoding]::new($false).GetBytes($listing))).Replace('-', '') }
    finally { $sha.Dispose() }
    return [ordered]@{ path = $full; existed = $true; sha256 = $digest; bytes = ($files | Measure-Object Length -Sum).Sum; entries = $files.Count }
}

# Containment has to compare whole path segments: a bare StartsWith accepts a sibling such as
# "<tempRoot>-sibling", which is not under the root at all (review F5 follow-up).
function Test-UnderRoot([string]$path, [string]$root) {
    $full = [IO.Path]::GetFullPath($path).TrimEnd('\')
    $canonicalRoot = [IO.Path]::GetFullPath($root).TrimEnd('\')
    return ($full -ceq $canonicalRoot -or $full.StartsWith($canonicalRoot + '\', [StringComparison]::OrdinalIgnoreCase))
}

# A result target is written only when it is canonical, does not exist at all, has no reparse point
# in itself or its ancestors, and (for the override/emergency form) lives under the temp root.  An
# existing directory is refused instead of being tested for "is there already a result.json" (F5).
function Test-ResultTarget([string]$path) {
    $problems = @()
    $full = [IO.Path]::GetFullPath($path)
    if ($full -cne $path) { $problems += 'path-not-canonical' }
    if (Test-Path -LiteralPath $full) { $problems += 'already-exists' }
    $problems += @(Test-PlainAncestors $full)
    if (-not (Test-UnderRoot $full $tempRoot)) { $problems += 'not-under-temp' }
    return $problems
}

function Get-ScratchGateProblems([string]$path) {
    $problems = @()
    $full = [IO.Path]::GetFullPath($path)
    $parent = [IO.Directory]::GetParent($full)
    if ($null -eq $parent -or $parent.FullName.TrimEnd('\') -cne $tempRoot.TrimEnd('\')) { $problems += 'not-a-temp-child' }
    # The pattern is anchored (^...$), so it has to be matched against the leaf name: matching the
    # full path made every real scratch child fail as 'unexpected-name' (defect D6 of the candidate).
    if ([IO.Path]::GetFileName($full) -cnotmatch $scratchPattern) { $problems += 'unexpected-name' }
    $problems += @(Test-PlainAncestors $full)
    return $problems
}

function Test-TempGate([string]$path, [string]$namePattern) {
    $problems = @()
    $full = [IO.Path]::GetFullPath($path)
    $parent = [IO.Directory]::GetParent($full)
    if ($null -eq $parent -or $parent.FullName.TrimEnd('\') -cne $tempRoot.TrimEnd('\')) { $problems += 'not-a-temp-child' }
    if ([IO.Path]::GetFileName($full) -cnotmatch $namePattern) { $problems += 'unexpected-name' }
    if (Test-Path -LiteralPath $full) { $problems += 'already-exists' }
    $problems += @(Test-PlainAncestors $full)
    return $problems
}

# ---- child identity: registered at Start, never inferred from a vanished PID -------------------
# A record is complete only when every identifying field could be read.  A failed image hash is its
# own problem rather than being folded into the command-line flag, so "hash could not be taken" can
# never be read as "the process was already gone".
function New-ChildRecord($row, [string]$root, [int]$depth) {
    $errors = @()
    $commandLine = $null
    try { $commandLine = $row.CommandLine } catch { $errors += 'commandLine-threw' }
    if ($null -eq $commandLine) { $errors += 'commandLine-unreadable' }
    $creationUtc = $null
    try {
        if ($row.CreationDate) { $creationUtc = ([datetime]$row.CreationDate).ToUniversalTime().ToString('o') }
    } catch { $errors += 'creation-threw' }
    if (-not $creationUtc) { $errors += 'creation-unreadable' }
    $imagePath = $null
    try { $imagePath = (Get-Process -Id ([int]$row.ProcessId) -ErrorAction Stop).Path } catch { $errors += 'image-path-unreadable' }
    if (-not $imagePath -and $errors -notcontains 'image-path-unreadable') { $errors += 'image-path-missing' }
    $imageSha = $null
    if ($imagePath) {
        try { $imageSha = (Get-FileHash -LiteralPath $imagePath -Algorithm SHA256 -ErrorAction Stop).Hash }
        catch { $errors += 'image-hash-failed' }
    }
    return [ordered]@{
        pid = [int]$row.ProcessId; name = $row.Name; parentPid = [int]$row.ParentProcessId; depth = $depth
        creationUtc = $creationUtc; imagePath = $imagePath; imageSha256 = $imageSha
        commandLineReadable = [bool]($null -ne $commandLine)
        commandLineLength = if ($null -ne $commandLine) { $commandLine.Length } else { $null }
        referencesRoot = [bool]($null -ne $commandLine -and $commandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0)
        identityErrors = $errors
    }
}

# Descendants are walked through the live parent chain (depth-bounded).  A child whose intermediate
# parent already exited is not reachable this way; that limit is exactly why a timeout or a drained
# stream forbids deletion instead of being excused by a vanished PID.
function Get-ProcessSnapshot([int]$rootPid, [string]$root) {
    $rows = @()
    # Fail-closed: a refused scan must never be readable as "no children".  SilentlyContinue turned a
    # scan denial into an empty table, which could excuse a delete or a green fence (defect F3a).
    try { $table = @(Get-CimInstance Win32_Process -ErrorAction Stop) }
    catch { throw ("CHILD-SCAN: the process table is unreadable: " + $_.Exception.Message) }
    $byParent = @{}
    foreach ($row in $table) {
        $key = [int]$row.ParentProcessId
        if (-not $byParent.ContainsKey($key)) { $byParent[$key] = [Collections.Generic.List[object]]::new() }
        $byParent[$key].Add($row)
    }
    $seen = @{}
    $seen[[int]$rootPid] = $true
    $queue = [Collections.Generic.Queue[object]]::new()
    $queue.Enqueue([ordered]@{ pid = [int]$rootPid; depth = 0 })
    while ($queue.Count -gt 0) {
        $node = $queue.Dequeue()
        if ([int]$node.depth -ge 6) { continue }
        if (-not $byParent.ContainsKey([int]$node.pid)) { continue }
        foreach ($child in $byParent[[int]$node.pid]) {
            $childPid = [int]$child.ProcessId
            if ($seen.ContainsKey($childPid)) { continue }
            $seen[$childPid] = $true
            $rows += (New-ChildRecord $child $root ([int]$node.depth + 1))
            $queue.Enqueue([ordered]@{ pid = $childPid; depth = [int]$node.depth + 1 })
        }
    }
    return $rows
}

function Get-RecordProblems($record) {
    $problems = @()
    if ($null -eq $record) { return @('missing') }
    # Read through Get-RecordField: a missing field is a problem, never a strict-mode abort.
    $pidValue = Get-RecordField $record 'pid'
    $creationUtc = Get-RecordField $record 'creationUtc'
    $imagePath = Get-RecordField $record 'imagePath'
    $imageSha256 = Get-RecordField $record 'imageSha256'
    $commandLineReadable = Get-RecordField $record 'commandLineReadable'
    $referencesRoot = Get-RecordField $record 'referencesRoot'
    if (-not ($pidValue -is [int]) -or $pidValue -le 0) { $problems += 'pid' }
    if (-not ($creationUtc -is [string]) -or $creationUtc.Length -lt 10) { $problems += 'creationUtc' }
    if ($imagePath -isnot [string] -or -not $imagePath) { $problems += 'imagePath' }
    if ($imageSha256 -isnot [string] -or $imageSha256 -cnotmatch '^[0-9A-Fa-f]{64}$') { $problems += 'imageSha256' }
    if ($commandLineReadable -isnot [bool] -or -not $commandLineReadable) { $problems += 'commandLineReadable' }
    if ($referencesRoot -isnot [bool]) { $problems += 'referencesRoot' }
    return $problems
}

function Test-ChildRecord($record) { return Get-RecordProblems $record }

function Test-SameStart([string]$left, [string]$right) {
    if (-not $left -or -not $right) { return $false }
    try { return ([Math]::Abs((([datetime]$left) - ([datetime]$right)).TotalSeconds) -le 2.0) } catch { return $false }
}

# The independent identity fence: an incomplete record in *either* snapshot is a fence failure, even
# when it belongs to the pre-existing baseline that no after-record ever pairs with.
function Get-SnapshotFenceProblems($before, $after) {
    $problems = @()
    foreach ($record in (@($before) + @($after))) {
        $recordProblems = @(Get-RecordProblems $record)
        if ($recordProblems.Count -gt 0) {
            $problems += ("pid={0}[{1}] depth={2}: {3}" -f (Get-RecordField $record 'pid' 'UNKNOWN'), (Get-RecordField $record 'name' 'UNKNOWN'), (Get-RecordField $record 'depth' 'UNKNOWN'), ($recordProblems -join ','))
        }
    }
    return $problems
}

function Test-ChildGate($before, $after, [string]$root) {
    $unknown = @(); $referencing = @(); $matched = @()
    foreach ($record in $after) {
        $problems = @(Get-RecordProblems $record)
        if ($problems.Count -gt 0) { $unknown += "$(Get-RecordField $record 'pid' 'UNKNOWN')[$(Get-RecordField $record 'name' 'UNKNOWN')]: $($problems -join ',')"; continue }
        if (Get-RecordField $record 'referencesRoot') { $referencing += Get-RecordField $record 'pid' 'UNKNOWN'; continue }
        $base = @($before | Where-Object {
            [int](Get-RecordField $_ 'pid' -1) -eq [int](Get-RecordField $record 'pid' -2) -and
            (Get-RecordField $_ 'creationUtc') -ceq (Get-RecordField $record 'creationUtc') -and
            (Get-RecordField $_ 'imagePath') -ceq (Get-RecordField $record 'imagePath') -and
            (Get-RecordField $_ 'imageSha256') -ceq (Get-RecordField $record 'imageSha256') -and
            @(Get-RecordProblems $_).Count -eq 0 })
        if ($base.Count -ne 1) { $unknown += "$(Get-RecordField $record 'pid' 'UNKNOWN')[$(Get-RecordField $record 'name' 'UNKNOWN')]: not-a-known-baseline-process"; continue }
        $matched += Get-RecordField $record 'pid' 'UNKNOWN'
    }
    # An empty array returned from a function collapses to $null, and `$null.Count` throws under
    # Set-StrictMode -Version Latest, so every array-returning helper is captured through @(...).
    $fence = @(Get-SnapshotFenceProblems $before $after)
    return [ordered]@{ unknown = $unknown; referencingRoot = $referencing; matchedBaseline = $matched
        identityFence = $fence
        allowed = ($unknown.Count -eq 0 -and $referencing.Count -eq 0 -and $fence.Count -eq 0) }
}

# ---- child launcher: PID + StartTime are registered the moment the child exists -----------------
function New-TrackedChild([string]$file, [string[]]$arguments, [string]$workingDirectory, [int]$timeoutMs) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    if (-not $info.PSObject.Properties['ArgumentList']) {
        throw 'HOST: ProcessStartInfo.ArgumentList is unavailable; this runner requires PowerShell 7.'
    }
    $info.FileName = $file
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.WorkingDirectory = $workingDirectory
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.UTF8Encoding]::new($false)
    $info.StandardErrorEncoding = [Text.UTF8Encoding]::new($false)
    foreach ($argument in $arguments) { $null = $info.ArgumentList.Add($argument) }
    $launchedImage = Get-Identity $file
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    if (-not $process.Start()) { throw "CHILD: $file refused to start" }
    # Registered the instant the child exists, before any stream reader or metadata read: an exception
    # inside ReadToEndAsync or StartTime must not be able to erase the fact that this PID ran (F3b).
    $child = [ordered]@{
        record = [ordered]@{
            tool = [IO.Path]::GetFileName($file); image = $file; launchedImage = $launchedImage
            pid = [int]$process.Id; startUtc = $null
            registeredAtUtc = (Get-Date).ToUniversalTime().ToString('o')
            exit = $null; exitSignal = 'running'; timeout = $false; killed = $false; drainTimeout = $false
            timeoutMs = $timeoutMs; terminalHasExited = $null; terminalExitCode = $null
            stdoutEof = $false; stderrEof = $false; stdoutBytes = 0; stderrBytes = 0; error = $null
        }
        process = $process; timeoutMs = $timeoutMs
        out = $null; err = $null
        exit = $null; exitSignal = 'running'; timeout = $false; drainTimeout = $false; killed = $false
        outText = ''; errText = ''
    }
    $script:registeredChildren += $child
    try { $child.record.startUtc = $process.StartTime.ToUniversalTime().ToString('o') }
    catch { $script:childIdentityFailures += "pid=$($process.Id): start-time unreadable" }
    try {
        $child.out = $process.StandardOutput.ReadToEndAsync()
        $child.err = $process.StandardError.ReadToEndAsync()
    } catch {
        $child.record.error = 'stream-reader: ' + $_.Exception.Message
        $script:childIdentityFailures += "pid=$($process.Id): stream-reader-unavailable"
    }
    return $child
}

function Complete-TrackedChild($child, [int]$drainMs) {
    $exited = $false
    try { $exited = $child.process.WaitForExit([int]$child.timeoutMs) } catch { $exited = $false }
    if ($exited) {
        try { $child.exit = [int]$child.process.ExitCode; $child.exitSignal = 'exited' }
        catch { $child.exit = $null; $child.exitSignal = 'exit-code-unreadable' }
    } else {
        $child.timeout = $true
        $child.exitSignal = 'timeout'
        $script:childTimeouts++
        try { $null = $child.process.Kill($true); $child.killed = $true } catch { $script:childKillFailures++ }
        try { $null = $child.process.WaitForExit(5000) } catch { }
    }
    foreach ($stream in @('out', 'err')) {
        $task = $child[$stream]
        if ($null -eq $task) { continue }
        $drained = $false
        try { $drained = $task.Wait($drainMs) } catch { $drained = $false }
        if (-not $drained) { $child.drainTimeout = $true; $script:childDrainTimeouts++ }
        if ($task.IsCompleted -and -not $task.IsFaulted) {
            $text = ''
            try { $text = [string]$task.Result } catch { $text = '' }
            if ($stream -ceq 'out') { $child.outText = $text } else { $child.errText = $text }
        }
    }
    # Every judgement a later reader needs goes into the receipt record, because the scratch tree and
    # these streams are deleted before the receipt is written (defect F6).
    $record = $child.record
    $record.exit = $child.exit; $record.exitSignal = $child.exitSignal
    $record.timeout = $child.timeout; $record.killed = $child.killed; $record.drainTimeout = $child.drainTimeout
    try { $record.terminalHasExited = [bool]$child.process.HasExited } catch { $record.terminalHasExited = $null }
    if ($null -ne $child.exit) { $record.terminalExitCode = [int]$child.exit }
    $record.stdoutEof = [bool]($null -ne $child.out -and $child.out.IsCompleted -and -not $child.out.IsFaulted)
    $record.stderrEof = [bool]($null -ne $child.err -and $child.err.IsCompleted -and -not $child.err.IsFaulted)
    $record.stdoutBytes = [int]$child.outText.Length; $record.stderrBytes = [int]$child.errText.Length
}

# Missing fields are read as unknown/refused, never as "fine": under Set-StrictMode -Version Latest a
# missing key on a dictionary throws PropertyNotFoundException, so a synthetic record used by a
# zero-file control would otherwise abort the whole static run (review F3 follow-up).
function Get-RecordField($record, [string]$name, $fallback = $null) {
    if ($null -eq $record) { return $fallback }
    if ($record -is [Collections.IDictionary]) {
        if ($record.Contains($name)) { return $record[$name] }
        return $fallback
    }
    $property = $record.PSObject.Properties[$name]
    if ($null -eq $property) { return $fallback }
    return $property.Value
}

# A registered child that is still running, whose identity no longer matches, whose exit code could
# not be read, that timed out, or whose output never drained leaves the child state unproven.
function Get-RegisteredChildProblems($child, $after) {
    $problems = @()
    $record = Get-RecordField $child 'record'
    $pidValue = [int](Get-RecordField $record 'pid' 0)
    $startUtc = Get-RecordField $record 'startUtc'
    if (-not $startUtc) { $problems += "pid=$pidValue : start-time-unregistered" }
    $process = Get-RecordField $child 'process'
    $exited = $null
    if ($null -eq $process) { $problems += "pid=$pidValue : process-handle-missing" }
    else { try { $exited = [bool]$process.HasExited } catch { $problems += "pid=$pidValue : has-exited-unreadable" } }
    if ($exited -eq $false) {
        $live = @($after | Where-Object { [int](Get-RecordField $_ 'pid' -1) -eq $pidValue -and (Test-SameStart (Get-RecordField $_ 'creationUtc') $startUtc) })
        if ($live.Count -eq 1) { $problems += "pid=$pidValue : still-running (identity confirmed in the cleanup snapshot)" }
        else { $problems += "pid=$pidValue : still-running and not identifiable in the cleanup snapshot" }
    }
    $timeout = [bool](Get-RecordField $child 'timeout' $false)
    $drainTimeout = [bool](Get-RecordField $child 'drainTimeout' $false)
    $exit = Get-RecordField $child 'exit'
    $exitSignal = Get-RecordField $child 'exitSignal' 'unregistered'
    $timeoutMs = Get-RecordField $child 'timeoutMs' 'UNKNOWN'
    if ($timeout) { $problems += "pid=$pidValue : timeout after ${timeoutMs}ms (killed=$(Get-RecordField $child 'killed' 'UNKNOWN'))" }
    if ($drainTimeout) { $problems += "pid=$pidValue : output-drain-timeout" }
    if ($null -eq $exit -and -not $timeout) { $problems += "pid=$pidValue : exit-code-unreadable ($exitSignal)" }
    $stdoutEof = Get-RecordField $record 'stdoutEof'
    $stderrEof = Get-RecordField $record 'stderrEof'
    if ($stdoutEof -ne $true -or $stderrEof -ne $true) { $problems += "pid=$pidValue : output-streams-not-drained (stdoutEof=$stdoutEof stderrEof=$stderrEof)" }
    $terminal = Get-RecordField $record 'terminalHasExited'
    if ($null -eq $terminal) { $problems += "pid=$pidValue : terminal-state-unregistered" }
    elseif ($terminal -eq $false) { $problems += "pid=$pidValue : terminal-state-still-running" }
    $childError = Get-RecordField $record 'error'
    if ($childError) { $problems += "pid=$pidValue : child-error ($childError)" }
    return $problems
}

# Every synthetic record shape the control battery feeds to a reader is fed to the real readers here,
# so a field a reader needs but a control omits fails a control instead of aborting the static run.
function Test-ControlRecordShapes {
    $problems = @()
    $minimal = [ordered]@{ record = [ordered]@{ pid = 11; startUtc = '2026-10-13T00:00:00Z' }; process = $null; timeout = $true; drainTimeout = $false; killed = $true; exit = $null; exitSignal = 'timeout'; timeoutMs = 10 }
    $minimal2 = [ordered]@{ record = [ordered]@{ pid = 12; startUtc = $null }; process = $null; timeout = $false; drainTimeout = $false; killed = $false; exit = $null; exitSignal = 'running'; timeoutMs = 10 }
    foreach ($case in @([ordered]@{ name = 'timeout-minimal'; child = $minimal }, [ordered]@{ name = 'no-start-minimal'; child = $minimal2 })) {
        try {
            $found = @(Get-RegisteredChildProblems $case.child @())
            if ($found.Count -eq 0) { $problems += ($case.name + ': not-unproven') }
        } catch { $problems += ($case.name + ': threw ' + $_.Exception.Message) }
    }
    foreach ($shape in @(
        [ordered]@{ pid = 7; name = 'x'; depth = 1; creationUtc = '2026-10-13T00:00:00Z'; imagePath = 'C:\x.exe'; imageSha256 = ('A' * 64); commandLineReadable = $true; commandLineLength = 3; referencesRoot = $false },
        [ordered]@{ pid = 5; creationUtc = '2026-10-13T00:00:00Z'; imagePath = 'C:\x.exe'; imageSha256 = ('A' * 64); commandLineReadable = $false; referencesRoot = $false },
        [ordered]@{ pid = 6; creationUtc = '2026-10-13T00:00:00Z'; imagePath = 'C:\x.exe'; imageSha256 = $null; commandLineReadable = $true; referencesRoot = $false },
        [ordered]@{ pid = 10; name = 'b'; depth = 1; creationUtc = '2026-10-13T00:00:00Z'; imagePath = $null; imageSha256 = $null; commandLineReadable = $false; commandLineLength = $null; referencesRoot = $false })) {
        try {
            $null = @(Test-ChildRecord $shape)
            $null = @(Get-RecordProblems $shape)
            $null = @(Test-ChildGate @($shape) @($shape) 'C:\root')
        } catch { $problems += ('child-record-shape: threw ' + $_.Exception.Message) }
    }
    try { $null = @(Test-ChildGate $null @() 'C:\root') } catch { $problems += ('null-child-gate: threw ' + $_.Exception.Message) }
    try { $null = @(Test-ChildRecord $null) } catch { $problems += ('null-child-record: threw ' + $_.Exception.Message) }
    try { $null = @(Get-RecordProblems $null) } catch { $problems += ('null-record-problems: threw ' + $_.Exception.Message) }
    return $problems
}

# ---- exit policy: one place decides, and every unproven state is non-clean ----------------------
function Get-RunExitDisposition([bool]$hasFailure, [string]$cleanupStatus, [int]$unreadableCount,
    [bool]$fenceStable, [bool]$resultWritten, [bool]$safetyFailed, [int]$childFenceCount = 0,
    [int]$childStateCount = 0, [bool]$receiptVerified = $true, [bool]$refusedPathIntact = $true,
    [bool]$noScratchMode = $false, [bool]$sourceStable = $true) {
    if ($hasFailure -or $safetyFailed) { return 'failure' }
    if ($noScratchMode) {
        # A static run creates nothing; "NOT_CREATED" is legal only there, and any other cleanup state
        # means the static mode really created something (defect F2 of the review).
        if ($cleanupStatus -cne 'NOT_CREATED') { return 'created-state-in-static-mode' }
    } elseif ($cleanupStatus -ne 'CLEANED') { return 'cleanup-' + $cleanupStatus }
    if ($unreadableCount -gt 0) { return 'unreadable-identity' }
    if (-not $fenceStable) { return 'fence-drift' }
    if (-not $sourceStable) { return 'source-drift' }
    if ($childFenceCount -gt 0) { return 'child-identity-fence' }
    if ($childStateCount -gt 0) { return 'child-state-unproven' }
    if (-not $refusedPathIntact) { return 'refused-path-written' }
    if (-not $resultWritten) { return 'result-not-written' }
    if (-not $receiptVerified) { return 'receipt-unverified' }
    return 'clean'
}

# The tail decision is one pure function so the zero-file controls exercise the real completion rule
# instead of a stand-in helper: safety and red modes must satisfy the same disposition a case run
# does, and an exit 0 is only reachable when this returns no problems (defect F2).
function Test-RunCompletion([string]$mode, [string]$outcome, [string]$disposition) {
    $problems = @()
    if ($mode -ceq 'safety') {
        if ($outcome -cne 'SAFETY_PATH_OK') { $problems += ('safety-outcome-' + $outcome) }
        if ($disposition -cne 'clean') { $problems += ('safety-disposition-' + $disposition) }
    } elseif ($mode -ceq 'red') {
        if ($outcome -cne 'RED_CONFIRMED') { $problems += ('red-outcome-' + $outcome) }
        if ($disposition -cne 'clean') { $problems += ('red-disposition-' + $disposition) }
    } elseif ($disposition -cne 'clean') { $problems += ('run-disposition-' + $disposition) }
    return $problems
}

function Get-TreeBytes([string]$path) {
    try {
        $items = @(Get-ChildItem -LiteralPath $path -Recurse -File -ErrorAction Stop)
        return [ordered]@{ ok = $true; bytes = ($items | Measure-Object Length -Sum).Sum; error = $null }
    } catch { return [ordered]@{ ok = $false; bytes = $null; error = $_.Exception.Message } }
}

# Deleting is allowed only after the path itself, its ancestors and its subtree are re-verified in
# this same process.  Success is "the path is gone", never "a byte count of a path that still exists".
function Remove-VerifiedScratch([string]$path) {
    $problems = @()
    $verdict = [ordered]@{ status = 'BLOCKED'; problems = @(); beforeBytes = $null; afterBytes = $null; deletedBytes = $null }
    $full = [IO.Path]::GetFullPath($path)
    if ($full -cne $path) { $problems += 'path-not-canonical' }
    $item = Get-Item -LiteralPath $full -Force -ErrorAction SilentlyContinue
    if ($null -eq $item) { $problems += 'scratch-missing' }
    else {
        if ($item.FullName -cne $full) { $problems += 'path-identity-mismatch' }
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { $problems += 'reparse-self' }
    }
    $problems += @(Get-ScratchGateProblems $full)
    $problems += @(Test-SubtreePlain $full)
    if ($problems.Count -gt 0) { $verdict.problems = $problems; return $verdict }
    $consumers = Test-NoLiveConsumers $full
    if (-not $consumers.ok) { $verdict.problems = @('consumers-unproven: ' + $consumers.reason); return $verdict }
    $measureBefore = Get-TreeBytes $full
    if (-not $measureBefore.ok) { $verdict.problems = @('measure-before-failed: ' + $measureBefore.error); return $verdict }
    $verdict.beforeBytes = $measureBefore.bytes
    try { [IO.Directory]::Delete($full, $true) } catch {
        $verdict.problems = @('delete-failed: ' + $_.Exception.Message)
        return $verdict
    }
    if (Test-Path -LiteralPath $full) {
        $measureAfter = Get-TreeBytes $full
        $verdict.status = 'PARTIAL'
        $verdict.afterBytes = if ($measureAfter.ok) { $measureAfter.bytes } else { 'UNKNOWN' }
        $verdict.deletedBytes = $measureBefore.bytes - (if ($measureAfter.ok) { $measureAfter.bytes } else { 0 })
        $verdict.problems = @('path-still-exists-after-delete')
        return $verdict
    }
    $verdict.status = 'CLEANED'
    $verdict.afterBytes = 0
    $verdict.deletedBytes = $measureBefore.bytes
    return $verdict
}

function New-ExclusiveDirectory([string]$path) {
    $problems = @()
    $full = [IO.Path]::GetFullPath($path)
    if ($full -cne $path) { $problems += 'path-not-canonical' }
    if (Test-Path -LiteralPath $full) { $problems += 'already-exists' }
    $problems += @(Test-PlainAncestors $full)
    if ($problems.Count -gt 0) { return [ordered]@{ ok = $false; problems = $problems } }
    try { $null = New-Item -ItemType Directory -Path $full -ErrorAction Stop }
    catch { return [ordered]@{ ok = $false; problems = @('directory-refused: ' + $_.Exception.Message) } }
    if (-not (Test-Path -LiteralPath $full)) { return [ordered]@{ ok = $false; problems = @('directory-did-not-appear') } }
    return [ordered]@{ ok = $true; problems = @() }
}

# ---- arity selection for the three same-named overloads -------------------------------------
function Select-MembersByArity([string]$sourcePath, [hashtable]$wanted) {
    foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $roslynDir "$name.dll")
    }
    $text = [IO.File]::ReadAllText($sourcePath)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $root = $tree.GetRoot()
    $declarations = [Collections.Generic.List[string]]::new()
    $identity = @()
    foreach ($key in ($wanted.Keys | Sort-Object)) {
        $parts = $key -split '/'
        $name = $parts[0]; $arity = [int]$parts[1]
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $name -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
            @($_.ParameterList.Parameters).Count -eq $arity
        })
        if ($nodes.Count -ne 1) { throw "ARITY: expected one $name/$arity in $sourcePath; found $($nodes.Count)" }
        $node = $nodes[0]
        $declarations.Add($node.ToFullString())
        $identity += [ordered]@{
            source = $sourcePath; sha256 = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash
            member = $name; arity = $arity; start = $node.FullSpan.Start; length = $node.FullSpan.Length
            firstLine = $tree.GetLineSpan($node.Span).StartLinePosition.Line + 1
            lastLine = $tree.GetLineSpan($node.Span).EndLinePosition.Line + 1
        }
    }
    return [ordered]@{ text = ($declarations -join "`n"); identity = $identity }
}

# The extractor takes a hashtable and prints nothing, so the child runs a generated wrapper whose
# identity is recorded too: the member set is pinned by the wrapper SHA256, and the extractor's own
# identity JSON is read back from disk instead of from a pipeline that never carried it.
function New-ExtractionRunner([string]$path, [string]$extractorPath, [string]$sourceDir, [string]$outFile, $map) {
    if ($extractorPath.IndexOf("'") -ge 0 -or $sourceDir.IndexOf("'") -ge 0 -or $outFile.IndexOf("'") -ge 0) {
        throw 'EXTRACTION: a path contains a single quote; the generated wrapper cannot quote it safely.'
    }
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('$ErrorActionPreference = ''Stop''')
    $lines.Add("& '$extractorPath' -Source '$sourceDir' -Out '$outFile' -Members @{")
    foreach ($file in $map.Keys) {
        foreach ($name in $map[$file]) {
            if ($name -cnotmatch '^\??[A-Za-z_][A-Za-z0-9_]*$') { throw "EXTRACTION: '$name' is not a member name" }
        }
        $quoted = @($map[$file] | ForEach-Object { "'" + $_ + "'" })
        $lines.Add("    '$file' = @(" + ($quoted -join ', ') + ')')
    }
    $lines.Add('}')
    Write-NewTextFile $path (($lines -join "`n") + "`n")
}

function Get-CaseProof($built, [string[]]$targets) {
    $problems = @()
    if ($built.compileExit -ne 0) { $problems += "compile-exit=$($built.compileExit)" }
    if ($built.compileTimeout) { $problems += 'compile-timeout' }
    if ($built.compileDrainTimeout) { $problems += 'compile-drain-timeout' }
    if (-not $built.completed) { $problems += 'summary-missing-or-truncated' }
    if ($built.summaryFailures -ne $built.failedCases.Count) { $problems += "summary-count-mismatch($($built.summaryFailures)/$($built.failedCases.Count))" }
    if ($built.failedCases -contains 'harness-exception') { $problems += 'harness-exception' }
    if ($built.runExit -eq 0) { $problems += 'run-exit-zero' }
    if ($built.runTimeout) { $problems += 'run-timeout' }
    if ($built.runDrainTimeout) { $problems += 'run-drain-timeout' }
    foreach ($target in $targets) {
        if ($built.failedCases -notcontains $target) { $problems += ('target-not-failed: ' + $target) }
    }
    return [ordered]@{ proved = ($problems.Count -eq 0); problems = $problems }
}

# The case body is wrapped: a throw anywhere inside it still leaves a registered case record with
# the child identities and the error text, so deleting the scratch tree afterwards cannot lose the
# evidence of what ran (defect F6 of the review).
function Invoke-CaseChildren([string]$name, [string]$source, [string]$buildRoot) {
    $record = [ordered]@{
        name = $name; source = Get-Identity $source; compiler = $null; runner = $null; binary = $null
        compileExit = $null; compileSignal = 'not-run'; compileTimeout = $false; compileDrainTimeout = $false
        runExit = $null; runSignal = 'not-run'; runTimeout = $false; runDrainTimeout = $false
        completed = $false; summary = ''; summaryFailures = -1; failedCases = @(); failLines = @()
        error = $null; logTail = ''; targets = @()
    }
    try { $null = Invoke-CaseChildrenInner -name $name -source $source -buildRoot $buildRoot -record $record }
    catch {
        $record.error = 'case-threw: ' + $_.Exception.Message
        if ($record.runSignal -ceq 'not-run') { $record.runSignal = 'case-threw' }
    }
    $logPath = Join-Path $buildRoot "$name.log"
    if (Test-Path -LiteralPath $logPath) {
        try {
            $text = [IO.File]::ReadAllText($logPath)
            $record.logTail = if ($text.Length -gt 8000) { $text.Substring($text.Length - 8000) } else { $text }
        } catch { $record.logTail = '' }
    }
    return $record
}

function Invoke-CaseChildrenInner([string]$name, [string]$source, [string]$buildRoot, $record) {
    $exe = Join-Path $buildRoot "$name.exe"
    $compile = New-TrackedChild -file $csc -workingDirectory $project -timeoutMs $CompileTimeoutMs -arguments @(
        '-nologo', '-noconfig', '-utf8output', '-langversion:5', '-optimize+',
        ("-out:" + $exe), ("-r:" + $systemDll), ("-r:" + $systemCore), $source, $frozenFixture)
    Complete-TrackedChild $compile $DrainMs
    $record.compiler = $compile.record
    $record.compileExit = $compile.exit; $record.compileSignal = $compile.exitSignal
    $record.compileTimeout = $compile.timeout; $record.compileDrainTimeout = $compile.drainTimeout
    $outText = $compile.outText; $errText = $compile.errText
    if ($compile.exit -eq 0 -and -not $compile.timeout -and -not $compile.drainTimeout) {
        $record.binary = Get-Identity $exe
        $run = New-TrackedChild -file $exe -workingDirectory $buildRoot -timeoutMs $RunTimeoutMs -arguments @()
        Complete-TrackedChild $run $DrainMs
        $record.runner = $run.record
        $record.runExit = $run.exit; $record.runSignal = $run.exitSignal
        $record.runTimeout = $run.timeout; $record.runDrainTimeout = $run.drainTimeout
        $outText = $run.outText; $errText = $run.errText
    }
    $lines = @($outText -split "`r?`n" | Where-Object { $_.Trim().Length -gt 0 })
    $last = if ($lines.Count -gt 0) { $lines[$lines.Count - 1] } else { '' }
    if ($last -match '^SUMMARY checks=\d+ failures=\d+') {
        $record.completed = $true
        $record.summary = $last
        if ($last -match 'failures=(\d+)') { $record.summaryFailures = [int]$Matches[1] }
        if ($last -match 'failed=(.*)$') { $record.failedCases = @($Matches[1].Split(',') | Where-Object { $_ }) }
    }
    $record.failLines = @($outText -split "`r?`n" | Where-Object { $_ -like 'FAIL *' -or $_ -like 'HARNESS-EXCEPTION *' } |
        Select-Object -First 64 | ForEach-Object { if ($_.Length -gt 200) { $_.Substring(0, 200) } else { $_ } })
    $log = [Collections.Generic.List[string]]::new()
    $log.Add("case=$name source=$($record.source.path) sha256=$($record.source.sha256) bytes=$($record.source.bytes)")
    $log.Add("compiler=$($csc) sha256=$($compile.record.launchedImage.sha256) pid=$($compile.record.pid) startUtc=$($compile.record.startUtc)")
    $log.Add("compile exit=$($record.compileExit) signal=$($record.compileSignal) timeout=$($record.compileTimeout) drainTimeout=$($record.compileDrainTimeout)")
    $log.Add("run exit=$($record.runExit) signal=$($record.runSignal) timeout=$($record.runTimeout) drainTimeout=$($record.runDrainTimeout) completed=$($record.completed)")
    $log.Add('--- stdout ---'); $log.Add($outText)
    $log.Add('--- stderr ---'); $log.Add($errText)
    Write-NewTextFile (Join-Path $buildRoot "$name.log") (($log -join "`n") + "`n")
    return
}

$result = [ordered]@{
    schema = 2; label = $Label; mode = 'submit-profile-audit'; expectRed = [bool]$ExpectRed
    utc = (Get-Date).ToUniversalTime().ToString('o'); ps = $PSVersionTable.PSVersion.ToString()
    project = $project; host = [ordered]@{ pwsh = $pwshHost; pid = $PID; tempRoot = $tempRoot }
    runner = [ordered]@{ path = $PSCommandPath; schema = 2 }
    receiptContract = @('CreateNew', 'WriteThrough', 'Flush(true)', 'read-back-verified')
}
$failure = $null; $outcome = 'FAILED'; $outRefusal = $null; $refusedOverride = $null; $emergencyDir = $null
$cases = @(); $redControl = @(); $mutation = @(); $safetyControls = @(); $controls = 0
$inputs = @(); $fenceStable = $true; $resultWritten = $false; $resultWriteError = $null
$scratch = $null; $build = $null; $before = @(); $cleanup = [ordered]@{ status = 'NOT_CREATED' }; $unreadable = 0
$hasFailure = $false; $selected = $null; $extractIdentity = $null; $extraction = $null
$memberText = ''; $current = $null; $memberMap = $null; $memberCount = 0
$refusedIdentity = $null; $refusedPathIntact = $true; $writeDir = $null; $receiptWritten = $false
$scratchCreated = $false; $scratchGateProblems = @(); $sourceStable = $true; $frozen = $null
$receipt = [ordered]@{ path = $null; verifyPath = $null; verifyWritten = $false; verified = $false
    readBackBytes = $null; readBackSha256 = $null; parses = $false; textExact = $false; bytesExact = $false; error = $null }

$memberMap = [ordered]@{
    'EtgMultiplayerActiveEffects.cs' = @(
        'MsgActiveItemUse', 'ActiveItemUseDatagramSize', 'ActiveItemProfileOffset',
        'ActiveProfileStrike', 'ActiveProfileGoopCircle', 'ActiveProfileGoopLine', 'ActiveProfileRadialControl',
        'ActiveProfileShield', 'ActiveProfileHeal', 'ActiveProfileEscape', 'ActiveProfileSummon',
        'ActiveProfileRoomObject', 'ActiveProfileEscapeRope', 'ActiveProfileCorpseBlast',
        'ActiveItemRequestFlagsOffset', 'CorpseBlastRequestShoot', 'CorpseBlastRequestShield',
        'ActiveItemRetryInterval', 'ActiveItemGiveUpSeconds', 'ActiveItemHealKeyCapacity',
        'activeItemUseSent', 'activeItemUseInvalid', 'activeItemStrikeSuppressed', 'activeItemHealApplied',
        'activeItemUseLast', 'activeItemUseOrdinal', 'activeItemHealAppliedKeys', 'activeItemPending',
        'lastActiveItemRequestPacket', 'lastActiveItemRequestByProfile', 'PendingActiveItemRequest',
        'ActiveItemStrikePrefix', 'ActiveItemGoopCirclePrefix', 'ActiveItemGoopLinePrefix',
        'ActiveItemRadialControlPrefix', 'ActiveItemShieldPrefix', 'ActiveItemHealPrefix',
        'ActiveItemEscapePrefix', 'ActiveItemSummonPrefix', 'ActiveItemCorpseBlastPrefix',
        'ActiveItemRoomObjectPrefix', 'RoomObjectPlacementPoint', 'ActiveItemEscapeRopePrefix',
        'LocalOwnerForActiveItem', 'IsManagedActiveProfile', 'SummonEntityPrefab', 'AnyCorpseInUserRoom',
        'ActiveItemHealKey', 'MarkActiveItemHealApplied', 'SendActiveItemRequest', 'BuildActiveItemRequest')
    'EtgMultiplayerFriendshipCookie.cs' = @('ActiveProfileRevive')
    'EtgMultiplayerTeleporterPrototype.cs' = @('TeleporterSynergy', 'TeleporterInCombat', 'TeleporterUse', 'teleporterUses')
    'EtgMultiplayerMod.cs' = @('Magic')
    'EtgMultiplayerCombat.cs' = @('IsFinite')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
}
foreach ($file in $memberMap.Keys) { $memberCount += @($memberMap[$file]).Count }

try {
    # ---- inputs: every source and tool this run depends on ---------------------------------
    $inputPaths = @($product, $fixture, $PSCommandPath, $extractor, $csc, $systemDll, $systemCore, $pwshHost,
        (Join-Path $roslynDir 'Microsoft.CodeAnalysis.dll'), (Join-Path $roslynDir 'Microsoft.CodeAnalysis.CSharp.dll'),
        (Join-Path $project 'src\EtgMultiplayerMod.cs'), (Join-Path $project 'src\EtgMultiplayerCombat.cs'),
        (Join-Path $project 'src\EtgMultiplayerFriendshipCookie.cs'),
        (Join-Path $project 'src\EtgMultiplayerTeleporterPrototype.cs'),
        (Join-Path $project 'src\EtgMultiplayerIdentity.cs'), (Join-Path $project 'src\EtgMultiplayerProtocol.cs'))
    $inputs = @($inputPaths | ForEach-Object { Get-Identity $_ })
    $unreadable = @($inputs | Where-Object { -not $_.exists }).Count
    if ($unreadable -gt 0) { throw "INPUTS: $unreadable input(s) missing" }

    if ($SafetyPath) {
        # ---- static controls only: no compilation, no fixture execution, no child process ---
        $tempProbe = Join-Path $tempRoot ('etgm-issue6-active-submit-' + [guid]::NewGuid().ToString('N'))
        $problems = @(Test-TempGate -path $tempProbe -namePattern $scratchPattern)
        $safetyControls += [ordered]@{ name = 'temp-gate-accepts-a-fresh-guid-child (leaf-name match, defect D6)'; ok = ($problems.Count -eq 0); detail = ($problems -join ',') }
        $safetyControls += [ordered]@{ name = 'temp-gate-rejects-a-name-that-only-matches-the-parent-chain'; ok = ((@(Test-TempGate -path (Join-Path (Join-Path $tempRoot ('etgm-issue6-active-submit-' + ('0' * 32))) 'build') -namePattern $scratchPattern)).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'temp-gate-rejects-an-existing-root'; ok = ((@(Test-TempGate -path $project -namePattern $scratchPattern)).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'temp-gate-rejects-a-non-guid-name'; ok = ((@(Test-TempGate -path (Join-Path $tempRoot 'etgm-issue6-active-submit-nothex') -namePattern $scratchPattern)).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'child-gate-refuses-a-missing-command-line'; ok = ((@(Test-ChildRecord ([ordered]@{ pid = 5; creationUtc = '2026-10-13T00:00:00Z'; imagePath = 'C:\x.exe'; imageSha256 = ('A' * 64); commandLineReadable = $false; referencesRoot = $false }))).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'child-gate-refuses-a-null-record'; ok = ((@(Test-ChildRecord $null)).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'child-gate-refuses-a-record-whose-image-hash-is-missing'; ok = ((@(Test-ChildRecord ([ordered]@{ pid = 6; creationUtc = '2026-10-13T00:00:00Z'; imagePath = 'C:\x.exe'; imageSha256 = $null; commandLineReadable = $true; referencesRoot = $false }))).Count -gt 0) }
        $known = [ordered]@{ pid = 7; name = 'x'; depth = 1; creationUtc = '2026-10-13T00:00:00Z'; imagePath = 'C:\x.exe'; imageSha256 = ('A' * 64); commandLineReadable = $true; commandLineLength = 3; referencesRoot = $false }
        $gate = Test-ChildGate @($known) @($known) 'C:\root'
        $safetyControls += [ordered]@{ name = 'child-gate-accepts-a-fully-known-baseline-child'; ok = $gate.allowed -and $gate.matchedBaseline.Count -eq 1 }
        $refusing = [ordered]@{ pid = 8; name = 'y'; depth = 1; creationUtc = '2026-10-13T00:00:00Z'; imagePath = 'C:\y.exe'; imageSha256 = ('B' * 64); commandLineReadable = $true; commandLineLength = 3; referencesRoot = $true }
        $gate2 = Test-ChildGate @() @($refusing) 'C:\root'
        $safetyControls += [ordered]@{ name = 'child-gate-refuses-a-process-that-references-the-root'; ok = (-not $gate2.allowed) -and $gate2.referencingRoot.Count -eq 1 }
        $gate3 = Test-ChildGate @() @([ordered]@{ pid = 9; name = 'z'; depth = 1; creationUtc = '2026-10-13T00:00:00Z'; imagePath = 'C:\z.exe'; imageSha256 = ('C' * 64); commandLineReadable = $true; commandLineLength = 3; referencesRoot = $false }) 'C:\root'
        $safetyControls += [ordered]@{ name = 'child-gate-refuses-an-unknown-new-child'; ok = -not $gate3.allowed }
        $broken = [ordered]@{ pid = 10; name = 'b'; depth = 1; creationUtc = '2026-10-13T00:00:00Z'; imagePath = $null; imageSha256 = $null; commandLineReadable = $false; commandLineLength = $null; referencesRoot = $false }
        $gate4 = Test-ChildGate @($broken) @() 'C:\root'
        $safetyControls += [ordered]@{ name = 'child-gate-fails-the-fence-on-an-unreadable-baseline-record'; ok = (-not $gate4.allowed) -and $gate4.identityFence.Count -eq 1 }
        $safetyControls += [ordered]@{ name = 'registered-child-with-a-timeout-is-unproven'; ok = ((@(Get-RegisteredChildProblems ([ordered]@{ record = [ordered]@{ pid = 11; startUtc = '2026-10-13T00:00:00Z' }; process = $null; timeout = $true; drainTimeout = $false; killed = $true; exit = $null; exitSignal = 'timeout'; timeoutMs = 10 }) @())).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'registered-child-without-a-start-time-is-unproven'; ok = ((@(Get-RegisteredChildProblems ([ordered]@{ record = [ordered]@{ pid = 12; startUtc = $null }; process = $null; timeout = $false; drainTimeout = $false; killed = $false; exit = $null; exitSignal = 'running'; timeoutMs = 10 }) @())).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'control-record-shapes-survive-the-real-readers'; ok = ((@(Test-ControlRecordShapes)).Count -eq 0) }
        $safetyControls += [ordered]@{ name = 'root-containment-compares-whole-path-segments'; ok = ((Test-UnderRoot $tempRoot $tempRoot) -and (Test-UnderRoot (Join-Path $tempRoot 'x') $tempRoot) -and -not (Test-UnderRoot ($tempRoot + '-sibling') $tempRoot) -and ((@(Test-ResultTarget ($tempRoot + '-sibling-' + [guid]::NewGuid().ToString('N')))).Count -gt 0)) }
        # The empty-array-return landmine: a helper that returns @() yields $null, and `$null.Count`
        # throws under Set-StrictMode -Version Latest.  Every capture of an array-returning helper is
        # wrapped in @(...); this control proves the shapes that the run depends on.
        $cleanProbe = Join-Path $tempRoot ('etgm-issue6-active-submit-' + [guid]::NewGuid().ToString('N'))
        $safetyControls += [ordered]@{ name = 'array-returning-helpers-stay-count-safe-when-empty'; ok = ((@(Get-RecordProblems $known).Count -eq 0) -and (@(Test-PlainAncestors $cleanProbe).Count -eq 0) -and (@(Get-SnapshotFenceProblems @() @()).Count -eq 0) -and (@(Get-ScratchGateProblems $cleanProbe).Count -eq 0) -and (@(Test-ResultTarget (Join-Path $tempRoot ('etgm-issue6-active-submit-result-' + [guid]::NewGuid().ToString('N')))).Count -eq 0)) }
        $safetyControls += [ordered]@{ name = 'start-time-matching-tolerates-sub-second-drift'; ok = (Test-SameStart '2026-10-13T00:00:00.1000000Z' '2026-10-13T00:00:00.9000000Z') -and -not (Test-SameStart '2026-10-13T00:00:00Z' '2026-10-13T00:00:09Z') }
        $safetyControls += [ordered]@{ name = 'exit-policy-clean-is-zero'; ok = ((Get-RunExitDisposition $false 'CLEANED' 0 $true $true $false) -eq 'clean') }
        $safetyControls += [ordered]@{ name = 'exit-policy-failure-is-non-zero'; ok = ((Get-RunExitDisposition $true 'CLEANED' 0 $true $true $false) -ne 'clean') }
        $safetyControls += [ordered]@{ name = 'exit-policy-blocked-cleanup-is-non-zero'; ok = ((Get-RunExitDisposition $false 'BLOCKED' 0 $true $true $false) -ne 'clean') }
        $safetyControls += [ordered]@{ name = 'exit-policy-unreadable-identity-is-non-zero'; ok = ((Get-RunExitDisposition $false 'CLEANED' 1 $true $true $false) -ne 'clean') }
        $safetyControls += [ordered]@{ name = 'exit-policy-unwritten-result-is-non-zero'; ok = ((Get-RunExitDisposition $false 'CLEANED' 0 $true $false $false) -ne 'clean') }
        $safetyControls += [ordered]@{ name = 'exit-policy-child-identity-fence-is-non-zero'; ok = ((Get-RunExitDisposition $false 'CLEANED' 0 $true $true $false 1 0) -ne 'clean') }
        $safetyControls += [ordered]@{ name = 'exit-policy-child-state-unproven-is-non-zero'; ok = ((Get-RunExitDisposition $false 'CLEANED' 0 $true $true $false 0 1) -ne 'clean') }
        $safetyControls += [ordered]@{ name = 'exit-policy-unverified-receipt-is-non-zero'; ok = ((Get-RunExitDisposition $false 'CLEANED' 0 $true $true $false 0 0 $false) -ne 'clean') }
        $safetyControls += [ordered]@{ name = 'exit-policy-refused-path-written-is-non-zero'; ok = ((Get-RunExitDisposition $false 'CLEANED' 0 $true $true $false 0 0 $true $false) -ne 'clean') }
        $safetyControls += [ordered]@{ name = 'label-pattern-is-enforced'; ok = ($Label -cmatch '^[a-z0-9][a-z0-9-]{0,31}$') }
        $safetyControls += [ordered]@{ name = 'extraction-wrapper-quotes-every-member-name'; ok = (@($memberMap.Keys | ForEach-Object { $memberMap[$_] } | ForEach-Object { $_ } | Where-Object { $_ -cnotmatch '^\??[A-Za-z_][A-Za-z0-9_]*$' }).Count -eq 0) }
        $safetyControls += [ordered]@{ name = 'case-proof-rejects-a-harness-exception'; ok = (-not (Get-CaseProof ([ordered]@{ compileExit = 0; compileTimeout = $false; compileDrainTimeout = $false; completed = $true; summaryFailures = 1; failedCases = @('harness-exception'); runExit = 1; runTimeout = $false; runDrainTimeout = $false }) @('harness-exception')).proved) }
        $safetyControls += [ordered]@{ name = 'case-proof-accepts-a-named-target-with-a-complete-summary'; ok = (Get-CaseProof ([ordered]@{ compileExit = 0; compileTimeout = $false; compileDrainTimeout = $false; completed = $true; summaryFailures = 1; failedCases = @('named-target'); runExit = 1; runTimeout = $false; runDrainTimeout = $false }) @('named-target')).proved }
        $safetyControls += [ordered]@{ name = 'case-proof-rejects-a-truncated-summary'; ok = (-not (Get-CaseProof ([ordered]@{ compileExit = 0; compileTimeout = $false; compileDrainTimeout = $false; completed = $false; summaryFailures = -1; failedCases = @('named-target'); runExit = 1; runTimeout = $false; runDrainTimeout = $false }) @('named-target')).proved) }
        $safetyControls += [ordered]@{ name = 'case-proof-rejects-a-compile-error'; ok = (-not (Get-CaseProof ([ordered]@{ compileExit = 1; compileTimeout = $false; compileDrainTimeout = $false; completed = $false; summaryFailures = -1; failedCases = @(); runExit = $null; runTimeout = $false; runDrainTimeout = $false }) @('named-target')).proved) }
        $selected = Select-MembersByArity -sourcePath $product -wanted @{ 'SubmitActiveProfile/3' = $true; 'SubmitActiveProfile/4' = $true; 'SubmitActiveProfile/5' = $true }
        $safetyControls += [ordered]@{ name = 'arity-selection-finds-one-overload-per-arity'; ok = ($selected.identity.Count -eq 3) }
        # ---- zero-file controls for the real tail flow, the refusal gates and the structural fixes --
        $safetyControls += [ordered]@{ name = 'tail-static-mode-accepts-not-created-and-clean'; ok = ((@(Test-RunCompletion 'safety' 'SAFETY_PATH_OK' (Get-RunExitDisposition $false 'NOT_CREATED' 0 $true $true $false 0 0 $true $true $true $true))).Count -eq 0) }
        $safetyControls += [ordered]@{ name = 'tail-static-mode-rejects-a-created-scratch'; ok = ((@(Test-RunCompletion 'safety' 'SAFETY_PATH_OK' (Get-RunExitDisposition $false 'CLEANED' 0 $true $true $false 0 0 $true $true $true $true))).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'tail-static-mode-rejects-an-unverified-receipt'; ok = ((@(Test-RunCompletion 'safety' 'SAFETY_PATH_OK' (Get-RunExitDisposition $false 'NOT_CREATED' 0 $true $true $false 0 0 $false $true $true $true))).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'tail-static-mode-rejects-fence-drift-and-source-drift'; ok = (((@(Test-RunCompletion 'safety' 'SAFETY_PATH_OK' (Get-RunExitDisposition $false 'NOT_CREATED' 0 $false $true $false 0 0 $true $true $true $true))).Count -gt 0) -and ((@(Test-RunCompletion 'safety' 'SAFETY_PATH_OK' (Get-RunExitDisposition $false 'NOT_CREATED' 0 $true $true $false 0 0 $true $true $true $false))).Count -gt 0)) }
        $safetyControls += [ordered]@{ name = 'tail-red-and-cases-modes-still-require-a-clean-disposition'; ok = (((@(Test-RunCompletion 'red' 'RED_CONFIRMED' (Get-RunExitDisposition $false 'CLEANED' 0 $true $true $false))).Count -eq 0) -and ((@(Test-RunCompletion 'red' 'RED_CONFIRMED' (Get-RunExitDisposition $false 'BLOCKED' 0 $true $true $false))).Count -gt 0) -and ((@(Test-RunCompletion 'cases' 'PASS' (Get-RunExitDisposition $false 'CLEANED' 0 $true $true $false 0 1))).Count -gt 0)) }
        $safetyControls += [ordered]@{ name = 'tail-refuses-a-failed-safety-outcome'; ok = ((@(Test-RunCompletion 'safety' 'SAFETY_PATH_FAILED' (Get-RunExitDisposition $true 'NOT_CREATED' 0 $true $true $true))).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'result-target-refuses-an-existing-directory'; ok = ((@(Test-ResultTarget $project)).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'result-target-refuses-a-fresh-path-outside-temp'; ok = ((@(Test-ResultTarget (Join-Path $project ('issue6-result-probe-' + [guid]::NewGuid().ToString('N'))))).Count -gt 0) }
        $safetyControls += [ordered]@{ name = 'result-target-accepts-a-fresh-temp-child'; ok = ((@(Test-ResultTarget (Join-Path $tempRoot ('etgm-issue6-active-submit-result-' + [guid]::NewGuid().ToString('N'))))).Count -eq 0) }
        $safetyControls += [ordered]@{ name = 'path-identity-of-an-absent-path-is-existed-false'; ok = (-not (Get-PathIdentity (Join-Path $tempRoot ('etgm-issue6-active-submit-' + [guid]::NewGuid().ToString('N')))).existed) }
        $consumerProbe = Join-Path $tempRoot ('etgm-issue6-active-submit-probe-' + [guid]::NewGuid().ToString('N'))
        $safetyControls += [ordered]@{ name = 'no-live-consumers-is-readable-and-empty-for-a-fresh-probe'; ok = ((Test-NoLiveConsumers $consumerProbe).ok -eq $true) }
        $runnerText = [IO.File]::ReadAllText($PSCommandPath)
        $derivedLedger = '$controls = @($safety' + 'Controls).Count'
        $scanStop = 'Get-CimInstance Win32_Process -ErrorAction ' + 'Stop'
        $scanSilent = 'Get-CimInstance Win32_Process -ErrorAction ' + 'SilentlyContinue'
        $tailRule = '$tailProblems = @(Test-RunCompletion $runMode $outcome $dispos' + 'ition)'
        $safetyControls += [ordered]@{ name = 'control-ledger-is-derived-not-incremented'; ok = (([regex]::Matches($runnerText, '\$controls\++')).Count -eq 0 -and $runnerText.Contains($derivedLedger)) }
        $safetyControls += [ordered]@{ name = 'process-scan-is-fail-closed'; ok = ($runnerText.Contains($scanStop) -and -not $runnerText.Contains($scanSilent)) }
        $safetyControls += [ordered]@{ name = 'tail-has-exactly-one-exit-and-it-follows-the-completion-rule'; ok = (([regex]::Matches($runnerText, '(?m)^\s*exit 0')).Count -eq 1 -and $runnerText.Contains($tailRule)) }
        $baseGate = 'base-not-' + 'approved'
        $overrideCreate = '$overrideCreated = New-Exclusive' + 'Directory $ResultPathOverride'
        $safetyControls += [ordered]@{ name = 'base-override-is-restricted-to-the-approved-tree'; ok = ($runnerText.Contains($baseGate) -and -not $runnerText.Replace($baseGate, 'REMOVED').Contains($baseGate) -and $runnerText.Contains('$approvedRoot = Join-Path $project ' + "'local'")) }
        $safetyControls += [ordered]@{ name = 'result-path-override-is-created-before-use'; ok = ($runnerText.Contains($overrideCreate) -and ([regex]::Matches($runnerText, [regex]::Escape($overrideCreate))).Count -eq 1 -and -not $runnerText.Replace($overrideCreate, 'REMOVED').Contains($overrideCreate)) }
        $controls = @($safetyControls).Count
        $failedSafety = @($safetyControls | Where-Object { -not $_.ok })
        $outcome = if ($failedSafety.Count -eq 0) { 'SAFETY_PATH_OK' } else { 'SAFETY_PATH_FAILED' }
        Write-Host ('[safety] {0} controls behaved as required' -f $controls)
    }
    else {
        # ---- build root: a fresh GUID child of the real temp directory ---------------------
        $scratch = Join-Path $tempRoot ('etgm-issue6-active-submit-' + [guid]::NewGuid().ToString('N'))
        Write-Host "[root] planned=$scratch (direct child of $tempRoot; created only after this line)"
        $scratchGateProblems = @(Test-TempGate -path $scratch -namePattern $scratchPattern)
        if ($scratchGateProblems.Count -gt 0) { throw "SCRATCH: refused ($($scratchGateProblems -join ','))" }
        $before = @(Get-ProcessSnapshot -rootPid $PID -root $scratch)
        $createScratch = New-ExclusiveDirectory $scratch
        if (-not $createScratch.ok) { throw "SCRATCH: $($createScratch.problems -join ',')" }
        # Ownership is recorded here and nowhere else: a directory that already existed before this
        # line (a TOCTOU loser) is never deleted by this run (defect F4a of the review).
        $scratchCreated = $true
        $build = Join-Path $scratch 'build'
        $createBuild = New-ExclusiveDirectory $build
        if (-not $createBuild.ok) { throw "BUILD: $($createBuild.problems -join ',')" }

        # ---- frozen copies: the compile and the pins read bytes frozen here, and the finally still
        # re-verifies the live originals against these hashes (defect F6 of the review) ------------
        $frozenDir = Join-Path $build 'frozen'
        $createFrozen = New-ExclusiveDirectory $frozenDir
        if (-not $createFrozen.ok) { throw "FROZEN: $($createFrozen.problems -join ',')" }
        $frozenSrc = Join-Path $frozenDir 'src'
        $createFrozenSrc = New-ExclusiveDirectory $frozenSrc
        if (-not $createFrozenSrc.ok) { throw "FROZEN: $($createFrozenSrc.problems -join ',')" }
        $frozen = [ordered]@{ dir = $frozenDir; src = $frozenSrc; files = @(); matches = $true }
        $freezeSet = @(
            @{ source = (Join-Path $project 'src\EtgMultiplayerActiveEffects.cs'); target = (Join-Path $frozenSrc 'EtgMultiplayerActiveEffects.cs') },
            @{ source = (Join-Path $project 'src\EtgMultiplayerFriendshipCookie.cs'); target = (Join-Path $frozenSrc 'EtgMultiplayerFriendshipCookie.cs') },
            @{ source = (Join-Path $project 'src\EtgMultiplayerTeleporterPrototype.cs'); target = (Join-Path $frozenSrc 'EtgMultiplayerTeleporterPrototype.cs') },
            @{ source = (Join-Path $project 'src\EtgMultiplayerMod.cs'); target = (Join-Path $frozenSrc 'EtgMultiplayerMod.cs') },
            @{ source = (Join-Path $project 'src\EtgMultiplayerCombat.cs'); target = (Join-Path $frozenSrc 'EtgMultiplayerCombat.cs') },
            @{ source = (Join-Path $project 'src\EtgMultiplayerIdentity.cs'); target = (Join-Path $frozenSrc 'EtgMultiplayerIdentity.cs') },
            @{ source = $fixture; target = (Join-Path $frozenDir 'ActiveItemSubmitProfileTests.cs') }
        )
        foreach ($pair in $freezeSet) {
            $sourceIdentity = Get-Identity $pair.source
            [IO.File]::Copy($pair.source, $pair.target, $false)
            $targetIdentity = Get-Identity $pair.target
            $frozen.files += [ordered]@{ source = $sourceIdentity; copy = $targetIdentity }
            if ($sourceIdentity.sha256 -cne $targetIdentity.sha256 -or $sourceIdentity.bytes -ne $targetIdentity.bytes) { $frozen.matches = $false }
        }
        if (-not $frozen.matches) { throw 'FROZEN: a frozen copy does not match its source' }
        $frozenFixture = Join-Path $frozenDir 'ActiveItemSubmitProfileTests.cs'

        # ---- source-bound extraction: generated wrapper + shared extractor + arity overloads --
        $members = Join-Path $build 'active-item.SubmitMembers.cs'
        $extractRunner = Join-Path $build 'extract-submit-members.ps1'
        $extraction = [ordered]@{
            wrapper = $null; child = $null; exit = $null; signal = 'not-run'
            timeout = $false; drainTimeout = $false; stdout = ''; stderr = ''; error = $null
            members = $null; identityJsonPath = ($members + '.identity.json')
            identityJson = $null; identityError = $null
            requestedMembers = $memberCount; reportedMembers = $null
            preAppendSha256 = $null; appended = $null; aritySpans = $null
        }
        New-ExtractionRunner -path $extractRunner -extractorPath $extractor -sourceDir $frozenSrc -outFile $members -map $memberMap
        $extraction.wrapper = Get-Identity $extractRunner
        # The launch is registered before it can fail, so a host that dies in construction or in the
        # stream readers still leaves its PID and error behind for the receipt (defect F6).
        try {
            $extractChild = New-TrackedChild -file $pwshHost -workingDirectory $project -timeoutMs $ExtractTimeoutMs `
                -arguments @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $extractRunner)
            Complete-TrackedChild $extractChild $DrainMs
        } catch { $extraction.error = 'extractor-launch: ' + $_.Exception.Message; throw }
        $identityJsonPath = $extraction.identityJsonPath
        $extraction.child = $extractChild.record
        $extraction.exit = $extractChild.exit; $extraction.signal = $extractChild.exitSignal
        $extraction.timeout = $extractChild.timeout; $extraction.drainTimeout = $extractChild.drainTimeout
        $extraction.stdout = $extractChild.outText; $extraction.stderr = $extractChild.errText
        $extraction.members = Get-Identity $members
        if ($extractChild.exit -ne 0 -or $extractChild.timeout -or $extractChild.drainTimeout) {
            throw ("EXTRACTION: the extractor host did not finish cleanly (exit=$($extractChild.exit)" +
                " signal=$($extractChild.exitSignal) timeout=$($extractChild.timeout) drain=$($extractChild.drainTimeout))")
        }
        if (-not $extraction.members.exists) { throw 'EXTRACTION: the member tree was not written' }
        if (-not (Test-Path -LiteralPath $identityJsonPath)) { throw 'EXTRACTION: the extractor identity JSON was not written' }
        $extraction.preAppendSha256 = $extraction.members.sha256
        try { $extractIdentity = [IO.File]::ReadAllText($identityJsonPath) | ConvertFrom-Json }
        catch { $extraction.identityError = $_.Exception.Message; throw ("EXTRACTION: the identity JSON is unreadable: " + $_.Exception.Message) }
        $extraction.identityJson = $extractIdentity
        $extraction.reportedMembers = @($extractIdentity.members).Count
        $selected = Select-MembersByArity -sourcePath $product -wanted @{ 'SubmitActiveProfile/3' = $true; 'SubmitActiveProfile/4' = $true; 'SubmitActiveProfile/5' = $true }
        $extraction.aritySpans = $selected.identity
        $appended = [IO.File]::ReadAllText($members) + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $selected.text + "`n} }`n"
        [IO.File]::WriteAllText($members, $appended, [Text.UTF8Encoding]::new($false))
        $extraction.appended = Get-Identity $members

        # ---- pins: the fixture, the extracted tree and the wire must describe the same product
        $productText = [IO.File]::ReadAllText((Join-Path $frozenSrc 'EtgMultiplayerActiveEffects.cs'))
        $memberText = [IO.File]::ReadAllText($members)
        $fixtureText = [IO.File]::ReadAllText($frozenFixture)
        $identityText = [IO.File]::ReadAllText((Join-Path $frozenSrc 'EtgMultiplayerIdentity.cs'))
        $pinProblems = @()
        if (-not ($productText -match 'const byte MsgActiveItemUse = 0x5B')) { $pinProblems += 'msg-active-item-use' }
        if (-not ($productText -match 'const int ActiveItemUseDatagramSize = 28')) { $pinProblems += 'datagram-size' }
        if (-not ($productText -match 'const int ActiveItemProfileOffset = 24')) { $pinProblems += 'profile-offset' }
        if (-not ($productText -match 'const int ActiveItemRequestFlagsOffset = 26')) { $pinProblems += 'flags-offset' }
        foreach ($pair in @(@('Strike', 1), @('GoopCircle', 2), @('GoopLine', 3), @('RadialControl', 4), @('Shield', 5), @('Heal', 6), @('Escape', 7), @('Summon', 8), @('RoomObject', 9), @('EscapeRope', 10), @('CorpseBlast', 11))) {
            if (-not ($productText -match ("const byte ActiveProfile" + $pair[0] + " = " + $pair[1] + ";"))) { $pinProblems += ('profile-' + $pair[0]) }
        }
        if (-not ($productText -match 'const byte CorpseBlastRequestShoot = 1')) { $pinProblems += 'corpse-flag-shoot' }
        if (-not ($productText -match 'const byte CorpseBlastRequestShield = 2')) { $pinProblems += 'corpse-flag-shield' }
        if (-not ($productText -match 'const float ActiveItemRetryInterval = 0\.15f')) { $pinProblems += 'retry-interval' }
        if (-not ($productText -match 'const float ActiveItemGiveUpSeconds = 6f')) { $pinProblems += 'giveup-window' }
        if (-not ($identityText -match 'const byte ProtocolRevision = WireProtocol\.Revision')) { $pinProblems += 'revision-source' }
        if (-not ($fixtureText -match 'TestProtocolRevision')) { $pinProblems += 'fixture-follows-the-revision' }
        if (-not ($fixtureText -match 'ActiveItemStrikePrefix')) { $pinProblems += 'fixture-drives-the-real-prefixes' }
        if (-not ($memberText -match 'private uint SubmitActiveProfile\(PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect,\s*byte flags\)')) { $pinProblems += 'five-argument-overload' }
        if (-not ($memberText -match 'activeItemUseOrdinal\+\+;')) { $pinProblems += 'ordinal-allocation' }
        if (-not ($memberText -match 'ActiveItemGiveUpSeconds;')) { $pinProblems += 'deadline-source' }
        if (-not ($memberText -match 'dropped: no host connection')) { $pinProblems += 'host-drop' }
        if (-not ($memberText -match 'if \(!plugin\.AnyCorpseInUserRoom\(user\)\) return true;')) { $pinProblems += 'corpse-local-rule' }
        if (-not ($memberText -match 'if \(!IsFinite\(point\.x\)')) { $pinProblems += 'finite-point-guard' }
        if (-not ($memberText -match 'if \(ordinal != 0\) plugin\.MarkActiveItemHealApplied\(plugin\.mySlot, ordinal\);')) { $pinProblems += 'heal-prefix-marks-before-the-native-body' }
        if (@($selected.identity).Count -ne 3) { $pinProblems += 'five-argument-overload-not-unique' }
        if ($extraction.reportedMembers -ne $memberCount) { $pinProblems += ("extractor-span-count " + $extraction.reportedMembers + '/' + $memberCount) }
        if ($extractIdentity.output.sha256 -cne $extraction.preAppendSha256) { $pinProblems += 'extractor-output-identity' }
        if ($extractIdentity.extractor.sha256 -cne (Get-FileHash -LiteralPath $extractor -Algorithm SHA256).Hash) { $pinProblems += 'extractor-self-identity' }
        if ($pinProblems.Count -gt 0) { throw ('WIRE_PIN: the candidate no longer describes the product: ' + ($pinProblems -join ',')) }

        $cases += Invoke-CaseChildren 'current' $members $build
        $current = $cases[0]
        $hasFailure = -not ($current.compileExit -eq 0 -and $current.runExit -eq 0 -and $current.completed -and
            $current.summaryFailures -eq 0)

        # ---- red control: a compiled tree with the historical (pre-audit) behaviour --------
        if (-not $NoMutation) {
            $redDefs = @(
                [ordered]@{
                    name = 'red-prefix-ignores-the-session-and-host-gates'
                    from = 'if \(!sessionStarted \|\| item == null\) return null;\s*if \(!IsClient\) return null;'
                    to = 'if (item == null) return null;'
                    targets = @('session-gate-refuses-before-the-session-started', 'session-gate-refuses-on-the-host')
                }
                [ordered]@{
                    name = 'red-request-keeps-its-pending-without-a-host'
                    from = 'if \(!HasManualPeer\)\s*\{\s*activeItemUseInvalid\+\+;\s*activeItemPending\.Remove\(pending\);'
                    to = 'if (false) { activeItemUseInvalid++; activeItemPending.Remove(pending);'
                    targets = @('a-submission-without-a-host-drops-its-pending', 'a-submission-without-a-host-says-so')
                }
            )
            foreach ($definition in $redDefs) {
                $redSource = Join-Path $build ("active-item.SubmitMembers." + $definition.name + '.cs')
                $reverted = $memberText -replace $definition.from, $definition.to
                if ($reverted -ceq $memberText) { throw ('RED: the ' + $definition.name + ' pattern was not found; nothing to revert.') }
                [IO.File]::WriteAllText($redSource, $reverted, [Text.UTF8Encoding]::new($false))
                $built = Invoke-CaseChildren $definition.name $redSource $build
                $built.targets = $definition.targets
                $built.proof = Get-CaseProof $built $definition.targets
                $redControl += $built
                if (-not $built.proof.proved) {
                    throw ("RED: $($definition.name) did not reproduce the historical failure: " + ($built.proof.problems -join ',') +
                        " compile=$($built.compileExit) run=$($built.runExit) failed=$($built.failedCases -join ',')")
                }
                Write-Host ('[red] {0} failed on {1} behavioural cases' -f $definition.name, $built.failedCases.Count)
            }
        }
        if ($ExpectRed) { $hasFailure = $false }

        # ---- mutations: each reverted condition must kill its named cases ------------------
        if (-not $NoMutation -and -not $ExpectRed) {
            $mutationDefs = @(
                [ordered]@{ name = 'reverted-corpse-guard'; from = 'if \(!plugin\.AnyCorpseInUserRoom\(user\)\) return true;'; to = 'if (false) return true;'; targets = @('corpse-blast-lets-the-native-path-run-in-an-empty-room') }
                [ordered]@{ name = 'reverted-shield-replacing-flag'; from = 'ActiveProfileShield, owner\.CenterPosition, false\);'; to = 'ActiveProfileShield, owner.CenterPosition, true);'; targets = @('shield-prefix-still-reports-the-window') }
                [ordered]@{ name = 'reverted-heal-dedup'; from = 'if \(ordinal != 0\) plugin\.MarkActiveItemHealApplied\(plugin\.mySlot, ordinal\);'; to = 'if (false) plugin.MarkActiveItemHealApplied(plugin.mySlot, ordinal);'; targets = @('heal-prefix-marks-this-process-as-already-healed') }
                [ordered]@{ name = 'reverted-finite-guard'; from = 'if \(!IsFinite\(point\.x\) \|\| !IsFinite\(point\.y\)\)'; to = 'if (false)'; targets = @('a-nan-point-is-refused-with-ordinal-zero', 'an-infinite-point-is-refused-with-ordinal-zero') }
                [ordered]@{ name = 'reverted-aim-step'; from = 'return centre \+ direction\.normalized;'; to = 'return centre;'; targets = @('room-object-placement-steps-one-unit-along-the-aim') }
                [ordered]@{ name = 'reverted-cart-guard'; from = 'if \(riderRoom != null && riderRoom\.CompletelyPreventLeaving\) return true;'; to = 'if (false) return true;'; targets = @('rope-prefix-lets-the-native-path-run-in-a-room-that-prevents-leaving') }
                [ordered]@{ name = 'reverted-summon-shape'; from = 'if \(spawn\.IsCigarettes \|\| spawn\.IsKageBunshinItem \|\| spawn\.SpawnRadialCopies\) return false;'; to = 'if (false) return false;'; targets = @('summon-shape-excludes-cigarettes') }
                [ordered]@{ name = 'reverted-heal-shape'; from = '&& !heal\.HasHealingSynergy && !heal\.DoesRevive && !heal\.ProvidesTemporaryDamageBuff;'; to = ';'; targets = @('heal-shape-excludes-the-synergy-form') }
            )
            foreach ($definition in $mutationDefs) {
                $mutantSource = Join-Path $build ("active-item.SubmitMembers." + $definition.name + '.cs')
                $reverted = $memberText -replace $definition.from, $definition.to
                if ($reverted -ceq $memberText) { throw ('MUTATION: the ' + $definition.name + ' pattern was not found; nothing to revert.') }
                [IO.File]::WriteAllText($mutantSource, $reverted, [Text.UTF8Encoding]::new($false))
                $built = Invoke-CaseChildren $definition.name $mutantSource $build
                $built.targets = $definition.targets
                $built.proof = Get-CaseProof $built $definition.targets
                $mutation += $built
                if (-not $built.proof.proved) {
                    throw ("MUTATION: reverting $($definition.name) did not reproduce the failure: " + ($built.proof.problems -join ',') +
                        " compile=$($built.compileExit) run=$($built.runExit) failed=$($built.failedCases -join ',')")
                }
                Write-Host ('[mutation] {0} failed on {1} behavioural cases' -f $definition.name, $built.failedCases.Count)
            }
        }
        if ($ExpectRed) { $outcome = if ($current.compileExit -eq 0 -and $current.completed -and $current.runExit -ne 0 -and ($current.failedCases -notcontains 'harness-exception')) { 'RED_CONFIRMED' } else { 'RED_NOT_CONFIRMED' } }
        else { $outcome = if ($hasFailure) { 'FAILED' } else { 'PASS' } }
    }
}
catch { $failure = $_; $outcome = if ($SafetyPath) { 'SAFETY_PATH_FAILED' } else { 'FAILED' } }
finally {
    # ---- guarantee 1: the source fence (every input unchanged) -----------------------------
    try {
        foreach ($entry in $inputs) {
            if (-not $entry.exists) { continue }
            $now = Get-Identity $entry.path
            if ($now.sha256 -cne $entry.sha256 -or $now.bytes -ne $entry.bytes) { $fenceStable = $false; $sourceStable = $false }
        }
        # The compile and the pins read bytes frozen at start; the live originals are re-read here, so
        # a source that changed mid-run cannot be reported as the audited identity (defect F6).
        if ($frozen) {
            foreach ($entry in @($frozen.files)) {
                $nowSource = Get-Identity $entry.source.path
                if ($nowSource.sha256 -cne $entry.copy.sha256 -or $nowSource.bytes -ne $entry.copy.bytes) { $sourceStable = $false }
            }
        }
    } catch { $fenceStable = $false; $sourceStable = $false }

    # ---- guarantee 2: cleanup, verified, in this same pwsh ---------------------------------
    # The gate and the registered children are evaluated first; the tree is deleted only when every
    # child state is proven.  A timeout, a drain timeout, a live child, an unreadable record or an
    # unknown descendant forbids the delete instead of being excused by a vanished PID.
    if (-not $scratchCreated -and $scratch) {
        # A scratch that already existed was never created by this run: refused, never deleted.
        $cleanup = [ordered]@{ status = 'BLOCKED'; reasons = @('scratch-not-owned-by-this-run'); path = $scratch
            created = $false; gateProblems = $scratchGateProblems }
    }
    if ($scratchCreated -and $scratch -and (Test-Path -LiteralPath $scratch)) {
        try {
            $after = @(Get-ProcessSnapshot -rootPid $PID -root $scratch)
            $gate = Test-ChildGate $before $after $scratch
            $snapshotIdentityFence = @($gate.identityFence)
            $childStateProblems = @()
            foreach ($child in @($registeredChildren)) { $childStateProblems += @(Get-RegisteredChildProblems $child $after) }
            $blocked = @()
            if ($gate.unknown.Count -gt 0) { $blocked += 'unknown-child' }
            if ($gate.referencingRoot.Count -gt 0) { $blocked += 'referencing-child' }
            if ($snapshotIdentityFence.Count -gt 0) { $blocked += 'child-identity-fence' }
            if ($childStateProblems.Count -gt 0) { $blocked += 'child-state-unproven' }
            if ($blocked.Count -gt 0) {
                $cleanup = [ordered]@{ status = 'BLOCKED'; reasons = $blocked
                    unknownChildren = $gate.unknown; referencingChildren = $gate.referencingRoot
                    identityFence = $snapshotIdentityFence; childState = $childStateProblems
                    beforeBytes = 'UNKNOWN'; afterBytes = 'UNKNOWN' }
            } else {
                $cleanup = Remove-VerifiedScratch $scratch
                $cleanup.unknownChildren = $gate.unknown
                $cleanup.referencingChildren = $gate.referencingRoot
                $cleanup.identityFence = $snapshotIdentityFence
                $cleanup.childState = $childStateProblems
            }
        } catch { $cleanup = [ordered]@{ status = 'BLOCKED'; error = $_.Exception.Message } }
    }

    # ---- guarantee 3: the result is written even if the run failed -------------------------
    try {
        if ($ResultPathOverride) {
            $overrideProblems = @(Test-ResultTarget $ResultPathOverride)
            if ($overrideProblems.Count -gt 0) {
                $refusedOverride = $ResultPathOverride
                $outRefusal = "$ResultPathOverride ($($overrideProblems -join ','))"
                $refusedIdentity = Get-PathIdentity $ResultPathOverride
            } else {
                # The override passed the gates but does not exist yet, so it has to be created right
                # here: otherwise the receipt write would target a directory that was never made
                # (review F5 follow-up).  A refusal still writes nothing.
                $overrideCreated = New-ExclusiveDirectory $ResultPathOverride
                if ($overrideCreated.ok) { $writeDir = $ResultPathOverride }
                else {
                    $refusedOverride = $ResultPathOverride
                    $outRefusal = "$ResultPathOverride ($($overrideCreated.problems -join ','))"
                    $refusedIdentity = Get-PathIdentity $ResultPathOverride
                }
            }
        }
        if (-not $writeDir) {
            $approvedRoot = Join-Path $project 'local'
            $base = if ($ResultBaseOverride) { $ResultBaseOverride } else { $localRoot }
            # The gates run before the base exists: a refused base is never created first and checked
            # afterwards, and an existing directory is refused outright (defect F5 of the review).
            # An override may only name the approved tree (this repository's own local\): anything
            # else is refused rather than created (review F5 follow-up).
            $baseProblems = @(Test-PlainAncestors $base)
            if (-not (Test-UnderRoot ([IO.Path]::GetFullPath($base)) $approvedRoot)) { $baseProblems += 'base-not-approved' }
            if ($baseProblems.Count -gt 0) {
                $outRefusal = "$base ($($baseProblems -join ','))"
                $refusedIdentity = Get-PathIdentity $base
            } else {
                if (-not (Test-Path -LiteralPath $base)) { $null = New-Item -ItemType Directory -Path $base -ErrorAction Stop }
                $stamp = (Get-Date).ToString('yyyyMMdd-HHmmss')
                $candidate = Join-Path $base ($Label + '-' + $stamp + '-' + ([guid]::NewGuid().ToString('N').Substring(0, 8)))
                $created = New-ExclusiveDirectory $candidate
                if ($created.ok) { $writeDir = $candidate }
                else {
                    $outRefusal = "$candidate ($($created.problems -join ','))"
                    $refusedIdentity = Get-PathIdentity $candidate
                }
            }
        }
        if (-not $writeDir) {
            $emergencyDir = Join-Path $tempRoot ('etgm-issue6-active-submit-result-' + [guid]::NewGuid().ToString('N'))
            $emergencyProblems = @(Test-ResultTarget $emergencyDir)
            if ($emergencyProblems.Count -gt 0) { throw ('RESULT: the emergency target was refused: ' + ($emergencyProblems -join ',')) }
            $emergency = New-ExclusiveDirectory $emergencyDir
            if (-not $emergency.ok) { throw ('RESULT: the emergency directory was refused: ' + ($emergency.problems -join ',')) }
            $writeDir = $emergencyDir
        }
        $result.output = [ordered]@{ planned = $writeDir; refused = $outRefusal; refusedOverride = $refusedOverride; emergency = $emergencyDir }
        $result.cases = $cases; $result.redControl = $redControl; $result.mutation = $mutation
        $result.controls = $controls; $result.safetyControls = $safetyControls
        $result.inputs = $inputs; $result.fence = @{ stable = $fenceStable; sourceStable = $sourceStable }
        $result.cleanup = $cleanup; $result.aritySpans = if ($selected) { $selected.identity } else { @() }
        $result.extraction = $extraction
        $result.freeze = $frozen
        $result.scratch = @{ created = $scratchCreated; gateProblems = $scratchGateProblems }
        $result.refused = @{ refusal = $outRefusal; override = $refusedOverride; identity = $refusedIdentity; intact = $refusedPathIntact }
        $result.children = [ordered]@{
            registered = @($registeredChildren | ForEach-Object { $_.record })
            timeouts = $childTimeouts; drainTimeouts = $childDrainTimeouts; killFailures = $childKillFailures
            identityFailures = $childIdentityFailures
            snapshotIdentityFence = $snapshotIdentityFence; stateProblems = $childStateProblems
        }
        $result.outcome = $outcome; $result.failure = if ($failure) { $failure.Exception.Message } else { $null }
        $result.exitPolicyPredicted = Get-RunExitDisposition $hasFailure $cleanup.status $unreadable $fenceStable $true $false `
            $snapshotIdentityFence.Count $childStateProblems.Count $true $refusedPathIntact ([bool]$SafetyPath) $sourceStable
        $receiptText = $result | ConvertTo-Json -Depth 12
        $receipt.path = Join-Path $writeDir 'result.json'
        Write-NewTextFile $receipt.path $receiptText
        $receiptWritten = $true
        $written = Get-Identity $receipt.path
        $receipt.readBackBytes = $written.bytes
        $receipt.readBackSha256 = $written.sha256
        $readBackText = [IO.File]::ReadAllText($receipt.path)
        $receipt.textExact = ($readBackText -ceq $receiptText)
        $receipt.bytesExact = ($written.bytes -eq [Text.UTF8Encoding]::new($false).GetByteCount($receiptText))
        try { $null = $readBackText | ConvertFrom-Json; $receipt.parses = $true } catch { $receipt.error = $_.Exception.Message }
        $receipt.verified = ($receipt.parses -and $receipt.textExact -and $receipt.bytesExact)
        $resultWritten = $receipt.verified
        if ($refusedIdentity) {
            $nowRefused = Get-PathIdentity $refusedIdentity.path
            $refusedPathIntact = ($nowRefused.existed -eq $refusedIdentity.existed -and
                $nowRefused.sha256 -ceq $refusedIdentity.sha256 -and $nowRefused.bytes -eq $refusedIdentity.bytes -and
                $nowRefused.entries -eq $refusedIdentity.entries)
            if (-not $refusedPathIntact) { $refusedIdentity.after = $nowRefused }
        }
        try {
            $receipt.verifyPath = Join-Path $writeDir 'result.verify.json'
            $verification = [ordered]@{
                schema = 1; receipt = $receipt.readBackSha256; bytes = $receipt.readBackBytes
                parses = $receipt.parses; textExact = $receipt.textExact; bytesExact = $receipt.bytesExact
                verified = $receipt.verified; refused = $outRefusal; refusedOverride = $refusedOverride
                refusedPathIntact = $refusedPathIntact; exception = $receipt.error
            }
            Write-NewTextFile $receipt.verifyPath ($verification | ConvertTo-Json -Depth 4)
            $receipt.verifyWritten = $true
        } catch { $receipt.error = 'verify-file: ' + $_.Exception.Message }
    } catch { $resultWriteError = $_.Exception.Message; $resultWritten = $false }
    if (-not $SafetyPath) { Write-Host ("[result] outcome={0} cleanup={1} cases={2} controls={3}" -f $outcome, $cleanup.status, $cases.Count, $controls) }
    else { Write-Host ("[result] outcome={0} controls={1}" -f $outcome, $controls) }
    Write-Host ("[receipt] dir={0} written={1} verified={2} verifyWritten={3} refused={4} refusedIntact={5}" -f $writeDir, $receiptWritten, $receipt.verified, $receipt.verifyWritten, $outRefusal, $refusedPathIntact)
    if ($resultWriteError) { Write-Host "[result] write-error=$resultWriteError" }
}
if ($failure) { throw $failure }
$runMode = if ($SafetyPath) { 'safety' } elseif ($ExpectRed) { 'red' } else { 'cases' }
$disposition = Get-RunExitDisposition $hasFailure $cleanup.status $unreadable $fenceStable $resultWritten ([bool]($outcome -eq 'SAFETY_PATH_FAILED')) `
    $snapshotIdentityFence.Count $childStateProblems.Count $receipt.verified $refusedPathIntact ([bool]$SafetyPath) $sourceStable
$tailProblems = @(Test-RunCompletion $runMode $outcome $disposition)
if ($tailProblems.Count -gt 0) { throw ("RUN: " + ($tailProblems -join ',') + " (outcome=$outcome cleanup=$($cleanup.status))") }
exit 0
