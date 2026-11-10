#requires -Version 7.0
param([Parameter(Mandatory = $true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $workspace
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Use a new exclusive output directory' }
$null = New-Item -ItemType Directory -Path $output
$harmony = Join-Path $game 'BepInEx/core/0Harmony.dll'
foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll')) {
    Copy-Item -LiteralPath (Join-Path $game ('BepInEx/core/' + $name)) -Destination $output
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$program = Join-Path $output 'GripMasterBanishTests.exe'
$protocol = [IO.File]::ReadAllText((Join-Path $workspace 'src/EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
if (-not $revision.Success) { throw 'Missing product protocol revision' }
$protocolSource = Join-Path $output 'GripMasterProtocol.cs'
('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private const byte ProtocolRevision = ' +
    $revision.Groups[1].Value + '; } }') | Set-Content -LiteralPath $protocolSource -Encoding utf8
$sources = @(
    $protocolSource,
    (Join-Path $workspace 'src/EtgMultiplayerGripMasterBanish.cs'),
    (Join-Path $workspace 'src/EtgMultiplayerGripMasterBanishWire.cs'),
    (Join-Path $PSScriptRoot 'GripMasterBanishTests.cs')
)
$compilerOutput = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-r:$harmony" "-out:$program" @sources 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compilerOutput | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
$compilerOutput | Write-Output
$testExit = $null
$metadataExit = $null
$testOutput = @()
if ($compileExit -eq 0) {
    $testOutput = @(& $program 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
}
$metadataProgram = Join-Path $output 'GripMasterBanishNativeMetadataTests.exe'
$metadataSource = Join-Path $PSScriptRoot 'GripMasterBanishNativeMetadataTests.cs'
$cecil = Join-Path $output 'Mono.Cecil.dll'
$metadataCompileOutput = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-r:$cecil" "-out:$metadataProgram" $metadataSource 2>&1 | ForEach-Object { "$_" })
$metadataCompileExit = $LASTEXITCODE
$metadataCompileOutput | Set-Content -LiteralPath (Join-Path $output 'metadata-compile.log') -Encoding utf8
$metadataCompileOutput | Write-Output
if ($metadataCompileExit -eq 0) {
    $nativeAssembly = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
    $metadataOutput = @(& $metadataProgram $nativeAssembly 2>&1 | ForEach-Object { "$_" })
    $metadataExit = $LASTEXITCODE
    $metadataOutput | Set-Content -LiteralPath (Join-Path $output 'metadata-test.log') -Encoding utf8
    $metadataOutput | Write-Output
}
[ordered]@{
    task = 'refs #452 source-bound product regression'
    sources = $sources
    compileExit = $compileExit
    testExit = $testExit
    metadataCompileExit = $metadataCompileExit
    metadataExit = $metadataExit
    nativeUnityExecution = $false
    sharedWiringInstalled = $false
    scope = 'Actual two product files with explicit engine/native coroutine stubs; no game/Wwise/Steam execution. Full integrated compile and native acceptance remain unverified.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
if ($compileExit -ne 0 -or $testExit -ne 0 -or $metadataCompileExit -ne 0 -or $metadataExit -ne 0) { exit 1 }
