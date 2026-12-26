#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'),
    [string]$OutputDirectory,
    [string]$SourceRevision = ''
)
$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$temporaryOutput = !$OutputDirectory
if ($temporaryOutput) { $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('reconnect-identity-' + [guid]::NewGuid().ToString('N')) }
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $outputRoot) { throw "Output already exists: $outputRoot" }
$null = New-Item -ItemType Directory -Path $outputRoot
$result = [ordered]@{
    status = 'INCOMPLETE'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision
    compileExit = $null; testExit = $null
    members = @(); nativeExecution = $false; networkExecution = $false
    boundary = 'Actual reconnect/rebind/reset, remote removal, identity producer/admission/retirement, roster producer/application and ParticipantForSlot execute. Slot assignment and replacement transport peer are seeded inputs; adapter connectivity/SteamID, persistence, protection, rendering and other per-player cleanup are explicit endpoints. This does not execute the complete recovery handshake, Unity, Steam or UDP.'
}
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    . (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
    if (-not $SourceRevision) { $byLeaf = Get-H2UnitIndex $sourceRoot }
    function Read-Product([string]$File) {
        if (-not $SourceRevision) { return [IO.File]::ReadAllText($byLeaf.get_Item($File)) }
        $lines = @(& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/$File")
        if ($LASTEXITCODE -ne 0) { throw "Cannot read ${SourceRevision}:src/$File" }
        return $lines -join [Environment]::NewLine
    }
    function Read-Type([string]$File, [string]$Name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product $File))
        $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
        if ($errors.Count) { throw "Parse errors in ${File}: $errors" }
        $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
        })
        # Mod.cs contains two genuine partials; resolve a unique member across both.
        if ($Name -ceq 'EtgMultiplayerPlugin' -and $types.Count -gt 1) {
            foreach ($part in $types) {
                if ($part.Parent.Name.ToString() -cne 'EtgMultiplayer' -or 'partial' -cnotin $part.Modifiers.Text) {
                    throw "Unexpected plugin declaration in $File"
                }
            }
            return $types
        }
        if ($types.Count -ne 1) { throw "Expected one ${File}::$Name" }
        return $types[0]
    }
    function Read-Member($Declaration, [string]$Name) {
        $members = @($Declaration.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
            } else { $_.Identifier.ValueText -ceq $Name }
        })
        if ($members.Count -ne 1) { throw "Expected one member: $Name" }
        # Leading trivia can close a preceding sibling's #if; project only this declaration.
        return $members[0].ToString()
    }
    $specifications = [ordered]@{
        'EtgMultiplayerMod.cs' = @('Magic', 'MaxPeers', 'MsgIdentity', 'PacketSize', 'BuildPacket', 'WritePacketHeader')
        'EtgMultiplayerSession.cs' = @('MsgRoster', 'PeerTimeout', 'MaxLobbyCharacterIdentity', 'remotePlayers', 'ReleaseDrillRoomsOnDisconnect',
            'rosterRevision', 'lastRosterRevision', 'lastRosterEpoch', 'hasRosterRevision',
            'RemoveRemotePlayer', 'ApplyRoster', 'BroadcastRoster')
        'EtgMultiplayerIdentity.cs' = @('ProtocolRevision', 'ReadParticipantId', 'BuildIdentityPacket', 'ParticipantForSlot')
        'EtgMultiplayerReconnect.cs' = @('ReconnectCurrentClient', 'ResetCurrentClientForReconnect', 'RebindSteamClientForReconnect')
        'EtgMultiplayerBlanks.cs' = @('FindPeerBySlot')
    }
    if ((Read-Member (Read-Type 'EtgMultiplayerSession.cs' 'EtgMultiplayerPlugin') 'BroadcastRoster').Contains('EffectivePeerTimeout')) {
        $specifications['EtgMultiplayerSession.cs'] += 'FloorLoadPeerTimeout','EffectivePeerTimeout'
    }
    # Compile the complete owner once: both historical nested and current namespace form are valid inputs.
    $units = @()
    $identitySource = Read-Product 'EtgMultiplayerIdentityAnnouncements.cs'
    if ($identitySource.Contains('IdentityRosterCore')) { $units += 'EtgMultiplayerIdentityRosterCore.cs' }
    $identityNamespace = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($identitySource).GetRoot().Members[0]
    $standaloneAdmission = $identityNamespace.Members.Identifier.ValueText -ccontains 'IdentityAnnouncementAdmission'
    if ($standaloneAdmission) {
        # The complete admission unit now calls the plugin through its real value adapter.
        $specifications['EtgMultiplayerSessionAuthorityAccess.cs'] = @('IdentityAnnouncementSize', 'identityAdmission',
            'identityAnnouncementWire', 'identityAnnouncements', 'retiredIdentityBindings', 'identityAnnouncementSequenceCore',
            'identityRosterCore', 'ResetIdentityAnnouncements', 'EnsureIdentityAnnouncementNamespace', 'IsCompleteIdentityPacket',
            'RemoteIdentityAdmitted', 'RetireRemoteIdentity', 'HandleIdentityAnnouncement', 'IdentityAnnouncementAccess')
    }
    $currentOwners = (Read-Product 'EtgMultiplayerSession.cs').Contains('RosterAnnouncementLedgerCore rosterAnnouncements')
    if ($currentOwners) {
        $units += 'EtgMultiplayerRosterAnnouncementLedgerCore.cs','EtgMultiplayerConnectionStateCore.cs','EtgMultiplayerSessionAdmissionTransitionsCore.cs','EtgMultiplayerCoopRecoveryInteractionCore.cs'
        $specifications['EtgMultiplayerSession.cs'] = @($specifications['EtgMultiplayerSession.cs'] | Where-Object { $_ -cne 'hasRosterRevision' }) + @('rosterAnnouncements','sessionAdmission','RunSlotCleanupIsolated','ClearRetiredSlotVisuals')
        # The complete historical core unit also contained the plugin's owner field.
        # W15 leaves a pure namespace type and moves that field to RecoveryCompletion.
        if (!(Read-Product 'EtgMultiplayerCoopRecoveryInteractionCore.cs').Contains('CoopRecoveryInteractionCore coopRecoveryInteraction')) {
            $specifications['EtgMultiplayerRecoveryCompletion.cs'] = @('coopRecoveryInteraction')
        }
        $specifications['EtgMultiplayerModNetworkHeartbeat.cs'] = @('connectionState')
        $specifications['EtgMultiplayerIdentity.cs'] += 'runIdentityHello'
        $units += 'EtgMultiplayerRunIdentityHelloStateCore.cs'
        $gateFile = 'EtgMultiplayerClientRecoveryGateCore.cs'
        if ((Read-Type $gateFile 'ClientRecoveryGateCore').Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]) {
            $units += $gateFile
            # The journal codec extraction left the actual gate owner on RecoveryCompletion.
            $gateOwner = if ((Read-Product 'EtgMultiplayerRecoveryJournal.cs').Contains('internal static class ClientJournalCodecPolicy')) {
                'EtgMultiplayerRecoveryCompletion.cs'
            } else { 'EtgMultiplayerRecoveryJournal.cs' }
            $specifications[$gateOwner] += @('clientRecoveryGate')
        } else {
            # Historical sources keep the gate and its owner together in the plugin partial.
            $specifications[$gateFile] = @('ClientRecoveryGateCore','clientRecoveryGate')
        }
        # W13-05 moved the actual admission-attempt view to the Steam directory adapter.
        $attemptFile = if ((Read-Product 'EtgMultiplayerLobbyRemoval.cs').Contains('internal static class LobbyRemovalFlow')) {
            'EtgMultiplayerSteamDirectory.cs'
        } else { 'EtgMultiplayerLobbyRemoval.cs' }
        $specifications[$attemptFile] = @('admissionAttemptId')
        $specifications['EtgMultiplayerCoinAttract.cs'] = @('coinAttractSnapshot','CoinAttractSnapshotFrameCore')
        $specifications['EtgMultiplayerSteamBridge.cs'] = @('steamBoundPeerHandle','SteamBoundPeerHandleCore')
        $specifications['EtgMultiplayerLifecycle.cs'] = @('RunCleanupStepIsolated','ClearClientLinkEffects','ClearClientLinkPresentation','ClearTransientRevivals')
    }
    # -SourceRevision can still point to a pre-extraction or pre-authority tree.
    $heartbeat = if ((Read-Product 'EtgMultiplayerMod.cs') -cmatch 'private\s+PeerHandle\s+manualPeer\s*;') {
        'EtgMultiplayerMod.cs'
    } else { 'EtgMultiplayerModNetworkHeartbeat.cs' }
    $specifications[$heartbeat] += @('manualPeer', 'HasManualPeer', 'IsClient', 'SetManualPeer', 'ClearManualPeer', 'TransportKind')
    if ((Read-Product 'EtgMultiplayerReconnect.cs').Contains('ResetUnstartedClientForRebind(')) {
        $specifications['EtgMultiplayerReconnect.cs'] += 'ResetUnstartedClientForRebind'
    }
    $authority = $null
    if ((Read-Product 'EtgMultiplayerSession.cs') -cmatch 'private\s+uint\s+sessionEpoch\b') {
        $specifications['EtgMultiplayerSession.cs'] += 'sessionEpoch'
    } else {
        . (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
        if (-not $SourceRevision) {
            $authorityRoot = Split-Path -Parent ($byLeaf.get_Item('EtgMultiplayerSessionAuthorityCore.cs'))
        }
        if ($SourceRevision) {
            $authorityRoot = $outputRoot
            foreach ($file in 'EtgMultiplayerSessionAuthorityCore.cs','EtgMultiplayerSessionAuthorityAccess.cs') {
                [IO.File]::WriteAllText((Join-Path $outputRoot $file), (Read-Product $file))
            }
        }
        $authority = Get-SessionAuthorityProjection $authorityRoot
    }
    if ((Read-Product 'EtgMultiplayerSession.cs').Contains('struct SessionWireBits')) {
        $specifications['EtgMultiplayerSession.cs'] += 'SessionWireBits'
    }
    if ((Read-Product 'EtgMultiplayerIdentity.cs').Contains('struct IdentityWireBits')) {
        $specifications['EtgMultiplayerIdentity.cs'] += 'IdentityWireBits'
    }
    if ((Read-Product 'EtgMultiplayerSession.cs').Contains('ClearSlotVitalsEquipment(')) {
        $specifications['EtgMultiplayerVitals.cs'] = @('ClearSlotVitalsEquipment')
        $specifications['EtgMultiplayerPersonalLootDedup.cs'] = @('recordedSlotEquipment')
    }
    if ((Read-Member (Read-Type 'EtgMultiplayerSession.cs' 'EtgMultiplayerPlugin') 'RemoveRemotePlayer').Contains('curseBySlot')) {
        if (!$specifications.Contains('EtgMultiplayerVitals.cs')) { $specifications['EtgMultiplayerVitals.cs'] = @() }
        $specifications['EtgMultiplayerVitals.cs'] += @('curseBySlot', 'curseRevision')
    }
    $standaloneIdentity = (Read-Product 'EtgMultiplayerIdentity.cs').Contains('internal sealed class ParticipantIdentityFlow')
    if ($standaloneIdentity) {
        $identityMembers = @($specifications['EtgMultiplayerIdentity.cs'] | Where-Object { $_ -cne 'runIdentityHello' })
        $specifications.Remove('EtgMultiplayerIdentity.cs')
        if ($specifications.Contains('EtgMultiplayerSteamDirectory.cs')) { $specifications.Remove('EtgMultiplayerSteamDirectory.cs'); $specifications['EtgMultiplayerFoyerBossRush.cs'] = @('admissionAttemptId') }
        if ($currentOwners) { $specifications['EtgMultiplayerSessionAuthorityAccess.cs'] += 'runIdentityHello' }
    }
    # Project the new Site7 retirement fields only on source revisions that consume them.
    $projectileRetirement = $standaloneAdmission -and (Read-Member (Read-Type 'EtgMultiplayerSessionAuthorityAccess.cs' 'EtgMultiplayerPlugin') 'RetireRemoteIdentity').Contains('retiredProjectileOrigins')
    if ($projectileRetirement) {
        $specifications['EtgMultiplayerSessionAuthorityAccess.cs'] += 'retiredProjectileOrigins','retiredProjectileOrder','retiredProjectileWire','retiredProjectileEpoch'
    }
    $generated = [Text.StringBuilder]::new()
    $null = $generated.AppendLine('using System; using System.Collections.Generic; using System.Net; using System.Runtime.InteropServices; using UnityEngine;')
    foreach ($unit in $units) {
        $unitRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product $unit)).GetRoot()
        if ($unitRoot.ContainsDiagnostics -or $unitRoot.Members.Count -ne 1 -or $unitRoot.Members[0].Name.ToString() -cne 'EtgMultiplayer') { throw "Invalid unit $unit" }
        $null = $generated.AppendLine($unitRoot.Members[0].ToString())
    }
    if ($authority) { $null = $generated.AppendLine($authority.Core) }
    if ($projectileRetirement) {
        $capacity = Read-Member (Read-Type 'EtgMultiplayerAuthoredAudioDelivery.cs' 'AuthoredAudioDeliverySender') 'Capacity'
        $null = $generated.AppendLine('namespace EtgMultiplayer { internal static class AuthoredAudioDeliverySender {' + $capacity + '} }')
    }
    $null = $generated.AppendLine('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    if ($authority) { $null = $generated.AppendLine($authority.Members) }
    if ($currentOwners) {
        $null = $generated.AppendLine('class ClientRecoveryJournal {} class ClientRecoveryHandshake {} internal Guid GameplayRunId() { throw new InvalidOperationException(); }')
    }
    if ($standaloneAdmission) {
        # The old-context assertion must still call Current on the saved cursor itself,
        # not the slot-based admission shortcut. Keep the private production method unchanged.
        $null = $generated.AppendLine(@'
    private bool IdentityAnnouncementCurrent(IdentityAnnouncementCursor cursor)
    {
        var current = typeof(IdentityAnnouncementAdmission).GetMethod("Current",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic, null,
            new Type[] { typeof(IdentityAnnouncementAccess), typeof(IdentityAnnouncementCursor) }, null);
        return (bool)current.Invoke(null, new object[] { new IdentityAnnouncementAccess(this), cursor });
    }
'@)
    }
    # Only native cleanup endpoints; retirement and roster logic remain product.
    $null = $generated.AppendLine(@'
    // Audio packet delivery is outside this identity fixture; retain a clearable per-instance inbox.
    readonly Queue<byte[]> authoredAudioInbox = new Queue<byte[]>();
    readonly object[] primaryInbox = new object[MaxPeers + 1];
    readonly Dictionary<int, ulong> goopPeerSentDefFingerprints = new Dictionary<int, ulong>();
    int coinAttractSnapshotFrame;
    void CleanupSlotFromAllMineCarts(int slot) {}
    void ClearPendingEnemyHits() { pendingEnemyHits.Clear(); }
'@)
    if ($standaloneIdentity) {
        $flow = Read-Type 'EtgMultiplayerIdentity.cs' 'ParticipantIdentityFlow'
        foreach ($name in $identityMembers) {
            # Project the value adapter onto the same fixture fields and endpoints.
            $member = (Read-Member $flow $name).Replace('EtgMultiplayerPlugin.ParticipantIdentityPort port, ', '').Replace('LocalOriginBinding(port)', 'LocalOriginBinding()').Replace('port.', '')
            if ($name -cin 'BuildIdentityPacket','ParticipantForSlot') { $member = $member.Replace('internal static ', 'private ') }
            $null = $generated.AppendLine($member)
            $result.members += "EtgMultiplayerIdentity.cs::ParticipantIdentityFlow.$name"
        }
    }
    foreach ($file in $specifications.Keys) {
        $declaration = Read-Type $file 'EtgMultiplayerPlugin'
        foreach ($name in $specifications[$file]) {
            $null = $generated.AppendLine((Read-Member $declaration $name))
            $result.members += "${file}::$name"
        }
    }
    $null = $generated.AppendLine('} }')
    $null = $generated.AppendLine('namespace EtgMultiplayer {')
    $null = $generated.AppendLine((Read-Type 'EtgMultiplayerTransport.cs' 'PeerHandle').ToFullString())
    $null = $generated.AppendLine('internal static class EnvelopeCodec {' + (Read-Member (Read-Type 'EtgMultiplayerProtocol.cs' 'EnvelopeCodec') 'ReadGuid') + '}')
    $null = $generated.AppendLine('internal enum SteamBackendKind { Sockets }')
    $null = $generated.AppendLine('public static class WireProtocol {')
    $null = $generated.AppendLine((Read-Member (Read-Type 'EtgMultiplayerProtocol.cs' 'WireProtocol') 'Revision'))
    if (!$SourceRevision) { foreach ($field in 'Magic','BasePacketSize','MaxPeers') { $null = $generated.AppendLine((Read-Member (Read-Type 'EtgMultiplayerProtocol.cs' 'WireProtocol') $field)) } }
    $null = $generated.AppendLine('} }')
    $generatedPath = Join-Path $outputRoot 'ProductMembers.cs'
    $product = $generated.ToString()
    if ($product.Contains('domainRoutes.Cleanup(')) { $product = Expand-SessionCleanup $product (Read-Product 'EtgMultiplayerSession.cs') }
    [IO.File]::WriteAllText($generatedPath, $product, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $outputRoot 'ReconnectIdentityRetirementTests.exe'
    $fixturePath = Join-Path $PSScriptRoot 'ReconnectIdentityRetirementTests.cs'
    if ($authority) {
        # Keep historical inputs and every assertion intact. Change only staging in a generated copy.
        $fixture = [IO.File]::ReadAllText($fixturePath)
        $fixture = $fixture.Replace('private const int hostFloorCounter = 1;', 'private EtgMultiplayerPlugin() { SeedSessionAuthority(hostFloor:1); }')
        $fixture = $fixture.Replace('private bool hosting, sessionStarted, recoveryRuntimeEnabled', 'private bool recoveryRuntimeEnabled')
        $fixture = $fixture.Replace('private byte mySlot;', '')
        $fixture = $fixture.Replace('host.hosting = host.sessionStarted = true;', 'host.SeedSessionAuthority(host:true, started:true);')
        $fixture = $fixture.Replace('host.sessionEpoch = 7;', 'host.SeedSessionAuthority(epoch:7);')
        $fixture = $fixture.Replace('client.sessionStarted = true;', 'client.SeedSessionAuthority(started:true);')
        $fixture = $fixture.Replace('client.sessionEpoch = host.sessionEpoch;', 'client.SeedSessionAuthority(epoch:host.sessionEpoch);')
        $fixture = $fixture.Replace('client.hosting = false;', 'client.SeedSessionAuthority(host:false);')
        $fixture = $fixture.Replace('owner.mySlot = 1;', 'owner.SeedSessionAuthority(slot:1);')
        $fixture = $fixture.Replace('client.mySlot = 2;', 'client.SeedSessionAuthority(slot:2);')
        $fixture = $fixture.Replace('client.mySlot = 3;', 'client.SeedSessionAuthority(slot:3);')
        if ($currentOwners) {
            $fixture = $fixture.Replace('private enum LinkState { Connecting, Connected }','').
                Replace('wireSessionId, participantId, admissionAttemptId;', 'wireSessionId, participantId;').
                Replace('private void ClearClientDisconnectExtras()', 'private void ClearClientDisconnectExtras(string phase)').
                Replace('host.rosterRevision = 1;', 'if (host.rosterRevision != 1u) throw new InvalidOperationException("fresh roster revision");').
                Replace('host.rosterRevision++;','host.rosterAnnouncements.AdvanceMembershipRevision();').
                Replace('client.hasRosterRevision','client.rosterAnnouncements.HasReceivedRoster').
                Replace('client.steamSocketsBoundPeer.Equals(client.manualPeer)', 'client.steamBoundPeerHandle.Matches(client.manualPeer)')
        }
        if ($standaloneAdmission) {
            # Match the visibility of the production Peer used by the namespace-level cursor.
            $peer = Read-Type 'EtgMultiplayerModNetworkHeartbeat.cs' 'Peer'
            $fixture = $fixture.Replace('private sealed class Peer', $peer.Modifiers.ToString() + ' class Peer')
        }
        $fixturePath = Join-Path $outputRoot 'ReconnectIdentityFixture.cs'
        [IO.File]::WriteAllText($fixturePath, $fixture)
    }
    $sources = @($generatedPath, $fixturePath)
    $sourceFiles = @('EtgMultiplayerIdentityAnnouncements.cs', 'EtgMultiplayerProjectileWire.cs')
    if (!$SourceRevision) { $sourceFiles += 'IdentityAnnouncementWire.cs' }
    foreach ($file in $sourceFiles) {
        $path = Join-Path $outputRoot $file
        [IO.File]::WriteAllText($path, (Read-Product $file), [Text.UTF8Encoding]::new($false))
        $sources += $path
    }
    $compileLog = @(& $compiler -noconfig -nologo -utf8output -codepage:65001 -langversion:5 -target:exe -r:System.dll -r:System.Core.dll "-out:$executable" @sources 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $outputRoot 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw "Fixture compile failed: $($compileLog -join [Environment]::NewLine)" }
    $runLog = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $runLog | Set-Content -LiteralPath (Join-Path $outputRoot 'run.log') -Encoding utf8NoBOM
    $runLog | ForEach-Object { Write-Output $_ }
    if ($result.testExit -ne 0) { throw 'Reconnect identity retirement assertions failed.' }
    $result.status = 'PASS'
} catch {
    $result.status = 'FAIL'
    $result.error = $_.Exception.Message
    throw
} finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $outputRoot 'result.json') -Encoding utf8NoBOM
    if ($temporaryOutput) {
        $owned = 'ProductMembers.cs','ReconnectIdentityFixture.cs','ReconnectIdentityRetirementTests.exe','EtgMultiplayerIdentityAnnouncements.cs','EtgMultiplayerProjectileWire.cs','IdentityAnnouncementWire.cs','EtgMultiplayerSessionAuthorityCore.cs','EtgMultiplayerSessionAuthorityAccess.cs','compile.log','run.log','result.json'
        foreach ($file in Get-ChildItem -LiteralPath $outputRoot -Force) {
            if ($file.PSIsContainer -or $file.Attributes -band [IO.FileAttributes]::ReparsePoint -or $file.Name -cnotin $owned) { throw "Unexpected fixture output $file" }
            [IO.File]::Delete($file.FullName)
        }
        [IO.Directory]::Delete($outputRoot,$false)
    } else { Write-Output "RECONNECT_IDENTITY_OUTPUT $outputRoot" }
}
