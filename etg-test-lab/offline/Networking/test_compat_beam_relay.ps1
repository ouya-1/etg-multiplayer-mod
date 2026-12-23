#requires -Version 7.0
param(
    [string]$SourceRoot = (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))),
    [string]$BaselineCommit = '',
    [switch]$R2Stress
)
$ErrorActionPreference = 'Stop'
$rootPath = (Resolve-Path -LiteralPath $SourceRoot).Path
$src = Join-Path $rootPath 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$isBaseline = -not [string]::IsNullOrEmpty($BaselineCommit)
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
if (!$isBaseline) { $sources = Get-EtgmSourceFile $src | Group-Object Name -AsHashTable -AsString }
$out = Join-Path $env:TEMP ('etgm-beam-relay-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
$env:TEMP = $env:TMP = $out
try {

function Get-SourceText([string]$file) {
    if (-not $isBaseline) {
        if ($file -cmatch '^EtgMultiplayer(Weapons|Projectiles)\.cs$') {
            return & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain $Matches[1]
        }
        return [IO.File]::ReadAllText($sources[$file][0].FullName)
    }
    $lines = & git -C $rootPath show ($BaselineCommit + ':src/' + $file)
    if ($LASTEXITCODE -ne 0) { throw "Baseline source missing: $BaselineCommit:src/$file" }
    return ($lines -join "`n")
}

function Get-Members([string]$file, [string[]]$names, [string]$parent = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-SourceText $file)).GetRoot()
    $type = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $parent })
    $seen = New-Object 'System.Collections.Generic.HashSet[object]'
    foreach ($name in $names) {
        $nodes = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
        if ($nodes.Count -ne 1) { throw "Expected one $parent.$name in $file (found $($nodes.Count))" }
        if ($seen.Add($nodes[0])) { $nodes[0].ToString() }
    }
}

