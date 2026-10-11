param([switch]$Mutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = Join-Path $project ('build/generation-trace-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$inputs = @('src/EtgMultiplayerGenerationTrace.cs', 'src/EtgMultiplayerGenerationRandom.cs',
    'src/EtgMultiplayerFloors.cs', 'tests/GenerationTraceTests.cs', 'tests/test_generation_trace.ps1')
$manifest = foreach ($input in $inputs) {
    $source = Join-Path $project $input
    $snapshot = Join-Path $out (Split-Path $input -Leaf)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [ordered]@{ source=$source; name=(Split-Path $input -Leaf); bytes=(Get-Item -LiteralPath $snapshot).Length; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8NoBOM
$trace = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerGenerationTrace.cs'))
$floors = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerFloors.cs'))
if (-not $floors.Contains('" stages=[" + NativeGenerationTraceSummary() + "]"') -or
    -not [regex]::IsMatch($floors, 'ResetFloorDescriptors\(\)\s*\{\s*ClearNativeGenerationTrace\(\);')) { throw 'Floor trace wiring absent.' }
$cases = @(
    @('Baseline', '', '', ''),
    @('Move', 'return more;', 'return false;', 'exactly one native MoveNext per step'),
    @('Token', 'return inner.Current;', 'return null;', 'Current preserves exact yield token'),
    @('Swallow', 'Observe("move-fault", error, true); throw;', 'Observe("move-fault", error, true); return false;', 'MoveNext rethrows original exception'),
    @('Epoch', 'owner.sessionEpoch == epoch', 'true', 'old epoch is silent but native work continues'),
    @('Floor', 'owner.NativeGenerationFloor == floor', 'true', 'old floor is silent'),
    @('Reset', 'owner.nativeGenerationTraceSerial == serial', 'true', 'reset prevents stale same-floor writes'),
    @('Cap', 'owner.nativeGenerationTraceLines >= 64', 'false', 'line cap does not stop native work'),
    @('ErrorCap', 'owner.nativeGenerationTraceErrors >= 8', 'false', 'native exception output capped separately'),
    @('StageCap', 'nativeGenerationSteps.Count >= 8', 'false', 'stage retention is bounded'),
    @('Throttle', '!force && now < nextLog', 'false', 'ordinary yield logs are throttled'),
    @('CurrentPc', '"pcNow=" + ProgramCounter(target)', '"pcNow=" + pc', 'wait summary reads current PC after throttled yield'),
    @('SampleTime', 'record.sampleAt = now;', 'record.sampleAt = -1f;', 'cached PC has age and sampling phase'),
    @('SamplePhase', 'record.sampleStatus = state;', 'record.sampleStatus = "yielded";', 'cached PC has age and sampling phase'),
    @('StepTime', 'record.lastStepAt = Time.realtimeSinceStartup;', 'record.lastStepAt = -1f;', 'last native step has independent age'),
    @('Instance', '(owner.nativeGenerationSteps.Count + 1)', '1', 'same-stage instances have distinct identities'),
    @('InstanceReset', 'instance = serial + "."', 'instance = 0 + "."', 'same-floor reset does not reuse instance identity'),
    @('Collected', 'return "pcNow=collected/async=collected";', 'return "pcNow=" + pc;', 'collected iterator is explicit not stale PC'),
    @('Clock', 'observedAt < 0f || age < 0f ||', 'observedAt < 0f ||', 'backwards sample clock is unknown'),
    @('AsyncFlags', 'operation.allowSceneActivation', 'operation.isDone', 'async completion does not imply scene activation')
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
        $generated (Join-Path $out 'EtgMultiplayerGenerationRandom.cs') (Join-Path $out 'GenerationTraceTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $dir 'compile.log')
    if ($LASTEXITCODE -ne 0) { throw "Generation trace compilation failed: $dir" }
    $output = @(& $exe $dir 2>&1)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $dir 'result.log')
    $passed = if ($case[0] -eq 'Baseline') { $exit -eq 0 } else { $exit -ne 0 -and ($output -join "`n").Contains('FAIL: ' + $case[3]) }
    [ordered]@{ case=$case[0]; passed=$passed; exitCode=$exit; expectedFailure=$case[3]; output=$output }
    if (-not $passed) { throw "Generation trace unexpected result: $dir`n$($output -join "`n")" }
}
[ordered]@{ passed=$true; nativeUnityExecution=$false; cases=@($results); evidence=$out } |
    ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $out 'result.json')
