#requires -Version 7.0
# #94 [Boss表现] 资源丰富的鼠王 Resourceful Rat（一阶段）：对白 / 钻地 / 机甲房衔接 —— 原生 wrapper。
#
# 一个 GO = 一次 wrapper 调用 = 一次 runner 运行（A=authority、B=client 两端，同一 argv、同一
# fixture arena、同一 Motion 观察窗）。收据布局固定为 canonical direct <run>/<role>：
#   <out>/<role>/projectile-instance.json
#   <out>/<role>/receipts/cycle-1/<case>.json
# runner 与 analyzer 都按 direct 解析（analyzer 的 resolve_role_dir 仅对 legacy native/<role> 兜底）。
# 本文件只做四件事：绑定身份（候选 DLL/实例记录/driver/analyzer SHA + argv）、静态守卫（原生入口、
# 血量口径、布局 direct）、调用既有 runner（compile-only 不带三旗/-LaunchGame）、调用
# tests/analyze_rat_receipts.py 离线复算。
# 三旗（LaunchGame/UserAuthorizedLive/SaveProtectionWaived）在产品窗逐字发给 runner；豁免 != 隔离成立，
# runner 自己写 live-authorization.json（nativeIsolationVerified=false, saveProtectionWaived=true），
# 本 wrapper 原样保留该两个字段。不改产品、不改夹具、不关票；跑游戏只有 prometheus。
#
# 失败分类（不静默重跑、不刷样本）：
#   INVALID(*)=夹具/收据/入口/共享登记本身不成立；FAIL_NATIVE=收据成立但判据不成立。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth/InstanceRestoreFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [string]$Cases = 'dialogue,burrow',
    [ValidateRange(30,240)][int]$Seconds = 180,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Motion',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 900,
    [ValidateRange(120,1800)][int]$BudgetSeconds = 1200,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'INVALID(shell:needs=pwsh7)' }
