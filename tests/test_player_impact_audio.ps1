#requires -Version 7.0
<#
#250 独立离线回归：只编译三个新增产品文件（Wire/Capture/Runtime）+ 明确 stub 测试体，
不加载游戏、Wwise、网络或原生 Unity。原生 impact 可达性/听感不在此处冒充通过。
#>
param(
    [string]$SourceDirectory = '',
    [string]$Label = 'default',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path (Join-Path $project 'local') 'impact-audio' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $OutputDirectory ('impact-audio-' + $Label + '-' + $stamp)
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $out, $inputs -Force
$sources = @()
foreach ($name in @(
    'EtgMultiplayerAuthoredAudioPlayerImpactWire.cs',
    'EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs',
    'EtgMultiplayerAuthoredAudioPlayerImpactRuntime.cs')) {
    $source = Join-Path $SourceDirectory $name
    if (-not (Test-Path -LiteralPath $source)) { throw ('Missing product source: ' + $source) }
    Copy-Item -LiteralPath $source -Destination $inputs
    $sources += Join-Path $inputs $name
}
$testSource = Join-Path $PSScriptRoot 'PlayerImpactAudioTests.cs'
if (-not (Test-Path -LiteralPath $testSource)) { throw ('Missing test source: ' + $testSource) }
Copy-Item -LiteralPath $testSource -Destination $inputs
$sources += Join-Path $inputs 'PlayerImpactAudioTests.cs'
$harmony = Join-Path (Split-Path -Parent $project) 'BepInEx/core/0Harmony.dll'
if (-not (Test-Path -LiteralPath $harmony)) { throw ('Missing Harmony assembly: ' + $harmony) }
Copy-Item -LiteralPath $harmony -Destination $out
# HarmonyX 运行时还要 MonoMod/Cecil 依赖；只拷 0Harmony.dll 会让 offline exe 在 Patch 时失败。
$harmonyDependencies = @()
foreach ($dependency in @('Mono.Cecil.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll')) {
    $path = Join-Path (Split-Path -Parent $harmony) $dependency
    if (Test-Path -LiteralPath $path) { Copy-Item -LiteralPath $path -Destination $out; $harmonyDependencies += $path }
}
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
# -noconfig 下 csc 不自动引 System.dll；产品文件用 System.Diagnostics.Stopwatch，必须显式引用。
$system = Join-Path (Split-Path -Parent $compiler) 'System.dll'
if (-not (Test-Path -LiteralPath $system)) { throw ('Missing System.dll reference: ' + $system) }
$exe = Join-Path $out 'PlayerImpactAudioTests.exe'
$args = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5','-optimize-',
    "-out:$exe","-r:$harmony","-r:$system") + $sources
$compileOutput = @(& $compiler @args 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compileOutput | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
$runExit = $null
$runOutput = @()
if ($compileExit -eq 0) {
    $runOutput = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $runExit = $LASTEXITCODE
    $runOutput | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
}
$hashes = @(Get-ChildItem -LiteralPath $out -File -Recurse | ForEach-Object {
    @{ path = $_.FullName; sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash }
})
$hashes += @{ path = $compiler; sha256 = (Get-FileHash -LiteralPath $compiler).Hash }
$hashes += @{ path = $harmony; sha256 = (Get-FileHash -LiteralPath $harmony).Hash }
foreach ($dependency in $harmonyDependencies) {
    $hashes += @{ path = $dependency; sha256 = (Get-FileHash -LiteralPath $dependency).Hash }
}
$hashes += @{ path = $system; sha256 = (Get-FileHash -LiteralPath $system).Hash }
@{
    compileExit = $compileExit; testExit = $runExit; source = $SourceDirectory; label = $Label;
    command = @($compiler) + $args; runCommand = $exe; hashes = $hashes;
    nativeUnityExecution = $false;
    scope = 'Only the three new #250 product files plus explicit UnityEngine/AkSoundEngine/GameManager/Projectile/Peer stubs; no native Unity, Wwise, network or game process. Wire roundtrip, capture gates, host broadcast, client replay/dedup/TTL/own-slot/old-generation, uplink relay, queue bound, generation bump are offline assertions. Native impact reachability, listening and performance remain native evidence for this case.'
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$compileOutput | Write-Output
$runOutput | Write-Output
Write-Output "IMPACT_AUDIO_OUTPUT $out"
if ($compileExit -ne 0 -or $runExit -ne 0) {
    throw 'Player impact audio offline regression failed; evidence retained'
}