$meshMembers = @(
    'MsgPlayerMesh','MsgPlayerMeshEnds','PlayerMeshHeaderSize','PlayerMeshVertexSize',
    'PlayerMeshChunkVertices','MaxPlayerMeshVertices','PlayerMeshVertexBytes','MaxPendingPlayerMeshBytes',
    'pendingPlayerMeshBytes','supersededPlayerMeshes','rejectedMeshSequences','supersededPlayerMeshBytes',
    'PendingMeshReassemblySeconds','supersededMeshCompletions','supersededMeshEvictions',
    'meshConflictRejects','meshStaleCompletions','localPlayerMeshes','localPlayerTrails',
    'pendingPlayerMeshes','teammateMeshes','endedPlayerMeshes','pendingPlayerMeshEnds',
    'unresolvedPlayerMeshes','scratchTrailSnapshot','scratchMeshSnapshot','scratchMeshEndSnapshot',
    'scratchMeshEndIds','scratchPendingMeshSnapshot','scratchSupersededMeshSnapshot',
    'scratchTeammateMeshSnapshot','meshQueuedSendBytes','meshTier0Cursor','meshTier1Cursor','nextPlayerMeshId','playerMeshSequence',
    'playerMeshTimer','playerMeshFramesReceived','playerMeshBytesSent',
    'PlayerMeshFrame','LocalPlayerMesh','RemotePlayerMesh','PlayerTrailSource',
    'MeshFloatBits','WriteMeshShort','WriteMeshUInt32','WriteMeshSingle','IsCompletePlayerMesh','ResolvePlayerMeshSprite','ValidQuadPattern','ReadQuadPattern',
    'DiscoverLocalPlayerMeshes','CaptureLocalPlayerMesh',
    'BuildPlayerMeshPacket','SamePlayerMeshAsset','SameMeshPayload','SameMeshFragment',
    'ReleaseMeshSlot','HandlePlayerMesh','ApplyPlayerMeshVisual','ForgetLocalPlayerMesh',
    'HandlePlayerMeshEnds','RetirePlayerMeshes','DestroyPlayerMesh','DestroyPlayerMeshVisual',
    'ClearPlayerMeshState'
)
$playerMeshes = Get-SourceText 'EtgMultiplayerPlayerMeshes.cs'
$usePacketSlice = $playerMeshes.Contains('IsCompletePlayerMeshSlice(')
if ($playerMeshes.Contains('playerMeshSpriteScratch')) { $meshMembers += 'playerMeshSpriteScratch' }
else { $meshMembers += @('perfArmsSpriteScratch','DiscoverLocalPlayerMeshesArmListReuse') }
if ($playerMeshes.Contains('playerMeshIndices')) { $meshMembers += 'playerMeshIndices' }
if ($usePacketSlice) { $meshMembers += 'IsCompletePlayerMeshSlice' }
if (-not $isBaseline) {
    $meshMembers += @(
        'genericBeamEncodeScratch','straightQuad','genericBeamReceiver','ResolveLocalBeamGunId','ResolveLocalBeamGunIdTracked',
        'StraightReflection','StraightCharge','IsEligibleStraightBeamModel',
        'MaxLiveBeamChildren','liveBeamSprites','recycledBeamMeshes','ReconcileBeamSprites',
        'GenericBeamVisualHandle','UnityGenericBeamRenderSink','EnsureGenericBeamReceiver',
        'HandleGenericBeamMesh','TrackedLocalBeam','PlayerMeshHeaderLite','DirtyMeshToken',
        'BeamMaterialKey','GenericBeamAtlasEntry',
        'PersistentBeamMeshStaleSeconds','TransientNonBeamMeshStaleSeconds','MeshExpirySweepIntervalSeconds',
        'LocalBeamDiffCheckIntervalSeconds','MeshSendHardBudgetMs','MeshReceiveDirtyHardBudgetMs',
        'MaxPooledPacketBuffersPerSize','MaxPooledMeshFrames','MaxPooledRemoteVisuals',
        'propEmissivePower','propBlackBullet','propEmissiveColorPower','propOverrideColor','propTintColor','propMainTex',
        'meshShaderPropsInitialized','cachedCutoutBeamShader','cachedEmissiveBeamShader','cachedDefaultSpriteBeamShader',
        'cachedWhite4x4Texture','cachedWhiteDefaultMaterial',
        'uploadMeshVerts','uploadMeshUvs','uploadMeshColors','uploadMeshNormals','uploadMeshIndices',
        'sharedPatternIndicesCache','sharedBackNormals',
        'localBeamRegistry','localBeamPruneScratch','meshPacketBufferPool','playerMeshFramePool',
        'meshVec3PoolSmall','meshVec3PoolMed','meshVec3PoolLarge',
        'meshVec2PoolSmall','meshVec2PoolMed','meshVec2PoolLarge',
        'meshColPoolSmall','meshColPoolMed','meshColPoolLarge',
        'sharedBeamMaterialPool','remoteBeamVisualPool','dirtyRemoteMeshQueue',
        'dirtyStandardMeshKeys','dirtyGenericMeshKeys','genericBeamAtlasCache',
        'globalBeamAtlasPrefabs','globalBeamAtlasIndexBuilt',
        'cachedChainLightningVfxSprite','cachedChainLightningVfxScanned',
        'cachedElectricDispersalPrefab','cachedElectricDispersalScanned',
        'remoteDispersalEmitter','localBeamDiffCheckAt','meshExpiryTimer','remoteMeshGenerationCounter',
        'EnsureMeshShaderProps','GetCachedCutoutBeamShader','GetCachedEmissiveBeamShader',
        'GetCachedDefaultSpriteShader','GetCachedWhiteDefaultMaterial','GetOrCreateSharedBeamMaterial',
        'GetSharedPatternIndices','UploadMeshZeroGc','RentPacketBuffer','ReturnPacketBuffer','ReturnSendQueueBuffers',
        'RentFrameVertexArrays','ReturnFrameVertexArrays','RentPlayerMeshFrame','ReturnPlayerMeshFrame',
        'DiscoverLocalPlayerMeshesFromRegistry','CaptureLocalPlayerMeshInternal',
        'startingTrails','TrailScopeCurrent','TrailBorrowCurrent','ProvenTrailBeamChild','SameTrailBinding','CaptureRegisteredPlayerTrail',
        'SamePlayerMeshAssetHeader','SameMeshPayloadHeader',
        'SpriteDefMatchesFrameUv','TryExtractAtlasFromProjectile','EnsureGlobalBeamAtlasIndex',
        'CollectBeamPrefabsFromModule','BeamAtlasMissMatches','ResolveGenericBeamAtlas','ResolveGenericBeamProjectileForDispersal',
        'OnGenericBeamDirty','RentRemotePlayerMesh','RecycleOrDestroyPlayerMeshVisual',
        'ModifyProjChainLinkVfxField','LocalBasicBeamSpriteField','LocalRaidenBeamSpriteField','LocalReverseBeamSpriteField',
        'ResolveDefaultChainLightningVfxSprite','GunContainsSpriteCollection',
        'RegisterLocalBeamImmediate','ResolveBeamMainSprite',
        'PlayerMeshFlagPrimaryBeam','PrimaryBeamType'
    )
}

