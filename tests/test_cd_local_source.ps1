#requires -Version 7.0
param([string]$BaselineRevision = '4edb1064')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$source = Join-Path $project 'src'
$mod = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerMod.cs'))
$bosses = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerBosses.cs'))
$baseline = (git -C $project show "${BaselineRevision}:src/EtgMultiplayerMod.cs") -join "`n"
if ($LASTEXITCODE) { throw "Cannot read baseline $BaselineRevision" }

function Method([string]$Text, [string]$Name) {
    $matches = [regex]::Matches($Text, '(?ms)^        (?:private|internal) [^\r\n]*\b' + $Name +
        '\([^\{]*?\)\r?\n        \{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Expected one method $Name" }
    $matches[0].Value
}
function Fields([string]$File, [string[]]$Names) {
    $text = [IO.File]::ReadAllText((Join-Path $source $File))
    foreach ($name in $Names) {
        $matches = [regex]::Matches($text, '(?m)^        (?:public|private) [^;=\r\n]+?\b' + $name + '\b[ \t]*(?:[=,][^;\r\n]*)?;')
        $matches = @($matches | Where-Object { $_.Value -notmatch '\(' -or $_.Value -match '= new ' })
        if ($matches.Count -ne 1) { throw "Expected one field $File/$name" }
        $matches[0].Value
    }
}
function Slice([string]$Text, [string]$Start, [string]$End) {
    $begin = $Text.IndexOf($Start, [StringComparison]::Ordinal)
    $finish = if ($begin -ge 0) { $Text.IndexOf($End, $begin, [StringComparison]::Ordinal) } else { -1 }
    if ($finish -le $begin) { throw "Missing source slice $Start to $End" }
    $Text.Substring($begin, $finish - $begin)
}

$spawn = Slice (Method $mod 'MaterializeEnemySpawn') '// Keep sprite geometry' 'EnemyState st = new EnemyState();'
$boss = Slice (Method $bosses 'TickBossSync') 'AIActor actor = state.actor;' 'if (actor.sprite != null)'
$clear = Slice (Method $mod 'ClearEnemies') '{' 'DrawSmoothing.ClearAll();'
$pose = Slice (Method $mod 'TickSend') 'Vector3 pos = Vector3.zero;' 'if (type == MsgPlayerState)'
$writer = Method $mod 'BroadcastEnemySnapshotChunk'
$oldWriter = (Method $baseline 'BroadcastEnemySnapshotChunk').Replace('BroadcastEnemySnapshotChunk(', 'BroadcastBaselineChunk(')
$members = @(
    Fields 'EtgMultiplayerMod.cs' @('enemySnapshotBuffers','enemySnapBatchSeq','snapChunksSent','Magic','MsgEnemySnap',
        'enemyDummiesFrame','enemyDummiesRoom','enemyDummiesRooms','canCreateEnemyDummiesThisFrame',
        'localPoseSprite','localPoseAnimator','localPoseClip','localPoseClips','localPosePilot','localPoseClipIndex',
        'enemySpawnBehaviours','enemySpawnColliders','MsgPlayerState','MsgHeartbeat','FlagPilotPose','FlagFlipX',
        'FlagBodyHidden','FlagStealthed','FlagAltCostume','FlagMetalSkin','FlagPetting')
    Fields 'EtgMultiplayerIdentity.cs' 'ProtocolRevision'
    Fields 'EtgMultiplayerSession.cs' 'MaxLobbyCharacterIdentity'
    Method $mod 'NextEnemySnapSeq'
    Method $mod 'CanCreateEnemyDummies'
    Method $mod 'ClearEnemyDummiesRoomCache'
    $writer
    $oldWriter
    "private void PrepareSpawn(GameObject go) {`n$spawn`n}"
    "private void ApplyBossAwake(EnemyState state, BossFrame frame) {`n$boss`n}"
    "private void ClearEnemies() $clear }"
    "private byte SampleClip(out byte flagsOut) {`n$pose`n flagsOut = flags; return clipIdx; }"
)
$wireConstants = Fields 'EtgMultiplayerProtocol.cs' @('Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload')
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdLocalSourceTests.cs'))
$code = @(
    'using System; using System.Collections.Generic; using System.Runtime.InteropServices;'
    $fixture
    "namespace EtgMultiplayer { public static class WireProtocol { $($wireConstants -join "`n") }"
    "public partial class EtgMultiplayerPlugin { $($members -join "`n") } }"
    foreach ($name in 'ProjectileWire','EnemySnapWire','EnemyGunPoseWire') {
        [IO.File]::ReadAllText((Join-Path $source "EtgMultiplayer$name.cs")) -replace '(?m)^using [^;]+;\r?\n', ''
    }
) -join "`n"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunCdLocal()
