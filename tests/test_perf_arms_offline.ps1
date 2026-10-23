param(
    [string]$Out = ''
)
# tests/test_perf_arms_offline.ps1
# #308 产品侧离线门（不启动游戏/native）：编译 src/EtgMultiplayerPerfArms.cs + tests/PerfArmsTests.cs，
# 用 11 组 env 配置分别启动 e2e 用例（ArmAt 边界 / env 解析 / Candidate·ActiveArm 真值表 /
# Count=1 恒 0 / Tick·Current·Ticks·Ready 集成），输出 offline-receipt.json。
# 输出目录默认 build/lane-308/perf-arms-offline-<时间戳>，已存在则拒绝覆盖；本脚本不删除任何文件。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $project ('build/lane-308/perf-arms-offline-' + $stamp) }
if (Test-Path -LiteralPath $run) { throw "Refusing to overwrite offline evidence: $run" }
$null = New-Item -ItemType Directory -Path $run -Force
$work = Join-Path $run 'work'
$null = New-Item -ItemType Directory -Path $work -Force
$invariant = [Globalization.CultureInfo]::InvariantCulture
$checks = 0
$receipt = [ordered]@{
    schema = 1
    kind = 'perf-arms-offline'
    generatedAt = (Get-Date).ToString('o')
    run = $run
    status = 'INCOMPLETE'
    nativeExecution = $false
    gameProcesses = $false
    productAcceptance = $false
    boundary = 'Offline compile + pure-function/env cases only: no Unity, no game process, no product DLL, no native run. PASS here does not stand in for native bench evidence.'
    powershell = $PSVersionTable.PSVersion.ToString()
}
function Assert-True([bool]$Condition, [string]$Message) {
    $script:checks++
    if (-not $Condition) { throw "ASSERT-FAILED $Message" }
    Write-Output "ASSERT-OK $Message"
}
function Get-Identity([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return [ordered]@{
        path = $Path
        bytes = (Get-Item -LiteralPath $Path).Length
        sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    }
}
$envNames = @('ETGM_PERF_ARMS', 'ETGM_PERF_ARM_SECONDS', 'ETGM_PERF_ARM_ITEM')
function Set-ModeEnv([hashtable]$ModeEnv) {
    foreach ($name in $envNames) { [Environment]::SetEnvironmentVariable($name, $null, 'Process') }
    foreach ($key in $ModeEnv.Keys) { [Environment]::SetEnvironmentVariable($key, [string]$ModeEnv[$key], 'Process') }
}
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $perfSource = Join-Path $project 'src\EtgMultiplayerPerfArms.cs'
    $testSource = Join-Path $project 'tests\PerfArmsTests.cs'
    foreach ($required in @($csc, $perfSource, $testSource)) {
        if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Required offline input missing: $required" }
    }
    $perfText = Get-Content -LiteralPath $perfSource -Raw
    Assert-True ($perfText.Contains('internal static int Current;')) 'probe-field Current is a plain static field'
    Assert-True ($perfText.Contains('internal static int Ticks;')) 'probe-field Ticks is a plain static field'
    Assert-True ($perfText.Contains('internal static bool Ready;')) 'probe-field Ready is a plain static field'
    Assert-True ($perfText.Contains('internal const int MaxArms = 4;')) 'MaxArms is 4'

    $exe = Join-Path $work 'perf-arms-tests.exe'
    $compileArgs = @('-nologo', '-utf8output', '-langversion:5', '-target:exe', ("-out:$exe"), $perfSource, $testSource)
    $compileOut = @(& $csc @compileArgs 2>&1)
    $compileExit = $LASTEXITCODE
    $compileOut | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
    Assert-True ($compileExit -eq 0) ("compile exit 0 (langversion:5) got " + $compileExit)
    Assert-True (Test-Path -LiteralPath $exe -PathType Leaf) 'compiled test exe exists'
    $receipt.inputs = @((Get-Identity $perfSource), (Get-Identity $testSource), (Get-Identity $PSCommandPath))
    $receipt.compiler = Get-Identity $csc
    $receipt.executable = Get-Identity $exe
    $receipt.compile = [ordered]@{ exit = $compileExit; command = @($csc) + $compileArgs }

    # mode = 该组 env 应该解析出的 (arms, seconds, item)；用例内部会逐项核对静态配置。
    $modes = @(
        [pscustomobject]@{ name = 'default';   arms = 1; seconds = '14';  item = 'none'; env = @{} },
        [pscustomobject]@{ name = 'arms2a';    arms = 2; seconds = '5';   item = 'A';    env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'A' } },
        [pscustomobject]@{ name = 'arms2b';    arms = 2; seconds = '5';   item = 'B';    env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'B' } },
        [pscustomobject]@{ name = 'arms2c';    arms = 2; seconds = '5';   item = 'C';    env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'C' } },
        [pscustomobject]@{ name = 'arms2d';    arms = 2; seconds = '5';   item = 'D';    env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'D' } },
        [pscustomobject]@{ name = 'arms2e';    arms = 2; seconds = '5';   item = 'E';    env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'E' } },
        [pscustomobject]@{ name = 'arms3b';    arms = 3; seconds = '5';   item = 'B';    env = @{ ETGM_PERF_ARMS = '3'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'B' } },
        [pscustomobject]@{ name = 'arms4b';    arms = 4; seconds = '5';   item = 'B';    env = @{ ETGM_PERF_ARMS = '4'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'B' } },
        [pscustomobject]@{ name = 'bounds-hi'; arms = 4; seconds = '120'; item = 'A';    env = @{ ETGM_PERF_ARMS = '4'; ETGM_PERF_ARM_SECONDS = '120'; ETGM_PERF_ARM_ITEM = 'A' } },
        [pscustomobject]@{ name = 'invalid';   arms = 1; seconds = '14';  item = 'none'; env = @{ ETGM_PERF_ARMS = '9'; ETGM_PERF_ARM_SECONDS = '0'; ETGM_PERF_ARM_ITEM = 'Z' } },
        [pscustomobject]@{ name = 'invalid2';  arms = 1; seconds = '14';  item = 'none'; env = @{ ETGM_PERF_ARMS = '-2'; ETGM_PERF_ARM_SECONDS = 'abc'; ETGM_PERF_ARM_ITEM = 'a' } }
    )
    $modeRows = [Collections.Generic.List[object]]::new()
    $totalCases = 0
    foreach ($mode in $modes) {
        Set-ModeEnv $mode.env
        $lines = @(& $exe $mode.name 2>&1)
        $exit = $LASTEXITCODE
        $logPath = Join-Path $run ('case-' + $mode.name + '.log')
        $lines | Set-Content -LiteralPath $logPath -Encoding utf8NoBOM
        $summary = @($lines | Where-Object { $_ -match '^PERF-ARMS-TESTS ' })
        Assert-True ($exit -eq 0) ("case " + $mode.name + " exit 0, got " + $exit)
        Assert-True ($summary.Count -eq 1) ("case " + $mode.name + " has exactly one summary line, got " + $summary.Count)
        $match = [regex]::Match([string]$summary[0], '^PERF-ARMS-TESTS mode=(\S+) arms=(\d+) seconds=([0-9.]+) item=(\S+) cases=(\d+) failures=(\d+)$')
        Assert-True $match.Success ("case " + $mode.name + " summary shape")
        Assert-True ($match.Groups[1].Value -eq $mode.name) ("case " + $mode.name + " summary mode")
        Assert-True ($match.Groups[2].Value -eq [string]$mode.arms) ("case " + $mode.name + " arms=" + $match.Groups[2].Value + " expected=" + $mode.arms)
        Assert-True ($match.Groups[3].Value -eq $mode.seconds) ("case " + $mode.name + " seconds=" + $match.Groups[3].Value + " expected=" + $mode.seconds)
        Assert-True ($match.Groups[4].Value -eq $mode.item) ("case " + $mode.name + " item=" + $match.Groups[4].Value + " expected=" + $mode.item)
        $failures = [int]$match.Groups[6].Value
        $cases = [int]$match.Groups[5].Value
        Assert-True ($failures -eq 0) ("case " + $mode.name + " failures=0")
        $passLines = @($lines | Where-Object { $_ -match '^PASS ' })
        Assert-True ($passLines.Count -eq $cases) ("case " + $mode.name + " PASS lines equal cases: " + $passLines.Count + "/" + $cases)
        $totalCases += $cases
        $modeRows.Add([ordered]@{
            mode = $mode.name
            env = [ordered]@{ ETGM_PERF_ARMS = $(if ($mode.env.ContainsKey('ETGM_PERF_ARMS')) { $mode.env['ETGM_PERF_ARMS'] } else { $null })
                ETGM_PERF_ARM_SECONDS = $(if ($mode.env.ContainsKey('ETGM_PERF_ARM_SECONDS')) { $mode.env['ETGM_PERF_ARM_SECONDS'] } else { $null })
                ETGM_PERF_ARM_ITEM = $(if ($mode.env.ContainsKey('ETGM_PERF_ARM_ITEM')) { $mode.env['ETGM_PERF_ARM_ITEM'] } else { $null }) }
            exit = $exit
            cases = $cases
            failures = $failures
            passLines = $passLines.Count
            log = $logPath
            logSha256 = (Get-FileHash -LiteralPath $logPath -Algorithm SHA256).Hash
        })
    }
    Set-ModeEnv @{}
    Assert-True ($totalCases -ge 200) ("total cases >= 200, got " + $totalCases)
    $receipt.modes = @($modeRows)
    $receipt.totalCases = $totalCases
    $receipt.checks = $checks
    $receipt.status = 'PASS_OFFLINE_NOT_NATIVE'
}
catch {
    $receipt.status = 'FAIL'
    $receipt.failure = $_.Exception.Message
    $receipt.checks = $checks
    Write-Output ("OFFLINE-FAILED: " + $_.Exception.Message)
}
finally {
    Set-ModeEnv @{}
    $receiptPath = Join-Path $run 'offline-receipt.json'
    $receipt | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $receiptPath -Encoding utf8NoBOM
}
if ($receipt.status -ne 'PASS_OFFLINE_NOT_NATIVE') { Write-Output ("PERF-ARMS-OFFLINE-EVIDENCE " + $run); exit 1 }
Write-Output ("PERF-ARMS-OFFLINE PASS modes=" + @($receipt.modes).Count + " cases=" + $receipt.totalCases + " checks=" + $receipt.checks)
Write-Output ("OFFLINE-RECEIPT " + (Join-Path $run 'offline-receipt.json'))
Write-Output ("OFFLINE-RECEIPT-SHA256 " + (Get-FileHash -LiteralPath (Join-Path $run 'offline-receipt.json') -Algorithm SHA256).Hash)
exit 0
