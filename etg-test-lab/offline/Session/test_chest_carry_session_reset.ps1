#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'),
    [string]$OutputDirectory,
    [ValidateSet('none', 'skip-leave', 'skip-start', 'keep-registry', 'keep-order',
        'keep-resolved-tokens', 'keep-resolved-order', 'keep-packets', 'keep-packet-order', 'floor-clears-host')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
. (Join-Path $PSScriptRoot '../World/test_v8_c1_environment_attribution.ps1')
function Read-Type([string]$Path, [string]$Class = 'EtgMultiplayerPlugin') {
    $text = if ([IO.Path]::GetFileName($Path) -eq 'EtgMultiplayerEnvironment.cs') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $SourceDirectory -Domain Environment
    } else { [IO.File]::ReadAllText((Get-C1Source $SourceDirectory ([IO.Path]::GetFileName($Path)))) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $Class
    })
    if ($types.Count -ne 1) { throw "Product type missing or ambiguous: ${Path}::$Class" }
    return $types[0]
}
function Read-Member($Type, [string]$Name, [string]$Signature = '') {
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($Signature) {
        $members = @($members | Where-Object { ($_.ParameterList.Parameters.Type -join ',') -ceq $Signature })
    }
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name $Signature" }
    return $members[0]
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) {
        throw "Mutation target missing or ambiguous: $Before"
    }
    return $Text.Replace($Before, $After)
}
function Clear-Projection($Method, [string[]]$Expressions) {
    $statements = @($Method.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.Expression.ToString() -cin $Expressions
    })
    if ($statements.Count -ne $Expressions.Count) { throw "Cleanup projection changed: $($Method.Identifier.ValueText)" }
    return 'private void ' + $Method.Identifier.ValueText + '() {' +
        (($statements | ForEach-Object { $_.ToString() }) -join "`n") + '}'
}

