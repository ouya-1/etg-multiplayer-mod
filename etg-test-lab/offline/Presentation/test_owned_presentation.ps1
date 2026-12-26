#requires -Version 7.0
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../../../src'), [ValidatePattern('^[A-Za-z0-9-]+$')][string]$Label = 'candidate')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$src = (Resolve-Path -LiteralPath $SourceDirectory).Path
$net = Join-Path $src 'Networking'
$revisionInputs = Join-Path $PSScriptRoot '../../contracts/revision-inputs'
$protocol = Join-Path $net 'EtgMultiplayerProtocol.cs'
$revision = [regex]::Matches([IO.File]::ReadAllText($protocol), '(?m)^\s*public const byte Revision = (\d+);')
if ($revision.Count -ne 1) { throw 'Expected one protocol revision' }
$protocolRevision = [int]$revision[0].Groups[1].Value
$previousRevision = $protocolRevision - 1
if ($previousRevision -lt 1) { throw 'No previous protocol revision' }
"Owned presentation: $Label revision=$protocolRevision"

$fixtureText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'OwnedPresentationTests.cs'))
$pinPattern = 'private const byte ProtocolRevision = \d+;'
if ([regex]::Matches($fixtureText, $pinPattern).Count -ne 1) { throw 'Expected one owned fixture protocol pin' }
$fixtureText = [regex]::Replace($fixtureText, $pinPattern, "private const byte ProtocolRevision = $protocolRevision;")
$r13Text = [IO.File]::ReadAllText((Join-Path $revisionInputs 'R13ContractTests.cs'))
$r13AnchorToken = [regex]::Matches($r13Text, '/\*REVISION\*/\d+')
if ($r13AnchorToken.Count -ne 1) { throw 'Expected one R13 revision anchor' }
$anchorToken = $r13AnchorToken[0].Value
$r13Text = $r13Text.Replace($anchorToken, [string]$protocolRevision)
$r13Legal132Label = 'PASS join: the current protocol (' + $protocolRevision + ') and matching metadata open the transport'
$r13Reject131Label = 'PASS join: a ' + $previousRevision + ' peer is refused by a ' + $protocolRevision + ' session and releases the half-built state'

