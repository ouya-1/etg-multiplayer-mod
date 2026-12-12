#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceRevision = ''
)
$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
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
    function Read-Product([string]$File) {
        if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $sourceRoot $File)) }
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
        return $members[0].ToFullString()
    }
    $specifications = [ordered]@{
        'EtgMultiplayerMod.cs' = @('Magic', 'MaxPeers', 'MsgIdentity', 'PacketSize', 'manualPeer', 'HasManualPeer',
            'IsClient', 'SetManualPeer', 'ClearManualPeer', 'BuildPacket', 'WritePacketHeader', 'TransportKind')
        'EtgMultiplayerSession.cs' = @('MsgRoster', 'PeerTimeout', 'MaxLobbyCharacterIdentity', 'remotePlayers', 'ReleaseDrillRoomsOnDisconnect',
            'sessionEpoch', 'rosterRevision', 'lastRosterRevision', 'lastRosterEpoch', 'hasRosterRevision',
            'RemoveRemotePlayer', 'ApplyRoster', 'BroadcastRoster')
        'EtgMultiplayerIdentity.cs' = @('ProtocolRevision', 'ReadParticipantId', 'BuildIdentityPacket', 'ParticipantForSlot')
        'EtgMultiplayerReconnect.cs' = @('ReconnectCurrentClient', 'ResetCurrentClientForReconnect', 'RebindSteamClientForReconnect')
        'EtgMultiplayerBlanks.cs' = @('FindPeerBySlot')
    }
    if ((Read-Product 'EtgMultiplayerSession.cs').Contains('ClearSlotVitalsEquipment(')) {
        $specifications['EtgMultiplayerVitals.cs'] = @('ClearSlotVitalsEquipment')
        $specifications['EtgMultiplayerPersonalLootDedup.cs'] = @('recordedSlotEquipment')
    }
    $generated = [Text.StringBuilder]::new()
    $null = $generated.AppendLine('using System; using System.Collections.Generic; using System.Net; using UnityEngine;')
    $null = $generated.AppendLine('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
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
    $null = $generated.AppendLine('} }')
    $generatedPath = Join-Path $outputRoot 'ProductMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $outputRoot 'ReconnectIdentityRetirementTests.exe'
    $sources = @($generatedPath, (Join-Path $PSScriptRoot 'ReconnectIdentityRetirementTests.cs'))
    foreach ($file in @('EtgMultiplayerIdentityAnnouncements.cs', 'EtgMultiplayerProjectileWire.cs')) {
        $path = Join-Path $outputRoot $file
        [IO.File]::WriteAllText($path, (Read-Product $file), [Text.UTF8Encoding]::new($false))
        $sources += $path
    }
    $compileLog = @(& $compiler -noconfig -nologo -codepage:65001 -langversion:5 -target:exe -r:System.dll -r:System.Core.dll "-out:$executable" @sources 2>&1)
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
    Write-Output "RECONNECT_IDENTITY_OUTPUT $outputRoot"
}