$environmentType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerEnvironment.cs')
$modType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerModSessionFloorBridge.cs')
$environmentNames = @(
    'EnvironmentState', 'ComputeEnvironmentId', 'PublishEnvironmentState', 'BuildEnvironmentStatePacket', 'HandleEnvironmentState',
    'TryReplayEnvironmentState', 'EnvironmentReplayAllowed', 'DeferEnvironmentReplay',
    'EnvironmentReplayEpisodeExhausted', 'EnvironmentReplayEpisodeClear', 'ClearPendingEnvironmentReplay', 'DiscardExpiredTrapReplay',
    'DrainEnvironmentReplays', 'ChestOpenPrefix', 'ChestOpenPostfix', 'OpenChestForClient',
    'RemoteChestAcquisition', 'remoteChestAcquisitions',
    'TryReplayChestOpen', 'EnvironmentRequestAnswersWithoutWork', 'ReplyEnvironmentTerminalState',
    'ApplyEnvironmentRequest', 'MajorBreakPrefix', 'MajorBreakPostfix', 'ClampMajorBreakDirection',
    'environmentState', 'EnvironmentLedger', 'EnvironmentDue', 'EnvironmentAppliedReceipt',
    'ClientEnvironmentRequest', 'PendingEnvironmentRequest', 'HostEnvironmentQueue', 'FrozenEnvironmentId',
    'ChestKeyEscrow', 'EnvironmentSendBurst', 'PendingEnvironmentSendsCapacity', 'EnvironmentSnapshotReplayMaxBackoffSeconds',
    'EnvironmentSourceState', 'EnvironmentSourceHostRequest', 'EnvironmentReplaysPerFrame', 'ResetEnvironmentScanBudget',
    'EnvironmentReplayDrainPerFrame', 'EnvironmentId', 'FrozenEnvironmentIdOf', 'FreezeEnvironmentId',
    'EnvironmentFrozenIdCapacity', 'TableId',
    'ConfirmEnvironmentApplied', 'EnvironmentPedestal', 'ChestFuseDuration', 'ChestRejectReason', 'ChestRequestConnectionReady',
    'ChestEnd', 'ChestEndFor', 'ChestLedgerEnd', 'CurrentChestEnd', 'ChestTerminalView', 'ResolveChestIdAlias',
    'ResolveAuthoritativeChest', 'LogChestDiagThrottled', 'HasVisibleLockAnimator', 'FixedRatChestPiece', 'ChestBecameMimic',
    'ReplayRetiredChestCarry', 'TryReplayBrokenChest', 'TryReplayBrokenMajor', 'ChestBreakOverride', 'ChestBreakAnimation',
    'ChestClip', 'ChestView', 'StopChestIdle', 'TrackChestEnd', 'RepairChestView', 'trapIndexRefreshAt',
    'IsExcludedMajorBreakable', 'IsExcludedMajorEnvironmentView', 'IsReplicaOrConvertedPedestal', 'ShouldExcludeMajorEnvironmentSync'
)
# Preserve both the nested EnvironmentState type and the environmentState owner field.
$members = [Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
foreach ($name in $environmentNames) { $members[$name] = (Read-Member $environmentType $name).ToString() }
# The full EnvironmentState source below owns its private receipt storage. Give it the
# production peer type/fields it consumes, alongside the fields exercised by chest carry.
$peer = Read-Type 'EtgMultiplayerModNetworkHeartbeat.cs' 'Peer'
$peerFields = foreach ($name in 'assignedSlot','loadedFloor','handle','environmentLedger','originBinding',
    'admissionAttempt','recoveryRequired','hostResumeRequired') { (Read-Member $peer $name).ToString() }
$members['Peer'] = $peer.ToString().Substring(0,$peer.OpenBraceToken.Span.End - $peer.SpanStart) +
    ($peerFields -join [Environment]::NewLine) + '}'
# Project only the plugin compatibility members whose production implementations moved to TrapAndFuseRules.
$trapRules = Read-Type 'EtgMultiplayerTrapAndFuseRules.cs' 'TrapAndFuseRules'
foreach ($rule in $trapRules.Members) {
    $name = if ($rule -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        $rule.Declaration.Variables[0].Identifier.ValueText
    } else { $rule.Identifier.ValueText }
    $members[$name] = (Read-Member $environmentType $name).ToString()
}
$members['IsReceiptTerminal'] = (Read-Member $environmentType 'IsReceiptTerminal' 'byte,byte').ToString()
# Keep the full replay dispatcher. Unrelated native scenes must never execute in a carry test.
foreach ($name in @(
    'FindFlamePipe', 'TryBurstFlamePipe', 'FindBrazier', 'ApplyBrazierBreak', 'ApplyBrazierFlip',
    'FindAlarmMushroom', 'TryReplayAlarmMushroomVisuals', 'FindSimpleSecretSwitch', 'ApplySimpleSecretSwitch',
    'FindInteractableDoor', 'ApplyInteractableDoor', 'FindComplexSecretTrigger', 'ApplyComplexSecretTrigger',
    'FindBabyDragunJail', 'ApplyBabyDragunJailState', 'FindInvisibleBridge', 'ApplyClientInvisibleBridge',
    'FindGungeonEgg', 'TryReplayGungeonEggHatch', 'TryReplayChestMimicTransformed', 'TryReplayPedestalMimicTransformed',
    'IsDrillInProgress', 'PrepareRatChestBeforeClientOpen', 'SendChestAcquisition')) {
    $method = Read-Member $environmentType $name
    $members[$name] = $method.ToString().Substring(0, $method.Body.SpanStart - $method.SpanStart) +
        '{ throw new NotSupportedException("' + $name + ' is outside the carry fixture."); }'
}
$project = [ordered]@{
    SessionAuthorityAccess = 'sessionAuthority','mySlot','sessionEpoch','wireSessionId','wireAdmission','runIdentityHello','runId'
    ModNetworkHeartbeat = 'connectionState','link'
    Mod = 'NextSessionEpoch','peerFloorMismatchSince','sessionFloorFollow','hostSeed','MaxPeers'
    ChallengeRoomTransport = 'sendFlow','stateCoalescer'
    PersonalGunSelect = 'personalGunSelectSources'
    GhostEquipment = 'hostCommittedRecoveryJournals'
    Blanks = 'gameplayRunBranchIdentity','runBranchId'
    Floors = 'floorArrival','FloorWindowState'
    WorldLoot = 'pendingRatChests','convertedBossPedestals'
    Pedestal = 'replicaPedestals'
    ChestMimicPassives = 'ChestIsMimicField'
    SharedKeys = 'SharedKeyTarget'
    FoyerLobby = 'lobbyReadiness','lobbyDifficulty','lobbyReadyPending'
    GunslingerRelay = 'gunslingerRelayStarting','gunslingerRelayRules'
    DifficultyScaling = 'checkpointCodecAndState','runFloorDifficulty','lockedRunDifficultyRules','activeFloorDifficultyRules',
        'pendingFloorDiffEpoch','hasPendingFloorDifficulty','hasLockedFloorDifficulty',
        'CountAuthoritativeFloorParticipants','LockOrGetFloorDifficulty','ClearPendingFloorDifficulty'
}
foreach ($file in $project.Keys) {
    $text = [IO.File]::ReadAllText((Get-C1Source $SourceDirectory "EtgMultiplayer$file.cs"))
    $members[$file] = (Get-C1Members $text $project[$file]) -join [Environment]::NewLine
}
# Only the coalescer field participates in a session reset; keep its live owner and forwarding property.
$coalesceState=Read-Type 'EtgMultiplayerModSendCoalesce.cs' 'State'
$members['SendCoalesceFlow']='private static class SendCoalesceFlow { internal sealed class State {' +
    (Read-Member $coalesceState 'stateCoalescer').ToString() +
    (Read-Member $coalesceState 'broadcastSends').ToString() +
    (Read-Member $coalesceState 'State').ToString() + '} }'
$difficulty = Read-Type 'EtgMultiplayerDifficultyScaling.cs'
# Only these lifecycle operations are in the carry boundary; keep their actual storage and bodies.
$branchType = Read-Type 'EtgMultiplayerBlanks.cs' 'GameplayRunBranchIdentityCore'
$branchBody = foreach ($member in 'runBranchId','Snapshot','Clear') { (Read-Member $branchType $member).ToString() }
$members['GameplayRunBranchIdentityCore'] = 'private sealed class GameplayRunBranchIdentityCore {' + ($branchBody -join "`n") + '}'
foreach ($sig in 'int','int,RunDifficultyRules') {
    $members["lock:$sig"] = (Read-Member $difficulty 'LockRunDifficultyOnSessionStart' $sig).ToString()
}
$floors = Read-Type 'EtgMultiplayerFloors.cs'
foreach ($name in 'GameplayRunId','FloorsWireBits','CopyFloorsWire') {
    $members[$name] = (Read-Member $floors $name).ToString()
}
$members['WriteFloorsWire'] = (Read-Member $floors 'WriteFloorsWire' 'byte[],int,uint').ToString()
foreach ($name in @('StartSession', 'ResetLocalSessionState')) {
    $members[$name] = (Read-Member $modType $name).ToString()
}
$members['ClearEnemies'] = Clear-Projection (Read-Member (Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerModEnemyLifecycle.cs')) 'ClearEnemies') @('ClearEnvironmentState()')
$members['ClearEnvironmentState'] = Clear-Projection (Read-Member $environmentType 'ClearEnvironmentState') @(
    'ClearChestCarrySources()', 'environmentState.environmentStates.Clear()'
)
$curseType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerCursePots.cs')
$members['EnvironmentCursePot'] = (Read-Member $curseType 'EnvironmentCursePot').ToString()
$birthType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerBossRewardChest.cs')
$members['BossRewardChestPacketSize'] = (Read-Member $birthType 'BossRewardChestPacketSize').ToString()
$shrineRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Get-C1Source $SourceDirectory 'EtgMultiplayerShrineRules.cs'))).GetRoot()
$birthResult = @($shrineRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'ShrineChestResult'
})
if ($birthResult.Count -ne 1) { throw 'SHRINE_CHEST_RESULT_SHAPE' }
$carrySource = [IO.File]::ReadAllText((Get-C1Source $SourceDirectory 'EtgMultiplayerChestCarrySource.cs'))
$mutations = @{
    'skip-leave' = @('ResetLocalSessionState', 'ClearHostChestCarries();', ';', 'leave clears host registry')
    'skip-start' = @('StartSession', 'ClearHostChestCarries();', ';', 'start clears host registry')
    'keep-registry' = @('', 'hostChestCarries.Clear();', ';', 'leave clears host registry')
    'keep-order' = @('', 'hostChestCarryOrder.Clear();', ';', 'leave clears host registry order')
    'keep-resolved-tokens' = @('', 'hostCarryResolvedTokens.Clear();', ';', 'leave clears resolved tokens')
    'keep-resolved-order' = @('', 'hostCarryResolvedOrder.Clear();', ';', 'leave clears resolved token order')
    'keep-packets' = @('', 'hostCarryResolvePackets.Clear();', ';', 'leave clears resolve packets')
    'keep-packet-order' = @('', 'hostCarryResolvePacketOrder.Clear();', ';', 'leave clears resolve packet order')
    'floor-clears-host' = @('', 'private void ClearChestCarrySources()',
        "private void ClearChestCarrySources() { ClearHostChestCarries(); ClearChestCarrySourcesCore(); }`n        private void ClearChestCarrySourcesCore()",
        'ordinary floor clear retains local and remote registrations')
}
$expectedFailure = ''
if ($NegativeControl -ne 'none') {
    $mutation = $mutations[$NegativeControl]
    $expectedFailure = $mutation[3]
    if ($mutation[0]) {
        $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
    } else {
        $carrySource = Replace-Once $carrySource $mutation[1] $mutation[2]
    }
}
$fixture = Replace-Once ([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../World/ChestSourceRetirementTests.cs'))) `
    'public class GameManager' 'public partial class GameManager'
$fixture = Replace-Once $fixture 'private const int MaxPeers = 3, EnvironmentPacketSize' 'private const int EnvironmentPacketSize'
# The shared session harness predates ConnectionStateCore. Use its production enum and link accessor.
$session = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ChestCarrySessionResetTests.cs'))
$session = Replace-Once $session 'private enum LinkState { Idle, Listening }' ''
$session = Replace-Once $session 'private LinkState link;' ''
$session = Replace-Once $session 'private int hostSeed;' ''
$session = Replace-Once $session 'private Guid runId, runBranchId;' ''
$types = foreach ($name in 'ChannelId','SendResult','DeliveryKind','TransportSendPolicy','SteamSocketSend','IReadySendBatch') {
    (Read-Type 'EtgMultiplayerTransport.cs' $name).ToString()
}
foreach ($name in 'CompatCustomChest','CompatChestReconnect') {
    $wire = Read-Type "EtgMultiplayer$name.cs" "${name}Wire"
    $types += "internal static class ${name}Wire {" + (Read-Member $wire 'Header').ToString() +
        (Read-Member $wire 'EnvironmentKind').ToString() + '}'
}
$checkpointType = Read-Type 'EtgMultiplayerHostCheckpointState.cs' 'HostCheckpointCodecAndState'
$checkpointMembers = foreach ($member in 'runFloorDifficulty','RunFloorDifficulty','LockRun','ClearPendingFloor','TrySelectFloor','FreezeFloor') {
    (Read-Member $checkpointType $member).ToString()
}
$types += 'internal sealed class HostCheckpointCodecAndState {' + ($checkpointMembers -join "`n") + '}'
$types += (Read-Type 'EtgMultiplayerDifficultyRun.cs' 'RunFloorDifficultySelectionCore').ToString()
$types += (Read-Type 'EtgMultiplayerDifficultyRun.cs' 'RunFloorDifficultySelection').ToString()
$api = Read-Type 'EtgMultiplayerCompatCustomChest.cs' 'CompatApi'
$types += 'public static partial class CompatApi {' + (Read-Member $api 'ICustomChestAdapter').ToString() +
    (Read-Member $api 'CustomChestAdapters').ToString() + '}'
$types += (Read-Type 'EtgMultiplayerCompatCustomChest.cs' 'CompatCustomChestAdapters').ToString()
$generated = (
    "using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; using Dungeonator; using HarmonyLib; using EtgMultiplayerMod;`n" +
    "namespace EtgMultiplayer {`n" + ($types -join "`n") + "`n}`n" +
    "namespace EtgMultiplayer {`n" + $birthResult[0].ToFullString() + "`npublic partial class EtgMultiplayerPlugin {`n" +
    ($members.Values -join "`n") + "`n} }`n")
$texts = @($fixture,$generated,$carrySource,$session)
foreach ($name in @('ChestCarry', 'ChestCarryWire', 'TransactionLedger', 'Protocol', 'ReliableStream', 'TorchWire',
    'LobbyRules', 'ProjectileWire', 'PacketSlice', 'EnvironmentAttributionCore', 'EnvironmentState', 'EnvironmentRefactorRules',
    'EnvTransactionCursor', 'TrapAndFuseRules', 'PersonalLootDedupRules', 'SessionAuthorityCore', 'ConnectionStateCore',
    'ChestCarryFloorPlanCore','SessionFloorFollowStateCore','RunIdentityHelloStateCore','FloorArrivalHandoffCore','LobbyReadinessCore',
    'WireSessionAdmissionIdentityCore','StateCoalesce', 'TransportPolicy', 'DifficultyRules', 'SharedKeysCore', 'DoorLockWire')) {
    $texts += [IO.File]::ReadAllText((Get-C1Source $SourceDirectory ('EtgMultiplayer' + $name + '.cs')))
}
$plan = Read-Type 'EtgMultiplayerChestCarryFloorPlanCore.cs' 'ChestCarryFloorPlanCore'
if ($plan.Parent.Kind() -ne 'NamespaceDeclaration' -or $plan.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $plan.Modifiers.ToString() -cne 'internal sealed') { throw 'Chest carry floor plan must be a namespace-level internal sealed class' }
$assembly = New-C1Assembly $texts -Main 'EtgMultiplayer.ChestCarrySessionResetEntry'
$compileExit = 0
$run = Invoke-C1Main $assembly
$executionOutput = $run.stdout -split '\r?\n'
$executionExit = $run.exitCode
$executionOutput | Write-Output
$verdict = [regex]::Match(($executionOutput -join "`n"), 'CHEST_SESSION checks=(\d+) failures=(\d+)')
$passed = $compileExit -eq 0 -and $verdict.Success -and $executionExit -eq 0
if ($NegativeControl -ne 'none') {
    $passed = $compileExit -eq 0 -and $verdict.Success -and $executionExit -eq 1 -and
        $executionOutput -ccontains ('FAIL ' + $expectedFailure)
}
$result = [ordered]@{
    issue = 1191
    sourceDirectory = $SourceDirectory
    negativeControl = $NegativeControl
    compilerExit = $compileExit
    compilerOutput = @($compileOutput | ForEach-Object { "$_" })
    executionExit = $executionExit
    checks = $(if ($verdict.Success) { [int]$verdict.Groups[1].Value } else { $null })
    failures = $(if ($verdict.Success) { [int]$verdict.Groups[2].Value } else { $null })
    output = @($executionOutput | ForEach-Object { "$_" })
    expectedFailure = $expectedFailure
    passed = $passed
    nativeExecuted = $false
    window = 'NOT_USED'
    bossBirthBoundary = 'Birth replay rejects birth-bearing states; spawning query is a false endpoint for non-Boss cases. No boss reward birth acceptance.'
    boundary = 'Full StartSession and ResetLocalSessionState execute with unrelated session, recovery, combat, NPC, seed and game services as explicit endpoints. Complete ChestCarry/ChestCarrySource, wire and ledger product files execute. SessionAuthorityCore, ConnectionStateCore and the production environment ledger back the fixture. In memory GameManager is made partial and the old link field/enum are replaced with the production accessor and enum. Unrelated native scene endpoints throw if used; this entry runs the session checks, not ChestSourceRetirementTests.Main. Named AST projections retain ClearEnemies -> ClearEnvironmentState -> ClearChestCarrySources plus environmentStates.Clear; no other world cleanup executes. Real product registration and plan methods create local/remote carries and placement histories, then exercise leave, ordinary/native-restart starts, a higher new-run floor, reused remote tokens and ordinary next-floor consumption/resend. Inventory/scene lifetime, Unity, native restart/restore, transport, Steam, Wwise and complete recovery are not accepted. Negative controls modify only generated members/source; compile failures and missing named behavioral failures never count as caught controls.'
}
$result | ConvertTo-Json -Depth 5
if ($compileExit -ne 0 -or -not $verdict.Success) { exit 2 }
if ($passed) { exit 0 }
exit 1
