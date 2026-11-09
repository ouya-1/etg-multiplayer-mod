param([string]$ProductPath, [string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$tool = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\build_review_candidate.ps1'
$tokens = $null
$parseErrors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($tool, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count -gt 0) { throw ($parseErrors | ForEach-Object Message | Out-String) }
$text = $ast.Extent.Text
$checks = 1
$commands = @($ast.FindAll({ param($node) $node -is [System.Management.Automation.Language.CommandAst] }, $true))
if (@($commands | Where-Object { $_.GetCommandName() -eq 'Get-FileHash' }).Count -gt 0) { throw 'Obsolete hash command' }
if ($text -match 'SHA256|Compare-Identity|Get-FullIdentity|identityBefore|identityAfter|identityFence|beforeDelete|afterDelete|\$localDir') { throw 'Obsolete identity or cleanup-volume bookkeeping' }
$checks += 2

$parameters = @($ast.ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath })
foreach ($parameter in @('PlanOnly', 'RetainCandidate', 'OutputDirectory', 'SourceDirectory', 'Target', 'ProductPath')) {
    if ($parameters -notcontains $parameter) { throw ('Missing parameter: ' + $parameter) }
    $checks++
}
if (-not $text.Contains("Join-Path `$tempRoot ('issue4-candidate-build-' + [guid]::NewGuid().ToString('N'))")) { throw 'Missing private TEMP output default' }
if (-not $text.Contains("`$fixture = Assert-Under `$fixture `$tempRoot 'fixture'")) { throw 'Missing TEMP output boundary check' }
if (-not $text.Contains("Join-Path `$fixture 'result.json'")) { throw 'Report is not in private output' }
$checks += 3

foreach ($command in ($commands | Where-Object { $_.GetCommandName() -eq 'Start-Process' })) {
    if (-not $command.Extent.Text.Contains('-FilePath $rules.csc')) { throw 'Unexpected process launch' }
    if (-not $command.Extent.Text.Contains('-WindowStyle Hidden')) { throw 'Compiler window is not hidden' }
    if (-not $command.Extent.Text.Contains('-WorkingDirectory $compileDir')) { throw 'Compiler does not use private scratch directory' }
    $checks += 3
}
foreach ($required in @('Get-EntryRules $roots.entry', 'PRODUCT_COMPILE_FAILED', 'Get-LiveFixtureProcesses $fixture', 'Assert-NoReparseAncestors $fixture', 'Assert-TreeNoReparse $fixture', 'Get-ChildTerminal $compileChild')) {
    if (-not $text.Contains($required)) { throw ('Missing existing build or cleanup check: ' + $required) }
    $checks++
}
foreach ($command in ($commands | Where-Object { $_.GetCommandName() -eq 'Remove-Item' })) {
    if ($command.Extent.Text -notmatch '-LiteralPath \$(compileDir|privateOut)\b') { throw 'Deletion is not limited to private outputs' }
    $checks++
}
Write-Output ("PASS static candidate-build checks=" + $checks + "; compiler not invoked")

if (-not $ProductPath -and -not $OutputDirectory) { return }
if (-not $ProductPath -or -not $OutputDirectory) { throw 'Plan controls require ProductPath and a fresh TEMP OutputDirectory' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Plan controls output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Plan controls output already exists' }
$null = New-Item -ItemType Directory -Path $output
$project = Split-Path -Parent $PSScriptRoot
$productPlan = Join-Path $output 'product-plan'
$probePlan = Join-Path $output 'probe-plan'
& $tool -PlanOnly -OutputDirectory $productPlan
& $tool -PlanOnly -Target Probe -ProductPath $ProductPath -OutputDirectory $probePlan
$product = Get-Content -LiteralPath (Join-Path $productPlan 'result.json') -Raw | ConvertFrom-Json
$probe = Get-Content -LiteralPath (Join-Path $probePlan 'result.json') -Raw | ConvertFrom-Json
foreach ($result in @($product, $probe)) {
    if (-not $result.ok -or $result.mode -ne 'PlanOnly' -or $result.stage -ne 'plan-only' -or $result.cases[0].ran) { throw 'Plan result incorrectly reports compilation' }
    if (@(Compare-Object @('-noconfig') $result.authority.commandLineFlags).Count) { throw 'Compiler command-line flags missing from plan' }
    if (Test-Path -LiteralPath (Join-Path $result.fixture.root 'compile')) { throw 'Plan created compile scratch' }
    if ($result.retained) { throw 'Plan retained a candidate' }
}
if ($product.target -ne 'Product' -or $product.inputs.sources -ne @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -File).Count) { throw 'Default target does not compile the product source set' }
if ($product.inputs.resources -le 0 -or $product.inputs.probeSources.Count -ne 0 -or $product.inputs.productPath) { throw 'Probe inputs leaked into product mode' }
if ($product.authority.referenceKeys -notcontains 'managed:UnityEngine.ImageConversionModule.dll') { throw 'Product image conversion reference missing' }
if ($probe.target -ne 'Probe' -or $probe.inputs.resources -ne 0 -or $probe.inputs.productPath -ne [IO.Path]::GetFullPath($ProductPath)) { throw 'Wrong probe input scope' }
$runnerText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'))
$nativeBlock = [regex]::Match($runnerText, '(?ms)^\s*\$fixture = Join-Path \$run ''RealPlayProbe\.dll''[ \t]*\r?\n(?<compile>[ \t]*& .+?)^\s*if \(\$LASTEXITCODE').Groups['compile'].Value
if (-not $nativeBlock) { throw 'Native probe compile declaration missing from test input' }
$expectedSources = @([regex]::Matches($nativeBlock, '\(Join-Path \$inputs ''([^'']+\.cs)''\)') | ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -ne 'RealPlayNamedBossFixture.cs' }) + @('TestDesktopGuard.cs')
if ($probe.inputs.sources -ne $expectedSources.Count -or @(Compare-Object $expectedSources $probe.inputs.probeSources).Count) { throw 'Probe source list differs from the native runner' }
if ($probe.inputs.probeSources -notcontains 'RealPlayRecoveryTrace.cs') { throw 'Recovery tracer missing from probe' }
$expectedFlags = @('-nologo', '-nostdlib+', '-codepage:65001', '-langversion:5', '-target:library')
if (@(Compare-Object $expectedFlags $probe.authority.flags).Count) { throw 'Probe flags differ from the native runner' }
$expectedReferences = @('managed:mscorlib.dll', 'managed:System.dll', 'managed:System.Core.dll',
    'managed:Assembly-CSharp.dll', 'managed:Assembly-CSharp-firstpass.dll', 'managed:PlayMaker.dll',
    'managed:UnityEngine.dll', 'managed:UnityEngine.CoreModule.dll', 'managed:UnityEngine.PhysicsModule.dll',
    'managed:UnityEngine.Physics2DModule.dll', 'managed:UnityEngine.AnimationModule.dll', 'managed:UnityEngine.ScreenCaptureModule.dll',
    'managed:UnityEngine.JSONSerializeModule.dll', 'managed:UnityEngine.ParticleSystemModule.dll',
    'managed:UnityEngine.IMGUIModule.dll', 'managed:UnityEngine.TextRenderingModule.dll',
    'bepinex:BepInEx.dll', 'bepinex:0Harmony.dll', 'product:')
