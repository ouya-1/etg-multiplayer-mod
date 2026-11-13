#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Output directory must be fresh' }
$null = New-Item -ItemType Directory -Path $output

function Get-MethodSource {
    param([string]$Path, [string]$Signature)
    $source = [IO.File]::ReadAllText($Path)
    $start = $source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Method signature not found: $Signature" }
    $open = $source.IndexOf('{', $start)
    $depth = 0
    for ($index = $open; $index -lt $source.Length; $index++) {
        if ($source[$index] -eq '{') { $depth++ }
        elseif ($source[$index] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $source.Substring($start, $index - $start + 1) }
        }
    }
    throw "Method body not closed: $Signature"
}

$roomsPath = Join-Path $project 'src/EtgMultiplayerChallengeRooms.cs'
$effectsPath = Join-Path $project 'src/EtgMultiplayerChallengeRoomEffects.cs'
$methods = @(
    Get-MethodSource $roomsPath 'private void StartBoundRoomChallenge(ChallengeBinding binding)'
    Get-MethodSource $roomsPath 'private void StopBoundRoomChallenge(ChallengeBinding binding)'
    Get-MethodSource $effectsPath 'public static void CaptureRoomChallengeKingCrown(GameObject crown, KingEnemyChallengeModifier modifier)'
    Get-MethodSource $effectsPath 'private void StopRoomChallengeBossEffects(ChallengeBinding binding)'
)

$generated = Join-Path $output 'ActualChallengeBossLifecycle.cs'
$text = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Brave.BulletScript;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
'@
$text += $methods -join "`r`n"
$text += "`r`n    }`r`n}`r`n"
[IO.File]::WriteAllText($generated, $text)

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'ChallengeBossLifecycleTests.exe'
$arguments = @(
    '-nologo'
    '-codepage:65001'
    '-utf8output'
    '-langversion:5'
    "-out:$executable"
    $generated
    (Join-Path $PSScriptRoot 'ChallengeBossLifecycleTests.cs')
)
& $compiler @arguments
$compileExit = $LASTEXITCODE
if ($compileExit -ne 0) { throw 'Challenge boss lifecycle fixture compile failed' }

$testOutput = @(& $executable)
$runExit = $LASTEXITCODE
$testOutput | Write-Output
if ($runExit -ne 0) { throw 'Challenge boss lifecycle fixture failed' }

$summaryLine = @($testOutput | Where-Object { $_ -match '^CHALLENGE_BOSS_LIFECYCLE scenarios=(\d+) checks=(\d+) status=PASS$' })
if ($summaryLine.Count -ne 1) { throw 'Challenge boss lifecycle summary missing' }
$summary = [regex]::Match($summaryLine[0], '^CHALLENGE_BOSS_LIFECYCLE scenarios=(\d+) checks=(\d+) status=PASS$')
$resultPath = Join-Path $output 'result.json'
[ordered]@{
    test = 'challenge-boss-lifecycle'
    status = 'PASS'
    scenarios = [int]$summary.Groups[1].Value
    checks = [int]$summary.Groups[2].Value
    compileExit = $compileExit
    runExit = $runExit
    extractedMethods = @(
        'StartBoundRoomChallenge'
        'StopBoundRoomChallenge'
        'CaptureRoomChallengeKingCrown'
        'StopRoomChallengeBossEffects'
    )
    sourceFiles = @(
        'src/EtgMultiplayerChallengeRooms.cs'
        'src/EtgMultiplayerChallengeRoomEffects.cs'
    )
    lifecycle = 'modifier Start and OnDestroy are explicit test stubs'
    unityLoaded = $false
    gameAssemblyLoaded = $false
    gameMethodBodiesExecuted = $false
    limitations = @(
        'Fake engine objects and extracted methods only; no Unity or game runtime.'
        'Native room lifecycle, real object identity and game integration remain unverified.'
        'Cross-process and network behavior are outside this test.'
    )
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $resultPath -Encoding utf8

Write-Output "RESULT_FILE=$resultPath"
exit 0
