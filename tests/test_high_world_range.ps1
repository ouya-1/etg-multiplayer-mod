#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$Snapshot,
    [Parameter(Mandatory)][string]$Candidate
)
$ErrorActionPreference = 'Stop'
foreach ($file in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
}
Get-ChildItem -LiteralPath (Join-Path $GameRoot 'EtG_Data/Managed') -File |
    Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
    ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
$baselineProduct = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $Snapshot).Path)
$candidateProduct = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $Candidate).Path)
Add-Type -Path (Join-Path $PSScriptRoot 'HighWorldRangeTests.cs')
[HighWorldRangeTests]::Run($baselineProduct, $candidateProduct)
