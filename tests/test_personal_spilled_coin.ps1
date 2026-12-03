#requires -Version 7.0
param(
    [string]$GameRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$Product = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build/EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $GameRoot 'BepInEx/core/BepInEx.dll'))) {
    $GameRoot = Split-Path -Parent $projectRoot
}
foreach ($file in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
}
$managed = Join-Path $GameRoot 'EtG_Data/Managed'
Get-ChildItem -LiteralPath $managed -File | Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
    ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Product).Path)
Add-Type -Path (Join-Path $PSScriptRoot 'PersonalSpilledCoinTests.cs') -ReferencedAssemblies @($assembly.Location)
$checks = [PersonalSpilledCoinTests]::Run($assembly, $projectRoot)
if ($checks -le 0) { throw "No checks executed" }
Write-Host ("PERSONAL_SPILLED_COIN checks=" + $checks + " failures=0")
