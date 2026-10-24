#requires -Version 7.0
# #92 [Boss表现] 枪龙 High Dragun：普通/濒死心脏形态与裂纹死亡 —— 原生 wrapper。
#
# 一个窗口 = 一次 wrapper 调用：wrapper 内 Repeats 次独立 launch（每次 A=authority/B=client 两端、同一 argv、
# 同一 fixture arena、同一观察窗）。每个 launch 的原始证据在 native-r<k>/native/{A,B}/，analyzer 从该 launch
# 的 A/B 收据独立复算 4 个阶段 case（intro/combat/near-death/death）。
# 本文件只做四件事：绑定身份（候选 DLL/记录/driver/analyzer SHA + argv）、静态守卫（barrier 不在 A-only 块、
# 无伪造入口/无血量写入）、调用既有 runner（compile-only 不带 -LaunchGame）、调用 tests/analyze_dragun_receipts.py。
# 不改产品、不改夹具、不关票；跑游戏只有 prometheus。
#
# 失败分类（不静默重跑、不刷样本）：INVALID(*)=夹具/收据/入口本身不成立；FAIL_NATIVE=收据成立但判据不成立；
# PARTIAL(budget-truncated)=窗口预算到点，已跑部分保留并标 partial。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    # -Out is required for compile-only and launch runs. -ValidateOnly never writes the target out:
    # it uses a scratch directory under %TEMP% so a validation pass cannot collide with the fresh-out guard.
    [string]$Out = '',
    [ValidateRange(5,240)][int]$Seconds = 120,
    [string]$Cases = 'all',
    [ValidateRange(1,5)][int]$Repeats = 2,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Motion',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 900,
    [ValidateRange(60,1800)][int]$BudgetSeconds = 1200,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$issue = 92
