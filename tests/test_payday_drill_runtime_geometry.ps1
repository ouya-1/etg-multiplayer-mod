param(
    [string]$SourceDirectory = '',
    [string]$NativeAssembly = '',
    [string]$CecilAssembly = '',
    [ValidateSet('none', 'drop-origin', 'drop-step-order', 'drop-chest-return', 'drop-chest-id',
        'drop-participant-slot', 'skip-participant-return', 'skip-distance-gate',
        'skip-history-record', 'replay-personal-history', 'skip-history-send-result',
        'skip-offline-return-state', 'skip-restore-screen', 'skip-personal-restore',
        'skip-drill-interact', 'retire-drill-before-enter')]
    [string]$Mutation = 'none',
    [switch]$CompileOnly,
    [switch]$MetadataOnly
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7 -or $PSEdition -ne 'Core') {
    throw 'PowerShell 7 Core is required.'
}
if ($MetadataOnly -and $Mutation -ne 'none') {
    throw 'MetadataOnly does not execute a product mutation.'
}

$testRoot = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $testRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $testRoot 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (!$NativeAssembly) { $NativeAssembly = Join-Path $game 'EtG_Data\Managed\Assembly-CSharp.dll' }
if (!$CecilAssembly) { $CecilAssembly = Join-Path $game 'BepInEx\core\Mono.Cecil.dll' }
$NativeAssembly = (Resolve-Path -LiteralPath $NativeAssembly).Path
$CecilAssembly = (Resolve-Path -LiteralPath $CecilAssembly).Path

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "csc.exe not found: $compiler" }
$framework = Split-Path -Parent $compiler
$system = Join-Path $framework 'System.dll'
$systemCore = Join-Path $framework 'System.Core.dll'

$nativeTest = Join-Path $PSScriptRoot 'PaydayDrillRoomRuntimeGeometryNativeIlTests.cs'
$runtimeTest = Join-Path $PSScriptRoot 'PaydayDrillRoomRuntimeGeometryTests.cs'
$fakes = Join-Path $PSScriptRoot 'PaydayDrillRoomRuntimeGeometryFakes.cs'
$activeResultFakes = Join-Path $PSScriptRoot 'DrillActiveResultFakes.cs'
$productNames = @('EtgMultiplayerDrillRooms.cs', 'EtgMultiplayerDrillRoomWire.cs',
    'EtgMultiplayerDrillParticipants.cs')
foreach ($name in $productNames) {
    if (!(Test-Path -LiteralPath (Join-Path $SourceDirectory $name) -PathType Leaf)) {
        throw "Missing product source: $(Join-Path $SourceDirectory $name)"
    }
}
foreach ($path in @($runtimeTest, $fakes, $activeResultFakes)) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing test input: $path" }
}

$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
$tempPrefix = $tempRoot + [IO.Path]::DirectorySeparatorChar
$runName = 'etgm476-geometry-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$evidenceRoot = [IO.Path]::GetFullPath((Join-Path $tempRoot $runName))
if (![IO.Path]::GetDirectoryName($evidenceRoot).Equals($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Evidence root must be a direct child of TEMP: $evidenceRoot"
}
if (!$evidenceRoot.StartsWith($tempPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Resolved evidence root is outside TEMP: $evidenceRoot"
}
if (Test-Path -LiteralPath $evidenceRoot) { throw "Evidence root already exists: $evidenceRoot" }

function Assert-PathNoReparse([string]$path) {
    $current = [IO.Path]::GetFullPath($path)
    while ($current) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Reparse point in evidence path: $current"
            }
        }
        $parent = [IO.Path]::GetDirectoryName($current)
        if (!$parent -or $parent -eq $current) { break }
        $current = $parent
    }
}

function Assert-TreeNoReparse([string]$path) {
    Assert-PathNoReparse $path
    foreach ($item in Get-ChildItem -LiteralPath $path -Force -Recurse) {
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse point below evidence root: $($item.FullName)"
        }
    }
}

