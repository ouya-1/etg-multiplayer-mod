#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Output directory must be fresh' }
$null = New-Item -ItemType Directory -Path $output

$product = Join-Path $project 'src/EtgMultiplayerChallengePlaceables.cs'
$wire = Join-Path $project 'src/EtgMultiplayerChallengePlaceableWire.cs'
$api = Join-Path $PSScriptRoot 'ChallengePlaceableApi.cs'
$tests = Join-Path $PSScriptRoot 'ChallengePlaceableTests.cs'
foreach ($inputPath in @($product, $wire, $api, $tests)) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) {
        throw "Missing test input: $inputPath"
    }
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'ChallengePlaceableTests.exe'
& $compiler -nologo -codepage:65001 -utf8output -langversion:5 "-out:$executable" `
    $product $wire (Join-Path $project 'src/EtgMultiplayerPacketSlice.cs') $api $tests
if ($LASTEXITCODE -ne 0) { throw 'Challenge placeable full-file compile failed' }

$result = @(& $executable)
$result | Write-Output
if ($LASTEXITCODE -ne 0) { throw 'Challenge placeable offline tests failed' }
$summary = $result | Where-Object { $_ -like 'CHALLENGE_PLACEABLE_OFFLINE *' } | Select-Object -Last 1
if (-not $summary) { throw 'Challenge placeable test summary missing' }

[ordered]@{
    summary = $summary
    compiledSources = @(
        'src/EtgMultiplayerChallengePlaceables.cs',
        'src/EtgMultiplayerChallengePlaceableWire.cs'
    )
    stubSources = @(
        'tests/ChallengePlaceableApi.cs',
        'tests/ChallengePlaceableTests.cs'
    )
    nativeControllerStart = 'explicitly stubbed; test invokes hook only'
    unityRuntime = 'fake API, no Unity assembly loaded'
    gameMethodsExecuted = $false
    realMultiplayer = 'unverified'
} | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
exit 0
