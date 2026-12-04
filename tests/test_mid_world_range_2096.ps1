#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$Product,
    [Parameter(Mandatory)][string]$Baseline,
    [ValidateSet('', 'custom-reject')][string]$NegativeControl = ''
)
$ErrorActionPreference = 'Stop'
foreach ($file in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll','BepInEx/core/Mono.Cecil.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
}
Get-ChildItem -LiteralPath (Join-Path $GameRoot 'EtG_Data/Managed') -File |
    Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
    ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
function Import-OfflineValidator([string]$Path, [string]$ContextName) {
    $resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $resolver.AddSearchDirectory((Join-Path $GameRoot 'EtG_Data/Managed'))
    $resolver.AddSearchDirectory((Join-Path $GameRoot 'BepInEx/core'))
    $reader = [Mono.Cecil.ReaderParameters]::new()
    $reader.AssemblyResolver = $resolver
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Path).Path, $reader)
    $stream = [IO.MemoryStream]::new()
    try {
        $plugin = $assembly.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $initializer = $plugin.Methods | Where-Object Name -eq '.cctor'
        $initializer.Body = [Mono.Cecil.Cil.MethodBody]::new($initializer)
        $initializer.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        if ($NegativeControl -eq 'custom-reject' -and $ContextName -eq 'mid-world-candidate') {
            $validator = $plugin.Methods | Where-Object Name -eq 'IsCompleteCustomChestSlice'
            if ($null -eq $validator) { throw 'Custom chest mutation target missing' }
            $validator.Body = [Mono.Cecil.Cil.MethodBody]::new($validator)
            $validator.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0)
            $validator.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        }
        $assembly.Write($stream)
        $stream.Position = 0
        $context = [Runtime.Loader.AssemblyLoadContext]::new($ContextName, $true)
        $context.LoadFromStream($stream)
    } finally {
        $stream.Dispose()
        $assembly.Dispose()
        $resolver.Dispose()
    }
}
$candidateAssembly = Import-OfflineValidator $Product 'mid-world-candidate'
$baselineAssembly = Import-OfflineValidator $Baseline 'mid-world-baseline'
Add-Type -Path (Join-Path $PSScriptRoot 'MidWorldRange2096Tests.cs') -CompilerOptions '/optimize+'
[MidWorldRange2096Tests]::Run($candidateAssembly, $baselineAssembly)