function Get-CSharpMember([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing product member: $signature" }
    if ($text.IndexOf($signature, $start + $signature.Length,
            [StringComparison]::Ordinal) -ge 0) {
        throw "Product member is not unique: $signature"
    }
    $open = $text.IndexOf('{', $start + $signature.Length)
    if ($open -lt 0) { throw "Product member has no body: $signature" }
    $depth = 0
    $quote = [char]0
    $escaped = $false
    $lineComment = $false
    $blockComment = $false
    for ($i = $open; $i -lt $text.Length; $i++) {
        $ch = $text[$i]
        $next = if ($i + 1 -lt $text.Length) { $text[$i + 1] } else { [char]0 }
        if ($lineComment) {
            if ($ch -eq "`n") { $lineComment = $false }
            continue
        }
        if ($blockComment) {
            if ($ch -eq '*' -and $next -eq '/') {
                $blockComment = $false
                $i++
            }
            continue
        }
        if ($quote -ne [char]0) {
            if ($escaped) {
                $escaped = $false
                continue
            }
            if ($ch -eq '\') {
                $escaped = $true
                continue
            }
            if ($ch -eq $quote) { $quote = [char]0 }
            continue
        }
        if ($ch -eq '/' -and $next -eq '/') {
            $lineComment = $true
            $i++
            continue
        }
        if ($ch -eq '/' -and $next -eq '*') {
            $blockComment = $true
            $i++
            continue
        }
        if ($ch -eq '"' -or $ch -eq "'") {
            $quote = $ch
            continue
        }
        if ($ch -eq '{') {
            $depth++
        } elseif ($ch -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $i - $start + 1) }
        }
    }
    throw "Unterminated product member: $signature"
}

function Get-ActiveScratchProcesses([string]$prefix) {
    $found = @()
    foreach ($process in @(Get-Process -Name 'PaydayDrillRoomRuntimeGeometryNativeIlTests',
            'PaydayDrillRoomRuntimeGeometryTests' -ErrorAction SilentlyContinue)) {
        $processPath = $null
        try { $processPath = $process.Path } catch {}
        if ($processPath -and $processPath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            $found += [pscustomobject]@{ Id = $process.Id; Path = $processPath }
        }
    }
    return $found
}

