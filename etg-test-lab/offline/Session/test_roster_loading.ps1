#requires -Version 7
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_reconnect_wait.ps1') -B09Projection
$index = New-TestInputIndex -VirtualSource @(
    @{ Path = 'PoseSignatures.cs'; Text = 'namespace UnityEngine { public struct Vector3 {} }' }
    foreach ($file in (Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))) {
        @{ Path = $file.FullName; Text = [IO.File]::ReadAllText($file.FullName) }
    }
)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$shared = @(
    'using System; using System.Net; using System.Collections.Generic; using System.Runtime.InteropServices;'
    'using Access = EtgMultiplayer.EtgMultiplayerPlugin.IdentityAnnouncementAccess;'
    'using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer; namespace EtgMultiplayer {'
    foreach ($name in ('PeerHandle LinkState EtgMultiplayerConnectionStateCore IdentityAnnouncementWire IdentityAnnouncementCursor
        IdentityAnnouncementAdmission IdentityRosterCore RosterAnnouncementLedgerCore PlayerPoseBatchWire WireEnvelope
        WireSessionKey PoseBufferSlot RemotePoseGate RemotePoseWatermark PoseReject PoseAcceptResult SourceTickCodec
        PositionSampleHistory RoomFootprint RoomFootprintWire' -split '\s+')) {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
    }
    'static class WireProtocol {'
    foreach ($name in 'Revision','BasePacketSize','CompatibilityRevision','Magic','MaxPeers','MsgPlayerPoseBatch','MaxInnerPayload','DatagramBudget','EnvelopeSize') {
        (Get-TestMember -Index $index -Id "F:EtgMultiplayer.WireProtocol.$name").Source
    }
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.WireProtocol.OriginKey(System.UInt32)').Source
    '} static class EnvelopeCodec {'
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EnvelopeCodec.ReadGuid(System.Byte[],System.Int32)').Source
    '} static class AuthoredAudioDeliverySender {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.AuthoredAudioDeliverySender.Capacity').Source
    '} static class ProjectileWire {'
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.ProjectileWire.FloatBits').Source
    foreach ($name in 'WriteUInt32','WriteUInt16','WriteSingle') {
        (Get-TestMember -Index $index -TypeName EtgMultiplayer.ProjectileWire -Kind Method -Name $name).Source
    }
    '} public partial class EtgMultiplayerPlugin {'
) -join "`n"
$members = @(
    foreach ($name in ('MaxPeers Magic MsgRoster MsgIdentity MsgPlayerState PacketSize PeerTimeout FloorLoadPeerTimeout
        MaxLobbyCharacterIdentity rosterAnnouncements lastRosterRevision lastRosterEpoch identityAdmission connectionState
        retiredProjectileOrigins retiredProjectileOrder retiredProjectileWire retiredProjectileEpoch PlayerStatePacketSize
        WeaponFooterSize WeaponSecondaryBlockSize poseBatchScratch poseReceiveBuffer poseRxBySlot FlagFlipX FlagBodyHidden
        FlagStealthed FlagAltCostume FlagMetalSkin FlagPetting' -split '\s+')) { "F:$plugin.$name" }
    foreach ($name in 'rosterRevision','identityRosterCore','identityAnnouncements','retiredIdentityBindings') { "P:$plugin.$name" }
    foreach ($name in 'IdentityAnnouncementAccess','SessionWireBits') { "T:$plugin.$name" }
    foreach ($name in ('BroadcastRoster ApplyRoster TickPeerMaintenance RemovePeerAndRetire HandlePeerLeaveRequest EffectivePeerTimeout
        EnsureIdentityAnnouncementNamespace RemoteIdentityAdmitted HandleIdentityAnnouncement RetireRemoteIdentity
        BuildPacket WritePacketHeader ApplyEnvelopedRemotePose HandlePlayerPoseBatch ValidatePlayerPoseBatchPacket
        ApplyRemotePose PosePayloadHash PayloadHash EnsurePoseNamespace' -split '\s+')) {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Id
    }
)
$validator = Get-B09PacketProjection $index @{ B01='MsgRoster' } -WholeOnly
$projection = New-TestProjection -Index $index -MemberIds $members -Prefix $shared -Suffix ($validator.Replace('IsCompletePacket(', 'CompleteRoster(') + "`n}}")
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RosterLoadingTests.cs'))
Add-Type -TypeDefinition ($projection.Code + "`n" + $fixture) -CompilerOptions ($projection.CompilerOptions + '/nowarn:0649,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::RunRosterLoading()
