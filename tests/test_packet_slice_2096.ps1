#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [string]$Product = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build/EtgMultiplayerMod.dll'),
    [string]$Baseline = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build/baseline/EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
foreach ($file in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
}
Get-ChildItem -LiteralPath (Join-Path $GameRoot 'EtG_Data/Managed') -File |
    Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
    ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
$candidateAssembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Product).Path)
$context = [Runtime.Loader.AssemblyLoadContext]::new('rangeall-baseline', $true)
$baselineAssembly = $context.LoadFromAssemblyPath((Resolve-Path -LiteralPath $Baseline).Path)
Add-Type -Path (Join-Path $PSScriptRoot 'PacketSlice2096Tests.cs')
[PacketSlice2096Tests]::Run($candidateAssembly, $baselineAssembly)
