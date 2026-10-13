# Narrow, self-cleaning review runner for the AuthoredAudio chain (issue #13 / H).
# It owns exactly one fresh GUID fixture under %TEMP%, delegates compilation and extraction to
# tests/test_authored_audio_capture.ps1 (same fixtures, no duplicated build logic), records the
# identity of every real input before and after the synchronous child run, verifies that the child
# really compiled the caller's sources, and always removes the fixture. The stages are fenced
# independently: a failure in one stage still runs the others, every failure is recorded, and any
# of them makes the run non-zero. The result file is created with CreateNew, never overwritten.
# It never scans old %TEMP%, local/ or build/ content and never copies a product DLL into local/.
param(
    [string]$SourceDirectory = '',
    [string]$Label = 'review',
    [string]$ResultPath = '',
    [int]$ChildTimeoutSeconds = 300,
    [ValidateSet('', 'drift', 'binding', 'cleanup')][string]$SelfTestFault = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$pwsh = (Get-Process -Id $PID).Path

$guid = [guid]::NewGuid().ToString('N')
if (!$ResultPath) { $ResultPath = Join-Path $project "local/issue13-audio-20261013/review-$guid.json" }
$ResultPath = [IO.Path]::GetFullPath($ResultPath)

$problems = New-Object 'System.Collections.Generic.List[string]'
function Add-Problem { param([string]$Text) $script:problems.Add($Text) }

# Absolute path under TEMP with every ancestor up to the volume root free of reparse points.
function Assert-SafePath {
    param([string]$Path, [switch]$MustExist)
    $full = [IO.Path]::GetFullPath($Path)
    if (![IO.Path]::IsPathRooted($full)) { throw "not an absolute path: $Path" }
    if (!$full.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "path must live under TEMP: $full"
    }
    if ($MustExist -and !(Test-Path -LiteralPath $full)) { throw "path is missing: $full" }
    $probe = New-Object IO.DirectoryInfo($full)
    if (!$MustExist) { $probe = $probe.Parent }
    while ($null -ne $probe) {
        if (($probe.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "reparse point in path ancestry: $($probe.FullName)"
        }
        if ($null -eq $probe.Parent) { break }
        $probe = $probe.Parent
    }
    return $full
}

function Get-Identity {
    param([string[]]$Paths)
    $list = @()
    foreach ($path in $Paths) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
            $list += @{ path = $path; bytes = $null; sha256 = 'MISSING' }
            continue
        }
        try {
            $item = Get-Item -LiteralPath $path
            $list += @{ path = $item.FullName; bytes = $item.Length
                sha256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash }
        } catch {
            $list += @{ path = $path; bytes = $null; sha256 = "UNREADABLE: $($_.Exception.Message)" }
        }
    }
    return ,$list
}

function Compare-Identity {
    param($Before, $After)
    $changed = @()
    foreach ($entry in $Before) {
        $now = @($After | Where-Object { $_.path -eq $entry.path })[0]
        if ($null -eq $now) { $changed += "$($entry.path) vanished"; continue }
        if ($now.sha256 -ne $entry.sha256) { $changed += "$($entry.path) $($entry.sha256) -> $($now.sha256)" }
    }
    # A joined string, so an empty result can never come back as a phantom array element.
    return (@($changed) -join '; ')
}

