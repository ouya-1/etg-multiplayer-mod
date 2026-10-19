# #19 原生读数用例（I19-C2）：唯一用例 I19-ID-PREFIX-NATIVE（运行时反射读 ID 前缀/会话 tag）。
# R1（主菜单/前厅入口）已整段撤掉；runner 仍做运行前/后环境快照与还原，但那是命令自身安全要求
# （审计写进 native-result.json 的 environment 字段），不再作为票面用例 I19-NATIVE-ENV。
#
# 依据：task-2 metis 计划修订版 R13/R14；momus-19 A/delta 复审放行；沿用 tests/ProbeRunRules.ps1 与
# tests/ProbeAuthorizedLive.ps1 的 USER_AUTHORIZED_LIVE 口径（不修改这两个规则文件）。
#
# 用法（工作目录 = 仓库根）：
#   pwsh -NoProfile -File tests\test_issue19_native.ps1 -ProductPath build\issue19-20261020b\EtgMultiplayerMod.dll -Out build\native19-20261020b -UserAuthorizedLive -TimeoutSeconds 180
#
# 输出目录必须全新；退出码 0 仅当 I19-ID-PREFIX-NATIVE PASS 且环境审计/还原一致。
param(
    [Parameter(Mandatory = $true)][string]$ProductPath,
    [string]$Out = '',
    [switch]$UserAuthorizedLive,
    [switch]$SaveProtectionWaived,
    [int]$TimeoutSeconds = 300,
    [switch]$CompileOnly,
    [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')

$repo = Split-Path -Parent $PSScriptRoot
if (-not $GameRoot) { $GameRoot = Split-Path -Parent $repo }
$cwd = (Get-Location).Path

function Resolve-FullPath {
    param([string]$Path, [string]$Base)
    if ([IO.Path]::IsPathRooted($Path)) { return [IO.Path]::GetFullPath($Path) }
    return [IO.Path]::GetFullPath((Join-Path $Base $Path))
}
function Get-Sha256 {
    param([string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Write-JsonFile {
    param([string]$Path, $Value)
    $Value | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Path -Encoding utf8
}
function Format-ArgumentLine {
    # Start-Process -ArgumentList 传数组时 PowerShell 只用空格拼接、不加引号：
    # 游戏/仓库/输出目录路径含空格会把 -logFile / -etgm-issue19-out 拆碎（prometheus-19 void 根因）。
    param([string[]]$Arguments)
    $parts = foreach ($argument in $Arguments) {
        if ($null -eq $argument) { continue }
        if ($argument -match '\s') { '"' + $argument + '"' } else { $argument }
    }
    return ($parts -join ' ')
}

function Get-TreeSnapshot {
    param([string]$Root)
    $entries = [Collections.Generic.List[object]]::new()
    if (-not (Test-Path -LiteralPath $Root)) { return @() }
    foreach ($file in Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Sort-Object FullName) {
        $entries.Add([ordered]@{
            relative = [IO.Path]::GetRelativePath($Root, $file.FullName)
            sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
            length = [long]$file.Length
        })
    }
    return @($entries.ToArray())
}
function Compare-Snapshot {
    param($Before, $After, [string]$Label)
    $failures = [Collections.Generic.List[string]]::new()
    $left = @{}
    foreach ($entry in @($Before)) { $left[$entry.relative] = $entry }
    $right = @{}
    foreach ($entry in @($After)) { $right[$entry.relative] = $entry }
    foreach ($key in $left.Keys) {
        if (-not $right.ContainsKey($key)) { $failures.Add($Label + ' missing:' + $key) }
        elseif ($right[$key].sha256 -ne $left[$key].sha256) { $failures.Add($Label + ' changed:' + $key) }
    }
    foreach ($key in $right.Keys) {
        if (-not $left.ContainsKey($key)) { $failures.Add($Label + ' extra:' + $key) }
    }
    return @($failures.ToArray())
}
function Stop-OwnedProcess {
    param($Process, [datetime]$ExpectedStart, [string]$ExpectedPath)
    if ($null -eq $Process) { return '' }
    try {
        $Process.Refresh()
        if ($Process.HasExited) { return '' }
        $live = Get-Process -Id $Process.Id -ErrorAction SilentlyContinue
        if ($null -eq $live) { return '' }
        $startDelta = [Math]::Abs(($live.StartTime.ToUniversalTime() - $ExpectedStart.ToUniversalTime()).TotalSeconds)
        if ($startDelta -gt 10) { return ('OWNERSHIP_MISMATCH_START pid=' + $live.Id + ' delta=' + $startDelta) }
        if ($live.Path -ne $ExpectedPath) { return ('OWNERSHIP_MISMATCH_PATH pid=' + $live.Id + ' path=' + $live.Path) }
        Stop-Process -Id $live.Id -Force
        $null = $Process.WaitForExit(15000)
        return ''
    } catch {
        return ('STOP_PROCESS_FAILED: ' + $_.Exception.Message)
    }
}

$product = Resolve-FullPath $ProductPath $cwd
$game = Resolve-FullPath $GameRoot $cwd
if (-not (Test-Path -LiteralPath $product)) { throw ('PRODUCT_MISSING: ' + $product) }
$gameExe = Join-Path $game 'EtG.exe'
if (-not (Test-Path -LiteralPath $gameExe)) { throw ('GAME_EXE_MISSING: ' + $gameExe) }
if (-not $Out) { $Out = Join-Path $repo ('build\native19-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$outDir = Resolve-FullPath $Out $cwd
if (Test-Path -LiteralPath $outDir) { throw ('OUTPUT_EXISTS: 输出目录必须全新: ' + $outDir) }
$launch = -not $CompileOnly
if ($launch) {
    if (-not $UserAuthorizedLive) {
        # fail closed through the shared rules: throws NATIVE_STORAGE_ISOLATION_UNVERIFIED
        Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $false -SaveProtectionWaived $false
    }
    Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $true -SaveProtectionWaived $true
} else {
    Assert-ProbeLaunchMode -LaunchRequested $false -UserAuthorizedLive $false -SaveProtectionWaived $false
}
$null = New-Item -ItemType Directory -Path $outDir
$startedUtc = [DateTime]::UtcNow

$pluginsDir = Join-Path $game 'BepInEx\plugins'
$configPath = Join-Path $game 'BepInEx\config\com.local.etg.multiplayer.cfg'
$saveRoot = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$managed = Join-Path $game 'EtG_Data\Managed'
$fixtureSource = Join-Path $PSScriptRoot 'Issue19NativeScenario.cs'
$fixtureDll = Join-Path $outDir 'Issue19NativeScenario.dll'
$fixtureInstalled = Join-Path $pluginsDir 'EtgIssue19Native.dll'
$productInstalled = Join-Path $pluginsDir 'EtgMultiplayerMod.dll'
$productHash = Get-Sha256 $product
$fixtureHash = ''
$backupDir = Join-Path $outDir 'backup'
$launchAttempted = $false
$gameProcess = $null
$exitCode = $null
$timedOut = $false
$fixtureResult = $null
$environmentAudit = $null
$errorText = ''
$auditFailures = [Collections.Generic.List[string]]::new()
$restoreBlocked = $false
$cases = [Collections.Generic.List[object]]::new()
$screenshots = [Collections.Generic.List[string]]::new()
$boundaries = [Collections.Generic.List[string]]::new()
$boundaries.Add('R1 was cancelled: no UI/pause/level flow, no physical keyboard/mouse/gamepad injection; the fixture only reflects ID prefix/session tag.')
$boundaries.Add('H/C role prefixes and real session tag rotation are not covered; real upload/fetch/recall remains BLOCKED by missing credentials (task-2 section 5).')
$beforePlugins = @()
$beforeConfigHash = ''
$beforeConfigExisted = $false
$beforeSave = @()
$expectedPluginNames = @()
$launchedWithOnlyFixture = $false
$ownedStart = $null
$ownedPid = 0
$mutex = $null
$mutexAcquired = $false

function Add-ResultCase {
    param([string]$Id, [bool]$Pass, [string]$Detail)
    $cases.Add([ordered]@{ id = $Id; status = $(if ($Pass) { 'PASS' } else { 'FAIL' }); detail = $Detail })
    Write-Output (('CASE ' + $Id + ' ') + $(if ($Pass) { 'PASS' } else { 'FAIL' }))
}

try {
    if (-not (Test-Path -LiteralPath $fixtureSource)) { throw ('FIXTURE_SOURCE_MISSING: ' + $fixtureSource) }
    $references = @(
        (Join-Path $managed 'mscorlib.dll'), (Join-Path $managed 'System.dll'),
        (Join-Path $managed 'System.Core.dll'), (Join-Path $managed 'Assembly-CSharp.dll'),
        (Join-Path $managed 'Assembly-CSharp-firstpass.dll'), (Join-Path $managed 'PlayMaker.dll'),
        (Join-Path $managed 'UnityEngine.dll'), (Join-Path $managed 'UnityEngine.CoreModule.dll'),
        (Join-Path $managed 'UnityEngine.PhysicsModule.dll'), (Join-Path $managed 'UnityEngine.Physics2DModule.dll'),
        (Join-Path $managed 'UnityEngine.ScreenCaptureModule.dll'),
        (Join-Path $game 'BepInEx\core\BepInEx.dll'), (Join-Path $game 'BepInEx\core\0Harmony.dll'),
        $product
    )
    $compileArgs = @('-nologo', '-noconfig', '-nostdlib+', '-codepage:65001', '-langversion:5',
        '-target:library', "-out:$fixtureDll", $fixtureSource)
    $compileArgs += @($references | ForEach-Object { '-r:' + $_ })
    $compileLog = @(& $csc @compileArgs 2>&1)
    $compileLog | Set-Content -LiteralPath (Join-Path $outDir 'fixture-compile.log') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw ('FIXTURE_COMPILE_FAILED: ' + ($compileLog -join ' ')) }
    $fixtureHash = Get-Sha256 $fixtureDll
    Write-Output ('FIXTURE-COMPILED ' + $fixtureDll + ' sha256=' + $fixtureHash)
} catch {
    $errorText = $_.Exception.Message
    Write-Output ('NATIVE-ERROR ' + $errorText)
}

if ($errorText) {
    Write-JsonFile (Join-Path $outDir 'native-result.json') ([ordered]@{
        schema = 1; caseSet = 'I19-NATIVE'; status = 'FAIL'
        started = $startedUtc.ToString('o'); completed = [DateTime]::UtcNow.ToString('o')
        error = $errorText; productPath = $product; productSha256 = $productHash
        cases = @(); screenshots = @(); boundaries = @($boundaries.ToArray())
    })
    Write-Output ('RESULT FAIL ' + (Join-Path $outDir 'native-result.json'))
    exit 1
}

if ($CompileOnly) {
    Write-JsonFile (Join-Path $outDir 'compile-ok.json') ([ordered]@{
        schema = 1; status = 'COMPILED_ONLY'; fixtureSource = $fixtureSource
        fixtureSourceSha256 = (Get-Sha256 $fixtureSource); fixturePath = $fixtureDll
        fixtureSha256 = $fixtureHash; productPath = $product; productSha256 = $productHash
        gameRoot = $game; compiled = (Get-Date).ToString('o')
    })
    Write-Output 'COMPILE-ONLY OK NOT-DEPLOYED'
    exit 0
}

$mutex = New-Object System.Threading.Mutex($false, 'Global\EtgmIssue19NativeRun')
try { $mutexAcquired = $mutex.WaitOne(0) } catch { $mutexAcquired = $false }
if (-not $mutexAcquired) { throw 'ANOTHER_ISSUE19_NATIVE_RUN_IN_PROGRESS' }

try {
    # ------------------------------------------------------------ 前置身份
    $identityDir = Split-Path -Parent $product
    $identityPath = Join-Path $identityDir 'identity.json'
    if (-not (Test-Path -LiteralPath $identityPath)) {
        throw ('IDENTITY_MISSING: 冻结身份 identity.json 不在 ProductPath 目录: ' + $identityPath)
    }
    $frozenIdentity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
    if ($frozenIdentity.dllSha256 -ne $productHash) {
        throw ('IDENTITY_MISMATCH: identity.json dllSha256=' + $frozenIdentity.dllSha256 + ' actual=' + $productHash)
    }
    Write-Output ('IDENTITY-OK ' + $frozenIdentity.sourceCommit)
    $foreign = @(Get-Process -Name EtG -ErrorAction SilentlyContinue)
    if ($foreign.Count -gt 0) {
        throw ('GAME_ALREADY_RUNNING: 先关闭现有 EtG 进程: ' + (($foreign | ForEach-Object { $_.Id }) -join ','))
    }

    Write-JsonFile (Join-Path $outDir 'identity.json') ([ordered]@{
        schema = 1; runId = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff'); issue = 19
        productPath = $product; productSha256 = $productHash
        fixtureSource = $fixtureSource; fixtureSourceSha256 = (Get-Sha256 $fixtureSource)
        fixturePath = $fixtureDll; fixtureSha256 = $fixtureHash
        gameRoot = $game; gameExe = $gameExe; gameExeSha256 = (Get-Sha256 $gameExe)
        compiler = $csc; compilerSha256 = (Get-Sha256 $csc)
        started = $startedUtc.ToString('o')
    })
    Write-JsonFile (Join-Path $outDir 'authorization.json') ([ordered]@{
        schema = 1; source = 'docs/current/NATIVE_TEST_AUTHORIZATION.md'
        nativeStorageIsolationVerified = $false; saveProtectionWaived = $true
        userAuthorizedLive = $true
        scope = 'one solo native instance; frozen #19 candidate + I19 fixture; formal plugin/config/save backed up and restored'
    })

    # ------------------------------------------------------------ 环境快照
    $beforePlugins = @(Get-ChildItem -LiteralPath $pluginsDir -Filter '*.dll' -File |
        ForEach-Object { [ordered]@{ name = $_.Name; sha256 = (Get-Sha256 $_.FullName); length = [long]$_.Length } })
    $expectedPluginNames = @($beforePlugins | ForEach-Object { $_.name })
    $originalProductEntry = $beforePlugins | Where-Object { $_.name -eq 'EtgMultiplayerMod.dll' } | Select-Object -First 1
    if ($null -eq $originalProductEntry) {
        throw 'FORMAL_PRODUCT_MISSING: BepInEx\plugins 下没有已安装的 EtgMultiplayerMod.dll，无法备份还原'
    }
    $beforeConfigExisted = Test-Path -LiteralPath $configPath
    if ($beforeConfigExisted) { $beforeConfigHash = Get-Sha256 $configPath }
    $beforeSave = Get-TreeSnapshot $saveRoot
    $null = New-Item -ItemType Directory -Path (Join-Path $backupDir 'plugins')
    foreach ($entry in $beforePlugins) {
        Copy-Item -LiteralPath (Join-Path $pluginsDir $entry.name) -Destination (Join-Path $backupDir ('plugins\' + $entry.name)) -Force
    }
    if ($beforeConfigExisted) { Copy-Item -LiteralPath $configPath -Destination (Join-Path $backupDir 'config.cfg') -Force }
    if (Test-Path -LiteralPath $saveRoot) {
        $null = New-Item -ItemType Directory -Path (Join-Path $backupDir 'save')
        Copy-Item -Path (Join-Path $saveRoot '*') -Destination (Join-Path $backupDir 'save') -Recurse -Force
    }
    Write-JsonFile (Join-Path $outDir 'environment-before.json') ([ordered]@{
        schema = 1; plugins = @($beforePlugins); configExists = $beforeConfigExisted
        configSha256 = $beforeConfigHash; save = @($beforeSave)
    })

    # ------------------------------------------------------------ 部署（只留本 mod + fixture）
    foreach ($entry in $beforePlugins) {
        if ($entry.name -eq 'EtgMultiplayerMod.dll') { continue }
        Remove-Item -LiteralPath (Join-Path $pluginsDir $entry.name) -Force
    }
    Copy-Item -LiteralPath $product -Destination $productInstalled -Force
    Copy-Item -LiteralPath $fixtureDll -Destination $fixtureInstalled -Force
    $deployedPlugins = @(Get-ChildItem -LiteralPath $pluginsDir -Filter '*.dll' -File | ForEach-Object { $_.Name } | Sort-Object)
    $launchedWithOnlyFixture = ($deployedPlugins.Count -eq 2 -and $deployedPlugins[0] -eq 'EtgIssue19Native.dll' -and $deployedPlugins[1] -eq 'EtgMultiplayerMod.dll')
    $newline = [Environment]::NewLine
    $configText = '[Diagnostic]' + $newline + $newline + 'AppSecret =' + $newline
    [IO.File]::WriteAllText($configPath, $configText, (New-Object Text.UTF8Encoding($false)))
    Write-Output ('DEPLOYED plugins=' + ($deployedPlugins -join ',') + ' onlyFixture=' + $launchedWithOnlyFixture)

    # ------------------------------------------------------------ 启动
    $logPath = Join-Path $outDir 'player.log'
    $arguments = @('-windowed', '-screen-width', '1280', '-screen-height', '720', '-screen-fullscreen', '0',
        '-etgm-issue19-out', $outDir, '-logFile', $logPath)
    $argumentLine = Format-ArgumentLine $arguments
    $launchAttempted = $true
    $gameProcess = Start-Process -FilePath $gameExe -WorkingDirectory $game -ArgumentList $argumentLine -PassThru
    $ownedPid = $gameProcess.Id
    $ownedStart = $gameProcess.StartTime
    Write-JsonFile (Join-Path $outDir 'launch.json') ([ordered]@{
        schema = 1; pid = $ownedPid; started = $ownedStart.ToString('o'); executable = $gameExe
        arguments = @($arguments); argumentLine = $argumentLine; productSha256 = $productHash; fixtureSha256 = $fixtureHash
    })
    Write-Output ('LAUNCHED pid=' + $ownedPid)

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ($true) {
        $gameProcess.Refresh()
        if ($gameProcess.HasExited) { break }
        if ((Get-Date) -gt $deadline) { $timedOut = $true; break }
        Start-Sleep -Milliseconds 500
    }
    if ($timedOut) {
        $stopError = Stop-OwnedProcess -Process $gameProcess -ExpectedStart $ownedStart -ExpectedPath $gameExe
        if ($stopError) { $auditFailures.Add($stopError) }
    } else {
        $exitCode = $gameProcess.ExitCode
    }
    $fixtureResultPath = Join-Path $outDir 'native-fixture-result.json'
    if (-not (Test-Path -LiteralPath $fixtureResultPath)) {
        throw ('FIXTURE_RESULT_MISSING: ' + $fixtureResultPath + ' timedOut=' + $timedOut + ' exit=' + $exitCode)
    }
    $fixtureResult = Get-Content -LiteralPath $fixtureResultPath -Raw | ConvertFrom-Json
    Write-Output ('FIXTURE-RESULT runId=' + $fixtureResult.runId + ' fatal=' + $fixtureResult.fatalError)
    foreach ($name in @($fixtureResult.screenshots)) { $screenshots.Add($name) }
    foreach ($item in @($fixtureResult.boundaries)) { $boundaries.Add($item) }
    $fixtureCases = @{}
    foreach ($item in @($fixtureResult.cases)) { $fixtureCases[$item.id] = $item }
    $expectedCases = @('I19-ID-PREFIX-NATIVE')
    foreach ($caseId in $expectedCases) {
        $found = $fixtureCases[$caseId]
        if ($null -eq $found) { Add-ResultCase $caseId $false 'fixture did not report this case' }
        else { Add-ResultCase $caseId ($found.status -eq 'PASS') $found.detail }
    }
    $facts = $fixtureResult.facts
}
catch {
    $errorText = $_.Exception.Message
    Write-Output ('NATIVE-ERROR ' + $errorText)
}
finally {
    # ------------------------------------------------------------ 还原（无条件）
    if ($launchAttempted) {
        if ($null -ne $gameProcess) {
            $stopError = Stop-OwnedProcess -Process $gameProcess -ExpectedStart $ownedStart -ExpectedPath $gameExe
            if ($stopError) { $auditFailures.Add($stopError) }
        }
        Start-Sleep -Milliseconds 500
        $unowned = @(Get-Process -Name EtG -ErrorAction SilentlyContinue)
        if ($unowned.Count -gt 0) {
            $auditFailures.Add('UNOWNED_ETG_PROCESS: ' + (($unowned | ForEach-Object { $_.Id }) -join ','))
        }

        # 插件层
        if (Test-Path -LiteralPath $fixtureInstalled) { Remove-Item -LiteralPath $fixtureInstalled -Force }
        $backupPlugins = Join-Path $backupDir 'plugins'
        if (Test-Path -LiteralPath $backupPlugins) {
            foreach ($entry in $beforePlugins) {
                $source = Join-Path $backupPlugins $entry.name
                $target = Join-Path $pluginsDir $entry.name
                if (Test-Path -LiteralPath $source) {
                    if (-not (Test-Path -LiteralPath $target) -or (Get-Sha256 $target) -ne $entry.sha256) {
                        Copy-Item -LiteralPath $source -Destination $target -Force
                    }
                }
            }
        }
        $afterPlugins = @(Get-ChildItem -LiteralPath $pluginsDir -Filter '*.dll' -File |
            ForEach-Object { [ordered]@{ name = $_.Name; sha256 = (Get-Sha256 $_.FullName) } })
        $pluginDiffs = @()
        foreach ($entry in $beforePlugins) {
            $match = $afterPlugins | Where-Object { $_.name -eq $entry.name } | Select-Object -First 1
            if ($null -eq $match -or $match.sha256 -ne $entry.sha256) { $pluginDiffs += $entry.name }
        }
        foreach ($entry in $afterPlugins) {
            if ($expectedPluginNames -notcontains $entry.name) { $pluginDiffs += ('extra:' + $entry.name) }
        }
        if ($pluginDiffs.Count -gt 0) { $auditFailures.Add('PLUGIN_RESTORE_DIFF: ' + ($pluginDiffs -join ',')) }

        # 配置层
        $configBackup = Join-Path $backupDir 'config.cfg'
        if ($beforeConfigExisted) {
            if (Test-Path -LiteralPath $configBackup) {
                Copy-Item -LiteralPath $configBackup -Destination $configPath -Force
                if ((Get-Sha256 $configPath) -ne $beforeConfigHash) { $auditFailures.Add('CONFIG_RESTORE_DIFF') }
            } else { $auditFailures.Add('CONFIG_BACKUP_MISSING') }
        } elseif (Test-Path -LiteralPath $configPath) {
            Remove-Item -LiteralPath $configPath -Force
        }

        # 存档层
        if (Test-Path -LiteralPath $saveRoot) {
            foreach ($file in Get-ChildItem -LiteralPath $saveRoot -Recurse -File -Force) {
                Remove-Item -LiteralPath $file.FullName -Force
            }
        }
        $saveBackup = Join-Path $backupDir 'save'
        if (Test-Path -LiteralPath $saveBackup) {
            Copy-Item -Path (Join-Path $saveBackup '*') -Destination $saveRoot -Recurse -Force
        }
        $afterSave = Get-TreeSnapshot $saveRoot
        $saveDiffs = Compare-Snapshot -Before $beforeSave -After $afterSave -Label 'save'
        foreach ($item in $saveDiffs) { $auditFailures.Add($item) }

        $audit = [ordered]@{
            schema = 1
            status = $(if ($auditFailures.Count -eq 0) { 'RESTORED' } else { 'BLOCKED' })
            plugins = [ordered]@{ expected = @($beforePlugins); actual = @($afterPlugins) }
            config = [ordered]@{ existed = $beforeConfigExisted; sha256 = $beforeConfigHash }
            save = [ordered]@{ files = $afterSave.Count; differences = @($saveDiffs) }
            process = [ordered]@{ pid = $ownedPid; exitCode = $exitCode; timedOut = $timedOut }
            failures = @($auditFailures.ToArray())
            restored = ($auditFailures.Count -eq 0)
            completed = (Get-Date).ToString('o')
        }
        Write-JsonFile (Join-Path $outDir 'environment-audit.json') $audit
        Write-Output ('ENV-AUDIT ' + $audit.status)
        if (-not $audit.restored) { $restoreBlocked = $true }
    }

    # ------------------------------------------------------------ 环境审计（runner 自身安全要求，非票面用例）
    if ($launchAttempted -and -not $restoreBlocked) {
        $envChecks = [Collections.Generic.List[string]]::new()
        if (-not $launchedWithOnlyFixture) { $envChecks.Add('plugins-at-launch != {product+fixture}') }
        if ($null -eq $exitCode) { $envChecks.Add('game exit code unknown') }
        elseif ($exitCode -ne 0) { $envChecks.Add('game exit code ' + $exitCode) }
        if ($timedOut) { $envChecks.Add('timed out') }
        if (Test-Path -LiteralPath $fixtureInstalled) { $envChecks.Add('fixture dll not removed') }
        $environmentAudit = [ordered]@{
            schema = 1
            status = $(if ($envChecks.Count -eq 0) { 'RESTORED' } else { 'BLOCKED' })
            checks = @($envChecks.ToArray())
            restored = ($envChecks.Count -eq 0)
            exitCode = $exitCode
            timedOut = $timedOut
            pluginsAtLaunch = @($deployedPlugins)
            note = 'runner safety check only; I19-NATIVE-ENV demoted per task-2 revision R13/R14'
        }
    } elseif ($launchAttempted) {
        $environmentAudit = [ordered]@{ schema = 1; status = 'BLOCKED'; restored = $false
            checks = @($auditFailures.ToArray()); error = $errorText }
    } else {
        $environmentAudit = [ordered]@{ schema = 1; status = 'NOT_LAUNCHED'; restored = $false; error = $errorText }
    }
    if ($null -ne $mutex -and $mutexAcquired) {
        try { $mutex.ReleaseMutex() } catch { }
    }
    if ($null -ne $gameProcess) { try { $gameProcess.Dispose() } catch { } }
}

# ---------------------------------------------------------------- 最终结果
$status = 'FAIL'
$environmentOk = ($null -ne $environmentAudit) -and ($environmentAudit.status -eq 'RESTORED')
if ($cases.Count -gt 0 -and (@($cases | Where-Object { $_.status -ne 'PASS' }).Count -eq 0) -and -not $restoreBlocked -and $environmentOk) { $status = 'PASS' }
$result = [ordered]@{
    schema = 1
    caseSet = 'I19-NATIVE'
    status = $status
    runId = $(if ($null -ne $fixtureResult) { $fixtureResult.runId } else { '' })
    started = $startedUtc.ToString('o')
    completed = [DateTime]::UtcNow.ToString('o')
    productPath = $product
    productSha256 = $productHash
    fixtureSha256 = $fixtureHash
    gameRoot = $game
    exitCode = $exitCode
    timedOut = $timedOut
    error = $errorText
    environment = $environmentAudit
    cases = @($cases.ToArray())
    screenshots = @($screenshots.ToArray())
    boundaries = @($boundaries.ToArray())
}
Write-JsonFile (Join-Path $outDir 'native-result.json') $result

if ($launchAttempted -and -not $restoreBlocked -and (Test-Path -LiteralPath $backupDir)) {
    $backupBytes = [long](Get-ChildItem -LiteralPath $backupDir -Recurse -File -Force | Measure-Object Length -Sum).Sum
    Remove-Item -LiteralPath $backupDir -Recurse -Force
    Write-Output ('CLEANUP backup removed bytes=' + $backupBytes)
}
Write-Output ('RESULT ' + $status + ' ' + (Join-Path $outDir 'native-result.json'))
if ($status -ne 'PASS') { exit 1 }
exit 0
