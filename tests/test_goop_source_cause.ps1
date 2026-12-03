param(
    [switch]$EmitHelpers,
    [switch]$ExpectCurrentFailure,
    [string]$Label = 'current',
    [string]$PreFixCommit = '23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076',
    [string]$PreFixBlobSha = 'C4F40DB90083FE9323571E81121CF6B07607AF8DA4CA54BFF71EAD1E77B408B8',
    [int]$ChildTimeoutMs = 600000
)
# Issue #9 Goop source-causality regression.
#
# The product members under test (the capture postfixes, GoopRecord, BuildGoopOps/RemainingTicks and
# ApplyGoopOp) are extracted verbatim from src/EtgMultiplayerGoop.cs by tools/extract_product_members.ps1
# and compiled against this fixture, so the suite runs the real capture -> wire -> apply chain instead of a
# copy.  The only stand-ins are Unity/native object boundaries, the session transport and the repair
# bookkeeping.
#
# Contract this script keeps for its own evidence (all of it is re-checked in the result, not asserted):
#   * every executed input is a FROZEN copy taken into the run's GUID Temp tree, and the frozen copy's
#     hash is required to equal the live input's hash at the moment the identity is bound; the live and
#     frozen copies are fenced again after the last child, so the result belongs to the bytes it ran.
#     The compiler, the pwsh host, git and the 7.9 MB native assembly are bound by identity only (copying
#     csc.exe away from its framework directory breaks it, and copying the game assembly per run is pure
#     I/O); each bound entry says which of the two it is.
#   * every real child process is started through ProcessStartInfo with an exact ArgumentList, and on a
#     successful Start the record keeps pid, actual StartTime (UTC), the image path read while the child
#     is still alive, the bounded wait, whether a tree kill was sent, and whether stdout/stderr drained.
#     The Temp tree is only deleted when every recorded child is proven terminal, the live-process scan
#     is conclusive, the ownership nonce still matches and no ancestor is a reparse point: unknown is
#     never treated as safe, so an unproven run leaves residue and reports `removed=false`.
#   * every retained file is written with FileMode::CreateNew + Flush(true) and read back and hashed
#     afterwards; a write that cannot be proven, a cleanup that cannot be proven, or a drifted input
#     fence can never end in PASS.
#   * case judgement is split: the positive control and the mutants are reported in separate arrays, and
#     a mutant only counts as KILLED on a *defined product failure* - the fixture printed exactly one
#     SUMMARY line, `failures>0`, and its own exit code is 1.  A compile error, an unparsable/absent
#     SUMMARY, a crash exit, a start failure, a bounded-wait timeout or an exit code that disagrees with
#     its SUMMARY is INCONCLUSIVE: it is never counted as a product red and never as a kill.
#
# Exit codes: 0 PASS, 1 FAIL (product expectation not met, or cleanup/evidence unproven),
#             2 ABORTED (guard/freeze/fence/input failure), 3 INCONCLUSIVE (only undefined failures).
#
# `-EmitHelpers` defines the shared helpers and returns before any work: tests/test_issue9_goop_suite_replay.ps1
# dot-sources this file that way instead of keeping a second copy of the process/evidence machinery.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

