#requires -Version 7.0
param([string]$SourceRoot=(Split-Path -Parent $PSScriptRoot),[switch]$Pr05Baseline)
$ErrorActionPreference='Stop'
$src=Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path src
$out=Join-Path $env:TEMP ('etgm-compat-weapons-'+[guid]::NewGuid().ToString('N')); $null=New-Item -ItemType Directory -Path $out; "output=$out"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'); Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Read-Syntax($path) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot() }
# Reuse the existing Unity/animator stand-ins, but not any old weapon test or product logic.
$fixture=Read-Syntax (Join-Path $PSScriptRoot 'WeaponPresentationTests.cs')
$types=$fixture.Members | Where-Object { ([string]$_.Name) -cin 'UnityEngine','HarmonyLib' -or $_.Identifier.ValueText -cin 'tk2dSpriteDefinition','tk2dSpriteCollectionData','tk2dBaseSprite','tk2dSprite','GameManager','PlayerController','PlayerSpaceshipController' }
$typesFile=Join-Path $out 'UnityBoundary.cs'
[IO.File]::WriteAllText($typesFile,"using System; using System.Collections.Generic; using UnityEngine;`n"+(($types|ForEach-Object {$_.ToString()}) -join "`n"))
$requests=@{
 'EtgMultiplayerWeapons.cs'='ToWireGunId FromWireGunId ResolveWireGun WriteWeaponFooter BuildWeaponDescriptor IngestWeaponFooter IngestWeaponDescriptor WeaponFooterValid HandleClientWeaponDescriptor SameWeaponIdentity SameWeaponSample WeaponDescriptorOriginCurrent WeaponOwnerForSlot CollectionHash GunContentHash WriteQuantised ReadQuantised LocalFlatColor TryGunVfxOverrideAddress ReplayRemoteGunFire GunVfxEventsPerSample FlagShotCountMask gunVfxSpawned gunVfxFinalSpawned gunVfxCriticalSpawned gunVfxDropped NoRemoteGun WeaponFooterSize WeaponFooterOffset WeaponSecondaryOffset WeaponSecondaryBlockSize WeaponMuzzleOverrideOffset WeaponPhaseOffset OverrideColorOffset FlatColorOffset PhaseIdle PhaseThrowPrep HandOffsetScale WeaponDescriptorSize WeaponDescriptorKindGun RemoteWeaponDescriptor RemoteSecondarySample localEquipmentRevision lastBuiltWeaponDescriptor descriptorResendAt lastLocalGunId lastLocalGunCollection lastLocalSecondaryGunId lastLocalSecondaryBaseSprite lastLocalSecondaryCollectionHash lastLocalSecondaryContentHash lastLocalSecondaryClipCount lastLocalSecondaryPresent localGunSwitches localSecondarySwitches gunSwitchedThisSample secondaryPresenceSamples remoteGunFooterMisses secondaryFooterMisses remoteSecondarySamplesReceived remoteSecondarySamples localOperationId localSecondaryOperationId ShadowShotBit ShadowShotPulse primaryShot lastLocalPhase lastSecondaryPhase localPhaseStartedAt lifeOrbStateBits ShipAimAngleField remoteGunDescriptors remoteWeaponDescriptorHeads descriptorAccepted descriptorCollectionUnresolved descriptorLastRefusal remoteReloadPeer remoteReloadLastOp remoteReloadCancelSkips FlagFireCaptured FlagFinalPool FlagCriticalPool';
 'EtgMultiplayerPlayerShots.cs'='DescribeGunShot ResolvePlayerShotPrefab TryGunShotModule GunShotProjectileAt PlayerShotFrameMatches PlayerShotSprite';
 'EtgMultiplayerBeholsterProjectiles.cs'='BeholsterProjectileTentacles ResolveBeholsterProjectilePrefab';
 'EtgMultiplayerProjectiles.cs'='ProjectileMatches'
}
function Get-ProductPath($file) {
 if(!$Pr05Baseline){return (Join-Path $src $file)}
 $path=Join-Path $out $file
 if(!(Test-Path -LiteralPath $path)){
    $old=& git -C $SourceRoot show "1672a88f:src/$file"; if($LASTEXITCODE){throw "PR05 source missing: $file"}
    [IO.File]::WriteAllText($path,($old -join "`n"))
 }; return $path
}
if (!$Pr05Baseline) { $requests['EtgMultiplayerWeapons.cs'] += ' LogWeaponFailure weaponFailureLogAt' }
$members=foreach($file in $requests.Keys){
 $wanted=$requests[$file].Split(' '); $root=Read-Syntax (Get-ProductPath $file)
 $plugin=$root.DescendantNodes()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}
 foreach($node in $plugin.Members){
    if($node.Identifier.ValueText -cin $wanted -or @($node.Declaration.Variables|Where-Object {$_.Identifier.ValueText -cin $wanted}).Count){$node.ToString()}
 }
}
$pulse = !$Pr05Baseline -and [bool]($members -cmatch 'struct ShadowShotPulse')
if ($pulse) {
    $session=(Read-Syntax (Join-Path $src 'EtgMultiplayerSession.cs')).DescendantNodes()
    $members+=($session | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'RelayRemotePose'}).ToString()
    $syntax=(Read-Syntax (Join-Path $src 'EtgMultiplayerProtocol.cs')).DescendantNodes()
    $protocol=$syntax | Where-Object {$_.Identifier.ValueText -ceq 'WireProtocol' -and $_.Members}
    $fields=$protocol.Members | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and ($_.Declaration.Variables.Identifier.ValueText -match '^(Offset\w+|EnvelopeSize|Magic|MsgWorldEnvelope|ScopeFloor|ReservedMustBeZero)$')}
    $write=($syntax | Where-Object {$_.Identifier.ValueText -ceq 'WriteInto' -and $_.Parent.Identifier.ValueText -ceq 'EnvelopeCodec'}).ToString()
    $cache = $syntax | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'EnvelopeCodec' -and
        ($_.Declaration.Variables.Identifier.ValueText -ccontains 'cachedWireSessionId' -or
            $_.Declaration.Variables.Identifier.ValueText -ccontains 'wireSessionIdBytes') }
    $envelope=Join-Path $out 'PoseEnvelope.cs'
    [IO.File]::WriteAllText($envelope,"using System; namespace EtgMultiplayer {static class WireProtocol {"+(($fields|ForEach-Object ToString) -join "`n")+"} static class EnvelopeCodec {"+(($cache|ForEach-Object ToString) -join "`n")+"$write}}")
}
$projection=Join-Path $out 'WeaponPackets.cs'
[IO.File]::WriteAllText($projection,"using System; using System.Collections.Generic; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"+($members -join "`n")+'} }')
$old=& git -C $SourceRoot show '1672a88f:src/EtgMultiplayerCompatWireMap.cs'; if($LASTEXITCODE){throw 'PR05 baseline unavailable'}
$oldMap=Join-Path $out 'Pr05Map.cs'; [IO.File]::WriteAllText($oldMap,(($old -join "`n").Replace('CompatPickupWireMap','Pr05Map')))
$sources=@('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerProjectileWire.cs') | ForEach-Object {Get-ProductPath $_}
$sources += Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
if (!$Pr05Baseline) {
    $policy=(Read-Syntax (Get-ProductPath 'EtgMultiplayerCompatShadowGuns.cs')).DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CompatPickupWireMap'}
    $policyFile=Join-Path $out 'ShadowPolicy.cs'; [IO.File]::WriteAllText($policyFile,'using System.Collections.Generic; namespace EtgMultiplayer {'+$policy.ToString()+'}')
    $sources+= $policyFile
}
$defines=if($Pr05Baseline){'/define:PR05'}elseif($pulse){$sources+=$envelope; $sources+=Join-Path $src 'PoseBufferSlot.cs'; '/define:PR06,SHADOW_PULSE'}else{'/define:PR06'}
$exe=Join-Path $out 'weapons.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /codepage:65001 /nowarn:0649,0169,0414 /target:exe $defines "/out:$exe" @sources $typesFile $oldMap $projection (Join-Path $PSScriptRoot 'CompatWeaponTests.cs'); if($LASTEXITCODE){throw 'Weapon fixture compile failed; not a negative control'}
& $exe; exit $LASTEXITCODE
