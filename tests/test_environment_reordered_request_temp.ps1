param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$OriginalRef = '0cda694b0f09cb606cbcaa7b57d9dab34b8a05b9'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = [IO.Path]::GetFullPath($SourceRoot).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith($temp + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Exclusive output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh exclusive output required' }
if (-not (Test-Path -LiteralPath $root -PathType Container)) { throw 'SourceRoot missing' }
function Assert-PlainAncestors([string]$Path) {
    $ancestor = $Path
    while ($ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $ancestor"
        }
        $parent = [IO.Path]::GetDirectoryName($ancestor)
        if ($parent -eq $ancestor) { break }
        $ancestor = $parent
    }
}
Assert-PlainAncestors $output
if (-not (Test-Path -LiteralPath ([IO.Path]::GetDirectoryName($output)) -PathType Container)) { throw 'Output parent must exist' }
$null = New-Item -ItemType Directory -Path $output
$owner = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
if ((Get-Acl -LiteralPath $output).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) { throw 'Output ownership mismatch' }
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$commands = [Collections.Generic.List[object]]::new()
$cases = [Collections.Generic.List[object]]::new()
$cleanup = [Collections.Generic.List[string]]::new()
$cleanupBlocked = [Collections.Generic.List[string]]::new()
$runnerError = $null
$passed = $false
$head = & git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot read candidate Git baseline' }
$baseline = & git -C $root rev-parse ($OriginalRef + '^{commit}')
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve original Git reference' }
$fixture = [IO.File]::ReadAllText((Join-Path $root 'tests\EnvironmentAlivePendingTests.cs'))
$reorderedFixture = [IO.File]::ReadAllText((Join-Path $root 'tests\EnvironmentReorderedRequestTests.cs'))
$methods = @('MinorBreakPrefix', 'MinorBreakPostfix', 'MajorDamagePrefix', 'SendEnvironmentRequest', 'BuildEnvironmentRequestPacket',
    'IsTerminalEnvironmentRequest', 'DispatchEnvironmentRequest', 'RefillEnvironmentSendTokens',
    'RegisterEnvironmentRequest', 'TickEnvironmentSends', 'HandleEnvironmentAck',
    'ClearPendingEnvironmentRequestsForObject', 'ClassifyEnvironmentRequest', 'TickEnvironmentRequests',
    'HandleEnvironmentState', 'HandleEnvironmentRequest', 'HostEnvironmentQueueFor',
    'EnvironmentRequestAnswersWithoutWork', 'TickHostEnvironmentRequests', 'ApplyEnvironmentRequest',
    'SendEnvironmentAck', 'MajorDamagePostfix', 'PublishBreakable', 'PublishEnvironmentState',
    'ResetEnvironmentScanBudget', 'EnvironmentReplayAllowed', 'DeferEnvironmentReplay',
    'EnvironmentReplayEpisodeClear', 'ClearPendingEnvironmentReplay', 'DiscardHostEnvironmentQueue')
