#requires -Version 7.0
param([string]$OutputDirectory,[Parameter(Mandatory)][string]$GameRoot)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$managed = Join-Path $game 'EtG_Data/Managed'
. (Join-Path $PSScriptRoot '../../steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-beam-minor-'
try {
    $slice = Join-Path $run.Scratch 'BeamMinor.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source (Join-Path $project 'src') -Out $slice `
        -Usings @('HarmonyLib','System.Reflection','System.Reflection.Emit') -Members @{
            'EtgMultiplayerEnvironment.cs' = @('BeamTargetMinorTranspiler','BreakBeamTargetMinor',
                'BeamFrameMinorTranspiler','ShouldBreakBeamFrameMinor','MinorBreakPrefix','EnvironmentMinor')
            'EtgMultiplayerShadowPlayer.cs' = @('shadowBeams','IsShadowBeam')
        }
    foreach ($file in '0Harmony.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll','Mono.Cecil.dll') {
        Copy-Item -LiteralPath (Join-Path $game "BepInEx/core/$file") -Destination $run.Scratch
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    foreach ($mode in 'game-il','behavior') {
        $exe = Join-Path $run.Scratch "$mode.exe"
        $options = @('/nologo','/langversion:5','/codepage:65001','/utf8output','/optimize+','/r:0Harmony.dll',
            "/out:$exe",$slice,(Join-Path $PSScriptRoot '../../../offline/Gameplay/BeamMinorCollisionTests.cs'))
        if ($mode -eq 'game-il') {
            $options += '/define:GAME_IL'
            foreach ($assembly in 'Assembly-CSharp','UnityEngine','UnityEngine.CoreModule') {
                $options += "/r:$managed/$assembly.dll"
            }
        }
        $compile = Invoke-OfflineFixtureProcess $run $compiler $options "$mode-compile"
        if ($compile.ExitCode) { throw $compile.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @($managed) $mode
        Write-Output $test.Text
        if ($test.ExitCode) { throw "Beam minor $mode failed." }
    }
} finally {
    Remove-OfflineFixtureScratch $run
}
