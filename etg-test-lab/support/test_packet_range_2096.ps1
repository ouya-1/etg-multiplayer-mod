#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [string]$Product = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'build/EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'PacketRangeValidation2096Tests.cs')
foreach ($file in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
}
$managed = Join-Path $GameRoot 'EtG_Data/Managed'
Get-ChildItem -LiteralPath $managed -File | Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
    ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Product).Path)
[PacketRangeValidation2096Tests]::Run($assembly)
