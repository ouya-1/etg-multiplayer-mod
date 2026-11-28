# #815: real-AST host-Hello boundary regression, not Unity/network/native evidence.
# The fixed-old control replaces only bb55d570's actual Identity members in the
# same current boundary fixture. No source rewriting, hashes or old hash runner.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Out,
    [Alias('SourceRoot')][string]$Candidate = (Split-Path $PSScriptRoot -Parent),
    [ValidateSet('bb55d57016445c9664b322f9eebe5152d6a941af')][string]$BaselineCommit = 'bb55d57016445c9664b322f9eebe5152d6a941af',
    [string]$RoslynDirectory = $PSHOME,
    [ValidateRange(1, 120)][int]$CompileTimeoutSeconds = 120,
    [ValidateRange(1, 120)][int]$TestTimeoutSeconds = 120
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$fixedOld = $BaselineCommit
$expectedNames = @(
    'NewUdpBeforeActualFloorReject', 'NewUdpWaitingReadyReject',
    'OriginalABBeforeActualFloorBlocked', 'OriginalABWaitingReadyBlocked', 'OriginalABReadyCanBegin',
    'OrdinaryLobbyNewSlot', 'PrepareNewSlotBusy', 'CountdownNewSlotBusy', 'PrepareExistingHelloAllowed',
    'ReturningLobbyNewBusy', 'ReturningLobbyAssignedSeatReconnect', 'ReturningLobbyUnassignedIdentityBusy',
    'HeldLobbyNewUsesNextFree', 'HeldLobbyOriginalReconnect', 'FirstLoadConnectedSeatHello',
    'FirstLoadAssignedIdentityReconnect', 'FirstLoadExpiredEndpointReconnect',
    'FirstLoadConnectedUnassignedReject', 'FirstLoadKnownUnassignedIdentityReject',
    'GameplayBegunNewSlot', 'LaterFloorNewSlot', 'ExitedSessionResidualMaskNewSlot',
    'RestartLobbyResidualMaskNewSlot', 'SteamFirstLoadKeepsOldAdmission', 'SteamPrepareKeepsBusy',
    'ProtocolRevisionMismatchNoSeat', 'CompatibilityMismatchNoSeat', 'HelloLengthMismatchNoSeat',
    'ContentMismatchNoSeat', 'HostContentDeferredNoSeat', 'RemovedIdentityNoSeat',
    'RemovedSteamIdentityNoSeat', 'RemovedHelloWithoutPendingPasses', 'RemovedHelloWithPendingPasses',
    'RemovalNonHelloPendingConsumed', 'RemovalAcknowledgementCompletes', 'WrongIdentityConnectedPreserved',
    'LiveOriginalEndpointReconnectDenied', 'LiveRestartDenied', 'ReservedSeatNewUsesNextFree', 'FullReservedSeatsReject'
)
# Pre-registered before either run. Any other/missing failure makes the control invalid.
$expectedOldFailures = @('NewUdpBeforeActualFloorReject', 'NewUdpWaitingReadyReject',
    'FirstLoadConnectedUnassignedReject', 'FirstLoadKnownUnassignedIdentityReject')
