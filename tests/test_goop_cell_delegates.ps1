param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$root = Split-Path $PSScriptRoot -Parent
$source = if ($SourceDirectory) { $SourceDirectory } else { Join-Path $root 'src' }
$managed = (Resolve-Path -LiteralPath (Join-Path $GameDirectory 'EtG_Data/Managed')).Path
Add-Type -Path (Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll')
$run = New-OfflineFixture '' 'etgm-goop-cell-delegates-'
try {
    $publicized = Join-Path $run.Scratch 'Assembly-CSharp.dll'
    $resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $resolver.AddSearchDirectory($managed)
    $reader = [Mono.Cecil.ReaderParameters]::new()
    $reader.AssemblyResolver = $resolver
    $shipping = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $managed 'Assembly-CSharp.dll'), $reader)
    try {
        $manager = $shipping.GetType('DeadlyDeadlyGoopManager')
        $cells = $manager.Fields | Where-Object Name -ceq 'm_goopedCells'
        if ($cells.FieldType.FullName -cne 'System.Collections.Generic.Dictionary`2<IntVector2,DeadlyDeadlyGoopManager/GoopPositionData>') {
            throw 'Shipping Goop storage type changed.'
        }
        $signatures = @{
            AddGoopedPosition = 'IntVector2,System.Single,System.Boolean,System.Int32,System.Int32'
            RemoveGoopedPosition = 'IntVector2'
            IgniteCell = 'IntVector2'
            SetDirty = 'IntVector2'
            ForceClearGoopsInCell = 'IntVector2'
        }
        foreach ($name in $signatures.Keys) {
            $method = @($manager.Methods | Where-Object {
                $_.Name -ceq $name -and ($_.Parameters.ParameterType.FullName -join ',') -ceq $signatures[$name]
            })
            if ($method.Count -ne 1 -or $method[0].ReturnType.FullName -cne 'System.Void' -or
                $method[0].IsStatic -ne ($name -ceq 'ForceClearGoopsInCell')) { throw "Shipping Goop signature changed: $name" }
            $method[0].IsPublic = $true
        }
        $data = $manager.NestedTypes | Where-Object Name -ceq 'GoopPositionData'
        $data.IsNestedPublic = $true
        foreach ($field in $data.Fields) { $field.IsPublic = $true }
        foreach ($field in $manager.Fields | Where-Object Name -in 'm_goopedCells', 'm_goopedPositions', 'm_dirtyFlags', 'CHUNK_SIZE') {
            $field.IsPublic = $true
        }
        $shipping.Write($publicized)
        Write-Output 'SHIPPING_GOOP_METADATA signatures=5 typedStorage=true'
    } finally { $shipping.Dispose(); $resolver.Dispose() }
    $members = Join-Path $run.Scratch 'Adapter.cs'
    & (Join-Path $root 'tools/extract_product_members.ps1') -Source $source -Out $members `
        -Members @{'EtgMultiplayerGoopNativeAdapter.cs' = @(
            'goopNativeAdapterReady', 'goopNativeReads', 'GoopNativeCells', 'MarkGoopCellDirty',
            'GoopNativeCellState', 'GoopNativeCellExists', 'GoopReplayCellIgnite', 'GoopReplayCellRemove',
            'GoopReplayCellForceClear', 'GoopNativeLightCell', 'GoopNativeTryReadLight',
            'GoopNativeAddRefresh', 'GoopReadAddRefresh')}
    $exe = Join-Path $run.Scratch 'GoopCellDelegates.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $refs = @('UnityEngine.CoreModule.dll', 'UnityEngine.dll' | ForEach-Object { "-r:$managed/$_" }) + @("-r:$publicized", '-r:System.dll', '-r:System.Core.dll')
    $compile = Invoke-OfflineFixtureProcess $run $csc (@('-nologo', '-noconfig', '-optimize+', '-langversion:5',
        '-target:exe', "-out:$exe", $members, (Join-Path $PSScriptRoot 'GoopCellDelegateTests.cs')) + $refs) 'compile'
    if ($compile.ExitCode) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @($managed) 'test'
    $test.Text
    if ($test.ExitCode) { throw 'Shipping Goop typed cell test failed.' }
} finally { Remove-OfflineFixtureScratch $run }
