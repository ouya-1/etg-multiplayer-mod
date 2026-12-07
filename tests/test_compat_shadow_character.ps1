#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [switch]$NegativeControls, [string]$SourceRevision)
$ErrorActionPreference = 'Stop'
$src = Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Get-Source([string]$file) {
    if (!$SourceRevision) { return [IO.File]::ReadAllText((Join-Path $src $file)) }
    $lines = git -C $SourceRoot show "${SourceRevision}:src/$file"
    if ($LASTEXITCODE) { throw "Cannot read $SourceRevision $file" }
    $lines -join "`n"
}

function Get-Members([string]$file, [string[]]$names, [string]$parent = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-Source $file)).GetRoot()
    $type = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $parent })
    foreach ($name in $names) {
        $nodes = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
        if ($nodes.Count -ne 1) { throw "Expected one $parent.$name in $file" }
        $nodes[0].ToString()
    }
}

$members = @(
    Get-Members 'EtgMultiplayerShadowPlayer.cs' @(
        'ShadowPlayerGunsEnabled',
        'ShadowPlayerActorName',
        'shadowPlayerSet',
        'shadowRootTransforms',
        'shadowProjectiles',
        'shadowBeams',
        'shadowEffectFrames',
        'creatingShadowPlayer',
        'shadowActionDepth',
        'shadowEffectDepth',
        'ShadowPeerRig',
        'shadowPeers',
        'IsShadowPlayer',
        'ShadowPlayerSuppressesDamage',
        'ShadowPlayerStartPrefix',
        'ShadowPlayerOnDestroyPrefix',
        'CopyBaseStatsToShadow',
        'ShadowPlayerRecalculateStatsPrefix',
        'CreateShadowPeerRig',
        'SyncShadowBodyPosition',
        'TickShadowPlayer',
        'DestroyShadowPeer'
    )
    Get-Members 'EtgMultiplayerMod.cs' @('MakeGhost', 'MakeFallbackGhost', 'PrefabBodyAnimator', 'DriveGhostAnimation', 'ApplyRemoteCostume', 'GhostCostume', 'ghostCostumes', 'costumeSwaps', 'ghostShips', 'shipShaders', 'shipPalettes', 'loggedPlayerStructure', 'ghostPokeLogAt', 'ghostShipLogAt', 'ghostFrameNudgeAt', 'GhostFrameNudgeSeconds', 'ghostFrameNudges', 'ApplyRemoteOverrideColor', 'remoteOverrideColorApplied', 'remoteFlatColorApplied', 'RestoreRemoteGhostFormMaterial')
    Get-Members 'EtgMultiplayerPlayerPresentation.cs' @('GhostBody', 'ghostBodies', 'GhostBodyFor', 'FindBodySprite', 'FindBodyAnimator')
)
if ((Get-Source 'EtgMultiplayerMod.cs').Contains('int RemoteSpecialFlagsId =')) {
    $members += Get-Members 'EtgMultiplayerMod.cs' @('RemoteOverrideColorId','RemoteFlatColorId','RemoteSpecialFlagsId')
}

