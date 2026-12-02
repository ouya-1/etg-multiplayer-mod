#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$Source,
    [switch]$ExpectFailure)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Output directory must be fresh' }
$null = New-Item -ItemType Directory -Path $output

$product = if ($Source) { (Resolve-Path -LiteralPath $Source).Path } else {
    Join-Path $project 'src/EtgMultiplayerChallengeFriendlyFire.cs'
}
$fixture = Join-Path $PSScriptRoot 'ChallengeFriendlyFireTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'ChallengeFriendlyFireTests.exe'
$arguments = @(
    '-nologo'
    '-codepage:65001'
    '-utf8output'
    '-langversion:5'
    "-out:$executable"
    $product
    (Join-Path $project 'src/EtgMultiplayerPacketSlice.cs')
    (Join-Path $project 'src/EtgMultiplayerCompatShotShellWire.cs')
    $fixture
)
& $compiler @arguments 2>&1 | Tee-Object -FilePath (Join-Path $output 'compile.log')
$compileExit = $LASTEXITCODE
if ($compileExit -ne 0) { throw 'Challenge friendly-fire fixture compile failed' }

$testOutput = @(& $executable 2>&1)
$runExit = $LASTEXITCODE
$testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
$testOutput | Write-Output

$summaryLine = @($testOutput | Where-Object { $_ -match '^CHALLENGE_FRIENDLY_FIRE scenarios=(\d+) checks=(\d+) status=(PASS|FAIL)$' })
if ($summaryLine.Count -ne 1) { throw 'Challenge friendly-fire summary missing' }
$summary = [regex]::Match($summaryLine[0], '^CHALLENGE_FRIENDLY_FIRE scenarios=(\d+) checks=(\d+) status=(PASS|FAIL)$')
$expected = $runExit -eq [int][bool]$ExpectFailure -and
    $summary.Groups[3].Value -eq $(if ($ExpectFailure) { 'FAIL' } else { 'PASS' }) -and
    (-not $ExpectFailure -or @($testOutput | Where-Object { $_ -match '^FAIL ' }).Count -gt 0)
if (-not $expected) { throw 'Unexpected challenge friendly-fire fixture outcome' }
$resultPath = Join-Path $output 'result.json'
[ordered]@{
    test = 'challenge-friendly-fire'
    status = $summary.Groups[3].Value
    expectedFailure = [bool]$ExpectFailure
    source = $product
    scenarios = [int]$summary.Groups[1].Value
    checks = [int]$summary.Groups[2].Value
    compileExit = $compileExit
    runExit = $runExit
    sourceFiles = @(
        'src/EtgMultiplayerChallengeFriendlyFire.cs'
        'src/EtgMultiplayerPacketSlice.cs'
        'src/EtgMultiplayerCompatShotShellWire.cs'
    )
    unityLoaded = $false
    gameAssemblyLoaded = $false
    gameMethodBodiesExecuted = $false
    sourceBound = $true
    limitations = @(
        'The actual product source is compiled with fake engine and network objects.'
        'Unity, the game Assembly-CSharp and the native FriendlyFireChallengeModifier.OnFirstBounce body are not executed.'
        'Prefab collider cloning, Regenerate and Overlaps are exercised through fake PixelCollider geometry, not Unity physics.'
        'The postfix behavior is executed directly; hook installation is checked through a fake Harmony recorder.'
        'Cross-process transport, real Steam delivery, real collision geometry, blank VFX and 0x78 ordering are outside this fixture.'
        'Fixture packets use gameplay wire byte255 and do not establish compatibility277 admission or cross-process interoperability.'
        'The fake Projectile.HandleNormalProjectileDeath records collision arguments only; native Goop and projectile death bodies do not execute.'
    )
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $resultPath -Encoding utf8

Write-Output "RESULT_FILE=$resultPath"
exit 0
