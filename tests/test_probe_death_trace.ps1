$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$run = Join-Path $root ('build/probe-death-trace-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($name in @('RealPlayDeathTrace.cs','RealPlayObstacleTrace.cs','ProbeDeathTraceTests.cs','test_probe_death_trace.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $inputs
}
Get-ChildItem -LiteralPath $inputs -File | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayDeathTrace.cs'))
$helper = [regex]::Match([IO.File]::ReadAllText((Join-Path $inputs 'RealPlayObstacleTrace.cs')),
    '(?ms)^    private static string ObstacleTraceCell\(string text\).*?^    \}').Value
if (-not $helper) { throw 'Missing actual TSV helper' }
$source += "`npublic sealed partial class RealPlayProbe {`n$helper`n}"
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
function Invoke-Case([string]$Name, [string]$Text, [string]$Expected = '') {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    & $csc /nologo /langversion:5 /utf8output "/out:$exe" $cs (Join-Path $inputs 'ProbeDeathTraceTests.cs')
    if ($LASTEXITCODE) { throw "Compilation failed $Name" }
    $log = @(& $exe (Join-Path $run "$Name-data") 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($log -match '^DEATH-TRACE checks=')) { throw "Incomplete case $Name" }
    if ($Expected) {
        if ($exit -eq 0 -or -not ($log -like "*$Expected*")) { throw "Mutation survived $Name" }
    } elseif ($exit -ne 0) { throw "Baseline failed: $log" }
}
Invoke-Case baseline $source
$mutants = @(
    @('swallowed-exception','return __exception;', 'return null;', 'FAIL original exception preserved'),
    @('lost-snapshot','ObstacleTraceCell(__state)', '"unobserved"', 'FAIL pre-call snapshot retained'),
    @('unbounded-log','p.deathTraceFailures >= 64', 'false', 'FAIL failure output bounded'),
    @('success-logged','__exception == null || ', '', 'FAIL success no failure I/O'),
    @('no-diagnostic-error','p.ProbeDeathTraceError(error);', '', 'FAIL I/O failure preserves native exception'),
    @('skip-tab-escape','.Replace("\t", " ")', '', 'FAIL escaped TSV and method'),
    @('caller-stack-lost','new System.Diagnostics.StackTrace(1, false).ToString()', '""', 'FAIL roomless actor retains pre-call stack'),
    @('unconditional-caller','component is AIActor && actor.ParentRoom == null', 'true', 'FAIL ordinary room does not collect caller stack')
)
foreach ($m in $mutants) {
    if (-not $source.Contains($m[1])) { throw "Missing mutation anchor $($m[0])" }
    Invoke-Case $m[0] $source.Replace($m[1], $m[2]) $m[3]
    Write-Host "MUTATION-REJECTED $($m[0])"
}
@{ passed=$true; mutationCount=$mutants.Count; nativeUnityExecution=$false } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $run 'baseline.log')
Write-Host "DEATH-TRACE-EVIDENCE $run"
