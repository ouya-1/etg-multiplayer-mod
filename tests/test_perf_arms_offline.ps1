param(
    [string]$Out = '',
    [string]$BaselineRevision = 'dea93db3'
)
# tests/test_perf_arms_offline.ps1
# #308 产品侧离线门（不启动游戏/native）：编译 src/EtgMultiplayerPerfArms.cs + tests/PerfArmsTests.cs，
# 用 11 组 env 配置分别启动 e2e 用例（ArmAt 边界 / env 解析 / Candidate·ActiveArm 真值表 /
# Count=1 恒 0 / Tick·Current·Ticks·Ready 集成），输出 offline-receipt.json。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $tempRoot ('perf-arms-offline-' + [guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($run) -ne $tempRoot -and
    -not $run.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP child or worktree build directory.' }
for ($ancestor = Split-Path -Parent $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
}
if (Test-Path -LiteralPath $run) { throw "Refusing to overwrite offline evidence: $run" }
$null = New-Item -ItemType Directory -Path $run -Force
$work = Join-Path $run 'work'
$null = New-Item -ItemType Directory -Path $work -Force
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
Write-Output "PERF_ARMS_OUTPUT $run"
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
$envNames = @('ETGM_PERF_ARMS', 'ETGM_PERF_ARM_SECONDS', 'ETGM_PERF_ARM_ITEM')
$previousEnv = @{}
foreach ($name in $envNames) { $previousEnv[$name] = [Environment]::GetEnvironmentVariable($name) }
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
    $generated.Add($exe)
    $compileArgs = @('-nologo', '-utf8output', '-langversion:5', '-target:exe', ("-out:$exe"), $perfSource, $testSource)
    $compileOut = @(& $csc @compileArgs 2>&1)
    $compileExit = $LASTEXITCODE
    $compileOut | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
    Assert-True ($compileExit -eq 0) ("compile exit 0 (langversion:5) got " + $compileExit)
    Assert-True (Test-Path -LiteralPath $exe -PathType Leaf) 'compiled test exe exists'
    $receipt.inputs = @($perfSource, $testSource, $PSCommandPath)
    $receipt.compiler = $csc
    $receipt.compile = [ordered]@{ exit = $compileExit; command = @($csc) + $compileArgs }

    # mode = 该组 env 应该解析出的 (arms, seconds, item)；用例内部会逐项核对静态配置。
    $modes = @(
        [pscustomobject]@{ name = 'default';   arms = 1; seconds = '14';  item = 'none'; env = @{} },
        [pscustomobject]@{ name = 'arms2a';    arms = 2; seconds = '5';   item = 'A';    env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'A' } },
        [pscustomobject]@{ name = 'arms2b';    arms = 2; seconds = '5';   item = 'B';    env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'B' } },
        [pscustomobject]@{ name = 'arms2c';    arms = 2; seconds = '5';   item = 'none'; env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'C' } },
        [pscustomobject]@{ name = 'arms2d';    arms = 2; seconds = '5';   item = 'none'; env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'D' } },
        [pscustomobject]@{ name = 'arms2e';    arms = 2; seconds = '5';   item = 'none'; env = @{ ETGM_PERF_ARMS = '2'; ETGM_PERF_ARM_SECONDS = '5'; ETGM_PERF_ARM_ITEM = 'E' } },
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
        })
    }
    Set-ModeEnv @{}
    Assert-True ($totalCases -ge 200) ("total cases >= 200, got " + $totalCases)
    $receipt.modes = $modeRows.ToArray()
    $receipt.totalCases = $totalCases
    $oldSource = (& git -C $project show ($BaselineRevision + ':src/EtgMultiplayerPerfArms.cs')) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline PerfArms.' }
    $oldPath = Join-Path $work 'BaselinePerfArms.cs'
    $oldExe = Join-Path $work 'baseline-arms.exe'
    $generated.Add($oldPath)
    $generated.Add($oldExe)
    [IO.File]::WriteAllText($oldPath, $oldSource)
    & $csc -nologo -utf8output -langversion:5 -target:exe "-out:$oldExe" $oldPath $testSource *> (Join-Path $run 'baseline-compile.log')
    Assert-True ($LASTEXITCODE -eq 0) 'baseline compiles with current retirement assertions'
    $oldLines = @(& $oldExe default 2>&1 | ForEach-Object { "$_" })
    $oldExit = $LASTEXITCODE
    $oldLines | Set-Content -LiteralPath (Join-Path $run 'baseline-test.log') -Encoding utf8NoBOM
    Assert-True ($oldExit -eq 1 -and ($oldLines -join "`n") -match 'FAIL parse-item-C' -and
        ($oldLines -join "`n") -match 'FAIL arm-for-item-C') 'baseline rejects retirement assertions'
    $receipt.baseline = [ordered]@{ revision = $BaselineRevision; exit = $oldExit; failures = @($oldLines | Where-Object { $_ -match '^FAIL ' }) }
    foreach ($kind in @('Plan', 'Mode')) {
        $allocationExe = Join-Path $work ("alloc-$kind.exe")
        $generated.Add($allocationExe)
        & $csc -nologo -utf8output -langversion:5 -target:exe "-out:$allocationExe" `
            (Join-Path $project "src/EtgMultiplayerAllocRecorder$kind.cs") `
            (Join-Path $PSScriptRoot "AllocRecorder${kind}Tests.cs") *> (Join-Path $run ("alloc-$kind-compile.log"))
        Assert-True ($LASTEXITCODE -eq 0) "allocation $kind compiles"
        $allocationLines = @(& $allocationExe 2>&1 | ForEach-Object { "$_" })
        $allocationExit = $LASTEXITCODE
        $allocationLines | Set-Content -LiteralPath (Join-Path $run ("alloc-$kind-test.log")) -Encoding utf8NoBOM
        Assert-True ($allocationExit -eq 0) "allocation $kind regression passes"
        $receipt["alloc$kind"] = [ordered]@{ exit = $allocationExit; output = $allocationLines }
    }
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
    foreach ($name in $previousEnv.Keys) { [Environment]::SetEnvironmentVariable($name, $previousEnv[$name]) }
    try {
        for ($ancestor = $work; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
        }
        if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Active output consumer.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $work) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch path or owner mismatch.' }
            }
        }
        foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        Remove-Item -LiteralPath $work -Force -Confirm:$false
        $receipt.cleanup = 'CLEANED; retained logs and receipt'
    } catch {
        $receipt.cleanup = 'BLOCKED: ' + $_.Exception.Message
        $receipt.status = 'BLOCKED(cleanup)'
    }
    $receiptPath = Join-Path $run 'offline-receipt.json'
    $receipt | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $receiptPath -Encoding utf8NoBOM
}
if ($receipt.status -ne 'PASS_OFFLINE_NOT_NATIVE') { Write-Output ("PERF-ARMS-OFFLINE-EVIDENCE " + $run); exit 1 }
Write-Output ("PERF-ARMS-OFFLINE PASS modes=" + @($receipt.modes).Count + " cases=" + $receipt.totalCases + " checks=" + $receipt.checks)
Write-Output ("OFFLINE-RECEIPT " + (Join-Path $run 'offline-receipt.json'))
exit 0
