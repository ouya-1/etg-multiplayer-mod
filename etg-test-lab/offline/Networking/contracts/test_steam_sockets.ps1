param(
    [ValidateSet('Fixture', 'Candidate', 'Native', 'Adapter')][string]$Mode = 'Fixture',
    [string[]]$CandidateSources = @(),
    [string[]]$References = @(),
    [string]$CandidateFactory = 'EtgMultiplayer.SteamSocketsTests.ProductCandidateFactory',
    [string]$Case = '',
    [ValidateRange(1, 600)][int]$TimeoutSeconds = 30,
    [string]$OutputDirectory = '',
    [string]$BridgePath = ''
)

$ErrorActionPreference = 'Stop'
# PS7 适配（2026-09-29，迁移方案要求 agent 侧命令一律 pwsh 7）：不再拒绝 PSEdition 'Core'。
# 本脚本只依赖 .NET Framework 的 csc.exe 与 Diagnostics.Process，两代 PowerShell 行为一致；
# 已知差异只有一处：`Out-File -Encoding UTF8` 在 5.1 写 BOM、在 7 不写 BOM（本脚本自己的
# compile.log/run.log 消费方都能读两种，不构成证据差异）。
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$root = [IO.Path]::GetFullPath((Join-Path $env:TEMP 'next-round'))
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $root ('steam-sockets-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $run.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be a new child directory under TEMP/next-round.'
}
if (Test-Path -LiteralPath $run) { throw "Existing evidence is preserved: $run" }
if ($CandidateFactory -notmatch '^[A-Za-z_][A-Za-z0-9_.+]*$') { throw 'Invalid candidate type name.' }
# No product or bridge inputs in the default fixture self-test.
$casePrefix = @{ Fixture='F'; Candidate='C'; Native='N'; Adapter='A' }[$Mode]
if ($Case -and $Case -notmatch ('^' + $casePrefix + '\d{2}$')) {
    throw "Case does not belong to $Mode mode (expected $($casePrefix)01-style)."
}
$resolvedBridge = ''
if ($Mode -eq 'Fixture') {
    if ($CandidateSources.Count -or $References.Count -or $BridgePath -or $PSBoundParameters.ContainsKey('CandidateFactory')) {
        throw 'Fixture mode does not accept candidate code, references, factories or a native bridge.'
    }
} else {
    if (!$CandidateSources.Count) { throw "$Mode mode needs -CandidateSources (the product sources under test)." }
    if ($Mode -eq 'Native') {
        if (!$BridgePath) { throw 'Native mode needs -BridgePath (the built bridge DLL).' }
        $resolvedBridge = [IO.Path]::GetFullPath($BridgePath)
        if (!(Test-Path -LiteralPath $resolvedBridge -PathType Leaf)) { throw "BridgePath not found: $resolvedBridge" }
    } elseif ($BridgePath) { throw 'A built native bridge DLL is only accepted in Native mode.' }
}
$null = New-Item -ItemType Directory -Path $run
$runner = [ordered]@{
    schemaVersion = 1; startedUtc = [DateTime]::UtcNow.ToString('o')
    mode = $Mode; status = 'ERROR'; exitCode = 3; timedOut = $false
    productVerified = $false; outputDirectory = $run; detail = ''
}
$exitCode = 3
try {
    $fixture = Join-Path $PSScriptRoot '../../../support/steam-sockets'
    $sources = @('Contracts.cs', 'FakeNativeBridge.cs', 'TestSupport.cs', 'FixtureTests.cs', 'CandidateTests.cs') |
        ForEach-Object { Join-Path $fixture $_ }
    if ($Mode -eq 'Candidate') { $sources += $CandidateSources }
    elseif ($Mode -eq 'Native') { $sources += @((Join-Path $fixture 'NativeTests.cs')) + $CandidateSources }
    elseif ($Mode -eq 'Adapter') {
        # AdapterTests 用 DTO 级假 bridge（FakeBridgeExports.cs），两者都引用产品的 Sockets 绑定类型，
        # 所以它们只在 Adapter 模式参与编译。ConnectFlowTests 直接测产品的连接尝试状态机
        # （SteamConnectFlow），该产品源必须一起编译；调用方不要把它再放进 -CandidateSources：
        # 本脚本不去重，重复会把同一文件编两次。
        $sources += @((Join-Path $fixture 'AdapterTests.cs'), (Join-Path $fixture 'FakeBridgeExports.cs'),
            (Join-Path $fixture 'ReviewFixTests.cs'), (Join-Path $fixture 'ConnectFlowTests.cs'),
            (Resolve-EtgmSrc 'EtgMultiplayerSteamConnectFlow.cs')) + $CandidateSources
    }
    $compiled = foreach ($source in $sources) {
        $original = (Resolve-Path -LiteralPath $source).Path
        if ([IO.Path]::GetExtension($original) -ne '.cs') { throw "Not a C# source: $original" }
        $original
    }
    $referenceArgs = foreach ($reference in $References) {
        # The executable runs in $run; keep runtime references next to it, not source snapshots.
        $original = (Resolve-Path -LiteralPath $reference).Path
        $runtimeCopy = Join-Path $run ([IO.Path]::GetFileName($original))
        if (Test-Path -LiteralPath $runtimeCopy) { throw "Duplicate reference filename: $runtimeCopy" }
        Copy-Item -LiteralPath $original -Destination $runtimeCopy
        "-reference:$runtimeCopy"
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

    $exe = Join-Path $run 'SteamSocketsTests.exe'
    # -platform:x64 is required: the bridge is a native x64 DLL, and the product's
    # architecture check reads PE machine fields, where an AnyCPU exe reports 0x14c (IL).
    $compileArgs = @('-nologo', '-codepage:65001', '-langversion:5', '-platform:x64', '-target:exe',
        '-main:EtgMultiplayer.SteamSocketsTests.HarnessProgram', '-reference:System.Web.Extensions.dll', "-out:$exe")
    $compileArgs += @($referenceArgs) + @($compiled)
    $compileLog = @(& $compiler @compileArgs 2>&1)
    $compilerExit = $LASTEXITCODE
    $compileLog | Out-File -LiteralPath (Join-Path $run 'compile.log') -Encoding UTF8
    if ($compilerExit -ne 0) { throw "C# 5 compilation failed (exit $compilerExit). See compile.log." }

    $filter = if ($Case) { $Case } else { 'ALL' }
    $arguments = @($Mode, ('"{0}"' -f $run), $CandidateFactory, $filter)
    if ($Mode -eq 'Native') { $arguments += ('"{0}"' -f $resolvedBridge) }
    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = $exe
    $startInfo.Arguments = $arguments -join ' '
    $startInfo.WorkingDirectory = $run
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $process = New-Object Diagnostics.Process
    $process.StartInfo = $startInfo
    try {
        $null = $process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $runner.timedOut = $true
            # Only this test process, never a game/Steam process.
            $process.Kill()
            $process.WaitForExit()
        }
        $stdout.Result | Out-File -LiteralPath (Join-Path $run 'run.log') -Encoding UTF8
        $stderr.Result | Out-File -LiteralPath (Join-Path $run 'stderr.log') -Encoding UTF8
        if ($runner.timedOut) { throw "Test process exceeded $TimeoutSeconds seconds and was terminated." }
        $exitCode = $process.ExitCode
    }
    finally { $process.Dispose() }
    $resultFile = Join-Path $run 'results.json'
    if (-not (Test-Path -LiteralPath $resultFile)) { throw 'Test process produced no structured report.' }
    $result = Get-Content -LiteralPath $resultFile -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($exitCode -notin @(0, 1, 2)) { throw "Unexpected test process exit: $exitCode" }
    if ($Mode -eq 'Fixture' -and ($result.scope -cne 'fixture-self-test' -or $result.productVerified -ne $false)) {
        throw 'Fixture results cannot claim product validation.'
    }
    $expectedCode = if ($result.failed -gt 0) { 1 } elseif ($result.blocked -gt 0) { 2 } else { 0 }
    if ($expectedCode -ne $exitCode -or @($result.cases).Count -eq 0) { throw 'Report and process exit disagree.' }
    $result.cases | Export-Csv -LiteralPath (Join-Path $run 'cases.csv') -NoTypeInformation -Encoding UTF8
    $runner.status = $result.status
    $runner.detail = $result.verificationLimit
    Get-Content -LiteralPath (Join-Path $run 'run.log')
}
catch {
    $exitCode = 3
    $runner.status = 'ERROR'
    $runner.detail = $_.Exception.Message
    Write-Output ("RUNNER_ERROR " + $runner.detail)
}
finally {
    $runner.exitCode = $exitCode
    $runner | ConvertTo-Json -Depth 6 | Out-File -LiteralPath (Join-Path $run 'runner.json') -Encoding UTF8
}
Write-Output "STEAM_SOCKETS_EVIDENCE $run"
Write-Output "STEAM_SOCKETS_EXIT $exitCode"
exit $exitCode