$classes = @('EnvironmentState', 'ClientEnvironmentRequest', 'PendingEnvironmentRequest', 'HostEnvironmentQueue')
$fields = @('MsgEnvironmentState', 'MsgEnvironmentAck', 'EnvironmentPacketSize',
    'EnvironmentMinor', 'EnvironmentMajor', 'EnvironmentObject', 'EnvironmentTableSpawn',
    'EnvironmentChest', 'EnvironmentTrap', 'EnvironmentAlive', 'EnvironmentBroken',
    'EnvironmentSpawned', 'EnvironmentOpened', 'EnvironmentDamaged', 'EnvironmentTriggered',
    'EnvironmentFlipRequest', 'EnvironmentTrapRequest', 'EnvironmentFlipDirectionOffset',
    'EnvironmentColumn', 'EnvironmentColumnCracked', 'environmentColumnRegressions',
    'EnvironmentSourceHostRequest', 'EnvironmentAckApplied', 'EnvironmentAckTerminal',
    'EnvironmentAckUnknown', 'EnvironmentAckBusy', 'environmentStates', 'pendingEnvironmentStates',
    'pendingEnvironmentRequests', 'environmentRequestCounter', 'EnvironmentRequestRetryInterval',
    'EnvironmentSendRatePerSecond', 'EnvironmentSendBurst', 'environmentSendTokens',
    'environmentSendTokenAt', 'pendingEnvironmentSends', 'PendingEnvironmentSendsCapacity',
    'environmentSendsPaced', 'EnvironmentRequestTotalTimeout', 'environmentRequestRetries',
    'environmentRequestExpired', 'environmentRequestAcks', 'environmentRequestUnknown',
    'EnvironmentRequestWait', 'EnvironmentRequestResend', 'EnvironmentRequestExpire',
    'pendingHostEnvironmentRequests', 'pendingHostEnvironmentCount', 'pendingHostEnvironmentCursor',
    'PendingHostRequestCapacity', 'PendingHostRequestPerConnection', 'HostEnvironmentRequestsPerFrame',
    'environmentRequestsDeferred', 'environmentRequestDuplicates', 'environmentAcksSent',
    'environmentQueueRejects', 'environmentTerminalAtAdmission', 'environmentRequestsApplied',
    'environmentRequestsStale', 'environmentIndex', 'environmentIndexMissingUntil',
    'environmentNoWorkMissingCache', 'EnvironmentIndexCapacity', 'environmentScansThisFrame',
    'environmentReplaysThisFrame', 'EnvironmentReplaysPerFrame', 'environmentReplaysDeferred',
    'pendingEnvironmentReplays', 'pendingEnvironmentReplayAt', 'pendingEnvironmentReplayEpoch',
    'pendingEnvironmentReplayFloor', 'pendingEnvironmentReplayDeferredAt',
    'pendingEnvironmentReplayAttempts', 'pendingEnvironmentReplayFirstAt',
    'EnvironmentReplayRetrySeconds', 'environmentReplaysPendingMax')
