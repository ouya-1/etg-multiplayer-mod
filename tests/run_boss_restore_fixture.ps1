#requires -Version 7.0
# #298 Boss 房回卷/Intro/装饰恢复 夹具运行器（tests-only，attempt a2）。
# 模式：-List / -ValidateOnly / -CompileOnly / -SanityLaunch [-DryRun] / -LaunchGame [-DryRun] / -Analyze / -SelfTest。
#
# 本文件同时是 lane 的唯一启动入口（launcher == runner）：产品窗必须三旗齐全
#   -LaunchGame -UserAuthorizedLive -SaveProtectionWaived
# 缺一即拒绝；-UserAuthorizedLive / -SaveProtectionWaived 是真实 switch（不再硬编码）。
# 静态门：tests/tools/check-launcher-binding.ps1 -Launcher <本文件> -Runner <本文件> 读取下方 $splat 块
# 与 param() 块，报告 extraKeys/duplicateKeys/三旗/绝对 out/candidate sha/etg 进程数。
#
# 边界：不部署正式插件、不改 src、不改存档；开窗前全量备份正式存档目录，窗后只比对不还原。
# 等待口径（今晚实机教训）：runner 侧每次启动的等待 >= TimeoutSeconds（默认 1200s，下限 300s）
# 且每 5s 打诊断行（exited/logBytes/done/error/suite/lastSignal，lastSignal 带
# menuFound/hasGameManager/isLoading/initialized/isFoyer/foyerMask/roster/currentRoom）；
# 夹具侧每个 Wait >= 300s 且每 5s 打同一组诊断；失败串 INVALID(foyer:<step>:k=v,...) 带这些值。
[CmdletBinding()]
param(
    [string]$Case = 'all',
    [ValidateRange(3,20)][int]$Repeats = 3,
    [ValidateSet('room')][string]$CameraView = 'room',
    [ValidateRange(1,65533)][int]$Seed = 17317,
    [ValidateRange(300,1800)][int]$TimeoutSeconds = 1200,
    [string]$OutputDirectory,
    [string]$CandidateManifest,
    [string]$FixtureDll,
    [string]$DtoSource,
    [string]$NativeWindowId,
    [switch]$List,
    [switch]$ValidateOnly,
    [switch]$CompileOnly,
    [switch]$CatalogCheck,
    [switch]$SanityLaunch,
    [string]$SanityRunId,
    [ValidateRange(30,120)][int]$SanityTimeoutSeconds = 90,
    [switch]$DryRun,
    [switch]$Analyze,
    [switch]$SelfTest,
    [switch]$LaunchGame,
    [switch]$UserAuthorizedLive,
    [switch]$SaveProtectionWaived
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$build = Join-Path $project 'build'
$catalogPath = Join-Path $PSScriptRoot 'fixtures/boss-room-restore/cases.json'
$contractPath = Join-Path $PSScriptRoot 'fixtures/boss-room-restore/receipt-contract.json'
$fixtureSources = @('RealPlayBossRoomRestoreFixture.cs','RealPlayBossRoomRestoreObserve.cs')
$fixturePluginTitle = 'Boss Room Restore Fixture'
$fixtureLoadingPattern = 'Loading \[Boss Room Restore Fixture'
$analyzer = Join-Path $PSScriptRoot 'analyze_boss_restore.py'
$expectedIssue = 298
$lane = '298-a2'
$modes = @($List,$ValidateOnly,$CompileOnly,$CatalogCheck,$SanityLaunch,$Analyze,$SelfTest,$LaunchGame | Where-Object { $_ })
if ($modes.Count -gt 1) { throw 'Select exactly one mode: List, ValidateOnly, CompileOnly, CatalogCheck, SanityLaunch, Analyze, SelfTest or LaunchGame.' }
if ($modes.Count -eq 0) { $ValidateOnly = $true }
if (-not (Test-Path -LiteralPath $catalogPath)) { throw "Case catalog missing: $catalogPath" }
if (-not (Test-Path -LiteralPath $contractPath)) { throw "Receipt contract missing: $contractPath" }
$catalogHash = (Get-FileHash -LiteralPath $catalogPath -Algorithm SHA256).Hash
$contractHash = (Get-FileHash -LiteralPath $contractPath -Algorithm SHA256).Hash
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json -Depth 30
$contract = Get-Content -LiteralPath $contractPath -Raw | ConvertFrom-Json -Depth 30
if ((Get-FileHash -LiteralPath $catalogPath -Algorithm SHA256).Hash -cne $catalogHash) { throw 'Case catalog changed during admission.' }
if ($catalog.schema -ne 1 -or $catalog.issue -ne $expectedIssue) { throw 'Boss restore case catalog schema/issue invalid.' }
if ($contract.schema -ne 1 -or $contract.issue -ne $expectedIssue) { throw 'Boss restore receipt contract schema/issue invalid.' }
if ($catalog.cameraView -cne 'room' -or $CameraView -cne 'room') { throw 'Only cameraView=room is admitted (v1).' }
$caseIds = @($catalog.cases | ForEach-Object id)
if ($Case -cne 'all') {
    foreach ($wanted in ($Case -split ',')) {
        if ($wanted.Trim() -cnotin $caseIds) { throw "Unknown boss restore case: $($wanted.Trim())" }
    }
}
if ($Repeats -lt [int]$catalog.minRepeats) { throw "Repeats must be >= $($catalog.minRepeats)." }
foreach ($caseRow in $catalog.cases) {
    if ($caseRow.skipPath -cnotin @($contract.introPaths)) { throw "Case $($caseRow.id) skipPath not admitted." }
    if ([int]$caseRow.repeats -lt [int]$contract.minRepeats) { throw "Case $($caseRow.id) repeats < minRepeats." }
}

function Write-BossRestoreJson([string]$Path, $Value) {
    $Value | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}
function Get-BossRestoreHash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Assert-BossRestorePath([string]$Path, [string]$Root) {
    $full = [IO.Path]::GetFullPath($Path)
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw "Path is outside its output root: $full" }
    $current = $full
    while ($current) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse path: $current" }
        }
        $current = [IO.Path]::GetDirectoryName($current)
    }
    return $full
}