function Apply-SourceMutation([string]$sourceRoot) {
    if ($Mutation -eq 'none') { return $null }
    $fileName = 'EtgMultiplayerDrillRooms.cs'
    if ($Mutation -eq 'drop-origin') {
        $old = 'creation.HasValue ? new IntVector2(creation.Value.TargetX, creation.Value.TargetY)'
        $new = 'false ? new IntVector2(creation.Value.TargetX, creation.Value.TargetY)'
    } elseif ($Mutation -eq 'skip-drill-interact') {
        $fileName = 'EtgMultiplayerDrillParticipants.cs'
        $old = 'if (pending.profile == ActiveProfileDrill && pending.point == (Vector2)__instance.transform.position)'
        $new = 'if (false && pending.profile == ActiveProfileDrill && pending.point == (Vector2)__instance.transform.position)'
    } elseif ($Mutation -eq 'retire-drill-before-enter') {
        $fileName = 'EtgMultiplayerActiveEffects.cs'
        $old = 'if (profile == ActiveProfileDrill && packet[5] == ActiveItemResultExecuted)'
        $new = 'if (profile == ActiveProfileDrill && packet[5] == ActiveItemResultExecuted && false)'
    } elseif ($Mutation -eq 'drop-step-order') {
        $old = 'pendingDrillRoomEvents.TryGetValue(drillRoomAppliedSequence + 1, out value)'
        $new = 'pendingDrillRoomEvents.TryGetValue(drillRoomAppliedSequence + 2, out value)'
    } elseif ($Mutation -eq 'drop-chest-return') {
        $old = 'if (inTarget != wasInTarget)'
        $new = 'if (inTarget)'
    } elseif ($Mutation -eq 'drop-chest-id') {
        $old = 'if (candidate != null && EnvironmentId(EnvironmentChest, candidate) == value.ChestId)'
        $new = 'if (candidate != null)'
    } elseif ($Mutation -eq 'drop-participant-slot') {
        $old = 'context.Participants[peer.assignedSlot] = new DrillParticipant {'
        $new = 'context.Participants[(byte)0] = new DrillParticipant {'
    } elseif ($Mutation -eq 'skip-participant-return') {
        $fileName = 'EtgMultiplayerDrillParticipants.cs'
        $old = 'DrillRoomOperation.ParticipantReturn : DrillRoomOperation.ParticipantEnter'
        $new = 'DrillRoomOperation.ParticipantEnter : DrillRoomOperation.ParticipantEnter'
    } elseif ($Mutation -eq 'skip-distance-gate') {
        $fileName = 'EtgMultiplayerDrillParticipants.cs'
        $old = 'if (!plugin.TryCoopPosition(pair.Key, out position)) return float.MaxValue;'
        $new = 'if (!plugin.TryCoopPosition(pair.Key, out position)) return 0f;'
    } elseif ($Mutation -eq 'skip-history-record') {
        $old = '            drillRoomHistory.Add(value);'
        $new = ''
    } elseif ($Mutation -eq 'replay-personal-history') {
        $old = '&& replay.Operation >= DrillRoomOperation.ParticipantEnter)'
        $new = '&& false)'
    } elseif ($Mutation -eq 'skip-history-send-result') {
        $old = 'if (result != SendResult.Sent && result != SendResult.BufferConsumed) break;'
        $new = 'if (result != SendResult.Sent && result != SendResult.BufferConsumed && result != SendResult.WouldBlock) break;'
    } elseif ($Mutation -eq 'skip-personal-restore') {
        $old = 'restore.Operation = DrillRoomOperation.ParticipantRestore;'
        $new = 'restore.Operation = DrillRoomOperation.ChestState;'
    } elseif ($Mutation -eq 'skip-restore-screen') {
        $fileName = 'EtgMultiplayerDrillParticipants.cs'
        $old = '|| restoring && (value.ParticipantState & DrillParticipantState.CameraHeld) != 0)'
        $new = '|| false)'
    } else {
        $fileName = 'EtgMultiplayerDrillParticipants.cs'
        $old = 'member.ReturnPending = !connected;'
        $new = 'member.ReturnPending = false;'
    }
    $sourcePath = Join-Path $sourceRoot $fileName
    $text = [IO.File]::ReadAllText($sourcePath)
    $matches = ([regex]::Matches($text, [regex]::Escape($old))).Count
    if ($matches -ne 1) { throw "Mutation needle count is $matches, expected 1: $Mutation" }
    [IO.File]::WriteAllText($sourcePath, $text.Replace($old, $new), [Text.UTF8Encoding]::new($false))
    return [pscustomobject]@{ Kind = $Mutation; File = $fileName; Old = $old; New = $new }
}