# Real dependency check: no process image inside the fixture and no process whose command line
# still references it. It never allow-lists a process by name. Both enumerations are strict: a
# scan error must never be mistaken for "nobody is using the fixture", so it propagates and the
# caller records a blocked cleanup. Per-process image paths that cannot be read are counted
# separately and reported, never silently dropped. Returns a hashtable, not a bare string.
function Get-FixtureDependents {
    param([string]$Root)
    $found = @()
    $unreadable = 0
    foreach ($proc in @(Get-Process -ErrorAction Stop)) {
        try {
            if ($proc.Path -and $proc.Path.StartsWith($Root, [StringComparison]::OrdinalIgnoreCase)) {
                $found += "image $($proc.ProcessName):$($proc.Id)"
            }
        } catch { $unreadable++ }
    }
    foreach ($cim in @(Get-CimInstance Win32_Process -ErrorAction Stop)) {
        $line = [string]$cim.CommandLine
        if ($line -and $line.IndexOf($Root, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $found += "commandline $($cim.Name):$($cim.ProcessId)"
        }
    }
    return [ordered]@{
        dependents = (@($found) -join '; ')
        unreadableImagePaths = $unreadable
        scanned = $true
    }
}

$productNames = @(
    'EtgMultiplayerAuthoredAudioCapture.cs', 'EtgMultiplayerAuthoredAudioEmitterLease.cs',
    'EtgMultiplayerAuthoredAudioJournal.cs', 'EtgMultiplayerAuthoredAudioDelivery.cs',
    'EtgMultiplayerAuthoredAudioTransport.cs', 'EtgMultiplayerAuthoredAudioPlayback.cs',
    'EtgMultiplayerMod.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerSteamBridge.cs'
)
$sourceFiles = @($productNames | ForEach-Object { Join-Path $SourceDirectory $_ })
$bepInEx = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = Split-Path -Parent $compiler
$references = @(
    (Join-Path $bepInEx '0Harmony.dll'), (Join-Path $bepInEx 'Mono.Cecil.dll'),
    (Join-Path $bepInEx 'MonoMod.Utils.dll'), (Join-Path $bepInEx 'MonoMod.RuntimeDetour.dll'),
    (Join-Path $framework 'System.dll')
)
$fixtureFiles = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'AuthoredAudio*.cs' -File |
    ForEach-Object { $_.FullName })
$fixtureFiles += (Join-Path $PSScriptRoot 'test_authored_audio_capture.ps1')
$fixtureFiles += $PSCommandPath
$watched = @($sourceFiles + $references + @($compiler,
    (Join-Path $project 'tools/extract_product_members.ps1')) + $fixtureFiles)

$fixture = Join-Path $tempRoot "i13-review-$guid"
$null = Assert-SafePath -Path $fixture
$null = New-Item -ItemType Directory -Path $fixture
$fixture = Assert-SafePath -Path $fixture -MustExist

$started = Get-Date
$before = @(); $after = @(); $changed = @(); $identityError = $null
$childPid = $null; $childStart = $null; $childExit = $null; $childTimedOut = $false
$childTerminal = $null
$childSeconds = $null; $childError = $null; $childOut = ''; $childResult = $null
$summary = ''; $failures = @(); $observations = @(); $compileErrors = @(); $bindings = @()
$sourceBound = $null; $cleanupBlocked = @(); $fixtureRemoved = $false; $fixtureBytes = 0
$resultPathWritten = $false; $resultError = $null

# --- stage 1: input identity before the run ------------------------------------------------
try {
    $before = Get-Identity -Paths $watched
    foreach ($entry in $before) {
        if ($entry.sha256 -eq 'MISSING') { Add-Problem "input missing before run: $($entry.path)" }
        elseif ($entry.sha256 -like 'UNREADABLE*') { Add-Problem "input unreadable before run: $($entry.path)" }
    }
    if ($SelfTestFault -eq 'drift') {
        $driftTarget = Join-Path $SourceDirectory 'EtgMultiplayerAuthoredAudioPlayback.cs'
        if (!$driftTarget.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
            Add-Problem 'selftest drift refused: source directory is not under TEMP'
        } else {
            Add-Content -LiteralPath $driftTarget -Value '// selftest drift' -Encoding utf8
        }
    }
} catch {
    $identityError = $_.Exception.Message
    Add-Problem "identity stage (before) failed: $identityError"
}

$cleanupDone = $false; $resultDone = $false; $processScan = $null