# Start-Process joins -ArgumentList elements with single spaces and adds no quoting.
# Repository paths contain spaces ("Enter the Gungeon"), so every path value must carry its own quotes.
function Quote-Arg([string]$Value) {
    if ([string]::IsNullOrEmpty($Value)) { return '""' }
    if ($Value.IndexOf(' ') -ge 0 -or $Value.IndexOf([char]9) -ge 0 -or $Value.IndexOf('"') -ge 0) {
        return '"' + $Value + '"'
    }
    return $Value
}
function Read-SharedText([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    try {
        $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try {
            $reader = [IO.StreamReader]::new($stream)
            return $reader.ReadToEnd()
        } finally { $stream.Dispose() }
    } catch { return $null }
}
function Get-LastLogSignal([string]$LogPath) {
    $text = Read-SharedText $LogPath
    if (-not $text) { return '-' }
    $lines = @($text -split "\r?\n")
    for ($index = $lines.Count - 1; $index -ge 0; $index--) {
        $line = $lines[$index].Trim()
        if ($line -match 'wait |heartbeat|cycle done|boss-room-restore') { return $line }
    }
    return '-'
}
function New-BossLaunchArguments {
    param([string]$Tree, [string]$Root, [string]$CaseId, [int]$RepeatCount, [int]$RunSeed, [string]$View, [int]$RunTimeout, [string]$SuiteId, [string]$LogPath, [string]$SanityId)
    $bep = Join-Path $Tree 'BepInEx'
    $arguments = @('--doorstop-enable','true',
        '--doorstop-target',(Quote-Arg (Join-Path $bep 'core/BepInEx.Preloader.dll')),
        '-windowed','-screen-width','1280','-screen-height','720','-screen-fullscreen','0',
        '-etgm-boss-root',(Quote-Arg $Root),
        '-etgm-tag','A',
        '-etgm-boss-cases',(Quote-Arg $catalogPath),
        '-etgm-boss-case',(Quote-Arg $CaseId),
        '-etgm-boss-repeats',([string]$RepeatCount),
        '-etgm-boss-seed',([string]$RunSeed),
        '-etgm-boss-timeout',([string]$RunTimeout),
        '-etgm-boss-camera',(Quote-Arg $View),
        '-etgm-boss-suite',(Quote-Arg $SuiteId),
        '-logFile',(Quote-Arg $LogPath))
    if (-not [string]::IsNullOrEmpty($SanityId)) {
        $arguments += @('-etgm-boss-sanity',(Quote-Arg $SanityId))
    }
    return $arguments
}
function New-BossRoleTree {
    param([string]$Tree,[string]$Run,[string]$FixturePath,[string]$FixtureSha,[string]$CandidatePathValue,[string]$CandidateSha,[string]$DeployedSha)
    $bep = Join-Path $Tree 'BepInEx'
    $null = New-Item -ItemType Directory -Path (Join-Path $bep 'plugins'),(Join-Path $bep 'patchers'),(Join-Path $bep 'config') -Force
    Copy-Item -LiteralPath (Join-Path $game 'BepInEx/core') -Destination (Join-Path $bep 'core') -Recurse
    Copy-Item -LiteralPath $FixturePath -Destination (Join-Path $bep 'plugins')
    Copy-Item -LiteralPath $CandidatePathValue -Destination (Join-Path $bep 'plugins/EtgMultiplayerMod.dll')
    $treeFixture = Join-Path $bep ('plugins/' + (Split-Path -Leaf $FixturePath))
    if ((Get-BossRestoreHash $treeFixture) -cne $FixtureSha) { throw 'Deployed fixture differs from the compiled input.' }
    if ((Get-BossRestoreHash (Join-Path $bep 'plugins/EtgMultiplayerMod.dll')) -cne $CandidateSha) { throw 'Deployed candidate differs from the manifest.' }
    [IO.File]::WriteAllText((Join-Path $Tree 'generation-probe-owned.txt'), $Run + [Environment]::NewLine)
    # The fixture reads candidate.sha256/deployed.sha256 from -etgm-boss-root (= <root>), not from <root>/A.
    [IO.File]::WriteAllText((Join-Path $Run 'candidate.sha256'), $CandidateSha + [Environment]::NewLine)
    [IO.File]::WriteAllText((Join-Path $Run 'deployed.sha256'), $DeployedSha + [Environment]::NewLine)
}
function Wait-BossLaunchChain {
    param([string]$Tree,[int]$Seconds = 30)
    $started = Get-Date
    $deadline = $started.AddSeconds($Seconds)
    $logPath = Join-Path $Tree 'BepInEx/LogOutput.log'
    $chain = $false
    $fixture = $false
    $chainSeconds = $null
    $fixtureSeconds = $null
    while ((Get-Date) -lt $deadline) {
        $text = Read-SharedText $logPath
        if ($text) {
            if (-not $chain -and $text -match 'Chainloader started') {
                $chain = $true
                $chainSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
            }
            if (-not $fixture -and $text -match $fixtureLoadingPattern) {
                $fixture = $true
                $fixtureSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
            }
            if ($chain -and $fixture) { break }
        }
        Start-Sleep -Milliseconds 200
    }
    $text = Read-SharedText $logPath
    $tail = @()
    if ($text) { $tail = @((@($text -split "\r?\n")) | Select-Object -Last 20) }
    $bytes = 0
    if (Test-Path -LiteralPath $logPath) { $bytes = (Get-Item -LiteralPath $logPath).Length }
    return [ordered]@{
        schema = 1
        lane = $lane
        tree = $Tree
        log = $logPath
        logExists = [bool](Test-Path -LiteralPath $logPath)
        logBytes = $bytes
        chainloaderStarted = $chain
        fixtureLoadingSeen = $fixture
        fixturePluginTitle = $fixturePluginTitle
        chainSeenSeconds = $chainSeconds
        fixtureSeenSeconds = $fixtureSeconds
        lastSignal = (Get-LastLogSignal $logPath)
        logTail = $tail
        status = $(if ($chain -and $fixture) { 'LAUNCH_CHAIN_OK' } else { 'LAUNCH_CHAIN_MISSING' })
        timestamp = (Get-Date).ToString('o')
    }
}
function Get-BossLaunchState {
    param($Process, [string]$Tree, [double]$Elapsed)
    $logPath = Join-Path $Tree 'BepInEx/LogOutput.log'
    $logBytes = 0
    if (Test-Path -LiteralPath $logPath) { $logBytes = (Get-Item -LiteralPath $logPath).Length }
    $done = '-'
    $donePath = Join-Path $Tree 'done.txt'
    if (Test-Path -LiteralPath $donePath) { try { $done = (Get-Content -LiteralPath $donePath -Raw).Trim() } catch { $done = 'unreadable' } }
    $errorText = '-'
    $errorPath = Join-Path $Tree 'fixture-error.txt'
    if (Test-Path -LiteralPath $errorPath) { try { $errorText = (Get-Content -LiteralPath $errorPath -Raw).Trim() } catch { $errorText = 'unreadable' } }
    $suite = [bool](Test-Path -LiteralPath (Join-Path $Tree 'suite-result.json'))
    $exited = $true
    try { $exited = [bool]$Process.HasExited } catch { }
    return ('exited=' + $exited + ';elapsed=' + $Elapsed + 's;logBytes=' + $logBytes + ';done=' + $done + ';error=' + $errorText + ';suite=' + $suite + ';lastSignal=' + (Get-LastLogSignal $logPath))
}
function Wait-BossLaunchCase {
    param($Process, [string]$Tree, [string]$CaseId, [int]$RunTimeout, [string]$DiagPath)
    $started = Get-Date
    $deadline = $started.AddSeconds($RunTimeout)
    $nextDiag = $started
    while (-not $Process.HasExited) {
        $now = Get-Date
        $elapsed = [math]::Round(($now - $started).TotalSeconds, 1)
        if ($now -gt $deadline) {
            $state = Get-BossLaunchState -Process $Process -Tree $Tree -Elapsed $elapsed
            throw ('INVALID(harness-truncated): case=' + $CaseId + ' timeoutSeconds=' + $RunTimeout + ' ' + $state)
        }
        if ($now -ge $nextDiag) {
            $nextDiag = $now.AddSeconds(5)
            $line = 'WAIT case=' + $CaseId + ' ' + (Get-BossLaunchState -Process $Process -Tree $Tree -Elapsed $elapsed)
            Write-Output $line
            Add-Content -LiteralPath $DiagPath -Value $line -Encoding utf8NoBOM
        }
        if (Test-Path -LiteralPath (Join-Path $Tree 'fixture-error.txt')) {
            $errorText = (Get-Content -LiteralPath (Join-Path $Tree 'fixture-error.txt') -Raw).Trim()
            $state = Get-BossLaunchState -Process $Process -Tree $Tree -Elapsed $elapsed
            throw ($errorText + ' case=' + $CaseId + ' ' + $state)
        }
        Start-Sleep -Milliseconds 500
    }
    $elapsed = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
    $line = 'WAIT-DONE case=' + $CaseId + ' ' + (Get-BossLaunchState -Process $Process -Tree $Tree -Elapsed $elapsed)
    Write-Output $line
    Add-Content -LiteralPath $DiagPath -Value $line -Encoding utf8NoBOM
}

if ($List) {
    $catalog.cases | Select-Object id, skipPath, midPhase, repeats
    return
}

if ($SelfTest) {
    & python $analyzer --self-test --contract $contractPath --cases $catalogPath
    if ($LASTEXITCODE -ne 0) { throw "Analyzer self-test failed: $LASTEXITCODE" }
    $controlsOut = Join-Path $build ('selftest-controls-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    & $PSCommandPath -CatalogCheck -OutputDirectory $controlsOut
    if ($LASTEXITCODE -ne 0) { throw "Offline controls failed: $controlsOut" }
    Write-Output ('SELFTEST OFFLINE_CONTROLS PASS out=' + $controlsOut)
    return
}

$runId = [guid]::NewGuid().ToString('N')
if (-not $NativeWindowId) { $NativeWindowId = 'window-' + $runId.Substring(0, 8) }
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $build ('boss-restore-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $runId.Substring(0,8)) }
$run = Assert-BossRestorePath $run $build
if (-not $Analyze -and (Test-Path -LiteralPath $run)) { throw "NO-GO(out-locked): output directory already exists: $run" }
if ($Analyze -and -not (Test-Path -LiteralPath $run)) { throw "Analyze root missing: $run" }

$dtoPath = $null
$dtoSha = $null
$candidatePath = $null
$candidateSha = $null
$deployedSha = $null
$fixtureSha = ''
$dtoCandidates = @()
if ($DtoSource) { $dtoCandidates += $DtoSource } else {
    $dtoCandidates += (Join-Path $PSScriptRoot 'RoomSnapshotReceipt.cs')
    $dtoCandidates += (Join-Path (Split-Path -Parent $game) 'etgm-297-a1/tests/RoomSnapshotReceipt.cs')
    $dtoCandidates += (Join-Path $project '.claude/worktrees/297-a1/tests/RoomSnapshotReceipt.cs')
}
foreach ($candidate in $dtoCandidates) {
    if ($candidate -and (Test-Path -LiteralPath $candidate)) { $dtoPath = [IO.Path]::GetFullPath($candidate); break }
}
if ($dtoPath) { $dtoSha = Get-BossRestoreHash $dtoPath }

$deployedPlugin = Join-Path $game 'BepInEx/plugins/EtgMultiplayerMod.dll'
if (Test-Path -LiteralPath $deployedPlugin) { $deployedSha = Get-BossRestoreHash $deployedPlugin }

if ($CandidateManifest) {
    $manifest = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json -Depth 40
    if ($manifest.ok -ne $true -or $manifest.drift -ne $false -or $manifest.mode -cne 'PrivateCompile' -or $manifest.synthetic.mirror -or $manifest.retained.state -cne 'RETAINED' -or -not $manifest.retained.path) {
        throw 'Native execution requires a successful nonsynthetic build_review_candidate -RetainCandidate receipt.'
    }
    $candidatePath = [IO.Path]::GetFullPath($manifest.retained.path)
    $null = Assert-BossRestorePath $candidatePath $project
    $candidateSha = Get-BossRestoreHash $candidatePath
    if ($candidateSha -cne $manifest.retained.sha256 -or $manifest.retained.sha256 -cne $manifest.candidate.sha256) { throw 'Candidate bytes differ from the build receipt.' }
}

$sourceIdentity = [Collections.Generic.List[object]]::new()
foreach ($name in $fixtureSources) {
    $path = Join-Path $PSScriptRoot $name
    if (-not (Test-Path -LiteralPath $path)) { throw "Fixture source missing: $name" }
    $sourceIdentity.Add([ordered]@{path=$path; sha256=(Get-BossRestoreHash $path); kind='fixture-source'})
}
$sourceIdentity.Add([ordered]@{path=$catalogPath; sha256=$catalogHash; kind='catalog'})
$sourceIdentity.Add([ordered]@{path=$contractPath; sha256=$contractHash; kind='contract'})
$sourceIdentity.Add([ordered]@{path=$analyzer; sha256=(Get-BossRestoreHash $analyzer); kind='analyzer'})
$sourceIdentity.Add([ordered]@{path=$PSCommandPath; sha256=(Get-BossRestoreHash $PSCommandPath); kind='runner'})
if ($dtoPath) { $sourceIdentity.Add([ordered]@{path=$dtoPath; sha256=$dtoSha; kind='shared-dto-readonly'}) }

if ($ValidateOnly) {
    [pscustomobject]@{
        status = $(if ($dtoPath) { 'INPUT_VALIDATED_NOT_COMPILED' } else { 'INPUT_VALIDATED_DTO_MISSING' })
        issue = $expectedIssue; lane = $lane; cases = $caseIds; repeats = $Repeats; cameraView = $CameraView
        timeoutSeconds = $TimeoutSeconds
        dtoPath = $dtoPath; dtoSha256 = $dtoSha; deployedSha256 = $deployedSha; candidateSha256 = $candidateSha
        catalogSha256 = $catalogHash; contractSha256 = $contractHash
        nativeUnityExecution = $false; productAcceptance = $false
    }
    return
}

function Compile-BossRestoreFixture([string]$Root) {
    $inputs = Join-Path $Root 'inputs'
    $compiled = Join-Path $Root 'compiled'
    $null = New-Item -ItemType Directory -Path $inputs,$compiled -Force
    foreach ($name in $fixtureSources) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputs $name) }
    Copy-Item -LiteralPath $dtoPath -Destination (Join-Path $inputs 'RoomSnapshotReceipt.cs')
    if ((Get-BossRestoreHash (Join-Path $inputs 'RoomSnapshotReceipt.cs')) -cne $dtoSha) { throw 'DTO freeze changed during copy.' }
    $managed = Join-Path $game 'EtG_Data/Managed'
    $references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll','PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
        'UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ParticleSystemModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ScreenCaptureModule.dll') | ForEach-Object { Join-Path $managed $_ }
    $references += @((Join-Path $game 'BepInEx/core/BepInEx.dll'),(Join-Path $game 'BepInEx/core/0Harmony.dll'))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $fixtureDll = Join-Path $compiled 'BossRoomRestoreFixture.dll'
    $compileArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:library',"-out:$fixtureDll")
    $compileArgs += @('RealPlayBossRoomRestoreFixture.cs','RealPlayBossRoomRestoreObserve.cs','RoomSnapshotReceipt.cs') | ForEach-Object { Join-Path $inputs $_ }
    $compileArgs += $references | ForEach-Object { "-r:$_" }
    $compileLog = @(& $compiler @compileArgs 2>&1)
    $compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $Root 'compile.log') -Encoding utf8NoBOM
    $fixtureHash = if (Test-Path -LiteralPath $fixtureDll) { Get-BossRestoreHash $fixtureDll } else { '' }
    $script:fixtureSha = $fixtureHash
    Write-BossRestoreJson (Join-Path $Root 'compile-result.json') ([ordered]@{
        schema=1; issue=$expectedIssue; lane=$lane; status=$(if ($compileExit -eq 0) { 'COMPILED_NOT_RUN' } else { 'COMPILE_FAILED' })
        exitCode=$compileExit; compiler=$compiler; dtoPath=$dtoPath; dtoSha256=$dtoSha
        fixturePath=$fixtureDll; fixtureSha256=$fixtureHash; sources=@($sourceIdentity.ToArray())
        log=(Join-Path $Root 'compile.log'); nativeUnityExecution=$false; productAcceptance=$false
    })
    if ($compileExit -ne 0) { throw ('Boss restore fixture compile failed: ' + ($compileLog -join [Environment]::NewLine)) }
    return $fixtureDll
}

