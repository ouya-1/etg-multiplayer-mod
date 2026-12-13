#requires -Version 7.0
param([switch]$Baseline, [string]$ChildrenSource)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Product([string]$File) {
    if ($Baseline) {
        $lines = git -C $root show "db9d91da:src/$File"
        if ($LASTEXITCODE) { throw "Missing baseline: $File" }
        return $lines -join "`n"
    }
    if ($ChildrenSource -and $File -eq 'EtgMultiplayerBossChildren.cs') {
        return [IO.File]::ReadAllText((Resolve-Path -LiteralPath $ChildrenSource).Path)
    }
    [IO.File]::ReadAllText((Join-Path $root "src/$File"))
}
function Parse([string]$Source) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source).GetRoot()
}
function Members($Type, [string[]]$Names) {
    foreach ($name in $Names) {
        $matches = @($Type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($matches.Count -ne 1) { throw "Missing or ambiguous: $name" }
        $matches[0]
    }
}
function Plugin([string]$File) {
    (Parse (Product $File)).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}
function Model-NativeFrameRead([string]$Source) {
    $start = $Source.IndexOf('RevealGuideCombatActor(actor);')
    $end = $Source.IndexOf('frames.Add(frame);')
    if ($start -lt 0 -or $end -le $start) { throw 'Host frame sampler boundary not found' }
    $Source.Substring(0, $start) + 'BossFrame frame = ReadFixtureNativeFrame(entry.Key, actor);' + $Source.Substring($end)
}

$boss = Plugin 'EtgMultiplayerBosses.cs'
$visual = Plugin 'EtgMultiplayerBossActorVisuals.cs'
$parts = Plugin 'EtgMultiplayerReplicaParts.cs'
$children = Plugin 'EtgMultiplayerBossChildren.cs'
$childrenPublisher = (Members $children 'BroadcastBossChildren').ToString()
$members = @(Members $boss @('MsgBossState','BossRecordSize','BossPacketFlagHostManualCamera',
    'BossPacketFlagHostLockToRoom','BossPacketFlagHostPitTilesBlocked','BossPacketFlagHostSpotlight',
    'BossPacketFlagHostBlankLimited','bossSendTimer','bossSequence','hostBossPitTilesBlocked','hostBossPitTilesRoom',
    'bossSendCandidateFrames','bossSendAcceptedTogether','bossSendNoBarLogged','bossSendSeenIds','BossFrame'))
$members += Members $visual @('BroEnrageActiveField','BroOverheadInstanceField','BroOverheadTimerField',
    'BossActorVisualState','bossActorVisuals','bossActorVisualSent','bossActorVisualDropped','TickBossActorVisuals',
    'DropBossActorVisual','DropBossActorVisualObjects','ClearBossActorVisuals')
$members += Members $parts @('FloatBytesUnion','scratchBossParts','WriteSingleLittleEndian','bossPartsSendTimer','bossPartsSequence','BroadcastBossParts','BodyPrefabIndex')
$members += Members $children @('BossChildrenRetirement','bossChildrenRetirements','HasMirroredBossChildren')
$members += $childrenPublisher
$symbols = @('/optimize+','/nowarn:0649,0414,0169')
if ($Baseline) {
    $tick = Members $boss 'TickBossSync'
    $hostBranch = @($tick.Body.Statements | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq '!IsClient' })
    if ($hostBranch.Count -ne 1 -or $hostBranch[0].Statement.Statements[-1].ToString() -ne 'return;') { throw 'Baseline host dispatch changed' }
    $members += 'private void TickHostBossSync(float dt) ' + $hostBranch[0].Statement.ToString()
    $members += Model-NativeFrameRead ((Members $boss 'BroadcastBossState').ToString())
} else {
    $members += Members $boss @('hostBossCandidates','hostBossFrames','BossStateClearRepeats','hostBossStateClearRemaining','HasLiveBosses',
        'TrackHostBossCandidate','TrackHostBossState','RemoveHostBossCandidate','ClearHostBossState',
        'BroadcastBossState','SendHostBossState','TickHostBossSync','HandleBossState','BossIntroFieldsValid',
        'RecordBossIntroFlags','bossIntroFlagsSeen','bossFrames','incomingBossFrames','bossReceivedAt',
        'bossRxAccepted','bossRxInvalidLogged','bossRxIntroInvalid','bossRxIntroInvalidLogged',
        'bossHostManualCamera','bossHostLockToRoom','bossHostPitTilesBlocked','bossHostSpotlight','bossHostBlankLimited',
        'HasActiveBossHealthBarInRoom','UpdateClientBossBars','ClearBossBars','bossBarRoom','bossBarHealth','bossBarSignature',
        'bossBarUpdates')
    $members += Members (Plugin 'EtgMultiplayerCombat.cs') 'IsFinite'
    $members += Members (Plugin 'EtgMultiplayerGullIntroPresentation.cs') 'GullEnemyGuid'
    $members += Model-NativeFrameRead ((Members $boss 'CollectHostBossFrames').ToString())
    $symbols += '/define:CANDIDATE'
    $mod = Plugin 'EtgMultiplayerMod.cs'
    $registration = (Members $mod 'OnEnemyEnabled').ToString()
    $sweep = (Members $mod 'BroadcastEnemySnap').ToString()
    if (!$registration.Contains('enemyStates[id] = st;') -or !$registration.Contains('TrackHostBossCandidate(id, st);') -or
        !$sweep.Contains('RemoveHostBossCandidate(removeIds[i]);') -or
        !(Members $mod 'ClearEnemies').ToString().Contains('ClearBossState();') -or
        !(Members $boss 'ClearBossState').ToString().Contains('ClearHostBossState();') -or
        !(Members $boss 'TickBossSync').ToString().Contains('TickHostBossSync(dt);')) { throw 'Boss lifecycle wiring missing' }
    $promotion = [regex]::Match($sweep, '(?s)if \(!dead && health != null && health\.HasHealthBar.*?TrackHostBossState\(kv\.Key, kv\.Value\);')
    if (!$promotion.Success) { throw 'Boss promotion hook missing' }
    $members += 'private void RefreshFixtureBoss(KeyValuePair<int, EnemyState> kv) { HealthHaver health = kv.Value.actor.healthHaver; bool dead = health != null && health.IsDead; ' + $promotion.Value + ' }'
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'BossAlive2097Tests.cs'))
$source = 'using System; using System.Collections.Generic; using System.Net; using System.Net.Sockets; using System.Reflection; using System.Runtime.InteropServices; using System.Text;' + "`n" + $fixture
$source += "`nnamespace EtgMultiplayer { partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n}}`n"
foreach ($wire in 'EtgMultiplayerProjectileWire.cs','EtgMultiplayerBossPartsWire.cs',
        'EtgMultiplayerBossActorVisualWire.cs','EtgMultiplayerBossPresentationLifetime.cs') {
    $source += "`n" + ((Parse (Product $wire)).Members.ToFullString() -join "`n")
}
Add-Type -TypeDefinition $source -CompilerOptions $symbols
[EtgMultiplayer.EtgMultiplayerPlugin]::Run([bool]$Baseline, $childrenPublisher.Contains('in hostBossCandidates'))
