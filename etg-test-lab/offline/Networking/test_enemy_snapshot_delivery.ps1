#requires -Version 7.0
param([ValidateSet('All','Rate','Terminal')][string]$Case = 'All')
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$units = Get-EtgmSourceFile (Join-Path $root src) | Group-Object Name -AsHashTable -AsString
function Source([string]$unit) {
    $paths = $units["EtgMultiplayer$unit.cs"]
    if ($paths.Count -ne 1) { throw "Expected one source for $unit" }
    $paths[0].FullName
}
function Read-Type([string]$unit, [string]$name = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Source $unit)))
    $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name }
}
function Pick($owner, [string]$names) {
    foreach ($name in $names.Split(' ')) {
        $found = @($owner.Members | Where-Object { !$_.ExplicitInterfaceSpecifier -and ($_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
        if ($found.Count -ne 1) { throw "Expected one $name, got $($found.Count)" }
        $found[0]
    }
}
$life = Read-Type ModEnemyLifecycle
if ($Case -ne 'Rate') {
    function Between([string]$text, [string]$first, [string]$after) {
        $begin = $text.IndexOf($first, [StringComparison]::Ordinal)
        $end = $text.IndexOf($after, $begin, [StringComparison]::Ordinal)
        $text.Substring($begin, $end - $begin)
    }
    $world = Read-Type World
    $send = & (Join-Path $PSScriptRoot 'test_t3_p3_w16_09.ps1') -DeliveryFixture
    $broadcast = (Pick $life BroadcastEnemySnap).ToString()
    $snap = (Pick $life HandleEnemySnap).ToString()
    $remove = (Pick $life HandleEnemyRemove).ToString()
    $effect = (Pick (Read-Type DeathFx EnemyDeathFxFlow) PresentDeathParticles).ToString()
    $profiles = Read-Type EnemyDeathProfiles EnemyDeathProfiles
    $wire = foreach ($unit in 'ProjectileWire','EnemyGunPoseWire','EnemySnapWire','DeathStreamWire') {
        $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Source $unit)))
        $syntax.GetRoot().Members[0].ToString()
    }
    $delivery = @"
$send
$($wire -join "`n")
namespace EtgMultiplayer {
    $(Read-Type EnemyDeathProfiles EnemyDeathDescriptor)
    static class EnemyDeathProfiles {
        $(Pick $profiles 'WireRecordSize CorpseNone CorpseVisualOnly CorpseAuthoritative VariantDissolve VariantNormal TintDeathTint StatusPoisoned')
    }
    public partial class EtgMultiplayerPlugin {
        $(Pick $world 'MsgEnemyDeath BuildEnemyDeathPacket BuildEnemyRemovalPacket BroadcastWorldPacket IsEnemyTombstoned BuryEnemyId MaxEnemyTombstones ParseDeathRecords')
        $(Pick $life 'enemySnapBatchSeq NextEnemySnapSeq enemySnapshotBuffers BroadcastEnemySnapshotChunk PackEnemySnapshotChunkCount EnemySample GetEnemySample ApplyEnemySnapSample IsEnemySampleNewer ApplyEnemyTerminal')
        $(Between (Read-Type Mod).ToString() 'private const byte EnemySnapFlagFlip' 'private const byte MsgEnemyRemove')
        $(Pick (Read-Type Corpses CorpseReplication) AlignDyingCorpse)
        private sealed partial class EnemyState {
            $(Pick (Pick $life EnemyState) 'hostSnapQuantX hostSnapFlags hostSnapShadow hostSnapBeamHold hostSnapHeight hostSnapTimeScale hostSnapGunPose')
        }
        void Publish(List<KeyValuePair<int,EnemyState>> alive, List<int> removeIds, List<EnemyDeathDescriptor> deaths) {
            $(Between $broadcast 'int maxDeathRecords =' 'if (Time.unscaledTime >= enemyLifecycleState.enemyChildPoseTimer)')
        }
        $(Between $snap 'private void HandleEnemySnap' 'if (!enemyStates.TryGetValue(s.id, out st) || st.actor == null)')
                if (!enemyStates.TryGetValue(s.id, out st)) continue;
                $(Between $snap 'if (!ApplyEnemySnapSample(st, s, arrivalTime))' 'if (stale > 0)')
        }
        $(Between $remove 'private void HandleEnemyRemove' 'string spawnGuid =')
                BuryEnemyId(id);
                bool streamedDeath = false;
                $(Between $remove 'if (hadState)' 'string stopEvent =')
                    }
                    RemoveEnemyState(id);
                }
            }
        }
        void SpawnDeathEffect(AIActor actor) {
            var p = this;
            $(Between $effect 'if (actor == null)' '// 燃烧死亡')
        }
    }
}
$([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EnemyTerminalDeliveryTests.cs')))
"@
    Add-Type -TypeDefinition $delivery -CompilerOptions '/langversion:5','/nowarn:0649,0414,0219'
    [EtgMultiplayer.EtgMultiplayerPlugin]::TerminalDelivery()
    if ($Case -eq 'Terminal') { return }
}
$peer = Pick (Read-Type ModNetworkHeartbeat) Peer
$tick = Pick $life TickEnemySync
$hostBranch = $tick.Body.Statements[0].WithElse($null)
$product = @"
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer {
    static class ShutdownLogFlow {
        $(Pick (Read-Type ModLoggingShutdown ShutdownLogFlow) DatagramLossOf)
    }
    partial class EtgMultiplayerPlugin {
        internal sealed class Peer {
            $(Pick $peer 'handle assignedSlot lastRx hasDatagramBaseline peerDatagramsSent peerDatagramsDecoded datagramSentBase datagramDecodedBase')
        }
        private sealed class EnemyLifecycleState {
            $(Pick (Pick $life EnemyLifecycleState) 'enemySnapTimer lastActiveEnemySnapCount lastObservedDatagramLoss')
        }
        $(Pick (Read-Type Session) PeerTimeout)
        $(Pick (Read-Type PerfSwitches) DatagramLossOf)
        $(Pick $life 'enemyLifecycleState SelectCurrentEnemySnapInterval')
        void TickEnemySync(float dt) { $hostBranch }
    }
}
"@
$work = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ('enemy-snapshot-' + [guid]::NewGuid().ToString('N')))
$projection = Join-Path $work 'EnemySnapshotProduct.cs'
$exe = Join-Path $work 'EnemySnapshotDelivery.exe'
try {
    [IO.File]::WriteAllText($projection, $product)
    $files = @(
        foreach ($unit in 'Protocol','ReliableStream','Transport','TransportPolicy','SteamSocketsNative','SteamSocketsTransport',
            'HybridTransport','UdpTransport','ProjectileWire','EnemyGunPoseWire','EnemySnapWire','EnemyReplicaAdmissionRuntimeCore') { Source $unit }
        Join-Path $root 'etg-test-lab/support/steam-sockets/FakeBridgeExports.cs'
        Join-Path $PSScriptRoot 'EnemySnapshotDeliveryTests.cs'
        $projection
    )
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    & $compiler -nologo -langversion:5 -platform:x64 -optimize+ -codepage:65001 -nowarn:0649,0414 "-out:$exe" @files
    if ($LASTEXITCODE) { throw 'Enemy snapshot fixture compilation failed' }
    & $exe Rate
    if ($LASTEXITCODE) { throw "Enemy snapshot $Case failed" }
} finally {
    foreach ($file in $projection,$exe) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    [IO.Directory]::Delete($work.FullName)
}