# -CatalogCheck --------------------------------------------------------------
# Offline proof for the two native findings:
#   1) catalog parse must not depend on Unity JsonUtility (both directions dropped List<T>),
#   2) every receipt goes through the managed writer and must satisfy write N -> read N (N > 0).
# It compiles the exact catalog-json region from the fixture plus the read-only shared DTO
# (tests/RoomSnapshotReceipt.cs) into a console program with three control groups:
#   clock:   17.87/1200 not exceeded, 1200/1200 not exceeded, 1201/1200 exceeded
#   catalog: managed ParseCatalog(cases.json).cases == 3, firstId == intro-off, serialize->reparse 3
#   writer:  SuiteReceiptV1(3 cases) and SnapshotReceiptV1(2 refs + 1 diff) write -> read round trip
if ($CatalogCheck) {
    $root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $build ('catalog-check-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
    $root = Assert-BossRestorePath $root $build
    if (Test-Path -LiteralPath $root) { throw "OutputDirectory must be fresh: $root" }
    $null = New-Item -ItemType Directory -Path $root -Force
    $fixtureSourcePath = Join-Path $PSScriptRoot 'RealPlayBossRoomRestoreFixture.cs'
    $fixtureText = [IO.File]::ReadAllText($fixtureSourcePath)
    $beginMarker = '// ===== catalog-json-begin ====='
    $endMarker = '// ===== catalog-json-end ====='
    $beginIndex = $fixtureText.IndexOf($beginMarker)
    $endIndex = $fixtureText.IndexOf($endMarker)
    if ($beginIndex -lt 0 -or $endIndex -lt $beginIndex) { throw 'Fixture source has no catalog-json region markers.' }
    $region = $fixtureText.Substring($beginIndex, ($endIndex - $beginIndex) + $endMarker.Length)
    $regionPath = Join-Path $root 'catalog-region.cs'
    [IO.File]::WriteAllText($regionPath, $region + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
    $dtoForCheck = Join-Path $PSScriptRoot 'RoomSnapshotReceipt.cs'
    $newLine = [Environment]::NewLine
    $driverHeader = 'using System;' + $newLine + 'using System.Collections;' + $newLine + 'using System.Collections.Generic;' + $newLine + 'using System.Globalization;' + $newLine + 'using System.Reflection;' + $newLine + 'using System.Text;' + $newLine + 'using System.IO;' + $newLine + 'using EtgMultiplayer.Tests;' + $newLine + $newLine
    $driverBody = @'
public static class BossRestoreCatalogCheck
{
    public static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("CATALOG_CHECK usage: <catalog.json>");
            return 3;
        }
        int failures = 0;
        bool clockYoungNotExceeded = !BossRestoreClock.Exceeded(17.87, 1200.0);
        bool clockLimitNotExceeded = !BossRestoreClock.Exceeded(1200.0, 1200.0);
        bool clockOldExceeded = BossRestoreClock.Exceeded(1201.0, 1200.0);
        if (!clockYoungNotExceeded || !clockLimitNotExceeded || !clockOldExceeded) { failures++; }
        string json = File.ReadAllText(args[0]);
        BossRestoreCaseCatalogV1 catalog = BossRestoreJson.ParseCatalog(json);
        string catalogJson = BossRestoreJsonWriter.Serialize(catalog);
        BossRestoreCaseCatalogV1 catalogAgain = BossRestoreJson.ParseCatalog(catalogJson);
        int catalogRoundTrip = catalogAgain.cases.Count;
        if (catalog.cases.Count != 3 || catalogRoundTrip != 3) { failures++; }
        SuiteReceiptV1 suite = new SuiteReceiptV1();
        suite.schema = 1;
        suite.issue = 298;
        suite.lane = "298-a1";
        suite.suiteRunId = "writer-check";
        suite.status = "WRITER_CHECK";
        for (int index = 0; index < 3; index++)
        {
            SuiteCaseV1 entry = new SuiteCaseV1();
            entry.caseId = "case-" + index.ToString(CultureInfo.InvariantCulture);
            entry.action = "rewind";
            entry.repeatIndex = index;
            entry.status = "WRITER_CHECK";
            suite.cases.Add(entry);
        }
        string suiteJson = BossRestoreJsonWriter.Serialize(suite);
        int suiteRead = ListCount(suiteJson, "cases");
        if (suite.cases.Count != 3 || suiteRead != 3) { failures++; }
        SnapshotReceiptV1 receipt = new SnapshotReceiptV1();
        receipt.schema = 1;
        receipt.issue = 298;
        receipt.runId = "writer-check";
        receipt.suiteRunId = "writer-check";
        receipt.caseId = "intro-off";
        receipt.action = "rewind";
        receipt.status = "SNAPSHOT_OBSERVED";
        receipt.candidateSha256 = "A" + new string('0', 63);
        receipt.fixtureSha256 = "B" + new string('0', 63);
        receipt.deployedSha256 = "C" + new string('0', 63);
        for (int index = 0; index < 2; index++)
        {
            SnapshotRefV1 reference = new SnapshotRefV1();
            reference.path = "snapshots/probe-" + index.ToString(CultureInfo.InvariantCulture) + ".json";
            reference.sha256 = "D" + new string('0', 63);
            reference.kind = "baseline";
            receipt.snapshots.Add(reference);
        }
        SnapshotDiffV1 diff = new SnapshotDiffV1();
        diff.item = "probe-item";
        diff.expected = "a";
        diff.observed = "b";
        diff.equal = false;
        diff.reason = "position-mismatch";
        receipt.diffs.Add(diff);
        string receiptJson = BossRestoreJsonWriter.Serialize(receipt);
        int snapshotsRead = ListCount(receiptJson, "snapshots");
        int diffsRead = ListCount(receiptJson, "diffs");
        if (receipt.snapshots.Count != 2 || snapshotsRead != 2 || receipt.diffs.Count != 1 || diffsRead != 1) { failures++; }
        Console.WriteLine("SELFTEST_CONTROLS clockYoungNotExceeded=" + clockYoungNotExceeded
            + " clockLimitNotExceeded=" + clockLimitNotExceeded
            + " clockOldExceeded=" + clockOldExceeded
            + " catalogCases=" + catalog.cases.Count.ToString(CultureInfo.InvariantCulture)
            + " catalogRoundTrip=" + catalogRoundTrip.ToString(CultureInfo.InvariantCulture)
            + " suiteWriteCases=" + suite.cases.Count.ToString(CultureInfo.InvariantCulture)
            + " suiteReadCases=" + suiteRead.ToString(CultureInfo.InvariantCulture)
            + " receiptWriteSnapshots=" + receipt.snapshots.Count.ToString(CultureInfo.InvariantCulture)
            + " receiptReadSnapshots=" + snapshotsRead.ToString(CultureInfo.InvariantCulture)
            + " receiptWriteDiffs=" + receipt.diffs.Count.ToString(CultureInfo.InvariantCulture)
            + " receiptReadDiffs=" + diffsRead.ToString(CultureInfo.InvariantCulture)
            + " firstId=" + (catalog.cases.Count > 0 ? catalog.cases[0].id : "<none>")
            + " writer=managed status=" + (failures == 0 ? "PASS" : "FAIL"));
        return failures == 0 ? 0 : 2;
    }

    private static int ListCount(string json, string field)
    {
        BossRestoreJsonNode root = BossRestoreJson.Parse(json);
        BossRestoreJsonNode list = root.Get(field);
        return list == null || list.Items == null ? 0 : list.Items.Count;
    }
}
'@
    $driverPath = Join-Path $root 'catalog-check.cs'
    [IO.File]::WriteAllText($driverPath, $driverHeader + $region + $newLine + $driverBody + $newLine, [Text.UTF8Encoding]::new($false))
    $managed = Join-Path $game 'EtG_Data/Managed'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $root 'catalog-check.exe'
    $compileArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:exe',"-out:$exe","-r:$managed/mscorlib.dll","-r:$managed/System.dll","-r:$managed/System.Core.dll",$driverPath,$dtoForCheck)
    $compileLog = @(& $compiler @compileArgs 2>&1)
    $compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $root 'catalog-check-compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { throw ('Catalog/controls check compile failed: ' + ($compileLog -join $newLine)) }
    $output = @(& $exe $catalogPath 2>&1)
    $checkExit = $LASTEXITCODE
    $controlLine = if (@($output).Count -gt 0) { [string]$output[0] } else { '' }
    $result = [ordered]@{
        schema = 1
        kind = 'offline-controls'
        issue = $expectedIssue
        lane = $lane
        status = $(if ($checkExit -eq 0) { 'OFFLINE_CONTROLS_PASS' } else { 'OFFLINE_CONTROLS_FAIL' })
        controls = [ordered]@{
            clock = 'elapsed 17.87/limit 1200 -> not exceeded; 1200/1200 -> not exceeded; 1201/1200 -> exceeded'
            catalog = 'managed ParseCatalog(cases.json) == 3 cases, firstId=intro-off, serialize->reparse == 3'
            writer = 'SuiteReceiptV1(3 cases) and SnapshotReceiptV1(2 refs + 1 diff) write -> read round trip'
        }
        catalog = $catalogPath
        catalogSha256 = $catalogHash
        fixtureSource = $fixtureSourcePath
        fixtureSourceSha256 = (Get-BossRestoreHash $fixtureSourcePath)
        sharedDto = $dtoForCheck
        sharedDtoSha256 = (Get-BossRestoreHash $dtoForCheck)
        region = $regionPath
        regionSha256 = (Get-BossRestoreHash $regionPath)
        driver = $driverPath
        exe = $exe
        compileExit = $compileExit
        checkExit = $checkExit
        controlLine = $controlLine
        output = @($output | ForEach-Object { "$_" })
        serializer = 'managed:BossRestoreJsonWriter / reader:BossRestoreJson (no JsonUtility)'
        nativeUnityExecution = $false
        productAcceptance = $false
        timestamp = (Get-Date).ToString('o')
    }
    Write-BossRestoreJson (Join-Path $root 'offline-controls.json') $result
    Write-Output ($output -join $newLine)
    Write-Output ('OFFLINE_CONTROLS exit=' + $checkExit + ' regionSha256=' + $result.regionSha256 + ' dtoSha256=' + $result.sharedDtoSha256 + ' out=' + $root)
    if ($checkExit -ne 0) { throw ('Offline controls failed with exit ' + $checkExit) }
    return
}

