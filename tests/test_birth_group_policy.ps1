#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [switch]$Recompute,
    [string]$From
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
$null = New-Item -ItemType Directory -Path $Out

$sources = @(
    "src/EtgMultiplayerBirthGroupPolicy.cs",
    "src/EtgMultiplayerProjectileMotion.cs",
    "src/EtgMultiplayerProjectileDescriptorWire.cs"
)
$fixtureName = "BirthGroupPolicyTests.cs"
$manifest = [Collections.Generic.List[object]]::new()
foreach ($relative in $sources + @("tests/$fixtureName", "tests/test_birth_group_policy.ps1")) {
    $path = Join-Path $project $relative
    $manifest.Add([ordered]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash })
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out "inputs.json") -Encoding utf8NoBOM

$caseIds = @("B1","B2","B3","B4","B5","B6","B7","B8","B9","B10","B11","B12","B13","B14","B15","B16","B17","B18","B19","B20","B21","B28","B29","B30","B31","B32","B34a","B34b","B34c","B35","B35b","B36","B37","B38","B39","B40","B40b","B41")
$result = [ordered]@{
    schema = 1; status = "INCOMPLETE"; offline = "FAIL"; checks = 0; failures = @();
    nativeUnityExecution = $false; harmonyExecution = $false;
    recompute = $null; cases = @(); uncovered = @();
    invocation = [ordered]@{ command = $MyInvocation.Line; cwd = $PWD.Path };
    powerShell = $PSVersionTable.PSVersion.ToString()
}
try {
    $csc = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found" }
    $exe = Join-Path $Out "BirthGroupPolicyTests.exe"
    $framework = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319"
    $compileArgs = @("-nologo", "-noconfig", "-utf8output", "-langversion:5", "-out:$exe",
        ("-r:" + (Join-Path $framework "System.dll")),
        ("-r:" + (Join-Path $framework "System.Core.dll"))) +
        @($sources | ForEach-Object { Join-Path $project $_ }) +
        @(Join-Path $project "tests/$fixtureName")
    $compileLog = @(& $csc @compileArgs 2>&1 | ForEach-Object { "$_" })
    $compileLog | Set-Content -LiteralPath (Join-Path $Out "compile.log") -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
    $runLog = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $runLog | Set-Content -LiteralPath (Join-Path $Out "run.log") -Encoding utf8NoBOM
    $result.testExit = $testExit
    $result.checks = @($runLog | Where-Object { $_ -match "^(PASS|FAIL) " }).Count
    $result.failures = @($runLog | Where-Object { $_ -match "^FAIL " })
    $result.uncovered = @($runLog | Where-Object { $_ -match "^UNCOVERED " } | ForEach-Object {
        $parts = $_ -split " ", 3
        [ordered]@{ id = $parts[1]; status = "UNCOVERED"; reason = $parts[2] }
    })
    $summary = @($runLog | Where-Object { $_ -match "^BIRTH-GROUP-POLICY checks=" })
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
        # csc.exe (Framework 4.0.30319) 不是 deterministic compiler：同源重编 exe 含时间戳，
        # 不能按 exe 字节比对；用 inputs.json（逐源 SHA256 清单）+ 逐 case 状态作为复算口径。
        $oldInputs = (Get-FileHash -LiteralPath (Join-Path $From "inputs.json") -Algorithm SHA256).Hash
        $newInputs = (Get-FileHash -LiteralPath (Join-Path $Out "inputs.json") -Algorithm SHA256).Hash
        if ($oldInputs -ne $newInputs) { $diffs.Add("inputs") }
        $result.recompute = [ordered]@{ from = $From; match = ($diffs.Count -eq 0); diffs = @($diffs) }
    }
} catch {
    $result.status = "ERROR"; $result.error = $_.Exception.Message; $result.offline = "FAIL"
    Write-Host ("BIRTH-GROUP-POLICY ERROR " + $_.Exception.Message)
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out "result.json") -Encoding utf8NoBOM
Write-Host ("BIRTH-GROUP-POLICY " + $result.status + " offline=" + $result.offline + " checks=" + $result.checks + " failures=" + $result.failures.Count + " out=" + $Out)
