$ErrorActionPreference = 'Stop'
$root = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
$mod  = Join-Path $root 'multiplayer_mod'
$managed = Join-Path $root 'EtG_Data\Managed'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out = Join-Path $mod 'build\probe-api'
New-Item -ItemType Directory -Force -Path $out | Out-Null

$srcs = @(
  'src\EtgMultiplayerProtocol.cs',
  'src\EtgMultiplayerReliableStream.cs',
  'src\EtgMultiplayerBossChildrenWire.cs',
  'src\EtgMultiplayerProjectileWire.cs',
  'src\EtgMultiplayerStatueTrailWire.cs',
  'src\EtgMultiplayerStatueTrailGeometry.cs',
  'src\EtgMultiplayerStatueTrailResources.cs'
) | ForEach-Object { Join-Path $mod $_ }

$refs = @(
  (Join-Path $managed 'UnityEngine.CoreModule.dll'),
  (Join-Path $managed 'Assembly-CSharp.dll')
) | ForEach-Object { '/reference:' + $_ }

$args = @('-nologo','-utf8output','-codepage:65001','-langversion:5','-target:library') + $refs +
        ('-out:' + (Join-Path $out 'statue_api_probe.dll')) + $srcs

& $csc @args 2>&1 | ForEach-Object { $_ }
Write-Host ("STATUE-API-PROBE exit=" + $LASTEXITCODE + " out=" + (Join-Path $out 'statue_api_probe.dll'))