if ($CompileOnly) {
    if (-not $dtoPath) { throw 'COMPILE-BLOCKED(dto-missing): shared DTO tests/RoomSnapshotReceipt.cs not found; pass -DtoSource.' }
    $null = New-Item -ItemType Directory -Path $run -Force
    $null = Compile-BossRestoreFixture $run
    $parseErrors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($PSCommandPath, [ref]$null, [ref]$parseErrors)
    $psParseErrorCount = @($parseErrors).Count
    $recordPath = Join-Path $run 'compile-result.json'
    $record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json -Depth 40
    $record | Add-Member -NotePropertyName psParseErrors -NotePropertyValue $psParseErrorCount -Force
    $record | Add-Member -NotePropertyName psParseStatus -NotePropertyValue $(if ($psParseErrorCount -eq 0) { 'PS_AST_OK' } else { 'PS_AST_ERRORS' }) -Force
    Write-BossRestoreJson $recordPath $record
    Write-Output ("COMPILE-DONE exit=0 psParseErrors=$psParseErrorCount fixtureSha256=$($script:fixtureSha) out=$run")
    return
}

# -SanityLaunch --------------------------------------------------------------
# One A-side process, <=120s, no product receipts: only the four launch-isolation checks.
# Fixture DLL: -FixtureDll from an earlier -CompileOnly run, or compiled on the spot into <out>/compiled.
if ($SanityLaunch) {
    $sanityId = if ([string]::IsNullOrEmpty($SanityRunId)) { 'sanity-' + (Get-Date -Format 'yyyyMMdd-HHmmss') } else { $SanityRunId }
    if ($sanityId -notmatch '^[A-Za-z0-9._-]+$') { throw 'SanityRunId must match [A-Za-z0-9._-]+.' }
    $fixtureDllPath = $null
    $fixtureSourceKind = 'compiled-in-window'
    if (-not [string]::IsNullOrEmpty($FixtureDll)) {
        if (-not (Test-Path -LiteralPath $FixtureDll)) { throw ('FixtureDll not found: ' + $FixtureDll) }
        $fixtureDllPath = [IO.Path]::GetFullPath($FixtureDll)
        $fixtureSourceKind = 'prebuilt'
    }
    if (-not $dtoPath) { throw 'COMPILE-BLOCKED(dto-missing): shared DTO tests/RoomSnapshotReceipt.cs not found; pass -DtoSource.' }
    $candidateSource = 'manifest'
    if (-not $CandidateManifest) {
        if (-not $deployedSha) { throw 'SanityLaunch needs -CandidateManifest or a deployed EtgMultiplayerMod.dll.' }
        $candidatePath = $deployedPlugin
        $candidateSha = $deployedSha
        $candidateSource = 'deployed'
    }
    if ([string]::IsNullOrEmpty($candidateSha) -or $candidateSha -notmatch '^[0-9A-Fa-f]{64}$') {
        throw 'SanityLaunch needs a candidate DLL with a valid sha256 (deployed plugin or -CandidateManifest).'
    }
    if ([string]::IsNullOrEmpty($deployedSha)) { throw 'SanityLaunch needs the deployed EtgMultiplayerMod.dll for the negative control.' }
    $winhttpPath = Join-Path $game 'winhttp.dll'
    $doorstopPath = Join-Path $game 'doorstop_config.ini'
    $doorstopText = if (Test-Path -LiteralPath $doorstopPath) { Get-Content -LiteralPath $doorstopPath -Raw } else { '' }
    $targetAssembly = $null
    if ($doorstopText -match 'targetAssembly\s*=\s*([^\r\n]+)') { $targetAssembly = $Matches[1].Trim() }
    $loader = [ordered]@{
        schema = 1
        game = $game
        executable = (Join-Path $game 'EtG.exe')
        winhttp = [bool](Test-Path -LiteralPath $winhttpPath)
        doorstopConfig = [bool](Test-Path -LiteralPath $doorstopPath)
        doorstopEnabled = [bool]($doorstopText -match 'enabled\s*=\s*true')
        targetAssembly = $targetAssembly
        isolationRoute = 'game-dir loader (winhttp.dll + doorstop_config.ini) + --doorstop-target pointed at the tree preloader; BepInEx root is the tree because that is where the preloader lives'
    }
    $root = Join-Path $run 'root'
    $tree = Join-Path $root 'A'
    $treeLog = Join-Path $tree 'BepInEx/LogOutput.log'
    $markerPath = Join-Path $tree 'sanity-ready-A.json'
    $gameLog = Join-Path $game 'BepInEx/LogOutput.log'
    $logPath = Join-Path $tree 'player.log'
    $plan = [ordered]@{
        schema = 1
        kind = 'sanity-launch-plan'
        issue = $expectedIssue
        lane = $lane
        sanityRunId = $sanityId
        fixtureDll = $fixtureDllPath
        fixtureSourceKind = $fixtureSourceKind
        candidate = [ordered]@{ path = $candidatePath; sha256 = $candidateSha; source = $candidateSource }
        deployedPath = $deployedPlugin
        deployedSha256 = $deployedSha
        loader = $loader
        outputDirectory = $run
        tree = $tree
        workingDirectory = $tree
        timeoutSeconds = $SanityTimeoutSeconds
        checksExpected = @('launch-chain', 'bepinex-root', 'fixture-ready', 'graceful-exit')
        argv = (New-BossLaunchArguments -Tree $tree -Root $root -CaseId 'all' -RepeatCount 1 -RunSeed $Seed -View $CameraView -RunTimeout $SanityTimeoutSeconds -SuiteId $sanityId -LogPath $logPath -SanityId $sanityId)
        productAcceptance = $false
        externalMonitoring = [ordered]@{ tool = 'none'; covered = $false; consequence = 'UNCOVERED(no-coverage)' }
        timestamp = (Get-Date).ToString('o')
    }
    if ($DryRun) {
        $plan['status'] = 'SANITY_DRY_RUN_NOT_LAUNCHED'
        $plan['outputDirectoryExists'] = [bool](Test-Path -LiteralPath $run)
        $plan['fixtureDllNote'] = 'compiled on launch into <out>/compiled when -FixtureDll is absent'
        [pscustomobject]$plan | ConvertTo-Json -Depth 12
        return
    }
    if (-not ($loader.winhttp -and $loader.doorstopConfig -and $loader.doorstopEnabled)) {
        throw ('SanityLaunch aborted: game directory doorstop loader is not active: winhttp=' + $loader.winhttp + ' config=' + $loader.doorstopConfig + ' enabled=' + $loader.doorstopEnabled)
    }
    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing EtG process detected; nothing stopped or launched.' }
    if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be fresh: $run" }
    $null = New-Item -ItemType Directory -Path $run -Force
    if (-not $fixtureDllPath) {
        $fixtureDllPath = Compile-BossRestoreFixture $run
        $fixtureSourceKind = 'compiled-in-window'
    }
    $fixtureSha = Get-BossRestoreHash $fixtureDllPath
    New-BossRoleTree -Tree $tree -Run $root -FixturePath $fixtureDllPath -FixtureSha $fixtureSha -CandidatePathValue $candidatePath -CandidateSha $candidateSha -DeployedSha $deployedSha
    $arguments = New-BossLaunchArguments -Tree $tree -Root $root -CaseId 'all' -RepeatCount 1 -RunSeed $Seed -View $CameraView -RunTimeout $SanityTimeoutSeconds -SuiteId $sanityId -LogPath $logPath -SanityId $sanityId
    Write-BossRestoreJson (Join-Path $run 'launch-argv.json') ([ordered]@{
        schema = 1
        kind = 'sanity-launch-argv'
        issue = $expectedIssue
        lane = $lane
        sanityRunId = $sanityId
        executable = $loader.executable
        workingDirectory = $tree
        argv = $arguments
        fixtureDll = $fixtureDllPath
        fixtureSourceKind = $fixtureSourceKind
        fixtureSha256 = $fixtureSha
        dtoSha256 = $dtoSha
        candidatePath = $candidatePath
        candidateSha256 = $candidateSha
        candidateSource = $candidateSource
        deployedSha256 = $deployedSha
        timestamp = (Get-Date).ToString('o')
    })
    $gameLogBefore = if (Test-Path -LiteralPath $gameLog) { Get-BossRestoreHash $gameLog } else { $null }
    $gameProcess = Start-Process -FilePath $loader.executable -WorkingDirectory $tree -ArgumentList $arguments -PassThru -WindowStyle Hidden
    $started = Get-Date
    $deadline = $started.AddSeconds($SanityTimeoutSeconds)
    $nextDiag = $started
    $chainSeen = $false
    $fixtureLoadingSeen = $false
    $chainSeenSeconds = $null
    $fixtureSeenSeconds = $null
    $marker = $null
    $markerSeenSeconds = $null
    $sanityFixtureError = ''
    while ((Get-Date) -lt $deadline) {
        $text = Read-SharedText $treeLog
        if ($text) {
            if (-not $chainSeen -and $text -match 'Chainloader started') {
                $chainSeen = $true
                $chainSeenSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
            }
            if (-not $fixtureLoadingSeen -and $text -match $fixtureLoadingPattern) {
                $fixtureLoadingSeen = $true
                $fixtureSeenSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
            }
        }
        if ($null -eq $marker -and (Test-Path -LiteralPath $markerPath)) {
            try {
                $marker = Get-Content -LiteralPath $markerPath -Raw | ConvertFrom-Json -Depth 20
                $markerSeenSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
            } catch { $marker = $null }
        }
        if ($gameProcess.HasExited) { break }
        if (Test-Path -LiteralPath (Join-Path $tree 'fixture-error.txt')) {
            $sanityFixtureError = (Get-Content -LiteralPath (Join-Path $tree 'fixture-error.txt') -Raw).Trim()
            Write-Output ('WAIT sanity fixture-error ' + $sanityFixtureError)
            break
        }
        if ((Get-Date) -ge $nextDiag) {
            $nextDiag = (Get-Date).AddSeconds(5)
            $elapsed = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
            Write-Output ('WAIT sanity ' + (Get-BossLaunchState -Process $gameProcess -Tree $tree -Elapsed $elapsed))
        }
        Start-Sleep -Milliseconds 200
    }
    $closedWindow = $false
    if (-not $gameProcess.HasExited) {
        try { $closedWindow = $gameProcess.CloseMainWindow() } catch { $closedWindow = $false }
        $graceEnd = $started.AddSeconds([math]::Min($SanityTimeoutSeconds + 10, 115))
        while (-not $gameProcess.HasExited -and (Get-Date) -lt $graceEnd) { Start-Sleep -Milliseconds 200 }
    }
    $wallSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
    $exitCode = $null
    $exited = $false
    if ($gameProcess.HasExited) {
        $exited = $true
        try { $gameProcess.WaitForExit() } catch { }
        $exitCode = $gameProcess.ExitCode
    }
    $processId = $gameProcess.Id
    $finalLog = Read-SharedText $treeLog
    if (-not $finalLog) { $finalLog = '' }
    $finalMarker = $null
    if (Test-Path -LiteralPath $markerPath) {
        try { $finalMarker = Get-Content -LiteralPath $markerPath -Raw | ConvertFrom-Json -Depth 20 } catch { $finalMarker = $null }
    }
    $gameLogAfter = if (Test-Path -LiteralPath $gameLog) { Get-BossRestoreHash $gameLog } else { $null }
    $treeLogPathFull = [IO.Path]::GetFullPath($treeLog)
    $treeFull = [IO.Path]::GetFullPath($tree).TrimEnd([char]92)
    $bepRootExpected = Join-Path $tree 'BepInEx'
    $chainFinal = [bool]($finalLog -match 'Chainloader started')
    $fixtureFinal = [bool]($finalLog -match $fixtureLoadingPattern)
    $treeLogBytes = 0
    if (Test-Path -LiteralPath $treeLog) { $treeLogBytes = (Get-Item -LiteralPath $treeLog).Length }
    $checks = @()
    $checks += [ordered]@{
        id = 'launch-chain'
        passed = [bool]($chainFinal -and $fixtureFinal)
        detail = ('tree BepInEx log must contain "Chainloader started" and "Loading [' + $fixturePluginTitle + '"')
        evidence = [ordered]@{
            log = $treeLogPathFull
            logExists = [bool](Test-Path -LiteralPath $treeLog)
            logBytes = $treeLogBytes
            logSha256 = $(if (Test-Path -LiteralPath $treeLog) { Get-BossRestoreHash $treeLog } else { $null })
            chainloaderStarted = $chainFinal
            fixtureLoadingSeen = $fixtureFinal
            chainSeenSeconds = $chainSeenSeconds
            fixtureSeenSeconds = $fixtureSeenSeconds
            logTail = $(if ($finalLog) { @((@($finalLog -split "\r?\n")) | Select-Object -Last 20) } else { @() })
        }
    }
    $markerBepRoot = if ($null -ne $finalMarker) { [string]$finalMarker.bepInExRoot } else { $null }
    $rootMatch = $false
    if (-not [string]::IsNullOrEmpty($markerBepRoot)) {
        try { $rootMatch = ([IO.Path]::GetFullPath($markerBepRoot).TrimEnd([char]92) -ieq [IO.Path]::GetFullPath($bepRootExpected).TrimEnd([char]92)) } catch { $rootMatch = $false }
    }
    $logInsideTree = $treeLogPathFull.StartsWith($treeFull + [char]92, [StringComparison]::OrdinalIgnoreCase)
    $gameLogUnchanged = ($gameLogBefore -eq $gameLogAfter)
    $checks += [ordered]@{
        id = 'bepinex-root'
        passed = [bool]($logInsideTree -and $rootMatch -and $gameLogUnchanged)
        detail = 'BepInEx log is written inside the tree, the fixture-reported BepInEx root equals <tree>/BepInEx, and the game directory LogOutput.log is unchanged'
        evidence = [ordered]@{
            treeLog = $treeLogPathFull
            logInsideTree = [bool]$logInsideTree
            expectedBepInExRoot = [IO.Path]::GetFullPath($bepRootExpected)
            fixtureReportedBepInExRoot = $markerBepRoot
            rootMatch = [bool]$rootMatch
            fixtureTreeGuard = 'fixture throws unless Paths.BepInExRootPath/.. equals <root>/A and generation-probe-owned.txt exists; the marker is written only after that guard'
            gameDirLog = $gameLog
            gameDirLogSha256Before = $gameLogBefore
            gameDirLogSha256After = $gameLogAfter
            gameDirLogUnchanged = [bool]$gameLogUnchanged
        }
    }
    $markerPidOk = ($null -ne $finalMarker -and [int]$finalMarker.pid -eq [int]$processId)
    $markerRunOk = ($null -ne $finalMarker -and [string]$finalMarker.suiteRunId -ceq $sanityId)
    $markerRoleOk = ($null -ne $finalMarker -and [string]$finalMarker.role -ceq 'A')
    $checks += [ordered]@{
        id = 'fixture-ready'
        passed = [bool]($null -ne $finalMarker -and $markerPidOk -and $markerRunOk -and $markerRoleOk)
        detail = 'fixture-written sanity-ready-A.json inside the tree carries suiteRunId/pid/role matching this launch'
        evidence = [ordered]@{
            marker = $markerPath
            markerExists = [bool](Test-Path -LiteralPath $markerPath)
            markerSha256 = $(if (Test-Path -LiteralPath $markerPath) { Get-BossRestoreHash $markerPath } else { $null })
            markerSeenSeconds = $markerSeenSeconds
            suiteRunId = $(if ($null -ne $finalMarker) { [string]$finalMarker.suiteRunId } else { $null })
            expectedSuiteRunId = $sanityId
            pid = $(if ($null -ne $finalMarker) { $finalMarker.pid } else { $null })
            expectedPid = $processId
            role = $(if ($null -ne $finalMarker) { [string]$finalMarker.role } else { $null })
            status = $(if ($null -ne $finalMarker) { [string]$finalMarker.status } else { $null })
            gameManagerReady = $(if ($null -ne $finalMarker) { $finalMarker.gameManagerReady } else { $null })
        }
    }
    $selfExitOk = [bool]($exited -and (-not $closedWindow) -and $null -ne $exitCode -and [int]$exitCode -eq 0 -and $wallSeconds -le $SanityTimeoutSeconds)
    $checks += [ordered]@{
        id = 'graceful-exit'
        passed = $selfExitOk
        detail = 'process exited by itself inside the timeout with exit code 0; CloseMainWindow was the only fallback and Kill is never used'
        evidence = [ordered]@{
            exited = [bool]$exited
            exitCode = $exitCode
            wallSeconds = $wallSeconds
            timeoutSeconds = $SanityTimeoutSeconds
            closeMainWindowRequested = [bool]$closedWindow
            selfExited = [bool]($exited -and -not $closedWindow)
            forcedKill = $false
        }
    }
    $failedChecks = @($checks | Where-Object { -not $_.passed } | ForEach-Object { $_.id })
    $sanityStatus = if ($failedChecks.Count -eq 0) { 'SANITY_PASS' } else { 'SANITY_FAIL(missing:' + ($failedChecks -join ',') + ')' }
    # A dead fixture Awake is a fixture-side INVALID, not a launch-isolation violation: keep the four
    # checks as evidence but classify the window by the fixture error string.
    $sanityClassification = ''
    if (-not [string]::IsNullOrEmpty($sanityFixtureError)) {
        if ($sanityFixtureError -match 'fixture:catalog') { $sanityClassification = 'INVALID(fixture:catalog)' }
        elseif ($sanityFixtureError -match 'fixture:identity') { $sanityClassification = 'INVALID(fixture:identity)' }
        else { $sanityClassification = 'INVALID(fixture:init)' }
        $sanityStatus = $sanityClassification
    }
    $sanityUncovered = @()
    if (-not ($chainFinal -and $fixtureFinal)) { $sanityUncovered += 'UNCOVERED(sanity-load-chain:see-checks.launch-chain)' }
    if (-not $selfExitOk) { $sanityUncovered += 'UNCOVERED(sanity-exit:see-checks.graceful-exit)' }
    $sanityResult = [ordered]@{
        schema = 1
        kind = 'sanity-launch'
        issue = $expectedIssue
        lane = $lane
        sanityRunId = $sanityId
        status = $sanityStatus
        checks = $checks
        classification = $sanityClassification
        fixtureError = $sanityFixtureError
        process = [ordered]@{
            pid = $processId
            exited = [bool]$exited
            aliveAfterWindow = [bool](-not $exited)
            exitCode = $exitCode
            wallSeconds = $wallSeconds
            selfExited = [bool]($exited -and -not $closedWindow)
            closeMainWindowRequested = [bool]$closedWindow
            forcedKill = $false
        }
        launch = [ordered]@{
            executable = $loader.executable
            workingDirectory = $tree
            doorstopTarget = (Join-Path $tree 'BepInEx/core/BepInEx.Preloader.dll')
            argv = $arguments
            fixtureDll = $fixtureDllPath
            fixtureSourceKind = $fixtureSourceKind
            fixtureSha256 = $fixtureSha
            dtoSha256 = $dtoSha
            candidatePath = $candidatePath
            candidateSha256 = $candidateSha
            candidateSource = $candidateSource
            deployedSha256 = $deployedSha
            tree = $tree
            log = $treeLogPathFull
        }
        loader = $loader
        externalMonitoring = [ordered]@{ tool = 'none'; covered = $false; consequence = 'UNCOVERED(no-coverage)' }
        uncovered = $sanityUncovered
        productAcceptance = $false
        nativeUnityExecution = $true
        timestamp = (Get-Date).ToString('o')
    }
    Write-BossRestoreJson (Join-Path $run 'sanity-result.json') $sanityResult
    Write-Output ('SANITY ' + $sanityStatus + ' checks=' + (($checks | ForEach-Object { $_.id + ':' + [string]$_.passed }) -join ',') + ' exit=' + $exitCode + ' seconds=' + $wallSeconds + ' out=' + $run)
    if ($failedChecks.Count -gt 0) {
        throw ('SanityLaunch failed: ' + $sanityStatus + ' (see ' + (Join-Path $run 'sanity-result.json') + ')')
    }
    return
}

