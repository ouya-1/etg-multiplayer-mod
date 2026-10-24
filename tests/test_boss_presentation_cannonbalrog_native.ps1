#requires -Version 7.0
# #86 [Boss表现] 加农巴尔罗格 Cannonbalrog：三类烟雾、黑房与眼睛 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：wrapper 内 Repeats 次独立 launch（每次 A=authority/B=client 两端、同一 argv、
# 同一 fixture arena、同一观察窗）。runner 把每端直接写在 native-r<k>/{A,B}/（direct 布局优先，
# native/<role> 仅作旧 staging 回退）；analyzer 从该 launch 的 A/B 收据重算 4 个阶段 case（intro/combat/mergo/clear）。
# 本文件只做四件事：绑定身份（候选 DLL/记录/driver/analyzer SHA + argv）、静态 barrier 守卫、
# 调用既有 runner（compile-only 不带 -LaunchGame）、调用 tests/analyze_cannonbalrog_receipts.py。
# 不改产品、不改夹具、不关票；跑游戏只有 prometheus。
#
# 失败分类（不静默重跑、不刷样本）：INVALID(*)=夹具/收据/入口本身不成立；FAIL_NATIVE=收据成立但判据不成立；
# PARTIAL(budget-truncated)=窗口预算到点，已跑部分保留并标 partial。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(5,240)][int]$Seconds = 90,
    [string]$Cases = 'all',
    [ValidateRange(1,5)][int]$Repeats = 2,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Performance',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 600,
    [ValidateRange(60,1800)][int]$BudgetSeconds = 900,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$issue = 86
