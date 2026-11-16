#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-install', 'missing-transpiler', 'wrong-origin-constructor', 'native-origin',
        'eye-padding', 'client-publishes', 'cut-eye-as-participant', 'skip-retry', 'skip-ack', 'repeat-create',
        'legacy-padding', 'legacy-chest-return', 'wire-eye-chest', 'return-without-room', 'return-too-early',
        'missing-enter-subscription', 'ignore-checkpoint-gate', 'journal-not-installed', 'journal-new-restore-keeps-old',
        'journal-capture-target', 'journal-capture-tick', 'journal-movement', 'journal-floor', 'journal-data',
        'journal-skip-tick', 'journal-skip-delayed-check', 'journal-needs-pending-journal', 'journal-parent-room',
        'journal-skip-warp', 'journal-clear-floor', 'journal-depth-cancels', 'journal-duplicate-clears',
        'ack-before-eye-initialization')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$expectedFailures = @{
    'missing-install' = 'FAIL real Harmony postfix registers native AddRuntimeRoom once'
    'missing-transpiler' = 'FAIL real Harmony applies host coordinates and preserves existing cells on smaller client grid'
    'wrong-origin-constructor' = 'FAIL real Harmony applies host coordinates and preserves existing cells on smaller client grid'
    'native-origin' = 'FAIL real Harmony applies host coordinates and preserves existing cells on smaller client grid'
    'eye-padding' = 'FAIL eye resize covers authoritative origin without drill padding'
    'client-publishes' = 'FAIL native construction has no authority publication for client'
    'cut-eye-as-participant' = 'FAIL replay cut preserves eye creation and suppresses only old participant action'
    'skip-retry' = 'FAIL lost ACK retries ordered history'
    'skip-ack' = 'FAIL cumulative ACK stops retransmission'
    'repeat-create' = 'FAIL retried applied packets reACK cumulative sequence without duplicate prefab'
    'legacy-padding' = 'FAIL legacy consumer and padding remain intact Duplicate'
    'legacy-chest-return' = 'FAIL legacy expand shrink and chest return apply through full product Tick Duplicate'
    'wire-eye-chest' = 'FAIL eye rejects malformed field at 36'
    'return-without-room' = 'FAIL real eye return only teleports local player still inside False/True'
    'return-too-early' = 'FAIL real eye starts one fifteen second wait without early teleport True/True'
    'missing-enter-subscription' = 'FAIL real eye starts one fifteen second wait without early teleport True/True'
    'ignore-checkpoint-gate' = 'FAIL actual checkpoint blocked property defers eye replay during host resume'
    'journal-not-installed' = 'FAIL actual success statements retain completed transaction for room replay'
    'journal-new-restore-keeps-old' = 'FAIL new transaction clears deferred position before capture endpoint'
    'journal-capture-target' = 'FAIL full CaptureClientJournal preserves deferred target while body remains at initial position'
    'journal-capture-tick' = 'FAIL full CaptureClientJournal invalidates movement before selecting saved position'
    'journal-movement' = 'FAIL per-tick movement invalidates journal even while checkpoint gate blocks replay False'
    'journal-floor' = 'FAIL actual ownership or lifecycle cancellation retires pending coroutine floor'
    'journal-data' = 'FAIL actual ownership or lifecycle cancellation retires pending coroutine data'
    'journal-skip-tick' = 'FAIL per-tick movement invalidates journal even while checkpoint gate blocks replay False'
    'journal-skip-delayed-check' = 'FAIL coroutine rechecks movement after wait without requiring an intervening room tick'
    'journal-needs-pending-journal' = 'FAIL actual delayed recovery survives ACK clearing and persists actual warp once'
    'journal-parent-room' = 'FAIL valid floor cell belonging to another room cannot trigger eye recovery'
    'journal-skip-warp' = 'FAIL actual delayed recovery survives ACK clearing and persists actual warp once'
    'journal-clear-floor' = 'FAIL actual ownership or lifecycle cancellation retires pending coroutine clear'
    'journal-depth-cancels' = 'FAIL depth-only body change preserves deferred target through tick and capture'
    'journal-duplicate-clears' = 'FAIL actual same-transaction dictionary branch returns without clearing or recapturing pending position False'
    'ack-before-eye-initialization' = 'FAIL eye initialization completes before ACK and replay scope clears'
}
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerTeleporterEye.cs')) {
    $SourceDirectory = Join-Path $SourceDirectory 'src'
}
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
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
$rooms = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerDrillRooms.cs') 'EtgMultiplayerPlugin'
foreach ($name in @('DrillTransitionContext', 'DrillTransitionIterator', 'DrillExpandRoom', 'DrillShrinkRoom',
    'DrillMoveObject', 'activeDrillTransition', 'drillTransitions', 'drillHostRooms', 'drillClientRooms',
    'pendingDrillRoomEvents', 'drillRoomHistory', 'drillRoomStates', 'drillReplayCreation', 'drillRoomSentSequence',
    'PublishDrillRoomEvent', 'DrillRuntimeRoomTranspiler', 'DrillInitializeDestination', 'DrillResizeCells',
    'HandleDrillRoomEvent', 'HandleDrillRoomAcknowledgement', 'BeginDrillRoomReplay', 'DrillRoomRecoveryActive', 'TickDrillRooms', 'ClearDrillRooms')) {
    $members[$name] = (Read-Member $rooms $name).ToString()
}
$participants = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerDrillParticipants.cs') 'EtgMultiplayerPlugin'
foreach ($name in @('DrillParticipant', 'pendingRemoteDrillItem', 'pendingDrillRequestChest')) {
    $members[$name] = (Read-Member $participants $name).ToString()
}
$eye = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerTeleporterEye.cs') 'EtgMultiplayerPlugin'
foreach ($name in @('InstallTeleporterEyeHooks', 'CreateTeleporterEyeRoom', 'TeleporterEyeRoomCreatedPostfix',
    'pendingTeleporterJournalPosition', 'TickTeleporterJournalPosition', 'RestoreTeleporterJournalPosition')) {
    $members[$name] = (Read-Member $eye $name).ToString()
}
$installer = Read-Member $rooms 'InstallDrillRoomHooks'
$eyeCalls = @($installer.Body.Statements | Where-Object { $_.ToString().Contains('InstallTeleporterEyeHooks(') })
if ($eyeCalls.Count -gt 1) { throw 'Ambiguous eye hook call.' }
$install = ($eyeCalls | ForEach-Object { $_.ToString() }) -join "`n"
if ($NegativeControl -eq 'missing-install') { $install = '' }
$members['InstallEyeFixture'] = 'private void InstallEyeFixture(Harmony harmony) {' + $install + '}'
$checkpoint = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerCheckpointTransfer.cs') 'EtgMultiplayerPlugin'
$members['CheckpointLocalBlocked'] = (Read-Member $checkpoint 'CheckpointLocalBlocked').ToString()
$recovery = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerRecoveryCommit.cs') 'EtgMultiplayerPlugin'
$restoreType = Read-Member $recovery 'ClientJournalRestore'
$restoreFields = @($restoreType.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    @($_.Declaration.Variables | Where-Object {
        $_.Identifier.ValueText -in @('player', 'data', 'snapshot', 'epoch', 'floor', 'completed', 'positionPending', 'positionBeforeRoomReplay')
    }).Count -gt 0
})
$members['ClientJournalRestore'] = 'private sealed class ClientJournalRestore {' +
    (($restoreFields | ForEach-Object { $_.ToString() }) -join "`n") + '}'
