#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [string]$PluginDll = (Join-Path $PSScriptRoot '../../../../build/EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$core = Join-Path $GameRoot 'BepInEx/core'
$managed = Join-Path $GameRoot 'EtG_Data/Managed'
$plugin = (Get-TestInputPlainItem $PluginDll).FullName
$names = 'ShadowPlayer','BulletClearTargetScopes','MasteryHiddenFloorRules','CompatBeamRelay','CompatWireMap',
    'Combat','Devolver','FreezeHits','WolfHits','PlayerExplosionDamage','Protocol'
$files = Get-EtgmSourceFile (Join-Path $repo 'src') | Where-Object { $_.BaseName -creplace '^EtgMultiplayer','' -cin $names }
$index = New-TestInputIndex -SourceFiles $files.FullName -ReferencePath @("$managed/Assembly-CSharp.dll", "$core/0Harmony.dll")
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
function Members([string]$kind, [string[]]$names, [string]$typeName = $owner) {
    foreach ($name in $names) {
        (Get-TestMember -Index $index -TypeName $typeName -Kind $kind -Name $name).Source
    }
}
$installer = Get-TestMember -Index $index -TypeName $owner -Kind Method -Name InstallShadowPlayerHooks
$beamLoop = $installer.Node.Body.Statements | Where-Object { $_.ToString() -cmatch '\bbeam(Enter|Exit|Controllers|Methods|Failures)\b' }
$source = @(
    'using System; using System.Reflection; using System.Collections.Generic; using HarmonyLib; namespace EtgMultiplayer {'
    'static class MasteryHiddenFloorRules {'
    Members Method ShouldScopeClientBeamRoomTargets,ShouldScopeClientProjectileRoomTargets EtgMultiplayer.MasteryHiddenFloorRules
    '} static class CompatBeamRelayPolicy {'
    Members Method AllowShadowBeamFrameUpdate EtgMultiplayer.CompatBeamRelayPolicy
    '} static class WireProtocol {'
    Members Field EnvelopeSize,DatagramBudget,MaxInnerPayload EtgMultiplayer.WireProtocol
    '} partial class EtgMultiplayerPlugin {'
    Members Field shadowPlayerSet,shadowBeams,shadowBeamSourceGunIds,shadowEffectDepth,clientProjectileRoomTargetsDepth
    Members NestedType ShadowBeamHooks,DevolverHit,DevolverScope,HitTicket,PendingEnemyHit
    Members Method IsShadowPlayer,IsShadowBeam,CollectConcreteBeamControllerTypes
    Members Method ClientBasicBeamHomingTargetsPrefix,ClientAutoLockBeamTargetsPrefix,ClientProjectileTargetsScopeFinalizer
    Members Field devolverScope,EnemyHitDevolver,EnemyHitFreeze,EnemyHitWolf,EnemyHitNativePlayerExplosion
    Members Method DevolverBeamPrefix,BeginDevolverScope,DevolverScopeFinalizer,ShouldHoldDevolverHit,HoldDevolverHit,FinishHeldHits
    Members Method IsCurrentHit,HitSessionMatches,ActiveHit,TrySendableHit,DispatchInitialHit,SendHitSingle
    'int InstallBeams(Installer harmony) { int count = 0;'
    $beamLoop | ForEach-Object ToString
    'return count; } } }'
)
$out = (New-Item -ItemType Directory -Path (Join-Path $env:TEMP ('beam-scopes-' + [guid]::NewGuid().ToString('N')))).FullName
$ownerName = (Get-Acl -LiteralPath $out).Owner
$projection = Join-Path $out 'Projection.cs'
$exe = Join-Path $out 'BeamScopes.exe'
try {
    [IO.File]::WriteAllLines($projection, [string[]]$source)
    $refs = foreach ($lib in '0Harmony','MonoMod.Utils','Mono.Cecil') { "/r:$core/$lib.dll" }
    & "$env:SystemRoot/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /codepage:65001 /langversion:5 /optimize+ /nowarn:0649,0414 "/out:$exe" @refs $projection (Join-Path $PSScriptRoot 'BeamScopeHarmonyTests.cs') (Join-Path $PSScriptRoot 'BeamScopeBehaviorTests.cs')
    if ($LASTEXITCODE) { throw 'Beam scope fixture compilation failed' }
    & $exe $core $managed $plugin
    if ($LASTEXITCODE) { throw 'Beam scope composition failed' }
} finally {
    $dir = Get-TestInputPlainItem $out
    if ((Get-Acl -LiteralPath $dir.FullName).Owner -cne $ownerName) { throw 'Beam output owner changed' }
    foreach ($path in $projection,$exe) {
        if (Test-Path -LiteralPath $path) {
            $file = Get-TestInputPlainItem $path
            if ($file.DirectoryName -ne $out) { throw 'Unexpected beam output path' }
            [IO.File]::Open($path, 'Open', 'Read', 'None').Dispose()
            Remove-Item -LiteralPath $path
        }
    }
    [IO.Directory]::Delete($out)
}