function Invoke-OwnedChild([string]$Executable, [string[]]$Arguments, [string]$LogPrefix) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $output
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.UTF8Encoding]::new($false)
    $start.StandardErrorEncoding = [Text.UTF8Encoding]::new($false)
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $null = $process.Start()
    $children.Add($process)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit(30000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    [IO.File]::WriteAllText($LogPrefix + '.stdout.log', $stdout, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($LogPrefix + '.stderr.log', $stderr, [Text.UTF8Encoding]::new($false))
    $commands.Add([ordered]@{ executable = $Executable; arguments = $Arguments; timeoutMs = 30000;
        processId = $process.Id; timedOut = $timedOut; exitCode = $process.ExitCode;
        stdoutLog = $LogPrefix + '.stdout.log'; stderrLog = $LogPrefix + '.stderr.log' })
    return [pscustomobject]@{ exitCode = $process.ExitCode; timedOut = $timedOut; stdout = $stdout; stderr = $stderr }
}
function Extract-Unique([string]$Text, [string]$Pattern, [string]$Name) {
    $matches = [regex]::Matches($Text, $Pattern)
    if ($matches.Count -ne 1) { throw "Actual member extraction mismatch: $Name ($($matches.Count))" }
    return $matches[0].Value
}
function Actual-Method([string]$Text, [string]$Name) {
    Extract-Unique $Text ('(?ms)^        (?:private|public) [^\r\n]*\b' + [regex]::Escape($Name) + '\([^)]*\).*?^        \}') $Name
}
function Actual-Field([string]$Text, [string]$Name) {
    $pattern = '(?m)^        private (?:(?:const|readonly|static)\s+)*[\w.]+(?:<[^;\r\n=]+>)?(?:\[\])?\s+'
    $pattern += '(?:\w+(?:\s*=\s*[^,;\r\n]+)?\s*,\s*)*' + [regex]::Escape($Name) + '(?=\s*(?:=|,|;))[^;]*;'
    Extract-Unique $Text $pattern $Name
}
try {
    foreach ($mode in @('candidate', 'original')) {
        $sources = @{}
        foreach ($name in @('EtgMultiplayerEnvironment.cs', 'EtgMultiplayerCombat.cs',
                'EtgMultiplayerCursePots.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerTransactionLedger.cs',
                'EtgMultiplayerMod.cs', 'EtgMultiplayerSession.cs', 'EtgMultiplayerDoorLock.cs', 'EtgMultiplayerDoorLockWire.cs')) {
            $sources[$name] = if ($mode -eq 'original') {
                $lines = & git -C $root show ($baseline + ':src/' + $name)
                if ($LASTEXITCODE -ne 0) { throw "Cannot read actual original Git source: $name" }
                $lines -join "`n"
            } else { [IO.File]::ReadAllText((Join-Path $root ('src\' + $name))) }
        }
        $source = $sources['EtgMultiplayerEnvironment.cs']
        $parts = [Collections.Generic.List[string]]::new()
        $parts.Add('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
        foreach ($name in $methods) { $parts.Add((Actual-Method $source $name)) }
        foreach ($name in $classes) {
            $parts.Add((Extract-Unique $source ('(?ms)^        private sealed class ' + $name + '\b.*?^        \}') $name))
        }
        $declarations = [Collections.Generic.HashSet[string]]::new()
        foreach ($name in $fields) {
            $declaration = Actual-Field $source $name
            if ($declarations.Add($declaration)) { $parts.Add($declaration) }
        }
        $parts.Add((Actual-Method $sources['EtgMultiplayerCombat.cs'] 'IsFinite'))
        $parts.Add((Actual-Field $sources['EtgMultiplayerCursePots.cs'] 'EnvironmentCursePot'))
        if ($source.Contains('BigShotgunEnvironmentKind')) {
            $bigShotgun = if ($mode -eq 'original') {
                $lines = & git -C $root show ($baseline + ':src/EtgMultiplayerBigShotgun.cs')
                if ($LASTEXITCODE -ne 0) { throw 'Cannot read actual original Big Shotgun Git source' }
                $lines -join "`n"
            } else { [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerBigShotgun.cs')) }
            $parts.Add((Actual-Field $bigShotgun 'BigShotgunEnvironmentKind'))
        }
        $revision = [regex]::Matches($sources['EtgMultiplayerProtocol.cs'], '(?m)^        public const byte Revision = (\d+);')
        if ($revision.Count -ne 1) { throw 'Protocol revision extraction mismatch' }
        $parts.Add('private const byte ProtocolRevision = ' + $revision[0].Groups[1].Value + ';')
        $door = $sources['EtgMultiplayerDoorLock.cs']
        $parts.Add((Actual-Method $door 'HandleDoorLockRequest'))
        $parts.Add((Extract-Unique $door '(?ms)^        private sealed class PendingDoorLockApply\b.*?^        \}' 'PendingDoorLockApply'))
        foreach ($name in @('pendingDoorApplies', 'DoorLockQueueLimit', 'doorLockRequests', 'doorLockDuplicates', 'doorLockQueueDrops')) {
            $declaration = Actual-Field $door $name
            if ($declarations.Add($declaration)) { $parts.Add($declaration) }
        }
        # Actual consumer statements only, not a rewritten lifecycle algorithm.
        # The unrelated outer Session/Environment lifecycle remains NOT_RUN.
        $clear = Actual-Method $source 'ClearEnvironmentState'
        $clearBlock = Extract-Unique $clear '(?ms)^            pendingEnvironmentRequests\.Clear\(\);.*?^            pendingEnvironmentSends\.Clear\(\);' 'environment lifecycle block'
        $parts.Add('private void ScopeClearEnvironmentSourceSlice() {' + "`n" + $clearBlock + "`n}")
        $discard = Actual-Method $sources['EtgMultiplayerSession.cs'] 'DiscardConnectionWork'
        $discardBlock = Extract-Unique $discard '(?ms)^            DiscardHostEnvironmentQueue\(connection\);.*?^            connection\.environmentInFlight = 0;' 'connection lifecycle block'
        $parts.Add('private void ScopeDiscardConnectionSourceSlice(Peer connection) {' + "`n" + $discardBlock + "`n}")
        $parts.Add('} }')
        $environmentField = Extract-Unique $sources['EtgMultiplayerMod.cs'] '(?m)^            public readonly \w+ environmentLedger = new \w+\(\);' 'Peer environmentLedger declaration'
        $blankField = Extract-Unique $sources['EtgMultiplayerMod.cs'] '(?m)^            public readonly TransactionLedger blankLedger = new TransactionLedger\(\);' 'Peer blankLedger declaration'
        $modeFixture = [regex]::Replace($fixture,
            '(?m)^            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger\(\);',
            $environmentField + "`n" + $blankField)
        if ($modeFixture -eq $fixture) { throw 'Fixture concrete-field binding target absent' }
        # Rename only the fixture entry point; all existing checks and formulas run.
        $modeFixture = $modeFixture.Replace('public static int Main()', 'public static int AlivePendingMain()')
        # Explicit modeled native callback: the actual product Minor postfix runs
        # after this model Break, just as the existing Major fixture models it.
        $modeFixture = $modeFixture.Replace('public void Break() { IsBroken = true; }',
            'public int calls; public void Break() { calls++; IsBroken = true; EtgMultiplayer.EtgMultiplayerPlugin.MinorBreakPostfix(this); }')
        $wireProtocol = 'namespace EtgMultiplayer { internal static class WireProtocol { public const uint Magic = 0x4D475445; public const byte Revision = ' + $revision[0].Groups[1].Value + '; } }'
        $productText = $parts -join "`n"
        $texts = @($productText, $sources['EtgMultiplayerTransactionLedger.cs'], $modeFixture,
            $reorderedFixture, $sources['EtgMultiplayerDoorLockWire.cs'], $wireProtocol)
        $names = @('ProductMethods.cs', 'TransactionLedger.cs', 'EnvironmentAlivePendingTests.cs',
            'EnvironmentReorderedRequestTests.cs', 'DoorLockWire.cs', 'WireProtocolBinding.cs')
        $inputPaths = @()
        for ($i = 0; $i -lt $names.Count; $i++) {
            $path = Join-Path $output ($mode + '-' + $names[$i])
            [IO.File]::WriteAllText($path, $texts[$i], [Text.UTF8Encoding]::new($false))
            $generated.Add($path); $inputPaths += $path
        }
        $executable = Join-Path $output ($mode + '-EnvironmentReorderedRequestTests.exe')
        $generated.Add($executable)
        $case = [ordered]@{ mode = $mode; sourceHead = $(if ($mode -eq 'original') { $baseline } else { $head });
            sourceMode = $(if ($mode -eq 'original') { 'ACTUAL_GIT_ORIGINAL' } else { 'CURRENT_WORKTREE_FILES' });
            sharedFixture = 'EnvironmentAlivePendingTests.cs + EnvironmentReorderedRequestTests.cs';
            binding = 'ACTUAL_MOD_FIELD_DECLARATIONS; fixture entry rename and explicit Minor native callback model';
            compileExit = $null; testExit = $null; result = 'blocked'; failedCases = @() }
        $cases.Add($case)
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
        $core = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Core.dll'
        $system = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll'
        $compileArgs = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            ('-r:' + $system), ('-r:' + $core), ('-out:' + $executable))
        if ($mode -eq 'candidate') { $compileArgs += '-define:CANDIDATE' }
        $compileArgs += $inputPaths
        $compile = Invoke-OwnedChild $compiler $compileArgs (Join-Path $output ($mode + '-compile'))
        $case['compileExit'] = $compile.exitCode
        if ($compile.timedOut -or $compile.exitCode -ne 0) { $case['result'] = 'blocked'; continue }
        $run = Invoke-OwnedChild $executable @() (Join-Path $output ($mode + '-test'))
        $case['testExit'] = $run.exitCode
        $summary = [regex]::Match($run.stdout, 'ENVIRONMENT_REORDERED_CLR checks=(\d+) failures=(\d+) native=false')
        $case['failedCases'] = @($run.stdout -split '\r?\n' | Where-Object { $_ -like 'FAIL *' })
        $case['checks'] = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { $null })
        $case['failures'] = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        $expectedFailure = 'FAIL reordered lower-first delivery is admitted before native drain'
        $case['expectedFailure'] = $(if ($mode -eq 'original') { $expectedFailure } else { $null })
        $ok = -not $run.timedOut -and $summary.Success -and [int]$summary.Groups[1].Value -gt 0
        if ($mode -eq 'original') {
            $ok = $ok -and $run.exitCode -eq 1 -and [int]$summary.Groups[2].Value -gt 0 -and $case['failedCases'] -contains $expectedFailure
        } else { $ok = $ok -and $run.exitCode -eq 0 -and [int]$summary.Groups[2].Value -eq 0 }
        $case['result'] = $(if ($ok) { 'passed' } else { 'failed' })
    }
    $passed = $cases.Count -eq 2 -and $cases[0]['result'] -eq 'passed' -and $cases[1]['result'] -eq 'passed'
} catch { $runnerError = $_.ToString() }
finally {
    try {
        Assert-PlainAncestors $output
        foreach ($child in $children) { if (-not $child.HasExited) { throw "Owned child still active: $($child.Id)" } }
        $live = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID })
        foreach ($path in $generated) {
            $resolved = [IO.Path]::GetFullPath($path)
            if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            Assert-PlainAncestors $resolved
            if ((Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) { throw "Generated file ownership changed: $resolved" }
            $consumers = @($live | Where-Object { $_.ExecutablePath -eq $resolved -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($resolved, [StringComparison]::OrdinalIgnoreCase) -ge 0) })
            if ($consumers.Count -gt 0) { throw "Live consumer references generated input: $resolved" }
            Remove-Item -LiteralPath $resolved -Force -Confirm:$false
            $cleanup.Add($resolved)
        }
    } catch { $cleanupBlocked.Add($_.ToString()) }
    foreach ($child in $children) { $child.Dispose() }
    [ordered]@{
        issue = 875; sourceRoot = $root; sourceHead = $head; originalRef = $baseline;
        mode = 'SCOPED_CLR_POSITIVE_AND_ACTUAL_GIT_NEGATIVE';
        result = $(if ($runnerError -or $cleanupBlocked.Count -gt 0) { 'blocked' } elseif ($passed) { 'passed' } else { 'failed' });
        scope = 'ACTUAL_MINOR_PREFIX_SEND_REGISTER_HOST_QUEUE_DRAIN_APPLY_ACK; COMPLETE_LEDGER; ACTUAL_DOOR_HOST_HANDLER_AND_REQUEST_CODEC; SCOPED_LIFECYCLE_CONSUMER_STATEMENTS';
        boundary = 'MODELED_UNITY_HARMONY_DATAGRAM_DELIVERY_WORLD_LOOKUP_NATIVE_MINOR_BREAK_MAJOR_DAMAGE_AND_DOOR_UNLOCK_BUST_RANGE';
        bigShotgun = 'NOT_TESTED; product kind extracted when referenced; request/completion adapters throw if invoked';
        native = $false; deployment = 'NOT_RUN'; windowPairing = 'NOT_USED';
        fullSessionLifecycle = 'NOT_RUN'; fullEnvironmentLifecycle = 'NOT_RUN';
        legacyWholeWrappers = 'NOT_RUN'; legacyHashStaticMechanicalMutationGates = 'NOT_RUN';
        curseSharedReportLedgerMutation = 'NOT_RUN; legacy Common-to-Environment binding cannot compile; not behavioral red';
        historicalLive20260929Audit = 'NOT_RUN; concrete field maintained for current source closure only';
        extractedMethods = $methods + 'IsFinite' + 'HandleDoorLockRequest'; extractedClasses = $classes + 'PendingDoorLockApply';
        extractedFields = $fields; cases = @($cases.ToArray()); commands = @($commands.ToArray());
        runnerError = $runnerError; cleanupRemoved = @($cleanup.ToArray()); cleanupBlocked = @($cleanupBlocked.ToArray());
        retained = 'RAW_STDOUT_STDERR_AND_LIGHTWEIGHT_RESULT_ONLY; generated sources/executables removed'
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
Write-Output ('ENVIRONMENT_REORDERED_RESULT ' + (Join-Path $output 'result.json'))
if ($runnerError -or $cleanupBlocked.Count -gt 0 -or -not $passed) { exit 1 }
