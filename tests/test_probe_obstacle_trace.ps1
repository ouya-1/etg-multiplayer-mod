$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$run = Join-Path $root ('build/probe-obstacle-trace-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($name in @('RealPlayObstacleTrace.cs','ProbeObstacleTraceTests.cs','test_probe_obstacle_trace.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $inputs
}
Get-ChildItem -LiteralPath $inputs -File | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$source = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayObstacleTrace.cs'))
function Invoke-Case([string]$Name, [string]$Text, [string]$Expected = '') {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    & $csc /nologo /langversion:5 /utf8output "/out:$exe" $cs (Join-Path $inputs 'ProbeObstacleTraceTests.cs')
    if ($LASTEXITCODE) { throw "Compilation failed $Name" }
    $log = @(& $exe (Join-Path $run "$Name-data") 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($log -match '^OBSTACLE-TRACE checks=')) { throw "Incomplete case $Name" }
    if ($Expected) {
        if ($exit -eq 0 -or -not ($log -like "*$Expected*")) { throw "Mutation survived $Name" }
    } elseif ($exit -ne 0) { throw "Baseline failed: $log" }
}
Invoke-Case baseline $source
$mutants = @(
    @('suppressed-native-exception','return __exception;', 'return null;', 'FAIL original exception preserved'),
    @('overwrite-origin',' || p.obstacleOrigins.ContainsKey(cells)', '', 'FAIL first registration retained across floors'),
    @('log-every-failure','if ((count & (count - 1)) != 0) return __exception;', '', 'FAIL power-of-two rate limit'),
    @('unbounded-origin','p.obstacleOrigins.Count < 4096', 'true', 'FAIL registration memory bounded'),
    @('unbounded-failures','p.obstacleFailures.Count >= 64', 'false', 'FAIL failure owner memory bounded'),
    @('skip-tab-escape','.Replace("\t", " ")', '', 'FAIL TSV fields escaped')
)
foreach ($m in $mutants) {
    if (-not $source.Contains($m[1])) { throw "Missing mutation anchor $($m[0])" }
    Invoke-Case $m[0] $source.Replace($m[1], $m[2]) $m[3]
    Write-Host "MUTATION-REJECTED $($m[0])"
}
@{ passed=$true; mutationCount=$mutants.Count; nativeUnityExecution=$false } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $run 'baseline.log')
Write-Host "OBSTACLE-TRACE-EVIDENCE $run"