$instance = 'boss-presentation-cannonbalrog'
$testId = 'boss-presentation/cannonbalrog-normal'
$project = Split-Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot ('projectile-instances\' + $instance + '.json')
$fixturePath = Join-Path $PSScriptRoot 'RealPlayBossPresentationCannonbalrog.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_cannonbalrog_receipts.py'
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Cannonbalrog instance record is missing.' }
if (-not (Test-Path -LiteralPath $fixturePath -PathType Leaf)) { throw 'Cannonbalrog driver is missing.' }
if (-not (Test-Path -LiteralPath $analyzerPath -PathType Leaf)) { throw 'Cannonbalrog analyzer is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$fixtureHash = (Get-FileHash -LiteralPath $fixturePath).Hash
$analyzerHash = (Get-FileHash -LiteralPath $analyzerPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $testId -or
    $record.instance_id -cne $instance -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'tests/RealPlayBossPresentationCannonbalrog.cs' -or
    $record.native_entry.wrapper -cne 'tests/test_boss_presentation_cannonbalrog_native.ps1') {
    throw 'Cannonbalrog instance record is not admitted for this wrapper.'
}
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'The runner admits only the basename EtgMultiplayerMod.dll (pre-launch check).'
}
$productPath = [IO.Path]::GetFullPath($ProductPath)
$productSha = (Get-FileHash -LiteralPath $productPath).Hash
$outRoot = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a fresh child of build/ for -Out.'
}
if (-not $ValidateOnly -and (Test-Path -LiteralPath $outRoot)) { throw 'Output directory already exists; use a fresh one.' }
$launch = (-not $CompileOnly) -and (-not $ValidateOnly)
$caseSet = @('intro', 'combat', 'mergo', 'clear')
if ($Cases -cne 'all') {
    $requested = @($Cases -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $unknown = @($requested | Where-Object { $caseSet -cnotcontains $_ })
    if ($unknown.Count -gt 0) { throw ('Unknown case(s): ' + ($unknown -join ',')) }
    $caseSet = $requested
}

# Static guard: every StageBarrier(...) call must sit outside an A-only block. A brace-depth walk over
# the driver file is enough for this file's own structure (same guard as #82's wrapper).
function Assert-BarrierGuard {
    $lines = [IO.File]::ReadAllLines($fixturePath)
    $depth = 0
    $roleDepth = -1
    $barriers = 0
    foreach ($line in $lines) {
        $trim = $line.Trim()
        if ($roleDepth -lt 0 -and $trim -match '^if \(role == "A"\)') { $roleDepth = $depth }
        if ($trim -match 'StageBarrier\("cannonbalrog-|BpCbStageBarrier\("') {
            $barriers++
            if ($roleDepth -ge 0 -and $depth -gt $roleDepth) { throw ('StageBarrier is inside an A-only block: ' + $trim) }
        }
        $depth += ([regex]::Matches($line, '\{').Count - [regex]::Matches($line, '\}').Count)
        if ($roleDepth -ge 0 -and $depth -le $roleDepth) { $roleDepth = -1 }
    }
    if ($barriers -lt 5) { throw ('Expected at least 5 stage barriers, found ' + $barriers) }
    return $barriers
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

# Single source of truth for the receipt/evidence paths the launch loop looks for. The runner writes
# each peer directly under the cycle (<cycle>/<role>/...); the legacy <cycle>/native/<role> staging
# shape is a fallback for wrappers that pick a native subroot themselves. Direct wins when both exist.
# Layout only -- no judgement changes.
function Get-RoleDir([string]$cycleOut, [string]$peer) {
    $direct = Join-Path $cycleOut $peer
    if (Test-Path -LiteralPath $direct -PathType Container) { return $direct }
    $staged = Join-Path $cycleOut ('native\' + $peer)
    if (Test-Path -LiteralPath $staged -PathType Container) { return $staged }
    return $direct
}

function Get-EvidencePath([string]$cycleOut, [string]$peer) {
    return (Join-Path (Get-RoleDir $cycleOut $peer) 'cannonbalrog-evidence.json')
}

function Get-ReceiptPath([string]$cycleOut, [string]$peer, [string]$name) {
    return (Join-Path (Get-RoleDir $cycleOut $peer) ('receipts\receipt-' + $name + '.json'))
}

# 10-second offline preflight: exercise the wrapper/analyzer resolution against the runner's own
# writer layout before a launch is allowed. A mismatch must fail as INVALID(layout-preflight) here
# instead of burning a native window and reporting INVALID(missing-evidence) afterwards.
function Invoke-LayoutPreflight([string]$python) {
    $expected = '<cycle>/<role>/receipts/receipt-<case>.json'
    $runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
    $runnerText = [IO.File]::ReadAllText($runnerPath)
    if (-not [regex]::IsMatch($runnerText, '\$runtime\s*=\s*Join-Path\s+\$run\s+\$role')) {
        throw ('INVALID(wrapper:layout-mismatch:expected=' + $expected + ',candidatePaths=runner-lacks:direct-run-role)')
    }
    $probe = Join-Path ([IO.Path]::GetTempPath()) ('cannonbalrog-layout-' + [guid]::NewGuid().ToString('N'))
    try {
        # Probe 1: the runner's direct writer layout (<cycle>/<role>/...).
        $cycle = Join-Path $probe 'native-r1'
        foreach ($peer in @('A', 'B')) {
            $roleDir = Join-Path $cycle $peer
            $receiptDir = Join-Path $roleDir 'receipts'
            $null = New-Item -ItemType Directory -Path $receiptDir -Force
            foreach ($name in $caseSet) {
                Set-Content -LiteralPath (Join-Path $receiptDir ('receipt-' + $name + '.json')) -Value '{}' -Encoding utf8
            }
            Set-Content -LiteralPath (Join-Path $roleDir 'cannonbalrog-evidence.json') -Value '{}' -Encoding utf8
        }
        foreach ($peer in @('A', 'B')) {
            if (-not (Test-Path -LiteralPath (Get-EvidencePath $cycle $peer) -PathType Leaf)) {
                throw ('INVALID(wrapper:layout-mismatch:expected=' + $expected + ',resolved=' + (Get-EvidencePath $cycle $peer) + ')')
            }
            foreach ($name in $caseSet) {
                $resolved = Get-ReceiptPath $cycle $peer $name
                if (-not (Test-Path -LiteralPath $resolved -PathType Leaf)) {
                    throw ('INVALID(wrapper:layout-mismatch:expected=' + $expected + ',resolved=' + $resolved + ')')
                }
            }
        }
        # Probe 2: the legacy staging shape (<cycle>/native/<role>/...) must still resolve.
        $legacy = Join-Path $probe 'native-r2'
        foreach ($peer in @('A', 'B')) {
            $roleDir = Join-Path (Join-Path $legacy 'native') $peer
            $receiptDir = Join-Path $roleDir 'receipts'
            $null = New-Item -ItemType Directory -Path $receiptDir -Force
            foreach ($name in $caseSet) {
                Set-Content -LiteralPath (Join-Path $receiptDir ('receipt-' + $name + '.json')) -Value '{}' -Encoding utf8
            }
            Set-Content -LiteralPath (Join-Path $roleDir 'cannonbalrog-evidence.json') -Value '{}' -Encoding utf8
            if ((Get-RoleDir $legacy $peer) -cne $roleDir) { throw ('INVALID(wrapper:layout-mismatch:legacy=' + (Get-RoleDir $legacy $peer) + ')') }
            if (-not (Test-Path -LiteralPath (Get-EvidencePath $legacy $peer) -PathType Leaf)) { throw ('INVALID(wrapper:layout-mismatch:legacy-evidence=' + $peer + ')') }
        }
        if ($python) {
            $probeScript = 'import sys; sys.path.insert(0, r"' + $PSScriptRoot + '"); import analyze_cannonbalrog_receipts as a; [print(a.resolve_role_dir(r"' + $cycle + '", r)) for r in ("A", "B")]; [print(a.resolve_role_dir(r"' + $legacy + '", r)) for r in ("A", "B")]'
            $lines = @(& $python -c $probeScript)
            if ($LASTEXITCODE -ne 0 -or $lines.Count -ne 4) { throw 'INVALID(layout-preflight:analyzer-resolver)' }
            if ($lines[0] -cne (Join-Path $cycle 'A') -or $lines[1] -cne (Join-Path $cycle 'B')) {
                throw ('INVALID(wrapper:layout-mismatch:analyzer=' + ($lines -join ';') + ')')
            }
            $legacyA = Join-Path (Join-Path $legacy 'native') 'A'
            $legacyB = Join-Path (Join-Path $legacy 'native') 'B'
            if ($lines[2] -cne $legacyA -or $lines[3] -cne $legacyB) {
                throw ('INVALID(wrapper:layout-mismatch:analyzer-legacy=' + ($lines -join ';') + ')')
            }
        }
        return $expected
    }
    finally {
        Remove-Item -LiteralPath $probe -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$result = [ordered]@{
    schema = 1; issue = $issue; testId = $testId; instance = $instance
    wrapper = 'tests/test_boss_presentation_cannonbalrog_native.ps1'
    driver = 'tests/RealPlayBossPresentationCannonbalrog.cs'
    analyzer = 'tests/analyze_cannonbalrog_receipts.py'
    productPath = $productPath; productSha256 = $productSha; instanceRecordSha256 = $recordHash
    driverSha256 = $fixtureHash; analyzerSha256 = $analyzerHash
    seconds = $Seconds; cases = @($caseSet); repeats = $Repeats; observation = $Observation
    cameraView = 'room'; budgetSeconds = $BudgetSeconds; timeoutSeconds = $TimeoutSeconds
    argv = @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
        '-ProjectileSeconds', $Seconds.ToString(), '-ProjectileObservation', $Observation,
        '-ProjectileFrameRate', '60', '-CameraView', 'room', '-RoleCount', '2', '-DifferentCharacters',
        '-ClockSource', 'product', '-GraphicsBackend', 'native', '-GraphicsThreading', 'default',
        '-ScreenshotCapture', 'unity', '-TimeoutSeconds', $TimeoutSeconds.ToString(),
        '-BossPresentationCases', ($caseSet -join ','), '-BossPresentationRepeats', '1')
    launchRequested = $launch; compileOnly = [bool]$CompileOnly; validateOnly = [bool]$ValidateOnly
    status = 'INCOMPLETE'; classification = $null; repeatsRun = 0; truncated = $false; layoutPreflight = $null
    receipts = @(); analyzerRun = $null; out = $outRoot
}
$previousSha = $env:ETGM_CANDIDATE_SHA
$previousPath = $env:ETGM_CANDIDATE_PATH
try {
    if ($ValidateOnly) {
        $result.barriers = Assert-BarrierGuard
        $python = Resolve-Python
        if ($null -eq $python) { throw 'No python interpreter is available for the analyzer self-test.' }
        try {
            $result.layoutPreflight = Invoke-LayoutPreflight $python
        }
        catch {
            $result.layoutPreflight = [string]$_.Exception.Message
            $result.status = 'INVALID(layout-preflight)'
            $result.classification = 'INVALID(layout-preflight)'
        }
        if ($result.status -ne 'INVALID(layout-preflight)') {
            $selfOut = Join-Path ([IO.Path]::GetTempPath()) ('cannonbalrog-selftest-' + [guid]::NewGuid().ToString('N') + '.json')
            & $python $analyzerPath --self-test --json $selfOut
            if ($LASTEXITCODE -ne 0) { throw ('Analyzer self-test failed with exit ' + $LASTEXITCODE) }
            $result.analyzerSelfTest = Get-Content -LiteralPath $selfOut -Raw | ConvertFrom-Json
            Remove-Item -LiteralPath $selfOut -Force -ErrorAction SilentlyContinue
            $result.status = 'VALIDATION_OK'
            $result.classification = 'offline-only'
        }
    }
    elseif ($CompileOnly) {
        $result.barriers = Assert-BarrierGuard
        try {
            $result.layoutPreflight = Invoke-LayoutPreflight (Resolve-Python)
        }
        catch {
            $result.layoutPreflight = [string]$_.Exception.Message
            $result.status = 'INVALID(layout-preflight)'
            $result.classification = 'INVALID(layout-preflight)'
        }
        if ($result.status -eq 'INVALID(layout-preflight)') { throw ('Layout preflight failed: ' + $result.layoutPreflight) }
        $runnerArgs = @{
            ProductPath = $productPath; OutputDirectory = $outRoot
            ProjectileInstance = $instance; ProjectileInstanceArena = $true
            ProjectileSeconds = $Seconds; ProjectileObservation = $Observation
            ProjectileFrameRate = 60; CameraView = 'room'; RoleCount = 2; DifferentCharacters = $true
            ClockSource = 'product'; GraphicsBackend = 'native'; GraphicsThreading = 'default'
            ScreenshotCapture = 'unity'; TimeoutSeconds = $TimeoutSeconds
            BossPresentationCases = ($caseSet -join ','); BossPresentationRepeats = 1
        }
        if ($Observation -eq 'Motion') { $runnerArgs.ProbeProfile = 'Motion' } else { $runnerArgs.ProbeProfile = 'Performance' }
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        $result.runnerExit = $LASTEXITCODE
        $compiled = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $compiled; exists = (Test-Path -LiteralPath $compiled -PathType Leaf) }
        if (Test-Path -LiteralPath $compiled -PathType Leaf) {
            $result.status = 'COMPILE_OK'; $result.classification = 'offline-only'
        }
        else {
            $result.status = 'INVALID(compile)'; $result.classification = 'INVALID(compile)'
        }
    }
    else {
        $env:ETGM_CANDIDATE_SHA = $productSha
        $env:ETGM_CANDIDATE_PATH = $productPath
        $deadline = (Get-Date).AddSeconds($BudgetSeconds)
        $python = Resolve-Python
        if ($null -eq $python) { throw 'No python interpreter is available for the receipt analyzer.' }
        # Fail before a single launch if the wrapper/analyzer cannot resolve the layout the runner
        # writes. A mismatch here is INVALID(layout-preflight), not a burnt native window.
        $layoutOk = $true
        try {
            $result.layoutPreflight = Invoke-LayoutPreflight $python
        }
        catch {
            $result.layoutPreflight = [string]$_.Exception.Message
            $result.status = 'INVALID(layout-preflight)'
            $result.classification = 'INVALID(layout-preflight)'
            $layoutOk = $false
        }
        if ($layoutOk) {
        for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
            $remaining = [int][math]::Floor(($deadline - (Get-Date)).TotalSeconds)
            if ($remaining -lt 150) { $result.truncated = $true; break }
            $perTimeout = [math]::Min($TimeoutSeconds, $remaining - 60)
            if ($perTimeout -lt 60) { $result.truncated = $true; break }
            $cycleOut = Join-Path $outRoot ('native-r' + $cycle)
            $runnerArgs = @{
                ProductPath = $productPath; OutputDirectory = $cycleOut
                ProjectileInstance = $instance; ProjectileInstanceArena = $true
                ProjectileSeconds = $Seconds; ProjectileObservation = $Observation
                ProjectileFrameRate = 60; CameraView = 'room'; RoleCount = 2; DifferentCharacters = $true
                ClockSource = 'product'; GraphicsBackend = 'native'; GraphicsThreading = 'default'
                ScreenshotCapture = 'unity'; TimeoutSeconds = $perTimeout
                LaunchGame = $true; UserAuthorizedLive = $true; SaveProtectionWaived = $true
                BossPresentationCases = ($caseSet -join ','); BossPresentationRepeats = 1
            }
            if ($Observation -eq 'Motion') { $runnerArgs.ProbeProfile = 'Motion' } else { $runnerArgs.ProbeProfile = 'Performance' }
            & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
            $runnerExit = $LASTEXITCODE
            $repeat = [ordered]@{ cycle = $cycle; out = $cycleOut; runnerExit = $runnerExit; status = 'INCOMPLETE'; cases = @($caseSet) }
            if ($runnerExit -ne 0) {
                $repeat.status = 'INVALID(runner-exit)'
                $result.receipts += $repeat
                $result.status = 'INVALID(runner-exit)'
                break
            }
            $missing = @()
            foreach ($peer in @('A', 'B')) {
                $peerEvidence = Get-EvidencePath $cycleOut $peer
                if (-not (Test-Path -LiteralPath $peerEvidence -PathType Leaf)) { $missing += $peerEvidence }
            }
            if ($missing.Count -gt 0) {
                $repeat.status = 'INVALID(missing-evidence)'
                $repeat.missing = $missing
                $result.receipts += $repeat
                $result.status = 'INVALID(missing-evidence)'
                break
            }
            $analysisOut = Join-Path $cycleOut 'analysis'
            & $python $analyzerPath $cycleOut --cases ($caseSet -join ',') --json (Join-Path $analysisOut 'summary.json') --csv (Join-Path $analysisOut 'summary.csv')
            $analyzerExit = $LASTEXITCODE
            $result.analyzerRun = $analyzerExit
            if ($analyzerExit -eq 0) { $repeat.status = 'PASS' }
            elseif ($analyzerExit -eq 1) { $repeat.status = 'FAIL_NATIVE' }
            else { $repeat.status = 'INVALID(receipts)' }
            $result.receipts += $repeat
            $result.repeatsRun = $cycle
        }
        $statuses = @($result.receipts | ForEach-Object { $_.status })
        if ($result.truncated) { $result.status = 'PARTIAL(budget-truncated)' }
        elseif ($statuses -contains 'INVALID(runner-exit)') { $result.status = 'INVALID(runner-exit)' }
        elseif ($statuses -contains 'INVALID(missing-evidence)') { $result.status = 'INVALID(missing-evidence)' }
        elseif ($statuses -contains 'INVALID(receipts)') { $result.status = 'INVALID(receipts)' }
        elseif ($statuses -contains 'FAIL_NATIVE') { $result.status = 'FAIL_NATIVE' }
        elseif ($statuses.Count -gt 0 -and ($statuses | Where-Object { $_ -ne 'PASS' }).Count -eq 0) { $result.status = 'PASS' }
        $result.classification = $result.status
        }
    }
}
finally {
    $env:ETGM_CANDIDATE_SHA = $previousSha
    $env:ETGM_CANDIDATE_PATH = $previousPath
    $jsonOut = Join-Path $outRoot 'result.json'
    try {
        $parent = Split-Path $jsonOut -Parent
        if (-not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent -Force }
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $jsonOut -Encoding utf8
    }
    catch { Write-Warning ('Could not write result.json: ' + $_.Exception.Message) }
}
if ($result.status -eq 'VALIDATION_OK' -or $result.status -eq 'COMPILE_OK') { exit 0 }
if ($result.status -eq 'PASS') { exit 0 }
if ($result.status -eq 'FAIL_NATIVE' -or $result.status -eq 'PARTIAL(budget-truncated)') { exit 1 }
exit 2
