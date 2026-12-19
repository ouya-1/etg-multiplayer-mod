#requires -Version 7.0
param(
    [string]$Out,
    [switch]$Recompute,
    [string]$From
)
function Resolve-EtgmSrc([string]$Root, [string]$FileName, [switch]$Relative) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    if ($Relative) { return $hits[0].FullName.Substring($Root.Length + 1).Replace('\','/') }
    return $hits[0].FullName
}

$ErrorActionPreference = "Stop"
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 required." }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$isolatedDefault = -not $Out -and $env:ETGM_TEST_TEMP_OUTPUT -eq '1'
if ($isolatedDefault) { $Out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-8f-output-' + [guid]::NewGuid().ToString('N')) }
if (-not $Out) { throw 'Out must be supplied unless running with isolated temporary output.' }
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = if ($isolatedDefault) { ([IO.Path]::GetTempPath()).TrimEnd('\','/') } else { Join-Path $project "build" }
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
    (Resolve-EtgmSrc $project 'EtgMultiplayerBirthGroupPolicy.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileMotion.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileDescriptorWire.cs' -Relative)
)
$fixtureName = "BirthGroupPolicyTests.cs"
$inputs = @($sources + @("etg-test-lab/offline/Gameplay/$fixtureName", "etg-test-lab/offline/Gameplay/test_birth_group_policy.ps1"))
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out "inputs.json") -Encoding utf8NoBOM

$caseIds = @("B1","B2","M6-BirthBatch","B3","B4","B5","B6","B7","B8","B9","B10","B11","B12","B13","B14","B15","B16","B17","B18","B19","B20","B21","B28","B29","B30","B31","B32","B34a","B34b","B34c","B35")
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
        @(Join-Path $project "etg-test-lab/offline/Gameplay/$fixtureName")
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
    if ($summary.Count -ne 1 -or $summary[0] -cnotmatch '^BIRTH-GROUP-POLICY checks=(\d+) failures=(\d+)$') {
        throw 'Test did not finish with one valid summary'
    }
    if ([int]$Matches[1] -ne $result.checks -or [int]$Matches[2] -ne $result.failures.Count) {
        throw 'Test summary does not match the executed results'
    }
    $result.summary = $summary[0]
    foreach ($id in $caseIds) {
        $pattern = '^(?:PASS|FAIL|UNCOVERED) ' + [regex]::Escape($id) + '(?:$| )'
        $lines = @($runLog | Where-Object { $_ -cmatch $pattern })
        $status = if ($lines.Count -eq 1 -and $lines[0] -cmatch '^PASS ') { 'PASS' } else { 'FAIL' }
        $result.cases += [ordered]@{ id = $id; status = $status }
        if (!$lines.Count) { $result.failures += "FAIL $id missing expected result" }
        elseif ($lines.Count -gt 1) { $result.failures += "FAIL $id multiple results" }
        elseif ($lines[0] -cmatch '^UNCOVERED ') { $result.failures += "FAIL $id expected case was not executed" }
    }
    $result.offline = if ($testExit -eq 0 -and $result.failures.Count -eq 0 -and
        @($result.cases | Where-Object { $_.status -ne 'PASS' }).Count -eq 0) { 'PASS' } else { 'FAIL' }
    $result.status = "COMPLETE"
    if ($Recompute) {
        $prior = Get-Content -LiteralPath (Join-Path $From "result.json") -Raw | ConvertFrom-Json
        $diffs = [Collections.Generic.List[string]]::new()
        if ($prior.offline -ne $result.offline) { $diffs.Add("offline") }
        foreach ($case in $result.cases) {
            $old = @($prior.cases | Where-Object { $_.id -eq $case.id });
            if ($old.Count -ne 1 -or $old[0].status -ne $case.status) { $diffs.Add("case:" + $case.id) }
        }
        $result.recompute = [ordered]@{ from = $From; scope = 'case-results-only'; match = ($diffs.Count -eq 0); diffs = @($diffs) }
    }
} catch {
    $result.status = "ERROR"; $result.error = $_.Exception.Message; $result.offline = "FAIL"
    Write-Host ("BIRTH-GROUP-POLICY ERROR " + $_.Exception.Message)
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out "result.json") -Encoding utf8NoBOM
foreach ($failure in $result.failures) { Write-Host $failure }
Write-Host ("BIRTH-GROUP-POLICY " + $result.status + " offline=" + $result.offline + " checks=" + $result.checks + " failures=" + $result.failures.Count + " out=" + $Out)
if ($result.offline -ne 'PASS' -or ($Recompute -and -not $result.recompute.match)) { exit 1 }
exit 0
