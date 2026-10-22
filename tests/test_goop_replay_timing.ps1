param([switch]$ExpectCurrentFailure, [string]$Label = 'current')
# Issue #9 Goop replay-timing / frame-stamp characterisation suite (I17 static candidate, I18
# safety pass).
#
# The product members under test are extracted verbatim from src/EtgMultiplayerGoop.cs by
# tools/extract_product_members.ps1, so the suite runs the real capture chain (GoopPublishAllowed,
# GoopRecord, the five primitive postfixes and the six transformation postfixes).  The Unity/native
# entries are stand-ins whose bodies cite the shipping IL offsets; the suite re-checks that IL with
# Cecil in the same run, so the model is audited rather than asserted.
#
# Safety properties this script keeps, so its evidence means something:
#   * no arbitrary output root: `-Label` is validated as a file-name component and every artefact
#     lands under the fixed evidence root with a fresh timestamped name;
#   * the compiler, the extractor, the game assembly, the fixture and every product source are
#     hashed before the first build and again after the last one, and the extracted member spans
#     (the extractor's own identity file) are recorded with the result;
#   * every child process is registered the moment it starts (pid + process start time) and waited
#     for with a bound; a timeout is killed, and a child whose state cannot be read is never
#     reported as gone;
#   * the scratch tree is removed in a real `finally`, each step guarded, and a scan that cannot
#     enumerate processes refuses the removal instead of assuming the tree is free;
#   * the result file is created with `CreateNew` (a taken name is an error, never an overwrite).
#
# This file was delivered un-run: the static candidate, its input identities and the exact commands
# are reported first, and the suite is executed only after the reviewer approves a run.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if ($Label -notmatch '^[A-Za-z0-9-]{1,32}$') {
    throw "LABEL_INVALID: '$Label' must match ^[A-Za-z0-9-]{1,32}$ so the evidence stays inside the repository."
}
$project = Split-Path $PSScriptRoot -Parent
$game = Split-Path $project -Parent
$sourceRoot = Join-Path $project 'src'
$evidenceRoot = Join-Path $project 'local/issue9-replay-timing-20261013'
if (-not (Test-Path -LiteralPath $evidenceRoot)) { New-Item -ItemType Directory -Path $evidenceRoot | Out-Null }
$out = Join-Path $evidenceRoot ('replay-timing-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
# Builds run in a fresh GUID Temp directory and are removed in the `finally`: the evidence directory
# keeps only logs, identities and the lightweight result.
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('issue9-goop-replay-timing-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$tree = Join-Path $scratch 'tree'
New-Item -ItemType Directory -Path $tree | Out-Null

$product = Join-Path $sourceRoot 'EtgMultiplayerGoop.cs'
$wire = Join-Path $sourceRoot 'EtgMultiplayerGoopWire.cs'
$fixture = Join-Path $PSScriptRoot 'GoopReplayTimingTests.cs'
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$core = Join-Path $game 'BepInEx/core'
$dependencies = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')
$support = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerRecoveryReadiness.cs', 'EtgMultiplayerReliableStream.cs')
$compileTimeoutMs = 300000
$runTimeoutMs = 300000

if (-not (Test-Path -LiteralPath $compiler)) { throw "COMPILER_BINDING: not found: $compiler" }
if ($compiler -notmatch 'Framework64/v4\.0\.30319/csc\.exe$') {
    throw "COMPILER_BINDING: unexpected compiler path: $compiler"
}

function Identity([string]$path) {
    $file = Get-Item -LiteralPath $path
    [ordered]@{ path = $file.FullName; size = $file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash }
}
function Test-InputFence([object[]]$before, [string[]]$paths) {
    $after = @($paths | ForEach-Object { Identity $_ })
    $drifted = @()
    for ($i = 0; $i -lt $before.Count; $i++) {
        if ($before[$i].sha256 -ne $after[$i].sha256 -or $before[$i].size -ne $after[$i].size) {
            $drifted += $before[$i].path
        }
    }
    return [ordered]@{ stable = ($drifted.Count -eq 0); drifted = $drifted; after = $after }
}

# Runs one child, registering it before it can be missed and bounding the wait.  A child that has to
# be killed, or whose exit code cannot be read, is recorded as such - never as a silent success.
# Start-Process takes one argument string, so every argument is quoted here: the repository path
# itself contains a space, and an unquoted `-r:` argument would silently split.
function Protect-Arguments([string[]]$arguments) {
    $quoted = @()
    foreach ($argument in $arguments) {
        if ($argument -match '[\s"]') { $quoted += '"' + ($argument -replace '"', '\"') + '"' }
        else { $quoted += $argument }
    }
    return $quoted
}
function Invoke-RecordedProcess([string]$name, [string]$file, [string[]]$arguments, [int]$timeoutMs) {
    $stdoutPath = Join-Path $scratch ($name + '.stdout.log')
    $stderrPath = Join-Path $scratch ($name + '.stderr.log')
    $record = [ordered]@{
        name = $name; file = $file; arguments = $arguments; pid = $null
        startedUtc = (Get-Date).ToUniversalTime().ToString('o'); processStartedUtc = $null
        waited = $false; timedOut = $false; killAttempted = $false; killed = $false
        exitCode = $null; drained = $false; errors = @()
    }
    $process = Start-Process -FilePath $file -ArgumentList (Protect-Arguments $arguments) -WorkingDirectory $scratch `
        -WindowStyle Hidden -PassThru -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
    $record.pid = $process.Id
    try { $record.processStartedUtc = $process.StartTime.ToUniversalTime().ToString('o') }
    catch { $record.errors += ('StartTime unavailable: ' + $_.Exception.Message) }
    $record.waited = $process.WaitForExit($timeoutMs)
    if (-not $record.waited) {
        $record.timedOut = $true
        $record.killAttempted = $true
        try { $process.Kill() } catch { $record.errors += ('Kill failed: ' + $_.Exception.Message) }
        try { $record.killed = $process.WaitForExit(30000) } catch { $record.errors += ('post-kill wait failed: ' + $_.Exception.Message) }
    }
    if ($record.waited -or $record.killed) {
        try { $record.exitCode = $process.ExitCode }
        catch { $record.errors += ('ExitCode unavailable: ' + $_.Exception.Message) }
    }
    $stdout = @(); $stderr = @()
    try { if (Test-Path -LiteralPath $stdoutPath) { $stdout = @(Get-Content -LiteralPath $stdoutPath) } }
    catch { $record.errors += ('stdout unreadable: ' + $_.Exception.Message) }
    try { if (Test-Path -LiteralPath $stderrPath) { $stderr = @(Get-Content -LiteralPath $stderrPath) } }
    catch { $record.errors += ('stderr unreadable: ' + $_.Exception.Message) }
    $record.drained = $true
    $record.stdout = $stdout
    $record.stderr = $stderr
    $merged = @($stdout + $stderr)
    Set-Content -LiteralPath (Join-Path $out ($name + '.log')) -Value $merged -Encoding utf8
    $record.output = $merged
    return $record
}

# One build of one source tree: extract the real members, compile, run.
function Build-And-Run([string]$name, [string]$treePath, [bool]$ExpectPass) {
    $members = Join-Path $scratch ($name + '.ProductMembers.cs')
    # The extractor takes a hashtable, so it runs in this process; its identity is bound by the input
    # fence and its per-member spans are recorded with the case below.
    $extractRecord = [ordered]@{ name = ($name + '-extract'); inProcess = $true; error = $null }
    try {
        & $extractor -Source $treePath -Out $members -Usings @('System.Reflection') -Members @{
            'EtgMultiplayerGoop.cs' = @('GoopPublishAllowed', 'GoopRecord',
                'GoopCirclePostfix', 'GoopRingPostfix', 'GoopLinePostfix', 'GoopRectPostfix',
                'GoopRemoveCirclePostfix', 'GoopTransformPostfix', 'GoopTransformLinePostfix',
                'GoopTransformKind',
                # #254: the per-cell capture chain (C10 now expects the spread ignition to publish).
                'GoopAppend', 'GoopRecordCell', 'GoopCellAuthorityHost', 'GoopCellCaptureGate',
                'GoopPrimitivePrefix', 'GoopPrimitiveExit', 'GoopTransformPrefix', 'GoopTransformExit',
                'GoopAddPointsPrefix', 'GoopAddPointsPostfix', 'GoopAddPositionPrefix',
                'GoopAddPositionPostfix', 'GoopRemovePositionPrefix', 'GoopRemovePositionPostfix',
                'GoopForceClearPrefix', 'GoopForceClearPostfix', 'GoopIgniteCellPrefix',
                'GoopIgniteCellPostfix')
        }
    } catch { $extractRecord.error = $_.Exception.Message }
    $memberIdentity = $members + '.identity.json'
    $memberSpans = $null
    if (Test-Path -LiteralPath $memberIdentity) {
        try { $memberSpans = (Get-Content -LiteralPath $memberIdentity -Raw | ConvertFrom-Json) }
        catch { $memberSpans = [ordered]@{ error = 'member identity unreadable: ' + $_.Exception.Message } }
    }
    $exe = Join-Path $scratch ($name + '.exe')
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-langversion:5', '-optimize+',
        "-out:$exe", "-r:$(Join-Path $scratch 'Mono.Cecil.dll')",
        "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll",
        "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll")
    foreach ($file in $support) { $arguments += (Join-Path $treePath $file) }
    $arguments += @((Join-Path $treePath 'EtgMultiplayerGoopWire.cs'), $members, (Join-Path $treePath 'GoopReplayTimingTests.cs'))
    $compile = Invoke-RecordedProcess ($name + '-compile') $compiler $arguments $compileTimeoutMs
    $compileExit = $compile.exitCode
    $runExit = $null
    $completed = $false
    $fixtureChecks = @()
    $runRecord = $null
    if ($compileExit -eq 0) {
        $runRecord = Invoke-RecordedProcess ($name + '-run') $exe @($native) $runTimeoutMs
        $runExit = $runRecord.exitCode
        $runLog = @($runRecord.output)
        $fixtureChecks = @($runLog | Where-Object { $_ -match '^(PASS|FAIL) ' } | ForEach-Object {
            [ordered]@{ ok = $_.StartsWith('PASS '); line = $_ }
        })
        $completed = @($runLog | Where-Object { $_ -match '^SUMMARY ' }).Count -eq 1
    }
    ($compile.output + @($runRecord.output)) | Where-Object { $_ } |
        Where-Object { $_ -match '^(PASS|FAIL|SUMMARY)' -or $compileExit -ne 0 } | Write-Host
    $matched = if ($compileExit -ne 0 -or -not $completed) { $false }
        else { (($runExit -eq 0) -eq $ExpectPass) }
    return [ordered]@{
        name = $name; purpose = if ($ExpectPass) { 'product-source expectation (characterisation, not target behaviour)' } else { 'mutation must be killed' }
        compileExit = $compileExit; runExit = $runExit; completed = $completed
        expectedPass = $ExpectPass; matched = $matched
        extract = $extractRecord; compile = $compile; run = $runRecord
        productMembers = $memberSpans
        fixtureChecks = $fixtureChecks
        command = @($compiler) + $arguments; runCommand = @($exe, $native)
    }
}

$inputPaths = @($product, $wire, $fixture, $PSCommandPath, $extractor, $native, $compiler) +
    @($support | ForEach-Object { Join-Path $project ('src/' + $_) }) +
    @($dependencies | ForEach-Object { Join-Path $core $_ })

$cases = @()
$failure = $null
$identityBefore = @()
$inputFence = $null
$scratchInfo = $null
$compilerIdentity = $null

try {
    $identityBefore = @($inputPaths | ForEach-Object { Identity $_ })
    $compilerIdentity = @($identityBefore | Where-Object { $_.path -eq (Get-Item -LiteralPath $compiler).FullName })[0]
    if (-not $compilerIdentity) { throw 'COMPILER_BINDING: the compiler is not among the bound inputs' }
    $identityBefore | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'input-sha256.before.json') -Encoding utf8
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $name) -Destination $scratch }
    # Freeze the compile inputs into the scratch tree, so a build never reads the live sources: the
    # fence below proves the copies came from the hashed bytes.
    foreach ($file in @('EtgMultiplayerGoop.cs', 'EtgMultiplayerGoopWire.cs') + $support) {
        Copy-Item -LiteralPath (Join-Path $sourceRoot $file) -Destination $tree
    }
    Copy-Item -LiteralPath $fixture -Destination $tree

    $cases += Build-And-Run 'current' $tree (-not $ExpectCurrentFailure)
    if (-not $ExpectCurrentFailure) {
        # Each mutation restores one link of the chain to a state the suite claims to distinguish.
        # A suite that survives one of these is not testing the chain it says it tests.
        $productText = [IO.File]::ReadAllText($product)
        $mutations = @(
            @{ name = 'transform-kind-collapsed-into-the-line-family'
               old = 'if (name == "IgniteGoopCircle") kind = GoopWire.OpIgniteCircle;'
               new = 'if (name == "IgniteGoopCircle") kind = GoopWire.OpIgniteLine;' }
            @{ name = 'client-still-publishes-its-own-transforms'
               old = 'if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.applyingNetworkGoop'
               new = 'if (plugin == null || !plugin.sessionStarted || plugin.applyingNetworkGoop' }
        )
        foreach ($m in $mutations) {
            $mutTree = Join-Path $scratch ('mut-' + $m.name)
            New-Item -ItemType Directory -Path $mutTree | Out-Null
            foreach ($file in @('EtgMultiplayerGoop.cs', 'EtgMultiplayerGoopWire.cs') + $support) {
                Copy-Item -LiteralPath (Join-Path $sourceRoot $file) -Destination $mutTree
            }
            Copy-Item -LiteralPath $fixture -Destination $mutTree
            $count = ([regex]::Matches($productText, [regex]::Escape($m.old))).Count
            if ($count -ne 1) { throw "Mutation target is not unique: $($m.name) found=$count" }
            [IO.File]::WriteAllText((Join-Path $mutTree 'EtgMultiplayerGoop.cs'), $productText.Replace($m.old, $m.new))
            $cases += Build-And-Run ('mut-' + $m.name) $mutTree $false
        }
    }

    $inputFence = Test-InputFence $identityBefore $inputPaths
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
    # Tear the scratch tree down before reporting and prove the removal.  Every step is guarded: a
    # step that throws is recorded, and a scan that cannot tell whether the tree is in use refuses
    # the removal instead of claiming the tree is gone.
    $scratchInfo = [ordered]@{
        path = $scratch; files = $null; bytes = $null
        insideTemp = $false; reparseAncestors = $null; activeProcesses = $null
        scanErrors = @(); removed = $false; residue = $null; blockedReason = $null
    }
    try {
        $resolved = (Resolve-Path -LiteralPath $scratch).Path
        $scratchInfo.path = $resolved
        $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
        $scratchInfo.insideTemp = $resolved.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)
        $links = 0
        $cursor = Get-Item -LiteralPath $resolved
        while ($cursor) {
            if ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) { $links++ }
            $cursor = if ($cursor.Parent) { $cursor.Parent } else { $null }
        }
        $scratchInfo.reparseAncestors = $links
    } catch { $scratchInfo.scanErrors += ('path scan: ' + $_.Exception.Message) }
    try {
        $files = @(Get-ChildItem -LiteralPath $scratch -File -Recurse)
        $scratchInfo.files = $files.Count
        $scratchInfo.bytes = ($files | Measure-Object Length -Sum).Sum
    } catch { $scratchInfo.scanErrors += ('size scan: ' + $_.Exception.Message) }
    try {
        $live = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($scratch, [StringComparison]::OrdinalIgnoreCase) })
        $scratchInfo.activeProcesses = $live.Count
    } catch {
        $scratchInfo.scanErrors += ('process scan: ' + $_.Exception.Message)
        $scratchInfo.activeProcesses = -1        # unknown, never "none"
    }
    $canRemove = $scratchInfo.insideTemp -and $scratchInfo.reparseAncestors -eq 0 `
        -and $scratchInfo.activeProcesses -eq 0 -and $scratchInfo.scanErrors.Count -eq 0
    if ($canRemove) {
        try {
            Remove-Item -LiteralPath $scratchInfo.path -Recurse -Force
            $scratchInfo.removed = -not (Test-Path -LiteralPath $scratchInfo.path)
        } catch { $scratchInfo.blockedReason = 'remove failed: ' + $_.Exception.Message }
    } else {
        $scratchInfo.blockedReason = 'preconditions not met (insideTemp=' + $scratchInfo.insideTemp `
            + ' reparse=' + $scratchInfo.reparseAncestors + ' active=' + $scratchInfo.activeProcesses `
            + ' scanErrors=' + $scratchInfo.scanErrors.Count + ')'
    }
    try { $scratchInfo.residue = [bool](Test-Path -LiteralPath $scratchInfo.path) }
    catch { $scratchInfo.residue = $null; $scratchInfo.scanErrors += ('residue check: ' + $_.Exception.Message) }

    $failed = @($cases | Where-Object { -not $_.matched })
    $result = [ordered]@{
        status = if ($failure) { 'ABORTED' } elseif ($failed.Count -eq 0) { 'PASS' } else { 'FAIL' }
        issue = 9; suite = 'goop-replay-timing'; label = $Label
        error = if ($failure) { $failure.Exception.Message } else { $null }
        nativeUnityExecution = $false; productMembersExtracted = $true; actualHarmony = $false
        expectCurrentFailure = [bool]$ExpectCurrentFailure
        unmatched = @($failed | ForEach-Object { $_.name })
        cases = $cases
        inputs = $identityBefore
        inputFence = $inputFence
        scratch = $scratchInfo
        sources = @{ extractor = (Identity $extractor); compiler = $compilerIdentity; native = (Identity $native) }
    }
    $resultPath = Join-Path $out 'result.json'
    $stream = [IO.File]::Open($resultPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes(($result | ConvertTo-Json -Depth 12))
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
    Write-Output "RESULT-FILE $resultPath"
}
Write-Output "GOOP_REPLAY_TIMING $out"
if ($failure) { throw "Goop replay-timing suite aborted: $($failure.Exception.Message); evidence retained." }
if (@($cases | Where-Object { -not $_.matched }).Count -ne 0) {
    throw "Goop replay-timing suite failed ($(@($cases | Where-Object { -not $_.matched }).Count) case(s)); evidence retained."
}
