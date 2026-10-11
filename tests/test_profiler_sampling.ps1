param(
    [ValidateSet('None','SamplingGuard','LoadBaseline','ResetBaseline','UnknownLog','FailureBaseline','DisabledBaseline')]
    [string]$Mutation = 'None',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = Join-Path $project ('build\profiler-sampling-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
foreach ($path in @((Join-Path $project 'src\EtgMultiplayerProfiler.cs'), (Join-Path $PSScriptRoot 'ProfilerSamplingTests.cs'), $PSCommandPath)) {
    Copy-Item -LiteralPath $path -Destination $out
}
$source = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerProfiler.cs') -Raw
function Method([string]$Name, [switch]$Optional) {
    $match = [regex]::Match($source, '(?m)^        private (?:static )?(?:void|int|string) ' + $Name + '\([^)]*\)\s*\{')
    if (-not $match.Success) { if ($Optional) { return '' }; throw "Missing method: $Name" }
    $start = $match.Index
    $open = $source.IndexOf('{', $start)
    $depth = 1; $end = $open + 1
    while ($depth -gt 0 -and $end -lt $source.Length) {
        if ($source[$end] -eq '{') { $depth++ }
        elseif ($source[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced method: $Name" }
    return $source.Substring($start, $end - $start)
}
$methods = @((Method 'PerfBucket'), (Method 'PerfReset'), (Method 'PerfCpu'), (Method 'ProfileFrame'),
    (Method 'ResetPerfCpuSample' -Optional), (Method 'PerfCpuLabel' -Optional)) -join "`r`n"
$needle = $null; $replacement = $null
switch ($Mutation) {
    'SamplingGuard' { $needle = 'perfLastFrameCpuValid && perfLastFrameCpuMs <'; $replacement = 'perfLastFrameCpuMs <' }
    'LoadBaseline' { $needle = "if (loading)`r`n            {`r`n                ResetPerfCpuSample();"; $replacement = "if (loading)`r`n            {" }
    'ResetBaseline' { $needle = "private void PerfReset()`r`n        {`r`n            ResetPerfCpuSample();"; $replacement = "private void PerfReset()`r`n        {" }
    'UnknownLog' { $needle = ': "unknown";'; $replacement = ': "0.0ms";' }
    'FailureBaseline' { $needle = 'catch (Exception) { perfProcess = null; ResetPerfCpuSample(); return; }'; $replacement = 'catch (Exception) { perfProcess = null; return; }' }
    'DisabledBaseline' { $needle = 'if (!profileEnabled) { ResetPerfCpuSample(); return; }'; $replacement = 'if (!profileEnabled) return;' }
}
$methods = $methods.Replace("`r`n", "`n").Replace("`n", "`r`n")
if ($needle) {
    if (-not $methods.Contains($needle)) { throw "Mutation anchor missing: $Mutation" }
    $methods = $methods.Replace($needle, $replacement)
}
$template = Get-Content -LiteralPath (Join-Path $out 'ProfilerSamplingTests.cs') -Raw
$generated = Join-Path $out 'Generated.cs'
$template.Replace('/* METHODS */', $methods) | Set-Content -LiteralPath $generated -Encoding utf8BOM
$exe = Join-Path $out 'tests.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /utf8output /langversion:5 "/out:$exe" $generated
if ($LASTEXITCODE -ne 0) { throw 'Sampling harness compilation failed.' }
$output = & $exe 2>&1
$exit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $out 'result.txt') -Encoding utf8NoBOM
$expected = 'FAIL: (unsampled CPU cannot classify a stall as descheduled|native load invalidates baseline|reset invalidates CPU baseline|stall reports unknown CPU|read recovery primes a new baseline|profiling disabled invalidates baseline)'
if ($ExpectRegression) {
    if ($exit -eq 0 -or ($output -join "`n") -notmatch $expected) { throw "Expected sampling regression not observed: $output" }
} elseif ($exit -ne 0) { throw "Sampling tests failed: $output" }
Get-ChildItem -LiteralPath $out -File | ForEach-Object {
    [ordered]@{ name = $_.Name; bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8NoBOM
[ordered]@{ status = $(if ($ExpectRegression) { 'EXPECTED_REGRESSION' } else { 'PASS' })
    mutation = $Mutation; exitCode = $exit; nativeUnityExecution = $false; evidence = $out; output = @($output) } |
    ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $out 'result.json')