if ($Analyze) {
    $analysisPath = Join-Path $run 'analysis.json'
    & python $analyzer --root $run --contract $contractPath --cases $catalogPath --out $analysisPath
    $analyzeExit = $LASTEXITCODE
    Write-Output "ANALYZE exit=$analyzeExit analysis=$analysisPath"
    if ($analyzeExit -ne 0) { throw "Analyzer reported violations: $analysisPath" }
    return
}

# -LaunchGame ---------------------------------------------------------------
# The single product-window entry. All three flags are real switches; a launch (or dry-run) without
# them is refused, so the static gate's flag reading is authoritative and not a self-signed constant.
if (-not $LaunchGame) {
    throw 'Select a mode: -List, -ValidateOnly, -CompileOnly, -SanityLaunch, -LaunchGame, -Analyze or -SelfTest.'
}
if (-not $UserAuthorizedLive) { throw 'LaunchGame requires -UserAuthorizedLive (explicit user authorization).' }
if (-not $SaveProtectionWaived) { throw 'LaunchGame requires -SaveProtectionWaived (save protection waiver; the runner only backs up and audits the formal save).' }
if (-not $CandidateManifest -and -not $DryRun) { throw 'LaunchGame requires -CandidateManifest from tools/build_review_candidate.ps1 -RetainCandidate (a dry-run may omit it and then reports candidatePath=null).' }
if (-not $dtoPath) { throw 'COMPILE-BLOCKED(dto-missing): shared DTO tests/RoomSnapshotReceipt.cs not found; pass -DtoSource.' }
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing EtG detected; nothing stopped or launched.' }
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive ([bool]$UserAuthorizedLive) -SaveProtectionWaived ([bool]$SaveProtectionWaived)

