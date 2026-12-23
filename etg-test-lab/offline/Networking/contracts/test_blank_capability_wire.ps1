#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) 'src'),
    [string]$OutputDirectory,
    [ValidateSet('none', 'max4hash', 'oldfixedshape', 'duplicate', 'shortretry', 'missing-reflection')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
. (Join-Path $PSScriptRoot '../../World/test_v8_c1_environment_attribution.ps1')
function Read-Type([string]$File, [string]$Class = 'EtgMultiplayerPlugin') {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Get-C1Source $source $File))).GetRoot()
    $types = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Class
    })
    if ($types.Count -ne 1) { throw "Missing unique class ${File}::$Class" }
    return $types[0]
}
function Read-Member($Type, [string]$Name) {
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Missing unique member $Name" }
    return $members[0]
}
function Mutate([string]$Text, [string]$Anchor, [string]$Replacement) {
    if ([regex]::Matches($Text, [regex]::Escape($Anchor)).Count -ne 1) {
        throw 'Mutation anchor missing or ambiguous; not negative-control evidence.'
    }
    return $Text.Replace($Anchor, $Replacement)
}
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1432; sourceDirectory = $source; negativeControl = $NegativeControl
    compileExit = $null; testExit = $null; mutations = @()
    cases = 0; failures = @(); executionErrors = @(); cleanup = 'NOT_RUN'; nativeUnityExecution = $false
    networkExecution = $false; window = 'NOT_USED'; members = @()
    boundary = 'Real Collect/Resolve/BlankEffectSpec, Build/Write/Read, Begin/Tick requests, BlankPayloadHash, request/relay handlers, queue, host/client execution orchestration and ACK byte consumers. Complete protocol and reliable receiver compile unchanged. IsCompletePacket projects the actual initial guard and MsgBlankUsed/MsgBlankAck switch sections. Existing ACK scaffolding supplies peer/time/budget/log endpoints; its fake inventory, capability and effect members are excluded. Synthetic inventory/database retain IDs and object references. ExecuteBlankEffect only records calls and capability references. No native Gold basic/bonus damage, radial wrapper/context, modifiers, statuses, Harmony, Unity, transport dispatcher or game execution. No hash/manifest identity receipts.'
}

