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
# compile.log/run.log/inputs.csv 消费方都能读两种，不构成证据差异）。
$project = Split-Path -Parent $PSScriptRoot
$root = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round'))
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $root ('steam-sockets-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $run.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be a new child directory under build/next-round.'
}
if (Test-Path -LiteralPath $run) { throw "Existing evidence is preserved: $run" }
if ($CandidateFactory -notmatch '^[A-Za-z_][A-Za-z0-9_.+]*$') { throw 'Invalid candidate type name.' }
if ($Case -and $Case -notmatch '^[FCNA]\d{2}$') { throw 'Case must be F01-style, C01-style, N01-style or A01-style.' }
$resolvedBridge = ''
if ($Mode -eq 'Native') {
    if (-not $BridgePath) { throw 'Native mode needs -BridgePath (the built bridge DLL).' }
    if ($CandidateSources.Count -eq 0) { throw 'Native mode needs -CandidateSources (the product sources under test).' }
    $resolvedBridge = [IO.Path]::GetFullPath($BridgePath)
    if (-not (Test-Path -LiteralPath $resolvedBridge -PathType Leaf)) { throw "BridgePath not found: $resolvedBridge" }
}
if ($Mode -eq 'Adapter' -and $CandidateSources.Count -eq 0) {
    throw 'Adapter mode needs -CandidateSources (the product sources under test).'
}
if ($Mode -eq 'Fixture' -and ($CandidateSources.Count -gt 0 -or $References.Count -gt 0)) {
    throw 'Fixture mode cannot compile candidate code; use Candidate mode.'
}
$null = New-Item -ItemType Directory -Path $run
$runner = [ordered]@{
    schemaVersion = 1; startedUtc = [DateTime]::UtcNow.ToString('o')
    mode = $Mode; status = 'ERROR'; exitCode = 3; timedOut = $false
    productVerified = $false; outputDirectory = $run; detail = ''
}
$exitCode = 3
try {
    $fixture = Join-Path $PSScriptRoot 'steam-sockets'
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
            (Join-Path $project 'src\EtgMultiplayerSteamConnectFlow.cs')) + $CandidateSources
    }
    $manifest = New-Object System.Collections.Generic.List[object]
    $compiled = New-Object System.Collections.Generic.List[string]
    $index = 0
    foreach ($source in $sources) {
        $original = (Resolve-Path -LiteralPath $source).Path
        if ([IO.Path]::GetExtension($original) -ne '.cs') { throw "Not a C# source: $original" }
        $before = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
        $snapshot = Join-Path $run ('{0:D3}-{1}' -f $index, [IO.Path]::GetFileName($original))
        Copy-Item -LiteralPath $original -Destination $snapshot
        $copied = (Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
        $after = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
        if ($before -ne $copied -or $after -ne $copied) {
            throw "Source changed while snapshotting this invocation; retry without freezing other work: $original"
        }
        $manifest.Add([pscustomobject]@{ kind = 'compiled-source'; original = $original; snapshot = $snapshot; sha256 = $copied })
        $compiled.Add($snapshot)
        $index++
    }
    $referenceArgs = New-Object System.Collections.Generic.List[string]
    foreach ($reference in $References) {
        $original = (Resolve-Path -LiteralPath $reference).Path
        $snapshot = Join-Path $run ([IO.Path]::GetFileName($original))
        if (Test-Path -LiteralPath $snapshot) { throw "Duplicate reference filename: $snapshot" }
        $before = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
        Copy-Item -LiteralPath $original -Destination $snapshot
        $copied = (Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
        if ($before -ne $copied -or $before -ne (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash) {
            throw "Reference changed while snapshotting: $original"
        }
        $manifest.Add([pscustomobject]@{ kind = 'reference'; original = $original; snapshot = $snapshot; sha256 = $copied })
        $referenceArgs.Add("-reference:$snapshot")
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $manifest.Add([pscustomobject]@{ kind = 'compiler'; original = $compiler; snapshot = ''; sha256 = (Get-FileHash -LiteralPath $compiler -Algorithm SHA256).Hash })
    $runnerSnapshot = Join-Path $run 'runner.ps1'
    Copy-Item -LiteralPath $PSCommandPath -Destination $runnerSnapshot
    $manifest.Add([pscustomobject]@{ kind = 'runner'; original = $PSCommandPath; snapshot = $runnerSnapshot; sha256 = (Get-FileHash -LiteralPath $runnerSnapshot -Algorithm SHA256).Hash })
    $manifest | Export-Csv -LiteralPath (Join-Path $run 'inputs.csv') -NoTypeInformation -Encoding UTF8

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
