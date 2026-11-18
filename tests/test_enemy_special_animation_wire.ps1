#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $out
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerEnemyChildAnimationWire.cs', 'EtgMultiplayerEnemyChildAnimWire.cs',
    'EtgMultiplayerEnemyChildPoseWire.cs', 'EtgMultiplayerEnemySubPartsWire.cs') |
    ForEach-Object { Join-Path $project "src/$_" }
$sources += Join-Path $PSScriptRoot 'EnemySpecialAnimationWireTests.cs'
$exe = Join-Path $out 'EnemySpecialAnimationWireTests.exe'
& $csc /nologo /noconfig /utf8output /codepage:65001 /langversion:5 /optimize+ /target:exe "/out:$exe" `
    "/reference:$(Join-Path (Split-Path -Parent $csc) 'System.dll')" `
    "/reference:$(Join-Path (Split-Path -Parent $csc) 'System.Core.dll')" @sources 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_ERROR_NOT_RED' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'result.log')
$testExit = $LASTEXITCODE
Write-Output "ENEMY_SPECIAL_ANIMATION_WIRE testExit=$testExit output=$out"
exit $testExit