# Cleanup and the result are functions so one outer try/finally can guarantee both. Each stays
# independently fenced: an internal throw becomes a recorded problem, never an escape.
function Invoke-ReviewCleanup {
    $script:cleanupDone = $true
    try {
        $script:fixture = Assert-SafePath -Path $script:fixture -MustExist
        if ($script:SelfTestFault -eq 'cleanup') {
            $null = New-Item -ItemType Junction -Path (Join-Path $script:fixture 'selftest-link') -Target $script:fixture
        }
        $reparse = @(Get-ChildItem -LiteralPath $script:fixture -Recurse -Force -ErrorAction Stop |
            Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })
        if ($reparse.Count -gt 0) { $script:cleanupBlocked += "reparse point inside fixture: $($reparse[0].FullName)" }
        $scan = Get-FixtureDependents -Root $script:fixture
        $script:processScan = $scan
        if ($scan.dependents) { $script:cleanupBlocked += "active dependent: $($scan.dependents)" }
        if ($null -ne $script:childPid) {
            # Terminal state is confirmed here, timeout or not: nothing is removed while a child
            # process might still hold the fixture. Only "process not found" counts as gone; any
            # other scan error propagates and blocks the cleanup instead of pretending it is free.
            $still = $null
            try { $still = Get-Process -Id $script:childPid -ErrorAction Stop }
            catch [Microsoft.PowerShell.Commands.ProcessCommandException] { $still = $null }
            if ($null -ne $still) { $script:cleanupBlocked += "child process $($script:childPid) is still alive (terminal state unconfirmed)" }
        }
        $script:fixtureBytes = [int64](Get-ChildItem -LiteralPath $script:fixture -Recurse -File -ErrorAction Stop |
            Measure-Object -Property Length -Sum).Sum
        if ($script:cleanupBlocked.Count -eq 0) {
            Remove-Item -LiteralPath $script:fixture -Recurse -Force -ErrorAction Stop
        }
        if (Test-Path -LiteralPath $script:fixture) { $script:cleanupBlocked += 'fixture residue remains' }
        else { $script:fixtureRemoved = $true }
    } catch {
        $script:cleanupBlocked += "cleanup stage failed: $($_.Exception.Message)"
        if (Test-Path -LiteralPath $script:fixture) { $script:cleanupBlocked += 'fixture residue remains' }
    }
    foreach ($entry in $script:cleanupBlocked) { Add-Problem "cleanup blocked: $entry" }
}

function Write-ReviewResult {
    $script:resultDone = $true
    try {
        $result = [ordered]@{
            schema = 'issue13-dsh-audio-review-run-v2'
            label = $script:Label
            guid = $script:guid
            started = $script:started.ToString('o')
            finished = (Get-Date).ToString('o')
            sourceDirectory = $script:SourceDirectory
            fixture = $script:fixture
            fixtureRemoved = $script:fixtureRemoved
            fixtureBytes = $script:fixtureBytes
            childCommand = $script:childLine
            childPid = $script:childPid
            childStarted = $script:childStart
            childExit = $script:childExit
            childSeconds = $script:childSeconds
            childTimedOut = $script:childTimedOut
            childTerminal = $script:childTerminal
            childOutput = $script:childOut
            childError = $script:childError
            compileErrors = @($script:compileErrors | Select-Object -First 5)
            childResult = if ($null -eq $script:childResult) { $null } else { [ordered]@{
                compileExit = $script:childResult.compileExit; testExit = $script:childResult.testExit
                source = $script:childResult.source; nativeUnityExecution = $script:childResult.nativeUnityExecution } }
            childLog = 'review-runner.log'
            summary = $script:summary
            failures = $script:failures
            observations = $script:observations
            sourceBound = $script:sourceBound
            bindings = $script:bindings
            selfTestFault = $script:SelfTestFault
            inputs = [ordered]@{ before = $script:before; after = $script:after; changed = $script:changed
                stable = [string]::IsNullOrEmpty($script:changed); error = $script:identityError }
            cleanup = [ordered]@{ verified = ($script:cleanupBlocked.Count -eq 0); removed = $script:fixtureRemoved
                bytes = $script:fixtureBytes; blocked = @($script:cleanupBlocked); processScan = $script:processScan }
            problems = @($script:problems)
            passed = ($script:problems.Count -eq 0)
            entryPoint = 'tests/test_authored_audio_review.ps1'
            scope = 'Offline CLR only: actual product sources compiled with .NET Framework csc and run in process. No Unity/Wwise native execution, no game start, no deployment, no DLL copy into local/. Old TEMP/local/build content is never scanned.'
        }
        $json = $result | ConvertTo-Json -Depth 8
        $stream = [IO.File]::Open($script:ResultPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($json)
            $stream.Write($bytes, 0, $bytes.Length)
            $stream.Flush()
        } finally { $stream.Dispose() }
        $script:resultPathWritten = $true
    } catch {
        $script:resultError = $_.Exception.Message
        Add-Problem "result stage failed: $script:resultError"
    }
}

