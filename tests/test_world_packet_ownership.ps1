#requires -Version 7.0
param(
    [string]$GameRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
    [string]$Product = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build/EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
$cecil = Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll'
Add-Type -Path $cecil
foreach ($file in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
}
Get-ChildItem -LiteralPath (Join-Path $GameRoot 'EtG_Data/Managed') -File |
    Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
    ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
$references = @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object FullName)
Add-Type -Path (Join-Path $PSScriptRoot 'WorldPacketOwnershipTests.cs') `
    -CompilerOptions '/langversion:5' -ReferencedAssemblies ($references + $cecil)
[WorldPacketOwnershipTests]::Run((Resolve-Path -LiteralPath $Product).Path, $GameRoot)