Assert-PathNoReparse $evidenceRoot
$null = New-Item -ItemType Directory -Path $evidenceRoot
$currentUser = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$owner = (Get-Acl -LiteralPath $evidenceRoot).Owner
if (!$owner.Equals($currentUser, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Evidence root owner mismatch: owner=$owner current=$currentUser"
}

$scratch = [IO.Path]::GetFullPath((Join-Path $evidenceRoot 'compile'))
if (![IO.Path]::GetDirectoryName($scratch).Equals($evidenceRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Compile scratch is not directly below the evidence root: $scratch"
}
$logs = [ordered]@{
    nativeCompile = Join-Path $evidenceRoot 'native-compile.log'
    runtimeCompile = Join-Path $evidenceRoot 'runtime-compile.log'
    native = Join-Path $evidenceRoot 'native.log'
    runtime = Join-Path $evidenceRoot 'runtime.log'
    mutation = Join-Path $evidenceRoot 'mutation.log'
}
$result = [ordered]@{
    issue = 476
    scope = if ($CompileOnly) { 'COMPILE_ONLY_NOT_FINAL' } elseif ($MetadataOnly) {
        'READ_ONLY_NATIVE_METADATA'
    } else {
        'CLR_FAKE_RUNTIME_EXTRACTED_ACTIVE_RESULT_AND_READ_ONLY_NATIVE_METADATA_NOT_PRODUCT_ACCEPTANCE'
    }
    final = $false
    productAcceptance = $false
    directProductSources = $productNames
    integrationChecks = 'three-sources-full-clr-compile-active-result-extraction-and-exact-source-text'
    wireMagic = 'fake-literal-not-real-WireProtocol'
    fakeDungeon = 'inline-DrillInitializeDestination-not-Harmony'
    fakeSideEffects = 'stand-in-not-real-RuntimeTileMap'
    compileOnly = [bool]$CompileOnly
    metadataOnly = [bool]$MetadataOnly
    mutation = $Mutation
    mutationFile = $null
    mutationKilled = $null
    sourceDirectory = $SourceDirectory
    sourceFiles = @($productNames | ForEach-Object { Join-Path $SourceDirectory $_ })
    nativeAssembly = $NativeAssembly
    cecilAssembly = $CecilAssembly
    evidenceRoot = $evidenceRoot
    compileScratch = $scratch
    owner = $owner
    currentUser = $currentUser
    startedAt = (Get-Date).ToUniversalTime().ToString('o')
    finishedAt = $null
    phase = 'prepared'
    logs = $logs
    nativeCompileExit = $null
    runtimeCompileExit = $null
    nativeExit = $null
    runtimeExit = $null
    runtimeSummary = $null
    mutationCompileSucceeded = $null
    mutationSummary = $null
    mutationAssertionFailureCount = $null
    mutationUnexpectedFailureCount = $null
    cleanup = 'not-started'
    activeProcesses = @()
    nativeUnityExecution = $false
    gameAssemblyLoad = $false
}

$exit = 1
$phase = 'prepared'
try {
    $null = New-Item -ItemType Directory -Path $scratch
    $nativeTestFromHead = !(Test-Path -LiteralPath $nativeTest -PathType Leaf)
    if ($nativeTestFromHead) {
        $nativeRelative = 'tests/' + [IO.Path]::GetFileName($nativeTest)
        $nativeLines = @(& git -C $testRoot show $nativeRelative 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) { throw "Cannot materialize native test input: $nativeRelative" }
        $nativeTest = Join-Path $scratch 'PaydayDrillRoomRuntimeGeometryNativeIlTests.cs'
        [IO.File]::WriteAllText($nativeTest,
            (($nativeLines -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))
    }
    $result.nativeTestFromHead = $nativeTestFromHead
    $sourceCopy = Join-Path $scratch 'src'
    $null = New-Item -ItemType Directory -Path $sourceCopy
    foreach ($sourceFile in Get-ChildItem -LiteralPath $SourceDirectory -Filter '*.cs' -File) {
        Copy-Item -LiteralPath $sourceFile.FullName -Destination $sourceCopy
    }
    $mutationRecord = Apply-SourceMutation $sourceCopy
    if ($mutationRecord) {
        $result.mutationFile = $mutationRecord.File
        "mutation=$($mutationRecord.Kind)`nfile=$($mutationRecord.File)`nold=$($mutationRecord.Old)`nnew=$($mutationRecord.New)" |
            Set-Content -LiteralPath $logs.mutation -Encoding utf8
    } else {
        'mutation=none' | Set-Content -LiteralPath $logs.mutation -Encoding utf8
    }
    $activeSourcePath = Join-Path $sourceCopy 'EtgMultiplayerActiveEffects.cs'
    $activeSource = [IO.File]::ReadAllText($activeSourcePath)
    $pendingMember = Get-CSharpMember $activeSource 'private sealed class PendingActiveItemRequest'
    $activeResultMember = Get-CSharpMember $activeSource 'private void HandleActiveItemUsed(byte[] packet)'
    $activeResultGenerated = Join-Path $scratch 'EtgMultiplayerActiveResult.extracted.cs'
    $activeResultText = ("using System;`nusing Dungeonator;`nusing UnityEngine;`n`n" +
        "namespace EtgMultiplayer`n{`n    public partial class EtgMultiplayerPlugin`n    {`n" +
        $pendingMember + "`n`n" + $activeResultMember + "`n    }`n}`n")
    [IO.File]::WriteAllText($activeResultGenerated, $activeResultText,
        [Text.UTF8Encoding]::new($false))
    $result.activeResultSource = $activeSourcePath
    $result.activeResultGenerated = $activeResultGenerated
    Copy-Item -LiteralPath $CecilAssembly -Destination (Join-Path $scratch 'Mono.Cecil.dll')
    $cecilCopy = Join-Path $scratch 'Mono.Cecil.dll'

    $phase = 'native-compile'
    $nativeExe = Join-Path $scratch 'PaydayDrillRoomRuntimeGeometryNativeIlTests.exe'
    $nativeArguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        '-target:exe', "-out:$nativeExe", "-r:$system", "-r:$systemCore", "-r:$cecilCopy", $nativeTest)
    $nativeCompileOutput = @(& $compiler @nativeArguments 2>&1 | ForEach-Object { "$_" })
    $result.nativeCompileExit = $LASTEXITCODE
    [IO.File]::WriteAllText($logs.nativeCompile,
        (($nativeCompileOutput -join [Environment]::NewLine) + [Environment]::NewLine),
        [Text.UTF8Encoding]::new($false))
    if ($nativeCompileOutput.Count -gt 0) { $nativeCompileOutput | Write-Output }
    if ($result.nativeCompileExit -ne 0) { throw "Native metadata compile failed: $($result.nativeCompileExit)" }

    $runtimeExe = $null
    if (!$MetadataOnly) {
        $phase = 'runtime-compile'
        $runtimeExe = Join-Path $scratch 'PaydayDrillRoomRuntimeGeometryTests.exe'
        $runtimeSources = @(
            (Join-Path $sourceCopy 'EtgMultiplayerDrillRooms.cs'),
            (Join-Path $sourceCopy 'EtgMultiplayerDrillRoomWire.cs'),
            (Join-Path $sourceCopy 'EtgMultiplayerDrillParticipants.cs'),
            $activeResultGenerated,
            $fakes,
            $activeResultFakes,
            $runtimeTest
        )
        $runtimeArguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            '-target:exe', "-out:$runtimeExe", "-r:$system", "-r:$systemCore") + $runtimeSources
        $runtimeCompileOutput = @(& $compiler @runtimeArguments 2>&1 | ForEach-Object { "$_" })
        $result.runtimeCompileExit = $LASTEXITCODE
        [IO.File]::WriteAllText($logs.runtimeCompile,
            (($runtimeCompileOutput -join [Environment]::NewLine) + [Environment]::NewLine),
            [Text.UTF8Encoding]::new($false))
        if ($runtimeCompileOutput.Count -gt 0) { $runtimeCompileOutput | Write-Output }
        if ($result.runtimeCompileExit -ne 0) { throw "Runtime compile failed: $($result.runtimeCompileExit)" }
    }

    if (!$CompileOnly) {
        $phase = 'native'
        $nativeOutput = @(& $nativeExe $NativeAssembly 2>&1 | ForEach-Object { "$_" })
        $result.nativeExit = $LASTEXITCODE
        $nativeOutput | Set-Content -LiteralPath $logs.native -Encoding utf8
        $nativeOutput | Write-Output
        if ($result.nativeExit -ne 0) { throw "Native metadata test failed: $($result.nativeExit)" }

        if (!$MetadataOnly) {
            $phase = 'runtime'
            $runtimeOutput = @(& $runtimeExe $sourceCopy 2>&1 | ForEach-Object { "$_" })
            $result.runtimeExit = $LASTEXITCODE
            $result.runtimeSourceDirectory = $sourceCopy
            $result.runtimeSummary = @($runtimeOutput | Where-Object { $_ -match '^SUMMARY ' }) -join "`n"
            $runtimeOutput | Set-Content -LiteralPath $logs.runtime -Encoding utf8
            $runtimeOutput | Write-Output
            if ($Mutation -eq 'none') {
                if ($result.runtimeExit -ne 0) { throw "Runtime test failed: $($result.runtimeExit)" }
            } else {
                $assertionFailures = @($runtimeOutput | Where-Object { $_ -match '^FAIL ' -and $_ -notmatch '^FAIL unexpected exception:' })
                $unexpectedFailures = @($runtimeOutput | Where-Object { $_ -match '^FAIL unexpected exception:' })
                $result.mutationCompileSucceeded = $result.runtimeCompileExit -eq 0
                $result.mutationAssertionFailureCount = $assertionFailures.Count
                $result.mutationUnexpectedFailureCount = $unexpectedFailures.Count
                $result.mutationSummary = $result.runtimeSummary
                $result.mutationKilled = $result.runtimeCompileExit -eq 0 -and $result.runtimeExit -eq 1 `
                    -and $assertionFailures.Count -gt 0 -and $unexpectedFailures.Count -eq 0
                $result.mutationFailures = $assertionFailures
                if (!$result.mutationKilled) { throw "Mutation survived: $Mutation" }
            }
        }
    }
    $phase = 'complete'
    $exit = 0
}
catch {
    $result.error = $_.Exception.Message
    if ($Mutation -ne 'none') {
        if ($null -eq $result.mutationCompileSucceeded) {
            $result.mutationCompileSucceeded = $result.runtimeCompileExit -eq 0
        }
        if ($null -eq $result.mutationKilled) {
            $result.mutationKilled = $false
        }
    }
    Write-Output ("ERROR " + $_.Exception.Message)
}
finally {
    $result.finishedAt = (Get-Date).ToUniversalTime().ToString('o')
    $result.phase = $phase
    $scratchPrefix = $scratch.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    try {
        $active = @(Get-ActiveScratchProcesses $scratchPrefix)
        $result.activeProcesses = $active
        if ($active.Count -gt 0) {
            $result.cleanup = 'blocked-active-process'
            $exit = 1
        } elseif (Test-Path -LiteralPath $scratch) {
            Assert-TreeNoReparse $evidenceRoot
            if (![IO.Path]::GetDirectoryName($scratch).Equals($evidenceRoot, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Refusing cleanup outside the evidence root: $scratch"
            }
            $scratchOwner = (Get-Acl -LiteralPath $scratch).Owner
            if (!$scratchOwner.Equals($currentUser, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Compile scratch owner mismatch: owner=$scratchOwner current=$currentUser"
            }
            Remove-Item -LiteralPath $scratch -Recurse -Force
            $result.cleanup = 'removed'
        } else {
            $result.cleanup = 'absent'
        }
    }
    catch {
        $result.cleanup = 'blocked-safety'
        $result.cleanupError = $_.Exception.Message
        $exit = 1
    }
    $result.logs = [ordered]@{}
    foreach ($entry in $logs.GetEnumerator()) {
        if (Test-Path -LiteralPath $entry.Value) { $result.logs[$entry.Key] = $entry.Value }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $evidenceRoot 'result.json') -Encoding utf8
}

"DRILL-RUNTIME-GEOMETRY exit=$exit scope=$($result.scope) mutation=$Mutation evidence=$evidenceRoot cleanup=$($result.cleanup)"
exit $exit
