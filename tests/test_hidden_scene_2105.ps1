#requires -Version 7.0
param([switch]$Baseline)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Get-Product([string]$name) {
    $path = "src/EtgMultiplayer$name.cs"
    if (!$Baseline) { return [IO.File]::ReadAllText((Join-Path $root $path)) }
    $text = (git -C $root show "2957d096:$path") -join "`n"
    if ($LASTEXITCODE) { throw "Missing baseline $path" }
    $text
}
function Get-ProjectedMethod([string]$source, [string]$name) {
    $match = [regex]::Match($source, "(?ms)^        private (?:static )?[\w<>]+ $name(?:<\w+>)?\([^)]*\)[^{]*\{.*?^        \}")
    if (!$match.Success) { throw "Cannot bind real $name" }
    $match.Value
}
$mastery = Get-Product 'MasteryHiddenFloor'
$mine = Get-Product 'MineCart'
$members = @(
    'FindSleepingSimpleSecretSwitchPostfix', 'FindSleepingEnvTarget', 'FindSleepingColumnPostfix',
    'FindChestByTrapIdOrPosition', 'FindSleepingMineCartHandlePostfix', 'WakeSellCellBeforePickupDropPrefix',
    'WakeSellCellsInRoom', 'WakeHiddenFloorRoom', 'FindGoopDoerInModule', 'ResolveAppliesGoopDoerModifier' |
        ForEach-Object { Get-ProjectedMethod $mastery $_ }
)
$members += Get-ProjectedMethod (Get-Product 'Environment') 'FindSimpleSecretSwitch'
$members += Get-ProjectedMethod (Get-Product 'EnvironmentColumns') 'FindColumn'
$members += Get-ProjectedMethod $mine 'FindMineCartHandle'
$members += [regex]::Match($mastery, '(?m)^        private readonly HiddenFloorSceneCache hiddenFloorCache[^;]+;').Value
$members += [regex]::Match($mine, '(?ms)^        private sealed class MineCartHandle\b.*?^        \}').Value
$members += ([regex]::Matches($mine, '(?m)^        private (?:const|readonly) [^\r\n]+\b(?:MineCartIndexSeconds|MineCartKeyLimit|mineCartHandles|mineCartMissAt|mineCartUnverifiedScratch)\s*=[^;]+;') | ForEach-Object Value)
$extra = ''
if (!$Baseline) {
    if (!$mastery.Contains('AccessTools.Method(hooks, "FindShrine")') -or !$mastery.Contains('"WakeSleepingShrinePostfix"')) {
        throw 'Sleeping shrine wake must patch the instance finder, not enumeration'
    }
    $members += Get-ProjectedMethod $mastery 'WakeSleepingShrinePostfix'
    $meduzi = Get-Product 'MeduziVisuals'
    $members += Get-ProjectedMethod $meduzi 'MeduziStoneEyeEventPostfix'
    $members += Get-ProjectedMethod $meduzi 'MeduziDistortionExecutionPostfix'
    $members += Get-ProjectedMethod $mine 'RegisterKeyedCart'
    $members += Get-ProjectedMethod $mine 'TryLocalCartInteract'
    $seats = [IO.File]::ReadAllText((Join-Path $root 'src/MineCartSeats.cs'))
    $members += Get-ProjectedMethod $seats 'ObserveSeatCandidates'
    $members += Get-ProjectedMethod $seats 'InsertSorted'
    $extra = (Get-Product 'EnvironmentExtraTrapCache') + "`n" + (Get-Product 'FloorScenes')
}
$binding = "namespace EtgMultiplayer { using System; using System.Collections.Generic; using System.Reflection; using Dungeonator; using UnityEngine; public partial class EtgMultiplayerPlugin { $($members -join "`n") } }"
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'HiddenScene2105Tests.cs'))
$define = if ($Baseline) { '#define BASE_2105' } else { '' }
$source = "$(Get-Product 'HiddenFloorSceneCache')`n$extra`n$(Get-Product 'MasteryHiddenFloorRules')`n$fixture`n$binding"
$usings = [regex]::Matches($source, '(?m)^using [^;]+;') | ForEach-Object Value | Sort-Object -Unique
$source = [regex]::Replace($source, '(?m)^using [^;]+;', '')
Add-Type -TypeDefinition "$define`n$($usings -join "`n")`n$source" -IgnoreWarnings -WarningAction SilentlyContinue
[EtgMultiplayer.EtgMultiplayerPlugin]::RunHiddenScene2105()
