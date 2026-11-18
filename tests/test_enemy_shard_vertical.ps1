#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory,[string]$SourceDirectory='')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(-not $SourceDirectory){$SourceDirectory=Join-Path $root 'src'}
if(-not [IO.Path]::IsPathFullyQualified($SourceDirectory)){throw 'SOURCE_MUST_BE_ABSOLUTE'}
$out=[IO.Path]::GetFullPath($OutputDirectory)
if(-not [IO.Path]::IsPathFullyQualified($out)){throw 'OUTPUT_MUST_BE_ABSOLUTE'}
if(Test-Path -LiteralPath $out){throw 'OUTPUT_NOT_FRESH'}
$null=New-Item -ItemType Directory -Path $out
$text=[IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyShardFx.cs')).Replace("`r`n","`n").Replace("`r","`n")
$members=@()
$mod=[IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'))
$clear=[regex]::Match($mod,'(?ms)^        private void ClearEnemies\(\).*?^        \}')
if($clear.Value -notmatch '(?m)^            ClearEnemyShardFx\(\);\s*$'){throw 'ClearEnemies must release shard state'}
foreach($name in @('ShardSpawnPrefix','ShardSpawnPostfix','HandleEnemyShardBurst','ShardWireIdFor','ResolveShardSlot','QuantizeShardForce','QuantizeShardSpawn','BuildEnemyShardBurstPacket','ReadEnemyShardBurstRecord','ValidateEnemyShardBurst','ReplayShardRecord','PendingToRecord','ClearEnemyShardFx','TickEnemyShardFx','CaptureShardRecord','CanTraceShard','ShardTrace')){
 $pattern='(?ms)^        (?:private|internal|public) [^\r\n]*\b'+$name+'\([^)]*\).*?^        \}'
 $m=[regex]::Matches($text,$pattern)
 if($name-eq 'ReplayShardRecord' -and $m.Count-eq 2){$m=@($m[1])}
 if($m.Count-ne 1){throw "METHOD_NOT_UNIQUE: $name"};$members+=$m[0].Value
}
$deathDrop=[IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyDeathDrop.cs'))
foreach($name in @('CaptureDeathDrop','DeathDropTrace','CanTraceDeathDrop','DeathDropKindName')){
 $matchesFound=[regex]::Matches($deathDrop,'(?ms)^        private [^\r\n]*\b'+$name+'\([^)]*\).*?^        \}')
 if($matchesFound.Count -ne 1){throw "METHOD_NOT_UNIQUE: $name"};$members+=$matchesFound[0].Value
}
foreach($name in @('EnemyShardBurstRecord','EnemyShardBurstPending')){
 $m=[regex]::Matches($text,'(?ms)^        private sealed class '+$name+'\b.*?^        \}');if($m.Count-ne 1){throw "CLASS_NOT_UNIQUE: $name"};$members+=$m[0].Value
}
foreach($name in @('MsgEnemyShardBurst','EnemyShardBurstHeaderSize','EnemyShardBurstRecordSize','EnemyShardBurstMaxRecords','EnemyShardBurstPerDeathMax','EnemyShardBurstChunkMax','EnemyShardBurstPendingMax','EnemyShardBurstForceUnits','EnemyShardBurstSpawnUnits')){
 $m=[regex]::Matches($text,'(?ms)^        private const [^\r\n]*\b'+$name+'\b[^;]*;');if($m.Count-ne 1){throw "CONSTANT_NOT_UNIQUE: $name"};$members+=$m[0].Value
}
$methods='using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+($members-join "`n")+'} }'
$file=Join-Path $out 'ShardVerticalMethods.cs';[IO.File]::WriteAllText($file,$methods,[Text.UTF8Encoding]::new($false))
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe';$exe=Join-Path $out 'EnemyShardVerticalTests.exe'
$boostFile=Join-Path $SourceDirectory 'EtgMultiplayerEnemyDeathDropWire.cs'
& $csc -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" "-r:System.dll" "-r:System.Core.dll" $file $boostFile (Join-Path $PSScriptRoot 'EnemyShardVerticalTests.cs') (Join-Path $root 'src/EtgMultiplayerProjectileWire.cs')
if($LASTEXITCODE -ne 0){throw 'SHARD_VERTICAL_COMPILE_FAILED'}
& $exe
if($LASTEXITCODE -ne 0){throw 'SHARD_VERTICAL_TEST_FAILED'}
exit 0
