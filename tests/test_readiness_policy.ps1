#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [switch]$Recompute,
    [string]$From,
    [string]$ReconnectSource = ''
)
$ErrorActionPreference = "Stop"
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 required." }
$project = Split-Path -Parent $PSScriptRoot
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = Join-Path $project "build"
if (-not $Out.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output must be a fresh build child: $Out"
}
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite existing output: $Out" }
if ($Recompute) {
    if (-not $From) { throw "-Recompute requires -From <prior run directory>" }
    $From = [IO.Path]::GetFullPath($From)
    if (-not (Test-Path -LiteralPath (Join-Path $From "result.json"))) { throw "No result.json under -From: $From" }
}
if (-not $ReconnectSource) { $ReconnectSource = Join-Path $project "src/EtgMultiplayerReconnect.cs" }
$ReconnectSource = [IO.Path]::GetFullPath($ReconnectSource)
$null = New-Item -ItemType Directory -Path $Out

# F4 inputs.json 绑定 F2（谓词）+ F3（用例）+ F4（本脚本）+ F1（被断言的产品方法所在文件）。
$inputs = @(
    "src/EtgMultiplayerReadinessPolicy.cs",
    "tests/ReadinessPolicyTests.cs",
    "tests/test_readiness_policy.ps1"
)
$manifest = [Collections.Generic.List[object]]::new()
foreach ($relative in $inputs) {
    $path = Join-Path $project $relative
    $manifest.Add([ordered]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash })
}
$manifest.Add([ordered]@{ path = "src/EtgMultiplayerReconnect.cs"; sha256 = (Get-FileHash -LiteralPath $ReconnectSource -Algorithm SHA256).Hash })
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out "inputs.json") -Encoding utf8NoBOM

$caseIds = @("C1","C2","C3","C4","C5","C6","C7","C8","C9","C11","C12")
$result = [ordered]@{
    schema = 1; status = "INCOMPLETE"; offline = "FAIL"; checks = 0; failures = @();
    nativeUnityExecution = $false; harmonyExecution = $false;
    reconnectSource = $ReconnectSource; recompute = $null; cases = @(); uncovered = @();
    invocation = [ordered]@{ command = $MyInvocation.Line; cwd = $PWD.Path };
    powerShell = $PSVersionTable.PSVersion.ToString()
}
try {
    $csc = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found" }
    $framework = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319"
    $exe = Join-Path $Out "ReadinessPolicyTests.exe"
    $compileArgs = @("-nologo", "-noconfig", "-utf8output", "-langversion:5", "-out:$exe",
        ("-r:" + (Join-Path $framework "System.dll")),
        ("-r:" + (Join-Path $framework "System.Core.dll")),
        (Join-Path $project "src/EtgMultiplayerReadinessPolicy.cs"),
        (Join-Path $project "tests/ReadinessPolicyTests.cs"))
    $compileLog = @(& $csc @compileArgs 2>&1 | ForEach-Object { "$_" })
    $compileLog | Set-Content -LiteralPath (Join-Path $Out "compile.log") -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
    $runLog = @(& $exe $ReconnectSource 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $runLog | Set-Content -LiteralPath (Join-Path $Out "run.log") -Encoding utf8NoBOM
    $result.testExit = $testExit
    $result.checks = @($runLog | Where-Object { $_ -match "^(PASS|FAIL) " }).Count
    $result.failures = @($runLog | Where-Object { $_ -match "^FAIL " })
    $result.uncovered = @($runLog | Where-Object { $_ -match "^UNCOVERED " } | ForEach-Object {
        $parts = $_ -split " ", 3
        [ordered]@{ id = $parts[1]; status = "UNCOVERED"; reason = $parts[2] }
    })
    $summary = @($runLog | Where-Object { $_ -match "^READINESS-POLICY checks=" })
    if ($summary.Count -ne 1) { throw "Test did not finish" }
    $result.summary = $summary[0]
    foreach ($id in $caseIds) {
        $line = @($runLog | Where-Object { $_ -match ("^(PASS|FAIL) " + $id + "($| )") })
        $status = if ($line.Count -eq 1 -and $line[0].StartsWith("PASS")) { "PASS" } else { "FAIL" }
        $result.cases += [ordered]@{ id = $id; status = $status }
    }
    $result.offline = if ($testExit -eq 0 -and $result.failures.Count -eq 0) { "PASS" } else { "FAIL" }
    $result.status = "COMPLETE"
    if ($Recompute) {
        $prior = Get-Content -LiteralPath (Join-Path $From "result.json") -Raw | ConvertFrom-Json
        $diffs = [Collections.Generic.List[string]]::new()
        if ($prior.offline -ne $result.offline) { $diffs.Add("offline") }
        foreach ($case in $result.cases) {
            $old = @($prior.cases | Where-Object { $_.id -eq $case.id });
            if ($old.Count -ne 1 -or $old[0].status -ne $case.status) { $diffs.Add("case:" + $case.id) }
        }
        # csc.exe 非 deterministic：按 inputs.json 与逐 case 状态复算，不按 exe 字节。
        $oldInputs = (Get-FileHash -LiteralPath (Join-Path $From "inputs.json") -Algorithm SHA256).Hash
        $newInputs = (Get-FileHash -LiteralPath (Join-Path $Out "inputs.json") -Algorithm SHA256).Hash
        if ($oldInputs -ne $newInputs) { $diffs.Add("inputs") }
        $result.recompute = [ordered]@{ from = $From; match = ($diffs.Count -eq 0); diffs = @($diffs) }
    }
} catch {
    $result.status = "ERROR"; $result.error = $_.Exception.Message; $result.offline = "FAIL"
    Write-Host ("READINESS-POLICY ERROR " + $_.Exception.Message)
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out "result.json") -Encoding utf8NoBOM
Write-Host ("READINESS-POLICY " + $result.status + " offline=" + $result.offline + " checks=" + $result.checks + " failures=" + $result.failures.Count + " out=" + $Out)
