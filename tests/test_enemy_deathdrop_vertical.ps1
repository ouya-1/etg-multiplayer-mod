#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory,[string]$SourceDirectory='')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(-not $SourceDirectory){$SourceDirectory=Join-Path $root 'src'}
$out=[IO.Path]::GetFullPath($OutputDirectory)
if(-not [IO.Path]::IsPathFullyQualified($out)){throw 'OUTPUT_MUST_BE_ABSOLUTE'}
if(Test-Path -LiteralPath $out){throw 'OUTPUT_NOT_FRESH'}
$null=New-Item -ItemType Directory -Path $out
$text=[IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyDeathDrop.cs'))
$m=[regex]::Matches($text,'(?ms)^        private bool ReplayDeathDrop\([^)]*\).*?^        \}')
if($m.Count-ne 1){throw 'REPLAY_NOT_UNIQUE'}
$body=$m[0].Value
$file=Join-Path $out 'DeathDropReplay.cs'
[IO.File]::WriteAllText($file,'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+$body+'} }',[Text.UTF8Encoding]::new($false))
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe';$exe=Join-Path $out 'EnemyDeathDropVerticalTests.exe'
& $csc -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" "-r:System.dll" "-r:System.Core.dll" $file (Join-Path $PSScriptRoot 'EnemyDeathDropVerticalTests.cs') (Join-Path $SourceDirectory 'EtgMultiplayerEnemyDeathDropWire.cs') (Join-Path $root 'src/EtgMultiplayerProjectileWire.cs')
if($LASTEXITCODE -ne 0){throw 'DEATHDROP_VERTICAL_COMPILE_FAILED'}
& $exe
if($LASTEXITCODE -ne 0){throw 'DEATHDROP_VERTICAL_TEST_FAILED'}
exit 0
