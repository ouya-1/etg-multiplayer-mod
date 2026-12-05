$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }

$project = Split-Path $PSScriptRoot -Parent
$bossRushSrc = Join-Path $project 'src\EtgMultiplayerBossRushDrops.cs'
$dedupSrc = Join-Path $project 'src\EtgMultiplayerPersonalLootDedup.cs'
$testSrc = Join-Path $PSScriptRoot 'BossRushDropsTests.cs'

$bossText = Get-Content -Raw -LiteralPath $bossRushSrc
$dedupText = Get-Content -Raw -LiteralPath $dedupSrc

# Static wiring contract checks
$contracts = @(
    @{ Name = 'manifest-prefix-installed'; Ok = ($dedupText -match 'FloorRewardManifestGetNextBossRewardPrefix' -and $dedupText -match 'GetNextBossReward') },
    @{ Name = 'bossrush-hooks-called'; Ok = ($dedupText -match 'InstallBossRushDropHooks\(harmony\)') },
    @{ Name = 'bossrush-hooks-patch-all'; Ok = (
        $bossText -match 'BeginHostFloorBossRushPostfix' -and
        $bossText -match 'CommitHostPickupBossRushPostfix' -and
        $bossText -match 'MaterializePersonalLootBossRushPrefix' -and
        $bossText -match 'RollPersonalRewardStateBossRushPrefix' -and
        $bossText -match 'ClearWorldLootBossRushPostfix'
    ) }
)
foreach ($c in $contracts) {
    if (-not $c.Ok) { throw "Contract check failed: $($c.Name)" }
    Write-Output "PASS contract:$($c.Name)"
}

function Extract-Block([string]$text, [string]$pattern) {
    $m = [regex]::Match($text, $pattern)
    if (-not $m.Success) { throw "Pattern not found: $pattern" }
    $start = $m.Index
    $brace = $text.IndexOf('{', $start)
    if ($brace -lt 0) { throw "No opening brace for: $pattern" }
    $depth = 0
    for ($i = $brace; $i -lt $text.Length; $i++) {
        $ch = $text[$i]
        if ($ch -eq '{') { $depth++ }
        elseif ($ch -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $i - $start + 1) }
        }
    }
    throw "Unbalanced braces for: $pattern"
}

$projected = New-Object System.Text.StringBuilder
[void]$projected.AppendLine('using System;')
[void]$projected.AppendLine('using System.Collections.Generic;')
[void]$projected.AppendLine('using System.Reflection;')
[void]$projected.AppendLine('using HarmonyLib;')
[void]$projected.AppendLine('using UnityEngine;')
[void]$projected.AppendLine('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
[void]$projected.AppendLine('        private readonly bool[] bossRushGunGivenBySlot = new bool[MaxPeers + 1];')
[void]$projected.AppendLine('        private readonly Dictionary<int, HashSet<int>> hostCommittedGunsBySlot = new Dictionary<int, HashSet<int>>();')
[void]$projected.AppendLine('        private static readonly FieldInfo ManifestBossIndexField = AccessTools.Field(typeof(FloorRewardManifest), "m_bossIndex");')
[void]$projected.AppendLine('        private static readonly FieldInfo ManifestBossGunIndexField = AccessTools.Field(typeof(FloorRewardManifest), "m_bossGunIndex");')

foreach ($pat in @(
    '(?m)^        internal static bool IsBossRushGameMode\(',
    '(?m)^        internal void ResetHostFloorBossRushDrops\(',
    '(?m)^        private void RecordHostPickupCommittedBossRush\(',
    '(?m)^        private static bool ShouldUseBossStyleIndependentRoll\(',
    '(?m)^        internal int EstimateSlotGunCountModified\(',
    '(?m)^        private static PickupObject\.ItemQuality RollBossRushDaveQuality\(',
    '(?m)^        private PickupState RollBossPedestalPersonalState\(',
    '(?m)^        private int RollBossRushPickupId\('
)) {
    [void]$projected.AppendLine((Extract-Block $bossText $pat))
}

foreach ($pat in @(
    '(?m)^        public static bool FloorRewardManifestGetNextBossRewardPrefix\(',
    '(?m)^        public static void RewardPedestalDetermineContentsPrefix\('
)) {
    [void]$projected.AppendLine((Extract-Block $dedupText $pat))
}

[void]$projected.AppendLine('} }')

$out = Join-Path $project ('build\bossrush-drops-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out -Force
$genFile = Join-Path $out 'Projected.cs'
Set-Content -LiteralPath $genFile -Value $projected.ToString() -Encoding utf8NoBOM
$exe = Join-Path $out 'tests.exe'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /utf8output /langversion:5 "/out:$exe" $testSrc $genFile
if ($LASTEXITCODE -ne 0) { throw "BossRushDrops test compilation failed ($out)" }

& $exe
if ($LASTEXITCODE -ne 0) { throw "BossRushDrops tests failed with exit $LASTEXITCODE" }
Write-Output "SUMMARY PASS"