if ($probe.inputs.references -ne $expectedReferences.Count -or @(Compare-Object $expectedReferences $probe.authority.referenceKeys).Count) { throw 'Probe references differ from the native runner' }

$negativeCases = @(
    @{ name = 'missing-product-argument'; arguments = @{ Target = 'Probe' }; message = 'PROBE_PRODUCT_REQUIRED' },
    @{ name = 'probe-source-override'; arguments = @{ Target = 'Probe'; ProductPath = $ProductPath; SourceDirectory = (Join-Path $project 'src') }; message = 'PROBE_SOURCE_DIRECTORY_UNSUPPORTED' },
    @{ name = 'product-reference-argument'; arguments = @{ ProductPath = $ProductPath }; message = 'PRODUCT_PATH_REQUIRES_PROBE' },
    @{ name = 'missing-product-file'; arguments = @{ Target = 'Probe'; ProductPath = (Join-Path $output 'absent.dll') }; message = 'REFERENCE_MISSING' }
)
foreach ($case in $negativeCases) {
    $caseOutput = Join-Path $output $case.name
    $arguments = $case.arguments
    $failure = ''
    try { & $tool @arguments -PlanOnly -OutputDirectory $caseOutput }
    catch { $failure = $_.Exception.Message }
    if (-not $failure.Contains($case.message)) { throw ('Expected input error not reported: ' + $case.name + ': ' + $failure) }
    if ($case.name -eq 'missing-product-file') {
        $failedResult = Get-Content -LiteralPath (Join-Path $caseOutput 'result.json') -Raw | ConvertFrom-Json
        if ($failedResult.ok -or $failedResult.cases.Count -ne 0 -or $failedResult.failure -notlike '*REFERENCE_MISSING*') { throw 'Missing reference reported as a successful plan or compile' }
    } elseif (Test-Path -LiteralPath $caseOutput) { throw 'Invalid mode wrote an output directory' }
}
$helperCases = @(
    @{ target = 'FailureDump'; sources = @('ProbeFailureDump.cs'); refs = @('framework:System.Runtime.Serialization.dll'); flags = @('-nologo', '-codepage:65001', '-langversion:5', '-target:exe'); commandFlags = @() },
    @{ target = 'DesktopCapture'; sources = @('ProbeDesktopCapture.cs'); refs = @('framework:System.Runtime.Serialization.dll', 'framework:System.Drawing.dll'); flags = @('-nologo', '-codepage:65001', '-langversion:5', '-target:exe'); commandFlags = @() },
    @{ target = 'EarlyIsolation'; sources = @('ProbeSaveIsolationPatcher.cs', 'ProbePlatformIsolationPatcher.cs', 'ProbePlatformPolicy.cs'); refs = @('managed:mscorlib.dll', 'managed:System.dll', 'managed:System.Core.dll', 'bepinex:Mono.Cecil.dll'); flags = @('-nologo', '-nostdlib+', '-codepage:65001', '-langversion:5', '-target:library'); commandFlags = @('-noconfig') },
    @{ target = 'WindowLayout'; sources = @('ProbeWindowNative.cs'); refs = @('framework:mscorlib.dll', 'framework:System.dll'); flags = @('-nologo', '-nostdlib+', '-codepage:65001', '-langversion:5', '-target:library'); commandFlags = @('-noconfig') },
    @{ target = 'NetworkProxy'; sources = @('R1FaultEngine.cs','R1UdpFaultProxy.cs'); refs = @('framework:mscorlib.dll', 'framework:System.dll', 'framework:System.Core.dll'); flags = @('-nologo', '-nostdlib+', '-codepage:65001', '-langversion:5', '-target:library'); commandFlags = @('-noconfig') }
)
foreach ($case in $helperCases) {
    $helperOutput = Join-Path $output ($case.target + '-plan')
    & $tool -Target $case.target -PlanOnly -OutputDirectory $helperOutput
    $helper = Get-Content -LiteralPath (Join-Path $helperOutput 'result.json') -Raw | ConvertFrom-Json
    if (-not $helper.ok -or $helper.cases[0].ran -or $helper.inputs.productPath -or $helper.inputs.resources -ne 0) { throw 'Wrong helper plan scope' }
    if (@(Compare-Object $case.sources $helper.inputs.probeSources).Count) { throw ('Wrong helper sources: ' + $case.target) }
    if (@(Compare-Object $case.refs $helper.authority.referenceKeys).Count) { throw ('Wrong helper explicit references: ' + $case.target) }
    if (@(Compare-Object $case.flags $helper.authority.flags).Count) { throw ('Wrong helper compiler flags: ' + $case.target) }
    if ($helper.authority.commandLineFlags.Count -ne $case.commandFlags.Count -or
        ($case.commandFlags.Count -gt 0 -and @(Compare-Object $case.commandFlags $helper.authority.commandLineFlags).Count)) { throw ('Wrong helper command-line flags: ' + $case.target) }
    if ($case.target -eq 'WindowLayout' -and ($helper.inputs.extractedSource.parsed -ne $true -or
        $helper.inputs.extractedSource.scratchWritten -ne $false -or (Test-Path -LiteralPath (Join-Path $helperOutput 'compile')))) { throw 'Window plan misreports extracted source/scratch creation' }
}
$nativeOutput = Join-Path $output 'MonoGc-plan'
& $tool -Target MonoGc -PlanOnly -OutputDirectory $nativeOutput
$native = Get-Content -LiteralPath (Join-Path $nativeOutput 'result.json') -Raw | ConvertFrom-Json
if (-not $native.ok -or $native.cases[0].ran -or $native.inputs.sources -ne 1 -or
    @($native.inputs.probeSources)[0] -ne 'NativeGcObserver.c' -or $native.inputs.references -ne 0 -or
    $native.inputs.resources -ne 0 -or $native.authority.flags -notcontains '/LD' -or
    $native.authority.flags -notcontains '/TC' -or $native.authority.commandLineFlags.Count -ne 0) {
    throw 'Mono collector helper plan differs from private native compile scope'
}
if (@($native.authority.flags | Where-Object { $_ -eq '/I"' }).Count -gt 0) { throw 'Native include arguments were flattened' }
$dragunOutput = Join-Path $output 'DragunIntroTests-plan'
& $tool -Target DragunIntroTests -PlanOnly -OutputDirectory $dragunOutput
$dragun = Get-Content -LiteralPath (Join-Path $dragunOutput 'result.json') -Raw | ConvertFrom-Json
$dragunSources = @('EtgMultiplayerDragunIntroTransport.cs','EtgMultiplayerDragunIntroWire.cs',
    'EtgMultiplayerBossChildrenWire.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs',
    'DragunIntroTransportTests.cs','EtgMultiplayerDragunIntroCapture.cs')
if (-not $dragun.ok -or $dragun.cases[0].ran -or $dragun.inputs.sources -ne 7 -or
    $dragun.inputs.references -ne 0 -or $dragun.inputs.resources -ne 0 -or
    $dragun.authority.flags -notcontains '-target:exe' -or
    @(Compare-Object $dragunSources $dragun.inputs.probeSources).Count) {
    throw 'Dragun test compile plan differs from the existing test source set'
}
$summary = [ordered]@{ staticChecks = $checks; planCases = 4 + $helperCases.Count; negativeCases = $negativeCases.Count
    probeSources = $probe.inputs.sources; probeReferences = $probe.inputs.references; probeResources = $probe.inputs.resources
    compilerInvoked = $false; ok = $true }
$summary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'test-summary.json') -Encoding utf8NoBOM
Write-Output ('PASS candidate-build plan controls=' + (3 + $helperCases.Count + $negativeCases.Count) + '; compiler not invoked; result=' + (Join-Path $output 'test-summary.json'))
