#requires -Version 7.0
param([string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$baseline = 'abb850f009a863ea70c8adb1cf8d04c124e6ffe3' # last main before #1903
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp

function Get-SyntaxRoot([string]$text) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
}

# Reuse only the Unity/game boundary types from the ping fixture, not its allocating GUI.Label,
# synthetic DisplayName, RTT data or expectations. Nothing is compiled to disk.
$stubs = Get-SyntaxRoot ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PingHudTests.cs')))
$unity = ($stubs.Members | Where-Object { $_.Name.ToString() -ceq 'UnityEngine' }).Members |
    Where-Object { $_.Identifier.ValueText -cne 'GUI' } | ForEach-Object { $_.ToString() }
$game = ($stubs.Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' }).Members |
    Where-Object { $_.Identifier.ValueText -cin 'GameManager', 'UiManager', 'GameUIRoot' } | ForEach-Object { $_.ToString() }
$driver = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'TeamHudTextCacheTests.cs'))

function Measure-Version([string]$variant) {
    $members = foreach ($file in 'EtgMultiplayerHud.cs', 'EtgMultiplayerNames.cs') {
        if ($variant -eq 'Baseline') {
            $lines = & git -C $source show "${baseline}:src/$file"
            if ($LASTEXITCODE -ne 0) { throw "Cannot read $file at HUD baseline $baseline" }
            $text = $lines -join "`n"
        } else {
            $text = [IO.File]::ReadAllText((Join-Path $source "src/$file"))
        }
        $plugin = (Get-SyntaxRoot $text).Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
        foreach ($m in $plugin.Members) {
            if ($m.Identifier.ValueText -cin 'DrawTeamVitals', 'FitHudLabel', 'DisplayName', 'HudScale', 'SlotColor', 'PingText' -or
                $m.Declaration.Variables.Identifier.ValueText -cin 'teamNameStyle', 'teamValueStyle', 'teamLatencyStyle', 'hudScale',
                    'teamVitalsBottom', 'pingVisibleMask', 'pingRowText', 'pingRowProbe', 'teamRowText', 'slotLabels', 'localPlayerName', 'playerNames') {
                $m.ToString()
            }
        }
    }
    $cachePath = Join-Path $source 'src/EtgMultiplayerTeamHudRowText.cs'
    $cache = if ($variant -eq 'Candidate' -and (Test-Path -LiteralPath $cachePath)) { [IO.File]::ReadAllText($cachePath) }
    $definition = @"
namespace Hud$variant {
using System; using System.Collections.Generic; using UnityEngine;
$cache
namespace UnityEngine { $($unity -join "`n") }
namespace EtgMultiplayer { $($game -join "`n")
public partial class EtgMultiplayerPlugin { $($members -join "`n") } }
$driver
}
"@
    Add-Type -TypeDefinition $definition -CompilerOptions '/optimize+'
    $type = "Hud$variant.EtgMultiplayer.EtgMultiplayerPlugin" -as [type]
    $type::Run()
}

$culture = [cultureinfo]::CurrentCulture
try {
    [cultureinfo]::CurrentCulture = [cultureinfo]::InvariantCulture
    foreach ($variant in 'Baseline', 'Candidate') {
        $stable, $changing = Measure-Version $variant
        "$variant four-seat GUI.Label text cases passed; 2048 warmed draws: stable=$stable B; one alternating name/health=$changing B"
        if ($variant -eq 'Baseline' -and $stable -le 0) { throw 'Uncached parent did not allocate on stable draws' }
        if ($variant -eq 'Candidate' -and $stable -ne 0) { throw "Stable candidate draws allocated $stable B" }
    }
} finally { [cultureinfo]::CurrentCulture = $culture }
'PASS managed GUI.Label submissions only; no native pixels, Steam, latency measurement or WINDOW pairing.'
