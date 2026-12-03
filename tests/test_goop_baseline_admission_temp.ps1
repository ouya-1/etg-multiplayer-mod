#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$SourceRoot,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$OriginalRef = '0cfc4810eb13767517f1eaf758ef2175a21a6002',
    [switch]$BaselineS3Only,
    [switch]$LiveTailOnly,
    [switch]$LiveTailOrdinaryOnly,
    [switch]$ReplayQueueOnly
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Editor parses only. Checker invokes this adapter with P7 -NoProfile/-NonInteractive,
# a new direct TEMP child and a 180000ms outer timeout; each child is limited to 30000ms.
# This is admission/install coverage, NOT the complete #853 live/tail acceptance chain.
# Only the existing S3 SOURCE EXTRACTION block is reused. Its freeze/hash/manifest,
# mutation, compiler, execution and summary wrapper are never evaluated.
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
if ($ReplayQueueOnly) { $LiveTailOnly = $true }
if ($BaselineS3Only -and $LiveTailOnly) { throw 'BaselineS3Only and LiveTailOnly are separate execution modes' }
if ($LiveTailOrdinaryOnly -and -not $LiveTailOnly) { throw 'LiveTailOrdinaryOnly requires LiveTailOnly' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output).TrimEnd('\') -ne $tempRoot -or
    -not [IO.Path]::GetFileName($output).StartsWith('etgm-goop853-') -or
    [IO.Directory]::Exists($output) -or [IO.File]::Exists($output)) {
    throw 'OutputDirectory must be a new, exclusive etgm-goop853-* direct TEMP child'
}
$cursor = [IO.DirectoryInfo]::new($tempRoot)
while ($null -ne $cursor) {
    if (($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Output ancestor is a reparse point: $($cursor.FullName)"
    }
    $cursor = $cursor.Parent
}
[void][IO.Directory]::CreateDirectory($output)
$outputOwner = (Get-Acl -LiteralPath $output).Owner
Write-Output "OUTPUT=$output"
$utf8 = [Text.UTF8Encoding]::new($false)
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$results = [Collections.Generic.List[object]]::new()
$status = 'blocked'
$exitCode = 1
$cleanup = 'not-run'
$resolvedOriginal = ''
$head = ''
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = [IO.Path]::GetDirectoryName($compiler)

function Get-Member([string]$Source, [string]$Signature) {
    $start = $Source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Source.IndexOf($Signature, $start + $Signature.Length,
        [StringComparison]::Ordinal) -ge 0) { throw "Missing/ambiguous member: $Signature" }
    $tokens = [regex]::Matches($Source.Substring($start),
        '(?s)//[^\r\n]*|/\*.*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])*''|[{}]')
    $depth = 0
    $opened = $false
    foreach ($token in $tokens) {
        if ($token.Value -eq '{') { $depth++; $opened = $true }
        elseif ($token.Value -eq '}') {
            $depth--
            if ($opened -and $depth -eq 0) { return $Source.Substring($start, $token.Index + 1) }
        }
    }
    throw "Unclosed member: $Signature"
}
function Write-Generated([string]$Path, [string]$Text) {
    [IO.File]::WriteAllText($Path, $Text, $utf8)
    $generated.Add($Path)
}
function Run-Child([string]$File, [string[]]$Arguments, [string]$Name) {
    $stdout = Join-Path $output ($Name + '.stdout.log')
    $stderr = Join-Path $output ($Name + '.stderr.log')
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $File
    $info.WorkingDirectory = $output
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = $utf8
    $info.StandardErrorEncoding = $utf8
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    if (-not $process.Start()) { throw "Child did not start: $Name" }
    $children.Add($process)
    $outTask = $process.StandardOutput.ReadToEndAsync()
    $errTask = $process.StandardError.ReadToEndAsync()
    $noTimeout = $process.WaitForExit(30000)
    if (-not $noTimeout) {
        Stop-Process -Id $process.Id -Force -Confirm:$false
    }
    $process.WaitForExit()
    [IO.File]::WriteAllText($stdout, $outTask.GetAwaiter().GetResult(), $utf8)
    [IO.File]::WriteAllText($stderr, $errTask.GetAwaiter().GetResult(), $utf8)
    $record = [pscustomobject]@{ name = $Name; file = $File; arguments = @($Arguments);
        timeoutMs = 30000; noTimeout = $noTimeout; exitCode = $process.ExitCode;
        stdout = $stdout; stderr = $stderr }
    $results.Add($record)
    return $record
}