$members = @(
    if ($isBaseline) { Get-Members 'EtgMultiplayerIdentity.cs' @('pickupWireMap') }
    else { Get-Members 'EtgMultiplayerSessionAuthorityAccess.cs' @('pickupWireMap') }
    if (-not $isBaseline) {
        # The R2 extension emits these same live declarations; compile each only once.
        if (!$R2Stress) {
            Get-Members 'EtgMultiplayerShadowPlayer.cs' @('PrimaryInbox','PendingPrimary','primaryInbox')
            Get-Members 'EtgMultiplayerShadowPlayer.cs' @('transformedGunTargetIds','EffectiveGunPickupId')
            Get-Members 'EtgMultiplayerPlayerShots.cs' @('CloneShotSource820')
        }
        Get-Members 'EtgMultiplayerPlayerShots.cs' @('PlayerShot','LinearShotModel','localPlayerShots','PlayerShotTerminalReplay','playerShotBodyRenderers','PlayerShotHasIndexedMesh','PlayerShotRendererHasGeometry','ReadLocalPlayerShot','SameBoundTrailArt','BindRegisteredTrailArt')
        Get-Members 'EtgMultiplayerPlayerShotProduction.cs' @('PlayerShotLocalCapacity') 'PlayerShotProductionFlow'
        Get-Members 'EtgMultiplayerPlayerMeshes.cs' @('PlayerMeshIdCursorCore','playerMeshIdCursor')
        Get-Members 'EtgMultiplayerWeapons.cs' @('ShadowShotHand')
        Get-Members 'EtgMultiplayerCoopPastDuel.cs' @('coopPastDuelActive')
        Get-Members 'EtgMultiplayerWeapons.cs' @('FlagFireCaptured','FlagFinalPool','FlagCriticalPool','WeaponDescriptorKindGun')
    }
    if ($isBaseline) {
        Get-Members 'EtgMultiplayerWeapons.cs' @('NoRemoteGun','ToWireGunId','FromWireGunId','ResolveWireGun','PhaseFire','PhaseCharge','PhaseSlash','PhaseThrownOut','RemoteSecondarySample','RemoteWeaponDescriptor')
    } else {
        Get-Members 'EtgMultiplayerWeapons.cs' @('NoRemoteGun','PhaseIdle','PhaseFire','PhaseCharge','PhaseSlash','PhaseThrownOut','ShadowShotBit')
        Get-Members 'EtgMultiplayerPlayerMeshes.cs' @('ToWireGunId','FromWireGunId','ResolveWireGun','RemoteSecondarySample','RemoteWeaponDescriptor','ShadowShotPulse')
    }
    Get-Members 'EtgMultiplayerShadowPlayer.cs' @(
        'ShadowPlayerGunsEnabled','shadowPlayerSet','shadowProjectiles','shadowBeams',
        'shadowBeamSourceGunIds','BasicBeamReflectedBeamField','GunClearBeamsMethod','shadowDestroyBeamScratch','shadowDestroyBeamVisited',
        'shadowProjectilesCreated','shadowBeamsCreated','shadowEffectFrames','shadowActionDepth',
        'shadowEffectDepth','ShadowPeerRig','shadowPeers',
        'IsShadowPlayer','IsShadowProjectile','IsShadowBeam',
        'ForceDestroyShadowBeamRecursive','ForceDestroyShadowGunBeams',
        'ShadowBeamEffectEnter','ShadowBeamEffectExit','TickShadowPlayer','EquipShadowGun',
        'primaryBeamMeshes','HiddenShadowPrimaryBeam','hiddenShadowPrimaryBeams','shadowDeadBeamsScratch',
        'PrimaryBeamKey','UpdatePrimaryBeamMesh','ReleasePrimaryBeamMesh',
        'SyncShadowPrimaryBeams','SyncShadowGunPrimaryBeams',
        'RestoreShadowPrimaryBeam','RestoreShadowGunPrimaryBeams'
    )
    Get-Members 'EtgMultiplayerProjectiles.cs' @('ProjectileMatches')
    Get-Members 'EtgMultiplayerPlayerShots.cs' @('ShotTemplateKey','UnresolvedShotNegativeCacheTtlSeconds','MaxPlayerShotTemplatesEntries','MaxUnresolvedShotNegativeCacheEntries','unresolvedPlayerShotKeys','PlayerShotSprite','DescribePlayerShot','DescribeGunShot','PlayerShotFrameMatches','TryGunShotModule','GunShotProjectileAt','ResolvePlayerShotPrefab','PlayerShotKey')
    Get-Members 'EtgMultiplayerPlayerMeshes.cs' $meshMembers
)

