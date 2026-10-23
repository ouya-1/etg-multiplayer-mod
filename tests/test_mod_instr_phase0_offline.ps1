param(
    [string]$Out = ''
)
# tests/test_mod_instr_phase0_offline.ps1
# #302 Phase 0 离线门（无游戏进程）：编译 RealPlayModInstrumentation.cs + ModInstrumentationTests.cs，
# 跑 ledger 全用例 + bench + §6.9 summary fixture，输出 offline-receipt.json。
# 口径：build/lane-stutter/PLAN-MOD-INSTR-PHASE0.md §6。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path $project -Parent
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $project ('build/lane-stutter/mod-instr-offline-' + $stamp) }
if (Test-Path -LiteralPath $run) { throw "Refusing to overwrite offline evidence: $run" }
$null = New-Item -ItemType Directory -Path $run -Force
$work = Join-Path $run 'work'
$fixtures = Join-Path $run 'fixtures'
$null = New-Item -ItemType Directory -Path $work, $fixtures -Force
$invariant = [Globalization.CultureInfo]::InvariantCulture
$tab = [string][char]9
$nl = [string][char]10
$checks = 0
$fixtureCases = [Collections.Generic.List[object]]::new()
$receipt = [ordered]@{
    schema = 1
    kind = 'mod-instr-phase0-offline'
    generatedAt = (Get-Date).ToString('o')
    run = $run
    status = 'INCOMPLETE'
    nativeExecution = $false
    gameProcesses = $false
    boundary = 'Offline compile + fixture-only: Harmony is loaded to transform stub types; no Unity, no game, no product DLL, no network. The summary fixtures are synthesized inputs for the analyzer, not native evidence.'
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
function New-Fixture {
    param(
        [Parameter(Mandatory)][string]$Root,
        [double]$OnDeltaMs = 20.2,
        [int]$LongFrames = 0,
        [switch]$MissingInstrFrames,
        [switch]$NoPlayerLog
    )
    if (Test-Path -LiteralPath $Root) { Remove-Item -LiteralPath $Root -Recurse -Force }
    $roleDir = Join-Path $Root 'B'
    $null = New-Item -ItemType Directory -Path $roleDir -Force
    $ftLines = [Collections.Generic.List[string]]::new()
    $ftLines.Add((@('seconds','deltaMs','frame','loading','wallClock','clockText','gc0','gc1','gc2','heapBytes','heapSizeBytes') -join $tab))
    $miLines = [Collections.Generic.List[string]]::new()
    $header = @('frame','seconds','gameplaySeconds','role','segment','instrOn','sampled','sendCalls','sendSelfUs','trySendCalls','trySendSelfUs','recvCalls','recvSelfUs','nestedSendInRecvUs','offThreadCalls','skippedCalls','boundary')
    $miLines.Add($header -join $tab)
    $longAt = @{}
    if ($LongFrames -ge 1) { $longAt[40] = 60.0 }
    if ($LongFrames -ge 2) { $longAt[100] = 70.0 }
    for ($n = 1; $n -le 120; $n++) {
        $active = $n - 1
        $segment = [Math]::Floor($active / 30)
        $on = ($segment % 2) -eq 1
        $seconds = $n
        $delta = if ($on) { $OnDeltaMs } else { 20.0 }
        if ($longAt.ContainsKey($n)) { $seconds = $n - 0.5; $delta = $longAt[$n] }
        $heap = 1000000 + $n * 4096
        if ($n -eq 10) { $heap = 900000 }
        $ftLines.Add((@($seconds.ToString('F3', $invariant), $delta.ToString('F3', $invariant), $n, 'False', 'w', 'c', 0, 0, 0, $heap, 0) -join $tab))
        $boundary = if ($n -in @(31, 61, 91)) { 1 } else { 0 }
        $sendCalls = if ($on) { 10 } else { 0 }
        $sendSelfUs = if ($on) { '100.000' } else { '0.000' }
        $miLines.Add((@($n, $n.ToString('F3', $invariant), $active.ToString('F3', $invariant), 'B', $segment,
            $(if ($on) { 1 } else { 0 }), 1, $sendCalls, $sendSelfUs, 0, '0.000', 0, '0.000', '0.000', 0, 0, $boundary) -join $tab))
    }
    [IO.File]::WriteAllLines((Join-Path $roleDir 'frame-times.tsv'), $ftLines, [Text.UTF8Encoding]::new($false))
    if (-not $MissingInstrFrames) {
        [IO.File]::WriteAllLines((Join-Path $roleDir 'mod-instr-frames.tsv'), $miLines, [Text.UTF8Encoding]::new($false))
    }
    $segments = @(
        [ordered]@{ index = 0; state = 'off'; fromSeconds = 0.0; toSeconds = 30.0; frames = 30 },
        [ordered]@{ index = 1; state = 'on'; fromSeconds = 30.0; toSeconds = 60.0; frames = 30 },
        [ordered]@{ index = 2; state = 'off'; fromSeconds = 60.0; toSeconds = 90.0; frames = 30 },
        [ordered]@{ index = 3; state = 'on'; fromSeconds = 90.0; toSeconds = 120.0; frames = 30 }
    )
    $status = [ordered]@{
        schema = 1; instrumented = $true; productAcceptance = $false; status = 'COLLECTED'
        statusText = 'COLLECTED'; reason = $null; role = 'B'; installAtSeconds = 0.0; firstReadySeconds = 1.0
        closeReason = 'probe-close'
        env = [ordered]@{ ETGM_MOD_INSTR = '1'; ETGM_MOD_INSTR_ROLE = 'B'; ETGM_MOD_INSTR_SEGMENT_SECONDS = '30'; ETGM_MOD_INSTR_STRIDE = '1'; samplingRate = 1.0 }
        targets = [ordered]@{ SendTo = [ordered]@{ found = $true; signature = 'SendResult SendTo(Byte[], PeerHandle)' }; TrySendTo = [ordered]@{ found = $true; signature = 'SendResult TrySendTo(Byte[], PeerHandle)' }; PumpReceive = [ordered]@{ found = $true; signature = 'Void PumpReceive()' } }
        patches = [ordered]@{ installed = 3; failed = @(); uninstalledAtClose = $true }
        segments = $segments
        frames = [ordered]@{ rows = 120; firstFrame = 1; lastFrame = 120; onFrames = 60; offFrames = 60; boundaryFrames = 3; dropped = 0 }
        calls = [ordered]@{ send = 600; trySend = 0; recv = 0; directTrySend = 0; offThread = 0; skippedByStride = 0 }
        faults = [ordered]@{ count = 0; lastMessage = $null }
        coverage = @()
    }
    [IO.File]::WriteAllText((Join-Path $roleDir 'mod-instr-status.json'), ($status | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
    if (-not $NoPlayerLog) {
        $log = @('[Info   :   BepInEx] ALLOC-ATTR role=B win=2.00s t=10.000 modKB/f=1.000 preKB/f=0.100 hookProjKB/f=0.500',
                 '[Info   :   BepInEx] ALLOC-ATTR role=B win=2.00s t=40.000 modKB/f=2.000 preKB/f=0.200 hookProjKB/f=0.600')
        [IO.File]::WriteAllLines((Join-Path $roleDir 'player.log'), $log, [Text.UTF8Encoding]::new($false))
    }
}
function Get-Summary([string]$Root, [string]$Analyzer) {
    $output = @(& $Analyzer -Run $Root 2>&1)
    $summaryPath = Join-Path $Root 'mod-instr-summary.json'
    if (-not (Test-Path -LiteralPath $summaryPath -PathType Leaf)) { throw "Summary missing for $Root" }
    return [pscustomobject]@{
        json = (Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json)
        path = $summaryPath
        sha256 = (Get-FileHash -LiteralPath $summaryPath -Algorithm SHA256).Hash
        stdout = $output
    }
}

try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $instrSource = Join-Path $PSScriptRoot 'RealPlayModInstrumentation.cs'
    $testSource = Join-Path $PSScriptRoot 'ModInstrumentationTests.cs'
    $analyzer = Join-Path $PSScriptRoot 'summarize_mod_instr.ps1'
    $core = Join-Path $game 'BepInEx/core'
    $libraries = @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')
    foreach ($required in @($csc, $instrSource, $testSource, $analyzer) + @($libraries | ForEach-Object { Join-Path $core $_ })) {
        if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Required offline input missing: $required" }
    }
    foreach ($name in @($libraries + @('Mono.Cecil.Mdb.dll','Mono.Cecil.Pdb.dll','Mono.Cecil.Rocks.dll','0Harmony20.dll','HarmonyXInterop.dll'))) {
        $source = Join-Path $core $name
        if (Test-Path -LiteralPath $source -PathType Leaf) { Copy-Item -LiteralPath $source -Destination $work }
    }
    $exe = Join-Path $work 'modinstr-tests.exe'
    $compileArgs = @('-nologo','-utf8output','-langversion:5','-target:exe',("-out:$exe"),("-r:" + (Join-Path $work '0Harmony.dll')), $instrSource, $testSource)
    $compileOut = @(& $csc @compileArgs 2>&1)
    $compileExit = $LASTEXITCODE
    $compileOut | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { throw "Compilation failed: $run\compile.log" }
    $receipt.inputs = @(
        (Get-Identity $instrSource), (Get-Identity $testSource), (Get-Identity $PSCommandPath), (Get-Identity $analyzer)
    ) + @($libraries | ForEach-Object { Get-Identity (Join-Path $core $_) })
    $receipt.compiler = Get-Identity $csc
    $receipt.executable = Get-Identity $exe
    $receipt.compile = [ordered]@{ exit = $compileExit; command = @($csc) + $compileArgs }

    # ---- ledger cases ----
    $ledgerWork = Join-Path $run 'ledger-work'
    $null = New-Item -ItemType Directory -Path $ledgerWork -Force
    $ledgerOutput = @(& $exe $ledgerWork 2>&1)
    $ledgerExit = $LASTEXITCODE
    $ledgerOutput | Set-Content -LiteralPath (Join-Path $run 'ledger-cases.log') -Encoding utf8NoBOM
    $ledgerSummary = @($ledgerOutput | Where-Object { $_ -match '^MOD-INSTR-TESTS cases=(\d+) failures=(\d+)$' })
    $passLines = @($ledgerOutput | Where-Object { $_ -match '^PASS ' })
    Assert-True ($ledgerExit -eq 0) 'ledger cases exit 0'
    Assert-True ($ledgerSummary.Count -eq 1) 'ledger summary line present'
    $ledgerCases = if ($ledgerSummary.Count -eq 1) { [int]([regex]::Match($ledgerSummary[0], 'cases=(\d+)').Groups[1].Value) } else { 0 }
    $ledgerFailures = if ($ledgerSummary.Count -eq 1) { [int]([regex]::Match($ledgerSummary[0], 'failures=(\d+)').Groups[1].Value) } else { -1 }
    Assert-True ($ledgerFailures -eq 0) 'ledger failures=0'
    Assert-True ($ledgerCases -ge 13) 'ledger cases >= 13'
    Assert-True ($passLines.Count -eq $ledgerCases) 'PASS line count equals case count'
    $receipt.ledgerCases = [ordered]@{ cases = $ledgerCases; failures = $ledgerFailures; passLines = $passLines.Count; exit = $ledgerExit }

    # ---- bench (§6.10) ----
    $benchOutput = @(& $exe bench 2>&1)
    $benchExit = $LASTEXITCODE
    $benchOutput | Set-Content -LiteralPath (Join-Path $run 'bench.log') -Encoding utf8NoBOM
    Assert-True ($benchExit -eq 0) 'bench exit 0'
    $benchLine = @($benchOutput | Where-Object { $_ -match '^BENCH ' })
    Assert-True ($benchLine.Count -eq 1) 'bench line present'
    $benchText = $benchLine[0]
    $benchMetrics = @{}
    foreach ($name in @('nsPerCall','estUsPerFrame1','estUsPerFrame10','estUsPerFrame50','estUsPerFrame100','estUsPerFrame200')) {
        $match = [regex]::Match($benchText, [regex]::Escape($name) + '=(-?[0-9]+(?:\.[0-9]+)?)')
        Assert-True $match.Success ("bench field " + $name)
        if ($match.Success) { $benchMetrics[$name] = [double]::Parse($match.Groups[1].Value, [Globalization.NumberStyles]::Float, $invariant) }
    }
    $allocCheckLine = @($benchOutput | Where-Object { $_ -match '^BENCH-ALLOC-CHECK ' })
    Assert-True ($allocCheckLine.Count -eq 1) 'bench allocation check line present'
    $allocMatch = [regex]::Match($allocCheckLine[0], 'deltaBytes=(-?[0-9]+)')
    $allocOkMatch = [regex]::Match($allocCheckLine[0], 'ok=(true|false)')
    Assert-True ($allocMatch.Success -and $allocOkMatch.Success) 'bench allocation check fields present'
    $allocDelta = if ($allocMatch.Success) { [double]::Parse($allocMatch.Groups[1].Value, [Globalization.NumberStyles]::Integer, $invariant) } else { 1e9 }
    Assert-True ($allocDelta -lt 1024.0) 'bench allocation delta < 1024 bytes'
    Assert-True ($allocOkMatch.Success -and $allocOkMatch.Groups[1].Value -eq 'true') 'bench allocation check ok=true'
    Assert-True ($benchMetrics['nsPerCall'] -gt 0.0) 'bench nsPerCall > 0'
    Assert-True ($benchMetrics['estUsPerFrame200'] -lt 50.0) 'bench estUsPerFrame(200 calls) < 50us (body-only proxy)'
    $receipt.bench = [ordered]@{
        pairs = 1000000
        nsPerCall = $benchMetrics['nsPerCall']
        allocBytesDelta = $allocDelta
        outputMetrics = @('nsPerCall','estUsPerFrame')
        estUsPerFrame = [ordered]@{ '1' = $benchMetrics['estUsPerFrame1']; '10' = $benchMetrics['estUsPerFrame10']; '50' = $benchMetrics['estUsPerFrame50']; '100' = $benchMetrics['estUsPerFrame100']; '200' = $benchMetrics['estUsPerFrame200'] }
        exit = $benchExit
    }

    # ---- fixture §6.9 ----
    $acceptableRoot = Join-Path $fixtures 'acceptable'
    New-Fixture -Root $acceptableRoot -OnDeltaMs 20.2
    $acceptable = Get-Summary $acceptableRoot $analyzer
    Assert-True ($acceptable.json.ab.verdict -eq 'ACCEPTABLE') ("acceptable verdict ACCEPTABLE, got " + $acceptable.json.ab.verdict)
    Assert-True ([Math]::Abs([double]$acceptable.json.ab.deltaP95Pct) -le 2.0) 'acceptable deltaP95 within 2%'
    Assert-True ([Math]::Abs([double]$acceptable.json.ab.deltaP99Pct) -le 2.0) 'acceptable deltaP99 within 2%'
    Assert-True ($acceptable.json.frameTimes.on.frames -gt 0 -and $acceptable.json.frameTimes.off.frames -gt 0) 'acceptable on/off frame groups non-empty'
    Assert-True ($acceptable.json.productAcceptance -eq $false) 'acceptable productAcceptance=false'
    Assert-True (@($acceptable.json.coverage).Count -eq 4) 'coverage has four metrics'
    Assert-True ($acceptable.json.netMs.verdict -eq 'UNCOVERED(no-long-frames)') 'no long frames -> UNCOVERED(no-long-frames)'
    Assert-True ($acceptable.json.allocBytes.negativeDeltaFrames -eq 1) 'negative heap delta counted once'
    Assert-True ($acceptable.json.allocBytes.positiveDeltaMedianKB -gt 0) 'positive heap delta median present'
    $fixtureCases.Add([ordered]@{ name = 'acceptable'; verdict = $acceptable.json.ab.verdict; summarySha256 = $acceptable.sha256 })

    $overRoot = Join-Path $fixtures 'over-budget'
    New-Fixture -Root $overRoot -OnDeltaMs 21.0
    $over = Get-Summary $overRoot $analyzer
    Assert-True ($over.json.ab.verdict -eq 'OVER_BUDGET') ("over-budget verdict OVER_BUDGET, got " + $over.json.ab.verdict)
    Assert-True ([double]$over.json.ab.deltaP95Pct -ge 4.0) 'over-budget deltaP95 >= 4%'

    $missingRoot = Join-Path $fixtures 'capture-missing'
    New-Fixture -Root $missingRoot -MissingInstrFrames
    $missing = Get-Summary $missingRoot $analyzer
    Assert-True ($missing.json.ab.verdict -eq 'UNCOVERED(capture-missing)') 'missing frames -> UNCOVERED(capture-missing)'
    Assert-True ($missing.json.schemaValid -eq $true) 'missing frames summary still written'

    $longRoot = Join-Path $fixtures 'long-frames'
    New-Fixture -Root $longRoot -LongFrames 2
    $longSummary = Get-Summary $longRoot $analyzer
    Assert-True ($longSummary.json.netMs.longFrames50.frames -eq 2) 'two long frames (>50ms) in netMs.longFrames50'
    Assert-True ([double]$longSummary.json.netMs.longFrames50.netP95Us -gt 0) 'long-frame net p95 non-zero'
    Assert-True ($longSummary.json.allocBytes.longFrames50.frames -ge 1) 'allocBytes longFrames50 present'
    Assert-True ($longSummary.json.allocBytes.windowJoin.windows -eq 2) 'ALLOC-ATTR window join windows=2'
    Assert-True ($longSummary.json.allocBytes.windowJoin.withLongFrame -eq 1) 'ALLOC-ATTR window with long frame = 1'
    Assert-True ([double]$longSummary.json.allocBytes.windowJoin.modKBperF.with -eq 2.0) 'window modKB/f with long frame = 2.0'
    Assert-True ([double]$longSummary.json.allocBytes.windowJoin.modKBperF.without -eq 1.0) 'window modKB/f without long frame = 1.0'
    Assert-True ($longSummary.json.allocBytes.windowJoin.approximate -eq $true) 'window join marked approximate'
    Assert-True (@($longSummary.json.netMs.longFrameSeconds).Count -eq 2) 'long frame timestamps listed'
    $fixtureCases.Add([ordered]@{ name = 'long-frames'; verdict = $longSummary.json.netMs.verdict; summarySha256 = $longSummary.sha256 })
    $fixtureCases.Add([ordered]@{ name = 'over-budget'; verdict = $over.json.ab.verdict; summarySha256 = $over.sha256 })
    $fixtureCases.Add([ordered]@{ name = 'capture-missing'; verdict = $missing.json.ab.verdict; summarySha256 = $missing.sha256 })

    $receipt.fixtureCases = @($fixtureCases)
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
    $receiptPath = Join-Path $run 'offline-receipt.json'
    $receipt | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $receiptPath -Encoding utf8NoBOM
    if ($receipt.status -eq 'PASS_OFFLINE_NOT_NATIVE') {
        Get-ChildItem -LiteralPath $run -Force | Where-Object { $_.Name -ne 'offline-receipt.json' } |
            Remove-Item -Recurse -Force
        Write-Output ("OFFLINE-RECEIPT " + $receiptPath)
        Write-Output ("OFFLINE-RECEIPT-SHA256 " + (Get-FileHash -LiteralPath $receiptPath -Algorithm SHA256).Hash)
    } else {
        Write-Output ("OFFLINE-EVIDENCE-KEPT " + $run)
    }
}
if ($receipt.status -ne 'PASS_OFFLINE_NOT_NATIVE') { exit 1 }
exit 0