$script:registered = [Collections.Generic.List[string]]::new()
$script:generated = [Collections.Generic.List[string]]::new()
$script:spans = [Collections.Generic.List[object]]::new()
$script:trees = @{}
$runId = [Guid]::NewGuid().ToString('N')
$created = $false
$outputOwnerSid = $null
$exitCode = 7
$report = [ordered]@{
    issue = 815; status = 'blocked'; candidate = $Candidate; head = $null; fixedOld = $fixedOld
    boundary = 'validated host Hello; phase/Unity/network/Steam/effects are fixture stubs'
    expected = [ordered]@{ currentExit = 0; fixedOldExit = 1; names = $expectedNames; fixedOldFailures = $expectedOldFailures }
    current = [ordered]@{ compile = [ordered]@{ started = $false; complete = $false; exitCode = $null }; execution = [ordered]@{ started = $false; complete = $false; exitCode = $null }; rowsComplete = $false; rows = @() }
    fixedOldControl = [ordered]@{ compile = [ordered]@{ started = $false; complete = $false; exitCode = $null }; execution = [ordered]@{ started = $false; complete = $false; exitCode = $null }; rowsComplete = $false; rows = @() }
    commands = @(); spans = @(); error = $null
    cleanup = [ordered]@{ status = 'not-started'; ownerSid = $null; removed = @(); retained = @(); reason = $null }
}
function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            $item = Get-Item -LiteralPath $cursor -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse ancestor: $cursor" }
        }
        $parent = [IO.Path]::GetDirectoryName($cursor)
        if ($parent -eq $cursor) { break }
        $cursor = $parent
    }
}
function Register-Output([string]$Name, [switch]$Generated) {
    $path = Join-Path $Out $Name
    $script:registered.Add($path)
    if ($Generated) { $script:generated.Add($path) }
    return $path
}
function Invoke-Bounded([string]$File, [string[]]$Arguments, [int]$Seconds, [string]$Tag, [switch]$KeepLogs) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $File; $info.WorkingDirectory = $Candidate
    $info.UseShellExecute = $false; $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $info
    $receipt = [ordered]@{ file = $File; arguments = $Arguments; timeoutSeconds = $Seconds
        started = $false; complete = $false; exitCode = $null; timedOut = $false; pid = $null
        stdoutLog = $null; stderrLog = $null }
    $stdout = ''; $stderr = ''
    try {
        if (!$process.Start()) { throw "Could not start $Tag" }
        $receipt.started = $true; $receipt.pid = $process.Id
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit($Seconds * 1000)) {
            $receipt.timedOut = $true
            $process.Kill($true)
        }
        $terminated = $process.WaitForExit(5000)
        $drained = [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($stdoutTask, $stderrTask), 5000)
        if ($terminated) { $receipt.exitCode = $process.ExitCode }
        if ($drained) { $stdout = $stdoutTask.Result; $stderr = $stderrTask.Result }
        $receipt.complete = $terminated -and $drained -and !$receipt.timedOut
    }
    finally {
        if ($receipt.started -and !$process.HasExited) { $process.Kill($true); $null = $process.WaitForExit(5000) }
        $process.Dispose()
        if ($KeepLogs) {
            $receipt.stdoutLog = Register-Output "$Tag.stdout.log"
            $receipt.stderrLog = Register-Output "$Tag.stderr.log"
            [IO.File]::WriteAllText($receipt.stdoutLog, $stdout, [Text.UTF8Encoding]::new($false))
            [IO.File]::WriteAllText($receipt.stderrLog, $stderr, [Text.UTF8Encoding]::new($false))
        }
        $report.commands += [pscustomobject]$receipt
    }
    return [pscustomobject]@{ receipt = [pscustomobject]$receipt; stdout = $stdout; stderr = $stderr }
}
function Parse-Source([string]$Key, [string]$Text, [string]$Origin) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $script:trees[$Key] = [pscustomobject]@{ text = $Text; root = $tree.GetRoot(); origin = $Origin }
}
function Get-Declaration([string]$Key, [string]$Type, [string]$Kind, [string]$Name) {
    $source = $script:trees[$Key]
    $matches = @($source.root.DescendantNodes() | Where-Object {
        $node = $_
        $node.GetType().Name -eq ($Kind + 'DeclarationSyntax') -and
        $node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
        $node.Parent.Identifier.ValueText -eq $Type -and
        $(if ($Kind -eq 'Field') {
            @($node.Declaration.Variables | Where-Object { $_.Identifier.ValueText -eq $Name }).Count -eq 1
        } else { $node.Identifier.ValueText -eq $Name })
    })
    if ($matches.Count -ne 1) { throw "Expected one actual AST declaration: $Key $Type $Kind $Name; got $($matches.Count)" }
    $node = $matches[0]
    $script:spans.Add([pscustomobject]@{ source = $source.origin; type = $Type; kind = $Kind
        name = $Name; start = $node.Span.Start; length = $node.Span.Length })
    return $source.text.Substring($node.Span.Start, $node.Span.Length)
}
function Get-PluginField([string]$Name) {
    $locations = @()
    foreach ($key in @('Identity', 'Mod', 'Session', 'Foyer', 'Descriptor', 'Removal')) {
        $source = $script:trees[$key]
        $nodes = @($source.root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -eq $Name }).Count -eq 1
        })
        if ($nodes.Count -gt 0) { $locations += $key }
    }
    if ($locations.Count -ne 1) { throw "Missing/ambiguous actual plugin field: $Name" }
    return Get-Declaration $locations[0] 'EtgMultiplayerPlugin' 'Field' $Name
}
function Read-Rows([string]$Text) {
    $rows = @()
    foreach ($line in ($Text -split '\r?\n')) {
        if ($line -match '^ROW\t([^\t]+)\t(PASS|FAIL)\t(.+)$') {
            $rows += [pscustomobject]@{ name = $Matches[1]; verdict = $Matches[2]; detail = $Matches[3] }
        }
    }
    $names = @($rows | ForEach-Object { $_.name })
    if ($rows.Count -ne $expectedNames.Count -or @($names | Select-Object -Unique).Count -ne $expectedNames.Count) {
        throw 'Incomplete or duplicate named rows'
    }
    for ($i = 0; $i -lt $expectedNames.Count; $i++) {
        if ($names[$i] -cne $expectedNames[$i]) { throw "Unexpected row/order at $i : $($names[$i])" }
    }
    $failed = @($rows | Where-Object verdict -eq 'FAIL').Count
    $summary = "SUMMARY first-load-admission total=$($expectedNames.Count) passed=$($expectedNames.Count - $failed) failed=$failed"
    if (@(($Text -split '\r?\n') | Where-Object { $_ -ceq $summary }).Count -ne 1) { throw 'Missing/extraneous exact summary' }
    return ,$rows
}
try {
    if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
    if (![IO.Path]::IsPathFullyQualified($Candidate) -or ![IO.Path]::IsPathFullyQualified($Out)) { throw 'Candidate and Out must be absolute' }
    $Candidate = [IO.Path]::GetFullPath($Candidate).TrimEnd([IO.Path]::DirectorySeparatorChar)
    $Out = [IO.Path]::GetFullPath($Out).TrimEnd([IO.Path]::DirectorySeparatorChar)
    $build = Join-Path $Candidate 'build'
    if (![string]::Equals([IO.Path]::GetDirectoryName($Out), $build, [StringComparison]::OrdinalIgnoreCase)) { throw 'Out must be a fresh direct child of candidate/build' }
    Assert-NoReparseAncestors $Candidate; Assert-NoReparseAncestors $Out
    if (!(Test-Path -LiteralPath (Join-Path $Candidate 'tests/FirstLoadAdmissionTests.cs') -PathType Leaf)) { throw 'Candidate fixture absent' }
    if (Test-Path -LiteralPath $Out) { throw 'Out already exists; use a new directory' }
    if (!(Test-Path -LiteralPath $build)) { $null = New-Item -ItemType Directory -Path $build }
    $null = New-Item -ItemType Directory -Path $Out
    $created = $true; $report.candidate = $Candidate
    $ownerPath = Register-Output 'owner.json'
    $resultPath = Register-Output 'result.json'
    $outputOwnerSid = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
    if (!$outputOwnerSid) { throw 'Output ACL owner SID unavailable' }
    $report.cleanup.ownerSid = $outputOwnerSid
    [IO.File]::WriteAllText($ownerPath, (@{ runId = $runId; candidate = $Candidate; output = $Out; pid = $PID } | ConvertTo-Json))
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    $head = Invoke-Bounded $git @('-C', $Candidate, 'rev-parse', 'HEAD') 120 'candidate-head'
    if (!$head.receipt.complete -or $head.receipt.exitCode -ne 0) { throw 'Candidate Git HEAD unavailable' }
    $report.head = $head.stdout.Trim()
    foreach ($dll in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        $assembly = Join-Path $RoslynDirectory $dll
        if (!(Test-Path -LiteralPath $assembly -PathType Leaf)) { throw "Roslyn assembly absent: $assembly" }
        Add-Type -Path $assembly
    }
    $files = [ordered]@{
        Identity = 'src/EtgMultiplayerIdentity.cs'; Removal = 'src/EtgMultiplayerLobbyRemoval.cs'
        Mod = 'src/EtgMultiplayerMod.cs'; Foyer = 'src/EtgMultiplayerFoyerLobby.cs'
        Session = 'src/EtgMultiplayerSession.cs'; Descriptor = 'src/EtgMultiplayerProjectileDescriptor.cs'
        Protocol = 'src/EtgMultiplayerProtocol.cs'; Assignment = 'src/EtgMultiplayerTeamEntryWire.cs'
    }
    foreach ($key in $files.Keys) {
        $path = Join-Path $Candidate $files[$key]
        Parse-Source $key ([IO.File]::ReadAllText($path)) $path
    }
    $old = Invoke-Bounded $git @('-C', $Candidate, 'show', ($fixedOld + ':src/EtgMultiplayerIdentity.cs')) 120 'fixed-old-identity'
    if (!$old.receipt.complete -or $old.receipt.exitCode -ne 0) { throw 'Fixed-old actual source unavailable; negative not executed' }
    Parse-Source 'OldIdentity' $old.stdout ($fixedOld + ':src/EtgMultiplayerIdentity.cs')
    $constants = @('Magic', 'PacketSize', 'MaxPeers', 'PeerTimeout', 'MsgHello', 'MsgSlotAssign', 'MsgReject',
        'MsgLobbyKick', 'ProtocolRevision', 'RejectReasonProtocol', 'RejectReasonContentManifest', 'RejectReasonRemoved')
    $common = @(); foreach ($name in $constants) { $common += Get-PluginField $name }
    $common += Get-Declaration 'Mod' 'EtgMultiplayerPlugin' 'Enum' 'TransportKind'
    $peerFields = @('handle', 'participantId', 'processIdentity', 'admissionAttempt', 'assignedSlot', 'lastRx',
        'contentVerified', 'recoveryRequired', 'hostResumeRequired', 'loadedFloor', 'originBinding',
        'drillRoomReplayCursor', 'drillRoomAcknowledgedCursor', 'drillRoomRetryAt', 'drillRoomReplayCut',
        'drillRoomReplayStarted', 'checkpointDeflate', 'hostResumeSender')
    $peer = @(); foreach ($name in $peerFields) { $peer += Get-Declaration 'Mod' 'Peer' 'Field' $name }
    $common += "private sealed class Peer {`n$($peer -join "`n")`n}"
    foreach ($name in @('PendingLobbyRemoval')) { $common += Get-Declaration 'Removal' 'EtgMultiplayerPlugin' 'Class' $name }
    $common += Get-Declaration 'Removal' 'EtgMultiplayerPlugin' 'Field' 'pendingLobbyRemovals'
    $methods = [ordered]@{
        Identity = @('ReadParticipantId', 'BuildSlotAssignment', 'ParticipantSlotReserved')
        Removal = @('BuildLobbyRemoval', 'QueueLobbyRemoval', 'FinishLobbyRemoval', 'HandleRemovedPeerPacket')
        Mod = @('NextFreeSlot', 'BuildPacket', 'WritePacketHeader')
        Foyer = @('LobbySeatHeld', 'ConnectedLobbyMembers')
    }
    foreach ($key in $methods.Keys) {
        foreach ($name in $methods[$key]) { $common += Get-Declaration $key 'EtgMultiplayerPlugin' 'Method' $name }
    }
    $helloCurrent = Get-Declaration 'Identity' 'EtgMultiplayerPlugin' 'Method' 'HandleParticipantHello'
    $helloOld = Get-Declaration 'OldIdentity' 'EtgMultiplayerPlugin' 'Method' 'HandleParticipantHello'
    # Both controls use current actual declaration dependencies; only the bounded
    # old HandleParticipantHello method differs. Never replace/checkout candidate source.
    $dependencyTypes = [ordered]@{
        ContentManifest = @('Descriptor', 'HelloSize', 'HelloFingerprintOffset', 'HelloAttemptOffset', 'HelloCompatibilityOffset')
        WireProtocol = @('Protocol', 'CompatibilityRevision', 'Revision')
        TeamEntryWire = @('Assignment', 'AssignmentSize', 'CompatibilityOffset')
    }
    $dependencySource = @('internal static class EnvelopeCodec {' + (Get-Declaration 'Protocol' 'EnvelopeCodec' 'Method' 'ReadGuid') + '}')
    foreach ($type in $dependencyTypes.Keys) {
        $selection = $dependencyTypes[$type]; $fields = @()
        foreach ($name in $selection[1..($selection.Count - 1)]) { $fields += Get-Declaration $selection[0] $type 'Field' $name }
        $dependencySource += "public static class $type {`n$($fields -join "`n")`n}"
    }
    $wrapper = "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer {`n$($dependencySource -join "`n")`npublic partial class EtgMultiplayerPlugin {`n$($common -join "`n")`n"
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'Framework compiler absent' }
    foreach ($mode in @('current', 'fixedOldControl')) {
        $tag = if ($mode -eq 'current') { 'current' } else { 'fixed-old' }
        $sourcePath = Register-Output "$tag.generated.cs" -Generated
        $exePath = Register-Output "$tag.generated.exe" -Generated
        $hello = if ($mode -eq 'current') { $helloCurrent } else { $helloOld }
        [IO.File]::WriteAllText($sourcePath, ($wrapper + $hello + "`n} }`n"), [Text.UTF8Encoding]::new($false))
        $args = @('/nologo', '/noconfig', '/langversion:5', '/warn:4', '/target:exe', ("/out:$exePath"),
            ('/reference:' + (Join-Path $framework 'System.dll')), ('/reference:' + (Join-Path $framework 'System.Core.dll')),
            $sourcePath, (Join-Path $Candidate 'tests/FirstLoadAdmissionTests.cs'), (Join-Path $Candidate 'src/EtgMultiplayerProjectileWire.cs'),
            (Join-Path $Candidate 'src/EtgMultiplayerCompatCatalogHello.cs'), (Join-Path $PSScriptRoot 'StockPickupWireMapStub.cs'),
            (Join-Path $Candidate 'src/EtgMultiplayerTransport.cs'), (Join-Path $Candidate 'src/EtgMultiplayerLobbyRules.cs'))
        if ($mode -eq 'current') { $args += '/define:STOCK_CATALOG_HELLO' }
        $compile = Invoke-Bounded $compiler $args $CompileTimeoutSeconds "$tag.compile" -KeepLogs
        $report[$mode].compile = $compile.receipt
        # Preserve and surface compiler warnings/errors, without promoting warnings to a pass/fail substitute.
        if ($compile.stdout) { Write-Output $compile.stdout }
        if ($compile.stderr) { Write-Output $compile.stderr }
        if (!$compile.receipt.complete -or $compile.receipt.exitCode -ne 0) { throw "$tag compile incomplete/failed; execution not claimed" }
        $execution = Invoke-Bounded $exePath @() $TestTimeoutSeconds "$tag.run" -KeepLogs
        $report[$mode].execution = $execution.receipt
        if ($execution.stdout) { Write-Output $execution.stdout }
        if ($execution.stderr) { Write-Output $execution.stderr }
        if (!$execution.receipt.complete) { throw "$tag execution incomplete" }
        $rows = Read-Rows $execution.stdout
        $report[$mode].rows = $rows; $report[$mode].rowsComplete = $true
    }
    $currentFailures = @($report.current.rows | Where-Object verdict -eq 'FAIL')
    $oldFailures = @($report.fixedOldControl.rows | Where-Object verdict -eq 'FAIL' | ForEach-Object { $_.name })
    if ($report.current.execution.exitCode -ne 0 -or $currentFailures.Count -ne 0) { $report.status = 'failed'; $exitCode = 1 }
    elseif ($report.fixedOldControl.execution.exitCode -ne 1 -or
        ($oldFailures -join '|') -cne ($expectedOldFailures -join '|')) {
        $report.status = 'failed'; $report.error = 'Fixed-old negative did not produce exactly the pre-registered named failures'; $exitCode = 1
    }
    else { $report.status = 'passed'; $exitCode = 0 }
}
catch { $report.error = $_.Exception.Message; if ($report.status -ne 'failed') { $report.status = 'blocked' }; $exitCode = 7 }
finally {
    $report.spans = @($script:spans.ToArray())
    if ($created) {
        try {
            Assert-NoReparseAncestors $Out
            if (!$outputOwnerSid -or (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $outputOwnerSid) { throw 'Output ACL owner SID missing/changed' }
            $owner = [IO.File]::ReadAllText($ownerPath) | ConvertFrom-Json
            if ($owner.runId -ne $runId -or $owner.pid -ne $PID -or $owner.candidate -ne $Candidate -or $owner.output -ne $Out) { throw 'Output owner marker does not match this run' }
            $items = @(Get-ChildItem -LiteralPath $Out -Recurse -Force)
            foreach ($item in $items) {
                if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse output: $($item.FullName)" }
                if ($item.PSIsContainer -or !$script:registered.Contains($item.FullName)) { throw "Unregistered output: $($item.FullName)" }
                if ((Get-Acl -LiteralPath $item.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $outputOwnerSid) { throw "Registered output ACL owner SID differs: $($item.FullName)" }
            }
            # Query both executable path and command line. Do not delete a compiler/
            # test input or executable still used by any visible consumer, not just our PID.
            $processes = @(Get-CimInstance -ClassName Win32_Process -ErrorAction Stop)
            foreach ($process in $processes) {
                if ($process.Name -in @('csc.exe', 'current.generated.exe', 'fixed-old.generated.exe') -and
                    (!$process.ExecutablePath -or !$process.CommandLine)) {
                    throw "Consumer path/command line unavailable for PID=$($process.ProcessId)"
                }
            }
            foreach ($path in $script:generated) {
                foreach ($process in $processes) {
                    $exeMatch = $process.ExecutablePath -and [string]::Equals($process.ExecutablePath, $path, [StringComparison]::OrdinalIgnoreCase)
                    $argMatch = $process.CommandLine -and $process.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0
                    if ($exeMatch -or $argMatch) { throw "Active consumer PID=$($process.ProcessId) for $path" }
                }
            }
            foreach ($path in $script:generated) {
                if (Test-Path -LiteralPath $path -PathType Leaf) {
                    Remove-Item -LiteralPath $path -Force -Confirm:$false
                    $report.cleanup.removed += $path
                }
            }
            $report.cleanup.status = 'completed'
        }
        catch { $report.cleanup.status = 'blocked'; $report.cleanup.reason = $_.Exception.Message; $exitCode = 7 }
        $report.cleanup.retained = @(Get-ChildItem -LiteralPath $Out -File -Force | ForEach-Object { $_.FullName })
        [IO.File]::WriteAllText($resultPath, ($report | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
    }
}
Write-Output ("FIRST-LOAD-ADMISSION status=$($report.status) cleanup=$($report.cleanup.status) result=" + $(if ($created) { $resultPath } else { 'not-created' }))
exit $exitCode