# Run the first sendable position sample as a whole, including defaults, native-body lookup,
# missing animation state, and frame sampling. Only transport scheduling and footers are outside it.
$send = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-Members 'EtgMultiplayerMod.cs' 'TickSend')).GetRoot()
$sample = @($send.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'TryGetLocalPlayerPosition(out pos)' })
if ($sample.Count -ne 1) { throw 'Expected one local position/animation sample in TickSend.' }
if ($sample[0].ToString().Contains('PilotPoseLibrary')) {
    $members += Get-Members 'EtgMultiplayerMod.cs' @('pilotPoseLibrary','PilotPoseLibrary')
}
if ($sample[0].ToString().Contains('localPoseSprite')) {
    $members += Get-Members 'EtgMultiplayerMod.cs' @('localPoseSprite','localPoseAnimator','localPoseClip','localPoseClips','localPosePilot','localPoseClipIndex')
}
$statements = $sample[0].Parent.Statements
$end = $statements.IndexOf($sample[0]); $begin = @($statements | Where-Object { $_.ToString() -ceq 'Vector3 pos = Vector3.zero;' })
if ($begin.Count -ne 1) { throw 'Expected sender position declaration.' }
$members += 'byte[] SampleFirstPose() {' + ($statements[$statements.IndexOf($begin[0])..$end] -join "`n") + ' return type == MsgPlayerState ? BuildPlayerStatePacket(1,pos,flags,clipIdx,frameIdx,sprX,1,1,50) : null; }'
$members += Get-Members 'EtgMultiplayerMod.cs' @('TryGetLocalPlayerPosition','LocalMetalSkinActive','MetalSkinShaderName','MsgHeartbeat')
$members += Get-Members 'EtgMultiplayerFloors.cs' 'FloorWindowState'
$members += Get-Members 'EtgMultiplayerMod.cs' @('FlagFlipX','FlagBodyHidden','FlagStealthed','FlagAltCostume','FlagMetalSkin','FlagPetting','BuildPlayerStatePacket','Magic','MsgPlayerState','MsgIdentity','PacketSize','MaxPeers','PlayerStatePacketSize')
if ($sample[0].ToString().Contains('FlagPilotPose')) { $members += Get-Members 'EtgMultiplayerMod.cs' 'FlagPilotPose' }
$members += Get-Members 'EtgMultiplayerWeapons.cs' @('WeaponFooterSize','WeaponSecondaryBlockSize')
$members += Get-Members 'EtgMultiplayerHollowPresentation.cs' 'DeathPresentationSize'
$members += Get-Members 'EtgMultiplayerSession.cs' @('MaxLobbyCharacterIdentity','PayloadHash','PosePayloadHash','EnsurePoseNamespace','ResetRemotePoseSpatialState','ApplyRemotePose','FeedPlayout')
$members += Get-Members 'EtgMultiplayerIdentity.cs' 'ReadParticipantId'
$members += Get-Members 'EtgMultiplayerIdentityAnnouncements.cs' @('IdentityAnnouncementSize','IdentityAnnouncementCursor','identityAnnouncements','retiredIdentityBindings','identityAnnouncementWire','identityAnnouncementSequence','identityRosterMask','identityRosterLease','EnsureIdentityAnnouncementNamespace','IsCompleteIdentityPacket','IdentityAnnouncementContextCurrent','IdentityAnnouncementNewer','IdentityAnnouncementCurrent','AcceptIdentityAnnouncement')
# Use the actual buffered and latest-sample selection from TickGhosts, not a guessed peer identity.
$tick = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-Members 'EtgMultiplayerMod.cs' 'TickGhosts')).GetRoot()
$selection = @($tick.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and ($_.Condition.ToString().StartsWith('cfgRemotePlayout.Value &&') -or $_.Condition.ToString() -ceq '!played') })
if ($selection.Count -ne 2) { throw 'Expected buffered and latest pose selection.' }
$members += 'void SelectPose(Peer p) { Vector3 target = Vector3.zero; float interval = 0.05f; bool played = false; ' + ($selection -join "`n") + ' }'

$compatFile = 'EtgMultiplayerCompatShadowCharacter.cs'
$hasCompatChar = if ($SourceRevision) { [bool](git -C $SourceRoot ls-tree $SourceRevision -- "src/$compatFile") } else { Test-Path -LiteralPath (Join-Path $src $compatFile) }
$compatCharSource = if ($hasCompatChar) { Get-Source $compatFile } else { '' }
$fixture = Join-Path $PSScriptRoot 'CompatShadowCharacterTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$projection = "using System; using System.Text; using System.Collections.Generic; using System.Reflection; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} }"

$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-shadow-char-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
"MODE=offline-csharp5 CLR; source=$src; revision=$(if ($SourceRevision) { $SourceRevision } else { 'worktree' }); output=$out"
$owner = (Get-Acl -LiteralPath $out).Owner
$slice = Join-Path $out 'Members.cs'
$policy = Join-Path $out 'CompatShadowCharacter.cs'
$exe = Join-Path $out 'Fixture.exe'
$deps = @(foreach ($unit in 'Protocol','ReliableStream','SampleHistory','Playout','RoomFootprintWire','ProjectileWire') {
    $file = "EtgMultiplayer$unit.cs"; $path = Join-Path $out $file
    [IO.File]::WriteAllText($path, (Get-Source $file)); $path
})

function Build-Fixture([string]$body, [string]$rules, [bool]$withCompat) {
    [IO.File]::WriteAllText($slice, $body)
    $argsList = @('/nologo', '/langversion:5', '/codepage:65001', '/nowarn:0649,0414', '/target:exe', "/out:$exe")
    if ($withCompat) {
        [IO.File]::WriteAllText($policy, $rules)
        $argsList += @('/define:HAS_COMPAT_SHADOW_CHAR', $policy)
    }
    $argsList += $deps + @($slice, $fixture, (Join-Path $PSScriptRoot 'CompatShadowCharacterVisualTests.cs'), (Join-Path $PSScriptRoot 'CompatShadowPoseTransitionTests.cs'))
    & $compiler @argsList
    if ($LASTEXITCODE) { throw 'Fixture compile failed; not a behavioral negative control.' }
}

