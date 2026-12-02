param([string]$OutputDirectory, [string]$BuildScript = (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\build_review_candidate.ps1'))

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $env:TEMP ('tick-sections-' + [guid]::NewGuid().ToString('N')) }
if (-not $run.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $run) { throw 'Output already exists' }
$null = New-Item -ItemType Directory -Path $run
$files = @('src/EtgMultiplayerTickSections.cs', 'src/EtgMultiplayerMod.cs', 'src/EtgMultiplayerProfiler.cs',
    'tests/TickSectionsProfilerTests.cs', 'tests/test_tick_sections.ps1')
foreach ($file in $files) {
    $path = Join-Path $project $file
    $target = Join-Path $run $file
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath $path -Destination $target
}
$source = Join-Path $run 'src/EtgMultiplayerTickSections.cs'
$fixture = Join-Path $run 'tests/TickSectionsProfilerTests.cs'
$baseline = [IO.File]::ReadAllText($source)
function Invoke-Test([string]$Name, [string]$AssemblyPath, [bool]$Heap) {
    $priorHeap = $env:ETGM_TICK_ALLOC
    $priorBudget = $env:ETGM_TICK_DETAIL_LINES
    $priorConsole = [Console]::Out
    $writer = [IO.StringWriter]::new()
    try {
        $env:ETGM_TICK_ALLOC = if ($Heap) { '1' } else { '0' }
        $env:ETGM_TICK_DETAIL_LINES = ''
        [Console]::SetOut($writer)
        $assembly = [Reflection.Assembly]::LoadFile($AssemblyPath)
        $exit = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Main').Invoke($null, @())
    } finally {
        [Console]::SetOut($priorConsole)
        $env:ETGM_TICK_ALLOC = $priorHeap
        $env:ETGM_TICK_DETAIL_LINES = $priorBudget
    }
    $output = $writer.ToString()
    $writer.Dispose()
    $output | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if ($output -notmatch 'TICK-SECTIONS checks=') { throw "Test did not finish: $Name" }
    return [pscustomobject]@{exit=$exit; output=$output}
}
function Compile-Run([string]$Name, [string]$Text) {
    $inputDirectory = Join-Path $run ("$Name-input")
    $null = New-Item -ItemType Directory -Path $inputDirectory
    [IO.File]::WriteAllText((Join-Path $inputDirectory 'TickSections.cs'), $Text, [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $fixture -Destination (Join-Path $inputDirectory 'TickSectionsProfilerTests.cs')
    $buildDirectory = Join-Path $run ("$Name-build")
    & $BuildScript -SourceDirectory $inputDirectory -RetainCandidate -OutputDirectory $buildDirectory | Out-Host
    $build = Get-Content -LiteralPath (Join-Path $buildDirectory 'result.json') -Raw | ConvertFrom-Json
    if (-not $build.ok) { throw "Compilation failed: $Name" }
    return Invoke-Test $Name $build.retained.path $false
}
$result = Compile-Run 'baseline' $baseline
if ($result.exit -ne 0) { throw $result.output }
Write-Host $result.output
$heapAssembly = Join-Path $run 'heap-tests.dll'
Copy-Item -LiteralPath (Join-Path $run 'baseline-build\EtgMultiplayerMod.dll') -Destination $heapAssembly
$heapResult = Invoke-Test 'heap-enabled' $heapAssembly $true
if ($heapResult.exit -ne 0) { throw $heapResult.output }
Write-Host $heapResult.output

# 变异体：每个都必须在离线用例里被点名拒绝（不许放宽判据来"修好"）。
$mutations = @(
    @('clock-backwards', 'if (delta < 0L) delta = 0L;', '', 'backwards clock clamps to zero instead of wrapping'),
    @('begin-always-reads', 'return profileEnabled ? profileClock.ElapsedTicks : 0L;', 'return profileClock.ElapsedTicks;', 'disabled begin reads no clock and returns 0'),
    @('no-max', 'if (delta > tickSectionMaxTicks[slot]) tickSectionMaxTicks[slot] = delta;', '', 'max keeps the exact worst sample'),
    @('bucket-tail', 'if (bucket >= TickSectionBuckets) bucket = TickSectionBuckets - 1;', 'if (bucket >= TickSectionBuckets) bucket = 0;', 'over-24ms sample clamps into the last bucket while max stays exact'),
    @('share-denominator', 'long allTicks = sessionTicks + tailTicks;', 'long allTicks = tailTicks;', 'session slot line: n/p50/p95/max/avg/share'),
    @('residual', '(sessionPhaseMs + tailPhaseMs - sessionMs - tailMs)', '(sessionPhaseMs + tailPhaseMs)', 'header: role, per-chain sums, phase totals and residual'),
    @('role', 'IsClient ? "client" : "host"', '"host"', 'header: role, per-chain sums, phase totals and residual'),
    @('culture', 'CultureInfo.InvariantCulture', 'CultureInfo.CurrentCulture', 'header is culture invariant'),
    @('budget', 'tickSectionDetailLines += TickSlotCount + 1;', 'tickSectionDetailLines += 1;', 'exhausted budget collapses to a single summary line per window'),
    @('reset-histogram', 'Array.Clear(tickSectionHistogram, 0, tickSectionHistogram.Length);', '', 'window reset clears samples, totals, maxima and histogram'),
    @('skip-zero-slots', 'if (tickSectionNames[i] == null) continue;', 'if (tickSectionNames[i] == null || tickSectionSamples[i] == 0L) continue;', 'one header plus exactly one line per slot')
)
foreach ($m in $mutations) {
    if (-not $baseline.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    $r = Compile-Run $m[0] $baseline.Replace($m[1], $m[2])
    if ($r.exit -eq 0 -or -not $r.output.Contains("FAIL $($m[3])")) { throw "Mutation not caught: $($m[0])" }
    Write-Host "MUTATION REJECTED $($m[0])"
}

# 接线检查（源码形状）：区间内每个 tick 都被埋点、顺序与 slot 名字一致、既有聚合相位原样。
$mod = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerMod.cs'))
$sections = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerTickSections.cs'))
$profiler = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerProfiler.cs'))
$named = @([regex]::Matches($sections, 'private const int (TickSlot\w+) = (\d+);') |
    Where-Object { $_.Groups[1].Value -notin @('TickSlotCount', 'TickSlotSessionCount') } |
    ForEach-Object { [pscustomobject]@{id=$_.Groups[1].Value; n=[int]$_.Groups[2].Value} })
if ($named.Count -ne 36) { throw "Slot count mismatch: $($named.Count)" }
for ($i = 0; $i -lt $named.Count; $i++) { if ($named[$i].n -ne $i) { throw "Slot ids not contiguous at $i" } }
$slotOrder = @($named | ForEach-Object { $_.id })
$sessionSlots = [int]([regex]::Match($sections, 'private const int TickSlotSessionCount = (\d+);').Groups[1].Value)
$nameBlock = [regex]::Match($sections, '(?s)tickSectionNames = new string\[\]\s*\{(.*?)\};').Groups[1].Value
$names = @([regex]::Matches($nameBlock, '"([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
if ($names.Count -ne $slotOrder.Count) { throw "Name count mismatch: $($names.Count)" }
if (($names | Select-Object -Unique).Count -ne $names.Count) { throw 'Duplicate slot names' }
for ($i = 0; $i -lt $names.Count; $i++) {
    $prefix = if ($i -lt $sessionSlots) { 'sess:' } else { 'tail:' }
    if (-not $names[$i].StartsWith($prefix)) { throw "Slot $i prefix mismatch: $($names[$i])" }
}
$body = [regex]::Match($mod, '(?s)private void Update\(\).*?\r?\n        \}\r?\n').Value
if ($body.Length -eq 0) { throw 'Update body not found' }
$chain = @()
foreach ($line in ($body -split "\r?\n")) {
    $trim = $line.Trim()
    if ($trim.StartsWith('//')) { continue }
    foreach ($hit in [regex]::Matches($trim, 'TickSectionEnd\((TickSlot\w+), tickMark\);')) { $chain += $hit.Groups[1].Value }
}
if (($chain -join ',') -ne ($slotOrder -join ',')) { throw 'Update chain order does not match slot id order' }
function Interval([string]$from, [string]$to) {
    $a = $body.IndexOf('ProfileMark("' + $from + '");')
    $b = $body.IndexOf('ProfileMark("' + $to + '");')
    if ($a -lt 0 -or $b -lt 0 -or $b -le $a) { throw "Phase interval not found: $from -> $to" }
    return $body.Substring($a, $b - $a)
}
$tailSlots = $slotOrder.Count - $sessionSlots
foreach ($pair in @(@('net', 'session', $sessionSlots), @('world', 'tail', $tailSlots))) {
    $block = Interval $pair[0] $pair[1]
    $wrapped = @()
    # 只允许基线已有的 reset 分支与两处旁路保持未计时；注释行不参与统计。
    $bare = @()
    foreach ($line in ($block -split "\r?\n")) {
        $trim = $line.Trim()
        if ($trim.StartsWith('//')) { continue }
        foreach ($hit in [regex]::Matches($trim, 'TickSectionEnd\((TickSlot\w+), tickMark\);')) { $wrapped += $hit.Groups[1].Value }
        if ($trim -match 'TickSectionBegin\(\);.*TickSectionEnd\(TickSlot\w+, tickMark\);') { continue }
        $bare += @([regex]::Matches($trim, '\b(Tick[A-Z]\w*|ServiceCatalogBroadcast|ProcessTransportRecovery)\(') |
            ForEach-Object { $_.Groups[1].Value })
    }
    if ($wrapped.Count -ne $pair[2]) { throw "Interval $($pair[0])->$($pair[1]) instruments $($wrapped.Count) of $($pair[2]) ticks" }
    $expectedBare = if ($pair[0] -eq 'net') { 'TickGunSoulReset,TickNativeSessionExit,TickNativeSessionExitTeardown,TickPeerMaintenance,TickSend,TickNetworkEmulation,TickSuperhot' } else { '' }
    if (($bare -join ',') -ne $expectedBare) { throw "Unexpected uninstrumented ticks in $($pair[0])->$($pair[1]): $($bare -join ',')" }
}
if ([regex]::Matches($body, '\bTickMasteryAndHiddenFloor\(\)').Count -ne 1 -or
    $body -notmatch 'TickExitGate\(dt\); TickSectionEnd\(TickSlotExitGate, tickMark\);\s*tickMark = TickSectionBegin\(\); TickMasteryAndHiddenFloor\(\); TickSectionEnd\(TickSlotMasteryAndHiddenFloor, tickMark\);\s*tickMark = TickSectionBegin\(\); TickSharedPickups\(dt\);') {
    throw 'Mastery and hidden floor must be timed once between exit gate and shared pickups'
}
foreach ($call in @('ProfileMark("session");', 'ProfileMark("tail");')) {
    if (([regex]::Matches($mod, [regex]::Escape($call))).Count -ne 1) { throw "Aggregate mark changed: $call" }
}
$hashBody = [regex]::Match($mod, '(?s)private void LogFloorFingerprint\(\).*?\r?\n        \}\r?\n').Value
if (-not [regex]::IsMatch($hashBody, 'TickSectionBegin\(out hashHeapStart\).*?CheckpointLayoutHash\(\);\s*if \(tickSectionAllocEnabled\) TickSectionEnd\(TickAllocSlotCheckpointLayoutHash, hashStart, hashHeapStart\);', [Text.RegularExpressions.RegexOptions]::Singleline)) {
    throw 'Nested heap hash must preserve the parent start and bracket the original call'
}
foreach ($call in @('ReportTickSections(window);', 'ResetTickSectionWindow();')) {
    if (-not $profiler.Contains($call)) { throw "Profiler lifecycle not wired: $call" }
}
if (-not [regex]::IsMatch($profiler, 'ReportTickSections\(window\);\s*\r?\n\s*Reset\(\);')) {
    throw 'Tick sections must be reported before the window is reset'
}
[ordered]@{passed=$true; nativeUnityExecution=$false; mutations=$mutations.Count; wiringChecks=9; heapEnabledTests=$true; builder=$BuildScript} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Host "TICK-SECTIONS $run"
$global:LASTEXITCODE = 0