if ($R2Stress) {
    if ($isBaseline) { throw 'The stress suite requires current sources' }
    $members += Get-Members 'EtgMultiplayerWorld.cs' @('enemyReplicaRecovery')
    $scopeMethods = (Get-Members 'EtgMultiplayerProtocol.cs' @('WorldEnvelopeScope','IsRunScopedType') 'WireProtocol') -join [Environment]::NewLine
    $members += (& (Join-Path $PSScriptRoot '../Gameplay/test_r2_beams_mh_sync_stress.ps1') -EmitMembers) | ForEach-Object { $_.Replace('private enum PeerHandle { Source, Recipient }','internal enum PeerHandle { Source, Recipient }').Replace('private static class WireProtocol {', 'private static class WireProtocol {' + [Environment]::NewLine + $scopeMethods) }
}

$wholeNames = @('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatDiscovery.cs','EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerCompatShadowGuns.cs')
if ($R2Stress) { $wholeNames += 'EtgMultiplayerEnemyReplicaRecoveryCore.cs' }
if ($usePacketSlice) { $wholeNames += 'EtgMultiplayerPacketSlice.cs' }
if (-not $isBaseline) {
    $wholeNames += @('EtgMultiplayerCompatBeamRelay.cs','EtgMultiplayerCompatShotShellWire.cs')
}

$wholeFiles = @()
foreach ($w in $wholeNames) {
    $dst = Join-Path $out $w
    [IO.File]::WriteAllText($dst, (Get-SourceText $w))
    $wholeFiles += $dst
}

$projection = "using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; using HarmonyLib;`nnamespace EtgMultiplayer {`npublic partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n}`n}"
$slice = Join-Path $out 'Members.cs'
[IO.File]::WriteAllText($slice, $projection)

