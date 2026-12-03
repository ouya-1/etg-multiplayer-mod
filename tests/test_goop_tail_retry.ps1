param(
    [Parameter(Mandatory = $true)][string]$SourceRoot,
    [string]$OriginalRef = 'dc0e3b42e93ef1c5b3aea918a5dc8d31969c9422',
    [string]$OriginalFailure = 'tail-wouldblock-preserves-pending-and-reason'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Run with PowerShell 7 -NoProfile. The editor only parses this script; the checker
# executes it once, with a 120s outer timeout and a 30s timeout for each child.
# Full inputs come from SourceRoot/src for current, and git show OriginalRef for
# original. A worktree HEAD is never used as the identity of copied source inputs.
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
$fixture = Join-Path $PSScriptRoot 'GoopTailRetryTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not [IO.File]::Exists($compiler)) { throw "C# 5 compiler unavailable: $compiler" }
$resolvedOriginal = & git -C $SourceRoot rev-parse --verify "$OriginalRef^{commit}"
if ($LASTEXITCODE -ne 0) { throw "OriginalRef unavailable: $OriginalRef" }
$resolvedOriginal = ($resolvedOriginal -join '').Trim()

$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$output = Join-Path $tempRoot ('etgm-goop851-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($output)
$outputOwner = (Get-Acl -LiteralPath $output).Owner
Write-Output "OUTPUT=$output"
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$results = [Collections.Generic.List[object]]::new()
$utf8 = [Text.UTF8Encoding]::new($false)
$cleanup = 'not-run'
$exitCode = 1

function Get-Method([string]$Source, [string]$Signature) {
    $start = $Source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Source.IndexOf($Signature, $start + $Signature.Length,
        [StringComparison]::Ordinal) -ge 0) { throw "Missing/ambiguous method: $Signature" }
    # Tokenize braces without treating comments, strings or character literals as code.
    $tokens = [regex]::Matches($Source.Substring($start),
        '(?s)//[^\r\n]*|/\*.*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])*''|[{}]')
    $depth = 0
    $opened = $false
    foreach ($token in $tokens) {
        if ($token.Value -eq '{') { $depth++; $opened = $true }
        elseif ($token.Value -eq '}') {
            $depth--
            if ($opened -and $depth -eq 0) {
                return $Source.Substring($start, $token.Index + 1)
            }
        }
    }
    throw "Unclosed method: $Signature"
}
function Get-Field([string]$Source, [string]$Name) {
    $boundary = '(?m)^[ \t]*private[ \t]+(?:const[ \t]+|readonly[ \t]+)?(?:[\w.]+(?:<[^\r\n>]+>)?(?:\[\])?)[ \t]+[^=;\r\n]*\b' +
        [regex]::Escape($Name) + '(?=[ \t]*[,;=])[^;]*;[ \t]*\r?$'
    $matches = [regex]::Matches($Source, $boundary)
    if ($matches.Count -ne 1) { throw "Missing/ambiguous field: $Name ($($matches.Count))" }
    return $matches[0].Value
}
function Write-Generated([string]$Path, [string]$Text) {
    [IO.File]::WriteAllText($Path, $Text, $utf8)
    $generated.Add($Path)
}
function Run-Child([string]$File, [string[]]$Arguments, [string]$Name) {
    $stdout = Join-Path $output ($Name + '.stdout.log')
    $stderr = Join-Path $output ($Name + '.stderr.log')
    $options = @{ FilePath = $File; PassThru = $true; WorkingDirectory = $output;
        RedirectStandardOutput = $stdout; RedirectStandardError = $stderr; WindowStyle = 'Hidden' }
    if ($Arguments.Count -gt 0) { $options.ArgumentList = $Arguments }
    $process = Start-Process @options
    $children.Add($process)
    if (-not $process.WaitForExit(30000)) {
        Stop-Process -Id $process.Id -Force -Confirm:$false
        $process.WaitForExit()
        throw "Child timeout after 30s: $Name"
    }
    $process.WaitForExit()
    return [pscustomobject]@{ name = $Name; file = $File; arguments = @($Arguments);
        timeoutMs = 30000; exitCode = $process.ExitCode; stdout = $stdout; stderr = $stderr }
}

try {
    $fullInputs = @('EtgMultiplayerGoopWire.cs', 'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs')
    $names = @('EtgMultiplayerGoop.cs', 'EtgMultiplayerWorld.cs', 'EtgMultiplayerMod.cs') + $fullInputs
    $fields = @('GoopJournalCapacity', 'GoopReplayRequestSeconds', 'GoopRepairNoProgressLimit', 'GoopRepairSnapshotWaitCap',
        'GoopRepairAskPerIdCap', 'GoopUnresolvedCapacity', 'appliedGoopOpIds', 'appliedGoopOpOrder',
        'appliedGoopOpPrefix', 'goopRequestedFloor', 'goopNextExpectedOpId', 'goopCutApplied',
        'goopUnresolvedOpIds', 'goopUnresolvedDropped', 'goopRepairPending', 'goopRepairNextAt',
        'goopRepairReason', 'goopExpiredReplaySettled', 'goopGapDetected',
        'goopReplayRequests', 'goopBaselineRequested', 'goopBaselineRequestedAt',
        'GoopBaselineRepeatSeconds', 'goopBaselineRequestsSuppressed', 'GoopRepairStallLimit',
        'goopRepairLastCut', 'goopRepairStalls', 'goopBaselineEscalations',
        'goopDefinitionTableNeed', 'goopDefinitionNeedAt', 'goopDefinitionNeedEpisodes',
        'goopDefinitionShapeSeen', 'goopUnresolvedAsks', 'goopRepairNoProgress',
        'goopRepairSnapshotWait', 'goopRepairStallAt', 'goopRepairStallLogged',
        'goopRepairStallEvents', 'goopRepairEscalations', 'goopExpiredDistinctIds',
        'goopRepairSigLowest', 'goopRepairSigCut', 'goopRepairSigCount')
    $goopMethods = @('private void NoteGoopDefinitionNeed()', 'private byte GoopDefinitionWant()',
        'private void TickGoopRequest()', 'private bool GoopBaselineWantAllowed(float now)',
        'private void RequestGoopBaseline(string reason)', 'private void GoopRepairSettled()',
        'private void MarkGoopOpApplied(ulong opId)', 'private void SettleGoopOp(ulong opId)',
        'private void PublishGoopBaselineCut(ulong opCut)',
        'private void NoteGoopUnresolved(ulong opId, bool stamped)', 'private ulong MinGoopUnresolved()',
        'private void RequestGoopReplay(string reason)', 'private void TickGoopRepair()', 'private uint GoopCut()')
    $worldMethods = @('private byte[] WrapWithScope(byte[] inner, ushort floor, byte scope)',
        'private byte[] WrapWorldPacket(',
        'private void SendWorldPacket(byte[] packet, PeerHandle target)',
        'private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)')
    $modMethods = @('private SendResult SendTo(byte[] pkt, PeerHandle to)',
        'private SendResult TrySendTo(byte[] pkt, PeerHandle to)',
        'private static byte InnerTypeOf(byte[] data)', 'private ChannelId ChannelIdOf(byte[] pkt)')

    foreach ($mode in @('current', 'original')) {
        $source = @{}
        foreach ($name in $names) {
            if ($mode -eq 'current') {
                $source[$name] = [IO.File]::ReadAllText((Join-Path $SourceRoot ('src\' + $name)))
            } else {
                $lines = & git -C $SourceRoot show ($resolvedOriginal + ':src/' + $name)
                if ($LASTEXITCODE -ne 0) { throw "git show failed: $name" }
                $source[$name] = $lines -join "`n"
            }
            Write-Generated (Join-Path $output ($mode + '.input.' + $name)) $source[$name]
        }
        $members = [Collections.Generic.List[string]]::new()
        foreach ($field in $fields) {
            $declaration = Get-Field $source['EtgMultiplayerGoop.cs'] $field
            if (-not $members.Contains($declaration)) { $members.Add($declaration) }
        }
        if ($source['EtgMultiplayerGoop.cs'].Contains('private struct PendingGoopOp')) {
            $members.Add((Get-Method $source['EtgMultiplayerGoop.cs'] 'private struct PendingGoopOp'))
            $members.Add((Get-Field $source['EtgMultiplayerGoop.cs'] 'pendingGoopOps'))
        }
        if ($source['EtgMultiplayerGoop.cs'].Contains('private bool goopBaselineTailPending;')) {
            $members.Add((Get-Field $source['EtgMultiplayerGoop.cs'] 'goopBaselineTailPending'))
        }
        if ($source['EtgMultiplayerGoop.cs'].Contains('goopCellCreations.Clear();')) {
            $causality = if ($mode -eq 'current') {
                [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerGoopCausality.cs'))
            } else {
                $lines = & git -C $SourceRoot show ($resolvedOriginal + ':src/EtgMultiplayerGoopCausality.cs')
                if ($LASTEXITCODE -ne 0) { throw 'git show failed: EtgMultiplayerGoopCausality.cs' }
                $lines -join "`n"
            }
            $members.Add((Get-Method $causality 'private struct GoopCellCreation'))
            $members.Add((Get-Field $causality 'goopCellCreations'))
        }
        foreach ($signature in $goopMethods) { $members.Add((Get-Method $source['EtgMultiplayerGoop.cs'] $signature)) }
        foreach ($signature in $worldMethods) { $members.Add((Get-Method $source['EtgMultiplayerWorld.cs'] $signature)) }
        $mod = $source['EtgMultiplayerMod.cs']
        $compileInputs = $fullInputs
        foreach ($signature in $modMethods) { $members.Add((Get-Method $mod $signature)) }
        foreach ($signature in @('private static byte InnerTypeOf(byte[] data, int offset, int count)',
            'private SendResult? RejectSendTo(', 'private SendResult CompleteSendTo(')) {
            if ($mod.Contains($signature)) { $members.Add((Get-Method $mod $signature)) }
        }
        if ($source['EtgMultiplayerWorld.cs'].Contains('if (TryCoalesceWorldSend(packet, target))')) {
            $coalesceFile = 'EtgMultiplayerStateCoalesce.cs'
            $coalesce = if ($mode -eq 'current') { [IO.File]::ReadAllText((Join-Path $SourceRoot "src/$coalesceFile")) } else {
                $lines = & git -C $SourceRoot show ($resolvedOriginal + ':src/' + $coalesceFile)
                if ($LASTEXITCODE -ne 0) { throw "git show failed: $coalesceFile" }
                $lines -join "`n"
            }
            Write-Generated (Join-Path $output ($mode + '.input.' + $coalesceFile)) $coalesce
            $compileInputs += $coalesceFile
            foreach ($signature in @('private bool TransportReady', 'private bool TryCoalesceWorldSend(',
                'private void EnsureCoalesceDelegates()', 'private SendResult SendCoalescedSliceTo(',
                'private void CompleteCoalescedBatchItem(', 'private SendResult CompleteCoalescedSliceSend(')) {
                $members.Add((Get-Method $mod $signature))
            }
            foreach ($field in @('stateCoalescer', 'cachedCoalesceSingleSend', 'cachedCoalesceBatchComplete')) {
                $members.Add((Get-Field $mod $field))
            }
        }
        $slice = "using System; using System.Collections.Generic; using UnityEngine;`n" +
            "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($members -join "`n") + "`n} }"
        $slicePath = Join-Path $output ($mode + '.slice.cs')
        Write-Generated $slicePath $slice
        $fixturePath = Join-Path $output ($mode + '.fixture.cs')
        Write-Generated $fixturePath ([IO.File]::ReadAllText($fixture))
        $exe = Join-Path $output ($mode + '.exe')
        $generated.Add($exe)
        $arguments = @('/nologo', '/noconfig', '/langversion:5', '/target:exe',
            '/r:System.dll', '/r:System.Core.dll', ('/out:"' + $exe + '"'),
            ('"' + $fixturePath + '"'), ('"' + $slicePath + '"'))
        foreach ($name in $compileInputs) {
            $arguments += '"' + (Join-Path $output ($mode + '.input.' + $name)) + '"'
        }
        $compile = Run-Child $compiler $arguments ($mode + '.compile')
        $results.Add($compile)
        if ($compile.exitCode -eq 0) {
            $run = Run-Child $exe @() ($mode + '.run')
            $results.Add($run)
        }
    }
    $currentCompile = @($results | Where-Object name -eq 'current.compile')
    $originalCompile = @($results | Where-Object name -eq 'original.compile')
    $currentRun = @($results | Where-Object name -eq 'current.run')
    $originalRun = @($results | Where-Object name -eq 'original.run')
    $currentPassed = $currentCompile.Count -eq 1 -and $currentCompile[0].exitCode -eq 0 -and
        $currentRun.Count -eq 1 -and $currentRun[0].exitCode -eq 0
    # The negative must compile and fail the actual pending-retention claim, not an arbitrary error.
    $originalFailed = $originalCompile.Count -eq 1 -and $originalCompile[0].exitCode -eq 0 -and
        $originalRun.Count -eq 1 -and $originalRun[0].exitCode -eq 1
    if ($originalFailed) {
        $originalFailed = [IO.File]::ReadAllText($originalRun[0].stdout).Contains(
            'FAIL ' + $OriginalFailure)
    }
    if ($currentPassed -and $originalFailed) { $exitCode = 0 }
} catch {
    [IO.File]::WriteAllText((Join-Path $output 'runner.stderr.log'), $_.ToString(), $utf8)
} finally {
    # Only this invocation's generated .cs/.exe source copies are disposable. Raw logs
    # and result.json stay as lightweight evidence; never enter local/ or remove inputs.
    try {
        foreach ($child in $children) {
            if (-not $child.HasExited) {
                Stop-Process -Id $child.Id -Force -Confirm:$false
                $child.WaitForExit()
            }
        }
        $cursor = [IO.DirectoryInfo]::new($output)
        while ($null -ne $cursor) {
            if (($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Cleanup blocked by reparse ancestor: $($cursor.FullName)"
            }
            $cursor = $cursor.Parent
        }
        if ([IO.Path]::GetDirectoryName($output).TrimEnd('\') -ne $tempRoot.TrimEnd('\') -or
            -not [IO.Path]::GetFileName($output).StartsWith('etgm-goop851-')) {
            throw 'Cleanup output ownership/path mismatch'
        }
        $owner = (Get-Acl -LiteralPath $output).Owner
        if ($owner -ne $outputOwner) {
            throw 'Cleanup blocked by output ACL owner mismatch'
        }
        $users = @(Get-CimInstance Win32_Process | Where-Object {
            ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.Contains($output))
        })
        if ($users.Count -gt 0) { throw 'Cleanup blocked by live output consumer' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) {
                throw "Cleanup path not owned: $path"
            }
            if ([IO.File]::Exists($path)) {
                if (([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                    throw "Cleanup file is a reparse point: $path"
                }
                Remove-Item -LiteralPath $path -Force -Confirm:$false
            }
        }
        $cleanup = 'removed generated source copies and executables; retained raw stdout/stderr and result'
    } catch {
        $cleanup = 'blocked: ' + $_.ToString()
        $exitCode = 1
    }
    $record = [ordered]@{ sourceRoot = $SourceRoot; currentInput = 'SourceRoot/src actual on-disk sources';
        originalInput = 'git show complete source files'; originalRef = $resolvedOriginal;
        fixture = $fixture; status = $(if ($exitCode -eq 0) { 'passed' } else { 'failed' });
        commands = @($results); cleanup = $cleanup;
        boundary = 'native/watchdog/metadata objects/SDK are explicit stubs; real policy table, World and Mod admission slices; floor-reset not run' }
    [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($record | ConvertTo-Json -Depth 6), $utf8)
    Write-Output ($record | ConvertTo-Json -Depth 6)
}
exit $exitCode