$members['clientJournalRestores'] = (Read-Member $recovery 'clientJournalRestores').ToString()
foreach ($name in @('clientJournalRestoreActive', 'ClientJournalRestoreCapacity')) {
    $members[$name] = (Read-Member $recovery $name).ToString()
}
$restore = Read-Member $recovery 'RestoreClientJournalTransaction'
$positionBlocks = @($restore.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -eq 'restore.snapshot.floor == restore.floor'
})
if ($positionBlocks.Count -ne 1) { throw 'Journal position projection missing or ambiguous.' }
$members['FixtureRestorePosition'] = 'private void FixtureRestorePosition(ClientJournalRestore restore, PlayerController player) {' +
    $positionBlocks[0].ToString() + '}'
$beginRestore = [Collections.Generic.List[string]]::new()
$captureFound = $false
foreach ($statement in $restore.Body.Statements) {
    if ($statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax]) {
        $beginRestore.Add('try {')
        foreach ($entryStatement in $statement.Block.Statements) {
            $beginRestore.Add($entryStatement.ToString())
            if ($entryStatement.ToString() -eq 'restore = CaptureClientJournalRestore(journal, player);') {
                $captureFound = $true
                break
            }
        }
        $beginRestore.Add('}')
        $beginRestore.Add($statement.Finally.ToString())
        break
    }
    $beginRestore.Add($statement.ToString())
}
if (-not $captureFound) { throw 'Journal entry projection has no native capture boundary.' }
$commitRestore = @($restore.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -eq 'restore.completed = true;') -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'restore.positionPending')
})
$members['FixtureBeginJournalRestore'] = 'private void FixtureBeginJournalRestore(ClientRecoveryJournal journal) {' +
    ($beginRestore -join "`n") + '}'
