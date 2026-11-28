#requires -Version 7.0
# PR21 offline CLR test fixture: custom floor stable destination registration,
# host selection encoding, client local resolution, native load/seed/ready barrier,
# and strict rejection of missing/invalid/forged custom floor destinations.
param(
    [string]$BaselineRef = '',
    [switch]$MutateGuessByName
)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found at $csc" }

$out = Join-Path $env:TEMP ('etgm-compat-custom-floor-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out -Force
"output=$out"

function Read-Source([string]$relPath) {
    if ($BaselineRef) {
        $raw = & git -C $root show "${BaselineRef}:$relPath" 2>$null
        if ($LASTEXITCODE -ne 0) { return $null }
        return ($raw -join "`n")
    }
    $full = Join-Path $root $relPath
    if (-not (Test-Path -LiteralPath $full)) { return $null }
    return [IO.File]::ReadAllText($full)
}

function Extract-Block([string]$text, [string]$startSignature) {
    $idx = $text.IndexOf($startSignature, [StringComparison]::Ordinal)
    if ($idx -lt 0) { throw "Signature not found: $startSignature" }
    $braceStart = $text.IndexOf('{', $idx)
    if ($braceStart -lt 0) { throw "Opening brace not found for: $startSignature" }
    $depth = 0
    $inStr = $false
    $inChar = $false
    $inLineComment = $false
    $inBlockComment = $false
    for ($i = $braceStart; $i -lt $text.Length; $i++) {
        $ch = $text[$i]
        $next = if ($i + 1 -lt $text.Length) { $text[$i + 1] } else { [char]0 }
        if ($inLineComment) {
            if ($ch -eq "`n") { $inLineComment = $false }
            continue
        }
        if ($inBlockComment) {
            if ($ch -eq '*' -and $next -eq '/') { $inBlockComment = $false; $i++ }
            continue
        }
        if ($inStr) {
            if ($ch -eq '\') { $i++; continue }
            if ($ch -eq '"') { $inStr = $false }
            continue
        }
        if ($inChar) {
            if ($ch -eq '\') { $i++; continue }
            if ($ch -eq "'") { $inChar = $false }
            continue
        }
        if ($ch -eq '/' -and $next -eq '/') { $inLineComment = $true; $i++; continue }
        if ($ch -eq '/' -and $next -eq '*') { $inBlockComment = $true; $i++; continue }
        if ($ch -eq '"') { $inStr = $true; continue }
        if ($ch -eq "'") { $inChar = $true; continue }
        if ($ch -eq '{') { $depth++ }
        elseif ($ch -eq '}') {
            $depth--
            if ($depth -eq 0) {
                return $text.Substring($idx, $i - $idx + 1)
            }
        }
    }
    throw "Unclosed block for: $startSignature"
}

$floorsText = Read-Source 'src/EtgMultiplayerFloors.cs'
$bossRushText = Read-Source 'src/EtgMultiplayerBossRushFloors.cs'
$routesText = Read-Source 'src/BossRushRoutes.cs'
$customFloorText = Read-Source 'src/EtgMultiplayerCompatCustomFloor.cs'
if (-not $floorsText -or -not $bossRushText -or -not $routesText) {
    throw 'Required floor source files missing'
}

$isBaseline = [string]::IsNullOrEmpty($customFloorText)
if ($MutateGuessByName) {
    if ($isBaseline) { throw 'MutateGuessByName requires candidate source' }
    $needle = 'localScene = null;'
    $idx = $customFloorText.LastIndexOf($needle, [StringComparison]::Ordinal)
    if ($idx -lt 0) { throw 'Mutation target not found' }
    $customFloorText = $customFloorText.Substring(0, $idx) +
        'localScene = "tt_castle"; rejectReason = CompatCustomFloorRejectReason.None; return true;' +
        $customFloorText.Substring($idx + $needle.Length)
}

# Extract real product declarations and methods from EtgMultiplayerFloors.cs & EtgMultiplayerBossRushFloors.cs
$declStart = $floorsText.IndexOf('// <FLOOR-WINDOW-STATE-BEGIN>', [StringComparison]::Ordinal)
$declEnd = $floorsText.IndexOf('private static readonly string[] PastSceneNames', [StringComparison]::Ordinal)
$pastStart = $declEnd
$pastEnd = $floorsText.IndexOf('private const byte DeferredFloorDelayedNext', [StringComparison]::Ordinal)
$floorWindowBlock = $floorsText.Substring($declStart, $floorsText.IndexOf('// <FLOOR-WINDOW-STATE-END>', [StringComparison]::Ordinal) - $declStart + '// <FLOOR-WINDOW-STATE-END>'.Length)
$pastNamesDecl = $floorsText.Substring($pastStart, $pastEnd - $pastStart)

$methods = @(
    (Extract-Block $floorsText 'internal static bool IsPastScene('),
    (Extract-Block $floorsText 'private sealed class FloorDescriptor'),
    (Extract-Block $floorsText 'private static bool ValidPastRoute('),
    (Extract-Block $floorsText 'private static bool ValidShortcutRoute('),
    (Extract-Block $floorsText 'private static void RequireRatSolution('),
    (Extract-Block $floorsText 'private static bool ValidRatSolution('),
    (Extract-Block $floorsText 'private static byte[] CaptureRatSolution('),
    (Extract-Block $floorsText 'private FloorDescriptor DescribeNativeDestination('),
    (Extract-Block $floorsText 'private static byte[] BuildFloorDescriptor('),
    (Extract-Block $floorsText 'private static bool IsFloorDescriptorPacket('),
    (Extract-Block $floorsText 'private void AcceptFloorDescriptor('),
    (Extract-Block $floorsText 'private static bool NativeFloorDestinationMatches('),
    (Extract-Block $floorsText 'private static bool FloorAlreadyStandsHere('),
    (Extract-Block $floorsText 'private static bool NativeFloorReady('),
    (Extract-Block $floorsText 'private bool ExplicitFloorRecoveryReady('),
    (Extract-Block $floorsText 'private void BeginClientFloorWait('),
    (Extract-Block $floorsText 'private bool ClientFloorWaitMatches('),
    (Extract-Block $floorsText 'private bool ClientFloorWaitExpired('),
    (Extract-Block $floorsText 'private bool ClientFloorWaitAllowsReady('),
    (Extract-Block $floorsText 'private void FailClientFloorWait('),
    (Extract-Block $floorsText 'private void ReleaseNetworkRestartInput('),
    (Extract-Block $floorsText 'private void HoldLobbyLoadInput('),
    (Extract-Block $floorsText 'private void ReleaseLobbyLoadInput('),
    (Extract-Block $floorsText 'private void BeginClientFloorTiming('),
    (Extract-Block $floorsText 'private void LogClientFloorTimingLoadEnd('),
    (Extract-Block $floorsText 'private void LogClientFloorTimingReadySent('),
    (Extract-Block $floorsText 'private static long FloorTimingWallMs('),
    (Extract-Block $floorsText 'private static string FloorTimingDeltaMs('),
    (Extract-Block $floorsText 'private static string NativeFloorReadyBreakdown('),
    (Extract-Block $floorsText 'private static string InputOverrideBreakdown('),
    (Extract-Block $floorsText 'private void TickExplicitFloor('),
    (Extract-Block $floorsText 'private void ResetFloorDescriptors('),
    (Extract-Block $bossRushText 'private static bool FloorDestinationAvailable('),
    (Extract-Block $bossRushText 'private static bool NativeBossRushFloorMatches('),
    (Extract-Block $bossRushText 'private static void InvokeNativeFloorDestination(')
)

# Also grab the fields used by the extracted methods from EtgMultiplayerFloors.cs
$fieldStart = $floorsText.IndexOf('private const byte MsgFloorDescriptor', [StringComparison]::Ordinal)
$fieldEnd = $floorsText.IndexOf('private const byte DeferredFloorDelayedNext', [StringComparison]::Ordinal)
$fieldsBlock = $floorsText.Substring($fieldStart, $fieldEnd - $fieldStart)
# Remove duplicate PastSceneNames if already in fieldsBlock
$extractedCs = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
$floorWindowBlock

$fieldsBlock

$($methods -join "`n`n")
    }
}
"@

$extractedPath = Join-Path $out 'ExtractedFloors.cs'
$routesPath = Join-Path $out 'BossRushRoutes.cs'
[IO.File]::WriteAllText($extractedPath, $extractedCs, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($routesPath, $routesText, [Text.UTF8Encoding]::new($false))

$compileFiles = @($extractedPath, $routesPath, (Join-Path $PSScriptRoot 'CompatCustomFloorTests.cs'))
$defines = @()
if ($isBaseline) {
    $defines += '/define:BASELINE_CONTROL'
} else {
    $customPath = Join-Path $out 'EtgMultiplayerCompatCustomFloor.cs'
    [IO.File]::WriteAllText($customPath, $customFloorText, [Text.UTF8Encoding]::new($false))
    $compileFiles += $customPath
}

$exe = Join-Path $out 'CompatCustomFloorTests.exe'
$cscArgs = @('/nologo', '/langversion:5', '/codepage:65001', '/target:exe', "/out:$exe") + $defines + $compileFiles
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Compile failed (exit=$LASTEXITCODE); output=$out" }

& $exe
exit $LASTEXITCODE
