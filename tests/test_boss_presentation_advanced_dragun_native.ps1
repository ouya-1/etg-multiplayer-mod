#requires -Version 7.0
# #93 [Boss表现] 高级枪龙 Advanced Dragun：幼龙合体 / 金化换体 / 独立死亡 —— 原生 wrapper。
#
# 一个 GO = 一次 wrapper 调用：wrapper 内 Repeats 次独立 launch（每次 A=authority/B=client 两端、同一 argv、
# 同一 fixture arena、同一观察窗）。每个 launch 的原始证据在 native-r<k>/{A,B}/，analyzer 从该 launch
# 的 A/B 收据独立复算 3 个 case（baby/gold/death），三条关闭条件各自出 verdict。
# 本文件只做四件事：绑定身份（候选 DLL/记录/driver/analyzer SHA + argv）、静态守卫（barrier 不在 A-only 块、
# 无伪造入口/无血量写入）、按母版 tests/templates/launch-native-template.ps1 调用既有 runner（compile-only 不带
# 三旗/-LaunchGame）、调用 tests/analyze_advanced_dragun.py。
# 产品窗三旗（LaunchGame/UserAuthorizedLive/SaveProtectionWaived）全为 $true，并由
# tests/tools/check-launcher-binding.ps1 给出 authoritative 结论（extraKeys/duplicates/三旗/out 绝对/cand/etg=0）。
# 不改产品、不改夹具、不关票；跑游戏只有 prometheus。
#
# 失败分类（不静默重跑、不刷样本）：INVALID(*)=夹具/收据/入口本身不成立；FAIL_NATIVE=收据成立但判据不成立；
# PARTIAL(budget-truncated)=窗口预算到点，已跑部分保留并标 partial。
# 所有等待 >=300s 时每 5s 打一行诊断；failure 串一律带 INVALID(<step>:k=v,...)。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [string]$ProductPath = 'G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/EtgMultiplayerMod.dll',
    [string]$Out = '',
    [ValidateRange(5,240)][int]$Seconds = 180,
    [string]$Cases = 'all',
    [ValidateRange(1,5)][int]$Repeats = 2,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Motion',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 1200,
    [ValidateRange(60,1800)][int]$BudgetSeconds = 1200,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'INVALID(shell:needs=pwsh7)' }