$formal = Join-Path $env:USERPROFILE 'AppData/LocalLow/Dodge Roll/Enter the Gungeon'
$winhttpPath = Join-Path $game 'winhttp.dll'
$doorstopPath = Join-Path $game 'doorstop_config.ini'
$doorstopText = if (Test-Path -LiteralPath $doorstopPath) { Get-Content -LiteralPath $doorstopPath -Raw } else { '' }
$targetAssembly = $null
if ($doorstopText -match 'targetAssembly\s*=\s*([^\r\n]+)') { $targetAssembly = $Matches[1].Trim() }
$loader = [ordered]@{
    schema = 1
    game = $game
    executable = (Join-Path $game 'EtG.exe')
    winhttp = [bool](Test-Path -LiteralPath $winhttpPath)
    doorstopConfig = [bool](Test-Path -LiteralPath $doorstopPath)
    doorstopEnabled = [bool]($doorstopText -match 'enabled\s*=\s*true')
    targetAssembly = $targetAssembly
    isolationRoute = 'game-dir loader (winhttp.dll + doorstop_config.ini) + --doorstop-target pointed at the tree preloader; BepInEx root is the tree because that is where the preloader lives'
}
$launchCases = if ($Case -eq 'all') { @($caseIds) } else { @($Case -split ',' | ForEach-Object { $_.Trim() }) }
$splat = @{
    LaunchGame = $true
    UserAuthorizedLive = $true
    SaveProtectionWaived = $true
    CandidateManifest = $CandidateManifest
    OutputDirectory = $run
    Case = $Case
    Repeats = $Repeats
    Seed = $Seed
    CameraView = $CameraView
    TimeoutSeconds = $TimeoutSeconds
    NativeWindowId = $NativeWindowId
}
# One runtime tree for the whole window (<run>/A), same shape the v1 analyzer resolves suite
# receiptPath against (<root>/A/cycles) and the same shape attempt-a1 used for its 3 launches.
$productRoot = $run
$productTree = Join-Path $run 'A'
$argvByCase = @()
foreach ($launchCase in $launchCases) {
    $argvByCase += [ordered]@{
        caseId = $launchCase
        root = $productRoot
        tree = $productTree
        argv = (New-BossLaunchArguments -Tree $productTree -Root $productRoot -CaseId $launchCase -RepeatCount $Repeats -RunSeed $Seed -View $CameraView -RunTimeout $TimeoutSeconds -SuiteId ($runId + '-' + $launchCase) -LogPath (Join-Path $productTree 'player.log') -SanityId '')
    }
}
$launchPlan = [ordered]@{
    schema = 1
    kind = 'launch-game-plan'
    issue = $expectedIssue
    lane = $lane
    status = 'NOT_LAUNCHED'
    dryRun = [bool]$DryRun
    launchGame = [bool]$LaunchGame
    userAuthorizedLive = [bool]$UserAuthorizedLive
    saveProtectionWaived = [bool]$SaveProtectionWaived
    outputDirectory = $run
    outputDirectoryExists = [bool](Test-Path -LiteralPath $run)
    caseFilter = $Case
    cases = $launchCases
    repeats = $Repeats
    seed = $Seed
    cameraView = $CameraView
    timeoutSeconds = $TimeoutSeconds
    nativeWindowId = $NativeWindowId
    candidateManifest = $CandidateManifest
    candidatePath = $candidatePath
    candidateSha256 = $candidateSha
    deployedSha256 = $deployedSha
    dtoPath = $dtoPath
    dtoSha256 = $dtoSha
    runnerSha256 = (Get-BossRestoreHash $PSCommandPath)
    splatKeys = @($splat.Keys)
    launchGuards = [ordered]@{
        launchGame = [bool]$LaunchGame
        userAuthorizedLive = [bool]$UserAuthorizedLive
        saveProtectionWaived = [bool]$SaveProtectionWaived
        dryRun = [bool]$DryRun
        outputDirectoryAbsolute = [bool][IO.Path]::IsPathRooted($run)
        outputDirectoryExists = [bool](Test-Path -LiteralPath $run)
        candidateSha256 = $candidateSha
        etgProcesses = @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count
    }
    loader = $loader
    save = [ordered]@{
        mode = 'full-copy-before-window'
        source = $formal
        restore = 'never (compare only); the runner only diffs before/after'
        waived = $true
    }
    argvByCase = $argvByCase
    productAcceptance = $false
    timestamp = (Get-Date).ToString('o')
}
if ($DryRun) {
    $launchPlan.status = 'DRY_RUN_NOT_LAUNCHED'
    $launchPlan.outputDirectoryExists = [bool](Test-Path -LiteralPath $run)
    [pscustomobject]$launchPlan | ConvertTo-Json -Depth 14
    return
}
if (-not ($loader.winhttp -and $loader.doorstopConfig -and $loader.doorstopEnabled)) {
    throw ('LaunchGame aborted: game directory doorstop loader is not active: winhttp=' + $loader.winhttp + ' config=' + $loader.doorstopConfig + ' enabled=' + $loader.doorstopEnabled)
}
# Launcher lock (Lead rule 2026-10-24): an existing target or a second launcher instance must exit
# NO-GO(out-locked) before any game process starts. The lock is an exclusive file handle kept for the
# whole window, so a re-entrant launch cannot pass the same check.
if (Test-Path -LiteralPath $run) { throw "NO-GO(out-locked): output directory already exists: $run" }
$lockPath = $run + '.launcher-lock'
$lockHandle = $null
try {
    $lockHandle = [IO.File]::Open($lockPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
} catch {
    # A stale lock file (previous crash) has no live handle: probe it exclusively, then replace it.
    $reclaim = $false
    try {
        $probe = [IO.File]::Open($lockPath, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $probe.Dispose()
        $reclaim = $true
    } catch {
        $reclaim = $false
    }
    if (-not $reclaim) {
        throw ('NO-GO(out-locked): launcher lock is held by another instance: ' + $lockPath)
    }
    Remove-Item -LiteralPath $lockPath -Force
    $lockHandle = [IO.File]::Open($lockPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
}
$lockWriter = [IO.StreamWriter]::new($lockHandle)
$lockWriter.WriteLine('pid=' + $PID + ' out=' + $run + ' window=' + $NativeWindowId + ' at=' + (Get-Date).ToString('o'))
$lockWriter.Flush()
$lockWriter.Dispose()

$status = 'NOT_STARTED'
$failure = ''
$failureCase = ''
$cleanupFailures = [Collections.Generic.List[string]]::new()
$owners = [Collections.Generic.List[object]]::new()
$launched = $false
$saveBefore = $null
$saveBackupDir = $null
$saveAudit = $null
$launchRows = [Collections.Generic.List[object]]::new()
try {
    $null = New-Item -ItemType Directory -Path $run
    $fixtureDll = Compile-BossRestoreFixture $run
    $inputs = Join-Path $run 'inputs'
    $compiled = Join-Path $run 'compiled'
    foreach ($name in @('ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ProbePlatformPolicy.cs')) {
        if (-not (Test-Path -LiteralPath (Join-Path $inputs $name))) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputs $name) }
    }
    $managed = Join-Path $game 'EtG_Data/Managed'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $patcher = Join-Path $compiled 'ProbeEarlyIsolation.dll'
    $patcherArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:library',"-out:$patcher","-r:$managed/mscorlib.dll","-r:$managed/System.dll","-r:$managed/System.Core.dll","-r:$game/BepInEx/core/Mono.Cecil.dll")
    $patcherArgs += @('ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ProbePlatformPolicy.cs') | ForEach-Object { Join-Path $inputs $_ }
    $patcherLog = @(& $compiler @patcherArgs 2>&1)
    $patcherExit = $LASTEXITCODE
    $patcherLog | Set-Content -LiteralPath (Join-Path $run 'patcher-compile.log') -Encoding utf8NoBOM
    if ($patcherExit -ne 0) { throw ('Save isolation patcher compile failed: ' + ($patcherLog -join [Environment]::NewLine)) }
    $frozenCandidate = Join-Path $inputs 'EtgMultiplayerMod.dll'
    Copy-Item -LiteralPath $candidatePath -Destination $frozenCandidate
    if ((Get-BossRestoreHash $frozenCandidate) -cne $candidateSha) { throw 'Candidate freeze changed.' }
    $formalFiles = @()
    foreach ($relative in @('EtG.exe','steam_appid.txt','doorstop_config.ini','BepInEx/plugins/EtgMultiplayerMod.dll','BepInEx/config/com.local.etg.multiplayer.cfg')) {
        $path = Join-Path $game $relative
        $formalFiles += [ordered]@{path=$path; sha256=(Get-BossRestoreHash $path)}
    }
    Write-BossRestoreJson (Join-Path $run 'formal-files-before.json') $formalFiles
    $saveBefore = @(Get-ProbeSaveSnapshot -Directory $formal)
    $saveBackupDir = Join-Path $run 'formal-save-backup'
    $null = New-Item -ItemType Directory -Path $saveBackupDir
    Copy-ProbeFullSaveBackup -Directory $formal -Before $saveBefore -Destination $saveBackupDir
    Write-BossRestoreJson (Join-Path $run 'save-before-manifest.json') ([ordered]@{
        schema = 1
        kind = 'formal-save-backup'
        source = $formal
        backup = $saveBackupDir
        entries = @($saveBefore.Count)
        files = @(@($saveBefore | Where-Object { $_.Kind -eq 'File' }).Count)
        restore = 'never (compare only)'
        saveProtectionWaived = $true
        timestamp = (Get-Date).ToString('o')
    })
    $diagPath = Join-Path $run 'wait-diagnostics.log'
    [IO.File]::WriteAllText($diagPath, '', [Text.UTF8Encoding]::new($false))
    $exe = Join-Path $game 'EtG.exe'
    $runtime = $productTree
    New-BossRoleTree -Tree $runtime -Run $run -FixturePath $fixtureDll -FixtureSha $script:fixtureSha -CandidatePathValue $frozenCandidate -CandidateSha $candidateSha -DeployedSha $deployedSha
    Copy-Item -LiteralPath $patcher -Destination (Join-Path $runtime 'BepInEx/patchers') -Force
    $null = New-Item -ItemType Directory -Path (Join-Path $runtime 'save') -Force
    [IO.File]::WriteAllText((Join-Path $runtime 'BepInEx/config/com.local.etg.multiplayer.cfg'), '[Network]' + [Environment]::NewLine)
    foreach ($launchCase in $launchCases) {
        if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Unowned game appeared; no further process launched.' }
        $failureCase = $launchCase
        foreach ($stale in @('done.txt','fixture-error.txt','suite-result.json')) {
            $stalePath = Join-Path $runtime $stale
            if (Test-Path -LiteralPath $stalePath) { Remove-Item -LiteralPath $stalePath -Force }
        }
        Write-BossRestoreJson (Join-Path $runtime 'request.json') ([ordered]@{
            schema=1; suiteRunId=$runId; nativeWindowId=$NativeWindowId; caseFilter=$launchCase; repeats=$Repeats; cameraView=$CameraView
            seed=$Seed; floorScene=$catalog.floorScene; timeoutSeconds=$TimeoutSeconds; mode='single'
            candidateSha256=$candidateSha; deployedSha256=$deployedSha
        })
        $arguments = New-BossLaunchArguments -Tree $runtime -Root $run -CaseId $launchCase -RepeatCount $Repeats -RunSeed $Seed -View $CameraView -RunTimeout $TimeoutSeconds -SuiteId ($runId + '-' + $launchCase) -LogPath (Join-Path $runtime 'player.log') -SanityId ''
        $process = Start-Process -FilePath $exe -WorkingDirectory $runtime -ArgumentList $arguments -WindowStyle Hidden -PassThru
        $owners.Add([pscustomobject]@{role=('A-' + $launchCase); caseId=$launchCase; process=$process; pid=$process.Id; start=$process.StartTime; runtime=$runtime; executable=$exe})
        $launched = $true
        $launchRecord = [ordered]@{
            caseId=$launchCase; nativeWindowId=$NativeWindowId; pid=$process.Id; started=$process.StartTime.ToString('o');
            executable=$exe; workingDirectory=$runtime; arguments=$arguments; suiteRunId=($runId + '-' + $launchCase)
            candidateSha256=$candidateSha; fixtureSha256=$script:fixtureSha; dtoSha256=$dtoSha
        }
        $launchRows.Add($launchRecord)
        $chain = Wait-BossLaunchChain -Tree $runtime -Seconds 30
        Write-BossRestoreJson (Join-Path $run ('launch-chain-' + $launchCase + '.json')) $chain
        if ($chain.status -ne 'LAUNCH_CHAIN_OK') {
            throw ('INVALID(launch-chain): case=' + $launchCase + ' log=' + $chain.log + ';logBytes=' + $chain.logBytes + ';chainloaderStarted=' + $chain.chainloaderStarted + ';fixtureLoadingSeen=' + $chain.fixtureLoadingSeen + ';logExists=' + $chain.logExists + ';lastSignal=' + $chain.lastSignal + ';tail=' + (($chain.logTail | Select-Object -Last 3) -join ' | '))
        }
        Wait-BossLaunchCase -Process $process -Tree $runtime -CaseId $launchCase -RunTimeout $TimeoutSeconds -DiagPath $diagPath
        $process.Refresh()
        if ($process.ExitCode -ne 0) {
            throw ('INVALID(exit-code): case=' + $launchCase + ' exitCode=' + $process.ExitCode + ' ' + (Get-BossLaunchState -Process $process -Tree $runtime -Elapsed 0))
        }
        $donePath = Join-Path $runtime 'done.txt'
        if (-not (Test-Path -LiteralPath $donePath)) {
            throw ('INVALID(no-done): case=' + $launchCase + ' ' + (Get-BossLaunchState -Process $process -Tree $runtime -Elapsed 0))
        }
        $done = (Get-Content -LiteralPath $donePath -Raw).Trim()
        if ($done -notlike 'SNAPSHOT_OBSERVED*') { throw "Launch $launchCase status: $done" }
        $suitePath = Join-Path $runtime 'suite-result.json'
        if (-not (Test-Path -LiteralPath $suitePath)) { throw "Launch $launchCase wrote no suite-result.json." }
        $null = New-Item -ItemType Directory -Path (Join-Path $run 'suites') -Force
        Copy-Item -LiteralPath $suitePath -Destination (Join-Path $run ('suites/' + $launchCase + '.json')) -Force
        $caseLog = Join-Path $runtime 'BepInEx/LogOutput.log'
        if (Test-Path -LiteralPath $caseLog) {
            $null = New-Item -ItemType Directory -Path (Join-Path $run 'logs') -Force
            Copy-Item -LiteralPath $caseLog -Destination (Join-Path $run ('logs/' + $launchCase + '.LogOutput.log')) -Force
        }
        Start-Sleep -Milliseconds 200
    }
    Write-BossRestoreJson (Join-Path $run 'launches.json') @($launchRows.ToArray())
    $analysisPath = Join-Path $run 'analysis.json'
    & python $analyzer --root $run --contract $contractPath --cases $catalogPath --out $analysisPath
    $analyzeExit = $LASTEXITCODE
    if ($analyzeExit -ne 0) { throw "Analyzer reported violations: $analysisPath" }
    $status = 'OBSERVED_REVIEW_REQUIRED'
} catch {
    $status = 'FIXTURE_ERROR'
    $failure = $_.Exception.Message
    try {
        Write-BossRestoreJson (Join-Path $run 'failure.json') ([ordered]@{
            schema = 1
            issue = $expectedIssue
            lane = $lane
            caseId = $failureCase
            failure = $failure
            timestamp = (Get-Date).ToString('o')
        })
    } catch { }
} finally {
    foreach ($ownerRecord in $owners) {
        $errorText = Stop-ProbeOwnedProcess -Process $ownerRecord.process -StartedAt $ownerRecord.start -Executable $ownerRecord.executable
        if ($errorText) { $cleanupFailures.Add("$($ownerRecord.role): $errorText") }
    }
    if ($lockHandle) {
        try { $lockHandle.Dispose() } catch { }
        try { Remove-Item -LiteralPath $lockPath -Force -ErrorAction SilentlyContinue } catch { }
    }
    if ($saveBefore) {
        $saveAudit = Get-ProbeSaveAudit -Directory $formal -Before $saveBefore -ExcludeRelative @('Analytics') -ExcludedReason 'unity-analytics-non-save'
        Write-BossRestoreJson (Join-Path $run 'save-after-audit.json') $saveAudit
        if (@($saveAudit.failures) -contains 'FORMAL_SAVE_AUDIT_FAILED') {
            $cleanupFailures.Add('Formal save audit failed; backup retained, no automatic restore.')
        }
    }
    $logs = Join-Path $run 'logs'
    foreach ($ownerRecord in $owners) {
        $tree = $ownerRecord.runtime
        $treeLog = Join-Path $tree 'BepInEx/LogOutput.log'
        if (Test-Path -LiteralPath $treeLog) {
            $null = New-Item -ItemType Directory -Path $logs -Force
            Copy-Item -LiteralPath $treeLog -Destination (Join-Path $logs ($ownerRecord.caseId + '.LogOutput.log')) -Force
        }
        foreach ($relative in @('BepInEx','save')) {
            $target = Join-Path $tree $relative
            if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
    $saveChanged = @()
    $saveConclusion = 'NOT_AUDITED'
    if ($saveAudit) {
        $saveChanged = @($saveAudit.changed)
        $saveConclusion = [string]$saveAudit.formalSaveConclusion
    }
    Write-BossRestoreJson (Join-Path $run 'run-result.json') ([ordered]@{
        schema=1; issue=$expectedIssue; lane=$lane; status=$status; error=$failure; failureCase=$failureCase
        suiteRunId=$runId; nativeWindowId=$NativeWindowId
        caseFilter=$Case; repeats=$Repeats; cameraView=$CameraView; seed=$Seed
        launchGame=[bool]$LaunchGame; userAuthorizedLive=[bool]$UserAuthorizedLive; saveProtectionWaived=[bool]$SaveProtectionWaived
        candidateSha256=$candidateSha; deployedSha256=$deployedSha; dtoSha256=$dtoSha
        fixtureSha256=$script:fixtureSha; nativeUnityExecution=$launched; productAcceptance=$false
        timeoutSeconds=$TimeoutSeconds; startedAt=(Get-Date).ToString('o')
        launcherLock=$lockPath
        cleanup=$(if ($cleanupFailures.Count) { 'BLOCKED' } else { 'CLEANED' })
        cleanupFailures=@($cleanupFailures.ToArray())
        launches=@($launchRows.ToArray())
        save=[ordered]@{
            saveProtectionWaived=$true
            mode='full-copy-before-window'
            backup=$saveBackupDir
            restore='never (compare only)'
            conclusion=$saveConclusion
            changed=$saveChanged
            formalChanged=$(if ($saveAudit) { @($saveAudit.formalChanged) } else { @() })
            formalAdded=$(if ($saveAudit) { @($saveAudit.formalAdded) } else { @() })
            formalMissing=$(if ($saveAudit) { @($saveAudit.formalMissing) } else { @() })
            failures=$(if ($saveAudit) { @($saveAudit.failures) } else { @() })
        }
    })
    Write-Output "$status $run"
}
if ($status -eq 'FIXTURE_ERROR' -or $cleanupFailures.Count) {
    throw ('Boss restore fixture incomplete: ' + $failure + ' ' + ($cleanupFailures -join '; '))
}
