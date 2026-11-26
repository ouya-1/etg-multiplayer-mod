#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$native = Join-Path $game 'multiplayer_mod/decompiled/AuraSynergyProcessor.cs'
$core = Join-Path $game 'BepInEx/core'
$run = New-OfflineFixture $OutputDirectory 'etgm-aura-reload-'
$out = $run.Scratch
try {
    $slice = Join-Path $out 'Product.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $SourceDirectory -Out $slice -Usings Dungeonator -Members @{
        'EtgMultiplayerMasteryHiddenFloor.cs' = @('ClientAuraSynergyReloadPostfix', 'SendCustomEnvironmentTrapRequest', 'AuraSynergyTrapAction')
        'EtgMultiplayerEnvironment.cs' = @('BuildEnvironmentTrapRequestPacket', 'EnvironmentPacketSize', 'MsgEnvironmentState', 'EnvironmentTrapRequest', 'EnvironmentTrap', 'EnvironmentFlipDirectionOffset')
    }
    # Install the actual registration on the native-source CLR fixture; do not call the postfix from the test.
    $source = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMasteryHiddenFloor.cs'))
    $hook = [regex]::Match($source, 'MethodInfo auraSynReload = [^;]+;\s*if \(auraSynReload != null\)\s*\{[^{}]+\}')
    if (!$hook.Success) { throw 'Aura reload registration missing' }
    $install = Join-Path $out 'Install.cs'
    [IO.File]::WriteAllText($install, ("using System; using System.Reflection; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { static void InstallAura(Harmony harmony) { Type hooks = typeof(EtgMultiplayerPlugin);`n" + $hook.Value + "`n} } }"))
    foreach ($name in '0Harmony.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll','Mono.Cecil.dll','HarmonyXInterop.dll') {
        Copy-Item -LiteralPath (Join-Path $core $name) -Destination $out
    }
    $exe = Join-Path $out 'AuraReload.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/langversion:5', '/optimize-', "/out:$exe", "/reference:$out/0Harmony.dll", $slice, $install, $native,
        (Join-Path $SourceDirectory 'EtgMultiplayerMasteryHiddenFloorRules.cs'), (Join-Path $PSScriptRoot 'AuraSynergyReloadTests.cs'))
    $compile = Invoke-OfflineFixtureProcess $run $compiler $arguments 'compile'
    if ($compile.ExitCode) { throw "Aura reload fixture compile failed: $($compile.Text)" }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode) { throw 'Aura reload behavior failed' }
} finally { Remove-OfflineFixtureScratch $run }