# ---------------------------------------------------------------------------
# shared helpers (no side effects at definition time)
# ---------------------------------------------------------------------------
function Get-Sha256Hex([byte[]]$Bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '') }
    finally { $sha.Dispose() }
}
function Get-TextSha256([string]$Text) { return Get-Sha256Hex ([Text.Encoding]::UTF8.GetBytes($Text)) }
function Identity([string]$Path) {
    $file = Get-Item -LiteralPath $Path
    [ordered]@{ path = $file.FullName; size = $file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash }
}
# The claim "the form byte sits in a slot no earlier version read or wrote" is checked against the pinned
# pre-fix wire source rather than asserted: take the highest byte offset each record walker touches.  A
# name can appear more than once (a short overload forwards to the real one), so the largest offset any
# body under that name touches wins over the first hit.
function Get-RecordByteOffset([string]$Text, [string]$Method) {
    $max = -1
    $from = 0
    while ($true) {
        $start = $Text.IndexOf($Method, $from)
        if ($start -lt 0) { break }
        $from = $start + 1
        $end = $Text.IndexOf("`n        }", $start)
        if ($end -lt 0) { continue }
        foreach ($match in [regex]::Matches($Text.Substring($start, $end - $start), '\[?\s*at \+ (\d+)')) {
            $value = [int]$match.Groups[1].Value
            if ($value -gt $max) { $max = $value }
        }
    }
    if ($max -lt 0) { throw "WIRE_SOURCE_PROOF: no record offset in $Method" }
    return $max
}
# CreateNew + Flush(true) + read-back.  A file that cannot be proven written is not evidence, so the
# caller records the failure and the verdict can never be PASS.
function Write-EvidenceFile([string]$Path, [string]$Text) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    try { $stream.Write($bytes, 0, $bytes.Length); $stream.Flush($true) } finally { $stream.Dispose() }
    $read = [IO.File]::ReadAllBytes($Path)
    $written = Get-Sha256Hex $bytes
    $readBack = Get-Sha256Hex $read
    if ($read.Length -ne $bytes.Length -or $readBack -ne $written) {
        throw "EVIDENCE_WRITE: read-back mismatch at $Path (wrote $($bytes.Length)/$written, read $($read.Length)/$readBack)"
    }
    return [ordered]@{ path = $Path; bytes = $bytes.Length; sha256 = $written; readBackSha256 = $readBack
        createNew = $true; flushed = $true; readBack = $true }
}
function Write-CaseEvidence([string]$Path, [string]$Text) {
    try {
        $record = Write-EvidenceFile -Path $Path -Text $Text
        $script:evidenceWrites += ,$record
        return $record
    } catch {
        $script:evidenceErrors += ("$Path : " + $_.Exception.Message)
        return [ordered]@{ path = $Path; ok = $false; error = $_.Exception.Message }
    }
}
# Walk the whole ancestor chain.  A component that cannot be inspected counts as unsafe: an unproven
# ancestor is not a safe ancestor.
function Get-ReparseChain([string]$Path) {
    $links = @(); $unreadable = @()
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            try {
                if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { $links += $cursor }
            } catch { $unreadable += ("$cursor : " + $_.Exception.Message) }
        }
        $parent = [IO.Path]::GetDirectoryName($cursor)
        if (-not $parent -or $parent -eq $cursor) { break }
        $cursor = $parent
    }
    return [ordered]@{ reparse = $links; unreadable = $unreadable; safe = ($links.Count -eq 0 -and $unreadable.Count -eq 0) }
}
# The evidence directory must be a brand-new leaf under local/issue9* and its ancestor chain must be free
# of reparse points *before* it is created: the check is not a post-hoc description of where we wrote.
function Assert-NewEvidenceRoot([string]$Path, [string]$LocalRoot, [string]$Purpose) {
    $full = [IO.Path]::GetFullPath($Path)
    $local = [IO.Path]::GetFullPath($LocalRoot).TrimEnd('\')
    if (-not $full.StartsWith($local + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "OUTPUT_GUARD[$Purpose]: $full is outside $local"
    }
    $relative = $full.Substring($local.Length + 1)
    if ($relative.Split('\')[0] -notmatch '^issue9') {
        throw "OUTPUT_GUARD[$Purpose]: $full is not under a local/issue9* directory"
    }
    if (Test-Path -LiteralPath $full) { throw "OUTPUT_GUARD[$Purpose]: $full already exists; a batch directory is never reused" }
    $chain = Get-ReparseChain $full
    if (-not $chain.safe) {
        throw "OUTPUT_GUARD[$Purpose]: unsafe ancestor chain (reparse=$($chain.reparse -join ';'); unreadable=$($chain.unreadable -join ';'))"
    }
    return [ordered]@{ purpose = $Purpose; path = $full; existedBefore = $false; reparseAncestors = 0
        ancestorsInspectable = $true; checkedBeforeCreate = $true }
}
function New-OwnedScratch([string]$Prefix, [string]$RunId) {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $tempChain = Get-ReparseChain $tempRoot
    if (-not $tempChain.safe) {
        throw "SCRATCH_GUARD: unsafe Temp ancestor chain (reparse=$($tempChain.reparse -join ';'); unreadable=$($tempChain.unreadable -join ';'))"
    }
    $path = Join-Path $tempRoot ($Prefix + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $path -ErrorAction Stop | Out-Null   # no -Force: a GUID leaf must be new
    $resolved = (Resolve-Path -LiteralPath $path).Path
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetDirectoryName($resolved))
    if (-not $parent.Equals($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "SCRATCH_GUARD: $resolved is not a direct child of $tempRoot"
    }
    $createdUtc = (Get-Date).ToUniversalTime().ToString('o')
    $nonce = [ordered]@{ schema = 1; kind = 'issue9-owned-scratch'; prefix = $Prefix; runId = $RunId
        ownerPid = $PID; createdUtc = $createdUtc; resolved = $resolved }
    $written = Write-EvidenceFile -Path (Join-Path $resolved '.owner.json') -Text ($nonce | ConvertTo-Json -Depth 4)
    return [ordered]@{ path = $resolved; prefix = $Prefix; runId = $RunId; ownerPid = $PID
        createdUtc = $createdUtc; nonceSha256 = $written.sha256; noncePath = $written.path }
}
# A real child process with a recorded identity and a bounded life.  `Start` throwing is a launch failure,
# not a product result.  Output is read asynchronously from the moment of the start, so a killed child can
# never deadlock the wait on a full pipe.
function Invoke-BoundedChild {
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][string]$File,
        [string[]]$Arguments = @(),
        [hashtable]$Environment = @{},
        [string]$WorkingDirectory = '',
        [int]$TimeoutMs = 600000,
        [switch]$CaptureBytes
    )
    $begin = Get-Date
    $record = [ordered]@{
        name = $Name; file = $File; arguments = @($Arguments); workingDirectory = $WorkingDirectory
        beganUtc = $begin.ToUniversalTime().ToString('o'); endedUtc = $null; wallMs = $null
        started = $false; startError = $null; pid = $null; startTimeUtc = $null; image = $null; imageError = $null
        timeoutMs = $TimeoutMs; timedOut = $false; killRequested = $false; killError = $null; killConfirmed = $false
        exitCode = $null; terminal = $false; drainComplete = $false
        stdoutBytes = 0; stderrBytes = 0; stdoutSha256 = $null; stderrSha256 = $null
    }
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $File
    foreach ($argument in $Arguments) { $psi.ArgumentList.Add([string]$argument) }
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    if ($WorkingDirectory) { $psi.WorkingDirectory = $WorkingDirectory }
    foreach ($key in $Environment.Keys) { $psi.Environment[[string]$key] = [string]$Environment[$key] }
    $process = $null
    try { $process = [System.Diagnostics.Process]::Start($psi) }
    catch {
        $record.startError = $_.Exception.Message
        $record.endedUtc = (Get-Date).ToUniversalTime().ToString('o')
        return [ordered]@{ record = $record; stdout = ''; stderr = ''; bytes = [byte[]]@() }
    }
    $record.started = $true
    $record.pid = $process.Id
    # Read the identity while the child is alive: MainModule is not readable once it has exited.
    try { $record.image = $process.MainModule.FileName } catch { $record.imageError = $_.Exception.Message }
    try { $record.startTimeUtc = $process.StartTime.ToUniversalTime().ToString('o') } catch { $record.startTimeUtc = $null }
    if ($CaptureBytes) {
        $buffer = [IO.MemoryStream]::new()
        $stdoutTask = $process.StandardOutput.BaseStream.CopyToAsync($buffer)
    } else {
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    }
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $exited = $process.WaitForExit($TimeoutMs)
    if (-not $exited) {
        $record.timedOut = $true
        $record.killRequested = $true
        try { $process.Kill($true) } catch { $record.killError = $_.Exception.Message }
        $exited = $process.WaitForExit(15000)
        $record.killConfirmed = [bool]$exited
    }
    $record.terminal = [bool]$exited
    if ($exited) { try { $record.exitCode = $process.ExitCode } catch { $record.exitCode = $null } }
    try {
        $drained = [System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]@($stdoutTask, $stderrTask), 15000)
    } catch { $drained = $false }
    $record.drainComplete = [bool]$drained -and $stdoutTask.IsCompleted -and -not $stdoutTask.IsFaulted `
        -and $stderrTask.IsCompleted -and -not $stderrTask.IsFaulted
    $stdoutText = ''
    $bytes = [byte[]]@()
    if ($record.drainComplete) {
        if ($CaptureBytes) { $bytes = $buffer.ToArray() } else { $stdoutText = [string]$stdoutTask.Result }
    }
    $stderrText = if ($record.drainComplete) { [string]$stderrTask.Result } else { '' }
    $stdoutBytes = if ($CaptureBytes) { $bytes } else { [Text.Encoding]::UTF8.GetBytes($stdoutText) }
    $stderrBytes = [Text.Encoding]::UTF8.GetBytes($stderrText)
    $record.stdoutBytes = $stdoutBytes.Length
    $record.stderrBytes = $stderrBytes.Length
    $record.stdoutSha256 = Get-Sha256Hex $stdoutBytes
    $record.stderrSha256 = Get-Sha256Hex $stderrBytes
    $end = Get-Date
    $record.endedUtc = $end.ToUniversalTime().ToString('o')
    $record.wallMs = [int]($end - $begin).TotalMilliseconds
    return [ordered]@{ record = $record; stdout = $stdoutText; stderr = $stderrText; bytes = $bytes }
}
# Freeze the executed copies into the run's own tree and prove each copy equals the live input.
function Copy-FrozenInputs([string]$Scratch, [object[]]$Specs) {
    $frozen = @()
    foreach ($spec in $Specs) {
        $destination = Join-Path $Scratch $spec.rel
        $directory = Split-Path -Path $destination -Parent
        if (-not (Test-Path -LiteralPath $directory)) { New-Item -ItemType Directory -Path $directory -ErrorAction Stop | Out-Null }
        if (Test-Path -LiteralPath $destination) { throw "FREEZE[$($spec.role)]: frozen target already exists: $destination" }
        Copy-Item -LiteralPath $spec.live -Destination $destination -ErrorAction Stop
        $live = Identity $spec.live
        $copy = Identity $destination
        if ($live.sha256 -ne $copy.sha256 -or $live.size -ne $copy.size) {
            throw "FREEZE[$($spec.role)]: frozen copy differs from the live input: $($spec.live) -> $destination ($($live.sha256) vs $($copy.sha256))"
        }
        $frozen += [ordered]@{ role = $spec.role; live = $live.path; frozen = $copy.path
            size = $copy.size; sha256 = $copy.sha256; identicalAtCopy = $true }
    }
    return $frozen
}
function Test-InputFence([object[]]$Before, [string[]]$Paths) {
    if ($Before.Count -ne $Paths.Count) { throw "INPUT_FENCE: bound $($Before.Count) identities for $($Paths.Count) paths" }
    $after = @($Paths | ForEach-Object { Identity $_ })
    $drifted = @()
    for ($i = 0; $i -lt $Before.Count; $i++) {
        if ($Before[$i].sha256 -ne $after[$i].sha256 -or $Before[$i].size -ne $after[$i].size) { $drifted += $Before[$i].path }
    }
    return [ordered]@{ stable = ($drifted.Count -eq 0); drifted = $drifted; checked = $Paths.Count; after = $after }
}
# Verified teardown of the owned Temp tree.  Deletion happens only when ownership (the creation nonce),
# the ancestor chain, every recorded child's lifetime and the live-process scan are all conclusive;
# anything unknown leaves the tree in place and reports why.
function Remove-OwnedScratch([hashtable]$Owned, [object[]]$Children) {
    $info = [ordered]@{
        path = $Owned.path; insideTemp = $false; isDirectTempChild = $false; reparseAncestors = -1
        ancestorsInspectable = $false; ownershipProven = $false; nonceMatches = $false
        files = 0; bytes = 0; recordedChildren = $Children.Count; unprovenChildren = @()
        liveProcesses = @(); unknownProcesses = @(); scan = 'not-run'; blockedReason = @()
        removed = $false; residue = $true
    }
    if (-not (Test-Path -LiteralPath $Owned.path)) {
        $info.removed = $true; $info.residue = $false; $info.blockedReason += 'already-absent'
        return $info
    }
    $resolved = (Resolve-Path -LiteralPath $Owned.path).Path
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $info.insideTemp = $resolved.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)
    $info.isDirectTempChild = $info.insideTemp -and
        ([IO.Path]::GetFullPath([IO.Path]::GetDirectoryName($resolved))).Equals($tempRoot, [StringComparison]::OrdinalIgnoreCase)
    $chain = Get-ReparseChain $resolved
    $info.reparseAncestors = $chain.reparse.Count
    $info.ancestorsInspectable = ($chain.unreadable.Count -eq 0)
    try {
        $nonceText = [IO.File]::ReadAllText($Owned.noncePath)
        $info.nonceMatches = ((Get-TextSha256 $nonceText) -eq $Owned.nonceSha256)
    } catch { $info.blockedReason += ('nonce unreadable: ' + $_.Exception.Message) }
    $info.ownershipProven = $info.nonceMatches
    $files = @(Get-ChildItem -LiteralPath $resolved -File -Recurse -Force -ErrorAction SilentlyContinue)
    $info.files = $files.Count
    $info.bytes = [long](($files | Measure-Object -Property Length -Sum).Sum)
    $info.unprovenChildren = @($Children | Where-Object { -not $_.terminal } | ForEach-Object { $_.name })
    try {
        $processes = @(Get-CimInstance -ClassName Win32_Process -ErrorAction Stop)
        $info.scan = 'cim'
        $createdUtc = [datetime]::Parse($Owned.createdUtc, [Globalization.CultureInfo]::InvariantCulture,
            [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
        foreach ($candidate in $processes) {
            if ($candidate.ProcessId -eq $PID) { continue }
            $executable = [string]$candidate.ExecutablePath
            $commandLine = [string]$candidate.CommandLine
            if ($executable -and $executable.StartsWith($resolved, [StringComparison]::OrdinalIgnoreCase)) {
                $info.liveProcesses += "pid=$($candidate.ProcessId) image=$executable"
                continue
            }
            if ($commandLine -and $commandLine.IndexOf($resolved, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                $info.liveProcesses += "pid=$($candidate.ProcessId) cmdline"
                continue
            }
            if (-not $executable) {
                # An image we cannot name might still be running out of the tree we own; only processes
                # born after this scratch was created can possibly be doing so.
                $born = $null
                try { $born = [datetime]$candidate.CreationDate } catch { $born = $null }
                if ($null -eq $born) { $info.unknownProcesses += "pid=$($candidate.ProcessId) creation-unknown"; continue }
                if ($born.Kind -eq [DateTimeKind]::Unspecified) { $born = [datetime]::SpecifyKind($born, [DateTimeKind]::Local) }
                if ($born.ToUniversalTime() -ge $createdUtc) {
                    $info.unknownProcesses += "pid=$($candidate.ProcessId) image-unknown born=$($born.ToUniversalTime().ToString('o'))"
                }
            }
        }
    } catch { $info.scan = 'failed: ' + $_.Exception.Message }
    $safe = $info.insideTemp -and $info.isDirectTempChild -and $info.reparseAncestors -eq 0 -and
        $info.ancestorsInspectable -and $info.ownershipProven -and $info.unprovenChildren.Count -eq 0 -and
        $info.liveProcesses.Count -eq 0 -and $info.unknownProcesses.Count -eq 0 -and $info.scan -eq 'cim'
    if ($safe) {
        Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
        $info.removed = -not (Test-Path -LiteralPath $resolved)
    } else {
        $info.blockedReason += 'ownership/liveness proof incomplete; refused to delete (unknown is not safe)'
    }
    $info.residue = [bool](Test-Path -LiteralPath $resolved)
    return $info
}
if ($EmitHelpers) { return }

# ---------------------------------------------------------------------------
# main
# ---------------------------------------------------------------------------
$project = Split-Path -Path $PSScriptRoot -Parent
$game = Split-Path -Path $project -Parent
$sourceRoot = Join-Path $project 'src'
$localRoot = Join-Path $project 'local'
$evidenceParent = Join-Path $localRoot 'issue9-source-cause-20261013'
$runId = [guid]::NewGuid().ToString('N')
$out = Join-Path $evidenceParent ('source-cause-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$runnerSelf = $PSCommandPath
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$hostImage = (Get-Process -Id $PID).Path
$gitExe = (Get-Command git -ErrorAction Stop).Source
# The host environment injects GIT_CONFIG_COUNT without the matching keys, which makes every plain git
# call fail with "missing config key GIT_CONFIG_KEY_0"; the child gets a neutralised config instead of
# mutating this process's environment.
$gitEnvironment = @{ GIT_CONFIG_COUNT = '0'; GIT_CONFIG_KEY_0 = 'safe.bareRepository'; GIT_CONFIG_VALUE_0 = 'explicit' }
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$core = Join-Path $game 'BepInEx/core'
$dependencies = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')
$roslynRoot = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$roslynAssemblies = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$fixture = Join-Path $PSScriptRoot 'GoopSourceCauseTests.cs'
$goopSources = @('EtgMultiplayerGoop.cs', 'EtgMultiplayerGoopWire.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerRecoveryReadiness.cs', 'EtgMultiplayerReliableStream.cs')
$frameworkRoot = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"

# The compiler is an input like any other and is bound before the first build, not after the last one: a
# csc that changed underneath the run would otherwise be recorded with the identity it has at reporting
# time, which is exactly the value that proves nothing.
if (-not (Test-Path -LiteralPath $compiler)) { throw "COMPILER_BINDING: not found: $compiler" }
if ($compiler -notmatch 'Framework64/v4\.0\.30319/csc\.exe$') {
    throw "COMPILER_BINDING: unexpected compiler path: $compiler"
}
foreach ($required in @($runnerSelf, $fixture, $extractor, $native, $hostImage, $gitExe) + @($roslynAssemblies | ForEach-Object { Join-Path $roslynRoot $_ })) {
    if (-not (Test-Path -LiteralPath $required)) { throw "INPUT_BINDING: not found: $required" }
}

$evidenceWrites = @()
$evidenceErrors = @()
$cases = @()
$childRecords = @()
$failure = $null
$identityBefore = @()
$inputFence = $null
$wireSourceProof = $null
$scratchInfo = $null
$scratchOwned = $null
$compilerIdentity = $null
$preFixIdentity = $null
$gitIdentity = $null
$frozenInputs = @()
$frozenIdentity = $null
$outGuard = $null
$evidenceRootCreated = $false
$status = 'ABORTED'
$startedUtc = (Get-Date).ToUniversalTime().ToString('o')

try {
    # Output guard first: a refused or pre-existing path is refused *before* anything is created there.
    $outGuard = Assert-NewEvidenceRoot -Path $out -LocalRoot $localRoot -Purpose 'source-cause-evidence'
    New-Item -ItemType Directory -Path $out -ErrorAction Stop | Out-Null
    $evidenceRootCreated = $true
    $createdChain = Get-ReparseChain $out
    if (-not $createdChain.safe) { throw "OUTPUT_GUARD: the created evidence root has an unsafe ancestor chain" }

    $scratchOwned = New-OwnedScratch -Prefix 'issue9-goop-source-cause-' -RunId $runId
    $scratch = $scratchOwned.path
    # Frozen copies of everything the run executes or reads as source of truth.  The extractor resolves
    # Roslyn from its own root, so the mirror keeps the live layout; the compiler, the pwsh host, git and
    # the 7.9 MB game assembly are bound by identity only and are marked `frozen = $false` below.
    $freezeSpecs = @()
    foreach ($file in $goopSources) {
        $freezeSpecs += @{ role = ('src/' + $file); live = (Join-Path $sourceRoot $file); rel = ('frozen/src/' + $file) }
    }
    $freezeSpecs += @{ role = 'tests/GoopSourceCauseTests.cs'; live = $fixture; rel = 'frozen/tests/GoopSourceCauseTests.cs' }
    $freezeSpecs += @{ role = 'tests/test_goop_source_cause.ps1'; live = $runnerSelf; rel = 'frozen/tests/test_goop_source_cause.ps1' }
    $freezeSpecs += @{ role = 'tools/extract_product_members.ps1'; live = $extractor; rel = 'frozen/tools/extract_product_members.ps1' }
    foreach ($assembly in $roslynAssemblies) {
        $freezeSpecs += @{ role = ('tools/sync_audit/bin/Debug/net8.0/' + $assembly); live = (Join-Path $roslynRoot $assembly)
            rel = ('frozen/tools/sync_audit/bin/Debug/net8.0/' + $assembly) }
    }
    # The CLR probes the executable's own directory, so the dependency copies live at the tree root; they
    # are frozen with the same copy-and-verify as the sources.
    foreach ($dependency in $dependencies) {
        $freezeSpecs += @{ role = ('BepInEx/core/' + $dependency); live = (Join-Path $core $dependency); rel = $dependency }
    }
    $frozenInputs = Copy-FrozenInputs -Scratch $scratch -Specs $freezeSpecs
    $frozenSrc = Join-Path $scratch 'frozen/src'
    $frozenFixture = Join-Path $scratch 'frozen/tests/GoopSourceCauseTests.cs'
    $frozenExtractor = Join-Path $scratch 'frozen/tools/extract_product_members.ps1'

    # Input identity: every live input, every frozen copy, taken before the first child process.
    $bindSpecs = @()
    foreach ($file in $goopSources) { $bindSpecs += @{ role = ('src/' + $file); path = (Join-Path $sourceRoot $file); kind = 'live'; frozen = $true } }
    $bindSpecs += @{ role = 'tests/GoopSourceCauseTests.cs'; path = $fixture; kind = 'live'; frozen = $true }
    $bindSpecs += @{ role = 'tests/test_goop_source_cause.ps1'; path = $runnerSelf; kind = 'live'; frozen = $true }
    $bindSpecs += @{ role = 'tools/extract_product_members.ps1'; path = $extractor; kind = 'live'; frozen = $true }
    foreach ($assembly in $roslynAssemblies) { $bindSpecs += @{ role = ('roslyn/' + $assembly); path = (Join-Path $roslynRoot $assembly); kind = 'live'; frozen = $true } }
    foreach ($dependency in $dependencies) { $bindSpecs += @{ role = ('BepInEx/core/' + $dependency); path = (Join-Path $core $dependency); kind = 'live'; frozen = $true } }
    $bindSpecs += @{ role = 'compiler/csc.exe'; path = $compiler; kind = 'live'; frozen = $false }
    $bindSpecs += @{ role = 'host/pwsh.exe'; path = $hostImage; kind = 'live'; frozen = $false }
    $bindSpecs += @{ role = 'host/git.exe'; path = $gitExe; kind = 'live'; frozen = $false }
    $bindSpecs += @{ role = 'native/Assembly-CSharp.dll'; path = $native; kind = 'live'; frozen = $false }
    foreach ($entry in $frozenInputs) { $bindSpecs += @{ role = $entry.role; path = $entry.frozen; kind = 'frozen'; frozen = $true } }
    $identityBefore = @($bindSpecs | ForEach-Object {
        $identity = Identity $_.path
        $identity['role'] = $_.role; $identity['kind'] = $_.kind; $identity['frozenCopy'] = $_.frozen
        $identity
    })
    $compilerIdentity = @($identityBefore | Where-Object { $_.role -eq 'compiler/csc.exe' })[0]
    if (-not $compilerIdentity) { throw 'COMPILER_BINDING: the compiler is not among the bound inputs' }
    # Close the gap between the copy and the bind: the live input must still equal the frozen copy.
    foreach ($entry in $frozenInputs) {
        $live = @($identityBefore | Where-Object { $_.kind -eq 'live' -and $_.path -eq $entry.live })[0]
        if (-not $live) { throw "FREEZE: no live identity bound for $($entry.role)" }
        if ($live.sha256 -ne $entry.sha256 -or $live.size -ne $entry.size) {
            throw "FREEZE[$($entry.role)]: the live input moved between the freeze copy and the identity bind"
        }
    }
    $frozenIdentity = [ordered]@{ count = $frozenInputs.Count; entries = $frozenInputs
        allIdenticalToLiveAtBind = $true; executionUsesFrozenCopies = $true }
    # The retained artefact is the identity, not a second copy of the inputs: the game assembly alone is
    # 7.9 MB and every input is already pinned by size and hash in the fence below.
    Write-CaseEvidence -Path (Join-Path $out 'input-sha256.before.json') -Text ($identityBefore | ConvertTo-Json -Depth 6) | Out-Null

    # The pre-fix side of the byte-43 proof is a pinned commit plus a blob that is read as raw bytes
    # through a recorded child process.  `git show` of the current HEAD would drift into the fixed
    # revision the moment this work is committed and the proof would compare the new walkers with
    # themselves.
    $blobSpec = $PreFixCommit + ':src/EtgMultiplayerGoopWire.cs'
    $gitRead = Invoke-BoundedChild -Name 'git-prefix-blob' -File $gitExe `
        -Arguments @('--no-optional-locks', 'cat-file', 'blob', $blobSpec) `
        -Environment $gitEnvironment -WorkingDirectory $project -TimeoutMs 120000 -CaptureBytes
    $gitIdentity = $gitRead.record
    $childRecords += ,$gitRead.record
    if (-not $gitRead.record.terminal -or -not $gitRead.record.drainComplete -or $gitRead.record.exitCode -ne 0) {
        throw ("WIRE_SOURCE_PROOF: git cat-file failed (exit=$($gitRead.record.exitCode) terminal=$($gitRead.record.terminal) " +
            "drained=$($gitRead.record.drainComplete) startError=$($gitRead.record.startError) stderr=$($gitRead.stderr.Trim()))")
    }
    $preFixBytes = [byte[]]$gitRead.bytes
    $preFixSha = Get-Sha256Hex $preFixBytes
    $preFixIdentity = [ordered]@{ path = ('git:' + $blobSpec); size = $preFixBytes.Length; sha256 = $preFixSha
        child = @{ pid = $gitRead.record.pid; startTimeUtc = $gitRead.record.startTimeUtc; image = $gitRead.record.image } }
    if ($preFixSha -ne $PreFixBlobSha) {
        throw "WIRE_SOURCE_PROOF: pre-fix blob $blobSpec is $preFixSha, expected $PreFixBlobSha"
    }
    $headWire = [System.Text.Encoding]::UTF8.GetString($preFixBytes)
    if ($headWire -notmatch 'public const int OpRecordSize = 44;') {
        throw 'WIRE_SOURCE_PROOF: pre-fix wire source has no 44-byte record'
    }
    $headOffsets = [ordered]@{}
    $walkerMethods = @('public static byte[] BuildOps', 'public static byte[] BuildSettleMarkers',
        'public static bool ValidateOps', 'public static bool TryReadOps')
    foreach ($method in $walkerMethods) { $headOffsets[$method] = Get-RecordByteOffset $headWire $method }
    $headMax = ($headOffsets.Values | Measure-Object -Maximum).Maximum
    $nowOffsets = [ordered]@{}
    $wireText = [IO.File]::ReadAllText((Join-Path $frozenSrc 'EtgMultiplayerGoopWire.cs'))
    foreach ($method in $walkerMethods) {
        $currentMethod = switch ($method) {
            'public static bool ValidateOps' { 'internal static bool ValidateOpsRange' }
            'public static bool TryReadOps' { 'public static bool TryReadOpsInto' }
            default { $method }
        }
        $nowOffsets[$method] = Get-RecordByteOffset $wireText $currentMethod
    }
    $nowMax = ($nowOffsets.Values | Measure-Object -Maximum).Maximum
    # The last field starts at byte 39 and is a 4-byte float, so the pre-fix record uses 0..42 of its 44
    # bytes.  Whatever is left over is written by the CLR's zero fill, not by the walker.
    $lastFieldOffset = 39
    $lastFieldWidth = 4
    $wireSourceProof = [ordered]@{
        preFixSource = "git cat-file blob $blobSpec"
        preFixCommit = $PreFixCommit
        preFixBlobSha256 = $PreFixBlobSha
        preFixBlobBytes = $preFixIdentity.size
        currentWireReadFrom = (Join-Path $frozenSrc 'EtgMultiplayerGoopWire.cs')
        recordSize = 44
        preFixMaxFieldOffset = $headMax
        preFixPerMethod = $headOffsets
        currentMaxFieldOffset = $nowMax
        currentPerMethod = $nowOffsets
        freeBytesAfterPreFixFields = 44 - ($headMax + $lastFieldWidth)
        preFixNamesOffset43 = [bool]($headWire -match 'at \+ 43|OpCauseFormOffset')
        fieldsUnmoved = -not [bool](@($headOffsets.Keys | Where-Object { $nowOffsets[$_] -ne $headOffsets[$_] }).Count)
        formByteConstant = if ($wireText -match 'public const int OpCauseFormOffset = (\d+);') { [int]$Matches[1] } else { -1 }
        currentWriterWritesFormByte = [bool]($wireText -match 'packet\[at \+ OpCauseFormOffset\] = ')
        currentReaderReadsFormByte = [bool]($wireText -match 'data\[at \+ OpCauseFormOffset\]')
    }
    if ($headMax -ne $lastFieldOffset) {
        throw "WIRE_SOURCE_PROOF: pre-fix walkers reach byte $headMax, not the expected $lastFieldOffset"
    }
    if ($wireSourceProof.freeBytesAfterPreFixFields -ne 1) {
        throw "WIRE_SOURCE_PROOF: $($wireSourceProof.freeBytesAfterPreFixFields) bytes were free, expected exactly 1"
    }
    if ($wireSourceProof.preFixNamesOffset43) {
        throw 'WIRE_SOURCE_PROOF: the pre-fix source already mentions byte 43 or the form constant'
    }
    if (-not $wireSourceProof.fieldsUnmoved) {
        throw 'WIRE_SOURCE_PROOF: a record field moved between the pre-fix and current walkers'
    }
    if ($wireSourceProof.formByteConstant -ne 43) {
        throw "WIRE_SOURCE_PROOF: OpCauseFormOffset is $($wireSourceProof.formByteConstant), not 43"
    }
    if (-not $wireSourceProof.currentWriterWritesFormByte -or -not $wireSourceProof.currentReaderReadsFormByte) {
        throw 'WIRE_SOURCE_PROOF: the current wire does not both write and read the form byte'
    }
    Write-Host ("WIRE_SOURCE_PROOF preFixCommit={0} preFixBlob={1} preFixMaxField={2} freeBytes={3} recordSize={4} currentMaxField={5} formByte={6}" -f
        $PreFixCommit, $preFixIdentity.sha256.Substring(0, 12), $headMax, $wireSourceProof.freeBytesAfterPreFixFields, 44, $nowMax, $wireSourceProof.formByteConstant)

    # One build of one source tree: extract the real members from the frozen tree, compile it, run it,
    # then classify what happened without ever promoting an undefined failure to a product result.
    function Invoke-SourceCauseCase {
        param([string]$Name, [string]$Tree, [string]$Kind, [string]$Expectation, [object]$Mutation = $null)
        $work = $scratch
        $members = Join-Path $work ($Name + '.ProductMembers.cs')
        & $frozenExtractor -Source $Tree -Out $members -Usings @('System.Reflection') -Members @{
            'EtgMultiplayerGoop.cs' = @('GoopPublishAllowed', 'GoopRecord', 'GoopAppend', 'GoopPrimitiveExit',
                'GoopCirclePostfix', 'GoopRingPostfix', 'GoopLinePostfix', 'GoopRectPostfix',
                'GoopRemoveCirclePostfix', 'BuildGoopOps', 'RemainingTicks', 'ApplyGoopOp')
        }
        $exe = Join-Path $work ($Name + '.exe')
        $arguments = @('-nologo', '-noconfig', '-utf8output', '-langversion:5', '-optimize+',
            "-out:$exe", "-r:$(Join-Path $scratch 'Mono.Cecil.dll')",
            "-r:$frameworkRoot/System.dll", "-r:$frameworkRoot/System.Core.dll",
            (Join-Path $Tree 'EtgMultiplayerProtocol.cs'), (Join-Path $Tree 'EtgMultiplayerRecoveryReadiness.cs'),
            (Join-Path $Tree 'EtgMultiplayerReliableStream.cs'),
            (Join-Path $Tree 'EtgMultiplayerGoopWire.cs'), $members, $frozenFixture)
        $compile = Invoke-BoundedChild -Name ($Name + '.compile') -File $compiler -Arguments $arguments -TimeoutMs $ChildTimeoutMs
        $script:childRecords += ,$compile.record
        $evidence = @()
        $evidence += Write-CaseEvidence -Path (Join-Path $out ($Name + '.compile.log')) -Text $compile.stdout
        if ($compile.stderr) { $evidence += Write-CaseEvidence -Path (Join-Path $out ($Name + '.compile.stderr.log')) -Text $compile.stderr }
        $run = $null
        $observed = 'inconclusive'
        $reason = ''
        $checks = $null
        $failures = $null
        $failedChecks = @()
        if (-not $compile.record.started) {
            $observed = 'launch-error'; $reason = "compiler start failed: $($compile.record.startError)"
        } elseif ($compile.record.timedOut) {
            $observed = 'harness-timeout'; $reason = 'the compiler exceeded its bounded wait'
        } elseif (-not $compile.record.terminal) {
            $observed = 'harness-unknown'; $reason = 'the compiler lifetime is not proven terminal'
        } elseif (-not $compile.record.drainComplete) {
            $observed = 'harness-unknown'; $reason = 'the compiler output did not drain'
        } elseif ($compile.record.exitCode -ne 0) {
            $observed = 'compile-error'; $reason = "csc exit $($compile.record.exitCode)"
        } else {
            $run = Invoke-BoundedChild -Name ($Name + '.run') -File $exe -Arguments @($native) -TimeoutMs $ChildTimeoutMs
            $script:childRecords += ,$run.record
            $evidence += Write-CaseEvidence -Path (Join-Path $out ($Name + '.run.log')) -Text $run.stdout
            if ($run.stderr) { $evidence += Write-CaseEvidence -Path (Join-Path $out ($Name + '.run.stderr.log')) -Text $run.stderr }
            $lines = @($run.stdout -split "`r?`n")
            $summaryLines = @($lines | Where-Object { $_ -match '^SUMMARY ' })
            $crashLines = @($lines | Where-Object { $_ -match '^CRASH ' })
            if (-not $run.record.started) {
                $observed = 'launch-error'; $reason = "fixture start failed: $($run.record.startError)"
            } elseif ($run.record.timedOut) {
                $observed = 'harness-timeout'; $reason = 'the fixture exceeded its bounded wait'
            } elseif (-not $run.record.terminal) {
                $observed = 'harness-unknown'; $reason = 'the fixture lifetime is not proven terminal'
            } elseif (-not $run.record.drainComplete) {
                $observed = 'harness-unknown'; $reason = 'the fixture output did not drain'
            } elseif ($crashLines.Count -gt 0) {
                $observed = 'fixture-crash'; $reason = $crashLines[0]
            } elseif ($summaryLines.Count -ne 1) {
                $observed = 'no-summary'; $reason = "expected exactly one SUMMARY line, found $($summaryLines.Count)"
            } else {
                $parsed = [regex]::Match($summaryLines[0], '^SUMMARY checks=(\d+) failures=(\d+)')
                if (-not $parsed.Success) {
                    $observed = 'no-summary'; $reason = "unparsable SUMMARY: $($summaryLines[0])"
                } else {
                    $checks = [int]$parsed.Groups[1].Value
                    $failures = [int]$parsed.Groups[2].Value
                    $failedChecks = @($lines | Where-Object { $_ -match '^FAIL ' })
                    if ($failures -gt 0 -and $run.record.exitCode -eq 1) {
                        # A defined product failure: the fixture said so and exited the way it says so.
                        $observed = 'product-fail'
                    } elseif ($failures -eq 0 -and $run.record.exitCode -eq 0) {
                        $observed = 'product-pass'
                    } else {
                        $observed = 'inconsistent-exit'
                        $reason = "SUMMARY failures=$failures disagrees with exit=$($run.record.exitCode)"
                    }
                }
            }
        }
        $undecided = -not ($observed -eq 'product-pass' -or $observed -eq 'product-fail')
        $case = [ordered]@{
            name = $Name; kind = $Kind; expectation = $Expectation; tree = $Tree
            treeIsFrozenCopy = ($Tree -eq $frozenSrc)
            observed = $observed; reason = $reason
            matched = ($observed -eq $Expectation); undecided = $undecided
            definedProductFailure = ($observed -eq 'product-fail')
            killed = [bool]($Kind -eq 'mutant' -and $observed -eq 'product-fail')
            checks = $checks; failures = $failures; failedChecks = $failedChecks
            compile = $compile.record
            run = if ($run) { $run.record } else { $null }
            compileCommand = @($compiler) + $arguments
            runCommand = @($exe, $native)
            evidence = $evidence
            mutation = $Mutation
        }
        # Write-Host, not Write-Output: the function's only pipeline result is the record above.  A compile
        # that did not exit 0 shows its whole diagnostic output; a build that ran shows the fixture's own
        # verdict lines.
        if (-not $compile.record.started -or $compile.record.timedOut -or $compile.record.exitCode -ne 0) {
            @(@($compile.stdout, $compile.stderr) -split "`r?`n") | Where-Object { $_ } | Write-Host
        } else {
            @($compile.stdout -split "`r?`n") | Where-Object { $_ -match '^(PASS|FAIL|SUMMARY|CRASH)' } | Write-Host
        }
        if ($run) { @($run.stdout -split "`r?`n") | Where-Object { $_ -match '^(PASS|FAIL|SUMMARY|CRASH)' } | Write-Host }
        Write-Host ("CASE {0} kind={1} expected={2} observed={3} {4}" -f $Name, $Kind, $Expectation, $observed, $reason)
        return $case
    }

    $positiveControls = @()
    $mutants = @()
    $cases += Invoke-SourceCauseCase -Name 'current' -Tree $frozenSrc -Kind 'positive-control' `
        -Expectation $(if ($ExpectCurrentFailure) { 'product-fail' } else { 'product-pass' })
    if (-not $ExpectCurrentFailure) {
        # Each mutation restores one link of the chain to its pre-fix form or breaks it outright.  A suite
        # that survives one of these is not testing the chain it claims to test.  The targets are counted
        # against the frozen bytes, so a mutation can only hit the tree this run actually compiled.
        $productText = [IO.File]::ReadAllText((Join-Path $frozenSrc 'EtgMultiplayerGoop.cs'))
        $wireFrozenText = [IO.File]::ReadAllText((Join-Path $frozenSrc 'EtgMultiplayerGoopWire.cs'))
        $mutationText = @{ 'EtgMultiplayerGoop.cs' = $productText; 'EtgMultiplayerGoopWire.cs' = $wireFrozenText }
        $mutations = @(
            @{ name = 'prefix-capture-wrote-the-zero'
               file = 'EtgMultiplayerGoop.cs'; old = 'record.sourceCauseId = GoopWire.EncodeSourceCause(sourceCause);'
               new = 'record.sourceCauseId = 0u;' }
            # The literal pre-fix replay calls: the two-argument overloads, whose native default is -1.
            @{ name = 'prefix-replay-used-the-two-argument-circle'
               file = 'EtgMultiplayerGoop.cs'
               old = "manager.AddGoopCircle(new Vector2(op.ax, op.ay), op.bx, sourceCause,`n                        op.suppressSplashes, GoopWire.SourceFrameCountCurrent);"
               new = 'manager.AddGoopCircle(new Vector2(op.ax, op.ay), op.bx);' }
            @{ name = 'prefix-replay-used-the-two-argument-ring'
               file = 'EtgMultiplayerGoop.cs'
               old = "manager.AddGoopRing(new Vector2(op.ax, op.ay), op.bx, op.by, sourceCause,`n                        op.suppressSplashes, GoopWire.SourceFrameCountCurrent);"
               new = 'manager.AddGoopRing(new Vector2(op.ax, op.ay), op.bx, op.by);' }
            @{ name = 'shapeless-entry-invents-a-cause'
               file = 'EtgMultiplayerGoop.cs'
               old = "GoopRecord(plugin, __instance, GoopWire.OpLine, p1.x, p1.y, p2.x, p2.y, radius, GoopWire.SourceCauseNone, false);"
               new = "GoopRecord(plugin, __instance, GoopWire.OpLine, p1.x, p1.y, p2.x, p2.y, radius, 777, false);" }
            # The form byte is the whole compatibility story, so every half of it is killed separately:
            # stop writing it and a real 0 becomes indistinguishable from a pre-fix sender; stop reading
            # it and an unknown sender's word is trusted as a cause the host never recorded; trust only
            # the word and a legacy record smuggles in causality on top of that.
            @{ name = 'form-byte-not-written'
               file = 'EtgMultiplayerGoopWire.cs'
               old = "                packet[at + OpCauseFormOffset] = op.suppressSplashes`n                    ? (byte)(CauseFormExact | CauseFormSplashBit) : CauseFormExact;`n                packet[at + 22] = op.kind;"
               new = "                packet[at + 22] = op.kind;" }
            @{ name = 'unknown-form-treated-as-exact'
               file = 'EtgMultiplayerGoopWire.cs'
               old = 'return (form & ~CauseFormSplashBit) == CauseFormExact;'
               new = 'return true;' }
            @{ name = 'legacy-word-is-trusted'
               file = 'EtgMultiplayerGoopWire.cs'
               old = 'if (!CauseFormIsExact(data[at + OpCauseFormOffset])) return EncodeSourceCause(SourceCauseNone);'
               new = 'if (false) return EncodeSourceCause(SourceCauseNone);' }
            @{ name = 'splash-bit-ignored-on-replay'
               file = 'EtgMultiplayerGoop.cs'
               old = "AddGoopCircle(new Vector2(op.ax, op.ay), op.bx, sourceCause,`n                        op.suppressSplashes, GoopWire.SourceFrameCountCurrent);"
               new = "AddGoopCircle(new Vector2(op.ax, op.ay), op.bx, sourceCause,`n                        false, GoopWire.SourceFrameCountCurrent);" }
            @{ name = 'splash-bit-ignored-on-ring-replay'
               file = 'EtgMultiplayerGoop.cs'
               old = "AddGoopRing(new Vector2(op.ax, op.ay), op.bx, op.by, sourceCause,`n                        op.suppressSplashes, GoopWire.SourceFrameCountCurrent);"
               new = "AddGoopRing(new Vector2(op.ax, op.ay), op.bx, op.by, sourceCause,`n                        false, GoopWire.SourceFrameCountCurrent);" }
            @{ name = 'splash-bit-never-captured'
               file = 'EtgMultiplayerGoop.cs'
               old = 'record.suppressSplashes = suppressSplashes;'
               new = 'record.suppressSplashes = false;' }
            # A legacy record that happens to have the splash bit set must not suppress either: the bit is
            # only a fact on an exact form.
            @{ name = 'splash-bit-read-from-a-legacy-record'
               file = 'EtgMultiplayerGoopWire.cs'
               old = 'return CauseFormIsExact(form) && (form & CauseFormSplashBit) != 0;'
               new = 'return (form & CauseFormSplashBit) != 0;' }
        )
        foreach ($mutation in $mutations) {
            $tree = Join-Path $scratch ('mut-' + $mutation.name)
            New-Item -ItemType Directory -Path $tree -ErrorAction Stop | Out-Null
            foreach ($file in $goopSources) { Copy-Item -LiteralPath (Join-Path $frozenSrc $file) -Destination $tree }
            $target = Join-Path $tree $mutation.file
            $text = $mutationText[$mutation.file]
            $count = ([regex]::Matches($text, [regex]::Escape($mutation.old))).Count
            if ($count -ne 1) { throw "Mutation target is not unique: $($mutation.name) found=$count" }
            [IO.File]::WriteAllText($target, $text.Replace($mutation.old, $mutation.new))
            $cases += Invoke-SourceCauseCase -Name ('mut-' + $mutation.name) -Tree $tree -Kind 'mutant' `
                -Expectation 'product-fail' -Mutation ([ordered]@{ file = $mutation.file; old = $mutation.old
                    new = $mutation.new; matches = $count; treeDerivedFrom = $frozenSrc; treeSha256 = (Get-FileHash -LiteralPath $target).Hash })
        }
    }

    # Fence after the run: the result is only this revision's if every bound byte still matches.  Both the
    # live inputs and the frozen copies are re-taken, so an edit to either side aborts the run.
    $inputFence = Test-InputFence $identityBefore @($bindSpecs | ForEach-Object { $_.path })
    if (-not $inputFence.stable) {
        throw "INPUT_FENCE: inputs changed during the run: $($inputFence.drifted -join ', ')"
    }
} catch {
    $failure = $_
    if (-not $inputFence) {
        $inputFence = [ordered]@{ stable = $false; drifted = @(); after = @()
            note = 'fence not reached: ' + $failure.Exception.Message }
    }
} finally {
    # Tear the scratch tree down before reporting, and prove the removal instead of asserting it.  Runs on
    # every path, including a throw above; an unproven tree is left in place and reported as residue.
    if ($scratchOwned) { $scratchInfo = Remove-OwnedScratch -Owned $scratchOwned -Children $childRecords } 
    else { $scratchInfo = [ordered]@{ created = $false; removed = $null; residue = $null; blockedReason = @('scratch was never created') } }
    $positiveControls = @($cases | Where-Object { $_.kind -eq 'positive-control' })
    $mutants = @($cases | Where-Object { $_.kind -eq 'mutant' })
    $unmatched = @($cases | Where-Object { -not $_.matched })
    $undecidedCases = @($cases | Where-Object { $_.undecided })
    $killed = @($mutants | Where-Object { $_.killed })
    $survived = @($mutants | Where-Object { -not $_.killed -and -not $_.undecided })
    $productRed = @($unmatched | Where-Object { -not $_.undecided })
    $cleanupOk = [bool]($scratchInfo.removed -eq $true -and $scratchInfo.residue -eq $false)
    $evidenceOk = ($evidenceErrors.Count -eq 0)
    $fenceOk = [bool]$inputFence.stable
    if ($failure) { $status = 'ABORTED' }
    elseif (-not $evidenceRootCreated) { $status = 'ABORTED' }
    elseif (-not $fenceOk) { $status = 'ABORTED' }
    elseif (-not $cleanupOk) { $status = 'FAIL' }
    elseif (-not $evidenceOk) { $status = 'FAIL' }
    elseif ($cases.Count -eq 0) { $status = 'ABORTED' }
    elseif ($productRed.Count -gt 0) { $status = 'FAIL' }
    elseif ($undecidedCases.Count -gt 0) { $status = 'INCONCLUSIVE' }
    else { $status = 'PASS' }
    $outputs = @()
    if ($evidenceRootCreated) { $outputs = @(Get-ChildItem -LiteralPath $out -File -Recurse | ForEach-Object { Identity $_.FullName }) }
    $result = [ordered]@{
        status = $status; issue = 9; suite = 'goop-source-cause'; runner = 'tests/test_goop_source_cause.ps1'
        runId = $runId; startedUtc = $startedUtc; finishedUtc = (Get-Date).ToUniversalTime().ToString('o')
        mode = $(if ($ExpectCurrentFailure) { 'red-on-current' } else { 'full' })
        error = $(if ($failure) { $failure.Exception.Message } else { $null })
        nativeUnityExecution = $false; realCaptureWireApply = $true; actualHarmony = $false
        childTimeoutMs = $ChildTimeoutMs; exitCodeContract = @{ '0' = 'PASS'; '1' = 'FAIL'; '2' = 'ABORTED'; '3' = 'INCONCLUSIVE' }
        positiveControls = $positiveControls
        mutants = $mutants
        counts = [ordered]@{ positiveControls = $positiveControls.Count
            positiveControlsMatched = @($positiveControls | Where-Object { $_.matched }).Count
            mutants = $mutants.Count; mutantsKilled = $killed.Count; mutantsSurvived = $survived.Count
            undecided = $undecidedCases.Count; productRed = $productRed.Count
            unmatched = @($unmatched | ForEach-Object { $_.name })
            killedNames = @($killed | ForEach-Object { $_.name })
            survivedNames = @($survived | ForEach-Object { $_.name })
            undecidedNames = @($undecidedCases | ForEach-Object { $_.name }) }
        cases = $cases
        inputs = [ordered]@{ bound = $identityBefore; frozen = $frozenIdentity; fence = $inputFence }
        outputs = $outputs
        wireSourceProof = $wireSourceProof
        scratch = $scratchInfo
        evidence = [ordered]@{ directory = $(if ($evidenceRootCreated) { $out } else { $null })
            guard = $outGuard; created = $evidenceRootCreated
            writes = $evidenceWrites; errors = $evidenceErrors }
        sources = [ordered]@{ extractor = [ordered]@{ live = $extractor; frozen = $frozenExtractor }
            compiler = $compilerIdentity
            host = $hostImage; git = $gitExe; native = $native; gitChild = $gitIdentity
            powerShellVersion = $PSVersionTable.PSVersion.ToString()
            preFixBlob = $preFixIdentity
            roslyn = @($roslynAssemblies | ForEach-Object { Join-Path $roslynRoot $_ }) }
    }
    if ($evidenceRootCreated) {
        # result.json carries the status as it was computed; a write that fails below can still turn the
        # verdict into FAIL, so the final status and the superseded flag are recorded next to the write
        # record (and printed on stdout) instead of being silently written into the past.
        $recordedStatus = $status
        $resultWrite = Write-CaseEvidence -Path (Join-Path $out 'result.json') -Text ($result | ConvertTo-Json -Depth 12)
        if ($evidenceErrors.Count -gt 0 -and $status -eq 'PASS') { $status = 'FAIL' }
        Write-CaseEvidence -Path (Join-Path $out 'result.write.json') -Text ([ordered]@{
            note = 'write record for result.json (CreateNew + Flush(true) + read-back)'
            recordedStatus = $recordedStatus; finalStatus = $status; superseded = ($recordedStatus -ne $status)
            runId = $runId
            result = $resultWrite; evidenceErrors = $evidenceErrors; scratch = $scratchInfo } | ConvertTo-Json -Depth 8) | Out-Null
        if ($evidenceErrors.Count -gt 0 -and $status -eq 'PASS') { $status = 'FAIL' }
    }
}
if (-not $evidenceRootCreated) {
    $guardPath = if ($outGuard) { $outGuard.path } else { $out }
    Write-Output ("GOOP_SOURCE_CAUSE_ABORTED status=ABORTED no evidence directory was created (refused or unsafe output path: {0})" -f $guardPath)
    exit 2
}
Write-Output ("GOOP_SOURCE_CAUSE {0} status={1} positive={2}/{3} mutants={4} killed={5} survived={6} undecided={7} checks={8}" -f
    $out, $status,
    @($positiveControls | Where-Object { $_.matched }).Count, $positiveControls.Count,
    $mutants.Count, @($mutants | Where-Object { $_.killed }).Count,
    @($mutants | Where-Object { -not $_.killed -and -not $_.undecided }).Count,
    @($cases | Where-Object { $_.undecided }).Count,
    @($positiveControls | Where-Object { $_.checks } | ForEach-Object { $_.checks } | Select-Object -First 1))
if ($status -eq 'PASS') { exit 0 }
if ($status -eq 'FAIL') {
    throw ("Goop source-causality regression failed (status FAIL): unmatched=$( @($cases | Where-Object { -not $_.matched -and -not $_.undecided }).Count ) " +
        "cleanup=$($scratchInfo.removed) evidenceErrors=$($evidenceErrors.Count); evidence retained in $out")
}
if ($status -eq 'INCONCLUSIVE') {
    Write-Output ("GOOP_SOURCE_CAUSE_INCONCLUSIVE no defined product failure; undefined exits only: " +
        (@($cases | Where-Object { $_.undecided } | ForEach-Object { "$($_.name)=$($_.observed)" }) -join ',' ) + "; evidence in $out")
    exit 3
}
Write-Output ("GOOP_SOURCE_CAUSE_ABORTED status=ABORTED reason={0}; evidence in {1}" -f
    $(if ($failure) { $failure.Exception.Message } else { 'no failure recorded' }), $out)
exit 2