$instance = 'boss-presentation-dragun'
$testId = 'boss-presentation/dragun-normal'
$project = Split-Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot ('projectile-instances\' + $instance + '.json')
$fixturePath = Join-Path $PSScriptRoot 'RealPlayBossPresentationDragun.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_dragun_receipts.py'
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Dragun instance record is missing.' }
if (-not (Test-Path -LiteralPath $fixturePath -PathType Leaf)) { throw 'Dragun driver is missing.' }
if (-not (Test-Path -LiteralPath $analyzerPath -PathType Leaf)) { throw 'Dragun analyzer is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$fixtureHash = (Get-FileHash -LiteralPath $fixturePath).Hash
$analyzerHash = (Get-FileHash -LiteralPath $analyzerPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $testId -or
    $record.instance_id -cne $instance -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'tests/RealPlayBossPresentationDragun.cs' -or
    $record.native_entry.wrapper -cne 'tests/test_boss_presentation_dragun_native.ps1') {
    throw 'Dragun instance record is not admitted for this wrapper.'
}
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'The runner admits only the basename EtgMultiplayerMod.dll (pre-launch check).'
}
$productPath = [IO.Path]::GetFullPath($ProductPath)
$productSha = (Get-FileHash -LiteralPath $productPath).Hash
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
$requestedOut = if ([string]::IsNullOrEmpty($Out)) { $null } else { [IO.Path]::GetFullPath($Out) }
$resultRoot = $null
if ($ValidateOnly) {
    $resultRoot = Join-Path ([IO.Path]::GetTempPath()) ('dragun-validate-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $resultRoot -Force
}
else {
    if ($null -eq $requestedOut) { throw '-Out is required unless -ValidateOnly is used.' }
    $resultRoot = $requestedOut
    if (-not $resultRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Use a fresh child of build/ for -Out.'
    }
    if (Test-Path -LiteralPath $resultRoot) { throw 'Output directory already exists; use a fresh one.' }
}
$outRoot = $resultRoot
$launch = (-not $CompileOnly) -and (-not $ValidateOnly)
$caseSet = @('intro', 'combat', 'near-death', 'death')
if ($Cases -cne 'all') {
    $requested = @($Cases -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $unknown = @($requested | Where-Object { $caseSet -cnotcontains $_ })
    if ($unknown.Count -gt 0) { throw ('Unknown case(s): ' + ($unknown -join ',')) }
    $caseSet = $requested
}

# Static guard 1: every stage barrier must sit outside an A-only (or B-only) block, and all six labels
# (ready/intro/combat/near-death/death/done) must exist. A brace-depth walk is enough for this file's own
# structure (same guard as #82/#86 wrappers).
function Assert-BarrierGuard {
    $lines = [IO.File]::ReadAllLines($fixturePath)
    $depth = 0
    $roleDepth = -1
    $barriers = 0
    $labels = New-Object System.Collections.Generic.List[string]
    foreach ($line in $lines) {
        $trim = $line.Trim()
        if ($roleDepth -lt 0 -and $trim -match '^if \(role (==|!=) "A"\)') { $roleDepth = $depth }
        if ($trim -match 'BpDrStageBarrier\("([^"]+)"\)') {
            $barriers++
            $labels.Add($Matches[1])
            if ($roleDepth -ge 0 -and $depth -gt $roleDepth) {
                throw ('StageBarrier is inside a role-only block: ' + $trim)
            }
        }
        $depth += ([regex]::Matches($line, '\{').Count - [regex]::Matches($line, '\}').Count)
        if ($roleDepth -ge 0 -and $depth -le $roleDepth) { $roleDepth = -1 }
    }
    if ($barriers -ne 7) { throw ('Expected exactly 7 stage barriers, found ' + $barriers) }
    foreach ($label in @('ready', 'spawned', 'intro', 'combat', 'near-death', 'death', 'done')) {
        if (-not $labels.Contains($label)) { throw ('Stage barrier label is missing: ' + $label) }
    }
    return $barriers
}

# Static guard 2: the driver must reach the original native entries and must not write health/vulnerability,
# spawn substitutes or drive visuals by hand.
function Assert-NativeEntryGuard {
    $text = [IO.File]::ReadAllText($fixturePath)
    # Comments are prose about the native code; the forbidden-action scan only looks at real code lines.
    $codeLines = foreach ($line in [IO.File]::ReadAllLines($fixturePath)) {
        $cut = $line.IndexOf('//')
        if ($cut -ge 0) { $line.Substring(0, $cut) } else { $line }
    }
    $code = $codeLines -join [Environment]::NewLine
    $required = @(
        'ConfigureOnPlacement(', 'TriggerSequence(', 'ApplyDamage(',
        'RequestFixtureHealth()', 'GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>()',
        'AddComponent<DraGunRoomPlaceable>()', 'UseInvariantTime',
        'UNCOVERED(fixture:dragun-death-bridge-not-simulated)', 'UNCOVERED(product-gap:client-boss-intro-gull-only)',
        'HealthHaver', 'DraGunNearDeathBehavior', 'DragunCracktonMap', 'DraGunDeathController'
    )
    foreach ($needle in $required) {
        if (-not $text.Contains($needle)) { throw ('The driver lost a required native entry: ' + $needle) }
    }
    # The one component the fixture is allowed to add is the native DraGunRoomPlaceable itself; any
    # other AddComponent, clone, spark emitter or camera write stays forbidden.
    $code = $code.Replace('AddComponent<DraGunRoomPlaceable>()', '')
    $forbidden = @(
        'ForceSetCurrentHealth(', 'SetHealthMaximum(', 'IsVulnerable =', 'NearDeathTriggerHealth =',
        'AddComponent<', 'Instantiate(', 'GlobalSparksDoer', 'SpawnManager.SpawnVFX(', 'PlayVFX(',
        'MainCameraController.OverrideZoomScale =', 'BlockPitTiles('
    )
    foreach ($needle in $forbidden) {
        if ($code.Contains($needle)) { throw ('The driver carries a forbidden action: ' + $needle) }
    }
    return $required.Count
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

# Single source of truth for the receipt path the launch loop looks for. The runner writes each peer
# directly under the cycle directory (<cycle>/<role>/receipts/receipt-<case>.json); the legacy
# <cycle>/native/<role> shape is only reported as a candidate in mismatch errors.
function Get-ReceiptPath([string]$cycleOut, [string]$peer, [string]$name) {
    return (Join-Path $cycleOut ($peer + '\receipts\receipt-' + $name + '.json'))
}

# 10-second offline preflight: exercise the real writer layout and the wrapper/analyzer resolution
# against it, without launching the game. A mismatch reports INVALID(wrapper:layout-mismatch:...).
function Invoke-LayoutPreflight([string]$python, [string]$existingOut) {
    $expected = '<cycle>/<role>/receipts/receipt-<case>.json'
    $probe = Join-Path ([IO.Path]::GetTempPath()) ('dragun-layout-' + [guid]::NewGuid().ToString('N'))
    $reuse = $false
    if (-not [string]::IsNullOrEmpty($existingOut) -and (Test-Path -LiteralPath (Join-Path $existingOut 'native-r1'))) {
        # "out already exists": test existence against the real cycle instead of a simulated one.
        $probe = Join-Path $existingOut 'native-r1'
        $reuse = $true
    }
    $candidates = New-Object System.Collections.Generic.List[string]
    # Cross-check against the runner's own writer, not just against the wrapper's copy of the rule.
    $runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
    $runnerText = [IO.File]::ReadAllText($runnerPath)
    if (-not [regex]::IsMatch($runnerText, '\$runtime\s*=\s*Join-Path\s+\$run\s+\$role')) {
        throw ('INVALID(wrapper:layout-mismatch:expected=' + $expected + ',candidatePaths=runner-lacks:direct-run-role)')
    }
    try {
        $cycle = if ($reuse) { $probe } else { Join-Path $probe 'native-r1' }
        if (-not $reuse) {
            foreach ($peer in @('A', 'B')) {
                $receiptDir = Join-Path $cycle ($peer + '\receipts')
                $null = New-Item -ItemType Directory -Path $receiptDir -Force
                foreach ($name in @('intro', 'combat', 'near-death', 'death')) {
                    Set-Content -LiteralPath (Join-Path $receiptDir ('receipt-' + $name + '.json')) -Value '{}' -Encoding utf8
                }
                Set-Content -LiteralPath (Join-Path $cycle ($peer + '\dragun-evidence.json')) -Value '{}' -Encoding utf8
            }
        }
        foreach ($peer in @('A', 'B')) {
            $candidates.Add((Join-Path $cycle ('native\' + $peer + '\receipts\receipt-<case>.json')))
        }
        foreach ($peer in @('A', 'B')) {
            foreach ($name in @('intro', 'combat', 'near-death', 'death')) {
                $resolved = Get-ReceiptPath $cycle $peer $name
                if (-not (Test-Path -LiteralPath $resolved -PathType Leaf)) {
                    throw ('INVALID(wrapper:layout-mismatch:expected=' + $expected + ',candidatePaths=' + ($candidates -join ';') + ',resolved=' + $resolved + ')')
                }
            }
        }
        if ($null -ne $python) {
            $probeScript = 'import sys; sys.path.insert(0, r"' + $PSScriptRoot + '"); import analyze_dragun_receipts as a; print(a.resolve_role_dir(r"' + $cycle + '", "A")); print(a.resolve_role_dir(r"' + $cycle + '", "B"))'
            $lines = & $python -c $probeScript
            if ($LASTEXITCODE -ne 0) { throw ('INVALID(wrapper:layout-mismatch:analyzer-exit=' + $LASTEXITCODE + ')') }
            $expectedDirs = @((Join-Path $cycle 'A'), (Join-Path $cycle 'B'))
            for ($i = 0; $i -lt 2; $i++) {
                $got = [string]$lines[$i]
                if ([IO.Path]::GetFullPath($got) -ne [IO.Path]::GetFullPath($expectedDirs[$i])) {
                    throw ('INVALID(wrapper:layout-mismatch:expected=' + $expectedDirs[$i] + ',candidatePaths=' + ($candidates -join ';') + ',analyzer=' + $got + ')')
                }
            }
        }
        return [ordered]@{ ok = $true; mode = 'direct'; expected = $expected; probe = $probe; candidates = @($candidates) }
    }
    finally {
        # Never delete a real window output: cleanup only applies to the simulated TEMP probe.
        if (-not $reuse -and (Test-Path -LiteralPath $probe)) {
            Remove-Item -LiteralPath $probe -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
$result = [ordered]@{
    schema = 1; issue = $issue; testId = $testId; instance = $instance
    wrapper = 'tests/test_boss_presentation_dragun_native.ps1'
    driver = 'tests/RealPlayBossPresentationDragun.cs'
    analyzer = 'tests/analyze_dragun_receipts.py'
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
    status = 'INCOMPLETE'; classification = $null; repeatsRun = 0; truncated = $false
    receipts = @(); analyzerRun = $null; out = $requestedOut; scratch = if ($ValidateOnly) { $outRoot } else { $null }
}
$previousSha = $env:ETGM_CANDIDATE_SHA
$previousPath = $env:ETGM_CANDIDATE_PATH
try {
    if ($ValidateOnly) {
        $result.barriers = Assert-BarrierGuard
        $result.nativeEntriesChecked = Assert-NativeEntryGuard
        $python = Resolve-Python
        if ($null -eq $python) { throw 'No python interpreter is available for the analyzer self-test.' }
        $selfOut = Join-Path ([IO.Path]::GetTempPath()) ('dragun-selftest-' + [guid]::NewGuid().ToString('N') + '.json')
        & $python $analyzerPath --self-test --json $selfOut
        if ($LASTEXITCODE -ne 0) { throw ('Analyzer self-test failed with exit ' + $LASTEXITCODE) }
        $result.analyzerSelfTest = Get-Content -LiteralPath $selfOut -Raw | ConvertFrom-Json
        Remove-Item -LiteralPath $selfOut -Force -ErrorAction SilentlyContinue
        # 10-second offline path preflight: build the runner's real writer layout in %TEMP%, resolve it
        # through Get-ReceiptPath and through the analyzer's resolve_role_dir, then report one line.
        # No game is launched and no target -Out is touched.
        try {
            $layout = Invoke-LayoutPreflight $python $requestedOut
            $result.layout = $layout
            Write-Host ('LAYOUT_OK mode=direct expected=' + $layout.expected + ' analyzer=direct-first probe=' + $layout.probe)
            $result.status = 'VALIDATION_OK'
            $result.classification = 'offline-only'
        }
        catch {
            $reason = $_.Exception.Message
            $result.layout = [ordered]@{ ok = $false; error = $reason }
            $result.status = 'INVALID(wrapper:layout-mismatch)'
            $result.classification = 'INVALID(wrapper:layout-mismatch)'
            Write-Host ('LAYOUT_INVALID ' + $reason)
        }
    }
    elseif ($CompileOnly) {
        $result.barriers = Assert-BarrierGuard
        $result.nativeEntriesChecked = Assert-NativeEntryGuard
        # Same offline preflight before any compile: a layout mismatch must not cost a compile slot.
        $layoutPython = Resolve-Python
        try {
            $layout = Invoke-LayoutPreflight $layoutPython $requestedOut
            $result.layout = $layout
            Write-Host ('LAYOUT_OK mode=direct expected=' + $layout.expected + ' analyzer=direct-first probe=' + $layout.probe)
        }
        catch {
            $reason = $_.Exception.Message
            $result.layout = [ordered]@{ ok = $false; error = $reason }
            $result.status = 'INVALID(wrapper:layout-mismatch)'
            $result.classification = 'INVALID(wrapper:layout-mismatch)'
            Write-Host ('LAYOUT_INVALID ' + $reason)
            return
        }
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
        $compileError = $null
        try { & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs }
        catch { $compileError = $_.Exception.Message }
        $result.runnerExit = if ($null -ne $compileError) { -1 } else { $LASTEXITCODE }
        if ($null -ne $compileError) { $result.runnerError = $compileError }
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
            # A runner that rejects a window throws a terminating error; without this catch the wrapper
            # left result.json at INCOMPLETE and the rejection reason never reached the receipt (window w2).
            $runnerError = $null
            try { & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs }
            catch { $runnerError = $_.Exception.Message }
            $runnerExit = if ($null -ne $runnerError) { -1 } else { $LASTEXITCODE }
            $repeat = [ordered]@{ cycle = $cycle; out = $cycleOut; runnerExit = $runnerExit; status = 'INCOMPLETE'; cases = @($caseSet) }
            $result.repeatsRun = $cycle
            if ($null -ne $runnerError) {
                $repeat.status = 'INVALID(runner-exception)'
                $repeat.runnerError = $runnerError
                $result.receipts += $repeat
                $result.status = 'INVALID(runner-exception)'
                $result.classification = 'INVALID(runner-exception)'
                break
            }
            if ($runnerExit -ne 0) {
                $repeat.status = 'INVALID(runner-exit)'
                $result.receipts += $repeat
                $result.status = 'INVALID(runner-exit)'
                break
            }
            $missing = @()
            foreach ($peer in @('A', 'B')) {
                foreach ($name in $caseSet) {
                    # Same helper the offline preflight exercises: runner writes <cycle>/<role>/...
                    $receipt = Get-ReceiptPath $cycleOut $peer $name
                    if (-not (Test-Path -LiteralPath $receipt -PathType Leaf)) { $missing += ($peer + '/' + $name) }
                }
            }
            if ($missing.Count -gt 0) {
                $repeat.status = 'INVALID(missing-receipt)'
                $repeat.missing = $missing
                $result.receipts += $repeat
                $result.status = 'INVALID(missing-receipt)'
                break
            }
            $analysisJson = Join-Path $cycleOut 'analysis\summary.json'
            $analysisCsv = Join-Path $cycleOut 'analysis\summary.csv'
            & $python $analyzerPath $cycleOut --cases ($caseSet -join ',') --json $analysisJson --csv $analysisCsv
            $analyzerExit = $LASTEXITCODE
            $repeat.analyzerExit = $analyzerExit
            $repeat.analysis = $analysisJson
            $repeat.status = if ($analyzerExit -eq 0) { 'PASS' } elseif ($analyzerExit -eq 1) { 'FAIL_NATIVE' } else { 'INVALID(analysis)' }
            $result.receipts += $repeat
            $result.analyzerRun = [ordered]@{ exit = $analyzerExit; json = $analysisJson; csv = $analysisCsv }
            if ($analyzerExit -eq 1) { if ($result.status -ne 'PARTIAL(budget-truncated)') { $result.status = 'FAIL_NATIVE' } }
            elseif ($analyzerExit -ne 0) { $result.status = 'INVALID(analysis)'; break }
            elseif ($cycle -eq $Repeats) { if ($result.status -eq 'INCOMPLETE') { $result.status = 'PASS' } }
            elseif ($result.status -eq 'INCOMPLETE') { $result.status = 'PASS' }
        }
        if ($result.truncated) {
            $passedReceipts = @($result.receipts | Where-Object { $_.status -eq 'PASS' })
            if ($result.status -eq 'INCOMPLETE' -or $passedReceipts.Count -eq 0) {
                $result.status = 'PARTIAL(budget-truncated)'
            }
        }
        if ($result.status -eq 'PASS') {
            $statuses = @($result.receipts | ForEach-Object { $_.status })
            if ($statuses.Count -eq 0 -or ($statuses | Where-Object { $_ -ne 'PASS' }).Count -gt 0) {
                $result.status = 'FAIL_NATIVE'
            }
        }
        $result.classification = $result.status
    }
}
finally {
    $env:ETGM_CANDIDATE_SHA = $previousSha
    $env:ETGM_CANDIDATE_PATH = $previousPath
    $jsonOut = Join-Path $outRoot 'result.json'
    try {
        # Split-Path -Parent does not belong to the -LiteralPath parameter set in PS7; use the .NET API.
        $parent = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($jsonOut))
        if (-not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent -Force }
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $jsonOut -Encoding utf8
        if ($ValidateOnly) { Write-Host ('VALIDATION_RESULT ' + $jsonOut) }
    }
    catch { Write-Warning ('Could not write result.json: ' + $_.Exception.Message) }
}
if ($result.status -eq 'VALIDATION_OK' -or $result.status -eq 'COMPILE_OK') { exit 0 }
if ($result.status -eq 'PASS') { exit 0 }
if ($result.status -eq 'FAIL_NATIVE' -or $result.status -eq 'PARTIAL(budget-truncated)') { exit 1 }
exit 2
