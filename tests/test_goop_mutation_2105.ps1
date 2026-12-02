#requires -Version 7.0
param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) { $OutputDirectory = Join-Path $env:TEMP ('etgm-goop-2105-' + [guid]::NewGuid().ToString('N')) }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Fresh output required' }
$null = New-Item -ItemType Directory -Path $out
$members = Join-Path $out 'Product.cs'
& (Join-Path $root 'tools/extract_product_members.ps1') -Source (Join-Path $root 'src') -Out $members -Usings System.Reflection -Members @{
    'EtgMultiplayerGoop.cs' = @('GoopPrimitivePrefix','GoopPrimitiveExit','GoopTransformPrefix','GoopTransformCirclePrefix',
        'GoopTransformExit','GoopTransformKind','GoopTransformPostfix','GoopTransformLinePostfix','goopPrimitiveChanged',
        'GoopRemoveCirclePostfix','GoopCirclePostfix','GoopRingPostfix','GoopLinePostfix','GoopRectPostfix',
        'GoopRemovePositionPrefix','GoopAddPositionPrefix','GoopAddPositionPostfix','GoopCellRefreshKey','goopCellRefreshSentAt',
        'goopCellRefreshExpiry','GoopCellRefreshCooldownSeconds','ShouldThrottleGoopCellRefresh',
        'GoopAddObservation','goopAddObservation','GoopAddObservationHook',
        'GoopObserveAddCreation','GoopObserveAddRefresh','GoopAddChanged')
    'EtgMultiplayerGoopNativeAdapter.cs' = @('GoopNativeAddRefresh')
}
$exe = Join-Path $out 'GoopMutation2105.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 /optimize+ /define:GOOP_OBSERVED_ADD "/out:$exe" $members (Join-Path $PSScriptRoot 'GoopMutation2105Tests.cs') (Join-Path $PSScriptRoot 'fixtures/GoopObservedAddFixture.cs') (Join-Path $root 'src/EtgMultiplayerGoopWire.cs')
if ($LASTEXITCODE) { throw 'Goop mutation compile failed' }
& $exe
if ($LASTEXITCODE) { throw 'Goop mutation tests failed' }
Write-Output "GOOP_MUTATION_EVIDENCE $out"