$issue = 93
$instance = 'boss-presentation-advanced-dragun'
$testId = 'boss-presentation/advanced-dragun-gold'
$babyTestId = 'boss-presentation/baby-dragun-associated'
$project = Split-Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot ('projectile-instances\' + $instance + '.json')
$fixturePath = Join-Path $PSScriptRoot 'RealPlayBossPresentationAdvancedDragun.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_advanced_dragun.py'
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$bindingPath = Join-Path $PSScriptRoot 'tools\check-launcher-binding.ps1'
$templatePath = Join-Path $PSScriptRoot 'templates\launch-native-template.ps1'
foreach ($pair in @(@('instance record', $recordPath), @('driver', $fixturePath), @('analyzer', $analyzerPath),
        @('runner', $runnerPath), @('binding checker', $bindingPath), @('launcher template', $templatePath))) {
    if (-not (Test-Path -LiteralPath $pair[1] -PathType Leaf)) {
        throw ('INVALID(binding:missing=' + $pair[0] + ')')
    }
}
$recordHash = (Get-FileHash -LiteralPath $recordPath -Algorithm SHA256).Hash
$fixtureHash = (Get-FileHash -LiteralPath $fixturePath -Algorithm SHA256).Hash
$analyzerHash = (Get-FileHash -LiteralPath $analyzerPath -Algorithm SHA256).Hash
$wrapperHash = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
$covered = @($record.covered_test_ids)
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $testId -or
    $record.instance_id -cne $instance -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'tests/RealPlayBossPresentationAdvancedDragun.cs' -or
    $record.native_entry.wrapper -cne 'tests/test_boss_presentation_advanced_dragun_native.ps1' -or
    $covered -cnotcontains $babyTestId) {
    throw 'INVALID(record:admission-mismatch)'
}
if ([string]::IsNullOrWhiteSpace($Out)) { throw 'INVALID(out:missing)' }
if (-not [IO.Path]::IsPathRooted($Out)) { throw 'INVALID(out:not-absolute)' }
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'INVALID(candidate:missing)' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'INVALID(candidate:basename!=EtgMultiplayerMod.dll)'
}
$productPath = [IO.Path]::GetFullPath($ProductPath)
$productSha = (Get-FileHash -LiteralPath $productPath -Algorithm SHA256).Hash
$outRoot = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'INVALID(out:outside=build)'
}
if (-not $ValidateOnly -and (Test-Path -LiteralPath $outRoot)) {
    throw 'INVALID(out:exists)'
}
$launch = (-not $CompileOnly) -and (-not $ValidateOnly)
$caseSet = @('baby', 'gold', 'death')
if ($Cases -cne 'all') {
    $requested = @($Cases -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $unknown = @($requested | Where-Object { $caseSet -cnotcontains $_ })
    if ($unknown.Count -gt 0) { throw ('INVALID(cases:unknown=' + ($unknown -join '|') + ')') }
    $caseSet = $requested
}
$caseSetText = $caseSet -join ','

# 产品窗 splat：键集与母版一致，三旗必须逐字 $true（check-launcher-binding.ps1 直接读本文件文本）。
$splat = @{
    LaunchGame = $true
    UserAuthorizedLive = $true
    SaveProtectionWaived = $true
    ProductPath = $productPath
    OutputDirectory = $outRoot
    ProjectileInstance = $instance
    ProjectileInstanceArena = $true
    ProjectileObservation = $Observation
    ProjectileSeconds = $Seconds
    TimeoutSeconds = $TimeoutSeconds
    ProbeProfile = $Observation
    TeammateCapture = 'default'
    BossPresentationCases = $caseSetText
    BossPresentationRepeats = 1
    CameraView = 'room'
}

function Assert-PsAst {
    param([string]$path, [string]$label)
    $tokens = $null
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
    if ($null -ne $errors -and $errors.Count -gt 0) {
        throw ('INVALID(' + $label + '-ast:errors=' + $errors.Count + ')')
    }
}

# Static guard 1: every stage barrier must sit outside a role-only block; five labels must exist.
function Assert-BarrierGuard {
    $lines = [IO.File]::ReadAllLines($fixturePath)
    $depth = 0
    $roleDepth = -1
    $barriers = 0
    $labels = New-Object System.Collections.Generic.List[string]
    foreach ($line in $lines) {
        $trim = $line.Trim()
        if ($roleDepth -lt 0 -and $trim -match '^if \(role (==|!=) "A"\)') { $roleDepth = $depth }
        if ($trim -match 'BpAdStageBarrier\("([^"]+)"\)') {
            $barriers++
            $labels.Add($Matches[1])
            if ($roleDepth -ge 0 -and $depth -gt $roleDepth) {
                throw ('INVALID(barrier:inside-role=' + $Matches[1] + ')')
            }
        }
        $depth += ([regex]::Matches($line, '\{').Count - [regex]::Matches($line, '\}').Count)
        if ($roleDepth -ge 0 -and $depth -le $roleDepth) { $roleDepth = -1 }
    }
    if ($barriers -ne 6) { throw ('INVALID(barrier:count=' + $barriers + ')') }
    foreach ($label in @('ready', 'spawned', 'baby', 'gold', 'death', 'done')) {
        if (-not $labels.Contains($label)) { throw ('INVALID(barrier:missing=' + $label + ')') }
    }
    return $barriers
}

# Static guard 2: reach the authored native entries, never forge the conversion/health or spawn substitutes.
function Assert-NativeEntryGuard {
    $text = [IO.File]::ReadAllText($fixturePath)
    $codeLines = foreach ($line in [IO.File]::ReadAllLines($fixturePath)) {
        $cut = $line.IndexOf('//')
        if ($cut -ge 0) { $line.Substring(0, $cut) } else { $line }
    }
    $code = $codeLines -join [Environment]::NewLine
    $required = @(
        'AcquirePassiveItemPrefabDirectly(', 'MaybeConvertToGold(', 'ApplyDamage(',
        'RequestFixtureHealth()', 'AdvancedDraGunIntroDoer', 'AdvancedDraGunDeathController',
        'DragunCracktonMap', 'BabyDragunController', 'AdvancedDraGunPrefab',
        'DraGunRoomPlaceable', 'AddComponent<DraGunRoomPlaceable>',
        'UNCOVERED(product-gap:baby-dragun-merge-not-wired)',
        'UNCOVERED(product-gap:advanced-dragun-children-not-mirrored)',
        'UNCOVERED(product-gap:advanced-dragun-death-show-not-replayed)',
        'UNCOVERED(product-gap:client-boss-intro-gull-only)',
        'UNCOVERED(product-gap:companion-orbital-proxy-ondestroy-nre)',
        'UNCOVERED(fixture:dragun-death-bridge-not-simulated)',
        'UNCOVERED(fixture:dragun-room-placeables-absent)'
    )
    foreach ($needle in $required) {
        if (-not $text.Contains($needle)) { throw ('INVALID(native-entry:missing=' + $needle + ')') }
    }
    # The one approved component construction is the fixture room placeable; strip that exact literal before
    # the generic scans so any other AddComponent/Instantiate/visual forging still fails closed.
    $scan = $code.Replace('AddComponent<DraGunRoomPlaceable>', '')
    $forbidden = @(
        'ForceSetCurrentHealth(', 'SetHealthMaximum(', 'IsVulnerable =', 'HasConvertedBaby =',
        'AddComponent<', 'Instantiate(', 'GlobalSparksDoer', 'SpawnManager.SpawnVFX(', 'PlayVFX(',
        'MainCameraController.OverrideZoomScale =', 'BlockPitTiles(', 'DraGunRoomPlaceable('
    )
    foreach ($needle in $forbidden) {
        if ($scan.Contains($needle)) { throw ('INVALID(native-entry:forbidden=' + $needle + ')') }
    }
    return $required.Count
}

function Resolve-ArtifactPath {
    param([string]$cycleOut, [string]$peer, [string]$relative)
    $direct = Join-Path (Join-Path $cycleOut $peer) $relative
    $legacy = Join-Path (Join-Path (Join-Path $cycleOut 'native') $peer) $relative
    if (Test-Path -LiteralPath $direct -PathType Leaf) {
        return [pscustomobject]@{ path = $direct; kind = 'direct'; exists = $true; candidates = @($direct, $legacy) }
    }
    if (Test-Path -LiteralPath $legacy -PathType Leaf) {
        return [pscustomobject]@{ path = $legacy; kind = 'native'; exists = $true; candidates = @($direct, $legacy) }
    }
    return [pscustomobject]@{ path = $direct; kind = 'direct'; exists = $false; candidates = @($direct, $legacy) }
}

# Offline layout rehearsal (no game): canonical direct <run>/<role>, legacy <run>/native/<role> only as fallback.
# It resolves the runner's real write pattern and the analyzer's read pattern, and reports both candidate paths.
function Assert-LayoutProbe {
    param([string]$cycleOut)
    $expected = Join-Path (Join-Path $cycleOut 'A') 'receipts\receipt-baby.json'
    $legacy = Join-Path (Join-Path (Join-Path $cycleOut 'native') 'A') 'receipts\receipt-baby.json'
    $runnerText = [IO.File]::ReadAllText($runnerPath)
    $analyzerText = [IO.File]::ReadAllText($analyzerPath)
    $runnerDirect = [bool]($runnerText -match 'Join-Path\s+\$run\s+\$runtimeName')
    $runnerNative = [bool]($runnerText -match "Join-Path\s+\$run\s+'native'")
    $analyzerDirect = [bool]($analyzerText -match 'os\.path\.join\(launch, role')
    $analyzerNative = [bool]($analyzerText -match 'os\.path\.join\(launch, "native", role')
    $directExists = Test-Path -LiteralPath $expected -PathType Leaf
    $nativeExists = Test-Path -LiteralPath $legacy -PathType Leaf
    $resolved = if ($directExists) { $expected } elseif ($nativeExists) { $legacy } else { $expected }
    $probe = [ordered]@{
        expected = $expected; candidatePaths = @($expected, $legacy)
        directExists = $directExists; nativeExists = $nativeExists; resolved = $resolved
        runnerDirect = $runnerDirect; runnerNative = $runnerNative
        analyzerDirect = $analyzerDirect; analyzerNativeFallback = $analyzerNative
    }
    if ((-not $runnerDirect) -or $runnerNative -or (-not $analyzerDirect) -or (-not $analyzerNative) -or
        ($nativeExists -and (-not $directExists))) {
        throw ('INVALID(wrapper:layout-mismatch:expected=' + $expected + ',candidatePaths=' + $legacy + ')')
    }
    return $probe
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

# Runs the existing runner as a child pwsh with 5-second diagnostics (never a silent long wait) and a
# bounded budget guard. No fixed short deadline: the runner's own -TimeoutSeconds owns the window.
function Invoke-Runner {
    param([hashtable]$runnerArgs, [string]$label, [int]$guardSeconds)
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

$result = [ordered]@{
    schema = 1; issue = $issue; testId = $testId; babyTestId = $babyTestId; instance = $instance
    wrapper = 'tests/test_boss_presentation_advanced_dragun_native.ps1'
    driver = 'tests/RealPlayBossPresentationAdvancedDragun.cs'
    analyzer = 'tests/analyze_advanced_dragun.py'
    productPath = $productPath; productSha256 = $productSha
    instanceRecordSha256 = $recordHash; driverSha256 = $fixtureHash; analyzerSha256 = $analyzerHash
    wrapperSha256 = $wrapperHash
    seconds = $Seconds; cases = @($caseSet); repeats = $Repeats; observation = $Observation
    cameraView = 'room'; budgetSeconds = $BudgetSeconds; timeoutSeconds = $TimeoutSeconds
    launchRequested = $launch; compileOnly = [bool]$CompileOnly; validateOnly = [bool]$ValidateOnly
    status = 'INCOMPLETE'; classification = $null; repeatsRun = 0; truncated = $false
    receipts = @(); analyzerRun = $null; out = $outRoot
}
$previousSha = $env:ETGM_CANDIDATE_SHA
$previousPath = $env:ETGM_CANDIDATE_PATH
try {
    if ($ValidateOnly) {
        Assert-PsAst -path $PSCommandPath -label 'wrapper'
        Assert-PsAst -path $runnerPath -label 'runner'
        Assert-PsAst -path $bindingPath -label 'binding'
        Assert-PsAst -path $templatePath -label 'template'
        $result.barriers = Assert-BarrierGuard
        $result.nativeEntriesChecked = Assert-NativeEntryGuard
        $result.layoutProbe = Assert-LayoutProbe -cycleOut (Join-Path $outRoot 'native-r1')
        $bindingJson = & $bindingPath -Launcher $PSCommandPath -Runner $runnerPath -OutputDirectory $outRoot -Candidate $productPath -DryRun
        if ($LASTEXITCODE -ne 0) { throw ('INVALID(binding:exit=' + $LASTEXITCODE + ')') }
        $binding = $bindingJson | ConvertFrom-Json
        $result.binding = $binding
        if (@($binding.missingKeys).Count -ne 0) { throw ('INVALID(binding:missing=' + (@($binding.missingKeys) -join '|') + ')') }
        if (@($binding.extraKeys).Count -ne 0) { throw ('INVALID(binding:extra=' + (@($binding.extraKeys) -join '|') + ')') }
        if (@($binding.duplicateKeys).Count -ne 0) { throw ('INVALID(binding:duplicate=' + (@($binding.duplicateKeys) -join '|') + ')') }
        if (-not ($binding.launchGame -and $binding.userAuthorizedLive -and $binding.saveProtectionWaived)) {
            throw 'INVALID(binding:flags!=true,true,true)'
        }
        if (-not ([IO.Path]::IsPathRooted([string]$binding.outputDirectory))) {
            throw 'INVALID(binding:out-not-absolute)'
        }
        if ($binding.candidateSha256 -ne $productSha) { throw 'INVALID(binding:candidate-sha-mismatch)' }
        if ([int]$binding.etgProcesses -ne 0) { throw ('INVALID(binding:etg-processes=' + $binding.etgProcesses + ')') }
        $python = Resolve-Python
        if ($null -eq $python) { throw 'INVALID(python:missing)' }
        $selfOut = Join-Path ([IO.Path]::GetTempPath()) ('advanced-dragun-selftest-' + [guid]::NewGuid().ToString('N') + '.json')
        & $python $analyzerPath --self-test --json $selfOut
        if ($LASTEXITCODE -ne 0) { throw ('INVALID(analyzer-selftest:exit=' + $LASTEXITCODE + ')') }
        $result.analyzerSelfTest = Get-Content -LiteralPath $selfOut -Raw | ConvertFrom-Json
        Remove-Item -LiteralPath $selfOut -Force -ErrorAction SilentlyContinue
        $result.status = 'VALIDATION_OK'
        $result.classification = 'offline-only'
    }
    elseif ($CompileOnly) {
        Assert-PsAst -path $PSCommandPath -label 'wrapper'
        $result.barriers = Assert-BarrierGuard
        $result.nativeEntriesChecked = Assert-NativeEntryGuard
        $compileArgs = @{
            ProductPath = $productPath; OutputDirectory = $outRoot
            ProjectileInstance = $instance; ProjectileInstanceArena = $true
            ProjectileObservation = $Observation; ProjectileSeconds = $Seconds
            ProjectileFrameRate = 60; CameraView = 'room'; RoleCount = 2; DifferentCharacters = $true
            ClockSource = 'product'; GraphicsBackend = 'native'; GraphicsThreading = 'default'
            ScreenshotCapture = 'unity'; TimeoutSeconds = $TimeoutSeconds
            ProbeProfile = $Observation; TeammateCapture = 'default'
            BossPresentationCases = $caseSetText; BossPresentationRepeats = 1
        }
        $result.runnerExit = Invoke-Runner -runnerArgs $compileArgs -label 'compile' -guardSeconds $BudgetSeconds
        if ($result.runnerExit -isnot [int]) {
            throw ('INVALID(wrapper:runner-exit-type=compile:' + $result.runnerExit.GetType().Name + ')')
        }
        $compiled = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $compiled; exists = (Test-Path -LiteralPath $compiled -PathType Leaf) }
        if (Test-Path -LiteralPath $compiled -PathType Leaf) {
            $result.status = 'COMPILE_OK'; $result.classification = 'offline-only'
        }
        else {
            $result.status = ('INVALID(compile:runner-exit=' + $result.runnerExit + ')')
            $result.classification = $result.status
        }
    }
    else {
        $env:ETGM_CANDIDATE_SHA = $productSha
        $env:ETGM_CANDIDATE_PATH = $productPath
        $deadline = (Get-Date).AddSeconds($BudgetSeconds)
        $python = Resolve-Python
        if ($null -eq $python) { throw 'INVALID(python:missing)' }
        for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
            $remaining = [int][math]::Floor(($deadline - (Get-Date)).TotalSeconds)
            if ($remaining -lt 150) { $result.truncated = $true; break }
            $perTimeout = [math]::Min($TimeoutSeconds, $remaining - 60)
            if ($perTimeout -lt 60) { $result.truncated = $true; break }
            $cycleOut = Join-Path $outRoot ('native-r' + $cycle)
            $runArgs = @{}
            foreach ($key in $splat.Keys) { $runArgs[$key] = $splat[$key] }
            $runArgs.OutputDirectory = $cycleOut
            $runArgs.TimeoutSeconds = $perTimeout
            $runArgs.BossPresentationCases = $caseSetText
            $runArgs.BossPresentationRepeats = 1
            $runnerExit = Invoke-Runner -runnerArgs $runArgs -label ('native-r' + $cycle) -guardSeconds ($perTimeout + 120)
            if ($runnerExit -isnot [int]) {
                throw ('INVALID(wrapper:runner-exit-type=native:' + $runnerExit.GetType().Name + ')')
            }
            $repeat = [ordered]@{ cycle = $cycle; out = $cycleOut; runnerExit = $runnerExit; status = 'INCOMPLETE'; cases = @($caseSet) }
            $result.repeatsRun = $cycle
            if ($runnerExit -ne 0) {
                $repeat.status = ('INVALID(runner-exit:' + $runnerExit + ')')
                $result.receipts += $repeat
                $result.status = $repeat.status
                break
            }
            $missing = @()
            $resolvedKinds = @()
            foreach ($peer in @('A', 'B')) {
                foreach ($name in $caseSet) {
                    $found = Resolve-ArtifactPath -cycleOut $cycleOut -peer $peer -relative ('receipts\receipt-' + $name + '.json')
                    if ($found.kind -eq 'native') { $resolvedKinds += ($peer + '/' + $name + '=native') }
                    if (-not $found.exists) { $missing += ($peer + '/' + $name) }
                }
            }
            if ($resolvedKinds.Count -gt 0) { $repeat.nativeFallback = @($resolvedKinds) }
            if ($missing.Count -gt 0) {
                $repeat.status = ('INVALID(missing-receipt:' + ($missing -join '|') + ')')
                $repeat.missing = $missing
                $result.receipts += $repeat
                $result.status = $repeat.status
                break
            }
            $analysisJson = Join-Path $cycleOut 'analysis\summary.json'
            $analysisCsv = Join-Path $cycleOut 'analysis\summary.csv'
            & $python $analyzerPath $cycleOut --cases $caseSetText --json $analysisJson --csv $analysisCsv
            $analyzerExit = $LASTEXITCODE
            $repeat.analyzerExit = $analyzerExit
            $repeat.analysis = $analysisJson
            $repeat.status = if ($analyzerExit -eq 0) { 'PASS' } elseif ($analyzerExit -eq 1) { 'FAIL_NATIVE' } else { ('INVALID(analysis:' + $analyzerExit + ')') }
            $result.receipts += $repeat
            $result.analyzerRun = [ordered]@{ exit = $analyzerExit; json = $analysisJson; csv = $analysisCsv }
            if ($analyzerExit -eq 1) {
                if ($result.status -ne 'PARTIAL(budget-truncated)') { $result.status = 'FAIL_NATIVE' }
            }
            elseif ($analyzerExit -ne 0) { $result.status = $repeat.status; break }
        }
        if ($result.truncated) { $result.status = 'PARTIAL(budget-truncated)' }
        elseif ($result.status -eq 'INCOMPLETE') { $result.status = 'PASS' }
        $result.classification = $result.status
    }
}
catch {
    $result.status = $_.Exception.Message
    $result.classification = 'INVALID'
}
finally {
    $env:ETGM_CANDIDATE_SHA = $previousSha
    $env:ETGM_CANDIDATE_PATH = $previousPath
    # ValidateOnly must never create the target out directory: #92 hit the fresh-out guard because a prior
    # validate run left out/result.json behind. The validation receipt goes to a scratch temp file instead.
    if ($ValidateOnly) {
        $jsonOut = Join-Path ([IO.Path]::GetTempPath()) ('advanced-dragun-validate-' + [guid]::NewGuid().ToString('N') + '.json')
        $result.validateResultPath = $jsonOut
    }
    else {
        if ("$($result.status)" -match 'DIAG') {
            throw 'INVALID(wrapper:runner-exit-contaminated-in-status)'
        }
        $jsonOut = Join-Path $outRoot 'result.json'
    }
    try {
        $parent = Split-Path $jsonOut -Parent
        if (-not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent -Force }
        $result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $jsonOut -Encoding utf8
        if ($ValidateOnly) { Write-Output ('VALIDATE_RESULT ' + $jsonOut) }
    }
    catch { Write-Warning ('Could not write result.json: ' + $_.Exception.Message) }
}
if ($result.status -eq 'VALIDATION_OK' -or $result.status -eq 'COMPILE_OK') { exit 0 }
if ($result.status -eq 'PASS') { exit 0 }
if ($result.status -eq 'FAIL_NATIVE' -or $result.status -eq 'PARTIAL(budget-truncated)') { exit 1 }
exit 2
