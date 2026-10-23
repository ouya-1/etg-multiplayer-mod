param([string]$Out = '')
# tests/test_phase_trace_offline.ps1
# #302 phase-trace 离线门（无游戏/无 Unity）：编译 RealPlayFramePhase.cs + PhaseTraceTests.cs，
# 跑关态零开销/开态打点/行数学/分类/缺 render 负控，再合成 TSV 跑 analyze_phase_trace.ps1。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path $project -Parent
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $project ('build/lane-302/offline-' + $stamp) }
if (Test-Path -LiteralPath $run) { throw "Refusing to overwrite offline evidence: $run" }
$work = Join-Path $run 'work'
$fixtures = Join-Path $run 'fixtures'
$null = New-Item -ItemType Directory -Path $work, $fixtures -Force
$invariant = [Globalization.CultureInfo]::InvariantCulture
$tab = [string][char]9
$checks = 0
$receipt = [ordered]@{
    schema = 1; kind = 'phase-trace-offline'; generatedAt = (Get-Date).ToString('o'); run = $run
    status = 'INCOMPLETE'; nativeExecution = $false; productAcceptance = $false
    boundary = 'Offline compile + stub Harmony + synthesized TSV fixtures; no Unity, no game, no product DLL, no native run.'
}
function Assert-True([bool]$Condition, [string]$Message) {
    $script:checks++
    if (-not $Condition) { throw "ASSERT-FAILED $Message" }
    Write-Output "ASSERT-OK $Message"
}
function Get-Identity([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return [ordered]@{ path = $Path; bytes = (Get-Item -LiteralPath $Path).Length; sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
}
function New-Row([int]$Frame,[double]$Total,[double]$Update,[double]$Mod,[double]$ModOverlap,[double]$Other,
    [double]$ProbeLate,[double]$Pre,[double]$Render,[double]$PostGap,[double]$Unaccounted,[double]$Compute,
    [int]$Gc0,[string]$GcPhase,[int]$Gc1,[long]$Heap,[double]$Delta,[int]$Loading,[int]$Long,[string]$MaxPhase,[string]$Classify,
    [double]$RenderPresent,[double]$FrameEndGap,[double]$CpuUser,[double]$CpuKernel,[double]$WallMinusCpu,[int]$PageFaults,
    [double]$MainUser,[double]$MainKernel,[int]$EnemyProj,[int]$PlayerProj,[int]$OtherProj,[double]$ModAllocKb,[double]$IoReadKb,[double]$IoWriteKb,[double]$WorkingSetMb,[double]$NearestPx,[int]$Within64,[int]$ScenarioActive,[int]$ScenarioTick,[int]$ArmId,[int]$HitDamage,[int]$HitDie,[int]$HitNear,[int]$HitPost) {
    return @($Frame, $Total.ToString('F3',$invariant), $Total.ToString('F3',$invariant), $Update.ToString('F3',$invariant),
        $Mod.ToString('F3',$invariant), $ModOverlap.ToString('F3',$invariant), $Other.ToString('F3',$invariant),
        $ProbeLate.ToString('F3',$invariant), $Pre.ToString('F3',$invariant), $Render.ToString('F3',$invariant),
        '-1', $PostGap.ToString('F3',$invariant), $Unaccounted.ToString('F3',$invariant), $Compute.ToString('F3',$invariant),
        $Gc0, $GcPhase, $Gc1, $Heap, $Delta.ToString('F3',$invariant), $Loading, $Long, $MaxPhase, $Classify,
        $RenderPresent.ToString('F3',$invariant), $FrameEndGap.ToString('F3',$invariant),
        $CpuUser.ToString('F3',$invariant), $CpuKernel.ToString('F3',$invariant), $WallMinusCpu.ToString('F3',$invariant), $PageFaults,
        $MainUser.ToString('F3',$invariant), $MainKernel.ToString('F3',$invariant), $EnemyProj, $PlayerProj, $OtherProj,
        $ModAllocKb.ToString('F3',$invariant), $IoReadKb.ToString('F3',$invariant), $IoWriteKb.ToString('F3',$invariant),
        $WorkingSetMb.ToString('F3',$invariant), $NearestPx.ToString('F3',$invariant), $Within64, $ScenarioActive, $ScenarioTick,
        $ArmId, $HitDamage, $HitDie, $HitNear, $HitPost) -join $tab
}
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $phaseSource = Join-Path $PSScriptRoot 'RealPlayFramePhase.cs'
    $testsSource = Join-Path $PSScriptRoot 'PhaseTraceTests.cs'
    $analyzer = Join-Path $PSScriptRoot 'analyze_phase_trace.ps1'
    $core = Join-Path $game 'BepInEx/core'
    $harmony = Join-Path $core '0Harmony.dll'
    foreach ($required in @($csc, $phaseSource, $testsSource, $analyzer, $harmony)) {
        if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Required offline input missing: $required" }
    }
    foreach ($name in @('0Harmony.dll','Mono.Cecil.dll','Mono.Cecil.Mdb.dll','Mono.Cecil.Pdb.dll','Mono.Cecil.Rocks.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll','HarmonyXInterop.dll')) {
        $source = Join-Path $core $name
        if (Test-Path -LiteralPath $source -PathType Leaf) { Copy-Item -LiteralPath $source -Destination $work }
    }
    $exe = Join-Path $work 'phase-trace-tests.exe'
    $compileArgs = @('-nologo','-langversion:5','-target:exe',("-out:$exe"),("-r:" + (Join-Path $work '0Harmony.dll')),$phaseSource,$testsSource)
    $compileOut = @(& $csc @compileArgs 2>&1)
    $compileExit = $LASTEXITCODE
    $compileOut | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { throw "Compilation failed: $run\compile.log" }
    $receipt.inputs = @((Get-Identity $phaseSource),(Get-Identity $testsSource),(Get-Identity (Join-Path $PSScriptRoot 'test_phase_trace_offline.ps1')),(Get-Identity $analyzer),(Get-Identity $harmony))
    $receipt.compile = [ordered]@{ exit = $compileExit; executable = (Get-Identity $exe) }

    $data = Join-Path $run 'testdata'
    $testsOut = @(& $exe $data 2>&1)
    $testsExit = $LASTEXITCODE
    $testsOut | Set-Content -LiteralPath (Join-Path $run 'tests.log') -Encoding utf8NoBOM
    $summaryLine = @($testsOut | Where-Object { $_ -match '^PHASE-TRACE-TESTS cases=(\d+) failures=(\d+)$' })
    Assert-True ($testsExit -eq 0) 'unit tests exit 0'
    Assert-True ($summaryLine.Count -eq 1) 'unit tests summary line present'
    $cases = [int]([regex]::Match($summaryLine[0], 'cases=(\d+)').Groups[1].Value)
    $failures = [int]([regex]::Match($summaryLine[0], 'failures=(\d+)').Groups[1].Value)
    $passLines = @($testsOut | Where-Object { $_ -match '^PASS ' })
    Assert-True ($failures -eq 0) 'unit tests failures=0'
    Assert-True ($cases -ge 50) 'unit tests cases >= 50'
    Assert-True ($passLines.Count -eq $cases) 'PASS line count equals case count'
    $offDir = Join-Path $data 'off'
    $offFiles = if (Test-Path -LiteralPath $offDir) { @(Get-ChildItem -LiteralPath $offDir -File -Force).Count } else { 0 }
    Assert-True ($offFiles -eq 0) 'off-state creates zero files'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS off-zero-gc-reads$' }).Count -eq 1) 'off-state reads zero GC counters'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS on-status-wait-proxy$' }).Count -eq 1) 'status waitProxy present'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS wait-sum-total$' }).Count -eq 1) 'phasesSum+unaccounted≈total'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS cpu-real-self-process-positive$' }).Count -eq 1) 'real GetProcessTimes returns positive CPU'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS page-real-non-negative$' }).Count -eq 1) 'real GetProcessMemoryInfo returns non-negative page faults'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS main-real-self-thread-positive$' }).Count -eq 1) 'real GetThreadTimes returns positive main-thread CPU'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS proj-mirror-sum$' }).Count -eq 1) 'projectile columns sum to traversed total'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS proj-mirror-other-null-and-other-actor$' }).Count -eq 1) 'null/other owners counted in otherProjectiles'
    Assert-True (@($testsOut | Where-Object { $_ -match '^PASS mod-alloc-negative-kb' }).Count -eq 1) 'negative mod allocation keeps sign'
    $receipt.unitTests = [ordered]@{ cases = $cases; failures = $failures; exit = $testsExit; offFiles = $offFiles }

    $rowsTsv = Join-Path (Join-Path $data 'rows') 'phase-trace.tsv'
    Assert-True (Test-Path -LiteralPath $rowsTsv) 'row fixture tsv exists'
    $headerLine = (Get-Content -LiteralPath $rowsTsv -TotalCount 1)
    $header = $headerLine.Split([char]9)
    Assert-True ($header.Count -eq 47) 'tsv header has 47 columns'
    Assert-True (($header[23] -eq 'renderPresentMs') -and ($header[24] -eq 'frameEndGapMs')) 'tsv appends renderPresentMs/frameEndGapMs'
    Assert-True (($header[25] -eq 'cpuUserMs') -and ($header[26] -eq 'cpuKernelMs') -and ($header[27] -eq 'wallMinusCpuMs')) 'tsv appends cpuUser/cpuKernel/wallMinusCpu'
    Assert-True ($header[28] -eq 'pageFaults') 'tsv appends pageFaults'
    Assert-True (($header[29] -eq 'mainCpuUserMs') -and ($header[30] -eq 'mainCpuKernelMs')) 'tsv appends mainCpuUser/mainCpuKernel'
    Assert-True (($header[31] -eq 'enemyProjectiles') -and ($header[32] -eq 'playerProjectiles') -and ($header[33] -eq 'otherProjectiles')) 'tsv appends enemy/player/otherProjectiles'
    Assert-True ($header[34] -eq 'modAllocKb') 'tsv appends modAllocKb'
    Assert-True (($header[35] -eq 'ioReadKb') -and ($header[36] -eq 'ioWriteKb') -and ($header[37] -eq 'workingSetMb')) 'tsv appends ioRead/ioWrite/workingSet'
    Assert-True (($header[38] -eq 'nearestEnemyProjDistPx') -and ($header[39] -eq 'enemyProjWithin64px')) 'tsv appends nearestEnemyProjDistPx/enemyProjWithin64px'
    Assert-True (($header[40] -eq 'scenarioActive') -and ($header[41] -eq 'scenarioTick')) 'tsv appends scenarioActive/scenarioTick'
    Assert-True (($header[42] -eq 'armId') -and ($header[43] -eq 'hitDamageCalls') -and ($header[44] -eq 'hitEnemyDieInAir')) 'tsv appends armId/hitDamageCalls/hitEnemyDieInAir'
    Assert-True (($header[45] -eq 'hitEnemyDieInAirNear64') -and ($header[46] -eq 'hitPostEvents')) 'tsv appends hitEnemyDieInAirNear64/hitPostEvents'
    Assert-True ($header -contains 'frameGapWaitMs') 'tsv header keeps frameGapWaitMs'

    $longDir = Join-Path $fixtures 'long'
    $null = New-Item -ItemType Directory -Path (Join-Path $longDir 'B') -Force
    $rows = [Collections.Generic.List[string]]::new()
    $rows.Add($headerLine)
    $rows.Add((New-Row 10 33.3 20 0 0 8 2 1 0.5 0.5 1.8 31.5 0 '' 0 1000 33.0 0 0 'update' 'compute-suspected' 2.0 1.0 2.0 0.5 30.8 120 2.0 0.5 7 12 3 1.5 64 8 512 45.5 2 1 3 1 12 6 2 9))
    $rows.Add((New-Row 11 150.0 120 0 0 15 5 4 3 1 3.0 147.0 1 'update' 0 1100 33.0 0 1 'update' 'compute-suspected' 3.0 2.0 20.0 5.0 125.0 800 20.0 5.0 30 45 5 12.5 128 16 768 120.0 0 0 0 1 20 9 3 15))
    $rows.Add((New-Row 12 140.0 5 0 0 2 2 1 0.5 0 129.5 10.5 0 '' 0 1200 33.0 0 1 'unaccounted' 'waiting-suspected' 80.0 60.0 2.0 0.5 57.5 300 2.0 0.5 12 3 1 2.0 32 4 640 30.0 3 0 0 0 4 2 1 6))
    $rows.Add((New-Row 13 130.0 10 0 0 3 2 60 40 5 15.0 115.0 0 '' 0 1300 33.0 0 1 'preRender' 'render-submit-suspected' 70.0 5.0 3.0 1.0 56.0 500 3.0 1.0 40 2 2 8.0 256 32 900 88.0 0 0 0 1 16 8 4 12))
    $rows.Add((New-Row 9 500.0 0 0 0 0 0 0 0 0 500.0 0.0 0 '' 0 900 33.0 1 0 'unaccounted' 'waiting-suspected' -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1))
    [IO.File]::WriteAllLines((Join-Path $longDir 'B/phase-trace.tsv'), $rows, [Text.UTF8Encoding]::new($false))
    $statusLong = @{ schema = 1; state = 'probe-close'; uncovered = @('UNCOVERED(frame-gap-not-separable)','UNCOVERED(fixed-step-boundary)'); env = @{ ETGM_PHASE_TRACE = '1' }; targets = @{ gameManagerUpdate = 'GameManager.InvariantUpdate()' } }
    $statusLong | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $longDir 'B/phase-trace-status.json') -Encoding utf8NoBOM

    $longSummary = Join-Path $fixtures 'long-summary'
    $analysisOut = @(& $analyzer -Run (Join-Path $longDir 'B') -Out $longSummary 2>&1)
    Assert-True ($LASTEXITCODE -eq 0) 'analyzer long exit 0'
    $summaryPath = Join-Path $longSummary 'summary.json'
    $mdPath = Join-Path $longSummary 'summary.md'
    Assert-True (Test-Path -LiteralPath $summaryPath) 'summary.json exists'
    Assert-True (Test-Path -LiteralPath $mdPath) 'summary.md exists'
    $summary = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
    Assert-True ($summary.status -eq 'COLLECTED') ('long summary status COLLECTED, got ' + $summary.status)
    Assert-True ($summary.rows -eq 5) 'long rows=5'
    Assert-True ($summary.gameplayRows -eq 4 -and $summary.loadingRows -eq 1) 'loading rows excluded from stats'
    Assert-True ($summary.longFrames.count -eq 3) 'long frames (>100ms) = 3'
    Assert-True (@($summary.longFrames.topPhases).Count -eq 3) 'long-frame TOP3 present'
    Assert-True (@($summary.longFrames.topPhases | Where-Object { $_.phase -eq 'update' }).Count -eq 1) 'TOP3 includes update'
    Assert-True ($summary.longFrames.classifyCounts.'render-submit-suspected' -ge 1) 'classify covers render-submit-suspected'
    Assert-True ($null -ne $summary.phases.updateMs.p50 -and $null -ne $summary.phases.updateMs.p95 -and $null -ne $summary.phases.updateMs.max) 'p50/p95/max present for updateMs'
    Assert-True ($summary.checks.rowsHaveHeaderColumns -eq $true) 'rows have header column count'
    Assert-True ($summary.checks.headerColumns -eq 47) 'summary headerColumns = 47'
    Assert-True ($null -ne $summary.phases.renderPresentMs.p50 -and $null -ne $summary.phases.frameEndGapMs.p50) 'p50 present for renderPresentMs/frameEndGapMs'
    Assert-True ($null -ne $summary.phases.cpuUserMs.p50 -and $null -ne $summary.phases.wallMinusCpuMs.p50) 'p50 present for cpuUserMs/wallMinusCpuMs'
    Assert-True ($null -ne $summary.phases.mainCpuUserMs.p50 -and $null -ne $summary.phases.mainCpuKernelMs.p50) 'p50 present for mainCpuUserMs/mainCpuKernelMs'
    Assert-True ($null -ne $summary.phases.enemyProjectiles.p50 -and $null -ne $summary.phases.playerProjectiles.p50 -and $null -ne $summary.phases.otherProjectiles.p50) 'p50 present for enemy/player/otherProjectiles'
    Assert-True ($null -ne $summary.phases.modAllocKb.p50) 'p50 present for modAllocKb'
    Assert-True ($null -ne $summary.phases.ioReadKb.p50 -and $null -ne $summary.phases.ioWriteKb.p50 -and $null -ne $summary.phases.workingSetMb.p50) 'p50 present for io/workingSet columns'
    Assert-True ($null -ne $summary.phases.nearestEnemyProjDistPx.p50 -and $null -ne $summary.phases.enemyProjWithin64px.p50) 'p50 present for proximity columns'
    Assert-True ($null -ne $summary.phases.scenarioActive.p50 -and $null -ne $summary.phases.scenarioTick.p50) 'p50 present for scenario columns'
    Assert-True ($null -ne $summary.phases.armId.p50 -and $null -ne $summary.phases.hitDamageCalls.p50) 'p50 present for armId/hitDamageCalls columns'
    Assert-True ($null -ne $summary.phases.hitEnemyDieInAir.p50 -and $null -ne $summary.phases.hitEnemyDieInAirNear64.p50 -and $null -ne $summary.phases.hitPostEvents.p50) 'p50 present for hit trace columns'
    Assert-True ($summary.phases.hitPostEvents.count -eq 4) 'hit columns parsed on 4 gameplay rows (loading row excluded)'
    Assert-True ($summary.cpu.externalStallSuspected -ge 1) 'long frames list external-stall-suspected'
    Assert-True ($summary.checks.frameGapAlwaysMinusOne -eq $true) 'frameGapWaitMs always -1'
    Assert-True ([double]$summary.checks.maxPhaseSumDeltaMs -le 1.0) 'phasesSum+unaccounted <= 1ms'
    Assert-True ($summary.productAcceptance -eq $false) 'productAcceptance=false'
    Assert-True ((Get-Content -LiteralPath $mdPath -Raw).Contains('p50')) 'summary.md contains p50'

    $shortDir = Join-Path $fixtures 'short'
    $null = New-Item -ItemType Directory -Path (Join-Path $shortDir 'B') -Force
    $shortRows = [Collections.Generic.List[string]]::new()
    $shortRows.Add($headerLine)
    $shortRows.Add((New-Row 20 33.0 20 0 0 8 2 1 0.5 0.5 1.0 31.5 0 '' 0 1000 33.0 0 0 'update' 'compute-suspected' 1.0 0.5 5.0 1.0 24.0 50 5.0 1.0 4 8 2 0.5 16 2 480 12.0 4 0 0 0 1 0 0 2))
    $shortRows.Add((New-Row 21 30.0 18 0 0 6 2 1 0.5 0.5 2.0 27.5 0 '' 0 1000 33.0 0 0 'update' 'compute-suspected' 1.0 0.5 5.0 1.0 24.0 50 5.0 1.0 4 8 2 0.5 16 2 480 12.0 4 0 0 1 2 1 0 3))
    [IO.File]::WriteAllLines((Join-Path $shortDir 'B/phase-trace.tsv'), $shortRows, [Text.UTF8Encoding]::new($false))
    $shortSummary = Join-Path $fixtures 'short-summary'
    $null = & $analyzer -Run (Join-Path $shortDir 'B') -Out $shortSummary 2>&1
    $shortJson = Get-Content -LiteralPath (Join-Path $shortSummary 'summary.json') -Raw | ConvertFrom-Json
    Assert-True ($shortJson.status -eq 'UNCOVERED(no-long-frame)') ('short summary UNCOVERED(no-long-frame), got ' + $shortJson.status)
    Assert-True ($shortJson.longFrames.count -eq 0) 'short longFrames=0'

    # Missing frame-update boundary: unaccounted must be split out and never counted as waiting.
    $noBoundDir = Join-Path $fixtures 'no-boundary'
    $null = New-Item -ItemType Directory -Path (Join-Path $noBoundDir 'B') -Force
    Copy-Item -LiteralPath (Join-Path $longDir 'B/phase-trace.tsv') -Destination (Join-Path $noBoundDir 'B/phase-trace.tsv')
    $statusNoBound = @{ schema = 1; state = 'probe-close'; uncovered = @('UNCOVERED(invariant-update-boundary)','UNCOVERED(fixed-step-boundary)','UNCOVERED(frame-gap-not-separable)'); env = @{ ETGM_PHASE_TRACE = '1' }; targets = @{ gameManagerUpdate = 'missing:InvariantUpdate,Update,DoUpdate,Tick'; fixedUpdate = 'missing:FixedUpdate'; pluginUpdate = 'found:EtgMultiplayerPlugin.Update()' } }
    $statusNoBound | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $noBoundDir 'B/phase-trace-status.json') -Encoding utf8NoBOM
    $noBoundSummary = Join-Path $fixtures 'no-boundary-summary'
    $null = & $analyzer -Run (Join-Path $noBoundDir 'B') -Out $noBoundSummary 2>&1
    $nb = Get-Content -LiteralPath (Join-Path $noBoundSummary 'summary.json') -Raw | ConvertFrom-Json
    Assert-True ($nb.noUpdateBoundary -eq $true) 'no-boundary summary noUpdateBoundary=true'
    Assert-True ($nb.longFrames.waitingSuppressed -eq $true) 'no-boundary waitingSuppressed=true'
    Assert-True ($nb.longFrames.classifyCounts.'waiting-suspected' -eq 0) 'no-boundary waiting-suspected=0'
    Assert-True ($nb.longFrames.classifyCounts.'unaccounted-no-boundary' -ge 1) 'no-boundary counts unaccounted-no-boundary'
    Assert-True ($nb.phases.unaccountedNoUpdateBoundary.count -gt 0) 'no-boundary exposes unaccountedNoUpdateBoundary stats'
    Assert-True ((@($nb.uncovered) -contains 'UNCOVERED(invariant-update-boundary)')) 'no-boundary uncovered listed'
    Assert-True ((Get-Content -LiteralPath (Join-Path $noBoundSummary 'summary.md') -Raw).Contains('UNCOVERED(invariant-update-boundary)')) 'no-boundary md states gap'

    $receipt.analyzer = [ordered]@{ longStatus = $summary.status; shortStatus = $shortJson.status; summarySha256 = (Get-FileHash -LiteralPath $summaryPath -Algorithm SHA256).Hash }
    $receipt.checks = $checks
    $receipt.status = 'PASS_OFFLINE_NOT_NATIVE'
}
catch {
    $receipt.status = 'FAIL'
    $receipt.failure = $_.Exception.Message
    $receipt.checks = $checks
    Write-Output ('PHASE-TRACE-OFFLINE FAILED: ' + $_.Exception.Message)
}
finally {
    $receiptPath = Join-Path $run 'offline-receipt.json'
    $receipt | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $receiptPath -Encoding utf8NoBOM
    if ($receipt.status -eq 'PASS_OFFLINE_NOT_NATIVE') {
        Write-Output ('PHASE-TRACE-OFFLINE PASS cases=' + $receipt.unitTests.cases + ' failures=0 out=' + $run)
    }
}
if ($receipt.status -ne 'PASS_OFFLINE_NOT_NATIVE') { exit 1 }
exit 0
