#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('ack', 'legacy-callers')][string]$Suite = 'ack',
    [ValidateSet('none', 'direct-state')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child; existing evidence is never overwritten.'
}
function No-Reparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Write-NewText([string]$Path, [string]$Text) {
    $stream = [IO.FileStream]::new($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes($Text)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
}
function Read-Plugin([string]$File) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source $File)))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $File $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($types.Count -ne 1) { throw "Plugin declaration missing or ambiguous: $File" }
    return $types[0]
}
function Read-Member($Type, [string]$Name) {
    $found = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($found.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $found[0]
}
$blankCommon = @('BlankDatagramSize', 'BlankCapabilityRevisionOffset', 'BlankCapabilityCountOffset', 'BlankCapabilityIdsOffset',
    'BlankFlagSilent', 'BlankFlagBreaksWalls', 'BlankFlagBreaksObjects', 'BlankFlagRelay', 'BlankFlagReflectsBullets',
    'BlankAckRejected', 'BlankAckAccepted', 'BlankAckExecuted', 'BlankReasonNone', 'BlankReasonBusy', 'BlankReasonStale',
    'BlankReasonInvalid', 'PendingBlankCapacity', 'BlankRequestsPerConnection', 'PendingBlankReplay', 'pendingBlankReplays',
    'blankStreams', 'BlankNamespace', 'BlankReceiverFor', 'BlankRelayReceiver', 'NormalizedBlankFloor', 'BlankPayloadHash', 'HandleBlankUsed')
$specifications = [ordered]@{ 'EtgMultiplayerBlanks.cs' = $blankCommon }
if ($Suite -eq 'ack') {
    $specifications['EtgMultiplayerMod.cs'] = @('IsClient', 'SetManualPeer', 'ClearManualPeer')
    $specifications['EtgMultiplayerEffectProfiles.cs'] = @('BlankCapabilitySlots')
    $specifications['EtgMultiplayerCombat.cs'] = @('applyingEffectAttributionSlot')
    $specifications['EtgMultiplayerFreezeHits.cs'] = @('applyingFreezeHitSlot')
    $specifications['EtgMultiplayerBlanks.cs'] += @('MsgBlankUsed', 'MsgBlankAck', 'BlankAckDatagramSize',
        'BlankRequestRetryInterval', 'BlankRequestDeadline', 'BlankReplayExpiry', 'BlankRelayRetransmits', 'BlankRelayRetransmitInterval',
        'environmentActorSlot', 'environmentActorExpiresAt', 'blankRequestsBySlot', 'blankReplays', 'replayingBlank',
        'blankRequestsSent', 'blankCapabilitySent', 'blankCapabilityItems', 'blankRequestsAccepted', 'blankQueueRejects',
        'blankExecutions', 'blankReplaySkips', 'blankAckReserveRefusals', 'blankStaleGenerationRejects', 'blankTransactionCounter',
        'blankLastExecutedTxn', 'blankLastTxnExecutions', 'blankExecutionCounts', 'blankExecutionOrder', 'blankLastReplayedSeq',
        'blankLastSeqReplays', 'blankServiceAt', 'blankCausalOrderDeferrals', 'blankCausalDiagAt', 'PendingBlankRequest',
        'blankPendingRequests', 'BlankRelayGapGrace', 'blankRelayGapSince', 'blankRelayGapSeq', 'blankRelayGapsAbandoned',
        'TickBlankRelayGap', 'BlankReceiverForPending', 'BlankIsCausalHead', 'AbortBlankTxn', 'BlankRelay', 'blankRelays',
        'BeginBlankRequest', 'lastBlankRequestPacket', 'TickBlankRequests', 'HandleBlankAck', 'DescribeBlank', 'FindPeerBySlot',
        'SendBlankAck', 'BroadcastBlankRelay', 'BuildBlankDatagram', 'WriteBlankCapability', 'TickDeferredBlanks',
        'ExecuteHostBlank', 'ExecuteClientBlankReplay')
} else {
    $specifications['EtgMultiplayerBlanks.cs'] += 'HandleBlankRelay'
    $specifications['EtgMultiplayerDeathStream.cs'] = @('DeathStreamHoldCapacity', 'DeathStreamGapGrace', 'nextDeathConsume',
        'deathStreamHold', 'deathStreamGapSince', 'deathStreamBaselineSince', 'deathStreamMinObservedSeq', 'deathStreamBaselinePacket', 'deathAckDirty', 'deathStreamAccepted', 'deathStreamHeld',
        'DeathStreamNamespace', 'NormalizedDeathFloor', 'DeathStreamReceiver', 'OfferDeathPacketToStream',
        'ConsumeDeathHoldInOrder', 'TickDeathStreamGap')
}
No-Reparse $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1122; suite = $Suite; sourceDirectory = $source; negativeControl = $NegativeControl
    compileExit = $null; testExit = $null; checks = 0; failures = @(); executionErrors = @(); cleanup = 'NOT_RUN'
    nativeUnityExecution = $false; networkExecution = $false; members = @()
    boundary = 'ACK suite extracts complete BeginBlankRequest, HandleBlankUsed, SendBlankAck, HandleBlankAck, TickBlankRequests, queue tick, expiry/abort, ExecuteHostBlank and broadcast helpers; actual protocol registry and reliable receiver compile unchanged. Executing is explicitly supplied via the real receiver MarkExecuting API because the Blank executor does not set it. Effect execution, empty capability lookup, transport send, control budget and performance hooks are endpoints. Legacy-callers runs unchanged complete identity caller and lifecycle case bodies with three corrected wire-ACK assertions and retained internal-state assertions; its original ACK endpoint remains. Neither suite runs Unity/network, reconnect tests, full reliable identity Main, payload cases, R2 contracts or historical hash/local runners.'
}
$result.boundary += ' ACK extracts the production capability slot limit and attribution fields. Requests have no capabilities and retain the 52-byte minimum. ExecuteBlankEffect accepts the optional capability argument but rejects non-null capabilities. Native Gold basic/bonus damage, radial wrapper/context, modifiers, AdditionalEffects hooks, status authority and variable-length packet admission are outside this fixture.'
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        $null = [Reflection.Assembly]::LoadFrom((Join-Path $PSHOME $assembly))
    }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($file in $specifications.Keys) {
        $type = Read-Plugin $file
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($name in $specifications[$file]) {
            $node = Read-Member $type $name
            if (-not $seen.Add($node.SpanStart)) { continue }
            $text = $node.ToFullString()
            if ($NegativeControl -eq 'direct-state' -and $name -eq 'HandleBlankUsed') {
                $branches = @($node.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
                    $_.Condition.ToString() -ceq 'decision.Outcome == ReceiveOutcome.Duplicate'
                })
                if ($branches.Count -ne 1) { throw 'Duplicate mutation branch missing or ambiguous.' }
                $calls = @($branches[0].Statement.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'SendBlankAck'
                })
                if ($calls.Count -ne 1 -or $calls[0].ArgumentList.Arguments[2].ToString() -cne 'status') {
                    throw 'Expected mapped ACK call missing; not a negative-control result.'
                }
                $offset = $calls[0].SpanStart - $node.FullSpan.Start
                $text = $text.Remove($offset, $calls[0].Span.Length).Insert($offset,
                    'SendBlankAck((byte)connection.assignedSlot, txn, decision.State, BlankReasonNone, source)')
            }
            $declarations.Add($text)
            $result.members += "${file}::$name"
        }
    }
    $generated = Join-Path $output 'BlankAckMembers.cs'
    $exe = Join-Path $output 'BlankAckTests.exe'
    $scratch.Add($generated); $scratch.Add($exe)
    $product = "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($declarations -join "`n") + "`n} }"
    Write-NewText $generated $product
    $parsed = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($product)
    $parseErrors = @($parsed.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($parseErrors.Count) { throw "Generated source parse failed: $parseErrors" }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compiled = @($generated, (Join-Path $PSScriptRoot 'BlankDuplicateAckTests.cs'),
        (Join-Path $source 'EtgMultiplayerProtocol.cs'), (Join-Path $source 'EtgMultiplayerReliableStream.cs'))
    if ($Suite -eq 'ack') { $compiled += Join-Path $PSScriptRoot 'BlankDuplicateAckNativeStubs.cs' }
    else {
        $compiled += @((Join-Path $PSScriptRoot 'ReliableIdentityCallerTests.cs'),
            (Join-Path $PSScriptRoot 'ReliableLifecycleTests.cs'), (Join-Path $source 'EtgMultiplayerDeathStreamWire.cs'))
    }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        '/main:BlankDuplicateAckMain', "/out:$exe") + $compiled
    if ($Suite -eq 'legacy-callers') { $arguments += '/define:BLANK_ACK_LEGACY' }
    $result.compiledInputs = $compiled
    $compileLog = @(& $compiler @arguments 2>&1 | ForEach-Object { [string]$_ })
    $result.compileExit = $LASTEXITCODE
    Write-NewText (Join-Path $output 'compile.log') ($compileLog -join "`n")
    if ($result.compileExit -ne 0) { throw 'Compilation failed; not negative-control evidence.' }
    $testLog = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.testExit = $LASTEXITCODE
    Write-NewText (Join-Path $output 'tests.log') ($testLog -join "`n")
    $testLog | Write-Output
    $result.checks = @($testLog | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testLog | Where-Object { $_ -match '^FAIL ' })
    $result.executionErrors = @($testLog | Where-Object { $_ -match '^ERROR ' })
    if ($result.executionErrors.Count) { throw 'Unexpected fixture exception; not negative-control evidence.' }
    $summary = @($testLog | Where-Object { $_ -match '^BLANK-ACK checks=(\d+) failures=(\d+) errors=(\d+) ' })
    if ($summary.Count -ne 1) { throw 'Missing unique summary.' }
    [void]($summary[0] -match '^BLANK-ACK checks=(\d+) failures=(\d+) errors=(\d+) ')
    $expectedCount = if ($Suite -eq 'ack') { 11 } else { 97 }
    if ([int]$Matches[1] -ne $result.checks -or [int]$Matches[2] -ne $result.failures.Count -or
        [int]$Matches[3] -ne 0 -or $result.checks -ne $expectedCount) {
        throw 'Summary/count mismatch.'
    }
    $expected = if ($Suite -eq 'ack') { [ordered]@{
        'duplicate-queued-wire' = 'Duplicate queued ACK did not use protocol status/reason.'
        'duplicate-executing-wire' = 'Duplicate executing ACK did not use protocol status/reason.'
        'duplicate-executed-wire' = 'Duplicate executed ACK did not use protocol status/reason.'
        'duplicate-expired-wire' = 'Duplicate expired ACK did not use protocol status/reason.'
        'duplicate-queued-consumer' = 'Duplicate queued ACK produced the wrong client counters.'
        'duplicate-executed-consumer' = 'Duplicate executed ACK produced the wrong client counters.'
        'duplicate-expired-consumer' = 'Aborted duplicate ACK falsely completed the client request.'
    } } else { [ordered]@{
        'caller-host-terminal-exact-retry' = ''
        'queue-host-full-existing-retry' = ''
        'queue-host-full-terminal-retry' = ''
    } }
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures.Count) { throw 'Positive behavioral counterexample.' }
        foreach ($name in $expected.Keys) {
            if (@($testLog | Where-Object { $_ -ceq "PASS $name" }).Count -ne 1) { throw "Positive target missing: $name" }
        }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        if ($result.testExit -ne 1) { throw 'Negative control requires business exit 1.' }
        foreach ($name in $expected.Keys) {
            $line = ('FAIL ' + $name + ' ' + $expected[$name]).TrimEnd()
            if (@($result.failures | Where-Object { $_ -ceq $line }).Count -ne 1) { throw "Target business counterexample missing: $name" }
        }
        $result.expectedFailures = @($expected.Keys)
        $result.status = 'EXPECTED_BEHAVIOR_FAILURE'
    }
} catch {
    $result.status = 'FAIL'; $result.error = $_.Exception.ToString(); $result.scriptStackTrace = $_.ScriptStackTrace
    throw
} finally {
    try {
        No-Reparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            No-Reparse $path
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner/type changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        Write-NewText (Join-Path $output 'result.json') ($result | ConvertTo-Json -Depth 8)
        Write-Output "RESULT $output"
    }
}
