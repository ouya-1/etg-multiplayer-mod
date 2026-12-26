param([switch]$GunChild, [switch]$OwnerLease, [switch]$Reload)

. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$weaponSources = @(Get-EtgmSourceFile $src)
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Read-WeaponType($file, $name = 'EtgMultiplayerPlugin') {
    $path = $weaponSources.Where({ $_.Name -ceq "EtgMultiplayer$file.cs" })
    if ($path.Count -ne 1) { throw "Expected one source for $file" }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path[0].FullName))
    $types = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($types.Count -ne 1) { throw "Expected one $name in $file" }
    $types[0]
}

function Pick($type, [string[]]$names) {
    foreach ($name in $names) {
        $hit = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($hit.Count -ne 1) { throw "Missing or ambiguous member: $name" }
        $hit[0].ToString()
    }
}

$shots = Read-WeaponType PlayerShots
$handler = $shots.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandlePlayerShots' }
$arrival = @($handler.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq '!existing' -and $_.ToString().Contains('shot.firstSeen')
})
if ($arrival.Count -ne 1) { throw 'Expected one accepted first-arrival block' }
$big = Read-WeaponType BigShotgun
$weapons = Read-WeaponType Weapons
$state = Read-WeaponType WeaponsState EtgMultiplayerWeaponsState
$meshes = Read-WeaponType PlayerMeshes
$operation = Read-WeaponType WeaponRemoteOperation RemoteGunOperationPlayback
$playbackHost = $big.Members | Where-Object { $_.Identifier.ValueText -ceq 'RemoteGunPlaybackHost' }
$playback = @(
    Pick $shots @('TeammateShotCapacity','SlotEndedShots','CreateEndedTeammateShotsBySlot',
        'endedTeammateShotsBySlot','DestroyTeammateShot','playerShotLifecycleCounters')
    (Read-WeaponType PlayerShotLifecycleCountersCore PlayerShotLifecycleCountersCore).ToString()
    Pick $weapons @('NoRemoteGun','PhaseFire','PhaseThrownOut','RemoteGunFireSampleWindow')
    Pick $big @('RemoteGunOperation','RemotePlayback','IngestRemoteGunOperation','ConsumeRemoteGunOperation',
        'LatchRemoteGunShot','RemoteGunShotSeen')
    'EtgMultiplayerPlugin weaponsState { get { return this; } }'
    Pick $state @('remoteGunOperations','remoteGunOperationSegments','remoteGunReloadWindows','operationReplay')
    'internal class WeaponOperationReplayCore {'
    $replay = Read-WeaponType WeaponOperationReplayCore WeaponOperationReplayCore
    Pick $replay @('remoteGunOperationResets','RecordOperationReset')
    if ($Reload) { Pick $replay @('RecordReloadCancelSkip','CancelSkips','remoteGunVfxReplay','Replay') }
    '} internal struct RemoteGunPlaybackHost {'
    Pick $playbackHost @('plugin','RemoteGunPlaybackHost','Fire','FireWindow','Started','Session','Epoch',
        'Owner','LeaseCurrent','LocalGun','ProbeShots')
    'internal EtgMultiplayerPlugin State { get { return plugin.weaponsState; } }'
    if ($Reload) {
        Pick $playbackHost @('LogLimit','Floor','Verbose','SendRate','Visual','Descriptor','ReloadSceneCurrent',
            'HasGhost','ShadowGun','ClipFps','Start','Mount','SpawnShell','Log')
    }
    '} static class RemoteGunOperationPlayback {'
    Pick $operation @('IngestRemoteGunOperation','BeginRemoteGunOperation','CloseRemoteGunReload','LatchRemoteGunShot',
        'ConsumeRemoteGunOperation','ResolveRemoteGunFire','RemoteGunShotSeen')
    if ($Reload) {
        Pick $operation @('PruneRemoteGunOperations','StartRemoteReloadCasings','RemoteReloadRoutineCurrent',
            'RemoteReloadCasingRoutine','RemoteReloadContext','TakeRemoteReloadLog','MirrorGun','BrakeAngle180')
    }
    'static float RemoteGunReloadDuration(Host host, ushort gun) { return host.State.RemoteGunReloadDuration(gun); }'
    '}'
    Pick $weapons 'RemoteReloadLogSeconds'
    if ($OwnerLease) {
        Pick $meshes @('WeaponOwnerForSlot','FromWireGunId')
        Pick $big @('PlayerShotOwnerLease','playerShotOwners','playerShotLifetime','ShotLeasePort','PlayerShotPeer',
            'PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent')
        'internal struct PlayerShotLeasePort {'
        Pick ($big.Members | Where-Object { $_.Identifier.ValueText -ceq 'PlayerShotLeasePort' }) @(
            'p','PlayerShotLeasePort','Started','Session','Epoch','Lifetime','Client','Host','Floor','Slot','Blocked','PeerAt','Find')
        '} static class PlayerShotLeasePolicy {'
        Pick (Read-WeaponType PlayerShotLease PlayerShotLeasePolicy) @('PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent')
        '}'
    }
    if ($GunChild) {
        $presentation = Read-WeaponType BigShotgunPresentation
        Pick $presentation @('remoteGunChildPresentations','remoteGunChildAttached','remoteGunChildRetired',
            'remoteGunChildIneligible','remoteGunChildFailures','remoteGunChildTicks','TickRemoteGunChildPresentation')
        'struct GunChildPort {'
        Pick ($presentation.Members | Where-Object { $_.Identifier.ValueText -ceq 'GunChildPort' }) @(
            'owner','GunChildPort','PhaseThrownOut','SessionStarted','Visuals','Records','Owner','Template','LogFailure',
            'Attached','Retired','Ineligible','Failed','Ticked')
        '} static class RemoteGunChildFlow {'
        Pick (Read-WeaponType GunChildPresentation RemoteGunChildFlow) @('RemoteGunChildPresentation','RemoteGunChildLimit',
            'RemoteGunChildKindNone','RemoteGunChildKindIdleVfx','RemoteGunChildKindGunderfury','RemoteGunChildKindParticles',
            'TickRemoteGunChildPresentation','GunderfuryAttachmentUnchanged','RemoteGunChildKindFor','RemoteGunChildRecord',
            'AttachRemoteGunChild','AttachRemoteGunChildIdle','RetireRemoteGunChildRecord','RetireRemoteGunChildPresentation')
        @'
        static bool TryCreateRenderOnlyChild(GameObject source, object parent, string name, out GameObject root, out int destroyed) {
            return Instance.TryCreateRenderOnlyChild(source,parent,name,out root,out destroyed);
        }
        static void LogRemoteGunChild(GunChildPort host,RemoteGunChildPresentation record,string reason) {}
        static void RetireAllRemoteGunChildPresentations(GunChildPort host,string reason) { throw new Exception(reason); }
        static void AttachRemoteGunChildParticles(GunChildPort host,RemoteGunChildPresentation record,Peer peer,RemoteGunVisual visual,Gun gun) {}
        static void EnsureRemoteGunChildActivated(GunChildPort host,RemoteGunChildPresentation record,RemoteGunVisual visual) { record.stageActivated=true; }
        static void TickRemoteGunChildParticles(GunChildPort host,RemoteGunChildPresentation record,Peer peer) {}
        static void TickRemoteGunChildIdleVfx(GunChildPort host,RemoteGunChildPresentation record) {}
        static void TickRemoteGunChildGunderfury(GunChildPort host,RemoteGunChildPresentation record,Gun gun,RemoteGunVisual visual) {}
        static Dictionary<int,int> BuildGunderfuryTierSpriteMap(GunderfuryController controller,Gun gun,RemoteGunChildPresentation record) { return null; }
    }
'@
    }
) -join [Environment]::NewLine
