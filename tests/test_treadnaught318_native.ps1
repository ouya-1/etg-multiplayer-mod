#Requires -Version 7.0
# #318：复用 #88 真实 TankTreaderRoom 路线，另读本轮视觉 TSV；不改旧 #88 的验收记录。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(30,1800)][int]$Seconds = 900,
    [ValidateRange(120,2400)][int]$TimeoutSeconds = 1200,
    [switch]$CompileOnly,
    [switch]$LaunchGame
)
$ErrorActionPreference = 'Stop'
if ($CompileOnly -eq $LaunchGame) { throw 'Choose exactly one of CompileOnly or LaunchGame.' }
$root = Split-Path -Parent $PSScriptRoot
$fixture = Join-Path $PSScriptRoot 'fixtures/boss-presentation-treadnaught-room'
$nativeEntry = Join-Path $fixture 'run.ps1'
$product = [IO.Path]::GetFullPath($ProductPath)
$target = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $target.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Out must be under this candidate repository build/.' }
if ((Test-Path -LiteralPath $target) -or -not (Test-Path -LiteralPath $product -PathType Leaf)) { throw 'Fresh Out and an existing candidate DLL required.' }
if ([IO.Path]::GetFileName($product) -cne 'EtgMultiplayerMod.dll') { throw 'Candidate must be named EtgMultiplayerMod.dll.' }
if ($LaunchGame -and @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count -gt 0) { throw 'REFUSED: EtG process already active; no process ownership.' }
$null = New-Item -ItemType Directory -Path $target
$nativeOut = Join-Path $target 'native'
$sha = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
$inputs = @('src/EtgMultiplayerTreadnaughtPresentationWire.cs', 'src/EtgMultiplayerTreadnaughtPresentation.cs',
    'src/EtgMultiplayerMod.cs', 'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerWorld.cs',
    'src/EtgMultiplayerTransportPolicy.cs', 'tests/analyze_treadnaught318_visual.py',
    'tests/test_treadnaught318_native.ps1',
    'tests/fixtures/boss-presentation-treadnaught-room/RealPlayBossPresentationTreadnaught.cs',
    'tests/fixtures/boss-presentation-treadnaught-room/fixture.json',
    'tests/fixtures/boss-presentation-treadnaught-room/route.json',
    'tests/fixtures/boss-presentation-treadnaught-room/run.ps1', 'tests/run_real_play_probe.ps1')
$inputIdentity = @($inputs | ForEach-Object { [ordered]@{ path = $_; sha256 = (Get-FileHash -LiteralPath (Join-Path $root $_)).Hash } })
$receipt = [ordered]@{ schema = 1; issue = 318; status = 'blocked'; product = $product; productSha256 = $sha;
    compileOnly = [bool]$CompileOnly; nativeExecuted = $false; nativeStorageIsolationVerified = $false;
    productAcceptance = $false; issueClosureEligible = $false; inputs = $inputIdentity;
    startedUtc = [DateTime]::UtcNow.ToString('o'); executionExit = $null; analyzerExit = $null; error = $null }
$raw = Join-Path $target 'wrapper.log'
try {
    if ($CompileOnly) {
        $command = [ordered]@{ CompileOnly = $true; ProductPath = $product; OutputDirectory = $nativeOut;
            BossPresentationFixtureSource = (Join-Path $fixture 'RealPlayBossPresentationTreadnaught.cs');
            BossPresentationFixtureId = 'boss-presentation-treadnaught-room'; RoutePlan = (Join-Path $fixture 'route.json') }
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @command *>&1 | Tee-Object -FilePath $raw
        $receipt.executionExit = $LASTEXITCODE
        if ($LASTEXITCODE -eq 0) { $receipt.status = 'passed' }
    } else {
        $receipt.nativeExecuted = $true
        # run.ps1 给原生 runner 传长期授权的两个开关，并保存备份/加载与进程归属回执。
        & $nativeEntry -ProductPath $product -Out $nativeOut -Seconds $Seconds -TimeoutSeconds $TimeoutSeconds -LaunchGame *>&1 | Tee-Object -FilePath $raw
        $receipt.executionExit = $LASTEXITCODE
        $analysis = Join-Path $target 'visual-analysis.json'
        & python -I (Join-Path $PSScriptRoot 'analyze_treadnaught318_visual.py') $nativeOut --out $analysis *>&1 | Tee-Object -FilePath $raw -Append
        $receipt.analyzerExit = $LASTEXITCODE
        $wrapperResult = Join-Path $nativeOut 'wrapper-result.json'
        if ((Test-Path -LiteralPath $wrapperResult) -and (Test-Path -LiteralPath $analysis)) {
            $transport = Get-Content -LiteralPath $wrapperResult -Raw | ConvertFrom-Json
            $visual = Get-Content -LiteralPath $analysis -Raw | ConvertFrom-Json
            $receipt.transportPassed = $transport.transportPassed -eq $true
            $receipt.visualStatus = $visual.status
            if ($receipt.executionExit -eq 0 -and $receipt.transportPassed -and $visual.status -eq 'passed') { $receipt.status = 'passed' }
            elseif ($visual.status -eq 'failed') { $receipt.status = 'failed' }
        }
    }
} catch {
    $receipt.error = $_.Exception.Message
    $receipt.status = 'blocked'
} finally {
    $after = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
    $receipt.productUnchanged = $after -eq $sha
    if (-not $receipt.productUnchanged) { $receipt.status = 'blocked'; $receipt.error = 'Candidate DLL changed during execution.' }
    $receipt.finishedUtc = [DateTime]::UtcNow.ToString('o')
    $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $target 'treadnaught318-result.json') -Encoding utf8NoBOM
}
Write-Output ('TREADNAUGHT318_RESULT=' + $receipt.status)
if ($receipt.status -eq 'passed') { exit 0 }
if ($receipt.status -eq 'failed') { exit 1 }
exit 2