# --- stages 2-6: one outer try/finally guarantees cleanup and the result --------------------
try {
# --- stage 2: the child run, real pid, bounded terminal state -------------------------------
$child = Join-Path $PSScriptRoot 'test_authored_audio_capture.ps1'
$childArgs = @('-NoProfile', '-File', $child, '-SourceDirectory', $SourceDirectory,
    '-Label', $Label, '-OutputRoot', $fixture, '-Journal', '-Transport', '-Playback')
$childLine = (@($pwsh) + $childArgs) -join ' '
try {
    $stdout = Join-Path $fixture 'review-child.out.log'
    $stderr = Join-Path $fixture 'review-child.err.log'
    $quoted = @($childArgs | ForEach-Object { '"' + $_ + '"' })
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $proc = Start-Process -FilePath $pwsh -ArgumentList $quoted -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $childPid = $proc.Id
    $childStart = $proc.StartTime.ToString('o')
    $exited = $proc.WaitForExit($ChildTimeoutSeconds * 1000)
    if (!$exited) {
        $childTimedOut = $true
        Add-Problem "child $childPid exceeded $ChildTimeoutSeconds s and was killed"
        try { $proc.Kill($true) } catch { }
        # A timeout is not a terminal state on its own: confirm it before anything is removed.
        $exited = $proc.WaitForExit(10000)
        if (!$exited) { Add-Problem "child $childPid still alive after kill: terminal state unconfirmed" }
    }
    $childTerminal = [bool]$exited
    $childExit = $proc.ExitCode
    $watch.Stop()
    $childSeconds = [math]::Round($watch.Elapsed.TotalSeconds, 3)
    $raw = @(Get-Content -LiteralPath $stdout -ErrorAction SilentlyContinue) +
        @(Get-Content -LiteralPath $stderr -ErrorAction SilentlyContinue)
    $raw | Set-Content -LiteralPath (Join-Path $fixture 'review-runner.log') -Encoding utf8
    if ($childExit -ne 0) { Add-Problem "child exit code $childExit" }
    if (!$childTerminal) { Add-Problem 'child did not reach a terminal state inside the timeout' }
    $announced = @($raw | Select-String -Pattern '^AUDIO_OUTPUT ' | Select-Object -Last 1)
    if ($announced.Count -eq 0) { Add-Problem 'child announced no AUDIO_OUTPUT' }
    else {
        $childOut = ($announced[0].Line -replace '^AUDIO_OUTPUT ', '').Trim()
        if (!(Test-Path -LiteralPath $childOut)) { Add-Problem "child output missing: $childOut" }
        else {
            foreach ($name in @('compile.log', 'run.log', 'result.json')) {
                if (!(Test-Path -LiteralPath (Join-Path $childOut $name))) {
                    Add-Problem "child produced no $name"
                }
            }
            $compilePath = Join-Path $childOut 'compile.log'
            if (Test-Path -LiteralPath $compilePath) {
                $compileErrors = @(Get-Content -LiteralPath $compilePath |
                    Select-String -Pattern 'error [A-Z]{2}[0-9]{4}' | ForEach-Object { $_.Line })
                if ($compileErrors.Count -gt 0) { Add-Problem "child compile reported $($compileErrors.Count) errors" }
            }
            $runPath = Join-Path $childOut 'run.log'
            if (Test-Path -LiteralPath $runPath) {
                $runLines = Get-Content -LiteralPath $runPath
                $summary = @($runLines | Select-String -Pattern '^SUMMARY' | Select-Object -Last 1).Line
                $failures = @($runLines | Select-String -Pattern '^FAIL' | ForEach-Object { $_.Line })
                $observations = @($runLines | Select-String -Pattern '^WIRE_STATE' | ForEach-Object { $_.Line })
            }
            $childResultFile = Join-Path $childOut 'result.json'
            if (Test-Path -LiteralPath $childResultFile) {
                $childResult = Get-Content -LiteralPath $childResultFile -Raw | ConvertFrom-Json
                if ($childResult.compileExit -ne 0) { Add-Problem "child result compileExit $($childResult.compileExit)" }
                if ($childResult.testExit -ne 0) { Add-Problem "child result testExit $($childResult.testExit)" }
            }
            # --- stage 3: the child must really have compiled the caller's sources -------------
            foreach ($name in $productNames) {
                $copiedPath = Join-Path $childOut "inputs/$name"
                $originalPath = Join-Path $SourceDirectory $name
                if (!(Test-Path -LiteralPath $copiedPath) -or !(Test-Path -LiteralPath $originalPath)) {
                    $bindings += @{ file = $name; bound = $false; detail = 'missing copy or source' }
                    continue
                }
                $copiedHash = (Get-FileHash -LiteralPath $copiedPath -Algorithm SHA256).Hash
                $originalHash = (Get-FileHash -LiteralPath $originalPath -Algorithm SHA256).Hash
                $bound = ($copiedHash -eq $originalHash)
                $bindings += @{ file = $name; bound = $bound; copied = $copiedHash; source = $originalHash }
            }
            $sourceBound = (@($bindings | Where-Object { !$_.bound }).Count -eq 0)
            if (!$sourceBound) { Add-Problem 'child inputs are not bound to the source directory' }
            if ($SelfTestFault -eq 'binding') {
                $sourceBound = $false
                Add-Problem 'selftest binding fault'
            }
        }
    }
    if ($summary -notmatch 'failures=0') { Add-Problem "suite reported failures: $summary" }
} catch {
    $childError = $_.Exception.Message
    Add-Problem "child stage failed: $childError"
}

# --- stage 4: identity after the run, drift is fatal ---------------------------------------
try {
    $after = Get-Identity -Paths $watched
    $changed = Compare-Identity -Before $before -After $after
    if ($changed) { Add-Problem "input drifted during the run: $changed" }
} catch {
    Add-Problem "identity stage (after) failed: $($_.Exception.Message)"
}

    Invoke-ReviewCleanup

    Write-ReviewResult
} catch {
    Add-Problem "unhandled stage error: $($_.Exception.Message)"
} finally {
    # The outer finally is the guarantee: even an unhandled stage error still cleans the fixture
    # and still writes the result receipt.
    if (!$cleanupDone) { Invoke-ReviewCleanup }
    if (!$resultDone) { Write-ReviewResult }
}

if ($resultPathWritten) { Write-Output "REVIEW_RESULT $ResultPath" }
$problems | ForEach-Object { Write-Output "PROBLEM $_" }
if ($problems.Count -gt 0) {
    Write-Error "review failed: $($problems.Count) problem(s); first=$($problems[0])"
    exit 1
}
if (!$resultPathWritten) {
    Write-Error "review failed: result not written ($resultError)"
    exit 1
}
exit 0
