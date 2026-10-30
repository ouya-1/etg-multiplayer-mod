param(
    [Parameter(Mandatory = $true)][ValidateSet('pickup-sweep-2p')][string]$Case,
    [Parameter(Mandatory = $true)][ValidateSet('Native','Offline','Compile')][string]$Mode,
    [string]$ProductPath,
    [Parameter(Mandatory = $true)][string]$Out,
    [ValidateSet(2,3,4)][int]$Roles = 2,
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 900)
# #239 plan v5 §8.1 AC4 entry: the literal command in the report is
#   pwsh -NoProfile -File tests/test_pickup_sweep_native.ps1 -Case pickup-sweep-2p -Mode Native
#        -ProductPath <frozen DLL> -Out <new dir>
# Mode Native launches the two-peer probe through tests/run_real_play_probe.ps1 -PickupSweep and then
# judges the collected outputs.  Mode Offline only judges an existing run directory (no game process).
# Mode Compile reproduces the runner's own probe csc step (same source list parsed out of the runner,
# same references, same guard truncation) and launches nothing: that is the G5 compile-only gate.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$analyzer = Join-Path $PSScriptRoot 'analyze_pickup_sweep.ps1'
foreach ($tool in @($runner, $analyzer)) {
    if (-not (Test-Path -LiteralPath $tool)) { throw ('missing tool: ' + $tool) }
}
# The runner deploys the candidate copy as BepInEx/plugins/EtgMultiplayerMod.dll and compares hashes under
# that fixed name, so a frozen artifact with a different basename (e.g. EtgMultiplayerMod-239-a1-frozen.dll)
# is normalized first: copied to a stable build path under that exact name, both hashes recorded and the
# copy verified byte-identical.  The frozen source file itself is never modified.
function Resolve-NormalizedProduct([string]$path) {
    $full = [IO.Path]::GetFullPath($path)
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { throw ('product DLL missing: ' + $full) }
    $sourceSha = (Get-FileHash -LiteralPath $full).Hash
    if ((Split-Path -Leaf $full) -ceq 'EtgMultiplayerMod.dll') {
        return [pscustomobject]@{ Path = $full; SourcePath = $full; SourceSha256 = $sourceSha
            DestinationSha256 = $sourceSha; Copied = $false; NormalizedPath = $null }
    }
    $normalizedDir = Join-Path $project 'build\239-product-normalized'
    $null = New-Item -ItemType Directory -Path $normalizedDir -Force
    $destination = Join-Path $normalizedDir 'EtgMultiplayerMod.dll'
    Copy-Item -LiteralPath $full -Destination $destination -Force
    $destinationSha = (Get-FileHash -LiteralPath $destination).Hash
    if ($destinationSha -cne $sourceSha) { throw 'normalized product copy changed bytes; refusing to run.' }
    # Write-Host, not Write-Output: a function's output stream is captured by the caller, and this line is
    # informational.  Keeping the return value a single object is what makes $productInfo.Path well-defined.
    Write-Host ('PICKUP-SWEEP-PRODUCT normalized source=' + $full + ' sourceSha256=' + $sourceSha +
        ' destination=' + $destination + ' destinationSha256=' + $destinationSha)
    return [pscustomobject]@{ Path = $destination; SourcePath = $full; SourceSha256 = $sourceSha
        DestinationSha256 = $destinationSha; Copied = $true; NormalizedPath = $destination }
}
# Native mode must hand the runner a *fresh* output path (the runner refuses an existing directory),
# so the wrapper only creates directories for the judging modes.
if ($Mode -ne 'Native' -and -not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Path $Out }
$run = [IO.Path]::GetFullPath($Out)
$analysisPath = Join-Path $run 'pickup-sweep-analysis.json'
$probeExit = 0
$productInfo = $null
if ($Mode -eq 'Compile') {
    if (-not $ProductPath) { throw 'Compile mode needs -ProductPath (the product DLL the probe compiles against).' }
    $productInfo = Resolve-NormalizedProduct $ProductPath
    $product = $productInfo.Path
    $game = Split-Path -Parent $project
    $managed = Join-Path $game 'EtG_Data\Managed'
    $runnerText = [IO.File]::ReadAllText($runner)
    $start = $runnerText.IndexOf('$fixture = Join-Path $run ''RealPlayProbe.dll''')
    if ($start -lt 0) { throw 'probe compile start marker missing from the runner.' }
    $end = $runnerText.IndexOf('$guard @refs', $start)
    if ($end -lt 0) { throw 'probe compile end marker missing from the runner.' }
    $block = $runnerText.Substring($start, $end - $start)
    $names = @([regex]::Matches($block, 'Join-Path \$inputs ''([^'']+)''') | ForEach-Object { $_.Groups[1].Value })
    if ($names.Count -lt 10) { throw ('probe compile source list parsed too small: ' + $names.Count) }
    $work = Join-Path $run 'compile'
    $null = New-Item -ItemType Directory -Path $work -Force
    $sources = [Collections.Generic.List[string]]::new()
    foreach ($name in $names) {
        # `RealPlayNamedBossFixture.cs` 在 runner 的编译块里是**条件**项：只有给了 boss fixture 源时
        # 才会被拷成这个名字（`$(if ($BossPresentationFixtureSource) { … })`，见 f6ee9977）。
        # 本门没有 boss fixture 源，所以它不在源清单里 —— 这与 runner 自己的解析规则一致，
        # 不是"允许缺文件"（其余每个名字仍然必须存在）。
        if ($name -eq 'RealPlayNamedBossFixture.cs' -and -not $env:ETGM_PROBE_NAMED_FIXTURE) { continue }
        $source = Join-Path $PSScriptRoot $name
        if (-not (Test-Path -LiteralPath $source)) { throw ('probe source missing: ' + $source) }
        $target = Join-Path $work $name
        Copy-Item -LiteralPath $source -Destination $target -Force
        $sources.Add($target)
    }
    # Same guard truncation the runner performs before compiling (its guard write precedes the csc line).
    $guardSource = Join-Path $PSScriptRoot 'TestDesktopGuard.cs'
    $guardText = [IO.File]::ReadAllText($guardSource)
    $guardText = $guardText.Substring(0, $guardText.IndexOf('public sealed partial class FourPlayerScenario'))
    $guard = Join-Path $work 'TestDesktopGuard.cs'
    [IO.File]::WriteAllText($guard, $guardText)
    $sources.Add($guard)
    $refs = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','PlayMaker.dll',
        'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ScreenCaptureModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ParticleSystemModule.dll',
        'UnityEngine.IMGUIModule.dll','UnityEngine.TextRenderingModule.dll') | ForEach-Object { "-r:$managed\$_" }
    $refs += @("-r:$game\BepInEx\core\BepInEx.dll","-r:$game\BepInEx\core\0Harmony.dll","-r:$product")
    $fixture = Join-Path $run 'RealPlayProbe.dll'
    $logPath = Join-Path $run 'probe-compile.log'
    $compileArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:library',"-out:$fixture")
    $compileArgs += $sources
    $compileArgs += $refs
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @compileArgs 2>&1 | Tee-Object -FilePath $logPath
    $compileExit = $LASTEXITCODE
    $record = [ordered]@{
        case = $Case
        mode = $Mode
        verdict = $(if ($compileExit -eq 0) { 'PASS' } else { 'FAIL' })
        compileExitCode = $compileExit
        sources = @($sources | ForEach-Object { [ordered]@{ path = $_; sha256 = (Get-FileHash -LiteralPath $_).Hash } })
        productPath = $product
        productSha256 = (Get-FileHash -LiteralPath $product).Hash
        productSourcePath = $productInfo.SourcePath
        productSourceSha256 = $productInfo.SourceSha256
        productNormalized = $productInfo.Copied
        productNormalizedPath = $productInfo.NormalizedPath
        output = $fixture
        log = $logPath
        finishedAt = (Get-Date).ToString('o')
    }
    [IO.File]::WriteAllText((Join-Path $run 'pickup-sweep-compile.json'), ($record | ConvertTo-Json -Depth 6))
    Write-Output ('PICKUP-SWEEP-COMPILE ' + $record.verdict + ' sources=' + $sources.Count + ' productSha256=' + $record.productSha256 + ' log=' + $logPath)
    if ($compileExit -ne 0) { exit $compileExit }
    exit 0
}
if ($Mode -eq 'Native') {
    if (-not $ProductPath) { throw 'Native mode needs -ProductPath (the frozen product DLL this run judges).' }
    $productInfo = Resolve-NormalizedProduct $ProductPath
    $product = $productInfo.Path
    Write-Output ('PICKUP-SWEEP-NATIVE case=' + $Case + ' product=' + $product + ' sha256=' + $productInfo.DestinationSha256 +
        ' source=' + $productInfo.SourcePath + ' sourceSha256=' + $productInfo.SourceSha256)
    $arguments = @('-NoProfile', '-File', $runner, '-LaunchGame', '-PickupSweep', '-UserAuthorizedLive',
        '-SaveProtectionWaived', '-RoleCount', $Roles, '-FloorCount', '2', '-OutputDirectory', $run,
        '-TimeoutSeconds', $TimeoutSeconds, '-ProductPath', $product)
    & pwsh @arguments
    $probeExit = $LASTEXITCODE
    Write-Output ('PICKUP-SWEEP-NATIVE probe exit=' + $probeExit)
}
& pwsh -NoProfile -File $analyzer -Run $run -Out $analysisPath
$analysisExit = $LASTEXITCODE
$verdict = if ($analysisExit -eq 0) { 'PASS' } else { 'FAIL' }
$record = [ordered]@{
    case = $Case
    mode = $Mode
    verdict = $verdict
    probeExitCode = $probeExit
    analysisExitCode = $analysisExit
    productPath = $(if ($productInfo) { $productInfo.Path } else { $null })
    productSha256 = $(if ($productInfo) { $productInfo.DestinationSha256 } else { $null })
    productSourcePath = $(if ($productInfo) { $productInfo.SourcePath } else { $null })
    productSourceSha256 = $(if ($productInfo) { $productInfo.SourceSha256 } else { $null })
    productNormalized = $(if ($productInfo) { $productInfo.Copied } else { $false })
    runDirectory = $run
    analysis = $analysisPath
    finishedAt = (Get-Date).ToString('o')
}
[IO.File]::WriteAllText((Join-Path $run 'pickup-sweep-native.json'), ($record | ConvertTo-Json -Depth 5))
Write-Output ('PICKUP-SWEEP-NATIVE VERDICT ' + $verdict + ' record=' + (Join-Path $run 'pickup-sweep-native.json'))
if ($probeExit -ne 0) { exit $probeExit }
if ($analysisExit -ne 0) { exit $analysisExit }
exit 0
