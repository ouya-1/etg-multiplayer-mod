param([Parameter(Mandatory)][string]$GameDirectory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$root = Split-Path $PSScriptRoot -Parent
$managed = (Resolve-Path -LiteralPath (Join-Path $GameDirectory 'EtG_Data/Managed')).Path
$run = New-OfflineFixture '' 'etgm-goop-cell-delegates-'
try {
    $members = Join-Path $run.Scratch 'Adapter.cs'
    & (Join-Path $root 'tools/extract_product_members.ps1') -Source (Join-Path $root 'src') -Out $members `
        -Usings @('System.Reflection','System.Reflection.Emit') -Members @{'EtgMultiplayerGoopNativeAdapter.cs' = @(
            'GoopNativeLens', 'goopLens', 'GoopField', 'GoopMethod', 'ProbeGoopNativeAdapter', 'MarkGoopCellDirty',
            'GoopReplayCellForceClear','GoopNativeLightCell','ReadGoopLightFast','BuildGoopLightFastReader',
            'GoopNativeAddRefresh','ReadGoopAddRefreshFast','BuildGoopAddRefreshReader','GoopReadAddRefresh')}
    $exe = Join-Path $run.Scratch 'GoopCellDelegates.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $refs = @('Assembly-CSharp.dll', 'UnityEngine.CoreModule.dll', 'UnityEngine.dll' | ForEach-Object { "-r:$managed/$_" }) + @('-r:System.dll', '-r:System.Core.dll')
    $compile = Invoke-OfflineFixtureProcess $run $csc (@('-nologo', '-noconfig', '-optimize+', '-langversion:5',
        '-target:exe', "-out:$exe", $members, (Join-Path $PSScriptRoot 'GoopCellDelegateTests.cs')) + $refs) 'compile'
    if ($compile.ExitCode) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @($managed) 'test'
    $test.Text
    if ($test.ExitCode) { throw 'Shipping Goop cell delegate test failed.' }
} finally { Remove-OfflineFixtureScratch $run }
