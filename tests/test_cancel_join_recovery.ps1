#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'skip-retirement', 'skip-leave', 'reset-before-leave', 'skip-seat-release',
        'skip-reset', 'steam-before-reset', 'session-clear-after-steam', 'skip-steam-joining',
        'skip-steam-lobby', 'end-saved-recovery', 'reconnect-retires')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerMenu.cs')) { $SourceDirectory = Join-Path $SourceDirectory 'src' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
function Read-Type([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($types.Count -ne 1) { throw "Type missing or ambiguous: $Path $Name" }
    return $types[0]
}
function Read-Member($Type, [string]$Name) {
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $members[0]
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation target missing or ambiguous: $NegativeControl" }
    return $Text.Replace($Before, $After)
}
function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $cursor" }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
$members = [ordered]@{}
$types = @{}
$specifications = [ordered]@{
    EtgMultiplayerMenu = @('NetworkMenuView', 'BackFromNetworkMenu')
    EtgMultiplayerMod = @('ResetLocalSessionState', 'SetManualPeer', 'ClearManualPeer', 'IsClient',
        'BuildPacket', 'WritePacketHeader', 'Magic', 'MsgSlotAssign', 'MsgLeaveSession', 'PacketSize', 'NativeLeaveSendCount')
    EtgMultiplayerRestart = @('RetireSessionRecovery')
    EtgMultiplayerHostContinuation = @('ResetClientHostContinuation')
    EtgMultiplayerReconnect = @('PrepareClientRecovery', 'ClearClientInventoryPreparation', 'ReleaseRecoveryProtection', 'ResetCurrentClientForReconnect')
    EtgMultiplayerIdentity = @('BuildSlotAssignment', 'ProtocolRevision')
    EtgMultiplayerSession = @('HandlePeerLeaveRequest', 'DropConnection', 'ReleaseDepartedSeat')
    EtgMultiplayerTeamEntry = @('TeamRoomOpen')
    EtgMultiplayerFoyerLobby = @('LocalFoyerReady', 'ConnectedLobbyMembers', 'LobbyAdmissionsClear', 'LobbyCharactersKnown',
        'ResetFoyerLobby', 'NoteLobbyEvent', 'NoteMemberMaskChange', 'UpdateLobbyHolds', 'ReleaseLobbyHold',
        'ResetLobbyReadiness', 'CollectLobbyCharacterMask', 'FirstConflictSlot', 'SetOwnLobbyReady',
        'CancelLobbyStart', 'RequestLobbyStart', 'LobbyExclusiveWorkClear', 'LobbyBindingsValid', 'LobbyMissingMembers',
        'TickFoyerLobby', 'AcceptFoyerReady', 'AcceptLobbyAck')
    EtgMultiplayerFoyerGate = @('IsMainFoyerDoor', 'FoyerAssemblyPoint', 'ObserveFoyerSlot', 'FoyerAssemblyMask')
}
foreach ($file in $specifications.Keys) {
    $type = Read-Type (Join-Path $SourceDirectory ($file + '.cs')) 'EtgMultiplayerPlugin'
    $types[$file] = $type
    foreach ($name in $specifications[$file]) { $members[$name] = (Read-Member $type $name).ToString() }
}
$dispatch = Read-Member $types['EtgMultiplayerSession'] 'HandlePacket'
$assignment = @($dispatch.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgSlotAssign'
})
$leave = @($dispatch.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgLeaveSession'
})
if ($assignment.Count -ne 1 -or $leave.Count -ne 1) { throw 'Admission/host leave projection missing or ambiguous.' }
$members['FixtureApplySlotAssignment'] = 'private void FixtureApplySlotAssignment(byte[] data) { byte type = data[4]; ' + $assignment[0].ToString() + '}'
$members['FixtureDispatchHostLeave'] = 'private void FixtureDispatchHostLeave(byte[] data, PeerHandle from) { byte type = data[4]; ' + $leave[0].ToString() + '}'
$mutations = @{
    'skip-retirement' = @('ResetLocalSessionState', 'RetireSessionRecovery();', ';', 'cancel retires pending client recovery')
    'skip-leave' = @('BackFromNetworkMenu', 'SendTo(leave, manualPeer);', ';', 'cancel leave receiver releases admitted seat and slot state')
    'skip-seat-release' = @('HandlePeerLeaveRequest', 'ReleaseDepartedSeat(connection, "explicit-leave");', ';', 'cancel leave receiver releases admitted seat and slot state')
    'skip-reset' = @('BackFromNetworkMenu', 'ResetLocalSessionState();', ';', 'cancel retires pending client recovery')
    'skip-steam-joining' = @('BackFromNetworkMenu', 'steamJoining || (steamLobby != null && steamLobby.CurrentLobbyId.Length > 0)', '(steamLobby != null && steamLobby.CurrentLobbyId.Length > 0)', 'Steam joining without lobby still cancels native join')
    'skip-steam-lobby' = @('BackFromNetworkMenu', 'steamJoining || (steamLobby != null && steamLobby.CurrentLobbyId.Length > 0)', 'steamJoining', 'Steam existing lobby without joining still leaves native lobby')
    'end-saved-recovery' = @('RetireSessionRecovery', 'pendingClientJournal = null;', 'EndClientRecovery(); EndHostCheckpoint(); pendingClientJournal = null;', 'cancel preserves available saves without disk or end writes')
    'reconnect-retires' = @('ResetCurrentClientForReconnect', 'ClearBossRevival();', 'RetireSessionRecovery(); ClearBossRevival();', 'ordinary reconnect retains active recovery work')
}
$expectedFailure = ''
if ($mutations.ContainsKey($NegativeControl)) {
    $mutation = $mutations[$NegativeControl]
    $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
    $expectedFailure = 'FAIL ' + $mutation[3]
}
if ($NegativeControl -eq 'reset-before-leave') {
    $members['BackFromNetworkMenu'] = Replace-Once $members['BackFromNetworkMenu'] 'ResetLocalSessionState();' ';'
    $members['BackFromNetworkMenu'] = Replace-Once $members['BackFromNetworkMenu'] 'byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);' `
        'ResetLocalSessionState(); byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);'
    $expectedFailure = 'FAIL admitted leave sends before session and recovery clear'
}
if ($NegativeControl -eq 'steam-before-reset') {
    $members['BackFromNetworkMenu'] = Replace-Once $members['BackFromNetworkMenu'] 'ResetLocalSessionState();' ';'
    $members['BackFromNetworkMenu'] = Replace-Once $members['BackFromNetworkMenu'] 'steamJoining = false;' 'ResetLocalSessionState(); steamJoining = false;'
    $expectedFailure = 'FAIL Steam leave enters with local session already cleared'
}
if ($NegativeControl -eq 'session-clear-after-steam') {
    foreach ($statement in @('ClearManualPeer();', 'hosting = false;', 'sessionStarted = false;')) {
        $members['ResetLocalSessionState'] = Replace-Once $members['ResetLocalSessionState'] $statement ';'
    }
    $members['BackFromNetworkMenu'] = Replace-Once $members['BackFromNetworkMenu'] 'steamJoining = false;' `
        'ClearManualPeer(); hosting = false; sessionStarted = false; steamJoining = false;'
    $expectedFailure = 'FAIL Steam leave enters with local session already cleared'
}
$generated = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@
$generated += ($members.Values -join "`n") + "`n}}`n"
$protocol = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs') 'WireProtocol'
$generated += 'namespace EtgMultiplayer { public static class WireProtocol {' +
    (Read-Member $protocol 'Revision').ToString() + (Read-Member $protocol 'CompatibilityRevision').ToString() + '}}'
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generatedPath = Join-Path $output 'CancelJoinRecoverySource.cs'
$executable = Join-Path $output 'CancelJoinRecoveryTests.exe'
$scratch = @($generatedPath, $executable)
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1094; negativeControl = $NegativeControl; expectedFailure = $expectedFailure
    expectedFailureMatched = $null; sourceDirectory = $SourceDirectory
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; window = 'NOT_USED'
    boundary = 'Full product BackFromNetworkMenu, ResetLocalSessionState, RetireSessionRecovery, recovery preparation/retirement/protection release and ordinary reconnect reset execute. Full lobby admission/exclusive/prepare/ACK/countdown/commit and spatial assembly methods plus FoyerLobbyRules execute; StartSession and host room creation are endpoints. Full BuildPacket/WritePacketHeader/BuildSlotAssignment and TeamEntryWire execute. Named AST projections retain original HandlePacket slot-assignment if and top-level host leave if; pre-dispatch integrity, source, Steam authorization and full Hello admission are not executed. Host seat is seeded as already admitted; assignment projection applies the genuine product branch. Full HandlePeerLeaveRequest/DropConnection/ReleaseDepartedSeat execute against fixture dictionaries. SendTo is a synchronous delivery/ordering endpoint, not transport acceptance. ClearPeerState and combat/floor/NPC services are endpoints; retirement and ClearManualPeer are actual product. Saved inputs are in-memory fixtures; persistence/end endpoints count invocations, no real files are loaded or written by product. Steam cases independently seed joining without a lobby and an existing lobby without joining; retained host/client session flags are seeded to observe actual clearing at the LeaveSteamLobby endpoint, not a native connection lifecycle. UI/Steam/native player/protection services are stand-ins; no engine, network, recovery handshake, disk recovery or complete new-run acceptance. Old #1072 regression runner remains separate.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", "/out:$executable", $generatedPath,
        (Join-Path $SourceDirectory 'EtgMultiplayerLobbyRules.cs'), (Join-Path $SourceDirectory 'EtgMultiplayerTeamEntryWire.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs'), (Join-Path $SourceDirectory 'EtgMultiplayerCompatCatalogHello.cs'),
        (Join-Path $PSScriptRoot 'StockPickupWireMapStub.cs'),
        (Join-Path $PSScriptRoot 'CancelJoinRecoveryTests.cs'), (Join-Path $PSScriptRoot 'CancelJoinRecoveryNativeStubs.cs'))
    $compile = @(& $compiler @arguments 2>&1); $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $output 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1); $result.testExit = $LASTEXITCODE
    $testOutput = [string[]]$testOutput
    [IO.File]::WriteAllLines((Join-Path $output 'test.log'), $testOutput, [Text.UTF8Encoding]::new($false))
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count) { throw 'Cancel join baseline failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $result.expectedFailureMatched = $result.failures.Count -eq 1 -and $result.failures[0] -ceq $expectedFailure
        if ($result.testExit -ne 1 -or -not $result.expectedFailureMatched) { throw "Negative control missed expected FAIL: $expectedFailure" }
        $result.status = 'EXPECTED_BUSINESS_REJECTION'
    }
}
catch { $result.status = 'FAIL'; $result.failure = $_.Exception.Message; throw }
finally {
    $canWriteResult = $false
    try {
        Assert-NoReparseAncestors $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $canWriteResult = $true
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ne $output) { throw "Scratch outside output: $path" }
            Assert-NoReparseAncestors $absolute
            if (Test-Path -LiteralPath $absolute) {
                if ((Get-Item -LiteralPath $absolute -Force).PSIsContainer) { throw "Scratch is a directory: $absolute" }
                if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw "Scratch owner changed: $absolute" }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'DELETED_SCRATCH_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        if ($canWriteResult) { $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
        else { $result | ConvertTo-Json -Depth 5 | Write-Output }
    }
}
