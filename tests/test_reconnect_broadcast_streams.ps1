#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'drop-all', 'host-generation', 'adapter-host')][string]$NegativeControl = 'none'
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
    $path = Join-Path $source $File
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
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
$specifications = [ordered]@{
    'EtgMultiplayerReconnect.cs' = @('ReconnectCurrentClient', 'ResetCurrentClientForReconnect', 'RebindSteamClientForReconnect')
    'EtgMultiplayerMenu.cs' = @('BeginClientConnection')
    'EtgMultiplayerMod.cs' = @('IsClient', 'ParseConnectTarget', 'SetManualPeer', 'ClearManualPeer', 'DropDeferredPacketsFrom', 'DeferredDatagram',
        'ClearDeathDescriptorResends', 'MsgLeaveSession', 'NativeLeaveSendCount', 'PacketSize', 'BuildPacket', 'WritePacketHeader')
    'EtgMultiplayerSession.cs' = @('DiscardConnectionWork', 'ReleaseDrillRoomsOnDisconnect')
    'EtgMultiplayerBlanks.cs' = @('MsgBlankUsed', 'BlankDatagramSize', 'BlankCapabilityRevisionOffset',
        'BlankCapabilityCountOffset', 'BlankCapabilityIdsOffset', 'BlankFlagSilent', 'BlankFlagBreaksWalls',
        'BlankFlagBreaksObjects', 'BlankFlagRelay', 'BlankFlagReflectsBullets', 'BlankAckRejected', 'BlankAckAccepted', 'BlankAckExecuted', 'BlankReasonNone',
        'BlankReasonBusy', 'BlankReasonStale', 'BlankReasonInvalid', 'PendingBlankCapacity', 'BlankRequestsPerConnection',
        'BlankReplayExpiry', 'BlankRelayRetransmits', 'BlankRelayRetransmitInterval', 'PendingBlankRequest',
        'blankPendingRequests', 'PendingBlankReplay', 'pendingBlankReplays', 'blankStreams', 'BlankNamespace',
        'BlankReceiverFor', 'BlankRelayReceiver', 'NormalizedBlankFloor', 'DropBlankFloorNamespaces',
        'BlankRelayGapGrace', 'blankRelayGapSince', 'blankRelayGapSeq', 'TickBlankRelayGap', 'BeginBlankFloorNamespace',
        'BlankReceiverForPending', 'BlankIsCausalHead', 'AbortBlankTxn', 'BlankPayloadHash', 'BlankRelay', 'blankRelays',
        'DescribeBlank', 'HandleBlankUsed', 'FindPeerBySlot', 'DiscardHostBlankQueue', 'HandleBlankRelay',
        'BroadcastBlankRelay', 'BuildBlankDatagram', 'TickBlankRelay', 'TickDeferredBlanks', 'ExecuteClientBlankReplay',
        'ClearBlankTransactions')
    'EtgMultiplayerDeathStream.cs' = @('DeathAckMinInterval', 'DeathAckKeepalive', 'DeathStreamGapGrace',
        'DeathStreamHoldCapacity', 'deathStreamSeq', 'deathAckBySlot', 'deathRedeliverNextAt', 'nextDeathConsume',
        'deathStreamHold', 'deathStreamGapSince', 'deathStreamBaselineSince', 'deathStreamMinObservedSeq', 'deathStreamBaselinePacket', 'deathAckDirty', 'deathAckNextSendAt', 'deathAckLastSent',
        'deathStreamAccepted', 'deathStreamHeld', 'deathStreamAcksSent', 'DeathStreamNamespace', 'NormalizedDeathFloor',
        'DeathStreamReceiver', 'NextDeathStreamSeq', 'OfferDeathPacketToStream', 'ConsumeDeathHoldInOrder',
        'TickDeathStreamGap', 'SendDeathAckIfDue', 'HandleDeathAckPacket', 'ForgetDeathAckForSlot', 'ClearDeathStreamState')
}
No-Reparse $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1110; sourceDirectory = $source; negativeControl = $NegativeControl
    compileExit = $null; testExit = $null; checks = 0; failures = @(); executionErrors = @(); cleanup = 'NOT_RUN'
    nativeUnityExecution = $false; networkExecution = $false; members = @(); projections = @()
    boundary = 'Full reconnect tail, UDP BeginClientConnection and Sockets Rebind execute; IsClient, address parsing, SetManualPeer, ClearManualPeer and deferred transport retirement are product. Hosts clear the manual peer and use local slot zero. Sockets refusal checks both the caller host and a wrong identity returned by the adapter endpoint, retaining binding/admission, stream ledgers, pending work and ACK state. When the current UDP entry calls LeaveNetworkSession, that complete method and packet/header builders also execute; its ResetLocalSessionState dependency is an explicit endpoint calling the stream cleanup projection and clearing fixture session/peer fields, not complete leave/recovery acceptance. Blank receive, causal queue tick, client execution/commit, host broadcast/resends and request retirement are product; retirement preserves another binding/generation admitted through HandleBlankUsed. Full protocol registry, reliable receiver and Death wire compile unchanged; actual Death Offer/Consume/gap/ACK send and host ACK handling execute. ClearEnemies is a named projection of its two direct stream-cleanup calls, not the complete enemy/session/floor lifecycle. Slot reassignment after reconnect is fixture input, not handshake success. Native effects, descriptor application, adapters, persistence, protection and unrelated cleanup are explicit endpoints. No Unity/Harmony/Steam/UDP network, restart or disk-save acceptance.'
}
$result.boundary += ' ResetRatMazeRecoveryBaseline only records a lifecycle endpoint call; Rat Maze state and baseline recovery are not exercised. Blank relays have no capabilities and retain the 52-byte minimum; native modifier capabilities and variable-length packet admission are outside this fixture.'
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    $connectionEntry = Read-Member (Read-Plugin 'EtgMultiplayerMenu.cs') 'BeginClientConnection'
    if ($connectionEntry.ToString().Contains('LeaveNetworkSession(')) {
        $specifications['EtgMultiplayerTeamEntry.cs'] = @('LeaveNetworkSession')
    }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($file in $specifications.Keys) {
        $type = Read-Plugin $file
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($name in $specifications[$file]) {
            $node = Read-Member $type $name
            if (-not $seen.Add($node.SpanStart)) { continue }
            $text = $node.ToFullString()
            if ($NegativeControl -eq 'drop-all' -and $name -eq 'ResetCurrentClientForReconnect') {
                $needle = 'ProtectForRecovery();'
                if ([regex]::Matches($text, [regex]::Escape($needle)).Count -ne 1) { throw 'Reconnect mutation point missing or ambiguous.' }
                $text = $text.Replace($needle, 'blankStreams.DropAll();' + "`n            " + $needle)
            }
            if ($NegativeControl -eq 'host-generation' -and $name -eq 'DiscardHostBlankQueue') {
                $needle = 'if (pending.connectionGeneration != connection.connectionGeneration) continue;'
                if ([regex]::Matches($text, [regex]::Escape($needle)).Count -ne 1) { throw 'Host generation mutation point missing or ambiguous.' }
                $text = $text.Replace($needle, '')
            }
            if ($NegativeControl -eq 'adapter-host' -and $name -eq 'RebindSteamClientForReconnect') {
                $needle = '|| actualHost != host'
                if ([regex]::Matches($text, [regex]::Escape($needle)).Count -ne 1) { throw 'Adapter host mutation point missing or ambiguous.' }
                $text = $text.Replace($needle, '')
            }
            $declarations.Add($text)
            $result.members += "${file}::$name"
        }
    }
    $clear = Read-Member (Read-Plugin 'EtgMultiplayerMod.cs') 'ClearEnemies'
    $selected = @($clear.Body.Statements | Where-Object {
        $_.ToString() -in @('ClearBlankTransactions();', 'ClearDeathDescriptorResends();')
    })
    if ($selected.Count -ne 2 -or $selected[0].ToString() -ne 'ClearBlankTransactions();' -or
        $selected[1].ToString() -ne 'ClearDeathDescriptorResends();') { throw 'Stream cleanup projection no longer matches the product call sites.' }
    $declarations.Add('private void ClearEnemies() { ' + (($selected | ForEach-Object { $_.ToString() }) -join "`n") + ' }')
    $result.projections = @('ClearEnemiesStreamCleanup: original direct ClearBlankTransactions then ClearDeathDescriptorResends calls; other enemy cleanup excluded.')
    $generated = Join-Path $output 'ReconnectStreamMembers.cs'
    $exe = Join-Path $output 'ReconnectStreamTests.exe'
    $scratch.Add($generated); $scratch.Add($exe)
    $product = "using System; using System.Collections.Generic; using System.Net; using System.Net.Sockets; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($declarations -join "`n") + "`n} }"
    Write-NewText $generated $product
    $parsed = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($product)
    $parseErrors = @($parsed.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($parseErrors.Count) { throw "Generated source parse failed: $parseErrors" }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compiled = @($generated, (Join-Path $PSScriptRoot 'ReconnectBroadcastStreamNativeStubs.cs'),
        (Join-Path $PSScriptRoot 'ReconnectBroadcastStreamTests.cs')) +
        @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerDeathStreamWire.cs', 'EtgMultiplayerProjectileWire.cs' |
            ForEach-Object { Join-Path $source $_ })
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        '/main:ReconnectBroadcastStreamMain', "/out:$exe") + $compiled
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
    $summary = @($testLog | Where-Object { $_ -match '^RECONNECT-STREAMS checks=(\d+) failures=(\d+) errors=(\d+) ' })
    if ($summary.Count -ne 1) { throw 'Missing unique summary.' }
    [void]($summary[0] -match '^RECONNECT-STREAMS checks=(\d+) failures=(\d+) errors=(\d+) ')
    if ([int]$Matches[1] -ne $result.checks -or [int]$Matches[2] -ne $result.failures.Count -or
        [int]$Matches[3] -ne 0 -or $result.checks -ne 19) { throw 'Summary/count mismatch.' }
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures.Count) { throw 'Positive behavioral counterexample.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $expected = switch ($NegativeControl) {
            'drop-all' { [ordered]@{
                'blank-executed-retry-udp' = 'Executed Blank 7 replayed after reconnect.'
                'blank-executed-retry-sockets' = 'Executed Blank 7 replayed after reconnect.'
                'death-gap-13-first-udp' = 'Death 13 jumped missing 11 or ACK advanced over the gap.'
                'death-gap-13-first-sockets' = 'Death 13 jumped missing 11 or ACK advanced over the gap.'
                'death-gap-11-first-udp' = 'Held Death 12 lost its receiver commit or terminal ACK.'
                'death-gap-11-first-sockets' = 'Held Death 12 lost its receiver commit or terminal ACK.'
            } }
            'host-generation' { [ordered]@{
                'host-request-retirement-bound' = "Connection cleanup changed another binding or generation's accepted work."
                'host-request-retirement-zero-binding' = "Connection cleanup changed another binding or generation's accepted work."
            } }
            'adapter-host' { [ordered]@{
                'sockets-reject-adapter-host-without-mutation' = "Sockets accepted the adapter's wrong reported host."
            } }
        }
        if ($result.testExit -ne 1) { throw 'Negative control requires business exit 1.' }
        foreach ($name in $expected.Keys) {
            $rows = @($result.failures | Where-Object { $_ -ceq ('FAIL ' + $name + ' ' + $expected[$name]) })
            if ($rows.Count -ne 1) { throw "Target business counterexample missing: $name" }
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