$fixture = Join-Path $PSScriptRoot 'CompatBeamRelayTests.cs'
if (!$isBaseline) {
    # TrailController and its attached sprite expose the same Unity GameObject.
    $candidateFixture = Join-Path $out 'CandidateBeamFixture.cs'
    $testTypes = [IO.File]::ReadAllText($fixture)
    $field = 'public SpeculativeRigidbody specRigidbody;'
    if ([regex]::Matches($testTypes,[regex]::Escape($field)).Count -ne 1) { throw 'Expected one TrailController body field' }
    # Extend only the candidate's engine/port boundary; the historical fixture is unchanged.
    function Add-CandidateMember([string]$anchor,[string]$extra) {
        if ([regex]::Matches($script:testTypes,[regex]::Escape($anchor)).Count -ne 1) { throw "Ambiguous candidate boundary: $anchor" }
        $script:testTypes = $script:testTypes.Replace($anchor, $extra + [Environment]::NewLine + $anchor)
    }
    Add-CandidateMember 'public class Transform' 'public enum MeshTopology { Triangles, Lines } public class LineRenderer : Renderer { public int positionCount; } public class SkinnedMeshRenderer : Renderer { public Mesh sharedMesh; } public enum ParticleSystemRenderMode { None, Billboard } public class ParticleSystemRenderer : Renderer { public ParticleSystemRenderMode renderMode; } public class ParticleSystem : Component { public int particleCount; public struct Trails { public bool enabled; } public Trails trails; }'
    Add-CandidateMember 'public int subMeshCount = 1;' 'public MeshTopology topology = MeshTopology.Triangles; public MeshTopology GetTopology(int i) { if (i!=0) throw new ArgumentOutOfRangeException(); return topology; } public uint GetIndexCount(int i) { if(i!=0)throw new ArgumentOutOfRangeException();return (uint)triangles.Length; }'
    $testTypes=$testTypes.Replace('public class TrailRenderer : Renderer','public partial class TrailRenderer : Renderer'); Add-CandidateMember 'public class MeshRenderer : Renderer' 'public partial class TrailRenderer {public int positionCount;}'
    Add-CandidateMember 'public string sortingLayerName' 'public T GetComponent<T>() where T:class { return gameObject==null ? null : gameObject.GetComponent<T>(); }'
    Add-CandidateMember 'public Vector3 localPosition, position;' 'public Vector3 eulerAngles, lossyScale = new Vector3(1,1,1);'
    Add-CandidateMember 'public Vector2(float x, float y)' 'public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);} public static Vector2 operator *(Vector2 v,float f){return new Vector2(v.x*f,v.y*f);}'
    Add-CandidateMember 'public static int FloorToInt' 'public static int Clamp(int v,int min,int max){return Math.Min(max,Math.Max(min,v));}'
    Add-CandidateMember 'public static int frameCount = 1;' 'public static float timeScale=1f;'
    Add-CandidateMember 'public class tk2dSpriteDefinition' 'public class tk2dSprite:tk2dBaseSprite {} public static class BraveTime {public static float DeltaTime=.016f;}'
    Add-CandidateMember 'public bool FlipX;' 'public bool FlipY,IsPerpendicular; public float HeightOffGround; public Transform transform {get{return gameObject.transform;}} public Vector2 scale=new Vector2(1,1); public TrailController trail;'
    $testTypes=$testTypes.Replace('return filter as T;', 'return filter as T ?? trail as T;')
    Add-CandidateMember 'public Action<SpeculativeRigidbody, Vector2, IntVector2> OnPostRigidbodyMovement;' 'public Vector2 Velocity;'
    Add-CandidateMember 'public Projectile()' 'public bool HasDefaultTint; public Color DefaultTintColor; public SpeculativeRigidbody specRigidbody = null;'
    Add-CandidateMember 'public ushort template, spriteId;' 'public Projectile projectile; public byte flags; public Vector2 scale,velocity; public float angle;'
    Add-CandidateMember 'private sealed class NetworkProjectile' @'
private class ProjectileMotionHistory {} private struct SourceSampleClock {} private class ReplaySpriteMesh {} private class PlayerShotAfterImage {}
private sealed class BeamScope {public object Lifetime=new object();public Guid Session=Guid.NewGuid();public uint Epoch=1,binding=1;public int Slot,Floor=1;public bool Client,Blocked;public uint LocalBinding(){return binding;}}
private readonly BeamScope ShotLeasePort=new BeamScope();
private bool LocalVitalsReady(){return GameManager.Instance!=null && GameManager.Instance.PrimaryPlayer!=null;}
'@
    [IO.File]::WriteAllText($candidateFixture, $testTypes.Replace($field,
        'public GameObject gameObject { get { return sprite.gameObject; } } ' + $field))
    $fixture = $candidateFixture
}
$consumableTypes = Join-Path $PSScriptRoot '../../support/CompatConsumableTypes.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'BeamRelayFixture.exe'
$define = if ($isBaseline) { '/define:PR14_BASELINE' } else { '/define:PR14_CANDIDATE' }

if ($R2Stress) { $define += ',R2_STRESS' }
$survey = Get-Content -Raw -LiteralPath (Join-Path $rootPath 'docs/current/gun-sync-discovery-20261017/resource-verification.json') | ConvertFrom-Json
$slots = ($survey.database.entries | Sort-Object index | ForEach-Object { if (!$_.class -or $_.class -eq 'null') {'-'} elseif ($_.class -eq 'Gun') {'G'} else {'I'} }) -join ''

$modeLabel = if ($isBaseline) { "baseline=$BaselineCommit" } else { "candidate=$src" }
"MODE=offline-csharp5 CLR; $modeLabel; output=$out"

    & $compiler /nologo /utf8output /langversion:5 /codepage:65001 /nowarn:0649,0169,0414 /target:exe $define "/out:$exe" @wholeFiles $slice $consumableTypes $fixture
    if ($LASTEXITCODE -ne 0) { throw "Beam relay fixture compile failed (exit=$LASTEXITCODE)" }
    & $exe $slots
    $code = $LASTEXITCODE
    exit $code
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    $dir = Get-Item -LiteralPath $out
    for ($p = $dir; $null -ne $p; $p = $p.Parent) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor; retaining run.' }
    }
    if ((Get-Acl -LiteralPath $out).Owner -cne $owner) { throw 'Output owner changed; retaining run.' }
    foreach ($f in @($wholeFiles) + @($slice, $exe) + @($candidateFixture)) {
        if ($f -and (Test-Path -LiteralPath $f)) {
            $file = Get-Item -LiteralPath $f
            if ($file.DirectoryName -ne $out -or $file.LinkType -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unexpected output path; retaining run.'
            }
            # Probe only the files from our synchronous run, never enumerate unrelated processes.
            $handle = [IO.File]::Open($f, 'Open', 'Read', 'None')
            $handle.Dispose()
            [IO.File]::Delete($f)
        }
    }
    [IO.Directory]::Delete($out)
}