try {
    if (-not [IO.File]::Exists($compiler)) { throw "C#5 compiler unavailable: $compiler" }
    $headLines = & git -C $SourceRoot rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'SourceRoot must be the actual candidate git worktree' }
    $head = ($headLines -join '').Trim()
    $originalLines = & git -C $SourceRoot rev-parse --verify "$OriginalRef^{commit}"
    if ($LASTEXITCODE -ne 0) { throw "OriginalRef unavailable: $OriginalRef" }
    $resolvedOriginal = ($originalLines -join '').Trim()
    $runner = Join-Path $PSScriptRoot 'test_s3_baseline.ps1'
    $runnerText = [IO.File]::ReadAllText($runner)
    $start = $runnerText.IndexOf('# ---- extraction ----', [StringComparison]::Ordinal)
    $end = $runnerText.IndexOf('$productPath =', $start, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $end -le $start) { throw 'Existing S3 extraction boundaries unavailable' }
    $extraction = [scriptblock]::Create($runnerText.Substring($start, $end - $start))
    $fixtureNames = @('S3BaselineWitnesses.cs', 'S3GoopSenderTests.cs', 'GoopBaselineAdmissionTests.cs')
    if ($LiveTailOnly) { $fixtureNames += 'GoopBaselineLiveTailTests.cs' }
    if ($ReplayQueueOnly) { $fixtureNames += 'GoopReplayQueueTests.cs' }
    $fixturePaths = @()
    $liveFixtureText = ''
    foreach ($name in $fixtureNames) {
        $path = Join-Path $output $name
        $fixtureText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))
        if ($LiveTailOnly -and $name -eq 'S3BaselineWitnesses.cs') {
            # Only native boundary type declarations are extended in the generated copy.
            # Whole original assertions/methods remain, and the source fixture is untouched.
            foreach ($anchor in @('internal sealed class GoopDefinition', 'internal sealed class DeadlyDeadlyGoopManager')) {
                if ([regex]::Matches($fixtureText, [regex]::Escape($anchor)).Count -ne 1) {
                    throw "S3 boundary type anchor mismatch: $anchor"
                }
                $fixtureText = $fixtureText.Replace($anchor, $anchor.Replace('sealed class', 'sealed partial class'))
            }
            $anchor = 'internal ulong goopBandFirst;'
            if ([regex]::Matches($fixtureText, [regex]::Escape($anchor)).Count -ne 1) {
                throw 'S3 peer native boundary anchor mismatch'
            }
            $fixtureText = $fixtureText.Replace($anchor, $anchor + ' internal float goopFreshBaselineAt;')
        }
        if ($LiveTailOnly) { $liveFixtureText += "`n" + $fixtureText }
        Write-Generated $path $fixtureText
        $fixturePaths += $path
    }
    $names = @('EtgMultiplayerGoopBaseline.cs', 'EtgMultiplayerGoop.cs',
        'EtgMultiplayerGoopNativeAdapter.cs', 'EtgMultiplayerGoopWire.cs',
        'EtgMultiplayerBaselineTransfer.cs', 'EtgMultiplayerWorkScheduler.cs',
        'EtgMultiplayerTransport.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')
    $compileInputs = @{}
    $compileDefines = @{}
    $sourceModes = if ($BaselineS3Only) { @('original') } else { @('current', 'original') }
    foreach ($mode in $sourceModes) {
        $frozenFiles = @{}
        foreach ($name in $names) {
            if ($mode -eq 'current') {
                $text = [IO.File]::ReadAllText((Join-Path $SourceRoot ('src\' + $name)))
            } else {
                $lines = & git -C $SourceRoot show ($resolvedOriginal + ':src/' + $name)
                if ($LASTEXITCODE -ne 0) { throw "git show failed: $name" }
                $text = $lines -join "`n"
            }
            $path = Join-Path $output ($mode + '.' + $name)
            Write-Generated $path $text
            $frozenFiles[$name] = $path
        }
        # These existing extraction options are fixed: no legacy prefix mode/mutation.
        $Prefix = $false
        $GuardMutation = ''
        . $extraction
        # Required dependency maintenance only. All method/constant text comes from
        # the same actual Goop source; no product decision is rewritten or modeled.
        $extra = [Collections.Generic.List[string]]::new()
        if ($LiveTailOnly -and $mode -eq 'current' -and (Test-Path -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerGoopCausality.cs'))) {
            $causality = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerGoopCausality.cs'))
            foreach ($name in @('goopApplyingOpId', 'goopApplyingCreation')) {
                $extra.Add((Get-One $name $causality ('(?m)^        private (?:(?:const|readonly|static)\s+)*[\w.]+(?:<[^;\r\n=]+>)?(?:\[\])?\s+' +
                    [regex]::Escape($name) + '(?=\s*(?:=|;))[^;]*;')))
            }
        }
        foreach ($signature in @('private void GoopRepairSettled()',
            'private void MarkGoopOpApplied(ulong opId)',
            'private void NoteGoopUnresolved(ulong opId, bool stamped)',
            'private ulong MinGoopUnresolved()')) {
            $extra.Add((Get-Member $goop $signature))
        }
        foreach ($name in @('GoopJournalCapacity', 'GoopUnresolvedCapacity', 'goopUnresolvedDropped')) {
            $extra.Add((Get-One $name $goop ('(?m)^        private (?:(?:const|readonly|static)\s+)*[\w.]+(?:<[^;\r\n=]+>)?(?:\[\])?\s+' +
                [regex]::Escape($name) + '(?=\s*(?:=|;))[^;]*;')))
        }
        $slice = $memberText.Substring(0, $tailAt) + ($extra -join "`n") + "`n" +
            $stubs + $tail
        $receiveQueue = $false
        if ($LiveTailOnly) {
            $liveMembers = [Collections.Generic.List[string]]::new()
            $liveMembers.Add((Get-Member $goop 'private sealed class GoopOp'))
            $liveMembers.Add((Get-One 'native replay age counters' $adapter '(?m)^        private long goopReplayAgedCells, goopReplayAgedOps;'))
            $receiveQueue = $goop.Contains('private void DrainReceivedGoopOps()')
            if ($receiveQueue) { $liveMembers.Add((Get-Member $goop 'private void DrainReceivedGoopOps()')) }
            if ($goop.Contains('private struct PendingGoopOp')) { $liveMembers.Add((Get-Member $goop 'private struct PendingGoopOp')) }
            foreach ($signature in @('private void TickGoop()',
                'private byte[] BuildGoopOps(List<GoopOp> ops, int start, int count, uint sequence, bool replay)',
                'private uint RemainingTicks(float recordedAt, float lifespanSeconds)',
                'private void HandleGoopOps(byte[] packet)',
                'private bool ApplyGoopOp(GoopOpWire op, bool replay, out bool repairable',
                'private void GoopAgeReplayedOp(GoopDefinition definition, DeadlyDeadlyGoopManager manager, GoopOpWire op',
                'private void SettleGoopOp(ulong opId)',
                'private void HandleGoopRequest(byte[] packet, Peer connection)',
                'private void EnqueueGoopLogLine(string line)', 'private void FlushGoopPendingLogLines()',
                'private bool StartGoopReplayJob()', 'private int BuildGoopReplayDatagrams(int slots)',
                'private void FinishGoopReplayJob()', 'private bool StartGoopSettleJob()',
                'private int BuildGoopSettleDatagrams(int slots)', 'private void FinishGoopSettleJob()',
                'private bool GoopResendJobSlotOwned(int slot, Peer peer, Guid incarnation)',
                'private void TickGoopResend()', 'private void NoteGoopDefinitionNeed()',
                'private byte GoopDefinitionWant()', 'private bool GoopBaselineWantAllowed(float now)',
                'private void TickGoopRepair()', 'private void TickGoopRequest()', 'private uint GoopCut()')) {
                $liveMembers.Add((Get-Member $goop $signature))
            }
            # The S3 extraction's simple GoopOp/journal/FindPeer stubs are replaced only
            # in this execution mode, by actual GoopOp + fields and the catalog boundary.
            $sliceBody = $memberText.Substring(0, $tailAt) + ($extra -join "`n") + "`n" +
                ($liveMembers -join "`n")
            # Select fields by declared-name position, never by initializer references.
            # Existing S3 fields are not redeclared. For an uninitialized group, retain
            # the actual type/modifiers and only the missing members of that declaration.
            $declarationPattern = '(?m)^        private (?<type>(?:(?:const|readonly|static)\s+)*[\w.]+(?:<[^;\r\n=]+>)?(?:\[\])?)\s+(?<body>\w+[^;{}]*);'
            $declaredNames = [Collections.Generic.HashSet[string]]::new()
            foreach ($declaration in [regex]::Matches($sliceBody + "`n" + $liveFixtureText, $declarationPattern)) {
                foreach ($nameMatch in [regex]::Matches($declaration.Groups['body'].Value,
                    '(?:^|,)\s*(?<name>\w+)(?=\s*(?:=|,|$))')) {
                    [void]$declaredNames.Add($nameMatch.Groups['name'].Value)
                }
            }
            $usedBy = $sliceBody + "`n" + $liveFixtureText
            do {
                $added = $false
                foreach ($declaration in [regex]::Matches($goop, $declarationPattern)) {
                    $body = $declaration.Groups['body'].Value
                    $missingNames = @()
                    foreach ($nameMatch in [regex]::Matches($body,
                        '(?:^|,)\s*(?<name>\w+)(?=\s*(?:=|,|$))')) {
                        $name = $nameMatch.Groups['name'].Value
                        if (-not $declaredNames.Contains($name) -and
                            [regex]::IsMatch($usedBy, '\b' + [regex]::Escape($name) + '\b')) {
                            $missingNames += $name
                        }
                    }
                    if ($missingNames.Count -eq 0) { continue }
                    $fieldText = if ($body.Contains('=')) { $declaration.Value } else {
                        '        private ' + $declaration.Groups['type'].Value + ' ' + ($missingNames -join ', ') + ';'
                    }
                    foreach ($name in $missingNames) { [void]$declaredNames.Add($name) }
                    $sliceBody += "`n" + $fieldText
                    $usedBy += "`n" + $fieldText
                    $added = $true
                }
            } while ($added)
            $slice = $sliceBody + "`n" + $tail
        }
        $slicePath = Join-Path $output ($mode + '.ProductMethods.cs')
        Write-Generated $slicePath $slice
        $sources = @($slicePath) + $fixturePaths
        foreach ($name in @('EtgMultiplayerGoopWire.cs', 'EtgMultiplayerBaselineTransfer.cs',
            'EtgMultiplayerWorkScheduler.cs', 'EtgMultiplayerTransport.cs',
            'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')) {
            $sources += $frozenFiles[$name]
        }
        $compileInputs[$mode] = $sources
        $symbols = @('POST_FIX')
        if ($receiveQueue) { $symbols += 'GOOP_RECEIVE_QUEUE' }
        if ($definitionIdentity) { $symbols += 'GOOP_DEFINITION_IDENTITY' }
        if ($typedGoopAdapter) { $symbols += 'TYPED_GOOP_ADAPTER' }
        if ($goopRegistryCut) { $symbols += 'GOOP_REGISTRY_CUT' }
        if ($LiveTailOrdinaryOnly) { $symbols += 'LIVE_TAIL_ORDINARY_ONLY' }
        $compileDefines[$mode] = '/define:' + ($symbols -join ',')
        $exeName = if ($BaselineS3Only) { 'original.S3Regression.exe' } elseif ($LiveTailOnly) { $mode + '.LiveTail.exe' } else { $mode + '.Admission.exe' }
        $entryPoint = if ($BaselineS3Only) { '/main:EtgMultiplayer.S3BaselineMain' } elseif ($LiveTailOnly) { '/main:EtgMultiplayer.GoopBaselineLiveTailMain' } else { '/main:EtgMultiplayer.GoopBaselineAdmissionMain' }
        if ($ReplayQueueOnly) { $entryPoint = '/main:EtgMultiplayer.GoopReplayQueueMain' }
        $commandName = if ($BaselineS3Only) { 'original.S3' } else { $mode }
        $exe = Join-Path $output $exeName
        $generated.Add($exe)
        $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
            '/target:exe', $compileDefines[$mode],
            $entryPoint, ('/out:' + $exe),
            ('/r:' + (Join-Path $framework 'System.dll')),
            ('/r:' + (Join-Path $framework 'System.Core.dll'))) + $sources
        $compile = Run-Child $compiler $arguments ($commandName + '.compile')
        if ($compile.noTimeout -and $compile.exitCode -eq 0) {
            [void](Run-Child $exe @() ($commandName + '.run'))
        }
    }
    if ($BaselineS3Only) {
        $baselineCompile = @($results | Where-Object name -eq 'original.S3.compile')
        $baselineRun = @($results | Where-Object name -eq 'original.S3.run')
        if ($baselineCompile.Count -ne 1 -or -not $baselineCompile[0].noTimeout -or
            $baselineCompile[0].exitCode -ne 0) { $status = 'blocked' }
        elseif ($baselineRun.Count -eq 1 -and $baselineRun[0].noTimeout -and
            $baselineRun[0].exitCode -eq 0 -and
            [IO.File]::ReadAllText($baselineRun[0].stdout).Contains('harnessMismatches=0')) {
            $status = 'passed'
            $exitCode = 0
        } else { $status = 'failed' }
    } else {
    $currentCompile = @($results | Where-Object name -eq 'current.compile')
    $originalCompile = @($results | Where-Object name -eq 'original.compile')
    $currentRun = @($results | Where-Object name -eq 'current.run')
    $originalRun = @($results | Where-Object name -eq 'original.run')
    $compiled = $currentCompile.Count -eq 1 -and $currentCompile[0].noTimeout -and
        $currentCompile[0].exitCode -eq 0 -and $originalCompile.Count -eq 1 -and
        $originalCompile[0].noTimeout -and $originalCompile[0].exitCode -eq 0
    $currentPassed = $compiled -and $currentRun.Count -eq 1 -and $currentRun[0].noTimeout -and
        $currentRun[0].exitCode -eq 0
    $originalFailed = $compiled -and $originalRun.Count -eq 1 -and $originalRun[0].noTimeout -and
        $originalRun[0].exitCode -eq 1
    if ($originalFailed) {
        $targetFailure = if ($LiveTailOnly) { 'TARGET live-tail-obsolete-highest-gate-rejected-P<=N<M' } else { 'TARGET obsolete-highest-gate-rejected-P<=N<M' }
        if ($ReplayQueueOnly) { $targetFailure = 'TARGET installed-tail-request-must-not-be-coalesced-away' }
        $originalFailed = [IO.File]::ReadAllText($originalRun[0].stdout).Contains($targetFailure)
    }
    # Same complete existing S3 fixture, no removed assertions or source mutations.
    # Its old hash/static wrapper is NOT a check run by this adapter.
    $regressionPassed = $false
    if (-not $LiveTailOnly -and $currentCompile.Count -eq 1 -and $currentCompile[0].noTimeout -and
        $currentCompile[0].exitCode -eq 0) {
        $exe = Join-Path $output 'current.S3Regression.exe'
        $generated.Add($exe)
        $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
            '/target:exe', $compileDefines['current'],
            '/main:EtgMultiplayer.S3BaselineMain', ('/out:' + $exe),
            ('/r:' + (Join-Path $framework 'System.dll')),
            ('/r:' + (Join-Path $framework 'System.Core.dll'))) + $compileInputs['current']
        $regressionCompile = Run-Child $compiler $arguments 'current.S3.compile'
        if ($regressionCompile.noTimeout -and $regressionCompile.exitCode -eq 0) {
            $regressionRun = Run-Child $exe @() 'current.S3.run'
            $regressionPassed = $regressionRun.noTimeout -and $regressionRun.exitCode -eq 0 -and
                [IO.File]::ReadAllText($regressionRun.stdout).Contains('harnessMismatches=0')
        }
    }
    if (-not $compiled) { $status = 'blocked' }
    elseif ($currentPassed -and $originalFailed -and ($LiveTailOnly -or $regressionPassed)) { $status = 'passed'; $exitCode = 0 }
    else { $status = 'failed' }
    }
} catch {
    [IO.File]::WriteAllText((Join-Path $output 'runner.stderr.log'), $_.ToString(), $utf8)
    $status = 'blocked'
} finally {
    try {
        foreach ($child in $children) {
            if (-not $child.HasExited) {
                Stop-Process -Id $child.Id -Force -Confirm:$false
                $child.WaitForExit()
            }
            if (-not $child.HasExited) { throw 'Owned child not terminal' }
        }
        $cursor = [IO.DirectoryInfo]::new($output)
        while ($null -ne $cursor) {
            if (($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Cleanup blocked by reparse ancestor: $($cursor.FullName)"
            }
            $cursor = $cursor.Parent
        }
        if ([IO.Path]::GetDirectoryName($output).TrimEnd('\') -ne $tempRoot -or
            -not [IO.Path]::GetFileName($output).StartsWith('etgm-goop853-')) {
            throw 'Cleanup output ownership/path mismatch'
        }
        $owner = (Get-Acl -LiteralPath $output).Owner
        if ($owner -ne $outputOwner) {
            throw 'Cleanup output ACL owner mismatch'
        }
        $users = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (
                ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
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
        $cleanup = 'removed owned generated source copies and executables; no dependency libraries copied; retained raw logs/result'
    } catch {
        $cleanup = 'blocked: ' + $_.ToString()
        $status = 'blocked'
        $exitCode = 1
    }
    $record = [ordered]@{ sourceRoot = $SourceRoot; candidateBase = $head;
        mode = $(if ($ReplayQueueOnly) { 'replay-queue-current-original' } elseif ($BaselineS3Only) { 'baseline-s3-only' } elseif ($LiveTailOrdinaryOnly) { 'live-tail-ordinary-current-original' } elseif ($LiveTailOnly) { 'live-tail-current-original' } else { 'admission-current-original-current-s3' });
        assumptions = $(if ($ReplayQueueOnly) { 'actual initial-floor replay cut21 and assembly-watchdog baseline-only cut21 during accepted snapshot assembly; actual other-peer settle broadcast closes prefix; install publishes cut20 and actual repair requests tail; both requests arrive before host replay service, including baseline-only last; not an active-job arrival test' } elseif ($LiveTailOrdinaryOnly) { 'ordinary chain has no pre-existing higher-cut host slot; pending-higher-cut NOTRUN because its normal client precondition is unverified; previous whole-fixture FAIL remains, not refuted or passed by this selection' } else { 'execution scope unchanged; previous results remain' });
        base = $resolvedOriginal; oldSameFixture = [bool]$BaselineS3Only;
        noAdmission = [bool]$BaselineS3Only; full853NOTRUN = $true;
        currentInput = $(if ($BaselineS3Only) { 'NOTRUN' } else { 'SourceRoot/src actual on-disk candidate' });
        originalRef = $resolvedOriginal;
        originalInput = 'git show complete accepted-baseline source files'; outputDirectory = $output;
        status = $status; issue853Status = 'partial; full Session/native acceptance NOTRUN';
        commands = @($results); cleanup = $cleanup;
        extraction = 'existing S3 extraction only plus unchanged required Goop methods/constants';
        fixtures = $(if ($ReplayQueueOnly) { @('GoopReplayQueueTests.cs Main and controls', 'GoopBaselineLiveTailTests.cs three LiveTailChain variants', 'S3BaselineWitnesses.cs/S3GoopSenderTests.cs/GoopBaselineAdmissionTests.cs dependencies only; their Main methods NOTRUN') } elseif ($LiveTailOnly) { @('S3BaselineWitnesses.cs whole assertions; generated native type extensions only', 'S3GoopSenderTests.cs whole', 'GoopBaselineAdmissionTests.cs whole', 'GoopBaselineLiveTailTests.cs whole') } else { @('S3BaselineWitnesses.cs whole', 'S3GoopSenderTests.cs whole', 'GoopBaselineAdmissionTests.cs whole') });
        boundary = $(if ($LiveTailOnly) { 'actual Prepare/Encode/Finalize, TickGoop/BuildOps, HandleOps/Apply, Install/Sweep/Publish, TickRequest/TickRepair, host Request/Start/Build/Resend/Settle and client replay slices; captured-record batch/journal input, native AddCell/age/maps, clock/catalog and World/SDK queues are models; capture hooks, evicted/settled-marker terrain, whole Session, Unity/VFX/pixels/Steam NOTRUN; authored chain is not compile/runtime evidence' } else { 'clock/maps/native writes/catalog/allocation/sender admission are doubles; no live Flush/ApplyGoopOp or real host tail; settled/evicted-marker terrain NOTRUN; no Unity/VFX/pixels/Steam' });
        legacyWrapper = 'NOTRUN: legacy S3 freeze/hash/static/mutation wrapper' }
    [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($record | ConvertTo-Json -Depth 7), $utf8)
    Write-Output ($record | ConvertTo-Json -Depth 7)
}
exit $exitCode