try {
    Build-Fixture $projection $compatCharSource $hasCompatChar
    & $exe 'all'
    $runExit = $LASTEXITCODE
    if ($runExit -ne 0) {
        if (-not $hasCompatChar) {
            "BASELINE-EXPECTED-FAIL exit=$runExit"
        }
        exit $runExit
    }
    if ($NegativeControls) {
        if (-not $hasCompatChar) { throw 'NegativeControls requires candidate with EtgMultiplayerCompatShadowCharacter.cs' }
        $clipLookup = if ($sample[0].ToString().Contains('localPoseClipIndex')) {
            @('library.GetClipIdByName(localPoseClip.name)', 'Array.IndexOf(pa.Library.clips, localPoseClip)')
        } else { @('common.GetClipIdByName(pa.CurrentClip.name)', 'Array.IndexOf(pa.Library.clips, pa.CurrentClip)') }
        foreach ($control in @(
            @('if (!ShadowPlayerGunsEnabled || GhostWantsShip() || p == null || ghost == null)', 'if (!ShadowPlayerGunsEnabled || GhostWantsShip() || p == null || ghost == null || p.charIdentity > 10)', 'custom-unregistered-falls-back-to-vanilla-shell'),
            @('rig.charIdentity = p.charIdentity;', 'rig.charIdentity = (byte)PlayableCharacters.Pilot;', 'custom-unregistered-tick-no-thrash'),
            @('pc.enabled = false;', 'pc.enabled = true;', 'shadow-neutralization-fallback-custom'),
            @('custom && !shipForm && CompatApi.TryGetShadowCharacterPrefab', '!custom && !shipForm && CompatApi.TryGetShadowCharacterPrefab', 'custom-visible-registered-body-and-costumes'),
            @('costume.altLibrary = sourcePlayer.AlternateCostumeLibrary;', '/* incorrectly retained Pilot alt library */', 'custom-visible-registered-body-and-costumes'),
            @('IsShadowPlayer(health.gameActor)', 'IsShadowPlayer(health.aiActor)', 'shadow-neutralization-fallback-custom'),
            @($clipLookup[0], $clipLookup[1], 'custom-convict-idle-is-not-pilot-death'),
            @('named != null && common != anim.Library ? anim.GetClipByName(named.name) : named', 'p.presClip < clips.Length ? clips[p.presClip] : null', 'custom-distinct-registered-library-order'),
            @('p.presClipFlags = shown.flags;', 'p.presClipFlags = p.clipFlags;', 'order-identity-first-history'),
            @('player.clipFlags = data[6];', 'player.clipFlags = 0;', 'order-pose-first-latest'),
            @('anim.DefaultClipId = sourceAnim.DefaultClipId;', 'anim.DefaultClipId = 0;', 'missing-idle-authored-default-slot'),
            @('!localFallback && c.fps > 0f', 'c.fps > 0f', 'unmatched-custom-source-frame-free-idle'),
            @('(p.presClipFlags & FlagAltCostume) != 0 : p.remoteAltCostume', 'p.remoteAltCostume : p.remoteAltCostume', 'custom-distinct-registered-library-order'),
            @('flags |= FlagPilotPose;', 'if (pc.sprite != null && pc.sprite.GetComponent<tk2dSpriteAnimator>() != null && pc.sprite.GetComponent<tk2dSpriteAnimator>().CurrentClip != null) flags |= FlagPilotPose;', 'first-custom-pose-no-current-clip'),
            @('p.presClip != byte.MaxValue && common != null', 'common != null', 'common-clip-255-is-not-an-action')
        )) {
            $broken = $projection.Replace($control[0], $control[1])
            if ($broken -ceq $projection) { throw "Control no longer applies: $($control[0])" }
            Build-Fixture $broken $compatCharSource $true
            $observed = @(& $exe 'all')
            $code = $LASTEXITCODE
            $hit = @($observed | Where-Object { $_ -like ("FAIL " + $control[2] + "*") })
            if ($code -ne 1 -or $hit.Count -eq 0) {
                $observed | Out-String | Write-Output
                throw "Expected business failure '$($control[2])' (exit=$code)"
            }
            "CONTROL caught: $($hit[0])"
        }
    }
    exit 0
} finally {
    $dir = Get-Item -LiteralPath $out
    for ($p = $dir; $null -ne $p; $p = $p.Parent) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor; retaining run.' }
    }
    if ((Get-Acl -LiteralPath $out).Owner -cne $owner -or @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase) }).Count) {
        throw 'Output owner or running consumer changed; retaining run.'
    }
    foreach ($path in @($slice, $policy, $exe) + $deps) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    [IO.Directory]::Delete($out)
}
