#requires -Version 7
# In-memory product slices; no game launch, sockets, reports or file output.
param([string]$LifecycleRevision)
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Read-Class($file, $name) {
    $text = if ($LifecycleRevision -and $file -eq 'EtgMultiplayerLifecycle.cs') {
        $lines = git -C (Split-Path -Parent $src) show "${LifecycleRevision}:src/$file"
        if ($LASTEXITCODE) { throw "Cannot read ${LifecycleRevision}:$file" }; $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $src $file)) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object { $_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq $name })
    if ($nodes.Count -ne 1) { throw "Expected one ${file}::$name" }; $nodes[0]
}
$members = [ordered]@{
    'EtgMultiplayerSession.cs' = 'BroadcastRoster ApplyRoster TickPeerMaintenance HandlePeerLeaveRequest PeerTimeout MsgRoster rosterRevision lastRosterRevision lastRosterEpoch hasRosterRevision'
    'EtgMultiplayerIdentity.cs' = 'ParticipantForSlot ParticipantSlotReserved'
    'EtgMultiplayerIdentityAnnouncements.cs' = 'EnsureIdentityAnnouncementNamespace'
    'EtgMultiplayerNames.cs' = 'slotLabels'
    'EtgMultiplayerMod.cs' = 'Magic MaxPeers PacketSize BuildPacket WritePacketHeader NativeBreachReturnSignal SendHeartbeatBatch SendHeartbeatTo FillHeartbeatPacket HeartbeatDatagramCountSize HeartbeatPingSize HeartbeatPingTableSize PingTableFlag PingUnknown PingReportInterval heartbeatPingTable heartbeatFallbackPacket GameplayHeartbeatInterval RttStaleMs NowStampMs MsgHeartbeat'
    'EtgMultiplayerReconnectWait.cs' = 'ReconnectWait reconnectWait'
    'EtgMultiplayerReconnect.cs' = 'NativePlayerInputReady'
    'EtgMultiplayerSessionLeave.cs' = 'remoteLeavePending remoteLeaveWire remoteLeaveEpoch remoteLeaveSource remoteLeavePeer remoteLeaveRetryAt HandleRemoteLeave TickRemoteLeave'
    'EtgMultiplayerRecoveryState.cs' = 'RecoveryPersistSeconds'
    'EtgMultiplayerFoyerLobby.cs' = 'FoyerLobbyInput'
    'EtgMultiplayerMidRunJoin.cs' = 'ApplyHostDirectedGhostWait'
    'EtgMultiplayerLifecycle.cs' = 'CoopLife coopLives coopLifeSendTimer coopLifeRevision receivedCoopLifeRevision hasCoopLifeRevision coopLifeStaleSlots coopReviveRetries coopReviveCameraFeedback localRecoveryStart localLifePhase GetCoopLife SetLifePhase LifeIsDown BuildCoopLifePacket HandleCoopLife TickCoopLifecycle ApplyLocalCoopRevival'
}
$pieces = foreach ($file in $members.Keys) {
    $decl = Read-Class $file EtgMultiplayerPlugin
    foreach ($name in $members[$file].Split(' ')) {
        $nodes = @($decl.Members | Where-Object {
            if ($_.GetType().Name -eq 'FieldDeclarationSyntax') { return $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one ${file}::$name" }; $nodes[0].ToString()
    }
    if ($file -eq 'EtgMultiplayerLifecycle.cs') {
        foreach ($field in $decl.Members | Where-Object { $_.GetType().Name -eq 'FieldDeclarationSyntax' -and $_.Modifiers.ValueText -ccontains 'const' -and $_.Declaration.Type.ToString() -in 'byte','float','int' }) { $field.ToString() }
    }
    if ($file -eq 'EtgMultiplayerMod.cs') {
        $shape = ($decl.Members | Where-Object { $_.Identifier.ValueText -ceq 'IsCompletePacket' }).Body.Statements
        $roster = @($shape[1].Sections | Where-Object { $_.Labels.Value.Identifier.ValueText -ccontains 'MsgRoster' })
        if ($roster.Count -ne 1) { throw 'Missing roster shape' }
        'private static bool IsCompletePacket(byte[] data) {' + $shape[0].ToString() + ' switch(data[4]) {' + $roster[0].ToString() + ' default: return false;} }'
    }
}
$extra = foreach ($entry in @('EtgMultiplayerProjectileWire.cs:ProjectileWire', 'EtgMultiplayerReadinessPolicy.cs:ReadinessPolicy')) {
    $file,$name = $entry.Split(':'); (Read-Class $file $name).ToString()
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReconnectWaitTests.cs'))
Add-Type -TypeDefinition $fixture.Replace('/* PRODUCT */', ($pieces -join "`n")).Replace('/* SHARED */', ($extra -join "`n")) -CompilerOptions '/nowarn:0649,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
