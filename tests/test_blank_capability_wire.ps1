#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'max4hash', 'oldfixedshape', 'duplicate', 'shortretry', 'missing-reflection')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
function No-Reparse([string]$Path) {
    $cursor = [IO.DirectoryInfo]::new([IO.Path]::GetFullPath($Path))
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($cursor.FullName)"
        }
        $cursor = $cursor.Parent
    }
}
function Read-Type([string]$File, [string]$Class = 'EtgMultiplayerPlugin') {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source $File))).GetRoot()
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
No-Reparse $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    $scratch.Add($path)
    [IO.File]::WriteAllText($path, $Text)
    return $path
}
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1432; sourceDirectory = $source; negativeControl = $NegativeControl
    compileExit = $null; testExit = $null; mutations = @()
    cases = 0; failures = @(); executionErrors = @(); cleanup = 'NOT_RUN'; nativeUnityExecution = $false
    networkExecution = $false; window = 'NOT_USED'; members = @()
    boundary = 'Real Collect/Resolve/BlankEffectSpec, Build/Write/Read, Begin/Tick requests, BlankPayloadHash, request/relay handlers, queue, host/client execution orchestration and ACK byte consumers. Complete protocol and reliable receiver compile unchanged. IsCompletePacket projects the actual initial guard and MsgBlankUsed/MsgBlankAck switch sections. Existing ACK scaffolding supplies peer/time/budget/log endpoints; its fake inventory, capability and effect members are excluded. Synthetic inventory/database retain IDs and object references. ExecuteBlankEffect only records calls and capability references. No native Gold basic/bonus damage, radial wrapper/context, modifiers, statuses, Harmony, Unity, transport dispatcher or game execution. No hash/manifest identity receipts.'
}
Write-Output "BLANK_WIRE_OUTPUT=$output"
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
            'environmentActorSlot', 'environmentActorExpiresAt', 'blanksBroadcastReceived', 'blankRequestsBySlot', 'blankReplays', 'replayingBlank',
            'blankRequestsSent', 'blankCapabilitySent', 'blankCapabilityItems', 'blankCapabilityLast',
            'blankRequestsAccepted', 'blankQueueRejects', 'blankExecutions', 'blankReplaySkips', 'blankAckReserveRefusals',
            'blankStaleGenerationRejects', 'blankTransactionCounter', 'blankLastExecutedTxn', 'blankLastTxnExecutions',
            'blankExecutionCounts', 'blankExecutionOrder', 'blankLastReplayedSeq', 'blankLastSeqReplays', 'blankServiceAt',
            'blankCausalOrderDeferrals', 'BlankRelayGapGrace', 'blankRelayGapSince', 'blankRelayGapSeq',
            'blankRelayGapsAbandoned', 'blankRelayOwnEchoes', 'currentEnvelopeBinding', 'TickBlankRelayGap',
            'BlankIsCausalHead', 'AbortBlankTxn', 'BlankRelay', 'blankRelays', 'BeginBlankRequest',
            'lastBlankRequestPacket', 'TickBlankRequests', 'HandleBlankAck', 'DescribeBlank', 'FindPeerBySlot',
            'SendBlankAck', 'BroadcastBlankRelay', 'BuildBlankDatagram', 'WriteBlankCapability', 'ReadBlankCapability',
            'TickDeferredBlanks', 'ExecuteHostBlank', 'ExecuteClientBlankReplay')
        'EtgMultiplayerModNetworkHeartbeat.cs' = @('IsClient', 'SetManualPeer', 'ClearManualPeer')
        'EtgMultiplayerEffectProfiles.cs' = @('BlankCapabilitySlots', 'BlankEffectSpec', 'CollectBlankCapabilityIds', 'ResolveBlankCapability')
        'EtgMultiplayerCombat.cs' = @('applyingEffectAttributionSlot')
        'EtgMultiplayerFreezeHits.cs' = @('applyingFreezeHitSlot')
    }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($file in $specifications.Keys) {
        $type = Read-Type $file
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($name in $specifications[$file]) {
            $member = Read-Member $type $name
            if (-not $seen.Add($member.SpanStart)) { continue }
            $text = $member.ToFullString()
            if ($NegativeControl -eq 'missing-reflection' -and $name -eq 'BuildBlankDatagram') {
                $text = Mutate $text 'if (reflectsBullets) flags |= BlankFlagReflectsBullets;' ''
                $result.mutations += "${file}::$name"
            }
            if ($NegativeControl -eq 'max4hash' -and $name -eq 'BlankPayloadHash') {
                $text = Mutate $text '(packet.Length - BlankCapabilityIdsOffset) / 4' '(BlankDatagramSize - BlankCapabilityIdsOffset) / 4'
                $result.mutations += "${file}::$name"
            }
            if ($NegativeControl -eq 'duplicate' -and $name -eq 'CollectBlankCapabilityIds') {
                $text = Mutate $text 'ids.Add(item.PickupObjectId);' 'if (!ids.Contains(item.PickupObjectId)) ids.Add(item.PickupObjectId);'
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
    $gates = & (Join-Path $PSScriptRoot 'test_r7_blanks_sync.ps1') -ProjectPacketGates -ProjectionSourceDirectory $source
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
    $scaffoldPath = Join-Path $PSScriptRoot 'BlankDuplicateAckNativeStubs.cs'
    $scaffold = [IO.File]::ReadAllText($scaffoldPath)
    $scaffoldRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($scaffold).GetRoot()
    $excludedTypes = @('PlayerController', 'GameManager', 'Mathf', 'BlankEffectSpec')
    $excludedMethods = @('CollectBlankCapabilityIds', 'ReadBlankCapability', 'ExecuteBlankEffect', 'SendWorldPacket')
    $excluded = @($scaffoldRoot.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -cin $excludedTypes) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -cin $excludedMethods)
    })
    if ($excluded.Count -ne $excludedTypes.Count + $excludedMethods.Count) { throw 'ACK scaffold exclusions missing or ambiguous.' }
    foreach ($node in ($excluded | Sort-Object SpanStart -Descending)) {
        $scaffold = $scaffold.Remove($node.SpanStart, $node.Span.Length)
    }
    $result.scaffoldExcluded = @($excluded | ForEach-Object { $_.Identifier.ValueText })
    $compiled = @(
        (Generated 'BlankWireMembers.cs' ("using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($declarations -join "`n") + "`n}}")),
        (Generated 'BlankWireScaffold.cs' $scaffold),
        (Join-Path $PSScriptRoot 'BlankCapabilityWireTests.cs'),
        (Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'),
        (Join-Path $source 'EtgMultiplayerCompatPickups.cs'),
        (Join-Path $source 'EtgMultiplayerCompatWireMap.cs'),
        (Join-Path $source 'EtgMultiplayerCompatCatalogHello.cs'),
        (Join-Path $source 'EtgMultiplayerProtocol.cs'),
        (Join-Path $source 'EtgMultiplayerReliableStream.cs')
    )
    $executable = Join-Path $output 'BlankCapabilityWireTests.exe'
    $scratch.Add($executable)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        '/reference:System.dll', '/reference:System.Core.dll', '/main:BlankCapabilityWireMain', "/out:$executable") + $compiled
    $result.compiledInputs = $compiled
    $compileLog = @(& $compiler @arguments 2>&1 | ForEach-Object { [string]$_ })
    $result.compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Compilation failed; not behavioral evidence.' }
    $survey = [IO.File]::ReadAllText((Join-Path (Split-Path -Parent $PSScriptRoot) 'docs/current/gun-sync-discovery-20261017/resource-verification.json')) | ConvertFrom-Json
    $stock = ($survey.database.entries | Where-Object { $_.class -and $_.class -ne 'null' -and $_.index -gt 0 } | Sort-Object index | ForEach-Object { $_.index }) -join ','
    $testLog = @(& $executable $stock 2>&1 | ForEach-Object { [string]$_ })
    $result.testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $output 'tests.log') -Encoding utf8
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
} finally {
    try {
        No-Reparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            No-Reparse $path
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path
                if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-Acl -LiteralPath $path).Owner -ne $owner) {
                    throw 'Scratch type or owner changed.'
                }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force } }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
