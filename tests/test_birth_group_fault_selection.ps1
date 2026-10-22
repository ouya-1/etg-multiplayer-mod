#requires -Version 7.0
<#
.SYNOPSIS
    #248d 离线门：出生组注入器选组状态机（tests/BirthGroupFaultSelection.cs）的逐包选择红→绿断言。

.DESCRIPTION
    只编译「纯核心 + fixture」成一个 exe，不加载 Unity/Harmony、不启动游戏、不写产品。
    与 test_birth_group_policy.ps1 同族：-Out 必须是 build/ 下尚不存在的目录，输入按 sha256 清单冻结。
    断言目标是 step B（per-packet 选择）语义，因此在 step A（旧语义等价抽取）上必须显示红。
#>
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$Label = ''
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
$null = New-Item -ItemType Directory -Path $Out -Force

$sources = @('tests/BirthGroupFaultSelection.cs', 'tests/BirthGroupFaultSelectionTests.cs', 'tests/test_birth_group_fault_selection.ps1')
$manifest = [Collections.Generic.List[object]]::new()
foreach ($relative in $sources) {
    $path = Join-Path $project $relative
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $relative" }
    $manifest.Add([ordered]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash })
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out "inputs.json") -Encoding utf8NoBOM

$caseIds = @(
    'A2-live-first-not-contaminated','A3-live-skipped-counted','A4-no-confirm-skip','A5-five-waves-applied',
    'A6-variant-order','A7-drop-applied-with-member-ids','A8-dual-live-keys-not-confirmed',
    'B1-pure-live-no-rows','B2-pure-live-no-delivery','B3-pure-live-not-confirmed','B4-pure-live-no-unresolved',
    'C1-clean-confirmed','C2-clean-variant','C3-clean-row-order','C4-clean-delivered',
    'D1-drop-applied','D2-drop-no-delivery',
    'E1-dup-two-deliveries','E2-dup-applied',
    'F1-seal-mismatch-evidence','F2-seal-mismatch-keeps-action',
    'G1-w3-release-at-seal-frame','G2-w3-row-order-seal-before-release','G3-w3-no-confirm-seal-release',
    'G4-w3-confirm-hold-clean','G5-w4-release-after-seal','G6-w4-delay-at-least-500ms','G7-w4-no-confirm-late',
    'G8-w4-suppressed-records',
    'H1-two-packets-bounded-release','H2-two-packets-not-applied','H3-two-packets-no-unresolved','H4-two-packets-delivered',
    'I1-confirmed-no-seal-bounded','I2-confirmed-no-seal-not-applied','I3-confirmed-no-seal-no-unresolved',
    'H5-late-chunk3-no-fake-apply','H6-late-chunk3-no-extra-delivery','H7-guarded-evidence-row','H8-guarded-no-unresolved',
    'G9-seal-first-w3-released-at-seal','G10-seal-first-w3-applied','G11-seal-first-w3-confirmed','G12-seal-first-w3-no-unresolved',
    'G13-seal-first-w4-not-released-at-seal','G14-seal-first-w4-released-after-due','G15-seal-first-w4-applied','G16-seal-first-no-unresolved',
    'K2b-seal-guard-row','K2c-guard-blocks-later-confirm','K2d-guard-no-reorder-actions',
    'K3b-extra-member-row','K3c-extra-member-no-rank',
    'K4a-evidence-row-fields','K4b-fallback-row-fields','K4c-reorder-release-fields','K4d-guard-rows-not-acted',
    'K5a-close-no-late-rows','K5b-close-fallback-applied0','K5c-close-delivers-held','K4e-all-evidence-kind-present',
    'K1-csv-18-columns','K2-csv-header-frozen','K3-known-id-packets-create-no-group'
)
$result = [ordered]@{
    schema = 1; kind = 'birth-group-fault-selection'; label = $Label; issue = 248; lane = '248d-a1'
    status = 'INCOMPLETE'; offline = 'FAIL'; checks = 0; failures = @(); cases = @(); uncovered = @()
    nativeUnityExecution = $false; harmonyExecution = $false; productSrcTouched = $false
    invocation = [ordered]@{ command = $MyInvocation.Line; cwd = $PWD.Path }
    powerShell = $PSVersionTable.PSVersion.ToString()
}
try {
    $csc = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found" }
    $exe = Join-Path $Out "BirthGroupFaultSelectionTests.exe"
    $framework = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319"
    $compileArgs = @("-nologo", "-noconfig", "-utf8output", "-langversion:5", "-out:$exe",
        ("-r:" + (Join-Path $framework "System.dll")),
        ("-r:" + (Join-Path $framework "System.Core.dll"))) +
        @($sources[0..1] | ForEach-Object { Join-Path $project $_ })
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
    foreach ($id in $caseIds) {
        $line = @($runLog | Where-Object { $_ -match ("^(PASS|FAIL) " + [regex]::Escape($id) + "($| )") })
        $status = if ($line.Count -eq 1 -and $line[0].StartsWith("PASS")) { "PASS" } else { "FAIL" }
        $result.cases += [ordered]@{ id = $id; status = $status }
    }
    $summary = @($runLog | Where-Object { $_ -match "^BIRTH-GROUP-FAULT-SELECTION checks=" })
    if ($summary.Count -ne 1) { throw "Test did not finish" }
    $result.summary = $summary[0]
    $result.offline = if ($testExit -eq 0 -and $result.failures.Count -eq 0) { "PASS" } else { "FAIL" }
    $result.status = if ($result.offline -eq "PASS") { "GREEN" } else { "RED" }
} catch {
    $result.status = 'ERROR'
    $result.error = $_.Exception.Message
    $result.failures = @($result.failures) + @("harness-error: " + $_.Exception.Message)
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out "result.json") -Encoding utf8NoBOM
$failureCount = @($result.failures).Count
Write-Output ("BIRTH-GROUP-FAULT-SELECTION status=" + $result.status + " offline=" + $result.offline + " checks=" + $result.checks + " failures=" + $failureCount + " out=" + $Out)
if ($result.offline -ne "PASS") { exit 1 }
exit 0
