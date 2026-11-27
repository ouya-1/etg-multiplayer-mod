param([switch]$Mutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/floor-transition-trace-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$inputs = @('src/EtgMultiplayerFloorTransitionTrace.cs', 'src/EtgMultiplayerFloors.cs',
    'src/EtgMultiplayerWorld.cs', 'tests/FloorTransitionTraceTests.cs', 'tests/test_floor_transition_trace.ps1')
$manifest = foreach ($input in $inputs) {
    $source = Join-Path $project $input
    $snapshot = Join-Path $out (Split-Path -Leaf $input)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [ordered]@{ source=$source; name=(Split-Path -Leaf $input); sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8NoBOM
$trace = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerFloorTransitionTrace.cs'))
$floors = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerFloors.cs'))
$world = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerWorld.cs'))
# Static wiring checks complement execution of the actual product trace below.
foreach ($anchor in @('BeginFloorTransitionTrace(floor);', 'TraceFloorTransition("reset", true);',
    'TraceFloorTransition("superseded", true);', 'TraceFloorTransition("native-invoke");',
    'TraceFloorTransition("native-invoke-failed");', 'TraceFloorTransition("snapshot-wait");',
    'TraceFloorTransition("snapshot-timeout", true);', 'TraceFloorTransition("native-wait");',
    'TraceFloorTransition("native-ready");', 'TraceFloorTransition("ready-send-attempt", true);',
    'TraceFloorTransition("continuation-prepare");', 'TraceFloorTransition("recovery-prepare");')) {
    if (-not $floors.Contains($anchor)) { throw "Missing floor wiring: $anchor" }
}
foreach ($pair in @(
    @('Epoch', 'envelopeSessionRejects++;'), @('Wire', 'wireSessionRejects++;'),
    @('Floor', 'envelopeFloorRejects++;'), @('PoseRoute', 'ApplyEnvelopedRemotePose(packet, source, envelope);'),
    @('Dispatch', 'HandleWorldPacket(inner, source);'))) {
    $pattern = [regex]::Escape("TraceFloorTransitionPacket(innerType, FloorPacketTraceGate.$($pair[0]));") +
        '\s*' + [regex]::Escape($pair[1])
    if (-not [regex]::IsMatch($world, $pattern)) { throw "Missing envelope gate wiring: $($pair[0])" }
}
if (-not [regex]::IsMatch($world, 'if \(!source.Equals\(manualPeer\)\)\s*\{\s*TraceFloorTransitionPacket\(innerType, FloorPacketTraceGate.Source\);')) {
    throw 'Missing source gate wiring'
}
$cases = @(
    @('Baseline', '', '', ''),
    @('Active', 'if (!floorTransitionTraceActive) return;', 'if (false) return;', 'begin emits once'),
    @('Host', '!IsClient || ', '', 'inactive trace 0'),
    @('Session', '!sessionStarted || ', '', 'inactive trace 1'),
    @('Throttle', 'now < floorTransitionTraceNextLog', 'false', 'same stage throttled'),
    @('Interval', 'now + 5f', 'now + 4f', 'interval below five seconds silent'),
    @('Cap', 'floorTransitionTraceLines >= 64', 'false', 'bounded nonterminal lines'),
    @('TerminalSlot', 'if (!terminal && (', 'if ((', 'terminal slot survives cap with current totals'),
    @('Close', 'if (terminal) floorTransitionTraceActive = false;', '', 'terminal closes trace'),
    @('ResetCounts', 'Array.Clear(floorTransitionGates, 0, floorTransitionGates.Length);', '', 'new transition resets counts and cap'),
    @('DispatchOnly', 'gate == FloorPacketTraceGate.Dispatch && ', '', 'only dispatch gets type counts'),
    @('TypeCap', 'shown == 16', 'shown == 17', 'type output bounded'),
    @('Saturation', 'floorTransitionGates[index] < uint.MaxValue', 'true', 'packet counters saturate'),
    @('Ready', 'ClientGenAuthorityReadyForFloor(floorTransitionTraceFloor)', 'clientGenAuthComplete', 'complete is not ready'),
    @('StageAge', 'if (stageChanged) floorTransitionStageStarted = now;', 'floorTransitionStageStarted = now;', 'stage age survives heartbeat'),
    @('DispatchAge', 'if (gate == FloorPacketTraceGate.Dispatch) floorTransitionLastDispatch', 'if (true) floorTransitionLastDispatch', 'rejected traffic does not refresh dispatch age'),
    @('AgeReset', 'floorTransitionLastPacket = floorTransitionLastDispatch = -1f;', '', 'new transition resets packet ages'),
    @('MissingCap', 'missing < 8', 'missing < 9', 'missing chunk output bounded'),
    @('MissingIndex', 'indices.Append(i);', 'indices.Append(missing);', 'missing chunk indices are exact'),
    @('UnknownSnapshot', 'return " missingChunks=unknown";', 'return " missingChunks=0";', 'absent snapshot is unknown')
)
$results = foreach ($case in $cases) {
    if ($case[0] -ne 'Baseline' -and -not $Mutations) { continue }
    $body = $trace
    if ($case[1]) {
        if (-not $body.Contains($case[1])) { throw "Mutation anchor absent: $($case[0])" }
        $body = $body.Replace($case[1], $case[2])
    }
    $dir = Join-Path $out $case[0]
    $null = New-Item -ItemType Directory -Path $dir
    $generated = Join-Path $dir 'Trace.cs'
    [IO.File]::WriteAllText($generated, $body, [Text.UTF8Encoding]::new($false))
    $exe = Join-Path $dir 'tests.exe'
    & (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe') /nologo /utf8output /langversion:5 "/out:$exe" `
        $generated (Join-Path $out 'FloorTransitionTraceTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $dir 'compile.log')
    if ($LASTEXITCODE -ne 0) { throw "Trace compilation failed: $dir" }
    $output = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $dir 'result.log')
    $passed = if ($case[0] -eq 'Baseline') { $exit -eq 0 } else {
        $exit -ne 0 -and ($output -join "`n").Contains('FAIL: ' + $case[3])
    }
    [ordered]@{ case=$case[0]; passed=$passed; exitCode=$exit; expectedFailure=$case[3]; output=$output }
    if (-not $passed) { throw "Trace unexpected result: $dir`n$($output -join "`n")" }
}
[ordered]@{ passed=$true; nativeUnityExecution=$false; cases=@($results); evidence=$out } |
    ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $out 'result.json')