$index = New-TestInputIndex -SourceFiles @(
    Join-Path $src 'Gameplay/Combat/EtgMultiplayerCompanions.cs'
    Join-Path $src 'Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
    Join-Path $src 'Runtime/EtgMultiplayerMod.cs'
    Join-Path $src 'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBabyDragun.cs'
    Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostExploration.cs'
    Join-Path $src 'World/EtgMultiplayerWorld.cs'
    Join-Path $src 'Presentation/EtgMultiplayerPlayerPresentation.cs'
    Join-Path $src 'Presentation/EtgMultiplayerModReplicaPlayback.cs'
    Join-Path $src 'Presentation/EtgMultiplayerMeduziBodyAnimation.cs'
    Join-Path $net 'EtgMultiplayerCompatWireMap.cs'
)
$types = foreach ($tree in $index.Compilation.SyntaxTrees) { $tree.GetRoot().Members.Members }
$types += (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.PlayerPresentationPort').Node
function Select-OwnedMembers([string]$type, [string]$names) {
    $selected = @($types | Where-Object { $_.Identifier.ValueText -ceq $type })
    $wanted = $names.Trim() -split '\s+'
    $missing = [Collections.Generic.HashSet[string]]::new([string[]]$wanted)
    foreach ($member in $selected.Members) {
        $identifiers = if ($member.Declaration) { $member.Declaration.Variables.Identifier.ValueText } else { $member.Identifier.ValueText }
        $matched = $false
        foreach ($name in $identifiers) {
            if ($name -cin $wanted) { $matched = $true; [void]$missing.Remove($name) }
        }
        if ($matched) { $member.ToString() }
    }
    if ($missing.Count) { throw "Missing $type members: $($missing -join ', ')" }
}
$product = @(
    'using System; using System.Collections.Generic; using System.Text; using UnityEngine; namespace EtgMultiplayer {'
    'internal static class ReplicaPlaybackFlow {'
    Select-OwnedMembers ReplicaPlaybackFlow 'IsReplicaLoopSectionStartValid'
    '} internal sealed partial class PlayerPresentationRuntime {'
    Select-OwnedMembers PlayerPresentationRuntime 'ReleasePresentation hideSince lastFlashDamage remotePresentations metalSkinOriginalShader metalSkinLast ghostBodies'
    '} internal sealed partial class CompatPickupWireMap {'
    Select-OwnedMembers CompatPickupWireMap 'fromWire toWire localGuns FromWirePickupId ToWirePickupId'
    '} public partial class EtgMultiplayerPlugin {'
    'internal struct PlayerPresentationPort {'
    Select-OwnedMembers PlayerPresentationPort 'owner PlayerPresentationPort ReleasePlayerCosmicBody RestoreGhostFormMaterial ReleaseScarfMesh ReleaseRemoteOutline MetalShaderName'
    '}'
    Select-OwnedMembers EtgMultiplayerPlugin @'
        playerPresentationRuntime PresentationHost ReleasePresentation MetalSkinShaderName enemyReplicaAdmission
        LocalCompanion CompanionProxy MsgCompanionState MsgCompanionEnds CompanionKindActor CompanionKindOrbital
        CompanionKindOrbitalUpgrade CompanionKindHover CompanionIdentityCapacity CompanionPhaseBlend CompanionOrbitQuantum
        CompanionDefinitionResendSeconds CompanionIdentityGraceSeconds CompanionProxyGraceSeconds KnifeShieldPickup IsKnifeProxy
        HandleCompanionState HandleCompanionEnds RelayCompanionPacket ApplyCompanionRecord TryResolveCompanionPrefab ReadAscii
        CompanionFrameDrift AdvanceCompanionFrame DriveCompanionProxy BuildCompanionProxy TickCompanionProxies
        MarkLocalCompanion PrepareCompanionDefinition RefreshLocalCompanions RetireLocalCompanionAt SendCompanionState SendCompanionEnds
        TryResolveSourceLessOrbitalOwner TryResolveProcessorOwner CompanionProcessorPrefab CompanionProcessorSlotPrefab CompanionOrbitalTemplate
        companionLiveProcessors companionTemplateProcessors companionProcessorVariants CompanionProcessorVariant
        companionOrbitalProcessorField companionSourceLessOwned companionVariantRejected companionVariantLogged LogCompanionVariantRejected
        companionHoverProxyAwaitingAnchor TryParseCompanionVariant CompanionItemPrefab CompanionDecideVariant CompanionLegacyTemplatePrefab
        CompanionProcessorSlotsMatch companionExtendedVariantWireEnabled CompanionVariantWireRevision CompanionVariantItem
        CompanionVariantProcessorPrefix CompanionCursor companionCursors TryAcceptCompanionPacket IsCompanionOrbital AllocateCompanionKey
        CompanionOrbitalKind companionOrbitalInstanceField companionOrbitalUpgradeField CompanionCursorCurrent
        CompanionsState companionsState CompanionStationaryIntervalSeconds companionLastSentAt companionSnapshotCount companionSnapshotOwner
        companionSnapshotFloor companionSnapshotBinding companionSnapshot CreateCompanionSnapshot CanSkipCompanionState RememberCompanionState
        companionLocalLive companionLocalPool companionPublishable companionRemovedKeys nextCompanionKey companionSequence companionTick
        companionNextDefinitionAt companionStateTimer companionEmptyFollowup companionLastEvent companionStateRejected companionVariantUnpublishable
        companionProxies companionPrefabs companionPrefabMissing companionProxiesLive companionScratchSlots companionScratchKeys
        CompanionOwnerSlot CompanionKindName CompanionIdentity
        BabyDragunCapture BabyDragunReceipt BabyDragunLife babyDragunLives BabyDragunState babyDragunState
        BabyDragunScopeCurrent IsConvertedBabyDragun IsWorldSessionEnvelopeReady
        IsReplicaLoopSectionStartValid SetCompanionRendererVisibility SetCompanionProxyVisible DestroyCompanionProxy ApplyCompanionFrame
'@
    '} }'
) -join "`n"

$root = Get-TestInputPlainItem ([IO.Path]::GetTempPath())
$work = New-Item -ItemType Directory -Path (Join-Path $root.FullName ('owned-' + [guid]::NewGuid().ToString('N')))
$owner = (Get-Acl -LiteralPath $work.FullName).Owner
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$options = '/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/nowarn:0649,0169,0414','/r:System.dll','/r:System.Core.dll'
$ownedSource = Join-Path $work.FullName 'OwnedPresentationTests.cs'
$projection = Join-Path $work.FullName 'Product.cs'
$ownedExe = Join-Path $work.FullName 'OwnedPresentationTests.exe'
$r13Source = Join-Path $work.FullName 'R13ContractTests.cs'
$r13Exe = Join-Path $work.FullName 'R13Contracts.exe'
$r13Log = Join-Path $work.FullName 'r13-contract.log'
try {
    [IO.File]::WriteAllText($ownedSource, $fixtureText)
    [IO.File]::WriteAllText($projection, $product)
    [IO.File]::WriteAllText($r13Source, $r13Text)
    $r13Files = @(
        $r13Source
        Join-Path $revisionInputs 'R13ContractMain.cs'
        Join-Path $net 'EtgMultiplayerTransport.cs'
        Join-Path $net 'EtgMultiplayerSteamLobby.cs'
        Join-Path $net 'EtgMultiplayerReliableStream.cs'
        $protocol
    )
    & $compiler @options "/out:$r13Exe" @r13Files
    if ($LASTEXITCODE) { throw "R13 compile exit $LASTEXITCODE" }
    $output = @(& $r13Exe $work.FullName)
    $code = $LASTEXITCODE
    $lines = Get-Content -LiteralPath $r13Log
    $lines -cmatch '^FAIL '
    if ($code -or @($output -cmatch '^R13_CONTRACT_FAILURES \d+$').Count -ne 1 -or
        $output -cnotcontains 'R13_CONTRACT_FAILURES 0' -or ($lines -cmatch '^FAIL ') -or
        @($lines -ceq $r13Legal132Label).Count -ne 1 -or @($lines -ceq $r13Reject131Label).Count -ne 1) {
        throw "R13 contract or dynamic revision controls failed (exit $code)"
    }
    $r13Legal132Label
    $r13Reject131Label
    "R13 checks=$(@($lines -cmatch '^PASS ').Count) failures=0"

    $ownedFiles = @(
        $ownedSource
        $projection
        Join-Path $net 'EtgMultiplayerCompanionsWire.cs'
        Join-Path $net 'EtgMultiplayerPacketSlice.cs'
        Join-Path $net 'EtgMultiplayerProjectileWire.cs'
        Join-Path $src 'Presentation/EtgMultiplayerPlayout.cs'
        Join-Path $src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerSampleHistory.cs'
        Join-Path $src 'Gameplay/Combat/EtgMultiplayerEnemyReplicaAdmissionRuntimeCore.cs'
    )
    & $compiler @options "/out:$ownedExe" @ownedFiles
    if ($LASTEXITCODE) { throw "Owned presentation compile exit $LASTEXITCODE" }
    $output = @(& $ownedExe)
    $code = $LASTEXITCODE
    $output
    $summary = @($output -cmatch '^OWNED checks=\d+ failures=\d+ nativeUnityExecution=false$')
    if ($code -or $summary.Count -ne 1 -or $summary[0] -cnotmatch '^OWNED checks=([1-9]\d*) failures=0 ' -or
        [int]$Matches[1] -ne @($output -cmatch '^PASS ').Count -or ($output -cmatch '^FAIL ')) {
        throw "Owned presentation regression failed (exit $code)"
    }
} finally {
    if ((Get-Acl -LiteralPath $work.FullName).Owner -cne $owner) { throw 'Unexpected owned scratch owner' }
    foreach ($path in $ownedSource,$projection,$ownedExe,$r13Source,$r13Exe,$r13Log) {
        if (![IO.File]::Exists($path)) { continue }
        $file = Get-TestInputPlainItem $path
        if ($file.LinkType -or $file.DirectoryName -cne $work.FullName) { throw 'Unexpected owned scratch path' }
        $file.Open('Open','Read','None').Dispose()
        $file.Delete()
    }
    $work.Delete()
}
