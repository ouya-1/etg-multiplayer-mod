#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $out.StartsWith(([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'), [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $out)) { throw 'Use a fresh TEMP directory.' }
$null = New-Item -ItemType Directory -Path $out
$src = Join-Path $project 'src'
$members = @{
    'EtgMultiplayerMod.cs' = @('EnemyState','EnemySample','HandleEnemySnap','ApplyEnemySnapSample','GetEnemySample','IsEnemySampleNewer',
        'EnemySnapshotRecordSize','EnemySnapFlagFlip','EnemySnapFlagHittable','EnemySnapFlagVisible','EnemySnapFlagGunHidden',
        'EnemySnapFlagHandHidden','EnemySnapFlagGone','EnemySnapFlagInactive','EnemySnapFlagEngaged','ApplyEnemyBodyFrame',
        'ReplicaFrameDriftMax','ReplicaFrameNudgeSeconds','snapUndefinedFlagCount')
    'EtgMultiplayerBosses.cs' = @('clientMeduziIntroStarted')
    'EtgMultiplayerMeduziMuzzle.cs' = @('MeduziMuzzleGuid')
    'EtgMultiplayerWorld.cs' = @('PendingEnemyPose')
    'EtgMultiplayerSpectres.cs' = @('ClientSpectreView','DriveSpectreHaunt','ApplySpectreClipFrame','SetSpectreCopiesActive')
    'EtgMultiplayerEnemyChildAnimator.cs' = @('enemyChildPresentedSprites')
    'EtgMultiplayerEnemySubParts.cs' = @('BroadcastEnemySubParts','EnemySubPartsSampleInterval','EnemySubPartsLogSeconds')
}
$slice = Join-Path $out 'Special.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $src -Out $slice -Members $members
$exe = Join-Path $out 'AnimationSpecial.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('EtgMultiplayerEnemySubPartsWire.cs', 'EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerEnemyChildPlayback.cs',
    'EtgMultiplayerEnemyGunPoseWire.cs', 'EtgMultiplayerEnemySnapWire.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerReplicaRootPlayback.cs') | ForEach-Object { Join-Path $src $_ }
& $compiler /nologo /utf8output /langversion:5 /codepage:65001 /nowarn:0649 "/out:$exe" $slice @dependencies (Join-Path $PSScriptRoot 'EnemyAnimationSpecialTests.cs')
if ($LASTEXITCODE) { throw 'Animation slice failed to compile.' }
& $exe | Tee-Object -FilePath (Join-Path $out 'checks.txt')
exit $LASTEXITCODE
