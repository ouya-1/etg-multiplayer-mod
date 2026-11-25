#requires -Version 7.0
param(
    [string]$ProductRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$reviewOutput = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $reviewOutput) { throw 'Output directory must be fresh' }
$null = New-Item -ItemType Directory -Path $reviewOutput
$reviewApiPath = Join-Path $reviewOutput 'Review6ChallengePlaceableApi.cs'
$reviewApi = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ChallengePlaceableApi.cs') -Raw
$reviewApi = $reviewApi.Replace('Native,', 'Native, Timer,')
$reviewApi += "`npublic class ProjectileTrapController : BasicTrapController { }`n"
Set-Content -LiteralPath $reviewApiPath -Value $reviewApi -Encoding utf8
$reviewSources = @(
    (Join-Path $ProductRoot 'src/EtgMultiplayerChallengePlaceables.cs'),
    (Join-Path $ProductRoot 'src/EtgMultiplayerChallengePlaceableWire.cs'),
    $reviewApiPath,
    (Join-Path $PSScriptRoot 'ChallengePlaceableTests.cs'),
    (Join-Path $PSScriptRoot 'Review6WorldPlaceableTickTests.cs')
)
Add-Type -Path $reviewSources -IgnoreWarnings
$reviewResult = [EtgMultiplayer.EtgMultiplayerPlugin]::RunReview6WorldPlaceableTickTests()
[ordered]@{
    checks = $reviewResult.Checks
    emptyAllocatedBytes = $reviewResult.EmptyAllocatedBytes
    sleepingAllocatedBytes = $reviewResult.SleepingAllocatedBytes
    suppressedAllocatedBytes = $reviewResult.SuppressedAllocatedBytes
    allocationCalls = 4096
    warmupCalls = 256
    sources = $reviewSources
    nativeRuntime = $false
    boundary = 'Actual product tick and codec; Unity, transport and trap objects use existing offline fakes with missing Timer/ProjectileTrapController declarations added in the private output. Allocation measurement uses the PowerShell .NET runtime, not Unity Mono.'
} | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $reviewOutput 'result.json') -Encoding utf8
Write-Output "REVIEW6_WORLD_PLACEABLE_TICK checks=$($reviewResult.Checks) failures=0 native=false"