$members['FixtureCommitJournalRestore'] = 'private void FixtureCommitJournalRestore(ClientJournalRestore restore) {' +
    (($commitRestore | ForEach-Object { $_.ToString() }) -join "`n") + '}'
$journal = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerRecoveryJournal.cs') 'EtgMultiplayerPlugin'
$members['CaptureClientJournal'] = (Read-Member $journal 'CaptureClientJournal').ToString()
$completion = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerRecoveryCompletion.cs') 'EtgMultiplayerPlugin'
$publishCompletion = Read-Member $completion 'PublishClientRecoveryCompletion'
$ackCleanup = @($publishCompletion.Body.Statements | Where-Object {
    $_.ToString() -in @('clientRecoveryRequired = false;', 'pendingClientJournal = null;') -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'completion.journalReceipt != null')
})
$members['FixtureAcknowledgeJournal'] = 'private void FixtureAcknowledgeJournal(ClientRecoveryCompletion completion) {' +
    (($ackCleanup | ForEach-Object { $_.ToString() }) -join "`n") + '}'
$mutations = @{
    'missing-transpiler' = @('InstallTeleporterEyeHooks', 'transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillRuntimeRoomTranspiler")', 'transpiler: null')
    'wrong-origin-constructor' = @('DrillRuntimeRoomTranspiler', 'typeof(IntVector2) ? 1 : 2', 'typeof(IntVector2) ? 2 : 2')
    'native-origin' = @('DrillInitializeDestination', 'creation.HasValue ? new IntVector2(creation.Value.TargetX, creation.Value.TargetY)', 'false ? new IntVector2(creation.Value.TargetX, creation.Value.TargetY)')
    'eye-padding' = @('DrillResizeCells', 'value.Operation == DrillRoomOperation.CreepyEye ? 0 : 6', 'value.Operation == DrillRoomOperation.CreepyEye ? 6 : 6')
    'client-publishes' = @('TeleporterEyeRoomCreatedPostfix', '|| plugin.IsClient || !plugin.hosting', '')
    'cut-eye-as-participant' = @('TickDrillRooms', '&& replay.Operation <= DrillRoomOperation.ParticipantRestore', '')
    'skip-retry' = @('TickDrillRooms', 'Time.unscaledTime >= peer.drillRoomRetryAt', 'false')
    'skip-ack' = @('HandleDrillRoomAcknowledgement', 'peer.drillRoomAcknowledgedCursor = acknowledged;', ';')
    'legacy-padding' = @('DrillResizeCells', 'value.Operation == DrillRoomOperation.Duplicate ? 16', 'value.Operation == DrillRoomOperation.Duplicate ? 0')
    'legacy-chest-return' = @('TickDrillRooms', 'if (sourceRegistered) context.Source.RegisterInteractable(sourceChest);', 'if (sourceRegistered) { }')
    'ignore-checkpoint-gate' = @('TickDrillRooms', '|| CheckpointLocalBlocked', '')
    'journal-not-installed' = @('FixtureCommitJournalRestore', 'pendingTeleporterJournalPosition = restore;', ';')
    'journal-new-restore-keeps-old' = @('FixtureBeginJournalRestore', 'pendingTeleporterJournalPosition = null;', ';')
    'journal-capture-target' = @('CaptureClientJournal', 'journal.position = pendingTeleporterJournalPosition.snapshot.position;', ';')
    'journal-capture-tick' = @('CaptureClientJournal', 'TickTeleporterJournalPosition();', ';')
    'journal-movement' = @('TickTeleporterJournalPosition', '|| restore.player.transform.position.XY() != restore.positionBeforeRoomReplay', '')
    'journal-depth-cancels' = @('TickTeleporterJournalPosition', 'restore.player.transform.position.XY() != restore.positionBeforeRoomReplay', 'restore.player.transform.position != (Vector3)restore.positionBeforeRoomReplay')
    'journal-floor' = @('TickTeleporterJournalPosition', '|| myFloor != restore.floor', '')
    'journal-data' = @('TickTeleporterJournalPosition', '|| manager.Dungeon.data != restore.data', '')
    'journal-skip-tick' = @('TickDrillRooms', 'TickTeleporterJournalPosition();', ';')
    'journal-skip-delayed-check' = @('RestoreTeleporterJournalPosition', 'TickTeleporterJournalPosition();', ';')
    'journal-needs-pending-journal' = @('RestoreTeleporterJournalPosition', 'if (pendingTeleporterJournalPosition != restore)', 'if (pendingClientJournal == null || pendingTeleporterJournalPosition != restore)')
    'journal-parent-room' = @('TickDrillRooms', '&& data[journalCell].parentRoom == eye', '')
    'journal-skip-warp' = @('RestoreTeleporterJournalPosition', 'restore.player.WarpToPoint(restore.snapshot.position, false, true);', ';')
    'journal-clear-floor' = @('ClearDrillRooms', 'pendingTeleporterJournalPosition = null;', ';')
}
if ($mutations.ContainsKey($NegativeControl)) {
    $mutation = $mutations[$NegativeControl]
    $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
}
if ($NegativeControl -eq 'journal-duplicate-clears') {
    $entry = Replace-Once $members['FixtureBeginJournalRestore'] 'pendingTeleporterJournalPosition = null;' ';'
    $members['FixtureBeginJournalRestore'] = Replace-Once $entry 'ClientJournalRestore previous;' `
        'pendingTeleporterJournalPosition = null; ClientJournalRestore previous;'
}
if ($NegativeControl -eq 'repeat-create') {
    $members['HandleDrillRoomEvent'] = Replace-Once $members['HandleDrillRoomEvent'] 'DrillRoomEvent value = DrillRoomWire.Read(packet);' `
        'DrillRoomEvent value = DrillRoomWire.Read(packet); if (value.Sequence <= drillRoomAppliedSequence && value.Operation == DrillRoomOperation.CreepyEye) CreateTeleporterEyeRoom();'
}
if ($NegativeControl -eq 'ack-before-eye-initialization') {
    $tick = Read-Member $rooms 'TickDrillRooms'
    $eyeReplay = @($tick.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -eq 'value.Operation == DrillRoomOperation.CreepyEye'
    })
    if ($eyeReplay.Count -ne 1) { throw 'Eye replay mutation boundary missing or ambiguous.' }
    $original = $eyeReplay[0].ToString()
    $changed = Replace-Once $original `
        'SendWorldPacket(DrillRoomWire.BuildAcknowledgement(drillRoomAppliedSequence, ProtocolRevision), manualPeer);' ';'
    $changed = Replace-Once $changed 'RoomHandler eye = CreateTeleporterEyeRoom();' `
        'SendWorldPacket(DrillRoomWire.BuildAcknowledgement(value.Sequence, ProtocolRevision), manualPeer); RoomHandler eye = CreateTeleporterEyeRoom();'
    $members['TickDrillRooms'] = Replace-Once $members['TickDrillRooms'] $original $changed
}
$header = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;
'@
$generated = $header + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($members.Values -join "`n") + "`n}}`n"
$protocol = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs') 'WireProtocol'
$generated += 'namespace EtgMultiplayer { public static class WireProtocol {' + (Read-Member $protocol 'Magic').ToString() + '}}'
$wire = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerDrillRoomWire.cs'))
if ($NegativeControl -eq 'wire-eye-chest') { $wire = Replace-Once $wire '&& value.ChestId == 0' '&& value.ChestId >= 0' }
$nativeDungeon = Read-Type (Join-Path $DecompiledDirectory 'Dungeonator/Dungeon.cs') 'Dungeon'
$factories = @($nativeDungeon.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'AddRuntimeRoom' -and
    $_.ParameterList.Parameters[0].Type.ToString() -eq 'IntVector2'
})
if ($factories.Count -ne 1) { throw 'Native prefab runtime factory missing or ambiguous.' }
$generated += 'namespace Dungeonator { public partial class Dungeon {' +
    '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' +
    $factories[0].ToString() + '}}'