try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    $specifications = [ordered]@{
        'EtgMultiplayerBlanks.cs' = @(
            'MsgBlankUsed', 'MsgBlankAck', 'BlankDatagramSize', 'BlankCapabilityRevisionOffset', 'BlankCapabilityCountOffset',
            'BlankCapabilityIdsOffset', 'BlankAckDatagramSize', 'BlankFlagSilent', 'BlankFlagBreaksWalls',
            'BlankFlagBreaksObjects', 'BlankFlagRelay', 'BlankFlagReflectsBullets', 'BlankAckRejected', 'BlankAckAccepted', 'BlankAckExecuted',
            'BlankReasonNone', 'BlankReasonBusy', 'BlankReasonStale', 'BlankReasonInvalid', 'PendingBlankCapacity',
            'BlankRequestsPerConnection', 'BlankRequestRetryInterval', 'BlankRequestDeadline', 'BlankReplayExpiry',
            'BlankRelayRetransmits', 'BlankRelayRetransmitInterval', 'PendingBlankRequest', 'blankPendingRequests',
            'PendingBlankReplay', 'pendingBlankReplays', 'blankStreams', 'BlankNamespace', 'BlankReceiverFor',
            'BlankRelayReceiver', 'NormalizedBlankFloor', 'BlankPayloadHash', 'HandleBlankUsed', 'HandleBlankRelay',
            'environmentAttribution', 'BlankEffectOutcome', 'ExecuteDeferredBlank', 'blanksBroadcastReceived', 'blankRequestsBySlot', 'blankReplays', 'replayingBlank',
            'blankRequestsSent', 'blankCapabilitySent', 'blankCapabilityItems', 'blankCapabilityLast',
            'blankRequestsAccepted', 'blankQueueRejects', 'blankExecutions', 'blankReplaySkips', 'blankAckReserveRefusals',
            'blankStaleGenerationRejects', 'blankTransactionCounter', 'blankLastExecutedTxn', 'blankLastTxnExecutions',
            'blankExecutionCounts', 'blankExecutionOrder', 'blankLastReplayedSeq', 'blankLastSeqReplays', 'blankServiceAt',
            'blankCausalOrderDeferrals', 'BlankRelayGapGrace', 'blankRelayGapSince', 'blankRelayGapSeq',
            'blankRelayGapsAbandoned', 'blankRelayOwnEchoes', 'worldReplayOrigin', 'WorldReplayOriginContextCore', 'currentEnvelopeBinding', 'TickBlankRelayGap',
            'BlankIsCausalHead', 'AbortBlankTxn', 'BlankRelay', 'blankRelays', 'BeginBlankRequest',
            'lastBlankRequestPacket', 'TickBlankRequests', 'HandleBlankAck', 'DescribeBlank', 'FindPeerBySlot',
            'SendBlankAck', 'BroadcastBlankRelay', 'BuildBlankDatagram', 'WriteBlankCapability', 'ReadBlankCapability',
            'TickDeferredBlanks', 'ExecuteHostBlank', 'ExecuteClientBlankReplay',
            'BlankWireBits', 'blankAckPacket', 'BlankFlagBossManual', 'WriteBlankBossMarker', 'ReadBlankBossMarker',
            'ResolveBlankBossCapPlayer', 'RecordHostBlankBossCapUse', 'IsCurrentBlankOwner', 'BlankBaselineMarker',
            'BlankAudience', 'blankAudience', 'blankServiceOrder', 'blankHostGapsAbandoned', 'TickHostBlankGaps',
            'ResetBlankRelayGap', 'blankRequestBinding', 'blankRequestSession', 'EnsureBlankRequestNamespace')
        'EtgMultiplayerSessionAuthorityAccess.cs' = @('localOriginBinding')
        'EtgMultiplayerSession.cs' = @('sessionAdmission')
        'EtgMultiplayerModNetworkHeartbeat.cs' = @('IsClient', 'SetManualPeer', 'ClearManualPeer')
        'EtgMultiplayerCombat.cs' = @('effectAttributionState', 'applyingEffectAttributionSlot',
            'BeginEffectAttributionScope', 'EndEffectAttributionScope')
        'EtgMultiplayerFreezeHits.cs' = @('freezeHitAttribution')
    }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($file in $specifications.Keys) {
        $type = Read-Type $file
        if ($file -eq 'EtgMultiplayerBlanks.cs') {
            foreach ($kind in 'uint','int','float') {
                $writer = @($type.Members | Where-Object {
                    $_.Identifier.ValueText -ceq 'WriteBlankBits' -and
                    ($_.ParameterList.Parameters.Type -join ',') -ceq "byte[],int,$kind"
                })
                if ($writer.Count -ne 1) { throw "Missing unique WriteBlankBits(byte[],int,$kind)" }
                $declarations.Add($writer[0].ToString())
                $result.members += "${file}::WriteBlankBits(byte[],int,$kind)"
            }
        }
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($name in $specifications[$file]) {
            $member = Read-Member $type $name
            if (-not $seen.Add($member.SpanStart)) { continue }
            # Project the declaration without surrounding partial-file #if/#endif directives.
            $text = $member.ToString()
            if ($NegativeControl -eq 'missing-reflection' -and $name -eq 'BuildBlankDatagram') {
                $text = Mutate $text 'if (reflectsBullets) flags |= BlankFlagReflectsBullets;' ''
                $result.mutations += "${file}::$name"
            }
            if ($NegativeControl -eq 'max4hash' -and $name -eq 'BlankPayloadHash') {
                $text = Mutate $text '(packet.Length - BlankCapabilityIdsOffset) / 4' '(BlankDatagramSize - BlankCapabilityIdsOffset) / 4'
                $result.mutations += "${file}::$name"
            }
            if ($NegativeControl -eq 'shortretry' -and $name -eq 'TickBlankRequests') {
                $text = Mutate $text 'SendWorldPacket(pending.packet, manualPeer);' 'byte[] truncated = new byte[Math.Min(52, pending.packet.Length)]; Array.Copy(pending.packet, truncated, truncated.Length); SendWorldPacket(truncated, manualPeer);'
                $result.mutations += "${file}::$name"
            }
            $declarations.Add($text)
            $result.members += "${file}::$name"
        }
    }
    $file = 'EtgMultiplayerEffectProfiles.cs'
    $profiles = Read-Type $file 'BlankEffectProfiles'
    $profileCode = $profiles.ToString()
    foreach ($name in 'BlankCapabilitySlots','BlankEffectSpec','CollectBlankCapabilityIds','ResolveBlankCapability') {
        $member = Read-Member $profiles $name
        $result.members += "${file}::$name"
        if ($NegativeControl -eq 'duplicate' -and $name -eq 'CollectBlankCapabilityIds') {
            $text = $member.ToString()
            $changed = Mutate $text 'ids.Add(item.PickupObjectId);' 'if (!ids.Contains(item.PickupObjectId)) ids.Add(item.PickupObjectId);'
            $profileCode = Mutate $profileCode $text $changed
            $result.mutations += "${file}::$name"
        }
    }
    $gates = & (Join-Path $PSScriptRoot '../test_r7_blanks_sync.ps1') -ProjectPacketGates -ProjectionSourceDirectory $source
    $packetShape = $gates.Members + 'private static bool IsCompletePacket(byte[] data) {' + $gates.Guard +
        'switch (data[4]) {' + $gates.Whole + ' default: return false; }}'
    $result.packetLayout = $gates.Layout
    if ($NegativeControl -eq 'oldfixedshape') {
        if ($gates.Layout -eq 'legacy') {
            $packetShape = Mutate $packetShape 'data.Length == Math.Max(BlankDatagramSize, BlankCapabilityIdsOffset + data[BlankCapabilityCountOffset] * 4)' 'data.Length == BlankDatagramSize'
        } else {
            $anchor = [regex]::Matches($packetShape, 'length == Math\.Max\(BlankDatagramSize,\s*BlankCapabilityIdsOffset \+ data\[offset \+ BlankCapabilityCountOffset\] \* 4\)')
            if ($anchor.Count -ne 1) { throw 'Domain shape mutation anchor missing or ambiguous.' }
            $packetShape = Mutate $packetShape $anchor[0].Value 'length == BlankDatagramSize'
        }
        $result.mutations += "$($gates.Layout)::MsgBlankUsed"
    }
    $declarations.Add($packetShape)
    if ($NegativeControl -ne 'none' -and $result.mutations.Count -ne 1) { throw 'Expected exactly one product mutation.' }
    $scaffoldPath = Join-Path $PSScriptRoot '../../../contracts/fixtures/BlankDuplicateAckNativeStubs.cs'
    $scaffold = [IO.File]::ReadAllText($scaffoldPath)
    $scaffoldRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($scaffold).GetRoot()
    $excludedTypes = @('PlayerController', 'GameManager', 'Mathf', 'BlankEffectProfiles')
    $excludedMethods = @('ReadBlankCapability', 'ExecuteBlankEffect', 'SendWorldPacket')
    $excluded = @($scaffoldRoot.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -cin $excludedTypes) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -cin $excludedMethods)
    })
    if ($excluded.Count -ne $excludedTypes.Count + $excludedMethods.Count) { throw 'ACK scaffold exclusions missing or ambiguous.' }
    foreach ($node in ($excluded | Sort-Object SpanStart -Descending)) {
        $scaffold = $scaffold.Remove($node.SpanStart, $node.Span.Length)
    }
    $result.scaffoldExcluded = @($excluded | ForEach-Object { $_.Identifier.ValueText })
    $test = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../support/BlankCapabilityWireTests.cs'))
    foreach ($role in 'host','client') {
        $binding = if ($role -eq 'host') { 'exchange.client.localOriginBinding' } else { 'exchange.peer.originBinding' }
        $test = Mutate $test "exchange.$role.currentEnvelopeBinding = $binding;" "exchange.$role.worldReplayOrigin.AdmitWorldEnvelope($binding);"
        $test = Mutate $test "exchange.$role.currentEnvelopeBinding = 0;" "exchange.$role.worldReplayOrigin.RestoreRecoveryEnvelope(0);"
    }
    $code = 'using System; using System.Collections.Generic; using System.Runtime.InteropServices; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        ($declarations -join [Environment]::NewLine) + '}' + $profileCode + '}'
    $texts = @($code, $scaffold, $test, [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../support/CompatConsumableTypes.cs')))
    foreach ($name in 'CompatPickups','CompatWireMap','CompatCatalogHello','Protocol','ReliableStream','EnvironmentAttributionCore','EffectAttributionState','SessionAdmissionTransitionsCore') {
        $texts += [IO.File]::ReadAllText((Get-C1Source $source "EtgMultiplayer$name.cs"))
    }
    $texts += 'namespace EtgMultiplayer { internal sealed class FlippableCover {} ' + (Read-Type 'EtgMultiplayerFreezeHits.cs' 'FreezeHitAttributionSlotCore').ToString() + '}'
    $assembly = New-C1Assembly $texts -Main 'BlankCapabilityWireMain'
    $result.compileExit = 0
    $survey = [IO.File]::ReadAllText((Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) 'docs/current/gun-sync-discovery-20261017/resource-verification.json')) | ConvertFrom-Json
    $stock = ($survey.database.entries | Where-Object { $_.class -and $_.class -ne 'null' -and $_.index -gt 0 } | Sort-Object index | ForEach-Object { $_.index }) -join ','
    $run = Invoke-C1Main $assembly @($stock)
    $testLog = $run.stdout -split '\r?\n'
    $result.testExit = $run.exitCode
    $testLog | Write-Output
    $result.cases = @($testLog | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testLog | Where-Object { $_ -match '^FAIL ' })
    $result.executionErrors = @($testLog | Where-Object { $_ -match '^ERROR ' })
    $summary = @($testLog | Where-Object { $_ -match '^BLANK-CAPABILITY-WIRE cases=(\d+) failures=(\d+) errors=(\d+)$' })
    if ($summary.Count -ne 1 -or $result.executionErrors.Count) { throw 'Missing complete summary or unexpected fixture exception.' }
    $null = $summary[0] -match 'cases=(\d+) failures=(\d+) errors=(\d+)'
    if ([int]$Matches[1] -ne 27 -or $result.cases -ne 27 -or [int]$Matches[2] -ne $result.failures.Count -or [int]$Matches[3] -ne 0) {
        throw 'Summary/count mismatch.'
    }
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures.Count) { throw 'Positive behavioral counterexample.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $expected = switch ($NegativeControl) {
            'missing-reflection' { @('reflection-flag-roundtrip') }
            'max4hash' { @('fifth-id-conflict-accepted', 'sixth-id-conflict-accepted', 'fifth-id-conflict-executed', 'sixth-id-conflict-executed') }
            'oldfixedshape' { @('six-id-roundtrip', 'maximum-255-roundtrip', 'declared-count-mismatch') }
            'duplicate' { @('repeated-id-roundtrip') }
            'shortretry' { @('lost-ack-six-full-retry', 'lost-ack-255-full-retry') }
        }
        if ($result.testExit -ne 1) { throw 'Negative control requires business exit 1.' }
        foreach ($name in $expected) {
            if (@($result.failures | Where-Object { $_.StartsWith("FAIL $name ", [StringComparison]::Ordinal) }).Count -ne 1) {
                throw "Target counterexample missing: $name"
            }
        }
        $result.expectedFailures = @($expected)
        $result.status = 'EXPECTED_BEHAVIOR_FAILURE'
    }
} catch {
    $result.status = 'FAIL'; $result.error = $_.Exception.Message
    throw
}