$issue = 94
$instance = 'boss-presentation-rat'
$testId = 'boss-presentation/rat-phase-one'
$project = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($PSScriptRoot))
$recordPath = Join-Path $PSScriptRoot 'projectile-instances\boss-presentation-rat.json'
$driverCasePath = Join-Path $PSScriptRoot 'RealPlayBossPresentationRatCase.cs'
$driverChecksPath = Join-Path $PSScriptRoot 'RealPlayBossPresentationRatChecks.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_rat_receipts.py'
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$arenaPath = Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs'
foreach ($pair in @(@('instance record', $recordPath), @('driver-case', $driverCasePath),
        @('driver-checks', $driverChecksPath), @('analyzer', $analyzerPath),
        @('runner', $runnerPath), @('arena plan', $arenaPath))) {
    if (-not (Test-Path -LiteralPath $pair[1] -PathType Leaf)) {
        throw ('INVALID(binding:missing=' + $pair[0] + ')')
    }
}
$recordHash = (Get-FileHash -LiteralPath $recordPath -Algorithm SHA256).Hash
$driverCaseHash = (Get-FileHash -LiteralPath $driverCasePath -Algorithm SHA256).Hash
$driverChecksHash = (Get-FileHash -LiteralPath $driverChecksPath -Algorithm SHA256).Hash
$analyzerHash = (Get-FileHash -LiteralPath $analyzerPath -Algorithm SHA256).Hash
$runnerHash = (Get-FileHash -LiteralPath $runnerPath -Algorithm SHA256).Hash
$wrapperHash = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
# a1 的实例记录仍写着 wrapper='none (runner invoked directly)'；本 lane 补 wrapper 但不改该记录
# （记录不在本 lane 写权限内）。这里只校验 admission/instance/issue/script 的实质字段。
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $instance -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    [string]$record.native_entry.script -notmatch 'RealPlayBossPresentationRatCase\.cs' -or
    [string]$record.native_entry.script -notmatch 'RealPlayBossPresentationRatChecks\.cs') {
    throw 'INVALID(record:admission-mismatch)'
}
$declaredWrapper = [string]$record.native_entry.wrapper
if ([IO.Path]::IsPathRooted($Out)) { $outRoot = [IO.Path]::GetFullPath($Out) }
else { $outRoot = [IO.Path]::GetFullPath((Join-Path $project $Out)) }
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'INVALID(out:outside=build)'
}
if (-not $ValidateOnly -and (Test-Path -LiteralPath $outRoot)) { throw 'INVALID(out:exists)' }
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'INVALID(candidate:missing)' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'INVALID(candidate:basename!=EtgMultiplayerMod.dll)'
}
$productPath = [IO.Path]::GetFullPath($ProductPath)
$productSha = (Get-FileHash -LiteralPath $productPath -Algorithm SHA256).Hash
# Case 选择：本窗只允许这三个 case；逗号分隔、去重、未知即拒绝。
$caseOrder = @('dialogue', 'burrow', 'mech-transition')
$requested = @($Cases -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$unknown = @($requested | Where-Object { $caseOrder -cnotcontains $_ })
if ($requested.Count -eq 0) { throw 'INVALID(cases:empty)' }
if ($unknown.Count -gt 0) { throw ('INVALID(cases:unknown=' + ($unknown -join '|') + ')') }
$caseSet = New-Object System.Collections.Generic.List[string]
foreach ($one in $requested) { if (-not $caseSet.Contains($one)) { $caseSet.Add($one) } }
$caseSetText = $caseSet -join ','
$launch = (-not $CompileOnly) -and (-not $ValidateOnly)

function Assert-PsAst {
    param([string]$path, [string]$label)
    $tokens = $null
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
    if ($null -ne $errors -and $errors.Count -gt 0) {
        throw ('INVALID(' + $label + '-ast:errors=' + $errors.Count + ')')
    }
}

# 布局预演（离线，10 秒内）：runner 写 direct <run>/<role>；analyzer direct 优先、native 仅兜底。
function Assert-LayoutProbe {
    param([string]$cycleOut)
    $expectedSummary = Join-Path (Join-Path $cycleOut 'A') 'projectile-instance.json'
    $expectedCase = Join-Path (Join-Path $cycleOut 'A') ('receipts\cycle-1\' + $caseSet[0] + '.json')
    $legacy = Join-Path (Join-Path (Join-Path $cycleOut 'native') 'A') 'projectile-instance.json'
    $runnerText = [IO.File]::ReadAllText($runnerPath)
    $analyzerText = [IO.File]::ReadAllText($analyzerPath)
    $runnerDirect = [bool]($runnerText -match '\$runtime\s*=\s*Join-Path\s+\$run\s+\$role')
    $analyzerDirect = [bool]($analyzerText -match 'os\.path\.join\(run_dir,\s*role\)')
    $analyzerNative = [bool]($analyzerText -match 'os\.path\.join\(run_dir,\s*"native",\s*role\)')
    $driverOutput = [bool](([IO.File]::ReadAllText($driverChecksPath)) -match 'Path\.Combine\(output,\s*"projectile-instance\.json"\)')
    $probeOutput = [bool](([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProbe.cs'))) -match
        'output\s*=\s*Path\.GetFullPath\(Path\.Combine\(Paths\.BepInExRootPath,\s*"\.\."\)\)')
    $probe = [ordered]@{
        expected = $expectedSummary; expectedCase = $expectedCase; legacy = $legacy
        runnerDirect = $runnerDirect; analyzerDirect = $analyzerDirect; analyzerNativeFallback = $analyzerNative
        driverWritesRoleOutput = $driverOutput; probeOutputIsRoleDir = $probeOutput
    }
    if ((-not $runnerDirect) -or (-not $analyzerDirect) -or (-not $analyzerNative) -or
        (-not $driverOutput) -or (-not $probeOutput)) {
        throw ('INVALID(wrapper:layout-mismatch:' + ($probe | ConvertTo-Json -Compress -Depth 4) + ')')
    }
    return $probe
}

# 共享登记预检：fixture arena 的 admission 表必须已含本实例（否则 probe Awake 直接 exit 86）。
# 这是 #94 的关键点：3edd1e3 只登记了 runner 白名单，漏了 C# admission 表。
function Assert-ArenaAdmission {
    $text = [IO.File]::ReadAllText($arenaPath)
    # 必须同时有 const 与 Admission 行：只有常量、没有表项时 probe 仍会 exit 86。
    $present = $text.Contains('public const string BossPresentationRatInstanceId = "boss-presentation-rat";') -and
        $text.Contains('new Admission(BossPresentationRatInstanceId, Default)')
    if (-not $present) {
        throw ('INVALID(shared:arena-admission-missing=RealPlayProjectileInstanceArena.cs;' +
            'apply build/lane-94-a2/w-shared-94-a2.patch in the W-SHARED window first)')
    }
    return [ordered]@{ file = 'tests/RealPlayProjectileInstanceArena.cs'; admitted = $present; literal = 'boss-presentation-rat' }
}

# 夹具静态守卫：原生入口仍在、UNCOVERED 仍声明、血量口径未被放宽。
function Assert-FixtureGuard {
    $text = [IO.File]::ReadAllText($driverCasePath) + [Environment]::NewLine + [IO.File]::ReadAllText($driverChecksPath)
    $codeLines = foreach ($line in ($text -split "`r?`n")) {
        $cut = $line.IndexOf('//')
        if ($cut -ge 0) { $line.Substring(0, $cut) } else { $line }
    }
    $code = $codeLines -join [Environment]::NewLine
    $required = @(
        'TriggerSequence(', 'health.ApplyDamage(', 'OnTargetPitfallRoom(', 'RequestFixtureHealth()',
        'InstanceRestoreFixtureHealth()', 'ResourcefulRatBossRoomController', 'DungeonPlaceableUtility.InstantiateDungeonPlaceable',
        'UNCOVERED(product-gap:rat-intro-dialogue)', 'UNCOVERED(product-gap:rat-burrow-death-show)',
        'UNCOVERED(product-gap:rat-mech-room-transition)', 'UNCOVERED(cell:rat-dialogue-mouth-animation)',
        'UNCOVERED(fixture:staged-same-room)', 'UNCOVERED(fixture:pitfall-physics)', 'writeReadBack'
    )
    foreach ($needle in $required) {
        if (-not $text.Contains($needle)) { throw ('INVALID(fixture:missing=' + $needle + ')') }
    }
    $forbidden = @('SetHealthMaximum(', 'ForceSetCurrentHealth(', 'IsVulnerable =', 'ETGM_FIXTURE_HEALTH',
        'GlobalSparksDoer', 'SpawnManager.SpawnVFX(', 'OverrideZoomScale =')
    foreach ($needle in $forbidden) {
        if ($code.Contains($needle)) { throw ('INVALID(fixture:forbidden=' + $needle + ')') }
    }
    # 0 是合法 id（EtgMultiplayerEntityIds.cs:12-13）：副本 id 只允许 -1 作 sentinel。
    if ($code -match 'ratClientRat\.id\s*!=\s*0|ratClientMech\.id\s*!=\s*0|id\s*>\s*0') {
        throw 'INVALID(fixture:id0-treated-as-absent)'
    }
    return [ordered]@{ required = $required.Count; forbidden = $forbidden.Count; id0SentinelOk = $true }
}

function Resolve-Python {
    $candidates = @()
    $cmd = Get-Command python -ErrorAction SilentlyContinue
    if ($null -ne $cmd) { $candidates += $cmd.Source }
    $cmd = Get-Command py -ErrorAction SilentlyContinue
    if ($null -ne $cmd) { $candidates += $cmd.Source }
    $candidates += 'C:\Users\17559\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe'
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) { return $candidate }
    }
    return $null
}

function Quote-Arg {
    param([string]$value)
    if ($value -match '[\s"]') { return '"' + ($value -replace '"', '\"') + '"' }
    return $value
}

# runner argv 只有一个构造点：ValidateOnly 发布的 argv 与真正启动的 argv 逐字同源。
function Get-RunnerArgList {
    param([System.Collections.IDictionary]$runnerArgs)
    $list = New-Object System.Collections.Generic.List[string]
    $list.Add('-NoProfile'); $list.Add('-File'); $list.Add((Quote-Arg $runnerPath))
    foreach ($key in $runnerArgs.Keys) {
        $value = $runnerArgs[$key]
        if ($null -eq $value) { continue }
        if ($value -is [bool]) {
            if ($value) { $list.Add(('-' + $key)) }
            continue
        }
        $list.Add(('-' + $key)); $list.Add((Quote-Arg ([string]$value)))
    }
    return ,$list.ToArray()
}

# 调用既有 runner：无 -LaunchGame 时 runner 自己打印 COMPILE-ONLY NOT-LAUNCHED 并返回 0。
function Invoke-Runner {
    param([System.Collections.IDictionary]$runnerArgs, [string]$label, [int]$guardSeconds)
    $list = Get-RunnerArgList $runnerArgs
    $pwsh = Join-Path $PSHOME 'pwsh.exe'
    if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) { $pwsh = (Get-Process -Id $PID).Path }
    $started = Get-Date
    $process = Start-Process -FilePath $pwsh -ArgumentList ($list -join ' ') -PassThru -NoNewWindow
    $nextDiag = $started.AddSeconds(5)
    while (-not $process.HasExited) {
        Start-Sleep -Milliseconds 250
        $elapsed = ((Get-Date) - $started).TotalSeconds
        if ((Get-Date) -ge $nextDiag) {
            Write-Host ('DIAG runner label={0} pid={1} elapsed={2:N1}s' -f $label, $process.Id, $elapsed)
            $nextDiag = (Get-Date).AddSeconds(5)
        }
        if ($elapsed -gt $guardSeconds) {
            try { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue } catch { }
            throw ('INVALID(runner:label={0},elapsed={1:N0}s>guard={2}s)' -f $label, $elapsed, $guardSeconds)
        }
    }
    return [int]$process.ExitCode
}

function Resolve-Receipt {
    param([string]$runDir, [string]$role, [string]$relative)
    $direct = Join-Path (Join-Path $runDir $role) $relative
    $legacy = Join-Path (Join-Path (Join-Path $runDir 'native') $role) $relative
    if (Test-Path -LiteralPath $direct -PathType Leaf) {
        return [pscustomobject]@{ path = $direct; kind = 'direct'; exists = $true }
    }
    if (Test-Path -LiteralPath $legacy -PathType Leaf) {
        return [pscustomobject]@{ path = $legacy; kind = 'native'; exists = $true }
    }
    return [pscustomobject]@{ path = $direct; kind = 'direct'; exists = $false }
}

$result = [ordered]@{
    schema = 1; issue = $issue; testId = $testId; instance = $instance
    wrapper = 'tests/test_boss_presentation_rat_native.ps1'
    driver = @('tests/RealPlayBossPresentationRatCase.cs', 'tests/RealPlayBossPresentationRatChecks.cs')
    analyzer = 'tests/analyze_rat_receipts.py'
    runner = 'tests/run_real_play_probe.ps1'
    productPath = $productPath; productSha256 = $productSha
    instanceRecordSha256 = $recordHash; driverCaseSha256 = $driverCaseHash
    driverChecksSha256 = $driverChecksHash; analyzerSha256 = $analyzerHash
    runnerSha256 = $runnerHash; wrapperSha256 = $wrapperHash
    recordDeclaredWrapper = $declaredWrapper
    cases = @($caseSet); observation = $Observation; seconds = $Seconds
    timeoutSeconds = $TimeoutSeconds; budgetSeconds = $BudgetSeconds
    launchRequested = $launch; compileOnly = [bool]$CompileOnly; validateOnly = [bool]$ValidateOnly
    requiredLaunchArgv = @('-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived')
    authorizationDelegated = $true
    status = 'INCOMPLETE'; classification = $null; runnerExit = $null
    receipts = @(); analyzerRun = $null; liveAuthorization = $null; patch = 'build/lane-94-a2/w-shared-94-a2.patch'
    out = $outRoot
}
$previousSha = $env:ETGM_CANDIDATE_SHA
$previousPath = $env:ETGM_CANDIDATE_PATH
try {
    if ($ValidateOnly) {
        Assert-PsAst -path $PSCommandPath -label 'wrapper'
        Assert-PsAst -path $runnerPath -label 'runner'
        $result.layoutProbe = Assert-LayoutProbe -cycleOut (Join-Path $outRoot 'w1')
        $result.arenaAdmission = Assert-ArenaAdmission
        $result.fixtureGuard = Assert-FixtureGuard
        # 产品窗的逐字 runner argv 预演（三旗齐发）；ValidateOnly 自身不启动任何进程。
        $previewArgs = [ordered]@{
            LaunchGame = $true; UserAuthorizedLive = $true; SaveProtectionWaived = $true
            ProductPath = $productPath
            OutputDirectory = (Join-Path $outRoot ('native-w1-' + $Observation.ToLowerInvariant() + '-<UTC>'))
            ProjectileInstance = $instance; ProjectileInstanceArena = $true
            ProjectileObservation = $Observation; ProjectileSeconds = $Seconds
            CameraView = 'room'; RoleCount = 2; DifferentCharacters = $true
            GraphicsBackend = 'native'; GraphicsThreading = 'default'
            ScreenshotCapture = 'unity'; TimeoutSeconds = $TimeoutSeconds
            ProbeProfile = $Observation; BossPresentationCases = $caseSetText
        }
        $result.runnerArgvPreview = @('pwsh') + (Get-RunnerArgList $previewArgs)
        $python = Resolve-Python
        if ($null -eq $python) { throw 'INVALID(python:missing)' }
        $selfText = & $python $analyzerPath --self-test 2>&1
        $selfExit = $LASTEXITCODE
        $offText = & $python $analyzerPath --offline 2>&1
        $offExit = $LASTEXITCODE
        $result.analyzerSelfTest = [ordered]@{ exit = $selfExit; output = @($selfText) }
        $result.analyzerOffline = [ordered]@{ exit = $offExit; output = @($offText) }
        if ($selfExit -ne 0) { throw ('INVALID(analyzer-selftest:exit=' + $selfExit + ')') }
        if ($offExit -ne 0) { throw ('INVALID(analyzer-offline:exit=' + $offExit + ')') }
        $result.status = 'VALIDATION_OK'
        $result.classification = 'offline-only'
    }
    elseif ($CompileOnly) {
        Assert-PsAst -path $PSCommandPath -label 'wrapper'
        $result.fixtureGuard = Assert-FixtureGuard
        $compileArgs = [ordered]@{
            ProductPath = $productPath; OutputDirectory = $outRoot
            ProjectileInstance = $instance; ProjectileInstanceArena = $true
            ProjectileObservation = $Observation; ProjectileSeconds = $Seconds
            CameraView = 'room'; RoleCount = 2; DifferentCharacters = $true
            GraphicsBackend = 'native'; GraphicsThreading = 'default'
            ScreenshotCapture = 'unity'; TimeoutSeconds = $TimeoutSeconds
            ProbeProfile = $Observation; BossPresentationCases = $caseSetText
        }
        $result.runnerArgv = @('pwsh') + (Get-RunnerArgList $compileArgs)
        $result.runnerExit = Invoke-Runner -runnerArgs $compileArgs -label 'compile' -guardSeconds $BudgetSeconds
        if ($result.runnerExit -isnot [int]) {
            throw ('INVALID(wrapper:runner-exit-type=compile:' + $result.runnerExit.GetType().Name + ')')
        }
        $compiled = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $compiled; exists = (Test-Path -LiteralPath $compiled -PathType Leaf) }
        if ($result.runnerExit -eq 0 -and $result.compile.exists) {
            $result.status = 'COMPILE_OK'; $result.classification = 'offline-only'
        }
        else {
            $result.status = ('INVALID(compile:runner-exit=' + $result.runnerExit + ',dll=' + $result.compile.exists + ')')
            $result.classification = $result.status
        }
    }
    else {
        # 产品窗：三旗逐字交给 runner；wrapper 自己不自称隔离成立。
        $result.arenaAdmission = Assert-ArenaAdmission
        $result.fixtureGuard = Assert-FixtureGuard
        $env:ETGM_CANDIDATE_SHA = $productSha
        $env:ETGM_CANDIDATE_PATH = $productPath
        $python = Resolve-Python
        if ($null -eq $python) { throw 'INVALID(python:missing)' }
        $runArgs = [ordered]@{
            LaunchGame = $true; UserAuthorizedLive = $true; SaveProtectionWaived = $true
            ProductPath = $productPath; OutputDirectory = $outRoot
            ProjectileInstance = $instance; ProjectileInstanceArena = $true
            ProjectileObservation = $Observation; ProjectileSeconds = $Seconds
            CameraView = 'room'; RoleCount = 2; DifferentCharacters = $true
            GraphicsBackend = 'native'; GraphicsThreading = 'default'
            ScreenshotCapture = 'unity'; TimeoutSeconds = $TimeoutSeconds
            ProbeProfile = $Observation; BossPresentationCases = $caseSetText
        }
        $result.runnerArgv = @('pwsh') + (Get-RunnerArgList $runArgs)
        $result.runnerExit = Invoke-Runner -runnerArgs $runArgs -label 'native-w1' -guardSeconds ($TimeoutSeconds + 120)
        if ($result.runnerExit -isnot [int]) {
            throw ('INVALID(wrapper:runner-exit-type=native:' + $result.runnerExit.GetType().Name + ')')
        }
        $authPath = Join-Path $outRoot 'live-authorization.json'
        if (Test-Path -LiteralPath $authPath -PathType Leaf) {
            $auth = Get-Content -LiteralPath $authPath -Raw | ConvertFrom-Json
            # 原样保留两个字段：豁免 != 隔离成立。
            $result.liveAuthorization = [ordered]@{
                path = $authPath
                nativeIsolationVerified = $auth.nativeIsolationVerified
                saveProtectionWaived = $auth.saveProtectionWaived
            }
        }
        $missing = @()
        $fallbacks = @()
        $receiptRows = @()
        foreach ($role in @('A', 'B')) {
            $summary = Resolve-Receipt -runDir $outRoot -role $role -relative 'projectile-instance.json'
            $row = [ordered]@{ role = $role; layout = $summary.kind; summary = $summary.path; summaryExists = $summary.exists; cases = @() }
            if (-not $summary.exists) { $missing += ($role + '/projectile-instance.json') }
            foreach ($name in $caseSet) {
                $caseReceipt = Resolve-Receipt -runDir $outRoot -role $role -relative ('receipts\cycle-1\' + $name + '.json')
                if ($caseReceipt.kind -eq 'native') { $fallbacks += ($role + '/' + $name) }
                if (-not $caseReceipt.exists) { $missing += ($role + '/receipts/cycle-1/' + $name + '.json') }
                $row.cases += [ordered]@{ case = $name; layout = $caseReceipt.kind; path = $caseReceipt.path; exists = $caseReceipt.exists }
            }
            $receiptRows += $row
        }
        $result.receipts = $receiptRows
        if ($fallbacks.Count -gt 0) { $result.nativeFallback = @($fallbacks) }
        if ($result.runnerExit -ne 0) {
            $result.status = ('INVALID(runner-exit:' + $result.runnerExit + ')')
            $result.classification = $result.status
        }
        elseif ($missing.Count -gt 0) {
            $result.status = 'INVALID(missing-receipt)'
            $result.classification = 'INVALID(missing-receipt)'
            $result.missing = $missing
        }
        else {
            $analysisJson = Join-Path $outRoot 'rat-analysis.json'
            $analysisText = Join-Path $outRoot 'rat-analysis.txt'
            $analysisLines = & $python $analyzerPath --run $outRoot --json $analysisJson --expect-observation $Observation 2>&1
            $analyzerExit = $LASTEXITCODE
            $analysisLines -join [Environment]::NewLine | Set-Content -LiteralPath $analysisText -Encoding utf8NoBOM
            $result.analyzerRun = [ordered]@{ exit = $analyzerExit; json = $analysisJson; stdout = $analysisText }
            $result.analyzerExit = [int]$analyzerExit
            if ($analyzerExit -eq 0) {
                $result.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'; $result.classification = $null
            }
            elseif ($analyzerExit -eq 1) {
                $result.status = 'FAIL_NATIVE'; $result.classification = 'FAIL_NATIVE'
            }
            else {
                $result.status = ('INVALID(analyzer-exit:' + $analyzerExit + ')')
                $result.classification = $result.status
            }
        }
    }
}
catch {
    $message = $_.Exception.Message
    $result.error = $message
    if ($message -match '^INVALID\(') { $result.status = $message; $result.classification = 'INVALID' }
    else { $result.status = 'INVALID(wrapper-exception)'; $result.classification = 'INVALID' }
}
finally {
    $env:ETGM_CANDIDATE_SHA = $previousSha
    $env:ETGM_CANDIDATE_PATH = $previousPath
    if ("$($result.status)" -match 'DIAG') { throw 'INVALID(wrapper:runner-exit-contaminated-in-status)' }
    if ($ValidateOnly) {
        $jsonOut = Join-Path ([IO.Path]::GetTempPath()) ('rat-validate-' + [guid]::NewGuid().ToString('N') + '.json')
    }
    else {
        $jsonOut = Join-Path $outRoot 'wrapper-result.json'
    }
    try {
        $parent = Split-Path $jsonOut -Parent
        if (-not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent -Force }
        $result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $jsonOut -Encoding utf8
        if ($ValidateOnly) { Write-Output ('VALIDATE_RESULT ' + $jsonOut) }
    }
    catch { Write-Warning ('Could not write wrapper-result.json: ' + $_.Exception.Message) }
}
if ($result.status -eq 'VALIDATION_OK' -or $result.status -eq 'COMPILE_OK') { exit 0 }
if ($result.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
if ($result.status -eq 'FAIL_NATIVE') { exit 1 }
exit 2