$nativeItem = Read-Type (Join-Path $DecompiledDirectory 'TeleporterPrototypeItem.cs') 'TeleporterPrototypeItem'
$generated += 'public partial class TeleporterPrototypeItem {' +
    (Read-Member $nativeItem 'HandleCreepyEyeWarp').ToString().Replace('value: true', 'true') + '}'
$nativeEye = Read-Type (Join-Path $DecompiledDirectory 'CreepyEyeController.cs') 'CreepyEyeController'
$eyeMembers = [ordered]@{}
foreach ($name in @('c_TimeBeforeWarp', 'MaxPupilRadius', 'layers', 'poopil', 'baseSprite', 'm_parentRoom',
    'm_alreadyWarpingAutomatically', 'Start', 'HandlePlayerEntered', 'HandleAutowarpOut', 'LateUpdate')) {
    $eyeMembers[$name] = (Read-Member $nativeEye $name).ToString()
}
if ($NegativeControl -eq 'return-without-room') {
    $eyeMembers['HandleAutowarpOut'] = Replace-Once $eyeMembers['HandleAutowarpOut'] `
        'GameManager.Instance.BestActivePlayer.CurrentRoom != m_parentRoom' 'false'
}
if ($NegativeControl -eq 'return-too-early') {
    $eyeMembers['HandleAutowarpOut'] = Replace-Once $eyeMembers['HandleAutowarpOut'] 'new WaitForSeconds(15f)' 'new WaitForSeconds(1f)'
}
if ($NegativeControl -eq 'missing-enter-subscription') {
    $eyeMembers['Start'] = Replace-Once $eyeMembers['Start'] 'm_parentRoom.Entered += HandlePlayerEntered;' ';'
}
$generated += 'public partial class CreepyEyeController {' + ($eyeMembers.Values -join "`n") + '}'

Write-Output "TELEPORTER_EYE_OUTPUT=$output"
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$generatedPath = Join-Path $output 'TeleporterEyeSourceMembers.cs'
$wirePath = Join-Path $output 'TeleporterEyeWire.cs'
$executable = Join-Path $output 'TeleporterEyeTests.exe'
$scratch = @($generatedPath, $wirePath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1063; negativeControl = $NegativeControl
    expectedFailure = $expectedFailures[$NegativeControl]; expectedFailureMatched = $null
    sourceDirectory = $SourceDirectory; decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; realHarmony = $true
    npcJailBoundary = 'CaptureNpcJailRecovery returns null and RestoreNpcJailRecovery is a no-op endpoint; no NPC jail behavior executes.'
    boundary = 'Complete native Dungeon.AddRuntimeRoom(IntVector2,GameObject) executes with the real product installer and Harmony transpiler/postfix; actual first IntVector2 constructor and CellData resize calls are patched. Full native HandleCreepyEyeWarp, CreepyEyeController Start/HandlePlayerEntered/HandleAutowarpOut/LateUpdate execute. Complete product Tick/codec/ACK/history/replay/clear, geometry helpers, TickTeleporterJournalPosition, RestoreTeleporterJournalPosition and CaptureClientJournal execute. AST entry projection preserves original statements through CaptureClientJournalRestore, including try ordering, same-journal dictionary lookup and early returns, new-transaction pending-clear and finally; capture/current/renewable/renew services are endpoints. Actual position block and successful pending installation are separate projections; the full transaction, inventory commit, rollback and ownership services do not execute. ACK projection executes the original receipt dictionary removal, recovery flag and pending journal clearing, without the full handshake. Capture wallet/inventory/vitals and persistence IO are endpoints; capture position selection is real product code. Native room cell stamping, prefab Instantiate, Unity lifecycle scheduling, pathfinding, goop reset, sprites, transport and player warp/teleport are endpoints; fixture invokes real Start after creation and manually resumes IEnumerator after inspecting WaitForSeconds, not wall-clock timing or full PlayerController teleport. Legacy Drill geometry/shape/participant services are stand-ins; shared product ordering, cut, padding and chest state are covered, not the full drill battle. Peer recovery completion is simulated; full recovery handshake/layout barrier/profile7 is not executed or accepted. No Unity, pixel, Steam, real asset or whole recovery acceptance.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($wirePath, $wire, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable", $generatedPath, $wirePath,
        (Join-Path $PSScriptRoot 'TeleporterEyeTests.cs'), (Join-Path $PSScriptRoot 'TeleporterEyeNativeStubs.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $output 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput = [string[]]$testOutput
    [IO.File]::WriteAllLines((Join-Path $output 'test.log'), [string[]]$testOutput, [Text.UTF8Encoding]::new($false))
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0) { throw 'Eye baseline failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $result.expectedFailureMatched = $result.failures.Count -eq 1 -and
            $result.failures[0] -ceq $result.expectedFailure
        if ($result.testExit -ne 1 -or -not $result.expectedFailureMatched) {
            throw "Negative control did not fail its expected business assertion: $($result.expectedFailure)"
        }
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
