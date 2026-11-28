#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [switch]$NegativeControls)
$ErrorActionPreference = 'Stop'
$src = Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

# Take complete product members, not hand-written copies of a guard or its callers.
function Get-Members([string]$file, [string[]]$names, [string]$parent = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $file))).GetRoot()
    $type = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $parent })
    foreach ($name in $names) {
        $nodes = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
        if ($nodes.Count -ne 1) { throw "Expected one $parent.$name in $file" }
        $nodes[0].ToString()
    }
}
$members = @(
    Get-Members 'EtgMultiplayerMod.cs' @('MaxPeers')
    Get-Members 'EtgMultiplayerIdentity.cs' @('LocalContentFingerprint','pickupWireMap','contentFingerprintReady','contentFingerprint','contentFingerprintDetail','contentFingerprintError')
    Get-Members 'EtgMultiplayerWeapons.cs' @('NoRemoteGun','ToWireGunId','FromWireGunId','ResolveWireGun','PhaseFire','PhaseThrownOut','RemoteSecondarySample','RemoteWeaponDescriptor')
    Get-Members 'EtgMultiplayerShadowPlayer.cs' @('ShadowPeerRig','ShadowPlayerGunsEnabled','shadowActionDepth','shadowPeers','ShadowInvCurrentGunField','ShadowInvSecondaryGunField','ShadowInvGunsField','ShadowInvStowedField','TickShadowPlayer','EquipShadowGun','ShadowProjectileOwnerSet')
    Get-Members 'EtgMultiplayerProjectiles.cs' @('NetworkProjectileReused','ProjectileMatches')
    Get-Members 'EtgMultiplayerPlayerShots.cs' @('CapturePlayerShotNative','PlayerShotSprite','DescribePlayerShot','DescribeGunShot','PlayerShotFrameMatches','TryGunShotModule','GunShotProjectileAt','ResolvePlayerShotPrefab','PlayerShotKey')
    Get-Members 'EtgMultiplayerPlayerMeshes.cs' @('PlayerTrailStarted','PlayerChainLightningLinkUpdated','PlayerTrailSource','DiscoverLocalPlayerMeshes','DiscoverLocalPlayerMeshesArmListReuse','CaptureLocalPlayerMesh','ResolveLocalBeamGunId','genericBeamEncodeScratch','MaxPlayerMeshVertices','ReadQuadPattern','ValidQuadPattern','PlayerMeshFrame','LocalPlayerMesh','BuildPlayerMeshPacket','WriteMeshShort','MsgPlayerMesh','PlayerMeshHeaderSize','PlayerMeshVertexSize')
    Get-Members 'EtgMultiplayerPerfSwitches.cs' @('DiscoverLocalPlayerMeshesListReuse')
)
$manifest = Get-Members 'EtgMultiplayerProjectileDescriptor.cs' @('Fingerprint','Mix','HelloSize') 'ContentManifest'
$policy = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerCompatShadowGuns.cs'))
$whole = @('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatDiscovery.cs','EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerCompatShotShellWire.cs','EtgMultiplayerCompatBeamRelay.cs') | ForEach-Object { Join-Path $src $_ }
$whole += Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
$fixture = Join-Path $PSScriptRoot 'CompatShadowGunTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$projection = "using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public static class ContentManifest {`n$($manifest -join "`n")`n} public partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} }"
# Stub stock occupancy comes from the native database survey, not the map's own mask.
$survey = Get-Content -Raw -LiteralPath (Join-Path $SourceRoot 'docs/current/gun-sync-discovery-20261017/resource-verification.json') | ConvertFrom-Json
$slots = ($survey.database.entries | Sort-Object index | ForEach-Object { if (!$_.class -or $_.class -eq 'null') {'-'} elseif ($_.class -eq 'Gun') {'G'} else {'I'} }) -join ''
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-shadow-guns-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
"MODE=offline-csharp5 CLR; source=$src; output=$out"
$owner = (Get-Acl -LiteralPath $out).Owner
$slice = Join-Path $out 'Members.cs'; $shadow = Join-Path $out 'Policy.cs'; $exe = Join-Path $out 'Fixture.exe'
function Build-Fixture([string]$body, [string]$rules) {
    [IO.File]::WriteAllText($slice,$body); [IO.File]::WriteAllText($shadow,$rules)
    & $compiler /nologo /langversion:5 /codepage:65001 /nowarn:0649 /target:exe "/out:$exe" @whole $slice $shadow $fixture
    if ($LASTEXITCODE) { throw 'Fixture compile failed; not a behavioral negative control.' }
}
try {
    Build-Fixture $projection $policy
    foreach ($case in 'stock','warm','replaced','mixed','compat','equip','routes','modules','reuse') {
        & $exe $case $slots
        if ($LASTEXITCODE) { throw "Shadow-gun fixture failed: $case" }
    }
    if ($NegativeControls) {
        foreach ($control in @(
            @('Members','equip','pickupWireMap.ShadowGun(gunId)','PickupObjectDatabase.GetById(gunId) as Gun','equip-uses-frozen-prefab'),
            @('Members','routes','if (ShadowDrawsPlayerShot(GameManager.Instance.PrimaryPlayer, projectile)) return;', 'if (ShadowPlayerGunsEnabled && GameManager.Instance.PrimaryPlayer.CurrentGun != null) return;', 'unknown-secondary/0x77'),
            @('Policy','modules','module.IsDuctTapeModule || module.isExternalAddedModule ? -1 : gun.PickupObjectId','gun.PickupObjectId','duct-tape-beam/0x79-scan-0')
        )) {
            $original = if ($control[0] -eq 'Policy') { $policy } else { $projection }
            $broken = $original.Replace($control[2],$control[3]); if ($broken -ceq $original) { throw "Control no longer applies: $($control[1])" }
            if ($control[0] -eq 'Policy') { Build-Fixture $projection $broken } else { Build-Fixture $broken $policy }
            $observed = @(& $exe $control[1] $slots); $code = $LASTEXITCODE; $observed
            if ($code -ne 1 -or $observed -cnotcontains ("FAIL " + $control[4])) { throw "Expected business failure '$($control[4])' (exit=$code)" }
            "CONTROL caught: $($control[4])"
        }
    }
} finally {
    $dir = Get-Item -LiteralPath $out
    for ($p = $dir; $null -ne $p; $p = $p.Parent) { if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor; retaining run.' } }
    if ((Get-Acl -LiteralPath $out).Owner -cne $owner -or @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($out+'\',[StringComparison]::OrdinalIgnoreCase) }).Count) { throw 'Output owner or running consumer changed; retaining run.' }
    foreach ($path in $slice,$shadow,$exe) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path } }
    [IO.Directory]::Delete($out) # Never recursively delete unknown files.
}
